"""
ZSE Sprint 2 — Blender 5.0 Hero Characters & First-Person Weapons Generator
Builds clean-gritty stylized PBR models with real-world proportions, readable silhouettes,
and Unity-ready FBX export:
  - Char_Zombie_Walker.fbx   (1.78m hunched shambling walker silhouette)
  - Char_Zombie_Runner.fbx   (1.72m aggressive forward-leaning sprinter silhouette)
  - Char_Survivor_Hub.fbx    (1.80m layered L0..L4 protagonist for Hub diorama & Co-op)
  - WP_Crowbar_Hero.fbx      (First-person forged crowbar + gloved survivor forearm)
  - WP_Pistol9mm_Hero.fbx    (First-person European 9mm service pistol + gloved hands)

Run via:
  blender --background --python Tools/Blender/build_characters_and_weapons.py -- <output_dir>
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
    uv_layer = bm.loops.layers.uv.verify()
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


def make_limb(name, r_bottom, r_top, length, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_ZombieSkin", segments=10, smooth=True):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=r_bottom, radius2=r_top, depth=length)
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
    return make_limb(name, radius, radius, depth, loc=loc, rot=rot, mat=mat, segments=segments, smooth=smooth)


def make_tapered_cylinder(name, r1, r2, depth, segments=10, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", smooth=True):
    return make_limb(name, r1, r2, depth, loc=loc, rot=rot, mat=mat, segments=segments, smooth=smooth)


def make_sculpted_head(name, loc, rot, mat_skin, mat_detail=None, jaw_drop=0.0):
    objs = []
    # Cranium (elongated icosphere)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.115)
    for v in bm.verts:
        v.co.x *= 0.88
        v.co.y *= 1.06
        v.co.z *= 1.15
        if v.co.z < -0.02 and v.co.y > 0.0:
            v.co.x *= 0.72
            v.co.z -= jaw_drop
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    head = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(head)
    head.location = Vector(loc)
    head.rotation_euler = Euler(rot, 'XYZ')
    for poly in head.data.polygons:
        poly.use_smooth = True
    assign_material(head, mat_skin)
    apply_box_uv(head, 2.0)
    objs.append(head)

    if mat_detail:
        # Subtle recessed eye sockets / brow ridge for eerie silhouette depth
        for sx in (-0.038, 0.038):
            eye = make_box(f"{name}_Eye_{sx}", (0.032, 0.026, 0.022), (loc[0] + sx, loc[1] + 0.095, loc[2] + 0.02), rot, mat_detail, bevel=0.005)
            objs.append(eye)
    return objs


def join_and_export(objs, filepath, mesh_name, smooth_all=False):
    for o in bpy.context.scene.objects:
        o.select_set(False)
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

    if smooth_all:
        for poly in active.data.polygons:
            poly.use_smooth = True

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
    print(f"[BLENDER FBX] Exported {filepath} (verts={len(active.data.vertices)}, mats={len(active.data.materials)})")


# ---------------------------------------------------------------------------
# 1. Zombie Walker (Hunched, Shambling European Civilian Coat Silhouette)
#    Facing +Y in Blender -> +Z in Unity, feet at Z=0
# ---------------------------------------------------------------------------

def build_zombie_walker(out_dir):
    clear_scene()
    objs = []

    # Feet & Heavy Boots (asymmetrical shambling stance)
    objs.append(make_box("Boot_L", (0.12, 0.28, 0.11), (-0.13, 0.06, 0.055), (0, 0, 0.08), "Mat_RubberDark", bevel=0.02))
    objs.append(make_box("Boot_R", (0.12, 0.28, 0.11), (0.14, -0.08, 0.055), (0, 0, -0.14), "Mat_RubberDark", bevel=0.02))

    # Calves & Thighs (ragged dark trousers)
    objs.append(make_limb("Shin_L", 0.065, 0.082, 0.44, (-0.13, 0.04, 0.30), (0.10, 0.04, 0), "Mat_ZombiePants"))
    objs.append(make_limb("Shin_R", 0.065, 0.082, 0.44, (0.14, -0.06, 0.30), (-0.08, -0.03, 0), "Mat_ZombiePants"))
    objs.append(make_limb("Thigh_L", 0.082, 0.105, 0.44, (-0.12, 0.02, 0.69), (-0.12, 0.02, 0), "Mat_ZombiePants"))
    objs.append(make_limb("Thigh_R", 0.082, 0.105, 0.44, (0.12, -0.02, 0.69), (0.10, -0.02, 0), "Mat_ZombiePants"))

    # Pelvis & Tattered Coat Tails
    objs.append(make_box("Pelvis", (0.34, 0.22, 0.18), (0.0, 0.0, 0.90), (0.08, 0, 0), "Mat_ZombieCoatWalker", bevel=0.04))
    objs.append(make_box("CoatSkirt_Back", (0.38, 0.14, 0.36), (0.0, -0.09, 0.78), (-0.18, 0.04, 0), "Mat_ZombieCoatWalker", bevel=0.02))

    # Hunched Torso (tilted forward +14 deg, right shoulder slightly drooping)
    objs.append(make_box("TorsoLower", (0.36, 0.23, 0.32), (0.0, 0.05, 1.12), (0.22, 0.06, 0), "Mat_ZombieCoatWalker", bevel=0.05))
    objs.append(make_box("TorsoUpper", (0.44, 0.26, 0.30), (0.0, 0.11, 1.36), (0.26, 0.09, 0), "Mat_ZombieCoatWalker", bevel=0.06))
    # Torn collar & exposed stained shirt patch
    objs.append(make_box("Collar", (0.26, 0.22, 0.10), (0.0, 0.15, 1.50), (0.28, 0.06, 0), "Mat_BloodStain", bevel=0.02))

    # Neck & Tilted Walker Head with tattered dark hair/cap silhouette (no bald mannequin egg!)
    objs.append(make_limb("Neck", 0.068, 0.062, 0.16, (0.01, 0.16, 1.54), (0.35, 0.14, 0), "Mat_ZombieSkin"))
    objs.extend(make_sculpted_head("WalkerHead", (0.02, 0.21, 1.66), (0.20, 0.18, -0.06), "Mat_ZombieSkin", "Mat_WindowDark", jaw_drop=0.032))
    objs.append(make_box("WalkerHair", (0.21, 0.23, 0.11), (0.02, 0.19, 1.75), (0.12, 0.14, 0), "Mat_RubberDark", bevel=0.045))

    # Connected Shoulders + Shambling Outstretched Arms
    objs.append(make_box("Shoulder_L", (0.14, 0.15, 0.14), (-0.23, 0.13, 1.43), (0.2, 0, 0), "Mat_ZombieCoatWalker", bevel=0.04))
    objs.append(make_limb("UpperArm_L", 0.068, 0.078, 0.36, (-0.25, 0.23, 1.35), (0.88, 0.10, 0), "Mat_ZombieCoatWalker"))
    objs.append(make_box("Elbow_L", (0.11, 0.11, 0.11), (-0.26, 0.36, 1.29), (0, 0, 0), "Mat_ZombieCoatWalker", bevel=0.035))
    objs.append(make_limb("ForeArm_L", 0.050, 0.062, 0.34, (-0.27, 0.49, 1.23), (1.22, 0.04, 0), "Mat_ZombieSkin"))
    objs.append(make_box("Hand_L", (0.075, 0.14, 0.065), (-0.28, 0.65, 1.18), (0.45, 0, 0), "Mat_ZombieSkin", bevel=0.018))

    objs.append(make_box("Shoulder_R", (0.14, 0.15, 0.14), (0.24, 0.12, 1.39), (0.2, 0, 0), "Mat_ZombieCoatWalker", bevel=0.04))
    objs.append(make_limb("UpperArm_R", 0.068, 0.078, 0.36, (0.26, 0.20, 1.28), (0.64, -0.10, 0), "Mat_ZombieCoatWalker"))
    objs.append(make_box("Elbow_R", (0.11, 0.11, 0.11), (0.28, 0.31, 1.18), (0, 0, 0), "Mat_ZombieCoatWalker", bevel=0.035))
    objs.append(make_limb("ForeArm_R", 0.050, 0.062, 0.34, (0.29, 0.43, 1.10), (1.02, -0.06, 0), "Mat_ZombieSkin"))
    objs.append(make_box("Hand_R", (0.075, 0.14, 0.065), (0.30, 0.58, 1.03), (0.55, 0, 0), "Mat_ZombieSkin", bevel=0.018))

    join_and_export(objs, os.path.join(out_dir, "Char_Zombie_Walker.fbx"), "Char_Zombie_Walker")


# ---------------------------------------------------------------------------
# 2. Zombie Runner / Sprinter (Aggressive Lean, Claws Forward, Torn Crimson Hoodie)
# ---------------------------------------------------------------------------

def build_zombie_runner(out_dir):
    clear_scene()
    objs = []

    # Athletic crouched sprint stance
    objs.append(make_box("Sneaker_L", (0.11, 0.26, 0.09), (-0.15, 0.22, 0.045), (-0.12, 0, 0.05), "Mat_Concrete", bevel=0.02))
    objs.append(make_box("Sneaker_R", (0.11, 0.26, 0.09), (0.15, -0.22, 0.045), (0.28, 0, -0.05), "Mat_Concrete", bevel=0.02))

    # Bent dynamic sprinting legs
    objs.append(make_limb("Shin_L", 0.056, 0.072, 0.44, (-0.15, 0.20, 0.26), (-0.22, 0, 0), "Mat_ZombiePants"))
    objs.append(make_limb("Thigh_L", 0.072, 0.092, 0.44, (-0.13, 0.12, 0.62), (0.38, 0, 0), "Mat_ZombiePants"))

    objs.append(make_limb("Shin_R", 0.056, 0.072, 0.44, (0.15, -0.14, 0.28), (0.42, 0, 0), "Mat_ZombiePants"))
    objs.append(make_limb("Thigh_R", 0.072, 0.092, 0.44, (0.13, -0.02, 0.64), (-0.12, 0, 0), "Mat_ZombiePants"))

    # Lean predatory torso pitched strongly forward (+32 deg!)
    objs.append(make_box("Pelvis", (0.30, 0.20, 0.16), (0.0, 0.04, 0.84), (0.36, 0, 0), "Mat_ZombiePants", bevel=0.04))
    objs.append(make_box("Torso", (0.38, 0.23, 0.50), (0.0, 0.19, 1.12), (0.52, 0, 0), "Mat_ZombieCoatRunner", bevel=0.05))
    # Torn hoodie hood bunched behind shoulders + crimson blood chest streak
    objs.append(make_box("HoodBunch", (0.28, 0.18, 0.16), (0.0, 0.18, 1.38), (0.45, 0, 0), "Mat_ZombieCoatRunner", bevel=0.04))
    objs.append(make_box("BloodChest", (0.24, 0.06, 0.26), (0.0, 0.34, 1.16), (0.52, 0, 0), "Mat_BloodStain", bevel=0.02))

    # Low-slung predatory head with pulled-up torn crimson hoodie & dark shadow recess!
    objs.append(make_limb("Neck", 0.062, 0.056, 0.16, (0.0, 0.33, 1.36), (0.72, 0, 0), "Mat_ZombieSkin"))
    objs.extend(make_sculpted_head("RunnerHead", (0.0, 0.42, 1.45), (-0.18, 0.0, 0.0), "Mat_ZombieSkin", "Mat_BloodStain", jaw_drop=0.042))
    objs.append(make_box("RunnerHoodCap", (0.26, 0.25, 0.24), (0.0, 0.36, 1.49), (0.24, 0, 0), "Mat_ZombieCoatRunner", bevel=0.06))

    # Connected shoulders + Swept predatory arms
    objs.append(make_box("RShoulder_L", (0.14, 0.15, 0.14), (-0.21, 0.26, 1.28), (0.4, 0, 0), "Mat_ZombieCoatRunner", bevel=0.04))
    objs.append(make_limb("UpperArm_L", 0.060, 0.070, 0.36, (-0.23, 0.39, 1.24), (1.20, 0.12, 0), "Mat_ZombieCoatRunner"))
    objs.append(make_box("RElbow_L", (0.10, 0.10, 0.10), (-0.25, 0.52, 1.23), (0, 0, 0), "Mat_ZombieCoatRunner", bevel=0.03))
    objs.append(make_limb("ForeArm_L", 0.046, 0.056, 0.34, (-0.26, 0.66, 1.22), (1.42, 0.06, 0), "Mat_ZombieSkin"))
    objs.append(make_box("Claw_L", (0.068, 0.14, 0.055), (-0.27, 0.82, 1.22), (0.2, 0, 0), "Mat_BloodStain", bevel=0.014))

    objs.append(make_box("RShoulder_R", (0.14, 0.15, 0.14), (0.21, 0.24, 1.26), (0.4, 0, 0), "Mat_ZombieCoatRunner", bevel=0.04))
    objs.append(make_limb("UpperArm_R", 0.060, 0.070, 0.36, (0.23, 0.29, 1.15), (0.45, -0.14, 0), "Mat_ZombieCoatRunner"))
    objs.append(make_box("RElbow_R", (0.10, 0.10, 0.10), (0.25, 0.34, 1.03), (0, 0, 0), "Mat_ZombieCoatRunner", bevel=0.03))
    objs.append(make_limb("ForeArm_R", 0.046, 0.056, 0.34, (0.27, 0.46, 0.98), (1.18, -0.08, 0), "Mat_ZombieSkin"))
    objs.append(make_box("Claw_R", (0.068, 0.14, 0.055), (0.28, 0.62, 0.94), (0.3, 0, 0), "Mat_BloodStain", bevel=0.014))

    join_and_export(objs, os.path.join(out_dir, "Char_Zombie_Runner.fbx"), "Char_Zombie_Runner")


# ---------------------------------------------------------------------------
# 3. Layered Survivor Character (L0..L4) for Hub Diorama & Future Co-op
# ---------------------------------------------------------------------------

def build_survivor_hub(out_dir):
    clear_scene()
    objs = []

    # L1 Boots & Cargo Pants
    for sx in (-0.13, 0.13):
        objs.append(make_box("Boot", (0.12, 0.28, 0.14), (sx, 0.03, 0.07), (0, 0, sx * 0.4), "Mat_RubberDark", bevel=0.02))
        objs.append(make_limb("Shin", 0.068, 0.082, 0.44, (sx, 0.0, 0.33), (0, 0, 0), "Mat_SurvivorPants"))
        objs.append(make_limb("Thigh", 0.084, 0.102, 0.44, (sx, 0.0, 0.73), (0, 0, 0), "Mat_SurvivorPants"))
        # L3 Kneepad
        objs.append(make_box("Kneepad", (0.11, 0.06, 0.13), (sx, 0.085, 0.52), (0, 0, 0), "Mat_MetalDark", bevel=0.02))

    # L2 Field Jacket Torso + Belt
    objs.append(make_box("Pelvis", (0.36, 0.23, 0.18), (0, 0, 0.95), mat="Mat_SurvivorPants", bevel=0.04))
    objs.append(make_box("Belt", (0.39, 0.26, 0.07), (0, 0, 1.02), mat="Mat_RubberDark", bevel=0.01))
    objs.append(make_box("BeltBuckle", (0.08, 0.04, 0.06), (0, 0.14, 1.02), mat="Mat_QuarantineYellow", bevel=0.01))
    objs.append(make_box("JacketTorso", (0.42, 0.25, 0.46), (0, 0, 1.25), mat="Mat_SurvivorJacket", bevel=0.05))

    # L3 Tactical Plate Carrier / Chest Rig + Ammo Pouches
    objs.append(make_box("PlateCarrier", (0.36, 0.29, 0.34), (0, 0.01, 1.27), mat="Mat_MetalDark", bevel=0.03))
    for px in (-0.10, 0.0, 0.10):
        objs.append(make_box("MagPouch", (0.075, 0.07, 0.13), (px, 0.17, 1.18), mat="Mat_SurvivorJacket", bevel=0.01))
    # Shoulder Flashlight Clip
    objs.append(make_cylinder("ShoulderLight", 0.025, 0.11, 10, (-0.16, 0.15, 1.40), (math.pi * 0.5, 0, 0), "Mat_MetalDark"))
    objs.append(make_cylinder("ShoulderLightLens", 0.022, 0.02, 10, (-0.16, 0.21, 1.40), (math.pi * 0.5, 0, 0), "Mat_LampEmissive"))

    # L4 Survival Backpack (with rolled bedroll & amber rescue tag)
    objs.append(make_box("BackpackMain", (0.34, 0.22, 0.48), (0, -0.22, 1.25), mat="Mat_BackpackLeather", bevel=0.05))
    objs.append(make_box("BackpackPocket", (0.26, 0.09, 0.22), (0, -0.34, 1.16), mat="Mat_BackpackLeather", bevel=0.03))
    objs.append(make_cylinder("Bedroll", 0.075, 0.36, 12, (0, -0.22, 1.54), (0, math.pi * 0.5, 0), "Mat_SurvivorJacket"))
    objs.append(make_box("RescueTag", (0.08, 0.03, 0.12), (0.10, -0.39, 1.20), mat="Mat_QuarantineYellow", bevel=0.005))

    # Head with Tactical Scarf & Knit Beanie
    objs.append(make_limb("NeckScarf", 0.085, 0.08, 0.12, (0, 0.01, 1.52), mat="Mat_MetalDark"))
    objs.extend(make_sculpted_head("SurvivorHead", (0, 0.02, 1.66), (0, 0, 0), "Mat_SurvivorSkin", None, jaw_drop=0.0))
    objs.append(make_box("Beanie", (0.22, 0.24, 0.13), (0, 0.0, 1.74), (-0.12, 0, 0), "Mat_RubberDark", bevel=0.05))

    # Arms & Gloved Hands in confident alert stance
    for sx in (-1, 1):
        objs.append(make_limb("UpperArm", 0.065, 0.076, 0.32, (sx * 0.26, 0.01, 1.32), (0.12, sx * -0.14, 0), "Mat_SurvivorJacket"))
        objs.append(make_limb("ForeArm", 0.052, 0.064, 0.30, (sx * 0.29, 0.11, 1.07), (0.48, sx * 0.08, 0), "Mat_SurvivorJacket"))
        objs.append(make_box("Glove", (0.075, 0.11, 0.075), (sx * 0.28, 0.22, 0.96), mat="Mat_RubberDark", bevel=0.02))

    join_and_export(objs, os.path.join(out_dir, "Char_Survivor_Hub.fbx"), "Char_Survivor_Hub")


# ---------------------------------------------------------------------------
# 4. First-Person Viewmodel: Forged Crowbar + Gloved Forearm
#    Grip near origin (0,0,0), pointing up-forward (+Y/+Z in Blender -> +Z/+Y in Unity)
# ---------------------------------------------------------------------------

def build_fp_crowbar(out_dir):
    clear_scene()
    objs = []

    # Forged octagonal steel shaft rising cleanly in view
    objs.append(make_tapered_cylinder("CrowbarShaftLower", 0.018, 0.017, 0.34, 8, (0, 0.04, 0.12), (-0.34, 0, 0), "Mat_WeaponGrip"))
    objs.append(make_tapered_cylinder("CrowbarShaftMid", 0.017, 0.016, 0.34, 8, (0, 0.16, 0.42), (-0.34, 0, 0), "Mat_WeaponAccentRed"))
    # Gooseneck curved steel claw head (continuous forged arch + welded fork bridge + downward-curved prongs!)
    objs.append(make_tapered_cylinder("ClawNeck1", 0.016, 0.016, 0.11, 8, (0, 0.25, 0.60), (-0.82, 0, 0), "Mat_WeaponSteel"))
    objs.append(make_tapered_cylinder("ClawNeck2", 0.016, 0.015, 0.11, 8, (0, 0.33, 0.64), (-1.45, 0, 0), "Mat_WeaponSteel"))
    objs.append(make_box("ClawBridge", (0.044, 0.036, 0.016), (0.0, 0.388, 0.640), (-0.35, 0, 0), "Mat_WeaponSteel", bevel=0.003))
    # Split prying fork prongs curving cleanly downward from ClawBridge with nail-puller V-gap (zero gap!)
    for sx in (-0.014, 0.014):
        objs.append(make_box("ClawProng", (0.014, 0.072, 0.013), (sx, 0.424, 0.618), (-0.58, 0, 0), "Mat_WeaponSteel", bevel=0.003))
    # Bottom chisel tip
    objs.append(make_box("ChiselEnd", (0.032, 0.055, 0.014), (0, -0.02, -0.06), (0.35, 0, 0), "Mat_WeaponSteel", bevel=0.003))

    # Gloved First-Person Right Hand & Tactical Jacket Forearm gripping the handle!
    objs.append(make_box("GlovedFist", (0.088, 0.105, 0.095), (0.01, 0.02, 0.05), (-0.28, 0.12, 0), "Mat_RubberDark", bevel=0.024))
    objs.append(make_box("ThumbWrap", (0.035, 0.065, 0.038), (-0.038, 0.04, 0.08), (0.2, 0.4, 0), "Mat_RubberDark", bevel=0.012))
    objs.append(make_limb("WristCuff", 0.050, 0.044, 0.08, (0.05, -0.05, -0.02), (0.88, -0.35, 0), "Mat_MetalDark", segments=12))
    objs.append(make_limb("JacketForearm", 0.072, 0.056, 0.38, (0.14, -0.24, -0.14), (1.02, -0.38, 0), "Mat_SurvivorJacket", segments=12))

    join_and_export(objs, os.path.join(out_dir, "WP_Crowbar_Hero.fbx"), "WP_Crowbar_Hero")


# ---------------------------------------------------------------------------
# 5. First-Person Viewmodel: 9mm Tactical Service Pistol + Gloved Hands
#    Barrel aligned straight along +Y in Blender (-> +Z Unity forward!)
# ---------------------------------------------------------------------------

def build_fp_pistol(out_dir):
    clear_scene()
    objs = []

    # Upper machined steel slide (chamfered top, ejection port recess)
    objs.append(make_box("SlideMain", (0.040, 0.245, 0.044), (0, 0.095, 0.052), mat="Mat_WeaponSteel", bevel=0.006, uv_scale=4.0))
    # Rear slide serration ribs
    for idx in range(5):
        objs.append(make_box(f"Serration_{idx}", (0.043, 0.006, 0.030), (0, -0.012 + idx * 0.012, 0.052), mat="Mat_MetalDark", bevel=0.001))
    # Dark barrel muzzle sticking slightly out front (+Y)
    objs.append(make_cylinder("BarrelTip", 0.010, 0.026, 12, (0, 0.222, 0.054), (math.pi * 0.5, 0, 0), "Mat_MetalDark"))
    objs.append(make_cylinder("MuzzleBore", 0.007, 0.006, 10, (0, 0.234, 0.054), (math.pi * 0.5, 0, 0), "Mat_WindowDark"))

    # Glowing Tritium Iron Sights (super crisp when aiming!)
    objs.append(make_box("FrontSightPost", (0.007, 0.014, 0.014), (0, 0.205, 0.078), mat="Mat_MetalDark", bevel=0.001))
    objs.append(make_box("FrontTritiumDot", (0.005, 0.004, 0.005), (0, 0.197, 0.080), mat="Mat_TritiumSight", bevel=0.001))
    for sx in (-0.011, 0.011):
        objs.append(make_box("RearSightBlade", (0.008, 0.012, 0.012), (sx, -0.016, 0.078), mat="Mat_MetalDark", bevel=0.001))
        objs.append(make_box("RearTritiumDot", (0.004, 0.004, 0.004), (sx, -0.022, 0.079), mat="Mat_TritiumSight", bevel=0.001))

    # Polymer lower receiver, Picatinny dustcover & trigger guard
    objs.append(make_box("LowerReceiver", (0.036, 0.225, 0.028), (0, 0.085, 0.020), mat="Mat_WeaponGrip", bevel=0.004))
    objs.append(make_box("UnderRailLight", (0.032, 0.068, 0.026), (0, 0.168, -0.004), mat="Mat_MetalDark", bevel=0.004))
    objs.append(make_cylinder("TacLightLens", 0.011, 0.006, 10, (0, 0.203, -0.004), (math.pi * 0.5, 0, 0), "Mat_LampEmissive"))

    # Angled ergonomic polymer grip & magazine baseplate
    objs.append(make_box("PistolGrip", (0.035, 0.058, 0.125), (0, -0.008, -0.048), (-0.22, 0, 0), mat="Mat_WeaponGrip", bevel=0.006))
    objs.append(make_box("MagBase", (0.039, 0.064, 0.016), (0, -0.022, -0.112), (-0.22, 0, 0), mat="Mat_MetalDark", bevel=0.003))
    objs.append(make_box("TriggerGuardBot", (0.016, 0.064, 0.010), (0, 0.056, -0.022), mat="Mat_WeaponGrip", bevel=0.002))
    objs.append(make_box("TriggerGuardFront", (0.016, 0.010, 0.036), (0, 0.086, -0.004), mat="Mat_WeaponGrip", bevel=0.002))
    objs.append(make_box("Trigger", (0.006, 0.012, 0.024), (0, 0.048, -0.002), (0.3, 0, 0), mat="Mat_WeaponSteel", bevel=0.001))

    # Gloved Right Hand & Tactical Forearm gripping pistol
    objs.append(make_box("RightHandGrip", (0.072, 0.086, 0.092), (0.004, -0.014, -0.038), (-0.18, 0, 0), "Mat_RubberDark", bevel=0.022))
    objs.append(make_limb("RightForearm", 0.068, 0.050, 0.36, (0.08, -0.22, -0.14), (1.18, -0.24, 0), "Mat_SurvivorJacket", segments=12))

    # Supporting Left Hand cupped around right hand & left forearm coming from bottom-left
    objs.append(make_box("LeftSupportHand", (0.058, 0.076, 0.078), (-0.032, 0.012, -0.042), (-0.15, 0.15, 0.18), "Mat_RubberDark", bevel=0.020))
    objs.append(make_limb("LeftForearm", 0.068, 0.050, 0.36, (-0.18, -0.20, -0.16), (1.14, 0.42, 0), "Mat_SurvivorJacket", segments=12))

    join_and_export(objs, os.path.join(out_dir, "WP_Pistol9mm_Hero.fbx"), "WP_Pistol9mm_Hero")


def main():
    argv = sys.argv
    extra = argv[argv.index("--") + 1:] if "--" in argv else []
    only_weapons = "--only-weapons" in extra
    only_crowbar = "--only-crowbar" in extra
    pos_args = [a for a in extra if not a.startswith("--")]
    out_dir = pos_args[0] if pos_args else os.path.abspath("Assets/_Project/Art/Models/CharactersAndWeapons")
    os.makedirs(out_dir, exist_ok=True)
    print(f"[ZSE BLENDER] Building FP weapons / characters -> {out_dir} (only_crowbar={only_crowbar}, only_weapons={only_weapons})")

    if only_crowbar:
        build_fp_crowbar(out_dir)
    elif only_weapons:
        build_fp_crowbar(out_dir)
        build_fp_pistol(out_dir)
    else:
        build_zombie_walker(out_dir)
        build_zombie_runner(out_dir)
        build_survivor_hub(out_dir)
        build_fp_crowbar(out_dir)
        build_fp_pistol(out_dir)

    print("[ZSE BLENDER] Export complete!")


if __name__ == "__main__":
    main()
