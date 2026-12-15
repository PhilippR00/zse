"""
ZSE Milestone 3.6 — Blender 5.0 First-Person Bow & Hostile Raider Models Generator
Builds clean-gritty stylized PBR models with real-world proportions, readable silhouettes,
and Unity-ready FBX export:
  - Weapon_Bow_FP.fbx        (First-person recurve hunting bow with separate Bow_Frame, Bow_Arrow, Bow_DrawHand, Bow_String)
  - Char_Raider_Firearm.fbx  (1.80m upright tactical 9mm Raider with balaclava, visor, amber armband & aimed pistol)
  - Char_Raider_Melee.fbx    (1.78m crouched stealth melee Raider with hood, bandana, shoulder guard & heavy machete)

Run via:
  blender --background --python Tools/Blender/build_milestone36_assets.py -- <output_dir>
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


def apply_box_uv(obj, texel_scale=1.5):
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


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", bevel=0.010, uv_scale=1.5):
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


def make_limb(name, r_bottom, r_top, length, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", segments=10, smooth=True):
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
    apply_box_uv(obj, 1.6)
    return obj


def make_cylinder(name, radius, depth, segments=12, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", smooth=True):
    return make_limb(name, radius, radius, depth, loc=loc, rot=rot, mat=mat, segments=segments, smooth=smooth)


def make_sculpted_head(name, loc, rot, mat_skin, mat_visor=None):
    objs = []
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.112)
    for v in bm.verts:
        v.co.x *= 0.88
        v.co.y *= 1.04
        v.co.z *= 1.12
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

    if mat_visor:
        visor = make_box(f"{name}_Visor", (0.145, 0.055, 0.048), (loc[0], loc[1] + 0.088, loc[2] + 0.022), rot, mat_visor, bevel=0.012)
        objs.append(visor)
    return objs


def join_group(objs, group_name):
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    active = bpy.context.view_layer.objects.active
    active.name = group_name
    active.data.name = group_name + "_Mesh"
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return active


def export_selected_fbx(objs, filepath):
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in objs:
        # Rotate 180 deg around Blender Z so Blender (+X, +Y, +Z) maps to Unity (+X right, +Z forward, +Y up)
        o.rotation_euler = Euler((0.0, 0.0, math.pi), 'XYZ')
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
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
    total_verts = sum(len(o.data.vertices) for o in objs)
    print(f"[BLENDER FBX] Exported {filepath} (parts={len(objs)}, verts={total_verts})")


# ---------------------------------------------------------------------------
# 1. First-Person Recurve Hunting Bow (Weapon_Bow_FP.fbx)
#    Oriented pointing along +Y in Blender (-> +Z Unity forward).
#    Exported as 4 named sub-meshes so Unity can animate Bow_Arrow & Bow_DrawHand!
# ---------------------------------------------------------------------------

def make_swept_limb(name, points, widths, thicknesses, mat_name):
    """Build one continuous, watertight, smoothly curved recurve bow limb/riser mesh along 3D spine points."""
    bm = bmesh.new()
    rings = []
    n = len(points)
    for i in range(n):
        p = Vector(points[i])
        if i == 0:
            tangent = (Vector(points[1]) - p).normalized()
        elif i == n - 1:
            tangent = (p - Vector(points[n - 2])).normalized()
        else:
            tangent = (Vector(points[i + 1]) - Vector(points[i - 1])).normalized()

        # Side vector along local +X (canted bow plane), normal along bow bend plane
        side = Vector((1.0, 0.0, 0.0))
        side = (side - tangent * side.dot(tangent)).normalized()
        depth = tangent.cross(side).normalized()

        hw = widths[i] * 0.5
        ht = thicknesses[i] * 0.5

        # 8-vertex chamfered oval cross section for clean beveled silhouette
        offsets = [
            (-hw, -ht * 0.65),
            (-hw * 0.65, -ht),
            (hw * 0.65, -ht),
            (hw, -ht * 0.65),
            (hw, ht * 0.65),
            (hw * 0.65, ht),
            (-hw * 0.65, ht),
            (-hw, ht * 0.65),
        ]
        ring = [bm.verts.new(p + side * ox + depth * oy) for (ox, oy) in offsets]
        rings.append(ring)

    for i in range(n - 1):
        r0 = rings[i]
        r1 = rings[i + 1]
        k = len(r0)
        for j in range(k):
            jn = (j + 1) % k
            bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))

    # Cap both ends
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    assign_material(obj, mat_name)
    apply_box_uv(obj, 2.5)
    return obj


def make_tube_segment(name, p0, p1, radius, mat_name, segments=8):
    """Build a crisp cylinder exactly connecting world point p0 to p1."""
    v0 = Vector(p0)
    v1 = Vector(p1)
    diff = v1 - v0
    length = diff.length
    mid = (v0 + v1) * 0.5
    rot_q = Vector((0.0, 0.0, 1.0)).rotation_difference(diff.normalized())
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=radius, radius2=radius, depth=length)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = mid
    obj.rotation_euler = rot_q.to_euler('XYZ')
    for poly in obj.data.polygons:
        poly.use_smooth = True
    assign_material(obj, mat_name)
    apply_box_uv(obj, 2.0)
    return obj


def build_fp_bow(out_dir):
    clear_scene()

    # Sleek modern tactical recurve hunting bow (continuous swept limbs, zero floating gaps!)
    # Slight tactical cant (~15 deg roll around forward +Y)
    cant = math.radians(-15.0)
    cos_c = math.cos(cant)
    sin_c = math.sin(cant)

    def canted_pt(x, y, z):
        rx = x * cos_c - z * sin_c
        rz = x * sin_c + z * cos_c
        return (rx - 0.05, y + 0.08, rz - 0.02)

    # --- Part A: Bow_Frame (Continuous swept recurve bow + carved walnut riser + sight ring + left hand) ---
    frame_objs = []

    # Smooth symmetric recurve spine from lower tip (-0.42) through riser (0.0) to upper tip (+0.42)
    spine_profile = [
        # (y_forward, z_height, width, thickness)
        (-0.040, -0.420, 0.014, 0.010),  # Lower recurve tip (curls slightly forward)
        (-0.056, -0.355, 0.017, 0.011),
        (-0.022, -0.275, 0.021, 0.013),
        (0.028, -0.185, 0.024, 0.016),
        (0.068, -0.105, 0.028, 0.028),   # Lower riser fade
        (0.082, -0.045, 0.030, 0.040),   # Riser grip
        (0.082, 0.045, 0.030, 0.040),    # Riser sight window
        (0.068, 0.105, 0.028, 0.028),    # Upper riser fade
        (0.028, 0.185, 0.024, 0.016),
        (-0.022, 0.275, 0.021, 0.013),
        (-0.056, 0.355, 0.017, 0.011),
        (-0.040, 0.420, 0.014, 0.010),   # Upper recurve tip
    ]

    # Split into lower fiberglass limb, walnut riser core, and upper fiberglass limb with shared boundary points (0 gaps!)
    lower_pts = [canted_pt(0.0, y, z) for (y, z, _, _) in spine_profile[0:5]]
    lower_w = [w for (_, _, w, _) in spine_profile[0:5]]
    lower_t = [t for (_, _, _, t) in spine_profile[0:5]]
    frame_objs.append(make_swept_limb("BowLimbLower", lower_pts, lower_w, lower_t, "Mat_WeaponGrip"))

    riser_pts = [canted_pt(0.0, y, z) for (y, z, _, _) in spine_profile[4:8]]
    riser_w = [w for (_, _, w, _) in spine_profile[4:8]]
    riser_t = [t for (_, _, _, t) in spine_profile[4:8]]
    frame_objs.append(make_swept_limb("BowRiserWood", riser_pts, riser_w, riser_t, "Mat_WeaponWood"))

    upper_pts = [canted_pt(0.0, y, z) for (y, z, _, _) in spine_profile[7:12]]
    upper_w = [w for (_, _, w, _) in spine_profile[7:12]]
    upper_t = [t for (_, _, _, t) in spine_profile[7:12]]
    frame_objs.append(make_swept_limb("BowLimbUpper", upper_pts, upper_w, upper_t, "Mat_WeaponGrip"))

    # Leather riser grip wrap + steel arrow shelf + steel limb tips
    frame_objs.append(make_box("RiserGripWrap", (0.034, 0.046, 0.095), canted_pt(0.0, 0.080, -0.022), (0, cant, 0), "Mat_BackpackLeather", bevel=0.007))
    frame_objs.append(make_box("ArrowShelf", (0.042, 0.044, 0.011), canted_pt(0.016, 0.084, 0.040), (0, cant, 0), "Mat_WeaponSteel", bevel=0.002))
    frame_objs.append(make_box("TipNockTop", (0.017, 0.018, 0.020), canted_pt(0.0, -0.040, 0.422), (0, cant, 0), "Mat_WeaponSteel", bevel=0.003))
    frame_objs.append(make_box("TipNockBot", (0.017, 0.018, 0.020), canted_pt(0.0, -0.040, -0.422), (0, cant, 0), "Mat_WeaponSteel", bevel=0.003))

    # Tactical sight bracket + glowing green tritium sight pin
    frame_objs.append(make_box("SightMount", (0.042, 0.014, 0.042), canted_pt(0.032, 0.110, 0.072), (0, cant, 0), "Mat_WeaponSteel", bevel=0.002))
    frame_objs.append(make_box("SightRingTop", (0.038, 0.009, 0.006), canted_pt(0.036, 0.118, 0.092), (0, cant, 0), "Mat_MetalDark", bevel=0.001))
    frame_objs.append(make_box("SightRingBot", (0.038, 0.009, 0.006), canted_pt(0.036, 0.118, 0.056), (0, cant, 0), "Mat_MetalDark", bevel=0.001))
    frame_objs.append(make_box("SightRingSide", (0.006, 0.009, 0.038), canted_pt(0.053, 0.118, 0.074), (0, cant, 0), "Mat_MetalDark", bevel=0.001))
    frame_objs.append(make_box("SightPinTritium", (0.007, 0.007, 0.007), canted_pt(0.036, 0.118, 0.074), (0, cant, 0), "Mat_TritiumSight", bevel=0.001))

    # Left Gloved Hand gripping the riser + olive sleeve forearm
    frame_objs.append(make_box("LeftBowHand", (0.064, 0.074, 0.076), canted_pt(-0.010, 0.075, -0.022), (0.06, cant, 0), "Mat_RubberDark", bevel=0.018))
    frame_objs.append(make_limb("LeftBowCuff", 0.042, 0.038, 0.065, canted_pt(-0.040, 0.010, -0.048), (1.30, -0.25, 0), "Mat_MetalDark", segments=12))
    frame_objs.append(make_limb("LeftBowForearm", 0.058, 0.044, 0.30, canted_pt(-0.105, -0.150, -0.105), (1.28, -0.28, 0), "Mat_SurvivorJacket", segments=12))

    bow_frame = join_group(frame_objs, "Bow_Frame")

    # --- Part B: Bow_String (connects exact upper tip -> nock point -> lower tip with millimeter precision!) ---
    top_tip = canted_pt(0.0, -0.044, 0.420)
    bot_tip = canted_pt(0.0, -0.044, -0.420)
    nock_pt = canted_pt(0.012, -0.052, 0.050)
    str_objs = [
        make_tube_segment("StringUpper", top_tip, nock_pt, 0.0024, "Mat_RoadPaint"),
        make_tube_segment("StringLower", nock_pt, bot_tip, 0.0024, "Mat_RoadPaint"),
        make_tube_segment("StringServing", canted_pt(0.010, -0.050, 0.085), canted_pt(0.010, -0.050, 0.015), 0.0038, "Mat_WeaponAccentRed"),
    ]
    bow_string = join_group(str_objs, "Bow_String")

    # --- Part C: Bow_Arrow (Carbon shaft + steel broadhead + amber/crimson fletching pointing +Y forward!) ---
    arrow_objs = []
    arrow_z = 0.052
    arrow_x = 0.020
    arrow_objs.append(make_cylinder("ArrowShaft", 0.0042, 0.56, 10, canted_pt(arrow_x, 0.22, arrow_z), (math.pi * 0.5, 0, 0), "Mat_MetalDark"))
    arrow_objs.append(make_limb("BroadheadTip", 0.011, 0.001, 0.052, canted_pt(arrow_x, 0.520, arrow_z), (-math.pi * 0.5, 0, 0), "Mat_WeaponSteel", segments=4, smooth=False))
    arrow_objs.append(make_box("BroadheadBladeH", (0.022, 0.038, 0.003), canted_pt(arrow_x, 0.510, arrow_z), (0, 0, 0), "Mat_WeaponSteel", bevel=0.0005))
    arrow_objs.append(make_box("FletchTop", (0.003, 0.066, 0.016), canted_pt(arrow_x, -0.015, arrow_z + 0.010), (0, cant, 0), "Mat_WeaponAccentRed", bevel=0.0005))
    arrow_objs.append(make_box("FletchLeft", (0.015, 0.066, 0.003), canted_pt(arrow_x - 0.009, -0.015, arrow_z - 0.005), (0, cant + 0.5, 0), "Mat_QuarantineYellow", bevel=0.0005))
    arrow_objs.append(make_box("FletchRight", (0.015, 0.066, 0.003), canted_pt(arrow_x + 0.009, -0.015, arrow_z - 0.005), (0, cant - 0.5, 0), "Mat_QuarantineYellow", bevel=0.0005))
    bow_arrow = join_group(arrow_objs, "Bow_Arrow")

    # --- Part D: Bow_DrawHand (Right gloved fingers drawing the string) ---
    hand_objs = []
    hand_objs.append(make_box("RightDrawHand", (0.058, 0.070, 0.064), canted_pt(0.048, -0.055, 0.038), (0.05, 0.15, -0.25), "Mat_RubberDark", bevel=0.018))
    hand_objs.append(make_limb("RightDrawForearm", 0.054, 0.040, 0.28, canted_pt(0.160, -0.185, -0.065), (1.12, 0.55, 0), "Mat_SurvivorJacket", segments=12))
    bow_draw_hand = join_group(hand_objs, "Bow_DrawHand")

    export_selected_fbx(
        [bow_frame, bow_string, bow_arrow, bow_draw_hand],
        os.path.join(out_dir, "Weapon_Bow_FP.fbx"))


# ---------------------------------------------------------------------------
# 2. Hostile Raider — Firearm / Loud (Char_Raider_Firearm.fbx)
#    Upright tactical stance, aiming 9mm pistol forward (+Y Blender -> +Z Unity)
#    High-readability charcoal-rust parka, balaclava + visor, amber shoulder band
# ---------------------------------------------------------------------------

def build_raider_firearm(out_dir):
    clear_scene()
    objs = []

    # Wide stable shooting stance boots & tactical trousers
    objs.append(make_box("Boot_L", (0.12, 0.28, 0.13), (-0.16, 0.12, 0.065), (0, 0, 0.10), "Mat_RubberDark", bevel=0.02))
    objs.append(make_box("Boot_R", (0.12, 0.28, 0.13), (0.16, -0.10, 0.065), (0, 0, -0.16), "Mat_RubberDark", bevel=0.02))
    objs.append(make_limb("Shin_L", 0.068, 0.082, 0.44, (-0.15, 0.09, 0.32), (0.08, 0, 0), "Mat_RaiderGear"))
    objs.append(make_limb("Shin_R", 0.068, 0.082, 0.44, (0.16, -0.07, 0.32), (-0.08, 0, 0), "Mat_RaiderGear"))
    objs.append(make_limb("Thigh_L", 0.084, 0.104, 0.44, (-0.13, 0.05, 0.72), (-0.06, 0, 0), "Mat_RaiderGear"))
    objs.append(make_limb("Thigh_R", 0.084, 0.104, 0.44, (0.14, -0.03, 0.72), (0.06, 0, 0), "Mat_RaiderGear"))
    # Kneepads
    objs.append(make_box("Knee_L", (0.10, 0.05, 0.12), (-0.14, 0.14, 0.52), (0, 0, 0), "Mat_MetalDark", bevel=0.02))
    objs.append(make_box("Knee_R", (0.10, 0.05, 0.12), (0.15, 0.01, 0.52), (0, 0, 0), "Mat_MetalDark", bevel=0.02))

    # Pelvis, tactical belt & weathered rust-charcoal parka
    objs.append(make_box("Pelvis", (0.36, 0.23, 0.18), (0, 0, 0.94), (0, 0, 0), "Mat_RaiderGear", bevel=0.04))
    objs.append(make_box("Belt", (0.39, 0.26, 0.07), (0, 0, 1.01), (0, 0, 0), "Mat_RubberDark", bevel=0.01))
    objs.append(make_box("SidePouch", (0.10, 0.14, 0.15), (-0.22, -0.02, 0.98), (0, 0, 0), "Mat_BackpackLeather", bevel=0.02))
    objs.append(make_box("ParkaTorso", (0.43, 0.26, 0.48), (0, 0.01, 1.25), (0.05, 0, 0), "Mat_RaiderCoatFirearm", bevel=0.05))

    # Heavy chest rig + ammo mag pouches + back sling pack
    objs.append(make_box("ChestRig", (0.37, 0.30, 0.33), (0, 0.02, 1.27), (0.05, 0, 0), "Mat_RaiderGear", bevel=0.03))
    for px in (-0.11, 0.0, 0.11):
        objs.append(make_box(f"MagPouch_{px}", (0.072, 0.065, 0.13), (px, 0.18, 1.18), (0.05, 0, 0), "Mat_BackpackLeather", bevel=0.01))
    objs.append(make_box("SlingPack", (0.28, 0.17, 0.38), (0, -0.20, 1.25), (0, 0, 0), "Mat_BackpackLeather", bevel=0.04))

    # High-readability Quarantine-Amber bandit armband on left shoulder + scarf
    objs.append(make_box("BanditScarf", (0.26, 0.24, 0.11), (0, 0.03, 1.50), (0.06, 0, 0), "Mat_WeaponAccentRed", bevel=0.03))
    objs.append(make_cylinder("AmberArmband", 0.076, 0.10, 10, (-0.25, 0.06, 1.34), (0.85, 0.15, 0), "Mat_QuarantineYellow"))

    # Head with dark balaclava, tactical goggles & ribbed helmet/cap silhouette
    objs.extend(make_sculpted_head("RaiderHead", (0, 0.04, 1.65), (0.04, 0, 0), "Mat_RaiderGear", "Mat_WindowDark"))
    objs.append(make_box("RaiderCap", (0.23, 0.25, 0.13), (0, 0.03, 1.74), (-0.08, 0, 0), "Mat_RaiderCoatFirearm", bevel=0.05))
    objs.append(make_box("CapBrim", (0.18, 0.10, 0.025), (0, 0.15, 1.70), (0.12, 0, 0), "Mat_RubberDark", bevel=0.008))

    # Two-handed tactical pistol aiming arms (+Y forward!)
    objs.append(make_box("Shoulder_L", (0.14, 0.15, 0.14), (-0.24, 0.04, 1.41), (0, 0, 0), "Mat_RaiderCoatFirearm", bevel=0.04))
    objs.append(make_limb("UpperArm_L", 0.064, 0.074, 0.32, (-0.22, 0.18, 1.38), (1.42, 0.25, 0), "Mat_RaiderCoatFirearm"))
    objs.append(make_limb("ForeArm_L", 0.052, 0.062, 0.30, (-0.10, 0.42, 1.37), (1.52, -0.35, 0), "Mat_RaiderCoatFirearm"))

    objs.append(make_box("Shoulder_R", (0.14, 0.15, 0.14), (0.24, 0.03, 1.41), (0, 0, 0), "Mat_RaiderCoatFirearm", bevel=0.04))
    objs.append(make_limb("UpperArm_R", 0.064, 0.074, 0.32, (0.22, 0.17, 1.38), (1.42, -0.25, 0), "Mat_RaiderCoatFirearm"))
    objs.append(make_limb("ForeArm_R", 0.052, 0.062, 0.30, (0.10, 0.42, 1.37), (1.52, 0.35, 0), "Mat_RaiderCoatFirearm"))
    objs.append(make_box("GlovedHands", (0.12, 0.10, 0.09), (0.0, 0.56, 1.37), (0, 0, 0), "Mat_RubberDark", bevel=0.025))

    # Visible 9mm Service Pistol held in aimed hands (+Y)
    objs.append(make_box("RaiderPistolSlide", (0.048, 0.26, 0.052), (0.0, 0.68, 1.41), (0, 0, 0), "Mat_WeaponSteel", bevel=0.006))
    objs.append(make_box("RaiderPistolGrip", (0.042, 0.065, 0.13), (0.0, 0.58, 1.34), (-0.20, 0, 0), "Mat_WeaponGrip", bevel=0.006))

    raider = join_group(objs, "Char_Raider_Firearm")
    export_selected_fbx([raider], os.path.join(out_dir, "Char_Raider_Firearm.fbx"))


# ---------------------------------------------------------------------------
# 3. Hostile Raider — Melee / Stealth (Char_Raider_Melee.fbx)
#    Athletic crouched stalking stance, hooded jacket, crimson bandana,
#    leather shoulder guard & heavy forged machete / pry-blade in right hand!
# ---------------------------------------------------------------------------

def build_raider_melee(out_dir):
    clear_scene()
    objs = []

    # Dynamic crouched flanker stance
    objs.append(make_box("Boot_L", (0.11, 0.27, 0.11), (-0.16, 0.18, 0.055), (0, 0, 0.14), "Mat_RubberDark", bevel=0.02))
    objs.append(make_box("Boot_R", (0.11, 0.27, 0.11), (0.16, -0.16, 0.055), (0.12, 0, -0.14), "Mat_RubberDark", bevel=0.02))
    objs.append(make_limb("Shin_L", 0.064, 0.078, 0.44, (-0.15, 0.15, 0.29), (-0.15, 0, 0), "Mat_RaiderGear"))
    objs.append(make_limb("Thigh_L", 0.080, 0.098, 0.44, (-0.13, 0.08, 0.67), (0.24, 0, 0), "Mat_RaiderGear"))
    objs.append(make_limb("Shin_R", 0.064, 0.078, 0.44, (0.16, -0.10, 0.30), (0.28, 0, 0), "Mat_RaiderGear"))
    objs.append(make_limb("Thigh_R", 0.080, 0.098, 0.44, (0.13, -0.02, 0.68), (-0.08, 0, 0), "Mat_RaiderGear"))

    # Lean agile torso pitched slightly forward (~14 deg)
    objs.append(make_box("Pelvis", (0.34, 0.22, 0.17), (0, 0.02, 0.89), (0.18, 0, 0), "Mat_RaiderGear", bevel=0.04))
    objs.append(make_box("Belt", (0.37, 0.24, 0.065), (0, 0.03, 0.96), (0.16, 0, 0), "Mat_BackpackLeather", bevel=0.01))
    objs.append(make_box("StealthJacket", (0.40, 0.24, 0.46), (0, 0.09, 1.20), (0.24, 0, 0), "Mat_RaiderCoatMelee", bevel=0.05))
    # Cross-chest bandolier & asymmetrical leather shoulder guard
    objs.append(make_box("Bandolier", (0.34, 0.27, 0.10), (0, 0.10, 1.22), (0.24, 0.45, 0), "Mat_BackpackLeather", bevel=0.02))
    objs.append(make_box("ShoulderGuard_L", (0.17, 0.20, 0.16), (-0.23, 0.12, 1.38), (0.22, 0, 0.18), "Mat_BackpackLeather", bevel=0.04))
    objs.append(make_box("QuiverSatchel", (0.16, 0.14, 0.34), (-0.08, -0.12, 1.20), (0.24, 0.20, 0), "Mat_BackpackLeather", bevel=0.03))

    # Hooded head + crimson-rust face bandana
    objs.extend(make_sculpted_head("MeleeHead", (0, 0.18, 1.56), (0.10, 0, 0), "Mat_RaiderGear", "Mat_WindowDark"))
    objs.append(make_box("FaceBandana", (0.17, 0.10, 0.095), (0, 0.25, 1.51), (0.18, 0, 0), "Mat_WeaponAccentRed", bevel=0.025))
    objs.append(make_box("StealthHood", (0.27, 0.27, 0.26), (0, 0.14, 1.59), (0.16, 0, 0), "Mat_RaiderCoatMelee", bevel=0.065))

    # Left guard arm + Right melee weapon arm gripping heavy forged machete!
    objs.append(make_limb("UpperArm_L", 0.060, 0.070, 0.32, (-0.24, 0.20, 1.27), (0.85, 0.15, 0), "Mat_RaiderCoatMelee"))
    objs.append(make_limb("ForeArm_L", 0.048, 0.058, 0.30, (-0.22, 0.39, 1.22), (1.35, -0.25, 0), "Mat_RaiderCoatMelee"))
    objs.append(make_box("Glove_L", (0.075, 0.10, 0.075), (-0.18, 0.54, 1.20), (0, 0, 0), "Mat_RubberDark", bevel=0.02))

    objs.append(make_box("Shoulder_R", (0.14, 0.15, 0.14), (0.23, 0.12, 1.36), (0.2, 0, 0), "Mat_RaiderCoatMelee", bevel=0.04))
    objs.append(make_limb("UpperArm_R", 0.062, 0.072, 0.32, (0.27, 0.18, 1.22), (0.55, -0.22, 0), "Mat_RaiderCoatMelee"))
    objs.append(make_limb("ForeArm_R", 0.050, 0.060, 0.30, (0.31, 0.33, 1.12), (1.10, -0.10, 0), "Mat_RaiderCoatMelee"))
    objs.append(make_box("Glove_R", (0.080, 0.105, 0.080), (0.32, 0.48, 1.07), (0, 0, 0), "Mat_RubberDark", bevel=0.02))

    # Heavy Forged Survival Machete in right hand (gleaming steel blade + red wrapped handle!)
    objs.append(make_box("MacheteHandle", (0.032, 0.042, 0.16), (0.32, 0.50, 1.07), (-0.42, 0, 0), "Mat_WeaponAccentRed", bevel=0.005))
    objs.append(make_box("MacheteGuard", (0.042, 0.085, 0.018), (0.32, 0.54, 1.14), (-0.42, 0, 0), "Mat_MetalDark", bevel=0.003))
    objs.append(make_box("MacheteBlade", (0.014, 0.068, 0.44), (0.32, 0.64, 1.34), (-0.42, 0, 0), "Mat_WeaponSteel", bevel=0.002))
    objs.append(make_box("MacheteTip", (0.014, 0.052, 0.11), (0.32, 0.74, 1.56), (-0.68, 0, 0), "Mat_WeaponSteel", bevel=0.002))

    raider = join_group(objs, "Char_Raider_Melee")
    export_selected_fbx([raider], os.path.join(out_dir, "Char_Raider_Melee.fbx"))


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else os.path.abspath("Assets/_Project/Art/Models/CharactersAndWeapons")
    os.makedirs(out_dir, exist_ok=True)
    print(f"[ZSE BLENDER] Building Milestone 3.6 FP Bow & Raider models -> {out_dir}")

    build_fp_bow(out_dir)
    build_raider_firearm(out_dir)
    build_raider_melee(out_dir)

    print("[ZSE BLENDER] Milestone 3.6 assets complete!")


if __name__ == "__main__":
    main()
