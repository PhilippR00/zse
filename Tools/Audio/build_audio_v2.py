#!/usr/bin/env python3
"""ZSE Audio-Pipeline v2 · Unified single-command builder (CC0 real samples + local EzAudio-L MIT + CLAP + Soft-Warm mastering).

Usage examples:
  python Tools/Audio/build_audio_v2.py                        # Build all 284 clips from audio_catalog.json
  python Tools/Audio/build_audio_v2.py --only ZSE_Gunshot9mm  # Rebuild a single clip or prefix
  python Tools/Audio/build_audio_v2.py --category combat      # Rebuild one category
  python Tools/Audio/build_audio_v2.py --review-reel          # Also export listening reels to cache
  python Tools/Audio/build_audio_v2.py --dry-run              # Validate catalog only (no GPU/writes)
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import subprocess
import sys
import time
import urllib.parse
import urllib.request
from collections import defaultdict
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import numpy as np

TOOLS_DIR = Path(__file__).resolve().parent
REPO_ROOT = TOOLS_DIR.parents[1]
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

from audio_mastering import (  # noqa: E402
    CATEGORY_PROFILES,
    TARGET_SR,
    compute_metrics,
    extract_event_windows,
    load_audio_any,
    master_clip,
    write_wav_pcm16,
)
import audit_audio_bank  # noqa: E402

DEFAULT_CACHE_ROOT = Path(r"M:\ZSE-Audio-Cache")
FREE_SFX_RAW_BASE = "https://raw.githubusercontent.com/Robj1925/free-sfx-library/main/"
DEFAULT_NEG_PROMPTS = [
    "music, musical melody, singing, song",
    "electronic beep, synthesizer, chiptune, laser sound",
    "harsh static white noise, clipping distortion",
    "clear human speech talking English words",
]


def _maybe_reexec_in_cache_venv(cache_root: Path, argv: List[str]) -> None:
    """Transparently re-run inside M:\\ZSE-Audio-Cache\\.venv when invoked from system Python."""
    venv_py = cache_root / ".venv" / "Scripts" / "python.exe"
    if not venv_py.exists():
        return
    if Path(sys.executable).resolve() == venv_py.resolve():
        return
    if os.environ.get("ZSE_AUDIO_IN_VENV") == "1":
        return
    env = os.environ.copy()
    env["ZSE_AUDIO_IN_VENV"] = "1"
    env["HF_HOME"] = str(cache_root / "models" / "hf")
    env["TORCH_HOME"] = str(cache_root / "models" / "torch")
    env["TORCH_FORCE_NO_WEIGHTS_ONLY_LOAD"] = "1"
    env["PYTHONWARNINGS"] = "ignore::SyntaxWarning"
    env["PYTHONUNBUFFERED"] = "1"
    rc = subprocess.call([str(venv_py), str(Path(__file__).resolve()), *argv], env=env)
    raise SystemExit(rc)


def ensure_cc0_file(cache_root: Path, rel_path: str) -> Path:
    sfx_root = cache_root / "sources" / "free-sfx-library"
    dst = sfx_root / rel_path
    if dst.exists() and dst.stat().st_size > 0:
        return dst
    dst.parent.mkdir(parents=True, exist_ok=True)
    url = FREE_SFX_RAW_BASE + urllib.parse.quote(rel_path, safe="/")
    urllib.request.urlretrieve(url, dst)
    return dst


def _build_layer_wave(cache_root: Path, layers: List[Dict], mono: bool) -> np.ndarray:
    decoded = []
    max_len = 0
    for lyr in layers:
        p = ensure_cc0_file(cache_root, lyr["cc0Path"])
        arr, _ = load_audio_any(p, TARGET_SR, mono=mono)
        off = int(round(float(lyr.get("offsetSec", 0.0)) * TARGET_SR))
        gain = float(lyr.get("gain", 1.0))
        decoded.append((arr, off, gain))
        max_len = max(max_len, off + len(arr))
    out = np.zeros((max_len,) if mono else (max_len, 2), dtype=np.float64)
    for arr, off, gain in decoded:
        out[off : off + len(arr)] += arr * gain
    return out


def _is_too_similar(sig: np.ndarray, existing: List[np.ndarray], max_corr: float = 0.90) -> bool:
    mono = sig if sig.ndim == 1 else np.mean(sig, axis=1)
    n_a = len(mono)
    norm_a = float(np.linalg.norm(mono))
    if norm_a < 1e-9:
        return True
    for other in existing:
        m_b = other if other.ndim == 1 else np.mean(other, axis=1)
        m = min(n_a, len(m_b))
        if m < 64:
            continue
        a_s = mono[:m]
        b_s = m_b[:m]
        denom = float(np.linalg.norm(a_s) * np.linalg.norm(b_s))
        if denom > 1e-12:
            corr = abs(float(np.dot(a_s, b_s) / denom))
            if corr > max_corr:
                return True
    return False


def validate_catalog(catalog: Dict) -> List[str]:
    errors: List[str] = []
    entries = catalog.get("entries")
    if not isinstance(entries, list) or not entries:
        return ["Catalog 'entries' must be a non-empty list."]
    seen_ids = set()
    seen_paths = set()
    for i, e in enumerate(entries):
        cid = e.get("id", "")
        rel = e.get("relativePath", "")
        prof = e.get("masteringProfile", "")
        if not cid or cid in seen_ids:
            errors.append(f"Entry[{i}] missing or duplicate id '{cid}'")
        seen_ids.add(cid)
        if not rel or rel in seen_paths:
            errors.append(f"Entry[{i}] missing or duplicate relativePath '{rel}'")
        seen_paths.add(rel)
        if prof not in CATEGORY_PROFILES:
            errors.append(f"Entry[{i}] '{cid}' unknown masteringProfile '{prof}'")
        st = e.get("sourceMode", "")
        if st not in ("cc0", "cc0_layer", "ezaudio"):
            errors.append(f"Entry[{i}] '{cid}' invalid sourceMode '{st}'")
    return errors


def _load_clap(cache_root: Path):
    scripts_dir = cache_root / "scripts"
    if str(scripts_dir) not in sys.path:
        sys.path.insert(0, str(scripts_dir))
    from mastering_and_qa import ClapScreener
    from vram_guard import select_device

    dev, _ = select_device(2400, requested="auto")
    return ClapScreener(cache_dir=cache_root / "models" / "hf", device=dev)


def _run_ezaudio_jobs(cache_root: Path, jobs: List[Dict]) -> None:
    if not jobs:
        return
    scripts_dir = cache_root / "scripts"
    if str(scripts_dir) not in sys.path:
        sys.path.insert(0, str(scripts_dir))
    from ezaudio_generate import generate_batch

    generate_batch(jobs, model_cfg_name="s3_l", device_req="auto")


def _make_manifest_entry(
    spec: Dict,
    wav: np.ndarray,
    source_type: str,
    license_str: str,
    source_ref: str,
    clap_pos: Optional[float],
    clap_margin: Optional[float],
) -> Dict:
    m = compute_metrics(wav, TARGET_SR)
    load_type = "DecompressOnLoad" if m.duration_sec <= 0.60 else "CompressedInMemory"
    out = {
        "id": spec["id"],
        "relativePath": spec["relativePath"],
        "category": spec["category"],
        "archetypeOrSurface": spec["archetypeOrSurface"],
        "sourceType": source_type,
        "license": license_str,
        "sourceRef": source_ref,
        "channels": m.channels,
        "sampleRate": m.sample_rate,
        "durationSec": round(m.duration_sec, 4),
        "targetRms": round(m.rms, 4),
        "maxPeakLinear": round(min(0.84, max(m.peak, 0.01)), 4),
        "minDurationSec": float(spec["minDurationSec"]),
        "maxDurationSec": float(spec["maxDurationSec"]),
        "recommendedLoadType": load_type,
        "masteringProfile": spec["masteringProfile"],
        "spectralCentroidHz": round(m.spectral_centroid_hz, 1),
        "spectralFlatness": round(m.spectral_flatness, 4),
    }
    if clap_pos is not None:
        out["clapPosScore"] = round(clap_pos, 3)
        out["clapMargin"] = round(clap_margin or 0.0, 3)
    return out


def build_audio_bank(
    repo_root: Path,
    catalog_path: Path,
    cache_root: Path,
    *,
    only: Optional[str] = None,
    category: Optional[str] = None,
    skip_clap: bool = False,
    export_review_reels: bool = False,
    dry_run: bool = False,
    run_audit: bool = True,
) -> int:
    t0 = time.perf_counter()
    catalog = json.loads(catalog_path.read_text(encoding="utf-8"))
    val_errors = validate_catalog(catalog)
    if val_errors:
        print("Catalog validation FAILED:")
        for e in val_errors[:30]:
            print("  -", e)
        return 1

    all_entries: List[Dict] = catalog["entries"]
    selected = [
        e
        for e in all_entries
        if (only is None or only.lower() in e["id"].lower() or only.lower() in e["relativePath"].lower())
        and (category is None or e["category"].lower() == category.lower())
    ]
    print(f"[build_audio_v2] Catalog OK: {len(all_entries)} total entries | selected={len(selected)}")
    if dry_run:
        return 0

    takes_root = cache_root / "takes" / "v2_full"
    takes_root.mkdir(parents=True, exist_ok=True)

    # 1. Group EzAudio-L jobs by promptFamily so multi-variant banks share 10s generation takes!
    family_jobs: Dict[str, Dict] = {}
    for e in selected:
        if e["sourceMode"] != "ezaudio":
            continue
        fam = e["promptFamily"]
        if fam not in family_jobs:
            family_jobs[fam] = {
                "id": fam,
                "prompt": e["prompt"],
                "neg_prompt": "",
                "duration_sec": 10.0,
                "seeds": e.get("seeds", [101, 202]),
                "out_dir": str(takes_root / fam),
                "ddim_steps": 50,
                "guidance_scale": 5.0,
                "guidance_rescale": 0.75,
            }
        else:
            # Union seeds if another entry in the family requests more
            merged = sorted(set(family_jobs[fam]["seeds"]) | set(e.get("seeds", [101, 202])))
            family_jobs[fam]["seeds"] = merged

    if family_jobs:
        print(f"[build_audio_v2] Step 1/3: Generating/verifying {len(family_jobs)} EzAudio-L prompt families ...")
        _run_ezaudio_jobs(cache_root, list(family_jobs.values()))

    # 2. Load existing manifest if partial rebuild (--only / --category)
    manifest_path = repo_root / "Tools" / "Audio" / "audio_manifest.json"
    existing_manifest_map: Dict[str, Dict] = {}
    if (only or category) and manifest_path.exists():
        try:
            old_m = json.loads(manifest_path.read_text(encoding="utf-8"))
            for item in old_m.get("entries", []):
                existing_manifest_map[item["relativePath"]] = item
        except Exception:
            pass

    # Initialize CLAP only if EzAudio entries exist and skip_clap is False
    clap = None
    if not skip_clap and any(e["sourceMode"] == "ezaudio" for e in selected):
        print("[build_audio_v2] Step 2/3: Initializing CLAP screener (laion/clap-htsat-unfused, Apache-2.0) ...")
        clap = _load_clap(cache_root)

    # Group EzAudio entries by family for non-duplicate multi-variant extraction
    family_members: Dict[str, List[Dict]] = defaultdict(list)
    non_ai_entries: List[Dict] = []
    for e in selected:
        if e["sourceMode"] == "ezaudio":
            family_members[e["promptFamily"]].append(e)
        else:
            non_ai_entries.append(e)

    manifest_by_rel: Dict[str, Dict] = dict(existing_manifest_map)
    built_waves: Dict[str, Tuple[Dict, np.ndarray]] = {}

    # 2A. Process CC0 real & layered entries
    print(f"[build_audio_v2] Mastering {len(non_ai_entries)} CC0 real/layered entries ...")
    for e in non_ai_entries:
        stereo = bool(e.get("stereo", False))
        mono = not stereo
        if e["sourceMode"] == "cc0":
            rel_cc0 = e["cc0Path"]
            src_p = ensure_cc0_file(cache_root, rel_cc0)
            raw, _ = load_audio_any(src_p, TARGET_SR, mono=mono)
            src_type = "cc0_real_recording"
            src_ref = f"free-sfx-library:{rel_cc0}"
        else:
            raw = _build_layer_wave(cache_root, e["layers"], mono=mono)
            src_type = "cc0_layered_foley"
            src_ref = "free-sfx-library:" + "+".join(l["cc0Path"] for l in e["layers"])

        wav = master_clip(
            raw,
            e["masteringProfile"],
            sr=TARGET_SR,
            max_duration_sec=float(e["maxDurationSec"]),
            min_duration_sec=float(e["minDurationSec"]),
            do_trim=bool(e.get("doTrim", True)),
            seamless_loop=bool(e.get("seamlessLoop", False)),
            crossfade_sec=float(e.get("crossfadeSec", 2.0)),
            riot_helmet=bool(e.get("riotHelmet", False)),
            pitch_semitones=float(e.get("pitchSemitones", 0.0)),
            override_rms=e.get("overrideRms"),
            pre_ms=float(e.get("preMs", 8.0)),
            post_ms=float(e.get("postMs", 38.0)),
        )
        out_path = repo_root / e["relativePath"]
        write_wav_pcm16(out_path, wav, TARGET_SR)
        manifest_by_rel[e["relativePath"]] = _make_manifest_entry(
            e, wav, src_type, "CC0-1.0", src_ref, None, None
        )
        built_waves[e["id"]] = (e, wav)

    # 2B. Process EzAudio-L families (extract distinct best bursts/windows per variant!)
    print(f"[build_audio_v2] Screening & mastering {len(family_members)} EzAudio-L families ...")
    for fam, members in family_members.items():
        members.sort(key=lambda item: item["id"])
        # Use first member's window params as base for family candidate pool
        rep = members[0]
        is_loop = bool(rep.get("seamlessLoop", False))
        extract_mode = rep.get("extractMode", "full" if is_loop else ("window" if rep["category"] == "ambience" else "burst"))
        seeds = family_jobs[fam]["seeds"]
        max_win_s = max(float(m["maxDurationSec"]) for m in members)
        min_win_s = min(float(m["minDurationSec"]) for m in members)

        # Build pool of (seed, win_idx, raw_mono_array)
        raw_pool: List[Tuple[int, int, np.ndarray]] = []
        for seed in seeds:
            take_path = takes_root / fam / f"{fam}_seed{seed}.wav"
            if not take_path.exists():
                raise FileNotFoundError(f"Missing EzAudio take: {take_path}")
            arr_full, _ = load_audio_any(take_path, TARGET_SR, mono=True)
            if extract_mode == "full":
                raw_pool.append((seed, 0, arr_full))
            else:
                wins = extract_event_windows(
                    arr_full,
                    TARGET_SR,
                    max_window_sec=max_win_s,
                    min_window_sec=max(0.14, min_win_s),
                    mode="window" if extract_mode == "window" else "burst",
                    max_windows=max(4, len(members) + 2),
                )
                for wi, w_arr in enumerate(wins):
                    raw_pool.append((seed, wi, w_arr))

        # Score every pool item once via mastering + CLAP
        scored_pool: List[Tuple[float, float, float, int, int, np.ndarray, np.ndarray]] = []
        clap_q = rep.get("clapQuery") or rep["prompt"]
        for seed, wi, raw_mono in raw_pool:
            stereo = bool(rep.get("stereo", False))
            raw_in = raw_mono
            if stereo:
                shift = int(len(raw_mono) * 0.43)
                raw_in = np.stack([raw_mono, np.roll(raw_mono, shift)], axis=1)
            try:
                cand_m = master_clip(
                    raw_in,
                    rep["masteringProfile"],
                    sr=TARGET_SR,
                    max_duration_sec=float(rep["maxDurationSec"]),
                    min_duration_sec=float(rep["minDurationSec"]),
                    do_trim=bool(rep.get("doTrim", not is_loop)),
                    seamless_loop=is_loop,
                    crossfade_sec=float(rep.get("crossfadeSec", 2.0)),
                    riot_helmet=bool(rep.get("riotHelmet", False)),
                    pitch_semitones=0.0,
                    override_rms=rep.get("overrideRms"),
                    pre_ms=float(rep.get("preMs", 10.0)),
                    post_ms=float(rep.get("postMs", 45.0)),
                )
            except Exception:
                continue
            tm = compute_metrics(cand_m, TARGET_SR)
            if clap is not None:
                mono_eval = cand_m if cand_m.ndim == 1 else np.mean(cand_m, axis=1)
                pos_s, _, mgn = clap.score_clip(mono_eval, TARGET_SR, clap_q, DEFAULT_NEG_PROMPTS)
            else:
                pos_s, mgn = 0.0, 0.0
            shrill_pen = -0.40 if (rep["masteringProfile"].startswith("ambience") and tm.spectral_centroid_hz > 2500.0) else 0.0
            rank = (10.0 if tm.tech_pass else 0.0) + mgn + 0.35 * pos_s + shrill_pen
            scored_pool.append((rank, pos_s, mgn, seed, wi, raw_mono, cand_m))

        if not scored_pool:
            raise RuntimeError(f"All EzAudio candidates failed mastering for family '{fam}'")
        scored_pool.sort(key=lambda t: -t[0])

        # Assign distinct best windows to each member of the family
        used_waves: List[np.ndarray] = []
        used_keys = set()
        for m_idx, spec in enumerate(members):
            chosen = None
            for item in scored_pool:
                _, pos_s, mgn, seed, wi, raw_mono, cand_m = item
                if (seed, wi) in used_keys:
                    continue
                if _is_too_similar(cand_m, used_waves, max_corr=0.90):
                    continue
                chosen = item
                break
            extra_pitch = float(spec.get("pitchSemitones", 0.0))
            if chosen is None:
                # Re-use best take with distinct subtle pitch/time shift so variants stay genuinely non-identical
                chosen = scored_pool[m_idx % len(scored_pool)]
                extra_pitch += (-1.35 + 0.9 * (m_idx % 4)) if abs(extra_pitch) < 0.1 else 0.65 * (m_idx + 1)

            _, pos_s, mgn, seed, wi, raw_mono, _ = chosen
            used_keys.add((seed, wi))
            stereo = bool(spec.get("stereo", False))
            raw_in = raw_mono
            if stereo:
                shift = int(len(raw_mono) * 0.43)
                raw_in = np.stack([raw_mono, np.roll(raw_mono, shift)], axis=1)
            wav = master_clip(
                raw_in,
                spec["masteringProfile"],
                sr=TARGET_SR,
                max_duration_sec=float(spec["maxDurationSec"]),
                min_duration_sec=float(spec["minDurationSec"]),
                do_trim=bool(spec.get("doTrim", not bool(spec.get("seamlessLoop", False)))),
                seamless_loop=bool(spec.get("seamlessLoop", False)),
                crossfade_sec=float(spec.get("crossfadeSec", 2.0)),
                riot_helmet=bool(spec.get("riotHelmet", False)),
                pitch_semitones=extra_pitch,
                override_rms=spec.get("overrideRms"),
                pre_ms=float(spec.get("preMs", 10.0)),
                post_ms=float(spec.get("postMs", 45.0)),
            )
            used_waves.append(wav)
            out_path = repo_root / spec["relativePath"]
            write_wav_pcm16(out_path, wav, TARGET_SR)
            src_ref = f"ezaudio:s3_l|family:{fam}|seed:{seed}|win:{wi}|prompt:{spec['prompt'][:80]}"
            manifest_by_rel[spec["relativePath"]] = _make_manifest_entry(
                spec, wav, "local_ai_ezaudio_mit", "MIT", src_ref, pos_s, mgn
            )
            built_waves[spec["id"]] = (spec, wav)

    if clap is not None:
        del clap

    # 3. Write Tools/Audio/audio_manifest.json deterministically sorted by relativePath
    ordered_entries = [manifest_by_rel[k] for k in sorted(manifest_by_rel.keys())]
    manifest_obj = {
        "schemaVersion": 2,
        "pipeline": "ZSE Audio-Pipeline v2 (Hybrid CC0 + EzAudio-L MIT + Soft-Warm Mastering)",
        "pathConvention": "Assets/_Project/Resources/Audio/{Zombies,Footsteps,Ambience,Foley,UI,Combat}/**/*.wav",
        "format": {
            "sampleRate": TARGET_SR,
            "bitDepth": 16,
            "encoding": "PCM",
            "monoSfxChannels": 1,
            "stereoAmbienceBedChannels": 2,
        },
        "clipCount": len(ordered_entries),
        "entries": ordered_entries,
    }
    manifest_path.write_text(json.dumps(manifest_obj, indent=2) + "\n", encoding="utf-8")
    print(f"[build_audio_v2] Step 3/3: Wrote {len(ordered_entries)} entries -> {manifest_path} ({time.perf_counter()-t0:.1f}s)")

    if export_review_reels and built_waves:
        review_dir = cache_root / "review_v2_full"
        review_dir.mkdir(parents=True, exist_ok=True)
        by_cat: Dict[str, List[Tuple[str, np.ndarray]]] = defaultdict(list)
        for cid, (sp, w) in sorted(built_waves.items()):
            by_cat[sp["category"]].append((cid, w))
        for cat, items in by_cat.items():
            # Cap reel preview to first 16 clips per category so each stays concise
            sample_items = items[:16]
            is_st = any(w.ndim == 2 for _, w in sample_items)
            parts = []
            gap = np.zeros((int(0.65 * TARGET_SR), 2) if is_st else (int(0.65 * TARGET_SR),), dtype=np.float64)
            for _, w in sample_items:
                parts.append(np.stack([w, w], axis=1) if (is_st and w.ndim == 1) else w)
                parts.append(gap)
            write_wav_pcm16(review_dir / f"reel_{cat}.wav", np.concatenate(parts, axis=0), TARGET_SR)
        print(f"[build_audio_v2] Exported category review reels -> {review_dir}")

    if run_audit:
        rep = audit_audio_bank.audit_bank(repo_root, manifest_path)
        print(
            f"[audit] {rep.passed_clips}/{rep.checked_clips} PASS | "
            f"est_vorbis_96k={rep.estimated_vorbis_mb_96k:.2f} MB | "
            f"est_vorbis_128k={rep.estimated_vorbis_mb_128k:.2f} MB"
        )
        if not rep.ok:
            print(f"[audit] FAIL ({len(rep.errors)} errors):")
            for err in rep.errors[:30]:
                print("  -", err)
            return 1
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Build ZSE Audio-Pipeline v2 WAV bank.")
    parser.add_argument("--catalog", type=Path, default=TOOLS_DIR / "audio_catalog.json")
    parser.add_argument("--cache-root", type=Path, default=DEFAULT_CACHE_ROOT)
    parser.add_argument("--only", type=str, default=None, help="Filter by clip id or relativePath substring.")
    parser.add_argument("--category", type=str, default=None, help="Filter by category (vocal/footstep/ambience/foley/ui/combat).")
    parser.add_argument("--skip-clap", action="store_true", help="Skip CLAP scoring (faster offline re-mastering).")
    parser.add_argument("--review-reel", action="store_true", help="Export listening reels to cache.")
    parser.add_argument("--dry-run", action="store_true", help="Validate catalog without building.")
    parser.add_argument("--no-audit", action="store_true", help="Skip audit_audio_bank after build.")
    args = parser.parse_args()

    if not args.dry_run:
        _maybe_reexec_in_cache_venv(args.cache_root, sys.argv[1:])

    return build_audio_bank(
        REPO_ROOT,
        args.catalog,
        args.cache_root,
        only=args.only,
        category=args.category,
        skip_clap=args.skip_clap,
        export_review_reels=args.review_reel,
        dry_run=args.dry_run,
        run_audit=not args.no_audit,
    )


if __name__ == "__main__":
    raise SystemExit(main())
