"""
ZSE Milestone 3.0 — Blender 5.0 3D Civil-Defense Bunker Hub Diorama Generator
Builds an atmospheric Tarkov-style Central European Civil-Defense Bunker ("Zivilschutz-Bunker 04")
with clean-gritty stylized PBR geometry, real-world tri-planar box UVs, multi-material slots
matching Sprint 2 + Milestone 3 materials, and Unity-ready FBX export.

Coordinate Mapping (Blender -> Unity with axis_forward='-Z', axis_up='Y', bake_space_transform=True):
  Unity (ux, uy, uz) = (-bx, bz, -by)
  - Survivor stands at (0, 0, 0) facing +Y in Blender (-> -Z in Unity, toward Hub camera!)
  - Open front (camera side): +Y in Blender (-> -Z in Unity)
  - Back wall:                -Y in Blender (-> +Z in Unity)
  - Viewer's RIGHT (Workbench): -X in Blender (-> +X in Unity)
  - Viewer's LEFT (Door/Locker/Med/MapTable): +X in Blender (-> -X in Unity)

Dimensions: ~7.8m wide (X: -3.9..+3.9) x 8.8m deep (Y: -4.15..+4.65) x 3.45m high (Z: 0.0..3.45)
Tightly framed so BOTH the Workbench/Pegboard (Right) AND BlastDoor/Locker/MedStation/MapTable (Left)
compose richly around the central Survivor hero platform at (0, 0, 0).

Run via:
  blender --background --python Tools/Blender/build_hub_bunker.py -- <output_fbx_path> [--preview <preview_png>] [--survivor <survivor_fbx>]
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler


# ---------------------------------------------------------------------------
# Palette-Locked Material Preview Colors & Texture Mapping (for Blender QA render)
# ---------------------------------------------------------------------------

MAT_PREVIEW_COLORS = {
    "Mat_BunkerConcrete":     (0.32, 0.33, 0.32, 1.0),
    "Mat_BunkerFloorGrime":   (0.11, 0.13, 0.15, 1.0),
    "Mat_BunkerSteelDoor":    (0.14, 0.17, 0.16, 1.0),
    "Mat_BunkerWorkbench":    (0.24, 0.14, 0.09, 1.0),
    "Mat_BunkerLampEmissive": (1.00, 0.82, 0.50, 1.0),
    "Mat_MetalDark":          (0.10, 0.12, 0.14, 1.0),
    "Mat_Concrete":           (0.36, 0.37, 0.35, 1.0),
    "Mat_WoodWeathered":      (0.26, 0.18, 0.12, 1.0),
    "Mat_Plaster":            (0.55, 0.56, 0.53, 1.0),
    "Mat_RubberDark":         (0.05, 0.06, 0.07, 1.0),
    "Mat_QuarantineYellow":   (0.76, 0.50, 0.06, 1.0),
    "Mat_AmberEmissive":      (0.95, 0.60, 0.08, 1.0),
    "Mat_EmissiveRedCross":   (0.85, 0.10, 0.07, 1.0),
    "Mat_TritiumSight":       (0.20, 0.90, 0.35, 1.0),
    "Mat_WeaponAccentRed":    (0.55, 0.11, 0.08, 1.0),
    "Mat_SurvivorJacket":     (0.14, 0.20, 0.14, 1.0),
    "Mat_WindowDark":         (0.04, 0.06, 0.09, 1.0),
    "Mat_SignQuarantine":     (0.68, 0.48, 0.10, 1.0),
}

MAT_PREVIEW_TEXTURES = {
    "Mat_BunkerConcrete": "T_BunkerConcrete_Albedo.png",
    "Mat_BunkerFloorGrime": "T_BunkerFloorGrime_Albedo.png",
    "Mat_BunkerSteelDoor": "T_BunkerSteelDoor_Albedo.png",
    "Mat_BunkerWorkbench": "T_BunkerWorkbench_Albedo.png",
    "Mat_SignQuarantine": "T_SignQuarantine_Albedo.png",
    "Mat_WoodWeathered": "T_WoodWeathered_Albedo.png",
    "Mat_Concrete": "T_Concrete_Albedo.png",
}

EMISSIVE_MATS = {
    "Mat_BunkerLampEmissive": 7.5,
    "Mat_AmberEmissive": 4.8,
    "Mat_EmissiveRedCross": 5.5,
    "Mat_TritiumSight": 4.0,
}

METALLIC_MATS = {
    "Mat_BunkerSteelDoor": (0.72, 0.46),
    "Mat_MetalDark": (0.78, 0.44),
    "Mat_WeaponAccentRed": (0.35, 0.42),
    "Mat_WindowDark": (0.20, 0.12),
}


# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_material(name: str):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        bsdf = mat.node_tree.nodes.get("Principled BSDF") if mat.node_tree else None
        rgba = MAT_PREVIEW_COLORS.get(name, (0.35, 0.35, 0.35, 1.0))
        if bsdf:
            bsdf.inputs["Base Color"].default_value = rgba
            bsdf.inputs["Roughness"].default_value = 0.72
            if name in METALLIC_MATS:
                m, r = METALLIC_MATS[name]
                bsdf.inputs["Metallic"].default_value = m
                bsdf.inputs["Roughness"].default_value = r
            if name in EMISSIVE_MATS:
                bsdf.inputs["Emission Color"].default_value = rgba
                bsdf.inputs["Emission Strength"].default_value = EMISSIVE_MATS[name]
    return mat


def assign_material(obj, mat_name: str):
    mat = get_or_create_material(mat_name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat


def apply_box_uv(obj, texel_scale: float = 0.45):
    """Deterministic tri-planar box UV projection in world-meter scale."""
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


def apply_planar_uv_face_fit(obj):
    """Fits UV 0..1 cleanly to front/back faces of signs or blast doors."""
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
                u = (co.x - min_x) / span_x
                v = (co.y - min_y) / span_y
            loop[uv_layer].uv = (u, v)

    bm.to_mesh(mesh)
    bm.free()


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_BunkerConcrete", bevel=0.0, uv_scale=0.45):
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


def make_cylinder(name, radius, depth, segments=16, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", uv_scale=0.6, smooth=False):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=radius, radius2=radius, depth=depth)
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


def make_tapered_cylinder(name, r1, r2, depth, segments=14, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", uv_scale=0.6, smooth=False):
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


def make_wedge_haunch(name, width_x, depth_y, height_z, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_BunkerConcrete", uv_scale=0.45):
    """Creates a 45-degree triangular concrete corbel/haunch supporting the bunker ceiling."""
    bm = bmesh.new()
    hx = width_x * 0.5
    hy = depth_y * 0.5
    hz = height_z * 0.5
    v_f0 = bm.verts.new((-hx, -hy, hz))
    v_f1 = bm.verts.new((hx, -hy, hz))
    v_f2 = bm.verts.new((hx, -hy, -hz))
    v_b0 = bm.verts.new((-hx, hy, hz))
    v_b1 = bm.verts.new((hx, hy, hz))
    v_b2 = bm.verts.new((hx, hy, -hz))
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
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_torus_ring(name, major_r, minor_r, major_seg=24, minor_seg=10, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark"):
    """Creates a crisp steel handwheel rim or flange ring using bmesh."""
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
            x = r * ct
            y = r * st
            z = minor_r * sp
            ring.append(bm.verts.new((x, y, z)))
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
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    for poly in obj.data.polygons:
        poly.use_smooth = True
    assign_material(obj, mat)
    apply_box_uv(obj, 1.5)
    return obj


# ---------------------------------------------------------------------------
# Sub-Assemblies (Interior clear width: X = -3.85..+3.85 = 7.7m, Back Y = -4.05)
# ---------------------------------------------------------------------------

HALF_W = 3.85
BACK_Y = -4.05
CEIL_Z = 3.45


def build_bunker_shell(objs):
    """Massive reinforced-concrete German civil-defense bunker shell (7.7m W x 9.0m D x 3.45m H)."""
    # Floor slab (top at exact Z=0.0, extends far forward to Y=+5.0 so camera never sees void)
    objs.append(make_box("FloorSlab", (8.6, 9.4, 0.30), (0.0, 0.45, -0.15), mat="Mat_BunkerFloorGrime", uv_scale=0.32))

    # Back wall, Left wall (+X), Right wall (-X), Ceiling slab
    objs.append(make_box("Wall_Back", (8.6, 0.44, 3.80), (0.0, BACK_Y - 0.22, 1.75), mat="Mat_BunkerConcrete", uv_scale=0.38))
    objs.append(make_box("Wall_Left", (0.44, 9.4, 3.80), (HALF_W + 0.22, 0.45, 1.75), mat="Mat_BunkerConcrete", uv_scale=0.38))
    objs.append(make_box("Wall_Right", (0.44, 9.4, 3.80), (-HALF_W - 0.22, 0.45, 1.75), mat="Mat_BunkerConcrete", uv_scale=0.38))
    objs.append(make_box("CeilingSlab", (8.6, 9.4, 0.34), (0.0, 0.45, CEIL_Z + 0.17), mat="Mat_BunkerConcrete", uv_scale=0.36))

    # Concrete floor dado curbs along walls
    objs.append(make_box("Curb_Back", (HALF_W * 2.0, 0.18, 0.20), (0.0, BACK_Y + 0.09, 0.10), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("Curb_Left", (0.18, 8.8, 0.20), (HALF_W - 0.09, 0.4, 0.10), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("Curb_Right", (0.18, 8.8, 0.20), (-HALF_W + 0.09, 0.4, 0.10), mat="Mat_Concrete", bevel=0.02))

    # Weathered quarantine amber safety stripe band on walls (z=1.18)
    objs.append(make_box("WallStripe_BackR", (2.6, 0.025, 0.075), (-2.35, BACK_Y + 0.015, 1.18), mat="Mat_QuarantineYellow"))
    objs.append(make_box("WallStripe_BackC", (1.6, 0.025, 0.075), (0.0, BACK_Y + 0.015, 1.18), mat="Mat_QuarantineYellow"))
    objs.append(make_box("WallStripe_Right", (0.025, 7.6, 0.075), (-HALF_W + 0.015, 0.0, 1.18), mat="Mat_QuarantineYellow"))
    objs.append(make_box("WallStripe_Left", (0.025, 7.6, 0.075), (HALF_W - 0.015, 0.0, 1.18), mat="Mat_QuarantineYellow"))

    # 4 Structural Concrete Portal Frames (Pilasters + 45-deg Chamfer Haunches + Ceiling Cross-Beams)
    for idx, py in enumerate((-3.70, -1.60, 0.65, 2.95)):
        for sx in (-1, 1):
            objs.append(make_box(f"Pilaster_{idx}_{sx}", (0.38, 0.40, CEIL_Z), (sx * (HALF_W - 0.19), py, CEIL_Z * 0.5), mat="Mat_BunkerConcrete", bevel=0.02))
            rot_z = 0.0 if sx == 1 else math.pi
            objs.append(make_wedge_haunch(
                f"Haunch_{idx}_{sx}",
                width_x=0.66, depth_y=0.38, height_z=0.66,
                loc=(sx * (HALF_W - 0.71), py, CEIL_Z - 0.69), rot=(0, 0, rot_z),
                mat="Mat_BunkerConcrete"
            ))
        objs.append(make_box(f"CrossBeam_{idx}", (HALF_W * 2.0 - 0.04, 0.38, 0.36), (0.0, py, CEIL_Z - 0.18), mat="Mat_BunkerConcrete", bevel=0.02))

    # Longitudinal ceiling stringer beams framing the central bay
    for sx in (-1.68, 1.68):
        objs.append(make_box(f"CeilingStringer_{sx}", (0.24, 8.6, 0.22), (sx, 0.2, CEIL_Z - 0.11), mat="Mat_Concrete", bevel=0.015))

    # Back-wall vertical concrete buttresses framing the center hero bay & blast door
    for bx in (-1.08, 0.92):
        objs.append(make_box(f"BackButtress_{bx}", (0.30, 0.26, CEIL_Z), (bx, BACK_Y + 0.13, CEIL_Z * 0.5), mat="Mat_Concrete", bevel=0.02))

    # Recessed Steel Floor Grating Channels (flanking the central Survivor standing platform!)
    for gx in (-1.35, 1.35):
        objs.append(make_box(f"GrateFrame_{gx}", (0.50, 5.2, 0.022), (gx, -0.95, 0.011), mat="Mat_MetalDark", bevel=0.004))
        for i in range(25):
            gy = -3.45 + i * 0.205
            objs.append(make_box(f"GrateBar_{gx}_{i}", (0.42, 0.042, 0.028), (gx, gy, 0.014), mat="Mat_MetalDark"))
        for rx in (-0.12, 0.0, 0.12):
            objs.append(make_box(f"GrateLong_{gx}_{rx}", (0.022, 5.1, 0.026), (gx + rx, -0.95, 0.013), mat="Mat_MetalDark"))

    # Hero Center Survivor Standing Zone — flush flat steel-framed anti-fatigue pad around (0, 0, 0)
    objs.append(make_box("CenterPadBorder_N", (1.68, 0.07, 0.010), (0.0, -0.84, 0.005), mat="Mat_QuarantineYellow"))
    objs.append(make_box("CenterPadBorder_S", (1.68, 0.07, 0.010), (0.0, 0.84, 0.005), mat="Mat_QuarantineYellow"))
    objs.append(make_box("CenterPadBorder_E", (0.07, 1.68, 0.010), (-0.84, 0.0, 0.005), mat="Mat_MetalDark"))
    objs.append(make_box("CenterPadBorder_W", (0.07, 1.68, 0.010), (0.84, 0.0, 0.005), mat="Mat_MetalDark"))
    objs.append(make_box("CenterFloorMat", (1.42, 1.42, 0.006), (0.0, 0.0, 0.003), mat="Mat_RubberDark", bevel=0.002))


def build_mep_pipes_and_lights(objs):
    """Overhead NBC air ventilation ducts, ABC filter bank, conduits, fuse box, and industrial cage lamps."""
    # Main cylindrical ventilation duct running along upper-left ceiling (X = +2.45)
    objs.append(make_cylinder("VentDuct_Main", 0.19, 7.6, 16, (2.38, -0.2, 2.90), (math.pi * 0.5, 0, 0), "Mat_MetalDark", smooth=True))
    for fy in (-3.5, -2.1, -0.7, 0.7, 2.1):
        objs.append(make_cylinder(f"VentFlange_{fy}", 0.225, 0.065, 16, (2.38, fy, 2.90), (math.pi * 0.5, 0, 0), "Mat_MetalDark"))
        objs.append(make_box(f"VentHanger_{fy}", (0.045, 0.045, 0.50), (2.38, fy, 3.18), mat="Mat_MetalDark"))

    # Horizontal cross-duct along back wall ceiling (terminates cleanly inside BOTH side walls!)
    objs.append(make_cylinder("VentDuct_Back", 0.175, HALF_W * 2.0 + 0.10, 16, (0.0, BACK_Y + 0.42, 2.90), (0, math.pi * 0.5, 0), "Mat_MetalDark", smooth=True))
    for fx in (-2.9, -1.5, -0.1, 1.3, 2.7):
        objs.append(make_cylinder(f"VentBackFlange_{fx}", 0.21, 0.06, 16, (fx, BACK_Y + 0.42, 2.90), (0, math.pi * 0.5, 0), "Mat_MetalDark"))

    # Twin cylindrical NBC / ABC Air Filtration Canisters mounted on back-center wall (behind Survivor!)
    for idx, fx in enumerate((-0.46, 0.02)):
        objs.append(make_cylinder(f"AbcFilter_{idx}", 0.18, 0.88, 16, (fx, BACK_Y + 0.34, 2.12), (0, 0, 0), "Mat_SurvivorJacket", smooth=True))
        objs.append(make_cylinder(f"AbcFilterCapT_{idx}", 0.20, 0.06, 16, (fx, BACK_Y + 0.34, 2.57), (0, 0, 0), "Mat_MetalDark"))
        objs.append(make_cylinder(f"AbcFilterCapB_{idx}", 0.20, 0.06, 16, (fx, BACK_Y + 0.34, 1.67), (0, 0, 0), "Mat_MetalDark"))
        objs.append(make_cylinder(f"AbcFilterPipe_{idx}", 0.065, 0.40, 12, (fx, BACK_Y + 0.36, 2.76), (0, 0, 0), "Mat_MetalDark"))
        objs.append(make_box(f"AbcFilterBand_{idx}", (0.39, 0.07, 0.065), (fx, BACK_Y + 0.36, 2.14), mat="Mat_QuarantineYellow"))

    # Steel water/heating pipes along right upper wall with red shut-off valves
    for pz in (2.46, 2.64):
        objs.append(make_cylinder(f"RightPipe_{pz}", 0.038, 7.6, 12, (-HALF_W + 0.14, -0.1, pz), (math.pi * 0.5, 0, 0), "Mat_MetalDark", smooth=True))
    for vy in (-2.4, 0.3):
        objs.append(make_torus_ring(f"RedValve_{vy}", 0.09, 0.015, 16, 8, (-HALF_W + 0.24, vy, 2.46), (0, math.pi * 0.5, 0), "Mat_WeaponAccentRed"))
        objs.append(make_cylinder(f"ValveStem_{vy}", 0.018, 0.10, 8, (-HALF_W + 0.18, vy, 2.46), (0, math.pi * 0.5, 0), "Mat_MetalDark"))

    # Emergency Power Breaker / Fuse Box (Schaltkasten) on Back-Right Wall (X = -1.85)
    fx_box = -1.85
    objs.append(make_box("FuseBoxBody", (0.68, 0.22, 0.88), (fx_box, BACK_Y + 0.14, 1.72), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box("FuseBoxDoor", (0.60, 0.04, 0.80), (fx_box, BACK_Y + 0.26, 1.72), mat="Mat_Concrete", bevel=0.01))
    objs.append(make_box("FuseBoxHandle", (0.04, 0.05, 0.16), (fx_box + 0.25, BACK_Y + 0.30, 1.72), mat="Mat_MetalDark"))
    objs.append(make_box("FuseHazardPlate", (0.20, 0.02, 0.13), (fx_box - 0.12, BACK_Y + 0.29, 1.96), mat="Mat_QuarantineYellow"))
    objs.append(make_box("FuseLedGreen", (0.04, 0.03, 0.04), (fx_box + 0.16, BACK_Y + 0.29, 2.00), mat="Mat_TritiumSight"))
    objs.append(make_box("FuseLedAmber", (0.04, 0.03, 0.04), (fx_box + 0.16, BACK_Y + 0.29, 1.92), mat="Mat_AmberEmissive"))
    objs.append(make_box("FuseLedRed", (0.04, 0.03, 0.04), (fx_box + 0.16, BACK_Y + 0.29, 1.84), mat="Mat_EmissiveRedCross"))
    for cx in (fx_box - 0.16, fx_box, fx_box + 0.16):
        objs.append(make_cylinder(f"Conduit_{cx}", 0.020, 1.35, 8, (cx, BACK_Y + 0.12, 2.80), (0, 0, 0), "Mat_MetalDark"))

    # Heavy rubber generator cable snaking along floor from fuse box toward workbench
    objs.append(make_box("FloorCable1", (1.35, 0.065, 0.038), (-2.55, BACK_Y + 0.55, 0.019), (0, 0, 0.16), mat="Mat_RubberDark", bevel=0.012))
    objs.append(make_box("FloorCable2", (0.065, 2.05, 0.038), (-3.15, -2.35, 0.019), (0, 0, 0.04), mat="Mat_RubberDark", bevel=0.012))

    # 3 Overhead Industrial Ceiling Cage Lamps
    def add_ceiling_cage_lamp(tag, loc):
        lx, ly, lz = loc
        objs.append(make_cylinder(f"LampMount_{tag}", 0.09, 0.14, 12, (lx, ly, lz + 0.18), (0, 0, 0), "Mat_MetalDark"))
        objs.append(make_tapered_cylinder(f"LampShade_{tag}", 0.28, 0.11, 0.16, 16, (lx, ly, lz + 0.04), (0, 0, 0), "Mat_MetalDark"))
        objs.append(make_cylinder(f"LampBulb_{tag}", 0.10, 0.13, 14, (lx, ly, lz - 0.04), (0, 0, 0), "Mat_BunkerLampEmissive", smooth=True))
        objs.append(make_torus_ring(f"LampCageRing_{tag}", 0.145, 0.009, 16, 6, (lx, ly, lz - 0.09), (0, 0, 0), "Mat_MetalDark"))
        for i in range(4):
            ang = i * math.pi * 0.5
            objs.append(make_box(f"LampCageWire_{tag}_{i}", (0.012, 0.012, 0.15), (lx + math.cos(ang) * 0.14, ly + math.sin(ang) * 0.14, lz - 0.02), (0, 0, ang), "Mat_MetalDark"))

    add_ceiling_cage_lamp("Center", (0.0, -0.35, 2.98))
    add_ceiling_cage_lamp("Workbench", (-2.25, -1.15, 2.98))
    add_ceiling_cage_lamp("LeftBay", (2.15, -1.65, 2.98))

    # Wall-mounted Emergency Amber Bulkhead Lights
    def add_bulkhead_light(tag, loc, rot_z, mat_glow="Mat_AmberEmissive"):
        lx, ly, lz = loc
        objs.append(make_box(f"BulkBase_{tag}", (0.28, 0.11, 0.15), (lx, ly, lz), (0, 0, rot_z), "Mat_MetalDark", bevel=0.02))
        objs.append(make_box(f"BulkLens_{tag}", (0.20, 0.13, 0.09), (lx, ly, lz), (0, 0, rot_z), mat_glow, bevel=0.02))
        objs.append(make_box(f"BulkBar_{tag}", (0.24, 0.15, 0.018), (lx, ly, lz), (0, 0, rot_z), "Mat_MetalDark"))

    add_bulkhead_light("BlastDoor", (2.05, BACK_Y + 0.08, 2.66), 0.0, "Mat_AmberEmissive")
    add_bulkhead_light("RightWall", (-HALF_W + 0.08, 1.35, 2.40), math.pi * 0.5, "Mat_AmberEmissive")


def build_blast_door(objs):
    """Heavy German Civil-Defense Steel Blast Door (Drucktür) in Back-Left Wall (X = +2.05, Y = BACK_Y -> Unity Left-Back)."""
    dx, dy = 2.05, BACK_Y + 0.06
    door_w, door_h = 1.44, 2.18
    sill_h = 0.16
    top_lintel_bottom_z = sill_h + door_h  # 2.34

    # Clean non-overlapping concrete blast frame (side jambs stop FLUSH under top lintel — zero z-fighting!)
    objs.append(make_box("BlastFrame_L", (0.24, 0.34, top_lintel_bottom_z), (dx - door_w * 0.5 - 0.12, dy + 0.04, top_lintel_bottom_z * 0.5), mat="Mat_Concrete", bevel=0.025))
    objs.append(make_box("BlastFrame_R", (0.24, 0.34, top_lintel_bottom_z), (dx + door_w * 0.5 + 0.12, dy + 0.04, top_lintel_bottom_z * 0.5), mat="Mat_Concrete", bevel=0.025))
    objs.append(make_box("BlastFrame_T", (door_w + 0.48, 0.34, 0.26), (dx, dy + 0.04, top_lintel_bottom_z + 0.13), mat="Mat_Concrete", bevel=0.025))
    # Raised watertight bunker sill
    objs.append(make_box("BlastSill", (door_w, 0.40, sill_h), (dx, dy + 0.08, sill_h * 0.5), mat="Mat_Concrete", bevel=0.015))
    objs.append(make_box("BlastSillStripe", (door_w - 0.04, 0.05, 0.055), (dx, dy + 0.27, sill_h - 0.03), mat="Mat_QuarantineYellow"))

    # Steel inner door jamb (non-overlapping)
    objs.append(make_box("BlastJamb_L", (0.08, 0.22, door_h - 0.08), (dx - door_w * 0.5 + 0.04, dy + 0.06, sill_h + (door_h - 0.08) * 0.5), mat="Mat_MetalDark"))
    objs.append(make_box("BlastJamb_R", (0.08, 0.22, door_h - 0.08), (dx + door_w * 0.5 - 0.04, dy + 0.06, sill_h + (door_h - 0.08) * 0.5), mat="Mat_MetalDark"))
    objs.append(make_box("BlastJamb_T", (door_w, 0.22, 0.08), (dx, dy + 0.06, top_lintel_bottom_z - 0.04), mat="Mat_MetalDark"))

    # Heavy riveted armored steel blast door leaf (planar UV fit for T_BunkerSteelDoor!)
    leaf = make_box("BlastDoorLeaf", (door_w - 0.16, 0.14, door_h - 0.10), (dx, dy + 0.10, sill_h + (door_h - 0.10) * 0.5), mat="Mat_BunkerSteelDoor", bevel=0.018)
    apply_planar_uv_face_fit(leaf)
    objs.append(leaf)

    # Reinforced horizontal armor stiffening ribs
    for rz in (0.58, 1.94):
        objs.append(make_box(f"BlastRib_{rz}", (door_w - 0.30, 0.055, 0.09), (dx, dy + 0.185, rz), mat="Mat_MetalDark", bevel=0.01))

    # 3 Heavy cylindrical blast hinges (+X side)
    for hz in (0.54, 1.24, 1.94):
        objs.append(make_cylinder(f"BlastHinge_{hz}", 0.050, 0.22, 12, (dx + door_w * 0.5 - 0.06, dy + 0.20, hz), (0, 0, 0), "Mat_MetalDark"))
        objs.append(make_box(f"BlastHingeStrap_{hz}", (0.24, 0.045, 0.10), (dx + door_w * 0.5 - 0.18, dy + 0.19, hz), mat="Mat_MetalDark"))

    # Mechanical locking dogs (-X side)
    for lz in (0.64, 1.80):
        objs.append(make_box(f"LockDog_{lz}", (0.16, 0.07, 0.11), (dx - door_w * 0.5 + 0.14, dy + 0.20, lz), mat="Mat_MetalDark", bevel=0.01))

    # Iconic Red Circular Locking Handwheel (Handrad) with 6 spokes!
    wx, wy, wz = dx - 0.12, dy + 0.28, 1.24
    objs.append(make_cylinder("WheelHub", 0.070, 0.13, 14, (wx, dy + 0.22, wz), (math.pi * 0.5, 0, 0), "Mat_MetalDark"))
    objs.append(make_torus_ring("WheelRim", 0.23, 0.024, 24, 10, (wx, wy, wz), (math.pi * 0.5, 0, 0), "Mat_WeaponAccentRed"))
    for i in range(6):
        ang = i * (math.pi / 3.0)
        objs.append(make_cylinder(f"WheelSpoke_{i}", 0.013, 0.42, 8, (wx, wy, wz), (0, ang, 0), "Mat_MetalDark"))

    # Quarantine Notice Placard mounted beside the blast door (toward center)
    qsign = make_box("BunkerQuarantineSign", (0.72, 0.04, 0.36), (0.44, BACK_Y + 0.04, 1.78), mat="Mat_SignQuarantine")
    apply_planar_uv_face_fit(qsign)
    objs.append(qsign)


def build_workbench_right(objs):
    """Detailed Tarkov-style Gunsmith & Crafting Workbench along Viewer's RIGHT wall (Blender -X = Unity +X)."""
    wx = -HALF_W + 0.58  # -3.27 -> richly visible in right third of Hub camera!
    wy = -0.95
    bench_l = 2.75
    bench_d = 0.86
    bench_h = 0.90

    # Welded steel workbench legs & lower shelf
    for sy in (-bench_l * 0.5 + 0.12, 0.0, bench_l * 0.5 - 0.12):
        for sx in (-bench_d * 0.5 + 0.08, bench_d * 0.5 - 0.08):
            objs.append(make_box(f"BenchLeg_{sy}_{sx}", (0.065, 0.065, bench_h - 0.06), (wx + sx, wy + sy, (bench_h - 0.06) * 0.5), mat="Mat_MetalDark"))
    objs.append(make_box("BenchLowerShelf", (bench_d - 0.08, bench_l - 0.12, 0.045), (wx, wy, 0.22), mat="Mat_MetalDark", bevel=0.008))
    # Thick oiled hardwood workbench tabletop (Mat_BunkerWorkbench!)
    objs.append(make_box("BenchTop", (bench_d + 0.04, bench_l + 0.04, 0.08), (wx, wy, bench_h), mat="Mat_BunkerWorkbench", bevel=0.015, uv_scale=0.65))
    objs.append(make_box("BenchEdgeTrim", (0.038, bench_l + 0.05, 0.084), (wx + bench_d * 0.5 + 0.02, wy, bench_h), mat="Mat_MetalDark"))
    objs.append(make_box("GunsmithMat", (0.50, 0.92, 0.012), (wx + 0.08, wy - 0.12, bench_h + 0.046), mat="Mat_RubberDark", bevel=0.004))

    # Red Industrial 4-Drawer Tool Cabinet tucked under front end of workbench
    objs.append(make_box("ToolCabBody", (0.70, 0.66, 0.62), (wx + 0.02, wy + 0.88, 0.55), mat="Mat_WeaponAccentRed", bevel=0.015))
    for d in range(4):
        dz = 0.34 + d * 0.145
        objs.append(make_box(f"ToolDrawer_{d}", (0.04, 0.58, 0.115), (wx + 0.38, wy + 0.88, dz), mat="Mat_WeaponAccentRed", bevel=0.008))
        objs.append(make_box(f"ToolHandle_{d}", (0.03, 0.26, 0.024), (wx + 0.41, wy + 0.88, dz + 0.02), mat="Mat_MetalDark"))

    # Heavy Bench Vise (Schraubstock)
    vx, vy_pos, vz = wx + 0.33, wy + 0.34, bench_h + 0.11
    objs.append(make_box("ViseBase", (0.20, 0.16, 0.10), (vx, vy_pos, vz - 0.03), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_box("ViseJawFixed", (0.07, 0.16, 0.14), (vx - 0.05, vy_pos, vz + 0.05), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_box("ViseJawMove", (0.07, 0.16, 0.14), (vx + 0.08, vy_pos, vz + 0.05), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_cylinder("ViseScrew", 0.016, 0.28, 10, (vx + 0.16, vy_pos, vz + 0.02), (0, math.pi * 0.5, 0), "Mat_MetalDark"))
    objs.append(make_cylinder("ViseHandle", 0.011, 0.26, 8, (vx + 0.26, vy_pos, vz + 0.02), (math.pi * 0.5, 0, 0), "Mat_MetalDark"))

    # Wall-Mounted Tool Pegboard (Werkzeug-Lochwand) above workbench
    px = -HALF_W + 0.08
    objs.append(make_box("PegboardBacking", (0.05, 2.48, 1.00), (px, wy, 1.60), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_box("PegboardInner", (0.03, 2.36, 0.88), (px + 0.025, wy, 1.60), mat="Mat_RubberDark"))
    objs.append(make_box("UpperShelf", (0.34, 2.48, 0.05), (-HALF_W + 0.24, wy, 2.18), mat="Mat_MetalDark", bevel=0.01))
    for i, by_off in enumerate((-0.90, -0.45, 0.0, 0.45, 0.90)):
        bin_mat = "Mat_QuarantineYellow" if i % 2 == 0 else "Mat_MetalDark"
        objs.append(make_box(f"PartsBin_{i}", (0.26, 0.30, 0.18), (-HALF_W + 0.26, wy + by_off, 2.30), mat=bin_mat, bevel=0.01))

    # Crisp Hanging Tools on Pegboard
    objs.append(make_box("PegCrowbarShaft", (0.025, 0.032, 0.60), (px + 0.06, wy - 0.84, 1.58), (0.06, 0, 0), "Mat_WeaponAccentRed"))
    objs.append(make_box("PegCrowbarHook", (0.025, 0.12, 0.032), (px + 0.06, wy - 0.79, 1.87), (0.35, 0, 0), "Mat_MetalDark"))
    objs.append(make_box("PegSawTop", (0.02, 0.42, 0.028), (px + 0.06, wy - 0.34, 1.82), mat="Mat_QuarantineYellow"))
    objs.append(make_box("PegSawBlade", (0.01, 0.40, 0.018), (px + 0.06, wy - 0.34, 1.68), mat="Mat_MetalDark"))
    objs.append(make_box("PegSawHandle", (0.025, 0.09, 0.15), (px + 0.06, wy - 0.13, 1.75), mat="Mat_RubberDark"))
    for idx, (wy_o, wlen) in enumerate([(0.12, 0.40), (0.24, 0.33), (0.35, 0.26)]):
        objs.append(make_box(f"PegWrench_{idx}", (0.02, 0.032, wlen), (px + 0.06, wy + wy_o, 1.63), mat="Mat_Concrete"))
        objs.append(make_cylinder(f"PegWrenchHead_{idx}", 0.036, 0.022, 10, (px + 0.06, wy + wy_o, 1.63 + wlen * 0.5), (0, math.pi * 0.5, 0), "Mat_Concrete"))
    objs.append(make_box("PegHammerHandle", (0.026, 0.034, 0.35), (px + 0.06, wy + 0.56, 1.54), mat="Mat_WoodWeathered"))
    objs.append(make_box("PegHammerHead", (0.04, 0.15, 0.055), (px + 0.06, wy + 0.56, 1.74), mat="Mat_MetalDark", bevel=0.006))
    for s in range(4):
        objs.append(make_box(f"PegDriver_{s}", (0.02, 0.024, 0.24), (px + 0.06, wy + 0.74 + s * 0.08, 1.56), mat="Mat_MetalDark"))
        objs.append(make_box(f"PegDriverGrip_{s}", (0.028, 0.034, 0.10), (px + 0.06, wy + 0.74 + s * 0.08, 1.70), mat="Mat_WeaponAccentRed"))

    # Articulated Industrial Worklamp mounted on rear corner of workbench
    lx, ly_pos = wx - 0.22, wy - 0.90
    objs.append(make_cylinder("WorkLampBase", 0.085, 0.04, 12, (lx, ly_pos, bench_h + 0.06), (0, 0, 0), "Mat_MetalDark"))
    objs.append(make_cylinder("WorkLampArm1", 0.014, 0.46, 8, (lx + 0.06, ly_pos + 0.06, bench_h + 0.27), (-0.20, 0.25, 0), "Mat_MetalDark"))
    objs.append(make_cylinder("WorkLampArm2", 0.014, 0.42, 8, (lx + 0.22, ly_pos + 0.22, bench_h + 0.56), (0.65, 0.55, 0), "Mat_MetalDark"))
    objs.append(make_tapered_cylinder("WorkLampShade", 0.13, 0.055, 0.15, 14, (lx + 0.36, ly_pos + 0.36, bench_h + 0.60), (0.35, -0.35, 0), "Mat_MetalDark"))
    objs.append(make_cylinder("WorkLampBulb", 0.055, 0.06, 12, (lx + 0.38, ly_pos + 0.38, bench_h + 0.54), (0.35, -0.35, 0), "Mat_BunkerLampEmissive", smooth=True))

    # Workbench Tabletop Props (Ammo cans, gun receiver/barrel/mags, oil bottle)
    objs.append(make_box("AmmoCan_1", (0.20, 0.34, 0.22), (wx - 0.12, wy - 0.55, bench_h + 0.15), (0, 0, 0.18), "Mat_SurvivorJacket", bevel=0.012))
    objs.append(make_box("AmmoCanLatch", (0.04, 0.06, 0.08), (wx - 0.01, wy - 0.55, bench_h + 0.20), (0, 0, 0.18), "Mat_QuarantineYellow"))
    objs.append(make_box("AmmoCan_2", (0.20, 0.34, 0.22), (wx - 0.16, wy - 0.92, bench_h + 0.15), (0, 0, -0.08), "Mat_SurvivorJacket", bevel=0.012))
    objs.append(make_box("WorkGunReceiver", (0.06, 0.36, 0.05), (wx + 0.09, wy - 0.12, bench_h + 0.075), (0, 0, 0.22), "Mat_MetalDark", bevel=0.008))
    objs.append(make_cylinder("WorkGunBarrel", 0.014, 0.28, 10, (wx + 0.13, wy + 0.16, bench_h + 0.07), (math.pi * 0.5, 0, 0.22), "Mat_MetalDark"))
    objs.append(make_box("WorkMag1", (0.035, 0.13, 0.025), (wx - 0.06, wy + 0.04, bench_h + 0.065), (0, 0, -0.4), "Mat_MetalDark"))
    objs.append(make_box("WorkMag2", (0.035, 0.13, 0.025), (wx - 0.02, wy + 0.15, bench_h + 0.065), (0, 0, -0.2), "Mat_MetalDark"))
    objs.append(make_cylinder("OilBottle", 0.045, 0.16, 10, (wx - 0.14, wy + 0.50, bench_h + 0.12), (0, 0, 0), "Mat_QuarantineYellow"))

    # Under-bench crates
    objs.append(make_box("UnderCrate_1", (0.62, 0.80, 0.44), (wx + 0.02, wy - 0.82, 0.47), (0, 0, 0.05), "Mat_WoodWeathered", bevel=0.015))
    objs.append(make_box("UnderCrate_2", (0.56, 0.70, 0.36), (wx + 0.04, wy - 0.05, 0.43), (0, 0, -0.04), "Mat_MetalDark", bevel=0.02))
    objs.append(make_box("UnderCrateStripe", (0.58, 0.14, 0.03), (wx + 0.04, wy - 0.05, 0.62), (0, 0, -0.04), "Mat_QuarantineYellow"))

    # Back-right supply crate stack + red fuel jerrycan
    objs.append(make_box("BackCrate_Bot", (0.94, 0.64, 0.54), (-2.85, -3.15, 0.27), (0, 0, 0.14), "Mat_WoodWeathered", bevel=0.02))
    objs.append(make_box("BackCrate_Top", (0.76, 0.52, 0.40), (-2.82, -3.12, 0.74), (0, 0, -0.18), "Mat_MetalDark", bevel=0.02))
    objs.append(make_box("BackCrate_Latch", (0.14, 0.05, 0.12), (-2.82, -2.85, 0.82), (0, 0, -0.18), "Mat_QuarantineYellow"))
    objs.append(make_box("Jerrycan", (0.18, 0.36, 0.48), (-2.08, -3.35, 0.24), (0, 0, 0.32), "Mat_WeaponAccentRed", bevel=0.025))
    objs.append(make_box("JerrycanHandle", (0.05, 0.22, 0.06), (-2.08, -3.35, 0.51), (0, 0, 0.32), "Mat_WeaponAccentRed"))


def build_locker_and_medbay_left(objs):
    """Military/Civil-Defense Gear Locker (Spind) + Medical/Quarantine Station along Viewer's LEFT wall (Blender +X = Unity -X)."""
    lx = HALF_W - 0.48  # +3.37 -> cleanly visible on left side of Hub camera!
    ly_closed = -2.35
    ly_open = -1.50
    lw, ld, lh = 0.66, 0.80, 2.06

    # Closed Locker
    objs.append(make_box("LockerClosed_Body", (lw, ld, lh), (lx, ly_closed, lh * 0.5), mat="Mat_SurvivorJacket", bevel=0.015))
    for i in range(4):
        objs.append(make_box(f"LouverC_{i}", (0.03, 0.42, 0.024), (lx - lw * 0.5 - 0.01, ly_closed, 1.70 + i * 0.055), mat="Mat_MetalDark"))
    objs.append(make_box("LockerHandleC", (0.04, 0.04, 0.16), (lx - lw * 0.5 - 0.02, ly_closed + 0.28, 1.05), mat="Mat_MetalDark"))

    # Half-Open Locker (Hollow shell + interior shelves + gear + angled open door!)
    objs.append(make_box("LockerOpen_Back", (0.06, ld, lh), (lx + lw * 0.5 - 0.03, ly_open, lh * 0.5), mat="Mat_SurvivorJacket"))
    objs.append(make_box("LockerOpen_Top", (lw, ld, 0.06), (lx, ly_open, lh - 0.03), mat="Mat_SurvivorJacket"))
    objs.append(make_box("LockerOpen_Bot", (lw, ld, 0.08), (lx, ly_open, 0.04), mat="Mat_SurvivorJacket"))
    objs.append(make_box("LockerOpen_SideN", (lw, 0.05, lh), (lx, ly_open - ld * 0.5 + 0.025, lh * 0.5), mat="Mat_SurvivorJacket"))
    objs.append(make_box("LockerOpen_SideS", (lw, 0.05, lh), (lx, ly_open + ld * 0.5 - 0.025, lh * 0.5), mat="Mat_SurvivorJacket"))
    for sz in (0.62, 1.36, 1.70):
        objs.append(make_box(f"LockerShelf_{sz}", (lw - 0.08, ld - 0.08, 0.03), (lx + 0.02, ly_open, sz), mat="Mat_MetalDark"))
    objs.append(make_box("LockerVest", (0.34, 0.40, 0.36), (lx + 0.02, ly_open - 0.04, 1.00), (0, 0, 0.12), "Mat_MetalDark", bevel=0.04))
    objs.append(make_box("LockerAmmoBox", (0.28, 0.32, 0.20), (lx + 0.04, ly_open + 0.10, 1.48), (0, 0, -0.15), "Mat_QuarantineYellow", bevel=0.01))
    objs.append(make_cylinder("LockerHelmet", 0.135, 0.15, 12, (lx + 0.02, ly_open - 0.12, 1.80), (0, 0, 0), "Mat_MetalDark", smooth=True))
    objs.append(make_box("LockerMedPack", (0.26, 0.30, 0.22), (lx + 0.04, ly_open + 0.08, 0.20), (0, 0, 0.1), "Mat_Plaster", bevel=0.015))
    # Angled open locker door (hinged at BACK-NORTH edge so interior opens directly TOWARD the Hub camera!)
    door_ang = 1.05
    hinge_x = lx - lw * 0.5
    hinge_y = ly_open - ld * 0.5
    door_cx = hinge_x - math.sin(door_ang) * (ld * 0.5)
    door_cy = hinge_y + math.cos(door_ang) * (ld * 0.5)
    objs.append(make_box("LockerOpen_Door", (0.045, ld - 0.04, lh - 0.06), (door_cx, door_cy, lh * 0.5), (0, 0, door_ang), "Mat_SurvivorJacket", bevel=0.01))

    # Medical / Quarantine Station at X = +3.37, Y = -0.15..+1.15 (prominent Red Cross cabinet!)
    mx, my = HALF_W - 0.48, 0.15
    objs.append(make_box("MedTableTop", (0.66, 1.32, 0.06), (mx, my, 0.88), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_box("MedTableShelf", (0.62, 1.26, 0.04), (mx, my, 0.28), mat="Mat_MetalDark"))
    for sx in (-0.29, 0.29):
        for sy in (-0.61, 0.61):
            objs.append(make_box(f"MedLeg_{sx}_{sy}", (0.05, 0.05, 0.86), (mx + sx, my + sy, 0.43), mat="Mat_MetalDark"))

    for idx, (m_off_y, m_rot) in enumerate([(-0.30, 0.14), (0.22, -0.08)]):
        objs.append(make_box(f"MedBox_{idx}", (0.40, 0.32, 0.24), (mx - 0.04, my + m_off_y, 1.03), (0, 0, m_rot), "Mat_Plaster", bevel=0.02))
        objs.append(make_box(f"MedBoxCrossV_{idx}", (0.02, 0.06, 0.14), (mx - 0.25, my + m_off_y, 1.03), (0, 0, m_rot), "Mat_EmissiveRedCross"))
        objs.append(make_box(f"MedBoxCrossH_{idx}", (0.02, 0.14, 0.06), (mx - 0.25, my + m_off_y, 1.03), (0, 0, m_rot), "Mat_EmissiveRedCross"))

    objs.append(make_box("VialRackBase", (0.15, 0.24, 0.04), (mx - 0.12, my + 0.50, 0.93), mat="Mat_MetalDark"))
    for v in range(4):
        vmat = "Mat_AmberEmissive" if v < 2 else "Mat_TritiumSight"
        objs.append(make_cylinder(f"AntidoteVial_{v}", 0.018, 0.11, 10, (mx - 0.12, my + 0.41 + v * 0.06, 1.00), (0, 0, 0), vmat))

    # Wall-Mounted Illuminated Quarantine Medical Cabinet above table
    objs.append(make_box("MedCabBody", (0.34, 1.08, 0.76), (HALF_W - 0.24, my, 1.82), mat="Mat_Plaster", bevel=0.02))
    objs.append(make_box("MedCabGlass", (0.04, 0.48, 0.60), (HALF_W - 0.42, my + 0.22, 1.82), mat="Mat_WindowDark"))
    objs.append(make_box("MedCabCrossV", (0.04, 0.12, 0.36), (HALF_W - 0.43, my - 0.22, 1.82), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("MedCabCrossH", (0.04, 0.36, 0.12), (HALF_W - 0.43, my - 0.22, 1.82), mat="Mat_EmissiveRedCross"))

    # Quarantine Biohazard Waste Barrel
    objs.append(make_cylinder("BioBarrel", 0.21, 0.60, 16, (HALF_W - 0.62, my + 0.88, 0.30), (0, 0, 0), "Mat_QuarantineYellow", smooth=True))
    objs.append(make_cylinder("BioBarrelLid", 0.23, 0.05, 16, (HALF_W - 0.62, my + 0.88, 0.61), (0, 0, 0), "Mat_MetalDark"))


def build_tactical_map_table(objs):
    """Foreground/Side-Left Tactical Briefing Map Table with Military Radio Transceiver (Blender X = +2.15, Y = +1.65)."""
    tx, ty = 2.15, 1.65
    rot_z = -0.34
    c, s = math.cos(rot_z), math.sin(rot_z)

    def tpos(lx, ly, lz):
        return (tx + lx * c - ly * s, ty + lx * s + ly * c, lz)

    tw, td, th = 1.46, 0.82, 0.82
    objs.append(make_box("MapTable_Top", (tw, td, 0.06), tpos(0, 0, th), (0, 0, rot_z), "Mat_BunkerWorkbench", bevel=0.012))
    objs.append(make_box("MapTable_Apron", (tw - 0.08, td - 0.08, 0.07), tpos(0, 0, th - 0.05), (0, 0, rot_z), "Mat_MetalDark"))
    for sx in (-tw * 0.5 + 0.08, tw * 0.5 - 0.08):
        for sy in (-td * 0.5 + 0.08, td * 0.5 - 0.08):
            objs.append(make_box(f"MapLeg_{sx}_{sy}", (0.05, 0.05, th - 0.04), tpos(sx, sy, (th - 0.04) * 0.5), (0, 0, rot_z), "Mat_MetalDark"))

    objs.append(make_box("TacticalMapSheet", (0.74, 0.54, 0.016), tpos(-0.20, -0.02, th + 0.04), (0, 0, rot_z + 0.06), "Mat_Concrete", bevel=0.004))
    for idx, (px, py, pmat) in enumerate([
        (-0.40, 0.04, "Mat_QuarantineYellow"),
        (-0.23, -0.06, "Mat_AmberEmissive"),
        (-0.06, 0.10, "Mat_EmissiveRedCross"),
        (0.04, -0.10, "Mat_EmissiveRedCross"),
    ]):
        objs.append(make_cylinder(f"MapPin_{idx}", 0.018, 0.05, 8, tpos(px, py, th + 0.065), (0, 0, 0), pmat))

    # Rugged Field Radio Transceiver
    objs.append(make_box("RadioBody", (0.34, 0.23, 0.21), tpos(0.40, -0.12, th + 0.135), (0, 0, rot_z - 0.22), "Mat_MetalDark", bevel=0.015))
    objs.append(make_box("RadioDial", (0.15, 0.02, 0.055), tpos(0.36, -0.01, th + 0.165), (0, 0, rot_z - 0.22), "Mat_AmberEmissive"))
    objs.append(make_box("RadioLed", (0.03, 0.02, 0.03), tpos(0.48, -0.03, th + 0.185), (0, 0, rot_z - 0.22), "Mat_TritiumSight"))
    objs.append(make_cylinder("RadioAntenna", 0.008, 0.76, 8, tpos(0.52, -0.16, th + 0.58), (0.08, -0.06, 0), "Mat_MetalDark"))

    # Metal Camp Stool
    sx, sy = 1.48, 2.25
    objs.append(make_cylinder("StoolSeat", 0.18, 0.05, 14, (sx, sy, 0.50), (0, 0, 0), "Mat_RubberDark"))
    for i in range(4):
        ang = i * math.pi * 0.5 + 0.4
        objs.append(make_cylinder(
            f"StoolLeg_{i}", 0.015, 0.50, 8,
            (sx + math.cos(ang) * 0.11, sy + math.sin(ang) * 0.11, 0.25),
            (-math.sin(ang) * 0.11, math.cos(ang) * 0.11, 0), "Mat_MetalDark"
        ))


# ---------------------------------------------------------------------------
# Export & Preview Render (with real baked textures for QA!)
# ---------------------------------------------------------------------------

def join_and_export(objs, filepath, mesh_name):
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
    mat_names = [m.name for m in active.data.materials if m is not None]
    print(f"[BLENDER FBX] Exported {filepath}")
    print(f"[BLENDER FBX] Verts={len(active.data.vertices)}, Polys={len(active.data.polygons)}, Mats({len(mat_names)}): {', '.join(mat_names)}")
    return active


def attach_preview_textures(tex_dir: str):
    if not tex_dir or not os.path.isdir(tex_dir):
        return
    for mat_name, tex_file in MAT_PREVIEW_TEXTURES.items():
        mat = bpy.data.materials.get(mat_name)
        tex_path = os.path.join(tex_dir, tex_file)
        if mat and mat.node_tree and os.path.exists(tex_path):
            nt = mat.node_tree
            bsdf = nt.nodes.get("Principled BSDF")
            if bsdf:
                tex_node = nt.nodes.new("ShaderNodeTexImage")
                tex_node.image = bpy.data.images.load(tex_path)
                nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])


def render_preview(preview_path, survivor_fbx_path=None, tex_dir=None):
    scene = bpy.context.scene
    attach_preview_textures(tex_dir)

    if survivor_fbx_path and os.path.exists(survivor_fbx_path):
        bpy.ops.import_scene.fbx(filepath=survivor_fbx_path)
        for obj in bpy.context.selected_objects:
            obj.location = Vector((0.0, 0.0, 0.0))
            for slot in obj.material_slots:
                if slot.material and slot.material.node_tree:
                    mname = slot.material.name.split(".")[0]
                    if mname in MAT_PREVIEW_COLORS:
                        bsdf = slot.material.node_tree.nodes.get("Principled BSDF")
                        if bsdf:
                            bsdf.inputs["Base Color"].default_value = MAT_PREVIEW_COLORS[mname]

    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = preview_path

    world = bpy.data.worlds.new("BunkerWorld")
    scene.world = world
    if world.node_tree:
        bg = world.node_tree.nodes.get("Background")
        if bg:
            bg.inputs["Color"].default_value = (0.02, 0.03, 0.045, 1.0)
            bg.inputs["Strength"].default_value = 0.55

    # Recommended Unity Hub wide establishing camera: Unity (0, 1.58, -4.45) -> Blender (0, +4.45, 1.58), 24mm (~55 deg VFOV / ~50 deg Unity FOV)
    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 24.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector((0.0, 4.45, 1.60))
    direction = Vector((0.0, -0.55, 1.24)) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    def add_point_light(name, loc, color, energy, radius=0.25):
        ldata = bpy.data.lights.new(name=name, type='POINT')
        ldata.color = color
        ldata.energy = energy
        ldata.shadow_soft_size = radius
        lobj = bpy.data.objects.new(name=name, object_data=ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(loc)

    add_point_light("Key_CenterLamp", (0.0, 0.50, 2.72), (1.0, 0.86, 0.65), 145.0, 0.35)
    add_point_light("Key_Workbench", (-2.55, -1.10, 1.65), (1.0, 0.72, 0.30), 110.0, 0.22)
    add_point_light("Rim_CoolDepth", (0.20, -3.10, 2.30), (0.45, 0.68, 0.95), 95.0, 0.45)
    add_point_light("Accent_BlastDoor", (2.05, -3.55, 2.55), (1.0, 0.64, 0.16), 60.0, 0.25)
    add_point_light("Accent_MedCab", (3.00, 0.20, 1.80), (0.95, 0.20, 0.16), 45.0, 0.20)
    add_point_light("Fill_Front", (0.80, 3.45, 2.05), (0.65, 0.78, 0.92), 50.0, 0.60)

    os.makedirs(os.path.dirname(preview_path), exist_ok=True)
    bpy.ops.render.render(write_still=True)
    print(f"[BLENDER PREVIEW] Rendered {preview_path}")


def main():
    argv = sys.argv
    args = argv[argv.index("--") + 1:] if "--" in argv else []

    out_fbx = os.path.abspath(args[0]) if len(args) >= 1 and not args[0].startswith("--") else os.path.abspath(
        "Assets/_Project/Art/Models/Environment/Env_HubBunker.fbx"
    )
    preview_png = None
    survivor_fbx = None
    tex_dir = None
    if "--preview" in args:
        idx = args.index("--preview")
        if idx + 1 < len(args):
            preview_png = os.path.abspath(args[idx + 1])
    if "--survivor" in args:
        idx = args.index("--survivor")
        if idx + 1 < len(args):
            survivor_fbx = os.path.abspath(args[idx + 1])
    if "--texdir" in args:
        idx = args.index("--texdir")
        if idx + 1 < len(args):
            tex_dir = os.path.abspath(args[idx + 1])

    clear_scene()
    objs = []
    build_bunker_shell(objs)
    build_mep_pipes_and_lights(objs)
    build_blast_door(objs)
    build_workbench_right(objs)
    build_locker_and_medbay_left(objs)
    build_tactical_map_table(objs)

    join_and_export(objs, out_fbx, "Env_HubBunker")

    if preview_png:
        render_preview(preview_png, survivor_fbx, tex_dir)


if __name__ == "__main__":
    main()
