"""
ZSE Sprint 2 — Blender 5.0 Suburban Architecture & Hero Props Generator
Generates clean-gritty stylized Central European ("Lindenstraße") architecture and props,
with proper box-projected real-world UVs, clean multi-material slots, and Unity-ready FBX export.

Run via:
  blender --background --python Tools/Blender/build_suburb_environment.py -- <output_dir>
"""

import math
import os
import random
import sys
import bpy
import bmesh
from mathutils import Matrix, Vector, Euler


# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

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


def add_window_assembly(objs, center, facing_axis="+X", w=1.45, h=1.65, boarded=False, warm_glow=False):
    """Adds a recessed architectural German window with stone sill, dark frame, mullions, and optional boards."""
    cx, cy, cz = center
    rot_z = 0.0
    if facing_axis == "+X":
        rot_z = 0.0
        nx, ny = 1.0, 0.0
    elif facing_axis == "-X":
        rot_z = math.pi
        nx, ny = -1.0, 0.0
    elif facing_axis == "+Y":
        rot_z = math.pi * 0.5
        nx, ny = 0.0, 1.0
    else:  # -Y
        rot_z = -math.pi * 0.5
        nx, ny = 0.0, -1.0

    # Local helper: offset along face normal & tangent
    def pos(depth_out, tangent, dz):
        tx, ty = -ny, nx
        return (cx + nx * depth_out + tx * tangent, cy + ny * depth_out + ty * tangent, cz + dz)

    frame_mat = "Mat_MetalDark"
    glass_mat = "Mat_WindowWarmDim" if warm_glow else "Mat_WindowDark"

    # Outer surround frame (top, bottom, left, right)
    ft = 0.11
    fd = 0.18
    objs.append(make_box("Win_Glass", (0.06, w - ft * 1.4, h - ft * 1.4), pos(0.02, 0, 0), (0, 0, rot_z), glass_mat))
    objs.append(make_box("Win_FrameTop", (fd, w + 0.08, ft), pos(0.06, 0, h * 0.5), (0, 0, rot_z), frame_mat))
    objs.append(make_box("Win_FrameBot", (fd, w + 0.08, ft), pos(0.06, 0, -h * 0.5), (0, 0, rot_z), frame_mat))
    objs.append(make_box("Win_FrameL", (fd, ft, h), pos(0.06, -w * 0.5, 0), (0, 0, rot_z), frame_mat))
    objs.append(make_box("Win_FrameR", (fd, ft, h), pos(0.06, w * 0.5, 0), (0, 0, rot_z), frame_mat))
    # Cross mullions
    objs.append(make_box("Win_MullionV", (0.08, 0.06, h - ft), pos(0.07, 0, 0), (0, 0, rot_z), frame_mat))
    objs.append(make_box("Win_MullionH", (0.08, w - ft, 0.06), pos(0.07, 0, h * 0.12), (0, 0, rot_z), frame_mat))
    # Stone sill & lintel
    objs.append(make_box("Win_Sill", (0.28, w + 0.24, 0.12), pos(0.10, 0, -h * 0.5 - 0.08), (0, 0, rot_z), "Mat_Concrete", bevel=0.02))
    objs.append(make_box("Win_Lintel", (0.20, w + 0.26, 0.16), pos(0.07, 0, h * 0.5 + 0.10), (0, 0, rot_z), "Mat_Concrete", bevel=0.02))

    if boarded:
        # Three slightly crooked quarantine timber planks
        for idx, (dz, tilt) in enumerate([(-0.42, 0.06), (0.02, -0.05), (0.44, 0.04)]):
            plank = make_box(f"Win_Board_{idx}", (0.06, w + 0.36, 0.22), pos(0.16, 0.03 * (idx - 1), dz), (tilt, 0, rot_z), "Mat_WoodWeathered", bevel=0.01)
            objs.append(plank)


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
    # CRITICAL: Force pivot to exact world origin (0,0,0) so multi-part assets never shift to objs[0]!
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

    # Preserve smooth shading on organic canopy meshes, crisp edges on buildings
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


# ---------------------------------------------------------------------------
# 1. Building: German Clinker Rowhouse West (12 x 14 m footprint)
# ---------------------------------------------------------------------------

def build_rowhouse_west(out_dir):
    clear_scene()
    objs = []
    # Blender coords: X = Unity X, Y = Unity Z, Z = Unity Y (up).
    # Keep footprint strictly inside 12.0(X) x 14.0(Y) so NavMesh clearances match!
    w, d, h = 11.4, 13.4, 6.2

    # Concrete plinth (Sockel)
    objs.append(make_box("Plinth", (w + 0.24, d + 0.24, 0.72), (0, 0, 0.36), mat="Mat_Concrete", bevel=0.03))
    # Main clinker brick body
    objs.append(make_box("MainBody", (w, d, h - 0.65), (0, 0, 0.65 + (h - 0.65) * 0.5), mat="Mat_ClinkerBrick", uv_scale=0.38))
    # Horizontal plaster stringcourse belt & cornice
    objs.append(make_box("StringCourse", (w + 0.26, d + 0.26, 0.22), (0, 0, 3.35), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("Cornice", (w + 0.36, d + 0.36, 0.26), (0, 0, h - 0.05), mat="Mat_Concrete", bevel=0.02))

    # Corner brick pilasters + center rowhouse divider pilaster
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(make_box("Pilaster", (0.45, 0.45, h - 0.2), (sx * (w * 0.5 - 0.1), sy * (d * 0.5 - 0.1), h * 0.5), mat="Mat_ClinkerBrick"))
    objs.append(make_box("DividerPilaster", (w + 0.24, 0.36, h - 0.2), (0, 0, h * 0.5), mat="Mat_Concrete"))

    # Gable walls (plaster upper triangles) + overhanging pitched slate roof
    ridge_h = 3.1
    objs.append(make_gable_prism("GableCore", w - 0.06, d - 0.06, ridge_h - 0.12, (0, 0, h), ridge_along_y=True, mat="Mat_Plaster"))

    # Roof slopes (thick tiled slabs with generous German eaves overhang)
    slope_len = math.hypot(w * 0.5 + 0.65, ridge_h + 0.2)
    slope_angle = math.atan2(ridge_h, w * 0.5)
    for sx in (-1, 1):
        mid_x = sx * (w * 0.25 + 0.15)
        mid_z = h + ridge_h * 0.5 - 0.08
        objs.append(make_box(
            f"RoofSlope_{sx}",
            (slope_len, d + 0.85, 0.24),
            (mid_x, 0, mid_z),
            (0, sx * slope_angle, 0),
            mat="Mat_RoofSlate",
            bevel=0.02,
            uv_scale=0.45,
        ))
    # Roof ridge cap & brick chimney
    objs.append(make_box("RidgeCap", (0.36, d + 0.90, 0.24), (0, 0, h + ridge_h + 0.05), mat="Mat_RoofSlate", bevel=0.03))
    objs.append(make_box("Chimney", (0.95, 0.95, 2.4), (-1.8, -3.2, h + ridge_h + 0.2), mat="Mat_ClinkerBrick", bevel=0.02))
    objs.append(make_box("ChimneyCap", (1.15, 1.15, 0.16), (-1.8, -3.2, h + ridge_h + 1.44), mat="Mat_Concrete", bevel=0.02))

    # Two street-facing roof dormers (+X side)
    for dy in (-3.2, 3.2):
        objs.append(make_box("DormerBody", (1.8, 2.0, 1.5), (w * 0.28, dy, h + 1.15), mat="Mat_Plaster"))
        objs.append(make_box("DormerRoof", (2.15, 2.35, 0.18), (w * 0.28 + 0.08, dy, h + 1.98), (0, 0.22, 0), mat="Mat_RoofSlate"))
        add_window_assembly(objs, (w * 0.28 + 0.90, dy, h + 1.15), "+X", w=1.15, h=1.05, warm_glow=(dy < 0))

    # Rain gutters & downspouts on street side (+X)
    objs.append(make_cylinder("Gutter_East", 0.09, d + 0.80, 10, (w * 0.5 + 0.58, 0, h - 0.18), (math.pi * 0.5, 0, 0), "Mat_MetalDark"))
    for dy in (-d * 0.5 + 0.25, d * 0.5 - 0.25):
        objs.append(make_cylinder("Downspout", 0.06, h - 0.3, 10, (w * 0.5 + 0.14, dy, h * 0.5 - 0.1), (0, 0, 0), "Mat_MetalDark"))

    # Street-facing windows (+X) — ground floor & upper floor
    face_x = w * 0.5
    add_window_assembly(objs, (face_x, -4.4, 2.0), "+X", boarded=True)
    add_window_assembly(objs, (face_x, -1.6, 2.0), "+X", boarded=False)
    add_window_assembly(objs, (face_x, 4.4, 2.0), "+X", boarded=True)
    for dy, glow in [(-4.4, False), (-1.6, True), (1.6, False), (4.4, False)]:
        add_window_assembly(objs, (face_x, dy, 4.75), "+X", warm_glow=glow)

    # Front door & concrete entrance stoop at (+X, y=+1.6)
    objs.append(make_box("DoorFrame", (0.24, 1.45, 2.35), (face_x + 0.02, 1.6, 1.65), mat="Mat_Concrete"))
    objs.append(make_box("FrontDoor", (0.12, 1.15, 2.15), (face_x - 0.02, 1.6, 1.60), mat="Mat_WoodWeathered", bevel=0.01))
    objs.append(make_box("DoorCanopy", (1.15, 1.85, 0.12), (face_x + 0.52, 1.6, 2.95), (0, 0.12, 0), mat="Mat_MetalDark"))
    objs.append(make_box("StoopStep1", (0.70, 1.75, 0.38), (face_x + 0.35, 1.6, 0.19), mat="Mat_Concrete", bevel=0.02))

    # Side gable windows (+Y and -Y)
    for sy, ax in [(-d * 0.5, "-Y"), (d * 0.5, "+Y")]:
        add_window_assembly(objs, (-2.2, sy, 2.0), ax, boarded=True)
        add_window_assembly(objs, (2.2, sy, 4.75), ax)
        add_window_assembly(objs, (-2.2, sy, 4.75), ax)

    join_and_export(objs, os.path.join(out_dir, "Env_Rowhouse_West.fbx"), "Env_Rowhouse_West")


# ---------------------------------------------------------------------------
# 2. Building: Linden-Apotheke East Landmark (12 x 12 m footprint)
# ---------------------------------------------------------------------------

def build_pharmacy_east(out_dir):
    clear_scene()
    objs = []
    w, d, h = 11.4, 11.4, 5.8

    # Base plinth & clinker ground-story commercial facade
    objs.append(make_box("Plinth", (w + 0.2, d + 0.2, 0.45), (0, 0, 0.225), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("GroundStory", (w, d, 3.15), (0, 0, 0.45 + 1.575), mat="Mat_ClinkerBrick", uv_scale=0.38))
    # Upper story weathered plaster
    objs.append(make_box("UpperStory", (w - 0.08, d - 0.08, 2.25), (0, 0, 3.6 + 1.125), mat="Mat_Plaster", uv_scale=0.32))
    # Flat roof parapet & coping
    objs.append(make_box("ParapetN", (w + 0.12, 0.38, 0.65), (0, d * 0.5 - 0.12, h + 0.32), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("ParapetS", (w + 0.12, 0.38, 0.65), (0, -d * 0.5 + 0.12, h + 0.32), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("ParapetE", (0.38, d + 0.12, 0.65), (w * 0.5 - 0.12, 0, h + 0.32), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("ParapetW", (0.38, d + 0.12, 0.65), (-w * 0.5 + 0.12, 0, h + 0.32), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("RoofDeck", (w - 0.5, d - 0.5, 0.25), (0, 0, h - 0.12), mat="Mat_RoofSlate"))

    # Rooftop HVAC unit & ventilation duct
    objs.append(make_box("HvacBase", (2.2, 1.6, 1.15), (1.8, -1.6, h + 0.58), mat="Mat_MetalDark", bevel=0.04))
    objs.append(make_cylinder("HvacFan", 0.55, 0.22, 14, (1.8, -1.6, h + 1.20), mat="Mat_MetalDark"))
    objs.append(make_box("HvacDuct", (1.6, 0.55, 0.55), (0.1, -1.6, h + 0.38), mat="Mat_MetalDark"))

    # Street-facing storefront (-X faces main street!)
    face_x = -w * 0.5
    # Projecting concrete canopy band above shopfront
    objs.append(make_box("ShopCanopy", (1.35, d - 0.6, 0.32), (face_x - 0.55, 0, 3.45), mat="Mat_Concrete", bevel=0.03))

    # HERO SIGNBOARD: Nano Banana LINDEN-APOTHEKE fascia box mounted on canopy front!
    sign_frame = make_box("ApothekeSignBacking", (0.22, 5.4, 1.35), (face_x - 1.12, 0.0, 3.92), mat="Mat_MetalDark", bevel=0.02)
    objs.append(sign_frame)
    sign_face = make_box("ApothekeSignFace", (0.04, 5.2, 1.18), (face_x - 1.24, 0.0, 3.92), mat="Mat_SignApotheke")
    apply_planar_uv_face_fit(sign_face)
    objs.append(sign_face)

    # Iconic perpendicular German Pharmacy Red Cross light-box sticking out over sidewalk (-X, north corner)
    objs.append(make_box("CrossBracket", (0.65, 0.12, 0.14), (face_x - 0.32, 4.4, 4.2), mat="Mat_MetalDark"))
    objs.append(make_box("CrossHousing", (1.05, 0.24, 1.05), (face_x - 1.05, 4.4, 4.2), mat="Mat_MetalDark", bevel=0.03))
    objs.append(make_box("RedCrossV", (0.28, 0.28, 0.78), (face_x - 1.05, 4.4, 4.2), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("RedCrossH", (0.78, 0.28, 0.28), (face_x - 1.05, 4.4, 4.2), mat="Mat_EmissiveRedCross"))

    # Storefront display windows + half-drawn metal security shutters
    for dy in (-3.1, 3.1):
        objs.append(make_box("ShopGlass", (0.08, 3.2, 2.3), (face_x - 0.02, dy, 1.85), mat="Mat_WindowDark"))
        objs.append(make_box("ShopFrameT", (0.22, 3.4, 0.14), (face_x - 0.06, dy, 3.02), mat="Mat_MetalDark"))
        objs.append(make_box("ShopFrameB", (0.22, 3.4, 0.14), (face_x - 0.06, dy, 0.68), mat="Mat_Concrete"))
        # Half-drawn shutter slats
        for s in range(5):
            objs.append(make_box(f"Shutter_{s}", (0.10, 3.25, 0.16), (face_x - 0.10, dy, 2.86 - s * 0.21), mat="Mat_MetalDark"))
    # Central pharmacy double glass door (boarded diagonally)
    objs.append(make_box("EntryGlass", (0.08, 2.0, 2.55), (face_x + 0.12, 0, 1.72), mat="Mat_WindowWarmDim"))
    objs.append(make_box("EntryMullion", (0.14, 0.10, 2.55), (face_x + 0.06, 0, 1.72), mat="Mat_MetalDark"))
    objs.append(make_box("EntryBoard", (0.07, 2.35, 0.22), (face_x - 0.06, 0, 1.45), (0.18, 0, 0), mat="Mat_WoodWeathered"))

    # Upper clinic windows (-X, +Y, -Y)
    for dy in (-3.6, 0.0, 3.6):
        add_window_assembly(objs, (face_x, dy, 4.82), "-X", w=1.7, h=1.25, warm_glow=(dy == 0.0))
    for dx in (-2.5, 2.5):
        add_window_assembly(objs, (dx, d * 0.5, 4.82), "+Y", w=1.5, h=1.25)
        add_window_assembly(objs, (dx, -d * 0.5, 4.82), "-Y", w=1.5, h=1.25)

    # Quarantine Notice Board on north corner (facing Antidote loot side +Y!)
    qsign = make_box("PharmacyQuarantineSign", (2.2, 0.08, 1.1), (-2.2, d * 0.5 + 0.08, 2.2), mat="Mat_SignQuarantine")
    apply_planar_uv_face_fit(qsign)
    objs.append(qsign)

    join_and_export(objs, os.path.join(out_dir, "Env_Pharmacy_East.fbx"), "Env_Pharmacy_East")


# ---------------------------------------------------------------------------
# 3. Building: Suburban Workshop / Double Garage NW (10 x 9 m footprint)
# ---------------------------------------------------------------------------

def build_garage_nw(out_dir):
    clear_scene()
    objs = []
    w, d, h = 9.5, 8.5, 4.1

    objs.append(make_box("Plinth", (w + 0.2, d + 0.2, 0.35), (0, 0, 0.175), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("MainWalls", (w, d, h - 0.3), (0, 0, 0.3 + (h - 0.3) * 0.5), mat="Mat_Plaster", uv_scale=0.35))
    # Slightly pitched pent roof with metal fascia
    objs.append(make_box("RoofSlab", (w + 0.55, d + 0.55, 0.28), (0, 0, h + 0.16), (0, 0.07, 0), mat="Mat_RoofSlate", bevel=0.02))
    objs.append(make_box("FasciaFront", (0.14, d + 0.58, 0.34), (w * 0.5 + 0.25, 0, h - 0.14), mat="Mat_MetalDark"))

    # Twin corrugated steel garage doors facing +X (toward street)
    face_x = w * 0.5
    for idx, dy in enumerate((-2.15, 2.15)):
        objs.append(make_box("BayFrameT", (0.28, 3.4, 0.24), (face_x + 0.04, dy, 3.05), mat="Mat_Concrete"))
        objs.append(make_box("BayFrameL", (0.28, 0.22, 3.05), (face_x + 0.04, dy - 1.65, 1.52), mat="Mat_Concrete"))
        objs.append(make_box("BayFrameR", (0.28, 0.22, 3.05), (face_x + 0.04, dy + 1.65, 1.52), mat="Mat_Concrete"))
        # Ribbed door slats (second door slightly lifted/damaged for storytelling)
        slats = 10 if idx == 0 else 8
        z_base = 0.22 if idx == 0 else 0.72
        for s in range(slats):
            objs.append(make_box(f"GarageSlat_{idx}_{s}", (0.10, 3.15, 0.22), (face_x + 0.02, dy, z_base + s * 0.27), mat="Mat_MetalDark"))
        if idx == 1:
            # Dark shadow recess under half-open door
            objs.append(make_box("GarageDarkGap", (0.14, 3.10, 0.68), (face_x - 0.06, dy, 0.34), mat="Mat_WindowDark"))

    # Side service door & small frosted workshop window (-Y side)
    objs.append(make_box("SideDoor", (1.15, 0.14, 2.2), (1.8, -d * 0.5 - 0.02, 1.25), mat="Mat_MetalDark"))
    add_window_assembly(objs, (-1.8, -d * 0.5, 2.4), "-Y", w=1.8, h=0.95)

    # Rooftop chimney vent pipe + quarantine stencil sign
    objs.append(make_cylinder("VentPipe", 0.14, 1.4, 10, (-2.6, 2.2, h + 0.9), mat="Mat_MetalDark"))
    qsign = make_box("GarageSign", (0.06, 2.0, 1.0), (face_x + 0.12, 0.0, 3.52), mat="Mat_SignQuarantine")
    apply_planar_uv_face_fit(qsign)
    objs.append(qsign)

    join_and_export(objs, os.path.join(out_dir, "Env_Garage_NW.fbx"), "Env_Garage_NW")


# ---------------------------------------------------------------------------
# 4. Building: Suburban Family House SE (11 x 10 m footprint)
# ---------------------------------------------------------------------------

def build_house_se(out_dir):
    clear_scene()
    objs = []
    w, d, h = 10.4, 9.4, 5.4

    objs.append(make_box("Plinth", (w + 0.24, d + 0.24, 0.58), (0, 0, 0.29), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("LowerBrick", (w, d, 2.6), (0, 0, 0.58 + 1.3), mat="Mat_ClinkerBrick", uv_scale=0.38))
    objs.append(make_box("UpperPlaster", (w - 0.08, d - 0.08, 2.3), (0, 0, 3.18 + 1.15), mat="Mat_Plaster", uv_scale=0.34))
    objs.append(make_box("Belt", (w + 0.22, d + 0.22, 0.18), (0, 0, 3.18), mat="Mat_Concrete", bevel=0.02))

    # Gable roof (ridge along X)
    ridge_h = 2.85
    objs.append(make_gable_prism("Gable", w - 0.1, d - 0.1, ridge_h - 0.1, (0, 0, h), ridge_along_y=False, mat="Mat_Plaster"))
    slope_len = math.hypot(d * 0.5 + 0.65, ridge_h + 0.18)
    slope_angle = math.atan2(ridge_h, d * 0.5)
    for sy in (-1, 1):
        objs.append(make_box(
            f"RoofSlope_{sy}",
            (w + 0.85, slope_len, 0.22),
            (0, sy * (d * 0.25 + 0.14), h + ridge_h * 0.5 - 0.08),
            (-sy * slope_angle, 0, 0),
            mat="Mat_RoofSlate",
            bevel=0.02,
            uv_scale=0.45,
        ))
    objs.append(make_box("RidgeCap", (w + 0.90, 0.34, 0.22), (0, 0, h + ridge_h + 0.04), mat="Mat_RoofSlate", bevel=0.02))
    objs.append(make_box("Chimney", (0.85, 0.85, 2.2), (2.2, 1.5, h + ridge_h + 0.1), mat="Mat_ClinkerBrick"))

    # Windows facing street (-X) and north (+Y)
    add_window_assembly(objs, (-w * 0.5, -2.4, 1.9), "-X", boarded=True)
    add_window_assembly(objs, (-w * 0.5, 2.4, 1.9), "-X")
    add_window_assembly(objs, (-w * 0.5, -2.4, 4.35), "-X")
    add_window_assembly(objs, (-w * 0.5, 2.4, 4.35), "-X", warm_glow=True)

    add_window_assembly(objs, (-2.6, d * 0.5, 1.9), "+Y")
    add_window_assembly(objs, (2.6, d * 0.5, 1.9), "+Y", boarded=True)
    add_window_assembly(objs, (0.0, d * 0.5, 4.35), "+Y", w=2.0, h=1.35)

    # Porch overhang & wooden front door (-X center)
    objs.append(make_box("Door", (0.14, 1.15, 2.15), (-w * 0.5 - 0.02, 0.0, 1.65), mat="Mat_WoodWeathered"))
    objs.append(make_box("PorchRoof", (1.25, 2.2, 0.16), (-w * 0.5 - 0.58, 0.0, 2.92), (0, -0.14, 0), mat="Mat_RoofSlate"))
    for py in (-0.95, 0.95):
        objs.append(make_box("PorchPost", (0.14, 0.14, 2.85), (-w * 0.5 - 1.05, py, 1.45), mat="Mat_WoodWeathered"))

    join_and_export(objs, os.path.join(out_dir, "Env_House_SE.fbx"), "Env_House_SE")


# ---------------------------------------------------------------------------
# 5. Hero Prop: Abandoned European Hatchback Car
# ---------------------------------------------------------------------------

def build_abandoned_car(out_dir):
    clear_scene()
    objs = []
    # Oriented along X (length 4.2m), width Y (1.82m), resting on Z=0
    # Lower chassis
    objs.append(make_box("ChassisBase", (4.05, 1.76, 0.54), (0, 0, 0.58), mat="Mat_CarBody", bevel=0.09, uv_scale=0.6))
    # Hood & front nose (sloped slightly)
    objs.append(make_box("Hood", (1.35, 1.68, 0.24), (1.32, 0, 0.90), (0, 0.11, 0), mat="Mat_CarBody", bevel=0.06, uv_scale=0.6))
    # Cabin upper body
    objs.append(make_box("CabinRoof", (1.95, 1.54, 0.56), (-0.28, 0, 1.18), mat="Mat_CarBody", bevel=0.10, uv_scale=0.6))
    # Windshield (angled) & rear glass (clean dark automotive glass — zero house-blind stripes, BUG-026)
    objs.append(make_box("Windshield", (0.10, 1.42, 0.62), (0.72, 0, 1.12), (0, -0.58, 0), mat="Mat_VehicleGlass_Dark", bevel=0.02))
    objs.append(make_box("RearWindow", (0.10, 1.38, 0.56), (-1.36, 0, 1.14), (0, 0.42, 0), mat="Mat_VehicleGlass_Dark", bevel=0.02))
    # Side windows
    for sy in (-1, 1):
        objs.append(make_box("SideGlass", (1.72, 0.08, 0.44), (-0.28, sy * 0.76, 1.16), mat="Mat_VehicleGlass_Dark"))
        objs.append(make_box("Mirror", (0.16, 0.18, 0.12), (0.68, sy * 0.92, 0.96), mat="Mat_MetalDark", bevel=0.02))

    # Front & Rear Bumpers + Grille + Headlights/Taillights
    objs.append(make_box("BumperF", (0.28, 1.80, 0.28), (2.02, 0, 0.44), mat="Mat_MetalDark", bevel=0.05))
    objs.append(make_box("BumperR", (0.28, 1.80, 0.30), (-2.00, 0, 0.46), mat="Mat_MetalDark", bevel=0.05))
    objs.append(make_box("Grille", (0.08, 0.92, 0.24), (2.04, 0, 0.72), mat="Mat_MetalDark"))
    for sy in (-0.64, 0.64):
        objs.append(make_box("Headlight", (0.10, 0.34, 0.18), (2.03, sy, 0.74), mat="Mat_LampEmissive", bevel=0.02))
        objs.append(make_box("Taillight", (0.10, 0.32, 0.18), (-2.02, sy, 0.78), mat="Mat_EmissiveRedCross", bevel=0.02))

    # Roof rack rails
    for sy in (-0.58, 0.58):
        objs.append(make_box("RoofRail", (1.65, 0.06, 0.07), (-0.28, sy, 1.48), mat="Mat_MetalDark"))

    # 4 Wheels (tires + alloy hubs)
    for sx in (-1.28, 1.28):
        for sy in (-0.84, 0.84):
            objs.append(make_cylinder("Tire", 0.34, 0.24, 16, (sx, sy, 0.34), (math.pi * 0.5, 0, 0), "Mat_RubberDark"))
            objs.append(make_cylinder("Hub", 0.19, 0.26, 12, (sx, sy, 0.34), (math.pi * 0.5, 0, 0), "Mat_MetalDark"))

    join_and_export(objs, os.path.join(out_dir, "Prop_AbandonedCar.fbx"), "Prop_AbandonedCar")


# ---------------------------------------------------------------------------
# 6. Hero Prop: Quarantine Jersey Barrier
# ---------------------------------------------------------------------------

def build_jersey_barrier(out_dir):
    clear_scene()
    objs = []
    # Trapezoidal New Jersey profile extruded along X (length 2.2m)
    bm = bmesh.new()
    hx = 1.10
    profile = [
        (-0.34, 0.0), (0.34, 0.0),
        (0.34, 0.16), (0.19, 0.36),
        (0.13, 0.94), (-0.13, 0.94),
        (-0.19, 0.36), (-0.34, 0.16),
    ]
    v_back = [bm.verts.new((-hx, py, pz)) for py, pz in profile]
    v_front = [bm.verts.new((hx, py, pz)) for py, pz in profile]
    bm.faces.new(list(reversed(v_back)))
    bm.faces.new(v_front)
    n = len(profile)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((v_back[i], v_back[j], v_front[j], v_front[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.025, segments=2, affect='EDGES', clamp_overlap=True)
    mesh = bpy.data.meshes.new("JerseyBody")
    bm.to_mesh(mesh)
    bm.free()
    body = bpy.data.objects.new("JerseyBody", mesh)
    bpy.context.collection.objects.link(body)
    assign_material(body, "Mat_Concrete")
    apply_box_uv(body, 0.6)
    objs.append(body)

    # Quarantine amber hazard stripe cap
    objs.append(make_box("HazardBand", (2.14, 0.28, 0.16), (0, 0, 0.84), mat="Mat_QuarantineYellow", bevel=0.01))
    join_and_export(objs, os.path.join(out_dir, "Prop_JerseyBarrier.fbx"), "Prop_JerseyBarrier")


# ---------------------------------------------------------------------------
# 7. Hero Prop: German Suburban Street Lamp
# ---------------------------------------------------------------------------

def build_street_lamp(out_dir):
    clear_scene()
    objs = []
    objs.append(make_tapered_cylinder("PoleBase", 0.18, 0.13, 0.75, 10, (0, 0, 0.375), mat="Mat_Concrete"))
    objs.append(make_tapered_cylinder("PoleShaft", 0.095, 0.062, 4.95, 10, (0, 0, 0.75 + 2.475), mat="Mat_MetalDark"))
    # Angled swan-neck arm extending along +X
    objs.append(make_tapered_cylinder("ArmLower", 0.058, 0.048, 0.95, 10, (0.34, 0, 5.88), (0, 0.85, 0), mat="Mat_MetalDark"))
    objs.append(make_tapered_cylinder("ArmUpper", 0.048, 0.042, 0.90, 10, (1.06, 0, 6.18), (0, 1.48, 0), mat="Mat_MetalDark"))
    # Lamp hood & emissive glass diffuser
    objs.append(make_box("LampHood", (0.72, 0.34, 0.16), (1.58, 0, 6.24), (0, 0.08, 0), mat="Mat_MetalDark", bevel=0.03))
    objs.append(make_box("LampBulb", (0.58, 0.24, 0.10), (1.58, 0, 6.14), (0, 0.08, 0), mat="Mat_LampEmissive", bevel=0.02))
    join_and_export(objs, os.path.join(out_dir, "Prop_StreetLamp.fbx"), "Prop_StreetLamp")


# ---------------------------------------------------------------------------
# 8. Hero Prop: Stylized Late-Autumn Suburban Trees (2 Variants)
# ---------------------------------------------------------------------------

def make_organic_cluster(name, radius, loc, seed, mat):
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=3, radius=radius)
    for v in bm.verts:
        n = 0.84 + 0.28 * rng.random()
        v.co.x *= n * 1.15
        v.co.y *= n * 1.15
        v.co.z *= n * 0.78
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    assign_material(obj, mat)
    apply_box_uv(obj, 0.65)
    return obj


def build_autumn_tree(out_dir, variant_name, seed, canopy_mat_a, canopy_mat_b, height=7.2):
    clear_scene()
    objs = []
    rng = random.Random(seed)
    # Tapered trunk with gentle organic tilt
    objs.append(make_tapered_cylinder("TrunkRoot", 0.42, 0.26, 1.2, 8, (0, 0, 0.6), (0.03, -0.02, 0), "Mat_WoodWeathered"))
    objs.append(make_tapered_cylinder("TrunkMid", 0.26, 0.16, height * 0.45, 8, (0.06, -0.04, 1.1 + height * 0.22), (-0.04, 0.05, 0), "Mat_WoodWeathered"))

    # 4 sturdy primary branches
    branch_top_z = 1.1 + height * 0.40
    for i in range(4):
        ang = (i / 4.0) * math.tau + rng.uniform(-0.25, 0.25)
        bx = math.cos(ang) * 0.95
        by = math.sin(ang) * 0.95
        objs.append(make_tapered_cylinder(
            f"Branch_{i}", 0.13, 0.06, 2.2, 7,
            (bx * 0.55, by * 0.55, branch_top_z + 0.75),
            (-math.sin(ang) * 0.55, math.cos(ang) * 0.55, 0),
            "Mat_WoodWeathered",
        ))
        mat = canopy_mat_a if i % 2 == 0 else canopy_mat_b
        objs.append(make_organic_cluster(f"Foliage_{i}", rng.uniform(1.35, 1.75), (bx * 1.18, by * 1.18, branch_top_z + rng.uniform(1.35, 2.05)), seed + i * 17, mat))

    # Crown cluster
    objs.append(make_organic_cluster("Foliage_Crown", 1.85, (0.0, 0.0, branch_top_z + 2.55), seed + 99, canopy_mat_a))
    objs.append(make_organic_cluster("Foliage_Crown2", 1.35, (0.6, -0.5, branch_top_z + 2.15), seed + 131, canopy_mat_b))

    join_and_export(objs, os.path.join(out_dir, f"{variant_name}.fbx"), variant_name)


# ---------------------------------------------------------------------------
# 9. Hero Prop: Overgrown Vorstadt Hedge Segment (6.0m x 1.85m x 1.4m)
# ---------------------------------------------------------------------------

def build_hedge_segment(out_dir):
    clear_scene()
    objs = []
    # Stone curb base
    objs.append(make_box("CurbBase", (6.0, 1.45, 0.24), (0, 0, 0.12), mat="Mat_Concrete", bevel=0.02))
    # Organic layered hedge volumes with subtle sculpted bumps
    rng = random.Random(42)
    for i in range(6):
        cx = -2.5 + i * 1.0
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.subdivide_edges(bm, edges=bm.edges, cuts=2, use_grid_fill=True)
        for v in bm.verts:
            v.co.x *= 1.18
            v.co.y *= 1.32
            v.co.z *= 1.62
            if v.co.z > -0.4:
                v.co.x += rng.uniform(-0.08, 0.08)
                v.co.y += rng.uniform(-0.10, 0.10)
                v.co.z += rng.uniform(-0.09, 0.12)
        mesh = bpy.data.meshes.new(f"HedgeChunk_{i}")
        bm.to_mesh(mesh)
        bm.free()
        obj = bpy.data.objects.new(f"HedgeChunk_{i}", mesh)
        bpy.context.collection.objects.link(obj)
        obj.location = Vector((cx, 0, 1.02))
        assign_material(obj, "Mat_Hedge")
        apply_box_uv(obj, 0.75)
        objs.append(obj)
    # Wooden fence posts poking through hedge
    for px in (-2.9, 0.0, 2.9):
        objs.append(make_box("FencePost", (0.12, 0.12, 1.75), (px, -0.68, 0.88), mat="Mat_WoodWeathered"))
    objs.append(make_box("FenceRail", (5.9, 0.05, 0.10), (0, -0.68, 1.28), mat="Mat_WoodWeathered"))

    join_and_export(objs, os.path.join(out_dir, "Prop_HedgeWall.fbx"), "Prop_HedgeWall")


# ---------------------------------------------------------------------------
# 10. Hero Props: 3 Distinct Loot Containers
# ---------------------------------------------------------------------------

def build_loot_containers(out_dir):
    # A) Supply / Military Provision Crate
    clear_scene()
    objs = []
    objs.append(make_box("CrateBody", (0.96, 0.66, 0.56), (0, 0, 0.28), mat="Mat_WoodWeathered", bevel=0.02, uv_scale=0.9))
    objs.append(make_box("CrateLid", (1.02, 0.72, 0.12), (0, 0, 0.60), mat="Mat_WoodWeathered", bevel=0.02, uv_scale=0.9))
    for sx in (-0.42, 0.42):
        objs.append(make_box("Strap", (0.08, 0.75, 0.68), (sx, 0, 0.34), mat="Mat_MetalDark"))
    objs.append(make_box("Latch", (0.16, 0.08, 0.14), (0, -0.37, 0.54), mat="Mat_QuarantineYellow"))
    join_and_export(objs, os.path.join(out_dir, "Prop_LootCrate_Supply.fbx"), "Prop_LootCrate_Supply")

    # B) Medical / Antidote Case (readable Pharmacy Red Cross!)
    clear_scene()
    objs = []
    objs.append(make_box("MedBody", (0.86, 0.58, 0.54), (0, 0, 0.27), mat="Mat_Plaster", bevel=0.04, uv_scale=0.9))
    objs.append(make_box("MedLid", (0.90, 0.62, 0.12), (0, 0, 0.58), mat="Mat_Plaster", bevel=0.03, uv_scale=0.9))
    # Red cross on top & both long sides
    objs.append(make_box("CrossTopV", (0.12, 0.36, 0.03), (0, 0, 0.65), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("CrossTopH", (0.36, 0.12, 0.03), (0, 0, 0.65), mat="Mat_EmissiveRedCross"))
    for sy in (-0.30, 0.30):
        objs.append(make_box("CrossSideV", (0.10, 0.03, 0.30), (0, sy, 0.30), mat="Mat_EmissiveRedCross"))
        objs.append(make_box("CrossSideH", (0.30, 0.03, 0.10), (0, sy, 0.30), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("Handle", (0.28, 0.08, 0.08), (0, 0, 0.69), mat="Mat_MetalDark"))
    join_and_export(objs, os.path.join(out_dir, "Prop_LootCrate_Med.fbx"), "Prop_LootCrate_Med")

    # C) Tactical Ammo / Electronics Pelican Case
    clear_scene()
    objs = []
    objs.append(make_box("CaseBody", (0.94, 0.62, 0.46), (0, 0, 0.23), mat="Mat_MetalDark", bevel=0.04, uv_scale=0.9))
    objs.append(make_box("CaseLid", (0.96, 0.64, 0.14), (0, 0, 0.51), mat="Mat_MetalDark", bevel=0.04, uv_scale=0.9))
    for sx in (-0.30, 0.0, 0.30):
        objs.append(make_box("Rib", (0.08, 0.66, 0.58), (sx, 0, 0.30), mat="Mat_MetalDark"))
    for sx in (-0.28, 0.28):
        objs.append(make_box("YellowClasp", (0.10, 0.06, 0.16), (sx, -0.33, 0.45), mat="Mat_QuarantineYellow"))
    objs.append(make_box("StripeTop", (0.86, 0.14, 0.03), (0, 0, 0.59), mat="Mat_QuarantineYellow"))
    join_and_export(objs, os.path.join(out_dir, "Prop_LootCrate_Tech.fbx"), "Prop_LootCrate_Tech")


# ---------------------------------------------------------------------------
# 11. Hero Extraction Landmarks (Quiet Edge Gate & Loud Siren Mast)
# ---------------------------------------------------------------------------

def build_exfil_landmarks(out_dir):
    # A) Quiet North Evacuation Gate & Amber Signal Beacon
    clear_scene()
    objs = []
    # Low beveled concrete evac pad (keep thin <= 0.06m so walking on it is completely flat)
    objs.append(make_box("EvacPad", (5.4, 5.4, 0.06), (0, 0, 0.03), mat="Mat_Concrete", bevel=0.01))
    for sx in (-2.55, 2.55):
        objs.append(make_box("PadStripeX", (0.18, 5.2, 0.07), (sx, 0, 0.035), mat="Mat_QuarantineYellow"))
    for sy in (-2.55, 2.55):
        objs.append(make_box("PadStripeY", (5.2, 0.18, 0.07), (0, sy, 0.035), mat="Mat_QuarantineYellow"))

    # Twin steel gantry pillars on north side (+Y) framing the escape gate
    for sx in (-2.5, 2.5):
        objs.append(make_box("PillarBase", (0.72, 0.72, 0.65), (sx, 2.6, 0.325), mat="Mat_Concrete", bevel=0.03))
        objs.append(make_box("PillarSteel", (0.28, 0.28, 4.0), (sx, 2.6, 2.3), mat="Mat_MetalDark"))
        objs.append(make_box("AmberLamp", (0.34, 0.34, 0.38), (sx, 2.6, 4.45), mat="Mat_AmberEmissive", bevel=0.04))
    # Overhead gantry beam + quarantine sign
    objs.append(make_box("GantryBeam", (5.5, 0.32, 0.36), (0, 2.6, 4.10), mat="Mat_MetalDark"))
    qsign = make_box("ExfilSign", (3.2, 0.12, 1.35), (0, 2.40, 3.65), mat="Mat_SignQuarantine")
    apply_planar_uv_face_fit(qsign)
    objs.append(qsign)
    join_and_export(objs, os.path.join(out_dir, "Prop_Exfil_QuietGate.fbx"), "Prop_Exfil_QuietGate")

    # B) Loud Central Alarm Relay & Emergency Siren Mast
    clear_scene()
    objs = []
    objs.append(make_box("LoudPad", (4.6, 4.6, 0.06), (0, 0, 0.03), mat="Mat_Concrete", bevel=0.01))
    for sx in (-2.2, 2.2):
        objs.append(make_box("RedStripeX", (0.18, 4.4, 0.07), (sx, 0, 0.035), mat="Mat_EmissiveRedCross"))
    # Generator box offset to side (+X) so player can stand right in center!
    objs.append(make_box("GenBase", (1.25, 0.95, 0.92), (1.75, 0.0, 0.46), mat="Mat_MetalDark", bevel=0.03))
    objs.append(make_box("GenStripe", (1.28, 0.98, 0.16), (1.75, 0.0, 0.74), mat="Mat_QuarantineYellow"))
    # Tall Siren Mast (6.4m)
    objs.append(make_tapered_cylinder("MastPole", 0.14, 0.075, 6.0, 10, (1.75, 0.0, 3.45), mat="Mat_MetalDark"))
    # 4 angled emergency siren megaphone horns
    for i in range(4):
        ang = i * (math.pi * 0.5)
        hx = 1.75 + math.cos(ang) * 0.34
        hy = math.sin(ang) * 0.34
        objs.append(make_tapered_cylinder(
            f"SirenHorn_{i}", 0.06, 0.22, 0.52, 10,
            (hx, hy, 5.75),
            (-math.sin(ang) * 1.35, math.cos(ang) * 1.35, 0),
            "Mat_Concrete",
        ))
    # Top glowing red alarm strobe beacon cage
    objs.append(make_cylinder("AlarmBeacon", 0.24, 0.42, 12, (1.75, 0.0, 6.52), mat="Mat_EmissiveRedCross"))
    objs.append(make_cylinder("AlarmCap", 0.28, 0.08, 12, (1.75, 0.0, 6.76), mat="Mat_MetalDark"))
    join_and_export(objs, os.path.join(out_dir, "Prop_Exfil_LoudSiren.fbx"), "Prop_Exfil_LoudSiren")


# ---------------------------------------------------------------------------
# 12. Quarantine Perimeter Wall Segment (10m wide x 3.8m tall)
# ---------------------------------------------------------------------------

def build_perimeter_wall_segment(out_dir):
    clear_scene()
    objs = []
    # Main concrete blast-wall panels (2 panels x 5m = 10m total)
    objs.append(make_box("WallPanel", (10.0, 0.55, 3.0), (0, 0, 1.5), mat="Mat_Concrete", bevel=0.03, uv_scale=0.35))
    objs.append(make_box("WallBase", (10.0, 0.88, 0.45), (0, 0, 0.225), mat="Mat_Concrete", bevel=0.02))
    # Buttress columns every 5m
    for px in (-4.85, 0.0, 4.85):
        objs.append(make_box("Buttress", (0.55, 0.92, 3.15), (px, 0, 1.58), mat="Mat_Concrete", bevel=0.02))
        # Upper barbed-wire fence stanchion with angled outrigger
        objs.append(make_cylinder("FencePost", 0.05, 1.05, 8, (px, 0, 3.55), mat="Mat_MetalDark"))
        objs.append(make_cylinder("WireArm", 0.035, 0.55, 8, (px, 0.18, 4.18), (-0.68, 0, 0), mat="Mat_MetalDark"))
    # Horizontal top rails / wire bands
    for hz in (3.45, 3.85, 4.25):
        objs.append(make_box("WireRail", (10.0, 0.04, 0.04), (0, 0.12 if hz > 4.0 else 0.0, hz), mat="Mat_MetalDark"))
    # Subtle yellow quarantine stencil stripe
    objs.append(make_box("QuarantineStripe", (9.6, 0.60, 0.18), (0, 0, 2.65), mat="Mat_QuarantineYellow"))

    join_and_export(objs, os.path.join(out_dir, "Prop_PerimeterWall_10m.fbx"), "Prop_PerimeterWall_10m")


# ---------------------------------------------------------------------------
# Entrypoint
# ---------------------------------------------------------------------------

def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else os.path.abspath("Assets/_Project/Art/Models/Environment")
    os.makedirs(out_dir, exist_ok=True)
    print(f"[ZSE BLENDER] Building suburban environment kit -> {out_dir}")

    build_rowhouse_west(out_dir)
    build_pharmacy_east(out_dir)
    build_garage_nw(out_dir)
    build_house_se(out_dir)
    build_abandoned_car(out_dir)
    build_jersey_barrier(out_dir)
    build_street_lamp(out_dir)
    build_autumn_tree(out_dir, "Prop_AutumnTree_Oak", 101, "Mat_AutumnFoliageOchre", "Mat_AutumnFoliageRust", height=7.6)
    build_autumn_tree(out_dir, "Prop_AutumnTree_Pine", 207, "Mat_Hedge", "Mat_AutumnFoliageOchre", height=8.4)
    build_hedge_segment(out_dir)
    build_loot_containers(out_dir)
    build_exfil_landmarks(out_dir)
    build_perimeter_wall_segment(out_dir)

    print("[ZSE BLENDER] Environment kit complete!")


if __name__ == "__main__":
    main()
