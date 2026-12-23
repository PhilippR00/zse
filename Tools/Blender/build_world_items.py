"""
ZSE World Loot & Items Single-Owner Blender 5.0 FBX & PBR Texture Builder
=========================================================================
Generates 13 bespoke Clean-Gritty Stylized PBR 3D world pickup models matching
Docs/Art/Items/item_refs_medical_food.jpg and item_refs_ammo_tech.jpg.

Single-owner rule: imports ONLY blender_common.py (export-free) plus stdlib,
numpy, bpy, bmesh, and mathutils.

Exports:
  Assets/_Project/Art/Models/Items/Item_<Name>.fbx
  Assets/_Project/Art/Textures/Items/T_Item_<Name>_BaseMap.png   (512x512 sRGB)
  Assets/_Project/Art/Textures/Items/T_Item_<Name>_Normal.png    (512x512 OpenGL tangent, Non-Color)
  Assets/_Project/Art/Textures/Items/T_Item_<Name>_MaskMap.png   (512x512 Linear: R=Metallic, G=AO, B=1.0, A=Smoothness)
  Docs/Art/Items/preview_world_items.png                         (1920x1200 4x3 studio contact sheet)

Usage:
  blender --background --python Tools/Blender/build_world_items.py
  blender --background --python Tools/Blender/build_world_items.py -- --only Med_Antidote CannedFood
  blender --background --python Tools/Blender/build_world_items.py -- --skip-preview
"""

import argparse
import math
import os
import random
import sys
import time

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import blender_common as bc

MODELS_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Items")
TEX_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "Items")
PREVIEW_PATH = os.path.join(REPO_ROOT, "Docs", "Art", "Items", "preview_world_items.png")

TEX_SIZE = 512
MIN_TRIS = 150
MAX_TRIS = 2800


# ---------------------------------------------------------------------------
# Color & Image Helpers (Pure NumPy + bpy.data.images)
# ---------------------------------------------------------------------------

def _srgb_to_lin(c):
    c = np.clip(c, 0.0, 1.0)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def _srgb_tuple(r, g, b, a=1.0):
    def f(x):
        return x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4
    return (f(r), f(g), f(b), a)


def _box_blur_2d(arr, radius=2):
    k = 2 * radius + 1
    acc = np.zeros_like(arr, dtype=np.float32)
    for dy in range(-radius, radius + 1):
        acc += np.roll(arr, dy, axis=0)
    acc /= float(k)
    out = np.zeros_like(acc, dtype=np.float32)
    for dx in range(-radius, radius + 1):
        out += np.roll(acc, dx, axis=1)
    return out / float(k)


def _save_png(arr_rgba, out_path, colorspace="sRGB", alpha=False):
    h, w, _ = arr_rgba.shape
    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    img = bpy.data.images.new("_TmpItemSave", width=w, height=h, alpha=alpha)
    try:
        img.colorspace_settings.name = colorspace
        flat = np.clip(arr_rgba, 0.0, 1.0).astype(np.float32).ravel()
        img.pixels.foreach_set(flat)
        img.filepath_raw = abs_out
        img.file_format = "PNG"
        img.save(filepath=abs_out)
    finally:
        bpy.data.images.remove(img)


def _make_packed_numpy_image(name, arr_rgba, colorspace="sRGB"):
    h, w, _ = arr_rgba.shape
    old = bpy.data.images.get(name)
    if old is not None:
        bpy.data.images.remove(old)
    img = bpy.data.images.new(name, width=w, height=h, alpha=True)
    img.colorspace_settings.name = colorspace
    img.pixels.foreach_set(np.clip(arr_rgba, 0.0, 1.0).astype(np.float32).ravel())
    img.pack()
    return img


# ---------------------------------------------------------------------------
# Procedural Authoring Materials (Clean-Gritty Stylized PBR)
# ---------------------------------------------------------------------------

def _make_pbr_mat(
    name,
    color_srgb,
    color2_srgb=None,
    metallic=0.0,
    roughness=0.55,
    noise_scale=28.0,
    noise_detail=5.0,
    color_var=0.14,
    rough_var=0.08,
    bump_strength=0.06,
    bump_scale=45.0,
    stretch=(1.0, 1.0, 1.0),
):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = stretch
    nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])

    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = noise_scale
    noise.inputs["Detail"].default_value = noise_detail
    noise.inputs["Roughness"].default_value = 0.6
    nt.links.new(mp.outputs["Vector"], noise.inputs["Vector"])

    c1 = _srgb_tuple(*color_srgb)
    if color2_srgb is None:
        c2 = _srgb_tuple(
            max(0.0, color_srgb[0] * (1.0 - color_var)),
            max(0.0, color_srgb[1] * (1.0 - color_var)),
            max(0.0, color_srgb[2] * (1.0 - color_var)),
        )
    else:
        c2 = _srgb_tuple(*color2_srgb)

    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.inputs[6].default_value = c1
    mix.inputs[7].default_value = c2
    nt.links.new(noise.outputs["Fac"], mix.inputs[0])
    nt.links.new(mix.outputs[2], bsdf.inputs["Base Color"])

    bsdf.inputs["Metallic"].default_value = float(metallic)

    map_r = nt.nodes.new("ShaderNodeMapRange")
    map_r.inputs["From Min"].default_value = 0.25
    map_r.inputs["From Max"].default_value = 0.75
    map_r.inputs["To Min"].default_value = max(0.04, roughness - rough_var)
    map_r.inputs["To Max"].default_value = min(0.98, roughness + rough_var)
    nt.links.new(noise.outputs["Fac"], map_r.inputs["Value"])
    nt.links.new(map_r.outputs["Result"], bsdf.inputs["Roughness"])

    if bump_strength > 0.0:
        bnoise = nt.nodes.new("ShaderNodeTexNoise")
        bnoise.inputs["Scale"].default_value = bump_scale
        bnoise.inputs["Detail"].default_value = 6.0
        nt.links.new(mp.outputs["Vector"], bnoise.inputs["Vector"])
        bump = nt.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = float(bump_strength)
        bump.inputs["Distance"].default_value = 0.004
        nt.links.new(bnoise.outputs["Fac"], bump.inputs["Height"])
        nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def _make_image_mat(name, img_albedo, metallic=0.0, roughness=0.55, img_bump=None, bump_strength=0.08, img_metallic=None, uv_mode="OBJ_XY", bounds=(0.0, 1.0, 0.0, 1.0)):
    """Material driven by a NumPy-generated procedural graphic image mapped cleanly in Object space."""
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    comb = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])

    if uv_mode == "OBJ_XY":
        x0, x1, y0, y1 = bounds
        mx = nt.nodes.new("ShaderNodeMapRange")
        mx.inputs["From Min"].default_value = x0
        mx.inputs["From Max"].default_value = x1
        my = nt.nodes.new("ShaderNodeMapRange")
        my.inputs["From Min"].default_value = y0
        my.inputs["From Max"].default_value = y1
        nt.links.new(sep.outputs["X"], mx.inputs["Value"])
        nt.links.new(sep.outputs["Y"], my.inputs["Value"])
        nt.links.new(mx.outputs["Result"], comb.inputs["X"])
        nt.links.new(my.outputs["Result"], comb.inputs["Y"])
        vec_out = comb.outputs["Vector"]
    elif uv_mode == "OBJ_CYL":
        # bounds = (z0, z1, angle_offset_rad, unused)
        z0, z1, ang_off, _ = bounds
        at = nt.nodes.new("ShaderNodeMath")
        at.operation = "ARCTAN2"
        nt.links.new(sep.outputs["X"], at.inputs[0])
        nt.links.new(sep.outputs["Y"], at.inputs[1])
        add_a = nt.nodes.new("ShaderNodeMath")
        add_a.operation = "ADD"
        add_a.inputs[1].default_value = math.pi + ang_off
        nt.links.new(at.outputs["Value"], add_a.inputs[0])
        div_a = nt.nodes.new("ShaderNodeMath")
        div_a.operation = "DIVIDE"
        div_a.inputs[1].default_value = 2.0 * math.pi
        nt.links.new(add_a.outputs["Value"], div_a.inputs[0])
        frac = nt.nodes.new("ShaderNodeMath")
        frac.operation = "FRACT"
        nt.links.new(div_a.outputs["Value"], frac.inputs[0])

        mz = nt.nodes.new("ShaderNodeMapRange")
        mz.inputs["From Min"].default_value = z0
        mz.inputs["From Max"].default_value = z1
        nt.links.new(sep.outputs["Z"], mz.inputs["Value"])
        nt.links.new(frac.outputs["Value"], comb.inputs["X"])
        nt.links.new(mz.outputs["Result"], comb.inputs["Y"])
        vec_out = comb.outputs["Vector"]
    elif uv_mode == "AUTHOR_UV":
        uvm = nt.nodes.new("ShaderNodeUVMap")
        uvm.uv_map = "AuthorUV"
        vec_out = uvm.outputs["UV"]
    elif uv_mode == "MESH_UV":
        vec_out = tc.outputs["UV"]
    else:
        vec_out = tc.outputs["Object"]

    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img_albedo
    tex.extension = "REPEAT" if uv_mode == "OBJ_CYL" else "EXTEND"
    nt.links.new(vec_out, tex.inputs["Vector"])
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])

    if img_metallic is not None:
        tm = nt.nodes.new("ShaderNodeTexImage")
        tm.image = img_metallic
        tm.extension = "EXTEND"
        nt.links.new(vec_out, tm.inputs["Vector"])
        nt.links.new(tm.outputs["Color"], bsdf.inputs["Metallic"])
    else:
        bsdf.inputs["Metallic"].default_value = float(metallic)

    bsdf.inputs["Roughness"].default_value = float(roughness)

    if img_bump is not None:
        tb = nt.nodes.new("ShaderNodeTexImage")
        tb.image = img_bump
        tb.extension = "REPEAT" if uv_mode == "OBJ_CYL" else "EXTEND"
        nt.links.new(vec_out, tb.inputs["Vector"])
        bump = nt.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = float(bump_strength)
        bump.inputs["Distance"].default_value = 0.004
        nt.links.new(tb.outputs["Color"], bump.inputs["Height"])
        nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def _make_glass_gradient_mat(name, col_bot_srgb, col_mid_srgb, col_top_srgb, z0, z1, roughness=0.14, metallic=0.10):
    """Opaque stylized PBR glass/liquid gradient (zero URP transparency sort glitches!)."""
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])

    mr = nt.nodes.new("ShaderNodeMapRange")
    mr.inputs["From Min"].default_value = z0
    mr.inputs["From Max"].default_value = z1
    nt.links.new(sep.outputs["Z"], mr.inputs["Value"])

    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 34.0
    noise.inputs["Detail"].default_value = 3.0
    nt.links.new(tc.outputs["Object"], noise.inputs["Vector"])

    math_add = nt.nodes.new("ShaderNodeMath")
    math_add.operation = "ADD"
    nt.links.new(mr.outputs["Result"], math_add.inputs[0])
    math_mul = nt.nodes.new("ShaderNodeMath")
    math_mul.operation = "MULTIPLY"
    math_mul.inputs[1].default_value = 0.06
    nt.links.new(noise.outputs["Fac"], math_mul.inputs[0])
    nt.links.new(math_mul.outputs["Value"], math_add.inputs[1])

    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.05
    ramp.color_ramp.elements[0].color = _srgb_tuple(*col_bot_srgb)
    e_mid = ramp.color_ramp.elements.new(0.55)
    e_mid.color = _srgb_tuple(*col_mid_srgb)
    ramp.color_ramp.elements[2].position = 0.92
    ramp.color_ramp.elements[2].color = _srgb_tuple(*col_top_srgb)
    nt.links.new(math_add.outputs["Value"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])

    bsdf.inputs["Metallic"].default_value = float(metallic)
    bsdf.inputs["Roughness"].default_value = float(roughness)
    return mat


def _set_author_uv_cyl(obj, z0, z1, ang_offset_rad=0.0):
    uv_layer = obj.data.uv_layers.get("AuthorUV") or obj.data.uv_layers.new(name="AuthorUV")
    span_z = max(1e-5, z1 - z0)
    for poly in obj.data.polygons:
        us = []
        vs = []
        for li in poly.loop_indices:
            co = obj.data.vertices[obj.data.loops[li].vertex_index].co
            ang = math.atan2(co.x, co.y) + math.pi + ang_offset_rad
            u = (ang / (2.0 * math.pi)) % 1.0
            v = max(0.0, min(1.0, (co.z - z0) / span_z))
            us.append(u)
            vs.append(v)
        # Fix seam wrap across u=0/1 inside one quad
        if max(us) - min(us) > 0.5:
            us = [u + 1.0 if u < 0.5 else u for u in us]
        for li, u, v in zip(poly.loop_indices, us, vs):
            uv_layer.data[li].uv = (u, v)


def _set_author_uv_planar_xy(obj, x0, x1, y0, y1):
    uv_layer = obj.data.uv_layers.get("AuthorUV") or obj.data.uv_layers.new(name="AuthorUV")
    sx = max(1e-5, x1 - x0)
    sy = max(1e-5, y1 - y0)
    for poly in obj.data.polygons:
        for li in poly.loop_indices:
            co = obj.data.vertices[obj.data.loops[li].vertex_index].co
            uv_layer.data[li].uv = ((co.x - x0) / sx, (co.y - y0) / sy)


def _set_author_uv_box_wrap(obj, sx, sy, sz):
    """Wraps box perimeter smoothly (front -> right side -> back -> left) so stripes connect cleanly."""
    uv_layer = obj.data.uv_layers.get("AuthorUV") or obj.data.uv_layers.new(name="AuthorUV")
    hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5
    for poly in obj.data.polygons:
        n = poly.normal
        for li in poly.loop_indices:
            co = obj.data.vertices[obj.data.loops[li].vertex_index].co
            if n.y < -0.5:
                u = (co.x + hx) / max(1e-5, sx) * 0.62
                v = (co.z + hz) / max(1e-5, sz)
            elif n.x > 0.5:
                u = 0.62 + (co.y + hy) / max(1e-5, sy) * 0.38
                v = (co.z + hz) / max(1e-5, sz)
            elif n.y > 0.5:
                u = (hx - co.x) / max(1e-5, sx) * 0.62
                v = (co.z + hz) / max(1e-5, sz)
            elif n.x < -0.5:
                u = 0.62 + (hy - co.y) / max(1e-5, sy) * 0.38
                v = (co.z + hz) / max(1e-5, sz)
            else:
                u = 0.12 + (co.x + hx) / max(1e-5, sx) * 0.50
                v = 0.18 + (co.y + hy) / max(1e-5, sy) * 0.25
            uv_layer.data[li].uv = (max(0.0, min(1.0, u)), max(0.0, min(1.0, v)))


def _make_gauze_mat(name):
    """Woven off-white linen/gauze fabric shader with cross-hatch weave bump."""
    w, h = 256, 256
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    rng = np.random.default_rng(1042)
    warp = 0.5 + 0.5 * np.sin(x * (2.0 * math.pi / 6.0))
    weft = 0.5 + 0.5 * np.sin(y * (2.0 * math.pi / 6.0))
    checker = (((x // 3).astype(np.int32) + (y // 3).astype(np.int32)) % 2).astype(np.float32)
    weave = warp * checker + weft * (1.0 - checker)
    grain = _box_blur_2d(rng.normal(0.0, 0.035, (h, w)).astype(np.float32), 1)
    # Warm off-white gauze with subtle fiber crevice darkening
    base_r = np.clip(0.84 - (1.0 - weave) * 0.14 + grain, 0.0, 1.0)
    base_g = np.clip(0.80 - (1.0 - weave) * 0.15 + grain, 0.0, 1.0)
    base_b = np.clip(0.71 - (1.0 - weave) * 0.16 + grain, 0.0, 1.0)
    alb = np.stack([base_r, base_g, base_b, np.ones_like(base_r)], axis=-1)
    bump = np.stack([weave, weave, weave, np.ones_like(weave)], axis=-1)
    img_a = _make_packed_numpy_image(f"_{name}_Alb", alb, "sRGB")
    img_b = _make_packed_numpy_image(f"_{name}_Bmp", bump, "Non-Color")
    return _make_image_mat(name, img_a, metallic=0.0, roughness=0.91, img_bump=img_b, bump_strength=0.18, uv_mode="AUTHOR_UV")


# ---------------------------------------------------------------------------
# Graphic Texture Generators (Pure NumPy -> Crisp Reference-Matched Labels!)
# ---------------------------------------------------------------------------

def _gen_antidote_band_img():
    w, h = 512, 256
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    u = x / w
    v = y / h
    rng = np.random.default_rng(101)
    scuff = _box_blur_2d(rng.normal(0.0, 0.03, (h, w)).astype(np.float32), 2)

    # Light blue medical label base
    r = np.full((h, w), 0.42, np.float32)
    g = np.full((h, w), 0.67, np.float32)
    b = np.full((h, w), 0.81, np.float32)

    # White thin border lines top/bottom
    edge = (v < 0.10) | (v > 0.90)
    r[edge], g[edge], b[edge] = 0.88, 0.89, 0.90

    # Crimson red horizontal medical stripe
    red = (v >= 0.30) & (v <= 0.70)
    r[red], g[red], b[red] = 0.68, 0.19, 0.19

    # White cross centered at u = 0.5 (front window facing -Y!)
    du = np.abs(u - 0.5)
    dv = np.abs(v - 0.5)
    bg_sq = (du < 0.075) & (dv < 0.25)
    # Subtle red border/gap inside front label matches reference
    r[bg_sq], g[bg_sq], b[bg_sq] = 0.42, 0.67, 0.81
    cross = ((du < 0.052) & (dv < 0.072)) | ((du < 0.020) & (dv < 0.175))
    r[cross], g[cross], b[cross] = 0.93, 0.93, 0.92

    arr = np.stack([
        np.clip(r + scuff, 0.0, 1.0),
        np.clip(g + scuff, 0.0, 1.0),
        np.clip(b + scuff, 0.0, 1.0),
        np.ones((h, w), np.float32),
    ], axis=-1)
    return _make_packed_numpy_image("_AntidoteBand", arr, "sRGB")


def _gen_canned_food_label_img():
    w, h = 512, 256
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    u = x / w
    v = y / h
    rng = np.random.default_rng(202)
    noise1 = _box_blur_2d(rng.normal(0.0, 0.06, (h, w)).astype(np.float32), 3)
    noise2 = _box_blur_2d(rng.normal(0.0, 0.08, (h, w)).astype(np.float32), 6)

    # Warm ochre-yellow aged paper base
    r = np.full((h, w), 0.78, np.float32)
    g = np.full((h, w), 0.64, np.float32)
    b = np.full((h, w), 0.36, np.float32)

    # Subtle cream/pale border stripe at top and bottom
    rim = (v < 0.06) | (v > 0.94)
    r[rim], g[rim], b[rim] = 0.82, 0.77, 0.65

    # Two bold muted burgundy horizontal stripes (interrupted by front cream patch)
    front_gap = (np.abs(u - 0.50) < 0.06) | (np.abs(u - 0.0) < 0.04) | (np.abs(u - 1.0) < 0.04)
    band = (((v >= 0.22) & (v <= 0.40)) | ((v >= 0.60) & (v <= 0.78))) & (~front_gap)
    r[band], g[band], b[band] = 0.48, 0.16, 0.17

    # Subtle edge grime + organic paper wrinkles (no harsh ruler-straight diagonal line!)
    wrinkle = 0.5 * np.sin(v * 44.0 + u * 8.0) * np.exp(-((v - 0.5) / 0.35) ** 2)
    edge_grime = np.clip((0.12 - np.minimum(v, 1.0 - v)) / 0.12, 0.0, 1.0) * 0.18
    scratch = (noise2 > 0.048) & ((v < 0.18) | (v > 0.84))
    r = r - edge_grime + noise1 + wrinkle * 0.015
    g = g - edge_grime + noise1 * 0.9 + wrinkle * 0.012
    b = b - edge_grime * 0.8 + noise1 * 0.7 + wrinkle * 0.010
    r[scratch], g[scratch], b[scratch] = 0.66, 0.65, 0.62

    bump = np.clip(0.5 + noise1 * 2.0 + wrinkle * 0.08, 0.0, 1.0)
    arr = np.stack([np.clip(r, 0, 1), np.clip(g, 0, 1), np.clip(b, 0, 1), np.ones((h, w), np.float32)], axis=-1)
    bmp = np.stack([bump, bump, bump, np.ones((h, w), np.float32)], axis=-1)
    return _make_packed_numpy_image("_CannedLabel", arr, "sRGB"), _make_packed_numpy_image("_CannedLabelBmp", bmp, "Non-Color")


def _gen_water_label_img():
    w, h = 512, 192
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    v = y / h
    rng = np.random.default_rng(303)
    scuff = _box_blur_2d(rng.normal(0.0, 0.025, (h, w)).astype(np.float32), 2)

    # Crisp clean off-white paper band with slate-blue top and bottom stripes
    r = np.full((h, w), 0.89, np.float32)
    g = np.full((h, w), 0.91, np.float32)
    b = np.full((h, w), 0.94, np.float32)

    blue_band = (v < 0.19) | (v > 0.81)
    r[blue_band], g[blue_band], b[blue_band] = 0.24, 0.42, 0.62
    thin_hi = ((v >= 0.19) & (v < 0.23)) | ((v > 0.77) & (v <= 0.81))
    r[thin_hi], g[thin_hi], b[thin_hi] = 0.50, 0.68, 0.84

    arr = np.stack([np.clip(r + scuff, 0, 1), np.clip(g + scuff, 0, 1), np.clip(b + scuff, 0, 1), np.ones((h, w), np.float32)], axis=-1)
    return _make_packed_numpy_image("_WaterLabel", arr, "sRGB")


def _gen_pcb_textures():
    """Synthesizes crisp 512x512 PCB solder-mask BaseMap, copper Metallic map, and trace Bump map."""
    size = 512
    y, x = np.mgrid[0:size, 0:size].astype(np.float32)
    u = x / size
    v = y / size
    rng = np.random.default_rng(707)

    # Base rich forest-green fiberglass PCB
    fib = _box_blur_2d(rng.normal(0.0, 0.02, (size, size)).astype(np.float32), 2)
    r = np.full((size, size), 0.14, np.float32) + fib
    g = np.full((size, size), 0.30, np.float32) + fib * 1.2
    b = np.full((size, size), 0.19, np.float32) + fib

    trace_mask = np.zeros((size, size), np.float32)
    pad_mask = np.zeros((size, size), np.float32)
    silk_mask = np.zeros((size, size), np.float32)

    # Clean outer silkscreen frame
    border = ((u > 0.03) & (u < 0.97) & ((np.abs(v - 0.03) < 0.005) | (np.abs(v - 0.97) < 0.005))) | (
        (v > 0.03) & (v < 0.97) & ((np.abs(u - 0.03) < 0.005) | (np.abs(u - 0.97) < 0.005))
    )
    silk_mask[border] = 1.0

    # Parallel copper bus trace bundles
    for k in range(18):
        yk = 0.16 + k * 0.032
        x_end = 0.42 + (k % 5) * 0.08
        m = (np.abs(v - yk) < 0.004) & (u > 0.08) & (u < x_end)
        trace_mask[m] = 1.0
    for k in range(14):
        xk = 0.18 + k * 0.048
        y0 = 0.10 + (k % 4) * 0.05
        y1 = 0.88 - (k % 3) * 0.07
        m = (np.abs(u - xk) < 0.004) & (v > y0) & (v < y1)
        trace_mask[m] = 1.0
    # Diagonal fanned traces from central QFP MCU (0.47, 0.52)
    for k in range(28):
        ang = k * (2.0 * math.pi / 28.0)
        dx = math.cos(ang)
        dy = math.sin(ang)
        t = (u - 0.47) * dx + (v - 0.52) * dy
        perp = np.abs((u - 0.47) * (-dy) + (v - 0.52) * dx)
        m = (t > 0.06) & (t < 0.24) & (perp < 0.0035)
        trace_mask[m] = 1.0

    # Bright gold/copper solder pads and vias
    for _ in range(95):
        px = rng.uniform(0.08, 0.92)
        py = rng.uniform(0.08, 0.92)
        d = np.sqrt((u - px) ** 2 + (v - py) ** 2)
        pad_mask[d < 0.0095] = 1.0
        if rng.random() > 0.45:
            trace_mask[d < 0.015] = 0.0
            pad_mask[d < 0.004] = 0.0
    # Corner mounting hole rings
    for cx, cy in ((0.065, 0.065), (0.935, 0.065), (0.065, 0.935), (0.935, 0.935)):
        d = np.sqrt((u - cx) ** 2 + (v - cy) ** 2)
        pad_mask[(d >= 0.016) & (d <= 0.032)] = 1.0
        r[d < 0.016], g[d < 0.016], b[d < 0.016] = 0.05, 0.05, 0.05

    # Subtle lighter green under solder-masked copper traces
    tm = trace_mask > 0.5
    r[tm], g[tm], b[tm] = 0.24, 0.46, 0.26

    # White silkscreen lines & IC box labels
    sm = silk_mask > 0.5
    r[sm], g[sm], b[sm] = 0.78, 0.80, 0.76

    # Gleaming gold/copper pads
    pm = pad_mask > 0.5
    r[pm], g[pm], b[pm] = 0.79, 0.65, 0.34

    alb = np.stack([np.clip(r, 0, 1), np.clip(g, 0, 1), np.clip(b, 0, 1), np.ones((size, size), np.float32)], axis=-1)
    met = np.clip(pad_mask * 0.90 + trace_mask * 0.15, 0.0, 1.0)
    met_img = np.stack([met, met, met, np.ones_like(met)], axis=-1)
    bmp_h = np.clip(0.35 + trace_mask * 0.35 + pad_mask * 0.55, 0.0, 1.0)
    bmp_img = np.stack([bmp_h, bmp_h, bmp_h, np.ones_like(bmp_h)], axis=-1)
    return (
        _make_packed_numpy_image("_PcbAlb", alb, "sRGB"),
        _make_packed_numpy_image("_PcbMet", met_img, "Non-Color"),
        _make_packed_numpy_image("_PcbBmp", bmp_img, "Non-Color"),
    )


def _gen_ammo12g_box_shader(name):
    """Crisp burgundy cardboard box with diagonal dark-charcoal & cream stripes matching reference."""
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    # Compute crisp box diagonal pattern in pure NumPy image mapped via box-UV or smart object coords
    w, h = 512, 256
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    u = x / w
    v = y / h
    rng = np.random.default_rng(1201)
    grain = _box_blur_2d(rng.normal(0.0, 0.035, (h, w)).astype(np.float32), 2)

    # Muted burgundy-red base
    r = np.full((h, w), 0.50, np.float32)
    g = np.full((h, w), 0.21, np.float32)
    b = np.full((h, w), 0.22, np.float32)

    # Smooth anti-aliased diagonal tactical band wrapping continuously across front & side
    t_step = np.clip((u - 0.34) * 3.2, 0.0, 1.0)
    smooth_step = t_step * t_step * (3.0 - 2.0 * t_step)
    yc = 0.23 + smooth_step * 0.28
    dist = np.abs(v - yc)
    dark_a = np.clip((0.056 - dist) / 0.008, 0.0, 1.0)
    cream_a = np.clip((0.017 - np.abs(dist - 0.072)) / 0.006, 0.0, 1.0)
    r = r * (1.0 - dark_a) + 0.15 * dark_a
    g = g * (1.0 - dark_a) + 0.14 * dark_a
    b = b * (1.0 - dark_a) + 0.14 * dark_a
    r = r * (1.0 - cream_a) + 0.83 * cream_a
    g = g * (1.0 - cream_a) + 0.77 * cream_a
    b = b * (1.0 - cream_a) + 0.65 * cream_a

    # Slight cardboard edge wear
    edge = np.clip((0.045 - np.minimum(np.minimum(v, 1.0 - v), np.minimum(u, 1.0 - u))) / 0.045, 0.0, 1.0)
    r = np.clip(r + grain + edge * 0.16, 0.0, 1.0)
    g = np.clip(g + grain + edge * 0.14, 0.0, 1.0)
    b = np.clip(b + grain + edge * 0.10, 0.0, 1.0)

    alb = np.stack([r, g, b, np.ones((h, w), np.float32)], axis=-1)
    img_a = _make_packed_numpy_image(f"_{name}_Alb", alb, "sRGB")

    uvm = nt.nodes.new("ShaderNodeUVMap")
    uvm.uv_map = "AuthorUV"

    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img_a
    tex.extension = "EXTEND"
    nt.links.new(uvm.outputs["UV"], tex.inputs["Vector"])
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.0
    bsdf.inputs["Roughness"].default_value = 0.84

    tc = nt.nodes.new("ShaderNodeTexCoord")
    bnoise = nt.nodes.new("ShaderNodeTexNoise")
    bnoise.inputs["Scale"].default_value = 80.0
    nt.links.new(tc.outputs["Object"], bnoise.inputs["Vector"])
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.05
    bump.inputs["Distance"].default_value = 0.002
    nt.links.new(bnoise.outputs["Fac"], bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


# ---------------------------------------------------------------------------
# BMesh Geometry Primitives (ALWAYS profile=0.5 on every bevel!)
# ---------------------------------------------------------------------------

def _new_obj(name, bm, mat, loc=(0, 0, 0), rot=(0, 0, 0), smooth_mode="AUTO", smooth_angle_deg=42.0):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    if smooth_mode == "SMOOTH":
        for p in mesh.polygons:
            p.use_smooth = True
    elif smooth_mode == "FLAT":
        for p in mesh.polygons:
            p.use_smooth = False
    else:
        # Smooth only faces whose dihedral angle with neighbors is gentle
        for p in mesh.polygons:
            p.use_smooth = False
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    obj.data.materials.append(mat)
    return obj


def _bm_bevel_box(name, size, mat, loc=(0, 0, 0), rot=(0, 0, 0), bevel=0.004, segs=2, smooth_mode="FLAT"):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=bevel,
            segments=segs,
            profile=0.5,
            affect="EDGES",
            clamp_overlap=True,
        )
    return _new_obj(name, bm, mat, loc, rot, smooth_mode=smooth_mode)


def _bm_cyl(name, r1, r2, depth, segs, mat, loc=(0, 0, 0), rot=(0, 0, 0), cap_ends=True, smooth_mode="SMOOTH", bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=cap_ends,
        cap_tris=False,
        segments=segs,
        radius1=r1,
        radius2=r2,
        depth=depth,
    )
    if bevel > 0.0:
        rim_edges = [e for e in bm.edges if abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-4]
        if rim_edges:
            bmesh.ops.bevel(
                bm,
                geom=rim_edges,
                offset=bevel,
                segments=1,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
    return _new_obj(name, bm, mat, loc, rot, smooth_mode=smooth_mode)


def _bm_lathe(name, profile_rz, segs, mat, loc=(0, 0, 0), rot=(0, 0, 0), cap_bottom=True, cap_top=True, angle_span=2.0 * math.pi, angle_start=0.0):
    """Spins a list of (radius, z) points around local Z axis."""
    bm = bmesh.new()
    closed = angle_span >= (2.0 * math.pi - 1e-4)
    n_steps = segs if closed else segs + 1
    rings = []
    for r, z in profile_rz:
        ring = []
        for i in range(n_steps):
            t = i / float(segs)
            ang = angle_start + t * angle_span
            ring.append(bm.verts.new((r * math.cos(ang), r * math.sin(ang), z)))
        rings.append(ring)

    n_rings = len(rings)
    for k in range(n_rings - 1):
        r0 = rings[k]
        r1 = rings[k + 1]
        max_i = segs if closed else segs
        for i in range(max_i):
            ni = (i + 1) % segs if closed else (i + 1)
            v0, v1, v2, v3 = r0[i], r0[ni], r1[ni], r1[i]
            try:
                bm.faces.new((v0, v1, v2, v3))
            except ValueError:
                pass

    if closed and cap_bottom and profile_rz[0][0] > 1e-4:
        bm.faces.new(list(reversed(rings[0])))
    if closed and cap_top and profile_rz[-1][0] > 1e-4:
        bm.faces.new(rings[-1])

    obj = _new_obj(name, bm, mat, loc, rot, smooth_mode="SMOOTH")
    # Flat-shade horizontal cap polygons to avoid dark shading gradients
    for p in obj.data.polygons:
        if abs(p.normal.z) > 0.94:
            p.use_smooth = False
    return obj


def _bm_tube_along_points(name, points, radius, ring_segs, mat, closed=False):
    bm = bmesh.new()
    rings = []
    n = len(points)
    for i, p in enumerate(points):
        p = Vector(p)
        if closed:
            tangent = (Vector(points[(i + 1) % n]) - Vector(points[(i - 1) % n])).normalized()
        elif i == 0:
            tangent = (Vector(points[1]) - p).normalized()
        elif i == n - 1:
            tangent = (p - Vector(points[-2])).normalized()
        else:
            tangent = (Vector(points[i + 1]) - Vector(points[i - 1])).normalized()
        up = Vector((0, 0, 1)) if abs(tangent.z) < 0.9 else Vector((1, 0, 0))
        binorm = tangent.cross(up).normalized()
        norm = binorm.cross(tangent).normalized()
        ring = []
        for s in range(ring_segs):
            a = s * 2.0 * math.pi / ring_segs
            pos = p + (math.cos(a) * norm + math.sin(a) * binorm) * radius
            ring.append(bm.verts.new(pos))
        rings.append(ring)

    count = n if closed else n - 1
    for i in range(count):
        r0 = rings[i]
        r1 = rings[(i + 1) % n]
        for s in range(ring_segs):
            sn = (s + 1) % ring_segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    if not closed:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    return _new_obj(name, bm, mat, smooth_mode="SMOOTH")


def _bm_arc_shell(name, r_in, r_out, z0, z1, ang_start, ang_end, segs, mat):
    """Solid thick cylindrical arc shell (e.g. U-cut protective sleeve wall)."""
    bm = bmesh.new()
    vi_b, vi_t, vo_b, vo_t = [], [], [], []
    for i in range(segs + 1):
        a = ang_start + (ang_end - ang_start) * (i / float(segs))
        ca, sa = math.cos(a), math.sin(a)
        vi_b.append(bm.verts.new((r_in * ca, r_in * sa, z0)))
        vi_t.append(bm.verts.new((r_in * ca, r_in * sa, z1)))
        vo_b.append(bm.verts.new((r_out * ca, r_out * sa, z0)))
        vo_t.append(bm.verts.new((r_out * ca, r_out * sa, z1)))

    for i in range(segs):
        bm.faces.new((vo_b[i], vo_b[i + 1], vo_t[i + 1], vo_t[i]))  # outer
        bm.faces.new((vi_b[i + 1], vi_b[i], vi_t[i], vi_t[i + 1]))  # inner
        bm.faces.new((vi_t[i], vo_t[i], vo_t[i + 1], vi_t[i + 1]))  # top
        bm.faces.new((vo_b[i], vi_b[i], vi_b[i + 1], vo_b[i + 1]))  # bottom
    # End caps
    bm.faces.new((vi_b[0], vo_b[0], vo_t[0], vi_t[0]))
    bm.faces.new((vo_b[-1], vi_b[-1], vi_t[-1], vo_t[-1]))
    obj = _new_obj(name, bm, mat, smooth_mode="SMOOTH")
    for p in obj.data.polygons:
        if abs(p.normal.z) > 0.9:
            p.use_smooth = False
    return obj


def _bm_hollow_tray(name, w, d, h, wall, floor_h, mat, loc=(0, 0, 0), rot=(0, 0, 0), bevel=0.002):
    """Builds a clean open-top rectangular box/tray from 5 beveled slabs."""
    objs = []
    # Floor
    objs.append(_bm_bevel_box(f"{name}_F", (w, d, floor_h), mat, (loc[0], loc[1], loc[2] + floor_h * 0.5), rot, bevel=bevel))
    wh = h - floor_h
    wz = loc[2] + floor_h + wh * 0.5
    objs.append(_bm_bevel_box(f"{name}_B", (w, wall, wh), mat, (loc[0], loc[1] + d * 0.5 - wall * 0.5, wz), rot, bevel=bevel))
    objs.append(_bm_bevel_box(f"{name}_Fr", (w, wall, wh), mat, (loc[0], loc[1] - d * 0.5 + wall * 0.5, wz), rot, bevel=bevel))
    objs.append(_bm_bevel_box(f"{name}_L", (wall, d - 2 * wall, wh), mat, (loc[0] - w * 0.5 + wall * 0.5, loc[1], wz), rot, bevel=bevel))
    objs.append(_bm_bevel_box(f"{name}_R", (wall, d - 2 * wall, wh), mat, (loc[0] + w * 0.5 - wall * 0.5, loc[1], wz), rot, bevel=bevel))
    return objs


def _bm_washer(name, r_in, r_out, thick, segs, mat, loc=(0, 0, 0), rot=(0, 0, 0)):
    bm = bmesh.new()
    v_ib, v_it, v_ob, v_ot = [], [], [], []
    hz = thick * 0.5
    for i in range(segs):
        a = i * 2.0 * math.pi / segs
        ca, sa = math.cos(a), math.sin(a)
        v_ib.append(bm.verts.new((r_in * ca, r_in * sa, -hz)))
        v_it.append(bm.verts.new((r_in * ca, r_in * sa, hz)))
        v_ob.append(bm.verts.new((r_out * ca, r_out * sa, -hz)))
        v_ot.append(bm.verts.new((r_out * ca, r_out * sa, hz)))
    for i in range(segs):
        ni = (i + 1) % segs
        bm.faces.new((v_ob[i], v_ob[ni], v_ot[ni], v_ot[i]))
        bm.faces.new((v_ib[ni], v_ib[i], v_it[i], v_it[ni]))
        bm.faces.new((v_it[i], v_ot[i], v_ot[ni], v_it[ni]))
        bm.faces.new((v_ob[i], v_ib[i], v_ib[ni], v_ob[ni]))
    obj = _new_obj(name, bm, mat, loc, rot, smooth_mode="SMOOTH")
    for p in obj.data.polygons:
        if abs(p.normal.z) > 0.9:
            p.use_smooth = False
    return obj


def _bm_polygon_extrude(name, pts_xy, thick, mat, loc=(0, 0, 0), rot=(0, 0, 0), bevel=0.0):
    bm = bmesh.new()
    bot = [bm.verts.new((x, y, -thick * 0.5)) for x, y in pts_xy]
    top = [bm.verts.new((x, y, thick * 0.5)) for x, y in pts_xy]
    n = len(pts_xy)
    bm.faces.new(list(reversed(bot)))
    bm.faces.new(top)
    for i in range(n):
        ni = (i + 1) % n
        bm.faces.new((bot[i], bot[ni], top[ni], top[i]))
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, profile=0.5, affect="EDGES", clamp_overlap=True)
    return _new_obj(name, bm, mat, loc, rot, smooth_mode="FLAT")


# ---------------------------------------------------------------------------
# 12 Bespoke World Item Builders
# ---------------------------------------------------------------------------

def build_med_antidote():
    objs = []
    mat_amber = _make_glass_gradient_mat("A_Amber", (0.24, 0.08, 0.01), (0.62, 0.25, 0.03), (0.38, 0.14, 0.02), 0.012, 0.165, roughness=0.14, metallic=0.10)
    mat_white = _make_pbr_mat("A_WhitePoly", (0.86, 0.85, 0.82), (0.76, 0.75, 0.72), metallic=0.0, roughness=0.40, noise_scale=35.0, bump_strength=0.03)
    mat_alu = _make_pbr_mat("A_Alu", (0.78, 0.80, 0.82), (0.60, 0.62, 0.65), metallic=0.92, roughness=0.25, noise_scale=60.0, bump_strength=0.03)
    mat_septum = _make_pbr_mat("A_Septum", (0.48, 0.50, 0.52), metallic=0.2, roughness=0.65)
    img_band = _gen_antidote_band_img()
    mat_band = _make_image_mat("A_MedBand", img_band, metallic=0.0, roughness=0.58, uv_mode="AUTHOR_UV")

    # Amber glass vial inside U-sleeve
    vial_prof = [
        (0.028, 0.012), (0.036, 0.020), (0.037, 0.036), (0.037, 0.124),
        (0.035, 0.138), (0.024, 0.153), (0.019, 0.158), (0.019, 0.172), (0.022, 0.174),
    ]
    objs.append(_bm_lathe("Vial", vial_prof, 20, mat_amber))

    # Medical blue/red/cross wrap band hugging vial middle (cross facing -Y open U-slot!)
    band_obj = _bm_lathe("Band", [(0.0382, 0.044), (0.0382, 0.126)], 20, mat_band, cap_bottom=False, cap_top=False)
    _set_author_uv_cyl(band_obj, 0.044, 0.126, ang_offset_rad=math.pi)
    objs.append(band_obj)

    # Aluminum crimp cap + top rubber septum indent
    cap_prof = [
        (0.020, 0.168), (0.026, 0.171), (0.027, 0.194), (0.024, 0.199), (0.013, 0.199), (0.012, 0.195),
    ]
    objs.append(_bm_lathe("Cap", cap_prof, 20, mat_alu, cap_bottom=True, cap_top=False))
    objs.append(_bm_cyl("Septum", 0.0125, 0.0125, 0.002, 14, mat_septum, (0, 0, 0.1955), smooth_mode="FLAT"))

    # White polymer U-cut protective sleeve (closed rounded base + open front slot facing -Y)
    base_prof = [(0.034, 0.0), (0.044, 0.006), (0.047, 0.018), (0.047, 0.034), (0.039, 0.034)]
    objs.append(_bm_lathe("SleeveBase", base_prof, 20, mat_white, cap_bottom=True, cap_top=True))
    # Rear/side C-arc shell leaving front U-window open (-Y is angle -pi/2)
    objs.append(_bm_arc_shell("SleeveWall", 0.0395, 0.047, 0.034, 0.132, math.radians(-38.0), math.radians(218.0), 18, mat_white))
    return objs


def build_med_bandage():
    objs = []
    mat_gauze = _make_gauze_mat("B_Gauze")
    mat_blue = _make_pbr_mat("B_Blue", (0.42, 0.62, 0.78), (0.34, 0.52, 0.68), metallic=0.0, roughness=0.78, noise_scale=60.0, bump_strength=0.05)
    mat_red = _make_pbr_mat("B_Red", (0.68, 0.24, 0.24), (0.58, 0.18, 0.19), metallic=0.0, roughness=0.78, noise_scale=60.0, bump_strength=0.05)
    mat_core = _make_pbr_mat("B_Core", (0.58, 0.53, 0.44), metallic=0.0, roughness=0.92, noise_scale=70.0)

    rot_roll = (0.0, math.pi * 0.5, math.radians(16.0))
    # Hollow gauze roll cylinder with subtle organic end bevel
    r_out, r_in, length = 0.052, 0.015, 0.132
    bm = bmesh.new()
    segs = 22
    rings_x = [-0.066, -0.058, -0.025, 0.025, 0.058, 0.066]
    rings_r = [0.048, 0.052, 0.0535, 0.053, 0.0515, 0.048]
    outer_rings = []
    for xi, ri in zip(rings_x, rings_r):
        ring = []
        for s in range(segs):
            a = s * 2.0 * math.pi / segs
            wob = 1.0 + 0.025 * math.sin(a * 5.0 + xi * 20.0)
            ring.append(bm.verts.new((ri * wob * math.cos(a), ri * wob * math.sin(a), xi)))
        outer_rings.append(ring)
    for k in range(len(outer_rings) - 1):
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((outer_rings[k][s], outer_rings[k][sn], outer_rings[k + 1][sn], outer_rings[k + 1][s]))
    # Inner hollow rings for end spiral thickness
    in_b = [bm.verts.new((r_in * math.cos(s * 2 * math.pi / segs), r_in * math.sin(s * 2 * math.pi / segs), -0.064)) for s in range(segs)]
    in_t = [bm.verts.new((r_in * math.cos(s * 2 * math.pi / segs), r_in * math.sin(s * 2 * math.pi / segs), 0.064)) for s in range(segs)]
    for s in range(segs):
        sn = (s + 1) % segs
        bm.faces.new((outer_rings[0][sn], outer_rings[0][s], in_b[s], in_b[sn]))
        bm.faces.new((outer_rings[-1][s], outer_rings[-1][sn], in_t[sn], in_t[s]))
        bm.faces.new((in_b[s], in_b[sn], in_t[sn], in_t[s]))
    # Add concentric ring creases via subtle vertex ring UV unwrap before join
    roll_obj = _new_obj("Roll", bm, mat_gauze, loc=(0.0, 0.008, 0.052), rot=rot_roll, smooth_mode="SMOOTH")
    objs.append(roll_obj)

    # Dark inner spiral shadow core cylinder
    objs.append(_bm_cyl("Core", 0.0145, 0.0145, 0.122, 12, mat_core, loc=(0.0, 0.008, 0.052), rot=rot_roll))

    # Pharmacy wrap band around center of roll (blue outer, crimson middle strip)
    objs.append(_bm_cyl("BandL", 0.0552, 0.0552, 0.014, 22, mat_blue, loc=(-0.022, 0.001, 0.052), rot=rot_roll))
    objs.append(_bm_cyl("BandR", 0.0552, 0.0552, 0.014, 22, mat_blue, loc=(0.022, 0.014, 0.052), rot=rot_roll))
    objs.append(_bm_cyl("BandC", 0.0558, 0.0558, 0.032, 22, mat_red, loc=(0.0, 0.008, 0.052), rot=rot_roll))

    # Loose trailing cloth flap curving flat onto ground (clean closed slab with guaranteed outward normals!)
    bm_f = bmesh.new()
    segs_u = 7
    segs_v = 5
    thick = 0.006
    top_grid = []
    bot_grid = []
    for iu in range(segs_u):
        t = iu / float(segs_u - 1)
        y = 0.004 - t * 0.100
        z_top = 0.008 + 0.020 * ((1.0 - t) ** 2.6) + 0.002 * math.sin(t * math.pi * 2.0)
        tr, br = [], []
        for iv in range(segs_v):
            s = (iv / float(segs_v - 1)) - 0.5
            x = s * 0.114 + t * 0.012
            zt = z_top + 0.002 * math.cos(s * math.pi)
            zb = max(0.001, zt - thick)
            tr.append(bm_f.verts.new((x, y, zt)))
            br.append(bm_f.verts.new((x, y, zb)))
        top_grid.append(tr)
        bot_grid.append(br)
    for iu in range(segs_u - 1):
        for iv in range(segs_v - 1):
            bm_f.faces.new((top_grid[iu][iv], top_grid[iu + 1][iv], top_grid[iu + 1][iv + 1], top_grid[iu][iv + 1]))
            bm_f.faces.new((bot_grid[iu][iv + 1], bot_grid[iu + 1][iv + 1], bot_grid[iu + 1][iv], bot_grid[iu][iv]))
    for iv in range(segs_v - 1):
        bm_f.faces.new((top_grid[0][iv + 1], bot_grid[0][iv + 1], bot_grid[0][iv], top_grid[0][iv]))
        bm_f.faces.new((top_grid[-1][iv], bot_grid[-1][iv], bot_grid[-1][iv + 1], top_grid[-1][iv + 1]))
    for iu in range(segs_u - 1):
        bm_f.faces.new((top_grid[iu][0], bot_grid[iu][0], bot_grid[iu + 1][0], top_grid[iu + 1][0]))
        bm_f.faces.new((top_grid[iu + 1][-1], bot_grid[iu + 1][-1], bot_grid[iu][-1], top_grid[iu][-1]))
    flap = _new_obj("Flap", bm_f, mat_gauze, loc=(0.0, 0.0, 0.0), rot=(0.0, 0.0, math.radians(16.0)), smooth_mode="SMOOTH")
    objs.append(flap)
    # Assign AuthorUV to gauze parts so woven linen maps evenly before final bake
    for o in (roll_obj, flap):
        uv_layer = o.data.uv_layers.new(name="AuthorUV")
        for poly in o.data.polygons:
            for li in poly.loop_indices:
                v = o.data.vertices[o.data.loops[li].vertex_index].co
                uv_layer.data[li].uv = (v.x * 4.5 + v.y * 4.5, v.z * 4.5)
    # Concentric spiral rings on both ends of the bandage roll for crisp authentic readability
    for sgn, xoff, yoff in ((-1.0, -0.063, -0.018), (1.0, 0.063, 0.018)):
        for rr in (0.024, 0.034, 0.043):
            objs.append(_bm_washer(f"Spiral_{sgn}_{rr}", rr - 0.0018, rr + 0.0018, 0.003, 18, mat_core, loc=(xoff, 0.008 + yoff, 0.052), rot=rot_roll))
    return objs


def build_medkit():
    objs = []
    mat_white = _make_pbr_mat("MK_White", (0.87, 0.87, 0.85), (0.74, 0.73, 0.71), metallic=0.0, roughness=0.42, noise_scale=22.0, bump_strength=0.04)
    mat_red = _make_pbr_mat("MK_Red", (0.68, 0.21, 0.21), (0.54, 0.16, 0.16), metallic=0.0, roughness=0.46, noise_scale=30.0, bump_strength=0.04)
    mat_dark = _make_pbr_mat("MK_DarkLatch", (0.18, 0.19, 0.20), (0.11, 0.12, 0.13), metallic=0.15, roughness=0.58, noise_scale=45.0, bump_strength=0.04)

    # Lying flat so the top embossed red cross reads crisply from First-Person!
    w, d, h = 0.32, 0.23, 0.118
    # Lower white shell
    objs.append(_bm_bevel_box("Lower", (w, d, h * 0.44), mat_white, (0, 0, h * 0.22), bevel=0.012, segs=2))
    # Middle crimson perimeter rim/gasket seam
    objs.append(_bm_bevel_box("Rim", (w + 0.006, d + 0.006, 0.018), mat_red, (0, 0, h * 0.48), bevel=0.004, segs=1))
    # Upper white lid shell
    objs.append(_bm_bevel_box("Upper", (w, d, h * 0.46), mat_white, (0, 0, h * 0.75), bevel=0.012, segs=2))

    # 4 Crimson corner guards (hugging all 4 vertical corners top to bottom)
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            objs.append(
                _bm_bevel_box(
                    f"Corner_{int(sx)}_{int(sy)}",
                    (0.048, 0.048, h + 0.006),
                    mat_red,
                    (sx * (w * 0.5 - 0.018), sy * (d * 0.5 - 0.018), h * 0.5),
                    bevel=0.010,
                    segs=2,
                )
            )

    # Raised embossed red cross on TOP lid built as ONE clean non-overlapping 12-vertex polygon (ZERO z-fighting!)
    def make_cross_pts(arm_half, half_w):
        return [
            (-half_w, -arm_half), (half_w, -arm_half), (half_w, -half_w),
            (arm_half, -half_w), (arm_half, half_w), (half_w, half_w),
            (half_w, arm_half), (-half_w, arm_half), (-half_w, half_w),
            (-arm_half, half_w), (-arm_half, -half_w), (-half_w, -half_w),
        ]
    objs.append(_bm_polygon_extrude("CrossTop", make_cross_pts(0.056, 0.018), 0.007, mat_red, loc=(0, 0, h + 0.002), bevel=0.0015))
    # Smaller embossed red cross on rear (+Y) side
    objs.append(_bm_polygon_extrude("CrossSide", make_cross_pts(0.026, 0.0085), 0.005, mat_red, loc=(0, d * 0.5 + 0.0015, h * 0.72), rot=(math.pi * 0.5, 0.0, 0.0), bevel=0.0008))

    # Front carry handle protruding from -Y face
    objs.append(_bm_bevel_box("HandleLugL", (0.024, 0.030, 0.028), mat_red, (-0.055, -d * 0.5 - 0.012, h * 0.48), bevel=0.004, segs=1))
    objs.append(_bm_bevel_box("HandleLugR", (0.024, 0.030, 0.028), mat_red, (0.055, -d * 0.5 - 0.012, h * 0.48), bevel=0.004, segs=1))
    objs.append(_bm_bevel_box("HandleBar", (0.132, 0.020, 0.022), mat_red, (0.0, -d * 0.5 - 0.030, h * 0.48), bevel=0.005, segs=2))

    # Twin dark rubber clasp latches flanking handle on -Y face
    for sx in (-0.098, 0.098):
        objs.append(_bm_bevel_box(f"Latch_{sx}", (0.034, 0.018, 0.046), mat_dark, (sx, -d * 0.5 - 0.005, h * 0.50), bevel=0.003, segs=1))
    return objs


def build_canned_food():
    objs = []
    mat_tin = _make_pbr_mat("CF_Tin", (0.72, 0.73, 0.71), (0.50, 0.49, 0.45), metallic=0.88, roughness=0.31, noise_scale=38.0, bump_strength=0.04, stretch=(1.0, 1.0, 3.0))
    img_lbl, img_bmp = _gen_canned_food_label_img()
    mat_lbl = _make_image_mat("CF_Label", img_lbl, metallic=0.0, roughness=0.79, img_bump=img_bmp, bump_strength=0.06, uv_mode="AUTHOR_UV")

    # Ribbed tin can body lathe profile
    prof = [
        (0.068, 0.0), (0.075, 0.003), (0.075, 0.010), (0.0715, 0.013),
        (0.0715, 0.020), (0.0738, 0.024), (0.0715, 0.028),
        (0.0715, 0.034), (0.0738, 0.038), (0.0715, 0.042),
        (0.0715, 0.160), (0.0738, 0.164), (0.0715, 0.168),
        (0.0715, 0.174), (0.0738, 0.178), (0.0715, 0.182),
        (0.0715, 0.192), (0.0755, 0.196), (0.0755, 0.204), (0.071, 0.206), (0.069, 0.198),
    ]
    objs.append(_bm_lathe("CanBody", prof, 24, mat_tin, cap_bottom=True, cap_top=True))
    # Concentric stamped lid ribs
    objs.append(_bm_washer("LidRib1", 0.048, 0.056, 0.003, 20, mat_tin, (0, 0, 0.199)))
    objs.append(_bm_washer("LidRib2", 0.028, 0.034, 0.0025, 16, mat_tin, (0, 0, 0.199)))

    # Stamped pull-tab ring + rivet on top lid
    objs.append(_bm_cyl("Rivet", 0.0055, 0.0055, 0.004, 10, mat_tin, (0.0, -0.014, 0.201), smooth_mode="FLAT"))
    objs.append(_bm_bevel_box("TabPlate", (0.024, 0.032, 0.0035), mat_tin, (0.0, -0.022, 0.2035), rot=(math.radians(8.0), 0.0, 0.0), bevel=0.001, segs=1))
    objs.append(_bm_washer("PullRing", 0.011, 0.018, 0.0038, 16, mat_tin, (0.0, -0.040, 0.206), rot=(math.radians(11.0), 0.0, 0.0)))

    # Scuffed ochre/burgundy paper wrap label band
    lbl_obj = _bm_lathe("Label", [(0.0736, 0.044), (0.0736, 0.158)], 24, mat_lbl, cap_bottom=False, cap_top=False)
    _set_author_uv_cyl(lbl_obj, 0.044, 0.158, ang_offset_rad=math.pi)
    objs.append(lbl_obj)
    return objs


def build_water_bottle():
    objs = []
    # Opaque stylized pale-blue PET + water gradient (crisp glossy reflections, zero URP sort glitches!)
    mat_pet = _make_glass_gradient_mat("WB_Pet", (0.28, 0.50, 0.74), (0.58, 0.78, 0.92), (0.76, 0.88, 0.96), 0.0, 0.328, roughness=0.12, metallic=0.08)
    mat_cap = _make_pbr_mat("WB_Cap", (0.14, 0.31, 0.58), (0.10, 0.24, 0.46), metallic=0.0, roughness=0.40, noise_scale=50.0, bump_strength=0.03)
    img_lbl = _gen_water_label_img()
    mat_lbl = _make_image_mat("WB_Label", img_lbl, metallic=0.0, roughness=0.62, uv_mode="AUTHOR_UV")

    prof = [
        (0.044, 0.000), (0.058, 0.010), (0.063, 0.026),
        (0.0555, 0.036), (0.0635, 0.046), (0.0555, 0.056), (0.0635, 0.066),
        (0.0555, 0.076), (0.0635, 0.086), (0.0555, 0.096), (0.0635, 0.106),
        (0.0555, 0.116), (0.0635, 0.128), (0.060, 0.142),
        (0.0585, 0.148), (0.0585, 0.220), (0.0625, 0.232),
        (0.060, 0.252), (0.052, 0.274), (0.038, 0.296), (0.024, 0.312),
        (0.0265, 0.316), (0.0215, 0.320), (0.0215, 0.330),
    ]
    objs.append(_bm_lathe("Bottle", prof, 24, mat_pet, cap_bottom=True, cap_top=True))
    wb_lbl = _bm_lathe("Label", [(0.0598, 0.146), (0.0598, 0.222)], 24, mat_lbl, cap_bottom=False, cap_top=False)
    _set_author_uv_cyl(wb_lbl, 0.146, 0.222, ang_offset_rad=math.pi)
    objs.append(wb_lbl)

    # Knurled dark-blue screw cap + tamper ring
    bm_c = bmesh.new()
    segs = 28
    bot, top = [], []
    for i in range(segs):
        a = i * 2.0 * math.pi / segs
        r = 0.0242 if (i % 2 == 0) else 0.0226
        bot.append(bm_c.verts.new((r * math.cos(a), r * math.sin(a), 0.326)))
        top.append(bm_c.verts.new((r * 0.96 * math.cos(a), r * 0.96 * math.sin(a), 0.356)))
    bm_c.faces.new(list(reversed(bot)))
    bm_c.faces.new(top)
    for i in range(segs):
        ni = (i + 1) % segs
        bm_c.faces.new((bot[i], bot[ni], top[ni], top[i]))
    objs.append(_new_obj("Cap", bm_c, mat_cap, smooth_mode="FLAT"))
    objs.append(_bm_cyl("TamperRing", 0.0252, 0.0252, 0.006, 18, mat_cap, (0, 0, 0.321), smooth_mode="SMOOTH"))
    return objs


def build_med_supplies():
    objs = []
    mat_kraft = _make_pbr_mat("MS_Kraft", (0.64, 0.52, 0.38), (0.52, 0.41, 0.29), metallic=0.0, roughness=0.90, noise_scale=48.0, bump_strength=0.06)
    mat_amber = _make_glass_gradient_mat("MS_Amber", (0.20, 0.07, 0.01), (0.54, 0.22, 0.025), (0.34, 0.13, 0.02), 0.008, 0.19, roughness=0.14, metallic=0.10)
    mat_clear = _make_glass_gradient_mat("MS_ClearVial", (0.72, 0.80, 0.86), (0.87, 0.91, 0.95), (0.80, 0.86, 0.92), 0.008, 0.122, roughness=0.09, metallic=0.14)
    mat_cap = _make_pbr_mat("MS_BlackCap", (0.14, 0.14, 0.15), (0.09, 0.09, 0.10), metallic=0.05, roughness=0.48, noise_scale=60.0, bump_strength=0.04)

    # Low kraft cardboard tray
    objs.extend(_bm_hollow_tray("Tray", 0.255, 0.175, 0.046, 0.007, 0.008, mat_kraft, bevel=0.002))

    # 2 Amber apothecary reagent bottles with ribbed black screw caps
    def add_reagent(tag, x, y, scale_h):
        prof = [
            (0.036, 0.008), (0.042, 0.016), (0.042, 0.108 * scale_h),
            (0.039, 0.128 * scale_h), (0.024, 0.148 * scale_h), (0.020, 0.158 * scale_h),
            (0.020, 0.174 * scale_h),
        ]
        objs.append(_bm_lathe(f"Bottle_{tag}", prof, 18, mat_amber, loc=(x, y, 0.0)))
        cap_z0 = 0.168 * scale_h
        cap_z1 = cap_z0 + 0.030
        bm_c = bmesh.new()
        segs = 20
        bot, top = [], []
        for i in range(segs):
            a = i * 2 * math.pi / segs
            r = 0.024 if (i % 2 == 0) else 0.0225
            bot.append(bm_c.verts.new((r * math.cos(a), r * math.sin(a), cap_z0)))
            top.append(bm_c.verts.new((r * math.cos(a), r * math.sin(a), cap_z1)))
        bm_c.faces.new(list(reversed(bot)))
        bm_c.faces.new(top)
        for i in range(segs):
            ni = (i + 1) % segs
            bm_c.faces.new((bot[i], bot[ni], top[ni], top[i]))
        objs.append(_new_obj(f"Cap_{tag}", bm_c, mat_cap, loc=(x, y, 0.0), smooth_mode="FLAT"))

    add_reagent("L", -0.068, 0.012, 0.96)
    add_reagent("C", 0.012, 0.026, 1.06)

    # 1 smaller clear glass vial front-right
    v_prof = [
        (0.020, 0.008), (0.025, 0.014), (0.025, 0.088),
        (0.022, 0.100), (0.015, 0.108), (0.015, 0.118), (0.019, 0.122),
    ]
    objs.append(_bm_lathe("ClearVial", v_prof, 18, mat_clear, loc=(0.078, -0.022, 0.0)))
    return objs


def build_ammo_9mm():
    objs = []
    mat_kraft = _make_pbr_mat("A9_Kraft", (0.58, 0.48, 0.35), (0.48, 0.39, 0.28), metallic=0.0, roughness=0.90, noise_scale=50.0, bump_strength=0.05)
    mat_olive = _make_pbr_mat("A9_Olive", (0.41, 0.45, 0.31), (0.33, 0.36, 0.24), metallic=0.0, roughness=0.84, noise_scale=42.0, bump_strength=0.04)
    mat_stripe = _make_pbr_mat("A9_Stripe", (0.17, 0.19, 0.15), (0.12, 0.13, 0.11), metallic=0.0, roughness=0.78, noise_scale=50.0)
    mat_brass = _make_pbr_mat("A9_Brass", (0.86, 0.72, 0.36), (0.68, 0.54, 0.24), metallic=0.94, roughness=0.22, noise_scale=70.0, bump_strength=0.02)
    mat_primer = _make_pbr_mat("A9_Primer", (0.28, 0.24, 0.18), metallic=0.7, roughness=0.38)

    w, d, h = 0.215, 0.122, 0.062
    # Lower box kraft interior + olive outer panels
    objs.extend(_bm_hollow_tray("Tray", w, d, h, 0.005, 0.006, mat_kraft, bevel=0.0015))
    objs.append(_bm_bevel_box("WrapFr", (w + 0.002, 0.002, h - 0.002), mat_olive, (0, -d * 0.5 - 0.0005, h * 0.5), bevel=0.0005, segs=1))
    objs.append(_bm_bevel_box("WrapBk", (w + 0.002, 0.002, h - 0.002), mat_olive, (0, d * 0.5 + 0.0005, h * 0.5), bevel=0.0005, segs=1))
    objs.append(_bm_bevel_box("WrapL", (0.002, d + 0.002, h - 0.002), mat_olive, (-w * 0.5 - 0.0005, 0, h * 0.5), bevel=0.0005, segs=1))
    # Tactical dark stripe band across front box right-of-center
    objs.append(_bm_bevel_box("StripeFr", (0.036, 0.003, h), mat_stripe, (0.028, -d * 0.5 - 0.001, h * 0.5), bevel=0.0005, segs=1))

    # Cardboard internal grid divider slats
    for ix in range(1, 6):
        gx = -w * 0.5 + 0.006 + ix * ((w - 0.012) / 6.0)
        objs.append(_bm_bevel_box(f"DivX_{ix}", (0.0025, d - 0.012, 0.036), mat_kraft, (gx, 0, 0.026), bevel=0.0))
    for iy in range(1, 3):
        gy = -d * 0.5 + 0.006 + iy * ((d - 0.012) / 3.0)
        objs.append(_bm_bevel_box(f"DivY_{iy}", (w - 0.012, 0.0025, 0.036), mat_kraft, (0, gy, 0.026), bevel=0.0))

    # 18 Brass 9mm cartridge rims (6x3 neat grid)
    dx = (w - 0.016) / 6.0
    dy = (d - 0.016) / 3.0
    for ix in range(6):
        for iy in range(3):
            cx = -w * 0.5 + 0.008 + (ix + 0.5) * dx
            cy = -d * 0.5 + 0.008 + (iy + 0.5) * dy
            objs.append(_bm_cyl(f"Shell_{ix}_{iy}", 0.0112, 0.0112, 0.044, 8, mat_brass, (cx, cy, 0.030), smooth_mode="SMOOTH", bevel=0.0012))
            objs.append(_bm_cyl(f"Prim_{ix}_{iy}", 0.0038, 0.0038, 0.002, 6, mat_primer, (cx, cy, 0.0522), smooth_mode="FLAT"))

    # Hinged lid pivoted open ~32 deg along rear top edge (+Y = d/2, z = h)
    hinge = Vector((0.0, d * 0.5, h))
    ang = math.radians(-32.0)
    lid_parts = [
        _bm_bevel_box("LidTop", (w + 0.006, d + 0.004, 0.006), mat_olive, (0, -d * 0.5, 0.003), bevel=0.001, segs=1),
        _bm_bevel_box("LidIn", (w, d - 0.004, 0.002), mat_kraft, (0, -d * 0.5, -0.0005), bevel=0.0),
        _bm_bevel_box("LidFlapFr", (w + 0.006, 0.005, 0.024), mat_olive, (0, -d - 0.001, -0.009), bevel=0.001, segs=1),
        _bm_bevel_box("LidStripe", (0.036, d + 0.008, 0.008), mat_stripe, (0.028, -d * 0.5, 0.0035), bevel=0.0005, segs=1),
    ]
    bpy.context.view_layer.update()
    mat_rot = Matrix.Translation(hinge) @ Euler((ang, 0.0, 0.0), "XYZ").to_matrix().to_4x4()
    for p in lid_parts:
        p.matrix_world = mat_rot @ p.matrix_world
    objs.extend(lid_parts)
    return objs


def build_ammo_12g():
    objs = []
    mat_box = _gen_ammo12g_box_shader("A12_Box")
    mat_hull = _make_pbr_mat("A12_RedHull", (0.58, 0.16, 0.16), (0.44, 0.12, 0.12), metallic=0.0, roughness=0.52, noise_scale=55.0, bump_strength=0.04)
    mat_brass = _make_pbr_mat("A12_Brass", (0.86, 0.72, 0.34), (0.68, 0.54, 0.22), metallic=0.94, roughness=0.22, noise_scale=70.0, bump_strength=0.02)
    mat_primer = _make_pbr_mat("A12_Primer", (0.72, 0.72, 0.70), metallic=0.88, roughness=0.26)
    mat_dark = _make_pbr_mat("A12_Crimp", (0.28, 0.07, 0.07), metallic=0.0, roughness=0.68)

    # Closed burgundy box positioned slightly back-left
    box12 = _bm_bevel_box("Box", (0.175, 0.105, 0.126), mat_box, (-0.032, 0.026, 0.063), rot=(0, 0, math.radians(-8.0)), bevel=0.003, segs=2)
    _set_author_uv_box_wrap(box12, 0.175, 0.105, 0.126)
    objs.append(box12)

    # 2 loose red-and-brass 12-gauge shotgun shells snugly in front-right
    def add_shell(tag, loc, yaw_deg):
        r = 0.0175
        rot = (math.pi * 0.5, 0.0, math.radians(yaw_deg))
        # Align brass head toward -Y
        prof_brass = [(r * 1.07, -0.048), (r * 1.07, -0.043), (r * 1.01, -0.041), (r * 1.01, -0.016)]
        prof_hull = [(r * 0.99, -0.016), (r * 0.99, 0.042), (r * 0.94, 0.048)]
        objs.append(_bm_lathe(f"ShBrass_{tag}", prof_brass, 16, mat_brass, loc=(loc[0], loc[1], r * 1.05), rot=rot))
        objs.append(_bm_lathe(f"ShHull_{tag}", prof_hull, 16, mat_hull, loc=(loc[0], loc[1], r * 1.05), rot=rot))
        # Recessed silver primer on brass head
        p_vec = Euler(rot, "XYZ").to_matrix() @ Vector((0.0, 0.0, -0.0485))
        objs.append(_bm_cyl(f"ShPrim_{tag}", 0.0055, 0.0055, 0.002, 8, mat_primer, (loc[0] + p_vec.x, loc[1] + p_vec.y, r * 1.05), rot=rot, smooth_mode="FLAT"))
        # Dark recessed crimp inside nose end
        c_vec = Euler(rot, "XYZ").to_matrix() @ Vector((0.0, 0.0, 0.0465))
        objs.append(_bm_cyl(f"ShCrimp_{tag}", 0.0125, 0.0125, 0.003, 10, mat_dark, (loc[0] + c_vec.x, loc[1] + c_vec.y, r * 1.05), rot=rot, smooth_mode="FLAT"))

    add_shell("1", (0.042, -0.050), -150.0)
    add_shell("2", (0.088, -0.030), -16.0)
    return objs


def build_ammo_556():
    objs = []
    mat_od = _make_pbr_mat("A556_Olive", (0.36, 0.41, 0.29), (0.26, 0.30, 0.21), metallic=0.45, roughness=0.50, noise_scale=28.0, bump_strength=0.05)
    mat_od_dark = _make_pbr_mat("A556_Steel", (0.27, 0.30, 0.22), (0.19, 0.21, 0.16), metallic=0.72, roughness=0.40, noise_scale=42.0, bump_strength=0.04)
    mat_yellow = _make_pbr_mat("A556_Yellow", (0.80, 0.69, 0.27), (0.64, 0.54, 0.20), metallic=0.14, roughness=0.58, noise_scale=36.0, bump_strength=0.04)

    w, d, h = 0.278, 0.132, 0.172
    # Main stamped steel body
    objs.append(_bm_bevel_box("Body", (w, d, h * 0.85), mat_od, (0, 0, h * 0.425), bevel=0.004, segs=2))
    # Horizontal weathered yellow quarantine stripe band
    objs.append(_bm_bevel_box("YellowBand", (w + 0.003, d + 0.003, 0.030), mat_yellow, (0, 0, h * 0.42), bevel=0.001, segs=1))

    # Overhanging beveled hinged lid
    objs.append(_bm_bevel_box("Lid", (w + 0.014, d + 0.014, 0.032), mat_od, (0, 0, h * 0.90), bevel=0.005, segs=2))
    objs.append(_bm_bevel_box("LidRidge", (w - 0.035, d - 0.025, 0.006), mat_od_dark, (0, 0, h * 0.995), bevel=0.002, segs=1))

    # Front (-X end, matching iconic ammo-can orientation!) stamped steel latch lever & bail
    objs.append(_bm_bevel_box("LatchPlate", (0.012, 0.072, 0.095), mat_od_dark, (-w * 0.5 - 0.004, 0, h * 0.56), bevel=0.002, segs=1))
    objs.append(_bm_bevel_box("LatchLever", (0.010, 0.056, 0.052), mat_od, (-w * 0.5 - 0.010, 0, h * 0.64), rot=(0, math.radians(-6.0), 0), bevel=0.002, segs=1))
    objs.append(_bm_cyl("LatchRivet", 0.008, 0.008, 0.006, 10, mat_od_dark, (-w * 0.5 - 0.015, 0, h * 0.63), rot=(0, math.pi * 0.5, 0), smooth_mode="FLAT"))
    # Rear (+X) hinge bar
    objs.append(_bm_cyl("Hinge", 0.009, 0.009, 0.078, 10, mat_od_dark, (w * 0.5 + 0.005, 0, h * 0.84), rot=(math.pi * 0.5, 0, 0)))

    # Folding steel top carry handle & brackets
    for sx in (-0.068, 0.068):
        objs.append(_bm_bevel_box(f"Brk_{sx}", (0.018, 0.030, 0.022), mat_od_dark, (sx, 0, h + 0.008), bevel=0.002, segs=1))
    objs.append(_bm_bevel_box("HandleBar", (0.148, 0.016, 0.008), mat_od_dark, (0, 0.008, h + 0.028), rot=(math.radians(14.0), 0, 0), bevel=0.002, segs=1))
    objs.append(_bm_bevel_box("HandleLegL", (0.008, 0.010, 0.024), mat_od_dark, (-0.066, 0.004, h + 0.017), bevel=0.001, segs=1))
    objs.append(_bm_bevel_box("HandleLegR", (0.008, 0.010, 0.024), mat_od_dark, (0.066, 0.004, h + 0.017), bevel=0.001, segs=1))
    return objs


def build_electronics():
    objs = []
    img_pcb_a, img_pcb_m, img_pcb_b = _gen_pcb_textures()
    mat_pcb = _make_image_mat("EL_PCB", img_pcb_a, img_metallic=img_pcb_m, img_bump=img_pcb_b, roughness=0.42, bump_strength=0.14, uv_mode="AUTHOR_UV")
    mat_ic = _make_pbr_mat("EL_IC", (0.12, 0.13, 0.14), (0.08, 0.08, 0.09), metallic=0.05, roughness=0.50, noise_scale=70.0)
    mat_silver = _make_pbr_mat("EL_Silver", (0.80, 0.82, 0.84), (0.64, 0.66, 0.68), metallic=0.95, roughness=0.22)
    mat_cap_blue = _make_pbr_mat("EL_CapBlue", (0.16, 0.28, 0.56), (0.12, 0.20, 0.44), metallic=0.1, roughness=0.35)
    mat_cap_blk = _make_pbr_mat("EL_CapBlk", (0.15, 0.16, 0.18), metallic=0.08, roughness=0.38)
    mat_wire = _make_pbr_mat("EL_Wire", (0.10, 0.11, 0.12), (0.07, 0.07, 0.08), metallic=0.04, roughness=0.46)

    # Dark green PCB board shifted left-back so coiled wire sits nicely front-right
    board = _bm_bevel_box("Board", (0.230, 0.180, 0.008), mat_pcb, (-0.020, 0.002, 0.004), bevel=0.002, segs=1)
    _set_author_uv_planar_xy(board, -0.115, 0.115, -0.090, 0.090)
    objs.append(board)

    # Central QFP microcontroller + silver lead fringe
    objs.append(_bm_bevel_box("QfpPins", (0.049, 0.049, 0.0025), mat_silver, (-0.020, 0.006, 0.009), bevel=0.0))
    objs.append(_bm_bevel_box("QfpBody", (0.041, 0.041, 0.008), mat_ic, (-0.020, 0.006, 0.012), bevel=0.001, segs=1))

    # 2 DIP IC chips + silver pins
    objs.append(_bm_bevel_box("Dip1P", (0.056, 0.025, 0.003), mat_silver, (-0.082, -0.028, 0.0095), bevel=0.0))
    objs.append(_bm_bevel_box("Dip1", (0.050, 0.018, 0.009), mat_ic, (-0.082, -0.028, 0.0125), bevel=0.001, segs=1))
    objs.append(_bm_bevel_box("Dip2P", (0.032, 0.018, 0.003), mat_silver, (-0.080, 0.048, 0.0095), bevel=0.0))
    objs.append(_bm_bevel_box("Dip2", (0.026, 0.013, 0.008), mat_ic, (-0.080, 0.048, 0.012), bevel=0.001, segs=1))

    # Tall black relay cube
    objs.append(_bm_bevel_box("Relay", (0.040, 0.034, 0.042), mat_ic, (0.022, 0.056, 0.029), bevel=0.002, segs=1))

    # 4 electrolytic capacitors with silver aluminum tops
    caps = [
        ("C1", -0.018, 0.062, 0.0085, 0.028, mat_cap_blue),
        ("C2", 0.048, 0.018, 0.0085, 0.028, mat_cap_blue),
        ("C3", 0.068, 0.046, 0.0115, 0.038, mat_cap_blk),
        ("C4", 0.014, -0.032, 0.0075, 0.022, mat_cap_blk),
    ]
    for tag, cx, cy, cr, ch, cm in caps:
        objs.append(_bm_cyl(tag, cr, cr, ch, 12, cm, (cx, cy, 0.008 + ch * 0.5)))
        objs.append(_bm_cyl(f"{tag}Top", cr * 0.88, cr * 0.88, 0.002, 10, mat_silver, (cx, cy, 0.0085 + ch), smooth_mode="FLAT"))

    # Silver crystal oscillator
    objs.append(_bm_bevel_box("Crystal", (0.022, 0.010, 0.010), mat_silver, (-0.095, -0.062, 0.013), bevel=0.003, segs=1))

    # 2 black screw terminal blocks along right/front edge
    objs.append(_bm_bevel_box("Term1", (0.022, 0.052, 0.020), mat_ic, (0.072, -0.020, 0.018), bevel=0.001, segs=1))
    objs.append(_bm_bevel_box("Term2", (0.046, 0.022, 0.020), mat_ic, (-0.008, -0.068, 0.018), bevel=0.001, segs=1))
    for sy in (-0.035, -0.020, -0.005):
        objs.append(_bm_cyl(f"Sc1_{sy}", 0.0045, 0.0045, 0.002, 8, mat_silver, (0.072, sy, 0.029), smooth_mode="FLAT"))
    for sx in (-0.022, -0.008, 0.006):
        objs.append(_bm_cyl(f"Sc2_{sx}", 0.0045, 0.0045, 0.002, 8, mat_silver, (sx, -0.068, 0.029), smooth_mode="FLAT"))

    # Coiled black insulated wire resting flush beside front-right edge with 2 leads to terminal
    pts = []
    n_coil = 44
    cx, cy = 0.076, -0.078
    for i in range(n_coil):
        t = i / float(n_coil - 1)
        ang = t * 3.1 * 2.0 * math.pi
        rr = 0.038 + 0.006 * math.sin(t * math.pi * 4.0)
        z = 0.0055 + 0.0048 * (t * 2.2)
        pts.append((cx + rr * math.cos(ang), cy + rr * math.sin(ang), min(0.019, z)))
    objs.append(_bm_tube_along_points("WireCoil", pts, 0.0048, 8, mat_wire, closed=False))
    # Lead connecting coil into Term1
    objs.append(_bm_tube_along_points("WireLead", [(0.074, -0.024, 0.016), (0.106, -0.044, 0.014), pts[-1]], 0.0045, 7, mat_wire, closed=False))
    return objs


def build_scrap_metal():
    objs = []
    mat_galv = _make_pbr_mat("SM_Galv", (0.64, 0.66, 0.67), (0.45, 0.46, 0.47), metallic=0.86, roughness=0.38, noise_scale=30.0, bump_strength=0.05)
    mat_rust = _make_pbr_mat("SM_Rust", (0.39, 0.22, 0.14), (0.24, 0.14, 0.09), metallic=0.25, roughness=0.84, noise_scale=55.0, bump_strength=0.14)
    mat_wire = _make_pbr_mat("SM_Wire", (0.20, 0.22, 0.23), (0.12, 0.13, 0.14), metallic=0.78, roughness=0.45)
    mat_hole = _make_pbr_mat("SM_Hole", (0.09, 0.09, 0.10), metallic=0.2, roughness=0.85)

    # Bent galvanized steel L-angle bracket along back diagonal
    l_rot = (0.0, 0.0, math.radians(16.0))
    objs.append(_bm_bevel_box("AngleBase", (0.285, 0.068, 0.009), mat_galv, (-0.015, 0.036, 0.0045), rot=l_rot, bevel=0.0015, segs=1))
    objs.append(_bm_bevel_box("AngleVert", (0.285, 0.009, 0.072), mat_galv, (-0.024, 0.065, 0.036), rot=l_rot, bevel=0.0015, segs=1))
    for hx in (-0.095, 0.085):
        objs.append(_bm_cyl(f"LholeB_{hx}", 0.0085, 0.0085, 0.010, 10, mat_hole, (hx - 0.010, 0.032 + hx * 0.28, 0.005), smooth_mode="FLAT"))
        objs.append(_bm_cyl(f"LholeV_{hx}", 0.0085, 0.0085, 0.010, 10, mat_hole, (hx - 0.022, 0.064 + hx * 0.28, 0.042), rot=(math.pi * 0.5, 0.0, math.radians(16.0)), smooth_mode="FLAT"))

    # Rusted ribbed rebar rod tucked diagonally underneath
    rebar_len = 0.295
    rebar_rot = (0.0, math.pi * 0.5, math.radians(24.0))
    objs.append(_bm_cyl("Rebar", 0.0115, 0.0115, rebar_len, 10, mat_rust, (0.010, -0.018, 0.014), rot=rebar_rot))
    for k in range(13):
        t = (k - 6.0) * 0.021
        rx = 0.010 + t * math.cos(math.radians(24.0))
        ry = -0.018 + t * math.sin(math.radians(24.0))
        objs.append(_bm_cyl(f"RebRib_{k}", 0.0138, 0.0138, 0.006, 10, mat_rust, (rx, ry, 0.014), rot=rebar_rot, smooth_mode="FLAT"))

    # Angled punched steel gusset plate resting across rebar + bracket
    g_pts = [(-0.072, -0.058), (0.074, -0.048), (0.058, 0.062), (-0.052, 0.072)]
    objs.append(_bm_polygon_extrude("Gusset", g_pts, 0.010, mat_galv, loc=(0.046, -0.012, 0.036), rot=(math.radians(16.0), math.radians(-12.0), math.radians(-18.0)), bevel=0.0015))
    # Hex nut + rusty bolt protruding through gusset plate
    objs.append(_bm_cyl("BoltNut", 0.015, 0.015, 0.012, 6, mat_rust, (0.068, -0.002, 0.049), rot=(math.radians(16.0), math.radians(-12.0), 0.0), smooth_mode="FLAT"))
    objs.append(_bm_cyl("BoltStud", 0.0085, 0.0085, 0.022, 8, mat_rust, (0.069, -0.002, 0.054), rot=(math.radians(16.0), math.radians(-12.0), 0.0), smooth_mode="FLAT"))
    # Punched holes on gusset
    for hx, hy, hz in ((0.010, -0.042, 0.028), (0.020, 0.030, 0.046)):
        objs.append(_bm_cyl(f"Ghole_{hx}", 0.009, 0.009, 0.004, 10, mat_hole, (hx, hy, hz), rot=(math.radians(16.0), math.radians(-12.0), 0.0), smooth_mode="FLAT"))

    # 2 flat galvanized steel washers on floor
    objs.append(_bm_washer("Washer1", 0.011, 0.025, 0.005, 16, mat_galv, (-0.045, -0.072, 0.0025)))
    objs.append(_bm_washer("Washer2", 0.010, 0.023, 0.005, 16, mat_galv, (-0.056, -0.004, 0.012), rot=(0, 0, 0)))

    # 2 snug dark binding wire loops tying bundle together + pigtail ends
    loop1 = [(-0.004, -0.052, 0.048), (0.024, -0.008, 0.058), (0.018, 0.074, 0.072), (-0.008, 0.076, 0.034), (-0.012, -0.052, 0.008)]
    objs.append(_bm_tube_along_points("Bind1", loop1, 0.0032, 6, mat_wire, closed=True))
    loop2 = [(0.028, -0.056, 0.046), (0.044, -0.004, 0.060), (0.040, 0.072, 0.070), (0.020, 0.070, 0.024), (0.022, -0.058, 0.008)]
    objs.append(_bm_tube_along_points("Bind2", loop2, 0.0030, 6, mat_wire, closed=True))
    objs.append(_bm_tube_along_points("WireTail1", [(0.024, -0.008, 0.058), (0.030, 0.010, 0.088), (0.018, 0.022, 0.106)], 0.0028, 6, mat_wire, closed=False))
    objs.append(_bm_tube_along_points("WireTail2", [(0.024, -0.008, 0.058), (0.046, 0.002, 0.082), (0.058, 0.012, 0.094)], 0.0028, 6, mat_wire, closed=False))
    return objs


def build_vehicle_parts():
    objs = []
    mat_alu = _make_pbr_mat("VP_CastAlu", (0.70, 0.72, 0.73), (0.50, 0.52, 0.53), metallic=0.84, roughness=0.38, noise_scale=42.0, bump_strength=0.07)
    mat_copper = _make_pbr_mat("VP_Copper", (0.78, 0.44, 0.24), (0.52, 0.26, 0.13), metallic=0.90, roughness=0.32, noise_scale=65.0, bump_strength=0.10, stretch=(1.0, 4.0, 1.0))
    mat_pulley = _make_pbr_mat("VP_Pulley", (0.33, 0.34, 0.36), (0.22, 0.23, 0.25), metallic=0.78, roughness=0.34, noise_scale=50.0)
    mat_cap = _make_pbr_mat("VP_PlasticCap", (0.20, 0.21, 0.23), (0.14, 0.15, 0.16), metallic=0.05, roughness=0.58, noise_scale=40.0, bump_strength=0.05)
    mat_belt = _make_pbr_mat("VP_Belt", (0.13, 0.13, 0.15), (0.09, 0.09, 0.10), metallic=0.0, roughness=0.72, noise_scale=75.0, bump_strength=0.06)

    # IMPORTANT: R_x(-90 deg) maps local (0, 0, z) -> world (0, +z, 0), so z < 0 is FRONT (-Y) and z > 0 is REAR (+Y)!
    rot_y = (-math.pi * 0.5, 0.0, 0.0)
    cy = 0.098  # alternator shaft center Z height

    # Recessed copper stator coil ring clearly visible between ribbed cast-aluminum housing halves!
    objs.append(_bm_cyl("Stator", 0.078, 0.078, 0.064, 20, mat_copper, (0, 0, cy), rot=rot_y))

    # Front & rear aluminum housing end-bells (front z=-0.072..-0.022 -> y=-0.072..-0.022)
    objs.append(_bm_lathe("BellFront", [(0.025, -0.074), (0.064, -0.074), (0.086, -0.058), (0.095, -0.036), (0.095, -0.024), (0.078, -0.024)], 20, mat_alu, (0, 0, cy), rot=rot_y))
    objs.append(_bm_lathe("BellRear", [(0.078, 0.024), (0.095, 0.024), (0.095, 0.044), (0.084, 0.068), (0.058, 0.078)], 20, mat_alu, (0, 0, cy), rot=rot_y))

    # 12 crisp PROTRUDING radial cast-aluminum cooling ribs bridging front & rear bells with open copper gaps!
    for i in range(12):
        ang = i * 2.0 * math.pi / 12.0
        rx = 0.094 * math.cos(ang)
        rz = cy + 0.094 * math.sin(ang)
        objs.append(_bm_bevel_box(f"Rib_{i}", (0.017, 0.062, 0.013), mat_alu, (rx, 0.0, rz), rot=(0, -ang, 0), bevel=0.002, segs=1))

    # 3 mounting ears/lugs with bolt bores
    for tag, ex, ez in (("BotL", -0.082, 0.024), ("BotR", 0.084, 0.028), ("Top", -0.068, 0.168)):
        objs.append(_bm_bevel_box(f"Ear_{tag}", (0.046, 0.034, 0.048), mat_alu, (ex, -0.030, ez), bevel=0.006, segs=1))
        objs.append(_bm_cyl(f"EarHole_{tag}", 0.011, 0.011, 0.038, 10, mat_cap, (ex, -0.030, ez), rot=rot_y, smooth_mode="FLAT"))

    # Rear dark charcoal plastic voltage regulator cap (+Y rear!)
    objs.append(_bm_cyl("RearCap", 0.078, 0.064, 0.042, 16, mat_cap, (0, 0.096, cy), rot=rot_y, bevel=0.004))
    objs.append(_bm_bevel_box("RegBox", (0.046, 0.028, 0.032), mat_cap, (0.022, 0.120, cy + 0.022), bevel=0.003, segs=1))

    # Front multi-groove serpentine pulley (-Y front!)
    pul_prof = [
        (0.018, -0.128), (0.045, -0.128), (0.045, -0.121),
        (0.039, -0.117), (0.045, -0.113), (0.039, -0.109),
        (0.045, -0.105), (0.039, -0.101), (0.045, -0.097),
        (0.045, -0.087), (0.024, -0.080),
    ]
    objs.append(_bm_lathe("Pulley", pul_prof, 20, mat_pulley, (0, 0, cy), rot=rot_y))
    objs.append(_bm_cyl("ShaftNut", 0.015, 0.015, 0.016, 6, mat_alu, (0, -0.128, cy), rot=rot_y, smooth_mode="FLAT"))

    # Dark rubber serpentine belt loop wrapping TIGHTLY around the front -Y pulley and sweeping down-left!
    belt_pts = []
    # Right half tightly hugs pulley radius (0.0455 around (0, cy)), left half sweeps out to (-0.118, cy - 0.018)
    n_b = 28
    for i in range(n_b):
        a = i * 2.0 * math.pi / n_b
        ca, sa = math.cos(a), math.sin(a)
        if ca >= 0.0:
            bx = 0.0465 * ca
            bz = cy + 0.0465 * sa
        else:
            t = -ca  # 0..1 going left
            bx = -0.0465 * t - 0.088 * (t ** 1.15)
            bz = cy + (0.0465 * (1.0 - 0.25 * t)) * sa - 0.022 * t
        belt_pts.append((bx, -0.108, max(0.018, bz)))
    bm_b = bmesh.new()
    nb = len(belt_pts)
    hy_b = 0.014
    t_b = 0.007
    rings = []
    for i in range(nb):
        p = Vector(belt_pts[i])
        nxt = Vector(belt_pts[(i + 1) % nb])
        prv = Vector(belt_pts[(i - 1) % nb])
        tang = (nxt - prv).normalized()
        out_n = Vector((-tang.z, 0.0, tang.x)).normalized()
        if out_n.dot(p - Vector((-0.03, -0.108, cy))) < 0.0:
            out_n = -out_n
        rings.append([
            bm_b.verts.new(p + Vector((0, -hy_b, 0))),
            bm_b.verts.new(p + Vector((0, hy_b, 0))),
            bm_b.verts.new(p + Vector((0, hy_b, 0)) + out_n * t_b),
            bm_b.verts.new(p + Vector((0, -hy_b, 0)) + out_n * t_b),
        ])
    for i in range(nb):
        ni = (i + 1) % nb
        for s in range(4):
            sn = (s + 1) % 4
            bm_b.faces.new((rings[i][s], rings[ni][s], rings[ni][sn], rings[i][sn]))
    objs.append(_new_obj("Belt", bm_b, mat_belt, smooth_mode="SMOOTH"))

    # Slight 3/4 yaw so pulley, copper stator, cooling ribs, and belt all read cleanly together
    bpy.context.view_layer.update()
    rot_m = Euler((0, 0, math.radians(-18.0)), "XYZ").to_matrix().to_4x4()
    for o in objs:
        o.matrix_world = rot_m @ o.matrix_world
    return objs


def _make_jerrycan_paint_mat(name):
    """Weathered industrial red painted sheet steel with crevice grime & subtle dark edge wear (zero text/decals)."""
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])

    # Multi-scale paint variation (clean-gritty NATO red enamel)
    n_macro = nt.nodes.new("ShaderNodeTexNoise")
    n_macro.inputs["Scale"].default_value = 9.0
    n_macro.inputs["Detail"].default_value = 5.0
    n_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(tc.outputs["Object"], n_macro.inputs["Vector"])

    n_micro = nt.nodes.new("ShaderNodeTexNoise")
    n_micro.inputs["Scale"].default_value = 46.0
    n_micro.inputs["Detail"].default_value = 6.0
    n_micro.inputs["Roughness"].default_value = 0.68
    nt.links.new(tc.outputs["Object"], n_micro.inputs["Vector"])

    mix_red = nt.nodes.new("ShaderNodeMix")
    mix_red.data_type = "RGBA"
    mix_red.inputs[6].default_value = _srgb_tuple(0.71, 0.155, 0.125)
    mix_red.inputs[7].default_value = _srgb_tuple(0.51, 0.10, 0.08)
    nt.links.new(n_macro.outputs["Fac"], mix_red.inputs[0])

    # Local Cycles AO for subtle oil/dust buildup inside X-grooves, weld seam, and handle corners
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 8
    ao.inputs["Distance"].default_value = 0.042
    ao_mr = nt.nodes.new("ShaderNodeMapRange")
    ao_mr.inputs["From Min"].default_value = 0.42
    ao_mr.inputs["From Max"].default_value = 0.88
    ao_mr.inputs["To Min"].default_value = 0.44
    ao_mr.inputs["To Max"].default_value = 0.0
    nt.links.new(ao.outputs["AO"], ao_mr.inputs["Value"])

    # Lower-body splash grime gradient (z = 0.0..0.11)
    z_mr = nt.nodes.new("ShaderNodeMapRange")
    z_mr.inputs["From Min"].default_value = 0.0
    z_mr.inputs["From Max"].default_value = 0.11
    z_mr.inputs["To Min"].default_value = 0.28
    z_mr.inputs["To Max"].default_value = 0.0
    nt.links.new(sep.outputs["Z"], z_mr.inputs["Value"])

    grime_mul = nt.nodes.new("ShaderNodeMath")
    grime_mul.operation = "MULTIPLY"
    nt.links.new(z_mr.outputs["Result"], grime_mul.inputs[0])
    n_gmap = nt.nodes.new("ShaderNodeMapRange")
    n_gmap.inputs["From Min"].default_value = 0.32
    n_gmap.inputs["From Max"].default_value = 0.72
    n_gmap.inputs["To Min"].default_value = 0.25
    n_gmap.inputs["To Max"].default_value = 1.0
    nt.links.new(n_macro.outputs["Fac"], n_gmap.inputs["Value"])
    nt.links.new(n_gmap.outputs["Result"], grime_mul.inputs[1])

    grime_add = nt.nodes.new("ShaderNodeMath")
    grime_add.operation = "MAXIMUM"
    nt.links.new(ao_mr.outputs["Result"], grime_add.inputs[0])
    nt.links.new(grime_mul.outputs["Value"], grime_add.inputs[1])

    mix_grime = nt.nodes.new("ShaderNodeMix")
    mix_grime.data_type = "RGBA"
    mix_grime.inputs[7].default_value = _srgb_tuple(0.14, 0.10, 0.085)
    nt.links.new(grime_add.outputs["Value"], mix_grime.inputs[0])
    nt.links.new(mix_red.outputs[2], mix_grime.inputs[6])

    # Subtle steel edge wear driven by clamped Pointiness broken up with micro noise
    geom = nt.nodes.new("ShaderNodeNewGeometry")
    pt_mr = nt.nodes.new("ShaderNodeMapRange")
    pt_mr.inputs["From Min"].default_value = 0.518
    pt_mr.inputs["From Max"].default_value = 0.558
    pt_mr.inputs["To Min"].default_value = 0.0
    pt_mr.inputs["To Max"].default_value = 1.0
    nt.links.new(geom.outputs["Pointiness"], pt_mr.inputs["Value"])

    wear_n = nt.nodes.new("ShaderNodeMapRange")
    wear_n.inputs["From Min"].default_value = 0.48
    wear_n.inputs["From Max"].default_value = 0.68
    wear_n.inputs["To Min"].default_value = 0.0
    wear_n.inputs["To Max"].default_value = 0.62
    nt.links.new(n_micro.outputs["Fac"], wear_n.inputs["Value"])

    wear_fac = nt.nodes.new("ShaderNodeMath")
    wear_fac.operation = "MULTIPLY"
    nt.links.new(pt_mr.outputs["Result"], wear_fac.inputs[0])
    nt.links.new(wear_n.outputs["Result"], wear_fac.inputs[1])

    mix_wear = nt.nodes.new("ShaderNodeMix")
    mix_wear.data_type = "RGBA"
    mix_wear.inputs[7].default_value = _srgb_tuple(0.29, 0.30, 0.32)
    nt.links.new(wear_fac.outputs["Value"], mix_wear.inputs[0])
    nt.links.new(mix_grime.outputs[2], mix_wear.inputs[6])
    nt.links.new(mix_wear.outputs[2], bsdf.inputs["Base Color"])

    # Metallic rises subtly on chipped dark-steel ridges
    met_mix = nt.nodes.new("ShaderNodeMapRange")
    met_mix.inputs["From Min"].default_value = 0.0
    met_mix.inputs["From Max"].default_value = 0.62
    met_mix.inputs["To Min"].default_value = 0.18
    met_mix.inputs["To Max"].default_value = 0.86
    nt.links.new(wear_fac.outputs["Value"], met_mix.inputs["Value"])
    nt.links.new(met_mix.outputs["Result"], bsdf.inputs["Metallic"])

    # Semi-satin painted steel roughness rising in oil/grime crevices
    rgh_base = nt.nodes.new("ShaderNodeMapRange")
    rgh_base.inputs["From Min"].default_value = 0.28
    rgh_base.inputs["From Max"].default_value = 0.72
    rgh_base.inputs["To Min"].default_value = 0.34
    rgh_base.inputs["To Max"].default_value = 0.54
    nt.links.new(n_macro.outputs["Fac"], rgh_base.inputs["Value"])

    rgh_grime = nt.nodes.new("ShaderNodeMix")
    rgh_grime.data_type = "FLOAT"
    rgh_grime.inputs[3].default_value = 0.76
    nt.links.new(grime_add.outputs["Value"], rgh_grime.inputs[0])
    nt.links.new(rgh_base.outputs["Result"], rgh_grime.inputs[2])
    nt.links.new(rgh_grime.outputs[0], bsdf.inputs["Roughness"])

    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.028
    bump.inputs["Distance"].default_value = 0.0025
    nt.links.new(n_micro.outputs["Fac"], bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def _bm_extrude_yz(name, pts_yz, x_min, x_max, mat, bevel=0.0, segs=1, smooth_mode="FLAT"):
    bm = bmesh.new()
    v_lo = [bm.verts.new((x_min, y, z)) for y, z in pts_yz]
    v_hi = [bm.verts.new((x_max, y, z)) for y, z in pts_yz]
    n = len(pts_yz)
    bm.faces.new(list(reversed(v_lo)))
    bm.faces.new(v_hi)
    for i in range(n):
        ni = (i + 1) % n
        bm.faces.new((v_lo[i], v_lo[ni], v_hi[ni], v_hi[i]))
    if bevel > 0.0:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=bevel,
            segments=segs,
            profile=0.5,
            affect="EDGES",
            clamp_overlap=True,
        )
    return _new_obj(name, bm, mat, smooth_mode=smooth_mode)


def _bm_side_pad_x(name, pts_yz, x_base, x_top, inset_m, mat):
    """Builds a solid tapered stamped sheet-metal pad protruding along +/-X from flat body wall."""
    cy = sum(p[0] for p in pts_yz) / len(pts_yz)
    cz = sum(p[1] for p in pts_yz) / len(pts_yz)
    top_pts = []
    for y, z in pts_yz:
        dy, dz = y - cy, z - cz
        dist = math.hypot(dy, dz)
        scale = max(0.25, (dist - inset_m) / max(dist, 1e-5))
        top_pts.append((cy + dy * scale, cz + dz * scale))

    bm = bmesh.new()
    v_b = [bm.verts.new((x_base, y, z)) for y, z in pts_yz]
    v_t = [bm.verts.new((x_top, y, z)) for y, z in top_pts]
    n = len(pts_yz)
    bm.faces.new(list(reversed(v_b)))
    bm.faces.new(v_t)
    for i in range(n):
        ni = (i + 1) % n
        bm.faces.new((v_b[i], v_b[ni], v_t[ni], v_t[i]))
    return _new_obj(name, bm, mat, smooth_mode="FLAT")


def build_fuel_canister():
    objs = []
    mat_red = _make_jerrycan_paint_mat("FC_RedPaint")
    mat_steel = _make_pbr_mat(
        "FC_Steel",
        (0.58, 0.60, 0.62),
        (0.34, 0.35, 0.37),
        metallic=0.90,
        roughness=0.31,
        noise_scale=46.0,
        bump_strength=0.05,
    )
    mat_gunmetal = _make_pbr_mat(
        "FC_Gunmetal",
        (0.26, 0.27, 0.29),
        (0.15, 0.16, 0.17),
        metallic=0.82,
        roughness=0.42,
        noise_scale=38.0,
        bump_strength=0.05,
    )
    mat_gasket = _make_pbr_mat(
        "FC_Gasket",
        (0.11, 0.10, 0.10),
        (0.07, 0.06, 0.06),
        metallic=0.04,
        roughness=0.72,
        noise_scale=60.0,
    )
    mat_handle_wear = _make_pbr_mat(
        "FC_HandleWear",
        (0.54, 0.13, 0.11),
        (0.30, 0.26, 0.25),
        metallic=0.52,
        roughness=0.38,
        noise_scale=32.0,
        bump_strength=0.05,
    )

    # Classic 20L NATO/Wehrmacht Jerrycan silhouette (~0.16 x 0.32 x 0.43 m), spout facing -Y front
    body_yz = [
        (-0.142, 0.010),
        (0.142, 0.010),
        (0.158, 0.026),
        (0.158, 0.342),
        (0.140, 0.368),
        (-0.044, 0.368),
        (-0.118, 0.332),
        (-0.158, 0.284),
        (-0.158, 0.026),
    ]
    body = _bm_extrude_yz("Body", body_yz, -0.068, 0.068, mat_red, bevel=0.017, segs=2, smooth_mode="SMOOTH")
    # Flat-shade pure broad side walls so stamped X-panel shading stays crisp & artifact-free
    for p in body.data.polygons:
        if abs(p.normal.x) > 0.92:
            p.use_smooth = False
    objs.append(body)

    # Rolled protective bottom foot skirt seating solidly at Z=0.0 (painted red steel with subtle recessed dark wear edge)
    objs.append(_bm_bevel_box("FootSkirt", (0.146, 0.304, 0.020), mat_red, (0.0, 0.0, 0.010), bevel=0.004, segs=1))
    objs.append(_bm_bevel_box("FootLip", (0.142, 0.300, 0.004), mat_gunmetal, (0.0, 0.0, 0.002), bevel=0.0, segs=1))

    # Central vertical welded press seam joining left & right stamped steel halves (X = 0)
    objs.append(_bm_bevel_box("SeamFront", (0.010, 0.010, 0.268), mat_red, (0.0, -0.156, 0.152), bevel=0.002, segs=1))
    objs.append(_bm_bevel_box("SeamRear", (0.010, 0.010, 0.320), mat_red, (0.0, 0.156, 0.184), bevel=0.002, segs=1))
    objs.append(_bm_bevel_box("SeamTop", (0.010, 0.186, 0.010), mat_red, (0.0, 0.048, 0.367), bevel=0.0, segs=1))
    objs.append(_bm_bevel_box("SeamSlope", (0.010, 0.092, 0.010), mat_red, (0.0, -0.080, 0.349), rot=(math.radians(-26.0), 0.0, 0.0), bevel=0.0, segs=1))

    # Signature deep pressed X-embossment on BOTH broad side faces (+/-X)
    # 4 tapered trapezoidal pillow pads surrounding a crisp recessed X-groove + subtle center boss
    zc = 0.165
    pad_defs = [
        ("Top", [(-0.088, zc + 0.106), (0.088, zc + 0.106), (0.098, zc + 0.090), (0.020, zc + 0.022), (-0.020, zc + 0.022), (-0.098, zc + 0.090)]),
        ("Bot", [(-0.098, zc - 0.090), (-0.020, zc - 0.022), (0.020, zc - 0.022), (0.098, zc - 0.090), (0.088, zc - 0.106), (-0.088, zc - 0.106)]),
        ("Frt", [(-0.118, zc - 0.078), (-0.032, zc - 0.012), (-0.032, zc + 0.012), (-0.118, zc + 0.078), (-0.124, zc + 0.068), (-0.124, zc - 0.068)]),
        ("Rea", [(0.124, zc - 0.068), (0.124, zc + 0.068), (0.118, zc + 0.078), (0.032, zc + 0.012), (0.032, zc - 0.012), (0.118, zc - 0.078)]),
    ]
    for sgn in (-1.0, 1.0):
        side_tag = "L" if sgn < 0 else "R"
        xb = sgn * 0.062
        xt = sgn * 0.078
        for ptag, pts in pad_defs:
            objs.append(_bm_side_pad_x(f"XPad_{side_tag}_{ptag}", pts, xb, xt, 0.010, mat_red))
        # Subtle stamped flat center rectangle inside X intersection
        c_pts = [(-0.020, zc - 0.026), (0.020, zc - 0.026), (0.020, zc + 0.026), (-0.020, zc + 0.026)]
        objs.append(_bm_side_pad_x(f"XCenter_{side_tag}", c_pts, xb, sgn * 0.0725, 0.005, mat_red))

    # Classic 3-bar NATO top carry handle (twin outer protection rails + central steel grip tube)
    for sx in (-0.048, 0.048):
        rail_pts = [
            (sx, -0.046, 0.354),
            (sx, -0.044, 0.398),
            (sx, -0.034, 0.422),
            (sx, -0.016, 0.430),
            (sx, 0.104, 0.430),
            (sx, 0.122, 0.422),
            (sx, 0.130, 0.398),
            (sx, 0.132, 0.354),
        ]
        objs.append(_bm_tube_along_points(f"HandleOuter_{sx:.2f}", rail_pts, 0.0105, 8, mat_red, closed=False))
        # Welded mounting flange ears at top deck
        objs.append(_bm_bevel_box(f"HMountF_{sx:.2f}", (0.026, 0.028, 0.014), mat_red, (sx, -0.046, 0.368), bevel=0.0, segs=1))
        objs.append(_bm_bevel_box(f"HMountR_{sx:.2f}", (0.026, 0.028, 0.014), mat_red, (sx, 0.132, 0.368), bevel=0.0, segs=1))

    # Central grab tube slightly rubbed down to dark steel along palm contact
    objs.append(_bm_cyl("HandleCenter", 0.0112, 0.0112, 0.168, 8, mat_handle_wear, (0.0, 0.044, 0.428), rot=(math.pi * 0.5, 0.0, 0.0)))
    # Front & rear stamped cross-bars joining the 3 rails cleanly
    objs.append(_bm_bevel_box("HandleCrossF", (0.118, 0.022, 0.018), mat_red, (0.0, -0.036, 0.427), bevel=0.003, segs=1))
    objs.append(_bm_bevel_box("HandleCrossR", (0.118, 0.022, 0.018), mat_red, (0.0, 0.124, 0.427), bevel=0.003, segs=1))

    # Angled front-top pour spout (+34 deg around +X tilts +Z toward -Y front!)
    spout_origin = Vector((0.0, -0.100, 0.326))
    spout_rot = (math.radians(34.0), 0.0, 0.0)
    spout_mat = Matrix.Translation(spout_origin) @ Euler(spout_rot, "XYZ").to_matrix().to_4x4()

    def add_spout_part(part):
        bpy.context.view_layer.update()
        part.matrix_world = spout_mat @ part.matrix_world
        objs.append(part)

    # Welded steel collar flange seated into angled shoulder
    add_spout_part(_bm_cyl("SpoutCollar", 0.035, 0.032, 0.022, 12, mat_red, (0.0, 0.0, 0.006), bevel=0.002))
    # Bare steel neck + flared pour lip
    add_spout_part(_bm_cyl("SpoutNeck", 0.0255, 0.0255, 0.050, 12, mat_steel, (0.0, 0.0, 0.036), bevel=0.002))
    add_spout_part(_bm_cyl("SpoutLip", 0.0295, 0.0285, 0.012, 12, mat_steel, (0.0, 0.0, 0.060), bevel=0.002))
    # Dark rubber sealing gasket right beneath flip cap
    add_spout_part(_bm_cyl("SpoutGasket", 0.0285, 0.0285, 0.007, 12, mat_gasket, (0.0, 0.0, 0.067)))
    # Hinged metallic flip-top cap lid
    add_spout_part(_bm_cyl("SpoutCap", 0.031, 0.028, 0.015, 12, mat_steel, (0.0, 0.0, 0.076), bevel=0.002))
    add_spout_part(_bm_bevel_box("CapTopRib", (0.016, 0.050, 0.009), mat_gunmetal, (0.0, 0.0, 0.085), bevel=0.0, segs=1))

    # Rear hinge bracket & horizontal hinge pin (+Y side in spout local space)
    add_spout_part(_bm_bevel_box("HingeMount", (0.032, 0.024, 0.048), mat_gunmetal, (0.0, 0.029, 0.054), bevel=0.0, segs=1))
    add_spout_part(_bm_cyl("HingePin", 0.005, 0.005, 0.046, 6, mat_steel, (0.0, 0.036, 0.072), rot=(0.0, math.pi * 0.5, 0.0)))

    # Front cam-lock bail arms, clamping lever tab & horizontal safety pin (-Y side in spout local space)
    for sx in (-0.031, 0.031):
        add_spout_part(_bm_bevel_box(f"BailArm_{sx:.2f}", (0.007, 0.048, 0.010), mat_steel, (sx, -0.004, 0.069), rot=(math.radians(22.0), 0.0, 0.0), bevel=0.0, segs=1))
    add_spout_part(_bm_bevel_box("ClampHook", (0.028, 0.014, 0.038), mat_gunmetal, (0.0, -0.031, 0.052), bevel=0.0, segs=1))
    add_spout_part(_bm_bevel_box("LockLever", (0.024, 0.012, 0.034), mat_steel, (0.0, -0.035, 0.068), rot=(math.radians(-16.0), 0.0, 0.0), bevel=0.0, segs=1))
    # Safety cotter pin protruding laterally with pull ring
    add_spout_part(_bm_cyl("SafetyPin", 0.0032, 0.0032, 0.044, 6, mat_steel, (0.012, -0.034, 0.058), rot=(0.0, math.pi * 0.5, 0.0)))
    add_spout_part(_bm_washer("SafetyRing", 0.006, 0.009, 0.003, 10, mat_steel, (0.036, -0.034, 0.058), rot=(0.0, math.pi * 0.5, 0.0)))

    return objs


def _gen_key_tag_textures():
    """Synthesizes worn industrial yellow-black (#D9A426 / #1E2226) key fob graphics in pure NumPy."""
    w, h = 512, 256
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    u = x / w
    v = y / h
    rng = np.random.default_rng(4242)
    scuff_lo = _box_blur_2d(rng.normal(0.0, 0.055, (h, w)).astype(np.float32), 4)
    scuff_hi = _box_blur_2d(rng.normal(0.0, 0.038, (h, w)).astype(np.float32), 1)
    wear = np.clip(scuff_lo * 1.4 + scuff_hi, -0.18, 0.18)

    # Safety yellow #D9A426 base (sRGB 0.851, 0.643, 0.149)
    r = np.full((h, w), 0.851, np.float32)
    g = np.full((h, w), 0.643, np.float32)
    b = np.full((h, w), 0.149, np.float32)

    # Subtle grime gradient toward perimeter & right tail edge
    edge_d = np.minimum(np.minimum(u, 1.0 - u), np.minimum(v, 1.0 - v))
    edge_grime = np.clip((0.14 - edge_d) / 0.14, 0.0, 1.0)

    # Outer charcoal-black frame border (#1E2226 = sRGB 0.118, 0.133, 0.149)
    frame_mask = (u < 0.065) | (u > 0.935) | (v < 0.11) | (v > 0.89)
    r[frame_mask], g[frame_mask], b[frame_mask] = 0.118, 0.133, 0.149

    # Bold hazard chevron stripe near lanyard neck (u in 0.14..0.28)
    diag = (u * 2.1 + v * 0.95) * 9.0
    stripe_on = (u >= 0.11) & (u <= 0.25) & (v >= 0.12) & (v <= 0.88) & ((np.floor(diag) % 2) == 0)
    r[stripe_on], g[stripe_on], b[stripe_on] = 0.118, 0.133, 0.149

    # Central dark charcoal inset plate (u in 0.31..0.88, v in 0.22..0.78)
    inset_mask = (u >= 0.30) & (u <= 0.88) & (v >= 0.22) & (v <= 0.78)
    r[inset_mask], g[inset_mask], b[inset_mask] = 0.118, 0.133, 0.149

    # Crisp thin yellow industrial emblem (keyhole / diamond mark) inside dark inset
    cx, cy = 0.59, 0.50
    dx = (u - cx) * 2.0
    dy = (v - cy)
    dist_diamond = np.abs(dx) + np.abs(dy)
    ring_emblem = (dist_diamond >= 0.14) & (dist_diamond <= 0.20)
    keyhole_top = ((dx) ** 2 + (dy - 0.03) ** 2) < (0.048 ** 2)
    keyhole_slot = (np.abs(dx) < 0.022) & (dy <= 0.03) & (dy >= -0.095)
    yellow_mark = (ring_emblem | keyhole_top | keyhole_slot) & inset_mask
    r[yellow_mark], g[yellow_mark], b[yellow_mark] = 0.851, 0.643, 0.149

    # Twin clean industrial bars flanking the emblem on dark plate
    bar_l = (u >= 0.34) & (u <= 0.43) & ((np.abs(v - 0.38) < 0.025) | (np.abs(v - 0.62) < 0.025))
    bar_r = (u >= 0.75) & (u <= 0.84) & ((np.abs(v - 0.38) < 0.025) | (np.abs(v - 0.62) < 0.025))
    r[bar_l | bar_r], g[bar_l | bar_r], b[bar_l | bar_r] = 0.72, 0.56, 0.18

    # Edge wear / chipped dark grime exposing charcoal polymer under yellow edges
    chip_noise = _box_blur_2d(rng.uniform(0.0, 1.0, (h, w)).astype(np.float32), 2)
    chip = (edge_grime > 0.35) & (chip_noise > 0.60) & (~frame_mask)
    r[chip], g[chip], b[chip] = 0.14, 0.15, 0.17

    # Subtle overall surface scuffing & darkening at rim
    r = np.clip(r + wear - edge_grime * 0.10, 0.0, 1.0)
    g = np.clip(g + wear * 0.9 - edge_grime * 0.10, 0.0, 1.0)
    b = np.clip(b + wear * 0.7 - edge_grime * 0.08, 0.0, 1.0)

    alb = np.stack([r, g, b, np.ones((h, w), np.float32)], axis=-1)
    bmp_h = np.clip(0.50 + wear * 1.4 - inset_mask.astype(np.float32) * 0.28 + yellow_mark.astype(np.float32) * 0.12, 0.0, 1.0)
    bmp = np.stack([bmp_h, bmp_h, bmp_h, np.ones((h, w), np.float32)], axis=-1)
    return (
        _make_packed_numpy_image("_KeyTagAlb", alb, "sRGB"),
        _make_packed_numpy_image("_KeyTagBmp", bmp, "Non-Color"),
    )


def _make_milled_steel_mat(name, base_srgb=(0.66, 0.68, 0.71), dark_srgb=(0.33, 0.35, 0.38), metallic=0.92, roughness=0.31):
    """Brushed milled steel with fine directional grain, oil crevice AO & edge wear."""
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (12.0, 110.0, 48.0)
    nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])

    n_brush = nt.nodes.new("ShaderNodeTexNoise")
    n_brush.inputs["Scale"].default_value = 3.2
    n_brush.inputs["Detail"].default_value = 6.0
    n_brush.inputs["Roughness"].default_value = 0.62
    nt.links.new(mp.outputs["Vector"], n_brush.inputs["Vector"])

    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 8
    ao.inputs["Distance"].default_value = 0.012

    mix_col = nt.nodes.new("ShaderNodeMix")
    mix_col.data_type = "RGBA"
    mix_col.inputs[6].default_value = _srgb_tuple(*base_srgb)
    mix_col.inputs[7].default_value = _srgb_tuple(*dark_srgb)
    nt.links.new(n_brush.outputs["Fac"], mix_col.inputs[0])

    # Subtle grime darkening inside milled recesses
    ao_mr = nt.nodes.new("ShaderNodeMapRange")
    ao_mr.inputs["From Min"].default_value = 0.25
    ao_mr.inputs["From Max"].default_value = 0.90
    ao_mr.inputs["To Min"].default_value = 0.42
    ao_mr.inputs["To Max"].default_value = 0.0
    nt.links.new(ao.outputs["AO"], ao_mr.inputs["Value"])

    mix_grime = nt.nodes.new("ShaderNodeMix")
    mix_grime.data_type = "RGBA"
    mix_grime.inputs[7].default_value = _srgb_tuple(0.16, 0.15, 0.14)
    nt.links.new(ao_mr.outputs["Result"], mix_grime.inputs[0])
    nt.links.new(mix_col.outputs[2], mix_grime.inputs[6])

    # Crisp subtle steel sheen on convex milled edges
    geom = nt.nodes.new("ShaderNodeNewGeometry")
    pt_mr = nt.nodes.new("ShaderNodeMapRange")
    pt_mr.inputs["From Min"].default_value = 0.515
    pt_mr.inputs["From Max"].default_value = 0.555
    pt_mr.inputs["To Min"].default_value = 0.0
    pt_mr.inputs["To Max"].default_value = 0.45
    nt.links.new(geom.outputs["Pointiness"], pt_mr.inputs["Value"])

    mix_edge = nt.nodes.new("ShaderNodeMix")
    mix_edge.data_type = "RGBA"
    mix_edge.inputs[7].default_value = _srgb_tuple(0.84, 0.85, 0.87)
    nt.links.new(pt_mr.outputs["Result"], mix_edge.inputs[0])
    nt.links.new(mix_grime.outputs[2], mix_edge.inputs[6])
    nt.links.new(mix_edge.outputs[2], bsdf.inputs["Base Color"])

    bsdf.inputs["Metallic"].default_value = float(metallic)

    r_mr = nt.nodes.new("ShaderNodeMapRange")
    r_mr.inputs["From Min"].default_value = 0.25
    r_mr.inputs["From Max"].default_value = 0.75
    r_mr.inputs["To Min"].default_value = max(0.14, roughness - 0.10)
    r_mr.inputs["To Max"].default_value = min(0.70, roughness + 0.14)
    nt.links.new(n_brush.outputs["Fac"], r_mr.inputs["Value"])
    nt.links.new(r_mr.outputs["Result"], bsdf.inputs["Roughness"])

    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.055
    bump.inputs["Distance"].default_value = 0.0015
    nt.links.new(n_brush.outputs["Fac"], bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def _bm_extruded_plate_with_hole(name, outer_pts_xy, hole_center_xy, hole_rx, hole_ry, thick, mat, hole_segs=16, bevel=0.0):
    """Builds a solid watertight plate in XY with a real pierced eyelet hole (quad ring bridge)."""
    bm = bmesh.new()
    hz = thick * 0.5
    hx, hy = hole_center_xy
    # Sample outer boundary evenly at hole_segs points by interpolating perimeter angles around hole center
    # Build explicit bridged rings by casting rays or matching ordered vertices:
    n_out = len(outer_pts_xy)
    outer_pts = [Vector((p[0], p[1], 0.0)) for p in outer_pts_xy]
    # Compute cumulative perimeter and map each outer vertex to its closest hole angle
    hole_pts = []
    for p in outer_pts:
        ang = math.atan2(p.y - hy, p.x - hx)
        hole_pts.append((hx + math.cos(ang) * hole_rx, hy + math.sin(ang) * hole_ry))

    ob = [bm.verts.new((p.x, p.y, -hz)) for p in outer_pts]
    ot = [bm.verts.new((p.x, p.y, hz)) for p in outer_pts]
    ib = [bm.verts.new((px, py, -hz)) for px, py in hole_pts]
    it = [bm.verts.new((px, py, hz)) for px, py in hole_pts]

    for i in range(n_out):
        ni = (i + 1) % n_out
        bm.faces.new((ob[i], ob[ni], ot[ni], ot[i]))  # outer wall
        bm.faces.new((ib[ni], ib[i], it[i], it[ni]))  # inner hole wall
        bm.faces.new((it[i], ot[i], ot[ni], it[ni]))  # top face quad strip
        bm.faces.new((ob[i], ib[i], ib[ni], ob[ni]))  # bottom face quad strip

    if bevel > 0.0:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=bevel,
            segments=1,
            profile=0.5,
            affect="EDGES",
            clamp_overlap=True,
        )
    return _new_obj(name, bm, mat, smooth_mode="FLAT")


def _sample_poly_loop(corners, per_edge=2):
    pts = []
    n = len(corners)
    for i in range(n):
        a = corners[i]
        b = corners[(i + 1) % n]
        for s in range(per_edge):
            t = s / float(per_edge)
            pts.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
    return pts


def _transform_parts(parts, mat4):
    bpy.context.view_layer.update()
    for p in parts:
        p.matrix_world = mat4 @ p.matrix_world


def build_key_raider_outpost():
    """Heavy milled steel double-bitted security key + split brass ring + carabiner + yellow-black fob."""
    mat_steel = _make_milled_steel_mat("KR_MilledSteel", (0.68, 0.70, 0.73), (0.34, 0.36, 0.39), metallic=0.92, roughness=0.29)
    mat_steel_dark = _make_milled_steel_mat("KR_DarkSteel", (0.31, 0.33, 0.36), (0.16, 0.17, 0.19), metallic=0.86, roughness=0.40)
    mat_brass = _make_milled_steel_mat("KR_AgedBrass", (0.66, 0.54, 0.29), (0.35, 0.27, 0.13), metallic=0.90, roughness=0.33)
    mat_carab = _make_milled_steel_mat("KR_Carabiner", (0.40, 0.43, 0.47), (0.20, 0.22, 0.25), metallic=0.88, roughness=0.33)
    mat_tag_frame = _make_pbr_mat("KR_TagBlack", (0.118, 0.133, 0.149), (0.08, 0.09, 0.10), metallic=0.06, roughness=0.62, noise_scale=65.0, bump_strength=0.05)
    img_tag_a, img_tag_b = _gen_key_tag_textures()
    mat_tag_face = _make_image_mat("KR_TagYellowBlack", img_tag_a, metallic=0.04, roughness=0.56, img_bump=img_tag_b, bump_strength=0.09, uv_mode="AUTHOR_UV")

    all_objs = []

    # ------------------------------------------------------------------
    # 1. Heavy Milled Steel Security Key (built centered at Z=0, then placed)
    #    Bow eyelet centered at local (-0.017, 0.0), tip at local (+0.072, 0.0)
    # ------------------------------------------------------------------
    key_parts = []
    # Octagonal heavy steel bow (Griff/Reide) with real pierced eyelet hole
    bow_corners = [
        (-0.025, -0.010),
        (-0.017, -0.021),
        (0.008, -0.021),
        (0.017, -0.013),
        (0.017, 0.013),
        (0.008, 0.021),
        (-0.017, 0.021),
        (-0.025, 0.010),
    ]
    bow_outer = _sample_poly_loop(bow_corners, per_edge=1)
    bow = _bm_extruded_plate_with_hole("KeyBow", bow_outer, (-0.011, 0.0), 0.0062, 0.0062, 0.0076, mat_steel, bevel=0.0008)
    key_parts.append(bow)

    # Raised grip bezel collar around bow faces (tactile milled recess!)
    key_parts.append(_bm_bevel_box("BowRibTop", (0.018, 0.0036, 0.0094), mat_steel_dark, (0.004, 0.0165, 0.0), bevel=0.0, segs=1))
    key_parts.append(_bm_bevel_box("BowRibBot", (0.018, 0.0036, 0.0094), mat_steel_dark, (0.004, -0.0165, 0.0), bevel=0.0, segs=1))
    # Subtle dark recessed panel pad beside eyelet
    key_parts.append(_bm_bevel_box("BowPocket", (0.014, 0.020, 0.0082), mat_steel_dark, (0.006, 0.0, 0.0), bevel=0.0, segs=1))
    key_parts.append(_bm_washer("BowEyeletRim", 0.0058, 0.0084, 0.0088, 10, mat_steel_dark, (-0.011, 0.0, 0.0)))

    # Knurled grip teeth along both top & bottom edges of the bow (Rändelkante)
    for sgn in (-1.0, 1.0):
        for k in range(5):
            kx = -0.011 + k * 0.0044
            key_parts.append(_bm_bevel_box(f"BowKnurl_{sgn:.0f}_{k}", (0.0022, 0.0028, 0.0068), mat_steel_dark, (kx, sgn * 0.0214, 0.0), bevel=0.0, segs=1))

    # Machined cylindrical shoulder collar & wear groove
    key_parts.append(_bm_cyl("KeyShoulder", 0.0082, 0.0082, 0.0060, 10, mat_steel_dark, (0.020, 0.0, 0.0), rot=(0.0, math.pi * 0.5, 0.0), bevel=0.0007))
    key_parts.append(_bm_cyl("KeyCollar", 0.0066, 0.0058, 0.0055, 10, mat_steel, (0.025, 0.0, 0.0), rot=(0.0, math.pi * 0.5, 0.0)))

    # Cylindrical barrel shaft + chamfered guide tip
    key_parts.append(_bm_cyl("KeyShaft", 0.0049, 0.0049, 0.064, 10, mat_steel, (0.058, 0.0, 0.0), rot=(0.0, math.pi * 0.5, 0.0), bevel=0.0007))
    key_parts.append(_bm_cyl("KeyShaftGroove", 0.0041, 0.0041, 0.003, 10, mat_steel_dark, (0.036, 0.0, 0.0), rot=(0.0, math.pi * 0.5, 0.0)))
    key_parts.append(_bm_cyl("KeyTip", 0.0048, 0.0029, 0.007, 8, mat_steel, (0.092, 0.0, 0.0), rot=(0.0, math.pi * 0.5, 0.0)))

    # Detailed asymmetric Double-Bitting (Doppel-Schlüsselbart) on BOTH sides of shaft
    bit_top_pts = [
        (0.052, 0.003), (0.052, 0.0155), (0.058, 0.0155),
        (0.059, 0.0098), (0.064, 0.0098), (0.065, 0.0168),
        (0.071, 0.0168), (0.072, 0.0112), (0.077, 0.0112),
        (0.078, 0.0158), (0.085, 0.0158), (0.085, 0.003),
    ]
    bit_bot_pts = [
        (0.050, -0.003), (0.086, -0.003), (0.086, -0.0138),
        (0.080, -0.0138), (0.079, -0.0092), (0.073, -0.0092),
        (0.072, -0.0162), (0.065, -0.0162), (0.064, -0.0102),
        (0.058, -0.0102), (0.057, -0.0148), (0.050, -0.0148),
    ]
    key_parts.append(_bm_polygon_extrude("KeyBitTop", bit_top_pts, 0.0042, mat_steel, bevel=0.0))
    key_parts.append(_bm_polygon_extrude("KeyBitBot", bit_bot_pts, 0.0042, mat_steel, bevel=0.0))
    # Subtle milled side channel ribs along the double bit
    key_parts.append(_bm_bevel_box("BitRibTop", (0.030, 0.0022, 0.0052), mat_steel_dark, (0.0685, 0.0072, 0.0), bevel=0.0, segs=1))
    key_parts.append(_bm_bevel_box("BitRibBot", (0.032, 0.0022, 0.0052), mat_steel_dark, (0.0680, -0.0068, 0.0), bevel=0.0, segs=1))

    # Place key on ground lying angled nicely so total pickup reads dramatically in 3/4 + top-down
    key_mat = Matrix.Translation(Vector((0.012, -0.010, 0.0085))) @ Euler((0.0, 0.0, math.radians(-22.0)), "XYZ").to_matrix().to_4x4()
    _transform_parts(key_parts, key_mat)
    all_objs.extend(key_parts)

    # Eyelet world position of the key bow (-0.011, 0, 0) after transform
    key_eye_world = key_mat @ Vector((-0.011, 0.0, 0.0))

    # ------------------------------------------------------------------
    # 2. Heavy Split Metal Keyring (double-coil spiral brass ring through key eyelet)
    # ------------------------------------------------------------------
    ring_r = 0.0195
    # Center ring so key eyelet sits cleanly on the bottom-right circumference with clear open center
    ring_center = Vector((key_eye_world.x - ring_r * 0.80, key_eye_world.y + ring_r * 0.62, 0.0085))
    coil_pts = []
    steps = 28
    for i in range(steps + 1):
        t = i / float(steps)
        ang = t * 2.0 * math.pi * 1.92 + math.radians(15.0)
        z_off = (t - 0.5) * 0.0034
        r_cur = ring_r + (0.0006 if i in (0, steps) else 0.0)
        coil_pts.append((ring_center.x + math.cos(ang) * r_cur, ring_center.y + math.sin(ang) * r_cur, ring_center.z + z_off))
    all_objs.append(_bm_tube_along_points("SplitKeyring", coil_pts, 0.0021, 6, mat_brass, closed=False))

    # ------------------------------------------------------------------
    # 3. Compact Forged Carabiner Clip (smooth oval D-ring hooked onto left arc of split ring)
    # ------------------------------------------------------------------
    carab_parts = []
    carab_pts = [
        (0.001, -0.010, 0.0),
        (-0.008, -0.0125, 0.0),
        (-0.020, -0.0130, 0.0),
        (-0.031, -0.0110, 0.0),
        (-0.0385, -0.0068, 0.0),
        (-0.0420, 0.000, 0.0),
        (-0.0385, 0.0072, 0.0),
        (-0.031, 0.0115, 0.0),
        (-0.019, 0.0128, 0.0),
        (-0.007, 0.0120, 0.0),
        (0.002, 0.0082, 0.0),
        (0.0045, 0.0025, 0.0),
    ]
    carab_parts.append(_bm_tube_along_points("CarabinerBody", carab_pts, 0.0031, 6, mat_carab, closed=False))
    # Spring gate bar + brass knurled locking sleeve closing the D-loop cleanly
    carab_parts.append(_bm_cyl("CarabinerGate", 0.0021, 0.0021, 0.0175, 6, mat_steel, (0.0035, -0.0040, 0.0), rot=(math.pi * 0.5, 0.0, math.radians(-14.0))))
    carab_parts.append(_bm_cyl("CarabinerSleeve", 0.0036, 0.0036, 0.0092, 8, mat_brass, (0.0032, -0.0025, 0.0), rot=(math.pi * 0.5, 0.0, math.radians(-14.0)), bevel=0.0))
    carab_parts.append(_bm_cyl("CarabinerPin", 0.0029, 0.0029, 0.0052, 6, mat_steel_dark, (0.001, -0.010, 0.0)))

    # Anchor carabiner nose onto left outer perimeter of split ring
    carab_anchor = Vector((ring_center.x - ring_r * 0.96, ring_center.y + ring_r * 0.14, 0.0074))
    carab_mat = Matrix.Translation(carab_anchor) @ Euler((0.0, 0.0, math.radians(16.0)), "XYZ").to_matrix().to_4x4()
    _transform_parts(carab_parts, carab_mat)
    all_objs.extend(carab_parts)

    # ------------------------------------------------------------------
    # 4. Worn Yellow-Black Key Fob Tag (#D9A426 / #1E2226)
    #    Fanned cleanly with open air gap beside the key bow for top-down clarity!
    # ------------------------------------------------------------------
    tag_parts = []
    # Tapered-head rectangular industrial tag (0.062 x 0.036 x 0.0068 m)
    tag_corners = [
        (0.000, -0.010),
        (0.012, -0.018),
        (0.058, -0.018),
        (0.062, -0.014),
        (0.062, 0.014),
        (0.058, 0.018),
        (0.012, 0.018),
        (0.000, 0.010),
    ]
    tag_outer = _sample_poly_loop(tag_corners, per_edge=1)
    tag_body = _bm_extruded_plate_with_hole("TagBody", tag_outer, (0.0095, 0.0), 0.0036, 0.0036, 0.0062, mat_tag_face, bevel=0.0008)
    _set_author_uv_planar_xy(tag_body, 0.000, 0.062, -0.018, 0.018)
    tag_parts.append(tag_body)

    # Raised molded black frame rim around tag body + reinforced brass grommet eyelet
    tag_parts.append(_bm_washer("TagGrommet", 0.0035, 0.0058, 0.0074, 10, mat_brass, (0.0095, 0.0, 0.0)))
    # Top & bottom tactile raised black side frame bars (#1E2226) for silhouette + crisp AO
    tag_parts.append(_bm_bevel_box("TagFrameTop", (0.044, 0.0028, 0.0072), mat_tag_frame, (0.036, 0.0168, 0.0), bevel=0.0, segs=1))
    tag_parts.append(_bm_bevel_box("TagFrameBot", (0.044, 0.0028, 0.0072), mat_tag_frame, (0.036, -0.0168, 0.0), bevel=0.0, segs=1))
    tag_parts.append(_bm_bevel_box("TagFrameEnd", (0.0030, 0.0315, 0.0072), mat_tag_frame, (0.0604, 0.0, 0.0), bevel=0.0, segs=1))

    # Position tag grommet onto the +X/+Y arc of split ring with clear separation from key bow
    tag_angle = math.radians(24.0)
    tag_grommet_target = Vector((ring_center.x + ring_r * 0.72, ring_center.y + ring_r * 0.68, 0.0070))
    tag_mat = (
        Matrix.Translation(tag_grommet_target)
        @ Euler((0.0, 0.0, tag_angle), "XYZ").to_matrix().to_4x4()
        @ Matrix.Translation(Vector((-0.0095, 0.0, 0.0)))
    )
    _transform_parts(tag_parts, tag_mat)
    all_objs.extend(tag_parts)

    return all_objs


# Explicit Single-Owner FBX manifest for ALL 14 world pickup items (verified by test_worldgen.py)
OWNED_ITEM_FBX_FILES = (
    "Item_Med_Antidote.fbx",
    "Item_Med_Bandage.fbx",
    "Item_MedKit.fbx",
    "Item_CannedFood.fbx",
    "Item_WaterBottle.fbx",
    "Item_MedSupplies.fbx",
    "Item_Ammo_9mm.fbx",
    "Item_Ammo_12g.fbx",
    "Item_Ammo_556.fbx",
    "Item_Electronics.fbx",
    "Item_ScrapMetal.fbx",
    "Item_VehicleParts.fbx",
    "Item_FuelCanister.fbx",
    "Item_Key_RaiderOutpost.fbx",
)

ITEM_BUILDERS = [
    ("Med_Antidote", build_med_antidote),
    ("Med_Bandage", build_med_bandage),
    ("MedKit", build_medkit),
    ("CannedFood", build_canned_food),
    ("WaterBottle", build_water_bottle),
    ("MedSupplies", build_med_supplies),
    ("Ammo_9mm", build_ammo_9mm),
    ("Ammo_12g", build_ammo_12g),
    ("Ammo_556", build_ammo_556),
    ("Electronics", build_electronics),
    ("ScrapMetal", build_scrap_metal),
    ("VehicleParts", build_vehicle_parts),
    ("FuelCanister", build_fuel_canister),
    ("Key_RaiderOutpost", build_key_raider_outpost),
]


# ---------------------------------------------------------------------------
# Join, Pivot Seating, UV Smart Project, Cycles PBR Bake & Unity FBX Export
# ---------------------------------------------------------------------------

def _join_and_normalize(objs, mesh_name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = mesh_name
    obj.data.name = f"{mesh_name}_Mesh"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Seat bottom center strictly at world origin (min Z == 0.0, centered in XY)
    verts = [v.co for v in obj.data.vertices]
    xs = [v.x for v in verts]
    ys = [v.y for v in verts]
    zs = [v.z for v in verts]
    cx = 0.5 * (min(xs) + max(xs))
    cy = 0.5 * (min(ys) + max(ys))
    min_z = min(zs)
    shift = Vector((-cx, -cy, -min_z))
    for v in obj.data.vertices:
        v.co += shift
    obj.data.update()

    # Keep Object coordinates aligned cleanly with vertices!
    obj.location = Vector((0.0, 0.0, 0.0))

    # Keep optional AuthorUV layer during Cycles bake, build clean non-overlapping UVMap as active bake target
    old_uvmap = obj.data.uv_layers.get("UVMap")
    if old_uvmap is not None:
        obj.data.uv_layers.remove(old_uvmap)
    uv_main = obj.data.uv_layers.new(name="UVMap")
    obj.data.uv_layers.active = uv_main
    uv_main.active_render = True

    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(66.0),
        island_margin=0.018,
        area_weight=0.0,
        correct_aspect=True,
        scale_to_bounds=False,
    )
    bpy.ops.uv.pack_islands(rotate=True, margin=0.016)
    bpy.ops.object.mode_set(mode="OBJECT")

    # Compute exact tri count & bounds
    tris = sum(max(1, len(p.vertices) - 2) for p in obj.data.polygons)
    verts2 = [v.co for v in obj.data.vertices]
    dims = (
        max(v.x for v in verts2) - min(v.x for v in verts2),
        max(v.y for v in verts2) - min(v.y for v in verts2),
        max(v.z for v in verts2) - min(v.z for v in verts2),
    )
    return obj, tris, dims


def _attach_bake_image(obj, bake_img):
    added = []
    for mat in obj.data.materials:
        if mat is None or not mat.use_nodes:
            continue
        nt = mat.node_tree
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = bake_img
        nt.nodes.active = tex
        added.append((nt, tex))
    return added


def _remove_bake_images(added):
    for nt, tex in added:
        try:
            nt.nodes.remove(tex)
        except Exception:
            pass


def _make_emit_mat(src_mat, channel_kind):
    dup = src_mat.copy()
    dup.name = f"_TmpEmit_{channel_kind}_{src_mat.name}"
    nt = dup.node_tree
    bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
    out = next((n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"), None)
    if out is None:
        out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    emit.inputs["Strength"].default_value = 1.0

    if bsdf is not None:
        sock_name = "Base Color" if channel_kind == "BASE" else ("Metallic" if channel_kind == "METALLIC" else "Roughness")
        inp = bsdf.inputs.get(sock_name)
        if inp is not None and inp.is_linked:
            nt.links.new(inp.links[0].from_socket, emit.inputs["Color"])
        elif inp is not None:
            val = inp.default_value
            if channel_kind == "BASE":
                emit.inputs["Color"].default_value = tuple(val)
            else:
                emit.inputs["Color"].default_value = (float(val), float(val), float(val), 1.0)
        else:
            emit.inputs["Color"].default_value = (0.5, 0.5, 0.5, 1.0)
    else:
        emit.inputs["Color"].default_value = (0.5, 0.5, 0.5, 1.0)

    for lnk in list(out.inputs["Surface"].links):
        nt.links.remove(lnk)
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
    return dup


def _run_bake_pass(obj, bake_type, size, samples, margin, colorspace):
    img = bpy.data.images.new(f"_Bake_{bake_type}", width=size, height=size, alpha=False)
    img.colorspace_settings.name = colorspace
    added = _attach_bake_image(obj, img)
    try:
        scene = bpy.context.scene
        scene.render.engine = "CYCLES"
        scene.cycles.device = "CPU"
        scene.cycles.samples = samples
        scene.cycles.use_denoising = False
        scene.render.bake.margin = margin
        scene.render.bake.use_clear = True
        scene.render.bake.use_selected_to_active = False

        if bake_type == "NORMAL":
            scene.render.bake.normal_space = "TANGENT"
            scene.render.bake.normal_r = "POS_X"
            scene.render.bake.normal_g = "POS_Y"
            scene.render.bake.normal_b = "POS_Z"

        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.bake(type=bake_type)
        buf = np.empty(size * size * 4, dtype=np.float32)
        img.pixels.foreach_get(buf)
        return buf.reshape((size, size, 4)).copy()
    finally:
        _remove_bake_images(added)
        bpy.data.images.remove(img)


def _wire_final_material(obj, mat_name, base_path, norm_path, mask_path):
    old = bpy.data.materials.get(mat_name)
    if old is not None:
        bpy.data.materials.remove(old)
    mat = bpy.data.materials.new(name=mat_name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    t_base = nt.nodes.new("ShaderNodeTexImage")
    t_base.image = bpy.data.images.load(os.path.abspath(base_path))
    t_base.image.colorspace_settings.name = "sRGB"

    t_mask = nt.nodes.new("ShaderNodeTexImage")
    t_mask.image = bpy.data.images.load(os.path.abspath(mask_path))
    t_mask.image.colorspace_settings.name = "Non-Color"

    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_mask.outputs["Color"], sep.inputs["Color"])

    # Slight AO multiply for studio preview fidelity
    mix_ao = nt.nodes.new("ShaderNodeMix")
    mix_ao.data_type = "RGBA"
    mix_ao.blend_type = "MULTIPLY"
    mix_ao.inputs[0].default_value = 0.45
    nt.links.new(t_base.outputs["Color"], mix_ao.inputs[6])
    nt.links.new(sep.outputs["Green"], mix_ao.inputs[7])
    nt.links.new(mix_ao.outputs[2], bsdf.inputs["Base Color"])

    nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])

    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(t_mask.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])

    t_nrm = nt.nodes.new("ShaderNodeTexImage")
    t_nrm.image = bpy.data.images.load(os.path.abspath(norm_path))
    t_nrm.image.colorspace_settings.name = "Non-Color"
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 0.90
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    obj.data.materials.clear()
    obj.data.materials.append(mat)
    return mat


def _bake_item_textures(obj, item_name):
    os.makedirs(TEX_DIR, exist_ok=True)
    orig_mats = list(obj.data.materials)

    def bake_emit(kind, cs="Non-Color"):
        tmps = []
        for idx, om in enumerate(orig_mats):
            if om is not None:
                tm = _make_emit_mat(om, kind)
                tmps.append(tm)
                obj.data.materials[idx] = tm
        try:
            res = _run_bake_pass(obj, "EMIT", TEX_SIZE, samples=2, margin=6, colorspace=cs)
            return np.clip(res, 0.0, 1.0)
        finally:
            for idx, om in enumerate(orig_mats):
                obj.data.materials[idx] = om
            for tm in tmps:
                bpy.data.materials.remove(tm)

    nrm_rgba = _run_bake_pass(obj, "NORMAL", TEX_SIZE, samples=6, margin=6, colorspace="Non-Color")
    ao_rgba = _run_bake_pass(obj, "AO", TEX_SIZE, samples=16, margin=6, colorspace="Non-Color")
    base_rgba = bake_emit("BASE", cs="sRGB")
    met_rgba = bake_emit("METALLIC", cs="Non-Color")
    rgh_rgba = bake_emit("ROUGHNESS", cs="Non-Color")

    ao = np.clip(ao_rgba[:, :, 0], 0.22, 1.0)
    metallic = np.clip(met_rgba[:, :, 0], 0.0, 1.0)
    roughness = np.clip(rgh_rgba[:, :, 0], 0.08, 0.96)
    smoothness = np.clip(1.0 - roughness, 0.04, 0.92)

    # Gentle crevice darkening directly in BaseMap for rich depth
    cavity = np.clip((0.76 - ao) / 0.54, 0.0, 1.0)
    base_out = base_rgba.copy()
    for c in range(3):
        base_out[:, :, c] = np.clip(base_out[:, :, c] * (1.0 - cavity * 0.20), 0.0, 1.0)
    base_out[:, :, 3] = 1.0

    # MaskMap channels = R: Metallic, G: AO, B: Detail=1.0, A: Smoothness
    mask_out = np.empty((TEX_SIZE, TEX_SIZE, 4), dtype=np.float32)
    mask_out[:, :, 0] = metallic
    mask_out[:, :, 1] = ao
    mask_out[:, :, 2] = 1.0
    mask_out[:, :, 3] = smoothness

    # Sanitize empty UV border pixels in Normal map
    nrm_out = nrm_rgba.copy()
    bad_n = nrm_out[:, :, 2] < 0.1
    nrm_out[bad_n, 0] = 0.5
    nrm_out[bad_n, 1] = 0.5
    nrm_out[bad_n, 2] = 1.0
    nrm_out[:, :, 3] = 1.0

    base_path = os.path.join(TEX_DIR, f"T_Item_{item_name}_BaseMap.png")
    norm_path = os.path.join(TEX_DIR, f"T_Item_{item_name}_Normal.png")
    mask_path = os.path.join(TEX_DIR, f"T_Item_{item_name}_MaskMap.png")

    _save_png(base_out, base_path, colorspace="sRGB", alpha=False)
    _save_png(nrm_out, norm_path, colorspace="Non-Color", alpha=False)
    _save_png(mask_out, mask_path, colorspace="Non-Color", alpha=True)

    stats = {
        "base_mean": float(base_out[:, :, :3].mean()),
        "base_std": float(base_out[:, :, :3].std()),
        "met_max": float(metallic.max()),
        "ao_min": float(ao.min()),
        "sm_min": float(smoothness.min()),
        "sm_max": float(smoothness.max()),
    }
    mat_name = f"Mat_Item_{item_name}"
    _wire_final_material(obj, mat_name, base_path, norm_path, mask_path)
    return base_path, norm_path, mask_path, stats


def _export_fbx(obj, filepath):
    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        object_types={"MESH", "EMPTY"},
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


# ---------------------------------------------------------------------------
# 4x3 Studio Preview Contact Sheet (Tiny Bitmap Font + Dedicated Hero Cells)
# ---------------------------------------------------------------------------

FONT_5X7 = {
    "A": ["01110", "10001", "10001", "11111", "10001", "10001", "10001"],
    "B": ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
    "C": ["01111", "10000", "10000", "10000", "10000", "10000", "01111"],
    "D": ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
    "E": ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
    "F": ["11111", "10000", "10000", "11110", "10000", "10000", "10000"],
    "G": ["01111", "10000", "10000", "10111", "10001", "10001", "01110"],
    "H": ["10001", "10001", "10001", "11111", "10001", "10001", "10001"],
    "I": ["11111", "00100", "00100", "00100", "00100", "00100", "11111"],
    "K": ["10001", "10010", "10100", "11000", "10100", "10010", "10001"],
    "L": ["10000", "10000", "10000", "10000", "10000", "10000", "11111"],
    "M": ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],
    "N": ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
    "O": ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
    "P": ["11110", "10001", "10001", "11110", "10000", "10000", "10000"],
    "R": ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
    "S": ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
    "T": ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
    "U": ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
    "V": ["10001", "10001", "10001", "10001", "10001", "01010", "00100"],
    "W": ["10001", "10001", "10001", "10101", "10101", "11011", "10001"],
    "_": ["00000", "00000", "00000", "00000", "00000", "00000", "11111"],
    " ": ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
    "0": ["01110", "10011", "10101", "10101", "11001", "10001", "01110"],
    "1": ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
    "2": ["01110", "10001", "00001", "00110", "01000", "10000", "11111"],
    "5": ["11111", "10000", "11110", "00001", "00001", "10001", "01110"],
    "6": ["01110", "10000", "11110", "10001", "10001", "10001", "01110"],
    "9": ["01110", "10001", "10001", "01111", "00001", "00010", "01100"],
}


def _draw_text(canvas_topdown, text, x0, y0, scale=2, color=(0.14, 0.16, 0.19)):
    h, w, _ = canvas_topdown.shape
    cx = x0
    for ch in text.upper():
        glyph = FONT_5X7.get(ch, FONT_5X7[" "])
        for ry, row in enumerate(glyph):
            for rx, bit in enumerate(row):
                if bit == "1":
                    py = y0 + ry * scale
                    px = cx + rx * scale
                    if 0 <= py and py + scale <= h and 0 <= px and px + scale <= w:
                        canvas_topdown[py : py + scale, px : px + scale, 0] = color[0]
                        canvas_topdown[py : py + scale, px : px + scale, 1] = color[1]
                        canvas_topdown[py : py + scale, px : px + scale, 2] = color[2]
        cx += 6 * scale


def render_contact_sheet(item_names, samples=20):
    """Imports each exported FBX with its baked textures into a clean 3-point studio tile and stitches 4x3 mosaic."""
    cw, ch = 480, 400
    cols, rows = 4, 3
    mosaic = np.full((rows * ch, cols * cw, 4), 0.85, dtype=np.float32)
    mosaic[:, :, 3] = 1.0

    # Keep 4x3 mosaic layout safe even when >12 items exist
    sheet_items = item_names[:12]
    if len(item_names) > 12:
        print(f"[WORLD ITEMS] Note: contact sheet renders first 12 of {len(item_names)} items; skipped: {item_names[12:]}")
    for idx, name in enumerate(sheet_items):
        fbx_path = os.path.join(MODELS_DIR, f"Item_{name}.fbx")
        base_path = os.path.join(TEX_DIR, f"T_Item_{name}_BaseMap.png")
        norm_path = os.path.join(TEX_DIR, f"T_Item_{name}_Normal.png")
        mask_path = os.path.join(TEX_DIR, f"T_Item_{name}_MaskMap.png")
        if not os.path.exists(fbx_path):
            continue

        bc.clear_scene()
        bpy.ops.import_scene.fbx(filepath=fbx_path)
        mesh_objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
        if not mesh_objs:
            continue
        obj = mesh_objs[0]
        _wire_final_material(obj, f"Mat_Item_{name}", base_path, norm_path, mask_path)

        # World-space bounding box of imported mesh
        corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
        bmin = Vector((min(v.x for v in corners), min(v.y for v in corners), min(v.z for v in corners)))
        bmax = Vector((max(v.x for v in corners), max(v.y for v in corners), max(v.z for v in corners)))
        center = 0.5 * (bmin + bmax)
        size = bmax - bmin
        radius = max(size.x, size.y, size.z, 0.08)

        # Studio neutral matte floor plane seated at bmin.z (verifies Z=0 seating!)
        bm_fl = bmesh.new()
        bmesh.ops.create_grid(bm_fl, x_segments=1, y_segments=1, size=2.5)
        mat_fl = bpy.data.materials.new("StudioFloor")
        mat_fl.use_nodes = True
        bsdf_fl = mat_fl.node_tree.nodes.get("Principled BSDF")
        bsdf_fl.inputs["Base Color"].default_value = (0.68, 0.70, 0.73, 1.0)
        bsdf_fl.inputs["Roughness"].default_value = 0.90
        _new_obj("Floor", bm_fl, mat_fl, loc=(center.x, center.y, bmin.z))

        # World studio ambient
        world = bpy.data.worlds.new("StudioWorld")
        bpy.context.scene.world = world
        world.use_nodes = True
        bg = world.node_tree.nodes.get("Background")
        bg.inputs["Color"].default_value = (0.69, 0.71, 0.74, 1.0)
        bg.inputs["Strength"].default_value = 0.95

        # Soft 3-point lighting scaled to item radius
        def add_area(lname, loc_rel, energy_mul, color, sz_mul=2.2):
            ldata = bpy.data.lights.new(lname, type="AREA")
            ldata.energy = energy_mul * (radius ** 2) * 14.0
            ldata.color = color
            ldata.size = radius * sz_mul
            lo = bpy.data.objects.new(lname, ldata)
            bpy.context.collection.objects.link(lo)
            lo.location = center + Vector(loc_rel) * radius
            direction = center - lo.location
            lo.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()

        add_area("Key", (1.6, -1.9, 2.2), 1.45, (1.0, 0.97, 0.92), 1.8)
        add_area("Fill", (-2.0, -1.2, 1.3), 0.75, (0.86, 0.92, 1.0), 2.5)
        add_area("Rim", (-0.6, 2.2, 1.8), 0.95, (0.98, 0.99, 1.0), 1.6)

        # Dedicated 3/4 hero camera
        cam_data = bpy.data.cameras.new("Cam")
        cam_data.lens = 50.0
        cam_obj = bpy.data.objects.new("Cam", cam_data)
        bpy.context.collection.objects.link(cam_obj)
        cam_dir = Vector((0.68, -1.0, 0.62)).normalized()
        # Slightly higher angle for flat items (MedKit, Electronics, ScrapMetal, Ammo_9mm)
        if name in ("MedKit", "Electronics", "ScrapMetal", "Ammo_9mm"):
            cam_dir = Vector((0.46, -0.88, 0.82)).normalized()
        elif name == "Ammo_556":
            cam_dir = Vector((-0.78, -0.95, 0.56)).normalized()
        elif name == "VehicleParts":
            cam_dir = Vector((0.80, -0.92, 0.44)).normalized()
        dist = radius * 2.55
        cam_obj.location = center + cam_dir * dist
        cam_obj.rotation_euler = (center - cam_obj.location).to_track_quat("-Z", "Y").to_euler()
        cam_data.clip_start = 0.01
        cam_data.clip_end = 20.0

        scene = bpy.context.scene
        scene.camera = cam_obj
        scene.render.engine = "CYCLES"
        scene.cycles.device = "CPU"
        scene.cycles.samples = samples
        scene.cycles.use_denoising = False
        scene.render.resolution_x = cw
        scene.render.resolution_y = ch
        scene.render.resolution_percentage = 100
        scene.view_settings.view_transform = "Standard"
        scene.render.image_settings.file_format = "PNG"
        tmp_png = os.path.join(TEX_DIR, "_tmp_preview_tile.png")
        scene.render.filepath = tmp_png
        bpy.ops.render.render(write_still=True)

        img = bpy.data.images.load(tmp_png)
        buf = np.empty(cw * ch * 4, dtype=np.float32)
        img.pixels.foreach_get(buf)
        bpy.data.images.remove(img)
        if os.path.exists(tmp_png):
            os.remove(tmp_png)
        # Flip vertically so NumPy row 0 is top of image
        tile = np.flipud(buf.reshape((ch, cw, 4)))
        _draw_text(tile, f"ITEM_{name}", 14, 14, scale=2, color=(0.14, 0.16, 0.19))

        r = idx // cols
        c = idx % cols
        mosaic[r * ch : (r + 1) * ch, c * cw : (c + 1) * cw, :] = tile

    # Subtle 2px grid divider lines
    for r in range(1, rows):
        mosaic[r * ch - 1 : r * ch + 1, :, :3] = 0.56
    for c in range(1, cols):
        mosaic[:, c * cw - 1 : c * cw + 1, :3] = 0.56

    # Flip back to Blender bottom-up image coordinate convention before saving
    _save_png(np.flipud(mosaic), PREVIEW_PATH, colorspace="sRGB", alpha=False)
    print(f"[WORLD ITEMS] Saved 4x3 contact sheet -> {PREVIEW_PATH}")


def main():
    t0 = time.time()
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="ZSE World Loot & Items Blender 5.0 Builder")
    parser.add_argument("--only", nargs="*", default=None, help="Item short names to rebuild (e.g. Med_Antidote CannedFood)")
    parser.add_argument("--skip-preview", action="store_true", help="Skip rendering Docs/Art/Items/preview_world_items.png")
    args = parser.parse_args(argv)

    os.makedirs(MODELS_DIR, exist_ok=True)
    os.makedirs(TEX_DIR, exist_ok=True)

    selected = ITEM_BUILDERS
    if args.only:
        want = set(args.only)
        selected = [(n, fn) for (n, fn) in ITEM_BUILDERS if n in want]
        if not selected:
            raise ValueError(f"No matching items for --only {args.only}. Valid: {[n for n, _ in ITEM_BUILDERS]}")

    summary = []
    for name, builder_fn in selected:
        bc.clear_scene()
        parts = builder_fn()
        obj, tris, dims = _join_and_normalize(parts, f"Item_{name}")
        if tris < MIN_TRIS or tris > MAX_TRIS:
            raise RuntimeError(f"Item_{name} tri count {tris} outside budget [{MIN_TRIS}, {MAX_TRIS}]")

        base_p, norm_p, mask_p, tstats = _bake_item_textures(obj, name)
        # Drop temporary AuthorUV after baking so exported FBX carries ONLY canonical UVMap
        auv = obj.data.uv_layers.get("AuthorUV")
        if auv is not None:
            obj.data.uv_layers.remove(auv)
        fbx_path = os.path.join(MODELS_DIR, f"Item_{name}.fbx")
        _export_fbx(obj, fbx_path)
        summary.append((name, tris, dims, tstats, fbx_path))
        print(
            f"[WORLD ITEMS] Item_{name}: tris={tris} dims=({dims[0]:.3f},{dims[1]:.3f},{dims[2]:.3f})m "
            f"base_mean={tstats['base_mean']:.3f} std={tstats['base_std']:.3f} "
            f"met_max={tstats['met_max']:.2f} ao_min={tstats['ao_min']:.2f} "
            f"sm=[{tstats['sm_min']:.2f},{tstats['sm_max']:.2f}]"
        )

    if not args.skip_preview:
        all_names = [n for n, _ in ITEM_BUILDERS]
        render_contact_sheet(all_names, samples=20)

    print(f"[WORLD ITEMS] Completed {len(summary)} item(s) in {time.time() - t0:.1f}s")


if __name__ == "__main__":
    main()
