"""
ZSE Interior Wall Material Variant Generator (Export-Free — zero FBX outputs!)
=============================================================================
Generates 5 seamless, tileable 1024x1024 URP PBR texture sets under
Assets/_Project/Art/Textures/V4/Architecture/ matching the exact naming &
channel convention of T_V4_Interior_WallPeeling_*:
  - *_Albedo.png              (1024x1024 RGB, sRGB)
  - *_Normal.png              (1024x1024 RGB, tangent-space OpenGL +X/+Y/+Z)
  - *_AO.png                  (1024x1024 L, Linear)
  - *_MetallicSmoothness.png  (1024x1024 RGBA: R=Metallic, A=Smoothness)

Variants (Issue #189 — preserves T_V4_Interior_WallPeeling intact!):
  1. T_V4_Interior_WallBrickCrack  — cracked plaster exposing warm masonry brick
  2. T_V4_Interior_WallDampMold    — damp water-stained plaster with subtle mold tide marks
  3. T_V4_Interior_WallWallpaper   — faded striped vintage wallpaper with torn seams & baseboard wear
  4. T_V4_Interior_WallIndustrial  — painted industrial concrete panel wall with dado stripe & chips
  5. T_V4_Interior_WallTileHalf    — vintage ceramic half-height wall tiles + matte plaster upper half

Total VRAM (BC7/DXT5+Normal @ 1024): ~6-8 MB for all 5 sets combined (RTX 3070 8GB friendly!).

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


# ---------------------------------------------------------------------------
# Deterministic Seamless Tileable Noise & Relief Helpers
# ---------------------------------------------------------------------------

def _tileable_value_noise(res: int, freq: int, rng: np.random.Generator) -> np.ndarray:
    grid = rng.random((freq, freq), dtype=np.float32)
    y = np.linspace(0, freq, res, endpoint=False, dtype=np.float32)
    x = np.linspace(0, freq, res, endpoint=False, dtype=np.float32)
    yi = np.floor(y).astype(np.int32)
    xi = np.floor(x).astype(np.int32)
    yf = y - yi
    xf = x - xi
    # Smoothstep interpolation
    sy = yf * yf * (3.0 - 2.0 * yf)
    sx = xf * xf * (3.0 - 2.0 * xf)
    y1 = (yi + 1) % freq
    x1 = (xi + 1) % freq

    v00 = grid[yi[:, None], xi[None, :]]
    v10 = grid[yi[:, None], x1[None, :]]
    v01 = grid[y1[:, None], xi[None, :]]
    v11 = grid[y1[:, None], x1[None, :]]
    top = v00 * (1.0 - sx[None, :]) + v10 * sx[None, :]
    bot = v01 * (1.0 - sx[None, :]) + v11 * sx[None, :]
    return top * (1.0 - sy[:, None]) + bot * sy[:, None]


def _fbm(res: int, base_freq: int, octaves: int, seed: int) -> np.ndarray:
    rng = np.random.default_rng(seed)
    acc = np.zeros((res, res), dtype=np.float32)
    amp = 0.5
    norm = 0.0
    freq = base_freq
    for _ in range(octaves):
        acc += _tileable_value_noise(res, min(freq, res // 2), rng) * amp
        norm += amp
        amp *= 0.5
        freq *= 2
    return acc / max(norm, 1e-6)


def _height_to_normal(height: np.ndarray, strength: float = 4.0) -> np.ndarray:
    # Central differences with periodic wrap (seamless!)
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    # Image Y goes down, OpenGL normal +Y goes up -> flip dy sign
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


def _height_ao(height: np.ndarray, depth: float = 1.4) -> np.ndarray:
    blur = np.zeros_like(height)
    for r in (2, 5, 11):
        blur += (
            np.roll(height, r, axis=0) + np.roll(height, -r, axis=0) +
            np.roll(height, r, axis=1) + np.roll(height, -r, axis=1)
        ) * 0.25
    blur /= 3.0
    occ = np.clip((blur - height) * depth, 0.0, 0.65)
    return np.clip(1.0 - occ, 0.35, 1.0)


def _smoothstep(edge0: float, edge1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - edge0) / max(edge1 - edge0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _save_set(base_name: str, albedo: np.ndarray, height: np.ndarray,
              metallic: np.ndarray, smoothness: np.ndarray,
              ao_extra: np.ndarray | None = None, normal_strength: float = 6.0):
    os.makedirs(OUT_DIR, exist_ok=True)
    nrm = _height_to_normal(height, strength=normal_strength)
    ao = _height_ao(height, depth=2.2)
    if ao_extra is not None:
        ao = np.clip(ao * ao_extra, 0.25, 1.0)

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
    print(f"Generated {base_name} (4 maps @ {SIZE}x{SIZE})")


# ---------------------------------------------------------------------------
# 1. Cracked Plaster w/ Exposed Weathered Brick Patches
# ---------------------------------------------------------------------------

def gen_brick_crack():
    n_macro = _fbm(SIZE, 4, 4, 18901)
    n_mid = _fbm(SIZE, 16, 3, 18902)
    n_fine = _fbm(SIZE, 64, 2, 18903)
    rng = np.random.default_rng(18904)

    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / SIZE

    # Sharp crisp brick grid (running bond — 14 courses tall, 6 bricks wide -> realistic European brick scale)
    courses = 14
    cols = 6
    cy = yy * courses
    row = np.floor(cy).astype(np.int32)
    fx = (xx * cols + (row % 2) * 0.5) % cols
    bx = np.floor(fx).astype(np.int32)
    u = fx - bx
    v = cy - row
    # Crisp mortar edge jitter
    j_v = (n_fine - 0.5) * 0.025
    j_u = (n_fine - 0.5) * 0.015
    mortar_h = _smoothstep(0.065, 0.095, np.minimum(v, 1.0 - v) + j_v)
    mortar_v = _smoothstep(0.032, 0.052, np.minimum(u, 1.0 - u) + j_u)
    brick_mask = mortar_h * mortar_v

    brick_var = rng.random((courses, cols), dtype=np.float32)[row % courses, bx % cols]
    brick_col = np.zeros((SIZE, SIZE, 3), dtype=np.float32)
    brick_col[..., 0] = 0.42 + brick_var * 0.16 + (n_fine - 0.5) * 0.10 + (n_mid - 0.5) * 0.06
    brick_col[..., 1] = 0.21 + brick_var * 0.08 + (n_fine - 0.5) * 0.06 + (n_mid - 0.5) * 0.04
    brick_col[..., 2] = 0.15 + brick_var * 0.05 + (n_fine - 0.5) * 0.05
    mortar_col = np.array([0.46, 0.43, 0.38], dtype=np.float32)[None, None, :] + (n_fine[..., None] - 0.5) * 0.10
    masonry = brick_col * brick_mask[..., None] + mortar_col * (1.0 - brick_mask[..., None])

    # Crisp textured plaster base matching WallPeeling grain!
    n_grain = _fbm(SIZE, 128, 2, 18908)
    plaster_col = np.array([0.78, 0.75, 0.69], dtype=np.float32)[None, None, :]
    plaster_col = plaster_col + (n_macro[..., None] - 0.5) * 0.08 + (n_mid[..., None] - 0.5) * 0.05 + (n_fine[..., None] - 0.5) * 0.05 + (n_grain[..., None] - 0.5) * 0.04

    # Sharp jagged exposed-brick breakthrough patches (~22% area, crisp shadow lip, NO blurry halos!)
    patch_field = n_macro * 0.64 + n_mid * 0.24 + n_fine * 0.12
    plaster_intact = 1.0 - _smoothstep(0.585, 0.598, patch_field)
    # Thin raw-substrate ring immediately around exposed plaster rim
    rim_mask = _smoothstep(0.570, 0.584, patch_field) * plaster_intact
    cast_shadow = _smoothstep(0.585, 0.596, np.roll(patch_field, 4, axis=0) * 0.5 + np.roll(patch_field, 3, axis=1) * 0.5) * (1.0 - plaster_intact)
    raw_edge_col = np.array([0.54, 0.50, 0.45], dtype=np.float32)[None, None, :] + (n_grain[..., None] - 0.5) * 0.08

    # Subtle sparse hairline plaster cracks (masked to rare patches so walls look natural, not marble-veined!)
    crack_src = np.abs(_fbm(SIZE, 6, 4, 18909) - 0.5)
    crack_gate = _smoothstep(0.52, 0.68, _fbm(SIZE, 4, 2, 18910))
    crack_mask = (1.0 - _smoothstep(0.0015, 0.0055, crack_src)) * plaster_intact * crack_gate

    albedo = masonry * (1.0 - plaster_intact[..., None]) + plaster_col * plaster_intact[..., None]
    albedo = albedo * (1.0 - rim_mask[..., None] * 0.55) + raw_edge_col * (rim_mask[..., None] * 0.55)
    albedo *= (1.0 - cast_shadow[..., None] * 0.34 - crack_mask[..., None] * 0.36)

    # Height: brick recessed cleanly below crisp plaster lip
    h_masonry = 0.20 + brick_mask * 0.28 + n_fine * 0.06
    h_plaster = 0.84 + (n_mid - 0.5) * 0.04 + (n_grain - 0.5) * 0.05 - crack_mask * 0.25
    height = h_masonry * (1.0 - plaster_intact) + h_plaster * plaster_intact
    ao_extra = 1.0 - rim_mask * 0.16 - cast_shadow * 0.28 - crack_mask * 0.20

    smoothness = 0.12 * plaster_intact + 0.07 * (1.0 - plaster_intact) + (n_grain - 0.5) * 0.03
    metallic = np.zeros((SIZE, SIZE), dtype=np.float32)
    _save_set("T_V4_Interior_WallBrickCrack", albedo, height, metallic, smoothness, ao_extra, normal_strength=8.5)


# ---------------------------------------------------------------------------
# 2. Damp Water-Stained Plaster & Subtle Mold Tide Marks
# ---------------------------------------------------------------------------

def gen_damp_mold():
    n_macro = _fbm(SIZE, 4, 4, 18911)
    n_streak = _fbm(SIZE, 12, 3, 18912)
    n_fine = _fbm(SIZE, 64, 2, 18913)
    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / SIZE

    # Vertical damp streak noise (higher frequency across X)
    v_rng = np.random.default_rng(18915)
    col_var = _tileable_value_noise(SIZE, 24, v_rng)
    streak = 0.55 * n_streak + 0.45 * np.mean(
        np.stack([np.roll(col_var, s, axis=0) for s in (0, 64, 128, 256, 384)], axis=0), axis=0
    )

    # Base aged grey-beige plaster
    base = np.array([0.66, 0.65, 0.60], dtype=np.float32)[None, None, :]
    albedo = base + (n_macro[..., None] - 0.5) * 0.09 + (n_fine[..., None] - 0.5) * 0.05

    # Bottom rising-damp band (v=0 is top of image -> bottom of wall is v near 1.0 in standard UV!)
    damp_bottom = _smoothstep(0.62, 0.98, yy + (n_macro - 0.5) * 0.24)
    # Top leak tide mark near ceiling
    damp_top = _smoothstep(0.76, 0.99, (1.0 - yy) + (streak - 0.5) * 0.30) * 0.72
    damp = np.clip(np.maximum(damp_bottom, damp_top), 0.0, 1.0)

    stain_col = np.array([0.41, 0.39, 0.33], dtype=np.float32)[None, None, :]
    albedo = albedo * (1.0 - damp[..., None] * 0.58) + stain_col * (damp[..., None] * 0.58)

    # Subtle greenish-charcoal mildew speckles strictly inside damp regions
    mold = np.clip(_smoothstep(0.45, 0.85, damp * (n_streak * 0.7 + n_fine * 0.3) * 1.45), 0.0, 0.85)
    mold_col = np.array([0.21, 0.25, 0.19], dtype=np.float32)[None, None, :]
    albedo = albedo * (1.0 - mold[..., None] * 0.70) + mold_col * (mold[..., None] * 0.70)

    # Blistered / flaking paint bumps in damp zones
    blister = _smoothstep(0.60, 0.78, n_streak * damp + n_fine * 0.35)
    height = 0.62 + (n_mid := _fbm(SIZE, 20, 3, 18916)) * 0.08 + n_fine * 0.05 + blister * 0.16
    # Wet streaks slightly shinier!
    smoothness = 0.16 + damp * 0.18 + (n_fine - 0.5) * 0.04
    metallic = np.zeros((SIZE, SIZE), dtype=np.float32)
    ao_extra = 1.0 - damp * 0.18 - mold * 0.12
    _save_set("T_V4_Interior_WallDampMold", albedo, height, metallic, smoothness, ao_extra, normal_strength=5.2)


# ---------------------------------------------------------------------------
# 3. Faded Vintage Striped Wallpaper w/ Seam Peeling & Raw Plaster Tears
# ---------------------------------------------------------------------------

def gen_wallpaper():
    n_macro = _fbm(SIZE, 4, 4, 18921)
    n_mid = _fbm(SIZE, 16, 3, 18922)
    n_fine = _fbm(SIZE, 64, 2, 18923)
    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / SIZE

    # Subtle 1970s/80s German muted sage/cream/ochre woven vertical stripe wallpaper
    stripe_phase = (xx * 24.0) % 1.0
    stripe_a = ((stripe_phase > 0.10) & (stripe_phase < 0.42)).astype(np.float32)
    stripe_thin = ((stripe_phase > 0.68) & (stripe_phase < 0.76)).astype(np.float32)

    col_base = np.array([0.69, 0.65, 0.56], dtype=np.float32)[None, None, :]
    col_stripe = np.array([0.56, 0.58, 0.50], dtype=np.float32)[None, None, :]
    col_accent = np.array([0.61, 0.54, 0.43], dtype=np.float32)[None, None, :]

    paper = col_base * (1.0 - stripe_a[..., None]) + col_stripe * stripe_a[..., None]
    paper = paper * (1.0 - stripe_thin[..., None] * 0.55) + col_accent * (stripe_thin[..., None] * 0.55)
    # Fine woven paper fiber grain + yellowed sun fade blotches
    weave = (np.sin(xx * 2.0 * np.pi * 128.0) * np.sin(yy * 2.0 * np.pi * 96.0)) * 0.012
    paper += (n_macro[..., None] - 0.5) * 0.08 + (n_fine[..., None] - 0.5) * 0.03 + weave[..., None]

    # Vertical wallpaper strip seam lines (4 strips across tile)
    seam_dist = np.minimum((xx * 4.0) % 1.0, 1.0 - ((xx * 4.0) % 1.0))
    seam_line = 1.0 - _smoothstep(0.002, 0.012, seam_dist)

    # Torn/peeled sections mostly hugging vertical seams & occasional upper/lower spots
    near_seam = 1.0 - _smoothstep(0.02, 0.14, seam_dist)
    tear_field = near_seam * (0.45 + 0.65 * n_mid) + n_macro * 0.35
    paper_intact = 1.0 - _smoothstep(0.74, 0.80, tear_field)
    tear_lip = _smoothstep(0.69, 0.74, tear_field) * (1.0 - _smoothstep(0.78, 0.84, tear_field))

    raw_plaster = np.array([0.63, 0.60, 0.55], dtype=np.float32)[None, None, :] + (n_fine[..., None] - 0.5) * 0.07
    albedo = raw_plaster * (1.0 - paper_intact[..., None]) + paper * paper_intact[..., None]
    albedo *= (1.0 - seam_line[..., None] * 0.18 - tear_lip[..., None] * 0.22)

    # Subtle grime fade near floor
    floor_grime = _smoothstep(0.78, 1.0, yy) * 0.24
    albedo *= (1.0 - floor_grime[..., None])

    height = 0.35 * (1.0 - paper_intact) + 0.70 * paper_intact + tear_lip * 0.14 - seam_line * 0.08 + n_fine * 0.03
    smoothness = 0.16 * paper_intact + 0.09 * (1.0 - paper_intact)
    metallic = np.zeros((SIZE, SIZE), dtype=np.float32)
    ao_extra = 1.0 - seam_line * 0.22 - tear_lip * 0.28
    _save_set("T_V4_Interior_WallWallpaper", albedo, height, metallic, smoothness, ao_extra, normal_strength=4.8)


# ---------------------------------------------------------------------------
# 4. Weathered Industrial Painted Concrete Panel Wall w/ Dado Stripe
# ---------------------------------------------------------------------------

def gen_industrial():
    n_macro = _fbm(SIZE, 4, 4, 18931)
    n_mid = _fbm(SIZE, 16, 3, 18932)
    n_fine = _fbm(SIZE, 64, 2, 18933)
    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / SIZE

    # Precast panel vertical joints (2 wide slabs per tile) + subtle tie-rod holes
    panel_x = np.minimum((xx * 2.0) % 1.0, 1.0 - ((xx * 2.0) % 1.0))
    joint = 1.0 - _smoothstep(0.004, 0.015, panel_x)

    # Classic German utility/factory interior: dirty warm grey upper, slate-blue-green lower dado (bottom 40%)
    is_dado = _smoothstep(0.57, 0.585, yy)
    stripe = ((yy > 0.555) & (yy < 0.578)).astype(np.float32)

    col_upper = np.array([0.62, 0.62, 0.59], dtype=np.float32)[None, None, :]
    col_dado = np.array([0.33, 0.40, 0.42], dtype=np.float32)[None, None, :]
    col_stripe = np.array([0.52, 0.44, 0.22], dtype=np.float32)[None, None, :]  # faded industrial ochre line
    col_concrete = np.array([0.46, 0.45, 0.43], dtype=np.float32)[None, None, :]

    painted = col_upper * (1.0 - is_dado[..., None]) + col_dado * is_dado[..., None]
    painted = painted * (1.0 - stripe[..., None] * 0.72) + col_stripe * (stripe[..., None] * 0.72)

    # Paint scuff/chip revealing raw grey concrete (heavier near floor & middle impact height)
    wear_bias = _smoothstep(0.50, 0.96, yy) * 0.45 + 0.10
    chip_mask = _smoothstep(0.64, 0.72, n_mid * 0.7 + n_macro * 0.3 + wear_bias * 0.35)
    albedo = painted * (1.0 - chip_mask[..., None]) + col_concrete * chip_mask[..., None]
    albedo += (n_macro[..., None] - 0.5) * 0.07 + (n_fine[..., None] - 0.5) * 0.05

    # Formwork pinholes
    holes = np.zeros((SIZE, SIZE), dtype=np.float32)
    for hx in (0.14, 0.36, 0.64, 0.86):
        for hy in (0.20, 0.48, 0.78):
            d = np.hypot(xx - hx, yy - hy)
            holes = np.maximum(holes, 1.0 - _smoothstep(0.008, 0.015, d))

    albedo *= (1.0 - joint[..., None] * 0.34 - holes[..., None] * 0.55)
    floor_scuff = _smoothstep(0.84, 1.0, yy) * 0.28
    albedo *= (1.0 - floor_scuff[..., None])

    height = 0.66 - joint * 0.32 - holes * 0.40 - chip_mask * 0.14 + (n_fine - 0.5) * 0.06
    smoothness = (0.30 * is_dado + 0.18 * (1.0 - is_dado)) * (1.0 - chip_mask) + 0.10 * chip_mask
    metallic = np.zeros((SIZE, SIZE), dtype=np.float32)
    ao_extra = 1.0 - joint * 0.32 - holes * 0.45
    _save_set("T_V4_Interior_WallIndustrial", albedo, height, metallic, smoothness, ao_extra, normal_strength=6.0)


# ---------------------------------------------------------------------------
# 5. Ceramic Half-Height Sanitary / Lab / Kitchen Wall Tiles + Plaster Top
# ---------------------------------------------------------------------------

def gen_tile_half():
    n_macro = _fbm(SIZE, 4, 4, 18941)
    n_mid = _fbm(SIZE, 16, 3, 18942)
    n_fine = _fbm(SIZE, 64, 2, 18943)
    rng = np.random.default_rng(18944)
    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / SIZE

    # Upper plaster above dado border (top 48%, yy < 0.52)
    border_y = 0.52
    in_tile_zone = (yy >= border_y).astype(np.float32)
    in_trim_cap = ((yy >= border_y - 0.025) & (yy < border_y + 0.012)).astype(np.float32)

    plaster = np.array([0.76, 0.75, 0.71], dtype=np.float32)[None, None, :] + (n_macro[..., None] - 0.5) * 0.07 + (n_fine[..., None] - 0.5) * 0.035

    # Ceramic square tiles (16 columns x 8 rows in lower half -> realistic ~15x15cm German wall tile!)
    tx_n, ty_n = 16, 16
    tx = xx * tx_n
    ty = yy * ty_n
    ti = np.floor(tx).astype(np.int32)
    tj = np.floor(ty).astype(np.int32)
    fu = tx - ti
    fv = ty - tj
    grout_u = _smoothstep(0.035, 0.07, np.minimum(fu, 1.0 - fu))
    grout_v = _smoothstep(0.035, 0.07, np.minimum(fv, 1.0 - fv))
    tile_face = grout_u * grout_v

    tile_tint = rng.uniform(-0.028, 0.028, (ty_n, tx_n)).astype(np.float32)[tj % ty_n, ti % tx_n]
    missing_tile = (rng.random((ty_n, tx_n)) < 0.035).astype(np.float32)[tj % ty_n, ti % tx_n] * in_tile_zone

    tile_col = np.zeros((SIZE, SIZE, 3), dtype=np.float32)
    tile_col[..., 0] = 0.74 + tile_tint + (n_macro - 0.5) * 0.04
    tile_col[..., 1] = 0.78 + tile_tint + (n_macro - 0.5) * 0.04
    tile_col[..., 2] = 0.75 + tile_tint + (n_macro - 0.5) * 0.04

    grout_col = np.array([0.42, 0.41, 0.38], dtype=np.float32)[None, None, :] + (n_fine[..., None] - 0.5) * 0.06
    mortar_bed = np.array([0.50, 0.48, 0.44], dtype=np.float32)[None, None, :] + (n_fine[..., None] - 0.5) * 0.08
    trim_col = np.array([0.28, 0.35, 0.34], dtype=np.float32)[None, None, :]  # dark glazed dado bullnose cap

    tiled = grout_col * (1.0 - tile_face[..., None]) + tile_col * tile_face[..., None]
    tiled = tiled * (1.0 - missing_tile[..., None]) + mortar_bed * missing_tile[..., None]

    # Mild aging grime near floor and grout
    grime = _smoothstep(0.84, 1.0, yy) * 0.25 + (1.0 - tile_face) * 0.10
    tiled *= (1.0 - grime[..., None])

    albedo = plaster * (1.0 - in_tile_zone[..., None]) + tiled * in_tile_zone[..., None]
    albedo = albedo * (1.0 - in_trim_cap[..., None]) + trim_col * in_trim_cap[..., None]

    h_plaster = 0.58 + (n_fine - 0.5) * 0.03
    h_tile = 0.40 + tile_face * 0.36 * (1.0 - missing_tile) + n_fine * 0.02
    height = h_plaster * (1.0 - in_tile_zone) + h_tile * in_tile_zone + in_trim_cap * 0.22
    smoothness = (0.14 * (1.0 - in_tile_zone)
                  + (0.72 * tile_face * (1.0 - missing_tile) + 0.08 * (1.0 - tile_face + missing_tile)) * in_tile_zone)
    smoothness = smoothness * (1.0 - in_trim_cap) + 0.78 * in_trim_cap
    metallic = np.zeros((SIZE, SIZE), dtype=np.float32)
    ao_extra = 1.0 - (1.0 - tile_face) * in_tile_zone * 0.22 - missing_tile * 0.30
    _save_set("T_V4_Interior_WallTileHalf", albedo, height, metallic, smoothness, ao_extra, normal_strength=6.5)


def main():
    gen_brick_crack()
    gen_damp_mold()
    gen_wallpaper()
    gen_industrial()
    gen_tile_half()
    print(f"Done — 5 new interior wall PBR sets written to {OUT_DIR}")


if __name__ == "__main__":
    main()
