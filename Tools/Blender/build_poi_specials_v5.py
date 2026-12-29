"""
ZSE Map-Pipeline v5 — Blender 5.0 POI Special Interior Props Builder (8 Props)
================================================================================
Single owner for all 8 V5 POI-special FBX exports in:
  Assets/_Project/Art/Models/Architecture/InteriorProps/V5/

Uses ONLY the 3 already-baked V5 2K Cycles PBR atlases from Tools/Blender/prop_v5_baker.py
(0 MB extra VRAM):
  - Mat_Props_Dressing_Int_V5 (INT_V5_TILES)
  - Mat_Props_Dressing_Ext_V5 (EXT_V5_TILES)
  - Mat_Props_Nature_V5       (NATURE_V5_TILES)

Exports 8 compact-depth (<= 0.80 m) props:
  1. Prop_ChurchPew_V5             (2.00 x 0.60 x 0.94 m, curved cheeks, seat, sloped back, rear kneeler)
  2. Prop_ChurchAltarLectern_V5    (1.62 x 0.72 x 1.08 m, coffered altar, draped cloth, cross, candles, lectern)
  3. Prop_ControlConsole_V5        (1.82 x 0.74 x 1.24 m, steel desk, controls/levers, 3 angled CRT monitors)
  4. Prop_ServerSwitchgearRack_V5  (0.96 x 0.56 x 1.92 m, louvered rack, gauges, switches, warning sign, conduits)
  5. Prop_TavernBarCounter_V5      (2.02 x 0.76 x 1.18 m, panelled wood counter, chrome rail, twin tap, 2 stools)
  6. Prop_DeliBakeryDisplay_V5     (1.82 x 0.78 x 1.18 m, white/red/chrome counter, open-front 2-tier vitrine)
  7. Prop_GreenhousePlantTable_V5  (1.72 x 0.74 x 1.02 m, galv/wood frame, soil trays, 5 terracotta pots + sprouts)
  8. Prop_IndustrialValveManifold_V5 (1.62 x 0.68 x 1.48 m, skid, twin flanged headers, 3 red valves, gauges)

Coordinate Contract:
  - Back side at Blender +Y -> front faces Blender -Y -> Unity +Z (FBX axis_forward='-Z', axis_up='Y', bake_space_transform=True).
  - Pivot exact (0, 0, 0) at floor center (min Z == 0.0).
  - Blender 5.0: explicit profile=0.5 on every bmesh.ops.bevel(...) call.
  - Closed manifold sub-meshes with bmesh.ops.recalc_face_normals(bm, faces=bm.faces) for Unity URP (_Cull=2).

Run via:
  blender --background --python Tools/Blender/build_poi_specials_v5.py -- --all --lookdev --lookdev-out <png>
"""

import argparse
import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import prop_v5_baker as baker

DEFAULT_OUT = os.path.join(
    REPO_ROOT, "Assets", "_Project", "Art", "Models", "Architecture", "InteriorProps", "V5"
)

MAT_INT = baker.MAT_INT_V5
MAT_EXT = baker.MAT_EXT_V5
MAT_NAT = baker.MAT_NATURE_V5

ATLAS_TILES = {
    MAT_INT: baker.INT_V5_TILES,
    MAT_EXT: baker.EXT_V5_TILES,
    MAT_NAT: baker.NATURE_V5_TILES,
}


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


def _resolve_tile(tile: str, mat_name: str = None):
    if mat_name is not None:
        return mat_name, ATLAS_TILES[mat_name]
    if tile in baker.INT_V5_TILES:
        return MAT_INT, baker.INT_V5_TILES
    if tile in baker.EXT_V5_TILES:
        return MAT_EXT, baker.EXT_V5_TILES
    if tile in baker.NATURE_V5_TILES:
        return MAT_NAT, baker.NATURE_V5_TILES
    raise KeyError(f"Unknown V5 atlas tile '{tile}'.")


def apply_subrect_atlas_uv(obj, tiles_dict, tile_name: str, subrect=(0.0, 0.0, 1.0, 1.0),
                           axis="Y", flip_x=False, pad=baker.UV_PAD):
    u0, v0, u1, v1 = baker.tile_uv_rect(tiles_dict, tile_name, pad=pad)
    du, dv = u1 - u0, v1 - v0
    su0, sv0, su1, sv1 = subrect
    ru0 = u0 + su0 * du
    rv0 = v0 + sv0 * dv
    rdu = (su1 - su0) * du
    rdv = (sv1 - sv0) * dv

    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv = bm.loops.layers.uv.verify()
    xs = [v.co.x for v in bm.verts]
    ys = [v.co.y for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    if not xs:
        bm.free()
        return
    min_x, max_x = min(xs), max(xs)
    min_y, max_y = min(ys), max(ys)
    min_z, max_z = min(zs), max(zs)
    sx = max(1e-4, max_x - min_x)
    sy = max(1e-4, max_y - min_y)
    sz = max(1e-4, max_z - min_z)

    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            if axis == "Z":
                tx = (co.x - min_x) / sx
                tz = (co.y - min_y) / sy
            elif axis == "X":
                tx = (co.y - min_y) / sy
                tz = (co.z - min_z) / sz
            else:
                tx = (co.x - min_x) / sx
                tz = (co.z - min_z) / sz
            if flip_x:
                tx = 1.0 - tx
            loop[uv].uv = (
                ru0 + max(0.0, min(1.0, tx)) * rdu,
                rv0 + max(0.0, min(1.0, tz)) * rdv,
            )
    bm.to_mesh(mesh)
    bm.free()


def finalize_mat_uv(obj, tile: str, mat_name=None, uv_mode="box", uv_axis="Y",
                    uv_scale=0.85, flip_x=False, uv_subrect=None):
    resolved_mat, tiles_dict = _resolve_tile(tile, mat_name)
    m = get_mat(resolved_mat)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(m)
    else:
        obj.data.materials[0] = m

    if uv_subrect is not None:
        apply_subrect_atlas_uv(obj, tiles_dict, tile, subrect=uv_subrect, axis=uv_axis, flip_x=flip_x)
    elif uv_mode == "fit":
        baker.apply_face_fit_atlas_uv(obj, tiles_dict, tile, axis=uv_axis, flip_x=flip_x)
    else:
        baker.apply_box_atlas_uv(obj, tiles_dict, tile, scale=uv_scale)


def set_smooth(obj, smooth=False, angle_z_flat=False):
    for p in obj.data.polygons:
        if angle_z_flat:
            p.use_smooth = smooth and (abs(p.normal.z) < 0.72)
        else:
            p.use_smooth = smooth


def transform_group(objs, pivot, rot_euler, offset=(0.0, 0.0, 0.0)):
    piv = Vector(pivot)
    off = Vector(offset)
    rm = Euler(rot_euler, "XYZ").to_matrix()
    for p in objs:
        if p is None:
            continue
        rel = p.location - piv
        rel.rotate(rm)
        p.location = piv + off + rel
        cur_m = p.rotation_euler.to_matrix()
        p.rotation_euler = (rm @ cur_m).to_euler("XYZ")
    return objs


# ---------------------------------------------------------------------------
# Procedural Manifold Geometry Primitives (Blender 5.0 Safe)
# ---------------------------------------------------------------------------

def _new_obj_from_bm(name, bm, loc=(0, 0, 0), rot=(0, 0, 0), tile="OAK_LIGHT",
                     mat=None, uv_mode="box", uv_axis="Y", uv_scale=0.85,
                     flip_x=False, uv_subrect=None, smooth=False, angle_z_flat=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    finalize_mat_uv(
        obj, tile, mat_name=mat, uv_mode=uv_mode, uv_axis=uv_axis,
        uv_scale=uv_scale, flip_x=flip_x, uv_subrect=uv_subrect,
    )
    set_smooth(obj, smooth=smooth, angle_z_flat=angle_z_flat)
    return obj


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), tile="OAK_LIGHT",
             mat=None, bevel=0.0, segs=1, uv_mode="box", uv_axis="Y",
             uv_scale=0.85, flip_x=False, uv_subrect=None, smooth=False):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        max_b = min(size) * 0.44
        bmesh.ops.bevel(
            bm, geom=list(bm.edges), offset=min(bevel, max_b),
            segments=segs, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, mat=mat, uv_mode=uv_mode,
        uv_axis=uv_axis, uv_scale=uv_scale, flip_x=flip_x,
        uv_subrect=uv_subrect, smooth=smooth,
    )


def make_cyl(name, r1, depth, segs=12, loc=(0, 0, 0), rot=(0, 0, 0),
             tile="CHROME_STEEL", mat=None, r2=None, bevel=0.0, uv_mode="box",
             uv_axis="Y", uv_scale=0.85, uv_subrect=None, smooth=True):
    if r2 is None:
        r2 = r1
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=r1, radius2=r2, depth=depth,
    )
    if bevel > 0.0:
        rim_edges = [
            e for e in bm.edges
            if len(e.link_faces) == 2 and abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-4
        ]
        if rim_edges:
            bmesh.ops.bevel(
                bm, geom=rim_edges, offset=min(bevel, min(r1, r2, depth) * 0.32),
                segments=1, profile=0.5, affect="EDGES", clamp_overlap=True,
            )
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, mat=mat, uv_mode=uv_mode,
        uv_axis=uv_axis, uv_scale=uv_scale, uv_subrect=uv_subrect,
        smooth=smooth, angle_z_flat=True,
    )


def make_extruded_poly_x(name, yz_pts, thickness, x_center=0.0, loc=(0, 0, 0), rot=(0, 0, 0),
                         tile="WALNUT_VENEER", mat=None, bevel=0.004, smooth=False, uv_scale=0.85):
    """Extrudes a 2D (y, z) polygon symmetrically along X into a closed manifold."""
    half = thickness * 0.5
    bm = bmesh.new()
    v_neg = [bm.verts.new((x_center - half, float(y), float(z))) for y, z in yz_pts]
    v_pos = [bm.verts.new((x_center + half, float(y), float(z))) for y, z in yz_pts]
    n = len(yz_pts)
    bm.faces.new(list(reversed(v_neg)))
    bm.faces.new(v_pos)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((v_neg[i], v_neg[j], v_pos[j], v_pos[i]))
    if bevel > 0.0:
        bmesh.ops.bevel(
            bm, geom=list(bm.edges), offset=min(bevel, thickness * 0.30),
            segments=1, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, mat=mat, uv_scale=uv_scale, smooth=smooth,
    )


def make_extruded_poly_y(name, xz_pts, thickness, y_center=0.0, loc=(0, 0, 0), rot=(0, 0, 0),
                         tile="WALNUT_VENEER", mat=None, bevel=0.003, smooth=False, uv_scale=0.85):
    """Extrudes a 2D (x, z) polygon symmetrically along Y into a closed manifold."""
    half = thickness * 0.5
    bm = bmesh.new()
    v_neg = [bm.verts.new((float(x), y_center - half, float(z))) for x, z in xz_pts]
    v_pos = [bm.verts.new((float(x), y_center + half, float(z))) for x, z in xz_pts]
    n = len(xz_pts)
    bm.faces.new(v_neg)
    bm.faces.new(list(reversed(v_pos)))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((v_neg[i], v_pos[i], v_pos[j], v_neg[j]))
    if bevel > 0.0:
        bmesh.ops.bevel(
            bm, geom=list(bm.edges), offset=min(bevel, thickness * 0.30),
            segments=1, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, mat=mat, uv_scale=uv_scale, smooth=smooth,
    )


def make_tube_path(name, points, radius=0.012, segs=8, tile="CHROME_STEEL",
                   mat=None, loc=(0, 0, 0), rot=(0, 0, 0), smooth=True, uv_scale=0.85):
    pts = [Vector(p) for p in points]
    bm = bmesh.new()
    rings = []
    prev_n = None
    for i, p in enumerate(pts):
        if i == 0:
            t = (pts[1] - pts[0]).normalized()
        elif i == len(pts) - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t = ((pts[i + 1] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized())
            t = t.normalized() if t.length > 1e-5 else (pts[i + 1] - pts[i]).normalized()
        if prev_n is None:
            ref = Vector((0, 0, 1)) if abs(t.z) < 0.85 else Vector((1, 0, 0))
            n_vec = t.cross(ref).normalized()
        else:
            n_vec = prev_n - t * prev_n.dot(t)
            n_vec = n_vec.normalized() if n_vec.length > 1e-5 else t.cross(Vector((1, 0, 0))).normalized()
        b_vec = t.cross(n_vec).normalized()
        prev_n = n_vec
        ring = [
            bm.verts.new(
                p + (n_vec * math.cos(2 * math.pi * s / segs) + b_vec * math.sin(2 * math.pi * s / segs)) * radius
            )
            for s in range(segs)
        ]
        rings.append(ring)
    for i in range(len(pts) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, mat=mat, uv_scale=uv_scale, smooth=smooth,
    )


def make_rod_between(name, p0, p1, radius=0.012, segs=6, tile="CHROME_STEEL", mat=None, smooth=True):
    return make_tube_path(name, [p0, p1], radius=radius, segs=segs, tile=tile, mat=mat, smooth=smooth)


def make_lathe(name, profile_rz, segs=16, loc=(0, 0, 0), rot=(0, 0, 0),
               tile="TERRACOTTA_CLAY", mat=None, cap_bottom=True, cap_top=True,
               uv_scale=0.85, smooth=True, angle_z_flat=True):
    bm = bmesh.new()
    rings = []
    for r, z in profile_rz:
        rr = max(0.0008, float(r))
        rings.append([
            bm.verts.new((
                math.cos(2 * math.pi * s / segs) * rr,
                math.sin(2 * math.pi * s / segs) * rr,
                float(z),
            ))
            for s in range(segs)
        ])
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    if cap_bottom:
        bm.faces.new(list(reversed(rings[0])))
    if cap_top:
        bm.faces.new(rings[-1])
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, mat=mat,
        uv_scale=uv_scale, smooth=smooth, angle_z_flat=angle_z_flat,
    )


def make_ring_torus(name, major_r, minor_r, maj_segs=18, min_segs=6, loc=(0, 0, 0), rot=(0, 0, 0),
                    tile="HYDRANT_SIGNAL_RED", mat=None, smooth=True):
    bm = bmesh.new()
    rings = []
    for i in range(maj_segs):
        theta = 2.0 * math.pi * i / maj_segs
        ct, st = math.cos(theta), math.sin(theta)
        cx, cy = ct * major_r, st * major_r
        rad_dir = Vector((ct, st, 0.0))
        ring = []
        for j in range(min_segs):
            phi = 2.0 * math.pi * j / min_segs
            p = Vector((cx, cy, 0.0)) + rad_dir * (math.cos(phi) * minor_r) + Vector((0, 0, math.sin(phi) * minor_r))
            ring.append(bm.verts.new(p))
        rings.append(ring)
    for i in range(maj_segs):
        r0, r1 = rings[i], rings[(i + 1) % maj_segs]
        for j in range(min_segs):
            jn = (j + 1) % min_segs
            bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
    return _new_obj_from_bm(name, bm, loc=loc, rot=rot, tile=tile, mat=mat, smooth=smooth)


def make_pleated_slab(name, width, height, thickness=0.014, nx=12, nz=4, amp=0.010,
                      wave_freq=2.5, loc=(0, 0, 0), rot=(0, 0, 0),
                      tile="CURTAIN_LINEN_WORN", mat=None, uv_axis="Y"):
    """Closed manifold thin cloth slab displaced in Y with soft vertical hanging pleats."""
    bm = bmesh.new()
    front = []
    back = []
    half_t = thickness * 0.5
    for iz in range(nz + 1):
        vz = iz / float(nz)
        z = (vz - 0.5) * height
        drape_mul = (1.0 - vz) ** 0.75  # flat near top fold, fuller pleats at hem
        row_f = []
        row_b = []
        for ix in range(nx + 1):
            vx = ix / float(nx)
            x = (vx - 0.5) * width
            dy = math.sin(vx * wave_freq * 2.0 * math.pi) * amp * drape_mul
            row_f.append(bm.verts.new((x, -half_t + dy, z)))
            row_b.append(bm.verts.new((x, half_t + dy, z)))
        front.append(row_f)
        back.append(row_b)

    for iz in range(nz):
        for ix in range(nx):
            bm.faces.new((front[iz][ix], front[iz][ix + 1], front[iz + 1][ix + 1], front[iz + 1][ix]))
            bm.faces.new((back[iz][ix + 1], back[iz][ix], back[iz + 1][ix], back[iz + 1][ix + 1]))
    for ix in range(nx):
        bm.faces.new((back[0][ix], back[0][ix + 1], front[0][ix + 1], front[0][ix]))
        bm.faces.new((front[nz][ix], front[nz][ix + 1], back[nz][ix + 1], back[nz][ix]))
    for iz in range(nz):
        bm.faces.new((back[iz][0], front[iz][0], front[iz + 1][0], back[iz + 1][0]))
        bm.faces.new((front[iz][nx], back[iz][nx], back[iz + 1][nx], front[iz + 1][nx]))

    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, mat=mat, uv_mode="fit", uv_axis=uv_axis, smooth=True,
    )


def make_foliage_tuft(name, loc, scale=0.08, seed=1, tile="MOSS_THICK_AUTUMN"):
    """Compact low-poly organic foliage mound for terracotta pot seedlings."""
    bm = bmesh.new()
    n_seg = 5
    rings = []
    for r_mul, z_off in [(0.68, -0.012), (1.02, 0.045), (0.32, 0.115)]:
        ring = []
        for s in range(n_seg):
            ang = 2.0 * math.pi * s / n_seg + seed * 0.43 + r_mul * 0.35
            wob = 0.86 + 0.24 * abs(math.sin(ang * 2.5 + seed * 1.7))
            r = scale * r_mul * wob
            ring.append(bm.verts.new((math.cos(ang) * r, math.sin(ang) * r, scale * z_off * 1.35)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(n_seg):
            sn = (s + 1) % n_seg
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    return _new_obj_from_bm(name, bm, loc=loc, tile=tile, uv_scale=0.92, smooth=False)


def make_solid_leaf_blade(name, loc, yaw, pitch, length=0.11, width=0.042, thick=0.008, tile="MOSS_THICK_AUTUMN"):
    """Compact closed-manifold leaf blade for seedling detail (16 tris)."""
    bm = bmesh.new()
    hw = width * 0.52
    ht = thick * 0.5
    v_base_t = bm.verts.new((0.0, 0.0, ht))
    v_base_b = bm.verts.new((0.0, 0.0, -ht))
    v_mid_lt = bm.verts.new((length * 0.45, -hw, length * 0.16 + ht))
    v_mid_rt = bm.verts.new((length * 0.45, hw, length * 0.16 + ht))
    v_mid_lb = bm.verts.new((length * 0.45, -hw, length * 0.16 - ht))
    v_mid_rb = bm.verts.new((length * 0.45, hw, length * 0.16 - ht))
    v_tip_t = bm.verts.new((length, 0.0, length * 0.06 + ht))
    v_tip_b = bm.verts.new((length, 0.0, length * 0.06 - ht))
    bm.faces.new((v_base_t, v_mid_rt, v_tip_t, v_mid_lt))
    bm.faces.new((v_base_b, v_mid_lb, v_tip_b, v_mid_rb))
    bm.faces.new((v_base_b, v_base_t, v_mid_lt, v_mid_lb))
    bm.faces.new((v_mid_lb, v_mid_lt, v_tip_t, v_tip_b))
    bm.faces.new((v_mid_rt, v_base_t, v_base_b, v_mid_rb))
    bm.faces.new((v_tip_t, v_mid_rt, v_mid_rb, v_tip_b))
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=(0.0, pitch, yaw), tile=tile, uv_scale=0.90, smooth=True,
    )


# ---------------------------------------------------------------------------
# Export Contract Helper (Multi-Atlas Safe, Ground Pivot Exact)
# ---------------------------------------------------------------------------

def export_prop(objs, out_dir, name):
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

    # Final safety recalc normals & inspect manifold state
    bm_chk = bmesh.new()
    bm_chk.from_mesh(active.data)
    bmesh.ops.recalc_face_normals(bm_chk, faces=bm_chk.faces)
    nm_edges = sum(1 for e in bm_chk.edges if not e.is_manifold)
    bm_chk.to_mesh(active.data)
    bm_chk.free()

    if active.data.vertices:
        xs = [v.co.x for v in active.data.vertices]
        ys = [v.co.y for v in active.data.vertices]
        zs = [v.co.z for v in active.data.vertices]
        cx = 0.5 * (min(xs) + max(xs))
        cy = 0.5 * (min(ys) + max(ys))
        min_z = min(zs)
        for v in active.data.vertices:
            v.co.x -= cx
            v.co.y -= cy
            v.co.z -= min_z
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
    zs2 = [v.co.z for v in active.data.vertices]
    print(
        f"[V5 POI] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | tris={tris} "
        f"| minZ={min(zs2):.4f} | nm={nm_edges} | mats={len(active.data.materials)}"
    )
    return {
        "name": name,
        "dims": (dims.x, dims.y, dims.z),
        "tris": tris,
        "nm": nm_edges,
        "mats": len(active.data.materials),
    }


# ---------------------------------------------------------------------------
# 1. Prop_ChurchPew_V5 (B 2.00 x T 0.60 x H 0.94 m)
# ---------------------------------------------------------------------------

def build_church_pew(out_dir):
    clear_scene()
    w = 2.00
    objs = []
    # Scrolled/arched solid side standards (Wangen), Y from -0.295 (front) to +0.295 (rear kneeler edge)
    cheek_yz = [
        (-0.295, 0.000),
        (0.205, 0.000),
        (0.205, 0.068),
        (0.165, 0.110),
        (0.175, 0.360),
        (0.215, 0.560),
        (0.242, 0.800),
        (0.215, 0.900),
        (0.155, 0.940),
        (0.105, 0.905),
        (0.068, 0.780),
        (0.040, 0.630),
        (-0.075, 0.590),
        (-0.210, 0.560),
        (-0.265, 0.515),
        (-0.255, 0.445),
        (-0.205, 0.380),
        (-0.215, 0.120),
        (-0.295, 0.068),
    ]
    for sx in (-1.0, 1.0):
        cx = sx * (w * 0.5 - 0.032)
        objs.append(make_extruded_poly_x(
            f"PewCheek_{int(sx)}", cheek_yz, 0.062, x_center=cx,
            tile="WALNUT_VENEER", bevel=0.004,
        ))
        # Subtle recessed lighter-oak gothic relief inset on outer faces
        inset_yz = [
            (-0.150, 0.115), (0.115, 0.115), (0.125, 0.395),
            (0.060, 0.460), (-0.135, 0.460),
        ]
        objs.append(make_extruded_poly_x(
            f"PewInlay_{int(sx)}", inset_yz, 0.012, x_center=cx + sx * 0.030,
            tile="OAK_LIGHT", bevel=0.0,
        ))
        # Finial wooden knob molding along top cheek crest
        objs.append(make_cyl(
            f"PewFinial_{int(sx)}", 0.032, 0.066, 8, (cx, 0.155, 0.918),
            (0.0, math.pi * 0.5, 0.0), tile="OAK_LIGHT",
        ))

    inner_w = w - 0.11
    objs += [
        # Seat plank (slight ergonomic rear dip, bullnose front overhang facing -Y)
        make_box("SeatPlank", (inner_w, 0.365, 0.044), (0.0, -0.068, 0.448),
                 rot=(0.06, 0.0, 0.0), tile="WALNUT_VENEER", bevel=0.008, segs=1),
        make_box("SeatFrontLip", (inner_w + 0.012, 0.042, 0.048), (0.0, -0.242, 0.456),
                 tile="OAK_LIGHT", bevel=0.010, segs=1),
        # Subtle padded church seat runner cushion (muted navy wool felt)
        make_box("SeatRunner", (inner_w - 0.06, 0.295, 0.024), (0.0, -0.062, 0.478),
                 rot=(0.06, 0.0, 0.0), tile="UPHOLSTERY_NAVY", bevel=0.006),
        # Under-seat stretcher rail + center support trestle leg
        make_box("UnderApron", (inner_w, 0.036, 0.095), (0.0, -0.175, 0.388),
                 tile="WALNUT_VENEER"),
        make_box("LowStretcher", (inner_w, 0.045, 0.055), (0.0, 0.020, 0.140),
                 tile="WALNUT_VENEER"),
        make_box("CenterTrestle", (0.048, 0.320, 0.420), (0.0, -0.035, 0.215),
                 tile="WALNUT_VENEER"),
        # Angled backrest (tilted slightly toward +Y)
        make_box("BackPanel", (inner_w, 0.032, 0.430), (0.0, 0.128, 0.680),
                 rot=(0.18, 0.0, 0.0), tile="WALNUT_VENEER"),
        make_box("BackTopRail", (w - 0.09, 0.058, 0.054), (0.0, 0.168, 0.902),
                 rot=(0.18, 0.0, 0.0), tile="OAK_LIGHT", bevel=0.007),
        make_box("BackMidRail", (inner_w, 0.040, 0.038), (0.0, 0.092, 0.495),
                 rot=(0.18, 0.0, 0.0), tile="OAK_LIGHT"),
    ]
    # 4 vertical stile mullions + 3 lighter raised wainscot panels on backrest front (-Y)
    for mx in (-0.91, -0.31, 0.31, 0.91):
        objs.append(make_box(
            f"BackStile_{mx:.2f}", (0.052, 0.042, 0.370), (mx, 0.120, 0.690),
            rot=(0.18, 0.0, 0.0), tile="WALNUT_VENEER",
        ))
    for px in (-0.61, 0.0, 0.61):
        objs.append(make_box(
            f"BackInset_{px:.2f}", (0.505, 0.016, 0.305), (px, 0.110, 0.690),
            rot=(0.18, 0.0, 0.0), tile="OAK_LIGHT", bevel=0.005,
        ))

    # Rear hymnbook ledge & 2 small hymnbooks (+Y side, inside total Y=0.60 m!)
    objs += [
        make_box("HymnLedge", (inner_w - 0.04, 0.088, 0.022), (0.0, 0.198, 0.720),
                 rot=(-0.14, 0.0, 0.0), tile="OAK_LIGHT"),
        make_box("HymnLip", (inner_w - 0.04, 0.014, 0.030), (0.0, 0.238, 0.730),
                 rot=(-0.14, 0.0, 0.0), tile="WALNUT_VENEER"),
        make_box("HymnBook_A", (0.14, 0.032, 0.19), (-0.42, 0.205, 0.815),
                 rot=(-0.16, 0.0, 0.05), tile="UPHOLSTERY_NAVY"),
        make_box("HymnBook_B", (0.13, 0.028, 0.18), (0.34, 0.206, 0.810),
                 rot=(-0.16, 0.0, -0.07), tile="RUG_WOVEN_RUST"),
    ]

    # Small rear kneeler bench (Kniebank hinten at +Y, protruding cleanly to Y = +0.30 m!)
    objs += [
        make_box("KneelerBoard", (inner_w - 0.08, 0.120, 0.028), (0.0, 0.235, 0.155),
                 tile="WALNUT_VENEER"),
        make_box("KneelerPad", (inner_w - 0.14, 0.104, 0.028), (0.0, 0.235, 0.182),
                 tile="UPHOLSTERY_TAUPE"),
    ]
    for kx in (-0.64, 0.0, 0.64):
        objs += [
            make_box(f"KneelerLeg_{kx:.2f}", (0.038, 0.042, 0.155), (kx, 0.275, 0.078),
                     tile="WALNUT_VENEER"),
            make_box(f"KneelerStrut_{kx:.2f}", (0.038, 0.165, 0.036), (kx, 0.185, 0.128),
                     tile="WALNUT_VENEER"),
        ]
    return export_prop(objs, out_dir, "Prop_ChurchPew_V5")


# ---------------------------------------------------------------------------
# 2. Prop_ChurchAltarLectern_V5 (B 1.62 x T 0.72 x H 1.08 m)
# ---------------------------------------------------------------------------

def build_church_altar_lectern(out_dir):
    clear_scene()
    w, d = 1.62, 0.72
    objs = [
        # Heavy stepped wooden plinth base (exact 1.62 x 0.72 m footprint)
        make_box("BasePlinth", (w, d, 0.076), (0.0, 0.0, 0.038),
                 tile="WALNUT_VENEER", bevel=0.006),
        make_box("BaseStep", (w - 0.08, d - 0.08, 0.040), (0.0, 0.0, 0.094),
                 tile="OAK_LIGHT"),
        # Main coffered altar corpus
        make_box("AltarBody", (w - 0.16, d - 0.14, 0.680), (0.0, 0.0, 0.450),
                 tile="WALNUT_VENEER"),
        # Heavy overhanging mensa slab (Z = 0.785 .. 0.840 m)
        make_box("MensaLower", (w - 0.06, d - 0.04, 0.026), (0.0, 0.0, 0.796),
                 tile="WALNUT_VENEER"),
        make_box("MensaTop", (w, d, 0.036), (0.0, 0.0, 0.824),
                 tile="OAK_LIGHT", bevel=0.006),
    ]
    # 3 deeply framed coffered front panels (Kassettenfront facing -Y) + raised central cross
    for px in (-0.43, 0.0, 0.43):
        objs += [
            make_box(f"CofferRim_{px:.2f}", (0.37, 0.024, 0.49), (px, -0.296, 0.455),
                     tile="OAK_LIGHT"),
            make_box(f"CofferIn_{px:.2f}", (0.29, 0.018, 0.41), (px, -0.304, 0.455),
                     tile="WALNUT_VENEER"),
        ]
    # Vertical corner pilasters framing front face
    for px in (-0.70, -0.215, 0.215, 0.70):
        objs.append(make_box(f"Pilaster_{px:.2f}", (0.056, 0.036, 0.65), (px, -0.298, 0.450),
                             tile="WALNUT_VENEER"))
    # Subtle relief cross on central front coffer (visible below draped cloth hem)
    objs += [
        make_box("FrontCrossV", (0.034, 0.016, 0.22), (0.0, -0.314, 0.395), tile="CHROME_STEEL"),
        make_box("FrontCrossH", (0.145, 0.016, 0.034), (0.0, -0.314, 0.435), tile="CHROME_STEEL"),
    ]

    # Draped worn linen altar cloth (offset clearly outside mensa edge so zero wood pokes through!)
    objs += [
        make_box("ClothTop", (w + 0.016, d + 0.016, 0.016), (0.0, 0.0, 0.848),
                 tile="CURTAIN_LINEN_WORN", bevel=0.004, uv_mode="fit", uv_axis="Z"),
        make_pleated_slab("ClothFrontRunner", 0.56, 0.28, thickness=0.014, nx=8, nz=2,
                          amp=0.007, wave_freq=2.0, loc=(0.0, -0.376, 0.714),
                          tile="CURTAIN_LINEN_WORN", uv_axis="Y"),
        make_pleated_slab("ClothFrontLip", w + 0.012, 0.14, thickness=0.014, nx=10, nz=1,
                          amp=0.005, wave_freq=3.0, loc=(0.0, -0.371, 0.782),
                          tile="CURTAIN_LINEN_WORN", uv_axis="Y"),
        make_pleated_slab("ClothSideL", d + 0.006, 0.24, thickness=0.014, nx=6, nz=1,
                          amp=0.005, wave_freq=2.0, loc=(-0.822, 0.0, 0.732),
                          rot=(0.0, 0.0, math.pi * 0.5), tile="CURTAIN_LINEN_WORN", uv_axis="Y"),
        make_pleated_slab("ClothSideR", d + 0.006, 0.24, thickness=0.014, nx=6, nz=1,
                          amp=0.005, wave_freq=2.0, loc=(0.822, 0.0, 0.732),
                          rot=(0.0, 0.0, -math.pi * 0.5), tile="CURTAIN_LINEN_WORN", uv_axis="Y"),
    ]

    # Small altar metal cross on stepped base (center-back, max Z == 1.080 m exact)
    objs += [
        make_cyl("CrossBase", 0.056, 0.018, 10, (0.0, 0.14, 0.865), tile="CHROME_STEEL", r2=0.044),
        make_cyl("CrossStem", 0.018, 0.036, 8, (0.0, 0.14, 0.888), tile="CHROME_STEEL", r2=0.012),
        make_box("CrossVert", (0.022, 0.016, 0.180), (0.0, 0.14, 0.990), tile="CHROME_STEEL"),
        make_box("CrossBeam", (0.128, 0.016, 0.022), (0.0, 0.14, 1.022), tile="CHROME_STEEL"),
    ]

    # 2 matching candlesticks with uneven melted wax candles & tiny wicks
    for sx, c_h in [(-0.46, 0.115), (0.46, 0.092)]:
        objs += [
            make_lathe(f"CStick_{sx:.2f}", [
                (0.050, 0.000), (0.046, 0.014), (0.020, 0.030),
                (0.013, 0.068), (0.036, 0.088), (0.034, 0.100), (0.016, 0.100),
            ], segs=9, loc=(sx, 0.12, 0.856), tile="CHROME_STEEL"),
            make_cyl(f"Candle_{sx:.2f}", 0.015, c_h, 8, (sx, 0.12, 0.956 + c_h * 0.5),
                     tile="PORCELAIN_CERAMIC"),
            make_cyl(f"Wick_{sx:.2f}", 0.0025, 0.014, 5, (sx, 0.12, 0.956 + c_h + 0.005),
                     tile="DARK_PLASTIC_MATTE"),
        ]

    # Small angled wooden lectern/missal stand + open hymnal/liturgy book (left front of mensa)
    lect = [
        make_box("LectBase", (0.28, 0.20, 0.018), (-0.28, -0.06, 0.865), tile="OAK_LIGHT"),
        make_box("LectProp", (0.24, 0.022, 0.085), (-0.28, 0.01, 0.905), tile="WALNUT_VENEER"),
        make_box("LectDesk", (0.31, 0.24, 0.016), (-0.28, -0.06, 0.916), rot=(-0.44, 0.0, 0.0), tile="OAK_LIGHT"),
        make_box("LectLip", (0.31, 0.020, 0.026), (-0.28, -0.165, 0.875), rot=(-0.44, 0.0, 0.0), tile="WALNUT_VENEER"),
        # Open liturgy book resting on lectern
        make_box("BookCover", (0.27, 0.20, 0.014), (-0.28, -0.056, 0.929), rot=(-0.44, 0.0, 0.0), tile="RUG_WOVEN_RUST", uv_subrect=(0.18, 0.18, 0.34, 0.34), uv_axis="Z"),
        make_box("BookPageL", (0.122, 0.185, 0.016), (-0.344, -0.052, 0.938), rot=(-0.44, -0.06, 0.0), tile="CURTAIN_LINEN_WORN"),
        make_box("BookPageR", (0.122, 0.185, 0.016), (-0.216, -0.052, 0.938), rot=(-0.44, 0.06, 0.0), tile="CURTAIN_LINEN_WORN"),
    ]
    objs.extend(lect)
    return export_prop(objs, out_dir, "Prop_ChurchAltarLectern_V5")


# ---------------------------------------------------------------------------
# 3. Prop_ControlConsole_V5 (B 1.82 x T 0.74 x H 1.24 m)
# ---------------------------------------------------------------------------

def build_control_console(out_dir):
    clear_scene()
    w = 1.82
    slope_rx = 0.22  # +X rotation tilts top normal (0,0,+1) forward toward -Y (operator)!
    sl_rot = (slope_rx, 0.0, 0.0)
    sl_mat = Euler(sl_rot, "XYZ").to_matrix()
    desk_c = Vector((0.0, 0.00, 0.818))
    desk_h = 0.088

    def on_desk(lx, ly, h_off=0.0):
        return tuple(desk_c + sl_mat @ Vector((lx, ly, desk_h * 0.5 + h_off)))

    objs = [
        # Recessed dark kickplate plinth
        make_box("KickPlate", (w - 0.10, 0.62, 0.09), (0.0, 0.04, 0.045),
                 tile="DARK_PLASTIC_MATTE"),
        # Heavy industrial steel cabinet base (DB_RAIL_SLATE)
        make_box("CabBody", (w - 0.04, 0.66, 0.64), (0.0, 0.03, 0.408),
                 tile="DB_RAIL_SLATE", bevel=0.006),
        # Left & right structural cheek plates
        make_box("CheekL", (0.048, 0.72, 0.72), (-w * 0.5 + 0.024, 0.00, 0.410),
                 tile="DB_RAIL_SLATE", bevel=0.005),
        make_box("CheekR", (0.048, 0.72, 0.72), (w * 0.5 - 0.024, 0.00, 0.410),
                 tile="DB_RAIL_SLATE", bevel=0.005),
        # Bold diagonal hazard stripe trim bar flush across operator front apron
        make_box("WarnStripe", (w - 0.10, 0.024, 0.056), (0.0, -0.326, 0.678),
                 tile="SAFETY_ORANGE_STRIPE", uv_mode="fit", uv_axis="Y"),
        # Sloped operator control desk deck facing operator (-Y/+Z)
        make_box("DeskDeck", (w, 0.74, desk_h), tuple(desk_c),
                 rot=sl_rot, tile="DARK_PLASTIC_MATTE", bevel=0.007),
        # Rear instrument riser bridge supporting the 3 monitors
        make_box("DeskBackRise", (w - 0.04, 0.24, 0.130), (0.0, 0.24, 0.895),
                 tile="DB_RAIL_SLATE", bevel=0.005),
    ]
    # Twin lower louvered front access doors with T-handles (below hazard stripe!)
    for sx in (-1.0, 1.0):
        dx = sx * 0.42
        objs += [
            make_box(f"CabDoor_{int(sx)}", (0.76, 0.024, 0.49), (dx, -0.312, 0.375),
                     tile="GALV_WEATHERED"),
            make_box(f"DoorHandle_{int(sx)}", (0.024, 0.026, 0.085), (sx * 0.10, -0.332, 0.44),
                     tile="CHROME_STEEL"),
        ]
        for li in range(3):
            objs.append(make_box(
                f"CabLouver_{int(sx)}_{li}", (0.56, 0.016, 0.020),
                (dx, -0.326, 0.21 + li * 0.042), rot=(0.45, 0.0, 0.0),
                tile="DB_RAIL_SLATE",
            ))

    # Left cluster: rotary selector buttons + emergency stop mushroom button
    for bx, by, tl in [
        (-0.66, -0.18, "TOOL_RED_METAL"), (-0.57, -0.18, "FORKLIFT_AMBER"),
        (-0.48, -0.18, "GARDEN_GREEN_PVC"), (-0.66, -0.07, "FORKLIFT_AMBER"),
        (-0.57, -0.07, "GARDEN_GREEN_PVC"), (-0.48, -0.07, "CHROME_STEEL"),
    ]:
        objs.append(make_box(f"Btn_{bx:.2f}_{by:.2f}", (0.048, 0.042, 0.026),
                             on_desk(bx, by, 0.013), rot=sl_rot, tile=tl))
    objs += [
        make_box("EStopBase", (0.092, 0.088, 0.024), on_desk(-0.79, -0.22, 0.012),
                 rot=sl_rot, tile="GRIT_BIN_YELLOW"),
        make_cyl("EStopCap", 0.036, 0.036, 10, on_desk(-0.79, -0.22, 0.034),
                 rot=sl_rot, tile="HYDRANT_SIGNAL_RED"),
    ]

    # Center cluster: 3 industrial throttle levers in recessed slots
    for li, (lx, ang) in enumerate([(-0.18, -0.35), (0.0, 0.14), (0.18, 0.44)]):
        objs += [
            make_box(f"Slot_{li}", (0.036, 0.185, 0.016), on_desk(lx, -0.14, 0.005),
                     rot=sl_rot, tile="CAST_IRON_DARK"),
            make_cyl(f"LeverArm_{li}", 0.011, 0.115, 6, on_desk(lx, -0.14 + math.sin(ang) * 0.035, 0.055),
                     rot=(slope_rx + ang, 0.0, 0.0), tile="CHROME_STEEL"),
            make_box(f"LeverGrip_{li}", (0.064, 0.034, 0.030),
                     on_desk(lx, -0.14 + math.sin(ang) * 0.068, 0.106),
                     rot=(slope_rx + ang, 0.0, 0.0),
                     tile="TOOL_RED_METAL" if li == 0 else "DARK_PLASTIC_MATTE"),
        ]

    # Right cluster: 2 round analog dial gauges + mimic busbar indicator strip
    for gx in (0.48, 0.69):
        objs += [
            make_cyl(f"DialRim_{gx:.2f}", 0.056, 0.024, 10, on_desk(gx, -0.09, 0.012),
                     rot=sl_rot, tile="CHROME_STEEL"),
            make_cyl(f"DialFace_{gx:.2f}", 0.044, 0.028, 10, on_desk(gx, -0.09, 0.014),
                     rot=sl_rot, tile="PORCELAIN_CERAMIC"),
            make_box(f"DialNdl_{gx:.2f}", (0.008, 0.036, 0.008), on_desk(gx + 0.008, -0.088, 0.030),
                     rot=(slope_rx, 0.0, 0.65 if gx < 0.6 else -0.55), tile="HYDRANT_SIGNAL_RED"),
        ]
    objs += [
        make_box("MimicPlate", (0.40, 0.095, 0.014), on_desk(0.58, -0.24, 0.007),
                 rot=sl_rot, tile="DB_RAIL_SLATE"),
        make_box("MimicBarA", (0.34, 0.014, 0.010), on_desk(0.58, -0.23, 0.015),
                 rot=sl_rot, tile="CHROME_STEEL"),
        make_box("MimicBarB", (0.22, 0.014, 0.010), on_desk(0.54, -0.26, 0.015),
                 rot=sl_rot, tile="FORKLIFT_AMBER"),
    ]

    # Upper monitor bridge: 3 inward-angled monitors with DISTINCT non-repeating screen UVs!
    mon_specs = [
        (-0.56, 0.165, 0.24, "corner"),
        (0.00, 0.205, 0.00, "hero"),
        (0.56, 0.165, -0.24, "dark"),
    ]
    for mi, (mx, my, yaw, scr_mode) in enumerate(mon_specs):
        mw, mh, md = 0.50, 0.30, 0.125
        mz = 1.095
        m_parts = [
            make_cyl(f"MonPed_{mi}", 0.036, 0.10, 6, (mx, my + 0.02, 0.94), tile="DARK_PLASTIC_MATTE"),
            make_box(f"MonCase_{mi}", (mw, md, mh), (mx, my, mz), tile="DARK_PLASTIC_MATTE", bevel=0.006),
            make_box(f"MonFrameT_{mi}", (mw + 0.012, 0.024, 0.022), (mx, my - md * 0.5 - 0.004, mz + mh * 0.5 - 0.011), tile="CHROME_STEEL"),
            make_box(f"MonFrameB_{mi}", (mw + 0.012, 0.024, 0.024), (mx, my - md * 0.5 - 0.004, mz - mh * 0.5 + 0.012), tile="CHROME_STEEL"),
            make_box(f"MonFrameL_{mi}", (0.022, 0.024, mh), (mx - mw * 0.5 + 0.011, my - md * 0.5 - 0.004, mz), tile="CHROME_STEEL"),
            make_box(f"MonFrameR_{mi}", (0.022, 0.024, mh), (mx + mw * 0.5 - 0.011, my - md * 0.5 - 0.004, mz), tile="CHROME_STEEL"),
        ]
        scr = make_box(f"MonScr_{mi}", (mw - 0.048, 0.012, mh - 0.050), (mx, my - md * 0.5 - 0.003, mz),
                       tile="TV_SCREEN_CRACKED", uv_axis="Y")
        if scr_mode == "hero":
            finalize_mat_uv(scr, "TV_SCREEN_CRACKED", uv_mode="fit", uv_axis="Y", flip_x=False)
        elif scr_mode == "corner":
            # Mostly dark glossy CRT with faint diagonal sheen & subtle crack only near lower corner
            finalize_mat_uv(scr, "TV_SCREEN_CRACKED", uv_axis="Y", flip_x=True, uv_subrect=(0.06, 0.05, 0.52, 0.44))
        else:
            # Dark standby glass panel (unbroken reflection band)
            finalize_mat_uv(scr, "TV_SCREEN_CRACKED", uv_axis="Y", flip_x=False, uv_subrect=(0.64, 0.08, 0.96, 0.46))
        m_parts.append(scr)
        transform_group(m_parts, (mx, my, mz), (-0.08, 0.0, yaw))
        objs.extend(m_parts)

    return export_prop(objs, out_dir, "Prop_ControlConsole_V5")


# ---------------------------------------------------------------------------
# 4. Prop_ServerSwitchgearRack_V5 (B 0.96 x T 0.56 x H 1.92 m)
# ---------------------------------------------------------------------------

def build_server_switchgear_rack(out_dir):
    clear_scene()
    w, d = 0.94, 0.48
    objs = [
        # Heavy steel base plinth
        make_box("BasePlinth", (w + 0.02, d + 0.04, 0.10), (0.0, 0.0, 0.05),
                 tile="CAST_IRON_DARK"),
        # Main rigid steel switchgear cabinet (Z = 0.10 .. 1.76 m)
        make_box("Cabinet", (w, d, 1.66), (0.0, 0.02, 0.93),
                 tile="DB_RAIL_SLATE", bevel=0.008),
        # Top drip hood / rim flange
        make_box("TopCap", (w + 0.02, d + 0.03, 0.034), (0.0, 0.02, 1.768),
                 tile="DB_RAIL_SLATE"),
        # Front recessed galvanized steel door panel
        make_box("DoorPanel", (w - 0.09, 0.028, 1.54), (0.0, -0.228, 0.93),
                 tile="GALV_WEATHERED"),
        # Side recessed stiffener frames
        make_box("SideTrimL", (0.018, d - 0.12, 1.32), (-w * 0.5 - 0.004, 0.02, 0.93),
                 tile="GALV_WEATHERED"),
        make_box("SideTrimR", (0.018, d - 0.12, 1.32), (w * 0.5 + 0.004, 0.02, 0.93),
                 tile="GALV_WEATHERED"),
        # Door barrel hinges on left edge + twist-lock handle on right
        make_cyl("HingeTop", 0.014, 0.075, 6, (-0.425, -0.244, 1.46), tile="CHROME_STEEL"),
        make_cyl("HingeMid", 0.014, 0.075, 6, (-0.425, -0.244, 0.93), tile="CHROME_STEEL"),
        make_cyl("HingeBot", 0.014, 0.075, 6, (-0.425, -0.244, 0.36), tile="CHROME_STEEL"),
        make_box("LatchBase", (0.044, 0.026, 0.140), (0.37, -0.248, 0.94), tile="DARK_PLASTIC_MATTE"),
        make_box("LatchLever", (0.024, 0.024, 0.095), (0.37, -0.264, 0.93), tile="CHROME_STEEL"),
    ]
    # Louvered vent banks (upper & lower 3D angled slats)
    for bank_z in (0.30, 1.54):
        objs.append(make_box(f"VentFrame_{bank_z:.2f}", (0.64, 0.014, 0.19),
                             (0.0, -0.242, bank_z), tile="DB_RAIL_SLATE"))
        for si in range(5):
            objs.append(make_box(
                f"Louver_{bank_z:.2f}_{si}", (0.58, 0.016, 0.018),
                (0.0, -0.252, bank_z - 0.068 + si * 0.034),
                rot=(0.48, 0.0, 0.0), tile="CAST_IRON_DARK",
            ))

    # 3 Analog ammeter/voltmeter dial housings (Z = 1.32 m)
    for mx in (-0.25, 0.0, 0.25):
        objs += [
            make_box(f"MeterBox_{mx:.2f}", (0.145, 0.026, 0.125), (mx, -0.248, 1.32),
                     tile="DARK_PLASTIC_MATTE"),
            make_box(f"MeterFace_{mx:.2f}", (0.115, 0.014, 0.095), (mx, -0.256, 1.32),
                     tile="PORCELAIN_CERAMIC"),
            make_box(f"MeterArc_{mx:.2f}", (0.092, 0.010, 0.008), (mx, -0.260, 1.345),
                     tile="DARK_PLASTIC_MATTE"),
            make_box(f"MeterNdl_{mx:.2f}", (0.006, 0.010, 0.056), (mx + 0.008, -0.261, 1.318),
                     rot=(0.0, -0.45 if mx == 0.0 else (0.35 if mx < 0 else -0.15), 0.0),
                     tile="HYDRANT_SIGNAL_RED"),
        ]

    # Status lamp bar (4 pilot indicators) + 2 rotary switches (emergency disconnect!)
    for li, (lx, tl) in enumerate([
        (-0.26, "GARDEN_GREEN_PVC"), (-0.16, "GARDEN_GREEN_PVC"),
        (-0.06, "FORKLIFT_AMBER"), (0.04, "HYDRANT_SIGNAL_RED"),
    ]):
        objs += [
            make_cyl(f"LampBezel_{li}", 0.022, 0.018, 8, (lx, -0.246, 1.15),
                     (math.pi * 0.5, 0.0, 0.0), tile="CHROME_STEEL"),
            make_cyl(f"LampLens_{li}", 0.015, 0.022, 8, (lx, -0.254, 1.15),
                     (math.pi * 0.5, 0.0, 0.0), tile=tl),
        ]
    objs += [
        make_box("SwPlate", (0.110, 0.018, 0.110), (0.24, -0.248, 1.14), tile="GRIT_BIN_YELLOW"),
        make_box("SwKnob", (0.026, 0.036, 0.088), (0.24, -0.268, 1.14), rot=(0.0, 0.55, 0.0),
                 tile="HYDRANT_SIGNAL_RED"),
    ]

    # Prominent yellow-black high-voltage warning sign (QUARANTINE_SIGN_RUST from NATURE_V5)
    objs += [
        make_box("SignBack", (0.28, 0.012, 0.25), (-0.06, -0.245, 0.86), tile="CAST_IRON_DARK"),
        make_box("SignFace", (0.265, 0.010, 0.235), (-0.06, -0.252, 0.86),
                 tile="QUARANTINE_SIGN_RUST", uv_mode="fit", uv_axis="Y"),
    ]

    # Overhead steel conduit risers + cable junction box (exact top H == 1.92 m)
    objs += [
        make_box("TopJBox", (0.30, 0.22, 0.115), (0.18, 0.06, 1.842), tile="CAST_IRON_DARK"),
        make_cyl("CondFlangeL", 0.056, 0.022, 8, (-0.28, 0.06, 1.790), tile="CAST_IRON_DARK"),
        make_cyl("CondFlangeM", 0.056, 0.022, 8, (-0.12, 0.06, 1.790), tile="CAST_IRON_DARK"),
        make_tube_path("CondPipeL", [(-0.28, 0.06, 1.79), (-0.28, 0.06, 1.895), (-0.28, 0.22, 1.895)],
                       radius=0.026, segs=6, tile="GALV_WEATHERED"),
        make_tube_path("CondPipeM", [(-0.12, 0.06, 1.79), (-0.12, 0.06, 1.895), (-0.12, 0.22, 1.895)],
                       radius=0.026, segs=6, tile="GALV_WEATHERED"),
        make_cyl("TopBolt", 0.022, 0.032, 6, (0.39, 0.18, 1.800), tile="GALV_WEATHERED"),
    ]
    return export_prop(objs, out_dir, "Prop_ServerSwitchgearRack_V5")


# ---------------------------------------------------------------------------
# 5. Prop_TavernBarCounter_V5 (B 2.02 x T 0.76 x H 1.18 m)
# ---------------------------------------------------------------------------

def build_tavern_bar_counter(out_dir):
    clear_scene()
    w = 2.02
    # Counter sits along rear (+Y: -0.02 .. +0.38), top lip overhangs to -0.08
    # 2 stools tucked neatly in front (-Y: -0.37 .. -0.07) -> exact total T = 0.75 m <= 0.76 m!
    objs = [
        # Counter plinth kickboard & recessed dark toe-kick
        make_box("BarKick", (w - 0.10, 0.36, 0.085), (0.0, 0.20, 0.042),
                 tile="WALNUT_VENEER", bevel=0.004),
        # Main panelled bar corpus
        make_box("BarBody", (w - 0.06, 0.39, 0.875), (0.0, 0.185, 0.520),
                 tile="WALNUT_VENEER", bevel=0.006),
        # Solid overhanging oak bar counter slab (Z = 0.955 .. 1.000 m)
        make_box("BarTopSub", (w - 0.02, 0.44, 0.024), (0.0, 0.155, 0.962),
                 tile="WALNUT_VENEER", bevel=0.005),
        make_box("BarTopSlab", (w, 0.46, 0.036), (0.0, 0.150, 0.986),
                 tile="OAK_LIGHT", bevel=0.010),
        # Low inner service rim along back edge (+Y)
        make_box("BarBackLip", (w, 0.034, 0.040), (0.0, 0.362, 1.016),
                 tile="OAK_LIGHT", bevel=0.005),
    ]
    # 4 recessed framed oak wainscot panels on front facade (-Y) + dark corner stiles
    for sx in (-0.94, -0.47, 0.0, 0.47, 0.94):
        objs.append(make_box(f"BarStile_{sx:.2f}", (0.060, 0.026, 0.79), (sx, -0.014, 0.525),
                             tile="WALNUT_VENEER", bevel=0.004))
    for px in (-0.705, -0.235, 0.235, 0.705):
        objs.append(make_box(f"BarPanel_{px:.2f}", (0.370, 0.018, 0.65), (px, -0.010, 0.525),
                             tile="OAK_LIGHT", bevel=0.006))
    # Chrome footrail + 3 mounting brackets along front
    objs.append(make_cyl("FootRail", 0.016, w - 0.12, 8, (0.0, -0.065, 0.175),
                         rot=(0.0, math.pi * 0.5, 0.0), tile="CHROME_STEEL"))
    for bx in (-0.76, 0.0, 0.76):
        objs.append(make_rod_between(f"RailBrk_{bx:.2f}", (bx, -0.01, 0.175), (bx, -0.065, 0.175),
                                     radius=0.010, segs=6, tile="CHROME_STEEL"))

    # Twin chrome German beer tap tower (Zapfanlage) + drip tray (top Z == 1.180 m!)
    tx = 0.24
    objs += [
        make_box("DripTray", (0.36, 0.16, 0.018), (tx, 0.06, 1.008), tile="CHROME_STEEL", bevel=0.003),
        make_box("DripGrille", (0.32, 0.125, 0.012), (tx, 0.06, 1.016), tile="DARK_PLASTIC_MATTE", bevel=0.0),
        make_cyl("TapBase", 0.056, 0.022, 12, (tx, 0.20, 1.012), tile="CHROME_STEEL"),
        make_cyl("TapCol", 0.036, 0.145, 10, (tx, 0.20, 1.092), tile="CHROME_STEEL"),
        make_box("TapBridge", (0.24, 0.058, 0.044), (tx, 0.19, 1.158), tile="CHROME_STEEL", bevel=0.008),
    ]
    for fx in (tx - 0.075, tx + 0.075):
        objs += [
            make_cyl(f"Faucet_{fx:.2f}", 0.012, 0.070, 8, (fx, 0.135, 1.148),
                     rot=(math.pi * 0.5 + 0.15, 0.0, 0.0), tile="CHROME_STEEL"),
            make_cyl(f"Spout_{fx:.2f}", 0.008, 0.040, 6, (fx, 0.105, 1.124), tile="CHROME_STEEL"),
            make_cyl(f"TapKnob_{fx:.2f}", 0.012, 0.068, 8, (fx, 0.145, 1.186 - 0.025),
                     rot=(0.35, 0.0, 0.0), tile="WALNUT_VENEER", r2=0.016),
        ]
    # 2 small tavern beer mugs / steins resting on bar top (left side)
    for mx, my in [(-0.38, 0.14), (-0.54, 0.22)]:
        objs += [
            make_cyl(f"Coaster_{mx:.2f}", 0.044, 0.006, 8, (mx, my, 1.006), tile="CURTAIN_LINEN_WORN"),
            make_cyl(f"Mug_{mx:.2f}", 0.032, 0.105, 8, (mx, my, 1.061), tile="PORCELAIN_CERAMIC"),
            make_cyl(f"MugRim_{mx:.2f}", 0.034, 0.012, 8, (mx, my, 1.114), tile="CHROME_STEEL"),
            make_box(f"MugHdl_{mx:.2f}", (0.024, 0.010, 0.056), (mx + 0.038, my, 1.062), tile="CHROME_STEEL"),
        ]

    # 2 bar stools slightly staggered in front (max front Y = -0.378 -> total depth ~0.76 m!)
    for si, (sx, sy, syaw) in enumerate([(-0.56, -0.225, 0.18), (0.50, -0.220, -0.24)]):
        st_parts = [
            make_cyl(f"StSeatWood_{si}", 0.146, 0.026, 12, (sx, sy, 0.700), tile="WALNUT_VENEER"),
            make_cyl(f"StPad_{si}", 0.142, 0.034, 12, (sx, sy, 0.728), tile="RUG_WOVEN_RUST",
                     uv_subrect=(0.14, 0.14, 0.34, 0.34), uv_axis="Z"),
            make_ring_torus(f"StRing_{si}", 0.128, 0.010, 10, 5, (sx, sy, 0.220), tile="CHROME_STEEL"),
        ]
        for li in range(4):
            a = math.pi * 0.25 + li * math.pi * 0.5
            p_top = (sx + math.cos(a) * 0.095, sy + math.sin(a) * 0.095, 0.692)
            p_bot = (sx + math.cos(a) * 0.148, sy + math.sin(a) * 0.148, 0.004)
            st_parts.append(make_rod_between(f"StLeg_{si}_{li}", p_bot, p_top,
                                             radius=0.014, segs=5, tile="WALNUT_VENEER"))
        transform_group(st_parts, (sx, sy, 0.0), (0.0, 0.0, syaw))
        objs.extend(st_parts)

    return export_prop(objs, out_dir, "Prop_TavernBarCounter_V5")


# ---------------------------------------------------------------------------
# 6. Prop_DeliBakeryDisplay_V5 (B 1.82 x T 0.78 x H 1.18 m)
# ---------------------------------------------------------------------------

def build_deli_bakery_display(out_dir):
    clear_scene()
    w = 1.82
    objs = [
        # Recessed dark plinth kickplate
        make_box("KickPlate", (w - 0.08, 0.64, 0.095), (0.0, 0.04, 0.048),
                 tile="DARK_PLASTIC_MATTE", bevel=0.004),
        # White enameled refrigerated lower base cabinet (Z = 0.09 .. 0.68 m)
        make_box("LowerBase", (w, 0.72, 0.59), (0.0, 0.01, 0.388),
                 tile="WHITE_APPLIANCE", bevel=0.010),
        # Signature red German bakery/deli trim band + chrome pinstripe rails
        make_box("RedStripe", (w + 0.006, 0.022, 0.095), (0.0, -0.352, 0.545),
                 tile="TOOL_RED_METAL", bevel=0.003),
        make_box("TrimBot", (w + 0.008, 0.026, 0.018), (0.0, -0.352, 0.490),
                 tile="CHROME_STEEL", bevel=0.002),
        make_box("TrimTop", (w + 0.008, 0.026, 0.018), (0.0, -0.352, 0.600),
                 tile="CHROME_STEEL", bevel=0.002),
        # Front vertical steel bumper bar / cooling vent grill
        make_box("VentStrip", (w - 0.24, 0.018, 0.095), (0.0, -0.350, 0.245),
                 tile="DARK_PLASTIC_MATTE", bevel=0.002),
        # Brushed stainless work/display deck (Z = 0.68 .. 0.72 m, full 0.78 m depth)
        make_box("SteelDeck", (w, 0.78, 0.040), (0.0, 0.00, 0.702),
                 tile="CHROME_STEEL", bevel=0.006),
        # Low front red sneeze-lip retaining rim along angled vitrine bottom
        make_box("FrontLip", (w, 0.036, 0.068), (0.0, -0.372, 0.742),
                 tile="TOOL_RED_METAL", bevel=0.005),
        # Rear white service ledge overhang & narrow cash/wrapping strip
        make_box("RearWall", (w, 0.046, 0.220), (0.0, 0.365, 0.815),
                 tile="WHITE_APPLIANCE", bevel=0.005),
        # Top serving flat counter cap (non-coplanar, bright stainless trim, exact H == 1.18 m!)
        make_box("TopCapFrame", (w, 0.30, 0.024), (0.0, 0.02, 1.164),
                 tile="CHROME_STEEL", bevel=0.002),
        make_box("TopCapSteel", (w - 0.08, 0.24, 0.010), (0.0, 0.02, 1.175),
                 tile="WHITE_APPLIANCE"),
    ]
    # Open-front slanted showcase ribs (so Unity URP opaque atlas lets the 2 interior tiers shine!)
    for sx in (-w * 0.5 + 0.022, -0.30, 0.30, w * 0.5 - 0.022):
        # Slanted front chrome mullion from (Y=-0.37, Z=0.75) up to (Y=-0.12, Z=1.165)
        objs.append(make_rod_between(
            f"VitRib_{sx:.2f}", (sx, -0.365, 0.755), (sx, -0.120, 1.162),
            radius=0.014 if abs(sx) > 0.5 else 0.009, segs=6, tile="CHROME_STEEL",
        ))
    # Side white structural cheek wings supporting the angled vitrine
    for sx in (-w * 0.5 + 0.018, w * 0.5 - 0.018):
        cheek_yz = [
            (-0.372, 0.720), (0.375, 0.720), (0.375, 0.920),
            (0.165, 1.175), (-0.125, 1.175), (-0.372, 0.765),
        ]
        objs.append(make_extruded_poly_x(
            f"VitCheek_{sx:.2f}", cheek_yz, 0.036, x_center=sx,
            tile="WHITE_APPLIANCE", bevel=0.005,
        ))
    # Slanted horizontal top header bar linking mullions
    objs.append(make_box("FrontHeader", (w - 0.04, 0.032, 0.024), (0.0, -0.122, 1.162),
                         tile="CHROME_STEEL", bevel=0.003))

    # 2 Tiered display shelves (clearly visible from front -Y & 3/4 view!)
    # Tier 1 (lower tilted trays across front)
    for tx, tl in [(-0.56, "CHROME_STEEL"), (0.0, "PORCELAIN_CERAMIC"), (0.56, "CHROME_STEEL")]:
        objs.append(make_box(f"TrayLow_{tx:.2f}", (0.50, 0.34, 0.018), (tx, -0.14, 0.758),
                             rot=(-0.10, 0.0, 0.0), tile=tl, bevel=0.004))
    # Tier 2 (elevated rear rack shelf on 3 chrome risers)
    for rx in (-0.64, 0.0, 0.64):
        objs.append(make_cyl(f"RackPost_{rx:.2f}", 0.012, 0.21, 6, (rx, 0.14, 0.83), tile="CHROME_STEEL"))
    objs.append(make_box("RackDeck", (w - 0.14, 0.26, 0.018), (0.0, 0.10, 0.935),
                         rot=(-0.08, 0.0, 0.0), tile="CHROME_STEEL", bevel=0.003))

    # Bakery loaves, rustic rolls & deli platters seated cleanly on both tiers
    # Tier 1 left: 3 rustic bread loaves
    for lx, ly, lrot in [(-0.69, -0.16, 0.08), (-0.54, -0.12, -0.10), (-0.42, -0.18, 0.16)]:
        objs.append(make_box(f"Loaf_{lx:.2f}", (0.11, 0.21, 0.068), (lx, ly, 0.798),
                             rot=(-0.10, 0.0, lrot), tile="OAK_LIGHT", bevel=0.020, segs=1, smooth=True))
    # Tier 1 center: 4 dark rye rolls/buns on white ceramic platter
    for bx, by in [(-0.10, -0.19), (0.06, -0.17), (-0.06, -0.09), (0.11, -0.08)]:
        objs.append(make_cyl(f"Roll_{bx:.2f}_{by:.2f}", 0.044, 0.036, 8, (bx, by, 0.785),
                             tile="WALNUT_VENEER", smooth=True))
    # Tier 1 right: sliced sausage/cheese block trays
    objs += [
        make_box("DeliBlockA", (0.18, 0.13, 0.056), (0.48, -0.14, 0.794),
                 rot=(-0.10, 0.0, 0.12), tile="RUG_WOVEN_RUST", uv_subrect=(0.14, 0.14, 0.34, 0.34), uv_axis="Z", bevel=0.010, smooth=True),
        make_box("DeliBlockB", (0.16, 0.11, 0.048), (0.68, -0.13, 0.790),
                 rot=(-0.10, 0.0, -0.08), tile="CURTAIN_LINEN_WORN", bevel=0.008, smooth=True),
    ]
    # Tier 2 upper shelf: 3 trays + pastries/loaves
    for ux in (-0.54, 0.0, 0.54):
        objs += [
            make_box(f"TrayUp_{ux:.2f}", (0.46, 0.20, 0.016), (ux, 0.10, 0.952),
                     rot=(-0.08, 0.0, 0.0), tile="PORCELAIN_CERAMIC"),
            make_box(f"UpItemA_{ux:.2f}", (0.14, 0.11, 0.046), (ux - 0.10, 0.10, 0.980),
                     rot=(-0.08, 0.0, 0.06), tile="OAK_LIGHT" if ux < 0.2 else "RUG_WOVEN_RUST",
                     uv_subrect=(0.14, 0.14, 0.34, 0.34) if ux >= 0.2 else None, uv_axis="Z"),
            make_box(f"UpItemB_{ux:.2f}", (0.13, 0.10, 0.042), (ux + 0.11, 0.10, 0.978),
                     rot=(-0.08, 0.0, -0.10), tile="WALNUT_VENEER" if ux < 0 else "OAK_LIGHT"),
        ]
    # Small price tag wedges along front tier
    for ptx in (-0.56, 0.0, 0.56):
        objs.append(make_box(f"PriceTag_{ptx:.2f}", (0.068, 0.010, 0.036), (ptx, -0.325, 0.785),
                             rot=(-0.45, 0.0, 0.0), tile="WHITE_APPLIANCE"))

    return export_prop(objs, out_dir, "Prop_DeliBakeryDisplay_V5")


# ---------------------------------------------------------------------------
# 7. Prop_GreenhousePlantTable_V5 (B 1.72 x T 0.74 x H 1.02 m)
# ---------------------------------------------------------------------------

def build_greenhouse_plant_table(out_dir):
    clear_scene()
    w, d = 1.72, 0.74
    objs = []
    # 4 sturdy galvanized corner legs + foot pads (Z = 0.0 .. 0.80 m)
    for lx in (-0.80, 0.80):
        for ly in (-0.31, 0.31):
            objs += [
                make_box(f"Leg_{lx:.2f}_{ly:.2f}", (0.048, 0.048, 0.79), (lx, ly, 0.400),
                         tile="GALV_WEATHERED"),
                make_box(f"Foot_{lx:.2f}_{ly:.2f}", (0.072, 0.072, 0.018), (lx, ly, 0.009),
                         tile="CAST_IRON_DARK"),
            ]
        objs += [
            make_box(f"SideLow_{lx:.2f}", (0.036, 0.62, 0.036), (lx, 0.0, 0.215),
                     tile="GALV_WEATHERED"),
            make_box(f"SideTop_{lx:.2f}", (0.036, 0.62, 0.048), (lx, 0.0, 0.735),
                     tile="GALV_WEATHERED"),
        ]
    # Lower slatted raw-wood storage shelf (Z = 0.24 m)
    for sy in (-0.23, -0.115, 0.0, 0.115, 0.23):
        objs.append(make_box(f"LowSlat_{sy:.2f}", (w - 0.10, 0.086, 0.024), (0.0, sy, 0.242),
                             tile="WOOD_SPOOL_RAW"))
    # Upper potting tray rim (B 1.72 x T 0.74 m, Z = 0.72 .. 0.82 m)
    objs += [
        make_box("TrayFloor", (w - 0.04, d - 0.04, 0.032), (0.0, 0.0, 0.734),
                 tile="GALV_WEATHERED"),
        make_box("RimFront", (w, 0.036, 0.105), (0.0, -d * 0.5 + 0.018, 0.772),
                 tile="WOOD_SPOOL_RAW", bevel=0.004),
        make_box("RimBack", (w, 0.036, 0.105), (0.0, d * 0.5 - 0.018, 0.772),
                 tile="WOOD_SPOOL_RAW"),
        make_box("RimLeft", (0.036, d - 0.07, 0.105), (-w * 0.5 + 0.018, 0.0, 0.772),
                 tile="WOOD_SPOOL_RAW"),
        make_box("RimRight", (0.036, d - 0.07, 0.105), (w * 0.5 - 0.018, 0.0, 0.772),
                 tile="WOOD_SPOOL_RAW"),
    ]
    # Dark potting soil bed inside tray (slightly organic undulated top mesh!)
    bm_soil = bmesh.new()
    bmesh.ops.create_grid(bm_soil, x_segments=4, y_segments=2, size=1.0)
    bmesh.ops.scale(bm_soil, vec=Vector(((w - 0.09) * 0.5, (d - 0.09) * 0.5, 1.0)), verts=bm_soil.verts)
    for v in bm_soil.verts:
        mound = 0.016 * math.sin(v.co.x * 4.5 + 0.5) * math.cos(v.co.y * 5.0)
        v.co.z = 0.790 + mound
    top_faces = list(bm_soil.faces)
    res = bmesh.ops.extrude_face_region(bm_soil, geom=top_faces)
    ext_verts = [g for g in res["geom"] if isinstance(g, bmesh.types.BMVert)]
    for v in ext_verts:
        v.co.z = 0.742
    objs.append(_new_obj_from_bm("SoilBed", bm_soil, tile="SOIL_MULCH_DARK", uv_scale=0.92, smooth=True))

    # 2 Black plastic seedling trays resting on the soil bed (left-back & right-front corners)
    for ti, (tx, ty) in enumerate([(-0.58, 0.15), (0.58, -0.09)]):
        objs += [
            make_box(f"SeedTray_{ti}", (0.34, 0.24, 0.042), (tx, ty, 0.812),
                     rot=(0.0, 0.0, 0.07 if ti == 0 else -0.09), tile="CAST_IRON_DARK"),
            make_box(f"SeedSoil_{ti}", (0.30, 0.20, 0.036), (tx, ty, 0.822),
                     rot=(0.0, 0.0, 0.07 if ti == 0 else -0.09), tile="SOIL_MULCH_DARK"),
        ]
        for gx in (-0.08, 0.08):
            objs.append(make_foliage_tuft(
                f"Sprout_{ti}_{gx:.2f}", (tx + gx, ty, 0.834), scale=0.036, seed=ti * 5 + int(gx * 20),
            ))

    # 5 Terracotta pots with flared rims & autumn seedlings (total max Z == 1.02 m!)
    pot_specs = [
        (-0.22, -0.11, 0.068, 0.092, 0.130, 0.076, 1),
        (-0.02, 0.13, 0.062, 0.086, 0.122, 0.070, 2),
        (0.20, -0.06, 0.074, 0.098, 0.138, 0.084, 3),
        (0.36, 0.16, 0.058, 0.080, 0.116, 0.064, 4),
        (-0.44, -0.17, 0.056, 0.078, 0.112, 0.062, 5),
    ]
    for pi, (px, py, rb, rt, ph, fs, sd) in enumerate(pot_specs):
        rim_h = 0.026
        prof = [
            (rb, 0.0),
            (rt * 0.90, ph - rim_h),
            (rt, ph - rim_h),
            (rt, ph),
            (rt * 0.78, ph),
        ]
        base_z = 0.786
        objs.append(make_lathe(f"TerraPot_{pi}", prof, segs=8, loc=(px, py, base_z), tile="TERRACOTTA_CLAY"))
        objs.append(make_cyl(f"PotSoil_{pi}", rt * 0.78, 0.020, 6, (px, py, base_z + ph - 0.016),
                             tile="SOIL_MULCH_DARK"))
        objs.append(make_foliage_tuft(f"PotPlant_{pi}", (px, py, base_z + ph - 0.006), scale=fs, seed=sd))
        for li in range(2):
            yaw = sd * 1.1 + li * math.pi
            objs.append(make_solid_leaf_blade(
                f"Leaf_{pi}_{li}", (px, py, base_z + ph + 0.010), yaw=yaw,
                pitch=-0.62 - 0.10 * (li % 2), length=fs * 1.45, width=fs * 0.56,
            ))

    # Small green PVC watering can resting on lower wooden shelf (extra greenhouse storytelling!)
    wx, wy = -0.34, 0.02
    objs += [
        make_cyl("CanBody", 0.095, 0.21, 8, (wx, wy, 0.358), tile="GARDEN_GREEN_PVC", r2=0.072),
        make_rod_between("CanSpout", (wx + 0.075, wy, 0.31), (wx + 0.24, wy, 0.45),
                         radius=0.014, segs=5, tile="GARDEN_GREEN_PVC"),
        make_cyl("CanRose", 0.028, 0.022, 6, (wx + 0.248, wy, 0.456), rot=(0.0, 0.90, 0.0), tile="GALV_WEATHERED"),
        make_tube_path("CanHandle", [
            (wx - 0.06, wy, 0.455), (wx - 0.145, wy, 0.42),
            (wx - 0.145, wy, 0.31), (wx - 0.08, wy, 0.285),
        ], radius=0.011, segs=4, tile="GARDEN_GREEN_PVC"),
        make_lathe("LowPotA", [(0.068, 0.0), (0.096, 0.13), (0.104, 0.155), (0.086, 0.155)],
                   segs=7, loc=(0.46, 0.02, 0.254), tile="TERRACOTTA_CLAY"),
        make_lathe("LowPotB", [(0.056, 0.0), (0.078, 0.10), (0.085, 0.122), (0.068, 0.122)],
                   segs=7, loc=(0.64, -0.06, 0.254), tile="TERRACOTTA_CLAY"),
    ]
    return export_prop(objs, out_dir, "Prop_GreenhousePlantTable_V5")


# ---------------------------------------------------------------------------
# 8. Prop_IndustrialValveManifold_V5 (B 1.62 x T 0.68 x H 1.48 m)
# ---------------------------------------------------------------------------

def _make_flange_ring(name, x, y, z, outer_r, inner_pipe_r, axis="X", tile="CAST_IRON_DARK"):
    rot = (0.0, math.pi * 0.5, 0.0) if axis == "X" else ((math.pi * 0.5, 0.0, 0.0) if axis == "Y" else (0.0, 0.0, 0.0))
    return make_cyl(name, outer_r, 0.036, 8, (x, y, z), rot=rot, tile=tile)


def _make_valve_wheel(name, x, y, z, radius=0.145, mat_tile="HYDRANT_SIGNAL_RED"):
    """Gate valve body + stem + bright red spoked handwheel facing front (-Y)."""
    parts = [
        make_box(f"{name}_Body", (0.125, 0.125, 0.135), (x, y, z), tile="CAST_IRON_DARK"),
        make_cyl(f"{name}_Stem", 0.020, 0.155, 6, (x, y - 0.11, z), rot=(math.pi * 0.5, 0.0, 0.0), tile="CHROME_STEEL"),
        make_cyl(f"{name}_Nut", 0.026, 0.032, 6, (x, y - 0.18, z), rot=(math.pi * 0.5, 0.0, 0.0), tile="CAST_IRON_DARK"),
        make_ring_torus(f"{name}_Rim", radius, 0.020, 10, 5, (x, y - 0.175, z),
                        rot=(math.pi * 0.5, 0.0, 0.0), tile=mat_tile),
    ]
    for si in range(4):
        ang = si * (math.pi * 0.5) + math.pi * 0.25
        p_end = (x + math.cos(ang) * radius, y - 0.175, z + math.sin(ang) * radius)
        parts.append(make_rod_between(f"{name}_Spoke_{si}", (x, y - 0.175, z), p_end,
                                      radius=0.011, segs=4, tile=mat_tile))
    return parts


def build_industrial_valve_manifold(out_dir):
    clear_scene()
    w, d = 1.62, 0.68
    objs = [
        # Heavy bolted steel skid plinth (exact 1.62 x 0.68 m)
        make_box("SkidBase", (w, d, 0.115), (0.0, 0.0, 0.058), tile="DB_RAIL_SLATE", bevel=0.006),
        make_box("SkidWarnEdge", (w - 0.08, 0.020, 0.050), (0.0, -d * 0.5 - 0.002, 0.060),
                 tile="SAFETY_ORANGE_STRIPE", uv_mode="fit", uv_axis="Y"),
    ]
    for sx in (-0.60, 0.60):
        objs += [
            make_box(f"Stanchion_{sx:.2f}", (0.075, 0.14, 1.06), (sx, 0.18, 0.64),
                     tile="CAST_IRON_DARK"),
            make_box(f"SaddleLow_{sx:.2f}", (0.090, 0.34, 0.058), (sx, 0.02, 0.34),
                     tile="DB_RAIL_SLATE"),
            make_box(f"SaddleUp_{sx:.2f}", (0.090, 0.24, 0.054), (sx, 0.10, 0.84),
                     tile="DB_RAIL_SLATE"),
        ]

    # Lower thick pressurized header pipe (GALV_WEATHERED, horizontal along X)
    objs.append(make_cyl("HeaderLow", 0.095, w - 0.08, 10, (0.0, -0.05, 0.44),
                         rot=(0.0, math.pi * 0.5, 0.0), tile="GALV_WEATHERED"))
    for fx in (-0.75, -0.22, 0.22, 0.75):
        objs.append(_make_flange_ring(f"FLow_{fx:.2f}", fx, -0.05, 0.44, 0.145, 0.095, axis="X"))
    # Upper thick hazard-amber steam/gas header pipe (FORKLIFT_AMBER)
    objs.append(make_cyl("HeaderUp", 0.082, w - 0.16, 10, (0.0, 0.08, 0.94),
                         rot=(0.0, math.pi * 0.5, 0.0), tile="FORKLIFT_AMBER"))
    for fx in (-0.70, -0.22, 0.22, 0.70):
        objs.append(_make_flange_ring(f"FUp_{fx:.2f}", fx, 0.08, 0.94, 0.128, 0.082, axis="X"))

    # 3 vertical cross-riser pipes connecting headers + top manifold arch peaking at exact H = 1.48 m!
    for ri, rx in enumerate((-0.44, 0.0, 0.44)):
        top_z = 1.44 if ri == 1 else 1.28
        objs += [
            make_cyl(f"Riser_{ri}", 0.048, top_z - 0.40, 8, (rx, 0.02, 0.40 + (top_z - 0.40) * 0.5),
                     tile="GALV_WEATHERED"),
            _make_flange_ring(f"FRisB_{ri}", rx, 0.02, 0.60, 0.078, 0.048, axis="Z"),
            _make_flange_ring(f"FRisT_{ri}", rx, 0.02, 1.12 if ri != 1 else 1.22, 0.078, 0.048, axis="Z"),
        ]
        objs.append(make_tube_path(
            f"TopElbow_{ri}",
            [(rx, 0.02, top_z - 0.04), (rx, 0.02, top_z), (rx, 0.19, top_z), (rx, 0.19, 0.94)],
            radius=0.040, segs=6, tile="FORKLIFT_AMBER" if ri == 1 else "GALV_WEATHERED",
        ))

    objs += _make_valve_wheel("ValveL", -0.44, -0.05, 0.44, radius=0.145)
    objs += _make_valve_wheel("ValveC", 0.00, 0.08, 0.94, radius=0.155)
    objs += _make_valve_wheel("ValveR", 0.44, -0.05, 0.44, radius=0.145)

    for gi, (gx, gy, gz) in enumerate([(-0.44, 0.02, 1.38), (0.44, 0.02, 1.38)]):
        objs += [
            make_cyl(f"GaugeStem_{gi}", 0.011, 0.10, 5, (gx, gy, gz - 0.07), tile="CHROME_STEEL"),
            make_cyl(f"GaugeCase_{gi}", 0.058, 0.036, 9, (gx, gy, gz), rot=(math.pi * 0.5, 0.0, 0.0), tile="CHROME_STEEL"),
            make_cyl(f"GaugeDial_{gi}", 0.046, 0.038, 9, (gx, gy - 0.002, gz), rot=(math.pi * 0.5, 0.0, 0.0), tile="PORCELAIN_CERAMIC"),
            make_box(f"GaugeNdl_{gi}", (0.007, 0.008, 0.036), (gx + 0.008, gy - 0.023, gz + 0.008),
                     rot=(0.0, 0.55 if gi == 0 else -0.42, 0.0), tile="HYDRANT_SIGNAL_RED"),
        ]

    objs.append(make_cyl("DrainStub", 0.028, 0.12, 6, (0.76, -0.05, 0.24), tile="CAST_IRON_DARK"))
    return export_prop(objs, out_dir, "Prop_IndustrialValveManifold_V5")


# ---------------------------------------------------------------------------
# Registry & Look-Dev Sheet Configuration
# ---------------------------------------------------------------------------

ASSET_BUILDERS = {
    "Prop_ChurchPew_V5": build_church_pew,
    "Prop_ChurchAltarLectern_V5": build_church_altar_lectern,
    "Prop_ControlConsole_V5": build_control_console,
    "Prop_ServerSwitchgearRack_V5": build_server_switchgear_rack,
    "Prop_TavernBarCounter_V5": build_tavern_bar_counter,
    "Prop_DeliBakeryDisplay_V5": build_deli_bakery_display,
    "Prop_GreenhousePlantTable_V5": build_greenhouse_plant_table,
    "Prop_IndustrialValveManifold_V5": build_industrial_valve_manifold,
}

LOOKDEV_ITEMS = [
    ("Prop_ChurchPew_V5", "01 CHURCH PEW", 34, 20, 3.25),
    ("Prop_ChurchAltarLectern_V5", "02 ALTAR LECTERN", 28, 22, 3.20),
    ("Prop_ControlConsole_V5", "03 CTRL CONSOLE", 28, 24, 3.25),
    ("Prop_ServerSwitchgearRack_V5", "04 SWITCHGEAR", 28, 14, 3.95),
    ("Prop_TavernBarCounter_V5", "05 TAVERN BAR", 32, 22, 3.35),
    ("Prop_DeliBakeryDisplay_V5", "06 DELI DISPLAY", 32, 22, 3.25),
    ("Prop_GreenhousePlantTable_V5", "07 PLANT TABLE", 32, 24, 3.25),
    ("Prop_IndustrialValveManifold_V5", "08 VALVE MANIFLD", 30, 20, 3.35),
]


def render_poi_specials_lookdev(out_dir=DEFAULT_OUT, lookdev_out=None, samples=20):
    items = [
        {
            "fbx": os.path.join(out_dir, f"{name}.fbx"),
            "label": label,
            "yaw_deg": yaw,
            "pitch_deg": pitch,
            "dist_mul": dist,
        }
        for name, label, yaw, pitch, dist in LOOKDEV_ITEMS
    ]
    if not lookdev_out:
        lookdev_out = os.path.join(REPO_ROOT, "Temp", "lookdev_06_poi_specials_v5.png")
    os.makedirs(os.path.dirname(os.path.abspath(lookdev_out)), exist_ok=True)
    baker.render_lookdev_sheet_v5(
        items, lookdev_out, cols=4, cell_w=560, cell_h=380, samples=samples, atlas_dir=baker.ATLAS_DIR
    )


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=DEFAULT_OUT)
    parser.add_argument("--all", action="store_true")
    parser.add_argument("--lookdev", action="store_true")
    parser.add_argument("--lookdev-out", default="")
    parser.add_argument("--samples", type=int, default=20)
    parser.add_argument("--only", nargs="*", default=[])
    args, _ = parser.parse_known_args(argv)

    os.makedirs(args.out, exist_ok=True)
    if args.only:
        targets = [k.removesuffix(".fbx") for k in args.only]
    elif args.all or not args.lookdev:
        targets = list(ASSET_BUILDERS.keys())
    else:
        targets = []

    stats = []
    for key in targets:
        if key not in ASSET_BUILDERS:
            raise ValueError(f"Unknown V5 POI special prop '{key}'.")
        st = ASSET_BUILDERS[key](args.out)
        if st:
            stats.append(st)

    if stats:
        tris_list = [s["tris"] for s in stats]
        avg_t = sum(tris_list) / float(len(tris_list))
        print(
            f"[V5 POI] SUMMARY: {len(stats)}/{len(ASSET_BUILDERS)} exported -> {args.out} "
            f"| tris min={min(tris_list)} max={max(tris_list)} avg={avg_t:.1f}"
        )

    if args.lookdev:
        render_poi_specials_lookdev(args.out, lookdev_out=args.lookdev_out or None, samples=args.samples)


if __name__ == "__main__":
    main()
