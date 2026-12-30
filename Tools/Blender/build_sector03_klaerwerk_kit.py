"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Sector 03 (Map03_Klaerwerk) Kit & Hero Landmarks
Single-Owner builder exporting exactly 5 outdoor Sector 03 FBX assets (POI overlays superseded by POI V6) to:
  Assets/_Project/Art/Models/Architecture/Landmarks/

Coordinate Convention (verified Phase-0 Blender->Unity FBX export):
  axis_forward='-Z', axis_up='Y', bake_space_transform=True
  Unity X = -Blender X   |   Unity Y = +Blender Z   |   Unity Z = -Blender Y
  frontSide:
    S -> Unity -Z -> Blender +Y
    N -> Unity +Z -> Blender -Y
    E -> Unity +X -> Blender -X
    W -> Unity -X -> Blender +X

All building Hero-Landmarks spawn at localPos=(0,0,0), rot=Identity on buildingRoot.
Every POI coordinate below is written through u2b(ux, uy, uz) so wall alignment and
D_EXT clearances are exact against the v4 floorplan JSONs.

Run via:
  blender --background --python Tools/Blender/build_sector03_klaerwerk_kit.py -- Assets/_Project/Art/Models/Architecture/Landmarks
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

FH = 3.5

# Verified existing ZSE material preview colors (names match Assets/_Project/Art/Materials/*.mat + Mat_Water_River)
MAT_COLORS = {
    "Mat_Concrete": (0.56, 0.55, 0.52, 1.0),
    "Mat_BunkerConcrete": (0.44, 0.44, 0.42, 1.0),
    "Mat_PrecastConcrete_Box": (0.62, 0.63, 0.60, 1.0),
    "Mat_CurbGranite": (0.48, 0.48, 0.49, 1.0),
    "Mat_SidewalkConcrete": (0.66, 0.66, 0.63, 1.0),
    "Mat_AsphaltRoad": (0.16, 0.16, 0.17, 1.0),
    "Mat_MetalDark": (0.16, 0.17, 0.19, 1.0),
    "Mat_Trim_Zinc": (0.54, 0.57, 0.60, 1.0),
    "Mat_Trim_WarmWood": (0.46, 0.30, 0.18, 1.0),
    "Mat_WoodWeathered": (0.36, 0.27, 0.19, 1.0),
    "Mat_CorrugatedMetal": (0.38, 0.40, 0.42, 1.0),
    "Mat_ContainerRust": (0.24, 0.35, 0.37, 1.0),
    "Mat_RoofSlate": (0.20, 0.22, 0.26, 1.0),
    "Mat_Roof_BitumenFlat": (0.14, 0.14, 0.15, 1.0),
    "Mat_RoofTiles_Terracotta": (0.60, 0.27, 0.18, 1.0),
    "Mat_RoofTiles_WeatheredBrown": (0.34, 0.24, 0.18, 1.0),
    "Mat_Plaster_OldTownCream": (0.82, 0.77, 0.66, 1.0),
    "Mat_Plaster_WarmSand": (0.76, 0.67, 0.54, 1.0),
    "Mat_QuarantineYellow": (0.86, 0.68, 0.12, 1.0),
    "Mat_AmberEmissive": (1.00, 0.72, 0.25, 1.0),
    "Mat_EmissiveRedCross": (0.90, 0.10, 0.10, 1.0),
    "Mat_MedicalRed": (0.72, 0.12, 0.12, 1.0),
    "Mat_SignQuarantine": (0.84, 0.66, 0.14, 1.0),
    "Mat_WindowDark": (0.06, 0.08, 0.11, 1.0),
    "Mat_WindowGlass_Clear": (0.68, 0.78, 0.84, 0.36),
    "Mat_Sandbag": (0.58, 0.52, 0.40, 1.0),
    "Mat_Water_River": (0.11, 0.16, 0.15, 1.0),
}


def u2b(ux: float, uy: float, uz: float):
    """Converts Unity building-local (X=East, Y=Up, Z=North) to Blender (X, Y, Z)."""
    return (-ux, -uz, uy)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_material(name: str):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            color = MAT_COLORS.get(name, (0.5, 0.5, 0.5, 1.0))
            bsdf.inputs["Base Color"].default_value = color
            if name == "Mat_Water_River":
                bsdf.inputs["Roughness"].default_value = 0.22
                bsdf.inputs["Metallic"].default_value = 0.08
            elif name == "Mat_WindowGlass_Clear":
                bsdf.inputs["Roughness"].default_value = 0.12
                bsdf.inputs["Alpha"].default_value = 0.36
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


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete", bevel=0.0, uv_scale=0.35):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=bevel,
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
    """Creates a beveled box specified directly in Unity building-local coordinates."""
    sx, sy, sz = usize
    rx, ry, rz = urot
    return make_box(name, (sx, sz, sy), loc=u2b(*uloc), rot=(rx, rz, ry), mat=mat, bevel=bevel, uv_scale=uv_scale)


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
            offset=bevel,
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


def make_box_between(name, p1, p2, width, thickness, mat="Mat_MetalDark", bevel=0.0, uv_scale=0.35):
    """Creates a beveled rectangular strut accurately connecting Blender points p1 -> p2."""
    v1, v2 = Vector(p1), Vector(p2)
    diff = v2 - v1
    length = diff.length
    if length < 1e-4:
        return make_box(name, (width, thickness, 0.05), loc=tuple(v1), mat=mat, bevel=bevel, uv_scale=uv_scale)
    mid = (v1 + v2) * 0.5
    quat = diff.normalized().to_track_quat('Z', 'Y')
    obj = make_box(name, (width, thickness, length), loc=tuple(mid), rot=quat.to_euler('XYZ'), mat=mat, bevel=bevel, uv_scale=uv_scale)
    return obj


def make_cyl_between(name, p1, p2, radius, segments=12, mat="Mat_Trim_Zinc", uv_scale=0.35):
    """Creates a cylinder accurately connecting Blender points p1 -> p2."""
    v1, v2 = Vector(p1), Vector(p2)
    diff = v2 - v1
    length = diff.length
    mid = (v1 + v2) * 0.5
    quat = diff.normalized().to_track_quat('Z', 'Y')
    return make_cyl(name, radius, radius, max(length, 0.01), segments=segments, loc=tuple(mid), rot=quat.to_euler('XYZ'), mat=mat, uv_scale=uv_scale)


def make_hollow_ring(name, r_inner, r_outer, z_bot, z_top, segments=32, loc=(0, 0, 0), mat="Mat_Concrete", uv_scale=0.25):
    """Creates a watertight hollow cylindrical concrete/steel ring."""
    bm = bmesh.new()
    bot_out, bot_in, top_out, top_in = [], [], [], []
    for i in range(segments):
        ang = (2.0 * math.pi * i) / segments
        ca, sa = math.cos(ang), math.sin(ang)
        bot_out.append(bm.verts.new((ca * r_outer, sa * r_outer, z_bot)))
        bot_in.append(bm.verts.new((ca * r_inner, sa * r_inner, z_bot)))
        top_out.append(bm.verts.new((ca * r_outer, sa * r_outer, z_top)))
        top_in.append(bm.verts.new((ca * r_inner, sa * r_inner, z_top)))
    for i in range(segments):
        j = (i + 1) % segments
        bm.faces.new((bot_out[i], bot_out[j], top_out[j], top_out[i]))  # outer wall
        bm.faces.new((bot_in[j], bot_in[i], top_in[i], top_in[j]))      # inner wall
        bm.faces.new((top_out[i], top_out[j], top_in[j], top_in[i]))    # top cap
        bm.faces.new((bot_in[i], bot_in[j], bot_out[j], bot_out[i]))    # bottom cap
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_gable_prism(name, width_x, depth_y, ridge_h, loc=(0, 0, 0), ridge_along_y=True, mat="Mat_RoofTiles_WeatheredBrown", uv_scale=0.40):
    bm = bmesh.new()
    hx, hy = width_x * 0.5, depth_y * 0.5
    if ridge_along_y:
        v0 = bm.verts.new((-hx, -hy, 0.0))
        v1 = bm.verts.new((hx, -hy, 0.0))
        v2 = bm.verts.new((hx, hy, 0.0))
        v3 = bm.verts.new((-hx, hy, 0.0))
        v4 = bm.verts.new((0.0, -hy, ridge_h))
        v5 = bm.verts.new((0.0, hy, ridge_h))
        bm.faces.new((v0, v3, v2, v1))
        bm.faces.new((v0, v1, v4))
        bm.faces.new((v2, v3, v5))
        bm.faces.new((v0, v4, v5, v3))
        bm.faces.new((v1, v2, v5, v4))
    else:
        v0 = bm.verts.new((-hx, -hy, 0.0))
        v1 = bm.verts.new((hx, -hy, 0.0))
        v2 = bm.verts.new((hx, hy, 0.0))
        v3 = bm.verts.new((-hx, hy, 0.0))
        v4 = bm.verts.new((-hx, 0.0, ridge_h))
        v5 = bm.verts.new((hx, 0.0, ridge_h))
        bm.faces.new((v0, v3, v2, v1))
        bm.faces.new((v0, v4, v3))
        bm.faces.new((v1, v2, v5))
        bm.faces.new((v0, v1, v5, v4))
        bm.faces.new((v3, v4, v5, v2))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_sign_box(name, size, loc=(0, 0, 0), face_axis='+Y', mat="Mat_SignQuarantine"):
    """Creates a thin framed sign plaque whose front face has exact [0..1] planar UVs."""
    sx, sy, sz = size
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uv_layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        n = face.normal
        for loop in face.loops:
            co = loop.vert.co
            if face_axis == '+Y' and n.y > 0.5:
                u = 0.5 - (co.x / max(sx, 1e-4))
                v = 0.5 + (co.z / max(sz, 1e-4))
                loop[uv_layer].uv = (u, v)
            elif face_axis == '-Y' and n.y < -0.5:
                u = 0.5 + (co.x / max(sx, 1e-4))
                v = 0.5 + (co.z / max(sz, 1e-4))
                loop[uv_layer].uv = (u, v)
            elif face_axis == '+X' and n.x > 0.5:
                u = 0.5 + (co.y / max(sy, 1e-4))
                v = 0.5 + (co.z / max(sz, 1e-4))
                loop[uv_layer].uv = (u, v)
            elif face_axis == '-X' and n.x < -0.5:
                u = 0.5 - (co.y / max(sy, 1e-4))
                v = 0.5 + (co.z / max(sz, 1e-4))
                loop[uv_layer].uv = (u, v)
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


def make_h_column(objs, prefix, bloc_xy, height, z_base=0.0, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.22):
    x, y = bloc_xy
    objs.append(make_box(f"{prefix}_Plinth", (w + 0.18, w + 0.18, 0.14), loc=(x, y, z_base + 0.07), mat=base_mat, bevel=0.015))
    objs.append(make_box(f"{prefix}_BasePlate", (w + 0.09, w + 0.09, 0.028), loc=(x, y, z_base + 0.154), mat=mat, bevel=0.005))
    ch = max(0.2, height - 0.17)
    cz = z_base + 0.17 + ch * 0.5
    objs.append(make_box(f"{prefix}_Web", (w * 0.72, 0.034, ch), loc=(x, y, cz), mat=mat, bevel=0.004))
    objs.append(make_box(f"{prefix}_FlangeL", (0.036, w, ch), loc=(x - w * 0.38, y, cz), mat=mat, bevel=0.005))
    objs.append(make_box(f"{prefix}_FlangeR", (0.036, w, ch), loc=(x + w * 0.38, y, cz), mat=mat, bevel=0.005))
    objs.append(make_box(f"{prefix}_Cap", (w + 0.09, w + 0.09, 0.036), loc=(x, y, z_base + height - 0.018), mat=mat, bevel=0.006))


def make_valve_wheel(objs, prefix, center_b, axis='Y', radius=0.22, mat="Mat_MedicalRed"):
    """Creates a recognizable spoked industrial shutoff valve handwheel."""
    rot = (math.pi * 0.5, 0.0, 0.0) if axis == 'Y' else ((0.0, math.pi * 0.5, 0.0) if axis == 'X' else (0.0, 0.0, 0.0))
    objs.append(make_cyl(f"{prefix}_Stem", 0.028, 0.028, 0.24, 8, loc=center_b, rot=rot, mat="Mat_MetalDark"))
    # Outer wheel approximated by 8 crisp segments around center
    cx, cy, cz = center_b
    for i in range(8):
        a0 = (2.0 * math.pi * i) / 8.0
        a1 = (2.0 * math.pi * (i + 1)) / 8.0
        if axis == 'Y':
            p1 = (cx + math.cos(a0) * radius, cy + 0.11, cz + math.sin(a0) * radius)
            p2 = (cx + math.cos(a1) * radius, cy + 0.11, cz + math.sin(a1) * radius)
        elif axis == 'X':
            p1 = (cx + 0.11, cy + math.cos(a0) * radius, cz + math.sin(a0) * radius)
            p2 = (cx + 0.11, cy + math.cos(a1) * radius, cz + math.sin(a1) * radius)
        else:
            p1 = (cx + math.cos(a0) * radius, cy + math.sin(a0) * radius, cz + 0.11)
            p2 = (cx + math.cos(a1) * radius, cy + math.sin(a1) * radius, cz + 0.11)
        objs.append(make_cyl_between(f"{prefix}_Rim_{i}", p1, p2, 0.022, segments=6, mat=mat))
    for i in range(4):
        ang = (math.pi * i) / 2.0
        if axis == 'Y':
            p1 = (cx, cy + 0.11, cz)
            p2 = (cx + math.cos(ang) * radius, cy + 0.11, cz + math.sin(ang) * radius)
        elif axis == 'X':
            p1 = (cx + 0.11, cy, cz)
            p2 = (cx + 0.11, cy + math.cos(ang) * radius, cz + math.sin(ang) * radius)
        else:
            p1 = (cx, cy, cz + 0.11)
            p2 = (cx + math.cos(ang) * radius, cy + math.sin(ang) * radius, cz + 0.11)
        objs.append(make_cyl_between(f"{prefix}_Spoke_{i}", p1, p2, 0.016, segments=6, mat=mat))


def make_railing_segment(objs, prefix, p1_b, p2_b, z_deck, height=1.12, post_step=2.5, mat="Mat_Trim_Zinc"):
    """Builds industrial steel railing with posts, top rail, mid rail, and kickplate."""
    v1 = Vector((p1_b[0], p1_b[1], z_deck))
    v2 = Vector((p2_b[0], p2_b[1], z_deck))
    length = (v2 - v1).length
    if length < 0.25:
        return
    objs.append(make_box_between(f"{prefix}_Top", v1 + Vector((0, 0, height)), v2 + Vector((0, 0, height)), 0.055, 0.055, mat=mat))
    objs.append(make_box_between(f"{prefix}_Mid", v1 + Vector((0, 0, height * 0.52)), v2 + Vector((0, 0, height * 0.52)), 0.038, 0.038, mat=mat))
    objs.append(make_box_between(f"{prefix}_Kick", v1 + Vector((0, 0, 0.09)), v2 + Vector((0, 0, 0.09)), 0.032, 0.14, mat="Mat_MetalDark"))
    n_spans = max(1, int(round(length / post_step)))
    for i in range(n_spans + 1):
        t = i / n_spans
        px = v1.x + (v2.x - v1.x) * t
        py = v1.y + (v2.y - v1.y) * t
        objs.append(make_box(f"{prefix}_Post_{i}", (0.055, 0.055, height), loc=(px, py, z_deck + height * 0.5), mat="Mat_MetalDark", bevel=0.005))


def export_fbx(objs, out_path: str):
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=out_path,
        use_selection=True,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=True,
        object_types={'MESH'},
        mesh_smooth_type='FACE',
        axis_forward='-Z',
        axis_up='Y',
        path_mode='AUTO',
    )
    print(f"[S03 FBX] Exported {os.path.basename(out_path)} ({len(objs)} meshes)")


# ---------------------------------------------------------------------------
# 1. Landmark_S03_ClarifierRound_29m.fbx — Circular 29m Concrete Clarifier Basin
#    r=14.5m, foundation=-1.8m, rim h=1.25m, walkway + railing, water z=0.55m,
#    central inlet drum, diametral 28.4m x 1.6m steel Räumerbrücke
# ---------------------------------------------------------------------------

def build_clarifier_round_29m(out_dir):
    clear_scene()
    objs = []
    segs = 36
    # Outer basin concrete wall (0.65m thick, foundation down to -1.80m, rim top +1.25m)
    objs.append(make_hollow_ring("Clarifier_Wall", 13.85, 14.50, -1.80, 1.25, segments=segs, mat="Mat_Concrete", uv_scale=0.22))
    # Beveled concrete coping rim & overflow weir ring
    objs.append(make_hollow_ring("Clarifier_Coping", 13.78, 14.62, 1.20, 1.32, segments=segs, mat="Mat_CurbGranite", uv_scale=0.28))
    objs.append(make_hollow_ring("Clarifier_WeirLip", 13.48, 13.85, 0.45, 0.80, segments=segs, mat="Mat_Trim_Zinc", uv_scale=0.35))
    # Submerged basin floor + depressed dark river/clarifier water surface (z=0.55m)
    objs.append(make_cyl("Clarifier_Floor", 14.20, 14.20, 0.30, segs, loc=(0, 0, -0.45), mat="Mat_BunkerConcrete", uv_scale=0.20))
    objs.append(make_cyl("Clarifier_Water", 13.90, 13.90, 0.04, segs, loc=(0, 0, 0.55), mat="Mat_Water_River", uv_scale=0.12))

    # Walkable cantilevered perimeter maintenance walkway (r=14.48..15.10m) + radial brackets
    objs.append(make_hollow_ring("Clarifier_Walkway", 14.42, 15.12, 1.12, 1.26, segments=segs, mat="Mat_SidewalkConcrete", uv_scale=0.32))
    for i in range(18):
        ang = (2.0 * math.pi * i) / 18.0
        bx, by = math.cos(ang) * 14.78, math.sin(ang) * 14.78
        objs.append(make_box(f"Clarifier_Corbel_{i}", (0.68, 0.24, 0.55), loc=(bx, by, 0.88), rot=(0.0, 0.28, ang), mat="Mat_Concrete", bevel=0.015))
    # Perimeter steel safety railing around outer edge (r=15.02m, z=1.26..2.38m)
    r_rail = 15.02
    for i in range(segs):
        a0 = (2.0 * math.pi * i) / segs
        a1 = (2.0 * math.pi * (i + 1)) / segs
        p1 = (math.cos(a0) * r_rail, math.sin(a0) * r_rail, 1.26)
        p2 = (math.cos(a1) * r_rail, math.sin(a1) * r_rail, 1.26)
        objs.append(make_box_between(f"Clarifier_RailTop_{i}", (p1[0], p1[1], 2.38), (p2[0], p2[1], 2.38), 0.055, 0.055, mat="Mat_Trim_Zinc"))
        objs.append(make_box_between(f"Clarifier_RailMid_{i}", (p1[0], p1[1], 1.84), (p2[0], p2[1], 1.84), 0.036, 0.036, mat="Mat_Trim_Zinc"))
        objs.append(make_box_between(f"Clarifier_Toe_{i}", (p1[0], p1[1], 1.35), (p2[0], p2[1], 1.35), 0.030, 0.14, mat="Mat_MetalDark"))
        if i % 2 == 0:
            objs.append(make_box(f"Clarifier_RailPost_{i}", (0.055, 0.055, 1.12), loc=(p1[0], p1[1], 1.82), mat="Mat_MetalDark", bevel=0.005))

    # Central concrete pier, inlet cylinder baffle & central collector turret
    objs.append(make_cyl("Clarifier_CenterPier", 1.72, 1.55, 2.05, 20, loc=(0, 0, 0.56), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_hollow_ring("Clarifier_InletDrum", 2.48, 2.66, 0.08, 1.08, segments=24, mat="Mat_Trim_Zinc", uv_scale=0.35))
    for i in range(4):
        ang = i * math.pi * 0.5
        objs.append(make_box_between(
            f"Clarifier_DrumStrut_{i}",
            (math.cos(ang) * 1.55, math.sin(ang) * 1.55, 1.00),
            (math.cos(ang) * 2.55, math.sin(ang) * 2.55, 1.00),
            0.12, 0.12, mat="Mat_MetalDark"
        ))
    objs.append(make_cyl("Clarifier_CenterCap", 1.82, 1.82, 0.22, 20, loc=(0, 0, 1.62), mat="Mat_CurbGranite", bevel=0.02))
    objs.append(make_cyl("Clarifier_SlipRing", 0.62, 0.54, 1.10, 16, loc=(0, 0, 2.26), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_cyl("Clarifier_SlipCap", 0.68, 0.68, 0.12, 16, loc=(0, 0, 2.84), mat="Mat_QuarantineYellow", bevel=0.01))

    # Diametral steel Räumerbrücke (scraper bridge: 28.4m long x 1.6m wide along Blender X)
    objs.append(make_box("Bridge_Deck", (28.40, 1.56, 0.12), loc=(0, 0, 1.58), mat="Mat_MetalDark", bevel=0.012, uv_scale=0.55))
    for sy in (-0.80, 0.80):
        objs.append(make_box(f"Bridge_Girder_{sy:.2f}", (28.50, 0.14, 0.36), loc=(0, sy, 1.46), mat="Mat_Trim_Zinc", bevel=0.010))
        objs.append(make_box(f"Bridge_TopFlange_{sy:.2f}", (28.50, 0.22, 0.05), loc=(0, sy, 1.65), mat="Mat_MetalDark", bevel=0.005))
        make_railing_segment(objs, f"Bridge_Rail_{sy:.2f}", (-14.1, sy), (14.1, sy), z_deck=1.64, height=1.12, post_step=2.35, mat="Mat_Trim_Zinc")
    for rx in range(-12, 13, 3):
        objs.append(make_box(f"Bridge_CrossRib_{rx}", (0.12, 1.64, 0.18), loc=(float(rx), 0.0, 1.38), mat="Mat_MetalDark", bevel=0.006))

    # Submerged scraper truss drop-arms descending from bridge into dark water
    for side in (-1.0, 1.0):
        for ax in (4.0, 8.2, 12.0):
            objs.append(make_cyl_between(f"Scraper_Drop_{side:.0f}_{ax:.0f}", (side * ax, 0.45 * side, 1.42), (side * ax, 0.45 * side, 0.22), 0.055, 8, mat="Mat_MetalDark"))
            objs.append(make_box_between(f"Scraper_Diag_{side:.0f}_{ax:.0f}", (side * ax, 0.45 * side, 1.42), (side * (ax - 1.4), 0.45 * side, 0.62), 0.05, 0.05, mat="Mat_Trim_Zinc"))
        objs.append(make_box(f"Scraper_BladeArm_{side:.0f}", (11.2, 0.10, 0.22), loc=(side * 7.5, 0.45 * side, 0.48), rot=(0.0, 0.0, side * 0.06), mat="Mat_ContainerRust"))

    # Drive carriage bogie boxes riding the rim rail at x=±14.0m + motor gearbox cabinet + amber beacon
    for side in (-1.0, 1.0):
        bx = side * 14.02
        objs.append(make_box(f"Drive_Bogie_{side:.0f}", (0.78, 2.15, 0.42), loc=(bx, 0.0, 1.56), mat="Mat_MetalDark", bevel=0.015))
        objs.append(make_box(f"Drive_Hazard_{side:.0f}", (0.82, 2.18, 0.10), loc=(bx, 0.0, 1.72), mat="Mat_QuarantineYellow", bevel=0.006))
        for wy in (-0.82, 0.82):
            objs.append(make_cyl(f"Drive_Wheel_{side:.0f}_{wy:.2f}", 0.24, 0.24, 0.14, 14, loc=(bx, wy, 1.42), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_Trim_Zinc"))
    # Main motor gearbox + control box on +X end of bridge
    objs.append(make_box("Drive_Cabinet", (0.72, 1.05, 1.24), loc=(13.65, 0.28, 2.38), mat="Mat_Trim_Zinc", bevel=0.02))
    objs.append(make_cyl("Drive_Motor", 0.24, 0.24, 0.68, 12, loc=(13.65, -0.52, 2.02), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_ContainerRust"))
    objs.append(make_box("Drive_BeaconBase", (0.20, 0.20, 0.18), loc=(13.65, 0.28, 3.08), mat="Mat_MetalDark", bevel=0.008))
    objs.append(make_cyl("Drive_Beacon", 0.11, 0.11, 0.24, 10, loc=(13.65, 0.28, 3.26), mat="Mat_AmberEmissive", bevel=0.01))
    export_fbx(objs, os.path.join(out_dir, "Landmark_S03_ClarifierRound_29m.fbx"))


# ---------------------------------------------------------------------------
# 2. Landmark_S03_ClarifierRect_26x13m.fbx — Rectangular 26x13m Aeration Basin
#    26m (X) x 13m (Y), foundation=-1.8m, rim h=1.25m, longitudinal divider,
#    water z=0.58m, cross steel catwalk + railings, aeration pipes & control box
# ---------------------------------------------------------------------------

def build_clarifier_rect_26x13m(out_dir):
    clear_scene()
    objs = []
    # Concrete outer basin walls (0.60m thick, z=-1.80..1.25m)
    wall_h = 3.05
    wall_cz = -1.80 + wall_h * 0.5
    objs.append(make_box("Rect_WallN", (26.0, 0.60, wall_h), loc=(0.0, -6.20, wall_cz), mat="Mat_Concrete", bevel=0.025, uv_scale=0.22))
    objs.append(make_box("Rect_WallS", (26.0, 0.60, wall_h), loc=(0.0, 6.20, wall_cz), mat="Mat_Concrete", bevel=0.025, uv_scale=0.22))
    objs.append(make_box("Rect_WallW", (0.60, 11.80, wall_h), loc=(12.70, 0.0, wall_cz), mat="Mat_Concrete", bevel=0.025, uv_scale=0.22))
    objs.append(make_box("Rect_WallE", (0.60, 11.80, wall_h), loc=(-12.70, 0.0, wall_cz), mat="Mat_Concrete", bevel=0.025, uv_scale=0.22))
    # Coping caps around rim
    objs.append(make_box("Rect_CopingN", (26.20, 0.78, 0.14), loc=(0.0, -6.20, 1.30), mat="Mat_CurbGranite", bevel=0.018))
    objs.append(make_box("Rect_CopingS", (26.20, 0.78, 0.14), loc=(0.0, 6.20, 1.30), mat="Mat_CurbGranite", bevel=0.018))
    objs.append(make_box("Rect_CopingW", (0.78, 11.68, 0.14), loc=(12.70, 0.0, 1.30), mat="Mat_CurbGranite", bevel=0.018))
    objs.append(make_box("Rect_CopingE", (0.78, 11.68, 0.14), loc=(-12.70, 0.0, 1.30), mat="Mat_CurbGranite", bevel=0.018))

    # Central longitudinal concrete divider wall splitting basin into two aeration chambers
    objs.append(make_box("Rect_Divider", (24.80, 0.50, 1.70), loc=(0.0, 0.0, 0.40), mat="Mat_Concrete", bevel=0.02, uv_scale=0.25))
    objs.append(make_box("Rect_DividerCap", (24.80, 0.64, 0.12), loc=(0.0, 0.0, 1.30), mat="Mat_CurbGranite", bevel=0.015))

    # Basin floor + dual dark water surfaces (z=0.58m, Mat_Water_River)
    objs.append(make_box("Rect_Floor", (25.20, 12.20, 0.30), loc=(0.0, 0.0, -0.45), mat="Mat_BunkerConcrete", uv_scale=0.20))
    objs.append(make_box("Rect_WaterN", (24.84, 5.66, 0.04), loc=(0.0, -3.08, 0.58), mat="Mat_Water_River", uv_scale=0.14))
    objs.append(make_box("Rect_WaterS", (24.84, 5.66, 0.04), loc=(0.0, 3.08, 0.58), mat="Mat_Water_River", uv_scale=0.14))

    # Outer perimeter steel safety railings
    make_railing_segment(objs, "Rect_RailN", (-12.8, -6.44), (12.8, -6.44), z_deck=1.36, height=1.08, post_step=2.56, mat="Mat_Trim_Zinc")
    make_railing_segment(objs, "Rect_RailS", (-12.8, 6.44), (12.8, 6.44), z_deck=1.36, height=1.08, post_step=2.56, mat="Mat_Trim_Zinc")
    make_railing_segment(objs, "Rect_RailW", (12.92, -6.44), (12.92, 6.44), z_deck=1.36, height=1.08, post_step=2.58, mat="Mat_Trim_Zinc")
    make_railing_segment(objs, "Rect_RailE", (-12.92, -6.44), (-12.92, 6.44), z_deck=1.36, height=1.08, post_step=2.58, mat="Mat_Trim_Zinc")

    # Walkable cross steel catwalk spanning width at x=0 (13.4m x 2.0m, deck z=1.46m)
    objs.append(make_box("Rect_CatwalkDeck", (2.00, 13.40, 0.12), loc=(0.0, 0.0, 1.46), mat="Mat_MetalDark", bevel=0.012, uv_scale=0.55))
    for sx in (-0.98, 0.98):
        objs.append(make_box(f"Rect_CatwalkBeam_{sx:.2f}", (0.14, 13.44, 0.30), loc=(sx, 0.0, 1.36), mat="Mat_Trim_Zinc", bevel=0.008))
        make_railing_segment(objs, f"Rect_CatwalkRail_{sx:.2f}", (sx, -6.30), (sx, 6.30), z_deck=1.52, height=1.10, post_step=2.52, mat="Mat_Trim_Zinc")
    # Access step landings onto rim
    for sy in (-6.50, 6.50):
        objs.append(make_box(f"Rect_CatwalkHazard_{sy:.2f}", (2.04, 0.16, 0.08), loc=(0.0, sy, 1.50), mat="Mat_QuarantineYellow", bevel=0.005))

    # Aeration air header pipes along central divider wall + drop pipes dipping into both water chambers
    for py, pmat in ((-0.26, "Mat_Trim_Zinc"), (0.26, "Mat_ContainerRust")):
        objs.append(make_cyl(f"Rect_AirHeader_{py:.2f}", 0.15, 0.15, 24.4, 12, loc=(0.0, py, 1.72), rot=(0.0, math.pi * 0.5, 0.0), mat=pmat))
        for fx in (-10.0, -6.0, -2.0, 2.0, 6.0, 10.0):
            objs.append(make_cyl(f"Rect_HeaderFlange_{py:.2f}_{fx:.0f}", 0.20, 0.20, 0.06, 12, loc=(fx, py, 1.72), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_MetalDark"))
            objs.append(make_box(f"Rect_HeaderBracket_{py:.2f}_{fx:.0f}", (0.10, 0.28, 0.36), loc=(fx, py, 1.50), mat="Mat_MetalDark"))
    # Vertical aeration drop manifolds entering the water
    for ix, ax in enumerate((-9.6, -6.4, -3.2, 3.2, 6.4, 9.6)):
        for side in (-1.0, 1.0):
            objs.append(make_cyl_between(f"Rect_AirBranch_{ix}_{side:.0f}", (ax, side * 0.26, 1.72), (ax, side * 1.45, 1.72), 0.075, 10, mat="Mat_Trim_Zinc"))
            objs.append(make_cyl_between(f"Rect_AirDrop_{ix}_{side:.0f}", (ax, side * 1.45, 1.72), (ax, side * 1.45, 0.35), 0.068, 10, mat="Mat_Trim_Zinc"))
            if ix % 2 == 0:
                make_valve_wheel(objs, f"Rect_Valve_{ix}_{side:.0f}", (ax, side * 0.72, 1.92), axis='Z', radius=0.17, mat="Mat_MedicalRed" if side > 0 else "Mat_QuarantineYellow")

    # Electrical blower control cabinet on cross-catwalk center + amber beacon
    objs.append(make_box("Rect_CtrlBase", (0.72, 0.52, 0.22), loc=(0.56, 0.0, 1.62), mat="Mat_Concrete", bevel=0.01))
    objs.append(make_box("Rect_CtrlBox", (0.64, 0.44, 1.28), loc=(0.56, 0.0, 2.36), mat="Mat_PrecastConcrete_Box", bevel=0.016))
    objs.append(make_box("Rect_CtrlHood", (0.72, 0.54, 0.08), loc=(0.56, 0.0, 3.04), mat="Mat_MetalDark", bevel=0.008))
    objs.append(make_cyl("Rect_CtrlBeacon", 0.09, 0.09, 0.20, 8, loc=(0.56, 0.0, 3.18), mat="Mat_AmberEmissive"))
    objs.append(make_sign_box("Rect_CtrlSign", (0.04, 0.34, 0.28), loc=(0.23, 0.0, 2.66), face_axis='-X', mat="Mat_SignQuarantine"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_S03_ClarifierRect_26x13m.fbx"))


# ---------------------------------------------------------------------------
# 3. Landmark_S03_Bridge_Schleuse.fbx — 54.0m (Unity +Z) x 9.5m (Unity X)
#    Reinforced concrete road bridge with sluice gate portal & vertical shutters
#    Pivot (0,0,0) in bridge center at road surface top (Blender Z=0)
# ---------------------------------------------------------------------------

def build_bridge_schleuse(out_dir):
    clear_scene()
    objs = []
    # Asphalt carriageway (6.8m wide x 54.0m long, top surface EXACTLY at z=0.0)
    objs.append(make_box("BrS_Asphalt", (6.80, 54.00, 0.12), loc=(0.0, 0.0, -0.06), mat="Mat_AsphaltRoad", uv_scale=0.18))
    # Structural concrete box-girder deck under carriageway & sidewalks
    objs.append(make_box("BrS_DeckSlab", (9.50, 54.00, 0.85), loc=(0.0, 0.0, -0.54), mat="Mat_Concrete", bevel=0.03, uv_scale=0.20))
    for gx in (-3.25, 0.0, 3.25):
        objs.append(make_box(f"BrS_Girder_{gx:.2f}", (0.68, 53.20, 0.56), loc=(gx, 0.0, -1.22), mat="Mat_Concrete", bevel=0.02))
    for dy in range(-22, 23, 5):
        objs.append(make_box(f"BrS_Diaphragm_{dy}", (8.60, 0.36, 0.42), loc=(0.0, float(dy), -1.16), mat="Mat_Concrete"))

    # Twin raised sidewalks (1.25m wide each), granite curbs, concrete parapets & tubular steel railings
    for sx in (-1.0, 1.0):
        objs.append(make_box(f"BrS_Curb_{sx:.0f}", (0.18, 54.00, 0.22), loc=(sx * 3.49, 0.0, 0.06), mat="Mat_CurbGranite", bevel=0.015))
        objs.append(make_box(f"BrS_Sidewalk_{sx:.0f}", (1.18, 54.00, 0.16), loc=(sx * 4.08, 0.0, 0.08), mat="Mat_SidewalkConcrete", uv_scale=0.30))
        objs.append(make_box(f"BrS_Parapet_{sx:.0f}", (0.34, 54.00, 0.64), loc=(sx * 4.58, 0.0, 0.48), mat="Mat_Concrete", bevel=0.02))
        objs.append(make_box(f"BrS_ParapetCap_{sx:.0f}", (0.42, 54.06, 0.09), loc=(sx * 4.58, 0.0, 0.82), mat="Mat_CurbGranite", bevel=0.012))
        # Steel guardrail on top of parapet (leave gap around portal columns at y in [-1.8, +1.8])
        make_railing_segment(objs, f"BrS_RailA_{sx:.0f}", (sx * 4.58, -26.8), (sx * 4.58, -1.9), z_deck=0.86, height=0.56, post_step=2.8, mat="Mat_MetalDark")
        make_railing_segment(objs, f"BrS_RailB_{sx:.0f}", (sx * 4.58, 1.9), (sx * 4.58, 26.8), z_deck=0.86, height=0.56, post_step=2.8, mat="Mat_MetalDark")

    # Massive end abutments (y=±26.2m) & angled riverbank wing-walls down to z=-4.8m (zero float!)
    for sy in (-1.0, 1.0):
        objs.append(make_box(f"BrS_Abutment_{sy:.0f}", (10.30, 2.00, 4.92), loc=(0.0, sy * 26.0, -2.38), mat="Mat_BunkerConcrete", bevel=0.04, uv_scale=0.18))
        objs.append(make_box(f"BrS_AbutCap_{sy:.0f}", (10.60, 2.24, 0.22), loc=(0.0, sy * 26.0, -0.04), mat="Mat_CurbGranite", bevel=0.02))
        for wx in (-1.0, 1.0):
            objs.append(make_box(f"BrS_WingWall_{sy:.0f}_{wx:.0f}", (0.55, 3.60, 4.40), loc=(wx * 5.25, sy * 25.4, -2.18), rot=(0.0, 0.0, sy * wx * -0.22), mat="Mat_Concrete", bevel=0.03))
            objs.append(make_box(f"BrS_Bollard_{sy:.0f}_{wx:.0f}", (0.48, 0.48, 1.15), loc=(wx * 4.58, sy * 26.6, 0.72), mat="Mat_CurbGranite", bevel=0.025))
            objs.append(make_box(f"BrS_HazardBand_{sy:.0f}_{wx:.0f}", (0.52, 0.52, 0.16), loc=(wx * 4.58, sy * 26.6, 1.08), mat="Mat_QuarantineYellow", bevel=0.01))

    # 2 massive river piers at y=±10.5m descending down to z=-6.50m with cutwater noses
    for py in (-10.50, 10.50):
        objs.append(make_box(f"BrS_Pier_{py:.1f}", (9.60, 2.20, 5.20), loc=(0.0, py, -3.90), mat="Mat_BunkerConcrete", bevel=0.04, uv_scale=0.18))
        objs.append(make_box(f"BrS_PierCap_{py:.1f}", (10.10, 2.72, 0.34), loc=(0.0, py, -1.32), mat="Mat_CurbGranite", bevel=0.025))
        for nx in (-1.0, 1.0):
            objs.append(make_cyl(f"BrS_Cutwater_{py:.1f}_{nx:.0f}", 1.15, 0.92, 5.18, 6, loc=(nx * 4.85, py, -3.90), mat="Mat_BunkerConcrete", bevel=0.03))

    # Central steel sluice-gate portal gantry straddling roadway (clear opening x=-4.1..+4.1, height z=5.45m!)
    for sx in (-1.0, 1.0):
        px = sx * 4.48
        for py in (-1.45, 1.45):
            objs.append(make_box(f"Portal_Col_{sx:.0f}_{py:.2f}", (0.36, 0.36, 6.45), loc=(px, py, 3.22), mat="Mat_MetalDark", bevel=0.015))
            objs.append(make_box(f"Portal_ColBase_{sx:.0f}_{py:.2f}", (0.58, 0.58, 0.92), loc=(px, py, 0.46), mat="Mat_Concrete", bevel=0.02))
        objs.append(make_box_between(f"Portal_BraceA_{sx:.0f}", (px, -1.45, 2.4), (px, 1.45, 4.4), 0.14, 0.14, mat="Mat_Trim_Zinc"))
        objs.append(make_box_between(f"Portal_BraceB_{sx:.0f}", (px, 1.45, 2.4), (px, -1.45, 4.4), 0.14, 0.14, mat="Mat_Trim_Zinc"))
    # Overhead truss girder & maintenance catwalk spanning across roadway
    for py in (-1.45, 1.45):
        objs.append(make_box(f"Portal_BeamBot_{py:.2f}", (9.65, 0.34, 0.34), loc=(0.0, py, 5.48), mat="Mat_MetalDark", bevel=0.014))
        objs.append(make_box(f"Portal_BeamTop_{py:.2f}", (9.65, 0.34, 0.34), loc=(0.0, py, 6.46), mat="Mat_MetalDark", bevel=0.014))
        for xi in range(-4, 5):
            x0 = xi * 1.05
            objs.append(make_box(f"Portal_WebV_{py:.2f}_{xi}", (0.12, 0.16, 0.98), loc=(x0, py, 5.97), mat="Mat_Trim_Zinc"))
            if xi < 4:
                objs.append(make_box_between(f"Portal_WebD_{py:.2f}_{xi}", (x0, py, 5.52), (x0 + 1.05, py, 6.42), 0.10, 0.10, mat="Mat_Trim_Zinc"))
    objs.append(make_box("Portal_Catwalk", (9.80, 3.00, 0.12), loc=(0.0, 0.0, 6.58), mat="Mat_MetalDark", bevel=0.01))
    make_railing_segment(objs, "Portal_RailN", (-4.8, -1.45), (4.8, -1.45), z_deck=6.64, height=0.98, post_step=2.4, mat="Mat_Trim_Zinc")
    make_railing_segment(objs, "Portal_RailS", (-4.8, 1.45), (4.8, 1.45), z_deck=6.64, height=0.98, post_step=2.4, mat="Mat_Trim_Zinc")

    # Quarantine portal fascia plaques & warning lamps facing both bridge approaches (±Y)
    for sy, ax in ((-1.0, '-Y'), (1.0, '+Y')):
        objs.append(make_box(f"Portal_SignBack_{sy:.0f}", (3.24, 0.12, 0.88), loc=(0.0, sy * 1.66, 5.97), mat="Mat_MetalDark", bevel=0.015))
        objs.append(make_sign_box(f"Portal_Sign_{sy:.0f}", (3.08, 0.06, 0.72), loc=(0.0, sy * 1.74, 5.97), face_axis=ax, mat="Mat_SignQuarantine"))
        objs.append(make_box(f"Portal_ClearanceBar_{sy:.0f}", (7.20, 0.14, 0.18), loc=(0.0, sy * 1.62, 5.26), mat="Mat_QuarantineYellow", bevel=0.008))
        for lx in (-2.25, 2.25):
            objs.append(make_box(f"Portal_LampBox_{sy:.0f}_{lx:.1f}", (0.34, 0.22, 0.34), loc=(lx, sy * 1.68, 5.97), mat="Mat_MetalDark", bevel=0.01))
            objs.append(make_box(f"Portal_LampGlow_{sy:.0f}_{lx:.1f}", (0.22, 0.10, 0.22), loc=(lx, sy * 1.78, 5.97), mat="Mat_AmberEmissive"))

    # Vertical steel sluice-gate shutters (Schleusenschütze, z=-4.55..0.0) along upstream face (x=+4.92)
    # Framed by vertical steel guide towers & continuous steel hoist support beam between twin river piers
    gate_x = 4.92
    objs.append(make_box("Sluice_SupportBeam", (0.64, 19.20, 0.24), loc=(gate_x + 0.02, 0.0, 0.90), mat="Mat_MetalDark", bevel=0.012))
    for gy in (-9.20, -3.10, 3.10, 9.20):
        objs.append(make_box(f"Sluice_Guide_{gy:.1f}", (0.34, 0.34, 6.20), loc=(gate_x, gy, -1.52), mat="Mat_MetalDark", bevel=0.014))
        objs.append(make_cyl(f"Sluice_Screw_{gy:.1f}", 0.06, 0.06, 6.00, 8, loc=(gate_x + 0.06, gy, -0.50), mat="Mat_Trim_Zinc"))
    # 3 heavy ribbed steel shutter plates spanning across the main river channel (y=-9.0..+9.0, z=-4.55..0.0)
    for gi, cy in enumerate((-6.15, 0.0, 6.15)):
        gw = 5.88
        objs.append(make_box(f"Sluice_Gate_{gi}", (0.22, gw, 4.55), loc=(gate_x, cy, -2.275), mat="Mat_ContainerRust", bevel=0.015, uv_scale=0.30))
        objs.append(make_box(f"Sluice_GateTopHazard_{gi}", (0.28, gw, 0.24), loc=(gate_x, cy, -0.14), mat="Mat_QuarantineYellow", bevel=0.008))
        for rz in (-0.95, -1.95, -2.95, -3.95):
            objs.append(make_box(f"Sluice_Rib_{gi}_{rz:.2f}", (0.34, gw, 0.14), loc=(gate_x + 0.06, cy, rz), mat="Mat_MetalDark", bevel=0.006))
        # Hoist winch motor house seated on overhead edge beam above center shutter
        objs.append(make_box(f"Sluice_Winch_{gi}", (0.58, 0.92, 0.62), loc=(gate_x + 0.04, cy, 1.32), mat="Mat_Trim_Zinc", bevel=0.015))
        objs.append(make_cyl(f"Sluice_HoistRod_{gi}", 0.055, 0.055, 1.12, 8, loc=(gate_x + 0.04, cy, 0.42), mat="Mat_MetalDark"))

    # Twin overhead winch motors on top of central portal deck
    for wx in (-2.6, 2.6):
        objs.append(make_box(f"Portal_WinchHouse_{wx:.1f}", (1.15, 1.25, 0.92), loc=(wx, 0.0, 7.10), mat="Mat_Trim_Zinc", bevel=0.02))
        objs.append(make_cyl(f"Portal_WinchBeacon_{wx:.1f}", 0.10, 0.10, 0.22, 8, loc=(wx, 0.0, 7.66), mat="Mat_AmberEmissive"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_S03_Bridge_Schleuse.fbx"))


# ---------------------------------------------------------------------------
# 4. Landmark_S03_Bridge_NordSteg.fbx — 55.0m (Unity +Z) x 4.8m (Unity X)
#    Industrial steel-truss pedestrian & pipe bridge; pivot at center deck (Z=0)
# ---------------------------------------------------------------------------

def build_bridge_nord_steg(out_dir):
    clear_scene()
    objs = []
    half_len = 27.50
    # Gritty concrete/steel walkway deck (3.2m wide x 55.0m long, top surface EXACTLY at z=0.0)
    objs.append(make_box("BrN_Deck", (3.20, 55.00, 0.26), loc=(0.0, 0.0, -0.13), mat="Mat_Concrete", bevel=0.018, uv_scale=0.30))
    for sx in (-1.0, 1.0):
        objs.append(make_box(f"BrN_EdgeBeam_{sx:.0f}", (0.20, 55.00, 0.88), loc=(sx * 1.56, 0.0, -0.44), mat="Mat_MetalDark", bevel=0.012))
        objs.append(make_box(f"BrN_DeckToe_{sx:.0f}", (0.08, 55.00, 0.16), loc=(sx * 1.58, 0.0, 0.08), mat="Mat_QuarantineYellow", bevel=0.006))

    # Transverse under-deck cross-beams & pipe bracket consoles every 2.75m
    for yi in range(-10, 11):
        y = yi * 2.75
        objs.append(make_box(f"BrN_CrossBeam_{yi}", (4.65, 0.16, 0.24), loc=(0.0, y, -0.62), mat="Mat_MetalDark", bevel=0.006))
        for sx in (-1.0, 1.0):
            objs.append(make_box_between(f"BrN_PipeKnee_{yi}_{sx:.0f}", (sx * 1.56, y, -0.68), (sx * 2.15, y, -0.05), 0.09, 0.09, mat="Mat_Trim_Zinc"))

    # Steel truss side railings along both edges (Warren/Pratt industrial truss, h=1.28m)
    bay_len = 2.75
    n_bays = 20
    for sx in (-1.0, 1.0):
        rx = sx * 1.62
        objs.append(make_box(f"BrN_ChordTop_{sx:.0f}", (0.11, 55.00, 0.11), loc=(rx, 0.0, 1.28), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_box(f"BrN_ChordMid_{sx:.0f}", (0.055, 55.00, 0.055), loc=(rx, 0.0, 0.66), mat="Mat_Trim_Zinc"))
        for bi in range(n_bays + 1):
            y0 = -half_len + bi * bay_len
            objs.append(make_box(f"BrN_Post_{sx:.0f}_{bi}", (0.09, 0.09, 1.28), loc=(rx, y0, 0.64), mat="Mat_MetalDark", bevel=0.005))
            if bi < n_bays:
                y1 = y0 + bay_len
                if bi % 2 == 0:
                    objs.append(make_box_between(f"BrN_Diag_{sx:.0f}_{bi}", (rx, y0, 0.06), (rx, y1, 1.26), 0.06, 0.06, mat="Mat_Trim_Zinc"))
                else:
                    objs.append(make_box_between(f"BrN_Diag_{sx:.0f}_{bi}", (rx, y0, 1.26), (rx, y1, 0.06), 0.06, 0.06, mat="Mat_Trim_Zinc"))

    # 2 thick industrial outboard pipes (Ø 0.55m, radius 0.275m -> outer width = 2*(2.05+0.275)=4.65m <= 4.8m!)
    for sx, pmat, band_mat in ((-1.0, "Mat_Trim_Zinc", "Mat_QuarantineYellow"), (1.0, "Mat_MetalDark", "Mat_MedicalRed")):
        px = sx * 2.06
        objs.append(make_cyl(f"BrN_Pipe_{sx:.0f}", 0.275, 0.275, 55.20, 16, loc=(px, 0.0, 0.28), rot=(math.pi * 0.5, 0.0, 0.0), mat=pmat))
        for fi in range(-5, 6):
            fy = fi * 5.0
            objs.append(make_cyl(f"BrN_Flange_{sx:.0f}_{fi}", 0.34, 0.34, 0.08, 16, loc=(px, fy, 0.28), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_MetalDark"))
            if fi % 2 == 0:
                objs.append(make_cyl(f"BrN_Band_{sx:.0f}_{fi}", 0.29, 0.29, 0.28, 16, loc=(px, fy + 0.70, 0.28), rot=(math.pi * 0.5, 0.0, 0.0), mat=band_mat))

    # Concrete end abutments (y=±26.8m) & 2 river piers (y=±10.5m) reaching down to z=-6.50m
    for sy in (-1.0, 1.0):
        objs.append(make_box(f"BrN_Abutment_{sy:.0f}", (5.30, 1.60, 4.90), loc=(0.0, sy * 26.80, -2.38), mat="Mat_BunkerConcrete", bevel=0.035))
        objs.append(make_box(f"BrN_AbutCap_{sy:.0f}", (5.56, 1.84, 0.20), loc=(0.0, sy * 26.80, -0.06), mat="Mat_CurbGranite", bevel=0.02))
        # Overhead end portal arch frame + warning beacons
        objs.append(make_box(f"BrN_ArchL_{sy:.0f}", (0.18, 0.18, 3.15), loc=(-1.62, sy * 25.8, 1.58), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_box(f"BrN_ArchR_{sy:.0f}", (0.18, 0.18, 3.15), loc=(1.62, sy * 25.8, 1.58), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_box(f"BrN_ArchTop_{sy:.0f}", (3.48, 0.22, 0.22), loc=(0.0, sy * 25.8, 3.15), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_box(f"BrN_ArchStripe_{sy:.0f}", (3.44, 0.26, 0.10), loc=(0.0, sy * 25.8, 3.04), mat="Mat_QuarantineYellow"))
        objs.append(make_cyl(f"BrN_ArchBeacon_{sy:.0f}", 0.08, 0.08, 0.18, 8, loc=(0.0, sy * 25.8, 3.35), mat="Mat_AmberEmissive"))

    for py in (-10.50, 10.50):
        objs.append(make_box(f"BrN_Pier_{py:.1f}", (4.80, 1.40, 5.56), loc=(0.0, py, -3.72), mat="Mat_BunkerConcrete", bevel=0.035))
        objs.append(make_box(f"BrN_PierCap_{py:.1f}", (5.20, 1.84, 0.28), loc=(0.0, py, -0.94), mat="Mat_CurbGranite", bevel=0.02))
        for nx in (-1.0, 1.0):
            objs.append(make_cyl(f"BrN_Cutwater_{py:.1f}_{nx:.0f}", 0.72, 0.58, 5.54, 6, loc=(nx * 2.45, py, -3.72), mat="Mat_BunkerConcrete", bevel=0.02))
    export_fbx(objs, os.path.join(out_dir, "Landmark_S03_Bridge_NordSteg.fbx"))


# ---------------------------------------------------------------------------
# 5. Landmark_S03_PipeRack_8m.fbx — Modular 8m Klärwerk Pipe & Valve Rack
# ---------------------------------------------------------------------------

def build_pipe_rack_8m(out_dir):
    clear_scene()
    objs = []
    # 3 concrete plinths & H-frame steel stanchion portals
    for idx, px in enumerate((-3.40, 0.0, 3.40)):
        objs.append(make_box(f"PR_Plinth_{idx}", (0.64, 1.76, 0.44), loc=(px, 0.0, 0.22), mat="Mat_Concrete", bevel=0.025))
        objs.append(make_box(f"PR_PlinthCap_{idx}", (0.70, 1.82, 0.08), loc=(px, 0.0, 0.46), mat="Mat_CurbGranite", bevel=0.01))
        for sy in (-0.70, 0.70):
            make_h_column(objs, f"PR_Col_{idx}_{sy:.1f}", (px, sy), 2.75, z_base=0.46, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.16)
        objs.append(make_box(f"PR_BeamLow_{idx}", (0.18, 1.62, 0.16), loc=(px, 0.0, 1.56), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_box(f"PR_BeamTop_{idx}", (0.18, 1.62, 0.16), loc=(px, 0.0, 2.52), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_box_between(f"PR_CrossBraceA_{idx}", (px, -0.68, 0.68), (px, 0.68, 1.52), 0.06, 0.06, mat="Mat_Trim_Zinc"))
        objs.append(make_box_between(f"PR_CrossBraceB_{idx}", (px, 0.68, 0.68), (px, -0.68, 1.52), 0.06, 0.06, mat="Mat_Trim_Zinc"))

    # Longitudinal upper & lower tie beams for structural rigidity
    for sy in (-0.70, 0.70):
        objs.append(make_box(f"PR_LongTie_{sy:.1f}", (7.00, 0.09, 0.10), loc=(0.0, sy, 2.54), mat="Mat_MetalDark"))

    # 4 full-length 8.2m modular industrial pipes (two tiers) with bolted flanges
    pipe_specs = [
        ("LowA", -0.34, 1.84, 0.18, "Mat_Trim_Zinc"),
        ("LowB", 0.34, 1.84, 0.18, "Mat_ContainerRust"),
        ("TopA", -0.26, 2.86, 0.22, "Mat_Trim_Zinc"),
        ("TopB", 0.40, 2.74, 0.12, "Mat_MetalDark"),
    ]
    for tag, py, pz, r, pmat in pipe_specs:
        objs.append(make_cyl(f"PR_Pipe_{tag}", r, r, 8.20, 14, loc=(0.0, py, pz), rot=(0.0, math.pi * 0.5, 0.0), mat=pmat))
        for fx in (-3.95, -2.0, 0.0, 2.0, 3.95):
            objs.append(make_cyl(f"PR_Flange_{tag}_{fx:.1f}", r + 0.06, r + 0.06, 0.06, 14, loc=(fx, py, pz), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_MetalDark"))
    objs.append(make_cyl("PR_GasBand", 0.132, 0.132, 0.48, 14, loc=(-1.0, 0.40, 2.74), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_QuarantineYellow"))

    # Vertical valve manifold drop pipes + spoked red/yellow shutoff wheels + operator grating pad
    objs.append(make_box("PR_WalkPad", (2.60, 0.96, 0.12), loc=(0.0, 0.98, 0.06), mat="Mat_Concrete", bevel=0.015))
    for vx, vy, vmat in ((-1.70, 0.34, "Mat_MedicalRed"), (0.0, 0.34, "Mat_QuarantineYellow"), (1.70, -0.34, "Mat_MedicalRed")):
        objs.append(make_cyl_between(f"PR_Drop_{vx:.1f}", (vx, vy, 1.84), (vx, 0.72, 1.15), 0.09, 10, mat="Mat_Trim_Zinc"))
        objs.append(make_cyl(f"PR_ValveBody_{vx:.1f}", 0.14, 0.14, 0.24, 10, loc=(vx, 0.72, 1.15), mat="Mat_MetalDark"))
        make_valve_wheel(objs, f"PR_Wheel_{vx:.1f}", (vx, 0.86, 1.15), axis='Y', radius=0.22, mat=vmat)
    # Small pressure gauge box
    objs.append(make_box("PR_GaugeBox", (0.34, 0.20, 0.42), loc=(1.0, 0.76, 1.56), mat="Mat_PrecastConcrete_Box", bevel=0.01))
    export_fbx(objs, os.path.join(out_dir, "Landmark_S03_PipeRack_8m.fbx"))


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else "Assets/_Project/Art/Models/Architecture/Landmarks"
    out_dir = os.path.abspath(out_dir)

    build_clarifier_round_29m(out_dir)
    build_clarifier_rect_26x13m(out_dir)
    build_bridge_schleuse(out_dir)
    build_bridge_nord_steg(out_dir)
    build_pipe_rack_8m(out_dir)
    print(f"=== All 5 Sector 03 Klaerwerk Outdoor Kit FBXs built in {out_dir} ===")


if __name__ == "__main__":
    main()
