"""
ZSE Interior Wall Material Variant Generator (Export-Free — zero FBX outputs!)
=============================================================================
Generates 5 clean, seamless, tactile 1024x1024 URP PBR texture sets under
Assets/_Project/Art/Textures/V4/Architecture/ matching the exact naming,
luminance balance, micro-grain, and channel convention of T_V4_Interior_WallPeeling_*:
  - *_Albedo.png              (1024x1024 RGB, sRGB)
  - *_Normal.png              (1024x1024 RGB, tangent-space OpenGL +X/+Y/+Z)
  - *_AO.png                  (1024x1024 L, Linear)
  - *_MetallicSmoothness.png  (1024x1024 RGBA: R=Metallic, A=Smoothness)

Scale contract (after WorldCompilerEditor interior UV normalization):
  - 1 full UV tile [0..1] x [0..1] maps to exactly 2.00m (W) x 3.42m (H).
  - WallBrickCrack & WallWallpaper are mathematically seamless in both X and Y.
  - WallDampMold, WallIndustrial & WallTileHalf are mathematically seamless in X
    with clean, artifact-free top (ceiling) and bottom (floor) edges.

Variants (Issue #189 / polished for Issue #203):
  1. T_V4_Interior_WallBrickCrack  — crisp mineral plaster w/ sparse dusty terracotta NF brick chips
  2. T_V4_Interior_WallDampMold    — clean aged plaster w/ restrained lower tide-mark & mineral bloom
  3. T_V4_Interior_WallWallpaper   — muted vintage woven striped wallpaper w/ tiny corner peels
  4. T_V4_Interior_WallIndustrial  — clean precast utility wall w/ crisp dado, joints & subtle wear
  5. T_V4_Interior_WallTileHalf    — German 15x15cm glazed ceramic half-wall + crisp upper plaster

Run via:
  python Tools/Blender/generate_interior_wall_variants.py
"""

from __future__ import annotations

import os
import numpy as np
from PIL import Image

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "V4", "Architecture")
SIZE = 1024

# Precomputed FFT frequency grid for exact toroidal Gaussian blurring
_FREQ = np.fft.fftfreq(SIZE).astype(np.float32)
_RFREQ = np.fft.rfftfreq(SIZE).astype(np.float32)
_FREQ2 = (_FREQ[:, None] ** 2 + _RFREQ[None, :] ** 2).astype(np.float32)


# ---------------------------------------------------------------------------
# Deterministic Toroidal Noise, Blur, Voronoi & Relief Helpers
# ---------------------------------------------------------------------------

def _periodic_blur(arr: np.ndarray, sigma: float) -> np.ndarray:
    """Exact toroidal Gaussian blur via 2D real FFT (mathematically seamless!)."""
    if sigma <= 0.05:
        return arr.astype(np.float32, copy=False)
    kernel = np.exp(-2.0 * (np.pi ** 2) * (sigma ** 2) * _FREQ2)
    spec = np.fft.rfft2(arr.astype(np.float32, copy=False))
    return np.fft.irfft2(spec * kernel, s=arr.shape).astype(np.float32)


def _norm01(arr: np.ndarray) -> np.ndarray:
    mn = float(arr.min())
    mx = float(arr.max())
    if mx - mn < 1e-6:
        return np.full_like(arr, 0.5, dtype=np.float32)
    return (arr - mn) / (mx - mn)


def _norm_std(arr: np.ndarray) -> np.ndarray:
    """Zero-mean, unit-std normalization mapped softly into ~[0, 1]."""
    m = float(arr.mean())
    s = float(arr.std())
    if s < 1e-6:
        return np.full_like(arr, 0.5, dtype=np.float32)
    return np.clip((arr - m) / (s * 4.5) + 0.5, 0.0, 1.0)


def _fft_fbm(res: int, layers: list[tuple[float, float]], seed: int) -> np.ndarray:
    """Smooth multi-scale toroidal Gaussian noise with zero grid/bilinear artifacts."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((res, res), dtype=np.float32)
    total = 0.0
    for sigma, weight in layers:
        w = rng.standard_normal((res, res)).astype(np.float32)
        layer = _periodic_blur(w, sigma)
        s = float(layer.std())
        if s > 1e-6:
            layer /= s
        acc += layer * weight
        total += weight
    acc /= max(total, 1e-6)
    return np.clip(acc * 0.19 + 0.5, 0.0, 1.0)


def _periodic_sample(arr: np.ndarray, ux: np.ndarray, uy: np.ndarray) -> np.ndarray:
    """Toroidal bilinear lookup at pixel coords ux, uy."""
    h, w = arr.shape
    x0 = np.floor(ux).astype(np.int32) % w
    y0 = np.floor(uy).astype(np.int32) % h
    x1 = (x0 + 1) % w
    y1 = (y0 + 1) % h
    fx = ux - np.floor(ux)
    fy = uy - np.floor(uy)
    top = arr[y0, x0] * (1.0 - fx) + arr[y0, x1] * fx
    bot = arr[y1, x0] * (1.0 - fx) + arr[y1, x1] * fx
    return top * (1.0 - fy) + bot * fy


def _smoothstep(edge0, edge1, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - edge0) / np.maximum(edge1 - edge0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _periodic_voronoi_f1_f2(res: int, pts: np.ndarray, stretch_x: float = 1.0, stretch_y: float = 1.0):
    """Exact toroidal Voronoi F1, F2 distances for a small list of (y, x) seed coords in [0, 1)."""
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) / res
    f1 = np.full((res, res), 1e9, dtype=np.float32)
    f2 = np.full((res, res), 1e9, dtype=np.float32)
    for py, px in pts:
        dy = np.abs(yy - py)
        dy = np.minimum(dy, 1.0 - dy) * stretch_y
        dx = np.abs(xx - px)
        dx = np.minimum(dx, 1.0 - dx) * stretch_x
        d = np.sqrt(dx * dx + dy * dy)
        closer1 = d < f1
        f2 = np.where(closer1, f1, np.minimum(f2, d))
        f1 = np.where(closer1, d, f1)
    return f1, f2


def _plaster_surface(res: int, seed: int) -> tuple[np.ndarray, np.ndarray]:
    """
    Returns (albedo_delta, height_delta) matching the crisp matte Rauhfaser/mineral
    plaster look of T_V4_Interior_WallPeeling_Albedo.png.
    """
    rng = np.random.default_rng(seed)
    broad = _fft_fbm(res, [(46.0, 0.55), (18.0, 0.45)], seed + 1) - 0.5
    mid = _fft_fbm(res, [(6.5, 0.55), (2.8, 0.45)], seed + 2) - 0.5
    sand_raw = rng.standard_normal((res, res)).astype(np.float32)
    sand = np.clip(_periodic_blur(sand_raw, 0.75) * 0.65, -1.0, 1.0)

    # Sparse Rauhfaser / mineral aggregate flecks (tiny crisp raised grains, ~8% coverage)
    fleck_raw = rng.random((res, res), dtype=np.float32)
    flecks_a = _periodic_blur((fleck_raw > 0.992).astype(np.float32), 1.4)
    flecks_b = _periodic_blur((rng.random((res, res), dtype=np.float32) > 0.985).astype(np.float32), 0.85)
    stipple = np.clip(flecks_a * 11.0 + flecks_b * 5.2, 0.0, 1.0)

    # Subtle micro-relief lighting shadow hint on bottom-right side of stipple grains (adds tactile crispness)
    stipple_hi = stipple - np.roll(np.roll(stipple, 1, axis=0), 1, axis=1)
    albedo_delta = broad * 0.065 + mid * 0.032 + sand * 0.011 + stipple_hi * 0.038
    height_delta = broad * 0.04 + mid * 0.06 + sand * 0.025 + stipple * 0.14
    return albedo_delta.astype(np.float32), height_delta.astype(np.float32)


def _height_to_normal(height: np.ndarray, strength: float = 3.2) -> np.ndarray:
    # Periodic central differences (exact OpenGL +X/+Y/+Z tangent-space normal)
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nx = -dx
    ny = dy
    nz = np.ones_like(height)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    rgb = np.stack([
        (nx * inv_len) * 0.5 + 0.5,
        (ny * inv_len) * 0.5 + 0.5,
        (nz * inv_len) * 0.5 + 0.5,
    ], axis=-1)
    return np.clip(rgb, 0.0, 1.0)


def _height_ao(height: np.ndarray, depth: float = 0.85) -> np.ndarray:
    # Clean, bright crevice occlusion matching WallPeeling (mean ~0.93-0.96, zero muddy black halos!)
    blur = (_periodic_blur(height, 1.8) + _periodic_blur(height, 5.5) + _periodic_blur(height, 12.0)) / 3.0
    occ = np.clip((blur - height) * depth, 0.0, 0.28)
    return np.clip(1.0 - occ, 0.72, 1.0)


def _save_set(base_name: str, albedo: np.ndarray, height: np.ndarray,
              metallic: np.ndarray, smoothness: np.ndarray,
              ao_extra: np.ndarray | None = None, normal_strength: float = 3.2,
              ao_depth: float = 0.85):
    os.makedirs(OUT_DIR, exist_ok=True)
    nrm = _height_to_normal(height, strength=normal_strength)
    ao = _height_ao(height, depth=ao_depth)
    if ao_extra is not None:
        ao = np.clip(ao * ao_extra, 0.65, 1.0)

    alb_u8 = (np.clip(albedo, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)
    nrm_u8 = (np.clip(nrm, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)
    ao_u8 = (np.clip(ao, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)
    ms = np.zeros((SIZE, SIZE, 4), dtype=np.uint8)
    m_u8 = (np.clip(metallic, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)
    ms[..., 0] = m_u8
    ms[..., 1] = m_u8
    ms[..., 2] = m_u8
    ms[..., 3] = (np.clip(smoothness, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)

    Image.fromarray(alb_u8, "RGB").save(os.path.join(OUT_DIR, f"{base_name}_Albedo.png"))
    Image.fromarray(nrm_u8, "RGB").save(os.path.join(OUT_DIR, f"{base_name}_Normal.png"))
    Image.fromarray(ao_u8, "L").save(os.path.join(OUT_DIR, f"{base_name}_AO.png"))
    Image.fromarray(ms, "RGBA").save(os.path.join(OUT_DIR, f"{base_name}_MetallicSmoothness.png"))
    lum = 0.2126 * albedo[..., 0] + 0.7152 * albedo[..., 1] + 0.0722 * albedo[..., 2]
    dx = float(np.abs(albedo[:, 0, :] - albedo[:, -1, :]).mean())
    dy = float(np.abs(albedo[0, :, :] - albedo[-1, :, :]).mean())
    print(f"Generated {base_name:28s} seamX={dx:.4f} seamY={dy:.4f} "
          f"lum[p05={np.percentile(lum, 5):.3f} med={np.median(lum):.3f} p95={np.percentile(lum, 95):.3f}]")


# ---------------------------------------------------------------------------
# 1. Clean Mineral Plaster w/ Sparse Exposed Dusty German NF Brick Patches
#    (100% seamless in X & Y! Matches WallPeeling tone, grain & crisp flake edges)
# ---------------------------------------------------------------------------

def gen_brick_crack():
    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / SIZE
    rng = np.random.default_rng(20301)

    p_alb, p_h = _plaster_surface(SIZE, 20302)
    n_macro = _fft_fbm(SIZE, [(40.0, 0.6), (14.0, 0.4)], 20303)
    n_chip = _fft_fbm(SIZE, [(9.0, 0.55), (3.0, 0.30), (1.1, 0.15)], 20304)
    n_fine = _fft_fbm(SIZE, [(2.5, 0.55), (0.85, 0.45)], 20305)

    # Authentic German NF brick scale for 2.00m x 3.42m wall:
    # 240x71mm brick + 10-14mm mortar -> 8 columns x 40 courses (25.0cm x 8.55cm pitch!)
    cols, courses = 8, 40
    cy = yy * courses
    row = np.floor(cy).astype(np.int32)
    fx = (xx * cols + (row % 2) * 0.5) % cols
    bx = np.floor(fx).astype(np.int32)
    u = fx - bx
    v = cy - row

    # Crisp thin mortar joints with tiny organic chip jitter
    jv = (n_fine - 0.5) * 0.032
    ju = (n_fine - 0.5) * 0.016
    mortar_h = _smoothstep(0.055, 0.095, np.minimum(v, 1.0 - v) + jv)
    mortar_v = _smoothstep(0.022, 0.042, np.minimum(u, 1.0 - u) + ju)
    brick_face = mortar_h * mortar_v

    # Warm, dusty, limewashed old-interior terracotta brick (NO blood-red or near-black contrast!)
    b_val = rng.uniform(-0.045, 0.045, (courses, cols)).astype(np.float32)[row % courses, bx % cols]
    b_hue = rng.uniform(-0.028, 0.028, (courses, cols)).astype(np.float32)[row % courses, bx % cols]
    brick_dust = _smoothstep(0.42, 0.85, n_macro * 0.5 + n_fine * 0.5) * 0.24

    # Subtle per-brick kiln speckle/dust micro-variation (crisp, realistic, still bright!)
    brick_col = np.zeros((SIZE, SIZE, 3), dtype=np.float32)
    brick_col[..., 0] = 0.66 + b_val + b_hue + (n_fine - 0.5) * 0.095 + (n_chip - 0.5) * 0.045
    brick_col[..., 1] = 0.49 + b_val * 0.82 + b_hue * 0.25 + (n_fine - 0.5) * 0.075 + (n_chip - 0.5) * 0.032
    brick_col[..., 2] = 0.41 + b_val * 0.72 - b_hue * 0.25 + (n_fine - 0.5) * 0.068 + (n_chip - 0.5) * 0.025
    # Light lime/plaster dust veil clinging to exposed interior brick
    dust_col = np.array([0.75, 0.72, 0.67], dtype=np.float32)[None, None, :]
    brick_col = brick_col * (1.0 - brick_dust[..., None]) + dust_col * brick_dust[..., None]

    mortar_col = np.array([0.71, 0.68, 0.63], dtype=np.float32)[None, None, :] + (n_fine[..., None] - 0.5) * 0.065
    masonry = mortar_col * (1.0 - brick_face[..., None]) + brick_col * brick_face[..., None]

    # Harmonious warm off-white plaster base matching WallPeeling (~0.80, 0.77, 0.72)
    plaster_base = np.array([0.805, 0.780, 0.730], dtype=np.float32)[None, None, :] + p_alb[..., None]
    # Subtle cement under-coat (matches WallPeeling's clean grey substrate inside peeled flakes!)
    undercoat_col = np.array([0.725, 0.705, 0.665], dtype=np.float32)[None, None, :] + p_alb[..., None] * 0.7

    # Sparse, crisp angular flaky plaster openings (~9-12% total area, well clear of X=0/1 seam!)
    # Defined as organic angular polygonal masks via rotated distance + sharp jagged warp.
    patch_specs = [
        (0.28, 0.30, 0.088, 0.052, 0.20),
        (0.64, 0.68, 0.095, 0.056, -0.25),
        (0.45, 0.78, 0.056, 0.036, 0.15),
        (0.77, 0.24, 0.062, 0.039, -0.18),
    ]
    warp_x = (n_chip - 0.5) * 0.048 + (n_fine - 0.5) * 0.015
    warp_y = (np.roll(n_chip, 193, axis=0) - 0.5) * 0.040 + (np.roll(n_fine, 97, axis=1) - 0.5) * 0.014

    outer_open = np.zeros((SIZE, SIZE), dtype=np.float32)
    inner_brick = np.zeros((SIZE, SIZE), dtype=np.float32)
    for py, px, rx, ry, ang in patch_specs:
        # Exact toroidal delta
        dx = xx - px + warp_x
        dx = dx - np.round(dx)
        dy = yy - py + warp_y
        dy = dy - np.round(dy)
        ca, sa = np.cos(ang), np.sin(ang)
        lx = (dx * ca + dy * sa) / rx
        ly = (-dx * sa + dy * ca) / ry
        # Angular superellipse / faceted fracture contour (never round blobs!)
        dist = np.power(np.abs(lx) ** 2.6 + np.abs(ly) ** 2.6, 1.0 / 2.6)
        dist += (np.abs(np.sin(np.arctan2(ly, lx) * 3.0 + ang * 4.0)) - 0.5) * 0.20
        outer_open = np.maximum(outer_open, 1.0 - _smoothstep(0.95, 1.04, dist))
        inner_brick = np.maximum(inner_brick, 1.0 - _smoothstep(0.68, 0.78, dist + (n_fine - 0.5) * 0.14))

    # Tiny delicate satellite paint chips near main patches (like WallPeeling!)
    sat_field = (n_chip * 0.65 + n_fine * 0.35)
    near_patch = np.clip(_periodic_blur(outer_open, 28.0) * 3.2, 0.0, 1.0)
    sat_chip = _smoothstep(0.66, 0.71, sat_field) * near_patch * (1.0 - outer_open)
    outer_open = np.clip(np.maximum(outer_open, sat_chip * 0.95), 0.0, 1.0)

    # Fine organic hairline cracks strictly branching near fractured plaster rims (zero straight floating lines!)
    crack_halo = np.clip(_periodic_blur(outer_open, 14.0) * 2.1, 0.0, 1.0) * (1.0 - outer_open)
    v_pts = rng.random((64, 2)).astype(np.float32)
    f1, f2 = _periodic_voronoi_f1_f2(SIZE, v_pts, stretch_x=1.0, stretch_y=1.71)
    edge_dist = (f2 - f1) + (n_chip - 0.5) * 0.022 + (n_fine - 0.5) * 0.008
    crack_mask = (1.0 - _smoothstep(0.0008, 0.0028, edge_dist)) * _smoothstep(0.32, 0.74, crack_halo)

    # Composite cleanly: Plaster -> Undercoat bevel -> Recessed dusty brick
    albedo = plaster_base * (1.0 - outer_open[..., None]) + undercoat_col * outer_open[..., None]
    albedo = albedo * (1.0 - inner_brick[..., None]) + masonry * inner_brick[..., None]

    # Subtle directional flake rim highlight (top-left) and crisp micro-shadow lip (bottom-right)
    plaster_mask = 1.0 - outer_open
    lip_shadow = np.clip(np.roll(np.roll(plaster_mask, 2, axis=0), 2, axis=1) - plaster_mask, 0.0, 1.0)
    lip_hi = np.clip(np.roll(np.roll(plaster_mask, -1, axis=0), -1, axis=1) - plaster_mask, 0.0, 1.0)
    inner_lip = np.clip(np.roll(np.roll(1.0 - inner_brick, 2, axis=0), 2, axis=1) - (1.0 - inner_brick), 0.0, 1.0)

    albedo *= (1.0 - lip_shadow[..., None] * 0.16 - inner_lip[..., None] * 0.14 - crack_mask[..., None] * 0.18)
    albedo = np.clip(albedo + lip_hi[..., None] * 0.045, 0.0, 1.0)

    # Height map: crisp matte plaster plane > thin undercoat > slightly recessed brick courses
    h_masonry = 0.30 + brick_face * 0.18 + (n_fine - 0.5) * 0.045
    h_under = 0.58 + p_h * 0.45
    h_plaster = 0.78 + p_h - crack_mask * 0.09
    height = h_plaster * plaster_mask + h_under * (outer_open * (1.0 - inner_brick)) + h_masonry * inner_brick

    ao_extra = 1.0 - lip_shadow * 0.12 - inner_lip * 0.10 - crack_mask * 0.08
    smoothness = 0.13 * plaster_mask + 0.10 * outer_open * (1.0 - inner_brick) + 0.08 * inner_brick + (n_fine - 0.5) * 0.025
    metallic = np.zeros((SIZE, SIZE), dtype=np.float32)
    _save_set("T_V4_Interior_WallBrickCrack", albedo, height, metallic, smoothness, ao_extra, normal_strength=3.6, ao_depth=0.95)


# ---------------------------------------------------------------------------
# 2. Clean Aged Plaster w/ Restrained Lower Water Tide-Mark & Subtle Bloom
#    (Seamless in X! Spotless bright ceiling edge!)
# ---------------------------------------------------------------------------

def gen_damp_mold():
    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / SIZE
    p_alb, p_h = _plaster_surface(SIZE, 20312)
    n_macro = _fft_fbm(SIZE, [(52.0, 0.6), (20.0, 0.4)], 20313)
    n_mid = _fft_fbm(SIZE, [(11.0, 0.55), (4.0, 0.45)], 20314)
    n_fine = _fft_fbm(SIZE, [(2.2, 0.55), (0.85, 0.45)], 20315)

    # Gentle vertical seepage streaks (periodic across X)
    n_streak_src = _fft_fbm(SIZE, [(10.0, 0.6), (3.5, 0.4)], 20316)
    streak_v = _periodic_blur(n_streak_src, 1.5)
    # Stretch softly vertically by averaging shifted copies (remains X-periodic!)
    streak = np.mean([np.roll(streak_v, s, axis=0) for s in (-64, -32, 0, 32, 64)], axis=0)

    # Clean warm-grey ivory plaster matching WallPeeling brightness & crisp grain
    base = np.array([0.785, 0.772, 0.734], dtype=np.float32)[None, None, :] + p_alb[..., None]

    # Subtle rising-damp band strictly in lower ~24% of wall (yy near 1.0 = floor)
    tide_edge = 0.77 + (n_macro - 0.5) * 0.14 + (streak - 0.5) * 0.08
    damp = _smoothstep(tide_edge - 0.04, tide_edge + 0.06, yy)
    # Very faint whitish mineral efflorescence salt line right along the drying front
    salt_rim = np.exp(-((yy - (tide_edge - 0.015)) / 0.022) ** 2) * _smoothstep(0.35, 0.78, n_mid) * 0.55

    stain_col = np.array([0.655, 0.635, 0.585], dtype=np.float32)[None, None, :] + p_alb[..., None] * 0.85
    salt_col = np.array([0.84, 0.83, 0.79], dtype=np.float32)[None, None, :]

    albedo = base * (1.0 - damp[..., None] * 0.78) + stain_col * (damp[..., None] * 0.78)
    albedo = albedo * (1.0 - salt_rim[..., None] * 0.45) + salt_col * (salt_rim[..., None] * 0.45)

    # Very subtle muted olive-grey aging flecks strictly near bottom skirting (NO black mold blotches!)
    bottom_gate = _smoothstep(0.84, 0.99, yy)
    speck = _smoothstep(0.56, 0.84, n_mid * 0.6 + n_fine * 0.4) * bottom_gate * 0.48
    speck_col = np.array([0.50, 0.52, 0.46], dtype=np.float32)[None, None, :]
    albedo = albedo * (1.0 - speck[..., None]) + speck_col * speck[..., None]

    # Tiny delicate faint upper corner patina (keeps ceiling edge clean & bright!)
    subtle_patina = _smoothstep(0.72, 0.96, n_macro * 0.7 + n_mid * 0.3) * (1.0 - _smoothstep(0.0, 0.35, yy)) * 0.14
    albedo *= (1.0 - subtle_patina[..., None])

    # Tiny dry-paint micro-peel bumps near the damp tide line
    peel_bump = _smoothstep(0.68, 0.82, n_mid * 0.6 + n_fine * 0.4) * damp * 0.08
    height = 0.68 + p_h + peel_bump
    smoothness = 0.13 + damp * 0.05 + (n_fine - 0.5) * 0.025
    metallic = np.zeros((SIZE, SIZE), dtype=np.float32)
    ao_extra = 1.0 - damp * 0.06 - speck * 0.05
    _save_set("T_V4_Interior_WallDampMold", albedo, height, metallic, smoothness, ao_extra, normal_strength=2.8, ao_depth=0.75)


# ---------------------------------------------------------------------------
# 3. Clean Muted 1970s/80s German Woven Striped Wallpaper w/ Tiny Corner Peels
#    (100% seamless in X & Y! Zero cartoon sausage tears!)
# ---------------------------------------------------------------------------

def gen_wallpaper():
    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / SIZE
    rng = np.random.default_rng(20321)

    p_alb, p_h = _plaster_surface(SIZE, 20322)
    n_macro = _fft_fbm(SIZE, [(48.0, 0.6), (18.0, 0.4)], 20323)
    n_fine = _fft_fbm(SIZE, [(2.5, 0.55), (0.9, 0.45)], 20324)

    # 4 seamless 0.50m wallpaper strips across 2.00m wall; 5 subtle woven stripes per strip
    stripe_phase = (xx * 20.0) % 1.0
    stripe_sage = _smoothstep(0.14, 0.18, stripe_phase) * (1.0 - _smoothstep(0.46, 0.50, stripe_phase))
    stripe_pin = _smoothstep(0.71, 0.735, stripe_phase) * (1.0 - _smoothstep(0.775, 0.80, stripe_phase))

    col_cream = np.array([0.805, 0.785, 0.728], dtype=np.float32)[None, None, :]
    col_sage = np.array([0.720, 0.738, 0.688], dtype=np.float32)[None, None, :]
    col_ochre = np.array([0.755, 0.712, 0.630], dtype=np.float32)[None, None, :]

    paper = col_cream * (1.0 - stripe_sage[..., None]) + col_sage * stripe_sage[..., None]
    paper = paper * (1.0 - stripe_pin[..., None] * 0.60) + col_ochre * (stripe_pin[..., None] * 0.60)

    # Crisp fine woven linen fiber grain + soft natural sun-fade mottling
    weave_h = np.sin(yy * 2.0 * np.pi * 256.0) * 0.009
    weave_v = np.sin(xx * 2.0 * np.pi * 192.0) * 0.008
    fiber = rng.standard_normal((SIZE, SIZE)).astype(np.float32)
    fiber_s = _periodic_blur(fiber, 0.65) * 0.009
    paper = paper + (n_macro[..., None] - 0.5) * 0.048 + (n_fine[..., None] - 0.5) * 0.022 + (weave_h + weave_v + fiber_s)[..., None]

    # Subtle 0.50m wallpaper butt-joint seams centered at x=0.125, 0.375, 0.625, 0.875 so X=0/1 wrap is spotless!
    roll_x = (xx + 0.125) % 1.0
    strip_dist = np.minimum((roll_x * 4.0) % 1.0, 1.0 - ((roll_x * 4.0) % 1.0))
    seam_line = 1.0 - _smoothstep(0.0008, 0.0045, strip_dist)
    # Very slight per-strip age tint difference (makes seams look authentic like real hung rolls!)
    strip_idx = np.floor(roll_x * 4.0).astype(np.int32) % 4
    strip_tint = np.array([-0.009, 0.006, -0.004, 0.007], dtype=np.float32)[strip_idx]
    paper += strip_tint[..., None]

    # Very sparse, small angular torn plaster chips (< 3.5% total area!) instead of oval blobs or sausage seams
    raw_plaster = np.array([0.74, 0.72, 0.67], dtype=np.float32)[None, None, :] + p_alb[..., None] * 0.75
    tear_specs = [
        (0.21, 0.376, 0.025, 0.044, 0.32),
        (0.73, 0.626, 0.027, 0.036, -0.26),
        (0.49, 0.126, 0.020, 0.030, 0.18),
    ]
    n_tear = _fft_fbm(SIZE, [(7.5, 0.55), (2.4, 0.30), (0.9, 0.15)], 20325)
    torn_mask = np.zeros((SIZE, SIZE), dtype=np.float32)
    for py, px, rx, ry, ang in tear_specs:
        dx = xx - px + (n_tear - 0.5) * 0.026
        dx = dx - np.round(dx)
        dy = yy - py + (np.roll(n_tear, 141, axis=1) - 0.5) * 0.032
        dy = dy - np.round(dy)
        ca, sa = np.cos(ang), np.sin(ang)
        lx = (dx * ca + dy * sa) / rx
        ly = (-dx * sa + dy * ca) / ry
        dist = np.power(np.abs(lx) ** 2.6 + np.abs(ly) ** 2.6, 1.0 / 2.6)
        dist += (np.abs(np.sin(np.arctan2(ly, lx) * 3.0 + ang * 5.0)) - 0.5) * 0.28
        torn_mask = np.maximum(torn_mask, 1.0 - _smoothstep(0.92, 1.03, dist))

    paper_intact = 1.0 - torn_mask
    lip_shadow = np.clip(np.roll(np.roll(paper_intact, 1, axis=0), 1, axis=1) - paper_intact, 0.0, 1.0)
    lip_hi = np.clip(np.roll(np.roll(paper_intact, -1, axis=0), -1, axis=1) - paper_intact, 0.0, 1.0)

    albedo = raw_plaster * torn_mask[..., None] + paper * paper_intact[..., None]
    albedo *= (1.0 - seam_line[..., None] * 0.055 - lip_shadow[..., None] * 0.12)
    albedo = np.clip(albedo + lip_hi[..., None] * 0.035, 0.0, 1.0)

    height = (0.64 + weave_h * 1.4 + weave_v * 1.4 + (n_fine - 0.5) * 0.022 - seam_line * 0.035) * paper_intact + (0.50 + p_h * 0.55) * torn_mask
    smoothness = 0.15 * paper_intact + 0.10 * torn_mask + (n_fine - 0.5) * 0.02
    metallic = np.zeros((SIZE, SIZE), dtype=np.float32)
    ao_extra = 1.0 - seam_line * 0.05 - lip_shadow * 0.09
    _save_set("T_V4_Interior_WallWallpaper", albedo, height, metallic, smoothness, ao_extra, normal_strength=2.6, ao_depth=0.75)


# ---------------------------------------------------------------------------
# 4. Clean Precast Industrial / Utility Painted Concrete Wall w/ Crisp Dado
#    (Seamless in X! Calm blue-slate dado, narrow bevel joints, subtle cone plugs)
# ---------------------------------------------------------------------------

def gen_industrial():
    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / SIZE
    p_alb, p_h = _plaster_surface(SIZE, 20332)
    n_macro = _fft_fbm(SIZE, [(44.0, 0.6), (16.0, 0.4)], 20333)
    n_mid = _fft_fbm(SIZE, [(9.0, 0.55), (3.2, 0.45)], 20334)
    n_fine = _fft_fbm(SIZE, [(2.0, 0.55), (0.8, 0.45)], 20335)

    # 2 clean 1.00m precast concrete panels across 2.00m wall (joints at x=0.25 and x=0.75 -> seamless X=0/1!)
    panel_x = (xx + 0.25) % 1.0
    panel_dist = np.minimum((panel_x * 2.0) % 1.0, 1.0 - ((panel_x * 2.0) % 1.0))
    joint = 1.0 - _smoothstep(0.0014, 0.0044, panel_dist)
    joint_chamfer_l = _smoothstep(0.0030, 0.0058, panel_dist) * (1.0 - _smoothstep(0.0058, 0.010, panel_dist))

    # Subtle per-panel tone shift
    panel_idx = np.floor(panel_x * 2.0).astype(np.int32) % 2
    panel_tint = np.array([-0.006, 0.006], dtype=np.float32)[panel_idx]

    # Classic clean German utility interior: warm stone-grey upper, calm blue-slate dado (lower 1.37m)
    dado_y = 0.600
    is_dado = _smoothstep(dado_y - 0.003, dado_y + 0.003, yy)
    stripe = _smoothstep(dado_y - 0.014, dado_y - 0.011, yy) * (1.0 - _smoothstep(dado_y - 0.004, dado_y - 0.001, yy))

    col_upper = np.array([0.755, 0.752, 0.720], dtype=np.float32)[None, None, :] + p_alb[..., None] * 0.85
    col_dado = np.array([0.525, 0.585, 0.595], dtype=np.float32)[None, None, :] + p_alb[..., None] * 0.55
    col_stripe = np.array([0.695, 0.615, 0.415], dtype=np.float32)[None, None, :]
    col_concrete = np.array([0.655, 0.648, 0.620], dtype=np.float32)[None, None, :] + (n_fine[..., None] - 0.5) * 0.045

    painted = col_upper * (1.0 - is_dado[..., None]) + col_dado * is_dado[..., None]
    painted = painted * (1.0 - stripe[..., None] * 0.85) + col_stripe * (stripe[..., None] * 0.85)
    painted += panel_tint[..., None] + (n_macro[..., None] - 0.5) * 0.032

    # Subtle realistic paint scuff/chips strictly in waist-to-floor impact zone (< 4% area!)
    scuff_gate = _smoothstep(0.54, 0.94, yy) * (1.0 - _smoothstep(0.95, 1.0, yy))
    chip_mask = _smoothstep(0.73, 0.79, n_mid * 0.65 + n_fine * 0.35) * scuff_gate
    albedo = painted * (1.0 - chip_mask[..., None] * 0.78) + col_concrete * (chip_mask[..., None] * 0.78)

    # Small recessed mortar-plugged formwork tie-rod cones (realistic architectural detail, NOT giant black dots!)
    plugs = np.zeros((SIZE, SIZE), dtype=np.float32)
    plug_rim = np.zeros((SIZE, SIZE), dtype=np.float32)
    for hx in (0.125, 0.375, 0.625, 0.875):
        for hy in (0.18, 0.45, 0.76):
            dx = (xx - hx)
            dx = dx - np.round(dx)
            # Aspect correction for 2.00m x 3.42m wall so cone plugs are perfectly circular!
            d = np.hypot(dx * 2.0, (yy - hy) * 3.42)
            plugs = np.maximum(plugs, 1.0 - _smoothstep(0.011, 0.016, d))
            plug_rim = np.maximum(plug_rim, _smoothstep(0.014, 0.018, d) * (1.0 - _smoothstep(0.019, 0.026, d)))

    plug_col = np.array([0.56, 0.56, 0.54], dtype=np.float32)[None, None, :]
    albedo = albedo * (1.0 - plugs[..., None] * 0.58) + plug_col * (plugs[..., None] * 0.58)
    albedo *= (1.0 - joint[..., None] * 0.17 - plug_rim[..., None] * 0.06)
    albedo = np.clip(albedo + joint_chamfer_l[..., None] * 0.028, 0.0, 1.0)

    # Subtle lower floor scuff gradient (clean, NO black band!)
    floor_scuff = _smoothstep(0.88, 1.0, yy) * 0.08
    albedo *= (1.0 - floor_scuff[..., None])

    height = 0.68 + p_h * 0.65 - joint * 0.20 + joint_chamfer_l * 0.025 - plugs * 0.14 - chip_mask * 0.05
    smoothness = (0.28 * is_dado + 0.15 * (1.0 - is_dado)) * (1.0 - chip_mask) + 0.09 * chip_mask + (n_fine - 0.5) * 0.02
    metallic = np.zeros((SIZE, SIZE), dtype=np.float32)
    ao_extra = 1.0 - joint * 0.18 - plugs * 0.12
    _save_set("T_V4_Interior_WallIndustrial", albedo, height, metallic, smoothness, ao_extra, normal_strength=3.2, ao_depth=0.85)


# ---------------------------------------------------------------------------
# 5. Clean Classic German 15x15cm Glazed Ceramic Half-Height Wall Tiles
#    (Seamless in X! Exact square tiles @ 2.00m x 3.42m! Crisp upper plaster!)
# ---------------------------------------------------------------------------

def gen_tile_half():
    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / SIZE
    rng = np.random.default_rng(20341)

    p_alb, p_h = _plaster_surface(SIZE, 20342)
    n_macro = _fft_fbm(SIZE, [(40.0, 0.6), (14.0, 0.4)], 20343)
    n_fine = _fft_fbm(SIZE, [(2.0, 0.55), (0.8, 0.45)], 20344)

    # Exact square ~15.4 x 15.5cm German ceramic wall tiles on 2.00m x 3.42m wall:
    # 13 cols (2.00/13 = 15.38cm) x 22 rows (3.42/22 = 15.55cm); bottom 10 rows tiled (1.55m Brüstungshöhe!)
    tx_n, ty_n = 13, 22
    border_y = 12.0 / ty_n  # 0.54545 -> aligned cleanly to horizontal grout line!
    in_tile_zone = (yy >= border_y).astype(np.float32)
    trim_h = 0.015  # ~5.1cm glazed bullnose cap strip
    in_trim_cap = ((yy >= border_y - trim_h) & (yy < border_y + 0.002)).astype(np.float32)

    # Upper crisp matte ivory plaster matching WallPeeling grain!
    plaster = np.array([0.805, 0.794, 0.754], dtype=np.float32)[None, None, :] + p_alb[..., None]

    tx = xx * tx_n
    ty = yy * ty_n
    ti = np.floor(tx).astype(np.int32)
    tj = np.floor(ty).astype(np.int32)
    fu = tx - ti
    fv = ty - tj

    # Crisp thin realistic cement grout (~3px width!) + gentle pillowed ceramic bevel
    edge_u = np.minimum(fu, 1.0 - fu)
    edge_v = np.minimum(fv, 1.0 - fv)
    grout_u = _smoothstep(0.018, 0.036, edge_u)
    grout_v = _smoothstep(0.018, 0.036, edge_v)
    tile_face = grout_u * grout_v
    pillow = _smoothstep(0.025, 0.14, edge_u) * _smoothstep(0.025, 0.14, edge_v)

    # Subtle authentic kiln glaze variation across tiles
    t_val = rng.uniform(-0.022, 0.022, (ty_n, tx_n)).astype(np.float32)[tj % ty_n, ti % tx_n]
    t_cool = rng.uniform(-0.010, 0.010, (ty_n, tx_n)).astype(np.float32)[tj % ty_n, ti % tx_n]

    tile_col = np.zeros((SIZE, SIZE, 3), dtype=np.float32)
    tile_col[..., 0] = 0.795 + t_val - t_cool * 0.5 + (n_macro - 0.5) * 0.025
    tile_col[..., 1] = 0.822 + t_val + t_cool * 0.5 + (n_macro - 0.5) * 0.025
    tile_col[..., 2] = 0.802 + t_val + t_cool * 0.6 + (n_macro - 0.5) * 0.025

    # Clean diagonal hairline glaze crack inside just 2 discrete tiles (zero speckle noise!)
    n_kink = _fft_fbm(SIZE, [(12.0, 0.7), (4.0, 0.3)], 20345)
    crack_a = ((tj % ty_n == 16) & (ti % tx_n == 3)).astype(np.float32) * (
        1.0 - _smoothstep(0.008, 0.022, np.abs((fu - 0.15) - (fv - 0.05) * 0.85 + (n_kink - 0.5) * 0.22))
    )
    crack_b = ((tj % ty_n == 19) & (ti % tx_n == 9)).astype(np.float32) * (
        1.0 - _smoothstep(0.008, 0.022, np.abs((1.0 - fu - 0.2) - (fv - 0.1) * 0.75 + (np.roll(n_kink, 73, axis=0) - 0.5) * 0.22))
    )
    tile_crack = np.maximum(crack_a, crack_b) * tile_face

    grout_col = np.array([0.60, 0.59, 0.56], dtype=np.float32)[None, None, :] + (n_fine[..., None] - 0.5) * 0.045
    tiled = grout_col * (1.0 - tile_face[..., None]) + tile_col * tile_face[..., None]
    tiled *= (1.0 - tile_crack[..., None] * 0.22)

    # Ultra-soft floor contact patina (clean, NO dark smeared stripe at bottom!)
    floor_patina = _smoothstep(0.90, 1.0, yy) * 0.08
    tiled *= (1.0 - floor_patina[..., None])

    # Glazed sage-slate dado bullnose cap with subtle top highlight and crisp lower edge shadow
    trim_t = np.clip((yy - (border_y - trim_h)) / (trim_h + 0.002), 0.0, 1.0)
    trim_profile = np.sin(trim_t * np.pi)
    trim_col = np.array([0.48, 0.54, 0.52], dtype=np.float32)[None, None, :] + (trim_profile[..., None] - 0.5) * 0.08
    trim_shadow = _smoothstep(border_y + 0.001, border_y + 0.003, yy) * (1.0 - _smoothstep(border_y + 0.004, border_y + 0.012, yy))

    albedo = plaster * (1.0 - in_tile_zone[..., None]) + tiled * in_tile_zone[..., None]
    albedo = albedo * (1.0 - in_trim_cap[..., None]) + trim_col * in_trim_cap[..., None]
    albedo *= (1.0 - trim_shadow[..., None] * 0.14)

    h_plaster = 0.58 + p_h * 0.85
    h_tile = 0.48 + (tile_face * 0.14 + pillow * 0.08) - tile_crack * 0.04 + (n_fine - 0.5) * 0.006
    height = h_plaster * (1.0 - in_tile_zone) + h_tile * in_tile_zone + in_trim_cap * (0.14 + trim_profile * 0.10)

    smoothness = (
        0.13 * (1.0 - in_tile_zone)
        + (0.70 * tile_face + 0.10 * (1.0 - tile_face)) * in_tile_zone
    )
    smoothness = smoothness * (1.0 - in_trim_cap) + 0.74 * in_trim_cap
    metallic = np.zeros((SIZE, SIZE), dtype=np.float32)
    ao_extra = 1.0 - (1.0 - tile_face) * in_tile_zone * 0.10 - trim_shadow * 0.12
    _save_set("T_V4_Interior_WallTileHalf", albedo, height, metallic, smoothness, ao_extra, normal_strength=3.6, ao_depth=0.80)


def main():
    gen_brick_crack()
    gen_damp_mold()
    gen_wallpaper()
    gen_industrial()
    gen_tile_half()
    print(f"Done — 5 polished interior wall PBR sets written to {OUT_DIR}")


if __name__ == "__main__":
    main()
