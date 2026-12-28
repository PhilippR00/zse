"""
ZSE Hub-Bunker 2.0 (Pass 4 — Expanded Lounge & AAA Graphic Overhaul) — Blender 5.0
Sole single-owner Blender builder for Env_HubBunker.fbx (GEMINI.md §5).

Pass 4 Overhaul (Issues #176 & #181):
- Expands Bunker 04 southward & westward into a generous ~172 m² facility:
    * Main North Operations Hall stays aligned with verified station anchors (X=-5.60..+5.60, Z=-2.55..+4.60)
    * Expanded South Crew Lounge & Kitchen Wing (X=-7.80..+0.60, Z=-8.60..-2.55, ~51 m²)
    * Expanded South-East Radio & Trader Comms Wing (X=+0.60..+5.60, Z=-8.60..-2.55, ~30 m²)
    * North-East Garage Bay (X=+0.55..+5.45, Z=+4.60..+10.30, ~28 m²)
- Grand 3.40m solid-oak Crew Mess Table with 5 ergonomic chairs + woven wool rug + 5 calibrated
  Anchor_CrewSeat_* Empties facing 3/4 toward the Crew camera (all 5 specialists clearly visible!).
- Full realistic Bunker Kitchenette (tiled subway backsplash, 4-burner stove & range hood duct,
  vintage olive fridge, upper cabinets w/ warm under-glow, coffee machine, hanging cast-iron skillet,
  framed diegetic T_Hub20_CrewBoard duty/recipe corkboard).
- Graphic realism upgrade matching Char_Survivor_Hub v3:
    * Clean poured anthracite epoxy floor (zero repeating yellow lines!)
    * Civil-defense slate-sage dado lower walls w/ steel chair rails & muted weathered hazard bands
    * Steel cable trays, bolted structural gusset plates, galvanized spiral HVAC ducts w/ gauges
    * Corrugated weathered garage roll-up shutter w/ motor drive, vertical tracks & hazard chevron bar
    * Dedicated matte HDPE water jugs & printed ration cans (zero neon green reflections!)
    * Dark matte Armory interior with warm recessed LED rail (eliminates harsh blue wash!)

Coordinate Mapping:
  u2b(ux, uy, uz) converts Unity World Coordinates (+X Right, +Y Up, +Z North)
  into Blender coordinates (-ux, -uz, uy) for FBX export (axis_forward='-Z', axis_up='Y',
  bake_space_transform=True). Unity (rx pitch, ry yaw, rz roll) maps to Blender Euler
  (+radians(rx), +radians(rz), -radians(ry), 'ZYX').

Run via:
  blender --background --python Tools/Blender/build_hub_bunker.py -- Assets/_Project/Art/Models/Environment/Env_HubBunker.fbx
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler, Matrix


# ---------------------------------------------------------------------------
# Coordinate Conversion Helpers (Unity World -> Blender)
# ---------------------------------------------------------------------------

def u2b(ux: float, uy: float, uz: float):
    """Converts Unity (X right, Y up, Z forward/north) -> Blender (-ux, -uz, uy)."""
    return (-ux, -uz, uy)


def urot_z(unity_yaw_deg: float) -> float:
    return -math.radians(unity_yaw_deg)


def urot_euler(rot_deg_u):
    rx, ry, rz = rot_deg_u
    return Euler((math.radians(rx), math.radians(rz), urot_z(ry)), 'ZYX')


# ---------------------------------------------------------------------------
# Palette-Locked Material Preview Table (Remapped to URP Materials in Unity)
# ---------------------------------------------------------------------------

MAT_PREVIEW_COLORS = {
    # Shell & Core Bunker Architectural Surfaces
    "Mat_BunkerConcrete":         (0.32, 0.33, 0.32, 1.0),
    "Mat_BunkerFloorGrime":       (0.16, 0.17, 0.18, 1.0),
    "Mat_BunkerSteelDoor":        (0.14, 0.17, 0.16, 1.0),
    "Mat_BunkerLampEmissive":     (1.00, 0.82, 0.50, 1.0),
    # Dedicated Hub 2.0 PBR Materials (Pass 3 & Pass 4)
    "Mat_Hub20_EpoxyFloor":       (0.20, 0.22, 0.23, 1.0),
    "Mat_Hub20_DadoWall":         (0.20, 0.24, 0.23, 1.0),
    "Mat_Hub20_KitchenTile":      (0.64, 0.65, 0.60, 1.0),
    "Mat_Hub20_SpiralDuct":       (0.45, 0.48, 0.50, 1.0),
    "Mat_Hub20_CorrugatedShutter":(0.22, 0.24, 0.26, 1.0),
    "Mat_Hub20_WovenRug":         (0.24, 0.27, 0.23, 1.0),
    "Mat_Hub20_HazardChevron":    (0.62, 0.44, 0.12, 1.0),
    "Mat_Hub20_CrewBoard":        (0.48, 0.36, 0.24, 1.0),
    "Mat_Hub20_RationLabel":      (0.42, 0.34, 0.24, 1.0),
    "Mat_Hub20_WaterPlastic":     (0.22, 0.30, 0.38, 1.0),
    "Mat_Hub20_CeramicCream":     (0.76, 0.73, 0.67, 1.0),
    "Mat_Hub20_CastIron":         (0.10, 0.105, 0.11, 1.0),
    "Mat_Hub20_RadioHammertone":  (0.18, 0.29, 0.23, 1.0),
    "Mat_Hub20_DeviceAnthracite": (0.14, 0.16, 0.19, 1.0),
    "Mat_Hub20_WorkbenchBeech":   (0.55, 0.39, 0.24, 1.0),
    "Mat_Hub20_WorkshopSteel":    (0.18, 0.22, 0.26, 1.0),
    "Mat_Hub20_GunsmithMat":      (0.11, 0.13, 0.15, 1.0),
    "Mat_Hub20_LampEnamel":       (0.13, 0.20, 0.18, 1.0),
    "Mat_Hub20_LampReflector":    (0.94, 0.92, 0.86, 1.0),
    "Mat_Hub20_MedEnamelWhite":   (0.85, 0.87, 0.85, 1.0),
    "Mat_Hub20_BrushedStainless": (0.72, 0.75, 0.77, 1.0),
    "Mat_Hub20_MedLeather":       (0.16, 0.27, 0.29, 1.0),
    "Mat_Hub20_BlastArmorSteel":  (0.18, 0.21, 0.23, 1.0),
    "Mat_Hub20_MonolithConcrete": (0.40, 0.42, 0.40, 1.0),
    "Mat_Hub20_CrewWood":         (0.45, 0.33, 0.22, 1.0),
    "Mat_Hub20_LockerBlue":       (0.18, 0.25, 0.30, 1.0),
    "Mat_Hub20_CabinetGrey":      (0.36, 0.40, 0.42, 1.0),
    "Mat_Hub20_RedCrossEnamel":   (0.68, 0.14, 0.11, 1.0),
    "Mat_Hub20_BrassAccent":      (0.74, 0.60, 0.32, 1.0),
    "Mat_Hub20_ApplianceOlive":   (0.29, 0.33, 0.28, 1.0),
    # Signal / Accent / Functional Materials
    "Mat_QuarantineYellow":       (0.62, 0.44, 0.10, 1.0),
    "Mat_AmberEmissive":          (0.95, 0.60, 0.08, 1.0),
    "Mat_EmissiveRedCross":       (0.85, 0.10, 0.07, 1.0),
    "Mat_TritiumSight":           (0.20, 0.90, 0.35, 1.0),
    "Mat_WeaponAccentRed":        (0.50, 0.12, 0.09, 1.0),
    "Mat_WindowDark":             (0.04, 0.06, 0.09, 1.0),
    "Mat_SignQuarantine":         (0.68, 0.48, 0.10, 1.0),
    "Mat_CorrugatedMetal":        (0.22, 0.25, 0.27, 1.0),
    # Hub 2.0 Diegetic & Dynamic Materials
    "Mat_Hub_TacticalMapTable":   (0.45, 0.48, 0.42, 1.0),
    "Mat_Hub_RadioDial":          (0.85, 0.58, 0.16, 1.0),
    "Mat_Hub_WorkbenchBlueprint": (0.20, 0.26, 0.32, 1.0),
    "Mat_Hub_DossierBoard":       (0.42, 0.34, 0.25, 1.0),
    "Mat_Hub_MedMonitor":         (0.14, 0.42, 0.34, 1.0),
    "Mat_Hub_TraderMedic":        (0.36, 0.42, 0.38, 1.0),
    "Mat_Hub_TraderTech":         (0.46, 0.38, 0.28, 1.0),
    "Mat_Hub_TraderQuartermaster":(0.38, 0.34, 0.30, 1.0),
    "Mat_Hub_StatusLampIdle":     (0.16, 0.19, 0.22, 1.0),
    "Mat_Hub_HeadlightWarm":      (1.00, 0.90, 0.68, 1.0),
}

# Expanded Hall Dimensions (Unity meters)
# North Operations Hall (aligned to verified station coordinates!)
HALL_X_MIN = -5.60
HALL_X_MAX = 5.60
HALL_Z_SPLIT = -2.55   # Transition arch into expanded South Crew Lounge & Radio Office
HALL_Z_MIN = -8.60     # Expanded South Wall (+3.00m deeper!)
HALL_Z_MAX = 4.60
HALL_H = 3.85

# Expanded West Lounge Alcove (for Z in [-8.60 .. -2.55])
LOUNGE_X_MIN = -7.80   # +2.20m wider lounge wing!

# North-East Garage Bay
GAR_OPEN_X_MIN = 1.15
GAR_OPEN_X_MAX = 4.75
GAR_OPEN_H = 2.72
GAR_BAY_X_MIN = 0.55
GAR_BAY_X_MAX = 5.45
GAR_BAY_Z_MAX = 10.30
GAR_BAY_H = 3.65


# ---------------------------------------------------------------------------
# Mesh & Material Primitives
# ---------------------------------------------------------------------------

def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_mat(name: str):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF") if mat.node_tree else None
        if bsdf:
            bsdf.inputs["Base Color"].default_value = MAT_PREVIEW_COLORS.get(name, (0.35, 0.35, 0.35, 1.0))
            bsdf.inputs["Roughness"].default_value = 0.68
    return mat


def assign_mat(obj, mat_name: str):
    mat = get_mat(mat_name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat


def apply_box_uv(obj, texel_scale: float = 0.45):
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


def apply_planar_uv_face_fit(obj, flip_u: bool = False, flip_v: bool = False):
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.verify()
    verts = [v.co for v in bm.verts]
    xs, ys, zs = [v.x for v in verts], [v.y for v in verts], [v.z for v in verts]
    min_x, max_x = min(xs), max(xs)
    min_y, max_y = min(ys), max(ys)
    min_z, max_z = min(zs), max(zs)
    span_x = max(1e-4, max_x - min_x)
    span_y = max(1e-4, max_y - min_y)
    span_z = max(1e-4, max_z - min_z)
    for face in bm.faces:
        n = face.normal
        for loop in face.loops:
            co = loop.vert.co
            if abs(n.x) >= abs(n.y) and abs(n.x) >= abs(n.z):
                u = (co.y - min_y) / span_y
                if n.x < 0:
                    u = 1.0 - u
                v = (co.z - min_z) / span_z
            elif abs(n.y) >= abs(n.x) and abs(n.y) >= abs(n.z):
                u = (co.x - min_x) / span_x
                if n.y > 0:
                    u = 1.0 - u
                v = (co.z - min_z) / span_z
            else:
                u = (co.x - min_x) / span_x
                v = (co.y - min_y) / span_y
            if flip_u:
                u = 1.0 - u
            if flip_v:
                v = 1.0 - v
            loop[uv_layer].uv = (u, v)
    bm.to_mesh(mesh)
    bm.free()


def make_box_u(name, size_u, pos_u=(0, 0, 0), rot_deg_u=(0, 0, 0), mat="Mat_BunkerConcrete", bevel=0.0, uv_scale=0.45):
    sx, sy, sz = size_u
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector((sx, sz, sy)), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, profile=0.5, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(u2b(*pos_u))
    obj.rotation_euler = urot_euler(rot_deg_u)
    assign_mat(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_cyl_u(name, radius, height, pos_u=(0, 0, 0), axis='Y', segments=18, rot_deg_u=(0, 0, 0), mat="Mat_Hub20_WorkshopSteel", uv_scale=0.6, smooth=True, r_top=None):
    r2 = radius if r_top is None else r_top
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=radius, radius2=r2, depth=height)
    if axis == 'X':
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.pi * 0.5, 3, 'Y'), verts=bm.verts)
    elif axis == 'Z':
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.pi * 0.5, 3, 'X'), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(u2b(*pos_u))
    obj.rotation_euler = urot_euler(rot_deg_u)
    for poly in obj.data.polygons:
        poly.use_smooth = smooth
    assign_mat(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_cyl_between_u(name, p1_u, p2_u, radius, mat="Mat_Hub20_WorkshopSteel", r2=None, segments=14, smooth=True, uv_scale=1.2):
    v1 = Vector(u2b(*p1_u))
    v2 = Vector(u2b(*p2_u))
    diff = v2 - v1
    length = diff.length
    if length < 1e-5:
        length = 1e-4
        diff = Vector((0, 0, 1))
    mid = (v1 + v2) * 0.5
    rad_top = radius if r2 is None else r2
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=radius, radius2=rad_top, depth=length)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = mid
    obj.rotation_mode = 'QUATERNION'
    obj.rotation_quaternion = diff.normalized().to_track_quat('Z', 'Y')
    for poly in obj.data.polygons:
        poly.use_smooth = smooth
    assign_mat(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_uv_sphere_u(name, radius, pos_u, mat="Mat_BunkerLampEmissive", scale_u=(1.0, 1.0, 1.0), segments=18, rings=10):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=rings, radius=radius)
    sx, sy, sz = scale_u
    bmesh.ops.scale(bm, vec=Vector((sx, sz, sy)), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(u2b(*pos_u))
    for poly in obj.data.polygons:
        poly.use_smooth = True
    assign_mat(obj, mat)
    apply_box_uv(obj, 1.5)
    return obj


def make_hollow_lamp_shade_u(name_prefix, top_u, bottom_u, r_top, r_bot, outer_mat="Mat_Hub20_LampEnamel", inner_mat="Mat_Hub20_LampReflector", segments=24):
    vt = Vector(u2b(*top_u))
    vb = Vector(u2b(*bottom_u))
    axis = vb - vt
    length = max(1e-4, axis.length)
    quat = axis.normalized().to_track_quat('Z', 'Y')
    profile = [
        (0.00, r_top),
        (0.22, r_top + (r_bot - r_top) * 0.28),
        (0.58, r_top + (r_bot - r_top) * 0.72),
        (0.88, r_bot * 0.98),
        (1.00, r_bot),
    ]
    wall_t = max(0.006, r_bot * 0.045)

    def build_shell(mesh_name, radii_offsets, flip_normals, mat_name):
        bm = bmesh.new()
        rings_v = []
        for idx, (t, r_base) in enumerate(profile):
            z = t * length
            r = max(0.008, r_base + radii_offsets[idx])
            ring = [bm.verts.new((r * math.cos(s / segments * math.tau), r * math.sin(s / segments * math.tau), z)) for s in range(segments)]
            rings_v.append(ring)
        for ri in range(len(rings_v) - 1):
            r0, r1 = rings_v[ri], rings_v[ri + 1]
            for s in range(segments):
                ns = (s + 1) % segments
                verts = (r0[s], r0[ns], r1[ns], r1[s]) if not flip_normals else (r1[s], r1[ns], r0[ns], r0[s])
                bm.faces.new(verts)
        top_center = bm.verts.new((0.0, 0.0, 0.0 if not flip_normals else wall_t))
        for s in range(segments):
            ns = (s + 1) % segments
            verts = (top_center, rings_v[0][ns], rings_v[0][s]) if not flip_normals else (top_center, rings_v[0][s], rings_v[0][ns])
            bm.faces.new(verts)
        mesh = bpy.data.meshes.new(mesh_name)
        bm.to_mesh(mesh)
        bm.free()
        obj = bpy.data.objects.new(mesh_name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.location = vt
        obj.rotation_mode = 'QUATERNION'
        obj.rotation_quaternion = quat
        for poly in obj.data.polygons:
            poly.use_smooth = True
        assign_mat(obj, mat_name)
        apply_box_uv(obj, 1.4)
        return obj

    outer = build_shell(f"{name_prefix}_Outer", [0.0]*5, False, outer_mat)
    inner = build_shell(f"{name_prefix}_Inner", [-wall_t]*5, True, inner_mat)

    bm_rim = bmesh.new()
    rim_rings = []
    minor_seg = 8
    rim_r = r_bot - wall_t * 0.5
    tube_r = wall_t * 0.72
    for s in range(segments):
        th = (s / segments) * math.tau
        ct, st = math.cos(th), math.sin(th)
        sub = []
        for m in range(minor_seg):
            ph = (m / minor_seg) * math.tau
            rr = rim_r + tube_r * math.cos(ph)
            sub.append(bm_rim.verts.new((rr * ct, rr * st, length + tube_r * math.sin(ph))))
        rim_rings.append(sub)
    for s in range(segments):
        ns = (s + 1) % segments
        for m in range(minor_seg):
            nm = (m + 1) % minor_seg
            bm_rim.faces.new((rim_rings[s][m], rim_rings[ns][m], rim_rings[ns][nm], rim_rings[s][nm]))
    bmesh.ops.recalc_face_normals(bm_rim, faces=bm_rim.faces)
    rim_mesh = bpy.data.meshes.new(f"{name_prefix}_Rim")
    bm_rim.to_mesh(rim_mesh)
    bm_rim.free()
    rim_obj = bpy.data.objects.new(f"{name_prefix}_Rim", rim_mesh)
    bpy.context.collection.objects.link(rim_obj)
    rim_obj.location = vt
    rim_obj.rotation_mode = 'QUATERNION'
    rim_obj.rotation_quaternion = quat
    for poly in rim_obj.data.polygons:
        poly.use_smooth = True
    assign_mat(rim_obj, outer_mat)
    apply_box_uv(rim_obj, 2.0)
    return [outer, inner, rim_obj]


def make_torus_u(name, major_r, minor_r, pos_u=(0, 0, 0), rot_deg_u=(0, 0, 0), major_seg=22, minor_seg=10, mat="Mat_Hub20_WorkshopSteel"):
    bm = bmesh.new()
    rings = []
    for i in range(major_seg):
        theta = (i / major_seg) * math.tau
        ct, st = math.cos(theta), math.sin(theta)
        ring = []
        for j in range(minor_seg):
            phi = (j / minor_seg) * math.tau
            r = major_r + minor_r * math.cos(phi)
            ring.append(bm.verts.new((r * ct, r * st, minor_r * math.sin(phi))))
        rings.append(ring)
    for i in range(major_seg):
        ni = (i + 1) % major_seg
        for j in range(minor_seg):
            nj = (j + 1) % minor_seg
            bm.faces.new((rings[i][j], rings[ni][j], rings[ni][nj], rings[i][nj]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(u2b(*pos_u))
    obj.rotation_euler = urot_euler(rot_deg_u)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    assign_mat(obj, mat)
    apply_box_uv(obj, 1.5)
    return obj


def make_wedge_haunch_u(name, w_x, h_y, d_z, pos_u, flip_x=False, mat="Mat_BunkerConcrete"):
    bm = bmesh.new()
    hx, hy, hz = w_x * 0.5, d_z * 0.5, h_y * 0.5
    sign = -1.0 if flip_x else 1.0
    v_f0 = bm.verts.new((-hx * sign, -hy, hz))
    v_f1 = bm.verts.new((hx * sign, -hy, hz))
    v_f2 = bm.verts.new((hx * sign, -hy, -hz))
    v_b0 = bm.verts.new((-hx * sign, hy, hz))
    v_b1 = bm.verts.new((hx * sign, hy, hz))
    v_b2 = bm.verts.new((hx * sign, hy, -hz))
    bm.faces.new((v_f0, v_f1, v_f2))
    bm.faces.new((v_b2, v_b1, v_b0))
    bm.faces.new((v_f0, v_b0, v_b1, v_f1))
    bm.faces.new((v_f1, v_b1, v_b2, v_f2))
    bm.faces.new((v_f2, v_b2, v_b0, v_f0))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(u2b(*pos_u))
    assign_mat(obj, mat)
    apply_box_uv(obj, 0.45)
    return obj


def join_group(objs, group_name: str, pivot_u=(0.0, 0.0, 0.0), parent=None):
    if not objs:
        return None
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
    bpy.context.scene.cursor.location = Vector(u2b(*pivot_u))
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    if parent is not None:
        active.parent = parent
    return active


def make_empty_u(name: str, pos_u=(0.0, 0.0, 0.0), rot_deg_u=(0.0, 0.0, 0.0), parent=None):
    empty = bpy.data.objects.new(name, None)
    empty.empty_display_type = 'PLAIN_AXES'
    empty.empty_display_size = 0.25
    bpy.context.collection.objects.link(empty)
    empty.location = Vector(u2b(*pos_u))
    empty.rotation_euler = urot_euler(rot_deg_u)
    if parent is not None:
        empty.parent = parent
    return empty


def local_to_world_u(origin_u, yaw_deg_u, lx, ly, lz):
    rad = math.radians(yaw_deg_u)
    c, s = math.cos(rad), math.sin(rad)
    wx = origin_u[0] + lx * c + lz * s
    wy = origin_u[1] + ly
    wz = origin_u[2] - lx * s + lz * c
    return (wx, wy, wz)


# ---------------------------------------------------------------------------
# 1. EXPANDED CONCRETE SHELL + DADO WAINSCOTING + TRUSSES + MEP + BLAST DOOR
# ---------------------------------------------------------------------------

def _add_dado_and_rail(objs, name, size_u, pos_u, normal_dir='X'):
    """Adds a painted slate-sage civil-defense dado wall panel capped with a steel rail & thin amber trim."""
    sx, sy, sz = size_u
    px, py, pz = pos_u
    objs.append(make_box_u(f"Dado_{name}", (sx, 1.24, sz), (px, 0.62, pz), mat="Mat_Hub20_DadoWall", uv_scale=0.45))
    if normal_dir == 'X':
        objs.append(make_box_u(f"DadoRail_{name}", (sx + 0.025, 0.055, sz), (px, 1.255, pz), mat="Mat_Hub20_WorkshopSteel", bevel=0.008))
        objs.append(make_box_u(f"DadoTrim_{name}", (sx + 0.032, 0.032, sz), (px, 1.195, pz), mat="Mat_QuarantineYellow"))
    else:
        objs.append(make_box_u(f"DadoRail_{name}", (sx, 0.055, sz + 0.025), (px, 1.255, pz), mat="Mat_Hub20_WorkshopSteel", bevel=0.008))
        objs.append(make_box_u(f"DadoTrim_{name}", (sx, 0.032, sz + 0.032), (px, 1.195, pz), mat="Mat_QuarantineYellow"))


def build_shell_and_mep(root_empty):
    objs = []

    # --- North Operations Hall (X=-5.60..+5.60, Z=-2.55..+4.60) ---
    n_w = HALL_X_MAX - HALL_X_MIN         # 11.20
    n_d = HALL_Z_MAX - HALL_Z_SPLIT       # 7.15
    n_cz = (HALL_Z_SPLIT + HALL_Z_MAX) * 0.5  # +1.025
    # --- Expanded South Crew Lounge & Radio Wing (X=-7.80..+5.60, Z=-8.60..-2.55) ---
    s_w = HALL_X_MAX - LOUNGE_X_MIN       # 13.40
    s_cx = (LOUNGE_X_MIN + HALL_X_MAX) * 0.5  # -1.10
    s_d = HALL_Z_SPLIT - HALL_Z_MIN       # 6.05
    s_cz = (HALL_Z_MIN + HALL_Z_SPLIT) * 0.5  # -5.575

    # Clean Poured Epoxy Floors (zero repeating yellow lines!) & Concrete Ceilings
    objs.append(make_box_u("Floor_North", (n_w + 0.8, 0.30, n_d + 0.4), (0.0, -0.15, n_cz), mat="Mat_Hub20_EpoxyFloor", uv_scale=0.38))
    objs.append(make_box_u("Floor_South", (s_w + 0.8, 0.30, s_d + 0.6), (s_cx, -0.15, s_cz), mat="Mat_Hub20_EpoxyFloor", uv_scale=0.38))
    objs.append(make_box_u("Ceiling_North", (n_w + 0.8, 0.34, n_d + 0.4), (0.0, HALL_H + 0.17, n_cz), mat="Mat_BunkerConcrete", uv_scale=0.32))
    objs.append(make_box_u("Ceiling_South", (s_w + 0.8, 0.34, s_d + 0.6), (s_cx, HALL_H + 0.17, s_cz), mat="Mat_BunkerConcrete", uv_scale=0.32))

    # Perimeter Walls (360° fully enclosed L-shaped bunker hall)
    objs.append(make_box_u("Wall_West_North", (0.44, HALL_H + 0.4, n_d + 0.4), (HALL_X_MIN - 0.22, HALL_H * 0.5, n_cz), mat="Mat_BunkerConcrete", uv_scale=0.28))
    objs.append(make_box_u("Wall_West_Step", (HALL_X_MIN - LOUNGE_X_MIN + 0.44, HALL_H + 0.4, 0.44),
                           ((LOUNGE_X_MIN + HALL_X_MIN) * 0.5 - 0.22, HALL_H * 0.5, HALL_Z_SPLIT + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.28))
    objs.append(make_box_u("Wall_West_Lounge", (0.44, HALL_H + 0.4, s_d + 0.8), (LOUNGE_X_MIN - 0.22, HALL_H * 0.5, s_cz), mat="Mat_BunkerConcrete", uv_scale=0.28))
    objs.append(make_box_u("Wall_East", (0.44, HALL_H + 0.4, (HALL_Z_MAX - HALL_Z_MIN) + 0.8),
                           (HALL_X_MAX + 0.22, HALL_H * 0.5, (HALL_Z_MIN + HALL_Z_MAX) * 0.5), mat="Mat_BunkerConcrete", uv_scale=0.28))
    objs.append(make_box_u("Wall_South", (s_w + 0.8, HALL_H + 0.4, 0.44), (s_cx, HALL_H * 0.5, HALL_Z_MIN - 0.22), mat="Mat_BunkerConcrete", uv_scale=0.28))

    # Subtle Concrete Divider Wall between Lounge & SE Radio Office (low wing partition w/ wide open arch!)
    objs.append(make_box_u("PartWall_BackStub", (0.28, HALL_H, 1.85), (1.05, HALL_H * 0.5, HALL_Z_MIN + 0.925), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))
    objs.append(make_box_u("PartWall_HalfWall", (0.24, 1.15, 2.35), (1.05, 0.575, -5.58), mat="Mat_Hub20_DadoWall", bevel=0.015))
    objs.append(make_box_u("PartWall_HalfCap", (0.30, 0.06, 2.39), (1.05, 1.18, -5.58), mat="Mat_Hub20_CrewWood", bevel=0.010))
    objs.append(make_box_u("PartWall_Col", (0.34, HALL_H, 0.34), (1.05, HALL_H * 0.5, -4.35), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))

    # North Wall segmented around Garage Roll-Up Shutter & Armored Viewing Window
    objs.append(make_box_u("Wall_North_West", (5.75, HALL_H + 0.4, 0.44), (-2.925, HALL_H * 0.5, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.28))
    objs.append(make_box_u("Wall_North_WinSill", (0.95, 1.05, 0.44), (0.425, 0.525, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.28))
    objs.append(make_box_u("Wall_North_WinHead", (0.95, HALL_H - 2.20 + 0.2, 0.44), (0.425, 2.20 + (HALL_H - 2.20 + 0.2) * 0.5, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.28))
    objs.append(make_box_u("Wall_North_Mullion", (0.25, HALL_H + 0.4, 0.44), (1.025, HALL_H * 0.5, HALL_Z_MAX + 0.22), mat="Mat_Hub20_MonolithConcrete", bevel=0.02, uv_scale=0.36))
    objs.append(make_box_u("Wall_North_GarLintel", (GAR_OPEN_X_MAX - GAR_OPEN_X_MIN, HALL_H - GAR_OPEN_H + 0.2, 0.44),
                           ((GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5, GAR_OPEN_H + (HALL_H - GAR_OPEN_H + 0.2) * 0.5, HALL_Z_MAX + 0.22),
                           mat="Mat_BunkerConcrete", uv_scale=0.28))
    objs.append(make_box_u("Wall_North_East", (1.05, HALL_H + 0.4, 0.44), (5.275, HALL_H * 0.5, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.28))

    # Armored Workshop Viewing Window
    objs.append(make_box_u("GarWin_FrameT", (1.02, 0.08, 0.48), (0.425, 2.20, HALL_Z_MAX + 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.01))
    objs.append(make_box_u("GarWin_FrameB", (1.02, 0.08, 0.48), (0.425, 1.05, HALL_Z_MAX + 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.01))
    objs.append(make_box_u("GarWin_FrameL", (0.07, 1.15, 0.48), (-0.05, 1.625, HALL_Z_MAX + 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.01))
    objs.append(make_box_u("GarWin_FrameR", (0.07, 1.15, 0.48), (0.90, 1.625, HALL_Z_MAX + 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.01))
    objs.append(make_box_u("GarWin_Bar", (0.04, 1.10, 0.06), (0.425, 1.625, HALL_Z_MAX + 0.22), mat="Mat_Hub20_BlastArmorSteel"))

    # Upgraded Garage Roll-Up Shutter Steel Frame + Guide Tracks + Motor Box + Hazard Chevron Bar
    objs.append(make_box_u("GarFrame_L", (0.16, GAR_OPEN_H, 0.52), (GAR_OPEN_X_MIN + 0.05, GAR_OPEN_H * 0.5, HALL_Z_MAX + 0.19), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015))
    objs.append(make_box_u("GarFrame_R", (0.16, GAR_OPEN_H, 0.52), (GAR_OPEN_X_MAX - 0.05, GAR_OPEN_H * 0.5, HALL_Z_MAX + 0.19), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015))
    objs.append(make_box_u("GarFrame_TopHousing", (GAR_OPEN_X_MAX - GAR_OPEN_X_MIN + 0.28, 0.44, 0.56),
                           ((GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5, GAR_OPEN_H + 0.21, HALL_Z_MAX + 0.13), mat="Mat_Hub20_DeviceAnthracite", bevel=0.02))
    # Electric shutter motor housing on east end + vertical steel guide rails + wall safety controller box
    objs.append(make_cyl_u("GarMotor_Drum", 0.14, 0.34, (GAR_OPEN_X_MAX + 0.14, GAR_OPEN_H + 0.20, HALL_Z_MAX - 0.02), axis='X', mat="Mat_Hub20_RadioHammertone"))
    objs.append(make_box_u("GarCtrl_Box", (0.16, 0.26, 0.12), (GAR_OPEN_X_MAX + 0.24, 1.32, HALL_Z_MAX - 0.08), mat="Mat_Hub20_DeviceAnthracite", bevel=0.01))
    objs.append(make_box_u("GarCtrl_BtnG", (0.04, 0.04, 0.025), (GAR_OPEN_X_MAX + 0.24, 1.37, HALL_Z_MAX - 0.15), mat="Mat_TritiumSight"))
    objs.append(make_box_u("GarCtrl_BtnR", (0.04, 0.04, 0.025), (GAR_OPEN_X_MAX + 0.24, 1.29, HALL_Z_MAX - 0.15), mat="Mat_EmissiveRedCross"))
    g_chev = make_box_u("GarStripe_Top", (GAR_OPEN_X_MAX - GAR_OPEN_X_MIN + 0.20, 0.11, 0.03),
                        ((GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5, GAR_OPEN_H + 0.03, HALL_Z_MAX - 0.15), mat="Mat_Hub20_HazardChevron")
    apply_box_uv(g_chev, 0.85)
    objs.append(g_chev)

    # Recessed North-East Garage Bay Enclosure
    gar_w = GAR_BAY_X_MAX - GAR_BAY_X_MIN
    gar_d = GAR_BAY_Z_MAX - HALL_Z_MAX
    gar_cx = (GAR_BAY_X_MIN + GAR_BAY_X_MAX) * 0.5
    gar_cz = (HALL_Z_MAX + GAR_BAY_Z_MAX) * 0.5
    objs.append(make_box_u("Gar_Floor", (gar_w + 0.6, 0.30, gar_d + 0.6), (gar_cx, -0.15, gar_cz), mat="Mat_Hub20_EpoxyFloor", uv_scale=0.38))
    objs.append(make_box_u("Gar_Ceiling", (gar_w + 0.6, 0.34, gar_d + 0.6), (gar_cx, GAR_BAY_H + 0.17, gar_cz), mat="Mat_BunkerConcrete", uv_scale=0.32))
    objs.append(make_box_u("Gar_WallBack", (gar_w + 0.6, GAR_BAY_H + 0.4, 0.40), (gar_cx, GAR_BAY_H * 0.5, GAR_BAY_Z_MAX + 0.20), mat="Mat_BunkerConcrete", uv_scale=0.30))
    objs.append(make_box_u("Gar_WallWest", (0.40, GAR_BAY_H + 0.4, gar_d + 0.4), (GAR_BAY_X_MIN - 0.20, GAR_BAY_H * 0.5, gar_cz), mat="Mat_BunkerConcrete", uv_scale=0.30))
    objs.append(make_box_u("Gar_WallEast", (0.40, GAR_BAY_H + 0.4, gar_d + 0.4), (GAR_BAY_X_MAX + 0.20, GAR_BAY_H * 0.5, gar_cz), mat="Mat_BunkerConcrete", uv_scale=0.30))
    for gz in (6.1, 8.3):
        objs.append(make_box_u(f"Gar_Beam_{gz}", (gar_w, 0.30, 0.34), (gar_cx, GAR_BAY_H - 0.15, gz), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))
    for gx in (1.55, 4.35):
        objs.append(make_box_u(f"Gar_FloorLine_{gx}", (0.08, 0.008, 4.60), (gx, 0.004, 7.35), mat="Mat_QuarantineYellow"))

    # Painted Civil-Defense Dado Lower Walls + Steel Chair Rail + Monolithic Concrete Baseboards
    _add_dado_and_rail(objs, "WestN", (0.035, 1.24, n_d - 0.1), (HALL_X_MIN + 0.018, 0, n_cz), 'X')
    _add_dado_and_rail(objs, "WestStep", (HALL_X_MIN - LOUNGE_X_MIN, 1.24, 0.035), ((LOUNGE_X_MIN + HALL_X_MIN) * 0.5, 0, HALL_Z_SPLIT + 0.018), 'Z')
    _add_dado_and_rail(objs, "WestS", (0.035, 1.24, s_d - 0.1), (LOUNGE_X_MIN + 0.018, 0, s_cz), 'X')
    _add_dado_and_rail(objs, "East", (0.035, 1.24, (HALL_Z_MAX - HALL_Z_MIN) - 0.2), (HALL_X_MAX - 0.018, 0, (HALL_Z_MIN + HALL_Z_MAX) * 0.5), 'X')
    _add_dado_and_rail(objs, "South", (s_w - 0.2, 1.24, 0.035), (s_cx, 0, HALL_Z_MIN + 0.018), 'Z')
    _add_dado_and_rail(objs, "NorthW", (5.45, 1.24, 0.035), (-2.85, 0, HALL_Z_MAX - 0.018), 'Z')

    # Floor Dado Curbs
    objs.append(make_box_u("Curb_WestN", (0.16, 0.18, n_d), (HALL_X_MIN + 0.08, 0.09, n_cz), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))
    objs.append(make_box_u("Curb_WestS", (0.16, 0.18, s_d), (LOUNGE_X_MIN + 0.08, 0.09, s_cz), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))
    objs.append(make_box_u("Curb_East", (0.16, 0.18, HALL_Z_MAX - HALL_Z_MIN), (HALL_X_MAX - 0.08, 0.09, (HALL_Z_MIN + HALL_Z_MAX) * 0.5), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))
    objs.append(make_box_u("Curb_South", (s_w, 0.18, 0.16), (s_cx, 0.09, HALL_Z_MIN + 0.08), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))
    objs.append(make_box_u("Curb_NorthW", (5.55, 0.18, 0.16), (-2.825, 0.09, HALL_Z_MAX - 0.08), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))

    # Heavy Reinforced Concrete Portal Frames (Pilasters + 45° Haunches + Steel Gusset Plates + Cross-Beams)
    for idx, pz in enumerate((-8.0, -5.2, -2.55, -0.10, 2.35, 4.35)):
        west_x = LOUNGE_X_MIN if pz < HALL_Z_SPLIT else HALL_X_MIN
        span_w = HALL_X_MAX - west_x
        beam_cx = (west_x + HALL_X_MAX) * 0.5
        for sx, px_edge in ((-1, west_x), (1, HALL_X_MAX)):
            px = px_edge - sx * 0.20
            objs.append(make_box_u(f"Pilaster_{idx}_{sx}", (0.40, HALL_H, 0.42), (px, HALL_H * 0.5, pz), mat="Mat_BunkerConcrete", bevel=0.02))
            objs.append(make_wedge_haunch_u(
                f"Haunch_{idx}_{sx}", w_x=0.72, h_y=0.72, d_z=0.40,
                pos_u=(px_edge - sx * 0.76, HALL_H - 0.74, pz),
                flip_x=(sx == 1), mat="Mat_BunkerConcrete"))
            # Bolted steel reinforcing bracket plate under each haunch!
            objs.append(make_box_u(f"Gusset_{idx}_{sx}", (0.04, 0.34, 0.46), (px_edge - sx * 0.41, HALL_H - 0.90, pz), mat="Mat_Hub20_BlastArmorSteel", bevel=0.006))
        objs.append(make_box_u(f"CrossBeam_{idx}", (span_w - 0.04, 0.38, 0.40), (beam_cx, HALL_H - 0.19, pz), mat="Mat_BunkerConcrete", bevel=0.02))
        # Exposed steel I-beam lower flange bolted along concrete beams for industrial detail
        objs.append(make_box_u(f"BeamFlange_{idx}", (span_w - 1.10, 0.045, 0.46), (beam_cx, HALL_H - 0.39, pz), mat="Mat_Hub20_DeviceAnthracite", bevel=0.005))

    # Longitudinal Ceiling Stringer Beams
    for sx in (-2.45, 2.45):
        objs.append(make_box_u(f"CeilingStringer_{sx}", (0.26, 0.24, HALL_Z_MAX - HALL_Z_MIN),
                               (sx, HALL_H - 0.12, (HALL_Z_MIN + HALL_Z_MAX) * 0.5), mat="Mat_Hub20_MonolithConcrete", bevel=0.015))
    # Additional stringer across West Lounge wing
    objs.append(make_box_u("CeilingStringer_LoungeW", (0.24, 0.22, s_d), (-5.55, HALL_H - 0.11, s_cz), mat="Mat_Hub20_MonolithConcrete", bevel=0.015))

    # Central Hero Floor Pad around Viktor (0.0, 0.0, 0.25) w/ Hazard Beveled Edge
    objs.append(make_box_u("HeroFloorMat", (1.68, 0.012, 1.68), (0.0, 0.006, 0.25), mat="Mat_Hub20_GunsmithMat", bevel=0.004))
    hb_n = make_box_u("HeroBorder_N", (1.88, 0.015, 0.085), (0.0, 0.0075, 1.13), mat="Mat_Hub20_HazardChevron")
    hb_s = make_box_u("HeroBorder_S", (1.88, 0.015, 0.085), (0.0, 0.0075, -0.63), mat="Mat_Hub20_HazardChevron")
    apply_box_uv(hb_n, 1.4)
    apply_box_uv(hb_s, 1.4)
    objs.extend([hb_n, hb_s])
    objs.append(make_box_u("HeroBorder_W", (0.085, 0.015, 1.84), (-0.92, 0.0075, 0.25), mat="Mat_Hub20_BlastArmorSteel", bevel=0.003))
    objs.append(make_box_u("HeroBorder_E", (0.085, 0.015, 1.84), (0.92, 0.0075, 0.25), mat="Mat_Hub20_BlastArmorSteel", bevel=0.003))

    for gx in (-1.75, 1.75):
        objs.append(make_box_u(f"GrateFrame_{gx}", (0.48, 0.020, 6.40), (gx, 0.010, 0.65), mat="Mat_Hub20_WorkshopSteel", bevel=0.004))
        for i in range(28):
            gz = -2.40 + i * 0.225
            objs.append(make_box_u(f"GrateBar_{gx}_{i}", (0.40, 0.026, 0.042), (gx, 0.013, gz), mat="Mat_Hub20_DeviceAnthracite"))

    # MEP: Galvanized Spiral NBC Ventilation Ducts (exact West=-4.12 / North=+4.12 cleared of lamps!)
    vent_w_x, vent_w_y = -4.12, 3.16
    objs.append(make_cyl_u("VentDuct_West", 0.19, 12.60, (vent_w_x, vent_w_y, -1.95), axis='Z', mat="Mat_Hub20_SpiralDuct", uv_scale=1.1))
    for fz in (-7.2, -5.0, -2.8, -0.6, 1.6, 3.6):
        objs.append(make_cyl_u(f"VentFlangeW_{fz}", 0.228, 0.068, (vent_w_x, vent_w_y, fz), axis='Z', mat="Mat_Hub20_DeviceAnthracite", smooth=False))
        objs.append(make_cyl_between_u(f"VentHangerW_{fz}", (vent_w_x, vent_w_y + 0.19, fz), (vent_w_x, HALL_H, fz), 0.018, mat="Mat_Hub20_WorkshopSteel"))

    objs.append(make_cyl_u("VentDuct_North", 0.17, 10.90, (0.0, 3.24, 4.12), axis='X', mat="Mat_Hub20_SpiralDuct", uv_scale=1.1))
    for fx in (-4.2, -2.1, 0.0, 2.1, 4.2):
        objs.append(make_cyl_u(f"VentFlangeN_{fx}", 0.205, 0.068, (fx, 3.24, 4.12), axis='X', mat="Mat_Hub20_DeviceAnthracite", smooth=False))
        objs.append(make_cyl_between_u(f"VentHangerN_{fx}", (fx, 3.41, 4.12), (fx, HALL_H, 4.12), 0.016, mat="Mat_Hub20_WorkshopSteel"))

    # Overhead Steel Cable Tray + Wire Conduit Bundles along East side (X=+3.15, Y=3.32) — authentic industrial ceiling!
    objs.append(make_box_u("CableTray_Base", (0.28, 0.025, 11.40), (3.12, 3.30, -1.65), mat="Mat_Hub20_WorkshopSteel"))
    for side in (-0.135, 0.135):
        objs.append(make_box_u(f"CableTray_Rail_{side}", (0.02, 0.07, 11.40), (3.12 + side, 3.33, -1.65), mat="Mat_Hub20_DeviceAnthracite"))
    for ci, cx_off in enumerate((-0.07, 0.0, 0.07)):
        objs.append(make_cyl_u(f"CableRun_{ci}", 0.016, 11.30, (3.12 + cx_off, 3.33, -1.65), axis='Z', mat=("Mat_Hub20_CastIron" if ci != 1 else "Mat_WeaponAccentRed")))
    for hz in (-6.5, -4.0, -1.5, 1.0, 3.4):
        for side in (-0.135, 0.135):
            objs.append(make_cyl_between_u(f"CableHanger_{hz}_{side}", (3.12 + side, 3.35, hz), (3.12 + side, HALL_H, hz), 0.010, mat="Mat_Hub20_WorkshopSteel"))

    # Twin ABC Air Filtration Canisters with Pressure Gauges & Bolted Wall Brackets
    for idx, fx in enumerate((-0.78, -0.32)):
        objs.append(make_cyl_u(f"AbcFilter_{idx}", 0.17, 0.92, (fx, 2.38, 4.24), axis='Y', mat="Mat_Hub20_RadioHammertone"))
        objs.append(make_cyl_u(f"AbcCapT_{idx}", 0.195, 0.065, (fx, 2.85, 4.24), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
        objs.append(make_cyl_u(f"AbcCapB_{idx}", 0.195, 0.065, (fx, 1.91, 4.24), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
        objs.append(make_cyl_u(f"AbcPipe_{idx}", 0.055, 0.42, (fx, 3.06, 4.22), axis='Y', mat="Mat_Hub20_SpiralDuct"))
        objs.append(make_box_u(f"AbcBand_{idx}", (0.37, 0.065, 0.07), (fx, 2.40, 4.06), mat="Mat_QuarantineYellow"))
        # Brass pressure gauge dial facing south
        objs.append(make_cyl_u(f"AbcGauge_{idx}", 0.045, 0.025, (fx, 2.58, 4.05), axis='Z', mat="Mat_Hub20_BrassAccent"))
        objs.append(make_cyl_u(f"AbcGaugeFace_{idx}", 0.036, 0.028, (fx, 2.58, 4.045), axis='Z', mat="Mat_Hub20_CeramicCream"))

    # East Wall Steel Heating Pipes + Red Shut-off Valves + Brackets
    for py in (2.82, 3.00):
        objs.append(make_cyl_u(f"EastPipe_{py}", 0.042, 12.60, (HALL_X_MAX - 0.15, py, -1.95), axis='Z', mat="Mat_Hub20_SpiralDuct"))
    for vz in (-5.6, -2.2, 1.4):
        objs.append(make_torus_u(f"RedValve_{vz}", 0.095, 0.016, (HALL_X_MAX - 0.26, 2.82, vz), rot_deg_u=(0, 0, 90), mat="Mat_WeaponAccentRed"))

    # Emergency Power Breaker / Fuse Box
    fx_box = -1.62
    objs.append(make_box_u("FuseBoxBody", (0.72, 0.92, 0.24), (fx_box, 1.82, HALL_Z_MAX - 0.14), mat="Mat_Hub20_DeviceAnthracite", bevel=0.02))
    objs.append(make_box_u("FuseBoxDoor", (0.64, 0.84, 0.04), (fx_box, 1.82, HALL_Z_MAX - 0.27), mat="Mat_Hub20_CabinetGrey", bevel=0.01))
    objs.append(make_box_u("FuseHazardPlate", (0.22, 0.14, 0.02), (fx_box + 0.14, 2.06, HALL_Z_MAX - 0.30), mat="Mat_Hub20_HazardChevron"))
    objs.append(make_box_u("FuseLedG", (0.04, 0.04, 0.03), (fx_box - 0.18, 2.10, HALL_Z_MAX - 0.30), mat="Mat_TritiumSight"))
    objs.append(make_box_u("FuseLedA", (0.04, 0.04, 0.03), (fx_box - 0.18, 2.02, HALL_Z_MAX - 0.30), mat="Mat_AmberEmissive"))
    objs.append(make_box_u("FuseLedR", (0.04, 0.04, 0.03), (fx_box - 0.18, 1.94, HALL_Z_MAX - 0.30), mat="Mat_EmissiveRedCross"))
    for cx in (fx_box - 0.18, fx_box, fx_box + 0.18):
        objs.append(make_cyl_between_u(f"Conduit_{cx}", (cx, 2.28, HALL_Z_MAX - 0.04), (cx, HALL_H, HALL_Z_MAX - 0.04), 0.018, mat="Mat_Hub20_WorkshopSteel"))

    qsign = make_box_u("BunkerQuarantineSign", (0.76, 0.38, 0.035), (-1.62, 2.68, HALL_Z_MAX - 0.09), mat="Mat_SignQuarantine")
    apply_planar_uv_face_fit(qsign)
    objs.append(qsign)

    # Heavy Floor Rubber Power Cables
    objs.append(make_box_u("Cable_Main1", (0.065, 0.028, 3.20), (1.35, 0.014, 2.55), rot_deg_u=(0, 8, 0), mat="Mat_Hub20_CastIron", bevel=0.01))
    objs.append(make_box_u("Cable_Main2", (2.40, 0.028, 0.065), (2.75, 0.014, 1.05), rot_deg_u=(0, -6, 0), mat="Mat_Hub20_CastIron", bevel=0.01))

    # =========================================================================
    # HERO CIVIL-DEFENSE BLAST DOOR PORTAL (Co-op Airlock)
    # =========================================================================
    dx, dz = -3.35, HALL_Z_MAX - 0.04
    door_w, door_h, sill_h = 1.56, 2.24, 0.16
    top_y = sill_h + door_h
    objs.append(make_box_u("BlastPillar_L", (0.34, top_y + 0.34, 0.44), (dx - door_w * 0.5 - 0.25, (top_y + 0.34) * 0.5, dz - 0.04), mat="Mat_Hub20_MonolithConcrete", bevel=0.025))
    objs.append(make_box_u("BlastPillar_R", (0.34, top_y + 0.34, 0.44), (dx + door_w * 0.5 + 0.25, (top_y + 0.34) * 0.5, dz - 0.04), mat="Mat_Hub20_MonolithConcrete", bevel=0.025))
    objs.append(make_box_u("BlastPillarBase_L", (0.40, 0.22, 0.50), (dx - door_w * 0.5 - 0.25, 0.11, dz - 0.06), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015))
    objs.append(make_box_u("BlastPillarBase_R", (0.40, 0.22, 0.50), (dx + door_w * 0.5 + 0.25, 0.11, dz - 0.06), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015))
    objs.append(make_box_u("BlastLintel_Outer", (door_w + 0.84, 0.32, 0.46), (dx, top_y + 0.20, dz - 0.05), mat="Mat_Hub20_MonolithConcrete", bevel=0.025))
    objs.append(make_box_u("BlastSteelJamb_L", (0.14, top_y, 0.38), (dx - door_w * 0.5 - 0.04, top_y * 0.5, dz - 0.08), mat="Mat_Hub20_BlastArmorSteel", bevel=0.012))
    objs.append(make_box_u("BlastSteelJamb_R", (0.14, top_y, 0.38), (dx + door_w * 0.5 + 0.04, top_y * 0.5, dz - 0.08), mat="Mat_Hub20_BlastArmorSteel", bevel=0.012))
    objs.append(make_box_u("BlastSteelHeader", (door_w + 0.24, 0.16, 0.40), (dx, top_y + 0.06, dz - 0.09), mat="Mat_Hub20_BlastArmorSteel", bevel=0.014))
    for by in (0.45, 0.95, 1.45, 1.95, 2.32):
        for side in (-1.0, 1.0):
            objs.append(make_cyl_u(f"BlastBolt_{side}_{by}", 0.020, 0.032, (dx + side * (door_w * 0.5 + 0.05), by, dz - 0.28), axis='Z', segments=6, smooth=False, mat="Mat_Hub20_WorkshopSteel"))
    for bx_off in (-0.58, -0.20, 0.20, 0.58):
        objs.append(make_cyl_u(f"BlastTopBolt_{bx_off}", 0.020, 0.032, (dx + bx_off, top_y + 0.06, dz - 0.30), axis='Z', segments=6, smooth=False, mat="Mat_Hub20_WorkshopSteel"))
    objs.append(make_box_u("BlastSillPlate", (door_w + 0.16, sill_h, 0.44), (dx, sill_h * 0.5, dz - 0.10), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015))
    bs_chev = make_box_u("BlastSillStripe", (door_w + 0.08, 0.058, 0.035), (dx, sill_h - 0.035, dz - 0.32), mat="Mat_Hub20_HazardChevron")
    apply_box_uv(bs_chev, 1.2)
    objs.append(bs_chev)
    objs.append(make_box_u("BlastGasket_L", (0.045, door_h + 0.02, 0.12), (dx - door_w * 0.5 + 0.04, sill_h + door_h * 0.5, dz - 0.14), mat="Mat_Hub20_CastIron", bevel=0.008))
    objs.append(make_box_u("BlastGasket_R", (0.045, door_h + 0.02, 0.12), (dx + door_w * 0.5 - 0.04, sill_h + door_h * 0.5, dz - 0.14), mat="Mat_Hub20_CastIron", bevel=0.008))
    objs.append(make_box_u("BlastGasket_T", (door_w - 0.04, 0.045, 0.12), (dx, top_y - 0.01, dz - 0.14), mat="Mat_Hub20_CastIron", bevel=0.008))
    leaf_h = door_h - 0.02
    leaf = make_box_u("BlastDoorLeaf", (door_w - 0.09, leaf_h, 0.15), (dx, sill_h + leaf_h * 0.5, dz - 0.13), mat="Mat_BunkerSteelDoor", bevel=0.016)
    apply_planar_uv_face_fit(leaf)
    objs.append(leaf)
    for ry in (0.58, 1.98):
        objs.append(make_box_u(f"BlastRib_{ry}", (door_w - 0.22, 0.09, 0.06), (dx, ry, dz - 0.215), mat="Mat_Hub20_BlastArmorSteel", bevel=0.01))
    for hy in (0.56, 1.28, 2.00):
        objs.append(make_cyl_u(f"BlastHinge_{hy}", 0.052, 0.24, (dx - door_w * 0.5 + 0.02, hy, dz - 0.24), axis='Y', mat="Mat_Hub20_BlastArmorSteel"))
        objs.append(make_box_u(f"BlastHingeStrap_{hy}", (0.20, 0.12, 0.04), (dx - door_w * 0.5 + 0.12, hy, dz - 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.008))
    wx_w, wy_w, wz_w = dx + 0.10, 1.26, dz - 0.31
    objs.append(make_box_u("LockGearBox", (0.24, 0.24, 0.08), (wx_w, wy_w, dz - 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.012))
    objs.append(make_cyl_u("LockBar_H", 0.020, door_w - 0.18, (dx + 0.02, wy_w, dz - 0.23), axis='X', mat="Mat_Hub20_WorkshopSteel"))
    objs.append(make_cyl_u("LockBar_V", 0.018, 1.56, (wx_w, wy_w, dz - 0.23), axis='Y', mat="Mat_Hub20_WorkshopSteel"))
    objs.append(make_cyl_u("WheelHub", 0.072, 0.13, (wx_w, wy_w, dz - 0.26), axis='Z', mat="Mat_Hub20_BlastArmorSteel"))
    objs.append(make_torus_u("WheelRim", 0.24, 0.026, (wx_w, wy_w, wz_w), rot_deg_u=(90, 0, 0), mat="Mat_WeaponAccentRed"))
    for i in range(6):
        objs.append(make_cyl_u(f"WheelSpoke_{i}", 0.014, 0.44, (wx_w, wy_w, wz_w), axis='Y', rot_deg_u=(0, 0, i * 30.0), mat="Mat_Hub20_WorkshopSteel"))
    objs.append(make_box_u("AirlockLampBar", (2.06, 0.24, 0.22), (dx, 2.78, dz - 0.16), mat="Mat_Hub20_DeviceAnthracite", bevel=0.018))
    objs.append(make_box_u("AirlockLampVisor", (2.12, 0.035, 0.28), (dx, 2.91, dz - 0.20), mat="Mat_Hub20_BlastArmorSteel", bevel=0.008))
    # Wall intercom handset & pressure gauge right beside Blast Door
    objs.append(make_box_u("AirlockIntercom", (0.16, 0.26, 0.10), (dx + 1.06, 1.48, dz - 0.20), mat="Mat_Hub20_DeviceAnthracite", bevel=0.01))
    objs.append(make_box_u("AirlockIntercomLed", (0.04, 0.02, 0.02), (dx + 1.06, 1.56, dz - 0.26), mat="Mat_TritiumSight"))

    # =========================================================================
    # UPGRADED ARMORY OPEN STEEL CABINET (Matte Charcoal Back + Warm LED Strip!)
    # =========================================================================
    ax, az, ayaw = 0.62, 2.48, 186.0
    objs.append(make_box_u("ArmoryRack_Back", (1.42, 2.06, 0.05), local_to_world_u((ax, 0, az), ayaw, 0.0, 1.03, -0.205), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_DeviceAnthracite", bevel=0.008))
    objs.append(make_box_u("ArmoryRack_SideL", (0.05, 2.06, 0.46), local_to_world_u((ax, 0, az), ayaw, -0.685, 1.03, 0.0), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_BlastArmorSteel", bevel=0.008))
    objs.append(make_box_u("ArmoryRack_SideR", (0.05, 2.06, 0.46), local_to_world_u((ax, 0, az), ayaw, 0.685, 1.03, 0.0), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_BlastArmorSteel", bevel=0.008))
    objs.append(make_box_u("ArmoryRack_Top", (1.42, 0.055, 0.46), local_to_world_u((ax, 0, az), ayaw, 0.0, 2.032, 0.0), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_BlastArmorSteel", bevel=0.008))
    objs.append(make_box_u("ArmoryRack_Plinth", (1.40, 0.08, 0.44), local_to_world_u((ax, 0, az), ayaw, 0.0, 0.04, 0.0), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_CastIron", bevel=0.006))
    objs.append(make_box_u("ArmoryRack_Peg", (1.30, 1.44, 0.03), local_to_world_u((ax, 0, az), ayaw, 0.0, 1.24, -0.155), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_GunsmithMat"))
    # Subtle warm interior light bar under cabinet top lip so weapons read crisply (zero blue wash!)
    objs.append(make_box_u("ArmoryRack_Led", (1.18, 0.02, 0.035), local_to_world_u((ax, 0, az), ayaw, 0.0, 1.99, 0.08), rot_deg_u=(0, ayaw, 0), mat="Mat_BunkerLampEmissive"))
    objs.append(make_box_u("ArmoryRack_BaseShelf", (1.31, 0.05, 0.40), local_to_world_u((ax, 0, az), ayaw, 0.0, 0.44, 0.01), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_WorkbenchBeech", bevel=0.008))
    objs.append(make_box_u("ArmoryRack_Ammo1", (0.34, 0.22, 0.20), local_to_world_u((ax, 0, az), ayaw, -0.40, 0.575, 0.04), rot_deg_u=(0, ayaw + 8, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.01))
    objs.append(make_box_u("ArmoryRack_Ammo2", (0.34, 0.22, 0.20), local_to_world_u((ax, 0, az), ayaw, 0.36, 0.575, 0.03), rot_deg_u=(0, ayaw - 12, 0), mat="Mat_QuarantineYellow", bevel=0.01))
    objs.append(make_cyl_u("ArmoryRack_Helmet", 0.145, 0.16, local_to_world_u((ax, 0, az), ayaw, 0.0, 0.545, 0.04), axis='Y', mat="Mat_Hub20_RadioHammertone"))

    # Viktor's Personal Dossier Corkboard (X=-1.18, Z=+2.38, rotY=162°)
    bx_d, bz_d, byaw_d = -1.18, 2.38, 162.0
    objs.append(make_box_u("DossierFrame", (1.28, 0.96, 0.07), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 1.56, 0.0), rot_deg_u=(0, byaw_d, 0), mat="Mat_Hub20_CrewWood", bevel=0.015))
    dboard = make_box_u("DossierBoardFace", (1.18, 0.86, 0.03), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 1.56, 0.045), rot_deg_u=(0, byaw_d, 0), mat="Mat_Hub_DossierBoard")
    apply_planar_uv_face_fit(dboard)
    objs.append(dboard)
    for sx in (-0.56, 0.56):
        objs.append(make_box_u(f"DossierLeg_{sx}", (0.06, 2.02, 0.06), local_to_world_u((bx_d, 0, bz_d), byaw_d, sx, 1.01, -0.02), rot_deg_u=(0, byaw_d, 0), mat="Mat_Hub20_WorkshopSteel"))
        objs.append(make_box_u(f"DossierFoot_{sx}", (0.10, 0.05, 0.44), local_to_world_u((bx_d, 0, bz_d), byaw_d, sx, 0.025, -0.02), rot_deg_u=(0, byaw_d, 0), mat="Mat_Hub20_WorkshopSteel"))
    objs.append(make_box_u("DossierLampHood", (0.36, 0.06, 0.14), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 2.08, 0.14), rot_deg_u=(22, byaw_d, 0), mat="Mat_Hub20_LampEnamel", bevel=0.008))
    objs.append(make_box_u("DossierLampGlow", (0.30, 0.02, 0.08), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 2.05, 0.13), rot_deg_u=(22, byaw_d, 0), mat="Mat_BunkerLampEmissive"))

    join_group(objs, "Shell_StaticBunker", (0.0, 0.0, 0.0), parent=root_empty)

    # =========================================================================
    # 8 AUDITED CEILING PENDANT LAMPS + 2 NEW LOUNGE/KITCHEN PENDANTS (10 TOTAL!)
    # =========================================================================
    def build_ceiling_pendant_lamp(tag, ux, uy, uz, ceiling_y):
        l_objs = []
        l_objs.append(make_cyl_u(f"LampCanopy_{tag}", 0.085, 0.04, (ux, ceiling_y - 0.02, uz), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
        rod_bot_y = uy + 0.22
        l_objs.append(make_cyl_between_u(f"LampRod_{tag}", (ux, ceiling_y - 0.03, uz), (ux, rod_bot_y, uz), 0.014, mat="Mat_Hub20_WorkshopSteel"))
        l_objs.append(make_cyl_u(f"LampSocket_{tag}", 0.058, 0.11, (ux, uy + 0.17, uz), axis='Y', r_top=0.040, mat="Mat_Hub20_DeviceAnthracite"))
        l_objs.extend(make_hollow_lamp_shade_u(
            f"LampDome_{tag}", top_u=(ux, uy + 0.13, uz), bottom_u=(ux, uy - 0.03, uz),
            r_top=0.068, r_bot=0.22, outer_mat="Mat_Hub20_LampEnamel", inner_mat="Mat_Hub20_LampReflector", segments=24))
        l_objs.append(make_uv_sphere_u(f"LampGlobe_{tag}", 0.072, (ux, uy - 0.02, uz), mat="Mat_BunkerLampEmissive", scale_u=(1.0, 1.25, 1.0)))
        cage_top_y, cage_bot_y = uy - 0.02, uy - 0.135
        cage_r_top, cage_r_bot = 0.125, 0.105
        l_objs.append(make_torus_u(f"LampCageRingTop_{tag}", cage_r_top, 0.006, (ux, cage_top_y, uz), mat="Mat_Hub20_WorkshopSteel"))
        l_objs.append(make_torus_u(f"LampCageRingBot_{tag}", cage_r_bot, 0.006, (ux, cage_bot_y, uz), mat="Mat_Hub20_WorkshopSteel"))
        for k in range(4):
            ang = k * (math.pi * 0.5) + math.pi * 0.25
            ca, sa = math.cos(ang), math.sin(ang)
            p_socket = (ux + ca * 0.070, uy + 0.06, uz + sa * 0.070)
            p_top = (ux + ca * cage_r_top, cage_top_y, uz + sa * cage_r_top)
            p_bot = (ux + ca * cage_r_bot, cage_bot_y, uz + sa * cage_r_bot)
            p_tip = (ux, cage_bot_y - 0.015, uz)
            l_objs.append(make_cyl_between_u(f"LampCageStem_{tag}_{k}", p_socket, p_top, 0.0055, mat="Mat_Hub20_WorkshopSteel", segments=8))
            l_objs.append(make_cyl_between_u(f"LampCageRib_{tag}_{k}", p_top, p_bot, 0.0055, mat="Mat_Hub20_WorkshopSteel", segments=8))
            l_objs.append(make_cyl_between_u(f"LampCageCross_{tag}_{k}", p_bot, p_tip, 0.0055, mat="Mat_Hub20_WorkshopSteel", segments=8))
        join_group(l_objs, f"CeilingLamp_{tag}", (ux, ceiling_y, uz), parent=root_empty)

    # 8 audited lamps (exact coordinates clear of VentDuct/CrossBeams/Stringers!)
    build_ceiling_pendant_lamp("Center",    0.00, 3.24,  1.12, HALL_H)
    build_ceiling_pendant_lamp("Workbench", 3.65, 3.24, -1.32, HALL_H)
    build_ceiling_pendant_lamp("MapTable", -3.15, 3.24, -1.32, HALL_H)
    build_ceiling_pendant_lamp("Airlock",  -3.15, 3.24,  3.25, HALL_H)
    build_ceiling_pendant_lamp("Crew",     -3.15, 3.24, -3.78, HALL_H)
    build_ceiling_pendant_lamp("Radio",     3.65, 3.24, -3.78, HALL_H)
    build_ceiling_pendant_lamp("GarageF",   2.95, 3.06,  7.20, GAR_BAY_H)
    build_ceiling_pendant_lamp("GarageB",   2.95, 3.06,  9.35, GAR_BAY_H)
    # 2 extra warm lounge pendant lamps directly over the expanded 5-seat Mess Table & Kitchenette!
    build_ceiling_pendant_lamp("LoungeTableW", -3.25, 2.58, -5.85, HALL_H)
    build_ceiling_pendant_lamp("Kitchen",      -2.35, 2.66, -7.12, HALL_H)

    for i, lx in enumerate([-0.45, -0.15, 0.15, 0.45]):
        pos = local_to_world_u((ax, 0, az), ayaw, lx, 1.34, -0.06)
        make_empty_u(f"Anchor_ArmoryWeapon_{i}", pos, (0.0, ayaw, 0.0), parent=root_empty)


# ---------------------------------------------------------------------------
# 2. TACTICAL MAP TABLE (West-Center X=-3.65, Z=-0.80 — exact verified anchors!)
# ---------------------------------------------------------------------------

def build_tactical_map_table(root_empty):
    tx, tz, tyaw = -3.65, -0.80, 96.0
    tilt_deg = 14.0
    rad_t = math.radians(tilt_deg)
    ct, st = math.cos(rad_t), math.sin(rad_t)
    table_h = 0.88
    slab_w, slab_h, slab_d = 2.28, 0.06, 1.32
    map_w, map_d = 1.92, 1.08

    def table_plane_world(lx, ly_normal, lz_plane):
        ly = -lz_plane * st + ly_normal * ct
        lz = lz_plane * ct + ly_normal * st
        return local_to_world_u((tx, table_h, tz), tyaw, lx, ly, lz)

    base_objs = []
    for sx in (-1.02, 1.02):
        for sz in (-0.54, 0.54):
            underside_y = table_h - sz * math.tan(rad_t) - (slab_h * 0.5) / ct
            leg_h = underside_y - 0.01
            base_objs.append(make_box_u(f"MapLeg_{sx}_{sz}", (0.065, leg_h, 0.065),
                local_to_world_u((tx, 0.0, tz), tyaw, sx, leg_h * 0.5, sz),
                rot_deg_u=(0, tyaw, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.005))
            base_objs.append(make_box_u(f"MapLegFoot_{sx}_{sz}", (0.09, 0.025, 0.09),
                local_to_world_u((tx, 0.0, tz), tyaw, sx, 0.0125, sz),
                rot_deg_u=(0, tyaw, 0), mat="Mat_Hub20_CastIron"))
    for sx in (-1.02, 1.02):
        base_objs.append(make_box_u(f"MapSideRail_{sx}", (0.045, 0.045, 1.08),
            local_to_world_u((tx, 0.24, tz), tyaw, sx, 0.0, 0.0), rot_deg_u=(0, tyaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    base_objs.append(make_box_u("MapTable_Crossbar", (2.06, 0.055, 0.055),
        local_to_world_u((tx, 0.24, tz), tyaw, 0.0, 0.0, 0.0), rot_deg_u=(0, tyaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    # Under-table rolled-map storage rack with 3 map tubes!
    base_objs.append(make_box_u("MapTubeShelf", (1.68, 0.025, 0.34), local_to_world_u((tx, 0.275, tz), tyaw, 0.0, 0.0, 0.0), rot_deg_u=(0, tyaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.005))
    for ti, tz_o in enumerate((-0.09, 0.0, 0.09)):
        base_objs.append(make_cyl_u(f"MapRoll_{ti}", 0.036, 1.05 + ti * 0.08, local_to_world_u((tx, 0.325, tz), tyaw, -0.06 + ti * 0.05, 0.0, tz_o), axis='X', rot_deg_u=(0, tyaw + (ti - 1) * 4, 0), mat="Mat_Hub20_CeramicCream"))
    for side_z in (-0.54, 0.54):
        base_objs.append(make_box_u(f"MapApronZ_{side_z}", (2.10, 0.055, 0.045), table_plane_world(0.0, -slab_h * 0.5 - 0.026, side_z), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    for side_x in (-1.02, 1.02):
        base_objs.append(make_box_u(f"MapApronX_{side_x}", (0.045, 0.055, 1.12), table_plane_world(side_x, -slab_h * 0.5 - 0.026, 0.0), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    base_objs.append(make_box_u("MapTable_Slab", (slab_w, slab_h, slab_d), table_plane_world(0.0, 0.0, 0.0), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_WorkbenchBeech", bevel=0.014, uv_scale=0.55))
    base_objs.append(make_box_u("MapTable_LipFront", (slab_w + 0.02, 0.052, 0.032), table_plane_world(0.0, slab_h * 0.5 + 0.008, slab_d * 0.5 - 0.010), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_QuarantineYellow", bevel=0.006))
    for side_x in (-slab_w * 0.5, slab_w * 0.5):
        base_objs.append(make_box_u(f"MapTable_SideTrim_{side_x}", (0.024, slab_h + 0.008, slab_d + 0.01), table_plane_world(side_x, 0.0, 0.0), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    # Brass corner map-weight plates on all 4 map corners
    top_n = slab_h * 0.5
    for cx in (-map_w * 0.48, map_w * 0.48):
        for cz in (-map_d * 0.46, map_d * 0.46):
            base_objs.append(make_box_u(f"MapCornerBrass_{cx:.2f}_{cz:.2f}", (0.075, 0.010, 0.075), table_plane_world(cx, top_n + 0.007, cz), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_BrassAccent", bevel=0.002))
    lamp_y = 2.08
    base_objs.append(make_box_u("MapLamp_Bar", (1.72, 0.075, 0.14), local_to_world_u((tx, lamp_y, tz), tyaw, 0, 0, -0.05), rot_deg_u=(0, tyaw, 0), mat="Mat_Hub20_LampEnamel", bevel=0.014))
    base_objs.append(make_box_u("MapLamp_Glow", (1.60, 0.022, 0.08), local_to_world_u((tx, lamp_y - 0.036, tz), tyaw, 0, 0, -0.05), rot_deg_u=(0, tyaw, 0), mat="Mat_BunkerLampEmissive"))
    for sx in (-0.68, 0.68):
        p_bar = local_to_world_u((tx, lamp_y + 0.035, tz), tyaw, sx, 0, -0.05)
        p_ceil = local_to_world_u((tx, HALL_H, tz), tyaw, sx, 0, -0.05)
        base_objs.append(make_cyl_between_u(f"MapLamp_Cord_{sx}", p_bar, p_ceil, 0.011, mat="Mat_Hub20_WorkshopSteel"))
        base_objs.append(make_cyl_u(f"MapLamp_Canopy_{sx}", 0.045, 0.025, (p_ceil[0], HALL_H - 0.012, p_ceil[2]), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    base_objs.append(make_box_u("MapClipboard", (0.16, 0.014, 0.26), table_plane_world(-1.05, top_n + 0.007, 0.18), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.003))
    base_objs.append(make_box_u("MapPaperSheet", (0.13, 0.005, 0.21), table_plane_world(-1.05, top_n + 0.015, 0.18), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_CeramicCream"))
    base_objs.append(make_box_u("MapClipMetal", (0.07, 0.010, 0.025), table_plane_world(-1.05, top_n + 0.019, 0.06), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_BrushedStainless"))
    base_objs.append(make_cyl_u("MapCompassBody", 0.042, 0.018, table_plane_world(1.05, top_n + 0.009, 0.22), axis='Y', rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_BrassAccent"))
    base_objs.append(make_cyl_u("MapCompassDial", 0.032, 0.006, table_plane_world(1.05, top_n + 0.019, 0.22), axis='Y', rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_CeramicCream"))
    base_objs.append(make_box_u("MapRuler", (0.04, 0.008, 0.36), table_plane_world(1.05, top_n + 0.004, -0.24), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_BrushedStainless"))
    join_group(base_objs, "Mod_MapTable_Base", (tx, 0.0, tz), parent=root_empty)

    surf_pos = table_plane_world(0.0, top_n + 0.005, 0.0)
    map_sheet = make_box_u("Mod_MapTable_Surface", (map_w, 0.008, map_d), surf_pos, rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub_TacticalMapTable")
    apply_planar_uv_face_fit(map_sheet, flip_u=False, flip_v=False)
    map_sheet.parent = root_empty

    def map_anchor_world(u_norm, v_topdown, lift=0.010):
        return table_plane_world((0.5 - u_norm) * map_w, top_n + lift, (v_topdown - 0.5) * map_d)

    make_empty_u("Anchor_Map_TL", map_anchor_world(0.0, 0.0), (tilt_deg, tyaw, 0), parent=root_empty)
    make_empty_u("Anchor_Map_TR", map_anchor_world(1.0, 0.0), (tilt_deg, tyaw, 0), parent=root_empty)
    make_empty_u("Anchor_Map_BL", map_anchor_world(0.0, 1.0), (tilt_deg, tyaw, 0), parent=root_empty)
    make_empty_u("Anchor_Map_BR", map_anchor_world(1.0, 1.0), (tilt_deg, tyaw, 0), parent=root_empty)


# ---------------------------------------------------------------------------
# 3. GUNSMITH WORKBENCH (East Wall X=+4.74, Z=-0.25 — exact verified bounds!)
# ---------------------------------------------------------------------------

def build_workbench_modules(root_empty):
    wx, wz = HALL_X_MAX - 0.86, -0.25
    bench_l, bench_d, bench_h = 3.00, 0.88, 0.92
    lv1 = []
    for sz in (-bench_l * 0.5 + 0.12, 0.0, bench_l * 0.5 - 0.12):
        for sx in (-bench_d * 0.5 + 0.07, bench_d * 0.5 - 0.07):
            lv1.append(make_box_u(f"BenchLeg_{sz}_{sx}", (0.06, bench_h - 0.04, 0.06), (wx + sx, (bench_h - 0.04) * 0.5, wz + sz), mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_box_u("BenchApronFront", (0.04, 0.065, bench_l - 0.16), (wx - bench_d * 0.5 + 0.07, bench_h - 0.065, wz), mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_box_u("BenchApronBack", (0.04, 0.065, bench_l - 0.16), (wx + bench_d * 0.5 - 0.07, bench_h - 0.065, wz), mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_box_u("BenchLowerShelf", (bench_d - 0.10, 0.04, bench_l - 0.14), (wx, 0.24, wz), mat="Mat_Hub20_WorkshopSteel", bevel=0.006))
    lv1.append(make_box_u("BenchTop", (bench_d + 0.02, 0.08, bench_l + 0.04), (wx, bench_h, wz), mat="Mat_Hub20_WorkbenchBeech", bevel=0.012, uv_scale=0.50))
    lv1.append(make_box_u("BenchEdgeTrim", (0.025, 0.082, bench_l + 0.04), (wx - bench_d * 0.5 - 0.015, bench_h, wz), mat="Mat_Hub20_WorkshopSteel"))
    mat_top_y = bench_h + 0.052
    lv1.append(make_box_u("GunsmithMat", (0.58, 0.012, 1.16), (wx - 0.06, bench_h + 0.046, wz + 0.04), mat="Mat_Hub20_GunsmithMat", bevel=0.003))
    lv1.append(make_box_u("ToolCabBody", (0.70, 0.60, 0.68), (wx - 0.02, 0.56, wz - 0.96), mat="Mat_WeaponAccentRed", bevel=0.014))
    for d in range(4):
        dy = 0.34 + d * 0.14
        lv1.append(make_box_u(f"ToolDrawer_{d}", (0.035, 0.11, 0.60), (wx - 0.38, dy, wz - 0.96), mat="Mat_WeaponAccentRed", bevel=0.006))
        lv1.append(make_box_u(f"ToolHandle_{d}", (0.025, 0.022, 0.28), (wx - 0.405, dy + 0.02, wz - 0.96), mat="Mat_Hub20_BrushedStainless"))
    vx, vy, vz = wx - 0.33, bench_h + 0.10, wz - 0.72
    lv1.append(make_box_u("ViseBase", (0.20, 0.09, 0.16), (vx, bench_h + 0.085, vz), mat="Mat_Hub20_WorkshopSteel", bevel=0.010))
    lv1.append(make_box_u("ViseJawF", (0.065, 0.13, 0.16), (vx + 0.05, vy + 0.045, vz), mat="Mat_Hub20_DeviceAnthracite", bevel=0.008))
    lv1.append(make_box_u("ViseJawM", (0.065, 0.13, 0.16), (vx - 0.075, vy + 0.045, vz), mat="Mat_Hub20_DeviceAnthracite", bevel=0.008))
    lv1.append(make_cyl_u("ViseScrew", 0.016, 0.26, (vx - 0.15, vy + 0.015, vz), axis='X', mat="Mat_Hub20_BrushedStainless"))
    lv1.append(make_cyl_u("ViseHandle", 0.011, 0.24, (vx - 0.25, vy + 0.015, vz), axis='Z', mat="Mat_Hub20_BrushedStainless"))
    px = HALL_X_MAX - 0.40
    lv1.append(make_box_u("PegBacking", (0.045, 1.04, 2.74), (px - 0.02, 1.66, wz), mat="Mat_Hub20_WorkshopSteel", bevel=0.008))
    lv1.append(make_box_u("PegInner", (0.025, 0.92, 2.62), (px - 0.042, 1.66, wz), mat="Mat_Hub20_GunsmithMat"))
    lv1.append(make_box_u("UpperShelf", (0.36, 0.045, 2.76), (px - 0.18, 2.26, wz), mat="Mat_Hub20_WorkshopSteel", bevel=0.008))
    for i, bo in enumerate((-1.05, -0.52, 0.0, 0.52, 1.05)):
        lv1.append(make_box_u(f"PartsBin_{i}", (0.26, 0.18, 0.30), (px - 0.19, 2.38, wz + bo), mat=("Mat_QuarantineYellow" if i % 2 == 0 else "Mat_Hub20_LockerBlue"), bevel=0.01))
    for idx, (zo, wlen) in enumerate([(-1.12, 0.42), (-0.98, 0.35), (-0.85, 0.28)]):
        lv1.append(make_box_u(f"PegWrench_{idx}", (0.02, wlen, 0.032), (px - 0.072, 1.66, wz + zo), mat="Mat_Hub20_BrushedStainless"))
    lv1.append(make_box_u("PegHammerH", (0.024, 0.36, 0.032), (px - 0.072, 1.58, wz - 0.65), mat="Mat_Hub20_CrewWood"))
    lv1.append(make_box_u("PegHammerHead", (0.038, 0.055, 0.15), (px - 0.072, 1.78, wz - 0.65), mat="Mat_Hub20_DeviceAnthracite", bevel=0.006))
    for s in range(4):
        lv1.append(make_box_u(f"PegDriver_{s}", (0.018, 0.24, 0.022), (px - 0.072, 1.56, wz + 0.76 + s * 0.09), mat="Mat_Hub20_BrushedStainless"))
        lv1.append(make_box_u(f"PegDriverG_{s}", (0.026, 0.10, 0.032), (px - 0.072, 1.70, wz + 0.76 + s * 0.09), mat="Mat_WeaponAccentRed"))
    # Articulated spring-arm lamp
    p0 = (wx + 0.22, bench_h + 0.04, wz + 0.78)
    p1 = (wx + 0.22, bench_h + 0.10, wz + 0.78)
    p2 = (wx + 0.24, bench_h + 0.46, wz + 0.64)
    p3 = (wx - 0.02, bench_h + 0.66, wz + 0.32)
    p_target = (wx - 0.08, bench_h + 0.08, wz + 0.02)
    dir_v = (Vector(p_target) - Vector(p3)).normalized()
    p_shade_top = tuple(Vector(p3) + dir_v * 0.04)
    p_shade_bot = tuple(Vector(p3) + dir_v * 0.19)
    p_bulb = tuple(Vector(p3) + dir_v * 0.125)
    lv1.append(make_cyl_u("WorkLamp_Base", 0.085, 0.045, (p0[0], p0[1] + 0.022, p0[2]), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    lv1.append(make_cyl_between_u("WorkLamp_Stem", p0, p1, 0.022, mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_cyl_u("WorkLamp_Joint1", 0.024, 0.055, p1, axis='X', mat="Mat_Hub20_BrassAccent"))
    for off in (-0.016, 0.016):
        lv1.append(make_cyl_between_u(f"WorkLamp_Arm1_{off}", (p1[0] + off, p1[1], p1[2]), (p2[0] + off, p2[1], p2[2]), 0.008, mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_cyl_u("WorkLamp_Elbow", 0.024, 0.060, p2, axis='X', mat="Mat_Hub20_BrassAccent"))
    for off in (-0.014, 0.014):
        lv1.append(make_cyl_between_u(f"WorkLamp_Arm2_{off}", (p2[0] + off, p2[1], p2[2]), (p3[0] + off, p3[1], p3[2]), 0.008, mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_cyl_u("WorkLamp_Swivel", 0.022, 0.050, p3, axis='X', mat="Mat_Hub20_BrassAccent"))
    lv1.append(make_cyl_between_u("WorkLamp_Neck", p3, p_shade_top, 0.026, mat="Mat_Hub20_DeviceAnthracite"))
    lv1.extend(make_hollow_lamp_shade_u("WorkLamp_Shade", p_shade_top, p_shade_bot, 0.042, 0.135, "Mat_Hub20_LampEnamel", "Mat_Hub20_LampReflector", 24))
    lv1.append(make_uv_sphere_u("WorkLamp_Bulb", 0.040, p_bulb, mat="Mat_BunkerLampEmissive"))
    lv1.append(make_box_u("AmmoCan_1", (0.20, 0.22, 0.34), (wx + 0.14, bench_h + 0.15, wz + 1.15), rot_deg_u=(0, 12, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.012))
    lv1.append(make_cyl_u("OilBottle", 0.042, 0.16, (wx + 0.14, bench_h + 0.12, wz - 0.62), axis='Y', mat="Mat_QuarantineYellow"))
    lv1.append(make_box_u("UnderCrate_1", (0.62, 0.42, 0.78), (wx - 0.02, 0.47, wz + 0.85), rot_deg_u=(0, 4, 0), mat="Mat_Hub20_CrewWood", bevel=0.014))
    lv1.append(make_box_u("UnderCrate_2", (0.56, 0.36, 0.70), (wx - 0.04, 0.44, wz + 0.02), rot_deg_u=(0, -3, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.016))
    join_group(lv1, "Mod_Workbench_Lv1", (wx, 0.0, wz), parent=root_empty)

    make_empty_u("Anchor_Workbench_HeroWeapon", (wx - 0.06, mat_top_y, wz + 0.04), (0.0, 0.0, 0.0), parent=root_empty)

    lv2 = []
    px_p, pz_p = wx - 0.28, wz + 1.12
    lv2.append(make_box_u("ReloadPress_Base", (0.18, 0.06, 0.16), (px_p, bench_h + 0.07, pz_p), mat="Mat_WeaponAccentRed", bevel=0.008))
    lv2.append(make_box_u("ReloadPress_Frame", (0.06, 0.38, 0.12), (px_p + 0.06, bench_h + 0.26, pz_p), mat="Mat_WeaponAccentRed", bevel=0.01))
    lv2.append(make_box_u("ReloadPress_Head", (0.18, 0.07, 0.12), (px_p, bench_h + 0.43, pz_p), mat="Mat_WeaponAccentRed", bevel=0.008))
    lv2.append(make_cyl_u("ReloadPress_Ram", 0.022, 0.28, (px_p - 0.03, bench_h + 0.24, pz_p), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    lv2.append(make_cyl_between_u("ReloadPress_Lever", (px_p - 0.03, bench_h + 0.14, pz_p + 0.05), (px_p - 0.32, bench_h + 0.36, pz_p + 0.05), 0.012, mat="Mat_Hub20_WorkshopSteel"))
    lv2.append(make_uv_sphere_u("ReloadPress_Knob", 0.028, (px_p - 0.33, bench_h + 0.37, pz_p + 0.05), mat="Mat_Hub20_GunsmithMat"))
    lv2.append(make_box_u("SolderUnit", (0.24, 0.14, 0.28), (wx + 0.14, bench_h + 0.11, wz - 0.98), rot_deg_u=(0, -10, 0), mat="Mat_Hub20_DeviceAnthracite", bevel=0.01))
    lv2.append(make_box_u("SolderScreen", (0.02, 0.06, 0.12), (wx + 0.01, bench_h + 0.13, wz - 0.98), rot_deg_u=(0, -10, 0), mat="Mat_AmberEmissive"))
    lv2.append(make_box_u("BrassTray", (0.16, 0.035, 0.24), (wx + 0.14, bench_h + 0.058, wz + 0.56), mat="Mat_Hub20_BrassAccent", bevel=0.005))
    join_group(lv2, "Mod_Workbench_Lv2", (wx, 0.0, wz), parent=root_empty)

    lv3 = []
    dx_d, dz_d = wx + 0.04, wz - 1.24
    lv3.append(make_box_u("Drill_Base", (0.28, 0.05, 0.34), (dx_d, bench_h + 0.065, dz_d), mat="Mat_Hub20_DeviceAnthracite", bevel=0.008))
    lv3.append(make_cyl_u("Drill_Column", 0.035, 0.72, (dx_d + 0.08, bench_h + 0.44, dz_d), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    lv3.append(make_box_u("Drill_Table", (0.20, 0.03, 0.22), (dx_d - 0.04, bench_h + 0.38, dz_d), mat="Mat_Hub20_WorkshopSteel", bevel=0.005))
    lv3.append(make_box_u("Drill_Head", (0.34, 0.18, 0.22), (dx_d - 0.02, bench_h + 0.78, dz_d), mat="Mat_Hub20_RadioHammertone", bevel=0.015))
    lv3.append(make_cyl_u("Drill_Chuck", 0.028, 0.14, (dx_d - 0.10, bench_h + 0.64, dz_d), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    bp = make_box_u("Workbench_BlueprintPoster", (0.022, 0.60, 0.96), (px - 0.068, 1.67, wz + 0.05), mat="Mat_Hub_WorkbenchBlueprint")
    apply_planar_uv_face_fit(bp)
    lv3.append(bp)
    lv3.append(make_box_u("BenchLedHousing", (0.12, 0.05, 2.20), (px - 0.20, 2.20, wz), mat="Mat_Hub20_DeviceAnthracite"))
    lv3.append(make_box_u("BenchLedTube", (0.07, 0.02, 2.08), (px - 0.20, 2.17, wz), mat="Mat_BunkerLampEmissive"))
    join_group(lv3, "Mod_Workbench_Lv3", (wx, 0.0, wz), parent=root_empty)


# ---------------------------------------------------------------------------
# 4. MEDBAY & QUARANTINE STATION (West-North X=-5.04, Z=+1.08 — exact verified bounds!)
# ---------------------------------------------------------------------------

def build_medbay_modules(root_empty):
    mx, mz = HALL_X_MIN + 0.56, 1.08
    west_wall_x = HALL_X_MIN

    lv1 = []
    lv1.append(make_box_u("MedTableTop", (0.72, 0.05, 1.38), (mx, 0.90, mz), mat="Mat_Hub20_BrushedStainless", bevel=0.008))
    lv1.append(make_box_u("MedTableBackLip", (0.025, 0.06, 1.38), (mx - 0.35, 0.95, mz), mat="Mat_Hub20_BrushedStainless"))
    lv1.append(make_box_u("MedTableShelf", (0.66, 0.035, 1.30), (mx, 0.28, mz), mat="Mat_Hub20_BrushedStainless"))
    for sx in (-0.31, 0.31):
        for sz in (-0.62, 0.62):
            lv1.append(make_cyl_u(f"MedLeg_{sx}_{sz}", 0.022, 0.88, (mx + sx, 0.44, mz + sz), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    for idx, (zo, rot) in enumerate([(-0.38, 9), (0.20, -6)]):
        bx_c, by_c, bz_c = mx + 0.03, 0.925, mz + zo
        lv1.append(make_box_u(f"MedBoxLower_{idx}", (0.40, 0.16, 0.32), local_to_world_u((bx_c, by_c, bz_c), rot, 0, 0.08, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_MedEnamelWhite", bevel=0.014))
        lv1.append(make_box_u(f"MedBoxSeam_{idx}", (0.404, 0.012, 0.324), local_to_world_u((bx_c, by_c, bz_c), rot, 0, 0.165, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_DeviceAnthracite"))
        lv1.append(make_box_u(f"MedBoxLid_{idx}", (0.40, 0.065, 0.32), local_to_world_u((bx_c, by_c, bz_c), rot, 0, 0.202, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_MedEnamelWhite", bevel=0.014))
        lv1.append(make_box_u(f"MedBoxHandleBar_{idx}", (0.024, 0.018, 0.14), local_to_world_u((bx_c, by_c, bz_c), rot, 0, 0.268, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_BrushedStainless", bevel=0.004))
        for side_z in (-0.065, 0.065):
            lv1.append(make_box_u(f"MedBoxHandlePost_{idx}_{side_z}", (0.022, 0.036, 0.018), local_to_world_u((bx_c, by_c, bz_c), rot, 0, 0.248, side_z), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_BrushedStainless"))
            lv1.append(make_box_u(f"MedBoxLatch_{idx}_{side_z}", (0.016, 0.044, 0.028), local_to_world_u((bx_c, by_c, bz_c), rot, 0.204, 0.165, side_z * 1.45), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_BrushedStainless"))
        lv1.append(make_box_u(f"MedCrossV_{idx}", (0.006, 0.11, 0.036), local_to_world_u((bx_c, by_c, bz_c), rot, 0.202, 0.09, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_RedCrossEnamel"))
        lv1.append(make_box_u(f"MedCrossH_{idx}", (0.006, 0.036, 0.11), local_to_world_u((bx_c, by_c, bz_c), rot, 0.202, 0.09, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_RedCrossEnamel"))
    cab_x, cab_z = west_wall_x + 0.17, 0.84
    lv1.append(make_box_u("MedCabBody", (0.34, 0.82, 1.06), (cab_x, 1.88, cab_z), mat="Mat_Hub20_MedEnamelWhite", bevel=0.014))
    lv1.append(make_box_u("MedCabDoorSeam", (0.010, 0.76, 0.010), (cab_x + 0.171, 1.88, cab_z), mat="Mat_Hub20_DeviceAnthracite"))
    lv1.append(make_box_u("MedCabGlassFrame", (0.018, 0.64, 0.43), (cab_x + 0.168, 1.88, cab_z - 0.255), mat="Mat_Hub20_BrushedStainless", bevel=0.004))
    lv1.append(make_box_u("MedCabGlass", (0.014, 0.58, 0.37), (cab_x + 0.174, 1.88, cab_z - 0.255), mat="Mat_WindowDark"))
    lv1.append(make_box_u("MedCabHandleL", (0.028, 0.14, 0.018), (cab_x + 0.184, 1.86, cab_z - 0.042), mat="Mat_Hub20_BrushedStainless", bevel=0.004))
    lv1.append(make_box_u("MedCabHandleR", (0.028, 0.14, 0.018), (cab_x + 0.184, 1.86, cab_z + 0.042), mat="Mat_Hub20_BrushedStainless", bevel=0.004))
    lv1.append(make_cyl_u("MedCabLock", 0.014, 0.012, (cab_x + 0.176, 1.72, cab_z + 0.042), axis='X', mat="Mat_Hub20_BrushedStainless"))
    lv1.append(make_box_u("MedCabCrossV", (0.008, 0.26, 0.082), (cab_x + 0.174, 1.89, cab_z + 0.265), mat="Mat_Hub20_RedCrossEnamel"))
    lv1.append(make_box_u("MedCabCrossH", (0.008, 0.082, 0.26), (cab_x + 0.174, 1.89, cab_z + 0.265), mat="Mat_Hub20_RedCrossEnamel"))
    lv1.append(make_cyl_u("BioBarrel", 0.18, 0.62, (mx + 0.08, 0.31, mz + 0.86), axis='Y', mat="Mat_QuarantineYellow"))
    lv1.append(make_cyl_u("BioBarrelLid", 0.195, 0.05, (mx + 0.08, 0.635, mz + 0.86), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    join_group(lv1, "Mod_Medbay_Lv1", (mx, 0.0, mz), parent=root_empty)

    lv2 = []
    cx, cz = HALL_X_MIN + 2.02, mz + 0.12
    lv2.append(make_box_u("ExamCot_Frame", (0.76, 0.065, 1.76), (cx, 0.68, cz), mat="Mat_Hub20_BrushedStainless", bevel=0.008))
    lv2.append(make_box_u("ExamCot_Pad", (0.72, 0.105, 1.70), (cx, 0.765, cz), mat="Mat_Hub20_MedLeather", bevel=0.028))
    lv2.append(make_box_u("ExamCot_Pillow", (0.56, 0.085, 0.32), (cx, 0.855, cz + 0.60), mat="Mat_Hub20_MedEnamelWhite", bevel=0.022))
    for sx in (-0.33, 0.33):
        for sz in (-0.80, 0.80):
            lv2.append(make_cyl_u(f"ExamCot_Leg_{sx}_{sz}", 0.022, 0.66, (cx + sx, 0.33, cz + sz), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    ivx, ivz = cx - 0.56, cz + 0.62
    lv2.append(make_cyl_u("IvBase", 0.19, 0.035, (ivx, 0.0175, ivz), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    lv2.append(make_cyl_u("IvPole", 0.015, 1.92, (ivx, 0.98, ivz), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    lv2.append(make_box_u("IvBar", (0.32, 0.02, 0.02), (ivx, 1.92, ivz), mat="Mat_Hub20_BrushedStainless"))
    lv2.append(make_box_u("IvBag", (0.085, 0.19, 0.038), (ivx + 0.11, 1.74, ivz), mat="Mat_TritiumSight", bevel=0.01))
    hood_x, hood_y, hood_z = cx, 2.74, cz
    lv2.append(make_box_u("MedHood", (0.46, 0.075, 1.42), (hood_x, hood_y, hood_z), mat="Mat_Hub20_MedEnamelWhite", bevel=0.012))
    lv2.append(make_box_u("MedHoodTube", (0.30, 0.025, 1.30), (hood_x, hood_y - 0.045, hood_z), mat="Mat_BunkerLampEmissive"))
    for sz in (-0.54, 0.54):
        lv2.append(make_cyl_between_u(f"MedHoodRod_{sz}", (hood_x, hood_y + 0.035, hood_z + sz), (hood_x, HALL_H, hood_z + sz), 0.012, mat="Mat_Hub20_BrushedStainless"))
    join_group(lv2, "Mod_Medbay_Lv2", (mx, 0.0, mz), parent=root_empty)

    lv3 = []
    lv3.append(make_cyl_u("LabCentrifuge", 0.17, 0.21, (mx + 0.04, 1.03, mz + 0.54), axis='Y', mat="Mat_Hub20_MedEnamelWhite"))
    lv3.append(make_cyl_u("LabCentrifugeLid", 0.155, 0.035, (mx + 0.04, 1.15, mz + 0.54), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    lv3.append(make_box_u("LabCentrifugePanel", (0.04, 0.08, 0.14), (mx + 0.20, 1.01, mz + 0.54), mat="Mat_Hub20_DeviceAnthracite", bevel=0.005))
    lv3.append(make_box_u("LabCentrifugeLatch", (0.02, 0.025, 0.04), (mx + 0.20, 1.13, mz + 0.54), mat="Mat_Hub20_BrassAccent"))
    lv3.append(make_box_u("VialRack", (0.16, 0.045, 0.30), (mx + 0.18, 0.948, mz - 0.06), mat="Mat_Hub20_BrushedStainless"))
    for v in range(5):
        lv3.append(make_cyl_u(f"AntidoteVial_{v}", 0.018, 0.12, (mx + 0.18, 1.03, mz - 0.17 + v * 0.055), axis='Y', mat=("Mat_TritiumSight" if v % 2 == 0 else "Mat_AmberEmissive")))
    lv3.append(make_box_u("MedMon_Case", (0.10, 0.44, 0.48), (west_wall_x + 0.06, 1.86, 1.78), mat="Mat_Hub20_DeviceAnthracite", bevel=0.012))
    mon = make_box_u("MedMon_Screen", (0.018, 0.37, 0.40), (west_wall_x + 0.115, 1.86, 1.78), mat="Mat_Hub_MedMonitor")
    apply_planar_uv_face_fit(mon)
    lv3.append(mon)
    join_group(lv3, "Mod_Medbay_Lv3", (mx, 0.0, mz), parent=root_empty)

    beacon = [
        make_box_u("MedBeacon_Base", (0.14, 0.18, 0.30), (west_wall_x + 0.08, 2.54, cab_z), mat="Mat_Hub20_DeviceAnthracite", bevel=0.02),
        make_box_u("MedBeacon_Lens", (0.16, 0.11, 0.22), (west_wall_x + 0.11, 2.54, cab_z), mat="Mat_EmissiveRedCross", bevel=0.02),
    ]
    join_group(beacon, "Mod_Medbay_AlarmBeacon", (west_wall_x + 0.10, 2.54, cab_z), parent=root_empty)


# ---------------------------------------------------------------------------
# 5. GARAGE BAY MODULES (Corrugated Shutter w/ Hazard Bar + St. 1–3 + SUV Kit)
# ---------------------------------------------------------------------------

def build_garage_modules(root_empty):
    gar_cx = (GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5
    shutter_w = GAR_OPEN_X_MAX - GAR_OPEN_X_MIN - 0.10
    shutter = []
    slats = 16
    slat_h = GAR_OPEN_H / slats
    for i in range(slats):
        sy = (i + 0.5) * slat_h
        s = make_box_u(f"ShutterSlat_{i}", (shutter_w, slat_h - 0.008, 0.068), (gar_cx, sy, HALL_Z_MAX + 0.18), mat="Mat_Hub20_CorrugatedShutter", bevel=0.007, uv_scale=0.65)
        shutter.append(s)
    bot_bar = make_box_u("ShutterBottomBar", (shutter_w, 0.12, 0.092), (gar_cx, 0.06, HALL_Z_MAX + 0.18), mat="Mat_Hub20_HazardChevron")
    apply_box_uv(bot_bar, 1.0)
    shutter.append(bot_bar)
    shutter.append(make_box_u("ShutterHandle", (0.38, 0.04, 0.06), (gar_cx, 0.34, HALL_Z_MAX + 0.11), mat="Mat_Hub20_BrushedStainless"))
    join_group(shutter, "Mod_Garage_Shutter", (gar_cx, GAR_OPEN_H, HALL_Z_MAX + 0.18), parent=root_empty)

    gbeacon = [
        make_box_u("GarBeaconBase", (0.32, 0.16, 0.14), (gar_cx, GAR_OPEN_H + 0.46, HALL_Z_MAX - 0.06), mat="Mat_Hub20_DeviceAnthracite", bevel=0.02),
        make_box_u("GarBeaconLens", (0.24, 0.10, 0.16), (gar_cx, GAR_OPEN_H + 0.46, HALL_Z_MAX - 0.09), mat="Mat_Hub_StatusLampIdle", bevel=0.015),
    ]
    join_group(gbeacon, "Mod_Garage_StatusBeacon", (gar_cx, GAR_OPEN_H + 0.46, HALL_Z_MAX - 0.08), parent=root_empty)

    lv1 = [
        make_box_u("GarTrolley_Body", (0.82, 0.86, 0.48), (1.12, 0.43, 6.25), rot_deg_u=(0, 12, 0), mat="Mat_WeaponAccentRed", bevel=0.015),
        make_box_u("GarTrolley_Top", (0.86, 0.04, 0.52), (1.12, 0.88, 6.25), rot_deg_u=(0, 12, 0), mat="Mat_Hub20_GunsmithMat"),
        make_box_u("GarFuelCan1", (0.20, 0.48, 0.36), (4.82, 0.24, 5.25), rot_deg_u=(0, -18, 0), mat="Mat_WeaponAccentRed", bevel=0.02),
        make_box_u("GarFuelCan2", (0.20, 0.48, 0.36), (4.96, 0.24, 5.60), rot_deg_u=(0, 8, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.02),
    ]
    for i in range(2):
        lv1.append(make_cyl_u(f"GarSpareTire_{i}", 0.36, 0.24, (4.88, 0.12 + i * 0.25, 6.05), axis='Y', mat="Mat_Hub20_CastIron"))
        lv1.append(make_cyl_u(f"GarSpareRim_{i}", 0.20, 0.26, (4.88, 0.12 + i * 0.25, 6.05), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    join_group(lv1, "Mod_Garage_Lv1", (gar_cx, 0.0, 7.35), parent=root_empty)

    lv2 = []
    for sx in (1.35, 4.55):
        lv2.append(make_box_u(f"LiftPost_{sx}", (0.24, 3.15, 0.28), (sx, 1.575, 7.35), mat="Mat_QuarantineYellow", bevel=0.015))
        lv2.append(make_box_u(f"LiftBase_{sx}", (0.48, 0.06, 0.52), (sx, 0.03, 7.35), mat="Mat_Hub20_BlastArmorSteel"))
        lv2.append(make_box_u(f"LiftCarriage_{sx}", (0.30, 0.52, 0.34), (sx, 0.64, 7.35), mat="Mat_Hub20_DeviceAnthracite", bevel=0.01))
        arm_dir = 1.0 if sx < 3.0 else -1.0
        lv2.append(make_box_u(f"LiftArmF_{sx}", (0.78, 0.08, 0.10), (sx + arm_dir * 0.42, 0.18, 6.95), rot_deg_u=(0, arm_dir * -24, 0), mat="Mat_Hub20_WorkshopSteel"))
        lv2.append(make_box_u(f"LiftArmR_{sx}", (0.78, 0.08, 0.10), (sx + arm_dir * 0.42, 0.18, 7.75), rot_deg_u=(0, arm_dir * 24, 0), mat="Mat_Hub20_WorkshopSteel"))
    lv2.append(make_box_u("WeldCart", (0.58, 0.62, 0.44), (1.15, 0.31, 8.85), rot_deg_u=(0, 22, 0), mat="Mat_Hub20_LockerBlue", bevel=0.015))
    lv2.append(make_cyl_u("WeldTank", 0.12, 1.32, (0.98, 0.66, 9.15), axis='Y', mat="Mat_Hub20_RadioHammertone"))
    join_group(lv2, "Mod_Garage_Lv2", (gar_cx, 0.0, 7.35), parent=root_empty)

    lv3 = [
        make_box_u("GantryBeam", (3.65, 0.22, 0.24), (gar_cx, 3.18, 7.35), mat="Mat_QuarantineYellow", bevel=0.015),
        make_box_u("GantryTrolley", (0.42, 0.28, 0.32), (gar_cx, 2.94, 7.35), mat="Mat_Hub20_DeviceAnthracite", bevel=0.015),
        make_cyl_u("GantryChain", 0.018, 0.56, (gar_cx, 2.54, 7.35), axis='Y', mat="Mat_Hub20_BrushedStainless"),
        make_box_u("GarFloodBar", (2.60, 0.10, 0.14), (gar_cx, 2.86, 5.20), mat="Mat_Hub20_DeviceAnthracite"),
        make_box_u("GarFloodGlow", (2.44, 0.04, 0.08), (gar_cx, 2.80, 5.20), mat="Mat_BunkerLampEmissive"),
    ]
    for idx, dx in enumerate((1.75, 2.38)):
        lv3.append(make_cyl_u(f"FuelDrum_{idx}", 0.29, 0.90, (dx, 0.45, 9.55), axis='Y', mat=("Mat_Hub20_RadioHammertone" if idx == 0 else "Mat_WeaponAccentRed")))
        lv3.append(make_torus_u(f"DrumRib_{idx}", 0.30, 0.018, (dx, 0.62, 9.55), mat="Mat_Hub20_WorkshopSteel"))
    join_group(lv3, "Mod_Garage_Lv3", (gar_cx, 0.0, 7.35), parent=root_empty)

    veh_pos, veh_yaw = (2.95, 0.0, 7.28), 192.0
    make_empty_u("Anchor_Garage_Vehicle", veh_pos, (0.0, veh_yaw, 0.0), parent=root_empty)
    kit = [
        make_box_u("Veh_WinchPlate", (1.46, 0.18, 0.22), local_to_world_u(veh_pos, veh_yaw, 0.0, 0.56, 2.30), rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015),
        make_cyl_u("Veh_BullTopBar", 0.032, 1.38, local_to_world_u(veh_pos, veh_yaw, 0.0, 0.96, 2.36), axis='X', rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_BlastArmorSteel"),
        make_cyl_u("Veh_BullMidBar", 0.026, 1.24, local_to_world_u(veh_pos, veh_yaw, 0.0, 0.78, 2.38), axis='X', rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_BlastArmorSteel"),
    ]
    for sx in (-0.42, 0.42):
        kit.append(make_box_u(f"Veh_BullUpright_{sx}", (0.055, 0.44, 0.08), local_to_world_u(veh_pos, veh_yaw, sx, 0.76, 2.34), rot_deg_u=(-8, veh_yaw, 0), mat="Mat_Hub20_BlastArmorSteel", bevel=0.01))
    for sx in (-0.28, 0.28):
        kit.append(make_cyl_u(f"Veh_FogHouse_{sx}", 0.085, 0.09, local_to_world_u(veh_pos, veh_yaw, sx, 0.85, 2.40), axis='Z', rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_DeviceAnthracite"))
        kit.append(make_cyl_u(f"Veh_FogLens_{sx}", 0.072, 0.02, local_to_world_u(veh_pos, veh_yaw, sx, 0.85, 2.45), axis='Z', rot_deg_u=(0, veh_yaw, 0), mat="Mat_AmberEmissive"))
    for sx in (-0.68, 0.68):
        kit.append(make_box_u(f"Veh_HeadlightGlow_{sx}", (0.28, 0.11, 0.04), local_to_world_u(veh_pos, veh_yaw, sx, 0.88, 2.24), rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub_HeadlightWarm", bevel=0.01))
    for sx in (-0.54, 0.54):
        kit.append(make_torus_u(f"Veh_Shackle_{sx}", 0.045, 0.012, local_to_world_u(veh_pos, veh_yaw, sx, 0.50, 2.40), rot_deg_u=(0, veh_yaw, 90), mat="Mat_QuarantineYellow"))
    rack_y = 1.77
    for sx in (-0.64, 0.64):
        kit.append(make_box_u(f"Veh_RackRail_{sx}", (0.045, 0.045, 2.15), local_to_world_u(veh_pos, veh_yaw, sx, rack_y, -0.22), rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.008))
        kit.append(make_box_u(f"Veh_RackTop_{sx}", (0.038, 0.038, 2.08), local_to_world_u(veh_pos, veh_yaw, sx, rack_y + 0.11, -0.22), rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.006))
    for sz in (-1.24, -0.60, 0.04, 0.78):
        kit.append(make_box_u(f"Veh_RackCross_{sz}", (1.30, 0.036, 0.045), local_to_world_u(veh_pos, veh_yaw, 0.0, rack_y, sz), rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    kit.append(make_box_u("Veh_LightbarBase", (1.14, 0.06, 0.16), local_to_world_u(veh_pos, veh_yaw, 0.0, rack_y + 0.09, 0.80), rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_DeviceAnthracite", bevel=0.01))
    kit.append(make_box_u("Veh_LightbarAmberL", (0.42, 0.075, 0.14), local_to_world_u(veh_pos, veh_yaw, -0.32, rack_y + 0.12, 0.80), rot_deg_u=(0, veh_yaw, 0), mat="Mat_AmberEmissive", bevel=0.015))
    kit.append(make_box_u("Veh_LightbarAmberR", (0.42, 0.075, 0.14), local_to_world_u(veh_pos, veh_yaw, 0.32, rack_y + 0.12, 0.80), rot_deg_u=(0, veh_yaw, 0), mat="Mat_AmberEmissive", bevel=0.015))
    kit.append(make_box_u("Veh_LightbarCenter", (0.20, 0.075, 0.14), local_to_world_u(veh_pos, veh_yaw, 0.0, rack_y + 0.12, 0.80), rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_MedEnamelWhite", bevel=0.01))
    kit.append(make_box_u("Veh_RoofCase", (0.58, 0.24, 0.78), local_to_world_u(veh_pos, veh_yaw, -0.28, rack_y + 0.14, -0.05), rot_deg_u=(0, veh_yaw + 3, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.02))
    kit.append(make_box_u("Veh_RoofCaseStrap", (0.60, 0.25, 0.06), local_to_world_u(veh_pos, veh_yaw, -0.28, rack_y + 0.14, -0.05), rot_deg_u=(0, veh_yaw + 3, 0), mat="Mat_QuarantineYellow"))
    kit.append(make_box_u("Veh_RoofJerry", (0.36, 0.18, 0.48), local_to_world_u(veh_pos, veh_yaw, 0.32, rack_y + 0.11, 0.12), rot_deg_u=(0, veh_yaw - 4, 0), mat="Mat_WeaponAccentRed", bevel=0.02))
    kit.append(make_cyl_u("Veh_RoofSpare", 0.35, 0.22, local_to_world_u(veh_pos, veh_yaw, 0.12, rack_y + 0.12, -0.78), axis='Y', mat="Mat_Hub20_CastIron"))
    kit.append(make_cyl_u("Veh_RoofSpareRim", 0.19, 0.24, local_to_world_u(veh_pos, veh_yaw, 0.12, rack_y + 0.12, -0.78), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    kit.append(make_cyl_u("Veh_WhipAntenna", 0.008, 1.15, local_to_world_u(veh_pos, veh_yaw, 0.62, rack_y + 0.56, -1.16), axis='Y', rot_deg_u=(-8, veh_yaw, -6), mat="Mat_Hub20_WorkshopSteel"))
    join_group(kit, "Mod_Garage_VehicleKit", veh_pos, parent=root_empty)


# ---------------------------------------------------------------------------
# 6. SHORTWAVE RADIO & TRADER COMMS OFFICE (Expanded SE Wing!)
# ---------------------------------------------------------------------------

def build_radio_trader_station(root_empty):
    rx, rz, ryaw = 4.12, -3.96, -42.0
    desk_h = 0.84
    desk = []
    desk.append(make_box_u("RadioDesk_Top", (1.88, 0.055, 0.86), local_to_world_u((rx, 0, rz), ryaw, 0, desk_h, 0), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.010))
    desk.append(make_box_u("RadioDesk_Pad", (1.66, 0.008, 0.68), local_to_world_u((rx, 0, rz), ryaw, 0, desk_h + 0.030, 0.03), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_GunsmithMat", bevel=0.002))
    desk.append(make_box_u("RadioDesk_Apron", (1.74, 0.055, 0.72), local_to_world_u((rx, 0, rz), ryaw, 0, desk_h - 0.055, 0), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    for sx in (-0.86, 0.86):
        for sz in (-0.36, 0.36):
            desk.append(make_box_u(f"RadioLeg_{sx}_{sz}", (0.05, desk_h - 0.03, 0.05), local_to_world_u((rx, 0, rz), ryaw, sx, (desk_h - 0.03) * 0.5, sz), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    desk.append(make_box_u("RadioDesk_Pedestal", (0.50, 0.68, 0.72), local_to_world_u((rx, 0, rz), ryaw, -0.58, 0.42, -0.02), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_CabinetGrey", bevel=0.012))
    rad_cx = -0.10
    desk.append(make_box_u("Radio_Chassis", (0.76, 0.36, 0.42), local_to_world_u((rx, 0, rz), ryaw, rad_cx, desk_h + 0.215, -0.10), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.016))
    for fx in (-0.32, 0.32):
        for fz in (-0.15, 0.15):
            desk.append(make_cyl_u(f"Radio_Foot_{fx}_{fz}", 0.022, 0.018, local_to_world_u((rx, 0, rz), ryaw, rad_cx + fx, desk_h + 0.038, -0.10 + fz), axis='Y', mat="Mat_Hub20_CastIron"))
    for side in (-1.0, 1.0):
        desk.append(make_box_u(f"Radio_Handle_{side}", (0.016, 0.22, 0.045), local_to_world_u((rx, 0, rz), ryaw, rad_cx + side * 0.365, desk_h + 0.22, 0.125), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_DeviceAnthracite", bevel=0.004))
    desk.append(make_box_u("Radio_TopAmp", (0.64, 0.15, 0.34), local_to_world_u((rx, 0, rz), ryaw, rad_cx, desk_h + 0.47, -0.14), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_DeviceAnthracite", bevel=0.012))
    for ly_vent in (0.44, 0.47, 0.50):
        desk.append(make_box_u(f"Radio_VentSlot_{ly_vent}", (0.18, 0.010, 0.014), local_to_world_u((rx, 0, rz), ryaw, rad_cx - 0.18, desk_h + ly_vent, 0.032), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    desk.append(make_box_u("Radio_LedBezel", (0.148, 0.040, 0.018), local_to_world_u((rx, 0, rz), ryaw, rad_cx + 0.14, desk_h + 0.47, 0.031), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.004))
    dial = make_box_u("Radio_DialFace", (0.68, 0.24, 0.022), local_to_world_u((rx, 0, rz), ryaw, rad_cx, desk_h + 0.24, 0.114), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub_RadioDial")
    apply_planar_uv_face_fit(dial)
    desk.append(dial)
    for d_off in (-0.26, -0.13, 0.13, 0.26):
        kx = rad_cx + d_off
        desk.append(make_cyl_u(f"Radio_KnobBase_{d_off}", 0.026, 0.030, local_to_world_u((rx, 0, rz), ryaw, kx, desk_h + 0.082, 0.126), axis='Z', segments=16, rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_DeviceAnthracite"))
        desk.append(make_cyl_u(f"Radio_KnobCap_{d_off}", 0.019, 0.010, local_to_world_u((rx, 0, rz), ryaw, kx, desk_h + 0.082, 0.143), axis='Z', segments=16, rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_BrassAccent"))
    desk.append(make_cyl_u("Radio_AntBase", 0.022, 0.06, local_to_world_u((rx, 0, rz), ryaw, -0.22, desk_h + 0.565, -0.15), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    desk.append(make_cyl_u("Radio_AntWhip", 0.006, 0.82, local_to_world_u((rx, 0, rz), ryaw, -0.22, desk_h + 0.99, -0.12), axis='Y', rot_deg_u=(4, ryaw, 0), mat="Mat_Hub20_BrushedStainless"))
    m_base = local_to_world_u((rx, 0, rz), ryaw, 0.46, desk_h + 0.045, 0.16)
    m_mid = local_to_world_u((rx, 0, rz), ryaw, 0.44, desk_h + 0.20, 0.19)
    m_top = local_to_world_u((rx, 0, rz), ryaw, 0.40, desk_h + 0.31, 0.24)
    desk.append(make_cyl_u("MicBase", 0.062, 0.026, m_base, axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    desk.append(make_cyl_between_u("MicStem1", m_base, m_mid, 0.009, mat="Mat_Hub20_WorkshopSteel"))
    desk.append(make_cyl_between_u("MicStem2", m_mid, m_top, 0.009, mat="Mat_Hub20_WorkshopSteel"))
    desk.append(make_uv_sphere_u("MicHead", 0.026, m_top, mat="Mat_Hub20_CastIron", scale_u=(1.0, 1.0, 1.45)))
    desk.append(make_torus_u("HeadphoneBand", 0.095, 0.011, local_to_world_u((rx, 0, rz), ryaw, 0.66, desk_h + 0.062, 0.06), rot_deg_u=(14, ryaw + 18, 0), mat="Mat_Hub20_WorkshopSteel"))
    desk.append(make_cyl_u("HeadphoneCupL", 0.044, 0.042, local_to_world_u((rx, 0, rz), ryaw, 0.58, desk_h + 0.068, 0.09), axis='Y', rot_deg_u=(14, ryaw + 18, 0), mat="Mat_Hub20_CastIron"))
    desk.append(make_cyl_u("HeadphoneCupR", 0.044, 0.042, local_to_world_u((rx, 0, rz), ryaw, 0.74, desk_h + 0.068, 0.04), axis='Y', rot_deg_u=(14, ryaw + 18, 0), mat="Mat_Hub20_CastIron"))
    desk.append(make_box_u("TraderBoard_Back", (1.68, 0.84, 0.06), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 0.88, -0.38), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.014))
    desk.append(make_box_u("TraderBoard_Inner", (1.58, 0.74, 0.03), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 0.88, -0.345), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_GunsmithMat"))
    for sx in (-0.78, 0.78):
        desk.append(make_box_u(f"TraderBoard_Post_{sx}", (0.048, 1.32, 0.048), local_to_world_u((rx, 0, rz), ryaw, 0.04 + sx, desk_h + 0.66, -0.40), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    desk.append(make_box_u("RadioBoardLamp", (0.48, 0.05, 0.14), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 1.34, -0.26), rot_deg_u=(20, ryaw, 0), mat="Mat_Hub20_LampEnamel", bevel=0.008))
    desk.append(make_box_u("RadioBoardGlow", (0.42, 0.02, 0.08), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 1.31, -0.27), rot_deg_u=(20, ryaw, 0), mat="Mat_BunkerLampEmissive"))
    desk_obj = join_group(desk, "Mod_Radio_Desk", (rx, 0.0, rz), parent=root_empty)
    if desk_obj is not None:
        bpy.ops.object.select_all(action='DESELECT')
        desk_obj.select_set(True)
        bpy.context.view_layer.objects.active = desk_obj
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

    # Comms Equipment Rack in SE Office Corner — kept as standalone module so Mod_Radio_Desk's AABB
    # does not swallow Shell_Pilaster_0_E or the south pallet/box props (HubBunkerRealismAuditTests Check 1).
    rc_x, rc_z = 4.92, -7.25
    comms_rack = [make_box_u("CommsRackBody", (0.72, 2.08, 0.92), (rc_x, 1.04, rc_z), mat="Mat_Hub20_DeviceAnthracite", bevel=0.016)]
    for ri in range(5):
        ry = 0.42 + ri * 0.34
        comms_rack.append(make_box_u(f"CommsRackPanel_{ri}", (0.04, 0.24, 0.78), (rc_x - 0.365, ry, rc_z), mat="Mat_Hub20_BlastArmorSteel", bevel=0.005))
        comms_rack.append(make_box_u(f"CommsRackLed_{ri}", (0.02, 0.025, 0.04), (rc_x - 0.39, ry + 0.06, rc_z + 0.28), mat=("Mat_TritiumSight" if ri % 2 == 0 else "Mat_AmberEmissive")))
    join_group(comms_rack, "Mod_Radio_CommsRack", (rc_x, 0.0, rc_z), parent=root_empty)

    needle_pos = local_to_world_u((rx, 0, rz), ryaw, rad_cx - 0.075, desk_h + 0.24, 0.128)
    join_group([make_box_u("RadioNeedleBar", (0.0045, 0.044, 0.006), needle_pos, rot_deg_u=(0, ryaw, 0), mat="Mat_EmissiveRedCross")], "Mod_Radio_Needle", needle_pos, parent=root_empty)
    led_pos = local_to_world_u((rx, 0, rz), ryaw, rad_cx + 0.14, desk_h + 0.47, 0.041)
    join_group([make_box_u("RadioStatusLedMesh", (0.12, 0.022, 0.012), led_pos, rot_deg_u=(0, ryaw, 0), mat="Mat_TritiumSight")], "Mod_Radio_StatusLed", led_pos, parent=root_empty)

    portrait_specs = [
        ("Mod_Radio_Portrait_Medic",         -0.48, "Mat_Hub_TraderMedic",         "Mat_TritiumSight",      3.0),
        ("Mod_Radio_Portrait_Tech",           0.04, "Mat_Hub_TraderTech",          "Mat_AmberEmissive",    -2.0),
        ("Mod_Radio_Portrait_Quartermaster",  0.56, "Mat_Hub_TraderQuartermaster", "Mat_EmissiveRedCross",  2.5),
    ]
    for pname, px_off, pmat, pin_mat, tilt_z in portrait_specs:
        ppos = local_to_world_u((rx, 0, rz), ryaw, px_off, desk_h + 0.89, -0.322)
        p_objs = [
            make_box_u(f"{pname}_Backing", (0.42, 0.50, 0.014), ppos, rot_deg_u=(0, ryaw, tilt_z), mat="Mat_Hub20_MedEnamelWhite"),
        ]
        photo = make_box_u(f"{pname}_Photo", (0.37, 0.42, 0.016), local_to_world_u((rx, 0, rz), ryaw, px_off, desk_h + 0.90, -0.313), rot_deg_u=(0, ryaw, tilt_z), mat=pmat)
        apply_planar_uv_face_fit(photo)
        p_objs.append(photo)
        p_objs.append(make_cyl_u(f"{pname}_Pin", 0.016, 0.028, local_to_world_u((rx, 0, rz), ryaw, px_off, desk_h + 1.12, -0.305), axis='Z', rot_deg_u=(0, ryaw, 0), mat=pin_mat))
        join_group(p_objs, pname, ppos, parent=root_empty)


# ---------------------------------------------------------------------------
# 7. EXPANDED CREW QUARTERS, FULL KITCHENETTE & 5-SEAT MESS TABLE (#176 & #181!)
# ---------------------------------------------------------------------------

def _build_bunker_chair(objs, cname, cpos, cyaw):
    """Comfortable sturdy European industrial bunker dining chair (seat top Y=0.45m)."""
    objs.append(make_box_u(f"{cname}_SeatFrame", (0.42, 0.032, 0.40), (cpos[0], 0.425, cpos[2]), rot_deg_u=(0, cyaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.008))
    objs.append(make_box_u(f"{cname}_Pad", (0.38, 0.028, 0.36), (cpos[0], 0.452, cpos[2]), rot_deg_u=(0, cyaw, 0), mat="Mat_Hub20_MedLeather", bevel=0.010))
    for lx in (-0.18, 0.18):
        for lz in (-0.17, 0.17):
            leg_h = 0.88 if lz < 0 else 0.42
            objs.append(make_box_u(f"{cname}_Leg_{lx}_{lz}", (0.028, leg_h, 0.028), local_to_world_u((cpos[0], 0.0, cpos[2]), cyaw, lx, leg_h * 0.5, lz), rot_deg_u=(0, cyaw, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.003))
    # Lower steel H-stretcher bracing
    objs.append(make_box_u(f"{cname}_StretchL", (0.02, 0.02, 0.34), local_to_world_u((cpos[0], 0.14, cpos[2]), cyaw, -0.18, 0, 0), rot_deg_u=(0, cyaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    objs.append(make_box_u(f"{cname}_StretchR", (0.02, 0.02, 0.34), local_to_world_u((cpos[0], 0.14, cpos[2]), cyaw, 0.18, 0, 0), rot_deg_u=(0, cyaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    objs.append(make_box_u(f"{cname}_StretchC", (0.36, 0.02, 0.02), local_to_world_u((cpos[0], 0.14, cpos[2]), cyaw, 0, 0, 0), rot_deg_u=(0, cyaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    # Slightly angled backrest slats (comfortable wooden back support!)
    objs.append(make_box_u(f"{cname}_BackTop", (0.40, 0.17, 0.030), local_to_world_u((cpos[0], 0.0, cpos[2]), cyaw, 0.0, 0.78, -0.175), rot_deg_u=(-6, cyaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.008))
    objs.append(make_box_u(f"{cname}_BackMid", (0.38, 0.075, 0.024), local_to_world_u((cpos[0], 0.0, cpos[2]), cyaw, 0.0, 0.61, -0.170), rot_deg_u=(-4, cyaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.006))


def build_crew_quarters_modules(root_empty):
    # -------------------------------------------------------------------------
    # A. Heavy 4-Tier Supply Pantry Rack along Expanded South-West Wall (-6.10, -8.08)
    # -------------------------------------------------------------------------
    sx_r, sz_r = -6.10, HALL_Z_MIN + 0.52  # -8.08
    rack = []
    rw, rd, rh = 2.04, 0.56, 2.12
    for px in (-rw * 0.5 + 0.04, rw * 0.5 - 0.04):
        for pz in (-rd * 0.5 + 0.04, rd * 0.5 - 0.04):
            rack.append(make_box_u(f"CrewRackPost_{px}_{pz}", (0.048, rh, 0.048), (sx_r + px, rh * 0.5, sz_r + pz), mat="Mat_Hub20_WorkshopSteel", bevel=0.004))
    for sy in (0.18, 0.74, 1.28, 1.82):
        rack.append(make_box_u(f"CrewRackShelf_{sy}", (rw - 0.04, 0.04, rd - 0.04), (sx_r, sy, sz_r), mat="Mat_Hub20_CrewWood", bevel=0.006))
    for ci, (cx_off, cw, ch, cmat) in enumerate([
        (-0.62, 0.56, 0.36, "Mat_Hub20_CrewWood"),
        (0.02,  0.52, 0.32, "Mat_Hub20_RadioHammertone"),
        (0.64,  0.50, 0.34, "Mat_Hub20_CrewWood"),
    ]):
        rack.append(make_box_u(f"CrewBottomCrate_{ci}", (cw, ch, 0.42), (sx_r + cx_off, 0.20 + ch * 0.5, sz_r), mat=cmat, bevel=0.010))
        rack.append(make_box_u(f"CrewBottomCrateTrim_{ci}", (cw + 0.012, 0.035, 0.432), (sx_r + cx_off, 0.20 + ch - 0.04, sz_r), mat="Mat_Hub20_WorkshopSteel"))
    for bi, (bx_off, bmat) in enumerate([(-0.62, "Mat_Hub20_MedLeather"), (-0.22, "Mat_Hub20_RadioHammertone"), (0.28, "Mat_Hub20_LockerBlue")]):
        rack.append(make_cyl_u(f"CrewBlanketRoll_{bi}", 0.095, 0.40, (sx_r + bx_off, 1.935, sz_r), axis='Z', mat=bmat))
        rack.append(make_box_u(f"CrewBlanketStrap_{bi}", (0.20, 0.02, 0.04), (sx_r + bx_off, 1.935, sz_r), mat="Mat_Hub20_BrassAccent"))
    rack.append(make_box_u("CrewTopTinBox", (0.36, 0.19, 0.28), (sx_r + 0.72, 1.935, sz_r), mat="Mat_Hub20_CabinetGrey", bevel=0.012))
    join_group(rack, "Mod_Crew_SupplyRack", (sx_r, 0.0, sz_r), parent=root_empty)

    # 6 Dynamic Food Can Clusters (muted printed labels — zero neon!)
    for i in range(6):
        fx = sx_r - 0.75 + i * 0.30
        cans = []
        for ci, (cx, cz_o) in enumerate([(-0.054, -0.055), (0.054, -0.045), (0.0, 0.058), (0.0, -0.045)]):
            cy = 1.485 if (cx == 0.0 and cz_o == -0.045) else 1.356
            cans.append(make_cyl_u(f"FoodCanBody_{i}_{ci}", 0.041, 0.112, (fx + cx, cy, sz_r + cz_o), axis='Y', mat="Mat_Hub20_BrushedStainless"))
            lbl = make_cyl_u(f"FoodCanLabel_{i}_{ci}", 0.0428, 0.084, (fx + cx, cy, sz_r + cz_o), axis='Y', mat="Mat_Hub20_RationLabel", uv_scale=1.8)
            cans.append(lbl)
        join_group(cans, f"Mod_Crew_Food_{i}", (fx, 1.32, sz_r), parent=root_empty)

    # 6 Dynamic Water Jug Clusters (matte slate-blue HDPE plastic — ZERO neon green glare!)
    for i in range(6):
        wx_w = sx_r - 0.75 + i * 0.30
        jugs = [
            make_box_u(f"WaterJug_{i}", (0.155, 0.27, 0.175), (wx_w, 0.90, sz_r), mat="Mat_Hub20_WaterPlastic", bevel=0.026),
            make_box_u(f"WaterHandle_{i}", (0.09, 0.025, 0.032), (wx_w - 0.015, 1.055, sz_r), mat="Mat_Hub20_WaterPlastic", bevel=0.008),
            make_cyl_u(f"WaterCap_{i}", 0.028, 0.048, (wx_w + 0.035, 1.06, sz_r), axis='Y', mat="Mat_Hub20_CeramicCream"),
            make_cyl_u(f"WaterBot_{i}", 0.034, 0.21, (wx_w + 0.108, 0.865, sz_r + 0.085), axis='Y', mat="Mat_Hub20_WaterPlastic"),
            make_cyl_u(f"WaterBotCap_{i}", 0.024, 0.028, (wx_w + 0.108, 0.98, sz_r + 0.085), axis='Y', mat="Mat_Hub20_CeramicCream"),
        ]
        join_group(jugs, f"Mod_Crew_Water_{i}", (wx_w, 0.76, sz_r), parent=root_empty)

    cwarn = [
        make_box_u("CrewWarnBase", (0.28, 0.16, 0.12), (sx_r, 2.40, HALL_Z_MIN + 0.08), mat="Mat_Hub20_DeviceAnthracite", bevel=0.02),
        make_box_u("CrewWarnLens", (0.20, 0.10, 0.14), (sx_r, 2.40, HALL_Z_MIN + 0.11), mat="Mat_Hub_StatusLampIdle", bevel=0.015),
    ]
    join_group(cwarn, "Mod_Crew_WarnBeacon", (sx_r, 2.40, HALL_Z_MIN + 0.10), parent=root_empty)

    # -------------------------------------------------------------------------
    # B. Grand Solid-Oak 5-Seat Crew Mess Table + Woven Wool Rug + 5 Seat Anchors!
    #    Centered at (-3.15, 0, -5.55), yaw = +14° (zero overlaps w/ any prop or hardcoded audit pilaster!).
    # -------------------------------------------------------------------------
    mt_x, mt_z, mt_yaw = -3.15, -5.55, 14.0
    table_l, table_d, table_top_y = 3.44, 0.96, 0.76
    # Woven wool rug kept as separate non-furniture object so it never inflates Mod_Crew_MessTable's AABB!
    rug_obj = make_box_u("Mod_Crew_WovenRug", (4.55, 0.010, 2.85), local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, 0.0, 0.005, -0.22), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_WovenRug", bevel=0.003)
    apply_planar_uv_face_fit(rug_obj)
    rug_obj.parent = root_empty

    mt = []
    # Solid oak butcher-block tabletop + welded dark steel frame
    mt.append(make_box_u("CrewMessTop", (table_l, 0.056, table_d), local_to_world_u((mt_x, 0, mt_z), mt_yaw, 0, table_top_y - 0.028, 0), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_WorkbenchBeech", bevel=0.012, uv_scale=0.55))
    mt.append(make_box_u("CrewMessEdgeTrim", (table_l + 0.02, 0.058, table_d + 0.02), local_to_world_u((mt_x, 0, mt_z), mt_yaw, 0, table_top_y - 0.028, 0), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.010))
    mt.append(make_box_u("CrewMessApron", (table_l - 0.24, 0.052, table_d - 0.22), local_to_world_u((mt_x, 0, mt_z), mt_yaw, 0, table_top_y - 0.080, 0), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    for sx in (-1.54, 1.54):
        for sz in (-0.38, 0.38):
            mt.append(make_box_u(f"CrewMessLeg_{sx}_{sz}", (0.06, table_top_y - 0.056, 0.06), local_to_world_u((mt_x, 0, mt_z), mt_yaw, sx, (table_top_y - 0.056) * 0.5, sz), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_BlastArmorSteel", bevel=0.005))
        mt.append(make_box_u(f"CrewMessLegFoot_{sx}", (0.10, 0.03, 0.86), local_to_world_u((mt_x, 0, mt_z), mt_yaw, sx, 0.015, 0.0), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_BlastArmorSteel"))
    mt.append(make_box_u("CrewMessStretcher", (3.08, 0.045, 0.055), local_to_world_u((mt_x, 0, mt_z), mt_yaw, 0.0, 0.20, 0.0), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_WorkshopSteel"))

    # 5 Ergonomic Bunker Dining Chairs arranged along the FAR side (local Z=-0.62) facing camera (+Z)!
    # Screen order from Crew Camera (left->right): Cook (+1.32), Armor (+0.66), Weapons (0.00), Medic (-0.66), Mechanic (-1.32)
    seat_defs = [
        ("Cook",     "Anchor_CrewSeat_Cook",      1.32, -0.62, -14.0),
        ("Armor",    "Anchor_CrewSeat_Armor",     0.66, -0.64,  -6.0),
        ("Weapons",  "Anchor_CrewSeat_Weapons",   0.00, -0.65,   0.0),
        ("Medic",    "Anchor_CrewSeat_Medic",    -0.66, -0.64,   6.0),
        ("Mechanic", "Anchor_CrewSeat_Mechanic", -1.32, -0.62,  14.0),
    ]
    for cname, anc_name, slx, slz, yaw_off in seat_defs:
        cpos = local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, slx, 0.0, slz)
        cyaw = mt_yaw + yaw_off
        _build_bunker_chair(mt, f"Chair_{cname}", cpos, cyaw)
        # Export calibrated Seat Anchor right at the exact top of the padded seat cushion (Y=0.466m)!
        anc_pos = local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, slx, 0.466, slz)
        make_empty_u(anc_name, anc_pos, (0.0, cyaw, 0.0), parent=root_empty)

    # Lived-in Tabletop Props (stoneware mugs, plates, coffee pot, storm lantern, ration map folder)
    mt.append(make_cyl_u("MessCoffeePotBody", 0.072, 0.19, local_to_world_u((mt_x, 0, mt_z), mt_yaw, 0.96, table_top_y + 0.095, 0.16), axis='Y', mat="Mat_Hub20_LockerBlue"))
    mt.append(make_cyl_u("MessCoffeePotLid", 0.058, 0.025, local_to_world_u((mt_x, 0, mt_z), mt_yaw, 0.96, table_top_y + 0.20, 0.16), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    for mi, (mlx, mlz, mmat) in enumerate([
        (1.18, -0.18, "Mat_Hub20_CeramicCream"),
        (0.46, -0.15, "Mat_Hub20_RedCrossEnamel"),
        (-0.22, 0.14, "Mat_Hub20_CeramicCream"),
        (-0.96, -0.16, "Mat_Hub20_LockerBlue"),
        (-1.26, 0.18, "Mat_Hub20_BrassAccent"),
    ]):
        mt.append(make_cyl_u(f"MessMug_{mi}", 0.038, 0.088, local_to_world_u((mt_x, 0, mt_z), mt_yaw, mlx, table_top_y + 0.044, mlz), axis='Y', mat=mmat))
    for pi, (plx, plz) in enumerate([(1.28, -0.02), (0.64, 0.04), (-0.64, 0.04)]):
        mt.append(make_cyl_u(f"MessPlate_{pi}", 0.105, 0.016, local_to_world_u((mt_x, 0, mt_z), mt_yaw, plx, table_top_y + 0.008, plz), axis='Y', mat="Mat_Hub20_CeramicCream"))
    # Warm brass storm lantern in center-front of table
    mt.append(make_cyl_u("MessLanternBase", 0.058, 0.055, local_to_world_u((mt_x, 0, mt_z), mt_yaw, 0.14, table_top_y + 0.027, 0.18), axis='Y', mat="Mat_Hub20_BrassAccent"))
    mt.append(make_cyl_u("MessLanternGlass", 0.044, 0.115, local_to_world_u((mt_x, 0, mt_z), mt_yaw, 0.14, table_top_y + 0.11, 0.18), axis='Y', mat="Mat_AmberEmissive"))
    mt.append(make_cyl_u("MessLanternCap", 0.064, 0.026, local_to_world_u((mt_x, 0, mt_z), mt_yaw, 0.14, table_top_y + 0.18, 0.18), axis='Y', mat="Mat_Hub20_WorkshopSteel"))
    mt.append(make_box_u("MessLogbook", (0.24, 0.018, 0.18), local_to_world_u((mt_x, 0, mt_z), mt_yaw, -0.34, table_top_y + 0.009, -0.08), rot_deg_u=(0, mt_yaw + 12, 0), mat="Mat_Hub20_CrewWood", bevel=0.003))
    join_group(mt, "Mod_Crew_MessTable", (mt_x, 0.0, mt_z), parent=root_empty)

    # -------------------------------------------------------------------------
    # C. Full Realistic Bunker Kitchenette + Subway Tile Backsplash + Stove/Hood
    #    + Vintage Fridge + Upper Cabinets + Crew Duty Corkboard (Mod_Crew_WallDecor!)
    # -------------------------------------------------------------------------
    wall_decor = []
    kx_base = -2.35
    kz_south = HALL_Z_MIN + 0.02  # -8.58 (exact South wall face)

    # Subway Ceramic Tile Backsplash along South Kitchenette (X=-3.98..-1.22, Y=0.88..1.90)
    bsplash = make_box_u("KitchenBacksplash", (2.76, 1.04, 0.035), (-2.60, 1.40, kz_south + 0.02), mat="Mat_Hub20_KitchenTile", uv_scale=1.15)
    wall_decor.append(bsplash)
    wall_decor.append(make_box_u("KitchenBacksplashTrim", (2.78, 0.03, 0.045), (-2.60, 1.93, kz_south + 0.025), mat="Mat_Hub20_BrushedStainless"))

    # Bunker Stove / Range right beside Prop_KitchenCounter_V3 (at X=-3.55 -> clean 6cm gap!)
    st_x, st_z = -3.55, kz_south + 0.44
    wall_decor.append(make_box_u("StoveBody", (0.76, 0.88, 0.68), (st_x, 0.44, st_z), mat="Mat_Hub20_MedEnamelWhite", bevel=0.014))
    wall_decor.append(make_box_u("StoveTop", (0.78, 0.04, 0.70), (st_x, 0.90, st_z), mat="Mat_Hub20_CastIron", bevel=0.008))
    wall_decor.append(make_box_u("StoveOvenDoor", (0.64, 0.52, 0.04), (st_x, 0.39, st_z + 0.35), mat="Mat_Hub20_DeviceAnthracite", bevel=0.008))
    wall_decor.append(make_box_u("StoveOvenGlass", (0.48, 0.30, 0.05), (st_x, 0.40, st_z + 0.355), mat="Mat_WindowDark", bevel=0.004))
    wall_decor.append(make_box_u("StoveOvenHandle", (0.52, 0.028, 0.045), (st_x, 0.61, st_z + 0.40), mat="Mat_Hub20_BrushedStainless", bevel=0.005))
    for bx_o, bz_o in ((-0.19, -0.15), (0.19, -0.15), (-0.19, 0.14), (0.19, 0.14)):
        wall_decor.append(make_cyl_u(f"StoveBurner_{bx_o}_{bz_o}", 0.105, 0.022, (st_x + bx_o, 0.93, st_z + bz_o), axis='Y', mat="Mat_Hub20_CastIron"))
    for ki in range(4):
        wall_decor.append(make_cyl_u(f"StoveKnob_{ki}", 0.022, 0.028, (st_x - 0.21 + ki * 0.14, 0.78, st_z + 0.36), axis='Z', mat="Mat_Hub20_CastIron"))
    # Brushed stainless range hood + exhaust chimney rising flush to ceiling 3.85m
    wall_decor.append(make_box_u("RangeHoodBody", (0.86, 0.18, 0.60), (st_x, 1.94, st_z + 0.02), mat="Mat_Hub20_BrushedStainless", bevel=0.014))
    wall_decor.append(make_box_u("RangeHoodGlow", (0.64, 0.02, 0.10), (st_x, 1.845, st_z + 0.04), mat="Mat_BunkerLampEmissive"))
    wall_decor.append(make_box_u("RangeHoodDuct", (0.30, 1.82, 0.28), (st_x, 2.94, kz_south + 0.20), mat="Mat_Hub20_BrushedStainless", bevel=0.01))

    # Vintage Olive-Enamel Bunker Fridge (at X=-0.82 -> clean 6cm gap from counter!)
    fr_x, fr_z = -0.82, kz_south + 0.44
    wall_decor.append(make_box_u("FridgeBody", (0.76, 1.78, 0.72), (fr_x, 0.89, fr_z), mat="Mat_Hub20_ApplianceOlive", bevel=0.028))
    wall_decor.append(make_box_u("FridgeSeam", (0.74, 0.018, 0.02), (fr_x, 1.24, fr_z + 0.362), mat="Mat_Hub20_CastIron"))
    wall_decor.append(make_box_u("FridgeHandleTop", (0.032, 0.28, 0.055), (fr_x - 0.28, 1.48, fr_z + 0.39), mat="Mat_Hub20_BrushedStainless", bevel=0.008))
    wall_decor.append(make_box_u("FridgeHandleBot", (0.032, 0.34, 0.055), (fr_x - 0.28, 0.94, fr_z + 0.39), mat="Mat_Hub20_BrushedStainless", bevel=0.008))

    # Upper Kitchen Wall Cabinets with Framed Doors, Brass Pulls & Warm Under-Cabinet LED Strip!
    uc_x, uc_z = -2.18, kz_south + 0.20
    wall_decor.append(make_box_u("UpperCabCarcass", (1.64, 0.66, 0.38), (uc_x, 2.16, uc_z), mat="Mat_Hub20_CrewWood", bevel=0.012))
    wall_decor.append(make_box_u("UpperCabGlow", (1.48, 0.02, 0.05), (uc_x, 1.825, uc_z + 0.04), mat="Mat_BunkerLampEmissive"))
    for di, dx_o in enumerate((-0.40, 0.40)):
        wall_decor.append(make_box_u(f"UpperCabDoor_{di}", (0.76, 0.60, 0.03), (uc_x + dx_o, 2.16, uc_z + 0.20), mat="Mat_Hub20_ApplianceOlive", bevel=0.008))
        h_x = uc_x + (dx_o + 0.30 if di == 0 else dx_o - 0.30)
        wall_decor.append(make_box_u(f"UpperCabPull_{di}", (0.02, 0.12, 0.032), (h_x, 2.02, uc_z + 0.23), mat="Mat_Hub20_BrassAccent", bevel=0.004))

    # Stainless utensil rail + cast-iron skillet + pot lid + ceramic mugs mounted cleanly on backsplash
    wall_decor.append(make_cyl_u("KitchenHookRail", 0.012, 1.24, (uc_x, 1.60, kz_south + 0.07), axis='X', mat="Mat_Hub20_BrushedStainless"))
    wall_decor.append(make_cyl_u("KitchenHangPan", 0.115, 0.026, (uc_x - 0.34, 1.42, kz_south + 0.08), axis='Z', mat="Mat_Hub20_CastIron"))
    wall_decor.append(make_box_u("KitchenHangPanHandle", (0.026, 0.16, 0.018), (uc_x - 0.34, 1.54, kz_south + 0.08), mat="Mat_Hub20_CrewWood"))
    wall_decor.append(make_cyl_u("KitchenHangPotLid", 0.095, 0.022, (uc_x, 1.45, kz_south + 0.08), axis='Z', mat="Mat_Hub20_BrushedStainless"))
    wall_decor.append(make_cyl_u("KitchenHangMug1", 0.036, 0.078, (uc_x + 0.30, 1.50, kz_south + 0.08), axis='Y', mat="Mat_Hub20_CeramicCream"))
    wall_decor.append(make_cyl_u("KitchenHangMug2", 0.036, 0.078, (uc_x + 0.44, 1.50, kz_south + 0.08), axis='Y', mat="Mat_Hub20_RedCrossEnamel"))

    # Countertop Drip Coffee Machine & Cutting Board on Stove/Counter Edge (visible detail!)
    cf_x, cf_z = -2.18, kz_south + 0.36
    wall_decor.append(make_box_u("CoffeeMakerBase", (0.24, 0.05, 0.22), (cf_x, 0.945, cf_z), mat="Mat_Hub20_DeviceAnthracite", bevel=0.008))
    wall_decor.append(make_box_u("CoffeeMakerBack", (0.24, 0.32, 0.10), (cf_x, 1.09, cf_z - 0.06), mat="Mat_Hub20_DeviceAnthracite", bevel=0.010))
    wall_decor.append(make_cyl_u("CoffeeCarafe", 0.068, 0.14, (cf_x, 1.04, cf_z + 0.04), axis='Y', mat="Mat_Hub20_BrushedStainless"))

    # Diegetic Crew Duty/Recipe Corkboard centered cleanly between Pantry Rack (-5.08) & Range Hood (-3.98)!
    cb_x, cb_z = -4.53, kz_south + 0.04
    wall_decor.append(make_box_u("CrewBoardFrame", (1.02, 0.56, 0.05), (cb_x, 1.84, cb_z), mat="Mat_Hub20_CrewWood", bevel=0.010))
    cboard = make_box_u("CrewBoardFace", (0.94, 0.48, 0.025), (cb_x, 1.84, cb_z + 0.025), mat="Mat_Hub20_CrewBoard")
    apply_planar_uv_face_fit(cboard)
    wall_decor.append(cboard)
    wall_decor.append(make_box_u("CrewBoardLamp", (0.36, 0.05, 0.11), (cb_x, 2.22, cb_z + 0.10), rot_deg_u=(20, 0, 0), mat="Mat_Hub20_LampEnamel", bevel=0.006))
    wall_decor.append(make_box_u("CrewBoardGlow", (0.30, 0.02, 0.06), (cb_x, 2.19, cb_z + 0.11), rot_deg_u=(20, 0, 0), mat="Mat_BunkerLampEmissive"))

    # Warm Bunker Wall Sconce & Coat-Hook Rack on expanded West Lounge Wall (-7.76)
    wx_l = LOUNGE_X_MIN + 0.04
    wall_decor.append(make_box_u("CrewWallSconceBack", (0.06, 0.18, 0.12), (wx_l + 0.03, 2.24, -4.65), mat="Mat_Hub20_WorkshopSteel", bevel=0.008))
    wall_decor.append(make_cyl_u("CrewWallSconceGlow", 0.055, 0.14, (wx_l + 0.12, 2.24, -4.65), axis='Y', mat="Mat_AmberEmissive"))
    wall_decor.append(make_cyl_u("CrewWallSconceHood", 0.095, 0.035, (wx_l + 0.12, 2.33, -4.65), axis='Y', mat="Mat_Hub20_LampEnamel"))
    wall_decor.append(make_box_u("CrewCoatBar", (0.036, 0.08, 0.72), (wx_l + 0.02, 1.72, -6.55), mat="Mat_Hub20_CrewWood", bevel=0.006))
    for hi, hz in enumerate((-6.80, -6.55, -6.30)):
        wall_decor.append(make_cyl_u(f"CrewCoatPeg_{hi}", 0.014, 0.07, (wx_l + 0.06, 1.72, hz), axis='X', mat="Mat_Hub20_BrassAccent"))
    join_group(wall_decor, "Mod_Crew_WallDecor", (-3.50, 1.85, -7.80), parent=root_empty)

    # -------------------------------------------------------------------------
    # D. 5 Personal Specialist Gear Storytelling Props (clear of chairs & legs!)
    # -------------------------------------------------------------------------
    # 1) Medic: Clinical Trauma Kit on front edge of Mess Table (clear of Lukas's chest & stethoscope!)
    med_p = local_to_world_u((mt_x, 0, mt_z), mt_yaw, -0.82, table_top_y, 0.24)
    m_bay = [
        make_box_u("SpecMedicCase", (0.34, 0.18, 0.24), (med_p[0], med_p[1] + 0.09, med_p[2]), rot_deg_u=(0, mt_yaw + 14, 0), mat="Mat_Hub20_MedEnamelWhite", bevel=0.014),
        make_box_u("SpecMedicHandle", (0.12, 0.022, 0.024), (med_p[0], med_p[1] + 0.195, med_p[2]), rot_deg_u=(0, mt_yaw + 14, 0), mat="Mat_Hub20_BrushedStainless"),
        make_box_u("SpecMedicCrossV", (0.09, 0.006, 0.030), (med_p[0], med_p[1] + 0.182, med_p[2]), rot_deg_u=(0, mt_yaw + 14, 0), mat="Mat_Hub20_RedCrossEnamel"),
        make_box_u("SpecMedicCrossH", (0.030, 0.006, 0.09), (med_p[0], med_p[1] + 0.182, med_p[2]), rot_deg_u=(0, mt_yaw + 14, 0), mat="Mat_Hub20_RedCrossEnamel"),
    ]
    join_group(m_bay, "Mod_Crew_Spec_Medic", med_p, parent=root_empty)

    # 2) Weapons Specialist: Olive Ammo Crate cleanly on floor East-side of table corner (0 overlap!)
    w_bay = [
        make_box_u("SpecWeapCrate", (0.54, 0.28, 0.32), (-0.82, 0.14, -4.35), rot_deg_u=(0, -16, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.014),
        make_box_u("SpecWeapLatch", (0.14, 0.05, 0.03), (-0.82, 0.25, -4.18), rot_deg_u=(0, -16, 0), mat="Mat_Hub20_BrassAccent"),
    ]
    join_group(w_bay, "Mod_Crew_Spec_Weapons", (-0.82, 0.0, -4.35), parent=root_empty)

    # 3) Armor Specialist: Ballistic Plate Carrier Rack neatly along West Lounge wall (zero overlap!)
    a_bay = [
        make_cyl_u("SpecArmorBase", 0.20, 0.04, (-6.98, 0.02, -6.55), axis='Y', mat="Mat_Hub20_WorkshopSteel"),
        make_cyl_u("SpecArmorPost", 0.024, 1.32, (-6.98, 0.68, -6.55), axis='Y', mat="Mat_Hub20_WorkshopSteel"),
        make_box_u("SpecArmorVest", (0.42, 0.48, 0.24), (-6.98, 1.12, -6.55), rot_deg_u=(0, 62, 0), mat="Mat_Hub20_DeviceAnthracite", bevel=0.035),
        make_box_u("SpecArmorPlate", (0.26, 0.32, 0.28), (-6.98, 1.12, -6.55), rot_deg_u=(0, 62, 0), mat="Mat_Hub20_BlastArmorSteel", bevel=0.018),
    ]
    join_group(a_bay, "Mod_Crew_Spec_Armor", (-6.98, 0.0, -6.55), parent=root_empty)

    # 4) Cook: Steel Stockpot + Warm Camp Lantern on the Stove!
    c_bay = [
        make_cyl_u("SpecCookPot", 0.135, 0.19, (st_x + 0.18, 1.035, st_z + 0.12), axis='Y', mat="Mat_Hub20_BrushedStainless"),
        make_cyl_u("SpecCookLid", 0.140, 0.025, (st_x + 0.18, 1.14, st_z + 0.12), axis='Y', mat="Mat_Hub20_BrushedStainless"),
        make_cyl_u("SpecCookKettle", 0.095, 0.14, (st_x - 0.18, 1.01, st_z - 0.14), axis='Y', mat="Mat_Hub20_RedCrossEnamel"),
    ]
    join_group(c_bay, "Mod_Crew_Spec_Cook", (st_x, 0.92, st_z), parent=root_empty)

    # 5) Mechanic: Red Diagnostic Toolbox & Car Battery Charger cleanly clear of MessTable & old pilaster
    me_bay = [
        make_box_u("SpecMechBox", (0.44, 0.25, 0.24), (-5.85, 0.125, -3.55), rot_deg_u=(0, 22, 0), mat="Mat_WeaponAccentRed", bevel=0.014),
        make_box_u("SpecMechBatt", (0.24, 0.21, 0.18), (-5.42, 0.105, -3.55), rot_deg_u=(0, -8, 0), mat="Mat_Hub20_CastIron", bevel=0.01),
        make_box_u("SpecMechLed", (0.055, 0.035, 0.035), (-5.42, 0.22, -3.47), rot_deg_u=(0, -8, 0), mat="Mat_TritiumSight"),
    ]
    join_group(me_bay, "Mod_Crew_Spec_Mechanic", (-5.65, 0.0, -3.55), parent=root_empty)


# ---------------------------------------------------------------------------
# 8. CO-OP AIRLOCK: 4 READINESS SIGNAL LAMPS + 4 SQUAD STAGING PADS & KITS
# ---------------------------------------------------------------------------

def build_coop_airlock_modules(root_empty):
    dx, dz = -3.35, HALL_Z_MAX - 0.04
    for i, lx in enumerate((-4.07, -3.59, -3.11, -2.63)):
        lamp_objs = [
            make_cyl_u(f"CoopLampCollar_{i}", 0.080, 0.065, (lx, 2.78, dz - 0.26), axis='Z', mat="Mat_Hub20_WorkshopSteel"),
            make_cyl_u(f"CoopLampLens_{i}", 0.062, 0.055, (lx, 2.78, dz - 0.29), axis='Z', mat="Mat_Hub_StatusLampIdle"),
        ]
        join_group(lamp_objs, f"Mod_Coop_Lamp_{i}", (lx, 2.78, dz - 0.28), parent=root_empty)
    for i, px in enumerate((-4.38, -3.69, -3.00, -2.31)):
        p_trim = make_box_u(f"CoopPadTrim_{i}", (0.62, 0.015, 0.055), (px, 0.0075, 2.78), mat="Mat_Hub20_HazardChevron")
        apply_box_uv(p_trim, 1.4)
        pad_objs = [
            make_box_u(f"CoopPadMat_{i}", (0.58, 0.012, 0.74), (px, 0.006, 3.16), mat="Mat_Hub20_GunsmithMat", bevel=0.003),
            p_trim,
        ]
        join_group(pad_objs, f"Mod_Coop_Pad_{i}", (px, 0.0, 3.16), parent=root_empty)
        kit_objs = [
            make_box_u(f"CoopKitCase_{i}", (0.46, 0.26, 0.32), (px, 0.14, 3.26), rot_deg_u=(0, (i - 1.5) * 6.0, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.02),
            make_box_u(f"CoopKitStrap_{i}", (0.48, 0.27, 0.05), (px, 0.14, 3.26), rot_deg_u=(0, (i - 1.5) * 6.0, 0), mat="Mat_Hub20_DeviceAnthracite"),
            make_cyl_u(f"CoopKitBeacon_{i}", 0.036, 0.07, (px + 0.14, 0.30, 3.20), axis='Y', mat="Mat_Hub_StatusLampIdle"),
        ]
        join_group(kit_objs, f"Mod_Coop_Kit_{i}", (px, 0.0, 3.26), parent=root_empty)


# ---------------------------------------------------------------------------
# Export
# ---------------------------------------------------------------------------

def export_hierarchy_fbx(root_empty, filepath: str):
    for o in bpy.context.scene.objects:
        o.select_set(False)

    def select_recursive(obj):
        obj.select_set(True)
        for ch in obj.children:
            select_recursive(ch)

    select_recursive(root_empty)
    bpy.context.view_layer.objects.active = root_empty
    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        object_types={'EMPTY', 'MESH'},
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
    meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    empties = [o for o in bpy.context.scene.objects if o.type == 'EMPTY']
    print(f"[BLENDER FBX] Exported expanded Hub-Bunker 2.0 (Pass 4) -> {filepath}")
    print(f"[BLENDER FBX] Modules={len(meshes)}, Anchors={len(empties)}, Verts={sum(len(m.data.vertices) for m in meshes)}, Polys={sum(len(m.data.polygons) for m in meshes)}")


def main():
    argv = sys.argv
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    out_fbx = os.path.abspath(args[0] if len(args) >= 1 else "Assets/_Project/Art/Models/Environment/Env_HubBunker.fbx")
    clear_scene()
    root_empty = make_empty_u("Env_HubBunker_Root", (0.0, 0.0, 0.0))
    build_shell_and_mep(root_empty)
    build_tactical_map_table(root_empty)
    build_workbench_modules(root_empty)
    build_medbay_modules(root_empty)
    build_garage_modules(root_empty)
    build_radio_trader_station(root_empty)
    build_crew_quarters_modules(root_empty)
    build_coop_airlock_modules(root_empty)
    export_hierarchy_fbx(root_empty, out_fbx)


if __name__ == "__main__":
    main()
