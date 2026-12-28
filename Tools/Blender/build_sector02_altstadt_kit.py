"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Sector 02 (Map02_Altstadt) Kit & Hero Landmarks
Single-Owner builder exporting exactly 10 Altstadt FBX assets to:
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
  blender --background --python Tools/Blender/build_sector02_altstadt_kit.py -- Assets/_Project/Art/Models/Architecture/Landmarks
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

FH = 3.5

# Verified existing ZSE material preview colors (names match Assets/_Project/Art/Materials/*.mat)
MAT_COLORS = {
    "Mat_Plaster_OldTownCream": (0.82, 0.77, 0.66, 1.0),
    "Mat_Plaster_WarmSand": (0.76, 0.67, 0.54, 1.0),
    "Mat_ClinkerBrick": (0.48, 0.24, 0.18, 1.0),
    "Mat_Concrete": (0.56, 0.55, 0.52, 1.0),
    "Mat_CurbGranite": (0.48, 0.48, 0.49, 1.0),
    "Mat_RoofSlate": (0.20, 0.22, 0.26, 1.0),
    "Mat_RoofTiles_Terracotta": (0.60, 0.27, 0.18, 1.0),
    "Mat_MetalDark": (0.16, 0.17, 0.19, 1.0),
    "Mat_Trim_Zinc": (0.54, 0.57, 0.60, 1.0),
    "Mat_WoodWeathered": (0.36, 0.27, 0.19, 1.0),
    "Mat_Trim_WarmWood": (0.46, 0.30, 0.18, 1.0),
    "Mat_Sandbag": (0.58, 0.52, 0.40, 1.0),
    "Mat_SignSchule": (0.86, 0.84, 0.76, 1.0),
    "Mat_SignApotheke": (0.88, 0.86, 0.82, 1.0),
    "Mat_SignQuarantine": (0.84, 0.66, 0.14, 1.0),
    "Mat_EmissiveRedCross": (0.90, 0.10, 0.10, 1.0),
    "Mat_AmberEmissive": (1.00, 0.72, 0.25, 1.0),
    "Mat_QuarantineYellow": (0.86, 0.68, 0.12, 1.0),
    "Mat_WindowDark": (0.06, 0.08, 0.11, 1.0),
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
            bsdf.inputs["Base Color"].default_value = MAT_COLORS.get(name, (0.5, 0.5, 0.5, 1.0))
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
    # Map Unity euler (pitch X, yaw Y, roll Z) cleanly to Blender rotation order
    # Note: u2b(x,y,z) = (-x, -z, y); for pure single-axis tilts handle explicitly at call sites.
    bsize = (sx, sz, sy)
    brot = (rx, rz, ry)
    return make_box(name, bsize, loc=u2b(*uloc), rot=brot, mat=mat, bevel=bevel, uv_scale=uv_scale)


def make_cyl(name, r1, r2, depth, segments=12, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete", bevel=0.0, uv_scale=0.35):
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


def make_pyramid_roof(name, width_x, depth_y, height, loc=(0, 0, 0), top_scale=0.02, mat="Mat_RoofSlate", uv_scale=0.42):
    """Creates a clean 4-sided hip/pyramidal roof base at local z=0, peak at z=height."""
    bm = bmesh.new()
    hx, hy = width_x * 0.5, depth_y * 0.5
    tx, ty = max(0.02, hx * top_scale), max(0.02, hy * top_scale)
    b0 = bm.verts.new((-hx, -hy, 0.0))
    b1 = bm.verts.new((hx, -hy, 0.0))
    b2 = bm.verts.new((hx, hy, 0.0))
    b3 = bm.verts.new((-hx, hy, 0.0))
    t0 = bm.verts.new((-tx, -ty, height))
    t1 = bm.verts.new((tx, -ty, height))
    t2 = bm.verts.new((tx, ty, height))
    t3 = bm.verts.new((-tx, ty, height))
    bm.faces.new((b3, b2, b1, b0))
    bm.faces.new((b0, b1, t1, t0))
    bm.faces.new((b1, b2, t2, t1))
    bm.faces.new((b2, b3, t3, t2))
    bm.faces.new((b3, b0, t0, t3))
    bm.faces.new((t0, t1, t2, t3))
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


def make_gable_prism(name, width_x, depth_y, ridge_h, loc=(0, 0, 0), ridge_along_y=True, mat="Mat_RoofSlate", uv_scale=0.40):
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


def make_sign_box(name, size, loc=(0, 0, 0), face_axis='+Y', mat="Mat_SignSchule"):
    """Creates a thin framed sign plaque whose front face has exact [0..1] planar UVs so text reads left-to-right."""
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
                # South face in Unity (-Z); viewer stands at +Y looking -Y -> left is +X, right is -X
                u = 0.5 - (co.x / max(sx, 1e-4))
                v = 0.5 + (co.z / max(sz, 1e-4))
                loop[uv_layer].uv = (u, v)
            elif face_axis == '-Y' and n.y < -0.5:
                # North face in Unity (+Z); viewer stands at -Y looking +Y -> left is -X, right is +X
                u = 0.5 + (co.x / max(sx, 1e-4))
                v = 0.5 + (co.z / max(sz, 1e-4))
                loop[uv_layer].uv = (u, v)
            elif face_axis == '+X' and n.x > 0.5:
                # West face in Unity (-X); viewer stands at +X looking -X -> left is -Y, right is +Y
                u = 0.5 + (co.y / max(sy, 1e-4))
                v = 0.5 + (co.z / max(sz, 1e-4))
                loop[uv_layer].uv = (u, v)
            elif face_axis == '-X' and n.x < -0.5:
                # East face in Unity (+X); viewer stands at -X looking +X -> left is +Y, right is -Y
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


def make_clock_face(objs, prefix, loc, radius=0.72, normal_axis='+Y'):
    """Builds a framed illuminated tower clock with dark bezel, amber dial, 12 ticks and two hands."""
    if normal_axis in ('+Y', '-Y'):
        sign = 1.0 if normal_axis == '+Y' else -1.0
        rot = (math.pi * 0.5, 0.0, 0.0)
        objs.append(make_cyl(f"{prefix}_Bezel", radius + 0.11, radius + 0.11, 0.12, 20, loc=(loc[0], loc[1] + sign * 0.02, loc[2]), rot=rot, mat="Mat_MetalDark", bevel=0.015))
        objs.append(make_cyl(f"{prefix}_Dial", radius, radius, 0.10, 20, loc=(loc[0], loc[1] + sign * 0.05, loc[2]), rot=rot, mat="Mat_AmberEmissive"))
        objs.append(make_cyl(f"{prefix}_Hub", radius * 0.11, radius * 0.11, 0.08, 10, loc=(loc[0], loc[1] + sign * 0.11, loc[2]), rot=rot, mat="Mat_MetalDark"))
        objs.append(make_box(f"{prefix}_HandH", (radius * 0.09, 0.04, radius * 0.52), loc=(loc[0] - sign * radius * 0.16, loc[1] + sign * 0.11, loc[2] + radius * 0.16), rot=(0.0, sign * 0.65, 0.0), mat="Mat_MetalDark", bevel=0.004))
        objs.append(make_box(f"{prefix}_HandM", (radius * 0.06, 0.04, radius * 0.72), loc=(loc[0] + sign * radius * 0.05, loc[1] + sign * 0.12, loc[2] + radius * 0.28), rot=(0.0, -sign * 0.15, 0.0), mat="Mat_MetalDark", bevel=0.004))
        for ti in range(4):
            ang = ti * math.pi * 0.5
            tx = loc[0] + math.sin(ang) * radius * 0.80
            tz = loc[2] + math.cos(ang) * radius * 0.80
            sz_x = radius * (0.08 if ti % 2 == 0 else 0.16)
            sz_z = radius * (0.16 if ti % 2 == 0 else 0.08)
            objs.append(make_box(f"{prefix}_Tick_{ti}", (sz_x, 0.04, sz_z), loc=(tx, loc[1] + sign * 0.11, tz), mat="Mat_MetalDark"))
    else:
        sign = 1.0 if normal_axis == '+X' else -1.0
        rot = (0.0, math.pi * 0.5, 0.0)
        objs.append(make_cyl(f"{prefix}_Bezel", radius + 0.11, radius + 0.11, 0.12, 20, loc=(loc[0] + sign * 0.02, loc[1], loc[2]), rot=rot, mat="Mat_MetalDark", bevel=0.015))
        objs.append(make_cyl(f"{prefix}_Dial", radius, radius, 0.10, 20, loc=(loc[0] + sign * 0.05, loc[1], loc[2]), rot=rot, mat="Mat_AmberEmissive"))
        objs.append(make_cyl(f"{prefix}_Hub", radius * 0.11, radius * 0.11, 0.08, 10, loc=(loc[0] + sign * 0.11, loc[1], loc[2]), rot=rot, mat="Mat_MetalDark"))
        objs.append(make_box(f"{prefix}_HandH", (0.04, radius * 0.09, radius * 0.52), loc=(loc[0] + sign * 0.11, loc[1] + sign * radius * 0.16, loc[2] + radius * 0.16), rot=(-sign * 0.65, 0.0, 0.0), mat="Mat_MetalDark", bevel=0.004))
        objs.append(make_box(f"{prefix}_HandM", (0.04, radius * 0.06, radius * 0.72), loc=(loc[0] + sign * 0.12, loc[1] - sign * radius * 0.05, loc[2] + radius * 0.28), rot=(sign * 0.15, 0.0, 0.0), mat="Mat_MetalDark", bevel=0.004))
        for ti in range(4):
            ang = ti * math.pi * 0.5
            ty = loc[1] + math.sin(ang) * radius * 0.80
            tz = loc[2] + math.cos(ang) * radius * 0.80
            sz_y = radius * (0.08 if ti % 2 == 0 else 0.16)
            sz_z = radius * (0.16 if ti % 2 == 0 else 0.08)
            objs.append(make_box(f"{prefix}_Tick_{ti}", (0.04, sz_y, sz_z), loc=(loc[0] + sign * 0.11, ty, tz), mat="Mat_MetalDark"))


def make_h_column(objs, prefix, bloc_xy, height, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.22):
    x, y = bloc_xy
    objs.append(make_box(f"{prefix}_Plinth", (w + 0.18, w + 0.18, 0.14), loc=(x, y, 0.07), mat=base_mat, bevel=0.015))
    objs.append(make_box(f"{prefix}_BasePlate", (w + 0.09, w + 0.09, 0.028), loc=(x, y, 0.154), mat=mat, bevel=0.005))
    for bx in (-1, 1):
        for by in (-1, 1):
            objs.append(make_cyl(f"{prefix}_Bolt_{bx}_{by}", 0.014, 0.014, 0.032, 6, loc=(x + bx * w * 0.44, y + by * w * 0.44, 0.172), mat="Mat_Trim_Zinc"))
    ch = height - 0.17
    cz = 0.17 + ch * 0.5
    objs.append(make_box(f"{prefix}_Web", (w * 0.72, 0.034, ch), loc=(x, y, cz), mat=mat, bevel=0.004))
    objs.append(make_box(f"{prefix}_FlangeL", (0.036, w, ch), loc=(x - w * 0.38, y, cz), mat=mat, bevel=0.005))
    objs.append(make_box(f"{prefix}_FlangeR", (0.036, w, ch), loc=(x + w * 0.38, y, cz), mat=mat, bevel=0.005))
    objs.append(make_box(f"{prefix}_Cap", (w + 0.09, w + 0.09, 0.036), loc=(x, y, height - 0.018), mat=mat, bevel=0.006))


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
    print(f"[S02 FBX] Exported {os.path.basename(out_path)} ({len(objs)} meshes)")


# ---------------------------------------------------------------------------
# 1. Landmark_Marktbrunnen.fbx — Historic Octagonal Market Fountain (v4)
# ---------------------------------------------------------------------------

def build_marktbrunnen(out_dir):
    clear_scene()
    objs = []
    # Two stepped octagonal granite plinths
    objs.append(make_cyl("Fountain_StepLow", 3.68, 3.62, 0.16, 8, loc=(0, 0, 0.08), mat="Mat_CurbGranite", bevel=0.02))
    objs.append(make_cyl("Fountain_StepHigh", 3.16, 3.10, 0.16, 8, loc=(0, 0, 0.24), mat="Mat_CurbGranite", bevel=0.02))
    # Hollow basin floor + dark shallow water mirror inside rim
    objs.append(make_cyl("Fountain_BasinFloor", 2.48, 2.48, 0.12, 8, loc=(0, 0, 0.36), mat="Mat_Concrete"))
    objs.append(make_cyl("Fountain_WaterSurface", 2.26, 2.26, 0.04, 8, loc=(0, 0, 0.96), mat="Mat_WindowDark"))
    # 8 beveled sandstone basin wall panels + overhanging granite coping cap slabs
    r_mid = 2.40
    seg_w = 2.0 * r_mid * math.tan(math.pi / 8.0) + 0.14
    for i in range(8):
        ang = (i + 0.5) * (math.pi / 4.0)
        cx, cy = math.cos(ang) * r_mid, math.sin(ang) * r_mid
        objs.append(make_box(f"Fountain_Wall_{i}", (0.34, seg_w, 0.76), loc=(cx, cy, 0.70), rot=(0, 0, ang), mat="Mat_Plaster_WarmSand", bevel=0.022))
        objs.append(make_box(f"Fountain_WallPlinth_{i}", (0.42, seg_w + 0.04, 0.14), loc=(cx, cy, 0.39), rot=(0, 0, ang), mat="Mat_CurbGranite", bevel=0.015))
        objs.append(make_box(f"Fountain_Coping_{i}", (0.48, seg_w + 0.08, 0.13), loc=(cx, cy, 1.135), rot=(0, 0, ang), mat="Mat_CurbGranite", bevel=0.020))
        # Subtle recessed decorative panel molding on exterior side
        px, py = math.cos(ang) * (r_mid + 0.17), math.sin(ang) * (r_mid + 0.17)
        objs.append(make_box(f"Fountain_Panel_{i}", (0.04, seg_w * 0.62, 0.40), loc=(px, py, 0.72), rot=(0, 0, ang), mat="Mat_Plaster_OldTownCream", bevel=0.008))
    # Corner granite bollards around octagon vertices for rich silhouette
    for i in range(8):
        ang = i * (math.pi / 4.0)
        vx, vy = math.cos(ang) * 2.58, math.sin(ang) * 2.58
        objs.append(make_cyl(f"Fountain_CornerPost_{i}", 0.22, 0.20, 0.90, 8, loc=(vx, vy, 0.77), mat="Mat_CurbGranite", bevel=0.015))

    # Central ornate column pedestal, molded rings & tapered shaft
    objs.append(make_cyl("Fountain_PedestalBase", 0.86, 0.76, 0.44, 8, loc=(0, 0, 0.60), mat="Mat_CurbGranite", bevel=0.02))
    objs.append(make_cyl("Fountain_PedestalBody", 0.62, 0.56, 0.76, 8, loc=(0, 0, 1.18), mat="Mat_Plaster_WarmSand", bevel=0.02))
    objs.append(make_cyl("Fountain_PedestalCollar", 0.72, 0.68, 0.12, 8, loc=(0, 0, 1.60), mat="Mat_CurbGranite", bevel=0.015))
    objs.append(make_cyl("Fountain_Shaft", 0.44, 0.34, 1.24, 8, loc=(0, 0, 2.24), mat="Mat_Plaster_OldTownCream", bevel=0.018))
    objs.append(make_cyl("Fountain_Capital", 0.36, 0.62, 0.26, 8, loc=(0, 0, 2.94), mat="Mat_CurbGranite", bevel=0.018))

    # 4 bronze/dark-metal Wasserspeier spouts with wall rosettes
    for i in range(4):
        ang = i * (math.pi * 0.5)
        sx, sy = math.cos(ang), math.sin(ang)
        objs.append(make_box(f"Fountain_SpoutPlate_{i}", (0.08, 0.24, 0.28), loc=(sx * 0.46, sy * 0.46, 1.92), rot=(0, 0, ang), mat="Mat_MetalDark", bevel=0.012))
        objs.append(make_cyl(f"Fountain_SpoutPipe_{i}", 0.048, 0.036, 0.56, 10, loc=(sx * 0.72, sy * 0.72, 1.88), rot=(0, math.pi - 1.40, ang), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"Fountain_SpoutNozzle_{i}", 0.038, 0.028, 0.12, 10, loc=(sx * 0.98, sy * 0.98, 1.80), rot=(0, math.pi - 0.35, ang), mat="Mat_Trim_Zinc"))

    # Upper stone bowl + crown neck + quarantine warning beacon assembly
    objs.append(make_cyl("Fountain_BowlLower", 0.50, 1.16, 0.24, 8, loc=(0, 0, 3.16), mat="Mat_Plaster_WarmSand", bevel=0.018))
    objs.append(make_cyl("Fountain_BowlRim", 1.20, 1.18, 0.14, 8, loc=(0, 0, 3.34), mat="Mat_CurbGranite", bevel=0.018))
    objs.append(make_cyl("Fountain_BowlWater", 0.98, 0.98, 0.03, 8, loc=(0, 0, 3.33), mat="Mat_WindowDark"))
    objs.append(make_cyl("Fountain_CrownBase", 0.38, 0.28, 0.54, 8, loc=(0, 0, 3.60), mat="Mat_CurbGranite", bevel=0.014))
    objs.append(make_cyl("Fountain_BeaconBand", 0.28, 0.28, 0.24, 8, loc=(0, 0, 3.96), mat="Mat_QuarantineYellow", bevel=0.010))
    objs.append(make_box("Fountain_BeaconCageBase", (0.42, 0.42, 0.07), loc=(0, 0, 4.10), mat="Mat_MetalDark", bevel=0.008))
    objs.append(make_box("Fountain_BeaconGlow", (0.28, 0.28, 0.30), loc=(0, 0, 4.28), mat="Mat_AmberEmissive", bevel=0.010))
    for cx in (-0.17, 0.17):
        for cy in (-0.17, 0.17):
            objs.append(make_box(f"Fountain_CageBar_{cx}_{cy}", (0.03, 0.03, 0.34), loc=(cx, cy, 4.28), mat="Mat_MetalDark"))
    objs.append(make_pyramid_roof("Fountain_BeaconCap", 0.48, 0.48, 0.22, loc=(0, 0, 4.44), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Marktbrunnen.fbx"))


# ---------------------------------------------------------------------------
# 2. Landmark_MarketStall.fbx — Modular Altstadt Market Stall (v4)
# ---------------------------------------------------------------------------

def _build_market_stall_frame(objs, prefix="Stall", canopy_two_tone=False):
    # Grounded base skids + rear horizontal tie
    for px in (-1.52, 1.52):
        objs.append(make_box(f"{prefix}_Skid_{px}", (0.12, 1.24, 0.08), loc=(px, 0.0, 0.04), mat="Mat_WoodWeathered", bevel=0.008))
    # Framed counter (sturdy waist-high cover & loot surface)
    objs.append(make_box(f"{prefix}_CounterBody", (3.16, 0.96, 0.86), loc=(0, 0.02, 0.49), mat="Mat_WoodWeathered", bevel=0.015))
    objs.append(make_box(f"{prefix}_KickPlate", (3.20, 1.00, 0.12), loc=(0, 0.02, 0.10), mat="Mat_MetalDark", bevel=0.008))
    objs.append(make_box(f"{prefix}_CounterTop", (3.36, 1.18, 0.075), loc=(0, 0.05, 0.955), mat="Mat_Trim_WarmWood", bevel=0.014))
    # Decorative vertical front panel slats
    for sx in (-1.20, -0.60, 0.0, 0.60, 1.20):
        objs.append(make_box(f"{prefix}_FrontBatten_{sx}", (0.06, 0.04, 0.68), loc=(sx, 0.51, 0.52), mat="Mat_Trim_WarmWood", bevel=0.006))
    # 4 corner timber posts (taller at rear for sloped awning)
    for px in (-1.54, 1.54):
        objs.append(make_box(f"{prefix}_PostF_{px}", (0.11, 0.11, 2.26), loc=(px, 0.48, 1.13), mat="Mat_WoodWeathered", bevel=0.010))
        objs.append(make_box(f"{prefix}_PostR_{px}", (0.11, 0.11, 2.58), loc=(px, -0.48, 1.29), mat="Mat_WoodWeathered", bevel=0.010))
        # Metal base shoe brackets
        objs.append(make_box(f"{prefix}_ShoeF_{px}", (0.14, 0.14, 0.12), loc=(px, 0.48, 0.10), mat="Mat_Trim_Zinc", bevel=0.005))
        objs.append(make_box(f"{prefix}_ShoeR_{px}", (0.14, 0.14, 0.12), loc=(px, -0.48, 0.10), mat="Mat_Trim_Zinc", bevel=0.005))
        # Side eaves rafters & diagonal knee braces (Kopfbänder)
        objs.append(make_box(f"{prefix}_Rafter_{px}", (0.09, 2.24, 0.09), loc=(px, 0.06, 2.42), rot=(-0.27, 0.0, 0.0), mat="Mat_WoodWeathered", bevel=0.008))
        objs.append(make_box(f"{prefix}_BraceF_{px}", (0.075, 0.52, 0.075), loc=(px, 0.24, 1.98), rot=(-0.78, 0.0, 0.0), mat="Mat_Trim_WarmWood", bevel=0.006))
        objs.append(make_box(f"{prefix}_BraceR_{px}", (0.075, 0.52, 0.075), loc=(px, -0.24, 2.22), rot=(0.78, 0.0, 0.0), mat="Mat_Trim_WarmWood", bevel=0.006))
    # Rear upper backboard / plank apron & horizontal purlins
    objs.append(make_box(f"{prefix}_BackPanel", (3.18, 0.06, 0.64), loc=(0.0, -0.50, 2.18), mat="Mat_WoodWeathered", bevel=0.008))
    objs.append(make_box(f"{prefix}_BackTrim", (3.24, 0.09, 0.07), loc=(0.0, -0.50, 1.84), mat="Mat_Trim_WarmWood", bevel=0.006))
    for py, pz in ((-0.88, 2.67), (0.02, 2.43), (0.94, 2.18)):
        objs.append(make_box(f"{prefix}_Purlin_{py:.2f}", (3.62, 0.075, 0.075), loc=(0.0, py, pz), rot=(-0.27, 0.0, 0.0), mat="Mat_WoodWeathered", bevel=0.006))
    # Front ridge knee braces
    for px in (-1.20, 1.20):
        sign = -1.0 if px < 0 else 1.0
        objs.append(make_box(f"{prefix}_FrontKnee_{px}", (0.50, 0.07, 0.07), loc=(px, 0.48, 2.02), rot=(0.0, sign * 0.78, 0.0), mat="Mat_Trim_WarmWood", bevel=0.005))

    # Sloped weathered canvas awning (either single-tone or vintage striped 5-panel variant)
    if not canopy_two_tone:
        objs.append(make_box(f"{prefix}_Awning", (3.82, 2.26, 0.07), loc=(0.0, 0.06, 2.48), rot=(-0.27, 0.0, 0.0), mat="Mat_Sandbag", bevel=0.015))
    else:
        for i in range(5):
            sx = -1.52 + i * 0.76
            amat = "Mat_Sandbag" if i % 2 == 0 else "Mat_Plaster_OldTownCream"
            objs.append(make_box(f"{prefix}_AwningStripe_{i}", (0.76, 2.26, 0.075), loc=(sx, 0.06, 2.48), rot=(-0.27, 0.0, 0.0), mat=amat, bevel=0.012))
        objs.append(make_box(f"{prefix}_AwningAccentTrim", (3.84, 0.14, 0.05), loc=(0.0, 1.12, 2.15), mat="Mat_QuarantineYellow", bevel=0.006))
    # Front & rear draped canvas valance flaps
    objs.append(make_box(f"{prefix}_ValanceF", (3.82, 0.05, 0.28), loc=(0.0, 1.16, 2.06), mat="Mat_Sandbag", bevel=0.008))
    objs.append(make_box(f"{prefix}_ValanceR", (3.82, 0.05, 0.20), loc=(0.0, -1.04, 2.66), mat="Mat_Sandbag", bevel=0.008))


def build_market_stall(out_dir):
    clear_scene()
    objs = []
    _build_market_stall_frame(objs, prefix="Stall", canopy_two_tone=False)
    export_fbx(objs, os.path.join(out_dir, "Landmark_MarketStall.fbx"))


# ---------------------------------------------------------------------------
# 3. Landmark_MarketStall_Goods.fbx — Variant with Side Crates, Sacks & Sign
# ---------------------------------------------------------------------------

def _make_crate(objs, name, loc, size=(0.56, 0.42, 0.34), rot=(0, 0, 0), mat="Mat_WoodWeathered"):
    sx, sy, sz = size
    objs.append(make_box(f"{name}_Core", (sx, sy, sz), loc=loc, rot=rot, mat=mat, bevel=0.012))
    objs.append(make_box(f"{name}_BandT", (sx + 0.03, sy + 0.03, 0.05), loc=(loc[0], loc[1], loc[2] + sz * 0.36), rot=rot, mat="Mat_Trim_WarmWood", bevel=0.005))
    objs.append(make_box(f"{name}_BandB", (sx + 0.03, sy + 0.03, 0.05), loc=(loc[0], loc[1], loc[2] - sz * 0.36), rot=rot, mat="Mat_Trim_WarmWood", bevel=0.005))


def build_market_stall_goods(out_dir):
    clear_scene()
    objs = []
    _build_market_stall_frame(objs, prefix="StallGoods", canopy_two_tone=True)
    # Flanking side display shelves + stacked wooden crates on ground
    objs.append(make_box("Goods_SideRackL", (0.62, 0.88, 0.06), loc=(-1.92, 0.05, 0.56), mat="Mat_WoodWeathered", bevel=0.008))
    objs.append(make_box("Goods_SideRackLegL", (0.08, 0.82, 0.56), loc=(-2.18, 0.05, 0.28), mat="Mat_WoodWeathered", bevel=0.006))
    _make_crate(objs, "Goods_CrateGroundL1", (-1.94, 0.14, 0.18), size=(0.54, 0.44, 0.36), rot=(0, 0, 0.10))
    _make_crate(objs, "Goods_CrateGroundL2", (-1.92, -0.02, 0.76), size=(0.48, 0.40, 0.34), rot=(0, 0, -0.08), mat="Mat_Trim_WarmWood")
    _make_crate(objs, "Goods_CrateGroundR1", (1.96, 0.08, 0.20), size=(0.58, 0.46, 0.40), rot=(0, 0, -0.14))
    _make_crate(objs, "Goods_CrateGroundR2", (1.94, 0.06, 0.55), size=(0.46, 0.38, 0.30), rot=(0, 0, 0.18), mat="Mat_Trim_WarmWood")
    # Countertop display crates + burlap grain sacks
    _make_crate(objs, "Goods_TopCrateL", (-0.98, 0.04, 1.13), size=(0.64, 0.48, 0.28), rot=(-0.14, 0, 0.04))
    _make_crate(objs, "Goods_TopCrateM", (-0.18, -0.04, 1.12), size=(0.56, 0.44, 0.26), rot=(-0.12, 0, -0.05), mat="Mat_Trim_WarmWood")
    objs.append(make_cyl("Goods_Sack1", 0.20, 0.13, 0.44, 10, loc=(0.82, 0.02, 1.21), rot=(0.06, 0.08, 0.0), mat="Mat_Sandbag", bevel=0.03))
    objs.append(make_cyl("Goods_Sack2", 0.18, 0.11, 0.36, 10, loc=(1.18, -0.06, 1.17), rot=(-0.08, -0.12, 0.0), mat="Mat_Sandbag", bevel=0.03))
    objs.append(make_cyl("Goods_SackGround", 0.24, 0.16, 0.52, 10, loc=(1.96, -0.34, 0.26), mat="Mat_Sandbag", bevel=0.03))
    # Side menu / price chalkboard + hanging wrought-iron stall lantern
    objs.append(make_box("Goods_SignFrame", (0.06, 0.62, 0.78), loc=(1.62, 0.48, 1.46), mat="Mat_Trim_WarmWood", bevel=0.008))
    objs.append(make_box("Goods_SignBoard", (0.08, 0.52, 0.68), loc=(1.62, 0.48, 1.46), mat="Mat_WindowDark"))
    objs.append(make_cyl("Goods_LampChain", 0.015, 0.015, 0.24, 6, loc=(0.0, 0.88, 2.04), mat="Mat_MetalDark"))
    objs.append(make_box("Goods_LampBody", (0.16, 0.16, 0.22), loc=(0.0, 0.88, 1.84), mat="Mat_AmberEmissive", bevel=0.008))
    objs.append(make_pyramid_roof("Goods_LampCap", 0.24, 0.24, 0.10, loc=(0.0, 0.88, 1.94), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_MarketStall_Goods.fbx"))


# ---------------------------------------------------------------------------
# 4. Landmark_TownWall_Segment.fbx — 10m Historic Nordwall Town Wall
# ---------------------------------------------------------------------------

def build_town_wall_segment(out_dir):
    clear_scene()
    objs = []
    # Battered granite foundation plinth + main stone wall + belt molding
    objs.append(make_box("TownWall_Plinth", (10.0, 1.42, 0.76), loc=(0, 0, 0.38), mat="Mat_CurbGranite", bevel=0.035))
    objs.append(make_box("TownWall_Main", (10.0, 1.04, 2.58), loc=(0, 0, 1.98), mat="Mat_Concrete", bevel=0.030))
    objs.append(make_box("TownWall_Belt", (10.08, 1.20, 0.16), loc=(0, 0, 2.86), mat="Mat_CurbGranite", bevel=0.018))
    objs.append(make_box("TownWall_Cap", (10.16, 1.28, 0.16), loc=(0, 0, 3.28), mat="Mat_RoofSlate", bevel=0.020))

    # 3 stepped outer masonry buttresses (Strebepfeiler) facing +Y (outside)
    for bx in (-4.45, 0.0, 4.45):
        objs.append(make_box(f"Buttress_Base_{bx}", (0.76, 0.62, 1.32), loc=(bx, 0.72, 0.66), mat="Mat_CurbGranite", bevel=0.025))
        objs.append(make_box(f"Buttress_Slope1_{bx}", (0.80, 0.68, 0.14), loc=(bx, 0.72, 1.34), rot=(0.24, 0, 0), mat="Mat_RoofSlate", bevel=0.015))
        objs.append(make_box(f"Buttress_Mid_{bx}", (0.64, 0.44, 1.36), loc=(bx, 0.64, 2.02), mat="Mat_Concrete", bevel=0.020))
        objs.append(make_box(f"Buttress_Cap_{bx}", (0.70, 0.52, 0.14), loc=(bx, 0.64, 2.74), rot=(0.24, 0, 0), mat="Mat_RoofSlate", bevel=0.015))

    # Rear Wehrgang timber walkway + stone corbel brackets (Konsolen) facing -Y
    for kx in (-4.2, -2.8, -1.4, 0.0, 1.4, 2.8, 4.2):
        objs.append(make_box(f"Corbel_Top_{kx}", (0.24, 0.58, 0.18), loc=(kx, -0.76, 2.48), mat="Mat_CurbGranite", bevel=0.014))
        objs.append(make_box(f"Corbel_Low_{kx}", (0.20, 0.36, 0.22), loc=(kx, -0.66, 2.28), mat="Mat_CurbGranite", bevel=0.012))
    objs.append(make_box("Wehrgang_Deck", (10.0, 0.88, 0.14), loc=(0, -0.94, 2.64), mat="Mat_WoodWeathered", bevel=0.014))
    objs.append(make_box("Wehrgang_RailTop", (10.0, 0.08, 0.08), loc=(0, -1.32, 3.52), mat="Mat_WoodWeathered", bevel=0.008))
    for rx in (-4.6, -2.3, 0.0, 2.3, 4.6):
        objs.append(make_box(f"Wehrgang_RailPost_{rx}", (0.09, 0.09, 0.88), loc=(rx, -1.32, 3.12), mat="Mat_WoodWeathered", bevel=0.008))

    # 5 crenellated stone merlons (Zinnen) with slate saddle caps & embrasure slits
    for i, cx in enumerate((-4.0, -2.0, 0.0, 2.0, 4.0)):
        objs.append(make_box(f"Merlon_{i}", (1.18, 0.86, 0.82), loc=(cx, 0.10, 3.74), mat="Mat_Concrete", bevel=0.024))
        objs.append(make_box(f"Merlon_Cap_{i}", (1.28, 0.98, 0.14), loc=(cx, 0.10, 4.20), mat="Mat_RoofSlate", bevel=0.016))
        if i % 2 == 1:
            objs.append(make_box(f"Merlon_Slit_{i}", (0.14, 0.90, 0.38), loc=(cx, 0.10, 3.78), mat="Mat_WindowDark"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_TownWall_Segment.fbx"))


# ---------------------------------------------------------------------------
# 5. Landmark_Rathaus_SteepGableClock.fbx — building_altstadt_rathaus
#    20x14m (ox=-10, oz=-7), 2F (roofY=7.0m), frontSide=S (rec. bay x=2..7 -> uz=-5.0)
#    D_EXT Arkaden-Portal at (5,1) S -> ux=+1.0, uz=-5.0 (keep ux in [0.0, 2.0] clear!)
# ---------------------------------------------------------------------------

def build_rathaus_steep_gable_clock(out_dir):
    clear_scene()
    objs = []
    # Arcade portico roof & cornice spanning the recessed South market bay (ux in [-6.0, +6.0], uz in [-6.95, -4.92])
    objs.append(make_ubox("Rathaus_ArcadeDeck", (11.96, 0.26, 2.08), uloc=(0.0, 3.12, -5.94), mat="Mat_Concrete", bevel=0.025))
    objs.append(make_ubox("Rathaus_ArcadeFascia", (12.04, 0.34, 0.16), uloc=(0.0, 3.24, -6.92), mat="Mat_CurbGranite", bevel=0.018))
    objs.append(make_ubox("Rathaus_ArcadeCoping", (12.10, 0.08, 2.16), uloc=(0.0, 3.32, -5.96), mat="Mat_RoofSlate", bevel=0.012))
    # Wrought-iron balcony balustrade along top of arcade (stays below F1 window sills ~4.45m)
    objs.append(make_ubox("Rathaus_BalconyTopRail", (11.6, 0.06, 0.06), uloc=(0.0, 4.18, -6.84), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_ubox("Rathaus_BalconyMidRail", (11.6, 0.04, 0.04), uloc=(0.0, 3.74, -6.84), mat="Mat_MetalDark", bevel=0.004))
    for bx in (-5.6, -4.2, -2.8, -1.4, 0.0, 1.4, 2.8, 4.2, 5.6):
        objs.append(make_ubox(f"Rathaus_BalconyPost_{bx:.1f}", (0.07 if abs(bx) > 5.0 else 0.045, 0.84, 0.07 if abs(bx) > 5.0 else 0.045), uloc=(bx, 3.76, -6.84), mat="Mat_MetalDark", bevel=0.005))

    # 4 granite arcade piers framing Arkaden-Portal at ux=+1.0 (door spans [0.0, +2.0] -> piers clear at -0.35 & +2.35!)
    for idx, px in enumerate((-5.55, -0.35, 2.35, 5.55)):
        objs.append(make_ubox(f"Rathaus_PierBase_{idx}", (0.50, 0.36, 0.50), uloc=(px, 0.18, -6.74), mat="Mat_CurbGranite", bevel=0.018))
        objs.append(make_ubox(f"Rathaus_PierShaft_{idx}", (0.36, 2.48, 0.36), uloc=(px, 1.60, -6.74), mat="Mat_Plaster_OldTownCream", bevel=0.018))
        objs.append(make_ubox(f"Rathaus_PierCap_{idx}", (0.48, 0.18, 0.48), uloc=(px, 2.91, -6.74), mat="Mat_CurbGranite", bevel=0.016))
    # Decorative arch spandrel lintels + twin iron entry lanterns flanking portal
    for lx in (-0.35, 2.35):
        objs.append(make_ubox(f"Rathaus_LampArm_{lx:.2f}", (0.05, 0.05, 0.30), uloc=(lx, 2.42, -7.06), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"Rathaus_LampBody_{lx:.2f}", (0.18, 0.28, 0.18), uloc=(lx, 2.30, -7.18), mat="Mat_AmberEmissive", bevel=0.008))
        objs.append(make_ubox(f"Rathaus_LampCap_{lx:.2f}", (0.24, 0.08, 0.24), uloc=(lx, 2.46, -7.18), mat="Mat_MetalDark", bevel=0.006))

    # Steep Historic Altstadt Treppengiebel (Stepped Gable) rising on South wall (uz=-5.0)
    z_g = -5.12
    steps = [
        (7.4, 2.0, 7.80),
        (6.0, 1.4, 9.45),
        (4.6, 1.4, 10.80),
        (3.2, 1.4, 12.15),
        (1.8, 1.3, 13.45),
    ]
    for si, (sw, sh, sy) in enumerate(steps):
        objs.append(make_ubox(f"Rathaus_GableStep_{si}", (sw, sh, 0.72), uloc=(0.0, sy, z_g), mat="Mat_Plaster_OldTownCream", bevel=0.025))
        objs.append(make_ubox(f"Rathaus_GableCap_{si}", (sw + 0.18, 0.16, 0.88), uloc=(0.0, sy + sh * 0.5 + 0.04, z_g), mat="Mat_CurbGranite", bevel=0.018))
    # Decorative clinker corner pilasters flanking gable
    for gx in (-3.65, 3.65):
        objs.append(make_ubox(f"Rathaus_GablePilaster_{gx:.1f}", (0.34, 2.15, 0.82), uloc=(gx, 7.85, z_g), mat="Mat_ClinkerBrick", bevel=0.02))
    # Ridge gable roof tie bridging stepped front into the main pitched roof
    objs.append(make_gable_prism("Rathaus_GableRoofTie", 6.8, 6.1, 4.1, loc=u2b(0.0, 7.15, -2.1), ridge_along_y=True, mat="Mat_RoofTiles_Terracotta"))
    # Gilded/amber illuminated gable clock facing South (+Y in Blender)
    make_clock_face(objs, "Rathaus_GableClock", loc=u2b(0.0, 10.65, z_g - 0.36), radius=0.86, normal_axis='+Y')

    # Monumental Rathaus Clocktower / Belfry rising from main ridge (ux=0, uz=+1.0, total height > 20m!)
    tc = (0.0, 1.0)
    objs.append(make_ubox("Belfry_Shaft", (3.44, 6.0, 3.44), uloc=(tc[0], 10.2, tc[1]), mat="Mat_Plaster_OldTownCream", bevel=0.035))
    for qx in (-1.68, 1.68):
        for qz in (-1.68, 1.68):
            objs.append(make_ubox(f"Belfry_Quoin_{qx:.1f}_{qz:.1f}", (0.28, 6.02, 0.28), uloc=(tc[0] + qx, 10.2, tc[1] + qz), mat="Mat_CurbGranite", bevel=0.018))
    objs.append(make_ubox("Belfry_Cornice", (4.02, 0.36, 4.02), uloc=(tc[0], 13.34, tc[1]), mat="Mat_CurbGranite", bevel=0.025))
    # 4-sided illuminated tower clocks
    make_clock_face(objs, "Belfry_Clock_S", loc=u2b(tc[0], 11.75, tc[1] - 1.72), radius=0.78, normal_axis='+Y')
    make_clock_face(objs, "Belfry_Clock_N", loc=u2b(tc[0], 11.75, tc[1] + 1.72), radius=0.78, normal_axis='-Y')
    make_clock_face(objs, "Belfry_Clock_E", loc=u2b(tc[0] + 1.72, 11.75, tc[1]), radius=0.78, normal_axis='-X')
    make_clock_face(objs, "Belfry_Clock_W", loc=u2b(tc[0] - 1.72, 11.75, tc[1]), radius=0.78, normal_axis='+X')
    # Bell lantern with corner posts, dark louver openings & internal brass/amber bell
    objs.append(make_ubox("Belfry_LanternCore", (1.96, 1.85, 1.96), uloc=(tc[0], 14.42, tc[1]), mat="Mat_WindowDark"))
    for px in (-1.08, 1.08):
        for pz in (-1.08, 1.08):
            objs.append(make_ubox(f"Belfry_LanternPost_{px:.1f}_{pz:.1f}", (0.34, 1.92, 0.34), uloc=(tc[0] + px, 14.46, tc[1] + pz), mat="Mat_CurbGranite", bevel=0.016))
    objs.append(make_cyl("Belfry_Bell", 0.42, 0.24, 0.68, 12, loc=u2b(tc[0], 14.55, tc[1]), mat="Mat_AmberEmissive"))
    objs.append(make_ubox("Belfry_LanternCap", (2.82, 0.24, 2.82), uloc=(tc[0], 15.52, tc[1]), mat="Mat_Trim_Zinc", bevel=0.02))
    # Steep octagonal slate spire + orb + weathervane finial
    objs.append(make_cyl("Belfry_Spire", 1.38, 0.09, 3.35, 8, loc=u2b(tc[0], 17.28, tc[1]), mat="Mat_RoofSlate"))
    objs.append(make_cyl("Belfry_FinialPole", 0.045, 0.032, 1.65, 8, loc=u2b(tc[0], 19.65, tc[1]), mat="Mat_MetalDark"))
    objs.append(make_cyl("Belfry_Orb", 0.18, 0.18, 0.26, 10, loc=u2b(tc[0], 19.22, tc[1]), mat="Mat_AmberEmissive", bevel=0.06))
    objs.append(make_ubox("Belfry_Weathervane", (0.76, 0.26, 0.04), uloc=(tc[0] + 0.30, 20.12, tc[1]), mat="Mat_MetalDark", bevel=0.004))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Rathaus_SteepGableClock.fbx"))


# ---------------------------------------------------------------------------
# 6. Landmark_Grundschule_PortalClock.fbx — building_grundschule
#    24x14m (ox=-12, oz=-7), 2F (roofY=7.0m), frontSide=S (rec. bay x=4..7 -> uz=-5.0)
#    D_EXT Haupteingang at (5,1) S -> ux=-1.0, uz=-5.0 (keep ux in [-2.0, 0.0] clear!)
#    REQUIRED: separate mesh named SchoolSign_Face with Mat_SignSchule & [0..1] planar UVs
# ---------------------------------------------------------------------------

def build_grundschule_portal_clock(out_dir):
    clear_scene()
    objs = []
    cx = -1.0  # centered on Haupteingang at (5,1)
    # Granite entrance step & portico roof extending from recessed z=1 wall (-5.0) to front (-7.12)
    objs.append(make_ubox("Portico_Step", (5.40, 0.10, 2.28), uloc=(cx, 0.05, -6.08), mat="Mat_CurbGranite", bevel=0.016))
    objs.append(make_ubox("Portico_Roof", (5.60, 0.34, 2.24), uloc=(cx, 2.98, -6.02), mat="Mat_Concrete", bevel=0.028))
    objs.append(make_ubox("Portico_RoofCap", (5.82, 0.10, 2.40), uloc=(cx, 3.18, -6.06), mat="Mat_RoofSlate", bevel=0.018))
    objs.append(make_gable_prism("Portico_Pediment", 5.56, 2.10, 0.72, loc=u2b(cx, 3.22, -5.98), ridge_along_y=True, mat="Mat_RoofSlate"))

    # Twin monumental clinker/concrete pillars flanking Haupteingang (clear opening = 4.0m)
    for px in (cx - 2.28, cx + 2.28):
        objs.append(make_ubox(f"Portico_Base_{px:.2f}", (0.56, 0.36, 0.56), uloc=(px, 0.18, -6.82), mat="Mat_CurbGranite", bevel=0.020))
        objs.append(make_ubox(f"Portico_Pillar_{px:.2f}", (0.40, 2.44, 0.40), uloc=(px, 1.56, -6.82), mat="Mat_ClinkerBrick", bevel=0.018))
        objs.append(make_ubox(f"Portico_Cap_{px:.2f}", (0.54, 0.18, 0.54), uloc=(px, 2.84, -6.82), mat="Mat_CurbGranite", bevel=0.015))
        objs.append(make_ubox(f"Portico_LampHousing_{px:.2f}", (0.22, 0.32, 0.22), uloc=(px, 2.36, -7.12), mat="Mat_MetalDark", bevel=0.010))
        objs.append(make_ubox(f"Portico_LampGlow_{px:.2f}", (0.14, 0.22, 0.14), uloc=(px, 2.36, -7.16), mat="Mat_AmberEmissive"))

    # MANDATORY SchoolSign_Face (separate mesh object, Mat_SignSchule, exact [0..1] planar UVs facing South/+Y)
    objs.append(make_ubox("SchoolSign_Frame", (4.18, 0.94, 0.18), uloc=(cx, 3.44, -7.14), mat="Mat_MetalDark", bevel=0.018))
    objs.append(make_sign_box("SchoolSign_Face", (4.00, 0.06, 0.78), loc=u2b(cx, 3.44, -7.24), face_axis='+Y', mat="Mat_SignSchule"))

    # Clinker rooftop clock turret centered on main hip roof (x=0..11, z=1..6 -> ux=0.0, uz=+1.0)
    objs.append(make_ubox("ClockTurret_Collar", (3.72, 1.25, 3.72), uloc=(0.0, 7.65, 1.0), mat="Mat_RoofSlate", bevel=0.03))
    objs.append(make_ubox("ClockTurret_Base", (3.32, 3.65, 3.32), uloc=(0.0, 9.95, 1.0), mat="Mat_ClinkerBrick", bevel=0.03))
    for qx in (-1.62, 1.62):
        for qz in (-1.62, 1.62):
            objs.append(make_ubox(f"ClockTurret_Quoin_{qx:.1f}_{qz:.1f}", (0.24, 3.66, 0.24), uloc=(qx, 9.95, 1.0 + qz), mat="Mat_CurbGranite", bevel=0.015))
    objs.append(make_ubox("ClockTurret_Cornice", (3.78, 0.24, 3.78), uloc=(0.0, 11.86, 1.0), mat="Mat_CurbGranite", bevel=0.02))
    # 4-sided school clocks
    make_clock_face(objs, "SchoolClock_S", loc=u2b(0.0, 10.65, 1.0 - 1.66), radius=0.72, normal_axis='+Y')
    make_clock_face(objs, "SchoolClock_N", loc=u2b(0.0, 10.65, 1.0 + 1.66), radius=0.72, normal_axis='-Y')
    make_clock_face(objs, "SchoolClock_E", loc=u2b(1.66, 10.65, 1.0), radius=0.72, normal_axis='-X')
    make_clock_face(objs, "SchoolClock_W", loc=u2b(-1.66, 10.65, 1.0), radius=0.72, normal_axis='+X')
    # Steep slate pyramidal turret cap + finial spire
    objs.append(make_pyramid_roof("ClockTurret_Roof", 3.92, 3.92, 2.55, loc=u2b(0.0, 11.98, 1.0), mat="Mat_RoofSlate"))
    objs.append(make_cyl("ClockTurret_Spire", 0.06, 0.03, 1.95, 8, loc=u2b(0.0, 15.42, 1.0), mat="Mat_MetalDark"))
    objs.append(make_cyl("ClockTurret_Orb", 0.16, 0.16, 0.22, 10, loc=u2b(0.0, 14.68, 1.0), mat="Mat_AmberEmissive", bevel=0.05))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Grundschule_PortalClock.fbx"))


# ---------------------------------------------------------------------------
# 7. Landmark_Turnhalle_RedCrossTriage.fbx — building_turnhalle_lazarett
#    24x36m (ox=-12, oz=-18), 1F modular base (roofY=3.5m), frontSide=E (ux=+12.0)
#    Raised sports-hall clerestory volume over gym_court (ux in [-12, +4], uz in [-18, +18], uy=3.5..6.35m)
#    D_EXT Haupteingang Turnhalle at (11,8) E -> ux=+12.0, uz=-1.0
#    D_EXT Not-OP Zufahrt at (11,1) E -> ux=+12.0, uz=-15.0
#    NO oversized Red Cross roof billboards — authentic German Schulturnhalle with
#    3D raised "TURNHALLE" fascia letters & subtle triage plaque by the doorway!
# ---------------------------------------------------------------------------

def _make_turnhalle_letters(objs, text: str, ux_face: float, uy_center: float, uz_left: float, char_h: float = 0.62, char_w: float = 0.44, spacing: float = 0.14, thick: float = 0.08, mat: str = "Mat_Plaster_OldTownCream"):
    """Builds crisp 3D extruded block letters reading left-to-right when viewed from East (+X) facing West (-X).
    In Unity's left-handed frame, looking along -X with +Y up gives RIGHT = +Z and LEFT = -Z."""
    glyphs = {
        "T": [(0.0, 0.84, 1.0, 0.16), (0.40, 0.0, 0.20, 0.84)],
        "U": [(0.0, 0.0, 0.20, 1.0), (0.80, 0.0, 0.20, 1.0), (0.20, 0.0, 0.60, 0.16)],
        "R": [(0.0, 0.0, 0.20, 1.0), (0.20, 0.84, 0.64, 0.16), (0.20, 0.45, 0.64, 0.15), (0.78, 0.50, 0.20, 0.44)],
        "N": [(0.0, 0.0, 0.20, 1.0), (0.80, 0.0, 0.20, 1.0)],
        "H": [(0.0, 0.0, 0.20, 1.0), (0.80, 0.0, 0.20, 1.0), (0.20, 0.43, 0.60, 0.16)],
        "A": [(0.0, 0.0, 0.20, 0.90), (0.80, 0.0, 0.20, 0.90), (0.14, 0.84, 0.72, 0.16), (0.20, 0.34, 0.60, 0.15)],
        "L": [(0.0, 0.0, 0.20, 1.0), (0.20, 0.0, 0.80, 0.16)],
        "E": [(0.0, 0.0, 0.20, 1.0), (0.20, 0.84, 0.80, 0.16), (0.20, 0.43, 0.66, 0.15), (0.20, 0.0, 0.80, 0.16)],
    }
    uy_base = uy_center - char_h * 0.5
    cur_uz = uz_left
    for ci, ch in enumerate(text):
        rects = glyphs.get(ch, [])
        for ri, (rx, ry, rw, rh) in enumerate(rects):
            w_z = rw * char_w
            h_y = rh * char_h
            # Standing at +X looking -X (Unity left-handed): LEFT is -Z, RIGHT is +Z!
            center_z = cur_uz + (rx + rw * 0.5) * char_w
            center_y = uy_base + (ry + rh * 0.5) * char_h
            objs.append(make_ubox(
                f"Turnhalle_Letter_{ci}_{ch}_{ri}",
                (thick, h_y, w_z),
                uloc=(ux_face, center_y, center_z),
                mat=mat,
                bevel=0.008,
            ))
        if ch == "N":
            # Smooth angled diagonal bar from top-left (0.12, 0.94) to bottom-right (0.88, 0.06)
            dx_z = 0.74 * char_w
            dy_y = 0.86 * char_h
            diag_len = math.hypot(dx_z, dy_y)
            ang = math.atan2(dx_z, dy_y)
            # In Blender, make_ubox maps (thick, h_y, w_z) -> (thick, w_z, h_y); rotating around Blender X tilts Y toward Z
            objs.append(make_box(
                f"Turnhalle_Letter_{ci}_N_diag",
                (thick, 0.19 * char_w, diag_len),
                loc=u2b(ux_face, uy_base + 0.50 * char_h, cur_uz + 0.50 * char_w),
                rot=(-ang, 0.0, 0.0),
                mat=mat,
                bevel=0.008,
            ))
        elif ch == "R":
            # Crisp diagonal leg from (0.52, 0.48) to (0.90, 0.0)
            dx_z = 0.36 * char_w
            dy_y = 0.48 * char_h
            diag_len = math.hypot(dx_z, dy_y)
            ang = math.atan2(dx_z, dy_y)
            objs.append(make_box(
                f"Turnhalle_Letter_{ci}_R_leg",
                (thick, 0.20 * char_w, diag_len),
                loc=u2b(ux_face, uy_base + 0.24 * char_h, cur_uz + 0.72 * char_w),
                rot=(-ang, 0.0, 0.0),
                mat=mat,
                bevel=0.008,
            ))
        cur_uz += (char_w + spacing)


def build_turnhalle_red_cross_triage(out_dir):
    clear_scene()
    objs = []

    # 1. Raised German Schulturnhalle clerestory upper hall volume over gym_court (ux in [-12, +4], uz in [-18, +18])
    #    Raises the sports hall roof from 3.5m to 6.35m while lower side wing (ux in [+4, +12]) stays 3.5m!
    hall_cx = -4.0
    hall_w = 16.08
    hall_d = 36.08
    # Brick lower band (uy = 3.45..4.15)
    objs.append(make_ubox("GymHall_ClinkerBand", (hall_w, 0.72, hall_d), uloc=(hall_cx, 3.80, 0.0), mat="Mat_ClinkerBrick", bevel=0.02))
    # Recessed translucent-dark clerestory ribbon windows along East/West/North/South walls (uy = 4.16..5.32)
    objs.append(make_ubox("GymHall_ClerestoryCore", (hall_w - 0.34, 1.18, hall_d - 0.34), uloc=(hall_cx, 4.74, 0.0), mat="Mat_WindowDark"))
    # Vertical dark-steel window mullions every 3.0m along East/West + every 3.2m along North/South
    for mz in (-17.6, -14.4, -11.2, -8.0, -4.8, -1.6, 1.6, 4.8, 8.0, 11.2, 14.4, 17.6):
        for sx in (-12.02, 4.02):
            objs.append(make_ubox(f"GymHall_MullionEW_{sx:.1f}_{mz:.1f}", (0.16, 1.24, 0.14), uloc=(sx, 4.74, mz), mat="Mat_MetalDark", bevel=0.008))
    for mx in (-11.6, -8.0, -4.0, 0.0, 3.6):
        for sz in (-18.02, 18.02):
            objs.append(make_ubox(f"GymHall_MullionNS_{mx:.1f}_{sz:.1f}", (0.14, 1.24, 0.16), uloc=(mx, 4.74, sz), mat="Mat_MetalDark", bevel=0.008))
    # Clerestory sill & lintel bands
    objs.append(make_ubox("GymHall_Sill", (hall_w + 0.18, 0.12, hall_d + 0.18), uloc=(hall_cx, 4.18, 0.0), mat="Mat_Trim_Zinc", bevel=0.012))
    objs.append(make_ubox("GymHall_UpperFascia", (hall_w + 0.24, 0.92, hall_d + 0.24), uloc=(hall_cx, 5.78, 0.0), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_ubox("GymHall_RoofDeck", (hall_w + 0.32, 0.22, hall_d + 0.32), uloc=(hall_cx, 6.26, 0.0), mat="Mat_Trim_Zinc", bevel=0.02))
    # Subtle sport-hall facade stripe along the upper fascia
    objs.append(make_ubox("GymHall_RoofStripeE", (0.08, 0.18, hall_d + 0.20), uloc=(4.12, 5.50, 0.0), mat="Mat_QuarantineYellow", bevel=0.006))
    objs.append(make_ubox("GymHall_RoofStripeW", (0.08, 0.18, hall_d + 0.20), uloc=(-12.12, 5.50, 0.0), mat="Mat_QuarantineYellow", bevel=0.006))

    # Crisp roof-edge coping on lower East side wing (ux in [+4, +12], uz in [-18, +18], uy=3.5m)
    objs.append(make_ubox("SideWing_CopingE", (0.30, 0.14, 36.24), uloc=(12.04, 3.56, 0.0), mat="Mat_Trim_Zinc", bevel=0.012))
    objs.append(make_ubox("SideWing_CopingN", (8.24, 0.14, 0.30), uloc=(8.0, 3.56, 18.04), mat="Mat_Trim_Zinc", bevel=0.012))
    objs.append(make_ubox("SideWing_CopingS", (8.24, 0.14, 0.30), uloc=(8.0, 3.56, -18.04), mat="Mat_Trim_Zinc", bevel=0.012))

    # 2. Main East Foyer Entrance Canopy (centered on Haupteingang ux=+12.0, uz=-1.0, clear height 2.86m)
    objs.append(make_ubox("Gym_CanopyDeck", (2.75, 0.24, 7.60), uloc=(13.38, 3.00, -1.0), mat="Mat_MetalDark", bevel=0.020))
    objs.append(make_ubox("Gym_CanopyCoping", (2.86, 0.07, 7.72), uloc=(13.40, 3.16, -1.0), mat="Mat_Trim_Zinc", bevel=0.010))
    objs.append(make_ubox("Gym_CanopyFasciaTrim", (0.10, 0.16, 7.64), uloc=(14.76, 3.02, -1.0), mat="Mat_Trim_Zinc", bevel=0.008))
    # Ribbed soffit beams & recessed entrance lamps
    for rz in (-3.8, -2.4, -1.0, 0.4, 1.8):
        objs.append(make_ubox(f"Gym_CanopyRib_{rz:.1f}", (2.52, 0.08, 0.09), uloc=(13.32, 2.85, rz), mat="Mat_MetalDark", bevel=0.005))
    for lz in (-2.8, -1.0, 0.8):
        objs.append(make_ubox(f"Gym_LightBox_{lz:.1f}", (0.30, 0.055, 0.96), uloc=(13.32, 2.86, lz), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_ubox(f"Gym_LightGlow_{lz:.1f}", (0.18, 0.025, 0.84), uloc=(13.32, 2.835, lz), mat="Mat_AmberEmissive"))
    # Anchored steel H-columns keeping Haupteingang (uz=-1.0) wide open
    for cz in (-4.40, 2.40):
        make_h_column(objs, f"Gym_HCol_{cz:.1f}", u2b(14.48, 0.0, cz)[:2], 2.90, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.22)
    # Corner zinc rainwater downspout along East facade
    objs.append(make_cyl("Gym_DownspoutN", 0.05, 0.05, 3.45, 10, loc=u2b(12.12, 1.72, 17.65), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("Gym_DownspoutS", 0.05, 0.05, 3.45, 10, loc=u2b(12.12, 1.72, -17.65), mat="Mat_Trim_Zinc"))

    # 3. Clean architectural 3D "TURNHALLE" fascia sign above Foyer (NO giant Red Cross billboards!)
    sign_w = 6.90
    objs.append(make_ubox("Turnhalle_SignBack", (0.20, 1.18, sign_w), uloc=(12.16, 4.18, -1.0), mat="Mat_MetalDark", bevel=0.020))
    objs.append(make_ubox("Turnhalle_SignTrimTop", (0.24, 0.07, sign_w + 0.08), uloc=(12.18, 4.80, -1.0), mat="Mat_Trim_Zinc", bevel=0.006))
    objs.append(make_ubox("Turnhalle_SignTrimBot", (0.24, 0.07, sign_w + 0.08), uloc=(12.18, 3.56, -1.0), mat="Mat_Trim_Zinc", bevel=0.006))
    # Rear steel brackets anchored to flat side-wing roof (uy=3.5m)
    for sz in (-3.6, -1.0, 1.6):
        objs.append(make_ubox(f"Turnhalle_SignPost_{sz:.1f}", (0.12, 1.15, 0.12), uloc=(11.98, 4.02, sz), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_ubox(f"Turnhalle_SignBrace_{sz:.1f}", (1.10, 0.09, 0.09), uloc=(11.45, 3.92, sz), urot=(0.0, 0.0, 0.72), mat="Mat_MetalDark", bevel=0.005))
    # 9 letters "TURNHALLE": total width = 9*0.44 + 8*0.14 = 5.08m -> centered at uz=-1.0 => uz_left = -1.0 - 2.54 = -3.54
    _make_turnhalle_letters(objs, "TURNHALLE", ux_face=12.28, uy_center=4.18, uz_left=-3.54, char_h=0.62, char_w=0.44, spacing=0.14, thick=0.08, mat="Mat_Plaster_OldTownCream")

    # Small, restrained emergency-triage notice plaque next to main entrance (NOT a hospital banner!)
    objs.append(make_ubox("TriageNote_Frame", (0.06, 0.64, 0.64), uloc=(12.06, 1.88, -3.55), mat="Mat_MetalDark", bevel=0.008))
    objs.append(make_ubox("TriageNote_Plate", (0.05, 0.54, 0.54), uloc=(12.09, 1.88, -3.55), mat="Mat_Plaster_OldTownCream", bevel=0.004))
    objs.append(make_ubox("TriageNote_CrossH", (0.04, 0.11, 0.34), uloc=(12.115, 1.88, -3.55), mat="Mat_EmissiveRedCross"))
    objs.append(make_ubox("TriageNote_CrossV", (0.04, 0.34, 0.11), uloc=(12.115, 1.88, -3.55), mat="Mat_EmissiveRedCross"))

    # 4. Cantilevered South ambulance bay awning over Not-OP Zufahrt (ux=+12.0, uz=-15.0, no columns blocking stretchers!)
    objs.append(make_ubox("NotOp_CanopyDeck", (1.90, 0.16, 3.20), uloc=(12.95, 2.94, -15.0), mat="Mat_MetalDark", bevel=0.016))
    objs.append(make_ubox("NotOp_HazardTrim", (0.10, 0.22, 3.24), uloc=(13.92, 2.96, -15.0), mat="Mat_QuarantineYellow", bevel=0.010))
    for az in (-16.35, -13.65):
        objs.append(make_ubox(f"NotOp_Bracket_{az:.2f}", (1.55, 0.09, 0.09), uloc=(12.68, 2.60, az), urot=(0.0, 0.0, 0.44), mat="Mat_MetalDark", bevel=0.005))

    # 5. 3 rooftop HVAC / ventilation units cleanly seated on the lower East wing roof (ux=7.8, uy=3.5m)
    for tag, vz in (("A", -9.5), ("B", 5.5), ("C", 13.0)):
        objs.append(make_ubox(f"Gym_VentSkid_{tag}", (1.80, 0.10, 2.06), uloc=(7.8, 3.58, vz), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_ubox(f"Gym_VentBody_{tag}", (1.60, 0.88, 1.88), uloc=(7.8, 4.06, vz), mat="Mat_Trim_Zinc" if tag != "B" else "Mat_Concrete", bevel=0.022))
        objs.append(make_cyl(f"Gym_VentFan_{tag}", 0.40, 0.40, 0.18, 14, loc=u2b(7.8, 4.58, vz), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_ubox("Gym_VentDuct", (0.34, 0.34, 22.8), uloc=(6.3, 3.84, 1.75), mat="Mat_Trim_Zinc", bevel=0.012))
    for tag, vz in (("A", -9.5), ("B", 5.5), ("C", 13.0)):
        objs.append(make_ubox(f"Gym_VentBranch_{tag}", (0.76, 0.30, 0.32), uloc=(6.72, 3.84, vz), mat="Mat_Trim_Zinc", bevel=0.010))

    # 6. Rooftop ventilation skylights / extraction cowls on raised sports-hall roof (uy=6.37m)
    for skz in (-11.0, 0.0, 11.0):
        objs.append(make_ubox(f"GymHall_SkylightFrame_{skz:.0f}", (3.20, 0.24, 4.40), uloc=(-4.0, 6.46, skz), mat="Mat_MetalDark", bevel=0.016))
        objs.append(make_ubox(f"GymHall_SkylightGlass_{skz:.0f}", (2.82, 0.18, 4.02), uloc=(-4.0, 6.54, skz), mat="Mat_WindowDark", bevel=0.012))

    export_fbx(objs, os.path.join(out_dir, "Landmark_Turnhalle_RedCrossTriage.fbx"))


# ---------------------------------------------------------------------------
# 8. Landmark_MarktApotheke_HistoricSign.fbx — building_markt_apotheke
#    16x12m (ox=-8, oz=-6), 2F (roofY=7.0m), frontSide=N (uz=+6.0 -> Blender -Y)
#    D_EXT Haupteingang at (2,5) N -> ux=-3.0, uz=+6.0
#    D_EXT Eck-Eingang at (0,4) W -> ux=-8.0, uz=+3.0
# ---------------------------------------------------------------------------

def build_markt_apotheke_historic_sign(out_dir):
    clear_scene()
    objs = []
    # Historic cantilevered North shopfront awning covering x=0..4 (ux in [-7.8, +2.6], uz in [+5.94, +7.56])
    objs.append(make_ubox("MarktApo_CanopyDeck", (10.40, 0.18, 1.62), uloc=(-2.60, 2.98, 6.75), mat="Mat_MetalDark", bevel=0.018))
    objs.append(make_ubox("MarktApo_CanopyRoofCap", (10.52, 0.08, 1.72), uloc=(-2.60, 3.12, 6.78), mat="Mat_Trim_Zinc", bevel=0.010))
    objs.append(make_ubox("MarktApo_Fascia", (10.44, 0.44, 0.14), uloc=(-2.60, 3.10, 7.56), mat="Mat_Plaster_OldTownCream", bevel=0.014))
    objs.append(make_ubox("MarktApo_FasciaTrimB", (10.50, 0.07, 0.18), uloc=(-2.60, 2.86, 7.58), mat="Mat_Trim_WarmWood", bevel=0.008))
    objs.append(make_ubox("MarktApo_FasciaTrimT", (10.50, 0.08, 0.20), uloc=(-2.60, 3.34, 7.58), mat="Mat_MetalDark", bevel=0.008))
    # Wall-anchored diagonal wrought-iron brackets (zero columns on narrow Altstadt sidewalk)
    for bx in (-7.2, -4.6, -1.6, 1.8):
        objs.append(make_ubox(f"MarktApo_BracketWall_{bx:.1f}", (0.10, 0.72, 0.06), uloc=(bx, 2.58, 6.02), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_ubox(f"MarktApo_BracketDiag_{bx:.1f}", (0.08, 0.08, 1.38), uloc=(bx, 2.58, 6.56), urot=(-0.48, 0.0, 0.0), mat="Mat_MetalDark", bevel=0.005))
    for lx in (-5.6, -3.0, -0.4):
        objs.append(make_ubox(f"MarktApo_SoffitLamp_{lx:.1f}", (0.64, 0.04, 0.24), uloc=(lx, 2.87, 6.76), mat="Mat_MetalDark", bevel=0.004))
        objs.append(make_ubox(f"MarktApo_SoffitGlow_{lx:.1f}", (0.52, 0.02, 0.14), uloc=(lx, 2.85, 6.76), mat="Mat_AmberEmissive"))

    # Backlit Apotheke fascia signboard facing North (Unity +Z -> Blender -Y)
    objs.append(make_ubox("MarktApo_SignBack", (4.84, 0.96, 0.16), uloc=(-2.60, 3.82, 7.52), mat="Mat_MetalDark", bevel=0.018))
    objs.append(make_sign_box("MarktApo_SignFace", (4.62, 0.06, 0.80), loc=u2b(-2.60, 3.82, 7.62), face_axis='-Y', mat="Mat_SignApotheke"))

    # Compact West corner awning over Eck-Eingang (ux=-8.0, uz=+3.0)
    objs.append(make_ubox("MarktApo_WestCanopy", (1.28, 0.16, 2.50), uloc=(-8.58, 2.98, 3.0), mat="Mat_MetalDark", bevel=0.016))
    objs.append(make_ubox("MarktApo_WestTrim", (0.10, 0.28, 2.56), uloc=(-9.22, 3.00, 3.0), mat="Mat_Trim_Zinc", bevel=0.008))
    for wz in (2.0, 4.0):
        objs.append(make_ubox(f"MarktApo_WestBrace_{wz:.1f}", (1.16, 0.07, 0.07), uloc=(-8.46, 2.60, wz), urot=(0.0, 0.0, -0.48), mat="Mat_MetalDark", bevel=0.005))

    # Historic wrought-iron Ausleger-Schild (hanging double-sided pharmacy sign) projecting North at ux=-0.2
    objs.append(make_ubox("Ausleger_WallPlate", (0.20, 0.72, 0.08), uloc=(-0.20, 4.38, 6.04), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_ubox("Ausleger_ArmTop", (0.07, 0.07, 1.38), uloc=(-0.20, 4.62, 6.69), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_ubox("Ausleger_ScrollDiag", (0.06, 0.06, 1.06), uloc=(-0.20, 4.32, 6.46), urot=(-0.62, 0.0, 0.0), mat="Mat_MetalDark", bevel=0.005))
    objs.append(make_ubox("Ausleger_Chain1", (0.03, 0.22, 0.03), uloc=(-0.20, 4.48, 6.66), mat="Mat_MetalDark"))
    objs.append(make_ubox("Ausleger_Chain2", (0.03, 0.22, 0.03), uloc=(-0.20, 4.48, 7.16), mat="Mat_MetalDark"))
    objs.append(make_ubox("Ausleger_Frame", (0.14, 0.92, 0.92), uloc=(-0.20, 3.96, 6.91), mat="Mat_MetalDark", bevel=0.018))
    objs.append(make_ubox("Ausleger_CrossV", (0.18, 0.66, 0.20), uloc=(-0.20, 3.96, 6.91), mat="Mat_EmissiveRedCross", bevel=0.005))
    objs.append(make_ubox("Ausleger_CrossH", (0.18, 0.20, 0.66), uloc=(-0.20, 3.96, 6.91), mat="Mat_EmissiveRedCross", bevel=0.005))

    # Corner NW glowing Red Cross beacon visible along Marktstraße and West street
    objs.append(make_ubox("CornerCross_Bracket", (0.58, 0.14, 0.12), uloc=(-7.30, 4.40, 6.32), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_ubox("CornerCross_Housing", (1.16, 1.16, 0.18), uloc=(-7.30, 4.40, 6.68), mat="Mat_MetalDark", bevel=0.020))
    objs.append(make_ubox("CornerCross_H", (0.82, 0.26, 0.24), uloc=(-7.30, 4.40, 6.68), mat="Mat_EmissiveRedCross", bevel=0.006))
    objs.append(make_ubox("CornerCross_V", (0.26, 0.82, 0.24), uloc=(-7.30, 4.40, 6.68), mat="Mat_EmissiveRedCross", bevel=0.006))

    # Small historic rooftop chimney & copper/zinc vent hood (2F terracotta roof)
    objs.append(make_ubox("MarktApo_Chimney", (0.88, 2.25, 0.88), uloc=(2.8, 9.25, -1.6), mat="Mat_ClinkerBrick", bevel=0.022))
    objs.append(make_ubox("MarktApo_ChimneyCap", (1.06, 0.16, 1.06), uloc=(2.8, 10.42, -1.6), mat="Mat_CurbGranite", bevel=0.016))
    objs.append(make_cyl("MarktApo_RoofVent", 0.24, 0.24, 0.72, 10, loc=u2b(-2.4, 9.10, 1.8), mat="Mat_Trim_Zinc"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_MarktApotheke_HistoricSign.fbx"))


# ---------------------------------------------------------------------------
# 9. Landmark_Kirche_BellTower.fbx — building_kirche_pfarrheim
#    20x14m (ox=-10, oz=-7), 2F (roofY=7.0m), frontSide=W (ux=-10.0 -> Blender +X)
#    D_EXT Hauptportal at (0,3) W -> ux=-10.0, uz=0.0 (keep uz in [-1.0, +1.0] clear!)
# ---------------------------------------------------------------------------

def build_kirche_bell_tower(out_dir):
    clear_scene()
    objs = []
    # Westwerk Hauptportal surround & slate-roofed entrance porch (clear of uz in [-1.0, +1.0])
    objs.append(make_ubox("Kirche_PortalStep", (1.56, 0.12, 3.60), uloc=(-10.72, 0.06, 0.0), mat="Mat_CurbGranite", bevel=0.018))
    for pz in (-1.34, 1.34):
        objs.append(make_ubox(f"Kirche_PortalPierBase_{pz:.2f}", (0.50, 0.44, 0.50), uloc=(-10.95, 0.22, pz), mat="Mat_CurbGranite", bevel=0.018))
        objs.append(make_ubox(f"Kirche_PortalPier_{pz:.2f}", (0.38, 2.46, 0.38), uloc=(-10.95, 1.62, pz), mat="Mat_Plaster_WarmSand", bevel=0.018))
        objs.append(make_ubox(f"Kirche_PortalCap_{pz:.2f}", (0.48, 0.18, 0.48), uloc=(-10.95, 2.90, pz), mat="Mat_CurbGranite", bevel=0.015))
        objs.append(make_ubox(f"Kirche_Lamp_{pz:.2f}", (0.20, 0.30, 0.20), uloc=(-11.22, 2.38, pz), mat="Mat_AmberEmissive", bevel=0.008))
        objs.append(make_ubox(f"Kirche_LampCap_{pz:.2f}", (0.26, 0.08, 0.26), uloc=(-11.22, 2.55, pz), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_ubox("Kirche_PortalLintel", (1.60, 0.36, 3.48), uloc=(-10.68, 3.08, 0.0), mat="Mat_CurbGranite", bevel=0.022))
    objs.append(make_gable_prism("Kirche_PortalRoof", 1.78, 3.68, 0.92, loc=u2b(-10.72, 3.24, 0.0), ridge_along_y=False, mat="Mat_RoofSlate"))
    objs.append(make_ubox("Kirche_PortalCrossV", (0.06, 0.58, 0.07), uloc=(-11.46, 4.30, 0.0), mat="Mat_MetalDark"))
    objs.append(make_ubox("Kirche_PortalCrossH", (0.06, 0.07, 0.34), uloc=(-11.46, 4.40, 0.0), mat="Mat_MetalDark"))

    # St.-Jakobus-Kirchturm straddling the West gable ridge (ux=-7.2, uz=0.0, emerges from roofY=7.0m to 31.8m!)
    tc = (-7.2, 0.0)
    objs.append(make_ubox("Tower_Collar", (5.16, 1.40, 5.16), uloc=(tc[0], 7.45, tc[1]), mat="Mat_RoofSlate", bevel=0.03))
    objs.append(make_ubox("Tower_Shaft", (4.76, 8.20, 4.76), uloc=(tc[0], 11.40, tc[1]), mat="Mat_Plaster_WarmSand", bevel=0.04))
    # Corner granite quoins & belt stringcourses
    for qx in (-2.34, 2.34):
        for qz in (-2.34, 2.34):
            objs.append(make_ubox(f"Tower_Quoin_{qx:.1f}_{qz:.1f}", (0.34, 8.22, 0.34), uloc=(tc[0] + qx, 11.40, tc[1] + qz), mat="Mat_CurbGranite", bevel=0.02))
    for by in (10.4, 12.6, 15.48):
        objs.append(make_ubox(f"Tower_Belt_{by:.1f}", (5.06, 0.24, 5.06), uloc=(tc[0], by, tc[1]), mat="Mat_CurbGranite", bevel=0.02))

    # 4-sided Church Clocks (Turmuhr) at uy=13.9m
    make_clock_face(objs, "Tower_Clock_W", loc=u2b(tc[0] - 2.38, 13.9, tc[1]), radius=0.92, normal_axis='+X')
    make_clock_face(objs, "Tower_Clock_E", loc=u2b(tc[0] + 2.38, 13.9, tc[1]), radius=0.92, normal_axis='-X')
    make_clock_face(objs, "Tower_Clock_S", loc=u2b(tc[0], 13.9, tc[1] - 2.38), radius=0.92, normal_axis='+Y')
    make_clock_face(objs, "Tower_Clock_N", loc=u2b(tc[0], 13.9, tc[1] + 2.38), radius=0.92, normal_axis='-Y')

    # Glockenstube (Belfry Chamber) with corner stone piers & wooden louvered Schallläden on all 4 sides
    objs.append(make_ubox("Belfry_ChamberCore", (4.18, 3.60, 4.18), uloc=(tc[0], 17.30, tc[1]), mat="Mat_WindowDark"))
    for px in (-2.04, 2.04):
        for pz in (-2.04, 2.04):
            objs.append(make_ubox(f"Tower_BelfryPier_{px:.1f}_{pz:.1f}", (0.72, 3.65, 0.72), uloc=(tc[0] + px, 17.30, tc[1] + pz), mat="Mat_Plaster_WarmSand", bevel=0.025))
            objs.append(make_ubox(f"Tower_BelfryQuoin_{px:.1f}_{pz:.1f}", (0.30, 3.66, 0.30), uloc=(tc[0] + px * 1.12, 17.30, tc[1] + pz * 1.12), mat="Mat_CurbGranite", bevel=0.015))
    # Louvered wooden Schallläden (4 faces x 5 slats + frame)
    for li in range(5):
        ly = 16.05 + li * 0.56
        for sign in (-1.0, 1.0):
            objs.append(make_ubox(f"Schallladen_EW_{sign:.0f}_{li}", (0.14, 0.18, 2.52), uloc=(tc[0] + sign * 2.22, ly, tc[1]), mat="Mat_Trim_WarmWood", bevel=0.008))
            objs.append(make_ubox(f"Schallladen_NS_{sign:.0f}_{li}", (2.52, 0.18, 0.14), uloc=(tc[0], ly, tc[1] + sign * 2.22), mat="Mat_Trim_WarmWood", bevel=0.008))
    objs.append(make_ubox("Tower_TopCornice", (5.28, 0.42, 5.28), uloc=(tc[0], 19.25, tc[1]), mat="Mat_CurbGranite", bevel=0.03))
    objs.append(make_ubox("Tower_EavesSkirt", (5.50, 0.24, 5.50), uloc=(tc[0], 19.56, tc[1]), mat="Mat_RoofSlate", bevel=0.02))

    # Tall octagonal slate Spitzhelm + 4 corner decorative spirelets
    objs.append(make_cyl("Tower_SpireBase", 2.75, 2.28, 0.90, 8, loc=u2b(tc[0], 20.08, tc[1]), mat="Mat_RoofSlate"))
    objs.append(make_cyl("Tower_Spitzhelm", 2.28, 0.11, 8.60, 8, loc=u2b(tc[0], 24.80, tc[1]), mat="Mat_RoofSlate"))
    for sx in (-2.05, 2.05):
        for sz in (-2.05, 2.05):
            objs.append(make_cyl(f"Tower_Pinnacle_{sx:.1f}_{sz:.1f}", 0.34, 0.04, 1.85, 8, loc=u2b(tc[0] + sx, 20.45, tc[1] + sz), mat="Mat_RoofSlate"))
    # Tall iron cross, gilded finial orb & weathervane
    objs.append(make_cyl("Tower_FinialPole", 0.055, 0.040, 3.00, 8, loc=u2b(tc[0], 30.40, tc[1]), mat="Mat_MetalDark"))
    objs.append(make_cyl("Tower_Orb", 0.24, 0.24, 0.34, 10, loc=u2b(tc[0], 29.25, tc[1]), mat="Mat_AmberEmissive", bevel=0.07))
    objs.append(make_ubox("Tower_CrossBar", (0.08, 0.12, 1.48), uloc=(tc[0], 31.10, tc[1]), mat="Mat_MetalDark", bevel=0.008))
    objs.append(make_ubox("Tower_Weathervane", (0.82, 0.26, 0.04), uloc=(tc[0] + 0.34, 31.78, tc[1]), mat="Mat_MetalDark"))

    # East choir ridge finial cross (seated cleanly onto choir apse roof peak ~9.15m)
    objs.append(make_cyl("Choir_CrossBase", 0.18, 0.08, 0.90, 8, loc=u2b(9.4, 8.85, 0.0), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("Choir_CrossV", 0.045, 0.045, 1.25, 8, loc=u2b(9.4, 9.75, 0.0), mat="Mat_MetalDark"))
    objs.append(make_ubox("Choir_CrossH", (0.07, 0.07, 0.72), uloc=(9.4, 9.95, 0.0), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Kirche_BellTower.fbx"))


# ---------------------------------------------------------------------------
# 10. Landmark_Nordtor_StoneArch.fbx — building_nordtor_wache
#     12x8m (ox=-6, oz=-4), 1F gable_slate (roofY=3.5m), frontSide=S (uz=-4.0)
#     D_EXT Südtor-Schleuse at (2,0) S -> ux=-1.0, uz=-4.0 (keep ux in [-2.0, 0.0] clear!)
#     D_EXT Nordtor-Ausgang at (1,3) N -> ux=-3.0, uz=+4.0
# ---------------------------------------------------------------------------

def build_nordtor_stone_arch(out_dir):
    clear_scene()
    objs = []
    # South gatehouse stone arch surround framing Südtor-Schleuse (ux=-1.0, clear opening 2.18m!)
    cx = -1.0
    for px in (cx - 1.38, cx + 1.38):
        objs.append(make_ubox(f"Nordtor_PierBase_{px:.2f}", (0.64, 0.42, 0.98), uloc=(px, 0.21, -4.40), mat="Mat_CurbGranite", bevel=0.024))
        objs.append(make_ubox(f"Nordtor_Pier_{px:.2f}", (0.52, 2.38, 0.88), uloc=(px, 1.56, -4.40), mat="Mat_Concrete", bevel=0.024))
        objs.append(make_ubox(f"Nordtor_PierCap_{px:.2f}", (0.66, 0.22, 0.98), uloc=(px, 2.82, -4.40), mat="Mat_CurbGranite", bevel=0.020))

    # Segmented granite voussoir arch spanning cleanly above door lintel (uy = 2.65..3.52m)
    arch_r = 1.24
    arch_cy = 2.34
    for i in range(9):
        t = (i - 4) / 4.0
        ang = t * 1.10
        vx = cx + math.sin(ang) * arch_r
        vy = arch_cy + math.cos(ang) * arch_r
        is_key = (i == 4)
        vw = 0.40 if is_key else 0.34
        vh = 0.62 if is_key else 0.46
        vd = 0.96 if is_key else 0.86
        objs.append(make_ubox(f"Nordtor_Voussoir_{i}", (vw, vh, vd), uloc=(vx, vy, -4.40), urot=(0.0, 0.0, -ang), mat="Mat_CurbGranite", bevel=0.018))

    # Battlemented gatehouse crown (Zinnenkranz) above South arch
    objs.append(make_ubox("Nordtor_CrownWall", (4.52, 1.04, 1.06), uloc=(cx, 3.88, -4.34), mat="Mat_Concrete", bevel=0.026))
    objs.append(make_ubox("Nordtor_CrownBelt", (4.74, 0.16, 1.22), uloc=(cx, 3.36, -4.34), mat="Mat_CurbGranite", bevel=0.018))
    objs.append(make_ubox("Nordtor_CrownDeck", (4.68, 0.14, 1.18), uloc=(cx, 4.44, -4.34), mat="Mat_RoofSlate", bevel=0.016))
    for mi, mx in enumerate((-3.0, -2.0, -1.0, 0.0, 1.0)):
        objs.append(make_ubox(f"Nordtor_Merlon_{mi}", (0.64, 0.66, 0.64), uloc=(mx, 4.82, -4.56), mat="Mat_Concrete", bevel=0.018))
        objs.append(make_ubox(f"Nordtor_MerlonCap_{mi}", (0.72, 0.12, 0.72), uloc=(mx, 5.20, -4.56), mat="Mat_RoofSlate", bevel=0.012))

    # Quarantine notice sign & twin caged amber warning beacons on South gatehouse facade
    objs.append(make_ubox("Nordtor_SignBack", (2.14, 0.92, 0.14), uloc=(cx, 3.92, -4.90), mat="Mat_MetalDark", bevel=0.016))
    objs.append(make_sign_box("Nordtor_SignFace", (1.98, 0.06, 0.78), loc=u2b(cx, 3.92, -4.99), face_axis='+Y', mat="Mat_SignQuarantine"))
    for bx in (cx - 1.68, cx + 1.68):
        objs.append(make_ubox(f"Nordtor_BeaconBox_{bx:.2f}", (0.42, 0.42, 0.28), uloc=(bx, 3.92, -4.92), mat="Mat_MetalDark", bevel=0.014))
        objs.append(make_ubox(f"Nordtor_BeaconGlow_{bx:.2f}", (0.28, 0.28, 0.14), uloc=(bx, 3.92, -5.06), mat="Mat_AmberEmissive", bevel=0.008))

    # Subtle matching North rear portal stone surround over Nordtor-Ausgang (ux=-3.0, uz=+4.0)
    for px in (-4.28, -1.72):
        objs.append(make_ubox(f"Nordtor_NorthPier_{px:.2f}", (0.36, 2.52, 0.50), uloc=(px, 1.26, 4.20), mat="Mat_CurbGranite", bevel=0.018))
    objs.append(make_ubox("Nordtor_NorthLintel", (2.96, 0.46, 0.56), uloc=(-3.0, 2.66, 4.20), mat="Mat_CurbGranite", bevel=0.02))
    objs.append(make_ubox("Nordtor_NorthLamp", (0.22, 0.24, 0.22), uloc=(-3.0, 3.04, 4.38), mat="Mat_AmberEmissive", bevel=0.008))

    # Rooftop crenellated watch turret + quarantine beacon mast (straddling East-center slate gable)
    wx, wz = 2.6, 0.0
    objs.append(make_ubox("WatchTurret_Shaft", (3.10, 2.80, 3.10), uloc=(wx, 4.90, wz), mat="Mat_Concrete", bevel=0.03))
    objs.append(make_ubox("WatchTurret_Cornice", (3.48, 0.28, 3.48), uloc=(wx, 6.38, wz), mat="Mat_CurbGranite", bevel=0.022))
    for mx in (-1.30, 0.0, 1.30):
        for mz in (-1.30, 0.0, 1.30):
            if mx == 0.0 and mz == 0.0:
                continue
            objs.append(make_ubox(f"WatchTurret_Merlon_{mx:.1f}_{mz:.1f}", (0.72, 0.68, 0.72), uloc=(wx + mx, 6.84, wz + mz), mat="Mat_Concrete", bevel=0.018))
            objs.append(make_ubox(f"WatchTurret_MCap_{mx:.1f}_{mz:.1f}", (0.80, 0.12, 0.80), uloc=(wx + mx, 7.22, wz + mz), mat="Mat_RoofSlate", bevel=0.012))
    objs.append(make_pyramid_roof("WatchTurret_Cap", 2.95, 2.95, 1.10, loc=u2b(wx, 6.52, wz), mat="Mat_RoofSlate"))
    objs.append(make_cyl("WatchTurret_Mast", 0.06, 0.04, 1.85, 8, loc=u2b(wx, 8.20, wz), mat="Mat_MetalDark"))
    objs.append(make_cyl("WatchTurret_Band", 0.16, 0.16, 0.22, 8, loc=u2b(wx, 8.48, wz), mat="Mat_QuarantineYellow", bevel=0.008))
    objs.append(make_cyl("WatchTurret_Beacon", 0.18, 0.18, 0.30, 8, loc=u2b(wx, 8.80, wz), mat="Mat_AmberEmissive", bevel=0.01))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Nordtor_StoneArch.fbx"))


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else "Assets/_Project/Art/Models/Architecture/Landmarks"
    out_dir = os.path.abspath(out_dir)

    build_marktbrunnen(out_dir)
    build_market_stall(out_dir)
    build_market_stall_goods(out_dir)
    build_town_wall_segment(out_dir)
    build_rathaus_steep_gable_clock(out_dir)
    build_grundschule_portal_clock(out_dir)
    build_turnhalle_red_cross_triage(out_dir)
    build_markt_apotheke_historic_sign(out_dir)
    build_kirche_bell_tower(out_dir)
    build_nordtor_stone_arch(out_dir)
    print(f"=== All 10 Sector 02 Altstadt Kit & Landmark FBXs built in {out_dir} ===")


if __name__ == "__main__":
    main()
