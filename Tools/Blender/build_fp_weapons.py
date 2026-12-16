"""
ZSE Sprint-4-Ready Blender 5.0 First-Person Weapons Builder
===========================================================
Dedicated, clean, weapon-only generator for First-Person viewmodels & modular
attachments. Never touches rigged MPFB Phase-2A/2B character FBX assets
(those are owned exclusively by build_characters_rigged.py & char_phase2b_builders.py).

Usage:
  blender --background --python Tools/Blender/build_fp_weapons.py -- [out_dir]
  blender --background --python Tools/Blender/build_fp_weapons.py -- --only crowbar [out_dir]
  blender --background --python Tools/Blender/build_fp_weapons.py -- --only pistol_9mm [out_dir]
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_material(name: str, rgba=(0.5, 0.5, 0.5, 1.0)):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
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


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", bevel=0.012, uv_scale=1.2):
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


def make_tapered_cylinder(name, r1, r2, depth, segments=10, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", smooth=True):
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
    apply_box_uv(obj, 1.5)
    return obj


def make_cylinder(name, radius, depth, segments=12, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", smooth=True):
    return make_tapered_cylinder(name, radius, radius, depth, segments=segments, loc=loc, rot=rot, mat=mat, smooth=smooth)


def join_and_export(objs, filepath, mesh_name):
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

    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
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
    print(f"[ZSE FP WEAPONS] Exported {filepath} (verts={len(active.data.vertices)}, mats={len(active.data.materials)})")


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
        make_box("GlovedFist", (0.088, 0.105, 0.095), (0.01, 0.02, 0.05), (-0.28, 0.12, 0), "Mat_RubberDark", bevel=0.024),
        make_box("ThumbWrap", (0.035, 0.065, 0.038), (-0.038, 0.04, 0.08), (0.2, 0.4, 0), "Mat_RubberDark", bevel=0.012),
        make_tapered_cylinder("WristCuff", 0.050, 0.044, 0.08, 12, (0.05, -0.05, -0.02), (0.88, -0.35, 0), "Mat_MetalDark"),
        make_tapered_cylinder("JacketForearm", 0.072, 0.056, 0.38, 12, (0.14, -0.24, -0.14), (1.02, -0.38, 0), "Mat_SurvivorJacket"),
    ]
    join_and_export(objs, os.path.join(out_dir, "WP_Crowbar_Hero.fbx"), "WP_Crowbar_Hero")


def build_fp_pistol_9mm(out_dir):
    """First-person European 9mm service pistol with Tritium sights, under-rail light & gloved hands."""
    clear_scene()
    objs = [
        make_box("SlideMain", (0.040, 0.245, 0.044), (0, 0.095, 0.052), mat="Mat_WeaponSteel", bevel=0.006, uv_scale=4.0),
        make_cylinder("BarrelTip", 0.010, 0.026, 12, (0, 0.222, 0.054), (math.pi * 0.5, 0, 0), "Mat_MetalDark"),
        make_cylinder("MuzzleBore", 0.007, 0.006, 10, (0, 0.234, 0.054), (math.pi * 0.5, 0, 0), "Mat_WindowDark"),
        make_box("FrontSightPost", (0.007, 0.014, 0.014), (0, 0.205, 0.078), mat="Mat_MetalDark", bevel=0.001),
        make_box("FrontTritiumDot", (0.005, 0.004, 0.005), (0, 0.197, 0.080), mat="Mat_TritiumSight", bevel=0.001),
        make_box("LowerReceiver", (0.036, 0.225, 0.028), (0, 0.085, 0.020), mat="Mat_WeaponGrip", bevel=0.004),
        make_box("UnderRailLight", (0.032, 0.068, 0.026), (0, 0.168, -0.004), mat="Mat_MetalDark", bevel=0.004),
        make_cylinder("TacLightLens", 0.011, 0.006, 10, (0, 0.203, -0.004), (math.pi * 0.5, 0, 0), "Mat_LampEmissive"),
        make_box("PistolGrip", (0.035, 0.058, 0.125), (0, -0.008, -0.048), (-0.22, 0, 0), mat="Mat_WeaponGrip", bevel=0.006),
        make_box("MagBase", (0.039, 0.064, 0.016), (0, -0.022, -0.112), (-0.22, 0, 0), mat="Mat_MetalDark", bevel=0.003),
        make_box("TriggerGuardBot", (0.016, 0.064, 0.010), (0, 0.056, -0.022), mat="Mat_WeaponGrip", bevel=0.002),
        make_box("TriggerGuardFront", (0.016, 0.010, 0.036), (0, 0.086, -0.004), mat="Mat_WeaponGrip", bevel=0.002),
        make_box("Trigger", (0.006, 0.012, 0.024), (0, 0.048, -0.002), (0.3, 0, 0), mat="Mat_WeaponSteel", bevel=0.001),
        make_box("RightHandGrip", (0.072, 0.086, 0.092), (0.004, -0.014, -0.038), (-0.18, 0, 0), "Mat_RubberDark", bevel=0.022),
        make_tapered_cylinder("RightForearm", 0.068, 0.050, 0.36, 12, (0.08, -0.22, -0.14), (1.18, -0.24, 0), "Mat_SurvivorJacket"),
        make_box("LeftSupportHand", (0.058, 0.076, 0.078), (-0.032, 0.012, -0.042), (-0.15, 0.15, 0.18), "Mat_RubberDark", bevel=0.020),
        make_tapered_cylinder("LeftForearm", 0.068, 0.050, 0.36, 12, (-0.18, -0.20, -0.16), (1.14, 0.42, 0), "Mat_SurvivorJacket"),
    ]
    for idx in range(5):
        objs.append(make_box(f"Serration_{idx}", (0.043, 0.006, 0.030), (0, -0.012 + idx * 0.012, 0.052), mat="Mat_MetalDark", bevel=0.001))
    for sx in (-0.011, 0.011):
        objs.append(make_box("RearSightBlade", (0.008, 0.012, 0.012), (sx, -0.016, 0.078), mat="Mat_MetalDark", bevel=0.001))
        objs.append(make_box("RearTritiumDot", (0.004, 0.004, 0.004), (sx, -0.022, 0.079), mat="Mat_TritiumSight", bevel=0.001))

    join_and_export(objs, os.path.join(out_dir, "WP_Pistol9mm_Hero.fbx"), "WP_Pistol9mm_Hero")


WEAPON_BUILDERS = {
    "crowbar": build_fp_crowbar,
    "pistol_9mm": build_fp_pistol_9mm,
}


def main():
    argv = sys.argv
    extra = argv[argv.index("--") + 1:] if "--" in argv else []
    only_targets = []
    pos_args = []
    i = 0
    while i < len(extra):
        if extra[i] == "--only" and i + 1 < len(extra):
            only_targets.append(extra[i + 1].strip().lower())
            i += 2
        else:
            pos_args.append(extra[i])
            i += 1

    out_dir = pos_args[0] if pos_args else os.path.abspath("Assets/_Project/Art/Models/CharactersAndWeapons")
    os.makedirs(out_dir, exist_ok=True)
    targets = only_targets if only_targets else list(WEAPON_BUILDERS.keys())
    print(f"[ZSE FP WEAPONS] Building {targets} -> {out_dir}")
    for key in targets:
        if key not in WEAPON_BUILDERS:
            raise ValueError(f"Unknown FP weapon '{key}'. Available: {list(WEAPON_BUILDERS.keys())}")
        WEAPON_BUILDERS[key](out_dir)
    print("[ZSE FP WEAPONS] Export complete!")


if __name__ == "__main__":
    main()
