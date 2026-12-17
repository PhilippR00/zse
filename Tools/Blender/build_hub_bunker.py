"""
ZSE Hub-Bunker 2.0 (Pass 3 Polish) — Blender 5.0 Modular Civil-Defense Bunker ("Zivilschutz-Bunker 04")
Sole single-owner Blender builder for Env_HubBunker.fbx (GEMINI.md §5).

Pass 3 Overhaul (BUG-033 .. BUG-041):
- Fixes pitch sign (+rx) across all primitives and builds Tactical Map Table from a single
  consistent tilted-plane coordinate basis with exact East-camera West-left / North-top UVs & Anchors.
- Replaces recycled plaster/tile-concrete/tile-steel materials on all Hub Hero props with 17
  dedicated Nano Banana PBR materials (Mat_Hub20_*).
- Rebuilds Shortwave Radio (symmetrical knurled knobs, fine scale-window needle, framed status LED),
  Workbench & kinematic point-to-point articulated Gooseneck Lamp (hollow enamel dome + bulb),
  8 collision-free Industrial Ceiling Pendant Lamps anchored flush to ceiling with hollow enamel domes
  & connected wire cages, Clinical Medbay props (handles, latches, flush red cross emblem),
  Crew Quarters kitchen/mess table (zero overlap), and Civil-Defense Blast Door Hero Portal
  (monolithic concrete piers + bolted armor steel jambs + continuous rubber pressure gasket).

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
    """Converts Unity Y-axis yaw (degrees, clockwise from top) -> Blender Z-axis rotation (radians)."""
    return -math.radians(unity_yaw_deg)


def urot_euler(rot_deg_u):
    """Converts Unity (rx pitch, ry yaw, rz roll) deg -> Blender Euler (ZYX)."""
    rx, ry, rz = rot_deg_u
    return Euler((math.radians(rx), math.radians(rz), urot_z(ry)), 'ZYX')


# ---------------------------------------------------------------------------
# Palette-Locked Material Preview Table (Remapped to URP Materials in Unity)
# ---------------------------------------------------------------------------

MAT_PREVIEW_COLORS = {
    # Shell & Core Bunker Architectural Surfaces
    "Mat_BunkerConcrete":         (0.32, 0.33, 0.32, 1.0),
    "Mat_BunkerFloorGrime":       (0.11, 0.13, 0.15, 1.0),
    "Mat_BunkerSteelDoor":        (0.14, 0.17, 0.16, 1.0),
    "Mat_BunkerLampEmissive":     (1.00, 0.82, 0.50, 1.0),
    # Pass 3 Dedicated Nano Banana Hero PBR Materials (Mat_Hub20_*)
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
    "Mat_Hub20_LockerBlue":       (0.19, 0.27, 0.33, 1.0),
    "Mat_Hub20_CabinetGrey":      (0.36, 0.40, 0.42, 1.0),
    "Mat_Hub20_RedCrossEnamel":   (0.72, 0.14, 0.11, 1.0),
    "Mat_Hub20_BrassAccent":      (0.74, 0.60, 0.32, 1.0),
    # Signal / Accent / Functional Materials
    "Mat_QuarantineYellow":       (0.76, 0.50, 0.06, 1.0),
    "Mat_AmberEmissive":          (0.95, 0.60, 0.08, 1.0),
    "Mat_EmissiveRedCross":       (0.85, 0.10, 0.07, 1.0),
    "Mat_TritiumSight":           (0.20, 0.90, 0.35, 1.0),
    "Mat_WeaponAccentRed":        (0.55, 0.11, 0.08, 1.0),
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
    """Fits UV 0..1 cleanly to dominant faces (signs, posters, radio dial, tactical map, blast door)."""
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
                # Top/bottom horizontal surface:
                # In Blender local space, co.x = -lx, co.y = -lz.
                # For viewer facing -Z local (looking at +Z local front edge):
                # u = 0 at screen-left (lx > 0 => co.x = min_x), u = 1 at screen-right (co.x = max_x)
                # v = 1 at screen-top (lz < 0 => co.y = max_y), v = 0 at screen-bottom (co.y = min_y)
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
    """Creates a box specified in Unity coordinates & sizes (sx, sy_up, sz)."""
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


def make_cyl_u(name, radius, height, pos_u=(0, 0, 0), axis='Y', segments=16, rot_deg_u=(0, 0, 0), mat="Mat_Hub20_WorkshopSteel", uv_scale=0.6, smooth=True, r_top=None):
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
    obj.rotation_euler = urot_euler(rot_deg_u)
    for poly in obj.data.polygons:
        poly.use_smooth = smooth
    assign_mat(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_cyl_between_u(name, p1_u, p2_u, radius, mat="Mat_Hub20_WorkshopSteel", r2=None, segments=14, smooth=True, uv_scale=1.2):
    """Builds an exact kinematic point-to-point cylinder connecting Unity points p1_u and p2_u (0 gaps!)."""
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
    """Creates a smooth sphere/bulb in Unity space."""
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
    """
    Constructs a genuine hollow industrial enamel bell shade oriented along top_u -> bottom_u:
    - Smooth bell-curved outer shell (outer_mat) + rolled lower rim
    - Smooth bell-curved inner reflective shell (inner_mat) with visible cavity for bulb!
    """
    vt = Vector(u2b(*top_u))
    vb = Vector(u2b(*bottom_u))
    axis = vb - vt
    length = max(1e-4, axis.length)
    quat = axis.normalized().to_track_quat('Z', 'Y')  # local +Z runs from top -> bottom

    # Bell profile rings: (t along length 0..1, radius fraction)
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
            ring = []
            for s in range(segments):
                ang = (s / segments) * math.tau
                ring.append(bm.verts.new((r * math.cos(ang), r * math.sin(ang), z)))
            rings_v.append(ring)
        for ri in range(len(rings_v) - 1):
            r0, r1 = rings_v[ri], rings_v[ri + 1]
            for s in range(segments):
                ns = (s + 1) % segments
                verts = (r0[s], r0[ns], r1[ns], r1[s]) if not flip_normals else (r1[s], r1[ns], r0[ns], r0[s])
                bm.faces.new(verts)
        # Cap top neck cleanly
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

    outer = build_shell(f"{name_prefix}_Outer", [0.0, 0.0, 0.0, 0.0, 0.0], flip_normals=False, mat_name=outer_mat)
    inner = build_shell(f"{name_prefix}_Inner", [-wall_t, -wall_t, -wall_t, -wall_t, -wall_t], flip_normals=True, mat_name=inner_mat)

    # Rolled rim ring bridging outer and inner shells at the bottom mouth (zero paper-thin edge!)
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
    obj.rotation_euler = urot_euler(rot_deg_u)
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
    empty.rotation_euler = urot_euler(rot_deg_u)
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
# 1. STATIC CONCRETE SHELL + GARAGE BAY + MEP + HERO BLAST DOOR + PENDANT LAMPS
# ---------------------------------------------------------------------------

def build_shell_and_mep(root_empty):
    objs = []
    hall_w = HALL_X_MAX - HALL_X_MIN  # 11.20
    hall_d = HALL_Z_MAX - HALL_Z_MIN  # 10.20
    hall_cz = (HALL_Z_MIN + HALL_Z_MAX) * 0.5  # -0.50

    # Main Hall Floor & Ceiling (exact Y=0.0 top of floor, Y=HALL_H ceiling underside)
    objs.append(make_box_u("Floor_Main", (hall_w + 0.8, 0.30, hall_d + 0.8), (0.0, -0.15, hall_cz), mat="Mat_BunkerFloorGrime", uv_scale=0.30))
    objs.append(make_box_u("Ceiling_Main", (hall_w + 0.8, 0.34, hall_d + 0.8), (0.0, HALL_H + 0.17, hall_cz), mat="Mat_BunkerConcrete", uv_scale=0.34))

    # West, East & South Perimeter Walls (360° enclosed)
    objs.append(make_box_u("Wall_West", (0.44, HALL_H + 0.4, hall_d + 0.8), (HALL_X_MIN - 0.22, HALL_H * 0.5, hall_cz), mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Wall_East", (0.44, HALL_H + 0.4, hall_d + 0.8), (HALL_X_MAX + 0.22, HALL_H * 0.5, hall_cz), mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Wall_South", (hall_w + 0.8, HALL_H + 0.4, 0.44), (0.0, HALL_H * 0.5, HALL_Z_MIN - 0.22), mat="Mat_BunkerConcrete", uv_scale=0.36))

    # North Wall segmented around Garage Roll-Up Shutter & Armored Window
    objs.append(make_box_u("Wall_North_West", (5.75, HALL_H + 0.4, 0.44), (-2.925, HALL_H * 0.5, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Wall_North_WinSill", (0.95, 1.05, 0.44), (0.425, 0.525, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Wall_North_WinHead", (0.95, HALL_H - 2.20 + 0.2, 0.44), (0.425, 2.20 + (HALL_H - 2.20 + 0.2) * 0.5, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Wall_North_Mullion", (0.25, HALL_H + 0.4, 0.44), (1.025, HALL_H * 0.5, HALL_Z_MAX + 0.22), mat="Mat_Hub20_MonolithConcrete", bevel=0.02, uv_scale=0.40))
    objs.append(make_box_u("Wall_North_GarLintel", (GAR_OPEN_X_MAX - GAR_OPEN_X_MIN, HALL_H - GAR_OPEN_H + 0.2, 0.44),
                           ((GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5, GAR_OPEN_H + (HALL_H - GAR_OPEN_H + 0.2) * 0.5, HALL_Z_MAX + 0.22),
                           mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Wall_North_East", (1.05, HALL_H + 0.4, 0.44), (5.275, HALL_H * 0.5, HALL_Z_MAX + 0.22), mat="Mat_BunkerConcrete", uv_scale=0.36))

    # Armored Workshop Viewing Window Frame + Mullions
    objs.append(make_box_u("GarWin_FrameT", (1.02, 0.08, 0.48), (0.425, 2.20, HALL_Z_MAX + 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.01))
    objs.append(make_box_u("GarWin_FrameB", (1.02, 0.08, 0.48), (0.425, 1.05, HALL_Z_MAX + 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.01))
    objs.append(make_box_u("GarWin_FrameL", (0.07, 1.15, 0.48), (-0.05, 1.625, HALL_Z_MAX + 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.01))
    objs.append(make_box_u("GarWin_FrameR", (0.07, 1.15, 0.48), (0.90, 1.625, HALL_Z_MAX + 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.01))
    objs.append(make_box_u("GarWin_Bar", (0.04, 1.10, 0.06), (0.425, 1.625, HALL_Z_MAX + 0.22), mat="Mat_Hub20_BlastArmorSteel"))

    # Garage Roll-Up Shutter Steel Frame + Safety Stripes
    objs.append(make_box_u("GarFrame_L", (0.14, GAR_OPEN_H, 0.50), (GAR_OPEN_X_MIN + 0.05, GAR_OPEN_H * 0.5, HALL_Z_MAX + 0.20), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015))
    objs.append(make_box_u("GarFrame_R", (0.14, GAR_OPEN_H, 0.50), (GAR_OPEN_X_MAX - 0.05, GAR_OPEN_H * 0.5, HALL_Z_MAX + 0.20), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015))
    objs.append(make_box_u("GarFrame_TopHousing", (GAR_OPEN_X_MAX - GAR_OPEN_X_MIN + 0.24, 0.42, 0.54),
                           ((GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5, GAR_OPEN_H + 0.20, HALL_Z_MAX + 0.14), mat="Mat_Hub20_DeviceAnthracite", bevel=0.02))
    objs.append(make_box_u("GarStripe_Top", (GAR_OPEN_X_MAX - GAR_OPEN_X_MIN + 0.18, 0.09, 0.03),
                           ((GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5, GAR_OPEN_H + 0.03, HALL_Z_MAX - 0.13), mat="Mat_QuarantineYellow"))

    # Recessed North-East Garage Bay Enclosure
    gar_w = GAR_BAY_X_MAX - GAR_BAY_X_MIN
    gar_d = GAR_BAY_Z_MAX - HALL_Z_MAX
    gar_cx = (GAR_BAY_X_MIN + GAR_BAY_X_MAX) * 0.5
    gar_cz = (HALL_Z_MAX + GAR_BAY_Z_MAX) * 0.5
    objs.append(make_box_u("Gar_Floor", (gar_w + 0.6, 0.30, gar_d + 0.6), (gar_cx, -0.15, gar_cz), mat="Mat_BunkerFloorGrime", uv_scale=0.30))
    objs.append(make_box_u("Gar_Ceiling", (gar_w + 0.6, 0.34, gar_d + 0.6), (gar_cx, GAR_BAY_H + 0.17, gar_cz), mat="Mat_BunkerConcrete", uv_scale=0.34))
    objs.append(make_box_u("Gar_WallBack", (gar_w + 0.6, GAR_BAY_H + 0.4, 0.40), (gar_cx, GAR_BAY_H * 0.5, GAR_BAY_Z_MAX + 0.20), mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Gar_WallWest", (0.40, GAR_BAY_H + 0.4, gar_d + 0.4), (GAR_BAY_X_MIN - 0.20, GAR_BAY_H * 0.5, gar_cz), mat="Mat_BunkerConcrete", uv_scale=0.36))
    objs.append(make_box_u("Gar_WallEast", (0.40, GAR_BAY_H + 0.4, gar_d + 0.4), (GAR_BAY_X_MAX + 0.20, GAR_BAY_H * 0.5, gar_cz), mat="Mat_BunkerConcrete", uv_scale=0.36))
    for gz in (6.1, 8.3):
        objs.append(make_box_u(f"Gar_Beam_{gz}", (gar_w, 0.30, 0.34), (gar_cx, GAR_BAY_H - 0.15, gz), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))
    for gx in (1.55, 4.35):
        objs.append(make_box_u(f"Gar_FloorLine_{gx}", (0.08, 0.008, 4.60), (gx, 0.004, 7.35), mat="Mat_QuarantineYellow"))

    # Concrete Floor Dado Curbs along main hall walls (monolithic poured concrete, zero tiles!)
    objs.append(make_box_u("Curb_West", (0.18, 0.20, hall_d), (HALL_X_MIN + 0.09, 0.10, hall_cz), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))
    objs.append(make_box_u("Curb_East", (0.18, 0.20, hall_d), (HALL_X_MAX - 0.09, 0.10, hall_cz), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))
    objs.append(make_box_u("Curb_South", (hall_w, 0.20, 0.18), (0.0, 0.10, HALL_Z_MIN + 0.09), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))
    objs.append(make_box_u("Curb_NorthW", (5.55, 0.20, 0.18), (-2.825, 0.10, HALL_Z_MAX - 0.09), mat="Mat_Hub20_MonolithConcrete", bevel=0.02))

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
        objs.append(make_box_u(f"CeilingStringer_{sx}", (0.26, 0.24, hall_d), (sx, HALL_H - 0.12, hall_cz), mat="Mat_Hub20_MonolithConcrete", bevel=0.015))

    # Central Hero Floor Pad around Viktor (0.0, 0.0, 0.25) + Floor Grating Channels
    objs.append(make_box_u("HeroFloorMat", (1.62, 0.010, 1.62), (0.0, 0.005, 0.25), mat="Mat_Hub20_GunsmithMat", bevel=0.003))
    objs.append(make_box_u("HeroBorder_N", (1.84, 0.014, 0.075), (0.0, 0.007, 1.12), mat="Mat_QuarantineYellow"))
    objs.append(make_box_u("HeroBorder_S", (1.84, 0.014, 0.075), (0.0, 0.007, -0.62), mat="Mat_QuarantineYellow"))
    objs.append(make_box_u("HeroBorder_W", (0.075, 0.014, 1.84), (-0.92, 0.007, 0.25), mat="Mat_Hub20_WorkshopSteel"))
    objs.append(make_box_u("HeroBorder_E", (0.075, 0.014, 1.84), (0.92, 0.007, 0.25), mat="Mat_Hub20_WorkshopSteel"))

    for gx in (-1.75, 1.75):
        objs.append(make_box_u(f"GrateFrame_{gx}", (0.48, 0.020, 6.40), (gx, 0.010, 0.65), mat="Mat_Hub20_WorkshopSteel", bevel=0.004))
        for i in range(28):
            gz = -2.40 + i * 0.225
            objs.append(make_box_u(f"GrateBar_{gx}_{i}", (0.40, 0.026, 0.042), (gx, 0.013, gz), mat="Mat_Hub20_DeviceAnthracite"))

    # MEP: Overhead Cylindrical NBC Ventilation Ducts — positioned at X=-4.12 so >=0.50m clear of West ceiling lamps (BUG-038!)
    vent_w_x = -4.12
    vent_w_y = 3.16
    objs.append(make_cyl_u("VentDuct_West", 0.19, 9.60, (vent_w_x, vent_w_y, -0.45), axis='Z', mat="Mat_Hub20_WorkshopSteel"))
    for fz in (-4.4, -2.4, -0.4, 1.6, 3.6):
        objs.append(make_cyl_u(f"VentFlangeW_{fz}", 0.225, 0.065, (vent_w_x, vent_w_y, fz), axis='Z', mat="Mat_Hub20_DeviceAnthracite", smooth=False))
        objs.append(make_cyl_between_u(f"VentHangerW_{fz}", (vent_w_x, vent_w_y + 0.19, fz), (vent_w_x, HALL_H, fz), 0.018, mat="Mat_Hub20_WorkshopSteel"))

    objs.append(make_cyl_u("VentDuct_North", 0.17, 10.90, (0.0, 3.24, 4.12), axis='X', mat="Mat_Hub20_WorkshopSteel"))
    for fx in (-4.2, -2.1, 0.0, 2.1, 4.2):
        objs.append(make_cyl_u(f"VentFlangeN_{fx}", 0.205, 0.065, (fx, 3.24, 4.12), axis='X', mat="Mat_Hub20_DeviceAnthracite", smooth=False))
        objs.append(make_cyl_between_u(f"VentHangerN_{fx}", (fx, 3.41, 4.12), (fx, HALL_H, 4.12), 0.016, mat="Mat_Hub20_WorkshopSteel"))

    # Twin ABC Air Filtration Canisters mounted high on North-Center wall (dedicated military hammertone green!)
    for idx, fx in enumerate((-0.78, -0.32)):
        objs.append(make_cyl_u(f"AbcFilter_{idx}", 0.17, 0.92, (fx, 2.38, 4.24), axis='Y', mat="Mat_Hub20_RadioHammertone"))
        objs.append(make_cyl_u(f"AbcCapT_{idx}", 0.19, 0.06, (fx, 2.85, 4.24), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
        objs.append(make_cyl_u(f"AbcCapB_{idx}", 0.19, 0.06, (fx, 1.91, 4.24), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
        objs.append(make_cyl_u(f"AbcPipe_{idx}", 0.055, 0.42, (fx, 3.06, 4.22), axis='Y', mat="Mat_Hub20_WorkshopSteel"))
        objs.append(make_box_u(f"AbcBand_{idx}", (0.37, 0.065, 0.07), (fx, 2.40, 4.06), mat="Mat_QuarantineYellow"))

    # East Wall Steel Heating Pipes + Red Shut-off Valves
    for py in (2.82, 3.00):
        objs.append(make_cyl_u(f"EastPipe_{py}", 0.04, 9.40, (HALL_X_MAX - 0.15, py, -0.45), axis='Z', mat="Mat_Hub20_WorkshopSteel"))
    for vz in (-2.2, 1.4):
        objs.append(make_torus_u(f"RedValve_{vz}", 0.095, 0.016, (HALL_X_MAX - 0.26, 2.82, vz), rot_deg_u=(0, 0, 90), mat="Mat_WeaponAccentRed"))

    # Emergency Power Breaker / Fuse Box (Schaltkasten) on North-West-Center Wall
    fx_box = -1.62
    objs.append(make_box_u("FuseBoxBody", (0.72, 0.92, 0.24), (fx_box, 1.82, HALL_Z_MAX - 0.14), mat="Mat_Hub20_DeviceAnthracite", bevel=0.02))
    objs.append(make_box_u("FuseBoxDoor", (0.64, 0.84, 0.04), (fx_box, 1.82, HALL_Z_MAX - 0.27), mat="Mat_Hub20_CabinetGrey", bevel=0.01))
    objs.append(make_box_u("FuseHazardPlate", (0.22, 0.14, 0.02), (fx_box + 0.14, 2.06, HALL_Z_MAX - 0.30), mat="Mat_QuarantineYellow"))
    objs.append(make_box_u("FuseLedG", (0.04, 0.04, 0.03), (fx_box - 0.18, 2.10, HALL_Z_MAX - 0.30), mat="Mat_TritiumSight"))
    objs.append(make_box_u("FuseLedA", (0.04, 0.04, 0.03), (fx_box - 0.18, 2.02, HALL_Z_MAX - 0.30), mat="Mat_AmberEmissive"))
    objs.append(make_box_u("FuseLedR", (0.04, 0.04, 0.03), (fx_box - 0.18, 1.94, HALL_Z_MAX - 0.30), mat="Mat_EmissiveRedCross"))
    for cx in (fx_box - 0.18, fx_box, fx_box + 0.18):
        objs.append(make_cyl_between_u(f"Conduit_{cx}", (cx, 2.28, HALL_Z_MAX - 0.04), (cx, HALL_H, HALL_Z_MAX - 0.04), 0.018, mat="Mat_Hub20_WorkshopSteel"))

    # Quarantine Notice Placard mounted cleanly in front of conduits on standoffs (100% legible!)
    qsign = make_box_u("BunkerQuarantineSign", (0.76, 0.38, 0.035), (-1.62, 2.68, HALL_Z_MAX - 0.09), mat="Mat_SignQuarantine")
    apply_planar_uv_face_fit(qsign)
    objs.append(qsign)

    # Heavy Floor Rubber Power Cables
    objs.append(make_box_u("Cable_Main1", (0.065, 0.030, 3.20), (1.35, 0.015, 2.55), rot_deg_u=(0, 8, 0), mat="Mat_Hub20_GunsmithMat", bevel=0.01))
    objs.append(make_box_u("Cable_Main2", (2.40, 0.030, 0.065), (2.75, 0.015, 1.05), rot_deg_u=(0, -6, 0), mat="Mat_Hub20_GunsmithMat", bevel=0.01))

    # =========================================================================
    # HERO CIVIL-DEFENSE BLAST DOOR PORTAL (BUG-041 — Zero paving tiles, 0 gap!)
    # =========================================================================
    dx, dz = -3.35, HALL_Z_MAX - 0.04
    door_w, door_h, sill_h = 1.56, 2.24, 0.16
    top_y = sill_h + door_h  # 2.40m

    # Outer stepped poured monolithic concrete bunker portal pilasters & heavy lintel
    objs.append(make_box_u("BlastPillar_L", (0.34, top_y + 0.34, 0.44), (dx - door_w * 0.5 - 0.25, (top_y + 0.34) * 0.5, dz - 0.04), mat="Mat_Hub20_MonolithConcrete", bevel=0.025))
    objs.append(make_box_u("BlastPillar_R", (0.34, top_y + 0.34, 0.44), (dx + door_w * 0.5 + 0.25, (top_y + 0.34) * 0.5, dz - 0.04), mat="Mat_Hub20_MonolithConcrete", bevel=0.025))
    objs.append(make_box_u("BlastPillarBase_L", (0.40, 0.22, 0.50), (dx - door_w * 0.5 - 0.25, 0.11, dz - 0.06), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015))
    objs.append(make_box_u("BlastPillarBase_R", (0.40, 0.22, 0.50), (dx + door_w * 0.5 + 0.25, 0.11, dz - 0.06), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015))
    objs.append(make_box_u("BlastLintel_Outer", (door_w + 0.84, 0.32, 0.46), (dx, top_y + 0.20, dz - 0.05), mat="Mat_Hub20_MonolithConcrete", bevel=0.025))

    # Inner recessed heavy welded armor steel blast-door jambs & bolted steel header beam
    objs.append(make_box_u("BlastSteelJamb_L", (0.14, top_y, 0.38), (dx - door_w * 0.5 - 0.04, top_y * 0.5, dz - 0.08), mat="Mat_Hub20_BlastArmorSteel", bevel=0.012))
    objs.append(make_box_u("BlastSteelJamb_R", (0.14, top_y, 0.38), (dx + door_w * 0.5 + 0.04, top_y * 0.5, dz - 0.08), mat="Mat_Hub20_BlastArmorSteel", bevel=0.012))
    objs.append(make_box_u("BlastSteelHeader", (door_w + 0.24, 0.16, 0.40), (dx, top_y + 0.06, dz - 0.09), mat="Mat_Hub20_BlastArmorSteel", bevel=0.014))

    # Heavy Hex Anchor Bolts along Steel Jambs & Header Flange
    for by in (0.45, 0.95, 1.45, 1.95, 2.32):
        for side in (-1.0, 1.0):
            objs.append(make_cyl_u(f"BlastBolt_{side}_{by}", 0.020, 0.032, (dx + side * (door_w * 0.5 + 0.05), by, dz - 0.28), axis='Z', segments=6, smooth=False, mat="Mat_Hub20_WorkshopSteel"))
    for bx_off in (-0.58, -0.20, 0.20, 0.58):
        objs.append(make_cyl_u(f"BlastTopBolt_{bx_off}", 0.020, 0.032, (dx + bx_off, top_y + 0.06, dz - 0.30), axis='Z', segments=6, smooth=False, mat="Mat_Hub20_WorkshopSteel"))

    # Heavy Armored Steel Threshold Ramp + Quarantine Hazard Bevel Strip
    objs.append(make_box_u("BlastSillPlate", (door_w + 0.16, sill_h, 0.44), (dx, sill_h * 0.5, dz - 0.10), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015))
    objs.append(make_box_u("BlastSillStripe", (door_w + 0.08, 0.055, 0.035), (dx, sill_h - 0.035, dz - 0.32), mat="Mat_QuarantineYellow"))

    # Continuous Black Vulcanized Rubber Pressure Seal Gasket (flush around leaf — ZERO lintel/jamb gap!)
    objs.append(make_box_u("BlastGasket_L", (0.045, door_h + 0.02, 0.12), (dx - door_w * 0.5 + 0.04, sill_h + door_h * 0.5, dz - 0.14), mat="Mat_Hub20_GunsmithMat", bevel=0.008))
    objs.append(make_box_u("BlastGasket_R", (0.045, door_h + 0.02, 0.12), (dx + door_w * 0.5 - 0.04, sill_h + door_h * 0.5, dz - 0.14), mat="Mat_Hub20_GunsmithMat", bevel=0.008))
    objs.append(make_box_u("BlastGasket_T", (door_w - 0.04, 0.045, 0.12), (dx, top_y - 0.01, dz - 0.14), mat="Mat_Hub20_GunsmithMat", bevel=0.008))

    # Armored Blast Door Leaf (full flush height = door_h - 0.02 seated tightly against gasket!)
    leaf_h = door_h - 0.02
    leaf = make_box_u("BlastDoorLeaf", (door_w - 0.09, leaf_h, 0.15), (dx, sill_h + leaf_h * 0.5, dz - 0.13), mat="Mat_BunkerSteelDoor", bevel=0.016)
    apply_planar_uv_face_fit(leaf)
    objs.append(leaf)

    # Structural Horizontal Stiffener Ribs + Gusseted Heavy Barrel Hinges
    for ry in (0.58, 1.98):
        objs.append(make_box_u(f"BlastRib_{ry}", (door_w - 0.22, 0.09, 0.06), (dx, ry, dz - 0.215), mat="Mat_Hub20_BlastArmorSteel", bevel=0.01))
    for hy in (0.56, 1.28, 2.00):
        objs.append(make_cyl_u(f"BlastHinge_{hy}", 0.052, 0.24, (dx - door_w * 0.5 + 0.02, hy, dz - 0.24), axis='Y', mat="Mat_Hub20_BlastArmorSteel"))
        objs.append(make_box_u(f"BlastHingeStrap_{hy}", (0.20, 0.12, 0.04), (dx - door_w * 0.5 + 0.12, hy, dz - 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.008))

    # Iconic Red Locking Handwheel + Mechanical Locking Dog-Bars engaging into Steel Jamb
    wx_w, wy_w, wz_w = dx + 0.10, 1.26, dz - 0.31
    objs.append(make_box_u("LockGearBox", (0.24, 0.24, 0.08), (wx_w, wy_w, dz - 0.22), mat="Mat_Hub20_BlastArmorSteel", bevel=0.012))
    objs.append(make_cyl_u("LockBar_H", 0.020, door_w - 0.18, (dx + 0.02, wy_w, dz - 0.23), axis='X', mat="Mat_Hub20_WorkshopSteel"))
    objs.append(make_cyl_u("LockBar_V", 0.018, 1.56, (wx_w, wy_w, dz - 0.23), axis='Y', mat="Mat_Hub20_WorkshopSteel"))
    objs.append(make_cyl_u("WheelHub", 0.072, 0.13, (wx_w, wy_w, dz - 0.26), axis='Z', mat="Mat_Hub20_BlastArmorSteel"))
    objs.append(make_torus_u("WheelRim", 0.24, 0.026, (wx_w, wy_w, wz_w), rot_deg_u=(90, 0, 0), mat="Mat_WeaponAccentRed"))
    for i in range(6):
        ang = i * 30.0
        objs.append(make_cyl_u(f"WheelSpoke_{i}", 0.014, 0.44, (wx_w, wy_w, wz_w), axis='Y', rot_deg_u=(0, 0, ang), mat="Mat_Hub20_WorkshopSteel"))

    # Integrated Anthracite Signal Lamp Housing Bar seamlessly seated on top of BlastLintel_Outer (BUG-036 + BUG-041!)
    objs.append(make_box_u("AirlockLampBar", (2.06, 0.24, 0.22), (dx, 2.78, dz - 0.16), mat="Mat_Hub20_DeviceAnthracite", bevel=0.018))
    objs.append(make_box_u("AirlockLampVisor", (2.12, 0.035, 0.28), (dx, 2.91, dz - 0.20), mat="Mat_Hub20_BlastArmorSteel", bevel=0.008))

    # Back-Center Armory Open Steel Locker & Weapon Rack behind Viktor (X: +0.62, Z: +2.48, rotY: 186°)
    # Built as a genuine open-front cabinet (back, side walls, top, bottom plinth) so pegboard, beech shelf & gear are cleanly visible with 0 poke-through!
    ax, az, ayaw = 0.62, 2.48, 186.0
    objs.append(make_box_u("ArmoryRack_Back", (1.42, 2.06, 0.05), local_to_world_u((ax, 0, az), ayaw, 0.0, 1.03, -0.205), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.008))
    objs.append(make_box_u("ArmoryRack_SideL", (0.05, 2.06, 0.46), local_to_world_u((ax, 0, az), ayaw, -0.685, 1.03, 0.0), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.008))
    objs.append(make_box_u("ArmoryRack_SideR", (0.05, 2.06, 0.46), local_to_world_u((ax, 0, az), ayaw, 0.685, 1.03, 0.0), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.008))
    objs.append(make_box_u("ArmoryRack_Top", (1.42, 0.055, 0.46), local_to_world_u((ax, 0, az), ayaw, 0.0, 2.032, 0.0), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.008))
    objs.append(make_box_u("ArmoryRack_Plinth", (1.40, 0.08, 0.44), local_to_world_u((ax, 0, az), ayaw, 0.0, 0.04, 0.0), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_DeviceAnthracite", bevel=0.006))
    objs.append(make_box_u("ArmoryRack_Peg", (1.30, 1.44, 0.03), local_to_world_u((ax, 0, az), ayaw, 0.0, 1.24, -0.155), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_GunsmithMat"))
    objs.append(make_box_u("ArmoryRack_BaseShelf", (1.31, 0.05, 0.40), local_to_world_u((ax, 0, az), ayaw, 0.0, 0.44, 0.01), rot_deg_u=(0, ayaw, 0), mat="Mat_Hub20_WorkbenchBeech", bevel=0.008))
    objs.append(make_box_u("ArmoryRack_Ammo1", (0.34, 0.22, 0.20), local_to_world_u((ax, 0, az), ayaw, -0.40, 0.575, 0.04), rot_deg_u=(0, ayaw + 8, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.01))
    objs.append(make_box_u("ArmoryRack_Ammo2", (0.34, 0.22, 0.20), local_to_world_u((ax, 0, az), ayaw, 0.36, 0.575, 0.03), rot_deg_u=(0, ayaw - 12, 0), mat="Mat_QuarantineYellow", bevel=0.01))
    objs.append(make_cyl_u("ArmoryRack_Helmet", 0.145, 0.16, local_to_world_u((ax, 0, az), ayaw, 0.0, 0.545, 0.04), axis='Y', mat="Mat_Hub20_RadioHammertone"))

    # Viktor's Personal Dossier & Service Corkboard (X: -1.18, Z: +2.38, rotY: 162° — >=1.1m clear of FilingCabinet!)
    bx_d, bz_d, byaw_d = -1.18, 2.38, 162.0
    objs.append(make_box_u("DossierFrame", (1.28, 0.96, 0.07), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 1.56, 0.0), rot_deg_u=(0, byaw_d, 0), mat="Mat_Hub20_CrewWood", bevel=0.015))
    dboard = make_box_u("DossierBoardFace", (1.18, 0.86, 0.03), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 1.56, 0.045), rot_deg_u=(0, byaw_d, 0), mat="Mat_Hub_DossierBoard")
    apply_planar_uv_face_fit(dboard)
    objs.append(dboard)
    for sx in (-0.56, 0.56):
        objs.append(make_box_u(f"DossierLeg_{sx}", (0.06, 2.02, 0.06), local_to_world_u((bx_d, 0, bz_d), byaw_d, sx, 1.01, -0.02), rot_deg_u=(0, byaw_d, 0), mat="Mat_Hub20_WorkshopSteel"))
        objs.append(make_box_u(f"DossierFoot_{sx}", (0.10, 0.05, 0.44), local_to_world_u((bx_d, 0, bz_d), byaw_d, sx, 0.025, -0.02), rot_deg_u=(0, byaw_d, 0), mat="Mat_Hub20_WorkshopSteel"))
    # Clip-lamp angled downward (+22° with corrected +rx pitch sign!) onto the board surface
    objs.append(make_box_u("DossierLampHood", (0.36, 0.06, 0.14), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 2.08, 0.14), rot_deg_u=(22, byaw_d, 0), mat="Mat_Hub20_LampEnamel", bevel=0.008))
    objs.append(make_box_u("DossierLampGlow", (0.30, 0.02, 0.08), local_to_world_u((bx_d, 0, bz_d), byaw_d, 0.0, 2.05, 0.13), rot_deg_u=(22, byaw_d, 0), mat="Mat_BunkerLampEmissive"))

    join_group(objs, "Shell_StaticBunker", (0.0, 0.0, 0.0), parent=root_empty)

    # =========================================================================
    # 8 COLLISION-FREE INDUSTRIAL CEILING PENDANT LAMPS (BUG-038!)
    # Each lamp is a separate named sub-module so HubBunkerRealismAuditTests can
    # verify exact ceiling flush contact & >=0.25m clearance to all ducts/beams!
    # =========================================================================
    def build_ceiling_pendant_lamp(tag, ux, uy, uz, ceiling_y):
        l_objs = []
        # 1) Ceiling rosette canopy flush against exact ceiling underside (0 cm air gap!)
        l_objs.append(make_cyl_u(f"LampCanopy_{tag}", 0.085, 0.04, (ux, ceiling_y - 0.02, uz), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
        # 2) Vertical steel pendant downrod connecting canopy to socket bell
        rod_bot_y = uy + 0.22
        l_objs.append(make_cyl_between_u(f"LampRod_{tag}", (ux, ceiling_y - 0.03, uz), (ux, rod_bot_y, uz), 0.014, mat="Mat_Hub20_WorkshopSteel"))
        # 3) Cast-iron socket bell housing
        l_objs.append(make_cyl_u(f"LampSocket_{tag}", 0.058, 0.11, (ux, uy + 0.17, uz), axis='Y', r_top=0.040, mat="Mat_Hub20_DeviceAnthracite"))
        # 4) Hollow porcelain-enamel industrial dome shade (outer dark green enamel, inner bright white reflector)
        l_objs.extend(make_hollow_lamp_shade_u(
            f"LampDome_{tag}",
            top_u=(ux, uy + 0.13, uz),
            bottom_u=(ux, uy - 0.03, uz),
            r_top=0.068,
            r_bot=0.22,
            outer_mat="Mat_Hub20_LampEnamel",
            inner_mat="Mat_Hub20_LampReflector",
            segments=24))
        # 5) Rounded frosted glass diffuser globe nested inside the hollow reflector
        l_objs.append(make_uv_sphere_u(f"LampGlobe_{tag}", 0.072, (ux, uy - 0.02, uz), mat="Mat_BunkerLampEmissive", scale_u=(1.0, 1.25, 1.0)))
        # 6) Physically connected wire guard cage (collar ring + lower ring + 4 vertical wire ribs + bottom cross!)
        cage_top_y = uy - 0.02
        cage_bot_y = uy - 0.135
        cage_r_top = 0.125
        cage_r_bot = 0.105
        l_objs.append(make_torus_u(f"LampCageRingTop_{tag}", cage_r_top, 0.006, (ux, cage_top_y, uz), mat="Mat_Hub20_WorkshopSteel"))
        l_objs.append(make_torus_u(f"LampCageRingBot_{tag}", cage_r_bot, 0.006, (ux, cage_bot_y, uz), mat="Mat_Hub20_WorkshopSteel"))
        for k in range(4):
            ang = k * (math.pi * 0.5) + math.pi * 0.25
            ca, sa = math.cos(ang), math.sin(ang)
            p_socket = (ux + ca * 0.070, uy + 0.06, uz + sa * 0.070)
            p_top = (ux + ca * cage_r_top, cage_top_y, uz + sa * cage_r_top)
            p_bot = (ux + ca * cage_r_bot, cage_bot_y, uz + sa * cage_r_bot)
            p_tip = (ux, cage_bot_y - 0.028, uz)
            l_objs.append(make_cyl_between_u(f"LampCageUpper_{tag}_{k}", p_socket, p_top, 0.0055, mat="Mat_Hub20_WorkshopSteel", segments=8))
            l_objs.append(make_cyl_between_u(f"LampCageRib_{tag}_{k}", p_top, p_bot, 0.0055, mat="Mat_Hub20_WorkshopSteel", segments=8))
            l_objs.append(make_cyl_between_u(f"LampCageCross_{tag}_{k}", p_bot, p_tip, 0.0055, mat="Mat_Hub20_WorkshopSteel", segments=8))
        join_group(l_objs, f"CeilingLamp_{tag}", (ux, ceiling_y, uz), parent=root_empty)

    # All 8 lamps placed in open bays between CrossBeam_* (-5.0, -2.55, -0.10, +2.35, +4.35),
    # CeilingStringer_* (-2.45, +2.45), VentDuct_West (-4.12), VentDuct_North (+4.12) & Gar_Beam_* (+6.1, +8.3)
    build_ceiling_pendant_lamp("Center",    0.00, 3.24,  1.12, HALL_H)
    build_ceiling_pendant_lamp("Workbench", 3.65, 3.24, -1.32, HALL_H)
    build_ceiling_pendant_lamp("MapTable", -3.15, 3.24, -1.32, HALL_H)
    build_ceiling_pendant_lamp("Airlock",  -3.15, 3.24,  3.25, HALL_H)
    build_ceiling_pendant_lamp("Crew",     -3.15, 3.24, -3.78, HALL_H)
    build_ceiling_pendant_lamp("Radio",     3.65, 3.24, -3.78, HALL_H)
    build_ceiling_pendant_lamp("GarageF",   2.95, 3.06,  7.20, GAR_BAY_H)
    build_ceiling_pendant_lamp("GarageB",   2.95, 3.06,  9.35, GAR_BAY_H)

    # BUG-059: Armory Weapon Rack Anchors — 4 vertical columns side-by-side across the 1.30m pegboard
    # (0.30m column spacing, 0.20m side margin, centered vertically above shelf/ammo/helmet at y=1.34m)
    for i, lx in enumerate([-0.45, -0.15, 0.15, 0.45]):
        pos = local_to_world_u((ax, 0, az), ayaw, lx, 1.34, -0.06)
        make_empty_u(f"Anchor_ArmoryWeapon_{i}", pos, (0.0, ayaw, 0.0), parent=root_empty)


# ---------------------------------------------------------------------------
# 2. TACTICAL MAP TABLE (EINSATZ / DEPLOY — West-Center X=-3.65, Z=-0.80)
#    BUG-033: Unified tilted-plane coordinate system, zero poking legs, exact UVs & Anchors!
# ---------------------------------------------------------------------------

def build_tactical_map_table(root_empty):
    tx, tz, tyaw = -3.65, -0.80, 96.0
    tilt_deg = 14.0
    rad_t = math.radians(tilt_deg)
    ct, st = math.cos(rad_t), math.sin(rad_t)
    table_h = 0.88
    slab_w, slab_h, slab_d = 2.28, 0.06, 1.32
    map_w, map_d = 1.92, 1.08  # Exact 16:9 ratio matching T_SectorMap_Suburb.png (2048x1152)!

    def table_plane_world(lx: float, ly_normal: float, lz_plane: float):
        """
        Maps a point on the tilted tabletop frame (lx, ly_normal perpendicular above center, lz_plane along slope)
        into Unity world coordinates matching make_box_u(..., rot_deg_u=(+tilt_deg, tyaw, 0)).
        With +tilt_deg around local X:
          +lz_plane (front/camera side) moves DOWN (-Y) and forward (+Z)
          +ly_normal moves UP (+Y) and toward camera (+Z)
        """
        ly = -lz_plane * st + ly_normal * ct
        lz = lz_plane * ct + ly_normal * st
        return local_to_world_u((tx, table_h, tz), tyaw, lx, ly, lz)

    base_objs = []

    # 1) Welded Steel Drafting Legs: exact vertical height reaching slab underside at each corner (ZERO poke-through!)
    leg_xs = (-1.02, 1.02)
    leg_zs = (-0.54, 0.54)
    for sx in leg_xs:
        for sz in leg_zs:
            # At horizontal local Z = sz, slab underside Y = table_h - sz * tan(tilt) - (slab_h * 0.5) / cos(tilt)
            underside_y = table_h - sz * math.tan(rad_t) - (slab_h * 0.5) / ct
            leg_h = underside_y - 0.01  # tucked 1 cm into cradle bracket under slab
            base_objs.append(make_box_u(
                f"MapLeg_{sx}_{sz}", (0.065, leg_h, 0.065),
                local_to_world_u((tx, 0.0, tz), tyaw, sx, leg_h * 0.5, sz),
                rot_deg_u=(0, tyaw, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.005))
            # Rubber leveling foot pad
            base_objs.append(make_box_u(
                f"MapLegFoot_{sx}_{sz}", (0.09, 0.025, 0.09),
                local_to_world_u((tx, 0.0, tz), tyaw, sx, 0.0125, sz),
                rot_deg_u=(0, tyaw, 0), mat="Mat_Hub20_GunsmithMat"))

    # Steel Lower Stretcher Crossbars (connecting front/back legs & left/right legs cleanly!)
    for sx in leg_xs:
        base_objs.append(make_box_u(
            f"MapSideRail_{sx}", (0.045, 0.045, 1.08),
            local_to_world_u((tx, 0.24, tz), tyaw, sx, 0.0, 0.0),
            rot_deg_u=(0, tyaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    base_objs.append(make_box_u(
        "MapTable_Crossbar", (2.06, 0.055, 0.055),
        local_to_world_u((tx, 0.24, tz), tyaw, 0.0, 0.0, 0.0),
        rot_deg_u=(0, tyaw, 0), mat="Mat_Hub20_WorkshopSteel"))

    # Steel Tilted Under-Frame Apron welded cleanly beneath the Beech tabletop
    for side_z in (-0.54, 0.54):
        base_objs.append(make_box_u(
            f"MapApronZ_{side_z}", (2.10, 0.055, 0.045),
            table_plane_world(0.0, -slab_h * 0.5 - 0.026, side_z),
            rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    for side_x in (-1.02, 1.02):
        base_objs.append(make_box_u(
            f"MapApronX_{side_x}", (0.045, 0.055, 1.12),
            table_plane_world(side_x, -slab_h * 0.5 - 0.026, 0.0),
            rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_WorkshopSteel"))

    # 2) Oiled Beechwood Tilted Tabletop Slab + Flush Quarantine Yellow Front Retainer Lip
    base_objs.append(make_box_u(
        "MapTable_Slab", (slab_w, slab_h, slab_d),
        table_plane_world(0.0, 0.0, 0.0),
        rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_WorkbenchBeech", bevel=0.014, uv_scale=0.55))
    base_objs.append(make_box_u(
        "MapTable_LipFront", (slab_w + 0.02, 0.052, 0.032),
        table_plane_world(0.0, slab_h * 0.5 + 0.008, slab_d * 0.5 - 0.010),
        rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_QuarantineYellow", bevel=0.006))
    # Dark steel side edge trims
    for side_x in (-slab_w * 0.5, slab_w * 0.5):
        base_objs.append(make_box_u(
            f"MapTable_SideTrim_{side_x}", (0.024, slab_h + 0.008, slab_d + 0.01),
            table_plane_world(side_x, 0.0, 0.0),
            rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_WorkshopSteel"))

    # 3) Overhead Suspended Drafting Bar Lamp anchored flush to HALL_H = 3.85m
    lamp_y = 2.08
    base_objs.append(make_box_u("MapLamp_Bar", (1.72, 0.075, 0.14), local_to_world_u((tx, lamp_y, tz), tyaw, 0, 0, -0.05), rot_deg_u=(0, tyaw, 0), mat="Mat_Hub20_LampEnamel", bevel=0.014))
    base_objs.append(make_box_u("MapLamp_Glow", (1.60, 0.022, 0.08), local_to_world_u((tx, lamp_y - 0.036, tz), tyaw, 0, 0, -0.05), rot_deg_u=(0, tyaw, 0), mat="Mat_BunkerLampEmissive"))
    for sx in (-0.68, 0.68):
        p_bar = local_to_world_u((tx, lamp_y + 0.035, tz), tyaw, sx, 0, -0.05)
        p_ceil = local_to_world_u((tx, HALL_H, tz), tyaw, sx, 0, -0.05)
        base_objs.append(make_cyl_between_u(f"MapLamp_Cord_{sx}", p_bar, p_ceil, 0.011, mat="Mat_Hub20_WorkshopSteel"))
        base_objs.append(make_cyl_u(f"MapLamp_Canopy_{sx}", 0.045, 0.025, (p_ceil[0], HALL_H - 0.012, p_ceil[2]), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))

    # 4) Tactical Side Props resting strictly flush on the tilted wooden tabletop margins (outside 1.92x1.08 map!)
    top_n = slab_h * 0.5
    base_objs.append(make_box_u("MapClipboard", (0.16, 0.014, 0.26), table_plane_world(-1.05, top_n + 0.007, 0.18), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.003))
    base_objs.append(make_box_u("MapPaperSheet", (0.13, 0.005, 0.21), table_plane_world(-1.05, top_n + 0.015, 0.18), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_MedEnamelWhite"))
    base_objs.append(make_box_u("MapClipMetal", (0.07, 0.010, 0.025), table_plane_world(-1.05, top_n + 0.019, 0.06), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_BrushedStainless"))
    base_objs.append(make_cyl_u("MapCompassBody", 0.042, 0.018, table_plane_world(1.05, top_n + 0.009, 0.22), axis='Y', rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_BrassAccent"))
    base_objs.append(make_cyl_u("MapCompassDial", 0.032, 0.006, table_plane_world(1.05, top_n + 0.019, 0.22), axis='Y', rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_MedEnamelWhite"))
    base_objs.append(make_box_u("MapRuler", (0.04, 0.008, 0.36), table_plane_world(1.05, top_n + 0.004, -0.24), rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub20_BrushedStainless"))

    join_group(base_objs, "Mod_MapTable_Base", (tx, 0.0, tz), parent=root_empty)

    # 5) Physical UV-0..1 Map Sheet (1.92m x 1.08m) flush on slab top (+0.034m along slab normal)
    surf_pos = table_plane_world(0.0, top_n + 0.005, 0.0)
    map_sheet = make_box_u("Mod_MapTable_Surface", (map_w, 0.008, map_d), surf_pos, rot_deg_u=(tilt_deg, tyaw, 0), mat="Mat_Hub_TacticalMapTable")
    # apply_planar_uv_face_fit now directly maps co.x -> u (screen-left=0, screen-right=1) and co.y -> v (screen-top=1, screen-bottom=0)!
    apply_planar_uv_face_fit(map_sheet, flip_u=False, flip_v=False)
    map_sheet.parent = root_empty

    # 6) Exact Corner Anchors matching screen-left=West (mapX=0, lx=+map_w/2) & screen-top=North (mapY=0, lz=-map_d/2)
    def map_anchor_world(u_norm: float, v_topdown: float, lift: float = 0.010):
        lx = (0.5 - u_norm) * map_w
        lz_plane = (v_topdown - 0.5) * map_d
        return table_plane_world(lx, top_n + lift, lz_plane)

    make_empty_u("Anchor_Map_TL", map_anchor_world(0.0, 0.0), (tilt_deg, tyaw, 0), parent=root_empty)
    make_empty_u("Anchor_Map_TR", map_anchor_world(1.0, 0.0), (tilt_deg, tyaw, 0), parent=root_empty)
    make_empty_u("Anchor_Map_BL", map_anchor_world(0.0, 1.0), (tilt_deg, tyaw, 0), parent=root_empty)
    make_empty_u("Anchor_Map_BR", map_anchor_world(1.0, 1.0), (tilt_deg, tyaw, 0), parent=root_empty)


# ---------------------------------------------------------------------------
# 3. GUNSMITH WORKBENCH & KINEMATIC GOOSENECK LAMP (East Wall — BUG-035!)
# ---------------------------------------------------------------------------

def build_workbench_modules(root_empty):
    # Shifted flush against East Pilasters (X_pilaster_face = 5.20 -> bench right edge 5.19 = 0 pilaster clipping!)
    wx, wz = HALL_X_MAX - 0.86, -0.25  # +4.74
    bench_l = 3.00
    bench_d = 0.88
    bench_h = 0.92

    # --- LEVEL 1 ---
    lv1 = []
    # Welded steel legs + lower shelf + under-top steel apron frame (Mat_Hub20_WorkshopSteel)
    for sz in (-bench_l * 0.5 + 0.12, 0.0, bench_l * 0.5 - 0.12):
        for sx in (-bench_d * 0.5 + 0.07, bench_d * 0.5 - 0.07):
            lv1.append(make_box_u(f"BenchLeg_{sz}_{sx}", (0.06, bench_h - 0.04, 0.06), (wx + sx, (bench_h - 0.04) * 0.5, wz + sz), mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_box_u("BenchApronFront", (0.04, 0.065, bench_l - 0.16), (wx - bench_d * 0.5 + 0.07, bench_h - 0.065, wz), mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_box_u("BenchApronBack", (0.04, 0.065, bench_l - 0.16), (wx + bench_d * 0.5 - 0.07, bench_h - 0.065, wz), mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_box_u("BenchLowerShelf", (bench_d - 0.10, 0.04, bench_l - 0.14), (wx, 0.24, wz), mat="Mat_Hub20_WorkshopSteel", bevel=0.006))

    # Oiled Laminated European Beech Butcher-Block Workbench Top (Mat_Hub20_WorkbenchBeech, ZERO crate brackets!)
    lv1.append(make_box_u("BenchTop", (bench_d + 0.02, 0.08, bench_l + 0.04), (wx, bench_h, wz), mat="Mat_Hub20_WorkbenchBeech", bevel=0.012, uv_scale=0.50))
    lv1.append(make_box_u("BenchEdgeTrim", (0.025, 0.082, bench_l + 0.04), (wx - bench_d * 0.5 - 0.015, bench_h, wz), mat="Mat_Hub20_WorkshopSteel"))

    # Structured Vulcanized Rubber Gunsmith Mat (Mat_Hub20_GunsmithMat; top at Y = bench_h + 0.052 = 0.972m!)
    mat_top_y = bench_h + 0.052
    lv1.append(make_box_u("GunsmithMat", (0.58, 0.012, 1.16), (wx - 0.06, bench_h + 0.046, wz + 0.04), mat="Mat_Hub20_GunsmithMat", bevel=0.003))

    # Red 4-Drawer Steel Tool Cabinet tucked under south end
    lv1.append(make_box_u("ToolCabBody", (0.70, 0.60, 0.68), (wx - 0.02, 0.56, wz - 0.96), mat="Mat_WeaponAccentRed", bevel=0.014))
    for d in range(4):
        dy = 0.34 + d * 0.14
        lv1.append(make_box_u(f"ToolDrawer_{d}", (0.035, 0.11, 0.60), (wx - 0.38, dy, wz - 0.96), mat="Mat_WeaponAccentRed", bevel=0.006))
        lv1.append(make_box_u(f"ToolHandle_{d}", (0.025, 0.022, 0.28), (wx - 0.405, dy + 0.02, wz - 0.96), mat="Mat_Hub20_BrushedStainless"))

    # Heavy Bench Vise (Schraubstock)
    vx, vy, vz = wx - 0.33, bench_h + 0.10, wz - 0.72
    lv1.append(make_box_u("ViseBase", (0.20, 0.09, 0.16), (vx, bench_h + 0.085, vz), mat="Mat_Hub20_WorkshopSteel", bevel=0.010))
    lv1.append(make_box_u("ViseJawF", (0.065, 0.13, 0.16), (vx + 0.05, vy + 0.045, vz), mat="Mat_Hub20_DeviceAnthracite", bevel=0.008))
    lv1.append(make_box_u("ViseJawM", (0.065, 0.13, 0.16), (vx - 0.075, vy + 0.045, vz), mat="Mat_Hub20_DeviceAnthracite", bevel=0.008))
    lv1.append(make_cyl_u("ViseScrew", 0.016, 0.26, (vx - 0.15, vy + 0.015, vz), axis='X', mat="Mat_Hub20_BrushedStainless"))
    lv1.append(make_cyl_u("ViseHandle", 0.011, 0.24, (vx - 0.25, vy + 0.015, vz), axis='Z', mat="Mat_Hub20_BrushedStainless"))

    # Wall-Mounted Tool Pegboard bolted flush onto East Pilaster inner face (X = 5.20 -> 0 pilaster clipping!)
    px = HALL_X_MAX - 0.40  # +5.20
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

    # =========================================================================
    # KINEMATIC POINT-TO-POINT ARTICULATED WORKBENCH SPRING-ARM LAMP (BUG-035!)
    # 0 gaps, 0 broken joints, hollow enamel shade + reflective interior + bulb!
    # =========================================================================
    p0 = (wx + 0.22, bench_h + 0.04, wz + 0.78)   # Heavy steel bench clamp base
    p1 = (wx + 0.22, bench_h + 0.10, wz + 0.78)   # Lower swivel drum
    p2 = (wx + 0.24, bench_h + 0.46, wz + 0.64)   # Elbow joint drum
    p3 = (wx - 0.02, bench_h + 0.66, wz + 0.32)   # Head swivel joint
    p_target = (wx - 0.08, bench_h + 0.08, wz + 0.02)  # Gunsmith mat center!

    # Shade axis pointing cleanly from p3 toward weapon on mat
    dir_v = Vector(p_target) - Vector(p3)
    dir_v.normalize()
    p_shade_top = (p3[0] + dir_v.x * 0.04, p3[1] + dir_v.y * 0.04, p3[2] + dir_v.z * 0.04)
    p_shade_bot = (p3[0] + dir_v.x * 0.19, p3[1] + dir_v.y * 0.19, p3[2] + dir_v.z * 0.19)
    p_bulb = (p3[0] + dir_v.x * 0.125, p3[1] + dir_v.y * 0.125, p3[2] + dir_v.z * 0.125)

    lv1.append(make_cyl_u("WorkLamp_Base", 0.085, 0.045, (p0[0], p0[1] + 0.022, p0[2]), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    lv1.append(make_cyl_between_u("WorkLamp_Stem", p0, p1, 0.022, mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_cyl_u("WorkLamp_Joint1", 0.024, 0.055, p1, axis='X', mat="Mat_Hub20_BrassAccent"))
    # Twin parallel lower spring-arm rods (connected exactly from p1 to p2!)
    for off in (-0.016, 0.016):
        lv1.append(make_cyl_between_u(f"WorkLamp_Arm1_{off}", (p1[0] + off, p1[1], p1[2]), (p2[0] + off, p2[1], p2[2]), 0.008, mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_cyl_u("WorkLamp_Elbow", 0.024, 0.060, p2, axis='X', mat="Mat_Hub20_BrassAccent"))
    # Twin parallel upper arm rods (connected exactly from p2 to p3!)
    for off in (-0.014, 0.014):
        lv1.append(make_cyl_between_u(f"WorkLamp_Arm2_{off}", (p2[0] + off, p2[1], p2[2]), (p3[0] + off, p3[1], p3[2]), 0.008, mat="Mat_Hub20_WorkshopSteel"))
    lv1.append(make_cyl_u("WorkLamp_Swivel", 0.022, 0.050, p3, axis='X', mat="Mat_Hub20_BrassAccent"))
    lv1.append(make_cyl_between_u("WorkLamp_Neck", p3, p_shade_top, 0.026, mat="Mat_Hub20_DeviceAnthracite"))
    lv1.extend(make_hollow_lamp_shade_u(
        "WorkLamp_Shade",
        top_u=p_shade_top,
        bottom_u=p_shade_bot,
        r_top=0.042,
        r_bot=0.135,
        outer_mat="Mat_Hub20_LampEnamel",
        inner_mat="Mat_Hub20_LampReflector",
        segments=24))
    lv1.append(make_uv_sphere_u("WorkLamp_Bulb", 0.040, p_bulb, mat="Mat_BunkerLampEmissive"))

    # Tabletop props + under-bench crates
    lv1.append(make_box_u("AmmoCan_1", (0.20, 0.22, 0.34), (wx + 0.14, bench_h + 0.15, wz + 1.15), rot_deg_u=(0, 12, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.012))
    lv1.append(make_cyl_u("OilBottle", 0.042, 0.16, (wx + 0.14, bench_h + 0.12, wz - 0.62), axis='Y', mat="Mat_QuarantineYellow"))
    lv1.append(make_box_u("UnderCrate_1", (0.62, 0.42, 0.78), (wx - 0.02, 0.47, wz + 0.85), rot_deg_u=(0, 4, 0), mat="Mat_Hub20_CrewWood", bevel=0.014))
    lv1.append(make_box_u("UnderCrate_2", (0.56, 0.36, 0.70), (wx - 0.04, 0.44, wz + 0.02), rot_deg_u=(0, -3, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.016))
    join_group(lv1, "Mod_Workbench_Lv1", (wx, 0.0, wz), parent=root_empty)

    # Hero Weapon Showcase Anchor directly on the exact top surface of GunsmithMat!
    make_empty_u("Anchor_Workbench_HeroWeapon", (wx - 0.06, mat_top_y, wz + 0.04), (0.0, 0.0, 0.0), parent=root_empty)

    # --- LEVEL 2 UPGRADE (Ammo Reloading Press + Soldering Station + Brass Tray) ---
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

    # --- LEVEL 3 UPGRADE (Precision Drill Press + Blueprint Schematic Poster + Task Lightbar) ---
    lv3 = []
    dx_d, dz_d = wx + 0.04, wz - 1.24
    lv3.append(make_box_u("Drill_Base", (0.28, 0.05, 0.34), (dx_d, bench_h + 0.065, dz_d), mat="Mat_Hub20_DeviceAnthracite", bevel=0.008))
    lv3.append(make_cyl_u("Drill_Column", 0.035, 0.72, (dx_d + 0.08, bench_h + 0.44, dz_d), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    lv3.append(make_box_u("Drill_Table", (0.20, 0.03, 0.22), (dx_d - 0.04, bench_h + 0.38, dz_d), mat="Mat_Hub20_WorkshopSteel", bevel=0.005))
    lv3.append(make_box_u("Drill_Head", (0.34, 0.18, 0.22), (dx_d - 0.02, bench_h + 0.78, dz_d), mat="Mat_Hub20_RadioHammertone", bevel=0.015))
    lv3.append(make_cyl_u("Drill_Chuck", 0.028, 0.14, (dx_d - 0.10, bench_h + 0.64, dz_d), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    # Blueprint centered cleanly in the open center pegboard bay [wz-0.43..wz+0.53] — >=18 cm clear of wrenches/hammer & screwdrivers!
    bp = make_box_u("Workbench_BlueprintPoster", (0.022, 0.60, 0.96), (px - 0.068, 1.67, wz + 0.05), mat="Mat_Hub_WorkbenchBlueprint")
    apply_planar_uv_face_fit(bp)
    lv3.append(bp)
    lv3.append(make_box_u("BenchLedHousing", (0.12, 0.05, 2.20), (px - 0.20, 2.20, wz), mat="Mat_Hub20_DeviceAnthracite"))
    lv3.append(make_box_u("BenchLedTube", (0.07, 0.02, 2.08), (px - 0.20, 2.17, wz), mat="Mat_BunkerLampEmissive"))
    join_group(lv3, "Mod_Workbench_Lv3", (wx, 0.0, wz), parent=root_empty)


# ---------------------------------------------------------------------------
# 4. MEDBAY & QUARANTINE STATION (West-North — BUG-040: Clinical Enamel & Steel!)
# ---------------------------------------------------------------------------

def build_medbay_modules(root_empty):
    # Centered cleanly between Pilaster_2 (Z_max=+0.11) and Pilaster_3 (Z_min=+2.14) & flush against West concrete wall (-5.60)!
    mx, mz = HALL_X_MIN + 0.56, 1.08  # X=-5.04, Z=+1.08 (strictly inside bay [0.11..2.14]!)
    west_wall_x = HALL_X_MIN          # -5.60 (exact West concrete wall surface!)

    # --- LEVEL 1 ---
    lv1 = []
    # Sterile Brushed Stainless Steel Medical Instrument Table with raised 3-sided lip
    lv1.append(make_box_u("MedTableTop", (0.72, 0.05, 1.38), (mx, 0.90, mz), mat="Mat_Hub20_BrushedStainless", bevel=0.008))
    lv1.append(make_box_u("MedTableBackLip", (0.025, 0.06, 1.38), (mx - 0.35, 0.95, mz), mat="Mat_Hub20_BrushedStainless"))
    lv1.append(make_box_u("MedTableShelf", (0.66, 0.035, 1.30), (mx, 0.28, mz), mat="Mat_Hub20_BrushedStainless"))
    for sx in (-0.31, 0.31):
        for sz in (-0.62, 0.62):
            lv1.append(make_cyl_u(f"MedLeg_{sx}_{sz}", 0.022, 0.88, (mx + sx, 0.44, mz + sz), axis='Y', mat="Mat_Hub20_BrushedStainless"))

    # Two Detailed Clinical Enamel First-Aid Cases (smooth white enamel, lid seam, stainless handle & latches, flush 4mm satin red cross!)
    for idx, (zo, rot) in enumerate([(-0.38, 9), (0.20, -6)]):
        bx_c, by_c, bz_c = mx + 0.03, 0.925, mz + zo
        # Lower case body + recessed lid seam + upper beveled lid
        lv1.append(make_box_u(f"MedBoxLower_{idx}", (0.40, 0.16, 0.32), local_to_world_u((bx_c, by_c, bz_c), rot, 0, 0.08, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_MedEnamelWhite", bevel=0.014))
        lv1.append(make_box_u(f"MedBoxSeam_{idx}", (0.404, 0.012, 0.324), local_to_world_u((bx_c, by_c, bz_c), rot, 0, 0.165, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_DeviceAnthracite"))
        lv1.append(make_box_u(f"MedBoxLid_{idx}", (0.40, 0.065, 0.32), local_to_world_u((bx_c, by_c, bz_c), rot, 0, 0.202, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_MedEnamelWhite", bevel=0.014))
        # Brushed stainless carry handle + 2 front snap latches
        lv1.append(make_box_u(f"MedBoxHandleBar_{idx}", (0.024, 0.018, 0.14), local_to_world_u((bx_c, by_c, bz_c), rot, 0, 0.268, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_BrushedStainless", bevel=0.004))
        for side_z in (-0.065, 0.065):
            lv1.append(make_box_u(f"MedBoxHandlePost_{idx}_{side_z}", (0.022, 0.036, 0.018), local_to_world_u((bx_c, by_c, bz_c), rot, 0, 0.248, side_z), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_BrushedStainless"))
            lv1.append(make_box_u(f"MedBoxLatch_{idx}_{side_z}", (0.016, 0.044, 0.028), local_to_world_u((bx_c, by_c, bz_c), rot, 0.204, 0.165, side_z * 1.45), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_BrushedStainless"))
        # Flush 4mm satin medical crimson red cross emblem on front face (NO glowing neon block!)
        lv1.append(make_box_u(f"MedCrossV_{idx}", (0.006, 0.11, 0.036), local_to_world_u((bx_c, by_c, bz_c), rot, 0.202, 0.09, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_RedCrossEnamel"))
        lv1.append(make_box_u(f"MedCrossH_{idx}", (0.006, 0.036, 0.11), local_to_world_u((bx_c, by_c, bz_c), rot, 0.202, 0.09, 0), rot_deg_u=(0, rot, 0), mat="Mat_Hub20_RedCrossEnamel"))

    # Detailed Wall-Mounted Clinical Medical Cabinet flush on West concrete wall (south side of bay [0.31..1.37] — >=17cm clear of MedMon!)
    cab_x = west_wall_x + 0.17
    cab_z = 0.84
    lv1.append(make_box_u("MedCabBody", (0.34, 0.82, 1.06), (cab_x, 1.88, cab_z), mat="Mat_Hub20_MedEnamelWhite", bevel=0.014))
    # Subtle dark center door seam & perimeter frame
    lv1.append(make_box_u("MedCabDoorSeam", (0.010, 0.76, 0.010), (cab_x + 0.171, 1.88, cab_z), mat="Mat_Hub20_DeviceAnthracite"))
    # Left glass-fronted door with stainless trim & chrome handle (clean dark glass — ZERO house window shutters!)
    lv1.append(make_box_u("MedCabGlassFrame", (0.018, 0.64, 0.43), (cab_x + 0.168, 1.88, cab_z - 0.255), mat="Mat_Hub20_BrushedStainless", bevel=0.004))
    lv1.append(make_box_u("MedCabGlass", (0.014, 0.58, 0.37), (cab_x + 0.174, 1.88, cab_z - 0.255), mat="Mat_VehicleGlass_Dark"))
    lv1.append(make_box_u("MedCabHandleL", (0.028, 0.14, 0.018), (cab_x + 0.184, 1.86, cab_z - 0.042), mat="Mat_Hub20_BrushedStainless", bevel=0.004))
    # Right solid enamel door with chrome handle, lock cylinder & clean flush 5mm satin red cross emblem!
    lv1.append(make_box_u("MedCabHandleR", (0.028, 0.14, 0.018), (cab_x + 0.184, 1.86, cab_z + 0.042), mat="Mat_Hub20_BrushedStainless", bevel=0.004))
    lv1.append(make_cyl_u("MedCabLock", 0.014, 0.012, (cab_x + 0.176, 1.72, cab_z + 0.042), axis='X', mat="Mat_Hub20_BrushedStainless"))
    lv1.append(make_box_u("MedCabCrossV", (0.008, 0.26, 0.082), (cab_x + 0.174, 1.89, cab_z + 0.265), mat="Mat_Hub20_RedCrossEnamel"))
    lv1.append(make_box_u("MedCabCrossH", (0.008, 0.082, 0.26), (cab_x + 0.174, 1.89, cab_z + 0.265), mat="Mat_Hub20_RedCrossEnamel"))

    # Biohazard Waste Drum (strictly inside bay [0.11..2.14], zero Pilaster_3 overlap!)
    lv1.append(make_cyl_u("BioBarrel", 0.18, 0.62, (mx + 0.08, 0.31, mz + 0.86), axis='Y', mat="Mat_QuarantineYellow"))
    lv1.append(make_cyl_u("BioBarrelLid", 0.195, 0.05, (mx + 0.08, 0.635, mz + 0.86), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    join_group(lv1, "Mod_Medbay_Lv1", (mx, 0.0, mz), parent=root_empty)

    # --- LEVEL 2 (Clinical Exam Cot with Medical Leather + IV Drip Stand + Suspended Clinical Light Hood) ---
    lv2 = []
    cx, cz = HALL_X_MIN + 2.02, mz + 0.12  # X=-3.58, Z=+1.37 (ample walkway from table X_max=-4.46!)
    lv2.append(make_box_u("ExamCot_Frame", (0.76, 0.065, 1.76), (cx, 0.68, cz), mat="Mat_Hub20_BrushedStainless", bevel=0.008))
    lv2.append(make_box_u("ExamCot_Pad", (0.72, 0.105, 1.70), (cx, 0.765, cz), mat="Mat_Hub20_MedLeather", bevel=0.028))
    lv2.append(make_box_u("ExamCot_Pillow", (0.56, 0.085, 0.32), (cx, 0.855, cz + 0.60), mat="Mat_Hub20_MedEnamelWhite", bevel=0.022))
    for sx in (-0.33, 0.33):
        for sz in (-0.80, 0.80):
            lv2.append(make_cyl_u(f"ExamCot_Leg_{sx}_{sz}", 0.022, 0.66, (cx + sx, 0.33, cz + sz), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    # IV Drip Stand beside cot
    ivx, ivz = cx - 0.56, cz + 0.62
    lv2.append(make_cyl_u("IvBase", 0.19, 0.035, (ivx, 0.0175, ivz), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    lv2.append(make_cyl_u("IvPole", 0.015, 1.92, (ivx, 0.98, ivz), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    lv2.append(make_box_u("IvBar", (0.32, 0.02, 0.02), (ivx, 1.92, ivz), mat="Mat_Hub20_BrushedStainless"))
    lv2.append(make_box_u("IvBag", (0.085, 0.19, 0.038), (ivx + 0.11, 1.74, ivz), mat="Mat_TritiumSight", bevel=0.01))
    # Overhead Clinical Light Hood centered directly over ExamCot (X=-3.58 — >=35 cm clear of VentDuct_West at X=-4.12!)
    hood_x, hood_y, hood_z = cx, 2.74, cz
    lv2.append(make_box_u("MedHood", (0.46, 0.075, 1.42), (hood_x, hood_y, hood_z), mat="Mat_Hub20_MedEnamelWhite", bevel=0.012))
    lv2.append(make_box_u("MedHoodTube", (0.30, 0.025, 1.30), (hood_x, hood_y - 0.045, hood_z), mat="Mat_BunkerLampEmissive"))
    for sz in (-0.54, 0.54):
        lv2.append(make_cyl_between_u(f"MedHoodRod_{sz}", (hood_x, hood_y + 0.035, hood_z + sz), (hood_x, HALL_H, hood_z + sz), 0.012, mat="Mat_Hub20_BrushedStainless"))
    join_group(lv2, "Mod_Medbay_Lv2", (mx, 0.0, mz), parent=root_empty)

    # --- LEVEL 3 (Antivirus Synthesis Lab: Clinical Centrifuge, Ampoule Array, Diagnostic Monitor) ---
    lv3 = []
    lv3.append(make_cyl_u("LabCentrifuge", 0.17, 0.21, (mx + 0.04, 1.03, mz + 0.54), axis='Y', mat="Mat_Hub20_MedEnamelWhite"))
    lv3.append(make_cyl_u("LabCentrifugeLid", 0.155, 0.035, (mx + 0.04, 1.15, mz + 0.54), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    lv3.append(make_box_u("LabCentrifugePanel", (0.04, 0.08, 0.14), (mx + 0.20, 1.01, mz + 0.54), mat="Mat_Hub20_DeviceAnthracite", bevel=0.005))
    lv3.append(make_box_u("LabCentrifugeLatch", (0.02, 0.025, 0.04), (mx + 0.20, 1.13, mz + 0.54), mat="Mat_Hub20_BrassAccent"))
    # Glowing Antidote Vial Array
    lv3.append(make_box_u("VialRack", (0.16, 0.045, 0.30), (mx + 0.18, 0.948, mz - 0.06), mat="Mat_Hub20_BrushedStainless"))
    for v in range(5):
        vmat = "Mat_TritiumSight" if v % 2 == 0 else "Mat_AmberEmissive"
        lv3.append(make_cyl_u(f"AntidoteVial_{v}", 0.018, 0.12, (mx + 0.18, 1.03, mz - 0.17 + v * 0.055), axis='Y', mat=vmat))
    # Wall-mounted Clinical Diagnostic Monitor (Z=1.78 -> [1.54..2.02], >=17 cm clear of MedCab [..1.37] & >=12 cm clear of Pilaster_3 [2.14..])
    lv3.append(make_box_u("MedMon_Case", (0.10, 0.44, 0.48), (west_wall_x + 0.06, 1.86, 1.78), rot_deg_u=(0, 0, 0), mat="Mat_Hub20_DeviceAnthracite", bevel=0.012))
    mon = make_box_u("MedMon_Screen", (0.018, 0.37, 0.40), (west_wall_x + 0.115, 1.86, 1.78), rot_deg_u=(0, 0, 0), mat="Mat_Hub_MedMonitor")
    apply_planar_uv_face_fit(mon)
    lv3.append(mon)
    join_group(lv3, "Mod_Medbay_Lv3", (mx, 0.0, mz), parent=root_empty)

    # Quarantine Infection Alarm Beacon centered cleanly above MedCab
    beacon = [
        make_box_u("MedBeacon_Base", (0.14, 0.18, 0.30), (west_wall_x + 0.08, 2.54, cab_z), mat="Mat_Hub20_DeviceAnthracite", bevel=0.02),
        make_box_u("MedBeacon_Lens", (0.16, 0.11, 0.22), (west_wall_x + 0.11, 2.54, cab_z), mat="Mat_EmissiveRedCross", bevel=0.02),
    ]
    join_group(beacon, "Mod_Medbay_AlarmBeacon", (west_wall_x + 0.10, 2.54, cab_z), parent=root_empty)


# ---------------------------------------------------------------------------
# 5. GARAGE BAY MODULES (Roll-Up Shutter + St. 1–3 + SUV Expedition Upgrade Kit)
# ---------------------------------------------------------------------------

def build_garage_modules(root_empty):
    gar_cx = (GAR_OPEN_X_MIN + GAR_OPEN_X_MAX) * 0.5  # +2.95
    shutter_w = GAR_OPEN_X_MAX - GAR_OPEN_X_MIN - 0.10  # 3.50

    shutter = []
    slats = 16
    slat_h = GAR_OPEN_H / slats
    for i in range(slats):
        sy = (i + 0.5) * slat_h
        shutter.append(make_box_u(f"ShutterSlat_{i}", (shutter_w, slat_h - 0.012, 0.065), (gar_cx, sy, HALL_Z_MAX + 0.18), mat="Mat_CorrugatedMetal", bevel=0.008))
    shutter.append(make_box_u("ShutterBottomBar", (shutter_w, 0.10, 0.09), (gar_cx, 0.05, HALL_Z_MAX + 0.18), mat="Mat_QuarantineYellow"))
    shutter.append(make_box_u("ShutterHandle", (0.34, 0.04, 0.06), (gar_cx, 0.32, HALL_Z_MAX + 0.11), mat="Mat_Hub20_WorkshopSteel"))
    join_group(shutter, "Mod_Garage_Shutter", (gar_cx, GAR_OPEN_H, HALL_Z_MAX + 0.18), parent=root_empty)

    gbeacon = [
        make_box_u("GarBeaconBase", (0.32, 0.16, 0.14), (gar_cx, GAR_OPEN_H + 0.46, HALL_Z_MAX - 0.06), mat="Mat_Hub20_DeviceAnthracite", bevel=0.02),
        make_box_u("GarBeaconLens", (0.24, 0.10, 0.16), (gar_cx, GAR_OPEN_H + 0.46, HALL_Z_MAX - 0.09), mat="Mat_Hub_StatusLampIdle", bevel=0.015),
    ]
    join_group(gbeacon, "Mod_Garage_StatusBeacon", (gar_cx, GAR_OPEN_H + 0.46, HALL_Z_MAX - 0.08), parent=root_empty)

    # --- GARAGE LEVEL 1 ---
    lv1 = []
    lv1.append(make_box_u("GarTrolley_Body", (0.82, 0.86, 0.48), (1.12, 0.48, 6.25), rot_deg_u=(0, 12, 0), mat="Mat_WeaponAccentRed", bevel=0.015))
    lv1.append(make_box_u("GarTrolley_Top", (0.86, 0.04, 0.52), (1.12, 0.92, 6.25), rot_deg_u=(0, 12, 0), mat="Mat_Hub20_GunsmithMat"))
    for i in range(2):
        lv1.append(make_cyl_u(f"GarSpareTire_{i}", 0.36, 0.24, (4.88, 0.12 + i * 0.25, 6.05), axis='Y', mat="Mat_Hub20_GunsmithMat"))
        lv1.append(make_cyl_u(f"GarSpareRim_{i}", 0.20, 0.26, (4.88, 0.12 + i * 0.25, 6.05), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    lv1.append(make_box_u("GarFuelCan1", (0.20, 0.48, 0.36), (4.82, 0.24, 5.25), rot_deg_u=(0, -18, 0), mat="Mat_WeaponAccentRed", bevel=0.02))
    lv1.append(make_box_u("GarFuelCan2", (0.20, 0.48, 0.36), (4.96, 0.24, 5.60), rot_deg_u=(0, 8, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.02))
    join_group(lv1, "Mod_Garage_Lv1", (gar_cx, 0.0, 7.35), parent=root_empty)

    # --- GARAGE LEVEL 2 ---
    lv2 = []
    for sx in (1.35, 4.55):
        lv2.append(make_box_u(f"LiftPost_{sx}", (0.24, 3.15, 0.28), (sx, 1.575, 7.35), mat="Mat_QuarantineYellow", bevel=0.015))
        lv2.append(make_box_u(f"LiftBase_{sx}", (0.48, 0.06, 0.52), (sx, 0.03, 7.35), mat="Mat_Hub20_BlastArmorSteel"))
        lv2.append(make_box_u(f"LiftCarriage_{sx}", (0.30, 0.52, 0.34), (sx, 0.64, 7.35), mat="Mat_Hub20_DeviceAnthracite", bevel=0.01))
        arm_dir = 1.0 if sx < 3.0 else -1.0
        lv2.append(make_box_u(f"LiftArmF_{sx}", (0.78, 0.08, 0.10), (sx + arm_dir * 0.42, 0.18, 6.95), rot_deg_u=(0, arm_dir * -24, 0), mat="Mat_Hub20_WorkshopSteel"))
        lv2.append(make_box_u(f"LiftArmR_{sx}", (0.78, 0.08, 0.10), (sx + arm_dir * 0.42, 0.18, 7.75), rot_deg_u=(0, arm_dir * 24, 0), mat="Mat_Hub20_WorkshopSteel"))
    lv2.append(make_box_u("WeldCart", (0.58, 0.62, 0.44), (1.15, 0.35, 8.85), rot_deg_u=(0, 22, 0), mat="Mat_Hub20_LockerBlue", bevel=0.015))
    lv2.append(make_cyl_u("WeldTank", 0.12, 1.32, (0.98, 0.68, 9.15), axis='Y', mat="Mat_Hub20_RadioHammertone"))
    join_group(lv2, "Mod_Garage_Lv2", (gar_cx, 0.0, 7.35), parent=root_empty)

    # --- GARAGE LEVEL 3 ---
    lv3 = []
    lv3.append(make_box_u("GantryBeam", (3.65, 0.22, 0.24), (gar_cx, 3.18, 7.35), mat="Mat_QuarantineYellow", bevel=0.015))
    lv3.append(make_box_u("GantryTrolley", (0.42, 0.28, 0.32), (gar_cx, 2.94, 7.35), mat="Mat_Hub20_DeviceAnthracite", bevel=0.015))
    lv3.append(make_cyl_u("GantryChain", 0.018, 0.56, (gar_cx, 2.54, 7.35), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    for idx, dx in enumerate((1.75, 2.38)):
        lv3.append(make_cyl_u(f"FuelDrum_{idx}", 0.29, 0.90, (dx, 0.45, 9.55), axis='Y', mat=("Mat_Hub20_RadioHammertone" if idx == 0 else "Mat_WeaponAccentRed")))
        lv3.append(make_torus_u(f"DrumRib_{idx}", 0.30, 0.018, (dx, 0.62, 9.55), mat="Mat_Hub20_WorkshopSteel"))
    lv3.append(make_box_u("GarFloodBar", (2.60, 0.10, 0.14), (gar_cx, 2.86, 5.20), mat="Mat_Hub20_DeviceAnthracite"))
    lv3.append(make_box_u("GarFloodGlow", (2.44, 0.04, 0.08), (gar_cx, 2.80, 5.20), mat="Mat_BunkerLampEmissive"))
    join_group(lv3, "Mod_Garage_Lv3", (gar_cx, 0.0, 7.35), parent=root_empty)

    # --- VEHICLE ANCHOR + ZIVILSCHUTZ EXPEDITION UPGRADE KIT ---
    veh_pos = (2.95, 0.0, 7.28)
    veh_yaw = 192.0
    make_empty_u("Anchor_Garage_Vehicle", veh_pos, (0.0, veh_yaw, 0.0), parent=root_empty)

    kit = []
    kit.append(make_box_u("Veh_WinchPlate", (1.46, 0.18, 0.22), local_to_world_u(veh_pos, veh_yaw, 0.0, 0.56, 2.30), rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_BlastArmorSteel", bevel=0.015))
    kit.append(make_cyl_u("Veh_BullTopBar", 0.032, 1.38, local_to_world_u(veh_pos, veh_yaw, 0.0, 0.96, 2.36), axis='X', rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_BlastArmorSteel"))
    kit.append(make_cyl_u("Veh_BullMidBar", 0.026, 1.24, local_to_world_u(veh_pos, veh_yaw, 0.0, 0.78, 2.38), axis='X', rot_deg_u=(0, veh_yaw, 0), mat="Mat_Hub20_BlastArmorSteel"))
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
    kit.append(make_cyl_u("Veh_RoofSpare", 0.35, 0.22, local_to_world_u(veh_pos, veh_yaw, 0.12, rack_y + 0.12, -0.78), axis='Y', mat="Mat_Hub20_GunsmithMat"))
    kit.append(make_cyl_u("Veh_RoofSpareRim", 0.19, 0.24, local_to_world_u(veh_pos, veh_yaw, 0.12, rack_y + 0.12, -0.78), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    kit.append(make_cyl_u("Veh_WhipAntenna", 0.008, 1.15, local_to_world_u(veh_pos, veh_yaw, 0.62, rack_y + 0.56, -1.16), axis='Y', rot_deg_u=(-8, veh_yaw, -6), mat="Mat_Hub20_WorkshopSteel"))
    join_group(kit, "Mod_Garage_VehicleKit", veh_pos, parent=root_empty)


# ---------------------------------------------------------------------------
# 6. SHORTWAVE RADIO & TRADER STATION (HÄNDLER — BUG-034!)
# ---------------------------------------------------------------------------

def build_radio_trader_station(root_empty):
    rx, rz, ryaw = 4.12, -3.96, -42.0
    desk_h = 0.84

    desk = []
    # Dedicated Radio Comms Desk: CrewWood top + dark linoleum work pad + welded workshop steel frame + grey cabinet pedestal
    desk.append(make_box_u("RadioDesk_Top", (1.88, 0.055, 0.86), local_to_world_u((rx, 0, rz), ryaw, 0, desk_h, 0), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.010))
    desk.append(make_box_u("RadioDesk_Pad", (1.66, 0.008, 0.68), local_to_world_u((rx, 0, rz), ryaw, 0, desk_h + 0.030, 0.03), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_GunsmithMat", bevel=0.002))
    desk.append(make_box_u("RadioDesk_Apron", (1.74, 0.055, 0.72), local_to_world_u((rx, 0, rz), ryaw, 0, desk_h - 0.055, 0), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    for sx in (-0.86, 0.86):
        for sz in (-0.36, 0.36):
            desk.append(make_box_u(f"RadioLeg_{sx}_{sz}", (0.05, desk_h - 0.03, 0.05), local_to_world_u((rx, 0, rz), ryaw, sx, (desk_h - 0.03) * 0.5, sz), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    desk.append(make_box_u("RadioDesk_Pedestal", (0.50, 0.68, 0.72), local_to_world_u((rx, 0, rz), ryaw, -0.58, 0.42, -0.02), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_CabinetGrey", bevel=0.012))

    # Shortwave Radio Transceiver Chassis (dedicated military olive hammertone steel + dark anthracite top amp!)
    rad_cx = -0.10
    desk.append(make_box_u("Radio_Chassis", (0.76, 0.36, 0.42), local_to_world_u((rx, 0, rz), ryaw, rad_cx, desk_h + 0.215, -0.10), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.016))
    # Rubber isolation feet under radio
    for fx in (-0.32, 0.32):
        for fz in (-0.15, 0.15):
            desk.append(make_cyl_u(f"Radio_Foot_{fx}_{fz}", 0.022, 0.018, local_to_world_u((rx, 0, rz), ryaw, rad_cx + fx, desk_h + 0.038, -0.10 + fz), axis='Y', mat="Mat_Hub20_GunsmithMat"))
    # Rack-mount front grab handles left & right
    for side in (-1.0, 1.0):
        hx = rad_cx + side * 0.365
        desk.append(make_box_u(f"Radio_Handle_{side}", (0.016, 0.22, 0.045), local_to_world_u((rx, 0, rz), ryaw, hx, desk_h + 0.22, 0.125), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_DeviceAnthracite", bevel=0.004))

    # Top Amplifier Unit: Matte Anthracite Electronics Enclosure + cooling louvre ribs + framed LED bezel (0% plaster!)
    desk.append(make_box_u("Radio_TopAmp", (0.64, 0.15, 0.34), local_to_world_u((rx, 0, rz), ryaw, rad_cx, desk_h + 0.47, -0.14), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_DeviceAnthracite", bevel=0.012))
    for ly_vent in (0.44, 0.47, 0.50):
        desk.append(make_box_u(f"Radio_VentSlot_{ly_vent}", (0.18, 0.010, 0.014), local_to_world_u((rx, 0, rz), ryaw, rad_cx - 0.18, desk_h + ly_vent, 0.032), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    # Recessed anodized bezel framing the compact Status LED on right-front of TopAmp
    desk.append(make_box_u("Radio_LedBezel", (0.148, 0.040, 0.018), local_to_world_u((rx, 0, rz), ryaw, rad_cx + 0.14, desk_h + 0.47, 0.031), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_WorkshopSteel", bevel=0.004))

    # Backlit Frequency Scale Faceplate (T_Bunker_RadioDial.png)
    dial = make_box_u("Radio_DialFace", (0.68, 0.24, 0.022), local_to_world_u((rx, 0, rz), ryaw, rad_cx, desk_h + 0.24, 0.114), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub_RadioDial")
    apply_planar_uv_face_fit(dial)
    desk.append(dial)

    # 4 Symmetrical Knurled Rotary Tuning Knobs centered around rad_cx = -0.10 (ZERO floating knobs — BUG-034!)
    for d_off in (-0.26, -0.13, 0.13, 0.26):
        kx = rad_cx + d_off
        desk.append(make_cyl_u(f"Radio_KnobBase_{d_off}", 0.026, 0.030, local_to_world_u((rx, 0, rz), ryaw, kx, desk_h + 0.082, 0.126), axis='Z', segments=16, rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_DeviceAnthracite"))
        desk.append(make_cyl_u(f"Radio_KnobCap_{d_off}", 0.019, 0.010, local_to_world_u((rx, 0, rz), ryaw, kx, desk_h + 0.082, 0.143), axis='Z', segments=16, rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_BrassAccent"))

    # Telescopic Antenna positioned in the clean gap between Center & Right Trader portraits (lx=-0.22, tilted slightly forward +4° so 0 board/photo clip!)
    desk.append(make_cyl_u("Radio_AntBase", 0.022, 0.06, local_to_world_u((rx, 0, rz), ryaw, -0.22, desk_h + 0.565, -0.15), axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    desk.append(make_cyl_u("Radio_AntWhip", 0.006, 0.82, local_to_world_u((rx, 0, rz), ryaw, -0.22, desk_h + 0.99, -0.12), axis='Y', rot_deg_u=(4, ryaw, 0), mat="Mat_Hub20_BrushedStainless"))

    # Point-to-Point Gooseneck Desk Microphone (0 gaps!)
    m_base = local_to_world_u((rx, 0, rz), ryaw, 0.46, desk_h + 0.045, 0.16)
    m_mid = local_to_world_u((rx, 0, rz), ryaw, 0.44, desk_h + 0.20, 0.19)
    m_top = local_to_world_u((rx, 0, rz), ryaw, 0.40, desk_h + 0.31, 0.24)
    desk.append(make_cyl_u("MicBase", 0.062, 0.026, m_base, axis='Y', mat="Mat_Hub20_DeviceAnthracite"))
    desk.append(make_cyl_between_u("MicStem1", m_base, m_mid, 0.009, mat="Mat_Hub20_WorkshopSteel"))
    desk.append(make_cyl_between_u("MicStem2", m_mid, m_top, 0.009, mat="Mat_Hub20_WorkshopSteel"))
    desk.append(make_uv_sphere_u("MicHead", 0.026, m_top, mat="Mat_Hub20_GunsmithMat", scale_u=(1.0, 1.0, 1.45)))

    # Studio Headphones resting flat & connected on left side of desk
    desk.append(make_torus_u("HeadphoneBand", 0.095, 0.011, local_to_world_u((rx, 0, rz), ryaw, 0.66, desk_h + 0.062, 0.06), rot_deg_u=(14, ryaw + 18, 0), mat="Mat_Hub20_WorkshopSteel"))
    desk.append(make_cyl_u("HeadphoneCupL", 0.044, 0.042, local_to_world_u((rx, 0, rz), ryaw, 0.58, desk_h + 0.068, 0.09), axis='Y', rot_deg_u=(14, ryaw + 18, 0), mat="Mat_Hub20_GunsmithMat"))
    desk.append(make_cyl_u("HeadphoneCupR", 0.044, 0.042, local_to_world_u((rx, 0, rz), ryaw, 0.74, desk_h + 0.068, 0.04), axis='Y', rot_deg_u=(14, ryaw + 18, 0), mat="Mat_Hub20_GunsmithMat"))

    # Trader Contact Board rising behind radio desk
    desk.append(make_box_u("TraderBoard_Back", (1.68, 0.84, 0.06), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 0.88, -0.38), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.014))
    desk.append(make_box_u("TraderBoard_Inner", (1.58, 0.74, 0.03), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 0.88, -0.345), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_GunsmithMat"))
    for sx in (-0.78, 0.78):
        desk.append(make_box_u(f"TraderBoard_Post_{sx}", (0.048, 1.32, 0.048), local_to_world_u((rx, 0, rz), ryaw, 0.04 + sx, desk_h + 0.66, -0.40), rot_deg_u=(0, ryaw, 0), mat="Mat_Hub20_WorkshopSteel"))
    # Board lamp angled downward (+20° with corrected +rx pitch sign!) onto the trader portraits
    desk.append(make_box_u("RadioBoardLamp", (0.48, 0.05, 0.14), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 1.34, -0.26), rot_deg_u=(20, ryaw, 0), mat="Mat_Hub20_LampEnamel", bevel=0.008))
    desk.append(make_box_u("RadioBoardGlow", (0.42, 0.02, 0.08), local_to_world_u((rx, 0, rz), ryaw, 0.04, desk_h + 1.31, -0.27), rot_deg_u=(20, ryaw, 0), mat="Mat_BunkerLampEmissive"))
    join_group(desk, "Mod_Radio_Desk", (rx, 0.0, rz), parent=root_empty)

    # Fine Frequency Needle strictly inside the MHz glass scale window (4.4cm tall x 4mm thin — BUG-034!)
    needle_pos = local_to_world_u((rx, 0, rz), ryaw, rad_cx - 0.075, desk_h + 0.24, 0.128)
    needle = [make_box_u("RadioNeedleBar", (0.0045, 0.044, 0.006), needle_pos, rot_deg_u=(0, ryaw, 0), mat="Mat_EmissiveRedCross")]
    join_group(needle, "Mod_Radio_Needle", needle_pos, parent=root_empty)

    # Compact Framed Status Indicator LED inside Radio_LedBezel (BUG-034!)
    led_pos = local_to_world_u((rx, 0, rz), ryaw, rad_cx + 0.14, desk_h + 0.47, 0.041)
    led = [make_box_u("RadioStatusLedMesh", (0.12, 0.022, 0.012), led_pos, rot_deg_u=(0, ryaw, 0), mat="Mat_TritiumSight")]
    join_group(led, "Mod_Radio_StatusLed", led_pos, parent=root_empty)

    # 3 Pinned Trader Portrait Plaques (smooth off-white photo card backing, zero rough plaster!)
    portrait_specs = [
        ("Mod_Radio_Portrait_Medic",         -0.48, "Mat_Hub_TraderMedic",         "Mat_TritiumSight",      3.0),
        ("Mod_Radio_Portrait_Tech",           0.04, "Mat_Hub_TraderTech",          "Mat_AmberEmissive",    -2.0),
        ("Mod_Radio_Portrait_Quartermaster",  0.56, "Mat_Hub_TraderQuartermaster", "Mat_EmissiveRedCross",  2.5),
    ]
    for pname, px_off, pmat, pin_mat, tilt_z in portrait_specs:
        ppos = local_to_world_u((rx, 0, rz), ryaw, px_off, desk_h + 0.89, -0.322)
        p_objs = []
        p_objs.append(make_box_u(f"{pname}_Backing", (0.42, 0.50, 0.014), ppos, rot_deg_u=(0, ryaw, tilt_z), mat="Mat_Hub20_MedEnamelWhite"))
        photo = make_box_u(f"{pname}_Photo", (0.37, 0.42, 0.016), local_to_world_u((rx, 0, rz), ryaw, px_off, desk_h + 0.90, -0.313), rot_deg_u=(0, ryaw, tilt_z), mat=pmat)
        apply_planar_uv_face_fit(photo)
        p_objs.append(photo)
        p_objs.append(make_cyl_u(f"{pname}_Pin", 0.016, 0.028, local_to_world_u((rx, 0, rz), ryaw, px_off, desk_h + 1.12, -0.305), axis='Z', rot_deg_u=(0, ryaw, 0), mat=pin_mat))
        join_group(p_objs, pname, ppos, parent=root_empty)


# ---------------------------------------------------------------------------
# 7. CREW QUARTERS, SUPPLY RACK & 5 SPECIALIST GEAR BAYS (South-West — BUG-039!)
# ---------------------------------------------------------------------------

def build_crew_quarters_modules(root_empty):
    # Heavy Steel 4-Tier Supply Pantry Rack along South-West wall (X = -4.15, Z = -5.12)
    sx_r, sz_r = -4.15, HALL_Z_MIN + 0.48  # -5.12 (flush in front of South curb!)
    rack = []
    rw, rd, rh = 1.84, 0.54, 2.08
    for px in (-rw * 0.5 + 0.04, rw * 0.5 - 0.04):
        for pz in (-rd * 0.5 + 0.04, rd * 0.5 - 0.04):
            rack.append(make_box_u(f"CrewRackPost_{px}_{pz}", (0.048, rh, 0.048), (sx_r + px, rh * 0.5, sz_r + pz), mat="Mat_Hub20_WorkshopSteel"))
    for sy in (0.18, 0.72, 1.26, 1.80):
        rack.append(make_box_u(f"CrewRackShelf_{sy}", (rw - 0.04, 0.04, rd - 0.04), (sx_r, sy, sz_r), mat="Mat_Hub20_CrewWood", bevel=0.006))
    # Bottom-shelf wooden ration crates & rolled spare blankets on top shelf so the rack looks lived-in (Issue #14)
    for ci, (cx_off, cw, ch, cmat) in enumerate([
        (-0.56, 0.52, 0.34, "Mat_Hub20_CrewWood"),
        (0.02,  0.48, 0.30, "Mat_Hub20_RadioHammertone"),
        (0.58,  0.46, 0.32, "Mat_Hub20_CrewWood"),
    ]):
        rack.append(make_box_u(f"CrewBottomCrate_{ci}", (cw, ch, 0.40), (sx_r + cx_off, 0.20 + ch * 0.5, sz_r), mat=cmat, bevel=0.010))
        rack.append(make_box_u(f"CrewBottomCrateTrim_{ci}", (cw + 0.012, 0.035, 0.412), (sx_r + cx_off, 0.20 + ch - 0.04, sz_r), mat="Mat_Hub20_WorkshopSteel"))
    for bi, (bx_off, bmat) in enumerate([(-0.56, "Mat_Hub20_MedLeather"), (-0.18, "Mat_Hub20_RadioHammertone"), (0.28, "Mat_Hub20_LockerBlue")]):
        rack.append(make_cyl_u(f"CrewBlanketRoll_{bi}", 0.095, 0.38, (sx_r + bx_off, 1.915, sz_r), axis='Z', mat=bmat))
        rack.append(make_box_u(f"CrewBlanketStrap_{bi}", (0.20, 0.02, 0.04), (sx_r + bx_off, 1.915, sz_r), mat="Mat_Hub20_BrassAccent"))
    rack.append(make_box_u("CrewTopTinBox", (0.34, 0.18, 0.28), (sx_r + 0.66, 1.91, sz_r), mat="Mat_Hub20_CabinetGrey", bevel=0.012))
    rack.append(make_box_u("CrewDutyBoard", (0.58, 0.44, 0.03), (sx_r + 0.58, 2.36, HALL_Z_MIN + 0.04), mat="Mat_Hub20_CrewWood", bevel=0.008))
    rack.append(make_box_u("CrewDutyPaper", (0.48, 0.34, 0.034), (sx_r + 0.58, 2.36, HALL_Z_MIN + 0.05), mat="Mat_Hub20_MedEnamelWhite"))
    join_group(rack, "Mod_Crew_SupplyRack", (sx_r, 0.0, sz_r), parent=root_empty)

    # 6 Dynamic Food Can Clusters (metallic lids + varied survival ration labels — Issue #14)
    can_label_mats = ("Mat_Hub20_RedCrossEnamel", "Mat_Hub20_RadioHammertone", "Mat_QuarantineYellow")
    for i in range(6):
        fx = sx_r - 0.68 + i * 0.27
        cans = []
        for ci, (cx, cz_o) in enumerate([(-0.052, -0.055), (0.052, -0.045), (0.0, 0.058), (0.0, -0.045)]):
            cy = 1.465 if (cx == 0.0 and cz_o == -0.045) else 1.340
            lmat = can_label_mats[(i + ci) % len(can_label_mats)]
            cans.append(make_cyl_u(f"FoodCanBody_{i}_{ci}", 0.041, 0.112, (fx + cx, cy, sz_r + cz_o), axis='Y', mat="Mat_Hub20_BrushedStainless"))
            cans.append(make_cyl_u(f"FoodCanLabel_{i}_{ci}", 0.0425, 0.082, (fx + cx, cy, sz_r + cz_o), axis='Y', mat=lmat))
        join_group(cans, f"Mod_Crew_Food_{i}", (fx, 1.30, sz_r), parent=root_empty)

    # 6 Dynamic Water Bottle / Jug Clusters (molded canister handles + clean caps)
    for i in range(6):
        wx_w = sx_r - 0.68 + i * 0.27
        jugs = [
            make_box_u(f"WaterJug_{i}", (0.155, 0.27, 0.175), (wx_w, 0.885, sz_r), mat="Mat_Hub20_LockerBlue", bevel=0.024),
            make_box_u(f"WaterHandle_{i}", (0.09, 0.025, 0.032), (wx_w - 0.015, 1.04, sz_r), mat="Mat_Hub20_LockerBlue", bevel=0.008),
            make_cyl_u(f"WaterCap_{i}", 0.028, 0.048, (wx_w + 0.035, 1.045, sz_r), axis='Y', mat="Mat_Hub20_MedEnamelWhite"),
            make_cyl_u(f"WaterBot_{i}", 0.034, 0.21, (wx_w + 0.108, 0.845, sz_r + 0.085), axis='Y', mat="Mat_Hub20_BrushedStainless"),
            make_cyl_u(f"WaterBotCap_{i}", 0.024, 0.028, (wx_w + 0.108, 0.96, sz_r + 0.085), axis='Y', mat="Mat_Hub20_DeviceAnthracite"),
        ]
        join_group(jugs, f"Mod_Crew_Water_{i}", (wx_w, 0.75, sz_r), parent=root_empty)

    # Crew Undersupplied Warning Beacon
    cwarn = [
        make_box_u("CrewWarnBase", (0.28, 0.16, 0.12), (sx_r, 2.38, HALL_Z_MIN + 0.08), mat="Mat_Hub20_DeviceAnthracite", bevel=0.02),
        make_box_u("CrewWarnLens", (0.20, 0.10, 0.14), (sx_r, 2.38, HALL_Z_MIN + 0.11), mat="Mat_Hub_StatusLampIdle", bevel=0.015),
    ]
    join_group(cwarn, "Mod_Crew_WarnBeacon", (sx_r, 2.38, HALL_Z_MIN + 0.10), parent=root_empty)

    # Dedicated Rugged Crew Mess Table + 4 Tucked Bunker Dining Chairs + Warm Tabletop Details (Issue #14!)
    # Kept strictly inside X in [-4.58, -3.12], Z in [-4.12, -2.98] -> >= 15 cm clear of Spec_Weapons, Spec_Armor, Spec_Mechanic!
    mt_x, mt_z, mt_yaw = -3.85, -3.55, 6.0
    mt = [
        # Woven low-profile bunker floor mat under table & chairs
        make_box_u("CrewMessRugOuter", (1.36, 0.008, 0.94), (mt_x, 0.004, mt_z), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_MedLeather", bevel=0.002),
        make_box_u("CrewMessRugInner", (1.22, 0.010, 0.80), (mt_x, 0.005, mt_z), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.002),
        make_box_u("CrewMessTop", (1.28, 0.055, 0.78), (mt_x, 0.76, mt_z), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.010),
        make_box_u("CrewMessApron", (1.16, 0.050, 0.66), (mt_x, 0.71, mt_z), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_WorkshopSteel"),
    ]
    for sx in (-0.56, 0.56):
        for sz in (-0.32, 0.32):
            mt.append(make_box_u(f"CrewMessLeg_{sx}_{sz}", (0.045, 0.74, 0.045), local_to_world_u((mt_x, 0, mt_z), mt_yaw, sx, 0.37, sz), rot_deg_u=(0, mt_yaw, 0), mat="Mat_Hub20_WorkshopSteel"))

    # 4 Sturdy Bunker Dining Chairs (2 North, 2 South, tucked neatly under tabletop — zero floor prop overlaps!)
    chair_specs = [
        ("ChairNW", -0.34,  0.34, 180.0 + mt_yaw - 4.0),
        ("ChairNE",  0.34,  0.34, 180.0 + mt_yaw + 6.0),
        ("ChairSW", -0.34, -0.34, mt_yaw + 5.0),
        ("ChairSE",  0.34, -0.34, mt_yaw - 7.0),
    ]
    for cname, clx, clz, cyaw in chair_specs:
        cpos = local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, clx, 0.0, clz)
        # Seat cushion & wooden seat base (Y = 0.45m)
        mt.append(make_box_u(f"{cname}_Seat", (0.38, 0.036, 0.36), (cpos[0], 0.445, cpos[2]), rot_deg_u=(0, cyaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.008))
        mt.append(make_box_u(f"{cname}_Pad", (0.34, 0.024, 0.32), (cpos[0], 0.472, cpos[2]), rot_deg_u=(0, cyaw, 0), mat="Mat_Hub20_MedLeather", bevel=0.008))
        # 4 steel chair legs
        for lx in (-0.16, 0.16):
            for lz in (-0.15, 0.15):
                leg_h = 0.84 if lz < 0 else 0.44
                mt.append(make_box_u(f"{cname}_Leg_{lx}_{lz}", (0.026, leg_h, 0.026), local_to_world_u((cpos[0], 0.0, cpos[2]), cyaw, lx, leg_h * 0.5, lz), rot_deg_u=(0, cyaw, 0), mat="Mat_Hub20_WorkshopSteel"))
        # Ergonomic curved wooden backrest slat
        mt.append(make_box_u(f"{cname}_Back", (0.36, 0.22, 0.030), local_to_world_u((cpos[0], 0.0, cpos[2]), cyaw, 0.0, 0.74, -0.155), rot_deg_u=(0, cyaw, 0), mat="Mat_Hub20_CrewWood", bevel=0.007))
        mt.append(make_box_u(f"{cname}_Rail", (0.34, 0.024, 0.024), local_to_world_u((cpos[0], 0.0, cpos[2]), cyaw, 0.0, 0.56, -0.155), rot_deg_u=(0, cyaw, 0), mat="Mat_Hub20_WorkshopSteel"))

    # Lived-in Tabletop Storytelling on East half of MessTable (clear of Mod_Crew_Spec_Medic on West half!)
    # Enamel coffee pot + 2 enamel mugs + 2 dinner plates + warm glowing tabletop storm lantern + folded notebook
    mt.append(make_cyl_u("MessCoffeePotBody", 0.068, 0.175, local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, 0.34, 0.875, -0.06), axis='Y', mat="Mat_Hub20_LockerBlue"))
    mt.append(make_cyl_u("MessCoffeePotLid", 0.056, 0.024, local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, 0.34, 0.972, -0.06), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    for mi, (mlx, mlz, mmat) in enumerate([(0.20, 0.14, "Mat_Hub20_MedEnamelWhite"), (0.44, 0.16, "Mat_Hub20_BrassAccent")]):
        mt.append(make_cyl_u(f"MessMug_{mi}", 0.040, 0.088, local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, mlx, 0.832, mlz), axis='Y', mat=mmat))
    for pi, (plx, plz) in enumerate([(0.24, -0.22), (-0.42, 0.20)]):
        mt.append(make_cyl_u(f"MessPlate_{pi}", 0.105, 0.016, local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, plx, 0.796, plz), axis='Y', mat="Mat_Hub20_MedEnamelWhite"))
    # Warm Brass Camp Lantern on table corner
    mt.append(make_cyl_u("MessLanternBase", 0.058, 0.055, local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, 0.48, 0.815, -0.20), axis='Y', mat="Mat_Hub20_BrassAccent"))
    mt.append(make_cyl_u("MessLanternGlass", 0.044, 0.115, local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, 0.48, 0.898, -0.20), axis='Y', mat="Mat_AmberEmissive"))
    mt.append(make_cyl_u("MessLanternCap", 0.062, 0.024, local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, 0.48, 0.968, -0.20), axis='Y', mat="Mat_Hub20_WorkshopSteel"))
    mt.append(make_box_u("MessLogbook", (0.20, 0.018, 0.15), local_to_world_u((mt_x, 0.0, mt_z), mt_yaw, 0.14, 0.797, -0.02), rot_deg_u=(0, mt_yaw + 14.0, 0), mat="Mat_Hub20_WorkbenchBeech", bevel=0.003))
    join_group(mt, "Mod_Crew_MessTable", (mt_x, 0.0, mt_z), parent=root_empty)

    # Cozy Wall-Mounted Kitchenette Upper Shelf, Hanging Utensils & West-Wall Sconce/Poster (Y >= 1.48m, zero floor collision — Issue #14!)
    wall_decor = []
    # Kitchenette upper spice/dish shelf mounted on South Wall above CrewProp_KitchenCounter (X = -1.68, Z = -5.42)
    kx, kz_wall = -1.68, HALL_Z_MIN + 0.16
    wall_decor.append(make_box_u("KitchenUpperShelf", (1.42, 0.036, 0.28), (kx, 1.88, kz_wall), mat="Mat_Hub20_CrewWood", bevel=0.006))
    wall_decor.append(make_box_u("KitchenShelfUnderGlow", (1.28, 0.018, 0.035), (kx, 1.855, kz_wall - 0.06), mat="Mat_AmberEmissive"))
    for bx in (-0.58, 0.0, 0.58):
        wall_decor.append(make_box_u(f"KitchenShelfBracket_{bx}", (0.032, 0.18, 0.24), (kx + bx, 1.78, kz_wall - 0.01), mat="Mat_Hub20_WorkshopSteel"))
    # Stacked bowls, spice jars & kettle on Kitchenette upper shelf
    for si, sx_off in enumerate((-0.46, -0.34, -0.22)):
        wall_decor.append(make_cyl_u(f"KitchenJar_{si}", 0.038, 0.11, (kx + sx_off, 1.955, kz_wall), axis='Y', mat="Mat_Hub20_MedEnamelWhite"))
        wall_decor.append(make_cyl_u(f"KitchenJarLid_{si}", 0.040, 0.022, (kx + sx_off, 2.02, kz_wall), axis='Y', mat="Mat_Hub20_BrassAccent"))
    wall_decor.append(make_cyl_u("KitchenKettle", 0.088, 0.145, (kx + 0.18, 1.97, kz_wall), axis='Y', mat="Mat_Hub20_BrushedStainless"))
    wall_decor.append(make_box_u("KitchenTinCaddy", (0.24, 0.15, 0.18), (kx + 0.48, 1.975, kz_wall), mat="Mat_Hub20_RadioHammertone", bevel=0.008))
    # Stainless wall rail + hanging frying pan & soup pot beneath upper shelf (Y = 1.48..1.72)
    wall_decor.append(make_cyl_u("KitchenHookRail", 0.012, 1.18, (kx, 1.68, HALL_Z_MIN + 0.06), axis='X', mat="Mat_Hub20_BrushedStainless"))
    wall_decor.append(make_cyl_u("KitchenHangPan", 0.115, 0.026, (kx - 0.26, 1.50, HALL_Z_MIN + 0.07), axis='Z', mat="Mat_Hub20_DeviceAnthracite"))
    wall_decor.append(make_box_u("KitchenHangPanHandle", (0.026, 0.16, 0.018), (kx - 0.26, 1.62, HALL_Z_MIN + 0.07), mat="Mat_Hub20_CrewWood"))
    wall_decor.append(make_cyl_u("KitchenHangPotLid", 0.095, 0.022, (kx + 0.06, 1.53, HALL_Z_MIN + 0.07), axis='Z', mat="Mat_Hub20_BrushedStainless"))
    wall_decor.append(make_cyl_u("KitchenHangMug1", 0.036, 0.078, (kx + 0.30, 1.58, HALL_Z_MIN + 0.07), axis='Y', mat="Mat_Hub20_RedCrossEnamel"))
    wall_decor.append(make_cyl_u("KitchenHangMug2", 0.036, 0.078, (kx + 0.42, 1.58, HALL_Z_MIN + 0.07), axis='Y', mat="Mat_Hub20_LockerBlue"))

    # West Wall Cozy Details (between Pilaster_0 at Z=-5.0 and Pilaster_1 at Z=-2.55 -> Z in [-4.55, -3.05], X = -5.52)
    wx_wall = HALL_X_MIN + 0.04  # -5.56
    # Framed Bunker Sector Pinboard / Safe-House Photo Frame
    wall_decor.append(make_box_u("CrewWallFrame", (0.042, 0.68, 0.96), (wx_wall + 0.02, 1.82, -3.72), mat="Mat_Hub20_CrewWood", bevel=0.008))
    wall_decor.append(make_box_u("CrewWallPoster", (0.046, 0.56, 0.84), (wx_wall + 0.024, 1.82, -3.72), mat="Mat_Hub20_WorkbenchBeech"))
    wall_decor.append(make_box_u("CrewWallNote1", (0.050, 0.20, 0.26), (wx_wall + 0.028, 1.90, -3.90), mat="Mat_Hub20_MedEnamelWhite"))
    wall_decor.append(make_box_u("CrewWallNote2", (0.050, 0.18, 0.22), (wx_wall + 0.028, 1.72, -3.52), mat="Mat_QuarantineYellow"))
    # Warm Bunker Wall Sconce Lantern above pinboard (Y = 2.34m)
    wall_decor.append(make_box_u("CrewWallSconceBack", (0.06, 0.18, 0.12), (wx_wall + 0.03, 2.34, -3.72), mat="Mat_Hub20_WorkshopSteel", bevel=0.008))
    wall_decor.append(make_cyl_u("CrewWallSconceGlow", 0.055, 0.14, (wx_wall + 0.12, 2.34, -3.72), axis='Y', mat="Mat_AmberEmissive"))
    wall_decor.append(make_cyl_u("CrewWallSconceHood", 0.095, 0.035, (wx_wall + 0.12, 2.43, -3.72), axis='Y', mat="Mat_Hub20_LampEnamel"))
    # Small Wall Coat-Hook Bar with hanging gear strap at Z = -4.45
    wall_decor.append(make_box_u("CrewCoatBar", (0.036, 0.08, 0.58), (wx_wall + 0.02, 1.72, -4.45), mat="Mat_Hub20_CrewWood", bevel=0.006))
    for hi, hz in enumerate((-4.64, -4.45, -4.26)):
        wall_decor.append(make_cyl_u(f"CrewCoatPeg_{hi}", 0.014, 0.07, (wx_wall + 0.06, 1.72, hz), axis='X', mat="Mat_Hub20_BrassAccent"))
    join_group(wall_decor, "Mod_Crew_WallDecor", (-3.50, 1.85, -4.55), parent=root_empty)

    # 5 Specialist Personal Gear Bays (all cleanly collision-free!)
    # 1) Medic: Smooth Clinical Trauma Kit resting squarely on top of Mess Table (Y_top = 0.788m!)
    m_bay = [
        make_box_u("SpecMedicCase", (0.36, 0.20, 0.26), (mt_x - 0.12, 0.89, mt_z + 0.02), rot_deg_u=(0, 18, 0), mat="Mat_Hub20_MedEnamelWhite", bevel=0.014),
        make_box_u("SpecMedicHandle", (0.12, 0.022, 0.024), (mt_x - 0.12, 1.005, mt_z + 0.02), rot_deg_u=(0, 18, 0), mat="Mat_Hub20_BrushedStainless"),
        make_box_u("SpecMedicCrossV", (0.10, 0.006, 0.032), (mt_x - 0.12, 0.992, mt_z + 0.02), rot_deg_u=(0, 18, 0), mat="Mat_Hub20_RedCrossEnamel"),
        make_box_u("SpecMedicCrossH", (0.032, 0.006, 0.10), (mt_x - 0.12, 0.992, mt_z + 0.02), rot_deg_u=(0, 18, 0), mat="Mat_Hub20_RedCrossEnamel"),
    ]
    join_group(m_bay, "Mod_Crew_Spec_Medic", (mt_x - 0.12, 0.79, mt_z + 0.02), parent=root_empty)

    # 2) Weapons Specialist: Olive Ammo Chest cleanly clear of MessTable & MapTable
    w_bay = [
        make_box_u("SpecWeapCrate", (0.54, 0.28, 0.32), (-3.55, 0.14, -2.62), rot_deg_u=(0, -10, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.014),
        make_box_u("SpecWeapLatch", (0.14, 0.05, 0.03), (-3.55, 0.25, -2.45), rot_deg_u=(0, -10, 0), mat="Mat_Hub20_BrassAccent"),
    ]
    join_group(w_bay, "Mod_Crew_Spec_Weapons", (-3.55, 0.0, -2.62), parent=root_empty)

    # 3) Armor Specialist: Ballistic Plate Carrier Stand cleanly along West Wall clear of MessTable
    a_bay = [
        make_cyl_u("SpecArmorBase", 0.20, 0.04, (-4.96, 0.02, -3.55), axis='Y', mat="Mat_Hub20_WorkshopSteel"),
        make_cyl_u("SpecArmorPost", 0.024, 1.32, (-4.96, 0.68, -3.55), axis='Y', mat="Mat_Hub20_WorkshopSteel"),
        make_box_u("SpecArmorVest", (0.42, 0.48, 0.24), (-4.96, 1.12, -3.55), rot_deg_u=(0, 28, 0), mat="Mat_Hub20_RadioHammertone", bevel=0.035),
        make_box_u("SpecArmorPlate", (0.26, 0.32, 0.28), (-4.96, 1.12, -3.55), rot_deg_u=(0, 28, 0), mat="Mat_Hub20_DeviceAnthracite", bevel=0.018),
    ]
    join_group(a_bay, "Mod_Crew_Spec_Armor", (-4.96, 0.0, -3.55), parent=root_empty)

    # 4) Cook: Camping Stove, Steel Cooking Pot & Warm Lantern resting on Kitchen Counter (X=-1.68, Z=-5.06, Y=0.92)
    c_bay = [
        make_box_u("SpecCookStove", (0.34, 0.09, 0.28), (-1.88, 0.945, -5.06), mat="Mat_Hub20_DeviceAnthracite", bevel=0.01),
        make_cyl_u("SpecCookPot", 0.12, 0.16, (-1.88, 1.07, -5.06), axis='Y', mat="Mat_Hub20_BrushedStainless"),
        make_cyl_u("SpecCookLantern", 0.065, 0.20, (-1.31, 1.00, -5.04), axis='Y', mat="Mat_AmberEmissive"),
    ]
    join_group(c_bay, "Mod_Crew_Spec_Cook", (-1.68, 0.92, -5.06), parent=root_empty)

    # 5) Mechanic: Red Diagnostic Toolbox & Car Battery Charger cleanly between Pantry, KitchenCounter & Mess Table
    me_bay = [
        make_box_u("SpecMechBox", (0.44, 0.25, 0.24), (-3.28, 0.125, -4.48), rot_deg_u=(0, 8, 0), mat="Mat_WeaponAccentRed", bevel=0.014),
        make_box_u("SpecMechBatt", (0.24, 0.21, 0.18), (-2.84, 0.105, -4.48), rot_deg_u=(0, -6, 0), mat="Mat_Hub20_GunsmithMat", bevel=0.01),
        make_box_u("SpecMechLed", (0.055, 0.035, 0.035), (-2.84, 0.22, -4.40), rot_deg_u=(0, -6, 0), mat="Mat_TritiumSight"),
    ]
    join_group(me_bay, "Mod_Crew_Spec_Mechanic", (-3.08, 0.0, -4.48), parent=root_empty)


# ---------------------------------------------------------------------------
# 8. CO-OP AIRLOCK: 4 READINESS SIGNAL LAMPS + 4 SQUAD STAGING PADS & KITS
# ---------------------------------------------------------------------------

def build_coop_airlock_modules(root_empty):
    dx, dz = -3.35, HALL_Z_MAX - 0.04
    lamp_xs = (-4.07, -3.59, -3.11, -2.63)
    for i, lx in enumerate(lamp_xs):
        lamp_objs = [
            make_cyl_u(f"CoopLampCollar_{i}", 0.080, 0.065, (lx, 2.78, dz - 0.26), axis='Z', mat="Mat_Hub20_WorkshopSteel"),
            make_cyl_u(f"CoopLampLens_{i}", 0.062, 0.055, (lx, 2.78, dz - 0.29), axis='Z', mat="Mat_Hub_StatusLampIdle"),
        ]
        join_group(lamp_objs, f"Mod_Coop_Lamp_{i}", (lx, 2.78, dz - 0.28), parent=root_empty)

    # 4 Floor Squad Staging Pads + Gear Footlockers in front of Blast Door
    pad_xs = (-4.38, -3.69, -3.00, -2.31)
    for i, px in enumerate(pad_xs):
        pad_objs = [
            make_box_u(f"CoopPadMat_{i}", (0.58, 0.012, 0.74), (px, 0.006, 3.16), mat="Mat_Hub20_GunsmithMat", bevel=0.003),
            make_box_u(f"CoopPadTrim_{i}", (0.62, 0.015, 0.05), (px, 0.0075, 2.78), mat="Mat_QuarantineYellow"),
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
    total_polys = sum(len(m.data.polygons) for m in meshes)
    total_verts = sum(len(m.data.vertices) for m in meshes)
    print(f"[BLENDER FBX] Exported modular Hub-Bunker 2.0 (Pass 3) -> {filepath}")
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
