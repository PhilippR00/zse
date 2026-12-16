"""
ZSE Sprint-4 Blender 5.0 Weapons & Modular Attachments Builder (Single FBX Owner)
================================================================================
Single-owner generator for all First-Person Hero weapon viewmodels, 3rd-Person World
weapon meshes (no FP arms), and modular attachments under:
  Assets/_Project/Art/Models/CharactersAndWeapons/

Never touches rigged MPFB Phase-2A/2B character FBX assets
(those are owned exclusively by build_characters_rigged.py & char_phase2b_builders.py).

Coordinate mapping (Blender -> Unity with axis_forward='-Z', axis_up='Y', bake_space_transform=True):
  Unity (ux, uy, uz) = (-bx, bz, -by)
  - Firearms (+ Hero/World) & Mods: +Y = barrel forward (-Z in Unity), +Z = up (+Y in Unity)
  - Melee Hero viewmodels: angled forward/up (-0.34 rad X) matching WP_Crowbar_Hero.fbx framing
  - Melee World weapons: shaft along +Z (+Y in Unity), grip near (0,0,0) for SurvivorAppearanceRig

Usage:
  blender --background --python Tools/Blender/build_fp_weapons.py -- [out_dir]
  blender --background --python Tools/Blender/build_fp_weapons.py -- --only pistol_9mm [out_dir]
  blender --background --python Tools/Blender/build_fp_weapons.py -- --only carbine_556_world [out_dir]
  blender --background --python Tools/Blender/build_fp_weapons.py -- --only mod_suppressor [out_dir]
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler


# Clean-Gritty Stylized PBR material presets aligned with ZseArtPalette (0x plaster normal maps)
MAT_PRESETS = {
    "Mat_WeaponSteel": {
        "rgba": (0.28, 0.30, 0.33, 1.0),
        "metallic": 0.85,
        "roughness": 0.32,
    },
    "Mat_MetalDark": {
        "rgba": (0.11, 0.13, 0.15, 1.0),
        "metallic": 0.72,
        "roughness": 0.40,
    },
    "Mat_WeaponGrip": {
        "rgba": (0.09, 0.10, 0.12, 1.0),
        "metallic": 0.08,
        "roughness": 0.70,
    },
    "Mat_WeaponAccentRed": {
        "rgba": (0.56, 0.12, 0.09, 1.0),
        "metallic": 0.32,
        "roughness": 0.46,
    },
    "Mat_Trim_WarmWood": {
        "rgba": (0.44, 0.27, 0.14, 1.0),
        "metallic": 0.0,
        "roughness": 0.60,
    },
    "Mat_RubberDark": {
        "rgba": (0.06, 0.07, 0.08, 1.0),
        "metallic": 0.0,
        "roughness": 0.78,
    },
    "Mat_SurvivorJacket": {
        "rgba": (0.14, 0.20, 0.14, 1.0),
        "metallic": 0.0,
        "roughness": 0.85,
    },
    "Mat_WindowDark": {
        "rgba": (0.03, 0.05, 0.08, 1.0),
        "metallic": 0.25,
        "roughness": 0.12,
    },
    "Mat_TritiumSight": {
        "rgba": (0.45, 0.90, 0.53, 1.0),
        "metallic": 0.0,
        "roughness": 0.30,
        "emission": (0.45, 0.90, 0.53, 1.0),
        "emission_strength": 3.2,
    },
    "Mat_EmissiveRedCross": {
        "rgba": (0.85, 0.14, 0.10, 1.0),
        "metallic": 0.0,
        "roughness": 0.25,
        "emission": (0.90, 0.16, 0.10, 1.0),
        "emission_strength": 4.0,
    },
    "Mat_LampEmissive": {
        "rgba": (1.00, 0.92, 0.78, 1.0),
        "metallic": 0.0,
        "roughness": 0.20,
        "emission": (1.00, 0.90, 0.72, 1.0),
        "emission_strength": 3.0,
    },
}


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_material(name: str, rgba=(0.5, 0.5, 0.5, 1.0)):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            preset = MAT_PRESETS.get(name)
            if preset:
                bsdf.inputs["Base Color"].default_value = preset["rgba"]
                if "Metallic" in bsdf.inputs:
                    bsdf.inputs["Metallic"].default_value = preset.get("metallic", 0.0)
                if "Roughness" in bsdf.inputs:
                    bsdf.inputs["Roughness"].default_value = preset.get("roughness", 0.5)
                if "emission" in preset and "Emission Color" in bsdf.inputs:
                    bsdf.inputs["Emission Color"].default_value = preset["emission"]
                if "emission_strength" in preset and "Emission Strength" in bsdf.inputs:
                    bsdf.inputs["Emission Strength"].default_value = preset["emission_strength"]
            else:
                bsdf.inputs["Base Color"].default_value = rgba
    return mat


def assign_material(obj, mat_name: str, rgba=(0.5, 0.5, 0.5, 1.0)):
    mat = get_or_create_material(mat_name, rgba)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat


def apply_box_uv(obj, texel_scale=1.2):
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
    for face in bm.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x * texel_scale, co.y * texel_scale
            elif ax >= ay and ax >= az:
                u, v = co.y * texel_scale, co.z * texel_scale
            else:
                u, v = co.x * texel_scale, co.z * texel_scale
            loop[uv_layer].uv = (u, v)
    bm.to_mesh(mesh)
    bm.free()


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", bevel=0.012, uv_scale=2.5):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_tapered_cylinder(name, r1, r2, depth, segments=12, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", smooth=True, uv_scale=2.5):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=r1, radius2=r2, depth=depth)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    for poly in obj.data.polygons:
        poly.use_smooth = smooth
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_cylinder(name, radius, depth, segments=12, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", smooth=True, uv_scale=2.5):
    return make_tapered_cylinder(name, radius, radius, depth, segments=segments, loc=loc, rot=rot, mat=mat, smooth=smooth, uv_scale=uv_scale)


def make_wedge(name, size_xyz, taper_top_x=0.12, taper_top_y=0.75, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_WeaponSteel", uv_scale=3.0):
    """Creates a clean tapered blade/axe wedge centered at local origin, narrowing along +Z or +Y."""
    sx, sy, sz = size_xyz[0] * 0.5, size_xyz[1] * 0.5, size_xyz[2] * 0.5
    tx, ty = sx * taper_top_x, sy * taper_top_y
    bm = bmesh.new()
    v0 = bm.verts.new((-sx, -sy, -sz))
    v1 = bm.verts.new((sx, -sy, -sz))
    v2 = bm.verts.new((sx, sy, -sz))
    v3 = bm.verts.new((-sx, sy, -sz))
    v4 = bm.verts.new((-tx, -ty, sz))
    v5 = bm.verts.new((tx, -ty, sz))
    v6 = bm.verts.new((tx, ty, sz))
    v7 = bm.verts.new((-tx, ty, sz))
    bm.faces.new((v0, v3, v2, v1))
    bm.faces.new((v4, v5, v6, v7))
    bm.faces.new((v0, v1, v5, v4))
    bm.faces.new((v1, v2, v6, v5))
    bm.faces.new((v2, v3, v7, v6))
    bm.faces.new((v3, v0, v4, v7))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def join_and_export(objs, filepath, mesh_name, anchors=None):
    """Joins mesh parts into one multi-material mesh at origin (0,0,0), preserves child Anchor_* Empties, and exports Unity FBX."""
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    active = bpy.context.view_layer.objects.active
    active.name = mesh_name
    active.data.name = mesh_name + "_Mesh"
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

    # Guarantee explicit "UVMap" layer on the final joined mesh
    if not active.data.uv_layers.get("UVMap"):
        apply_box_uv(active, 2.5)

    anchor_objs = []
    if anchors:
        for anc_name, (loc, rot) in anchors.items():
            emp = bpy.data.objects.new(anc_name, None)
            emp.empty_display_type = 'ARROWS'
            emp.empty_display_size = 0.03
            bpy.context.collection.objects.link(emp)
            emp.parent = active
            emp.location = Vector(loc)
            emp.rotation_euler = Euler(rot, 'XYZ')
            anchor_objs.append(emp)

    bpy.ops.object.select_all(action='DESELECT')
    active.select_set(True)
    for emp in anchor_objs:
        emp.select_set(True)
    bpy.context.view_layer.objects.active = active

    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        object_types={'MESH', 'EMPTY'},
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z',
        axis_up='Y',
        use_mesh_modifiers=True,
        mesh_smooth_type='FACE',
        bake_space_transform=True,
        path_mode='AUTO',
    )
    anc_info = f", anchors={[e.name for e in anchor_objs]}" if anchor_objs else ""
    print(f"[ZSE FP WEAPONS] Exported {filepath} (verts={len(active.data.vertices)}, mats={len(active.data.materials)}{anc_info})")


# ---------------------------------------------------------------------------
# Shared Gloved FP Arm / Hand Helpers (matching Crowbar & Pistol framing)
# ---------------------------------------------------------------------------

def make_connected_arm_segment(name, start_pos, end_pos, r_start, r_end, mat, segments=12):
    """Creates a tapered cylinder aligned precisely from start_pos to end_pos so wrist/cuff/sleeve never gap."""
    p0 = Vector(start_pos)
    p1 = Vector(end_pos)
    vec = p1 - p0
    length = max(0.01, vec.length)
    mid = (p0 + p1) * 0.5
    rot = Vector((0.0, 0.0, 1.0)).rotation_difference(vec.normalized()).to_euler('XYZ')
    return make_tapered_cylinder(name, r_start, r_end, length, segments, tuple(mid), tuple(rot), mat)


def make_melee_right_arm():
    """Gloved right fist & forearm matching WP_Crowbar_Hero.fbx framing."""
    return [
        make_box("GlovedFist", (0.088, 0.105, 0.095), (0.01, 0.02, 0.05), (-0.28, 0.12, 0), "Mat_RubberDark", bevel=0.024),
        make_box("ThumbWrap", (0.035, 0.065, 0.038), (-0.038, 0.04, 0.08), (0.2, 0.4, 0), "Mat_RubberDark", bevel=0.012),
        make_tapered_cylinder("WristCuff", 0.050, 0.044, 0.08, 12, (0.05, -0.05, -0.02), (0.88, -0.35, 0), "Mat_MetalDark"),
        make_tapered_cylinder("JacketForearm", 0.072, 0.056, 0.38, 12, (0.14, -0.24, -0.14), (1.02, -0.38, 0), "Mat_SurvivorJacket"),
    ]


def make_firearm_right_hand():
    """Gloved right trigger hand & forearm matching WP_Pistol9mm_Hero.fbx framing."""
    return [
        make_box("RightHandGrip", (0.066, 0.082, 0.086), (0.004, -0.014, -0.038), (-0.18, 0, 0), "Mat_RubberDark", bevel=0.014),
        make_connected_arm_segment("RightWristCuff", (0.012, -0.048, -0.064), (0.036, -0.092, -0.084), 0.038, 0.044, "Mat_MetalDark"),
        make_connected_arm_segment("RightForearm", (0.032, -0.084, -0.080), (0.145, -0.360, -0.215), 0.046, 0.068, "Mat_SurvivorJacket"),
    ]


def make_rifle_left_support_hand(hand_loc=(-0.018, 0.215, 0.030), elbow_loc=(-0.220, -0.220, -0.200)):
    """Gloved left support hand cradling the forend, with cuff & sleeve connected seamlessly to elbow_loc."""
    hx, hy, hz = hand_loc
    wrist_pos = (hx - 0.018, hy - 0.030, hz - 0.020)
    cuff_end = (hx - 0.044, hy - 0.082, hz - 0.048)
    forearm_start = (hx - 0.038, hy - 0.072, hz - 0.042)
    return [
        # Tactile gloved palm & wrapped fingers hugging the underside/left of the forend (no bulbous sphere)
        make_box("LeftSupportHand", (0.052, 0.076, 0.042), (hx, hy, hz - 0.012), (-0.06, 0.14, 0.08), "Mat_RubberDark", bevel=0.008),
        make_box("LeftFingerWrap", (0.036, 0.062, 0.030), (hx + 0.018, hy + 0.006, hz + 0.004), (0.04, 0.08, 0.04), "Mat_RubberDark", bevel=0.006),
        make_box("LeftThumbWrap", (0.022, 0.050, 0.024), (hx - 0.018, hy + 0.006, hz + 0.018), (0.12, 0.26, 0.08), "Mat_RubberDark", bevel=0.005),
        make_connected_arm_segment("LeftWristCuff", wrist_pos, cuff_end, 0.034, 0.042, "Mat_MetalDark"),
        make_connected_arm_segment("LeftForearm", forearm_start, elbow_loc, 0.044, 0.066, "Mat_SurvivorJacket"),
    ]


def make_picatinny_rail(prefix, length_y, loc=(0, 0, 0), mat="Mat_WeaponSteel", width_x=0.021, height_z=0.008):
    """Low-poly stylized Picatinny rail spine with cross-slot ridges."""
    parts = [make_box(f"{prefix}_Spine", (width_x, length_y, height_z), loc, mat=mat, bevel=0.0015, uv_scale=4.0)]
    step = 0.014
    count = max(2, int((length_y - 0.012) / step))
    start_y = loc[1] - ((count - 1) * step * 0.5)
    for i in range(count):
        parts.append(make_box(f"{prefix}_Tooth_{i}", (width_x + 0.002, 0.007, height_z * 0.55), (loc[0], start_y + i * step, loc[2] + height_z * 0.35), mat="Mat_MetalDark", bevel=0.001, uv_scale=4.0))
    return parts


# ---------------------------------------------------------------------------
# 1. CROWBAR (Melee Hero + World)
# ---------------------------------------------------------------------------

def build_fp_crowbar(out_dir):
    """First-person forged octagonal steel crowbar with welded ClawBridge & gloved forearm."""
    clear_scene()
    objs = [
        make_tapered_cylinder("CrowbarShaftLower", 0.018, 0.017, 0.34, 8, (0, 0.04, 0.12), (-0.34, 0, 0), "Mat_WeaponGrip"),
        make_tapered_cylinder("CrowbarShaftMid", 0.017, 0.016, 0.34, 8, (0, 0.16, 0.42), (-0.34, 0, 0), "Mat_WeaponAccentRed"),
        make_tapered_cylinder("ClawNeck1", 0.016, 0.016, 0.11, 8, (0, 0.25, 0.60), (-0.82, 0, 0), "Mat_WeaponSteel"),
        make_tapered_cylinder("ClawNeck2", 0.016, 0.015, 0.11, 8, (0, 0.33, 0.64), (-1.45, 0, 0), "Mat_WeaponSteel"),
        make_box("ClawBridge", (0.044, 0.036, 0.016), (0.0, 0.388, 0.640), (-0.35, 0, 0), "Mat_WeaponSteel", bevel=0.003),
        make_box("ClawProng_L", (0.014, 0.072, 0.013), (-0.014, 0.424, 0.618), (-0.58, 0, 0), "Mat_WeaponSteel", bevel=0.003),
        make_box("ClawProng_R", (0.014, 0.072, 0.013), (0.014, 0.424, 0.618), (-0.58, 0, 0), "Mat_WeaponSteel", bevel=0.003),
        make_box("ChiselEnd", (0.032, 0.055, 0.014), (0, -0.02, -0.06), (0.35, 0, 0), "Mat_WeaponSteel", bevel=0.003),
    ]
    objs.extend(make_melee_right_arm())
    join_and_export(objs, os.path.join(out_dir, "WP_Crowbar_Hero.fbx"), "WP_Crowbar_Hero")


def build_world_crowbar(out_dir):
    """3rd-person world crowbar mesh (no FP arms), shaft along +Z for SurvivorAppearanceRig."""
    clear_scene()
    objs = [
        make_tapered_cylinder("CB_ShaftLower", 0.015, 0.014, 0.28, 8, (0, 0, -0.14), (0, 0, 0), "Mat_WeaponGrip"),
        make_tapered_cylinder("CB_ShaftUpper", 0.014, 0.013, 0.30, 8, (0, 0, 0.14), (0, 0, 0), "Mat_WeaponAccentRed"),
        make_tapered_cylinder("CB_ClawNeck1", 0.014, 0.013, 0.11, 8, (0, 0.025, 0.300), (-0.62, 0, 0), "Mat_WeaponSteel"),
        make_tapered_cylinder("CB_ClawNeck2", 0.013, 0.012, 0.10, 8, (0, 0.082, 0.332), (-1.35, 0, 0), "Mat_WeaponSteel"),
        make_box("CB_ClawBridge", (0.038, 0.040, 0.014), (0, 0.130, 0.316), (-0.32, 0, 0), "Mat_WeaponSteel", bevel=0.003),
        make_box("CB_ClawProng_L", (0.012, 0.064, 0.012), (-0.012, 0.160, 0.294), (-0.50, 0, 0), "Mat_WeaponSteel", bevel=0.002),
        make_box("CB_ClawProng_R", (0.012, 0.064, 0.012), (0.012, 0.160, 0.294), (-0.50, 0, 0), "Mat_WeaponSteel", bevel=0.002),
        make_box("CB_ChiselEnd", (0.028, 0.012, 0.065), (0, -0.005, -0.295), (-0.32, 0, 0), "Mat_WeaponSteel", bevel=0.003),
    ]
    join_and_export(objs, os.path.join(out_dir, "WP_Crowbar_World.fbx"), "WP_Crowbar_World")


# ---------------------------------------------------------------------------
# 2. COMBAT KNIFE (Melee Hero + World)
# ---------------------------------------------------------------------------

def _make_combat_knife_parts(tilt_x=0.0, offset=(0.0, 0.0, 0.0)):
    """Builds tactical combat knife parts; tilt_x=-0.34 for FP Hero framing, 0.0 for upright World (+Z)."""
    rot = Euler((tilt_x, 0.0, 0.0), 'XYZ')
    base = Vector(offset)

    def xf(lx, ly, lz, r_extra=(0.0, 0.0, 0.0)):
        v = Vector((lx, ly, lz))
        v.rotate(rot)
        p = base + v
        er = Euler((tilt_x + r_extra[0], r_extra[1], r_extra[2]), 'XYZ')
        return (p.x, p.y, p.z), (er.x, er.y, er.z)

    parts = []
    # Pommel & stacked tactical ribbed handle
    p, r = xf(0, 0, -0.068)
    parts.append(make_box("KnifePommel", (0.022, 0.032, 0.018), p, r, "Mat_WeaponSteel", bevel=0.003, uv_scale=4.0))
    p, r = xf(0, 0, 0.005)
    parts.append(make_box("KnifeGripCore", (0.020, 0.030, 0.125), p, r, "Mat_WeaponGrip", bevel=0.005, uv_scale=4.0))
    for i in range(5):
        p, r = xf(0, 0, -0.040 + i * 0.022)
        parts.append(make_box(f"KnifeGripRib_{i}", (0.024, 0.034, 0.009), p, r, "Mat_RubberDark", bevel=0.002, uv_scale=4.0))

    # Double tactical crossguard
    p, r = xf(0, 0, 0.072)
    parts.append(make_box("KnifeGuard", (0.026, 0.058, 0.012), p, r, "Mat_MetalDark", bevel=0.002, uv_scale=4.0))

    # Full-tang tactical clip-point blade + dark fuller
    p, r = xf(0, 0.004, 0.145)
    parts.append(make_box("KnifeBladeBody", (0.007, 0.034, 0.138), p, r, "Mat_WeaponSteel", bevel=0.002, uv_scale=4.0))
    p, r = xf(0, -0.010, 0.148)
    parts.append(make_box("KnifeBladeSpine", (0.009, 0.010, 0.132), p, r, "Mat_MetalDark", bevel=0.001, uv_scale=4.0))
    for sx in (-0.0032, 0.0032):
        p, r = xf(sx, 0.001, 0.140)
        parts.append(make_box(f"KnifeFuller_{sx:.3f}", (0.002, 0.009, 0.095), p, r, "Mat_MetalDark", bevel=0.0005, uv_scale=4.0))
    # Tapered clip-point tip
    p, r = xf(0, 0.002, 0.238)
    parts.append(make_wedge("KnifeBladeTip", (0.007, 0.032, 0.052), taper_top_x=0.15, taper_top_y=0.08, loc=p, rot=r, mat="Mat_WeaponSteel", uv_scale=4.0))
    return parts


def build_fp_combat_knife(out_dir):
    clear_scene()
    objs = _make_combat_knife_parts(tilt_x=-0.34, offset=(0.0, 0.04, 0.09))
    objs.extend(make_melee_right_arm())
    join_and_export(objs, os.path.join(out_dir, "WP_CombatKnife_Hero.fbx"), "WP_CombatKnife_Hero")


def build_world_combat_knife(out_dir):
    clear_scene()
    objs = _make_combat_knife_parts(tilt_x=0.0, offset=(0.0, 0.0, 0.0))
    join_and_export(objs, os.path.join(out_dir, "WP_CombatKnife_World.fbx"), "WP_CombatKnife_World")


# ---------------------------------------------------------------------------
# 3. FIRE AXE (Melee Hero + World)
# ---------------------------------------------------------------------------

def _make_fire_axe_parts(tilt_x=0.0, offset=(0.0, 0.0, 0.0)):
    """Builds firefighter axe (weathered red steel head + rear pick + hickory handle)."""
    rot = Euler((tilt_x, 0.0, 0.0), 'XYZ')
    base = Vector(offset)

    def xf(lx, ly, lz, r_extra=(0.0, 0.0, 0.0)):
        v = Vector((lx, ly, lz))
        v.rotate(rot)
        p = base + v
        er = Euler((tilt_x + r_extra[0], r_extra[1], r_extra[2]), 'XYZ')
        return (p.x, p.y, p.z), (er.x, er.y, er.z)

    parts = []
    # Contoured hickory handle
    p, r = xf(0, 0, -0.10)
    parts.append(make_box("AxeGripKnob", (0.032, 0.048, 0.042), p, r, "Mat_RubberDark", bevel=0.008, uv_scale=3.0))
    p, r = xf(0, 0, 0.02)
    parts.append(make_box("AxeGripSleeve", (0.028, 0.038, 0.22), p, r, "Mat_RubberDark", bevel=0.006, uv_scale=3.0))
    p, r = xf(0, 0, 0.30)
    parts.append(make_box("AxeHaftWood", (0.026, 0.038, 0.42), p, r, "Mat_Trim_WarmWood", bevel=0.006, uv_scale=2.2))

    # Steel collar + red painted firefighter axe head + honed cutting edge + rear spike
    p, r = xf(0, 0, 0.485)
    parts.append(make_box("AxeHeadCollar", (0.036, 0.062, 0.068), p, r, "Mat_MetalDark", bevel=0.004, uv_scale=3.5))
    p, r = xf(0, 0.052, 0.515)
    parts.append(make_box("AxeHeadBody", (0.032, 0.125, 0.098), p, r, "Mat_WeaponAccentRed", bevel=0.005, uv_scale=3.0))
    p, r = xf(0, 0.128, 0.515, (math.pi * 0.5, 0.0, 0.0))
    parts.append(make_wedge("AxeCuttingBit", (0.030, 0.126, 0.058), taper_top_x=0.14, taper_top_y=1.12, loc=p, rot=r, mat="Mat_WeaponSteel", uv_scale=3.5))
    # Rear breaching spike/pick (seated solidly into collar)
    p, r = xf(0, -0.055, 0.516, (-math.pi * 0.52, 0.0, 0.0))
    parts.append(make_wedge("AxeRearPick", (0.026, 0.036, 0.105), taper_top_x=0.22, taper_top_y=0.28, loc=p, rot=r, mat="Mat_WeaponSteel", uv_scale=3.5))
    return parts


def build_fp_fire_axe(out_dir):
    clear_scene()
    objs = _make_fire_axe_parts(tilt_x=-0.34, offset=(0.0, 0.03, 0.06))
    objs.extend(make_melee_right_arm())
    # Add left stabilizing hand gripping further up the axe haft, seamlessly connected to cuff & sleeve
    objs.extend([
        make_box("LeftAxeHand", (0.058, 0.074, 0.058), (-0.018, 0.095, 0.235), (-0.30, 0.22, 0.12), "Mat_RubberDark", bevel=0.010),
        make_connected_arm_segment("LeftAxeWristCuff", (-0.034, 0.066, 0.212), (-0.062, 0.016, 0.175), 0.034, 0.042, "Mat_MetalDark"),
        make_connected_arm_segment("LeftAxeForearm", (-0.056, 0.026, 0.182), (-0.250, -0.240, -0.140), 0.044, 0.066, "Mat_SurvivorJacket"),
    ])
    join_and_export(objs, os.path.join(out_dir, "WP_FireAxe_Hero.fbx"), "WP_FireAxe_Hero")


def build_world_fire_axe(out_dir):
    clear_scene()
    objs = _make_fire_axe_parts(tilt_x=0.0, offset=(0.0, 0.0, -0.12))
    join_and_export(objs, os.path.join(out_dir, "WP_FireAxe_World.fbx"), "WP_FireAxe_World")


# ---------------------------------------------------------------------------
# 4. 9MM PISTOL (Firearm Hero + World, UnderRailLight REMOVED, 4 Anchors)
# ---------------------------------------------------------------------------

PISTOL_ANCHORS = {
    "Anchor_Muzzle": ((0.0, 0.236, 0.054), (0.0, 0.0, 0.0)),
    "Anchor_Optic": ((0.0, 0.048, 0.075), (0.0, 0.0, 0.0)),
    "Anchor_Mag": ((0.0, -0.023, -0.114), (-0.22, 0.0, 0.0)),
    "Anchor_Rail": ((0.0, 0.165, 0.005), (0.0, 0.0, 0.0)),
}


def _make_pistol_parts():
    parts = [
        make_box("SlideMain", (0.040, 0.245, 0.044), (0, 0.095, 0.052), mat="Mat_WeaponSteel", bevel=0.006, uv_scale=4.0),
        make_cylinder("BarrelTip", 0.010, 0.026, 12, (0, 0.222, 0.054), (math.pi * 0.5, 0, 0), "Mat_MetalDark"),
        make_cylinder("MuzzleBore", 0.007, 0.006, 10, (0, 0.234, 0.054), (math.pi * 0.5, 0, 0), "Mat_WindowDark"),
        make_box("FrontSightPost", (0.007, 0.014, 0.014), (0, 0.205, 0.078), mat="Mat_MetalDark", bevel=0.001),
        make_box("FrontTritiumDot", (0.005, 0.004, 0.005), (0, 0.197, 0.080), mat="Mat_TritiumSight", bevel=0.001),
        make_box("LowerReceiver", (0.036, 0.225, 0.028), (0, 0.085, 0.020), mat="Mat_WeaponGrip", bevel=0.004),
        make_box("PistolGrip", (0.035, 0.058, 0.125), (0, -0.008, -0.048), (-0.22, 0, 0), mat="Mat_WeaponGrip", bevel=0.006),
        make_box("MagBase", (0.039, 0.064, 0.016), (0, -0.022, -0.112), (-0.22, 0, 0), mat="Mat_MetalDark", bevel=0.003),
        make_box("TriggerGuardBot", (0.016, 0.064, 0.010), (0, 0.056, -0.022), mat="Mat_WeaponGrip", bevel=0.002),
        make_box("TriggerGuardFront", (0.016, 0.010, 0.036), (0, 0.086, -0.004), mat="Mat_WeaponGrip", bevel=0.002),
        make_box("Trigger", (0.006, 0.012, 0.024), (0, 0.048, -0.002), (0.3, 0, 0), mat="Mat_WeaponSteel", bevel=0.001),
    ]
    # Clean under-barrel picatinny rail notches (replaces baked-in UnderRailLight)
    for idx in range(3):
        parts.append(make_box(f"UnderRailSlot_{idx}", (0.028, 0.010, 0.006), (0, 0.145 + idx * 0.020, 0.005), mat="Mat_MetalDark", bevel=0.001))
    for idx in range(5):
        parts.append(make_box(f"Serration_{idx}", (0.043, 0.006, 0.030), (0, -0.012 + idx * 0.012, 0.052), mat="Mat_MetalDark", bevel=0.001))
    for sx in (-0.011, 0.011):
        parts.append(make_box(f"RearSightBlade_{sx:.3f}", (0.008, 0.012, 0.012), (sx, -0.016, 0.078), mat="Mat_MetalDark", bevel=0.001))
        parts.append(make_box(f"RearTritiumDot_{sx:.3f}", (0.004, 0.004, 0.004), (sx, -0.022, 0.079), mat="Mat_TritiumSight", bevel=0.001))
    return parts


def build_fp_pistol_9mm(out_dir):
    """First-person European 9mm service pistol with modular Anchor_* empties & gloved hands."""
    clear_scene()
    objs = _make_pistol_parts()
    objs.extend(make_firearm_right_hand())
    objs.extend([
        make_box("LeftSupportHand", (0.052, 0.070, 0.068), (-0.026, 0.008, -0.044), (-0.15, 0.15, 0.18), "Mat_RubberDark", bevel=0.012),
        make_connected_arm_segment("LeftWristCuff", (-0.044, -0.022, -0.062), (-0.074, -0.068, -0.084), 0.036, 0.042, "Mat_MetalDark"),
        make_connected_arm_segment("LeftForearm", (-0.068, -0.058, -0.080), (-0.235, -0.320, -0.220), 0.044, 0.066, "Mat_SurvivorJacket"),
    ])
    join_and_export(objs, os.path.join(out_dir, "WP_Pistol9mm_Hero.fbx"), "WP_Pistol9mm_Hero", anchors=PISTOL_ANCHORS)


def build_world_pistol_9mm(out_dir):
    clear_scene()
    objs = _make_pistol_parts()
    join_and_export(objs, os.path.join(out_dir, "WP_Pistol9mm_World.fbx"), "WP_Pistol9mm_World", anchors=PISTOL_ANCHORS)


# ---------------------------------------------------------------------------
# 5. 9MM SMG (MP5/UMP-inspired compact modern submachine gun)
# ---------------------------------------------------------------------------

SMG_ANCHORS = {
    "Anchor_Muzzle": ((0.0, 0.345, 0.054), (0.0, 0.0, 0.0)),
    "Anchor_Optic": ((0.0, 0.065, 0.096), (0.0, 0.0, 0.0)),
    "Anchor_Mag": ((0.0, 0.115, -0.115), (0.06, 0.0, 0.0)),
    "Anchor_Rail": ((0.0, 0.225, 0.002), (0.0, 0.0, 0.0)),
}


def _make_smg_parts():
    parts = [
        # Upper receiver & charging handle housing
        make_box("SMG_UpperReceiver", (0.046, 0.300, 0.052), (0, 0.055, 0.062), mat="Mat_MetalDark", bevel=0.006, uv_scale=3.2),
        make_cylinder("SMG_CockingTube", 0.014, 0.185, 12, (0, 0.195, 0.082), (math.pi * 0.5, 0, 0), "Mat_WeaponSteel"),
        make_cylinder("SMG_ChargingHandle", 0.007, 0.028, 10, (-0.026, 0.255, 0.084), (0, math.pi * 0.5, 0), "Mat_WeaponSteel"),
        # Lower receiver, selector & pistol grip
        make_box("SMG_LowerReceiver", (0.042, 0.240, 0.036), (0, 0.045, 0.022), mat="Mat_WeaponGrip", bevel=0.004),
        make_box("SMG_SelectorSwitch", (0.048, 0.016, 0.010), (0, 0.005, 0.028), (-0.3, 0, 0), mat="Mat_WeaponAccentRed", bevel=0.001),
        make_box("SMG_PistolGrip", (0.036, 0.056, 0.122), (0, -0.010, -0.048), (-0.22, 0, 0), mat="Mat_WeaponGrip", bevel=0.006),
        make_box("SMG_TriggerGuard", (0.016, 0.058, 0.030), (0, 0.052, -0.006), mat="Mat_WeaponGrip", bevel=0.002),
        make_box("SMG_Trigger", (0.006, 0.012, 0.024), (0, 0.045, 0.000), (0.3, 0, 0), mat="Mat_WeaponSteel", bevel=0.001),
        # Magwell + standard 9mm stick magazine
        make_box("SMG_Magwell", (0.040, 0.052, 0.044), (0, 0.110, -0.004), mat="Mat_WeaponGrip", bevel=0.003),
        make_box("SMG_Magazine", (0.026, 0.038, 0.115), (0, 0.114, -0.064), (0.06, 0, 0), mat="Mat_MetalDark", bevel=0.003),
        # Vented modern handguard + barrel + tri-lug muzzle
        make_box("SMG_Handguard", (0.048, 0.145, 0.054), (0, 0.215, 0.034), mat="Mat_WeaponGrip", bevel=0.006),
        make_cylinder("SMG_Barrel", 0.011, 0.110, 12, (0, 0.295, 0.054), (math.pi * 0.5, 0, 0), "Mat_WeaponSteel"),
        make_cylinder("SMG_MuzzleLug", 0.014, 0.016, 10, (0, 0.336, 0.054), (math.pi * 0.5, 0, 0), "Mat_MetalDark"),
        make_cylinder("SMG_MuzzleBore", 0.007, 0.006, 10, (0, 0.344, 0.054), (math.pi * 0.5, 0, 0), "Mat_WindowDark"),
        # Front hooded post & rear diopter sight
        make_box("SMG_FrontSightBase", (0.018, 0.020, 0.024), (0, 0.275, 0.098), mat="Mat_MetalDark", bevel=0.002),
        make_box("SMG_FrontTritium", (0.005, 0.005, 0.006), (0, 0.275, 0.104), mat="Mat_TritiumSight", bevel=0.001),
        make_cylinder("SMG_RearDiopter", 0.012, 0.018, 10, (0, -0.055, 0.098), (0, 0, 0), "Mat_MetalDark"),
        # Compact folding PDW buttstock
        make_box("SMG_StockHinge", (0.044, 0.032, 0.056), (0, -0.102, 0.046), mat="Mat_MetalDark", bevel=0.004),
        make_box("SMG_StockStrutTop", (0.024, 0.165, 0.020), (0, -0.195, 0.058), mat="Mat_WeaponGrip", bevel=0.003),
        make_box("SMG_StockStrutBot", (0.020, 0.155, 0.016), (0, -0.190, 0.012), (0.14, 0, 0), mat="Mat_WeaponGrip", bevel=0.003),
        make_box("SMG_StockPad", (0.034, 0.024, 0.105), (0, -0.275, 0.026), mat="Mat_RubberDark", bevel=0.005),
    ]
    parts.extend(make_picatinny_rail("SMG_TopRail", 0.175, loc=(0, 0.065, 0.092)))
    parts.extend(make_picatinny_rail("SMG_BotRail", 0.085, loc=(0, 0.225, 0.005), width_x=0.020, height_z=0.006))
    return parts


def build_fp_smg_9mm(out_dir):
    clear_scene()
    objs = _make_smg_parts()
    objs.extend(make_firearm_right_hand())
    objs.extend(make_rifle_left_support_hand(hand_loc=(-0.018, 0.175, 0.022), elbow_loc=(-0.220, -0.200, -0.190)))
    join_and_export(objs, os.path.join(out_dir, "WP_Smg9mm_Hero.fbx"), "WP_Smg9mm_Hero", anchors=SMG_ANCHORS)


def build_world_smg_9mm(out_dir):
    clear_scene()
    objs = _make_smg_parts()
    join_and_export(objs, os.path.join(out_dir, "WP_Smg9mm_World.fbx"), "WP_Smg9mm_World", anchors=SMG_ANCHORS)


# ---------------------------------------------------------------------------
# 6. 12G PUMP-ACTION SHOTGUN (Tubular mag, ribbed forend, heavy receiver)
# ---------------------------------------------------------------------------

SHOTGUN_ANCHORS = {
    "Anchor_Muzzle": ((0.0, 0.560, 0.060), (0.0, 0.0, 0.0)),
    "Anchor_Optic": ((0.0, 0.055, 0.088), (0.0, 0.0, 0.0)),
    "Anchor_Mag": ((0.0, 0.115, -0.025), (0.0, 0.0, 0.0)),
    "Anchor_Rail": ((0.0, 0.340, 0.000), (0.0, 0.0, 0.0)),
}


def _make_shotgun_parts():
    parts = [
        # Heavy machined 12G receiver + ejection port plate
        make_box("SG_Receiver", (0.048, 0.230, 0.064), (0, 0.065, 0.048), mat="Mat_MetalDark", bevel=0.006, uv_scale=2.8),
        make_box("SG_BoltCarrier", (0.008, 0.072, 0.022), (0.022, 0.085, 0.056), mat="Mat_WeaponSteel", bevel=0.002),
        # 12G barrel & under-barrel tubular magazine + barrel clamp
        make_cylinder("SG_Barrel", 0.015, 0.390, 14, (0, 0.365, 0.060), (math.pi * 0.5, 0, 0), "Mat_WeaponSteel"),
        make_cylinder("SG_MuzzleBore", 0.011, 0.008, 12, (0, 0.558, 0.060), (math.pi * 0.5, 0, 0), "Mat_WindowDark"),
        make_cylinder("SG_TubularMag", 0.014, 0.360, 12, (0, 0.345, 0.026), (math.pi * 0.5, 0, 0), "Mat_MetalDark"),
        make_cylinder("SG_MagCap", 0.016, 0.022, 12, (0, 0.525, 0.026), (math.pi * 0.5, 0, 0), "Mat_WeaponSteel"),
        make_box("SG_BarrelClamp", (0.036, 0.026, 0.056), (0, 0.480, 0.042), mat="Mat_MetalDark", bevel=0.003),
        # Front tritium bead sight
        make_box("SG_FrontSightBase", (0.010, 0.018, 0.012), (0, 0.540, 0.078), mat="Mat_MetalDark", bevel=0.001),
        make_box("SG_FrontTritium", (0.005, 0.005, 0.005), (0, 0.538, 0.085), mat="Mat_TritiumSight", bevel=0.001),
        # Ribbed tactical pump-action forend
        make_box("SG_PumpCore", (0.048, 0.175, 0.044), (0, 0.305, 0.024), mat="Mat_WeaponGrip", bevel=0.008),
        # Trigger guard & tactical semi-pistol grip stock
        make_box("SG_TriggerGuard", (0.016, 0.058, 0.030), (0, 0.042, 0.002), mat="Mat_WeaponGrip", bevel=0.002),
        make_box("SG_Trigger", (0.006, 0.012, 0.022), (0, 0.038, 0.006), (0.3, 0, 0), mat="Mat_WeaponSteel", bevel=0.001),
        make_box("SG_PistolGrip", (0.038, 0.056, 0.115), (0, -0.022, -0.040), (-0.28, 0, 0), mat="Mat_WeaponGrip", bevel=0.006),
        make_box("SG_StockNeck", (0.040, 0.115, 0.054), (0, -0.095, 0.026), (0.14, 0, 0), mat="Mat_WeaponGrip", bevel=0.006),
        make_box("SG_Buttstock", (0.042, 0.155, 0.105), (0, -0.215, -0.002), (0.06, 0, 0), mat="Mat_WeaponGrip", bevel=0.007),
        make_box("SG_Buttpad", (0.044, 0.022, 0.110), (0, -0.295, -0.008), (0.06, 0, 0), mat="Mat_RubberDark", bevel=0.005),
        # Under-receiver magwell housing (clean base for Anchor_Mag / ExtMag)
        make_box("SG_LoadingGate", (0.040, 0.062, 0.026), (0, 0.115, -0.012), mat="Mat_MetalDark", bevel=0.003),
    ]
    for i in range(7):
        parts.append(make_box(f"SG_PumpRib_{i}", (0.053, 0.012, 0.046), (0, 0.235 + i * 0.022, 0.024), mat="Mat_RubberDark", bevel=0.002))
    parts.extend(make_picatinny_rail("SG_TopRail", 0.155, loc=(0, 0.055, 0.084)))
    parts.extend(make_picatinny_rail("SG_BotRail", 0.095, loc=(0, 0.340, 0.002), width_x=0.020, height_z=0.006))
    return parts


def build_fp_shotgun_12g(out_dir):
    clear_scene()
    objs = _make_shotgun_parts()
    objs.extend(make_firearm_right_hand())
    objs.extend(make_rifle_left_support_hand(hand_loc=(-0.018, 0.258, 0.016), elbow_loc=(-0.220, -0.180, -0.190)))
    join_and_export(objs, os.path.join(out_dir, "WP_Shotgun12g_Hero.fbx"), "WP_Shotgun12g_Hero", anchors=SHOTGUN_ANCHORS)


def build_world_shotgun_12g(out_dir):
    clear_scene()
    objs = _make_shotgun_parts()
    join_and_export(objs, os.path.join(out_dir, "WP_Shotgun12g_World.fbx"), "WP_Shotgun12g_World", anchors=SHOTGUN_ANCHORS)


# ---------------------------------------------------------------------------
# 7. 5.56 CARBINE (Modern HK416/M4-inspired tactical carbine)
# ---------------------------------------------------------------------------

CARBINE_ANCHORS = {
    "Anchor_Muzzle": ((0.0, 0.525, 0.056), (0.0, 0.0, 0.0)),
    "Anchor_Optic": ((0.0, 0.055, 0.098), (0.0, 0.0, 0.0)),
    "Anchor_Mag": ((0.0, 0.118, -0.105), (0.08, 0.0, 0.0)),
    "Anchor_Rail": ((0.0, 0.310, 0.008), (0.0, 0.0, 0.0)),
}


def _make_carbine_parts():
    parts = [
        # Forged upper & lower receiver
        make_box("CRB_UpperReceiver", (0.046, 0.220, 0.052), (0, 0.055, 0.064), mat="Mat_MetalDark", bevel=0.005, uv_scale=3.0),
        make_box("CRB_BrassDeflector", (0.016, 0.026, 0.022), (0.028, 0.032, 0.066), mat="Mat_WeaponSteel", bevel=0.002),
        make_box("CRB_ChargingHandle", (0.028, 0.026, 0.012), (0, -0.052, 0.082), mat="Mat_WeaponSteel", bevel=0.002),
        make_box("CRB_LowerReceiver", (0.044, 0.200, 0.038), (0, 0.048, 0.022), mat="Mat_MetalDark", bevel=0.004),
        make_box("CRB_Selector", (0.048, 0.014, 0.010), (0, 0.002, 0.026), (-0.25, 0, 0), mat="Mat_WeaponAccentRed", bevel=0.001),
        make_box("CRB_PistolGrip", (0.036, 0.056, 0.120), (0, -0.012, -0.048), (-0.24, 0, 0), mat="Mat_WeaponGrip", bevel=0.006),
        make_box("CRB_TriggerGuard", (0.016, 0.056, 0.028), (0, 0.048, -0.006), mat="Mat_WeaponGrip", bevel=0.002),
        make_box("CRB_Trigger", (0.006, 0.012, 0.022), (0, 0.042, 0.000), (0.3, 0, 0), mat="Mat_WeaponSteel", bevel=0.001),
        # Flared magwell + 5.56 STANAG magazine
        make_box("CRB_Magwell", (0.046, 0.068, 0.048), (0, 0.114, -0.004), mat="Mat_MetalDark", bevel=0.003),
        make_box("CRB_Magazine", (0.026, 0.058, 0.100), (0, 0.116, -0.060), (0.08, 0, 0), mat="Mat_WeaponSteel", bevel=0.003),
        # Quad-rail / M-LOK handguard + rail cover panels + barrel + gas block + flash hider
        make_box("CRB_Handguard", (0.050, 0.235, 0.056), (0, 0.282, 0.054), mat="Mat_MetalDark", bevel=0.006),
        make_box("CRB_RailPanel_L", (0.008, 0.165, 0.026), (-0.027, 0.285, 0.052), mat="Mat_WeaponGrip", bevel=0.002),
        make_box("CRB_RailPanel_R", (0.008, 0.165, 0.026), (0.027, 0.285, 0.052), mat="Mat_WeaponGrip", bevel=0.002),
        make_cylinder("CRB_Barrel", 0.011, 0.130, 12, (0, 0.445, 0.056), (math.pi * 0.5, 0, 0), "Mat_WeaponSteel"),
        make_box("CRB_GasBlock", (0.026, 0.028, 0.036), (0, 0.415, 0.062), mat="Mat_MetalDark", bevel=0.002),
        make_cylinder("CRB_FlashHider", 0.013, 0.042, 10, (0, 0.504, 0.056), (math.pi * 0.5, 0, 0), "Mat_MetalDark"),
        make_cylinder("CRB_MuzzleBore", 0.007, 0.006, 10, (0, 0.524, 0.056), (math.pi * 0.5, 0, 0), "Mat_WindowDark"),
        # Flip-up iron sights
        make_box("CRB_FrontSight", (0.016, 0.020, 0.022), (0, 0.382, 0.102), mat="Mat_MetalDark", bevel=0.002),
        make_box("CRB_FrontTritium", (0.004, 0.004, 0.005), (0, 0.380, 0.109), mat="Mat_TritiumSight", bevel=0.001),
        make_box("CRB_RearSight", (0.022, 0.022, 0.022), (0, -0.042, 0.102), mat="Mat_MetalDark", bevel=0.002),
        # Buffer tube + tactical adjustable Crane stock
        make_cylinder("CRB_BufferTube", 0.017, 0.190, 12, (0, -0.145, 0.056), (math.pi * 0.5, 0, 0), "Mat_MetalDark"),
        make_box("CRB_StockBody", (0.044, 0.165, 0.095), (0, -0.205, 0.034), mat="Mat_WeaponGrip", bevel=0.007),
        make_box("CRB_StockButtpad", (0.046, 0.020, 0.105), (0, -0.292, 0.028), mat="Mat_RubberDark", bevel=0.005),
    ]
    parts.extend(make_picatinny_rail("CRB_TopRail", 0.420, loc=(0, 0.175, 0.092)))
    parts.extend(make_picatinny_rail("CRB_BotRail", 0.125, loc=(0, 0.310, 0.012), width_x=0.020, height_z=0.006))
    return parts


def build_fp_carbine_556(out_dir):
    clear_scene()
    objs = _make_carbine_parts()
    objs.extend(make_firearm_right_hand())
    objs.extend(make_rifle_left_support_hand(hand_loc=(-0.018, 0.225, 0.032), elbow_loc=(-0.220, -0.180, -0.190)))
    join_and_export(objs, os.path.join(out_dir, "WP_Carbine556_Hero.fbx"), "WP_Carbine556_Hero", anchors=CARBINE_ANCHORS)


def build_world_carbine_556(out_dir):
    clear_scene()
    objs = _make_carbine_parts()
    join_and_export(objs, os.path.join(out_dir, "WP_Carbine556_World.fbx"), "WP_Carbine556_World", anchors=CARBINE_ANCHORS)


# ---------------------------------------------------------------------------
# 8. MODULAR ATTACHMENTS (Origin (0,0,0) at mount point, +Y = forward, +Z = up)
# ---------------------------------------------------------------------------

def build_mod_suppressor(out_dir):
    """Cylindrical matte gunmetal suppressor extending forward (+Y) from muzzle anchor (0,0,0)."""
    clear_scene()
    objs = [
        make_cylinder("ModSup_Collar", 0.015, 0.022, 14, (0, 0.011, 0), (math.pi * 0.5, 0, 0), "Mat_WeaponSteel"),
        make_cylinder("ModSup_Body", 0.019, 0.132, 16, (0, 0.088, 0), (math.pi * 0.5, 0, 0), "Mat_MetalDark"),
        make_cylinder("ModSup_RingRear", 0.020, 0.012, 16, (0, 0.032, 0), (math.pi * 0.5, 0, 0), "Mat_WeaponGrip"),
        make_cylinder("ModSup_RingFront", 0.020, 0.012, 16, (0, 0.142, 0), (math.pi * 0.5, 0, 0), "Mat_WeaponGrip"),
        make_tapered_cylinder("ModSup_Endcap", 0.019, 0.014, 0.012, 14, (0, 0.160, 0), (math.pi * 0.5, 0, 0), "Mat_WeaponSteel"),
        make_cylinder("ModSup_Bore", 0.007, 0.006, 12, (0, 0.164, 0), (math.pi * 0.5, 0, 0), "Mat_WindowDark"),
    ]
    join_and_export(objs, os.path.join(out_dir, "WP_Mod_Suppressor.fbx"), "WP_Mod_Suppressor")


def build_mod_red_dot(out_dir):
    """Compact reflex red-dot optic housing with glowing red emitter dot; origin (0,0,0) at rail clamp base."""
    clear_scene()
    objs = [
        # Picatinny mount base + clamp nut
        make_box("ModOptic_Base", (0.026, 0.056, 0.011), (0, 0.002, 0.0055), mat="Mat_WeaponSteel", bevel=0.002, uv_scale=4.0),
        make_cylinder("ModOptic_ClampNut", 0.006, 0.008, 10, (-0.015, 0.002, 0.006), (0, math.pi * 0.5, 0), "Mat_MetalDark"),
        # Open-top U-shaped reflex hood
        make_box("ModOptic_Deck", (0.030, 0.052, 0.006), (0, 0.002, 0.014), mat="Mat_MetalDark", bevel=0.0015),
        make_box("ModOptic_WallL", (0.005, 0.038, 0.028), (-0.014, 0.008, 0.029), mat="Mat_MetalDark", bevel=0.0015),
        make_box("ModOptic_WallR", (0.005, 0.038, 0.028), (0.014, 0.008, 0.029), mat="Mat_MetalDark", bevel=0.0015),
        make_box("ModOptic_HoodTop", (0.033, 0.034, 0.005), (0, 0.008, 0.044), mat="Mat_WeaponSteel", bevel=0.0015),
        # Emitter housing + subtle red emitter dot inside the optic frame
        make_box("ModOptic_EmitterBox", (0.012, 0.014, 0.008), (0, -0.014, 0.019), mat="Mat_WeaponGrip", bevel=0.001),
        make_box("ModOptic_LensRim", (0.024, 0.003, 0.022), (0, 0.022, 0.029), mat="Mat_WindowDark", bevel=0.0005),
        make_box("ModOptic_RedDot", (0.0032, 0.0032, 0.0032), (0, 0.020, 0.029), mat="Mat_EmissiveRedCross", bevel=0.0005),
    ]
    join_and_export(objs, os.path.join(out_dir, "WP_Mod_RedDot.fbx"), "WP_Mod_RedDot")


def build_mod_ext_mag(out_dir):
    """Extended magazine profile extending down (-Z) from magwell anchor (0,0,0)."""
    clear_scene()
    objs = [
        make_box("ModMag_Collar", (0.030, 0.046, 0.014), (0, 0, -0.007), mat="Mat_WeaponSteel", bevel=0.002, uv_scale=4.0),
        make_box("ModMag_Body", (0.026, 0.042, 0.084), (0, 0, -0.054), mat="Mat_MetalDark", bevel=0.003, uv_scale=4.0),
        make_box("ModMag_Floorplate", (0.032, 0.050, 0.016), (0, 0, -0.100), mat="Mat_RubberDark", bevel=0.003, uv_scale=4.0),
        make_box("ModMag_AccentTab", (0.033, 0.016, 0.006), (0, -0.016, -0.098), mat="Mat_WeaponAccentRed", bevel=0.001, uv_scale=4.0),
    ]
    for i in range(3):
        objs.append(make_box(f"ModMag_Rib_{i}", (0.029, 0.044, 0.006), (0, 0, -0.030 - i * 0.022), mat="Mat_WeaponGrip", bevel=0.001))
    join_and_export(objs, os.path.join(out_dir, "WP_Mod_ExtMag.fbx"), "WP_Mod_ExtMag")


def build_mod_tac_light(out_dir):
    """Compact under-rail tactical weapon flashlight with bezel & lens; origin (0,0,0) at rail mount."""
    clear_scene()
    objs = [
        make_box("ModLight_Mount", (0.024, 0.042, 0.010), (0, 0.0, -0.005), mat="Mat_WeaponSteel", bevel=0.002, uv_scale=4.0),
        make_cylinder("ModLight_Body", 0.013, 0.058, 12, (0, 0.002, -0.018), (math.pi * 0.5, 0, 0), "Mat_MetalDark"),
        make_cylinder("ModLight_Tailcap", 0.011, 0.010, 10, (0, -0.030, -0.018), (math.pi * 0.5, 0, 0), "Mat_RubberDark"),
        make_cylinder("ModLight_Bezel", 0.015, 0.014, 12, (0, 0.036, -0.018), (math.pi * 0.5, 0, 0), "Mat_WeaponSteel"),
        make_cylinder("ModLight_Lens", 0.012, 0.004, 12, (0, 0.043, -0.018), (math.pi * 0.5, 0, 0), "Mat_LampEmissive"),
    ]
    join_and_export(objs, os.path.join(out_dir, "WP_Mod_TacLight.fbx"), "WP_Mod_TacLight")


# ---------------------------------------------------------------------------
# Builder Registry & CLI Entrypoint
# ---------------------------------------------------------------------------

WEAPON_BUILDERS = {
    # FP Heroes
    "crowbar": build_fp_crowbar,
    "combat_knife": build_fp_combat_knife,
    "fire_axe": build_fp_fire_axe,
    "pistol_9mm": build_fp_pistol_9mm,
    "smg_9mm": build_fp_smg_9mm,
    "shotgun_12g": build_fp_shotgun_12g,
    "carbine_556": build_fp_carbine_556,
    # 3rd-Person World Weapons (no FP arms)
    "crowbar_world": build_world_crowbar,
    "combat_knife_world": build_world_combat_knife,
    "fire_axe_world": build_world_fire_axe,
    "pistol_9mm_world": build_world_pistol_9mm,
    "smg_9mm_world": build_world_smg_9mm,
    "shotgun_12g_world": build_world_shotgun_12g,
    "carbine_556_world": build_world_carbine_556,
    # Modular Attachments
    "mod_suppressor": build_mod_suppressor,
    "mod_red_dot": build_mod_red_dot,
    "mod_ext_mag": build_mod_ext_mag,
    "mod_tac_light": build_mod_tac_light,
}

GROUP_ALIASES = {
    "hero": ["crowbar", "combat_knife", "fire_axe", "pistol_9mm", "smg_9mm", "shotgun_12g", "carbine_556"],
    "world": ["crowbar_world", "combat_knife_world", "fire_axe_world", "pistol_9mm_world", "smg_9mm_world", "shotgun_12g_world", "carbine_556_world"],
    "mods": ["mod_suppressor", "mod_red_dot", "mod_ext_mag", "mod_tac_light"],
}


def main():
    argv = sys.argv
    extra = argv[argv.index("--") + 1:] if "--" in argv else []
    only_targets = []
    pos_args = []
    i = 0
    while i < len(extra):
        if extra[i] == "--only" and i + 1 < len(extra):
            token = extra[i + 1].strip().lower()
            if token in GROUP_ALIASES:
                only_targets.extend(GROUP_ALIASES[token])
            else:
                only_targets.append(token)
            i += 2
        else:
            pos_args.append(extra[i])
            i += 1

    out_dir = pos_args[0] if pos_args else os.path.abspath("Assets/_Project/Art/Models/CharactersAndWeapons")
    os.makedirs(out_dir, exist_ok=True)
    targets = only_targets if only_targets else list(WEAPON_BUILDERS.keys())
    print(f"[ZSE FP WEAPONS] Building {len(targets)} target(s): {targets} -> {out_dir}")
    for key in targets:
        if key not in WEAPON_BUILDERS:
            raise ValueError(f"Unknown weapon/mod target '{key}'. Available: {list(WEAPON_BUILDERS.keys())} or groups {list(GROUP_ALIASES.keys())}")
        WEAPON_BUILDERS[key](out_dir)
    print("[ZSE FP WEAPONS] Export complete!")


if __name__ == "__main__":
    main()
