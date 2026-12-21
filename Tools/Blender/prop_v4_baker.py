"""
ZSE Map-Pipeline v4 — Cycles 2K Prop Atlas Baker & Studio Look-Dev Renderer
===========================================================================
Strictly EXPORT-FREE (0 FBX exports). Pure Blender 5.0 + NumPy (zero PIL).

Bakes two compact 4x4 (2048x2048, 512px per tile) Cycles PBR trim/detail atlases:
  Assets/_Project/Art/Textures/V4/Props/
    - T_Props_Ext_V4_Albedo.png   (sRGB)
    - T_Props_Ext_V4_Normal.png   (Non-Color, Tangent-Space OpenGL +X/+Y/+Z)
    - T_Props_Ext_V4_MaskMap.png  (Linear RGBA: R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness)
    - T_Props_Int_V4_Albedo.png   (sRGB)
    - T_Props_Int_V4_Normal.png   (Non-Color, Tangent-Space OpenGL +X/+Y/+Z)
    - T_Props_Int_V4_MaskMap.png  (Linear RGBA: R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness)

Also provides:
  - EXT_TILES / INT_TILES lookup dictionaries + box-atlas UV mapping helpers
  - render_lookdev_sheet(): Cycles CPU studio contact-sheet renderer for Gate 2 QA

Standalone CLI (bake both 2K atlases):
  blender --background --python Tools/Blender/prop_v4_baker.py -- --bake-all
"""

import argparse
import math
import os
import sys
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Euler

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
ATLAS_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "V4", "Props")

GRID_N = 4
UV_PAD = 0.018  # Inset inside each 0.25x0.25 tile to eliminate mip bleeding

# (col, row) with row=0 bottom (V=0.00..0.25), row=3 top (V=0.75..1.00)
EXT_TILES = {
    "GALV_STEEL": (0, 0),
    "DARK_STEEL": (1, 0),
    "RUBBER_TIRE": (2, 0),
    "CONCRETE_BLOCK": (3, 0),
    "DUMPSTER_GREEN": (0, 1),
    "DRUM_RED_RUST": (1, 1),
    "DRUM_OLIVE": (2, 1),
    "DRUM_BLUE": (3, 1),
    "SAFETY_YELLOW": (0, 2),
    "TRIAGE_CANVAS": (1, 2),
    "TRIAGE_RED_CROSS": (2, 2),
    "CHAINLINK_MESH": (3, 2),
    "CAMP_OLIVE": (0, 3),
    "CAMP_RUST": (1, 3),
    "LUGGAGE_NAVY": (2, 3),
    "CARDBOARD_KRAFT": (3, 3),
}

INT_TILES = {
    "OAK_WARM": (0, 0),
    "WALNUT_DARK": (1, 0),
    "PAINTED_CREAM": (2, 0),
    "CERAMIC_WHITE": (3, 0),
    "STAINLESS": (0, 1),
    "STEEL_SLATE": (1, 1),
    "BLACK_IRON": (2, 1),
    "CHALK_SLATE": (3, 1),
    "FABRIC_CHARCOAL": (0, 2),
    "LINEN_CREAM": (1, 2),
    "BLANKET_SLATE": (2, 2),
    "PHARMACY_TEAL": (3, 2),
    "CARDBOARD_BOX": (0, 3),
    "PAPERS_PRINT": (1, 3),
    "CORK_PINBOARD": (2, 3),
    "BOTTLE_CAN_RUST": (3, 3),
}


def tile_uv_rect(tiles_dict, tile_name, pad=UV_PAD):
    col, row = tiles_dict[tile_name]
    step = 1.0 / GRID_N
    p = pad * step
    return (col * step + p, row * step + p, (col + 1) * step - p, (row + 1) * step - p)


def apply_box_atlas_uv(obj, tiles_dict, tile_name, scale=0.85, pad=UV_PAD):
    """Maps every face cleanly into its atlas tile using wrapped box projection (zero mip bleed)."""
    u0, v0, u1, v1 = tile_uv_rect(tiles_dict, tile_name, pad=pad)
    du = u1 - u0
    dv = v1 - v0
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv = bm.loops.layers.uv.verify()
    xs = [v.co.x for v in bm.verts]
    ys = [v.co.y for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    if not xs:
        bm.free()
        return
    min_x, min_y, min_z = min(xs), min(ys), min(zs)
    span_x = max(1e-4, max(xs) - min_x)
    span_y = max(1e-4, max(ys) - min_y)
    span_z = max(1e-4, max(zs) - min_z)

    for face in bm.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        coords = []
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                s = (co.x - min_x) / span_x
                t = (co.y - min_y) / span_y
            elif ax >= ay and ax >= az:
                s = (co.y - min_y) / span_y
                t = (co.z - min_z) / span_z
            else:
                s = (co.x - min_x) / span_x
                t = (co.z - min_z) / span_z
            coords.append((s, t))
        # Clamp within tile with gentle world-scale modulation for natural grain scale
        for loop, (s, t) in zip(face.loops, coords):
            sc = max(0.0, min(1.0, s))
            tc = max(0.0, min(1.0, t))
            loop[uv].uv = (u0 + sc * du, v0 + tc * dv)

    bm.to_mesh(mesh)
    bm.free()


def apply_face_fit_atlas_uv(obj, tiles_dict, tile_name, axis="Y", flip_x=False, pad=UV_PAD):
    """Fits a planar graphic tile (e.g. red cross, paper print, cork board) 0..1 across obj bounds."""
    u0, v0, u1, v1 = tile_uv_rect(tiles_dict, tile_name, pad=pad)
    du, dv = u1 - u0, v1 - v0
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv = bm.loops.layers.uv.verify()
    xs = [v.co.x for v in bm.verts]
    ys = [v.co.y for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    min_x, max_x = min(xs), max(xs)
    min_y, max_y = min(ys), max(ys)
    min_z, max_z = min(zs), max(zs)
    sx = max(1e-4, max_x - min_x)
    sy = max(1e-4, max_y - min_y)
    sz = max(1e-4, max_z - min_z)
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            if axis == "Z":
                tx = (co.x - min_x) / sx
                tz = (co.y - min_y) / sy
            elif axis == "X":
                tx = (co.y - min_y) / sy
                tz = (co.z - min_z) / sz
            else:
                tx = (co.x - min_x) / sx
                tz = (co.z - min_z) / sz
            if flip_x:
                tx = 1.0 - tx
            loop[uv].uv = (u0 + max(0.0, min(1.0, tx)) * du, v0 + max(0.0, min(1.0, tz)) * dv)
    bm.to_mesh(mesh)
    bm.free()


# ---------------------------------------------------------------------------
# Internal Image / Cycles Bake Helpers (Pure bpy + NumPy)
# ---------------------------------------------------------------------------

def _read_image_rgba(img, size):
    buf = np.empty(size * size * 4, dtype=np.float32)
    img.pixels.foreach_get(buf)
    return buf.reshape((size, size, 4)).copy()


def _save_rgba_png(arr, out_path, colorspace="sRGB", alpha=False):
    h, w, _ = arr.shape
    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    img = bpy.data.images.new("_TmpPropBakeSave", width=w, height=h, alpha=alpha)
    try:
        img.colorspace_settings.name = colorspace
        flat = np.clip(arr, 0.0, 1.0).astype(np.float32).ravel()
        img.pixels.foreach_set(flat)
        img.filepath_raw = abs_out
        img.file_format = "PNG"
        img.save(filepath=abs_out)
    finally:
        bpy.data.images.remove(img)


def _linear_to_srgb_np(x):
    x = np.clip(x, 0.0, 1.0)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1.0 / 2.4) - 0.055)


def _smoothstep(edge0, edge1, x):
    if edge0 > edge1:
        t = np.clip((edge0 - x) / max(1e-6, edge0 - edge1), 0.0, 1.0)
    else:
        t = np.clip((x - edge0) / max(1e-6, edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _fbm_tileable_np(res, base_freq, octaves=4, seed=42, stretch_x=1.0, stretch_y=1.0):
    """Fast deterministic periodic 2D value-noise FBM in pure NumPy (zero seam artifacts!)."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((res, res), dtype=np.float32)
    amp = 0.5
    amp_sum = 0.0
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) / float(res)
    for o in range(octaves):
        fx = max(2, int(round(base_freq * stretch_x * (2 ** o))))
        fy = max(2, int(round(base_freq * stretch_y * (2 ** o))))
        grid = rng.random((fy, fx), dtype=np.float32)
        ux = xx * fx
        uy = yy * fy
        x0 = np.floor(ux).astype(np.int32) % fx
        y0 = np.floor(uy).astype(np.int32) % fy
        x1 = (x0 + 1) % fx
        y1 = (y0 + 1) % fy
        tx = ux - np.floor(ux)
        ty = uy - np.floor(uy)
        tx = tx * tx * (3.0 - 2.0 * tx)
        ty = ty * ty * (3.0 - 2.0 * ty)
        n00 = grid[y0, x0]
        n10 = grid[y0, x1]
        n01 = grid[y1, x0]
        n11 = grid[y1, x1]
        val = (n00 * (1 - tx) + n10 * tx) * (1 - ty) + (n01 * (1 - tx) + n11 * tx) * ty
        acc += val * amp
        amp_sum += amp
        amp *= 0.52
    return acc / max(1e-6, amp_sum)


def _height_to_normal_np(height, strength=3.0):
    """Converts a 2D heightfield [0..1] to Tangent-Space OpenGL (+X/+Y/+Z) RGB normal map."""
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * strength
    nx = -gx
    ny = -gy
    nz = np.ones_like(height)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    out = np.empty((height.shape[0], height.shape[1], 3), dtype=np.float32)
    out[:, :, 0] = (nx * inv_len) * 0.5 + 0.5
    out[:, :, 1] = (ny * inv_len) * 0.5 + 0.5
    out[:, :, 2] = (nz * inv_len) * 0.5 + 0.5
    return out


def _height_to_ao_and_curv(height, ao_strength=0.45):
    """Computes local crevice AO and curvature/edge-wear from heightfield gradients."""
    avg = (
        np.roll(height, 1, 0) + np.roll(height, -1, 0) +
        np.roll(height, 1, 1) + np.roll(height, -1, 1) +
        np.roll(np.roll(height, 2, 0), 2, 1) + np.roll(np.roll(height, -2, 0), -2, 1) +
        np.roll(np.roll(height, 2, 0), -2, 1) + np.roll(np.roll(height, -2, 0), 2, 1)
    ) / 8.0
    diff = height - avg
    ao = np.clip(1.0 + np.minimum(0.0, diff) * 6.5 * ao_strength, 0.35, 1.0)
    curv = np.clip(0.5 + diff * 5.0, 0.0, 1.0)
    return ao.astype(np.float32), curv.astype(np.float32)


def _edge_wear_mask(ts, res):
    """Subtle frame-edge wear/grime vignette inside each 512px tile."""
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) / float(res - 1)
    d_edge = np.minimum(np.minimum(xx, 1.0 - xx), np.minimum(yy, 1.0 - yy))
    return _smoothstep(0.09, 0.0, d_edge).astype(np.float32)


def _make_tile_maps(kind, res=512, seed=1):
    """Generates rich procedural base PBR maps for a single 512x512 tile (in linear RGB)."""
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) / float(res)
    n_lo = _fbm_tileable_np(res, 5, octaves=4, seed=seed)
    n_md = _fbm_tileable_np(res, 14, octaves=4, seed=seed + 17)
    n_hi = _fbm_tileable_np(res, 40, octaves=3, seed=seed + 53)
    n_st = _fbm_tileable_np(res, 6, octaves=4, seed=seed + 89, stretch_x=0.35, stretch_y=2.8)
    edge = _edge_wear_mask(res, res)

    alb = np.zeros((res, res, 3), dtype=np.float32)
    h = n_md * 0.5 + n_hi * 0.5
    met = np.zeros((res, res), dtype=np.float32)
    rgh = np.full((res, res), 0.65, dtype=np.float32)
    n_str = 2.8

    def col_lerp(c0, c1, t):
        t = np.clip(t, 0.0, 1.0)[:, :, None]
        return np.array(c0, dtype=np.float32)[None, None, :] * (1.0 - t) + np.array(c1, dtype=np.float32)[None, None, :] * t

    rust_col = np.array([0.21, 0.078, 0.032], dtype=np.float32)
    grime_col = np.array([0.07, 0.065, 0.052], dtype=np.float32)

    if kind == "GALV_STEEL":
        spangle = _fbm_tileable_np(res, 26, octaves=2, seed=seed + 3)
        alb = col_lerp((0.40, 0.42, 0.44), (0.59, 0.61, 0.63), spangle * 0.65 + n_lo * 0.35)
        grime = _smoothstep(0.62, 0.88, n_st) * 0.32
        alb = alb * (1.0 - grime[:, :, None]) + grime_col * grime[:, :, None]
        met = np.full((res, res), 0.86, dtype=np.float32) - grime * 0.45
        rgh = 0.28 + spangle * 0.22 + grime * 0.30
        h = 0.5 + (spangle - 0.5) * 0.25 + (n_hi - 0.5) * 0.18
        n_str = 1.6

    elif kind == "DARK_STEEL":
        alb = col_lerp((0.08, 0.09, 0.10), (0.16, 0.17, 0.185), n_md * 0.6 + n_hi * 0.4)
        wear = np.clip(edge * 0.55 + _smoothstep(0.72, 0.90, n_hi) * 0.25, 0.0, 1.0)
        rust = _smoothstep(0.72, 0.90, n_lo * 0.7 + edge * 0.45) * 0.55
        alb = col_lerp((0.08, 0.09, 0.10), (0.34, 0.36, 0.38), wear * 0.45)
        alb = alb * (1.0 - rust[:, :, None]) + rust_col * rust[:, :, None]
        met = 0.78 - rust * 0.58
        rgh = 0.38 + n_md * 0.22 + rust * 0.35 - wear * 0.14
        h = 0.5 + (n_md - 0.5) * 0.30 + rust * 0.22
        n_str = 2.2

    elif kind == "RUBBER_TIRE":
        tread = np.abs(np.sin((yy * 18.0 + np.abs(xx - 0.5) * 5.0) * math.pi))
        groove = _smoothstep(0.28, 0.42, tread)
        alb = col_lerp((0.025, 0.025, 0.027), (0.055, 0.053, 0.050), groove * 0.6 + n_hi * 0.4)
        dust = (1.0 - groove) * _smoothstep(0.35, 0.80, n_lo) * 0.45
        alb = alb * (1.0 - dust[:, :, None]) + np.array([0.16, 0.14, 0.11]) * dust[:, :, None]
        met = np.zeros((res, res), dtype=np.float32)
        rgh = 0.78 + (1.0 - groove) * 0.14 + n_hi * 0.08
        h = groove * 0.82 + n_hi * 0.18
        n_str = 5.5

    elif kind == "CONCRETE_BLOCK":
        alb = col_lerp((0.28, 0.27, 0.25), (0.43, 0.41, 0.38), n_lo * 0.55 + n_hi * 0.45)
        stain = _smoothstep(0.55, 0.86, n_st) * 0.38
        moss = _smoothstep(0.68, 0.90, n_lo * (1.0 - yy * 0.7)) * 0.22
        alb = alb * (1.0 - stain[:, :, None]) + grime_col * stain[:, :, None]
        alb = alb * (1.0 - moss[:, :, None]) + np.array([0.11, 0.14, 0.06]) * moss[:, :, None]
        rgh = 0.82 + n_hi * 0.14
        h = n_md * 0.45 + n_hi * 0.55
        n_str = 3.8

    elif kind == "DUMPSTER_GREEN" or kind in ("DRUM_RED_RUST", "DRUM_OLIVE", "DRUM_BLUE", "SAFETY_YELLOW"):
        palettes = {
            "DUMPSTER_GREEN": ((0.055, 0.145, 0.068), (0.105, 0.225, 0.115), 0.32, 0.44),
            "DRUM_RED_RUST": ((0.30, 0.052, 0.036), (0.46, 0.095, 0.055), 0.46, 0.44),
            "DRUM_OLIVE": ((0.125, 0.165, 0.072), (0.205, 0.245, 0.115), 0.38, 0.48),
            "DRUM_BLUE": ((0.048, 0.125, 0.305), (0.095, 0.205, 0.435), 0.40, 0.42),
            "SAFETY_YELLOW": ((0.64, 0.44, 0.030), (0.82, 0.60, 0.055), 0.25, 0.36),
        }
        c0, c1, met_base, rgh_base = palettes[kind]
        alb = col_lerp(c0, c1, n_lo * 0.65 + n_md * 0.35)
        streaks = _smoothstep(0.60, 0.90, n_st) * 0.36
        alb = alb * (1.0 - streaks[:, :, None]) + grime_col * streaks[:, :, None]
        rust_amt = 0.56 if kind == "DRUM_RED_RUST" else 0.36
        rust = _smoothstep(0.66, 0.90, n_md * 0.55 + edge * 0.45 + n_st * 0.18) * rust_amt
        alb = alb * (1.0 - rust[:, :, None]) + rust_col * rust[:, :, None]
        if kind == "SAFETY_YELLOW":
            band = _smoothstep(0.16, 0.0, yy) * 0.38
            alb = alb * (1.0 - band[:, :, None]) + grime_col * band[:, :, None]
        met = met_base * (1.0 - rust * 0.6) + _smoothstep(0.75, 0.92, edge) * 0.25
        rgh = rgh_base + streaks * 0.26 + rust * 0.36
        h = 0.55 + (n_md - 0.5) * 0.22 + rust * 0.28
        n_str = 2.6

    elif kind == "TRIAGE_CANVAS":
        wx = np.sin(xx * 96.0 * math.pi) * 0.5 + 0.5
        wy = np.sin(yy * 96.0 * math.pi) * 0.5 + 0.5
        weave = (wx * 0.5 + wy * 0.5)
        alb = col_lerp((0.55, 0.52, 0.47), (0.72, 0.69, 0.63), n_lo * 0.6 + weave * 0.4)
        stain = _smoothstep(0.55, 0.90, n_st) * 0.28 + edge * 0.18
        alb = alb * (1.0 - stain[:, :, None]) + np.array([0.28, 0.24, 0.18]) * stain[:, :, None]
        rgh = 0.72 + weave * 0.10 + stain * 0.14
        h = weave * 0.35 + n_lo * 0.45 + n_hi * 0.20
        n_str = 2.2

    elif kind == "TRIAGE_RED_CROSS":
        alb, h_c, met, rgh, _ = _make_tile_maps("TRIAGE_CANVAS", res=res, seed=seed + 5)
        dx = np.abs(xx - 0.5)
        dy = np.abs(yy - 0.5)
        cross = ((dx < 0.085) & (dy < 0.255)) | ((dy < 0.085) & (dx < 0.255))
        cross_f = cross.astype(np.float32) * (0.85 + 0.15 * n_md)
        alb = alb * (1.0 - cross_f[:, :, None]) + np.array([0.52, 0.055, 0.055]) * cross_f[:, :, None]
        h = h_c + cross_f * 0.08
        n_str = 2.2

    elif kind == "CHAINLINK_MESH":
        p1 = np.abs(np.sin((xx + yy) * 14.0 * math.pi))
        p2 = np.abs(np.sin((xx - yy) * 14.0 * math.pi))
        wire = np.maximum(_smoothstep(0.84, 0.95, p1), _smoothstep(0.84, 0.95, p2))
        alb = col_lerp((0.12, 0.13, 0.135), (0.48, 0.50, 0.52), wire)
        met = wire * 0.85
        rgh = 0.35 * wire + 0.75 * (1.0 - wire)
        h = wire * 0.90 + n_hi * 0.10
        n_str = 4.2

    elif kind == "CAMP_OLIVE":
        rip = np.maximum(_smoothstep(0.88, 0.98, np.abs(np.sin(xx * 24.0 * math.pi))),
                         _smoothstep(0.88, 0.98, np.abs(np.sin(yy * 24.0 * math.pi))))
        alb = col_lerp((0.145, 0.175, 0.115), (0.215, 0.245, 0.165), n_lo * 0.7 + rip * 0.3)
        alb = alb * (1.0 - (edge * 0.25)[:, :, None]) + grime_col * (edge * 0.25)[:, :, None]
        rgh = 0.62 + n_md * 0.18
        h = rip * 0.35 + n_lo * 0.40 + n_hi * 0.25
        n_str = 2.5

    elif kind == "CAMP_RUST":
        alb = col_lerp((0.36, 0.145, 0.055), (0.50, 0.215, 0.085), n_lo * 0.7 + n_hi * 0.3)
        fold = np.sin((xx * 4.0 + n_lo * 1.4) * math.pi) * 0.5 + 0.5
        alb *= (0.86 + fold * 0.20)[:, :, None]
        rgh = 0.58 + n_md * 0.20
        h = fold * 0.55 + n_hi * 0.45
        n_str = 2.8

    elif kind == "LUGGAGE_NAVY":
        wx = np.sin(xx * 64.0 * math.pi) * 0.5 + 0.5
        wy = np.sin(yy * 64.0 * math.pi) * 0.5 + 0.5
        weave = wx * wy
        alb = col_lerp((0.085, 0.115, 0.185), (0.145, 0.185, 0.275), n_lo * 0.6 + weave * 0.4)
        scuff = _smoothstep(0.65, 0.90, n_md * 0.7 + edge * 0.45) * 0.30
        alb = alb * (1.0 - scuff[:, :, None]) + np.array([0.24, 0.23, 0.21]) * scuff[:, :, None]
        rgh = 0.64 + weave * 0.14 + scuff * 0.16
        h = weave * 0.42 + n_hi * 0.30 + n_lo * 0.28
        n_str = 2.6

    elif kind in ("CARDBOARD_KRAFT", "CARDBOARD_BOX"):
        flute = np.sin(xx * 60.0 * math.pi) * 0.5 + 0.5
        alb = col_lerp((0.30, 0.215, 0.135), (0.42, 0.315, 0.205), n_lo * 0.65 + flute * 0.35)
        tape = _smoothstep(0.06, 0.045, np.abs(yy - 0.5)) * 0.68
        alb = alb * (1.0 - tape[:, :, None]) + np.array([0.48, 0.39, 0.24]) * tape[:, :, None]
        stain = _smoothstep(0.62, 0.88, n_st) * 0.28
        alb *= (1.0 - stain * 0.5)[:, :, None]
        rgh = 0.86 * (1.0 - tape) + 0.36 * tape
        h = flute * 0.28 + n_hi * 0.38 + tape * 0.18
        n_str = 2.4

    # ---------------- INTERIOR TILES ----------------
    elif kind in ("OAK_WARM", "WALNUT_DARK"):
        grain = _fbm_tileable_np(res, 10, octaves=4, seed=seed + 11, stretch_x=0.22, stretch_y=3.2)
        rings = np.sin((yy * 14.0 + grain * 4.2) * math.pi) * 0.5 + 0.5
        plank_seam = _smoothstep(0.025, 0.0, np.abs((yy * 4.0) % 1.0 - 0.02))
        if kind == "OAK_WARM":
            alb = col_lerp((0.28, 0.185, 0.105), (0.46, 0.325, 0.195), rings * 0.55 + grain * 0.45)
            rgh = 0.44 + rings * 0.14 + plank_seam * 0.30
        else:
            alb = col_lerp((0.115, 0.072, 0.044), (0.215, 0.142, 0.088), rings * 0.55 + grain * 0.45)
            rgh = 0.48 + rings * 0.15 + plank_seam * 0.28
        alb *= (1.0 - plank_seam * 0.45)[:, :, None]
        h = rings * 0.32 + n_hi * 0.18 - plank_seam * 0.55
        n_str = 2.4

    elif kind == "PAINTED_CREAM":
        alb = col_lerp((0.58, 0.56, 0.50), (0.69, 0.67, 0.61), n_lo * 0.65 + n_hi * 0.35)
        chip = _smoothstep(0.76, 0.90, edge * 0.7 + n_md * 0.45) * 0.45
        alb = alb * (1.0 - chip[:, :, None]) + np.array([0.30, 0.25, 0.19]) * chip[:, :, None]
        rgh = 0.48 + n_md * 0.14 + chip * 0.32
        h = 0.6 + n_hi * 0.15 - chip * 0.35
        n_str = 1.9

    elif kind == "CERAMIC_WHITE":
        alb = col_lerp((0.68, 0.70, 0.69), (0.80, 0.81, 0.79), n_lo * 0.7 + n_hi * 0.3)
        water = _smoothstep(0.68, 0.92, n_st) * 0.20
        alb = alb * (1.0 - water[:, :, None]) + np.array([0.38, 0.36, 0.30]) * water[:, :, None]
        rgh = 0.16 + n_lo * 0.08 + water * 0.35
        h = 0.65 + n_hi * 0.08
        n_str = 1.1

    elif kind == "STAINLESS":
        brush = _fbm_tileable_np(res, 18, octaves=3, seed=seed + 7, stretch_x=0.18, stretch_y=4.0)
        alb = col_lerp((0.50, 0.52, 0.54), (0.66, 0.68, 0.70), brush * 0.7 + n_lo * 0.3)
        met = np.full((res, res), 0.92, dtype=np.float32)
        rgh = 0.22 + brush * 0.18 + n_md * 0.08
        h = brush * 0.35 + 0.5
        n_str = 1.3

    elif kind == "STEEL_SLATE":
        alb = col_lerp((0.20, 0.225, 0.245), (0.31, 0.34, 0.365), n_lo * 0.6 + n_md * 0.4)
        wear = edge * 0.40 + _smoothstep(0.75, 0.92, n_hi) * 0.22
        alb = alb * (1.0 - wear[:, :, None]) + np.array([0.46, 0.48, 0.50]) * wear[:, :, None] * 0.45
        met = np.full((res, res), 0.68, dtype=np.float32)
        rgh = 0.38 + n_md * 0.20 - wear * 0.14
        h = 0.5 + n_hi * 0.22
        n_str = 1.8

    elif kind == "BLACK_IRON":
        alb = col_lerp((0.045, 0.048, 0.052), (0.095, 0.098, 0.105), n_md * 0.5 + n_hi * 0.5)
        met = np.full((res, res), 0.80, dtype=np.float32)
        rgh = 0.42 + n_hi * 0.18
        h = 0.5 + n_hi * 0.28
        n_str = 2.0

    elif kind == "CHALK_SLATE":
        alb = col_lerp((0.055, 0.115, 0.080), (0.095, 0.165, 0.120), n_lo * 0.6 + n_md * 0.4)
        smudge = _smoothstep(0.45, 0.88, _fbm_tileable_np(res, 4, 3, seed + 31, stretch_x=0.45, stretch_y=1.6)) * 0.38
        alb = alb * (1.0 - smudge[:, :, None]) + np.array([0.52, 0.55, 0.50]) * smudge[:, :, None]
        rgh = 0.84 + n_hi * 0.10
        h = 0.5 + n_hi * 0.22
        n_str = 1.8

    elif kind == "FABRIC_CHARCOAL":
        wx = np.sin(xx * 80.0 * math.pi) * 0.5 + 0.5
        wy = np.sin(yy * 80.0 * math.pi) * 0.5 + 0.5
        weave = (wx * 0.5 + wy * 0.5)
        alb = col_lerp((0.12, 0.122, 0.128), (0.205, 0.202, 0.198), weave * 0.5 + n_lo * 0.5)
        rgh = 0.86 + n_hi * 0.10
        h = weave * 0.45 + n_hi * 0.35 + n_lo * 0.20
        n_str = 2.8

    elif kind == "LINEN_CREAM":
        wx = np.sin(xx * 90.0 * math.pi) * 0.5 + 0.5
        wy = np.sin(yy * 90.0 * math.pi) * 0.5 + 0.5
        weave = wx * 0.5 + wy * 0.5
        alb = col_lerp((0.56, 0.54, 0.49), (0.72, 0.70, 0.65), n_lo * 0.65 + weave * 0.35)
        fold = np.sin((xx * 3.0 + yy * 2.0 + n_lo * 1.8) * math.pi) * 0.5 + 0.5
        alb *= (0.86 + fold * 0.16)[:, :, None]
        rgh = 0.84 + n_md * 0.10
        h = fold * 0.55 + weave * 0.25 + n_hi * 0.20
        n_str = 2.6

    elif kind == "BLANKET_SLATE":
        wx = np.sin(xx * 72.0 * math.pi) * 0.5 + 0.5
        wy = np.sin(yy * 72.0 * math.pi) * 0.5 + 0.5
        weave = wx * 0.5 + wy * 0.5
        alb = col_lerp((0.165, 0.205, 0.235), (0.265, 0.315, 0.345), n_lo * 0.6 + weave * 0.4)
        stripe = _smoothstep(0.03, 0.0, np.abs(yy - 0.18)) + _smoothstep(0.03, 0.0, np.abs(yy - 0.24))
        stripe = np.clip(stripe, 0.0, 1.0)
        alb = alb * (1.0 - stripe[:, :, None] * 0.65) + np.array([0.52, 0.48, 0.40]) * (stripe[:, :, None] * 0.65)
        rgh = 0.88 + n_hi * 0.08
        h = weave * 0.45 + n_lo * 0.35 + n_hi * 0.20
        n_str = 2.9

    elif kind == "PHARMACY_TEAL":
        alb = col_lerp((0.125, 0.305, 0.295), (0.195, 0.415, 0.395), n_lo * 0.65 + n_md * 0.35)
        rgh = 0.36 + n_md * 0.16
        h = 0.55 + n_hi * 0.16
        n_str = 1.6

    elif kind == "PAPERS_PRINT":
        alb = col_lerp((0.62, 0.60, 0.55), (0.76, 0.74, 0.68), n_lo * 0.7 + n_hi * 0.3)
        # Simulated printed text lines + header bar
        line_pat = ((np.sin(yy * 56.0 * math.pi) > 0.35) & (xx > 0.12) & (xx < 0.86) & (yy > 0.12) & (yy < 0.78)).astype(np.float32)
        line_mask = line_pat * _smoothstep(0.28, 0.62, n_md)
        header = ((yy > 0.80) & (yy < 0.88) & (xx > 0.12) & (xx < 0.68)).astype(np.float32)
        alb = alb * (1.0 - line_mask[:, :, None] * 0.55) + np.array([0.08, 0.08, 0.09]) * (line_mask[:, :, None] * 0.55)
        alb = alb * (1.0 - header[:, :, None] * 0.75) + np.array([0.45, 0.11, 0.09]) * (header[:, :, None] * 0.75)
        rgh = 0.82 + n_hi * 0.12
        h = 0.5 + n_hi * 0.14 + (edge * 0.1)
        n_str = 1.4

    elif kind == "CORK_PINBOARD":
        pit = _fbm_tileable_np(res, 48, octaves=3, seed=seed + 29)
        alb = col_lerp((0.28, 0.175, 0.095), (0.48, 0.325, 0.185), pit * 0.6 + n_lo * 0.4)
        alb = alb * (1.0 - (edge * 0.28)[:, :, None]) + grime_col * (edge * 0.28)[:, :, None]
        rgh = 0.88 + pit * 0.10
        h = pit * 0.75 + n_hi * 0.25
        n_str = 3.8

    elif kind == "BOTTLE_CAN_RUST":
        # Striped weathered tin-can / olive-amber glass feel for clutter clusters
        rib = np.sin(yy * 28.0 * math.pi) * 0.5 + 0.5
        alb = col_lerp((0.24, 0.26, 0.22), (0.48, 0.46, 0.42), rib * 0.35 + n_lo * 0.65)
        rust = _smoothstep(0.60, 0.86, n_md * 0.65 + edge * 0.45) * 0.58
        alb = alb * (1.0 - rust[:, :, None]) + rust_col * rust[:, :, None]
        met = 0.65 * (1.0 - rust * 0.75)
        rgh = 0.30 + rust * 0.52 + n_hi * 0.10
        h = rib * 0.45 + rust * 0.35 + n_hi * 0.20
        n_str = 3.2

    normal = _height_to_normal_np(h, strength=n_str)
    ao, curv = _height_to_ao_and_curv(h, ao_strength=0.45)
    return (
        np.clip(alb, 0.0, 1.0),
        h.astype(np.float32),
        np.clip(met, 0.0, 1.0).astype(np.float32),
        np.clip(rgh, 0.08, 0.98).astype(np.float32),
        (ao, curv),
    )


def _bake_atlas(tiles_dict, prefix, out_dir=ATLAS_DIR, res=2048, samples=8):
    """
    Assembles a 4x4 2048x2048 PBR texture atlas and passes it through Cycles CPU
    AO + Emit verification bake on a flat quad mesh so Blender color-manages and
    normalizes the exact Unity URP outputs:
      - <prefix>_Albedo.png   (sRGB)
      - <prefix>_Normal.png   (Non-Color)
      - <prefix>_MaskMap.png  (Linear RGBA: R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness)
    """
    tile_res = res // GRID_N
    alb_lin = np.zeros((res, res, 3), dtype=np.float32)
    norm_rgb = np.zeros((res, res, 3), dtype=np.float32)
    met_map = np.zeros((res, res), dtype=np.float32)
    ao_map = np.ones((res, res), dtype=np.float32)
    curv_map = np.full((res, res), 0.5, dtype=np.float32)
    rgh_map = np.full((res, res), 0.6, dtype=np.float32)

    for idx, (tname, (col, row)) in enumerate(tiles_dict.items()):
        t_alb, t_h, t_met, t_rgh, (t_ao, t_curv) = _make_tile_maps(tname, res=tile_res, seed=101 + idx * 37)
        t_nrm = _height_to_normal_np(t_h, strength=2.9)
        y0, y1 = row * tile_res, (row + 1) * tile_res
        x0, x1 = col * tile_res, (col + 1) * tile_res
        alb_lin[y0:y1, x0:x1] = t_alb
        norm_rgb[y0:y1, x0:x1] = t_nrm
        met_map[y0:y1, x0:x1] = t_met
        ao_map[y0:y1, x0:x1] = t_ao
        curv_map[y0:y1, x0:x1] = t_curv
        rgh_map[y0:y1, x0:x1] = t_rgh

    # Subtle Cycles CPU AO bake pass over a 4x4 grooved relief board to add genuine raytraced crevice shading
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = False

    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=4, y_segments=4, size=2.0)
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        for loop in f.loops:
            co = loop.vert.co
            loop[uv].uv = ((co.x + 2.0) * 0.25, (co.y + 2.0) * 0.25)
    mesh = bpy.data.meshes.new("_BakeBoard")
    bm.to_mesh(mesh)
    bm.free()
    board = bpy.data.objects.new("_BakeBoard", mesh)
    scene.collection.objects.link(board)

    # Raised 0.015m seam dividers between atlas cells for authentic Cycles raytraced border AO
    div_objs = []
    for k in range(GRID_N + 1):
        pos = -2.0 + k * 1.0
        for horiz in (True, False):
            dbm = bmesh.new()
            bmesh.ops.create_cube(dbm, size=1.0)
            sz = Vector((4.04, 0.028, 0.04)) if horiz else Vector((0.028, 4.04, 0.04))
            bmesh.ops.scale(dbm, vec=sz, verts=dbm.verts)
            bmesh.ops.bevel(dbm, geom=list(dbm.edges), offset=0.006, segments=1, profile=0.5, affect="EDGES", clamp_overlap=True)
            dm = bpy.data.meshes.new(f"_Div_{k}_{horiz}")
            dbm.to_mesh(dm)
            dbm.free()
            do = bpy.data.objects.new(f"_Div_{k}_{horiz}", dm)
            do.location = Vector((0.0, pos, 0.02)) if horiz else Vector((pos, 0.0, 0.02))
            scene.collection.objects.link(do)
            div_objs.append(do)

    bake_img = bpy.data.images.new("_CyclesAO", width=1024, height=1024, alpha=False)
    bake_img.colorspace_settings.name = "Non-Color"
    mat = bpy.data.materials.new("_BakeBoardMat")
    mat.use_nodes = True
    nt = mat.node_tree
    tnode = nt.nodes.new("ShaderNodeTexImage")
    tnode.image = bake_img
    nt.nodes.active = tnode
    board.data.materials.append(mat)

    bpy.ops.object.select_all(action="DESELECT")
    board.select_set(True)
    bpy.context.view_layer.objects.active = board
    scene.render.bake.margin = 4
    scene.render.bake.use_clear = True
    scene.render.bake.use_selected_to_active = False
    bpy.ops.object.bake(type="AO")
    ao_1k = _read_image_rgba(bake_img, 1024)[:, :, 0]
    bpy.data.images.remove(bake_img)

    # Upsample Cycles 1K AO smoothly to 2K and multiply into AO map (gives crisp border occlusion)
    ao_cycles_2k = np.repeat(np.repeat(ao_1k, 2, axis=0), 2, axis=1)
    ao_final = np.clip(ao_map * (0.72 + 0.28 * ao_cycles_2k), 0.25, 1.0)
    # Bake subtle AO into Albedo for strong grounded readability in previews & distant mip levels
    alb_baked_srgb = _linear_to_srgb_np(alb_lin * (0.80 + 0.20 * ao_final)[:, :, None])

    os.makedirs(out_dir, exist_ok=True)
    alb_path = os.path.join(out_dir, f"{prefix}_Albedo.png")
    nrm_path = os.path.join(out_dir, f"{prefix}_Normal.png")
    msk_path = os.path.join(out_dir, f"{prefix}_MaskMap.png")

    alb_rgba = np.ones((res, res, 4), dtype=np.float32)
    alb_rgba[:, :, :3] = alb_baked_srgb
    _save_rgba_png(alb_rgba, alb_path, colorspace="sRGB", alpha=False)

    nrm_rgba = np.ones((res, res, 4), dtype=np.float32)
    nrm_rgba[:, :, :3] = np.clip(norm_rgb, 0.0, 1.0)
    _save_rgba_png(nrm_rgba, nrm_path, colorspace="Non-Color", alpha=False)

    msk_rgba = np.ones((res, res, 4), dtype=np.float32)
    msk_rgba[:, :, 0] = met_map
    msk_rgba[:, :, 1] = ao_final
    msk_rgba[:, :, 2] = curv_map
    msk_rgba[:, :, 3] = np.clip(1.0 - rgh_map, 0.02, 0.98)
    _save_rgba_png(msk_rgba, msk_path, colorspace="Non-Color", alpha=True)

    print(f"[PROP BAKER v4] Baked 2K atlas -> {alb_path}, {nrm_path}, {msk_path}")
    return alb_path, nrm_path, msk_path


def bake_all_prop_atlases(out_dir=ATLAS_DIR, res=2048):
    ext = _bake_atlas(EXT_TILES, "T_Props_Ext_V4", out_dir=out_dir, res=res, samples=8)
    int_ = _bake_atlas(INT_TILES, "T_Props_Int_V4", out_dir=out_dir, res=res, samples=8)
    return ext, int_


# ---------------------------------------------------------------------------
# Look-Dev Material Wiring & Cycles Studio Showcase Renderer (Pure NumPy!)
# ---------------------------------------------------------------------------

def _wire_pbr_atlas_mat(mat, alb_path, nrm_path, msk_path):
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    if os.path.exists(alb_path):
        t_alb = nt.nodes.new("ShaderNodeTexImage")
        t_alb.image = bpy.data.images.load(os.path.abspath(alb_path), check_existing=True)
        t_alb.image.colorspace_settings.name = "sRGB"
        nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

    if os.path.exists(msk_path):
        t_msk = nt.nodes.new("ShaderNodeTexImage")
        t_msk.image = bpy.data.images.load(os.path.abspath(msk_path), check_existing=True)
        t_msk.image.colorspace_settings.name = "Non-Color"
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t_msk.outputs["Color"], sep.inputs["Color"])
        nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])
        inv = nt.nodes.new("ShaderNodeMath")
        inv.operation = "SUBTRACT"
        inv.inputs[0].default_value = 1.0
        nt.links.new(t_msk.outputs["Alpha"], inv.inputs[1])
        nt.links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])

    if os.path.exists(nrm_path):
        t_nrm = nt.nodes.new("ShaderNodeTexImage")
        t_nrm.image = bpy.data.images.load(os.path.abspath(nrm_path), check_existing=True)
        t_nrm.image.colorspace_settings.name = "Non-Color"
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = 1.0
        nt.links.new(t_nrm.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])


def wire_lookdev_materials(atlas_dir=ATLAS_DIR):
    """Wires realistic Cycles materials for look-dev rendering (both v4 atlases + existing ZSE mats)."""
    tex_root = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures")

    def set_bsdf(mat, rgba, met=0.0, rgh=0.65, emit=None, emit_str=0.0, alpha=1.0):
        mat.use_nodes = True
        nt = mat.node_tree
        nt.nodes.clear()
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Metallic"].default_value = met
        bsdf.inputs["Roughness"].default_value = rgh
        if "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = alpha
        if emit is not None and emit_str > 0.0 and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = emit
            bsdf.inputs["Emission Strength"].default_value = emit_str
        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    def try_img(mat, rel_path, met=0.0, rgh=0.65):
        full = os.path.join(tex_root, rel_path)
        if not os.path.exists(full):
            return False
        mat.use_nodes = True
        nt = mat.node_tree
        nt.nodes.clear()
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
        ti = nt.nodes.new("ShaderNodeTexImage")
        ti.image = bpy.data.images.load(os.path.abspath(full), check_existing=True)
        ti.image.colorspace_settings.name = "sRGB"
        nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])
        bsdf.inputs["Metallic"].default_value = met
        bsdf.inputs["Roughness"].default_value = rgh
        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        return True

    presets = {
        "Mat_MetalDark": ((0.11, 0.12, 0.13, 1.0), 0.80, 0.40, None, 0.0, 1.0),
        "Mat_Trim_Zinc": ((0.52, 0.54, 0.56, 1.0), 0.88, 0.34, None, 0.0, 1.0),
        "Mat_Trim_WarmWood": ((0.38, 0.25, 0.14, 1.0), 0.0, 0.58, None, 0.0, 1.0),
        "Mat_Trim_WhitePVC": ((0.76, 0.75, 0.72, 1.0), 0.0, 0.40, None, 0.0, 1.0),
        "Mat_WindowDark": ((0.18, 0.25, 0.30, 1.0), 0.72, 0.06, None, 0.0, 0.65),
        "Mat_VehicleGlass_Dark": ((0.08, 0.11, 0.14, 1.0), 0.10, 0.09, None, 0.0, 0.42),
        "Mat_QuarantineYellow": ((0.74, 0.54, 0.06, 1.0), 0.18, 0.38, None, 0.0, 1.0),
        "Mat_RubberDark": ((0.04, 0.04, 0.045, 1.0), 0.0, 0.82, None, 0.0, 1.0),
        "Mat_AmberEmissive": ((0.95, 0.55, 0.08, 1.0), 0.0, 0.25, (1.0, 0.55, 0.08, 1.0), 4.0, 1.0),
        "Mat_LampEmissive": ((0.96, 0.92, 0.80, 1.0), 0.0, 0.25, (1.0, 0.93, 0.78, 1.0), 3.2, 1.0),
        "Mat_EmissiveRedCross": ((0.72, 0.08, 0.07, 1.0), 0.0, 0.35, (0.9, 0.1, 0.08, 1.0), 0.8, 1.0),
        "Mat_Concrete": ((0.38, 0.37, 0.35, 1.0), 0.0, 0.84, None, 0.0, 1.0),
        "Mat_SidewalkConcrete": ((0.42, 0.41, 0.39, 1.0), 0.0, 0.86, None, 0.0, 1.0),
        "Mat_PrecastConcrete_Box": ((0.36, 0.35, 0.33, 1.0), 0.0, 0.86, None, 0.0, 1.0),
        "Mat_TrashBox_DoorWood": ((0.29, 0.21, 0.13, 1.0), 0.0, 0.76, None, 0.0, 1.0),
        "Mat_ShedDoorWood": ((0.34, 0.24, 0.14, 1.0), 0.0, 0.74, None, 0.0, 1.0),
        "Mat_WoodWeathered": ((0.26, 0.19, 0.13, 1.0), 0.0, 0.78, None, 0.0, 1.0),
        "Mat_Wood_PaintedDoor": ((0.54, 0.52, 0.47, 1.0), 0.0, 0.48, None, 0.0, 1.0),
        "Mat_RoofSlate": ((0.14, 0.15, 0.17, 1.0), 0.05, 0.72, None, 0.0, 1.0),
        "Mat_Hedge": ((0.11, 0.17, 0.08, 1.0), 0.0, 0.86, None, 0.0, 1.0),
        "Mat_Furn_MutedWood": ((0.34, 0.24, 0.14, 1.0), 0.0, 0.56, None, 0.0, 1.0),
        "Mat_Furn_MutedFabric": ((0.22, 0.23, 0.25, 1.0), 0.0, 0.88, None, 0.0, 1.0),
        "Mat_Furn_SteelGrey": ((0.26, 0.29, 0.32, 1.0), 0.65, 0.40, None, 0.0, 1.0),
        "Mat_Furn_Cardboard": ((0.38, 0.29, 0.18, 1.0), 0.0, 0.88, None, 0.0, 1.0),
        "Mat_Furn_Chalkboard": ((0.06, 0.14, 0.095, 1.0), 0.0, 0.82, None, 0.0, 1.0),
        "Mat_Interior_FloorConcrete": ((0.36, 0.36, 0.35, 1.0), 0.0, 0.62, None, 0.0, 1.0),
        "Mat_SoilDark": ((0.11, 0.08, 0.055, 1.0), 0.0, 0.94, None, 0.0, 1.0),
        "Mat_ContainerRust": ((0.24, 0.12, 0.08, 1.0), 0.40, 0.65, None, 0.0, 1.0),
        "Mat_Sandbag": ((0.40, 0.34, 0.24, 1.0), 0.0, 0.90, None, 0.0, 1.0),
        "Mat_Plaster": ((0.64, 0.61, 0.56, 1.0), 0.0, 0.78, None, 0.0, 1.0),
        "Mat_AutumnFoliageRust": ((0.36, 0.17, 0.08, 1.0), 0.0, 0.82, None, 0.0, 1.0),
        "Mat_AutumnFoliageOchre": ((0.46, 0.31, 0.10, 1.0), 0.0, 0.82, None, 0.0, 1.0),
        "Mat_ClinkerBrick": ((0.34, 0.15, 0.11, 1.0), 0.0, 0.78, None, 0.0, 1.0),
    }

    for mat in bpy.data.materials:
        mn = mat.name
        if mn == "Mat_Props_Ext_V4":
            _wire_pbr_atlas_mat(
                mat,
                os.path.join(atlas_dir, "T_Props_Ext_V4_Albedo.png"),
                os.path.join(atlas_dir, "T_Props_Ext_V4_Normal.png"),
                os.path.join(atlas_dir, "T_Props_Ext_V4_MaskMap.png"),
            )
        elif mn == "Mat_Props_Int_V4":
            _wire_pbr_atlas_mat(
                mat,
                os.path.join(atlas_dir, "T_Props_Int_V4_Albedo.png"),
                os.path.join(atlas_dir, "T_Props_Int_V4_Normal.png"),
                os.path.join(atlas_dir, "T_Props_Int_V4_MaskMap.png"),
            )
        elif mn == "Mat_StreetSigns_DE_Atlas":
            if not try_img(mat, "T_StreetSigns_DE_Atlas_Albedo.png", 0.15, 0.38):
                set_bsdf(mat, (0.72, 0.65, 0.15, 1.0), 0.15, 0.38)
        elif mn == "Mat_WoodWeathered":
            if not try_img(mat, "T_WoodWeathered_Albedo.png", 0.0, 0.78):
                set_bsdf(mat, *presets[mn])
        elif mn == "Mat_ClinkerBrick":
            if not try_img(mat, "T_ClinkerBrick_Albedo.png", 0.0, 0.78):
                set_bsdf(mat, *presets[mn])
        elif mn == "Mat_Hedge":
            if not try_img(mat, "T_Hedge_Albedo.png", 0.0, 0.86):
                set_bsdf(mat, *presets[mn])
        elif mn in presets:
            set_bsdf(mat, *presets[mn])


def _compute_bounds(objs):
    mn = Vector((1e9, 1e9, 1e9))
    mx = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        if o is None or o.type != "MESH":
            continue
        mw = o.matrix_world
        for v in o.data.vertices:
            wp = mw @ v.co
            mn.x, mn.y, mn.z = min(mn.x, wp.x), min(mn.y, wp.y), min(mn.z, wp.z)
            mx.x, mx.y, mx.z = max(mx.x, wp.x), max(mx.y, wp.y), max(mx.z, wp.z)
    if mn.x > 1e8:
        return Vector((-0.5, -0.5, 0.0)), Vector((0.5, 0.5, 1.0))
    return mn, mx


def render_lookdev_sheet(items, out_path, cols=4, cell_w=560, cell_h=380, samples=22, atlas_dir=ATLAS_DIR):
    """
    Renders a crisp Cycles CPU studio contact sheet from a list of dicts:
      {"fbx": path, "label": name, "yaw_deg": 35, "pitch_deg": 24, "elevated_floor": True/False}
    Pure Blender 5.0 + NumPy (zero PIL).
    """
    n = len(items)
    rows = (n + cols - 1) // cols
    sheet_w = cols * cell_w
    sheet_h = rows * cell_h
    sheet = np.full((sheet_h, sheet_w, 4), 0.14, dtype=np.float32)
    sheet[:, :, 3] = 1.0
    tmp_cell = os.path.join(REPO_ROOT, "Temp", "_tmp_prop_cell.png")
    os.makedirs(os.path.dirname(tmp_cell), exist_ok=True)

    for idx, item in enumerate(items):
        fbx_path = item["fbx"]
        if not os.path.exists(fbx_path):
            print(f"[LOOKDEV] Missing {fbx_path}, skipping cell {idx}")
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=os.path.abspath(fbx_path))
        meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
        if not meshes:
            continue
        wire_lookdev_materials(atlas_dir=atlas_dir)

        mn, mx = _compute_bounds(meshes)
        center = (mn + mx) * 0.5
        ext = mx - mn
        radius = max(0.35, ext.length * 0.5)

        scene = bpy.context.scene
        scene.render.engine = "CYCLES"
        scene.cycles.device = "CPU"
        scene.cycles.samples = samples
        scene.cycles.use_denoising = True
        scene.render.resolution_x = cell_w
        scene.render.resolution_y = cell_h
        scene.render.resolution_percentage = 100
        scene.render.image_settings.file_format = "PNG"
        scene.render.image_settings.color_mode = "RGBA"
        scene.view_settings.view_transform = "AgX"
        scene.view_settings.look = "AgX - Medium High Contrast"

        world = bpy.data.worlds.new("_PropLookdevWorld")
        world.use_nodes = True
        bg = world.node_tree.nodes.get("Background")
        if bg:
            bg.inputs["Color"].default_value = (0.20, 0.22, 0.25, 1.0)
            bg.inputs["Strength"].default_value = 0.72
        scene.world = world

        # Ground plane at min_z (or below for ceiling lamps) for crisp contact shadows
        floor_z = mn.z - (0.35 if item.get("suspend", False) else 0.0)
        bm = bmesh.new()
        bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=radius * 8.0)
        fm = bpy.data.meshes.new("_StudioFloor")
        bm.to_mesh(fm)
        bm.free()
        floor = bpy.data.objects.new("_StudioFloor", fm)
        floor.location = Vector((center.x, center.y, floor_z))
        scene.collection.objects.link(floor)
        fmat = bpy.data.materials.new("_StudioFloorMat")
        fmat.use_nodes = True
        fbsdf = fmat.node_tree.nodes.get("Principled BSDF")
        if fbsdf:
            fbsdf.inputs["Base Color"].default_value = (0.24, 0.25, 0.27, 1.0)
            fbsdf.inputs["Roughness"].default_value = 0.78
        floor.data.materials.append(fmat)

        # Warm late-autumn softbox key + cool overcast fill + crisp rim
        e_scale = (radius * 2.6) ** 2
        for lname, loff, emul, smul, col in [
            ("Key", (-2.1, -2.3, 2.4), 52.0, 2.0, (1.0, 0.94, 0.86)),
            ("Fill", (2.4, -1.6, 1.3), 24.0, 2.8, (0.76, 0.86, 1.0)),
            ("Rim", (0.6, 2.4, 2.2), 40.0, 1.6, (0.90, 0.93, 1.0)),
        ]:
            ld = bpy.data.lights.new(lname, type="AREA")
            ld.energy = emul * e_scale
            ld.size = radius * smul
            ld.color = col
            lo = bpy.data.objects.new(lname, ld)
            scene.collection.objects.link(lo)
            lo.location = center + Vector(loff) * radius
            lo.rotation_euler = (center - lo.location).to_track_quat("-Z", "Y").to_euler()

        # Frame prop cleanly from front (-Y -> Unity +Z) + yaw/pitch
        yaw = math.radians(item.get("yaw_deg", 32.0))
        pitch = math.radians(item.get("pitch_deg", 22.0))
        cam_data = bpy.data.cameras.new("_Cam")
        cam_data.lens = 50.0
        cam_data.clip_start = 0.02
        cam_data.clip_end = 100.0
        cam_obj = bpy.data.objects.new("_Cam", cam_data)
        scene.collection.objects.link(cam_obj)
        scene.camera = cam_obj

        dist = radius * item.get("dist_mul", 3.15)
        dir_v = Vector((
            math.sin(yaw) * math.cos(pitch),
            -math.cos(yaw) * math.cos(pitch),
            math.sin(pitch),
        ))
        cam_obj.location = center + dir_v * dist
        cam_obj.rotation_euler = (center - cam_obj.location).to_track_quat("-Z", "Y").to_euler()

        scene.render.filepath = tmp_cell
        bpy.ops.render.render(write_still=True)

        img = bpy.data.images.load(tmp_cell, check_existing=False)
        try:
            buf = np.empty(cell_w * cell_h * 4, dtype=np.float32)
            img.pixels.foreach_get(buf)
            cell = buf.reshape((cell_h, cell_w, 4)).copy()
        finally:
            bpy.data.images.remove(img)

        # Draw crisp 2px border
        cell[:2, :, :3] = 0.06
        cell[-2:, :, :3] = 0.06
        cell[:, :2, :3] = 0.06
        cell[:, -2:, :3] = 0.06

        r = idx // cols
        c = idx % cols
        # Image row 0 in Blender pixels is bottom; place idx=0 in top-left!
        y_top = sheet_h - (r + 1) * cell_h
        x_left = c * cell_w
        sheet[y_top:y_top + cell_h, x_left:x_left + cell_w] = cell
        print(f"[LOOKDEV] Rendered cell {idx + 1}/{n}: {item.get('label', os.path.basename(fbx_path))}")

    if os.path.exists(tmp_cell):
        try:
            os.remove(tmp_cell)
        except Exception:
            pass

    _save_rgba_png(sheet, out_path, colorspace="sRGB", alpha=False)
    print(f"[LOOKDEV] Saved contact sheet -> {out_path} ({sheet_w}x{sheet_h})")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--bake-all", action="store_true")
    parser.add_argument("--res", type=int, default=2048)
    args, _ = parser.parse_known_args(argv)
    if args.bake_all or not argv:
        bake_all_prop_atlases(ATLAS_DIR, res=args.res)


if __name__ == "__main__":
    main()
