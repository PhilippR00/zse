"""
ZSE — Shared Blender 5.0 Geometry, UV & Unity-FBX Export Helpers.
Pure helper library (exports 0 FBX files on its own).

Imported by single-owner ZSE Blender asset builders so no builder script ever
needs to import another FBX-exporting script.
"""

import math
import os
import random
import bpy
import bmesh
from mathutils import Vector, Euler


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_material(name: str, rgba=(0.5, 0.5, 0.5, 1.0)):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = rgba
    return mat


def assign_material(obj, mat_name: str, rgba=(0.5, 0.5, 0.5, 1.0)):
    mat = get_or_create_material(mat_name, rgba)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat


def apply_box_uv(obj, texel_scale: float = 0.35):
    """Deterministic tri-planar box UV projection in world-meter scale so tileable PBR textures never stretch."""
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
    """Fits UV 0..1 cleanly to the front/back faces of a graphic signboard."""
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


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete", bevel=0.0, uv_scale=0.35):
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


def make_cylinder(name, radius, depth, segments=16, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", uv_scale=0.5):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=radius, radius2=radius, depth=depth)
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


def make_tapered_cylinder(name, r1, r2, depth, segments=14, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", uv_scale=0.5):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=r1, radius2=r2, depth=depth)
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


def make_gable_prism(name, width_x, depth_y, ridge_h, loc=(0, 0, 0), ridge_along_y=True, mat="Mat_RoofSlate", uv_scale=0.35):
    """Creates a clean triangular gable roof volume centered in XY, base at z=0, peak at z=ridge_h."""
    bm = bmesh.new()
    hx = width_x * 0.5
    hy = depth_y * 0.5
    if ridge_along_y:
        v0 = bm.verts.new((-hx, -hy, 0))
        v1 = bm.verts.new((hx, -hy, 0))
        v2 = bm.verts.new((hx, hy, 0))
        v3 = bm.verts.new((-hx, hy, 0))
        v4 = bm.verts.new((0, -hy, ridge_h))
        v5 = bm.verts.new((0, hy, ridge_h))
        bm.faces.new((v0, v3, v2, v1))  # bottom
        bm.faces.new((v0, v1, v4))      # front gable
        bm.faces.new((v2, v3, v5))      # back gable
        bm.faces.new((v0, v4, v5, v3))  # left slope
        bm.faces.new((v1, v2, v5, v4))  # right slope
    else:
        v0 = bm.verts.new((-hx, -hy, 0))
        v1 = bm.verts.new((hx, -hy, 0))
        v2 = bm.verts.new((hx, hy, 0))
        v3 = bm.verts.new((-hx, hy, 0))
        v4 = bm.verts.new((-hx, 0, ridge_h))
        v5 = bm.verts.new((hx, 0, ridge_h))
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


def make_faceted_blob(name, radius, loc, scale=(1.0, 1.0, 1.0), mat="Mat_Hedge", seed=1, jitter=0.18, subdiv=2):
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=radius)
    for v in bm.verts:
        n = 1.0 + rng.uniform(-jitter, jitter)
        v.co.x *= scale[0] * n
        v.co.y *= scale[1] * n
        v.co.z *= scale[2] * n
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    assign_material(obj, mat)
    apply_box_uv(obj, 0.55)
    return obj


def join_and_export(objs, filepath, mesh_name):
    """Joins objects preserving multi-material slots and exports clean Unity-compatible FBX."""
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
    # Force pivot to exact world origin (0,0,0) so multi-part assets never shift to objs[0].
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

    # Preserve smooth shading on organic hedge volumes, crisp edges on hard-surface props.
    if "Tree" in mesh_name or "Hedge" in mesh_name:
        for poly in active.data.polygons:
            poly.use_smooth = True
    else:
        for poly in active.data.polygons:
            poly.use_smooth = False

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
    print(f"[BLENDER FBX] Exported {filepath} (verts={len(active.data.vertices)}, mats={len(active.data.materials)})")
