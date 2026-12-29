"""
ZSE Map-Pipeline v5 — Cycles 2K World-Dressing Prop Atlas Baker & Studio Look-Dev Renderer
==========================================================================================
Strictly EXPORT-FREE (0 FBX exports). Pure Blender 5.0 + NumPy (zero PIL).

Bakes three compact 4x4 (2048x2048, 512px per tile) Cycles PBR trim/detail atlases into:
  Assets/_Project/Art/Textures/V5/Props/
    - T_Props_Dressing_Int_V5_{Albedo,Normal,MaskMap}.png
    - T_Props_Dressing_Ext_V5_{Albedo,Normal,MaskMap}.png
    - T_Props_Nature_V5_{Albedo,Normal,MaskMap}.png

Channel packing:
  - *_Albedo.png   (sRGB)
  - *_Normal.png   (Non-Color, Tangent-Space OpenGL +X/+Y/+Z)
  - *_MaskMap.png  (Linear RGBA: R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness)

Also provides:
  - INT_V5_TILES / EXT_V5_TILES / NATURE_V5_TILES lookup dictionaries
  - MAT_INT_V5 / MAT_EXT_V5 / MAT_NATURE_V5 material constants
  - tile_uv_rect(), apply_box_atlas_uv(), apply_face_fit_atlas_uv()
  - wire_lookdev_materials_v5(): wires all 3 V5 atlases + calls prop_v4_baker shared mats
  - render_lookdev_sheet_v5(): Cycles CPU AgX contact sheet with pure-NumPy 5x7 bitmap labels

Standalone CLI (bake all three 2K atlases):
  blender --background --python Tools/Blender/prop_v5_baker.py -- --bake-all
"""

import argparse
import math
import os
import sys
import bpy
import bmesh
import numpy as np
from mathutils import Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
ATLAS_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "V5", "Props")

GRID_N = 4
UV_PAD = 0.018  # Inset inside each 0.25x0.25 tile to eliminate mip bleeding

MAT_INT_V5 = "Mat_Props_Dressing_Int_V5"
MAT_EXT_V5 = "Mat_Props_Dressing_Ext_V5"
MAT_NATURE_V5 = "Mat_Props_Nature_V5"

PREFIX_INT_V5 = "T_Props_Dressing_Int_V5"
PREFIX_EXT_V5 = "T_Props_Dressing_Ext_V5"
PREFIX_NATURE_V5 = "T_Props_Nature_V5"

# (col, row) with row=0 bottom (V=0.00..0.25), row=3 top (V=0.75..1.00)
INT_V5_TILES = {
    "OAK_LIGHT": (0, 0),
    "WALNUT_VENEER": (1, 0),
    "WHITE_APPLIANCE": (2, 0),
    "PORCELAIN_CERAMIC": (3, 0),
    "CHROME_STEEL": (0, 1),
    "TV_SCREEN_CRACKED": (1, 1),
    "UPHOLSTERY_TAUPE": (2, 1),
    "UPHOLSTERY_NAVY": (3, 1),
    "RUG_WOVEN_RUST": (0, 2),
    "CURTAIN_LINEN_WORN": (1, 2),
    "BOOK_SPINES_MIX": (2, 2),
    "TOOL_RED_METAL": (3, 2),
    "RADIATOR_ENAMEL": (0, 3),
    "MIRROR_GLASS": (1, 3),
    "ART_FRAME_CANVAS": (2, 3),
    "DARK_PLASTIC_MATTE": (3, 3),
}

EXT_V5_TILES = {
    "GALV_WEATHERED": (0, 0),
    "CAST_IRON_DARK": (1, 0),
    "HYDRANT_SIGNAL_RED": (2, 0),
    "SAFETY_ORANGE_STRIPE": (3, 0),
    "GRIT_BIN_YELLOW": (0, 1),
    "GLASS_BANK_GREEN": (1, 1),
    "GLASS_BANK_BROWN": (2, 1),
    "POSTER_LITFASS_FADED": (3, 1),
    "FORKLIFT_AMBER": (0, 2),
    "WOOD_SPOOL_RAW": (1, 2),
    "TARP_CANVAS_FADED": (2, 2),
    "TRASH_BAG_BLACK": (3, 2),
    "TERRACOTTA_CLAY": (0, 3),
    "GARDEN_GREEN_PVC": (1, 3),
    "CLINIC_MED_WHITE": (2, 3),
    "DB_RAIL_SLATE": (3, 3),
}

NATURE_V5_TILES = {
    "BOULDER_GRANITE_MOSS": (0, 0),
    "BOULDER_SLATE_LICHEN": (1, 0),
    "BARK_FALLEN_OAK": (2, 0),
    "WOOD_HEART_CUT": (3, 0),
    "MOSS_THICK_AUTUMN": (0, 1),
    "TIMBER_PAVILION": (1, 1),
    "SHINGLE_CEDAR_WORN": (2, 1),
    "SANDBOX_SAND_DAMP": (3, 1),
    "BRICK_GRILL_SOOT": (0, 2),
    "PLAYGROUND_RED": (1, 2),
    "PLAYGROUND_BLUE": (2, 2),
    "GOAL_NET_FRAYED": (3, 2),
    "SANDBAG_BURLAP": (0, 3),
    "QUARANTINE_SIGN_RUST": (1, 3),
    "CHARRED_ASH_COALS": (2, 3),
    "SOIL_MULCH_DARK": (3, 3),
}


# ---------------------------------------------------------------------------
# Shared UV Projection Helpers
# ---------------------------------------------------------------------------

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
            # Gentle scale centering clamped inside the tile so zero mip bleeding can occur
            if scale != 1.0 and scale > 0.0:
                s = 0.5 + (s - 0.5) * max(0.35, min(1.0, scale))
                t = 0.5 + (t - 0.5) * max(0.35, min(1.0, scale))
            sc = max(0.0, min(1.0, s))
            tc = max(0.0, min(1.0, t))
            loop[uv].uv = (u0 + sc * du, v0 + tc * dv)

    bm.to_mesh(mesh)
    bm.free()


def apply_face_fit_atlas_uv(obj, tiles_dict, tile_name, axis="Y", flip_x=False, pad=UV_PAD):
    """Fits a planar graphic tile 0..1 across obj bounds (posters, TV screens, rugs, signs, art)."""
    u0, v0, u1, v1 = tile_uv_rect(tiles_dict, tile_name, pad=pad)
    du, dv = u1 - u0, v1 - v0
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
# Pure-NumPy Image, Noise & Procedural Pattern Helpers
# ---------------------------------------------------------------------------

def _read_image_rgba(img, size):
    buf = np.empty(size * size * 4, dtype=np.float32)
    img.pixels.foreach_get(buf)
    return buf.reshape((size, size, 4)).copy()


def _save_rgba_png(arr, out_path, colorspace="sRGB", alpha=False):
    h, w, _ = arr.shape
    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    img = bpy.data.images.new("_TmpPropV5Save", width=w, height=h, alpha=alpha)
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
    e0 = np.asarray(edge0, dtype=np.float32)
    e1 = np.asarray(edge1, dtype=np.float32)
    xx = np.asarray(x, dtype=np.float32)
    diff = e1 - e0
    safe_diff = np.where(np.abs(diff) < 1e-6, np.where(diff < 0.0, -1e-6, 1e-6), diff)
    t = np.clip((xx - e0) / safe_diff, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _col_lerp(c0, c1, t):
    tt = np.clip(np.asarray(t, dtype=np.float32), 0.0, 1.0)
    if tt.ndim == 2:
        tt = tt[:, :, None]
    a = np.asarray(c0, dtype=np.float32)[None, None, :]
    b = np.asarray(c1, dtype=np.float32)[None, None, :]
    return a * (1.0 - tt) + b * tt


def _blend_col(base, color, mask):
    m = np.clip(np.asarray(mask, dtype=np.float32), 0.0, 1.0)
    if m.ndim == 2:
        m = m[:, :, None]
    c = np.asarray(color, dtype=np.float32)[None, None, :]
    return base * (1.0 - m) + c * m


def _fbm_tileable_np(res, base_freq, octaves=4, seed=42, stretch_x=1.0, stretch_y=1.0):
    """Fast deterministic periodic 2D value-noise FBM in pure NumPy (zero seams)."""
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
        val = (n00 * (1.0 - tx) + n10 * tx) * (1.0 - ty) + (n01 * (1.0 - tx) + n11 * tx) * ty
        acc += val * amp
        amp_sum += amp
        amp *= 0.52
    return acc / max(1e-6, amp_sum)


def _ridged_tileable_np(res, base_freq, octaves=4, seed=99):
    """Periodic ridged multifractal noise [0..1] where 1.0 forms sharp fracture ridges/cracks."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((res, res), dtype=np.float32)
    amp = 0.5
    amp_sum = 0.0
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) / float(res)
    for o in range(octaves):
        f = max(2, int(round(base_freq * (2 ** o))))
        grid = rng.random((f, f), dtype=np.float32)
        ux = xx * f
        uy = yy * f
        x0 = np.floor(ux).astype(np.int32) % f
        y0 = np.floor(uy).astype(np.int32) % f
        x1 = (x0 + 1) % f
        y1 = (y0 + 1) % f
        tx = ux - np.floor(ux)
        ty = uy - np.floor(uy)
        tx = tx * tx * (3.0 - 2.0 * tx)
        ty = ty * ty * (3.0 - 2.0 * ty)
        val = (
            (grid[y0, x0] * (1.0 - tx) + grid[y0, x1] * tx) * (1.0 - ty)
            + (grid[y1, x0] * (1.0 - tx) + grid[y1, x1] * tx) * ty
        )
        ridge = 1.0 - np.abs(val * 2.0 - 1.0)
        acc += (ridge * ridge) * amp
        amp_sum += amp
        amp *= 0.52
    return acc / max(1e-6, amp_sum)


def _cell_voronoi_np(res, cells_n, seed=7, jitter=0.82):
    """Fast tiled Voronoi (F1 dist, F2-F1 edge, cell hash ID) using vectorized 3x3 wrap search."""
    rng = np.random.default_rng(seed)
    pts_x = (np.arange(cells_n, dtype=np.float32)[None, :] + 0.5 + (rng.random((cells_n, cells_n)) - 0.5) * jitter) % cells_n
    pts_y = (np.arange(cells_n, dtype=np.float32)[:, None] + 0.5 + (rng.random((cells_n, cells_n)) - 0.5) * jitter) % cells_n
    cid = rng.random((cells_n, cells_n), dtype=np.float32)

    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) * (cells_n / float(res))
    ix = np.floor(xx).astype(np.int32) % cells_n
    iy = np.floor(yy).astype(np.int32) % cells_n

    f1 = np.full((res, res), 10.0, dtype=np.float32)
    f2 = np.full((res, res), 10.0, dtype=np.float32)
    best_id = np.zeros((res, res), dtype=np.float32)

    for dy in (-1, 0, 1):
        ny = (iy + dy) % cells_n
        for dx in (-1, 0, 1):
            nx = (ix + dx) % cells_n
            px = pts_x[ny, nx]
            py = pts_y[ny, nx]
            ddx = xx - px
            ddy = yy - py
            ddx = ddx - np.round(ddx / cells_n) * cells_n
            ddy = ddy - np.round(ddy / cells_n) * cells_n
            dist = np.sqrt(ddx * ddx + ddy * ddy)
            m1 = dist < f1
            m2 = (~m1) & (dist < f2)
            f2 = np.where(m1, f1, np.where(m2, dist, f2))
            f1 = np.where(m1, dist, f1)
            best_id = np.where(m1, cid[ny, nx], best_id)
    return f1, f2 - f1, best_id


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


def _height_to_ao_and_curv(height, ao_strength=0.48):
    """Computes local crevice AO and curvature/edge-wear from multi-radius heightfield differences."""
    avg1 = (
        np.roll(height, 1, 0) + np.roll(height, -1, 0)
        + np.roll(height, 1, 1) + np.roll(height, -1, 1)
    ) * 0.25
    avg2 = (
        np.roll(np.roll(height, 2, 0), 2, 1) + np.roll(np.roll(height, -2, 0), -2, 1)
        + np.roll(np.roll(height, 2, 0), -2, 1) + np.roll(np.roll(height, -2, 0), 2, 1)
    ) * 0.25
    avg3 = (
        np.roll(height, 4, 0) + np.roll(height, -4, 0)
        + np.roll(height, 4, 1) + np.roll(height, -4, 1)
    ) * 0.25
    diff = height - (avg1 * 0.40 + avg2 * 0.35 + avg3 * 0.25)
    ao = np.clip(1.0 + np.minimum(0.0, diff) * 6.8 * ao_strength, 0.32, 1.0)
    curv = np.clip(0.5 + diff * 5.2, 0.0, 1.0)
    return ao.astype(np.float32), curv.astype(np.float32)


def _edge_wear_mask(res, width=0.095):
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) / float(res - 1)
    d_edge = np.minimum(np.minimum(xx, 1.0 - xx), np.minimum(yy, 1.0 - yy))
    return _smoothstep(width, 0.0, d_edge).astype(np.float32)


def _rot_coords(xx, yy, cx, cy, angle_rad):
    dx = xx - cx
    dy = yy - cy
    ca, sa = math.cos(angle_rad), math.sin(angle_rad)
    return dx * ca - dy * sa, dx * sa + dy * ca


# ---------------------------------------------------------------------------
# Procedural Tile Generator (48 Rich Late-Autumn PBR Tiles)
# ---------------------------------------------------------------------------

def _make_tile_maps_v5(kind, res=512, seed=1):
    """Generates rich procedural PBR maps for a single 512x512 V5 atlas tile (linear RGB)."""
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) / float(res)
    n_lo = _fbm_tileable_np(res, 5, octaves=4, seed=seed)
    n_md = _fbm_tileable_np(res, 14, octaves=4, seed=seed + 17)
    n_hi = _fbm_tileable_np(res, 42, octaves=3, seed=seed + 53)
    n_st = _fbm_tileable_np(res, 6, octaves=4, seed=seed + 89, stretch_x=0.35, stretch_y=2.8)
    edge = _edge_wear_mask(res, 0.095)
    rng = np.random.default_rng(seed + 313)

    alb = np.zeros((res, res, 3), dtype=np.float32)
    h = n_md * 0.5 + n_hi * 0.5
    met = np.zeros((res, res), dtype=np.float32)
    rgh = np.full((res, res), 0.65, dtype=np.float32)
    n_str = 2.6
    ao_str = 0.48

    rust_col = (0.205, 0.074, 0.028)
    rust_bright = (0.34, 0.125, 0.042)
    grime_col = (0.068, 0.062, 0.050)
    moss_col = (0.125, 0.165, 0.062)
    moss_autumn = (0.205, 0.185, 0.068)
    steel_bare = (0.48, 0.50, 0.52)

    # =======================================================================
    # INTERIOR V5 TILES (16)
    # =======================================================================
    if kind == "OAK_LIGHT":
        grain = _fbm_tileable_np(res, 10, octaves=4, seed=seed + 11, stretch_x=0.22, stretch_y=3.2)
        pores = _fbm_tileable_np(res, 38, octaves=2, seed=seed + 29, stretch_x=0.30, stretch_y=3.5)
        rings = np.sin((yy * 16.0 + grain * 4.4) * math.pi) * 0.5 + 0.5
        plank_id = np.floor(yy * 4.0).astype(np.int32)
        plank_var = np.take(np.array([0.92, 1.03, 0.96, 1.06], dtype=np.float32), plank_id % 4)
        seam = _smoothstep(0.024, 0.0, np.abs((yy * 4.0) % 1.0 - 0.018))
        alb = _col_lerp((0.36, 0.255, 0.150), (0.56, 0.430, 0.275), rings * 0.50 + grain * 0.38 + n_lo * 0.12)
        alb *= plank_var[:, :, None]
        alb = _blend_col(alb, (0.14, 0.095, 0.055), _smoothstep(0.68, 0.92, pores) * 0.22)
        alb = _blend_col(alb, grime_col, seam * 0.65 + edge * 0.12)
        rgh = 0.40 + rings * 0.14 + pores * 0.10 + seam * 0.32
        h = 0.55 + rings * 0.22 - pores * 0.12 - seam * 0.52
        n_str = 2.2

    elif kind == "WALNUT_VENEER":
        grain = _fbm_tileable_np(res, 8, octaves=5, seed=seed + 13, stretch_x=0.25, stretch_y=2.6)
        cath = np.sin(((xx - 0.5) * 3.0 + np.sin(yy * 6.0) * 0.35 + grain * 3.8) * math.pi) * 0.5 + 0.5
        streaks = _fbm_tileable_np(res, 22, octaves=3, seed=seed + 37, stretch_x=0.18, stretch_y=3.8)
        alb = _col_lerp((0.085, 0.050, 0.030), (0.205, 0.128, 0.072), cath * 0.58 + streaks * 0.42)
        scuff = _smoothstep(0.74, 0.92, edge * 0.72 + n_md * 0.42) * 0.42
        alb = _blend_col(alb, (0.28, 0.195, 0.122), scuff)
        dust = _smoothstep(0.62, 0.90, n_lo) * 0.16
        alb = _blend_col(alb, (0.26, 0.24, 0.21), dust)
        rgh = 0.34 + streaks * 0.18 + scuff * 0.32 + dust * 0.22
        h = 0.52 + cath * 0.22 + streaks * 0.14 - scuff * 0.22
        n_str = 2.0

    elif kind == "WHITE_APPLIANCE":
        alb = _col_lerp((0.68, 0.68, 0.64), (0.79, 0.78, 0.74), n_lo * 0.65 + n_hi * 0.35)
        yellow = _smoothstep(0.30, 0.0, yy) * 0.28 + _smoothstep(0.58, 0.88, n_st) * 0.18
        alb = _blend_col(alb, (0.50, 0.45, 0.34), yellow * 0.42)
        groove = _smoothstep(0.013, 0.0, np.abs(yy - 0.18)) + _smoothstep(0.013, 0.0, np.abs(yy - 0.84))
        alb = _blend_col(alb, (0.14, 0.13, 0.12), np.clip(groove, 0.0, 1.0) * 0.55)
        chip = _smoothstep(0.76, 0.90, edge * 0.28 + n_md * 0.58 + n_hi * 0.30) * 0.55
        alb = _blend_col(alb, rust_col, chip * 0.55)
        alb = _blend_col(alb, grime_col, _smoothstep(0.65, 0.92, n_st) * 0.26)
        met = chip * 0.35
        rgh = 0.24 + n_hi * 0.08 + yellow * 0.16 + chip * 0.44
        h = 0.62 + (n_hi - 0.5) * 0.09 - np.clip(groove, 0.0, 1.0) * 0.42 - chip * 0.22
        n_str = 1.4

    elif kind == "PORCELAIN_CERAMIC":
        # Subtle FBM-warped hairline porcelain crazing instead of rigid polygons
        _, crack_d, _ = _cell_voronoi_np(res, 9, seed=seed + 19, jitter=0.92)
        craze = _smoothstep(0.022, 0.003, crack_d + (n_hi - 0.5) * 0.022) * _smoothstep(0.42, 0.78, n_lo)
        alb = _col_lerp((0.73, 0.74, 0.72), (0.84, 0.84, 0.81), n_lo * 0.65 + n_hi * 0.35)
        lime = _smoothstep(0.60, 0.90, n_st * 0.75 + (1.0 - yy) * 0.30) * 0.30
        alb = _blend_col(alb, (0.48, 0.44, 0.35), lime)
        alb = _blend_col(alb, (0.34, 0.31, 0.27), craze * 0.22)
        rgh = 0.11 + n_lo * 0.06 + lime * 0.42 + craze * 0.24
        h = 0.65 + (n_hi - 0.5) * 0.05 - craze * 0.16
        n_str = 1.0

    elif kind == "CHROME_STEEL":
        brush = _fbm_tileable_np(res, 20, octaves=3, seed=seed + 7, stretch_x=0.14, stretch_y=4.8)
        smudge = _smoothstep(0.58, 0.86, _fbm_tileable_np(res, 6, octaves=3, seed=seed + 41)) * 0.36
        tarnish = _smoothstep(0.74, 0.94, n_md * 0.6 + edge * 0.5) * 0.42
        alb = _col_lerp((0.58, 0.60, 0.62), (0.78, 0.79, 0.81), brush * 0.68 + n_lo * 0.32)
        alb = _blend_col(alb, (0.34, 0.32, 0.28), tarnish * 0.55)
        met = np.clip(0.96 - tarnish * 0.38 - smudge * 0.12, 0.45, 0.98)
        rgh = 0.09 + brush * 0.09 + smudge * 0.24 + tarnish * 0.32
        h = 0.50 + brush * 0.22 + (n_hi - 0.5) * 0.06
        n_str = 1.1

    elif kind == "TV_SCREEN_CRACKED":
        # Deep tinted glossy glass with subtle ambient diagonal reflection sheen
        refl = np.exp(-((xx * 0.75 + yy * 0.55 - 0.68) ** 2) / 0.045) * 0.16
        dust = _smoothstep(0.58, 0.90, n_lo) * 0.22 + edge * 0.38
        alb = _col_lerp((0.014, 0.017, 0.022), (0.032, 0.040, 0.052), n_lo * 0.6 + yy * 0.4)
        alb += np.array([0.09, 0.11, 0.14], dtype=np.float32)[None, None, :] * refl[:, :, None]
        alb = _blend_col(alb, (0.11, 0.105, 0.095), dust * 0.55)

        # Spiderweb impact fracture centered near upper-left-center
        ix, iy = 0.37, 0.56
        dx = xx - ix
        dy = yy - iy
        rad = np.sqrt(dx * dx + dy * dy) + 1e-6
        ang = np.arctan2(dy, dx)
        ang_wob = ang + (n_md - 0.5) * 0.22 + (n_hi - 0.5) * 0.08
        ray_a = np.abs(np.sin(ang_wob * 6.5 + 0.3))
        ray_b = np.abs(np.sin(ang_wob * 11.0 + 1.7))
        ray_mask = np.maximum(
            _smoothstep(0.065 / (rad * 4.5 + 0.55), 0.0, ray_a),
            _smoothstep(0.045 / (rad * 5.0 + 0.65), 0.0, ray_b) * _smoothstep(0.58, 0.12, rad),
        )
        # Jagged concentric fracture rings
        rwob = rad + (n_md - 0.5) * 0.045 + (n_hi - 0.5) * 0.018
        ring_mask = np.zeros_like(rad)
        for rr, wt in ((0.065, 0.011), (0.145, 0.008), (0.255, 0.007), (0.39, 0.005)):
            ring_mask = np.maximum(ring_mask, _smoothstep(wt, 0.0, np.abs(rwob - rr)) * _smoothstep(0.45, 0.1, rad))
        impact_core = _smoothstep(0.045, 0.008, rad)
        # Faint vertical damaged-LCD RGB stripe near impact
        lcd_col = _smoothstep(0.009, 0.0, np.abs(xx - ix)) * _smoothstep(0.02, 0.08, rad) * 0.55
        lcd_col2 = _smoothstep(0.005, 0.0, np.abs(xx - (ix + 0.032))) * 0.38
        crack = np.clip(np.maximum(ray_mask, ring_mask) * _smoothstep(0.76, 0.05, rad) + impact_core, 0.0, 1.0)
        alb = _blend_col(alb, (0.58, 0.64, 0.69), crack * 0.85)
        alb = _blend_col(alb, (0.04, 0.48, 0.22), lcd_col)
        alb = _blend_col(alb, (0.48, 0.12, 0.52), lcd_col2)
        met = np.full((res, res), 0.12, dtype=np.float32) + crack * 0.35
        rgh = np.clip(0.06 + dust * 0.26 + crack * 0.58, 0.04, 0.90)
        h = 0.70 - crack * 0.48 - impact_core * 0.20 + (n_hi - 0.5) * 0.04
        n_str = 3.8

    elif kind == "UPHOLSTERY_TAUPE":
        wx = np.sin(xx * 92.0 * math.pi) * 0.5 + 0.5
        wy = np.sin(yy * 92.0 * math.pi) * 0.5 + 0.5
        herring = np.sin((xx * 42.0 + np.abs((yy * 14.0) % 2.0 - 1.0) * 6.0) * math.pi) * 0.5 + 0.5
        weave = wx * 0.35 + wy * 0.35 + herring * 0.30
        alb = _col_lerp((0.28, 0.245, 0.205), (0.42, 0.375, 0.320), weave * 0.45 + n_lo * 0.55)
        wear = _smoothstep(0.56, 0.88, n_md * 0.6 + edge * 0.48) * 0.36
        alb = _blend_col(alb, (0.16, 0.135, 0.110), wear)
        rgh = 0.85 + n_hi * 0.10
        h = weave * 0.48 + n_lo * 0.28 + n_hi * 0.24
        n_str = 2.9

    elif kind == "UPHOLSTERY_NAVY":
        wx = np.sin(xx * 88.0 * math.pi) * 0.5 + 0.5
        wy = np.sin(yy * 88.0 * math.pi) * 0.5 + 0.5
        tweed = wx * wy + _smoothstep(0.76, 0.94, n_hi) * 0.45
        alb = _col_lerp((0.055, 0.082, 0.145), (0.125, 0.175, 0.265), np.clip(tweed * 0.52 + n_lo * 0.48, 0.0, 1.0))
        fleck = _smoothstep(0.84, 0.96, n_hi) * 0.25
        alb = _blend_col(alb, (0.30, 0.35, 0.42), fleck)
        alb = _blend_col(alb, grime_col, edge * 0.30 + _smoothstep(0.68, 0.92, n_md) * 0.18)
        rgh = 0.84 + n_hi * 0.11
        h = (wx * 0.5 + wy * 0.5) * 0.46 + n_lo * 0.30 + n_hi * 0.24
        n_str = 2.9

    elif kind == "RUG_WOVEN_RUST":
        wx = np.sin(xx * 130.0 * math.pi) * 0.5 + 0.5
        wy = np.sin(yy * 130.0 * math.pi) * 0.5 + 0.5
        pile = wx * 0.45 + wy * 0.55
        dx = np.abs(xx - 0.5)
        dy = np.abs(yy - 0.5)
        dmax = np.maximum(dx, dy)
        # Rich muted rust-terracotta woven rug with navy/cream borders and central medallion
        alb = _col_lerp((0.29, 0.095, 0.058), (0.44, 0.155, 0.088), n_lo * 0.55 + pile * 0.45)
        outer_navy = ((dmax > 0.38) & (dmax < 0.46)).astype(np.float32)
        trim_cream = (((dmax > 0.355) & (dmax < 0.38)) | ((dmax > 0.46) & (dmax < 0.478))).astype(np.float32)
        border_mot = outer_navy * _smoothstep(0.35, 0.65, np.sin(xx * 38.0 * math.pi) * np.sin(yy * 38.0 * math.pi) * 0.5 + 0.5)
        dm = dx * 1.15 + dy
        med_outer = _smoothstep(0.24, 0.225, dm) * _smoothstep(0.16, 0.175, dm)
        med_mid = _smoothstep(0.14, 0.125, dm)
        med_core = _smoothstep(0.065, 0.05, dm)
        corner_m = _smoothstep(0.14, 0.125, np.abs(dx - 0.31) + np.abs(dy - 0.31))
        alb = _blend_col(alb, (0.065, 0.085, 0.125), outer_navy * 0.90)
        alb = _blend_col(alb, (0.58, 0.51, 0.38), border_mot * 0.65 + trim_cream * 0.85)
        alb = _blend_col(alb, (0.085, 0.105, 0.145), med_outer * 0.85 + corner_m * 0.65)
        alb = _blend_col(alb, (0.54, 0.42, 0.22), med_mid * 0.80)
        alb = _blend_col(alb, (0.34, 0.09, 0.06), med_core * 0.90)
        # Subtle worn faded traffic patch
        fade = _smoothstep(0.45, 0.82, n_lo) * 0.36
        alb = _blend_col(alb, (0.40, 0.36, 0.31), fade)
        alb *= (0.86 + pile * 0.24)[:, :, None]
        rgh = 0.86 + n_hi * 0.10
        h = pile * 0.52 + n_lo * 0.28 + n_hi * 0.20 - fade * 0.12
        n_str = 3.2

    elif kind == "CURTAIN_LINEN_WORN":
        pleat = np.sin((xx * 9.0 + (n_lo - 0.5) * 0.65) * math.pi) * 0.5 + 0.5
        wx = np.sin(xx * 108.0 * math.pi) * 0.5 + 0.5
        wy = np.sin(yy * 108.0 * math.pi) * 0.5 + 0.5
        slub = _fbm_tileable_np(res, 16, octaves=2, seed=seed + 61, stretch_x=0.35, stretch_y=3.0)
        alb = _col_lerp((0.40, 0.40, 0.34), (0.60, 0.58, 0.51), n_lo * 0.5 + pleat * 0.35 + slub * 0.15)
        damp_hem = _smoothstep(0.24, 0.0, yy) * (0.45 + 0.35 * n_md)
        alb = _blend_col(alb, (0.19, 0.17, 0.13), damp_hem * 0.65)
        alb *= (0.76 + pleat * 0.34)[:, :, None]
        rgh = 0.86 + (wx * wy) * 0.08
        h = pleat * 0.72 + (wx * 0.5 + wy * 0.5) * 0.18 + slub * 0.10
        n_str = 4.0

    elif kind == "BOOK_SPINES_MIX":
        # Two horizontal wooden-backed shelf rows filled with distinct vertical vintage book spines
        palette = np.array([
            [0.36, 0.085, 0.070],  # burgundy
            [0.095, 0.215, 0.125], # forest green
            [0.52, 0.38, 0.11],    # mustard ochre
            [0.085, 0.135, 0.245], # navy
            [0.24, 0.26, 0.28],    # slate
            [0.58, 0.54, 0.45],    # cream cloth
            [0.34, 0.155, 0.072],  # rust leather
            [0.14, 0.11, 0.085],   # dark umber
            [0.11, 0.245, 0.255],  # faded teal
            [0.40, 0.285, 0.195],  # tan linen
        ], dtype=np.float32)
        alb = np.full((res, res, 3), 0.055, dtype=np.float32)
        alb = _blend_col(alb, (0.10, 0.075, 0.05), 0.45)
        h = np.full((res, res), 0.16, dtype=np.float32)
        rgh = np.full((res, res), 0.82, dtype=np.float32)

        for row_idx, (yb0, yb1, shelf_h) in enumerate([(0.02, 0.47, 0.045), (0.52, 0.96, 0.045)]):
            # Horizontal wooden shelf ledge at bottom of row
            sh_m = (yy >= yb0 - 0.02) & (yy < yb0 + shelf_h)
            alb[sh_m] = np.array([0.22, 0.145, 0.088], dtype=np.float32)
            h[sh_m] = 0.72
            rgh[sh_m] = 0.58

            cur_x = 0.0
            b_idx = 0
            while cur_x < 1.0:
                bw = float(rng.uniform(0.036, 0.078))
                bh = float(rng.uniform(0.28, 0.395))
                if cur_x + bw > 1.0:
                    bw = 1.0 - cur_x
                if bw < 0.018:
                    break
                x0, x1 = cur_x + 0.0025, cur_x + bw - 0.0025
                y0, y1 = yb0 + shelf_h, min(yb1, yb0 + shelf_h + bh)
                bm = (xx >= x0) & (xx <= x1) & (yy >= y0) & (yy <= y1)
                if np.any(bm):
                    col = palette[(b_idx * 3 + row_idx * 5 + int(rng.integers(0, 10))) % len(palette)]
                    shade = float(rng.uniform(0.84, 1.12))
                    # Curved spine highlight across width
                    u_loc = np.clip((xx - x0) / max(1e-4, x1 - x0), 0.0, 1.0)
                    curve = np.sin(u_loc * math.pi)
                    spine_rgb = np.clip(col * shade, 0.02, 0.85)[None, None, :] * (0.68 + 0.42 * curve[:, :, None])
                    alb = np.where(bm[:, :, None], spine_rgb, alb)
                    # Gold/cream embossed title bands & horizontal ribs
                    band1 = bm & (np.abs(yy - (y0 + bh * 0.74)) < 0.014)
                    band2 = bm & (np.abs(yy - (y0 + bh * 0.18)) < 0.009)
                    band3 = bm & (np.abs(yy - (y0 + bh * 0.62)) < 0.006)
                    gold = np.array([0.62, 0.52, 0.28], dtype=np.float32) if (b_idx % 2 == 0) else np.array([0.68, 0.65, 0.58], dtype=np.float32)
                    alb[band1] = gold
                    alb[band2] = gold * 0.85
                    alb[band3] = spine_rgb[band3] * 0.45
                    depth = float(rng.uniform(0.56, 0.84))
                    h = np.where(bm, depth + curve * 0.14, h)
                    rgh = np.where(bm, float(rng.uniform(0.54, 0.78)), rgh)
                cur_x += bw
                b_idx += 1

        alb = _blend_col(alb, grime_col, n_md * 0.18)
        n_str = 4.2
        ao_str = 0.62

    elif kind == "TOOL_RED_METAL":
        alb = _col_lerp((0.36, 0.036, 0.028), (0.56, 0.068, 0.044), n_lo * 0.6 + n_md * 0.4)
        oil = _smoothstep(0.56, 0.88, n_st) * 0.42
        alb = _blend_col(alb, (0.06, 0.055, 0.048), oil)
        scratches = _smoothstep(0.84, 0.95, _fbm_tileable_np(res, 18, 3, seed + 73, stretch_x=3.2, stretch_y=0.35))
        chip = _smoothstep(0.76, 0.90, edge * 0.30 + n_md * 0.45 + n_hi * 0.35)
        rust = _smoothstep(0.76, 0.92, edge * 0.26 + n_lo * 0.42 + n_md * 0.38) * 0.50
        alb = _blend_col(alb, steel_bare, np.clip(chip * 0.65 + scratches * 0.55, 0.0, 1.0))
        alb = _blend_col(alb, rust_col, rust * 0.72)
        met = np.clip(0.32 + (chip + scratches) * 0.50 - rust * 0.45, 0.06, 0.92)
        rgh = np.clip(0.28 + oil * 0.28 + rust * 0.46 - chip * 0.10, 0.18, 0.92)
        h = 0.62 + (n_hi - 0.5) * 0.14 - (chip * 0.18 + scratches * 0.14) + rust * 0.16
        n_str = 2.4

    elif kind == "RADIATOR_ENAMEL":
        # Classic German vertical fluted radiator ribs
        rib = np.sin(xx * 18.0 * math.pi) * 0.5 + 0.5
        rib_prof = np.power(rib, 0.48)
        alb = _col_lerp((0.62, 0.60, 0.53), (0.78, 0.76, 0.69), rib_prof * 0.48 + n_lo * 0.52)
        heat = _smoothstep(0.40, 0.95, yy) * 0.18
        alb = _blend_col(alb, (0.54, 0.46, 0.31), heat)
        valley_rust = np.power(1.0 - rib_prof, 2.0) * _smoothstep(0.66, 0.92, n_md + (1.0 - yy) * 0.28) * 0.48
        alb = _blend_col(alb, (0.28, 0.22, 0.16), (1.0 - rib_prof) * 0.28)
        alb = _blend_col(alb, rust_col, valley_rust)
        met = np.full((res, res), 0.16, dtype=np.float32) + valley_rust * 0.12
        rgh = 0.26 + (1.0 - rib_prof) * 0.24 + valley_rust * 0.42
        h = rib_prof * 0.85 + (n_hi - 0.5) * 0.06 + valley_rust * 0.08
        n_str = 4.8
        ao_str = 0.66

    elif kind == "MIRROR_GLASS":
        band = np.sin((xx * 2.2 + yy * 1.4) * math.pi) * 0.5 + 0.5
        alb = _col_lerp((0.64, 0.69, 0.70), (0.81, 0.85, 0.85), band * 0.62 + n_lo * 0.38)
        fox = _smoothstep(0.66, 0.92, edge * 0.34 + n_md * 0.58 + n_hi * 0.28)
        wipe = _smoothstep(0.64, 0.90, _fbm_tileable_np(res, 9, 3, seed + 77, stretch_x=2.4, stretch_y=0.45)) * 0.24
        alb = _blend_col(alb, (0.16, 0.145, 0.125), fox * 0.68)
        alb = _blend_col(alb, (0.50, 0.53, 0.52), wipe)
        met = np.clip(0.95 - fox * 0.68, 0.18, 0.98)
        rgh = np.clip(0.05 + wipe * 0.32 + fox * 0.60, 0.04, 0.90)
        h = 0.68 - fox * 0.20 + (n_hi - 0.5) * 0.04
        n_str = 1.4

    elif kind == "ART_FRAME_CANVAS":
        # Muted late-autumn oil landscape on woven canvas
        wx = np.sin(xx * 110.0 * math.pi) * 0.5 + 0.5
        wy = np.sin(yy * 110.0 * math.pi) * 0.5 + 0.5
        weave = (wx * 0.5 + wy * 0.5)
        brush = _fbm_tileable_np(res, 14, octaves=4, seed=seed + 23, stretch_x=2.4, stretch_y=0.65)
        _, crk_d, _ = _cell_voronoi_np(res, 15, seed=seed + 67, jitter=0.92)
        craq = _smoothstep(0.020, 0.003, crk_d + (n_md - 0.5) * 0.020) * _smoothstep(0.35, 0.80, n_lo) * 0.14

        # Overcast ochre-slate sky with layered painterly clouds
        sky = _col_lerp((0.55, 0.52, 0.45), (0.31, 0.36, 0.42), np.clip((yy - 0.40) / 0.60, 0.0, 1.0))
        clouds = _smoothstep(0.42, 0.80, _fbm_tileable_np(res, 4, 4, seed + 19, stretch_x=0.65, stretch_y=1.6)) * 0.45
        sky = _blend_col(sky, (0.68, 0.64, 0.56), clouds * _smoothstep(0.45, 0.68, yy))

        hill_y = 0.49 + 0.075 * np.sin(xx * 5.2 + 0.7) + (n_lo - 0.5) * 0.09
        tree_y = 0.38 + 0.055 * np.sin(xx * 13.0 - 0.4) + (n_md - 0.5) * 0.10 + (n_hi - 0.5) * 0.04
        fg_path = np.exp(-((xx - (0.48 + (yy - 0.18) * 0.52 + np.sin(yy * 9.0) * 0.03)) ** 2) / (0.0018 + (0.38 - np.minimum(yy, 0.36)) * 0.032))

        alb = sky.copy()
        hill_c = _col_lerp((0.16, 0.20, 0.23), (0.29, 0.31, 0.30), brush * 0.7 + n_lo * 0.3)
        alb = np.where((yy < hill_y)[:, :, None], hill_c, alb)
        trees_col = _col_lerp((0.24, 0.115, 0.048), (0.52, 0.34, 0.095), n_md * 0.55 + brush * 0.30 + n_hi * 0.15)
        trees_col = _blend_col(trees_col, (0.14, 0.16, 0.075), _smoothstep(0.58, 0.85, _fbm_tileable_np(res, 11, 3, seed + 83)) * 0.48)
        alb = np.where((yy < tree_y)[:, :, None], trees_col, alb)
        meadow = _col_lerp((0.105, 0.135, 0.062), (0.26, 0.225, 0.102), brush * 0.55 + n_lo * 0.30 + n_hi * 0.15)
        alb = np.where((yy < 0.30 + (n_lo - 0.5) * 0.045)[:, :, None], meadow, alb)
        alb = _blend_col(alb, (0.39, 0.35, 0.27), fg_path * _smoothstep(0.35, 0.18, yy) * 0.82)
        alb = _blend_col(alb, (0.15, 0.11, 0.07), craq)
        alb *= (0.90 + (1.0 - edge) * 0.10)[:, :, None]
        rgh = 0.52 + weave * 0.16 + craq * 0.22
        h = weave * 0.28 + brush * 0.44 - craq * 0.15
        n_str = 2.6

    elif kind == "DARK_PLASTIC_MATTE":
        stip = _fbm_tileable_np(res, 72, octaves=2, seed=seed + 15)
        alb = _col_lerp((0.048, 0.050, 0.054), (0.095, 0.098, 0.104), n_lo * 0.55 + stip * 0.45)
        scuff = _smoothstep(0.74, 0.92, edge * 0.6 + n_md * 0.45) * 0.35
        alb = _blend_col(alb, (0.18, 0.185, 0.19), scuff)
        dust = _smoothstep(0.68, 0.92, n_lo) * 0.20
        alb = _blend_col(alb, (0.20, 0.19, 0.17), dust)
        rgh = np.clip(0.56 + stip * 0.18 - scuff * 0.16 + dust * 0.18, 0.36, 0.88)
        h = 0.5 + stip * 0.35 + (n_md - 0.5) * 0.15
        n_str = 2.0

    # =======================================================================
    # EXTERIOR V5 TILES (16)
    # =======================================================================
    elif kind == "GALV_WEATHERED":
        _, _, sp_id = _cell_voronoi_np(res, 14, seed=seed + 3, jitter=0.90)
        spangle = sp_id * 0.65 + _fbm_tileable_np(res, 24, 2, seed=seed + 5) * 0.35
        oxide = _smoothstep(0.58, 0.86, n_st * 0.65 + n_lo * 0.35) * 0.46
        rust = _smoothstep(0.76, 0.94, edge * 0.72 + n_md * 0.48) * 0.44
        alb = _col_lerp((0.35, 0.37, 0.39), (0.56, 0.58, 0.60), spangle)
        alb = _blend_col(alb, (0.50, 0.51, 0.48), oxide * 0.45)
        alb = _blend_col(alb, grime_col, _smoothstep(0.65, 0.90, n_st) * 0.34)
        alb = _blend_col(alb, rust_col, rust * 0.75)
        met = np.clip(0.84 - oxide * 0.35 - rust * 0.65, 0.12, 0.90)
        rgh = np.clip(0.32 + spangle * 0.18 + oxide * 0.34 + rust * 0.40, 0.22, 0.92)
        h = 0.50 + (spangle - 0.5) * 0.22 + (n_hi - 0.5) * 0.18 + rust * 0.18
        n_str = 2.0

    elif kind == "CAST_IRON_DARK":
        pit = _fbm_tileable_np(res, 54, octaves=3, seed=seed + 27)
        alb = _col_lerp((0.055, 0.058, 0.062), (0.125, 0.130, 0.136), pit * 0.55 + n_md * 0.45)
        rust = _smoothstep(0.62, 0.90, (1.0 - pit) * 0.48 + n_lo * 0.52 + edge * 0.18) * 0.46
        alb = _blend_col(alb, rust_col, rust * 0.72)
        wear = _smoothstep(0.76, 0.92, edge * 0.30 + n_hi * 0.52) * 0.28
        alb = _blend_col(alb, (0.30, 0.32, 0.34), wear)
        met = np.clip(0.80 - rust * 0.58, 0.18, 0.88)
        rgh = np.clip(0.46 + (1.0 - pit) * 0.20 + rust * 0.30 - wear * 0.16, 0.30, 0.92)
        h = pit * 0.65 + n_hi * 0.22 + rust * 0.13
        n_str = 3.6

    elif kind == "HYDRANT_SIGNAL_RED":
        alb = _col_lerp((0.40, 0.032, 0.025), (0.60, 0.056, 0.038), n_lo * 0.6 + n_md * 0.4)
        streaks = _smoothstep(0.56, 0.88, n_st) * 0.38
        splash = _smoothstep(0.22, 0.0, yy) * (0.42 + 0.4 * n_md)
        chip = _smoothstep(0.76, 0.92, edge * 0.28 + n_md * 0.55 + n_hi * 0.28)
        rust = _smoothstep(0.72, 0.92, edge * 0.24 + n_st * 0.48 + n_md * 0.35) * 0.50
        alb = _blend_col(alb, grime_col, streaks * 0.55 + splash * 0.72)
        alb = _blend_col(alb, steel_bare, chip * 0.52)
        alb = _blend_col(alb, rust_col, rust * 0.78)
        met = np.clip(0.22 + chip * 0.52 - rust * 0.35, 0.05, 0.82)
        rgh = np.clip(0.28 + streaks * 0.24 + splash * 0.42 + rust * 0.44, 0.22, 0.94)
        h = 0.60 + (n_hi - 0.5) * 0.14 - chip * 0.20 + rust * 0.20
        n_str = 2.5

    elif kind == "SAFETY_ORANGE_STRIPE":
        # German Warnbake diagonal 45-deg red-orange & dirty white reflective hazard stripes
        diag = (xx * 2.6 + yy * 2.6) % 1.0
        is_red = _smoothstep(0.49, 0.51, diag) * _smoothstep(0.99, 0.97, diag)
        prism = np.abs(np.sin((xx + yy) * 90.0 * math.pi) * np.sin((xx - yy) * 90.0 * math.pi))
        red_col = _col_lerp((0.58, 0.088, 0.025), (0.76, 0.165, 0.036), n_lo * 0.55 + prism * 0.45)
        wht_col = _col_lerp((0.64, 0.63, 0.58), (0.78, 0.76, 0.71), n_lo * 0.55 + prism * 0.45)
        alb = red_col * is_red[:, :, None] + wht_col * (1.0 - is_red[:, :, None])
        splash = _smoothstep(0.28, 0.0, yy) * (0.36 + 0.46 * n_md)
        scuff = _smoothstep(0.80, 0.92, _fbm_tileable_np(res, 12, 3, seed + 59, stretch_x=2.8, stretch_y=0.35)) * 0.42
        chip = _smoothstep(0.78, 0.92, edge * 0.30 + n_md * 0.48 + n_hi * 0.30)
        alb = _blend_col(alb, (0.14, 0.125, 0.10), splash * 0.62 + _smoothstep(0.64, 0.92, n_st) * 0.25)
        alb = _blend_col(alb, (0.28, 0.26, 0.24), scuff * 0.58)
        alb = _blend_col(alb, rust_col, chip * 0.68)
        met = np.clip(0.18 + prism * 0.14 + chip * 0.40, 0.08, 0.75)
        rgh = np.clip(0.24 + (1.0 - prism) * 0.16 + splash * 0.48 + chip * 0.42, 0.18, 0.92)
        h = 0.58 + prism * 0.18 - scuff * 0.18 - chip * 0.22
        n_str = 2.4

    elif kind == "GRIT_BIN_YELLOW":
        fiber = _fbm_tileable_np(res, 32, octaves=3, seed=seed + 13)
        alb = _col_lerp((0.52, 0.39, 0.048), (0.68, 0.53, 0.078), n_lo * 0.65 + fiber * 0.35)
        drip = _smoothstep(0.55, 0.86, n_st) * _smoothstep(0.25, 0.95, yy) * 0.48
        salt = _smoothstep(0.22, 0.0, yy) * (0.45 + 0.45 * n_md)
        alb = _blend_col(alb, (0.09, 0.105, 0.075), drip * 0.72)
        alb = _blend_col(alb, (0.44, 0.42, 0.38), salt * 0.62)
        rgh = np.clip(0.50 + fiber * 0.18 + salt * 0.26 + drip * 0.20, 0.38, 0.92)
        h = 0.55 + (fiber - 0.5) * 0.22 + (n_hi - 0.5) * 0.18
        n_str = 2.3

    elif kind == "GLASS_BANK_GREEN":
        hammer = _fbm_tileable_np(res, 34, octaves=2, seed=seed + 11)
        alb = _col_lerp((0.042, 0.135, 0.068), (0.088, 0.225, 0.118), n_lo * 0.6 + hammer * 0.4)
        streaks = _smoothstep(0.58, 0.88, n_st) * 0.38
        chip = _smoothstep(0.76, 0.92, edge * 0.28 + n_md * 0.52 + n_hi * 0.28)
        rust = _smoothstep(0.74, 0.92, edge * 0.24 + n_md * 0.50 + n_lo * 0.26) * 0.46
        alb = _blend_col(alb, grime_col, streaks * 0.60)
        alb = _blend_col(alb, steel_bare, chip * 0.48)
        alb = _blend_col(alb, rust_col, rust * 0.72)
        met = np.clip(0.32 + chip * 0.42 - rust * 0.35, 0.06, 0.82)
        rgh = np.clip(0.36 + hammer * 0.16 + streaks * 0.26 + rust * 0.38, 0.26, 0.92)
        h = 0.55 + (hammer - 0.5) * 0.24 - chip * 0.18 + rust * 0.18
        n_str = 2.5

    elif kind == "GLASS_BANK_BROWN":
        hammer = _fbm_tileable_np(res, 34, octaves=2, seed=seed + 19)
        alb = _col_lerp((0.155, 0.082, 0.042), (0.265, 0.148, 0.075), n_lo * 0.6 + hammer * 0.4)
        streaks = _smoothstep(0.56, 0.88, n_st) * 0.40
        chip = _smoothstep(0.76, 0.92, edge * 0.28 + n_md * 0.52 + n_hi * 0.28)
        rust = _smoothstep(0.72, 0.92, edge * 0.24 + n_md * 0.52 + n_lo * 0.26) * 0.50
        alb = _blend_col(alb, grime_col, streaks * 0.62)
        alb = _blend_col(alb, (0.36, 0.37, 0.38), chip * 0.45)
        alb = _blend_col(alb, rust_bright, rust * 0.55)
        met = np.clip(0.30 + chip * 0.40 - rust * 0.35, 0.06, 0.80)
        rgh = np.clip(0.38 + hammer * 0.16 + streaks * 0.28 + rust * 0.38, 0.28, 0.92)
        h = 0.55 + (hammer - 0.5) * 0.24 - chip * 0.18 + rust * 0.18
        n_str = 2.5

    elif kind == "POSTER_LITFASS_FADED":
        # Damp concrete/glue substrate with overlapping faded quarantine & evacuation posters
        alb = _col_lerp((0.28, 0.26, 0.23), (0.40, 0.37, 0.32), n_lo * 0.6 + n_hi * 0.4)
        alb = _blend_col(alb, grime_col, _smoothstep(0.58, 0.90, n_st) * 0.42)
        h = 0.34 + n_md * 0.16
        rgh = np.full((res, res), 0.88, dtype=np.float32)

        posters = [
            # (x0, y0, x1, y1, ang_deg, base_rgb, hdr_rgb, accent_kind)
            (0.05, 0.46, 0.52, 0.94, -2.5, (0.66, 0.56, 0.24), (0.12, 0.11, 0.09), "hazard"),
            (0.46, 0.40, 0.95, 0.93, 2.0, (0.72, 0.69, 0.62), (0.48, 0.09, 0.07), "cross"),
            (0.04, 0.04, 0.47, 0.49, 1.5, (0.42, 0.50, 0.48), (0.10, 0.18, 0.22), "lines"),
            (0.44, 0.04, 0.94, 0.44, -1.8, (0.68, 0.62, 0.50), (0.36, 0.16, 0.06), "lines"),
            (0.22, 0.22, 0.62, 0.58, 3.2, (0.71, 0.67, 0.58), (0.50, 0.10, 0.08), "alert"),
        ]
        for pi, (x0, y0, x1, y1, ang_deg, base_c, hdr_c, acc) in enumerate(posters):
            cx, cy = (x0 + x1) * 0.5, (y0 + y1) * 0.5
            hw, hh = (x1 - x0) * 0.5, (y1 - y0) * 0.5
            lx, ly = _rot_coords(xx, yy, cx, cy, math.radians(ang_deg))
            tear = (_fbm_tileable_np(res, 18, 3, seed + 131 + pi * 17) - 0.5) * 0.032
            inside = (np.abs(lx) < hw + tear) & (np.abs(ly) < hh + tear)
            shadow = (np.abs(lx - 0.012) < hw + tear) & (np.abs(ly + 0.012) < hh + tear) & (~inside)
            alb[shadow] *= 0.62

            u = np.clip((lx + hw) / max(1e-4, 2.0 * hw), 0.0, 1.0)
            v = np.clip((ly + hh) / max(1e-4, 2.0 * hh), 0.0, 1.0)
            wrinkle = _fbm_tileable_np(res, 14, 3, seed + 201 + pi * 23, stretch_x=0.8, stretch_y=1.6)
            p_rgb = _col_lerp(
                (base_c[0] * 0.78, base_c[1] * 0.77, base_c[2] * 0.74),
                base_c,
                0.5 + 0.5 * wrinkle,
            )
            # Header bar
            hdr_m = (v > 0.78) & (v < 0.93) & (u > 0.08) & (u < 0.92)
            p_rgb = _blend_col(p_rgb, hdr_c, hdr_m.astype(np.float32) * 0.90)
            # Simulated print text lines
            t_bars = ((np.sin(v * 38.0 * math.pi) > 0.35) & (u > 0.10) & (u < 0.88) & (v > 0.12) & (v < 0.68)).astype(np.float32)
            t_bars *= _smoothstep(0.28, 0.55, n_md)
            p_rgb = _blend_col(p_rgb, (0.12, 0.11, 0.10), t_bars * 0.58)
            if acc == "hazard":
                hz = ((v > 0.04) & (v < 0.13) & (u > 0.05) & (u < 0.95) & (np.sin((u * 14.0 + v * 6.0) * math.pi) > 0.0)).astype(np.float32)
                p_rgb = _blend_col(p_rgb, (0.10, 0.09, 0.08), hz * 0.82)
            elif acc == "cross":
                cr = (((np.abs(u - 0.5) < 0.06) & (np.abs(v - 0.44) < 0.18)) | ((np.abs(v - 0.44) < 0.06) & (np.abs(u - 0.5) < 0.18))).astype(np.float32)
                p_rgb = _blend_col(p_rgb, (0.50, 0.08, 0.07), cr * 0.85)
            elif acc == "alert":
                box_m = ((u > 0.12) & (u < 0.88) & (v > 0.72) & (v < 0.76)).astype(np.float32)
                p_rgb = _blend_col(p_rgb, (0.12, 0.11, 0.10), box_m * 0.75)

            damp = _smoothstep(0.62, 0.92, n_lo) * 0.35
            p_rgb = _blend_col(p_rgb, (0.28, 0.25, 0.18), damp)
            alb = np.where(inside[:, :, None], p_rgb, alb)
            h = np.where(inside, 0.50 + pi * 0.05 + wrinkle * 0.14, h)
            rgh = np.where(inside, 0.80 + n_hi * 0.12 - damp * 0.15, rgh)
        n_str = 3.2

    elif kind == "FORKLIFT_AMBER":
        alb = _col_lerp((0.54, 0.30, 0.028), (0.74, 0.44, 0.048), n_lo * 0.65 + n_md * 0.35)
        oil = _smoothstep(0.56, 0.88, n_st) * 0.46
        dust = _smoothstep(0.28, 0.0, yy) * (0.44 + 0.35 * n_md)
        chip = _smoothstep(0.76, 0.92, edge * 0.28 + n_md * 0.50 + n_hi * 0.28)
        rust = _smoothstep(0.74, 0.92, edge * 0.22 + n_md * 0.48 + n_lo * 0.28) * 0.48
        alb = _blend_col(alb, grime_col, oil * 0.65 + dust * 0.55)
        alb = _blend_col(alb, steel_bare, chip * 0.58)
        alb = _blend_col(alb, rust_col, rust * 0.72)
        met = np.clip(0.28 + chip * 0.50 - rust * 0.35, 0.06, 0.86)
        rgh = np.clip(0.32 + oil * 0.20 + dust * 0.42 + rust * 0.42, 0.24, 0.94)
        h = 0.60 + (n_hi - 0.5) * 0.14 - chip * 0.20 + rust * 0.18
        n_str = 2.5

    elif kind == "WOOD_SPOOL_RAW":
        grain = _fbm_tileable_np(res, 11, octaves=4, seed=seed + 17, stretch_x=3.0, stretch_y=0.28)
        rings = np.sin((xx * 18.0 + grain * 3.8) * math.pi) * 0.5 + 0.5
        seam = _smoothstep(0.028, 0.0, np.abs((yy * 5.0) % 1.0 - 0.02))
        alb = _col_lerp((0.28, 0.225, 0.155), (0.46, 0.38, 0.265), rings * 0.45 + grain * 0.40 + n_lo * 0.15)
        grey = _smoothstep(0.52, 0.88, n_md) * 0.40
        alb = _blend_col(alb, (0.30, 0.295, 0.275), grey)
        alb = _blend_col(alb, grime_col, seam * 0.72)
        # Subtle recessed nail heads along horizontal board ends
        nx_p = ((xx * 2.0 + 0.5) % 1.0) - 0.5
        ny_p = ((yy * 5.0) % 1.0) - 0.5
        nails = _smoothstep(0.045, 0.022, np.sqrt((nx_p * 2.0) ** 2 + (ny_p * 0.9) ** 2))
        alb = _blend_col(alb, rust_col, nails * 0.85)
        rgh = 0.80 + rings * 0.10 + seam * 0.10
        h = 0.56 + rings * 0.20 + grain * 0.14 - seam * 0.48 - nails * 0.28
        n_str = 3.6

    elif kind == "TARP_CANVAS_FADED":
        rip_x = _smoothstep(0.86, 0.98, np.abs(np.sin(xx * 32.0 * math.pi)))
        rip_y = _smoothstep(0.86, 0.98, np.abs(np.sin(yy * 32.0 * math.pi)))
        grid_r = np.maximum(rip_x, rip_y)
        fold = np.sin((xx * 3.5 + yy * 2.2 + n_lo * 2.1) * math.pi) * 0.5 + 0.5
        alb = _col_lerp((0.155, 0.185, 0.135), (0.285, 0.315, 0.255), n_lo * 0.55 + fold * 0.30 + grid_r * 0.15)
        mildew = _smoothstep(0.58, 0.88, (1.0 - yy) * 0.55 + n_md * 0.55) * 0.44
        alb = _blend_col(alb, (0.085, 0.092, 0.068), mildew)
        rgh = 0.56 + n_md * 0.16 + mildew * 0.22
        h = fold * 0.52 + grid_r * 0.26 + n_hi * 0.22
        n_str = 3.4

    elif kind == "TRASH_BAG_BLACK":
        c1 = _ridged_tileable_np(res, 4, octaves=4, seed=seed + 9)
        c2 = _ridged_tileable_np(res, 9, octaves=3, seed=seed + 37)
        swirl = np.abs(np.sin((xx * 3.8 - yy * 2.6 + n_lo * 2.6) * math.pi))
        folds = np.clip(c1 * 0.42 + c2 * 0.28 + swirl * 0.30, 0.0, 1.0)
        alb = _col_lerp((0.012, 0.013, 0.016), (0.056, 0.060, 0.068), np.power(folds, 1.35))
        dust = (1.0 - folds) * _smoothstep(0.45, 0.86, n_lo) * 0.40
        alb = _blend_col(alb, (0.15, 0.14, 0.125), dust)
        rgh = np.clip(0.14 + (1.0 - folds) * 0.26 + dust * 0.38, 0.10, 0.76)
        h = folds * 0.88 + n_hi * 0.12
        n_str = 6.0

    elif kind == "TERRACOTTA_CLAY":
        alb = _col_lerp((0.36, 0.145, 0.075), (0.52, 0.245, 0.125), n_lo * 0.6 + n_hi * 0.4)
        effl = _smoothstep(0.62, 0.90, n_md * 0.7 + np.sin(yy * 14.0) * 0.2) * 0.38
        damp_m = _smoothstep(0.32, 0.0, yy) * (0.45 + 0.45 * n_lo)
        alb = _blend_col(alb, (0.62, 0.59, 0.52), effl * 0.55)
        alb = _blend_col(alb, moss_col, damp_m * 0.55)
        rgh = np.clip(0.76 + n_hi * 0.16 - damp_m * 0.12, 0.58, 0.96)
        h = 0.52 + n_hi * 0.34 + (n_md - 0.5) * 0.18
        n_str = 3.2

    elif kind == "GARDEN_GREEN_PVC":
        alb = _col_lerp((0.068, 0.165, 0.088), (0.125, 0.265, 0.145), n_lo * 0.65 + n_md * 0.35)
        chalk = _smoothstep(0.58, 0.90, n_lo * 0.65 + yy * 0.30) * 0.34
        scuff = _smoothstep(0.74, 0.92, edge * 0.75 + n_hi * 0.35) * 0.32
        alb = _blend_col(alb, (0.24, 0.31, 0.24), chalk * 0.55)
        alb = _blend_col(alb, grime_col, _smoothstep(0.62, 0.90, n_st) * 0.30)
        alb = _blend_col(alb, (0.34, 0.36, 0.32), scuff * 0.42)
        rgh = np.clip(0.38 + chalk * 0.26 + n_hi * 0.08, 0.28, 0.78)
        h = 0.58 + (n_hi - 0.5) * 0.14 - scuff * 0.12
        n_str = 1.8

    elif kind == "CLINIC_MED_WHITE":
        alb = _col_lerp((0.66, 0.71, 0.71), (0.78, 0.82, 0.81), n_lo * 0.65 + n_hi * 0.35)
        seam = _smoothstep(0.016, 0.0, np.abs(xx - 0.5)) * 0.45 + _smoothstep(0.013, 0.0, np.abs(yy - 0.86)) * 0.35
        alb = _blend_col(alb, (0.16, 0.19, 0.19), np.clip(seam, 0.0, 1.0))
        grime = _smoothstep(0.58, 0.90, n_st) * 0.26
        chip = _smoothstep(0.78, 0.94, edge * 0.26 + n_md * 0.52 + n_hi * 0.28) * 0.44
        alb = _blend_col(alb, grime_col, grime * 0.62)
        alb = _blend_col(alb, rust_col, chip * 0.50)
        met = 0.16 + chip * 0.38
        rgh = np.clip(0.28 + grime * 0.28 + chip * 0.40, 0.20, 0.88)
        h = 0.64 - np.clip(seam, 0.0, 1.0) * 0.38 + (n_hi - 0.5) * 0.08
        n_str = 1.7

    elif kind == "DB_RAIL_SLATE":
        mica = _fbm_tileable_np(res, 78, octaves=2, seed=seed + 43)
        alb = _col_lerp((0.125, 0.135, 0.148), (0.205, 0.220, 0.238), n_lo * 0.5 + mica * 0.5)
        sparkle = _smoothstep(0.76, 0.96, mica) * 0.35
        alb = _blend_col(alb, (0.36, 0.38, 0.41), sparkle)
        soot = _smoothstep(0.58, 0.88, n_st) * 0.38
        rust = _smoothstep(0.74, 0.92, edge * 0.24 + n_md * 0.50 + n_lo * 0.28) * 0.44
        alb = _blend_col(alb, (0.045, 0.044, 0.042), soot * 0.65)
        alb = _blend_col(alb, rust_bright, rust * 0.55)
        met = np.clip(0.56 + sparkle * 0.22 - soot * 0.25 - rust * 0.40, 0.10, 0.85)
        rgh = np.clip(0.42 + mica * 0.16 + soot * 0.24 + rust * 0.32, 0.30, 0.92)
        h = 0.52 + mica * 0.28 + (n_md - 0.5) * 0.18
        n_str = 2.6

    # =======================================================================
    # NATURE & PARK/QUARTER V5 TILES (16)
    # =======================================================================
    elif kind == "BOULDER_GRANITE_MOSS":
        speck = _fbm_tileable_np(res, 68, octaves=3, seed=seed + 5)
        cracks = _ridged_tileable_np(res, 5, octaves=4, seed=seed + 31)
        fiss = _smoothstep(0.62, 0.90, cracks)
        alb = _col_lerp((0.18, 0.175, 0.168), (0.42, 0.40, 0.375), n_lo * 0.48 + speck * 0.52)
        dark_g = _smoothstep(0.72, 0.92, _fbm_tileable_np(res, 96, 2, seed + 47))
        alb = _blend_col(alb, (0.06, 0.06, 0.062), dark_g * 0.42)
        mica_d = _smoothstep(0.78, 0.95, speck)
        alb = _blend_col(alb, (0.60, 0.58, 0.54), mica_d * 0.30)
        alb = _blend_col(alb, (0.065, 0.062, 0.058), fiss * 0.80)
        moss_m = _smoothstep(0.54, 0.78, n_lo * 0.62 + yy * 0.30 + fiss * 0.24)
        moss_rgb = _col_lerp((0.095, 0.145, 0.048), moss_autumn, n_md)
        alb = alb * (1.0 - moss_m[:, :, None] * 0.88) + moss_rgb * (moss_m[:, :, None] * 0.88)
        rgh = np.clip(0.78 + moss_m * 0.16 + n_hi * 0.08, 0.64, 0.98)
        h = 0.62 - fiss * 0.48 + moss_m * 0.24 + speck * 0.16
        n_str = 5.8
        ao_str = 0.66

    elif kind == "BOULDER_SLATE_LICHEN":
        layers = _fbm_tileable_np(res, 7, octaves=4, seed=seed + 13, stretch_x=0.35, stretch_y=2.8)
        step = np.sin((yy * 14.0 + layers * 4.6) * math.pi) * 0.5 + 0.5
        cl_noise = _fbm_tileable_np(res, 11, octaves=4, seed=seed + 71)
        cl_detail = _fbm_tileable_np(res, 32, octaves=3, seed=seed + 83)
        # Organic irregular crustose lichen patches (no polka dots!)
        lichen = _smoothstep(0.58, 0.72, cl_noise * 0.72 + cl_detail * 0.36)
        lichen_edge = _smoothstep(0.50, 0.60, cl_noise * 0.72 + cl_detail * 0.36) * (1.0 - lichen)
        alb = _col_lerp((0.115, 0.135, 0.158), (0.285, 0.312, 0.335), step * 0.56 + n_lo * 0.44)
        quartz = _smoothstep(0.85, 0.96, _ridged_tileable_np(res, 6, 3, seed + 19))
        alb = _blend_col(alb, (0.52, 0.53, 0.49), quartz * 0.42)
        l_col = _col_lerp((0.36, 0.40, 0.28), (0.48, 0.43, 0.24), n_md)
        alb = alb * (1.0 - lichen[:, :, None] * 0.78) + l_col * (lichen[:, :, None] * 0.78)
        alb = _blend_col(alb, (0.56, 0.58, 0.48), lichen_edge * 0.38)
        rgh = np.clip(0.70 + lichen * 0.22 + n_hi * 0.10, 0.56, 0.96)
        h = step * 0.58 + layers * 0.26 + lichen * 0.12 + n_hi * 0.06
        n_str = 5.4
        ao_str = 0.62

    elif kind == "BARK_FALLEN_OAK":
        furr = _ridged_tileable_np(res, 12, octaves=4, seed=seed + 23)
        vert = _fbm_tileable_np(res, 9, octaves=4, seed=seed + 41, stretch_x=2.6, stretch_y=0.30)
        bark_h = np.clip((1.0 - furr) * 0.42 + vert * 0.58, 0.0, 1.0)
        deep = _smoothstep(0.42, 0.16, bark_h)
        alb = _col_lerp((0.085, 0.062, 0.044), (0.245, 0.205, 0.165), bark_h)
        moss_m = deep * _smoothstep(0.56, 0.84, n_lo) * 0.65
        alb = _blend_col(alb, moss_col, moss_m)
        rgh = np.clip(0.86 + deep * 0.10, 0.74, 0.98)
        h = bark_h * 0.84 + n_hi * 0.16
        n_str = 5.8
        ao_str = 0.66

    elif kind == "WOOD_HEART_CUT":
        dx = xx - 0.5
        dy = yy - 0.5
        ang = np.arctan2(dy, dx)
        rad = np.sqrt(dx * dx + dy * dy) + (n_lo - 0.5) * 0.042
        rings = np.sin((rad * 42.0 + n_md * 2.4) * math.pi) * 0.5 + 0.5
        heart = _smoothstep(0.28, 0.14, rad)
        sap = _smoothstep(0.44, 0.30, rad)
        bark_ring = _smoothstep(0.42, 0.46, rad)
        # Radial drying cracks radiating from center pith
        c_ang = np.abs(np.sin(ang * 3.0 + 0.45 + (n_md - 0.5) * 0.25))
        crack = _smoothstep(0.055, 0.0, c_ang) * _smoothstep(0.44, 0.08, rad) * _smoothstep(0.02, 0.06, rad)
        crack2 = _smoothstep(0.032, 0.0, np.abs(np.sin(ang * 5.0 - 0.9))) * _smoothstep(0.32, 0.08, rad)
        split = np.clip(np.maximum(crack, crack2 * 0.75), 0.0, 1.0)

        alb = _col_lerp((0.28, 0.195, 0.115), (0.50, 0.375, 0.225), rings * 0.55 + sap * 0.35 + n_hi * 0.10)
        alb = _blend_col(alb, (0.20, 0.125, 0.068), heart * 0.68)
        alb = _blend_col(alb, (0.095, 0.072, 0.048), bark_ring)
        alb = _blend_col(alb, (0.042, 0.032, 0.024), split * 0.90)
        rgh = np.clip(0.68 + rings * 0.14 + bark_ring * 0.16, 0.54, 0.96)
        h = 0.62 + rings * 0.14 + bark_ring * 0.20 - split * 0.54 + (n_hi - 0.5) * 0.10
        n_str = 4.2
        ao_str = 0.60

    elif kind == "MOSS_THICK_AUTUMN":
        f1, _, mid = _cell_voronoi_np(res, 22, seed=seed + 11, jitter=0.92)
        tuft = np.clip(1.0 - f1 * 1.15, 0.0, 1.0)
        fine = _fbm_tileable_np(res, 56, octaves=3, seed=seed + 29)
        alb = _col_lerp((0.085, 0.115, 0.042), moss_autumn, n_lo * 0.55 + mid * 0.45)
        alb = _blend_col(alb, (0.28, 0.175, 0.062), _smoothstep(0.64, 0.90, n_md) * 0.38)
        alb *= (0.68 + tuft * 0.46)[:, :, None]
        rgh = np.clip(0.88 + fine * 0.09, 0.80, 0.98)
        h = tuft * 0.66 + fine * 0.34
        n_str = 5.2
        ao_str = 0.64

    elif kind == "TIMBER_PAVILION":
        grain = _fbm_tileable_np(res, 11, octaves=4, seed=seed + 7, stretch_x=0.25, stretch_y=3.0)
        rings = np.sin((yy * 14.0 + grain * 4.0) * math.pi) * 0.5 + 0.5
        seam = _smoothstep(0.025, 0.0, np.abs((yy * 3.0) % 1.0 - 0.02))
        alb = _col_lerp((0.22, 0.155, 0.098), (0.37, 0.275, 0.175), rings * 0.48 + grain * 0.40 + n_lo * 0.12)
        algae = _smoothstep(0.36, 0.0, yy) * _smoothstep(0.35, 0.78, n_md) * 0.52
        alb = _blend_col(alb, (0.145, 0.185, 0.095), algae)
        alb = _blend_col(alb, grime_col, seam * 0.68)
        rgh = np.clip(0.74 + rings * 0.12 + seam * 0.12, 0.60, 0.96)
        h = 0.56 + rings * 0.24 - seam * 0.50 + n_hi * 0.10
        n_str = 3.4

    elif kind == "SHINGLE_CEDAR_WORN":
        courses = 5.0
        row_f = yy * courses
        row_i = np.floor(row_f).astype(np.int32)
        row_loc = row_f - row_i
        stagger = (row_i % 2) * 0.5
        col_f = (xx * 4.0 + stagger)
        col_i = np.floor(col_f).astype(np.int32)
        col_loc = col_f - col_i
        sh_hash = ((row_i * 73 + col_i * 151) % 19) / 18.0
        gap_v = _smoothstep(0.045, 0.012, np.minimum(col_loc, 1.0 - col_loc))
        lip = _smoothstep(0.075, 0.0, row_loc)
        grain = _fbm_tileable_np(res, 18, octaves=3, seed=seed + 31, stretch_x=2.6, stretch_y=0.35)
        alb = _col_lerp((0.185, 0.145, 0.105), (0.34, 0.255, 0.185), sh_hash * 0.65 + grain * 0.35)
        alb = _blend_col(alb, (0.24, 0.235, 0.215), _smoothstep(0.55, 0.92, sh_hash) * 0.45)
        moss_lip = _smoothstep(0.24, 0.0, row_loc) * _smoothstep(0.46, 0.78, n_md) * 0.62
        alb = _blend_col(alb, moss_col, moss_lip)
        alb = _blend_col(alb, (0.045, 0.038, 0.030), np.clip(gap_v + lip * 0.85, 0.0, 1.0))
        rgh = np.clip(0.76 + grain * 0.14 + moss_lip * 0.12, 0.62, 0.98)
        h = (0.32 + row_loc * 0.52) * (1.0 - gap_v * 0.65) + grain * 0.12
        n_str = 5.0
        ao_str = 0.62

    elif kind == "SANDBOX_SAND_DAMP":
        spark = _fbm_tileable_np(res, 86, octaves=2, seed=seed + 3)
        rip = np.sin((yy * 14.0 + n_lo * 3.2) * math.pi) * 0.5 + 0.5
        damp = _smoothstep(0.50, 0.80, n_lo)
        alb = _col_lerp((0.46, 0.39, 0.265), (0.60, 0.52, 0.365), spark * 0.55 + rip * 0.45)
        alb = _blend_col(alb, (0.26, 0.205, 0.130), damp * 0.55)
        peb = _smoothstep(0.84, 0.94, n_hi) * 0.55
        alb = _blend_col(alb, (0.30, 0.28, 0.25), peb)
        rgh = np.clip(0.90 - damp * 0.28 + spark * 0.06, 0.52, 0.98)
        h = rip * 0.36 + spark * 0.44 + peb * 0.20
        n_str = 3.2

    elif kind == "BRICK_GRILL_SOOT":
        rows_n = 8.0
        cols_n = 4.0
        rf = yy * rows_n
        ri = np.floor(rf).astype(np.int32)
        rl = rf - ri
        cf = xx * cols_n + (ri % 2) * 0.5
        ci = np.floor(cf).astype(np.int32)
        cl = cf - ci
        bh = ((ri * 37 + ci * 89) % 17) / 16.0
        mortar = np.maximum(
            _smoothstep(0.085, 0.03, np.minimum(rl, 1.0 - rl)),
            _smoothstep(0.055, 0.018, np.minimum(cl, 1.0 - cl)),
        )
        brick_c = _col_lerp((0.26, 0.105, 0.072), (0.44, 0.185, 0.115), bh * 0.65 + n_md * 0.35)
        mort_c = _col_lerp((0.30, 0.29, 0.26), (0.42, 0.40, 0.36), n_hi)
        alb = brick_c * (1.0 - mortar[:, :, None]) + mort_c * mortar[:, :, None]
        # Rising black barbecue charcoal soot & smoke streaks
        soot = _smoothstep(0.22, 0.92, yy + (n_st - 0.5) * 0.45) * 0.78
        alb = _blend_col(alb, (0.042, 0.039, 0.036), soot)
        rgh = np.clip(0.80 + mortar * 0.14 + soot * 0.10, 0.68, 0.98)
        h = (1.0 - mortar * 0.62) * 0.78 + n_hi * 0.22
        n_str = 4.6
        ao_str = 0.62

    elif kind == "PLAYGROUND_RED":
        alb = _col_lerp((0.46, 0.072, 0.055), (0.64, 0.118, 0.082), n_lo * 0.62 + n_md * 0.38)
        fade = _smoothstep(0.56, 0.88, n_lo * 0.6 + yy * 0.35) * 0.30
        chip = _smoothstep(0.76, 0.92, edge * 0.28 + n_md * 0.52 + n_hi * 0.28)
        alb = _blend_col(alb, (0.58, 0.30, 0.24), fade)
        alb = _blend_col(alb, steel_bare, chip * 0.52)
        alb = _blend_col(alb, rust_col, chip * _smoothstep(0.45, 0.85, n_lo) * 0.75)
        met = np.clip(0.22 + chip * 0.46, 0.08, 0.76)
        rgh = np.clip(0.36 + fade * 0.26 + chip * 0.34, 0.28, 0.90)
        h = 0.60 + (n_hi - 0.5) * 0.14 - chip * 0.18
        n_str = 2.2

    elif kind == "PLAYGROUND_BLUE":
        alb = _col_lerp((0.068, 0.205, 0.40), (0.125, 0.325, 0.56), n_lo * 0.62 + n_md * 0.38)
        fade = _smoothstep(0.56, 0.88, n_lo * 0.6 + yy * 0.35) * 0.28
        chip = _smoothstep(0.76, 0.92, edge * 0.28 + n_md * 0.52 + n_hi * 0.28)
        alb = _blend_col(alb, (0.28, 0.42, 0.54), fade)
        alb = _blend_col(alb, steel_bare, chip * 0.50)
        alb = _blend_col(alb, rust_col, chip * _smoothstep(0.45, 0.85, n_lo) * 0.72)
        met = np.clip(0.22 + chip * 0.46, 0.08, 0.76)
        rgh = np.clip(0.36 + fade * 0.26 + chip * 0.34, 0.28, 0.90)
        h = 0.60 + (n_hi - 0.5) * 0.14 - chip * 0.18
        n_str = 2.2

    elif kind == "GOAL_NET_FRAYED":
        # Crisp thin knotted nylon diamond soccer-goal mesh (no thick chevrons!)
        sag_y = yy + 0.006 * np.sin(xx * 20.0 * math.pi)
        p1 = np.abs(np.sin((xx + sag_y) * 10.0 * math.pi))
        p2 = np.abs(np.sin((xx - sag_y) * 10.0 * math.pi))
        cord = np.maximum(_smoothstep(0.92, 0.985, p1), _smoothstep(0.92, 0.985, p2))
        knot = _smoothstep(0.90, 0.98, p1) * _smoothstep(0.90, 0.98, p2)
        rope = np.clip(cord + knot * 0.45, 0.0, 1.0)
        bg = _col_lerp((0.042, 0.056, 0.038), (0.082, 0.098, 0.072), n_lo)
        twine = _col_lerp((0.46, 0.44, 0.36), (0.68, 0.65, 0.56), n_hi * 0.45 + n_lo * 0.55)
        alb = bg * (1.0 - rope[:, :, None]) + twine * rope[:, :, None]
        alb = _blend_col(alb, grime_col, rope * _smoothstep(0.62, 0.90, n_md) * 0.34)
        rgh = np.clip(0.88 + n_hi * 0.08, 0.78, 0.98)
        h = rope * 0.76 + knot * 0.24
        n_str = 5.6
        ao_str = 0.70

    elif kind == "SANDBAG_BURLAP":
        wx = np.sin(xx * 68.0 * math.pi + (n_hi - 0.5) * 0.6) * 0.5 + 0.5
        wy = np.sin(yy * 68.0 * math.pi + (n_hi - 0.5) * 0.6) * 0.5 + 0.5
        jute = wx * 0.52 + wy * 0.48
        alb = _col_lerp((0.28, 0.235, 0.155), (0.44, 0.38, 0.265), jute * 0.42 + n_lo * 0.58)
        mud = _smoothstep(0.32, 0.0, yy) * (0.45 + 0.45 * n_md)
        stitch = _smoothstep(0.022, 0.0, np.abs(yy - 0.50)) * _smoothstep(0.3, 0.7, np.sin(xx * 48.0 * math.pi) * 0.5 + 0.5)
        alb = _blend_col(alb, (0.145, 0.118, 0.075), mud * 0.65)
        alb = _blend_col(alb, (0.12, 0.10, 0.07), stitch * 0.62)
        rgh = np.clip(0.90 + n_hi * 0.08, 0.82, 0.99)
        h = jute * 0.58 + n_lo * 0.24 + n_hi * 0.18 - stitch * 0.25
        n_str = 4.2

    elif kind == "QUARANTINE_SIGN_RUST":
        # Distinct German yellow-black quarantine/exclusion warning sign with rust edges
        alb = _col_lerp((0.60, 0.45, 0.068), (0.76, 0.59, 0.105), n_lo * 0.6 + n_md * 0.4)
        # Hazard chevron stripes along top & bottom bands
        hz_band = (yy < 0.14) | (yy > 0.86)
        hz_stripe = (np.sin((xx * 18.0 + yy * 10.0) * math.pi) > 0.0).astype(np.float32) * hz_band.astype(np.float32)
        alb = _blend_col(alb, (0.065, 0.062, 0.055), hz_stripe * 0.92)
        # Outer black frame line
        frame = (((xx > 0.04) & (xx < 0.96) & (yy > 0.16) & (yy < 0.84)) &
                 ~((xx > 0.07) & (xx < 0.93) & (yy > 0.19) & (yy < 0.81))).astype(np.float32)
        alb = _blend_col(alb, (0.065, 0.062, 0.055), frame * 0.90)
        # Central warning triangle + exclamation mark SDF
        tx = np.abs(xx - 0.5)
        ty = yy - 0.34
        tri_out = (ty >= 0.0) & (ty <= 0.40) & (tx <= (0.40 - ty) * 0.58)
        tri_in = (ty >= 0.038) & (ty <= 0.34) & (tx <= (0.34 - ty) * 0.58)
        tri_border = (tri_out & (~tri_in)).astype(np.float32)
        excl_bar = ((tx < 0.022) & (yy > 0.46) & (yy < 0.63)).astype(np.float32)
        excl_dot = (np.sqrt((xx - 0.5) ** 2 + (yy - 0.405) ** 2) < 0.026).astype(np.float32)
        alb = _blend_col(alb, (0.065, 0.062, 0.055), np.clip(tri_border + excl_bar + excl_dot, 0.0, 1.0) * 0.92)
        # Two simulated bold dark text bars below triangle
        tb1 = ((yy > 0.275) & (yy < 0.315) & (xx > 0.16) & (xx < 0.84) & (np.sin(xx * 68.0 * math.pi) > -0.45)).astype(np.float32)
        tb2 = ((yy > 0.220) & (yy < 0.250) & (xx > 0.24) & (xx < 0.76) & (np.sin(xx * 82.0 * math.pi) > -0.35)).astype(np.float32)
        alb = _blend_col(alb, (0.08, 0.075, 0.065), np.clip(tb1 + tb2, 0.0, 1.0) * 0.85)
        # Heavy weathered flaking rust at edges & vertical drip streaks
        rust_m = _smoothstep(0.60, 0.84, edge * 0.88 + n_md * 0.52 + n_st * 0.18)
        rust_col_mix = _col_lerp(rust_col, rust_bright, n_hi)
        alb = alb * (1.0 - rust_m[:, :, None] * 0.92) + rust_col_mix * (rust_m[:, :, None] * 0.92)
        alb = _blend_col(alb, grime_col, _smoothstep(0.62, 0.90, n_st) * 0.34)
        met = np.clip(0.32 * (1.0 - rust_m * 0.75) + _smoothstep(0.75, 0.92, edge) * 0.28, 0.06, 0.65)
        rgh = np.clip(0.34 + rust_m * 0.52 + n_hi * 0.12, 0.24, 0.95)
        h = 0.60 + (n_hi - 0.5) * 0.12 + rust_m * 0.24
        n_str = 3.2

    elif kind == "CHARRED_ASH_COALS":
        # Organic alligator-skin charred firewood & irregular patchy pale-grey wood ash
        _, ed_d, cid = _cell_voronoi_np(res, 15, seed=seed + 17, jitter=0.95)
        warp_d = ed_d + (n_md - 0.5) * 0.11 + (n_hi - 0.5) * 0.04
        crack = _smoothstep(0.085, 0.010, warp_d)
        wood_ridge = np.sin((yy * 28.0 + n_lo * 4.5) * math.pi) * 0.5 + 0.5
        alb = _col_lerp((0.016, 0.015, 0.015), (0.056, 0.052, 0.048), cid * 0.45 + wood_ridge * 0.30 + n_hi * 0.25)
        # Patchy powdery ash drifts settling over chunks & deep in fissures (not uniform outlines!)
        ash_cloud = _smoothstep(0.46, 0.80, n_lo * 0.65 + n_md * 0.35)
        ash_p = np.clip(ash_cloud * 0.82 + crack * _smoothstep(0.42, 0.78, n_lo) * 0.58, 0.0, 1.0)
        alb = _blend_col(alb, (0.34, 0.33, 0.30), ash_p * 0.72)
        alb = _blend_col(alb, (0.008, 0.008, 0.008), crack * (1.0 - ash_cloud) * 0.85)
        ember_dead = crack * _smoothstep(0.80, 0.94, n_md) * 0.55
        alb = _blend_col(alb, (0.38, 0.105, 0.028), ember_dead)
        rgh = np.clip(0.76 + ash_p * 0.20 - (1.0 - ash_p) * cid * 0.20, 0.46, 0.98)
        h = (1.0 - crack * 0.62) * 0.68 + wood_ridge * 0.14 + n_hi * 0.18
        n_str = 5.8
        ao_str = 0.68

    elif kind == "SOIL_MULCH_DARK":
        soil_lo = _fbm_tileable_np(res, 12, octaves=4, seed=seed + 29)
        soil_hi = _fbm_tileable_np(res, 48, octaves=3, seed=seed + 71)
        alb = _col_lerp((0.048, 0.034, 0.022), (0.145, 0.098, 0.058), soil_lo * 0.55 + soil_hi * 0.45)
        alb = _blend_col(alb, (0.088, 0.068, 0.038), _smoothstep(0.62, 0.88, n_lo) * 0.38)
        h = 0.24 + soil_lo * 0.28 + soil_hi * 0.22
        # Dense organic bark mulch shards, damp leaf fragments & tiny grit stones (no sharp rectangles!)
        for ci in range(95):
            cx = float(rng.random())
            cy = float(rng.random())
            cw = float(rng.uniform(0.014, 0.048))
            ch = float(rng.uniform(0.008, 0.024))
            ang = float(rng.uniform(0.0, math.pi))
            dxw = (xx - cx + 0.5) % 1.0 - 0.5
            dyw = (yy - cy + 0.5) % 1.0 - 0.5
            ca, sa = math.cos(ang), math.sin(ang)
            lx = dxw * ca - dyw * sa
            ly = dxw * sa + dyw * ca
            rad_e = np.sqrt((lx / cw) ** 2 + (ly / ch) ** 2) + (soil_hi - 0.5) * 0.55
            cm = rad_e < 1.0
            if ci % 6 == 0:
                c_col = np.array((0.26, 0.145, 0.058), dtype=np.float32)  # damp autumn leaf fragment
            elif ci % 9 == 0:
                c_col = np.array((0.30, 0.28, 0.24), dtype=np.float32)    # small grit pebble
            else:
                v = float(rng.uniform(0.11, 0.22))
                c_col = np.array((v, v * 0.68, v * 0.42), dtype=np.float32)
            shade = (0.78 + 0.32 * (1.0 - np.clip(rad_e, 0.0, 1.0)))[:, :, None]
            alb = np.where(cm[:, :, None], np.clip(c_col[None, None, :] * shade, 0.01, 0.9), alb)
            h = np.where(cm, float(rng.uniform(0.55, 0.88)) * (1.0 - 0.25 * np.clip(rad_e, 0.0, 1.0)), h)
        rgh = np.clip(0.86 + soil_hi * 0.11, 0.78, 0.98)
        n_str = 5.4
        ao_str = 0.64

    normal = _height_to_normal_np(h, strength=n_str)
    ao, curv = _height_to_ao_and_curv(h, ao_strength=ao_str)
    return (
        np.clip(alb, 0.0, 1.0).astype(np.float32),
        normal.astype(np.float32),
        np.clip(met, 0.0, 1.0).astype(np.float32),
        np.clip(rgh, 0.04, 0.99).astype(np.float32),
        ao.astype(np.float32),
        curv.astype(np.float32),
    )


# ---------------------------------------------------------------------------
# Cycles 2K Atlas Baker
# ---------------------------------------------------------------------------

def _upsample_2x_smooth(arr):
    """Smooth bilinear-style 2x upsample in pure NumPy (zero seam artifacts)."""
    up = np.repeat(np.repeat(arr, 2, axis=0), 2, axis=1)
    return (
        up * 0.40
        + (np.roll(up, 1, 0) + np.roll(up, -1, 0) + np.roll(up, 1, 1) + np.roll(up, -1, 1)) * 0.125
        + (np.roll(np.roll(up, 1, 0), 1, 1) + np.roll(np.roll(up, -1, 0), -1, 1)
           + np.roll(np.roll(up, 1, 0), -1, 1) + np.roll(np.roll(up, -1, 0), 1, 1)) * 0.025
    ).astype(np.float32)


def _bake_atlas(tiles_dict, prefix, out_dir=ATLAS_DIR, res=2048, samples=8, seed_offset=0):
    """
    Assembles a 4x4 2048x2048 PBR texture atlas and passes a grooved 4x4 board
    through Cycles CPU AO bake for authentic raytraced border occlusion:
      - <prefix>_Albedo.png   (sRGB)
      - <prefix>_Normal.png   (Non-Color, Tangent-Space OpenGL +X/+Y/+Z)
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
        t_alb, t_nrm, t_met, t_rgh, t_ao, t_curv = _make_tile_maps_v5(
            tname, res=tile_res, seed=211 + seed_offset + idx * 43
        )
        y0, y1 = row * tile_res, (row + 1) * tile_res
        x0, x1 = col * tile_res, (col + 1) * tile_res
        alb_lin[y0:y1, x0:x1] = t_alb
        norm_rgb[y0:y1, x0:x1] = t_nrm
        met_map[y0:y1, x0:x1] = t_met
        ao_map[y0:y1, x0:x1] = t_ao
        curv_map[y0:y1, x0:x1] = t_curv
        rgh_map[y0:y1, x0:x1] = t_rgh

    # Cycles CPU AO bake pass over a 4x4 grooved relief board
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
    mesh = bpy.data.meshes.new("_BakeBoardV5")
    bm.to_mesh(mesh)
    bm.free()
    board = bpy.data.objects.new("_BakeBoardV5", mesh)
    scene.collection.objects.link(board)

    # Raised seam dividers between atlas cells (narrower than UV_PAD so interiors stay pristine)
    for k in range(GRID_N + 1):
        pos = -2.0 + k * 1.0
        for horiz in (True, False):
            dbm = bmesh.new()
            bmesh.ops.create_cube(dbm, size=1.0)
            sz = Vector((4.04, 0.024, 0.036)) if horiz else Vector((0.024, 4.04, 0.036))
            bmesh.ops.scale(dbm, vec=sz, verts=dbm.verts)
            bmesh.ops.bevel(dbm, geom=list(dbm.edges), offset=0.005, segments=1, profile=0.5, affect="EDGES", clamp_overlap=True)
            dm = bpy.data.meshes.new(f"_DivV5_{k}_{horiz}")
            dbm.to_mesh(dm)
            dbm.free()
            do = bpy.data.objects.new(f"_DivV5_{k}_{horiz}", dm)
            do.location = Vector((0.0, pos, 0.018)) if horiz else Vector((pos, 0.0, 0.018))
            scene.collection.objects.link(do)

    bake_res = res // 2
    bake_img = bpy.data.images.new("_CyclesAOV5", width=bake_res, height=bake_res, alpha=False)
    bake_img.colorspace_settings.name = "Non-Color"
    mat = bpy.data.materials.new("_BakeBoardMatV5")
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
    ao_half = _read_image_rgba(bake_img, bake_res)[:, :, 0]
    bpy.data.images.remove(bake_img)

    ao_cycles_2k = _upsample_2x_smooth(ao_half)
    ao_final = np.clip(ao_map * (0.74 + 0.26 * ao_cycles_2k), 0.25, 1.0)
    alb_baked_srgb = _linear_to_srgb_np(alb_lin * (0.82 + 0.18 * ao_final)[:, :, None])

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

    print(f"[PROP BAKER v5] Baked 2K atlas -> {alb_path}, {nrm_path}, {msk_path}")
    return alb_path, nrm_path, msk_path


def bake_all_prop_atlases_v5(out_dir=ATLAS_DIR, res=2048):
    int_ = _bake_atlas(INT_V5_TILES, PREFIX_INT_V5, out_dir=out_dir, res=res, samples=8, seed_offset=0)
    ext = _bake_atlas(EXT_V5_TILES, PREFIX_EXT_V5, out_dir=out_dir, res=res, samples=8, seed_offset=1000)
    nat = _bake_atlas(NATURE_V5_TILES, PREFIX_NATURE_V5, out_dir=out_dir, res=res, samples=8, seed_offset=2000)
    return int_, ext, nat


# ---------------------------------------------------------------------------
# Pure-NumPy 5x7 Bitmap Font Renderer for Look-Dev Contact Sheet Labels
# ---------------------------------------------------------------------------

_FONT_5X7 = {
    " ": ("00000", "00000", "00000", "00000", "00000", "00000", "00000"),
    "A": ("01110", "10001", "10001", "11111", "10001", "10001", "10001"),
    "B": ("11110", "10001", "10001", "11110", "10001", "10001", "11110"),
    "C": ("01110", "10001", "10000", "10000", "10000", "10001", "01110"),
    "D": ("11110", "10001", "10001", "10001", "10001", "10001", "11110"),
    "E": ("11111", "10000", "10000", "11110", "10000", "10000", "11111"),
    "F": ("11111", "10000", "10000", "11110", "10000", "10000", "10000"),
    "G": ("01110", "10001", "10000", "10111", "10001", "10001", "01111"),
    "H": ("10001", "10001", "10001", "11111", "10001", "10001", "10001"),
    "I": ("01110", "00100", "00100", "00100", "00100", "00100", "01110"),
    "J": ("00111", "00010", "00010", "00010", "10010", "10010", "01100"),
    "K": ("10001", "10010", "10100", "11000", "10100", "10010", "10001"),
    "L": ("10000", "10000", "10000", "10000", "10000", "10000", "11111"),
    "M": ("10001", "11011", "10101", "10101", "10001", "10001", "10001"),
    "N": ("10001", "11001", "10101", "10011", "10001", "10001", "10001"),
    "O": ("01110", "10001", "10001", "10001", "10001", "10001", "01110"),
    "P": ("11110", "10001", "10001", "11110", "10000", "10000", "10000"),
    "Q": ("01110", "10001", "10001", "10001", "10101", "10010", "01101"),
    "R": ("11110", "10001", "10001", "11110", "10100", "10010", "10001"),
    "S": ("01111", "10000", "10000", "01110", "00001", "00001", "11110"),
    "T": ("11111", "00100", "00100", "00100", "00100", "00100", "00100"),
    "U": ("10001", "10001", "10001", "10001", "10001", "10001", "01110"),
    "V": ("10001", "10001", "10001", "10001", "10001", "01010", "00100"),
    "W": ("10001", "10001", "10001", "10101", "10101", "11011", "10001"),
    "X": ("10001", "10001", "01010", "00100", "01010", "10001", "10001"),
    "Y": ("10001", "10001", "01010", "00100", "00100", "00100", "00100"),
    "Z": ("11111", "00001", "00010", "00100", "01000", "10000", "11111"),
    "0": ("01110", "10001", "10011", "10101", "11001", "10001", "01110"),
    "1": ("00100", "01100", "00100", "00100", "00100", "00100", "01110"),
    "2": ("01110", "10001", "00001", "00110", "01000", "10000", "11111"),
    "3": ("11110", "00001", "00001", "01110", "00001", "00001", "11110"),
    "4": ("00010", "00110", "01010", "10010", "11111", "00010", "00010"),
    "5": ("11111", "10000", "11110", "00001", "00001", "10001", "01110"),
    "6": ("01110", "10000", "11110", "10001", "10001", "10001", "01110"),
    "7": ("11111", "00001", "00010", "00100", "01000", "01000", "01000"),
    "8": ("01110", "10001", "10001", "01110", "10001", "10001", "01110"),
    "9": ("01110", "10001", "10001", "01111", "00001", "00010", "01100"),
    "_": ("00000", "00000", "00000", "00000", "00000", "00000", "11111"),
    "-": ("00000", "00000", "00000", "11111", "00000", "00000", "00000"),
    ".": ("00000", "00000", "00000", "00000", "00000", "01100", "01100"),
    ":": ("00000", "01100", "01100", "00000", "01100", "01100", "00000"),
    "/": ("00001", "00010", "00010", "00100", "01000", "01000", "10000"),
    "(": ("00010", "00100", "01000", "01000", "01000", "00100", "00010"),
    ")": ("01000", "00100", "00010", "00010", "00010", "00100", "01000"),
}


def _draw_label_bar_np(cell, text, bar_h=28, scale=2):
    """Draws a crisp dark footer bar with white 5x7 bitmap text in pure NumPy (Blender row-0 = bottom)."""
    h, w, _ = cell.shape
    y_bot = 2
    y_top = min(h - 2, y_bot + bar_h)
    cell[y_bot:y_top, 2:w - 2, :3] = cell[y_bot:y_top, 2:w - 2, :3] * 0.14 + np.array([0.045, 0.052, 0.068], dtype=np.float32) * 0.86
    cell[y_top:y_top + 1, 2:w - 2, :3] = np.array([0.26, 0.30, 0.36], dtype=np.float32)

    msg = str(text).upper()
    stride = 6 * scale
    max_chars = max(1, (w - 24) // stride)
    if len(msg) > max_chars:
        msg = msg[:max_chars]

    text_w = len(msg) * stride - scale
    x_cur = max(10, (w - text_w) // 2)
    glyph_h = 7 * scale
    y_glyph_top = y_bot + (bar_h + glyph_h) // 2 - 1

    color = np.array([0.94, 0.96, 0.98], dtype=np.float32)
    for ch in msg:
        glyph = _FONT_5X7.get(ch, _FONT_5X7[" "])
        for gr, row_bits in enumerate(glyph):
            py_hi = y_glyph_top - gr * scale
            py_lo = py_hi - scale + 1
            if py_lo < y_bot or py_hi >= y_top:
                continue
            for gc, bit in enumerate(row_bits):
                if bit == "1":
                    px_lo = x_cur + gc * scale
                    px_hi = px_lo + scale
                    if px_lo >= 2 and px_hi <= w - 2:
                        cell[py_lo:py_hi + 1, px_lo:px_hi, :3] = color
        x_cur += stride


# ---------------------------------------------------------------------------
# Look-Dev Material Wiring & Cycles Studio Contact Sheet Renderer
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


def wire_lookdev_materials_v5(atlas_dir=ATLAS_DIR):
    """Wires all 3 V5 Cycles atlases + calls prop_v4_baker.wire_lookdev_materials() for shared ZSE mats."""
    if SCRIPT_DIR not in sys.path:
        sys.path.insert(0, SCRIPT_DIR)
    import prop_v4_baker

    prop_v4_baker.wire_lookdev_materials(atlas_dir=prop_v4_baker.ATLAS_DIR)

    v5_map = {
        MAT_INT_V5: PREFIX_INT_V5,
        MAT_EXT_V5: PREFIX_EXT_V5,
        MAT_NATURE_V5: PREFIX_NATURE_V5,
    }
    for mat in bpy.data.materials:
        prefix = v5_map.get(mat.name)
        if prefix is None:
            continue
        _wire_pbr_atlas_mat(
            mat,
            os.path.join(atlas_dir, f"{prefix}_Albedo.png"),
            os.path.join(atlas_dir, f"{prefix}_Normal.png"),
            os.path.join(atlas_dir, f"{prefix}_MaskMap.png"),
        )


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


def render_lookdev_sheet_v5(items, out_path, cols=4, cell_w=560, cell_h=380, samples=20, atlas_dir=ATLAS_DIR):
    """
    Renders a Cycles CPU AgX studio contact sheet with crisp dark bottom label bars and
    readable white 5x7 bitmap labels (pure NumPy, zero PIL).
    Each item dict: {"fbx": path, "label": name, "yaw_deg": 32, "pitch_deg": 22, "dist_mul": 3.15, "suspend": False}
    """
    n = len(items)
    if n == 0:
        return
    rows = (n + cols - 1) // cols
    sheet_w = cols * cell_w
    sheet_h = rows * cell_h
    sheet = np.full((sheet_h, sheet_w, 4), 0.13, dtype=np.float32)
    sheet[:, :, 3] = 1.0
    tmp_cell = os.path.join(REPO_ROOT, "Temp", f"_tmp_prop_v5_cell_{os.getpid()}.png")
    os.makedirs(os.path.dirname(tmp_cell), exist_ok=True)

    for idx, item in enumerate(items):
        fbx_path = item["fbx"]
        label = item.get("label") or os.path.splitext(os.path.basename(fbx_path))[0]
        if not os.path.exists(fbx_path):
            print(f"[LOOKDEV v5] Missing {fbx_path}, skipping cell {idx}")
            continue

        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=os.path.abspath(fbx_path))
        meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
        if not meshes:
            continue
        wire_lookdev_materials_v5(atlas_dir=atlas_dir)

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

        world = bpy.data.worlds.new("_PropLookdevV5World")
        world.use_nodes = True
        bg = world.node_tree.nodes.get("Background")
        if bg:
            bg.inputs["Color"].default_value = (0.20, 0.22, 0.25, 1.0)
            bg.inputs["Strength"].default_value = 0.72
        scene.world = world

        floor_z = mn.z - (0.35 if item.get("suspend", False) else 0.0)
        bm = bmesh.new()
        bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=radius * 8.0)
        fm = bpy.data.meshes.new("_StudioFloorV5")
        bm.to_mesh(fm)
        bm.free()
        floor = bpy.data.objects.new("_StudioFloorV5", fm)
        floor.location = Vector((center.x, center.y, floor_z))
        scene.collection.objects.link(floor)
        fmat = bpy.data.materials.new("_StudioFloorMatV5")
        fmat.use_nodes = True
        fbsdf = fmat.node_tree.nodes.get("Principled BSDF")
        if fbsdf:
            fbsdf.inputs["Base Color"].default_value = (0.23, 0.24, 0.26, 1.0)
            fbsdf.inputs["Roughness"].default_value = 0.78
        floor.data.materials.append(fmat)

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

        yaw = math.radians(item.get("yaw_deg", 32.0))
        pitch = math.radians(item.get("pitch_deg", 22.0))
        cam_data = bpy.data.cameras.new("_CamV5")
        cam_data.lens = 50.0
        cam_data.clip_start = 0.02
        cam_data.clip_end = 100.0
        cam_obj = bpy.data.objects.new("_CamV5", cam_data)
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

        _draw_label_bar_np(cell, label, bar_h=28, scale=2)

        # Crisp 2px outer cell frame
        cell[:2, :, :3] = 0.06
        cell[-2:, :, :3] = 0.06
        cell[:, :2, :3] = 0.06
        cell[:, -2:, :3] = 0.06

        r = idx // cols
        c = idx % cols
        y_top = sheet_h - (r + 1) * cell_h
        x_left = c * cell_w
        sheet[y_top:y_top + cell_h, x_left:x_left + cell_w] = cell
        print(f"[LOOKDEV v5] Rendered cell {idx + 1}/{n}: {label}")

    if os.path.exists(tmp_cell):
        try:
            os.remove(tmp_cell)
        except Exception:
            pass

    _save_rgba_png(sheet, out_path, colorspace="sRGB", alpha=False)
    print(f"[LOOKDEV v5] Saved contact sheet -> {out_path} ({sheet_w}x{sheet_h})")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--bake-all", action="store_true")
    parser.add_argument("--res", type=int, default=2048)
    args, _ = parser.parse_known_args(argv)
    if args.bake_all or not argv:
        bake_all_prop_atlases_v5(ATLAS_DIR, res=args.res)


if __name__ == "__main__":
    main()
