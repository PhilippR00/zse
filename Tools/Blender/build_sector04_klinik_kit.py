"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Sector 04 (Map04_Klinik / St. Elisabeth Klinik) Kit
Single-Owner builder exporting exactly 11 Sector 04 FBX assets:
  - 8 Landmarks -> Assets/_Project/Art/Models/Architecture/Landmarks/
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
    "Mat_CarBodyPoliceBlue": (0.10, 0.30, 0.72, 1.0),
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
# 2. Landmark_Klinik_MainEmergencyCanopy.fbx — building_klinik_hauptbau
#    30x16m (ox=-15, oz=-8), 3F (roofY=10.5m), flat_parapet, frontSide=S
#    Recessed South bay: x=5..9, z=0 -> ux in [-5,+5], uz in [-8,-6]
#    D_EXT RTW-Einfahrt: (7,1) S -> u=(0.0, -6.0) [KEEP ux in [-4.9,+4.9] CLEAR!]
# ---------------------------------------------------------------------------

def build_klinik_main_emergency_canopy(out_dir):
    clear_scene()
    objs = []

    # Wide drive-through Liegendanfahrt / NOTAUFNAHME canopy (ux=-5.8..+5.8, uz=-6.0..-12.6)
    # 10.6m clear drive-through width between twin outer steel portal columns at ux=±5.3m!
    can_y = 3.42
    objs.append(make_ubox("ER_CanopyDeck", (11.60, 0.28, 6.60), uloc=(0.0, can_y, -9.30), mat="Mat_Trim_Zinc", bevel=0.02))
    objs.append(make_ubox("ER_CanopyRoofCap", (11.76, 0.10, 6.76), uloc=(0.0, can_y + 0.22, -9.30), mat="Mat_Roof_BitumenFlat", bevel=0.015))
    objs.append(make_ubox("ER_CanopyFascia", (11.84, 0.44, 0.20), uloc=(0.0, can_y + 0.08, -12.62), mat="Mat_Plaster_OldTownCream", bevel=0.016))
    objs.append(make_ubox("ER_CanopyRedBand", (11.88, 0.14, 0.24), uloc=(0.0, can_y - 0.14, -12.64), mat="Mat_MedicalRed", bevel=0.008))
    # Side fascia returns wrapping back into main facade
    for sx in (-1.0, 1.0):
        objs.append(make_ubox(f"ER_SideFascia_{sx:.0f}", (0.22, 0.44, 4.65), uloc=(sx * 5.84, can_y + 0.08, -10.30), mat="Mat_Plaster_OldTownCream", bevel=0.014))
        objs.append(make_ubox(f"ER_SideRed_{sx:.0f}", (0.26, 0.14, 4.65), uloc=(sx * 5.84, can_y - 0.14, -10.30), mat="Mat_MedicalRed", bevel=0.008))

    # Recessed glass skylight bays integrated into steel frame above ambulance lane
    for kx in (-3.2, 0.0, 3.2):
        objs.append(make_ubox(f"ER_SkylightFrame_{kx:.1f}", (2.40, 0.24, 3.80), uloc=(kx, can_y + 0.26, -9.80), mat="Mat_MetalDark", bevel=0.012))
        objs.append(make_ubox(f"ER_SkylightGlass_{kx:.1f}", (2.16, 0.06, 3.56), uloc=(kx, can_y + 0.36, -9.80), mat="Mat_WindowGlass_Clear"))
    # Underside bright emergency ceiling light strips
    for lx in (-2.8, 0.0, 2.8):
        objs.append(make_ubox(f"ER_SoffitLamp_{lx:.1f}", (1.90, 0.05, 0.32), uloc=(lx, can_y - 0.15, -9.60), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"ER_SoffitGlow_{lx:.1f}", (1.72, 0.03, 0.20), uloc=(lx, can_y - 0.18, -9.60), mat="Mat_LampEmissive"))

    # Twin slender structural steel portal frames flanking the wide 10.6m drive-through bay
    for sx in (-1.0, 1.0):
        px = sx * 5.30
        for pz in (-8.30, -12.05):
            make_h_column(objs, f"ER_Col_{sx:.0f}_{pz:.2f}", u2b(px, 0.0, pz)[:2], can_y - 0.10, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.28)
        # Longitudinal edge beam + diagonal brace overhead
        objs.append(make_ubox(f"ER_SideGirder_{sx:.0f}", (0.28, 0.28, 6.45), uloc=(px, can_y - 0.10, -9.25), mat="Mat_MetalDark", bevel=0.012))
        objs.append(make_box_between(f"ER_Brace_{sx:.0f}", u2b(px, 2.35, -8.30), u2b(px, 3.22, -9.55), 0.12, 0.12, mat="Mat_Trim_Zinc"))
        # Corner protective bollards outside column plinths
        make_bollard(objs, f"ER_Bollard_{sx:.0f}", (px + sx * 0.55, 0.0, -12.05), height=0.88, radius=0.085, mat="Mat_QuarantineYellow")
        # Glass wind-screen side wing tucked at outer rear corner (keeps center & all S-WIN_SHOP clear!)
        objs.append(make_ubox(f"ER_WindScreenFrame_{sx:.0f}", (0.10, 2.65, 2.60), uloc=(px, 1.48, -10.18), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"ER_WindScreenGlass_{sx:.0f}", (0.04, 2.40, 2.36), uloc=(px, 1.48, -10.18), mat="Mat_WindowGlass_Clear"))

    # Illuminated NOTAUFNAHME signboard & glowing Red Cross centered above front canopy fascia
    objs.append(make_ubox("ER_SignBack", (6.20, 1.05, 0.22), uloc=(0.0, can_y + 0.80, -12.56), mat="Mat_MetalDark", bevel=0.018))
    objs.append(make_ubox("ER_SignPanel", (5.92, 0.84, 0.12), uloc=(0.0, can_y + 0.80, -12.68), mat="Mat_Plaster_OldTownCream", bevel=0.008))
    objs.append(make_ubox("ER_SignStripe", (5.94, 0.10, 0.14), uloc=(0.0, can_y + 0.42, -12.69), mat="Mat_MedicalRed"))
    make_red_cross(objs, "ER_CrossCenter", (0.0, can_y + 0.82, -12.76), size=0.64, thickness=0.08, face_axis='+Y', emissive=True)
    for sx in (-1.0, 1.0):
        make_red_cross(objs, f"ER_CrossFlank_{sx:.0f}", (sx * 2.32, can_y + 0.82, -12.76), size=0.52, thickness=0.07, face_axis='+Y', emissive=True)
    # Amber arrival beacons at front canopy corners
    for bx in (-5.50, 5.50):
        objs.append(make_ubox(f"ER_BeaconBox_{bx:.1f}", (0.28, 0.28, 0.24), uloc=(bx, can_y + 0.48, -12.62), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_ubox(f"ER_BeaconGlow_{bx:.1f}", (0.18, 0.18, 0.10), uloc=(bx, can_y + 0.48, -12.74), mat="Mat_AmberEmissive"))

    # Monumental upper-facade vertical Red Cross beacon panel above S-facade center (F2 level, clear of windows)
    objs.append(make_ubox("ER_AtticSignBack", (2.80, 2.80, 0.22), uloc=(0.0, 11.45, -7.85), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_ubox("ER_AtticSignFace", (2.56, 2.56, 0.10), uloc=(0.0, 11.45, -7.96), mat="Mat_Plaster_OldTownCream", bevel=0.01))
    make_red_cross(objs, "ER_AtticCross", (0.0, 11.45, -8.04), size=1.82, thickness=0.11, face_axis='+Y', emissive=True)

    # Clinical roof parapet trim bands at Y=10.5m (exact building footprint: 30x16m with S bay notch)
    objs.append(make_ubox("ER_ParapetBandW", (9.80, 0.34, 0.26), uloc=(-10.1, 10.62, -8.02), mat="Mat_MedicalRed", bevel=0.01))
    objs.append(make_ubox("ER_ParapetBandE", (9.80, 0.34, 0.26), uloc=(10.1, 10.62, -8.02), mat="Mat_MedicalRed", bevel=0.01))
    objs.append(make_ubox("ER_ParapetBandN", (30.10, 0.34, 0.26), uloc=(0.0, 10.62, 8.02), mat="Mat_MedicalRed", bevel=0.01))

    # Rooftop technical plant at Y=10.5m (strictly inside solid roof: z in [-5.0, +6.6])
    make_rooftop_hvac_unit(objs, "ER_ChillerA", (-6.2, 1.2), size=(4.4, 1.85, 2.8), roof_y=10.5, dual_fans=True)
    make_rooftop_hvac_unit(objs, "ER_ChillerB", (6.8, 1.8), size=(3.8, 1.65, 2.6), roof_y=10.5, dual_fans=True)
    # Central elevator/stair technical penthouse
    objs.append(make_ubox("ER_Penthouse", (5.4, 2.65, 4.2), uloc=(-0.5, 11.82, 2.8), mat="Mat_Concrete", bevel=0.03))
    objs.append(make_ubox("ER_PentCap", (5.7, 0.22, 4.5), uloc=(-0.5, 13.22, 2.8), mat="Mat_MetalDark", bevel=0.018))
    objs.append(make_ubox("ER_PentDoor", (1.05, 2.05, 0.10), uloc=(-1.5, 11.54, 0.68), mat="Mat_Wood_PaintedDoor"))
    # Insulated ductwork runs tying chillers into central penthouse
    objs.append(make_ubox("ER_DuctW", (4.2, 0.62, 0.68), uloc=(-4.2, 11.15, 2.6), mat="Mat_Trim_Zinc", bevel=0.015))
    objs.append(make_ubox("ER_DuctE", (4.6, 0.62, 0.68), uloc=(3.8, 11.15, 2.6), mat="Mat_Trim_Zinc", bevel=0.015))
    # Rooftop emergency radio mast
    objs.append(make_cyl("ER_MastBase", 0.36, 0.28, 0.30, 10, loc=u2b(1.5, 13.45, 3.8), mat="Mat_MetalDark"))
    objs.append(make_cyl("ER_MastPole", 0.08, 0.045, 5.20, 8, loc=u2b(1.5, 16.0, 3.8), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("ER_MastBeacon", 0.11, 0.11, 0.22, 10, loc=u2b(1.5, 18.68, 3.8), mat="Mat_EmissiveRedCross"))

    export_fbx(objs, os.path.join(out_dir, "Landmark_Klinik_MainEmergencyCanopy.fbx"))


# ---------------------------------------------------------------------------
# 3. Landmark_Klinik_SkybridgeNorth.fbx — building_klinik_nordfluegel
#    28x16m (ox=-14, oz=-8), 3F (roofY=10.5m), flat_parapet, frontSide=S
#    Recessed South bay: x=5..8, z=0 -> ux in [-4,+4], uz in [-8,-6]
#    D_EXT Skybridge-Portal: (6,1) S -> u=(-1.0, -6.0) [KEEP ux in [-2.5,+0.5] CLEAR!]
#    Elevated glass Skybridge in 1. OG (Y=3.55..6.95m) from North Wing S wall
#    (Z=-8.0m) south to Hauptbau N wall (Z=-54.0m), center X=-5.5m, width=4.4m
#    (Recessed corner collar at X=-4.0..-3.3m spans Z=-8.0..-6.0m cleanly!)
#    2 slender piers at Z=-21m and Z=-41m (clear of r_klinik_innenweg!), base Y=-1.5m
# ---------------------------------------------------------------------------

def build_klinik_skybridge_north(out_dir):
    clear_scene()
    objs = []

    cx = -5.50
    half_w = 2.20   # total width = 4.40m (X = -7.70 .. -3.30)
    z_north = -8.00
    z_south = -54.00
    span_len = z_north - z_south  # 46.0m
    z_mid = (z_north + z_south) * 0.5  # -31.0m
    y_bot = 3.55
    y_top = 6.95
    deck_t = 0.24
    roof_t = 0.22
    glass_h = (y_top - roof_t) - (y_bot + deck_t)  # 2.94m clear glass height!
    glass_cy = y_bot + deck_t + glass_h * 0.5

    # Floor slab (tiled interior!) & flat membrane roof deck
    objs.append(make_ubox("Sky_FloorStruct", (4.48, deck_t, span_len + 0.40), uloc=(cx, y_bot + deck_t * 0.5, z_mid), mat="Mat_Trim_Zinc", bevel=0.015))
    objs.append(make_ubox("Sky_FloorTile", (4.10, 0.04, span_len + 0.20), uloc=(cx, y_bot + deck_t + 0.02, z_mid), mat="Mat_Interior_FloorTile"))
    objs.append(make_ubox("Sky_RoofDeck", (4.54, roof_t, span_len + 0.40), uloc=(cx, y_top - roof_t * 0.5, z_mid), mat="Mat_Roof_BitumenFlat", bevel=0.018))
    # Crisp medical red/cream horizontal spandrel fascia along both sides
    for sx in (-1.0, 1.0):
        ex = cx + sx * (half_w + 0.06)
        objs.append(make_ubox(f"Sky_SpandrelBot_{sx:.0f}", (0.16, 0.34, span_len + 0.44), uloc=(ex, y_bot + 0.16, z_mid), mat="Mat_Plaster_OldTownCream", bevel=0.012))
        objs.append(make_ubox(f"Sky_SpandrelTop_{sx:.0f}", (0.16, 0.30, span_len + 0.44), uloc=(ex, y_top - 0.14, z_mid), mat="Mat_Plaster_OldTownCream", bevel=0.012))
        objs.append(make_ubox(f"Sky_RedStripe_{sx:.0f}", (0.19, 0.11, span_len + 0.44), uloc=(ex, y_bot + 0.32, z_mid), mat="Mat_MedicalRed", bevel=0.005))

    # Recessed collar extension where East side of Skybridge (X=-4.0..-3.3) meets Nordflügel S bay recess (Z=-8..-6)
    objs.append(make_ubox("Sky_CollarN_Floor", (0.90, deck_t, 2.25), uloc=(-3.68, y_bot + deck_t * 0.5, -6.95), mat="Mat_Trim_Zinc", bevel=0.01))
    objs.append(make_ubox("Sky_CollarN_Roof", (0.92, roof_t, 2.25), uloc=(-3.68, y_top - roof_t * 0.5, -6.95), mat="Mat_Roof_BitumenFlat", bevel=0.01))
    objs.append(make_ubox("Sky_CollarN_WallE", (0.14, glass_h + 0.36, 2.25), uloc=(-3.30, glass_cy, -6.95), mat="Mat_WindowGlass_Clear"))
    objs.append(make_ubox("Sky_CollarN_Post", (0.18, y_top - y_bot, 0.18), uloc=(-3.30, (y_bot + y_top) * 0.5, -6.05), mat="Mat_MetalDark"))

    # Steel abutment collars sealing cleanly into both building facades (Z=-8.0 and Z=-54.0)
    for tag, cz in (("North", z_north + 0.08), ("South", z_south - 0.12)):
        objs.append(make_ubox(f"Sky_Collar_{tag}_Top", (4.76, 0.32, 0.42), uloc=(cx, y_top - 0.08, cz), mat="Mat_MetalDark", bevel=0.012))
        objs.append(make_ubox(f"Sky_Collar_{tag}_Bot", (4.76, 0.34, 0.42), uloc=(cx, y_bot + 0.08, cz), mat="Mat_MetalDark", bevel=0.012))
        for sx in (-1.0, 1.0):
            objs.append(make_ubox(f"Sky_Collar_{tag}_Jamb_{sx:.0f}", (0.28, y_top - y_bot + 0.16, 0.42), uloc=(cx + sx * 2.26, (y_bot + y_top) * 0.5, cz), mat="Mat_MetalDark", bevel=0.012))

    # Panoramic clear glass curtain walls + Warren steel side-truss mullions (hollow interior!)
    n_bays = 12
    bay_len = span_len / n_bays
    for sx in (-1.0, 1.0):
        gx = cx + sx * (half_w - 0.06)
        fx = cx + sx * half_w
        # Lower interior safety handrail along panoramic glazing
        objs.append(make_ubox(f"Sky_Handrail_{sx:.0f}", (0.06, 0.07, span_len), uloc=(cx + sx * (half_w - 0.16), y_bot + deck_t + 0.96, z_mid), mat="Mat_Trim_Zinc"))
        for bi in range(n_bays):
            bz = z_north - (bi + 0.5) * bay_len
            z0 = z_north - bi * bay_len
            z1 = z0 - bay_len
            objs.append(make_ubox(f"Sky_Glass_{sx:.0f}_{bi}", (0.06, glass_h, bay_len - 0.14), uloc=(gx, glass_cy, bz), mat="Mat_WindowGlass_Clear"))
            objs.append(make_ubox(f"Sky_Mullion_{sx:.0f}_{bi}", (0.16, y_top - y_bot, 0.16), uloc=(fx, (y_bot + y_top) * 0.5, z0), mat="Mat_MetalDark", bevel=0.008))
            # Diagonal structural Warren truss brace along outer face of every 2nd bay (clean modern aesthetic!)
            if bi in (0, 2, 3, 5, 6, 8, 9, 11):
                p1 = u2b(fx + sx * 0.04, y_bot + deck_t, z0)
                p2 = u2b(fx + sx * 0.04, y_top - roof_t, z1)
                if bi % 2 == 1:
                    p1, p2 = u2b(fx + sx * 0.04, y_top - roof_t, z0), u2b(fx + sx * 0.04, y_bot + deck_t, z1)
                objs.append(make_box_between(f"Sky_Diag_{sx:.0f}_{bi}", p1, p2, 0.11, 0.11, mat="Mat_Trim_Zinc"))
        # Closing south mullion
        objs.append(make_ubox(f"Sky_Mullion_{sx:.0f}_End", (0.16, y_top - y_bot, 0.16), uloc=(fx, (y_bot + y_top) * 0.5, z_south), mat="Mat_MetalDark", bevel=0.008))

    # Overhead transverse ribs & recessed ceiling light strips inside skybridge
    for bi in range(n_bays + 1):
        rz = z_north - bi * bay_len
        objs.append(make_ubox(f"Sky_RoofRib_{bi}", (4.30, 0.14, 0.14), uloc=(cx, y_top - roof_t - 0.06, rz), mat="Mat_MetalDark"))
        if bi < n_bays and bi % 2 == 0:
            objs.append(make_ubox(f"Sky_CeilLamp_{bi}", (0.42, 0.05, 1.85), uloc=(cx, y_top - roof_t - 0.03, rz - bay_len * 0.5), mat="Mat_LampEmissive"))

    # Two slender concrete & steel support piers at Z=-21m and Z=-41m (clear of r_klinik_innenweg!)
    # Foundation reaches down to Y=-1.50m (zero floating even across subtle terrain blends).
    for pi, pz in enumerate((-21.0, -41.0)):
        # Concrete pier base down to Y=-1.5m
        objs.append(make_ubox(f"Sky_PierFoot_{pi}", (3.40, 1.85, 1.25), uloc=(cx, -0.575, pz), mat="Mat_BunkerConcrete", bevel=0.04))
        objs.append(make_ubox(f"Sky_PierCap_{pi}", (3.60, 0.18, 1.42), uloc=(cx, 0.42, pz), mat="Mat_CurbGranite", bevel=0.02))
        # Twin angled steel V-cradle columns rising cleanly from plinth to bridge underside
        for sx in (-1.0, 1.0):
            objs.append(make_cyl_between(
                f"Sky_PierLeg_{pi}_{sx:.0f}",
                u2b(cx + sx * 1.15, 0.46, pz),
                u2b(cx + sx * 1.95, y_bot + 0.04, pz),
                0.19, 12, mat="Mat_Trim_Zinc"
            ))
            objs.append(make_cyl_between(
                f"Sky_PierCollar_{pi}_{sx:.0f}",
                u2b(cx + sx * 1.15, 0.46, pz),
                u2b(cx + sx * 1.15, 0.68, pz),
                0.26, 12, mat="Mat_MetalDark"
            ))
        objs.append(make_ubox(f"Sky_PierCrossBeam_{pi}", (4.60, 0.32, 0.52), uloc=(cx, y_bot - 0.16, pz), mat="Mat_MetalDark", bevel=0.016))
        objs.append(make_ubox(f"Sky_PierTie_{pi}", (3.00, 0.14, 0.16), uloc=(cx, 2.02, pz), mat="Mat_MetalDark"))

    # Subtle cantilevered rain hood over Nordflügel Skybridge-Portal D_EXT (-1.0, -6.0), NO columns!
    objs.append(make_ubox("Sky_PortalHood", (3.60, 0.14, 1.55), uloc=(-1.0, 2.98, -6.78), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_ubox("Sky_PortalGlass", (3.20, 0.05, 1.28), uloc=(-1.0, 3.02, -6.78), mat="Mat_WindowGlass_Clear"))
    objs.append(make_ubox("Sky_PortalRed", (3.64, 0.10, 0.08), uloc=(-1.0, 2.98, -7.56), mat="Mat_MedicalRed"))

    # Nordflügel rooftop technical plant at Y=10.5m (strictly inside solid roof: z in [-5.0, +6.6])
    make_rooftop_hvac_unit(objs, "NW_HvacA", (-7.0, 1.4), size=(3.8, 1.70, 2.6), roof_y=10.5, dual_fans=True)
    make_rooftop_hvac_unit(objs, "NW_HvacB", (6.5, 2.0), size=(3.4, 1.55, 2.4), roof_y=10.5, dual_fans=True)
    objs.append(make_ubox("NW_StairPent", (4.8, 2.45, 3.8), uloc=(0.0, 11.72, 2.6), mat="Mat_Concrete", bevel=0.025))
    objs.append(make_ubox("NW_StairCap", (5.1, 0.20, 4.1), uloc=(0.0, 13.00, 2.6), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_ubox("NW_RoofDuct", (8.8, 0.56, 0.58), uloc=(-0.4, 11.10, 0.0), mat="Mat_Trim_Zinc", bevel=0.015))
    # Twin roof exhaust stacks
    for ex in (-10.2, -9.2):
        objs.append(make_cyl(f"NW_Exhaust_{ex:.1f}", 0.24, 0.22, 2.40, 12, loc=u2b(ex, 11.70, 3.4), mat="Mat_Trim_Zinc"))
        objs.append(make_cyl(f"NW_ExhaustCap_{ex:.1f}", 0.34, 0.14, 0.22, 12, loc=u2b(ex, 12.98, 3.4), mat="Mat_MetalDark"))

    export_fbx(objs, os.path.join(out_dir, "Landmark_Klinik_SkybridgeNorth.fbx"))


# ---------------------------------------------------------------------------
# 4. Landmark_Klinik_BiohazardWing.fbx — building_pathologie_labor
#    20x16m (ox=-10, oz=-8), 2F (roofY=7.0m), flat_parapet, frontSide=N
#    NW notch: x=0..2, z=6..7 -> ux in [-10,-4], uz in [4,8]
#    D_EXT Nord-Zugang: (7,7) N -> u=(+5.0, +8.0) [KEEP ux in [+3.5,+6.5] CLEAR!]
#    D_EXT Schleuse NW: (3,6) W -> u=(-4.0, +5.0) [KEEP uz in [+3.8,+6.2] CLEAR!]
# ---------------------------------------------------------------------------

def build_klinik_biohazard_wing(out_dir):
    clear_scene()
    objs = []

    # Decontamination airlock canopy over front North entrance (+5.0, +8.0)
    objs.append(make_ubox("Bio_CanopyDeck", (4.20, 0.24, 2.85), uloc=(5.0, 3.16, 9.42), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_ubox("Bio_CanopyHazard", (4.28, 0.18, 0.14), uloc=(5.0, 3.16, 10.86), mat="Mat_QuarantineYellow", bevel=0.008))
    for sx in (-1.0, 1.0):
        px = 5.0 + sx * 1.82  # clear 3.36m wide doorway zone!
        make_h_column(objs, f"Bio_Col_{sx:.0f}", u2b(px, 0.0, 10.56)[:2], 3.04, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.20)
        make_bollard(objs, f"Bio_Bollard_{sx:.0f}", (px, 0.0, 11.20), height=0.84, radius=0.075, mat="Mat_QuarantineYellow")
    objs.append(make_ubox("Bio_SoffitLamp", (1.60, 0.05, 0.28), uloc=(5.0, 3.02, 9.35), mat="Mat_AmberEmissive"))

    # Quarantine / Biohazard warning sign fascia facing North ('-Y' Blender)
    objs.append(make_ubox("Bio_SignBack", (3.60, 0.92, 0.18), uloc=(5.0, 3.74, 10.76), mat="Mat_MetalDark", bevel=0.014))
    objs.append(make_sign_box("Bio_SignFace", (3.36, 0.06, 0.76), loc=u2b(5.0, 3.74, 10.88), face_axis='-Y', mat="Mat_SignQuarantine"))
    for bx in (3.00, 7.00):
        objs.append(make_ubox(f"Bio_BeaconBox_{bx:.1f}", (0.28, 0.28, 0.24), uloc=(bx, 3.74, 10.78), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_ubox(f"Bio_BeaconGlow_{bx:.1f}", (0.18, 0.18, 0.10), uloc=(bx, 3.74, 10.92), mat="Mat_AmberEmissive"))

    # Continuous Quarantine yellow parapet stripe along North face
    objs.append(make_ubox("Bio_ParapetBandN", (14.20, 0.26, 0.20), uloc=(3.0, 7.10, 8.02), mat="Mat_QuarantineYellow", bevel=0.008))

    # Secondary cantilevered decontamination hood over Schleuse NW (-4.0, +5.0, facing West '+X' Blender)
    objs.append(make_ubox("Bio_NWHood", (1.75, 0.18, 2.75), uloc=(-4.88, 3.04, 5.0), mat="Mat_MetalDark", bevel=0.014))
    objs.append(make_ubox("Bio_NWStripe", (0.12, 0.16, 2.78), uloc=(-5.76, 3.04, 5.0), mat="Mat_QuarantineYellow"))
    objs.append(make_sign_box("Bio_NWSign", (0.06, 1.45, 0.44), loc=u2b(-5.80, 3.44, 5.0), face_axis='+X', mat="Mat_SignQuarantine"))
    objs.append(make_ubox("Bio_NWLamp", (0.22, 0.16, 0.22), uloc=(-5.68, 2.94, 5.0), mat="Mat_AmberEmissive"))

    # Rooftop HEPA bio-containment exhaust towers & filter plenums at Y=7.0m (avoid NW notch x<-4, z>4!)
    objs.append(make_ubox("Bio_HepaPlenum", (6.80, 1.45, 3.20), uloc=(2.8, 7.72, -1.8), mat="Mat_Trim_Zinc", bevel=0.03))
    objs.append(make_ubox("Bio_HepaCurb", (7.10, 0.24, 3.50), uloc=(2.8, 7.12, -1.8), mat="Mat_Concrete", bevel=0.02))
    # Yellow biohazard filter module doors
    for fx in (0.6, 2.8, 5.0):
        objs.append(make_ubox(f"Bio_FilterDoor_{fx:.1f}", (1.55, 0.96, 0.08), uloc=(fx, 7.78, -0.18), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"Bio_FilterBand_{fx:.1f}", (1.55, 0.12, 0.10), uloc=(fx, 8.18, -0.17), mat="Mat_QuarantineYellow"))
    # Twin tall HEPA exhaust stacks rising cleanly from plenum (Y=8.4..13.8m)
    for ti, tx in enumerate((1.2, 4.4)):
        objs.append(make_cyl(f"Bio_StackBase_{ti}", 0.56, 0.48, 0.65, 16, loc=u2b(tx, 8.72, -1.8), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"Bio_StackTube_{ti}", 0.42, 0.36, 4.80, 16, loc=u2b(tx, 11.40, -1.8), mat="Mat_Trim_Zinc"))
        objs.append(make_cyl(f"Bio_StackWarn_{ti}", 0.40, 0.39, 0.38, 16, loc=u2b(tx, 12.85, -1.8), mat="Mat_QuarantineYellow"))
        objs.append(make_cyl(f"Bio_StackCap_{ti}", 0.58, 0.46, 0.30, 16, loc=u2b(tx, 13.88, -1.8), mat="Mat_MetalDark"))
    # Secondary negative-pressure blower box & stainless intake ducts
    make_rooftop_hvac_unit(objs, "Bio_NegPress", (-5.2, -3.2), size=(3.6, 1.42, 2.4), roof_y=7.0, dual_fans=True)
    objs.append(make_ubox("Bio_CrossDuct", (5.2, 0.48, 0.52), uloc=(-2.4, 7.58, -1.8), mat="Mat_Trim_Zinc", bevel=0.015))
    objs.append(make_cyl("Bio_RoofRedBeacon", 0.12, 0.12, 0.24, 10, loc=u2b(4.4, 14.14, -1.8), mat="Mat_EmissiveRedCross"))

    export_fbx(objs, os.path.join(out_dir, "Landmark_Klinik_BiohazardWing.fbx"))


# ---------------------------------------------------------------------------
# 5. Landmark_Gewerbe_LoadingDock.fbx — building_gewerbe_medtech
#    24x16m (ox=-12, oz=-8), 2F (roofY=7.0m), industrial_flat, frontSide=W
#    SW notch: u_x in [-12,-8], u_z in [-8,-4] | NE notch: u_x in [8,12], u_z in [4,8]
#    D_EXT Laderampe West: (0,4) W -> u=(-12.0, +1.0) [KEEP uz in [-0.4,+2.4] CLEAR!]
# ---------------------------------------------------------------------------

def build_gewerbe_loading_dock(out_dir):
    clear_scene()
    objs = []

    # Corrugated industrial loading dock canopy along West facade (ux=-12.0..-15.5, uz=-3.2..+3.8)
    objs.append(make_ubox("Med_CanopyDeck", (3.55, 0.20, 7.00), uloc=(-13.78, 3.40, 0.30), urot=(0.0, 0.0, 0.07), mat="Mat_CorrugatedMetal", bevel=0.018, uv_scale=0.35))
    objs.append(make_ubox("Med_CanopyFascia", (0.16, 0.30, 7.12), uloc=(-15.56, 3.26, 0.30), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_ubox("Med_CanopyHazard", (0.20, 0.12, 7.14), uloc=(-15.58, 3.16, 0.30), mat="Mat_QuarantineYellow", bevel=0.006))
    # Outer corner H-columns framing wide 6.4m dock bay (completely clear of D_EXT at uz=+1.0!)
    for cz in (-2.85, 3.45):
        make_h_column(objs, f"Med_Col_{cz:.2f}", u2b(-15.20, 0.0, cz)[:2], 3.16, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.22)
        make_bollard(objs, f"Med_Bollard_{cz:.2f}", (-15.20, 0.0, cz + (-0.52 if cz < 0 else 0.52)), height=0.90, radius=0.085, mat="Mat_QuarantineYellow")
    # Heavy rubber truck dock bumpers flanking D_EXT (-12.0, +1.0) — NOT blocking door!
    for bz in (-0.85, 2.85):
        objs.append(make_ubox(f"Med_BumperMount_{bz:.2f}", (0.16, 0.72, 0.42), uloc=(-12.08, 0.65, bz), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"Med_BumperRubber_{bz:.2f}", (0.22, 0.62, 0.30), uloc=(-12.22, 0.65, bz), mat="Mat_RubberDark", bevel=0.02))
    # Canopy underside bay floodlights
    for lz in (-1.2, 2.2):
        objs.append(make_ubox(f"Med_BayLamp_{lz:.1f}", (0.72, 0.05, 0.26), uloc=(-13.80, 3.24, lz), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"Med_BayGlow_{lz:.1f}", (0.60, 0.03, 0.16), uloc=(-13.80, 3.21, lz), mat="Mat_AmberEmissive"))

    # Corporate MedTech facade fascia signboard mounted high on West wall (clear of canopy & windows!)
    objs.append(make_ubox("Med_BrandFrame", (0.18, 1.35, 8.20), uloc=(-12.10, 5.75, 0.30), mat="Mat_MetalDark", bevel=0.018))
    objs.append(make_ubox("Med_BrandPanel", (0.10, 1.08, 7.80), uloc=(-12.18, 5.75, 0.30), mat="Mat_Plaster_OldTownCream", bevel=0.01))
    objs.append(make_ubox("Med_BrandAccent", (0.12, 0.20, 7.82), uloc=(-12.19, 5.30, 0.30), mat="Mat_MedicalRed"))
    make_red_cross(objs, "Med_BrandCross", (-12.24, 5.82, -2.65), size=0.68, thickness=0.07, face_axis='+X', emissive=False)

    # Rooftop ventilation units & exhaust fans at Y=7.0m (avoid SW & NE notches!)
    make_rooftop_hvac_unit(objs, "Med_HvacMain", (1.2, -1.6), size=(4.0, 1.48, 2.6), roof_y=7.0, dual_fans=True)
    for idx, (vx, vz) in enumerate(((-4.8, 1.8), (-2.2, 1.8), (6.0, -3.6))):
        objs.append(make_ubox(f"Med_VentCurb_{idx}", (1.35, 0.36, 1.35), uloc=(vx, 7.18, vz), mat="Mat_Concrete", bevel=0.018))
        objs.append(make_cyl(f"Med_VentCap_{idx}", 0.52, 0.62, 0.42, 14, loc=u2b(vx, 7.56, vz), mat="Mat_CorrugatedMetal"))

    export_fbx(objs, os.path.join(out_dir, "Landmark_Gewerbe_LoadingDock.fbx"))


# ---------------------------------------------------------------------------
# 6. Landmark_RTW_GarageDoors.fbx — building_rettungswache
#    16x12m (ox=-8, oz=-6), 1F (roofY=3.5m), industrial_flat, frontSide=S
#    NE notch: u_x in [4,8], u_z in [4,6]
#    D_EXT RTW-Tor 1/2/3: S at u=(-7.0, -6.0), (-3.0, -6.0), (+1.0, -6.0)
#    All door openings must remain 100% open below 2.55m!
# ---------------------------------------------------------------------------

def build_rtw_garage_doors(out_dir):
    clear_scene()
    objs = []

    # Crisp Rettungswache parapet attic fascia with bright red emergency stripe & crest
    objs.append(make_ubox("RTW_AtticFascia", (16.16, 0.92, 0.24), uloc=(0.0, 3.86, -6.10), mat="Mat_Plaster_OldTownCream", bevel=0.016))
    objs.append(make_ubox("RTW_AtticCap", (16.26, 0.12, 0.36), uloc=(0.0, 4.36, -6.10), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_ubox("RTW_RedStripe", (16.20, 0.24, 0.28), uloc=(0.0, 3.58, -6.12), mat="Mat_MedicalRed", bevel=0.008))
    # Side return stripes (W/E short returns)
    for sx in (-1.0, 1.0):
        objs.append(make_ubox(f"RTW_SideBand_{sx:.0f}", (0.20, 0.24, 10.0), uloc=(sx * 8.08, 3.58, -1.0), mat="Mat_MedicalRed"))
    # Central glowing Red Cross medallion on attic fascia
    make_red_cross(objs, "RTW_CrossMain", (-3.0, 3.92, -6.26), size=0.62, thickness=0.08, face_axis='+Y', emissive=True)

    # Decorative rolled-up Rolltor shutter housings above the 3 South RTW bays (x=-7, -3, +1)!
    # Bottom of housing at uy=2.62m -> completely clears the entire D_EXT doorway height!
    for idx, bx in enumerate((-7.0, -3.0, 1.0)):
        objs.append(make_ubox(f"RTW_RollBox_{idx}", (2.18, 0.42, 0.38), uloc=(bx, 2.84, -6.20), mat="Mat_Trim_Zinc", bevel=0.014))
        objs.append(make_cyl(f"RTW_RollSlats_{idx}", 0.16, 0.16, 1.98, 12, loc=u2b(bx, 2.66, -6.18), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_CorrugatedMetal"))
        # Yellow/black side guide rail jambs OUTSIDE doorway opening (bx ± 1.02m)
        for sx in (-1.0, 1.0):
            objs.append(make_ubox(f"RTW_Guide_{idx}_{sx:.0f}", (0.12, 2.64, 0.14), uloc=(bx + sx * 1.02, 1.32, -6.08), mat="Mat_MetalDark", bevel=0.006))
            objs.append(make_ubox(f"RTW_GuideWarn_{idx}_{sx:.0f}", (0.13, 0.65, 0.16), uloc=(bx + sx * 1.02, 0.42, -6.09), mat="Mat_QuarantineYellow"))
        # Compact bay awning hood right above shutter box
        objs.append(make_ubox(f"RTW_BayHood_{idx}", (2.40, 0.12, 1.15), uloc=(bx, 3.16, -6.58), mat="Mat_MetalDark", bevel=0.01))
        # Blue & Amber warning strobe beacons mounted between/above RTW bays
        objs.append(make_ubox(f"RTW_LightBar_{idx}", (0.92, 0.18, 0.22), uloc=(bx, 3.30, -6.96), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_ubox(f"RTW_BlueLens_{idx}", (0.28, 0.14, 0.14), uloc=(bx - 0.26, 3.30, -7.06), mat="Mat_CarBodyPoliceBlue"))
        objs.append(make_ubox(f"RTW_AmberLens_{idx}", (0.28, 0.14, 0.14), uloc=(bx + 0.26, 3.30, -7.06), mat="Mat_AmberEmissive"))

    # Rooftop dispatch radio antenna mast & ventilation box at Y=3.5m (avoid NE notch!)
    objs.append(make_ubox("RTW_RoofVent", (2.20, 0.85, 1.65), uloc=(-2.4, 3.92, 1.8), mat="Mat_Trim_Zinc", bevel=0.02))
    objs.append(make_ubox("RTW_AntBase", (0.85, 0.24, 0.85), uloc=(5.6, 3.62, -2.0), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_cyl("RTW_AntMast", 0.08, 0.04, 4.90, 8, loc=u2b(5.6, 6.18, -2.0), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("RTW_AntCross", 0.03, 0.03, 1.35, 6, loc=u2b(5.6, 7.65, -2.0), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_MetalDark"))
    objs.append(make_cyl("RTW_AntBeacon", 0.10, 0.10, 0.22, 10, loc=u2b(5.6, 8.72, -2.0), mat="Mat_AmberEmissive"))

    export_fbx(objs, os.path.join(out_dir, "Landmark_RTW_GarageDoors.fbx"))


# ---------------------------------------------------------------------------
# 7. Landmark_Klinik_ChimneyStack.fbx — building_energiezentrale
#    16x12m (ox=-8, oz=-6), 1F (roofY=3.5m), industrial_flat, frontSide=N
#    SE notch: u_x in [4,8], u_z in [-6,-2]
#    D_EXT Nord-Tor: (2,5) N -> u=(-3.0, +6.0)
#    D_EXT Hof-Zugang: (6,2) S -> u=(+5.0, -2.0)
# ---------------------------------------------------------------------------

def build_klinik_chimney_stack(out_dir):
    clear_scene()
    objs = []

    # High Klinik CHP steel chimney stack (h = 16.0m above roof -> Y=3.5..19.5m!)
    sx, sz = -2.2, -2.2
    # Concrete base plinth anchored solidly into roof deck (Y=3.1..4.7m)
    objs.append(make_ubox("CHP_StackCurb", (2.80, 1.60, 2.80), uloc=(sx, 3.90, sz), mat="Mat_Concrete", bevel=0.03))
    objs.append(make_ubox("CHP_StackCollar", (2.10, 0.22, 2.10), uloc=(sx, 4.78, sz), mat="Mat_MetalDark", bevel=0.02))
    # Main tapered steel flue rising to Y=19.5m
    objs.append(make_cyl("CHP_StackLower", 0.78, 0.68, 7.60, 20, loc=u2b(sx, 8.55, sz), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("CHP_StackUpper", 0.68, 0.56, 7.20, 20, loc=u2b(sx, 15.90, sz), mat="Mat_Trim_Zinc"))
    # Flanged structural rings
    for fy, fr in ((6.2, 0.84), (9.2, 0.79), (12.2, 0.74), (15.2, 0.70), (18.2, 0.64)):
        objs.append(make_cyl(f"CHP_Flange_{fy:.1f}", fr, fr, 0.14, 20, loc=u2b(sx, fy, sz), mat="Mat_MetalDark"))
    # Classic red-white aviation warning rings near top (Y=15.4..19.0m)
    for idx, (wy, wmat) in enumerate(((15.8, "Mat_MedicalRed"), (16.9, "Mat_Plaster_OldTownCream"), (18.0, "Mat_MedicalRed"), (19.0, "Mat_Plaster_OldTownCream"))):
        objs.append(make_cyl(f"CHP_WarnRing_{idx}", 0.66 - idx * 0.02, 0.64 - idx * 0.02, 0.92, 20, loc=u2b(sx, wy, sz), mat=wmat))
    # Exhaust crown & red aviation obstruction beacon
    objs.append(make_cyl("CHP_StackCrown", 0.68, 0.60, 0.28, 20, loc=u2b(sx, 19.48, sz), mat="Mat_MetalDark"))
    objs.append(make_cyl("CHP_TopBeaconPole", 0.04, 0.04, 0.65, 8, loc=u2b(sx + 0.54, 19.82, sz), mat="Mat_MetalDark"))
    objs.append(make_cyl("CHP_TopBeacon", 0.13, 0.13, 0.26, 10, loc=u2b(sx + 0.54, 20.18, sz), mat="Mat_EmissiveRedCross"))

    # Circular maintenance platform & safety railing at Y=12.2m
    plat_y = 12.25
    bl_xy = u2b(sx, 0.0, sz)[:2]
    objs.append(make_hollow_ring("CHP_Platform", 0.68, 1.56, plat_y - 0.14, plat_y, segments=20, loc=(bl_xy[0], bl_xy[1], 0.0), mat="Mat_MetalDark"))
    for i in range(10):
        a0 = (2.0 * math.pi * i) / 10.0
        a1 = (2.0 * math.pi * (i + 1)) / 10.0
        p0 = (bl_xy[0] + math.cos(a0) * 1.50, bl_xy[1] + math.sin(a0) * 1.50, plat_y)
        p1 = (bl_xy[0] + math.cos(a1) * 1.50, bl_xy[1] + math.sin(a1) * 1.50, plat_y)
        objs.append(make_box_between(f"CHP_PlatTop_{i}", (p0[0], p0[1], plat_y + 1.08), (p1[0], p1[1], plat_y + 1.08), 0.05, 0.05, mat="Mat_QuarantineYellow"))
        objs.append(make_box_between(f"CHP_PlatMid_{i}", (p0[0], p0[1], plat_y + 0.55), (p1[0], p1[1], plat_y + 0.55), 0.035, 0.035, mat="Mat_Trim_Zinc"))
        objs.append(make_box(f"CHP_PlatPost_{i}", (0.05, 0.05, 1.08), loc=(p0[0], p0[1], plat_y + 0.54), mat="Mat_MetalDark"))
    # Vertical maintenance ladder on East side from roof (Y=3.5m) up to platform (Y=12.4m)
    for lz in (-0.24, 0.24):
        objs.append(make_ubox(f"CHP_LadRail_{lz:.2f}", (0.06, 9.0, 0.06), uloc=(sx + 0.92, 8.0, sz + lz), mat="Mat_MetalDark"))
    for ri in range(22):
        objs.append(make_ubox(f"CHP_LadRung_{ri}", (0.05, 0.04, 0.48), uloc=(sx + 0.92, 3.85 + ri * 0.39, sz), mat="Mat_Trim_Zinc"))

    # Twin secondary boiler exhaust flues & insulated steam header pipes on roof
    objs.append(make_ubox("CHP_BoilerBox", (4.60, 1.45, 2.80), uloc=(2.2, 4.22, 1.8), mat="Mat_CorrugatedMetal", bevel=0.025))
    for rx in (1.0, 3.2):
        objs.append(make_cyl(f"CHP_SubFlue_{rx:.1f}", 0.26, 0.24, 2.80, 12, loc=u2b(rx, 6.20, 1.8), mat="Mat_Trim_Zinc"))
        objs.append(make_cyl(f"CHP_SubCap_{rx:.1f}", 0.38, 0.14, 0.20, 12, loc=u2b(rx, 7.66, 1.8), mat="Mat_MetalDark"))
    objs.append(make_cyl_between("CHP_PipeA", u2b(-1.3, 4.35, -1.6), u2b(0.2, 4.35, 1.8), 0.20, 12, mat="Mat_Trim_Zinc"))
    objs.append(make_cyl_between("CHP_PipeB", u2b(-1.7, 4.35, -1.2), u2b(-0.2, 4.35, 1.8), 0.15, 12, mat="Mat_MetalDark"))

    # Ground-level finned electrical transformer unit tucked inside SE notch (clear of Hof-Zugang at (+5,-2)!)
    tx, tz = 6.20, -4.65
    objs.append(make_ubox("CHP_TransPad", (2.80, 0.24, 2.10), uloc=(tx, 0.12, tz), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_ubox("CHP_TransBody", (2.05, 1.65, 1.25), uloc=(tx, 1.06, tz), mat="Mat_Furn_SteelGrey", bevel=0.025))
    # Cooling radiator fins along South & North faces of transformer
    for fi in range(-4, 5):
        fx = tx + fi * 0.22
        objs.append(make_ubox(f"CHP_FinS_{fi}", (0.045, 1.38, 0.28), uloc=(fx, 1.06, tz - 0.72), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"CHP_FinN_{fi}", (0.045, 1.38, 0.28), uloc=(fx, 1.06, tz + 0.72), mat="Mat_MetalDark"))
    # Ceramic HV insulator bushings atop transformer
    for bx in (-0.55, 0.0, 0.55):
        objs.append(make_cyl(f"CHP_Bushing_{bx:.2f}", 0.09, 0.055, 0.56, 10, loc=u2b(tx + bx, 2.16, tz), mat="Mat_ClinkerBrick"))
    # Protective yellow corner bollards
    make_bollard(objs, "CHP_TransBolW", (tx - 1.32, 0.0, tz - 0.92), height=0.84, radius=0.075, mat="Mat_QuarantineYellow")
    make_bollard(objs, "CHP_TransBolE", (tx + 1.32, 0.0, tz - 0.92), height=0.84, radius=0.075, mat="Mat_QuarantineYellow")

    # Cantilevered rain hood & hazard sign over Nord-Tor (-3.0, +6.0), facing North ('-Y' Blender)
    objs.append(make_ubox("CHP_NordHood", (3.00, 0.16, 1.35), uloc=(-3.0, 2.96, 6.68), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_ubox("CHP_NordStripe", (3.04, 0.12, 0.08), uloc=(-3.0, 2.96, 7.36), mat="Mat_QuarantineYellow"))
    objs.append(make_sign_box("CHP_NordSign", (1.82, 0.06, 0.54), loc=u2b(-3.0, 3.44, 6.18), face_axis='-Y', mat="Mat_SignQuarantine"))

    export_fbx(objs, os.path.join(out_dir, "Landmark_Klinik_ChimneyStack.fbx"))


# ---------------------------------------------------------------------------
# 8. Landmark_Spedition_TruckBay.fbx — building_spedition_nord
#    20x12m (ox=-10, oz=-6), 1F (roofY=3.5m), industrial_flat, frontSide=W
#    SW notch: u_x in [-10,-6], u_z in [-6,-2]
#    D_EXT Rampe West: (0,3) W -> u=(-10.0, +1.0) [KEEP uz in [-0.4,+2.4] CLEAR!]
# ---------------------------------------------------------------------------

def build_spedition_truck_bay(out_dir):
    clear_scene()
    objs = []

    # Wide LKW loading-bay canopy projecting West (ux=-10.0..-13.6, uz=-1.8..+3.8)
    objs.append(make_ubox("Sped_CanopyDeck", (3.65, 0.20, 5.65), uloc=(-11.82, 3.24, 1.00), urot=(0.0, 0.0, 0.05), mat="Mat_CorrugatedMetal", bevel=0.018, uv_scale=0.35))
    objs.append(make_ubox("Sped_CanopyFascia", (0.16, 0.28, 5.75), uloc=(-13.66, 3.16, 1.00), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_ubox("Sped_CanopyHazard", (0.20, 0.12, 5.78), uloc=(-13.68, 3.04, 1.00), mat="Mat_QuarantineYellow"))

    # Twin slender outer columns framing clear 5.2m truck opening (keeps D_EXT at uz=+1.0 open!)
    for cz in (-1.62, 3.62):
        make_h_column(objs, f"Sped_Col_{cz:.2f}", u2b(-13.30, 0.0, cz)[:2], 3.02, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.22)
        make_bollard(objs, f"Sped_Bollard_{cz:.2f}", (-13.30, 0.0, cz + (-0.42 if cz < 0 else 0.42)), height=0.88, radius=0.085, mat="Mat_QuarantineYellow")
    # Heavy rubber truck dock bumpers flanking West door (-10.0, +1.0)
    for bz in (-0.68, 2.68):
        objs.append(make_ubox(f"Sped_BumperPlate_{bz:.2f}", (0.16, 0.78, 0.42), uloc=(-10.08, 0.68, bz), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"Sped_BumperRub_{bz:.2f}", (0.22, 0.66, 0.30), uloc=(-10.22, 0.68, bz), mat="Mat_RubberDark", bevel=0.02))

    # Door-number plaques (Tor-Schilder) & bay floodlights mounted on front canopy fascia
    for idx, tz in enumerate((-0.45, 2.45)):
        objs.append(make_ubox(f"Sped_DoorNumBack_{idx}", (0.10, 0.56, 0.86), uloc=(-13.76, 3.56, tz), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_ubox(f"Sped_DoorNumFace_{idx}", (0.06, 0.44, 0.72), uloc=(-13.82, 3.56, tz), mat="Mat_Plaster_OldTownCream"))
        objs.append(make_ubox(f"Sped_DoorNumBand_{idx}", (0.07, 0.12, 0.72), uloc=(-13.83, 3.70, tz), mat="Mat_QuarantineYellow"))
    # Overhead halogen floodlights
    for lz in (-1.2, 1.0, 3.2):
        objs.append(make_ubox(f"Sped_FloodArm_{lz:.1f}", (0.48, 0.08, 0.08), uloc=(-13.84, 3.54, lz), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"Sped_FloodBody_{lz:.1f}", (0.22, 0.16, 0.32), uloc=(-14.08, 3.48, lz), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"Sped_FloodGlow_{lz:.1f}", (0.06, 0.12, 0.24), uloc=(-14.20, 3.46, lz), mat="Mat_AmberEmissive"))

    # Small cantilevered hood over Rampe Nord (+5.0, +6.0)
    objs.append(make_ubox("Sped_NordHood", (3.20, 0.14, 1.25), uloc=(5.0, 2.98, 6.62), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_ubox("Sped_NordStripe", (3.24, 0.10, 0.08), uloc=(5.0, 2.98, 7.26), mat="Mat_QuarantineYellow"))

    # Rooftop ventilation units at Y=3.5m (avoid SW notch!)
    make_rooftop_hvac_unit(objs, "Sped_RoofHvac", (2.4, 0.8), size=(3.2, 1.15, 2.2), roof_y=3.5, dual_fans=False)
    for ex in (-3.2, -0.8):
        objs.append(make_cyl(f"Sped_RoofFan_{ex:.1f}", 0.46, 0.56, 0.52, 14, loc=u2b(ex, 3.76, 1.6), mat="Mat_CorrugatedMetal"))

    export_fbx(objs, os.path.join(out_dir, "Landmark_Spedition_TruckBay.fbx"))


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
    build_klinik_main_emergency_canopy(landmarks_dir)
    build_klinik_skybridge_north(landmarks_dir)
    build_klinik_biohazard_wing(landmarks_dir)
    build_gewerbe_loading_dock(landmarks_dir)
    build_rtw_garage_doors(landmarks_dir)
    build_klinik_chimney_stack(landmarks_dir)
    build_spedition_truck_bay(landmarks_dir)

    build_hospital_bed_v4(props_dir)
    build_operating_table_v4(props_dir)
    build_lab_bench_v4(props_dir)

    print(f"=== All 11 Sector 04 Klinik Kit & InteriorProp FBXs built under {base_dir} ===")


if __name__ == "__main__":
    main()
