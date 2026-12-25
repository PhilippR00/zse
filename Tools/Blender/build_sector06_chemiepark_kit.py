"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Sector 06 (Map06_Chemiepark / Chemiepark & B54) Kit
Single-Owner builder exporting exactly 14 Sector 06 FBX assets to:
  Assets/_Project/Art/Models/Architecture/Landmarks/

Coordinate Convention (verified Phase-0 Blender->Unity FBX export, identical to build_sector05_bahnhof_kit.py):
  axis_forward='-Z', axis_up='Y', bake_space_transform=True
  Unity X = -Blender X   |   Unity Y = +Blender Z   |   Unity Z = -Blender Y
  frontSide:
    S -> Unity -Z -> Blender +Y (face_axis='+Y')
    N -> Unity +Z -> Blender -Y (face_axis='-Y')
    E -> Unity +X -> Blender -X (face_axis='-X')
    W -> Unity -X -> Blender +X (face_axis='+X')

All building Hero-Landmarks spawn at localPos=(0,0,0), rot=Identity on buildingRoot.
Every POI coordinate below is converted through u2b(ux, uy, uz) so wall alignment,
recessed notches, and D_EXT clearances are exact against the v4 floorplan JSONs.

Materials: strictly existing Assets/_Project/Art/Materials/*.mat names ONLY,
validated at runtime against disk.

Run via:
  "C:\\Program Files\\Blender Foundation\\Blender 5.0\\blender.exe" --background --python Tools/Blender/build_sector06_chemiepark_kit.py -- Assets/_Project/Art/Models/Architecture/Landmarks
"""

import json
import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler, Matrix
from mathutils.bvhtree import BVHTree

FH = 3.5

# Verified existing ZSE material preview colors (checked live against Assets/_Project/Art/Materials/*.mat)
MAT_COLORS = {
    "Mat_AsphaltRoad": (0.14, 0.14, 0.15, 1.0),
    "Mat_Concrete": (0.56, 0.55, 0.52, 1.0),
    "Mat_BunkerConcrete": (0.42, 0.42, 0.40, 1.0),
    "Mat_PrecastConcrete_Box": (0.62, 0.63, 0.60, 1.0),
    "Mat_CurbGranite": (0.48, 0.48, 0.49, 1.0),
    "Mat_ClinkerBrick": (0.46, 0.24, 0.19, 1.0),
    "Mat_Clinker_DarkBrown": (0.28, 0.16, 0.14, 1.0),
    "Mat_MetalDark": (0.15, 0.16, 0.18, 1.0),
    "Mat_Trim_Zinc": (0.62, 0.65, 0.69, 1.0),
    "Mat_CorrugatedMetal": (0.40, 0.43, 0.46, 1.0),
    "Mat_ContainerRust": (0.42, 0.22, 0.16, 1.0),
    "Mat_Furn_SteelGrey": (0.36, 0.44, 0.49, 1.0),
    "Mat_Hub20_BrushedStainless": (0.72, 0.74, 0.77, 1.0),
    "Mat_Hub20_CabinetGrey": (0.55, 0.57, 0.58, 1.0),
    "Mat_Hub20_MedEnamelWhite": (0.90, 0.91, 0.89, 1.0),
    "Mat_Hub20_LockerBlue": (0.15, 0.34, 0.58, 1.0),
    "Mat_Roof_BitumenFlat": (0.14, 0.14, 0.15, 1.0),
    "Mat_WoodWeathered": (0.38, 0.28, 0.19, 1.0),
    "Mat_Furn_MutedFabric": (0.36, 0.42, 0.32, 1.0),
    "Mat_QuarantineYellow": (0.90, 0.72, 0.10, 1.0),
    "Mat_SignQuarantine": (0.86, 0.68, 0.12, 1.0),
    "Mat_MedicalRed": (0.76, 0.12, 0.12, 1.0),
    "Mat_CarBodyRescueRed": (0.80, 0.11, 0.10, 1.0),
    "Mat_ParkingLineWhite": (0.90, 0.90, 0.86, 1.0),
    "Mat_RubberDark": (0.09, 0.09, 0.10, 1.0),
    "Mat_WindowDark": (0.06, 0.08, 0.11, 1.0),
    "Mat_WindowGlass_Clear": (0.68, 0.82, 0.88, 0.34),
    "Mat_AmberEmissive": (1.00, 0.66, 0.14, 1.0),
    "Mat_EmissiveRedCross": (0.96, 0.10, 0.10, 1.0),
    "Mat_LampEmissive": (0.96, 0.97, 0.90, 1.0),
}

# Expected 14 single-owner FBXs
EXPECTED_FBXS = [
    "Landmark_S06_TankLarge_9_5m.fbx",
    "Landmark_S06_SiloMed_7m.fbx",
    "Landmark_S06_PipeBridge_12m.fbx",
    "Landmark_S06_DekonArch.fbx",
    "Landmark_S06_IbcPalletCluster.fbx",
    "Landmark_S06_B54GantrySign.fbx",
    "Landmark_S06_TankerWreck.fbx",
    "Landmark_Labor_BiohazardRoofVents.fbx",
    "Landmark_Reaktor_PipeStacks.fbx",
    "Landmark_Leitstand_ControlGlass.fbx",
    "Landmark_Feuerwehr_RedTruckBays.fbx",
    "Landmark_Tank_ManifoldBay.fbx",
    "Landmark_Werkstor_SecurityCanopy.fbx",
    "Landmark_Kuehlwerk_CoolingFans.fbx",
]

# Floorplan specs for exact D_EXT & notch auditing (verified directly against building_*.json)
HERO_SPECS = {
    "Landmark_Labor_BiohazardRoofVents.fbx": {
        "gw": 12, "gd": 8, "cs": 2.0, "floors": 2,
        "d_ext": [(11, 2, 'E'), (10, 2, 'S'), (0, 4, 'W'), (3, 7, 'N')],
        "min_y_inside": None,
    },
    "Landmark_Reaktor_PipeStacks.fbx": {
        "gw": 13, "gd": 8, "cs": 2.0, "floors": 2,
        "d_ext": [(0, 3, 'W'), (12, 5, 'E'), (1, 0, 'S'), (5, 7, 'N')],
        "min_y_inside": None,
    },
    "Landmark_Leitstand_ControlGlass.fbx": {
        "gw": 9, "gd": 7, "cs": 2.0, "floors": 3,
        "d_ext": [(3, 0, 'S'), (2, 1, 'W'), (8, 4, 'E'), (6, 6, 'N')],
        "min_y_inside": 10.45,
    },
    "Landmark_Feuerwehr_RedTruckBays.fbx": {
        "gw": 11, "gd": 7, "cs": 2.0, "floors": 2,
        "d_ext": [(0, 2, 'W'), (7, 0, 'S'), (10, 5, 'E'), (4, 6, 'N')],
        "min_y_inside": None,
    },
    "Landmark_Tank_ManifoldBay.fbx": {
        "gw": 8, "gd": 5, "cs": 2.0, "floors": 1,
        "d_ext": [(2, 0, 'S'), (0, 3, 'W'), (7, 3, 'E')],
        "min_y_inside": None,
    },
    "Landmark_Werkstor_SecurityCanopy.fbx": {
        "gw": 8, "gd": 5, "cs": 2.0, "floors": 1,
        "d_ext": [(1, 0, 'S'), (0, 3, 'W'), (7, 3, 'E')],
        "min_y_inside": None,
    },
    "Landmark_Kuehlwerk_CoolingFans.fbx": {
        "gw": 8, "gd": 6, "cs": 2.0, "floors": 1,
        "d_ext": [(1, 0, 'S'), (7, 4, 'E'), (2, 5, 'N')],
        "min_y_inside": None,
    },
}

# Clean 3x5 vector stroke font for crisp zero-drawcall raised signage lettering
GLYPHS_3X5 = {
    "A": ["010", "101", "111", "101", "101"],
    "B": ["110", "101", "110", "101", "110"],
    "C": ["011", "100", "100", "100", "011"],
    "D": ["110", "101", "101", "101", "110"],
    "E": ["111", "100", "110", "100", "111"],
    "F": ["111", "100", "110", "100", "100"],
    "G": ["011", "100", "101", "101", "011"],
    "H": ["101", "101", "111", "101", "101"],
    "I": ["111", "010", "010", "010", "111"],
    "K": ["101", "101", "110", "101", "101"],
    "L": ["100", "100", "100", "100", "111"],
    "M": ["101", "111", "111", "101", "101"],
    "N": ["101", "111", "111", "111", "101"],
    "O": ["010", "101", "101", "101", "010"],
    "P": ["110", "101", "110", "100", "100"],
    "R": ["110", "101", "110", "101", "101"],
    "S": ["011", "100", "010", "001", "110"],
    "T": ["111", "010", "010", "010", "010"],
    "U": ["101", "101", "101", "101", "010"],
    "Ü": ["101", "101", "101", "101", "010"],  # umlaut dots added automatically
    "W": ["101", "101", "111", "111", "101"],
    "4": ["101", "101", "111", "001", "001"],
    "5": ["111", "100", "110", "001", "110"],
    " ": ["000", "000", "000", "000", "000"],
}


def u2b(ux: float, uy: float, uz: float):
    """Converts Unity building-local (X=East, Y=Up, Z=North) to Blender (X, Y, Z)."""
    return (-ux, -uz, uy)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def verify_materials_on_disk(out_dir: str):
    """Confirms every material in MAT_COLORS exists as a .mat file in Assets/_Project/Art/Materials."""
    # out_dir is .../Assets/_Project/Art/Models/Architecture/Landmarks
    art_dir = os.path.abspath(os.path.join(out_dir, "..", "..", ".."))
    mat_dir = os.path.join(art_dir, "Materials")
    if not os.path.isdir(mat_dir):
        print(f"[WARN] Could not locate Materials dir at {mat_dir}")
        return
    available = set()
    for root, _, files in os.walk(mat_dir):
        for fn in files:
            if fn.endswith(".mat"):
                available.add(fn[:-4])
    missing = [m for m in sorted(MAT_COLORS) if m not in available]
    if missing:
        raise RuntimeError(f"Unverified material names missing from {mat_dir}: {missing}")
    print(f"[S06 MATS] Verified {len(MAT_COLORS)}/{len(MAT_COLORS)} materials exist on disk.")


def get_or_create_material(name: str):
    if name not in MAT_COLORS:
        raise ValueError(f"Unverified material name '{name}' is not in MAT_COLORS!")
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            color = MAT_COLORS[name]
            bsdf.inputs["Base Color"].default_value = color
            if name == "Mat_WindowGlass_Clear":
                bsdf.inputs["Roughness"].default_value = 0.08
                bsdf.inputs["Alpha"].default_value = 0.34
            elif name in ("Mat_Hub20_BrushedStainless", "Mat_Trim_Zinc", "Mat_MetalDark", "Mat_CorrugatedMetal", "Mat_Furn_SteelGrey"):
                bsdf.inputs["Metallic"].default_value = 0.85 if name == "Mat_Hub20_BrushedStainless" else (0.72 if name == "Mat_Trim_Zinc" else 0.55)
                bsdf.inputs["Roughness"].default_value = 0.24 if name == "Mat_Hub20_BrushedStainless" else (0.34 if name == "Mat_Trim_Zinc" else 0.46)
            elif name in ("Mat_EmissiveRedCross", "Mat_AmberEmissive", "Mat_LampEmissive"):
                if "Emission Color" in bsdf.inputs:
                    bsdf.inputs["Emission Color"].default_value = color
                    bsdf.inputs["Emission Strength"].default_value = 3.0
    return mat


def assign_material(obj, mat_name: str):
    mat = get_or_create_material(mat_name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat


def apply_box_uv(obj, texel_scale: float = 0.35):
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


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete", bevel=0.0, uv_scale=0.35):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        max_b = min(size) * 0.42
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=min(bevel, max_b),
            segments=1,
            profile=0.5,
            affect='EDGES',
            clamp_overlap=True,
        )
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


def make_ubox(name, usize, uloc=(0, 0, 0), urot=(0, 0, 0), mat="Mat_Concrete", bevel=0.0, uv_scale=0.35):
    sx, sy, sz = usize
    rx, ry, rz = urot
    return make_box(name, (sx, sz, sy), loc=u2b(*uloc), rot=(-rx, rz, ry), mat=mat, bevel=bevel, uv_scale=uv_scale)


def make_cyl(name, r1, r2, depth, segments=16, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete", bevel=0.0, uv_scale=0.35):
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=r1,
        radius2=r2,
        depth=depth,
    )
    if bevel > 0.0:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=min(bevel, min(max(r1, 0.005), max(r2, 0.005), depth) * 0.35),
            segments=1,
            profile=0.5,
            affect='EDGES',
            clamp_overlap=True,
        )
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


def make_hollow_ring_u(name, r_in, r_out, height, y_bot, u_cx=0.0, u_cz=0.0, segments=32, mat="Mat_Concrete", uv_scale=0.25):
    """Builds a watertight hollow cylindrical wall ring (bunds, fan shrouds, ring foundations)."""
    bm = bmesh.new()
    y_top = y_bot + height
    v_bi, v_bo, v_ti, v_to = [], [], [], []
    for i in range(segments):
        a = (2.0 * math.pi * i) / segments
        ca, sa = math.cos(a), math.sin(a)
        v_bi.append(bm.verts.new(u2b(u_cx + ca * r_in, y_bot, u_cz + sa * r_in)))
        v_bo.append(bm.verts.new(u2b(u_cx + ca * r_out, y_bot, u_cz + sa * r_out)))
        v_ti.append(bm.verts.new(u2b(u_cx + ca * r_in, y_top, u_cz + sa * r_in)))
        v_to.append(bm.verts.new(u2b(u_cx + ca * r_out, y_top, u_cz + sa * r_out)))
    for i in range(segments):
        j = (i + 1) % segments
        bm.faces.new((v_bo[i], v_bo[j], v_to[j], v_to[i]))  # outer
        bm.faces.new((v_bi[j], v_bi[i], v_ti[i], v_ti[j]))  # inner
        bm.faces.new((v_ti[i], v_to[i], v_to[j], v_ti[j]))  # top
        bm.faces.new((v_bo[i], v_bi[i], v_bi[j], v_bo[j]))  # bottom
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_profile_ring_u(name, profile_ry, u_cx=0.0, u_cz=0.0, segments=32, mat="Mat_Hub20_BrushedStainless", uv_scale=0.25):
    """Revolves a closed (radius, uy) cross-section around vertical axis (u_cx, *, u_cz)."""
    bm = bmesh.new()
    n_p = len(profile_ry)
    rings = []
    for i in range(segments):
        a = (2.0 * math.pi * i) / segments
        ca, sa = math.cos(a), math.sin(a)
        rings.append([bm.verts.new(u2b(u_cx + ca * r, y, u_cz + sa * r)) for (r, y) in profile_ry])
    for i in range(segments):
        j = (i + 1) % segments
        for k in range(n_p):
            kn = (k + 1) % n_p
            bm.faces.new((rings[i][k], rings[j][k], rings[j][kn], rings[i][kn]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_box_between(name, p1, p2, width, thickness, mat="Mat_MetalDark", bevel=0.0, uv_scale=0.35):
    v1, v2 = Vector(p1), Vector(p2)
    diff = v2 - v1
    length = diff.length
    if length < 1e-4:
        return make_box(name, (width, thickness, 0.05), loc=tuple(v1), mat=mat, bevel=bevel, uv_scale=uv_scale)
    mid = (v1 + v2) * 0.5
    quat = diff.normalized().to_track_quat('Z', 'Y')
    return make_box(name, (width, thickness, length), loc=tuple(mid), rot=quat.to_euler('XYZ'), mat=mat, bevel=bevel, uv_scale=uv_scale)


def make_cyl_between(name, p1, p2, radius, segments=12, mat="Mat_Trim_Zinc", uv_scale=0.35):
    v1, v2 = Vector(p1), Vector(p2)
    diff = v2 - v1
    length = diff.length
    mid = (v1 + v2) * 0.5
    quat = diff.normalized().to_track_quat('Z', 'Y')
    return make_cyl(name, radius, radius, max(length, 0.01), segments=segments, loc=tuple(mid), rot=quat.to_euler('XYZ'), mat=mat, uv_scale=uv_scale)


def make_sign_box(name, size, loc=(0, 0, 0), face_axis='+Y', mat="Mat_SignQuarantine"):
    sx, sy, sz = size
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uv_layer = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
    for face in bm.faces:
        n = face.normal
        for loop in face.loops:
            co = loop.vert.co
            if face_axis == '+Y' and n.y > 0.5:
                loop[uv_layer].uv = (0.5 - (co.x / max(sx, 1e-4)), 0.5 + (co.z / max(sz, 1e-4)))
            elif face_axis == '-Y' and n.y < -0.5:
                loop[uv_layer].uv = (0.5 + (co.x / max(sx, 1e-4)), 0.5 + (co.z / max(sz, 1e-4)))
            elif face_axis == '+X' and n.x > 0.5:
                loop[uv_layer].uv = (0.5 + (co.y / max(sy, 1e-4)), 0.5 + (co.z / max(sz, 1e-4)))
            elif face_axis == '-X' and n.x < -0.5:
                loop[uv_layer].uv = (0.5 - (co.y / max(sy, 1e-4)), 0.5 + (co.z / max(sz, 1e-4)))
            else:
                loop[uv_layer].uv = (0.02, 0.02)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    assign_material(obj, mat)
    return obj


def make_block_text_u(objs, prefix, text, u_center, face_dir='S', char_h=0.55, depth=0.05, mat="Mat_ParkingLineWhite"):
    """Creates crisp raised 3D block lettering merged cleanly into one bmesh object (zero drawcall overhead)."""
    text = text.upper()
    if not text:
        return
    px = char_h / 5.0
    char_w = px * 3.0
    gap = px * 1.15
    total_w = len(text) * char_w + (len(text) - 1) * gap
    # Unity left-handed viewer axes: right = up x forward
    if face_dir == 'S':
        right = Vector((1, 0, 0))
        out = Vector((0, 0, -1))
    elif face_dir == 'N':
        right = Vector((-1, 0, 0))
        out = Vector((0, 0, 1))
    elif face_dir == 'W':
        right = Vector((0, 0, -1))
        out = Vector((-1, 0, 0))
    else:  # 'E'
        right = Vector((0, 0, 1))
        out = Vector((1, 0, 0))

    bm = bmesh.new()
    cx0, cy0, cz0 = u_center
    origin_u = Vector((cx0, cy0, cz0))
    for ci, ch in enumerate(text):
        rows = GLYPHS_3X5.get(ch, GLYPHS_3X5[" "])
        x_base = -total_w * 0.5 + ci * (char_w + gap)
        for ri, row in enumerate(rows):
            col_i = 0
            while col_i < len(row):
                if row[col_i] == "1":
                    col_j = col_i
                    while col_j + 1 < len(row) and row[col_j + 1] == "1":
                        col_j += 1
                    span = (col_j - col_i + 1)
                    ux_off = x_base + (col_i + span * 0.5) * px
                    uy_off = (2.0 - ri) * px
                    pos_u = origin_u + right * ux_off + Vector((0, uy_off, 0)) + out * (depth * 0.5)
                    sz_x = px * span * 1.04
                    if face_dir in ('S', 'N'):
                        b_size = Vector((sz_x, depth, px * 1.04))
                    else:
                        b_size = Vector((depth, sz_x, px * 1.04))
                    res = bmesh.ops.create_cube(bm, size=1.0)
                    verts = res["verts"]
                    bmesh.ops.scale(bm, vec=b_size, verts=verts)
                    bmesh.ops.translate(bm, vec=Vector(u2b(pos_u.x, pos_u.y, pos_u.z)), verts=verts)
                    col_i = col_j + 1
                else:
                    col_i += 1
        if ch == "Ü":
            for dot_c in (0.45, 2.55):
                ux_off = x_base + dot_c * px
                uy_off = 3.25 * px
                pos_u = origin_u + right * ux_off + Vector((0, uy_off, 0)) + out * (depth * 0.5)
                b_size = Vector((px * 0.82, depth, px * 0.82)) if face_dir in ('S', 'N') else Vector((depth, px * 0.82, px * 0.82))
                res = bmesh.ops.create_cube(bm, size=1.0)
                verts = res["verts"]
                bmesh.ops.scale(bm, vec=b_size, verts=verts)
                bmesh.ops.translate(bm, vec=Vector(u2b(pos_u.x, pos_u.y, pos_u.z)), verts=verts)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(prefix)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(prefix, mesh)
    bpy.context.collection.objects.link(obj)
    assign_material(obj, mat)
    apply_box_uv(obj, 0.5)
    objs.append(obj)


def make_hazard_diamond_u(objs, prefix, u_pos, face_dir='S', size=0.62, mat_inner="Mat_SignQuarantine"):
    """Framed 45-degree rotated hazard diamond plaque."""
    if face_dir in ('S', 'N'):
        objs.append(make_ubox(f"{prefix}_Frame", (size + 0.08, size + 0.08, 0.05), uloc=u_pos, urot=(0.0, 0.0, math.pi * 0.25), mat="Mat_MetalDark", bevel=0.005))
        faxis = '+Y' if face_dir == 'S' else '-Y'
        off_z = -0.028 if face_dir == 'S' else 0.028
        objs.append(make_ubox(f"{prefix}_Plate", (size, size, 0.055), uloc=(u_pos[0], u_pos[1], u_pos[2] + off_z), urot=(0.0, 0.0, math.pi * 0.25), mat=mat_inner))
    else:
        objs.append(make_ubox(f"{prefix}_Frame", (0.05, size + 0.08, size + 0.08), uloc=u_pos, urot=(math.pi * 0.25, 0.0, 0.0), mat="Mat_MetalDark", bevel=0.005))
        off_x = -0.028 if face_dir == 'W' else 0.028
        objs.append(make_ubox(f"{prefix}_Plate", (0.055, size, size), uloc=(u_pos[0] + off_x, u_pos[1], u_pos[2]), urot=(math.pi * 0.25, 0.0, 0.0), mat=mat_inner))


def make_railing_u(objs, prefix, u1, u2, height=1.08, post_step=2.2, mat="Mat_QuarantineYellow"):
    v1 = Vector(u2b(*u1))
    v2 = Vector(u2b(*u2))
    length = (v2 - v1).length
    if length < 0.22:
        return
    up = Vector((0, 0, 1))
    objs.append(make_box_between(f"{prefix}_Top", v1 + up * height, v2 + up * height, 0.055, 0.055, mat=mat))
    objs.append(make_box_between(f"{prefix}_Mid", v1 + up * (height * 0.52), v2 + up * (height * 0.52), 0.036, 0.036, mat=mat))
    objs.append(make_box_between(f"{prefix}_Kick", v1 + up * 0.075, v2 + up * 0.075, 0.028, 0.13, mat="Mat_MetalDark"))
    n_spans = max(1, int(round(length / post_step)))
    for i in range(n_spans + 1):
        p = v1.lerp(v2, i / n_spans)
        objs.append(make_box(f"{prefix}_Post_{i}", (0.052, 0.052, height), loc=(p.x, p.y, p.z + height * 0.5), mat="Mat_MetalDark", bevel=0.005))


def make_circle_railing_u(objs, prefix, radius, y_base, u_cx=0.0, u_cz=0.0, height=1.08, segments=28, mat="Mat_QuarantineYellow"):
    for i in range(segments):
        a0 = (2.0 * math.pi * i) / segments
        a1 = (2.0 * math.pi * (i + 1)) / segments
        p0 = u2b(u_cx + math.cos(a0) * radius, y_base, u_cz + math.sin(a0) * radius)
        p1 = u2b(u_cx + math.cos(a1) * radius, y_base, u_cz + math.sin(a1) * radius)
        up = Vector((0, 0, 1))
        v0, v1 = Vector(p0), Vector(p1)
        objs.append(make_box_between(f"{prefix}_T_{i}", v0 + up * height, v1 + up * height, 0.05, 0.05, mat=mat))
        objs.append(make_box_between(f"{prefix}_M_{i}", v0 + up * (height * 0.52), v1 + up * (height * 0.52), 0.036, 0.036, mat=mat))
        objs.append(make_box_between(f"{prefix}_K_{i}", v0 + up * 0.07, v1 + up * 0.07, 0.028, 0.12, mat="Mat_MetalDark"))
        if i % 2 == 0:
            objs.append(make_box(f"{prefix}_P_{i}", (0.05, 0.05, height), loc=(v0.x, v0.y, v0.z + height * 0.5), mat="Mat_MetalDark"))


def make_caged_ladder_u(objs, prefix, u_bot, u_top, out_dir='E', width=0.46, step=0.34, cage_start_y=2.2, mat="Mat_MetalDark", rung_mat="Mat_Trim_Zinc"):
    """Builds a vertical steel industrial ladder with safety hoops starting at cage_start_y."""
    bx, by, bz = u_bot
    tx, ty, tz = u_top
    half_w = width * 0.5
    if out_dir in ('E', 'W'):
        off = Vector((0, 0, half_w))
        normal = Vector((1 if out_dir == 'E' else -1, 0, 0))
    else:
        off = Vector((half_w, 0, 0))
        normal = Vector((0, 0, 1 if out_dir == 'N' else -1))

    for si, sgn in enumerate((-1.0, 1.0)):
        p1 = u2b(bx + off.x * sgn, by, bz + off.z * sgn)
        p2 = u2b(tx + off.x * sgn, ty, tz + off.z * sgn)
        objs.append(make_box_between(f"{prefix}_Rail_{si}", p1, p2, 0.05, 0.06, mat=mat))
    # Stand-off brackets anchoring back to wall/tank shell
    n_brk = max(2, int((ty - by) / 2.2) + 1)
    for bi in range(n_brk):
        hy = by + (ty - by) * (bi / max(1, n_brk - 1))
        for sgn in (-1.0, 1.0):
            p_a = u2b(bx + off.x * sgn, hy, bz + off.z * sgn)
            p_b = u2b(bx + off.x * sgn - normal.x * 0.24, hy, bz + off.z * sgn - normal.z * 0.24)
            objs.append(make_box_between(f"{prefix}_Brk_{bi}_{sgn:.0f}", p_a, p_b, 0.045, 0.045, mat=mat))
    v_bot = Vector((bx, by, bz))
    v_top = Vector((tx, ty, tz))
    n_rungs = max(2, int((ty - by) / step))
    for ri in range(1, n_rungs):
        c = v_bot.lerp(v_top, ri / n_rungs)
        objs.append(make_cyl_between(f"{prefix}_Rung_{ri}", u2b(c.x - off.x, c.y, c.z - off.z), u2b(c.x + off.x, c.y, c.z + off.z), 0.018, 6, mat=rung_mat))

    # Safety cage hoops + 3 vertical hoop straps
    hoop_r = 0.39
    hy = max(by + 2.2, cage_start_y)
    hoop_ys = []
    while hy <= ty - 0.15:
        hoop_ys.append(hy)
        hy += 1.15
    if hoop_ys:
        hc_x = bx + normal.x * hoop_r
        hc_z = bz + normal.z * hoop_r
        for hi, y in enumerate(hoop_ys):
            objs.append(make_hollow_ring_u(f"{prefix}_Hoop_{hi}", hoop_r - 0.025, hoop_r + 0.02, 0.05, y, hc_x, hc_z, segments=14, mat="Mat_QuarantineYellow" if hi == 0 else "Mat_Trim_Zinc"))
        for ang_deg in (-65, 0, 65):
            base_ang = math.atan2(normal.z, normal.x) + math.radians(ang_deg)
            sx = hc_x + math.cos(base_ang) * hoop_r
            sz = hc_z + math.sin(base_ang) * hoop_r
            objs.append(make_box_between(f"{prefix}_Strap_{ang_deg}", u2b(sx, hoop_ys[0], sz), u2b(sx, hoop_ys[-1] + 0.05, sz), 0.036, 0.028, mat="Mat_Trim_Zinc"))


def make_cantilever_hood_u(objs, prefix, wall_u, face_dir, width=3.2, proj=1.35, y_top=3.05, deck_mat="Mat_MetalDark", trim_mat="Mat_QuarantineYellow"):
    """Column-free cantilevered rain hood guaranteed clear of D_EXT raycasts."""
    wx, wz = wall_u
    if face_dir == 'S':
        objs.append(make_ubox(f"{prefix}_Deck", (width, 0.14, proj), uloc=(wx, y_top, wz - proj * 0.5), mat=deck_mat, bevel=0.012))
        objs.append(make_ubox(f"{prefix}_Trim", (width + 0.08, 0.12, 0.09), uloc=(wx, y_top - 0.02, wz - proj), mat=trim_mat))
        objs.append(make_ubox(f"{prefix}_Lamp", (0.80, 0.05, 0.22), uloc=(wx, y_top - 0.09, wz - proj * 0.52), mat="Mat_LampEmissive"))
        for sx in (-1.0, 1.0):
            objs.append(make_box_between(f"{prefix}_Tie_{sx:.0f}", u2b(wx + sx * width * 0.42, y_top + 0.65, wz), u2b(wx + sx * width * 0.42, y_top + 0.05, wz - proj * 0.85), 0.05, 0.05, mat="Mat_Trim_Zinc"))
    elif face_dir == 'N':
        objs.append(make_ubox(f"{prefix}_Deck", (width, 0.14, proj), uloc=(wx, y_top, wz + proj * 0.5), mat=deck_mat, bevel=0.012))
        objs.append(make_ubox(f"{prefix}_Trim", (width + 0.08, 0.12, 0.09), uloc=(wx, y_top - 0.02, wz + proj), mat=trim_mat))
        objs.append(make_ubox(f"{prefix}_Lamp", (0.80, 0.05, 0.22), uloc=(wx, y_top - 0.09, wz + proj * 0.52), mat="Mat_LampEmissive"))
        for sx in (-1.0, 1.0):
            objs.append(make_box_between(f"{prefix}_Tie_{sx:.0f}", u2b(wx + sx * width * 0.42, y_top + 0.65, wz), u2b(wx + sx * width * 0.42, y_top + 0.05, wz + proj * 0.85), 0.05, 0.05, mat="Mat_Trim_Zinc"))
    elif face_dir == 'W':
        objs.append(make_ubox(f"{prefix}_Deck", (proj, 0.14, width), uloc=(wx - proj * 0.5, y_top, wz), mat=deck_mat, bevel=0.012))
        objs.append(make_ubox(f"{prefix}_Trim", (0.09, 0.12, width + 0.08), uloc=(wx - proj, y_top - 0.02, wz), mat=trim_mat))
        objs.append(make_ubox(f"{prefix}_Lamp", (0.22, 0.05, 0.80), uloc=(wx - proj * 0.52, y_top - 0.09, wz), mat="Mat_LampEmissive"))
        for sz in (-1.0, 1.0):
            objs.append(make_box_between(f"{prefix}_Tie_{sz:.0f}", u2b(wx, y_top + 0.65, wz + sz * width * 0.42), u2b(wx - proj * 0.85, y_top + 0.05, wz + sz * width * 0.42), 0.05, 0.05, mat="Mat_Trim_Zinc"))
    elif face_dir == 'E':
        objs.append(make_ubox(f"{prefix}_Deck", (proj, 0.14, width), uloc=(wx + proj * 0.5, y_top, wz), mat=deck_mat, bevel=0.012))
        objs.append(make_ubox(f"{prefix}_Trim", (0.09, 0.12, width + 0.08), uloc=(wx + proj, y_top - 0.02, wz), mat=trim_mat))
        objs.append(make_ubox(f"{prefix}_Lamp", (0.22, 0.05, 0.80), uloc=(wx + proj * 0.52, y_top - 0.09, wz), mat="Mat_LampEmissive"))
        for sz in (-1.0, 1.0):
            objs.append(make_box_between(f"{prefix}_Tie_{sz:.0f}", u2b(wx, y_top + 0.65, wz + sz * width * 0.42), u2b(wx + proj * 0.85, y_top + 0.05, wz + sz * width * 0.42), 0.05, 0.05, mat="Mat_Trim_Zinc"))


def make_h_column_u(objs, prefix, ux, uz, height, y_base=0.0, w=0.24, mat="Mat_MetalDark", base_mat="Mat_Concrete", plinth_h=0.35):
    if plinth_h > 0.0:
        objs.append(make_ubox(f"{prefix}_Plinth", (w + 0.16, plinth_h, w + 0.16), uloc=(ux, y_base + plinth_h * 0.5, uz), mat=base_mat, bevel=0.02))
    c_bot = y_base + plinth_h
    ch = max(0.2, height - plinth_h)
    cy = c_bot + ch * 0.5
    objs.append(make_ubox(f"{prefix}_Plate", (w + 0.08, 0.035, w + 0.08), uloc=(ux, c_bot + 0.0175, uz), mat=mat, bevel=0.004))
    objs.append(make_ubox(f"{prefix}_Web", (w * 0.72, ch, 0.036), uloc=(ux, cy, uz), mat=mat, bevel=0.004))
    objs.append(make_ubox(f"{prefix}_FL", (0.04, ch, w), uloc=(ux - w * 0.38, cy, uz), mat=mat, bevel=0.005))
    objs.append(make_ubox(f"{prefix}_FR", (0.04, ch, w), uloc=(ux + w * 0.38, cy, uz), mat=mat, bevel=0.005))
    objs.append(make_ubox(f"{prefix}_Cap", (w + 0.08, 0.04, w + 0.08), uloc=(ux, y_base + height - 0.02, uz), mat=mat, bevel=0.005))


def make_flanged_pipe_u(objs, prefix, p1_u, p2_u, radius, flange_step=3.0, segments=14, mat="Mat_Hub20_BrushedStainless", ring_mat=None):
    v1 = Vector(u2b(*p1_u))
    v2 = Vector(u2b(*p2_u))
    objs.append(make_cyl_between(f"{prefix}_Run", v1, v2, radius, segments=segments, mat=mat, uv_scale=0.35))
    diff = v2 - v1
    length = diff.length
    if length < 0.35:
        return
    quat = diff.normalized().to_track_quat('Z', 'Y')
    n_fl = max(2, int(round(length / flange_step)) + 1)
    for fi in range(n_fl):
        t = fi / max(1, n_fl - 1)
        pos = v1.lerp(v2, t)
        objs.append(make_cyl(f"{prefix}_Fl_{fi}", radius + 0.06, radius + 0.06, 0.075, segments=segments, loc=tuple(pos), rot=quat.to_euler('XYZ'), mat="Mat_MetalDark"))
        if ring_mat and 0 < fi < n_fl - 1:
            pos_r = v1.lerp(v2, min(0.95, t + 0.08))
            objs.append(make_cyl(f"{prefix}_Band_{fi}", radius + 0.015, radius + 0.015, 0.16, segments=segments, loc=tuple(pos_r), rot=quat.to_euler('XYZ'), mat=ring_mat))


def make_valve_wheel_u(objs, prefix, u_pos, axis='X', radius=0.19, mat="Mat_MedicalRed"):
    ux, uy, uz = u_pos
    rot = (0.0, math.pi * 0.5, 0.0) if axis == 'X' else ((math.pi * 0.5, 0.0, 0.0) if axis == 'Z' else (0.0, 0.0, 0.0))
    objs.append(make_cyl(f"{prefix}_Stem", 0.032, 0.032, 0.24, 8, loc=u2b(ux, uy, uz), rot=rot, mat="Mat_MetalDark"))
    off = (0.12 if axis == 'X' else 0.0, 0.12 if axis == 'Y' else 0.0, 0.12 if axis == 'Z' else 0.0)
    objs.append(make_cyl(f"{prefix}_Wheel", radius, radius, 0.045, 14, loc=u2b(ux + off[0], uy + off[1], uz + off[2]), rot=rot, mat=mat))
    objs.append(make_cyl(f"{prefix}_Hub", radius * 0.36, radius * 0.36, 0.07, 10, loc=u2b(ux + off[0], uy + off[1], uz + off[2]), rot=rot, mat="Mat_MetalDark"))


def make_beacon_u(objs, prefix, u_pos, mat="Mat_AmberEmissive", pole_h=0.22):
    ux, uy, uz = u_pos
    if pole_h > 0.0:
        objs.append(make_cyl(f"{prefix}_Pole", 0.045, 0.038, pole_h, 8, loc=u2b(ux, uy + pole_h * 0.5, uz), mat="Mat_MetalDark"))
    objs.append(make_cyl(f"{prefix}_Base", 0.12, 0.11, 0.10, 10, loc=u2b(ux, uy + pole_h + 0.05, uz), mat="Mat_MetalDark"))
    objs.append(make_cyl(f"{prefix}_Glow", 0.095, 0.085, 0.20, 10, loc=u2b(ux, uy + pole_h + 0.19, uz), mat=mat))


def make_hvac_unit_u(objs, prefix, u_center, size=(2.6, 1.35, 1.8), mat="Mat_Hub20_CabinetGrey"):
    cx, cy, cz = u_center
    sx, sy, sz = size
    objs.append(make_ubox(f"{prefix}_Pad", (sx + 0.22, 0.14, sz + 0.22), uloc=(cx, cy + 0.07, cz), mat="Mat_BunkerConcrete", bevel=0.015))
    objs.append(make_ubox(f"{prefix}_Body", (sx, sy, sz), uloc=(cx, cy + 0.14 + sy * 0.5, cz), mat=mat, bevel=0.03))
    objs.append(make_ubox(f"{prefix}_TopRim", (sx + 0.06, 0.08, sz + 0.06), uloc=(cx, cy + 0.14 + sy + 0.02, cz), mat="Mat_MetalDark", bevel=0.01))
    n_fans = 2 if sx >= 2.2 else 1
    for fi in range(n_fans):
        fx = cx + ((-sx * 0.24) + fi * sx * 0.48 if n_fans == 2 else 0.0)
        objs.append(make_cyl(f"{prefix}_FanRing_{fi}", min(sx, sz) * 0.28, min(sx, sz) * 0.28, 0.14, 16, loc=u2b(fx, cy + 0.14 + sy + 0.08, cz), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"{prefix}_FanCore_{fi}", min(sx, sz) * 0.22, min(sx, sz) * 0.22, 0.06, 14, loc=u2b(fx, cy + 0.14 + sy + 0.10, cz), mat="Mat_WindowDark"))
    for lx in (-0.30, 0.30):
        objs.append(make_ubox(f"{prefix}_Louv_{lx:.2f}", (sx * 0.36, sy * 0.62, 0.05), uloc=(cx + lx * sx, cy + 0.14 + sy * 0.5, cz - sz * 0.5 - 0.02), mat="Mat_WindowDark"))


def make_barrel_u(objs, prefix, u_pos, radius=0.29, height=0.88, mat="Mat_QuarantineYellow"):
    ux, uy, uz = u_pos
    objs.append(make_cyl(f"{prefix}_Body", radius, radius, height, 14, loc=u2b(ux, uy + height * 0.5, uz), mat=mat, uv_scale=0.5))
    for ry in (0.02, height * 0.34, height * 0.66, height - 0.02):
        objs.append(make_cyl(f"{prefix}_Rib_{ry:.2f}", radius + 0.016, radius + 0.016, 0.045, 14, loc=u2b(ux, uy + ry, uz), mat="Mat_MetalDark" if ry in (0.02, height - 0.02) else mat))
    objs.append(make_cyl(f"{prefix}_BungA", 0.036, 0.036, 0.05, 8, loc=u2b(ux + 0.11, uy + height + 0.02, uz + 0.06), mat="Mat_RubberDark"))
    objs.append(make_cyl(f"{prefix}_BungB", 0.026, 0.026, 0.045, 8, loc=u2b(ux - 0.09, uy + height + 0.018, uz - 0.08), mat="Mat_RubberDark"))


def make_euro_pallet_u(objs, prefix, u_pos, size=(1.22, 1.02), rot_z=0.0):
    ux, uy, uz = u_pos
    sx, sz = size
    # Bottom runner boards (height 0.025m)
    for ox in (-sx * 0.42, 0.0, sx * 0.42):
        objs.append(make_ubox(f"{prefix}_Bot_{ox:.2f}", (0.12, 0.025, sz), uloc=(ux + ox * math.cos(rot_z), uy + 0.0125, uz + ox * math.sin(rot_z)), urot=(0.0, rot_z, 0.0), mat="Mat_WoodWeathered", bevel=0.004))
    # 9 corner/center spacer blocks (0.09m)
    for ox in (-sx * 0.42, 0.0, sx * 0.42):
        for oz in (-sz * 0.42, 0.0, sz * 0.42):
            wx = ux + ox * math.cos(rot_z) - oz * math.sin(rot_z)
            wz = uz + ox * math.sin(rot_z) + oz * math.cos(rot_z)
            objs.append(make_ubox(f"{prefix}_Blk_{ox:.2f}_{oz:.2f}", (0.12, 0.09, 0.12), uloc=(wx, uy + 0.07, wz), urot=(0.0, rot_z, 0.0), mat="Mat_WoodWeathered", bevel=0.004))
    # Top deck planks (Y top = uy + 0.14m)
    for i in range(5):
        oz = -sz * 0.42 + i * (sz * 0.84 / 4.0)
        wx = ux - oz * math.sin(rot_z)
        wz = uz + oz * math.cos(rot_z)
        objs.append(make_ubox(f"{prefix}_Top_{i}", (sx, 0.025, 0.14), uloc=(wx, uy + 0.1275, wz), urot=(0.0, rot_z, 0.0), mat="Mat_WoodWeathered", bevel=0.004))


def export_fbx_by_material(objs, out_path: str, prefix: str):
    """Groups meshes by assigned material, keeps origin at (0,0,0), verifies UVMap, and exports clean low-drawcall FBX."""
    objs = [o for o in objs if o is not None and o.type == 'MESH']
    groups = {}
    for o in objs:
        mat_name = o.data.materials[0].name if o.data.materials else "Mat_Concrete"
        groups.setdefault(mat_name, []).append(o)

    exported = []
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    for mat_name, group in sorted(groups.items()):
        bpy.ops.object.select_all(action='DESELECT')
        for o in group:
            o.select_set(True)
        bpy.context.view_layer.objects.active = group[0]
        if len(group) > 1:
            bpy.ops.object.join()
        active = bpy.context.view_layer.objects.active
        active.name = f"{prefix}_{mat_name}"
        active.data.name = f"{prefix}_{mat_name}_Mesh"
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
        if not active.data.uv_layers:
            apply_box_uv(active, 0.35)
        for poly in active.data.polygons:
            poly.use_smooth = False
        exported.append(active)

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in exported:
        o.select_set(True)
    bpy.context.view_layer.objects.active = exported[0]
    bpy.ops.export_scene.fbx(
        filepath=out_path,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=True,
        use_mesh_modifiers=True,
        object_types={'MESH'},
        mesh_smooth_type='FACE',
        axis_forward='-Z',
        axis_up='Y',
        path_mode='AUTO',
    )
    print(f"[S06 FBX] Exported {os.path.basename(out_path)} ({len(exported)} mat-meshes, from {len(objs)} parts)")


# ===========================================================================
# 1. Landmark_S06_TankLarge_9_5m.fbx — Ø19.0m (r=9.5m) Chemie-Lagertank, h≈11.5m
#    Low circular concrete bund (r≈10.0m, h=0.85m), domed roof, spiral stair,
#    roof railing, caged back ladder, flanged nozzles & hazard signs.
# ===========================================================================

def build_tank_large_9_5m(out_dir):
    clear_scene()
    objs = []
    r = 9.50
    shell_h = 9.95
    dome_top = 11.45

    # Circular concrete containment bund slab (Y = 0.0..0.10m) & perimeter bund wall (outer r=10.05m, h=0.85m)
    objs.append(make_cyl("TL_Pad", 10.05, 10.05, 0.10, 40, loc=u2b(0.0, 0.05, 0.0), mat="Mat_BunkerConcrete", uv_scale=0.14))
    objs.append(make_hollow_ring_u("TL_Bund", 9.68, 10.05, 0.85, 0.0, segments=40, mat="Mat_Concrete", uv_scale=0.18))
    objs.append(make_hollow_ring_u("TL_BundCap", 9.64, 10.09, 0.09, 0.80, segments=40, mat="Mat_CurbGranite", uv_scale=0.22))
    # Subtle yellow safety top stripe on bund lip (every 90° hazard bumper)
    for ang_deg in (0, 90, 180, 270):
        a = math.radians(ang_deg)
        objs.append(make_ubox(f"TL_BundWarn_{ang_deg}", (1.35, 0.18, 0.44), uloc=(math.cos(a) * 9.86, 0.83, math.sin(a) * 9.86), urot=(0.0, -a + math.pi * 0.5, 0.0), mat="Mat_QuarantineYellow", bevel=0.01))

    # Main vertical welded cylindrical steel tank shell (r = 9.50m, Y = 0.10..9.95m)
    objs.append(make_cyl("TL_Shell", r, r, shell_h - 0.10, 40, loc=u2b(0.0, (shell_h + 0.10) * 0.5, 0.0), mat="Mat_Hub20_BrushedStainless", uv_scale=0.15))
    # Subtle lower painted industrial grey strake & chemical identification stripes
    objs.append(make_cyl("TL_BaseRing", r + 0.07, r + 0.07, 0.42, 40, loc=u2b(0.0, 0.31, 0.0), mat="Mat_MetalDark"))
    objs.append(make_cyl("TL_LowerBand", r + 0.025, r + 0.025, 1.30, 40, loc=u2b(0.0, 1.85, 0.0), mat="Mat_Furn_SteelGrey"))
    objs.append(make_cyl("TL_WarnStripe", r + 0.032, r + 0.032, 0.46, 40, loc=u2b(0.0, 8.20, 0.0), mat="Mat_QuarantineYellow"))
    objs.append(make_cyl("TL_BlueStripe", r + 0.032, r + 0.032, 0.38, 40, loc=u2b(0.0, 8.70, 0.0), mat="Mat_Hub20_LockerBlue"))
    for sy in (2.55, 4.45, 6.35, 9.88):
        objs.append(make_cyl(f"TL_Strake_{sy:.2f}", r + 0.048, r + 0.048, 0.11, 40, loc=u2b(0.0, sy, 0.0), mat="Mat_Trim_Zinc"))

    # Gently domed conical roof rising Y = 9.95..11.45m
    roof_tiers = [(r + 0.08, r * 0.72, 9.95, 10.52), (r * 0.72, r * 0.38, 10.52, 11.08), (r * 0.38, 0.45, 11.08, dome_top)]
    for ti, (r1, r2, yb, yt) in enumerate(roof_tiers):
        objs.append(make_cyl(f"TL_Dome_{ti}", r1, r2, yt - yb, 36, loc=u2b(0.0, (yb + yt) * 0.5, 0.0), mat="Mat_Furn_SteelGrey" if ti == 0 else "Mat_Hub20_BrushedStainless", uv_scale=0.18))
    # Central breather turret, relief valves & manhole hatch
    objs.append(make_cyl("TL_CrownVent", 0.58, 0.52, 0.52, 16, loc=u2b(0.0, dome_top + 0.12, 0.0), mat="Mat_MetalDark"))
    objs.append(make_cyl("TL_CrownCap", 0.74, 0.25, 0.22, 16, loc=u2b(0.0, dome_top + 0.46, 0.0), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("TL_Hatch", 0.65, 0.65, 0.24, 16, loc=u2b(4.6, 10.75, 2.2), mat="Mat_MetalDark"))
    make_beacon_u(objs, "TL_TopBeacon", (0.0, dome_top + 0.56, 0.0), mat="Mat_AmberEmissive", pole_h=0.25)

    # Full circular roof perimeter guardrail (r=9.38m, Y=9.96..11.04m)
    make_circle_railing_u(objs, "TL_RoofRail", r - 0.12, shell_h, height=1.08, segments=32, mat="Mat_QuarantineYellow")

    # Exterior helical steel spiral staircase wrapping 130 deg (from ground pad at angle -150 deg up to roof edge -20 deg)
    n_steps = 28
    a_start = math.radians(-145)
    a_end = math.radians(-22)
    r_stair = r + 0.50
    for i in range(n_steps):
        t = i / (n_steps - 1)
        a = a_start + (a_end - a_start) * t
        sy = 0.90 + t * (shell_h - 0.90)
        sx = math.cos(a) * r_stair
        sz = math.sin(a) * r_stair
        objs.append(make_ubox(f"TL_Step_{i}", (0.88, 0.06, 0.36), uloc=(sx, sy, sz), urot=(0.0, -a, 0.0), mat="Mat_MetalDark", bevel=0.006))
        # Cantilever bracket under every 2nd step
        if i % 2 == 0:
            p_in = u2b(math.cos(a) * (r - 0.02), sy - 0.28, math.sin(a) * (r - 0.02))
            p_out = u2b(math.cos(a) * (r + 0.88), sy - 0.02, math.sin(a) * (r + 0.88))
            objs.append(make_box_between(f"TL_StrBrk_{i}", p_in, p_out, 0.055, 0.055, mat="Mat_MetalDark"))
        if i < n_steps - 1:
            t2 = (i + 1) / (n_steps - 1)
            a2 = a_start + (a_end - a_start) * t2
            sy2 = 0.90 + t2 * (shell_h - 0.90)
            r_out_rail = r + 0.92
            p0 = u2b(math.cos(a) * r_out_rail, sy + 1.02, math.sin(a) * r_out_rail)
            p1 = u2b(math.cos(a2) * r_out_rail, sy2 + 1.02, math.sin(a2) * r_out_rail)
            objs.append(make_box_between(f"TL_StrRailT_{i}", p0, p1, 0.05, 0.05, mat="Mat_QuarantineYellow"))
            objs.append(make_box_between(f"TL_StrRailM_{i}", u2b(math.cos(a) * r_out_rail, sy + 0.54, math.sin(a) * r_out_rail), u2b(math.cos(a2) * r_out_rail, sy2 + 0.54, math.sin(a2) * r_out_rail), 0.036, 0.036, mat="Mat_QuarantineYellow"))
            objs.append(make_box_between(f"TL_StrStrg_{i}", u2b(math.cos(a) * r_out_rail, sy - 0.06, math.sin(a) * r_out_rail), u2b(math.cos(a2) * r_out_rail, sy2 - 0.06, math.sin(a2) * r_out_rail), 0.06, 0.14, mat="Mat_MetalDark"))
            if i % 3 == 0:
                objs.append(make_box(f"TL_StrPost_{i}", (0.048, 0.048, 1.06), loc=u2b(math.cos(a) * r_out_rail, sy + 0.52, math.sin(a) * r_out_rail), mat="Mat_MetalDark"))
    # Access crossover steps stepping neatly over the bund at a_start
    sx0, sz0 = math.cos(a_start) * (r + 0.52), math.sin(a_start) * (r + 0.52)
    objs.append(make_ubox("TL_BundStair", (0.94, 0.90, 0.96), uloc=(sx0 * 1.01, 0.45, sz0 * 1.01), urot=(0.0, -a_start, 0.0), mat="Mat_Concrete", bevel=0.02))

    # Vertical caged backup safety ladder on +Z north side
    make_caged_ladder_u(objs, "TL_Ladder", (0.0, 0.85, r + 0.24), (0.0, shell_h + 0.45, r + 0.24), out_dir='N', cage_start_y=2.6)

    # 3 heavy flanged base pipe nozzles & red gate valves (+X east side)
    for nz in (-1.4, 0.0, 1.4):
        p_in = (r - 0.25, 1.55, nz)
        p_out = (r + 0.95, 1.55, nz)
        make_flanged_pipe_u(objs, f"TL_Noz_{nz:.1f}", p_in, p_out, 0.24, flange_step=0.65, mat="Mat_Trim_Zinc")
        make_valve_wheel_u(objs, f"TL_Val_{nz:.1f}", (r + 0.55, 1.82, nz), axis='Y', radius=0.20)
        objs.append(make_ubox(f"TL_NozSup_{nz:.1f}", (0.28, 0.72, 0.28), uloc=(r + 0.45, 1.18, nz), mat="Mat_MetalDark"))

    # 4 cardinal hazard diamond placards around tank wall (Y = 4.6m)
    for dir_c, (hx, hz) in (('S', (0.0, -r - 0.07)), ('N', (0.0, r + 0.07)), ('W', (-r - 0.07, 0.0)), ('E', (r + 0.07, 0.0))):
        make_hazard_diamond_u(objs, f"TL_Haz_{dir_c}", (hx, 4.60, hz), face_dir=dir_c, size=1.10)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S06_TankLarge_9_5m.fbx"), "S06_TankLarge_9_5m")


# ===========================================================================
# 2. Landmark_S06_SiloMed_7m.fbx — Ø14.0m (r=7.0m) Drucksilo, h≈15.0m
#    Concrete ring foundation, conical pressure head, exterior process pipes,
#    caged safety ladder & upper circular platform.
# ===========================================================================

def build_silo_med_7m(out_dir):
    clear_scene()
    objs = []
    r = 7.00
    base_h = 0.96
    shell_top = 12.10
    head_top = 14.05

    # Concrete ring foundation & base pad (Y = 0.0..0.96m) with 8 radial buttresses
    objs.append(make_cyl("SM_Pad", 7.38, 7.38, 0.16, 36, loc=u2b(0.0, 0.08, 0.0), mat="Mat_BunkerConcrete", uv_scale=0.18))
    objs.append(make_cyl("SM_RingFnd", 7.32, 7.12, base_h, 36, loc=u2b(0.0, base_h * 0.5, 0.0), mat="Mat_Concrete", uv_scale=0.20))
    for i in range(8):
        a = (2.0 * math.pi * i) / 8.0
        objs.append(make_ubox(f"SM_Butt_{i}", (0.58, 0.92, 0.44), uloc=(math.cos(a) * 7.12, 0.46, math.sin(a) * 7.12), urot=(0.0, -a, 0.0), mat="Mat_BunkerConcrete", bevel=0.02))

    # Main pressure silo cylinder (r = 7.00m, Y = 0.96..12.10m)
    objs.append(make_cyl("SM_Shell", r, r, shell_top - base_h, 36, loc=u2b(0.0, (shell_top + base_h) * 0.5, 0.0), mat="Mat_Furn_SteelGrey", uv_scale=0.16))
    objs.append(make_cyl("SM_MidBand", r + 0.03, r + 0.03, 2.20, 36, loc=u2b(0.0, 6.80, 0.0), mat="Mat_Hub20_BrushedStainless"))
    objs.append(make_cyl("SM_WarnBand", r + 0.04, r + 0.04, 0.50, 36, loc=u2b(0.0, 10.65, 0.0), mat="Mat_QuarantineYellow"))
    objs.append(make_cyl("SM_RedBand", r + 0.04, r + 0.04, 0.28, 36, loc=u2b(0.0, 11.12, 0.0), mat="Mat_CarBodyRescueRed"))
    for sy in (2.8, 5.2, 8.2, 11.95):
        objs.append(make_cyl(f"SM_Flange_{sy:.1f}", r + 0.075, r + 0.075, 0.14, 36, loc=u2b(0.0, sy, 0.0), mat="Mat_MetalDark"))
    # 6 vertical exterior stiffening ribs
    for i in range(6):
        a = math.radians(30 + i * 60)
        objs.append(make_ubox(f"SM_Rib_{i}", (0.18, shell_top - base_h - 0.1, 0.20), uloc=(math.cos(a) * (r + 0.05), (shell_top + base_h) * 0.5, math.sin(a) * (r + 0.05)), urot=(0.0, -a, 0.0), mat="Mat_Trim_Zinc"))

    # Upper overhanging service platform deck (r = 7.62m ring) & perimeter railing
    objs.append(make_hollow_ring_u("SM_PlatDeck", r - 0.10, r + 0.62, 0.14, shell_top - 0.06, segments=32, mat="Mat_MetalDark"))
    for i in range(16):
        a = (2.0 * math.pi * i) / 16.0
        p0 = u2b(math.cos(a) * (r - 0.02), shell_top - 0.55, math.sin(a) * (r - 0.02))
        p1 = u2b(math.cos(a) * (r + 0.56), shell_top - 0.08, math.sin(a) * (r + 0.56))
        objs.append(make_box_between(f"SM_PlatBrk_{i}", p0, p1, 0.07, 0.07, mat="Mat_MetalDark"))
    make_circle_railing_u(objs, "SM_PlatRail", r + 0.54, shell_top + 0.08, height=1.08, segments=28, mat="Mat_QuarantineYellow")

    # Conical pressure head & top vent turret (max height ≈ 15.05m!)
    objs.append(make_cyl("SM_ConeA", r, r * 0.56, 1.15, 32, loc=u2b(0.0, shell_top + 0.575, 0.0), mat="Mat_Hub20_BrushedStainless"))
    objs.append(make_cyl("SM_ConeB", r * 0.56, 1.35, 0.82, 28, loc=u2b(0.0, shell_top + 1.56, 0.0), mat="Mat_Furn_SteelGrey"))
    objs.append(make_cyl("SM_Turret", 1.25, 1.20, 0.68, 20, loc=u2b(0.0, head_top + 0.28, 0.0), mat="Mat_MetalDark"))
    objs.append(make_cyl("SM_TurretCap", 1.38, 0.50, 0.22, 20, loc=u2b(0.0, head_top + 0.72, 0.0), mat="Mat_Trim_Zinc"))
    make_beacon_u(objs, "SM_Beacon", (0.0, head_top + 0.72, 0.0), mat="Mat_EmissiveRedCross", pole_h=0.05)

    # Exterior vertical chemical transfer pipes (blue cooling & yellow gas) + elbows
    make_flanged_pipe_u(objs, "SM_PipeBlue", (r + 0.42, 0.90, -1.35), (r + 0.42, shell_top + 0.60, -1.35), 0.23, flange_step=2.8, mat="Mat_Hub20_LockerBlue", ring_mat="Mat_Trim_Zinc")
    make_flanged_pipe_u(objs, "SM_PipeBlueTop", (r + 0.42, shell_top + 0.60, -1.35), (r - 1.60, shell_top + 0.95, -1.35), 0.22, flange_step=1.4, mat="Mat_Hub20_LockerBlue")
    make_flanged_pipe_u(objs, "SM_PipeStain", (r + 0.42, 0.90, 1.35), (r + 0.42, shell_top + 0.60, 1.35), 0.25, flange_step=2.8, mat="Mat_Hub20_BrushedStainless", ring_mat="Mat_QuarantineYellow")
    make_flanged_pipe_u(objs, "SM_PipeStainTop", (r + 0.42, shell_top + 0.60, 1.35), (r - 1.60, shell_top + 0.95, 1.35), 0.24, flange_step=1.4, mat="Mat_Hub20_BrushedStainless")
    make_valve_wheel_u(objs, "SM_ValA", (r + 0.62, 1.65, -1.35), axis='X', radius=0.18)
    make_valve_wheel_u(objs, "SM_ValB", (r + 0.62, 1.65, 1.35), axis='X', radius=0.18)

    # Full caged vertical safety ladder on -X west face
    make_caged_ladder_u(objs, "SM_Ladder", (-r - 0.26, 0.12, 0.0), (-r - 0.26, shell_top + 0.55, 0.0), out_dir='W', cage_start_y=2.3)

    for dir_c, (hx, hz) in (('S', (0.0, -r - 0.08)), ('N', (0.0, r + 0.08))):
        make_hazard_diamond_u(objs, f"SM_Haz_{dir_c}", (hx, 5.80, hz), face_dir=dir_c, size=0.95)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S06_SiloMed_7m.fbx"), "S06_SiloMed_7m")


# ===========================================================================
# 3. Landmark_S06_PipeBridge_12m.fbx — 12.0m (±Z) × 3.6m (±X) Stahl-Rohrbrücke
#    Portal legs at Z=±5.6m, |X|=1.85m -> >=5.6m clear height, >=3.2m clear width!
#    Truss + 5 flanged pipes at Y=5.8..8.0m.
# ===========================================================================

def build_pipe_bridge_12m(out_dir):
    clear_scene()
    objs = []
    half_len = 6.00
    truss_hw = 1.80
    leg_x = 1.85
    leg_zs = (-5.60, 5.60)
    bot_y = 5.82   # bottom chord underside = 5.71m > 5.6m clear headroom!
    top_y = 7.42

    # Two slim portal leg pairs at Z = ±5.6m, |X| = 1.85m (inner clear width >= 3.30m!)
    for lz in leg_zs:
        for sx in (-1.0, 1.0):
            lx = sx * leg_x
            make_h_column_u(objs, f"PB_Col_{lz:.1f}_{sx:.0f}", lx, lz, top_y, y_base=0.0, w=0.22, mat="Mat_MetalDark", base_mat="Mat_Concrete", plinth_h=0.40)
            objs.append(make_ubox(f"PB_WarnBand_{lz:.1f}_{sx:.0f}", (0.27, 0.90, 0.27), uloc=(lx, 0.85, lz), mat="Mat_QuarantineYellow", bevel=0.008))
        # High cross-girders tying portal legs (strictly Y >= 5.75m!)
        objs.append(make_ubox(f"PB_PortalBot_{lz:.1f}", (leg_x * 2.0 + 0.24, 0.18, 0.22), uloc=(0.0, bot_y, lz), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_ubox(f"PB_PortalTop_{lz:.1f}", (leg_x * 2.0 + 0.24, 0.18, 0.22), uloc=(0.0, top_y, lz), mat="Mat_MetalDark", bevel=0.01))

    # Longitudinal truss chords (Z = -6.0..+6.0m flush for seamless chaining!)
    for sx in (-1.0, 1.0):
        tx = sx * truss_hw
        objs.append(make_ubox(f"PB_ChordB_{sx:.0f}", (0.18, 0.18, half_len * 2.0), uloc=(tx, bot_y, 0.0), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_ubox(f"PB_ChordT_{sx:.0f}", (0.18, 0.18, half_len * 2.0), uloc=(tx, top_y, 0.0), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_ubox(f"PB_WarnFascia_{sx:.0f}", (0.06, 0.14, half_len * 2.0 - 0.1), uloc=(tx + sx * 0.10, bot_y - 0.02, 0.0), mat="Mat_QuarantineYellow"))
        # 6 bays of diagonal Warren truss web struts
        n_bays = 6
        bz_step = (half_len * 2.0) / n_bays
        for bi in range(n_bays):
            z0 = -half_len + bi * bz_step
            z1 = z0 + bz_step
            objs.append(make_ubox(f"PB_Vert_{sx:.0f}_{bi}", (0.12, top_y - bot_y, 0.12), uloc=(tx, (bot_y + top_y) * 0.5, z0), mat="Mat_Trim_Zinc"))
            p_a = u2b(tx, bot_y if bi % 2 == 0 else top_y, z0)
            p_b = u2b(tx, top_y if bi % 2 == 0 else bot_y, z1)
            objs.append(make_box_between(f"PB_Diag_{sx:.0f}_{bi}", p_a, p_b, 0.095, 0.095, mat="Mat_Trim_Zinc"))
        objs.append(make_ubox(f"PB_VertEnd_{sx:.0f}", (0.12, top_y - bot_y, 0.12), uloc=(tx, (bot_y + top_y) * 0.5, half_len - 0.06), mat="Mat_Trim_Zinc"))

    # Transverse pipe-saddle beams every 3.0m
    for cz in (-5.8, -3.0, 0.0, 3.0, 5.8):
        objs.append(make_ubox(f"PB_Saddle_{cz:.1f}", (truss_hw * 2.0, 0.16, 0.16), uloc=(0.0, bot_y + 0.06, cz), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"PB_TopTie_{cz:.1f}", (truss_hw * 2.0, 0.12, 0.12), uloc=(0.0, top_y, cz), mat="Mat_MetalDark"))

    # 5 heavy flanged process pipes (Y = 6.26..7.88m, spanning exact Z = -6.0..+6.0m!)
    pipe_specs = [
        ("MainSteam", -1.12, 6.42, 0.34, "Mat_Hub20_BrushedStainless", "Mat_AmberEmissive"),
        ("CoolBlue",  -0.38, 6.36, 0.28, "Mat_Hub20_LockerBlue",       "Mat_Trim_Zinc"),
        ("ChemYel",    0.34, 6.32, 0.24, "Mat_Trim_Zinc",              "Mat_QuarantineYellow"),
        ("CondRust",   1.02, 6.30, 0.20, "Mat_ContainerRust",          "Mat_MedicalRed"),
        ("UpperGas",  -0.68, 7.64, 0.24, "Mat_Furn_SteelGrey",         "Mat_QuarantineYellow"),
    ]
    for pname, px, py, pr, pmat, rmat in pipe_specs:
        make_flanged_pipe_u(objs, f"PB_{pname}", (px, py, -half_len + 0.04), (px, py, half_len - 0.04), pr, flange_step=2.98, mat=pmat, ring_mat=rmat)

    # Narrow maintenance grated catwalk + safety cable tray along +X upper side
    objs.append(make_ubox("PB_Catwalk", (0.72, 0.06, half_len * 2.0), uloc=(1.18, 7.46, 0.0), mat="Mat_MetalDark"))
    objs.append(make_ubox("PB_CableTray", (0.46, 0.12, half_len * 2.0), uloc=(0.25, 7.56, 0.0), mat="Mat_CorrugatedMetal"))
    make_beacon_u(objs, "PB_WarnLight", (0.0, top_y + 0.12, 0.0), mat="Mat_AmberEmissive", pole_h=0.14)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S06_PipeBridge_12m.fbx"), "S06_PipeBridge_12m")


# ===========================================================================
# 4. Landmark_S06_DekonArch.fbx — 5.4×3.4×4.0m Begehbare Dekon-Schleuse
#    STRICT: ZERO geometry inside walkable passage X ∈ [-1.6, +1.6], Y ∈ [0, 2.6]!
# ===========================================================================

def build_dekon_arch(out_dir):
    clear_scene()
    objs = []
    outer_hw = 2.70   # total width 5.40m
    pass_hw = 1.66    # inner clear gap X ∈ [-1.66, +1.66] > [-1.60, +1.60]!
    roof_bot = 2.68   # > 2.60m clear headroom!
    roof_top = 3.40
    half_d = 2.00     # total depth 4.00m

    # Side frame bays (left/right at |X| ∈ [1.66, 2.70], Z ∈ [-2.0, +2.0])
    for sx in (-1.0, 1.0):
        # 3 pairs of yellow steel frame posts (inner post at |X| = 1.72, outer at 2.62)
        for pz in (-1.92, 0.0, 1.92):
            objs.append(make_ubox(f"DK_PostIn_{sx:.0f}_{pz:.2f}", (0.11, roof_bot, 0.11), uloc=(sx * 1.73, roof_bot * 0.5, pz), mat="Mat_QuarantineYellow", bevel=0.008))
            objs.append(make_ubox(f"DK_PostOut_{sx:.0f}_{pz:.2f}", (0.11, roof_bot, 0.11), uloc=(sx * 2.62, roof_bot * 0.5, pz), mat="Mat_QuarantineYellow", bevel=0.008))
            # Ground anchor footplate (strictly |X| >= 1.66!)
            objs.append(make_ubox(f"DK_FootIn_{sx:.0f}_{pz:.2f}", (0.14, 0.08, 0.24), uloc=(sx * 1.75, 0.04, pz), mat="Mat_MetalDark", bevel=0.006))
            objs.append(make_ubox(f"DK_FootOut_{sx:.0f}_{pz:.2f}", (0.24, 0.08, 0.24), uloc=(sx * 2.58, 0.04, pz), mat="Mat_MetalDark", bevel=0.006))
            # Cross-tie at mid height & bottom
            objs.append(make_ubox(f"DK_SideTie_{sx:.0f}_{pz:.2f}", (0.94, 0.09, 0.09), uloc=(sx * 2.18, roof_bot - 0.06, pz), mat="Mat_MetalDark"))
        # Base yellow-black runoff bumper curb (|X| ∈ [1.70, 2.68])
        objs.append(make_ubox(f"DK_Curb_{sx:.0f}", (0.96, 0.26, half_d * 2.0 - 0.04), uloc=(sx * 2.19, 0.13, 0.0), mat="Mat_RubberDark", bevel=0.015))
        for bz in (-1.45, -0.48, 0.48, 1.45):
            objs.append(make_ubox(f"DK_CurbYel_{sx:.0f}_{bz:.2f}", (0.98, 0.14, 0.48), uloc=(sx * 2.19, 0.16, bz), mat="Mat_QuarantineYellow"))

        # Olive tarpaulin side curtain enclosure & supply hardware inside side bay
        objs.append(make_ubox(f"DK_TarpOut_{sx:.0f}", (0.07, roof_bot - 0.30, half_d * 2.0 - 0.08), uloc=(sx * 2.66, 0.26 + (roof_bot - 0.30) * 0.5, 0.0), mat="Mat_Furn_MutedFabric", bevel=0.01, uv_scale=0.45))
        objs.append(make_ubox(f"DK_TarpIn_{sx:.0f}", (0.05, roof_bot - 0.30, half_d * 2.0 - 0.14), uloc=(sx * 1.70, 0.26 + (roof_bot - 0.30) * 0.5, 0.0), mat="Mat_Furn_MutedFabric", bevel=0.008, uv_scale=0.45))
        objs.append(make_ubox(f"DK_StripeMid_{sx:.0f}", (0.09, 0.22, half_d * 2.0 - 0.02), uloc=(sx * 2.66, 1.48, 0.0), mat="Mat_QuarantineYellow"))
        # Side end face panels (Z = ±1.96, |X| ∈ [1.70, 2.66])
        for ez in (-1.96, 1.96):
            objs.append(make_ubox(f"DK_EndPnl_{sx:.0f}_{ez:.2f}", (0.96, roof_bot - 0.28, 0.06), uloc=(sx * 2.18, 0.26 + (roof_bot - 0.28) * 0.5, ez), mat="Mat_Furn_MutedFabric"))
            objs.append(make_ubox(f"DK_EndBand_{sx:.0f}_{ez:.2f}", (0.98, 0.26, 0.08), uloc=(sx * 2.18, 1.48, ez), mat="Mat_QuarantineYellow"))
        # Side runoff holding barrel & spray water riser pipes tucked inside side bay
        make_barrel_u(objs, f"DK_Barrel_{sx:.0f}", (sx * 2.18, 0.26, -1.15), radius=0.28, height=0.86, mat="Mat_QuarantineYellow")
        make_flanged_pipe_u(objs, f"DK_Riser_{sx:.0f}", (sx * 2.18, 0.28, 0.72), (sx * 2.18, roof_bot + 0.15, 0.72), 0.065, flange_step=1.4, mat="Mat_Hub20_BrushedStainless")
        # Side wall nozzle jets facing into corridor (flush outside |X| = 1.63!)
        for nz in (-1.0, 0.0, 1.0):
            for ny in (1.15, 1.90):
                objs.append(make_cyl(f"DK_SideJet_{sx:.0f}_{nz:.1f}_{ny:.2f}", 0.032, 0.045, 0.06, 8, loc=u2b(sx * 1.66, ny, nz), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_Trim_Zinc"))

    # Overhead arch canopy (Y ∈ [2.68, 3.40m], spanning full X ∈ [-2.70, +2.70], Z ∈ [-2.00, +2.00])
    objs.append(make_ubox("DK_RoofBase", (outer_hw * 2.0, 0.14, half_d * 2.0), uloc=(0.0, roof_bot + 0.14, 0.0), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_ubox("DK_RoofTarp", (outer_hw * 2.0 - 0.08, 0.44, half_d * 2.0 - 0.08), uloc=(0.0, roof_bot + 0.44, 0.0), mat="Mat_Furn_MutedFabric", bevel=0.03, uv_scale=0.35))
    objs.append(make_ubox("DK_RoofCap", (outer_hw * 2.0 + 0.04, 0.12, half_d * 2.0 + 0.04), uloc=(0.0, roof_top - 0.06, 0.0), mat="Mat_QuarantineYellow", bevel=0.012))

    # Overhead decontamination spray bars strictly ABOVE Y = 2.62m!
    for sz in (-1.10, 0.0, 1.10):
        objs.append(make_cyl_between(f"DK_SprayBar_{sz:.2f}", u2b(-1.58, roof_bot + 0.04, sz), u2b(1.58, roof_bot + 0.04, sz), 0.042, 10, mat="Mat_Hub20_BrushedStainless"))
        for nx in (-1.1, -0.37, 0.37, 1.1):
            objs.append(make_cyl(f"DK_Noz_{sz:.2f}_{nx:.2f}", 0.025, 0.05, 0.045, 8, loc=u2b(nx, roof_bot - 0.01, sz), mat="Mat_Trim_Zinc"))
    # Overhead LED decontamination lights
    for lz in (-0.55, 0.55):
        objs.append(make_ubox(f"DK_Led_{lz:.2f}", (1.85, 0.04, 0.18), uloc=(0.0, roof_bot + 0.05, lz), mat="Mat_LampEmissive"))

    # Front & Back header signage ("DEKON" in black on yellow) + quarantine diamond plaques
    for fz, fdir in ((-half_d, 'S'), (half_d, 'N')):
        objs.append(make_ubox(f"DK_Head_{fdir}", (3.44, 0.54, 0.08), uloc=(0.0, roof_bot + 0.42, fz + (-0.04 if fdir == 'S' else 0.04)), mat="Mat_QuarantineYellow", bevel=0.008))
        make_block_text_u(objs, f"DK_Txt_{fdir}", "DEKON", (0.0, roof_bot + 0.42, fz + (-0.08 if fdir == 'S' else 0.08)), face_dir=fdir, char_h=0.34, depth=0.04, mat="Mat_MetalDark")
        make_hazard_diamond_u(objs, f"DK_HazL_{fdir}", (-2.18, roof_bot + 0.36, fz + (-0.04 if fdir == 'S' else 0.04)), face_dir=fdir, size=0.38)
        make_hazard_diamond_u(objs, f"DK_HazR_{fdir}", (2.18, roof_bot + 0.36, fz + (-0.04 if fdir == 'S' else 0.04)), face_dir=fdir, size=0.38)
    make_beacon_u(objs, "DK_BeaconL", (-2.42, roof_top, -1.78), mat="Mat_AmberEmissive", pole_h=0.04)
    make_beacon_u(objs, "DK_BeaconR", (2.42, roof_top, 1.78), mat="Mat_AmberEmissive", pole_h=0.04)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S06_DekonArch.fbx"), "S06_DekonArch")


# ===========================================================================
# 5. Landmark_S06_IbcPalletCluster.fbx — ~3.4×1.6×2.6m IBC-Gitterbox + Fässer
#    3 white IBC-1000L caged pallet tanks + 3 yellow/red hazmat drums on pallets.
# ===========================================================================

def make_ibc_tank_u(objs, prefix, u_pos, rot_y=0.0):
    ux, uy, uz = u_pos
    make_euro_pallet_u(objs, f"{prefix}_Pal", (ux, uy, uz), size=(1.20, 1.00), rot_z=rot_y)
    # Translucent white HDPE bladder (1.12 × 0.96 × 0.94m) sitting at Y = uy + 0.14..1.10m
    objs.append(make_ubox(f"{prefix}_Tank", (1.12, 0.96, 0.94), uloc=(ux, uy + 0.62, uz), urot=(0.0, rot_y, 0.0), mat="Mat_Hub20_MedEnamelWhite", bevel=0.08, uv_scale=0.5))
    # Galvanized steel tubular grid cage ribs (vertical + horizontal bands)
    for hy in (0.28, 0.56, 0.84, 1.11):
        objs.append(make_ubox(f"{prefix}_RingX_{hy:.2f}", (1.17, 0.028, 0.99), uloc=(ux, uy + hy, uz), urot=(0.0, rot_y, 0.0), mat="Mat_Trim_Zinc"))
    # Re-hollow visually with crisp side cage bars + corner vertical posts (slightly proud so cage catches light)
    for sx in (-0.58, -0.20, 0.20, 0.58):
        for sz in (-0.49, 0.49):
            wx = ux + sx * math.cos(rot_y) - sz * math.sin(rot_y)
            wz = uz + sx * math.sin(rot_y) + sz * math.cos(rot_y)
            objs.append(make_ubox(f"{prefix}_Bar_{sx:.2f}_{sz:.2f}", (0.028, 0.99, 0.028), uloc=(wx, uy + 0.635, wz), urot=(0.0, rot_y, 0.0), mat="Mat_Trim_Zinc"))
    for sz in (-0.16, 0.16):
        for sx in (-0.58, 0.58):
            wx = ux + sx * math.cos(rot_y) - sz * math.sin(rot_y)
            wz = uz + sx * math.sin(rot_y) + sz * math.cos(rot_y)
            objs.append(make_ubox(f"{prefix}_SBar_{sx:.2f}_{sz:.2f}", (0.028, 0.99, 0.028), uloc=(wx, uy + 0.635, wz), urot=(0.0, rot_y, 0.0), mat="Mat_Trim_Zinc"))
    # Black top screw fill cap & bottom discharge valve spigot
    objs.append(make_cyl(f"{prefix}_Cap", 0.125, 0.125, 0.075, 12, loc=u2b(ux, uy + 1.13, uz), mat="Mat_RubberDark"))
    tap_x = ux - 0.54 * math.sin(rot_y)
    tap_z = uz - 0.54 * math.cos(rot_y)
    objs.append(make_cyl(f"{prefix}_Tap", 0.045, 0.045, 0.14, 10, loc=u2b(tap_x, uy + 0.25, tap_z), rot=(math.pi * 0.5, 0.0, rot_y), mat="Mat_RubberDark"))
    # Yellow hazard label plate
    lbl_x = ux - 0.50 * math.sin(rot_y)
    lbl_z = uz - 0.50 * math.cos(rot_y)
    objs.append(make_ubox(f"{prefix}_Lbl", (0.48, 0.26, 0.025), uloc=(lbl_x, uy + 0.72, lbl_z), urot=(0.0, rot_y, 0.0), mat="Mat_QuarantineYellow"))


def build_ibc_pallet_cluster(out_dir):
    clear_scene()
    objs = []

    # Subtle low yellow chemical spill containment tray pad under drum bay & cluster core (ground Y = 0.0)
    objs.append(make_ubox("IBC_SpillTray", (3.34, 0.055, 2.48), uloc=(0.0, 0.0275, 0.0), mat="Mat_QuarantineYellow", bevel=0.012))
    objs.append(make_ubox("IBC_TrayDeck", (3.18, 0.062, 2.32), uloc=(0.0, 0.031, 0.0), mat="Mat_MetalDark"))

    # 3 full white 1000L IBC caged pallet tanks
    make_ibc_tank_u(objs, "IBC_1", (-0.90, 0.055, 0.58), rot_y=0.03)
    make_ibc_tank_u(objs, "IBC_2", (0.58, 0.055, 0.56), rot_y=-0.04)
    make_ibc_tank_u(objs, "IBC_3", (-0.86, 0.055, -0.58), rot_y=-0.02)

    # 3 hazardous material steel drums (2 yellow, 1 rescue red) on front-right Euro-pallet
    make_euro_pallet_u(objs, "IBC_DrumPal", (0.76, 0.055, -0.54), size=(1.26, 1.12), rot_z=0.02)
    make_barrel_u(objs, "IBC_DrumA", (0.46, 0.195, -0.78), mat="Mat_QuarantineYellow")
    make_barrel_u(objs, "IBC_DrumB", (1.06, 0.195, -0.74), mat="Mat_CarBodyRescueRed")
    make_barrel_u(objs, "IBC_DrumC", (0.78, 0.195, -0.26), mat="Mat_QuarantineYellow")

    # Small vertical drum hand-pump pipe & warning sign stanchion (brings max height to ≈1.58m!)
    objs.append(make_cyl("IBC_PumpTube", 0.028, 0.028, 0.52, 8, loc=u2b(1.06, 1.32, -0.74), mat="Mat_Hub20_BrushedStainless"))
    objs.append(make_ubox("IBC_PumpHead", (0.18, 0.10, 0.08), uloc=(1.12, 1.56, -0.74), mat="Mat_MetalDark"))
    objs.append(make_cyl("IBC_SignPost", 0.028, 0.028, 1.50, 8, loc=u2b(1.52, 0.78, 0.10), mat="Mat_MetalDark"))
    make_hazard_diamond_u(objs, "IBC_HazSign", (1.52, 1.36, 0.06), face_dir='S', size=0.32)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S06_IbcPalletCluster.fbx"), "S06_IbcPalletCluster")


# ===========================================================================
# 6. Landmark_S06_B54GantrySign.fbx — 17.0m 4-spurige B54-Schilderbrücke
#    Outer piers at X=±8.2m, clear headroom >= 6.0m, signs Y=6.2..8.6m.
# ===========================================================================

def build_b54_gantry_sign(out_dir):
    clear_scene()
    objs = []
    pier_x = 8.20     # outer face ±8.48m -> total width ~17.0m!
    truss_bot = 6.18  # underside >= 6.06m > 6.0m clear headroom!
    truss_top = 7.48

    # Twin tubular galvanized steel portal piers at X = ±8.20m
    for sx in (-1.0, 1.0):
        px = sx * pier_x
        objs.append(make_ubox(f"B54_Base_{sx:.0f}", (0.60, 0.75, 1.38), uloc=(px, 0.375, 0.0), mat="Mat_Concrete", bevel=0.04))
        objs.append(make_ubox(f"B54_BaseYel_{sx:.0f}", (0.62, 0.36, 1.40), uloc=(px, 0.92, 0.0), mat="Mat_QuarantineYellow"))
        for lz in (-0.40, 0.40):
            objs.append(make_cyl(f"B54_Leg_{sx:.0f}_{lz:.2f}", 0.17, 0.14, truss_top - 0.65, 12, loc=u2b(px, 0.70 + (truss_top - 0.65) * 0.5, lz), mat="Mat_Trim_Zinc"))
        for hz in (2.2, 4.1, 6.0):
            objs.append(make_ubox(f"B54_LegTie_{sx:.0f}_{hz:.1f}", (0.18, 0.16, 0.88), uloc=(px, hz, 0.0), mat="Mat_MetalDark"))
            if hz < 5.5:
                objs.append(make_box_between(f"B54_LegDiag_{sx:.0f}_{hz:.1f}", u2b(px, hz, -0.38), u2b(px, hz + 1.85, 0.38), 0.075, 0.075, mat="Mat_Trim_Zinc"))
        make_beacon_u(objs, f"B54_PierLight_{sx:.0f}", (px, truss_top + 0.10, 0.0), mat="Mat_AmberEmissive", pole_h=0.28)

    # Galvanized steel overhead box-truss span (17.0m along ±X)
    for tz in (-0.42, 0.42):
        objs.append(make_ubox(f"B54_ChordB_{tz:.2f}", (17.00, 0.18, 0.18), uloc=(0.0, truss_bot, tz), mat="Mat_Trim_Zinc", bevel=0.01))
        objs.append(make_ubox(f"B54_ChordT_{tz:.2f}", (17.00, 0.18, 0.18), uloc=(0.0, truss_top, tz), mat="Mat_Trim_Zinc", bevel=0.01))
        n_bays = 10
        span = 16.40
        for bi in range(n_bays):
            x0 = -span * 0.5 + bi * (span / n_bays)
            x1 = x0 + (span / n_bays)
            objs.append(make_ubox(f"B54_Vert_{tz:.2f}_{bi}", (0.10, truss_top - truss_bot, 0.10), uloc=(x0, (truss_bot + truss_top) * 0.5, tz), mat="Mat_MetalDark"))
            objs.append(make_box_between(f"B54_Diag_{tz:.2f}_{bi}", u2b(x0, truss_bot if bi % 2 == 0 else truss_top, tz), u2b(x1, truss_top if bi % 2 == 0 else truss_bot, tz), 0.085, 0.085, mat="Mat_Trim_Zinc"))
    # Top/bottom transverse ties
    for cx in (-8.2, -5.0, -2.0, 2.0, 5.0, 8.2):
        objs.append(make_ubox(f"B54_TieB_{cx:.1f}", (0.14, 0.14, 0.92), uloc=(cx, truss_bot, 0.0), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"B54_TieT_{cx:.1f}", (0.14, 0.14, 0.92), uloc=(cx, truss_top, 0.0), mat="Mat_MetalDark"))

    # Large dual-sided Autobahn/Bundesstraße signboards (Y = 6.20..8.60m!)
    for fdir, fz in (('S', -0.58), ('N', 0.58)):
        out = -1.0 if fdir == 'S' else 1.0
        # Mirror panel & arrows on North side so they never clip into B54_ShieldBack_N / B54_Warn_N
        blue_cx = -0.90 if fdir == 'S' else 0.90
        lane_arrows = (-2.6, 0.8) if fdir == 'S' else (-0.8, 2.6)
        # Main Blue "CHEMIEPARK" overhead destination panel (9.2 × 2.25m) — solid industrial blue without vehicle livery
        objs.append(make_ubox(f"B54_BlueBack_{fdir}", (9.20, 2.25, 0.12), uloc=(blue_cx, 7.42, fz), mat="Mat_Hub20_LockerBlue", bevel=0.015))
        # Crisp white border frame
        for by_off in (-1.07, 1.07):
            objs.append(make_ubox(f"B54_BorderH_{fdir}_{by_off:.2f}", (9.26, 0.10, 0.14), uloc=(blue_cx, 7.42 + by_off, fz), mat="Mat_ParkingLineWhite"))
        for bx_off in (-4.56, 4.56):
            objs.append(make_ubox(f"B54_BorderV_{fdir}_{bx_off:.2f}", (0.10, 2.25, 0.14), uloc=(blue_cx + bx_off, 7.42, fz), mat="Mat_ParkingLineWhite"))
        make_block_text_u(objs, f"B54_ChemTxt_{fdir}", "CHEMIEPARK", (blue_cx, 7.72, fz + out * 0.065), face_dir=fdir, char_h=0.72, depth=0.045, mat="Mat_ParkingLineWhite")
        # 2 downward lane arrows pointing straight to the 2 main carriageway lanes
        for ax in lane_arrows:
            objs.append(make_ubox(f"B54_ArrStem_{fdir}_{ax:.1f}", (0.16, 0.44, 0.04), uloc=(ax, 6.82, fz + out * 0.075), mat="Mat_ParkingLineWhite"))
            objs.append(make_ubox(f"B54_ArrHeadL_{fdir}_{ax:.1f}", (0.14, 0.34, 0.04), uloc=(ax - 0.10, 6.62, fz + out * 0.075), urot=(0.0, 0.0, 0.72), mat="Mat_ParkingLineWhite"))
            objs.append(make_ubox(f"B54_ArrHeadR_{fdir}_{ax:.1f}", (0.14, 0.34, 0.04), uloc=(ax + 0.10, 6.62, fz + out * 0.075), urot=(0.0, 0.0, -0.72), mat="Mat_ParkingLineWhite"))

        # Yellow Bundesstraße "B54" shield on right side relative to approaching traffic (2.75 × 1.30m)
        bx_sh = 5.45 if fdir == 'S' else -5.45
        objs.append(make_ubox(f"B54_ShieldBack_{fdir}", (2.75, 1.30, 0.13), uloc=(bx_sh, 7.75, fz), mat="Mat_MetalDark", bevel=0.015))
        objs.append(make_ubox(f"B54_ShieldYel_{fdir}", (2.55, 1.10, 0.15), uloc=(bx_sh, 7.75, fz), mat="Mat_QuarantineYellow"))
        make_block_text_u(objs, f"B54_NumTxt_{fdir}", "B54", (bx_sh, 7.75, fz + out * 0.08), face_dir=fdir, char_h=0.72, depth=0.045, mat="Mat_MetalDark")

        # Pure geometric hazard warning plaque below B54 shield (zero text, zero extra VRAM; replaces wrong "SEKTOR 01" Mat_SignQuarantine)
        warn_y = 6.66
        objs.append(make_ubox(f"B54_WarnFrame_{fdir}", (1.84, 0.64, 0.08), uloc=(bx_sh, warn_y, fz + out * 0.03), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_ubox(f"B54_WarnYel_{fdir}", (1.72, 0.52, 0.095), uloc=(bx_sh, warn_y, fz + out * 0.034), mat="Mat_QuarantineYellow"))
        # Diagonal black warning stripes clipped strictly inside the yellow inner rectangle [-0.85..+0.85] x [-0.255..+0.255]
        stripe_bm = bmesh.new()
        half_w, half_h = 0.855, 0.255
        z_a, z_b = fz + out * 0.005, fz + out * 0.092
        z_min_s, z_max_s = min(z_a, z_b), max(z_a, z_b)
        for sx_off in (-0.66, -0.36, -0.06, 0.24, 0.54):
            # Clipped parallelogram in local (u, v) along X/Y: x0 at bottom, shifted +0.19 at top
            sw = 0.13
            shift = 0.19 * (1.0 if fdir == 'S' else -1.0)
            pts_uv = [
                (sx_off - sw * 0.5, -half_h),
                (sx_off + sw * 0.5, -half_h),
                (sx_off + sw * 0.5 + shift, half_h),
                (sx_off - sw * 0.5 + shift, half_h),
            ]
            # Sutherland-Hodgman clip against x in [-half_w, +half_w]
            def _clip_x(poly, bound, keep_ge):
                out_p = []
                n = len(poly)
                for idx_p in range(n):
                    p0 = poly[idx_p]
                    p1 = poly[(idx_p + 1) % n]
                    in0 = (p0[0] >= bound) if keep_ge else (p0[0] <= bound)
                    in1 = (p1[0] >= bound) if keep_ge else (p1[0] <= bound)
                    if in0 and in1:
                        out_p.append(p1)
                    elif in0 and not in1:
                        t = (bound - p0[0]) / (p1[0] - p0[0])
                        out_p.append((bound, p0[1] + t * (p1[1] - p0[1])))
                    elif not in0 and in1:
                        t = (bound - p0[0]) / (p1[0] - p0[0])
                        out_p.append((bound, p0[1] + t * (p1[1] - p0[1])))
                        out_p.append(p1)
                return out_p
            poly = _clip_x(_clip_x(pts_uv, -half_w, True), half_w, False)
            if len(poly) < 3:
                continue
            va = [stripe_bm.verts.new(u2b(bx_sh + u, warn_y + v, z_min_s)) for (u, v) in poly]
            vb = [stripe_bm.verts.new(u2b(bx_sh + u, warn_y + v, z_max_s)) for (u, v) in poly]
            np_len = len(va)
            for idx_s in range(np_len):
                jn = (idx_s + 1) % np_len
                stripe_bm.faces.new((va[idx_s], va[jn], vb[jn], vb[idx_s]))
            stripe_bm.faces.new(list(reversed(va)))
            stripe_bm.faces.new(vb)
        bmesh.ops.recalc_face_normals(stripe_bm, faces=stripe_bm.faces)
        stripe_mesh = bpy.data.meshes.new(f"B54_WarnStripes_{fdir}")
        stripe_bm.to_mesh(stripe_mesh)
        stripe_bm.free()
        stripe_obj = bpy.data.objects.new(f"B54_WarnStripes_{fdir}", stripe_mesh)
        bpy.context.collection.objects.link(stripe_obj)
        assign_material(stripe_obj, "Mat_MetalDark")
        apply_box_uv(stripe_obj, 0.5)
        objs.append(stripe_obj)

        # Overhead sign wash-lights mirrored symmetrically with the blue panel and B54 shield
        for lx in (blue_cx - 3.3, blue_cx, blue_cx + 3.3, bx_sh):
            objs.append(make_box_between(f"B54_LampArm_{fdir}_{lx:.1f}", u2b(lx, 8.60, fz), u2b(lx, 8.70, fz + out * 0.65), 0.055, 0.055, mat="Mat_MetalDark"))
            objs.append(make_ubox(f"B54_LampGlow_{fdir}_{lx:.1f}", (0.68, 0.08, 0.18), uloc=(lx, 8.66, fz + out * 0.65), mat="Mat_LampEmissive"))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S06_B54GantrySign.fbx"), "S06_B54GantrySign")


# ===========================================================================
# 7. Landmark_S06_TankerWreck.fbx — ~2.8×3.5×12.5m Chemie-Tanklaster-Auflieger
#    Grounded cleanly on wheels at Y=0.0, tilted tank barrel (~6.5° list) with
#    dents, ADR orange/yellow hazard plates, landing legs & rear tri-axle.
# ===========================================================================

def build_tanker_wreck(out_dir):
    clear_scene()
    objs = []
    wheel_r = 0.50

    # Subtle ground leak sheen puddle flush on Y=0.01m underneath tank belly
    objs.append(make_cyl("TW_Leak", 1.75, 1.75, 0.018, 18, loc=u2b(0.55, 0.009, 0.35), mat="Mat_AsphaltRoad"))

    # Trailer heavy steel chassis frame resting stably on 3 rear axles + front landing gear (Y=0.0!)
    frame_y = 1.08
    for sx in (-0.54, 0.54):
        objs.append(make_ubox(f"TW_Beam_{sx:.2f}", (0.16, 0.28, 11.40), uloc=(sx, frame_y, 0.0), mat="Mat_MetalDark", bevel=0.012))
    for cz in (-5.2, -3.4, -1.6, 0.4, 2.2, 4.0, 5.5):
        objs.append(make_ubox(f"TW_Cross_{cz:.1f}", (1.30, 0.18, 0.16), uloc=(0.0, frame_y, cz), mat="Mat_MetalDark"))

    # Rear tri-axle dual tires grounded EXACTLY at Y = 0.00m!
    for ai, az in enumerate((2.15, 3.55, 4.95)):
        objs.append(make_cyl(f"TW_Axle_{ai}", 0.085, 0.085, 2.42, 12, loc=u2b(0.0, wheel_r, az), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_MetalDark"))
        for sx in (-1.0, 1.0):
            # Dual tires per side (outer X ≈ ±1.26m)
            for tx in (0.94, 1.24):
                objs.append(make_cyl(f"TW_Tire_{ai}_{sx:.0f}_{tx:.2f}", wheel_r, wheel_r, 0.24, 20, loc=u2b(sx * tx, wheel_r, az), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_RubberDark"))
            objs.append(make_cyl(f"TW_Rim_{ai}_{sx:.0f}", wheel_r * 0.52, wheel_r * 0.52, 0.56, 14, loc=u2b(sx * 1.09, wheel_r, az), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_Trim_Zinc"))
            # Arched wheel fender guard
            objs.append(make_ubox(f"TW_Fender_{ai}_{sx:.0f}", (0.62, 0.06, 1.22), uloc=(sx * 1.09, 1.12, az), mat="Mat_MetalDark", bevel=0.01))

    # Front retractable heavy landing legs grounded flush at Y = 0.00m!
    for sx in (-0.84, 0.84):
        objs.append(make_ubox(f"TW_Leg_{sx:.2f}", (0.14, 1.04, 0.14), uloc=(sx, 0.58, -3.55), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"TW_LegFoot_{sx:.2f}", (0.34, 0.06, 0.34), uloc=(sx, 0.03, -3.55), mat="Mat_MetalDark"))
    # Kingpin fifth-wheel apron & rear underride bumper with red tail lenses
    objs.append(make_ubox("TW_KingApron", (2.30, 0.16, 1.55), uloc=(0.0, 1.16, -4.95), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_ubox("TW_RearBump", (2.48, 0.22, 0.16), uloc=(0.0, 0.62, 6.02), mat="Mat_MetalDark", bevel=0.01))
    for sx in (-0.98, 0.98):
        objs.append(make_ubox(f"TW_Tail_{sx:.2f}", (0.36, 0.14, 0.08), uloc=(sx, 0.72, 6.08), mat="Mat_MedicalRed"))
    objs.append(make_ubox("TW_RearPlate", (1.60, 0.22, 0.06), uloc=(0.0, 0.72, 6.06), mat="Mat_QuarantineYellow"))

    # Tilted / slightly buckled chemical tank barrel (6.5° roll list, looks wrecked while wheels stay level on Y=0!)
    roll = math.radians(6.5)
    tank_parts = []
    tc_y = 2.34
    tank_r = 1.16
    tank_len = 10.60
    tank_parts.append(make_cyl("TW_Barrel", tank_r, tank_r, tank_len, 28, loc=u2b(0.0, 0.0, 0.0), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_Hub20_BrushedStainless", uv_scale=0.25))
    # Subtle white mid band + rust impact scuff collars (dented collision feel)
    tank_parts.append(make_cyl("TW_WhiteBand", tank_r + 0.022, tank_r + 0.022, 3.80, 28, loc=u2b(0.0, 0.0, -0.40), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_Hub20_MedEnamelWhite"))
    tank_parts.append(make_cyl("TW_DentRing", tank_r * 0.93, tank_r + 0.03, 0.52, 24, loc=u2b(0.08, -0.06, 1.85), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_ContainerRust"))
    for ez in (-1.0, 1.0):
        tank_parts.append(make_cyl(f"TW_Cap_{ez:.0f}_A", tank_r, tank_r * 0.76, 0.42, 24, loc=u2b(0.0, 0.0, ez * (tank_len * 0.5 + 0.20)), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_Hub20_MedEnamelWhite"))
        tank_parts.append(make_cyl(f"TW_Cap_{ez:.0f}_B", tank_r * 0.76, tank_r * 0.30, 0.30, 20, loc=u2b(0.0, 0.0, ez * (tank_len * 0.5 + 0.54)), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_MetalDark"))
    for rz in (-4.0, -1.6, 0.8, 3.6):
        tank_parts.append(make_cyl(f"TW_Strap_{rz:.1f}", tank_r + 0.04, tank_r + 0.04, 0.14, 28, loc=u2b(0.0, 0.0, rz), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_MetalDark"))
        tank_parts.append(make_ubox(f"TW_Saddle_{rz:.1f}", (1.88, 0.82, 0.32), uloc=(0.0, -0.92, rz), mat="Mat_MetalDark", bevel=0.015))
    # Top manway hatches & buckled catwalk rail
    for hz in (-2.5, 0.0, 2.5):
        tank_parts.append(make_cyl(f"TW_Manway_{hz:.1f}", 0.34, 0.34, 0.16, 16, loc=u2b(0.0, tank_r + 0.06, hz), mat="Mat_MetalDark"))
    tank_parts.append(make_ubox("TW_Catwalk", (0.48, 0.05, 8.60), uloc=(-0.56, tank_r + 0.04, 0.20), mat="Mat_MetalDark"))
    tank_parts.append(make_ubox("TW_CatRail", (0.045, 0.32, 8.40), uloc=(-0.78, tank_r + 0.22, 0.20), urot=(0.03, 0.0, 0.12), mat="Mat_QuarantineYellow"))

    # Gefahrgut orange-yellow ADR placards on rear & both flanks!
    tank_parts.append(make_ubox("TW_ADR_BackF", (0.64, 0.44, 0.06), uloc=(0.0, -0.05, tank_len * 0.5 + 0.68), mat="Mat_MetalDark"))
    tank_parts.append(make_ubox("TW_ADR_BackY", (0.56, 0.36, 0.08), uloc=(0.0, -0.05, tank_len * 0.5 + 0.68), mat="Mat_SignQuarantine"))
    for sx in (-1.0, 1.0):
        for pz in (-2.6, 2.4):
            tank_parts.append(make_ubox(f"TW_HazF_{sx:.0f}_{pz:.1f}", (0.06, 0.52, 0.52), uloc=(sx * (tank_r + 0.04), 0.0, pz), urot=(math.pi * 0.25, 0.0, 0.0), mat="Mat_MetalDark"))
            tank_parts.append(make_ubox(f"TW_HazY_{sx:.0f}_{pz:.1f}", (0.08, 0.44, 0.44), uloc=(sx * (tank_r + 0.05), 0.0, pz), urot=(math.pi * 0.25, 0.0, 0.0), mat="Mat_QuarantineYellow"))

    # Apply realistic wreck roll & lift center to (0.08, 2.34, 0.0) in Unity
    bpy.context.view_layer.update()
    roll_xform = Matrix.Translation(Vector(u2b(0.08, tc_y, 0.0))) @ Euler((0.0, roll, 0.025), 'XYZ').to_matrix().to_4x4()
    for p in tank_parts:
        p.matrix_world = roll_xform @ p.matrix_world
        objs.append(p)

    # 1 upright hazard bar / red fire extinguisher box tucked on side frame
    objs.append(make_ubox("TW_HoseBox", (0.52, 0.48, 2.45), uloc=(-1.04, 0.78, -0.85), mat="Mat_CarBodyRescueRed", bevel=0.015))
    objs.append(make_ubox("TW_ToolBox", (0.50, 0.46, 1.55), uloc=(1.04, 0.78, -1.10), mat="Mat_MetalDark", bevel=0.015))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S06_TankerWreck.fbx"), "S06_TankerWreck")


# ===========================================================================
# 8. Landmark_Labor_BiohazardRoofVents.fbx — poi_serum_labor
#    24×16m (X∈[-12,12], Z∈[-8,8]), 2F roofY=7.0m
#    Notches: NW (0..1, 7) empty; SE (10..11, 0..1) empty.
#    D_EXT: (11,2,'E')(+12,-3), (10,2,'S')(+9,-4), (0,4,'W')(-12,+1), (3,7,'N')(-5,+8)
# ===========================================================================

def build_labor_biohazard_roof_vents(out_dir):
    clear_scene()
    objs = []
    roof_y = 7.0

    # Column-free glass entrance canopy wrapping East (11,2,E) & South (10,2,S) entrances!
    objs.append(make_ubox("LB_CanE_Frame", (2.15, 0.14, 3.60), uloc=(13.08, 3.12, -3.00), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_ubox("LB_CanE_Glass", (1.92, 0.08, 3.28), uloc=(13.08, 3.14, -3.00), mat="Mat_WindowGlass_Clear"))
    objs.append(make_ubox("LB_CanE_Trim", (0.10, 0.18, 3.68), uloc=(14.16, 3.12, -3.00), mat="Mat_QuarantineYellow"))
    for tz in (-4.4, -1.6):
        objs.append(make_box_between(f"LB_CanE_Tie_{tz:.1f}", u2b(12.0, 3.85, tz), u2b(13.95, 3.18, tz), 0.055, 0.055, mat="Mat_Hub20_BrushedStainless"))
    objs.append(make_ubox("LB_CanE_Lamp", (0.28, 0.06, 1.40), uloc=(12.95, 3.04, -3.00), mat="Mat_LampEmissive"))

    objs.append(make_ubox("LB_CanS_Frame", (3.60, 0.14, 2.00), uloc=(9.00, 3.12, -5.00), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_ubox("LB_CanS_Glass", (3.28, 0.08, 1.76), uloc=(9.00, 3.14, -5.00), mat="Mat_WindowGlass_Clear"))
    objs.append(make_ubox("LB_CanS_Trim", (3.68, 0.18, 0.10), uloc=(9.00, 3.12, -6.00), mat="Mat_QuarantineYellow"))
    for tx in (7.55, 10.45):
        objs.append(make_box_between(f"LB_CanS_Tie_{tx:.2f}", u2b(tx, 3.85, -4.0), u2b(tx, 3.18, -5.82), 0.055, 0.055, mat="Mat_Hub20_BrushedStainless"))
    objs.append(make_ubox("LB_CanS_Lamp", (1.40, 0.06, 0.28), uloc=(9.00, 3.04, -4.90), mat="Mat_LampEmissive"))

    # Cantilever hoods over West & North D_EXT doors
    make_cantilever_hood_u(objs, "LB_HoodW", (-12.0, 1.0), 'W', width=3.0, proj=1.25, y_top=3.05)
    make_cantilever_hood_u(objs, "LB_HoodN", (-5.0, 8.0), 'N', width=3.0, proj=1.25, y_top=3.05)

    # Prominent yellow Biohazard warning plaques & "LABOR" parapet header
    objs.append(make_ubox("LB_SignE", (0.10, 0.90, 4.40), uloc=(12.14, 6.20, 1.50), mat="Mat_QuarantineYellow", bevel=0.01))
    make_block_text_u(objs, "LB_TxtE", "LABOR", (12.19, 6.20, 1.50), face_dir='E', char_h=0.52, depth=0.04, mat="Mat_MetalDark")
    make_hazard_diamond_u(objs, "LB_HazE", (12.18, 3.92, -3.00), face_dir='E', size=0.82)
    make_hazard_diamond_u(objs, "LB_HazS", (9.00, 3.92, -4.16), face_dir='S', size=0.82)

    # Rooftop BSL-3 HEPA Filter Bank Box (strictly over solid center-east roof cells!)
    objs.append(make_ubox("LB_HepaPad", (7.40, 0.16, 4.20), uloc=(4.00, roof_y + 0.08, 1.40), mat="Mat_BunkerConcrete", bevel=0.02))
    objs.append(make_ubox("LB_HepaBox", (6.80, 2.25, 3.60), uloc=(4.00, roof_y + 1.28, 1.40), mat="Mat_Hub20_CabinetGrey", bevel=0.04))
    objs.append(make_ubox("LB_HepaRoof", (6.95, 0.14, 3.75), uloc=(4.00, roof_y + 2.46, 1.40), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_ubox("LB_HepaStripe", (6.86, 0.24, 3.66), uloc=(4.00, roof_y + 1.98, 1.40), mat="Mat_QuarantineYellow"))
    for fx in (1.7, 4.0, 6.3):
        objs.append(make_ubox(f"LB_FilterDoor_{fx:.1f}", (1.35, 1.45, 0.08), uloc=(fx, roof_y + 1.05, -0.42), mat="Mat_WindowDark"))
    make_hvac_unit_u(objs, "LB_Hvac", (3.20, roof_y, -3.10), size=(3.6, 1.45, 2.2))

    # Twin Tall Biohazard Exhaust Scrubber Stacks (solid roof center-west X∈[-7,-1], Z∈[-2,+3])
    for si, (sx, sz, sh) in enumerate(((-5.2, 0.6, 5.8), (-1.8, 1.8, 4.9))):
        objs.append(make_ubox(f"LB_Scrub_{si}", (2.40, 1.45, 2.40), uloc=(sx, roof_y + 0.725, sz), mat="Mat_CorrugatedMetal", bevel=0.03))
        objs.append(make_cyl(f"LB_Stack_{si}", 0.68, 0.56, sh, 20, loc=u2b(sx, roof_y + 1.45 + sh * 0.5, sz), mat="Mat_Hub20_BrushedStainless"))
        objs.append(make_cyl(f"LB_StBand_{si}", 0.65, 0.63, 0.55, 20, loc=u2b(sx, roof_y + 1.45 + sh * 0.72, sz), mat="Mat_QuarantineYellow"))
        objs.append(make_cyl(f"LB_StCap_{si}", 0.92, 0.28, 0.34, 18, loc=u2b(sx, roof_y + 1.45 + sh + 0.28, sz), mat="Mat_MetalDark"))
        make_beacon_u(objs, f"LB_StBeacon_{si}", (sx, roof_y + 1.45 + sh + 0.42, sz), mat="Mat_EmissiveRedCross", pole_h=0.08)

    # Stainless duct manifolds linking HEPA bank to both biohazard stacks
    make_flanged_pipe_u(objs, "LB_DuctA", (0.60, roof_y + 1.55, 0.60), (-4.0, roof_y + 1.55, 0.60), 0.44, flange_step=1.8, mat="Mat_CorrugatedMetal")
    make_flanged_pipe_u(objs, "LB_DuctB", (0.60, roof_y + 1.55, 1.80), (-0.6, roof_y + 1.55, 1.80), 0.40, flange_step=1.6, mat="Mat_CorrugatedMetal")

    # Roof safety railings on straight solid edges (avoiding NW & SE notches)
    make_railing_u(objs, "LB_RailS", (-11.6, roof_y, -7.6), (7.6, roof_y, -7.6), height=0.88, post_step=3.2)
    make_railing_u(objs, "LB_RailN", (-7.6, roof_y, 7.6), (11.6, roof_y, 7.6), height=0.88, post_step=3.2)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Labor_BiohazardRoofVents.fbx"), "Labor_BiohazardRoofVents")


# ===========================================================================
# 9. Landmark_Reaktor_PipeStacks.fbx — poi_reaktorhalle
#    26×16m (X∈[-13,13], Z∈[-8,8]), 2F roofY=7.0m
#    Notches: NW (0..2, 6..7) empty; SE (10..12, 0..1) empty.
#    D_EXT: (0,3,'W')(-13,-1), (12,5,'E')(+13,+3), (1,0,'S')(-10,-8), (5,7,'N')(-2,+8)
# ===========================================================================

def build_reaktor_pipe_stacks(out_dir):
    clear_scene()
    objs = []
    roof_y = 7.0

    # Twin Massive Industrial Exhaust Stacks rising cleanly to Y = 18.0m exact!
    stack_coords = [(1.8, 0.8), (6.4, 0.8)]
    for si, (sx, sz) in enumerate(stack_coords):
        # Reinforced concrete roof plinth
        objs.append(make_ubox(f"RK_Plinth_{si}", (3.40, 0.72, 3.40), uloc=(sx, roof_y + 0.36, sz), mat="Mat_BunkerConcrete", bevel=0.04))
        objs.append(make_cyl(f"RK_BaseFl_{si}", 1.52, 1.38, 0.65, 24, loc=u2b(sx, roof_y + 1.00, sz), mat="Mat_MetalDark"))
        # Tapered steel chimney barrel (Y = 8.32..17.65m)
        objs.append(make_cyl(f"RK_Stack_{si}", 1.30, 0.86, 9.33, 28, loc=u2b(sx, roof_y + 5.98, sz), mat="Mat_Hub20_BrushedStainless", uv_scale=0.18))
        # Aviation red/white hazard stripes near stack crown
        objs.append(make_cyl(f"RK_BandR1_{si}", 1.02, 0.99, 0.85, 28, loc=u2b(sx, 14.95, sz), mat="Mat_CarBodyRescueRed"))
        objs.append(make_cyl(f"RK_BandW_{si}", 0.99, 0.95, 0.85, 28, loc=u2b(sx, 15.80, sz), mat="Mat_ParkingLineWhite"))
        objs.append(make_cyl(f"RK_BandR2_{si}", 0.95, 0.90, 0.85, 28, loc=u2b(sx, 16.65, sz), mat="Mat_CarBodyRescueRed"))
        objs.append(make_cyl(f"RK_Lip_{si}", 1.02, 1.02, 0.22, 24, loc=u2b(sx, 17.65, sz), mat="Mat_MetalDark"))
        make_beacon_u(objs, f"RK_Beacon_{si}", (sx + 0.86, 17.68, sz), mat="Mat_EmissiveRedCross", pole_h=0.12)

    # Steel lattice tie-bridges linking the twin stacks at Y=11.4m & Y=15.0m + upper catwalk
    for ty in (11.4, 15.0):
        objs.append(make_ubox(f"RK_TieBeam_{ty:.1f}", (4.60, 0.24, 1.40), uloc=(4.10, ty, 0.80), mat="Mat_MetalDark", bevel=0.015))
        make_railing_u(objs, f"RK_TieRailS_{ty:.1f}", (2.6, ty + 0.12, 0.14), (5.6, ty + 0.12, 0.14), height=0.88, post_step=1.5)
        make_railing_u(objs, f"RK_TieRailN_{ty:.1f}", (2.6, ty + 0.12, 1.46), (5.6, ty + 0.12, 1.46), height=0.88, post_step=1.5)
    # Caged ladder up east stack to upper bridge
    make_caged_ladder_u(objs, "RK_StackLad", (7.86, roof_y + 0.05, 0.80), (7.52, 15.10, 0.80), out_dir='E', cage_start_y=roof_y + 2.2)

    # Rooftop Heat-Exchanger Skid (twin horizontal drums + fin-cooler box, solid west-center roof!)
    objs.append(make_ubox("RK_HexPad", (7.80, 0.20, 6.20), uloc=(-5.20, roof_y + 0.10, -1.60), mat="Mat_BunkerConcrete", bevel=0.02))
    for hz in (-3.2, -0.4):
        objs.append(make_cyl(f"RK_Drum_{hz:.1f}", 0.92, 0.92, 5.40, 22, loc=u2b(-5.20, roof_y + 1.38, hz), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_Furn_SteelGrey"))
        for sx in (-7.2, -5.2, -3.2):
            objs.append(make_ubox(f"RK_Sad_{hz:.1f}_{sx:.1f}", (0.36, 0.92, 1.65), uloc=(sx, roof_y + 0.58, hz), mat="Mat_MetalDark"))
        for ex in (-7.95, -2.45):
            objs.append(make_cyl(f"RK_DCap_{hz:.1f}_{ex:.2f}", 0.92, 0.52, 0.38, 20, loc=u2b(ex, roof_y + 1.38, hz), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_MetalDark"))

    # Bundled process pipes connecting heat exchangers -> stacks -> roof-edge bridge stubs (W & E!)
    make_flanged_pipe_u(objs, "RK_PipeA", (-12.90, roof_y + 1.10, -0.60), (0.80, roof_y + 1.10, -0.60), 0.34, flange_step=3.2, mat="Mat_Hub20_BrushedStainless", ring_mat="Mat_QuarantineYellow")
    make_flanged_pipe_u(objs, "RK_PipeB", (-12.90, roof_y + 1.10, 0.60), (6.40, roof_y + 1.10, 0.60), 0.28, flange_step=3.2, mat="Mat_Hub20_LockerBlue", ring_mat="Mat_Trim_Zinc")
    make_flanged_pipe_u(objs, "RK_PipeC", (6.40, roof_y + 1.10, 0.00), (12.90, roof_y + 1.10, 0.00), 0.32, flange_step=3.0, mat="Mat_Hub20_BrushedStainless", ring_mat="Mat_QuarantineYellow")
    make_flanged_pipe_u(objs, "RK_PipeD", (6.40, roof_y + 1.10, 1.25), (12.90, roof_y + 1.10, 1.25), 0.24, flange_step=3.0, mat="Mat_ContainerRust")

    # Roof signage band facing West ("REAKTOR")
    objs.append(make_ubox("RK_SignW", (0.10, 0.85, 5.20), uloc=(-13.14, 6.20, -1.00), mat="Mat_QuarantineYellow", bevel=0.01))
    make_block_text_u(objs, "RK_TxtW", "REAKTOR", (-13.19, 6.20, -1.00), face_dir='W', char_h=0.50, depth=0.04, mat="Mat_MetalDark")

    # Column-free cantilevered hoods over all 4 D_EXT doors
    make_cantilever_hood_u(objs, "RK_HoodW", (-13.0, -1.0), 'W', width=3.2, proj=1.35, y_top=3.05)
    make_cantilever_hood_u(objs, "RK_HoodE", (13.0, 3.0), 'E', width=3.0, proj=1.25, y_top=3.05)
    make_cantilever_hood_u(objs, "RK_HoodS", (-10.0, -8.0), 'S', width=3.0, proj=1.25, y_top=3.05)
    make_cantilever_hood_u(objs, "RK_HoodN", (-2.0, 8.0), 'N', width=3.0, proj=1.25, y_top=3.05)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Reaktor_PipeStacks.fbx"), "Reaktor_PipeStacks")


# ===========================================================================
# 10. Landmark_Leitstand_ControlGlass.fbx — poi_leitstand (3F!)
#     18×14m (X∈[-9,9], Z∈[-7,7]), 3F roofY=10.5m!
#     STRICT RULE: ZERO geometry anywhere below Y < 10.45m!
#     Notches: SW (0..1, 0..1) empty; NE (8, 6) empty.
# ===========================================================================

def build_leitstand_control_glass(out_dir):
    clear_scene()
    objs = []
    roof_y = 10.50  # ALL geometry strictly >= 10.50m (zero penetration into F2 interior!)

    # Perimeter cantilevered sunshade overhang / brise-soleil cornice hugging solid 3F roofline (Y=10.52..11.06m)
    # Segments follow exact solid footprint skipping SW notch (X∈[-9,-5], Z∈[-7,-3]) & NE notch (X∈[7,9], Z∈[5,7])!
    edges = [
        # (center_u, size_u)
        ((2.0, roof_y + 0.14, -7.56), (14.4, 0.22, 1.24)),   # South main edge X∈[-5.2,+9.2]
        ((-7.0, roof_y + 0.14, -3.56), (4.4, 0.22, 1.24)),   # South step of SW notch X∈[-9.2,-4.8]
        ((-5.56, roof_y + 0.14, -5.0), (1.24, 0.22, 4.2)),   # West step of SW notch Z∈[-7.1,-2.9]
        ((-9.56, roof_y + 0.14, 2.0), (1.24, 0.22, 10.4)),   # West main edge Z∈[-3.2,+7.2]
        ((-1.0, roof_y + 0.14, 7.56), (16.4, 0.22, 1.24)),   # North main edge X∈[-9.2,+7.2]
        ((8.0, roof_y + 0.14, 5.56), (2.4, 0.22, 1.24)),     # North step of NE notch X∈[+6.8,+9.2]
        ((7.56, roof_y + 0.14, 6.0), (1.24, 0.22, 2.2)),     # East step of NE notch Z∈[+4.9,+7.1]
        ((9.56, roof_y + 0.14, -1.0), (1.24, 0.22, 12.4)),   # East main edge Z∈[-7.2,+5.2]
    ]
    for ei, (uloc, usize) in enumerate(edges):
        objs.append(make_ubox(f"LS_Cornice_{ei}", usize, uloc=uloc, mat="Mat_MetalDark", bevel=0.02))
        objs.append(make_ubox(f"LS_CornBand_{ei}", (usize[0] + 0.04, 0.12, usize[2] + 0.04), uloc=(uloc[0], roof_y + 0.28, uloc[2]), mat="Mat_QuarantineYellow"))

    # Sloped dark aluminum roof parapet safety rails along straight main roof edges
    make_railing_u(objs, "LS_RailS", (-4.8, roof_y + 0.02, -6.78), (8.8, roof_y + 0.02, -6.78), height=0.92, post_step=2.7)
    make_railing_u(objs, "LS_RailN", (-8.8, roof_y + 0.02, 6.78), (6.8, roof_y + 0.02, 6.78), height=0.92, post_step=2.7)
    make_railing_u(objs, "LS_RailW", (-8.78, roof_y + 0.02, -2.8), (-8.78, roof_y + 0.02, 6.78), height=0.92, post_step=2.7)
    make_railing_u(objs, "LS_RailE", (8.78, roof_y + 0.02, -6.78), (8.78, roof_y + 0.02, 4.8), height=0.92, post_step=2.7)

    # Bold yellow-black "LEITSTAND" fascia billboard atop South parapet (facing -Z) & smaller North sign!
    objs.append(make_ubox("LS_SignFrameS", (8.80, 1.24, 0.18), uloc=(1.80, roof_y + 0.92, -7.28), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_ubox("LS_SignFaceS", (8.56, 1.02, 0.20), uloc=(1.80, roof_y + 0.92, -7.28), mat="Mat_QuarantineYellow"))
    make_block_text_u(objs, "LS_TxtS", "LEITSTAND", (1.80, roof_y + 0.92, -7.39), face_dir='S', char_h=0.68, depth=0.045, mat="Mat_MetalDark")
    for sx in (-1.9, 5.5):
        objs.append(make_ubox(f"LS_SignLeg_{sx:.1f}", (0.14, 0.56, 0.14), uloc=(sx, roof_y + 0.28, -7.12), mat="Mat_MetalDark"))

    objs.append(make_ubox("LS_SignFrameN", (6.80, 1.02, 0.16), uloc=(-1.00, roof_y + 0.84, 7.22), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_ubox("LS_SignFaceN", (6.58, 0.82, 0.18), uloc=(-1.00, roof_y + 0.84, 7.22), mat="Mat_QuarantineYellow"))
    make_block_text_u(objs, "LS_TxtN", "LEITSTAND", (-1.00, roof_y + 0.84, 7.32), face_dir='N', char_h=0.52, depth=0.04, mat="Mat_MetalDark")

    # Tall rooftop lattice radio / meteorological antenna mast (solid roof core X=-3.2, Z=1.8 -> Y=10.50..18.2m!)
    mx, mz = -3.2, 1.8
    objs.append(make_ubox("LS_MastPad", (2.10, 0.24, 2.10), uloc=(mx, roof_y + 0.12, mz), mat="Mat_BunkerConcrete", bevel=0.02))
    base_hw, top_hw, mh = 0.68, 0.22, 7.20
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for ci, (sx, sz) in enumerate(corners):
        objs.append(make_box_between(f"LS_MastLeg_{ci}", u2b(mx + sx * base_hw, roof_y + 0.20, mz + sz * base_hw), u2b(mx + sx * top_hw, roof_y + mh, mz + sz * top_hw), 0.085, 0.085, mat="Mat_Trim_Zinc"))
    for tier in range(4):
        t0, t1 = tier / 4.0, (tier + 1) / 4.0
        y0, y1 = roof_y + 0.20 + t0 * (mh - 0.20), roof_y + 0.20 + t1 * (mh - 0.20)
        h0 = base_hw + (top_hw - base_hw) * t0
        h1 = base_hw + (top_hw - base_hw) * t1
        for si in range(4):
            c0, c1 = corners[si], corners[(si + 1) % 4]
            objs.append(make_box_between(f"LS_MTie_{tier}_{si}", u2b(mx + c0[0] * h1, y1, mz + c0[1] * h1), u2b(mx + c1[0] * h1, y1, mz + c1[1] * h1), 0.05, 0.05, mat="Mat_MetalDark"))
            objs.append(make_box_between(f"LS_MDiag_{tier}_{si}", u2b(mx + c0[0] * h0, y0, mz + c0[1] * h0), u2b(mx + c1[0] * h1, y1, mz + c1[1] * h1), 0.04, 0.04, mat="Mat_Trim_Zinc"))
    # Microwave comms dish + weather crossarm + red aviation beacon
    objs.append(make_cyl("LS_Dish", 0.65, 0.42, 0.22, 16, loc=u2b(mx + 0.58, roof_y + 5.2, mz - 0.28), rot=(math.pi * 0.48, 0.0, -0.35), mat="Mat_Hub20_MedEnamelWhite"))
    objs.append(make_cyl("LS_MastSpire", 0.055, 0.03, 1.55, 8, loc=u2b(mx, roof_y + mh + 0.72, mz), mat="Mat_CarBodyRescueRed"))
    objs.append(make_ubox("LS_WxArm", (1.85, 0.06, 0.06), uloc=(mx, roof_y + 6.45, mz), mat="Mat_Trim_Zinc"))
    make_beacon_u(objs, "LS_Beacon", (mx, roof_y + mh + 1.48, mz), mat="Mat_EmissiveRedCross", pole_h=0.05)

    # Rooftop HVAC chillers & glazed skylight dome (solid SE/E roof zone)
    make_hvac_unit_u(objs, "LS_HvacA", (3.6, roof_y, -1.8), size=(3.2, 1.35, 2.0))
    make_hvac_unit_u(objs, "LS_HvacB", (3.6, roof_y, 2.2), size=(2.6, 1.25, 1.8))
    objs.append(make_ubox("LS_SkyBase", (2.8, 0.34, 2.4), uloc=(-2.0, roof_y + 0.17, -2.5), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_ubox("LS_SkyGlass", (2.5, 0.20, 2.1), uloc=(-2.0, roof_y + 0.42, -2.5), mat="Mat_WindowGlass_Clear", bevel=0.03))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Leitstand_ControlGlass.fbx"), "Leitstand_ControlGlass")


# ===========================================================================
# 11. Landmark_Feuerwehr_RedTruckBays.fbx — poi_werksfeuerwehr
#     22×14m (X∈[-11,11], Z∈[-7,7]), 2F roofY=7.0m
#     Notch: SE (9..10, 0..1) empty!
#     D_EXT: (0,2,'W')(-11,-2), (7,0,'S')(+4,-7), (10,5,'E')(+11,+4), (4,6,'N')(-2,+7)
# ===========================================================================

def build_feuerwehr_red_truck_bays(out_dir):
    clear_scene()
    objs = []
    roof_y = 7.0

    # Classic German Schlauchturm (hose drying tower, h=15.0m exact!) on solid SW roof corner (-8.0, 7.0, -4.4)
    tx, tz = -8.0, -4.4
    objs.append(make_ubox("FW_TowPlinth", (3.40, 0.32, 3.40), uloc=(tx, roof_y + 0.16, tz), mat="Mat_Clinker_DarkBrown", bevel=0.025))
    objs.append(make_ubox("FW_TowShaft", (3.00, 6.80, 3.00), uloc=(tx, roof_y + 3.72, tz), mat="Mat_ClinkerBrick", bevel=0.03, uv_scale=0.35))
    # Corner dark brick quoins & rescue-red top fascia collar
    for sx in (-1.48, 1.48):
        for sz in (-1.48, 1.48):
            objs.append(make_ubox(f"FW_Quoin_{sx:.2f}_{sz:.2f}", (0.28, 6.82, 0.28), uloc=(tx + sx, roof_y + 3.72, tz + sz), mat="Mat_Clinker_DarkBrown", bevel=0.01))
    # Vertical dark hose-drying louver slits on all 4 faces
    for fz_off in (-1.52, 1.52):
        for dx in (-0.62, 0.62):
            objs.append(make_ubox(f"FW_SlitZ_{fz_off:.2f}_{dx:.2f}", (0.34, 4.40, 0.08), uloc=(tx + dx, roof_y + 3.85, tz + fz_off), mat="Mat_WindowDark"))
    for fx_off in (-1.52, 1.52):
        for dz in (-0.62, 0.62):
            objs.append(make_ubox(f"FW_SlitX_{fx_off:.2f}_{dz:.2f}", (0.08, 4.40, 0.34), uloc=(tx + fx_off, roof_y + 3.85, tz + dz), mat="Mat_WindowDark"))
    objs.append(make_ubox("FW_TowRedBand", (3.20, 0.62, 3.20), uloc=(tx, 13.92, tz), mat="Mat_CarBodyRescueRed", bevel=0.015))
    objs.append(make_ubox("FW_TowCap", (3.58, 0.28, 3.58), uloc=(tx, 14.38, tz), mat="Mat_MetalDark", bevel=0.02))
    make_beacon_u(objs, "FW_TowBeacon", (tx, 14.52, tz), mat="Mat_EmissiveRedCross", pole_h=0.22)

    # Vivid Rescue-Red Fire Bay Canopy & "WERKSFEUERWEHR" Band over West truck bays (column-free!)
    objs.append(make_ubox("FW_BayCanopy", (1.68, 0.22, 8.60), uloc=(-11.84, 3.16, -2.00), mat="Mat_CarBodyRescueRed", bevel=0.015))
    objs.append(make_ubox("FW_BayCanSoffit", (1.58, 0.06, 8.40), uloc=(-11.82, 3.03, -2.00), mat="Mat_MetalDark"))
    for lz in (-4.4, -2.0, 0.4):
        objs.append(make_ubox(f"FW_BayLamp_{lz:.1f}", (0.28, 0.05, 1.15), uloc=(-11.85, 2.98, lz), mat="Mat_LampEmissive"))
    for tz_rod in (-5.6, -3.2, -0.8, 1.6):
        objs.append(make_box_between(f"FW_BayTie_{tz_rod:.1f}", u2b(-11.0, 4.10, tz_rod), u2b(-12.52, 3.24, tz_rod), 0.055, 0.055, mat="Mat_Trim_Zinc"))
    # Bold horizontal "WERKSFEUERWEHR" banner across upper West parapet (facing -X!)
    objs.append(make_ubox("FW_BannerW", (0.14, 0.96, 11.40), uloc=(-11.12, 6.22, 0.0), mat="Mat_CarBodyRescueRed", bevel=0.015))
    objs.append(make_ubox("FW_BannerTrimW", (0.16, 0.09, 11.50), uloc=(-11.12, 5.72, 0.0), mat="Mat_ParkingLineWhite"))
    make_block_text_u(objs, "FW_TxtW", "WERKSFEUERWEHR", (-11.20, 6.22, 0.0), face_dir='W', char_h=0.48, depth=0.045, mat="Mat_ParkingLineWhite")
    # Rescue-red parapet accent stripe along South & North walls
    objs.append(make_ubox("FW_BandS", (17.80, 0.44, 0.14), uloc=(-2.00, 6.82, -7.08), mat="Mat_CarBodyRescueRed"))
    objs.append(make_ubox("FW_BandN", (21.80, 0.44, 0.14), uloc=(0.00, 6.82, 7.08), mat="Mat_CarBodyRescueRed"))

    # Rooftop Fire Siren Mast (solid east-center roof!) + twin alarm horns + blue strobe
    sx, sz = 3.6, 1.8
    objs.append(make_cyl("FW_SirenMast", 0.12, 0.085, 4.10, 12, loc=u2b(sx, roof_y + 2.05, sz), mat="Mat_Trim_Zinc"))
    for ang_d in (0, 180):
        a = math.radians(ang_d)
        objs.append(make_cyl(f"FW_Horn_{ang_d}", 0.12, 0.34, 0.48, 14, loc=u2b(sx + math.cos(a) * 0.32, roof_y + 3.72, sz + math.sin(a) * 0.32), rot=(0.0, math.pi * 0.5, a), mat="Mat_QuarantineYellow"))
    make_beacon_u(objs, "FW_BlueBeacon", (sx, roof_y + 4.10, sz), mat="Mat_Hub20_LockerBlue", pole_h=0.08)
    make_hvac_unit_u(objs, "FW_Hvac", (-1.0, roof_y, 2.6), size=(2.8, 1.25, 1.9))

    # Column-free cantilevered hoods over S, E, N D_EXT doors
    make_cantilever_hood_u(objs, "FW_HoodS", (4.0, -7.0), 'S', width=3.0, proj=1.25, y_top=3.05, deck_mat="Mat_CarBodyRescueRed", trim_mat="Mat_ParkingLineWhite")
    make_cantilever_hood_u(objs, "FW_HoodE", (11.0, 4.0), 'E', width=2.8, proj=1.20, y_top=3.05, deck_mat="Mat_CarBodyRescueRed", trim_mat="Mat_ParkingLineWhite")
    make_cantilever_hood_u(objs, "FW_HoodN", (-2.0, 7.0), 'N', width=3.0, proj=1.25, y_top=3.05, deck_mat="Mat_CarBodyRescueRed", trim_mat="Mat_ParkingLineWhite")

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Feuerwehr_RedTruckBays.fbx"), "Feuerwehr_RedTruckBays")


# ===========================================================================
# 12. Landmark_Tank_ManifoldBay.fbx — poi_tank_pumpstation
#     16×10m (X∈[-8,8], Z∈[-5,5]), 1F roofY=3.5m
#     Notch: NE (6..7, 4) empty! North wall (Z=+5.0, X∈[-8,+4]) has ZERO doors!
#     D_EXT: (2,0,'S')(-3,-5), (0,3,'W')(-8,+2), (7,3,'E')(+8,+2)
# ===========================================================================

def build_tank_manifold_bay(out_dir):
    clear_scene()
    objs = []
    roof_y = 3.5

    # Exterior Pump Manifold Bay on door-free North wall (Z = +5.0..+6.9m, X ∈ [-7.2, +3.6])
    objs.append(make_ubox("TM_Pad", (10.80, 0.22, 1.95), uloc=(-1.80, 0.11, 5.95), mat="Mat_BunkerConcrete", bevel=0.025))
    # 3 heavy horizontal manifold header pipes + 4 vertical risers + pump housings
    hdr_specs = [
        ("Stain", 1.15, 0.20, "Mat_Hub20_BrushedStainless", "Mat_QuarantineYellow"),
        ("Blue",  1.68, 0.18, "Mat_Hub20_LockerBlue",       "Mat_Trim_Zinc"),
        ("Rust",  2.18, 0.16, "Mat_ContainerRust",          "Mat_MedicalRed"),
    ]
    for hname, hy, hr, hmat, rmat in hdr_specs:
        make_flanged_pipe_u(objs, f"TM_Hdr_{hname}", (-6.8, hy, 5.85), (3.2, hy, 5.85), hr, flange_step=2.5, mat=hmat, ring_mat=rmat)
    for rx in (-5.6, -2.8, 0.0, 2.6):
        objs.append(make_ubox(f"TM_Pump_{rx:.1f}", (0.76, 0.68, 0.72), uloc=(rx, 0.56, 6.32), mat="Mat_Furn_SteelGrey", bevel=0.02))
        make_flanged_pipe_u(objs, f"TM_Riser_{rx:.1f}", (rx, 0.90, 5.85), (rx, roof_y + 1.05, 5.85), 0.14, flange_step=1.6, mat="Mat_Hub20_BrushedStainless")
        make_valve_wheel_u(objs, f"TM_Val_{rx:.1f}", (rx, 1.42, 6.22), axis='Z', radius=0.16)
    # Protective overhead drip canopy above manifold bay (Y = 2.95m, N wall only!)
    objs.append(make_ubox("TM_Canopy", (11.10, 0.14, 2.15), uloc=(-1.80, 3.05, 6.08), mat="Mat_CorrugatedMetal", bevel=0.015))
    for cx in (-7.0, 3.4):
        objs.append(make_ubox(f"TM_CanPost_{cx:.1f}", (0.16, 2.86, 0.16), uloc=(cx, 1.56, 6.92), mat="Mat_QuarantineYellow"))

    # Twin horizontal rooftop pressure buffer vessels (solid west-center roof!)
    for vz in (-1.9, 1.1):
        objs.append(make_cyl(f"TM_Vessel_{vz:.1f}", 0.88, 0.88, 6.40, 22, loc=u2b(-2.0, roof_y + 1.24, vz), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_Hub20_MedEnamelWhite"))
        for ex in (-5.20, 1.20):
            objs.append(make_cyl(f"TM_VCap_{vz:.1f}_{ex:.1f}", 0.88, 0.45, 0.34, 18, loc=u2b(ex, roof_y + 1.24, vz), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_Furn_SteelGrey"))
        for sx in (-4.2, -2.0, 0.2):
            objs.append(make_ubox(f"TM_Sad_{vz:.1f}_{sx:.1f}", (0.34, 0.65, 1.48), uloc=(sx, roof_y + 0.325, vz), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"TM_VBand_{vz:.1f}", 0.90, 0.90, 0.28, 22, loc=u2b(-2.0, roof_y + 1.24, vz), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_QuarantineYellow"))

    # Roof pipe-bridge tie-in gantry frame rising toward tank farm (+Z)
    for gx in (-4.2, 0.2):
        objs.append(make_ubox(f"TM_RackLeg_{gx:.1f}", (0.18, 2.60, 0.18), uloc=(gx, roof_y + 1.30, 3.85), mat="Mat_MetalDark"))
    objs.append(make_ubox("TM_RackBeam", (4.80, 0.20, 0.22), uloc=(-2.0, roof_y + 2.52, 3.85), mat="Mat_QuarantineYellow"))
    for px, pmat in ((-3.4, "Mat_Hub20_BrushedStainless"), (-2.0, "Mat_Hub20_LockerBlue"), (-0.6, "Mat_Trim_Zinc")):
        make_flanged_pipe_u(objs, f"TM_BridgeOut_{px:.1f}", (px, roof_y + 2.82, 1.2), (px, roof_y + 2.82, 5.4), 0.18, flange_step=2.0, mat=pmat)
    make_beacon_u(objs, "TM_Beacon", (0.2, roof_y + 2.62, 3.85), mat="Mat_AmberEmissive", pole_h=0.14)

    # Column-free cantilevered hoods over S, W, E D_EXT doors
    make_cantilever_hood_u(objs, "TM_HoodS", (-3.0, -5.0), 'S', width=2.8, proj=1.20, y_top=3.00)
    make_cantilever_hood_u(objs, "TM_HoodW", (-8.0, 2.0), 'W', width=2.6, proj=1.15, y_top=3.00)
    make_cantilever_hood_u(objs, "TM_HoodE", (8.0, 2.0), 'E', width=2.6, proj=1.15, y_top=3.00)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Tank_ManifoldBay.fbx"), "Tank_ManifoldBay")


# ===========================================================================
# 13. Landmark_Werkstor_SecurityCanopy.fbx — poi_werkstor_sued
#     16×10m (X∈[-8,8], Z∈[-5,5]), 1F roofY=3.5m
#     Notch: SE (6..7, 0..1) empty!
#     D_EXT: (1,0,'S')(-5,-5), (0,3,'W')(-8,+2), (7,3,'E')(+8,+2)
# ===========================================================================

def build_werkstor_security_canopy(out_dir):
    clear_scene()
    objs = []
    roof_y = 3.5

    # Wide industrial gate canopy projecting South (Z = -5.0..-9.2m, X ∈ [-8.2, +4.4], underside Y = 3.44m >= 3.4m!)
    objs.append(make_ubox("WS_CanRoof", (12.60, 0.24, 4.30), uloc=(-1.90, 3.60, -7.05), mat="Mat_Roof_BitumenFlat", bevel=0.02))
    objs.append(make_ubox("WS_CanFascia", (12.76, 0.42, 4.44), uloc=(-1.90, 3.64, -7.05), mat="Mat_MetalDark", bevel=0.015))
    # Yellow-black chevron hazard clearance band along South lip
    objs.append(make_ubox("WS_CanYel", (12.82, 0.18, 0.12), uloc=(-1.90, 3.48, -9.24), mat="Mat_QuarantineYellow"))
    for kx in (-7.2, -5.2, -3.2, -1.2, 0.8, 2.8):
        objs.append(make_ubox(f"WS_Chev_{kx:.1f}", (0.85, 0.19, 0.14), uloc=(kx, 3.48, -9.25), mat="Mat_MetalDark"))
    # Recessed underside floodlights
    for lx in (-6.2, -1.9, 2.4):
        objs.append(make_ubox(f"WS_Lamp_{lx:.1f}", (1.35, 0.05, 0.34), uloc=(lx, 3.45, -7.20), mat="Mat_LampEmissive"))
    # Outer slim corner steel columns ONLY at X=-7.95 & X=+4.05, Z=-8.85 (3.0m clear of D_EXT at X=-5.0!)
    for cx in (-7.95, 4.05):
        make_h_column_u(objs, f"WS_Col_{cx:.2f}", cx, -8.85, 3.46, y_base=0.0, w=0.26, mat="Mat_MetalDark", base_mat="Mat_Concrete", plinth_h=0.42)
        objs.append(make_ubox(f"WS_ColYel_{cx:.2f}", (0.31, 0.72, 0.31), uloc=(cx, 0.78, -8.85), mat="Mat_QuarantineYellow"))

    # Illuminated Rooftop Lightbox Sign "WERKSTOR SÜD" mounted along canopy front edge (Y=3.86..5.04m!)
    objs.append(make_ubox("WS_BoxFrame", (8.80, 1.18, 0.42), uloc=(-1.90, 4.44, -8.88), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_ubox("WS_BoxGlowS", (8.52, 0.94, 0.08), uloc=(-1.90, 4.44, -9.08), mat="Mat_LampEmissive"))
    make_block_text_u(objs, "WS_TxtS", "WERKSTOR SÜD", (-1.90, 4.44, -9.12), face_dir='S', char_h=0.56, depth=0.045, mat="Mat_MetalDark")
    objs.append(make_ubox("WS_BoxGlowN", (8.52, 0.94, 0.08), uloc=(-1.90, 4.44, -8.68), mat="Mat_LampEmissive"))
    make_block_text_u(objs, "WS_TxtN", "WERKSTOR", (-1.90, 4.44, -8.64), face_dir='N', char_h=0.56, depth=0.045, mat="Mat_MetalDark")

    # 4 corner CCTV security cameras pointing outward from canopy corners
    for cx, cz, yaw in ((-8.15, -9.20, -0.45), (4.25, -9.20, 0.45), (-8.15, -5.20, -1.2), (4.25, -5.20, 1.2)):
        objs.append(make_box_between(f"WS_CamArm_{cx:.2f}_{cz:.2f}", u2b(cx, 3.45, cz), u2b(cx, 3.22, cz - 0.16), 0.04, 0.04, mat="Mat_MetalDark"))
        objs.append(make_ubox(f"WS_CamBody_{cx:.2f}_{cz:.2f}", (0.14, 0.12, 0.34), uloc=(cx, 3.18, cz - 0.22), urot=(0.25, yaw, 0.0), mat="Mat_Hub20_MedEnamelWhite", bevel=0.01))

    # Rooftop comms dish, amber strobe & small HVAC unit (solid roof)
    make_hvac_unit_u(objs, "WS_Hvac", (-1.2, roof_y, 1.2), size=(2.6, 1.10, 1.7))
    objs.append(make_cyl("WS_Mast", 0.06, 0.04, 2.45, 8, loc=u2b(3.2, roof_y + 1.22, 1.8), mat="Mat_Trim_Zinc"))
    make_beacon_u(objs, "WS_Beacon", (3.2, roof_y + 2.45, 1.8), mat="Mat_AmberEmissive", pole_h=0.04)

    # Column-free cantilevered hoods over W & E D_EXT doors
    make_cantilever_hood_u(objs, "WS_HoodW", (-8.0, 2.0), 'W', width=2.8, proj=1.18, y_top=3.02)
    make_cantilever_hood_u(objs, "WS_HoodE", (8.0, 2.0), 'E', width=2.8, proj=1.18, y_top=3.02)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Werkstor_SecurityCanopy.fbx"), "Werkstor_SecurityCanopy")


# ===========================================================================
# 14. Landmark_Kuehlwerk_CoolingFans.fbx — poi_kuehlwerk_no
#     16×12m (X∈[-8,8], Z∈[-6,6]), 1F roofY=3.5m
#     Notch: SE (6..7, 0..1) empty!
#     D_EXT: (1,0,'S')(-5,-6), (7,4,'E')(+8,+3), (2,5,'N')(-3,+6)
# ===========================================================================

def build_kuehlwerk_cooling_fans(out_dir):
    clear_scene()
    objs = []
    roof_y = 3.5

    # Two huge industrial cooling-tower fan diffuser shrouds (Ø 4.6m / r=2.30m) at Y=3.5..7.5m!
    fan_xs = (-3.10, 2.90)
    fan_z = 1.15
    for fi, fx in enumerate(fan_xs):
        # Square plenum base (5.1 × 1.35 × 5.1m) with angled louver intake blinds on all 4 sides
        objs.append(make_ubox(f"KW_Plenum_{fi}", (5.10, 1.35, 5.10), uloc=(fx, roof_y + 0.675, fan_z), mat="Mat_Concrete", bevel=0.04))
        objs.append(make_ubox(f"KW_PlenTrim_{fi}", (5.26, 0.16, 5.26), uloc=(fx, roof_y + 1.32, fan_z), mat="Mat_MetalDark", bevel=0.015))
        for side in ('S', 'N', 'W', 'E'):
            for li in range(4):
                ly = roof_y + 0.30 + li * 0.24
                if side in ('S', 'N'):
                    sz = fan_z + (-2.58 if side == 'S' else 2.58)
                    objs.append(make_ubox(f"KW_Louv_{fi}_{side}_{li}", (3.90, 0.10, 0.12), uloc=(fx, ly, sz), urot=(0.45 if side == 'S' else -0.45, 0.0, 0.0), mat="Mat_CorrugatedMetal"))
                else:
                    sx = fx + (-2.58 if side == 'W' else 2.58)
                    objs.append(make_ubox(f"KW_Louv_{fi}_{side}_{li}", (0.12, 0.10, 3.90), uloc=(sx, ly, fan_z), urot=(0.0, 0.0, -0.45 if side == 'W' else 0.45), mat="Mat_CorrugatedMetal"))
        # Hyperbolic flared fan shroud ring (Ø 4.6m outer, Y = 4.85..7.45m!)
        shroud_prof = [
            (2.12, roof_y + 1.35), (2.30, roof_y + 1.35),
            (2.04, roof_y + 2.25), (1.98, roof_y + 2.85),
            (2.26, roof_y + 3.95), (2.30, roof_y + 3.95),
            (2.16, roof_y + 3.95), (1.84, roof_y + 2.85),
            (1.92, roof_y + 2.25),
        ]
        objs.append(make_profile_ring_u(f"KW_Shroud_{fi}", shroud_prof, u_cx=fx, u_cz=fan_z, segments=32, mat="Mat_Hub20_CabinetGrey", uv_scale=0.20))
        # Upper yellow safety collar + steel fan-mouth cross-guard grid
        objs.append(make_hollow_ring_u(f"KW_Collar_{fi}", 2.22, 2.34, 0.24, roof_y + 3.74, u_cx=fx, u_cz=fan_z, segments=32, mat="Mat_QuarantineYellow"))
        objs.append(make_ubox(f"KW_GridA_{fi}", (4.42, 0.08, 0.08), uloc=(fx, roof_y + 3.90, fan_z), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"KW_GridB_{fi}", (0.08, 0.08, 4.42), uloc=(fx, roof_y + 3.90, fan_z), mat="Mat_MetalDark"))
        # 6-blade axial fan rotor inside shroud!
        objs.append(make_cyl(f"KW_Hub_{fi}", 0.42, 0.36, 0.42, 16, loc=u2b(fx, roof_y + 2.42, fan_z), mat="Mat_QuarantineYellow"))
        for bi in range(6):
            ba = math.radians(bi * 60 + fi * 24)
            bx = fx + math.cos(ba) * 1.12
            bz = fan_z + math.sin(ba) * 1.12
            objs.append(make_ubox(f"KW_Blade_{fi}_{bi}", (1.58, 0.055, 0.44), uloc=(bx, roof_y + 2.44, bz), urot=(0.30, -ba, 0.0), mat="Mat_MetalDark", bevel=0.008))

    # Steel maintenance catwalk connecting both cooling plenums + handrails
    objs.append(make_ubox("KW_Catwalk", (0.98, 0.10, 2.40), uloc=(-0.10, roof_y + 1.32, fan_z), mat="Mat_MetalDark"))
    make_railing_u(objs, "KW_CatRailS", (-5.6, roof_y + 1.38, fan_z - 2.52), (5.4, roof_y + 1.38, fan_z - 2.52), height=0.92, post_step=2.75)
    make_railing_u(objs, "KW_CatRailN", (-5.6, roof_y + 1.38, fan_z + 2.52), (5.4, roof_y + 1.38, fan_z + 2.52), height=0.92, post_step=2.75)

    # Side-wall louver blinds on door-free West wall segment & NE wall segment
    for li in range(5):
        ly = 1.65 + li * 0.28
        objs.append(make_ubox(f"KW_WallLouvW_{li}", (0.10, 0.11, 2.80), uloc=(-8.08, ly, -2.10), urot=(0.0, 0.0, -0.45), mat="Mat_CorrugatedMetal"))
    objs.append(make_ubox("KW_WallLouvFrameW", (0.14, 1.55, 2.98), uloc=(-8.05, 2.22, -2.10), mat="Mat_MetalDark", bevel=0.01))

    # Vertical caged roof access ladder on solid West wall (Z=-4.4 -> clear of all D_EXT!)
    make_caged_ladder_u(objs, "KW_RoofLad", (-8.28, 0.03, -4.40), (-8.28, roof_y + 1.10, -4.40), out_dir='W', cage_start_y=2.2)
    make_beacon_u(objs, "KW_Beacon", (2.90, roof_y + 3.98, fan_z + 2.26), mat="Mat_AmberEmissive", pole_h=0.14)

    # Column-free cantilevered hoods over S, E, N D_EXT doors
    make_cantilever_hood_u(objs, "KW_HoodS", (-5.0, -6.0), 'S', width=2.8, proj=1.18, y_top=3.02)
    make_cantilever_hood_u(objs, "KW_HoodE", (8.0, 3.0), 'E', width=2.6, proj=1.15, y_top=3.02)
    make_cantilever_hood_u(objs, "KW_HoodN", (-3.0, 6.0), 'N', width=2.8, proj=1.18, y_top=3.02)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Kuehlwerk_CoolingFans.fbx"), "Kuehlwerk_CoolingFans")


# ===========================================================================
# Round-trip Verification + True BVH D_EXT Raycast & Clearance Audits
# ===========================================================================

def build_scene_bvh_and_bounds():
    """Imports currently loaded meshes into a single BVHTree (in Blender coords) + computes Unity bounds."""
    verts = []
    polys = []
    mat_names = set()
    has_uv = True
    ux_min = uy_min = uz_min = float('inf')
    ux_max = uy_max = uz_max = float('-inf')

    for obj in bpy.context.scene.objects:
        if obj.type != 'MESH':
            continue
        mesh = obj.data
        if not mesh.uv_layers:
            has_uv = False
        for slot in obj.material_slots:
            if slot.material:
                mat_names.add(slot.material.name)
        base = len(verts)
        mw = obj.matrix_world
        for v in mesh.vertices:
            bv = mw @ v.co
            verts.append(bv)
            # Invert u2b: bx=-ux, by=-uz, bz=+uy
            ux, uy, uz = -bv.x, bv.z, -bv.y
            if ux < ux_min: ux_min = ux
            if ux > ux_max: ux_max = ux
            if uy < uy_min: uy_min = uy
            if uy > uy_max: uy_max = uy
            if uz < uz_min: uz_min = uz
            if uz > uz_max: uz_max = uz
        for p in mesh.polygons:
            polys.append([base + i for i in p.vertices])

    bvh = BVHTree.FromPolygons(verts, polys, all_triangles=False) if polys else None
    bounds_u = (ux_min, ux_max, uy_min, uy_max, uz_min, uz_max)
    return bvh, bounds_u, len(verts), len(polys), sorted(mat_names), has_uv


def run_audits(out_dir: str):
    print("\n=== S06 ROUND-TRIP FBX + BVH CLEARANCE AUDIT ===")
    failures = []
    results = []
    for fname in EXPECTED_FBXS:
        fpath = os.path.join(out_dir, fname)
        if not os.path.isfile(fpath):
            failures.append(f"MISSING FBX: {fname}")
            continue
        fsize = os.path.getsize(fpath)
        clear_scene()
        bpy.ops.import_scene.fbx(filepath=fpath)
        bvh, (x0, x1, y0, y1, z0, z1), n_verts, n_polys, mats, has_uv = build_scene_bvh_and_bounds()
        if not has_uv:
            failures.append(f"{fname}: missing UVMap!")
        bad_mats = [m for m in mats if m not in MAT_COLORS]
        if bad_mats:
            failures.append(f"{fname}: unknown materials {bad_mats}")

        d_ext_hits = 0
        extra_note = ""

        # Check HERO D_EXT 5x5 ray fan out to 2.6m (Y=0.25..2.15m, lateral ±0.65m)
        if fname in HERO_SPECS:
            spec = HERO_SPECS[fname]
            ox = -spec["gw"] * spec["cs"] * 0.5
            oz = -spec["gd"] * spec["cs"] * 0.5
            cs = spec["cs"]
            for (gx, gz, side) in spec["d_ext"]:
                if side == 'S':
                    wx, wz = ox + (gx + 0.5) * cs, oz + gz * cs
                    ray_dir_u = Vector((0, 0, -1))
                    lat_u = Vector((1, 0, 0))
                elif side == 'N':
                    wx, wz = ox + (gx + 0.5) * cs, oz + (gz + 1) * cs
                    ray_dir_u = Vector((0, 0, 1))
                    lat_u = Vector((1, 0, 0))
                elif side == 'W':
                    wx, wz = ox + gx * cs, oz + (gz + 0.5) * cs
                    ray_dir_u = Vector((-1, 0, 0))
                    lat_u = Vector((0, 0, 1))
                else:
                    wx, wz = ox + (gx + 1) * cs, oz + (gz + 0.5) * cs
                    ray_dir_u = Vector((1, 0, 0))
                    lat_u = Vector((0, 0, 1))
                d_b = Vector(u2b(ray_dir_u.x, ray_dir_u.y, ray_dir_u.z)).normalized()
                for ly in (0.25, 0.72, 1.20, 1.68, 2.15):
                    for ll in (-0.65, -0.32, 0.0, 0.32, 0.65):
                        start_u = Vector((wx, ly, wz)) + lat_u * ll - ray_dir_u * 0.15
                        hit = bvh.ray_cast(Vector(u2b(start_u.x, start_u.y, start_u.z)), d_b, 2.75)
                        if hit[0] is not None:
                            d_ext_hits += 1
                            failures.append(f"{fname}: D_EXT ({gx},{gz},{side}) hit at ly={ly:.2f}, ll={ll:.2f}, dist={hit[3]:.2f}m")
            if spec["min_y_inside"] is not None:
                if y0 < spec["min_y_inside"]:
                    failures.append(f"{fname}: min Unity Y={y0:.3f} < {spec['min_y_inside']} (F2 intrusion risk!)")
                extra_note += f" minY={y0:.2f}"

        # Sector kit passage clearance checks
        if fname == "Landmark_S06_DekonArch.fbx":
            # Verify 0 triangles intersect X∈[-1.58,+1.58], Y∈[0.0,2.58], Z∈[-2.0,+2.0] via ray grid
            hits = 0
            for rx in (-1.45, -0.95, -0.45, 0.0, 0.45, 0.95, 1.45):
                for ry in (0.20, 0.80, 1.40, 2.00, 2.52):
                    h = bvh.ray_cast(Vector(u2b(rx, ry, -2.5)), Vector(u2b(0, 0, 1)), 5.0)
                    if h[0] is not None:
                        hits += 1
            if hits > 0:
                failures.append(f"{fname}: Dekon passage BLOCKED ({hits} rays hit inside X∈[-1.58,1.58], Y∈[0,2.58])!")
            extra_note += f" dekonHits={hits}"

        if fname == "Landmark_S06_PipeBridge_12m.fbx":
            # Verify clear lane X∈[-1.55,+1.55], Y∈[0.2,5.55] across Z∈[-6.0,+6.0]
            hits = 0
            for rx in (-1.45, -0.75, 0.0, 0.75, 1.45):
                for ry in (0.3, 2.0, 4.0, 5.50):
                    h = bvh.ray_cast(Vector(u2b(rx, ry, -6.2)), Vector(u2b(0, 0, 1)), 12.4)
                    if h[0] is not None:
                        hits += 1
            if hits > 0:
                failures.append(f"{fname}: PipeBridge underside BLOCKED ({hits} rays hit below Y=5.50m)!")
            extra_note += f" underHits={hits}"

        if fname == "Landmark_S06_B54GantrySign.fbx":
            # Verify 4-lane clearance X∈[-7.7,+7.7], Y∈[0.3,5.95] across Z
            hits = 0
            for rx in (-7.5, -5.0, -2.5, 0.0, 2.5, 5.0, 7.5):
                for ry in (0.5, 3.0, 5.95):
                    h = bvh.ray_cast(Vector(u2b(rx, ry, -3.0)), Vector(u2b(0, 0, 1)), 6.0)
                    if h[0] is not None:
                        hits += 1
            if hits > 0:
                failures.append(f"{fname}: B54Gantry lane BLOCKED ({hits} rays hit below Y=5.95m)!")
            extra_note += f" laneHits={hits}"

        if fname == "Landmark_S06_TankerWreck.fbx":
            if y0 < -0.05 or y1 > 4.20 or (z1 - z0) < 11.5 or (z1 - z0) > 13.5 or (x1 - x0) > 4.2:
                failures.append(f"{fname}: unexpected bounds X={x1-x0:.2f}, Y=[{y0:.2f}..{y1:.2f}], Z={z1-z0:.2f}!")
            extra_note += " wreckBounds=OK"

        if fname.startswith("Landmark_S06_") and (y0 < -0.05 or y0 > 0.05):
            failures.append(f"{fname}: ground pivot Y0={y0:.3f} not seated at Y=0.0!")

        rec = {
            "file": fname,
            "kb": round(fsize / 1024.0, 1),
            "verts": n_verts,
            "polys": n_polys,
            "mats": len(mats),
            "uv": has_uv,
            "size_u": (round(x1 - x0, 2), round(y1 - y0, 2), round(z1 - z0, 2)),
            "bounds_y": (round(y0, 2), round(y1, 2)),
            "d_ext_hits": d_ext_hits,
        }
        results.append(rec)
        print(
            f"[AUDIT] {fname:38s} | {rec['kb']:7.1f} KB | v={n_verts:5d} p={n_polys:5d} m={len(mats):2d} | "
            f"U-size=({x1-x0:5.2f} x {y1-y0:5.2f} x {z1-z0:5.2f}) | Y=[{y0:5.2f}..{y1:5.2f}] | "
            f"D_EXT_hits={d_ext_hits}{extra_note}"
        )

    print(f"=== AUDIT COMPLETE: {len(results)}/14 checked, {len(failures)} failure(s) ===")
    for f in failures:
        print(f"  [FAIL] {f}")
    if failures:
        sys.exit(1)


def main():
    argv = sys.argv
    default_dir = os.path.join("Assets", "_Project", "Art", "Models", "Architecture", "Landmarks")
    out_dir = argv[argv.index("--") + 1] if "--" in argv else default_dir
    out_dir = os.path.abspath(out_dir)
    if os.path.basename(out_dir).lower() != "landmarks":
        out_dir = os.path.join(out_dir, "Landmarks")

    verify_materials_on_disk(out_dir)

    build_tank_large_9_5m(out_dir)
    build_silo_med_7m(out_dir)
    build_pipe_bridge_12m(out_dir)
    build_dekon_arch(out_dir)
    build_ibc_pallet_cluster(out_dir)
    build_b54_gantry_sign(out_dir)
    build_tanker_wreck(out_dir)
    build_labor_biohazard_roof_vents(out_dir)
    build_reaktor_pipe_stacks(out_dir)
    build_leitstand_control_glass(out_dir)
    build_feuerwehr_red_truck_bays(out_dir)
    build_tank_manifold_bay(out_dir)
    build_werkstor_security_canopy(out_dir)
    build_kuehlwerk_cooling_fans(out_dir)

    print(f"=== All 14 Sector 06 Chemiepark Kit FBXs built under {out_dir} ===")
    run_audits(out_dir)


if __name__ == "__main__":
    main()
