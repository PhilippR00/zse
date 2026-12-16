"""
ZSE Hub-Bunker 2.0 — Blender 5.0 Modular Civil-Defense Bunker ("Zivilschutz-Bunker 04") Generator
Sole single-owner Blender builder for Env_HubBunker.fbx (GEMINI.md §5).

Builds a 360°-enclosed underground Central European civil-defense bunker
(11.20m W x 10.20m D x 3.85m H + recessed 4.80m x 5.60m North-East Garage Bay)
with clean-gritty stylized PBR geometry, real-world tri-planar box UVs, planar 0..1 UVs
for diegetic surfaces (Tactical Map, Radio Dial, Trader Portraits, Blueprint, Dossier, MedMonitor),
and a clean modular child-object hierarchy inside Env_HubBunker.fbx so HubBunkerLiveStageController
can drive live 3D progression, animated roll-up shutter, moving radio needle, and station lighting.

Coordinate Mapping:
  Authoring helper u2b(ux, uy, uz) converts Unity World Coordinates (+X Right, +Y Up, +Z North)
  into Blender coordinates (-ux, -uz, uy) for FBX export (axis_forward='-Z', axis_up='Y',
  bake_space_transform=True). Unity rotY (+deg) maps to Blender rotZ (-radians(deg)).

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
    """Converts Unity Y-axis yaw (degrees, clockwise from top) -> Blender Z-axis rotation (radians)."""
    return -math.radians(unity_yaw_deg)


# ---------------------------------------------------------------------------
# Palette-Locked Material Preview Table (Remapped to URP Materials in Unity)
# ---------------------------------------------------------------------------

MAT_PREVIEW_COLORS = {
    "Mat_BunkerConcrete":         (0.32, 0.33, 0.32, 1.0),
    "Mat_BunkerFloorGrime":       (0.11, 0.13, 0.15, 1.0),
    "Mat_BunkerSteelDoor":        (0.14, 0.17, 0.16, 1.0),
    "Mat_BunkerWorkbench":        (0.24, 0.14, 0.09, 1.0),
    "Mat_BunkerLampEmissive":     (1.00, 0.82, 0.50, 1.0),
    "Mat_MetalDark":              (0.10, 0.12, 0.14, 1.0),
    "Mat_Concrete":               (0.36, 0.37, 0.35, 1.0),
    "Mat_WoodWeathered":          (0.26, 0.18, 0.12, 1.0),
    "Mat_Plaster":                (0.55, 0.56, 0.53, 1.0),
    "Mat_RubberDark":             (0.05, 0.06, 0.07, 1.0),
    "Mat_QuarantineYellow":       (0.76, 0.50, 0.06, 1.0),
    "Mat_AmberEmissive":          (0.95, 0.60, 0.08, 1.0),
    "Mat_EmissiveRedCross":       (0.85, 0.10, 0.07, 1.0),
    "Mat_TritiumSight":           (0.20, 0.90, 0.35, 1.0),
    "Mat_WeaponAccentRed":        (0.55, 0.11, 0.08, 1.0),
    "Mat_SurvivorJacket":         (0.14, 0.20, 0.14, 1.0),
    "Mat_WindowDark":             (0.04, 0.06, 0.09, 1.0),
    "Mat_SignQuarantine":         (0.68, 0.48, 0.10, 1.0),
    "Mat_CorrugatedMetal":        (0.22, 0.25, 0.27, 1.0),
    "Mat_Trim_Zinc":              (0.54, 0.57, 0.60, 1.0),
    "Mat_Furn_SteelGrey":         (0.22, 0.25, 0.28, 1.0),
    "Mat_MedicalRed":             (0.68, 0.12, 0.10, 1.0),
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

# Hall dimensions in Unity meters
HALL_X_MIN = -5.60
HALL_X_MAX = 5.60
HALL_Z_MIN = -5.60
HALL_Z_MAX = 4.60
HALL_H = 3.85

# North-East Garage Bay in Unity meters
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
    """Fits UV 0..1 cleanly to dominant faces (for signs, posters, radio dial, tactical map, blast door)."""
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.verify()

    verts = [v.co for v in bm.verts]
    xs = [v.x for v in verts]
    ys = [v.y for v in verts]
    zs = [v.z for v in verts]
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
                # Top/bottom surface (e.g., Tactical Map Table):
                # In Blender local space, -X is Unity +X (East), -Y is Unity +Z (North)
                u = 1.0 - ((co.x - min_x) / span_x)
                v = 1.0 - ((co.y - min_y) / span_y)
            if flip_u:
                u = 1.0 - u
            if flip_v:
                v = 1.0 - v
            loop[uv_layer].uv = (u, v)

    bm.to_mesh(mesh)
    bm.free()


def make_box_u(name, size_u, pos_u=(0, 0, 0), rot_deg_u=(0, 0, 0), mat="Mat_BunkerConcrete", bevel=0.0, uv_scale=0.45):
    """Creates a box specified in Unity coordinates & sizes (sx, sy_up, sz)."""
    sx, sy, sz = size_u
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    # Unity (sx, sy, sz) -> Blender (sx, sz, sy)
    bmesh.ops.scale(bm, vec=Vector((sx, sz, sy)), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(u2b(*pos_u))
    rx, ry, rz = rot_deg_u
    # Unity pitch (X), yaw (Y), roll (Z) -> Blender Euler
    obj.rotation_euler = Euler((-math.radians(rx), math.radians(rz), urot_z(ry)), 'ZYX')
    assign_mat(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_cyl_u(name, radius, height, pos_u=(0, 0, 0), axis='Y', segments=16, rot_deg_u=(0, 0, 0), mat="Mat_MetalDark", uv_scale=0.6, smooth=True, r_top=None):
    """Creates a cylinder/cone in Unity space along 'Y' (vertical), 'X' (east-west), or 'Z' (north-south)."""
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
    rx, ry, rz = rot_deg_u
    obj.rotation_euler = Euler((-math.radians(rx), math.radians(rz), urot_z(ry)), 'ZYX')
    for poly in obj.data.polygons:
        poly.use_smooth = smooth
    assign_mat(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_torus_u(name, major_r, minor_r, pos_u=(0, 0, 0), rot_deg_u=(0, 0, 0), major_seg=22, minor_seg=10, mat="Mat_MetalDark"):
    """Creates a ring lying in the horizontal plane (normal = Unity +Y) before rot_deg_u."""
    bm = bmesh.new()
    rings = []
    for i in range(major_seg):
        theta = (i / major_seg) * math.tau
        ct, st = math.cos(theta), math.sin(theta)
        ring = []
        for j in range(minor_seg):
            phi = (j / minor_seg) * math.tau
            cp, sp = math.cos(phi), math.sin(phi)
            r = major_r + minor_r * cp
            ring.append(bm.verts.new((r * ct, r * st, minor_r * sp)))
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
    rx, ry, rz = rot_deg_u
    obj.rotation_euler = Euler((-math.radians(rx), math.radians(rz), urot_z(ry)), 'ZYX')
    for poly in obj.data.polygons:
        poly.use_smooth = True
    assign_mat(obj, mat)
    apply_box_uv(obj, 1.5)
    return obj


def make_wedge_haunch_u(name, w_x, h_y, d_z, pos_u, flip_x=False, mat="Mat_BunkerConcrete"):
    """45-degree triangular concrete corbel supporting ceiling beams along East/West walls."""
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
    """Joins a list of Blender mesh objects into one named sub-module with an explicit Unity-space pivot."""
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
    rx, ry, rz = rot_deg_u
    empty.rotation_euler = Euler((-math.radians(rx), math.radians(rz), urot_z(ry)), 'ZYX')
    if parent is not None:
        empty.parent = parent
    return empty


def local_to_world_u(origin_u, yaw_deg_u, lx, ly, lz):
    """Transforms a local Unity offset (lx right, ly up, lz forward) by origin_u & yaw_deg_u."""
    rad = math.radians(yaw_deg_u)
    c, s = math.cos(rad), math.sin(rad)
    wx = origin_u[0] + lx * c + lz * s
    wy = origin_u[1] + ly
    wz = origin_u[2] - lx * s + lz * c
    return (wx, wy, wz)


# ---------------------------------------------------------------------------
# 1. STATIC CONCRETE SHELL + NORTH-EAST GARAGE BAY + MEP + HERO PAD
# ---------------------------------------------------------------------------

def build_shell_and_mep(root_empty):
    objs = []
    hall_w = HALL_X_MAX - HALL_X_MIN  # 11.20
    hall_d = HALL_Z_MAX - HALL_Z_MIN  # 10.20
    hall_cz = (HALL_Z_MIN + HALL_Z_MAX) * 0.5  # -0.50

    # Main Hall Floor & Ceiling (exact Y=0.0 top of floor)
    objs.append(make_box_u("Floor_Main", (hall_w + 0.8, 0.30, hall_d + 0.8), (0.0, -0.15, hall_cz), mat="Mat_BunkerFloorGrime", uv_scale=0.30))
    objs.append(make_box_u("Ceiling_Main", (hall_w + 0.8, 0.34, hall_d + 0.8), (0.0, HALL_H + 0.17, hall_cz), mat="Mat_BunkerConcrete", uv_scale=0.34))

    # West, East & South Perimeter Walls (360° enclosed — zero black void!)
    objs.append(make_box_u("Wall_West", (0.44, HALL_H + 0.4, hall_d + 0.8), (HALL_X_MIN - 0.22, HALL_H * 0.5, hall_cz), mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Wall_East", (0.44, HALL_H + 0.4, hall_d + 0.8), (HALL_X_MAX + 0.22, HALL_H * 0.5, hall_cz), mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Wall_South", (hall_w + 0.8, HALL_H + 0.4, 0.44), (0.0, HALL_H * 0.5, HALL_Z_MIN - 0.22), mat="Mat_BunkerConcrete", uv_scale=0.36))

    # North Wall segmented around Garage Roll-Up Shutter (X: +1.15..+4.75, Y: 0..2.72) AND Armored Window (X: -0.05..+0.90, Y: 1.05..2.20)
    # Left solid segment: X = -5.80 .. -0.05 (width 5.75)
    objs.append(make_box_u("Wall_North_West", (5.75, HALL_H + 0.4, 0.44), (-2.925, HALL_H * 0.5, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.36))
    # Under armored window: X = -0.05 .. +0.90, Y = 0..1.05
    objs.append(make_box_u("Wall_North_WinSill", (0.95, 1.05, 0.44), (0.425, 0.525, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.36))
    # Above armored window: X = -0.05 .. +0.90, Y = 2.20..3.85
    objs.append(make_box_u("Wall_North_WinHead", (0.95, HALL_H - 2.20 + 0.2, 0.44), (0.425, 2.20 + (HALL_H - 2.20 + 0.2) * 0.5, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.36))
    # Pillar between window and shutter: X = +0.90 .. +1.15
    objs.append(make_box_u("Wall_North_Mullion", (0.25, HALL_H + 0.4, 0.44), (1.025, HALL_H * 0.5, HALL_Z_MAX + 0.22), mat="Mat_Concrete", bevel=0.02, uv_scale=0.40))
    # Lintel above Garage Shutter: X = +1.15 .. +4.75, Y = 2.72..3.85
    objs.append(make_box_u("Wall_North_GarLintel", (GAR_OPEN_X_MAX - GAR_OPEN_X_MIN, HALL_H - GAR_OPEN_H + 0.2, 0.44),
                           ((GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5, GAR_OPEN_H + (HALL_H - GAR_OPEN_H + 0.2) * 0.5, HALL_Z_MAX + 0.22),
                           mat="Mat_BunkerConcrete", uv_scale=0.36))
    # Right solid segment: X = +4.75 .. +5.80
    objs.append(make_box_u("Wall_North_East", (1.05, HALL_H + 0.4, 0.44), (5.275, HALL_H * 0.5, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.36))

    # Armored Workshop Viewing Window Frame + Mullions + Dark Tinted Glass
    objs.append(make_box_u("GarWin_FrameT", (1.02, 0.08, 0.48), (0.425, 2.20, HALL_Z_MAX + 0.22), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_box_u("GarWin_FrameB", (1.02, 0.08, 0.48), (0.425, 1.05, HALL_Z_MAX + 0.22), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_box_u("GarWin_FrameL", (0.07, 1.15, 0.48), (-0.05, 1.625, HALL_Z_MAX + 0.22), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_box_u("GarWin_FrameR", (0.07, 1.15, 0.48), (0.90, 1.625, HALL_Z_MAX + 0.22), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_box_u("GarWin_Bar", (0.04, 1.10, 0.06), (0.425, 1.625, HALL_Z_MAX + 0.22), mat="Mat_MetalDark"))

    # Garage Roll-Up Shutter Steel Frame + Safety Stripes
    objs.append(make_box_u("GarFrame_L", (0.14, GAR_OPEN_H, 0.50), (GAR_OPEN_X_MIN + 0.05, GAR_OPEN_H * 0.5, HALL_Z_MAX + 0.20), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_box_u("GarFrame_R", (0.14, GAR_OPEN_H, 0.50), (GAR_OPEN_X_MAX - 0.05, GAR_OPEN_H * 0.5, HALL_Z_MAX + 0.20), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_box_u("GarFrame_TopHousing", (GAR_OPEN_X_MAX - GAR_OPEN_X_MIN + 0.24, 0.42, 0.54),
                           ((GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5, GAR_OPEN_H + 0.20, HALL_Z_MAX + 0.14), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box_u("GarStripe_Top", (GAR_OPEN_X_MAX - GAR_OPEN_X_MIN + 0.18, 0.09, 0.03),
                           ((GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5, GAR_OPEN_H + 0.03, HALL_Z_MAX - 0.13), mat="Mat_QuarantineYellow"))

    # Recessed North-East Garage Bay Enclosure (X: +0.55..+5.45, Z: +4.60..+10.30, Y: 0..3.65)
    gar_w = GAR_BAY_X_MAX - GAR_BAY_X_MIN  # 4.90
    gar_d = GAR_BAY_Z_MAX - HALL_Z_MAX     # 5.70
    gar_cx = (GAR_BAY_X_MIN + GAR_BAY_X_MAX) * 0.5  # 3.00
    gar_cz = (HALL_Z_MAX + GAR_BAY_Z_MAX) * 0.5     # 7.45
    objs.append(make_box_u("Gar_Floor", (gar_w + 0.6, 0.30, gar_d + 0.6), (gar_cx, -0.15, gar_cz), mat="Mat_BunkerFloorGrime", uv_scale=0.30))
    objs.append(make_box_u("Gar_Ceiling", (gar_w + 0.6, 0.34, gar_d + 0.6), (gar_cx, GAR_BAY_H + 0.17, gar_cz), mat="Mat_BunkerConcrete", uv_scale=0.34))
    objs.append(make_box_u("Gar_WallBack", (gar_w + 0.6, GAR_BAY_H + 0.4, 0.40), (gar_cx, GAR_BAY_H * 0.5, GAR_BAY_Z_MAX + 0.20), mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Gar_WallWest", (0.40, GAR_BAY_H + 0.4, gar_d + 0.4), (GAR_BAY_X_MIN - 0.20, GAR_BAY_H * 0.5, gar_cz), mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Gar_WallEast", (0.40, GAR_BAY_H + 0.4, gar_d + 0.4), (GAR_BAY_X_MAX + 0.20, GAR_BAY_H * 0.5, gar_cz), mat="Mat_BunkerConcrete", uv_scale=0.36))
    # Garage bay ceiling beams + yellow floor bay lines
    for gz in (6.1, 8.3):
        objs.append(make_box_u(f"Gar_Beam_{gz}", (gar_w, 0.30, 0.34), (gar_cx, GAR_BAY_H - 0.15, gz), mat="Mat_Concrete", bevel=0.02))
    for gx in (1.55, 4.35):
        objs.append(make_box_u(f"Gar_FloorLine_{gx}", (0.08, 0.008, 4.60), (gx, 0.004, 7.35), mat="Mat_QuarantineYellow"))

    # Concrete Floor Dado Curbs along main hall walls
    objs.append(make_box_u("Curb_West", (0.18, 0.20, hall_d), (HALL_X_MIN + 0.09, 0.10, hall_cz), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box_u("Curb_East", (0.18, 0.20, hall_d), (HALL_X_MAX - 0.09, 0.10, hall_cz), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box_u("Curb_South", (hall_w, 0.20, 0.18), (0.0, 0.10, HALL_Z_MIN + 0.09), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box_u("Curb_NorthW", (5.55, 0.20, 0.18), (-2.825, 0.10, HALL_Z_MAX - 0.09), mat="Mat_Concrete", bevel=0.02))

    # Quarantine Amber Safety Stripe along perimeter walls (Y = 1.22)
    objs.append(make_box_u("WallStripe_West", (0.025, 0.075, hall_d - 0.4), (HALL_X_MIN + 0.015, 1.22, hall_cz), mat="Mat_QuarantineYellow"))
    objs.append(make_box_u("WallStripe_East", (0.025, 0.075, hall_d - 0.4), (HALL_X_MAX - 0.015, 1.22, hall_cz), mat="Mat_QuarantineYellow"))
    objs.append(make_box_u("WallStripe_South", (hall_w - 0.4, 0.075, 0.025), (0.0, 1.22, HALL_Z_MIN + 0.015), mat="Mat_QuarantineYellow"))
    objs.append(make_box_u("WallStripe_NorthW", (5.40, 0.075, 0.025), (-2.85, 1.22, HALL_Z_MAX - 0.015), mat="Mat_QuarantineYellow"))

    # 5 Heavy Reinforced Concrete Portal Frames (Pilasters + 45° Haunches + Cross-Beams)
    for idx, pz in enumerate((-5.0, -2.55, -0.10, 2.35, 4.35)):
        for sx in (-1, 1):
            px = sx * (HALL_X_MAX - 0.20)
            objs.append(make_box_u(f"Pilaster_{idx}_{sx}", (0.40, HALL_H, 0.42), (px, HALL_H * 0.5, pz), mat="Mat_BunkerConcrete", bevel=0.02))
            objs.append(make_wedge_haunch_u(
                f"Haunch_{idx}_{sx}", w_x=0.72, h_y=0.72, d_z=0.40,
                pos_u=(sx * (HALL_X_MAX - 0.76), HALL_H - 0.74, pz),
                flip_x=(sx == 1), mat="Mat_BunkerConcrete"))
        objs.append(make_box_u(f"CrossBeam_{idx}", (hall_w - 0.04, 0.38, 0.40), (0.0, HALL_H - 0.19, pz), mat="Mat_BunkerConcrete", bevel=0.02))

    # Longitudinal Ceiling Stringer Beams
    for sx in (-2.45, 2.45):
        objs.append(make_box_u(f"CeilingStringer_{sx}", (0.26, 0.24, hall_d), (sx, HALL_H - 0.12, hall_cz), mat="Mat_Concrete", bevel=0.015))

    # Central Hero Floor Pad around Viktor (0.0, 0.0, 0.25) + Recessed Floor Grating Channels
    objs.append(make_box_u("HeroFloorMat", (1.62, 0.010, 1.62), (0.0, 0.005, 0.25), mat="Mat_RubberDark", bevel=0.003))
    objs.append(make_box_u("HeroBorder_N", (1.84, 0.014, 0.075), (0.0, 0.007, 1.12), mat="Mat_QuarantineYellow"))
    objs.append(make_box_u("HeroBorder_S", (1.84, 0.014, 0.075), (0.0, 0.007, -0.62), mat="Mat_QuarantineYellow"))
    objs.append(make_box_u("HeroBorder_W", (0.075, 0.014, 1.84), (-0.92, 0.007, 0.25), mat="Mat_MetalDark"))
    objs.append(make_box_u("HeroBorder_E", (0.075, 0.014, 1.84), (0.92, 0.007, 0.25), mat="Mat_MetalDark"))

    for gx in (-1.75, 1.75):
        objs.append(make_box_u(f"GrateFrame_{gx}", (0.48, 0.020, 6.40), (gx, 0.010, 0.65), mat="Mat_MetalDark", bevel=0.004))
        for i in range(28):
            gz = -2.40 + i * 0.225
            objs.append(make_box_u(f"GrateBar_{gx}_{i}", (0.40, 0.026, 0.042), (gx, 0.013, gz), mat="Mat_MetalDark"))

    # MEP: Overhead Cylindrical NBC Ventilation Ducts + Flanges + Twin ABC Air Filtration Cylinders
    objs.append(make_cyl_u("VentDuct_West", 0.20, 9.60, (-3.65, 3.22, -0.45), axis='Z', mat="Mat_MetalDark"))
    for fz in (-4.4, -2.4, -0.4, 1.6, 3.6):
        objs.append(make_cyl_u(f"VentFlangeW_{fz}", 0.24, 0.07, (-3.65, 3.22, fz), axis='Z', mat="Mat_MetalDark", smooth=False))
        objs.append(make_box_u(f"VentHangerW_{fz}", (0.05, 0.56, 0.05), (-3.65, 3.54, fz), mat="Mat_MetalDark"))

    objs.append(make_cyl_u("VentDuct_North", 0.18, 10.90, (0.0, 3.22, 4.10), axis='X', mat="Mat_MetalDark"))
    for fx in (-4.2, -2.1, 0.0, 2.1, 4.2):
        objs.append(make_cyl_u(f"VentFlangeN_{fx}", 0.22, 0.065, (fx, 3.22, 4.10), axis='X', mat="Mat_MetalDark", smooth=False))

    # Twin ABC Air Filtration Canisters mounted high on North-Center wall (behind Viktor, left of window)
    for idx, fx in enumerate((-0.78, -0.32)):
        objs.append(make_cyl_u(f"AbcFilter_{idx}", 0.17, 0.92, (fx, 2.32, 4.22), axis='Y', mat="Mat_SurvivorJacket"))
        objs.append(make_cyl_u(f"AbcCapT_{idx}", 0.19, 0.06, (fx, 2.79, 4.22), axis='Y', mat="Mat_MetalDark"))
        objs.append(make_cyl_u(f"AbcCapB_{idx}", 0.19, 0.06, (fx, 1.85, 4.22), axis='Y', mat="Mat_MetalDark"))
        objs.append(make_cyl_u(f"AbcPipe_{idx}", 0.06, 0.44, (fx, 3.00, 4.20), axis='Y', mat="Mat_MetalDark"))
        objs.append(make_box_u(f"AbcBand_{idx}", (0.37, 0.065, 0.07), (fx, 2.34, 4.04), mat="Mat_QuarantineYellow"))

    # East Wall Steel Heating Pipes + Red Shut-off Valves
    for py in (2.82, 3.00):
        objs.append(make_cyl_u(f"EastPipe_{py}", 0.04, 9.40, (HALL_X_MAX - 0.15, py, -0.45), axis='Z', mat="Mat_MetalDark"))
    for vz in (-2.2, 1.4):
        objs.append(make_torus_u(f"RedValve_{vz}", 0.095, 0.016, (HALL_X_MAX - 0.26, 2.82, vz), rot_deg_u=(0, 0, 90), mat="Mat_WeaponAccentRed"))

    # Emergency Power Breaker / Fuse Box (Schaltkasten) on North-West-Center Wall
    fx_box = -1.60
    objs.append(make_box_u("FuseBoxBody", (0.72, 0.92, 0.24), (fx_box, 1.74, HALL_Z_MAX - 0.14), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box_u("FuseBoxDoor", (0.64, 0.84, 0.04), (fx_box, 1.74, HALL_Z_MAX - 0.27), mat="Mat_Concrete", bevel=0.01))
    objs.append(make_box_u("FuseHazardPlate", (0.22, 0.14, 0.02), (fx_box + 0.14, 1.98, HALL_Z_MAX - 0.30), mat="Mat_QuarantineYellow"))
    objs.append(make_box_u("FuseLedG", (0.04, 0.04, 0.03), (fx_box - 0.18, 2.02, HALL_Z_MAX - 0.30), mat="Mat_TritiumSight"))
    objs.append(make_box_u("FuseLedA", (0.04, 0.04, 0.03), (fx_box - 0.18, 1.94, HALL_Z_MAX - 0.30), mat="Mat_AmberEmissive"))
    objs.append(make_box_u("FuseLedR", (0.04, 0.04, 0.03), (fx_box - 0.18, 1.86, HALL_Z_MAX - 0.30), mat="Mat_EmissiveRedCross"))
    for cx in (fx_box - 0.18, fx_box, fx_box + 0.18):
        objs.append(make_cyl_u(f"Conduit_{cx}", 0.022, 1.55, (cx, 2.95, HALL_Z_MAX - 0.14), axis='Y', mat="Mat_MetalDark"))

    # Quarantine Notice Placard beside Blast Door
    qsign = make_box_u("BunkerQuarantineSign", (0.76, 0.38, 0.04), (-1.58, 2.52, HALL_Z_MAX - 0.03), mat="Mat_SignQuarantine")
    apply_planar_uv_face_fit(qsign)
    objs.append(qsign)

    # 6 Industrial Ceiling Cage Lamps distributed across main hall + 2 in Garage Bay
    def add_ceiling_cage_lamp(tag, ux, uy, uz):
        objs.append(make_cyl_u(f"LampMount_{tag}", 0.09, 0.18, (ux, uy + 0.22, uz), axis='Y', mat="Mat_MetalDark"))
        objs.append(make_cyl_u(f"LampShade_{tag}", 0.30, 0.16, (ux, uy + 0.06, uz), axis='Y', r_top=0.11, mat="Mat_MetalDark"))
        objs.append(make_cyl_u(f"LampBulb_{tag}", 0.10, 0.13, (ux, uy - 0.03, uz), axis='Y', mat="Mat_BunkerLampEmissive"))
        objs.append(make_torus_u(f"LampCage_{tag}", 0.15, 0.010, (ux, uy - 0.09, uz), mat="Mat_MetalDark"))

    add_ceiling_cage_lamp("Center", 0.0, 3.32, 0.25)
    add_ceiling_cage_lamp("Workbench", 3.55, 3.32, -0.25)
    add_ceiling_cage_lamp("MapTable", -3.45, 3.32, -0.75)
    add_ceiling_cage_lamp("Airlock", -3.25, 3.32, 3.15)
    add_ceiling_cage_lamp("Crew", -3.20, 3.32, -3.65)
    add_ceiling_cage_lamp("Radio", 3.30, 3.32, -3.55)
    add_ceiling_cage_lamp("GarageF", 2.95, 3.16, 6.20)
    add_ceiling_cage_lamp("GarageB", 2.95, 3.16, 8.60)

    # Heavy Floor Rubber Power Cables
    objs.append(make_box_u("Cable_Main1", (0.065, 0.035, 3.20), (1.35, 0.017, 2.55), rot_deg_u=(0, 8, 0), mat="Mat_RubberDark", bevel=0.01))
    objs.append(make_box_u("Cable_Main2", (2.60, 0.035, 0.065), (2.75, 0.017, 1.05), rot_deg_u=(0, -6, 0), mat="Mat_RubberDark", bevel=0.01))

    # Static Blast Door Structure (North-West Airlock at X = -3.35, Z = +4.55)
    dx, dz = -3.35, HALL_Z_MAX - 0.06
    door_w, door_h, sill_h = 1.54, 2.24, 0.16
    top_y = sill_h + door_h
    objs.append(make_box_u("BlastFrame_L", (0.26, top_y, 0.36), (dx - door_w * 0.5 - 0.13, top_y * 0.5, dz - 0.04), mat="Mat_Concrete", bevel=0.025))
    objs.append(make_box_u("BlastFrame_R", (0.26, top_y, 0.36), (dx + door_w * 0.5 + 0.13, top_y * 0.5, dz - 0.04), mat="Mat_Concrete", bevel=0.025))
    objs.append(make_box_u("BlastFrame_T", (door_w + 0.52, 0.28, 0.36), (dx, top_y + 0.14, dz - 0.04), mat="Mat_Concrete", bevel=0.025))
    objs.append(make_box_u("BlastSill", (door_w, sill_h, 0.42), (dx, sill_h * 0.5, dz - 0.08), mat="Mat_Concrete", bevel=0.015))
    objs.append(make_box_u("BlastSillStripe", (door_w - 0.04, 0.06, 0.04), (dx, sill_h - 0.03, dz - 0.28), mat="Mat_QuarantineYellow"))

    leaf = make_box_u("BlastDoorLeaf", (door_w - 0.16, door_h - 0.10, 0.14), (dx, sill_h + (door_h - 0.10) * 0.5, dz - 0.10), mat="Mat_BunkerSteelDoor", bevel=0.018)
    apply_planar_uv_face_fit(leaf)
    objs.append(leaf)

    for ry in (0.60, 1.96):
        objs.append(make_box_u(f"BlastRib_{ry}", (door_w - 0.28, 0.09, 0.055), (dx, ry, dz - 0.185), mat="Mat_MetalDark", bevel=0.01))
    for hy in (0.56, 1.28, 2.00):
        objs.append(make_cyl_u(f"BlastHinge_{hy}", 0.052, 0.22, (dx - door_w * 0.5 + 0.06, hy, dz - 0.20), axis='Y', mat="Mat_MetalDark"))
    # Iconic Red Circular Locking Handwheel
    wx, wy, wz = dx + 0.12, 1.26, dz - 0.29
    objs.append(make_cyl_u("WheelHub", 0.072, 0.14, (wx, wy, dz - 0.22), axis='Z', mat="Mat_MetalDark"))
    objs.append(make_torus_u("WheelRim", 0.24, 0.025, (wx, wy, wz), rot_deg_u=(90, 0, 0), mat="Mat_WeaponAccentRed"))
    for i in range(6):
        ang = i * 30.0
        objs.append(make_cyl_u(f"WheelSpoke_{i}", 0.013, 0.44, (wx, wy, wz), axis='Y', rot_deg_u=(0, 0, ang), mat="Mat_MetalDark"))

    # Steel Signal Lamp Housing Bar above Blast Door (holds the 4 dynamic Co-op Readiness Lamps!)
    objs.append(make_box_u("AirlockLampBar", (1.92, 0.22, 0.18), (dx, 2.78, dz - 0.14), mat="Mat_MetalDark", bevel=0.02))

    # Back-Center Armory Open Steel Locker & Weapon Rack Backing behind Viktor (X: +0.62, Z: +2.48, rotY: 186° — keeps NE Garage sightline 100% open!)
    ax, az, ayaw = 0.62, 2.48, 186.0
    # Open hollow military locker next to rack
    objs.append(make_box_u("ArmoryRack_Frame", (1.42, 2.06, 0.46), local_to_world_u((ax, 0, az), ayaw, 0.0, 1.03, 0.0), rot_deg_u=(0, ayaw, 0), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_box_u("ArmoryRack_Peg", (1.30, 1.40, 0.04), local_to_world_u((ax, 0, az), ayaw, 0.0, 1.25, 0.18), rot_deg_u=(0, ayaw, 0), mat="Mat_RubberDark"))
    objs.append(make_box_u("ArmoryRack_BaseShelf", (1.34, 0.06, 0.44), local_to_world_u((ax, 0, az), ayaw, 0.0, 0.44, 0.02), rot_deg_u=(0, ayaw, 0), mat="Mat_BunkerWorkbench", bevel=0.01))
    objs.append(make_box_u("ArmoryRack_Ammo1", (0.34, 0.22, 0.20), local_to_world_u((ax, 0, az), ayaw, -0.40, 0.58, 0.04), rot_deg_u=(0, ayaw + 8, 0), mat="Mat_SurvivorJacket", bevel=0.01))
    objs.append(make_box_u("ArmoryRack_Ammo2", (0.34, 0.22, 0.20), local_to_world_u((ax, 0, az), ayaw, 0.36, 0.58, 0.02), rot_deg_u=(0, ayaw - 12, 0), mat="Mat_QuarantineYellow", bevel=0.01))
    objs.append(make_cyl_u("ArmoryRack_Helmet", 0.145, 0.16, local_to_world_u((ax, 0, az), ayaw, 0.0, 0.55, 0.04), axis='Y', mat="Mat_MetalDark"))

    # Viktor's Personal Dossier & Service Corkboard behind-left of Viktor (X: -1.18, Z: +2.35, rotY: 162°)
    bx_d, bz_d, byaw_d = -1.25, 2.38, 162.0
    objs.append(make_box_u("DossierFrame", (1.28, 0.96, 0.07), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 1.56, 0.0), rot_deg_u=(0, byaw_d, 0), mat="Mat_WoodWeathered", bevel=0.015))
    dboard = make_box_u("DossierBoardFace", (1.18, 0.86, 0.03), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 1.56, 0.045), rot_deg_u=(0, byaw_d, 0), mat="Mat_Hub_DossierBoard")
    apply_planar_uv_face_fit(dboard)
    objs.append(dboard)
    # Stand legs supporting dossier partition board
    for sx in (-0.56, 0.56):
        objs.append(make_box_u(f"DossierLeg_{sx}", (0.06, 2.02, 0.06), local_to_world_u((bx_d, 0, bz_d), byaw_d, sx, 1.01, -0.02), rot_deg_u=(0, byaw_d, 0), mat="Mat_MetalDark"))
        objs.append(make_box_u(f"DossierFoot_{sx}", (0.10, 0.05, 0.44), local_to_world_u((bx_d, 0, bz_d), byaw_d, sx, 0.025, -0.02), rot_deg_u=(0, byaw_d, 0), mat="Mat_MetalDark"))
    # Small clip-lamp on top of dossier board
    objs.append(make_box_u("DossierLampHood", (0.36, 0.06, 0.14), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 2.06, 0.14), rot_deg_u=(18, byaw_d, 0), mat="Mat_MetalDark"))
    objs.append(make_box_u("DossierLampGlow", (0.30, 0.02, 0.08), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 2.03, 0.14), rot_deg_u=(18, byaw_d, 0), mat="Mat_BunkerLampEmissive"))

    join_group(objs, "Shell_StaticBunker", (0.0, 0.0, 0.0), parent=root_empty)

    # Armory Weapon Rack Anchors (4 horizontal weapon slots mounted directly on ArmoryRack_Peg)
    for i, (ly, lz_off) in enumerate([(1.64, 0.25), (1.36, 0.25), (1.08, 0.25), (0.82, 0.25)]):
        pos = local_to_world_u((ax, 0, az), ayaw, 0.0, ly, lz_off)
        make_empty_u(f"Anchor_ArmoryWeapon_{i}", pos, (0.0, ayaw + 90.0, 0.0), parent=root_empty)


# ---------------------------------------------------------------------------
# 2. TACTICAL MAP TABLE (EINSATZ / DEPLOY — West-Center X=-3.65, Z=-0.80)
# ---------------------------------------------------------------------------

def build_tactical_map_table(root_empty):
    # Centered at Unity (-3.65, 0.0, -0.80), facing East-South-East (rotY = 96° so top faces camera from East!)
    tx, tz, tyaw = -3.65, -0.80, 96.0
    tilt_deg = 14.0  # Tilted 14° toward viewer (+Z in table local space)!
    table_h = 0.88
    map_w = 1.92  # Exact 16:9 ratio matching T_SectorMap_Suburb.png (2048x1152)!
    map_d = 1.08

    base_objs = []
    # Heavy welded steel drafting legs + angled cradle
    for sx in (-1.02, 1.02):
        for sz in (-0.54, 0.54):
            leg_h = table_h - (sz * math.tan(math.radians(tilt_deg))) - 0.04
            base_objs.append(make_box_u(f"MapLeg_{sx}_{sz}", (0.065, leg_h, 0.065),
                                        local_to_world_u((tx, 0, tz), tyaw, sx, leg_h * 0.5, sz),
                                        rot_deg_u=(0, tyaw, 0), mat="Mat_MetalDark"))
    base_objs.append(make_box_u("MapTable_Crossbar", (2.06, 0.06, 0.06), local_to_world_u((tx, 0, tz), tyaw, 0, 0.26, 0), rot_deg_u=(0, tyaw, 0), mat="Mat_MetalDark"))
    # Tilted wooden tabletop + dark steel bezel frame
    base_objs.append(make_box_u("MapTable_Slab", (2.26, 0.06, 1.30), (tx, table_h, tz), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_BunkerWorkbench", bevel=0.015, uv_scale=0.6))
    base_objs.append(make_box_u("MapTable_LipFront", (2.28, 0.045, 0.035),
                                local_to_world_u((tx, table_h - 0.155, tz), tyaw, 0, 0.03, 0.64),
                                rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_QuarantineYellow"))

    # Overhead suspended drafting bar lamp directly above map table
    base_objs.append(make_box_u("MapLamp_Bar", (1.68, 0.07, 0.14), local_to_world_u((tx, 2.02, tz), tyaw, 0, 0, -0.05), rot_deg_u=(0, tyaw, 0), mat="Mat_MetalDark", bevel=0.015))
    base_objs.append(make_box_u("MapLamp_Glow", (1.58, 0.025, 0.08), local_to_world_u((tx, 1.98, tz), tyaw, 0, 0, -0.05), rot_deg_u=(0, tyaw, 0), mat="Mat_BunkerLampEmissive"))
    for sx in (-0.68, 0.68):
        base_objs.append(make_cyl_u(f"MapLamp_Cord_{sx}", 0.012, 1.78, local_to_world_u((tx, 2.92, tz), tyaw, sx, 0, -0.05), axis='Y', mat="Mat_MetalDark"))

    # Side props resting on the right/left tabletop margins (outside the 1.92x1.08 map!)
    base_objs.append(make_cyl_u("MapMug", 0.042, 0.10, local_to_world_u((tx, table_h + 0.08, tz), tyaw, 1.03, 0.0, -0.44), axis='Y', mat="Mat_Plaster"))
    base_objs.append(make_box_u("MapClipboard", (0.20, 0.018, 0.28), local_to_world_u((tx, table_h - 0.02, tz), tyaw, -1.03, 0.02, 0.25), rot_deg_u=(tilt_deg, tyaw + 12, 0), mat="Mat_WoodWeathered", bevel=0.004))
    base_objs.append(make_box_u("MapPaperClip", (0.16, 0.006, 0.22), local_to_world_u((tx, table_h - 0.01, tz), tyaw, -1.03, 0.032, 0.25), rot_deg_u=(tilt_deg, tyaw + 12, 0), mat="Mat_Plaster"))
    base_objs.append(make_cyl_u("MapCompass", 0.045, 0.022, local_to_world_u((tx, table_h + 0.02, tz), tyaw, 1.03, 0.01, 0.18), axis='Y', mat="Mat_MetalDark"))
    join_group(base_objs, "Mod_MapTable_Base", (tx, 0.0, tz), parent=root_empty)

    # Dedicated UV-0..1 Physical Map Sheet (1.92m x 1.08m exact 16:9!)
    # Offset along table surface normal by +0.034m so zero z-fighting with slab
    rad_t = math.radians(tilt_deg)
    ny_off = math.cos(rad_t) * 0.036
    nz_off = math.sin(rad_t) * 0.036
    surf_pos = local_to_world_u((tx, table_h + ny_off, tz), tyaw, 0.0, 0.0, nz_off)
    map_sheet = make_box_u("Mod_MapTable_Surface", (map_w, 0.008, map_d), surf_pos, rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub_TacticalMapTable")
    apply_planar_uv_face_fit(map_sheet, flip_u=False, flip_v=False)
    map_sheet.parent = root_empty

    # Corner Anchors on the exact map surface for runtime 3D pin placement from sectors.json (mapX in [0..1], mapY in [0..1] top-down!)
    # Note: on the tilted tabletop, local X = -map_w/2 (West, mapX=0) .. +map_w/2 (East, mapX=1),
    # local Z = -map_d/2 (North/top edge, mapY=0) .. +map_d/2 (South/bottom edge, mapY=1)!
    def map_surface_point(u_norm: float, v_topdown: float, lift: float = 0.008):
        lx = (u_norm - 0.5) * map_w
        lz_flat = (v_topdown - 0.5) * map_d
        # Rotate (0, lift, lz_flat) around local X by +tilt_deg:
        # Unity +X pitch tilts +Z downward (-Y) and -Z upward (+Y)
        ly = -lz_flat * math.sin(rad_t) + lift * math.cos(rad_t)
        lz = lz_flat * math.cos(rad_t) + lift * math.sin(rad_t)
        return local_to_world_u(surf_pos, tyaw, lx, ly, lz)

    make_empty_u("Anchor_Map_TL", map_surface_point(0.0, 0.0), (tilt_deg, tyaw, 0), parent=root_empty)
    make_empty_u("Anchor_Map_TR", map_surface_point(1.0, 0.0), (tilt_deg, tyaw, 0), parent=root_empty)
    make_empty_u("Anchor_Map_BL", map_surface_point(0.0, 1.0), (tilt_deg, tyaw, 0), parent=root_empty)
    make_empty_u("Anchor_Map_BR", map_surface_point(1.0, 1.0), (tilt_deg, tyaw, 0), parent=root_empty)


# ---------------------------------------------------------------------------
# 3. GUNSMITH WORKBENCH (CRAFTING & BUNKER — East Wall X=+4.82, Z=-0.25)
# ---------------------------------------------------------------------------

def build_workbench_modules(root_empty):
    wx, wz = HALL_X_MAX - 0.62, -0.25  # +4.98
    bench_l = 3.00
    bench_d = 0.90
    bench_h = 0.92

    # --- LEVEL 1 (Always visible at St. 1+) ---
    lv1 = []
    for sz in (-bench_l * 0.5 + 0.12, 0.0, bench_l * 0.5 - 0.12):
        for sx in (-bench_d * 0.5 + 0.08, bench_d * 0.5 - 0.08):
            lv1.append(make_box_u(f"BenchLeg_{sz}_{sx}", (0.065, bench_h - 0.06, 0.065), (wx + sx, (bench_h - 0.06) * 0.5, wz + sz), mat="Mat_MetalDark"))
    lv1.append(make_box_u("BenchLowerShelf", (bench_d - 0.08, 0.045, bench_l - 0.12), (wx, 0.24, wz), mat="Mat_MetalDark", bevel=0.008))
    lv1.append(make_box_u("BenchTop", (bench_d + 0.04, 0.08, bench_l + 0.04), (wx, bench_h, wz), mat="Mat_BunkerWorkbench", bevel=0.015, uv_scale=0.65))
    lv1.append(make_box_u("BenchEdgeTrim", (0.04, 0.084, bench_l + 0.05), (wx - bench_d * 0.5 - 0.02, bench_h, wz), mat="Mat_MetalDark"))
    lv1.append(make_box_u("GunsmithMat", (0.56, 0.014, 1.12), (wx - 0.08, bench_h + 0.047, wz + 0.05), mat="Mat_RubberDark", bevel=0.004))

    # Red 4-Drawer Tool Cabinet tucked under south end
    lv1.append(make_box_u("ToolCabBody", (0.72, 0.62, 0.68), (wx - 0.02, 0.56, wz - 0.96), mat="Mat_WeaponAccentRed", bevel=0.015))
    for d in range(4):
        dy = 0.34 + d * 0.145
        lv1.append(make_box_u(f"ToolDrawer_{d}", (0.04, 0.115, 0.60), (wx - 0.39, dy, wz - 0.96), mat="Mat_WeaponAccentRed", bevel=0.008))
        lv1.append(make_box_u(f"ToolHandle_{d}", (0.03, 0.024, 0.28), (wx - 0.42, dy + 0.02, wz - 0.96), mat="Mat_MetalDark"))

    # Heavy Bench Vise (Schraubstock)
    vx, vy, vz = wx - 0.35, bench_h + 0.11, wz - 0.46
    lv1.append(make_box_u("ViseBase", (0.20, 0.10, 0.16), (vx, vy - 0.03, vz), mat="Mat_MetalDark", bevel=0.012))
    lv1.append(make_box_u("ViseJawF", (0.07, 0.14, 0.16), (vx + 0.05, vy + 0.05, vz), mat="Mat_MetalDark", bevel=0.01))
    lv1.append(make_box_u("ViseJawM", (0.07, 0.14, 0.16), (vx - 0.08, vy + 0.05, vz), mat="Mat_MetalDark", bevel=0.01))
    lv1.append(make_cyl_u("ViseScrew", 0.016, 0.28, (vx - 0.16, vy + 0.02, vz), axis='X', mat="Mat_MetalDark"))
    lv1.append(make_cyl_u("ViseHandle", 0.011, 0.26, (vx - 0.26, vy + 0.02, vz), axis='Z', mat="Mat_MetalDark"))

    # Wall-Mounted Tool Pegboard + Hanging Tools
    px = HALL_X_MAX - 0.08
    lv1.append(make_box_u("PegBacking", (0.05, 1.04, 2.74), (px, 1.66, wz), mat="Mat_MetalDark", bevel=0.01))
    lv1.append(make_box_u("PegInner", (0.03, 0.92, 2.62), (px - 0.025, 1.66, wz), mat="Mat_RubberDark"))
    lv1.append(make_box_u("UpperShelf", (0.36, 0.05, 2.76), (HALL_X_MAX - 0.25, 2.26, wz), mat="Mat_MetalDark", bevel=0.01))
    for i, bo in enumerate((-1.05, -0.52, 0.0, 0.52, 1.05)):
        lv1.append(make_box_u(f"PartsBin_{i}", (0.26, 0.18, 0.30), (HALL_X_MAX - 0.26, 2.38, wz + bo), mat=("Mat_QuarantineYellow" if i % 2 == 0 else "Mat_MetalDark"), bevel=0.01))
    # Wrenches, Hammer, Saw, Screwdrivers on Pegboard
    for idx, (zo, wlen) in enumerate([(-0.92, 0.42), (-0.78, 0.35), (-0.65, 0.28)]):
        lv1.append(make_box_u(f"PegWrench_{idx}", (0.02, wlen, 0.032), (px - 0.06, 1.66, wz + zo), mat="Mat_Trim_Zinc"))
    lv1.append(make_box_u("PegHammerH", (0.026, 0.36, 0.034), (px - 0.06, 1.58, wz - 0.44), mat="Mat_WoodWeathered"))
    lv1.append(make_box_u("PegHammerHead", (0.04, 0.055, 0.15), (px - 0.06, 1.78, wz - 0.44), mat="Mat_MetalDark", bevel=0.006))
    for s in range(4):
        lv1.append(make_box_u(f"PegDriver_{s}", (0.02, 0.24, 0.024), (px - 0.06, 1.56, wz + 0.65 + s * 0.09), mat="Mat_Trim_Zinc"))
        lv1.append(make_box_u(f"PegDriverG_{s}", (0.028, 0.10, 0.034), (px - 0.06, 1.70, wz + 0.65 + s * 0.09), mat="Mat_WeaponAccentRed"))

    # Articulated Gooseneck Worklamp (Schwanenhals-Lampe) directly illuminating Gunsmith Mat!
    lx, lz_p = wx + 0.22, wz + 0.86
    lv1.append(make_cyl_u("WorkLampBase", 0.09, 0.045, (lx, bench_h + 0.06, lz_p), axis='Y', mat="Mat_MetalDark"))
    lv1.append(make_cyl_u("WorkLampArm1", 0.015, 0.50, (lx - 0.08, bench_h + 0.29, lz_p - 0.08), axis='Y', rot_deg_u=(-20, 0, -22), mat="Mat_MetalDark"))
    lv1.append(make_cyl_u("WorkLampArm2", 0.015, 0.48, (lx - 0.24, bench_h + 0.58, lz_p - 0.28), axis='Y', rot_deg_u=(48, 0, -42), mat="Mat_MetalDark"))
    lv1.append(make_cyl_u("WorkLampShade", 0.14, 0.16, (lx - 0.36, bench_h + 0.64, lz_p - 0.44), axis='Y', r_top=0.055, rot_deg_u=(24, 0, -26), mat="Mat_MetalDark"))
    lv1.append(make_cyl_u("WorkLampBulb", 0.058, 0.06, (lx - 0.38, bench_h + 0.58, lz_p - 0.46), axis='Y', rot_deg_u=(24, 0, -26), mat="Mat_BunkerLampEmissive"))

    # Basic tabletop props + under-bench crates
    lv1.append(make_box_u("AmmoCan_1", (0.20, 0.22, 0.34), (wx + 0.14, bench_h + 0.15, wz + 0.92), rot_deg_u=(0, 14, 0), mat="Mat_SurvivorJacket", bevel=0.012))
    lv1.append(make_cyl_u("OilBottle", 0.045, 0.16, (wx + 0.16, bench_h + 0.12, wz - 0.62), axis='Y', mat="Mat_QuarantineYellow"))
    lv1.append(make_box_u("UnderCrate_1", (0.64, 0.44, 0.80), (wx - 0.02, 0.48, wz + 0.85), rot_deg_u=(0, 4, 0), mat="Mat_WoodWeathered", bevel=0.015))
    lv1.append(make_box_u("UnderCrate_2", (0.58, 0.36, 0.72), (wx - 0.04, 0.44, wz + 0.02), rot_deg_u=(0, -3, 0), mat="Mat_MetalDark", bevel=0.02))
    join_group(lv1, "Mod_Workbench_Lv1", (wx, 0.0, wz), parent=root_empty)

    # Hero Weapon Showcase Anchor right on the rubber gunsmith mat!
    make_empty_u("Anchor_Workbench_HeroWeapon", (wx - 0.10, bench_h + 0.085, wz - 0.10), (0.0, 0.0, 0.0), parent=root_empty)

    # --- LEVEL 2 UPGRADE (Ammo Reloading Press + Electronics Soldering Station + Brass Trays) ---
    lv2 = []
    # Heavy Cast-Iron Ammo Reloading Press (Munitionspresse) bolted at north-front corner
    px_p, pz_p = wx - 0.30, wz + 1.02
    lv2.append(make_box_u("ReloadPress_Base", (0.18, 0.06, 0.16), (px_p, bench_h + 0.07, pz_p), mat="Mat_WeaponAccentRed", bevel=0.008))
    lv2.append(make_box_u("ReloadPress_Frame", (0.06, 0.38, 0.12), (px_p + 0.06, bench_h + 0.26, pz_p), mat="Mat_WeaponAccentRed", bevel=0.01))
    lv2.append(make_box_u("ReloadPress_Head", (0.18, 0.07, 0.12), (px_p, bench_h + 0.43, pz_p), mat="Mat_WeaponAccentRed", bevel=0.008))
    lv2.append(make_cyl_u("ReloadPress_Ram", 0.022, 0.28, (px_p - 0.03, bench_h + 0.24, pz_p), axis='Y', mat="Mat_Trim_Zinc"))
    lv2.append(make_cyl_u("ReloadPress_Lever", 0.014, 0.44, (px_p - 0.18, bench_h + 0.22, pz_p + 0.06), axis='Y', rot_deg_u=(0, 0, -48), mat="Mat_MetalDark"))
    lv2.append(make_cyl_u("ReloadPress_Knob", 0.032, 0.06, (px_p - 0.34, bench_h + 0.36, pz_p + 0.06), axis='Y', mat="Mat_RubberDark"))
    # Electronics / Soldering Station on south-rear of bench
    lv2.append(make_box_u("SolderUnit", (0.24, 0.14, 0.28), (wx + 0.16, bench_h + 0.11, wz - 0.98), rot_deg_u=(0, -10, 0), mat="Mat_Furn_SteelGrey", bevel=0.01))
    lv2.append(make_box_u("SolderScreen", (0.02, 0.06, 0.12), (wx + 0.03, bench_h + 0.13, wz - 0.98), rot_deg_u=(0, -10, 0), mat="Mat_AmberEmissive"))
    lv2.append(make_box_u("BrassTray", (0.18, 0.04, 0.26), (wx + 0.14, bench_h + 0.06, wz + 0.62), mat="Mat_QuarantineYellow", bevel=0.005))
    join_group(lv2, "Mod_Workbench_Lv2", (wx, 0.0, wz), parent=root_empty)

    # --- LEVEL 3 UPGRADE (Precision Drill Press + Blueprint Schematic Poster + Twin Task Bar) ---
    lv3 = []
    # Benchtop Precision Drill Press (Säulenbohrmaschine) on south-back corner
    dx_d, dz_d = wx + 0.05, wz - 1.24
    lv3.append(make_box_u("Drill_Base", (0.28, 0.05, 0.34), (dx_d, bench_h + 0.065, dz_d), mat="Mat_MetalDark", bevel=0.008))
    lv3.append(make_cyl_u("Drill_Column", 0.035, 0.72, (dx_d + 0.08, bench_h + 0.44, dz_d), axis='Y', mat="Mat_Trim_Zinc"))
    lv3.append(make_box_u("Drill_Table", (0.20, 0.03, 0.22), (dx_d - 0.04, bench_h + 0.38, dz_d), mat="Mat_MetalDark", bevel=0.005))
    lv3.append(make_box_u("Drill_Head", (0.34, 0.18, 0.22), (dx_d - 0.02, bench_h + 0.78, dz_d), mat="Mat_SurvivorJacket", bevel=0.015))
    lv3.append(make_cyl_u("Drill_Chuck", 0.028, 0.14, (dx_d - 0.10, bench_h + 0.64, dz_d), axis='Y', mat="Mat_Trim_Zinc"))
    # Diegetic Gunsmith Blueprint Schematic Poster mounted cleanly between concrete pilasters (Z = +0.68)!
    bp = make_box_u("Workbench_BlueprintPoster", (0.025, 0.62, 1.12), (px - 0.055, 1.68, wz + 0.92), mat="Mat_Hub_WorkbenchBlueprint")
    apply_planar_uv_face_fit(bp)
    lv3.append(bp)
    # Upgraded Twin Overhead LED Task Lightbar under upper shelf
    lv3.append(make_box_u("BenchLedHousing", (0.12, 0.05, 2.20), (HALL_X_MAX - 0.28, 2.20, wz), mat="Mat_MetalDark"))
    lv3.append(make_box_u("BenchLedTube", (0.07, 0.02, 2.08), (HALL_X_MAX - 0.28, 2.17, wz), mat="Mat_BunkerLampEmissive"))
    join_group(lv3, "Mod_Workbench_Lv3", (wx, 0.0, wz), parent=root_empty)


# ---------------------------------------------------------------------------
# 4. MEDBAY & QUARANTINE STATION (West-North X=-4.95, Z=+2.00)
# ---------------------------------------------------------------------------

def build_medbay_modules(root_empty):
    mx, mz = HALL_X_MIN + 0.52, 2.05  # -5.08

    # --- LEVEL 1 ---
    lv1 = []
    lv1.append(make_box_u("MedTableTop", (0.72, 0.06, 1.56), (mx, 0.90, mz), mat="Mat_MetalDark", bevel=0.01))
    lv1.append(make_box_u("MedTableShelf", (0.66, 0.04, 1.48), (mx, 0.28, mz), mat="Mat_MetalDark"))
    for sx in (-0.31, 0.31):
        for sz in (-0.72, 0.72):
            lv1.append(make_box_u(f"MedLeg_{sx}_{sz}", (0.05, 0.88, 0.05), (mx + sx, 0.44, mz + sz), mat="Mat_MetalDark"))
    for idx, (zo, rot) in enumerate([(-0.36, 10), (0.24, -6)]):
        lv1.append(make_box_u(f"MedBox_{idx}", (0.42, 0.24, 0.34), (mx + 0.04, 1.05, mz + zo), rot_deg_u=(0, rot, 0), mat="Mat_Plaster", bevel=0.02))
        lv1.append(make_box_u(f"MedCrossV_{idx}", (0.02, 0.14, 0.055), (mx + 0.26, 1.05, mz + zo), rot_deg_u=(0, rot, 0), mat="Mat_EmissiveRedCross"))
        lv1.append(make_box_u(f"MedCrossH_{idx}", (0.02, 0.055, 0.14), (mx + 0.26, 1.05, mz + zo), rot_deg_u=(0, rot, 0), mat="Mat_EmissiveRedCross"))
    # Wall-mounted Illuminated Quarantine Medical Cabinet
    lv1.append(make_box_u("MedCabBody", (0.36, 0.82, 1.24), (HALL_X_MIN + 0.24, 1.88, mz), mat="Mat_Plaster", bevel=0.02))
    lv1.append(make_box_u("MedCabGlass", (0.04, 0.64, 0.54), (HALL_X_MIN + 0.43, 1.88, mz - 0.26), mat="Mat_WindowDark"))
    lv1.append(make_box_u("MedCabCrossV", (0.04, 0.38, 0.12), (HALL_X_MIN + 0.44, 1.88, mz + 0.26), mat="Mat_EmissiveRedCross"))
    lv1.append(make_box_u("MedCabCrossH", (0.04, 0.12, 0.38), (HALL_X_MIN + 0.44, 1.88, mz + 0.26), mat="Mat_EmissiveRedCross"))
    # Biohazard Waste Drum
    lv1.append(make_cyl_u("BioBarrel", 0.22, 0.64, (HALL_X_MIN + 0.62, 0.32, mz - 1.02), axis='Y', mat="Mat_QuarantineYellow"))
    lv1.append(make_cyl_u("BioBarrelLid", 0.24, 0.05, (HALL_X_MIN + 0.62, 0.65, mz - 1.02), axis='Y', mat="Mat_MetalDark"))
    join_group(lv1, "Mod_Medbay_Lv1", (mx, 0.0, mz), parent=root_empty)

    # --- LEVEL 2 (Clinical Exam Cot + IV Drip Stand + Overhead Sterile Hood) ---
    lv2 = []
    cx, cz = HALL_X_MIN + 1.55, mz + 0.35
    lv2.append(make_box_u("ExamCot_Frame", (0.78, 0.07, 1.82), (cx, 0.68, cz), mat="Mat_Trim_Zinc", bevel=0.01))
    lv2.append(make_box_u("ExamCot_Pad", (0.74, 0.11, 1.76), (cx, 0.77, cz), mat="Mat_Furn_SteelGrey", bevel=0.03))
    lv2.append(make_box_u("ExamCot_Pillow", (0.58, 0.09, 0.34), (cx, 0.86, cz + 0.62), mat="Mat_Plaster", bevel=0.025))
    for sx in (-0.34, 0.34):
        for sz in (-0.82, 0.82):
            lv2.append(make_cyl_u(f"ExamCot_Leg_{sx}_{sz}", 0.024, 0.66, (cx + sx, 0.33, cz + sz), axis='Y', mat="Mat_Trim_Zinc"))
    # IV Drip Stand beside cot
    ivx, ivz = cx - 0.54, cz + 0.68
    lv2.append(make_cyl_u("IvBase", 0.20, 0.04, (ivx, 0.02, ivz), axis='Y', mat="Mat_MetalDark"))
    lv2.append(make_cyl_u("IvPole", 0.016, 1.92, (ivx, 0.98, ivz), axis='Y', mat="Mat_Trim_Zinc"))
    lv2.append(make_box_u("IvBar", (0.34, 0.02, 0.02), (ivx, 1.92, ivz), mat="Mat_Trim_Zinc"))
    lv2.append(make_box_u("IvBag", (0.09, 0.20, 0.04), (ivx + 0.12, 1.74, ivz), mat="Mat_TritiumSight", bevel=0.01))
    # Overhead Clinical Light Hood
    lv2.append(make_box_u("MedHood", (0.48, 0.08, 1.44), (HALL_X_MIN + 1.05, 2.74, mz + 0.15), mat="Mat_Plaster", bevel=0.015))
    lv2.append(make_box_u("MedHoodTube", (0.32, 0.03, 1.32), (HALL_X_MIN + 1.05, 2.69, mz + 0.15), mat="Mat_BunkerLampEmissive"))
    join_group(lv2, "Mod_Medbay_Lv2", (mx, 0.0, mz), parent=root_empty)

    # --- LEVEL 3 (Antivirus Synthesis Lab: Centrifuge, Illuminated Ampoule Array, Diagnostic Monitor) ---
    lv3 = []
    lv3.append(make_cyl_u("LabCentrifuge", 0.19, 0.22, (mx + 0.05, 1.04, mz + 0.56), axis='Y', mat="Mat_Plaster"))
    lv3.append(make_cyl_u("LabCentrifugeLid", 0.17, 0.04, (mx + 0.05, 1.16, mz + 0.56), axis='Y', mat="Mat_MetalDark"))
    # Glowing Antidote Vial Array
    lv3.append(make_box_u("VialRack", (0.18, 0.05, 0.34), (mx + 0.16, 0.955, mz - 0.04), mat="Mat_MetalDark"))
    for v in range(5):
        vmat = "Mat_TritiumSight" if v % 2 == 0 else "Mat_AmberEmissive"
        lv3.append(make_cyl_u(f"AntidoteVial_{v}", 0.020, 0.13, (mx + 0.16, 1.04, mz - 0.16 + v * 0.06), axis='Y', mat=vmat))
    # Wall-mounted Clinical Diagnostic Monitor (T_Bunker_MedMonitor.png)
    lv3.append(make_box_u("MedMon_Case", (0.12, 0.52, 0.64), (HALL_X_MIN + 0.14, 1.62, mz + 1.10), rot_deg_u=(0, 14, 0), mat="Mat_MetalDark", bevel=0.015))
    mon = make_box_u("MedMon_Screen", (0.02, 0.44, 0.56), (HALL_X_MIN + 0.21, 1.62, mz + 1.10), rot_deg_u=(0, 14, 0), mat="Mat_Hub_MedMonitor")
    apply_planar_uv_face_fit(mon)
    lv3.append(mon)
    join_group(lv3, "Mod_Medbay_Lv3", (mx, 0.0, mz), parent=root_empty)

    # Quarantine Infection Alarm Beacon (always mounted above Medbay; material/light toggled when infected!)
    beacon = [
        make_box_u("MedBeacon_Base", (0.14, 0.18, 0.30), (HALL_X_MIN + 0.10, 2.54, mz), mat="Mat_MetalDark", bevel=0.02),
        make_box_u("MedBeacon_Lens", (0.16, 0.11, 0.22), (HALL_X_MIN + 0.13, 2.54, mz), mat="Mat_EmissiveRedCross", bevel=0.02),
    ]
    join_group(beacon, "Mod_Medbay_AlarmBeacon", (HALL_X_MIN + 0.12, 2.54, mz), parent=root_empty)


# ---------------------------------------------------------------------------
# 5. GARAGE BAY MODULES (Roll-Up Shutter + St. 1–3 + SUV Expedition Upgrade Kit!)
# ---------------------------------------------------------------------------

def build_garage_modules(root_empty):
    gar_cx = (GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5  # +2.95
    shutter_w = GAR_OPEN_X_MAX - GAR_OPEN_X_MIN - 0.10  # 3.50

    # Animated Corrugated Steel Roll-Up Shutter (pivot at top lintel Y = GAR_OPEN_H so runtime can slide/scale up cleanly!)
    shutter = []
    slats = 16
    slat_h = GAR_OPEN_H / slats
    for i in range(slats):
        sy = (i + 0.5) * slat_h
        shutter.append(make_box_u(f"ShutterSlat_{i}", (shutter_w, slat_h - 0.012, 0.065), (gar_cx, sy, HALL_Z_MAX + 0.18), mat="Mat_CorrugatedMetal", bevel=0.008))
    shutter.append(make_box_u("ShutterBottomBar", (shutter_w, 0.10, 0.09), (gar_cx, 0.05, HALL_Z_MAX + 0.18), mat="Mat_QuarantineYellow"))
    shutter.append(make_box_u("ShutterHandle", (0.34, 0.04, 0.06), (gar_cx, 0.32, HALL_Z_MAX + 0.11), mat="Mat_MetalDark"))
    join_group(shutter, "Mod_Garage_Shutter", (gar_cx, GAR_OPEN_H, HALL_Z_MAX + 0.18), parent=root_empty)

    # Garage Status Beacon above Shutter
    gbeacon = [
        make_box_u("GarBeaconBase", (0.32, 0.16, 0.14), (gar_cx, GAR_OPEN_H + 0.46, HALL_Z_MAX - 0.06), mat="Mat_MetalDark", bevel=0.02),
        make_box_u("GarBeaconLens", (0.24, 0.10, 0.16), (gar_cx, GAR_OPEN_H + 0.46, HALL_Z_MAX - 0.09), mat="Mat_Hub_StatusLampIdle", bevel=0.015),
    ]
    join_group(gbeacon, "Mod_Garage_StatusBeacon", (gar_cx, GAR_OPEN_H + 0.46, HALL_Z_MAX - 0.08), parent=root_empty)

    # --- GARAGE LEVEL 1 (Service Bay Ready: Red Tool Trolley, Floor Jack, Jerrycans, Spare Tires) ---
    lv1 = []
    lv1.append(make_box_u("GarTrolley_Body", (0.82, 0.86, 0.48), (1.12, 0.48, 6.25), rot_deg_u=(0, 12, 0), mat="Mat_WeaponAccentRed", bevel=0.015))
    lv1.append(make_box_u("GarTrolley_Top", (0.86, 0.04, 0.52), (1.12, 0.92, 6.25), rot_deg_u=(0, 12, 0), mat="Mat_RubberDark"))
    for i in range(2):
        lv1.append(make_cyl_u(f"GarSpareTire_{i}", 0.36, 0.24, (4.88, 0.12 + i * 0.25, 6.05), axis='Y', mat="Mat_RubberDark"))
        lv1.append(make_cyl_u(f"GarSpareRim_{i}", 0.20, 0.26, (4.88, 0.12 + i * 0.25, 6.05), axis='Y', mat="Mat_Trim_Zinc"))
    lv1.append(make_box_u("GarFuelCan1", (0.20, 0.48, 0.36), (4.82, 0.24, 5.25), rot_deg_u=(0, -18, 0), mat="Mat_WeaponAccentRed", bevel=0.02))
    lv1.append(make_box_u("GarFuelCan2", (0.20, 0.48, 0.36), (4.96, 0.24, 5.60), rot_deg_u=(0, 8, 0), mat="Mat_SurvivorJacket", bevel=0.02))
    join_group(lv1, "Mod_Garage_Lv1", (gar_cx, 0.0, 7.35), parent=root_empty)

    # --- GARAGE LEVEL 2 (Heavy 2-Post Hydraulic Lift Columns + Welding Cart + Tire Rack) ---
    lv2 = []
    for sx in (1.35, 4.55):
        lv2.append(make_box_u(f"LiftPost_{sx}", (0.24, 3.15, 0.28), (sx, 1.575, 7.35), mat="Mat_QuarantineYellow", bevel=0.015))
        lv2.append(make_box_u(f"LiftBase_{sx}", (0.48, 0.06, 0.52), (sx, 0.03, 7.35), mat="Mat_MetalDark"))
        lv2.append(make_box_u(f"LiftCarriage_{sx}", (0.30, 0.52, 0.34), (sx, 0.64, 7.35), mat="Mat_MetalDark", bevel=0.01))
        arm_dir = 1.0 if sx < 3.0 else -1.0
        lv2.append(make_box_u(f"LiftArmF_{sx}", (0.78, 0.08, 0.10), (sx + arm_dir * 0.42, 0.18, 6.95), rot_deg_u=(0, arm_dir * -24, 0), mat="Mat_MetalDark"))
        lv2.append(make_box_u(f"LiftArmR_{sx}", (0.78, 0.08, 0.10), (sx + arm_dir * 0.42, 0.18, 7.75), rot_deg_u=(0, arm_dir * 24, 0), mat="Mat_MetalDark"))
    # Welding Cart & Gas Cylinder in back-west corner
    lv2.append(make_box_u("WeldCart", (0.58, 0.62, 0.44), (1.15, 0.35, 8.85), rot_deg_u=(0, 22, 0), mat="Mat_MetalDark", bevel=0.015))
    lv2.append(make_cyl_u("WeldTank", 0.12, 1.32, (0.98, 0.68, 9.15), axis='Y', mat="Mat_SurvivorJacket"))
    join_group(lv2, "Mod_Garage_Lv2", (gar_cx, 0.0, 7.35), parent=root_empty)

    # --- GARAGE LEVEL 3 (Overhead Gantry Hoist + Expedition Fuel Drums + Studio Floodlight Bar) ---
    lv3 = []
    lv3.append(make_box_u("GantryBeam", (3.65, 0.22, 0.24), (gar_cx, 3.18, 7.35), mat="Mat_QuarantineYellow", bevel=0.015))
    lv3.append(make_box_u("GantryTrolley", (0.42, 0.28, 0.32), (gar_cx, 2.94, 7.35), mat="Mat_MetalDark", bevel=0.015))
    lv3.append(make_cyl_u("GantryChain", 0.018, 0.56, (gar_cx, 2.54, 7.35), axis='Y', mat="Mat_Trim_Zinc"))
    # Twin Expedition 200L Fuel Drums on back wall
    for idx, dx in enumerate((1.75, 2.38)):
        lv3.append(make_cyl_u(f"FuelDrum_{idx}", 0.29, 0.90, (dx, 0.45, 9.55), axis='Y', mat=("Mat_SurvivorJacket" if idx == 0 else "Mat_WeaponAccentRed")))
        lv3.append(make_torus_u(f"DrumRib_{idx}", 0.30, 0.018, (dx, 0.62, 9.55), mat="Mat_MetalDark"))
    # Twin Garage Expedition Floodlight Bar mounted across back-top bay
    lv3.append(make_box_u("GarFloodBar", (2.60, 0.10, 0.14), (gar_cx, 2.86, 5.20), mat="Mat_MetalDark"))
    lv3.append(make_box_u("GarFloodGlow", (2.44, 0.04, 0.08), (gar_cx, 2.80, 5.20), mat="Mat_BunkerLampEmissive"))
    join_group(lv3, "Mod_Garage_Lv3", (gar_cx, 0.0, 7.35), parent=root_empty)

    # --- VEHICLE ANCHOR + CUSTOM ZIVILSCHUTZ EXPEDITION UPGRADE KIT (for Prop_Veh_SUV_V3: 1.92W x 4.52L x 1.72H) ---
    veh_pos = (2.95, 0.0, 7.28)
    veh_yaw = 192.0  # Facing South-South-West out through open garage shutter!
    make_empty_u("Anchor_Garage_Vehicle", veh_pos, (0.0, veh_yaw, 0.0), parent=root_empty)

    # Build the badass Zivilschutz Expedition Kit in local vehicle coordinates (front = +Z in Unity vehicle space, roof Y ≈ 1.72!)
    kit = []
    # 1) Heavy Welded Steel Front Bullbar & Winch Bumper (Z ≈ +2.24..+2.42)
    kit.append(make_box_u("Veh_WinchPlate", (1.46, 0.18, 0.22), local_to_world_u(veh_pos, veh_yaw, 0.0, 0.56, 2.30), rot_deg_u=(0, veh_yaw, 0), mat="Mat_MetalDark", bevel=0.015))
    kit.append(make_cyl_u("Veh_BullTopBar", 0.032, 1.38, local_to_world_u(veh_pos, veh_yaw, 0.0, 0.96, 2.36), axis='X', rot_deg_u=(0, veh_yaw, 0), mat="Mat_MetalDark"))
    kit.append(make_cyl_u("Veh_BullMidBar", 0.026, 1.24, local_to_world_u(veh_pos, veh_yaw, 0.0, 0.78, 2.38), axis='X', rot_deg_u=(0, veh_yaw, 0), mat="Mat_MetalDark"))
    for sx in (-0.42, 0.42):
        kit.append(make_box_u(f"Veh_BullUpright_{sx}", (0.055, 0.44, 0.08), local_to_world_u(veh_pos, veh_yaw, sx, 0.76, 2.34), rot_deg_u=(-8, veh_yaw, 0), mat="Mat_MetalDark", bevel=0.01))
    # Twin Round Auxiliary Amber Offroad Fog Lamps on Bullbar
    for sx in (-0.28, 0.28):
        kit.append(make_cyl_u(f"Veh_FogHouse_{sx}", 0.085, 0.09, local_to_world_u(veh_pos, veh_yaw, sx, 0.85, 2.40), axis='Z', rot_deg_u=(0, veh_yaw, 0), mat="Mat_MetalDark"))
        kit.append(make_cyl_u(f"Veh_FogLens_{sx}", 0.072, 0.02, local_to_world_u(veh_pos, veh_yaw, sx, 0.85, 2.45), axis='Z', rot_deg_u=(0, veh_yaw, 0), mat="Mat_AmberEmissive"))
    # Glowing Warm Main Headlight Overlays (aligned to Prop_Veh_SUV_V3 front fascia)
    for sx in (-0.68, 0.68):
        kit.append(make_box_u(f"Veh_HeadlightGlow_{sx}", (0.28, 0.11, 0.04), local_to_world_u(veh_pos, veh_yaw, sx, 0.88, 2.24), rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub_HeadlightWarm", bevel=0.01))
    # Quarantine Yellow Tow Shackles on Front Bumper
    for sx in (-0.54, 0.54):
        kit.append(make_torus_u(f"Veh_Shackle_{sx}", 0.045, 0.012, local_to_world_u(veh_pos, veh_yaw, sx, 0.50, 2.40), rot_deg_u=(0, veh_yaw, 90), mat="Mat_QuarantineYellow"))

    # 2) Full-Length Steel Roof Expedition Rack (Y ≈ 1.74..1.90)
    rack_y = 1.77
    for sx in (-0.64, 0.64):
        kit.append(make_box_u(f"Veh_RackRail_{sx}", (0.045, 0.045, 2.15), local_to_world_u(veh_pos, veh_yaw, sx, rack_y, -0.22), rot_deg_u=(0, veh_yaw, 0), mat="Mat_MetalDark", bevel=0.008))
        kit.append(make_box_u(f"Veh_RackTop_{sx}", (0.038, 0.038, 2.08), local_to_world_u(veh_pos, veh_yaw, sx, rack_y + 0.11, -0.22), rot_deg_u=(0, veh_yaw, 0), mat="Mat_MetalDark", bevel=0.006))
    for sz in (-1.24, -0.60, 0.04, 0.78):
        kit.append(make_box_u(f"Veh_RackCross_{sz}", (1.30, 0.036, 0.045), local_to_world_u(veh_pos, veh_yaw, 0.0, rack_y, sz), rot_deg_u=(0, veh_yaw, 0), mat="Mat_MetalDark"))
    # Front-Mounted Amber Civil-Defense Warning Lightbar on Roof Rack!
    kit.append(make_box_u("Veh_LightbarBase", (1.14, 0.06, 0.16), local_to_world_u(veh_pos, veh_yaw, 0.0, rack_y + 0.09, 0.80), rot_deg_u=(0, veh_yaw, 0), mat="Mat_MetalDark", bevel=0.01))
    kit.append(make_box_u("Veh_LightbarAmberL", (0.42, 0.075, 0.14), local_to_world_u(veh_pos, veh_yaw, -0.32, rack_y + 0.12, 0.80), rot_deg_u=(0, veh_yaw, 0), mat="Mat_AmberEmissive", bevel=0.015))
    kit.append(make_box_u("Veh_LightbarAmberR", (0.42, 0.075, 0.14), local_to_world_u(veh_pos, veh_yaw, 0.32, rack_y + 0.12, 0.80), rot_deg_u=(0, veh_yaw, 0), mat="Mat_AmberEmissive", bevel=0.015))
    kit.append(make_box_u("Veh_LightbarCenter", (0.20, 0.075, 0.14), local_to_world_u(veh_pos, veh_yaw, 0.0, rack_y + 0.12, 0.80), rot_deg_u=(0, veh_yaw, 0), mat="Mat_Plaster", bevel=0.01))

    # Expedition Gear loaded on Roof Rack: Olive Tactical Case, Red Fuel Jerrycan, Rolled Tarp & Spare Tire!
    kit.append(make_box_u("Veh_RoofCase", (0.58, 0.24, 0.78), local_to_world_u(veh_pos, veh_yaw, -0.28, rack_y + 0.14, -0.05), rot_deg_u=(0, veh_yaw + 3, 0), mat="Mat_SurvivorJacket", bevel=0.02))
    kit.append(make_box_u("Veh_RoofCaseStrap", (0.60, 0.25, 0.06), local_to_world_u(veh_pos, veh_yaw, -0.28, rack_y + 0.14, -0.05), rot_deg_u=(0, veh_yaw + 3, 0), mat="Mat_QuarantineYellow"))
    kit.append(make_box_u("Veh_RoofJerry", (0.36, 0.18, 0.48), local_to_world_u(veh_pos, veh_yaw, 0.32, rack_y + 0.11, 0.12), rot_deg_u=(0, veh_yaw - 4, 0), mat="Mat_WeaponAccentRed", bevel=0.02))
    kit.append(make_cyl_u("Veh_RoofSpare", 0.35, 0.22, local_to_world_u(veh_pos, veh_yaw, 0.12, rack_y + 0.12, -0.78), axis='Y', mat="Mat_RubberDark"))
    kit.append(make_cyl_u("Veh_RoofSpareRim", 0.19, 0.24, local_to_world_u(veh_pos, veh_yaw, 0.12, rack_y + 0.12, -0.78), axis='Y', mat="Mat_Trim_Zinc"))

    # Long Whip Radio Antenna mounted on rear-right corner of rack
    kit.append(make_cyl_u("Veh_WhipAntenna", 0.008, 1.15, local_to_world_u(veh_pos, veh_yaw, 0.62, rack_y + 0.56, -1.16), axis='Y', rot_deg_u=(-8, veh_yaw, -6), mat="Mat_MetalDark"))

    join_group(kit, "Mod_Garage_VehicleKit", veh_pos, parent=root_empty)


# ---------------------------------------------------------------------------
# 6. SHORTWAVE RADIO & TRADER STATION (HÄNDLER — South-East X=+4.15, Z=-3.95)
# ---------------------------------------------------------------------------

def build_radio_trader_station(root_empty):
    # Positioned in South-East alcove facing North-West into hall (rotY = -42° -> front +Z faces NW!)
    rx, rz, ryaw = 4.18, -3.98, -42.0
    desk_h = 0.84

    desk = []
    # Heavy steel communications console desk
    desk.append(make_box_u("RadioDesk_Top", (1.88, 0.06, 0.86), local_to_world_u((rx, 0, rz), ryaw, 0, desk_h, 0), rot_deg_u=(0, ryaw, 0), mat="Mat_BunkerWorkbench", bevel=0.012))
    for sx in (-0.86, 0.86):
        for sz in (-0.36, 0.36):
            desk.append(make_box_u(f"RadioLeg_{sx}_{sz}", (0.055, desk_h - 0.04, 0.055), local_to_world_u((rx, 0, rz), ryaw, sx, (desk_h - 0.04) * 0.5, sz), rot_deg_u=(0, ryaw, 0), mat="Mat_MetalDark"))
    desk.append(make_box_u("RadioDesk_Pedestal", (0.50, 0.68, 0.72), local_to_world_u((rx, 0, rz), ryaw, -0.58, 0.42, -0.02), rot_deg_u=(0, ryaw, 0), mat="Mat_Furn_SteelGrey", bevel=0.012))

    # Shortwave Radio Transceiver Chassis (center-left of desk)
    desk.append(make_box_u("Radio_Chassis", (0.76, 0.38, 0.42), local_to_world_u((rx, 0, rz), ryaw, -0.10, desk_h + 0.22, -0.10), rot_deg_u=(0, ryaw, 0), mat="Mat_MetalDark", bevel=0.018))
    desk.append(make_box_u("Radio_TopAmp", (0.64, 0.16, 0.34), local_to_world_u((rx, 0, rz), ryaw, -0.10, desk_h + 0.48, -0.14), rot_deg_u=(0, ryaw, 0), mat="Mat_Furn_SteelGrey", bevel=0.012))
    # Backlit Frequency Scale Faceplate (UV-mapped with T_Bunker_RadioDial.png!)
    dial = make_box_u("Radio_DialFace", (0.68, 0.24, 0.025), local_to_world_u((rx, 0, rz), ryaw, -0.10, desk_h + 0.24, 0.115), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub_RadioDial")
    apply_planar_uv_face_fit(dial)
    desk.append(dial)
    # Rotary Tuning Knobs + Toggle Switches along lower bezel
    for kx in (-0.36, -0.22, 0.14, 0.28):
        desk.append(make_cyl_u(f"Radio_Knob_{kx}", 0.032, 0.045, local_to_world_u((rx, 0, rz), ryaw, kx, desk_h + 0.09, 0.13), axis='Z', rot_deg_u=(0, ryaw, 0), mat="Mat_RubberDark"))
    # Telescopic Antenna + Gooseneck Desk Microphone + Headphones on side hook
    desk.append(make_cyl_u("Radio_AntBase", 0.024, 0.08, local_to_world_u((rx, 0, rz), ryaw, -0.36, desk_h + 0.58, -0.22), axis='Y', mat="Mat_MetalDark"))
    desk.append(make_cyl_u("Radio_AntWhip", 0.008, 1.05, local_to_world_u((rx, 0, rz), ryaw, -0.36, desk_h + 1.12, -0.22), axis='Y', rot_deg_u=(6, ryaw, 4), mat="Mat_Trim_Zinc"))
    # Gooseneck Microphone on right front of desk
    desk.append(make_cyl_u("MicBase", 0.065, 0.03, local_to_world_u((rx, 0, rz), ryaw, 0.46, desk_h + 0.045, 0.16), axis='Y', mat="Mat_MetalDark"))
    desk.append(make_cyl_u("MicStem", 0.010, 0.30, local_to_world_u((rx, 0, rz), ryaw, 0.44, desk_h + 0.19, 0.18), axis='Y', rot_deg_u=(16, ryaw, -10), mat="Mat_MetalDark"))
    desk.append(make_cyl_u("MicHead", 0.028, 0.075, local_to_world_u((rx, 0, rz), ryaw, 0.40, desk_h + 0.34, 0.22), axis='Z', rot_deg_u=(20, ryaw, 0), mat="Mat_RubberDark"))
    # Vintage Studio Headphones resting on right side of desk
    desk.append(make_torus_u("HeadphoneBand", 0.10, 0.012, local_to_world_u((rx, 0, rz), ryaw, 0.68, desk_h + 0.12, 0.06), rot_deg_u=(76, ryaw + 20, 0), mat="Mat_MetalDark"))
    desk.append(make_cyl_u("HeadphoneCupL", 0.045, 0.04, local_to_world_u((rx, 0, rz), ryaw, 0.60, desk_h + 0.07, 0.04), axis='X', rot_deg_u=(0, ryaw + 20, 0), mat="Mat_RubberDark"))
    desk.append(make_cyl_u("HeadphoneCupR", 0.045, 0.04, local_to_world_u((rx, 0, rz), ryaw, 0.76, desk_h + 0.07, 0.08), axis='X', rot_deg_u=(0, ryaw + 20, 0), mat="Mat_RubberDark"))

    # Wire/Cork Trader Contact Board rising behind the radio desk (holds the 3 physical Trader Portraits!)
    desk.append(make_box_u("TraderBoard_Back", (1.68, 0.84, 0.06), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 0.88, -0.38), rot_deg_u=(0, ryaw, 0), mat="Mat_WoodWeathered", bevel=0.015))
    desk.append(make_box_u("TraderBoard_Inner", (1.58, 0.74, 0.03), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 0.88, -0.345), rot_deg_u=(0, ryaw, 0), mat="Mat_RubberDark"))
    for sx in (-0.78, 0.78):
        desk.append(make_box_u(f"TraderBoard_Post_{sx}", (0.05, 1.32, 0.05), local_to_world_u((rx, 0, rz), ryaw, 0.04 + sx, desk_h + 0.66, -0.40), rot_deg_u=(0, ryaw, 0), mat="Mat_MetalDark"))

    # Small warm clip-lamp on top of Trader Board
    desk.append(make_box_u("RadioBoardLamp", (0.48, 0.05, 0.14), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 1.34, -0.26), rot_deg_u=(20, ryaw, 0), mat="Mat_MetalDark"))
    desk.append(make_box_u("RadioBoardGlow", (0.42, 0.02, 0.08), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 1.31, -0.26), rot_deg_u=(20, ryaw, 0), mat="Mat_BunkerLampEmissive"))
    join_group(desk, "Mod_Radio_Desk", (rx, 0.0, rz), parent=root_empty)

    # Movable Glowing Frequency Needle (child pivoted at center of Radio_DialFace so runtime slides it along local X!)
    needle_pos = local_to_world_u((rx, 0, rz), ryaw, -0.10, desk_h + 0.24, 0.132)
    needle = [make_box_u("RadioNeedleBar", (0.016, 0.21, 0.014), needle_pos, rot_deg_u=(0, ryaw, 0), mat="Mat_EmissiveRedCross")]
    join_group(needle, "Mod_Radio_Needle", needle_pos, parent=root_empty)

    # Dynamic Faction Status LED Bar (color shifts live between Mara / Tarek / Hagen!)
    led_pos = local_to_world_u((rx, 0, rz), ryaw, -0.10, desk_h + 0.48, 0.04)
    led = [make_box_u("RadioStatusLedMesh", (0.46, 0.045, 0.025), led_pos, rot_deg_u=(0, ryaw, 0), mat="Mat_TritiumSight")]
    join_group(led, "Mod_Radio_StatusLed", led_pos, parent=root_empty)

    # 3 Physical Pinned Trader Portrait Plaques (Medic / Tech / Quartermaster) — each a clean UV-0..1 quad!
    portrait_specs = [
        ("Mod_Radio_Portrait_Medic",         -0.48, "Mat_Hub_TraderMedic",         "Mat_TritiumSight",      3.0),
        ("Mod_Radio_Portrait_Tech",           0.04, "Mat_Hub_TraderTech",          "Mat_AmberEmissive",    -2.0),
        ("Mod_Radio_Portrait_Quartermaster",  0.56, "Mat_Hub_TraderQuartermaster", "Mat_EmissiveRedCross",  2.5),
    ]
    for pname, px_off, pmat, pin_mat, tilt_z in portrait_specs:
        ppos = local_to_world_u((rx, 0, rz), ryaw, px_off, desk_h + 0.89, -0.322)
        p_objs = []
        p_objs.append(make_box_u(f"{pname}_Backing", (0.42, 0.50, 0.014), ppos, rot_deg_u=(0, ryaw, tilt_z), mat="Mat_Plaster"))
        photo = make_box_u(f"{pname}_Photo", (0.37, 0.42, 0.016), local_to_world_u((rx, 0, rz), ryaw, px_off, desk_h + 0.90, -0.313), rot_deg_u=(0, ryaw, tilt_z), mat=pmat)
        apply_planar_uv_face_fit(photo)
        p_objs.append(photo)
        p_objs.append(make_cyl_u(f"{pname}_Pin", 0.018, 0.03, local_to_world_u((rx, 0, rz), ryaw, px_off, desk_h + 1.12, -0.305), axis='Z', rot_deg_u=(0, ryaw, 0), mat=pin_mat))
        join_group(p_objs, pname, ppos, parent=root_empty)


# ---------------------------------------------------------------------------
# 7. CREW QUARTERS, DYNAMIC SUPPLY RACK & 5 SPECIALIST GEAR BAYS (South-West)
# ---------------------------------------------------------------------------

def build_crew_quarters_modules(root_empty):
    # Heavy Steel 4-Tier Supply Pantry Rack along South-West wall (X = -4.20, Z = -5.12)
    sx_r, sz_r = -4.15, HALL_Z_MIN + 0.46  # -5.14
    rack = []
    rw, rd, rh = 1.84, 0.56, 2.08
    for px in (-rw * 0.5 + 0.04, rw * 0.5 - 0.04):
        for pz in (-rd * 0.5 + 0.04, rd * 0.5 - 0.04):
            rack.append(make_box_u(f"CrewRackPost_{px}_{pz}", (0.05, rh, 0.05), (sx_r + px, rh * 0.5, sz_r + pz), mat="Mat_MetalDark"))
    for sy in (0.18, 0.72, 1.26, 1.80):
        rack.append(make_box_u(f"CrewRackShelf_{sy}", (rw - 0.04, 0.04, rd - 0.04), (sx_r, sy, sz_r), mat="Mat_WoodWeathered", bevel=0.006))
    # Duty Roster Clipboard & Warm Mess-Hall Wall Lantern above rack
    rack.append(make_box_u("CrewDutyBoard", (0.64, 0.48, 0.03), (sx_r + 1.38, 1.62, HALL_Z_MIN + 0.04), mat="Mat_WoodWeathered", bevel=0.008))
    rack.append(make_box_u("CrewDutyPaper", (0.54, 0.38, 0.035), (sx_r + 1.38, 1.62, HALL_Z_MIN + 0.05), mat="Mat_Plaster"))
    join_group(rack, "Mod_Crew_SupplyRack", (sx_r, 0.0, sz_r), parent=root_empty)

    # 6 Dynamic Food Can Clusters (Shelf 2 Y=1.28) — toggled based on Stash canned food count!
    for i in range(6):
        fx = sx_r - 0.68 + i * 0.27
        cans = []
        for cx, cz_o, ch in [(-0.05, -0.05, 0.13), (0.05, -0.04, 0.13), (0.0, 0.06, 0.13), (0.0, -0.04, 0.13)]:
            cy = 1.345 if ch == 0.13 else 1.345
            if cx == 0.0 and cz_o == -0.04:
                cy = 1.475  # Stacked upper can!
            cans.append(make_cyl_u(f"FoodCan_{i}_{cx}_{cz_o}", 0.042, 0.11, (fx + cx, cy, sz_r + cz_o), axis='Y', mat="Mat_QuarantineYellow"))
        join_group(cans, f"Mod_Crew_Food_{i}", (fx, 1.30, sz_r), parent=root_empty)

    # 6 Dynamic Water Bottle / Jug Clusters (Shelf 1 Y=0.74) — toggled based on Stash water count!
    for i in range(6):
        wx_w = sx_r - 0.68 + i * 0.27
        jugs = [
            make_box_u(f"WaterJug_{i}", (0.16, 0.28, 0.18), (wx_w, 0.89, sz_r), mat="Mat_WindowDark", bevel=0.025),
            make_cyl_u(f"WaterCap_{i}", 0.03, 0.05, (wx_w, 1.05, sz_r), axis='Y', mat="Mat_Plaster"),
            make_cyl_u(f"WaterBot_{i}", 0.038, 0.22, (wx_w + 0.11, 0.85, sz_r + 0.10), axis='Y', mat="Mat_TritiumSight"),
        ]
        join_group(jugs, f"Mod_Crew_Water_{i}", (wx_w, 0.75, sz_r), parent=root_empty)

    # Crew Undersupplied Warning Bulkhead Beacon above Pantry Rack
    cwarn = [
        make_box_u("CrewWarnBase", (0.28, 0.16, 0.12), (sx_r, 2.38, HALL_Z_MIN + 0.08), mat="Mat_MetalDark", bevel=0.02),
        make_box_u("CrewWarnLens", (0.20, 0.10, 0.14), (sx_r, 2.38, HALL_Z_MIN + 0.11), mat="Mat_Hub_StatusLampIdle", bevel=0.015),
    ]
    join_group(cwarn, "Mod_Crew_WarnBeacon", (sx_r, 2.38, HALL_Z_MIN + 0.10), parent=root_empty)

    # 5 Specialist Personal Gear Bays (visibly activate when hired!)
    # 1) Medic (Dr. Lukas Weber): Field Trauma Kit on Mess Table (X=-3.25, Z=-3.55)
    m_bay = [
        make_box_u("SpecMedicCase", (0.38, 0.22, 0.28), (-3.52, 0.88, -3.65), rot_deg_u=(0, 18, 0), mat="Mat_Plaster", bevel=0.02),
        make_box_u("SpecMedicCrossV", (0.12, 0.02, 0.04), (-3.52, 1.00, -3.65), rot_deg_u=(0, 18, 0), mat="Mat_EmissiveRedCross"),
        make_box_u("SpecMedicCrossH", (0.04, 0.02, 0.12), (-3.52, 1.00, -3.65), rot_deg_u=(0, 18, 0), mat="Mat_EmissiveRedCross"),
    ]
    join_group(m_bay, "Mod_Crew_Spec_Medic", (-3.52, 0.88, -3.65), parent=root_empty)

    # 2) Weapons Specialist (Klara Novak): Olive Ammo Chest & Range Bag near Mess Table
    w_bay = [
        make_box_u("SpecWeapCrate", (0.56, 0.30, 0.34), (-3.05, 0.15, -3.15), rot_deg_u=(0, -14, 0), mat="Mat_SurvivorJacket", bevel=0.015),
        make_box_u("SpecWeapLatch", (0.14, 0.06, 0.04), (-3.05, 0.26, -2.97), rot_deg_u=(0, -14, 0), mat="Mat_QuarantineYellow"),
    ]
    join_group(w_bay, "Mod_Crew_Spec_Weapons", (-3.05, 0.15, -3.15), parent=root_empty)

    # 3) Armor Specialist (Sven Richter): Ballistic Plate Carrier Stand beside Bunk
    a_bay = [
        make_cyl_u("SpecArmorBase", 0.22, 0.04, (-4.82, 0.02, -3.05), axis='Y', mat="Mat_MetalDark"),
        make_cyl_u("SpecArmorPost", 0.025, 1.32, (-4.82, 0.68, -3.05), axis='Y', mat="Mat_MetalDark"),
        make_box_u("SpecArmorVest", (0.44, 0.48, 0.26), (-4.82, 1.12, -3.05), rot_deg_u=(0, 28, 0), mat="Mat_SurvivorJacket", bevel=0.04),
        make_box_u("SpecArmorPlate", (0.28, 0.32, 0.30), (-4.82, 1.12, -3.05), rot_deg_u=(0, 28, 0), mat="Mat_MetalDark", bevel=0.02),
    ]
    join_group(a_bay, "Mod_Crew_Spec_Armor", (-4.82, 0.0, -3.05), parent=root_empty)

    # 4) Cook (Hannah Beck): Camping Stove, Steel Cooking Pot & Warm Lantern on Kitchen Counter (X=-1.85, Z=-5.15, Y=0.92)
    c_bay = [
        make_box_u("SpecCookStove", (0.34, 0.09, 0.28), (-2.15, 0.945, -5.08), mat="Mat_MetalDark", bevel=0.01),
        make_cyl_u("SpecCookPot", 0.12, 0.16, (-2.15, 1.07, -5.08), axis='Y', mat="Mat_Trim_Zinc"),
        make_cyl_u("SpecCookLantern", 0.065, 0.20, (-1.58, 1.00, -5.06), axis='Y', mat="Mat_AmberEmissive"),
    ]
    join_group(c_bay, "Mod_Crew_Spec_Cook", (-2.00, 0.92, -5.08), parent=root_empty)

    # 5) Mechanic (Marek Kowalski): Red Diagnostic Toolbox & Car Battery Charger on Floor
    me_bay = [
        make_box_u("SpecMechBox", (0.50, 0.26, 0.28), (-2.55, 0.13, -4.20), rot_deg_u=(0, 24, 0), mat="Mat_WeaponAccentRed", bevel=0.015),
        make_box_u("SpecMechBatt", (0.28, 0.22, 0.20), (-2.10, 0.11, -4.35), rot_deg_u=(0, -8, 0), mat="Mat_RubberDark", bevel=0.01),
        make_box_u("SpecMechLed", (0.06, 0.04, 0.04), (-2.10, 0.23, -4.27), rot_deg_u=(0, -8, 0), mat="Mat_TritiumSight"),
    ]
    join_group(me_bay, "Mod_Crew_Spec_Mechanic", (-2.35, 0.0, -4.25), parent=root_empty)

    # Mess Table (simple rugged steel+wood table in center of Crew alcove)
    mt = [
        make_box_u("CrewMessTop", (1.28, 0.055, 0.78), (-3.45, 0.76, -3.65), rot_deg_u=(0, 8, 0), mat="Mat_BunkerWorkbench", bevel=0.01),
    ]
    for sx in (-0.56, 0.56):
        for sz in (-0.32, 0.32):
            mt.append(make_box_u(f"CrewMessLeg_{sx}_{sz}", (0.045, 0.74, 0.045), local_to_world_u((-3.45, 0, -3.65), 8, sx, 0.37, sz), rot_deg_u=(0, 8, 0), mat="Mat_MetalDark"))
    join_group(mt, "Mod_Crew_MessTable", (-3.45, 0.0, -3.65), parent=root_empty)


# ---------------------------------------------------------------------------
# 8. CO-OP AIRLOCK: 4 READINESS SIGNAL LAMPS + 4 SQUAD STAGING PADS & KITS
# ---------------------------------------------------------------------------

def build_coop_airlock_modules(root_empty):
    dx, dz = -3.35, HALL_Z_MAX - 0.06
    lamp_xs = (-4.07, -3.59, -3.11, -2.63)
    for i, lx in enumerate(lamp_xs):
        lamp_objs = [
            make_cyl_u(f"CoopLampCollar_{i}", 0.075, 0.06, (lx, 2.78, dz - 0.24), axis='Z', mat="Mat_MetalDark"),
            make_cyl_u(f"CoopLampLens_{i}", 0.060, 0.05, (lx, 2.78, dz - 0.27), axis='Z', mat="Mat_Hub_StatusLampIdle"),
        ]
        join_group(lamp_objs, f"Mod_Coop_Lamp_{i}", (lx, 2.78, dz - 0.26), parent=root_empty)

    # 4 Floor Squad Staging Pads + Gear Footlockers in front of Blast Door (Z = +3.10)
    pad_xs = (-4.38, -3.69, -3.00, -2.31)
    for i, px in enumerate(pad_xs):
        pad_objs = [
            make_box_u(f"CoopPadMat_{i}", (0.58, 0.012, 0.74), (px, 0.006, 3.12), mat="Mat_RubberDark", bevel=0.003),
            make_box_u(f"CoopPadTrim_{i}", (0.62, 0.015, 0.05), (px, 0.0075, 2.74), mat="Mat_QuarantineYellow"),
        ]
        join_group(pad_objs, f"Mod_Coop_Pad_{i}", (px, 0.0, 3.12), parent=root_empty)

        # Dynamic Squad Member Kit (olive gear duffel/case + ready beacon — visible when slot is occupied!)
        kit_objs = [
            make_box_u(f"CoopKitCase_{i}", (0.46, 0.26, 0.32), (px, 0.14, 3.22), rot_deg_u=(0, (i - 1.5) * 6.0, 0), mat="Mat_SurvivorJacket", bevel=0.02),
            make_box_u(f"CoopKitStrap_{i}", (0.48, 0.27, 0.05), (px, 0.14, 3.22), rot_deg_u=(0, (i - 1.5) * 6.0, 0), mat="Mat_MetalDark"),
            make_cyl_u(f"CoopKitBeacon_{i}", 0.036, 0.07, (px + 0.14, 0.30, 3.16), axis='Y', mat="Mat_Hub_StatusLampIdle"),
        ]
        join_group(kit_objs, f"Mod_Coop_Kit_{i}", (px, 0.0, 3.22), parent=root_empty)


# ---------------------------------------------------------------------------
# Export
# ---------------------------------------------------------------------------

def export_hierarchy_fbx(root_empty, filepath: str):
    for o in bpy.context.scene.objects:
        o.select_set(False)

    # Select root and all descendants cleanly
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
    total_polys = sum(len(m.data.polygons) for m in meshes)
    total_verts = sum(len(m.data.vertices) for m in meshes)
    print(f"[BLENDER FBX] Exported modular Hub-Bunker 2.0 -> {filepath}")
    print(f"[BLENDER FBX] Modules={len(meshes)}, Anchors={len(empties)}, Verts={total_verts}, Polys={total_polys}")


def main():
    argv = sys.argv
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    out_fbx = args[0] if len(args) >= 1 else "Assets/_Project/Art/Models/Environment/Env_HubBunker.fbx"
    out_fbx = os.path.abspath(out_fbx)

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
