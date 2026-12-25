#!/usr/bin/env python3
"""Deterministic CC0-1.0 DSP generator for ZSE ambience, foley & UI audio bank.

Generates 38 mono 44100 Hz 16-bit PCM WAV clips under:
  Assets/_Project/Resources/Audio/Ambience/  (12 clips)
  Assets/_Project/Resources/Audio/Foley/     (23 clips)
  Assets/_Project/Resources/Audio/UI/        ( 3 clips)
and merges them deterministically into Tools/Audio/audio_manifest.json WITHOUT
touching any of the 177 existing Zombies/ or Footsteps/ WAV files or entries.

License: CC0-1.0 (100% original procedural DSP synthesis, zero external samples).
No Unity .meta files are created here; Unity generates them on import.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import sys
import wave
from dataclasses import dataclass
from pathlib import Path
from typing import Callable, Dict, List, Sequence, Tuple

import numpy as np
from scipy import signal

_THIS_DIR = Path(__file__).resolve().parent
if str(_THIS_DIR) not in sys.path:
    sys.path.insert(0, str(_THIS_DIR))

from build_zombie_audio_bank import (  # noqa: E402
    CHANNELS,
    LOAD_TYPE_THRESHOLD_SEC,
    MAX_PEAK_LINEAR,
    SAMPLE_RATE,
    SAMPLE_WIDTH_BYTES,
    _apply_envelope_points,
    _band_noise,
    _bandpass,
    _highpass,
    _interpolate_formants,
    _lowpass,
    _peaking_eq_coeffs,
    _smooth_noise,
    apply_formant_bank,
    apply_short_reverb,
    write_wav_pcm16_mono,
)

MANAGED_PREFIXES = (
    "Assets/_Project/Resources/Audio/Ambience/",
    "Assets/_Project/Resources/Audio/Foley/",
    "Assets/_Project/Resources/Audio/UI/",
)


@dataclass(frozen=True)
class ClipSpec:
    clip_id: str
    relative_path: str
    category: str  # "ambience" | "foley" | "ui"
    archetype_or_surface: str  # "Day" | "Night" | "Survival" | "ItemUse" | "Weapon" | "UI"
    kind: str
    variant: int
    recipe_name: str
    min_duration_sec: float
    max_duration_sec: float
    target_rms: float
    hp_cutoff_hz: float
    fade_in_sec: float
    fade_out_sec: float
    generator: Callable[[np.random.Generator, int], np.ndarray]


def stable_seed(clip_id: str) -> int:
    digest = hashlib.sha256(f"zse-audio-amb-foley-v1:{clip_id}".encode("utf-8")).digest()
    return int.from_bytes(digest[:4], byteorder="big", signed=False)


def _apply_distant_echo(
    x: np.ndarray,
    taps_ms_gain: Sequence[Tuple[float, float]],
    lp_cutoff_hz: float = 1600.0,
    sr: int = SAMPLE_RATE,
) -> np.ndarray:
    n = len(x)
    wet = np.zeros(n, dtype=np.float64)
    for ms, gain in taps_ms_gain:
        d = int(round(ms * sr / 1000.0))
        if 0 < d < n:
            wet[d:] += gain * x[: n - d]
    return x + _lowpass(wet, lp_cutoff_hz, order=3, sr=sr)


def _modal_burst(
    rng: np.random.Generator,
    n: int,
    modes: Sequence[Tuple[float, float, float]],
    noise_band: Tuple[float, float] | None = None,
    noise_decay: float = 80.0,
    noise_amp: float = 0.25,
    attack_sec: float = 0.0025,
    sr: int = SAMPLE_RATE,
) -> np.ndarray:
    """Sum of damped modal sinusoids (freq_hz, amp, decay_rate) + optional shaped transient noise."""
    t = np.arange(n, dtype=np.float64) / sr
    out = np.zeros(n, dtype=np.float64)
    for freq, amp, dec in modes:
        ph = float(rng.uniform(0.0, 2.0 * math.pi))
        out += amp * np.sin(2.0 * math.pi * freq * t + ph) * np.exp(-dec * t)
    if noise_band is not None and noise_amp > 0.0:
        nz = _band_noise(rng, n, noise_band[0], noise_band[1], order=3, sr=sr)
        out += noise_amp * nz * np.exp(-noise_decay * t)
    if attack_sec > 0.0:
        att_n = max(1, int(round(attack_sec * sr)))
        if att_n < n:
            env = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, att_n, endpoint=True))
            out[:att_n] *= env
    return out


def _stick_slip_excitation(
    rng: np.random.Generator,
    n: int,
    rate_pts: Sequence[Tuple[float, float]],
    jitter_frac: float = 0.28,
    pulse_ms: float = 2.6,
    sr: int = SAMPLE_RATE,
) -> np.ndarray:
    """Generate an organic non-uniform stick-slip friction pulse train."""
    rate_curve = _apply_envelope_points(n, rate_pts)
    exc = np.zeros(n, dtype=np.float64)
    pos = float(rng.uniform(0.005, 0.030) * sr)
    while pos < n - 32:
        idx = int(pos)
        hz = max(6.0, float(rate_curve[idx]))
        amp = float(rng.uniform(0.35, 1.0)) * (0.65 + 0.35 * min(1.0, hz / 55.0))
        plen = max(16, int(round(pulse_ms * float(rng.uniform(0.65, 1.45)) * sr / 1000.0)))
        if idx + plen >= n:
            plen = n - idx - 1
        t = np.arange(plen, dtype=np.float64) / sr
        # Asymmetric sharp-release pluck pulse
        pulse = (1.0 - np.exp(-t / 0.00035)) * np.exp(-t / max(0.0005, plen / (3.2 * sr)))
        # Tiny bipolar micro-burst keeps friction realistic instead of comb-buzz
        exc[idx : idx + plen] += amp * pulse * (0.65 + 0.35 * rng.standard_normal(plen))
        period = sr / hz
        step = period * float(rng.uniform(1.0 - jitter_frac, 1.0 + jitter_frac))
        pos += max(12.0, step)
    return exc


def _resonate_bank(
    x: np.ndarray,
    modes: Sequence[Tuple[float, float, float]],
    sr: int = SAMPLE_RATE,
) -> np.ndarray:
    """Filter excitation through parallel damped bandpass resonators (freq_hz, q, gain)."""
    out = np.zeros(len(x), dtype=np.float64)
    for freq, q, gain in modes:
        freq_c = float(np.clip(freq, 40.0, sr * 0.45))
        bw = max(18.0, freq_c / max(0.8, q))
        r = math.exp(-math.pi * bw / sr)
        theta = 2.0 * math.pi * freq_c / sr
        b = np.array([1.0 - r, 0.0, -(1.0 - r) * r * 0.3], dtype=np.float64)
        a = np.array([1.0, -2.0 * r * math.cos(theta), r * r], dtype=np.float64)
        out += gain * signal.lfilter(b, a, x)
    return out


def _place(dst: np.ndarray, src: np.ndarray, start_sec: float, gain: float = 1.0, sr: int = SAMPLE_RATE) -> None:
    pos = int(round(start_sec * sr))
    if pos >= len(dst) or pos + len(src) <= 0:
        return
    src_off = max(0, -pos)
    dst_off = max(0, pos)
    count = min(len(dst) - dst_off, len(src) - src_off)
    if count > 0:
        dst[dst_off : dst_off + count] += gain * src[src_off : src_off + count]


def finalize_clip(
    raw: np.ndarray,
    target_rms: float,
    *,
    hp_cutoff_hz: float = 28.0,
    fade_in_sec: float = 0.010,
    fade_out_sec: float = 0.022,
    max_peak: float = MAX_PEAK_LINEAR,
) -> np.ndarray:
    """Remove DC, high-pass, soft-limit, normalize RMS, and apply click-free cosine fades."""
    x = np.asarray(raw, dtype=np.float64)
    if not np.all(np.isfinite(x)):
        x = np.nan_to_num(x, nan=0.0, posinf=0.0, neginf=0.0)
    x = x - np.mean(x)
    if hp_cutoff_hz > 0.0 and len(x) > 64:
        x = _highpass(x, hp_cutoff_hz, order=2)

    n = len(x)
    fi = max(24, int(round(fade_in_sec * SAMPLE_RATE)))
    fo = max(48, int(round(fade_out_sec * SAMPLE_RATE)))
    fi = min(fi, n // 4)
    fo = min(fo, n // 3)
    if fi > 0:
        x[:fi] *= 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, fi, endpoint=True))
    if fo > 0:
        x[-fo:] *= 0.5 + 0.5 * np.cos(np.linspace(0.0, math.pi, fo, endpoint=True))

    rms = float(np.sqrt(np.mean(x * x)))
    if rms < 1e-8:
        raise ValueError("Synthesized clip is effectively silent")

    y = x * (target_rms / rms)
    peak = float(np.max(np.abs(y)))
    if peak > 0.72:
        knee = 0.60
        mag = np.abs(y)
        above = mag > knee
        if np.any(above):
            excess = (mag[above] - knee) / max(1e-6, max_peak - knee)
            y[above] = np.sign(y[above]) * (knee + (max_peak - knee) * np.tanh(excess * 1.15))
        rms2 = float(np.sqrt(np.mean(y * y)))
        if rms2 < target_rms * 0.80 and float(np.max(np.abs(y))) < max_peak:
            scale = min(target_rms / max(1e-9, rms2), max_peak / max(1e-9, float(np.max(np.abs(y)))))
            y *= scale

    peak = float(np.max(np.abs(y)))
    if peak > max_peak:
        y *= max_peak / peak

    y = y - np.mean(y)
    if fi > 0:
        w_in = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, min(fi, 441), endpoint=True))
        y[: len(w_in)] *= w_in
    if fo > 0:
        w_out = 0.5 + 0.5 * np.cos(np.linspace(0.0, math.pi, min(fo, 661), endpoint=True))
        y[-len(w_out) :] *= w_out

    peak = float(np.max(np.abs(y)))
    if peak > max_peak:
        y *= max_peak / peak
    y[0] = 0.0
    y[-1] = 0.0
    return y


# ---------------------------------------------------------------------------
# Ambience Recipes (12 clips, 1.2-3.5 s non-loop, zero synthetic birds)
# ---------------------------------------------------------------------------


def make_amb_gust_foliage(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 2.85 if variant == 1 else 2.45
        n = int(round(dur * SAMPLE_RATE))

        if variant == 1:
            gust_env = _apply_envelope_points(
                n, [(0.0, 0.0), (0.24, 0.52), (0.46, 1.0), (0.68, 0.62), (0.86, 0.24), (1.0, 0.0)]
            )
            leaf_env = _apply_envelope_points(
                n, [(0.0, 0.0), (0.28, 0.30), (0.48, 0.96), (0.65, 0.72), (0.88, 0.14), (1.0, 0.0)]
            )
        else:
            gust_env = _apply_envelope_points(
                n, [(0.0, 0.0), (0.18, 0.78), (0.36, 0.42), (0.62, 1.0), (0.82, 0.40), (1.0, 0.0)]
            )
            leaf_env = _apply_envelope_points(
                n, [(0.0, 0.0), (0.20, 0.66), (0.38, 0.25), (0.64, 1.0), (0.85, 0.22), (1.0, 0.0)]
            )

        # Shaped late-autumn air body (two softly offset mid-low bands, zero shrill whistle)
        air_lo = _band_noise(rng, n, 110.0, 340.0, order=3)
        air_mid = _band_noise(rng, n, 260.0, 680.0, order=3)
        air_swell = 0.65 + 0.35 * _smooth_noise(rng, n, 2.2)
        air = (0.72 * air_lo + 0.48 * air_mid * air_swell) * gust_env

        # Slow breathing resonance sweeping gently through ruin/trees
        b_eq, a_eq = _peaking_eq_coeffs(float(rng.uniform(310.0, 440.0)), q=1.5, gain_db=6.0)
        air = signal.lfilter(b_eq, a_eq, air)

        # Dry autumn foliage rustle (clustered micro-swishes, tightly rolled off above 3.6 kHz)
        leaf_base = _band_noise(rng, n, 950.0, 2650.0, order=3)
        leaf_hi = _band_noise(rng, n, 2100.0, 3600.0, order=3)
        flutter = np.clip(0.45 + 0.75 * np.abs(_smooth_noise(rng, n, 9.5 + 2.5 * variant)), 0.0, 1.25)
        leaf_clusters = np.zeros(n, dtype=np.float64)
        n_patches = int(rng.integers(18, 28))
        for _ in range(n_patches):
            center = float(rng.uniform(0.14, 0.86) * dur)
            p_dur = float(rng.uniform(0.055, 0.19))
            pn = int(round(p_dur * SAMPLE_RATE))
            if pn < 64:
                continue
            p_lo = float(rng.uniform(1050.0, 2150.0))
            p_hi = p_lo + float(rng.uniform(750.0, 1450.0))
            patch = _band_noise(rng, pn, p_lo, min(3900.0, p_hi), order=3)
            penv = np.sin(np.linspace(0.0, math.pi, pn)) ** 1.4
            amp = float(rng.uniform(0.30, 0.90))
            _place(leaf_clusters, patch * penv, center, gain=amp)

        foliage = (0.42 * leaf_base * flutter + 0.22 * leaf_hi * (flutter ** 1.4) + 0.65 * leaf_clusters) * leaf_env
        mix = air + 0.52 * foliage
        mix = _lowpass(mix, 3650.0, order=3)
        return apply_short_reverb(mix, wet=0.14, room_scale=1.35)

    return gen


def make_amb_metal_rattle(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 1.85 if variant == 1 else 1.55
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Distant breeze carrier tying the sheet rattle to the environment
        breeze = _band_noise(rng, n, 140.0, 520.0, order=3) * _apply_envelope_points(
            n, [(0.0, 0.0), (0.20, 0.45), (0.52, 0.35), (0.85, 0.14), (1.0, 0.0)]
        )
        out += 0.14 * breeze

        # Inharmonic sheet-metal / loose latch resonances
        base_f = 195.0 if variant == 1 else 265.0
        ratios = (1.0, 1.42, 1.94, 2.58, 3.27, 4.19)
        if variant == 1:
            hit_times = [0.08, 0.22, 0.40, 0.51, 0.78, 0.92, 1.18]
        else:
            hit_times = [0.07, 0.16, 0.27, 0.42, 0.68, 0.80, 0.91, 1.05]

        for idx, base_t in enumerate(hit_times):
            t0 = base_t + float(rng.uniform(-0.025, 0.030))
            hdur = float(rng.uniform(0.14, 0.34))
            hn = int(round(hdur * SAMPLE_RATE))
            vel = float(rng.uniform(0.42, 1.0)) * (1.0 if idx < 4 else float(rng.uniform(0.45, 0.78)))
            f_shift = base_f * float(rng.uniform(0.94, 1.08))
            modes = []
            for m_i, r in enumerate(ratios):
                freq = float(np.clip(f_shift * r, 160.0, 1850.0))
                amp = 0.38 * (0.80 ** m_i) * float(rng.uniform(0.75, 1.25))
                dec = (13.0 + 7.5 * m_i) * (0.85 if variant == 1 else 1.25)
                modes.append((freq, amp, dec))
            hit = _modal_burst(
                rng,
                hn,
                modes,
                noise_band=(440.0, 2150.0),
                noise_decay=float(rng.uniform(55.0, 105.0)),
                noise_amp=0.32,
                attack_sec=0.0022,
            )
            _place(out, hit, t0, gain=vel)

        out = _lowpass(out, 2550.0, order=3)
        out = apply_short_reverb(out, wet=0.26, room_scale=1.65)
        return _apply_distant_echo(out, [(145.0, 0.20), (295.0, 0.11)], lp_cutoff_hz=1750.0)

    return gen


def make_amb_branch_creak(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 2.05 if variant == 1 else 1.75
        n = int(round(dur * SAMPLE_RATE))

        if variant == 1:
            exc = _stick_slip_excitation(
                rng,
                n,
                [(0.0, 12.0), (0.18, 28.0), (0.45, 52.0), (0.70, 32.0), (0.88, 16.0), (1.0, 9.0)],
                jitter_frac=0.34,
                pulse_ms=2.3,
            )
            env = _apply_envelope_points(
                n, [(0.0, 0.0), (0.10, 0.58), (0.38, 1.0), (0.64, 0.72), (0.84, 0.34), (1.0, 0.0)]
            )
            snap_times = [1.14]
        else:
            exc = _stick_slip_excitation(
                rng,
                n,
                [(0.0, 18.0), (0.20, 44.0), (0.42, 12.0), (0.65, 58.0), (0.85, 24.0), (1.0, 11.0)],
                jitter_frac=0.36,
                pulse_ms=2.1,
            )
            env = _apply_envelope_points(
                n, [(0.0, 0.0), (0.12, 0.85), (0.34, 0.22), (0.56, 0.98), (0.82, 0.38), (1.0, 0.0)]
            )
            snap_times = [0.66, 1.18]

        # Wooden formant cavity resonances strictly inside 350-1800 Hz
        s = 0.96 if variant == 1 else 1.08
        wood_modes = [
            (390.0 * s, 6.2, 1.00),
            (695.0 * s, 7.0, 0.86),
            (1080.0 * s, 7.5, 0.64),
            (1490.0 * s, 6.8, 0.42),
            (1720.0 * s, 5.5, 0.28),
        ]
        creak = _resonate_bank(exc, wood_modes) * env

        # Dry wood-on-wood friction scrape bed
        scrape = _band_noise(rng, n, 380.0, 1650.0, order=3) * env * (0.55 + 0.45 * np.abs(_smooth_noise(rng, n, 14.0)))
        out = creak + 0.22 * scrape

        # Subtle crisp fiber crack(s)
        for st in snap_times:
            sn = int(0.085 * SAMPLE_RATE)
            crack = _modal_burst(
                rng,
                sn,
                [(520.0 * s, 0.46, 54.0), (980.0 * s, 0.40, 72.0), (1540.0 * s, 0.30, 95.0)],
                noise_band=(550.0, 2250.0),
                noise_decay=92.0,
                noise_amp=0.65,
                attack_sec=0.0016,
            )
            _place(out, crack, st, gain=0.62)

        out = _lowpass(out, 2300.0, order=3)
        return apply_short_reverb(out, wet=0.18, room_scale=1.35)

    return gen


def make_amb_night_gate_creak(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 2.65 if variant == 1 else 2.30
        n = int(round(dur * SAMPLE_RATE))

        if variant == 1:
            exc = _stick_slip_excitation(
                rng,
                n,
                [(0.0, 16.0), (0.22, 34.0), (0.48, 48.0), (0.72, 27.0), (0.90, 15.0), (1.0, 11.0)],
                jitter_frac=0.22,
                pulse_ms=3.1,
            )
            env = _apply_envelope_points(
                n, [(0.0, 0.0), (0.12, 0.62), (0.42, 1.0), (0.68, 0.74), (0.88, 0.32), (1.0, 0.0)]
            )
        else:
            exc = _stick_slip_excitation(
                rng,
                n,
                [(0.0, 20.0), (0.24, 41.0), (0.45, 11.0), (0.66, 33.0), (0.86, 18.0), (1.0, 10.0)],
                jitter_frac=0.25,
                pulse_ms=3.4,
            )
            env = _apply_envelope_points(
                n, [(0.0, 0.0), (0.14, 0.88), (0.38, 0.16), (0.58, 0.96), (0.84, 0.36), (1.0, 0.0)]
            )

        s = 0.92 if variant == 2 else 1.02
        iron_modes = [
            (225.0 * s, 9.5, 0.95),
            (378.0 * s, 10.5, 0.82),
            (595.0 * s, 9.0, 0.68),
            (890.0 * s, 8.2, 0.48),
            (1260.0 * s, 7.0, 0.30),
        ]
        creak = _resonate_bank(exc, iron_modes) * env

        # Low rusted hinge body rumble + muted friction
        low_grind = _band_noise(rng, n, 95.0, 320.0, order=3) * env
        mid_rub = _band_noise(rng, n, 290.0, 1100.0, order=3) * env * (0.55 + 0.45 * np.abs(_smooth_noise(rng, n, 9.0)))
        out = creak + 0.34 * low_grind + 0.18 * mid_rub

        # Soft dull gate latch settle near end
        latch_n = int(0.18 * SAMPLE_RATE)
        latch = _modal_burst(
            rng,
            latch_n,
            [(145.0 * s, 0.52, 26.0), (268.0 * s, 0.40, 34.0), (495.0 * s, 0.25, 48.0)],
            noise_band=(180.0, 920.0),
            noise_decay=42.0,
            noise_amp=0.35,
            attack_sec=0.004,
        )
        _place(out, latch, dur * 0.82, gain=0.42)

        out = _lowpass(out, 1950.0, order=3)
        out = apply_short_reverb(out, wet=0.25, room_scale=1.65)
        return _apply_distant_echo(out, [(185.0, 0.18)], lp_cutoff_hz=1350.0)

    return gen


def make_amb_night_distant_thud(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 2.15 if variant == 1 else 1.85
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        impacts = [(0.14, 1.0, 1.0)] if variant == 1 else [(0.12, 0.92, 1.04), (0.64, 0.64, 0.86)]
        for t0, vel, pitch_s in impacts:
            ilen = int(round((dur - t0) * SAMPLE_RATE))
            if ilen < 256:
                continue
            t = np.arange(ilen, dtype=np.float64) / SAMPLE_RATE
            # Broad low-frequency rumble noise strictly shaped into 45-240 Hz (keeps narrow_peak_ratio low!)
            rumble_lo = _band_noise(rng, ilen, 45.0, 120.0, order=3) * np.exp(-t * float(rng.uniform(2.8, 3.8)))
            rumble_mid = _band_noise(rng, ilen, 95.0, 240.0, order=3) * np.exp(-t * float(rng.uniform(4.2, 5.8)))
            # Damped body drop with warm harmonic content
            f_drop = np.linspace(92.0 * pitch_s, 46.0 * pitch_s, ilen)
            ph = 2.0 * math.pi * np.cumsum(f_drop / SAMPLE_RATE)
            body = (
                0.55 * np.sin(ph)
                + 0.34 * np.sin(1.92 * ph + 0.4)
                + 0.18 * np.sin(2.85 * ph + 1.1)
            ) * np.exp(-t * float(rng.uniform(5.2, 7.2)))
            body = np.tanh(1.55 * body) / math.tanh(1.55)
            att = np.clip(t / 0.022, 0.0, 1.0)
            imp = att * (0.72 * rumble_lo + 0.54 * rumble_mid + 0.46 * body)
            _place(out, imp, t0, gain=vel)

        # Very subtle high-attenuated rubble shift in the far background
        rubble_env = _apply_envelope_points(n, [(0.0, 0.0), (0.18, 0.25), (0.45, 0.42), (0.78, 0.16), (1.0, 0.0)])
        rubble = _band_noise(rng, n, 120.0, 310.0, order=3) * rubble_env * (0.6 + 0.4 * _smooth_noise(rng, n, 6.5))
        out += 0.22 * rubble

        out = _lowpass(out, 275.0, order=4)
        return _apply_distant_echo(out, [(240.0, 0.28), (510.0, 0.14)], lp_cutoff_hz=230.0)

    return gen


def make_amb_night_draft_hush(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 2.95 if variant == 1 else 2.55
        n = int(round(dur * SAMPLE_RATE))

        if variant == 1:
            env = _apply_envelope_points(
                n, [(0.0, 0.0), (0.28, 0.62), (0.50, 1.0), (0.74, 0.58), (1.0, 0.0)]
            )
            f1_lo, f1_hi, f2_lo, f2_hi = 125.0, 310.0, 290.0, 640.0
        else:
            env = _apply_envelope_points(
                n, [(0.0, 0.0), (0.20, 0.85), (0.44, 0.42), (0.68, 0.96), (0.88, 0.34), (1.0, 0.0)]
            )
            f1_lo, f1_hi, f2_lo, f2_hi = 145.0, 360.0, 340.0, 740.0

        # Heavily low-passed ruin draft hush (120-750 Hz, zero harsh hiss)
        low_air = _band_noise(rng, n, f1_lo, f1_hi, order=4)
        hollow_air = _band_noise(rng, n, f2_lo, f2_hi, order=4)
        drift1 = 0.68 + 0.32 * _smooth_noise(rng, n, 1.4)
        drift2 = 0.55 + 0.45 * _smooth_noise(rng, n, 2.6)
        draft = (0.76 * low_air * drift1 + 0.42 * hollow_air * drift2) * env

        # Gentle hollow doorway cavity resonance
        b_eq, a_eq = _peaking_eq_coeffs(float(rng.uniform(220.0, 330.0)), q=2.0, gain_db=5.5)
        draft = signal.lfilter(b_eq, a_eq, draft)
        draft = _lowpass(draft, 790.0, order=4)
        return apply_short_reverb(draft, wet=0.16, room_scale=1.55)

    return gen


# ---------------------------------------------------------------------------
# Foley: Survival (6 clips)
# ---------------------------------------------------------------------------


def _synth_heart_thump(rng: np.random.Generator, dur_sec: float, f_hi: float, f_lo: float, brightness: float) -> np.ndarray:
    n = int(round(dur_sec * SAMPLE_RATE))
    t = np.arange(n, dtype=np.float64) / SAMPLE_RATE
    f_curve = np.linspace(f_hi, f_lo, n)
    ph = 2.0 * math.pi * np.cumsum(f_curve / SAMPLE_RATE)
    # Mix damped chest cavity noise + saturated fundamental/harmonic so lub-dub feels visceral, not sine-y
    core = (0.64 * np.sin(ph) + 0.32 * np.sin(1.94 * ph + 0.3) + 0.16 * np.sin(2.90 * ph + 0.9)) * np.exp(-t * 21.0)
    core = np.tanh(1.65 * core) / math.tanh(1.65)
    chest_nz = _band_noise(rng, n, 46.0, 128.0 + 45.0 * brightness, order=3) * np.exp(-t * 18.0)
    valve = _band_noise(rng, n, 95.0, 260.0, order=3) * np.exp(-t * 36.0)
    att = np.clip(t / 0.011, 0.0, 1.0)
    return att * (0.64 * core + 0.72 * chest_nz + 0.24 * brightness * valve)


def make_heartbeat_gen(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 0.56 if variant == 1 else 0.52
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)
        lub = _synth_heart_thump(
            rng, 0.22, 86.0 if variant == 1 else 98.0, 48.0 if variant == 1 else 54.0, 0.75 if variant == 1 else 1.0
        )
        dub = _synth_heart_thump(
            rng, 0.20, 108.0 if variant == 1 else 120.0, 56.0 if variant == 1 else 64.0, 1.0 if variant == 1 else 1.15
        )
        _place(out, lub, 0.045, gain=1.0)
        _place(out, dub, 0.265 if variant == 1 else 0.225, gain=0.78)
        # Subtle muffled chest blood-flow between beats
        rush = _band_noise(rng, n, 52.0, 165.0, order=3) * _apply_envelope_points(
            n, [(0.0, 0.0), (0.16, 0.35), (0.45, 0.28), (0.72, 0.16), (1.0, 0.0)]
        )
        out += 0.12 * rush
        return _lowpass(out, 210.0, order=3)

    return gen


def _synth_formant_breath(
    rng: np.random.Generator,
    dur_sec: float,
    vowel_kfs: Sequence[Tuple[float, str]],
    amp_pts: Sequence[Tuple[float, float]],
    air_band: Tuple[float, float],
    formant_scale: float,
    voicing_mix: float = 0.08,
    f0_hz: float = 115.0,
) -> np.ndarray:
    n = int(round(dur_sec * SAMPLE_RATE))
    t = np.arange(n, dtype=np.float64) / SAMPLE_RATE
    amp = _apply_envelope_points(n, amp_pts)
    turb = _band_noise(rng, n, air_band[0], air_band[1], order=3)
    # Soft organic breath tremor
    turb *= 0.78 + 0.22 * _smooth_noise(rng, n, 11.0)

    # Tiny unforced glottal warmth so it reads unmistakably human rather than wind
    if voicing_mix > 0.0:
        jitter = 1.0 + 0.03 * _smooth_noise(rng, n, 16.0)
        ph = 2.0 * math.pi * np.cumsum((f0_hz * jitter) / SAMPLE_RATE)
        voice = (0.65 * np.sin(ph) + 0.35 * np.sin(2.0 * ph)) * _lowpass(turb, 900.0, order=2)
        exc = turb + voicing_mix * 2.2 * voice
    else:
        exc = turb

    freqs, bws = _interpolate_formants(n, vowel_kfs, formant_scale, rng)
    shaped = apply_formant_bank(exc, freqs, bws, gains=(0.95, 0.85, 0.56, 0.30))
    s_rms = float(np.sqrt(np.mean(shaped * shaped)))
    if s_rms > 1e-9:
        shaped /= s_rms
    out = (shaped + 0.26 * _bandpass(turb, air_band[0], min(3800.0, air_band[1]), order=2)) * amp
    return _lowpass(out, 4100.0, order=3)


def make_breath_gen(kind: str, variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        scale = 0.98 if variant == 1 else 1.06
        if kind == "heavy":
            in_dur = 0.44 if variant == 1 else 0.36
            ex_dur = 0.62 if variant == 1 else 0.54
            inh = _synth_formant_breath(
                rng,
                in_dur,
                [(0.0, "ih"), (0.55, "eh"), (1.0, "oh")],
                [(0.0, 0.0), (0.28, 0.86), (0.78, 0.64), (1.0, 0.0)],
                (580.0, 3250.0),
                formant_scale=scale * 1.03,
                voicing_mix=0.06,
                f0_hz=118.0,
            )
            gap = np.zeros(int(0.065 * SAMPLE_RATE), dtype=np.float64)
            exh = _synth_formant_breath(
                rng,
                ex_dur,
                [(0.0, "ah"), (0.48, "uh"), (1.0, "er")],
                [(0.0, 0.0), (0.16, 1.0), (0.56, 0.78), (0.85, 0.36), (1.0, 0.0)],
                (380.0, 2950.0),
                formant_scale=scale,
                voicing_mix=0.14,
                f0_hz=104.0 if variant == 1 else 118.0,
            )
            return np.concatenate([inh, gap, exh])

        if kind == "hold_in":
            dur = 0.74
            return _synth_formant_breath(
                rng,
                dur,
                [(0.0, "oo"), (0.48, "uh"), (1.0, "oh")],
                [(0.0, 0.0), (0.24, 0.78), (0.68, 0.88), (0.90, 0.32), (1.0, 0.0)],
                (440.0, 2750.0),
                formant_scale=1.01,
                voicing_mix=0.05,
                f0_hz=112.0,
            )

        # hold_out: relieved steady exhale through pursed lips
        dur = 0.90
        return _synth_formant_breath(
            rng,
            dur,
            [(0.0, "oh"), (0.45, "oo"), (1.0, "uh")],
            [(0.0, 0.0), (0.14, 0.95), (0.48, 0.74), (0.80, 0.30), (1.0, 0.0)],
            (360.0, 2650.0),
            formant_scale=0.98,
            voicing_mix=0.10,
            f0_hz=96.0,
        )

    return gen


# ---------------------------------------------------------------------------
# Foley: Item-Use (9 clips)
# ---------------------------------------------------------------------------


def _cloth_sweep(rng: np.random.Generator, dur_sec: float, lo_hz: float, hi_hz: float, peak_pos: float = 0.45) -> np.ndarray:
    n = int(round(dur_sec * SAMPLE_RATE))
    b1 = _band_noise(rng, n, lo_hz, hi_hz, order=3)
    b2 = _band_noise(rng, n, hi_hz * 0.72, min(4600.0, hi_hz * 1.45), order=3)
    mod = 0.55 + 0.45 * np.abs(_smooth_noise(rng, n, 18.0))
    env = _apply_envelope_points(n, [(0.0, 0.0), (peak_pos * 0.5, 0.82), (peak_pos, 1.0), (0.84, 0.42), (1.0, 0.0)])
    return (0.72 * b1 + 0.36 * b2) * mod * env


def make_use_bandage(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 0.98 if variant == 1 else 0.88
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Rip / unwrap gauze pull
        rip = _cloth_sweep(rng, 0.24, 950.0 if variant == 1 else 1150.0, 3200.0, peak_pos=0.40)
        rip_grain = np.clip(0.45 + 0.85 * np.abs(_smooth_noise(rng, len(rip), 55.0)), 0.0, 1.3)
        _place(out, rip * rip_grain, 0.04, gain=1.05)

        # Two wrapped fabric passes
        w1 = _cloth_sweep(rng, 0.30, 520.0, 2250.0, peak_pos=0.48)
        w2 = _cloth_sweep(rng, 0.28, 480.0, 2050.0, peak_pos=0.52)
        _place(out, w1, 0.28 if variant == 1 else 0.25, gain=0.88)
        _place(out, w2, 0.56 if variant == 1 else 0.50, gain=0.78)

        # Soft tuck/pat finish
        pat = _modal_burst(
            rng,
            int(0.11 * SAMPLE_RATE),
            [(180.0, 0.38, 42.0), (380.0, 0.24, 58.0)],
            noise_band=(320.0, 1450.0),
            noise_decay=55.0,
            noise_amp=0.52,
            attack_sec=0.006,
        )
        _place(out, pat, dur - 0.16, gain=0.55)
        return _lowpass(out, 4100.0, order=3)

    return gen


def make_use_medkit(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 1.24 if variant == 1 else 1.12
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Case latch pop-click
        latch = _modal_burst(
            rng,
            int(0.085 * SAMPLE_RATE),
            [(460.0 if variant == 1 else 540.0, 0.45, 70.0), (1120.0, 0.38, 95.0), (2040.0, 0.24, 125.0)],
            noise_band=(650.0, 2800.0),
            noise_decay=120.0,
            noise_amp=0.45,
            attack_sec=0.0018,
        )
        _place(out, latch, 0.04, gain=1.0)

        # Zipper pull sweep (rapid tooth clicks with rising bandpass tint)
        zip_dur = 0.36 if variant == 1 else 0.30
        zip_n = int(round(zip_dur * SAMPLE_RATE))
        zip_exc = _stick_slip_excitation(
            rng,
            zip_n,
            [(0.0, 95.0), (0.35, 165.0), (0.75, 145.0), (1.0, 88.0)],
            jitter_frac=0.18,
            pulse_ms=1.1,
        )
        zip_sig = _resonate_bank(zip_exc, [(1350.0, 5.5, 0.72), (2250.0, 6.0, 0.62), (3150.0, 5.0, 0.36)])
        zip_env = _apply_envelope_points(zip_n, [(0.0, 0.0), (0.12, 0.9), (0.82, 1.0), (1.0, 0.0)])
        _place(out, zip_sig * zip_env, 0.14, gain=0.90)

        # Internal cloth/supply rustle
        rustle1 = _cloth_sweep(rng, 0.34, 580.0, 2700.0, peak_pos=0.42)
        _place(out, rustle1, 0.48 if variant == 1 else 0.44, gain=0.78)
        rustle2 = _cloth_sweep(rng, 0.26, 740.0, 2950.0, peak_pos=0.48)
        _place(out, rustle2, 0.76 if variant == 1 else 0.68, gain=0.62)

        # Closing clasp tick
        close_tap = _modal_burst(
            rng,
            int(0.08 * SAMPLE_RATE),
            [(340.0, 0.48, 62.0), (880.0, 0.30, 88.0)],
            noise_band=(480.0, 2100.0),
            noise_decay=105.0,
            noise_amp=0.42,
            attack_sec=0.002,
        )
        _place(out, close_tap, dur - 0.14, gain=0.82)
        return _lowpass(out, 4200.0, order=3)

    return gen


def make_use_antidote() -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = 1) -> np.ndarray:
        dur = 0.88
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Rubberized cap pop-snap
        cap = _modal_burst(
            rng,
            int(0.095 * SAMPLE_RATE),
            [(520.0, 0.44, 64.0), (1380.0, 0.36, 92.0), (2420.0, 0.28, 130.0)],
            noise_band=(850.0, 3200.0),
            noise_decay=115.0,
            noise_amp=0.45,
            attack_sec=0.0018,
        )
        _place(out, cap, 0.04, gain=1.0)

        # Tiny glass/vial settle tick
        vial = _modal_burst(
            rng,
            int(0.08 * SAMPLE_RATE),
            [(1820.0, 0.30, 68.0), (2740.0, 0.24, 86.0), (3590.0, 0.15, 110.0)],
            noise_band=(1400.0, 3800.0),
            noise_decay=150.0,
            noise_amp=0.18,
            attack_sec=0.0015,
        )
        _place(out, vial, 0.19, gain=0.65)

        # Pressurized syringe push / damped fluid hiss
        push_n = int(0.42 * SAMPLE_RATE)
        t = np.arange(push_n, dtype=np.float64) / SAMPLE_RATE
        hiss = _band_noise(rng, push_n, 820.0, 2750.0, order=3)
        f_slide = np.linspace(1420.0, 760.0, push_n)
        ph = 2.0 * math.pi * np.cumsum(f_slide / SAMPLE_RATE)
        seal_chirp = 0.24 * np.sin(ph) * (0.65 + 0.35 * _smooth_noise(rng, push_n, 15.0))
        penv = _apply_envelope_points(push_n, [(0.0, 0.0), (0.14, 0.90), (0.72, 0.85), (0.94, 0.25), (1.0, 0.0)])
        _place(out, (hiss * 0.72 + seal_chirp) * penv, 0.28, gain=0.78)

        # Plunger bottom click
        click = _modal_burst(
            rng,
            int(0.07 * SAMPLE_RATE),
            [(390.0, 0.50, 74.0), (960.0, 0.32, 108.0)],
            noise_band=(620.0, 2200.0),
            noise_decay=135.0,
            noise_amp=0.38,
            attack_sec=0.0015,
        )
        _place(out, click, 0.70, gain=0.88)
        return _lowpass(out, 4300.0, order=3)

    return gen


def make_use_food(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 1.08 if variant == 1 else 0.98
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Opening wrapper crinkle / ration tin pop
        if variant == 1:
            wrap = _cloth_sweep(rng, 0.26, 950.0, 3400.0, peak_pos=0.42)
            crackle = _stick_slip_excitation(rng, len(wrap), [(0.0, 35.0), (0.5, 72.0), (1.0, 28.0)], 0.45, 1.4)
            crackle = _bandpass(crackle, 900.0, 3600.0, order=3)
            _place(out, 0.65 * wrap + 0.55 * crackle, 0.04, gain=0.85)
        else:
            pop = _modal_burst(
                rng,
                int(0.11 * SAMPLE_RATE),
                [(360.0, 0.48, 52.0), (890.0, 0.36, 68.0), (1680.0, 0.26, 92.0)],
                noise_band=(650.0, 2850.0),
                noise_decay=82.0,
                noise_amp=0.45,
                attack_sec=0.0018,
            )
            _place(out, pop, 0.04, gain=0.95)

        # 2-3 muffled crisp bite/chew cycles
        chews = [0.34, 0.59, 0.81] if variant == 1 else [0.24, 0.48, 0.72]
        for ci, ct in enumerate(chews):
            cn = int(0.15 * SAMPLE_RATE)
            bite = _band_noise(rng, cn, 620.0, 2650.0, order=3)
            teeth = _stick_slip_excitation(rng, cn, [(0.0, 48.0), (0.35, 92.0), (1.0, 22.0)], 0.42, 1.8)
            teeth = _bandpass(teeth, 680.0, 2900.0, order=3)
            # Muffled jaw/mouth cavity thump
            jaw = _modal_burst(
                rng,
                cn,
                [(155.0 + 25.0 * ci, 0.46, 36.0), (310.0, 0.28, 48.0)],
                noise_band=(180.0, 680.0),
                noise_decay=42.0,
                noise_amp=0.32,
                attack_sec=0.008,
            )
            cenv = _apply_envelope_points(cn, [(0.0, 0.0), (0.18, 1.0), (0.55, 0.55), (1.0, 0.0)])
            _place(out, (0.48 * bite + 0.56 * teeth) * cenv + 0.42 * jaw, ct, gain=0.88 if ci == 0 else 0.74)

        return _lowpass(out, 3600.0, order=3)

    return gen


def make_use_drink(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 1.18 if variant == 1 else 1.04
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Twist cap / canteen unlatch
        cap = _modal_burst(
            rng,
            int(0.11 * SAMPLE_RATE),
            [(480.0 if variant == 1 else 580.0, 0.44, 58.0), (1240.0, 0.34, 78.0), (2180.0, 0.18, 108.0)],
            noise_band=(620.0, 2600.0),
            noise_decay=92.0,
            noise_amp=0.40,
            attack_sec=0.0025,
        )
        _place(out, cap, 0.04, gain=0.92)

        # 2-3 realistic glug/swallow gulps (upward liquid bubble resonance + muted throat swallow)
        gulps = [0.24, 0.54, 0.84] if variant == 1 else [0.22, 0.52, 0.78]
        for gi, gt in enumerate(gulps):
            gdur = float(rng.uniform(0.17, 0.23))
            gn = int(round(gdur * SAMPLE_RATE))
            t = np.arange(gn, dtype=np.float64) / SAMPLE_RATE
            f0 = float(rng.uniform(225.0, 315.0))
            f1 = f0 * float(rng.uniform(1.65, 2.25))
            f_curve = f0 * ((f1 / f0) ** (t / gdur))
            ph = 2.0 * math.pi * np.cumsum(f_curve / SAMPLE_RATE)
            bubble = (0.64 * np.sin(ph) + 0.28 * np.sin(1.85 * ph + 0.4)) * np.sin(math.pi * t / gdur) ** 1.3
            liquid_nz = _band_noise(rng, gn, 260.0, 1150.0, order=3) * np.sin(math.pi * t / gdur) ** 1.5
            swallow = _modal_burst(
                rng,
                gn,
                [(135.0, 0.50, 24.0), (285.0, 0.30, 32.0)],
                noise_band=(140.0, 560.0),
                noise_decay=30.0,
                noise_amp=0.28,
                attack_sec=0.015,
            )
            _place(out, 0.52 * bubble + 0.46 * liquid_nz + 0.42 * swallow, gt, gain=0.94 if gi < 2 else 0.74)

        return _lowpass(out, 3100.0, order=3)

    return gen


# ---------------------------------------------------------------------------
# Foley: Weapon Foley (8 clips, all <= 0.60 s -> DecompressOnLoad)
# ---------------------------------------------------------------------------


def make_weapon_equip(heavy: bool) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = 1) -> np.ndarray:
        dur = 0.49 if heavy else 0.32
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Cloth / holster / sling sweep
        lo, hi = (280.0, 1450.0) if heavy else (620.0, 2650.0)
        cloth = _cloth_sweep(rng, dur * 0.85, lo, hi, peak_pos=0.38)
        _place(out, cloth, 0.015, gain=0.82 if heavy else 0.74)

        # Metallic/polymer settle knock + strap ring
        if heavy:
            clunk = _modal_burst(
                rng,
                int(0.18 * SAMPLE_RATE),
                [(148.0, 0.56, 30.0), (312.0, 0.42, 42.0), (620.0, 0.28, 60.0), (1180.0, 0.16, 85.0)],
                noise_band=(240.0, 1500.0),
                noise_decay=54.0,
                noise_amp=0.45,
                attack_sec=0.003,
            )
            _place(out, clunk, 0.18, gain=1.05)
            sling = _modal_burst(
                rng,
                int(0.10 * SAMPLE_RATE),
                [(480.0, 0.26, 62.0), (1140.0, 0.24, 78.0), (1920.0, 0.14, 105.0)],
                noise_band=(700.0, 2400.0),
                noise_decay=95.0,
                noise_amp=0.25,
                attack_sec=0.002,
            )
            _place(out, sling, 0.31, gain=0.58)
        else:
            tap = _modal_burst(
                rng,
                int(0.11 * SAMPLE_RATE),
                [(420.0, 0.44, 58.0), (960.0, 0.34, 76.0), (1860.0, 0.24, 104.0)],
                noise_band=(720.0, 2900.0),
                noise_decay=105.0,
                noise_amp=0.38,
                attack_sec=0.0018,
            )
            _place(out, tap, 0.14, gain=0.92)
        return _lowpass(out, 3900.0, order=3)

    return gen


def make_reload_mag(mag_in: bool) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = 1) -> np.ndarray:
        dur = 0.39 if mag_in else 0.36
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        if not mag_in:
            # Release button click
            btn = _modal_burst(
                rng,
                int(0.055 * SAMPLE_RATE),
                [(640.0, 0.42, 85.0), (1480.0, 0.36, 110.0), (2480.0, 0.22, 140.0)],
                noise_band=(900.0, 3200.0),
                noise_decay=130.0,
                noise_amp=0.40,
                attack_sec=0.0015,
            )
            _place(out, btn, 0.025, gain=0.92)
            # Sliding metallic mag scrape descending slightly
            sn = int(0.19 * SAMPLE_RATE)
            t = np.arange(sn, dtype=np.float64) / SAMPLE_RATE
            raw = _band_noise(rng, sn, 520.0, 2650.0, order=3)
            slide = _resonate_bank(raw, [(780.0, 6.0, 0.65), (1560.0, 6.5, 0.55), (2350.0, 5.0, 0.35)])
            senv = _apply_envelope_points(sn, [(0.0, 0.0), (0.18, 0.95), (0.78, 0.65), (1.0, 0.0)])
            _place(out, slide * senv, 0.065, gain=0.88)
            # Clear tap
            clr = _modal_burst(
                rng,
                int(0.09 * SAMPLE_RATE),
                [(360.0, 0.40, 58.0), (880.0, 0.30, 82.0)],
                noise_band=(620.0, 2200.0),
                noise_decay=96.0,
                noise_amp=0.36,
                attack_sec=0.002,
            )
            _place(out, clr, 0.23, gain=0.68)
        else:
            # Insertion metallic slide
            sn = int(0.16 * SAMPLE_RATE)
            raw = _band_noise(rng, sn, 600.0, 2800.0, order=3)
            slide = _resonate_bank(raw, [(860.0, 6.2, 0.62), (1710.0, 6.5, 0.52), (2620.0, 5.0, 0.30)])
            senv = _apply_envelope_points(sn, [(0.0, 0.0), (0.28, 0.85), (0.85, 1.0), (1.0, 0.0)])
            _place(out, slide * senv, 0.03, gain=0.78)
            # Solid bottom-out seat thud + latch snap click
            seat = _modal_burst(
                rng,
                int(0.14 * SAMPLE_RATE),
                [(210.0, 0.56, 38.0), (490.0, 0.42, 54.0), (1120.0, 0.32, 78.0), (2050.0, 0.22, 108.0)],
                noise_band=(360.0, 2400.0),
                noise_decay=72.0,
                noise_amp=0.46,
                attack_sec=0.0016,
            )
            _place(out, seat, 0.165, gain=1.08)
            catch = _modal_burst(
                rng,
                int(0.065 * SAMPLE_RATE),
                [(780.0, 0.44, 92.0), (1640.0, 0.38, 118.0), (2740.0, 0.24, 145.0)],
                noise_band=(1100.0, 3400.0),
                noise_decay=138.0,
                noise_amp=0.38,
                attack_sec=0.0012,
            )
            _place(out, catch, 0.235, gain=0.88)

        return _lowpass(out, 4200.0, order=3)

    return gen


def make_reload_bolt_rack() -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = 1) -> np.ndarray:
        dur = 0.46
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Pull-back metal slide
        b1_n = int(0.14 * SAMPLE_RATE)
        b1 = _resonate_bank(
            _band_noise(rng, b1_n, 700.0, 3100.0, order=3),
            [(940.0, 6.5, 0.72), (1780.0, 6.8, 0.62), (2690.0, 5.5, 0.40)],
        ) * _apply_envelope_points(b1_n, [(0.0, 0.0), (0.20, 0.90), (0.85, 1.0), (1.0, 0.0)])
        _place(out, b1, 0.025, gain=0.88)

        # Rear mechanical stop clack
        stop = _modal_burst(
            rng,
            int(0.075 * SAMPLE_RATE),
            [(480.0, 0.46, 68.0), (1290.0, 0.42, 86.0), (2360.0, 0.30, 118.0)],
            noise_band=(780.0, 3100.0),
            noise_decay=112.0,
            noise_amp=0.45,
            attack_sec=0.0014,
        )
        _place(out, stop, 0.145, gain=0.95)

        # Forward return spring slam (brighter, harder lock-in)
        f_n = int(0.11 * SAMPLE_RATE)
        fwd = _resonate_bank(
            _band_noise(rng, f_n, 750.0, 3250.0, order=3),
            [(820.0, 6.0, 0.65), (1640.0, 6.8, 0.62), (2880.0, 5.2, 0.38)],
        ) * _apply_envelope_points(f_n, [(0.0, 0.0), (0.22, 0.92), (0.88, 1.0), (1.0, 0.0)])
        _place(out, fwd, 0.225, gain=0.80)

        lock = _modal_burst(
            rng,
            int(0.12 * SAMPLE_RATE),
            [(320.0, 0.56, 46.0), (880.0, 0.44, 64.0), (1760.0, 0.38, 86.0), (2640.0, 0.26, 112.0)],
            noise_band=(620.0, 3100.0),
            noise_decay=92.0,
            noise_amp=0.52,
            attack_sec=0.0012,
        )
        _place(out, lock, 0.305, gain=1.18)
        return _lowpass(out, 4350.0, order=3)

    return gen


def make_reload_shotgun_shell(variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        dur = 0.29 if variant == 1 else 0.32
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Plastic/brass hull sliding past loading gate
        sn = int(0.12 * SAMPLE_RATE)
        s_shift = 1.0 if variant == 1 else 1.09
        rub = _resonate_bank(
            _band_noise(rng, sn, 540.0, 2600.0, order=3),
            [(640.0 * s_shift, 5.5, 0.65), (1420.0 * s_shift, 6.2, 0.52), (2320.0 * s_shift, 4.8, 0.32)],
        ) * _apply_envelope_points(sn, [(0.0, 0.0), (0.25, 0.85), (0.85, 1.0), (1.0, 0.0)])
        _place(out, rub, 0.025, gain=0.80)

        # Crisp tube-spring retainer click-snap
        snap = _modal_burst(
            rng,
            int(0.11 * SAMPLE_RATE),
            [
                (390.0 * s_shift, 0.52, 54.0),
                (1080.0 * s_shift, 0.42, 76.0),
                (2040.0 * s_shift, 0.32, 102.0),
            ],
            noise_band=(620.0, 2900.0),
            noise_decay=98.0,
            noise_amp=0.46,
            attack_sec=0.0014,
        )
        _place(out, snap, 0.135 if variant == 1 else 0.155, gain=1.08)
        return _lowpass(out, 4100.0, order=3)

    return gen


def make_reload_shotgun_pump() -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = 1) -> np.ndarray:
        dur = 0.48
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Back-rack forend ("chck")
        rn1 = int(0.13 * SAMPLE_RATE)
        rack_back = _resonate_bank(
            _band_noise(rng, rn1, 460.0, 2650.0, order=3),
            [(490.0, 5.8, 0.78), (1180.0, 6.2, 0.64), (2180.0, 5.2, 0.42)],
        ) * _apply_envelope_points(rn1, [(0.0, 0.0), (0.18, 0.96), (0.85, 0.90), (1.0, 0.0)])
        _place(out, rack_back, 0.025, gain=0.98)

        stop = _modal_burst(
            rng,
            int(0.08 * SAMPLE_RATE),
            [(285.0, 0.54, 48.0), (760.0, 0.40, 68.0), (1680.0, 0.28, 92.0)],
            noise_band=(520.0, 2400.0),
            noise_decay=86.0,
            noise_amp=0.48,
            attack_sec=0.0015,
        )
        _place(out, stop, 0.13, gain=0.98)

        # Forward chamber slam ("clack-chunk")
        rn2 = int(0.12 * SAMPLE_RATE)
        rack_fwd = _resonate_bank(
            _band_noise(rng, rn2, 420.0, 2500.0, order=3),
            [(420.0, 5.6, 0.76), (1020.0, 6.0, 0.60), (1950.0, 5.0, 0.36)],
        ) * _apply_envelope_points(rn2, [(0.0, 0.0), (0.20, 0.90), (0.88, 1.0), (1.0, 0.0)])
        _place(out, rack_fwd, 0.23, gain=0.88)

        chunk = _modal_burst(
            rng,
            int(0.13 * SAMPLE_RATE),
            [(195.0, 0.64, 34.0), (540.0, 0.48, 52.0), (1280.0, 0.38, 76.0), (2180.0, 0.22, 104.0)],
            noise_band=(340.0, 2400.0),
            noise_decay=74.0,
            noise_amp=0.52,
            attack_sec=0.0014,
        )
        _place(out, chunk, 0.32, gain=1.22)
        return _lowpass(out, 4150.0, order=3)

    return gen


# ---------------------------------------------------------------------------
# UI Feedback (3 clips, ~0.065-0.165 s, dry tactical, zero sine beeps)
# ---------------------------------------------------------------------------


def make_ui_click() -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = 1) -> np.ndarray:
        dur = 0.066
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Crisp dry micro-switch press
        press = _modal_burst(
            rng,
            int(0.030 * SAMPLE_RATE),
            [(680.0, 0.46, 130.0), (1440.0, 0.38, 165.0), (2590.0, 0.28, 210.0)],
            noise_band=(850.0, 3400.0),
            noise_decay=190.0,
            noise_amp=0.52,
            attack_sec=0.0012,
        )
        _place(out, press, 0.004, gain=1.0)

        # Very subtle switch detent release tick
        rel = _modal_burst(
            rng,
            int(0.022 * SAMPLE_RATE),
            [(520.0, 0.28, 165.0), (1180.0, 0.22, 200.0)],
            noise_band=(650.0, 2600.0),
            noise_decay=220.0,
            noise_amp=0.32,
            attack_sec=0.0012,
        )
        _place(out, rel, 0.032, gain=0.45)
        return _lowpass(out, 4200.0, order=3)

    return gen


def make_ui_confirm() -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = 1) -> np.ndarray:
        dur = 0.145
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Subtle tactical double-tap latch confirm (dry ceramic/wood-metal detents, zero beep)
        t1 = _modal_burst(
            rng,
            int(0.048 * SAMPLE_RATE),
            [(390.0, 0.48, 88.0), (790.0, 0.36, 110.0), (1380.0, 0.26, 145.0)],
            noise_band=(550.0, 2400.0),
            noise_decay=135.0,
            noise_amp=0.44,
            attack_sec=0.0016,
        )
        t2 = _modal_burst(
            rng,
            int(0.068 * SAMPLE_RATE),
            [(560.0, 0.50, 74.0), (1120.0, 0.38, 92.0), (1960.0, 0.28, 128.0)],
            noise_band=(780.0, 3100.0),
            noise_decay=120.0,
            noise_amp=0.42,
            attack_sec=0.0016,
        )
        _place(out, t1, 0.006, gain=0.92)
        _place(out, t2, 0.062, gain=1.06)
        return _lowpass(out, 4100.0, order=3)

    return gen


def make_ui_error() -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = 1) -> np.ndarray:
        dur = 0.165
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)

        # Muted low wood/metal lock-out double-thud (NOT a shrill buzzer!)
        b1 = _modal_burst(
            rng,
            int(0.062 * SAMPLE_RATE),
            [(188.0, 0.56, 62.0), (355.0, 0.40, 78.0), (610.0, 0.26, 102.0)],
            noise_band=(240.0, 1150.0),
            noise_decay=92.0,
            noise_amp=0.48,
            attack_sec=0.0022,
        )
        b2 = _modal_burst(
            rng,
            int(0.082 * SAMPLE_RATE),
            [(148.0, 0.58, 52.0), (282.0, 0.42, 68.0), (495.0, 0.24, 92.0)],
            noise_band=(200.0, 960.0),
            noise_decay=82.0,
            noise_amp=0.44,
            attack_sec=0.0024,
        )
        _place(out, b1, 0.006, gain=1.0)
        _place(out, b2, 0.068, gain=0.92)
        return _lowpass(out, 1650.0, order=3)

    return gen


# ---------------------------------------------------------------------------
# Canonical 38-Clip Catalog
# ---------------------------------------------------------------------------


def build_catalog() -> List[ClipSpec]:
    specs: List[ClipSpec] = []

    def add_clip(
        category: str,
        owner: str,
        folder: str,
        filename: str,
        kind: str,
        variant: int,
        recipe_name: str,
        min_dur: float,
        max_dur: float,
        target_rms: float,
        generator: Callable[[np.random.Generator, int], np.ndarray],
        *,
        hp_hz: float = 28.0,
        fade_in_sec: float = 0.010,
        fade_out_sec: float = 0.022,
    ) -> None:
        stem = filename.removesuffix(".wav")
        specs.append(
            ClipSpec(
                clip_id=f"{owner}.{stem}",
                relative_path=f"Assets/_Project/Resources/Audio/{folder}/{filename}",
                category=category,
                archetype_or_surface=owner,
                kind=kind,
                variant=variant,
                recipe_name=recipe_name,
                min_duration_sec=min_dur,
                max_duration_sec=max_dur,
                target_rms=target_rms,
                hp_cutoff_hz=hp_hz,
                fade_in_sec=fade_in_sec,
                fade_out_sec=fade_out_sec,
                generator=generator,
            )
        )

    # Ambience: Day (6)
    for v in (1, 2):
        add_clip("ambience", "Day", "Ambience", f"amb_day_gust_foliage_{v:02d}.wav", "gust_foliage", v, "ambience.day.gust_foliage.v1", 1.9, 3.5, 0.068, make_amb_gust_foliage(v), hp_hz=32.0, fade_in_sec=0.065, fade_out_sec=0.14)
        add_clip("ambience", "Day", "Ambience", f"amb_day_metal_rattle_{v:02d}.wav", "metal_rattle", v, "ambience.day.metal_rattle.v1", 1.2, 2.4, 0.072, make_amb_metal_rattle(v), hp_hz=32.0, fade_in_sec=0.025, fade_out_sec=0.095)
        add_clip("ambience", "Day", "Ambience", f"amb_day_branch_creak_{v:02d}.wav", "branch_creak", v, "ambience.day.branch_creak.v1", 1.2, 2.6, 0.075, make_amb_branch_creak(v), hp_hz=32.0, fade_in_sec=0.030, fade_out_sec=0.095)

    # Ambience: Night (6)
    for v in (1, 2):
        add_clip("ambience", "Night", "Ambience", f"amb_night_gate_creak_{v:02d}.wav", "gate_creak", v, "ambience.night.gate_creak.v1", 1.5, 3.3, 0.068, make_amb_night_gate_creak(v), hp_hz=28.0, fade_in_sec=0.035, fade_out_sec=0.11)
        add_clip("ambience", "Night", "Ambience", f"amb_night_distant_thud_{v:02d}.wav", "distant_thud", v, "ambience.night.distant_thud.v1", 1.2, 2.8, 0.088, make_amb_night_distant_thud(v), hp_hz=22.0, fade_in_sec=0.020, fade_out_sec=0.14)
        add_clip("ambience", "Night", "Ambience", f"amb_night_draft_hush_{v:02d}.wav", "draft_hush", v, "ambience.night.draft_hush.v1", 1.8, 3.5, 0.055, make_amb_night_draft_hush(v), hp_hz=30.0, fade_in_sec=0.075, fade_out_sec=0.15)

    # Foley: Survival (6)
    for v in (1, 2):
        add_clip("foley", "Survival", "Foley", f"heartbeat_pulse_{v:02d}.wav", "heartbeat_pulse", v, "foley.survival.heartbeat_pulse.v1", 0.45, 0.60, 0.145, make_heartbeat_gen(v), hp_hz=22.0, fade_in_sec=0.012, fade_out_sec=0.035)
        add_clip("foley", "Survival", "Foley", f"breath_heavy_{v:02d}.wav", "breath_heavy", v, "foley.survival.breath_heavy.v1", 0.80, 1.35, 0.095, make_breath_gen("heavy", v), hp_hz=38.0, fade_in_sec=0.018, fade_out_sec=0.035)
    add_clip("foley", "Survival", "Foley", "breath_hold_in.wav", "breath_hold_in", 1, "foley.survival.breath_hold_in.v1", 0.62, 0.92, 0.082, make_breath_gen("hold_in", 1), hp_hz=38.0, fade_in_sec=0.018, fade_out_sec=0.032)
    add_clip("foley", "Survival", "Foley", "breath_hold_out.wav", "breath_hold_out", 1, "foley.survival.breath_hold_out.v1", 0.72, 1.10, 0.082, make_breath_gen("hold_out", 1), hp_hz=38.0, fade_in_sec=0.016, fade_out_sec=0.038)

    # Foley: Item-Use (9)
    for v in (1, 2):
        add_clip("foley", "ItemUse", "Foley", f"use_bandage_{v:02d}.wav", "use_bandage", v, "foley.item.use_bandage.v1", 0.72, 1.25, 0.095, make_use_bandage(v), hp_hz=36.0, fade_in_sec=0.010, fade_out_sec=0.028)
        add_clip("foley", "ItemUse", "Foley", f"use_medkit_{v:02d}.wav", "use_medkit", v, "foley.item.use_medkit.v1", 0.92, 1.45, 0.105, make_use_medkit(v), hp_hz=36.0, fade_in_sec=0.010, fade_out_sec=0.028)
        add_clip("foley", "ItemUse", "Foley", f"use_food_{v:02d}.wav", "use_food", v, "foley.item.use_food.v1", 0.80, 1.30, 0.105, make_use_food(v), hp_hz=34.0, fade_in_sec=0.010, fade_out_sec=0.028)
        add_clip("foley", "ItemUse", "Foley", f"use_drink_{v:02d}.wav", "use_drink", v, "foley.item.use_drink.v1", 0.88, 1.38, 0.105, make_use_drink(v), hp_hz=32.0, fade_in_sec=0.010, fade_out_sec=0.028)
    add_clip("foley", "ItemUse", "Foley", "use_antidote.wav", "use_antidote", 1, "foley.item.use_antidote.v1", 0.68, 1.12, 0.105, make_use_antidote(), hp_hz=36.0, fade_in_sec=0.010, fade_out_sec=0.028)

    # Foley: Weapon (8)
    add_clip("foley", "Weapon", "Foley", "weapon_equip_light.wav", "weapon_equip_light", 1, "foley.weapon.equip_light.v1", 0.24, 0.42, 0.105, make_weapon_equip(False), hp_hz=38.0, fade_in_sec=0.008, fade_out_sec=0.020)
    add_clip("foley", "Weapon", "Foley", "weapon_equip_heavy.wav", "weapon_equip_heavy", 1, "foley.weapon.equip_heavy.v1", 0.38, 0.58, 0.125, make_weapon_equip(True), hp_hz=30.0, fade_in_sec=0.008, fade_out_sec=0.022)
    add_clip("foley", "Weapon", "Foley", "reload_mag_out.wav", "reload_mag_out", 1, "foley.weapon.reload_mag_out.v1", 0.28, 0.46, 0.115, make_reload_mag(False), hp_hz=38.0, fade_in_sec=0.006, fade_out_sec=0.018)
    add_clip("foley", "Weapon", "Foley", "reload_mag_in.wav", "reload_mag_in", 1, "foley.weapon.reload_mag_in.v1", 0.30, 0.48, 0.125, make_reload_mag(True), hp_hz=34.0, fade_in_sec=0.006, fade_out_sec=0.018)
    add_clip("foley", "Weapon", "Foley", "reload_bolt_rack.wav", "reload_bolt_rack", 1, "foley.weapon.reload_bolt_rack.v1", 0.36, 0.56, 0.130, make_reload_bolt_rack(), hp_hz=36.0, fade_in_sec=0.006, fade_out_sec=0.018)
    for v in (1, 2):
        add_clip("foley", "Weapon", "Foley", f"reload_shotgun_shell_{v:02d}.wav", "reload_shotgun_shell", v, "foley.weapon.reload_shotgun_shell.v1", 0.22, 0.38, 0.115, make_reload_shotgun_shell(v), hp_hz=36.0, fade_in_sec=0.006, fade_out_sec=0.018)
    add_clip("foley", "Weapon", "Foley", "reload_shotgun_pump.wav", "reload_shotgun_pump", 1, "foley.weapon.reload_shotgun_pump.v1", 0.38, 0.56, 0.135, make_reload_shotgun_pump(), hp_hz=30.0, fade_in_sec=0.006, fade_out_sec=0.020)

    # UI (3)
    add_clip("ui", "UI", "UI", "ui_click.wav", "ui_click", 1, "ui.click.v1", 0.055, 0.095, 0.095, make_ui_click(), hp_hz=45.0, fade_in_sec=0.0025, fade_out_sec=0.010)
    add_clip("ui", "UI", "UI", "ui_confirm.wav", "ui_confirm", 1, "ui.confirm.v1", 0.11, 0.19, 0.105, make_ui_confirm(), hp_hz=40.0, fade_in_sec=0.0030, fade_out_sec=0.014)
    add_clip("ui", "UI", "UI", "ui_error.wav", "ui_error", 1, "ui.error.v1", 0.12, 0.22, 0.110, make_ui_error(), hp_hz=35.0, fade_in_sec=0.0030, fade_out_sec=0.016)

    return specs


def _is_managed_entry(relative_path: str) -> bool:
    norm = relative_path.replace("\\", "/")
    return any(norm.startswith(prefix) for prefix in MANAGED_PREFIXES)


def build_bank(repo_root: Path) -> Dict[str, object]:
    specs = build_catalog()
    new_entries: List[Dict[str, object]] = []
    total_raw_bytes = 0
    total_duration_sec = 0.0

    for spec in specs:
        seed = stable_seed(spec.clip_id)
        rng = np.random.default_rng(seed)
        raw = spec.generator(rng, spec.variant)
        samples = finalize_clip(
            raw,
            spec.target_rms,
            hp_cutoff_hz=spec.hp_cutoff_hz,
            fade_in_sec=spec.fade_in_sec,
            fade_out_sec=spec.fade_out_sec,
        )
        dur_sec = len(samples) / float(SAMPLE_RATE)
        if not (spec.min_duration_sec <= dur_sec <= spec.max_duration_sec):
            raise ValueError(
                f"{spec.clip_id}: duration {dur_sec:.3f}s outside [{spec.min_duration_sec}, {spec.max_duration_sec}]"
            )

        out_path = repo_root / Path(spec.relative_path)
        write_wav_pcm16_mono(out_path, samples, SAMPLE_RATE)
        total_raw_bytes += out_path.stat().st_size
        total_duration_sec += dur_sec

        recommended_load = "DecompressOnLoad" if dur_sec <= LOAD_TYPE_THRESHOLD_SEC else "CompressedInMemory"
        new_entries.append(
            {
                "relativePath": spec.relative_path,
                "category": spec.category,
                "archetypeOrSurface": spec.archetype_or_surface,
                "sourceType": "cc0_procedural_dsp_recipe",
                "license": "CC0-1.0",
                "sourceRef": f"recipe:{spec.recipe_name}|id:{spec.clip_id}|seed:{seed}",
                "targetRms": round(spec.target_rms, 4),
                "maxPeakLinear": MAX_PEAK_LINEAR,
                "minDurationSec": spec.min_duration_sec,
                "maxDurationSec": spec.max_duration_sec,
                "recommendedLoadType": recommended_load,
            }
        )

    new_entries.sort(key=lambda e: str(e["relativePath"]))

    manifest_path = repo_root / "Tools" / "Audio" / "audio_manifest.json"
    if manifest_path.exists():
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        existing_entries = [
            e for e in manifest.get("entries", []) if not _is_managed_entry(str(e.get("relativePath", "")))
        ]
    else:
        manifest = {
            "schemaVersion": 1,
            "pathConvention": "Repository-relative path under Assets/_Project/Resources/Audio/...wav",
            "license": "CC0-1.0",
            "sourceType": "cc0_procedural_dsp_recipe",
            "format": {
                "channels": CHANNELS,
                "sampleRate": SAMPLE_RATE,
                "sampleWidthBits": SAMPLE_WIDTH_BYTES * 8,
                "encoding": "PCM_S16LE",
            },
        }
        existing_entries = []

    merged_entries = existing_entries + new_entries
    manifest["clipCount"] = len(merged_entries)
    manifest["entries"] = merged_entries
    manifest_path.parent.mkdir(parents=True, exist_ok=True)
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")

    est_vorbis_mb_96k = (total_duration_sec * (96_000.0 / 8.0)) / (1024.0 * 1024.0)
    return {
        "newClipCount": len(new_entries),
        "preservedClipCount": len(existing_entries),
        "totalClipCount": len(merged_entries),
        "newDurationSec": round(total_duration_sec, 3),
        "newRawMB": round(total_raw_bytes / (1024.0 * 1024.0), 3),
        "newEstimatedVorbis96kMB": round(est_vorbis_mb_96k, 3),
        "manifestPath": str(manifest_path),
    }


def main() -> int:
    parser = argparse.ArgumentParser(description="Build deterministic CC0-1.0 ZSE ambience, foley & UI WAV bank.")
    parser.add_argument(
        "--repo-root",
        type=Path,
        default=Path(__file__).resolve().parents[2],
        help="Repository/worktree root (default: two directories above Tools/Audio).",
    )
    args = parser.parse_args()
    summary = build_bank(args.repo_root.resolve())
    print(
        f"Built {summary['newClipCount']} new clips (preserved {summary['preservedClipCount']}, "
        f"total={summary['totalClipCount']}) | new_duration={summary['newDurationSec']:.2f}s | "
        f"new_raw={summary['newRawMB']:.2f} MB | new_est_vorbis_96k={summary['newEstimatedVorbis96kMB']:.2f} MB"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
