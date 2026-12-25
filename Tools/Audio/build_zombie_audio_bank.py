#!/usr/bin/env python3
"""Deterministic CC0-1.0 biological-acoustic DSP generator for ZSE zombie & footstep audio.

Generates 177 mono 44100 Hz 16-bit PCM WAV clips under:
  Assets/_Project/Resources/Audio/Zombies/**
  Assets/_Project/Resources/Audio/Footsteps/**
and writes Tools/Audio/audio_manifest.json.

License: CC0-1.0 (100% original procedural DSP synthesis, zero external samples).
No Unity .meta files are created here; Unity generates them on import.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import wave
from dataclasses import dataclass
from pathlib import Path
from typing import Callable, Dict, List, Sequence, Tuple

import numpy as np
from scipy import signal

SAMPLE_RATE = 44100
CHANNELS = 1
SAMPLE_WIDTH_BYTES = 2
MAX_PEAK_LINEAR = 0.835  # <= -1.56 dBFS (strictly <= 0.84 and << 0.92 audit limit)
MIN_FADE_IN_SEC = 0.0085
MIN_FADE_OUT_SEC = 0.015
LOAD_TYPE_THRESHOLD_SEC = 0.60


@dataclass(frozen=True)
class ClipSpec:
    clip_id: str
    relative_path: str
    category: str  # "vocal" | "ambient" | "footstep" | "foley"
    archetype_or_surface: str
    kind: str
    variant: int
    recipe_name: str
    min_duration_sec: float
    max_duration_sec: float
    target_rms: float
    generator: Callable[[np.random.Generator, int], np.ndarray]


def stable_seed(clip_id: str) -> int:
    digest = hashlib.sha256(f"zse-audio-v1:{clip_id}".encode("utf-8")).digest()
    return int.from_bytes(digest[:4], byteorder="big", signed=False)


def _smooth_noise(
    rng: np.random.Generator, n: int, cutoff_hz: float, sr: int = SAMPLE_RATE
) -> np.ndarray:
    """Low-frequency smooth organic modulation signal normalized roughly to [-1, 1]."""
    raw = rng.standard_normal(n + 256)
    nyq = sr * 0.5
    wn = float(np.clip(cutoff_hz / nyq, 1e-4, 0.95))
    sos = signal.butter(2, wn, btype="low", output="sos")
    out = signal.sosfilt(sos, raw)[256:]
    std = float(np.std(out))
    if std > 1e-9:
        out = out / (2.5 * std)
    return np.clip(out, -1.2, 1.2)


def _band_noise(
    rng: np.random.Generator,
    n: int,
    low_hz: float,
    high_hz: float,
    order: int = 3,
    sr: int = SAMPLE_RATE,
) -> np.ndarray:
    """Band-limited noise normalized to unit RMS."""
    raw = rng.standard_normal(n + 512)
    nyq = sr * 0.5
    lo = float(np.clip(low_hz / nyq, 1e-4, 0.94))
    hi = float(np.clip(high_hz / nyq, lo + 1e-3, 0.98))
    sos = signal.butter(order, [lo, hi], btype="band", output="sos")
    out = signal.sosfilt(sos, raw)[512:]
    rms = float(np.sqrt(np.mean(out * out)))
    if rms > 1e-9:
        out /= rms
    return out


def _lowpass(x: np.ndarray, cutoff_hz: float, order: int = 3, sr: int = SAMPLE_RATE) -> np.ndarray:
    wn = float(np.clip(cutoff_hz / (sr * 0.5), 1e-4, 0.98))
    sos = signal.butter(order, wn, btype="low", output="sos")
    return signal.sosfilt(sos, x)


def _highpass(x: np.ndarray, cutoff_hz: float, order: int = 2, sr: int = SAMPLE_RATE) -> np.ndarray:
    wn = float(np.clip(cutoff_hz / (sr * 0.5), 1e-4, 0.95))
    sos = signal.butter(order, wn, btype="high", output="sos")
    return signal.sosfilt(sos, x)


def _bandpass(
    x: np.ndarray, low_hz: float, high_hz: float, order: int = 3, sr: int = SAMPLE_RATE
) -> np.ndarray:
    nyq = sr * 0.5
    lo = float(np.clip(low_hz / nyq, 1e-4, 0.94))
    hi = float(np.clip(high_hz / nyq, lo + 1e-3, 0.98))
    sos = signal.butter(order, [lo, hi], btype="band", output="sos")
    return signal.sosfilt(sos, x)


def _peaking_eq_coeffs(freq_hz: float, q: float, gain_db: float, sr: int = SAMPLE_RATE) -> Tuple[np.ndarray, np.ndarray]:
    freq = float(np.clip(freq_hz, 30.0, sr * 0.46))
    q = max(0.3, float(q))
    a_lin = 10.0 ** (gain_db / 40.0)
    w0 = 2.0 * math.pi * freq / sr
    alpha = math.sin(w0) / (2.0 * q)
    cos_w0 = math.cos(w0)

    b0 = 1.0 + alpha * a_lin
    b1 = -2.0 * cos_w0
    b2 = 1.0 - alpha * a_lin
    a0 = 1.0 + alpha / a_lin
    a1 = -2.0 * cos_w0
    a2 = 1.0 - alpha / a_lin
    b = np.array([b0, b1, b2], dtype=np.float64) / a0
    a = np.array([1.0, a1 / a0, a2 / a0], dtype=np.float64)
    return b, a


def _resonator_coeffs(freq_hz: float, bw_hz: float, sr: int = SAMPLE_RATE) -> Tuple[np.ndarray, np.ndarray]:
    """Klatt-style two-pole formant resonator normalized near unit peak."""
    freq = float(np.clip(freq_hz, 40.0, sr * 0.46))
    bw = float(np.clip(bw_hz, 20.0, freq * 1.2 + 80.0))
    r = math.exp(-math.pi * bw / sr)
    theta = 2.0 * math.pi * freq / sr
    a1 = -2.0 * r * math.cos(theta)
    a2 = r * r
    b0 = 1.0 - r
    # Mild gain compensation for wider/higher formants so bank stays balanced
    b = np.array([b0, 0.0, -b0 * r * 0.35], dtype=np.float64)
    a = np.array([1.0, a1, a2], dtype=np.float64)
    return b, a


def _apply_envelope_points(n: int, points: Sequence[Tuple[float, float]]) -> np.ndarray:
    """Piecewise smooth cosine-interpolated envelope over normalized time [0, 1]."""
    t = np.linspace(0.0, 1.0, n, endpoint=False)
    xs = np.array([p[0] for p in points], dtype=np.float64)
    ys = np.array([p[1] for p in points], dtype=np.float64)
    out = np.empty(n, dtype=np.float64)
    out[:] = ys[-1]
    out[t <= xs[0]] = ys[0]
    for i in range(len(xs) - 1):
        x0, x1 = xs[i], xs[i + 1]
        y0, y1 = ys[i], ys[i + 1]
        mask = (t >= x0) & (t <= x1)
        if x1 > x0 and np.any(mask):
            u = (t[mask] - x0) / (x1 - x0)
            s = 0.5 - 0.5 * np.cos(math.pi * u)
            out[mask] = y0 + (y1 - y0) * s
    return out


def _apply_pitch_points(n: int, points: Sequence[Tuple[float, float]]) -> np.ndarray:
    """Log-frequency smooth contour over normalized time [0, 1]."""
    log_pts = [(x, math.log(max(20.0, y))) for x, y in points]
    return np.exp(_apply_envelope_points(n, log_pts))


VOWEL_FORMANTS: Dict[str, Tuple[Tuple[float, float], ...]] = {
    # (freq_hz, bandwidth_hz) for F1..F4
    "ah": ((720.0, 95.0), (1180.0, 125.0), (2480.0, 175.0), (3400.0, 250.0)),
    "ae": ((690.0, 100.0), (1720.0, 140.0), (2540.0, 185.0), (3480.0, 260.0)),
    "eh": ((540.0, 85.0), (1820.0, 130.0), (2580.0, 170.0), (3460.0, 250.0)),
    "ih": ((340.0, 75.0), (2180.0, 140.0), (2880.0, 200.0), (3620.0, 270.0)),
    "oh": ((460.0, 80.0), (820.0, 105.0), (2360.0, 170.0), (3280.0, 250.0)),
    "uh": ((360.0, 75.0), (680.0, 105.0), (2240.0, 165.0), (3140.0, 240.0)),
    "er": ((500.0, 90.0), (1320.0, 130.0), (1850.0, 155.0), (3080.0, 240.0)),
    "oo": ((310.0, 70.0), (740.0, 95.0), (2280.0, 160.0), (3180.0, 240.0)),
}


def _interpolate_formants(
    n: int,
    keyframes: Sequence[Tuple[float, str]],
    scale: float,
    rng: np.random.Generator,
) -> Tuple[np.ndarray, np.ndarray]:
    """Return (freqs[n, 4], bws[n, 4]) trajectories across normalized time."""
    t = np.linspace(0.0, 1.0, n, endpoint=False)
    xs = np.array([kf[0] for kf in keyframes], dtype=np.float64)
    freqs = np.zeros((n, 4), dtype=np.float64)
    bws = np.zeros((n, 4), dtype=np.float64)
    drift = 1.0 + 0.035 * _smooth_noise(rng, n, 4.5)
    for f_idx in range(4):
        yf = np.array([VOWEL_FORMANTS[kf[1]][f_idx][0] * scale for kf in keyframes])
        yb = np.array([VOWEL_FORMANTS[kf[1]][f_idx][1] * max(0.85, scale) for kf in keyframes])
        freqs[:, f_idx] = np.interp(t, xs, yf) * drift
        bws[:, f_idx] = np.interp(t, xs, yb)
    return freqs, bws


def synthesize_glottal_source(
    rng: np.random.Generator,
    f0_curve: np.ndarray,
    *,
    jitter_amt: float = 0.022,
    shimmer_amt: float = 0.10,
    subharm_mix: float = 0.40,
    fry_rate_hz: float = 28.0,
    fry_depth: float = 0.25,
    open_quotient: float = 0.66,
    drive: float = 1.15,
    sr: int = SAMPLE_RATE,
) -> Tuple[np.ndarray, np.ndarray]:
    """LF-inspired asymmetric glottal flow derivative with micro-jitter, shimmer & vocal fry.

    Returns (glottal_excitation, instantaneous_phase_cycles).
    """
    n = len(f0_curve)
    jitter = _smooth_noise(rng, n, 18.0, sr)
    slow_drift = _smooth_noise(rng, n, 3.8, sr)
    f_inst = f0_curve * (1.0 + jitter_amt * jitter + 0.012 * slow_drift)
    f_inst = np.clip(f_inst, 24.0, sr * 0.22)

    cycles = np.cumsum(f_inst / sr)
    cycle_idx = np.floor(cycles).astype(np.int64)
    phi = cycles - cycle_idx

    # LF-like asymmetric pulse derivative (open phase rise + sharper closing negative spike)
    oq = float(np.clip(open_quotient, 0.42, 0.85))
    tp = oq * 0.68
    te = oq

    g = np.zeros(n, dtype=np.float64)
    m_open = phi < tp
    if np.any(m_open):
        u = phi[m_open] / tp
        g[m_open] = 0.55 * np.sin(math.pi * u)

    m_close = (phi >= tp) & (phi < te)
    if np.any(m_close):
        u = (phi[m_close] - tp) / max(1e-4, te - tp)
        # Sharp negative derivative spike right before glottal closure
        g[m_close] = -0.95 * (np.sin(math.pi * 0.5 * u) ** 1.45) - 0.18 * (u ** 3)

    m_ret = phi >= te
    if np.any(m_ret):
        u = (phi[m_ret] - te) / max(1e-4, 1.0 - te)
        g[m_ret] = -0.35 * np.exp(-6.5 * u)

    # Sub-harmonic diplophonia / vocal fry (f0/2 period doubling + occasional f0/3 accent)
    sub_gain = np.ones(n, dtype=np.float64)
    if subharm_mix > 0.0:
        odd = (cycle_idx & 1).astype(np.float64)
        mod3 = ((cycle_idx % 3) == 0).astype(np.float64)
        sub_gain *= 1.0 - subharm_mix * (0.58 * odd + 0.18 * mod3)
        # Slight phase-shifted second harmonic excitation for guttural crackle
        g += 0.24 * subharm_mix * np.sin(2.0 * math.pi * (cycles * 0.5)) * np.clip(g * 1.4, -1.0, 1.0)

    # Per-cycle shimmer & slow organic amplitude tremor
    shimmer = 1.0 + shimmer_amt * _smooth_noise(rng, n, 24.0, sr)
    g *= np.clip(sub_gain * shimmer, 0.12, 1.6)

    # Ventricular (false vocal fold) low-frequency raspy AM
    if fry_depth > 0.0:
        t = np.arange(n, dtype=np.float64) / sr
        fry_jitter = _smooth_noise(rng, n, 7.0, sr)
        fry_phase = 2.0 * math.pi * np.cumsum((fry_rate_hz * (1.0 + 0.22 * fry_jitter)) / sr)
        fry_env = 1.0 - fry_depth * (0.5 + 0.5 * np.sin(fry_phase))
        g *= fry_env

    # Mild asymmetric vocal-fold saturation for warm biological grit
    if drive > 1.0:
        g = np.tanh(drive * (g + 0.08 * g * g)) / math.tanh(drive)
    g -= np.mean(g)
    rms = float(np.sqrt(np.mean(g * g)))
    if rms > 1e-9:
        g /= rms
    return g, cycles


def apply_formant_bank(
    excitation: np.ndarray,
    freqs: np.ndarray,
    bws: np.ndarray,
    gains: Sequence[float] = (1.0, 0.68, 0.40, 0.22),
    hop: int = 256,
    sr: int = SAMPLE_RATE,
) -> np.ndarray:
    """Click-free time-varying 4-formant parallel resonator bank via overlap-add."""
    n = len(excitation)
    win_len = hop * 2
    window = np.hanning(win_len + 1)[:-1]  # periodic Hann sums cleanly at 50% overlap
    pad = hop
    out = np.zeros(n, dtype=np.float64)
    norm = np.zeros(n, dtype=np.float64)

    for start in range(-hop, n, hop):
        end = start + win_len
        src_start = max(0, start - pad)
        src_end = min(n, end)
        if src_end <= 0 or src_start >= n:
            continue
        seg = excitation[src_start:src_end]
        mid = int(np.clip(start + hop, 0, n - 1))

        filtered = np.zeros(len(seg), dtype=np.float64)
        for fi in range(4):
            b, a = _resonator_coeffs(freqs[mid, fi], bws[mid, fi], sr)
            filtered += gains[fi] * signal.lfilter(b, a, seg)

        # Slice the exact active window [start, end)
        lead = max(0, start - src_start)
        left_zero = max(0, -start)
        right_valid = min(win_len, n - start)
        piece = filtered[lead : lead + (right_valid - left_zero)]
        w_slice = window[left_zero:right_valid]
        out_start = max(0, start)
        out_end = out_start + len(piece)
        out[out_start:out_end] += piece * w_slice
        norm[out_start:out_end] += w_slice

    valid = norm > 1e-6
    out[valid] /= norm[valid]
    return out


def synthesize_wet_rattle(
    rng: np.random.Generator, n: int, density_hz: float = 28.0, low_hz: float = 950.0, high_hz: float = 3200.0
) -> np.ndarray:
    """Stochastic mucus/saliva micro-bubbles & wet throat rattle."""
    out = np.zeros(n, dtype=np.float64)
    count = max(1, int((n / SAMPLE_RATE) * density_hz))
    positions = rng.integers(0, max(1, n - 450), size=count)
    for pos in positions:
        dur = int(rng.integers(int(0.003 * SAMPLE_RATE), int(0.014 * SAMPLE_RATE)))
        if pos + dur >= n:
            dur = n - pos - 1
        if dur < 16:
            continue
        t = np.arange(dur, dtype=np.float64) / SAMPLE_RATE
        f0 = float(rng.uniform(low_hz, high_hz))
        f1 = f0 * float(rng.uniform(0.65, 1.45))
        phase = 2.0 * math.pi * np.cumsum(np.linspace(f0, f1, dur) / SAMPLE_RATE)
        amp = float(rng.uniform(0.25, 1.0))
        decay = float(rng.uniform(220.0, 520.0))
        env = np.sin(np.linspace(0.0, math.pi, dur)) * np.exp(-decay * t)
        grain = amp * env * (0.72 * np.sin(phase) + 0.28 * rng.standard_normal(dur))
        out[pos : pos + dur] += grain
    rms = float(np.sqrt(np.mean(out * out)))
    if rms > 1e-9:
        out /= rms
    return _bandpass(out, max(350.0, low_hz * 0.7), min(5200.0, high_hz * 1.25), order=2)


def apply_short_reverb(
    x: np.ndarray, wet: float = 0.14, room_scale: float = 1.0, sr: int = SAMPLE_RATE
) -> np.ndarray:
    """Tight early-reflection cavity reverb (keeps Unity 3D audio punchy)."""
    if wet <= 1e-4:
        return x
    n = len(x)
    y = np.zeros(n, dtype=np.float64)
    # Prime-like short tap delays (ms)
    taps = [
        (11.3, 0.42),
        (17.9, -0.34),
        (26.7, 0.28),
        (37.1, -0.22),
        (49.3, 0.17),
        (63.7, -0.12),
    ]
    for ms, gain in taps:
        delay = int(ms * room_scale * sr / 1000.0)
        if 0 < delay < n:
            y[delay:] += gain * x[: n - delay]
    # Soft damped tail low-pass so reflections sound like air/walls, not metallic flutter
    y = _lowpass(y, 3400.0, order=2, sr=sr)
    return (1.0 - wet) * x + wet * y


def apply_gasmask_filter(x: np.ndarray, sr: int = SAMPLE_RATE) -> np.ndarray:
    """Riot gas-mask + tactical helmet cavity resonance applied to ALL Riot vocals."""
    # Bandpass 280-1600 Hz removes sub boom and crisp unprotected lip highs
    y = _bandpass(x, 280.0, 1600.0, order=4, sr=sr)
    # Resonant plastic/filter cavity peak around 850 Hz
    b1, a1 = _peaking_eq_coeffs(850.0, q=3.8, gain_db=9.5, sr=sr)
    y = signal.lfilter(b1, a1, y)
    # Subtle helmet interior box resonance around 430 Hz
    b2, a2 = _peaking_eq_coeffs(430.0, q=2.7, gain_db=4.5, sr=sr)
    y = signal.lfilter(b2, a2, y)
    # Mild diaphragm/valve saturation
    y = 0.72 * y + 0.28 * np.tanh(2.1 * y) / math.tanh(2.1)
    # Gentle safety rolloff above 1950 Hz
    y = _lowpass(y, 1950.0, order=2, sr=sr)
    return y


def _render_vocal(
    rng: np.random.Generator,
    duration_sec: float,
    *,
    f0_pts: Sequence[Tuple[float, float]],
    amp_pts: Sequence[Tuple[float, float]],
    vowel_kfs: Sequence[Tuple[float, str]],
    formant_scale: float = 1.0,
    formant_gains: Sequence[float] = (0.94, 0.84, 0.52, 0.28),
    subharm_mix: float = 0.40,
    fry_rate_hz: float = 28.0,
    fry_depth: float = 0.26,
    jitter_amt: float = 0.024,
    shimmer_amt: float = 0.11,
    open_quotient: float = 0.66,
    drive: float = 1.25,
    breath_mix: float = 0.30,
    breath_band: Tuple[float, float] = (550.0, 3200.0),
    rattle_mix: float = 0.16,
    rattle_density: float = 26.0,
    sub_chest_mix: float = 0.0,
    vibrato_hz: float = 0.0,
    vibrato_depth: float = 0.0,
    tremolo_hz: float = 0.0,
    tremolo_depth: float = 0.0,
    reverb_wet: float = 0.10,
    reverb_scale: float = 1.0,
    gasmask: bool = False,
    voiced_mix: float = 1.0,
) -> np.ndarray:
    n = int(round(duration_sec * SAMPLE_RATE))
    t = np.arange(n, dtype=np.float64) / SAMPLE_RATE

    f0 = _apply_pitch_points(n, f0_pts)
    if vibrato_hz > 0.0 and vibrato_depth > 0.0:
        v_jit = 1.0 + 0.15 * _smooth_noise(rng, n, 4.0)
        v_phase = 2.0 * math.pi * np.cumsum((vibrato_hz * v_jit) / SAMPLE_RATE)
        f0 = f0 * (1.0 + vibrato_depth * np.sin(v_phase))

    amp = _apply_envelope_points(n, amp_pts)
    if tremolo_hz > 0.0 and tremolo_depth > 0.0:
        tr_phase = 2.0 * math.pi * tremolo_hz * t
        amp = amp * (1.0 - tremolo_depth * (0.5 + 0.5 * np.sin(tr_phase)))

    glottal, cycles = synthesize_glottal_source(
        rng,
        f0,
        jitter_amt=jitter_amt,
        shimmer_amt=shimmer_amt,
        subharm_mix=subharm_mix,
        fry_rate_hz=fry_rate_hz,
        fry_depth=fry_depth,
        open_quotient=open_quotient,
        drive=drive,
    )

    # Breath aspiration modulated weakly by glottal phase for cohesive throat physics
    breath_raw = _band_noise(rng, n, breath_band[0], breath_band[1], order=3)
    breath_mod = 0.65 + 0.35 * np.sin(2.0 * math.pi * cycles)
    breath = breath_raw * breath_mod * (0.78 + 0.22 * _smooth_noise(rng, n, 9.0))

    freqs, bws = _interpolate_formants(n, vowel_kfs, formant_scale, rng)
    exc = voiced_mix * glottal + 0.42 * breath_mix * breath
    vocal = apply_formant_bank(exc, freqs, bws, gains=formant_gains)
    vocal_rms = float(np.sqrt(np.mean(vocal * vocal)))
    if vocal_rms > 1e-9:
        vocal /= vocal_rms

    # Add outer turbulent aspiration/fricative breath so whispers & pants carry air
    air_layer = _band_noise(rng, n, breath_band[0], min(4800.0, breath_band[1] * 1.15), order=3)
    mix = vocal + breath_mix * 0.55 * air_layer

    # Optional wet phlegm/mucus rattle
    if rattle_mix > 0.0:
        rattle = synthesize_wet_rattle(rng, n, density_hz=rattle_density)
        mix += rattle_mix * rattle * (0.65 + 0.35 * np.clip(amp * 1.3, 0.0, 1.0))

    # Optional Bruiser sub-bass chest resonator (55-110 Hz, coherent with f0!)
    if sub_chest_mix > 0.0:
        chest_freq = np.clip(f0, 50.0, 110.0)
        chest_phase = 2.0 * math.pi * np.cumsum(chest_freq / SAMPLE_RATE)
        chest = 0.72 * np.sin(chest_phase) + 0.28 * np.sin(2.0 * chest_phase + 0.3)
        chest = _lowpass(chest, 120.0, order=3)
        mix += sub_chest_mix * chest

    mix *= amp
    if gasmask:
        mix = apply_gasmask_filter(mix)
    if reverb_wet > 0.0:
        mix = apply_short_reverb(mix, wet=reverb_wet, room_scale=reverb_scale)
    return mix


def finalize_clip(
    raw: np.ndarray,
    target_rms: float,
    *,
    hp_cutoff_hz: float = 28.0,
    fade_in_sec: float = 0.010,
    fade_out_sec: float = 0.020,
    max_peak: float = MAX_PEAK_LINEAR,
) -> np.ndarray:
    """Clean DC, apply high-pass, smooth soft-limit, normalize RMS, and apply click-free fades."""
    x = np.asarray(raw, dtype=np.float64)
    if not np.all(np.isfinite(x)):
        x = np.nan_to_num(x, nan=0.0, posinf=0.0, neginf=0.0)
    x = x - np.mean(x)
    if hp_cutoff_hz > 0.0 and len(x) > 64:
        x = _highpass(x, hp_cutoff_hz, order=2)

    n = len(x)
    fi = max(int(math.ceil(MIN_FADE_IN_SEC * SAMPLE_RATE)), int(round(fade_in_sec * SAMPLE_RATE)))
    fo = max(int(math.ceil(MIN_FADE_OUT_SEC * SAMPLE_RATE)), int(round(fade_out_sec * SAMPLE_RATE)))
    fi = min(fi, n // 4)
    fo = min(fo, n // 3)
    if fi > 0:
        w_in = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, fi, endpoint=True))
        x[:fi] *= w_in
    if fo > 0:
        w_out = 0.5 + 0.5 * np.cos(np.linspace(0.0, math.pi, fo, endpoint=True))
        x[-fo:] *= w_out

    rms = float(np.sqrt(np.mean(x * x)))
    if rms < 1e-8:
        raise ValueError("Synthesized clip is effectively silent")

    # Normalize toward target RMS, softly saturate hot crests so transients stay rich without clipping
    gain = target_rms / rms
    y = x * gain
    peak = float(np.max(np.abs(y)))
    if peak > 0.72:
        knee = 0.62
        mag = np.abs(y)
        above = mag > knee
        if np.any(above):
            excess = (mag[above] - knee) / max(1e-6, max_peak - knee)
            mag_out = knee + (max_peak - knee) * np.tanh(excess * 1.15)
            y[above] = np.sign(y[above]) * mag_out
        # One gentle makeup pass if limiter pulled RMS noticeably low
        rms2 = float(np.sqrt(np.mean(y * y)))
        if rms2 < target_rms * 0.80 and float(np.max(np.abs(y))) < max_peak:
            scale = min(target_rms / max(1e-9, rms2), max_peak / max(1e-9, float(np.max(np.abs(y)))))
            y *= scale

    # Hard peak safety guard <= max_peak (-1.56 dBFS)
    peak = float(np.max(np.abs(y)))
    if peak > max_peak:
        y *= max_peak / peak

    # Re-ensure zero boundary & negligible DC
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


def write_wav_pcm16_mono(path: Path, samples: np.ndarray, sr: int = SAMPLE_RATE) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    pcm = np.rint(np.clip(samples, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(CHANNELS)
        wf.setsampwidth(SAMPLE_WIDTH_BYTES)
        wf.setframerate(sr)
        wf.writeframes(pcm.tobytes())


# ---------------------------------------------------------------------------
# Archetype Vocal Recipes
# ---------------------------------------------------------------------------


def make_walker_gen(kind: str, variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    vowel_sets = [
        [(0.0, "uh"), (0.45, "oh"), (1.0, "er")],
        [(0.0, "oh"), (0.35, "ah"), (0.75, "er"), (1.0, "uh")],
        [(0.0, "er"), (0.50, "uh"), (1.0, "oh")],
        [(0.0, "ah"), (0.40, "er"), (1.0, "uh")],
    ]

    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        scale = float(rng.uniform(0.90, 1.05))
        base = float(rng.uniform(74.0, 108.0))
        vkfs = vowel_sets[(variant - 1) % len(vowel_sets)]
        if kind == "idle":
            dur = float(rng.uniform(0.82, 1.32))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.10), (0.28, base * 1.02), (0.72, base * 0.80), (1.0, base * 0.64)],
                amp_pts=[(0.0, 0.0), (0.14, 0.85), (0.52, 0.95), (0.82, 0.45), (1.0, 0.0)],
                vowel_kfs=vkfs, formant_scale=scale,
                subharm_mix=0.48, fry_rate_hz=float(rng.uniform(22.0, 32.0)), fry_depth=0.28,
                breath_mix=0.38, breath_band=(480.0, 2600.0), rattle_mix=0.22, reverb_wet=0.10,
            )
        if kind == "investigate":
            dur = float(rng.uniform(0.68, 1.04))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 0.90), (0.34, base * 1.34), (0.66, base * 1.18), (1.0, base * 0.78)],
                amp_pts=[(0.0, 0.0), (0.12, 0.70), (0.36, 1.0), (0.62, 0.35), (0.78, 0.72), (1.0, 0.0)],
                vowel_kfs=[(0.0, "uh"), (0.38, "oh"), (0.72, "er"), (1.0, "uh")],
                formant_scale=scale, subharm_mix=0.42, fry_rate_hz=26.0, fry_depth=0.22,
                breath_mix=0.36, breath_band=(550.0, 2900.0), rattle_mix=0.18, reverb_wet=0.10,
            )
        if kind == "aggro":
            dur = float(rng.uniform(0.72, 1.12))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.18), (0.16, base * 1.56), (0.55, base * 1.24), (1.0, base * 0.76)],
                amp_pts=[(0.0, 0.0), (0.06, 1.0), (0.48, 0.92), (0.80, 0.56), (1.0, 0.0)],
                vowel_kfs=[(0.0, "er"), (0.28, "ah"), (0.70, "ae"), (1.0, "er")],
                formant_scale=scale, subharm_mix=0.52, fry_rate_hz=float(rng.uniform(28.0, 38.0)),
                fry_depth=0.34, drive=1.65, breath_mix=0.34, breath_band=(620.0, 3400.0),
                rattle_mix=0.20, reverb_wet=0.12,
            )
        if kind == "chase":
            dur = float(rng.uniform(0.58, 0.92))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.26), (0.30, base * 1.12), (0.72, base * 0.88), (1.0, base * 0.72)],
                amp_pts=[(0.0, 0.0), (0.10, 0.95), (0.48, 0.80), (0.76, 0.62), (1.0, 0.0)],
                vowel_kfs=[(0.0, "oh"), (0.45, "er"), (1.0, "uh")],
                formant_scale=scale, subharm_mix=0.46, fry_rate_hz=30.0, fry_depth=0.26,
                drive=1.45, breath_mix=0.42, breath_band=(560.0, 3100.0), rattle_mix=0.18,
                reverb_wet=0.08,
            )
        if kind == "attack":
            dur = float(rng.uniform(0.42, 0.66))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.48), (0.20, base * 1.62), (0.58, base * 1.05), (1.0, base * 0.68)],
                amp_pts=[(0.0, 0.0), (0.05, 1.0), (0.30, 0.95), (0.65, 0.48), (1.0, 0.0)],
                vowel_kfs=[(0.0, "ah"), (0.35, "eh"), (1.0, "er")],
                formant_scale=scale, subharm_mix=0.50, fry_rate_hz=34.0, fry_depth=0.30,
                drive=1.80, breath_mix=0.40, breath_band=(700.0, 3700.0), rattle_mix=0.24,
                reverb_wet=0.07,
            )
        if kind == "pain":
            dur = float(rng.uniform(0.38, 0.64))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.72), (0.18, base * 1.38), (0.58, base * 0.88), (1.0, base * 0.58)],
                amp_pts=[(0.0, 0.0), (0.06, 1.0), (0.35, 0.72), (0.72, 0.42), (1.0, 0.0)],
                vowel_kfs=[(0.0, "eh"), (0.40, "uh"), (1.0, "oh")],
                formant_scale=scale, subharm_mix=0.55, fry_rate_hz=24.0, fry_depth=0.35,
                drive=1.55, breath_mix=0.36, breath_band=(580.0, 3000.0), rattle_mix=0.30,
                reverb_wet=0.08,
            )
        # death
        dur = float(rng.uniform(1.10, 1.62))
        return _render_vocal(
            rng, dur,
            f0_pts=[(0.0, base * 1.28), (0.22, base * 1.02), (0.55, base * 0.66), (0.85, base * 0.48), (1.0, base * 0.36)],
            amp_pts=[(0.0, 0.0), (0.08, 0.96), (0.34, 0.82), (0.62, 0.50), (0.84, 0.28), (1.0, 0.0)],
            vowel_kfs=[(0.0, "ah"), (0.35, "oh"), (0.72, "uh"), (1.0, "er")],
            formant_scale=scale, subharm_mix=0.64, fry_rate_hz=19.0, fry_depth=0.40,
            drive=1.40, breath_mix=0.48, breath_band=(420.0, 2600.0), rattle_mix=0.30,
            rattle_density=34.0, reverb_wet=0.14,
        )

    return gen


def make_runner_gen(kind: str, variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        scale = float(rng.uniform(1.06, 1.18))
        base = float(rng.uniform(132.0, 192.0))
        if kind == "idle":
            dur = float(rng.uniform(0.58, 0.92))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.08), (0.35, base * 1.26), (0.72, base * 0.92), (1.0, base * 0.78)],
                amp_pts=[(0.0, 0.0), (0.14, 0.72), (0.45, 0.90), (0.78, 0.40), (1.0, 0.0)],
                vowel_kfs=[(0.0, "eh"), (0.50, "ih"), (1.0, "er")],
                formant_scale=scale, subharm_mix=0.28, fry_rate_hz=36.0, fry_depth=0.18,
                breath_mix=0.52, breath_band=(900.0, 3900.0), rattle_mix=0.12, reverb_wet=0.07,
            )
        if kind == "aggro":
            dur = float(rng.uniform(0.56, 0.92))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.12), (0.18, base * 1.68), (0.54, base * 1.48), (1.0, base * 0.96)],
                amp_pts=[(0.0, 0.0), (0.05, 1.0), (0.42, 0.92), (0.78, 0.52), (1.0, 0.0)],
                vowel_kfs=[(0.0, "er"), (0.28, "ae"), (0.72, "eh"), (1.0, "ih")],
                formant_scale=scale, subharm_mix=0.35, fry_rate_hz=42.0, fry_depth=0.26,
                drive=1.85, breath_mix=0.44, breath_band=(950.0, 4200.0), rattle_mix=0.14,
                reverb_wet=0.11,
            )
        if kind == "chase_pant":
            # 2-3 rapid frantic inhale/exhale pant bursts
            bursts = 2 if (variant % 2 == 0) else 3
            seg_list: List[np.ndarray] = []
            for bi in range(bursts):
                # Short frantic inhale
                in_dur = float(rng.uniform(0.11, 0.16))
                in_sig = _render_vocal(
                    rng, in_dur,
                    f0_pts=[(0.0, base * 0.98), (1.0, base * 1.24)],
                    amp_pts=[(0.0, 0.0), (0.25, 0.65), (0.80, 0.52), (1.0, 0.0)],
                    vowel_kfs=[(0.0, "ih"), (1.0, "eh")],
                    formant_scale=scale * 1.04, voiced_mix=0.26,
                    subharm_mix=0.12, breath_mix=0.85, breath_band=(1100.0, 3900.0),
                    rattle_mix=0.05, reverb_wet=0.05,
                )
                # Sharper hoarse exhale burst
                ex_dur = float(rng.uniform(0.16, 0.23))
                ex_sig = _render_vocal(
                    rng, ex_dur,
                    f0_pts=[(0.0, base * 1.32), (0.35, base * 1.18), (1.0, base * 0.84)],
                    amp_pts=[(0.0, 0.0), (0.14, 1.0), (0.62, 0.72), (1.0, 0.0)],
                    vowel_kfs=[(0.0, "ah"), (0.5, "eh"), (1.0, "er")],
                    formant_scale=scale, voiced_mix=0.72,
                    subharm_mix=0.34, fry_rate_hz=40.0, fry_depth=0.22,
                    drive=1.45, breath_mix=0.68, breath_band=(850.0, 3700.0),
                    rattle_mix=0.10, reverb_wet=0.06,
                )
                gap = np.zeros(int(rng.uniform(0.025, 0.050) * SAMPLE_RATE), dtype=np.float64)
                seg_list.extend([in_sig, ex_sig])
                if bi < bursts - 1:
                    seg_list.append(gap)
            return np.concatenate(seg_list)
        if kind == "attack":
            dur = float(rng.uniform(0.35, 0.56))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.60), (0.16, base * 1.92), (0.58, base * 1.28), (1.0, base * 0.86)],
                amp_pts=[(0.0, 0.0), (0.04, 1.0), (0.28, 0.94), (0.72, 0.45), (1.0, 0.0)],
                vowel_kfs=[(0.0, "ae"), (0.35, "eh"), (1.0, "ih")],
                formant_scale=scale, subharm_mix=0.32, fry_rate_hz=44.0, fry_depth=0.24,
                drive=1.95, breath_mix=0.45, breath_band=(1050.0, 4200.0), rattle_mix=0.14,
                reverb_wet=0.08,
            )
        if kind == "pain":
            dur = float(rng.uniform(0.32, 0.54))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 2.02), (0.22, base * 1.54), (0.65, base * 1.02), (1.0, base * 0.72)],
                amp_pts=[(0.0, 0.0), (0.05, 1.0), (0.32, 0.76), (0.76, 0.34), (1.0, 0.0)],
                vowel_kfs=[(0.0, "ih"), (0.45, "eh"), (1.0, "er")],
                formant_scale=scale, subharm_mix=0.30, fry_rate_hz=36.0, fry_depth=0.22,
                drive=1.65, breath_mix=0.48, breath_band=(950.0, 3900.0), rattle_mix=0.16,
                reverb_wet=0.08,
            )
        # death
        dur = float(rng.uniform(0.86, 1.32))
        return _render_vocal(
            rng, dur,
            f0_pts=[(0.0, base * 1.68), (0.20, base * 1.32), (0.55, base * 0.86), (0.85, base * 0.62), (1.0, base * 0.48)],
            amp_pts=[(0.0, 0.0), (0.06, 0.96), (0.32, 0.80), (0.68, 0.44), (1.0, 0.0)],
            vowel_kfs=[(0.0, "ae"), (0.36, "eh"), (0.74, "er"), (1.0, "uh")],
            formant_scale=scale, subharm_mix=0.45, fry_rate_hz=28.0, fry_depth=0.30,
            drive=1.40, breath_mix=0.62, breath_band=(800.0, 3600.0), rattle_mix=0.22,
            reverb_wet=0.12,
        )

    return gen


def make_howler_gen(kind: str, variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        scale = float(rng.uniform(1.18, 1.32))
        base = float(rng.uniform(240.0, 315.0))
        if kind == "idle_whimper":
            dur = float(rng.uniform(0.88, 1.34))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 0.96), (0.28, base * 1.18), (0.62, base * 1.04), (1.0, base * 0.78)],
                amp_pts=[(0.0, 0.0), (0.14, 0.70), (0.38, 0.95), (0.66, 0.78), (0.88, 0.36), (1.0, 0.0)],
                vowel_kfs=[(0.0, "ih"), (0.45, "eh"), (1.0, "ih")],
                formant_scale=scale, subharm_mix=0.14, fry_depth=0.10,
                open_quotient=0.72, jitter_amt=0.032, shimmer_amt=0.15,
                vibrato_hz=float(rng.uniform(6.2, 8.8)), vibrato_depth=0.048,
                tremolo_hz=float(rng.uniform(5.8, 8.2)), tremolo_depth=0.32,
                breath_mix=0.38, breath_band=(1100.0, 4100.0), rattle_mix=0.08,
                reverb_wet=0.16, reverb_scale=1.15,
            )
        if kind == "windup":
            dur = float(rng.uniform(0.68, 1.02))
            inhale_dur = dur * 0.34
            rise_dur = dur - inhale_dur
            inh = _render_vocal(
                rng, inhale_dur,
                f0_pts=[(0.0, base * 0.85), (1.0, base * 1.32)],
                amp_pts=[(0.0, 0.0), (0.35, 0.75), (0.90, 0.62), (1.0, 0.15)],
                vowel_kfs=[(0.0, "uh"), (1.0, "ih")],
                formant_scale=scale, voiced_mix=0.38, subharm_mix=0.12,
                breath_mix=0.80, breath_band=(1150.0, 4200.0), rattle_mix=0.06,
                reverb_wet=0.12,
            )
            rise = _render_vocal(
                rng, rise_dur,
                f0_pts=[(0.0, base * 1.15), (0.45, base * 1.56), (1.0, base * 2.10)],
                amp_pts=[(0.0, 0.15), (0.25, 0.80), (0.85, 1.0), (1.0, 0.0)],
                vowel_kfs=[(0.0, "ih"), (0.55, "eh"), (1.0, "ae")],
                formant_scale=scale, subharm_mix=0.22, fry_depth=0.16,
                vibrato_hz=8.5, vibrato_depth=0.055, tremolo_hz=9.2, tremolo_depth=0.26,
                drive=1.45, breath_mix=0.32, breath_band=(1100.0, 4300.0), rattle_mix=0.08,
                reverb_wet=0.16,
            )
            return np.concatenate([inh, rise])
        if kind == "scream":
            # Cutting 2-stage alarm scream (1.28-1.64 s):
            # Stage 1: sharp ascending gasp-sweep -> Stage 2: harsh saturated sustained shriek + airy echo tail
            dur = float(rng.uniform(1.30, 1.62))
            stage1_dur = dur * 0.24
            stage2_dur = dur - stage1_dur
            s1 = _render_vocal(
                rng, stage1_dur,
                f0_pts=[(0.0, base * 0.98), (0.42, base * 1.58), (1.0, base * 2.48)],
                amp_pts=[(0.0, 0.0), (0.15, 0.78), (0.75, 0.96), (1.0, 0.92)],
                vowel_kfs=[(0.0, "uh"), (0.48, "ae"), (1.0, "eh")],
                formant_scale=scale, formant_gains=(0.95, 0.88, 0.62, 0.34),
                subharm_mix=0.24, fry_rate_hz=45.0, fry_depth=0.16,
                drive=1.70, breath_mix=0.34, breath_band=(1050.0, 4400.0), rattle_mix=0.08,
                reverb_wet=0.14, reverb_scale=1.2,
            )
            s2 = _render_vocal(
                rng, stage2_dur,
                f0_pts=[
                    (0.0, base * 2.52),
                    (0.18, base * 2.86),
                    (0.55, base * 2.74),
                    (0.80, base * 2.18),
                    (1.0, base * 1.48),
                ],
                amp_pts=[(0.0, 0.90), (0.08, 1.0), (0.58, 0.96), (0.78, 0.62), (0.92, 0.26), (1.0, 0.0)],
                vowel_kfs=[(0.0, "ae"), (0.35, "eh"), (0.68, "ih"), (1.0, "er")],
                formant_scale=scale, formant_gains=(0.82, 0.95, 0.78, 0.44),
                subharm_mix=0.30, fry_rate_hz=52.0, fry_depth=0.24,
                jitter_amt=0.036, shimmer_amt=0.16,
                vibrato_hz=float(rng.uniform(7.2, 9.8)), vibrato_depth=0.042,
                drive=2.35, breath_mix=0.36, breath_band=(1200.0, 4600.0), rattle_mix=0.10,
                reverb_wet=0.24, reverb_scale=1.55,
            )
            # Blend slight overlap for seamless transition
            xfade = int(0.025 * SAMPLE_RATE)
            out = np.zeros(len(s1) + len(s2) - xfade, dtype=np.float64)
            out[: len(s1)] = s1
            w = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, xfade))
            out[len(s1) - xfade : len(s1)] = s1[-xfade:] * (1.0 - w) + s2[:xfade] * w
            out[len(s1) :] = s2[xfade:]
            # Extra controlled harmonic edge & piercing scream-formant band (1.8-3.4 kHz) for 85m alarm cut-through
            out = 0.60 * out + 0.40 * np.tanh(2.7 * out) / math.tanh(2.7)
            scream_hi = _bandpass(out, 1150.0, 4400.0, order=3)
            b_pk1, a_pk1 = _peaking_eq_coeffs(2150.0, q=2.2, gain_db=7.5)
            b_pk2, a_pk2 = _peaking_eq_coeffs(3150.0, q=2.5, gain_db=6.0)
            scream_hi = signal.lfilter(b_pk2, a_pk2, signal.lfilter(b_pk1, a_pk1, scream_hi))
            s_rms = float(np.sqrt(np.mean(scream_hi * scream_hi)))
            o_rms = float(np.sqrt(np.mean(out * out)))
            if s_rms > 1e-9 and o_rms > 1e-9:
                scream_hi *= o_rms / s_rms
            # Blend piercing edge stronger during sustained Stage 2 shriek
            edge_env = _apply_envelope_points(
                len(out), [(0.0, 0.25), (0.20, 0.85), (0.68, 1.0), (0.88, 0.55), (1.0, 0.20)]
            )
            out = _highpass(out, 360.0, order=2) + 0.92 * scream_hi * edge_env
            return out
        if kind == "pain":
            dur = float(rng.uniform(0.38, 0.62))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 2.48), (0.20, base * 2.02), (0.62, base * 1.28), (1.0, base * 0.85)],
                amp_pts=[(0.0, 0.0), (0.05, 1.0), (0.34, 0.78), (0.78, 0.32), (1.0, 0.0)],
                vowel_kfs=[(0.0, "ih"), (0.45, "eh"), (1.0, "er")],
                formant_scale=scale, subharm_mix=0.22, vibrato_hz=8.0, vibrato_depth=0.05,
                drive=1.75, breath_mix=0.38, breath_band=(1100.0, 4200.0), rattle_mix=0.12,
                reverb_wet=0.14,
            )
        # death
        dur = float(rng.uniform(1.04, 1.50))
        return _render_vocal(
            rng, dur,
            f0_pts=[(0.0, base * 2.15), (0.24, base * 1.72), (0.58, base * 1.12), (0.85, base * 0.72), (1.0, base * 0.50)],
            amp_pts=[(0.0, 0.0), (0.06, 0.95), (0.36, 0.80), (0.70, 0.44), (1.0, 0.0)],
            vowel_kfs=[(0.0, "eh"), (0.40, "ih"), (0.78, "er"), (1.0, "uh")],
            formant_scale=scale, subharm_mix=0.32, vibrato_hz=6.8, vibrato_depth=0.052,
            drive=1.45, breath_mix=0.50, breath_band=(950.0, 3900.0), rattle_mix=0.16,
            reverb_wet=0.18, reverb_scale=1.35,
        )

    return gen


def make_riot_gen(kind: str, variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        scale = float(rng.uniform(0.91, 1.00))
        base = float(rng.uniform(86.0, 122.0))
        if kind == "idle":
            dur = float(rng.uniform(0.75, 1.18))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.05), (0.36, base * 0.98), (0.76, base * 0.80), (1.0, base * 0.68)],
                amp_pts=[(0.0, 0.0), (0.14, 0.86), (0.50, 0.92), (0.82, 0.48), (1.0, 0.0)],
                vowel_kfs=[(0.0, "oh"), (0.50, "uh"), (1.0, "er")],
                formant_scale=scale, subharm_mix=0.40, fry_rate_hz=28.0, fry_depth=0.22,
                breath_mix=0.44, breath_band=(420.0, 1900.0), rattle_mix=0.14,
                reverb_wet=0.09, gasmask=True,
            )
        if kind == "aggro":
            dur = float(rng.uniform(0.68, 1.04))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.12), (0.20, base * 1.54), (0.58, base * 1.24), (1.0, base * 0.82)],
                amp_pts=[(0.0, 0.0), (0.06, 1.0), (0.48, 0.92), (0.80, 0.50), (1.0, 0.0)],
                vowel_kfs=[(0.0, "oh"), (0.32, "ah"), (0.74, "er"), (1.0, "uh")],
                formant_scale=scale, subharm_mix=0.44, fry_rate_hz=32.0, fry_depth=0.28,
                drive=1.70, breath_mix=0.38, breath_band=(450.0, 2000.0), rattle_mix=0.16,
                reverb_wet=0.10, gasmask=True,
            )
        if kind == "chase":
            dur = float(rng.uniform(0.56, 0.88))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.28), (0.34, base * 1.14), (0.76, base * 0.88), (1.0, base * 0.72)],
                amp_pts=[(0.0, 0.0), (0.12, 0.96), (0.52, 0.84), (0.80, 0.52), (1.0, 0.0)],
                vowel_kfs=[(0.0, "uh"), (0.48, "oh"), (1.0, "er")],
                formant_scale=scale, subharm_mix=0.42, fry_rate_hz=30.0, fry_depth=0.24,
                drive=1.55, breath_mix=0.46, breath_band=(440.0, 1950.0), rattle_mix=0.14,
                reverb_wet=0.08, gasmask=True,
            )
        if kind == "attack":
            dur = float(rng.uniform(0.42, 0.68))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.52), (0.20, base * 1.62), (0.62, base * 1.02), (1.0, base * 0.70)],
                amp_pts=[(0.0, 0.0), (0.05, 1.0), (0.32, 0.94), (0.70, 0.48), (1.0, 0.0)],
                vowel_kfs=[(0.0, "ah"), (0.40, "eh"), (1.0, "uh")],
                formant_scale=scale, subharm_mix=0.48, fry_rate_hz=34.0, fry_depth=0.28,
                drive=1.85, breath_mix=0.42, breath_band=(450.0, 2000.0), rattle_mix=0.18,
                reverb_wet=0.07, gasmask=True,
            )
        if kind == "pain":
            dur = float(rng.uniform(0.38, 0.64))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.68), (0.22, base * 1.32), (0.62, base * 0.86), (1.0, base * 0.60)],
                amp_pts=[(0.0, 0.0), (0.06, 1.0), (0.36, 0.76), (0.76, 0.36), (1.0, 0.0)],
                vowel_kfs=[(0.0, "eh"), (0.42, "uh"), (1.0, "oh")],
                formant_scale=scale, subharm_mix=0.48, fry_rate_hz=26.0, fry_depth=0.30,
                drive=1.60, breath_mix=0.40, breath_band=(420.0, 1900.0), rattle_mix=0.20,
                reverb_wet=0.08, gasmask=True,
            )
        # death
        dur = float(rng.uniform(1.02, 1.50))
        return _render_vocal(
            rng, dur,
            f0_pts=[(0.0, base * 1.24), (0.26, base * 0.98), (0.60, base * 0.68), (0.86, base * 0.50), (1.0, base * 0.40)],
            amp_pts=[(0.0, 0.0), (0.08, 0.95), (0.38, 0.80), (0.68, 0.52), (0.88, 0.28), (1.0, 0.0)],
            vowel_kfs=[(0.0, "oh"), (0.40, "uh"), (0.75, "er"), (1.0, "oo")],
            formant_scale=scale, subharm_mix=0.56, fry_rate_hz=21.0, fry_depth=0.36,
            drive=1.45, breath_mix=0.52, breath_band=(380.0, 1850.0), rattle_mix=0.22,
            reverb_wet=0.11, gasmask=True,
        )

    return gen


def make_crawler_gen(kind: str, variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        scale = float(rng.uniform(0.86, 0.96))
        base = float(rng.uniform(62.0, 96.0))
        if kind == "idle_hiss":
            dur = float(rng.uniform(0.74, 1.18))
            base_sig = _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.04), (0.40, base * 0.92), (0.80, base * 0.78), (1.0, base * 0.68)],
                amp_pts=[(0.0, 0.0), (0.16, 0.78), (0.50, 0.96), (0.82, 0.52), (1.0, 0.0)],
                vowel_kfs=[(0.0, "er"), (0.50, "uh"), (1.0, "eh")],
                formant_scale=scale, voiced_mix=0.48, subharm_mix=0.58,
                fry_rate_hz=float(rng.uniform(22.0, 34.0)), fry_depth=0.34,
                breath_mix=0.92, breath_band=(1150.0, 4400.0), rattle_mix=0.26,
                reverb_wet=0.06,
            )
            n = len(base_sig)
            hiss_env = _apply_envelope_points(n, [(0.0, 0.0), (0.18, 0.9), (0.52, 1.0), (0.86, 0.45), (1.0, 0.0)])
            hiss = _band_noise(rng, n, 1450.0, 4300.0, order=3) * hiss_env
            return base_sig + 0.46 * hiss * (float(np.sqrt(np.mean(base_sig * base_sig))) + 1e-9)
        if kind == "ambush_aggro":
            dur = float(rng.uniform(0.58, 0.94))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.42), (0.16, base * 1.66), (0.52, base * 1.12), (1.0, base * 0.72)],
                amp_pts=[(0.0, 0.0), (0.04, 1.0), (0.34, 0.94), (0.72, 0.56), (1.0, 0.0)],
                vowel_kfs=[(0.0, "eh"), (0.32, "er"), (0.72, "ah"), (1.0, "uh")],
                formant_scale=scale, voiced_mix=0.82, subharm_mix=0.62,
                fry_rate_hz=38.0, fry_depth=0.38, drive=1.95,
                breath_mix=0.66, breath_band=(980.0, 4400.0), rattle_mix=0.28,
                reverb_wet=0.07,
            )
        if kind == "attack":
            dur = float(rng.uniform(0.38, 0.62))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.54), (0.18, base * 1.38), (0.64, base * 0.86), (1.0, base * 0.62)],
                amp_pts=[(0.0, 0.0), (0.04, 1.0), (0.30, 0.92), (0.70, 0.44), (1.0, 0.0)],
                vowel_kfs=[(0.0, "ae"), (0.42, "er"), (1.0, "eh")],
                formant_scale=scale, voiced_mix=0.76, subharm_mix=0.60,
                fry_rate_hz=36.0, fry_depth=0.34, drive=1.85,
                breath_mix=0.68, breath_band=(1050.0, 4500.0), rattle_mix=0.26,
                reverb_wet=0.06,
            )
        if kind == "pain":
            dur = float(rng.uniform(0.36, 0.58))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.62), (0.24, base * 1.18), (0.65, base * 0.78), (1.0, base * 0.54)],
                amp_pts=[(0.0, 0.0), (0.05, 1.0), (0.34, 0.72), (0.76, 0.36), (1.0, 0.0)],
                vowel_kfs=[(0.0, "eh"), (0.46, "uh"), (1.0, "er")],
                formant_scale=scale, voiced_mix=0.68, subharm_mix=0.58,
                fry_rate_hz=26.0, fry_depth=0.36, drive=1.60,
                breath_mix=0.62, breath_band=(900.0, 4000.0), rattle_mix=0.30,
                reverb_wet=0.06,
            )
        # death
        dur = float(rng.uniform(0.96, 1.44))
        return _render_vocal(
            rng, dur,
            f0_pts=[(0.0, base * 1.18), (0.28, base * 0.88), (0.65, base * 0.60), (1.0, base * 0.38)],
            amp_pts=[(0.0, 0.0), (0.08, 0.94), (0.36, 0.78), (0.72, 0.44), (1.0, 0.0)],
            vowel_kfs=[(0.0, "er"), (0.45, "uh"), (0.80, "oh"), (1.0, "er")],
            formant_scale=scale, voiced_mix=0.62, subharm_mix=0.66,
            fry_rate_hz=20.0, fry_depth=0.40, drive=1.45,
            breath_mix=0.72, breath_band=(780.0, 3900.0), rattle_mix=0.32,
            reverb_wet=0.09,
        )

    return gen


def make_bruiser_gen(kind: str, variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        scale = float(rng.uniform(0.73, 0.79))  # ~0.76x downshift
        base = float(rng.uniform(54.0, 74.0))
        if kind == "idle":
            dur = float(rng.uniform(0.92, 1.42))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.06), (0.36, base * 0.96), (0.72, base * 0.84), (1.0, base * 0.74)],
                amp_pts=[(0.0, 0.0), (0.16, 0.88), (0.50, 0.95), (0.82, 0.48), (1.0, 0.0)],
                vowel_kfs=[(0.0, "oo"), (0.46, "oh"), (1.0, "uh")],
                formant_scale=scale, subharm_mix=0.58, fry_rate_hz=18.0, fry_depth=0.30,
                drive=1.60, breath_mix=0.36, breath_band=(260.0, 1850.0), rattle_mix=0.22,
                sub_chest_mix=0.65, reverb_wet=0.14, reverb_scale=1.25,
            )
        if kind == "aggro":
            dur = float(rng.uniform(0.84, 1.24))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.08), (0.24, base * 1.48), (0.62, base * 1.18), (1.0, base * 0.80)],
                amp_pts=[(0.0, 0.0), (0.08, 0.98), (0.52, 0.95), (0.84, 0.56), (1.0, 0.0)],
                vowel_kfs=[(0.0, "oh"), (0.34, "ah"), (0.76, "er"), (1.0, "uh")],
                formant_scale=scale, subharm_mix=0.62, fry_rate_hz=23.0, fry_depth=0.36,
                drive=2.0, breath_mix=0.34, breath_band=(290.0, 2200.0), rattle_mix=0.22,
                sub_chest_mix=0.72, reverb_wet=0.16, reverb_scale=1.35,
            )
        if kind == "charge_roar":
            # Massive bellowing roar (1.18-1.56 s) with seismic chest sub layer
            dur = float(rng.uniform(1.18, 1.56))
            return _render_vocal(
                rng, dur,
                f0_pts=[
                    (0.0, base * 1.12),
                    (0.16, base * 1.62),
                    (0.45, base * 1.50),
                    (0.75, base * 1.14),
                    (1.0, base * 0.72),
                ],
                amp_pts=[(0.0, 0.0), (0.09, 0.96), (0.36, 1.0), (0.68, 0.92), (0.86, 0.54), (1.0, 0.0)],
                vowel_kfs=[(0.0, "oh"), (0.24, "ah"), (0.58, "ae"), (0.85, "oh"), (1.0, "uh")],
                formant_scale=scale, formant_gains=(1.0, 0.76, 0.48, 0.24),
                subharm_mix=0.66, fry_rate_hz=26.0, fry_depth=0.40,
                jitter_amt=0.030, shimmer_amt=0.14, drive=2.25,
                breath_mix=0.38, breath_band=(320.0, 2450.0), rattle_mix=0.24,
                sub_chest_mix=0.82, reverb_wet=0.20, reverb_scale=1.50,
            )
        if kind == "attack":
            dur = float(rng.uniform(0.48, 0.76))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.44), (0.22, base * 1.54), (0.65, base * 0.98), (1.0, base * 0.70)],
                amp_pts=[(0.0, 0.0), (0.06, 1.0), (0.34, 0.95), (0.72, 0.48), (1.0, 0.0)],
                vowel_kfs=[(0.0, "ah"), (0.45, "oh"), (1.0, "uh")],
                formant_scale=scale, subharm_mix=0.62, fry_rate_hz=24.0, fry_depth=0.34,
                drive=2.05, breath_mix=0.34, breath_band=(280.0, 2100.0), rattle_mix=0.22,
                sub_chest_mix=0.78, reverb_wet=0.12,
            )
        if kind == "pain":
            dur = float(rng.uniform(0.46, 0.74))
            return _render_vocal(
                rng, dur,
                f0_pts=[(0.0, base * 1.58), (0.22, base * 1.24), (0.62, base * 0.86), (1.0, base * 0.62)],
                amp_pts=[(0.0, 0.0), (0.06, 1.0), (0.36, 0.78), (0.76, 0.42), (1.0, 0.0)],
                vowel_kfs=[(0.0, "oh"), (0.46, "uh"), (1.0, "oo")],
                formant_scale=scale, subharm_mix=0.64, fry_rate_hz=20.0, fry_depth=0.38,
                drive=1.80, breath_mix=0.34, breath_band=(260.0, 1950.0), rattle_mix=0.26,
                sub_chest_mix=0.75, reverb_wet=0.12,
            )
        # death
        dur = float(rng.uniform(1.26, 1.72))
        return _render_vocal(
            rng, dur,
            f0_pts=[(0.0, base * 1.26), (0.24, base * 0.96), (0.58, base * 0.68), (0.86, base * 0.50), (1.0, base * 0.38)],
            amp_pts=[(0.0, 0.0), (0.08, 0.96), (0.36, 0.84), (0.68, 0.54), (0.88, 0.28), (1.0, 0.0)],
            vowel_kfs=[(0.0, "ah"), (0.34, "oh"), (0.72, "uh"), (1.0, "oo")],
            formant_scale=scale, subharm_mix=0.70, fry_rate_hz=15.0, fry_depth=0.42,
            drive=1.65, breath_mix=0.42, breath_band=(240.0, 1800.0), rattle_mix=0.28,
            sub_chest_mix=0.80, reverb_wet=0.18, reverb_scale=1.40,
        )

    return gen


# ---------------------------------------------------------------------------
# Ambient Recipes (feeder, sleeper_wake, door_knock)
# ---------------------------------------------------------------------------


def make_ambient_gen(kind: str, variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        if kind == "feeder":
            dur = float(rng.uniform(1.18, 1.70))
            n = int(round(dur * SAMPLE_RATE))
            # Quiet low breathing/feeding groan bed
            bed = _render_vocal(
                rng, dur,
                f0_pts=[(0.0, 78.0), (0.35, 92.0), (0.72, 74.0), (1.0, 62.0)],
                amp_pts=[(0.0, 0.0), (0.14, 0.45), (0.48, 0.52), (0.78, 0.38), (1.0, 0.0)],
                vowel_kfs=[(0.0, "uh"), (0.5, "oh"), (1.0, "er")],
                formant_scale=0.92, subharm_mix=0.52, fry_depth=0.30,
                breath_mix=0.45, breath_band=(380.0, 1900.0), rattle_mix=0.32,
                rattle_density=34.0, reverb_wet=0.09,
            )
            bed = _lowpass(bed, 2200.0, order=2) * 0.48
            # Wet chewing, squelch & soft tearing transients
            wet = np.zeros(n, dtype=np.float64)
            n_chomps = int(rng.integers(5, 9))
            for ci in range(n_chomps):
                center = int((ci + rng.uniform(0.25, 0.78)) / n_chomps * (n - 3200))
                cdur = int(rng.uniform(0.045, 0.125) * SAMPLE_RATE)
                if center + cdur >= n:
                    cdur = n - center - 1
                if cdur < 200:
                    continue
                t = np.arange(cdur, dtype=np.float64) / SAMPLE_RATE
                # Squelchy pitch-dropped liquid resonance
                f_start = float(rng.uniform(520.0, 1650.0))
                f_end = f_start * float(rng.uniform(0.38, 0.72))
                phase = 2.0 * math.pi * np.cumsum(np.linspace(f_start, f_end, cdur) / SAMPLE_RATE)
                squelch = np.sin(phase) * np.exp(-t * float(rng.uniform(22.0, 48.0)))
                # Wet tearing noise burst
                tear = _band_noise(rng, cdur, float(rng.uniform(600.0, 1200.0)), float(rng.uniform(1900.0, 3400.0)))
                env = np.sin(np.linspace(0.0, math.pi, cdur)) ** 1.3
                amp = float(rng.uniform(0.42, 0.95))
                wet[center : center + cdur] += amp * env * (0.48 * squelch + 0.52 * tear)
            wet = _lowpass(wet, 3200.0, order=2)
            wet_rms = float(np.sqrt(np.mean(wet * wet)))
            if wet_rms > 1e-9:
                wet /= wet_rms
            return bed + 0.85 * wet

        if kind == "sleeper_wake":
            # Sudden startled hoarse inhale gasp snapping into waking raspy groan
            dur = float(rng.uniform(0.92, 1.32))
            inh_dur = dur * 0.36
            groan_dur = dur - inh_dur
            base = float(rng.uniform(86.0, 126.0))
            inh = _render_vocal(
                rng, inh_dur,
                f0_pts=[(0.0, base * 0.92), (0.55, base * 1.62), (1.0, base * 1.44)],
                amp_pts=[(0.0, 0.0), (0.14, 0.88), (0.76, 0.72), (1.0, 0.25)],
                vowel_kfs=[(0.0, "oh"), (0.55, "eh"), (1.0, "ih")],
                formant_scale=1.02, voiced_mix=0.45, subharm_mix=0.32,
                breath_mix=0.90, breath_band=(780.0, 3600.0), rattle_mix=0.22,
                reverb_wet=0.10,
            )
            groan = _render_vocal(
                rng, groan_dur,
                f0_pts=[(0.0, base * 1.56), (0.20, base * 1.34), (0.68, base * 0.88), (1.0, base * 0.64)],
                amp_pts=[(0.0, 0.22), (0.10, 1.0), (0.48, 0.88), (0.82, 0.45), (1.0, 0.0)],
                vowel_kfs=[(0.0, "ae"), (0.35, "ah"), (0.75, "er"), (1.0, "uh")],
                formant_scale=0.96, subharm_mix=0.52, fry_rate_hz=28.0, fry_depth=0.34,
                drive=1.65, breath_mix=0.40, breath_band=(560.0, 3000.0), rattle_mix=0.26,
                reverb_wet=0.12,
            )
            return np.concatenate([inh, groan])

        # door_knock: 2-3 dull hollow wooden door knocks + muffled moan behind the door
        dur = float(rng.uniform(1.18, 1.62))
        n = int(round(dur * SAMPLE_RATE))
        out = np.zeros(n, dtype=np.float64)
        n_knocks = 2 if (variant == 2) else 3
        first_offset = float(rng.uniform(0.05, 0.12))
        spacing = float(rng.uniform(0.26, 0.36))
        for ki in range(n_knocks):
            t0 = first_offset + ki * spacing + float(rng.uniform(-0.025, 0.025))
            pos = int(max(0, t0 * SAMPLE_RATE))
            kdur = int(0.19 * SAMPLE_RATE)
            if pos + kdur >= n:
                kdur = n - pos - 1
            if kdur < 400:
                continue
            t = np.arange(kdur, dtype=np.float64) / SAMPLE_RATE
            vel = float(rng.uniform(0.75, 1.0)) * (1.0 if ki == 0 else float(rng.uniform(0.80, 1.08)))
            # Hollow wooden door panel modal resonances
            f1 = float(rng.uniform(86.0, 114.0))
            f2 = float(rng.uniform(172.0, 232.0))
            f3 = float(rng.uniform(315.0, 445.0))
            f4 = float(rng.uniform(620.0, 860.0))
            modes = (
                0.55 * np.sin(2.0 * math.pi * f1 * t) * np.exp(-26.0 * t)
                + 0.34 * np.sin(2.0 * math.pi * f2 * t + 0.4) * np.exp(-38.0 * t)
                + 0.18 * np.sin(2.0 * math.pi * f3 * t + 1.1) * np.exp(-62.0 * t)
                + 0.08 * np.sin(2.0 * math.pi * f4 * t + 0.7) * np.exp(-105.0 * t)
            )
            knuckle = _band_noise(rng, kdur, 240.0, 1150.0, order=3) * np.exp(-140.0 * t)
            attack = np.clip(t / 0.004, 0.0, 1.0)
            out[pos : pos + kdur] += vel * attack * (modes + 0.32 * knuckle)

        # Muffled zombie moan behind the closed door
        moan = _render_vocal(
            rng, dur * 0.72,
            f0_pts=[(0.0, 82.0), (0.35, 96.0), (0.75, 76.0), (1.0, 62.0)],
            amp_pts=[(0.0, 0.0), (0.20, 0.85), (0.65, 0.72), (1.0, 0.0)],
            vowel_kfs=[(0.0, "oo"), (0.45, "oh"), (1.0, "uh")],
            formant_scale=0.92, subharm_mix=0.48, fry_depth=0.28,
            breath_mix=0.34, breath_band=(300.0, 1400.0), rattle_mix=0.14,
            reverb_wet=0.26, reverb_scale=1.6,
        )
        moan = _lowpass(moan, 740.0, order=4)
        m_start = int(0.22 * SAMPLE_RATE)
        m_len = min(len(moan), n - m_start - 1)
        if m_len > 100:
            out[m_start : m_start + m_len] += 0.34 * moan[:m_len]
        return apply_short_reverb(out, wet=0.16, room_scale=1.35)

    return gen


# ---------------------------------------------------------------------------
# Physical Modal-Resonance Footstep & Foley Recipes
# ---------------------------------------------------------------------------


def _surface_impact(
    rng: np.random.Generator, n: int, surface: str, weight: float = 1.0, hard_heel: float = 1.0
) -> np.ndarray:
    t = np.arange(n, dtype=np.float64) / SAMPLE_RATE
    out = np.zeros(n, dtype=np.float64)
    if surface == "ConcreteAsphalt":
        # Crisp dry sole transient + tiny dense slab thump + grit scatter
        if hard_heel > 0.0:
            thump_f = float(rng.uniform(96.0, 148.0)) / max(0.85, weight ** 0.25)
            thump = np.sin(2.0 * math.pi * thump_f * t) * np.exp(-t * float(rng.uniform(62.0, 92.0)))
            tap = _band_noise(rng, n, 650.0, 2600.0, order=3) * np.exp(-t * float(rng.uniform(110.0, 175.0)))
            out += hard_heel * (0.58 * thump + 0.56 * tap)
        grit = _band_noise(rng, n, 1700.0, 4900.0, order=3) * np.exp(-t * float(rng.uniform(45.0, 78.0)))
        out += 0.30 * grit
    elif surface == "Wood":
        # Hollow plank modes (110-380 Hz) + soft shoe click
        f1 = float(rng.uniform(112.0, 158.0)) / max(0.90, weight ** 0.18)
        f2 = f1 * float(rng.uniform(1.62, 1.98))
        f3 = float(rng.uniform(285.0, 382.0))
        modes = (
            0.62 * np.sin(2.0 * math.pi * f1 * t) * np.exp(-t * float(rng.uniform(24.0, 38.0)))
            + 0.38 * np.sin(2.0 * math.pi * f2 * t + float(rng.uniform(0, 3))) * np.exp(-t * float(rng.uniform(34.0, 52.0)))
            + 0.22 * np.sin(2.0 * math.pi * f3 * t + float(rng.uniform(0, 3))) * np.exp(-t * float(rng.uniform(52.0, 76.0)))
        )
        tap = _band_noise(rng, n, 380.0, 1450.0, order=3) * np.exp(-t * float(rng.uniform(85.0, 130.0)))
        out += hard_heel * (0.86 * modes + 0.34 * tap) + 0.16 * modes
    elif surface == "DirtFoliage":
        # Soft muffled earth thud + rustling leaf/grass granules
        thud_f = float(rng.uniform(68.0, 112.0)) / max(0.90, weight ** 0.2)
        thud = np.sin(2.0 * math.pi * thud_f * t) * np.exp(-t * float(rng.uniform(30.0, 46.0)))
        soil = _band_noise(rng, n, 180.0, 720.0, order=3) * np.exp(-t * float(rng.uniform(38.0, 62.0)))
        leaves = _band_noise(rng, n, 1450.0, 4300.0, order=3) * np.exp(-t * float(rng.uniform(24.0, 40.0)))
        # Organic fluttering envelope on leaves
        flutter = 0.55 + 0.45 * np.abs(np.sin(2.0 * math.pi * float(rng.uniform(14.0, 26.0)) * t + rng.uniform(0, 3)))
        out += hard_heel * (0.58 * thud + 0.40 * soil) + 0.44 * leaves * flutter
    else:  # Metal
        # Hollow inharmonic grating/plate ringing (strictly 260-1900 Hz) + crisp boot-edge clang
        base = float(rng.uniform(275.0, 355.0))
        ratios = [1.0, float(rng.uniform(1.52, 1.71)), float(rng.uniform(2.36, 2.71)), float(rng.uniform(3.42, 4.02)), float(rng.uniform(4.55, 5.20))]
        amps = [0.34, 0.36, 0.31, 0.26, 0.20]
        decs = [float(rng.uniform(28.0, 44.0)), float(rng.uniform(24.0, 38.0)), float(rng.uniform(26.0, 42.0)), float(rng.uniform(32.0, 48.0)), float(rng.uniform(38.0, 56.0))]
        ring = np.zeros(n, dtype=np.float64)
        for ratio, amp, dec in zip(ratios, amps, decs):
            freq = float(np.clip(base * ratio, 265.0, 1890.0))
            ph = float(rng.uniform(0.0, 2.0 * math.pi))
            ring += amp * np.sin(2.0 * math.pi * freq * t + ph) * np.exp(-t * dec)
        clang_hit = _band_noise(rng, n, 620.0, 3200.0, order=3) * np.exp(-t * float(rng.uniform(82.0, 132.0)))
        plate_thump = _band_noise(rng, n, 140.0, 520.0, order=3) * np.exp(-t * float(rng.uniform(46.0, 72.0)))
        out += hard_heel * (0.72 * ring + 0.62 * clang_hit + 0.42 * plate_thump) + 0.26 * ring
    return out


def _surface_scrape(rng: np.random.Generator, n: int, surface: str) -> np.ndarray:
    """Continuous surface-specific dragging/scraping friction texture."""
    t = np.linspace(0.0, 1.0, n, endpoint=False)
    mod = 0.55 + 0.45 * np.abs(_smooth_noise(rng, n, 26.0))
    if surface == "ConcreteAsphalt":
        # Fine gravelly drag (layered gritty bands, no flat white noise)
        g1 = _band_noise(rng, n, 850.0, 2300.0, order=3)
        g2 = _band_noise(rng, n, 2400.0, 4800.0, order=3)
        grain = (0.65 * g1 + 0.35 * g2) * mod
        # Sparse pebble micro-ticks
        ticks = synthesize_wet_rattle(rng, n, density_hz=45.0, low_hz=1200.0, high_hz=3600.0)
        return 0.80 * grain + 0.20 * ticks
    if surface == "Wood":
        # Dry sliding wood rasp + subtle low-mid plank creak chirp
        rasp = _band_noise(rng, n, 360.0, 1650.0, order=3) * mod
        f_creak = np.linspace(float(rng.uniform(210.0, 320.0)), float(rng.uniform(155.0, 245.0)), n)
        jitter = 1.0 + 0.08 * _smooth_noise(rng, n, 18.0)
        ph = 2.0 * math.pi * np.cumsum((f_creak * jitter) / SAMPLE_RATE)
        creak = (0.6 * np.sin(ph) + 0.4 * np.sin(2.0 * ph)) * _apply_envelope_points(
            n, [(0.0, 0.0), (0.30, 0.9), (0.65, 0.5), (1.0, 0.0)]
        )
        return 0.72 * rasp + 0.28 * _bandpass(creak, 140.0, 920.0, order=2)
    if surface == "DirtFoliage":
        # Earthy muffled slide + crisp leaf rustle granules
        soil = _band_noise(rng, n, 200.0, 880.0, order=3) * mod
        rustle = _band_noise(rng, n, 1300.0, 3800.0, order=3)
        rustle_env = 0.35 + 0.65 * np.sin(math.pi * t) * (0.6 + 0.4 * _smooth_noise(rng, n, 32.0))
        return 0.58 * soil + 0.46 * rustle * np.clip(rustle_env, 0.0, 1.2)
    # Metal: hollow resonant metallic slide
    scrape_noise = _band_noise(rng, n, 520.0, 2400.0, order=3) * mod
    f_res = float(rng.uniform(340.0, 560.0))
    res1 = _bandpass(scrape_noise, f_res * 0.85, f_res * 1.25, order=3)
    res2 = _bandpass(scrape_noise, f_res * 2.15, f_res * 2.65, order=3)
    return 0.42 * scrape_noise + 0.46 * res1 + 0.30 * res2


def make_footstep_gen(surface: str, gait: str, variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        if gait == "boot_walk":
            dur = float(rng.uniform(0.155, 0.212))
            n = int(round(dur * SAMPLE_RATE))
            heel_n = int(0.62 * n)
            heel = _surface_impact(rng, heel_n, surface, weight=1.0, hard_heel=1.0)
            toe_start = int(rng.uniform(0.30, 0.42) * n)
            toe_n = n - toe_start
            toe = _surface_impact(rng, toe_n, surface, weight=0.9, hard_heel=0.58)
            out = np.zeros(n, dtype=np.float64)
            out[:heel_n] += heel
            out[toe_start:] += 0.68 * toe
            return out

        if gait == "boot_run":
            dur = float(rng.uniform(0.138, 0.194))
            n = int(round(dur * SAMPLE_RATE))
            hit = _surface_impact(rng, n, surface, weight=1.18, hard_heel=1.22)
            # Punchy slap onset + energetic brief scatter tail
            scuff = _surface_scrape(rng, n, surface) * _apply_envelope_points(
                n, [(0.0, 0.0), (0.14, 0.8), (0.48, 0.28), (1.0, 0.0)]
            )
            return hit + 0.32 * scuff

        if gait == "shuffle":
            dur = float(rng.uniform(0.235, 0.312))
            n = int(round(dur * SAMPLE_RATE))
            soft_drop = _surface_impact(rng, n, surface, weight=0.82, hard_heel=0.35)
            drag = _surface_scrape(rng, n, surface)
            drag_env = _apply_envelope_points(
                n, [(0.0, 0.0), (0.12, 0.72), (0.45, 1.0), (0.80, 0.68), (1.0, 0.0)]
            )
            return 0.38 * soft_drop + 0.92 * drag * drag_env

        if gait == "heavy_stomp":
            dur = float(rng.uniform(0.255, 0.350))
            n = int(round(dur * SAMPLE_RATE))
            t = np.arange(n, dtype=np.float64) / SAMPLE_RATE
            impact = _surface_impact(rng, n, surface, weight=1.65, hard_heel=1.35)
            # Deep weighted sub-punch (48-96 Hz) with harmonic saturation so it booms instead of beeping
            f_sub = np.linspace(float(rng.uniform(78.0, 98.0)), float(rng.uniform(44.0, 56.0)), n)
            ph = 2.0 * math.pi * np.cumsum(f_sub / SAMPLE_RATE)
            sub_raw = (0.78 * np.sin(ph) + 0.32 * np.sin(2.0 * ph + 0.4)) * np.exp(-t * float(rng.uniform(18.0, 27.0)))
            sub_punch = np.tanh(1.65 * sub_raw) / math.tanh(1.65)
            low_body = _band_noise(rng, n, 55.0, 220.0, order=3) * np.exp(-t * float(rng.uniform(19.0, 28.0)))
            debris = _surface_scrape(rng, n, surface) * _apply_envelope_points(
                n, [(0.0, 0.0), (0.07, 1.0), (0.36, 0.48), (1.0, 0.0)]
            )
            return 0.94 * impact + 0.62 * sub_punch + 0.52 * low_body + 0.48 * debris

        # crawl_scrape: pure ground drag / palm-knee scraping without crisp boot heel!
        dur = float(rng.uniform(0.295, 0.428))
        n = int(round(dur * SAMPLE_RATE))
        scrape1 = _surface_scrape(rng, n, surface)
        scrape2 = _surface_scrape(rng, n, surface)
        env1 = _apply_envelope_points(
            n, [(0.0, 0.0), (0.16, 0.88), (0.42, 0.56), (0.62, 0.14), (1.0, 0.0)]
        )
        env2 = _apply_envelope_points(
            n, [(0.0, 0.0), (0.44, 0.08), (0.66, 0.95), (0.86, 0.55), (1.0, 0.0)]
        )
        # Soft muffled body-weight floor pressure without any boot-heel transient
        t = np.arange(n, dtype=np.float64) / SAMPLE_RATE
        pressure = _band_noise(rng, n, 75.0, 240.0, order=2) * np.sin(math.pi * t / dur)
        out = 0.76 * scrape1 * env1 + 0.70 * scrape2 * env2 + 0.22 * pressure
        return out

    return gen


def make_foley_gen(kind: str, variant: int) -> Callable[[np.random.Generator, int], np.ndarray]:
    def gen(rng: np.random.Generator, _v: int = variant) -> np.ndarray:
        if kind == "riot_gear_rattle":
            dur = float(rng.uniform(0.30, 0.46))
            n = int(round(dur * SAMPLE_RATE))
            out = np.zeros(n, dtype=np.float64)
            # Soft tactical nylon brush
            brush = _band_noise(rng, n, 600.0, 2400.0, order=3) * _apply_envelope_points(
                n, [(0.0, 0.0), (0.18, 0.55), (0.65, 0.35), (1.0, 0.0)]
            )
            out += 0.24 * brush
            # 3-5 dull hard-plastic & muted metal buckle clacks
            n_hits = int(rng.integers(3, 6))
            for hi in range(n_hits):
                pos = int((hi + rng.uniform(0.10, 0.72)) / n_hits * (n - 2600))
                hdur = int(rng.uniform(0.035, 0.078) * SAMPLE_RATE)
                if pos + hdur >= n:
                    hdur = n - pos - 1
                if hdur < 200:
                    continue
                t = np.arange(hdur, dtype=np.float64) / SAMPLE_RATE
                vel = float(rng.uniform(0.45, 1.0))
                f1 = float(rng.uniform(420.0, 760.0))
                f2 = f1 * float(rng.uniform(1.75, 2.35))
                f3 = float(rng.uniform(1400.0, 2280.0))
                clack = (
                    0.50 * np.sin(2.0 * math.pi * f1 * t) * np.exp(-t * 68.0)
                    + 0.32 * np.sin(2.0 * math.pi * f2 * t + 0.5) * np.exp(-t * 92.0)
                    + 0.20 * np.sin(2.0 * math.pi * f3 * t + 1.2) * np.exp(-t * 120.0)
                )
                hit_n = _band_noise(rng, hdur, 650.0, 2800.0, order=3) * np.exp(-t * 130.0)
                out[pos : pos + hdur] += vel * (clack + 0.24 * hit_n)
            return out

        # body_fall: fabric rustle -> heavy torso thud -> secondary limb settle
        dur = float(rng.uniform(0.68, 0.98))
        n = int(round(dur * SAMPLE_RATE))
        t = np.arange(n, dtype=np.float64) / SAMPLE_RATE
        out = np.zeros(n, dtype=np.float64)
        # Fabric whoosh before impact
        whoosh = _band_noise(rng, n, 260.0, 1400.0, order=3) * _apply_envelope_points(
            n, [(0.0, 0.0), (0.14, 0.52), (0.30, 0.22), (0.65, 0.14), (1.0, 0.0)]
        )
        out += 0.35 * whoosh
        # Main heavy soft body impact
        imp_pos = int(rng.uniform(0.18, 0.26) * n)
        imp_len = n - imp_pos
        ti = np.arange(imp_len, dtype=np.float64) / SAMPLE_RATE
        f_body = np.linspace(float(rng.uniform(86.0, 108.0)), float(rng.uniform(40.0, 52.0)), imp_len)
        ph = 2.0 * math.pi * np.cumsum(f_body / SAMPLE_RATE)
        thud = np.sin(ph) * np.exp(-ti * 15.0)
        slap = _band_noise(rng, imp_len, 120.0, 880.0, order=3) * np.exp(-ti * 30.0)
        out[imp_pos:] += 0.95 * thud + 0.45 * slap
        # Secondary limb settle thump
        sec_pos = int(rng.uniform(0.52, 0.64) * n)
        sec_len = n - sec_pos
        ts = np.arange(sec_len, dtype=np.float64) / SAMPLE_RATE
        sec_thud = np.sin(2.0 * math.pi * float(rng.uniform(62.0, 82.0)) * ts) * np.exp(-ts * 22.0)
        sec_cloth = _band_noise(rng, sec_len, 350.0, 1700.0, order=3) * np.exp(-ts * 14.0)
        out[sec_pos:] += 0.42 * sec_thud + 0.22 * sec_cloth
        return out

    return gen


# ---------------------------------------------------------------------------
# Canonical 177-Clip Catalog
# ---------------------------------------------------------------------------


def build_catalog() -> List[ClipSpec]:
    specs: List[ClipSpec] = []

    def add_group(
        category: str,
        owner: str,
        folder: str,
        kind: str,
        count: int,
        min_dur: float,
        max_dur: float,
        target_rms: float,
        gen_factory: Callable[[str, int], Callable[[np.random.Generator, int], np.ndarray]],
        recipe_prefix: str,
    ) -> None:
        for idx in range(1, count + 1):
            rel = f"Assets/_Project/Resources/Audio/{folder}/{kind}_{idx:02d}.wav"
            cid = f"{owner}.{kind}.{idx:02d}"
            specs.append(
                ClipSpec(
                    clip_id=cid,
                    relative_path=rel,
                    category=category,
                    archetype_or_surface=owner,
                    kind=kind,
                    variant=idx,
                    recipe_name=f"{recipe_prefix}.{kind}.v1",
                    min_duration_sec=min_dur,
                    max_duration_sec=max_dur,
                    target_rms=target_rms,
                    generator=gen_factory(kind, idx),
                )
            )

    # Footsteps: 4 surfaces x 5 gaits x 4 variants = 80
    surfaces = ["ConcreteAsphalt", "Wood", "DirtFoliage", "Metal"]
    gaits = [
        ("boot_walk", 0.14, 0.22, 0.135),
        ("boot_run", 0.13, 0.20, 0.155),
        ("shuffle", 0.22, 0.32, 0.115),
        ("heavy_stomp", 0.24, 0.36, 0.175),
        ("crawl_scrape", 0.28, 0.44, 0.110),
    ]
    for surf in surfaces:
        for gait, mn, mx, rms in gaits:
            add_group(
                "footstep",
                surf,
                f"Footsteps/{surf}",
                gait,
                4,
                mn,
                mx,
                rms,
                lambda g, v, s=surf: make_footstep_gen(s, g, v),
                f"footstep.{surf.lower()}",
            )

    # Foley: 6 clips
    add_group("foley", "Foley", "Footsteps/Foley", "riot_gear_rattle", 3, 0.26, 0.50, 0.125, make_foley_gen, "foley")
    add_group("foley", "Foley", "Footsteps/Foley", "body_fall", 3, 0.62, 1.05, 0.165, make_foley_gen, "foley")

    # Walker: 21 clips
    for kind, cnt, mn, mx, rms in [
        ("idle", 4, 0.72, 1.40, 0.135),
        ("investigate", 2, 0.60, 1.12, 0.145),
        ("aggro", 3, 0.64, 1.20, 0.165),
        ("chase", 3, 0.50, 1.00, 0.155),
        ("attack", 3, 0.36, 0.72, 0.175),
        ("pain", 3, 0.32, 0.70, 0.160),
        ("death", 3, 1.00, 1.72, 0.150),
    ]:
        add_group("vocal", "Walker", "Zombies/Walker", kind, cnt, mn, mx, rms, make_walker_gen, "vocal.walker")

    # Runner: 15 clips
    for kind, cnt, mn, mx, rms in [
        ("idle", 2, 0.50, 1.00, 0.130),
        ("aggro", 3, 0.50, 1.00, 0.165),
        ("chase_pant", 3, 0.60, 1.25, 0.140),
        ("attack", 3, 0.30, 0.62, 0.175),
        ("pain", 2, 0.28, 0.60, 0.155),
        ("death", 2, 0.78, 1.40, 0.145),
    ]:
        add_group("vocal", "Runner", "Zombies/Runner", kind, cnt, mn, mx, rms, make_runner_gen, "vocal.runner")

    # Howler: 10 clips
    for kind, cnt, mn, mx, rms in [
        ("idle_whimper", 2, 0.80, 1.42, 0.125),
        ("windup", 2, 0.60, 1.10, 0.145),
        ("scream", 2, 1.20, 1.70, 0.185),
        ("pain", 2, 0.32, 0.68, 0.155),
        ("death", 2, 0.96, 1.58, 0.145),
    ]:
        add_group("vocal", "Howler", "Zombies/Howler", kind, cnt, mn, mx, rms, make_howler_gen, "vocal.howler")

    # Riot: 13 clips
    for kind, cnt, mn, mx, rms in [
        ("idle", 3, 0.68, 1.26, 0.135),
        ("aggro", 2, 0.60, 1.12, 0.165),
        ("chase", 2, 0.50, 0.96, 0.155),
        ("attack", 2, 0.36, 0.74, 0.175),
        ("pain", 2, 0.32, 0.70, 0.155),
        ("death", 2, 0.94, 1.58, 0.145),
    ]:
        add_group("vocal", "Riot", "Zombies/Riot", kind, cnt, mn, mx, rms, make_riot_gen, "vocal.riot.gasmask")

    # Crawler: 11 clips
    for kind, cnt, mn, mx, rms in [
        ("idle_hiss", 3, 0.68, 1.26, 0.125),
        ("ambush_aggro", 2, 0.52, 1.00, 0.165),
        ("attack", 2, 0.32, 0.68, 0.170),
        ("pain", 2, 0.30, 0.64, 0.150),
        ("death", 2, 0.88, 1.52, 0.140),
    ]:
        add_group("vocal", "Crawler", "Zombies/Crawler", kind, cnt, mn, mx, rms, make_crawler_gen, "vocal.crawler")

    # Bruiser: 13 clips
    for kind, cnt, mn, mx, rms in [
        ("idle", 3, 0.84, 1.50, 0.150),
        ("aggro", 2, 0.76, 1.32, 0.175),
        ("charge_roar", 2, 1.10, 1.62, 0.195),
        ("attack", 2, 0.42, 0.82, 0.185),
        ("pain", 2, 0.40, 0.80, 0.170),
        ("death", 2, 1.18, 1.80, 0.165),
    ]:
        add_group("vocal", "Bruiser", "Zombies/Bruiser", kind, cnt, mn, mx, rms, make_bruiser_gen, "vocal.bruiser.sub")

    # Ambient: 8 clips
    for kind, cnt, mn, mx, rms in [
        ("feeder", 3, 1.08, 1.78, 0.135),
        ("sleeper_wake", 2, 0.84, 1.40, 0.160),
        ("door_knock", 3, 1.10, 1.70, 0.155),
    ]:
        add_group("ambient", "Ambient", "Zombies/Ambient", kind, cnt, mn, mx, rms, make_ambient_gen, "ambient")

    return specs


def build_bank(repo_root: Path) -> Dict[str, object]:
    specs = build_catalog()
    manifest_entries: List[Dict[str, object]] = []
    total_raw_bytes = 0
    total_duration_sec = 0.0

    for spec in specs:
        seed = stable_seed(spec.clip_id)
        rng = np.random.default_rng(seed)
        raw = spec.generator(rng, spec.variant)

        # Tune high-pass & fade lengths per category/archetype
        if spec.archetype_or_surface == "Bruiser" or spec.kind in ("heavy_stomp", "body_fall", "door_knock"):
            hp_hz = 24.0
        elif spec.category == "footstep":
            hp_hz = 32.0
        else:
            hp_hz = 28.0

        if spec.category == "footstep":
            fi_sec = 0.009
            fo_sec = 0.018
        else:
            fi_sec = 0.011
            fo_sec = 0.024

        samples = finalize_clip(raw, spec.target_rms, hp_cutoff_hz=hp_hz, fade_in_sec=fi_sec, fade_out_sec=fo_sec)
        dur_sec = len(samples) / float(SAMPLE_RATE)
        if not (spec.min_duration_sec <= dur_sec <= spec.max_duration_sec):
            raise ValueError(
                f"{spec.clip_id}: duration {dur_sec:.3f}s outside [{spec.min_duration_sec}, {spec.max_duration_sec}]"
            )

        out_path = repo_root / Path(spec.relative_path)
        write_wav_pcm16_mono(out_path, samples, SAMPLE_RATE)
        file_bytes = out_path.stat().st_size
        total_raw_bytes += file_bytes
        total_duration_sec += dur_sec

        recommended_load = "DecompressOnLoad" if dur_sec <= LOAD_TYPE_THRESHOLD_SEC else "CompressedInMemory"
        manifest_entries.append(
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
        "clipCount": len(manifest_entries),
        "entries": manifest_entries,
    }

    manifest_path = repo_root / "Tools" / "Audio" / "audio_manifest.json"
    manifest_path.parent.mkdir(parents=True, exist_ok=True)
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")

    est_vorbis_mb_96k = (total_duration_sec * (96_000.0 / 8.0)) / (1024.0 * 1024.0)
    return {
        "clipCount": len(manifest_entries),
        "totalDurationSec": round(total_duration_sec, 3),
        "totalRawBytes": total_raw_bytes,
        "totalRawMB": round(total_raw_bytes / (1024.0 * 1024.0), 3),
        "estimatedVorbis96kMB": round(est_vorbis_mb_96k, 3),
        "manifestPath": str(manifest_path),
    }


def main() -> int:
    parser = argparse.ArgumentParser(description="Build deterministic CC0-1.0 ZSE zombie & footstep WAV bank.")
    parser.add_argument(
        "--repo-root",
        type=Path,
        default=Path(__file__).resolve().parents[2],
        help="Repository/worktree root (default: two directories above Tools/Audio).",
    )
    args = parser.parse_args()
    summary = build_bank(args.repo_root.resolve())
    print(
        f"Built {summary['clipCount']} clips | duration={summary['totalDurationSec']:.2f}s | "
        f"raw={summary['totalRawMB']:.2f} MB | est_vorbis_96k={summary['estimatedVorbis96kMB']:.2f} MB"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
