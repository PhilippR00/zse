"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Sector 03 (Map03_Klaerwerk) Kit & Hero Landmarks
Single-Owner builder exporting exactly 12 Sector 03 FBX assets to:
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


# ---------------------------------------------------------------------------
# 6. Landmark_Klaerwerk_ControlFacade.fbx — building_klaerwerk_labor
#    20x14m (ox=-10, oz=-7), 2F (roofY=7.0m), industrial_flat, frontSide=W
#    Recessed West bay: x=0, z=2..4 -> ux in [-10.0,-8.0], uz in [-3.0,+3.0]
#    D_EXT Haupteingang at (1,3) W -> u=(-8.0, 0.0) [KEEP uz in [-1.1,+1.1] CLEAR!]
#    D_EXT Chemikalien-Tor at (1,6) N -> u=(-7.0, +7.0)
# ---------------------------------------------------------------------------

def build_klaerwerk_control_facade(out_dir):
    clear_scene()
    objs = []
    # Modern concrete & steel entrance canopy spanning recessed West bay (ux=-10.35..-7.95, uz=-2.95..+2.95, uy=3.12m)
    objs.append(make_ubox("Klw_Step", (2.15, 0.08, 5.20), uloc=(-9.12, 0.04, 0.0), mat="Mat_CurbGranite", bevel=0.012))
    objs.append(make_ubox("Klw_CanopyDeck", (2.46, 0.28, 5.92), uloc=(-9.18, 3.12, 0.0), mat="Mat_Concrete", bevel=0.024))
    objs.append(make_ubox("Klw_CanopyCoping", (2.56, 0.08, 6.02), uloc=(-9.18, 3.30, 0.0), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_ubox("Klw_HazardFascia", (0.12, 0.16, 5.94), uloc=(-10.42, 3.12, 0.0), mat="Mat_QuarantineYellow", bevel=0.008))
    for lz in (-1.4, 1.4):
        objs.append(make_ubox(f"Klw_SoffitLamp_{lz:.1f}", (0.85, 0.05, 0.28), uloc=(-9.25, 2.96, lz), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"Klw_SoffitGlow_{lz:.1f}", (0.72, 0.03, 0.18), uloc=(-9.25, 2.93, lz), mat="Mat_AmberEmissive"))
    # Two H-columns framing wide 4.8m opening clear of Haupteingang (uz=0.0!)
    for cz in (-2.55, 2.55):
        make_h_column(objs, f"Klw_Col_{cz:.2f}", u2b(-10.12, 0.0, cz)[:2], 2.98, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.22)

    # Quarantine sign & twin warning beacons facing West (+X in Blender)
    objs.append(make_ubox("Klw_SignBack", (0.14, 0.86, 2.74), uloc=(-10.36, 3.74, 0.0), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_sign_box("Klw_SignFace", (0.06, 2.56, 0.72), loc=u2b(-10.45, 3.74, 0.0), face_axis='+X', mat="Mat_SignQuarantine"))
    for bz in (-1.75, 1.75):
        objs.append(make_ubox(f"Klw_BeaconBox_{bz:.2f}", (0.28, 0.34, 0.34), uloc=(-10.40, 3.74, bz), mat="Mat_MetalDark", bevel=0.012))
        objs.append(make_ubox(f"Klw_BeaconGlow_{bz:.2f}", (0.14, 0.22, 0.22), uloc=(-10.52, 3.74, bz), mat="Mat_AmberEmissive"))

    # Compact cantilevered hood over Chemikalien-Tor at N (-7.0, +7.0)
    objs.append(make_ubox("Klw_ChemHood", (2.80, 0.16, 1.25), uloc=(-7.0, 2.98, 7.62), mat="Mat_MetalDark", bevel=0.014))
    objs.append(make_ubox("Klw_ChemStripe", (2.84, 0.14, 0.08), uloc=(-7.0, 2.98, 8.26), mat="Mat_QuarantineYellow"))

    # Rooftop ventilation / HVAC plant on flat bitumen roof (uy=7.0m, well inside parapet)
    objs.append(make_ubox("Klw_HvacCurb", (6.80, 0.28, 3.20), uloc=(2.2, 7.14, -1.6), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_ubox("Klw_HvacUnitA", (3.10, 1.52, 2.20), uloc=(0.5, 8.04, -1.6), mat="Mat_Trim_Zinc", bevel=0.03))
    objs.append(make_ubox("Klw_HvacUnitB", (2.40, 1.18, 1.85), uloc=(4.0, 7.87, -1.6), mat="Mat_PrecastConcrete_Box", bevel=0.025))
    for fx in (-0.3, 1.3):
        objs.append(make_cyl(f"Klw_FanRing_{fx:.1f}", 0.56, 0.56, 0.24, 14, loc=u2b(fx, 8.90, -1.6), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_ubox("Klw_Duct", (5.40, 0.56, 0.58), uloc=(1.8, 7.68, 0.55), mat="Mat_Trim_Zinc", bevel=0.015))
    objs.append(make_ubox("Klw_DuctElbow", (0.72, 1.05, 0.72), uloc=(4.4, 7.50, 0.55), mat="Mat_Trim_Zinc", bevel=0.015))
    objs.append(make_ubox("Klw_VentExhaust", (0.48, 0.90, 0.48), uloc=(4.0, 8.90, -1.6), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_ubox("Klw_RoofBox", (1.60, 0.92, 1.25), uloc=(-2.8, 7.46, 3.2), mat="Mat_Concrete", bevel=0.02))

    # Rooftop radio / telemetry lattice mast (uy=7.0 -> 15.8m)
    mx, mz = -5.5, 3.5
    objs.append(make_ubox("Klw_MastBase", (1.80, 0.34, 1.80), uloc=(mx, 7.17, mz), mat="Mat_Concrete", bevel=0.025))
    for cx in (-0.52, 0.52):
        for cz in (-0.52, 0.52):
            objs.append(make_cyl_between(f"Klw_MastLeg_{cx:.1f}_{cz:.1f}", u2b(mx + cx, 7.34, mz + cz), u2b(mx + cx * 0.35, 13.8, mz + cz * 0.35), 0.055, 8, mat="Mat_MetalDark"))
    for li, ly in enumerate((8.6, 10.2, 11.8, 13.4)):
        t = (ly - 7.34) / (13.8 - 7.34)
        hw = 0.52 * (1.0 - 0.65 * t)
        for sign in (-1.0, 1.0):
            objs.append(make_box_between(f"Klw_MastRingX_{li}_{sign:.0f}", u2b(mx - hw, ly, mz + sign * hw), u2b(mx + hw, ly, mz + sign * hw), 0.04, 0.04, mat="Mat_Trim_Zinc"))
            objs.append(make_box_between(f"Klw_MastRingZ_{li}_{sign:.0f}", u2b(mx + sign * hw, ly, mz - hw), u2b(mx + sign * hw, ly, mz + hw), 0.04, 0.04, mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("Klw_MastPole", 0.065, 0.04, 2.25, 8, loc=u2b(mx, 14.85, mz), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("Klw_MastDish", 0.56, 0.50, 0.24, 14, loc=u2b(mx - 0.52, 12.2, mz), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_Plaster_OldTownCream"))
    objs.append(make_cyl("Klw_MastRedBeacon", 0.13, 0.13, 0.26, 10, loc=u2b(mx, 16.05, mz), mat="Mat_EmissiveRedCross"))
    objs.append(make_cyl("Klw_MastAmberBand", 0.20, 0.20, 0.22, 10, loc=u2b(mx, 13.85, mz), mat="Mat_QuarantineYellow"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Klaerwerk_ControlFacade.fbx"))


# ---------------------------------------------------------------------------
# 7. Landmark_Pumpwerk_PipeManifold.fbx — building_pumpwerk_rechen
#    18x12m (ox=-9, oz=-6), 2F (roofY=7.0m), industrial_shed (rises +Z North!),
#    frontSide=W, SW notch: x=0..1, z=0..1 -> ux in [-9,-5], uz in [-6,-2]
#    D_EXT Rohrbucht-Zugang at (2,1) W -> u=(-5.0, -3.0) [KEEP uz in [-4.1,-1.9] CLEAR!]
# ---------------------------------------------------------------------------

def build_pumpwerk_pipe_manifold(out_dir):
    clear_scene()
    objs = []
    # Ground-mounted exterior suction/discharge manifold tucked south of D_EXT (uz in [-5.75,-4.45], clear of uz=-3.0!)
    objs.append(make_ubox("Pump_Pad", (3.60, 0.30, 1.38), uloc=(-7.15, 0.15, -5.05), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_cyl("Pump_Header", 0.31, 0.31, 3.45, 16, loc=u2b(-7.15, 1.28, -5.05), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_Trim_Zinc"))
    for rx, rmat, vmat in ((-8.25, "Mat_ContainerRust", "Mat_MedicalRed"), (-7.15, "Mat_MetalDark", "Mat_QuarantineYellow"), (-6.05, "Mat_Trim_Zinc", "Mat_MedicalRed")):
        objs.append(make_cyl_between(f"Pump_Riser_{rx:.2f}", u2b(rx, 0.30, -5.05), u2b(rx, 1.28, -5.05), 0.19, 12, mat=rmat))
        objs.append(make_cyl(f"Pump_FlangeTop_{rx:.2f}", 0.25, 0.25, 0.07, 12, loc=u2b(rx, 0.92, -5.05), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"Pump_FlangeMid_{rx:.2f}", 0.38, 0.38, 0.07, 14, loc=u2b(rx + 0.38, 1.28, -5.05), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_MetalDark"))
        make_valve_wheel(objs, f"Pump_Valve_{rx:.2f}", u2b(rx, 1.28, -5.42), axis='Y', radius=0.22, mat=vmat)
    # Riser elbow feeding overhead discharge pipe along West wall (stays well above D_EXT at uy=3.45m!)
    objs.append(make_cyl_between("Pump_FeedVert", u2b(-8.55, 1.28, -5.05), u2b(-8.55, 3.45, -5.05), 0.24, 14, mat="Mat_Trim_Zinc"))
    objs.append(make_cyl_between("Pump_FeedCross", u2b(-8.55, 3.45, -5.05), u2b(-8.55, 3.45, -1.90), 0.24, 14, mat="Mat_Trim_Zinc"))
    objs.append(make_cyl_between("Pump_WallMain", u2b(-9.42, 3.45, -1.65), u2b(-9.42, 3.45, 5.45), 0.26, 14, mat="Mat_ContainerRust"))
    for wz in (-1.4, 2.0, 5.2):
        objs.append(make_ubox(f"Pump_WallBracket_{wz:.1f}", (0.68, 0.20, 0.16), uloc=(-9.22, 3.22, wz), mat="Mat_MetalDark", bevel=0.008))
    objs.append(make_cyl_between("Pump_WallDropN", u2b(-9.42, 3.45, 5.25), u2b(-9.42, 0.0, 5.25), 0.22, 12, mat="Mat_MetalDark"))
    objs.append(make_ubox("Pump_DropPlinth", (0.68, 0.26, 0.68), uloc=(-9.42, 0.13, 5.25), mat="Mat_Concrete", bevel=0.015))

    # Cantilevered rain hood over Rohrbucht-Zugang (no columns!)
    objs.append(make_ubox("Pump_DoorHood", (1.50, 0.14, 2.50), uloc=(-5.72, 2.96, -3.0), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_ubox("Pump_DoorStripe", (0.10, 0.18, 2.54), uloc=(-6.46, 2.96, -3.0), mat="Mat_QuarantineYellow"))

    # Steel overhead crane boom (Kran-Auslegerbalken) projecting West above pipe bay (uy=6.25m)
    objs.append(make_ubox("Pump_CraneBeam", (4.85, 0.42, 0.26), uloc=(-7.35, 6.25, -3.0), mat="Mat_QuarantineYellow", bevel=0.012))
    objs.append(make_ubox("Pump_CraneWallPlate", (0.16, 1.40, 0.90), uloc=(-5.04, 5.80, -3.0), mat="Mat_MetalDark", bevel=0.01))
    for sz in (-3.22, -2.78):
        objs.append(make_box_between(f"Pump_CraneBrace_{sz:.2f}", u2b(-5.08, 4.90, sz), u2b(-7.10, 6.14, sz), 0.09, 0.09, mat="Mat_MetalDark"))
    objs.append(make_ubox("Pump_CraneTrolley", (0.58, 0.34, 0.48), uloc=(-8.65, 5.96, -3.0), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_cyl("Pump_CraneCable", 0.03, 0.03, 1.55, 6, loc=u2b(-8.65, 5.08, -3.0), mat="Mat_Trim_Zinc"))
    objs.append(make_ubox("Pump_CraneHookBlock", (0.28, 0.36, 0.22), uloc=(-8.65, 4.28, -3.0), mat="Mat_QuarantineYellow", bevel=0.01))

    # Tall industrial exhaust stack rising solidly out of shed roof (ux=+5.2, uz=+2.8, embedded from uy=7.0 -> 13.8m)
    sx, sz = 5.2, 2.8
    objs.append(make_ubox("Pump_StackCurb", (2.10, 1.40, 2.10), uloc=(sx, 7.65, sz), mat="Mat_Concrete", bevel=0.025))
    objs.append(make_cyl("Pump_StackPipe", 0.58, 0.50, 6.20, 18, loc=u2b(sx, 10.65, sz), mat="Mat_Trim_Zinc"))
    for by in (9.2, 11.2, 12.6):
        objs.append(make_cyl(f"Pump_StackBand_{by:.1f}", 0.60, 0.60, 0.14, 18, loc=u2b(sx, by, sz), mat="Mat_MetalDark"))
    objs.append(make_cyl("Pump_StackWarn", 0.53, 0.52, 0.42, 18, loc=u2b(sx, 13.05, sz), mat="Mat_QuarantineYellow"))
    objs.append(make_cyl("Pump_StackCap", 0.88, 0.16, 0.42, 16, loc=u2b(sx, 14.12, sz), mat="Mat_MetalDark"))
    for gi in range(3):
        ang = gi * (2.0 * math.pi / 3.0)
        p_top = u2b(sx + math.cos(ang) * 0.56, 11.2, sz + math.sin(ang) * 0.56)
        p_bot = u2b(sx + math.cos(ang) * 1.95, 8.15, sz + math.sin(ang) * 1.95)
        objs.append(make_cyl_between(f"Pump_StackGuy_{gi}", p_top, p_bot, 0.032, 6, mat="Mat_MetalDark"))
    # Louvered side vent box on roof
    objs.append(make_ubox("Pump_RoofVent", (2.20, 1.35, 1.65), uloc=(1.6, 8.10, 2.8), mat="Mat_CorrugatedMetal", bevel=0.02))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Pumpwerk_PipeManifold.fbx"))


# ---------------------------------------------------------------------------
# 8. Landmark_Schleuse_ControlBridge.fbx — building_schleusenhaus
#    16x12m (ox=-8, oz=-6), 2F (roofY=7.0m), flat_parapet, frontSide=S
#    SW notch x=0..1, z=0 -> ux in [-8,-4], uz in [-6,-4]
#    D_EXT Südtor Vorplatz at (4,0) S -> u=(+1.0, -6.0) [KEEP ux in [-0.2,+2.2] CLEAR!]
# ---------------------------------------------------------------------------

def build_schleuse_control_bridge(out_dir):
    clear_scene()
    objs = []
    # Clean cantilevered South entrance canopy + traffic-light warning bar (Ampel-Warnbalken)
    objs.append(make_ubox("Schl_Canopy", (3.20, 0.20, 1.72), uloc=(1.0, 3.04, -6.82), mat="Mat_MetalDark", bevel=0.016))
    objs.append(make_ubox("Schl_CanopyStripe", (3.24, 0.14, 0.10), uloc=(1.0, 3.04, -7.68), mat="Mat_QuarantineYellow"))
    for ax in (-0.35, 2.35):
        objs.append(make_box_between(f"Schl_Brace_{ax:.2f}", u2b(ax, 2.28, -6.04), u2b(ax, 2.98, -7.35), 0.08, 0.08, mat="Mat_MetalDark"))
    # Quarantine sign & Ampel warning bar facing South (+Y in Blender)
    objs.append(make_ubox("Schl_SignBack", (2.06, 0.66, 0.12), uloc=(1.0, 3.52, -7.66), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_sign_box("Schl_SignFace", (1.92, 0.06, 0.54), loc=u2b(1.0, 3.52, -7.74), face_axis='+Y', mat="Mat_SignQuarantine"))
    objs.append(make_ubox("Schl_AmpelBar", (1.35, 0.36, 0.24), uloc=(-1.35, 3.45, -6.18), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_ubox("Schl_AmpelRed", (0.24, 0.22, 0.10), uloc=(-1.65, 3.45, -6.32), mat="Mat_EmissiveRedCross"))
    objs.append(make_ubox("Schl_AmpelAmber", (0.24, 0.22, 0.10), uloc=(-1.05, 3.45, -6.32), mat="Mat_AmberEmissive"))

    # Cantilevered rooftop observation cabin (Leitstand-Beobachtungskanzel) above OG (uy=7.0..10.65m)
    objs.append(make_ubox("Schl_CabinBase", (6.60, 0.36, 4.40), uloc=(0.2, 7.18, -4.1), mat="Mat_Concrete", bevel=0.025))
    # Cantilevered steel support brackets under overhanging South lip (uz=-6.0..-7.4)
    for bx in (-2.6, -0.6, 1.4, 3.0):
        objs.append(make_box_between(f"Schl_CantBrace_{bx:.1f}", u2b(bx, 6.42, -5.96), u2b(bx, 7.12, -7.35), 0.14, 0.14, mat="Mat_MetalDark"))
    # Wrap-around steel balcony deck protruding South/East/West at uy=7.18m + safety railing
    objs.append(make_ubox("Schl_BalconyDeck", (8.80, 0.18, 5.80), uloc=(0.2, 7.16, -4.45), mat="Mat_MetalDark", bevel=0.016))
    make_railing_segment(objs, "Schl_BalcRailS", u2b(-4.1, 7.25, -7.25)[:2], u2b(4.5, 7.25, -7.25)[:2], z_deck=7.25, height=1.10, post_step=2.15, mat="Mat_Trim_Zinc")
    make_railing_segment(objs, "Schl_BalcRailW", u2b(-4.1, 7.25, -7.25)[:2], u2b(-4.1, 7.25, -1.65)[:2], z_deck=7.25, height=1.10, post_step=2.0, mat="Mat_Trim_Zinc")
    make_railing_segment(objs, "Schl_BalcRailE", u2b(4.5, 7.25, -7.25)[:2], u2b(4.5, 7.25, -1.65)[:2], z_deck=7.25, height=1.10, post_step=2.0, mat="Mat_Trim_Zinc")

    # Glazed observation turret body (solid lower knee-wall + wrap-around clear glass + dark steel mullions)
    objs.append(make_ubox("Schl_CabinKnee", (6.20, 1.05, 4.00), uloc=(0.2, 7.78, -4.1), mat="Mat_BunkerConcrete", bevel=0.02))
    objs.append(make_ubox("Schl_CabinCore", (5.50, 1.55, 3.20), uloc=(0.2, 9.05, -4.1), mat="Mat_WindowDark"))
    objs.append(make_ubox("Schl_CabinGlassS", (6.16, 1.48, 0.08), uloc=(0.2, 9.05, -6.08), mat="Mat_WindowGlass_Clear"))
    objs.append(make_ubox("Schl_CabinGlassW", (0.08, 1.48, 3.96), uloc=(-2.88, 9.05, -4.1), mat="Mat_WindowGlass_Clear"))
    objs.append(make_ubox("Schl_CabinGlassE", (0.08, 1.48, 3.96), uloc=(3.28, 9.05, -4.1), mat="Mat_WindowGlass_Clear"))
    objs.append(make_ubox("Schl_CabinGlassN", (6.16, 1.48, 0.08), uloc=(0.2, 9.05, -2.12), mat="Mat_WindowGlass_Clear"))
    for mx in (-2.90, -1.35, 0.20, 1.75, 3.30):
        for mz in (-6.10, -2.10):
            objs.append(make_ubox(f"Schl_Mullion_{mx:.2f}_{mz:.1f}", (0.14, 1.58, 0.14), uloc=(mx, 9.05, mz), mat="Mat_MetalDark"))
    objs.append(make_ubox("Schl_CabinRoof", (7.10, 0.30, 5.00), uloc=(0.2, 9.98, -4.25), mat="Mat_Trim_Zinc", bevel=0.024))
    objs.append(make_ubox("Schl_CabinHazard", (7.16, 0.14, 5.06), uloc=(0.2, 9.88, -4.25), mat="Mat_QuarantineYellow", bevel=0.008))

    # Rooftop signal mast & warning bar facing river bridge
    mx, mz = 4.9, 2.2
    objs.append(make_ubox("Schl_MastBase", (1.20, 0.30, 1.20), uloc=(mx, 7.15, mz), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_cyl("Schl_Mast", 0.11, 0.06, 7.80, 10, loc=u2b(mx, 11.15, mz), mat="Mat_MetalDark"))
    objs.append(make_ubox("Schl_MastArm", (2.10, 0.12, 0.12), uloc=(mx, 13.6, mz), mat="Mat_Trim_Zinc"))
    objs.append(make_ubox("Schl_MastRed", (0.34, 0.34, 0.24), uloc=(mx - 0.85, 13.28, mz), mat="Mat_EmissiveRedCross"))
    objs.append(make_ubox("Schl_MastAmb", (0.34, 0.34, 0.24), uloc=(mx + 0.85, 13.28, mz), mat="Mat_AmberEmissive"))
    objs.append(make_cyl("Schl_MastTopBeacon", 0.12, 0.12, 0.24, 8, loc=u2b(mx, 15.18, mz), mat="Mat_AmberEmissive"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Schleuse_ControlBridge.fbx"))


# ---------------------------------------------------------------------------
# 9. Landmark_Vereinsheim_PorchSign.fbx — building_vereinsheim_triage
#    16x12m (ox=-8, oz=-6), 1F (roofY=3.5m), gable_terracotta, frontSide=S
#    Recessed South veranda bay: x=1..4, z=0 -> ux in [-6.0,+2.0], uz in [-6.0,-4.0]
#    D_EXT Haupteingang Veranda at (2,1) S -> u=(-3.0, -4.0) [KEEP ux in [-4.2,-1.8] CLEAR!]
#    D_EXT Sanitäts-Zugang at (6,0) S -> u=(+5.0, -6.0) [KEEP ux in [+3.8,+6.2] CLEAR!]
# ---------------------------------------------------------------------------

def build_vereinsheim_porch_sign(out_dir):
    clear_scene()
    objs = []
    # Timber veranda deck slightly raised (uy=0.0..0.06m -> zero snagging!) inside recessed South bay
    objs.append(make_ubox("Ver_Deck", (8.00, 0.06, 2.70), uloc=(-2.0, 0.03, -5.32), mat="Mat_WoodWeathered", bevel=0.010, uv_scale=0.45))
    # Sloped terracotta porch roof nestled cleanly under building eaves (uy=2.68..3.22m)
    objs.append(make_ubox("Ver_Roof", (8.20, 0.14, 2.95), uloc=(-2.0, 2.96, -5.35), urot=(-0.18, 0.0, 0.0), mat="Mat_RoofTiles_Terracotta", bevel=0.016))
    objs.append(make_ubox("Ver_Header", (8.04, 0.22, 0.18), uloc=(-2.0, 2.66, -6.38), mat="Mat_Trim_WarmWood", bevel=0.012))

    # 4 timber posts on granite shoes (clear 2.70m opening right on D_EXT at ux=-3.0!)
    for idx, px in enumerate((-5.65, -4.35, -1.65, 1.65)):
        objs.append(make_ubox(f"Ver_Shoe_{idx}", (0.26, 0.18, 0.26), uloc=(px, 0.09, -6.38), mat="Mat_CurbGranite", bevel=0.012))
        objs.append(make_ubox(f"Ver_Post_{idx}", (0.16, 2.48, 0.16), uloc=(px, 1.42, -6.38), mat="Mat_Trim_WarmWood", bevel=0.010))
        if idx in (0, 3):
            sign = 1.0 if idx == 0 else -1.0
            objs.append(make_box_between(f"Ver_Knee_{idx}", u2b(px, 2.15, -6.38), u2b(px + sign * 0.55, 2.62, -6.38), 0.09, 0.09, mat="Mat_Trim_WarmWood"))
    # Low timber balustrade on right seating nook ONLY (ux=-1.65..+1.65 -> D_EXT at -3.0 wide open!)
    objs.append(make_ubox("Ver_BalTop", (3.24, 0.08, 0.11), uloc=(0.0, 0.96, -6.38), mat="Mat_Trim_WarmWood", bevel=0.008))
    objs.append(make_ubox("Ver_BalBot", (3.24, 0.07, 0.08), uloc=(0.0, 0.24, -6.38), mat="Mat_Trim_WarmWood"))
    for bx in (-1.2, -0.6, 0.0, 0.6, 1.2):
        objs.append(make_ubox(f"Ver_BalPicket_{bx:.1f}", (0.06, 0.72, 0.05), uloc=(bx, 0.60, -6.38), mat="Mat_WoodWeathered"))
    # Twin porch lanterns flanking main veranda doorway
    for lx in (-4.35, -1.65):
        objs.append(make_ubox(f"Ver_LampGlow_{lx:.2f}", (0.16, 0.22, 0.16), uloc=(lx, 2.18, -6.54), mat="Mat_AmberEmissive"))
        objs.append(make_ubox(f"Ver_LampCap_{lx:.2f}", (0.22, 0.07, 0.22), uloc=(lx, 2.31, -6.54), mat="Mat_MetalDark"))

    # Timber Vereinsheim fascia board across front eaves
    objs.append(make_ubox("Ver_ClubFrame", (4.60, 0.62, 0.12), uloc=(-2.0, 3.04, -6.78), mat="Mat_Trim_WarmWood", bevel=0.012))
    objs.append(make_ubox("Ver_ClubPanel", (4.30, 0.44, 0.08), uloc=(-2.0, 3.04, -6.84), mat="Mat_Plaster_OldTownCream", bevel=0.008))

    # Red-Cross Triage canopy & glowing triage signboard over Sanitäts-Zugang at u=(+5.0, -6.0)
    objs.append(make_ubox("Ver_TriageHood", (3.00, 0.16, 1.25), uloc=(5.0, 2.94, -6.62), mat="Mat_MetalDark", bevel=0.014))
    objs.append(make_ubox("Ver_TriageStripe", (3.04, 0.12, 0.08), uloc=(5.0, 2.94, -7.26), mat="Mat_QuarantineYellow"))
    objs.append(make_ubox("Ver_TriageBack", (2.60, 1.08, 0.14), uloc=(5.0, 3.56, -6.22), mat="Mat_MetalDark", bevel=0.014))
    objs.append(make_ubox("Ver_TriageFace", (2.40, 0.90, 0.08), uloc=(5.0, 3.56, -6.30), mat="Mat_Plaster_OldTownCream", bevel=0.008))
    objs.append(make_ubox("Ver_TriageYTop", (2.42, 0.09, 0.10), uloc=(5.0, 3.98, -6.31), mat="Mat_QuarantineYellow"))
    objs.append(make_ubox("Ver_TriageYBot", (2.42, 0.09, 0.10), uloc=(5.0, 3.14, -6.31), mat="Mat_QuarantineYellow"))
    objs.append(make_ubox("Ver_CrossH", (0.64, 0.19, 0.08), uloc=(5.0, 3.56, -6.36), mat="Mat_EmissiveRedCross"))
    objs.append(make_ubox("Ver_CrossV", (0.19, 0.64, 0.08), uloc=(5.0, 3.56, -6.36), mat="Mat_EmissiveRedCross"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Vereinsheim_PorchSign.fbx"))


# ---------------------------------------------------------------------------
# 10. Landmark_Gaertnerei_GlassRoof.fbx — building_gaertnerei
#     14x10m (ox=-7, oz=-5), 1F (roofY=3.5m), gable_slate, frontSide=N
#     Main greenhouse roof sits over ux in [-3,+7], uz in [-5,+5] (peak ~6.39m along uz=0)
#     D_EXT Gewächshaus-Nordtür at (4,4) N -> u=(+2.0, +5.0)
#     D_EXT Laden-Eingang at (0,3) W -> u=(-7.0, +2.0)
# ---------------------------------------------------------------------------

def build_gaertnerei_glass_roof(out_dir):
    clear_scene()
    objs = []
    # Mounted steel-and-glass greenhouse ridge lantern straddling main ridge (ux=-2.2..+6.2, uz=-2.0..+2.0)
    cx = 2.0
    lw = 8.40
    ld = 4.00
    # Dark steel curb anchored deeply into slate roof slope (uy=4.95..5.95m -> zero floating!)
    objs.append(make_ubox("Grt_Curb", (lw, 1.00, ld), uloc=(cx, 5.45, 0.0), mat="Mat_MetalDark", bevel=0.02))
    # Clear glass clerestory side walls (uy=5.95..6.95m) + pitched glass gable roof (uy=6.95..8.25m)
    objs.append(make_ubox("Grt_GlassS", (lw - 0.12, 0.96, 0.06), uloc=(cx, 6.45, -ld * 0.5 + 0.04), mat="Mat_WindowGlass_Clear"))
    objs.append(make_ubox("Grt_GlassN", (lw - 0.12, 0.96, 0.06), uloc=(cx, 6.45, ld * 0.5 - 0.04), mat="Mat_WindowGlass_Clear"))
    objs.append(make_ubox("Grt_GlassW", (0.06, 0.96, ld - 0.12), uloc=(cx - lw * 0.5 + 0.04, 6.45, 0.0), mat="Mat_WindowGlass_Clear"))
    objs.append(make_ubox("Grt_GlassE", (0.06, 0.96, ld - 0.12), uloc=(cx + lw * 0.5 - 0.04, 6.45, 0.0), mat="Mat_WindowGlass_Clear"))
    objs.append(make_gable_prism("Grt_GlassTop", lw - 0.08, ld - 0.08, 1.32, loc=u2b(cx, 6.95, 0.0), ridge_along_y=False, mat="Mat_WindowGlass_Clear"))

    # Crisp dark steel glazing frame, ridge beam, eaves chords, mullions & rafters
    objs.append(make_ubox("Grt_RidgeBeam", (lw + 0.12, 0.14, 0.14), uloc=(cx, 8.29, 0.0), mat="Mat_MetalDark", bevel=0.008))
    for sz in (-1.0, 1.0):
        objs.append(make_ubox(f"Grt_EaveBeam_{sz:.0f}", (lw + 0.12, 0.12, 0.12), uloc=(cx, 6.96, sz * ld * 0.5), mat="Mat_MetalDark", bevel=0.008))
    for i in range(8):
        rx = cx - lw * 0.5 + i * (lw / 7.0)
        for sz in (-1.0, 1.0):
            objs.append(make_ubox(f"Grt_Mullion_{i}_{sz:.0f}", (0.08, 1.02, 0.08), uloc=(rx, 6.45, sz * ld * 0.5), mat="Mat_MetalDark"))
            objs.append(make_box_between(f"Grt_Rafter_{i}_{sz:.0f}", u2b(rx, 6.96, sz * ld * 0.5), u2b(rx, 8.28, 0.0), 0.075, 0.075, mat="Mat_MetalDark"))
    for mz in (-1.0, 0.0, 1.0):
        for sx in (-1.0, 1.0):
            objs.append(make_ubox(f"Grt_EndMullion_{sx:.0f}_{mz:.0f}", (0.08, 1.02, 0.08), uloc=(cx + sx * lw * 0.5, 6.45, mz), mat="Mat_MetalDark"))

    # Hinged slightly tilted greenhouse roof vent flaps along South slope near ridge (angled upward off slope!)
    for vx in (-0.4, 2.0, 4.4):
        objs.append(make_ubox(f"Grt_VentFlap_{vx:.1f}", (1.35, 0.05, 0.68), uloc=(vx, 8.12, -0.44), urot=(-0.38, 0.0, 0.0), mat="Mat_Trim_Zinc"))

    # Cantilevered glass-and-steel entrance canopy over Gewächshaus-Nordtür at u=(+2.0, +5.0)
    objs.append(make_ubox("Grt_NorthFrame", (3.60, 0.12, 1.75), uloc=(2.0, 2.96, 5.86), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_ubox("Grt_NorthGlass", (3.36, 0.05, 1.54), uloc=(2.0, 3.00, 5.86), mat="Mat_WindowGlass_Clear"))
    for bx in (0.4, 2.0, 3.6):
        objs.append(make_box_between(f"Grt_NorthBracket_{bx:.1f}", u2b(bx, 2.38, 5.02), u2b(bx, 2.94, 6.50), 0.065, 0.065, mat="Mat_MetalDark"))
    objs.append(make_ubox("Grt_NorthLamp", (0.56, 0.08, 0.16), uloc=(2.0, 2.90, 5.45), mat="Mat_AmberEmissive"))

    # Matching glazed canopy over Laden-Eingang at u=(-7.0, +2.0)
    objs.append(make_ubox("Grt_WestFrame", (1.30, 0.12, 2.80), uloc=(-7.64, 2.96, 2.0), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_ubox("Grt_WestGlass", (1.10, 0.05, 2.56), uloc=(-7.64, 3.00, 2.0), mat="Mat_WindowGlass_Clear"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Gaertnerei_GlassRoof.fbx"))


# ---------------------------------------------------------------------------
# 11. Landmark_Bootshaus_Pier.fbx — building_anglerheim
#     14x10m (ox=-7, oz=-5), 1F (roofY=3.5m), gable_brown, frontSide=E
#     SE recessed bay: x=6, z=0..2 -> ux in [+5,+7], uz in [-5,+1]
#     D_EXT Veranda-Tür at (5,1) E -> u=(+5.0, -2.0)
#     D_EXT Bootshaus-Tor at (6,4) E -> u=(+7.0, +4.0)
#     Outward East timber pier on pilings reaching down to Y=-4.0m!
# ---------------------------------------------------------------------------

def build_bootshaus_pier(out_dir):
    clear_scene()
    objs = []
    # Boathouse timber gable canopy projecting East over Bootshaus-Tor at u=(+7.0, +4.0)
    objs.append(make_gable_prism("Boot_GableRoof", 2.75, 3.55, 1.05, loc=u2b(8.22, 3.12, 4.0), ridge_along_y=False, mat="Mat_RoofTiles_WeatheredBrown"))
    objs.append(make_ubox("Boot_GableBeam", (2.68, 0.22, 3.40), uloc=(8.22, 3.02, 4.0), mat="Mat_Trim_WarmWood", bevel=0.012))
    for pz in (2.42, 5.58):
        objs.append(make_ubox(f"Boot_Post_{pz:.2f}", (0.18, 3.00, 0.18), uloc=(9.24, 1.50, pz), mat="Mat_Trim_WarmWood", bevel=0.01))
        objs.append(make_ubox(f"Boot_PostShoe_{pz:.2f}", (0.24, 0.18, 0.24), uloc=(9.24, 0.09, pz), mat="Mat_MetalDark"))
    objs.append(make_ubox("Boot_GableLantern", (0.18, 0.26, 0.18), uloc=(9.52, 3.46, 4.0), mat="Mat_AmberEmissive"))
    objs.append(make_ubox("Boot_GableLCap", (0.24, 0.07, 0.24), uloc=(9.52, 3.62, 4.0), mat="Mat_MetalDark"))

    # Veranda cover tucked in SE recessed bay over Veranda-Tür (uz=-2.0 wide open!)
    objs.append(make_ubox("Boot_VerandaRoof", (2.35, 0.14, 5.80), uloc=(6.16, 2.98, -2.0), urot=(0.0, 0.0, -0.10), mat="Mat_RoofTiles_WeatheredBrown", bevel=0.014))
    for vz in (-4.60, 0.45):
        objs.append(make_ubox(f"Boot_VerPost_{vz:.2f}", (0.16, 2.86, 0.16), uloc=(7.05, 1.43, vz), mat="Mat_Trim_WarmWood", bevel=0.01))

    # Outward-extending East timber pier (ux=+5.05..+17.50, uz=-3.6..-0.4, flush top uy=+0.08m!)
    pier_y = 0.08
    objs.append(make_ubox("Pier_DeckMain", (12.45, 0.14, 3.20), uloc=(11.27, pier_y - 0.07, -2.0), mat="Mat_WoodWeathered", bevel=0.014, uv_scale=0.40))
    # Longitudinal timber stringers beneath deck
    for sz in (-3.25, -2.0, -0.75):
        objs.append(make_ubox(f"Pier_Stringer_{sz:.2f}", (12.35, 0.22, 0.16), uloc=(11.25, -0.15, sz), mat="Mat_Trim_WarmWood"))
    # Boathouse East slipway apron tying Bootshaus-Tor cleanly onto the dock system
    objs.append(make_ubox("Pier_SlipDeck", (4.30, 0.14, 4.20), uloc=(9.15, pier_y - 0.07, 3.70), mat="Mat_WoodWeathered", bevel=0.014, uv_scale=0.40))

    # Heavy weathered timber pilings driven down to Y=-4.0m (rising above deck as mooring bollards!)
    for px in (7.4, 10.6, 13.8, 17.0):
        objs.append(make_ubox(f"Pier_CrossBeam_{px:.1f}", (0.20, 0.26, 3.56), uloc=(px, -0.26, -2.0), mat="Mat_Trim_WarmWood"))
        for pz in (-3.48, -0.52):
            objs.append(make_cyl(f"Pier_Piling_{px:.1f}_{pz:.2f}", 0.16, 0.15, 4.98, 10, loc=u2b(px, -1.51, pz), mat="Mat_WoodWeathered"))
    for px in (9.2, 11.1):
        for pz in (1.85, 5.55):
            objs.append(make_cyl(f"Pier_SlipPiling_{px:.1f}_{pz:.2f}", 0.16, 0.15, 4.98, 10, loc=u2b(px, -1.51, pz), mat="Mat_WoodWeathered"))

    # North side timber safety rail along pier (south & east end open for boats) + mooring cleats & pier lantern
    make_railing_segment(objs, "Pier_RailN", u2b(7.4, pier_y, -0.52)[:2], u2b(17.0, pier_y, -0.52)[:2], z_deck=pier_y, height=0.96, post_step=3.2, mat="Mat_Trim_WarmWood")
    for cx in (12.2, 15.6):
        objs.append(make_ubox(f"Pier_Cleat_{cx:.1f}", (0.36, 0.12, 0.14), uloc=(cx, pier_y + 0.06, -3.32), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_cyl("Pier_LampPost", 0.065, 0.055, 2.35, 8, loc=u2b(17.0, pier_y + 1.18, -0.52), mat="Mat_MetalDark"))
    objs.append(make_ubox("Pier_LampGlow", (0.20, 0.28, 0.20), uloc=(17.0, pier_y + 2.42, -0.52), mat="Mat_AmberEmissive"))
    objs.append(make_ubox("Pier_LampCap", (0.28, 0.08, 0.28), uloc=(17.0, pier_y + 2.60, -0.52), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Bootshaus_Pier.fbx"))


# ---------------------------------------------------------------------------
# 12. Landmark_Sperrlinie_Watchtower.fbx — building_ostufer_bunker
#     12x10m (ox=-6, oz=-5), 1F (roofY=3.5m), flat_parapet, frontSide=W
#     SW notch x=0..1, z=0 -> ux in [-6,-2], uz in [-5,-3]
#     D_EXT Bunkerschleuse at (2,0) W -> u=(-2.0, -4.0)
# ---------------------------------------------------------------------------

def build_sperrlinie_watchtower(out_dir):
    clear_scene()
    objs = []
    # Concrete blast hood canopy over Bunkerschleuse at u=(-2.0, -4.0), cantilevered West (no columns!)
    objs.append(make_ubox("Bnk_DoorHood", (1.50, 0.22, 2.30), uloc=(-2.72, 2.98, -4.0), mat="Mat_BunkerConcrete", bevel=0.018))
    objs.append(make_ubox("Bnk_DoorStripe", (0.10, 0.16, 2.34), uloc=(-3.48, 2.98, -4.0), mat="Mat_QuarantineYellow"))

    # Mounted concrete containment-line watchtower superstructure on solid roof (ux=+1.4, uz=+0.8)
    tx, tz = 1.4, 0.8
    # Lower armored shaft embedded into flat roof (uy=3.2..7.2m)
    objs.append(make_ubox("WT_Shaft", (4.00, 4.00, 4.00), uloc=(tx, 5.20, tz), mat="Mat_BunkerConcrete", bevel=0.035))
    for cx in (-1.95, 1.95):
        for cz in (-1.95, 1.95):
            objs.append(make_ubox(f"WT_Buttress_{cx:.1f}_{cz:.1f}", (0.42, 4.02, 0.42), uloc=(tx + cx, 5.20, tz + cz), mat="Mat_Concrete", bevel=0.02))
    # Firing / observation slit louvers on West & South shaft faces
    objs.append(make_ubox("WT_SlitW", (0.10, 0.34, 1.65), uloc=(tx - 2.02, 5.85, tz), mat="Mat_WindowDark"))
    objs.append(make_ubox("WT_SlitS", (1.65, 0.34, 0.10), uloc=(tx, 5.85, tz - 2.02), mat="Mat_WindowDark"))

    # Cantilevered concrete watch deck & armored parapet (Brüstung, 5.6x5.6m, uy=7.20..8.36m)
    objs.append(make_ubox("WT_Deck", (5.60, 0.32, 5.60), uloc=(tx, 7.20, tz), mat="Mat_Concrete", bevel=0.028))
    objs.append(make_ubox("WT_HazardBand", (5.66, 0.18, 5.66), uloc=(tx, 7.22, tz), mat="Mat_QuarantineYellow", bevel=0.008))
    objs.append(make_ubox("WT_ParapetW", (0.34, 1.02, 5.60), uloc=(tx - 2.63, 7.86, tz), mat="Mat_BunkerConcrete", bevel=0.02))
    objs.append(make_ubox("WT_ParapetE", (0.34, 1.02, 5.60), uloc=(tx + 2.63, 7.86, tz), mat="Mat_BunkerConcrete", bevel=0.02))
    objs.append(make_ubox("WT_ParapetS", (4.92, 1.02, 0.34), uloc=(tx, 7.86, tz - 2.63), mat="Mat_BunkerConcrete", bevel=0.02))
    objs.append(make_ubox("WT_ParapetN", (4.92, 1.02, 0.34), uloc=(tx, 7.86, tz + 2.63), mat="Mat_BunkerConcrete", bevel=0.02))

    # Open steel corner posts & thick concrete observation roof slab (uy=10.50m)
    for cx in (-2.35, 2.35):
        for cz in (-2.35, 2.35):
            objs.append(make_ubox(f"WT_CornerPost_{cx:.1f}_{cz:.1f}", (0.20, 2.15, 0.20), uloc=(tx + cx, 9.42, tz + cz), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_ubox("WT_RoofSlab", (5.90, 0.34, 5.90), uloc=(tx, 10.62, tz), mat="Mat_Concrete", bevel=0.025))
    objs.append(make_ubox("WT_RoofCap", (6.00, 0.08, 6.00), uloc=(tx, 10.82, tz), mat="Mat_MetalDark", bevel=0.01))

    # Twin armored searchlight housings aimed West toward river bridge!
    for sz in (-1.45, 1.45):
        objs.append(make_ubox(f"WT_LightYoke_{sz:.2f}", (0.34, 0.42, 0.34), uloc=(tx - 2.62, 8.56, tz + sz), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_cyl(f"WT_SearchDrum_{sz:.2f}", 0.28, 0.34, 0.52, 14, loc=u2b(tx - 2.74, 8.84, tz + sz), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"WT_SearchLens_{sz:.2f}", 0.25, 0.25, 0.08, 14, loc=u2b(tx - 3.00, 8.84, tz + sz), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_AmberEmissive"))

    # Exterior steel access ladder on East face from roof (uy=3.5m) to watch deck (uy=7.3m)
    for lz in (-0.28, 0.28):
        objs.append(make_ubox(f"WT_LadderRail_{lz:.2f}", (0.06, 3.85, 0.06), uloc=(tx + 2.22, 5.42, tz + lz), mat="Mat_MetalDark"))
    for ri in range(11):
        objs.append(make_ubox(f"WT_LadderRung_{ri}", (0.05, 0.04, 0.54), uloc=(tx + 2.22, 3.80 + ri * 0.33, tz), mat="Mat_Trim_Zinc"))

    # Quarantine sign facing West (+X in Blender) + yellow signal mast & amber beacon
    objs.append(make_ubox("WT_SignBack", (0.12, 0.80, 2.20), uloc=(tx - 2.86, 7.86, tz), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_sign_box("WT_SignFace", (0.06, 2.04, 0.66), loc=u2b(tx - 2.94, 7.86, tz), face_axis='+X', mat="Mat_SignQuarantine"))
    objs.append(make_cyl("WT_Mast", 0.09, 0.05, 3.70, 8, loc=u2b(tx, 12.68, tz), mat="Mat_MetalDark"))
    objs.append(make_cyl("WT_SignalBand", 0.19, 0.19, 0.34, 10, loc=u2b(tx, 13.75, tz), mat="Mat_QuarantineYellow"))
    objs.append(make_cyl("WT_SignalBeacon", 0.15, 0.15, 0.30, 10, loc=u2b(tx, 14.62, tz), mat="Mat_AmberEmissive"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Sperrlinie_Watchtower.fbx"))


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else "Assets/_Project/Art/Models/Architecture/Landmarks"
    out_dir = os.path.abspath(out_dir)

    build_clarifier_round_29m(out_dir)
    build_clarifier_rect_26x13m(out_dir)
    build_bridge_schleuse(out_dir)
    build_bridge_nord_steg(out_dir)
    build_pipe_rack_8m(out_dir)
    build_klaerwerk_control_facade(out_dir)
    build_pumpwerk_pipe_manifold(out_dir)
    build_schleuse_control_bridge(out_dir)
    build_vereinsheim_porch_sign(out_dir)
    build_gaertnerei_glass_roof(out_dir)
    build_bootshaus_pier(out_dir)
    build_sperrlinie_watchtower(out_dir)
    print(f"=== All 12 Sector 03 Klaerwerk Kit & Landmark FBXs built in {out_dir} ===")


if __name__ == "__main__":
    main()
