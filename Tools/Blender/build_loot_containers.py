"""
ZSE — Single-Owner Blender 5.0 Builder: 25 Realistic German/European Loot Container Props (Issue #188 + V2 Overhaul).
Sole owner of all 25 Prop_Loot_*.fbx assets under Assets/_Project/Art/Models/Props/
and their shared 2K PBR atlas under Assets/_Project/Art/Textures/Props/:
  - T_Prop_Loot_Atlas_Albedo.png   (2048x2048 sRGB)
  - T_Prop_Loot_Atlas_Normal.png   (2048x2048 Non-Color OpenGL Tangent-Space)
  - T_Prop_Loot_Atlas_MaskMap.png  (2048x2048 Linear RGBA: R=Metallic, G=AO, B=Curvature, A=Smoothness)

Coordinate Contract (matching ZSE InteriorProps / Unity FBX import):
  - Back side at Blender +Y -> Front side faces Blender -Y -> Unity +Z.
  - Floor pivot at (0, 0, 0), strictly grounded at min Z == 0.0 (Unity min Y == 0.0).
  - Blender 5.0: ALWAYS pass explicit profile=0.5 to bmesh.ops.bevel(...).
  - Call bpy.context.view_layer.update() before reading/setting obj.matrix_world.

Run:
  "C:\\Program Files\\Blender Foundation\\Blender 5.0\\blender.exe" --background --python Tools/Blender/build_loot_containers.py -- --all --lookdev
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
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import prop_v4_baker as baker

DEFAULT_MODEL_OUT = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Props")
DEFAULT_TEX_OUT = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "Props")
ATLAS_PREFIX = "T_Prop_Loot_Atlas"
MAT_ATLAS_NAME = "Mat_Prop_Loot_Atlas"

# 4x4 atlas grid (row=0 bottom V=0.00..0.25, row=3 top V=0.75..1.00)
LOOT_TILES = {
    "STEEL_OFFICE_GREY": (0, 0),
    "STEEL_LOCKER_BLUEGREY": (1, 0),
    "STEEL_DARK_SAFE": (2, 0),
    "STAINLESS_BRUSHED": (3, 0),
    "MED_WHITE_ENAMEL": (0, 1),
    "MED_RED_CROSS": (1, 1),
    "MIL_OLIVE_DRAB": (2, 1),
    "TOOL_RED_ENAMEL": (3, 1),
    "WOOD_OAK_WARM": (0, 2),
    "WOOD_CREAM_SHAKER": (1, 2),
    "CARDBOARD_KRAFT": (2, 2),
    "RUBBER_DARK": (3, 2),
    "HAZARD_YELLOW": (0, 3),
    "CHEM_BLUE_DRUM": (1, 3),
    "SCREEN_UI_DARK": (2, 3),
    "LABELS_PAPER_INDEX": (3, 3),
}


# ---------------------------------------------------------------------------
# Procedural 2K PBR Atlas Baker (pure Blender 5.0 + NumPy, zero PIL)
# ---------------------------------------------------------------------------

def _col_lerp(c0, c1, t):
    t = np.clip(t, 0.0, 1.0)[:, :, None]
    return (
        np.array(c0, dtype=np.float32)[None, None, :] * (1.0 - t)
        + np.array(c1, dtype=np.float32)[None, None, :] * t
    )


def _make_loot_tile(kind, res=512, seed=1):
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) / float(res)
    n_lo = baker._fbm_tileable_np(res, 5, octaves=4, seed=seed)
    n_md = baker._fbm_tileable_np(res, 15, octaves=4, seed=seed + 19)
    n_hi = baker._fbm_tileable_np(res, 42, octaves=3, seed=seed + 59)
    n_st = baker._fbm_tileable_np(res, 6, octaves=4, seed=seed + 97, stretch_x=0.30, stretch_y=3.0)
    edge = baker._edge_wear_mask(res, res)

    rust_col = np.array([0.21, 0.078, 0.032], dtype=np.float32)
    grime_col = np.array([0.075, 0.070, 0.058], dtype=np.float32)
    bare_steel = np.array([0.46, 0.48, 0.50], dtype=np.float32)

    alb = np.full((res, res, 3), 0.35, dtype=np.float32)
    h = 0.5 + (n_md - 0.5) * 0.25 + (n_hi - 0.5) * 0.15
    met = np.zeros((res, res), dtype=np.float32)
    rgh = np.full((res, res), 0.55, dtype=np.float32)
    n_str = 2.1

    if kind == "STEEL_OFFICE_GREY":
        # Classic German DIN powder-coated light beige-grey office steel (muted worn RAL 7032/7035)
        alb = _col_lerp((0.26, 0.27, 0.245), (0.37, 0.38, 0.35), n_lo * 0.6 + n_hi * 0.4)
        grime = baker._smoothstep(0.56, 0.88, n_st) * 0.28 + edge * 0.18
        alb = alb * (1.0 - grime[:, :, None]) + grime_col * grime[:, :, None]
        chip = baker._smoothstep(0.75, 0.92, edge * 0.72 + n_md * 0.42) * 0.42
        alb = alb * (1.0 - chip[:, :, None]) + bare_steel * chip[:, :, None]
        met = 0.35 + chip * 0.50
        rgh = 0.42 + n_md * 0.16 + grime * 0.22 - chip * 0.18
        h = 0.55 + n_hi * 0.14 - chip * 0.18
        n_str = 1.7

    elif kind == "STEEL_LOCKER_BLUEGREY":
        alb = _col_lerp((0.20, 0.245, 0.285), (0.29, 0.345, 0.39), n_lo * 0.6 + n_md * 0.4)
        scuff = baker._smoothstep(0.68, 0.92, edge * 0.7 + n_hi * 0.45) * 0.45
        rust = baker._smoothstep(0.76, 0.94, n_lo * 0.55 + edge * 0.55) * 0.28
        alb = alb * (1.0 - scuff[:, :, None]) + bare_steel * scuff[:, :, None] * 0.65
        alb = alb * (1.0 - rust[:, :, None]) + rust_col * rust[:, :, None]
        met = 0.52 + scuff * 0.30 - rust * 0.40
        rgh = 0.38 + n_md * 0.18 + rust * 0.34 - scuff * 0.14
        h = 0.52 + n_hi * 0.18 + rust * 0.16
        n_str = 1.9

    elif kind == "STEEL_DARK_SAFE":
        alb = _col_lerp((0.065, 0.072, 0.080), (0.125, 0.135, 0.148), n_lo * 0.55 + n_md * 0.45)
        wear = np.clip(edge * 0.62 + baker._smoothstep(0.74, 0.92, n_hi) * 0.22, 0.0, 1.0)
        alb = alb * (1.0 - wear[:, :, None] * 0.38) + bare_steel * (wear[:, :, None] * 0.38)
        met = np.full((res, res), 0.78, dtype=np.float32)
        rgh = 0.36 + n_md * 0.18 - wear * 0.12
        h = 0.5 + (n_hi - 0.5) * 0.24
        n_str = 1.9

    elif kind == "STAINLESS_BRUSHED":
        brush = baker._fbm_tileable_np(res, 18, octaves=3, seed=seed + 7, stretch_x=0.16, stretch_y=4.5)
        alb = _col_lerp((0.52, 0.54, 0.56), (0.68, 0.70, 0.72), brush * 0.72 + n_lo * 0.28)
        met = np.full((res, res), 0.93, dtype=np.float32)
        rgh = 0.20 + brush * 0.16 + n_md * 0.08
        h = brush * 0.30 + 0.5
        n_str = 1.25

    elif kind == "MED_WHITE_ENAMEL":
        alb = _col_lerp((0.56, 0.59, 0.58), (0.68, 0.70, 0.68), n_lo * 0.65 + n_hi * 0.35)
        grime = baker._smoothstep(0.58, 0.90, n_st) * 0.22 + edge * 0.16
        alb = alb * (1.0 - grime[:, :, None]) + np.array([0.30, 0.31, 0.27]) * grime[:, :, None]
        met = np.full((res, res), 0.14, dtype=np.float32)
        rgh = 0.26 + n_md * 0.12 + grime * 0.28
        h = 0.6 + n_hi * 0.08
        n_str = 1.25

    elif kind == "MED_RED_CROSS":
        alb, h_b, met, rgh, _, _ = _make_loot_tile("MED_WHITE_ENAMEL", res=res, seed=seed + 3)
        dx = np.abs(xx - 0.5)
        dy = np.abs(yy - 0.5)
        # Subtle dark border ring + bold red cross emblem centered cleanly inside tile pad
        border = (((dx > 0.40) & (dx < 0.435) & (dy < 0.435)) | ((dy > 0.40) & (dy < 0.435) & (dx < 0.435))).astype(np.float32)
        cross = (((dx < 0.095) & (dy < 0.285)) | ((dy < 0.095) & (dx < 0.285))).astype(np.float32)
        cross_wear = cross * (0.88 + 0.12 * n_md)
        alb = alb * (1.0 - border[:, :, None] * 0.65) + np.array([0.48, 0.07, 0.06]) * (border[:, :, None] * 0.65)
        alb = alb * (1.0 - cross_wear[:, :, None]) + np.array([0.58, 0.055, 0.052]) * cross_wear[:, :, None]
        rgh = np.clip(rgh + cross_wear * 0.08, 0.15, 0.90)
        h = h_b + cross_wear * 0.09
        n_str = 1.5

    elif kind == "MIL_OLIVE_DRAB":
        alb = _col_lerp((0.085, 0.112, 0.052), (0.145, 0.175, 0.088), n_lo * 0.65 + n_md * 0.35)
        dust = baker._smoothstep(0.58, 0.88, n_st) * 0.30
        wear = baker._smoothstep(0.72, 0.92, edge * 0.72 + n_hi * 0.40) * 0.42
        alb = alb * (1.0 - dust[:, :, None]) + grime_col * dust[:, :, None]
        alb = alb * (1.0 - wear[:, :, None]) + bare_steel * wear[:, :, None] * 0.55
        met = 0.32 + wear * 0.45
        rgh = 0.54 + n_md * 0.16 + dust * 0.18 - wear * 0.20
        h = 0.52 + n_md * 0.20 + n_hi * 0.14
        n_str = 2.3

    elif kind == "TOOL_RED_ENAMEL":
        alb = _col_lerp((0.28, 0.040, 0.030), (0.44, 0.068, 0.046), n_lo * 0.65 + n_md * 0.35)
        oil = baker._smoothstep(0.60, 0.90, n_st) * 0.32
        chip = baker._smoothstep(0.74, 0.92, edge * 0.75 + n_hi * 0.42) * 0.48
        alb = alb * (1.0 - oil[:, :, None]) + grime_col * oil[:, :, None]
        alb = alb * (1.0 - chip[:, :, None]) + bare_steel * chip[:, :, None] * 0.60
        met = 0.30 + chip * 0.55
        rgh = 0.28 + n_md * 0.14 + oil * 0.26 - chip * 0.10
        h = 0.55 + n_hi * 0.15 - chip * 0.18
        n_str = 1.9

    elif kind == "WOOD_OAK_WARM":
        grain = baker._fbm_tileable_np(res, 10, octaves=4, seed=seed + 11, stretch_x=0.22, stretch_y=3.2)
        rings = np.sin((yy * 14.0 + grain * 4.2) * math.pi) * 0.5 + 0.5
        seam = baker._smoothstep(0.025, 0.0, np.abs((yy * 4.0) % 1.0 - 0.02))
        alb = _col_lerp((0.29, 0.195, 0.112), (0.48, 0.34, 0.205), rings * 0.55 + grain * 0.45)
        alb *= (1.0 - seam * 0.42)[:, :, None]
        rgh = 0.46 + rings * 0.14 + seam * 0.26
        h = rings * 0.32 + n_hi * 0.18 - seam * 0.52
        n_str = 2.4

    elif kind == "WOOD_CREAM_SHAKER":
        alb = _col_lerp((0.58, 0.555, 0.495), (0.69, 0.665, 0.605), n_lo * 0.65 + n_hi * 0.35)
        chip = baker._smoothstep(0.76, 0.92, edge * 0.68 + n_md * 0.44) * 0.40
        alb = alb * (1.0 - chip[:, :, None]) + np.array([0.32, 0.26, 0.19]) * chip[:, :, None]
        rgh = 0.44 + n_md * 0.14 + chip * 0.32
        h = 0.60 + n_hi * 0.14 - chip * 0.30
        n_str = 1.7

    elif kind == "CARDBOARD_KRAFT":
        flute = np.sin(xx * 60.0 * math.pi) * 0.5 + 0.5
        alb = _col_lerp((0.31, 0.222, 0.142), (0.43, 0.325, 0.212), n_lo * 0.65 + flute * 0.35)
        tape = baker._smoothstep(0.065, 0.048, np.abs(yy - 0.5)) * 0.72
        alb = alb * (1.0 - tape[:, :, None]) + np.array([0.49, 0.40, 0.245]) * tape[:, :, None]
        stain = baker._smoothstep(0.62, 0.88, n_st) * 0.25
        alb *= (1.0 - stain * 0.45)[:, :, None]
        rgh = 0.86 * (1.0 - tape) + 0.34 * tape
        h = flute * 0.26 + n_hi * 0.36 + tape * 0.18
        n_str = 2.3

    elif kind == "RUBBER_DARK":
        alb = _col_lerp((0.032, 0.033, 0.036), (0.072, 0.072, 0.076), n_md * 0.5 + n_hi * 0.5)
        dust = baker._smoothstep(0.68, 0.94, n_lo) * 0.22
        alb = alb * (1.0 - dust[:, :, None]) + np.array([0.16, 0.15, 0.13]) * dust[:, :, None]
        rgh = 0.78 + n_hi * 0.14
        h = 0.5 + n_hi * 0.26
        n_str = 2.4

    elif kind == "HAZARD_YELLOW":
        alb = _col_lerp((0.64, 0.44, 0.032), (0.83, 0.61, 0.055), n_lo * 0.65 + n_md * 0.35)
        diag = ((xx + yy) * 6.0) % 1.0
        stripe_band = ((yy < 0.18) & (diag < 0.48)).astype(np.float32)
        alb = alb * (1.0 - stripe_band[:, :, None]) + np.array([0.045, 0.045, 0.048]) * stripe_band[:, :, None]
        grime = baker._smoothstep(0.64, 0.90, n_st) * 0.24
        alb = alb * (1.0 - grime[:, :, None]) + grime_col * grime[:, :, None]
        met = np.full((res, res), 0.18, dtype=np.float32)
        rgh = 0.36 + grime * 0.28 + n_md * 0.12
        h = 0.55 + n_hi * 0.14
        n_str = 1.9

    elif kind == "CHEM_BLUE_DRUM":
        alb = _col_lerp((0.045, 0.125, 0.32), (0.095, 0.215, 0.46), n_lo * 0.65 + n_md * 0.35)
        streaks = baker._smoothstep(0.62, 0.90, n_st) * 0.34
        rust = baker._smoothstep(0.70, 0.92, n_md * 0.55 + edge * 0.45) * 0.38
        alb = alb * (1.0 - streaks[:, :, None]) + grime_col * streaks[:, :, None]
        alb = alb * (1.0 - rust[:, :, None]) + rust_col * rust[:, :, None]
        met = 0.42 * (1.0 - rust * 0.65)
        rgh = 0.36 + streaks * 0.28 + rust * 0.34
        h = 0.54 + n_md * 0.20 + rust * 0.24
        n_str = 2.4

    elif kind == "SCREEN_UI_DARK":
        alb = _col_lerp((0.015, 0.032, 0.048), (0.035, 0.072, 0.098), n_lo * 0.5 + yy * 0.5)
        grid_x = (np.abs(np.sin(xx * 18.0 * math.pi)) > 0.96).astype(np.float32) * 0.16
        bars = ((yy > 0.22) & (yy < 0.78) & (xx > 0.10) & (xx < 0.88) & (np.sin(yy * 28.0 * math.pi) > 0.55)).astype(np.float32)
        bars *= baker._smoothstep(0.32, 0.65, n_md)
        header = ((yy > 0.80) & (yy < 0.88) & (xx > 0.08) & (xx < 0.92)).astype(np.float32)
        alb += np.array([0.05, 0.28, 0.34]) * bars[:, :, None]
        alb += np.array([0.04, 0.20, 0.24]) * grid_x[:, :, None]
        alb = alb * (1.0 - header[:, :, None] * 0.65) + np.array([0.08, 0.38, 0.36]) * (header[:, :, None] * 0.65)
        # Status LED bar along bottom left
        led = ((yy > 0.08) & (yy < 0.14) & (xx > 0.10) & (xx < 0.26)).astype(np.float32)
        alb = alb * (1.0 - led[:, :, None]) + np.array([0.12, 0.62, 0.26]) * led[:, :, None]
        met = np.full((res, res), 0.10, dtype=np.float32)
        rgh = np.full((res, res), 0.14, dtype=np.float32)
        h = np.full((res, res), 0.65, dtype=np.float32)
        n_str = 0.6

    elif kind == "LABELS_PAPER_INDEX":
        alb = _col_lerp((0.68, 0.66, 0.60), (0.80, 0.78, 0.72), n_lo * 0.65 + n_hi * 0.35)
        # Outer thin border frame + simulated German archive/shipping lines
        frame = (((xx < 0.07) | (xx > 0.93) | (yy < 0.08) | (yy > 0.92))).astype(np.float32) * 0.20
        lines = ((np.sin(yy * 46.0 * math.pi) > 0.38) & (xx > 0.12) & (xx < 0.86) & (yy > 0.14) & (yy < 0.72)).astype(np.float32)
        lines *= baker._smoothstep(0.28, 0.64, n_md)
        hdr = ((yy > 0.76) & (yy < 0.86) & (xx > 0.12) & (xx < 0.74)).astype(np.float32)
        alb = alb * (1.0 - frame[:, :, None]) + np.array([0.18, 0.18, 0.19]) * frame[:, :, None]
        alb = alb * (1.0 - lines[:, :, None] * 0.62) + np.array([0.09, 0.09, 0.10]) * (lines[:, :, None] * 0.62)
        alb = alb * (1.0 - hdr[:, :, None] * 0.72) + np.array([0.15, 0.24, 0.38]) * (hdr[:, :, None] * 0.72)
        rgh = 0.82 + n_hi * 0.10
        h = 0.55 + n_hi * 0.10
        n_str = 1.2

    normal = baker._height_to_normal_np(h, strength=n_str)
    ao, curv = baker._height_to_ao_and_curv(h, ao_strength=0.45)
    return (
        np.clip(alb, 0.0, 1.0),
        h.astype(np.float32),
        np.clip(met, 0.0, 1.0).astype(np.float32),
        np.clip(rgh, 0.08, 0.98).astype(np.float32),
        (ao, curv),
        normal,
    )


def bake_loot_atlas(tex_dir=DEFAULT_TEX_OUT, res=2048, samples=6):
    tile_res = res // 4
    alb_lin = np.zeros((res, res, 3), dtype=np.float32)
    norm_rgb = np.zeros((res, res, 3), dtype=np.float32)
    met_map = np.zeros((res, res), dtype=np.float32)
    ao_map = np.ones((res, res), dtype=np.float32)
    curv_map = np.full((res, res), 0.5, dtype=np.float32)
    rgh_map = np.full((res, res), 0.55, dtype=np.float32)

    for idx, (tname, (col, row)) in enumerate(LOOT_TILES.items()):
        t_alb, _t_h, t_met, t_rgh, (t_ao, t_curv), t_nrm = _make_loot_tile(tname, res=tile_res, seed=307 + idx * 41)
        y0, y1 = row * tile_res, (row + 1) * tile_res
        x0, x1 = col * tile_res, (col + 1) * tile_res
        alb_lin[y0:y1, x0:x1] = t_alb
        norm_rgb[y0:y1, x0:x1] = t_nrm
        met_map[y0:y1, x0:x1] = t_met
        ao_map[y0:y1, x0:x1] = t_ao
        curv_map[y0:y1, x0:x1] = t_curv
        rgh_map[y0:y1, x0:x1] = t_rgh

    # Cycles CPU border-AO pass matching prop_v4_baker.py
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
    mesh = bpy.data.meshes.new("_LootBakeBoard")
    bm.to_mesh(mesh)
    bm.free()
    board = bpy.data.objects.new("_LootBakeBoard", mesh)
    scene.collection.objects.link(board)

    for k in range(5):
        pos = -2.0 + k * 1.0
        for horiz in (True, False):
            dbm = bmesh.new()
            bmesh.ops.create_cube(dbm, size=1.0)
            sz = Vector((4.04, 0.028, 0.04)) if horiz else Vector((0.028, 4.04, 0.04))
            bmesh.ops.scale(dbm, vec=sz, verts=dbm.verts)
            bmesh.ops.bevel(dbm, geom=list(dbm.edges), offset=0.006, segments=1, profile=0.5, affect="EDGES", clamp_overlap=True)
            dm = bpy.data.meshes.new(f"_LootDiv_{k}_{horiz}")
            dbm.to_mesh(dm)
            dbm.free()
            do = bpy.data.objects.new(f"_LootDiv_{k}_{horiz}", dm)
            do.location = Vector((0.0, pos, 0.02)) if horiz else Vector((pos, 0.0, 0.02))
            scene.collection.objects.link(do)

    bake_img = bpy.data.images.new("_LootCyclesAO", width=1024, height=1024, alpha=False)
    bake_img.colorspace_settings.name = "Non-Color"
    mat = bpy.data.materials.new("_LootBakeBoardMat")
    mat.use_nodes = True
    tnode = mat.node_tree.nodes.new("ShaderNodeTexImage")
    tnode.image = bake_img
    mat.node_tree.nodes.active = tnode
    board.data.materials.append(mat)

    bpy.ops.object.select_all(action="DESELECT")
    board.select_set(True)
    bpy.context.view_layer.objects.active = board
    scene.render.bake.margin = 4
    scene.render.bake.use_clear = True
    scene.render.bake.use_selected_to_active = False
    bpy.ops.object.bake(type="AO")
    ao_1k = baker._read_image_rgba(bake_img, 1024)[:, :, 0]
    bpy.data.images.remove(bake_img)

    ao_cycles_2k = np.repeat(np.repeat(ao_1k, 2, axis=0), 2, axis=1)
    ao_final = np.clip(ao_map * (0.76 + 0.24 * ao_cycles_2k), 0.28, 1.0)
    alb_srgb = baker._linear_to_srgb_np(alb_lin * (0.82 + 0.18 * ao_final)[:, :, None])

    os.makedirs(tex_dir, exist_ok=True)
    alb_path = os.path.join(tex_dir, f"{ATLAS_PREFIX}_Albedo.png")
    nrm_path = os.path.join(tex_dir, f"{ATLAS_PREFIX}_Normal.png")
    msk_path = os.path.join(tex_dir, f"{ATLAS_PREFIX}_MaskMap.png")

    alb_rgba = np.ones((res, res, 4), dtype=np.float32)
    alb_rgba[:, :, :3] = alb_srgb
    baker._save_rgba_png(alb_rgba, alb_path, colorspace="sRGB", alpha=False)

    nrm_rgba = np.ones((res, res, 4), dtype=np.float32)
    nrm_rgba[:, :, :3] = np.clip(norm_rgb, 0.0, 1.0)
    baker._save_rgba_png(nrm_rgba, nrm_path, colorspace="Non-Color", alpha=False)

    msk_rgba = np.ones((res, res, 4), dtype=np.float32)
    msk_rgba[:, :, 0] = met_map
    msk_rgba[:, :, 1] = ao_final
    msk_rgba[:, :, 2] = curv_map
    msk_rgba[:, :, 3] = np.clip(1.0 - rgh_map, 0.02, 0.98)
    baker._save_rgba_png(msk_rgba, msk_path, colorspace="Non-Color", alpha=True)

    print(f"[LOOT ATLAS] Baked 2K PBR atlas -> {alb_path}, {nrm_path}, {msk_path}")
    return alb_path, nrm_path, msk_path


# ---------------------------------------------------------------------------
# Geometry & Export Helpers (Single Shared Material Mat_Prop_Loot_Atlas)
# ---------------------------------------------------------------------------

def _new_scene(tex_dir=DEFAULT_TEX_OUT):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mat = bpy.data.materials.new(name=MAT_ATLAS_NAME)
    alb = os.path.join(tex_dir, f"{ATLAS_PREFIX}_Albedo.png")
    nrm = os.path.join(tex_dir, f"{ATLAS_PREFIX}_Normal.png")
    msk = os.path.join(tex_dir, f"{ATLAS_PREFIX}_MaskMap.png")
    baker._wire_pbr_atlas_mat(mat, alb, nrm, msk)
    return mat


def _attach_mat(obj, mat, tile, face_fit=None):
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat
    if face_fit is not None:
        baker.apply_face_fit_atlas_uv(obj, LOOT_TILES, tile, axis=face_fit, pad=0.025)
    else:
        baker.apply_box_atlas_uv(obj, LOOT_TILES, tile, pad=0.025)


def mbox(mat, name, size, loc=(0, 0, 0), rot=(0, 0, 0), tile="STEEL_OFFICE_GREY", bevel=0.008, segs=1, face_fit=None, smooth=False):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        max_b = min(size) * 0.42
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=min(bevel, max_b), segments=segs, profile=0.5, affect="EDGES", clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    _attach_mat(obj, mat, tile, face_fit=face_fit)
    for p in obj.data.polygons:
        p.use_smooth = smooth
    return obj


def mcyl(mat, name, r1, depth, segs=14, loc=(0, 0, 0), rot=(0, 0, 0), tile="STAINLESS_BRUSHED", r2=None, smooth=True):
    if r2 is None:
        r2 = r1
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    _attach_mat(obj, mat, tile)
    for p in obj.data.polygons:
        p.use_smooth = smooth and (abs(p.normal.z) < 0.72)
    return obj


def mrod(mat, name, p0, p1, radius, segs=8, tile="RUBBER_DARK"):
    v0 = Vector(p0)
    v1 = Vector(p1)
    delta = v1 - v0
    mid = (v0 + v1) * 0.5
    quat = delta.normalized().to_track_quat("Z", "Y")
    return mcyl(mat, name, radius, delta.length, segs=segs, loc=mid, rot=quat.to_euler("XYZ"), tile=tile)


def _export_grounded(objs, filepath, mesh_name):
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    active = bpy.context.view_layer.objects.active
    active.name = mesh_name
    active.data.name = f"{mesh_name}_Mesh"

    bpy.context.view_layer.update()
    # Ground strictly so lowest vertex sits at Z == 0.0 and center XY stays intact
    mw = active.matrix_world.copy()
    min_z = min((mw @ v.co).z for v in active.data.vertices)
    if abs(min_z) > 1e-5:
        active.location.z -= min_z
        bpy.context.view_layer.update()

    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

    tris = sum(max(0, len(p.vertices) - 2) for p in active.data.polygons)
    xs = [v.co.x for v in active.data.vertices]
    ys = [v.co.y for v in active.data.vertices]
    zs = [v.co.z for v in active.data.vertices]

    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        bake_space_transform=True,
        path_mode="AUTO",
    )
    print(
        f"[LOOT FBX] {mesh_name}: tris={tris}, verts={len(active.data.vertices)}, "
        f"size=({max(xs)-min(xs):.2f} x {max(ys)-min(ys):.2f} x {max(zs)-min(zs):.2f}), "
        f"minZ={min(zs):.4f}"
    )


# ---------------------------------------------------------------------------
# 25 Authentic German/European Loot Container Builders
# ---------------------------------------------------------------------------

def build_filing_cabinet(out_dir, tex_dir):
    """Archiv-Aktenschrank: 4-drawer DIN steel filing cabinet, top drawer ajar with Leitz folders."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "BasePlinth", (0.54, 0.58, 0.055), (0, 0.01, 0.0275), tile="STEEL_DARK_SAFE", bevel=0.005),
        mbox(m, "Body", (0.56, 0.60, 1.26), (0, 0.0, 0.685), tile="STEEL_OFFICE_GREY", bevel=0.010),
        mbox(m, "TopCap", (0.57, 0.61, 0.022), (0, 0.0, 1.326), tile="STEEL_OFFICE_GREY", bevel=0.006),
        mcyl(m, "TopLock", 0.014, 0.020, 10, (0.20, -0.308, 1.255), (math.pi * 0.5, 0, 0), tile="STAINLESS_BRUSHED"),
    ]
    # 4 drawers: bottom 3 closed, top drawer pulled slightly forward with Leitz folders inside!
    drawer_zs = [0.22, 0.51, 0.80, 1.09]
    for i, dz in enumerate(drawer_zs):
        pull = -0.17 if i == 3 else 0.0
        # Open drawer side tray box for top ajar drawer
        if i == 3:
            objs.append(mbox(m, "OpenTrayBot", (0.48, 0.34, 0.016), (0, -0.29, dz - 0.10), tile="STEEL_LOCKER_BLUEGREY", bevel=0.003))
            objs.append(mbox(m, "OpenTrayL", (0.016, 0.34, 0.18), (-0.232, -0.29, dz - 0.015), tile="STEEL_LOCKER_BLUEGREY", bevel=0.003))
            objs.append(mbox(m, "OpenTrayR", (0.016, 0.34, 0.18), (0.232, -0.29, dz - 0.015), tile="STEEL_LOCKER_BLUEGREY", bevel=0.003))
            # 5 colorful/index Leitz archive folders peeking out of open drawer
            folder_tiles = ["CHEM_BLUE_DRUM", "LABELS_PAPER_INDEX", "TOOL_RED_ENAMEL", "LABELS_PAPER_INDEX", "HAZARD_YELLOW"]
            for fi, fx in enumerate((-0.15, -0.07, 0.01, 0.09, 0.16)):
                objs.append(mbox(m, f"Folder_{fi}", (0.048, 0.24, 0.21), (fx, -0.31 - (fi % 2) * 0.02, dz + 0.01), (0.06, 0, 0), tile=folder_tiles[fi], bevel=0.004))
        # Drawer front panel, chrome handle bar, recessed label frame & white index card
        fy = -0.308 + pull
        objs.append(mbox(m, f"DrawerFront_{i}", (0.50, 0.028, 0.255), (0, fy, dz), tile="STEEL_OFFICE_GREY", bevel=0.007))
        objs.append(mbox(m, f"LabelFrame_{i}", (0.135, 0.012, 0.056), (0, fy - 0.016, dz + 0.058), tile="STEEL_DARK_SAFE", bevel=0.002))
        objs.append(mbox(m, f"LabelCard_{i}", (0.112, 0.008, 0.040), (0, fy - 0.020, dz + 0.058), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"))
        objs.append(mbox(m, f"HandleBar_{i}", (0.18, 0.022, 0.018), (0, fy - 0.028, dz - 0.025), tile="STAINLESS_BRUSHED", bevel=0.004))
        for sx in (-0.078, 0.078):
            objs.append(mbox(m, f"HandlePost_{i}_{sx:.2f}", (0.018, 0.022, 0.016), (sx, fy - 0.018, dz - 0.025), tile="STAINLESS_BRUSHED", bevel=0.002))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_FilingCabinet.fbx"), "Prop_Loot_FilingCabinet")


def build_med_cabinet(out_dir, tex_dir):
    """Medizinschrank: German clinical steel & frosted-window medicine cabinet with red cross & bottles."""
    m = _new_scene(tex_dir)
    objs = [
        # Short chrome plinth legs
        mbox(m, "Body", (0.74, 0.36, 1.24), (0, 0, 0.72), tile="MED_WHITE_ENAMEL", bevel=0.010),
        mbox(m, "TopCap", (0.76, 0.38, 0.032), (0, 0, 1.356), tile="MED_WHITE_ENAMEL", bevel=0.006),
        mbox(m, "TopStripe", (0.765, 0.385, 0.045), (0, 0, 1.28), tile="CHEM_BLUE_DRUM", bevel=0.004),
        # Lower solid door + upper recessed display/glass doors
        mbox(m, "DoorLowerL", (0.34, 0.024, 0.48), (-0.175, -0.185, 0.36), tile="MED_WHITE_ENAMEL", bevel=0.006),
        mbox(m, "DoorLowerR", (0.34, 0.024, 0.48), (0.175, -0.185, 0.36), tile="MED_WHITE_ENAMEL", bevel=0.006),
        mbox(m, "DoorUpperL", (0.34, 0.024, 0.60), (-0.175, -0.185, 0.92), tile="MED_WHITE_ENAMEL", bevel=0.006),
        mbox(m, "DoorUpperR", (0.34, 0.024, 0.60), (0.175, -0.185, 0.92), tile="MED_WHITE_ENAMEL", bevel=0.006),
        # Framed clinical red-cross emblem plaque on upper left, recessed medicine shelf vitrine on upper right (zero terminal text!)
        mbox(m, "CrossPlaque", (0.24, 0.012, 0.24), (-0.175, -0.201, 0.95), tile="MED_RED_CROSS", bevel=0.002, face_fit="Y"),
        mbox(m, "WindowFrameR", (0.25, 0.014, 0.44), (0.175, -0.197, 0.92), tile="STAINLESS_BRUSHED", bevel=0.003),
        mbox(m, "VitrineBackR", (0.20, 0.008, 0.39), (0.175, -0.205, 0.92), tile="STEEL_LOCKER_BLUEGREY", bevel=0.001),
        mbox(m, "VitrineShelfR1", (0.195, 0.016, 0.014), (0.175, -0.212, 0.84), tile="STAINLESS_BRUSHED", bevel=0.001),
        mbox(m, "VitrineShelfR2", (0.195, 0.016, 0.014), (0.175, -0.212, 0.96), tile="STAINLESS_BRUSHED", bevel=0.001),
        mbox(m, "VitrineBox1", (0.070, 0.016, 0.056), (0.135, -0.213, 0.875), tile="TOOL_RED_ENAMEL", bevel=0.002),
        mcyl(m, "VitrineVial1", 0.018, 0.068, 8, (0.215, -0.213, 0.88), tile="CHEM_BLUE_DRUM"),
        mcyl(m, "VitrineVial2", 0.018, 0.068, 8, (0.135, -0.213, 1.00), tile="HAZARD_YELLOW"),
        mbox(m, "VitrineBox2", (0.072, 0.016, 0.052), (0.210, -0.213, 0.994), tile="MED_WHITE_ENAMEL", bevel=0.002),
        # Medical cross badge on lower center
        mbox(m, "HandleUL", (0.018, 0.032, 0.16), (-0.035, -0.208, 0.90), tile="STAINLESS_BRUSHED", bevel=0.004),
        mbox(m, "HandleUR", (0.018, 0.032, 0.16), (0.035, -0.208, 0.90), tile="STAINLESS_BRUSHED", bevel=0.004),
        mbox(m, "HandleLL", (0.018, 0.032, 0.13), (-0.035, -0.208, 0.44), tile="STAINLESS_BRUSHED", bevel=0.004),
        mbox(m, "HandleLR", (0.018, 0.032, 0.13), (0.035, -0.208, 0.44), tile="STAINLESS_BRUSHED", bevel=0.004),
        mbox(m, "RedTrimBand", (0.745, 0.012, 0.035), (0, -0.186, 0.61), tile="TOOL_RED_ENAMEL", bevel=0.002),
    ]
    for sx in (-0.31, 0.31):
        for sy in (-0.13, 0.13):
            objs.append(mcyl(m, f"Foot_{sx:.2f}_{sy:.2f}", 0.024, 0.10, 10, (sx, sy, 0.05), tile="STAINLESS_BRUSHED"))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_MedCabinet.fbx"), "Prop_Loot_MedCabinet")


def build_med_case(out_dir, tex_dir):
    """Verbandkasten / Medikoffer: rugged DIN-13157 hardcase medical kit with red cross & handle."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "Body", (0.56, 0.38, 0.21), (0, 0, 0.125), tile="MED_WHITE_ENAMEL", bevel=0.022, segs=2),
        mbox(m, "Lid", (0.58, 0.40, 0.075), (0, 0, 0.258), tile="MED_WHITE_ENAMEL", bevel=0.020, segs=2),
        mbox(m, "Gasket", (0.57, 0.39, 0.018), (0, 0, 0.222), tile="RUBBER_DARK", bevel=0.004),
        mbox(m, "CrossTop", (0.24, 0.24, 0.012), (0, 0, 0.298), tile="MED_RED_CROSS", bevel=0.002, face_fit="Z"),
        mbox(m, "CrossFront", (0.19, 0.012, 0.16), (0, -0.193, 0.125), tile="MED_RED_CROSS", bevel=0.002, face_fit="Y"),
        mbox(m, "SideAccentL", (0.016, 0.32, 0.055), (-0.285, 0, 0.125), tile="TOOL_RED_ENAMEL", bevel=0.004),
        mbox(m, "SideAccentR", (0.016, 0.32, 0.055), (0.285, 0, 0.125), tile="TOOL_RED_ENAMEL", bevel=0.004),
        # Handle on front/top for classic carry kit silhouette
        mbox(m, "HandleGrip", (0.20, 0.042, 0.030), (0, 0, 0.338), tile="TOOL_RED_ENAMEL", bevel=0.008),
    ]
    for sx in (-0.085, 0.085):
        objs.append(mbox(m, f"HandlePost_{sx:.2f}", (0.028, 0.034, 0.045), (sx, 0, 0.312), tile="RUBBER_DARK", bevel=0.004))
    for sx in (-0.18, 0.18):
        objs.append(mbox(m, f"Latch_{sx:.2f}", (0.068, 0.030, 0.082), (sx, -0.198, 0.215), tile="TOOL_RED_ENAMEL", bevel=0.005))
    for sx in (-0.23, 0.23):
        for sy in (-0.15, 0.15):
            objs.append(mbox(m, f"Foot_{sx:.2f}_{sy:.2f}", (0.062, 0.062, 0.024), (sx, sy, 0.012), tile="RUBBER_DARK", bevel=0.006))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_MedCase.fbx"), "Prop_Loot_MedCase")


def build_med_cooler(out_dir, tex_dir):
    """Antidot-Kühlschrank / Serum-Kühltresor: lab vaccine refrigerator with glazed cold door & readout."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "Plinth", (0.62, 0.56, 0.06), (0, 0, 0.03), tile="STEEL_DARK_SAFE", bevel=0.005),
        mbox(m, "Body", (0.64, 0.58, 1.12), (0, 0, 0.62), tile="MED_WHITE_ENAMEL", bevel=0.014),
        mbox(m, "Door", (0.60, 0.055, 0.96), (0, -0.302, 0.57), tile="MED_WHITE_ENAMEL", bevel=0.012),
        # Thick black insulated door seal
        mbox(m, "Seal", (0.61, 0.022, 0.97), (0, -0.285, 0.57), tile="RUBBER_DARK", bevel=0.004),
        # Double-glazed recessed display window (strictly offset in -Y to eliminate Z-fighting) with cold interior vaccine racks
        mbox(m, "GlassFrame", (0.44, 0.018, 0.72), (0, -0.332, 0.57), tile="STAINLESS_BRUSHED", bevel=0.004),
        mbox(m, "GlassInner", (0.39, 0.010, 0.67), (0, -0.344, 0.57), tile="STEEL_LOCKER_BLUEGREY", bevel=0.001),
        mbox(m, "ColdShelf1", (0.37, 0.016, 0.014), (0, -0.352, 0.40), tile="STAINLESS_BRUSHED", bevel=0.001),
        mbox(m, "ColdShelf2", (0.37, 0.016, 0.014), (0, -0.352, 0.58), tile="STAINLESS_BRUSHED", bevel=0.001),
        mbox(m, "ColdShelf3", (0.37, 0.016, 0.014), (0, -0.352, 0.76), tile="STAINLESS_BRUSHED", bevel=0.001),
        mbox(m, "SerumBox1", (0.11, 0.018, 0.08), (-0.09, -0.353, 0.628), tile="MED_WHITE_ENAMEL", bevel=0.002),
        mbox(m, "SerumBox2", (0.11, 0.018, 0.07), (0.08, -0.353, 0.442), tile="CHEM_BLUE_DRUM", bevel=0.002),
        mcyl(m, "SerumVial1", 0.022, 0.075, 8, (0.06, -0.353, 0.625), tile="TOOL_RED_ENAMEL"),
        mcyl(m, "SerumVial2", 0.022, 0.075, 8, (0.12, -0.353, 0.625), tile="HAZARD_YELLOW"),
        mcyl(m, "SerumVial3", 0.022, 0.075, 8, (-0.10, -0.353, 0.805), tile="MED_WHITE_ENAMEL"),
        # Upper digital thermostat header panel + blue cold stripe + red cross badge
        mbox(m, "HeaderPanel", (0.60, 0.035, 0.12), (0, -0.302, 1.12), tile="STEEL_DARK_SAFE", bevel=0.004),
        mbox(m, "TempScreen", (0.18, 0.010, 0.062), (-0.16, -0.322, 1.12), tile="SCREEN_UI_DARK", bevel=0.002, face_fit="Y"),
        mbox(m, "CrossBadge", (0.095, 0.012, 0.095), (0.20, -0.322, 1.12), tile="MED_RED_CROSS", bevel=0.002, face_fit="Y"),
        mbox(m, "ColdStripe", (0.648, 0.012, 0.032), (0, -0.292, 1.045), tile="CHEM_BLUE_DRUM", bevel=0.002),
        # Vertical stainless grab handle & key lock
        mbox(m, "HandleBar", (0.026, 0.042, 0.42), (-0.255, -0.365, 0.62), tile="STAINLESS_BRUSHED", bevel=0.006),
        mcyl(m, "DoorLock", 0.015, 0.020, 10, (-0.24, -0.336, 0.90), (math.pi * 0.5, 0, 0), tile="STEEL_DARK_SAFE"),
        # Rear condenser fins
        mbox(m, "RearGrille", (0.50, 0.035, 0.72), (0, 0.305, 0.48), tile="STEEL_DARK_SAFE", bevel=0.004),
    ]
    for sz in (0.45, 0.79):
        mbox(m, f"HandlePost_{sz:.2f}", (0.024, 0.038, 0.024), (-0.255, -0.342, sz), tile="STAINLESS_BRUSHED", bevel=0.003)
        objs.append(bpy.data.objects[f"HandlePost_{sz:.2f}"])
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_MedCooler.fbx"), "Prop_Loot_MedCooler")


def build_med_cart(out_dir, tex_dir):
    """Behandlungs-Wagen / Notfall-Wagen: rolling hospital stainless trolley with red emergency drawers."""
    m = _new_scene(tex_dir)
    objs = [
        # Main cabinet hull above casters
        mbox(m, "Cabinet", (0.70, 0.44, 0.68), (0, 0, 0.50), tile="MED_WHITE_ENAMEL", bevel=0.012),
        mbox(m, "Worktop", (0.76, 0.48, 0.038), (0, 0, 0.86), tile="STAINLESS_BRUSHED", bevel=0.008),
        # Raised stainless guard rails around worktop
        mbox(m, "RailBack", (0.74, 0.020, 0.075), (0, 0.225, 0.915), tile="STAINLESS_BRUSHED", bevel=0.004),
        mbox(m, "RailL", (0.020, 0.44, 0.075), (-0.36, 0, 0.915), tile="STAINLESS_BRUSHED", bevel=0.004),
        mbox(m, "RailR", (0.020, 0.44, 0.075), (0.36, 0, 0.915), tile="STAINLESS_BRUSHED", bevel=0.004),
        # Side push handle + side sharps bin
        mrod(m, "PushHandle", (-0.42, -0.18, 0.89), (-0.42, 0.18, 0.89), 0.016, 10, tile="STAINLESS_BRUSHED"),
        mrod(m, "PushArmF", (-0.36, -0.18, 0.87), (-0.42, -0.18, 0.89), 0.014, 8, tile="STAINLESS_BRUSHED"),
        mrod(m, "PushArmB", (-0.36, 0.18, 0.87), (-0.42, 0.18, 0.89), 0.014, 8, tile="STAINLESS_BRUSHED"),
        mbox(m, "SharpsBin", (0.14, 0.18, 0.24), (0.42, 0.0, 0.62), tile="HAZARD_YELLOW", bevel=0.010),
        mbox(m, "SharpsLid", (0.15, 0.19, 0.032), (0.42, 0.0, 0.75), tile="TOOL_RED_ENAMEL", bevel=0.005),
        # Instrument tray + medical supply box on worktop
        mbox(m, "Tray", (0.28, 0.20, 0.026), (-0.12, -0.02, 0.892), tile="STAINLESS_BRUSHED", bevel=0.006),
        mbox(m, "BandageBox", (0.18, 0.14, 0.095), (0.18, 0.03, 0.926), tile="MED_RED_CROSS", bevel=0.005, face_fit="Y"),
    ]
    # 4 drawers with color-coded top red emergency drawer
    for i, (dz, h, tile) in enumerate([(0.29, 0.20, "MED_WHITE_ENAMEL"), (0.49, 0.15, "MED_WHITE_ENAMEL"), (0.64, 0.12, "TOOL_RED_ENAMEL"), (0.76, 0.10, "TOOL_RED_ENAMEL")]):
        objs.append(mbox(m, f"Drawer_{i}", (0.62, 0.026, h), (0, -0.226, dz), tile=tile, bevel=0.006))
        objs.append(mbox(m, f"Pull_{i}", (0.36, 0.022, 0.020), (0, -0.248, dz), tile="STAINLESS_BRUSHED", bevel=0.004))
    # 4 casters touching Z=0
    for sx in (-0.28, 0.28):
        for sy in (-0.16, 0.16):
            objs.append(mcyl(m, f"Wheel_{sx:.2f}_{sy:.2f}", 0.055, 0.036, 12, (sx, sy, 0.055), (0, math.pi * 0.5, 0), tile="RUBBER_DARK"))
            objs.append(mbox(m, f"Fork_{sx:.2f}_{sy:.2f}", (0.044, 0.056, 0.105), (sx, sy, 0.115), tile="STAINLESS_BRUSHED", bevel=0.004))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_MedCart.fbx"), "Prop_Loot_MedCart")


def build_safe(out_dir, tex_dir):
    """Antidot-Tresor / Asservaten-Tresor: heavy German VdS armored steel safe with wheel & keypad."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "BasePlinth", (0.64, 0.54, 0.06), (0, 0, 0.03), tile="RUBBER_DARK", bevel=0.006),
        mbox(m, "Body", (0.66, 0.56, 0.84), (0, 0, 0.48), tile="STEEL_DARK_SAFE", bevel=0.016, segs=2),
        mbox(m, "Door", (0.56, 0.042, 0.74), (0, -0.286, 0.48), tile="STEEL_DARK_SAFE", bevel=0.012, segs=2),
        # Armored brass/stainless seam bezel
        mbox(m, "DoorTrim", (0.59, 0.016, 0.77), (0, -0.278, 0.48), tile="STAINLESS_BRUSHED", bevel=0.005),
        # Digital keypad & screen panel
        mbox(m, "KeypadFrame", (0.14, 0.022, 0.20), (0.12, -0.312, 0.60), tile="RUBBER_DARK", bevel=0.005),
        mbox(m, "KeypadScreen", (0.10, 0.008, 0.065), (0.12, -0.324, 0.65), tile="SCREEN_UI_DARK", bevel=0.002, face_fit="Y"),
        # 3-spoke locking wheel
        mcyl(m, "WheelHub", 0.042, 0.055, 12, (-0.11, -0.322, 0.50), (math.pi * 0.5, 0, 0), tile="STAINLESS_BRUSHED"),
        mbox(m, "LockPlaque", (0.12, 0.010, 0.042), (-0.11, -0.310, 0.74), tile="HAZARD_YELLOW", bevel=0.002),
    ]
    for a_deg in (0, 120, 240):
        ar = math.radians(a_deg)
        objs.append(mrod(m, f"Spoke_{a_deg}", (-0.11, -0.340, 0.50), (-0.11 + math.cos(ar) * 0.115, -0.340, 0.50 + math.sin(ar) * 0.115), 0.012, 8, tile="STAINLESS_BRUSHED"))
    for hz in (0.24, 0.70):
        objs.append(mcyl(m, f"Hinge_{hz:.2f}", 0.026, 0.115, 10, (0.285, -0.305, hz), tile="STAINLESS_BRUSHED"))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_Safe.fbx"), "Prop_Loot_Safe")


def build_ammo_crate(out_dir, tex_dir):
    """Munitionskiste / Militär-Kiste: olive Bundeswehr steel ammo crate + paired NATO ammo can."""
    m = _new_scene(tex_dir)
    objs = [
        # Bottom wooden skids
        mbox(m, "SkidL", (0.09, 0.42, 0.045), (-0.30, 0, 0.0225), tile="WOOD_OAK_WARM", bevel=0.004),
        mbox(m, "SkidR", (0.09, 0.42, 0.045), (0.30, 0, 0.0225), tile="WOOD_OAK_WARM", bevel=0.004),
        # Main olive military chest
        mbox(m, "MainBody", (0.78, 0.42, 0.28), (0, 0, 0.185), tile="MIL_OLIVE_DRAB", bevel=0.012),
        mbox(m, "MainLid", (0.81, 0.45, 0.068), (0, 0, 0.352), tile="MIL_OLIVE_DRAB", bevel=0.012),
        mbox(m, "YellowBand", (0.19, 0.428, 0.048), (-0.14, 0, 0.155), tile="HAZARD_YELLOW", bevel=0.002),
        mbox(m, "StencilCard", (0.20, 0.008, 0.095), (0.16, -0.214, 0.19), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"),
        # Paired smaller steel 5.56/7.62 NATO ammo can resting securely on top right
        mbox(m, "AmmoCan", (0.30, 0.16, 0.19), (0.19, 0.02, 0.48), (0, 0, -0.14), tile="MIL_OLIVE_DRAB", bevel=0.008),
        mbox(m, "AmmoCanLid", (0.315, 0.172, 0.032), (0.19, 0.02, 0.585), (0, 0, -0.14), tile="MIL_OLIVE_DRAB", bevel=0.005),
        mbox(m, "AmmoCanBand", (0.095, 0.178, 0.042), (0.19, 0.02, 0.50), (0, 0, -0.14), tile="HAZARD_YELLOW", bevel=0.002),
        mbox(m, "AmmoCanHandle", (0.12, 0.024, 0.026), (0.19, 0.02, 0.614), (0, 0, -0.14), tile="STEEL_DARK_SAFE", bevel=0.004),
    ]
    for sx in (-0.28, 0.0, 0.28):
        objs.append(mbox(m, f"Rib_{sx:.2f}", (0.048, 0.458, 0.34), (sx, 0, 0.215), tile="MIL_OLIVE_DRAB", bevel=0.005))
    for sx in (-0.22, 0.22):
        objs.append(mbox(m, f"Clasp_{sx:.2f}", (0.068, 0.042, 0.115), (sx, -0.228, 0.315), tile="STEEL_DARK_SAFE", bevel=0.005))
    for sx in (-0.415, 0.415):
        objs.append(mbox(m, f"SideBail_{sx:.2f}", (0.032, 0.18, 0.042), (sx, 0, 0.24), tile="STEEL_DARK_SAFE", bevel=0.005))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_AmmoCrate.fbx"), "Prop_Loot_AmmoCrate")


def build_weapon_locker(out_dir, tex_dir):
    """Waffen-Racks / Waffenschrank: tall olive/gunmetal armored armory cabinet with lock bar."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "Base", (0.90, 0.46, 0.07), (0, 0, 0.035), tile="STEEL_DARK_SAFE", bevel=0.006),
        mbox(m, "Body", (0.92, 0.48, 1.72), (0, 0, 0.93), tile="MIL_OLIVE_DRAB", bevel=0.012),
        mbox(m, "TopCap", (0.94, 0.50, 0.04), (0, 0, 1.81), tile="STEEL_DARK_SAFE", bevel=0.008),
        mbox(m, "WarnStripe", (0.93, 0.015, 0.075), (0, -0.245, 1.66), tile="HAZARD_YELLOW", bevel=0.003),
        mbox(m, "DoorL", (0.42, 0.030, 1.56), (-0.22, -0.248, 0.88), tile="MIL_OLIVE_DRAB", bevel=0.007),
        mbox(m, "DoorR", (0.42, 0.030, 1.56), (0.22, -0.248, 0.88), tile="MIL_OLIVE_DRAB", bevel=0.007),
        # Armored steel lock bar across both doors + padlock
        mbox(m, "LockBar", (0.78, 0.026, 0.055), (0, -0.278, 0.96), tile="STEEL_DARK_SAFE", bevel=0.005),
        mbox(m, "Padlock", (0.068, 0.036, 0.082), (0, -0.298, 0.91), tile="HAZARD_YELLOW", bevel=0.006),
        mbox(m, "HandleL", (0.024, 0.042, 0.19), (-0.045, -0.275, 1.08), tile="STEEL_DARK_SAFE", bevel=0.004),
        mbox(m, "HandleR", (0.024, 0.042, 0.19), (0.045, -0.275, 1.08), tile="STEEL_DARK_SAFE", bevel=0.004),
        mbox(m, "SpecLabel", (0.18, 0.008, 0.11), (-0.24, -0.268, 1.38), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"),
    ]
    # Louvered ventilation slats on upper & lower doors
    for side_x in (-0.22, 0.22):
        for vz in (0.24, 0.29, 0.34, 1.48, 1.53):
            objs.append(mbox(m, f"Vent_{side_x:.2f}_{vz:.2f}", (0.28, 0.014, 0.020), (side_x, -0.266, vz), tile="STEEL_DARK_SAFE", bevel=0.002))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_WeaponLocker.fbx"), "Prop_Loot_WeaponLocker")


def build_locker(out_dir, tex_dir):
    """Wach-Spind / Mannschafts-Spind: dual German industrial steel personnel locker, right door ajar."""
    m = _new_scene(tex_dir)
    objs = [
        # Steel body with sloped dust roof + left closed door + right ajar door!
        mbox(m, "BodyBack", (0.78, 0.04, 1.72), (0, 0.22, 0.94), tile="STEEL_LOCKER_BLUEGREY", bevel=0.006),
        mbox(m, "BodyL", (0.04, 0.48, 1.72), (-0.37, 0.0, 0.94), tile="STEEL_LOCKER_BLUEGREY", bevel=0.006),
        mbox(m, "BodyR", (0.04, 0.48, 1.72), (0.37, 0.0, 0.94), tile="STEEL_LOCKER_BLUEGREY", bevel=0.006),
        mbox(m, "Divider", (0.032, 0.44, 1.68), (0, 0.01, 0.94), tile="STEEL_OFFICE_GREY", bevel=0.004),
        mbox(m, "Bottom", (0.78, 0.48, 0.04), (0, 0.0, 0.10), tile="STEEL_LOCKER_BLUEGREY", bevel=0.005),
        mbox(m, "InnerShelf", (0.72, 0.42, 0.024), (0, 0.02, 1.44), tile="STEEL_OFFICE_GREY", bevel=0.003),
        mbox(m, "SlopedRoof", (0.80, 0.50, 0.14), (0, 0.0, 1.84), (0.14, 0, 0), tile="STEEL_LOCKER_BLUEGREY", bevel=0.008),
        # Left door closed
        mbox(m, "DoorL", (0.365, 0.026, 1.64), (-0.19, -0.242, 0.94), tile="STEEL_LOCKER_BLUEGREY", bevel=0.006),
        mbox(m, "PlateL", (0.11, 0.010, 0.048), (-0.19, -0.260, 1.54), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"),
        mbox(m, "HandleL", (0.028, 0.034, 0.115), (-0.055, -0.268, 0.98), tile="STEEL_DARK_SAFE", bevel=0.004),
        # Right door swung gently ajar ~32 deg (hinged at X=+0.37, Y=-0.242) for immediate realism!
        mbox(m, "DoorR", (0.365, 0.026, 1.64), (0.217, -0.340, 0.94), (0, 0, 0.56), tile="STEEL_LOCKER_BLUEGREY", bevel=0.006),
        mbox(m, "HandleR", (0.028, 0.034, 0.115), (0.106, -0.432, 0.98), (0, 0, 0.56), tile="STEEL_DARK_SAFE", bevel=0.004),
        # Folded uniform/box sitting on visible right shelf
        mbox(m, "ShelfBox", (0.24, 0.28, 0.12), (0.18, 0.02, 1.51), tile="CARDBOARD_KRAFT", bevel=0.006),
    ]
    for sx in (-0.34, 0.34):
        for sy in (-0.19, 0.19):
            objs.append(mbox(m, f"Leg_{sx:.2f}_{sy:.2f}", (0.055, 0.055, 0.09), (sx, sy, 0.045), tile="STEEL_DARK_SAFE", bevel=0.004))
    for vz in (0.26, 0.31, 0.36, 1.64, 1.69):
        objs.append(mbox(m, f"LouverL_{vz:.2f}", (0.22, 0.012, 0.018), (-0.19, -0.258, vz), tile="STEEL_DARK_SAFE", bevel=0.002))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_Locker.fbx"), "Prop_Loot_Locker")


def build_wardrobe(out_dir, tex_dir):
    """Kleiderschrank / Schlafzimmer-Schrank: European oak shaker wardrobe with cornice & ajar door."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "Plinth", (0.98, 0.52, 0.08), (0, 0, 0.04), tile="WOOD_OAK_WARM", bevel=0.006),
        mbox(m, "BodyBack", (1.02, 0.04, 1.72), (0, 0.25, 0.94), tile="WOOD_OAK_WARM", bevel=0.006),
        mbox(m, "SideL", (0.04, 0.54, 1.72), (-0.49, 0, 0.94), tile="WOOD_OAK_WARM", bevel=0.006),
        mbox(m, "SideR", (0.04, 0.54, 1.72), (0.49, 0, 0.94), tile="WOOD_OAK_WARM", bevel=0.006),
        mbox(m, "Bottom", (1.02, 0.54, 0.04), (0, 0, 0.10), tile="WOOD_OAK_WARM", bevel=0.005),
        mbox(m, "TopRoof", (1.02, 0.54, 0.04), (0, 0, 1.79), tile="WOOD_OAK_WARM", bevel=0.005),
        mbox(m, "Cornice", (1.09, 0.59, 0.068), (0, -0.01, 1.845), tile="WOOD_OAK_WARM", bevel=0.010),
        mbox(m, "Shelf", (0.94, 0.46, 0.028), (0, 0.02, 1.38), tile="WOOD_CREAM_SHAKER", bevel=0.004),
        # Folded linens on upper shelf
        mbox(m, "LinenStack", (0.34, 0.30, 0.15), (0.22, 0.0, 1.47), tile="WOOD_CREAM_SHAKER", bevel=0.020),
        # Left door closed with shaker recess panel
        mbox(m, "DoorL", (0.47, 0.032, 1.66), (-0.24, -0.275, 0.94), tile="WOOD_OAK_WARM", bevel=0.006),
        mbox(m, "DoorLPanel", (0.35, 0.012, 1.42), (-0.24, -0.294, 0.94), tile="WOOD_CREAM_SHAKER", bevel=0.004),
        mcyl(m, "KnobL", 0.018, 0.036, 10, (-0.055, -0.312, 0.96), (math.pi * 0.5, 0, 0), tile="STAINLESS_BRUSHED"),
        # Right door swung ajar ~33 deg (hinged at X=+0.49, Y=-0.275) with matching cream shaker panel!
        mbox(m, "DoorR", (0.47, 0.032, 1.66), (0.293, -0.403, 0.94), (0, 0, 0.58), tile="WOOD_OAK_WARM", bevel=0.006),
        mbox(m, "DoorRPanel", (0.35, 0.012, 1.42), (0.303, -0.419, 0.94), (0, 0, 0.58), tile="WOOD_CREAM_SHAKER", bevel=0.004),
        mcyl(m, "KnobR", 0.018, 0.036, 10, (0.145, -0.525, 0.96), (math.pi * 0.5, 0, 0.58), tile="STAINLESS_BRUSHED"),
    ]
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_Wardrobe.fbx"), "Prop_Loot_Wardrobe")


def build_toolbox(out_dir, tex_dir):
    """Werkzeugkoffer / Werkzeug-Rollcontainer: iconic red German workshop rolling drawer chest + portable top box."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "Cabinet", (0.68, 0.44, 0.66), (0, 0, 0.43), tile="TOOL_RED_ENAMEL", bevel=0.010),
        mbox(m, "TopRubberMat", (0.69, 0.45, 0.022), (0, 0, 0.77), tile="RUBBER_DARK", bevel=0.005),
        mbox(m, "SideHandle", (0.032, 0.34, 0.026), (-0.378, 0, 0.71), tile="STAINLESS_BRUSHED", bevel=0.005),
        # Portable classic red cantilevered steel toolbox resting cleanly atop mat
        mbox(m, "TopBox", (0.46, 0.22, 0.16), (0.04, 0.0, 0.86), (0, 0, 0.08), tile="TOOL_RED_ENAMEL", bevel=0.008),
        mbox(m, "TopBoxLid", (0.47, 0.23, 0.045), (0.04, 0.0, 0.96), (0, 0, 0.08), tile="TOOL_RED_ENAMEL", bevel=0.008),
        mbox(m, "TopBoxHandle", (0.20, 0.026, 0.028), (0.04, 0.0, 1.015), (0, 0, 0.08), tile="STAINLESS_BRUSHED", bevel=0.005),
    ]
    for i, (dz, h) in enumerate([(0.20, 0.15), (0.37, 0.12), (0.50, 0.10), (0.61, 0.09), (0.71, 0.075)]):
        objs.append(mbox(m, f"Drawer_{i}", (0.61, 0.026, h), (0, -0.228, dz), tile="TOOL_RED_ENAMEL", bevel=0.005))
        objs.append(mbox(m, f"Pull_{i}", (0.56, 0.022, 0.020), (0, -0.248, dz + h * 0.16), tile="STAINLESS_BRUSHED", bevel=0.004))
    for sx in (-0.27, 0.27):
        for sy in (-0.16, 0.16):
            objs.append(mcyl(m, f"Wheel_{sx:.2f}_{sy:.2f}", 0.052, 0.036, 12, (sx, sy, 0.052), (0, math.pi * 0.5, 0), tile="RUBBER_DARK"))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_Toolbox.fbx"), "Prop_Loot_Toolbox")


def build_workbench(out_dir, tex_dir):
    """Werkbank: German steel-frame workshop bench with butcher-block oak top, vise, pegboard & drawer."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "ButcherTop", (1.24, 0.62, 0.058), (0, 0, 0.87), tile="WOOD_OAK_WARM", bevel=0.008),
        mbox(m, "LowerShelf", (1.16, 0.54, 0.032), (0, 0, 0.24), tile="STEEL_LOCKER_BLUEGREY", bevel=0.005),
        # Steel under-bench red drawer pedestal (right side)
        mbox(m, "Pedestal", (0.44, 0.50, 0.38), (0.34, -0.02, 0.65), tile="TOOL_RED_ENAMEL", bevel=0.006),
        mbox(m, "PedDrawer1", (0.39, 0.024, 0.14), (0.34, -0.28, 0.74), tile="TOOL_RED_ENAMEL", bevel=0.004),
        mbox(m, "PedDrawer2", (0.39, 0.024, 0.16), (0.34, -0.28, 0.56), tile="TOOL_RED_ENAMEL", bevel=0.004),
        mbox(m, "PedPull1", (0.28, 0.020, 0.018), (0.34, -0.296, 0.75), tile="STAINLESS_BRUSHED", bevel=0.003),
        mbox(m, "PedPull2", (0.28, 0.020, 0.018), (0.34, -0.296, 0.57), tile="STAINLESS_BRUSHED", bevel=0.003),
        # Rear pegboard rail Lip + mounted blue bench vise on front-left corner
        mbox(m, "PegBack", (1.20, 0.028, 0.36), (0, 0.285, 1.08), tile="STEEL_LOCKER_BLUEGREY", bevel=0.005),
        mbox(m, "ViseBase", (0.14, 0.20, 0.045), (-0.44, -0.22, 0.92), tile="CHEM_BLUE_DRUM", bevel=0.005),
        mbox(m, "ViseJaw", (0.14, 0.075, 0.088), (-0.44, -0.27, 0.975), tile="CHEM_BLUE_DRUM", bevel=0.005),
        mrod(m, "ViseScrew", (-0.54, -0.31, 0.95), (-0.34, -0.31, 0.95), 0.010, 8, tile="STAINLESS_BRUSHED"),
        # Parts box on lower shelf + toolbox on top
        mbox(m, "ShelfCrate", (0.38, 0.32, 0.18), (-0.28, 0.0, 0.346), tile="CARDBOARD_KRAFT", bevel=0.006),
        mbox(m, "OilCan", (0.16, 0.10, 0.22), (0.40, 0.12, 1.01), tile="TOOL_RED_ENAMEL", bevel=0.008),
    ]
    for sx in (-0.56, 0.56):
        for sy in (-0.26, 0.26):
            objs.append(mbox(m, f"Leg_{sx:.2f}_{sy:.2f}", (0.055, 0.055, 0.845), (sx, sy, 0.4225), tile="STEEL_LOCKER_BLUEGREY", bevel=0.004))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_Workbench.fbx"), "Prop_Loot_Workbench")


def build_parts_shelf(out_dir, tex_dir):
    """Ersatzteil-Regal / Werkzeug-Regal: heavy galvanized steel shelving stocked with bins & cartons."""
    m = _new_scene(tex_dir)
    objs = []
    for sx in (-0.54, 0.54):
        for sy in (-0.22, 0.22):
            objs.append(mbox(m, f"Post_{sx:.2f}_{sy:.2f}", (0.040, 0.040, 1.72), (sx, sy, 0.86), tile="STAINLESS_BRUSHED", bevel=0.004))
    for sz in (0.12, 0.62, 1.12, 1.62):
        objs.append(mbox(m, f"Shelf_{sz:.2f}", (1.12, 0.48, 0.032), (0, 0, sz), tile="WOOD_OAK_WARM", bevel=0.004))
    # Assorted blue/red sorting bins, kraft boxes & oil jug across tiers
    items = [
        ("BinB1", (0.28, 0.34, 0.18), (-0.34, 0.0, 0.726), "CHEM_BLUE_DRUM"),
        ("BinB2", (0.28, 0.34, 0.18), (-0.02, -0.02, 0.726), "CHEM_BLUE_DRUM"),
        ("BinR1", (0.28, 0.34, 0.18), (0.31, 0.01, 0.726), "TOOL_RED_ENAMEL"),
        ("BoxLowL", (0.42, 0.36, 0.30), (-0.26, 0.0, 0.286), "CARDBOARD_KRAFT"),
        ("OilLowR", (0.24, 0.16, 0.30), (0.28, -0.02, 0.286), "HAZARD_YELLOW"),
        ("BoxMidL", (0.36, 0.34, 0.24), (-0.30, 0.01, 1.256), "CARDBOARD_KRAFT"),
        ("BinR2", (0.26, 0.32, 0.17), (0.08, -0.01, 1.221), "TOOL_RED_ENAMEL"),
        ("CrateR", (0.28, 0.34, 0.22), (0.36, 0.0, 1.246), "MIL_OLIVE_DRAB"),
        ("TopBox", (0.40, 0.32, 0.20), (-0.22, 0.0, 1.736), "CARDBOARD_KRAFT"),
        ("TopCase", (0.34, 0.26, 0.14), (0.26, 0.0, 1.706), "STEEL_DARK_SAFE"),
    ]
    for nm, sz, loc, tl in items:
        objs.append(mbox(m, nm, sz, loc, tile=tl, bevel=0.006))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_PartsShelf.fbx"), "Prop_Loot_PartsShelf")


def build_kitchen_pantry(out_dir, tex_dir):
    """Küchen- & Vorratsschrank / Speisekammer: German cream-and-oak pantry sideboard with canned goods."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "ToeKick", (0.94, 0.48, 0.08), (0, 0.02, 0.04), tile="RUBBER_DARK", bevel=0.004),
        mbox(m, "Body", (0.98, 0.52, 0.84), (0, 0, 0.50), tile="WOOD_CREAM_SHAKER", bevel=0.008),
        mbox(m, "CounterTop", (1.03, 0.56, 0.048), (0, 0, 0.944), tile="WOOD_OAK_WARM", bevel=0.008),
        # Lower shaker doors + 2 top drawers
        mbox(m, "DoorL", (0.45, 0.026, 0.56), (-0.235, -0.268, 0.38), tile="WOOD_CREAM_SHAKER", bevel=0.006),
        mbox(m, "DoorR", (0.45, 0.026, 0.56), (0.235, -0.268, 0.38), tile="WOOD_CREAM_SHAKER", bevel=0.006),
        mbox(m, "DrawerL", (0.45, 0.026, 0.19), (-0.235, -0.268, 0.785), tile="WOOD_CREAM_SHAKER", bevel=0.006),
        mbox(m, "DrawerR", (0.45, 0.026, 0.19), (0.235, -0.268, 0.785), tile="WOOD_CREAM_SHAKER", bevel=0.006),
        mbox(m, "PullDL", (0.14, 0.022, 0.016), (-0.235, -0.292, 0.785), tile="STAINLESS_BRUSHED", bevel=0.004),
        mbox(m, "PullDR", (0.14, 0.022, 0.016), (0.235, -0.292, 0.785), tile="STAINLESS_BRUSHED", bevel=0.004),
        mbox(m, "PullL", (0.016, 0.022, 0.14), (-0.055, -0.292, 0.50), tile="STAINLESS_BRUSHED", bevel=0.004),
        mbox(m, "PullR", (0.016, 0.022, 0.14), (0.055, -0.292, 0.50), tile="STAINLESS_BRUSHED", bevel=0.004),
        # Pantry items on countertop: wooden produce crate, breadbox & canned food tins
        mbox(m, "SupplyCrate", (0.34, 0.28, 0.16), (-0.26, 0.04, 1.048), tile="WOOD_OAK_WARM", bevel=0.006),
        mbox(m, "BreadBox", (0.28, 0.20, 0.14), (0.24, 0.06, 1.038), tile="MED_WHITE_ENAMEL", bevel=0.016, segs=2),
        mcyl(m, "Tin1", 0.045, 0.11, 12, (-0.02, -0.10, 1.023), tile="TOOL_RED_ENAMEL"),
        mcyl(m, "Tin2", 0.045, 0.11, 12, (0.08, -0.12, 1.023), tile="HAZARD_YELLOW"),
        mcyl(m, "Bottle", 0.040, 0.23, 12, (0.40, -0.10, 1.083), tile="CHEM_BLUE_DRUM"),
    ]
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_KitchenPantry.fbx"), "Prop_Loot_KitchenPantry")


def build_cardboard_boxes(out_dir, tex_dir):
    """Büro-Kiste / Archiv-Kiste / Paketlager: stacked kraft shipping cartons with tape, labels & open flaps."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "BoxBaseL", (0.50, 0.44, 0.36), (-0.14, 0.02, 0.18), (0, 0, 0.08), tile="CARDBOARD_KRAFT", bevel=0.008),
        mbox(m, "BoxBaseR", (0.38, 0.38, 0.28), (0.26, -0.06, 0.14), (0, 0, -0.18), tile="CARDBOARD_KRAFT", bevel=0.008),
        # Open top carton with folded flaps
        mbox(m, "BoxTopBody", (0.38, 0.32, 0.28), (-0.13, 0.04, 0.50), (0, 0, -0.09), tile="CARDBOARD_KRAFT", bevel=0.007),
        mbox(m, "FlapF", (0.36, 0.15, 0.014), (-0.13, -0.15, 0.65), (0.65, 0, -0.09), tile="CARDBOARD_KRAFT", bevel=0.003),
        mbox(m, "FlapB", (0.36, 0.15, 0.014), (-0.13, 0.22, 0.66), (-0.58, 0, -0.09), tile="CARDBOARD_KRAFT", bevel=0.003),
        mbox(m, "BoxSmall", (0.28, 0.24, 0.20), (0.24, -0.05, 0.38), (0, 0, 0.24), tile="CARDBOARD_KRAFT", bevel=0.006),
        # Shipping labels on fronts
        mbox(m, "ShipLbl1", (0.14, 0.008, 0.095), (-0.14, -0.204, 0.24), (0, 0, 0.08), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"),
        mbox(m, "ShipLbl2", (0.12, 0.008, 0.080), (0.25, -0.255, 0.17), (0, 0, -0.18), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"),
        mbox(m, "ArchiveFolder", (0.22, 0.06, 0.24), (-0.12, 0.03, 0.56), (0.12, -0.08, 0.2), tile="LABELS_PAPER_INDEX", bevel=0.003),
    ]
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_CardboardBoxes.fbx"), "Prop_Loot_CardboardBoxes")


def build_pallet_stack(out_dir, tex_dir):
    """Paletten-Lager / Fracht-Palette: authentic EPAL Euro-pallet (9 blocks!) with strapped cargo boxes."""
    m = _new_scene(tex_dir)
    objs = []
    # Bottom 3 runner boards + 9 block feet + 5 top deck slats (authentic 1.20 x 0.80 m EPAL footprint!)
    for sy in (-0.34, 0.0, 0.34):
        objs.append(mbox(m, f"Runner_{sy:.2f}", (1.20, 0.11, 0.022), (0, sy, 0.011), tile="WOOD_OAK_WARM", bevel=0.003))
        for sx in (-0.52, 0.0, 0.52):
            objs.append(mbox(m, f"Block_{sx:.2f}_{sy:.2f}", (0.13, 0.11, 0.082), (sx, sy, 0.063), tile="WOOD_OAK_WARM", bevel=0.003))
    for sy in (-0.34, -0.17, 0.0, 0.17, 0.34):
        objs.append(mbox(m, f"Slat_{sy:.2f}", (1.20, 0.125, 0.024), (0, sy, 0.116), tile="WOOD_OAK_WARM", bevel=0.003))
    # Loaded cargo boxes & yellow strapping bands
    objs.extend([
        mbox(m, "Cargo1", (0.56, 0.70, 0.42), (-0.28, 0.0, 0.34), tile="CARDBOARD_KRAFT", bevel=0.009),
        mbox(m, "Cargo2", (0.52, 0.64, 0.36), (0.30, 0.02, 0.31), (0, 0, -0.05), tile="CARDBOARD_KRAFT", bevel=0.009),
        mbox(m, "Cargo3", (0.48, 0.56, 0.30), (-0.24, 0.02, 0.70), (0, 0, 0.06), tile="MIL_OLIVE_DRAB", bevel=0.008),
        mbox(m, "Cargo4", (0.42, 0.44, 0.24), (0.30, -0.04, 0.61), (0, 0, 0.12), tile="CARDBOARD_KRAFT", bevel=0.008),
        mbox(m, "Strap1", (0.036, 0.72, 0.43), (-0.28, 0.0, 0.34), tile="HAZARD_YELLOW", bevel=0.002),
        mbox(m, "Strap2", (0.036, 0.66, 0.37), (0.30, 0.02, 0.31), (0, 0, -0.05), tile="STEEL_DARK_SAFE", bevel=0.002),
        mbox(m, "Manifest", (0.16, 0.008, 0.12), (-0.28, -0.354, 0.40), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"),
    ])
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_PalletStack.fbx"), "Prop_Loot_PalletStack")


def build_chem_hazard_drum(out_dir, tex_dir):
    """Chemikalien-Schrank / Reagenzien-Fass / Öl-Kanister: blue 200L drum + yellow spill tray + fuel jerrycan."""
    m = _new_scene(tex_dir)
    objs = [
        # Yellow spill containment tray (Auffangwanne)
        mbox(m, "SpillBase", (0.94, 0.66, 0.045), (0, 0, 0.0225), tile="HAZARD_YELLOW", bevel=0.008),
        mbox(m, "TrayLipF", (0.94, 0.04, 0.12), (0, -0.31, 0.07), tile="HAZARD_YELLOW", bevel=0.006),
        mbox(m, "TrayLipB", (0.94, 0.04, 0.12), (0, 0.31, 0.07), tile="HAZARD_YELLOW", bevel=0.006),
        mbox(m, "TrayLipL", (0.04, 0.62, 0.12), (-0.45, 0, 0.07), tile="HAZARD_YELLOW", bevel=0.006),
        mbox(m, "TrayLipR", (0.04, 0.62, 0.12), (0.45, 0, 0.07), tile="HAZARD_YELLOW", bevel=0.006),
        # 200L blue steel ribbed chemical drum
        mcyl(m, "DrumBody", 0.255, 0.84, 18, (-0.16, 0.0, 0.465), tile="CHEM_BLUE_DRUM"),
        mcyl(m, "DrumHoop1", 0.268, 0.036, 18, (-0.16, 0.0, 0.30), tile="STEEL_DARK_SAFE"),
        mcyl(m, "DrumHoop2", 0.268, 0.036, 18, (-0.16, 0.0, 0.62), tile="STEEL_DARK_SAFE"),
        mcyl(m, "DrumChim", 0.266, 0.032, 18, (-0.16, 0.0, 0.875), tile="STEEL_DARK_SAFE"),
        mcyl(m, "BungBig", 0.032, 0.032, 10, (-0.23, -0.10, 0.90), tile="STAINLESS_BRUSHED"),
        mcyl(m, "BungSmall", 0.020, 0.028, 10, (-0.08, 0.10, 0.90), tile="TOOL_RED_ENAMEL"),
        # Red German Wehrmacht-style steel jerrycan beside drum
        mbox(m, "JerryCan", (0.18, 0.33, 0.44), (0.26, -0.02, 0.265), (0, 0, -0.20), tile="TOOL_RED_ENAMEL", bevel=0.016, segs=2),
        mbox(m, "JerryHandle", (0.10, 0.20, 0.038), (0.26, -0.02, 0.502), (0, 0, -0.20), tile="TOOL_RED_ENAMEL", bevel=0.006),
        mcyl(m, "JerrySpout", 0.026, 0.052, 10, (0.23, -0.12, 0.505), (0.35, 0, -0.20), tile="STAINLESS_BRUSHED"),
        # Hazmat warning diamond plaque on drum front
        mbox(m, "HazardLbl", (0.16, 0.010, 0.16), (-0.16, -0.262, 0.48), (0, math.pi * 0.25, 0), tile="HAZARD_YELLOW", bevel=0.002),
    ]
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_ChemHazardDrum.fbx"), "Prop_Loot_ChemHazardDrum")


def build_server_rack(out_dir, tex_dir):
    """Server-Rack / Schaltschrank / USV-Schrank: 19-inch steel cabinet with LED rails & top cable glands."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "Plinth", (0.72, 0.66, 0.07), (0, 0, 0.035), tile="RUBBER_DARK", bevel=0.005),
        mbox(m, "Frame", (0.72, 0.66, 1.62), (0, 0, 0.88), tile="STEEL_DARK_SAFE", bevel=0.010),
        mbox(m, "DoorRecess", (0.64, 0.026, 1.50), (0, -0.326, 0.88), tile="STEEL_LOCKER_BLUEGREY", bevel=0.006),
        mbox(m, "GlassBand", (0.52, 0.012, 1.38), (0, -0.340, 0.88), tile="SCREEN_UI_DARK", bevel=0.002, face_fit="Y"),
        mbox(m, "Handle", (0.028, 0.036, 0.16), (0.285, -0.352, 0.88), tile="STAINLESS_BRUSHED", bevel=0.004),
        mbox(m, "WarnBadge", (0.13, 0.010, 0.13), (-0.18, -0.346, 1.46), tile="HAZARD_YELLOW", bevel=0.002),
    ]
    # 19-inch horizontal blade server dividers
    for bz in (0.34, 0.56, 0.78, 1.00, 1.22):
        objs.append(mbox(m, f"Blade_{bz:.2f}", (0.56, 0.016, 0.026), (0, -0.345, bz), tile="STEEL_DARK_SAFE", bevel=0.002))
    # Top cable glands
    for gx in (-0.16, 0.0, 0.16):
        objs.append(mcyl(m, f"Gland_{gx:.2f}", 0.032, 0.055, 10, (gx, 0.08, 1.718), tile="RUBBER_DARK"))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_ServerRack.fbx"), "Prop_Loot_ServerRack")


def build_computer_desk(out_dir, tex_dir):
    """Büro-PC / Amts-PC / Diagnose-PC / Büro-Elektronik: German office desk, tower, monitor & keyboard."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "Desktop", (1.14, 0.62, 0.042), (0, 0, 0.74), tile="WOOD_OAK_WARM", bevel=0.007),
        # Right drawer pedestal
        mbox(m, "Pedestal", (0.38, 0.54, 0.68), (0.34, 0.02, 0.38), tile="STEEL_OFFICE_GREY", bevel=0.007),
        mbox(m, "DrawerTop", (0.34, 0.020, 0.18), (0.34, -0.258, 0.60), tile="STEEL_OFFICE_GREY", bevel=0.004),
        mbox(m, "DrawerMid", (0.34, 0.020, 0.20), (0.34, -0.258, 0.39), tile="STEEL_OFFICE_GREY", bevel=0.004),
        mbox(m, "DrawerBot", (0.34, 0.020, 0.20), (0.34, -0.258, 0.17), tile="STEEL_OFFICE_GREY", bevel=0.004),
        mbox(m, "PullT", (0.14, 0.018, 0.016), (0.34, -0.274, 0.60), tile="STAINLESS_BRUSHED", bevel=0.003),
        mbox(m, "PullM", (0.14, 0.018, 0.016), (0.34, -0.274, 0.39), tile="STAINLESS_BRUSHED", bevel=0.003),
        mbox(m, "PullB", (0.14, 0.018, 0.016), (0.34, -0.274, 0.17), tile="STAINLESS_BRUSHED", bevel=0.003),
        # Left steel C-leg
        mbox(m, "LegFootL", (0.06, 0.56, 0.045), (-0.50, 0, 0.0225), tile="STEEL_DARK_SAFE", bevel=0.005),
        mbox(m, "LegPostL", (0.055, 0.08, 0.69), (-0.50, 0.16, 0.385), tile="STEEL_DARK_SAFE", bevel=0.005),
        # PC Tower (on left desk corner) + 16:9 monitor + keyboard + mouse + folder stack
        mbox(m, "PcTower", (0.20, 0.40, 0.42), (-0.42, 0.08, 0.97), tile="STEEL_DARK_SAFE", bevel=0.008),
        mbox(m, "MonStandBase", (0.22, 0.18, 0.018), (0.0, 0.14, 0.77), tile="STEEL_DARK_SAFE", bevel=0.004),
        mbox(m, "MonStandNeck", (0.055, 0.036, 0.22), (0.0, 0.18, 0.88), tile="STEEL_DARK_SAFE", bevel=0.004),
        mbox(m, "MonitorFrame", (0.56, 0.038, 0.34), (0.0, 0.15, 1.04), tile="RUBBER_DARK", bevel=0.008),
        mbox(m, "MonitorScreen", (0.51, 0.008, 0.29), (0.0, 0.128, 1.04), tile="SCREEN_UI_DARK", bevel=0.001, face_fit="Y"),
        mbox(m, "Keyboard", (0.42, 0.15, 0.022), (-0.02, -0.14, 0.772), tile="RUBBER_DARK", bevel=0.004),
        mbox(m, "Mouse", (0.064, 0.11, 0.028), (0.27, -0.14, 0.775), tile="RUBBER_DARK", bevel=0.012, segs=2),
        mbox(m, "PaperStack", (0.22, 0.29, 0.048), (0.41, 0.08, 0.785), (0, 0, -0.15), tile="LABELS_PAPER_INDEX", bevel=0.003, face_fit="Z"),
    ]
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_ComputerDesk.fbx"), "Prop_Loot_ComputerDesk")


def build_control_console(out_dir, tex_dir):
    """Leitstand-Konsole / Steuerpult / Not-Abschalt-Pult: sloped industrial operator console w/ e-stop & screens."""
    m = _new_scene(tex_dir)
    objs = [
        mbox(m, "Plinth", (1.06, 0.60, 0.07), (0, 0, 0.035), tile="RUBBER_DARK", bevel=0.005),
        mbox(m, "BaseCab", (1.10, 0.62, 0.74), (0, 0.02, 0.44), tile="STEEL_LOCKER_BLUEGREY", bevel=0.010),
        mbox(m, "DoorL", (0.48, 0.024, 0.60), (-0.26, -0.298, 0.44), tile="STEEL_LOCKER_BLUEGREY", bevel=0.005),
        mbox(m, "DoorR", (0.48, 0.024, 0.60), (0.26, -0.298, 0.44), tile="STEEL_LOCKER_BLUEGREY", bevel=0.005),
        # Sloped front operator desk + vertical upper display hood
        mbox(m, "ControlDeck", (1.10, 0.44, 0.14), (0, -0.10, 0.86), (0.28, 0, 0), tile="STEEL_DARK_SAFE", bevel=0.008),
        mbox(m, "DisplayHood", (1.10, 0.28, 0.38), (0, 0.18, 1.04), tile="STEEL_LOCKER_BLUEGREY", bevel=0.010),
        mbox(m, "ScreenL", (0.42, 0.012, 0.24), (-0.24, 0.034, 1.05), tile="SCREEN_UI_DARK", bevel=0.002, face_fit="Y"),
        mbox(m, "ScreenR", (0.42, 0.012, 0.24), (0.24, 0.034, 1.05), tile="SCREEN_UI_DARK", bevel=0.002, face_fit="Y"),
        # Iconic German red mushroom Emergency-Stop button (Not-Aus) on yellow plate!
        mbox(m, "EStopPlate", (0.11, 0.11, 0.020), (0.38, -0.18, 0.915), (0.28, 0, 0), tile="HAZARD_YELLOW", bevel=0.003),
        mcyl(m, "EStopBtn", 0.036, 0.042, 12, (0.38, -0.185, 0.945), (0.28, 0, 0), tile="TOOL_RED_ENAMEL"),
        # Rotary selector dials & hazard stripe
        mbox(m, "WarnStrip", (1.105, 0.015, 0.055), (0, -0.312, 0.77), tile="HAZARD_YELLOW", bevel=0.002),
    ]
    for dx in (-0.38, -0.22, -0.06, 0.10):
        objs.append(mcyl(m, f"Dial_{dx:.2f}", 0.026, 0.030, 10, (dx, -0.14, 0.935), (0.28, 0, 0), tile="STAINLESS_BRUSHED"))
        objs.append(mbox(m, f"Toggle_{dx:.2f}", (0.028, 0.028, 0.024), (dx, -0.04, 0.965), (0.28, 0, 0), tile="HAZARD_YELLOW", bevel=0.003))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_ControlConsole.fbx"), "Prop_Loot_ControlConsole")


def build_radio_station(out_dir, tex_dir):
    """Funkgerät / Einsatz-Funk: tactical dispatch transceiver rig on folding field stand w/ antenna & handset."""
    m = _new_scene(tex_dir)
    objs = [
        # Sturdy steel field desk stand
        mbox(m, "DeskTop", (0.78, 0.48, 0.038), (0, 0, 0.72), tile="WOOD_OAK_WARM", bevel=0.006),
        mbox(m, "CrossBar", (0.70, 0.038, 0.038), (0, 0.16, 0.24), tile="STEEL_DARK_SAFE", bevel=0.004),
        # Olive-drab ruggedized transceiver chassis + frequency face + speaker grille
        mbox(m, "RadioBox", (0.48, 0.30, 0.26), (-0.06, 0.04, 0.87), tile="MIL_OLIVE_DRAB", bevel=0.010),
        mbox(m, "RadioFace", (0.44, 0.016, 0.22), (-0.06, -0.115, 0.87), tile="STEEL_DARK_SAFE", bevel=0.004),
        mbox(m, "FreqScreen", (0.20, 0.008, 0.078), (-0.14, -0.125, 0.92), tile="SCREEN_UI_DARK", bevel=0.001, face_fit="Y"),
        mbox(m, "SpeakerGrille", (0.14, 0.012, 0.14), (0.09, -0.125, 0.87), tile="RUBBER_DARK", bevel=0.003),
        # Tuning knobs + handset cradle + microphone handset
        mcyl(m, "KnobA", 0.024, 0.026, 10, (-0.19, -0.132, 0.81), (math.pi * 0.5, 0, 0), tile="STAINLESS_BRUSHED"),
        mcyl(m, "KnobB", 0.024, 0.026, 10, (-0.11, -0.132, 0.81), (math.pi * 0.5, 0, 0), tile="STAINLESS_BRUSHED"),
        mbox(m, "Handset", (0.075, 0.046, 0.19), (0.24, -0.08, 0.82), (0.22, 0, -0.18), tile="RUBBER_DARK", bevel=0.010),
        # Side battery pack + whip antenna extending cleanly upward
        mbox(m, "BatteryPack", (0.16, 0.24, 0.12), (0.27, 0.08, 0.80), tile="STEEL_DARK_SAFE", bevel=0.006),
        mbox(m, "AntBase", (0.045, 0.045, 0.065), (-0.23, 0.12, 1.03), tile="STAINLESS_BRUSHED", bevel=0.004),
        mrod(m, "WhipAntenna", (-0.23, 0.12, 1.05), (-0.26, 0.16, 1.56), 0.011, 8, tile="STEEL_DARK_SAFE"),
        mcyl(m, "WhipTip", 0.016, 0.036, 8, (-0.26, 0.16, 1.57), tile="TOOL_RED_ENAMEL"),
        mbox(m, "LogBook", (0.22, 0.16, 0.026), (-0.12, -0.15, 0.752), (0, 0, 0.12), tile="LABELS_PAPER_INDEX", bevel=0.003, face_fit="Z"),
    ]
    for sx in (-0.34, 0.34):
        for sy in (-0.19, 0.19):
            objs.append(mbox(m, f"Leg_{sx:.2f}_{sy:.2f}", (0.042, 0.042, 0.705), (sx, sy, 0.3525), tile="STEEL_DARK_SAFE", bevel=0.004))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_RadioStation.fbx"), "Prop_Loot_RadioStation")


def _make_lofted_tube(mat, name, rings, tile="MIL_OLIVE_DRAB", smooth=True, cap_ends=True):
    """Builds a watertight closed lofted mesh from a list of equal-length 3D vertex rings."""
    bm = bmesh.new()
    n_seg = len(rings[0])
    ring_verts = []
    for ring in rings:
        ring_verts.append([bm.verts.new(Vector(p)) for p in ring])
    for i in range(len(ring_verts) - 1):
        r0 = ring_verts[i]
        r1 = ring_verts[i + 1]
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
    if cap_ends and len(ring_verts) >= 2:
        c0 = sum((v.co for v in ring_verts[0]), Vector((0.0, 0.0, 0.0))) / float(n_seg)
        vc0 = bm.verts.new(c0)
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm.faces.new((vc0, ring_verts[0][jn], ring_verts[0][j]))
        c1 = sum((v.co for v in ring_verts[-1]), Vector((0.0, 0.0, 0.0))) / float(n_seg)
        vc1 = bm.verts.new(c1)
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm.faces.new((vc1, ring_verts[-1][j], ring_verts[-1][jn]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    _attach_mat(obj, mat, tile)
    for p in obj.data.polygons:
        p.use_smooth = smooth
    return obj


def _make_swept_strap(mat, name, path_pts, width=0.032, thickness=0.008, side_vec=(1.0, 0.0, 0.0), tile="RUBBER_DARK", smooth=False, closed=False):
    """Sweeps a closed rectangular cross-section along a 3D polyline (watertight webbing strap/handle/ring)."""
    pts = [Vector(p) for p in path_pts]
    side = Vector(side_vec).normalized()
    rings = []
    n_pts = len(pts)
    for i, p in enumerate(pts):
        if closed:
            t = (pts[(i + 1) % n_pts] - pts[(i - 1) % n_pts]).normalized()
        elif i == 0:
            t = (pts[1] - pts[0]).normalized()
        elif i == n_pts - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t = (pts[i + 1] - pts[i - 1]).normalized()
        s = (side - t * side.dot(t))
        if s.length < 1e-4:
            alt = Vector((0.0, 1.0, 0.0)) if abs(t.y) < 0.8 else Vector((0.0, 0.0, 1.0))
            s = (alt - t * alt.dot(t))
        s.normalize()
        n = t.cross(s).normalized()
        hw = width * 0.5
        ht = thickness * 0.5
        rings.append([
            p - s * hw - n * ht,
            p + s * hw - n * ht,
            p + s * hw + n * ht,
            p - s * hw + n * ht,
        ])
    bm = bmesh.new()
    ring_verts = [[bm.verts.new(v) for v in r] for r in rings]
    seg_count = n_pts if closed else n_pts - 1
    for i in range(seg_count):
        r0 = ring_verts[i]
        r1 = ring_verts[(i + 1) % n_pts]
        for j in range(4):
            jn = (j + 1) % 4
            bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
    if not closed:
        bm.faces.new(tuple(reversed(ring_verts[0])))
        bm.faces.new(tuple(ring_verts[-1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    _attach_mat(obj, mat, tile)
    for p in obj.data.polygons:
        p.use_smooth = smooth
    return obj


def build_fridge(out_dir, tex_dir):
    """Kühlschrank: German household Kühl-Gefrierkombination (~0.62 x 0.64 x 1.68 m)."""
    m = _new_scene(tex_dir)
    # Body centered slightly back (+Y) so front handles (-Y) & rear condenser (+Y) stay ~0.64 m total depth
    body_cy = 0.032
    body_d = 0.495
    body_back = body_cy + body_d * 0.5    # +0.2795
    objs = [
        # Recessed dark plinth / base vent housing + front louver slats
        mbox(m, "BaseHousing", (0.58, 0.44, 0.068), (0.0, 0.03, 0.048), tile="RUBBER_DARK", bevel=0.004),
        mbox(m, "ToeVentFrame", (0.56, 0.018, 0.056), (0.0, -0.222, 0.048), tile="RUBBER_DARK", bevel=0.003),
        # Main enameled insulated cabinet
        mbox(m, "Cabinet", (0.616, body_d, 1.615), (0.0, body_cy, 0.8475), tile="MED_WHITE_ENAMEL", bevel=0.012, segs=2),
        # Subtle top cap lip & dark brushed trim fascia strip above fridge door
        mbox(m, "TopCap", (0.620, body_d + 0.014, 0.028), (0.0, body_cy - 0.005, 1.666), tile="MED_WHITE_ENAMEL", bevel=0.007, segs=1),
        mbox(m, "TopTrim", (0.608, 0.016, 0.034), (0.0, -0.222, 1.628), tile="RUBBER_DARK", bevel=0.003),
        mbox(m, "ControlDialTrim", (0.14, 0.010, 0.020), (0.17, -0.232, 1.628), tile="STAINLESS_BRUSHED", bevel=0.002),
        # Recessed horizontal door split divider / shadow reveal
        mbox(m, "MidDivider", (0.594, 0.032, 0.022), (0.0, -0.224, 0.620), tile="RUBBER_DARK", bevel=0.002),
        # Rubber magnetic door gaskets (clearly visible dark frame edging between doors & carcass)
        mbox(m, "GasketFreezer", (0.596, 0.024, 0.512), (0.0, -0.226, 0.352), tile="RUBBER_DARK", bevel=0.004),
        mbox(m, "GasketFridge", (0.596, 0.024, 0.960), (0.0, -0.226, 1.116), tile="RUBBER_DARK", bevel=0.004),
        # Separate freezer (bottom) and cooling (top) enameled doors with rounded European front bevel
        mbox(m, "DoorFreezer", (0.610, 0.044, 0.518), (0.0, -0.252, 0.352), tile="MED_WHITE_ENAMEL", bevel=0.014, segs=2),
        mbox(m, "DoorFridge", (0.610, 0.044, 0.968), (0.0, -0.252, 1.116), tile="MED_WHITE_ENAMEL", bevel=0.014, segs=2),
        # Stainless bottom kick guard accent on freezer door & minimalist Liebherr/Bosch-style badge bar on upper door
        mbox(m, "DoorKickAccent", (0.586, 0.008, 0.026), (0.0, -0.274, 0.115), tile="STAINLESS_BRUSHED", bevel=0.002),
        mbox(m, "BrandPlaque", (0.145, 0.008, 0.020), (0.0, -0.275, 1.505), tile="STAINLESS_BRUSHED", bevel=0.002),
        # Subtle worn scuff/wear protective edge strip on handle side
        mbox(m, "WearStripUpper", (0.012, 0.010, 0.32), (-0.285, -0.270, 0.98), tile="STAINLESS_BRUSHED", bevel=0.002),
        # Vertical brushed stainless bar handles (left side)
        mbox(m, "HandleFridge", (0.024, 0.020, 0.44), (-0.248, -0.300, 1.00), tile="STAINLESS_BRUSHED", bevel=0.006, segs=2),
        mbox(m, "HandleFreezer", (0.024, 0.020, 0.22), (-0.248, -0.300, 0.46), tile="STAINLESS_BRUSHED", bevel=0.006, segs=2),
        # Rear lower compressor bay recess housing + tucked compressor drum (total depth strictly ~0.635 m!)
        mbox(m, "CompBayBack", (0.54, 0.05, 0.28), (0.0, body_back - 0.018, 0.19), tile="RUBBER_DARK", bevel=0.004),
        mcyl(m, "CompressorDrum", 0.068, 0.20, 16, (-0.11, body_back - 0.022, 0.17), (0.0, math.pi * 0.5, 0.0), tile="RUBBER_DARK"),
        mcyl(m, "FilterDryer", 0.020, 0.12, 10, (0.14, body_back + 0.008, 0.20), tile="STAINLESS_BRUSHED"),
        # Rear side frame rails for condenser coil grid
        mbox(m, "CondenserRailL", (0.016, 0.018, 1.08), (-0.23, body_back + 0.014, 0.94), tile="RUBBER_DARK", bevel=0.003),
        mbox(m, "CondenserRailR", (0.016, 0.018, 1.08), (0.23, body_back + 0.014, 0.94), tile="RUBBER_DARK", bevel=0.003),
        # Rear upper heat-escape lip & protective grille frame
        mbox(m, "CompGuardBar", (0.52, 0.014, 0.018), (0.0, body_back + 0.026, 0.28), tile="STAINLESS_BRUSHED", bevel=0.003),
    ]
    # 4 rubber leveling feet grounded at Z == 0.0
    for sx in (-0.255, 0.255):
        for sy in (-0.175, 0.230):
            objs.append(mcyl(m, f"Foot_{sx:.2f}_{sy:.2f}", 0.028, 0.032, 12, (sx, sy, 0.016), tile="RUBBER_DARK"))
    # Toe-kick horizontal cooling louvers
    for lz in (0.032, 0.048, 0.064):
        objs.append(mbox(m, f"ToeLouver_{lz:.3f}", (0.52, 0.012, 0.008), (0.0, -0.232, lz), tile="STAINLESS_BRUSHED", bevel=0.001))
    # Handle standoffs cleanly connecting handle bars to door fronts
    for hz in (0.83, 1.17):
        objs.append(mbox(m, f"HPostU_{hz:.2f}", (0.022, 0.034, 0.022), (-0.248, -0.282, hz), tile="STAINLESS_BRUSHED", bevel=0.003))
    for hz in (0.38, 0.54):
        objs.append(mbox(m, f"HPostL_{hz:.2f}", (0.022, 0.034, 0.022), (-0.248, -0.282, hz), tile="STAINLESS_BRUSHED", bevel=0.003))
    # Right-side door hinges (top, center split, bottom)
    for hz in (0.125, 0.620, 1.608):
        objs.append(mbox(m, f"HingeBracket_{hz:.3f}", (0.026, 0.044, 0.022), (0.295, -0.222, hz), tile="STAINLESS_BRUSHED", bevel=0.003))
        objs.append(mcyl(m, f"HingePin_{hz:.3f}", 0.010, 0.034, 10, (0.300, -0.244, hz), tile="STAINLESS_BRUSHED"))
    # Rear condenser horizontal radiator tubes + stainless bracket clamps
    for i in range(11):
        tz = 0.44 + i * 0.098
        objs.append(mrod(m, f"CondTube_{i}", (-0.23, body_back + 0.016, tz), (0.23, body_back + 0.016, tz), 0.006, 8, tile="RUBBER_DARK"))
    for i, tz in enumerate((0.52, 0.94, 1.36)):
        for sx in (-0.228, 0.228):
            objs.append(mbox(m, f"CondClamp_{i}_{sx:.2f}", (0.022, 0.020, 0.024), (sx, body_back + 0.014, tz), tile="STAINLESS_BRUSHED", bevel=0.002))
    # subtle stainless shelf vent recess on top back edge
    objs.append(mbox(m, "RearTopLip", (0.58, 0.022, 0.024), (0.0, body_back + 0.008, 1.662), tile="STAINLESS_BRUSHED", bevel=0.003))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_Fridge.fbx"), "Prop_Loot_Fridge")


def build_dresser(out_dir, tex_dir):
    """Kommode: European living/bedroom 4-drawer chest (~0.95 x 0.46 x 0.86 m), 2 drawers slightly ajar."""
    m = _new_scene(tex_dir)
    objs = [
        # Recessed plinth base + 4 solid floor blocks grounded cleanly at Z == 0.0
        mbox(m, "Plinth", (0.87, 0.37, 0.072), (0.0, 0.025, 0.044), tile="WOOD_OAK_WARM", bevel=0.005),
        mbox(m, "PlinthTrimF", (0.88, 0.022, 0.048), (0.0, -0.158, 0.036), tile="WOOD_OAK_WARM", bevel=0.004),
        # Carcass panels (closed solid box + overhanging oak deck top)
        mbox(m, "BodyCore", (0.90, 0.40, 0.744), (0.0, 0.018, 0.452), tile="WOOD_OAK_WARM", bevel=0.008),
        mbox(m, "TopPlate", (0.95, 0.44, 0.036), (0.0, 0.005, 0.842), tile="WOOD_OAK_WARM", bevel=0.008, segs=2),
        # Rear decorative frame strip / enclosed backing seam
        mbox(m, "BackPanel", (0.86, 0.016, 0.71), (0.0, 0.214, 0.452), tile="WOOD_OAK_WARM", bevel=0.002),
    ]
    for sx in (-0.41, 0.41):
        for sy in (-0.135, 0.175):
            objs.append(mbox(m, f"Foot_{sx:.2f}_{sy:.2f}", (0.068, 0.068, 0.020), (sx, sy, 0.010), tile="WOOD_OAK_WARM", bevel=0.003))
    # Side vertical decorative stiles flanking the drawer bay
    for sx in (-0.436, 0.436):
        objs.append(mbox(m, f"SideStile_{sx:.2f}", (0.032, 0.020, 0.744), (sx, -0.184, 0.452), tile="WOOD_OAK_WARM", bevel=0.004))

    # 4 drawers: bottom closed, 2nd pulled 2.2 cm ajar, 3rd closed, top pulled 2.6 cm ajar
    drawer_specs = [
        (0.186, 0.170, 0.000),
        (0.372, 0.170, -0.022),
        (0.558, 0.170, 0.000),
        (0.731, 0.146, -0.026),
    ]
    for i, (dz, dh, pull) in enumerate(drawer_specs):
        # Horizontal oak rail divider under upper drawers so gaps feel recessed & crisp
        if i > 0:
            div_z = dz - dh * 0.5 - 0.007
            objs.append(mbox(m, f"Rail_{i}", (0.84, 0.018, 0.010), (0.0, -0.184, div_z), tile="WOOD_OAK_WARM", bevel=0.002))
        fy = -0.194 + pull
        # Drawer side box rails for ajar drawers so zero gaps appear from side angles
        if abs(pull) > 0.001:
            box_d = 0.055
            box_cy = fy + 0.010 + box_d * 0.5
            objs.append(mbox(m, f"TrayL_{i}", (0.016, box_d, dh - 0.026), (-0.398, box_cy, dz), tile="WOOD_OAK_WARM", bevel=0.002))
            objs.append(mbox(m, f"TrayR_{i}", (0.016, box_d, dh - 0.026), (0.398, box_cy, dz), tile="WOOD_OAK_WARM", bevel=0.002))
            objs.append(mbox(m, f"TrayBot_{i}", (0.81, box_d, 0.014), (0.0, box_cy, dz - dh * 0.5 + 0.018), tile="WOOD_CREAM_SHAKER", bevel=0.002))
        # Cream shaker drawer front + recessed beveled inner frame border
        objs.append(mbox(m, f"DrawerFront_{i}", (0.834, 0.022, dh), (0.0, fy, dz), tile="WOOD_CREAM_SHAKER", bevel=0.006))
        objs.append(mbox(m, f"DrawerTrim_{i}", (0.746, 0.008, dh - 0.048), (0.0, fy - 0.013, dz), tile="WOOD_CREAM_SHAKER", bevel=0.003))
        # Top/bottom oak accent trim lip across shaker panel edge for rich two-tone readability
        objs.append(mbox(m, f"DrawerLipT_{i}", (0.836, 0.010, 0.012), (0.0, fy - 0.008, dz + dh * 0.5 - 0.006), tile="WOOD_OAK_WARM", bevel=0.002))
        # Dual metal bow handles (bar + two standoff posts)
        for side_idx, hx in enumerate((-0.22, 0.22)):
            objs.append(mbox(m, f"PullBar_{i}_{side_idx}", (0.142, 0.012, 0.014), (hx, fy - 0.036, dz + 0.006), tile="STEEL_OFFICE_GREY", bevel=0.003))
            for px in (hx - 0.056, hx + 0.056):
                objs.append(mbox(m, f"PullPost_{i}_{side_idx}_{px:.2f}", (0.014, 0.024, 0.012), (px, fy - 0.024, dz + 0.006), tile="STEEL_OFFICE_GREY", bevel=0.002))
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_Dresser.fbx"), "Prop_Loot_Dresser")


def build_wood_shelf(out_dir, tex_dir):
    """Holzregal: open German living/pantry wooden bookcase (~1.00 x 0.38 x 1.72 m) with integrated storage props."""
    m = _new_scene(tex_dir)
    objs = [
        # Recessed plinth base & solid enclosed rear panel
        mbox(m, "Plinth", (0.94, 0.33, 0.080), (0.0, 0.015, 0.040), tile="WOOD_OAK_WARM", bevel=0.004),
        mbox(m, "BackPanel", (0.96, 0.020, 1.63), (0.0, 0.178, 0.895), tile="WOOD_OAK_WARM", bevel=0.003),
        # Thick oak side cheeks
        mbox(m, "SideL", (0.032, 0.372, 1.70), (-0.480, 0.0, 0.85), tile="WOOD_OAK_WARM", bevel=0.005),
        mbox(m, "SideR", (0.032, 0.372, 1.70), (0.480, 0.0, 0.85), tile="WOOD_OAK_WARM", bevel=0.005),
        # Top overhanging cornice plate (strictly 1.00 x 0.38 m, top at Z == 1.72)
        mbox(m, "TopCap", (1.00, 0.380, 0.028), (0.0, 0.0, 1.706), tile="WOOD_OAK_WARM", bevel=0.006),
    ]
    # 5 horizontal shelves (bottom Z=0.093, then 0.41, 0.73, 1.05, 1.37)
    shelf_zs = (0.093, 0.410, 0.730, 1.050, 1.370)
    shelf_h = 0.026
    for i, sz in enumerate(shelf_zs):
        objs.append(mbox(m, f"Shelf_{i}", (0.930, 0.348, shelf_h), (0.0, -0.006, sz), tile="WOOD_OAK_WARM", bevel=0.004))

    # Bay tops (exact surface Z coordinates for zero floating/sinking)
    b0, b1, b2, b3, b4 = [sz + shelf_h * 0.5 for sz in shelf_zs]

    # Integrated everyday props kept strictly within interior X [-0.45..+0.45], Y [-0.155..+0.155]
    # Bay 0: folded/stacked kraft storage boxes + front shipping labels
    objs.extend([
        mbox(m, "B0_BoxL", (0.34, 0.28, 0.21), (-0.25, 0.00, b0 + 0.105), tile="CARDBOARD_KRAFT", bevel=0.006),
        mbox(m, "B0_LblL", (0.12, 0.006, 0.070), (-0.25, -0.143, b0 + 0.120), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"),
        mbox(m, "B0_BoxR", (0.32, 0.27, 0.16), (0.21, 0.01, b0 + 0.080), (0.0, 0.0, -0.08), tile="CARDBOARD_KRAFT", bevel=0.006),
        mbox(m, "B0_LidR", (0.335, 0.285, 0.028), (0.21, 0.01, b0 + 0.172), (0.0, 0.0, -0.08), tile="WOOD_CREAM_SHAKER", bevel=0.004),
        mbox(m, "B0_FlatCarton", (0.26, 0.24, 0.048), (0.19, 0.01, b0 + 0.210), (0.0, 0.0, 0.06), tile="CARDBOARD_KRAFT", bevel=0.004),
    ])
    # Bay 1: row of upright archive binders/books (with one tilted leaning) + labeled parcel
    binder_specs = [
        (-0.405, 0.056, 0.255, "WOOD_CREAM_SHAKER", 0.0),
        (-0.342, 0.052, 0.245, "CARDBOARD_KRAFT", 0.0),
        (-0.282, 0.058, 0.260, "WOOD_OAK_WARM", 0.0),
        (-0.215, 0.048, 0.240, "WOOD_CREAM_SHAKER", 0.0),
        (-0.130, 0.050, 0.242, "CARDBOARD_KRAFT", -0.22),
    ]
    for bi, (bx, bw, bh, btile, rot_y) in enumerate(binder_specs):
        cz = b1 + bh * 0.5 + (0.006 if abs(rot_y) > 0.01 else 0.0)
        objs.append(mbox(m, f"B1_Binder_{bi}", (bw, 0.24, bh), (bx, 0.02, cz), (0.0, rot_y, 0.0), tile=btile, bevel=0.004))
        if bi in (0, 2, 3):
            objs.append(mbox(m, f"B1_SpineLbl_{bi}", (bw * 0.68, 0.006, 0.064), (bx, -0.103, b1 + 0.175), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"))
    objs.extend([
        mbox(m, "B1_Parcel", (0.28, 0.26, 0.17), (0.26, 0.01, b1 + 0.085), (0.0, 0.0, 0.05), tile="CARDBOARD_KRAFT", bevel=0.006),
        mbox(m, "B1_ParcelLbl", (0.11, 0.006, 0.065), (0.25, -0.123, b1 + 0.100), (0.0, 0.0, 0.05), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"),
    ])
    # Bay 2: stacked cream-lidded archive box + paper/index notebook stack
    objs.extend([
        mbox(m, "B2_BoxBot", (0.36, 0.27, 0.155), (-0.18, 0.01, b2 + 0.0775), tile="CARDBOARD_KRAFT", bevel=0.006),
        mbox(m, "B2_BoxLid", (0.376, 0.286, 0.026), (-0.18, 0.01, b2 + 0.166), tile="WOOD_CREAM_SHAKER", bevel=0.004),
        mbox(m, "B2_Lbl", (0.11, 0.006, 0.058), (-0.18, -0.128, b2 + 0.085), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"),
        mbox(m, "B2_Paper1", (0.23, 0.29, 0.044), (0.23, 0.00, b2 + 0.022), (0.0, 0.0, -0.09), tile="LABELS_PAPER_INDEX", bevel=0.003, face_fit="Z"),
        mbox(m, "B2_Paper2", (0.22, 0.27, 0.036), (0.24, 0.01, b2 + 0.062), (0.0, 0.0, 0.07), tile="WOOD_CREAM_SHAKER", bevel=0.003),
        mbox(m, "B2_Paper3", (0.20, 0.25, 0.028), (0.23, 0.00, b2 + 0.094), (0.0, 0.0, -0.04), tile="LABELS_PAPER_INDEX", bevel=0.002, face_fit="Z"),
    ])
    # Bay 3: cream storage basket/box left + books right
    objs.extend([
        mbox(m, "B3_Crate", (0.30, 0.26, 0.175), (-0.26, 0.01, b3 + 0.0875), tile="WOOD_CREAM_SHAKER", bevel=0.010),
        mbox(m, "B3_CrateLbl", (0.11, 0.006, 0.052), (-0.26, -0.123, b3 + 0.100), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"),
        mbox(m, "B3_Folder", (0.22, 0.25, 0.032), (0.02, 0.02, b3 + 0.016), (0.0, 0.0, 0.10), tile="LABELS_PAPER_INDEX", bevel=0.002, face_fit="Z"),
    ])
    for bi, (bx, bw, bh, btile) in enumerate([
        (0.24, 0.048, 0.235, "CARDBOARD_KRAFT"),
        (0.295, 0.054, 0.250, "WOOD_CREAM_SHAKER"),
        (0.354, 0.046, 0.225, "WOOD_OAK_WARM"),
        (0.408, 0.052, 0.242, "CARDBOARD_KRAFT"),
    ]):
        objs.append(mbox(m, f"B3_Book_{bi}", (bw, 0.23, bh), (bx, 0.02, b3 + bh * 0.5), tile=btile, bevel=0.004))
    # Bay 4: upper pantry/archive cartons + flat books
    objs.extend([
        mbox(m, "B4_BankerBox", (0.35, 0.27, 0.215), (-0.23, 0.01, b4 + 0.1075), tile="CARDBOARD_KRAFT", bevel=0.007),
        mbox(m, "B4_BankerLbl", (0.12, 0.006, 0.068), (-0.23, -0.128, b4 + 0.120), tile="LABELS_PAPER_INDEX", bevel=0.001, face_fit="Y"),
        mbox(m, "B4_SmallCream", (0.22, 0.23, 0.145), (0.10, 0.02, b4 + 0.0725), (0.0, 0.0, -0.06), tile="WOOD_CREAM_SHAKER", bevel=0.007),
        mbox(m, "B4_LieBook1", (0.19, 0.25, 0.042), (0.34, 0.01, b4 + 0.021), (0.0, 0.0, 0.06), tile="CARDBOARD_KRAFT", bevel=0.004),
        mbox(m, "B4_LieBook2", (0.17, 0.22, 0.036), (0.33, 0.01, b4 + 0.060), (0.0, 0.0, -0.08), tile="LABELS_PAPER_INDEX", bevel=0.003, face_fit="Z"),
    ])
    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_WoodShelf.fbx"), "Prop_Loot_WoodShelf")


def build_duffel_bag(out_dir, tex_dir):
    """Reise-/Sporttasche: half-open olive survival duffel bag (~0.68 x 0.34 x 0.32 m) with soft creases & arched straps."""
    m = _new_scene(tex_dir)

    def duffel_ring(x_pos, ry, rz, center_z, slouch=0.0, pinch=1.0, top_dip=0.0, n_seg=24, x_norm=0.0):
        pts = []
        for j in range(n_seg):
            ang = 2.0 * math.pi * (j / float(n_seg))
            cy = math.cos(ang)
            cz = math.sin(ang)
            # Rounded trapezoidal / soft-bottom barrel profile
            sy = math.copysign(abs(cy) ** 0.78, cy) * ry
            sz = math.copysign(abs(cz) ** 0.80, cz) * rz
            # Flatten bottom slightly so the bag rests naturally on the floor
            if cz < -0.35:
                sz = -rz * (0.86 + 0.14 * max(0.0, 1.0 - abs(cy)))
                sy *= 1.05
            # Slight inward slouch taper near the top shoulder
            if cz > 0.0:
                sy *= (1.0 - 0.12 * (cz ** 1.4)) * pinch
            # Subtle fabric crease ripples along length + central sag
            ripple = 0.006 * math.sin(x_norm * 3.14159 * 2.5 + ang * 2.0) + 0.004 * math.sin(ang * 5.0 + x_norm * 4.0)
            y_out = sy * (1.0 + ripple * 2.2)
            z_out = center_z + sz + slouch * max(0.0, cz) + ripple
            # Soft zipper gully / slightly parted seam along the top ridge
            if cz > 0.84:
                gully = (cz - 0.84) / 0.16
                z_out -= top_dip * gully * (1.0 - 0.3 * abs(x_norm))
            pts.append((x_pos, y_out, max(0.010, z_out)))
        return pts

    # Main soft duffel body lofted from X = -0.245 to +0.245
    body_rings = []
    n_x = 17
    for i in range(n_x):
        t = i / float(n_x - 1)
        x_norm = t * 2.0 - 1.0
        x_pos = x_norm * 0.245
        # Soft pillowed taper toward end seams + slight sagging center
        end_taper = 1.0 - 0.11 * (abs(x_norm) ** 3.2)
        sag = -0.022 * math.cos(x_norm * math.pi * 0.5) ** 1.6
        pinch = 1.0 - 0.07 * math.cos(x_norm * math.pi * 0.5) ** 1.8
        ry = 0.150 * end_taper
        rz = 0.124 * end_taper
        top_dip = 0.016 * max(0.0, 1.0 - abs(x_norm) * 1.1)
        body_rings.append(duffel_ring(x_pos, ry, rz, 0.130, slouch=sag, pinch=pinch, top_dip=top_dip, n_seg=24, x_norm=x_norm))

    objs = [_make_lofted_tube(m, "DuffelBody", body_rings, tile="MIL_OLIVE_DRAB", smooth=True, cap_ends=True)]

    # Two rounded/beveled side end-pockets (extending smoothly to X = ±0.34)
    for side in (-1.0, 1.0):
        tag = "L" if side < 0 else "R"
        x_inner = side * 0.236
        x_outer = side * 0.336
        pkt_rings = []
        for s_t, r_mul in ((0.0, 0.90), (0.30, 0.96), (0.72, 0.92), (0.92, 0.78), (1.0, 0.58)):
            xp = x_inner + (x_outer - x_inner) * s_t
            pkt_rings.append(duffel_ring(xp, 0.126 * r_mul, 0.104 * r_mul, 0.116, slouch=-0.008 * s_t, pinch=0.98, top_dip=0.0, n_seg=20, x_norm=side * (0.8 + 0.2 * s_t)))
        if side < 0:
            pkt_rings.reverse()
        objs.append(_make_lofted_tube(m, f"EndPocket_{tag}", pkt_rings, tile="MIL_OLIVE_DRAB", smooth=True, cap_ends=True))
        # Dark seam piping ring joining end pocket to body
        pipe_pts = duffel_ring(side * 0.240, 0.136, 0.114, 0.120, slouch=-0.004, pinch=0.96, top_dip=0.0, n_seg=24, x_norm=side * 0.95)
        objs.append(_make_swept_strap(m, f"EndPiping_{tag}", pipe_pts, width=0.014, thickness=0.012, side_vec=(1.0, 0.0, 0.0), tile="RUBBER_DARK", smooth=True, closed=True))

        # Side shoulder-strap webbing tab + stainless D-ring loop tucked snugly on upper end pocket
        objs.append(mbox(m, f"DRingTab_{tag}", (0.044, 0.042, 0.020), (side * 0.298, 0.0, 0.194), (0.0, side * 0.48, 0.0), tile="RUBBER_DARK", bevel=0.005))
        dring_pts = []
        for k in range(12):
            ang = 2.0 * math.pi * (k / 12.0)
            dy = math.cos(ang) * 0.020
            dz = math.sin(ang) * 0.016
            dring_pts.append((side * 0.314 + side * 0.008 * (1.0 + math.sin(ang)) * 0.3, dy, 0.208 + dz * 0.55))
        objs.append(_make_swept_strap(m, f"DRing_{tag}", dring_pts, width=0.006, thickness=0.006, side_vec=(1.0, 0.0, 0.0), tile="STAINLESS_BRUSHED", smooth=True, closed=True))

    # Recessed top zipper track & slightly parted lips for unmistakable half-open duffel look
    objs.extend([
        mbox(m, "ZipRecess", (0.42, 0.036, 0.018), (0.0, 0.0, 0.222), tile="RUBBER_DARK", bevel=0.004),
        mbox(m, "ZipLipF", (0.41, 0.014, 0.018), (0.0, -0.020, 0.233), (-0.18, 0.0, 0.0), tile="RUBBER_DARK", bevel=0.004),
        mbox(m, "ZipLipB", (0.41, 0.014, 0.018), (0.0, 0.020, 0.233), (0.18, 0.0, 0.0), tile="RUBBER_DARK", bevel=0.004),
        # Dual brushed stainless zipper pulls slightly parted open in center
        mbox(m, "ZipPullL", (0.026, 0.016, 0.012), (-0.075, -0.004, 0.241), (0.0, -0.15, 0.12), tile="STAINLESS_BRUSHED", bevel=0.002),
        mbox(m, "ZipPullR", (0.026, 0.016, 0.012), (0.092, 0.004, 0.241), (0.0, 0.15, -0.14), tile="STAINLESS_BRUSHED", bevel=0.002),
        # Front zippered slip pocket (-Y face), cleanly framed between the two wrap-around straps
        mbox(m, "FrontPocket", (0.182, 0.026, 0.120), (0.0, -0.152, 0.120), (0.08, 0.0, 0.0), tile="MIL_OLIVE_DRAB", bevel=0.010, segs=2),
        mbox(m, "FrontZip", (0.156, 0.010, 0.012), (0.0, -0.166, 0.160), (0.08, 0.0, 0.0), tile="RUBBER_DARK", bevel=0.002),
        mbox(m, "FrontZipTab", (0.017, 0.012, 0.022), (-0.036, -0.172, 0.154), (0.12, 0.0, 0.0), tile="STAINLESS_BRUSHED", bevel=0.002),
    ])

    # Wrap-around reinforcement webbing straps snug around duffel belly at X = ±0.132,
    # reaching continuously up to the carry handle anchor points (zero floating strap ends!).
    for side in (-1.0, 1.0):
        tag = "L" if side < 0 else "R"
        xp = side * 0.132
        wrap_pts = []
        for k in range(25):
            ang = math.radians(-224.0 + 268.0 * (k / 24.0))
            cy = math.cos(ang)
            cz = math.sin(ang)
            ry, rz = 0.152, 0.126
            sy = math.copysign(abs(cy) ** 0.78, cy) * ry
            sz = math.copysign(abs(cz) ** 0.80, cz) * rz
            if cz < -0.35:
                sz = -rz * (0.86 + 0.14 * max(0.0, 1.0 - abs(cy)))
                sy *= 1.05
            if cz > 0.0:
                sy *= 0.90
            wrap_pts.append((xp, sy * 1.03, max(0.008, 0.130 + sz - 0.010 * max(0.0, cz))))
        objs.append(_make_swept_strap(m, f"WrapStrap_{tag}", wrap_pts, width=0.030, thickness=0.007, side_vec=(1.0, 0.0, 0.0), tile="RUBBER_DARK", smooth=True))

    # Two arched carry handles anchored precisely at X = ±0.132, joining tightly inside HandleWrap
    for y_sign, tag in ((-1.0, "F"), (1.0, "B")):
        arch_pts = []
        for k in range(15):
            u = k / 14.0
            ax = -0.132 + 0.264 * u
            s = math.sin(u * math.pi)
            ay = y_sign * (0.104 - 0.086 * (s ** 1.15))
            az = 0.194 + 0.112 * (s ** 0.80)
            arch_pts.append((ax, ay, az))
        objs.append(_make_swept_strap(m, f"CarryStrap_{tag}", arch_pts, width=0.026, thickness=0.008, side_vec=(0.0, 1.0, 0.0), tile="RUBBER_DARK", smooth=True))
    # Snug padded wrap grip tightly encircling both handle straps at the apex
    objs.append(mbox(m, "HandleWrap", (0.092, 0.062, 0.028), (0.0, 0.0, 0.304), tile="MIL_OLIVE_DRAB", bevel=0.011, segs=2))

    # 4 low rubber base skids touching Z == 0.0 cleanly (wide stable resting stance)
    for sx in (-0.16, 0.16):
        for sy in (-0.095, 0.095):
            objs.append(mbox(m, f"BasePad_{sx:.2f}_{sy:.2f}", (0.095, 0.038, 0.014), (sx, sy, 0.007), tile="RUBBER_DARK", bevel=0.004))

    _export_grounded(objs, os.path.join(out_dir, "Prop_Loot_DuffelBag.fbx"), "Prop_Loot_DuffelBag")


ASSET_BUILDERS = {
    "Prop_Loot_FilingCabinet": build_filing_cabinet,
    "Prop_Loot_MedCabinet": build_med_cabinet,
    "Prop_Loot_MedCase": build_med_case,
    "Prop_Loot_MedCooler": build_med_cooler,
    "Prop_Loot_MedCart": build_med_cart,
    "Prop_Loot_Safe": build_safe,
    "Prop_Loot_AmmoCrate": build_ammo_crate,
    "Prop_Loot_WeaponLocker": build_weapon_locker,
    "Prop_Loot_Locker": build_locker,
    "Prop_Loot_Wardrobe": build_wardrobe,
    "Prop_Loot_Toolbox": build_toolbox,
    "Prop_Loot_Workbench": build_workbench,
    "Prop_Loot_PartsShelf": build_parts_shelf,
    "Prop_Loot_KitchenPantry": build_kitchen_pantry,
    "Prop_Loot_CardboardBoxes": build_cardboard_boxes,
    "Prop_Loot_PalletStack": build_pallet_stack,
    "Prop_Loot_ChemHazardDrum": build_chem_hazard_drum,
    "Prop_Loot_ServerRack": build_server_rack,
    "Prop_Loot_ComputerDesk": build_computer_desk,
    "Prop_Loot_ControlConsole": build_control_console,
    "Prop_Loot_RadioStation": build_radio_station,
    "Prop_Loot_Fridge": build_fridge,
    "Prop_Loot_Dresser": build_dresser,
    "Prop_Loot_WoodShelf": build_wood_shelf,
    "Prop_Loot_DuffelBag": build_duffel_bag,
}


def render_loot_lookdev(model_dir, tex_dir, out_path, target_keys=None):
    """Renders selected (or all 25) loot container FBXs in a crisp Cycles CPU studio contact sheet."""
    keys = list(target_keys) if target_keys else list(ASSET_BUILDERS.keys())
    small_batch = len(keys) <= 4
    items = [
        {
            "fbx": os.path.join(model_dir, f"{k}.fbx"),
            "label": k.removeprefix("Prop_Loot_"),
            "yaw_deg": 32,
            "pitch_deg": 20 if small_batch else 22,
            "dist_mul": 2.75 if small_batch else 3.05,
        }
        for k in keys
    ]
    cols = 2 if small_batch else 5
    cell_w, cell_h = (640, 480) if small_batch else (440, 340)
    rows = (len(items) + cols - 1) // cols
    sheet_w, sheet_h = cols * cell_w, rows * cell_h
    sheet = np.full((sheet_h, sheet_w, 4), 0.14, dtype=np.float32)
    sheet[:, :, 3] = 1.0
    tmp_cell = os.path.join(REPO_ROOT, "Temp", "_tmp_loot_cell.png")
    os.makedirs(os.path.dirname(tmp_cell), exist_ok=True)

    alb = os.path.join(tex_dir, f"{ATLAS_PREFIX}_Albedo.png")
    nrm = os.path.join(tex_dir, f"{ATLAS_PREFIX}_Normal.png")
    msk = os.path.join(tex_dir, f"{ATLAS_PREFIX}_MaskMap.png")

    for idx, item in enumerate(items):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=os.path.abspath(item["fbx"]))
        meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
        if not meshes:
            continue
        for mat in bpy.data.materials:
            if MAT_ATLAS_NAME in mat.name:
                baker._wire_pbr_atlas_mat(mat, alb, nrm, msk)

        mn, mx = baker._compute_bounds(meshes)
        center = (mn + mx) * 0.5
        radius = max(0.35, (mx - mn).length * 0.5)

        scene = bpy.context.scene
        scene.render.engine = "CYCLES"
        scene.cycles.device = "CPU"
        scene.cycles.samples = 24 if small_batch else 16
        scene.cycles.use_denoising = True
        scene.render.resolution_x = cell_w
        scene.render.resolution_y = cell_h
        scene.render.image_settings.file_format = "PNG"
        scene.render.image_settings.color_mode = "RGBA"
        scene.view_settings.view_transform = "AgX"
        scene.view_settings.look = "AgX - Medium High Contrast"

        world = bpy.data.worlds.new("_LootLookdevWorld")
        world.use_nodes = True
        bg = world.node_tree.nodes.get("Background")
        if bg:
            bg.inputs["Color"].default_value = (0.22, 0.23, 0.25, 1.0)
            bg.inputs["Strength"].default_value = 0.62 if small_batch else 0.78
        scene.world = world

        bm = bmesh.new()
        bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=radius * 8.0)
        fm = bpy.data.meshes.new("_Floor")
        bm.to_mesh(fm)
        bm.free()
        floor = bpy.data.objects.new("_Floor", fm)
        floor.location = Vector((center.x, center.y, mn.z))
        scene.collection.objects.link(floor)
        fmat = bpy.data.materials.new("_FloorMat")
        fmat.use_nodes = True
        fbsdf = fmat.node_tree.nodes.get("Principled BSDF")
        if fbsdf:
            fbsdf.inputs["Base Color"].default_value = (0.22, 0.23, 0.25, 1.0)
            fbsdf.inputs["Roughness"].default_value = 0.80
        floor.data.materials.append(fmat)

        e_scale = (radius * 2.5) ** 2
        for lname, loff, emul, smul, col in [
            ("Key", (-2.0, -2.2, 2.3), 42.0 if small_batch else 55.0, 2.0, (1.0, 0.94, 0.86)),
            ("Fill", (2.3, -1.6, 1.3), 22.0 if small_batch else 26.0, 2.8, (0.76, 0.86, 1.0)),
            ("Rim", (0.6, 2.4, 2.1), 32.0 if small_batch else 42.0, 1.6, (0.90, 0.93, 1.0)),
        ]:
            ld = bpy.data.lights.new(lname, type="AREA")
            ld.energy = emul * e_scale
            ld.size = radius * smul
            ld.color = col
            lo = bpy.data.objects.new(lname, ld)
            scene.collection.objects.link(lo)
            lo.location = center + Vector(loff) * radius
            lo.rotation_euler = (center - lo.location).to_track_quat("-Z", "Y").to_euler()

        yaw = math.radians(item["yaw_deg"])
        pitch = math.radians(item["pitch_deg"])
        cam_d = bpy.data.cameras.new("_Cam")
        cam_d.lens = 50.0
        cam_o = bpy.data.objects.new("_Cam", cam_d)
        scene.collection.objects.link(cam_o)
        scene.camera = cam_o
        dir_v = Vector((math.sin(yaw) * math.cos(pitch), -math.cos(yaw) * math.cos(pitch), math.sin(pitch)))
        # Exact projected bounding-box fit so tall & wide containers never crop in 4:3 cells
        cam_rot = (-dir_v).to_track_quat("-Z", "Y")
        cam_right = cam_rot @ Vector((1.0, 0.0, 0.0))
        cam_up = cam_rot @ Vector((0.0, 1.0, 0.0))
        cam_fwd = cam_rot @ Vector((0.0, 0.0, -1.0))
        aspect = float(cell_w) / float(cell_h)
        vfov_half = math.atan((cam_d.sensor_width / aspect * 0.5) / cam_d.lens)
        hfov_half = math.atan((cam_d.sensor_width * 0.5) / cam_d.lens)
        if small_batch:
            fit_dist = 0.0
            for cx_b in (mn.x, mx.x):
                for cy_b in (mn.y, mx.y):
                    for cz_b in (mn.z, mx.z):
                        dv = Vector((cx_b, cy_b, cz_b)) - center
                        depth_c = dv.dot(cam_fwd)
                        need_h = abs(dv.dot(cam_right)) / max(1e-4, math.tan(hfov_half) * 0.80) - depth_c
                        need_v = abs(dv.dot(cam_up)) / max(1e-4, math.tan(vfov_half) * 0.78) - depth_c
                        fit_dist = max(fit_dist, need_h, need_v)
            cam_o.location = center + dir_v * max(radius * 2.2, fit_dist)
        else:
            cam_o.location = center + dir_v * (radius * item["dist_mul"])
        cam_o.rotation_euler = cam_rot.to_euler()

        scene.render.filepath = tmp_cell
        bpy.ops.render.render(write_still=True)

        img = bpy.data.images.load(tmp_cell, check_existing=False)
        try:
            buf = np.empty(cell_w * cell_h * 4, dtype=np.float32)
            img.pixels.foreach_get(buf)
            cell = buf.reshape((cell_h, cell_w, 4)).copy()
        finally:
            bpy.data.images.remove(img)
        cell[:2, :, :3] = 0.06
        cell[-2:, :, :3] = 0.06
        cell[:, :2, :3] = 0.06
        cell[:, -2:, :3] = 0.06
        r, c = idx // cols, idx % cols
        y_top = sheet_h - (r + 1) * cell_h
        x_left = c * cell_w
        sheet[y_top:y_top + cell_h, x_left:x_left + cell_w] = cell
        print(f"[LOOKDEV] {idx + 1}/{len(items)}: {item['label']}")

    if os.path.exists(tmp_cell):
        try:
            os.remove(tmp_cell)
        except Exception:
            pass
    baker._save_rgba_png(sheet, out_path, colorspace="sRGB", alpha=False)
    print(f"[LOOKDEV] Contact sheet -> {out_path} ({sheet_w}x{sheet_h})")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--all", action="store_true")
    parser.add_argument("--skip-bake", action="store_true")
    parser.add_argument("--lookdev", action="store_true")
    parser.add_argument("--lookdev-out", default="")
    parser.add_argument("--only", nargs="*", default=[])
    parser.add_argument("--out-models", default=DEFAULT_MODEL_OUT)
    parser.add_argument("--out-textures", default=DEFAULT_TEX_OUT)
    args, _ = parser.parse_known_args(argv)

    os.makedirs(args.out_models, exist_ok=True)
    os.makedirs(args.out_textures, exist_ok=True)

    alb_path = os.path.join(args.out_textures, f"{ATLAS_PREFIX}_Albedo.png")
    if not args.skip_bake or not os.path.exists(alb_path):
        bake_loot_atlas(args.out_textures, res=2048, samples=6)

    targets = [t.removesuffix(".fbx") for t in args.only] if args.only else list(ASSET_BUILDERS.keys())
    for key in targets:
        if key not in ASSET_BUILDERS:
            raise ValueError(f"Unknown loot container prop '{key}'")
        ASSET_BUILDERS[key](args.out_models, args.out_textures)

    print(f"[LOOT CONTAINERS] Exported {len(targets)} FBXs -> {args.out_models}")

    if args.lookdev:
        lookdev_path = args.lookdev_out if args.lookdev_out else os.path.join(REPO_ROOT, "Temp", "LootProps_LookDev_Sheet.png")
        render_loot_lookdev(args.out_models, args.out_textures, lookdev_path, target_keys=targets if args.only else None)


if __name__ == "__main__":
    main()
