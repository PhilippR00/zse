"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Sector 05 (Map05_Bahnhof / Güterbahnhof & Sperr-Checkpoint) Kit
Single-Owner builder exporting exactly 14 Sector 05 FBX assets to:
  Assets/_Project/Art/Models/Architecture/Landmarks/

Coordinate Convention (verified Phase-0 Blender->Unity FBX export):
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

Materials: strictly existing Assets/_Project/Art/Materials/*.mat names ONLY.

Run via:
  blender --background --python Tools/Blender/build_sector05_bahnhof_kit.py -- Assets/_Project/Art/Models/Architecture/Landmarks
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

FH = 3.5

# Verified existing ZSE material preview colors (100% matched to Assets/_Project/Art/Materials/*.mat)
MAT_COLORS = {
    "Mat_AsphaltRoad": (0.16, 0.16, 0.17, 1.0),
    "Mat_Concrete": (0.56, 0.55, 0.52, 1.0),
    "Mat_BunkerConcrete": (0.44, 0.44, 0.42, 1.0),
    "Mat_PrecastConcrete_Box": (0.62, 0.63, 0.60, 1.0),
    "Mat_CurbGranite": (0.48, 0.48, 0.49, 1.0),
    "Mat_SidewalkConcrete": (0.66, 0.66, 0.63, 1.0),
    "Mat_SoilDark": (0.24, 0.20, 0.16, 1.0),
    "Mat_Plaster_OldTownCream": (0.86, 0.83, 0.76, 1.0),
    "Mat_Plaster_MutedSage": (0.58, 0.62, 0.54, 1.0),
    "Mat_ClinkerBrick": (0.46, 0.24, 0.19, 1.0),
    "Mat_Clinker_DarkBrown": (0.30, 0.18, 0.15, 1.0),
    "Mat_MetalDark": (0.15, 0.16, 0.18, 1.0),
    "Mat_Trim_Zinc": (0.62, 0.65, 0.69, 1.0),
    "Mat_Trim_WarmWood": (0.46, 0.30, 0.18, 1.0),
    "Mat_WoodWeathered": (0.36, 0.27, 0.19, 1.0),
    "Mat_CorrugatedMetal": (0.38, 0.41, 0.44, 1.0),
    "Mat_ContainerRust": (0.38, 0.22, 0.18, 1.0),
    "Mat_Roof_BitumenFlat": (0.14, 0.14, 0.15, 1.0),
    "Mat_RoofSlate": (0.20, 0.22, 0.26, 1.0),
    "Mat_Furn_SteelGrey": (0.36, 0.44, 0.48, 1.0),
    "Mat_Furn_MutedFabric": (0.42, 0.47, 0.39, 1.0),
    "Mat_CarBodyOlive": (0.27, 0.32, 0.22, 1.0),
    "Mat_Hub20_LockerBlue": (0.10, 0.30, 0.72, 1.0),
    "Mat_ParkingLineWhite": (0.86, 0.86, 0.82, 1.0),
    "Mat_RubberDark": (0.10, 0.10, 0.11, 1.0),
    "Mat_Sandbag": (0.58, 0.52, 0.40, 1.0),
    "Mat_WindowDark": (0.06, 0.08, 0.11, 1.0),
    "Mat_WindowGlass_Clear": (0.68, 0.80, 0.86, 0.34),
    "Mat_EmissiveRedCross": (0.94, 0.10, 0.10, 1.0),
    "Mat_MedicalRed": (0.76, 0.12, 0.12, 1.0),
    "Mat_AmberEmissive": (1.00, 0.72, 0.22, 1.0),
    "Mat_QuarantineYellow": (0.88, 0.70, 0.12, 1.0),
    "Mat_SignQuarantine": (0.84, 0.66, 0.14, 1.0),
    "Mat_LampEmissive": (0.96, 0.97, 0.90, 1.0),
}


def u2b(ux: float, uy: float, uz: float):
    """Converts Unity building-local (X=East, Y=Up, Z=North) to Blender (X, Y, Z)."""
    return (-ux, -uz, uy)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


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
            offset=min(bevel, min(r1, r2, depth) * 0.35),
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


def make_prism_u(name, profile_u_start, profile_u_end, mat="Mat_Concrete", uv_scale=0.25):
    """Builds a watertight lofted solid between two matching Unity-space vertex rings (counter-clockwise or arbitrary)."""
    bm = bmesh.new()
    v_a = [bm.verts.new(u2b(*p)) for p in profile_u_start]
    v_b = [bm.verts.new(u2b(*p)) for p in profile_u_end]
    n = len(v_a)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((v_a[i], v_a[j], v_b[j], v_b[i]))
    bm.faces.new(list(reversed(v_a)))
    bm.faces.new(v_b)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_rect_slab_u(name, x0, x1, y0_bot, y0_top, z0, y1_bot, y1_top, z1, mat="Mat_Concrete", uv_scale=0.25):
    """Builds an exact sloped rectangular deck/beam spanning z0->z1 in Unity space."""
    prof0 = [(x0, y0_bot, z0), (x1, y0_bot, z0), (x1, y0_top, z0), (x0, y0_top, z0)]
    prof1 = [(x0, y1_bot, z1), (x1, y1_bot, z1), (x1, y1_top, z1), (x0, y1_top, z1)]
    return make_prism_u(name, prof0, prof1, mat=mat, uv_scale=uv_scale)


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


def make_h_column(objs, prefix, bloc_xy, height, z_base=0.0, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.24):
    x, y = bloc_xy
    objs.append(make_box(f"{prefix}_Plinth", (w + 0.18, w + 0.18, 0.16), loc=(x, y, z_base + 0.08), mat=base_mat, bevel=0.015))
    objs.append(make_box(f"{prefix}_BasePlate", (w + 0.09, w + 0.09, 0.03), loc=(x, y, z_base + 0.175), mat=mat, bevel=0.005))
    ch = max(0.2, height - 0.19)
    cz = z_base + 0.19 + ch * 0.5
    objs.append(make_box(f"{prefix}_Web", (w * 0.72, 0.036, ch), loc=(x, y, cz), mat=mat, bevel=0.004))
    objs.append(make_box(f"{prefix}_FlangeL", (0.038, w, ch), loc=(x - w * 0.38, y, cz), mat=mat, bevel=0.005))
    objs.append(make_box(f"{prefix}_FlangeR", (0.038, w, ch), loc=(x + w * 0.38, y, cz), mat=mat, bevel=0.005))
    objs.append(make_box(f"{prefix}_Cap", (w + 0.09, w + 0.09, 0.04), loc=(x, y, z_base + height - 0.02), mat=mat, bevel=0.006))


def make_bollard(objs, prefix, uloc, height=0.90, radius=0.085, mat="Mat_QuarantineYellow"):
    ux, uy, uz = uloc
    objs.append(make_cyl(f"{prefix}_Base", radius + 0.04, radius + 0.04, 0.05, 10, loc=u2b(ux, uy + 0.025, uz), mat="Mat_MetalDark"))
    objs.append(make_cyl(f"{prefix}_Shaft", radius, radius, height, 12, loc=u2b(ux, uy + height * 0.5, uz), mat=mat))
    objs.append(make_cyl(f"{prefix}_Band", radius + 0.008, radius + 0.008, 0.12, 12, loc=u2b(ux, uy + height - 0.18, uz), mat="Mat_MetalDark"))
    objs.append(make_cyl(f"{prefix}_Cap", radius, radius * 0.55, 0.06, 12, loc=u2b(ux, uy + height + 0.03, uz), mat="Mat_MetalDark"))


def make_red_cross(objs, prefix, ucenter, size=1.0, thickness=0.10, face_axis='+Y', emissive=True):
    mat = "Mat_EmissiveRedCross" if emissive else "Mat_MedicalRed"
    arm = size * 0.30
    ux, uy, uz = ucenter
    if face_axis in ('+Y', '-Y'):
        objs.append(make_ubox(f"{prefix}_H", (size, arm, thickness), uloc=(ux, uy, uz), mat=mat, bevel=0.006))
        objs.append(make_ubox(f"{prefix}_V", (arm, size, thickness), uloc=(ux, uy, uz), mat=mat, bevel=0.006))
    elif face_axis in ('+X', '-X'):
        objs.append(make_ubox(f"{prefix}_H", (thickness, arm, size), uloc=(ux, uy, uz), mat=mat, bevel=0.006))
        objs.append(make_ubox(f"{prefix}_V", (thickness, size, arm), uloc=(ux, uy, uz), mat=mat, bevel=0.006))
    else:  # Flat roof facing +Y in Unity (+Z in Blender)
        objs.append(make_ubox(f"{prefix}_H", (size, thickness, arm), uloc=(ux, uy, uz), mat=mat, bevel=0.006))
        objs.append(make_ubox(f"{prefix}_V", (arm, thickness, size), uloc=(ux, uy, uz), mat=mat, bevel=0.006))


def make_railing_u(objs, prefix, u1, u2, height=1.10, post_step=2.2, mat="Mat_Trim_Zinc"):
    v1 = Vector(u2b(*u1))
    v2 = Vector(u2b(*u2))
    length = (v2 - v1).length
    if length < 0.25:
        return
    up = Vector((0, 0, 1))
    objs.append(make_box_between(f"{prefix}_Top", v1 + up * height, v2 + up * height, 0.055, 0.055, mat=mat))
    objs.append(make_box_between(f"{prefix}_Mid", v1 + up * (height * 0.52), v2 + up * (height * 0.52), 0.036, 0.036, mat=mat))
    objs.append(make_box_between(f"{prefix}_Kick", v1 + up * 0.08, v2 + up * 0.08, 0.030, 0.13, mat="Mat_MetalDark"))
    n_spans = max(1, int(round(length / post_step)))
    for i in range(n_spans + 1):
        t = i / n_spans
        p = v1.lerp(v2, t)
        objs.append(make_box(f"{prefix}_Post_{i}", (0.054, 0.054, height), loc=(p.x, p.y, p.z + height * 0.5), mat="Mat_MetalDark", bevel=0.005))


def make_ladder_u(objs, prefix, u_bot, u_top, width=0.46, rail_axis='X', step=0.34, mat="Mat_MetalDark", rung_mat="Mat_Trim_Zinc"):
    """Builds a clean vertical ladder between u_bot and u_top in Unity space."""
    bx, by, bz = u_bot
    tx, ty, tz = u_top
    half_w = width * 0.5
    off = Vector((half_w, 0, 0)) if rail_axis == 'X' else Vector((0, 0, half_w))
    for si, sgn in enumerate((-1.0, 1.0)):
        p1 = u2b(bx + off.x * sgn, by, bz + off.z * sgn)
        p2 = u2b(tx + off.x * sgn, ty, tz + off.z * sgn)
        objs.append(make_box_between(f"{prefix}_Rail_{si}", p1, p2, 0.05, 0.06, mat=mat))
    v_bot = Vector((bx, by, bz))
    v_top = Vector((tx, ty, tz))
    length = (v_top - v_bot).length
    n_rungs = max(2, int(length / step))
    for ri in range(1, n_rungs):
        t = ri / n_rungs
        c = v_bot.lerp(v_top, t)
        p1 = u2b(c.x - off.x, c.y, c.z - off.z)
        p2 = u2b(c.x + off.x, c.y, c.z + off.z)
        objs.append(make_cyl_between(f"{prefix}_Rung_{ri}", p1, p2, 0.018, 6, mat=rung_mat))


def make_sandbag_course_u(objs, prefix, u1, u2, y_base, courses=3, bag_h=0.22, bag_d=0.36, mat="Mat_Sandbag"):
    """Builds staggered courses of plump beveled sandbags connecting u1->u2 (XZ in Unity)."""
    p1 = Vector((u1[0], 0.0, u1[1]))
    p2 = Vector((u2[0], 0.0, u2[1]))
    span = (p2 - p1).length
    if span < 0.35:
        return
    ang = math.atan2(p2.z - p1.z, p2.x - p1.x)
    # Note u2b flips X and Z; yaw around Unity +Y corresponds to rotation around Blender +Z by -ang? No, (+ux, +uz) -> (-bx, -by) which is +180° -> same atan2!
    # Check: (cos a, sin a) in Unity -> (-cos a, -sin a) in Blender -> angle is a + pi, so box along Blender X rotated by ang matches!
    for c in range(courses):
        bag_len = 0.62
        n_bags = max(1, int(round(span / bag_len)))
        actual_len = span / n_bags
        stagger = (actual_len * 0.45) if (c % 2 == 1 and n_bags > 1) else 0.0
        for i in range(n_bags):
            t0 = (i * actual_len + stagger * (0.5 if i == 0 else 0.0))
            if c % 2 == 1 and n_bags > 1 and i == n_bags - 1:
                continue
            dist = (i + 0.5) * actual_len + stagger
            if dist > span - actual_len * 0.15:
                continue
            t = dist / span
            cx = p1.x + (p2.x - p1.x) * t
            cz = p1.z + (p2.z - p1.z) * t
            cy = y_base + (c + 0.5) * bag_h
            b_len = actual_len * 0.96
            objs.append(make_box(
                f"{prefix}_C{c}_{i}",
                (b_len, bag_d - c * 0.015, bag_h * 1.02),
                loc=u2b(cx, cy, cz),
                rot=(0.0, 0.0, ang),
                mat=mat,
                bevel=0.055,
                uv_scale=0.55,
            ))


def make_cantilever_hood_u(objs, prefix, wall_u, face_dir, width=3.2, proj=1.35, y_top=3.05):
    """Builds a column-free cantilevered rain hood over a D_EXT doorway (guaranteed 0 blocking)."""
    wx, wz = wall_u
    if face_dir == 'S':
        objs.append(make_ubox(f"{prefix}_Deck", (width, 0.14, proj), uloc=(wx, y_top, wz - proj * 0.5), mat="Mat_MetalDark", bevel=0.012))
        objs.append(make_ubox(f"{prefix}_Trim", (width + 0.06, 0.12, 0.09), uloc=(wx, y_top - 0.02, wz - proj), mat="Mat_QuarantineYellow"))
        objs.append(make_ubox(f"{prefix}_Lamp", (0.75, 0.05, 0.22), uloc=(wx, y_top - 0.09, wz - proj * 0.52), mat="Mat_AmberEmissive"))
        for sx in (-1.0, 1.0):
            objs.append(make_box_between(f"{prefix}_Tie_{sx:.0f}", u2b(wx + sx * (width * 0.42), y_top + 0.65, wz), u2b(wx + sx * (width * 0.42), y_top + 0.05, wz - proj * 0.85), 0.05, 0.05, mat="Mat_Trim_Zinc"))
    elif face_dir == 'N':
        objs.append(make_ubox(f"{prefix}_Deck", (width, 0.14, proj), uloc=(wx, y_top, wz + proj * 0.5), mat="Mat_MetalDark", bevel=0.012))
        objs.append(make_ubox(f"{prefix}_Trim", (width + 0.06, 0.12, 0.09), uloc=(wx, y_top - 0.02, wz + proj), mat="Mat_QuarantineYellow"))
        objs.append(make_ubox(f"{prefix}_Lamp", (0.75, 0.05, 0.22), uloc=(wx, y_top - 0.09, wz + proj * 0.52), mat="Mat_AmberEmissive"))
        for sx in (-1.0, 1.0):
            objs.append(make_box_between(f"{prefix}_Tie_{sx:.0f}", u2b(wx + sx * (width * 0.42), y_top + 0.65, wz), u2b(wx + sx * (width * 0.42), y_top + 0.05, wz + proj * 0.85), 0.05, 0.05, mat="Mat_Trim_Zinc"))
    elif face_dir == 'W':
        objs.append(make_ubox(f"{prefix}_Deck", (proj, 0.14, width), uloc=(wx - proj * 0.5, y_top, wz), mat="Mat_MetalDark", bevel=0.012))
        objs.append(make_ubox(f"{prefix}_Trim", (0.09, 0.12, width + 0.06), uloc=(wx - proj, y_top - 0.02, wz), mat="Mat_QuarantineYellow"))
        objs.append(make_ubox(f"{prefix}_Lamp", (0.22, 0.05, 0.75), uloc=(wx - proj * 0.52, y_top - 0.09, wz), mat="Mat_AmberEmissive"))
        for sz in (-1.0, 1.0):
            objs.append(make_box_between(f"{prefix}_Tie_{sz:.0f}", u2b(wx, y_top + 0.65, wz + sz * (width * 0.42)), u2b(wx - proj * 0.85, y_top + 0.05, wz + sz * (width * 0.42)), 0.05, 0.05, mat="Mat_Trim_Zinc"))
    elif face_dir == 'E':
        objs.append(make_ubox(f"{prefix}_Deck", (proj, 0.14, width), uloc=(wx + proj * 0.5, y_top, wz), mat="Mat_MetalDark", bevel=0.012))
        objs.append(make_ubox(f"{prefix}_Trim", (0.09, 0.12, width + 0.06), uloc=(wx + proj, y_top - 0.02, wz), mat="Mat_QuarantineYellow"))
        objs.append(make_ubox(f"{prefix}_Lamp", (0.22, 0.05, 0.75), uloc=(wx + proj * 0.52, y_top - 0.09, wz), mat="Mat_AmberEmissive"))
        for sz in (-1.0, 1.0):
            objs.append(make_box_between(f"{prefix}_Tie_{sz:.0f}", u2b(wx, y_top + 0.65, wz + sz * (width * 0.42)), u2b(wx + proj * 0.85, y_top + 0.05, wz + sz * (width * 0.42)), 0.05, 0.05, mat="Mat_Trim_Zinc"))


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
    print(f"[S05 FBX] Exported {os.path.basename(out_path)} ({len(exported)} mat-meshes, from {len(objs)} parts)")


# ---------------------------------------------------------------------------
# Shared Railcar Bogie & Underframe Builder (16.0m total incl. buffers, gauge 1.435m)
# Pivot (0,0,0) EXACTLY at railhead level (wheel tread bottoms at Y == 0.00m!)
# ---------------------------------------------------------------------------

def build_railcar_underframe(objs, prefix="RC", deck_y=0.85, body_half_len=7.40, body_half_w=1.56):
    gauge_half = 0.7175  # exact standard gauge 1.435m
    wheel_r = 0.42

    # 2 Bogies centered at Z = ±4.60m
    for bi, bz in enumerate((-4.60, 4.60)):
        # Bogie side frames outside wheels
        for sx in (-1.0, 1.0):
            fx = sx * (gauge_half + 0.24)
            objs.append(make_ubox(f"{prefix}_BogFrame_{bi}_{sx:.0f}", (0.14, 0.28, 2.65), uloc=(fx, wheel_r + 0.04, bz), mat="Mat_MetalDark", bevel=0.015))
            objs.append(make_ubox(f"{prefix}_BogSpring_{bi}_{sx:.0f}", (0.18, 0.22, 0.36), uloc=(fx, wheel_r + 0.16, bz), mat="Mat_ContainerRust", bevel=0.012))
            for dz in (-0.90, 0.90):
                objs.append(make_ubox(f"{prefix}_AxleBox_{bi}_{sx:.0f}_{dz:.1f}", (0.20, 0.24, 0.24), uloc=(fx + sx * 0.03, wheel_r, bz + dz), mat="Mat_MetalDark", bevel=0.014))
        # Bogie bolster crossbar connecting to underframe
        objs.append(make_ubox(f"{prefix}_Bolster_{bi}", (2.10, 0.22, 0.46), uloc=(0.0, wheel_r + 0.28, bz), mat="Mat_MetalDark", bevel=0.012))
        # 2 wheelsets per bogie (wheel bottom EXACTLY at Y = 0.00m!)
        for ai, dz in enumerate((-0.90, 0.90)):
            az = bz + dz
            objs.append(make_cyl(f"{prefix}_Axle_{bi}_{ai}", 0.085, 0.085, gauge_half * 2.0 + 0.42, 12, loc=u2b(0.0, wheel_r, az), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_MetalDark"))
            for sx in (-1.0, 1.0):
                wx = sx * gauge_half
                # Steel tire rim (outer edge) + darker recessed web hub
                objs.append(make_cyl(f"{prefix}_Wheel_{bi}_{ai}_{sx:.0f}", wheel_r, wheel_r, 0.13, 20, loc=u2b(wx, wheel_r, az), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_Trim_Zinc"))
                objs.append(make_cyl(f"{prefix}_WheelHub_{bi}_{ai}_{sx:.0f}", wheel_r * 0.68, wheel_r * 0.68, 0.15, 16, loc=u2b(wx, wheel_r, az), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_MetalDark"))

    # Heavy longitudinal steel chassis underframe girders
    frame_y = deck_y - 0.14
    for sx in (-1.0, 1.0):
        objs.append(make_ubox(f"{prefix}_MainSill_{sx:.0f}", (0.18, 0.24, body_half_len * 2.0), uloc=(sx * (body_half_w - 0.10), frame_y, 0.0), mat="Mat_MetalDark", bevel=0.012))
        objs.append(make_ubox(f"{prefix}_CenterSill_{sx:.0f}", (0.14, 0.22, body_half_len * 2.0), uloc=(sx * 0.34, frame_y, 0.0), mat="Mat_MetalDark", bevel=0.01))
    for cz in (-6.8, -4.6, -2.4, 0.0, 2.4, 4.6, 6.8):
        objs.append(make_ubox(f"{prefix}_CrossBeam_{cz:.1f}", (body_half_w * 2.0 - 0.08, 0.20, 0.16), uloc=(0.0, frame_y, cz), mat="Mat_MetalDark"))

    # Under-car air-brake reservoir tank
    objs.append(make_cyl(f"{prefix}_BrakeCyl", 0.24, 0.24, 1.65, 12, loc=u2b(0.55, 0.50, -0.45), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_MetalDark"))
    objs.append(make_cyl(f"{prefix}_AuxTank", 0.18, 0.18, 1.10, 12, loc=u2b(-0.62, 0.52, 0.55), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_ContainerRust"))

    # End headstocks, twin buffers (reaching EXACTLY Z = ±8.00m -> 16.0m length!) & center coupler
    for ez in (-1.0, 1.0):
        hz = ez * (body_half_len - 0.06)
        objs.append(make_ubox(f"{prefix}_Headstock_{ez:.0f}", (body_half_w * 2.0, 0.30, 0.16), uloc=(0.0, deck_y - 0.08, hz), mat="Mat_MetalDark", bevel=0.012))
        for sx in (-0.88, 0.88):
            objs.append(make_cyl(f"{prefix}_BufHousing_{ez:.0f}_{sx:.2f}", 0.13, 0.11, 0.28, 12, loc=u2b(sx, deck_y - 0.04, ez * (body_half_len + 0.12)), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_MetalDark"))
            objs.append(make_cyl(f"{prefix}_BufStem_{ez:.0f}_{sx:.2f}", 0.075, 0.075, 0.34, 10, loc=u2b(sx, deck_y - 0.04, ez * (body_half_len + 0.36)), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_Trim_Zinc"))
            objs.append(make_cyl(f"{prefix}_BufPlate_{ez:.0f}_{sx:.2f}", 0.23, 0.23, 0.06, 16, loc=u2b(sx, deck_y - 0.04, ez * 7.97), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_MetalDark"))
        # Center screw coupler hook
        objs.append(make_ubox(f"{prefix}_Coupler_{ez:.0f}", (0.14, 0.16, 0.42), uloc=(0.0, deck_y - 0.10, ez * (body_half_len + 0.20)), mat="Mat_MetalDark", bevel=0.01))


# ---------------------------------------------------------------------------
# 1. Landmark_S05_RailTrack_12m.fbx — 12.0m (Z) x 4.4m (X) Gleis-Modul
#    Trapezoidal ballast bed (h=0.16m), 18 sleepers, 2 Vignoles steel rails
#    (gauge 1.435m), tie plates & rail clips
# ---------------------------------------------------------------------------

def build_railtrack_12m(out_dir):
    clear_scene()
    objs = []
    half_len = 6.0
    gauge_half = 0.7175

    # Trapezoidal crushed-stone ballast bed (base width 4.40m, top flat 2.96m, y=0.0..0.16m)
    ballast_prof = [(-2.20, 0.0, -half_len), (2.20, 0.0, -half_len), (1.48, 0.16, -half_len), (-1.48, 0.16, -half_len)]
    ballast_end = [(-2.20, 0.0, half_len), (2.20, 0.0, half_len), (1.48, 0.16, half_len), (-1.48, 0.16, half_len)]
    objs.append(make_prism_u("RT_Ballast", ballast_prof, ballast_end, mat="Mat_Concrete", uv_scale=0.38))
    # Subtle darker central ballast trough strip (no Z-fight, flush raised 0.006m between rails)
    objs.append(make_ubox("RT_BallastCenter", (1.28, 0.012, 12.0), uloc=(0.0, 0.162, 0.0), mat="Mat_BunkerConcrete", uv_scale=0.45))

    # 18 weathered wooden sleepers spaced evenly over 12.0m
    n_sleepers = 18
    step = 12.0 / n_sleepers
    for i in range(n_sleepers):
        sz = -half_len + (i + 0.5) * step
        objs.append(make_ubox(f"RT_Sleeper_{i}", (2.52, 0.12, 0.24), uloc=(0.0, 0.18, sz), mat="Mat_WoodWeathered", bevel=0.015, uv_scale=0.55))
        # Kleineisen (tie plates + twin rail clips on both rails)
        for sx in (-1.0, 1.0):
            rx = sx * gauge_half
            objs.append(make_ubox(f"RT_Plate_{i}_{sx:.0f}", (0.28, 0.020, 0.20), uloc=(rx, 0.245, sz), mat="Mat_MetalDark", bevel=0.003))
            for cx in (-0.095, 0.095):
                objs.append(make_ubox(f"RT_Clip_{i}_{sx:.0f}_{cx:.2f}", (0.045, 0.032, 0.08), uloc=(rx + cx, 0.264, sz), mat="Mat_MetalDark", bevel=0.004))

    # 2 parallel Vignoles steel rails (foot, web, shiny steel head; top at Y = 0.40m)
    for sx in (-1.0, 1.0):
        rx = sx * gauge_half
        objs.append(make_ubox(f"RT_RailFoot_{sx:.0f}", (0.145, 0.024, 12.0), uloc=(rx, 0.266, 0.0), mat="Mat_MetalDark", bevel=0.003, uv_scale=0.5))
        objs.append(make_ubox(f"RT_RailWeb_{sx:.0f}", (0.032, 0.088, 12.0), uloc=(rx, 0.322, 0.0), mat="Mat_MetalDark", uv_scale=0.5))
        objs.append(make_ubox(f"RT_RailHead_{sx:.0f}", (0.074, 0.036, 12.0), uloc=(rx, 0.382, 0.0), mat="Mat_Trim_Zinc", bevel=0.006, uv_scale=0.5))
        # End fishplates (Laschen) at module joints
        for jz in (-5.78, 5.78):
            objs.append(make_ubox(f"RT_Fish_{sx:.0f}_{jz:.1f}", (0.096, 0.075, 0.42), uloc=(rx, 0.322, jz), mat="Mat_ContainerRust", bevel=0.004))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S05_RailTrack_12m.fbx"), "S05_RailTrack")


# ---------------------------------------------------------------------------
# 2. Landmark_S05_Waggon_Boxcar.fbx — Walkable open sliding-door freight car
#    16.0m (Z) x 3.4m (steps ±1.85m), floor Y=0.85m, roof Y=3.95m
#    Wide 3.4m open sliding doors on BOTH long sides (±X) + steel entry steps!
# ---------------------------------------------------------------------------

def build_waggon_boxcar(out_dir):
    clear_scene()
    objs = []
    build_railcar_underframe(objs, prefix="BOX", deck_y=0.85, body_half_len=7.40, body_half_w=1.56)

    floor_y = 0.85
    eave_y = 3.62
    roof_peak = 3.95
    half_len = 7.40
    half_w = 1.56
    wall_t = 0.10
    door_half = 1.70  # EXACT 3.40m clear doorway opening on BOTH sides!
    door_top = 3.25   # 2.40m clear headroom!

    # Walkable flat wooden interior floor (top EXACTLY at Y = 0.85m)
    objs.append(make_ubox("BOX_Floor", (half_w * 2.0 - 0.04, 0.08, half_len * 2.0 - 0.04), uloc=(0.0, floor_y - 0.04, 0.0), mat="Mat_WoodWeathered", uv_scale=0.45))

    # Closed end walls (Z = ±7.35m) with vertical structural steel ribs & vents
    for ez in (-1.0, 1.0):
        wz = ez * (half_len - wall_t * 0.5)
        objs.append(make_ubox(f"BOX_EndWall_{ez:.0f}", (half_w * 2.0, eave_y - floor_y, wall_t), uloc=(0.0, (floor_y + eave_y) * 0.5, wz), mat="Mat_ContainerRust", bevel=0.01))
        for rx in (-1.45, -0.75, 0.0, 0.75, 1.45):
            objs.append(make_ubox(f"BOX_EndRib_{ez:.0f}_{rx:.2f}", (0.09, eave_y - floor_y, 0.08), uloc=(rx, (floor_y + eave_y) * 0.5, wz + ez * 0.055), mat="Mat_MetalDark", bevel=0.008))
        # High louver ventilation grilles
        for vx in (-0.82, 0.82):
            objs.append(make_ubox(f"BOX_EndVent_{ez:.0f}_{vx:.2f}", (0.64, 0.36, 0.05), uloc=(vx, 3.16, wz + ez * 0.055), mat="Mat_MetalDark"))

    # Long side walls (±X) with WIDE 3.40m OPEN CENTER DOORWAY (Z in [-1.70, +1.70])!
    side_seg_len = half_len - door_half  # 5.70m each end
    side_cz = door_half + side_seg_len * 0.5  # ±4.55m
    for sx in (-1.0, 1.0):
        wx = sx * (half_w - wall_t * 0.5)
        # Solid wall panels fore & aft of open doorway
        for ez in (-1.0, 1.0):
            objs.append(make_ubox(f"BOX_SideWall_{sx:.0f}_{ez:.0f}", (wall_t, eave_y - floor_y, side_seg_len), uloc=(wx, (floor_y + eave_y) * 0.5, ez * side_cz), mat="Mat_ContainerRust", bevel=0.01, uv_scale=0.35))
            # Structural vertical steel ribs on solid bays
            for rz in (2.6, 4.0, 5.4, 6.8):
                objs.append(make_ubox(f"BOX_SideRib_{sx:.0f}_{ez:.0f}_{rz:.1f}", (0.075, eave_y - floor_y, 0.09), uloc=(wx + sx * 0.04, (floor_y + eave_y) * 0.5, ez * rz), mat="Mat_MetalDark", bevel=0.006))
        # Doorway jambs (flush outside Z = ±1.70m) & lintel header (Y = 3.25..3.62m)
        for ez in (-1.0, 1.0):
            objs.append(make_ubox(f"BOX_Jamb_{sx:.0f}_{ez:.0f}", (0.14, door_top - floor_y, 0.12), uloc=(wx, (floor_y + door_top) * 0.5, ez * (door_half + 0.06)), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_ubox(f"BOX_DoorHeader_{sx:.0f}", (wall_t + 0.04, eave_y - door_top, door_half * 2.0 + 0.24), uloc=(wx, (door_top + eave_y) * 0.5, 0.0), mat="Mat_ContainerRust", bevel=0.01))
        # Top & bottom continuous sliding door steel tracks
        objs.append(make_ubox(f"BOX_TrackTop_{sx:.0f}", (0.12, 0.09, 10.90), uloc=(sx * (half_w + 0.08), door_top + 0.11, 0.0), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_ubox(f"BOX_TrackBot_{sx:.0f}", (0.12, 0.07, 10.90), uloc=(sx * (half_w + 0.08), floor_y - 0.02, 0.0), mat="Mat_MetalDark", bevel=0.006))
        # Slid-OPEN sliding door leaf pushed fully aside (clear of Z in [-1.70, +1.70]!)
        slide_dir = 1.0 if sx > 0 else -1.0
        door_z = slide_dir * 3.55  # spans 1.77..5.33 -> 100% open doorway!
        objs.append(make_ubox(f"BOX_DoorLeaf_{sx:.0f}", (0.09, door_top - floor_y + 0.06, 3.56), uloc=(sx * (half_w + 0.11), (floor_y + door_top) * 0.5 + 0.02, door_z), mat="Mat_CorrugatedMetal", bevel=0.012, uv_scale=0.4))
        objs.append(make_ubox(f"BOX_DoorStripe_{sx:.0f}", (0.105, 0.16, 3.50), uloc=(sx * (half_w + 0.115), 1.48, door_z), mat="Mat_QuarantineYellow", bevel=0.005))
        for dr in (-1.65, -0.55, 0.55, 1.65):
            objs.append(make_ubox(f"BOX_DoorRib_{sx:.0f}_{dr:.2f}", (0.11, door_top - floor_y + 0.08, 0.08), uloc=(sx * (half_w + 0.12), (floor_y + door_top) * 0.5 + 0.02, door_z + dr), mat="Mat_MetalDark"))

        # Compact steel entry steps centered at Z=0.0, outer X edge EXACTLY ±1.85m!
        # Walkable gentle riser steps (Y = 0.0 -> 0.28 -> 0.56 -> 0.85m)
        step_w = 2.60
        step_specs = [
            (1.78, 0.28, 0.22),  # lower tread outer ~1.85
            (1.71, 0.56, 0.24),  # mid tread
            (1.63, 0.82, 0.22),  # top threshold lip flush with wood floor 0.85
        ]
        for si, (px_abs, sy_top, tread_x) in enumerate(step_specs):
            # Clamp exact max |x| <= 1.85m
            tread_x_eff = min(tread_x, (1.85 - (px_abs - tread_x * 0.5)) * 2.0)
            cx_abs = px_abs
            if cx_abs + tread_x_eff * 0.5 > 1.85:
                cx_abs = 1.85 - tread_x_eff * 0.5
            objs.append(make_ubox(f"BOX_Step_{sx:.0f}_{si}", (tread_x_eff, 0.055, step_w), uloc=(sx * cx_abs, sy_top - 0.0275, 0.0), mat="Mat_MetalDark", bevel=0.006))
            objs.append(make_ubox(f"BOX_StepLip_{sx:.0f}_{si}", (0.04, 0.04, step_w), uloc=(sx * (cx_abs + tread_x_eff * 0.5 - 0.01), sy_top - 0.01, 0.0), mat="Mat_QuarantineYellow"))
        # Side steel step stringer cheeks anchoring steps to chassis sill (clamped within ±1.85m)
        for sz in (-step_w * 0.5, step_w * 0.5):
            objs.append(make_box_between(f"BOX_Stringer_{sx:.0f}_{sz:.2f}", u2b(sx * 1.80, 0.03, sz), u2b(sx * 1.54, 0.83, sz), 0.045, 0.09, mat="Mat_MetalDark"))

    # Gently vaulted steel roof (Y = 3.62 eaves -> Y = 3.95m peak exact!)
    roof_pts = [
        (-1.66, 3.60), (-1.45, 3.74), (-0.95, 3.88), (-0.35, 3.95),
        (0.35, 3.95), (0.95, 3.88), (1.45, 3.74), (1.66, 3.60),
        (1.66, 3.55), (0.95, 3.79), (0.0, 3.86), (-0.95, 3.79), (-1.66, 3.55),
    ]
    prof_s = [(x, y, -7.52) for (x, y) in roof_pts]
    prof_e = [(x, y, 7.52) for (x, y) in roof_pts]
    objs.append(make_prism_u("BOX_Roof", prof_s, prof_e, mat="Mat_CorrugatedMetal", uv_scale=0.35))
    # Longitudinal roof catwalk rib trim
    for rz in (-5.0, -2.5, 0.0, 2.5, 5.0):
        objs.append(make_ubox(f"BOX_RoofRib_{rz:.1f}", (3.24, 0.06, 0.09), uloc=(0.0, 3.92, rz), mat="Mat_MetalDark", bevel=0.006))

    # End corner grab ladder on -Z end wall
    make_ladder_u(objs, "BOX_EndLad", (1.12, 0.90, -7.50), (1.12, 3.58, -7.50), width=0.40, rail_axis='X', step=0.36)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S05_Waggon_Boxcar.fbx"), "S05_Waggon_Boxcar")


# ---------------------------------------------------------------------------
# 3. Landmark_S05_Waggon_Tanker.fbx — 16.0m x 3.4m Kesselwagen
#    Tank Ø 2.65m, 4 saddle cradles, top dome, side ladder, catwalk & hazmat placards
# ---------------------------------------------------------------------------

def build_waggon_tanker(out_dir):
    clear_scene()
    objs = []
    build_railcar_underframe(objs, prefix="TNK", deck_y=0.85, body_half_len=7.40, body_half_w=1.52)

    tank_r = 1.325  # Ø 2.65m EXACT
    tank_cy = 2.28  # bottom 0.955m, top 3.605m
    tank_len = 12.60

    # End service platforms (grated deck + handrail at Z = ±7.05m)
    for ez in (-1.0, 1.0):
        objs.append(make_ubox(f"TNK_EndPlat_{ez:.0f}", (2.96, 0.08, 0.72), uloc=(0.0, 0.89, ez * 7.04), mat="Mat_MetalDark", bevel=0.01))
        if ez < 0:
            make_railing_u(objs, "TNK_EndRail", (-1.40, 0.93, -7.36), (1.40, 0.93, -7.36), height=1.02, post_step=1.4, mat="Mat_Trim_Zinc")

    # Main horizontal cylindrical steel tank (axis along Unity Z -> Blender X rot 90°)
    objs.append(make_cyl("TNK_Barrel", tank_r, tank_r, tank_len, 28, loc=u2b(0.0, tank_cy, 0.0), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_Furn_SteelGrey", uv_scale=0.25))
    # Dished tank end domes
    for ez in (-1.0, 1.0):
        objs.append(make_cyl(f"TNK_Cap_{ez:.0f}_A", tank_r, tank_r * 0.86, 0.34, 24, loc=u2b(0.0, tank_cy, ez * (tank_len * 0.5 + 0.16)), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_Furn_SteelGrey"))
        objs.append(make_cyl(f"TNK_Cap_{ez:.0f}_B", tank_r * 0.86, tank_r * 0.52, 0.24, 20, loc=u2b(0.0, tank_cy, ez * (tank_len * 0.5 + 0.44)), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_Furn_SteelGrey"))
        objs.append(make_cyl(f"TNK_Cap_{ez:.0f}_C", tank_r * 0.52, tank_r * 0.18, 0.14, 16, loc=u2b(0.0, tank_cy, ez * (tank_len * 0.5 + 0.62)), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_MetalDark"))

    # Circumferential steel stiffening bands + hazard yellow center belt
    for bz in (-4.8, -1.6, 1.6, 4.8):
        objs.append(make_cyl(f"TNK_Band_{bz:.1f}", tank_r + 0.032, tank_r + 0.032, 0.18, 28, loc=u2b(0.0, tank_cy, bz), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_MetalDark"))
        # Cradle saddle supports resting squarely on chassis (Y = 0.85..1.90m)
        objs.append(make_ubox(f"TNK_Saddle_{bz:.1f}", (2.42, 0.86, 0.38), uloc=(0.0, 1.24, bz), mat="Mat_MetalDark", bevel=0.02))
        objs.append(make_ubox(f"TNK_SadFoot_{bz:.1f}", (2.78, 0.16, 0.52), uloc=(0.0, 0.90, bz), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_cyl("TNK_HazardBelt", tank_r + 0.018, tank_r + 0.018, 0.42, 28, loc=u2b(0.0, tank_cy, 0.0), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_QuarantineYellow"))

    # Top dome hatch (Domdeckel) & pressure valves
    objs.append(make_cyl("TNK_DomeBase", 0.58, 0.54, 0.46, 18, loc=u2b(0.0, 3.68, 0.0), mat="Mat_MetalDark"))
    objs.append(make_cyl("TNK_DomeLid", 0.60, 0.58, 0.12, 18, loc=u2b(0.0, 3.94, 0.0), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("TNK_Valve", 0.12, 0.12, 0.24, 10, loc=u2b(0.24, 4.08, 0.14), mat="Mat_MedicalRed"))
    objs.append(make_cyl("TNK_ValveB", 0.09, 0.09, 0.22, 10, loc=u2b(-0.22, 4.06, -0.18), mat="Mat_Trim_Zinc"))

    # Upper steel catwalk flanking dome (both sides, Y=3.68m) + guardrails
    for sx in (-1.0, 1.0):
        objs.append(make_ubox(f"TNK_Catwalk_{sx:.0f}", (0.44, 0.06, 10.60), uloc=(sx * 0.72, 3.66, 0.0), mat="Mat_MetalDark", bevel=0.006))
        make_railing_u(objs, f"TNK_TopRail_{sx:.0f}", (sx * 0.90, 3.69, -5.20), (sx * 0.90, 3.69, 5.20), height=0.68, post_step=2.6, mat="Mat_Trim_Zinc")

    # Side access ladder on +X side climbing up to catwalk (max X <= 1.62m)
    make_ladder_u(objs, "TNK_SideLadL", (1.44, 0.88, 0.0), (1.44, 2.38, 0.0), width=0.44, rail_axis='Z', step=0.32)
    make_ladder_u(objs, "TNK_SideLadU", (1.44, 2.38, 0.0), (0.94, 3.68, 0.0), width=0.44, rail_axis='Z', step=0.32)

    # Yellow hazmat diamond placards (Gefahrgut-Tafeln) on both flanks & both ends!
    for sx in (-1.0, 1.0):
        for pz in (-3.2, 3.2):
            objs.append(make_ubox(f"TNK_HazFrame_{sx:.0f}_{pz:.1f}", (0.06, 0.56, 0.56), uloc=(sx * (tank_r + 0.05), tank_cy, pz), urot=(math.pi * 0.25, 0.0, 0.0), mat="Mat_MetalDark"))
            objs.append(make_ubox(f"TNK_HazPlate_{sx:.0f}_{pz:.1f}", (0.08, 0.46, 0.46), uloc=(sx * (tank_r + 0.06), tank_cy, pz), urot=(math.pi * 0.25, 0.0, 0.0), mat="Mat_QuarantineYellow"))
    for ez in (-1.0, 1.0):
        objs.append(make_ubox(f"TNK_HazEnd_{ez:.0f}", (0.50, 0.50, 0.08), uloc=(0.0, tank_cy, ez * (tank_len * 0.5 + 0.68)), urot=(0.0, 0.0, math.pi * 0.25), mat="Mat_QuarantineYellow"))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S05_Waggon_Tanker.fbx"), "S05_Waggon_Tanker")


# ---------------------------------------------------------------------------
# 4. Landmark_S05_Waggon_Flatbed.fbx — 16.0m x 3.4m Militär-Flachwagen
#    Wooden deck, steel side stakes, tarped freight, wooden military crates & sandbag cover
# ---------------------------------------------------------------------------

def build_waggon_flatbed(out_dir):
    clear_scene()
    objs = []
    build_railcar_underframe(objs, prefix="FLT", deck_y=0.85, body_half_len=7.40, body_half_w=1.56)

    deck_top = 0.94
    # Weathered timber flat deck + steel side rub-rails
    objs.append(make_ubox("FLT_Deck", (3.12, 0.09, 14.78), uloc=(0.0, 0.895, 0.0), mat="Mat_WoodWeathered", bevel=0.01, uv_scale=0.45))
    for sx in (-1.0, 1.0):
        objs.append(make_ubox(f"FLT_RubRail_{sx:.0f}", (0.10, 0.16, 14.80), uloc=(sx * 1.60, 0.92, 0.0), mat="Mat_MetalDark", bevel=0.008))
        # 7 steel side stakes (Stahlrungen)
        for sz in (-6.0, -4.0, -2.0, 0.0, 2.0, 4.0, 6.0):
            objs.append(make_ubox(f"FLT_Stake_{sx:.0f}_{sz:.0f}", (0.10, 1.12, 0.12), uloc=(sx * 1.60, deck_top + 0.56, sz), mat="Mat_MetalDark", bevel=0.008))
            objs.append(make_ubox(f"FLT_StakeTip_{sx:.0f}_{sz:.0f}", (0.11, 0.18, 0.13), uloc=(sx * 1.60, deck_top + 1.04, sz), mat="Mat_QuarantineYellow"))

    # Cargo Zone 1 (Rear Z = -5.6..-2.2): Strapped tarped military freight pallet
    objs.append(make_ubox("FLT_PalletA", (2.68, 0.14, 3.25), uloc=(0.0, deck_top + 0.07, -3.90), mat="Mat_WoodWeathered", bevel=0.01))
    objs.append(make_ubox("FLT_TarpLoad", (2.54, 1.78, 3.05), uloc=(0.0, deck_top + 1.03, -3.90), mat="Mat_CarBodyOlive", bevel=0.14, uv_scale=0.38))
    objs.append(make_ubox("FLT_TarpCap", (2.28, 0.36, 2.75), uloc=(0.0, deck_top + 1.98, -3.90), mat="Mat_Furn_MutedFabric", bevel=0.12))
    for sz in (-4.85, -3.90, -2.95):
        objs.append(make_ubox(f"FLT_StrapA_{sz:.2f}", (2.66, 2.02, 0.08), uloc=(0.0, deck_top + 1.08, sz), mat="Mat_MetalDark"))

    # Cargo Zone 2 (Center Z = -1.3..+1.8): Stacked military wooden crates strapped down
    crates = [
        ((-0.68, deck_top + 0.52, -0.45), (1.18, 1.04, 1.48), "Mat_WoodWeathered"),
        ((0.66, deck_top + 0.52, -0.25), (1.22, 1.04, 1.68), "Mat_Trim_WarmWood"),
        ((-0.18, deck_top + 1.38, -0.40), (1.42, 0.68, 1.18), "Mat_CarBodyOlive"),
        ((-0.38, deck_top + 0.42, 1.05), (1.68, 0.84, 0.98), "Mat_WoodWeathered"),
    ]
    for ci, (cloc, csz, cmat) in enumerate(crates):
        objs.append(make_ubox(f"FLT_Crate_{ci}", csz, uloc=cloc, mat=cmat, bevel=0.025, uv_scale=0.5))
        objs.append(make_ubox(f"FLT_CrateBand_{ci}", (csz[0] + 0.03, 0.08, csz[2] + 0.03), uloc=(cloc[0], cloc[1] + csz[1] * 0.25, cloc[2]), mat="Mat_MetalDark"))
        if ci == 2:
            objs.append(make_ubox("FLT_CrateStencil", (0.42, 0.18, csz[2] + 0.04), uloc=(cloc[0], cloc[1], cloc[2]), mat="Mat_QuarantineYellow"))

    # Cargo Zone 3 (Front Z = +2.8..+5.9): Tactical sandbag cover barricade + fuel drums
    make_sandbag_course_u(objs, "FLT_SandF", (-1.18, 5.55), (1.18, 5.55), deck_top, courses=4, bag_h=0.22, bag_d=0.38)
    make_sandbag_course_u(objs, "FLT_SandL", (-1.18, 3.65), (-1.18, 5.35), deck_top, courses=3, bag_h=0.22, bag_d=0.36)
    make_sandbag_course_u(objs, "FLT_SandR", (1.18, 3.65), (1.18, 5.35), deck_top, courses=3, bag_h=0.22, bag_d=0.36)
    for di, (dx, dz, dmat) in enumerate(((-0.42, 3.95, "Mat_CarBodyOlive"), (0.28, 4.15, "Mat_MedicalRed"), (0.68, 3.45, "Mat_CarBodyOlive"))):
        objs.append(make_cyl(f"FLT_Drum_{di}", 0.29, 0.29, 0.88, 14, loc=u2b(dx, deck_top + 0.44, dz), mat=dmat))
        for ry in (0.22, 0.66):
            objs.append(make_cyl(f"FLT_DrumRib_{di}_{ry:.2f}", 0.305, 0.305, 0.04, 14, loc=u2b(dx, deck_top + ry, dz), mat="Mat_MetalDark"))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S05_Waggon_Flatbed.fbx"), "S05_Waggon_Flatbed")


# ---------------------------------------------------------------------------
# 5. Landmark_S05_Overpass_B54.fbx — 114.0m (Z=-57..+57) x 10.5m (X) B54 Überführung
#    Ramps: Z=-57..-31 and Z=+31..+57 (26m each, Y=0.0->4.8m = 10.46°!)
#    Elevated deck: Z=-31..+31 (62m long, Y=+4.8m top)
#    Piers placed EXACTLY BETWEEN the 6 tracks relative to midX=355:
#      Tracks at Z ≈ -43, -27, -11, +5, +23, +41
#      Pier pairs at Z = -35, -19, -3, +14, +31 (down to Y=-2.0m!)
# ---------------------------------------------------------------------------

def build_overpass_b54(out_dir):
    clear_scene()
    objs = []
    deck_h = 4.80
    slab_t = 0.72
    hw = 5.25         # total width = 10.50m
    road_hw = 3.75    # carriageway 7.50m
    walk_out = 4.95   # sidewalks ±3.75..±4.95 (1.20m each)
    para_h = 0.80     # concrete parapet above sidewalk
    rail_h = 0.56     # steel rail above parapet

    def y_at(z):
        if z <= -31.0:
            return max(0.0, (z + 57.0) / 26.0 * deck_h)
        if z >= 31.0:
            return max(0.0, (57.0 - z) / 26.0 * deck_h)
        return deck_h

    # Build 3 exact continuous deck segments: Ramp South (-57..-31), Main Deck (-31..+31), Ramp North (+31..+57)
    segs = [(-57.0, -31.0), (-31.0, 31.0), (31.0, 57.0)]
    for si, (z0, z1) in enumerate(segs):
        y0, y1 = y_at(z0), y_at(z1)
        # Main structural concrete deck slab
        objs.append(make_rect_slab_u(f"OP_Deck_{si}", -hw, hw, y0 - slab_t, y0, z0, y1 - slab_t, y1, z1, mat="Mat_BunkerConcrete", uv_scale=0.14))
        # Asphalt carriageway (raised 0.025m above slab)
        objs.append(make_rect_slab_u(f"OP_Road_{si}", -road_hw, road_hw, y0, y0 + 0.03, z0, y1, y1 + 0.03, z1, mat="Mat_AsphaltRoad", uv_scale=0.14))
        # Outer white edge stripes
        for sx in (-1.0, 1.0):
            ex = sx * (road_hw - 0.16)
            objs.append(make_rect_slab_u(f"OP_EdgeLine_{si}_{sx:.0f}", ex - 0.07, ex + 0.07, y0 + 0.025, y0 + 0.042, z0, y1 + 0.025, y1 + 0.042, z1, mat="Mat_ParkingLineWhite"))
            # Sidewalks + granite curbs
            x_in, x_out = (road_hw, walk_out) if sx > 0 else (-walk_out, -road_hw)
            objs.append(make_rect_slab_u(f"OP_Walk_{si}_{sx:.0f}", x_in, x_out, y0, y0 + 0.18, z0, y1, y1 + 0.18, z1, mat="Mat_SidewalkConcrete", uv_scale=0.22))
            cx0, cx1 = (road_hw, road_hw + 0.18) if sx > 0 else (-road_hw - 0.18, -road_hw)
            objs.append(make_rect_slab_u(f"OP_Curb_{si}_{sx:.0f}", cx0, cx1, y0 + 0.02, y0 + 0.20, z0, y1 + 0.02, y1 + 0.20, z1, mat="Mat_CurbGranite", uv_scale=0.28))
            # Concrete edge parapets
            px0, px1 = (walk_out, hw) if sx > 0 else (-hw, -walk_out)
            objs.append(make_rect_slab_u(f"OP_Parapet_{si}_{sx:.0f}", px0, px1, y0 - 0.18, y0 + 0.18 + para_h, z0, y1 - 0.18, y1 + 0.18 + para_h, z1, mat="Mat_Concrete", uv_scale=0.22))
            # Steel double guardrail atop parapets
            rx = sx * (walk_out + 0.15)
            p_a = u2b(rx, y0 + 0.18 + para_h + rail_h, z0)
            p_b = u2b(rx, y1 + 0.18 + para_h + rail_h, z1)
            objs.append(make_box_between(f"OP_RailTop_{si}_{sx:.0f}", p_a, p_b, 0.075, 0.065, mat="Mat_Trim_Zinc"))
            pm_a = u2b(rx, y0 + 0.18 + para_h + rail_h * 0.50, z0)
            pm_b = u2b(rx, y1 + 0.18 + para_h + rail_h * 0.50, z1)
            objs.append(make_box_between(f"OP_RailMid_{si}_{sx:.0f}", pm_a, pm_b, 0.050, 0.045, mat="Mat_Trim_Zinc"))
            n_posts = max(3, int(round((z1 - z0) / 3.8)))
            for pi in range(n_posts + 1):
                t = pi / n_posts
                pz = max(-56.95, min(56.95, z0 + (z1 - z0) * t))
                py = y0 + (y1 - y0) * t + 0.18 + para_h
                objs.append(make_ubox(f"OP_RPost_{si}_{sx:.0f}_{pi}", (0.08, rail_h, 0.08), uloc=(rx, py + rail_h * 0.5, pz), mat="Mat_MetalDark"))

        # Dashed center lane marking
        n_dash = max(2, int((z1 - z0) / 6.0))
        for di in range(n_dash):
            da = z0 + di * ((z1 - z0) / n_dash) + 1.1
            db = da + 3.0
            if db < z1 - 0.5:
                objs.append(make_rect_slab_u(f"OP_Dash_{si}_{di}", -0.09, 0.09, y_at(da) + 0.025, y_at(da) + 0.044, da, y_at(db) + 0.025, y_at(db) + 0.044, db, mat="Mat_ParkingLineWhite"))

        # Twin longitudinal steel I-girders underneath main elevated span & outer ramp edges
        for sx in (-3.6, 0.0, 3.6):
            objs.append(make_rect_slab_u(f"OP_Girder_{si}_{sx:.1f}", sx - 0.16, sx + 0.16, y0 - slab_t - 0.34, y0 - slab_t + 0.04, z0, y1 - slab_t - 0.34, y1 - slab_t + 0.04, z1, mat="Mat_MetalDark", uv_scale=0.25))

    # Solid concrete ramp abutment cheeks down to Y = -1.5m outside Track 1 (Z=-43) & Track 6 (Z=+41)!
    # Outer solid blocks: Z = -57..-47 and Z = +47..+57
    for tag, z0, z1 in (("S_Abut", -57.0, -47.0), ("N_Abut", 47.0, 57.0)):
        y0, y1 = y_at(z0), y_at(z1)
        objs.append(make_rect_slab_u(f"OP_{tag}_Body", -hw, hw, -1.50, y0 - 0.02, z0, -1.50, y1 - 0.02, z1, mat="Mat_BunkerConcrete", uv_scale=0.14))
        # Tapered concrete wing walls framing end of ramp cleanly (within exact ±5.25m width)
        for sx in (-1.0, 1.0):
            wx0, wx1 = (hw - 0.50, hw) if sx > 0 else (-hw, -hw + 0.50)
            objs.append(make_rect_slab_u(f"OP_{tag}_Wing_{sx:.0f}", wx0, wx1, -1.50, y0 + 0.18, z0, -1.50, y1 + 0.18, z1, mat="Mat_Concrete", uv_scale=0.20))

    # 5 concrete bridge pier pairs placed EXACTLY BETWEEN the 6 tracks (-43, -27, -11, +5, +23, +41)
    # Down to Y = -2.0m for rock-solid grounding!
    pier_zs = (-35.0, -19.0, -3.0, 14.0, 31.0)
    for pi, pz in enumerate(pier_zs):
        top_y = y_at(pz) - slab_t - 0.30
        cap_y = top_y - 0.28
        # Continuous concrete cap crossbeam supporting all 3 steel girders
        objs.append(make_ubox(f"OP_PierCap_{pi}", (10.10, 0.56, 1.15), uloc=(0.0, cap_y, pz), mat="Mat_Concrete", bevel=0.04, uv_scale=0.18))
        for sx in (-3.25, 3.25):
            col_h = (cap_y - 0.28) - (-2.00)
            col_cy = -2.00 + col_h * 0.5
            objs.append(make_cyl(f"OP_Pier_{pi}_{sx:.2f}", 0.72, 0.62, col_h, 12, loc=u2b(sx, col_cy, pz), mat="Mat_BunkerConcrete", uv_scale=0.18))
            objs.append(make_ubox(f"OP_PierFoot_{pi}_{sx:.2f}", (2.20, 1.15, 2.20), uloc=(sx, -1.42, pz), mat="Mat_Concrete", bevel=0.05))
            # Hazard yellow collision warning band near ground
            objs.append(make_cyl(f"OP_PierWarn_{pi}_{sx:.2f}", 0.69, 0.68, 0.48, 12, loc=u2b(sx, 0.85, pz), mat="Mat_QuarantineYellow"))

    # Iconic B54 Overhead Sign Gantry (Schilderbrücke) at bridge center Z = 0.0
    g_base = deck_h + 0.18 + para_h
    g_top = 10.65
    for sx in (-5.05, 5.05):
        objs.append(make_ubox(f"OP_GanLeg_{sx:.2f}", (0.34, g_top - g_base, 0.38), uloc=(sx, (g_base + g_top) * 0.5, 0.0), mat="Mat_Trim_Zinc", bevel=0.015))
    objs.append(make_ubox("OP_GanBeamTop", (10.50, 0.24, 0.42), uloc=(0.0, g_top - 0.12, 0.0), mat="Mat_Trim_Zinc", bevel=0.012))
    objs.append(make_ubox("OP_GanBeamBot", (10.50, 0.24, 0.42), uloc=(0.0, g_top - 1.15, 0.0), mat="Mat_Trim_Zinc", bevel=0.012))
    for kx in (-4.0, -2.0, 0.0, 2.0, 4.0):
        objs.append(make_box_between(f"OP_GanDiagA_{kx:.0f}", u2b(kx - 0.9, g_top - 1.15, 0.0), u2b(kx + 0.9, g_top - 0.12, 0.0), 0.09, 0.09, mat="Mat_MetalDark"))
    # Blue highway direction panels + bright yellow B54 shield facing BOTH traffic directions!
    for fz, faxis in ((-0.26, '+Y'), (0.26, '-Y')):
        objs.append(make_ubox(f"OP_SignBack_{fz:.2f}", (6.40, 1.55, 0.12), uloc=(0.0, g_top - 0.65, fz), mat="Mat_Hub20_LockerBlue", bevel=0.012))
        objs.append(make_ubox(f"OP_SignBorder_{fz:.2f}", (6.52, 0.10, 0.15), uloc=(0.0, g_top - 1.40, fz), mat="Mat_ParkingLineWhite"))
        objs.append(make_ubox(f"OP_SignB54_{fz:.2f}", (1.35, 0.62, 0.15), uloc=(-2.05, g_top - 0.60, fz + (0.04 if fz > 0 else -0.04)), mat="Mat_QuarantineYellow", bevel=0.01))
        objs.append(make_sign_box(f"OP_SignWarn_{fz:.2f}", (1.80, 0.06, 0.62), loc=u2b(1.85, g_top - 0.60, fz + (0.06 if fz > 0 else -0.06)), face_axis=faxis, mat="Mat_SignQuarantine"))

    # Streetlights along both parapets
    for lz in (-28.0, -10.0, 10.0, 28.0):
        ly = y_at(lz) + 0.18 + para_h
        for sx in (-1.0, 1.0):
            objs.append(make_cyl(f"OP_LampPole_{lz:.0f}_{sx:.0f}", 0.09, 0.055, 5.20, 8, loc=u2b(sx * 5.08, ly + 2.60, lz), mat="Mat_MetalDark"))
            objs.append(make_ubox(f"OP_LampArm_{lz:.0f}_{sx:.0f}", (1.35, 0.09, 0.09), uloc=(sx * 4.42, ly + 5.15, lz), mat="Mat_MetalDark"))
            objs.append(make_ubox(f"OP_LampHead_{lz:.0f}_{sx:.0f}", (0.54, 0.12, 0.24), uloc=(sx * 3.82, ly + 5.10, lz), mat="Mat_MetalDark"))
            objs.append(make_ubox(f"OP_LampGlow_{lz:.0f}_{sx:.0f}", (0.42, 0.05, 0.16), uloc=(sx * 3.82, ly + 5.03, lz), mat="Mat_AmberEmissive"))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S05_Overpass_B54.fbx"), "S05_Overpass_B54")


# ---------------------------------------------------------------------------
# 6. Landmark_S05_HescoWall_6m.fbx — 6.0m (X) Militär-Hesco-Bastion (h=2.4m)
# ---------------------------------------------------------------------------

def build_hesco_wall_6m(out_dir):
    clear_scene()
    objs = []
    # Low concrete blast footing curb (6.0m x 1.24m)
    objs.append(make_ubox("HS_BaseCurb", (6.00, 0.24, 1.24), uloc=(0.0, 0.12, 0.0), mat="Mat_Concrete", bevel=0.025, uv_scale=0.32))
    # 5 linked Hesco wire-basket sand-filled cells (spanning X = -3.0..+3.0m)
    n_cells = 5
    cell_w = 6.0 / n_cells
    for i in range(n_cells):
        cx = -3.0 + (i + 0.5) * cell_w
        # Concrete lower blast skirt facing front & back
        objs.append(make_ubox(f"HS_Skirt_{i}", (cell_w - 0.04, 0.36, 1.18), uloc=(cx, 0.38, 0.0), mat="Mat_Concrete", bevel=0.02))
        # Plump geotextile sandbag core (Y = 0.24..2.02m)
        objs.append(make_ubox(f"HS_Core_{i}", (cell_w - 0.06, 1.78, 1.06), uloc=(cx, 1.13, 0.0), mat="Mat_Sandbag", bevel=0.055, uv_scale=0.45))
        # Galvanized welded steel mesh cage ribs
        for sx in (-1.0, 1.0):
            objs.append(make_ubox(f"HS_Post_{i}_{sx:.0f}", (0.045, 1.84, 1.12), uloc=(cx + sx * (cell_w * 0.48), 1.14, 0.0), mat="Mat_MetalDark"))
        for gy in (0.58, 1.02, 1.46, 1.90):
            for sz in (-0.545, 0.545):
                objs.append(make_ubox(f"HS_Wire_{i}_{gy:.2f}_{sz:.2f}", (cell_w - 0.02, 0.032, 0.032), uloc=(cx, gy, sz), mat="Mat_Trim_Zinc"))

    # Concertina NATO razor-wire coil crown (Y = 2.02..2.40m EXACT!)
    for xi in range(14):
        ox = -2.80 + xi * (5.60 / 13.0)
        tilt = 0.22 if xi % 2 == 0 else -0.22
        objs.append(make_cyl(f"HS_Coil_{xi}", 0.19, 0.19, 0.024, 14, loc=u2b(ox, 2.21, 0.0), rot=(0.0, math.pi * 0.5 + tilt, 0.35), mat="Mat_Trim_Zinc"))
    # Y-shaped coil support posts
    for px in (-2.75, 0.0, 2.75):
        for sz in (-1.0, 1.0):
            objs.append(make_box_between(f"HS_WirePost_{px:.2f}_{sz:.0f}", u2b(px, 2.00, 0.0), u2b(px, 2.38, sz * 0.24), 0.04, 0.04, mat="Mat_MetalDark"))
    # Top tension strand
    objs.append(make_ubox("HS_TopStrand", (5.92, 0.025, 0.025), uloc=(0.0, 2.38, 0.0), mat="Mat_MetalDark"))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S05_HescoWall_6m.fbx"), "S05_HescoWall_6m")


# ---------------------------------------------------------------------------
# 7. Landmark_S05_MilitaryWatchtower.fbx — 6.5m Militär-Wachturm
# ---------------------------------------------------------------------------

def build_military_watchtower(out_dir):
    clear_scene()
    objs = []
    plat_y = 3.80
    base_half = 1.55
    top_half = 1.28

    # 4 concrete anchor plinths & battered steel legs
    corners = [(-1.0, -1.0), (1.0, -1.0), (1.0, 1.0), (-1.0, 1.0)]
    for ci, (sx, sz) in enumerate(corners):
        bx, bz = sx * base_half, sz * base_half
        tx, tz = sx * top_half, sz * top_half
        objs.append(make_ubox(f"WT_Foot_{ci}", (0.64, 0.45, 0.64), uloc=(bx, 0.225, bz), mat="Mat_Concrete", bevel=0.03))
        objs.append(make_box_between(f"WT_Leg_{ci}", u2b(bx, 0.40, bz), u2b(tx, plat_y, tz), 0.16, 0.16, mat="Mat_MetalDark", bevel=0.01))
        # Upper canopy roof corner support posts
        objs.append(make_ubox(f"WT_RoofPost_{ci}", (0.12, 2.15, 0.12), uloc=(sx * 1.48, plat_y + 1.12, sz * 1.48), mat="Mat_MetalDark", bevel=0.008))

    # Tiered X-bracing struts on S/W/E faces (leaving N side clear for ladder entry!)
    for tier_a, tier_b in ((0.55, 2.15), (2.15, 3.72)):
        ta = (tier_a - 0.40) / (plat_y - 0.40)
        tb = (tier_b - 0.40) / (plat_y - 0.40)
        ha = base_half + (top_half - base_half) * ta
        hb = base_half + (top_half - base_half) * tb
        for si in (0, 1, 3):  # S, E, W sides (skip N side = idx 2 for ladder)
            c0, c1 = corners[si], corners[(si + 1) % 4]
            p00 = u2b(c0[0] * ha, tier_a, c0[1] * ha)
            p10 = u2b(c1[0] * ha, tier_a, c1[1] * ha)
            p01 = u2b(c0[0] * hb, tier_b, c0[1] * hb)
            p11 = u2b(c1[0] * hb, tier_b, c1[1] * hb)
            objs.append(make_box_between(f"WT_Horiz_{si}_{tier_b:.1f}", p01, p11, 0.08, 0.08, mat="Mat_MetalDark"))
            objs.append(make_box_between(f"WT_DiagA_{si}_{tier_b:.1f}", p00, p11, 0.06, 0.06, mat="Mat_Trim_Zinc"))
            objs.append(make_box_between(f"WT_DiagB_{si}_{tier_b:.1f}", p10, p01, 0.06, 0.06, mat="Mat_Trim_Zinc"))

    # Steel access ladder on N side (+Z) climbing ground -> deck
    make_ladder_u(objs, "WT_Ladder", (0.0, 0.0, 1.56), (0.0, plat_y + 0.10, 1.56), width=0.52, rail_axis='X', step=0.35)

    # Elevated observation platform deck (3.55 x 3.55m)
    objs.append(make_ubox("WT_Deck", (3.55, 0.18, 3.55), uloc=(0.0, plat_y + 0.04, 0.0), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_ubox("WT_DeckTrim", (3.62, 0.12, 3.62), uloc=(0.0, plat_y + 0.10, 0.0), mat="Mat_QuarantineYellow"))

    # Stacked sandbag parapet walls on all sides (ladder gap open on +Z center!)
    sand_y = plat_y + 0.14
    make_sandbag_course_u(objs, "WT_SandS", (-1.52, -1.52), (1.52, -1.52), sand_y, courses=4, bag_h=0.22, bag_d=0.34)
    make_sandbag_course_u(objs, "WT_SandW", (-1.52, -1.35), (-1.52, 1.35), sand_y, courses=4, bag_h=0.22, bag_d=0.34)
    make_sandbag_course_u(objs, "WT_SandE", (1.52, -1.35), (1.52, 1.35), sand_y, courses=4, bag_h=0.22, bag_d=0.34)
    make_sandbag_course_u(objs, "WT_SandNL", (-1.52, 1.52), (-0.52, 1.52), sand_y, courses=3, bag_h=0.22, bag_d=0.34)
    make_sandbag_course_u(objs, "WT_SandNR", (0.52, 1.52), (1.52, 1.52), sand_y, courses=3, bag_h=0.22, bag_d=0.34)

    # Protective overhanging corrugated steel roof (Y = 5.95..6.22m)
    objs.append(make_ubox("WT_Roof", (4.10, 0.16, 4.10), uloc=(0.0, 6.08, 0.0), urot=(0.04, 0.0, 0.0), mat="Mat_CorrugatedMetal", bevel=0.02))
    objs.append(make_ubox("WT_RoofFascia", (4.16, 0.22, 4.16), uloc=(0.0, 5.98, 0.0), mat="Mat_MetalDark", bevel=0.01))

    # Swiveling searchlight (front S corner) + amber beacon (exact max height 6.50m!)
    objs.append(make_ubox("WT_LightMount", (0.14, 0.28, 0.14), uloc=(-1.35, 5.15, -1.78), mat="Mat_MetalDark"))
    objs.append(make_cyl("WT_SearchBody", 0.22, 0.18, 0.36, 12, loc=u2b(-1.35, 5.32, -1.86), rot=(math.pi * 0.42, 0.0, 0.0), mat="Mat_MetalDark"))
    objs.append(make_cyl("WT_SearchLens", 0.19, 0.19, 0.06, 12, loc=u2b(-1.35, 5.26, -2.02), rot=(math.pi * 0.42, 0.0, 0.0), mat="Mat_LampEmissive"))
    objs.append(make_cyl("WT_BeaconBase", 0.14, 0.12, 0.12, 10, loc=u2b(1.38, 6.22, -1.38), mat="Mat_MetalDark"))
    objs.append(make_cyl("WT_BeaconGlow", 0.11, 0.09, 0.22, 10, loc=u2b(1.38, 6.39, -1.38), mat="Mat_AmberEmissive"))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S05_MilitaryWatchtower.fbx"), "S05_MilitaryWatchtower")


# ---------------------------------------------------------------------------
# 8. Landmark_S05_CheckpointGate_Arch.fbx — 10.0m Fahrzeug-Schleusentor
#    Clear lane width 6.2m, height 4.65m, guard booth alcove, barrier arm,
#    Mat_SignQuarantine header & floodlights
# ---------------------------------------------------------------------------

def build_checkpoint_gate_arch(out_dir):
    clear_scene()
    objs = []

    # Massive concrete side blast piers (outer X = ±5.0m -> total width 10.0m exact!)
    for sx in (-1.0, 1.0):
        px = sx * 4.05  # spans 3.10..5.00m -> clear drive lane = 6.20m!
        objs.append(make_ubox(f"CG_PierBase_{sx:.0f}", (1.90, 0.45, 1.95), uloc=(px, 0.225, 0.0), mat="Mat_Concrete", bevel=0.04))
        objs.append(make_ubox(f"CG_Pier_{sx:.0f}", (1.76, 4.95, 1.72), uloc=(px, 2.75, 0.0), mat="Mat_BunkerConcrete", bevel=0.04))
        objs.append(make_ubox(f"CG_PierWarn_{sx:.0f}", (1.80, 0.56, 1.76), uloc=(px, 0.92, 0.0), mat="Mat_QuarantineYellow", bevel=0.01))
        make_bollard(objs, f"CG_Bol_{sx:.0f}_S", (sx * 2.95, 0.0, -1.12), height=0.88, radius=0.085)
        make_bollard(objs, f"CG_Bol_{sx:.0f}_N", (sx * 2.95, 0.0, 1.12), height=0.88, radius=0.085)

    # Guard booth alcove (Wachkabinen-Erker) integrated into -X pier
    objs.append(make_ubox("CG_BoothBase", (1.65, 1.05, 2.40), uloc=(-4.05, 1.38, 0.0), mat="Mat_Concrete", bevel=0.025))
    objs.append(make_ubox("CG_BoothGlass", (1.56, 1.15, 2.30), uloc=(-4.05, 2.48, 0.0), mat="Mat_WindowGlass_Clear"))
    objs.append(make_ubox("CG_BoothRoof", (1.84, 0.16, 2.60), uloc=(-4.05, 3.12, 0.0), mat="Mat_MetalDark", bevel=0.015))
    for gz in (-1.15, 1.15):
        objs.append(make_ubox(f"CG_BoothMull_{gz:.2f}", (1.62, 1.22, 0.10), uloc=(-4.05, 2.48, gz), mat="Mat_MetalDark"))

    # Overhead heavy steel portal truss beam (Y = 4.65..5.65m, width 10.0m)
    objs.append(make_ubox("CG_TopBeam", (10.00, 0.24, 1.48), uloc=(0.0, 5.56, 0.0), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_ubox("CG_BotBeam", (10.00, 0.24, 1.48), uloc=(0.0, 4.74, 0.0), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_ubox("CG_YellowBar", (9.80, 0.14, 1.54), uloc=(0.0, 4.64, 0.0), mat="Mat_QuarantineYellow", bevel=0.008))
    for kx in (-3.2, -1.6, 0.0, 1.6, 3.2):
        objs.append(make_box_between(f"CG_Truss_{kx:.1f}", u2b(kx - 0.72, 4.74, 0.0), u2b(kx + 0.72, 5.56, 0.0), 0.10, 0.10, mat="Mat_Trim_Zinc"))

    # Dual-sided Mat_SignQuarantine header boards facing -Z & +Z
    for fz, faxis in ((-0.80, '+Y'), (0.80, '-Y')):
        objs.append(make_ubox(f"CG_SignFrame_{fz:.2f}", (5.60, 1.06, 0.10), uloc=(0.0, 5.20, fz), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_sign_box(f"CG_SignFace_{fz:.2f}", (5.36, 0.06, 0.86), loc=u2b(0.0, 5.20, fz + (0.05 if fz > 0 else -0.05)), face_axis=faxis, mat="Mat_SignQuarantine"))

    # Raised red/white striped barrier boom arm (Schrankenbaum, hinged at +3.02m, raised 82° so 6m lane is 100% OPEN!)
    objs.append(make_ubox("CG_BarBox", (0.34, 1.15, 0.34), uloc=(3.02, 0.58, -0.78), mat="Mat_QuarantineYellow", bevel=0.015))
    arm_p0 = Vector((3.02, 1.05, -0.78))
    arm_dir = Vector((-math.cos(math.radians(82.0)), math.sin(math.radians(82.0)), 0.0))
    for si in range(6):
        s0 = arm_p0 + arm_dir * (si * 0.58)
        s1 = arm_p0 + arm_dir * ((si + 1) * 0.58)
        bmat = "Mat_MedicalRed" if si % 2 == 0 else "Mat_Plaster_OldTownCream"
        objs.append(make_box_between(f"CG_Boom_{si}", u2b(*s0), u2b(*s1), 0.10, 0.12, mat=bmat))

    # Floodlights & twin corner amber warning beacons
    for lx in (-2.2, 0.0, 2.2):
        for fz in (-0.98, 0.98):
            objs.append(make_ubox(f"CG_Flood_{lx:.1f}_{fz:.2f}", (0.58, 0.18, 0.28), uloc=(lx, 5.80, fz), mat="Mat_MetalDark"))
            objs.append(make_ubox(f"CG_Glow_{lx:.1f}_{fz:.2f}", (0.46, 0.06, 0.18), uloc=(lx, 5.71, fz + (0.04 if fz > 0 else -0.04)), mat="Mat_LampEmissive"))
    for bx in (-4.40, 4.40):
        objs.append(make_cyl(f"CG_BeaconPole_{bx:.1f}", 0.08, 0.07, 0.34, 8, loc=u2b(bx, 5.86, 0.0), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"CG_BeaconGlow_{bx:.1f}", 0.13, 0.11, 0.24, 10, loc=u2b(bx, 6.14, 0.0), mat="Mat_AmberEmissive"))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_S05_CheckpointGate_Arch.fbx"), "S05_CheckpointGate_Arch")


# ---------------------------------------------------------------------------
# 9. Landmark_Checkpoint_WatchtowerGate.fbx — poi_checkpoint_kommando
#    20x14m, 2F (roofY=7.0m), frontSide=S, S notch: ux in [-4,+2], uz in [-7,-5]
#    D_EXT: S(-1,-5), W(-10,0), E(+10,-4), N(-3,+7) -> ALL 100% CLEAR!
# ---------------------------------------------------------------------------

def build_checkpoint_watchtower_gate(out_dir):
    clear_scene()
    objs = []
    roof_y = 7.0

    # South military entrance canopy spanning recessed notch (ux=-4.2..+2.2, uz=-5.1..-9.8, Y=3.28m)
    # 5.4m clear entrance opening around D_EXT (-1.0, -5.0)!
    objs.append(make_ubox("CK_CanDeck", (6.40, 0.24, 4.70), uloc=(-1.0, 3.28, -7.45), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_ubox("CK_CanTop", (6.52, 0.10, 4.82), uloc=(-1.0, 3.44, -7.45), mat="Mat_CorrugatedMetal", bevel=0.015))
    objs.append(make_ubox("CK_CanHazard", (6.56, 0.16, 0.16), uloc=(-1.0, 3.22, -9.84), mat="Mat_QuarantineYellow"))
    for sx in (-1.0, 1.0):
        px = -1.0 + sx * 2.85  # -3.85 and +1.85 -> 5.4m clear!
        make_h_column(objs, f"CK_CanCol_{sx:.0f}", u2b(px, 0.0, -9.35)[:2], 3.18, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.26)
        make_bollard(objs, f"CK_Bol_{sx:.0f}", (px + sx * 0.42, 0.0, -9.85), height=0.88, radius=0.085)
    objs.append(make_ubox("CK_CanLamp", (1.80, 0.06, 0.28), uloc=(-1.0, 3.14, -7.60), mat="Mat_AmberEmissive"))
    objs.append(make_ubox("CK_SignBack", (3.80, 0.88, 0.16), uloc=(-1.0, 3.92, -9.82), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_sign_box("CK_SignFace", (3.56, 0.06, 0.70), loc=u2b(-1.0, 3.92, -9.93), face_axis='+Y', mat="Mat_SignQuarantine"))

    # Column-free rain hoods over side/rear D_EXT doors
    make_cantilever_hood_u(objs, "CK_HoodW", (-10.0, 0.0), 'W', width=2.8, proj=1.25, y_top=3.02)
    make_cantilever_hood_u(objs, "CK_HoodE", (10.0, -4.0), 'E', width=2.8, proj=1.25, y_top=3.02)
    make_cantilever_hood_u(objs, "CK_HoodN", (-3.0, 7.0), 'N', width=2.8, proj=1.25, y_top=3.02)

    # Rooftop sandbag defensive parapet bays (respecting South notch!)
    make_sandbag_course_u(objs, "CK_SandSW", (-9.4, -6.5), (-4.4, -6.5), roof_y, courses=3, bag_h=0.22, bag_d=0.40)
    make_sandbag_course_u(objs, "CK_SandSE", (2.4, -6.5), (9.4, -6.5), roof_y, courses=3, bag_h=0.22, bag_d=0.40)
    make_sandbag_course_u(objs, "CK_SandW", (-9.5, -6.2), (-9.5, 6.2), roof_y, courses=3, bag_h=0.22, bag_d=0.38)
    make_sandbag_course_u(objs, "CK_SandN", (-9.4, 6.5), (9.4, 6.5), roof_y, courses=3, bag_h=0.22, bag_d=0.38)
    # Concrete accent parapet band
    objs.append(make_ubox("CK_ParapetBandW", (6.0, 0.28, 0.22), uloc=(-7.0, roof_y + 0.14, -7.08), mat="Mat_QuarantineYellow"))
    objs.append(make_ubox("CK_ParapetBandE", (8.0, 0.28, 0.22), uloc=(6.0, roof_y + 0.14, -7.08), mat="Mat_QuarantineYellow"))

    # Rooftop Command Watchtower (on solid NE roof: ux=+5.2, uz=+1.4)
    tx, tz = 5.2, 1.4
    objs.append(make_ubox("CK_TowerBase", (4.60, 3.20, 4.40), uloc=(tx, roof_y + 1.60, tz), mat="Mat_BunkerConcrete", bevel=0.04))
    objs.append(make_ubox("CK_TowerDeck", (5.60, 0.28, 5.40), uloc=(tx, roof_y + 3.34, tz), mat="Mat_Concrete", bevel=0.03))
    objs.append(make_ubox("CK_TowerDado", (5.10, 0.90, 4.90), uloc=(tx, roof_y + 3.92, tz), mat="Mat_BunkerConcrete", bevel=0.02))
    objs.append(make_ubox("CK_TowerGlass", (4.86, 1.45, 4.66), uloc=(tx, roof_y + 5.08, tz), mat="Mat_WindowGlass_Clear"))
    for cx in (-2.42, 0.0, 2.42):
        for cz in (-2.32, 2.32):
            objs.append(make_ubox(f"CK_TMull_{cx:.1f}_{cz:.1f}", (0.16, 1.56, 0.16), uloc=(tx + cx, roof_y + 5.08, tz + cz), mat="Mat_MetalDark"))
    objs.append(make_ubox("CK_TowerRoof", (6.10, 0.24, 5.90), uloc=(tx, roof_y + 5.94, tz), mat="Mat_Roof_BitumenFlat", bevel=0.025))
    objs.append(make_ubox("CK_TowerFascia", (6.20, 0.16, 6.00), uloc=(tx, roof_y + 5.84, tz), mat="Mat_MetalDark"))
    objs.append(make_cyl("CK_TowerBeacon", 0.14, 0.12, 0.28, 10, loc=u2b(tx + 2.4, roof_y + 6.20, tz - 2.2), mat="Mat_AmberEmissive"))
    objs.append(make_cyl("CK_TowerSpot", 0.24, 0.20, 0.42, 12, loc=u2b(tx - 1.9, roof_y + 5.65, tz - 2.95), rot=(math.pi * 0.42, 0.0, 0.0), mat="Mat_MetalDark"))
    objs.append(make_cyl("CK_TowerSpotGlow", 0.20, 0.20, 0.06, 12, loc=u2b(tx - 1.9, roof_y + 5.56, tz - 3.16), rot=(math.pi * 0.42, 0.0, 0.0), mat="Mat_LampEmissive"))
    make_ladder_u(objs, "CK_TowerLad", (tx - 2.48, roof_y + 0.05, tz + 1.2), (tx - 2.48, roof_y + 3.40, tz + 1.2), width=0.46, rail_axis='Z')

    # Rooftop Radio & Comms Mast (NW solid roof: ux=-6.2, uz=+2.4)
    rx, rz = -6.2, 2.4
    objs.append(make_ubox("CK_CommsPad", (2.40, 0.28, 2.20), uloc=(rx, roof_y + 0.14, rz), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_ubox("CK_CommsBox", (1.60, 1.45, 1.25), uloc=(rx, roof_y + 1.00, rz), mat="Mat_CarBodyOlive", bevel=0.02))
    objs.append(make_cyl("CK_AntMast", 0.14, 0.06, 8.80, 8, loc=u2b(rx + 0.45, roof_y + 4.80, rz + 0.45), mat="Mat_Trim_Zinc"))
    for cy in (11.2, 13.0, 14.8):
        objs.append(make_cyl(f"CK_AntCross_{cy:.1f}", 0.032, 0.032, 2.20, 6, loc=u2b(rx + 0.45, cy, rz + 0.45), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_MetalDark"))
    objs.append(make_cyl("CK_AntDish", 0.62, 0.54, 0.20, 16, loc=u2b(rx + 0.90, 12.6, rz + 0.15), rot=(0.45, -0.3, 0.5), mat="Mat_Plaster_OldTownCream"))
    objs.append(make_cyl("CK_AntRed", 0.13, 0.13, 0.28, 10, loc=u2b(rx + 0.45, 16.34, rz + 0.45), mat="Mat_EmissiveRedCross"))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Checkpoint_WatchtowerGate.fbx"), "Checkpoint_WatchtowerGate")


# ---------------------------------------------------------------------------
# 10. Landmark_Bahnhof_CranesAndBay.fbx — poi_rangierhalle
#     26x16m, 2F (roofY=7.0m), frontSide=W, notches S(-9..-3,-8..-6), N(+3..+9,+6..+8)
#     D_EXT: W(-13,-1), S(-6,-6), N(+6,+6), E(+13,+5) -> ALL 100% CLEAR!
# ---------------------------------------------------------------------------

def build_bahnhof_cranes_and_bay(out_dir):
    clear_scene()
    objs = []
    roof_y = 7.0

    # Wide West trackside loading bay canopy (ux=-13.0..-17.6, uz=-5.8..+5.4, Y=3.38m)
    # Columns ONLY at uz = -5.4, +1.8, +5.0 -> 7.2m clear bay around Gleistor West (-13.0, -1.0)!
    objs.append(make_ubox("BH_CanDeck", (4.65, 0.22, 11.20), uloc=(-15.32, 3.38, -0.20), urot=(0.0, 0.0, 0.04), mat="Mat_CorrugatedMetal", bevel=0.02))
    objs.append(make_ubox("BH_CanFascia", (0.20, 0.34, 11.30), uloc=(-17.64, 3.24, -0.20), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_ubox("BH_CanYellow", (0.24, 0.14, 11.34), uloc=(-17.66, 3.10, -0.20), mat="Mat_QuarantineYellow"))
    for cz in (-5.40, 1.80, 5.00):
        make_h_column(objs, f"BH_Col_{cz:.1f}", u2b(-17.10, 0.0, cz)[:2], 3.20, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.26)
        make_bollard(objs, f"BH_Bol_{cz:.1f}", (-17.10, 0.0, cz + (-0.48 if cz < 0 else 0.48)), height=0.88, radius=0.085)
    # Rubber dock bumpers flanking W doorway (-13.0, -1.0)
    for bz in (-2.95, 0.95):
        objs.append(make_ubox(f"BH_Bump_{bz:.2f}", (0.26, 0.74, 0.36), uloc=(-13.16, 0.68, bz), mat="Mat_RubberDark", bevel=0.02))
    # Canopy underside bay floodlights
    for lz in (-3.6, -1.0, 3.4):
        objs.append(make_ubox(f"BH_Lamp_{lz:.1f}", (0.85, 0.06, 0.28), uloc=(-15.30, 3.22, lz), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"BH_Glow_{lz:.1f}", (0.72, 0.04, 0.18), uloc=(-15.30, 3.18, lz), mat="Mat_AmberEmissive"))
    # High facade placard over West loading bay
    objs.append(make_ubox("BH_SignBack", (0.18, 1.15, 6.20), uloc=(-13.10, 5.85, -0.20), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_sign_box("BH_SignFace", (0.06, 5.90, 0.92), loc=u2b(-13.22, 5.85, -0.20), face_axis='+X', mat="Mat_SignQuarantine"))

    # Column-free rain hoods over S, N & E doors
    make_cantilever_hood_u(objs, "BH_HoodS", (-6.0, -6.0), 'S', width=3.4, proj=1.35, y_top=3.06)
    make_cantilever_hood_u(objs, "BH_HoodN", (6.0, 6.0), 'N', width=3.4, proj=1.35, y_top=3.06)
    make_cantilever_hood_u(objs, "BH_HoodE", (13.0, 5.0), 'E', width=3.2, proj=1.30, y_top=3.06)

    # Projecting Yellow Overhead Crane Runway Beams & Mobile Trolley Beam (West side over tracks!)
    for cz in (-3.80, 2.60):
        objs.append(make_ubox(f"BH_CraneCurb_{cz:.1f}", (4.20, 0.42, 0.90), uloc=(-10.90, roof_y + 0.21, cz), mat="Mat_Concrete", bevel=0.03))
        objs.append(make_ubox(f"BH_CraneBeam_{cz:.1f}", (9.80, 0.72, 0.44), uloc=(-13.90, roof_y + 0.74, cz), mat="Mat_QuarantineYellow", bevel=0.02))
        objs.append(make_ubox(f"BH_CraneCap_{cz:.1f}", (9.88, 0.12, 0.54), uloc=(-13.90, roof_y + 1.12, cz), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"BH_CraneBot_{cz:.1f}", (9.88, 0.12, 0.54), uloc=(-13.90, roof_y + 0.36, cz), mat="Mat_MetalDark"))
        # Diagonal steel anchor tie-back strut from cantilever tip back to roof curb
        objs.append(make_box_between(f"BH_CraneTie_{cz:.1f}", u2b(-12.20, roof_y + 2.45, cz), u2b(-17.80, roof_y + 1.12, cz), 0.14, 0.14, mat="Mat_MetalDark"))
        objs.append(make_ubox(f"BH_CranePost_{cz:.1f}", (0.28, 2.15, 0.28), uloc=(-12.20, roof_y + 1.48, cz), mat="Mat_MetalDark", bevel=0.015))
    # Transverse yellow bridge-crane trolley & hook suspended above West bay (Y >= 4.7m!)
    objs.append(make_ubox("BH_TrolleyBridge", (0.78, 0.54, 7.20), uloc=(-16.20, roof_y + 1.38, -0.60), mat="Mat_QuarantineYellow", bevel=0.02))
    objs.append(make_ubox("BH_HoistCar", (1.25, 0.78, 1.35), uloc=(-16.20, roof_y + 0.90, -0.95), mat="Mat_MetalDark", bevel=0.02))
    for cx in (-0.28, 0.28):
        objs.append(make_cyl_between(f"BH_Cable_{cx:.2f}", u2b(-16.20 + cx, roof_y + 0.60, -0.95), u2b(-16.20 + cx, 4.95, -0.95), 0.024, 6, mat="Mat_Trim_Zinc"))
    objs.append(make_ubox("BH_HookBlock", (0.72, 0.42, 0.34), uloc=(-16.20, 4.82, -0.95), mat="Mat_QuarantineYellow", bevel=0.015))
    objs.append(make_ubox("BH_HookTip", (0.16, 0.36, 0.16), uloc=(-16.20, 4.46, -0.95), mat="Mat_MetalDark"))

    # Twin longitudinal rooftop skylight monitors (Dach-Oberlichter, well inside solid roof!)
    for idx, mz in enumerate((-2.50, 2.50)):
        objs.append(make_ubox(f"BH_SkyCurb_{idx}", (16.40, 0.32, 2.90), uloc=(0.80, roof_y + 0.16, mz), mat="Mat_Concrete", bevel=0.02))
        objs.append(make_ubox(f"BH_SkyCap_{idx}", (16.56, 0.18, 3.06), uloc=(0.80, roof_y + 1.62, mz), mat="Mat_MetalDark", bevel=0.02))
        for sz in (-1.0, 1.0):
            objs.append(make_ubox(f"BH_SkyGlass_{idx}_{sz:.0f}", (16.10, 1.24, 0.08), uloc=(0.80, roof_y + 0.94, mz + sz * 1.38), mat="Mat_WindowGlass_Clear"))
            for mx in (-6.0, -2.0, 2.0, 6.0, 8.6):
                objs.append(make_ubox(f"BH_SkyMull_{idx}_{sz:.0f}_{mx:.0f}", (0.12, 1.28, 0.14), uloc=(mx, roof_y + 0.94, mz + sz * 1.38), mat="Mat_MetalDark"))
        for mx in (-7.35, 8.95):
            objs.append(make_ubox(f"BH_SkyEnd_{idx}_{mx:.1f}", (0.16, 1.32, 2.90), uloc=(mx, roof_y + 0.94, mz), mat="Mat_CorrugatedMetal"))

    # Industrial roof exhaust turbines
    for vx in (-5.5, 0.5, 6.5):
        objs.append(make_cyl(f"BH_VentBase_{vx:.1f}", 0.44, 0.42, 0.48, 12, loc=u2b(vx, roof_y + 0.24, 0.0), mat="Mat_Trim_Zinc"))
        objs.append(make_cyl(f"BH_VentCap_{vx:.1f}", 0.58, 0.24, 0.28, 12, loc=u2b(vx, roof_y + 0.62, 0.0), mat="Mat_MetalDark"))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Bahnhof_CranesAndBay.fbx"), "Bahnhof_CranesAndBay")


# ---------------------------------------------------------------------------
# 11. Landmark_Stellwerk_GlassTower.fbx — 3G poi_stellwerk (roofY = 10.5m!)
#     14x12m, frontSide=S, SW notch: ux in [-7,-3], uz in [-6,-4]
#     D_EXT: W(-3,-5), S(+4,-6), E(+7,-1) -> ALL 100% CLEAR!
# ---------------------------------------------------------------------------

def build_stellwerk_glass_tower(out_dir):
    clear_scene()
    objs = []
    roof_y = 10.5

    # Column-free rain hoods over lower D_EXT doors
    make_cantilever_hood_u(objs, "STW_HoodS", (4.0, -6.0), 'S', width=2.8, proj=1.25, y_top=3.04)
    make_cantilever_hood_u(objs, "STW_HoodW", (-3.0, -5.0), 'W', width=2.4, proj=1.10, y_top=3.04)
    make_cantilever_hood_u(objs, "STW_HoodE", (7.0, -1.0), 'E', width=2.6, proj=1.15, y_top=3.04)

    # Iconic cantilevered steel wrap-around balcony (Umlaufbalkon) at Y = 10.50m
    # Building F2 outer wall faces (WT_EXT=0.28m): X in [-7.14,+7.14], Z in [-6.14,+6.14],
    # SW notch empty for ux in [-7,-3], uz in [-6,-4] (notch outer S face at uz=-4.14).
    bal_x0, bal_x1 = -6.80, 7.60
    bal_z0, bal_z1 = -4.90, 6.60
    bal_cx = (bal_x0 + bal_x1) * 0.5
    bal_cz = (bal_z0 + bal_z1) * 0.5
    bal_w = bal_x1 - bal_x0
    bal_d = bal_z1 - bal_z0
    objs.append(make_ubox("STW_BalDeck", (bal_w, 0.30, bal_d), uloc=(bal_cx, roof_y + 0.15, bal_cz), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_ubox("STW_BalTrim", (bal_w + 0.12, 0.12, bal_d + 0.12), uloc=(bal_cx, roof_y + 0.26, bal_cz), mat="Mat_QuarantineYellow"))

    # Diagonal steel support brackets anchored strictly OUTSIDE the F2 exterior wall faces
    # (never inside the 14x12m building envelope!) on the cantilevered SW notch, North & East rims.
    # SW notch South cantilever (uz=-4.14 outer wall face -> bal_z0=-4.90, above WIN_SHOP shutter box Y<=10.04m)
    for bx in (-6.0, -4.0):
        objs.append(make_box_between(f"STW_BrkS_{bx:.0f}", u2b(bx, roof_y - 0.38, -4.25), u2b(bx, roof_y + 0.02, bal_z0 + 0.14), 0.14, 0.18, mat="Mat_MetalDark"))
    # North cantilever (uz=+6.14 outer wall face -> bal_z1=+6.60, aligned to solid F2 masonry piers)
    for bx in (-5.0, -1.0, 3.0, 5.0):
        objs.append(make_box_between(f"STW_BrkN_{bx:.0f}", u2b(bx, roof_y - 0.55, 6.24), u2b(bx, roof_y + 0.02, bal_z1 - 0.10), 0.14, 0.18, mat="Mat_MetalDark"))
    # East cantilever (ux=+7.14 outer wall face -> bal_x1=+7.60, aligned to solid F2 masonry piers)
    for bz in (-4.0, 0.0, 4.0):
        objs.append(make_box_between(f"STW_BrkE_{bz:.0f}", u2b(7.24, roof_y - 0.55, bz), u2b(bal_x1 - 0.10, roof_y + 0.02, bz), 0.14, 0.18, mat="Mat_MetalDark"))

    # Full perimeter galvanized safety railing around Umlaufbalkon (Y = 10.80..11.92m)
    ry = roof_y + 0.30
    make_railing_u(objs, "STW_RailS", (bal_x0 + 0.12, ry, bal_z0 + 0.12), (bal_x1 - 0.12, ry, bal_z0 + 0.12), height=1.12, post_step=2.4)
    make_railing_u(objs, "STW_RailN", (bal_x0 + 0.12, ry, bal_z1 - 0.12), (bal_x1 - 0.12, ry, bal_z1 - 0.12), height=1.12, post_step=2.4)
    make_railing_u(objs, "STW_RailW", (bal_x0 + 0.12, ry, bal_z0 + 0.12), (bal_x0 + 0.12, ry, bal_z1 - 0.12), height=1.12, post_step=2.4)
    make_railing_u(objs, "STW_RailE", (bal_x1 - 0.12, ry, bal_z0 + 0.12), (bal_x1 - 0.12, ry, bal_z1 - 0.12), height=1.12, post_step=2.4)

    # Kanzel lower dark clinker/steel dado knee-wall (Y = 10.80..11.72m)
    cx, cz = 0.40, 0.65
    kw_b, kd_b = 10.60, 7.60  # base footprint of inclined glass box
    kw_t, kd_t = 11.40, 8.40  # top flares outward like iconic German Stellwerk!
    objs.append(make_ubox("STW_Dado", (kw_b, 0.92, kd_b), uloc=(cx, ry + 0.46, cz), mat="Mat_Clinker_DarkBrown", bevel=0.025))
    objs.append(make_ubox("STW_Sill", (kw_b + 0.24, 0.12, kd_b + 0.24), uloc=(cx, ry + 0.94, cz), mat="Mat_MetalDark", bevel=0.01))

    # 360° outward-canted panoramic clear glass cab (Y = 11.76..13.95m)
    gb, gt = ry + 0.96, ry + 3.16
    hb0, hd0 = kw_b * 0.5 - 0.08, kd_b * 0.5 - 0.08
    hb1, hd1 = kw_t * 0.5 - 0.08, kd_t * 0.5 - 0.08
    # Build 4 inclined glass wall panes cleanly using make_prism_u with thin thickness
    t_gl = 0.06
    # South & North inclined panes
    for tag, sgn in (("S", -1.0), ("N", 1.0)):
        pa = [(cx - hb0, gb, cz + sgn * hd0), (cx + hb0, gb, cz + sgn * hd0), (cx + hb0, gb, cz + sgn * (hd0 - t_gl)), (cx - hb0, gb, cz + sgn * (hd0 - t_gl))]
        pb = [(cx - hb1, gt, cz + sgn * hd1), (cx + hb1, gt, cz + sgn * hd1), (cx + hb1, gt, cz + sgn * (hd1 - t_gl)), (cx - hb1, gt, cz + sgn * (hd1 - t_gl))]
        objs.append(make_prism_u(f"STW_Glass_{tag}", pa, pb, mat="Mat_WindowGlass_Clear", uv_scale=0.35))
        for ti in range(6):
            u = -1.0 + ti * 0.40
            objs.append(make_box_between(f"STW_Mull_{tag}_{ti}", u2b(cx + u * hb0, gb, cz + sgn * (hd0 + 0.02)), u2b(cx + u * hb1, gt, cz + sgn * (hd1 + 0.02)), 0.14, 0.14, mat="Mat_MetalDark"))
    # West & East inclined panes
    for tag, sgn in (("W", -1.0), ("E", 1.0)):
        pa = [(cx + sgn * hb0, gb, cz - hd0), (cx + sgn * hb0, gb, cz + hd0), (cx + sgn * (hb0 - t_gl), gb, cz + hd0), (cx + sgn * (hb0 - t_gl), gb, cz - hd0)]
        pb = [(cx + sgn * hb1, gt, cz - hd1), (cx + sgn * hb1, gt, cz + hd1), (cx + sgn * (hb1 - t_gl), gt, cz + hd1), (cx + sgn * (hb1 - t_gl), gt, cz - hd1)]
        objs.append(make_prism_u(f"STW_Glass_{tag}", pa, pb, mat="Mat_WindowGlass_Clear", uv_scale=0.35))
        for ti in range(5):
            u = -1.0 + ti * 0.50
            objs.append(make_box_between(f"STW_Mull_{tag}_{ti}", u2b(cx + sgn * (hb0 + 0.02), gb, cz + u * hd0), u2b(cx + sgn * (hb1 + 0.02), gt, cz + u * hd1), 0.14, 0.14, mat="Mat_MetalDark"))

    # Interior silhouette control console desk + warm amber indicator strip visible through glazing!
    objs.append(make_ubox("STW_Console", (7.40, 0.96, 1.35), uloc=(cx, ry + 1.02, cz - 1.25), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_ubox("STW_ConsoleGlow", (6.60, 0.16, 0.35), uloc=(cx, ry + 1.54, cz - 1.25), mat="Mat_AmberEmissive"))
    objs.append(make_ubox("STW_CeilLight", (5.20, 0.08, 0.65), uloc=(cx, gt - 0.14, cz), mat="Mat_LampEmissive"))

    # Cantilevered sun-visor flat roof (Y = 13.95..14.52m)
    objs.append(make_ubox("STW_RoofSoffit", (14.20, 0.28, 11.20), uloc=(cx, gt + 0.14, cz), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_ubox("STW_RoofMembrane", (14.00, 0.16, 11.00), uloc=(cx, gt + 0.34, cz), mat="Mat_Roof_BitumenFlat", bevel=0.015))
    objs.append(make_ubox("STW_RoofTrim", (14.34, 0.18, 11.34), uloc=(cx, gt + 0.24, cz), mat="Mat_QuarantineYellow"))

    # Tall Bahnfunk Lattice Antenna Mast atop Kanzel roof (Y = 14.4..23.0m skyline landmark!)
    mx, mz = 3.80, 2.40
    objs.append(make_ubox("STW_MastBase", (1.60, 0.30, 1.60), uloc=(mx, gt + 0.50, mz), mat="Mat_Concrete", bevel=0.02))
    for lx in (-0.52, 0.52):
        for lz in (-0.52, 0.52):
            objs.append(make_box_between(f"STW_MLeg_{lx:.1f}_{lz:.1f}", u2b(mx + lx, gt + 0.60, mz + lz), u2b(mx + lx * 0.26, 22.40, mz + lz * 0.26), 0.085, 0.085, mat="Mat_Trim_Zinc"))
    for my in (16.0, 17.6, 19.2, 20.8, 22.2):
        t = (my - (gt + 0.60)) / (22.40 - (gt + 0.60))
        hw_m = 0.52 * (1.0 - t) + 0.14 * t
        objs.append(make_ubox(f"STW_MRing_{my:.1f}", (hw_m * 2.1, 0.07, hw_m * 2.1), uloc=(mx, my, mz), mat="Mat_MetalDark"))
    objs.append(make_cyl("STW_Dish", 0.72, 0.62, 0.24, 16, loc=u2b(mx - 0.68, 19.60, mz - 0.25), rot=(0.45, 0.35, -0.5), mat="Mat_Plaster_OldTownCream"))
    objs.append(make_cyl("STW_Whip", 0.04, 0.02, 2.60, 6, loc=u2b(mx, 23.40, mz), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("STW_RedBeacon", 0.14, 0.14, 0.30, 10, loc=u2b(mx, 22.65, mz), mat="Mat_EmissiveRedCross"))
    # Corner amber strobe on roof edge
    objs.append(make_cyl("STW_RoofStrobe", 0.12, 0.10, 0.24, 10, loc=u2b(-6.0, gt + 0.54, -4.4), mat="Mat_AmberEmissive"))

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Stellwerk_GlassTower.fbx"), "Stellwerk_GlassTower")


# ---------------------------------------------------------------------------
# 12. Landmark_Lazarett_MilitaryTent.fbx — poi_feldlazarett
#     18x12m, 1F (roofY=3.5m), frontSide=N, N notch: ux in [-3,+3], uz in [+4,+6]
#     D_EXT: N(0,+4), W(-9,-3), S(-2,-6), E(+9,-3) -> ALL 100% CLEAR!
# ---------------------------------------------------------------------------

def build_lazarett_military_tent(out_dir):
    clear_scene()
    objs = []
    roof_y = 3.5

    # Arched military field-hospital tent vestibule projecting North from notch (uz=+4.2..+11.0)
    # 6.0m wide clear walkthrough bay centered at D_EXT (0.0, +4.0)!
    tent_hw = 3.35
    z_a, z_b = 4.20, 11.00
    tent_pts = [
        (-tent_hw, 2.65), (-tent_hw + 0.28, 3.28), (-2.15, 3.92), (-1.05, 4.28),
        (0.0, 4.40), (1.05, 4.28), (2.15, 3.92), (tent_hw - 0.28, 3.28), (tent_hw, 2.65),
        (tent_hw - 0.14, 2.62), (2.10, 3.76), (0.0, 4.24), (-2.10, 3.76), (-tent_hw + 0.14, 2.62),
    ]
    objs.append(make_prism_u("LZ_TentCanopy", [(x, y, z_a) for (x, y) in tent_pts], [(x, y, z_b) for (x, y) in tent_pts], mat="Mat_Furn_MutedFabric", uv_scale=0.35))
    # Rolled-up canvas side valence strips
    for sx in (-1.0, 1.0):
        objs.append(make_cyl(f"LZ_Valence_{sx:.0f}", 0.14, 0.14, z_b - z_a, 10, loc=u2b(sx * (tent_hw - 0.08), 2.58, (z_a + z_b) * 0.5), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_CarBodyOlive"))
        for rz in (6.10, 8.50, 10.82):
            make_h_column(objs, f"LZ_RibCol_{sx:.0f}_{rz:.1f}", u2b(sx * 3.12, 0.0, rz)[:2], 2.75, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.20)
            make_bollard(objs, f"LZ_Bol_{sx:.0f}_{rz:.1f}", (sx * 3.46, 0.0, rz), height=0.80, radius=0.075, mat="Mat_QuarantineYellow")
    # Hanging tent interior bright lamps
    for lz in (6.4, 9.2):
        objs.append(make_ubox(f"LZ_TentLamp_{lz:.1f}", (1.35, 0.08, 0.28), uloc=(0.0, 3.85, lz), mat="Mat_LampEmissive"))

    # Large white gable sign board + glowing Red Cross banner facing North ('-Y' Blender)
    objs.append(make_ubox("LZ_FrontBoard", (2.60, 1.15, 0.18), uloc=(0.0, 3.82, z_b + 0.04), mat="Mat_Plaster_OldTownCream", bevel=0.015))
    objs.append(make_ubox("LZ_FrontBorder", (2.74, 0.12, 0.20), uloc=(0.0, 3.22, z_b + 0.05), mat="Mat_MedicalRed"))
    make_red_cross(objs, "LZ_FrontCross", (0.0, 3.86, z_b + 0.16), size=0.82, thickness=0.08, face_axis='-Y', emissive=True)

    # Medical red perimeter parapet accent bands (respecting North notch!)
    objs.append(make_ubox("LZ_BandNW", (6.0, 0.24, 0.22), uloc=(-6.0, roof_y + 0.12, 6.06), mat="Mat_MedicalRed"))
    objs.append(make_ubox("LZ_BandNE", (6.0, 0.24, 0.22), uloc=(6.0, roof_y + 0.12, 6.06), mat="Mat_MedicalRed"))
    objs.append(make_ubox("LZ_BandW", (0.22, 0.24, 12.12), uloc=(-9.06, roof_y + 0.12, 0.0), mat="Mat_MedicalRed"))
    objs.append(make_ubox("LZ_BandE", (0.22, 0.24, 12.12), uloc=(9.06, roof_y + 0.12, 0.0), mat="Mat_MedicalRed"))

    # Monumental horizontal Roof Red Cross medallion (6.0 x 6.0m — visible from B54 & Stellwerk!)
    objs.append(make_ubox("LZ_RoofPad", (6.40, 0.14, 6.40), uloc=(2.80, roof_y + 0.07, -1.20), mat="Mat_Plaster_OldTownCream", bevel=0.02))
    make_red_cross(objs, "LZ_RoofCross", (2.80, roof_y + 0.18, -1.20), size=4.60, thickness=0.08, face_axis='UP', emissive=False)

    # Field generator unit & tall vertical exhaust pipe on SW solid roof
    gx, gz = -5.60, -2.00
    objs.append(make_ubox("LZ_GenPad", (3.10, 0.22, 2.20), uloc=(gx, roof_y + 0.11, gz), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_ubox("LZ_GenBody", (2.65, 1.48, 1.75), uloc=(gx, roof_y + 0.96, gz), mat="Mat_CarBodyOlive", bevel=0.03))
    objs.append(make_ubox("LZ_GenLouver", (1.90, 0.85, 0.08), uloc=(gx, roof_y + 1.00, gz - 0.89), mat="Mat_MetalDark"))
    objs.append(make_cyl("LZ_ExhBase", 0.24, 0.20, 0.40, 12, loc=u2b(gx - 0.85, roof_y + 1.85, gz + 0.45), mat="Mat_MetalDark"))
    objs.append(make_cyl("LZ_ExhPipe", 0.14, 0.13, 3.60, 12, loc=u2b(gx - 0.85, roof_y + 3.80, gz + 0.45), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("LZ_ExhCap", 0.22, 0.10, 0.16, 12, loc=u2b(gx - 0.85, roof_y + 5.66, gz + 0.45), mat="Mat_MetalDark"))

    # Column-free rain hoods over side/rear D_EXT doors
    make_cantilever_hood_u(objs, "LZ_HoodW", (-9.0, -3.0), 'W', width=2.8, proj=1.20, y_top=2.98)
    make_cantilever_hood_u(objs, "LZ_HoodE", (9.0, -3.0), 'E', width=2.8, proj=1.20, y_top=2.98)
    make_cantilever_hood_u(objs, "LZ_HoodS", (-2.0, -6.0), 'S', width=2.6, proj=1.15, y_top=2.98)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Lazarett_MilitaryTent.fbx"), "Lazarett_MilitaryTent")


# ---------------------------------------------------------------------------
# 13. Landmark_Lokschuppen_ArchDoors.fbx — poi_lokschuppen
#     20x12m, 1F (roofY=3.5m), frontSide=N, N notch: ux in [-6,0], uz in [+4,+6]
#     D_EXT: N Lok-Tor 1 (-5,+4), N Lok-Tor 2 (-1,+4), S(-5,-6), E(+10,-3) -> ALL 100% CLEAR!
# ---------------------------------------------------------------------------

def build_lokschuppen_arch_doors(out_dir):
    clear_scene()
    objs = []
    roof_y = 3.5

    # Twin historic clinker-brick locomotive arch portals framing BOTH North doors (-5,+4) & (-1,+4)!
    # Outer piers sit at ux = -6.90, -3.00, +0.90 at uz = +6.10 -> 3.32m clear opening EACH!
    pier_xs = (-6.90, -3.00, 0.90)
    arch_z = 6.08
    for pi, px in enumerate(pier_xs):
        pw = 0.56 if pi == 1 else 0.62
        objs.append(make_ubox(f"LK_PierBase_{pi}", (pw + 0.14, 0.55, 0.88), uloc=(px, 0.275, arch_z), mat="Mat_CurbGranite", bevel=0.02))
        objs.append(make_ubox(f"LK_Pier_{pi}", (pw, 2.38, 0.78), uloc=(px, 1.72, arch_z), mat="Mat_ClinkerBrick", bevel=0.02))
        objs.append(make_ubox(f"LK_PierImpost_{pi}", (pw + 0.18, 0.20, 0.92), uloc=(px, 2.98, arch_z), mat="Mat_CurbGranite", bevel=0.015))

    # Twin segmented masonry arches spanning (-6.60..-3.28) and (-2.72..+0.60)
    for ai, ax in enumerate((-5.00, -1.00)):
        r_in = 1.66
        r_out = 2.02
        n_v = 11
        for vi in range(n_v):
            a0 = math.pi * (vi / n_v)
            a1 = math.pi * ((vi + 1) / n_v)
            am = (a0 + a1) * 0.5
            is_key = (vi == n_v // 2)
            r_o = r_out + (0.14 if is_key else 0.0)
            p_s = [
                (ax + math.cos(a0) * r_in, 2.86 + math.sin(a0) * r_in * 0.74, arch_z - 0.36),
                (ax + math.cos(a1) * r_in, 2.86 + math.sin(a1) * r_in * 0.74, arch_z - 0.36),
                (ax + math.cos(a1) * r_o, 2.86 + math.sin(a1) * r_o * 0.78, arch_z - 0.36),
                (ax + math.cos(a0) * r_o, 2.86 + math.sin(a0) * r_o * 0.78, arch_z - 0.36),
            ]
            p_e = [(x, y, arch_z + 0.40) for (x, y, _) in p_s]
            vmat = "Mat_CurbGranite" if is_key else ("Mat_Clinker_DarkBrown" if vi % 2 == 0 else "Mat_ClinkerBrick")
            objs.append(make_prism_u(f"LK_Arch_{ai}_{vi}", p_s, p_e, mat=vmat, uv_scale=0.45))

    # Historic stepped brick gable header parapet & flat arcade tie-slab back to notch wall (uz=+4.0)
    objs.append(make_ubox("LK_HeaderWall", (8.42, 0.96, 0.68), uloc=(-3.00, 4.78, arch_z), mat="Mat_ClinkerBrick", bevel=0.02))
    objs.append(make_ubox("LK_HeaderCap", (8.64, 0.20, 0.88), uloc=(-3.00, 5.34, arch_z), mat="Mat_CurbGranite", bevel=0.015))
    objs.append(make_ubox("LK_GableStep", (4.20, 0.68, 0.66), uloc=(-3.00, 5.76, arch_z), mat="Mat_ClinkerBrick", bevel=0.02))
    objs.append(make_ubox("LK_GableCap", (4.44, 0.18, 0.84), uloc=(-3.00, 6.16, arch_z), mat="Mat_CurbGranite", bevel=0.015))
    objs.append(make_ubox("LK_ArcadeSoffit", (8.20, 0.32, 2.38), uloc=(-3.00, 4.38, 5.10), mat="Mat_Roof_BitumenFlat", bevel=0.015))
    # Antique station clock medallion centered on stepped gable facing N ('-Y' Blender)
    objs.append(make_cyl("LK_ClockRim", 0.56, 0.56, 0.16, 20, loc=u2b(-3.00, 5.30, arch_z + 0.42), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_MetalDark"))
    objs.append(make_cyl("LK_ClockFace", 0.46, 0.46, 0.18, 20, loc=u2b(-3.00, 5.30, arch_z + 0.44), rot=(math.pi * 0.5, 0.0, 0.0), mat="Mat_Plaster_OldTownCream"))

    # Historic rooftop clerestory skylight monitor (Dach-Oberlichtband, well inside solid roof)
    objs.append(make_ubox("LK_SkyBase", (14.40, 0.36, 3.80), uloc=(0.20, roof_y + 0.18, -0.80), mat="Mat_Clinker_DarkBrown", bevel=0.02))
    for sz in (-1.0, 1.0):
        objs.append(make_ubox(f"LK_SkyGlass_{sz:.0f}", (14.10, 1.15, 0.08), uloc=(0.20, roof_y + 0.92, -0.80 + sz * 1.82), mat="Mat_WindowGlass_Clear"))
        for mx in (-6.0, -3.0, 0.0, 3.0, 6.0):
            objs.append(make_ubox(f"LK_SkyMull_{sz:.0f}_{mx:.0f}", (0.12, 1.18, 0.14), uloc=(mx + 0.20, roof_y + 0.92, -0.80 + sz * 1.82), mat="Mat_MetalDark"))
    # Pitched dark slate clerestory roof
    sky_prof = [(-2.05, roof_y + 1.48), (0.0, roof_y + 2.18), (2.05, roof_y + 1.48), (2.05, roof_y + 1.38), (0.0, roof_y + 2.04), (-2.05, roof_y + 1.38)]
    objs.append(make_prism_u("LK_SkyRoof", [(-7.15, y, -0.80 + dz) for (dz, y) in sky_prof], [(7.55, y, -0.80 + dz) for (dz, y) in sky_prof], mat="Mat_RoofSlate", uv_scale=0.32))

    # 2 tall cast-iron locomotive exhaust smoke stacks (Rauchabzug-Schlote) above loco bays!
    for si, sx in enumerate((-5.00, -1.00)):
        sz = -2.40
        objs.append(make_cyl(f"LK_StackHood_{si}", 0.86, 0.44, 0.95, 16, loc=u2b(sx, roof_y + 0.48, sz), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"LK_StackPipe_{si}", 0.42, 0.34, 4.10, 16, loc=u2b(sx, roof_y + 2.95, sz), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"LK_StackRing_{si}", 0.46, 0.46, 0.12, 16, loc=u2b(sx, roof_y + 3.60, sz), mat="Mat_ContainerRust"))
        objs.append(make_cyl(f"LK_StackCap_{si}", 0.56, 0.18, 0.24, 16, loc=u2b(sx, roof_y + 5.18, sz), mat="Mat_MetalDark"))

    make_cantilever_hood_u(objs, "LK_HoodS", (-5.0, -6.0), 'S', width=3.0, proj=1.20, y_top=2.98)
    make_cantilever_hood_u(objs, "LK_HoodE", (10.0, -3.0), 'E', width=2.8, proj=1.15, y_top=2.98)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Lokschuppen_ArchDoors.fbx"), "Lokschuppen_ArchDoors")


# ---------------------------------------------------------------------------
# 14. Landmark_Container_Gantry.fbx — poi_container_kranwache
#     14x10m, 1F (roofY=3.5m), frontSide=N, NW notch: ux in [-7,-3], uz in [+3,+5]
#     Gantry straddles entire building at ux = ±8.25m, uz = ±4.8m -> h = 13.5m!
#     D_EXT: N(+2,+5), W(-7,-2), S(+4,-5) -> ALL 100% CLEAR!
# ---------------------------------------------------------------------------

def build_container_gantry(out_dir):
    clear_scene()
    objs = []
    roof_y = 3.5

    # Flush-embedded steel crane rail tracks & wheeled bogie trucks outside W/E walls (ux = ±8.25m)
    for sx in (-1.0, 1.0):
        gx = sx * 8.25
        objs.append(make_ubox(f"CGN_Rail_{sx:.0f}", (0.30, 0.025, 13.60), uloc=(gx, 0.0125, 0.0), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"CGN_RailTop_{sx:.0f}", (0.12, 0.012, 13.60), uloc=(gx, 0.031, 0.0), mat="Mat_Trim_Zinc"))
        # Sill bogie truck housing spanning uz = -5.6..+5.6 (below foot of A-frame, leaves W D_EXT at Z=-2.0 open!)
        for bz in (-4.80, 4.80):
            objs.append(make_ubox(f"CGN_Bogie_{sx:.0f}_{bz:.1f}", (0.98, 0.72, 2.20), uloc=(gx, 0.56, bz), mat="Mat_QuarantineYellow", bevel=0.025))
            objs.append(make_ubox(f"CGN_Bumper_{sx:.0f}_{bz:.1f}", (1.02, 0.24, 2.26), uloc=(gx, 0.34, bz), mat="Mat_MetalDark"))
            for dz in (-0.72, 0.72):
                objs.append(make_cyl(f"CGN_Wheel_{sx:.0f}_{bz:.1f}_{dz:.2f}", 0.24, 0.24, 0.32, 14, loc=u2b(gx, 0.24, bz + dz), rot=(0.0, math.pi * 0.5, 0.0), mat="Mat_MetalDark"))
            # Tapered A-frame portal leg rising cleanly from (gx, 0.90, bz) -> (gx, 11.40, ±1.35)
            tz = -1.35 if bz < 0 else 1.35
            objs.append(make_box_between(f"CGN_Leg_{sx:.0f}_{bz:.1f}", u2b(gx, 0.90, bz), u2b(gx, 11.40, tz), 0.72, 0.72, mat="Mat_QuarantineYellow", bevel=0.025))
            # Black hazard chevron bands along A-frame leg
            for ti in (0.28, 0.55, 0.80):
                py = 0.90 + (11.40 - 0.90) * ti
                pz = bz + (tz - bz) * ti
                objs.append(make_ubox(f"CGN_Band_{sx:.0f}_{bz:.1f}_{ti:.2f}", (0.80, 0.36, 0.84), uloc=(gx, py, pz), mat="Mat_MetalDark"))
        # Upper horizontal tie beam tying the A-frame legs safely above W D_EXT doorway (Y=7.2m)
        objs.append(make_ubox(f"CGN_Tie_{sx:.0f}", (0.48, 0.48, 6.20), uloc=(gx, 6.95, 0.0), mat="Mat_MetalDark", bevel=0.015))
    # Maintenance steel ladder up East A-frame side
    make_ladder_u(objs, "CGN_Lad", (8.72, 0.95, 4.75), (8.72, 11.20, 1.35), width=0.44, rail_axis='Z', step=0.38)

    # Overhead twin yellow-black box girders (Y = 11.30..12.80m, cantilevering X = -12.6..+12.6m!)
    for gz in (-1.35, 1.35):
        objs.append(make_ubox(f"CGN_Girder_{gz:.2f}", (25.20, 1.48, 0.76), uloc=(0.0, 12.04, gz), mat="Mat_QuarantineYellow", bevel=0.03))
        objs.append(make_ubox(f"CGN_GirderTop_{gz:.2f}", (25.28, 0.16, 0.86), uloc=(0.0, 12.82, gz), mat="Mat_MetalDark"))
        objs.append(make_ubox(f"CGN_GirderBot_{gz:.2f}", (25.28, 0.16, 0.86), uloc=(0.0, 11.26, gz), mat="Mat_MetalDark"))
        for kx in (-10.0, -5.0, 0.0, 5.0, 10.0):
            objs.append(make_ubox(f"CGN_Stripe_{gz:.2f}_{kx:.0f}", (1.10, 1.42, 0.82), uloc=(kx, 12.04, gz), mat="Mat_MetalDark"))
    # End bumper cross-headers tying twin girders
    for ex in (-12.50, 12.50):
        objs.append(make_ubox(f"CGN_EndTie_{ex:.1f}", (0.42, 1.42, 3.60), uloc=(ex, 12.04, 0.0), mat="Mat_MetalDark", bevel=0.02))
    # Top maintenance catwalk & galvanized safety railing (max height = EXACTLY 13.50m!)
    objs.append(make_ubox("CGN_Catwalk", (24.40, 0.08, 1.72), uloc=(0.0, 12.86, 0.0), mat="Mat_MetalDark"))
    make_railing_u(objs, "CGN_TopRailN", (-12.0, 12.90, 0.86), (12.0, 12.90, 0.86), height=0.60, post_step=3.0)
    make_railing_u(objs, "CGN_TopRailS", (-12.0, 12.90, -0.86), (12.0, 12.90, -0.86), height=0.60, post_step=3.0)

    # Hoist trolley carriage (Laufkatze) + hanging steel container spreader (above building roof!)
    tx = -4.80
    objs.append(make_ubox("CGN_Trolley", (3.20, 0.92, 3.20), uloc=(tx, 11.15, 0.0), mat="Mat_MetalDark", bevel=0.025))
    objs.append(make_ubox("CGN_TrolleyCab", (1.65, 1.25, 1.45), uloc=(tx + 0.95, 10.35, 1.85), mat="Mat_QuarantineYellow", bevel=0.02))
    objs.append(make_ubox("CGN_TrolleyGlass", (1.42, 0.72, 0.08), uloc=(tx + 0.95, 10.42, 2.58), mat="Mat_WindowGlass_Clear"))
    for cx in (-1.05, 1.05):
        for cz in (-0.85, 0.85):
            objs.append(make_cyl_between(f"CGN_Cable_{cx:.1f}_{cz:.1f}", u2b(tx + cx, 10.72, cz), u2b(tx + cx, 7.65, cz), 0.028, 6, mat="Mat_Trim_Zinc"))
    objs.append(make_ubox("CGN_Spreader", (4.60, 0.36, 2.40), uloc=(tx, 7.50, 0.0), mat="Mat_QuarantineYellow", bevel=0.02))
    objs.append(make_ubox("CGN_SpreaderBeam", (4.70, 0.14, 2.50), uloc=(tx, 7.36, 0.0), mat="Mat_MetalDark"))

    # Overhead floodlight bars (Flutlichtbalken) mounted along girder undersides
    for fx in (-10.5, -2.5, 4.5, 10.5):
        for gz in (-1.92, 1.92):
            objs.append(make_ubox(f"CGN_FloodBar_{fx:.1f}_{gz:.2f}", (1.40, 0.22, 0.34), uloc=(fx, 11.12, gz), mat="Mat_MetalDark"))
            objs.append(make_ubox(f"CGN_FloodGlow_{fx:.1f}_{gz:.2f}", (1.24, 0.06, 0.24), uloc=(fx, 10.99, gz), mat="Mat_LampEmissive"))

    # Rooftop comms mast & column-free entrance hood over N Leitstand (+2.0, +5.0)
    objs.append(make_cyl("CGN_RoofMast", 0.08, 0.04, 3.10, 8, loc=u2b(3.60, roof_y + 1.55, 1.20), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("CGN_RoofBeacon", 0.11, 0.11, 0.22, 10, loc=u2b(3.60, roof_y + 3.18, 1.20), mat="Mat_AmberEmissive"))
    make_cantilever_hood_u(objs, "CGN_HoodN", (2.0, 5.0), 'N', width=2.8, proj=1.20, y_top=3.00)
    make_cantilever_hood_u(objs, "CGN_HoodW", (-7.0, -2.0), 'W', width=2.8, proj=1.15, y_top=3.00)
    make_cantilever_hood_u(objs, "CGN_HoodS", (4.0, -5.0), 'S', width=2.6, proj=1.15, y_top=3.00)

    export_fbx_by_material(objs, os.path.join(out_dir, "Landmark_Container_Gantry.fbx"), "Container_Gantry")


def main():
    argv = sys.argv
    default_dir = os.path.join("Assets", "_Project", "Art", "Models", "Architecture", "Landmarks")
    out_dir = argv[argv.index("--") + 1] if "--" in argv else default_dir
    out_dir = os.path.abspath(out_dir)
    if os.path.basename(out_dir).lower() != "landmarks":
        out_dir = os.path.join(out_dir, "Landmarks")

    build_railtrack_12m(out_dir)
    build_waggon_boxcar(out_dir)
    build_waggon_tanker(out_dir)
    build_waggon_flatbed(out_dir)
    build_overpass_b54(out_dir)
    build_hesco_wall_6m(out_dir)
    build_military_watchtower(out_dir)
    build_checkpoint_gate_arch(out_dir)
    build_checkpoint_watchtower_gate(out_dir)
    build_bahnhof_cranes_and_bay(out_dir)
    build_stellwerk_glass_tower(out_dir)
    build_lazarett_military_tent(out_dir)
    build_lokschuppen_arch_doors(out_dir)
    build_container_gantry(out_dir)

    print(f"=== All 14 Sector 05 Bahnhof Kit FBXs built under {out_dir} ===")


if __name__ == "__main__":
    main()
