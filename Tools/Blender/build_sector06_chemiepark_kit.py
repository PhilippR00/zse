"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Sector 06 (Map06_Chemiepark / Chemiepark & B54) Kit
Single-Owner builder exporting exactly 7 outdoor Sector 06 FBX assets (POI overlays superseded by POI V6) to:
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

# Expected 7 single-owner outdoor FBXs (POI overlays superseded by POI V6)
EXPECTED_FBXS = [
    "Landmark_S06_TankLarge_9_5m.fbx",
    "Landmark_S06_SiloMed_7m.fbx",
    "Landmark_S06_PipeBridge_12m.fbx",
    "Landmark_S06_DekonArch.fbx",
    "Landmark_S06_IbcPalletCluster.fbx",
    "Landmark_S06_B54GantrySign.fbx",
    "Landmark_S06_TankerWreck.fbx",
]

# Floorplan specs for exact D_EXT & notch auditing (verified directly against building_*.json)
HERO_SPECS = {}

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

    print(f"=== AUDIT COMPLETE: {len(results)}/7 checked, {len(failures)} failure(s) ===")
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

    print(f"=== All 7 Sector 06 Chemiepark Outdoor Kit FBXs built under {out_dir} ===")
    run_audits(out_dir)


if __name__ == "__main__":
    main()
