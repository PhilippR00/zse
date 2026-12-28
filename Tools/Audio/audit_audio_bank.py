#!/usr/bin/env python3
"""Strict quality, licensing, spectral & manifest audit for ZSE Audio-Pipeline v2 (284 WAVs)."""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import re
import wave
from collections import defaultdict
from dataclasses import dataclass, field
from pathlib import Path
from typing import Dict, List, Set, Tuple

import numpy as np
from scipy import signal

EXPECTED_SAMPLE_RATE = 44100
EXPECTED_SAMPLE_WIDTH = 2
HARD_PEAK_LIMIT = 0.92
MANIFEST_PEAK_CEILING = 0.84
BOUNDARY_LIMIT = 0.01
MIN_RMS = 0.012
MAX_RMS = 0.40
MAX_EST_VORBIS_MB = 10.0
EST_VORBIS_KBPS_MONO = 96.0
EST_VORBIS_KBPS_STEREO = 128.0
CONSERVATIVE_VORBIS_KBPS_MONO = 128.0
CONSERVATIVE_VORBIS_KBPS_STEREO = 160.0
LOAD_TYPE_THRESHOLD_SEC = 0.60

ALLOWED_LICENSES = {
    "CC0-1.0",
    "Public-Domain",
    "Unlicense",
    "MIT",
    "Royalty-Free-Commercial",
}

ALLOWED_SOURCE_TYPES = {
    "cc0_real_recording",
    "cc0_layered_foley",
    "local_ai_ezaudio_mit",
}

REQUIRED_ENTRY_FIELDS = (
    "relativePath",
    "category",
    "archetypeOrSurface",
    "sourceType",
    "license",
    "sourceRef",
    "channels",
    "targetRms",
    "maxPeakLinear",
    "minDurationSec",
    "maxDurationSec",
    "recommendedLoadType",
)

MANAGED_SUBDIRS = (
    Path("Assets/_Project/Resources/Audio/Zombies"),
    Path("Assets/_Project/Resources/Audio/Footsteps"),
    Path("Assets/_Project/Resources/Audio/Ambience"),
    Path("Assets/_Project/Resources/Audio/Foley"),
    Path("Assets/_Project/Resources/Audio/UI"),
    Path("Assets/_Project/Resources/Audio/Combat"),
)


@dataclass
class ClipMetrics:
    relative_path: str
    channels: int
    duration_sec: float
    peak: float
    rms: float
    start_abs: float
    end_abs: float
    spectral_flatness: float
    narrow_peak_ratio: float
    hf_energy_ratio: float
    sha256: str


@dataclass
class AuditReport:
    checked_clips: int = 0
    passed_clips: int = 0
    total_raw_bytes: int = 0
    total_duration_sec: float = 0.0
    estimated_vorbis_mb_96k: float = 0.0
    estimated_vorbis_mb_128k: float = 0.0
    errors: List[str] = field(default_factory=list)
    metrics: List[ClipMetrics] = field(default_factory=list)

    @property
    def ok(self) -> bool:
        return len(self.errors) == 0


def _discover_wavs(repo_root: Path) -> Set[str]:
    found: Set[str] = set()
    for subdir in MANAGED_SUBDIRS:
        base = repo_root / subdir
        if not base.exists():
            continue
        for p in base.rglob("*.wav"):
            if p.is_file():
                found.add(p.relative_to(repo_root).as_posix())
    return found


def _compute_spectral_stats(samples: np.ndarray, sr: int) -> Tuple[float, float, float]:
    n = len(samples)
    if n < 64:
        return 1.0, 1.0, 1.0

    nperseg = min(2048, max(256, 1 << max(8, int(math.floor(math.log2(max(256, n)))) - 1)))
    if nperseg > n:
        nperseg = n
    freqs, psd = signal.welch(samples, fs=sr, nperseg=nperseg, window="hann", detrend="constant")
    mask_wide = (freqs >= 50.0) & (freqs <= 18000.0)
    psd_w = psd[mask_wide] + 1e-24
    flatness = float(np.exp(np.mean(np.log(psd_w))) / np.mean(psd_w))

    w = np.hanning(n)
    spec = np.abs(np.fft.rfft(samples * w)) ** 2
    rfreqs = np.fft.rfftfreq(n, d=1.0 / sr)
    total_e = float(np.sum(spec)) + 1e-24
    peak_idx = int(np.argmax(spec))
    bin_hz = sr / float(n)
    half_bins = max(2, int(round(15.0 / max(1e-6, bin_hz))))
    lo = max(0, peak_idx - half_bins)
    hi = min(len(spec), peak_idx + half_bins + 1)
    narrow_peak_ratio = float(np.sum(spec[lo:hi]) / total_e)

    m_hf = (rfreqs >= 8000.0) & (rfreqs <= 18000.0)
    m_mid = (rfreqs >= 100.0) & (rfreqs <= 4000.0)
    hf_e = float(np.sum(spec[m_hf]))
    mid_e = float(np.sum(spec[m_mid])) + 1e-24
    hf_ratio = hf_e / mid_e
    return flatness, narrow_peak_ratio, hf_ratio


def _sibling_group_key(relative_path: str) -> str:
    p = Path(relative_path)
    stem = re.sub(r"_\d+$", "", p.stem)
    return f"{p.parent.as_posix()}/{stem}"


def audit_bank(repo_root: Path, manifest_path: Path | None = None) -> AuditReport:
    report = AuditReport()
    repo_root = repo_root.resolve()
    if manifest_path is None:
        manifest_path = repo_root / "Tools" / "Audio" / "audio_manifest.json"

    if not manifest_path.exists():
        report.errors.append(f"Missing manifest: {manifest_path}")
        return report

    try:
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    except Exception as exc:
        report.errors.append(f"Failed to parse manifest JSON: {exc}")
        return report

    entries = manifest.get("entries")
    if not isinstance(entries, list) or len(entries) == 0:
        report.errors.append("Manifest 'entries' must be a non-empty list.")
        return report

    manifest_by_path: Dict[str, Dict[str, object]] = {}
    for idx, entry in enumerate(entries):
        if not isinstance(entry, dict):
            report.errors.append(f"Entry[{idx}] is not an object.")
            continue
        missing = [k for k in REQUIRED_ENTRY_FIELDS if k not in entry]
        if missing:
            report.errors.append(f"Entry[{idx}] missing required fields: {missing}")
            continue
        rel = str(entry["relativePath"]).replace("\\", "/")
        if rel in manifest_by_path:
            report.errors.append(f"Duplicate manifest entry relativePath: {rel}")
            continue
        manifest_by_path[rel] = entry

    disk_wavs = _discover_wavs(repo_root)
    manifest_paths = set(manifest_by_path.keys())

    for rel in sorted(manifest_paths - disk_wavs):
        report.errors.append(f"Listed in manifest but missing on disk: {rel}")
    for rel in sorted(disk_wavs - manifest_paths):
        report.errors.append(f"Present on disk but missing from manifest: {rel}")

    sibling_hashes: Dict[str, Dict[str, str]] = defaultdict(dict)
    sibling_signals: Dict[str, List[Tuple[str, np.ndarray]]] = defaultdict(list)

    est_bytes_96 = 0.0
    est_bytes_128 = 0.0

    for rel in sorted(manifest_paths & disk_wavs):
        report.checked_clips += 1
        entry = manifest_by_path[rel]
        clip_errors: List[str] = []
        wav_path = repo_root / Path(rel)

        lic = str(entry["license"])
        if lic not in ALLOWED_LICENSES:
            clip_errors.append(f"invalid license '{lic}' (allowed: {sorted(ALLOWED_LICENSES)})")
        src_type = str(entry["sourceType"])
        if src_type not in ALLOWED_SOURCE_TYPES:
            clip_errors.append(f"invalid sourceType '{src_type}' (allowed: {sorted(ALLOWED_SOURCE_TYPES)})")
        source_ref = str(entry["sourceRef"])
        if not source_ref.strip():
            clip_errors.append("sourceRef must be non-empty")
        expected_ch = int(entry["channels"])
        is_stereo_bed = rel.endswith(".wav") and "/Ambience/Sectors/bed_sector_" in rel
        if is_stereo_bed and expected_ch != 2:
            clip_errors.append(f"sector bed must declare channels=2 (got {expected_ch})")
        if not is_stereo_bed and expected_ch != 1:
            clip_errors.append(f"non-bed SFX must declare channels=1 (got {expected_ch})")

        max_peak_manifest = float(entry["maxPeakLinear"])
        if max_peak_manifest > MANIFEST_PEAK_CEILING + 1e-6:
            clip_errors.append(f"manifest maxPeakLinear {max_peak_manifest:.4f} > {MANIFEST_PEAK_CEILING}")
        load_type = str(entry["recommendedLoadType"])
        if load_type not in ("DecompressOnLoad", "CompressedInMemory"):
            clip_errors.append(f"invalid recommendedLoadType '{load_type}'")

        raw_bytes = wav_path.read_bytes()
        report.total_raw_bytes += len(raw_bytes)
        digest = hashlib.sha256(raw_bytes).hexdigest()

        try:
            with wave.open(str(wav_path), "rb") as wf:
                channels = wf.getnchannels()
                sample_width = wf.getsampwidth()
                sample_rate = wf.getframerate()
                n_frames = wf.getnframes()
                frames = wf.readframes(n_frames)
        except Exception as exc:
            report.errors.append(f"{rel}: unreadable WAV ({exc})")
            continue

        if channels != expected_ch:
            clip_errors.append(f"channels={channels} (expected {expected_ch})")
        if sample_rate != EXPECTED_SAMPLE_RATE:
            clip_errors.append(f"sampleRate={sample_rate} (expected {EXPECTED_SAMPLE_RATE})")
        if sample_width != EXPECTED_SAMPLE_WIDTH:
            clip_errors.append(f"sampleWidth={sample_width * 8}-bit (expected 16-bit PCM)")
        if n_frames <= 0:
            clip_errors.append("empty audio (0 frames)")
            report.errors.extend(f"{rel}: {e}" for e in clip_errors)
            continue
        if channels not in (1, 2) or sample_width != 2:
            report.errors.extend(f"{rel}: {e}" for e in clip_errors)
            continue

        raw_samples = np.frombuffer(frames, dtype="<i2").astype(np.float64) / 32768.0
        if channels == 2:
            stereo = raw_samples.reshape(-1, 2)
            samples = np.mean(stereo, axis=1)
            peak = float(np.max(np.abs(stereo)))
            start_abs = float(np.max(np.abs(stereo[0])))
            end_abs = float(np.max(np.abs(stereo[-1])))
        else:
            samples = raw_samples
            peak = float(np.max(np.abs(samples)))
            start_abs = float(abs(samples[0]))
            end_abs = float(abs(samples[-1]))

        if not np.all(np.isfinite(samples)):
            clip_errors.append("contains NaN or Inf")
            samples = np.nan_to_num(samples, nan=0.0, posinf=0.0, neginf=0.0)

        duration_sec = n_frames / float(sample_rate)
        report.total_duration_sec += duration_sec
        est_bytes_96 += duration_sec * ((EST_VORBIS_KBPS_STEREO if channels == 2 else EST_VORBIS_KBPS_MONO) * 1000.0 / 8.0)
        est_bytes_128 += duration_sec * ((CONSERVATIVE_VORBIS_KBPS_STEREO if channels == 2 else CONSERVATIVE_VORBIS_KBPS_MONO) * 1000.0 / 8.0)

        rms = float(np.sqrt(np.mean(samples * samples)))
        if peak > HARD_PEAK_LIMIT:
            clip_errors.append(f"peak {peak:.4f} > hard limit {HARD_PEAK_LIMIT}")
        if start_abs >= BOUNDARY_LIMIT:
            clip_errors.append(f"|start| {start_abs:.4f} >= {BOUNDARY_LIMIT}")
        if end_abs >= BOUNDARY_LIMIT:
            clip_errors.append(f"|end| {end_abs:.4f} >= {BOUNDARY_LIMIT}")
        if not (MIN_RMS <= rms <= MAX_RMS):
            clip_errors.append(f"rms {rms:.4f} outside [{MIN_RMS}, {MAX_RMS}]")

        min_dur = float(entry["minDurationSec"])
        max_dur = float(entry["maxDurationSec"])
        if not (min_dur <= duration_sec <= max_dur):
            clip_errors.append(f"duration {duration_sec:.3f}s outside manifest [{min_dur}, {max_dur}]")

        expected_load = "DecompressOnLoad" if duration_sec <= LOAD_TYPE_THRESHOLD_SEC else "CompressedInMemory"
        if load_type != expected_load:
            clip_errors.append(f"recommendedLoadType '{load_type}' != expected '{expected_load}' for {duration_sec:.3f}s")

        flatness, narrow_peak_ratio, hf_ratio = _compute_spectral_stats(samples, sample_rate)
        if narrow_peak_ratio > 0.72:
            clip_errors.append(f"pure_tone_beep detected (narrow_peak_ratio={narrow_peak_ratio:.3f} > 0.72)")
        if flatness > 0.45 or (hf_ratio > 1.20 and flatness > 0.28):
            clip_errors.append(
                f"unfiltered_white_noise detected (flatness={flatness:.3f}, hf_ratio={hf_ratio:.3f})"
            )

        group_key = _sibling_group_key(rel)
        if digest in sibling_hashes[group_key]:
            clip_errors.append(f"bit-identical duplicate of sibling {sibling_hashes[group_key][digest]}")
        else:
            sibling_hashes[group_key][digest] = rel
        for other_rel, other_sig in sibling_signals[group_key]:
            if len(other_sig) == len(samples) and len(samples) > 0:
                denom = float(np.linalg.norm(samples) * np.linalg.norm(other_sig))
                if denom > 1e-12:
                    corr = abs(float(np.dot(samples, other_sig) / denom))
                    if corr > 0.985:
                        clip_errors.append(f"near-identical sibling correlation {corr:.4f} with {other_rel}")
        sibling_signals[group_key].append((rel, samples))

        report.metrics.append(
            ClipMetrics(
                relative_path=rel,
                channels=channels,
                duration_sec=duration_sec,
                peak=peak,
                rms=rms,
                start_abs=start_abs,
                end_abs=end_abs,
                spectral_flatness=flatness,
                narrow_peak_ratio=narrow_peak_ratio,
                hf_energy_ratio=hf_ratio,
                sha256=digest,
            )
        )

        if clip_errors:
            report.errors.extend(f"{rel}: {e}" for e in clip_errors)
        else:
            report.passed_clips += 1

    report.estimated_vorbis_mb_96k = est_bytes_96 / (1024.0 * 1024.0)
    report.estimated_vorbis_mb_128k = est_bytes_128 / (1024.0 * 1024.0)
    if report.estimated_vorbis_mb_96k >= MAX_EST_VORBIS_MB:
        report.errors.append(
            f"Estimated Vorbis build size {report.estimated_vorbis_mb_96k:.2f} MB >= {MAX_EST_VORBIS_MB:.2f} MB"
        )

    return report


def main() -> int:
    parser = argparse.ArgumentParser(description="Audit ZSE Audio-Pipeline v2 WAV bank.")
    parser.add_argument("--repo-root", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--manifest", type=Path, default=None)
    parser.add_argument("--verbose", action="store_true")
    args = parser.parse_args()

    report = audit_bank(args.repo_root, args.manifest)
    raw_mb = report.total_raw_bytes / (1024.0 * 1024.0)
    print(
        f"Audit: {report.passed_clips}/{report.checked_clips} PASS | "
        f"duration={report.total_duration_sec:.2f}s | raw={raw_mb:.2f} MB | "
        f"est_vorbis_96k={report.estimated_vorbis_mb_96k:.2f} MB | "
        f"est_vorbis_128k={report.estimated_vorbis_mb_128k:.2f} MB"
    )
    if report.metrics and args.verbose:
        max_peak = max(m.peak for m in report.metrics)
        min_rms = min(m.rms for m in report.metrics)
        max_rms = max(m.rms for m in report.metrics)
        max_flat = max(report.metrics, key=lambda m: m.spectral_flatness)
        max_tone = max(report.metrics, key=lambda m: m.narrow_peak_ratio)
        print(
            f"Diagnostics: max_peak={max_peak:.4f}, rms_range=[{min_rms:.4f}, {max_rms:.4f}], "
            f"max_flatness={max_flat.spectral_flatness:.3f} ({max_flat.relative_path}), "
            f"max_narrow_peak={max_tone.narrow_peak_ratio:.3f} ({max_tone.relative_path})"
        )

    if report.errors:
        print(f"FAIL ({len(report.errors)} errors):")
        for err in report.errors[:50]:
            print(f"  - {err}")
        if len(report.errors) > 50:
            print(f"  ... ({len(report.errors) - 50} more)")
        return 1
    print("PASS: All checks green.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
