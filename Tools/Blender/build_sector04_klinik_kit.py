"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Sector 04 (Map04_Klinik / St. Elisabeth Klinik) Kit
Single-Owner builder exporting exactly 4 outdoor/prop Sector 04 FBX assets (POI overlays superseded by POI V6):
  - 1 Landmark -> Assets/_Project/Art/Models/Architecture/Landmarks/
  - 3 InteriorProps -> Assets/_Project/Art/Models/Architecture/InteriorProps/

Coordinate Convention (verified Phase-0 Blender->Unity FBX export):
  axis_forward='-Z', axis_up='Y', bake_space_transform=True
  Unity X = -Blender X   |   Unity Y = +Blender Z   |   Unity Z = -Blender Y
  frontSide:
    S -> Unity -Z -> Blender +Y (face_axis='+Y')
    N -> Unity +Z -> Blender -Y (face_axis='-Y')
    E -> Unity +X -> Blender -X (face_axis='-X')
    W -> Unity -X -> Blender +X (face_axis='+X')

InteriorProps convention:
  Back side at Blender +Y -> Unity -Z, front faces Blender -Y -> Unity +Z,
  floor at Blender Z == 0.0 -> Unity Y == 0.0, pivot at (0, 0, 0).

All building Hero-Landmarks spawn at localPos=(0,0,0), rot=Identity on buildingRoot.
Every POI coordinate below is converted through u2b(ux, uy, uz) so wall alignment,
recessed notches, and D_EXT clearances are exact against the v4 floorplan JSONs.

Run via:
  blender --background --python Tools/Blender/build_sector04_klinik_kit.py -- Assets/_Project/Art/Models/Architecture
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
    "Mat_AsphaltRoad": (0.16, 0.16, 0.17, 1.0),
    "Mat_Concrete": (0.56, 0.55, 0.52, 1.0),
    "Mat_BunkerConcrete": (0.44, 0.44, 0.42, 1.0),
    "Mat_PrecastConcrete_Box": (0.62, 0.63, 0.60, 1.0),
    "Mat_CurbGranite": (0.48, 0.48, 0.49, 1.0),
    "Mat_SidewalkConcrete": (0.66, 0.66, 0.63, 1.0),
    "Mat_Plaster_OldTownCream": (0.86, 0.83, 0.76, 1.0),
    "Mat_ClinkerBrick": (0.46, 0.24, 0.19, 1.0),
    "Mat_MetalDark": (0.15, 0.16, 0.18, 1.0),
    "Mat_Trim_Zinc": (0.62, 0.65, 0.69, 1.0),
    "Mat_Trim_WhitePVC": (0.88, 0.89, 0.90, 1.0),
    "Mat_CorrugatedMetal": (0.38, 0.41, 0.44, 1.0),
    "Mat_Roof_BitumenFlat": (0.14, 0.14, 0.15, 1.0),
    "Mat_Wood_PaintedDoor": (0.38, 0.42, 0.40, 1.0),
    "Mat_Interior_FloorTile": (0.74, 0.76, 0.75, 1.0),
    "Mat_Furn_SteelGrey": (0.36, 0.44, 0.48, 1.0),
    "Mat_Furn_MutedFabric": (0.46, 0.54, 0.58, 1.0),
    "Mat_RubberDark": (0.10, 0.10, 0.11, 1.0),
    "Mat_WindowDark": (0.06, 0.08, 0.11, 1.0),
    "Mat_WindowGlass_Clear": (0.68, 0.80, 0.86, 0.34),
    "Mat_EmissiveRedCross": (0.94, 0.10, 0.10, 1.0),
    "Mat_MedicalRed": (0.76, 0.12, 0.12, 1.0),
    "Mat_AmberEmissive": (1.00, 0.72, 0.22, 1.0),
    "Mat_QuarantineYellow": (0.88, 0.70, 0.12, 1.0),
    "Mat_SignQuarantine": (0.84, 0.66, 0.14, 1.0),
    "Mat_LampEmissive": (0.96, 0.97, 0.90, 1.0),
    "Mat_Hub20_LockerBlue": (0.10, 0.30, 0.72, 1.0),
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
            if name == "Mat_WindowGlass_Clear":
                bsdf.inputs["Roughness"].default_value = 0.08
                bsdf.inputs["Alpha"].default_value = 0.34
            elif name in ("Mat_Trim_Zinc", "Mat_MetalDark", "Mat_CorrugatedMetal"):
                bsdf.inputs["Metallic"].default_value = 0.72 if name == "Mat_Trim_Zinc" else 0.55
                bsdf.inputs["Roughness"].default_value = 0.32 if name == "Mat_Trim_Zinc" else 0.48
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
    return make_box(name, (width, thickness, length), loc=tuple(mid), rot=quat.to_euler('XYZ'), mat=mat, bevel=bevel, uv_scale=uv_scale)


def make_cyl_between(name, p1, p2, radius, segments=12, mat="Mat_Trim_Zinc", uv_scale=0.35):
    """Creates a cylinder accurately connecting Blender points p1 -> p2."""
    v1, v2 = Vector(p1), Vector(p2)
    diff = v2 - v1
    length = diff.length
    mid = (v1 + v2) * 0.5
    quat = diff.normalized().to_track_quat('Z', 'Y')
    return make_cyl(name, radius, radius, max(length, 0.01), segments=segments, loc=tuple(mid), rot=quat.to_euler('XYZ'), mat=mat, uv_scale=uv_scale)


def make_hollow_ring(name, r_inner, r_outer, z_bot, z_top, segments=36, loc=(0, 0, 0), mat="Mat_Concrete", uv_scale=0.25):
    """Creates a watertight hollow cylindrical ring."""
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
        bm.faces.new((bot_out[i], bot_out[j], top_out[j], top_out[i]))
        bm.faces.new((bot_in[j], bot_in[i], top_in[i], top_in[j]))
        bm.faces.new((top_out[i], top_out[j], top_in[j], top_in[i]))
        bm.faces.new((bot_in[i], bot_in[j], bot_out[j], bot_out[i]))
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


def make_beveled_disc_ramp(name, r_top, r_bot, z_bot, z_top, segments=48, mat="Mat_Concrete", uv_scale=0.20):
    """Creates a solid frustum/ramp disc (e.g. elevated helipad deck with perimeter sloped ramp)."""
    bm = bmesh.new()
    bot_v, top_v = [], []
    for i in range(segments):
        ang = (2.0 * math.pi * i) / segments
        ca, sa = math.cos(ang), math.sin(ang)
        bot_v.append(bm.verts.new((ca * r_bot, sa * r_bot, z_bot)))
        top_v.append(bm.verts.new((ca * r_top, sa * r_top, z_top)))
    for i in range(segments):
        j = (i + 1) % segments
        bm.faces.new((bot_v[i], bot_v[j], top_v[j], top_v[i]))
    bm.faces.new(top_v)
    bm.faces.new(list(reversed(bot_v)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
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
    uv_layer = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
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


def make_railing_segment(objs, prefix, p1_b, p2_b, z_deck, height=1.10, post_step=2.2, mat="Mat_Trim_Zinc"):
    v1 = Vector((p1_b[0], p1_b[1], z_deck))
    v2 = Vector((p2_b[0], p2_b[1], z_deck))
    length = (v2 - v1).length
    if length < 0.25:
        return
    objs.append(make_box_between(f"{prefix}_Top", v1 + Vector((0, 0, height)), v2 + Vector((0, 0, height)), 0.052, 0.052, mat=mat))
    objs.append(make_box_between(f"{prefix}_Mid", v1 + Vector((0, 0, height * 0.52)), v2 + Vector((0, 0, height * 0.52)), 0.036, 0.036, mat=mat))
    objs.append(make_box_between(f"{prefix}_Kick", v1 + Vector((0, 0, 0.08)), v2 + Vector((0, 0, 0.08)), 0.030, 0.13, mat="Mat_MetalDark"))
    n_spans = max(1, int(round(length / post_step)))
    for i in range(n_spans + 1):
        t = i / n_spans
        px = v1.x + (v2.x - v1.x) * t
        py = v1.y + (v2.y - v1.y) * t
        objs.append(make_box(f"{prefix}_Post_{i}", (0.052, 0.052, height), loc=(px, py, z_deck + height * 0.5), mat="Mat_MetalDark", bevel=0.005))


def make_red_cross(objs, prefix, ucenter, size=1.0, thickness=0.10, face_axis='+Y', emissive=True):
    """Creates a crisp protruding Red Cross emblem facing the given Blender axis."""
    mat = "Mat_EmissiveRedCross" if emissive else "Mat_MedicalRed"
    arm = size * 0.30
    ux, uy, uz = ucenter
    if face_axis in ('+Y', '-Y'):
        objs.append(make_ubox(f"{prefix}_H", (size, arm, thickness), uloc=(ux, uy, uz), mat=mat, bevel=0.006))
        objs.append(make_ubox(f"{prefix}_V", (arm, size, thickness), uloc=(ux, uy, uz), mat=mat, bevel=0.006))
    else:
        objs.append(make_ubox(f"{prefix}_H", (thickness, arm, size), uloc=(ux, uy, uz), mat=mat, bevel=0.006))
        objs.append(make_ubox(f"{prefix}_V", (thickness, size, arm), uloc=(ux, uy, uz), mat=mat, bevel=0.006))


def make_rooftop_hvac_unit(objs, prefix, ucenter, size=(3.2, 1.5, 2.2), roof_y=10.5, dual_fans=True):
    """Builds a grounded rooftop chiller/HVAC unit with curb, louver band, and fan rings."""
    sx, sy, sz = size
    cx, cz = ucenter
    curb_h = 0.24
    objs.append(make_ubox(f"{prefix}_Curb", (sx + 0.35, curb_h, sz + 0.35), uloc=(cx, roof_y + curb_h * 0.5, cz), mat="Mat_Concrete", bevel=0.02))
    body_y = roof_y + curb_h + sy * 0.5
    objs.append(make_ubox(f"{prefix}_Body", (sx, sy, sz), uloc=(cx, body_y, cz), mat="Mat_Trim_Zinc", bevel=0.03))
    objs.append(make_ubox(f"{prefix}_Cap", (sx + 0.12, 0.09, sz + 0.12), uloc=(cx, roof_y + curb_h + sy + 0.03, cz), mat="Mat_MetalDark", bevel=0.012))
    # Louver intake strips on S and N sides
    for side in (-1.0, 1.0):
        objs.append(make_ubox(f"{prefix}_Louver_{side:.0f}", (sx * 0.72, sy * 0.42, 0.06), uloc=(cx, body_y, cz + side * (sz * 0.5 + 0.02)), mat="Mat_MetalDark"))
    # Top fan shrouds
    fan_y = roof_y + curb_h + sy + 0.14
    offsets = (-sx * 0.24, sx * 0.24) if dual_fans else (0.0,)
    fr = min(sx * 0.20, sz * 0.32, 0.62)
    for idx, fx in enumerate(offsets):
        objs.append(make_hollow_ring(f"{prefix}_FanRing_{idx}", fr * 0.80, fr, fan_y - 0.10, fan_y + 0.12, segments=16, loc=u2b(cx + fx, 0.0, cz)[:2] + (0.0,), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"{prefix}_FanHub_{idx}", fr * 0.24, fr * 0.24, 0.12, 10, loc=u2b(cx + fx, fan_y - 0.02, cz), mat="Mat_Trim_Zinc"))


def make_bollard(objs, prefix, uloc, height=0.92, radius=0.09, mat="Mat_QuarantineYellow"):
    ux, uy, uz = uloc
    objs.append(make_cyl(f"{prefix}_Base", radius + 0.04, radius + 0.04, 0.05, 10, loc=u2b(ux, uy + 0.025, uz), mat="Mat_MetalDark"))
    objs.append(make_cyl(f"{prefix}_Shaft", radius, radius, height, 12, loc=u2b(ux, uy + height * 0.5, uz), mat=mat))
    objs.append(make_cyl(f"{prefix}_Band", radius + 0.008, radius + 0.008, 0.12, 12, loc=u2b(ux, uy + height - 0.18, uz), mat="Mat_MetalDark"))
    objs.append(make_cyl(f"{prefix}_Cap", radius, radius * 0.55, 0.06, 12, loc=u2b(ux, uy + height + 0.03, uz), mat="Mat_MetalDark"))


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
    print(f"[S04 FBX] Exported {os.path.basename(out_path)} ({len(objs)} meshes)")


def export_interior_prop_fbx(objs, out_path: str, name: str):
    """Joins prop parts into a single clean mesh with min Z == 0.0 and exports to FBX."""
    objs = [o for o in objs if o is not None]
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    active = bpy.context.view_layer.objects.active
    active.name = name
    active.data.name = name + "_Mesh"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if active.data.vertices:
        min_z = min(v.co.z for v in active.data.vertices)
        for v in active.data.vertices:
            v.co.z -= min_z
        active.data.update()
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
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
    dims = active.dimensions
    print(f"[S04 PROP] Exported {os.path.basename(out_path)} ({dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m, mats={len(active.data.materials)})")


# ---------------------------------------------------------------------------
# 1. Landmark_S04_Helipad_31m.fbx — Ø 31m Elevated Concrete Helipad
#    r = 15.5m, deck h = 0.28m, sloped perimeter apron, foundation down to Y=-0.8m
#    Bold yellow/white aiming circle & 'H', 8 amber edge lights, perimeter safety
#    net segments (4 wide entry gaps), windsack mast & loud-exfil radio terminal
#    Center r < 11.5m completely clear for ex_loud_helipad!
# ---------------------------------------------------------------------------

def build_helipad_31m(out_dir):
    clear_scene()
    objs = []
    segs = 48
    deck_h = 0.28

    # Solid concrete foundation plinth down to Y=-0.80m (exact r=15.5m -> Ø 31.0m)
    objs.append(make_cyl("Heli_Foundation", 15.50, 15.50, 0.82, segs, loc=(0, 0, -0.39), mat="Mat_BunkerConcrete", uv_scale=0.14))
    # Main asphalt/concrete landing apron with beveled perimeter approach ramp (r=14.15..15.50m)
    objs.append(make_beveled_disc_ramp("Heli_DeckRamp", 14.15, 15.50, 0.0, deck_h, segments=segs, mat="Mat_Concrete", uv_scale=0.16))
    # Dark non-slip asphalt TLOF inset pad (r=12.2m, flush at deck_h + 0.008m)
    objs.append(make_cyl("Heli_TLOFAsphalt", 12.15, 12.15, 0.016, segs, loc=(0, 0, deck_h + 0.002), mat="Mat_AsphaltRoad", uv_scale=0.14))

    # Crisp non-Z-fighting yellow safety ring & white aiming circle markings (thin 0.014m slabs)
    mark_bot = deck_h + 0.009
    mark_top = deck_h + 0.023
    objs.append(make_hollow_ring("Heli_OuterYellowRing", 11.80, 12.50, mark_bot, mark_top, segments=segs, mat="Mat_QuarantineYellow", uv_scale=0.20))
    objs.append(make_hollow_ring("Heli_InnerWhiteRing", 6.95, 7.55, mark_bot, mark_top, segments=segs, mat="Mat_Plaster_OldTownCream", uv_scale=0.20))
    # Subtle red hospital cross accent ticks at N/S/E/W between outer and inner rings
    for i in range(4):
        ang = i * math.pi * 0.5
        tx, ty = math.cos(ang) * 9.65, math.sin(ang) * 9.65
        objs.append(make_box(f"Heli_CardinalTick_{i}", (1.55, 0.42, 0.014), loc=(tx, ty, mark_bot + 0.007), rot=(0, 0, ang), mat="Mat_MedicalRed"))

    # Bold central white 'H' (6.8m tall x 5.2m wide, stroke 1.05m) + subtle yellow outline border
    hz = mark_bot + 0.009
    for sx in (-2.05, 2.05):
        objs.append(make_box(f"Heli_H_LegBase_{sx:.2f}", (1.28, 7.05, 0.012), loc=(sx, 0.0, mark_bot + 0.004), mat="Mat_QuarantineYellow"))
        objs.append(make_box(f"Heli_H_Leg_{sx:.2f}", (1.05, 6.80, 0.014), loc=(sx, 0.0, hz), mat="Mat_Plaster_OldTownCream"))
    objs.append(make_box("Heli_H_BarBase", (3.20, 1.32, 0.012), loc=(0.0, 0.0, mark_bot + 0.004), mat="Mat_QuarantineYellow"))
    objs.append(make_box("Heli_H_Bar", (3.30, 1.08, 0.014), loc=(0.0, 0.0, hz), mat="Mat_Plaster_OldTownCream"))

    # 8 low-profile perimeter amber edge lights (every 45°, r=13.55m -> well clear of landing pad center)
    for i in range(8):
        ang = (2.0 * math.pi * i) / 8.0 + (math.pi / 8.0)
        lx, ly = math.cos(ang) * 13.55, math.sin(ang) * 13.55
        objs.append(make_cyl(f"Heli_LightBase_{i}", 0.30, 0.24, 0.14, 8, loc=(lx, ly, deck_h + 0.07), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"Heli_LightLens_{i}", 0.17, 0.15, 0.18, 10, loc=(lx, ly, deck_h + 0.20), mat="Mat_AmberEmissive"))
        objs.append(make_cyl(f"Heli_LightCap_{i}", 0.19, 0.10, 0.05, 10, loc=(lx, ly, deck_h + 0.31), mat="Mat_MetalDark"))

    # Outward-angled perimeter safety net / grate rail segments (4 wide ~6.2m open approaches at N/S/E/W!)
    for q in range(4):
        start_deg = q * 90.0 + 18.0
        end_deg = q * 90.0 + 72.0
        n_seg = 4
        pts_in = []
        pts_out = []
        for s in range(n_seg + 1):
            ang = math.radians(start_deg + (end_deg - start_deg) * (s / n_seg))
            pts_in.append((math.cos(ang) * 14.08, math.sin(ang) * 14.08, deck_h + 0.06))
            pts_out.append((math.cos(ang) * 15.25, math.sin(ang) * 15.25, deck_h + 0.42))
            objs.append(make_box_between(f"Heli_NetArm_{q}_{s}", pts_in[-1], pts_out[-1], 0.075, 0.065, mat="Mat_MetalDark"))
            objs.append(make_box(f"Heli_NetShoe_{q}_{s}", (0.18, 0.18, 0.09), loc=(pts_in[-1][0], pts_in[-1][1], deck_h + 0.045), mat="Mat_QuarantineYellow"))
        for s in range(n_seg):
            objs.append(make_box_between(f"Heli_NetRim_{q}_{s}", pts_out[s], pts_out[s + 1], 0.065, 0.065, mat="Mat_Trim_Zinc"))
            mid_in = tuple((pts_in[s][k] + pts_in[s + 1][k]) * 0.5 for k in range(3))
            mid_out = tuple((pts_out[s][k] + pts_out[s + 1][k]) * 0.5 for k in range(3))
            # Diagonal grid mesh bars inside each safety grate bay
            objs.append(make_box_between(f"Heli_NetMid_{q}_{s}", tuple((pts_in[s][k] + pts_out[s][k]) * 0.5 for k in range(3)), tuple((pts_in[s + 1][k] + pts_out[s + 1][k]) * 0.5 for k in range(3)), 0.036, 0.036, mat="Mat_Trim_Zinc"))
            objs.append(make_box_between(f"Heli_NetRib_{q}_{s}", mid_in, mid_out, 0.032, 0.032, mat="Mat_MetalDark"))

    # Illuminated Windsack mast on SE rim (r=13.9m, staying strictly inside Ø31m!)
    wx, wy = 10.6, 8.8  # Blender coords (Unity X=-10.6, Z=-8.8 -> SW/SE edge)
    objs.append(make_cyl("Heli_WindBase", 0.56, 0.44, 0.24, 12, loc=(wx, wy, deck_h + 0.12), mat="Mat_Concrete"))
    objs.append(make_cyl("Heli_WindPole", 0.09, 0.055, 5.20, 10, loc=(wx, wy, deck_h + 2.75), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("Heli_WindTopBeacon", 0.11, 0.09, 0.22, 10, loc=(wx, wy, deck_h + 5.45), mat="Mat_EmissiveRedCross"))
    # Windsock hoop + 5 alternating red/cream tapered fabric bands angling slightly inward
    sock_dir = Vector((-0.82, -0.57, 0.0)).normalized()
    sock_start = Vector((wx, wy, deck_h + 4.85)) + sock_dir * 0.26
    objs.append(make_cyl_between("Heli_WindArm", (wx, wy, deck_h + 4.85), tuple(sock_start), 0.03, 6, mat="Mat_MetalDark"))
    for bi in range(5):
        p1 = sock_start + sock_dir * (bi * 0.42) + Vector((0, 0, -bi * 0.06))
        p2 = sock_start + sock_dir * ((bi + 1) * 0.42) + Vector((0, 0, -(bi + 1) * 0.06))
        r1 = 0.28 - bi * 0.036
        r2 = 0.28 - (bi + 1) * 0.036
        diff = p2 - p1
        mid = (p1 + p2) * 0.5
        quat = diff.normalized().to_track_quat('Z', 'Y')
        smat = "Mat_MedicalRed" if bi % 2 == 0 else "Mat_Plaster_OldTownCream"
        objs.append(make_cyl(f"Heli_SockSeg_{bi}", r1, r2, diff.length + 0.01, 12, loc=tuple(mid), rot=quat.to_euler('XYZ'), mat=smat))

    # Loud-Exfil Radio Terminal on NW rim (facing inward toward landing pad & approach)
    rx, ry = -9.9, -9.6  # Blender (-X,-Y) -> Unity (+X,+Z)
    objs.append(make_box("Heli_RadioPad", (1.65, 1.35, 0.22), loc=(rx, ry, deck_h + 0.11), rot=(0, 0, -0.78), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("Heli_RadioCabinet", (1.10, 0.72, 1.56), loc=(rx, ry, deck_h + 0.96), rot=(0, 0, -0.78), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box("Heli_RadioStripe", (1.14, 0.76, 0.16), loc=(rx, ry, deck_h + 1.56), rot=(0, 0, -0.78), mat="Mat_QuarantineYellow", bevel=0.008))
    sign_radio = make_sign_box("Heli_RadioSign", (0.82, 0.05, 0.52), loc=(rx + 0.27, ry + 0.27, deck_h + 1.24), face_axis='+Y', mat="Mat_SignQuarantine")
    sign_radio.rotation_euler = Euler((0.0, 0.0, -0.78), 'XYZ')
    objs.append(sign_radio)
    objs.append(make_cyl("Heli_RadioLamp", 0.12, 0.10, 0.22, 10, loc=(rx, ry, deck_h + 1.85), mat="Mat_EmissiveRedCross"))
    objs.append(make_cyl("Heli_RadioMast", 0.065, 0.04, 4.10, 8, loc=(rx - 0.34, ry - 0.30, deck_h + 2.25), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("Heli_RadioStrobe", 0.11, 0.11, 0.24, 10, loc=(rx - 0.34, ry - 0.30, deck_h + 4.40), mat="Mat_AmberEmissive"))
    objs.append(make_cyl("Heli_RadioDish", 0.42, 0.38, 0.16, 14, loc=(rx - 0.22, ry - 0.12, deck_h + 3.45), rot=(0.5, 0.3, -0.6), mat="Mat_Plaster_OldTownCream"))

    # Twin low approach floodlight bollards flanking West ambulance entry gap
    for ay in (-3.6, 3.6):
        objs.append(make_box(f"Heli_EntryLampPost_{ay:.1f}", (0.14, 0.14, 1.35), loc=(13.85, ay, deck_h + 0.675), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_box(f"Heli_EntryLampGlow_{ay:.1f}", (0.10, 0.28, 0.20), loc=(13.78, ay, deck_h + 1.32), mat="Mat_AmberEmissive"))

    export_fbx(objs, os.path.join(out_dir, "Landmark_S04_Helipad_31m.fbx"))


# ---------------------------------------------------------------------------
# 9. Prop_HospitalBed_V4.fbx — Modern Hospital Bed (0.98m W x 1.95m D x 1.05m H)
#    Back/headboard at Blender +Y (+0.975) -> Unity -Z; front at -Y -> Unity +Z
# ---------------------------------------------------------------------------

def build_hospital_bed_v4(out_dir):
    clear_scene()
    objs = []
    # 4 locking medical casters (bottom touches Z=0.0!)
    for lx in (-0.41, 0.41):
        for ly in (-0.82, 0.82):
            objs.append(make_cyl(f"HB_Wheel_{lx:.2f}_{ly:.2f}", 0.065, 0.065, 0.042, 14, loc=(lx, ly, 0.065), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_RubberDark"))
            objs.append(make_box(f"HB_Fork_{lx:.2f}_{ly:.2f}", (0.062, 0.08, 0.09), loc=(lx, ly, 0.13), mat="Mat_Trim_Zinc", bevel=0.006))

    # Undercarriage chassis frame & electric lift actuator
    for lx in (-0.41, 0.41):
        objs.append(make_box(f"HB_BaseRail_{lx:.2f}", (0.055, 1.72, 0.055), loc=(lx, 0.0, 0.185), mat="Mat_Trim_Zinc", bevel=0.006))
    for ly in (-0.82, 0.0, 0.82):
        objs.append(make_box(f"HB_Cross_{ly:.2f}", (0.86, 0.055, 0.055), loc=(0.0, ly, 0.185), mat="Mat_Trim_Zinc", bevel=0.006))
    objs.append(make_box("HB_Actuator", (0.28, 0.62, 0.16), loc=(0.0, 0.08, 0.30), mat="Mat_MetalDark", bevel=0.012))
    for sx in (-0.28, 0.28):
        objs.append(make_box_between(f"HB_ScissorA_{sx:.2f}", (sx, -0.45, 0.20), (sx, 0.45, 0.52), 0.042, 0.055, mat="Mat_Trim_Zinc"))
        objs.append(make_box_between(f"HB_ScissorB_{sx:.2f}", (sx, 0.45, 0.20), (sx, -0.45, 0.52), 0.042, 0.055, mat="Mat_Trim_Zinc"))

    # Upper deck frame (0.94m x 1.88m, height 0.54m)
    objs.append(make_box("HB_DeckFrame", (0.92, 1.88, 0.065), loc=(0.0, 0.0, 0.55), mat="Mat_Trim_Zinc", bevel=0.008))
    # Segmented mattress (flat foot/body + slightly raised headrest!)
    objs.append(make_box("HB_MattFoot", (0.88, 1.24, 0.145), loc=(0.0, -0.28, 0.655), mat="Mat_Plaster_OldTownCream", bevel=0.025))
    objs.append(make_box("HB_MattHead", (0.88, 0.58, 0.145), loc=(0.0, 0.60, 0.72), rot=(-0.22, 0.0, 0.0), mat="Mat_Plaster_OldTownCream", bevel=0.024))
    # Folded hospital blanket & pillow
    objs.append(make_box("HB_Blanket", (0.90, 0.96, 0.055), loc=(0.0, -0.42, 0.735), mat="Mat_Furn_MutedFabric", bevel=0.018))
    objs.append(make_box("HB_Pillow", (0.60, 0.34, 0.095), loc=(0.0, 0.66, 0.835), rot=(-0.22, 0.0, 0.0), mat="Mat_Trim_WhitePVC", bevel=0.028))

    # Molded headboard (+Y = +0.945 -> outer +0.975) & footboard (-Y = -0.945 -> outer -0.975)
    objs.append(make_box("HB_Headboard", (0.96, 0.060, 0.58), loc=(0.0, 0.945, 0.69), mat="Mat_Trim_WhitePVC", bevel=0.016))
    objs.append(make_box("HB_HeadTrim", (0.98, 0.064, 0.055), loc=(0.0, 0.945, 0.96), mat="Mat_Furn_SteelGrey", bevel=0.010))
    objs.append(make_box("HB_Footboard", (0.96, 0.055, 0.44), loc=(0.0, -0.947, 0.62), mat="Mat_Trim_WhitePVC", bevel=0.016))
    objs.append(make_box("HB_FootTrim", (0.98, 0.060, 0.050), loc=(0.0, -0.947, 0.82), mat="Mat_Furn_SteelGrey", bevel=0.010))

    # Bilateral folding stainless side guard rails (within 0.98m width!)
    for sx in (-0.465, 0.465):
        objs.append(make_box(f"HB_RailTop_{sx:.3f}", (0.036, 1.05, 0.042), loc=(sx, 0.14, 0.92), mat="Mat_Trim_Zinc", bevel=0.008))
        objs.append(make_box(f"HB_RailMid_{sx:.3f}", (0.030, 1.02, 0.030), loc=(sx, 0.14, 0.77), mat="Mat_Trim_Zinc", bevel=0.006))
        for ry in (-0.34, 0.14, 0.62):
            objs.append(make_cyl(f"HB_RailPost_{sx:.3f}_{ry:.2f}", 0.016, 0.016, 0.36, 8, loc=(sx, ry, 0.74), mat="Mat_MetalDark"))

    # Compact telescoping IV stand tucked at head corner (max Z == 1.05m exact!)
    objs.append(make_cyl("HB_IVSocket", 0.028, 0.028, 0.10, 10, loc=(0.43, 0.85, 0.56), mat="Mat_MetalDark"))
    objs.append(make_cyl("HB_IVPole", 0.014, 0.012, 0.48, 10, loc=(0.43, 0.85, 0.80), mat="Mat_Trim_Zinc"))
    objs.append(make_box("HB_IVHookBar", (0.10, 0.018, 0.018), loc=(0.39, 0.85, 1.04), mat="Mat_Trim_Zinc", bevel=0.004))
    objs.append(make_box("HB_IVBag", (0.075, 0.035, 0.115), loc=(0.36, 0.85, 0.96), mat="Mat_WindowGlass_Clear", bevel=0.008))

    export_interior_prop_fbx(objs, os.path.join(out_dir, "Prop_HospitalBed_V4.fbx"), "Prop_HospitalBed_V4")


# ---------------------------------------------------------------------------
# 10. Prop_OperatingTable_V4.fbx — Surgical Operating Table (0.82m W x 1.88m D x 0.95m H)
#     Heavy stainless pedestal, articulated vinyl pad, side lamp arm reaching Z=0.95m
# ---------------------------------------------------------------------------

def build_operating_table_v4(out_dir):
    clear_scene()
    objs = []
    # Heavy flat stainless pedestal base with recessed rubber feet (min Z==0.0)
    objs.append(make_box("OT_BaseFoot", (0.62, 1.06, 0.065), loc=(0.0, 0.0, 0.0325), mat="Mat_Trim_Zinc", bevel=0.015))
    objs.append(make_box("OT_BaseTrim", (0.64, 1.08, 0.022), loc=(0.0, 0.0, 0.011), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box("OT_BaseStep", (0.44, 0.62, 0.085), loc=(0.0, 0.04, 0.105), mat="Mat_Trim_Zinc", bevel=0.012))
    # Hydraulic telescoping stainless column
    objs.append(make_box("OT_ColOuter", (0.28, 0.34, 0.36), loc=(0.0, 0.04, 0.32), mat="Mat_Trim_Zinc", bevel=0.016))
    objs.append(make_box("OT_ColInner", (0.20, 0.24, 0.22), loc=(0.0, 0.04, 0.56), mat="Mat_MetalDark", bevel=0.01))
    # Articulated cradle chassis
    objs.append(make_box("OT_SubFrame", (0.50, 1.38, 0.065), loc=(0.0, 0.02, 0.69), mat="Mat_MetalDark", bevel=0.008))

    # 4-section surgical vinyl tabletop (exact depth: -0.94..+0.94 = 1.88m!)
    objs.append(make_box("OT_PadHead", (0.44, 0.32, 0.068), loc=(0.0, 0.78, 0.785), rot=(-0.10, 0.0, 0.0), mat="Mat_RubberDark", bevel=0.018))
    objs.append(make_box("OT_PadBack", (0.58, 0.54, 0.072), loc=(0.0, 0.32, 0.765), mat="Mat_RubberDark", bevel=0.018))
    objs.append(make_box("OT_PadSeat", (0.58, 0.44, 0.072), loc=(0.0, -0.19, 0.765), mat="Mat_RubberDark", bevel=0.018))
    # Split leg plates
    for sx in (-0.145, 0.145):
        objs.append(make_box(f"OT_PadLeg_{sx:.3f}", (0.26, 0.50, 0.066), loc=(sx, -0.69, 0.758), rot=(0.04, 0.0, 0.0), mat="Mat_RubberDark", bevel=0.016))
    # Stainless side accessory rails
    for sx in (-0.315, 0.315):
        objs.append(make_box(f"OT_SideRail_{sx:.3f}", (0.024, 1.48, 0.038), loc=(sx, 0.06, 0.72), mat="Mat_Trim_Zinc", bevel=0.004))

    # Compact side armboard tucked on left (-X) & articulated surgical lamp arm on right (+X), max W=0.82m, max H=0.95m!
    objs.append(make_box("OT_ArmMount", (0.10, 0.14, 0.045), loc=(-0.33, 0.24, 0.72), mat="Mat_Trim_Zinc", bevel=0.005))
    objs.append(make_box("OT_ArmPad", (0.12, 0.46, 0.042), loc=(-0.35, 0.24, 0.76), mat="Mat_Furn_SteelGrey", bevel=0.01))

    # Articulated surgical examination side-lamp mounted cleanly onto head rail (top at Z==0.95m!)
    objs.append(make_box("OT_LampClamp", (0.07, 0.09, 0.09), loc=(0.35, 0.44, 0.72), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_cyl_between("OT_LampArmA", (0.35, 0.44, 0.74), (0.36, 0.44, 0.90), 0.016, 8, mat="Mat_Trim_Zinc"))
    objs.append(make_cyl_between("OT_LampArmB", (0.36, 0.44, 0.90), (0.16, 0.44, 0.92), 0.014, 8, mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("OT_LampHead", 0.16, 0.12, 0.056, 16, loc=(0.14, 0.44, 0.922), mat="Mat_Trim_WhitePVC"))
    objs.append(make_cyl("OT_LampLens", 0.13, 0.13, 0.016, 16, loc=(0.14, 0.44, 0.892), mat="Mat_LampEmissive"))

    export_interior_prop_fbx(objs, os.path.join(out_dir, "Prop_OperatingTable_V4.fbx"), "Prop_OperatingTable_V4")


# ---------------------------------------------------------------------------
# 11. Prop_LabBench_V4.fbx — Medical Lab Bench (1.55m W x 0.68m D x 1.18m H)
#     Back flush at Blender +Y (+0.34m) -> Unity -Z; front at -Y -> Unity +Z
# ---------------------------------------------------------------------------

def build_lab_bench_v4(out_dir):
    clear_scene()
    objs = []

    # Dark recessed kick plinth (Z=0.0..0.09m)
    objs.append(make_box("LB_Plinth", (1.47, 0.56, 0.09), loc=(0.0, 0.05, 0.045), mat="Mat_MetalDark", bevel=0.005))
    # Main cabinet carcass (1.51m W x 0.60m D, back near +Y=+0.33)
    objs.append(make_box("LB_Carcass", (1.51, 0.60, 0.72), loc=(0.0, 0.03, 0.45), mat="Mat_Plaster_OldTownCream", bevel=0.008))

    # 3 lower medical cabinet bays (left drawers, center double doors, right cabinet)
    for dx in (-0.48, 0.0, 0.48):
        if dx < -0.2:
            for i in range(3):
                dz = 0.21 + i * 0.23
                objs.append(make_box(f"LB_Drawer_{i}", (0.45, 0.025, 0.20), loc=(dx, -0.28, dz), mat="Mat_Trim_WhitePVC", bevel=0.005))
                objs.append(make_box(f"LB_DPull_{i}", (0.14, 0.024, 0.018), loc=(dx, -0.30, dz + 0.04), mat="Mat_Trim_Zinc", bevel=0.003))
        else:
            objs.append(make_box(f"LB_Door_{dx:.2f}", (0.45, 0.025, 0.66), loc=(dx, -0.28, 0.45), mat="Mat_Trim_WhitePVC", bevel=0.005))
            hx = dx + (0.16 if dx < 0.1 else -0.16)
            objs.append(make_box(f"LB_Pull_{dx:.2f}", (0.022, 0.026, 0.14), loc=(hx, -0.30, 0.62), mat="Mat_Trim_Zinc", bevel=0.003))

    # Dark chemical-resistant countertop (EXACT 1.55m W x 0.68m D -> Y in [-0.34, +0.34]!)
    objs.append(make_box("LB_Countertop", (1.55, 0.68, 0.052), loc=(0.0, 0.0, 0.836), mat="Mat_Roof_BitumenFlat", bevel=0.008))
    objs.append(make_box("LB_Backsplash", (1.55, 0.032, 0.10), loc=(0.0, 0.324, 0.90), mat="Mat_MetalDark", bevel=0.004))

    # Recessed stainless lab sink & gooseneck faucet on left bay
    objs.append(make_box("LB_SinkRim", (0.36, 0.32, 0.016), loc=(-0.50, -0.02, 0.866), mat="Mat_Trim_Zinc", bevel=0.004))
    objs.append(make_box("LB_SinkWell", (0.29, 0.25, 0.018), loc=(-0.50, -0.02, 0.867), mat="Mat_MetalDark"))
    objs.append(make_cyl("LB_FaucetStem", 0.012, 0.012, 0.18, 8, loc=(-0.50, 0.16, 0.945), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("LB_FaucetNeck", 0.011, 0.011, 0.12, 8, loc=(-0.50, 0.105, 1.03), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_Trim_Zinc"))

    # Overhead rear reagent riser shelf along back edge (+Y=+0.24, total top height <= 1.18m!)
    for px in (-0.68, 0.0, 0.68):
        objs.append(make_box(f"LB_ShelfPost_{px:.2f}", (0.036, 0.036, 0.32), loc=(px, 0.28, 1.02), mat="Mat_Trim_Zinc", bevel=0.004))
    objs.append(make_box("LB_ReagentShelf", (1.42, 0.19, 0.026), loc=(0.0, 0.23, 1.06), mat="Mat_Trim_Zinc", bevel=0.005))
    objs.append(make_box("LB_ShelfLip", (1.42, 0.014, 0.036), loc=(0.0, 0.142, 1.08), mat="Mat_MetalDark"))
    # Small reagent bottles & specimen flasks (kept below 1.18m!)
    bottles = [
        (-0.34, 0.23, 0.028, 0.086, "Mat_WindowGlass_Clear"),
        (-0.24, 0.22, 0.022, 0.075, "Mat_MedicalRed"),
        (-0.14, 0.24, 0.025, 0.082, "Mat_Furn_SteelGrey"),
        (0.20, 0.23, 0.028, 0.084, "Mat_WindowGlass_Clear"),
        (0.32, 0.22, 0.024, 0.072, "Mat_QuarantineYellow"),
    ]
    for bi, (bx, by, br, bh, bmat) in enumerate(bottles):
        objs.append(make_cyl(f"LB_Bottle_{bi}", br, br * 0.90, bh, 10, loc=(bx, by, 1.073 + bh * 0.5), mat=bmat))
        objs.append(make_cyl(f"LB_Cap_{bi}", br * 0.48, br * 0.48, 0.018, 10, loc=(bx, by, 1.073 + bh + 0.009), mat="Mat_MetalDark"))

    # Benchtop centrifuge silhouette (right)
    objs.append(make_box("LB_CentrifugeBase", (0.28, 0.28, 0.13), loc=(0.48, -0.06, 0.927), mat="Mat_Trim_WhitePVC", bevel=0.016))
    objs.append(make_cyl("LB_CentrifugeLid", 0.115, 0.10, 0.05, 14, loc=(0.48, -0.06, 1.015), mat="Mat_Furn_SteelGrey"))
    objs.append(make_box("LB_CentrifugePanel", (0.14, 0.018, 0.055), loc=(0.48, -0.20, 0.93), mat="Mat_MetalDark"))

    # Lab microscope silhouette (center, height <= 1.18m!)
    mx, my = -0.04, -0.08
    objs.append(make_box("LB_ScopeBase", (0.14, 0.20, 0.036), loc=(mx, my, 0.880), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box_between("LB_ScopeArm", (mx, my + 0.07, 0.895), (mx, my + 0.04, 1.08), 0.032, 0.040, mat="Mat_Trim_WhitePVC"))
    objs.append(make_box("LB_ScopeStage", (0.12, 0.11, 0.016), loc=(mx, my - 0.02, 0.965), mat="Mat_MetalDark"))
    objs.append(make_cyl("LB_ScopeTube", 0.024, 0.020, 0.10, 10, loc=(mx, my - 0.01, 1.06), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("LB_ScopeEye", 0.016, 0.014, 0.08, 10, loc=(mx, my - 0.055, 1.12), rot=(-0.55, 0.0, 0.0), mat="Mat_MetalDark"))

    export_interior_prop_fbx(objs, os.path.join(out_dir, "Prop_LabBench_V4.fbx"), "Prop_LabBench_V4")


def main():
    argv = sys.argv
    default_base = os.path.join("Assets", "_Project", "Art", "Models", "Architecture")
    base_dir = argv[argv.index("--") + 1] if "--" in argv else default_base
    base_dir = os.path.abspath(base_dir)
    if os.path.basename(base_dir).lower() in ("landmarks", "interiorprops"):
        base_dir = os.path.dirname(base_dir)

    landmarks_dir = os.path.join(base_dir, "Landmarks")
    props_dir = os.path.join(base_dir, "InteriorProps")

    build_helipad_31m(landmarks_dir)

    build_hospital_bed_v4(props_dir)
    build_operating_table_v4(props_dir)
    build_lab_bench_v4(props_dir)

    print(f"=== All 4 Sector 04 Klinik Outdoor/Prop FBXs built under {base_dir} ===")


if __name__ == "__main__":
    main()
