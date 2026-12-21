"""
ZSE Combat VFX & Impact Feel — Procedural Atlas Generator
Generates 8 clean, tactical-gritty (Tarkov / L4D2-Lite), border-safe (0-alpha tile borders)
atlases under Assets/_Project/Art/Textures/VFX/ strictly derived from ZseArtPalette:

Particle Atlases (512x512 RGBA, 2x2 tiles of 256x256):
  1. T_VFX_MuzzleFlash_Atlas.png
     (0,0) Front-Star-Flash   (1,0) Side-Flame-Cone
     (0,1) MuzzleBrake-V-Jet  (1,1) Suppressor-Micro-Spark
  2. T_VFX_SmokeDust_Atlas.png (neutral white/light-grey for ParticleSystem startColor tinting)
     (0,0) Gunpowder Smoke    (1,0) Barrel Heat After-Smoke Wisp
     (0,1) Concrete/Plaster   (1,1) Dirt/Earth Clod Puff
  3. T_VFX_BloodSpray_Atlas.png (neutral-bright luminance for BloodStainDark/MedicalInfectionRed tinting)
     (0,0) Directional Droplets (1,0) Gritty Blood Mist Burst
     (0,1) Fine Blade Slash     (1,1) Headshot Arterial Spray
  4. T_VFX_SparksDebris_Atlas.png
     (0,0) Hot Metal Spark Streak (1,0) Wood Splinter Chip
     (0,1) Concrete/Plaster Chip  (1,1) Ember / Hot Particle Dot

Decal Atlases (1024x1024, 2x2 tiles of 512x512, per-tile RGB dilation + tangent-space OpenGL normal):
  5. T_VFX_Decal_Blood_Atlas_Albedo.png & _Normal.png
     4 realistic dark coagulated-to-fresh blood splatter variants (#5E1C18..#8A241B)
  6. T_VFX_Decal_BulletHole_Atlas_Albedo.png & _Normal.png
     (0,0) Concrete/Asphalt Crater  (1,0) Metal Dent & Scorch
     (0,1) Wood Splinter Hole       (1,1) Dirt/Plaster Gouge

Tile coordinates match Unity top-left->bottom-right TextureSheetAnimation (Row 0 = top / UV v 0.5..1.0).
"""

import argparse
import math
import os
import random
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bake_pbr_maps as baker


# ---------------------------------------------------------------------------
# ZseArtPalette constants (RGB 0..255 sRGB)
# ---------------------------------------------------------------------------
def _hex(s: str) -> np.ndarray:
    s = s.lstrip("#")
    return np.array([int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16)], dtype=np.float32)


BLOOD_STAIN_DARK = _hex("#5E1C18")
BLOOD_DEEP_CLOT = _hex("#3B100E")
BLOOD_FRESH_DARK = _hex("#8A241B")
MEDICAL_INFECTION_RED = _hex("#C7382B")
QUARANTINE_AMBER = _hex("#D9A426")
AUTUMN_SUN_WARM = _hex("#FFE9CA")
FLASHLIGHT_BEAM_WARM = _hex("#FFF4E0")
WEATHERED_PLASTER = _hex("#8D8E88")
ASPHALT_SLATE = _hex("#2D3238")
CLINKER_RUST = _hex("#734232")
AUTUMN_GROUND_AMBIENT = _hex("#645C52")

# Derived muted natural tones grounded in ZseArtPalette (zero neon/cartoon hues)
SCORCH_CHARCOAL = ASPHALT_SLATE * 0.52
CRATER_VOID = np.array([18.0, 19.0, 21.0], dtype=np.float32)
METAL_BURR = np.array([148.0, 153.0, 158.0], dtype=np.float32)
WOOD_INNER_SPLINTER = CLINKER_RUST * 0.65 + AUTUMN_SUN_WARM * 0.35
WOOD_DARK_FIBER = CLINKER_RUST * 0.42 + ASPHALT_SLATE * 0.25


# ---------------------------------------------------------------------------
# Noise & Utility Helpers
# ---------------------------------------------------------------------------
def fbm_noise(h: int, w: int, seed: int = 1, scales=(4, 8, 16, 32, 64)) -> np.ndarray:
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w), dtype=np.float32)
    weight_sum = 0.0
    for idx, s in enumerate(scales):
        wt = 0.56 ** idx
        gh = max(2, h // s)
        gw = max(2, w // s)
        small = rng.random((gh, gw), dtype=np.float32)
        up = (
            np.asarray(
                Image.fromarray((small * 255.0).astype(np.uint8), mode="L").resize(
                    (w, h), Image.Resampling.BICUBIC
                ),
                dtype=np.float32,
            )
            / 255.0
        )
        acc += up * wt
        weight_sum += wt
    return np.clip(acc / max(1e-5, weight_sum), 0.0, 1.0)


def smoothstep(edge0: float, edge1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - edge0) / max(1e-6, edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def mix_color(c0: np.ndarray, c1: np.ndarray, t: np.ndarray) -> np.ndarray:
    t_exp = np.clip(t, 0.0, 1.0)[..., None]
    return c0[None, None, :] * (1.0 - t_exp) + c1[None, None, :] * t_exp


def tile_border_mask(size: int, hard_pad: int = 4, fade_pad: int = 16) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    edge = np.minimum(np.minimum(xx, size - 1 - xx), np.minimum(yy, size - 1 - yy))
    mask = smoothstep(float(hard_pad), float(fade_pad), edge)
    mask[edge < hard_pad] = 0.0
    return mask


def finalize_particle_tile(
    rgba: np.ndarray,
    hard_pad: int = 4,
    fade_pad: int = 16,
    additive: bool = False,
    dilate_iters: int = 10,
) -> np.ndarray:
    out = np.clip(rgba.astype(np.float32), 0.0, 255.0)
    bmask = tile_border_mask(out.shape[0], hard_pad=hard_pad, fade_pad=fade_pad)
    out[:, :, 3] *= bmask
    if additive:
        # Ensure additive border & zero-alpha areas contribute strictly zero RGB
        out[:, :, :3] *= bmask[..., None]
        out[out[:, :, 3] < 0.5, :3] = 0.0
        out[out[:, :, 3] < 0.5, 3] = 0.0
        return np.clip(out, 0.0, 255.0).astype(np.uint8)
    # Alpha-blended: dilate RGB per tile to avoid dark mipmap fringes, preserve 0-alpha borders
    alpha_saved = out[:, :, 3].copy()
    alpha_saved[bmask <= 0.0] = 0.0
    dilated = baker.dilate_rgb_into_transparent(out.astype(np.uint8), iterations=dilate_iters)
    dilated[:, :, 3] = np.clip(alpha_saved, 0.0, 255.0).astype(np.uint8)
    return dilated


def finalize_decal_tile(
    rgba: np.ndarray,
    height_local: np.ndarray,
    hard_pad: int = 10,
    fade_pad: int = 24,
    normal_strength: float = 2.4,
    dilate_iters: int = 18,
) -> tuple[np.ndarray, np.ndarray]:
    out = np.clip(rgba.astype(np.float32), 0.0, 255.0)
    bmask = tile_border_mask(out.shape[0], hard_pad=hard_pad, fade_pad=fade_pad)
    out[:, :, 3] *= bmask
    alpha_saved = out[:, :, 3].copy()
    alpha_saved[bmask <= 0.0] = 0.0

    # Per-tile RGB dilation prevents cross-tile mip bleeding
    dilated = baker.dilate_rgb_into_transparent(out.astype(np.uint8), iterations=dilate_iters)
    dilated[:, :, 3] = np.clip(alpha_saved, 0.0, 255.0).astype(np.uint8)

    # Bake OpenGL tangent-space normal strictly weighted by border fade so edges sit flat (128,128,255)
    h_masked = height_local.astype(np.float32) * bmask
    normal = baker.bake_normal_map(h_masked, strength=normal_strength, periodic=False).astype(np.float32)
    flat_n = np.array([128.0, 128.0, 255.0], dtype=np.float32)
    blend = smoothstep(2.0, 28.0, alpha_saved)[..., None] * bmask[..., None]
    normal = normal * blend + flat_n[None, None, :] * (1.0 - blend)
    return dilated, np.clip(normal, 0.0, 255.0).astype(np.uint8)


def pack_2x2_rgba(tiles: list[np.ndarray], tile_sz: int) -> Image.Image:
    atlas = np.zeros((tile_sz * 2, tile_sz * 2, 4), dtype=np.uint8)
    coords = [(0, 0), (1, 0), (0, 1), (1, 1)]
    for tile, (cx, cy) in zip(tiles, coords):
        atlas[cy * tile_sz : (cy + 1) * tile_sz, cx * tile_sz : (cx + 1) * tile_sz] = tile
    return Image.fromarray(atlas, mode="RGBA")


def pack_2x2_rgb(tiles: list[np.ndarray], tile_sz: int) -> Image.Image:
    atlas = np.zeros((tile_sz * 2, tile_sz * 2, 3), dtype=np.uint8)
    coords = [(0, 0), (1, 0), (0, 1), (1, 1)]
    for tile, (cx, cy) in zip(tiles, coords):
        atlas[cy * tile_sz : (cy + 1) * tile_sz, cx * tile_sz : (cx + 1) * tile_sz] = tile
    return Image.fromarray(atlas, mode="RGB")


def _fire_ramp(heat: np.ndarray) -> np.ndarray:
    """Maps heat [0..1] to gritty propellant flash: smoky amber -> QuarantineAmber -> AutumnSunWarm -> FlashlightBeamWarm."""
    h = np.clip(heat, 0.0, 1.0)
    dark_ember = CLINKER_RUST * 0.55 + QUARANTINE_AMBER * 0.30
    c = mix_color(dark_ember, QUARANTINE_AMBER, smoothstep(0.08, 0.40, h))
    c = mix_color(c, AUTUMN_SUN_WARM, smoothstep(0.38, 0.72, h))
    c = mix_color(c, FLASHLIGHT_BEAM_WARM, smoothstep(0.68, 0.96, h))
    return c


# ---------------------------------------------------------------------------
# 1. T_VFX_MuzzleFlash_Atlas.png (512x512, 2x2 tiles of 256x256)
# ---------------------------------------------------------------------------
def _muzzle_front_star(size: int = 256) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    r = np.sqrt(nx * nx + ny * ny)
    ang = np.arctan2(ny, nx)

    n_turb = fbm_noise(size, size, seed=101, scales=(4, 10, 24, 48))
    n_fine = fbm_noise(size, size, seed=102, scales=(2, 5, 12))

    # 6 uneven sharp hot propellant spikes (realistic asymmetric muzzle star)
    ray_specs = [
        (0.08, 0.90, 0.17),
        (1.04, 0.78, 0.14),
        (2.02, 0.86, 0.16),
        (2.96, 0.70, 0.13),
        (-2.15, 0.83, 0.15),
        (-1.12, 0.76, 0.14),
    ]
    ray_field = np.zeros((size, size), dtype=np.float32)
    for r_ang, r_len, r_width in ray_specs:
        d_ang = np.abs(np.arctan2(np.sin(ang - r_ang), np.cos(ang - r_ang)))
        ang_w = np.exp(-(d_ang / r_width) ** 2.35)
        len_mod = r_len * (0.76 + 0.36 * n_turb)
        radial = np.clip(1.0 - r / np.maximum(0.08, len_mod), 0.0, 1.0) ** 1.30
        ray_field = np.maximum(ray_field, ang_w * radial)

    # Secondary tiny splinter tongues between major spikes
    for r_ang, r_len in [(0.55, 0.56), (1.56, 0.48), (2.52, 0.52), (-1.62, 0.50), (-0.58, 0.58)]:
        d_ang = np.abs(np.arctan2(np.sin(ang - r_ang), np.cos(ang - r_ang)))
        ang_w = np.exp(-(d_ang / 0.11) ** 2.1)
        radial = np.clip(1.0 - r / (r_len * (0.80 + 0.32 * n_fine)), 0.0, 1.0) ** 1.55
        ray_field = np.maximum(ray_field, ang_w * radial * 0.82)

    # Hot dense center core + soft halo
    core = np.exp(-(r / 0.19) ** 2.1)
    halo = np.exp(-(r / 0.42) ** 1.9) * 0.38 * (0.72 + 0.48 * n_turb)

    intensity = np.clip(ray_field * (0.75 + 0.40 * n_fine) + core * 0.92 + halo, 0.0, 1.35)
    alpha = smoothstep(0.03, 0.62, intensity) * np.clip(1.0 - (r / 0.93) ** 3.2, 0.0, 1.0)
    heat = np.clip((intensity - 0.08) * 0.92 + core * 0.45, 0.0, 1.0)

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = _fire_ramp(heat)
    rgba[:, :, 3] = alpha * 255.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=18, additive=True)


def _muzzle_side_cone(size: int = 256) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0

    n_turb = fbm_noise(size, size, seed=103, scales=(4, 10, 22))
    n_fine = fbm_noise(size, size, seed=104, scales=(2, 6, 14))

    # Left (-0.78) to right (+0.86) sharp flame spear
    u = np.clip((nx + 0.78) / 1.64, 0.0, 1.2)
    inside_x = smoothstep(-0.80, -0.70, nx) * (1.0 - smoothstep(0.32, 0.88, nx))

    # Tapered organic spear profile: tight nozzle -> quick swell near u=0.18 -> sharp jagged flame tip
    t_u = np.clip(u, 0.0, 1.0)
    cone_r = (0.04 + 0.34 * (t_u ** 0.52) * ((1.0 - t_u) ** 0.88)) * (0.72 + 0.62 * n_turb)
    warp_y = (n_turb - 0.5) * 0.16 * t_u
    dist_y = np.abs(ny - warp_y)

    # Outer turbulent plume + tight supersonic inner spear + forked flame tongues
    plume = np.clip(1.0 - dist_y / np.maximum(0.035, cone_r), 0.0, 1.0) ** 1.25
    plume *= inside_x * (0.68 + 0.56 * n_fine)

    # Add two swept side gas jets near nozzle base for unmistakable rifle flash silhouette
    def _side_tongue(ang_deg: float, length: float, width: float) -> np.ndarray:
        a = math.radians(ang_deg)
        ca, sa = math.cos(a), math.sin(a)
        along_t = (nx + 0.68) * ca + ny * sa
        across_t = -(nx + 0.68) * sa + ny * ca
        ut = np.clip(along_t / length, 0.0, 1.2)
        wt = width * np.maximum(0.02, 1.0 - ut * 0.82) * (0.75 + 0.50 * n_fine)
        return (
            np.clip(1.0 - np.abs(across_t) / wt, 0.0, 1.0) ** 1.5
            * smoothstep(-0.02, 0.06, along_t)
            * (1.0 - smoothstep(length * 0.45, length, along_t))
        )

    tongues = np.maximum(_side_tongue(28.0, 0.58, 0.095), _side_tongue(-28.0, 0.58, 0.095)) * 0.72

    spear_r = (0.045 + 0.13 * ((1.0 - t_u) ** 0.85)) * (0.85 + 0.30 * n_fine)
    spear = np.exp(-(dist_y / np.maximum(0.025, spear_r)) ** 2.2) * smoothstep(-0.80, -0.68, nx) * (1.0 - smoothstep(0.05, 0.68, nx))

    crown = np.exp(-(((nx + 0.66) / 0.16) ** 2 + (ny / 0.32) ** 2)) * (0.52 + 0.48 * n_fine) * 0.48

    # Tiny incandescent sparks ahead of flame tip
    rng = np.random.default_rng(105)
    sparks = np.zeros((size, size), dtype=np.float32)
    for _ in range(10):
        sx = rng.uniform(0.28, 0.82)
        sy = rng.uniform(-0.26, 0.26)
        sr = rng.uniform(0.020, 0.048)
        sparks = np.maximum(sparks, np.exp(-(((nx - sx) / sr) ** 2 + ((ny - sy) / (sr * 0.50)) ** 2)) * 0.85)

    intensity = np.clip(plume * 0.96 + spear * 1.15 + tongues + crown + sparks * 0.72, 0.0, 1.4)
    alpha = smoothstep(0.04, 0.58, intensity)
    heat = np.clip(spear * 0.94 + plume * 0.48 + tongues * 0.52 + sparks * 0.88, 0.0, 1.0)

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = _fire_ramp(heat)
    rgba[:, :, 3] = alpha * 255.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=18, additive=True)


def _muzzle_brake_v_jet(size: int = 256) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0

    n_turb = fbm_noise(size, size, seed=106, scales=(4, 10, 22))
    n_fine = fbm_noise(size, size, seed=107, scales=(2, 5, 12))

    # Origin slightly low-center so symmetrical V jets sweep dramatically outward and upward
    ox, oy = 0.0, 0.22
    rx = nx - ox
    ry = ny - oy

    def jet_lobe(angle_rad: float, max_len: float, max_w: float, seed_shift: float) -> tuple[np.ndarray, np.ndarray]:
        ca, sa = math.cos(angle_rad), math.sin(angle_rad)
        along = rx * ca + ry * sa
        across = -rx * sa + ry * ca
        u = np.clip(along / max_len, 0.0, 1.3)
        w = (0.06 + max_w * (np.clip(u, 0.0, 1.0) ** 0.58) * (1.0 - 0.35 * np.clip(u - 0.45, 0.0, 1.0)))
        w *= 0.82 + 0.40 * (np.roll(n_turb, int(seed_shift), axis=1))
        mask_along = smoothstep(-0.04, 0.08, along) * (1.0 - smoothstep(max_len * 0.65, max_len * 1.05, along))
        body = np.clip(1.0 - np.abs(across) / np.maximum(0.03, w), 0.0, 1.0) ** 1.35 * mask_along
        core_l = np.exp(-(np.abs(across) / np.maximum(0.025, w * 0.36)) ** 2.0) * smoothstep(-0.02, 0.08, along) * (1.0 - smoothstep(max_len * 0.25, max_len * 0.72, along))
        return body, core_l

    # Two distinct symmetrical compensator side-blast jets forming a crisp wide V (~108 deg)
    ang_r = math.radians(-36.0)   # right-up
    ang_l = math.radians(-144.0)  # left-up
    b_r, c_r = jet_lobe(ang_r, 0.88, 0.24, 0)
    b_l, c_l = jet_lobe(ang_l, 0.88, 0.24, 29)

    # Compact forward pilot jet
    b_f, c_f = jet_lobe(math.radians(-90.0), 0.36, 0.11, 11)
    # Tight baffle core knot
    knot = np.exp(-((rx / 0.14) ** 2 + (ry / 0.14) ** 2))

    body = np.maximum(np.maximum(b_r, b_l), b_f * 0.78) * (0.76 + 0.44 * n_fine)
    core = np.maximum(np.maximum(c_r, c_l), np.maximum(c_f * 0.85, knot))

    intensity = np.clip(body * 0.96 + core * 0.90, 0.0, 1.35)
    alpha = smoothstep(0.04, 0.56, intensity)
    heat = np.clip(core * 0.94 + body * 0.45, 0.0, 1.0)

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = _fire_ramp(heat)
    rgba[:, :, 3] = alpha * 255.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=18, additive=True)


def _muzzle_suppressor_micro_spark(size: int = 256) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    r = np.sqrt(nx * nx + ny * ny)
    ang = np.arctan2(ny, nx)

    n_turb = fbm_noise(size, size, seed=108, scales=(4, 12, 28))

    # Very compact, sharp micro-spark (4 thin tiny spikes + pinpoint core)
    spark_rays = np.zeros((size, size), dtype=np.float32)
    for r_ang, r_len in [(0.2, 0.24), (1.75, 0.18), (-2.6, 0.21), (-0.85, 0.16)]:
        d_ang = np.abs(np.arctan2(np.sin(ang - r_ang), np.cos(ang - r_ang)))
        spark_rays = np.maximum(
            spark_rays,
            np.exp(-(d_ang / 0.13) ** 2.0) * np.clip(1.0 - r / r_len, 0.0, 1.0) ** 1.8,
        )
    pin = np.exp(-(r / 0.075) ** 2.2)
    spark_total = np.clip(pin * 1.1 + spark_rays * 0.9, 0.0, 1.2)

    # Subdued matte dark gas ring around suppressor baffle vent
    ring = np.exp(-((r - 0.34) / 0.14) ** 2.0) * (0.45 + 0.55 * n_turb) * 0.30
    gas_color = ASPHALT_SLATE * 0.55 + AUTUMN_GROUND_AMBIENT * 0.45

    rgb = gas_color[None, None, :] * ring[..., None] + _fire_ramp(np.clip(spark_total, 0.0, 1.0)) * np.clip(spark_total, 0.0, 1.0)[..., None]
    alpha = np.clip(smoothstep(0.03, 0.42, spark_total) * 0.95 + ring * 0.85, 0.0, 1.0)

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = rgb
    rgba[:, :, 3] = alpha * 255.0
    return finalize_particle_tile(rgba, hard_pad=8, fade_pad=22, additive=True)


def build_muzzle_flash_atlas(out_dir: str) -> str:
    tiles = [
        _muzzle_front_star(256),
        _muzzle_side_cone(256),
        _muzzle_brake_v_jet(256),
        _muzzle_suppressor_micro_spark(256),
    ]
    path = os.path.join(out_dir, "T_VFX_MuzzleFlash_Atlas.png")
    pack_2x2_rgba(tiles, 256).save(path, optimize=True)
    return path


# ---------------------------------------------------------------------------
# 2. T_VFX_SmokeDust_Atlas.png (512x512, 2x2 tiles of 256x256, neutral tintable)
# ---------------------------------------------------------------------------
def _smoke_gunpowder_puff(size: int = 256) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    n1 = fbm_noise(size, size, seed=201, scales=(8, 18, 40, 80))
    n2 = fbm_noise(size, size, seed=202, scales=(3, 8, 20))

    # Asymmetric billowing cloud with domain warp (zero 4-leaf symmetry)
    wx = nx + (n1 - 0.5) * 0.42
    wy = ny + (n2 - 0.5) * 0.38
    lobes = [
        (-0.04, 0.02, 0.56),
        (-0.30, -0.06, 0.36),
        (0.24, -0.22, 0.38),
        (0.18, 0.22, 0.34),
        (-0.14, 0.28, 0.30),
        (0.05, -0.26, 0.29),
    ]
    density = np.zeros((size, size), dtype=np.float32)
    for lx, ly, lr in lobes:
        d = np.sqrt((wx - lx) ** 2 + (wy - ly) ** 2)
        density = np.maximum(density, np.clip(1.0 - d / lr, 0.0, 1.0))

    warp = density - (1.0 - n1) * 0.36 - (0.5 - n2) * 0.20
    alpha = smoothstep(0.02, 0.56, warp) ** 1.15
    # Subtle top-lit volumetric shading (kept high 198..255 for clean ParticleSystem tinting)
    shade = np.clip(0.82 + 0.16 * (-ny * 0.7 + (n1 - 0.5) * 0.65) + 0.06 * n2, 0.76, 1.0)

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = shade[..., None] * 255.0
    rgba[:, :, 3] = alpha * 230.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=18, additive=False)


def _smoke_heat_wisp(size: int = 256) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0

    n_warp = fbm_noise(size, size, seed=203, scales=(8, 22, 52))
    n_detail = fbm_noise(size, size, seed=204, scales=(3, 9, 24))

    # Vertically elongated sinuous rising barrel-heat filament (v=0 bottom -> v=1 top)
    t = np.clip((1.0 - ny) * 0.5, 0.0, 1.0)
    center_x = 0.16 * np.sin(t * 5.2 + 0.4) + (n_warp - 0.5) * (0.28 + 0.34 * t)
    width = 0.10 + 0.24 * (t ** 0.9) * (0.80 + 0.40 * n_detail)

    ribbon = np.exp(-(np.abs(nx - center_x) / width) ** 2.1)
    # Secondary wispy curl splitting upward
    center_x2 = -0.18 * np.sin(t * 4.2 - 0.3) + (n_detail - 0.5) * 0.24
    ribbon2 = np.exp(-((nx - center_x2) / (width * 0.72)) ** 2.0) * smoothstep(0.28, 0.65, t) * 0.58

    vert_env = smoothstep(-0.92, -0.58, -ny) * (1.0 - smoothstep(0.42, 0.88, -ny))
    alpha = np.clip((ribbon + ribbon2) * (0.48 + 0.66 * n_detail) * vert_env, 0.0, 1.0) ** 1.1
    shade = np.clip(0.84 + 0.14 * n_detail + 0.05 * t, 0.78, 1.0)

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = shade[..., None] * 255.0
    rgba[:, :, 3] = alpha * 190.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=18, additive=False)


def _dust_concrete_cloud(size: int = 256) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    r = np.sqrt(nx * nx + ny * ny)

    n1 = fbm_noise(size, size, seed=205, scales=(6, 14, 34))
    n_grit = fbm_noise(size, size, seed=206, scales=(2, 4, 8))

    # Denser plaster/concrete dust core + suspended fine mineral speckles
    cloud = np.clip(1.0 - r / (0.68 + 0.30 * n1), 0.0, 1.0) ** 1.15
    cloud *= 0.65 + 0.45 * n1
    # Fine soft mineral dust grains inside and trailing outward (no square pixel blocks)
    speck_img = Image.new("L", (size, size), 0)
    sp_draw = ImageDraw.Draw(speck_img)
    rng = random.Random(207)
    for _ in range(110):
        ang = rng.uniform(0.0, math.tau)
        rad = rng.uniform(0.04, 0.78) * (size * 0.5)
        px = size * 0.5 + math.cos(ang) * rad
        py = size * 0.5 + math.sin(ang) * rad
        pr = rng.uniform(0.9, 2.4)
        sp_draw.ellipse((px - pr, py - pr, px + pr, py + pr), fill=rng.randint(145, 240))
    specks = np.asarray(speck_img.filter(ImageFilter.GaussianBlur(radius=0.6)), dtype=np.float32) / 255.0

    alpha = np.clip(smoothstep(0.05, 0.52, cloud) * 0.95 + specks * 0.75 * smoothstep(0.88, 0.30, r), 0.0, 1.0)
    shade = np.clip(0.80 + 0.16 * n_grit - specks * 0.12 + 0.08 * (1.0 - r), 0.68, 1.0)

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = shade[..., None] * 255.0
    rgba[:, :, 3] = alpha * 242.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=18, additive=False)


def _dust_dirt_clod_puff(size: int = 256) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    r = np.sqrt((nx * 0.96) ** 2 + (ny * 1.08) ** 2)

    n1 = fbm_noise(size, size, seed=208, scales=(6, 16, 36))
    n2 = fbm_noise(size, size, seed=209, scales=(2, 5, 11))

    # Irregular dark-modulated soil puff + small crisp dirt clod chunks
    puff = smoothstep(0.08, 0.58, np.clip(1.0 - r / (0.64 + 0.32 * n1), 0.0, 1.0) * (0.55 + 0.65 * n2))

    clod_img = Image.new("L", (size, size), 0)
    clod_shade = Image.new("L", (size, size), 220)
    cd = ImageDraw.Draw(clod_img)
    sd = ImageDraw.Draw(clod_shade)
    rng = random.Random(210)
    for _ in range(38):
        ang = rng.uniform(0.0, math.tau)
        rad = rng.uniform(0.05, 0.72) * (size * 0.44)
        cx = size * 0.5 + math.cos(ang) * rad
        cy = size * 0.5 + math.sin(ang) * rad
        cr = rng.uniform(2.5, 8.0)
        pts = []
        for k in range(rng.randint(5, 7)):
            a = k / 6.0 * math.tau + rng.uniform(-0.3, 0.3)
            rr = cr * rng.uniform(0.65, 1.15)
            pts.append((cx + math.cos(a) * rr, cy + math.sin(a) * rr))
        cd.polygon(pts, fill=rng.randint(195, 255))
        sd.polygon(pts, fill=rng.randint(115, 175))

    clod_a = np.asarray(clod_img.filter(ImageFilter.GaussianBlur(radius=0.9)), dtype=np.float32) / 255.0
    clod_s = np.asarray(clod_shade.filter(ImageFilter.GaussianBlur(radius=0.9)), dtype=np.float32) / 255.0

    alpha = np.clip(puff * 0.88 + clod_a * 0.68, 0.0, 1.0)
    # Gritty modulation (subtle integrated crumbs, bright neutral for accurate tinting)
    base_shade = np.clip(0.76 + 0.22 * n2 - 0.14 * (1.0 - n1), 0.62, 1.0)
    shade = base_shade * (1.0 - clod_a * 0.55) + clod_s * (clod_a * 0.55)

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = shade[..., None] * 255.0
    rgba[:, :, 3] = alpha * 245.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=18, additive=False)


def build_smoke_dust_atlas(out_dir: str) -> str:
    tiles = [
        _smoke_gunpowder_puff(256),
        _smoke_heat_wisp(256),
        _dust_concrete_cloud(256),
        _dust_dirt_clod_puff(256),
    ]
    path = os.path.join(out_dir, "T_VFX_SmokeDust_Atlas.png")
    pack_2x2_rgba(tiles, 256).save(path, optimize=True)
    return path


# ---------------------------------------------------------------------------
# 3. T_VFX_BloodSpray_Atlas.png (512x512, 2x2 tiles, RGB ~215..255 for tinting)
# ---------------------------------------------------------------------------
def _draw_teardrop(draw: ImageDraw.ImageDraw, cx: float, cy: float, ang: float, length: float, width: float, alpha: int):
    pts = []
    ca, sa = math.cos(ang), math.sin(ang)
    px, py = -sa, ca
    # Rounded head + tapered tail
    for i in range(12):
        t = i / 12.0 * math.tau
        local_x = math.cos(t) * length * 0.5
        # Wider near front (+x), pinched at tail (-x)
        taper = 0.25 + 0.75 * ((math.cos(t) + 1.0) * 0.5) ** 0.7
        local_y = math.sin(t) * width * 0.5 * taper
        pts.append((cx + local_x * ca + local_y * px, cy + local_x * sa + local_y * py))
    draw.polygon(pts, fill=alpha)


def _blood_tile_from_alpha(alpha_arr: np.ndarray, seed: int) -> np.ndarray:
    size = alpha_arr.shape[0]
    n_mod = fbm_noise(size, size, seed=seed, scales=(3, 8, 20))
    # Neutral-warm bright luminance 215..255 with fine wet shading so ParticleSystem startColor hits exact palette red
    lum = np.clip(218.0 + 37.0 * (0.65 * n_mod + 0.35 * np.clip(alpha_arr, 0.0, 1.0)), 215.0, 255.0)
    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, 0] = lum
    rgba[:, :, 1] = np.clip(lum - 4.0, 212.0, 255.0)
    rgba[:, :, 2] = np.clip(lum - 5.0, 210.0, 255.0)
    rgba[:, :, 3] = np.clip(alpha_arr, 0.0, 1.0) * 255.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=16, additive=False)


def _blood_directional_droplets(size: int = 256) -> np.ndarray:
    img = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(img)
    rng = random.Random(301)

    # Spray fanning left-lower toward right-upper
    ox, oy = size * 0.24, size * 0.58
    for i in range(42):
        ang = rng.gauss(-0.18, 0.34)
        dist = (rng.random() ** 0.72) * size * 0.58
        cx = ox + math.cos(ang) * dist
        cy = oy + math.sin(ang) * dist
        frac = dist / (size * 0.58)
        length = rng.uniform(10.0, 34.0) * (1.0 - 0.35 * frac)
        width = rng.uniform(4.0, 12.0) * (1.0 - 0.45 * frac)
        _draw_teardrop(draw, cx, cy, ang, length, width, rng.randint(180, 255))

    # Fine trailing micro-mist specks
    for _ in range(70):
        ang = rng.gauss(-0.18, 0.44)
        dist = rng.uniform(0.06, 0.66) * size
        cx = ox + math.cos(ang) * dist
        cy = oy + math.sin(ang) * dist
        rr = rng.uniform(1.0, 3.2)
        draw.ellipse((cx - rr, cy - rr, cx + rr, cy + rr), fill=rng.randint(135, 235))

    a_sharp = np.asarray(img, dtype=np.float32) / 255.0
    a_soft = np.asarray(img.filter(ImageFilter.GaussianBlur(radius=3.0)), dtype=np.float32) / 255.0
    n = fbm_noise(size, size, seed=302, scales=(4, 12, 28))
    alpha = np.clip(a_sharp * 0.90 + a_soft * 0.35 * (0.5 + 0.7 * n), 0.0, 1.0)
    return _blood_tile_from_alpha(alpha, seed=303)


def _blood_mist_burst(size: int = 256) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    r = np.sqrt(nx * nx + ny * ny)
    n1 = fbm_noise(size, size, seed=304, scales=(5, 14, 34))
    n2 = fbm_noise(size, size, seed=305, scales=(2, 6, 14))

    mist = smoothstep(0.08, 0.62, np.clip(1.0 - r / (0.62 + 0.32 * n1), 0.0, 1.0) * (0.45 + 0.78 * n2)) * 0.76

    dots = Image.new("L", (size, size), 0)
    dd = ImageDraw.Draw(dots)
    rng = random.Random(306)
    for _ in range(110):
        ang = rng.uniform(0.0, math.tau)
        rad = (rng.random() ** 0.78) * size * 0.38
        cx = size * 0.5 + math.cos(ang) * rad
        cy = size * 0.5 + math.sin(ang) * rad
        rr = rng.uniform(1.0, 4.2)
        dd.ellipse((cx - rr, cy - rr, cx + rr, cy + rr), fill=rng.randint(170, 255))

    dot_a = np.asarray(dots, dtype=np.float32) / 255.0
    alpha = np.clip(mist + dot_a * 0.88, 0.0, 1.0)
    return _blood_tile_from_alpha(alpha, seed=307)


def _blood_blade_slash_spray(size: int = 256) -> np.ndarray:
    img = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(img)
    rng = random.Random(308)

    # Narrow arcing sharp razor slash spray across tile diagonal
    pts_top = []
    pts_bot = []
    for i in range(28):
        t = i / 27.0
        x = size * (0.14 + 0.72 * t)
        curve_y = size * (0.58 - 0.18 * math.sin(t * math.pi) - 0.10 * t)
        half_w = size * (0.012 + 0.045 * math.sin(t * math.pi) ** 1.4)
        pts_top.append((x, curve_y - half_w))
        pts_bot.append((x, curve_y + half_w))
    draw.polygon(pts_top + list(reversed(pts_bot)), fill=235)

    # Flicked razor-sharp droplets flying off tangent
    for _ in range(46):
        t = rng.uniform(0.08, 0.94)
        bx = size * (0.14 + 0.72 * t)
        by = size * (0.58 - 0.18 * math.sin(t * math.pi) - 0.10 * t)
        ang = -0.32 + rng.gauss(0.0, 0.28)
        off = rng.uniform(-16.0, 26.0)
        cx = bx + math.cos(ang + math.pi * 0.5) * off * 0.45
        cy = by + off
        _draw_teardrop(draw, cx, cy, ang, rng.uniform(7.0, 24.0), rng.uniform(1.8, 5.2), rng.randint(165, 255))

    a_sharp = np.asarray(img.filter(ImageFilter.GaussianBlur(radius=0.6)), dtype=np.float32) / 255.0
    n = fbm_noise(size, size, seed=309, scales=(3, 9, 20))
    alpha = np.clip(a_sharp * (0.58 + 0.64 * n), 0.0, 1.0)
    return _blood_tile_from_alpha(alpha, seed=310)


def _blood_headshot_arterial_spray(size: int = 256) -> np.ndarray:
    img = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(img)
    rng = random.Random(311)

    cx0, cy0 = size * 0.44, size * 0.52
    # Dense irregular core mass
    for _ in range(14):
        ang = rng.uniform(0.0, math.tau)
        rad = rng.uniform(0.0, size * 0.12)
        rx = rng.uniform(14.0, 30.0)
        ry = rng.uniform(10.0, 24.0)
        x = cx0 + math.cos(ang) * rad
        y = cy0 + math.sin(ang) * rad
        draw.ellipse((x - rx, y - ry, x + rx, y + ry), fill=rng.randint(200, 255))

    # Viscous radiating arterial filaments & chunky tear clusters
    for i in range(24):
        ang = rng.uniform(-math.pi, math.pi)
        length = rng.uniform(32.0, 96.0)
        x, y = cx0, cy0
        w = rng.uniform(4.5, 11.0)
        segs = 6
        for s in range(segs):
            ang += rng.uniform(-0.22, 0.22)
            step = length / segs
            nx_p = x + math.cos(ang) * step
            ny_p = y + math.sin(ang) * step
            draw.line((x, y, nx_p, ny_p), fill=rng.randint(185, 255), width=max(1, int(w * (1.0 - s / (segs + 1.5)))))
            x, y = nx_p, ny_p
        _draw_teardrop(draw, x, y, ang, rng.uniform(12.0, 26.0), rng.uniform(4.5, 10.5), rng.randint(195, 255))

    # High-velocity satellite droplets
    for _ in range(88):
        ang = rng.uniform(0.0, math.tau)
        dist = rng.uniform(0.18, 0.44) * size
        x = cx0 + math.cos(ang) * dist
        y = cy0 + math.sin(ang) * dist
        _draw_teardrop(draw, x, y, ang, rng.uniform(5.0, 16.0), rng.uniform(2.5, 7.0), rng.randint(160, 255))

    a_sharp = np.asarray(img, dtype=np.float32) / 255.0
    a_soft = np.asarray(img.filter(ImageFilter.GaussianBlur(radius=4.0)), dtype=np.float32) / 255.0
    n = fbm_noise(size, size, seed=312, scales=(4, 12, 26))
    # Carve organic breakup gaps inside core so it reads as violent burst, not round blob
    n_break = fbm_noise(size, size, seed=314, scales=(6, 16, 36))
    alpha = np.clip((a_sharp * 0.92 + a_soft * 0.38) * (0.42 + 0.85 * n) - np.maximum(0.0, 0.44 - n_break) * 0.65, 0.0, 1.0)
    return _blood_tile_from_alpha(alpha, seed=313)


def build_blood_spray_atlas(out_dir: str) -> str:
    tiles = [
        _blood_directional_droplets(256),
        _blood_mist_burst(256),
        _blood_blade_slash_spray(256),
        _blood_headshot_arterial_spray(256),
    ]
    path = os.path.join(out_dir, "T_VFX_BloodSpray_Atlas.png")
    pack_2x2_rgba(tiles, 256).save(path, optimize=True)
    return path


# ---------------------------------------------------------------------------
# 4. T_VFX_SparksDebris_Atlas.png (512x512, 2x2 tiles of 256x256)
# ---------------------------------------------------------------------------
def _spark_streak(size: int = 256) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    n = fbm_noise(size, size, seed=401, scales=(2, 6, 16))

    # Crisp glowing horizontal spark streak: bright head at x=+0.48, tapering amber tail left to x=-0.78
    u = np.clip((nx + 0.78) / 1.26, 0.0, 1.2)
    along = smoothstep(-0.80, -0.45, nx) * (1.0 - smoothstep(0.46, 0.64, nx))
    half_h = (0.015 + 0.095 * (np.clip(u, 0.0, 1.0) ** 0.75)) * (0.85 + 0.30 * n)
    core = np.exp(-(np.abs(ny) / np.maximum(0.012, half_h * 0.42)) ** 2.2) * along
    glow = np.exp(-(np.abs(ny) / np.maximum(0.02, half_h * 1.45)) ** 1.8) * along * 0.52

    head = np.exp(-(((nx - 0.44) / 0.14) ** 2 + (ny / 0.11) ** 2))
    intensity = np.clip(core * 1.05 + glow + head * 1.15, 0.0, 1.4)
    alpha = smoothstep(0.03, 0.55, intensity)
    heat = np.clip(head * 0.96 + (np.clip(u, 0.0, 1.0) ** 0.9) * core * 0.85, 0.0, 1.0)

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = _fire_ramp(heat)
    rgba[:, :, 3] = alpha * 255.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=16, additive=True)


def _debris_wood_splinter(size: int = 256) -> np.ndarray:
    mask_img = Image.new("L", (size, size), 0)
    md = ImageDraw.Draw(mask_img)
    # Jagged sharp diagonal wood shard silhouette
    pts = [
        (36, 152), (82, 118), (144, 92), (214, 72),
        (220, 86), (176, 118), (192, 126), (124, 154),
        (68, 174), (44, 166),
    ]
    md.polygon(pts, fill=255)
    mask = np.asarray(mask_img.filter(ImageFilter.GaussianBlur(radius=0.8)), dtype=np.float32) / 255.0

    # Fibrous wood grain aligned roughly along splinter diagonal (~-22 deg)
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    ang = math.radians(22.0)
    rot_y = (xx - size * 0.5) * math.sin(ang) + (yy - size * 0.5) * math.cos(ang)
    grain_noise = fbm_noise(size, size, seed=402, scales=(3, 10, 26))
    striations = 0.5 + 0.5 * np.sin(rot_y * 0.65 + grain_noise * 5.2)
    top_light = np.clip(1.0 - (rot_y + 38.0) / 86.0, 0.0, 1.0)

    rgb = mix_color(WOOD_DARK_FIBER, CLINKER_RUST, 0.45 + 0.55 * striations)
    rgb = mix_color(rgb, WOOD_INNER_SPLINTER, top_light * 0.72 * (0.65 + 0.35 * grain_noise))

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = rgb
    rgba[:, :, 3] = smoothstep(0.18, 0.78, mask) * 255.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=14, additive=False)


def _debris_concrete_chip(size: int = 256) -> np.ndarray:
    mask_img = Image.new("L", (size, size), 0)
    md = ImageDraw.Draw(mask_img)
    pts = [
        (68, 92), (96, 68), (118, 54), (154, 62), (178, 70),
        (194, 96), (206, 122), (192, 148), (186, 178),
        (158, 194), (126, 202), (98, 186), (72, 174), (54, 144), (60, 114),
    ]
    md.polygon(pts, fill=255)
    mask = np.asarray(mask_img.filter(ImageFilter.GaussianBlur(radius=0.8)), dtype=np.float32) / 255.0

    # Faceted masonry lighting planes + mineral pore speckle
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    n_coarse = fbm_noise(size, size, seed=403, scales=(4, 12, 28))
    n_pore = fbm_noise(size, size, seed=404, scales=(2, 4))
    facet_top = smoothstep(145.0, 72.0, yy * 0.8 + xx * 0.25)
    facet_dark = smoothstep(125.0, 195.0, yy * 0.75 + xx * 0.35)

    dark_slate = ASPHALT_SLATE * 0.88 + AUTUMN_GROUND_AMBIENT * 0.12
    pale_dust = WEATHERED_PLASTER * 0.72 + AUTUMN_SUN_WARM * 0.28
    rgb = mix_color(dark_slate, WEATHERED_PLASTER, 0.45 + 0.42 * n_coarse)
    rgb = mix_color(rgb, pale_dust, facet_top * 0.55)
    rgb *= (1.0 - facet_dark * 0.32)[..., None]
    rgb *= (0.86 + 0.26 * n_pore)[..., None]

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = rgb
    rgba[:, :, 3] = smoothstep(0.20, 0.80, mask) * 255.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=14, additive=False)


def _spark_ember_dot(size: int = 256) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    r = np.sqrt(nx * nx + ny * ny)
    n = fbm_noise(size, size, seed=405, scales=(4, 12))

    # Compact glowing hot ember core + warm soft halo
    core = np.exp(-(r / (0.18 + 0.05 * n)) ** 2.4)
    halo = np.exp(-(r / 0.48) ** 1.9) * 0.55 * (0.82 + 0.28 * n)
    intensity = np.clip(core * 1.15 + halo, 0.0, 1.35)
    alpha = smoothstep(0.03, 0.55, intensity) * np.clip(1.0 - (r / 0.86) ** 3.0, 0.0, 1.0)
    heat = np.clip(core * 0.96 + halo * 0.52, 0.0, 1.0)

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = _fire_ramp(heat)
    rgba[:, :, 3] = alpha * 255.0
    return finalize_particle_tile(rgba, hard_pad=6, fade_pad=18, additive=True)


def build_sparks_debris_atlas(out_dir: str) -> str:
    tiles = [
        _spark_streak(256),
        _debris_wood_splinter(256),
        _debris_concrete_chip(256),
        _spark_ember_dot(256),
    ]
    path = os.path.join(out_dir, "T_VFX_SparksDebris_Atlas.png")
    pack_2x2_rgba(tiles, 256).save(path, optimize=True)
    return path


# ---------------------------------------------------------------------------
# 5. T_VFX_Decal_Blood_Atlas_Albedo.png & _Normal.png (1024x1024, 2x2x512)
# ---------------------------------------------------------------------------
def _make_blood_decal_tile(variant: int, size: int = 512) -> tuple[np.ndarray, np.ndarray]:
    img = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(img)
    rng = random.Random(500 + variant * 31)

    if variant == 0:
        # High-velocity directional impact spatter (core left-center, streaks fanning right)
        ox, oy = size * 0.30, size * 0.50
        for _ in range(16):
            rx, ry = rng.uniform(22.0, 62.0), rng.uniform(18.0, 52.0)
            draw.ellipse((ox + rng.uniform(-34, 34) - rx, oy + rng.uniform(-38, 38) - ry,
                          ox + rng.uniform(-34, 34) + rx, oy + rng.uniform(-38, 38) + ry), fill=255)
        for _ in range(28):
            ang = rng.gauss(0.0, 0.42)
            dist = rng.uniform(0.10, 0.54) * size
            x, y = ox, oy
            w = rng.uniform(5.0, 14.0)
            for s in range(7):
                ang += rng.uniform(-0.18, 0.18)
                nx_p = x + math.cos(ang) * (dist / 7.0)
                ny_p = y + math.sin(ang) * (dist / 7.0)
                draw.line((x, y, nx_p, ny_p), fill=255, width=max(2, int(w * (1.0 - s / 8.5))))
                x, y = nx_p, ny_p
            _draw_teardrop(draw, x, y, ang, rng.uniform(16.0, 42.0), rng.uniform(6.0, 14.0), 255)
        for _ in range(95):
            ang = rng.gauss(0.0, 0.58)
            dist = rng.uniform(0.16, 0.62) * size
            cx = ox + math.cos(ang) * dist
            cy = oy + math.sin(ang) * dist
            _draw_teardrop(draw, cx, cy, ang, rng.uniform(6.0, 22.0), rng.uniform(3.0, 10.0), rng.randint(190, 255))

    elif variant == 1:
        # Organic wet pool with scalloped irregular edges + satellite drops
        cx, cy = size * 0.50, size * 0.50
        for _ in range(22):
            ang = rng.uniform(0.0, math.tau)
            rad = rng.uniform(0.0, size * 0.17)
            rx = rng.uniform(36.0, 82.0)
            ry = rng.uniform(30.0, 74.0)
            px = cx + math.cos(ang) * rad
            py = cy + math.sin(ang) * rad
            draw.ellipse((px - rx, py - ry, px + rx, py + ry), fill=255)
        for _ in range(75):
            ang = rng.uniform(0.0, math.tau)
            dist = rng.uniform(0.24, 0.44) * size
            px = cx + math.cos(ang) * dist
            py = cy + math.sin(ang) * dist
            rr = rng.uniform(3.0, 15.0)
            draw.ellipse((px - rr, py - rr * rng.uniform(0.7, 1.3), px + rr, py + rr * rng.uniform(0.7, 1.3)), fill=rng.randint(195, 255))

    elif variant == 2:
        # Heavy arterial/headshot fan spray
        ox, oy = size * 0.24, size * 0.54
        for _ in range(18):
            rx, ry = rng.uniform(26.0, 68.0), rng.uniform(22.0, 60.0)
            px = ox + rng.uniform(-22.0, 56.0)
            py = oy + rng.uniform(-48.0, 48.0)
            draw.ellipse((px - rx, py - ry, px + rx, py + ry), fill=255)
        for _ in range(42):
            ang = rng.uniform(-0.88, 0.72)
            dist = rng.uniform(0.18, 0.68) * size
            x, y = ox, oy
            w = rng.uniform(4.0, 15.0)
            for s in range(6):
                ang += rng.uniform(-0.15, 0.15)
                nx_p = x + math.cos(ang) * (dist / 6.0)
                ny_p = y + math.sin(ang) * (dist / 6.0)
                draw.line((x, y, nx_p, ny_p), fill=255, width=max(1, int(w * (1.0 - s / 7.2))))
                x, y = nx_p, ny_p
            _draw_teardrop(draw, x, y, ang, rng.uniform(14.0, 38.0), rng.uniform(5.0, 12.0), 255)
        for _ in range(140):
            ang = rng.uniform(-0.98, 0.86)
            dist = rng.uniform(0.12, 0.70) * size
            px = ox + math.cos(ang) * dist
            py = oy + math.sin(ang) * dist
            rr = rng.uniform(1.8, 7.5)
            draw.ellipse((px - rr, py - rr, px + rr, py + rr), fill=rng.randint(175, 255))

    else:
        # Organic curved dragged ground smear (varying tapered ribbons + broken gaps + splatter drops)
        for s in range(7):
            ang = -0.18 + rng.uniform(-0.14, 0.14)
            x = size * rng.uniform(0.14, 0.28)
            y = size * (0.28 + s * 0.068 + rng.uniform(-0.02, 0.02))
            w = rng.uniform(8.0, 30.0)
            segs = 10
            total_len = size * rng.uniform(0.32, 0.62)
            for k in range(segs):
                t = k / float(segs)
                ang += rng.uniform(-0.09, 0.09)
                nx_p = x + math.cos(ang) * (total_len / segs)
                ny_p = y + math.sin(ang) * (total_len / segs)
                # Taper softly at both ends with realistic wet pressure breaks
                taper = math.sin(max(0.05, min(0.95, t)) * math.pi)
                seg_w = max(2, int(w * (0.25 + 0.85 * taper)))
                if k == 0 or k == segs - 1 or rng.random() > 0.12:
                    draw.line((x, y, nx_p, ny_p), fill=int(rng.randint(175, 248) * (0.55 + 0.45 * taper)), width=seg_w)
                x, y = nx_p, ny_p
        for _ in range(125):
            px = rng.uniform(size * 0.12, size * 0.88)
            py = rng.uniform(size * 0.16, size * 0.84)
            rr = rng.uniform(2.0, 12.0)
            _draw_teardrop(draw, px, py, rng.gauss(-0.18, 0.45), rr * rng.uniform(1.1, 2.5), rr * rng.uniform(0.8, 1.3), rng.randint(170, 255))

    # Break silhouette organically with FBM noise
    raw = np.asarray(img.filter(ImageFilter.GaussianBlur(radius=2.2)), dtype=np.float32) / 255.0
    n_edge = fbm_noise(size, size, seed=520 + variant, scales=(4, 12, 32, 64))
    n_clot = fbm_noise(size, size, seed=540 + variant, scales=(3, 9, 24))
    n_smear = fbm_noise(size, size, seed=560 + variant, scales=(8, 22)) if variant == 3 else np.ones((size, size), dtype=np.float32)

    field = raw - (0.52 - n_edge) * 0.42
    if variant == 3:
        field *= 0.62 + 0.55 * n_smear
    alpha = smoothstep(0.20, 0.44, field)

    # Dark coagulated outer meniscus rim -> darker clots -> rich dark fresh blood interior (#5E1C18..#8A241B)
    interior = smoothstep(0.32, 0.72, field)
    rgb = mix_color(BLOOD_STAIN_DARK, BLOOD_FRESH_DARK, interior * (0.35 + 0.65 * n_clot))
    # Deep clot creases near thickest pool pockets
    clot_mask = smoothstep(0.60, 0.88, n_clot) * interior
    rgb = mix_color(rgb, BLOOD_DEEP_CLOT, clot_mask * 0.65)
    # Coagulated dried border rim darkening
    rim = np.clip(alpha * (1.0 - smoothstep(0.28, 0.54, field)) * 2.2, 0.0, 1.0)
    rgb = mix_color(rgb, BLOOD_DEEP_CLOT, rim * 0.55)

    # Subtle glossy liquid thickness heightfield (raised meniscus edge, slight pool pillow)
    height = (
        smoothstep(0.18, 0.42, field) * 0.55
        + rim * 0.35
        + clot_mask * 0.22
        + n_clot * 0.08 * alpha
    )

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = rgb
    rgba[:, :, 3] = alpha * (228.0 if variant != 3 else 198.0)
    return finalize_decal_tile(rgba, height, hard_pad=12, fade_pad=28, normal_strength=2.2, dilate_iters=18)


def build_blood_decal_atlas(out_dir: str) -> tuple[str, str]:
    albedos, normals = [], []
    for v in range(4):
        a, n = _make_blood_decal_tile(v, 512)
        albedos.append(a)
        normals.append(n)
    albedo_path = os.path.join(out_dir, "T_VFX_Decal_Blood_Atlas_Albedo.png")
    normal_path = os.path.join(out_dir, "T_VFX_Decal_Blood_Atlas_Normal.png")
    pack_2x2_rgba(albedos, 512).save(albedo_path, optimize=True)
    pack_2x2_rgb(normals, 512).save(normal_path, optimize=True)
    return albedo_path, normal_path


# ---------------------------------------------------------------------------
# 6. T_VFX_Decal_BulletHole_Atlas_Albedo.png & _Normal.png (1024x1024, 2x2x512)
# ---------------------------------------------------------------------------
def _draw_radial_cracks(
    size: int, seed: int, count: int, r_start: float, r_min: float, r_max: float, max_w: float
) -> np.ndarray:
    img = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(img)
    rng = random.Random(seed)
    cx, cy = size * 0.5, size * 0.5
    for i in range(count):
        ang = (i / count) * math.tau + rng.uniform(-0.32, 0.32)
        length = rng.uniform(r_min, r_max) * size
        x = cx + math.cos(ang) * (r_start * size)
        y = cy + math.sin(ang) * (r_start * size)
        segs = 8
        for s in range(segs):
            ang += rng.uniform(-0.28, 0.28)
            nx_p = x + math.cos(ang) * (length / segs)
            ny_p = y + math.sin(ang) * (length / segs)
            w = max(1, int(max_w * (1.0 - s / (segs + 0.5))))
            val = int(255 * (1.0 - s / (segs + 1.0)))
            draw.line((x, y, nx_p, ny_p), fill=val, width=w)
            if s in (2, 4) and rng.random() < 0.45:
                bang = ang + rng.choice((-1, 1)) * rng.uniform(0.45, 0.90)
                bx = nx_p + math.cos(bang) * (length * 0.25)
                by = ny_p + math.sin(bang) * (length * 0.25)
                draw.line((nx_p, ny_p, bx, by), fill=int(val * 0.72), width=1)
            x, y = nx_p, ny_p
    return np.asarray(img, dtype=np.float32) / 255.0


def _bullet_concrete_crater(size: int = 512) -> tuple[np.ndarray, np.ndarray]:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    r = np.sqrt(nx * nx + ny * ny)
    n1 = fbm_noise(size, size, seed=601, scales=(4, 12, 30, 64))
    n_grit = fbm_noise(size, size, seed=602, scales=(2, 5, 10))

    # Jagged cavity + spalled concrete ring + dusty outer halo + radiating hairline cracks
    rn = np.maximum(0.0, r + (n1 - 0.5) * 0.14)
    hole = 1.0 - smoothstep(0.08, 0.18, rn)
    crushed = smoothstep(0.07, 0.15, rn) * (1.0 - smoothstep(0.20, 0.36, rn))
    spall = smoothstep(0.16, 0.25, rn) * (1.0 - smoothstep(0.32, 0.52, rn)) * (0.55 + 0.65 * n_grit)
    dust_halo = np.exp(-((rn / 0.64) ** 2.1)) * (0.30 + 0.55 * n1)
    cracks = _draw_radial_cracks(size, seed=603, count=8, r_start=0.09, r_min=0.14, r_max=0.34, max_w=4.5)

    concrete_light = WEATHERED_PLASTER * 0.78 + AUTUMN_SUN_WARM * 0.22
    concrete_mid = WEATHERED_PLASTER * 0.68 + ASPHALT_SLATE * 0.32

    rgb = mix_color(concrete_mid, concrete_light, np.clip(spall * 1.15, 0.0, 1.0))
    rgb = mix_color(rgb, ASPHALT_SLATE * 0.75, crushed * 0.72 * (0.6 + 0.4 * n1))
    rgb = mix_color(rgb, CRATER_VOID, np.clip(hole * 1.1 + cracks * 0.85, 0.0, 1.0))
    rgb *= (0.86 + 0.28 * n_grit)[..., None]

    alpha = np.clip(hole * 1.0 + crushed * 0.96 + spall * 0.88 + cracks * 0.86 + dust_halo * 0.42, 0.0, 1.0)

    # Real physical crater depth (deep cavity, slightly raised fractured lip, etched cracks)
    height = -hole * 1.0 - crushed * 0.45 + spall * 0.32 - cracks * 0.38 + (n_grit - 0.5) * 0.09 * alpha
    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = rgb
    rgba[:, :, 3] = alpha * 252.0
    return finalize_decal_tile(rgba, height, hard_pad=10, fade_pad=26, normal_strength=4.8, dilate_iters=18)


def _bullet_metal_dent(size: int = 512) -> tuple[np.ndarray, np.ndarray]:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    r = np.sqrt(nx * nx + ny * ny)
    ang = np.arctan2(ny, nx)
    n1 = fbm_noise(size, size, seed=604, scales=(4, 12, 28))
    n_fine = fbm_noise(size, size, seed=605, scales=(2, 5))

    # Tight realistic punched steel bullet hole + subtle uneven folded burr lip + dark soot/scorch ring
    petals = 0.018 * np.sin(ang * 5.0 + n1 * 5.0) + 0.014 * np.cos(ang * 8.0 - n_fine * 3.0) + (n1 - 0.5) * 0.032
    rn_m = np.maximum(0.0, r + petals)
    hole = 1.0 - smoothstep(0.095, 0.135, rn_m)
    burr = np.exp(-((rn_m - 0.16) / 0.042) ** 2.0) * (0.62 + 0.58 * n_fine)
    dent_ring = np.exp(-((rn_m - 0.23) / 0.11) ** 2.0)
    scorch = np.exp(-((r / 0.44) ** 1.85)) * (0.48 + 0.55 * n1)

    # Slight directional brushed sheen on raised steel lip
    sheen = 0.5 + 0.5 * np.cos(ang - 2.3)
    burr_col = mix_color(METAL_BURR * 0.78, AUTUMN_SUN_WARM * 0.65 + METAL_BURR * 0.35, sheen * 0.45)

    rgb = mix_color(ASPHALT_SLATE, SCORCH_CHARCOAL, scorch * 0.85)
    rgb = mix_color(rgb, burr_col, np.clip(burr * 1.15, 0.0, 1.0))
    rgb = mix_color(rgb, CRATER_VOID * 0.75, hole)

    alpha = np.clip(hole + burr * 0.96 + scorch * 0.78, 0.0, 1.0)
    # Deep inward puncture + sharp raised metallic rim + wide dished dent
    height = -hole * 1.05 - dent_ring * 0.32 + burr * 0.68 + (n_fine - 0.5) * 0.05 * burr

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = rgb
    rgba[:, :, 3] = alpha * 252.0
    return finalize_decal_tile(rgba, height, hard_pad=10, fade_pad=26, normal_strength=5.4, dilate_iters=18)


def _bullet_wood_splinter(size: int = 512) -> tuple[np.ndarray, np.ndarray]:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    r = np.sqrt((nx * 1.18) ** 2 + (ny * 0.88) ** 2)
    n1 = fbm_noise(size, size, seed=606, scales=(4, 12, 28))

    # Anisotropic splintered wood fibers radiating mainly vertically along grain
    splinter_img = Image.new("L", (size, size), 0)
    inner_img = Image.new("L", (size, size), 0)
    sd = ImageDraw.Draw(splinter_img)
    id_ = ImageDraw.Draw(inner_img)
    rng = random.Random(607)
    cx, cy = size * 0.5, size * 0.5

    for _ in range(36):
        # Strongly biased toward vertical wood grain (+Y/-Y)
        sign = rng.choice((-1.0, 1.0))
        ang = sign * (math.pi * 0.5 + rng.gauss(0.0, 0.42))
        length = rng.uniform(0.16, 0.42) * size
        spread = rng.uniform(0.04, 0.14)
        base_x = cx + rng.uniform(-22, 22)
        base_y = cy + rng.uniform(-16, 16)
        tip_x = base_x + math.cos(ang) * length
        tip_y = base_y + math.sin(ang) * length
        px, py = -math.sin(ang) * (length * spread), math.cos(ang) * (length * spread)
        poly = [(base_x - px, base_y - py), (tip_x, tip_y), (base_x + px, base_y + py)]
        sd.polygon(poly, fill=rng.randint(195, 255))
        if rng.random() < 0.72:
            id_.polygon(poly, fill=rng.randint(160, 245))

    splinters = np.asarray(splinter_img.filter(ImageFilter.GaussianBlur(radius=0.8)), dtype=np.float32) / 255.0
    exposed_inner = np.asarray(inner_img, dtype=np.float32) / 255.0
    grain = 0.5 + 0.5 * np.sin(xx * 0.55 + n1 * 4.5)

    hole = 1.0 - smoothstep(0.09, 0.18, r + (n1 - 0.5) * 0.12)
    burn_ring = np.exp(-((r - 0.19) / 0.08) ** 2.0) * 0.55

    rgb = mix_color(WOOD_DARK_FIBER, CLINKER_RUST, 0.35 + 0.65 * grain)
    rgb = mix_color(rgb, WOOD_INNER_SPLINTER, exposed_inner * (0.55 + 0.45 * grain))
    rgb = mix_color(rgb, CRATER_VOID * 1.15, np.clip(hole * 1.1 + burn_ring * 0.55, 0.0, 1.0))

    alpha = np.clip(hole + splinters * 0.94 + burn_ring * 0.45, 0.0, 1.0)
    height = -hole * 0.95 + splinters * 0.42 * (0.6 + 0.4 * grain) - burn_ring * 0.18

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = rgb
    rgba[:, :, 3] = alpha * 250.0
    return finalize_decal_tile(rgba, height, hard_pad=10, fade_pad=26, normal_strength=4.5, dilate_iters=18)


def _bullet_dirt_gouge(size: int = 512) -> tuple[np.ndarray, np.ndarray]:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1) - 0.5) * 2.0
    ny = (yy / (size - 1) - 0.5) * 2.0
    r = np.sqrt((nx * 0.94) ** 2 + (ny * 1.10) ** 2)
    n1 = fbm_noise(size, size, seed=608, scales=(5, 14, 34))
    n_peb = fbm_noise(size, size, seed=609, scales=(2, 5, 12))

    rn = np.maximum(0.0, r + (n1 - 0.5) * 0.22)
    pit = 1.0 - smoothstep(0.10, 0.26, rn)
    mound = np.exp(-((rn - 0.30) / 0.13) ** 2.0) * (0.55 + 0.65 * n_peb)
    spray_halo = np.exp(-((rn / 0.60) ** 1.8)) * (0.28 + 0.55 * n1)

    # Scattered irregular angular soil clods / pebbles around the crater
    peb_img = Image.new("L", (size, size), 0)
    pd = ImageDraw.Draw(peb_img)
    rng = random.Random(610)
    for _ in range(58):
        ang = rng.uniform(0.0, math.tau)
        dist = rng.uniform(0.22, 0.44) * size
        px = size * 0.5 + math.cos(ang) * dist
        py = size * 0.5 + math.sin(ang) * dist
        pr = rng.uniform(2.0, 7.5)
        verts = []
        n_v = rng.randint(5, 7)
        for k in range(n_v):
            va = (k / n_v) * math.tau + rng.uniform(-0.35, 0.35)
            vr = pr * rng.uniform(0.52, 1.25)
            verts.append((px + math.cos(va) * vr, py + math.sin(va) * vr))
        pd.polygon(verts, fill=rng.randint(155, 240))
    pebbles = np.asarray(peb_img.filter(ImageFilter.GaussianBlur(radius=0.8)), dtype=np.float32) / 255.0

    dark_soil = AUTUMN_GROUND_AMBIENT * 0.36
    dusty_soil = AUTUMN_GROUND_AMBIENT * 0.72 + WEATHERED_PLASTER * 0.28
    rust_crumb = CLINKER_RUST * 0.55 + AUTUMN_GROUND_AMBIENT * 0.45

    rgb = mix_color(rust_crumb, dusty_soil, 0.35 + 0.65 * n_peb)
    rgb = mix_color(rgb, dark_soil, np.clip(pit * 1.15 + (1.0 - n1) * 0.32 * mound, 0.0, 1.0))
    rgb = mix_color(rgb, dusty_soil * 0.85, pebbles * 0.5)

    alpha = np.clip(pit * 0.98 + mound * 0.90 + pebbles * 0.92 + spray_halo * 0.44, 0.0, 1.0)
    height = -pit * 0.92 + mound * 0.55 + pebbles * 0.36 + (n_peb - 0.5) * 0.14 * alpha

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = rgb
    rgba[:, :, 3] = alpha * 246.0
    return finalize_decal_tile(rgba, height, hard_pad=10, fade_pad=26, normal_strength=4.6, dilate_iters=18)


def build_bullet_hole_decal_atlas(out_dir: str) -> tuple[str, str]:
    tiles = [
        _bullet_concrete_crater(512),
        _bullet_metal_dent(512),
        _bullet_wood_splinter(512),
        _bullet_dirt_gouge(512),
    ]
    albedos = [t[0] for t in tiles]
    normals = [t[1] for t in tiles]
    albedo_path = os.path.join(out_dir, "T_VFX_Decal_BulletHole_Atlas_Albedo.png")
    normal_path = os.path.join(out_dir, "T_VFX_Decal_BulletHole_Atlas_Normal.png")
    pack_2x2_rgba(albedos, 512).save(albedo_path, optimize=True)
    pack_2x2_rgb(normals, 512).save(normal_path, optimize=True)
    return albedo_path, normal_path


# ---------------------------------------------------------------------------
# Entry Point
# ---------------------------------------------------------------------------
def main():
    default_out = os.path.normpath(
        os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Art", "Textures", "VFX")
    )
    parser = argparse.ArgumentParser(description="Build ZSE Combat VFX procedural atlases.")
    parser.add_argument("--out-dir", default=default_out, help="Target output directory for generated PNG atlases.")
    args = parser.parse_args()

    out_dir = os.path.abspath(args.out_dir)
    os.makedirs(out_dir, exist_ok=True)

    outputs = [
        build_muzzle_flash_atlas(out_dir),
        build_smoke_dust_atlas(out_dir),
        build_blood_spray_atlas(out_dir),
        build_sparks_debris_atlas(out_dir),
    ]
    outputs.extend(build_blood_decal_atlas(out_dir))
    outputs.extend(build_bullet_hole_decal_atlas(out_dir))

    print(f"[OK] Generated {len(outputs)} Combat VFX atlases -> {out_dir}")
    for p in outputs:
        with Image.open(p) as im:
            print(f"  - {os.path.basename(p)}: {im.size[0]}x{im.size[1]} {im.mode} ({os.path.getsize(p)} bytes)")


if __name__ == "__main__":
    main()
