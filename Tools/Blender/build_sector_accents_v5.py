"""
ZSE Map-Pipeline v5 — Single-Owner Blender 5.0 Sector Accent Props (Map02-Map06)
================================================================================
Exports 14 sector-specific V5 storytelling/cover props to:
  Assets/_Project/Art/Models/Environment/V5/SectorAccents/

Map02 Altstadt (3):
  1. Prop_S02_MarketStall_V5           (wooden stall, pitched tarp, crates)
  2. Prop_S02_CafeTableSet_V5          (round bistro table, 3 chairs, tilted parasol)
  3. Prop_S02_HistoricBollardTrough_V5 (cast-iron bollards + chain, stone trough + autumn shrubs)

Map03 Klaerwerk (3):
  4. Prop_S03_PipeRack_V5              (steel cradles + timber chocks, 5 stacked hollow pipes)
  5. Prop_S03_PumpSkid_V5              (mobile pump skid, motor w/ fins, volute, gauge, hose)
  6. Prop_S03_MaintScaffold_V5         (rolling aluminum scaffold tower, deck, rails, casters)

Map04 Klinik (3):
  7. Prop_S04_TriagePrivacyScreen_V5   (3-panel angled rolling quarantine screen)
  8. Prop_S04_MedCartIvCluster_V5      (crash cart w/ monitor + 5-arm IV drip stand w/ bags)
  9. Prop_S04_OxygenRack_V5            (steel rack, 6 O2 cylinders w/ regulators & chain)

Map05 Bahnhof (3):
 10. Prop_S05_TicketMachine_V5         (DB-style ticket vending stele, hood, screen, timetable)
 11. Prop_S05_PlatformBenchLuggage_V5  (3-seat metal platform bench + suitcase & duffle bag)
 12. Prop_S05_SignalRelayBox_V5        (concrete plinth, 2 relay boxes, cable duct, dwarf signal)

Map06 Chemiepark (2):
 13. Prop_S06_FlangePipeBundle_V5      (heavy cradles, bolted flange pipes, gate-valve wheels)
 14. Prop_S06_DekonBasinHose_V5        (yellow collapsible decon basin, hose reel, spray lance)

Coordinate Contract:
  - Pivot: exact (0, 0, 0) on ground center (min Z == 0.0).
  - Front: Blender -Y -> Unity +Z (axis_forward='-Z', axis_up='Y', bake_space_transform=True).
  - Blender 5.0: explicit profile=0.5 on every bmesh.ops.bevel(...) call.
  - All shells manifold/solid with outward normals (Unity URP _Cull=2 safe).
  - Uses MAT_EXT_V5 ("Mat_Props_Dressing_Ext_V5") & MAT_NATURE_V5 ("Mat_Props_Nature_V5").

Run via:
  blender --background --python Tools/Blender/build_sector_accents_v5.py -- --all --lookdev --lookdev-out <png>
"""

import argparse
import math
import os
import random
import sys
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import prop_v5_baker as baker

DEFAULT_OUT = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "V5", "SectorAccents")
MAT_EXT = baker.MAT_EXT_V5
MAT_NAT = baker.MAT_NATURE_V5
EXT_TILES = baker.EXT_V5_TILES
NAT_TILES = baker.NATURE_V5_TILES


# ---------------------------------------------------------------------------
# Scene, Material, UV & Geometry Helpers
# ---------------------------------------------------------------------------

def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name=name)
        m.use_nodes = True
    return m


def _assign_and_uv(obj, mat_name, tile_name, scale=0.82, face_fit_axis=None, flip_x=False):
    mat = get_mat(mat_name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat
    tiles = EXT_TILES if mat_name == MAT_EXT else NAT_TILES
    if face_fit_axis is not None:
        baker.apply_face_fit_atlas_uv(obj, tiles, tile_name, axis=face_fit_axis, flip_x=flip_x)
    else:
        baker.apply_box_atlas_uv(obj, tiles, tile_name, scale=scale)


def _set_smooth(obj, smooth=False):
    for p in obj.data.polygons:
        p.use_smooth = smooth


def _link_obj(name, bm, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED",
              scale=0.82, face_fit_axis=None, flip_x=False, smooth=False, recalc=True):
    if recalc:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    _assign_and_uv(obj, mat, tile, scale=scale, face_fit_axis=face_fit_axis, flip_x=flip_x)
    _set_smooth(obj, smooth)
    return obj


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED",
             bevel=0.0, segs=1, scale=0.82, face_fit_axis=None, flip_x=False, smooth=False):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        max_b = min(size) * 0.42
        bmesh.ops.bevel(
            bm, geom=list(bm.edges), offset=min(bevel, max_b),
            segments=segs, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
    return _link_obj(name, bm, loc=loc, rot=rot, mat=mat, tile=tile, scale=scale,
                     face_fit_axis=face_fit_axis, flip_x=flip_x, smooth=smooth)


def make_wedge_box(name, size_bot, size_top, top_offset=(0, 0), loc=(0, 0, 0), rot=(0, 0, 0),
                   mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0, segs=1, scale=0.82, smooth=False):
    """Tapered solid box (wider/narrower top vs bottom, optional shear offset)."""
    bx, by, h = size_bot[0] * 0.5, size_bot[1] * 0.5, size_bot[2] * 0.5
    tx, ty = size_top[0] * 0.5, size_top[1] * 0.5
    ox, oy = top_offset
    bm = bmesh.new()
    v0 = bm.verts.new((-bx, -by, -h))
    v1 = bm.verts.new((bx, -by, -h))
    v2 = bm.verts.new((bx, by, -h))
    v3 = bm.verts.new((-bx, by, -h))
    v4 = bm.verts.new((-tx + ox, -ty + oy, h))
    v5 = bm.verts.new((tx + ox, -ty + oy, h))
    v6 = bm.verts.new((tx + ox, ty + oy, h))
    v7 = bm.verts.new((-tx + ox, ty + oy, h))
    bm.faces.new((v3, v2, v1, v0))
    bm.faces.new((v4, v5, v6, v7))
    bm.faces.new((v0, v1, v5, v4))
    bm.faces.new((v1, v2, v6, v5))
    bm.faces.new((v2, v3, v7, v6))
    bm.faces.new((v3, v0, v4, v7))
    if bevel > 0.0:
        max_b = min(bx, by, tx, ty, h) * 0.55
        bmesh.ops.bevel(
            bm, geom=list(bm.edges), offset=min(bevel, max_b),
            segments=segs, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
    return _link_obj(name, bm, loc=loc, rot=rot, mat=mat, tile=tile, scale=scale, smooth=smooth)


def make_cyl(name, r1, depth, segs=16, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED",
             r2=None, scale=0.82, smooth=True, cap_tris=False):
    if r2 is None:
        r2 = r1
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=cap_tris, segments=segs, radius1=r1, radius2=r2, depth=depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    _assign_and_uv(obj, mat, tile, scale=scale)
    # Only smooth curved side walls in local space (keeps flat end-caps razor crisp even when rotated!)
    for p in obj.data.polygons:
        p.use_smooth = smooth and (abs(p.normal.z) < 0.72)
    return obj


def make_hollow_pipe(name, outer_r, inner_r, length, segs=16, loc=(0, 0, 0), rot=(0, 0, 0),
                     mat=MAT_EXT, tile="GALV_WEATHERED", scale=0.82, bell_end=False):
    """Builds a true manifold hollow pipe along local Z axis, optionally with a socketed bell end."""
    bm = bmesh.new()
    hz = length * 0.5
    if bell_end:
        br = outer_r * 1.18
        z_prof = [
            (-hz, outer_r),
            (hz - 0.24, outer_r),
            (hz - 0.19, br),
            (hz, br),
        ]
        i_prof = [
            (hz, inner_r * 1.07),
            (hz - 0.17, inner_r * 1.07),
            (hz - 0.21, inner_r),
            (-hz, inner_r),
        ]
        profile = z_prof + i_prof
    else:
        profile = [(-hz, outer_r), (hz, outer_r), (hz, inner_r), (-hz, inner_r)]

    rings = []
    for pz, pr in profile:
        ring = []
        for s in range(segs):
            ang = 2.0 * math.pi * s / segs
            ring.append(bm.verts.new((math.cos(ang) * pr, math.sin(ang) * pr, pz)))
        rings.append(ring)

    nr = len(rings)
    for i in range(nr):
        r0 = rings[i]
        r1 = rings[(i + 1) % nr]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    _assign_and_uv(obj, mat, tile, scale=scale)
    for p in obj.data.polygons:
        p.use_smooth = abs(p.normal.z) < 0.72
    return obj


def make_tube_path(name, points, radius=0.02, segs=8, mat=MAT_EXT, tile="GALV_WEATHERED",
                   closed=False, smooth=True, scale=0.82):
    """Smooth tubular mesh along a 3D polyline using parallel-transport frames."""
    pts = [Vector(p) for p in points]
    n_pts = len(pts)
    if n_pts < 2:
        return None
    bm = bmesh.new()
    rings = []
    prev_n = None
    for i, p in enumerate(pts):
        if closed:
            t = (pts[(i + 1) % n_pts] - pts[(i - 1) % n_pts])
        elif i == 0:
            t = pts[1] - pts[0]
        elif i == n_pts - 1:
            t = pts[-1] - pts[-2]
        else:
            t = (pts[i + 1] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized()
        t = t.normalized() if t.length > 1e-6 else Vector((0, 0, 1))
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
    return _link_obj(name, bm, mat=mat, tile=tile, scale=scale, smooth=smooth)


def make_rod_between(name, p0, p1, radius=0.015, segs=8, mat=MAT_EXT, tile="GALV_WEATHERED"):
    return make_tube_path(name, [p0, p1], radius=radius, segs=segs, mat=mat, tile=tile, smooth=True)


def make_torus_ring(name, major_r, minor_r, maj_segs=16, min_segs=8, loc=(0, 0, 0), rot=(0, 0, 0),
                    mat=MAT_EXT, tile="CAST_IRON_DARK", scale=0.82, stretch=(1.0, 1.0, 1.0)):
    """Manifold torus ring (optionally oval via stretch) in local XY plane."""
    bm = bmesh.new()
    rings = []
    sx, sy, sz = stretch
    for i in range(maj_segs):
        a = 2.0 * math.pi * i / maj_segs
        ca, sa = math.cos(a), math.sin(a)
        ring = []
        for j in range(min_segs):
            b = 2.0 * math.pi * j / min_segs
            r = major_r + minor_r * math.cos(b)
            z = minor_r * math.sin(b)
            ring.append(bm.verts.new((r * ca * sx, r * sa * sy, z * sz)))
        rings.append(ring)
    for i in range(maj_segs):
        r0 = rings[i]
        r1 = rings[(i + 1) % maj_segs]
        for j in range(min_segs):
            jn = (j + 1) % min_segs
            bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
    return _link_obj(name, bm, loc=loc, rot=rot, mat=mat, tile=tile, scale=scale, smooth=True)


def make_lathe(name, profile_rz, segs=16, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK",
               smooth=True, cap_bottom=True, cap_top=True):
    """Revolves a (radius, z) profile around local Z axis."""
    bm = bmesh.new()
    rings = []
    for r, z in profile_rz:
        ring = []
        rr = max(0.002, r)
        for s in range(segs):
            ang = 2.0 * math.pi * s / segs
            ring.append(bm.verts.new((math.cos(ang) * rr, math.sin(ang) * rr, z)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        r0 = rings[i]
        r1 = rings[i + 1]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    if cap_bottom:
        bm.faces.new(list(reversed(rings[0])))
    if cap_top:
        bm.faces.new(rings[-1])
    return _link_obj(name, bm, loc=loc, rot=rot, mat=mat, tile=tile, smooth=smooth)


def make_solid_grid_sheet(name, grid_pts, thickness=0.018, mat=MAT_EXT, tile="TARP_CANVAS_FADED",
                          scale=0.84, smooth=False):
    """Converts a 2D array of Vector points (rows x cols) into a solid manifold thickened shell."""
    rows = len(grid_pts)
    cols = len(grid_pts[0])
    bm = bmesh.new()
    top_v = [[None] * cols for _ in range(rows)]
    bot_v = [[None] * cols for _ in range(rows)]
    half_t = thickness * 0.5
    for r in range(rows):
        for c in range(cols):
            p = Vector(grid_pts[r][c])
            du = Vector(grid_pts[r][min(cols - 1, c + 1)]) - Vector(grid_pts[r][max(0, c - 1)])
            dv = Vector(grid_pts[min(rows - 1, r + 1)][c]) - Vector(grid_pts[max(0, r - 1)][c])
            n = du.cross(dv)
            if n.length < 1e-6:
                n = Vector((0, 0, 1))
            else:
                n.normalize()
            top_v[r][c] = bm.verts.new(p + n * half_t)
            bot_v[r][c] = bm.verts.new(p - n * half_t)
    for r in range(rows - 1):
        for c in range(cols - 1):
            bm.faces.new((top_v[r][c], top_v[r][c + 1], top_v[r + 1][c + 1], top_v[r + 1][c]))
            bm.faces.new((bot_v[r][c], bot_v[r + 1][c], bot_v[r + 1][c + 1], bot_v[r][c + 1]))
    for c in range(cols - 1):
        bm.faces.new((top_v[0][c], bot_v[0][c], bot_v[0][c + 1], top_v[0][c + 1]))
        bm.faces.new((top_v[rows - 1][c], top_v[rows - 1][c + 1], bot_v[rows - 1][c + 1], bot_v[rows - 1][c]))
    for r in range(rows - 1):
        bm.faces.new((top_v[r][0], top_v[r + 1][0], bot_v[r + 1][0], bot_v[r][0]))
        bm.faces.new((top_v[r][cols - 1], bot_v[r][cols - 1], bot_v[r + 1][cols - 1], top_v[r + 1][cols - 1]))
    return _link_obj(name, bm, mat=mat, tile=tile, scale=scale, smooth=smooth)


def make_faceted_shrub(name, radius_xy=(0.24, 0.22), height=0.30, loc=(0, 0, 0), seed=1,
                       mat=MAT_NAT, tile="MOSS_THICK_AUTUMN"):
    """Organic faceted autumn foliage mound (icosphere displaced with deterministic noise)."""
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
    for v in bm.verts:
        p = v.co
        n = (math.sin(p.x * 4.3 + seed) * math.cos(p.y * 3.7 - seed * 0.5)
             + math.sin(p.z * 5.1 + p.x * 2.1) * 0.5)
        sc = 0.84 + 0.16 * n + rng.uniform(-0.07, 0.07)
        vz = max(-0.22, p.z)
        v.co = Vector((p.x * radius_xy[0] * sc, p.y * radius_xy[1] * sc, (vz + 0.22) / 1.22 * height * sc))
    return _link_obj(name, bm, loc=loc, mat=mat, tile=tile, scale=0.86, smooth=False)


def make_caster_wheel(prefix, pos, wheel_r=0.055, width=0.032, fork_h=0.045, yaw=0.0,
                      fork_tile="GALV_WEATHERED", wheel_tile="CAST_IRON_DARK"):
    """Compact rolling caster wheel grounded at pos.z (wheel bottom == pos.z)."""
    cx, cy, cz = pos
    ca, sa = math.cos(yaw), math.sin(yaw)
    ox, oy = -sa * 0.015, ca * 0.015
    objs = []
    # Wheel axle rotated to face yaw direction
    w_rot = (0.0, math.pi * 0.5, yaw)
    objs.append(make_cyl(f"{prefix}_Wheel", wheel_r, width, 8,
                         (cx + ox, cy + oy, cz + wheel_r), w_rot,
                         mat=MAT_EXT, tile=wheel_tile, smooth=True))
    objs.append(make_cyl(f"{prefix}_Hub", wheel_r * 0.42, width + 0.008, 6,
                         (cx + ox, cy + oy, cz + wheel_r), w_rot,
                         mat=MAT_EXT, tile=fork_tile, smooth=True))
    # Fork bracket & mounting plate (clean low-poly unbeveled)
    plate_z = cz + wheel_r * 2.0 + fork_h * 0.38
    objs.append(make_box(f"{prefix}_Fork", (width + 0.018, 0.038, wheel_r + fork_h * 0.45),
                         (cx + ox * 0.4, cy + oy * 0.4, cz + wheel_r * 1.45), (0, 0, yaw),
                         mat=MAT_EXT, tile=fork_tile, bevel=0.0))
    objs.append(make_box(f"{prefix}_Plate", (0.068, 0.068, 0.014),
                         (cx, cy, plate_z), (0, 0, yaw),
                         mat=MAT_EXT, tile=fork_tile, bevel=0.0))
    return objs


def make_open_crate(prefix, size=(0.48, 0.34, 0.24), loc=(0, 0, 0), rot=(0, 0, 0),
                    mat=MAT_EXT, tile="WOOD_SPOOL_RAW"):
    """Slatted wooden market fruit crate with hollow interior."""
    w, d, h = size
    objs = []
    parent = bpy.data.objects.new(f"{prefix}_Root", None)
    bpy.context.collection.objects.link(parent)
    parent.location = Vector(loc)
    parent.rotation_euler = Euler(rot, "XYZ")
    t = 0.016
    post = 0.026
    parts = []
    # Bottom floor
    parts.append(make_box(f"{prefix}_Bot", (w - t, d - t, t), (0, 0, t * 0.5), mat=mat, tile=tile, bevel=0.0))
    # 4 corner posts
    for sx in (-1, 1):
        for sy in (-1, 1):
            parts.append(make_box(f"{prefix}_Post_{sx}_{sy}", (post, post, h),
                                  (sx * (w * 0.5 - post * 0.5), sy * (d * 0.5 - post * 0.5), h * 0.5),
                                  mat=mat, tile=tile, bevel=0.0))
    # Side horizontal slats (2 tiers, crisp unbeveled planks)
    for zf in (0.34, 0.78):
        sh = h * 0.30
        sz = h * zf
        for sy in (-1, 1):
            parts.append(make_box(f"{prefix}_SlatY_{sy}_{zf:.1f}", (w, t, sh),
                                  (0, sy * (d * 0.5 - t * 0.5), sz), mat=mat, tile=tile, bevel=0.0))
        for sx in (-1, 1):
            parts.append(make_box(f"{prefix}_SlatX_{sx}_{zf:.1f}", (t, d - t * 1.4, sh),
                                  (sx * (w * 0.5 - t * 0.5), 0, sz), mat=mat, tile=tile, bevel=0.0))
    # Attach to temporary transform parent and bake world transform
    bpy.context.view_layer.update()
    mw = parent.matrix_world.copy()
    for p in parts:
        p.matrix_world = mw @ p.matrix_world
        objs.append(p)
    bpy.data.objects.remove(parent, do_unlink=True)
    return objs


def _ground_center_and_export(objs, out_dir, name, center_xy=True):
    objs = [o for o in objs if o is not None and o.type == "MESH"]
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

    # Guarantee exact grounding at min Z == 0.0 and centered XY pivot
    if active.data.vertices:
        xs = [v.co.x for v in active.data.vertices]
        ys = [v.co.y for v in active.data.vertices]
        zs = [v.co.z for v in active.data.vertices]
        shift_x = -0.5 * (min(xs) + max(xs)) if center_xy else 0.0
        shift_y = -0.5 * (min(ys) + max(ys)) if center_xy else 0.0
        shift_z = -min(zs)
        if abs(shift_x) > 1e-4 or abs(shift_y) > 1e-4 or abs(shift_z) > 1e-4:
            for v in active.data.vertices:
                v.co.x += shift_x
                v.co.y += shift_y
                v.co.z += shift_z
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
    mats = len(active.data.materials)
    min_z = min((v.co.z for v in active.data.vertices), default=0.0)
    print(f"[V5 SECTOR] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | minZ={min_z:.4f} | tris={tris} | mats={mats}")
    return {"name": name, "dims": (dims.x, dims.y, dims.z), "tris": tris, "mats": mats, "fbx": filepath}


# ---------------------------------------------------------------------------
# MAP02 ALTSTADT (3 Props)
# ---------------------------------------------------------------------------

def build_s02_market_stall(out_dir):
    """Prop_S02_MarketStall_V5 — Abandoned weekly market stall (2.60 x 1.35 x 2.35m)."""
    clear_scene()
    objs = []
    w, d = 2.48, 0.94
    hx, hy = w * 0.5, d * 0.5

    # 4 corner timber posts with rear lower / center-back ridge / front posts
    for sx in (-1, 1):
        px = sx * (hx - 0.045)
        objs.append(make_box(f"PostFront_{sx}", (0.075, 0.075, 2.02), (px, -hy + 0.045, 1.01),
                             mat=MAT_NAT, tile="TIMBER_PAVILION", bevel=0.008))
        objs.append(make_box(f"PostRear_{sx}", (0.075, 0.075, 2.06), (px, hy - 0.045, 1.03),
                             mat=MAT_NAT, tile="TIMBER_PAVILION", bevel=0.008))
        # Metal foot shoes
        for sy, py in ((-1, -hy + 0.045), (1, hy - 0.045)):
            objs.append(make_box(f"Shoe_{sx}_{sy}", (0.092, 0.092, 0.05), (px, py, 0.025),
                                 mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.005))
        # Side rails & knee braces
        objs.append(make_box(f"SideTop_{sx}", (0.055, d + 0.24, 0.065), (px, 0.0, 1.98),
                             mat=MAT_NAT, tile="TIMBER_PAVILION", bevel=0.006))
        objs.append(make_box(f"SideMid_{sx}", (0.05, d - 0.06, 0.06), (px, 0.0, 0.80),
                             mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.005))
        objs.append(make_box(f"SideLow_{sx}", (0.045, d - 0.06, 0.055), (px, 0.0, 0.26),
                             mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.005))
        # Diagonal A-frame rafters supporting pitched ridge at z=2.33
        objs.append(make_rod_between(f"RafterF_{sx}", (px, -0.66, 1.94), (px, 0.05, 2.31),
                                     radius=0.026, segs=6, mat=MAT_NAT, tile="TIMBER_PAVILION"))
        objs.append(make_rod_between(f"RafterB_{sx}", (px, 0.66, 1.98), (px, 0.05, 2.31),
                                     radius=0.026, segs=6, mat=MAT_NAT, tile="TIMBER_PAVILION"))
        # Corner knee brace
        objs.append(make_rod_between(f"BraceF_{sx}", (px, -hy + 0.045, 1.62), (px - sx * 0.28, -hy + 0.045, 1.96),
                                     radius=0.022, segs=6, mat=MAT_NAT, tile="TIMBER_PAVILION"))

    # Ridge beam & front/back eave purlins
    objs.append(make_box("RidgeBeam", (2.58, 0.065, 0.065), (0, 0.05, 2.30),
                         mat=MAT_NAT, tile="TIMBER_PAVILION", bevel=0.006))
    objs.append(make_box("FrontEave", (2.56, 0.05, 0.05), (0, -0.60, 1.94),
                         mat=MAT_NAT, tile="TIMBER_PAVILION", bevel=0.005))
    objs.append(make_box("RearEave", (2.56, 0.05, 0.05), (0, 0.60, 1.98),
                         mat=MAT_NAT, tile="TIMBER_PAVILION", bevel=0.005))

    # Slatted counter table & lower shelf (clean crisp planks)
    for i in range(4):
        sy = -0.40 + i * 0.22
        objs.append(make_box(f"TablePlank_{i}", (w - 0.04, 0.205, 0.036), (0, sy, 0.845),
                             mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0))
    objs.append(make_box("TableLipF", (w - 0.02, 0.03, 0.065), (0, -0.51, 0.872),
                         mat=MAT_NAT, tile="TIMBER_PAVILION", bevel=0.0))
    objs.append(make_box("LowShelf", (w - 0.14, 0.56, 0.030), (0, 0.12, 0.285),
                         mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0))
    # Front modesty slats (with subtle worn gap)
    for k in range(3):
        objs.append(make_box(f"FrontSlat_{k}", (w - 0.14, 0.026, 0.155), (0, -hy + 0.022, 0.34 + k * 0.18),
                             mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0))
    # Crossbeam under counter
    objs.append(make_box("UnderBeam", (w - 0.10, 0.05, 0.06), (0, -0.34, 0.80),
                         mat=MAT_NAT, tile="TIMBER_PAVILION", bevel=0.0))
    # Rear cross-brace X
    objs.append(make_rod_between("RearBrace1", (-hx + 0.05, hy - 0.045, 0.30), (hx - 0.05, hy - 0.045, 1.85),
                                 radius=0.018, segs=5, mat=MAT_EXT, tile="WOOD_SPOOL_RAW"))

    # Weathered pitched canvas tarp with subtle fabric sag + front valance flap
    cols = 7
    y_prof = [
        (-0.67, 1.81),  # front valance drop
        (-0.65, 1.94),  # front eave
        (-0.34, 2.13),  # front slope mid
        (0.05, 2.345),  # ridge peak
        (0.36, 2.16),   # rear slope mid
        (0.66, 1.97),   # rear eave
        (0.67, 1.85),   # rear valance drop
    ]
    grid = []
    for r, (yp, zp) in enumerate(y_prof):
        row = []
        for c in range(cols):
            tx = c / float(cols - 1)
            xp = -1.30 + tx * 2.60
            # Gentle sag between end rafters and slight wind flutter on valance
            sag = 0.048 * math.sin(tx * math.pi)
            if r in (0, len(y_prof) - 1):
                sag += 0.024 * math.sin(tx * math.pi * 4.0 + 0.4)
                zp_cur = zp - sag * 0.65
            elif r == 3:
                zp_cur = zp - 0.014 * math.sin(tx * math.pi)
            else:
                zp_cur = zp - sag
            row.append(Vector((xp, yp, zp_cur)))
        grid.append(row)
    objs.append(make_solid_grid_sheet("MarketTarp", grid, thickness=0.020,
                                      mat=MAT_EXT, tile="TARP_CANVAS_FADED", scale=0.84, smooth=False))

    # Empty & tipped wooden fruit crates on table, under shelf, and spilled slightly forward
    objs.extend(make_open_crate("CrateT1", (0.48, 0.34, 0.22), (-0.72, -0.05, 0.862), (0, 0, 0.08),
                                mat=MAT_EXT, tile="WOOD_SPOOL_RAW"))
    objs.extend(make_open_crate("CrateT2", (0.46, 0.32, 0.22), (-0.18, -0.10, 0.862), (0, 0, -0.18),
                                mat=MAT_NAT, tile="TIMBER_PAVILION"))
    objs.extend(make_open_crate("CrateT3", (0.44, 0.32, 0.21), (0.68, -0.02, 0.995), (0.35, -1.25, 0.42),
                                mat=MAT_EXT, tile="WOOD_SPOOL_RAW"))
    objs.extend(make_open_crate("CrateUnder", (0.48, 0.34, 0.22), (0.36, 0.04, 0.300), (0, 0, -0.34),
                                mat=MAT_EXT, tile="WOOD_SPOOL_RAW"))
    objs.extend(make_open_crate("CrateUnderL", (0.46, 0.34, 0.22), (-0.52, 0.12, 0.300), (0, 0, 0.22),
                                mat=MAT_NAT, tile="TIMBER_PAVILION"))

    return _ground_center_and_export(objs, out_dir, "Prop_S02_MarketStall_V5")


def _make_bistro_chair(prefix, loc, yaw, mat_iron=MAT_EXT, tile_iron="CAST_IRON_DARK",
                       mat_wood=MAT_EXT, tile_wood="WOOD_SPOOL_RAW"):
    """Curved European Altstadt bistro chair grounded at loc.z == 0."""
    objs = []
    parent = bpy.data.objects.new(f"{prefix}_Root", None)
    bpy.context.collection.objects.link(parent)
    parent.location = Vector(loc)
    parent.rotation_euler = Euler((0, 0, yaw), "XYZ")
    parts = []

    seat_z = 0.45
    hw, hd = 0.19, 0.18
    # Curved tubular legs (front & swept rear uprights continuing to backrest!)
    for sx in (-1, 1):
        lx = sx * hw
        parts.append(make_tube_path(
            f"{prefix}_FLeg_{sx}",
            [(lx, -hd - 0.02, 0.0), (lx, -hd, seat_z * 0.52), (lx, -hd + 0.015, seat_z - 0.01)],
            radius=0.013, segs=6, mat=mat_iron, tile=tile_iron))
        parts.append(make_tube_path(
            f"{prefix}_BLeg_{sx}",
            [(lx, hd + 0.035, 0.0), (lx, hd, seat_z * 0.55), (lx, hd + 0.01, seat_z),
             (lx, hd + 0.055, 0.68), (lx * 0.94, hd + 0.09, 0.85)],
            radius=0.013, segs=6, mat=mat_iron, tile=tile_iron))
        # Side stretcher bar
        parts.append(make_rod_between(f"{prefix}_SideBar_{sx}",
                                      (lx, -hd + 0.01, seat_z - 0.015), (lx, hd, seat_z - 0.015),
                                      radius=0.011, segs=6, mat=mat_iron, tile=tile_iron))
    # Rear lower curved stretcher & seat rim
    parts.append(make_rod_between(f"{prefix}_LowStr", (-hw, hd + 0.015, 0.20), (hw, hd + 0.015, 0.20),
                                  radius=0.010, segs=6, mat=mat_iron, tile=tile_iron))
    parts.append(make_rod_between(f"{prefix}_FrontBar", (-hw, -hd + 0.015, seat_z - 0.015), (hw, -hd + 0.015, seat_z - 0.015),
                                  radius=0.011, segs=6, mat=mat_iron, tile=tile_iron))
    # Corner posts unbeveled for budget hygiene while main posts keep subtle bevel
    # Slatted wooden seat (clean low-poly planks)
    for i in range(4):
        sy = -0.145 + i * 0.098
        parts.append(make_box(f"{prefix}_Seat_{i}", (0.39, 0.072, 0.022), (0, sy, seat_z + 0.008),
                              mat=mat_wood, tile=tile_wood, bevel=0.0))
    # Two curved-looking wooden backrest slats
    parts.append(make_box(f"{prefix}_BackTop", (0.38, 0.022, 0.088), (0, hd + 0.082, 0.80), (-0.18, 0, 0),
                          mat=mat_wood, tile=tile_wood, bevel=0.0))
    parts.append(make_box(f"{prefix}_BackMid", (0.38, 0.020, 0.068), (0, hd + 0.056, 0.65), (-0.16, 0, 0),
                          mat=mat_wood, tile=tile_wood, bevel=0.0))

    bpy.context.view_layer.update()
    mw = parent.matrix_world.copy()
    for p in parts:
        p.matrix_world = mw @ p.matrix_world
        objs.append(p)
    bpy.data.objects.remove(parent, do_unlink=True)
    return objs


def build_s02_cafe_table_set(out_dir):
    """Prop_S02_CafeTableSet_V5 — Round Altstadt bistro table, 3 chairs, tilted parasol (2.10 x 2.10 x 2.35m)."""
    clear_scene()
    objs = []

    # Heavy cast-iron pedestal base (4 splayed arched claw feet + fluted column)
    for k in range(4):
        ang = k * math.pi * 0.5 + math.pi * 0.25
        ca, sa = math.cos(ang), math.sin(ang)
        objs.append(make_tube_path(
            f"TableFoot_{k}",
            [(ca * 0.30, sa * 0.30, 0.022), (ca * 0.20, sa * 0.20, 0.075), (ca * 0.06, sa * 0.06, 0.14)],
            radius=0.024, segs=6, mat=MAT_EXT, tile="CAST_IRON_DARK"))
        objs.append(make_cyl(f"FootPad_{k}", 0.036, 0.024, 8, (ca * 0.30, sa * 0.30, 0.012),
                             mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_lathe(
        "TableStem",
        [(0.088, 0.04), (0.095, 0.10), (0.060, 0.18), (0.042, 0.28),
         (0.056, 0.36), (0.038, 0.44), (0.038, 0.68), (0.11, 0.72)],
        segs=12, mat=MAT_EXT, tile="CAST_IRON_DARK", smooth=True))

    # Round wooden tabletop with dark iron outer rim & small abandoned ceramic mug
    objs.append(make_cyl("TableTopWood", 0.44, 0.034, 16, (0, 0, 0.745),
                         mat=MAT_EXT, tile="WOOD_SPOOL_RAW", smooth=True))
    objs.append(make_torus_ring("TableRim", 0.442, 0.018, 14, 5, (0, 0, 0.745),
                                mat=MAT_EXT, tile="CAST_IRON_DARK"))
    # Small coffee cup & saucer left behind
    objs.append(make_cyl("Saucer", 0.070, 0.012, 8, (0.22, -0.14, 0.768),
                         mat=MAT_EXT, tile="CLINIC_MED_WHITE", smooth=True))
    objs.append(make_cyl("Cup", 0.038, 0.068, 8, (0.22, -0.14, 0.808),
                         mat=MAT_EXT, tile="TERRACOTTA_CLAY", smooth=True))

    # 3 curved bistro chairs (asymmetrical post-evacuation placement within 2.10x2.10 footprint)
    objs.extend(_make_bistro_chair("Chair1", (-0.62, -0.34, 0.0), -1.05))
    objs.extend(_make_bistro_chair("Chair2", (0.58, -0.38, 0.0), 0.96))
    objs.extend(_make_bistro_chair("Chair3", (0.08, 0.68, 0.0), 2.98))

    # Slightly tilted opened parasol umbrella rising from center table hole (max H=2.35)
    tilt = Euler((0.04, 0.095, 0.0), "XYZ").to_matrix().to_4x4()
    pivot_u = Vector((0.0, 0.0, 0.73))
    u_parts = []
    # Pole from table base upward
    u_parts.append(make_cyl("UmbrellaPole", 0.022, 1.62, 10, (0, 0, 0.80),
                            mat=MAT_EXT, tile="WOOD_SPOOL_RAW", smooth=True))
    u_parts.append(make_cyl("UmbrellaRunner", 0.036, 0.065, 10, (0, 0, 1.24),
                            mat=MAT_EXT, tile="CAST_IRON_DARK", smooth=True))
    u_parts.append(make_cyl("UmbrellaFinial", 0.032, 0.085, 8, (0, 0, 1.62), r2=0.012,
                            mat=MAT_EXT, tile="CAST_IRON_DARK", smooth=True))

    # Octagonal drooping fabric canopy (2 rings + center apex + valance skirt)
    segs_u = 8
    bm = bmesh.new()
    rings_spec = [
        (0.035, 1.56),   # top apex collar
        (0.49, 1.44),    # mid slope
        (0.95, 1.24),    # outer eave
        (0.96, 1.11),    # valance drop skirt
    ]
    top_rings = []
    bot_rings = []
    thick = 0.018
    for r_idx, (rr, zz) in enumerate(rings_spec):
        tr, br = [], []
        for s in range(segs_u):
            ang = 2.0 * math.pi * s / segs_u + 0.18
            # Subtle asymmetrical droop on one wind-worn side
            droop = -0.055 if (r_idx >= 2 and s in (1, 2)) else 0.0
            sag_edge = 0.012 * (s % 2) if r_idx == 3 else 0.0
            px, py = math.cos(ang) * rr, math.sin(ang) * rr
            pz = zz + droop - sag_edge
            tr.append(bm.verts.new((px, py, pz + thick * 0.5)))
            br.append(bm.verts.new((px, py, pz - thick * 0.5)))
        top_rings.append(tr)
        bot_rings.append(br)
    for r_idx in range(len(rings_spec) - 1):
        for s in range(segs_u):
            sn = (s + 1) % segs_u
            bm.faces.new((top_rings[r_idx][s], top_rings[r_idx + 1][s], top_rings[r_idx + 1][sn], top_rings[r_idx][sn]))
            bm.faces.new((bot_rings[r_idx][s], bot_rings[r_idx][sn], bot_rings[r_idx + 1][sn], bot_rings[r_idx + 1][s]))
    # Cap apex & close outer valance bottom rim
    bm.faces.new(top_rings[0])
    bm.faces.new(list(reversed(bot_rings[0])))
    last = len(rings_spec) - 1
    for s in range(segs_u):
        sn = (s + 1) % segs_u
        bm.faces.new((top_rings[last][s], bot_rings[last][s], bot_rings[last][sn], top_rings[last][sn]))
    u_parts.append(_link_obj("UmbrellaCanopy", bm, mat=MAT_EXT, tile="TARP_CANVAS_FADED", scale=0.84, smooth=False))

    # 8 wooden/iron underside ribs & struts
    for s in range(segs_u):
        ang = 2.0 * math.pi * s / segs_u + 0.18
        droop = -0.055 if s in (1, 2) else 0.0
        tip = (math.cos(ang) * 0.91, math.sin(ang) * 0.91, 1.225 + droop)
        u_parts.append(make_rod_between(f"Rib_{s}", (0, 0, 1.54), tip,
                                        radius=0.010, segs=5, mat=MAT_EXT, tile="CAST_IRON_DARK"))
        u_parts.append(make_rod_between(f"Strut_{s}", (0, 0, 1.24),
                                        (math.cos(ang) * 0.44, math.sin(ang) * 0.44, 1.40 + droop * 0.4),
                                        radius=0.008, segs=5, mat=MAT_EXT, tile="CAST_IRON_DARK"))

    # Apply tilt around table hole pivot
    bpy.context.view_layer.update()
    um = Matrix.Translation(pivot_u) @ tilt
    for p in u_parts:
        p.matrix_world = um @ p.matrix_world
        objs.append(p)

    return _ground_center_and_export(objs, out_dir, "Prop_S02_CafeTableSet_V5")


def build_s02_historic_bollard_trough(out_dir):
    """Prop_S02_HistoricBollardTrough_V5 — Pair of cast-iron bollards + chain & stone trough (1.90 x 0.72 x 0.98m)."""
    clear_scene()
    objs = []

    # 2 historic turned Altstadt cast-iron bollards
    bol_prof = [
        (0.115, 0.0), (0.115, 0.05), (0.095, 0.08), (0.088, 0.24),
        (0.102, 0.26), (0.072, 0.30), (0.062, 0.68), (0.084, 0.71),
        (0.068, 0.74), (0.066, 0.80), (0.088, 0.85), (0.056, 0.92),
        (0.028, 0.96), (0.012, 0.98),
    ]
    bx0, bx1 = -0.82, -0.10
    objs.append(make_lathe("Bollard_L", bol_prof, segs=10, loc=(bx0, 0.02, 0.0), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_lathe("Bollard_R", bol_prof, segs=10, loc=(bx1, -0.02, 0.0), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    # Chain lugs on facing sides
    objs.append(make_box("Lug_L", (0.06, 0.036, 0.06), (bx0 + 0.08, 0.02, 0.77), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    objs.append(make_box("Lug_R", (0.06, 0.036, 0.06), (bx1 - 0.08, -0.02, 0.77), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))

    # Sagging catenary chain links between bollards
    n_links = 10
    p_start = Vector((bx0 + 0.095, 0.02, 0.77))
    p_end = Vector((bx1 - 0.095, -0.02, 0.77))
    for i in range(n_links):
        t = (i + 0.5) / n_links
        pos = p_start.lerp(p_end, t)
        pos.z -= 0.19 * 4.0 * t * (1.0 - t)
        slope = math.atan2(-0.19 * 4.0 * (1.0 - 2.0 * t), (p_end - p_start).x)
        rot = (math.pi * 0.5 if (i % 2 == 0) else 0.0, -slope, 0.0)
        objs.append(make_torus_ring(f"ChainLink_{i}", 0.029, 0.009, 6, 4, loc=pos, rot=rot,
                                    mat=MAT_EXT, tile="CAST_IRON_DARK", stretch=(1.28, 0.85, 1.0)))

    # Historic carved granite stone trough on right side
    tx, ty = 0.50, 0.0
    tw, td = 0.90, 0.68
    objs.append(make_box("TroughFoot", (tw - 0.04, td - 0.04, 0.09), (tx, ty, 0.045),
                         mat=MAT_NAT, tile="BOULDER_GRANITE_MOSS", bevel=0.0))
    objs.append(make_wedge_box("TroughBody", (tw - 0.10, td - 0.10, 0.36), (tw, td, 0.36),
                               loc=(tx, ty, 0.27), mat=MAT_NAT, tile="BOULDER_GRANITE_MOSS", bevel=0.015))
    # Molded thick rim walls forming real recessed trough opening
    rim_t = 0.10
    rim_z = 0.50
    for sy in (-1, 1):
        objs.append(make_box(f"RimY_{sy}", (tw + 0.06, rim_t, 0.10), (tx, ty + sy * (td * 0.5 - rim_t * 0.32), rim_z),
                             mat=MAT_NAT, tile="BOULDER_GRANITE_MOSS", bevel=0.012))
    for sx in (-1, 1):
        objs.append(make_box(f"RimX_{sx}", (rim_t, td - rim_t * 1.1, 0.10), (tx + sx * (tw * 0.5 - rim_t * 0.32), ty, rim_z),
                             mat=MAT_NAT, tile="BOULDER_GRANITE_MOSS", bevel=0.012))
    # Recessed decorative panel frames on front & back
    for sy in (-1, 1):
        objs.append(make_box(f"PanelTrim_{sy}", (tw * 0.68, 0.025, 0.20), (tx, ty + sy * (td * 0.49), 0.27),
                             mat=MAT_NAT, tile="BOULDER_SLATE_LICHEN", bevel=0.0))
    # Soil bed + layered organic autumn foliage mounds + forked dried twigs
    objs.append(make_box("SoilBed", (tw - 0.18, td - 0.18, 0.08), (tx, ty, 0.46),
                         mat=MAT_NAT, tile="SOIL_MULCH_DARK", bevel=0.0))
    tufts = [
        ("ShrubC", (0.24, 0.20), 0.28, (tx - 0.08, ty + 0.02, 0.47), 11, MAT_NAT, "MOSS_THICK_AUTUMN"),
        ("ShrubL", (0.17, 0.15), 0.21, (tx - 0.24, ty - 0.07, 0.47), 19, MAT_NAT, "MOSS_THICK_AUTUMN"),
        ("ShrubR", (0.19, 0.16), 0.23, (tx + 0.19, ty - 0.03, 0.47), 23, MAT_NAT, "MOSS_THICK_AUTUMN"),
        ("ShrubB", (0.18, 0.14), 0.30, (tx + 0.04, ty + 0.13, 0.47), 31, MAT_NAT, "MOSS_THICK_AUTUMN"),
        ("ShrubOchre", (0.14, 0.13), 0.16, (tx + 0.09, ty - 0.12, 0.47), 37, MAT_EXT, "TERRACOTTA_CLAY"),
        ("ShrubGold", (0.12, 0.11), 0.18, (tx - 0.14, ty + 0.11, 0.47), 43, MAT_NAT, "SANDBOX_SAND_DAMP"),
    ]
    for sname, rxy, sh, sloc, sseed, smat, stile in tufts:
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
        rng_s = random.Random(sseed)
        for v in bm.verts:
            p = v.co
            sc = 0.80 + 0.26 * (math.sin(p.x * 3.8 + sseed) * math.cos(p.y * 4.2)) + rng_s.uniform(-0.08, 0.08)
            vz = max(-0.20, p.z)
            v.co = Vector((p.x * rxy[0] * sc, p.y * rxy[1] * sc, (vz + 0.20) / 1.20 * sh * sc))
        objs.append(_link_obj(sname, bm, loc=sloc, mat=smat, tile=stile, scale=0.86, smooth=False))
    # Forked dried ornamental grass/shrub stems fanning gracefully outward
    twig_specs = [
        ((tx - 0.08, ty + 0.02, 0.52), (tx - 0.28, ty - 0.14, 0.84)),
        ((tx - 0.05, ty + 0.04, 0.52), (tx - 0.12, ty + 0.22, 0.90)),
        ((tx + 0.06, ty + 0.08, 0.52), (tx + 0.26, ty + 0.16, 0.86)),
        ((tx + 0.16, ty - 0.04, 0.52), (tx + 0.34, ty - 0.15, 0.78)),
    ]
    for k, (p0, p1) in enumerate(twig_specs):
        objs.append(make_rod_between(f"Twig_{k}", p0, p1, radius=0.008, segs=4,
                                     mat=MAT_NAT, tile="BARK_FALLEN_OAK"))

    return _ground_center_and_export(objs, out_dir, "Prop_S02_HistoricBollardTrough_V5")


# ---------------------------------------------------------------------------
# MAP03 KLAERWERK (3 Props)
# ---------------------------------------------------------------------------

def build_s03_pipe_rack(out_dir):
    """Prop_S03_PipeRack_V5 — Steel cradles + timber chocks with 5 stacked hollow pipes (3.20 x 1.45 x 1.38m)."""
    clear_scene()
    objs = []

    # Two heavy steel H-beam cradle racks
    for sx in (-1, 1):
        cx = sx * 1.02
        objs.append(make_box(f"SkidBase_{sx}", (0.16, 1.44, 0.14), (cx, 0.0, 0.07),
                             mat=MAT_EXT, tile="DB_RAIL_SLATE", bevel=0.008))
        objs.append(make_box(f"SkidTopFlange_{sx}", (0.20, 1.42, 0.03), (cx, 0.0, 0.145),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.004))
        for sy in (-1, 1):
            py = sy * 0.67
            # Corner upright stanchions + diagonal gussets
            objs.append(make_box(f"Post_{sx}_{sy}", (0.11, 0.09, 0.94), (cx, py, 0.60),
                                 mat=MAT_EXT, tile="DB_RAIL_SLATE", bevel=0.006))
            objs.append(make_rod_between(f"Gusset_{sx}_{sy}", (cx, py - sy * 0.24, 0.15), (cx, py, 0.56),
                                         radius=0.025, segs=6, mat=MAT_EXT, tile="CAST_IRON_DARK"))
        # Timber chock blocks cradling bottom tier pipes
        for cy in (-0.48, 0.0, 0.48):
            objs.append(make_box(f"ChockL_{sx}_{cy:.1f}", (0.15, 0.09, 0.12), (cx, cy - 0.16, 0.21),
                                 (0.32, 0, 0), mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.006))
            objs.append(make_box(f"ChockR_{sx}_{cy:.1f}", (0.15, 0.09, 0.12), (cx, cy + 0.16, 0.21),
                                 (-0.32, 0, 0), mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.006))

    # Longitudinal tie beam connecting the two cradles underneath
    for sy in (-1, 1):
        objs.append(make_box(f"TieBeam_{sy}", (2.10, 0.08, 0.08), (0, sy * 0.52, 0.10),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.005))

    # 5 large hollow pipes stacked in 3+2 pyramid (with subtle length/offset variation)
    pipe_specs = [
        # (y, z, outer_r, inner_r, len, x_off, tile, bell)
        (-0.42, 0.365, 0.205, 0.165, 3.16, -0.02, "GALV_WEATHERED", True),
        (0.00, 0.375, 0.215, 0.172, 3.06, 0.05, "DB_RAIL_SLATE", True),
        (0.42, 0.365, 0.205, 0.165, 3.18, 0.00, "GALV_WEATHERED", False),
        (-0.21, 0.725, 0.205, 0.165, 3.10, -0.04, "DB_RAIL_SLATE", True),
        (0.21, 0.725, 0.205, 0.165, 3.12, 0.03, "GALV_WEATHERED", True),
    ]
    # Note: slight extra spacer beam / timber dunnage planks between tiers
    for sx in (-1, 1):
        objs.append(make_box(f"Dunnage_{sx}", (0.14, 1.06, 0.055), (sx * 1.02, 0.0, 0.58),
                             mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.005))
    # Raise upper 2 pipes above dunnage slightly so zero clipping; add raised cap pipe on top for H=1.38?
    # Actually brief says: "5 gestapelten großen Beton-/Stahlrohren, B 3,20 x T 1,45 x H 1,38 m"
    # Let's scale pipe radii slightly upward so 2 tiers + cradle cleanly hit ~1.36 m!
    objs_clear_note = None
    for o in list(objs):
        if "Dunnage" in o.name or "Chock" in o.name:
            bpy.data.objects.remove(o, do_unlink=True)
            objs.remove(o)

    # Recompute larger realistic DN450/DN500 pipe pyramid hitting H~1.34-1.38m cleanly
    r_big = 0.235
    r_in = 0.188
    # Tier 1 bottom sits on skid top flange (z=0.16), pipe centers at z=0.16 + 0.04 + r_big = 0.435 ->Wait 3*2*r_big=1.41
    # Place 3 bottom pipes at y = -0.44, 0.0, +0.44, radius 0.215? Wait 0.44 spacing => max r = 0.218
    # Actually: skid 0.16 + wood cradle 0.12 + bottom pipe D=0.45 (top=0.73) + dunnage 0.05 + top pipe D=0.48 -> top=1.26..1.38!
    for sx in (-1, 1):
        cx = sx * 1.02
        for cy in (-0.43, 0.0, 0.43):
            objs.append(make_box(f"ChockL_{sx}_{cy:.1f}", (0.16, 0.10, 0.12), (cx, cy - 0.15, 0.21),
                                 (0.35, 0, 0), mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0))
            objs.append(make_box(f"ChockR_{sx}_{cy:.1f}", (0.16, 0.10, 0.12), (cx, cy + 0.15, 0.21),
                                 (-0.35, 0, 0), mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0))
        objs.append(make_box(f"Dunnage_{sx}", (0.15, 1.08, 0.06), (cx, 0.0, 0.67),
                             mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0))
        # Extend uprights cleanly to top height 1.38m with amber safety caps
        for sy in (-1, 1):
            objs.append(make_box(f"PostExt_{sx}_{sy}", (0.11, 0.09, 0.26), (cx, sy * 0.67, 1.18),
                                 mat=MAT_EXT, tile="DB_RAIL_SLATE", bevel=0.0))
            objs.append(make_box(f"PostCap_{sx}_{sy}", (0.13, 0.11, 0.08), (cx, sy * 0.67, 1.34),
                                 mat=MAT_EXT, tile="FORKLIFT_AMBER", bevel=0.0))

    real_pipes = [
        (-0.43, 0.425, 0.205, 0.160, 3.16, -0.02, "GALV_WEATHERED", True, 0.0),
        (0.00, 0.430, 0.210, 0.164, 3.04, 0.06, "DB_RAIL_SLATE", True, math.pi),
        (0.43, 0.425, 0.205, 0.160, 3.20, 0.00, "GALV_WEATHERED", False, 0.0),
        (-0.22, 0.945, 0.235, 0.186, 3.10, -0.04, "DB_RAIL_SLATE", True, 0.0),
        (0.24, 0.945, 0.235, 0.186, 3.14, 0.03, "GALV_WEATHERED", True, math.pi),
    ]
    for i, (py, pz, ro, ri, plen, xoff, tile, bell, flip) in enumerate(real_pipes):
        objs.append(make_hollow_pipe(
            f"Pipe_{i}", ro, ri, plen, segs=12,
            loc=(xoff, py, pz), rot=(0.0, math.pi * 0.5 + flip, 0.0),
            mat=MAT_EXT, tile=tile, bell_end=bell,
        ))
    # Subtle steel tie-down strap wrapping over top pipes down to skid
    for sx in (-1, 1):
        cx = sx * 0.58
        pts = [
            (cx, -0.66, 0.14), (cx, -0.64, 0.48), (cx, -0.46, 0.98),
            (cx, -0.24, 1.21), (cx, 0.26, 1.21), (cx, 0.48, 0.98),
            (cx, 0.64, 0.48), (cx, 0.66, 0.14),
        ]
        objs.append(make_tube_path(f"Strap_{sx}", pts, radius=0.015, segs=4,
                                   mat=MAT_EXT, tile="CAST_IRON_DARK"))

    return _ground_center_and_export(objs, out_dir, "Prop_S03_PipeRack_V5")


def build_s03_pump_skid(out_dir):
    """Prop_S03_PumpSkid_V5 — Mobile industrial pump skid w/ motor, volute, gauge, hose (1.85 x 1.10 x 1.22m)."""
    clear_scene()
    objs = []

    # Heavy steel sled base skid (exact ~1.85m length)
    for sy in (-0.42, 0.42):
        objs.append(make_box(f"SkidRail_{sy:.2f}", (1.64, 0.11, 0.13), (0.0, sy, 0.065),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.006))
        # Turned-up sled end tips
        for sx in (-1, 1):
            objs.append(make_box(f"SkidTip_{sx}_{sy:.2f}", (0.12, 0.11, 0.10), (sx * 0.84, sy, 0.105),
                                 (0, -sx * 0.58, 0), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    for cx in (-0.68, -0.22, 0.25, 0.68):
        objs.append(make_box(f"SkidCross_{cx:.2f}", (0.10, 0.94, 0.10), (cx, 0.0, 0.08),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    objs.append(make_box("SkidDeck", (1.56, 0.90, 0.032), (0.0, 0.0, 0.145),
                         mat=MAT_EXT, tile="DB_RAIL_SLATE", bevel=0.0))

    # Electric drive motor (right side) with cooling fins, fan shroud & terminal box
    mx, my, mz = 0.34, 0.06, 0.44
    objs.append(make_box("MotorPlinth", (0.58, 0.46, 0.10), (mx, my, 0.21),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    objs.append(make_cyl("MotorBody", 0.215, 0.52, 12, (mx, my, mz), (0, math.pi * 0.5, 0),
                         mat=MAT_EXT, tile="DB_RAIL_SLATE"))
    # Radial longitudinal cooling fins around motor housing (unbeveled crisp ribs)
    for k in range(8):
        ang = 2.0 * math.pi * k / 8.0
        if math.sin(ang) < -0.58:
            continue
        objs.append(make_box(f"Fin_{k}", (0.44, 0.018, 0.032),
                             (mx, my + math.cos(ang) * 0.225, mz + math.sin(ang) * 0.225),
                             (ang + math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_cyl("FanCowl", 0.225, 0.13, 12, (mx + 0.30, my, mz), (0, math.pi * 0.5, 0),
                         mat=MAT_EXT, tile="FORKLIFT_AMBER"))
    objs.append(make_box("TermBox", (0.18, 0.16, 0.11), (mx - 0.04, my, mz + 0.255),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.006))

    # Shaft coupling + amber safety guard
    objs.append(make_cyl("CouplingGuard", 0.11, 0.24, 10, (-0.06, my, mz), (0, math.pi * 0.5, 0),
                         mat=MAT_EXT, tile="FORKLIFT_AMBER"))

    # Centrifugal volute pump casing (left-center)
    px, py, pz = -0.34, 0.06, 0.44
    objs.append(make_box("PumpFoot", (0.34, 0.36, 0.14), (px, py, 0.22),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    objs.append(make_cyl("Volute", 0.255, 0.20, 12, (px, py, pz + 0.02), (0, math.pi * 0.5, 0),
                         mat=MAT_EXT, tile="FORKLIFT_AMBER"))
    # Intake suction flange pointing toward -Y (front)
    objs.append(make_cyl("SuctionPipe", 0.11, 0.28, 10, (px, py - 0.18, pz), (math.pi * 0.5, 0, 0),
                         mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_cyl("SuctionFlange", 0.165, 0.036, 10, (px, py - 0.32, pz), (math.pi * 0.5, 0, 0),
                         mat=MAT_EXT, tile="CAST_IRON_DARK"))
    # Vertical discharge riser + elbow flange + pressure gauge
    objs.append(make_cyl("DischPipe", 0.088, 0.48, 10, (px - 0.12, py, 0.80),
                         mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_cyl("DischFlangeTop", 0.138, 0.034, 10, (px - 0.12, py, 1.02),
                         mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_cyl("DischNozzle", 0.082, 0.24, 10, (px - 0.24, py, 1.02), (0, math.pi * 0.5, 0),
                         mat=MAT_EXT, tile="GALV_WEATHERED"))
    # Pressure gauge facing -Y
    objs.append(make_cyl("GaugeStem", 0.016, 0.12, 6, (px - 0.02, py - 0.08, 0.90),
                         mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_cyl("GaugeBody", 0.068, 0.036, 10, (px - 0.02, py - 0.095, 0.98), (math.pi * 0.5, 0, 0),
                         mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_cyl("GaugeDial", 0.056, 0.012, 10, (px - 0.02, py - 0.115, 0.98), (math.pi * 0.5, 0, 0),
                         mat=MAT_EXT, tile="CLINIC_MED_WHITE"))

    # Pedestal electrical control box with red E-stop button (total H=1.22m)
    bx, by = 0.66, -0.22
    objs.append(make_cyl("CtrlPost", 0.032, 0.86, 6, (bx, by, 0.58), mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_box("CtrlBox", (0.30, 0.19, 0.34), (bx, by, 1.02), mat=MAT_EXT, tile="DB_RAIL_SLATE", bevel=0.008))
    objs.append(make_box("CtrlHood", (0.32, 0.22, 0.03), (bx, by - 0.015, 1.20), mat=MAT_EXT, tile="FORKLIFT_AMBER", bevel=0.0))
    objs.append(make_cyl("EStop", 0.026, 0.03, 8, (bx - 0.06, by - 0.105, 1.08), (math.pi * 0.5, 0, 0),
                         mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED"))
    objs.append(make_box("CtrlStripe", (0.24, 0.015, 0.05), (bx, by - 0.098, 0.92),
                         mat=MAT_EXT, tile="SAFETY_ORANGE_STRIPE"))

    # Coiled heavy discharge hose clear of suction flange (front-center of skid)
    for i in range(3):
        objs.append(make_torus_ring(
            f"HoseCoil_{i}", 0.185 - i * 0.010, 0.034, 12, 6,
            loc=(0.06 + i * 0.012, -0.30, 0.195 + i * 0.056),
            rot=(0.05 * (i % 2), 0.04, 0.0),
            mat=MAT_EXT, tile="CAST_IRON_DARK",
        ))
    objs.append(make_cyl("HoseCoupling", 0.048, 0.085, 8, (0.24, -0.44, 0.27), (0.0, math.pi * 0.48, 0.35),
                         mat=MAT_EXT, tile="GALV_WEATHERED"))

    return _ground_center_and_export(objs, out_dir, "Prop_S03_PumpSkid_V5")


def build_s03_maint_scaffold(out_dir):
    """Prop_S03_MaintScaffold_V5 — Rolling aluminum maintenance scaffold tower (2.10 x 1.05 x 2.65m)."""
    clear_scene()
    objs = []
    hx, hy = 0.98, 0.46

    # 4 heavy caster wheels grounded at z=0.0
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.extend(make_caster_wheel(
                f"Cas_{sx}_{sy}", (sx * hx, sy * hy, 0.0),
                wheel_r=0.075, width=0.042, fork_h=0.055, yaw=0.35 * sx,
            ))

    base_z = 0.21
    top_z = 2.62
    deck_z = 1.60
    # 2 vertical ladder end frames (left/right)
    for sx in (-1, 1):
        fx = sx * hx
        for sy in (-1, 1):
            objs.append(make_cyl(f"Vert_{sx}_{sy}", 0.028, top_z - base_z, 8,
                                 (fx, sy * hy, (base_z + top_z) * 0.5), mat=MAT_EXT, tile="GALV_WEATHERED"))
            objs.append(make_cyl(f"Cap_{sx}_{sy}", 0.032, 0.035, 8,
                                 (fx, sy * hy, top_z + 0.015), mat=MAT_EXT, tile="CAST_IRON_DARK"))
        # Ladder rungs up to deck & guardrails on top
        for rz in (0.34, 0.66, 0.98, 1.30, 1.60, 2.12, 2.58):
            objs.append(make_rod_between(f"Rung_{sx}_{rz:.2f}", (fx, -hy, rz), (fx, hy, rz),
                                         radius=0.018, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED"))

    # Horizontal ledger rails & diagonal X-braces
    for sy in (-1, 1):
        objs.append(make_rod_between(f"LowRail_{sy}", (-hx, sy * hy, 0.36), (hx, sy * hy, 0.36),
                                     radius=0.020, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED"))
        objs.append(make_rod_between(f"MidGuard_{sy}", (-hx, sy * hy, 2.12), (hx, sy * hy, 2.12),
                                     radius=0.019, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED"))
        objs.append(make_rod_between(f"TopGuard_{sy}", (-hx, sy * hy, 2.58), (hx, sy * hy, 2.58),
                                     radius=0.021, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED"))
    # Diagonal braces (back full X, front single diagonal so ladder side stays readable)
    objs.append(make_rod_between("DiagB1", (-hx, hy, 0.38), (hx, hy, 1.56),
                                 radius=0.017, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_rod_between("DiagB2", (hx, hy, 0.38), (-hx, hy, 1.56),
                                 radius=0.017, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_rod_between("DiagF1", (-hx, -hy, 0.38), (hx, -hy, 1.56),
                                 radius=0.017, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED"))
    # Safety warning bar strip along front base rail
    objs.append(make_box("WarnStrip", (0.86, 0.052, 0.085), (0.0, -hy - 0.012, 0.36),
                         mat=MAT_EXT, tile="SAFETY_ORANGE_STRIPE", bevel=0.0))

    # Walkable plywood deck + galvanized toe boards
    objs.append(make_box("DeckWood", (1.92, 0.88, 0.045), (0.0, 0.0, deck_z + 0.02),
                         mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.006))
    for sy in (-1, 1):
        objs.append(make_box(f"ToeY_{sy}", (1.94, 0.032, 0.14), (0.0, sy * 0.44, deck_z + 0.09),
                             mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.004))
    for sx in (-1, 1):
        objs.append(make_box(f"ToeX_{sx}", (0.032, 0.90, 0.14), (sx * 0.955, 0.0, deck_z + 0.09),
                             mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.004))
    # Small work toolbox left atop the deck
    objs.append(make_box("DeckBox", (0.42, 0.22, 0.19), (0.48, 0.10, deck_z + 0.135), (0, 0, -0.22),
                         mat=MAT_EXT, tile="FORKLIFT_AMBER", bevel=0.010))

    return _ground_center_and_export(objs, out_dir, "Prop_S03_MaintScaffold_V5")


# ---------------------------------------------------------------------------
# MAP04 KLINIK (3 Props)
# ---------------------------------------------------------------------------

def build_s04_triage_privacy_screen(out_dir):
    """Prop_S04_TriagePrivacyScreen_V5 — 3-panel angled rolling privacy screen (2.25 x 0.68 x 1.82m)."""
    clear_scene()
    objs = []
    pw = 0.76
    ph_bot = 0.24
    ph_top = 1.80
    ph = ph_top - ph_bot
    angles = [0.36, -0.22, 0.36]  # crisp compact zigzag folding posture (~2.20 x 0.66m)

    # Compute sequential hinged panel centers
    x_cur = -1.04
    y_cur = -0.10
    for idx, ang in enumerate(angles):
        ca, sa = math.cos(ang), math.sin(ang)
        cx = x_cur + ca * (pw * 0.5)
        cy = y_cur + sa * (pw * 0.5)
        parent = bpy.data.objects.new(f"PanelRoot_{idx}", None)
        bpy.context.collection.objects.link(parent)
        parent.location = Vector((cx, cy, 0.0))
        parent.rotation_euler = Euler((0, 0, ang), "XYZ")
        parts = []

        # Perimeter brushed tubular frame
        for sx in (-1, 1):
            parts.append(make_cyl(f"P{idx}_Vert_{sx}", 0.019, ph_top - 0.10, 6,
                                  (sx * (pw * 0.5 - 0.02), 0.0, (ph_top + 0.10) * 0.5),
                                  mat=MAT_EXT, tile="GALV_WEATHERED"))
            parts.append(make_cyl(f"P{idx}_Cap_{sx}", 0.022, 0.024, 6,
                                  (sx * (pw * 0.5 - 0.02), 0.0, ph_top + 0.01),
                                  mat=MAT_EXT, tile="CAST_IRON_DARK"))
        for rz in (ph_bot, ph_top - 0.03):
            parts.append(make_rod_between(f"P{idx}_Rail_{rz:.2f}",
                                          (-pw * 0.5 + 0.02, 0, rz), (pw * 0.5 - 0.02, 0, rz),
                                          radius=0.017, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
        # Slightly pleated taut medical vinyl screen inside frame
        cols = 5
        grid = []
        for r, rz in enumerate((ph_bot + 0.02, (ph_bot + ph_top) * 0.5, ph_top - 0.06)):
            row = []
            for c in range(cols):
                tx = c / float(cols - 1)
                xp = (-pw * 0.5 + 0.045) + tx * (pw - 0.09)
                pleat = 0.014 * math.sin(tx * math.pi * 4.0)
                row.append(Vector((xp, pleat, rz)))
            grid.append(row)
        parts.append(make_solid_grid_sheet(f"P{idx}_Sheet", grid, thickness=0.014,
                                           mat=MAT_EXT, tile="CLINIC_MED_WHITE", scale=0.84, smooth=False))
        # Subtle red medical stripe/cross band on center panel
        if idx == 1:
            parts.append(make_box("MedBand", (pw - 0.12, 0.036, 0.065), (0, 0, ph_top - 0.24),
                                  mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.0))
            parts.append(make_box("MedCrossV", (0.065, 0.042, 0.22), (0, 0, 1.15),
                                  mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.0))
            parts.append(make_box("MedCrossH", (0.22, 0.042, 0.065), (0, 0, 1.15),
                                  mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.0))
        else:
            parts.append(make_box(f"P{idx}_Trim", (pw - 0.12, 0.034, 0.042), (0, 0, ph_top - 0.24),
                                  mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))

        # T-bar rolling legs at panel edges
        leg_xs = (-pw * 0.5 + 0.02, pw * 0.5 - 0.02) if idx == 1 else (
            (-pw * 0.5 + 0.02,) if idx == 0 else (pw * 0.5 - 0.02,)
        )
        for lx in leg_xs:
            parts.append(make_box(f"P{idx}_Foot_{lx:.2f}", (0.042, 0.42, 0.038), (lx, 0, 0.095),
                                  mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
            for sy in (-0.18, 0.18):
                parts.extend(make_caster_wheel(
                    f"P{idx}_Cas_{lx:.2f}_{sy:.2f}", (lx, sy, 0.0),
                    wheel_r=0.034, width=0.022, fork_h=0.022, yaw=0.0,
                ))

        bpy.context.view_layer.update()
        mw = parent.matrix_world.copy()
        for p in parts:
            p.matrix_world = mw @ p.matrix_world
            objs.append(p)
        bpy.data.objects.remove(parent, do_unlink=True)

        # Advance hinge point
        x_cur += ca * pw
        y_cur += sa * pw
        # Hinge clamp collar between panels
        if idx < 2:
            for hz in (0.48, 1.56):
                objs.append(make_cyl(f"Hinge_{idx}_{hz:.1f}", 0.026, 0.06, 8, (x_cur, y_cur, hz),
                                     mat=MAT_EXT, tile="CAST_IRON_DARK"))

    return _ground_center_and_export(objs, out_dir, "Prop_S04_TriagePrivacyScreen_V5")


def build_s04_med_cart_iv_cluster(out_dir):
    """Prop_S04_MedCartIvCluster_V5 — Hospital crash cart w/ monitor + 5-arm IV stand (1.35 x 0.75 x 1.85m)."""
    clear_scene()
    objs = []

    # Left: mobile crash/equipment cart
    cx, cy = -0.24, -0.02
    cw, cd = 0.72, 0.50
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.extend(make_caster_wheel(
                f"CCas_{sx}_{sy}", (cx + sx * 0.28, cy + sy * 0.19, 0.0),
                wheel_r=0.052, width=0.028, fork_h=0.032, yaw=0.15 * sx,
            ))
    objs.append(make_box("CartBumper", (cw + 0.04, cd + 0.04, 0.065), (cx, cy, 0.165),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.016))
    objs.append(make_box("CartBody", (cw, cd, 0.74), (cx, cy, 0.565),
                         mat=MAT_EXT, tile="CLINIC_MED_WHITE", bevel=0.014))
    # 4 drawers with emergency red accent on bottom/top crash drawers + brushed handles
    dr_specs = [
        (0.84, 0.115, "HYDRANT_SIGNAL_RED"),
        (0.70, 0.125, "CLINIC_MED_WHITE"),
        (0.55, 0.135, "CLINIC_MED_WHITE"),
        (0.36, 0.185, "HYDRANT_SIGNAL_RED"),
    ]
    for i, (dz, dh, tile) in enumerate(dr_specs):
        objs.append(make_box(f"Drawer_{i}", (cw - 0.08, 0.026, dh), (cx, cy - cd * 0.5 - 0.008, dz),
                             mat=MAT_EXT, tile=tile, bevel=0.0))
        objs.append(make_box(f"Handle_{i}", (cw * 0.52, 0.024, 0.022), (cx, cy - cd * 0.5 - 0.030, dz + dh * 0.12),
                             mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
    # Molded top tray lip & stainless push handle rail
    objs.append(make_box("TrayTop", (cw + 0.03, cd + 0.03, 0.036), (cx, cy, 0.945),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
    objs.append(make_tube_path("PushHandle",
                               [(cx - cw * 0.5, cy - 0.16, 0.90), (cx - cw * 0.5 - 0.10, cy - 0.16, 0.96),
                                (cx - cw * 0.5 - 0.10, cy + 0.16, 0.96), (cx - cw * 0.5, cy + 0.16, 0.90)],
                               radius=0.015, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))

    # Vital-signs monitor on cart top angled slightly toward -Y/+X
    mx, my = cx - 0.06, cy + 0.04
    objs.append(make_box("MonBase", (0.24, 0.18, 0.035), (mx, my, 0.98), (0, 0, -0.18),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    objs.append(make_box("MonCase", (0.31, 0.16, 0.25), (mx, my + 0.01, 1.12), (0.12, 0, -0.18),
                         mat=MAT_EXT, tile="CLINIC_MED_WHITE", bevel=0.012))
    objs.append(make_box("MonScreen", (0.24, 0.02, 0.18), (mx - 0.015, my - 0.068, 1.125), (0.12, 0, -0.18),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    objs.append(make_box("MonHandle", (0.18, 0.04, 0.025), (mx, my + 0.02, 1.265), (0, 0, -0.18),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
    # Kidney tray & bottle next to monitor
    objs.append(make_box("TrayDish", (0.18, 0.11, 0.028), (cx + 0.21, cy - 0.08, 0.975), (0, 0, 0.25),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
    objs.append(make_cyl("MedBottle", 0.032, 0.11, 8, (cx + 0.22, cy + 0.10, 1.015),
                         mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED"))

    # Right: 5-arm rolling IV drip stand with 2 saline bags
    ix, iy = 0.44, 0.06
    objs.append(make_cyl("IvHub", 0.056, 0.09, 8, (ix, iy, 0.115), mat=MAT_EXT, tile="GALV_WEATHERED"))
    for k in range(5):
        ang = 2.0 * math.pi * k / 5.0 + 0.2
        ca, sa = math.cos(ang), math.sin(ang)
        objs.append(make_rod_between(f"IvArm_{k}", (ix, iy, 0.11), (ix + ca * 0.27, iy + sa * 0.27, 0.085),
                                     radius=0.017, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
        objs.extend(make_caster_wheel(
            f"IvCas_{k}", (ix + ca * 0.27, iy + sa * 0.27, 0.0),
            wheel_r=0.028, width=0.018, fork_h=0.020, yaw=ang,
        ))
    objs.append(make_cyl("IvPoleLow", 0.018, 1.06, 6, (ix, iy, 0.68), mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_cyl("IvCollar", 0.028, 0.055, 6, (ix, iy, 1.21), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_cyl("IvPoleUp", 0.012, 0.64, 6, (ix, iy, 1.52), mat=MAT_EXT, tile="GALV_WEATHERED"))
    # Twin ram-horn hooks + hanging saline bags
    for sx in (-1, 1):
        objs.append(make_tube_path(
            f"IvHook_{sx}",
            [(ix, iy, 1.82), (ix + sx * 0.09, iy, 1.85), (ix + sx * 0.16, iy, 1.81), (ix + sx * 0.15, iy, 1.74)],
            radius=0.008, segs=4, mat=MAT_EXT, tile="GALV_WEATHERED"))
        bx = ix + sx * 0.15
        objs.append(make_box(f"IvBag_{sx}", (0.095, 0.048, 0.19), (bx, iy, 1.62), (0, sx * 0.05, 0),
                             mat=MAT_EXT, tile="CLINIC_MED_WHITE", bevel=0.018, segs=1, smooth=True))
        objs.append(make_box(f"IvLbl_{sx}", (0.072, 0.052, 0.045), (bx, iy, 1.63), (0, sx * 0.05, 0),
                             mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED" if sx < 0 else "GALV_WEATHERED"))
        objs.append(make_tube_path(
            f"IvTube_{sx}",
            [(bx, iy, 1.52), (bx - sx * 0.03, iy - 0.05, 1.32), (ix + sx * 0.05, iy - 0.02, 1.15)],
            radius=0.005, segs=4, mat=MAT_EXT, tile="GALV_WEATHERED"))

    return _ground_center_and_export(objs, out_dir, "Prop_S04_MedCartIvCluster_V5")


def build_s04_oxygen_rack(out_dir):
    """Prop_S04_OxygenRack_V5 — Steel rack holding 6 medical O2 cylinders w/ regulators (1.15 x 0.68 x 1.56m)."""
    clear_scene()
    objs = []
    rw, rd = 1.14, 0.66

    # Heavy base plate with beveled ramp lip on front -Y
    objs.append(make_box("RackBase", (rw, rd, 0.055), (0.0, 0.0, 0.0275),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.006))
    objs.append(make_wedge_box("RampLip", (rw, 0.10, 0.050), (rw, 0.02, 0.050), (0, 0.04),
                               loc=(0.0, -rd * 0.5 - 0.02, 0.025), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.004))

    # Rear & side steel uprights + divider frame + upper signage bar (max H=1.56m)
    for sx in (-1, 1):
        ux = sx * (rw * 0.5 - 0.035)
        objs.append(make_box(f"RearPost_{sx}", (0.055, 0.055, 1.50), (ux, rd * 0.5 - 0.035, 0.80),
                             mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
        objs.append(make_box(f"FrontPost_{sx}", (0.045, 0.045, 1.02), (ux, -rd * 0.5 + 0.055, 0.56),
                             mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
        for rz in (0.56, 0.98):
            objs.append(make_box(f"SideBar_{sx}_{rz:.2f}", (0.038, rd - 0.10, 0.042), (ux, 0.01, rz),
                                 mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
    # Rear crossbars & top warning header bar
    for rz in (0.56, 0.98, 1.51):
        objs.append(make_box(f"RearBar_{rz:.2f}", (rw - 0.02, 0.045, 0.065 if rz > 1.4 else 0.05),
                             (0, rd * 0.5 - 0.035, rz), mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
    objs.append(make_box("SignPlaque", (0.52, 0.024, 0.11), (0, rd * 0.5 - 0.068, 1.50),
                         mat=MAT_EXT, tile="CLINIC_MED_WHITE", bevel=0.0))
    objs.append(make_box("SignStripe", (0.50, 0.028, 0.036), (0, rd * 0.5 - 0.070, 1.50),
                         mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED"))
    # Divider bar between front & rear cylinder rows
    objs.append(make_box("MidDivider", (rw - 0.08, 0.036, 0.04), (0, 0.01, 0.78),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))

    # 6 medical O2 cylinders (2 rows x 3 cols) with domes, valves & regulators
    cyl_prof = [
        (0.115, 0.0), (0.118, 0.04), (0.118, 0.96), (0.106, 1.07),
        (0.074, 1.15), (0.034, 1.20),
    ]
    idx = 0
    for ry, cy in enumerate((-0.145, 0.145)):
        for rx, cx in enumerate((-0.31, 0.0, 0.31)):
            tile = "CLINIC_MED_WHITE" if (idx % 3 != 1) else "GALV_WEATHERED"
            objs.append(make_lathe(f"O2Cyl_{idx}", cyl_prof, segs=10, loc=(cx, cy, 0.055),
                                   mat=MAT_EXT, tile=tile, smooth=True))
            # Shoulder color-code collar ring
            objs.append(make_cyl(f"O2Collar_{idx}", 0.108, 0.055, 10, (cx, cy, 1.105),
                                 mat=MAT_EXT, tile="DB_RAIL_SLATE" if (ry == 1) else "CLINIC_MED_WHITE"))
            # Valve neck, T-handle & pressure regulator gauge
            objs.append(make_cyl(f"Valve_{idx}", 0.024, 0.12, 6, (cx, cy, 1.31),
                                 mat=MAT_EXT, tile="GALV_WEATHERED"))
            objs.append(make_cyl(f"ValveWheel_{idx}", 0.044, 0.022, 6, (cx, cy, 1.385),
                                 mat=MAT_EXT, tile="CAST_IRON_DARK"))
            objs.append(make_cyl(f"RegDial_{idx}", 0.032, 0.026, 6, (cx + 0.032, cy - 0.045, 1.325),
                                 (math.pi * 0.5, 0, -0.3), mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED" if idx == 0 else "CLINIC_MED_WHITE"))
            idx += 1

    # Draped front safety chain across front posts at z=0.88
    p0, p1 = Vector((-rw * 0.5 + 0.05, -rd * 0.5 + 0.04, 0.88)), Vector((rw * 0.5 - 0.05, -rd * 0.5 + 0.04, 0.88))
    chain_pts = []
    for k in range(9):
        t = k / 8.0
        p = p0.lerp(p1, t)
        p.y -= 0.028 * math.sin(t * math.pi)
        p.z -= 0.065 * 4.0 * t * (1.0 - t)
        chain_pts.append(p)
    objs.append(make_tube_path("SafetyChain", chain_pts, radius=0.011, segs=4,
                               mat=MAT_EXT, tile="CAST_IRON_DARK"))

    return _ground_center_and_export(objs, out_dir, "Prop_S04_OxygenRack_V5")


# ---------------------------------------------------------------------------
# MAP05 BAHNHOF (3 Props)
# ---------------------------------------------------------------------------

def build_s05_ticket_machine(out_dir):
    """Prop_S05_TicketMachine_V5 — DB-style ticket vending machine / info stele (1.10 x 0.62 x 2.05m)."""
    clear_scene()
    objs = []

    # Concrete/dark steel mounting plinth
    objs.append(make_box("BasePlinth", (1.08, 0.58, 0.14), (0, 0.02, 0.07),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.010))
    # Main cabinet monolith in DB slate
    objs.append(make_box("MainBody", (0.98, 0.48, 1.78), (0, 0.04, 1.03),
                         mat=MAT_EXT, tile="DB_RAIL_SLATE", bevel=0.018))
    # Iconic DB signal-red top header box & projecting rain canopy hood (total H=2.05, D=0.62)
    objs.append(make_box("HeaderRed", (1.02, 0.52, 0.22), (0, 0.03, 1.93),
                         mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.014))
    objs.append(make_wedge_box("RainHood", (1.08, 0.60, 0.065), (1.08, 0.54, 0.065), (0, 0.03),
                               loc=(0, -0.02, 2.02), mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.010))
    # Vertical side accent pilasters
    for sx in (-1, 1):
        objs.append(make_box(f"SideTrim_{sx}", (0.045, 0.50, 1.72), (sx * 0.495, 0.035, 1.00),
                             mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.006))

    # Recessed front interaction face (facing -Y)
    fy = -0.205
    objs.append(make_box("FrontPlate", (0.86, 0.030, 1.24), (0, fy, 1.12),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.008))
    # Touchscreen display bezel + dark glossy screen + DB header badge
    objs.append(make_box("HeaderBadge", (0.28, 0.018, 0.11), (-0.28, -0.235, 1.92),
                         mat=MAT_EXT, tile="CLINIC_MED_WHITE", bevel=0.0))
    objs.append(make_box("HeaderBadgeIn", (0.22, 0.022, 0.065), (-0.28, -0.238, 1.92),
                         mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.0))
    objs.append(make_box("ScreenBezel", (0.48, 0.032, 0.42), (-0.12, fy - 0.022, 1.38),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.008))
    objs.append(make_box("ScreenGlass", (0.42, 0.014, 0.35), (-0.12, fy - 0.036, 1.38),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    objs.append(make_box("ScreenTopBar", (0.40, 0.016, 0.035), (-0.12, fy - 0.042, 1.525),
                         mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.0))
    # Timetable / info mini-board on right column (using face-fit faded poster!)
    objs.append(make_box("TimetableFrame", (0.28, 0.026, 0.66), (0.26, fy - 0.020, 1.26),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.005))
    objs.append(make_box("TimetablePoster", (0.24, 0.010, 0.60), (0.26, fy - 0.032, 1.26),
                         mat=MAT_EXT, tile="POSTER_LITFASS_FADED", face_fit_axis="Y"))

    # Payment block (coin slot, card reader bezel, keypad shelf)
    objs.append(make_box("PayShelf", (0.48, 0.085, 0.045), (-0.12, fy - 0.042, 1.09), (0.22, 0, 0),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.006))
    objs.append(make_box("CardReader", (0.14, 0.036, 0.16), (-0.22, fy - 0.026, 0.96),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.006))
    objs.append(make_box("CoinSlot", (0.10, 0.030, 0.12), (-0.02, fy - 0.022, 0.96),
                         mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.005))
    # Lower ticket pickup hopper recess & flap
    objs.append(make_box("HopperFrame", (0.46, 0.048, 0.24), (-0.12, fy - 0.024, 0.68),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.008))
    objs.append(make_box("HopperFlap", (0.38, 0.018, 0.15), (-0.12, fy - 0.044, 0.68), (0.18, 0, 0),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.004))

    return _ground_center_and_export(objs, out_dir, "Prop_S05_TicketMachine_V5")


def build_s05_platform_bench_luggage(out_dir):
    """Prop_S05_PlatformBenchLuggage_V5 — 3-seat DB metal bench + 2 abandoned suitcases (2.35 x 0.88 x 0.86m)."""
    clear_scene()
    objs = []
    bx = -0.26

    # Modern steel spine beam + 2 flared cast leg frames
    objs.append(make_box("BenchSpine", (1.66, 0.09, 0.075), (bx, 0.02, 0.36),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.006))
    for sx in (-1, 1):
        lx = bx + sx * 0.64
        objs.append(make_box(f"LegCol_{sx}", (0.075, 0.11, 0.36), (lx, 0.02, 0.19),
                             mat=MAT_EXT, tile="DB_RAIL_SLATE", bevel=0.006))
        objs.append(make_box(f"LegFoot_{sx}", (0.14, 0.56, 0.032), (lx, 0.04, 0.016),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.005))
        # Curved support bracket holding seat/back
        objs.append(make_tube_path(
            f"Bracket_{sx}",
            [(lx, -0.22, 0.41), (lx, 0.02, 0.36), (lx, 0.22, 0.44), (lx, 0.30, 0.74)],
            radius=0.022, segs=6, mat=MAT_EXT, tile="DB_RAIL_SLATE"))

    # 3 contoured perforated-look slatted metal bucket seats (clean low-poly slats)
    for s_idx, ox in enumerate((-0.55, 0.0, 0.55)):
        sx_c = bx + ox
        for i in range(4):
            # Seat slats
            objs.append(make_box(f"Seat_{s_idx}_{i}", (0.48, 0.092, 0.022),
                                 (sx_c, -0.16 + i * 0.11, 0.435 + (i == 0) * 0.012),
                                 (-0.08 if i == 0 else 0.03, 0, 0),
                                 mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
            # Backrest slats gently reclined
            objs.append(make_box(f"Back_{s_idx}_{i}", (0.48, 0.022, 0.088),
                                 (sx_c, 0.235 + i * 0.022, 0.51 + i * 0.098),
                                 (-0.22, 0, 0),
                                 mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))

    # 4 loop armrests dividing the 3 seats
    for ax in (-0.825, -0.275, 0.275, 0.825):
        objs.append(make_tube_path(
            f"Arm_{ax:.2f}",
            [(bx + ax, 0.22, 0.48), (bx + ax, 0.18, 0.62), (bx + ax, -0.14, 0.61), (bx + ax, -0.18, 0.44)],
            radius=0.017, segs=5, mat=MAT_EXT, tile="DB_RAIL_SLATE"))

    # Abandoned Luggage 1: hard-shell rolling suitcase beside bench (right)
    kx, ky = 0.88, -0.08
    kyaw = -0.32
    objs.append(make_box("SuitcaseBody", (0.44, 0.24, 0.56), (kx, ky, 0.32), (0, 0, kyaw),
                         mat=MAT_EXT, tile="DB_RAIL_SLATE", bevel=0.028, segs=1, smooth=True))
    # Molded protective ribs & red luggage strap
    for rz in (0.20, 0.32, 0.44):
        objs.append(make_box(f"CaseRib_{rz:.2f}", (0.455, 0.255, 0.018), (kx, ky, rz), (0, 0, kyaw),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    objs.append(make_box("CaseStrap", (0.048, 0.262, 0.575), (kx, ky, 0.32), (0, 0, kyaw),
                         mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.0))
    # 4 tiny casters under suitcase
    ca, sa = math.cos(kyaw), math.sin(kyaw)
    for sx in (-0.16, 0.16):
        for sy in (-0.08, 0.08):
            wx = kx + sx * ca - sy * sa
            wy = ky + sx * sa + sy * ca
            objs.append(make_cyl(f"SCas_{sx:.2f}_{sy:.2f}", 0.026, 0.022, 6, (wx, wy, 0.026),
                                 (math.pi * 0.5, 0, kyaw), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    # Extended telescoping twin-rail pull handle up to z=0.86m
    for sx in (-0.08, 0.08):
        hx_ = kx + sx * ca
        hy_ = ky + sx * sa
        objs.append(make_cyl(f"Tele_{sx:.2f}", 0.010, 0.28, 6, (hx_, hy_, 0.71),
                             mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_box("TeleGrip", (0.20, 0.028, 0.028), (kx, ky, 0.845), (0, 0, kyaw),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))

    # Abandoned Luggage 2: soft canvas duffle bag resting angled at front-right corner
    dx, dy = 0.62, -0.32
    objs.append(make_box("DuffleBody", (0.48, 0.26, 0.26), (dx, dy, 0.13), (0.04, -0.05, 0.48),
                         mat=MAT_EXT, tile="TARP_CANVAS_FADED", bevel=0.055, segs=1, smooth=True))
    objs.append(make_box("DuffleStrapA", (0.036, 0.275, 0.275), (dx - 0.10, dy - 0.05, 0.135), (0, 0, 0.48),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    objs.append(make_box("DuffleStrapB", (0.036, 0.275, 0.275), (dx + 0.10, dy + 0.05, 0.135), (0, 0, 0.48),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))

    return _ground_center_and_export(objs, out_dir, "Prop_S05_PlatformBenchLuggage_V5")


def build_s05_signal_relay_box(out_dir):
    """Prop_S05_SignalRelayBox_V5 — Trackside concrete plinth, 2 relay cabinets, duct & dwarf signal (1.85 x 0.82 x 1.68m)."""
    clear_scene()
    objs = []

    # Concrete plinth slab
    objs.append(make_box("ConcretePlinth", (1.84, 0.80, 0.14), (0, 0, 0.07),
                         mat=MAT_NAT, tile="BOULDER_GRANITE_MOSS", bevel=0.018))

    # Cabinet 1 (left large DB relay box, peak z=1.56)
    c1x, c1y = -0.48, 0.04
    objs.append(make_box("Cab1Base", (0.70, 0.44, 0.08), (c1x, c1y, 0.18),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.006))
    objs.append(make_box("Cab1Body", (0.72, 0.46, 1.24), (c1x, c1y, 0.84),
                         mat=MAT_EXT, tile="DB_RAIL_SLATE", bevel=0.012))
    # Overhanging sloped rain roof
    objs.append(make_wedge_box("Cab1Roof", (0.78, 0.56, 0.09), (0.78, 0.46, 0.09), (0, 0.04),
                               loc=(c1x, c1y - 0.01, 1.50), mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.008))
    # Double recessed doors, handles & louver vents
    for sx in (-0.165, 0.165):
        objs.append(make_box(f"Cab1Door_{sx:.2f}", (0.31, 0.022, 1.08), (c1x + sx, c1y - 0.232, 0.84),
                             mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.005))
    objs.append(make_box("Cab1Handle", (0.032, 0.042, 0.18), (c1x - 0.03, c1y - 0.255, 0.86),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.004))
    for k in range(3):
        objs.append(make_box(f"Cab1Vent_{k}", (0.20, 0.026, 0.028), (c1x - 0.165, c1y - 0.244, 0.42 + k * 0.05),
                             mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_box("Cab1Warn", (0.22, 0.022, 0.085), (c1x + 0.165, c1y - 0.246, 1.18),
                         mat=MAT_EXT, tile="SAFETY_ORANGE_STRIPE", face_fit_axis="Y"))

    # Cabinet 2 (smaller adjacent relay box)
    c2x, c2y = 0.18, 0.06
    objs.append(make_box("Cab2Base", (0.44, 0.36, 0.08), (c2x, c2y, 0.18),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.006))
    objs.append(make_box("Cab2Body", (0.46, 0.38, 0.90), (c2x, c2y, 0.67),
                         mat=MAT_EXT, tile="DB_RAIL_SLATE", bevel=0.010))
    objs.append(make_wedge_box("Cab2Roof", (0.50, 0.46, 0.075), (0.50, 0.38, 0.075), (0, 0.03),
                               loc=(c2x, c2y - 0.01, 1.155), mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.006))
    objs.append(make_box("Cab2Door", (0.38, 0.022, 0.78), (c2x, c2y - 0.192, 0.67),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.005))
    objs.append(make_box("Cab2Lock", (0.036, 0.032, 0.10), (c2x - 0.12, c2y - 0.208, 0.68),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.004))

    # Galvanized cable duct linking cabinets down into plinth
    objs.append(make_box("CableDuctH", (0.28, 0.09, 0.09), (-0.12, 0.16, 0.40),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.006))
    objs.append(make_tube_path("ConduitR",
                               [(0.32, 0.12, 0.42), (0.48, 0.12, 0.42), (0.48, 0.12, 0.14)],
                               radius=0.028, segs=6, mat=MAT_EXT, tile="CAST_IRON_DARK"))

    # Right side: German dwarf railway track signal (mast peaking at z=1.68m!)
    sx_pos, sy_pos = 0.68, -0.02
    objs.append(make_cyl("SigFlange", 0.115, 0.035, 10, (sx_pos, sy_pos, 0.155),
                         mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_cyl("SigMast", 0.048, 1.18, 10, (sx_pos, sy_pos, 0.74),
                         mat=MAT_EXT, tile="DB_RAIL_SLATE"))
    # High-vis railway mast collar
    objs.append(make_cyl("SigStripe", 0.052, 0.24, 10, (sx_pos, sy_pos, 0.90),
                         mat=MAT_EXT, tile="SAFETY_ORANGE_STRIPE"))
    # Rounded rectangular signal head housing + deep sun hoods + red/green railway lenses
    objs.append(make_box("SigHead", (0.28, 0.22, 0.50), (sx_pos, sy_pos - 0.02, 1.42),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.024, segs=1))
    objs.append(make_box("SigBorder", (0.31, 0.022, 0.53), (sx_pos, sy_pos - 0.122, 1.42),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
    for i, (lz, ltile) in enumerate(((1.53, "HYDRANT_SIGNAL_RED"), (1.32, "GARDEN_GREEN_PVC"))):
        objs.append(make_cyl(f"SigLens_{i}", 0.058, 0.022, 10, (sx_pos, sy_pos - 0.135, lz), (math.pi * 0.5, 0, 0),
                             mat=MAT_EXT, tile=ltile))
        # Deep half-hood shade over lens
        objs.append(make_box(f"SigHoodTop_{i}", (0.14, 0.12, 0.018), (sx_pos, sy_pos - 0.18, lz + 0.062),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
        for hsx in (-0.065, 0.065):
            objs.append(make_box(f"SigHoodSide_{i}_{hsx:.2f}", (0.016, 0.095, 0.09), (sx_pos + hsx, sy_pos - 0.17, lz + 0.018),
                                 mat=MAT_EXT, tile="CAST_IRON_DARK"))

    return _ground_center_and_export(objs, out_dir, "Prop_S05_SignalRelayBox_V5")


# ---------------------------------------------------------------------------
# MAP06 CHEMIEPARK (2 Props)
# ---------------------------------------------------------------------------

def _make_flanged_pipe(prefix, outer_r, inner_r, length, loc, mat_pipe=MAT_EXT, tile_pipe="FORKLIFT_AMBER",
                       mid_flange=False, valve=False):
    """Horizontal X-aligned heavy chemical pipe with bolted ring flanges & optional gate valve."""
    objs = []
    px, py, pz = loc
    rot = (0.0, math.pi * 0.5, 0.0)
    objs.append(make_hollow_pipe(f"{prefix}_Body", outer_r, inner_r, length, segs=10, loc=loc, rot=rot,
                                 mat=mat_pipe, tile=tile_pipe))
    flange_xs = [px - length * 0.49, px + length * 0.49]
    if mid_flange:
        flange_xs.append(px - 0.10)
    for fi, fx in enumerate(flange_xs):
        fr = outer_r + 0.072
        objs.append(make_hollow_pipe(f"{prefix}_Flange_{fi}", fr, inner_r, 0.052, segs=10,
                                     loc=(fx, py, pz), rot=rot, mat=MAT_EXT, tile="CAST_IRON_DARK"))
        # 4 crisp bolt studs around end flange circumference
        if fi in (0, 1):
            for b in range(4):
                ang = 2.0 * math.pi * b / 4.0 + 0.35
                by = py + math.cos(ang) * (outer_r + 0.042)
                bz = pz + math.sin(ang) * (outer_r + 0.042)
                objs.append(make_cyl(f"{prefix}_Bolt_{fi}_{b}", 0.016, 0.074, 5,
                                     (fx, by, bz), rot, mat=MAT_EXT, tile="GALV_WEATHERED"))
    if valve:
        vx = px + 0.42
        objs.append(make_cyl(f"{prefix}_VStub", 0.072, 0.24, 8, (vx, py, pz + outer_r + 0.09),
                             mat=MAT_EXT, tile="CAST_IRON_DARK"))
        objs.append(make_cyl(f"{prefix}_VBonnet", 0.105, 0.055, 8, (vx, py, pz + outer_r + 0.21),
                             mat=MAT_EXT, tile="GALV_WEATHERED"))
        objs.append(make_cyl(f"{prefix}_VStem", 0.018, 0.14, 6, (vx, py, pz + outer_r + 0.28),
                             mat=MAT_EXT, tile="GALV_WEATHERED"))
        # Gate valve handwheel with spokes
        wz = pz + outer_r + 0.345
        objs.append(make_torus_ring(f"{prefix}_VWheel", 0.135, 0.018, 10, 5, (vx, py, wz),
                                    mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED"))
        for sp in range(3):
            a = sp * math.pi / 3.0
            objs.append(make_rod_between(
                f"{prefix}_VSpoke_{sp}",
                (vx - math.cos(a) * 0.125, py - math.sin(a) * 0.125, wz),
                (vx + math.cos(a) * 0.125, py + math.sin(a) * 0.125, wz),
                radius=0.010, segs=4, mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED"))
    return objs


def build_s06_flange_pipe_bundle(out_dir):
    """Prop_S06_FlangePipeBundle_V5 — Heavy cradles, color-coded flange pipes & gate valves (3.40 x 1.55 x 1.45m)."""
    clear_scene()
    objs = []

    # Heavy bolted steel cradle bunks (crisp unbeveled structural steel)
    for sx in (-1, 1):
        cx = sx * 1.04
        objs.append(make_box(f"CradleBase_{sx}", (0.18, 1.50, 0.16), (cx, 0.0, 0.08),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
        for sy in (-1, 1):
            py = sy * 0.70
            objs.append(make_box(f"Upright_{sx}_{sy}", (0.14, 0.10, 0.94), (cx, py, 0.56),
                                 mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
            objs.append(make_box(f"CapY_{sx}_{sy}", (0.16, 0.12, 0.08), (cx, py, 1.06),
                                 mat=MAT_EXT, tile="FORKLIFT_AMBER", bevel=0.0))
            objs.append(make_rod_between(f"Knee_{sx}_{sy}", (cx, py - sy * 0.25, 0.16), (cx, py, 0.56),
                                         radius=0.026, segs=5, mat=MAT_EXT, tile="CAST_IRON_DARK"))
        # Tier divider beams
        objs.append(make_box(f"MidBunk_{sx}", (0.16, 1.16, 0.09), (cx, 0.0, 0.65),
                             mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0))
    for sy in (-0.54, 0.54):
        objs.append(make_box(f"LongTie_{sy:.2f}", (2.14, 0.09, 0.09), (0, sy, 0.10),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))

    # 2 thick lower tier pipes + 2 upper tier flange pipes with gate valve handwheels (peaking ~1.45m!)
    objs.extend(_make_flanged_pipe("PipeBL", 0.215, 0.162, 3.36, (0.0, -0.34, 0.39),
                                   tile_pipe="FORKLIFT_AMBER", mid_flange=True, valve=False))
    objs.extend(_make_flanged_pipe("PipeBR", 0.205, 0.154, 3.24, (0.04, 0.34, 0.38),
                                   tile_pipe="GALV_WEATHERED", mid_flange=True, valve=False))
    objs.extend(_make_flanged_pipe("PipeTL", 0.185, 0.138, 3.32, (-0.03, -0.25, 0.89),
                                   tile_pipe="GALV_WEATHERED", mid_flange=True, valve=True))
    objs.extend(_make_flanged_pipe("PipeTR", 0.180, 0.132, 3.18, (0.05, 0.26, 0.89),
                                   tile_pipe="FORKLIFT_AMBER", mid_flange=False, valve=True))

    # Safety tie-down bands over bundle
    for cx in (-0.56, 0.58):
        pts = [
            (cx, -0.70, 0.15), (cx, -0.64, 0.55), (cx, -0.45, 1.09),
            (cx, 0.45, 1.09), (cx, 0.64, 0.55), (cx, 0.70, 0.15),
        ]
        objs.append(make_tube_path(f"Band_{cx:.2f}", pts, radius=0.014, segs=4,
                                   mat=MAT_EXT, tile="CAST_IRON_DARK"))

    return _ground_center_and_export(objs, out_dir, "Prop_S06_FlangePipeBundle_V5")


def build_s06_dekon_basin_hose(out_dir):
    """Prop_S06_DekonBasinHose_V5 — Yellow collapsible decon basin + hose reel & spray lance (2.40 x 1.95 x 1.15m)."""
    clear_scene()
    objs = []

    # Left/center: collapsible yellow chemical decon catch basin (1.72 x 1.66 x 0.36m)
    bcx, bcy = -0.32, 0.08
    bw, bd, bh = 1.68, 1.62, 0.34
    hx, hy = bw * 0.5, bd * 0.5
    # Heavy rubber/yellow basin floor + raised duckboard grating
    objs.append(make_box("BasinFloor", (bw - 0.08, bd - 0.08, 0.045), (bcx, bcy, 0.0225),
                         mat=MAT_EXT, tile="GRIT_BIN_YELLOW", bevel=0.0))
    for k in range(5):
        objs.append(make_box(f"Grate_{k}", (1.06, 0.13, 0.032), (bcx, bcy - 0.38 + k * 0.19, 0.058),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    for sx in (-0.42, 0.42):
        objs.append(make_box(f"GrateRail_{sx:.2f}", (0.06, 0.92, 0.028), (bcx + sx, bcy, 0.052),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))

    # 4 slightly outward-flared folding PVC yellow basin walls + tubular top cuff
    for sy in (-1, 1):
        objs.append(make_box(f"WallY_{sy}", (bw + 0.02, 0.058, bh), (bcx, bcy + sy * (hy - 0.02), bh * 0.5 + 0.02),
                             (-sy * 0.14, 0, 0), mat=MAT_EXT, tile="GRIT_BIN_YELLOW", bevel=0.0))
        objs.append(make_rod_between(f"RimY_{sy}",
                                     (bcx - hx, bcy + sy * (hy + 0.01), bh + 0.01),
                                     (bcx + hx, bcy + sy * (hy + 0.01), bh + 0.01),
                                     radius=0.026, segs=6, mat=MAT_EXT, tile="GRIT_BIN_YELLOW"))
    for sx in (-1, 1):
        objs.append(make_box(f"WallX_{sx}", (0.058, bd + 0.02, bh), (bcx + sx * (hx - 0.02), bcy, bh * 0.5 + 0.02),
                             (0, sx * 0.14, 0), mat=MAT_EXT, tile="GRIT_BIN_YELLOW", bevel=0.0))
        objs.append(make_rod_between(f"RimX_{sx}",
                                     (bcx + sx * (hx + 0.01), bcy - hy, bh + 0.01),
                                     (bcx + sx * (hx + 0.01), bcy + hy, bh + 0.01),
                                     radius=0.026, segs=6, mat=MAT_EXT, tile="GRIT_BIN_YELLOW"))

    # Exterior galvanized aluminum L-bracket collapsible frame struts around basin
    for sx in (-1, 1):
        for p_off in (-0.52, 0.0, 0.52):
            objs.append(make_rod_between(f"StrutX_{sx}_{p_off:.2f}",
                                         (bcx + sx * (hx + 0.11), bcy + p_off, 0.02),
                                         (bcx + sx * (hx + 0.01), bcy + p_off, bh),
                                         radius=0.015, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
            objs.append(make_box(f"FootX_{sx}_{p_off:.2f}", (0.14, 0.05, 0.022),
                                 (bcx + sx * (hx + 0.06), bcy + p_off, 0.011),
                                 mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
    for sy in (-1, 1):
        for p_off in (-0.50, 0.0, 0.50):
            objs.append(make_rod_between(f"StrutY_{sy}_{p_off:.2f}",
                                         (bcx + p_off, bcy + sy * (hy + 0.11), 0.02),
                                         (bcx + p_off, bcy + sy * (hy + 0.01), bh),
                                         radius=0.015, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
            objs.append(make_box(f"FootY_{sy}_{p_off:.2f}", (0.05, 0.14, 0.022),
                                 (bcx + p_off, bcy + sy * (hy + 0.06), 0.011),
                                 mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.0))
    # Drain valve spigot on front-left corner of basin
    objs.append(make_cyl("DrainPipe", 0.036, 0.16, 8, (bcx - 0.62, bcy - hy - 0.08, 0.08),
                         (math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_cyl("DrainCap", 0.044, 0.032, 8, (bcx - 0.62, bcy - hy - 0.16, 0.08),
                         (math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED"))

    # Right: Wheeled mobile fire/decon hose reel cart tucked neatly (~2.40m total width, H=1.15m)
    rx, ry = 0.78, -0.32
    ryaw = -0.38
    parent = bpy.data.objects.new("ReelRoot", None)
    bpy.context.collection.objects.link(parent)
    parent.location = Vector((rx, ry, 0.0))
    parent.rotation_euler = Euler((0, 0, ryaw), "XYZ")
    r_parts = []

    # 2 side wheels + axle + tubular A-frame & push handle bar (reaching z=1.14)
    for sx in (-1, 1):
        wx = sx * 0.28
        r_parts.append(make_cyl(f"RWheel_{sx}", 0.125, 0.052, 10, (wx, 0.04, 0.125), (0, math.pi * 0.5, 0),
                                mat=MAT_EXT, tile="CAST_IRON_DARK"))
        r_parts.append(make_cyl(f"RHub_{sx}", 0.055, 0.062, 8, (wx, 0.04, 0.125), (0, math.pi * 0.5, 0),
                                mat=MAT_EXT, tile="GALV_WEATHERED"))
        r_parts.append(make_tube_path(
            f"RFrame_{sx}",
            [(sx * 0.23, -0.22, 0.025), (sx * 0.23, 0.04, 0.125), (sx * 0.23, 0.04, 0.62), (sx * 0.23, 0.20, 1.13)],
            radius=0.018, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
        # Front rubber stand foot
        r_parts.append(make_cyl(f"RFoot_{sx}", 0.028, 0.04, 6, (sx * 0.23, -0.22, 0.02),
                                mat=MAT_EXT, tile="CAST_IRON_DARK"))
    r_parts.append(make_rod_between("RAxle", (-0.30, 0.04, 0.125), (0.30, 0.04, 0.125),
                                    radius=0.016, segs=5, mat=MAT_EXT, tile="CAST_IRON_DARK"))
    r_parts.append(make_rod_between("RHandle", (-0.23, 0.20, 1.13), (0.23, 0.20, 1.13),
                                    radius=0.020, segs=5, mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED"))
    r_parts.append(make_rod_between("RLowBar", (-0.23, -0.22, 0.04), (0.23, -0.22, 0.04),
                                    radius=0.016, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))

    # Twin flanged red hose reel discs + 4 thick wrapped hose coils
    for sx in (-1, 1):
        r_parts.append(make_cyl(f"ReelDisc_{sx}", 0.29, 0.028, 12, (sx * 0.16, 0.01, 0.56), (0, math.pi * 0.5, 0),
                                mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED"))
    r_parts.append(make_cyl("ReelCore", 0.16, 0.30, 10, (0.0, 0.01, 0.56), (0, math.pi * 0.5, 0),
                            mat=MAT_EXT, tile="CAST_IRON_DARK"))
    for i in range(4):
        hx_ = -0.105 + i * 0.070
        r_parts.append(make_torus_ring(f"WrapHose_{i}", 0.220, 0.036, 10, 5, (hx_, 0.01, 0.56), (0, math.pi * 0.5, 0),
                                       mat=MAT_EXT, tile="TARP_CANVAS_FADED" if (i % 2 == 0) else "HYDRANT_SIGNAL_RED"))
    # Side crank handle
    r_parts.append(make_rod_between("CrankArm", (0.18, 0.01, 0.56), (0.24, -0.16, 0.56),
                                    radius=0.012, segs=4, mat=MAT_EXT, tile="GALV_WEATHERED"))
    r_parts.append(make_cyl("CrankGrip", 0.018, 0.09, 6, (0.28, -0.16, 0.56), (0, math.pi * 0.5, 0),
                            mat=MAT_EXT, tile="CAST_IRON_DARK"))

    bpy.context.view_layer.update()
    mw = parent.matrix_world.copy()
    for p in r_parts:
        p.matrix_world = mw @ p.matrix_world
        objs.append(p)
    bpy.data.objects.remove(parent, do_unlink=True)

    # Trailing hose snaking from reel into basin edge + metallic spray lance resting on basin rim
    hose_pts = [
        (0.76, -0.50, 0.36), (0.64, -0.68, 0.04), (0.34, -0.78, 0.03),
        (0.06, -0.62, 0.04), (0.14, -0.34, 0.05), (0.38, -0.12, 0.38),
    ]
    objs.append(make_tube_path("GroundHose", hose_pts, radius=0.024, segs=6,
                               mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED"))
    # Spray lance wand & trigger resting diagonally on right basin corner rim
    objs.append(make_rod_between("LanceGrip", (0.38, -0.12, 0.38), (0.24, 0.04, 0.40),
                                 radius=0.022, segs=6, mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_rod_between("LanceWand", (0.24, 0.04, 0.40), (-0.06, 0.34, 0.42),
                                 radius=0.014, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_cyl("LanceNozzle", 0.026, 0.075, 8, (-0.09, 0.37, 0.42), (math.pi * 0.5, 0, -0.78),
                         mat=MAT_EXT, tile="FORKLIFT_AMBER"))

    return _ground_center_and_export(objs, out_dir, "Prop_S06_DekonBasinHose_V5")


# ---------------------------------------------------------------------------
# Registry & Look-Dev Sheet Configuration
# ---------------------------------------------------------------------------

ASSET_BUILDERS = {
    "Prop_S02_MarketStall_V5": build_s02_market_stall,
    "Prop_S02_CafeTableSet_V5": build_s02_cafe_table_set,
    "Prop_S02_HistoricBollardTrough_V5": build_s02_historic_bollard_trough,
    "Prop_S03_PipeRack_V5": build_s03_pipe_rack,
    "Prop_S03_PumpSkid_V5": build_s03_pump_skid,
    "Prop_S03_MaintScaffold_V5": build_s03_maint_scaffold,
    "Prop_S04_TriagePrivacyScreen_V5": build_s04_triage_privacy_screen,
    "Prop_S04_MedCartIvCluster_V5": build_s04_med_cart_iv_cluster,
    "Prop_S04_OxygenRack_V5": build_s04_oxygen_rack,
    "Prop_S05_TicketMachine_V5": build_s05_ticket_machine,
    "Prop_S05_PlatformBenchLuggage_V5": build_s05_platform_bench_luggage,
    "Prop_S05_SignalRelayBox_V5": build_s05_signal_relay_box,
    "Prop_S06_FlangePipeBundle_V5": build_s06_flange_pipe_bundle,
    "Prop_S06_DekonBasinHose_V5": build_s06_dekon_basin_hose,
}

LOOKDEV_SPECS = [
    ("Prop_S02_MarketStall_V5", "S02 MARKET STALL", 32, 18, 3.05),
    ("Prop_S02_CafeTableSet_V5", "S02 CAFE TABLE SET", 34, 22, 3.15),
    ("Prop_S02_HistoricBollardTrough_V5", "S02 BOLLARD TROUGH", 30, 22, 3.15),
    ("Prop_S03_PipeRack_V5", "S03 PIPE RACK", 36, 20, 2.95),
    ("Prop_S03_PumpSkid_V5", "S03 PUMP SKID", 34, 22, 3.10),
    ("Prop_S03_MaintScaffold_V5", "S03 MAINT SCAFFOLD", 36, 16, 3.30),
    ("Prop_S04_TriagePrivacyScreen_V5", "S04 TRIAGE SCREEN", 28, 16, 3.05),
    ("Prop_S04_MedCartIvCluster_V5", "S04 MED CART IV", 32, 18, 3.20),
    ("Prop_S04_OxygenRack_V5", "S04 OXYGEN RACK", 30, 18, 3.60),
    ("Prop_S05_TicketMachine_V5", "S05 TICKET MACHINE", 28, 14, 3.70),
    ("Prop_S05_PlatformBenchLuggage_V5", "S05 BENCH LUGGAGE", 32, 20, 3.05),
    ("Prop_S05_SignalRelayBox_V5", "S05 SIGNAL RELAY", 28, 18, 3.15),
    ("Prop_S06_FlangePipeBundle_V5", "S06 FLANGE BUNDLE", 36, 22, 2.95),
    ("Prop_S06_DekonBasinHose_V5", "S06 DEKON BASIN", 36, 28, 3.10),
]


def render_lookdev(out_dir, lookdev_out, samples=20):
    items = [
        {
            "fbx": os.path.join(out_dir, f"{name}.fbx"),
            "label": label,
            "yaw_deg": yaw,
            "pitch_deg": pitch,
            "dist_mul": dist,
        }
        for name, label, yaw, pitch, dist in LOOKDEV_SPECS
    ]
    os.makedirs(os.path.dirname(os.path.abspath(lookdev_out)), exist_ok=True)
    baker.render_lookdev_sheet_v5(items, lookdev_out, cols=4, cell_w=560, cell_h=380, samples=samples)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=DEFAULT_OUT)
    parser.add_argument("--all", action="store_true")
    parser.add_argument("--lookdev", action="store_true")
    parser.add_argument("--lookdev-out", default=os.path.join(REPO_ROOT, "Temp", "lookdev_04_sector_accents_v5.png"))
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
            raise ValueError(f"Unknown sector accent prop '{key}'.")
        stats.append(ASSET_BUILDERS[key](args.out))

    if stats:
        total_tris = sum(s["tris"] for s in stats)
        print(f"[V5 SECTOR] Exported {len(stats)}/{len(ASSET_BUILDERS)} sector accent props -> {args.out} (total tris={total_tris})")
        for s in stats:
            d = s["dims"]
            print(f"  - {s['name']}.fbx | {d[0]:.2f}x{d[1]:.2f}x{d[2]:.2f}m | {s['tris']} tris | {s['mats']} mats")

    if args.lookdev:
        render_lookdev(args.out, args.lookdev_out, samples=args.samples)


if __name__ == "__main__":
    main()
