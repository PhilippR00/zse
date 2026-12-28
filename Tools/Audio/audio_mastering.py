#!/usr/bin/env python3
"""ZSE Audio-Pipeline v2 · Soft-Warm Organic Mastering & Technical QA library.

Zero PyTorch/CUDA dependencies — runs cleanly in both standard Python 3.13 and M:\\ZSE-Audio-Cache\\.venv.
Implements Philipp's permanent "ZSE Soft-Warm" mastering standard (Stand: 2026-12-28):
  - Gentle presence softening (-4.0 to -6.0 dB around 3.0-4.0 kHz)
  - Warm 12 dB/oct low-pass roll-off (3.4-7.2 kHz) + subtle low-mid body warmth
  - Relaxed peak ceilings (0.24-0.72) & soft attack rounding so sounds sit naturally in the world
  - Equal-power seamless crossfade loops for stereo sector ambience beds
"""

from __future__ import annotations

import math
import subprocess
import wave
from dataclasses import dataclass
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import numpy as np
from scipy import signal

TARGET_SR = 44100
DEFAULT_PEAK_CEILING = 0.74
MIN_UNITY_CLIP_DURATION_SEC = 0.068  # Safely > 0.05s EditMode audit threshold

CATEGORY_PROFILES: Dict[str, Dict[str, float]] = {
    "vocal": {
        "rms": 0.105,
        "hp_hz": 60.0,
        "lp_hz": 6800.0,
        "peak": 0.66,
        "fade_in": 0.014,
        "fade_out": 0.055,
        "trim_db": -36.0,
        "pres_hz": 3400.0,
        "pres_db": -4.0,
        "warm_hz": 220.0,
        "warm_db": 1.8,
        "air_wet": 0.08,
    },
    "vocal_loud": {
        "rms": 0.128,
        "hp_hz": 55.0,
        "lp_hz": 7200.0,
        "peak": 0.70,
        "fade_in": 0.012,
        "fade_out": 0.060,
        "trim_db": -36.0,
        "pres_hz": 3500.0,
        "pres_db": -4.2,
        "warm_hz": 200.0,
        "warm_db": 2.0,
        "air_wet": 0.09,
    },
    "vocal_bruiser": {
        "rms": 0.132,
        "hp_hz": 42.0,
        "lp_hz": 5200.0,
        "peak": 0.70,
        "fade_in": 0.014,
        "fade_out": 0.065,
        "trim_db": -36.0,
        "pres_hz": 3000.0,
        "pres_db": -4.5,
        "warm_hz": 100.0,
        "warm_db": 4.2,
        "air_wet": 0.09,
    },
    "vocal_howler": {
        "rms": 0.125,
        "hp_hz": 160.0,
        "lp_hz": 7400.0,
        "peak": 0.68,
        "fade_in": 0.012,
        "fade_out": 0.060,
        "trim_db": -36.0,
        "pres_hz": 3800.0,
        "pres_db": -3.2,
        "warm_hz": 1400.0,
        "warm_db": 2.2,
        "air_wet": 0.10,
    },
    "footstep": {
        "rms": 0.072,
        "hp_hz": 50.0,
        "lp_hz": 5800.0,
        "peak": 0.52,
        "fade_in": 0.006,
        "fade_out": 0.035,
        "trim_db": -36.0,
        "pres_hz": 3600.0,
        "pres_db": -4.5,
        "warm_hz": 240.0,
        "warm_db": 2.0,
        "air_wet": 0.06,
    },
    "footstep_metal": {
        "rms": 0.070,
        "hp_hz": 55.0,
        "lp_hz": 5400.0,
        "peak": 0.50,
        "fade_in": 0.007,
        "fade_out": 0.040,
        "trim_db": -36.0,
        "pres_hz": 3700.0,
        "pres_db": -5.8,
        "warm_hz": 260.0,
        "warm_db": 2.2,
        "air_wet": 0.06,
    },
    "footstep_heavy": {
        "rms": 0.088,
        "hp_hz": 40.0,
        "lp_hz": 5000.0,
        "peak": 0.58,
        "fade_in": 0.006,
        "fade_out": 0.042,
        "trim_db": -36.0,
        "pres_hz": 3400.0,
        "pres_db": -4.8,
        "warm_hz": 145.0,
        "warm_db": 3.4,
        "air_wet": 0.07,
    },
    "weapon": {
        "rms": 0.135,
        "hp_hz": 42.0,
        "lp_hz": 6600.0,
        "peak": 0.72,
        "fade_in": 0.006,
        "fade_out": 0.065,
        "trim_db": -38.0,
        "pres_hz": 3400.0,
        "pres_db": -5.0,
        "warm_hz": 175.0,
        "warm_db": 2.8,
        "air_wet": 0.08,
    },
    "weapon_heavy": {
        "rms": 0.145,
        "hp_hz": 36.0,
        "lp_hz": 6000.0,
        "peak": 0.74,
        "fade_in": 0.005,
        "fade_out": 0.075,
        "trim_db": -38.0,
        "pres_hz": 3200.0,
        "pres_db": -4.8,
        "warm_hz": 135.0,
        "warm_db": 3.5,
        "air_wet": 0.09,
    },
    "weapon_suppressed": {
        "rms": 0.095,
        "hp_hz": 65.0,
        "lp_hz": 4800.0,
        "peak": 0.58,
        "fade_in": 0.005,
        "fade_out": 0.045,
        "trim_db": -38.0,
        "pres_hz": 3100.0,
        "pres_db": -4.8,
        "warm_hz": 210.0,
        "warm_db": 2.0,
        "air_wet": 0.05,
    },
    "melee_swing": {
        "rms": 0.085,
        "hp_hz": 60.0,
        "lp_hz": 4600.0,
        "peak": 0.56,
        "fade_in": 0.012,
        "fade_out": 0.050,
        "trim_db": -36.0,
        "pres_hz": 3200.0,
        "pres_db": -4.5,
        "warm_hz": 220.0,
        "warm_db": 2.2,
        "air_wet": 0.05,
    },
    "impact": {
        "rms": 0.112,
        "hp_hz": 45.0,
        "lp_hz": 5800.0,
        "peak": 0.66,
        "fade_in": 0.005,
        "fade_out": 0.045,
        "trim_db": -38.0,
        "pres_hz": 3500.0,
        "pres_db": -5.0,
        "warm_hz": 190.0,
        "warm_db": 2.6,
        "air_wet": 0.07,
    },
    "foley": {
        "rms": 0.072,
        "hp_hz": 70.0,
        "lp_hz": 5600.0,
        "peak": 0.52,
        "fade_in": 0.008,
        "fade_out": 0.045,
        "trim_db": -36.0,
        "pres_hz": 4000.0,
        "pres_db": -5.5,
        "warm_hz": 280.0,
        "warm_db": 2.2,
        "air_wet": 0.06,
    },
    "foley_cloth": {
        "rms": 0.064,
        "hp_hz": 85.0,
        "lp_hz": 4200.0,
        "peak": 0.46,
        "fade_in": 0.015,
        "fade_out": 0.055,
        "trim_db": -36.0,
        "pres_hz": 3600.0,
        "pres_db": -6.0,
        "warm_hz": 300.0,
        "warm_db": 2.0,
        "air_wet": 0.05,
    },
    "foley_low": {
        "rms": 0.092,
        "hp_hz": 32.0,
        "lp_hz": 1200.0,
        "peak": 0.55,
        "fade_in": 0.010,
        "fade_out": 0.055,
        "trim_db": -38.0,
        "pres_hz": 900.0,
        "pres_db": -4.0,
        "warm_hz": 85.0,
        "warm_db": 4.0,
        "air_wet": 0.04,
    },
    "ui": {
        "rms": 0.068,
        "hp_hz": 90.0,
        "lp_hz": 4800.0,
        "peak": 0.46,
        "fade_in": 0.004,
        "fade_out": 0.022,
        "trim_db": -40.0,
        "pres_hz": 3500.0,
        "pres_db": -4.5,
        "warm_hz": 320.0,
        "warm_db": 1.5,
        "air_wet": 0.0,
    },
    "ambience_bed": {
        "rms": 0.028,
        "hp_hz": 55.0,
        "lp_hz": 3400.0,
        "peak": 0.26,
        "fade_in": 0.35,
        "fade_out": 0.35,
        "trim_db": -90.0,
        "pres_hz": 2600.0,
        "pres_db": -4.5,
        "warm_hz": 180.0,
        "warm_db": 1.2,
        "air_wet": 0.0,
    },
    "ambience_stinger": {
        "rms": 0.054,
        "hp_hz": 55.0,
        "lp_hz": 4400.0,
        "peak": 0.42,
        "fade_in": 0.060,
        "fade_out": 0.240,
        "trim_db": -42.0,
        "pres_hz": 3000.0,
        "pres_db": -4.5,
        "warm_hz": 200.0,
        "warm_db": 1.5,
        "air_wet": 0.10,
    },
    "ambience_stinger_low": {
        "rms": 0.058,
        "hp_hz": 38.0,
        "lp_hz": 1800.0,
        "peak": 0.44,
        "fade_in": 0.065,
        "fade_out": 0.240,
        "trim_db": -42.0,
        "pres_hz": 1600.0,
        "pres_db": -5.0,
        "warm_hz": 120.0,
        "warm_db": 3.5,
        "air_wet": 0.10,
    },
}


@dataclass
class TechMetrics:
    duration_sec: float
    sample_rate: int
    channels: int
    peak: float
    rms: float
    crest_db: float
    dc_offset: float
    start_abs: float
    end_abs: float
    spectral_flatness: float
    spectral_centroid_hz: float
    narrow_peak_ratio: float
    hf_ratio: float
    clipped_samples: int
    tech_pass: bool
    notes: str


def load_audio_any(path: Path, target_sr: int = TARGET_SR, mono: bool = True) -> Tuple[np.ndarray, int]:
    """Decode WAV/OGG/FLAC/MP3/M4A via soundfile (if installed) or ffmpeg fallback."""
    if path.suffix.lower() == ".wav":
        try:
            with wave.open(str(path), "rb") as wf:
                ch = wf.getnchannels()
                sw = wf.getsampwidth()
                sr = wf.getframerate()
                if sw == 2:
                    raw = wf.readframes(wf.getnframes())
                    data = np.frombuffer(raw, dtype="<i2").astype(np.float64) / 32768.0
                    if ch > 1:
                        data = data.reshape(-1, ch)
                    else:
                        data = data[:, None]
                    return _format_channels_and_sr(data, sr, target_sr, mono), target_sr
        except Exception:
            pass
    try:
        import soundfile as sf

        data, sr = sf.read(str(path), dtype="float64", always_2d=True)
        return _format_channels_and_sr(data, sr, target_sr, mono), target_sr
    except Exception:
        ch = 1 if mono else 2
        cmd = [
            "ffmpeg",
            "-v",
            "error",
            "-i",
            str(path),
            "-f",
            "f32le",
            "-acodec",
            "pcm_f32le",
            "-ac",
            str(ch),
            "-ar",
            str(target_sr),
            "-",
        ]
        raw = subprocess.check_output(cmd)
        arr = np.frombuffer(raw, dtype="<f4").astype(np.float64)
        if not mono:
            arr = arr.reshape(-1, 2)
        return arr, target_sr


def _format_channels_and_sr(data: np.ndarray, sr: int, target_sr: int, mono: bool) -> np.ndarray:
    if mono and data.shape[1] > 1:
        data = np.mean(data, axis=1, keepdims=True)
    elif not mono and data.shape[1] == 1:
        data = np.repeat(data, 2, axis=1)
    elif not mono and data.shape[1] > 2:
        data = data[:, :2]
    if sr != target_sr:
        g = math.gcd(sr, target_sr)
        cols = [signal.resample_poly(data[:, c], target_sr // g, sr // g) for c in range(data.shape[1])]
        data = np.stack(cols, axis=1)
    return data[:, 0] if mono else data


def _butter_hp(x: np.ndarray, hz: float, sr: int = TARGET_SR) -> np.ndarray:
    if hz <= 0.0 or len(x) < 64:
        return x
    sos = signal.butter(2, float(np.clip(hz / (sr * 0.5), 1e-4, 0.95)), btype="high", output="sos")
    return signal.sosfiltfilt(sos, x, axis=0)


def _butter_lp(x: np.ndarray, hz: float, order: int = 2, sr: int = TARGET_SR) -> np.ndarray:
    if hz <= 0.0 or hz >= sr * 0.47 or len(x) < 64:
        return x
    sos = signal.butter(order, float(np.clip(hz / (sr * 0.5), 1e-4, 0.96)), btype="low", output="sos")
    return signal.sosfiltfilt(sos, x, axis=0)


def _peaking_eq(x: np.ndarray, f0: float, q: float, gain_db: float, sr: int = TARGET_SR) -> np.ndarray:
    if abs(gain_db) < 0.05 or len(x) < 32:
        return x
    f0 = float(np.clip(f0, 30.0, sr * 0.45))
    a_lin = 10.0 ** (gain_db / 40.0)
    w0 = 2.0 * math.pi * f0 / sr
    alpha = math.sin(w0) / (2.0 * max(0.3, q))
    cos_w0 = math.cos(w0)
    a0 = 1.0 + alpha / a_lin
    b = np.array([1.0 + alpha * a_lin, -2.0 * cos_w0, 1.0 - alpha * a_lin]) / a0
    a = np.array([1.0, (-2.0 * cos_w0) / a0, (1.0 - alpha / a_lin) / a0])
    return signal.lfilter(b, a, x, axis=0)


def pitch_shift_simple(x: np.ndarray, semitones: float) -> np.ndarray:
    """Natural tape-style slight pitch/speed shift (great for subtle footstep/impact variant diversity)."""
    if abs(semitones) < 1e-3 or len(x) < 32:
        return x
    ratio = 2.0 ** (semitones / 12.0)
    new_len = max(32, int(round(len(x) / ratio)))
    idx = np.linspace(0.0, len(x) - 1.0, new_len, endpoint=True)
    if x.ndim == 1:
        return np.interp(idx, np.arange(len(x)), x)
    return np.stack([np.interp(idx, np.arange(len(x)), x[:, c]) for c in range(x.shape[1])], axis=1)


def apply_riot_helmet_filter(x: np.ndarray, sr: int = TARGET_SR) -> np.ndarray:
    """Warm physical visor/gas-mask cavity filter concentrating vocal energy in ~280-1700 Hz."""
    y = _butter_hp(x, 240.0, sr)
    y = _butter_lp(y, 1750.0, order=3, sr=sr)
    y = _peaking_eq(y, 560.0, 2.0, 4.2, sr)
    y = _peaking_eq(y, 1250.0, 2.2, 2.5, sr)
    delay = int(0.012 * sr)
    if len(y) > delay:
        slap = np.zeros_like(y)
        slap[delay:] = y[:-delay] * 0.14
        y = y * 0.89 + _butter_lp(slap, 1600.0, order=2, sr=sr)
    return y


def _apply_warm_air_distance(x: np.ndarray, wet: float, sr: int = TARGET_SR) -> np.ndarray:
    if wet <= 0.005 or len(x) < 512:
        return x
    taps = ((0.017, 0.55), (0.029, 0.35), (0.043, 0.22))
    pad_n = int(0.055 * sr)
    pad_shape = (pad_n,) if x.ndim == 1 else (pad_n, x.shape[1])
    xp = np.concatenate([x, np.zeros(pad_shape, dtype=np.float64)], axis=0)
    refl = np.zeros_like(xp)
    for d_sec, gain in taps:
        d = int(round(d_sec * sr))
        if d < len(xp):
            refl[d:] += xp[:-d] * gain
    refl = _butter_lp(refl, 1700.0, order=2, sr=sr)
    return (1.0 - wet) * xp + wet * refl


def trim_silence(
    x: np.ndarray,
    sr: int = TARGET_SR,
    threshold_db: float = -38.0,
    pre_ms: float = 10.0,
    post_ms: float = 40.0,
    max_duration_sec: Optional[float] = None,
) -> np.ndarray:
    env = np.max(np.abs(x), axis=1) if x.ndim == 2 else np.abs(x)
    peak = float(np.max(env))
    if peak < 1e-7:
        return x
    thresh = peak * (10.0 ** (threshold_db / 20.0))
    idx = np.where(env >= thresh)[0]
    if len(idx) == 0:
        return x
    start = max(0, int(idx[0] - pre_ms * sr / 1000.0))
    end = min(len(x), int(idx[-1] + post_ms * sr / 1000.0))
    y = x[start:end]
    if max_duration_sec is not None:
        max_n = int(round(max_duration_sec * sr))
        if len(y) > max_n:
            y = y[:max_n]
    return y


def make_seamless_loop(x: np.ndarray, crossfade_sec: float = 2.0, sr: int = TARGET_SR) -> np.ndarray:
    xf = int(round(crossfade_sec * sr))
    if len(x) < xf * 3:
        xf = max(128, len(x) // 4)
    body = x[:-xf].copy()
    tail = x[-xf:]
    head = x[:xf]
    theta = np.linspace(0.0, math.pi * 0.5, xf, endpoint=False)
    fade_in = np.sin(theta)
    fade_out = np.cos(theta)
    if x.ndim == 2:
        fade_in = fade_in[:, None]
        fade_out = fade_out[:, None]
    body[:xf] = head * fade_in + tail * fade_out
    return body


def soft_limit(x: np.ndarray, peak_limit: float = DEFAULT_PEAK_CEILING) -> np.ndarray:
    knee = peak_limit * 0.62
    mag = np.abs(x)
    out = x.copy()
    above = mag > knee
    if np.any(above):
        excess = (mag[above] - knee) / max(1e-6, peak_limit - knee)
        out[above] = np.sign(x[above]) * (knee + (peak_limit - knee) * np.tanh(excess * 1.05))
    peak = float(np.max(np.abs(out)))
    if peak > peak_limit:
        out *= peak_limit / peak
    return out


def master_clip(
    x: np.ndarray,
    profile_name: str,
    *,
    sr: int = TARGET_SR,
    max_duration_sec: Optional[float] = None,
    min_duration_sec: Optional[float] = None,
    do_trim: bool = True,
    seamless_loop: bool = False,
    crossfade_sec: float = 2.0,
    riot_helmet: bool = False,
    pitch_semitones: float = 0.0,
    override_rms: Optional[float] = None,
    peak_limit: Optional[float] = None,
    post_ms: float = 45.0,
    pre_ms: float = 10.0,
) -> np.ndarray:
    p = CATEGORY_PROFILES[profile_name]
    target_rms = override_rms if override_rms is not None else p["rms"]
    cap_peak = peak_limit if peak_limit is not None else p["peak"]

    y = np.asarray(x, dtype=np.float64)
    y = np.nan_to_num(y, nan=0.0, posinf=0.0, neginf=0.0)
    if abs(pitch_semitones) > 1e-3:
        y = pitch_shift_simple(y, pitch_semitones)
    y = y - np.mean(y, axis=0, keepdims=True)
    y = _butter_hp(y, p["hp_hz"], sr)

    if riot_helmet:
        y = apply_riot_helmet_filter(y, sr)

    y = _peaking_eq(y, p["pres_hz"], 0.85, p["pres_db"], sr)
    y = _peaking_eq(y, p["warm_hz"], 0.90, p["warm_db"], sr)
    y = _butter_lp(y, p["lp_hz"], order=2, sr=sr)

    if do_trim and not seamless_loop:
        y = trim_silence(
            y,
            sr,
            threshold_db=p["trim_db"],
            pre_ms=pre_ms,
            post_ms=post_ms,
            max_duration_sec=max_duration_sec,
        )
    elif max_duration_sec is not None and not seamless_loop:
        max_n = int(round(max_duration_sec * sr))
        if len(y) > max_n:
            y = y[:max_n]

    if not seamless_loop and p["air_wet"] > 0.0:
        y = _apply_warm_air_distance(y, p["air_wet"], sr)
        if max_duration_sec is not None:
            max_n = int(round(max_duration_sec * sr))
            if len(y) > max_n:
                y = y[:max_n]

    if seamless_loop:
        y = make_seamless_loop(y, crossfade_sec=crossfade_sec, sr=sr)
        if max_duration_sec is not None:
            max_n = int(round(max_duration_sec * sr))
            if len(y) > max_n:
                y = y[:max_n]

    eff_min = max(MIN_UNITY_CLIP_DURATION_SEC, min_duration_sec or 0.0)
    min_n = int(round(eff_min * sr))
    if len(y) < min_n:
        pad_shape = (min_n - len(y),) if y.ndim == 1 else (min_n - len(y), y.shape[1])
        y = np.concatenate([y, np.zeros(pad_shape, dtype=np.float64)], axis=0)

    n = len(y)
    # Apply gentle cosine head/tail fades even on ambience_bed so overlapping PlayOneShot triggers crossfade silently!
    fi = min(max(24, int(round(p["fade_in"] * sr))), n // 4)
    fo = min(max(48, int(round(p["fade_out"] * sr))), n // 3)
    w_in = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, fi, endpoint=True))
    w_out = 0.5 + 0.5 * np.cos(np.linspace(0.0, math.pi, fo, endpoint=True))
    if y.ndim == 2:
        y[:fi] *= w_in[:, None]
        y[-fo:] *= w_out[:, None]
    else:
        y[:fi] *= w_in
        y[-fo:] *= w_out

    rms = float(np.sqrt(np.mean(y * y)))
    if rms < 1e-8:
        raise ValueError("Clip is silent after filtering/trimming")
    y = y * (target_rms / rms)
    y = soft_limit(y, peak_limit=cap_peak)

    if profile_name in ("vocal", "vocal_loud", "vocal_bruiser", "vocal_howler", "ambience_bed", "ambience_stinger", "ambience_stinger_low"):
        rms2 = float(np.sqrt(np.mean(y * y)))
        peak2 = float(np.max(np.abs(y)))
        if rms2 < target_rms * 0.85 and peak2 < cap_peak:
            gain = min(target_rms / max(rms2, 1e-9), cap_peak / max(peak2, 1e-9))
            y = soft_limit(y * gain, peak_limit=cap_peak)

    y = y - np.mean(y, axis=0, keepdims=True)
    peak = float(np.max(np.abs(y)))
    if peak > cap_peak:
        y *= cap_peak / peak

    y[0] = 0.0
    y[-1] = 0.0
    return y


def extract_event_windows(
    x: np.ndarray,
    sr: int = TARGET_SR,
    max_window_sec: float = 2.0,
    min_window_sec: float = 0.20,
    mode: str = "burst",
    max_windows: int = 8,
) -> List[np.ndarray]:
    """Extract distinct active candidate windows from a 10 s AI generation."""
    mono = x if x.ndim == 1 else np.mean(x, axis=1)
    n = len(mono)
    max_n = int(round(max_window_sec * sr))
    min_n = int(round(min_window_sec * sr))
    if n <= max_n:
        return [x]

    win_hop = max(128, int(round(0.020 * sr)))
    n_frames = max(1, (n - win_hop) // win_hop)
    trimmed = mono[: n_frames * win_hop].reshape(n_frames, win_hop)
    frame_rms = np.sqrt(np.mean(trimmed * trimmed, axis=1))
    peak_rms = float(np.max(frame_rms))
    if peak_rms < 1e-6:
        return [x[:max_n]]

    if mode == "window":
        step = max(win_hop, int(round(1.1 * sr)))
        scored = []
        for s in range(0, n - max_n + 1, step):
            seg = mono[s : s + max_n]
            seg_rms = float(np.sqrt(np.mean(seg * seg)))
            seg_pk = float(np.max(np.abs(seg)))
            if seg_rms < 0.004:
                continue
            crest = seg_pk / max(seg_rms, 1e-6)
            score = seg_rms * (1.0 if 1.8 <= crest <= 12.0 else 0.5)
            scored.append((score, s))
        scored.sort(key=lambda t: -t[0])
        chosen: List[int] = []
        for _, s in scored:
            if all(abs(s - prev) >= int(1.0 * sr) for prev in chosen):
                chosen.append(s)
            if len(chosen) >= max_windows:
                break
        if not chosen:
            return [x[:max_n]]
        return [x[s : s + max_n] for s in chosen]

    thr_hi = peak_rms * 0.22
    thr_lo = peak_rms * 0.075
    active = frame_rms >= thr_lo
    bridge = max(1, int(round(0.110 / 0.020)))
    bridged = active.copy()
    i = 0
    while i < n_frames:
        if bridged[i]:
            i += 1
            continue
        j = i
        while j < n_frames and not bridged[j]:
            j += 1
        if 0 < i and j < n_frames and (j - i) <= bridge:
            bridged[i:j] = True
        i = j

    segments = []
    i = 0
    while i < n_frames:
        if not bridged[i]:
            i += 1
            continue
        j = i
        while j < n_frames and bridged[j]:
            j += 1
        seg_max = float(np.max(frame_rms[i:j]))
        if seg_max >= thr_hi:
            s_samp = max(0, (i * win_hop) - int(0.018 * sr))
            e_samp = min(n, (j * win_hop) + int(0.055 * sr))
            if (e_samp - s_samp) >= min_n:
                if (e_samp - s_samp) > max_n:
                    pk_rel = i + int(np.argmax(frame_rms[i:j]))
                    c_samp = pk_rel * win_hop
                    s_samp = max(0, min(n - max_n, c_samp - int(max_n * 0.28)))
                    e_samp = s_samp + max_n
                energy = float(np.mean(frame_rms[i:j] ** 2))
                segments.append((energy, s_samp, e_samp))
        i = j

    if len(segments) < max_windows:
        # Fallback: slice additional non-overlapping peak windows so variant banks always have enough distinct cuts
        step_n = max(min_n, max_n)
        for s_samp in range(0, n - max_n + 1, step_n):
            seg = mono[s_samp : s_samp + max_n]
            e = float(np.mean(seg * seg))
            if e > (peak_rms * 0.05) ** 2 and all(abs(s_samp - prev[1]) >= max_n // 2 for prev in segments):
                segments.append((e, s_samp, s_samp + max_n))

    if not segments:
        pk_f = int(np.argmax(frame_rms))
        s_samp = max(0, min(n - max_n, pk_f * win_hop - int(max_n * 0.20)))
        return [x[s_samp : s_samp + max_n]]

    segments.sort(key=lambda t: -t[0])
    return [x[s:e] for _, s, e in segments[:max_windows]]


def write_wav_pcm16(path: Path, x: np.ndarray, sr: int = TARGET_SR) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    arr = np.clip(x, -1.0, 1.0)
    pcm = np.round(arr * 32767.0).astype("<i2")
    channels = 1 if pcm.ndim == 1 else pcm.shape[1]
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(channels)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(pcm.tobytes())


def compute_metrics(x: np.ndarray, sr: int = TARGET_SR) -> TechMetrics:
    mono = x if x.ndim == 1 else np.mean(x, axis=1)
    ch = 1 if x.ndim == 1 else x.shape[1]
    n = len(mono)
    peak = float(np.max(np.abs(x)))
    rms = float(np.sqrt(np.mean(mono * mono)))
    crest_db = 20.0 * math.log10(max(peak, 1e-9) / max(rms, 1e-9))
    dc = float(np.abs(np.mean(mono)))
    start_abs = float(np.max(np.abs(x[0])))
    end_abs = float(np.max(np.abs(x[-1])))
    clipped = int(np.sum(np.abs(x) >= 0.999))

    nperseg = min(2048, max(256, 1 << max(8, int(math.floor(math.log2(max(256, n)))) - 1)))
    if nperseg > n:
        nperseg = max(64, n)
    f, psd = signal.welch(mono, fs=sr, nperseg=nperseg, window="hann", detrend="constant")
    mw = (f >= 50.0) & (f <= 18000.0)
    pw = psd[mw] + 1e-24
    flatness = float(np.exp(np.mean(np.log(pw))) / np.mean(pw))
    centroid = float(np.sum(f[mw] * pw) / np.sum(pw))

    w = np.hanning(n)
    spec = np.abs(np.fft.rfft(mono * w)) ** 2
    rf = np.fft.rfftfreq(n, d=1.0 / sr)
    total_e = float(np.sum(spec)) + 1e-24
    pk_i = int(np.argmax(spec))
    hb = max(2, int(round(15.0 / max(1e-6, sr / float(n)))))
    narrow = float(np.sum(spec[max(0, pk_i - hb) : min(len(spec), pk_i + hb + 1)]) / total_e)
    hf_e = float(np.sum(spec[(rf >= 8000.0) & (rf <= 18000.0)]))
    mid_e = float(np.sum(spec[(rf >= 100.0) & (rf <= 4000.0)])) + 1e-24
    hf_ratio = hf_e / mid_e

    notes: List[str] = []
    ok = True
    if peak > 0.92:
        ok = False
        notes.append("peak>0.92")
    if clipped > 0:
        ok = False
        notes.append(f"clipped={clipped}")
    if start_abs >= 0.01 or end_abs >= 0.01:
        ok = False
        notes.append("boundary_click")
    if narrow > 0.72:
        ok = False
        notes.append(f"beep_risk({narrow:.2f})")
    if flatness > 0.45:
        ok = False
        notes.append(f"white_noise_risk({flatness:.2f})")
    if dc > 0.01:
        ok = False
        notes.append(f"dc_offset({dc:.3f})")

    return TechMetrics(
        duration_sec=n / float(sr),
        sample_rate=sr,
        channels=ch,
        peak=peak,
        rms=rms,
        crest_db=crest_db,
        dc_offset=dc,
        start_abs=start_abs,
        end_abs=end_abs,
        spectral_flatness=flatness,
        spectral_centroid_hz=centroid,
        narrow_peak_ratio=narrow,
        hf_ratio=hf_ratio,
        clipped_samples=clipped,
        tech_pass=ok,
        notes=",".join(notes) if notes else "OK",
    )
