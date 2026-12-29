"""
ZSE Map-Pipeline v5 — Single-Owner Blender 5.0 Street & Courtyard Props (Universal)
===================================================================================
Exports 14 authentic German street & courtyard world-dressing props using MAT_EXT_V5
("Mat_Props_Dressing_Ext_V5") and the 2K Cycles EXT_V5_TILES atlas baked by prop_v5_baker.py.

Output directory:
  Assets/_Project/Art/Models/Environment/V5/StreetCourtyard/

Props (14):
   1. Prop_StreetTrashCan_V5          (0.42 x 0.38 x 1.05 m)
   2. Prop_FireHydrant_DE_V5          (0.38 x 0.38 x 0.94 m)
   3. Prop_GlassRecycleBank_V5        (4.10 x 1.35 x 1.62 m)
   4. Prop_LitfassColumn_V5           (1.32 x 1.32 x 3.05 m)
   5. Prop_ParcelLockerTicket_V5      (2.20 x 0.68 x 2.08 m)
   6. Prop_ConstructionBarrierSet_V5  (2.65 x 0.62 x 1.14 m)
   7. Prop_TrafficConesCluster_V5     (1.25 x 1.05 x 0.55 m, non-blocking)
   8. Prop_CableSpool_V5              (0.88 x 1.38 x 1.38 m)
   9. Prop_MeshCageBox_V5             (1.24 x 0.84 x 0.98 m)
  10. Prop_PalletJack_V5              (0.86 x 1.58 x 1.18 m)
  11. Prop_Forklift_V5                (1.18 x 2.85 x 2.18 m, ~1400-1800 tris)
  12. Prop_GasCylinderCage_V5         (1.45 x 0.98 x 1.88 m)
  13. Prop_TrashBagPile_V5            (1.35 x 1.10 x 0.62 m, non-blocking)
  14. Prop_GritBin_V5                 (1.12 x 0.74 x 0.82 m)

Coordinate Contract:
  - Pivot: exact (0, 0, 0) on ground center (min Z == 0.0).
  - Front: Blender -Y -> Unity +Z (axis_forward='-Z', axis_up='Y', bake_space_transform=True).
  - Blender 5.0: ALWAYS pass explicit profile=0.5 to bmesh.ops.bevel(...).
  - Normals: ALWAYS call bmesh.ops.recalc_face_normals(bm, faces=bm.faces) before export.

Run via:
  blender --background --python Tools/Blender/build_street_courtyard_v5.py -- --all --lookdev --lookdev-out <png>
"""

import argparse
import math
import os
import random
import sys
import bpy
import bmesh
from mathutils import Vector, Euler, Matrix

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import prop_v5_baker as baker

DEFAULT_OUT = os.path.join(
    REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "V5", "StreetCourtyard"
)
DEFAULT_LOOKDEV_OUT = os.path.join(REPO_ROOT, "Temp", "lookdev_03_street_courtyard_v5.png")
MAT_EXT = baker.MAT_EXT_V5
TILES = baker.EXT_V5_TILES


# ---------------------------------------------------------------------------
# Scene, Material & UV Helpers
# ---------------------------------------------------------------------------

def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_mat(name: str):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name=name)
        m.use_nodes = True
    return m


def assign_mat(obj, name: str = MAT_EXT):
    m = get_mat(name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(m)
    else:
        obj.data.materials[0] = m


def apply_cyl_atlas_uv(obj, tile_name: str, repeat_u: float = 1.0, flip_u: bool = False, pad: float = baker.UV_PAD):
    """Maps cylindrical/conical side walls cleanly into an atlas tile without horizontal stretching."""
    u0, v0, u1, v1 = baker.tile_uv_rect(TILES, tile_name, pad=pad)
    du = u1 - u0
    dv = v1 - v0
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv = bm.loops.layers.uv.verify()
    zs = [v.co.z for v in bm.verts]
    if not zs:
        bm.free()
        return
    min_z, max_z = min(zs), max(zs)
    sz = max(1e-4, max_z - min_z)
    for face in bm.faces:
        angs = []
        for loop in face.loops:
            co = loop.vert.co
            a = math.atan2(co.y, co.x)
            # Shift origin so seam sits on +Y (backside facing away from -Y front)
            u_raw = ((a - math.pi * 0.5) / (2.0 * math.pi)) % 1.0
            angs.append(u_raw)
        # Keep faces straddling the seam continuous by folding relative to first vertex
        a0 = angs[0]
        fixed = []
        for a in angs:
            d = a - a0
            if d > 0.5:
                a -= 1.0
            elif d < -0.5:
                a += 1.0
            fixed.append(a)
        for loop, u_raw in zip(face.loops, fixed):
            u_scaled = (u_raw * repeat_u) % 1.0 if repeat_u > 1.0 else max(0.0, min(1.0, u_raw))
            if repeat_u > 1.0:
                # Re-fold seam safely inside the tile
                u_scaled = max(0.0, min(1.0, u_raw * repeat_u - math.floor(fixed[0] * repeat_u)))
            if flip_u:
                u_scaled = 1.0 - u_scaled
            tz = max(0.0, min(1.0, (loop.vert.co.z - min_z) / sz))
            loop[uv].uv = (u0 + u_scaled * du, v0 + tz * dv)
    bm.to_mesh(mesh)
    bm.free()


def apply_face_fit_atlas_uv_obj(obj, tile_name: str, axis: str = "Y", flip_x: bool = False, rot90: bool = False):
    """Fits a planar graphic tile onto an object (supports optional 90-deg stripe rotation)."""
    if not rot90:
        baker.apply_face_fit_atlas_uv(obj, TILES, tile_name, axis=axis, flip_x=flip_x)
        return
    u0, v0, u1, v1 = baker.tile_uv_rect(TILES, tile_name, pad=baker.UV_PAD)
    du, dv = u1 - u0, v1 - v0
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv = bm.loops.layers.uv.verify()
    xs = [v.co.x for v in bm.verts]
    ys = [v.co.y for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    min_x, max_x = min(xs), max(xs)
    min_y, max_y = min(ys), max(ys)
    min_z, max_z = min(zs), max(zs)
    sx = max(1e-4, max_x - min_x)
    sy = max(1e-4, max_y - min_y)
    sz = max(1e-4, max_z - min_z)
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            if axis == "X":
                tx = (co.y - min_y) / sy
                tz = (co.z - min_z) / sz
            elif axis == "Z":
                tx = (co.x - min_x) / sx
                tz = (co.y - min_y) / sy
            else:
                tx = (co.x - min_x) / sx
                tz = (co.z - min_z) / sz
            if flip_x:
                tx = 1.0 - tx
            # Swap U/V for clean diagonal orientation on tall/wide hazard boards
            loop[uv].uv = (u0 + max(0.0, min(1.0, tz)) * du, v0 + max(0.0, min(1.0, tx)) * dv)
    bm.to_mesh(mesh)
    bm.free()


def apply_subrect_atlas_uv(obj, tile_name: str, su0: float, sv0: float, su1: float, sv1: float, axis: str = "Y"):
    """Maps faces cleanly into a sub-region of an atlas tile (e.g. seam-free placard quadrant)."""
    u0, v0, u1, v1 = baker.tile_uv_rect(TILES, tile_name, pad=baker.UV_PAD)
    du, dv = u1 - u0, v1 - v0
    au0, av0 = u0 + su0 * du, v0 + sv0 * dv
    au1, av1 = u0 + su1 * du, v0 + sv1 * dv
    adu, adv = au1 - au0, av1 - av0
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv = bm.loops.layers.uv.verify()
    xs = [v.co.x for v in bm.verts]
    ys = [v.co.y for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    min_x, sx = min(xs), max(1e-4, max(xs) - min(xs))
    min_y, sy = min(ys), max(1e-4, max(ys) - min(ys))
    min_z, sz = min(zs), max(1e-4, max(zs) - min(zs))
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            if axis == "X":
                tx, tz = (co.y - min_y) / sy, (co.z - min_z) / sz
            elif axis == "Z":
                tx, tz = (co.x - min_x) / sx, (co.y - min_y) / sy
            else:
                tx, tz = (co.x - min_x) / sx, (co.z - min_z) / sz
            loop[uv].uv = (au0 + max(0.0, min(1.0, tx)) * adu, av0 + max(0.0, min(1.0, tz)) * adv)
    bm.to_mesh(mesh)
    bm.free()


def make_striped_board(name, w, d, h, loc, n_u=1, n_v=1, flip_x=False, rot90=False, tile="SAFETY_ORANGE_STRIPE"):
    """Builds a clean flat warning board with tiled 1:1 square UV strips so 45-deg stripes never stretch."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()
    u0, v0, u1, v1 = baker.tile_uv_rect(TILES, tile, pad=baker.UV_PAD)
    du, dv = u1 - u0, v1 - v0
    hy = d * 0.5
    # Create n_u x n_v front/back quad grid so every cell holds one undistorted periodic tile
    for side in (-1, 1):
        y_face = side * hy
        for iu in range(n_u):
            tx0 = iu / n_u
            tx1 = (iu + 1) / n_u
            x0 = -w * 0.5 + tx0 * w
            x1 = -w * 0.5 + tx1 * w
            for iv in range(n_v):
                tz0 = iv / n_v
                tz1 = (iv + 1) / n_v
                z0 = -h * 0.5 + tz0 * h
                z1 = -h * 0.5 + tz1 * h
                if side == -1:
                    vs = [bm.verts.new((x0, y_face, z0)), bm.verts.new((x1, y_face, z0)),
                          bm.verts.new((x1, y_face, z1)), bm.verts.new((x0, y_face, z1))]
                else:
                    vs = [bm.verts.new((x1, y_face, z0)), bm.verts.new((x0, y_face, z0)),
                          bm.verts.new((x0, y_face, z1)), bm.verts.new((x1, y_face, z1))]
                f = bm.faces.new(vs)
                # Use safe full tile coordinates with matching orientation on front & back
                coords = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
                if flip_x and side == 1:
                    coords = [(1.0 - cu, cv) for cu, cv in coords]
                if rot90:
                    coords = [(cv, cu) for cu, cv in coords]
                for loop, (cu, cv) in zip(f.loops, coords):
                    loop[uv].uv = (u0 + cu * du, v0 + cv * dv)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_mat(obj, MAT_EXT)
    obj.location = Vector(loc)
    _set_smooth(obj, False)
    return obj


def _apply_tile(obj, tile: str, scale: float = 0.85):
    assign_mat(obj, MAT_EXT)
    baker.apply_box_atlas_uv(obj, TILES, tile, scale=scale)


def _set_smooth(obj, smooth: bool = False):
    for p in obj.data.polygons:
        p.use_smooth = smooth


# ---------------------------------------------------------------------------
# Mesh Primitives (Blender 5.0 Safe: explicit profile=0.5 + recalc normals)
# ---------------------------------------------------------------------------

def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), tile="GALV_WEATHERED",
             bevel=0.0, segs=1, smooth=False, uv_scale=0.85, face_fit=None, flip_x=False, rot90=False):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        max_b = min(size) * 0.42
        bmesh.ops.bevel(
            bm, geom=list(bm.edges), offset=min(bevel, max_b),
            segments=segs, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_mat(obj, MAT_EXT)
    if face_fit is not None:
        apply_face_fit_atlas_uv_obj(obj, tile, axis=face_fit, flip_x=flip_x, rot90=rot90)
    else:
        baker.apply_box_atlas_uv(obj, TILES, tile, scale=uv_scale)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    _set_smooth(obj, smooth)
    return obj


def make_cyl(name, r1, depth, segs=14, loc=(0, 0, 0), rot=(0, 0, 0),
             tile="GALV_WEATHERED", r2=None, smooth=True, cyl_uv=False, repeat_u=1.0, uv_scale=0.85):
    if r2 is None:
        r2 = r1
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=r1, radius2=r2, depth=depth,
    )
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_mat(obj, MAT_EXT)
    if cyl_uv:
        apply_cyl_atlas_uv(obj, tile, repeat_u=repeat_u)
    else:
        baker.apply_box_atlas_uv(obj, TILES, tile, scale=uv_scale)
    # Keep flat caps crisp before applying object rotation
    for p in obj.data.polygons:
        p.use_smooth = smooth and (abs(p.normal.z) < 0.72)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    return obj


def make_lathe(name, profile_rz, segs=14, loc=(0, 0, 0), rot=(0, 0, 0),
               tile="GALV_WEATHERED", smooth=True, cap_bottom=True, cap_top=True,
               cyl_uv=False, repeat_u=1.0, smooth_angle_deg=50.0):
    """Revolves a (radius, z) profile around local Z axis."""
    bm = bmesh.new()
    rings = []
    for r, z in profile_rz:
        rr = max(0.002, r)
        ring = []
        for s in range(segs):
            ang = 2.0 * math.pi * s / segs
            ring.append(bm.verts.new((rr * math.cos(ang), rr * math.sin(ang), z)))
        rings.append(ring)

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    if cap_bottom and profile_rz[0][0] > 0.001:
        bm.faces.new(list(reversed(rings[0])))
    if cap_top and profile_rz[-1][0] > 0.001:
        bm.faces.new(rings[-1])

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_mat(obj, MAT_EXT)
    if cyl_uv:
        apply_cyl_atlas_uv(obj, tile, repeat_u=repeat_u)
    else:
        baker.apply_box_atlas_uv(obj, TILES, tile, scale=0.88)
    cap_thresh = math.cos(math.radians(smooth_angle_deg))
    for p in obj.data.polygons:
        p.use_smooth = smooth and (abs(p.normal.z) < 0.88 or (p.area < 0.02 and abs(p.normal.z) < cap_thresh))
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    return obj


def make_tube_path(name, points, radius=0.02, segs=8, tile="GALV_WEATHERED", closed=False, smooth=True):
    pts = [Vector(p) for p in points]
    n_pts = len(pts)
    if n_pts < 2:
        return None
    bm = bmesh.new()
    rings = []
    prev_n = None
    for i, p in enumerate(pts):
        if closed:
            t = (pts[(i + 1) % n_pts] - pts[(i - 1) % n_pts]).normalized()
        elif i == 0:
            t = (pts[1] - pts[0]).normalized()
        elif i == n_pts - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t = (pts[i + 1] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized()
            t = (pts[i + 1] - pts[i]).normalized() if t.length < 1e-5 else t.normalized()
        if prev_n is None:
            ref = Vector((0, 0, 1)) if abs(t.z) < 0.85 else Vector((1, 0, 0))
            n_vec = t.cross(ref).normalized()
        else:
            n_vec = prev_n - t * prev_n.dot(t)
            if n_vec.length < 1e-5:
                ref = Vector((0, 0, 1)) if abs(t.z) < 0.85 else Vector((1, 0, 0))
                n_vec = t.cross(ref).normalized()
            else:
                n_vec.normalize()
        b_vec = t.cross(n_vec).normalized()
        prev_n = n_vec
        ring = []
        for s in range(segs):
            ang = 2.0 * math.pi * s / segs
            offset = (n_vec * math.cos(ang) + b_vec * math.sin(ang)) * radius
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)

    count = n_pts if closed else n_pts - 1
    for i in range(count):
        r0 = rings[i]
        r1 = rings[(i + 1) % n_pts]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    if not closed:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    _apply_tile(obj, tile, scale=0.88)
    _set_smooth(obj, smooth)
    return obj


def make_bar_between(name, p0, p1, thick=0.012, tile="GALV_WEATHERED", segs=4):
    """Lightweight square/tubular bar between two 3D points (segs=4 uses minimal tris for wire meshes)."""
    a, b = Vector(p0), Vector(p1)
    d = b - a
    length = d.length
    if length < 1e-4:
        return None
    if segs == 4:
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=Vector((thick, thick, length)), verts=bm.verts)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        _apply_tile(obj, tile, scale=0.85)
        obj.location = (a + b) * 0.5
        obj.rotation_euler = d.normalized().to_track_quat("Z", "Y").to_euler()
        _set_smooth(obj, False)
        return obj
    return make_tube_path(name, [a, b], radius=thick * 0.5, segs=segs, tile=tile, smooth=True)


def make_prism_y(name, pts_xz, depth_y, loc=(0, 0, 0), rot=(0, 0, 0), tile="CAST_IRON_DARK", bevel=0.0, smooth=False):
    """Extrudes a 2D (x, z) polygon symmetrically along local Y."""
    bm = bmesh.new()
    hy = depth_y * 0.5
    front = [bm.verts.new((px, -hy, pz)) for px, pz in pts_xz]
    back = [bm.verts.new((px, hy, pz)) for px, pz in pts_xz]
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    n = len(pts_xz)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((front[i], back[i], back[j], front[j]))
    if bevel > 0.0:
        bmesh.ops.bevel(
            bm, geom=list(bm.edges), offset=bevel,
            segments=1, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    _apply_tile(obj, tile, scale=0.88)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    _set_smooth(obj, smooth)
    return obj


def _ground_and_export(objs, out_dir: str, name: str):
    objs = [o for o in objs if o is not None]
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    active = bpy.context.view_layer.objects.active
    active.name = name
    active.data.name = name + "_Mesh"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Final outward normal verification & exact ground contact at min Z == 0.0
    bm = bmesh.new()
    bm.from_mesh(active.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if bm.verts:
        min_z = min(v.co.z for v in bm.verts)
        if abs(min_z) > 1e-5:
            bmesh.ops.translate(bm, verts=bm.verts, vec=Vector((0.0, 0.0, -min_z)))
    bm.to_mesh(active.data)
    bm.free()
    active.data.update()

    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")

    os.makedirs(out_dir, exist_ok=True)
    filepath = os.path.join(out_dir, f"{name}.fbx")
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        bake_space_transform=True,
        path_mode="AUTO",
    )
    dims = active.dimensions
    tris = sum(max(0, len(p.vertices) - 2) for p in active.data.polygons)
    print(f"[V5 STREET] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | tris={tris} | mats={len(active.data.materials)}")
    return tris


# ---------------------------------------------------------------------------
# 14 V5 Street & Courtyard Props
# ---------------------------------------------------------------------------

def build_street_trash_can(out_dir):
    """1. Typischer deutscher Straßen-Mülleimer am Pfosten (0.42 x 0.38 x 1.05 m)."""
    clear_scene()
    objs = []
    # Post sits slightly behind center so bin projects toward front -Y (total depth ~0.38 m)
    py = 0.105
    # Base anchor flange + bolts
    objs.append(make_cyl("BaseFlange", 0.088, 0.030, 12, (0, py, 0.015), tile="CAST_IRON_DARK"))
    for i in range(4):
        ang = math.pi * 0.25 + i * math.pi * 0.5
        objs.append(make_cyl(f"Bolt_{i}", 0.010, 0.018, 6, (math.cos(ang) * 0.065, py + math.sin(ang) * 0.065, 0.034), tile="GALV_WEATHERED", smooth=False))
    # Stand post + rounded top cap
    objs.append(make_cyl("PostCollar", 0.044, 0.055, 12, (0, py, 0.055), tile="CAST_IRON_DARK"))
    objs.append(make_cyl("Post", 0.031, 0.99, 12, (0, py, 0.525), tile="GALV_WEATHERED"))
    objs.append(make_cyl("PostCap", 0.036, 0.032, 12, (0, py, 1.034), r2=0.024, tile="CAST_IRON_DARK"))

    # Twin mounting brackets from post to bin
    for bz in (0.46, 0.80):
        objs.append(make_cyl(f"BracketRing_{bz:.2f}", 0.040, 0.042, 10, (0, py, bz), tile="CAST_IRON_DARK"))
        objs.append(make_box(f"BracketArm_{bz:.2f}", (0.14, 0.09, 0.042), (0, py - 0.045, bz), tile="CAST_IRON_DARK", bevel=0.005))

    # Rounded-rectangular German bin body (total depth ~0.38 m)
    by = -0.040
    objs.append(make_box("BinBase", (0.35, 0.24, 0.05), (0, by, 0.385), tile="CAST_IRON_DARK", bevel=0.012))
    objs.append(make_box("BinShellBack", (0.39, 0.035, 0.48), (0, by + 0.105, 0.64), tile="GALV_WEATHERED", bevel=0.010))
    objs.append(make_box("BinShellL", (0.035, 0.23, 0.48), (-0.178, by, 0.64), tile="GALV_WEATHERED", bevel=0.010))
    objs.append(make_box("BinShellR", (0.035, 0.23, 0.48), (0.178, by, 0.64), tile="GALV_WEATHERED", bevel=0.010))
    # Front wall below recessed disposal slot + deep dark interior cavity backing
    objs.append(make_box("BinInnerVoid", (0.33, 0.17, 0.44), (0, by + 0.022, 0.64), tile="TRASH_BAG_BLACK"))
    objs.append(make_box("BinFrontLow", (0.39, 0.032, 0.32), (0, by - 0.102, 0.56), tile="GALV_WEATHERED", bevel=0.010))
    # Bold German orange hazard/signal accent stripe across front & sides
    objs.append(make_striped_board("AccentBandF", 0.405, 0.018, 0.095, (0, by - 0.120, 0.58), n_u=4, n_v=1))
    objs.append(make_box("AccentBandL", (0.016, 0.235, 0.095), (-0.194, by, 0.58), tile="SAFETY_ORANGE_STRIPE", face_fit="X", rot90=True))
    objs.append(make_box("AccentBandR", (0.016, 0.235, 0.095), (0.194, by, 0.58), tile="SAFETY_ORANGE_STRIPE", face_fit="X", rot90=True))
    # Ribbed lower reinforcing rim & key lock nub on side
    objs.append(make_box("BottomLip", (0.41, 0.26, 0.035), (0, by, 0.41), tile="CAST_IRON_DARK", bevel=0.006))
    objs.append(make_cyl("LockNub", 0.018, 0.024, 8, (0.200, by - 0.03, 0.68), (0, math.pi * 0.5, 0), tile="CAST_IRON_DARK"))
    # Domed protective rain hood over front opening with cigarette extinguisher plate
    objs.append(make_box("HoodRim", (0.42, 0.275, 0.042), (0, by - 0.004, 0.895), tile="CAST_IRON_DARK", bevel=0.012))
    objs.append(make_box("HoodTop", (0.40, 0.255, 0.055), (0, by + 0.006, 0.935), (0.12, 0, 0), tile="CAST_IRON_DARK", bevel=0.018))
    objs.append(make_box("AshPlate", (0.14, 0.085, 0.016), (0, by - 0.085, 0.922), tile="GALV_WEATHERED", bevel=0.004))
    return _ground_and_export(objs, out_dir, "Prop_StreetTrashCan_V5")


def build_fire_hydrant_de(out_dir):
    """2. Deutscher Überflurhydrant nach DIN (Ø 0.38 x 0.94 m)."""
    clear_scene()
    objs = []
    # Main cast-iron anchor flange & bolt ring
    objs.append(make_cyl("BaseFlange", 0.165, 0.042, 14, (0, 0, 0.021), tile="CAST_IRON_DARK"))
    objs.append(make_cyl("BaseStep", 0.128, 0.038, 14, (0, 0, 0.058), tile="CAST_IRON_DARK"))
    for i in range(6):
        ang = 2.0 * math.pi * i / 6.0
        objs.append(make_cyl(f"BaseBolt_{i}", 0.013, 0.024, 6, (math.cos(ang) * 0.142, math.sin(ang) * 0.142, 0.048), tile="GALV_WEATHERED", smooth=False))

    # Iconic stepped DIN signal-red column body (lathe profile)
    prof = [
        (0.112, 0.07),
        (0.105, 0.20),
        (0.122, 0.22),
        (0.122, 0.255),
        (0.096, 0.275),
        (0.096, 0.50),
        (0.104, 0.52),
        (0.104, 0.69),
        (0.132, 0.715),
        (0.132, 0.750),
        (0.108, 0.775),
        (0.114, 0.81),
        (0.088, 0.855),
        (0.050, 0.875),
    ]
    objs.append(make_lathe("HydrantBody", prof, segs=16, tile="HYDRANT_SIGNAL_RED", smooth=True))
    # Dark neck flange & upper wrench operating cap (total H = 0.94 m)
    objs.append(make_cyl("TopCollar", 0.136, 0.026, 16, (0, 0, 0.732), tile="CAST_IRON_DARK"))
    objs.append(make_cyl("DomeCap", 0.076, 0.042, 12, (0, 0, 0.888), r2=0.058, tile="CAST_IRON_DARK"))
    objs.append(make_cyl("OpNut", 0.032, 0.046, 5, (0, 0, 0.917), tile="GALV_WEATHERED", smooth=False))

    # Two side C-Storz outlets (+X/-X) with coupling rings, caps & hanging chains (max span Ø 0.38 m)
    for sx in (-1, 1):
        ox = sx * 0.120
        objs.append(make_cyl(f"OutNeck_{sx}", 0.048, 0.068, 12, (ox, 0, 0.60), (0, sx * math.pi * 0.5, 0), tile="HYDRANT_SIGNAL_RED"))
        objs.append(make_cyl(f"OutStorz_{sx}", 0.056, 0.026, 12, (sx * 0.155, 0, 0.60), (0, sx * math.pi * 0.5, 0), tile="GALV_WEATHERED"))
        objs.append(make_cyl(f"OutCap_{sx}", 0.058, 0.030, 12, (sx * 0.175, 0, 0.60), (0, sx * math.pi * 0.5, 0), tile="CAST_IRON_DARK"))
        # Coupling lugs top & bottom on cap
        for dz in (-0.044, 0.044):
            objs.append(make_box(f"CapLug_{sx}_{dz:.2f}", (0.024, 0.022, 0.022), (sx * 0.180, 0, 0.60 + dz), tile="GALV_WEATHERED", bevel=0.003))
        # Hanging chain arc from neck ring down to cap center
        chain_pts = [
            (sx * 0.105, -0.042, 0.50),
            (sx * 0.145, -0.050, 0.45),
            (sx * 0.178, -0.030, 0.51),
            (sx * 0.186, 0.0, 0.585),
        ]
        objs.append(make_tube_path(f"CapChain_{sx}", chain_pts, radius=0.007, segs=6, tile="GALV_WEATHERED"))

    # Small front DIN cast ID badge + upper drainage recess
    objs.append(make_box("FrontBadge", (0.095, 0.024, 0.125), (0, -0.100, 0.41), tile="GALV_WEATHERED", bevel=0.004))
    objs.append(make_box("FrontBadgeInset", (0.072, 0.014, 0.098), (0, -0.108, 0.41), tile="CAST_IRON_DARK"))
    return _ground_and_export(objs, out_dir, "Prop_FireHydrant_DE_V5")


def build_glass_recycle_bank(out_dir):
    """3. 3er Altglas-Container-Insel: Weiß, Grün, Braun (4.10 x 1.35 x 1.62 m)."""
    clear_scene()
    objs = []
    # Classic rounded German Altglas bell-igloo profile (clean tris & non-robot silhouette!)
    igloo_prof = [
        (0.600, 0.00),
        (0.605, 0.14),
        (0.592, 0.62),
        (0.558, 1.02),
        (0.465, 1.28),
        (0.305, 1.44),
        (0.140, 1.50),
        (0.055, 1.52),
    ]
    specs = [
        (-1.38, "CLINIC_MED_WHITE", "Weiss"),
        (0.0, "GLASS_BANK_GREEN", "Gruen"),
        (1.38, "GLASS_BANK_BROWN", "Braun"),
    ]
    for cx, tile, label in specs:
        # Dark protective steel bottom skirt rim (no z-fighting waist band!)
        objs.append(make_cyl(f"Skirt_{label}", 0.614, 0.10, 12, (cx, 0, 0.05), tile="CAST_IRON_DARK"))
        dome = make_lathe(f"Dome_{label}", igloo_prof, segs=12, loc=(cx, 0, 0), tile=tile, smooth=True, smooth_angle_deg=72.0)
        if label == "Weiss":
            # Map clean seam-free white quadrant of CLINIC_MED_WHITE onto Weißglas dome
            apply_subrect_atlas_uv(dome, tile, 0.05, 0.05, 0.44, 0.44, axis="Y")
        objs.append(dome)
        # Front (-Y) and rear (+Y) bottle-drop portholes + tall recessed recycling chute frame (no robot face pareidolia!)
        for side_y in (-1, 1):
            # Subtle vertical center molding rib breaking symmetry above lower off-center badge
            objs.append(make_box(f"CenterSeam_{label}_{side_y}", (0.022, 0.018, 0.64), (cx, side_y * 0.592, 0.72), tile="CAST_IRON_DARK"))
            for ox in (-0.21, 0.21):
                py = side_y * 0.470
                tilt = side_y * 0.36
                objs.append(make_cyl(f"HoleRim_{label}_{side_y}_{ox:.2f}", 0.118, 0.052, 8, (cx + ox, py, 1.18), (math.pi * 0.5 + tilt, 0, 0), tile="GALV_WEATHERED"))
                objs.append(make_cyl(f"HoleDark_{label}_{side_y}_{ox:.2f}", 0.094, 0.040, 8, (cx + ox, py + side_y * 0.014, 1.18), (math.pi * 0.5 + tilt, 0, 0), tile="TRASH_BAG_BLACK"))
            # Small asymmetric inspection/sorting badge on lower-left corner + subtle emptying flap lip
            plac = make_box(f"Placard_{label}_{side_y}", (0.20, 0.020, 0.22), (cx - 0.22, side_y * 0.592, 0.46), tile="CAST_IRON_DARK")
            objs.append(plac)
            pin_tile = "SAFETY_ORANGE_STRIPE" if label == "Weiss" else "CLINIC_MED_WHITE"
            pin = make_box(f"PlacardIn_{label}_{side_y}", (0.15, 0.012, 0.16), (cx - 0.22, side_y * 0.602, 0.46), tile=pin_tile)
            if pin_tile == "CLINIC_MED_WHITE":
                apply_subrect_atlas_uv(pin, pin_tile, 0.05, 0.05, 0.44, 0.44, axis="Y")
            objs.append(pin)
        # Top crane lifting hook & base plate (H = 1.62 m)
        objs.append(make_box(f"HookPlate_{label}", (0.17, 0.17, 0.026), (cx, 0, 1.52), tile="CAST_IRON_DARK"))
        hook_pts = [(cx - 0.052, 0, 1.52), (cx - 0.052, 0, 1.595), (cx, 0, 1.612), (cx + 0.052, 0, 1.595), (cx + 0.052, 0, 1.52)]
        objs.append(make_tube_path(f"LiftHook_{label}", hook_pts, radius=0.015, segs=4, tile="GALV_WEATHERED", smooth=False))

    # Low galvanized side/corner bumper guard rails (lean 4-sided tubes, B = 4.10 x T = 1.35 m)
    for sx in (-1, 1):
        bx = sx * 2.025
        guard_pts = [
            (bx - sx * 0.04, -0.58, 0.02),
            (bx, -0.58, 0.34),
            (bx, 0.58, 0.34),
            (bx - sx * 0.04, 0.58, 0.02),
        ]
        objs.append(make_tube_path(f"GuardRail_{sx}", guard_pts, radius=0.025, segs=6, tile="GALV_WEATHERED"))
        for fy in (-0.58, 0.58):
            objs.append(make_box(f"GuardFoot_{sx}_{fy:.2f}", (0.10, 0.12, 0.032), (bx - sx * 0.02, fy, 0.016), tile="CAST_IRON_DARK"))
    objs.append(make_bar_between("RearCurb", (-2.00, 0.64, 0.055), (2.00, 0.64, 0.055), thick=0.07, tile="DB_RAIL_SLATE", segs=4))
    return _ground_and_export(objs, out_dir, "Prop_GlassRecycleBank_V5")


def build_litfass_column(out_dir):
    """4. Ikonische deutsche Litfaßsäule (Ø 1.32 x 3.05 m)."""
    clear_scene()
    objs = []
    # Stepped concrete/slate base plinth (z = 0..0.40)
    base_prof = [
        (0.615, 0.00),
        (0.615, 0.14),
        (0.575, 0.18),
        (0.575, 0.34),
        (0.600, 0.36),
        (0.600, 0.40),
        (0.545, 0.42),
    ]
    objs.append(make_lathe("LitfassBase", base_prof, segs=20, tile="DB_RAIL_SLATE", smooth=True))

    # Main poster drum with clean wrapped cylindrical UV into POSTER_LITFASS_FADED (repeat_u=2 so posters stay crisp!)
    objs.append(make_cyl(
        "PosterDrum", 0.54, 1.98, segs=20, loc=(0, 0, 1.41),
        tile="POSTER_LITFASS_FADED", smooth=True, cyl_uv=True, repeat_u=2.0,
    ))

    # Upper neck ring + iconic flared curved dark cast-iron cap dome + finial (Ø 1.32, H = 3.05 m)
    roof_prof = [
        (0.548, 2.38),
        (0.585, 2.41),
        (0.585, 2.46),
        (0.655, 2.48),
        (0.660, 2.525),
        (0.620, 2.575),
        (0.500, 2.665),
        (0.355, 2.755),
        (0.205, 2.835),
        (0.095, 2.890),
        (0.068, 2.945),
        (0.088, 2.965),
        (0.042, 3.015),
        (0.015, 3.050),
    ]
    objs.append(make_lathe("LitfassRoof", roof_prof, segs=20, tile="CAST_IRON_DARK", smooth=True, smooth_angle_deg=70.0))
    # Subtle scalloped vertical ribs around roof dome
    for i in range(8):
        ang = 2.0 * math.pi * i / 8.0
        ca, sa = math.cos(ang), math.sin(ang)
        pts = [
            (ca * 0.645, sa * 0.645, 2.53),
            (ca * 0.495, sa * 0.495, 2.668),
            (ca * 0.215, sa * 0.215, 2.838),
            (ca * 0.085, sa * 0.085, 2.895),
        ]
        objs.append(make_tube_path(f"RoofRib_{i}", pts, radius=0.013, segs=5, tile="CAST_IRON_DARK"))
    return _ground_and_export(objs, out_dir, "Prop_LitfassColumn_V5")


def build_parcel_locker(out_dir):
    """5. Gelbe deutsche Paketstation / Fachmodul (2.20 x 0.68 x 2.08 m)."""
    clear_scene()
    objs = []
    w, body_d, h_body = 2.16, 0.56, 1.82
    by = 0.06  # push cabinet slightly back so front canopy gives total depth 0.68 centered near 0

    # Recessed dark steel plinth base (z=0..0.12)
    objs.append(make_box("Plinth", (w - 0.06, body_d - 0.06, 0.12), (0, by + 0.01, 0.06), tile="CAST_IRON_DARK", bevel=0.010))
    # Main yellow corpus (z=0.12..1.94)
    objs.append(make_box("Body", (w, body_d, h_body), (0, by, 1.03), tile="GRIT_BIN_YELLOW", bevel=0.016))
    # Side vertical bumper moldings & top red German brand fascia strip
    for sx in (-1, 1):
        objs.append(make_box(f"SideTrim_{sx}", (0.045, body_d + 0.02, h_body + 0.04), (sx * (w * 0.5 - 0.01), by, 1.04), tile="CAST_IRON_DARK", bevel=0.008))
    objs.append(make_box("TopSignFascia", (w + 0.02, 0.09, 0.14), (0, by - body_d * 0.5 - 0.02, 1.89), tile="HYDRANT_SIGNAL_RED", bevel=0.008))
    # Protective overhanging weather canopy hood (extends forward to y = -0.34, top z = 2.08 m)
    objs.append(make_box("CanopyTop", (2.20, 0.68, 0.075), (0, 0.0, 2.035), (0.05, 0, 0), tile="CAST_IRON_DARK", bevel=0.012))
    objs.append(make_box("CanopyTrim", (2.18, 0.05, 0.055), (0, -0.315, 2.015), tile="GRIT_BIN_YELLOW", bevel=0.006))

    # Front compartment door layout (4 columns: L, Term, Mid-R, R)
    fy = by - body_d * 0.5 - 0.010
    col_specs = [
        (-0.80, 0.44, [(0.24, 0.22), (0.52, 0.28), (0.86, 0.34), (1.18, 0.22), (1.42, 0.18), (1.64, 0.18)]),
        (-0.30, 0.48, "TERMINAL"),
        (0.24, 0.50, [(0.28, 0.30), (0.66, 0.38), (1.02, 0.26), (1.28, 0.18), (1.48, 0.16), (1.66, 0.14)]),
        (0.79, 0.48, [(0.26, 0.26), (0.56, 0.26), (0.84, 0.24), (1.10, 0.20), (1.36, 0.24), (1.62, 0.20)]),
    ]
    for ci, (cx, cw, doors) in enumerate(col_specs):
        if doors == "TERMINAL":
            # Dark recessed kiosk terminal bezel, screen, visor, keypad shelf & parcel scanner slot
            objs.append(make_box("TermBezel", (cw, 0.042, 1.48), (cx, fy - 0.006, 0.98), tile="CAST_IRON_DARK", bevel=0.010))
            objs.append(make_box("TermVisor", (cw + 0.02, 0.13, 0.04), (cx, fy - 0.06, 1.54), (0.14, 0, 0), tile="CAST_IRON_DARK", bevel=0.006))
            objs.append(make_box("TermScreen", (0.34, 0.022, 0.28), (cx, fy - 0.024, 1.33), tile="DB_RAIL_SLATE", bevel=0.004))
            objs.append(make_box("TermKeypadShelf", (cw - 0.06, 0.11, 0.036), (cx, fy - 0.055, 1.07), (0.28, 0, 0), tile="GALV_WEATHERED", bevel=0.006))
            objs.append(make_box("TermCardSlot", (0.14, 0.028, 0.075), (cx + 0.11, fy - 0.026, 0.94), tile="GALV_WEATHERED", bevel=0.004))
            objs.append(make_box("TermScanner", (0.16, 0.028, 0.10), (cx - 0.09, fy - 0.026, 0.94), tile="TRASH_BAG_BLACK", bevel=0.004))
            # Small lower service hatch doors
            for dz, dh in ((0.40, 0.34), (0.72, 0.22)):
                objs.append(make_box(f"TermDoor_{dz:.2f}", (cw - 0.04, 0.022, dh - 0.02), (cx, fy - 0.018, dz), tile="GRIT_BIN_YELLOW", bevel=0.006))
        else:
            for di, (dz, dh) in enumerate(doors):
                objs.append(make_box(f"Door_{ci}_{di}", (cw - 0.024, 0.024, dh - 0.020), (cx, fy - 0.006, dz), tile="GRIT_BIN_YELLOW", bevel=0.006))
                # Subtle dark seam recessed pull edge / lock dot
                objs.append(make_box(f"Lock_{ci}_{di}", (0.020, 0.014, 0.042), (cx + cw * 0.36, fy - 0.020, dz), tile="CAST_IRON_DARK"))
    # Rear service access rib seams so 360-degree view isn't blank
    for rx in (-0.54, 0.0, 0.54):
        objs.append(make_box(f"RearSeam_{rx:.2f}", (0.032, 0.022, h_body - 0.12), (rx, by + body_d * 0.5 + 0.005, 1.03), tile="CAST_IRON_DARK"))
    return _ground_and_export(objs, out_dir, "Prop_ParcelLockerTicket_V5")


def build_construction_barrier_set(out_dir):
    """6. Baustellen-Absperrgitter mit 2 Warnbaken + Querschranke (2.65 x 0.62 x 1.14 m)."""
    clear_scene()
    objs = []
    # Two heavy TL rubber bases (width 0.36, depth 0.62)
    for bx in (-1.08, 1.08):
        objs.append(make_box(f"RubFoot_{bx:.2f}", (0.36, 0.62, 0.095), (bx, 0, 0.0475), tile="CAST_IRON_DARK", bevel=0.020))
        objs.append(make_box(f"RubStep_{bx:.2f}", (0.28, 0.48, 0.045), (bx, 0, 0.112), tile="CAST_IRON_DARK", bevel=0.012))
        objs.append(make_box(f"FootSocket_{bx:.2f}", (0.10, 0.10, 0.08), (bx, 0, 0.155), tile="GALV_WEATHERED", bevel=0.006))
        # Vertical steel post behind warning beacon plate
        objs.append(make_cyl(f"BakePost_{bx:.2f}", 0.024, 0.90, 8, (bx, 0.02, 0.56), tile="GALV_WEATHERED"))
        # StVO 605 warning beacon body (crisp square-tiled 45-deg orange-white stripes!)
        objs.append(make_box(f"BakeCore_{bx:.2f}", (0.26, 0.032, 0.84), (bx, 0, 0.57), tile="CAST_IRON_DARK", bevel=0.005))
        objs.append(make_striped_board(f"BakeFaces_{bx:.2f}", 0.23, 0.042, 0.79, (bx, 0, 0.57), n_u=1, n_v=3, rot90=True))
        # Amber beacon warning lamp on top (H = 1.14 m!)
        objs.append(make_box(f"LampCase_{bx:.2f}", (0.15, 0.095, 0.11), (bx, 0, 1.035), tile="FORKLIFT_AMBER", bevel=0.014))
        objs.append(make_cyl(f"LampLens_{bx:.2f}", 0.056, 0.10, 12, (bx, 0, 1.084), (math.pi * 0.5, 0, 0), tile="HYDRANT_SIGNAL_RED"))
        objs.append(make_cyl(f"LampRing_{bx:.2f}", 0.062, 0.022, 12, (bx, -0.044, 1.084), (math.pi * 0.5, 0, 0), tile="CAST_IRON_DARK"))

    # Spanning red-white striped crossbar plank (B = 2.65 m, 12 square-tiled segments for razor-sharp 45-deg stripes!)
    objs.append(make_box("BarCore", (2.65, 0.038, 0.24), (0, -0.035, 0.81), tile="CAST_IRON_DARK", bevel=0.006))
    objs.append(make_striped_board("BarStripes", 2.61, 0.052, 0.205, (0, -0.035, 0.81), n_u=12, n_v=1, rot90=False))
    # Lower tubular barrier knee rail + clamping collars
    objs.append(make_bar_between("LowerRail", (-1.30, 0.02, 0.36), (1.30, 0.02, 0.36), thick=0.038, tile="GALV_WEATHERED", segs=8))
    for bx in (-1.08, 1.08):
        objs.append(make_box(f"ClampTop_{bx:.2f}", (0.10, 0.10, 0.08), (bx, -0.015, 0.81), tile="GALV_WEATHERED", bevel=0.005))
        objs.append(make_box(f"ClampLow_{bx:.2f}", (0.09, 0.09, 0.07), (bx, 0.02, 0.36), tile="CAST_IRON_DARK", bevel=0.005))
    return _ground_and_export(objs, out_dir, "Prop_ConstructionBarrierSet_V5")


def build_traffic_cones_cluster(out_dir):
    """7. 4 Pylonen/Leitkegel: 3 stehend, 1 umgekippt (1.25 x 1.05 x 0.55 m, Non-Blocking)."""
    clear_scene()
    objs = []

    def _make_single_cone(tag, loc, rot=(0, 0, 0)):
        parts = []
        # Heavy square rubber base (0.29 x 0.29 x 0.042) with tapered top shoulder
        parts.append(make_box(f"{tag}_Base", (0.29, 0.29, 0.042), (0, 0, 0.021), tile="CAST_IRON_DARK", bevel=0.010))
        parts.append(make_cyl(f"{tag}_Collar", 0.118, 0.030, 12, (0, 0, 0.052), r2=0.105, tile="CAST_IRON_DARK"))
        # Striped reflective cone body with cylindrical UV into SAFETY_ORANGE_STRIPE
        parts.append(make_cyl(
            f"{tag}_Cone", 0.102, 0.485, 14, (0, 0, 0.302), r2=0.032,
            tile="SAFETY_ORANGE_STRIPE", smooth=True, cyl_uv=True, repeat_u=1.0,
        ))
        # Subtle dark rubber top bore collar lip
        parts.append(make_cyl(f"{tag}_TopLip", 0.036, 0.018, 12, (0, 0, 0.541), r2=0.030, tile="CAST_IRON_DARK"))
        # Apply cluster placement transform explicitly (never rely on lazy matrix_world!)
        mat_xform = Matrix.Translation(Vector(loc)) @ Euler(rot, "XYZ").to_matrix().to_4x4()
        for p in parts:
            local_mat = Matrix.Translation(p.location.copy()) @ p.rotation_euler.to_matrix().to_4x4()
            p.matrix_world = mat_xform @ local_mat
        return parts

    objs.extend(_make_single_cone("Cone0", (-0.42, -0.14, 0.0), (0.0, 0.0, 0.24)))
    objs.extend(_make_single_cone("Cone1", (-0.12, 0.34, 0.0), (0.0, 0.0, -0.35)))
    objs.extend(_make_single_cone("Cone2", (0.42, 0.20, 0.0), (0.0, 0.0, 0.72)))
    # Tipped cone clearly separated and lying naturally on its side with exact Z == 0.0 contact
    tipped = _make_single_cone("ConeTipped", (0.14, -0.32, 0.0), (0.0, math.pi * 0.5 + 0.19, 0.42))
    bpy.context.view_layer.update()
    t_min_z = min((p.matrix_world @ v.co).z for p in tipped for v in p.data.vertices)
    for p in tipped:
        p.matrix_world.translation.z -= t_min_z
    objs.extend(tipped)
    return _ground_and_export(objs, out_dir, "Prop_TrafficConesCluster_V5")


def build_cable_spool(out_dir):
    """8. Große Holz-Kabeltrommel (Ø 1.38 x B 0.88 x H 1.38 m)."""
    clear_scene()
    objs = []
    r_flange = 0.69
    w_total = 0.88
    fl_t = 0.085
    cx_off = (w_total - fl_t) * 0.5  # +-0.3975 -> exact outer width 0.88

    # Two thick raw timber flanges rolling on YZ plane (axle along X)
    for sx in (-1, 1):
        fx = sx * cx_off
        objs.append(make_cyl(f"Flange_{sx}", r_flange - 0.012, fl_t, 18, (fx, 0, r_flange), (0, math.pi * 0.5, 0), tile="WOOD_SPOOL_RAW", smooth=True))
        objs.append(make_cyl(f"HubPlate_{sx}", 0.185, 0.020, 10, (fx + sx * (fl_t * 0.5 + 0.004), 0, r_flange), (0, math.pi * 0.5, 0), tile="CAST_IRON_DARK"))
        objs.append(make_cyl(f"SpindleHole_{sx}", 0.068, 0.030, 8, (fx + sx * (fl_t * 0.5 + 0.006), 0, r_flange), (0, math.pi * 0.5, 0), tile="TRASH_BAG_BLACK"))
        for i in range(6):
            ang = 2.0 * math.pi * i / 6.0 + 0.25
            by = math.cos(ang) * 0.34
            bz = r_flange + math.sin(ang) * 0.34
            objs.append(make_cyl(f"TieBolt_{sx}_{i}", 0.028, 0.020, 6, (fx + sx * (fl_t * 0.5 + 0.004), by, bz), (0, math.pi * 0.5, 0), tile="CAST_IRON_DARK", smooth=False))
        rim_r = r_flange - 0.010
        pts = [(fx, rim_r * math.cos(2 * math.pi * k / 18), r_flange + rim_r * math.sin(2 * math.pi * k / 18)) for k in range(18)]
        objs.append(make_tube_path(f"RimBand_{sx}", pts, radius=0.012, segs=4, tile="CAST_IRON_DARK", closed=True, smooth=False))

    # Ribbed coiled heavy dark earth cable drum between flanges (10 turns, crisp 16-seg lathe)
    inner_w = w_total - 2.0 * fl_t
    n_turns = 10
    prof_cable = []
    for i in range(n_turns):
        t0 = -inner_w * 0.5 + (i / n_turns) * inner_w
        tm = -inner_w * 0.5 + ((i + 0.5) / n_turns) * inner_w
        t1 = -inner_w * 0.5 + ((i + 1.0) / n_turns) * inner_w
        r_var = 0.525 + 0.012 * math.sin(i * 1.9)
        if i == 0:
            prof_cable.append((r_var - 0.030, t0))
        prof_cable.append((r_var + 0.008, tm))
        prof_cable.append((r_var - 0.024, t1))
    cable = make_lathe("CoiledCable", prof_cable, segs=16, loc=(0, 0, r_flange), rot=(0, math.pi * 0.5, 0), tile="TRASH_BAG_BLACK", smooth=True, cap_bottom=True, cap_top=True)
    objs.append(cable)

    # Loose heavy cable stub tucked cleanly inside outer flange span
    tail_pts = [
        (-0.22, -0.50, r_flange - 0.08),
        (-0.29, -0.56, 0.36),
        (-0.32, -0.52, 0.14),
        (-0.34, -0.42, 0.045),
    ]
    objs.append(make_tube_path("CableTail", tail_pts, radius=0.024, segs=6, tile="CAST_IRON_DARK"))
    return _ground_and_export(objs, out_dir, "Prop_CableSpool_V5")


def build_mesh_cage_box(out_dir):
    """9. Industrie-Gitterbox im DB-Stil mit gestapelten Kisten (1.24 x 0.84 x 0.98 m)."""
    clear_scene()
    objs = []
    w, d, h = 1.24, 0.84, 0.98
    hx, hy = w * 0.5, d * 0.5
    z_floor = 0.13

    # 4 corner steel box feet + base perimeter rails (clean crisp frames, no excess bevel tris!)
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(make_box(f"Foot_{sx}_{sy}", (0.14, 0.14, 0.11), (sx * (hx - 0.07), sy * (hy - 0.07), 0.055), tile="DB_RAIL_SLATE"))
            objs.append(make_box(f"CornerPost_{sx}_{sy}", (0.048, 0.048, h - 0.06), (sx * (hx - 0.024), sy * (hy - 0.024), (h + 0.06) * 0.5), tile="DB_RAIL_SLATE"))
    for sy in (-1, 1):
        objs.append(make_box(f"BaseBeamY_{sy}", (w, 0.06, 0.05), (0, sy * (hy - 0.03), 0.125), tile="DB_RAIL_SLATE"))
        objs.append(make_box(f"TopRailY_{sy}", (w, 0.048, 0.045), (0, sy * (hy - 0.024), h - 0.022), tile="DB_RAIL_SLATE"))
        objs.append(make_box(f"MidRailY_{sy}", (w, 0.036, 0.038), (0, sy * (hy - 0.020), 0.56), tile="DB_RAIL_SLATE"))
    for sx in (-1, 1):
        objs.append(make_box(f"BaseBeamX_{sx}", (0.06, d, 0.05), (sx * (hx - 0.03), 0, 0.125), tile="DB_RAIL_SLATE"))
        objs.append(make_box(f"TopRailX_{sx}", (0.048, d, 0.045), (sx * (hx - 0.024), 0, h - 0.022), tile="DB_RAIL_SLATE"))
        objs.append(make_box(f"MidRailX_{sx}", (0.036, d, 0.038), (sx * (hx - 0.020), 0, 0.56), tile="DB_RAIL_SLATE"))

    # Timber floor planks inside bottom frame
    for pi in range(5):
        py = -hy + 0.095 + pi * 0.162
        objs.append(make_box(f"FloorPlank_{pi}", (w - 0.08, 0.145, 0.028), (0, py, z_floor + 0.015), tile="WOOD_SPOOL_RAW"))

    # Open see-through wire lattice on all 4 sides (lean crisp bars)
    for sy in (-1, 1):
        yy = sy * (hy - 0.022)
        for i in range(7):
            xx = -hx + 0.14 + i * ((w - 0.28) / 6.0)
            objs.append(make_bar_between(f"MeshY_V_{sy}_{i}", (xx, yy, z_floor + 0.02), (xx, yy, h - 0.03), 0.010, "GALV_WEATHERED", 4))
        for z_m in (0.34, 0.76):
            objs.append(make_bar_between(f"MeshY_H_{sy}_{z_m:.2f}", (-hx + 0.03, yy, z_m), (hx - 0.03, yy, z_m), 0.010, "GALV_WEATHERED", 4))
    for sx in (-1, 1):
        xx = sx * (hx - 0.022)
        for i in range(5):
            yy = -hy + 0.14 + i * ((d - 0.28) / 4.0)
            objs.append(make_bar_between(f"MeshX_V_{sx}_{i}", (xx, yy, z_floor + 0.02), (xx, yy, h - 0.03), 0.010, "GALV_WEATHERED", 4))
        for z_m in (0.34, 0.76):
            objs.append(make_bar_between(f"MeshX_H_{sx}_{z_m:.2f}", (xx, -hy + 0.03, z_m), (xx, hy - 0.03, z_m), 0.010, "GALV_WEATHERED", 4))

    # Front Klappfront latch bars + flush seam-free DB stencil plates
    for lx in (-0.36, 0.36):
        objs.append(make_box(f"FrontLatch_{lx:.2f}", (0.045, 0.030, 0.11), (lx, -hy - 0.002, 0.62), tile="CAST_IRON_DARK"))
    db_f = make_box("DbPlate", (0.22, 0.014, 0.15), (-0.36, -hy - 0.002, 0.35), tile="CLINIC_MED_WHITE")
    apply_subrect_atlas_uv(db_f, "CLINIC_MED_WHITE", 0.05, 0.05, 0.44, 0.44, axis="Y")
    objs.append(db_f)
    db_r = make_box("DbPlateR", (0.014, 0.19, 0.14), (hx + 0.001, -0.18, 0.35), tile="CLINIC_MED_WHITE")
    apply_subrect_atlas_uv(db_r, "CLINIC_MED_WHITE", 0.05, 0.05, 0.44, 0.44, axis="X")
    objs.append(db_r)

    # Stacked cargo crates/boxes sitting inside the open mesh cage
    objs.append(make_box("CrateWood1", (0.50, 0.44, 0.36), (-0.26, 0.06, z_floor + 0.21), (0, 0, 0.08), tile="WOOD_SPOOL_RAW", bevel=0.010))
    objs.append(make_box("CrateTarp", (0.44, 0.56, 0.30), (0.28, -0.02, z_floor + 0.18), (0, 0, -0.11), tile="TARP_CANVAS_FADED", bevel=0.014))
    objs.append(make_box("CrateAmber", (0.38, 0.34, 0.26), (-0.18, 0.04, z_floor + 0.52), (0, 0, -0.22), tile="FORKLIFT_AMBER", bevel=0.010))
    objs.append(make_box("CrateTopSmall", (0.32, 0.28, 0.22), (0.24, 0.08, z_floor + 0.44), (0, 0, 0.16), tile="WOOD_SPOOL_RAW", bevel=0.008))
    return _ground_and_export(objs, out_dir, "Prop_MeshCageBox_V5")


def build_pallet_jack(out_dir):
    """10. Hand-Hubwagen mit Euro-Palette & Stapelboxen (L 1.58 x B 0.86 x H 1.18 m)."""
    clear_scene()
    objs = []
    # Forks point toward front -Y; hydraulic pump & tiller handle at rear +Y
    # Two forged amber steel fork tines (span ~0.54 wide, length 1.10 from y=-0.78..0.32)
    for sx in (-1, 1):
        fx = sx * 0.19
        objs.append(make_box(f"Fork_{sx}", (0.16, 1.08, 0.052), (fx, -0.24, 0.082), tile="FORKLIFT_AMBER", bevel=0.008))
        # Tapered nose entry wedge
        objs.append(make_box(f"ForkTip_{sx}", (0.15, 0.10, 0.036), (fx, -0.78, 0.072), (0.14, 0, 0), tile="FORKLIFT_AMBER", bevel=0.006))
        # Front steel/dark load rollers recessed near fork tips
        objs.append(make_cyl(f"LoadWheel_{sx}", 0.044, 0.072, 12, (fx, -0.66, 0.044), (0, math.pi * 0.5, 0), tile="CAST_IRON_DARK"))
        # Rear fork shoulder upright
        objs.append(make_box(f"Shoulder_{sx}", (0.16, 0.09, 0.28), (fx, 0.31, 0.21), tile="FORKLIFT_AMBER", bevel=0.008))
    objs.append(make_box("ShoulderBridge", (0.56, 0.12, 0.22), (0, 0.32, 0.21), tile="FORKLIFT_AMBER", bevel=0.010))

    # Rear hydraulic pump housing + galvanized piston ram + twin steer wheels at y=0.52
    objs.append(make_cyl("PumpCyl", 0.068, 0.32, 12, (0, 0.50, 0.25), tile="CAST_IRON_DARK"))
    objs.append(make_cyl("PistonRam", 0.034, 0.14, 10, (0, 0.50, 0.44), tile="GALV_WEATHERED"))
    objs.append(make_box("PumpHead", (0.18, 0.16, 0.11), (0, 0.48, 0.12), tile="FORKLIFT_AMBER", bevel=0.010))
    for sx in (-1, 1):
        objs.append(make_cyl(f"SteerWheel_{sx}", 0.085, 0.052, 14, (sx * 0.115, 0.52, 0.085), (0, math.pi * 0.5, 0), tile="CAST_IRON_DARK"))

    # Angled operator tiller arm + triangular D-grip handle reaching exact L=1.58, H=1.18 m
    objs.append(make_bar_between("TillerStemL", (-0.04, 0.51, 0.28), (-0.06, 0.68, 0.96), 0.028, "CAST_IRON_DARK", 6))
    objs.append(make_bar_between("TillerStemR", (0.04, 0.51, 0.28), (0.06, 0.68, 0.96), 0.028, "CAST_IRON_DARK", 6))
    handle_pts = [
        (-0.06, 0.68, 0.96),
        (-0.15, 0.72, 1.08),
        (-0.12, 0.73, 1.163),
        (0.12, 0.73, 1.163),
        (0.15, 0.72, 1.08),
        (0.06, 0.68, 0.96),
    ]
    objs.append(make_tube_path("TillerHandle", handle_pts, radius=0.017, segs=6, tile="CAST_IRON_DARK"))
    objs.append(make_bar_between("ReleaseLever", (-0.09, 0.70, 1.09), (0.09, 0.70, 1.09), 0.012, "HYDRANT_SIGNAL_RED", 4))

    # Euro-pallet sitting cleanly on forks (width B = 0.86 m x length 1.14 m, z=0.11..0.24)
    pz0 = 0.11
    for bx in (-0.36, 0.0, 0.36):
        objs.append(make_box(f"PalRun_{bx:.2f}", (0.12, 1.12, 0.024), (bx, -0.22, pz0 + 0.012), tile="WOOD_SPOOL_RAW", bevel=0.003))
        for by in (-0.70, -0.22, 0.24):
            objs.append(make_box(f"PalBlk_{bx:.2f}_{by:.2f}", (0.12, 0.14, 0.078), (bx, by, pz0 + 0.063), tile="WOOD_SPOOL_RAW", bevel=0.004))
    for i in range(6):
        py = -0.71 + i * 0.194
        objs.append(make_box(f"PalDeck_{i}", (0.86, 0.14, 0.026), (0, py, pz0 + 0.115), tile="WOOD_SPOOL_RAW", bevel=0.003))

    # Stacked cargo crates/boxes strapped neatly on pallet
    z_top = pz0 + 0.128
    objs.append(make_box("CargoBaseA", (0.76, 0.56, 0.36), (0.0, -0.44, z_top + 0.18), tile="TARP_CANVAS_FADED", bevel=0.012))
    objs.append(make_box("CargoBaseB", (0.74, 0.44, 0.30), (0.01, 0.08, z_top + 0.15), (0, 0, 0.04), tile="WOOD_SPOOL_RAW", bevel=0.010))
    objs.append(make_box("CargoTop", (0.52, 0.42, 0.26), (-0.06, -0.34, z_top + 0.49), (0, 0, -0.08), tile="DB_RAIL_SLATE", bevel=0.008))
    objs.append(make_box("CargoTopBand", (0.54, 0.44, 0.030), (-0.06, -0.34, z_top + 0.58), (0, 0, -0.08), tile="CAST_IRON_DARK"))
    # Subtle dark strapping bands around lower crate
    for sx in (-0.22, 0.22):
        objs.append(make_box(f"Strap_{sx:.2f}", (0.025, 0.58, 0.375), (sx, -0.44, z_top + 0.18), tile="CAST_IRON_DARK"))
    return _ground_and_export(objs, out_dir, "Prop_PalletJack_V5")


def build_forklift(out_dir):
    """11. Kompakter Industrie-Gabelstapler als starke Hof-Deckung (1.18 x 2.85 x 2.18 m, ~1400-1800 Tris)."""
    clear_scene()
    objs = []
    # Oriented with forks extending forward along -Y (Unity +Z), counterweight at +Y

    # Sculpted curved counterweight profile (extruded along X -> bevelled industrial rear!)
    cw_pts_xz = [
        (0.08, 0.30),
        (0.92, 0.30),
        (1.04, 0.46),
        (1.06, 0.88),
        (0.96, 1.10),
        (0.54, 1.14),
        (0.42, 0.90),
        (0.08, 0.52),
    ]
    # Rotate extruded prism so profile runs along Y-Z and spans X
    cw = make_prism_y("Counterweight", cw_pts_xz, depth_y=1.10, loc=(0, 0.24, 0), rot=(0, 0, math.pi * 0.5), tile="FORKLIFT_AMBER", bevel=0.035, smooth=False)
    objs.append(cw)
    # Dark rear bumper skirt & exhaust/vent louvers (lean crisp boxes — no excess micro-bevels!)
    objs.append(make_box("RearBumper", (1.10, 0.22, 0.18), (0, 1.19, 0.36), tile="CAST_IRON_DARK"))
    for vz in (0.64, 0.74, 0.84):
        objs.append(make_box(f"RearVent_{vz:.2f}", (0.64, 0.04, 0.045), (0, 1.29, vz), tile="CAST_IRON_DARK"))
    # Rear red tail lights
    for sx in (-1, 1):
        objs.append(make_box(f"TailLight_{sx}", (0.14, 0.04, 0.075), (sx * 0.40, 1.24, 1.00), tile="HYDRANT_SIGNAL_RED"))

    # Main lower chassis deck, side steps & front wheel fender arches
    objs.append(make_box("ChassisFloor", (1.06, 1.08, 0.16), (0, -0.02, 0.36), tile="CAST_IRON_DARK"))
    for sx in (-1, 1):
        objs.append(make_box(f"SideSkirt_{sx}", (0.14, 0.96, 0.24), (sx * 0.49, 0.05, 0.46), tile="FORKLIFT_AMBER"))
        objs.append(make_box(f"StepPlate_{sx}", (0.16, 0.42, 0.035), (sx * 0.50, 0.0, 0.42), tile="GALV_WEATHERED"))
        objs.append(make_box(f"FrontFender_{sx}", (0.28, 0.62, 0.12), (sx * 0.44, -0.34, 0.64), tile="FORKLIFT_AMBER", bevel=0.018))
    # Front dashboard cowling + steering column + steering wheel + hydraulic levers
    objs.append(make_box("DashCowl", (0.98, 0.34, 0.52), (0, -0.32, 0.78), (0.14, 0, 0), tile="FORKLIFT_AMBER", bevel=0.020))
    objs.append(make_box("DashPanel", (0.58, 0.16, 0.12), (0, -0.22, 1.06), (0.35, 0, 0), tile="CAST_IRON_DARK"))
    objs.append(make_cyl("SteerCol", 0.032, 0.38, 6, (0, -0.18, 1.18), (-0.42, 0, 0), tile="CAST_IRON_DARK"))
    sw_pts = [(0.175 * math.cos(2 * math.pi * k / 10), -0.09 + 0.175 * math.sin(2 * math.pi * k / 10) * 0.88, 1.34 + 0.175 * math.sin(2 * math.pi * k / 10) * 0.44) for k in range(10)]
    objs.append(make_tube_path("SteerWheel", sw_pts, radius=0.016, segs=4, tile="TRASH_BAG_BLACK", closed=True, smooth=False))
    for i, lx in enumerate((0.20, 0.27, 0.34)):
        objs.append(make_bar_between(f"Lever_{i}", (lx, -0.22, 1.04), (lx, -0.16, 1.24 + i * 0.02), 0.014, "CAST_IRON_DARK", 4))
        objs.append(make_box(f"Knob_{i}", (0.032, 0.032, 0.032), (lx, -0.155, 1.25 + i * 0.02), tile="HYDRANT_SIGNAL_RED" if i == 0 else "TRASH_BAG_BLACK"))

    # Operator bucket seat resting on engine hood
    objs.append(make_box("EngineHood", (0.72, 0.62, 0.14), (0, 0.38, 0.96), tile="CAST_IRON_DARK"))
    objs.append(make_box("SeatBase", (0.44, 0.44, 0.10), (0, 0.38, 1.07), tile="TRASH_BAG_BLACK", bevel=0.018))
    objs.append(make_box("SeatBack", (0.42, 0.11, 0.44), (0, 0.56, 1.30), (-0.16, 0, 0), tile="TRASH_BAG_BLACK", bevel=0.018))

    # 4 Industrial treaded wheels (front drive Ø 0.56, rear steer Ø 0.44; outer width B = 1.17 m)
    def _make_wheel(tag, x, y, outer_r, width):
        parts = [
            make_cyl(f"{tag}_Tire", outer_r, width, 12, (x, y, outer_r), (0, math.pi * 0.5, 0), tile="TRASH_BAG_BLACK", smooth=True),
            make_cyl(f"{tag}_Rim", outer_r * 0.58, width + 0.016, 10, (x, y, outer_r), (0, math.pi * 0.5, 0), tile="GALV_WEATHERED", smooth=True),
            make_cyl(f"{tag}_Hub", outer_r * 0.24, width + 0.036, 6, (x, y, outer_r), (0, math.pi * 0.5, 0), tile="CAST_IRON_DARK", smooth=False),
        ]
        return parts

    objs.extend(_make_wheel("WheelFL", -0.46, -0.34, 0.28, 0.22))
    objs.extend(_make_wheel("WheelFR", 0.46, -0.34, 0.28, 0.22))
    objs.extend(_make_wheel("WheelRL", -0.44, 0.88, 0.22, 0.18))
    objs.extend(_make_wheel("WheelRR", 0.44, 0.88, 0.22, 0.18))

    # Overhead safety cage (Fahrerschutz-Käfigdach, height 2.08 + beacon -> 2.18 m)
    for sx in (-1, 1):
        objs.append(make_bar_between(f"CageFront_{sx}", (sx * 0.46, -0.34, 0.94), (sx * 0.43, -0.06, 2.06), 0.046, "CAST_IRON_DARK", 4))
        objs.append(make_bar_between(f"CageRear_{sx}", (sx * 0.46, 0.82, 1.08), (sx * 0.43, 0.72, 2.06), 0.046, "CAST_IRON_DARK", 4))
        objs.append(make_bar_between(f"CageTopSide_{sx}", (sx * 0.43, -0.08, 2.06), (sx * 0.43, 0.74, 2.06), 0.048, "CAST_IRON_DARK", 4))
    for gy in (-0.06, 0.14, 0.34, 0.54, 0.72):
        objs.append(make_bar_between(f"CageCross_{gy:.2f}", (-0.43, gy, 2.06), (0.43, gy, 2.06), 0.032, "CAST_IRON_DARK", 4))
    for gx in (-0.22, 0.0, 0.22):
        objs.append(make_bar_between(f"CageLong_{gx:.2f}", (gx, -0.06, 2.06), (gx, 0.72, 2.06), 0.024, "CAST_IRON_DARK", 4))
    # Rear roof warning strobe beacon (exact H = 2.18 m) + twin front work headlights
    objs.append(make_cyl("BeaconBase", 0.052, 0.036, 8, (0, 0.66, 2.095), tile="CAST_IRON_DARK"))
    objs.append(make_cyl("BeaconLens", 0.044, 0.072, 8, (0, 0.66, 2.144), r2=0.034, tile="HYDRANT_SIGNAL_RED"))
    for sx in (-1, 1):
        objs.append(make_box(f"HeadLight_{sx}", (0.11, 0.08, 0.08), (sx * 0.38, -0.10, 1.98), tile="CAST_IRON_DARK"))
        hl = make_box(f"HeadLens_{sx}", (0.08, 0.02, 0.055), (sx * 0.38, -0.142, 1.98), tile="CLINIC_MED_WHITE")
        apply_subrect_atlas_uv(hl, "CLINIC_MED_WHITE", 0.05, 0.05, 0.44, 0.44, axis="Y")
        objs.append(hl)

    # Twin-stage front lift mast (outer C-rails + inner sliding rails + lift cylinder + fork carriage + L-tines)
    mast_y = -0.60
    for sx in (-1, 1):
        objs.append(make_box(f"MastOuter_{sx}", (0.088, 0.14, 1.88), (sx * 0.34, mast_y, 1.08), (-0.04, 0, 0), tile="CAST_IRON_DARK"))
        objs.append(make_box(f"MastInner_{sx}", (0.058, 0.09, 1.72), (sx * 0.28, mast_y + 0.02, 1.08), (-0.04, 0, 0), tile="GALV_WEATHERED"))
        objs.append(make_bar_between(f"TiltCyl_{sx}", (sx * 0.34, -0.28, 0.56), (sx * 0.34, mast_y + 0.06, 0.64), 0.048, "GALV_WEATHERED", 4))
    objs.append(make_cyl("LiftCyl", 0.048, 1.48, 8, (0, mast_y + 0.02, 0.96), (-0.04, 0, 0), tile="GALV_WEATHERED"))
    for mz in (0.48, 1.15, 1.94):
        objs.append(make_box(f"MastCross_{mz:.2f}", (0.64, 0.09, 0.075), (0, mast_y - (mz - 1.08) * 0.04, mz), tile="CAST_IRON_DARK"))

    # Fork carriage backrest grille + twin forged L-shaped steel tines (L = 2.85 m!)
    objs.append(make_box("CarriageL", (0.94, 0.06, 0.075), (0, -0.68, 0.24), tile="CAST_IRON_DARK"))
    objs.append(make_box("CarriageU", (0.94, 0.06, 0.075), (0, -0.68, 0.64), tile="CAST_IRON_DARK"))
    for bx in (-0.42, -0.21, 0.0, 0.21, 0.42):
        objs.append(make_bar_between(f"BackBar_{bx:.2f}", (bx, -0.68, 0.24), (bx, -0.68, 0.88), 0.028, "CAST_IRON_DARK", 4))
    objs.append(make_box("BackRestTop", (0.94, 0.045, 0.048), (0, -0.68, 0.88), tile="CAST_IRON_DARK"))
    for sx in (-1, 1):
        fx = sx * 0.23
        objs.append(make_box(f"ForkVert_{sx}", (0.11, 0.045, 0.56), (fx, -0.73, 0.36), tile="CAST_IRON_DARK"))
        objs.append(make_box(f"ForkBlade_{sx}", (0.11, 0.83, 0.040), (fx, -1.125, 0.10), tile="CAST_IRON_DARK"))
    return _ground_and_export(objs, out_dir, "Prop_Forklift_V5")


def build_gas_cylinder_cage(out_dir):
    """12. Vergitterter Gasflaschen-Käfig mit 5 Druckgasflaschen (1.45 x 0.98 x 1.88 m)."""
    clear_scene()
    objs = []
    w, d, h_frame = 1.40, 0.92, 1.76
    hx, hy = w * 0.5, d * 0.5

    # Corner anchor legs, base frame & slatted steel floor grate (crisp frames, lean tris!)
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(make_box(f"Post_{sx}_{sy}", (0.052, 0.052, h_frame), (sx * (hx - 0.026), sy * (hy - 0.026), h_frame * 0.5), tile="DB_RAIL_SLATE"))
            objs.append(make_box(f"FootPad_{sx}_{sy}", (0.11, 0.11, 0.024), (sx * (hx - 0.026), sy * (hy - 0.026), 0.012), tile="CAST_IRON_DARK"))
    for rz in (0.10, 0.92, h_frame - 0.03):
        objs.append(make_box(f"RailB_{rz:.2f}", (w, 0.045, 0.042), (0, hy - 0.022, rz), tile="DB_RAIL_SLATE"))
        objs.append(make_box(f"RailF_{rz:.2f}", (w, 0.045, 0.042), (0, -hy + 0.022, rz), tile="DB_RAIL_SLATE"))
        objs.append(make_box(f"RailL_{rz:.2f}", (0.045, d, 0.042), (-hx + 0.022, 0, rz), tile="DB_RAIL_SLATE"))
        objs.append(make_box(f"RailR_{rz:.2f}", (0.045, d, 0.042), (hx - 0.022, 0, rz), tile="DB_RAIL_SLATE"))
    # Slatted floor deck
    for pi in range(5):
        py = -hy + 0.11 + pi * 0.175
        objs.append(make_box(f"FloorSlat_{pi}", (w - 0.08, 0.13, 0.026), (0, py, 0.115), tile="GALV_WEATHERED"))

    # Sloped protective galvanized sheet-metal roof (total B=1.45 x T=0.98 x H=1.88 m)
    objs.append(make_box("RoofSheet", (1.45, 0.98, 0.045), (0, 0, 1.825), (0.08, 0, 0), tile="GALV_WEATHERED"))
    objs.append(make_box("RoofRidgeTrim", (1.45, 0.055, 0.032), (0, hy - 0.02, 1.864), tile="CAST_IRON_DARK"))

    # Open see-through wire mesh (lean bar density keeps tris under ~1850!)
    for sy in (-1, 1):
        yy = sy * (hy - 0.022)
        for i in range(7):
            xx = -hx + 0.15 + i * ((w - 0.30) / 6.0)
            objs.append(make_bar_between(f"CageY_V_{sy}_{i}", (xx, yy, 0.12), (xx, yy, h_frame - 0.04), 0.011, "GALV_WEATHERED", 4))
        for z_m in (0.48, 1.32):
            objs.append(make_bar_between(f"CageY_H_{sy}_{z_m:.2f}", (-hx + 0.04, yy, z_m), (hx - 0.04, yy, z_m), 0.011, "GALV_WEATHERED", 4))
    for sx in (-1, 1):
        xx = sx * (hx - 0.022)
        for i in range(4):
            yy = -hy + 0.16 + i * ((d - 0.32) / 3.0)
            objs.append(make_bar_between(f"CageX_V_{sx}_{i}", (xx, yy, 0.12), (xx, yy, h_frame - 0.04), 0.011, "GALV_WEATHERED", 4))
        for z_m in (0.48, 1.32):
            objs.append(make_bar_between(f"CageX_H_{sx}_{z_m:.2f}", (xx, -hy + 0.04, z_m), (xx, hy - 0.04, z_m), 0.011, "GALV_WEATHERED", 4))

    # Center front gate divider, latch & hazard warning diamond sign facing -Y
    objs.append(make_bar_between("CenterGateStile", (0.0, -hy + 0.018, 0.10), (0.0, -hy + 0.018, h_frame - 0.03), 0.034, "DB_RAIL_SLATE", 4))
    objs.append(make_box("DoorLatch", (0.14, 0.036, 0.06), (0.0, -hy - 0.008, 0.94), tile="CAST_IRON_DARK"))
    objs.append(make_box("WarnBacking", (0.28, 0.020, 0.28), (-0.34, -hy - 0.006, 1.26), (0, math.pi * 0.25, 0), tile="CAST_IRON_DARK"))
    objs.append(make_box("WarnDiamond", (0.24, 0.018, 0.24), (-0.34, -hy - 0.015, 1.26), (0, math.pi * 0.25, 0), tile="SAFETY_ORANGE_STRIPE", face_fit="Y"))

    # 5 Upright pressurized steel gas cylinders (red / slate-grey / green)
    cyl_specs = [
        (-0.46, 0.14, 0.120, 1.28, "HYDRANT_SIGNAL_RED"),
        (-0.18, 0.16, 0.115, 1.38, "DB_RAIL_SLATE"),
        (0.14, 0.15, 0.122, 1.34, "GARDEN_GREEN_PVC"),
        (0.45, 0.13, 0.116, 1.26, "HYDRANT_SIGNAL_RED"),
        (0.02, -0.15, 0.112, 1.22, "DB_RAIL_SLATE"),
    ]
    z0_cyl = 0.128
    for ci, (cx, cy, cr, ch, ctile) in enumerate(cyl_specs):
        prof = [
            (cr * 0.92, z0_cyl),
            (cr, z0_cyl + 0.05),
            (cr, z0_cyl + ch * 0.72),
            (cr * 0.86, z0_cyl + ch * 0.84),
            (cr * 0.44, z0_cyl + ch * 0.93),
            (cr * 0.24, z0_cyl + ch * 0.96),
        ]
        objs.append(make_lathe(f"GasCyl_{ci}", prof, segs=10, loc=(cx, cy, 0), tile=ctile, smooth=True))
        objs.append(make_cyl(f"ValveNeck_{ci}", 0.024, 0.075, 6, (cx, cy, z0_cyl + ch * 0.98), tile="GALV_WEATHERED"))
        objs.append(make_cyl(f"HandWheel_{ci}", 0.044, 0.018, 6, (cx, cy, z0_cyl + ch * 1.015), tile="CAST_IRON_DARK"))
    # Horizontal securing bar across front of cylinder row
    objs.append(make_bar_between("SecChain", (-hx + 0.05, -0.02, 0.84), (hx - 0.05, -0.02, 0.84), 0.018, "CAST_IRON_DARK", 4))
    return _ground_and_export(objs, out_dir, "Prop_GasCylinderCage_V5")


def build_trash_bag_pile(out_dir):
    """13. Überquellender Müllsack- & Sperrmüll-Haufen (1.35 x 1.10 x 0.62 m, Non-Blocking)."""
    clear_scene()
    objs = []

    def _make_slumped_bag(name, loc, rx, ry, rz, yaw, seed, tilt=(0.0, 0.0)):
        rng = random.Random(seed)
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=1.0)
        for v in bm.verts:
            p = v.co
            ang = math.atan2(p.y, p.x)
            bulge = 1.0 + 0.22 * math.sin((0.4 - p.z) * 2.2)
            fold = 0.095 * math.sin(ang * 5.0 + seed) + 0.060 * math.cos(ang * 3.0 + p.z * 4.2 + seed * 0.7)
            noise = rng.uniform(-0.028, 0.028)
            x = p.x * rx * (bulge + fold + noise)
            y = p.y * ry * (bulge + fold + noise)
            z = p.z * rz
            if z < -rz * 0.62:
                z = -rz * 0.62 + (z + rz * 0.62) * 0.20
            if p.z > 0.76:
                t = (p.z - 0.76) / 0.24
                pinch = 0.26 + 0.24 * abs(math.sin(t * math.pi * 1.2))
                x *= pinch
                y *= pinch
                z = rz * (0.76 + t * 0.30)
            v.co = Vector((x, y, z))
        min_z = min(v.co.z for v in bm.verts)
        bmesh.ops.translate(bm, verts=bm.verts, vec=Vector((0, 0, -min_z)))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        _apply_tile(obj, "TRASH_BAG_BLACK", scale=0.88)
        obj.location = Vector(loc)
        obj.rotation_euler = Euler((tilt[0], tilt[1], yaw), "XYZ")
        _set_smooth(obj, True)
        return obj

    objs.append(_make_slumped_bag("Bag0", (-0.34, 0.12, 0.0), 0.26, 0.23, 0.28, 0.3, 101, (0.08, -0.10)))
    objs.append(_make_slumped_bag("Bag1", (0.12, 0.24, 0.0), 0.27, 0.24, 0.29, 1.4, 202, (-0.10, 0.06)))
    objs.append(_make_slumped_bag("Bag2", (0.38, -0.12, 0.0), 0.24, 0.21, 0.24, 2.2, 303, (0.12, 0.14)))
    objs.append(_make_slumped_bag("Bag3", (-0.08, -0.22, 0.0), 0.24, 0.21, 0.23, -0.6, 404, (-0.08, -0.12)))
    objs.append(_make_slumped_bag("Bag4", (-0.46, -0.24, 0.0), 0.20, 0.19, 0.21, 0.9, 505, (0.10, 0.10)))
    objs.append(_make_slumped_bag("BagTop", (-0.06, 0.06, 0.19), 0.21, 0.19, 0.20, 0.5, 606, (0.16, -0.18)))

    # Clearly visible crushed cardboard carton & leaning bulk-waste wooden slats (non-blocking H <= 0.61 m)
    objs.append(make_box("CrushedBox", (0.44, 0.34, 0.26), (0.38, 0.28, 0.14), (0.12, -0.18, 0.38), tile="TARP_CANVAS_FADED", bevel=0.012))
    objs.append(make_box("BoxFlap", (0.42, 0.18, 0.024), (0.30, 0.12, 0.29), (0.48, -0.14, 0.38), tile="TARP_CANVAS_FADED", bevel=0.004))
    objs.append(make_box("ScrapWoodA", (0.76, 0.095, 0.028), (-0.10, -0.34, 0.22), (0.32, 0.34, -0.32), tile="WOOD_SPOOL_RAW", bevel=0.004))
    objs.append(make_box("ScrapWoodB", (0.58, 0.082, 0.024), (0.28, -0.36, 0.07), (-0.08, 0.14, 0.58), tile="WOOD_SPOOL_RAW", bevel=0.004))
    return _ground_and_export(objs, out_dir, "Prop_TrashBagPile_V5")


def build_grit_bin(out_dir):
    """14. Gelbe deutsche Streugutkiste (1.12 x 0.74 x 0.82 m)."""
    clear_scene()
    objs = []
    # Tapered trapezoidal body profile extruded along X (width 1.06) — higher at rear +Y!
    bin_pts_yz = [
        (-0.34, 0.06),
        (0.34, 0.06),
        (0.36, 0.75),
        (-0.35, 0.60),
    ]
    # Rotate profile so X is width (1.06) and Y is front-back
    body = make_prism_y("BinBody", bin_pts_yz, depth_y=1.06, loc=(0, 0, 0), rot=(0, 0, math.pi * 0.5), tile="GRIT_BIN_YELLOW", bevel=0.018)
    objs.append(body)
    # Forklift base skirt channels (three foot pads beneath z=0.06)
    for fx in (-0.42, 0.0, 0.42):
        objs.append(make_box(f"BaseFoot_{fx:.2f}", (0.18, 0.66, 0.065), (fx, 0, 0.0325), tile="GRIT_BIN_YELLOW", bevel=0.008))
    # Molded upper rim lip wrapping around top edge
    objs.append(make_box("LipF", (1.10, 0.055, 0.055), (0, -0.355, 0.595), (0.21, 0, 0), tile="GRIT_BIN_YELLOW", bevel=0.008))
    objs.append(make_box("LipB", (1.10, 0.055, 0.055), (0, 0.355, 0.745), (0.21, 0, 0), tile="GRIT_BIN_YELLOW", bevel=0.008))

    # Vertical pressed reinforcing ribs on front & back
    for rx in (-0.36, -0.12, 0.12, 0.36):
        objs.append(make_box(f"RibF_{rx:.2f}", (0.045, 0.028, 0.40), (rx, -0.348, 0.34), tile="GRIT_BIN_YELLOW", bevel=0.006))
        objs.append(make_box(f"RibB_{rx:.2f}", (0.045, 0.028, 0.52), (rx, 0.355, 0.41), tile="GRIT_BIN_YELLOW", bevel=0.006))
    # Seam-free front "STREUGUT" placard backing plate
    lbl = make_box("LabelPlate", (0.48, 0.018, 0.13), (0, -0.358, 0.44), tile="CLINIC_MED_WHITE", bevel=0.003)
    apply_subrect_atlas_uv(lbl, "CLINIC_MED_WHITE", 0.05, 0.05, 0.44, 0.44, axis="Y")
    objs.append(lbl)

    # Sloped overhanging hinged fiberglass lid (B = 1.12 x T = 0.74, peak H = 0.82 m)
    lid_ang = 0.21  # rises toward +Y rear
    objs.append(make_box("LidPanel", (1.12, 0.74, 0.068), (0, 0.0, 0.715), (lid_ang, 0, 0), tile="GRIT_BIN_YELLOW", bevel=0.018))
    objs.append(make_box("LidFrontLip", (1.12, 0.048, 0.072), (0, -0.350, 0.618), (lid_ang, 0, 0), tile="GRIT_BIN_YELLOW", bevel=0.010))
    for rx in (-0.34, 0.0, 0.34):
        objs.append(make_box(f"LidRib_{rx:.2f}", (0.062, 0.60, 0.032), (rx, 0.01, 0.752), (lid_ang, 0, 0), tile="GRIT_BIN_YELLOW", bevel=0.007))
    # Front lift handle recess + toggle hasp & 2 rear dark strap hinges
    objs.append(make_box("HandlePocket", (0.20, 0.036, 0.048), (0, -0.370, 0.610), (lid_ang, 0, 0), tile="CAST_IRON_DARK", bevel=0.006))
    objs.append(make_box("FrontLatch", (0.065, 0.032, 0.085), (0.28, -0.365, 0.575), tile="CAST_IRON_DARK", bevel=0.005))
    for hx in (-0.36, 0.36):
        objs.append(make_box(f"RearHinge_{hx:.2f}", (0.095, 0.048, 0.085), (hx, 0.368, 0.755), (0.12, 0, 0), tile="CAST_IRON_DARK", bevel=0.006))
    return _ground_and_export(objs, out_dir, "Prop_GritBin_V5")


# ---------------------------------------------------------------------------
# Registry & Studio Look-Dev Contact Sheet
# ---------------------------------------------------------------------------

ASSET_BUILDERS = {
    "Prop_StreetTrashCan_V5": build_street_trash_can,
    "Prop_FireHydrant_DE_V5": build_fire_hydrant_de,
    "Prop_GlassRecycleBank_V5": build_glass_recycle_bank,
    "Prop_LitfassColumn_V5": build_litfass_column,
    "Prop_ParcelLockerTicket_V5": build_parcel_locker,
    "Prop_ConstructionBarrierSet_V5": build_construction_barrier_set,
    "Prop_TrafficConesCluster_V5": build_traffic_cones_cluster,
    "Prop_CableSpool_V5": build_cable_spool,
    "Prop_MeshCageBox_V5": build_mesh_cage_box,
    "Prop_PalletJack_V5": build_pallet_jack,
    "Prop_Forklift_V5": build_forklift,
    "Prop_GasCylinderCage_V5": build_gas_cylinder_cage,
    "Prop_TrashBagPile_V5": build_trash_bag_pile,
    "Prop_GritBin_V5": build_grit_bin,
}


def render_lookdev(out_dir=DEFAULT_OUT, lookdev_out=DEFAULT_LOOKDEV_OUT):
    items = [
        {"fbx": os.path.join(out_dir, "Prop_StreetTrashCan_V5.fbx"), "label": "StreetTrashCan", "yaw_deg": 32, "pitch_deg": 18, "dist_mul": 4.25},
        {"fbx": os.path.join(out_dir, "Prop_FireHydrant_DE_V5.fbx"), "label": "FireHydrant_DE", "yaw_deg": 28, "pitch_deg": 16, "dist_mul": 4.25},
        {"fbx": os.path.join(out_dir, "Prop_GlassRecycleBank_V5.fbx"), "label": "GlassRecycleBank", "yaw_deg": 26, "pitch_deg": 20, "dist_mul": 3.05},
        {"fbx": os.path.join(out_dir, "Prop_LitfassColumn_V5.fbx"), "label": "LitfassColumn", "yaw_deg": 24, "pitch_deg": 14, "dist_mul": 4.35},
        {"fbx": os.path.join(out_dir, "Prop_ParcelLockerTicket_V5.fbx"), "label": "ParcelLocker", "yaw_deg": 30, "pitch_deg": 18, "dist_mul": 3.15},
        {"fbx": os.path.join(out_dir, "Prop_ConstructionBarrierSet_V5.fbx"), "label": "BarrierSet", "yaw_deg": 28, "pitch_deg": 18, "dist_mul": 3.05},
        {"fbx": os.path.join(out_dir, "Prop_TrafficConesCluster_V5.fbx"), "label": "TrafficCones", "yaw_deg": 32, "pitch_deg": 28, "dist_mul": 3.15},
        {"fbx": os.path.join(out_dir, "Prop_CableSpool_V5.fbx"), "label": "CableSpool", "yaw_deg": 42, "pitch_deg": 22, "dist_mul": 3.15},
        {"fbx": os.path.join(out_dir, "Prop_MeshCageBox_V5.fbx"), "label": "MeshCageBox", "yaw_deg": 34, "pitch_deg": 22, "dist_mul": 3.15},
        {"fbx": os.path.join(out_dir, "Prop_PalletJack_V5.fbx"), "label": "PalletJack", "yaw_deg": 44, "pitch_deg": 22, "dist_mul": 3.15},
        {"fbx": os.path.join(out_dir, "Prop_Forklift_V5.fbx"), "label": "Forklift", "yaw_deg": 48, "pitch_deg": 20, "dist_mul": 3.15},
        {"fbx": os.path.join(out_dir, "Prop_GasCylinderCage_V5.fbx"), "label": "GasCylinderCage", "yaw_deg": 32, "pitch_deg": 18, "dist_mul": 3.15},
        {"fbx": os.path.join(out_dir, "Prop_TrashBagPile_V5.fbx"), "label": "TrashBagPile", "yaw_deg": 34, "pitch_deg": 28, "dist_mul": 3.20},
        {"fbx": os.path.join(out_dir, "Prop_GritBin_V5.fbx"), "label": "GritBin", "yaw_deg": 34, "pitch_deg": 22, "dist_mul": 3.15},
    ]
    os.makedirs(os.path.dirname(os.path.abspath(lookdev_out)), exist_ok=True)
    baker.render_lookdev_sheet_v5(items, lookdev_out, cols=4, cell_w=540, cell_h=380, samples=20)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=DEFAULT_OUT)
    parser.add_argument("--all", action="store_true")
    parser.add_argument("--lookdev", action="store_true")
    parser.add_argument("--lookdev-out", default=DEFAULT_LOOKDEV_OUT)
    parser.add_argument("--only", nargs="*", default=[])
    args, _ = parser.parse_known_args(argv)

    os.makedirs(args.out, exist_ok=True)
    if args.only:
        targets = [k.removesuffix(".fbx") for k in args.only]
    elif args.all or not args.lookdev:
        targets = list(ASSET_BUILDERS.keys())
    else:
        targets = []

    tri_stats = []
    for key in targets:
        if key not in ASSET_BUILDERS:
            raise ValueError(f"Unknown street/courtyard v5 prop '{key}'.")
        tris = ASSET_BUILDERS[key](args.out)
        tri_stats.append((key, tris))

    if tri_stats:
        counts = [t for _, t in tri_stats]
        print(
            f"[V5 STREET] Exported {len(tri_stats)}/{len(ASSET_BUILDERS)} props -> {args.out} "
            f"| tris min={min(counts)} max={max(counts)} avg={sum(counts) // len(counts)}"
        )
    if args.lookdev:
        render_lookdev(args.out, args.lookdev_out)


if __name__ == "__main__":
    main()
