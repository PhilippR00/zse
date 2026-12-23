"""
ZSE Character-Pipeline v2 Phase 2 Module: 4 Distinct Raider Roles
(Scout, Breacher, Marksman, Leader) — Export-Free Assembly & Cycles UV-PBR Baker.

Implements the 3-Pillar Character Pipeline on Blender 5.0 + MPFB 2.0.18 CC0:
  - Pillar 1: Official MPFB2 CC0 .mhclo clothing, boots, gloves, hair & half-mask
              with automatic delete_group body-masking (ALWAYS before
              remove_helper_geometry) and ZERO face decimation.
  - Pillar 2: Curated CC0 gear + precision tactical armor assemblies:
              * Scout: OGA ArmyCap (seated snug) + half-mask/neck gaiter + H-rig + rear pouch
              * Breacher: sealed fitted hood + crisp FM12-style tactical gas mask with
                mathematically dead-center convex smoked lenses + contoured MOLLE plate
                carrier with 6 red/brass 12G shells + oval tactical knee pads
              * Marksman: extended mid-thigh weather parka + storm placket + bellows pockets
                + OGA ArmyCap with protruding brow goggles + woven neck scarf + slim 7.62
                field rig + Survival Backpack + bedroll
              * Leader (1.88m): modern high-cut ACH/FAST ballistic helmet with contoured
                Quarantine-Amber band, NVG shroud, side rails & right-rail flashlight +
                sealed balaclava exposing eyes + heavy MOLLE plate carrier with radio/whip
                antenna & deltoid pauldrons with yellow stripes + drop-leg holster +
                Detailed Backpack + bedroll
  - Pillar 3: Clean mixamo_unity 64-bone rest A-pose skeleton (facing -Y -> Unity +Z)
              with zero animations, Weapon-Pipeline-v2 Anchor_Hand_R, MuzzleAnchor
              (+ WeaponTipAnchor for Breacher), and real 3D tactical flashlights +
              straight-forward (-Y) Anchor_Flashlight.
  - Compact VRAM-budget Cycles UV-PBR Baking (1024px Albedo + 512px AO, 512px Cap,
    shared existing Normal/MS maps, zero duplicate plaster normals, pure bpy + numpy).

Strictly export-free: contains zero export calls and zero model-extension literals
so build_characters_rigged.py remains the sole model owner.
"""

import argparse
import math
import os
import sys
import tempfile
import zipfile

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

_HERE = os.path.dirname(os.path.abspath(__file__))
if _HERE not in sys.path:
    sys.path.insert(0, _HERE)

import char_v2_pipeline as v2
from char_skin_baker import remove_helper_geometry


CC0_GEAR_DIR = v2.CC0_GEAR_DIR


# ---------------------------------------------------------------------------
# Role Macro Profiles (Distinct Silhouettes & Proportions)
# ---------------------------------------------------------------------------

def get_raider_scout_macro():
    return {
        "gender": 1.0, "age": 0.44, "muscle": 0.56, "weight": 0.30,
        "proportions": 0.48, "height": 0.50, "cupsize": 0.5, "firmness": 0.5,
        "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
    }


def get_raider_breacher_macro():
    return {
        "gender": 1.0, "age": 0.56, "muscle": 0.82, "weight": 0.64,
        "proportions": 0.58, "height": 0.56, "cupsize": 0.5, "firmness": 0.5,
        "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
    }


def get_raider_marksman_macro():
    return {
        "gender": 1.0, "age": 0.58, "muscle": 0.58, "weight": 0.32,
        "proportions": 0.52, "height": 0.64, "cupsize": 0.5, "firmness": 0.5,
        "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
    }


def get_raider_leader_macro():
    return {
        "gender": 1.0, "age": 0.60, "muscle": 0.88, "weight": 0.72,
        "proportions": 0.62, "height": 0.72, "cupsize": 0.5, "firmness": 0.5,
        "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
    }


# ---------------------------------------------------------------------------
# Shared Geometry, UV & Compact Texture Baking Helpers (Zero PIL!)
# ---------------------------------------------------------------------------

def _count_tris(obj):
    if obj is None or obj.type != "MESH":
        return 0
    return sum(max(1, len(p.vertices) - 2) for p in obj.data.polygons)


def _smart_uv_project(obj, angle_deg=64.0, margin=0.025):
    for uv in list(obj.data.uv_layers):
        obj.data.uv_layers.remove(uv)
    obj.data.uv_layers.new(name="UVMap")
    obj.data.uv_layers.active_index = 0
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(angle_deg),
        island_margin=margin,
        area_weight=0.0,
    )
    bpy.ops.object.mode_set(mode="OBJECT")


def _decimate_clean(bcr_mod, obj, ratio):
    if ratio >= 0.99:
        return
    for m in list(obj.modifiers):
        obj.modifiers.remove(m)
    obj.parent = None
    bcr_mod.decimate_mesh(obj, ratio=ratio)
    bcr_mod.set_smooth(obj, True)
    v2.ensure_canonical_uvmap(obj)


def _weld_and_smooth(bcr_mod, obj, dist=0.001):
    """Welds split glTF triangle vertices so smooth shading works crisply (zero faceted packs!)."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=dist)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    bcr_mod.set_smooth(obj, True)


def _bevel_box(bcr, name, size, loc=(0, 0, 0), rot=(0, 0, 0), bevel=0.005, segments=1, mat=None, uv_scale=3.2):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(
            bm, geom=list(bm.edges), offset=bevel, segments=segments,
            profile=0.5, affect="EDGES", clamp_overlap=True,
        )
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bcr.set_smooth(obj, True)
    bcr.apply_triplanar_uv(obj, uv_scale)
    if mat:
        bcr.assign_mat(obj, mat)
    return obj


def _make_cylinder(bcr, name, radius1, radius2, depth, segments=14, loc=(0, 0, 0), rot=(0, 0, 0), mat=None, uv_scale=6.0):
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segments,
        radius1=radius1, radius2=radius2, depth=depth,
    )
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bcr.set_smooth(obj, True)
    bcr.apply_triplanar_uv(obj, uv_scale)
    if mat:
        bcr.assign_mat(obj, mat)
    return obj


def _push_outside_mesh(obj, ref_obj, center_pt, clearance=0.008, passes=2):
    """Pushes every vertex AND face centroid of obj strictly outside ref_obj along outward normal."""
    for _ in range(passes):
        for v in obj.data.vertices:
            hit, loc, nrm, _ = ref_obj.closest_point_on_mesh(v.co)
            if hit:
                out_d = v.co - Vector((center_pt.x, center_pt.y, v.co.z))
                if out_d.length < 1e-4:
                    out_d = v.co - center_pt
                if out_d.length > 1e-4 and nrm.dot(out_d) < 0.0:
                    nrm = -nrm
                if (v.co - loc).dot(nrm) < clearance:
                    v.co = loc + nrm * clearance
        for poly in obj.data.polygons:
            mc = sum((obj.data.vertices[vi].co for vi in poly.vertices), Vector((0.0, 0.0, 0.0))) / float(len(poly.vertices))
            hit, loc, nrm, _ = ref_obj.closest_point_on_mesh(mc)
            if hit:
                out_d = mc - Vector((center_pt.x, center_pt.y, mc.z))
                if out_d.length < 1e-4:
                    out_d = mc - center_pt
                if out_d.length > 1e-4 and nrm.dot(out_d) < 0.0:
                    nrm = -nrm
                gap = (mc - loc).dot(nrm)
                if gap < clearance:
                    push = nrm * (clearance + 0.001 - gap)
                    for vi in poly.vertices:
                        obj.data.vertices[vi].co += push
    obj.data.update()


def _bake_role_tex_set(
    target_obj,
    tex_dir,
    out_prefix,
    base_rgb,
    mh_ao_path=None,
    weave_tex_path=None,
    alb_size=1024,
    ao_size=512,
    samples=16,
    grime_strength=0.28,
    edge_wear=0.16,
    weave_strength=0.34,
):
    ao_path = os.path.join(tex_dir, f"{out_prefix}_AO.png")
    v2._bake_single_mesh_ao(target_obj, ao_path, size=ao_size, samples=samples)

    ao_small = v2._load_rgba_array(ao_path, ao_size)[:, :, 0]
    if mh_ao_path and os.path.exists(mh_ao_path):
        mh_small = v2._load_rgba_array(mh_ao_path, ao_size)[:, :, 0]
        ao_small = np.clip(ao_small * 0.60 + mh_small * 0.40, 0.16, 1.0)
    else:
        ao_small = np.clip(ao_small, 0.22, 1.0)

    ao_out_rgba = np.ones((ao_size, ao_size, 4), dtype=np.float32)
    ao_out_rgba[:, :, 0] = ao_small
    ao_out_rgba[:, :, 1] = ao_small
    ao_out_rgba[:, :, 2] = ao_small
    v2._save_rgba_array(ao_out_rgba, ao_path, colorspace="Non-Color", alpha=False)

    ao_arr = v2._load_rgba_array(ao_path, alb_size)[:, :, 0] if alb_size != ao_size else ao_small

    if weave_tex_path and os.path.exists(weave_tex_path):
        tile_sz = max(64, alb_size // 2)
        w_tile = v2._load_rgba_array(weave_tex_path, tile_sz)[:, :, 0]
        reps = alb_size // tile_sz
        w_arr = np.tile(w_tile, (reps, reps))[:alb_size, :alb_size]
        w_med = float(np.median(w_arr))
        w_norm = np.clip(w_arr / max(0.08, w_med), 0.68, 1.32)
        w_mod = (1.0 - weave_strength) + weave_strength * w_norm
    else:
        w_mod = np.ones((alb_size, alb_size), dtype=np.float32)

    # Subtle large-scale weathering variation (organic dirt/fading breakup!)
    yy, xx = np.mgrid[0:alb_size, 0:alb_size].astype(np.float32) / float(alb_size)
    macro = (
        0.5
        + 0.24 * np.sin(xx * 2.0 * math.pi * 2.0 + 0.4) * np.cos(yy * 2.0 * math.pi * 2.0 + 1.1)
        + 0.16 * np.sin((xx + yy) * 2.0 * math.pi * 5.0 + 0.7)
    )
    w_mod = w_mod * (0.90 + 0.20 * macro)

    cavity = np.clip((0.86 - ao_arr) / 0.64, 0.0, 1.0)
    high_blur = v2._box_blur_2d(ao_arr, radius=4)
    convex = np.clip((ao_arr - high_blur) * 4.5, 0.0, 1.0)

    alb = np.ones((alb_size, alb_size, 4), dtype=np.float32)
    grime_rgb = (0.042, 0.034, 0.024)
    wear_rgb = (
        min(1.0, base_rgb[0] * 1.42 + 0.016),
        min(1.0, base_rgb[1] * 1.38 + 0.014),
        min(1.0, base_rgb[2] * 1.32 + 0.010),
    )
    for c in range(3):
        col = base_rgb[c] * w_mod
        col = col * (0.70 + 0.30 * ao_arr)
        col = col * (1.0 - cavity * grime_strength) + grime_rgb[c] * (cavity * grime_strength)
        col = col * (1.0 - convex * edge_wear) + wear_rgb[c] * (convex * edge_wear)
        alb[:, :, c] = np.clip(col, 0.0, 1.0)

    alb_path = os.path.join(tex_dir, f"{out_prefix}_Albedo.png")
    v2._save_rgba_array(alb, alb_path, colorspace="sRGB", alpha=False)
    print(f"[RAIDER PBR] {out_prefix}: Albedo={alb_size}px, AO={ao_size}px")


def _make_role_material(bcr, name, tex_dir, tex_prefix, shared_normal_name=None, normal_strength=0.72, metallic=0.0, roughness=0.82):
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat
    mat = bpy.data.materials.new(name=name)
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness

    tc = nt.nodes.new("ShaderNodeTexCoord")
    alb_img = bcr.load_image_cached(os.path.join(tex_dir, f"{tex_prefix}_Albedo.png"), "sRGB")
    ao_img = bcr.load_image_cached(os.path.join(tex_dir, f"{tex_prefix}_AO.png"), "Non-Color")

    color_out = None
    if alb_img is not None:
        ta = nt.nodes.new("ShaderNodeTexImage")
        ta.image = alb_img
        nt.links.new(tc.outputs["UV"], ta.inputs["Vector"])
        color_out = ta.outputs["Color"]

    if color_out is not None and ao_img is not None:
        tao = nt.nodes.new("ShaderNodeTexImage")
        tao.image = ao_img
        nt.links.new(tc.outputs["UV"], tao.inputs["Vector"])
        mul = nt.nodes.new("ShaderNodeMix")
        mul.data_type = "RGBA"
        mul.blend_type = "MULTIPLY"
        mul.inputs["Factor"].default_value = 0.52
        nt.links.new(color_out, mul.inputs["A"])
        nt.links.new(tao.outputs["Color"], mul.inputs["B"])
        color_out = mul.outputs["Result"]

    if color_out is not None:
        nt.links.new(color_out, bsdf.inputs["Base Color"])

    if shared_normal_name and normal_strength > 0.0:
        n_img = bcr.load_image_cached(os.path.join(tex_dir, shared_normal_name), "Non-Color")
        if n_img is not None:
            tn = nt.nodes.new("ShaderNodeTexImage")
            tn.image = n_img
            nt.links.new(tc.outputs["UV"], tn.inputs["Vector"])
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nm.inputs["Strength"].default_value = normal_strength
            nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
            nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def _get_shared_materials(bcr, tex_dir):
    mat_skin = bcr.get_or_create_char_material(
        "Mat_Char_Raider_Skin", tex_dir, "T_Char_Raider_Skin",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.68, normal_strength=0.55, uv_scale=(1.0, 1.0),
    )
    mat_eye = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_Eye", tex_dir, "T_Char_Eye_Viktor",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.08, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    mat_hair = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_Hair", tex_dir, "T_Char_Viktor_Hair",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.78, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    if mat_hair.node_tree:
        bsdf_h = mat_hair.node_tree.nodes.get("Principled BSDF")
        tex_h = next((n for n in mat_hair.node_tree.nodes if n.type == "TEX_IMAGE"), None)
        if bsdf_h and tex_h:
            mat_hair.node_tree.links.new(tex_h.outputs["Alpha"], bsdf_h.inputs["Alpha"])

    mat_mask = bcr.get_or_create_char_material(
        "Mat_Char_Raider_Mask", tex_dir, "T_Char_Raider_Firearm_Mask",
        base_tint=(0.76, 0.78, 0.64, 1.0), metallic=0.0, roughness=0.90, normal_strength=0.65, uv_scale=(1.0, 1.0),
    )
    # Use clean tileable Cordura for rubber gasmask/balaclava so NO random UV blotches show!
    mat_bandana = bcr.get_or_create_char_material(
        "Mat_Char_Raider_Bandana", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.11, 0.12, 0.13, 1.0), metallic=0.04, roughness=0.62, normal_strength=0.32, uv_scale=(3.5, 3.5),
    )
    mat_visor = bcr.get_or_create_char_material(
        "Mat_Char_Raider_Visor", None, None,
        base_tint=(0.025, 0.032, 0.045, 1.0), metallic=0.45, roughness=0.05,
    )
    mat_collar = bcr.get_or_create_char_material(
        "Mat_Char_Raider_Collar", tex_dir, "T_Char_KnitWool_Charcoal",
        base_tint=(0.24, 0.17, 0.11, 1.0), metallic=0.0, roughness=0.92, normal_strength=0.80, uv_scale=(3.2, 3.2),
    )
    mat_hood = bcr.get_or_create_char_material(
        "Mat_Char_Raider_Melee_Hood", tex_dir, "T_Char_RipstopCargo_Slate",
        base_tint=(0.10, 0.12, 0.145, 1.0), metallic=0.0, roughness=0.86, normal_strength=0.72, uv_scale=(2.8, 2.8),
    )
    mat_rig = bcr.get_or_create_char_material(
        "Mat_Char_Raider_Rig", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.19, 0.21, 0.22, 1.0), metallic=0.04, roughness=0.78, normal_strength=0.72, uv_scale=(3.2, 3.2),
    )
    mat_boot = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_BootLeather", tex_dir, "T_Char_WornLeather_Rust",
        base_tint=(0.20, 0.16, 0.12, 1.0), metallic=0.02, roughness=0.68, normal_strength=0.65, uv_scale=(2.6, 2.6),
    )
    mat_pack_leather = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_PackLeather", tex_dir, "T_Char_WornLeather_Rust",
        base_tint=(0.22, 0.17, 0.12, 1.0), metallic=0.02, roughness=0.78, normal_strength=0.66, uv_scale=(2.8, 2.8),
    )
    mat_metal = bcr.get_or_create_char_material(
        "Mat_Char_Gunmetal", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.26, 0.29, 0.31, 1.0), metallic=0.84, roughness=0.32, normal_strength=0.22, uv_scale=(3.0, 3.0),
    )
    mat_brass = bcr.get_or_create_char_material(
        "Mat_Char_BrassAmber", None, None,
        base_tint=(0.64, 0.44, 0.14, 1.0), metallic=0.80, roughness=0.30,
    )
    mat_amber = bcr.get_or_create_char_material(
        "Mat_Char_QuarantineAmber", tex_dir, "T_Char_WaxedCanvas_Olive",
        base_tint=(0.98, 0.56, 0.06, 1.0), metallic=0.0, roughness=0.66, normal_strength=0.38, uv_scale=(2.4, 2.4),
    )
    mat_red = bcr.get_or_create_char_material(
        "Mat_Char_CrowbarRed", None, None,
        base_tint=(0.50, 0.07, 0.06, 1.0), metallic=0.14, roughness=0.46,
    )
    mat_lamp = bcr.get_or_create_char_material(
        "Mat_Char_LampEmissive", None, None,
        base_tint=(1.0, 0.95, 0.80, 1.0), metallic=0.0, roughness=0.15, emission=(1.0, 0.90, 0.68, 1.0),
    )
    return {
        "skin": mat_skin, "eye": mat_eye, "hair": mat_hair, "mask": mat_mask,
        "bandana": mat_bandana, "visor": mat_visor, "collar": mat_collar, "hood": mat_hood,
        "rig": mat_rig, "boot": mat_boot, "pack_leather": mat_pack_leather, "metal": mat_metal,
        "brass": mat_brass, "amber": mat_amber, "red": mat_red, "lamp": mat_lamp,
    }


def _swap_mat(obj, old_m, new_m):
    for i, m in enumerate(obj.data.materials):
        if m == old_m:
            obj.data.materials[i] = new_m


# ---------------------------------------------------------------------------
# Head, Hair, Sealed Neck Wrap / Balaclava & Garment Preparation
# ---------------------------------------------------------------------------

def _trim_glove_cuffs(gloves_obj, rig, forearm_offset=0.012):
    bm = bmesh.new()
    bm.from_mesh(gloves_obj.data)
    del_faces = []
    for side_prefix in ("Left", "Right"):
        w_b = rig.data.bones[f"mixamorig:{side_prefix}Hand"]
        fa_b = rig.data.bones[f"mixamorig:{side_prefix}ForeArm"]
        wrist_p = Vector(w_b.head_local)
        up_arm = (Vector(fa_b.head_local) - wrist_p).normalized()
        for f in bm.faces:
            c = f.calc_center_median()
            if (c - wrist_p).length < 0.14 and (c - wrist_p).dot(up_arm) > forearm_offset:
                del_faces.append(f)
    if del_faces:
        bmesh.ops.delete(bm, geom=list(set(del_faces)), context="FACES")
        orphan = [v for v in bm.verts if len(v.link_faces) == 0]
        if orphan:
            bmesh.ops.delete(bm, geom=orphan, context="VERTS")
    bm.to_mesh(gloves_obj.data)
    bm.free()
    gloves_obj.data.update()


def _trim_occluded_head_faces(head_obj, rig, mode="cap_mask", collar_offset=-0.032):
    """Removes ONLY completely hidden crown/mouth faces. 0% decimation on visible face!"""
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    neck_b = Vector(rig.data.bones["mixamorig:Neck"].head_local)

    bm = bmesh.new()
    bm.from_mesh(head_obj.data)
    bm.verts.ensure_lookup_table()
    dvert_layer = bm.verts.layers.deform.active

    scalp_idx = head_obj.vertex_groups["scalp"].index if "scalp" in head_obj.vertex_groups else -1
    mouth_vgroups = {
        head_obj.vertex_groups[n].index
        for n in ("joint-tongue-1", "joint-tongue-2", "joint-tongue-3", "joint-tongue-4")
        if n in head_obj.vertex_groups
    }

    to_del = []
    for f in bm.faces:
        c = f.calc_center_median()
        if c.z < neck_b.z + collar_offset:
            to_del.append(f)
            continue
        if dvert_layer is not None and mouth_vgroups:
            if any(any(idx in v[dvert_layer] and v[dvert_layer][idx] > 0.2 for idx in mouth_vgroups) for v in f.verts):
                to_del.append(f)
                continue
        if c.y > eye_l.y - 0.008 and c.y < eye_l.y + 0.048 and c.z < eye_l.z - 0.015 and c.z > eye_l.z - 0.055 and abs(c.x) < 0.036:
            to_del.append(f)
            continue

        if mode == "gasmask_hood":
            # Fully sealed behind hood + FM12 gas mask; cull hidden scalp/back/face interior
            if c.z > eye_l.z + 0.032 or c.z < neck_b.z + 0.020:
                to_del.append(f)
            elif c.y > eye_l.y + 0.015 or (c.z < eye_l.z - 0.010 and abs(c.x) < 0.068):
                to_del.append(f)
        elif mode == "balaclava_helmet":
            # Keep full brow/temples/ears closed inside helmet; cull only hidden upper crown & lower chin
            if c.z > eye_l.z + 0.068 or c.z < eye_l.z - 0.048:
                to_del.append(f)
        else:
            # Keep 100% of visible forehead, face & ears under cap; cull only hidden top crown
            if c.z > eye_l.z + 0.062 and c.y > eye_l.y - 0.032:
                to_del.append(f)
            elif dvert_layer is not None and scalp_idx >= 0 and c.z > eye_l.z + 0.068:
                if all(scalp_idx in v[dvert_layer] and v[dvert_layer][scalp_idx] > 0.65 for v in f.verts):
                    to_del.append(f)

    if to_del:
        bmesh.ops.delete(bm, geom=list(set(to_del)), context="FACES")
        orphan = [v for v in bm.verts if len(v.link_faces) == 0]
        if orphan:
            bmesh.ops.delete(bm, geom=orphan, context="VERTS")
    bm.to_mesh(head_obj.data)
    bm.free()
    head_obj.data.update()


def _build_eyes_compact(rig, mat_eye):
    parts = []
    for side, bname in (("L", "mixamorig:LeftEye"), ("R", "mixamorig:RightEye")):
        bone = rig.data.bones[bname]
        center = Vector(bone.head_local)
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=0.0124)
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "X"), verts=bm.verts)
        uv_layer = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
        for f in bm.faces:
            for l in f.loops:
                p = l.vert.co
                if p.y <= 0.001:
                    u = 0.5 + (p.x / 0.0124) * 0.48
                    v = 0.5 + (p.z / 0.0124) * 0.48
                else:
                    u, v = 0.05, 0.05
                l[uv_layer].uv = (u, v)
        bmesh.ops.translate(bm, vec=center + Vector((0.0, -0.0032, 0.0)), verts=bm.verts)
        mesh = bpy.data.meshes.new(f"Eye_{side}_Mesh")
        bm.to_mesh(mesh)
        bm.free()
        eye_obj = bpy.data.objects.new(f"Eye_{side}", mesh)
        bpy.context.collection.objects.link(eye_obj)
        for p in eye_obj.data.polygons:
            p.use_smooth = True
        eye_obj.data.materials.clear()
        eye_obj.data.materials.append(mat_eye)
        vg = eye_obj.vertex_groups.new(name=bname)
        vg.add([v.index for v in eye_obj.data.vertices], 1.0, "REPLACE")
        parts.append(eye_obj)
    return parts


def _prepare_hair_for_cap(hair_obj, rig, hair_dir, tex_dir):
    if not os.path.exists(os.path.join(tex_dir, "T_Char_Viktor_Hair_Albedo.png")):
        v2.prepare_viktor_hair_texture(hair_dir, tex_dir)
    for m in list(hair_obj.modifiers):
        hair_obj.modifiers.remove(m)
    hair_obj.parent = None
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    head_center = Vector((0.0, eye_l.y + 0.085, eye_l.z + 0.015))
    # Keep nape & side hair fuller so zero bald gap shows below cap rim; only tuck crown strands inside cap!
    bm = bmesh.new()
    bm.from_mesh(hair_obj.data)
    del_f = [f for f in bm.faces if f.calc_center_median().z > eye_l.z + 0.058]
    if del_f:
        bmesh.ops.delete(bm, geom=del_f, context="FACES")
        orph = [v for v in bm.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm, geom=orph, context="VERTS")
    bm.to_mesh(hair_obj.data)
    bm.free()
    for v in hair_obj.data.vertices:
        if v.co.z > eye_l.z + 0.022:
            to_c = head_center - v.co
            if to_c.length > 0.02:
                v.co = v.co + to_c.normalized() * 0.011
    hair_obj.data.update()
    return hair_obj


def _split_top_and_pants_suit(suit_obj, top_name="Raider_Top", pants_name="Raider_Pants"):
    for m in list(suit_obj.modifiers):
        suit_obj.modifiers.remove(m)
    suit_obj.parent = None
    bm = bmesh.new()
    bm.from_mesh(suit_obj.data)
    bm.verts.ensure_lookup_table()
    visited = set()
    islands = []
    for v in bm.verts:
        if v.index in visited:
            continue
        stack = [v]
        comp = set()
        visited.add(v.index)
        while stack:
            cur = stack.pop()
            comp.add(cur.index)
            for e in cur.link_edges:
                ov = e.other_vert(cur)
                if ov.index not in visited:
                    visited.add(ov.index)
                    stack.append(ov)
        zs = [bm.verts[i].co.z for i in comp]
        islands.append((comp, min(zs), max(zs), len(comp)))
    bm.free()
    pants_vidxs, top_vidxs = set(), set()
    for comp, zmin, _zmax, _cnt in islands:
        if zmin < 0.45:
            pants_vidxs |= comp
        else:
            top_vidxs |= comp

    def make_subset(v_keep, obj_name):
        new_data = suit_obj.data.copy()
        new_data.name = obj_name + "_Mesh"
        o = bpy.data.objects.new(obj_name, new_data)
        bpy.context.collection.objects.link(o)
        for vg in suit_obj.vertex_groups:
            if vg.name not in o.vertex_groups:
                o.vertex_groups.new(name=vg.name)
        b = bmesh.new()
        b.from_mesh(o.data)
        b.verts.ensure_lookup_table()
        del_v = [v for v in b.verts if v.index not in v_keep]
        if del_v:
            bmesh.ops.delete(b, geom=del_v, context="VERTS")
        b.to_mesh(o.data)
        b.free()
        o.data.update()
        v2.ensure_canonical_uvmap(o)
        for p in o.data.polygons:
            p.use_smooth = True
        return o

    top_obj = make_subset(top_vidxs, top_name)
    pants_obj = make_subset(pants_vidxs, pants_name)
    bpy.data.objects.remove(suit_obj, do_unlink=True)
    return top_obj, pants_obj


def _drape_top_over_pants_waist(top_obj, pants_obj, flare_z=1.06, flare_amt=0.015):
    p_pts = [v.co for v in pants_obj.data.vertices if v.co.z >= 0.88]
    if not p_pts:
        return
    cy = 0.5 * (min(p.y for p in p_pts) + max(p.y for p in p_pts))
    for v in pants_obj.data.vertices:
        if v.co.z >= 0.90:
            t = min(1.0, (v.co.z - 0.90) / 0.08)
            rad = Vector((v.co.x, v.co.y - cy, 0.0))
            if rad.length > 0.02:
                v.co.x -= rad.normalized().x * 0.016 * t
                v.co.y -= rad.normalized().y * 0.016 * t
    pants_obj.data.update()
    for v in top_obj.data.vertices:
        if v.co.z <= flare_z and abs(v.co.x) < 0.25:
            t = max(0.0, min(1.0, (flare_z - v.co.z) / 0.13))
            rad = Vector((v.co.x, v.co.y - cy, 0.0))
            if rad.length > 0.02:
                v.co.x += rad.normalized().x * flare_amt * t
                v.co.y += rad.normalized().y * flare_amt * t
    top_obj.data.update()


def _extend_marksman_parka_skirt(bcr, jacket_obj, pants_obj, rig):
    thigh_l = Vector(rig.data.bones["mixamorig:LeftUpLeg"].head_local)
    hem_pts = [v.co for v in jacket_obj.data.vertices if v.co.z < thigh_l.z + 0.10 and abs(v.co.x) < 0.25]
    if not hem_pts:
        return None
    z_top = max(thigh_l.z + 0.048, min(p.z for p in hem_pts) + 0.032)
    z_bot = thigh_l.z - 0.220
    cy_body = 0.5 * (min(p.y for p in hem_pts) + max(p.y for p in hem_pts))

    n_seg = 18
    n_rings = 5
    rings = []
    for ir in range(n_rings):
        t = ir / float(n_rings - 1)
        z = z_top * (1.0 - t) + z_bot * t
        row = []
        for i in range(n_seg):
            az = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(az), math.sin(az)
            z_local = z
            if sa > 0.88 and t > 0.55:
                z_local += 0.052 * ((sa - 0.88) / 0.12) * ((t - 0.55) / 0.45)
            origin = Vector((0.0, cy_body, z_local))
            d_xy = Vector((ca, sa, 0.0))
            hit_p, loc_p, _, _ = pants_obj.ray_cast(origin + d_xy * 0.36, -d_xy)
            hit_j, loc_j, _, _ = jacket_obj.ray_cast(origin + d_xy * 0.36, -d_xy)
            rx_base = 0.196 + 0.025 * t
            ry_base = 0.130 + 0.024 * t
            p_hull = Vector((ca * rx_base, cy_body + sa * ry_base, z_local))
            if hit_p:
                r_p = math.hypot(loc_p.x, loc_p.y - cy_body) + 0.015 + 0.008 * t
                if r_p > math.hypot(p_hull.x, p_hull.y - cy_body):
                    p_hull = Vector((ca * r_p, cy_body + sa * r_p, z_local))
            if ir <= 1 and hit_j and abs(loc_j.x) < 0.24:
                r_j = math.hypot(loc_j.x, loc_j.y - cy_body) + 0.003
                p_hull = Vector((ca * r_j, cy_body + sa * r_j, z_local))
            wave = 0.004 * math.sin(az * 6.0) * (t * t)
            row.append(Vector((p_hull.x + ca * wave, p_hull.y + sa * wave, p_hull.z)))
        rings.append(row)

    bm = bmesh.new()
    vr = [[bm.verts.new(p) for p in r] for r in rings]
    for r_i in range(n_rings - 1):
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm.faces.new((vr[r_i][j], vr[r_i][jn], vr[r_i + 1][jn], vr[r_i + 1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("Marksman_ParkaSkirt_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    skirt = bpy.data.objects.new("Marksman_ParkaSkirt", mesh)
    bpy.context.collection.objects.link(skirt)
    bcr.add_solidify_rim(skirt, thickness=0.005, offset=1.0)
    bcr.smooth_mesh(skirt, iterations=2, factor=0.35)
    bcr.set_smooth(skirt, True)

    parts = [skirt]
    front_y_mid = min(v.co.y for v in skirt.data.vertices if abs(v.co.x) < 0.04)
    parts.append(_bevel_box(
        bcr, "ParkaPlacket", (0.048, 0.015, (z_top - z_bot) + 0.26),
        loc=(0.0, front_y_mid - 0.004, 0.5 * (z_top + z_bot) + 0.12),
        bevel=0.004, segments=1, uv_scale=3.2,
    ))
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        pk_z = 0.5 * (z_top + z_bot) + 0.008
        hit, loc, nrm, _ = skirt.ray_cast(Vector((sign * 0.122, -0.40, pk_z)), Vector((0.0, 1.0, 0.0)))
        if hit:
            yaw = math.atan2(nrm.x, -nrm.y)
            p_pos = loc + nrm * 0.004
            parts.append(_bevel_box(bcr, f"ParkaBellows_{side}", (0.112, 0.018, 0.130), loc=p_pos, rot=(0.0, 0.0, -yaw), bevel=0.005, segments=1, uv_scale=3.2))
            parts.append(_bevel_box(bcr, f"ParkaFlap_{side}", (0.118, 0.022, 0.032), loc=p_pos + Vector((0, -0.002, 0.055)), rot=(0.06, 0.0, -yaw), bevel=0.004, segments=1, uv_scale=3.2))
    return bcr.join_objects(parts, "Marksman_ParkaLower")


def _build_conformed_cargo_pockets(bcr, pants_base, rig):
    parts = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        ul = Vector(rig.data.bones[f"mixamorig:{'Left' if sign > 0 else 'Right'}UpLeg"].head_local)
        lg = Vector(rig.data.bones[f"mixamorig:{'Left' if sign > 0 else 'Right'}Leg"].head_local)
        mid_z = ul.z * 0.45 + lg.z * 0.55
        mid_x = ul.x * 0.45 + lg.x * 0.55
        mid_y = ul.y * 0.45 + lg.y * 0.55

        grid_v = []
        n_z, n_a = 3, 5
        for iz in range(n_z):
            z = mid_z + ((iz / float(n_z - 1)) * 2.0 - 1.0) * 0.062
            row = []
            for ia in range(n_a):
                ang = ((ia / float(n_a - 1)) * 2.0 - 1.0) * math.radians(30.0)
                ray_d = Vector((sign * math.cos(ang), math.sin(ang), 0.0)).normalized()
                c_pt = Vector((mid_x, mid_y, z))
                hit, loc, _, _ = pants_base.ray_cast(c_pt + ray_d * 0.24, -ray_d)
                row.append((loc + ray_d * 0.0005) if (hit and abs(loc.x - mid_x) < 0.14) else (c_pt + ray_d * 0.072))
            grid_v.append(row)
        bm = bmesh.new()
        vv = [[bm.verts.new(p) for p in r] for r in grid_v]
        for iz in range(n_z - 1):
            for ia in range(n_a - 1):
                bm.faces.new((vv[iz][ia], vv[iz][ia + 1], vv[iz + 1][ia + 1], vv[iz + 1][ia]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        mesh = bpy.data.meshes.new(f"CargoPocket_{side}_Mesh")
        bm.to_mesh(mesh)
        bm.free()
        pk = bpy.data.objects.new(f"CargoPocket_{side}", mesh)
        bpy.context.collection.objects.link(pk)
        bcr.add_solidify_rim(pk, thickness=0.011, offset=1.0)
        bcr.set_smooth(pk, True)
        bcr.apply_triplanar_uv(pk, 3.0)
        parts.append(pk)

        flap_v = []
        for iz in range(2):
            z = mid_z + 0.042 + iz * 0.025
            row = []
            for ia in range(n_a):
                ang = ((ia / float(n_a - 1)) * 2.0 - 1.0) * math.radians(32.0)
                ray_d = Vector((sign * math.cos(ang), math.sin(ang), 0.0)).normalized()
                c_pt = Vector((mid_x, mid_y, z))
                hit, loc, _, _ = pants_base.ray_cast(c_pt + ray_d * 0.24, -ray_d)
                row.append((loc + ray_d * 0.010) if (hit and abs(loc.x - mid_x) < 0.14) else (c_pt + ray_d * 0.082))
            flap_v.append(row)
        bm_f = bmesh.new()
        vf = [[bm_f.verts.new(p) for p in r] for r in flap_v]
        for ia in range(n_a - 1):
            bm_f.faces.new((vf[0][ia], vf[0][ia + 1], vf[1][ia + 1], vf[1][ia]))
        bmesh.ops.recalc_face_normals(bm_f, faces=bm_f.faces)
        mf = bpy.data.meshes.new(f"CargoFlap_{side}_Mesh")
        bm_f.to_mesh(mf)
        bm_f.free()
        fl = bpy.data.objects.new(f"CargoFlap_{side}", mf)
        bpy.context.collection.objects.link(fl)
        bcr.add_solidify_rim(fl, thickness=0.005, offset=1.0)
        bcr.set_smooth(fl, True)
        bcr.apply_triplanar_uv(fl, 3.0)
        parts.append(fl)
    return parts


def _build_raider_knee_pads(bcr, pants_obj, rig, mat_rubber):
    """Anatomical rounded-hex tactical knee shells + snug rear elastic straps."""
    parts = []
    for side in ("Left", "Right"):
        knee_p = Vector(rig.data.bones[f"mixamorig:{side}Leg"].head_local)
        kp_rings = []
        n_z, n_u = 4, 7
        for iz in range(n_z):
            fz = (iz / float(n_z - 1)) * 2.0 - 1.0  # -1..+1
            dz = fz * 0.056
            # Taper width toward top & bottom for rounded tactical oval-hex silhouette!
            width_t = math.sqrt(max(0.28, 1.0 - 0.58 * (fz * fz)))
            row = []
            for k in range(n_u):
                fu = (k / float(n_u - 1)) * 2.0 - 1.0
                ang = fu * math.radians(60.0) * width_t
                ray_d = Vector((math.sin(ang), -math.cos(ang), 0.0)).normalized()
                hit, loc, _, _ = pants_obj.ray_cast(knee_p + Vector((0.0, 0.0, dz)) + ray_d * 0.24, -ray_d)
                bulge = 0.009 * (1.0 - 0.45 * fu * fu) * (1.0 - 0.40 * fz * fz)
                base_p = loc if (hit and math.hypot(loc.x - knee_p.x, loc.y - knee_p.y) < 0.11) else (knee_p + Vector((0.0, 0.0, dz)) + ray_d * 0.062)
                row.append(base_p + ray_d * (0.003 + bulge))
            kp_rings.append(row)
        bm_k = bmesh.new()
        vk = [[bm_k.verts.new(p) for p in r] for r in kp_rings]
        for r_i in range(n_z - 1):
            for j in range(n_u - 1):
                bm_k.faces.new((vk[r_i][j], vk[r_i][j + 1], vk[r_i + 1][j + 1], vk[r_i + 1][j]))
        bmesh.ops.recalc_face_normals(bm_k, faces=bm_k.faces)
        mk = bpy.data.meshes.new(f"KneePad_{side}_Mesh")
        bm_k.to_mesh(mk)
        bm_k.free()
        ok = bpy.data.objects.new(f"KneePad_{side}", mk)
        bpy.context.collection.objects.link(ok)
        bcr.add_solidify_rim(ok, thickness=0.010, offset=-1.0)
        bcr.smooth_mesh(ok, iterations=1, factor=0.35)
        bcr.set_smooth(ok, True)
        bcr.apply_triplanar_uv(ok, 4.2)
        bcr.assign_mat(ok, mat_rubber)
        parts.append(ok)

        for sz in (-0.032, 0.032):
            st_pts = []
            for s in range(14):
                az = 2.0 * math.pi * s / 14.0
                rd = Vector((math.cos(az), math.sin(az), 0.0)).normalized()
                hit, loc, _, _ = pants_obj.ray_cast(knee_p + Vector((0.0, 0.0, sz)) + rd * 0.11, -rd)
                if hit and math.hypot(loc.x - knee_p.x, loc.y - knee_p.y) < 0.095:
                    st_pts.append(loc + rd * 0.0025)
                else:
                    st_pts.append(knee_p + Vector((0.0, 0.0, sz)) + rd * 0.064)
            st_rings = []
            for p in st_pts:
                rn = (p - Vector((knee_p.x, knee_p.y, p.z))).normalized()
                un = Vector((0.0, 0.0, 1.0))
                st_rings.append([
                    p - rn * 0.002 - un * 0.0075,
                    p + rn * 0.003 - un * 0.0075,
                    p + rn * 0.003 + un * 0.0075,
                    p - rn * 0.002 + un * 0.0075,
                ])
            st_rings.append(list(st_rings[0]))
            parts.append(bcr.make_lofted_tube(f"KneeStrap_{side}_{sz:.2f}", st_rings, closed_ends=False, mat=mat_rubber, uv_scale=4.0))
    return parts


def _build_raider_armband(bcr, jacket_obj, rig, mat_amber, side_prefix="Left", lerp_t=0.40, half_w=0.036, name="L3_RaiderArmband"):
    """Seamless 360-degree weathered yellow armband with zero sleeve poke-through."""
    arm_b = rig.data.bones[f"mixamorig:{side_prefix}Arm"]
    p_band = Vector(arm_b.head_local).lerp(Vector(arm_b.tail_local), lerp_t)
    axis = (Vector(arm_b.tail_local) - Vector(arm_b.head_local)).normalized()
    u_dir = axis.cross(Vector((0.0, 0.0, 1.0))).normalized()
    v_dir = axis.cross(u_dir).normalized()
    b_rings = []
    for off in (-half_w, -half_w * 0.5, 0.0, half_w * 0.5, half_w):
        c = p_band + axis * off
        ring = []
        for i in range(18):
            a = 2.0 * math.pi * i / 18
            d = (u_dir * math.cos(a) + v_dir * math.sin(a)).normalized()
            hit, loc, _, _ = jacket_obj.ray_cast(c + d * 0.17, -d)
            if hit and (loc - c).length < 0.12:
                ring.append(loc + d * 0.0155)
            else:
                ring.append(c + d * 0.080)
        b_rings.append(ring)
    armband = bcr.make_lofted_tube(name, b_rings, closed_ends=False, mat=mat_amber, uv_scale=3.0)
    bcr.add_solidify_rim(armband, thickness=0.0055, offset=1.0)
    # Guaranteed radial clearance outside sleeve (ZERO poke-through!)
    for _p in range(2):
        for v in armband.data.vertices:
            proj = p_band + axis * (v.co - p_band).dot(axis)
            hit, loc, nrm, _ = jacket_obj.closest_point_on_mesh(v.co)
            if hit:
                rd = v.co - proj
                if rd.length > 1e-4 and nrm.dot(rd) < 0.0:
                    nrm = -nrm
                if (v.co - loc).dot(nrm) < 0.0125:
                    v.co = loc + nrm * 0.0125
    armband.data.update()
    bcr.set_smooth(armband, True)
    return armband


def _build_neck_wrap_or_balaclava(bcr, body_ref, jacket_obj, rig, mat_fabric, mode="scarf", name="L4_NeckWrap"):
    """
    Zero-skin-clipping neck gaiter / scarf / balaclava:
      - mode='scarf': thick woven scarf strictly BELOW chin (Marksman, shows full jaw/face!)
      - mode='gaiter': snug lower-neck wrap bridging collar into half-mask (Scout)
      - mode='balaclava': full head/neck seal stopping cleanly below eyelids (Leader eyes exposed!)
    """
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    neck_b = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= neck_b.z - 0.02 and abs(v.co.x) < 0.12]
    skull_cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts))
    center_y = skull_cy + 0.006

    z_bot = neck_b.z - 0.055
    if mode == "balaclava":
        z_top = eye_l.z - 0.017  # sits cleanly across nose bridge well below eyelids!
        n_rings = 14
        base_off = 0.0100
    elif mode == "gaiter":
        z_top = eye_l.z - 0.074  # tucks cleanly behind half-mask lower hem!
        n_rings = 6
        base_off = 0.0055
    else:  # 'scarf'
        z_top = neck_b.z + 0.022  # sits snugly BELOW chin (zero chin/lip clip!)
        n_rings = 6
        base_off = 0.0135

    n_seg = 24
    rings = []
    for ir in range(n_rings):
        t = ir / float(n_rings - 1)
        z = z_bot * (1.0 - t) + z_top * t
        ring = []
        for i in range(n_seg):
            az = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(az), math.sin(az)
            z_cur = z
            if mode == "scarf" and t > 0.65 and sa < -0.35:
                z_cur -= 0.014 * (-sa - 0.35) / 0.65 * ((t - 0.65) / 0.35)
            d = Vector((ca, sa, 0.0)).normalized()
            origin = Vector((0.0, center_y, z_cur))
            hit_b, loc_b, _, _ = body_ref.ray_cast(origin + d * 0.22, -d)
            p = loc_b if (hit_b and (loc_b - origin).length < 0.135) else (origin + Vector((ca * 0.068, sa * 0.072, 0.0)))
            off = base_off
            if mode == "scarf":
                off += 0.006 * math.sin(t * math.pi) + 0.003 * math.sin(t * math.pi * 3.0 + az) ** 2
            elif mode == "balaclava":
                off += 0.003 * (1.0 - t)
            ring.append(p + d * off)
        rings.append(ring)

    bm = bmesh.new()
    vr = [[bm.verts.new(p) for p in r] for r in rings]
    for r_i in range(n_rings - 1):
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm.faces.new((vr[r_i][j], vr[r_i][jn], vr[r_i + 1][jn], vr[r_i + 1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    bcr.add_solidify_rim(obj, thickness=0.005, offset=1.0)
    bcr.smooth_mesh(obj, iterations=2, factor=0.35)
    if mode == "balaclava":
        # Tuck upper side ear-edge ring smoothly inward (zero flaring wing points!)
        for v in obj.data.vertices:
            if v.co.z > z_top - 0.032 and v.co.y > eye_l.y - 0.030 and abs(v.co.x) > 0.062:
                v.co.x = math.copysign(0.060 + (abs(v.co.x) - 0.060) * 0.18, v.co.x)
        obj.data.update()
    _push_outside_mesh(obj, body_ref, Vector((0.0, center_y, neck_b.z)), clearance=0.0095 if mode == "balaclava" else (0.0055 if mode == "gaiter" else 0.0095), passes=2)
    bcr.set_smooth(obj, True)
    bcr.apply_cylindrical_uv(obj, center_xy=(0.0, center_y), scale_u=2.8, scale_v=3.2)
    bcr.assign_mat(obj, mat_fabric)
    return obj


# ---------------------------------------------------------------------------
# Headgear: Army Cap (+ Protruding Goggles), Sealed Hood + Crisp FM12 GasMask,
#           Modern High-Cut ACH/FAST Ballistic Helmet (+ Band, NVG, Rail Light)
# ---------------------------------------------------------------------------

def _build_cc0_army_cap(bcr, body_ref, rig, target_ratio=0.28, add_goggles=False, mat_visor=None, mat_rubber=None):
    """
    Imports curated CC0 OGA_ArmyCap_CC0.zip, lowers & widens snugly over forehead/ears
    (ZERO bald strip!), and optionally mounts crisp visible protective goggles protruding
    on the front crown above the visor brim.
    """
    zip_path = os.path.join(CC0_GEAR_DIR, "OGA_ArmyCap_CC0.zip")
    with tempfile.TemporaryDirectory() as td:
        with zipfile.ZipFile(zip_path) as zf:
            zf.extractall(td)
        before = set(bpy.data.objects)
        bpy.ops.wm.obj_import(filepath=os.path.join(td, "Army Cap", "ArmyCap.obj"))
        imported = [o for o in bpy.data.objects if o not in before and o.type == "MESH"]

    cap = bcr.join_objects(imported, "L4_ArmyCap_Core")
    mw = cap.matrix_world.copy()
    for v in cap.data.vertices:
        v.co = mw @ v.co
    cap.matrix_world = Matrix.Identity(4)
    _decimate_clean(bcr, cap, target_ratio)

    pts0 = [v.co for v in cap.data.vertices]
    cx0 = 0.5 * (min(p.x for p in pts0) + max(p.x for p in pts0))
    cy0 = 0.5 * (min(p.y for p in pts0) + max(p.y for p in pts0))
    cz0 = min(p.z for p in pts0)
    rz = Matrix.Rotation(math.radians(90.0), 3, "Z")
    for v in cap.data.vertices:
        v.co = rz @ Vector((v.co.x - cx0, v.co.y - cy0, v.co.z - cz0))
    cap.data.update()

    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= eye_l.z - 0.01 and abs(v.co.x) < 0.13]
    skull_w = max(p.x for p in head_pts) - min(p.x for p in head_pts)
    skull_cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts))

    c_pts = [v.co for v in cap.data.vertices]
    cap_w = max(p.x for p in c_pts) - min(p.x for p in c_pts)
    cap_h = max(p.z for p in c_pts) - min(p.z for p in c_pts)
    min_cy_all, max_cy_all = min(p.y for p in c_pts), max(p.y for p in c_pts)
    crown_pts = [p for p in c_pts if p.y > min_cy_all + 0.30 * (max_cy_all - min_cy_all)]
    crown_y_mid = 0.5 * (min(p.y for p in crown_pts) + max(p.y for p in crown_pts))

    # Snug wider, lower seating directly above eyebrows & ears!
    sx = (skull_w * 1.24) / max(1e-4, cap_w)
    sy = sx * 1.07
    sz = 0.125 / max(1e-4, cap_h)
    brim_z = eye_l.z + 0.022
    tilt = Matrix.Rotation(math.radians(-2.5), 3, "X")
    for v in cap.data.vertices:
        p = Vector((v.co.x * sx, (v.co.y - crown_y_mid) * sy, v.co.z * sz))
        p = tilt @ p
        # Drop rear edge slightly more to hug occipital bone!
        if p.y > 0.03:
            p.z -= 0.022 * min(1.0, (p.y - 0.03) / 0.08) * max(0.0, 1.0 - p.z / 0.08)
        v.co = p + Vector((0.0, skull_cy - 0.008, brim_z))
    cap.data.update()

    skull_c = Vector((0.0, skull_cy, eye_l.z + 0.024))
    for v in cap.data.vertices:
        if v.co.z > brim_z + 0.008 and v.co.y > eye_l.y - 0.042:
            hit, loc, nrm, _ = body_ref.closest_point_on_mesh(v.co)
            if hit:
                od = (v.co - skull_c).normalized()
                if nrm.dot(od) < 0.0:
                    nrm = -nrm
                if (v.co - loc).dot(nrm) < 0.005:
                    v.co = loc + nrm * 0.005
    cap.data.update()
    bcr.set_smooth(cap, True)
    _smart_uv_project(cap, angle_deg=60.0, margin=0.03)

    goggle_parts = []
    if add_goggles and mat_visor is not None and mat_rubber is not None:
        g_z = eye_l.z + 0.076
        # Elastic strap hugging outside of cap crown
        s_pts = []
        for i in range(20):
            az = 2.0 * math.pi * i / 20
            rd = Vector((math.cos(az), math.sin(az), 0.0)).normalized()
            hit, loc, _, _ = cap.ray_cast(Vector((0.0, skull_cy, g_z)) + rd * 0.28, -rd)
            s_pts.append((loc + rd * 0.003) if hit else Vector((math.cos(az) * 0.095, skull_cy + math.sin(az) * 0.110, g_z)))
        st_rings = []
        for p in s_pts:
            rn = Vector((p.x, p.y - skull_cy, 0.0)).normalized()
            un = Vector((0.0, 0.0, 1.0))
            st_rings.append([p - rn * 0.002 - un * 0.0085, p + rn * 0.0045 - un * 0.0085, p + rn * 0.0045 + un * 0.0085, p - rn * 0.002 + un * 0.0085])
        st_rings.append(list(st_rings[0]))
        goggle_parts.append(bcr.make_lofted_tube("Marksman_GoggleStrap", st_rings, closed_ends=False, mat=mat_rubber, uv_scale=4.0))

        # Twin prominent curved tactical goggle cups resting PROTRUDING in front of cap crown!
        for sign, side in ((1.0, "L"), (-1.0, "R")):
            ang_c = sign * math.radians(19.0)
            rd = Vector((math.sin(ang_c), -math.cos(ang_c), 0.0)).normalized()
            hit, loc, _, _ = cap.ray_cast(Vector((0.0, skull_cy, g_z)) + rd * 0.30, -rd)
            base_p = loc if hit else Vector((sign * 0.036, skull_cy - 0.106, g_z))
            rot_z = sign * math.radians(-18.0)
            cup = _bevel_box(
                bcr, f"Marksman_GoggleRim_{side}", (0.056, 0.022, 0.038),
                loc=base_p + rd * 0.008, rot=(0.08, 0.0, rot_z), bevel=0.009, segments=2, mat=mat_rubber, uv_scale=4.0,
            )
            lens = _bevel_box(
                bcr, f"Marksman_GoggleLens_{side}", (0.044, 0.010, 0.027),
                loc=base_p + rd * 0.018, rot=(0.08, 0.0, rot_z), bevel=0.005, segments=1, mat=mat_visor, uv_scale=4.0,
            )
            goggle_parts.extend([cup, lens])
        # Center bridge bar connecting the two goggle cups
        hit_b, loc_b, _, _ = cap.ray_cast(Vector((0.0, skull_cy - 0.30, g_z + 0.004)), Vector((0.0, 1.0, 0.0)))
        bp = (loc_b + Vector((0.0, -0.012, 0.0))) if hit_b else Vector((0.0, skull_cy - 0.118, g_z + 0.004))
        goggle_parts.append(_bevel_box(bcr, "Marksman_GoggleBridge", (0.024, 0.016, 0.012), loc=bp, bevel=0.003, segments=1, mat=mat_rubber))

    return cap, goggle_parts


def _build_breacher_fm12_gasmask_and_hood(bcr, body_ref, hoodie_top, rig, mat_mask, mat_visor, mat_hood, mat_metal, mat_olive_filter):
    """
    Precision tactical FM12 / Avon-style gas mask + clean sealed hood (ZERO dog-ears,
    ZERO melted sculpt artifacts, mathematically dead-center convex dark smoked lenses!).
    Matches Ref_Raider_Breacher.png!
    """
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_r = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    neck_b = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= neck_b.z - 0.02 and abs(v.co.x) < 0.13]
    crown_z = max(p.z for p in head_pts)
    skull_cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts))
    skull_c = Vector((0.0, skull_cy + 0.004, eye_l.z + 0.018))

    # 1. Contoured rubber facepiece wrapping nose/cheeks/jaw cleanly outside face skin
    n_u, n_v = 17, 10
    z_bot = eye_l.z - 0.110
    z_top = eye_l.z + 0.056
    fp_rows = []
    for iv in range(n_v):
        fv = iv / float(n_v - 1)
        z = z_bot * (1.0 - fv) + z_top * fv
        row = []
        for iu in range(n_u):
            fu = (iu / float(n_u - 1)) * 2.0 - 1.0
            ang = fu * math.radians(66.0)
            ray_d = Vector((math.sin(ang), -math.cos(ang), 0.0)).normalized()
            hit, loc, _, _ = body_ref.ray_cast(Vector((0.0, skull_cy, z)) + ray_d * 0.25, -ray_d)
            surf = loc if hit else Vector((ray_d.x * 0.082, skull_cy + ray_d.y * 0.105, z))
            # Sculpt tapered tactical snout projection around nose/mouth region!
            mouth_t = math.exp(-((fu * 2.2) ** 2)) * math.exp(-(((fv - 0.34) * 3.0) ** 2))
            chin_t = math.exp(-((fu * 1.9) ** 2)) * math.exp(-(((fv - 0.12) * 3.5) ** 2))
            brow_t = math.exp(-((fu * 1.2) ** 2)) * math.exp(-(((fv - 0.85) * 4.0) ** 2))
            pt = surf + ray_d * (0.013 + 0.032 * mouth_t + 0.016 * chin_t + 0.006 * brow_t)
            row.append(pt)
        fp_rows.append(row)

    bm_fp = bmesh.new()
    vfp = [[bm_fp.verts.new(p) for p in r] for r in fp_rows]
    for iv in range(n_v - 1):
        for iu in range(n_u - 1):
            bm_fp.faces.new((vfp[iv][iu], vfp[iv][iu + 1], vfp[iv + 1][iu + 1], vfp[iv + 1][iu]))
    bmesh.ops.recalc_face_normals(bm_fp, faces=bm_fp.faces)
    m_fp = bpy.data.meshes.new("GasMask_Facepiece_Mesh")
    bm_fp.to_mesh(m_fp)
    bm_fp.free()
    facepiece = bpy.data.objects.new("GasMask_Facepiece", m_fp)
    bpy.context.collection.objects.link(facepiece)
    bcr.add_solidify_rim(facepiece, thickness=0.009, offset=-1.0)
    bcr.smooth_mesh(facepiece, iterations=1, factor=0.35)
    bcr.set_smooth(facepiece, True)
    bcr.apply_triplanar_uv(facepiece, 4.0)
    bcr.assign_mat(facepiece, mat_mask)

    mask_parts = [facepiece]
    # 2. Twin circular bezel rings + mathematically dead-center convex dark smoked lenses!
    for eye_bone, sign, side in ((eye_l, 1.0, "L"), (eye_r, -1.0, "R")):
        out_n = Vector((math.sin(sign * math.radians(16.0)), -math.cos(math.radians(16.0)), 0.0)).normalized()
        ec = Vector((eye_bone.x * 1.12, eye_l.y - 0.036, eye_l.z - 0.002))
        rot_eye = (math.radians(90.0), 0.0, sign * math.radians(-16.0))
        bezel = _make_cylinder(bcr, f"GM_Bezel_{side}", 0.0295, 0.0275, 0.030, segments=20, loc=ec, rot=rot_eye, mat=mat_mask)
        ring = _make_cylinder(bcr, f"GM_Ring_{side}", 0.0282, 0.0268, 0.008, segments=20, loc=ec + out_n * 0.015, rot=rot_eye, mat=mat_metal)
        bm_l = bmesh.new()
        bmesh.ops.create_uvsphere(bm_l, u_segments=16, v_segments=10, radius=0.0242)
        for v in bm_l.verts:
            v.co.y *= 0.24
        bmesh.ops.rotate(bm_l, cent=(0, 0, 0), matrix=Matrix.Rotation(sign * math.radians(-16.0), 3, "Z"), verts=bm_l.verts)
        bmesh.ops.translate(bm_l, vec=ec + out_n * 0.016, verts=bm_l.verts)
        ml = bpy.data.meshes.new(f"GM_Lens_{side}_Mesh")
        bm_l.to_mesh(ml)
        bm_l.free()
        ol = bpy.data.objects.new(f"GM_Lens_{side}", ml)
        bpy.context.collection.objects.link(ol)
        bcr.set_smooth(ol, True)
        bcr.apply_triplanar_uv(ol, 4.0)
        bcr.assign_mat(ol, mat_visor)
        mask_parts.extend([bezel, ring, ol])

    # 3. Center circular voice-emitter / exhale valve housing + ribbed intake grille
    snout_c = Vector((0.0, eye_l.y - 0.068, eye_l.z - 0.064))
    mask_parts.append(_make_cylinder(bcr, "GM_ValveHousing", 0.030, 0.026, 0.044, segments=18, loc=snout_c, rot=(math.radians(98.0), 0.0, 0.0), mat=mat_mask))
    mask_parts.append(_make_cylinder(bcr, "GM_ValveCap", 0.022, 0.022, 0.012, segments=18, loc=snout_c + Vector((0.0, -0.022, -0.003)), rot=(math.radians(98.0), 0.0, 0.0), mat=mat_metal))
    mask_parts.append(_make_cylinder(bcr, "GM_ValveCore", 0.010, 0.010, 0.016, segments=12, loc=snout_c + Vector((0.0, -0.025, -0.003)), rot=(math.radians(98.0), 0.0, 0.0), mat=mat_mask))

    # 4. Angled LEFT-CHEEK (+X) olive-slate ribbed NATO 40mm filter canister (Matches Ref!)
    flt_dir = Vector((0.55, -0.78, -0.26)).normalized()
    flt_pos = snout_c + Vector((0.046, 0.010, -0.006))
    flt_rot = flt_dir.to_track_quat("Z", "Y").to_euler()
    mask_parts.append(_make_cylinder(bcr, "GM_FilterNeck", 0.022, 0.024, 0.026, segments=14, loc=flt_pos - flt_dir * 0.012, rot=flt_rot, mat=mat_mask))
    mask_parts.append(_make_cylinder(bcr, "GM_FilterCan", 0.037, 0.037, 0.044, segments=18, loc=flt_pos + flt_dir * 0.018, rot=flt_rot, mat=mat_olive_filter))
    mask_parts.append(_make_cylinder(bcr, "GM_FilterRim", 0.039, 0.035, 0.009, segments=18, loc=flt_pos + flt_dir * 0.036, rot=flt_rot, mat=mat_metal))

    # 5. Neck chin-seal collar connecting bottom of mask into hoodie neckline (0 bare skin!)
    chin_seal = _build_neck_wrap_or_balaclava(bcr, body_ref, hoodie_top, rig, mat_mask, mode="balaclava", name="GM_NeckSeal")
    mask_parts.append(chin_seal)
    gm_full = bcr.join_objects(mask_parts, "L4_GasMask_Breacher")

    # 6. Clean rounded dome hood overlapping mask perimeter smoothly (ZERO ragged box-cut!)
    n_seg = 22
    n_rings = 9
    rings = []
    for ir in range(n_rings):
        t = ir / float(n_rings - 1)
        ring = []
        for i in range(n_seg):
            az = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(az), math.sin(az)
            if t < 0.25:
                u_t = t / 0.25
                z = (neck_b.z - 0.048) * (1.0 - u_t) + (neck_b.z + 0.028) * u_t
                p = Vector((ca * (0.090 + 0.015 * u_t), skull_cy + sa * (0.096 + 0.016 * u_t), z))
            else:
                u_t = (t - 0.25) / 0.75
                elev = math.radians(-10.0 + u_t * 102.0)
                front_pull = max(0.0, -sa) * 0.28 * (1.0 - u_t * 0.35)
                d = Vector((ca * math.cos(elev), sa * math.cos(elev) + front_pull, math.sin(elev))).normalized()
                hit, loc, _, _ = body_ref.ray_cast(skull_c + d * 0.30, -d)
                surf = loc if hit else (skull_c + Vector((d.x * 0.10, d.y * 0.115, d.z * 0.12)))
                p = surf + d * (0.016 + 0.008 * max(0.0, sa) + 0.006 * u_t)
                if sa < -0.45 and p.z < eye_l.z + 0.042:
                    p.y = max(p.y, eye_l.y + 0.036)
                p.z = min(p.z, crown_z + 0.026)
            ring.append(p)
        rings.append(ring)

    bm_h = bmesh.new()
    vr = [[bm_h.verts.new(p) for p in r] for r in rings]
    for r_i in range(n_rings - 1):
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm_h.faces.new((vr[r_i][j], vr[r_i][jn], vr[r_i + 1][jn], vr[r_i + 1][j]))
    top_avg_z = sum(p.z for p in rings[-1]) / float(n_seg)
    top_v = bm_h.verts.new(Vector((0.0, skull_cy + 0.010, top_avg_z + 0.004)))
    for j in range(n_seg):
        jn = (j + 1) % n_seg
        bm_h.faces.new((vr[-1][j], vr[-1][jn], top_v))
    bmesh.ops.recalc_face_normals(bm_h, faces=bm_h.faces)
    mh = bpy.data.meshes.new("Breacher_Hood_Mesh")
    bm_h.to_mesh(mh)
    bm_h.free()
    hood = bpy.data.objects.new("L2_Hood_Breacher", mh)
    bpy.context.collection.objects.link(hood)
    bm_cut = bmesh.new()
    bm_cut.from_mesh(hood.data)
    del_f = []
    for f in bm_cut.faces:
        c = f.calc_center_median()
        if c.y < eye_l.y + 0.022:
            ex = c.x / 0.072
            ez = (c.z - (eye_l.z - 0.028)) / 0.064
            if ex * ex + ez * ez < 1.0:
                del_f.append(f)
    if del_f:
        bmesh.ops.delete(bm_cut, geom=del_f, context="FACES")
        orph = [v for v in bm_cut.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm_cut, geom=orph, context="VERTS")
    bm_cut.to_mesh(hood.data)
    bm_cut.free()
    bcr.smooth_mesh(hood, iterations=4, factor=0.52)
    bcr.add_solidify_rim(hood, thickness=0.007, offset=1.0)
    _push_outside_mesh(hood, body_ref, skull_c, clearance=0.011, passes=2)
    # Clamp any tiny lateral vertex spike sticking past skull ear envelope
    for v in hood.data.vertices:
        if v.co.z > neck_b.z + 0.04 and abs(v.co.x) > 0.118:
            v.co.x = math.copysign(0.118, v.co.x)
    hood.data.update()
    bcr.set_smooth(hood, True)
    bcr.apply_cylindrical_uv(hood, center_xy=(0.0, skull_cy), scale_u=2.4, scale_v=2.8)
    bcr.assign_mat(hood, mat_hood)
    return hood, gm_full


def _build_leader_ballistic_helmet(bcr, body_ref, rig, mat_amber, mat_metal, mat_lamp):
    """
    Modern high-cut ACH/FAST ballistic combat helmet (ZERO Pickelhaube spike, ZERO wide brim!)
    fitted snugly via ray_cast over Leader's 1.88m skull with eyes clearly visible below brow!
    Includes: curved rubber rim, flush weathered Quarantine-Amber ID band, front NVG shroud,
    bilateral side accessory rails, and straight-forward (-Y) right-rail tactical flashlight.
    """
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z
    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= neck_z - 0.01 and abs(v.co.x) < 0.14]
    crown_z = max(p.z for p in head_pts)
    skull_cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts))
    skull_c = Vector((0.0, skull_cy + 0.004, eye_l.z + 0.022))

    n_seg = 18
    n_rings = 6
    dome_rings = []
    rim_ring = []
    for ir in range(n_rings):
        t = ir / float(n_rings - 1)
        elev = math.radians(10.0 + t * 72.0)
        ring = []
        for i in range(n_seg):
            az = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(az), math.sin(az)
            # High-cut tactical silhouette: clear brow above eyes, modest ear cover, rear nape drop!
            forehead_lift = max(0.0, -sa) * math.radians(12.0)
            ear_drop = (ca * ca) * math.radians(8.0)
            rear_drop = max(0.0, sa) * math.radians(18.0)
            loc_elev = elev + (forehead_lift - ear_drop - rear_drop) * (1.0 - t)
            d = Vector((ca * math.cos(loc_elev), sa * math.cos(loc_elev), math.sin(loc_elev))).normalized()
            hit, loc, _, _ = body_ref.ray_cast(skull_c + d * 0.28, -d)
            surf = loc if hit else (skull_c + Vector((d.x * 0.095, d.y * 0.112, d.z * 0.108)))
            out_d = (surf - skull_c).normalized()
            flare = 0.019 + 0.006 * (1.0 - t) * (0.4 + 0.6 * (ca * ca + max(0.0, sa)))
            pt = surf + out_d * flare
            ring.append(pt)
            if ir == 0:
                rim_ring.append(pt)
        dome_rings.append(ring)

    bm = bmesh.new()
    vr = [[bm.verts.new(p) for p in r] for r in dome_rings]
    for r_i in range(n_rings - 1):
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm.faces.new((vr[r_i][j], vr[r_i][jn], vr[r_i + 1][jn], vr[r_i + 1][j]))
    top_v = bm.verts.new(Vector((0.0, skull_cy + 0.004, crown_z + 0.028)))
    for j in range(n_seg):
        jn = (j + 1) % n_seg
        bm.faces.new((vr[-1][j], vr[-1][jn], top_v))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh_h = bpy.data.meshes.new("L4_Helmet_LeaderCore_Mesh")
    bm.to_mesh(mesh_h)
    bm.free()
    helmet = bpy.data.objects.new("L4_Helmet_LeaderCore", mesh_h)
    bpy.context.collection.objects.link(helmet)
    bcr.add_solidify_rim(helmet, thickness=0.010, offset=-1.0)
    bcr.smooth_mesh(helmet, iterations=3, factor=0.48)
    bcr.set_smooth(helmet, True)
    _smart_uv_project(helmet, angle_deg=60.0, margin=0.03)

    # Trim parts: 1) Rubber bottom edge gasket
    t_rings = []
    for p in rim_ring:
        rn = Vector((p.x, p.y - skull_cy, 0.0)).normalized()
        un = Vector((0.0, 0.0, 1.0))
        t_rings.append([p - rn * 0.006 - un * 0.006, p + rn * 0.005 - un * 0.006, p + rn * 0.005 + un * 0.006, p - rn * 0.006 + un * 0.006])
    t_rings.append(list(t_rings[0]))
    rim_trim = bcr.make_lofted_tube("LeaderHelmet_RimTrim", t_rings, closed_ends=False, mat=mat_metal, uv_scale=4.5)

    # 2) Weathered Quarantine-Amber ID band hugging helmet shell seamlessly (ZERO gap!)
    band_z = eye_l.z + 0.064
    band_rings = []
    for dz in (-0.012, 0.0, 0.012):
        ring = []
        for i in range(n_seg):
            az = 2.0 * math.pi * i / n_seg
            rd = Vector((math.cos(az), math.sin(az), 0.0)).normalized()
            hit, loc, _, _ = helmet.ray_cast(Vector((0.0, skull_cy, band_z + dz)) + rd * 0.30, -rd)
            ring.append((loc + rd * 0.002) if hit else Vector((math.cos(az) * 0.114, skull_cy + math.sin(az) * 0.128, band_z + dz)))
        band_rings.append(ring)
    yellow_band = bcr.make_lofted_tube("LeaderHelmet_YellowBand", band_rings, closed_ends=False, mat=mat_amber, uv_scale=3.0)
    bcr.add_solidify_rim(yellow_band, thickness=0.0038, offset=1.0)

    # 3) Front NVG shroud mount plate seated flush on brow
    hit_f, loc_f, _, _ = helmet.ray_cast(Vector((0.0, -0.45, band_z + 0.022)), Vector((0.0, 1.0, 0.0)))
    nvg_pos = (loc_f + Vector((0.0, -0.004, 0.0))) if hit_f else Vector((0.0, skull_cy - 0.125, band_z + 0.022))
    nvg_plate = _bevel_box(bcr, "LeaderHelmet_NVGPlate", (0.048, 0.014, 0.052), loc=nvg_pos, rot=(0.28, 0.0, 0.0), bevel=0.004, segments=1, mat=mat_metal, uv_scale=6.0)
    nvg_boss = _bevel_box(bcr, "LeaderHelmet_NVGBoss", (0.026, 0.016, 0.026), loc=nvg_pos + Vector((0.0, -0.009, 0.002)), rot=(0.28, 0.0, 0.0), bevel=0.003, segments=1, mat=mat_metal, uv_scale=6.0)

    # 4) Bilateral side ARC accessory rails + straight-forward (-Y) right-rail tactical light!
    trim_parts = [rim_trim, yellow_band, nvg_plate, nvg_boss]
    rail_r_anchor = None
    for sign, side in ((-1.0, "R"), (1.0, "L")):
        hit_s, loc_s, _, _ = helmet.ray_cast(Vector((sign * 0.35, skull_cy - 0.010, band_z - 0.006)), Vector((-sign, 0.0, 0.0)))
        rx = (loc_s.x + sign * 0.004) if hit_s else (sign * 0.114)
        trim_parts.append(_bevel_box(bcr, f"LeaderHelmet_Rail_{side}", (0.011, 0.088, 0.020), loc=(rx, skull_cy - 0.012, band_z - 0.006), bevel=0.002, segments=1, mat=mat_metal, uv_scale=6.0))
        if sign < 0:
            rail_r_anchor = Vector((rx - 0.014, skull_cy - 0.026, band_z - 0.006))

    fl_objs, lens_front_pos = _build_rail_flashlight(bcr, rail_r_anchor, mat_metal, mat_lamp)
    trim_parts.extend(fl_objs)
    helmet_trim = bcr.join_objects(trim_parts, "L4_Helmet_LeaderTrim")
    return helmet, helmet_trim, lens_front_pos


# ---------------------------------------------------------------------------
# Tactical Flashlights (Straight Forward -Y!)
# ---------------------------------------------------------------------------

def _build_chest_flashlight(bcr, strap_pos, mat_metal, mat_lamp):
    tube = _make_cylinder(bcr, "ChestLight_Tube", 0.0115, 0.0115, 0.086, segments=12, loc=strap_pos + Vector((0.0, 0.0, -0.028)), mat=mat_metal)
    cap_bot = _make_cylinder(bcr, "ChestLight_EndCap", 0.013, 0.012, 0.013, segments=12, loc=strap_pos + Vector((0.0, 0.0, -0.070)), mat=mat_metal)
    clip = _bevel_box(bcr, "ChestLight_Mount", (0.026, 0.022, 0.036), loc=strap_pos + Vector((0.0, 0.009, -0.014)), bevel=0.003, segments=1, mat=mat_metal)
    hc = strap_pos + Vector((0.0, -0.016, 0.014))
    head = _make_cylinder(bcr, "ChestLight_Head", 0.0145, 0.0170, 0.034, segments=14, loc=hc, rot=(math.radians(90.0), 0.0, 0.0), mat=mat_metal)
    fin = _make_cylinder(bcr, "ChestLight_Fin", 0.0165, 0.0165, 0.007, segments=14, loc=hc + Vector((0.0, -0.006, 0.0)), rot=(math.radians(90.0), 0.0, 0.0), mat=mat_metal)
    bezel = _make_cylinder(bcr, "ChestLight_Bezel", 0.0178, 0.0168, 0.009, segments=14, loc=hc + Vector((0.0, -0.018, 0.0)), rot=(math.radians(90.0), 0.0, 0.0), mat=mat_metal)
    lens_y = hc.y - 0.022
    lens = _make_cylinder(bcr, "ChestLight_Lens", 0.0135, 0.0135, 0.004, segments=14, loc=Vector((hc.x, lens_y, hc.z)), rot=(math.radians(90.0), 0.0, 0.0), mat=mat_lamp)
    return [tube, cap_bot, clip, head, fin, bezel, lens], Vector((hc.x, lens_y - 0.002, hc.z))


def _build_rail_flashlight(bcr, rail_pos, mat_metal, mat_lamp):
    mount = _bevel_box(bcr, "RailLight_Mount", (0.014, 0.036, 0.016), loc=rail_pos + Vector((0.008, 0.0, 0.0)), bevel=0.002, segments=1, mat=mat_metal)
    body = _make_cylinder(bcr, "RailLight_Body", 0.0115, 0.0115, 0.072, segments=12, loc=rail_pos + Vector((-0.004, -0.008, 0.0)), rot=(math.radians(90.0), 0.0, 0.0), mat=mat_metal)
    head = _make_cylinder(bcr, "RailLight_Head", 0.0135, 0.0162, 0.024, segments=14, loc=rail_pos + Vector((-0.004, -0.052, 0.0)), rot=(math.radians(90.0), 0.0, 0.0), mat=mat_metal)
    lens_y = rail_pos.y - 0.064
    lens = _make_cylinder(bcr, "RailLight_Lens", 0.0128, 0.0128, 0.004, segments=14, loc=Vector((rail_pos.x - 0.004, lens_y, rail_pos.z)), rot=(math.radians(90.0), 0.0, 0.0), mat=mat_lamp)
    return [mount, body, head, lens], Vector((rail_pos.x - 0.004, lens_y - 0.002, rail_pos.z))


# ---------------------------------------------------------------------------
# Crisp Procedural MOLLE Ballistic Plate Carrier & Slim Light Chest Rig
# ---------------------------------------------------------------------------

def _build_curved_plate_carrier(bcr, outer_top, rig, variant="breacher", name="CC0_PlateCarrier"):
    """
    Precision beveled SAPI ballistic plate carrier (ZERO jagged V-triangle bib,
    ZERO back poke-through spikes, crisp MOLLE horizontal webbing ribs, padded
    shoulder straps & ribbed cummerbund!).
    """
    sp = rig.data.bones["mixamorig:Spine"]
    neck = rig.data.bones["mixamorig:Neck"]
    z_bot = sp.head_local.z + (0.055 if variant == "breacher" else 0.042)
    z_top = neck.head_local.z - (0.088 if variant == "breacher" else 0.072)
    sh_z = neck.head_local.z - 0.006
    plate_thick = 0.022 if variant == "breacher" else 0.026
    parts = []

    for face_sign, fname in ((-1.0, "Front"), (1.0, "Back")):
        rows = []
        n_z, n_x = 5, 9
        for iz in range(n_z):
            fv = iz / float(n_z - 1)
            z = z_bot * (1.0 - fv) + z_top * fv
            # SAPI chamfered shoulder taper at top corners!
            hw = (0.148 if variant == "breacher" else 0.162) * (1.0 - 0.24 * max(0.0, (fv - 0.58) / 0.42))
            row = []
            for ix in range(n_x):
                fu = (ix / float(n_x - 1)) * 2.0 - 1.0
                x = fu * hw
                # Slight neck scoop at center top
                z_cur = z - (0.028 * (1.0 - min(1.0, abs(fu) / 0.55)) if (iz == n_z - 1 and face_sign < 0) else 0.0)
                hit, loc, nrm, _ = outer_top.ray_cast(Vector((x, face_sign * 0.45, z_cur)), Vector((0.0, -face_sign, 0.0)))
                base_p = loc if hit else Vector((x, face_sign * 0.135, z_cur))
                row.append(base_p + Vector((0.0, face_sign * 0.006, 0.0)))
            rows.append(row)
        bm = bmesh.new()
        vr = [[bm.verts.new(p) for p in r] for r in rows]
        for ri in range(n_z - 1):
            for ci in range(n_x - 1):
                bm.faces.new((vr[ri][ci], vr[ri][ci + 1], vr[ri + 1][ci + 1], vr[ri + 1][ci]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        mp = bpy.data.meshes.new(f"Plate_{fname}_Mesh")
        bm.to_mesh(mp)
        bm.free()
        plate = bpy.data.objects.new(f"Plate_{fname}", mp)
        bpy.context.collection.objects.link(plate)
        bcr.add_solidify_rim(plate, thickness=plate_thick, offset=1.0)
        bcr.smooth_mesh(plate, iterations=1, factor=0.30)
        _push_outside_mesh(plate, outer_top, Vector((0.0, 0.0, 0.5 * (z_bot + z_top))), clearance=0.006, passes=2)
        bcr.set_smooth(plate, True)
        parts.append(plate)

        # Horizontal MOLLE webbing strips across plate face (Catches crisp specular highlights!)
        n_molle = 5
        for im in range(n_molle):
            zm = z_bot + 0.042 + im * ((z_top - z_bot - 0.095) / max(1, n_molle - 1))
            mw_half = (0.128 if variant == "breacher" else 0.140) * (1.0 - 0.16 * max(0.0, (zm - (z_bot + 0.18)) / 0.12))
            m_pts = []
            for k in range(7):
                x = ((k / 6.0) * 2.0 - 1.0) * mw_half
                hit, loc, _, _ = plate.ray_cast(Vector((x, face_sign * 0.45, zm)), Vector((0.0, -face_sign, 0.0)))
                m_pts.append((loc + Vector((0.0, face_sign * 0.004, 0.0))) if hit else Vector((x, face_sign * 0.165, zm)))
            m_rings = []
            for p in m_pts:
                un = Vector((0.0, 0.0, 1.0))
                yn = Vector((0.0, face_sign, 0.0))
                m_rings.append([p - un * 0.009 - yn * 0.002, p + un * 0.009 - yn * 0.002, p + un * 0.009 + yn * 0.004, p - un * 0.009 + yn * 0.004])
            parts.append(bcr.make_lofted_tube(f"MOLLE_{fname}_{im}", m_rings, closed_ends=True, uv_scale=4.0))

    # Ribbed side cummerbund bands connecting front & back seamlessly
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        for z_cb in (z_bot + 0.036, z_bot + 0.088, z_bot + 0.140):
            pts = []
            for y_cb in (-0.11, -0.055, 0.0, 0.055, 0.11):
                hit, loc, _, _ = outer_top.ray_cast(Vector((sign * 0.36, y_cb, z_cb)), Vector((-sign, 0.0, 0.0)))
                pts.append((loc + Vector((sign * 0.012, 0.0, 0.0))) if (hit and abs(loc.x) < 0.24) else Vector((sign * 0.175, y_cb, z_cb)))
            cb_rings = []
            for p in pts:
                rn = Vector((sign, 0.0, 0.0))
                un = Vector((0.0, 0.0, 1.0))
                cb_rings.append([p - rn * 0.005 - un * 0.017, p + rn * 0.007 - un * 0.017, p + rn * 0.007 + un * 0.017, p - rn * 0.005 + un * 0.017])
            parts.append(bcr.make_lofted_tube(f"Cummerbund_{side}_{z_cb:.2f}", cb_rings, closed_ends=True, uv_scale=4.0))

        # Padded shoulder straps curving cleanly from front plate -> top -> back plate
        guides = [
            (Vector((sign * 0.104, -0.145, z_top - 0.025)), Vector((0.0, -1.0, 0.2))),
            (Vector((sign * 0.108, -0.090, sh_z - 0.022)),  Vector((0.0, -0.6, 0.8))),
            (Vector((sign * 0.112, -0.020, sh_z + 0.012)),  Vector((0.0, -0.15, 1.0))),
            (Vector((sign * 0.112,  0.035, sh_z + 0.010)),  Vector((0.0,  0.20, 1.0))),
            (Vector((sign * 0.108,  0.095, sh_z - 0.024)),  Vector((0.0,  0.65, 0.8))),
            (Vector((sign * 0.104,  0.145, z_top - 0.025)), Vector((0.0,  1.0, 0.2))),
        ]
        centers, norms = [], []
        for g_pt, od_raw in guides:
            od = od_raw.normalized()
            hit, loc, nrm, _ = outer_top.ray_cast(g_pt + od * 0.24, -od)
            if not hit:
                hit, loc, nrm, _ = outer_top.closest_point_on_mesh(g_pt)
            if hit:
                if nrm.dot(od) < 0.0:
                    nrm = -nrm
                nb = (nrm.normalized() * 0.65 + od * 0.35).normalized()
                centers.append(loc + nb * 0.015)
                norms.append(nb)
            else:
                centers.append(g_pt)
                norms.append(od)
        hw = 0.028 if variant == "breacher" else 0.032
        ht = 0.0085
        s_rings = []
        for i, c in enumerate(centers):
            tang = (centers[min(i + 1, len(centers) - 1)] - centers[max(i - 1, 0)]).normalized()
            nrm = norms[i] - tang * norms[i].dot(tang)
            if nrm.length < 1e-4:
                nrm = Vector((0.0, 0.0, 1.0))
            nrm.normalize()
            bn = tang.cross(nrm).normalized()
            s_rings.append([c - bn * hw - nrm * ht, c + bn * hw - nrm * ht, c + bn * hw + nrm * ht, c - bn * hw + nrm * ht])
        parts.append(bcr.make_lofted_tube(f"CarrierStrap_{side}", s_rings, closed_ends=True, uv_scale=4.0))

    vest = bcr.join_objects(parts, name)
    bcr.set_smooth(vest, True)
    _smart_uv_project(vest, angle_deg=60.0, margin=0.025)
    return vest, (z_bot, z_top)


def _build_light_chest_rig(bcr, outer_top, rig, name="L3_ChestRig", rear_pouch=True):
    sp = rig.data.bones["mixamorig:Spine"]
    sp2 = rig.data.bones["mixamorig:Spine2"]
    neck = rig.data.bones["mixamorig:Neck"]
    z_bot = sp.head_local.z + 0.055
    z_top = sp.head_local.z + 0.215
    sh_z = neck.head_local.z - 0.008

    rows = []
    for z in (z_bot, 0.5 * (z_bot + z_top), z_top):
        row = []
        for k in range(9):
            x = ((k / 8.0) * 2.0 - 1.0) * 0.145
            hit, loc, _, _ = outer_top.ray_cast(Vector((x, -0.45, z)), Vector((0.0, 1.0, 0.0)))
            row.append((loc + Vector((0.0, -0.008, 0.0))) if hit else Vector((x, -0.140, z)))
        rows.append(row)
    bm = bmesh.new()
    vr = [[bm.verts.new(p) for p in r] for r in rows]
    for ri in range(2):
        for ci in range(8):
            bm.faces.new((vr[ri][ci], vr[ri][ci + 1], vr[ri + 1][ci + 1], vr[ri + 1][ci]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mp = bpy.data.meshes.new(name + "_Panel_Mesh")
    bm.to_mesh(mp)
    bm.free()
    panel = bpy.data.objects.new(name + "_Panel", mp)
    bpy.context.collection.objects.link(panel)
    bcr.add_solidify_rim(panel, thickness=0.012, offset=1.0)
    bcr.set_smooth(panel, True)
    parts = [panel]

    for sign, side in ((1.0, "L"), (-1.0, "R")):
        guides = [
            (Vector((sign * 0.095, -0.140, z_top - 0.010)), Vector((0.0, -1.0, 0.0))),
            (Vector((sign * 0.100, -0.135, sp2.tail_local.z - 0.04)), Vector((0.0, -1.0, 0.2))),
            (Vector((sign * 0.108, -0.075, sh_z - 0.032)), Vector((0.0, -0.6, 0.8))),
            (Vector((sign * 0.110,  0.000, sh_z - 0.002)), Vector((0.0,  0.0, 1.0))),
            (Vector((sign * 0.110,  0.075, sh_z - 0.032)), Vector((0.0,  0.6, 0.8))),
            (Vector((sign * 0.104,  0.136, sp2.tail_local.z - 0.05)), Vector((0.0, 1.0, 0.2))),
            (Vector((sign * 0.098,  0.142, z_bot + 0.032)), Vector((0.0, 1.0, 0.0))),
        ]
        centers, norms = [], []
        for g_pt, ro in guides:
            od = ro.normalized()
            hit, loc, nrm, _ = outer_top.ray_cast(g_pt + od * 0.26, -od)
            if not hit:
                hit, loc, nrm, _ = outer_top.closest_point_on_mesh(g_pt)
            if hit:
                if nrm.dot(od) < 0.0:
                    nrm = -nrm
                nb = (nrm.normalized() * 0.65 + od * 0.35).normalized()
                centers.append(loc + nb * (0.022 if g_pt.y > 0.02 else 0.010))
                norms.append(nb)
            else:
                centers.append(g_pt)
                norms.append(od)
        for i in range(1, len(centers) - 1):
            centers[i] = centers[i] * 0.70 + (centers[i - 1] + centers[i + 1]) * 0.15
        hw, ht = 0.022, 0.0065
        s_rings = []
        for i, c in enumerate(centers):
            tang = (centers[min(i + 1, len(centers) - 1)] - centers[max(i - 1, 0)]).normalized()
            nrm = norms[i] - tang * norms[i].dot(tang)
            if nrm.length < 1e-4:
                nrm = Vector((0.0, 0.0, 1.0))
            nrm.normalize()
            bn = tang.cross(nrm).normalized()
            s_rings.append([c - bn * hw - nrm * ht, c + bn * hw - nrm * ht, c + bn * hw + nrm * ht, c - bn * hw + nrm * ht])
        parts.append(bcr.make_lofted_tube(f"RigStrap_{side}", s_rings, closed_ends=True, uv_scale=4.0))

    # Single clean horizontal waist strap hugging outer_top!
    wz = z_bot + 0.030
    w_pts = []
    for i in range(22):
        az = 2.0 * math.pi * i / 22
        rd = Vector((math.cos(az), math.sin(az), 0.0)).normalized()
        hit, loc, _, _ = outer_top.ray_cast(Vector((0.0, 0.0, wz)) + rd * 0.36, -rd)
        w_pts.append((loc + rd * 0.009) if (hit and abs(loc.x) < 0.24) else Vector((math.cos(az) * 0.175, math.sin(az) * 0.135, wz)))
    w_rings = []
    for p in w_pts:
        rn = Vector((p.x, p.y, 0.0)).normalized()
        un = Vector((0.0, 0.0, 1.0))
        w_rings.append([p - rn * 0.004 - un * 0.017, p + rn * 0.0055 - un * 0.017, p + rn * 0.0055 + un * 0.017, p - rn * 0.004 + un * 0.017])
    w_rings.append(list(w_rings[0]))
    parts.append(bcr.make_lofted_tube("RigWaistStrap", w_rings, closed_ends=False, uv_scale=4.0))

    # Back horizontal H-yoke strap
    yoke_z = sp2.tail_local.z - 0.095
    yoke_rows = []
    for dz in (-0.020, 0.020):
        row = []
        for k in range(7):
            x = ((k / 6.0) * 2.0 - 1.0) * 0.102
            hit, loc, _, _ = outer_top.ray_cast(Vector((x, 0.45, yoke_z + dz)), Vector((0.0, -1.0, 0.0)))
            row.append((loc + Vector((0.0, 0.015, 0.0))) if hit else Vector((x, 0.140, yoke_z + dz)))
        yoke_rows.append(row)
    bm_y = bmesh.new()
    vy = [[bm_y.verts.new(p) for p in r] for r in yoke_rows]
    for ci in range(6):
        bm_y.faces.new((vy[0][ci], vy[0][ci + 1], vy[1][ci + 1], vy[1][ci]))
    bmesh.ops.recalc_face_normals(bm_y, faces=bm_y.faces)
    my = bpy.data.meshes.new("RigBackYoke_Mesh")
    bm_y.to_mesh(my)
    bm_y.free()
    yoke = bpy.data.objects.new("RigBackYoke", my)
    bpy.context.collection.objects.link(yoke)
    bcr.add_solidify_rim(yoke, thickness=0.008, offset=1.0)
    parts.append(yoke)

    if rear_pouch:
        hit_b, loc_b, _, _ = outer_top.ray_cast(Vector((0.0, 0.45, wz)), Vector((0.0, -1.0, 0.0)))
        py = (loc_b.y + 0.022) if hit_b else 0.145
        parts.append(_bevel_box(bcr, "RigRearUtilityPouch", (0.142, 0.044, 0.088), loc=(0.0, py, wz), bevel=0.007, segments=1, uv_scale=3.6))

    rig_obj = bcr.join_objects(parts, name)
    bcr.set_smooth(rig_obj, True)
    _smart_uv_project(rig_obj, angle_deg=60.0, margin=0.03)
    return rig_obj, (z_bot, z_top)


def _build_belt_and_pouches(bcr, target_surface, outer_top, rig, z_pouch, pouch_xs, pouch_size, mat_pouch, mat_rig, mat_brass, include_belt=True, include_hip_pouches=False):
    parts = []
    for idx, px in enumerate(pouch_xs):
        hit, loc, _, _ = target_surface.ray_cast(Vector((px, -0.45, z_pouch)), Vector((0.0, 1.0, 0.0)))
        py = (loc.y - pouch_size[1] * 0.42) if hit else -0.175
        yaw = -px * 1.4
        parts.append(_bevel_box(bcr, f"MagPouch_{idx}", pouch_size, loc=(px, py, z_pouch), rot=(0.04, 0.0, yaw), bevel=0.005, segments=1, mat=mat_pouch, uv_scale=3.6))
        parts.append(_bevel_box(bcr, f"MagFlap_{idx}", (pouch_size[0] + 0.004, pouch_size[1] + 0.004, 0.032), loc=(px, py - 0.002, z_pouch + pouch_size[2] * 0.40), rot=(0.07, 0.0, yaw), bevel=0.004, segments=1, mat=mat_pouch, uv_scale=3.6))

    if include_belt:
        belt_z = rig.data.bones["mixamorig:Hips"].head_local.z + 0.028
        belt_pts = [v.co for v in outer_top.data.vertices if abs(v.co.z - belt_z) < 0.04 and abs(v.co.x) < 0.25]
        belt_cy = 0.5 * (min(p.y for p in belt_pts) + max(p.y for p in belt_pts)) if belt_pts else 0.0
        b_rings = []
        n_b = 24
        for dz in (-0.020, 0.020):
            ring = []
            for i in range(n_b):
                a = 2.0 * math.pi * i / n_b
                d = Vector((math.cos(a), math.sin(a), 0.0))
                origin = Vector((0.0, belt_cy, belt_z + dz))
                hit, loc, _, _ = outer_top.ray_cast(origin + d * 0.36, -d)
                ring.append((loc + d * 0.004) if (hit and abs(loc.x) < 0.24) else (origin + Vector((d.x * 0.19, d.y * 0.145, 0.0))))
            b_rings.append(ring)
        belt = bcr.make_lofted_tube("RaiderUtilityBelt", b_rings, closed_ends=False, mat=mat_rig, uv_scale=3.8)
        bcr.add_solidify_rim(belt, thickness=0.0055, offset=1.0)
        b_front_y = min(v.co.y for v in belt.data.vertices)
        buckle = _bevel_box(bcr, "RaiderBeltBuckle", (0.052, 0.013, 0.044), loc=(0.0, b_front_y - 0.003, belt_z), bevel=0.003, segments=1, mat=mat_brass, uv_scale=6.0)
        parts.extend([belt, buckle])
        if include_hip_pouches:
            for sign, side in ((1.0, "L"), (-1.0, "R")):
                hit_h, loc_h, _, _ = belt.ray_cast(Vector((sign * 0.38, belt_cy, belt_z)), Vector((-sign, 0.0, 0.0)))
                hx = (loc_h.x + sign * 0.008) if hit_h else (sign * 0.195)
                parts.append(_bevel_box(bcr, f"BeltHipPouch_{side}", (0.038, 0.084, 0.078), loc=(hx, belt_cy - 0.012, belt_z - 0.006), bevel=0.006, segments=1, mat=mat_pouch, uv_scale=3.6))
    return parts


def _build_breacher_shotgun_shells(bcr, vest_core, z_row, mat_red, mat_brass, mat_rig):
    parts = []
    hit_c, loc_c, _, _ = vest_core.ray_cast(Vector((0.0, -0.45, z_row)), Vector((0.0, 1.0, 0.0)))
    fy = (loc_c.y - 0.006) if hit_c else -0.165
    parts.append(_bevel_box(bcr, "ShellLoopStrip", (0.146, 0.012, 0.038), loc=(0.0, fy, z_row), bevel=0.003, segments=1, mat=mat_rig, uv_scale=4.0))
    for i in range(6):
        sx = -0.056 + i * 0.0224
        hit, loc, _, _ = vest_core.ray_cast(Vector((sx, -0.45, z_row)), Vector((0.0, 1.0, 0.0)))
        sy = (loc.y - 0.014) if hit else (fy - 0.010)
        parts.append(_make_cylinder(bcr, f"Shell12g_Hull_{i}", 0.0088, 0.0088, 0.046, segments=10, loc=(sx, sy, z_row + 0.006), mat=mat_red))
        parts.append(_make_cylinder(bcr, f"Shell12g_Brass_{i}", 0.0092, 0.0092, 0.016, segments=10, loc=(sx, sy, z_row - 0.022), mat=mat_brass))
    return parts


def _build_leader_radio_and_pauldrons(bcr, vest_core, outer_top, rig, mat_rig, mat_metal, mat_amber):
    parts = []
    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z
    rad_z = neck_z - 0.145
    hit_r, loc_r, _, _ = vest_core.ray_cast(Vector((0.095, -0.45, rad_z)), Vector((0.0, 1.0, 0.0)))
    ry = (loc_r.y - 0.020) if hit_r else -0.180
    parts.append(_bevel_box(bcr, "Leader_Radio", (0.044, 0.030, 0.094), loc=(0.098, ry, rad_z), rot=(0.04, 0.0, -0.14), bevel=0.005, segments=1, mat=mat_rig, uv_scale=4.5))
    parts.append(_make_cylinder(bcr, "Leader_Antenna", 0.0038, 0.0022, 0.220, segments=8, loc=(0.128, ry + 0.006, rad_z + 0.146), rot=(0.10, 0.16, 0.0), mat=mat_metal, uv_scale=6.0))

    pauldrons, stripes = [], []
    for sign, side in ((1.0, "Left"), (-1.0, "Right")):
        arm_h = Vector(rig.data.bones[f"mixamorig:{side}Arm"].head_local)
        fa_h = Vector(rig.data.bones[f"mixamorig:{side}ForeArm"].head_local)
        arm_dir = (fa_h - arm_h).normalized()
        pad_c = arm_h + arm_dir * 0.056
        pad_rings = []
        for t_a in (-0.048, -0.014, 0.020, 0.052):
            c_pt = pad_c + arm_dir * t_a
            row = []
            for k in range(7):
                ang = ((k / 6.0) * 2.0 - 1.0) * math.radians(82.0)
                ray_d = Vector((sign * math.cos(ang), math.sin(ang), 0.30)).normalized()
                hit, loc, _, _ = outer_top.ray_cast(c_pt + ray_d * 0.25, -ray_d)
                row.append((loc + ray_d * 0.008) if hit else (c_pt + ray_d * 0.070))
            pad_rings.append(row)
        bm_p = bmesh.new()
        vp = [[bm_p.verts.new(p) for p in r] for r in pad_rings]
        for r_i in range(3):
            for j in range(6):
                bm_p.faces.new((vp[r_i][j], vp[r_i][j + 1], vp[r_i + 1][j + 1], vp[r_i + 1][j]))
        bmesh.ops.recalc_face_normals(bm_p, faces=bm_p.faces)
        mp = bpy.data.meshes.new(f"LeaderPauldron_{side}_Mesh")
        bm_p.to_mesh(mp)
        bm_p.free()
        op = bpy.data.objects.new(f"LeaderPauldron_{side}", mp)
        bpy.context.collection.objects.link(op)
        bcr.add_solidify_rim(op, thickness=0.011, offset=1.0)
        bcr.smooth_mesh(op, iterations=1, factor=0.30)
        bcr.set_smooth(op, True)
        bcr.apply_triplanar_uv(op, 3.5)
        bcr.assign_mat(op, mat_rig)
        pauldrons.append(op)
        stripes.append(_build_raider_armband(bcr, outer_top, rig, mat_amber, side_prefix=side, lerp_t=0.52, half_w=0.024, name=f"LeaderArmStripe_{side}"))
    return parts, pauldrons, stripes


def _build_cc0_backpack_for_role(bcr, outer_top, rig, glb_filename, target_w=0.31, target_d=0.14, target_h=0.40, mat_strap=None, mat_roll=None, name="L4_Pack"):
    glb_path = os.path.join(CC0_GEAR_DIR, glb_filename)
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=glb_path)
    imported = [o for o in bpy.data.objects if o not in before]
    pack_meshes = [o for o in imported if o.type == "MESH"]
    for o in imported:
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)

    pack = bcr.join_objects(pack_meshes, name)
    bpy.ops.object.select_all(action="DESELECT")
    pack.select_set(True)
    bpy.context.view_layer.objects.active = pack
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    _weld_and_smooth(bcr, pack, dist=0.002)
    src_tris = _count_tris(pack)
    dec_ratio = 0.22 if src_tris > 3000 else 0.44
    _decimate_clean(bcr, pack, dec_ratio)

    sp2 = rig.data.bones["mixamorig:Spine2"]
    sp = rig.data.bones["mixamorig:Spine"]
    center_z = sp2.head_local.z * 0.55 + sp.tail_local.z * 0.45 + 0.03

    coords = [v.co.copy() for v in pack.data.vertices]
    cx = 0.5 * (min(c.x for c in coords) + max(c.x for c in coords))
    cz = 0.5 * (min(c.z for c in coords) + max(c.z for c in coords))
    min_y, max_y = min(c.y for c in coords), max(c.y for c in coords)
    dx = max(1e-4, max(c.x for c in coords) - min(c.x for c in coords))
    dy = max(1e-4, max_y - min_y)
    dz = max(1e-4, max(c.z for c in coords) - min(c.z for c in coords))

    back_ys = sorted(
        v.co.y for v in outer_top.data.vertices
        if (center_z - 0.16) <= v.co.z <= (center_z + 0.18) and abs(v.co.x) < 0.13 and v.co.y > 0.02
    )
    back_y = (back_ys[min(len(back_ys) - 1, int(len(back_ys) * 0.90))] - 0.004) if back_ys else 0.135

    sx, sy, sz = target_w / dx, target_d / dy, target_h / dz
    for v in pack.data.vertices:
        v.co = Vector((-(v.co.x - cx) * sx, back_y + (max_y - v.co.y) * sy, center_z + (v.co.z - cz) * sz))
    pack.data.update()
    bcr.set_smooth(pack, True)
    _smart_uv_project(pack, angle_deg=64.0, margin=0.025)

    roll_z = center_z - target_h * 0.50 - 0.032
    roll_y = back_y + target_d * 0.44
    extras = [
        _make_cylinder(bcr, "Pack_Bedroll", 0.052, 0.052, target_w * 1.04, segments=14, loc=(0.0, roll_y, roll_z), rot=(0.0, math.radians(90.0), 0.0), mat=mat_roll, uv_scale=3.0),
    ]
    for sign in (-1.0, 1.0):
        extras.append(_make_cylinder(bcr, f"Pack_RollLash_{sign:+.0f}", 0.056, 0.056, 0.018, segments=14, loc=(sign * target_w * 0.30, roll_y, roll_z), rot=(0.0, math.radians(90.0), 0.0), mat=mat_strap, uv_scale=4.0))
    return pack, extras


def _build_leader_drop_leg_holster(bcr, pants_obj, rig, mat_rig):
    ul = Vector(rig.data.bones["mixamorig:RightUpLeg"].head_local)
    lg = Vector(rig.data.bones["mixamorig:RightLeg"].head_local)
    mid_z = ul.z * 0.50 + lg.z * 0.50
    mid_x = ul.x * 0.50 + lg.x * 0.50
    mid_y = ul.y * 0.50 + lg.y * 0.50
    hit, loc, _, _ = pants_obj.ray_cast(Vector((mid_x - 0.25, mid_y, mid_z)), Vector((1.0, 0.0, 0.0)))
    hx = (loc.x - 0.010) if hit else (mid_x - 0.090)
    parts = [_bevel_box(bcr, "Leader_HolsterBody", (0.032, 0.068, 0.140), loc=(hx, mid_y, mid_z), bevel=0.005, segments=1, mat=mat_rig, uv_scale=4.0)]
    for sz in (-0.040, 0.040):
        st_pts = []
        for s in range(14):
            az = 2.0 * math.pi * s / 14.0
            rd = Vector((math.cos(az), math.sin(az), 0.0)).normalized()
            hit_s, loc_s, _, _ = pants_obj.ray_cast(Vector((mid_x, mid_y, mid_z + sz)) + rd * 0.13, -rd)
            if hit_s and math.hypot(loc_s.x - mid_x, loc_s.y - mid_y) < 0.115:
                st_pts.append(loc_s + rd * 0.0055)
            else:
                st_pts.append(Vector((mid_x, mid_y, mid_z + sz)) + rd * 0.086)
        st_rings = []
        for p in st_pts:
            rn = Vector((p.x - mid_x, p.y - mid_y, 0.0)).normalized()
            un = Vector((0.0, 0.0, 1.0))
            st_rings.append([p - rn * 0.002 - un * 0.009, p + rn * 0.004 - un * 0.009, p + rn * 0.004 + un * 0.009, p - rn * 0.002 + un * 0.009])
        st_rings.append(list(st_rings[0]))
        parts.append(bcr.make_lofted_tube(f"LeaderHolsterStrap_{sz:+.2f}", st_rings, closed_ends=False, mat=mat_rig, uv_scale=4.0))
    return parts


# ---------------------------------------------------------------------------
# Exact Empty Anchors via _unity_basis_to_blender_rot4 (NO Preview Weapons!)
# ---------------------------------------------------------------------------

def _blender_dir_to_unity_hero(v_b):
    return Vector((-v_b.x, v_b.z, -v_b.y)).normalized()


def _make_bone_parented_unity_anchor(bcr, rig, name, bone_name, world_pos, want_up_b, want_fwd_b):
    b_up = want_up_b.normalized()
    b_fwd = (want_fwd_b - b_up * want_fwd_b.dot(b_up)).normalized()
    u_up = _blender_dir_to_unity_hero(b_up)
    u_fwd = _blender_dir_to_unity_hero(b_fwd)
    u_right = u_up.cross(u_fwd).normalized()
    u_fwd = u_right.cross(u_up).normalized()
    rot4 = bcr._unity_basis_to_blender_rot4(u_right, u_up, u_fwd)

    emp = bpy.data.objects.new(name, None)
    emp.empty_display_type = "ARROWS"
    emp.empty_display_size = 0.05
    bpy.context.collection.objects.link(emp)
    emp.parent = rig
    emp.parent_type = "BONE"
    emp.parent_bone = bone_name
    bone = rig.data.bones[bone_name]
    parent_world = (rig.matrix_world @ bone.matrix_local) @ Matrix.Translation((0.0, bone.length, 0.0))
    emp.matrix_basis = parent_world.inverted() @ (Matrix.Translation(world_pos) @ rot4)
    return emp


def _compute_hand_palm_hollow(rig):
    rh = rig.data.bones["mixamorig:RightHand"]
    idx1 = rig.data.bones["mixamorig:RightHandIndex1"]
    pnk1 = rig.data.bones["mixamorig:RightHandPinky1"]
    m3 = (rig.matrix_world @ rh.matrix_local).to_3x3()
    bx, by, bz = m3.col[0].normalized(), m3.col[1].normalized(), m3.col[2].normalized()
    knuckle_mid = Vector(idx1.head_local).lerp(Vector(pnk1.head_local), 0.45)
    return bx, by, bz, rig.matrix_world @ (knuckle_mid + bz * 0.022 - by * 0.010)


def _build_hand_anchors(bcr, rig, include_weapon_tip=False):
    bx, by, _bz, palm_center = _compute_hand_palm_hollow(rig)
    want_fwd = (by * 0.96 - bx * 0.28).normalized()
    want_up = (bx * 0.96 + by * 0.28).normalized()
    anc_r = _make_bone_parented_unity_anchor(bcr, rig, "Anchor_Hand_R", "mixamorig:RightHand", palm_center + want_up * 0.020 - want_fwd * 0.004, want_up, want_fwd)

    muzzle = bpy.data.objects.new("MuzzleAnchor", None)
    muzzle.empty_display_type = "PLAIN_AXES"
    muzzle.empty_display_size = 0.04
    bpy.context.collection.objects.link(muzzle)
    muzzle.parent = anc_r
    muzzle.matrix_parent_inverse = Matrix.Identity(4)
    muzzle.location = Vector((0.0, 0.04, 0.36))

    anchors = [anc_r, muzzle]
    if include_weapon_tip:
        tip = bpy.data.objects.new("WeaponTipAnchor", None)
        tip.empty_display_type = "PLAIN_AXES"
        tip.empty_display_size = 0.04
        bpy.context.collection.objects.link(tip)
        tip.parent = anc_r
        tip.matrix_parent_inverse = Matrix.Identity(4)
        tip.location = Vector((0.0, 0.02, 0.48))
        anchors.append(tip)
    return anchors


def _build_flashlight_anchor(bcr, rig, bone_name, lens_front_pos):
    return _make_bone_parented_unity_anchor(
        bcr, rig, "Anchor_Flashlight", bone_name,
        lens_front_pos + Vector((0.0, -0.008, 0.0)),
        Vector((0.0, 0.0, 1.0)),
        Vector((0.0, -1.0, 0.0)),
    )


def _find_chest_flashlight_mount_pos(rig, vest_obj):
    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z
    mount_x = 0.106
    mount_z = neck_z - 0.118
    hit, loc, _, _ = vest_obj.ray_cast(Vector((mount_x, -0.45, mount_z)), Vector((0.0, 1.0, 0.0)))
    return Vector((mount_x, (loc.y - 0.015) if hit else -0.156, mount_z))


# ---------------------------------------------------------------------------
# Role 1: Raider Scout (1.78m, Lean/Agile, Cap+HalfMask, H-Rig, Rear Pouch)
# ---------------------------------------------------------------------------

def build_raider_scout_v2_assembly(bcr_mod, tex_dir):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    body_ref, rig = v2.create_mpfb_human_keep_helpers(get_raider_scout_macro(), target_height=1.78)
    rig.name = "Char_Raider_Scout_Rig"
    body_ref.name = "_RefBody_MPFB"
    bcr_mod.set_smooth(body_ref, True)

    suit_obj, suit_dir = v2.load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit05", "Clothes")
    boots_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "shoes03", "Clothes")
    gloves_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "toigo_gloves_short", "Clothes")
    hair_obj, hair_dir = v2.load_mpfb_mhclo(body_ref, "hair", "short04", "Hair")
    mask_mh, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "joepal_medical_mouth_protection", "Clothes")

    head_obj = v2.extract_masked_body_permanent(body_ref, rig, name="L0_HeadSkin", min_z_fallback=1.43)
    _trim_occluded_head_faces(head_obj, rig, mode="cap_mask", collar_offset=-0.025)
    remove_helper_geometry(body_ref)

    jacket_outer, collar_shirt, pants_base = v2.split_casualsuit05_into_jacket_and_pants(suit_obj)
    _decimate_clean(bcr_mod, boots_obj, 0.14)
    _decimate_clean(bcr_mod, gloves_obj, 0.14)
    _decimate_clean(bcr_mod, pants_base, 0.30)
    _decimate_clean(bcr_mod, jacket_outer, 0.32)
    _trim_glove_cuffs(gloves_obj, rig)
    cargo_pockets = _build_conformed_cargo_pockets(bcr_mod, pants_base, rig)

    shared = _get_shared_materials(bcr_mod, tex_dir)
    mat_j_tmp = bpy.data.materials.new("_TmpScoutJacket")
    mat_p_tmp = bpy.data.materials.new("_TmpScoutPants")
    mat_r_tmp = bpy.data.materials.new("_TmpScoutRig")
    mat_c_tmp = bpy.data.materials.new("_TmpScoutCap")

    neck_b = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    bib = _bevel_box(bcr_mod, "Scout_UndershirtBib", (0.115, 0.068, 0.090), loc=(0.0, -0.026, neck_b.z - 0.044), rot=(-0.14, 0.0, 0.0), bevel=0.008, segments=1, mat=shared["rig"])
    bcr_mod.assign_mat(jacket_outer, mat_j_tmp)
    bcr_mod.assign_mat(collar_shirt, shared["collar"])
    l2_obj = bcr_mod.join_objects([jacket_outer, collar_shirt, bib], "L2_Jacket_RaiderScout")
    bcr_mod.clean_bone_only_vgroups(l2_obj)
    v2.bind_multi_bone_gear(l2_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    v2.add_compressed_undervest_shapekey(l2_obj, body_ref, default_value=0.0)

    # Single clean H-rig + 3 SMG pouches + rear utility pouch (ZERO duplicate waist belt!)
    rig_core, (z_bot, z_top) = _build_light_chest_rig(bcr_mod, l2_obj, rig, name="Scout_ChestRigCore", rear_pouch=True)
    bcr_mod.assign_mat(rig_core, mat_r_tmp)
    rig_extras = _build_belt_and_pouches(
        bcr_mod, rig_core, l2_obj, rig,
        z_pouch=0.5 * (z_bot + z_top) - 0.005,
        pouch_xs=(-0.088, -0.018, 0.048),
        pouch_size=(0.056, 0.036, 0.112),
        mat_pouch=shared["rig"], mat_rig=shared["rig"], mat_brass=shared["brass"],
        include_belt=False, include_hip_pouches=False,
    )
    armband = _build_raider_armband(bcr_mod, l2_obj, rig, shared["amber"], side_prefix="Left", lerp_t=0.40, half_w=0.038)
    fl_pos = _find_chest_flashlight_mount_pos(rig, rig_core)
    fl_objs, lens_front = _build_chest_flashlight(bcr_mod, fl_pos, shared["metal"], shared["lamp"])

    bcr_mod.assign_mat(head_obj, shared["skin"])
    bcr_mod.clean_bone_only_vgroups(head_obj)
    eye_parts = _build_eyes_compact(rig, shared["eye"])
    _prepare_hair_for_cap(hair_obj, rig, hair_dir, tex_dir)
    bcr_mod.assign_mat(hair_obj, shared["hair"])
    hair_obj.parent = None
    hair_obj.modifiers.clear()
    l0_obj = bcr_mod.join_objects([head_obj] + eye_parts + [hair_obj], "L0_Body_RaiderScout")
    l0_obj.parent = rig
    l0_obj.modifiers.new("Armature", "ARMATURE").object = rig

    cap_obj, _ = _build_cc0_army_cap(bcr_mod, body_ref, rig, target_ratio=0.26, add_goggles=False)
    bcr_mod.assign_mat(cap_obj, mat_c_tmp)
    bcr_mod.bind_rigid_to_bones(cap_obj, rig, [("mixamorig:Head", 1.0)])

    for m in list(mask_mh.modifiers):
        mask_mh.modifiers.remove(m)
    mask_mh.parent = None
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    head_c = Vector((0.0, eye_l.y + 0.06, eye_l.z - 0.05))
    for v in mask_mh.data.vertices:
        d = v.co - head_c
        if d.length > 0.01:
            v.co = v.co + d.normalized() * 0.0045
    mask_mh.data.update()
    bcr_mod.add_solidify_rim(mask_mh, thickness=0.0035, offset=1.0)
    bcr_mod.set_smooth(mask_mh, True)
    v2.ensure_canonical_uvmap(mask_mh)
    bcr_mod.assign_mat(mask_mh, shared["mask"])
    neck_gaiter = _build_neck_wrap_or_balaclava(bcr_mod, body_ref, l2_obj, rig, shared["mask"], mode="gaiter", name="Scout_NeckGaiter")
    l4_mask = bcr_mod.join_objects([mask_mh, neck_gaiter], "L4_Mask_RaiderScout")
    v2.bind_multi_bone_gear(l4_mask, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    bcr_mod.assign_mat(pants_base, mat_p_tmp)
    for cp in cargo_pockets:
        bcr_mod.assign_mat(cp, mat_p_tmp)
    bcr_mod.assign_mat(boots_obj, shared["boot"])
    bcr_mod.assign_mat(gloves_obj, shared["rig"])

    hide_list = [rig_core, armband, cap_obj, l4_mask] + rig_extras + fl_objs
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    for g in hide_list:
        g.hide_render = True

    mh_ao = os.path.join(suit_dir, "male_casualsuit05_ao.png")
    canvas_w = os.path.join(tex_dir, "T_Char_WaxedCanvas_Olive_Albedo.png")
    ripstop_w = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")
    cordura_w = os.path.join(tex_dir, "T_Char_CorduraNylon_Slate_Albedo.png")

    _bake_role_tex_set(l2_obj, tex_dir, "T_Char_Raider_Scout_Jacket", (0.145, 0.155, 0.118), mh_ao, canvas_w, 1024, 512, 16, 0.28, 0.15)
    _bake_role_tex_set(pants_base, tex_dir, "T_Char_Raider_Scout_Pants", (0.075, 0.080, 0.085), mh_ao, ripstop_w, 1024, 512, 16, 0.28, 0.12)
    for g in hide_list:
        g.hide_render = False
    _bake_role_tex_set(rig_core, tex_dir, "T_Char_Raider_Scout_Rig", (0.085, 0.092, 0.098), None, cordura_w, 1024, 512, 16, 0.26, 0.16)
    _bake_role_tex_set(cap_obj, tex_dir, "T_Char_Raider_Scout_Cap", (0.135, 0.142, 0.108), None, canvas_w, 512, 512, 16, 0.22, 0.14)

    mat_j = _make_role_material(bcr_mod, "Mat_Char_Raider_Scout_Jacket", tex_dir, "T_Char_Raider_Scout_Jacket", "T_Char_Raider_Firearm_Parka_Normal.png", normal_strength=0.78, roughness=0.78)
    mat_p = _make_role_material(bcr_mod, "Mat_Char_Raider_Scout_Pants", tex_dir, "T_Char_Raider_Scout_Pants", "T_Char_Raider_Firearm_Pants_Normal.png", normal_strength=0.75, roughness=0.82)
    mat_r = _make_role_material(bcr_mod, "Mat_Char_Raider_Scout_Rig", tex_dir, "T_Char_Raider_Scout_Rig", None, normal_strength=0.0, metallic=0.04, roughness=0.74)
    mat_c = _make_role_material(bcr_mod, "Mat_Char_Raider_Scout_Cap", tex_dir, "T_Char_Raider_Scout_Cap", None, normal_strength=0.0, roughness=0.86)

    _swap_mat(l2_obj, mat_j_tmp, mat_j)
    _swap_mat(pants_base, mat_p_tmp, mat_p)
    for cp in cargo_pockets:
        _swap_mat(cp, mat_p_tmp, mat_p)
    _swap_mat(rig_core, mat_r_tmp, mat_r)
    _swap_mat(cap_obj, mat_c_tmp, mat_c)
    for tm in (mat_j_tmp, mat_p_tmp, mat_r_tmp, mat_c_tmp):
        bpy.data.materials.remove(tm)

    body_ref.hide_viewport = False
    l1_obj = bcr_mod.join_objects([pants_base] + cargo_pockets + [boots_obj, gloves_obj], "L1_Base_RaiderScout")
    v2.bind_multi_bone_gear(l1_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    fl_joined = bcr_mod.join_objects(fl_objs, "Scout_ChestFlashlight")
    bcr_mod.bind_rigid_to_bones(fl_joined, rig, [("mixamorig:Spine2", 1.0)])
    l3_soft = bcr_mod.join_objects([rig_core] + rig_extras + [armband], "L3_Rig_RaiderScout")
    v2.bind_multi_bone_gear(l3_soft, l2_obj, rig, smooth_iters=3, smooth_factor=0.50)

    anchors = _build_hand_anchors(bcr_mod, rig, include_weapon_tip=False)
    anchors.append(_build_flashlight_anchor(bcr_mod, rig, "mixamorig:Spine2", lens_front))
    bpy.data.objects.remove(body_ref, do_unlink=True)

    meshes = [l0_obj, l1_obj, l2_obj, l3_soft, fl_joined, cap_obj, l4_mask]
    return {"rig": rig, "meshes": meshes, "anchors": anchors, "total_tris": sum(_count_tris(m) for m in meshes), "char_height": 1.78, "head_z": float(eye_l.z)}


# ---------------------------------------------------------------------------
# Role 2: Raider Breacher (1.80m, Broad, Sealed Hood + FM12 GasMask + MOLLE 12G)
# ---------------------------------------------------------------------------

def build_raider_breacher_v2_assembly(bcr_mod, tex_dir):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    body_ref, rig = v2.create_mpfb_human_keep_helpers(get_raider_breacher_macro(), target_height=1.80)
    rig.name = "Char_Raider_Breacher_Rig"
    body_ref.name = "_RefBody_MPFB"
    bcr_mod.set_smooth(body_ref, True)

    suit_obj, suit_dir = v2.load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit02", "Clothes")
    boots_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "shoes03", "Clothes")
    gloves_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "toigo_gloves_short", "Clothes")

    head_obj = v2.extract_masked_body_permanent(body_ref, rig, name="L0_HeadSkin", min_z_fallback=1.45)
    _trim_occluded_head_faces(head_obj, rig, mode="gasmask_hood", collar_offset=-0.032)
    remove_helper_geometry(body_ref)

    hoodie_top, pants_base = _split_top_and_pants_suit(suit_obj, "Breacher_Hoodie", "Breacher_Pants")
    _drape_top_over_pants_waist(hoodie_top, pants_base, flare_z=1.06, flare_amt=0.016)
    _decimate_clean(bcr_mod, boots_obj, 0.14)
    _decimate_clean(bcr_mod, gloves_obj, 0.14)
    _decimate_clean(bcr_mod, pants_base, 0.36)
    _decimate_clean(bcr_mod, hoodie_top, 0.44)
    _trim_glove_cuffs(gloves_obj, rig)
    cargo_pockets = _build_conformed_cargo_pockets(bcr_mod, pants_base, rig)

    shared = _get_shared_materials(bcr_mod, tex_dir)
    mat_h_tmp = bpy.data.materials.new("_TmpBreacherHoodie")
    mat_p_tmp = bpy.data.materials.new("_TmpBreacherPants")
    mat_v_tmp = bpy.data.materials.new("_TmpBreacherVest")

    bcr_mod.assign_mat(head_obj, shared["skin"])
    bcr_mod.clean_bone_only_vgroups(head_obj)
    head_obj.name = "L0_Body_RaiderBreacher"
    head_obj.parent = rig
    head_obj.modifiers.new("Armature", "ARMATURE").object = rig

    elbow_patches = []
    for sign, side in ((1.0, "Left"), (-1.0, "Right")):
        fa_h = Vector(rig.data.bones[f"mixamorig:{side}ForeArm"].head_local)
        ep_rows = []
        for t_e in (-0.044, 0.0, 0.044):
            row = []
            for k in range(5):
                ang = ((k / 4.0) * 2.0 - 1.0) * math.radians(65.0)
                rd = Vector((math.sin(ang) * sign * 0.45, math.cos(ang), 0.0)).normalized()
                hit, loc, _, _ = hoodie_top.ray_cast(fa_h + Vector((0, 0, t_e)) + rd * 0.16, -rd)
                row.append((loc + rd * 0.003) if hit else (fa_h + Vector((0, 0, t_e)) + rd * 0.056))
            ep_rows.append(row)
        bm_e = bmesh.new()
        ve = [[bm_e.verts.new(p) for p in r] for r in ep_rows]
        for r_i in range(2):
            for ci in range(4):
                bm_e.faces.new((ve[r_i][ci], ve[r_i][ci + 1], ve[r_i + 1][ci + 1], ve[r_i + 1][ci]))
        bmesh.ops.recalc_face_normals(bm_e, faces=bm_e.faces)
        me = bpy.data.meshes.new(f"ElbowPatch_{side}_Mesh")
        bm_e.to_mesh(me)
        bm_e.free()
        oe = bpy.data.objects.new(f"ElbowPatch_{side}", me)
        bpy.context.collection.objects.link(oe)
        bcr_mod.add_solidify_rim(oe, thickness=0.004, offset=1.0)
        bcr_mod.set_smooth(oe, True)
        bcr_mod.apply_triplanar_uv(oe, 3.0)
        bcr_mod.assign_mat(oe, shared["pack_leather"])
        elbow_patches.append(oe)

    bcr_mod.assign_mat(hoodie_top, mat_h_tmp)
    l2_hoodie = bcr_mod.join_objects([hoodie_top] + elbow_patches, "L2_Hoodie_RaiderBreacher")
    bcr_mod.clean_bone_only_vgroups(l2_hoodie)
    v2.bind_multi_bone_gear(l2_hoodie, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    v2.add_compressed_undervest_shapekey(l2_hoodie, body_ref, default_value=0.0)

    # Sealed fitted hood + crisp FM12 tactical gasmask (dead-center convex smoked lenses!)
    hood_obj, gasmask_obj = _build_breacher_fm12_gasmask_and_hood(
        bcr_mod, body_ref, l2_hoodie, rig, shared["bandana"], shared["visor"], shared["hood"], shared["metal"], shared["collar"],
    )
    v2.bind_multi_bone_gear(hood_obj, body_ref, rig, smooth_iters=3, smooth_factor=0.50)
    bcr_mod.bind_rigid_to_bones(gasmask_obj, rig, [("mixamorig:Head", 1.0)])

    # Crisp beveled MOLLE plate carrier + 6 red/brass 12G shotgun shells + 2 pouches
    vest_core, (tz0, _tz1) = _build_curved_plate_carrier(bcr_mod, l2_hoodie, rig, variant="breacher", name="Breacher_VestCore")
    bcr_mod.assign_mat(vest_core, mat_v_tmp)
    shells = _build_breacher_shotgun_shells(bcr_mod, vest_core, tz0 + 0.118, shared["red"], shared["brass"], shared["rig"])
    vest_pouches = _build_belt_and_pouches(
        bcr_mod, vest_core, l2_hoodie, rig,
        z_pouch=tz0 + 0.088, pouch_xs=(-0.112, 0.112), pouch_size=(0.056, 0.042, 0.106),
        mat_pouch=shared["rig"], mat_rig=shared["rig"], mat_brass=shared["brass"],
        include_belt=False, include_hip_pouches=False,
    )
    armband = _build_raider_armband(bcr_mod, l2_hoodie, rig, shared["amber"], side_prefix="Left", lerp_t=0.40, half_w=0.038)
    fl_pos = _find_chest_flashlight_mount_pos(rig, vest_core)
    fl_objs, lens_front = _build_chest_flashlight(bcr_mod, fl_pos, shared["metal"], shared["lamp"])

    knee_pads = _build_raider_knee_pads(bcr_mod, pants_base, rig, shared["rig"])
    bcr_mod.assign_mat(pants_base, mat_p_tmp)
    for cp in cargo_pockets:
        bcr_mod.assign_mat(cp, mat_p_tmp)
    bcr_mod.assign_mat(boots_obj, shared["boot"])
    bcr_mod.assign_mat(gloves_obj, shared["rig"])

    hide_list = [vest_core, hood_obj, gasmask_obj, armband] + shells + vest_pouches + fl_objs + knee_pads
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    for g in hide_list:
        g.hide_render = True

    mh_ao = os.path.join(suit_dir, "male_casualsuit02_ao.png")
    ripstop_w = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")
    cordura_w = os.path.join(tex_dir, "T_Char_CorduraNylon_Slate_Albedo.png")

    _bake_role_tex_set(l2_hoodie, tex_dir, "T_Char_Raider_Breacher_Hoodie", (0.068, 0.080, 0.094), mh_ao, ripstop_w, 1024, 512, 16, 0.30, 0.16, weave_strength=0.42)
    _bake_role_tex_set(pants_base, tex_dir, "T_Char_Raider_Breacher_Pants", (0.105, 0.090, 0.074), mh_ao, ripstop_w, 1024, 512, 16, 0.28, 0.14)
    for g in hide_list:
        g.hide_render = False
    _bake_role_tex_set(vest_core, tex_dir, "T_Char_Raider_Breacher_Vest", (0.095, 0.098, 0.086), None, cordura_w, 1024, 512, 16, 0.28, 0.20)

    mat_h = _make_role_material(bcr_mod, "Mat_Char_Raider_Breacher_Hoodie", tex_dir, "T_Char_Raider_Breacher_Hoodie", "T_Char_Raider_Melee_Hoodie_Normal.png", normal_strength=0.92, roughness=0.84)
    mat_p = _make_role_material(bcr_mod, "Mat_Char_Raider_Breacher_Pants", tex_dir, "T_Char_Raider_Breacher_Pants", "T_Char_Raider_Melee_Pants_Normal.png", normal_strength=0.78, roughness=0.84)
    mat_v = _make_role_material(bcr_mod, "Mat_Char_Raider_Breacher_Vest", tex_dir, "T_Char_Raider_Breacher_Vest", None, normal_strength=0.0, metallic=0.04, roughness=0.72)

    _swap_mat(l2_hoodie, mat_h_tmp, mat_h)
    _swap_mat(pants_base, mat_p_tmp, mat_p)
    for cp in cargo_pockets:
        _swap_mat(cp, mat_p_tmp, mat_p)
    _swap_mat(vest_core, mat_v_tmp, mat_v)
    for tm in (mat_h_tmp, mat_p_tmp, mat_v_tmp):
        bpy.data.materials.remove(tm)

    body_ref.hide_viewport = False
    l1_obj = bcr_mod.join_objects([pants_base] + cargo_pockets + knee_pads + [boots_obj, gloves_obj], "L1_Base_RaiderBreacher")
    v2.bind_multi_bone_gear(l1_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    fl_joined = bcr_mod.join_objects(fl_objs, "Breacher_ChestFlashlight")
    bcr_mod.bind_rigid_to_bones(fl_joined, rig, [("mixamorig:Spine2", 1.0)])
    l3_vest = bcr_mod.join_objects([vest_core] + shells + vest_pouches + [armband], "L3_Vest_RaiderBreacher")
    v2.bind_multi_bone_gear(l3_vest, l2_hoodie, rig, smooth_iters=3, smooth_factor=0.50)

    anchors = _build_hand_anchors(bcr_mod, rig, include_weapon_tip=True)
    anchors.append(_build_flashlight_anchor(bcr_mod, rig, "mixamorig:Spine2", lens_front))
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    bpy.data.objects.remove(body_ref, do_unlink=True)

    meshes = [head_obj, l1_obj, l2_hoodie, hood_obj, l3_vest, fl_joined, gasmask_obj]
    return {"rig": rig, "meshes": meshes, "anchors": anchors, "total_tris": sum(_count_tris(m) for m in meshes), "char_height": 1.80, "head_z": float(eye_l.z)}


# ---------------------------------------------------------------------------
# Role 3: Raider Marksman (1.83m, Tall/Lean, Long Parka, Cap+Goggles, Pack)
# ---------------------------------------------------------------------------

def build_raider_marksman_v2_assembly(bcr_mod, tex_dir):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    body_ref, rig = v2.create_mpfb_human_keep_helpers(get_raider_marksman_macro(), target_height=1.83)
    rig.name = "Char_Raider_Marksman_Rig"
    body_ref.name = "_RefBody_MPFB"
    bcr_mod.set_smooth(body_ref, True)

    suit_obj, suit_dir = v2.load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit05", "Clothes")
    boots_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "shoes03", "Clothes")
    gloves_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "toigo_gloves_short", "Clothes")
    hair_obj, hair_dir = v2.load_mpfb_mhclo(body_ref, "hair", "short04", "Hair")

    head_obj = v2.extract_masked_body_permanent(body_ref, rig, name="L0_HeadSkin", min_z_fallback=1.47)
    _trim_occluded_head_faces(head_obj, rig, mode="cap_open", collar_offset=-0.025)
    remove_helper_geometry(body_ref)

    jacket_outer, collar_shirt, pants_base = v2.split_casualsuit05_into_jacket_and_pants(suit_obj)
    _decimate_clean(bcr_mod, boots_obj, 0.14)
    _decimate_clean(bcr_mod, gloves_obj, 0.14)
    _decimate_clean(bcr_mod, pants_base, 0.22)
    _decimate_clean(bcr_mod, jacket_outer, 0.23)
    _trim_glove_cuffs(gloves_obj, rig)
    cargo_pockets = _build_conformed_cargo_pockets(bcr_mod, pants_base, rig)

    shared = _get_shared_materials(bcr_mod, tex_dir)
    mat_p_tmp = bpy.data.materials.new("_TmpMarksmanParka")
    mat_pt_tmp = bpy.data.materials.new("_TmpMarksmanPants")
    mat_r_tmp = bpy.data.materials.new("_TmpMarksmanRig")
    mat_pk_tmp = bpy.data.materials.new("_TmpMarksmanPack")

    parka_lower = _extend_marksman_parka_skirt(bcr_mod, jacket_outer, pants_base, rig)
    bcr_mod.assign_mat(jacket_outer, mat_p_tmp)
    bcr_mod.assign_mat(collar_shirt, shared["collar"])
    if parka_lower is not None:
        bcr_mod.assign_mat(parka_lower, mat_p_tmp)
    l2_parka = bcr_mod.join_objects([p for p in (jacket_outer, collar_shirt, parka_lower) if p is not None], "L2_Parka_RaiderMarksman")
    _smart_uv_project(l2_parka, angle_deg=64.0, margin=0.025)
    bcr_mod.clean_bone_only_vgroups(l2_parka)
    v2.bind_multi_bone_gear(l2_parka, body_ref, rig, smooth_iters=3, smooth_factor=0.45)
    v2.add_compressed_undervest_shapekey(l2_parka, body_ref, default_value=0.0)

    # Woven dark-brown neck scarf seated BELOW chin (zero skin poke-through!)
    neck_scarf = _build_neck_wrap_or_balaclava(bcr_mod, body_ref, l2_parka, rig, shared["collar"], mode="scarf", name="L4_Scarf_Marksman")
    v2.bind_multi_bone_gear(neck_scarf, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    bcr_mod.assign_mat(head_obj, shared["skin"])
    bcr_mod.clean_bone_only_vgroups(head_obj)
    eye_parts = _build_eyes_compact(rig, shared["eye"])
    _prepare_hair_for_cap(hair_obj, rig, hair_dir, tex_dir)
    bcr_mod.assign_mat(hair_obj, shared["hair"])
    hair_obj.parent = None
    hair_obj.modifiers.clear()
    l0_obj = bcr_mod.join_objects([head_obj] + eye_parts + [hair_obj], "L0_Body_RaiderMarksman")
    l0_obj.parent = rig
    l0_obj.modifiers.new("Armature", "ARMATURE").object = rig

    cap_obj, goggles = _build_cc0_army_cap(bcr_mod, body_ref, rig, target_ratio=0.25, add_goggles=True, mat_visor=shared["visor"], mat_rubber=shared["rig"])
    # Use seamless olive-khaki material on cap (ZERO mismatched UV AO blotches!)
    bcr_mod.assign_mat(cap_obj, shared["hood"])
    l4_cap = bcr_mod.join_objects([cap_obj] + goggles, "L4_CapGoggles_Marksman")
    bcr_mod.bind_rigid_to_bones(l4_cap, rig, [("mixamorig:Head", 1.0)])

    rig_core, (z_bot, z_top) = _build_light_chest_rig(bcr_mod, l2_parka, rig, name="Marksman_RigCore", rear_pouch=False)
    bcr_mod.assign_mat(rig_core, mat_r_tmp)
    rig_pouches = _build_belt_and_pouches(
        bcr_mod, rig_core, l2_parka, rig,
        z_pouch=0.5 * (z_bot + z_top) - 0.012,
        pouch_xs=(-0.105, -0.048, 0.048, 0.105),
        pouch_size=(0.048, 0.036, 0.108),
        mat_pouch=shared["pack_leather"], mat_rig=shared["rig"], mat_brass=shared["brass"],
        include_belt=True, include_hip_pouches=False,
    )
    armband = _build_raider_armband(bcr_mod, l2_parka, rig, shared["amber"], side_prefix="Left", lerp_t=0.40, half_w=0.038)
    fl_pos = _find_chest_flashlight_mount_pos(rig, rig_core)
    fl_objs, lens_front = _build_chest_flashlight(bcr_mod, fl_pos, shared["metal"], shared["lamp"])

    # Slimmer Survival Backpack + clean olive bedroll (seamless Mat_Char_Raider_Collar/Rig, NO blotchy parka UV!)
    pack_obj, pack_extras = _build_cc0_backpack_for_role(
        bcr_mod, l2_parka, rig, "Quaternius_Backpack_Survival_CC0.glb",
        target_w=0.30, target_d=0.140, target_h=0.39,
        mat_strap=shared["rig"], mat_roll=shared["collar"], name="L4_Pack_Marksman",
    )
    bcr_mod.assign_mat(pack_obj, mat_pk_tmp)

    bcr_mod.assign_mat(pants_base, mat_pt_tmp)
    for cp in cargo_pockets:
        bcr_mod.assign_mat(cp, mat_pt_tmp)
    bcr_mod.assign_mat(boots_obj, shared["boot"])
    bcr_mod.assign_mat(gloves_obj, shared["pack_leather"])

    hide_list = [rig_core, armband, l4_cap, neck_scarf, pack_obj] + rig_pouches + fl_objs + pack_extras
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    for g in hide_list:
        g.hide_render = True

    mh_ao = os.path.join(suit_dir, "male_casualsuit05_ao.png")
    canvas_w = os.path.join(tex_dir, "T_Char_WaxedCanvas_Olive_Albedo.png")
    ripstop_w = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")
    leather_w = os.path.join(tex_dir, "T_Char_WornLeather_Rust_Albedo.png")

    _bake_role_tex_set(l2_parka, tex_dir, "T_Char_Raider_Marksman_Parka", (0.155, 0.175, 0.095), None, canvas_w, 1024, 512, 16, 0.28, 0.16, weave_strength=0.40)
    _bake_role_tex_set(pants_base, tex_dir, "T_Char_Raider_Marksman_Pants", (0.145, 0.125, 0.098), mh_ao, ripstop_w, 1024, 512, 16, 0.28, 0.14)
    for g in hide_list:
        g.hide_render = False
    _bake_role_tex_set(rig_core, tex_dir, "T_Char_Raider_Marksman_Rig", (0.125, 0.095, 0.070), None, leather_w, 1024, 512, 16, 0.26, 0.16)
    _bake_role_tex_set(pack_obj, tex_dir, "T_Char_Raider_Marksman_Pack", (0.140, 0.130, 0.095), None, canvas_w, 1024, 512, 16, 0.28, 0.18)

    mat_p = _make_role_material(bcr_mod, "Mat_Char_Raider_Marksman_Parka", tex_dir, "T_Char_Raider_Marksman_Parka", None, normal_strength=0.0, roughness=0.84)
    mat_pt = _make_role_material(bcr_mod, "Mat_Char_Raider_Marksman_Pants", tex_dir, "T_Char_Raider_Marksman_Pants", "T_Char_Raider_Firearm_Pants_Normal.png", normal_strength=0.72, roughness=0.84)
    mat_r = _make_role_material(bcr_mod, "Mat_Char_Raider_Marksman_Rig", tex_dir, "T_Char_Raider_Marksman_Rig", None, normal_strength=0.0, roughness=0.76)
    mat_pk = _make_role_material(bcr_mod, "Mat_Char_Raider_Marksman_Pack", tex_dir, "T_Char_Raider_Marksman_Pack", None, normal_strength=0.0, roughness=0.82)

    _swap_mat(l2_parka, mat_p_tmp, mat_p)
    _swap_mat(pants_base, mat_pt_tmp, mat_pt)
    for cp in cargo_pockets:
        _swap_mat(cp, mat_pt_tmp, mat_pt)
    _swap_mat(rig_core, mat_r_tmp, mat_r)
    _swap_mat(pack_obj, mat_pk_tmp, mat_pk)
    for tm in (mat_p_tmp, mat_pt_tmp, mat_r_tmp, mat_pk_tmp):
        bpy.data.materials.remove(tm)

    body_ref.hide_viewport = False
    l1_obj = bcr_mod.join_objects([pants_base] + cargo_pockets + [boots_obj, gloves_obj], "L1_Base_RaiderMarksman")
    v2.bind_multi_bone_gear(l1_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    fl_joined = bcr_mod.join_objects(fl_objs, "Marksman_ChestFlashlight")
    bcr_mod.bind_rigid_to_bones(fl_joined, rig, [("mixamorig:Spine2", 1.0)])
    l3_rig = bcr_mod.join_objects([rig_core] + rig_pouches + [armband], "L3_Rig_RaiderMarksman")
    v2.bind_multi_bone_gear(l3_rig, l2_parka, rig, smooth_iters=3, smooth_factor=0.50)

    l4_pack = bcr_mod.join_objects([pack_obj] + pack_extras, "L4_Pack_RaiderMarksman")
    bcr_mod.bind_rigid_to_bones(l4_pack, rig, [("mixamorig:Spine2", 1.0)])

    anchors = _build_hand_anchors(bcr_mod, rig, include_weapon_tip=False)
    anchors.append(_build_flashlight_anchor(bcr_mod, rig, "mixamorig:Spine2", lens_front))
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    bpy.data.objects.remove(body_ref, do_unlink=True)

    meshes = [l0_obj, l1_obj, l2_parka, l3_rig, fl_joined, l4_cap, neck_scarf, l4_pack]
    return {"rig": rig, "meshes": meshes, "anchors": anchors, "total_tris": sum(_count_tris(m) for m in meshes), "char_height": 1.83, "head_z": float(eye_l.z)}


# ---------------------------------------------------------------------------
# Role 4: Raider Leader (1.88m, High-Cut Helmet+RailLight, MOLLE Armor, Pack)
# ---------------------------------------------------------------------------

def build_raider_leader_v2_assembly(bcr_mod, tex_dir):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    body_ref, rig = v2.create_mpfb_human_keep_helpers(get_raider_leader_macro(), target_height=1.88)
    rig.name = "Char_Raider_Leader_Rig"
    body_ref.name = "_RefBody_MPFB"
    bcr_mod.set_smooth(body_ref, True)

    suit_obj, suit_dir = v2.load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit05", "Clothes")
    boots_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "shoes03", "Clothes")
    gloves_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "toigo_gloves_short", "Clothes")

    head_obj = v2.extract_masked_body_permanent(body_ref, rig, name="L0_HeadSkin", min_z_fallback=1.51)
    _trim_occluded_head_faces(head_obj, rig, mode="balaclava_helmet", collar_offset=-0.025)
    remove_helper_geometry(body_ref)

    jacket_outer, collar_shirt, pants_base = v2.split_casualsuit05_into_jacket_and_pants(suit_obj)
    _drape_top_over_pants_waist(jacket_outer, pants_base, flare_z=1.12, flare_amt=0.015)
    _decimate_clean(bcr_mod, boots_obj, 0.14)
    _decimate_clean(bcr_mod, gloves_obj, 0.14)
    _decimate_clean(bcr_mod, pants_base, 0.20)
    _decimate_clean(bcr_mod, jacket_outer, 0.21)
    _trim_glove_cuffs(gloves_obj, rig)
    cargo_pockets = _build_conformed_cargo_pockets(bcr_mod, pants_base, rig)

    shared = _get_shared_materials(bcr_mod, tex_dir)
    mat_j_tmp = bpy.data.materials.new("_TmpLeaderJacket")
    mat_p_tmp = bpy.data.materials.new("_TmpLeaderPants")
    mat_a_tmp = bpy.data.materials.new("_TmpLeaderArmor")
    mat_hl_tmp = bpy.data.materials.new("_TmpLeaderHelmet")
    mat_pk_tmp = bpy.data.materials.new("_TmpLeaderPack")

    neck_b = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    bib = _bevel_box(bcr_mod, "Leader_UndershirtBib", (0.125, 0.072, 0.095), loc=(0.0, -0.028, neck_b.z - 0.045), rot=(-0.14, 0.0, 0.0), bevel=0.008, segments=1, mat=shared["rig"])
    bcr_mod.assign_mat(jacket_outer, mat_j_tmp)
    bcr_mod.assign_mat(collar_shirt, shared["rig"])
    l2_jacket = bcr_mod.join_objects([jacket_outer, collar_shirt, bib], "L2_Jacket_RaiderLeader")
    bcr_mod.clean_bone_only_vgroups(l2_jacket)
    v2.bind_multi_bone_gear(l2_jacket, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    v2.add_compressed_undervest_shapekey(l2_jacket, body_ref, default_value=0.0)

    bcr_mod.assign_mat(head_obj, shared["skin"])
    bcr_mod.clean_bone_only_vgroups(head_obj)
    eye_parts = _build_eyes_compact(rig, shared["eye"])
    l0_obj = bcr_mod.join_objects([head_obj] + eye_parts, "L0_Body_RaiderLeader")
    l0_obj.parent = rig
    l0_obj.modifiers.new("Armature", "ARMATURE").object = rig

    # Balaclava stops cleanly below eyelids so menacing eyes show cleanly beneath high-cut helmet!
    balaclava = _build_neck_wrap_or_balaclava(bcr_mod, body_ref, l2_jacket, rig, shared["bandana"], mode="balaclava", name="L4_Balaclava_Leader")
    v2.bind_multi_bone_gear(balaclava, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    helmet_core, helmet_trim, lens_front = _build_leader_ballistic_helmet(bcr_mod, body_ref, rig, shared["amber"], shared["metal"], shared["lamp"])
    bcr_mod.assign_mat(helmet_core, mat_hl_tmp)

    armor_core, (tz0, _tz1) = _build_curved_plate_carrier(bcr_mod, l2_jacket, rig, variant="leader", name="Leader_ArmorCore")
    bcr_mod.assign_mat(armor_core, mat_a_tmp)
    armor_pouches = _build_belt_and_pouches(
        bcr_mod, armor_core, l2_jacket, rig,
        z_pouch=tz0 + 0.095, pouch_xs=(-0.092, 0.0, 0.092), pouch_size=(0.068, 0.044, 0.122),
        mat_pouch=shared["rig"], mat_rig=shared["rig"], mat_brass=shared["brass"],
        include_belt=True, include_hip_pouches=True,
    )
    radio_parts, pauldrons, arm_stripes = _build_leader_radio_and_pauldrons(
        bcr_mod, armor_core, l2_jacket, rig, shared["rig"], shared["metal"], shared["amber"]
    )

    knee_pads = _build_raider_knee_pads(bcr_mod, pants_base, rig, shared["rig"])
    drop_holster = _build_leader_drop_leg_holster(bcr_mod, pants_base, rig, shared["rig"])
    bcr_mod.assign_mat(pants_base, mat_p_tmp)
    for cp in cargo_pockets:
        bcr_mod.assign_mat(cp, mat_p_tmp)
    bcr_mod.assign_mat(boots_obj, shared["boot"])
    bcr_mod.assign_mat(gloves_obj, shared["rig"])

    pack_obj, pack_extras = _build_cc0_backpack_for_role(
        bcr_mod, l2_jacket, rig, "Quaternius_Backpack_Detail_CC0.glb",
        target_w=0.34, target_d=0.165, target_h=0.41,
        mat_strap=shared["rig"], mat_roll=shared["rig"], name="L4_Pack_LeaderCore",
    )
    bcr_mod.assign_mat(pack_obj, mat_pk_tmp)

    hide_list = [armor_core, helmet_core, helmet_trim, balaclava, pack_obj] + armor_pouches + radio_parts + pauldrons + arm_stripes + knee_pads + drop_holster + pack_extras
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    for g in hide_list:
        g.hide_render = True

    mh_ao = os.path.join(suit_dir, "male_casualsuit05_ao.png")
    canvas_w = os.path.join(tex_dir, "T_Char_WaxedCanvas_Olive_Albedo.png")
    ripstop_w = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")
    cordura_w = os.path.join(tex_dir, "T_Char_CorduraNylon_Slate_Albedo.png")

    _bake_role_tex_set(l2_jacket, tex_dir, "T_Char_Raider_Leader_Jacket", (0.085, 0.092, 0.080), mh_ao, canvas_w, 1024, 512, 16, 0.28, 0.16)
    _bake_role_tex_set(pants_base, tex_dir, "T_Char_Raider_Leader_Pants", (0.068, 0.072, 0.068), mh_ao, ripstop_w, 1024, 512, 16, 0.28, 0.14)
    for g in hide_list:
        g.hide_render = False
    _bake_role_tex_set(armor_core, tex_dir, "T_Char_Raider_Leader_Armor", (0.088, 0.094, 0.082), None, cordura_w, 1024, 512, 16, 0.28, 0.20)
    _bake_role_tex_set(helmet_core, tex_dir, "T_Char_Raider_Leader_Helmet", (0.048, 0.052, 0.054), None, cordura_w, 1024, 512, 16, 0.24, 0.22)
    _bake_role_tex_set(pack_obj, tex_dir, "T_Char_Raider_Leader_Pack", (0.092, 0.098, 0.086), None, cordura_w, 1024, 512, 16, 0.28, 0.18)

    mat_j = _make_role_material(bcr_mod, "Mat_Char_Raider_Leader_Jacket", tex_dir, "T_Char_Raider_Leader_Jacket", "T_Char_Raider_Firearm_Parka_Normal.png", normal_strength=0.75, roughness=0.78)
    mat_p = _make_role_material(bcr_mod, "Mat_Char_Raider_Leader_Pants", tex_dir, "T_Char_Raider_Leader_Pants", "T_Char_Raider_Firearm_Pants_Normal.png", normal_strength=0.72, roughness=0.82)
    mat_a = _make_role_material(bcr_mod, "Mat_Char_Raider_Leader_Armor", tex_dir, "T_Char_Raider_Leader_Armor", None, normal_strength=0.0, metallic=0.06, roughness=0.70)
    mat_hl = _make_role_material(bcr_mod, "Mat_Char_Raider_Leader_Helmet", tex_dir, "T_Char_Raider_Leader_Helmet", None, normal_strength=0.0, metallic=0.14, roughness=0.58)
    mat_pk = _make_role_material(bcr_mod, "Mat_Char_Raider_Leader_Pack", tex_dir, "T_Char_Raider_Leader_Pack", None, normal_strength=0.0, metallic=0.04, roughness=0.74)

    _swap_mat(l2_jacket, mat_j_tmp, mat_j)
    _swap_mat(pants_base, mat_p_tmp, mat_p)
    for cp in cargo_pockets:
        _swap_mat(cp, mat_p_tmp, mat_p)
    _swap_mat(armor_core, mat_a_tmp, mat_a)
    _swap_mat(helmet_core, mat_hl_tmp, mat_hl)
    _swap_mat(pack_obj, mat_pk_tmp, mat_pk)
    for tm in (mat_j_tmp, mat_p_tmp, mat_a_tmp, mat_hl_tmp, mat_pk_tmp):
        bpy.data.materials.remove(tm)

    body_ref.hide_viewport = False
    l1_obj = bcr_mod.join_objects([pants_base] + cargo_pockets + knee_pads + drop_holster + [boots_obj, gloves_obj], "L1_Base_RaiderLeader")
    v2.bind_multi_bone_gear(l1_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    l3_armor = bcr_mod.join_objects([armor_core] + armor_pouches + pauldrons + arm_stripes, "L3_Armor_RaiderLeader")
    v2.bind_multi_bone_gear(l3_armor, l2_jacket, rig, smooth_iters=3, smooth_factor=0.50)

    radio_joined = bcr_mod.join_objects(radio_parts, "Leader_RadioSet")
    bcr_mod.bind_rigid_to_bones(radio_joined, rig, [("mixamorig:Spine2", 1.0)])
    l4_helmet = bcr_mod.join_objects([helmet_core, helmet_trim], "L4_Helmet_RaiderLeader")
    bcr_mod.bind_rigid_to_bones(l4_helmet, rig, [("mixamorig:Head", 1.0)])
    l4_pack = bcr_mod.join_objects([pack_obj] + pack_extras, "L4_Pack_RaiderLeader")
    bcr_mod.bind_rigid_to_bones(l4_pack, rig, [("mixamorig:Spine2", 1.0)])

    anchors = _build_hand_anchors(bcr_mod, rig, include_weapon_tip=False)
    anchors.append(_build_flashlight_anchor(bcr_mod, rig, "mixamorig:Head", lens_front))
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    bpy.data.objects.remove(body_ref, do_unlink=True)

    meshes = [l0_obj, l1_obj, l2_jacket, l3_armor, radio_joined, balaclava, l4_helmet, l4_pack]
    return {"rig": rig, "meshes": meshes, "anchors": anchors, "total_tris": sum(_count_tris(m) for m in meshes), "char_height": 1.88, "head_z": float(eye_l.z)}


def main():
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--tex", default=os.path.abspath("Assets/_Project/Art/Textures/Characters"))
    parser.add_argument("--preview", default=os.path.abspath("Docs/Art/Characters/V2/Raiders"))
    parser.add_argument("--only", default="all", choices=["scout", "breacher", "marksman", "leader", "all"])
    args = parser.parse_args(argv)
    if _HERE not in sys.path:
        sys.path.insert(0, _HERE)
    import build_characters_rigged as bcr
    for key, fn, prefix in (
        ("scout", build_raider_scout_v2_assembly, "Preview_Raider_Scout"),
        ("breacher", build_raider_breacher_v2_assembly, "Preview_Raider_Breacher"),
        ("marksman", build_raider_marksman_v2_assembly, "Preview_Raider_Marksman"),
        ("leader", build_raider_leader_v2_assembly, "Preview_Raider_Leader"),
    ):
        if args.only in (key, "all"):
            res = fn(bcr, args.tex)
            print(f"\n=== [ZSE RAIDER {key.upper()} V2] total_tris={res['total_tris']} height={res['char_height']}m ===")
            if args.preview:
                bcr.render_preview_views(args.preview, prefix, pose_frame=1, char_height=res["char_height"], head_z=res["head_z"])


if __name__ == "__main__":
    main()
