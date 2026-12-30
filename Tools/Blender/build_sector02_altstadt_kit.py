"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Sector 02 (Map02_Altstadt) Kit & Hero Landmarks
Single-Owner builder exporting exactly 4 outdoor Altstadt FBX assets (POI overlays superseded by POI V6) to:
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


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else "Assets/_Project/Art/Models/Architecture/Landmarks"
    out_dir = os.path.abspath(out_dir)

    build_marktbrunnen(out_dir)
    build_market_stall(out_dir)
    build_market_stall_goods(out_dir)
    build_town_wall_segment(out_dir)
    print(f"=== All 4 Sector 02 Altstadt Outdoor Kit FBXs built in {out_dir} ===")


if __name__ == "__main__":
    main()
