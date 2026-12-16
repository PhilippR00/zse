"""
ZSE WorldGen Phase 0/3 — Blender 5.0 Modular 2m Architecture Kit + Pilot Hero Landmark & Interior Props
Generates clean-gritty stylized Central European modular building pieces on an exact 2.0m x 2.0m grid
(floor height 3.5m), light-tight overlaps, exact (0,0,0) pivots, real-world box UVs, and Unity FBX export.

Coordinate Convention (Blender -> Unity with axis_forward='-Z', axis_up='Y', bake_space_transform=True):
  Blender +X -> Unity -X
  Blender +Y -> Unity +Z (Exterior side of wall modules! So Unity rotY=0 -> North, 90 -> East, 180 -> South, 270 -> West)
  Blender +Z -> Unity +Y (Up)

Run via:
  blender --background --python Tools/Blender/build_modular_kit_suburb.py -- <output_root_dir>
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector

CS = 2.0       # Grid cell size (m)
FH = 3.5       # Floor height (m)
WT_EXT = 0.28  # Exterior wall thickness (m)
WT_INT = 0.18  # Interior wall thickness (m)
DOOR_W = 1.52  # Clear doorway width (m) — generous First-Person + NavMesh clearance
DOOR_H = 2.38  # Clear doorway height (m)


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


def apply_planar_uv_y_front(obj):
    """Fits 0..1 UVs cleanly onto -Y face (Unity +Z North wall viewed from North looking South).
    Standing North looking South (-Z), Unity +X (Blender -X) is LEFT and Unity -X (Blender +X) is RIGHT,
    so u = (max_x - co.x) / span_x? Wait: let's verify!
      In Unity, standing at Z=+15 looking toward Z=+12 (-Z):
      Left = +X (Blender -X, min_x), Right = -X (Blender +X, max_x)!
      So Left (u=0) = min_x, Right (u=1) = max_x -> u = (co.x - min_x) / span_x!
    """
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.verify()
    verts = [v.co for v in bm.verts]
    xs = [v.x for v in verts]
    zs = [v.z for v in verts]
    min_x, max_x = min(xs), max(xs)
    min_z, max_z = min(zs), max(zs)
    span_x = max(1e-4, max_x - min_x)
    span_z = max(1e-4, max_z - min_z)
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            u = (co.x - min_x) / span_x
            v = (co.z - min_z) / span_z
            loop[uv_layer].uv = (u, v)
    bm.to_mesh(mesh)
    bm.free()


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete", bevel=0.0, uv_scale=0.35):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = rot
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_cylinder(name, radius, depth, segs=12, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=radius, radius2=radius, depth=depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = rot
    assign_material(obj, mat)
    apply_box_uv(obj, 0.5)
    return obj


def export_fbx(objs, filepath, mesh_name):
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
    # Force exact pivot at (0, 0, 0)
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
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
    print(f"[MODULAR FBX] {mesh_name} -> {filepath} (tris~{len(active.data.polygons)*2}, mats={len(active.data.materials)})")


# ---------------------------------------------------------------------------
# 1. Floor, Ceiling, Roof & Parapet Modules
# ---------------------------------------------------------------------------

def build_slabs_and_roof(mod_dir):
    # Walkable Floor 2x2 (top surface at exact Z=0.0, slight overlap for light-tightness)
    clear_scene()
    objs = [make_box("FloorSlab", (CS + 0.04, CS + 0.04, 0.16), (0, 0, -0.08), mat="Mat_Concrete", uv_scale=0.45)]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Floor_2x2.fbx"), "Mod_Floor_2x2")

    # Interior Ceiling 2x2 (bottom at Z=3.32, top at Z=3.48 -> sits cleanly flush under upper floor!)
    clear_scene()
    objs = [make_box("CeilingSlab", (CS + 0.06, CS + 0.06, 0.16), (0, 0, FH - 0.10), mat="Mat_Interior_WallPlaster", uv_scale=0.35)]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Ceiling_2x2.fbx"), "Mod_Ceiling_2x2")

    # Flat Roof Deck 2x2 (sits on top of top floor ceiling)
    clear_scene()
    objs = [make_box("RoofDeck", (CS + 0.10, CS + 0.10, 0.22), (0, 0, 0.11), mat="Mat_RoofSlate", uv_scale=0.35)]
    export_fbx(objs, os.path.join(mod_dir, "Mod_RoofSlab_2x2.fbx"), "Mod_RoofSlab_2x2")

    # Roof Parapet Edge 2m (exterior +Y)
    clear_scene()
    objs = [
        make_box("ParapetWall", (CS + 0.16, 0.34, 0.62), (0, 0.0, 0.31), mat="Mat_Concrete", bevel=0.015),
        make_box("ParapetCoping", (CS + 0.18, 0.40, 0.08), (0, 0.0, 0.64), mat="Mat_MetalDark", bevel=0.01),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_RoofParapet_2m.fbx"), "Mod_RoofParapet_2m")


# ---------------------------------------------------------------------------
# 2. Exterior Wall Modules (Solid, Door, Window, ShopWindow, BoardedWindow)
#    Exterior face is +Y (Unity +Z), Interior face is -Y (Unity -Z)
# ---------------------------------------------------------------------------

def build_exterior_wall_set(mod_dir, variant_name: str, ext_mat: str, add_plinth: bool):
    ov = 0.04  # light-tight horizontal overlap
    w_tot = CS + ov
    h_tot = FH + 0.04
    int_h_tot = FH - 0.08  # Ends cleanly inside CeilingSlab (3.32..3.48) — never pokes through F1 wood floor (BUG-024)!
    half_t = WT_EXT * 0.5

    # A) Solid Exterior Wall (unified v3 semantic slots: Slot_ExtWall, Slot_IntWall, Slot_IntTrim)
    clear_scene()
    objs = [
        make_box("ExtSkin", (w_tot, half_t, h_tot), (0, half_t * 0.5, h_tot * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntSkin", (w_tot, half_t, int_h_tot), (0, -half_t * 0.5, int_h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("IntSkirting", (w_tot, 0.04, 0.12), (0, -half_t - 0.01, 0.06), mat="Slot_IntTrim"),
    ]
    if add_plinth:
        objs.append(make_box("ExtPlinth", (w_tot + 0.02, 0.08, 0.38), (0, half_t + 0.02, 0.19), mat="Mat_Concrete", bevel=0.01))
    export_fbx(objs, os.path.join(mod_dir, f"Mod_Wall_Ext_{variant_name}_2m.fbx"), f"Mod_Wall_Ext_{variant_name}_2m")

    # B) Exterior Door Wall (clear 1.52m x 2.38m opening)
    clear_scene()
    side_w = (w_tot - DOOR_W) * 0.5
    side_x = (DOOR_W + side_w) * 0.5
    hdr_h = h_tot - DOOR_H
    int_hdr_h = int_h_tot - DOOR_H
    objs = [
        # Left & Right pillars (ext + int skins)
        make_box("ExtL", (side_w, half_t, h_tot), (-side_x, half_t * 0.5, h_tot * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntL", (side_w, half_t, int_h_tot), (-side_x, -half_t * 0.5, int_h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("ExtR", (side_w, half_t, h_tot), (side_x, half_t * 0.5, h_tot * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntR", (side_w, half_t, int_h_tot), (side_x, -half_t * 0.5, int_h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        # Header above door
        make_box("ExtHdr", (DOOR_W + 0.02, half_t, hdr_h), (0, half_t * 0.5, DOOR_H + hdr_h * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntHdr", (DOOR_W + 0.02, half_t, int_hdr_h), (0, -half_t * 0.5, DOOR_H + int_hdr_h * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        # Frame surround (Slot_WindowFrame)
        make_box("FrameL", (0.07, WT_EXT + 0.04, DOOR_H), (-DOOR_W * 0.5 + 0.035, 0, DOOR_H * 0.5), mat="Slot_WindowFrame"),
        make_box("FrameR", (0.07, WT_EXT + 0.04, DOOR_H), (DOOR_W * 0.5 - 0.035, 0, DOOR_H * 0.5), mat="Slot_WindowFrame"),
        make_box("FrameT", (DOOR_W, WT_EXT + 0.04, 0.08), (0, 0, DOOR_H - 0.04), mat="Slot_WindowFrame"),
        make_box("Threshold", (DOOR_W, WT_EXT + 0.06, 0.03), (0, 0, 0.015), mat="Mat_Concrete"),
    ]
    export_fbx(objs, os.path.join(mod_dir, f"Mod_Wall_Ext_Door_{variant_name}_2m.fbx"), f"Mod_Wall_Ext_Door_{variant_name}_2m")

    # C) Exterior Standard Window Wall (real see-through cutout, sill=1.00m, top=2.45m, width=1.32m)
    win_w, sill_h, win_top = 1.32, 1.00, 2.45
    win_h = win_top - sill_h
    w_side = (w_tot - win_w) * 0.5
    w_sx = (win_w + w_side) * 0.5
    w_hdr = h_tot - win_top
    int_w_hdr = int_h_tot - win_top
    clear_scene()
    objs = [
        # Left/Right/Bottom/Top
        make_box("ExtL", (w_side, half_t, h_tot), (-w_sx, half_t * 0.5, h_tot * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntL", (w_side, half_t, int_h_tot), (-w_sx, -half_t * 0.5, int_h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("ExtR", (w_side, half_t, h_tot), (w_sx, half_t * 0.5, h_tot * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntR", (w_side, half_t, int_h_tot), (w_sx, -half_t * 0.5, int_h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("ExtBot", (win_w + 0.02, half_t, sill_h), (0, half_t * 0.5, sill_h * 0.5), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntBot", (win_w + 0.02, half_t, sill_h), (0, -half_t * 0.5, sill_h * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("ExtTop", (win_w + 0.02, half_t, w_hdr), (0, half_t * 0.5, win_top + w_hdr * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntTop", (win_w + 0.02, half_t, int_w_hdr), (0, -half_t * 0.5, win_top + int_w_hdr * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        # Concrete exterior sill + window frame + center mullion + interior skirting
        make_box("WinSill", (win_w + 0.16, WT_EXT + 0.14, 0.09), (0, 0.04, sill_h + 0.02), mat="Mat_Concrete", bevel=0.01),
        make_box("WinFrameL", (0.07, WT_EXT + 0.02, win_h), (-win_w * 0.5 + 0.035, 0, sill_h + win_h * 0.5), mat="Slot_WindowFrame"),
        make_box("WinFrameR", (0.07, WT_EXT + 0.02, win_h), (win_w * 0.5 - 0.035, 0, sill_h + win_h * 0.5), mat="Slot_WindowFrame"),
        make_box("WinFrameT", (win_w, WT_EXT + 0.02, 0.07), (0, 0, win_top - 0.035), mat="Slot_WindowFrame"),
        make_box("WinMullionV", (0.05, 0.08, win_h - 0.06), (0, 0.0, sill_h + win_h * 0.5), mat="Slot_WindowFrame"),
        make_box("IntSkirting", (w_tot, 0.04, 0.12), (0, -half_t - 0.01, 0.06), mat="Slot_IntTrim"),
    ]
    if add_plinth:
        objs.append(make_box("ExtPlinth", (w_tot + 0.02, 0.08, 0.38), (0, half_t + 0.02, 0.19), mat="Mat_Concrete", bevel=0.01))
    export_fbx(objs, os.path.join(mod_dir, f"Mod_Wall_Ext_Window_{variant_name}_2m.fbx"), f"Mod_Wall_Ext_Window_{variant_name}_2m")

    # D) Boarded Exterior Window (weathered exterior planks over cutout)
    clear_scene()
    objs = [
        make_box("ExtL", (w_side, half_t, h_tot), (-w_sx, half_t * 0.5, h_tot * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntL", (w_side, half_t, int_h_tot), (-w_sx, -half_t * 0.5, int_h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("ExtR", (w_side, half_t, h_tot), (w_sx, half_t * 0.5, h_tot * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntR", (w_side, half_t, int_h_tot), (w_sx, -half_t * 0.5, int_h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("ExtBot", (win_w + 0.02, half_t, sill_h), (0, half_t * 0.5, sill_h * 0.5), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntBot", (win_w + 0.02, half_t, sill_h), (0, -half_t * 0.5, sill_h * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("ExtTop", (win_w + 0.02, half_t, w_hdr), (0, half_t * 0.5, win_top + w_hdr * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntTop", (win_w + 0.02, half_t, int_w_hdr), (0, -half_t * 0.5, win_top + int_w_hdr * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("WinSill", (win_w + 0.16, WT_EXT + 0.14, 0.09), (0, 0.04, sill_h + 0.02), mat="Mat_Concrete"),
        make_box("IntSkirting", (w_tot, 0.04, 0.12), (0, -half_t - 0.01, 0.06), mat="Slot_IntTrim"),
        make_box("Board1", (win_w + 0.24, 0.06, 0.22), (0, half_t + 0.04, sill_h + 0.32), (0, 0.07, 0), mat="Mat_WoodWeathered"),
        make_box("Board2", (win_w + 0.24, 0.06, 0.22), (0, half_t + 0.04, sill_h + 0.72), (0, -0.05, 0), mat="Mat_WoodWeathered"),
        make_box("Board3", (win_w + 0.24, 0.06, 0.22), (0, half_t + 0.04, sill_h + 1.12), (0, 0.04, 0), mat="Mat_WoodWeathered"),
    ]
    export_fbx(objs, os.path.join(mod_dir, f"Mod_Wall_Ext_WindowBoarded_{variant_name}_2m.fbx"), f"Mod_Wall_Ext_WindowBoarded_{variant_name}_2m")

    # E) Corner Pillar (sized WT_EXT x WT_EXT; placed with +0.03m exterior offset so exterior seals 100% while interior stays 3cm behind IntSkin — zero clinker peek BUG-024!)
    clear_scene()
    objs = [make_box("CornerPost", (WT_EXT, WT_EXT, h_tot), (0, 0, h_tot * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38)]
    export_fbx(objs, os.path.join(mod_dir, f"Mod_CornerPillar_{variant_name}.fbx"), f"Mod_CornerPillar_{variant_name}")


def build_shop_window(mod_dir, variant_name="Clinker", add_plinth=True):
    """Wide ground-floor German storefront window with half-drawn security shutter (Clinker & Plaster variants)."""
    ov = 0.04
    w_tot = CS + ov
    h_tot = FH + 0.04
    int_h_tot = FH - 0.08
    half_t = WT_EXT * 0.5
    sw_w, sw_sill, sw_top = 1.66, 0.62, 2.85
    sw_side = (w_tot - sw_w) * 0.5
    sw_sx = (sw_w + sw_side) * 0.5
    sw_hdr = h_tot - sw_top
    int_sw_hdr = int_h_tot - sw_top
    clear_scene()
    objs = [
        make_box("ExtL", (sw_side, half_t, h_tot), (-sw_sx, half_t * 0.5, h_tot * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntL", (sw_side, half_t, int_h_tot), (-sw_sx, -half_t * 0.5, int_h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("ExtR", (sw_side, half_t, h_tot), (sw_sx, half_t * 0.5, h_tot * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntR", (sw_side, half_t, int_h_tot), (sw_sx, -half_t * 0.5, int_h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("ExtBot", (sw_w + 0.02, half_t, sw_sill), (0, half_t * 0.5, sw_sill * 0.5), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntBot", (sw_w + 0.02, half_t, sw_sill), (0, -half_t * 0.5, sw_sill * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("ExtTop", (sw_w + 0.02, half_t, sw_hdr), (0, half_t * 0.5, sw_top + sw_hdr * 0.5 - 0.02), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("IntTop", (sw_w + 0.02, half_t, int_sw_hdr), (0, -half_t * 0.5, sw_top + int_sw_hdr * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("ShopSill", (sw_w + 0.10, WT_EXT + 0.10, 0.09), (0, 0.03, sw_sill + 0.02), mat="Mat_Concrete"),
        make_box("ShopFrameL", (0.08, WT_EXT + 0.04, sw_top - sw_sill), (-sw_w * 0.5 + 0.04, 0, (sw_top + sw_sill) * 0.5), mat="Slot_WindowFrame"),
        make_box("ShopFrameR", (0.08, WT_EXT + 0.04, sw_top - sw_sill), (sw_w * 0.5 - 0.04, 0, (sw_top + sw_sill) * 0.5), mat="Slot_WindowFrame"),
        make_box("ShopFrameT", (sw_w, WT_EXT + 0.04, 0.09), (0, 0, sw_top - 0.045), mat="Slot_WindowFrame"),
        make_box("IntSkirting", (w_tot, 0.04, 0.12), (0, -half_t - 0.01, 0.06), mat="Slot_IntTrim"),
    ]
    if add_plinth:
        objs.append(make_box("ExtPlinth", (w_tot + 0.02, 0.08, 0.32), (0, half_t + 0.02, 0.16), mat="Mat_Concrete", bevel=0.01))
    # Half-drawn metal roller shutter slats at top of shopfront
    for i in range(4):
        objs.append(make_box(f"Shutter_{i}", (sw_w - 0.12, 0.06, 0.13), (0, half_t + 0.03, sw_top - 0.14 - i * 0.15), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(mod_dir, f"Mod_Wall_Ext_ShopWindow_{variant_name}_2m.fbx"), f"Mod_Wall_Ext_ShopWindow_{variant_name}_2m")


# ---------------------------------------------------------------------------
# 3. Interior Walls, Door Leaf, Staircase & Railing
# ---------------------------------------------------------------------------

def build_interior_and_stairs(mod_dir):
    ov = 0.04
    w_tot = CS + ov
    # Ends at Z = 3.42m (cleanly inside CeilingSlab 3.32..3.48m, 8cm BELOW upper FloorSlab top 3.50m — fixes BUG-024!)
    h_tot = FH - 0.08

    # Solid Interior Wall (v3 slots: Slot_IntWall + Slot_IntTrim -> Mat_Wood_PaintedDoor, zero Mat_WoodWeathered!)
    clear_scene()
    objs = [
        make_box("IntWall", (w_tot, WT_INT, h_tot), (0, 0, h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("SkirtA", (w_tot, 0.03, 0.11), (0, WT_INT * 0.5 + 0.01, 0.055), mat="Slot_IntTrim"),
        make_box("SkirtB", (w_tot, 0.03, 0.11), (0, -WT_INT * 0.5 - 0.01, 0.055), mat="Slot_IntTrim"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Wall_Int_2m.fbx"), "Mod_Wall_Int_2m")

    # Interior Door Wall (1.52m x 2.38m clear opening, clean painted doorframes via Slot_IntTrim)
    side_w = (w_tot - DOOR_W) * 0.5
    side_x = (DOOR_W + side_w) * 0.5
    hdr_h = h_tot - DOOR_H
    clear_scene()
    objs = [
        make_box("WallL", (side_w, WT_INT, h_tot), (-side_x, 0, h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("WallR", (side_w, WT_INT, h_tot), (side_x, 0, h_tot * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("WallHdr", (DOOR_W + 0.02, WT_INT, hdr_h), (0, 0, DOOR_H + hdr_h * 0.5), mat="Slot_IntWall", uv_scale=0.32),
        make_box("FrameL", (0.06, WT_INT + 0.04, DOOR_H), (-DOOR_W * 0.5 + 0.03, 0, DOOR_H * 0.5), mat="Slot_IntTrim"),
        make_box("FrameR", (0.06, WT_INT + 0.04, DOOR_H), (DOOR_W * 0.5 - 0.03, 0, DOOR_H * 0.5), mat="Slot_IntTrim"),
        make_box("FrameT", (DOOR_W, WT_INT + 0.04, 0.07), (0, 0, DOOR_H - 0.035), mat="Slot_IntTrim"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Wall_Int_Door_2m.fbx"), "Mod_Wall_Int_Door_2m")

    # Separate Hinged Door Leaf (pivot at hinge X=0, extends along Blender -X -> Unity +X across doorway!)
    clear_scene()
    dw, dh = 1.38, 2.30
    objs = [
        make_box("DoorPanel", (dw, 0.055, dh), (-dw * 0.5, 0, dh * 0.5 + 0.02), mat="Mat_Wood_PaintedDoor", bevel=0.008),
        make_box("DoorHandleA", (0.14, 0.04, 0.03), (-(dw - 0.14), 0.05, 1.05), mat="Mat_MetalDark"),
        make_box("DoorHandleB", (0.14, 0.04, 0.03), (-(dw - 0.14), -0.05, 1.05), mat="Mat_MetalDark"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Door_Leaf.fbx"), "Mod_Door_Leaf")

    # 6.0m Straight German Staircase Flight (climbs from X=0, Z=0 to X=-6.0 in Blender -> Unity +X = 0..+6.0m, Y = 0..+3.5m!)
    # WAIT: Blender +X maps to Unity -X! So to climb along Unity +X (West->East), build from Blender X=0 to X=-6.0!
    clear_scene()
    run_len = 6.0
    n_steps = 20
    step_d = run_len / n_steps
    step_h = FH / n_steps
    objs = []
    for i in range(n_steps):
        # Step i climbs from z = i*step_h to (i+1)*step_h
        top_z = (i + 1) * step_h
        # Solid block from underside slope up to tread top
        cx = -(i + 0.5) * step_d
        h_box = min(top_z, 0.42)
        objs.append(make_box(f"Step_{i}", (step_d + 0.02, CS - 0.06, h_box), (cx, 0, top_z - h_box * 0.5), mat="Mat_Concrete", uv_scale=0.45))
        # Dark nosing strip on step edge
        objs.append(make_box(f"Nose_{i}", (0.04, CS - 0.08, 0.025), (-(i * step_d + 0.02), 0, top_z - 0.01), mat="Mat_MetalDark"))

    # Sloped steel/concrete side stringers + handrail on interior (+Y -> Unity +Z) side
    slope_len = math.hypot(run_len, FH)
    slope_ang = math.atan2(FH, run_len)  # positive angle: climbing as X decreases -> rotate around Y by +slope_ang!
    # Check: vector (-1, 0, 0) rotated around Y by +ang -> (-cos(ang), 0, +sin(ang))! YES, climbs +Z as X goes negative!
    objs.append(make_box("StringerN", (slope_len, 0.10, 0.34), (-run_len * 0.5, CS * 0.5 - 0.08, FH * 0.5 - 0.10), (0, slope_ang, 0), mat="Mat_Concrete"))
    objs.append(make_box("StringerS", (slope_len, 0.10, 0.34), (-run_len * 0.5, -CS * 0.5 + 0.08, FH * 0.5 - 0.10), (0, slope_ang, 0), mat="Mat_Concrete"))
    objs.append(make_box("HandrailN", (slope_len, 0.055, 0.055), (-run_len * 0.5, CS * 0.5 - 0.12, FH * 0.5 + 0.96), (0, slope_ang, 0), mat="Mat_MetalDark"))
    for p in range(5):
        frac = p / 4.0
        px = -frac * run_len
        pz = frac * FH
        objs.append(make_box(f"Post_{p}", (0.05, 0.05, 0.98), (px, CS * 0.5 - 0.12, pz + 0.49), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(mod_dir, "Mod_Stair_Flight_6m.fbx"), "Mod_Stair_Flight_6m")

    # Stairwell Safety Railing 2m (1.05m tall, centered along X)
    clear_scene()
    objs = [
        make_box("TopRail", (CS + 0.04, 0.06, 0.06), (0, 0, 1.02), mat="Mat_MetalDark"),
        make_box("MidRail", (CS + 0.04, 0.04, 0.04), (0, 0, 0.54), mat="Mat_MetalDark"),
        make_box("BotKick", (CS + 0.04, 0.05, 0.10), (0, 0, 0.05), mat="Mat_MetalDark"),
        make_box("PostL", (0.06, 0.06, 1.04), (-CS * 0.5 + 0.04, 0, 0.52), mat="Mat_MetalDark"),
        make_box("PostC", (0.05, 0.05, 1.04), (0, 0, 0.52), mat="Mat_MetalDark"),
        make_box("PostR", (0.06, 0.06, 1.04), (CS * 0.5 - 0.04, 0, 0.52), mat="Mat_MetalDark"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Railing_2m.fbx"), "Mod_Railing_2m")


# ---------------------------------------------------------------------------
# 3b. Pipeline v3 (AP 4) 1:1 Architectural Accent Modules (Chimney, Dormer, Gutters, Cornice, Shutters, Canopy)
#     All wall-attached modules orient EXTERIOR on Blender +Y (matches DirInfo[dir].rotY 1:1!).
# ---------------------------------------------------------------------------

def build_v3_architectural_accents(mod_dir):
    half_t = WT_EXT * 0.5

    # 1. Mod_Chimney_V3 (1:1 brick/plinth chimney + concrete cap + flue pipe)
    clear_scene()
    objs = [
        make_box("ChimneyShaft", (0.78, 0.78, 2.35), (0, 0, 1.175), mat="Mat_ClinkerBrick", uv_scale=0.45),
        make_box("ChimneyCap", (0.94, 0.94, 0.12), (0, 0, 2.38), mat="Mat_Concrete", bevel=0.015),
        make_cylinder("ChimneyFlue", 0.15, 0.28, 10, (0, 0, 2.55), mat="Mat_MetalDark"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Chimney_V3.fbx"), "Mod_Chimney_V3")

    # 2. Mod_Dormer_V3 (1:1 shed dormer, front window faces Blender +Y!)
    clear_scene()
    dw, dd, dh = 2.10, 2.20, 1.56
    objs = [
        make_box("DormerBody", (dw, dd, dh), (0, 0.0, dh * 0.5), mat="Slot_ExtWall", uv_scale=0.38),
        make_box("DormerRoof", (dw + 0.36, dd + 0.42, 0.16), (0, 0.12, dh + 0.08), (0.14, 0, 0), mat="Slot_Roof", uv_scale=0.42),
        make_box("DormerFascia", (dw + 0.38, 0.10, 0.16), (0, dd * 0.5 + 0.30, dh - 0.05), mat="Mat_Trim_Zinc"),
        make_box("DormerGlass", (dw - 0.56, 0.05, dh - 0.46), (0, dd * 0.5 + 0.01, dh * 0.52), mat="Mat_WindowDark"),
        make_box("DormerFrameT", (dw - 0.44, 0.14, 0.07), (0, dd * 0.5 + 0.04, dh - 0.22), mat="Slot_WindowFrame"),
        make_box("DormerFrameB", (dw - 0.44, 0.14, 0.07), (0, dd * 0.5 + 0.04, 0.24), mat="Slot_WindowFrame"),
        make_box("DormerFrameL", (0.07, 0.14, dh - 0.40), (-(dw - 0.48) * 0.5, dd * 0.5 + 0.04, dh * 0.52), mat="Slot_WindowFrame"),
        make_box("DormerFrameR", (0.07, 0.14, dh - 0.40), ((dw - 0.48) * 0.5, dd * 0.5 + 0.04, dh * 0.52), mat="Slot_WindowFrame"),
        make_box("DormerMullion", (0.05, 0.08, dh - 0.46), (0, dd * 0.5 + 0.05, dh * 0.52), mat="Slot_WindowFrame"),
        make_box("DormerSill", (dw - 0.32, 0.22, 0.08), (0, dd * 0.5 + 0.08, 0.20), mat="Mat_Concrete"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Dormer_V3.fbx"), "Mod_Dormer_V3")

    # 3. Mod_CornerDownspout_3_5m (vertical zinc rainwater downspout + brackets at outer corner)
    clear_scene()
    objs = [
        make_cylinder("Pipe", 0.052, FH + 0.06, 10, (0, 0, FH * 0.5), mat="Mat_Trim_Zinc"),
        make_box("Clamp1", (0.14, 0.14, 0.06), (0, 0, 0.65), mat="Mat_MetalDark"),
        make_box("Clamp2", (0.14, 0.14, 0.06), (0, 0, 2.05), mat="Mat_MetalDark"),
        make_box("Clamp3", (0.14, 0.14, 0.06), (0, 0, 3.25), mat="Mat_MetalDark"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_CornerDownspout_3_5m.fbx"), "Mod_CornerDownspout_3_5m")

    # 4. Mod_EavesGutter_2m (horizontal zinc eaves gutter at 0.42m overhang along Blender +Y)
    clear_scene()
    gy = half_t + 0.44
    objs = [
        make_cylinder("GutterTrough", 0.068, CS + 0.08, 10, (0, gy, 0.02), (0, math.pi * 0.5, 0), mat="Mat_Trim_Zinc"),
        make_box("FasciaBoard", (CS + 0.08, 0.06, 0.16), (0, gy - 0.08, 0.08), mat="Mat_Trim_Zinc"),
    ]
    for bx in (-0.75, 0.0, 0.75):
        objs.append(make_box(f"Bracket_{bx}", (0.04, 0.16, 0.04), (bx, gy - 0.03, 0.05), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(mod_dir, "Mod_EavesGutter_2m.fbx"), "Mod_EavesGutter_2m")

    # 5. Mod_BeltCornice_2m (horizontal plaster/stone belt course along exterior wall Blender +Y)
    clear_scene()
    objs = [
        make_box("CorniceMain", (CS + 0.12, 0.12, 0.20), (0, half_t + 0.05, 0.0), mat="Mat_Concrete", bevel=0.018),
        make_box("CorniceLip", (CS + 0.14, 0.16, 0.06), (0, half_t + 0.07, 0.08), mat="Mat_Concrete", bevel=0.01),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_BeltCornice_2m.fbx"), "Mod_BeltCornice_2m")

    # 6. Mod_WindowShutters_2m (flanking louvered shutters aligned to standard 1.32m window cutout)
    clear_scene()
    objs = []
    for sx in (-1, 1):
        px = sx * 0.86
        objs.append(make_box(f"ShutterPanel_{sx}", (0.36, 0.05, 1.44), (px, half_t + 0.035, 1.725), mat="Mat_Wood_PaintedDoor", bevel=0.008))
        for lz in (1.20, 1.46, 1.72, 1.98, 2.24):
            objs.append(make_box(f"Slats_{sx}_{lz:.2f}", (0.28, 0.03, 0.04), (px, half_t + 0.055, lz), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(mod_dir, "Mod_WindowShutters_2m.fbx"), "Mod_WindowShutters_2m")

    # 7. Mod_EntranceCanopy_2m (projecting German doorway awning along Blender +Y)
    clear_scene()
    objs = [
        make_box("AwningDeck", (2.16, 1.12, 0.12), (0, half_t + 0.56, 2.66), (-0.10, 0, 0), mat="Mat_Trim_Zinc", bevel=0.015),
        make_box("AwningFascia", (2.18, 0.08, 0.18), (0, half_t + 1.12, 2.60), mat="Mat_MetalDark"),
        make_box("BraceL", (0.06, 0.88, 0.06), (-0.88, half_t + 0.42, 2.40), (0.42, 0, 0), mat="Mat_MetalDark"),
        make_box("BraceR", (0.06, 0.88, 0.06), (0.88, half_t + 0.42, 2.40), (0.42, 0, 0), mat="Mat_MetalDark"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_EntranceCanopy_2m.fbx"), "Mod_EntranceCanopy_2m")


# ---------------------------------------------------------------------------
# 4. Pilot Hero Landmark Overlay: Linden-Apotheke Canopy, Fascia, Red Cross & Roof HVAC
#    Built centered at building center (0,0,0), with West street front on Blender +X (Unity -X)!
# ---------------------------------------------------------------------------

def build_pharmacy_landmark_overlay(lm_dir):
    clear_scene()
    objs = []
    half = 6.0   # 12m x 12m building
    roof_z = FH * 2.0  # 7.0m

    # Projecting concrete shop canopy along West storefront (Blender +X -> Unity -X!)
    fx = half + WT_EXT * 0.5  # outer west wall face = +6.14 in Blender -> -6.14 in Unity
    objs.append(make_box("ShopCanopy", (1.35, 11.8, 0.30), (fx + 0.62, 0.0, 3.45), mat="Mat_Concrete", bevel=0.025))

    # LINDEN-APOTHEKE backlit fascia signboard mounted on canopy front (faces Blender +X -> Unity -X!)
    objs.append(make_box("ApothekeSignBacking", (0.22, 5.4, 1.32), (fx + 1.18, 0.0, 3.96), mat="Mat_MetalDark", bevel=0.02))
    sign_face = make_box("ApothekeSignFace", (0.04, 5.2, 1.16), (fx + 1.31, 0.0, 3.96), mat="Mat_SignApotheke")
    # Planar UV on +X face: Blender +Y maps to Unity -Z (South = right when facing East from Lindenstrasse),
    # so u = (y - min_y) / span_y reads Left-to-Right cleanly!
    mesh = sign_face.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.verify()
    ys = [v.co.y for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    min_y, max_y = min(ys), max(ys)
    min_z, max_z = min(zs), max(zs)
    for face in bm.faces:
        for loop in face.loops:
            u = (loop.vert.co.y - min_y) / max(1e-4, max_y - min_y)
            v = (loop.vert.co.z - min_z) / max(1e-4, max_z - min_z)
            loop[uv_layer].uv = (u, v)
    bm.to_mesh(mesh)
    bm.free()
    objs.append(sign_face)

    # Iconic perpendicular German Pharmacy Red Cross light-box on north-west corner (Blender -Y = Unity +Z North!)
    objs.append(make_box("CrossBracket", (0.72, 0.12, 0.14), (fx + 0.36, -4.4, 4.25), mat="Mat_MetalDark"))
    objs.append(make_box("CrossHousing", (1.05, 0.24, 1.05), (fx + 1.10, -4.4, 4.25), mat="Mat_MetalDark", bevel=0.03))
    objs.append(make_box("RedCrossV", (0.28, 0.28, 0.78), (fx + 1.10, -4.4, 4.25), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("RedCrossH", (0.78, 0.28, 0.28), (fx + 1.10, -4.4, 4.25), mat="Mat_EmissiveRedCross"))

    # Quarantine Notice Board mounted cleanly on solid brick wall between North window & delivery door
    # Cell (2,5) = Unity X -1.0m, Cell (3,5) = Unity X +1.0m -> Unity X = 0.0m (Blender X = 0.0m) is 100% solid brick!
    qsign = make_box("PharmacyQuarantineSign", (1.9, 0.08, 0.95), (0.0, -(half + WT_EXT * 0.5 + 0.06), 2.15), mat="Mat_SignQuarantine")
    apply_planar_uv_y_front(qsign)
    objs.append(qsign)

    # Rooftop HVAC unit & ventilation duct (breaks flat silhouette!)
    objs.append(make_box("HvacBase", (2.3, 1.7, 1.15), (-1.8, -1.6, roof_z + 0.78), mat="Mat_MetalDark", bevel=0.04))
    objs.append(make_cylinder("HvacFan", 0.55, 0.22, 14, (-1.8, -1.6, roof_z + 1.40), mat="Mat_MetalDark"))
    objs.append(make_box("HvacDuct", (1.7, 0.55, 0.55), (-0.1, -1.6, roof_z + 0.56), mat="Mat_MetalDark"))

    export_fbx(objs, os.path.join(lm_dir, "Landmark_LindenApotheke_Fascia.fbx"), "Landmark_LindenApotheke_Fascia")


# ---------------------------------------------------------------------------
# 5. Clean-Gritty Interior Props (Counter, Shelves, Desk, Exam Table, Storage Rack)
# ---------------------------------------------------------------------------

def build_interior_props(prop_dir):
    # A) Pharmacy Sales Counter (2.0m wide x 0.75m deep x 1.05m tall — tactical waist-high cover!)
    clear_scene()
    objs = [
        make_box("CounterBody", (2.0, 0.70, 0.96), (0, 0, 0.48), mat="Mat_Furn_MutedWood", bevel=0.015),
        make_box("CounterTop", (2.06, 0.78, 0.08), (0, 0, 1.00), mat="Mat_Interior_FloorConcrete", bevel=0.01),
        make_box("CounterPlinth", (1.96, 0.64, 0.10), (0, 0, 0.05), mat="Mat_Furn_SteelGrey"),
    ]
    export_fbx(objs, os.path.join(prop_dir, "Prop_PharmacyCounter_2m.fbx"), "Prop_PharmacyCounter_2m")

    # B) Pharmacy Medicine Shelf Unit (1.8m wide x 0.48m deep x 2.05m tall)
    # BackPanel at Blender +Y (+0.21 -> Unity -Z back), so OPEN FRONT faces Unity +Z (transform.forward)!
    clear_scene()
    objs = [
        make_box("BackPanel", (1.80, 0.05, 2.05), (0, 0.21, 1.025), mat="Mat_Interior_WallPlaster"),
        make_box("SideL", (0.06, 0.46, 2.05), (-0.87, 0, 1.025), mat="Mat_Furn_SteelGrey"),
        make_box("SideR", (0.06, 0.46, 2.05), (0.87, 0, 1.025), mat="Mat_Furn_SteelGrey"),
    ]
    for sh_z in (0.12, 0.58, 1.04, 1.50, 1.98):
        objs.append(make_box(f"Shelf_{sh_z:.2f}", (1.76, 0.44, 0.04), (0, 0, sh_z), mat="Mat_Furn_SteelGrey"))
    # Medicine boxes on shelves (slightly toward open front -Y -> Unity +Z)
    box_specs = [
        (-0.55, 0.68, (0.28, 0.22, 0.16), "Mat_MedicalRed"),
        (-0.15, 0.66, (0.24, 0.20, 0.12), "Mat_Interior_WallPlaster"),
        (0.42, 0.70, (0.32, 0.24, 0.20), "Mat_Furn_Cardboard"),
        (-0.38, 1.15, (0.30, 0.22, 0.18), "Mat_Interior_WallPlaster"),
        (0.25, 1.14, (0.26, 0.20, 0.16), "Mat_MedicalRed"),
        (-0.10, 1.61, (0.36, 0.24, 0.18), "Mat_Furn_Cardboard"),
    ]
    for i, (bx, bz, bsz, bmat) in enumerate(box_specs):
        objs.append(make_box(f"MedBox_{i}", bsz, (bx, -0.02, bz), mat=bmat))
    export_fbx(objs, os.path.join(prop_dir, "Prop_MedShelf_2m.fbx"), "Prop_MedShelf_2m")

    # C) Industrial Storage Rack (1.9m x 0.65m x 2.15m)
    clear_scene()
    objs = []
    for px in (-0.90, 0.90):
        for py in (-0.28, 0.28):
            objs.append(make_box(f"RackPost_{px}_{py}", (0.06, 0.06, 2.15), (px, py, 1.075), mat="Mat_Furn_SteelGrey"))
    for rz in (0.18, 0.85, 1.50, 2.10):
        objs.append(make_box(f"RackDeck_{rz:.2f}", (1.86, 0.62, 0.045), (0, 0, rz), mat="Mat_Furn_MutedWood"))
    objs.append(make_box("CargoA", (0.55, 0.45, 0.42), (-0.42, 0, 0.41), mat="Mat_Furn_Cardboard"))
    objs.append(make_box("CargoB", (0.48, 0.42, 0.36), (0.36, 0, 1.05), mat="Mat_Furn_SteelGrey"))
    objs.append(make_box("CargoC", (0.60, 0.44, 0.38), (-0.20, 0, 1.71), mat="Mat_Furn_Cardboard"))
    export_fbx(objs, os.path.join(prop_dir, "Prop_StorageRack.fbx"), "Prop_StorageRack")

    # D) Office / Break-Room Desk (1.6m x 0.8m x 0.78m)
    clear_scene()
    objs = [
        make_box("DeskTop", (1.60, 0.80, 0.06), (0, 0, 0.75), mat="Mat_Furn_MutedWood", bevel=0.01),
        make_box("DrawerUnit", (0.48, 0.72, 0.72), (0.52, 0, 0.36), mat="Mat_Furn_SteelGrey"),
        make_box("LegL1", (0.06, 0.06, 0.72), (-0.74, -0.34, 0.36), mat="Mat_Furn_SteelGrey"),
        make_box("LegL2", (0.06, 0.06, 0.72), (-0.74, 0.34, 0.36), mat="Mat_Furn_SteelGrey"),
    ]
    export_fbx(objs, os.path.join(prop_dir, "Prop_OfficeDesk.fbx"), "Prop_OfficeDesk")

    # E) Clinic Examination Table (1.9m x 0.75m x 0.85m)
    clear_scene()
    objs = [
        make_box("TableFrame", (1.76, 0.64, 0.08), (0, 0, 0.68), mat="Mat_Furn_SteelGrey"),
        make_box("Mattress", (1.88, 0.72, 0.14), (0, 0, 0.79), mat="Mat_Furn_MutedFabric", bevel=0.025),
        make_box("HeadRest", (0.42, 0.70, 0.10), (-0.72, 0, 0.90), (0, -0.22, 0), mat="Mat_Furn_MutedFabric", bevel=0.02),
    ]
    for lx in (-0.80, 0.80):
        for ly in (-0.28, 0.28):
            objs.append(make_box(f"Leg_{lx}_{ly}", (0.06, 0.06, 0.68), (lx, ly, 0.34), mat="Mat_Furn_SteelGrey"))
    export_fbx(objs, os.path.join(prop_dir, "Prop_ExamTable.fbx"), "Prop_ExamTable")


def main():
    argv = sys.argv
    root_dir = argv[argv.index("--") + 1] if "--" in argv else os.path.abspath("Assets/_Project/Art/Models/Architecture")
    mod_dir = os.path.join(root_dir, "Modules")
    lm_dir = os.path.join(root_dir, "Landmarks")
    prop_dir = os.path.join(root_dir, "InteriorProps")
    os.makedirs(mod_dir, exist_ok=True)
    os.makedirs(lm_dir, exist_ok=True)
    os.makedirs(prop_dir, exist_ok=True)

    print(f"[ZSE BLENDER] Building 2m modular architecture kit -> {root_dir}")
    build_slabs_and_roof(mod_dir)
    build_exterior_wall_set(mod_dir, "Clinker", "Mat_ClinkerBrick", add_plinth=True)
    build_exterior_wall_set(mod_dir, "Plaster", "Mat_Plaster", add_plinth=False)
    build_shop_window(mod_dir, "Clinker", add_plinth=True)
    build_shop_window(mod_dir, "Plaster", add_plinth=False)
    build_interior_and_stairs(mod_dir)
    build_v3_architectural_accents(mod_dir)
    build_pharmacy_landmark_overlay(lm_dir)
    build_interior_props(prop_dir)
    print("[ZSE BLENDER] Modular architecture kit complete!")


if __name__ == "__main__":
    main()
