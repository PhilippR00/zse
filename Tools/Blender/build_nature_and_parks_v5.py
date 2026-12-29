"""
ZSE Map-Pipeline v5 — Single-Owner Blender 5.0 Nature, Parks & Survivor Open-Space Prop Builder
==============================================================================================
Exports 12 authentic German suburban late-autumn meadow, park & survivor props to:
  Assets/_Project/Art/Models/Environment/V5/NatureParks/

  1. Prop_BoulderCluster_A_V5.fbx      (2.40 x 1.85 x 1.28 m — glacial granite erratic cluster w/ moss caps)
  2. Prop_BoulderCluster_B_V5.fbx      (2.85 x 1.65 x 0.98 m — wide layered slate outcrop ridge + companions)
  3. Prop_FallenLog_V5.fbx             (4.20 x 0.88 x 0.72 m — curved mossy fallen oak trunk w/ stubs & cuts)
  4. Prop_TreeStumpCluster_V5.fbx      (1.85 x 1.55 x 0.68 m — flared oak stump w/ annual rings + secondary stump)
  5. Prop_PlaygroundSwing_V5.fbx       (3.15 x 1.95 x 2.55 m — German red/blue A-frame swing, 1 seat swung)
  6. Prop_PlaygroundSandboxSeesaw_V5.fbx (3.40 x 2.35 x 0.88 m — timber sandbox w/ rippled sand + tilted seesaw)
  7. Prop_SoccerGoal_V5.fbx            (3.60 x 1.35 x 2.10 m — Bolzplatz steel goal + frayed torn net segments)
  8. Prop_ParkPavilion_V5.fbx          (3.60 x 3.60 x 3.05 m — 100% walkable 4-post shingle shelter + L-bench)
  9. Prop_ParkGrillBin_V5.fbx          (1.65 x 0.95 x 1.58 m — brick park grill w/ grate/ash + green litter bin)
 10. Prop_SurvivorWatchpost_V5.fbx     (2.45 x 1.45 x 1.18 m — curved L-sandbag wall + pallet + supply crate)
 11. Prop_FieldQuarantineSign_V5.fbx   (0.92 x 0.48 x 1.95 m — crooked twin-post yellow-black warning sign)
 12. Prop_CampfireRing_V5.fbx          (O 1.65 x 0.36 m      — 11-stone fire ring, charred logs, ash, seat log)

Coordinate Contract:
  - Pivot: exact (0, 0, 0) on ground center (min Z == 0.0).
  - Front: Blender -Y -> Unity +Z (axis_forward='-Z', axis_up='Y', bake_space_transform=True).
  - Blender 5.0: ALWAYS pass explicit profile=0.5 to bmesh.ops.bevel(...).
  - Outward Normals: ALWAYS run bmesh.ops.recalc_face_normals(bm, faces=bm.faces) before export.

Materials:
  - Primary: Mat_Props_Nature_V5 (NATURE_V5_TILES)
  - Secondary (metals, litter bin, pallet/tarp/hazard accents): Mat_Props_Dressing_Ext_V5 (EXT_V5_TILES)

Run via:
  blender --background --python Tools/Blender/build_nature_and_parks_v5.py -- --all --lookdev
"""

import argparse
import math
import os
import random
import sys
import bpy
import bmesh
from mathutils import Euler, Matrix, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import prop_v5_baker as baker

DEFAULT_OUT = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "V5", "NatureParks")
MAT_NATURE = baker.MAT_NATURE_V5
MAT_EXT = baker.MAT_EXT_V5
NAT_TILES = baker.NATURE_V5_TILES
EXT_TILES = baker.EXT_V5_TILES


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


def assign_mat(obj, name: str):
    m = get_mat(name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(m)
    else:
        obj.data.materials[0] = m


def _set_smooth(obj, smooth=False):
    for p in obj.data.polygons:
        p.use_smooth = smooth


def _apply_uv(obj, mat, tile, mode="box", scale=0.88, axis="Y", flip_x=False, rot_uv=False):
    assign_mat(obj, mat)
    tdict = NAT_TILES if mat == MAT_NATURE else EXT_TILES
    if mode == "face":
        baker.apply_face_fit_atlas_uv(obj, tdict, tile, axis=axis, flip_x=flip_x)
    else:
        baker.apply_box_atlas_uv(obj, tdict, tile, scale=scale)
    if rot_uv:
        u0, v0, u1, v1 = baker.tile_uv_rect(tdict, tile)
        du, dv = max(1e-5, u1 - u0), max(1e-5, v1 - v0)
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        uv = bm.loops.layers.uv.verify()
        for f in bm.faces:
            for loop in f.loops:
                pu, pv = loop[uv].uv
                su = (pu - u0) / du
                sv = (pv - v0) / dv
                loop[uv].uv = (u0 + sv * du, v0 + su * dv)
        bm.to_mesh(obj.data)
        bm.free()


def _map_bmesh_faces_cyl(bm, faces, tdict, tile, axis="X", length_repeat=1.0, pad=baker.UV_PAD):
    """Maps cylindrical/log bark faces so texture V runs along `axis` and U wraps around circumference."""
    u0, v0, u1, v1 = baker.tile_uv_rect(tdict, tile, pad=pad)
    du, dv = u1 - u0, v1 - v0
    uv = bm.loops.layers.uv.verify()
    verts = {v for f in faces for v in f.verts}
    if not verts:
        return
    if axis == "X":
        cs = [v.co.x for v in verts]
        cy = sum(v.co.y for v in verts) / len(verts)
        cz = sum(v.co.z for v in verts) / len(verts)
    elif axis == "Y":
        cs = [v.co.y for v in verts]
        cy = sum(v.co.x for v in verts) / len(verts)
        cz = sum(v.co.z for v in verts) / len(verts)
    else:
        cs = [v.co.z for v in verts]
        cy = sum(v.co.x for v in verts) / len(verts)
        cz = sum(v.co.y for v in verts) / len(verts)
    cmin, cmax = min(cs), max(cs)
    cspan = max(1e-4, cmax - cmin)

    for f in faces:
        angs = []
        for loop in f.loops:
            p = loop.vert.co
            if axis == "X":
                a = (math.atan2(p.z - cz, p.y - cy) + math.pi) / (2.0 * math.pi)
                t = (p.x - cmin) / cspan
            elif axis == "Y":
                a = (math.atan2(p.z - cz, p.x - cy) + math.pi) / (2.0 * math.pi)
                t = (p.y - cmin) / cspan
            else:
                a = (math.atan2(p.y - cz, p.x - cy) + math.pi) / (2.0 * math.pi)
                t = (p.z - cmin) / cspan
            angs.append((a, t))
        # Seam-safe unwrap inside tile: keep triangle wrap continuous
        a_vals = [a for a, _ in angs]
        if max(a_vals) - min(a_vals) > 0.55:
            angs = [(a + 1.0 if a < 0.5 else a, t) for a, t in angs]
        for loop, (a, t) in zip(f.loops, angs):
            su = max(0.0, min(1.0, a % 1.0 if max(a_vals) - min(a_vals) <= 0.55 else min(0.99, max(0.01, a * 0.5))))
            # Ping-pong V softly so repeat stays strictly inside tile without mip bleed
            tr = (t * length_repeat) % 2.0
            st = tr if tr <= 1.0 else (2.0 - tr)
            loop[uv].uv = (u0 + su * du, v0 + max(0.0, min(1.0, st)) * dv)


def _map_bmesh_faces_planar_fit(bm, faces, tdict, tile, axis="Z", pad=baker.UV_PAD):
    """Maps a specific face subset (e.g. stump cut cap) cleanly 0..1 into a tile rect."""
    u0, v0, u1, v1 = baker.tile_uv_rect(tdict, tile, pad=pad)
    du, dv = u1 - u0, v1 - v0
    uv = bm.loops.layers.uv.verify()
    verts = [v for f in faces for v in f.verts]
    if not verts:
        return
    xs = [v.co.x for v in verts]
    ys = [v.co.y for v in verts]
    zs = [v.co.z for v in verts]
    mnx, mxx = min(xs), max(xs)
    mny, mxy = min(ys), max(ys)
    mnz, mxz = min(zs), max(zs)
    sx, sy, sz = max(1e-4, mxx - mnx), max(1e-4, mxy - mny), max(1e-4, mxz - mnz)
    for f in faces:
        for loop in f.loops:
            p = loop.vert.co
            if axis == "Z":
                tx = (p.x - mnx) / sx
                ty = (p.y - mny) / sy
            elif axis == "X":
                tx = (p.y - mny) / sy
                ty = (p.z - mnz) / sz
            else:
                tx = (p.x - mnx) / sx
                ty = (p.z - mnz) / sz
            loop[uv].uv = (u0 + max(0.0, min(1.0, tx)) * du, v0 + max(0.0, min(1.0, ty)) * dv)


def _link_mesh(name, bm, mat, loc=(0, 0, 0), rot=(0, 0, 0), smooth=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    assign_mat(obj, mat)
    _set_smooth(obj, smooth)
    return obj


# ---------------------------------------------------------------------------
# Geometry Primitives
# ---------------------------------------------------------------------------

def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_NATURE, tile="TIMBER_PAVILION",
             bevel=0.008, segs=1, uv_scale=0.88, rot_uv=False, smooth=False):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        max_b = min(size) * 0.38
        bmesh.ops.bevel(
            bm, geom=list(bm.edges), offset=min(bevel, max_b),
            segments=segs, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
    obj = _link_mesh(name, bm, mat, loc=loc, rot=rot, smooth=smooth)
    _apply_uv(obj, mat, tile, scale=uv_scale, rot_uv=rot_uv)
    return obj


def make_face_plate(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_NATURE, tile="QUARANTINE_SIGN_RUST",
                    axis="Y", flip_x=False, bevel=0.002):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(
            bm, geom=list(bm.edges), offset=min(bevel, min(size) * 0.32),
            segments=1, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
    obj = _link_mesh(name, bm, mat, loc=loc, rot=rot, smooth=False)
    _apply_uv(obj, mat, tile, mode="face", axis=axis, flip_x=flip_x)
    return obj


def make_cyl(name, r1, depth, segs=10, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED",
             r2=None, uv_scale=0.88, smooth=True, cap_tris=False):
    if r2 is None:
        r2 = r1
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=cap_tris, segments=segs,
        radius1=r1, radius2=r2, depth=depth,
    )
    obj = _link_mesh(name, bm, mat, loc=loc, rot=rot, smooth=False)
    _apply_uv(obj, mat, tile, scale=uv_scale)
    if smooth:
        for p in obj.data.polygons:
            p.use_smooth = abs(p.normal.z) < 0.72
    return obj


def make_cyl_between(name, p0, p1, radius, segs=8, mat=MAT_EXT, tile="GALV_WEATHERED", r_end=None, smooth=True):
    v0 = Vector(p0)
    v1 = Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-4:
        return None
    mid = (v0 + v1) * 0.5
    q = Vector((0.0, 0.0, 1.0)).rotation_difference(diff.normalized())
    return make_cyl(
        name, radius, length, segs=segs, loc=mid, rot=q.to_euler("XYZ"),
        mat=mat, tile=tile, r2=r_end if r_end is not None else radius, smooth=smooth,
    )


def make_tube_path(name, points, radius=0.028, segs=8, mat=MAT_EXT, tile="GALV_WEATHERED", radii=None, smooth=True):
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
            t = (pts[i + 1] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized()
            t = t.normalized() if t.length > 1e-5 else (pts[i + 1] - pts[i]).normalized()
        if prev_n is None:
            ref = Vector((0, 0, 1)) if abs(t.z) < 0.85 else Vector((1, 0, 0))
            n_vec = t.cross(ref).normalized()
        else:
            n_vec = prev_n - t * prev_n.dot(t)
            n_vec = n_vec.normalized() if n_vec.length > 1e-5 else t.cross(Vector((1, 0, 0))).normalized()
        b_vec = t.cross(n_vec).normalized()
        prev_n = n_vec
        rr = radii[i] if radii is not None else radius
        ring = [
            bm.verts.new(p + (n_vec * math.cos(2.0 * math.pi * s / segs) + b_vec * math.sin(2.0 * math.pi * s / segs)) * rr)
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
    obj = _link_mesh(name, bm, mat, smooth=smooth)
    _apply_uv(obj, mat, tile, scale=0.88)
    return obj


def _make_faceted_rock(name, radii, loc=(0, 0, 0), rot=(0, 0, 0), subdiv=2, seed=1,
                       mat=MAT_NATURE, tile="BOULDER_GRANITE_MOSS", flat_bottom=0.68, plane_cuts=4,
                       squash_z=1.0, smooth=False, moss_cap=False, moss_thresh=0.50, moss_thick=0.045):
    """Builds a cleaved, organic angular granite/slate boulder (never a smooth sphere!)."""
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)

    # Deterministic random harmonic lobes + cleavage planes
    axes = []
    for _ in range(plane_cuts):
        v = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.35, 1.0))).normalized()
        cut_d = rng.uniform(0.62, 0.86)
        axes.append((v, cut_d))
    phases = [rng.uniform(0.0, math.pi * 2.0) for _ in range(5)]

    rx, ry, rz = radii
    for v in bm.verts:
        p = v.co.copy()
        d = p.normalized()
        # Subtle multi-frequency angular displacement
        disp = (
            1.0
            + 0.14 * math.sin(d.x * 3.1 + phases[0]) * math.cos(d.y * 2.7 + phases[1])
            + 0.10 * math.cos(d.z * 3.6 + phases[2]) * math.sin(d.x * 4.2 + phases[3])
            + 0.06 * math.sin((d.x + d.y + d.z) * 5.8 + phases[4])
        )
        p = d * disp
        # Cleavage plane flattening for authentic fractured rock faces
        for cn, cd in axes:
            proj = p.dot(cn)
            if proj > cd:
                p -= cn * (proj - cd) * 0.78
        # Ground embed flatten
        if p.z < -flat_bottom:
            p.z = -flat_bottom + (p.z + flat_bottom) * 0.12
        v.co = Vector((p.x * rx, p.y * ry, p.z * rz * squash_z))

    # Shift local min Z to 0 before placing
    min_z = min(v.co.z for v in bm.verts)
    for v in bm.verts:
        v.co.z -= min_z

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    rock_obj = _link_mesh(name, bm, mat, loc=loc, rot=rot, smooth=smooth)
    _apply_uv(rock_obj, mat, tile, scale=0.90)

    moss_obj = None
    if moss_cap:
        # Smooth organic moss cushion hugging the boulder's highest crest (no jagged face-subset teeth!)
        bm_src = bmesh.new()
        bm_src.from_mesh(rock_obj.data)
        bm_src.normal_update()
        top_verts = sorted(bm_src.verts, key=lambda v: v.co.z, reverse=True)[:max(6, len(bm_src.verts) // 7)]
        top_c = sum((v.co for v in top_verts), Vector((0, 0, 0))) / len(top_verts)
        avg_n = sum((v.normal for v in top_verts), Vector((0, 0, 0)))
        avg_n = avg_n.normalized() if avg_n.length > 1e-4 else Vector((0, 0, 1))
        bm_src.free()

        mbm = bmesh.new()
        bmesh.ops.create_icosphere(mbm, subdivisions=2, radius=1.0)
        q_align = Vector((0, 0, 1)).rotation_difference(avg_n)
        for v in mbm.verts:
            d = v.co.normalized()
            lobe = 1.0 + 0.14 * math.sin(d.x * 4.1 + seed) * math.cos(d.y * 3.7 - seed * 0.5)
            # Flattened pillow dome that merges seamlessly down into rock surface
            px = d.x * rx * 0.68 * lobe
            py = d.y * ry * 0.64 * lobe
            pz = d.z * (moss_thick * 1.45 if d.z >= 0 else moss_thick * 0.95)
            v.co = top_c + (q_align @ Vector((px, py, pz))) - avg_n * (moss_thick * 0.42)
        moss_obj = _link_mesh(name + "_Moss", mbm, MAT_NATURE, loc=loc, rot=rot, smooth=True)
        _apply_uv(moss_obj, MAT_NATURE, "MOSS_THICK_AUTUMN", scale=0.88)

    return rock_obj, moss_obj


def _make_organic_mound(name, radius_x, radius_y, height, segs_r=16, loc=(0, 0, 0), seed=1,
                        mat=MAT_NATURE, tile="SOIL_MULCH_DARK"):
    """Smooth wavy circular soil/ash mound seated flat on z=0 (no sharp triangular polygon skirt)."""
    rng = random.Random(seed)
    bm = bmesh.new()
    phase1 = rng.uniform(0.0, math.pi * 2.0)
    phase2 = rng.uniform(0.0, math.pi * 2.0)
    center_top = bm.verts.new((0.0, 0.0, height))
    center_bot = bm.verts.new((0.0, 0.0, 0.0))
    ring_mid = []
    ring_out = []
    for s in range(segs_r):
        ang = 2.0 * math.pi * s / segs_r
        wob = 1.0 + 0.10 * math.sin(ang * 3.0 + phase1) + 0.06 * math.cos(ang * 5.0 + phase2)
        ox = math.cos(ang) * radius_x * wob
        oy = math.sin(ang) * radius_y * wob
        ring_out.append(bm.verts.new((ox, oy, 0.0)))
        ring_mid.append(bm.verts.new((ox * 0.56, oy * 0.56, height * (0.64 + 0.14 * math.sin(ang * 4.0 + phase1)))))
    for s in range(segs_r):
        sn = (s + 1) % segs_r
        bm.faces.new((center_top, ring_mid[s], ring_mid[sn]))
        bm.faces.new((ring_mid[s], ring_out[s], ring_out[sn], ring_mid[sn]))
        bm.faces.new((center_bot, ring_out[sn], ring_out[s]))
    obj = _link_mesh(name, bm, mat, loc=loc, smooth=True)
    _apply_uv(obj, mat, tile, mode="face", axis="Z")
    return obj


def _make_thin_closed_sheet(name, grid_pts, thickness=0.008, mat=MAT_NATURE, tile="GOAL_NET_FRAYED",
                            uv_mode="fit", uv_pad=baker.UV_PAD):
    """Creates a watertight thick curved sheet from an MxN grid of Vectors (zero backface cull)."""
    rows = len(grid_pts)
    cols = len(grid_pts[0])
    bm = bmesh.new()
    top_v = [[None] * cols for _ in range(rows)]
    bot_v = [[None] * cols for _ in range(rows)]

    # Compute smoothed vertex normals via grid tangents
    for r in range(rows):
        for c in range(cols):
            p = grid_pts[r][c]
            pu = grid_pts[r][min(cols - 1, c + 1)] - grid_pts[r][max(0, c - 1)]
            pv = grid_pts[min(rows - 1, r + 1)][c] - grid_pts[max(0, r - 1)][c]
            n = pu.cross(pv)
            n = n.normalized() if n.length > 1e-5 else Vector((0, -1, 0))
            top_v[r][c] = bm.verts.new(p + n * (thickness * 0.5))
            bot_v[r][c] = bm.verts.new(p - n * (thickness * 0.5))

    uv = bm.loops.layers.uv.verify()
    tdict = NAT_TILES if mat == MAT_NATURE else EXT_TILES
    u0, v0, u1, v1 = baker.tile_uv_rect(tdict, tile, pad=uv_pad)
    du, dv = u1 - u0, v1 - v0

    def _set_uv(face, coords):
        for loop, (su, sv) in zip(face.loops, coords):
            loop[uv].uv = (u0 + su * du, v0 + sv * dv)

    for r in range(rows - 1):
        for c in range(cols - 1):
            c0, c1 = c / max(1, cols - 1), (c + 1) / max(1, cols - 1)
            r0, r1 = r / max(1, rows - 1), (r + 1) / max(1, rows - 1)
            ft = bm.faces.new((top_v[r][c], top_v[r][c + 1], top_v[r + 1][c + 1], top_v[r + 1][c]))
            _set_uv(ft, [(c0, r0), (c1, r0), (c1, r1), (c0, r1)])
            fb = bm.faces.new((bot_v[r][c], bot_v[r + 1][c], bot_v[r + 1][c + 1], bot_v[r][c + 1]))
            _set_uv(fb, [(c0, r0), (c0, r1), (c1, r1), (c1, r0)])

    # Perimeter rim faces to make sheet watertight
    for c in range(cols - 1):
        bm.faces.new((top_v[0][c], bot_v[0][c], bot_v[0][c + 1], top_v[0][c + 1]))
        bm.faces.new((top_v[rows - 1][c + 1], bot_v[rows - 1][c + 1], bot_v[rows - 1][c], top_v[rows - 1][c]))
    for r in range(rows - 1):
        bm.faces.new((top_v[r + 1][0], bot_v[r + 1][0], bot_v[r][0], top_v[r][0]))
        bm.faces.new((top_v[r][cols - 1], bot_v[r][cols - 1], bot_v[r + 1][cols - 1], top_v[r + 1][cols - 1]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = _link_mesh(name, bm, mat, smooth=True)
    return obj


# ---------------------------------------------------------------------------
# Export & Exact Bounds Finalizer
# ---------------------------------------------------------------------------

def _export_prop(objs, out_dir, name, target_dims=None, max_height=None, recenter_xy=True):
    """Joins parts, guarantees outward normals, optional soft uniform/per-axis bounds tuning, minZ==0, exports FBX."""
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

    # Guarantee outward normals across entire joined asset
    bm = bmesh.new()
    bm.from_mesh(active.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(active.data)
    bm.free()

    # Exact target bbox fit if requested (gentle correction keeps natural proportions intact)
    verts = active.data.vertices
    if verts:
        xs = [v.co.x for v in verts]
        ys = [v.co.y for v in verts]
        zs = [v.co.z for v in verts]
        cur_w = max(1e-4, max(xs) - min(xs))
        cur_d = max(1e-4, max(ys) - min(ys))
        cur_h = max(1e-4, max(zs) - min(zs))

        if target_dims is not None:
            tw, td, th = target_dims
            sx = tw / cur_w if tw is not None else 1.0
            sy = td / cur_d if td is not None else 1.0
            sz = th / cur_h if th is not None else 1.0
            for v in verts:
                v.co.x *= sx
                v.co.y *= sy
                v.co.z *= sz
            xs = [v.co.x for v in verts]
            ys = [v.co.y for v in verts]
            zs = [v.co.z for v in verts]

        if max_height is not None:
            cur_h2 = max(zs) - min(zs)
            if cur_h2 > max_height:
                sz = max_height / cur_h2
                for v in verts:
                    v.co.z *= sz
                zs = [v.co.z for v in verts]

        if recenter_xy:
            cx = (min(xs) + max(xs)) * 0.5
            cy = (min(ys) + max(ys)) * 0.5
            for v in verts:
                v.co.x -= cx
                v.co.y -= cy
        min_z = min(v.co.z for v in verts)
        for v in verts:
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
    min_z_out = min(v.co.z for v in active.data.vertices)
    max_z_out = max(v.co.z for v in active.data.vertices)
    tris = sum(max(0, len(p.vertices) - 2) for p in active.data.polygons)
    mats = [m.name for m in active.data.materials if m]
    print(
        f"[NATURE V5] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m "
        f"| minZ={min_z_out:.3f} maxZ={max_z_out:.3f} | tris={tris} | mats={mats}"
    )
    return tris


# ---------------------------------------------------------------------------
# 12 V5 Nature, Park & Survivor Open-Space Prop Builders
# ---------------------------------------------------------------------------

def build_boulder_cluster_a(out_dir):
    """1. Prop_BoulderCluster_A_V5 (2.40 x 1.85 x 1.28 m) — faceted glacial granite erratics + moss caps."""
    clear_scene()
    objs = []
    # Main hero boulder (hip/chest tactical cover)
    r, m = _make_faceted_rock(
        "GraniteHero", (0.78, 0.64, 0.78), loc=(-0.22, 0.08, 0.0), rot=(0.06, -0.10, 0.35),
        subdiv=3, seed=5101, tile="BOULDER_GRANITE_MOSS", flat_bottom=0.62, plane_cuts=5,
        moss_cap=True, moss_thresh=0.56, moss_thick=0.048,
    )
    objs += [r, m]
    # Secondary flanking shoulder boulder
    r, m = _make_faceted_rock(
        "GraniteFlank", (0.58, 0.48, 0.56), loc=(0.58, -0.20, 0.0), rot=(-0.08, 0.14, 1.25),
        subdiv=3, seed=5102, tile="BOULDER_GRANITE_MOSS", flat_bottom=0.64, plane_cuts=5,
        moss_cap=True, moss_thresh=0.58, moss_thick=0.040,
    )
    objs += [r, m]
    # Contrasting slate-lichen stone tucked rear-right
    r, m = _make_faceted_rock(
        "GraniteRear", (0.46, 0.40, 0.44), loc=(0.30, 0.44, 0.0), rot=(0.12, 0.08, 2.40),
        subdiv=2, seed=5103, tile="BOULDER_SLATE_LICHEN", flat_bottom=0.66, plane_cuts=4,
        moss_cap=False,
    )
    objs += [r, m]
    # Low front cover pebble boulder
    r, _ = _make_faceted_rock(
        "GraniteFront", (0.34, 0.28, 0.26), loc=(-0.72, -0.46, 0.0), rot=(0.04, -0.12, 0.85),
        subdiv=2, seed=5104, tile="BOULDER_GRANITE_MOSS", flat_bottom=0.70, plane_cuts=4,
    )
    objs.append(r)
    return _export_prop(objs, out_dir, "Prop_BoulderCluster_A_V5", target_dims=(2.40, 1.85, 1.28))


def build_boulder_cluster_b(out_dir):
    """2. Prop_BoulderCluster_B_V5 (2.85 x 1.65 x 0.98 m) — wide layered slate outcrop ridge + companions."""
    clear_scene()
    objs = []
    # 3 staggered tilted slate strata slabs forming a natural low ridge
    specs = [
        ("SlateCore", (0.98, 0.56, 0.58), (-0.18, 0.08, 0.0), (0.14, -0.18, 0.16), 5201, "BOULDER_SLATE_LICHEN", True),
        ("SlateWest", (0.68, 0.46, 0.44), (-0.86, -0.14, 0.0), (0.10, -0.22, -0.24), 5202, "BOULDER_SLATE_LICHEN", True),
        ("SlateEast", (0.72, 0.48, 0.42), (0.66, 0.12, 0.0), (-0.08, -0.16, 0.28), 5203, "BOULDER_GRANITE_MOSS", False),
    ]
    for nm, rads, loc, rot, sd, tile, mc in specs:
        r, m = _make_faceted_rock(
            nm, rads, loc=loc, rot=rot, subdiv=3, seed=sd, tile=tile,
            flat_bottom=0.66, plane_cuts=5, squash_z=0.92, moss_cap=mc, moss_thresh=0.60, moss_thick=0.040,
        )
        objs += [r, m]
    # 2 angular companion stones
    for nm, rads, loc, rot, sd, tile in [
        ("CompA", (0.34, 0.28, 0.24), (1.06, -0.34, 0.0), (0.12, 0.08, 1.4), 5204, "BOULDER_SLATE_LICHEN"),
        ("CompB", (0.28, 0.24, 0.19), (-0.34, -0.56, 0.0), (-0.06, 0.10, 0.7), 5205, "BOULDER_GRANITE_MOSS"),
    ]:
        r, _ = _make_faceted_rock(nm, rads, loc=loc, rot=rot, subdiv=2, seed=sd, tile=tile, flat_bottom=0.70, plane_cuts=4)
        objs.append(r)
    return _export_prop(objs, out_dir, "Prop_BoulderCluster_B_V5", target_dims=(2.85, 1.65, 0.98))


def _make_curved_log_mesh(name, length=4.0, r_butt=0.33, r_tip=0.22, segs_r=12, segs_l=12, seed=5301,
                          sawn_start=False, sawn_end=True, bend_y=0.14, bump_amp=0.025):
    """Builds a bark-covered tapered fallen oak trunk along X with heartwood end caps mapped cleanly."""
    rng = random.Random(seed)
    bm = bmesh.new()
    rings = []
    half = length * 0.5
    for i in range(segs_l + 1):
        t = i / segs_l
        x = -half + t * length
        # Gentle organic bow + slight middle sag
        cy = math.sin(t * math.pi * 1.15 - 0.15) * bend_y
        cz = 0.018 * math.sin(t * math.pi * 2.0)
        # Butt flare near x = -half
        flare = 1.0 + 0.26 * math.exp(-t * 8.5)
        rad = (r_butt * (1.0 - t) + r_tip * t) * flare
        ring = []
        for s in range(segs_r):
            ang = 2.0 * math.pi * s / segs_r
            flute = 1.0 + (0.09 if t < 0.22 else 0.03) * math.cos(ang * 5.0 + seed)
            noise = bump_amp * math.sin(ang * 3.0 + t * 7.2 + seed * 0.3)
            # Jagged splintered break on non-sawn start
            dx_j = 0.0
            if i == 0 and not sawn_start:
                dx_j = rng.uniform(-0.14, 0.10)
            elif i == segs_l and not sawn_end:
                dx_j = rng.uniform(-0.10, 0.14)
            rr = rad * flute + noise
            py = cy + math.cos(ang) * rr
            pz = cz + math.sin(ang) * rr
            ring.append(bm.verts.new((x + dx_j, py, pz)))
        rings.append(ring)

    bark_faces = []
    for i in range(segs_l):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(segs_r):
            sn = (s + 1) % segs_r
            bark_faces.append(bm.faces.new((r0[s], r0[sn], r1[sn], r1[s])))

    cap_start = bm.faces.new(list(reversed(rings[0])))
    cap_end = bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    # Seat lowest vertex at local z = 0
    min_z = min(v.co.z for v in bm.verts)
    for v in bm.verts:
        v.co.z -= min_z

    _map_bmesh_faces_cyl(bm, bark_faces, NAT_TILES, "BARK_FALLEN_OAK", axis="X", length_repeat=2.0)
    _map_bmesh_faces_planar_fit(bm, [cap_start], NAT_TILES, "WOOD_HEART_CUT", axis="X")
    _map_bmesh_faces_planar_fit(bm, [cap_end], NAT_TILES, "WOOD_HEART_CUT", axis="X")

    obj = _link_mesh(name, bm, MAT_NATURE, smooth=False)
    for p in obj.data.polygons:
        p.use_smooth = abs(p.normal.x) < 0.72
    return obj


def build_fallen_log(out_dir):
    """3. Prop_FallenLog_V5 (4.20 x 0.88 x 0.72 m) — curved mossy fallen oak trunk + branch stubs."""
    clear_scene()
    objs = []
    trunk = _make_curved_log_mesh(
        "OakTrunk", length=4.10, r_butt=0.31, r_tip=0.20, segs_r=12, segs_l=12,
        seed=5301, sawn_start=False, sawn_end=True, bend_y=0.12, bump_amp=0.022,
    )
    objs.append(trunk)

    # 3 organic broken branch stubs emerging from trunk sides/upper shoulder
    stubs = [
        ("Stub1", (-1.05, 0.14, 0.42), (-0.72, 0.48, 0.74), 0.118, 0.072),
        ("Stub2", (0.24, -0.14, 0.34), (0.68, -0.46, 0.62), 0.098, 0.056),
        ("Stub3", (1.20, 0.08, 0.34), (1.50, 0.34, 0.64), 0.082, 0.046),
    ]
    for nm, p0, p1, r0, r1 in stubs:
        st = make_cyl_between(nm, p0, p1, r0, segs=8, mat=MAT_NATURE, tile="BARK_FALLEN_OAK", r_end=r1, smooth=True)
        objs.append(st)
        # Small cut heartwood tip cap disk on stub end
        cap_dir = (Vector(p1) - Vector(p0)).normalized()
        q = Vector((0, 0, 1)).rotation_difference(cap_dir)
        cap = make_cyl(nm + "_Cut", r1 * 0.94, 0.014, segs=8, loc=p1, rot=q.to_euler("XYZ"),
                       mat=MAT_NATURE, tile="WOOD_HEART_CUT", smooth=False)
        _apply_uv(cap, MAT_NATURE, "WOOD_HEART_CUT", mode="face", axis="Z")
        objs.append(cap)

    # 3 lush smooth moss ridge cushions clearly draping the upper dorsal crest
    for idx, (mx, my, mz, sx, sy, sz, yaw) in enumerate([
        (-1.12, 0.04, 0.61, 1.02, 0.42, 0.13, 0.06),
        (-0.04, 0.10, 0.56, 1.18, 0.38, 0.12, -0.05),
        (1.06, 0.03, 0.48, 0.88, 0.32, 0.11, 0.10),
    ]):
        m_obj, _ = _make_faceted_rock(
            f"LogMoss_{idx}", (sx * 0.52, sy * 0.52, sz * 0.72), loc=(mx, my, mz - sz * 0.35),
            rot=(0.04, 0.03, yaw), subdiv=2, seed=5320 + idx, tile="MOSS_THICK_AUTUMN",
            flat_bottom=0.55, plane_cuts=2, smooth=True,
        )
        objs.append(m_obj)

    # Grounded crooked deadwood branch beside trunk
    objs.append(make_tube_path(
        "SideBranch",
        [(-0.62, -0.34, 0.05), (-0.12, -0.44, 0.065), (0.48, -0.39, 0.035)],
        radius=0.044, radii=[0.052, 0.040, 0.024], segs=7, mat=MAT_NATURE, tile="BARK_FALLEN_OAK",
    ))
    return _export_prop(objs, out_dir, "Prop_FallenLog_V5", target_dims=(4.20, 0.88, 0.72))


def _make_flared_stump(name, height=0.66, r_top=0.29, r_base=0.52, buttresses=6, segs_r=14,
                       segs_z=5, seed=5401, tilt=(0.0, 0.0)):
    """Builds a realistic sawn tree stump with sinusoidal flared buttress roots + WOOD_HEART_CUT top."""
    rng = random.Random(seed)
    bm = bmesh.new()
    rings = []
    phase = rng.uniform(0.0, math.pi * 2.0)
    for j in range(segs_z + 1):
        tv = j / segs_z
        z = tv * height
        flare_fac = math.pow(1.0 - tv, 2.15)
        ring = []
        for s in range(segs_r):
            ang = 2.0 * math.pi * s / segs_r
            root_lobe = max(0.0, math.cos(ang * buttresses + phase + 0.22 * math.sin(ang * 2.0))) ** 1.4
            rr = r_top + (r_base - r_top) * flare_fac * (0.45 + 0.95 * root_lobe)
            # Subtle organic wobble
            rr *= 1.0 + 0.05 * math.sin(ang * 3.0 + tv * 2.5 + seed)
            dz_top = 0.0
            if j == segs_z:
                # Slight angled chainsaw cut plane
                dz_top = math.cos(ang) * r_top * tilt[0] + math.sin(ang) * r_top * tilt[1]
            ring.append(bm.verts.new((math.cos(ang) * rr, math.sin(ang) * rr, max(0.0, z + dz_top))))
        rings.append(ring)

    bark_faces = []
    for j in range(segs_z):
        r0, r1 = rings[j], rings[j + 1]
        for s in range(segs_r):
            sn = (s + 1) % segs_r
            bark_faces.append(bm.faces.new((r0[s], r0[sn], r1[sn], r1[s])))
    bot_cap = bm.faces.new(list(reversed(rings[0])))
    top_cap = bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    _map_bmesh_faces_cyl(bm, bark_faces, NAT_TILES, "BARK_FALLEN_OAK", axis="Z", length_repeat=1.0)
    _map_bmesh_faces_planar_fit(bm, [top_cap], NAT_TILES, "WOOD_HEART_CUT", axis="Z")
    _map_bmesh_faces_planar_fit(bm, [bot_cap], NAT_TILES, "SOIL_MULCH_DARK", axis="Z")

    obj = _link_mesh(name, bm, MAT_NATURE, smooth=False)
    for p in obj.data.polygons:
        p.use_smooth = abs(p.normal.z) < 0.72
    return obj


def build_tree_stump_cluster(out_dir):
    """4. Prop_TreeStumpCluster_V5 (1.85 x 1.55 x 0.68 m) — hero stump w/ annual rings + secondary + deadwood."""
    clear_scene()
    objs = []
    # Smooth circular organic mulch/soil mound underneath (no jagged low-poly diamond!)
    mound = _make_organic_mound(
        "MulchBase", radius_x=0.84, radius_y=0.72, height=0.075, segs_r=16,
        loc=(0.02, 0.0, 0.0), seed=5400, mat=MAT_NATURE, tile="SOIL_MULCH_DARK",
    )
    objs.append(mound)

    hero = _make_flared_stump("HeroStump", height=0.66, r_top=0.30, r_base=0.58, buttresses=6,
                              segs_r=18, segs_z=5, seed=5401, tilt=(0.12, -0.06))
    hero.location = Vector((-0.24, 0.08, 0.0))
    objs.append(hero)

    sub = _make_flared_stump("SmallStump", height=0.35, r_top=0.16, r_base=0.28, buttresses=4,
                             segs_r=12, segs_z=4, seed=5402, tilt=(-0.08, 0.14))
    sub.location = Vector((0.46, -0.34, 0.0))
    objs.append(sub)

    # 2 snapped deadwood branches resting beside the roots
    objs.append(make_cyl_between(
        "DeadwoodA", (-0.78, -0.52, 0.045), (0.10, -0.58, 0.065),
        0.052, segs=8, mat=MAT_NATURE, tile="BARK_FALLEN_OAK", r_end=0.028, smooth=True,
    ))
    objs.append(make_cyl_between(
        "DeadwoodB", (0.16, 0.42, 0.04), (0.86, 0.12, 0.095),
        0.044, segs=8, mat=MAT_NATURE, tile="BARK_FALLEN_OAK", r_end=0.024, smooth=True,
    ))

    # 3 smooth moss cushion tufts tucked into root valleys
    for idx, (mx, my, sx, sy, sz) in enumerate([
        (-0.56, 0.34, 0.38, 0.32, 0.13),
        (0.16, 0.28, 0.32, 0.26, 0.11),
        (0.28, -0.14, 0.28, 0.24, 0.10),
    ]):
        mo, _ = _make_faceted_rock(
            f"RootMoss_{idx}", (sx * 0.54, sy * 0.54, sz * 0.68), loc=(mx, my, 0.02),
            rot=(0.04, 0.0, idx * 1.1), subdiv=2, seed=5410 + idx, tile="MOSS_THICK_AUTUMN",
            flat_bottom=0.60, plane_cuts=2, smooth=True,
        )
        objs.append(mo)

    return _export_prop(objs, out_dir, "Prop_TreeStumpCluster_V5", target_dims=(1.85, 1.55, 0.68))


def build_playground_swing(out_dir):
    """5. Prop_PlaygroundSwing_V5 (3.15 x 1.95 x 2.55 m) — German A-frame swing set, 1 seat gently swung."""
    clear_scene()
    objs = []
    half_x = 1.44
    spread_y = 0.88
    top_z = 2.48
    leg_r = 0.044

    # Left & Right A-frames + base anchor plates + cross tie bars
    for side_idx, sx in enumerate((-half_x, half_x)):
        apex = (sx, 0.0, top_z)
        foot_f = (sx, -spread_y, 0.02)
        foot_b = (sx, spread_y, 0.02)
        objs.append(make_cyl_between(f"LegF_{side_idx}", foot_f, apex, leg_r, segs=10, mat=MAT_NATURE, tile="PLAYGROUND_RED"))
        objs.append(make_cyl_between(f"LegB_{side_idx}", foot_b, apex, leg_r, segs=10, mat=MAT_NATURE, tile="PLAYGROUND_RED"))
        # Side horizontal tie bar
        objs.append(make_cyl_between(f"Tie_{side_idx}", (sx, -0.58, 0.88), (sx, 0.58, 0.88), 0.028, segs=8,
                                     mat=MAT_NATURE, tile="PLAYGROUND_BLUE"))
        # Base steel anchor flanges
        for fy in (-spread_y, spread_y):
            objs.append(make_box(f"Anchor_{side_idx}_{fy:.1f}", (0.16, 0.16, 0.028), (sx, fy, 0.014),
                                 mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.005))
        # Blue top sleeve gusset junction
        objs.append(make_box(f"ApexBracket_{side_idx}", (0.18, 0.24, 0.16), (sx, 0.0, top_z),
                             mat=MAT_NATURE, tile="PLAYGROUND_BLUE", bevel=0.018))

    # Top galvanized crossbar overhanging slightly
    objs.append(make_cyl_between("Crossbar", (-half_x - 0.14, 0.0, top_z), (half_x + 0.14, 0.0, top_z),
                                 0.052, segs=12, mat=MAT_EXT, tile="GALV_WEATHERED"))
    for ex in (-half_x - 0.15, half_x + 0.15):
        objs.append(make_cyl(f"EndCap_{ex:.1f}", 0.058, 0.04, segs=10, loc=(ex, 0.0, top_z),
                             rot=(0, math.pi * 0.5, 0), mat=MAT_NATURE, tile="PLAYGROUND_BLUE"))

    # 2 Swings: left hanging straight, right gently swung forward toward -Y (~30 deg)
    swing_specs = [
        ("SwingL", -0.54, 0.0),
        ("SwingR", 0.54, math.radians(-30.0)),
    ]
    chain_len = 1.90
    seat_half_w = 0.23
    for nm, cx, swing_ang in swing_specs:
        pivot = Vector((cx, 0.0, top_z))
        rot_x = Matrix.Rotation(swing_ang, 3, "X")
        for side_s in (-1, 1):
            hx = cx + side_s * seat_half_w
            # Bearing collar on crossbar
            objs.append(make_cyl(f"{nm}_Clamp_{side_s}", 0.068, 0.055, segs=10, loc=(hx, 0.0, top_z),
                                 rot=(0, math.pi * 0.5, 0), mat=MAT_EXT, tile="CAST_IRON_DARK"))
            # Segmented chain built as alternating narrow/wide rod links along swing vector
            p_top = Vector((hx, 0.0, top_z - 0.05))
            dir_dn = rot_x @ Vector((0.0, 0.0, -1.0))
            p_bot = p_top + dir_dn * chain_len
            n_links = 8
            for li in range(n_links):
                t0 = li / n_links
                t1 = (li + 0.90) / n_links
                pa = p_top.lerp(p_bot, t0)
                pb = p_top.lerp(p_bot, t1)
                objs.append(make_cyl_between(
                    f"{nm}_Lk_{side_s}_{li}", pa, pb, 0.012 if li % 2 == 0 else 0.009,
                    segs=5, mat=MAT_EXT, tile="GALV_WEATHERED",
                ))
            # Seat side U-bracket
            b_pos = p_bot + (rot_x @ Vector((0.0, 0.0, -0.025)))
            objs.append(make_box(f"{nm}_Brk_{side_s}", (0.024, 0.065, 0.065), b_pos,
                                 rot=(swing_ang, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.004))

        # Gently curved thick rubber belt seat
        seat_c = pivot + (rot_x @ Vector((0.0, 0.0, -(chain_len + 0.075))))
        objs.append(make_box(f"{nm}_Seat", (seat_half_w * 2.0 + 0.04, 0.19, 0.032), seat_c,
                             rot=(swing_ang, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.012, segs=2))

    return _export_prop(objs, out_dir, "Prop_PlaygroundSwing_V5", target_dims=(3.15, 1.95, 2.55))


def build_playground_sandbox_seesaw(out_dir):
    """6. Prop_PlaygroundSandboxSeesaw_V5 (3.40 x 2.35 x 0.88 m) — timber sandbox + rippled sand + seesaw."""
    clear_scene()
    objs = []

    # ---- Sandbox (left side, centered around X=-0.72, Y=0.18) ----
    sb_cx, sb_cy = -0.72, 0.18
    sb_w, sb_d, sb_h = 1.82, 1.76, 0.34
    wt = 0.09
    # 4 perimeter timber wall beams (stacked two-tier feel)
    for tier, tz in enumerate((0.085, 0.245)):
        th = 0.155
        objs.append(make_box(f"SB_F_{tier}", (sb_w, wt, th), (sb_cx, sb_cy - sb_d * 0.5 + wt * 0.5, tz),
                             mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.010))
        objs.append(make_box(f"SB_B_{tier}", (sb_w, wt, th), (sb_cx, sb_cy + sb_d * 0.5 - wt * 0.5, tz),
                             mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.010))
        objs.append(make_box(f"SB_L_{tier}", (wt, sb_d - 2 * wt, th), (sb_cx - sb_w * 0.5 + wt * 0.5, sb_cy, tz),
                             mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.010, rot_uv=True))
        objs.append(make_box(f"SB_R_{tier}", (wt, sb_d - 2 * wt, th), (sb_cx + sb_w * 0.5 - wt * 0.5, sb_cy, tz),
                             mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.010, rot_uv=True))

    # Corner posts + wide flat sitting rim planks
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(make_box(
                f"SB_Post_{sx}_{sy}", (0.12, 0.12, 0.34),
                (sb_cx + sx * (sb_w * 0.5 - 0.05), sb_cy + sy * (sb_d * 0.5 - 0.05), 0.17),
                mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.010,
            ))
    rim_w = 0.21
    objs.append(make_box("SB_RimF", (sb_w + 0.08, rim_w, 0.042), (sb_cx, sb_cy - sb_d * 0.5 + 0.04, sb_h),
                         mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.008))
    objs.append(make_box("SB_RimB", (sb_w + 0.08, rim_w, 0.042), (sb_cx, sb_cy + sb_d * 0.5 - 0.04, sb_h),
                         mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.008))
    objs.append(make_box("SB_RimL", (rim_w, sb_d - 0.26, 0.042), (sb_cx - sb_w * 0.5 + 0.04, sb_cy, sb_h),
                         mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.008, rot_uv=True))
    objs.append(make_box("SB_RimR", (rim_w, sb_d - 0.26, 0.042), (sb_cx + sb_w * 0.5 - 0.04, sb_cy, sb_h),
                         mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.008, rot_uv=True))

    # Rippled damp sand bed inside sandbox
    bm_s = bmesh.new()
    nx, ny = 8, 8
    in_w, in_d = sb_w - 2 * wt + 0.02, sb_d - 2 * wt + 0.02
    s_grid = []
    for j in range(ny + 1):
        tv = j / ny
        row = []
        for i in range(nx + 1):
            tu = i / nx
            px = sb_cx + (tu - 0.5) * in_w
            py = sb_cy + (tv - 0.5) * in_d
            edge_fade = math.sin(tu * math.pi) * math.sin(tv * math.pi)
            mound = 0.075 * math.exp(-((tu - 0.34) ** 2 + (tv - 0.62) ** 2) * 16.0)
            hollow = -0.045 * math.exp(-((tu - 0.68) ** 2 + (tv - 0.35) ** 2) * 18.0)
            ripple = 0.016 * math.sin(tu * math.pi * 4.0 + tv * 2.2) * edge_fade
            pz = 0.20 + mound + hollow + ripple
            row.append(bm_s.verts.new((px, py, pz)))
        s_grid.append(row)
    uv_s = bm_s.loops.layers.uv.verify()
    u0, v0, u1, v1 = baker.tile_uv_rect(NAT_TILES, "SANDBOX_SAND_DAMP")
    for j in range(ny):
        for i in range(nx):
            f = bm_s.faces.new((s_grid[j][i], s_grid[j][i + 1], s_grid[j + 1][i + 1], s_grid[j + 1][i]))
            f.smooth = True
            for lp, (su, sv) in zip(f.loops, [
                (i / nx, j / ny), ((i + 1) / nx, j / ny), ((i + 1) / nx, (j + 1) / ny), (i / nx, (j + 1) / ny),
            ]):
                lp[uv_s].uv = (u0 + su * (u1 - u0), v0 + sv * (v1 - v0))
    sand = _link_mesh("SandboxSand", bm_s, MAT_NATURE, smooth=True)
    objs.append(sand)

    # Discarded toy bucket & small spade half-buried in sand
    objs.append(make_cyl("ToyBucket", 0.075, 0.14, segs=10, loc=(sb_cx - 0.24, sb_cy + 0.16, 0.29),
                         rot=(0.32, 0.22, 0.6), mat=MAT_NATURE, tile="PLAYGROUND_RED", r2=0.095))
    objs.append(make_box("ToySpade", (0.04, 0.24, 0.016), (sb_cx + 0.20, sb_cy - 0.18, 0.24),
                         rot=(0.12, -0.06, -0.75), mat=MAT_NATURE, tile="PLAYGROUND_BLUE", bevel=0.004))

    # ---- Seesaw (right side, centered X=+1.06, angled across sightline so profile pops) ----
    ss_cx, ss_cy = 1.04, -0.05
    pivot_z = 0.44
    tilt_rad = math.radians(14.5)
    ss_yaw = math.radians(-36.0)

    # Steel anchor base plate + twin vertical ear brackets + pivot axle
    objs.append(make_box("SS_Base", (0.34, 0.34, 0.03), (ss_cx, ss_cy, 0.015), rot=(0, 0, ss_yaw),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.006))
    for side in (-0.09, 0.09):
        off = Matrix.Rotation(ss_yaw, 3, "Z") @ Vector((side, 0.0, 0.0))
        objs.append(make_box(f"SS_Stand_{side:.2f}", (0.055, 0.10, pivot_z), (ss_cx + off.x, ss_cy + off.y, pivot_z * 0.5),
                             rot=(0, 0, ss_yaw), mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.008))
    ax_rot = Euler((0, math.pi * 0.5, ss_yaw), "XYZ")
    objs.append(make_cyl("SS_Axle", 0.028, 0.27, segs=10, loc=(ss_cx, ss_cy, pivot_z), rot=ax_rot,
                         mat=MAT_EXT, tile="CAST_IRON_DARK"))

    # Under-seat rubber bumper stop on low end (-Y)
    bumper_off = Matrix.Rotation(ss_yaw, 3, "Z") @ Vector((0.0, -0.82, 0.08))
    objs.append(make_cyl("SS_Bumper", 0.13, 0.16, segs=10, loc=(ss_cx + bumper_off.x, ss_cy + bumper_off.y, 0.08),
                         mat=MAT_EXT, tile="CAST_IRON_DARK"))

    # Tilted beam + seats + grab handles transformed around pivot
    p_rot = Matrix.Rotation(ss_yaw, 3, "Z") @ Matrix.Rotation(tilt_rad, 3, "X")
    piv = Vector((ss_cx, ss_cy, pivot_z))

    def _ss_place(part, local_pos, local_rot=(0, 0, 0)):
        wp = piv + p_rot @ Vector(local_pos)
        part.location = wp
        part.rotation_euler = (p_rot @ Euler(local_rot, "XYZ").to_matrix()).to_euler("XYZ")
        return part

    objs.append(_ss_place(make_box("SS_Beam", (0.14, 2.08, 0.095), mat=MAT_NATURE, tile="PLAYGROUND_RED", bevel=0.012),
                          (0, 0, 0.02)))
    for end_s in (-1, 1):
        objs.append(_ss_place(make_box(f"SS_Seat_{end_s}", (0.24, 0.28, 0.036), mat=MAT_NATURE, tile="PLAYGROUND_BLUE", bevel=0.010),
                              (0, end_s * 0.86, 0.082)))
        # Inverted U grab handle
        hy = end_s * 0.60
        for hx in (-0.075, 0.075):
            objs.append(_ss_place(make_cyl(f"SS_HandL_{end_s}_{hx:.2f}", 0.016, 0.22, segs=7,
                                           mat=MAT_EXT, tile="GALV_WEATHERED"), (hx, hy, 0.17)))
        objs.append(_ss_place(make_cyl(f"SS_HandTop_{end_s}", 0.016, 0.19, segs=7,
                                       mat=MAT_EXT, tile="GALV_WEATHERED"), (0.0, hy, 0.28), (0, math.pi * 0.5, 0)))

    return _export_prop(objs, out_dir, "Prop_PlaygroundSandboxSeesaw_V5", target_dims=(3.40, 2.35, 0.88))


def build_soccer_goal(out_dir):
    """7. Prop_SoccerGoal_V5 (3.60 x 1.35 x 2.10 m) — Bolzplatz steel goal + frayed torn sagging net."""
    clear_scene()
    objs = []
    hw = 1.76
    front_y = -0.64
    rear_y = 0.64
    top_z = 2.06
    post_r = 0.044
    rear_r = 0.030

    # Front posts & crossbar (GALV_WEATHERED)
    for sx in (-1, 1):
        objs.append(make_cyl_between(f"Post_{sx}", (sx * hw, front_y, 0.01), (sx * hw, front_y, top_z),
                                     post_r, segs=10, mat=MAT_EXT, tile="GALV_WEATHERED"))
        objs.append(make_box(f"PostFoot_{sx}", (0.14, 0.14, 0.03), (sx * hw, front_y, 0.015),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.005))
    objs.append(make_cyl_between("Crossbar", (-hw, front_y, top_z), (hw, front_y, top_z),
                                 post_r, segs=10, mat=MAT_EXT, tile="GALV_WEATHERED"))

    # Upper short depth bars + angled curved stanchions + rear ground U-bar
    mid_top_y = -0.06
    for sx in (-1, 1):
        pts = [
            (sx * hw, front_y, top_z),
            (sx * hw, mid_top_y, top_z - 0.02),
            (sx * hw, rear_y - 0.18, top_z * 0.54),
            (sx * hw, rear_y, 0.045),
        ]
        objs.append(make_tube_path(f"SideArc_{sx}", pts, radius=rear_r, segs=8, mat=MAT_EXT, tile="GALV_WEATHERED"))
        # Side ground rail + mid strut
        objs.append(make_cyl_between(f"SideGnd_{sx}", (sx * hw, front_y, 0.038), (sx * hw, rear_y, 0.038),
                                     rear_r, segs=8, mat=MAT_EXT, tile="GALV_WEATHERED"))
        objs.append(make_box(f"ElbowBrk_{sx}", (0.11, 0.11, 0.11), (sx * hw, front_y, top_z),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.010))
    objs.append(make_cyl_between("RearGnd", (-hw, rear_y, 0.038), (hw, rear_y, 0.038),
                                 rear_r, segs=8, mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_cyl_between("RearTopTie", (-hw, mid_top_y, top_z - 0.02), (hw, mid_top_y, top_z - 0.02),
                                 0.022, segs=8, mat=MAT_EXT, tile="GALV_WEATHERED"))

    # Frayed / torn sagging net segments (open center so players see right through!)
    # Segment A: upper-left torn triangular wedge hanging diagonally from crossbar & left arc
    rows_a, cols_a = 5, 6
    grid_a = []
    for r in range(rows_a):
        tr = r / (rows_a - 1)
        row = []
        for c in range(cols_a):
            tc = c / (cols_a - 1)
            x = -hw + 0.03 + tc * 1.65
            # Top attaches across crossbar; bottom rips upward diagonally toward middle
            z_top = top_z - 0.03
            z_bot = 0.62 + 1.05 * tc + 0.14 * math.sin(tc * 9.0)
            z = z_bot + tr * (z_top - z_bot)
            sag = 0.14 * (1.0 - tr) * math.sin(tc * math.pi)
            y = mid_top_y + (1.0 - tr) * (0.48 - 0.25 * tc) + sag * 0.6
            row.append(Vector((x, y, z)))
        grid_a.append(row)
    objs.append(_make_thin_closed_sheet("NetTornLeft", grid_a, thickness=0.012, mat=MAT_NATURE, tile="GOAL_NET_FRAYED"))

    # Segment B: right side panel partially intact, ripped at front lower corner
    rows_b, cols_b = 5, 5
    grid_b = []
    for r in range(rows_b):
        tr = r / (rows_b - 1)
        row = []
        for c in range(cols_b):
            tc = c / (cols_b - 1)
            y = front_y + 0.06 + tc * (rear_y - front_y - 0.10)
            z_hi = top_z - 0.05 if y <= mid_top_y else (top_z - 0.05) * (1.0 - 0.85 * ((y - mid_top_y) / (rear_y - mid_top_y)))
            z_lo = 0.08 + 0.82 * (1.0 - tc) + 0.09 * math.sin(tc * 7.5)
            z = min(z_hi, z_lo + tr * max(0.08, z_hi - z_lo))
            x = hw - 0.035 - 0.08 * math.sin(tr * math.pi) * math.sin(tc * math.pi)
            row.append(Vector((x, y, z)))
        grid_b.append(row)
    objs.append(_make_thin_closed_sheet("NetSideRight", grid_b, thickness=0.012, mat=MAT_NATURE, tile="GOAL_NET_FRAYED"))

    # Segment C: bunched sagging lower-right corner remnant draped onto rear ground bar
    rows_c, cols_c = 4, 5
    grid_c = []
    for r in range(rows_c):
        tr = r / (rows_c - 1)
        row = []
        for c in range(cols_c):
            tc = c / (cols_c - 1)
            x = 0.35 + tc * (hw - 0.38)
            z = 0.055 + tr * (0.58 * tc + 0.16)
            y = rear_y - 0.04 - 0.18 * (1.0 - tr) * math.sin(tc * math.pi) - 0.08 * tr
            row.append(Vector((x, y, z)))
        grid_c.append(row)
    objs.append(_make_thin_closed_sheet("NetCornerRear", grid_c, thickness=0.012, mat=MAT_NATURE, tile="GOAL_NET_FRAYED"))

    # 6 frayed 3D hanging cord strands dangling from crossbar & right frame
    for idx, (p0, p1, sag) in enumerate([
        ((-0.05, mid_top_y, top_z - 0.03), (0.28, 0.22, 0.82), 0.16),
        ((0.46, mid_top_y, top_z - 0.03), (0.54, 0.14, 1.18), 0.10),
        ((0.92, mid_top_y, top_z - 0.03), (1.18, 0.34, 0.56), 0.18),
        ((-1.45, mid_top_y, top_z - 0.03), (-1.52, 0.56, 0.12), 0.12),
        ((1.36, mid_top_y, top_z - 0.03), (1.68, 0.58, 0.28), 0.09),
        ((-0.72, 0.22, 1.12), (-0.58, 0.58, 0.10), 0.11),
    ]):
        mid = Vector(p0).lerp(Vector(p1), 0.5) + Vector((0.0, sag, -0.06))
        objs.append(make_tube_path(f"Cord_{idx}", [p0, mid, p1], radius=0.0085, segs=5,
                                   mat=MAT_NATURE, tile="SANDBAG_BURLAP"))

    return _export_prop(objs, out_dir, "Prop_SoccerGoal_V5", target_dims=(3.60, 1.35, 2.10))


def build_park_pavilion(out_dir):
    """8. Prop_ParkPavilion_V5 (3.60 x 3.60 x 3.05 m) — 100% walkable 4-post shingle shelter + 2-sided bench."""
    clear_scene()
    objs = []
    px = 1.28  # Clear span between posts = 2.40 m on all 4 sides!
    eave_half = 1.80
    post_h = 2.14
    eave_z = 2.08
    peak_z = 3.00

    # 4 corner posts on granite plinth blocks + galvanized anchor shoes
    for ix, sx in enumerate((-px, px)):
        for iy, sy in enumerate((-px, px)):
            objs.append(make_box(f"Plinth_{ix}_{iy}", (0.28, 0.28, 0.16), (sx, sy, 0.08),
                                 mat=MAT_NATURE, tile="BOULDER_GRANITE_MOSS", bevel=0.015))
            objs.append(make_box(f"Shoe_{ix}_{iy}", (0.19, 0.19, 0.05), (sx, sy, 0.185),
                                 mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.005))
            objs.append(make_box(f"Post_{ix}_{iy}", (0.16, 0.16, post_h - 0.16), (sx, sy, 0.16 + (post_h - 0.16) * 0.5),
                                 mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.012, rot_uv=True))
            # Two angled knee braces per post connecting inward cleanly above head height
            dx_in = -1.0 if sx > 0 else 1.0
            dy_in = -1.0 if sy > 0 else 1.0
            objs.append(make_cyl_between(
                f"BraceX_{ix}_{iy}", (sx, sy, 1.62), (sx + dx_in * 0.48, sy, post_h - 0.04),
                0.055, segs=4, mat=MAT_NATURE, tile="TIMBER_PAVILION", smooth=False,
            ))
            objs.append(make_cyl_between(
                f"BraceY_{ix}_{iy}", (sx, sy, 1.62), (sx, sy + dy_in * 0.48, post_h - 0.04),
                0.055, segs=4, mat=MAT_NATURE, tile="TIMBER_PAVILION", smooth=False,
            ))

    # 4 perimeter eave tie beams
    beam_z = post_h + 0.05
    span_len = px * 2.0 + 0.34
    for sy in (-px, px):
        objs.append(make_box(f"BeamX_{sy:.1f}", (span_len, 0.15, 0.16), (0.0, sy, beam_z),
                             mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.010))
    for sx in (-px, px):
        objs.append(make_box(f"BeamY_{sx:.1f}", (0.15, span_len, 0.16), (sx, 0.0, beam_z),
                             mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.010, rot_uv=True))

    # 4 exposed diagonal hip rafters visible from inside
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(make_cyl_between(
                f"Rafter_{sx}_{sy}", (sx * eave_half * 0.96, sy * eave_half * 0.96, eave_z + 0.02),
                (0.0, 0.0, peak_z - 0.04), 0.065, segs=4, mat=MAT_NATURE, tile="TIMBER_PAVILION", smooth=False,
            ))

    # Pyramid shingle roof (outer shell + underside soffit thickness) with horizontal shingle course UVs
    bm_r = bmesh.new()
    e_corners = [
        Vector((-eave_half, -eave_half, eave_z)),
        Vector((eave_half, -eave_half, eave_z)),
        Vector((eave_half, eave_half, eave_z)),
        Vector((-eave_half, eave_half, eave_z)),
    ]
    apex_top = Vector((0.0, 0.0, peak_z))
    thick = 0.095
    i_corners = [c + Vector((0, 0, -thick)) for c in e_corners]
    apex_bot = apex_top + Vector((0, 0, -thick))

    vt = [bm_r.verts.new(c) for c in e_corners]
    vb = [bm_r.verts.new(c) for c in i_corners]
    va_t = bm_r.verts.new(apex_top)
    va_b = bm_r.verts.new(apex_bot)

    top_faces, bot_faces, fascia_faces = [], [], []
    for k in range(4):
        kn = (k + 1) % 4
        top_faces.append(bm_r.faces.new((vt[k], vt[kn], va_t)))
        bot_faces.append(bm_r.faces.new((vb[kn], vb[k], va_b)))
        fascia_faces.append(bm_r.faces.new((vb[k], vb[kn], vt[kn], vt[k])))
    bmesh.ops.recalc_face_normals(bm_r, faces=bm_r.faces)

    # Custom UVs: courses run strictly horizontally along each eave edge, stepping up to peak!
    uv_r = bm_r.loops.layers.uv.verify()
    su0, sv0, su1, sv1 = baker.tile_uv_rect(NAT_TILES, "SHINGLE_CEDAR_WORN")
    for f in top_faces:
        for lp, (tx, ty) in zip(f.loops, [(0.02, 0.02), (0.98, 0.02), (0.50, 0.98)]):
            lp[uv_r].uv = (su0 + tx * (su1 - su0), sv0 + ty * (sv1 - sv0))
    tu0, tv0, tu1, tv1 = baker.tile_uv_rect(NAT_TILES, "TIMBER_PAVILION")
    for f in bot_faces + fascia_faces:
        for lp in f.loops:
            c = lp.vert.co
            tx = (c.x + c.y + 3.6) / 7.2
            ty = (c.z - eave_z + thick) / max(0.05, peak_z - eave_z + thick)
            lp[uv_r].uv = (tu0 + max(0.0, min(1.0, tx)) * (tu1 - tu0), tv0 + max(0.0, min(1.0, ty)) * (tv1 - tv0))

    roof = _link_mesh("PavilionRoof", bm_r, MAT_NATURE, smooth=False)
    objs.append(roof)

    # Galvanized roof peak finial cap
    objs.append(make_cyl("RoofFinial", 0.14, 0.12, segs=8, loc=(0.0, 0.0, peak_z + 0.03),
                         mat=MAT_EXT, tile="GALV_WEATHERED", r2=0.03, smooth=False))

    # Low L-shaped interior bench along back (+Y) and right (+X) sides (keeps front -Y & left -X open!)
    seat_z = 0.45
    bench_d = 0.40
    # Back (+Y) bench between posts
    for p_idx, dy in enumerate((-0.12, 0.0, 0.12)):
        objs.append(make_box(f"BenchB_Slat_{p_idx}", (2.28, 0.10, 0.042), (-0.08, px - 0.24 + dy, seat_z),
                             mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.008))
    for lx in (-0.98, 0.0, 0.88):
        objs.append(make_box(f"BenchB_Leg_{lx:.1f}", (0.09, bench_d - 0.06, seat_z - 0.02), (lx, px - 0.24, (seat_z - 0.02) * 0.5),
                             mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.008))
    # Right (+X) bench
    for p_idx, dx in enumerate((-0.12, 0.0, 0.12)):
        objs.append(make_box(f"BenchR_Slat_{p_idx}", (0.10, 1.98, 0.042), (px - 0.24 + dx, -0.14, seat_z),
                             mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.008, rot_uv=True))
    for ly in (-0.96, 0.0):
        objs.append(make_box(f"BenchR_Leg_{ly:.1f}", (bench_d - 0.06, 0.09, seat_z - 0.02), (px - 0.24, ly, (seat_z - 0.02) * 0.5),
                             mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.008))

    return _export_prop(objs, out_dir, "Prop_ParkPavilion_V5", target_dims=(3.60, 3.60, 3.05))


def build_park_grill_bin(out_dir):
    """9. Prop_ParkGrillBin_V5 (1.65 x 0.95 x 1.58 m) — brick park grill w/ grate/ash + green litter bin."""
    clear_scene()
    objs = []
    gx, gy = -0.34, 0.0

    # Masonry brick pedestal with firewood storage alcove
    objs.append(make_box("GrillBasePlinth", (0.94, 0.78, 0.09), (gx, gy, 0.045),
                         mat=MAT_NATURE, tile="BOULDER_GRANITE_MOSS", bevel=0.012))
    objs.append(make_box("GrillSideL", (0.18, 0.70, 0.64), (gx - 0.34, gy + 0.02, 0.41),
                         mat=MAT_NATURE, tile="BRICK_GRILL_SOOT", bevel=0.008))
    objs.append(make_box("GrillSideR", (0.18, 0.70, 0.64), (gx + 0.34, gy + 0.02, 0.41),
                         mat=MAT_NATURE, tile="BRICK_GRILL_SOOT", bevel=0.008))
    objs.append(make_box("GrillBackLow", (0.52, 0.16, 0.64), (gx, gy + 0.29, 0.41),
                         mat=MAT_NATURE, tile="BRICK_GRILL_SOOT", bevel=0.008))
    # 2 small firewood logs tucked inside lower alcove
    objs.append(make_cyl("FireLog1", 0.068, 0.44, segs=8, loc=(gx - 0.06, gy - 0.02, 0.16),
                         rot=(0, math.pi * 0.5, 0.16), mat=MAT_NATURE, tile="BARK_FALLEN_OAK"))
    objs.append(make_cyl("FireLog2", 0.062, 0.42, segs=8, loc=(gx + 0.08, gy + 0.06, 0.155),
                         rot=(0, math.pi * 0.5, -0.22), mat=MAT_NATURE, tile="BARK_FALLEN_OAK"))

    # Overhanging granite hearth worktop slab
    objs.append(make_box("HearthSlab", (0.98, 0.86, 0.075), (gx, gy - 0.02, 0.765),
                         mat=MAT_NATURE, tile="BOULDER_GRANITE_MOSS", bevel=0.012))

    # Firebox brick U-walls (open front -Y)
    objs.append(make_box("BoxSideL", (0.14, 0.68, 0.46), (gx - 0.35, gy + 0.05, 1.03),
                         mat=MAT_NATURE, tile="BRICK_GRILL_SOOT", bevel=0.008))
    objs.append(make_box("BoxSideR", (0.14, 0.68, 0.46), (gx + 0.35, gy + 0.05, 1.03),
                         mat=MAT_NATURE, tile="BRICK_GRILL_SOOT", bevel=0.008))
    objs.append(make_box("BoxBack", (0.58, 0.14, 0.46), (gx, gy + 0.32, 1.03),
                         mat=MAT_NATURE, tile="BRICK_GRILL_SOOT", bevel=0.008))

    # Ash / charred coal bed inside firebox
    ash, _ = _make_faceted_rock("CoalBed", (0.28, 0.24, 0.09), loc=(gx, gy + 0.02, 0.79),
                                subdiv=1, seed=5901, tile="CHARRED_ASH_COALS", flat_bottom=0.55, plane_cuts=2, smooth=True)
    objs.append(ash)

    # Steel cooking grate (frame + 6 bars + 2 front pull handles)
    grate_z = 0.99
    for sy in (-0.20, 0.16):
        objs.append(make_box(f"GrateEdge_{sy:.2f}", (0.56, 0.022, 0.020), (gx, gy + sy, grate_z),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.003))
    for bi in range(6):
        bx = gx - 0.24 + bi * 0.096
        objs.append(make_cyl_between(f"GrateBar_{bi}", (bx, gy - 0.20, grate_z), (bx, gy + 0.16, grate_z),
                                     0.007, segs=6, mat=MAT_EXT, tile="CAST_IRON_DARK"))
    for hx in (gx - 0.18, gx + 0.18):
        objs.append(make_box(f"GrateHdl_{hx:.2f}", (0.024, 0.08, 0.018), (hx, gy - 0.24, grate_z),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.003))

    # Tapered masonry chimney hood + iron rain cap
    bm_h = bmesh.new()
    bmesh.ops.create_cone(bm_h, cap_ends=True, cap_tris=False, segments=4, radius1=0.46, radius2=0.18, depth=0.32)
    bmesh.ops.rotate(bm_h, cent=(0, 0, 0), matrix=Matrix.Rotation(math.pi * 0.25, 3, "Z"), verts=bm_h.verts)
    bmesh.ops.scale(bm_h, vec=Vector((1.22, 0.96, 1.0)), verts=bm_h.verts)
    hood = _link_mesh("GrillHood", bm_h, MAT_NATURE, loc=(gx, gy + 0.05, 1.38), smooth=False)
    _apply_uv(hood, MAT_NATURE, "BRICK_GRILL_SOOT", scale=0.88)
    objs.append(hood)
    objs.append(make_box("ChimneyCap", (0.34, 0.30, 0.032), (gx, gy + 0.05, 1.56),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.005))

    # ---- Adjacent German park litter bin (right side) ----
    bx, by = 0.56, -0.06
    post_x, post_y = bx + 0.16, by + 0.08
    objs.append(make_box("BinBase", (0.18, 0.18, 0.032), (post_x, post_y, 0.016),
                         mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.004))
    objs.append(make_cyl("BinPost", 0.028, 0.86, segs=8, loc=(post_x, post_y, 0.43),
                         mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_box("BinBracket", (0.18, 0.05, 0.08), (bx + 0.08, by + 0.04, 0.56),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.004))
    # Main tapered green PVC/enamel drum
    objs.append(make_cyl("BinBody", 0.16, 0.52, segs=12, loc=(bx - 0.02, by - 0.02, 0.48),
                         mat=MAT_EXT, tile="GARDEN_GREEN_PVC", r2=0.185, smooth=True))
    # Galvanized rim collar + overhanging curved rain hood
    objs.append(make_cyl("BinRim", 0.194, 0.036, segs=12, loc=(bx - 0.02, by - 0.02, 0.74),
                         mat=MAT_EXT, tile="GALV_WEATHERED", smooth=True))
    objs.append(make_box("BinHood", (0.36, 0.28, 0.028), (bx - 0.02, by + 0.02, 0.87),
                         rot=(0.12, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.008))
    objs.append(make_box("BinHoodStrut", (0.04, 0.04, 0.18), (post_x - 0.04, post_y - 0.02, 0.80),
                         mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.004))
    # Peeking crumpled black trash bag liner inside bin rim
    bag, _ = _make_faceted_rock("TrashBag", (0.14, 0.13, 0.10), loc=(bx - 0.03, by - 0.04, 0.69),
                                subdiv=2, seed=5908, mat=MAT_EXT, tile="TRASH_BAG_BLACK", flat_bottom=0.50, plane_cuts=2, smooth=True)
    objs.append(bag)

    return _export_prop(objs, out_dir, "Prop_ParkGrillBin_V5", target_dims=(1.65, 0.95, 1.58))


def _make_sandbag(name, loc, rot_z, tilt_x=0.0, tilt_y=0.0, sx=0.50, sy=0.28, sz=0.165, seed=1):
    """Low-poly plump pillowed burlap sandbag (~28 tris, watertight, subtle organic sag)."""
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.subdivide_edges(bm, edges=list(bm.edges), cuts=1, use_grid_fill=True)
    for v in bm.verts:
        p = v.co
        # Pillow bulge in middle, pinched ends along X
        end_pinch = 1.0 - 0.38 * (abs(p.x) * 2.0) ** 2.0
        side_round = 1.0 - 0.16 * (abs(p.y) * 2.0) ** 2.0
        z_flat = p.z * end_pinch * side_round
        if z_flat < 0.0:
            z_flat *= 0.78  # squished flat bottom
        v.co = Vector((
            p.x * sx * (0.95 + 0.10 * rng.random()),
            p.y * sy * (0.95 + 0.10 * rng.random()),
            z_flat * sz + (0.012 if abs(p.x) < 0.1 else -0.008),
        ))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = _link_mesh(name, bm, MAT_NATURE, loc=loc, rot=(tilt_x, tilt_y, rot_z), smooth=True)
    _apply_uv(obj, MAT_NATURE, "SANDBAG_BURLAP", scale=0.88)
    return obj


def build_survivor_watchpost(out_dir):
    """10. Prop_SurvivorWatchpost_V5 (2.45 x 1.45 x 1.18 m) — curved L-sandbag wall + pallet + supply crate."""
    clear_scene()
    objs = []
    # Curved L-wall arc along front (-Y) wrapping around right side (+X)
    # 7 courses high on corner? No, 0.155m vertical pitch × 6..7 = 1.08..1.18m chest cover!
    # Keep bag count lean (~28 bags × 48 tris = ~1,344 tris) -> wait: cube cuts=1 has 24 quads = 48 tris!
    # So 24 bags = 1,152 tris + pallet + crate + tarp ~ 1,580 tris total (right in budget!).
    courses = [
        # (z_center, list of (x, y, yaw_deg)) — 21 staggered plump bags (~1,008 tris) so total <= 1,700 tris!
        (0.08, [(-0.88, -0.40, 8), (-0.34, -0.48, 2), (0.20, -0.50, -4), (0.74, -0.36, -24),
                (1.04, 0.14, -78)]),
        (0.25, [(-0.68, -0.45, 5), (-0.12, -0.50, 0), (0.44, -0.47, -10), (0.94, -0.18, -56)]),
        (0.42, [(-0.84, -0.42, 9), (-0.28, -0.49, 2), (0.28, -0.49, -5), (0.82, -0.30, -36)]),
        (0.60, [(-0.56, -0.47, 4), (0.00, -0.50, -2), (0.56, -0.44, -16), (0.98, -0.06, -68)]),
        (0.79, [(-0.18, -0.49, 0), (0.38, -0.47, -9), (0.86, -0.22, -48)]),
        (0.98, [(0.48, -0.44, -16)]),
    ]
    b_idx = 0
    for zc, positions in courses:
        for px, py, yaw_d in positions:
            b_idx += 1
            tilt_x = math.radians(((b_idx * 7) % 5) - 2) * 1.4
            tilt_y = math.radians(((b_idx * 11) % 5) - 2) * 1.1
            sx = 0.62 if zc < 0.7 else 0.58
            objs.append(_make_sandbag(
                f"Bag_{b_idx}", (px, py, zc), math.radians(yaw_d),
                tilt_x=tilt_x, tilt_y=tilt_y, sx=sx, sy=0.32, sz=0.21, seed=6000 + b_idx,
            ))

    # Bracing wooden Euro-pallet propped against outer left wing (-X, leaning gently toward -Y)
    pal_x, pal_y = -0.82, 0.14
    p_rot = (math.radians(-68.0), 0.0, math.radians(-18.0))
    pal_mat = Euler(p_rot, "XYZ").to_matrix()
    pal_base = Vector((pal_x, pal_y, 0.44))

    def _p_part(name, size, lpos):
        wp = pal_base + pal_mat @ Vector(lpos)
        return make_box(name, size, wp, rot=p_rot, mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0)

    for si, sy_off in enumerate((-0.34, -0.17, 0.0, 0.17, 0.34)):
        objs.append(_p_part(f"PalTop_{si}", (0.88, 0.11, 0.024), (0.0, sy_off, 0.055)))
    for ri, rx_off in enumerate((-0.36, 0.0, 0.36)):
        objs.append(_p_part(f"PalRun_{ri}", (0.09, 0.80, 0.032), (rx_off, 0.0, 0.028)))
        objs.append(_p_part(f"PalBot_{ri}", (0.09, 0.80, 0.024), (rx_off, 0.0, -0.026)))

    # 2 angled wooden stakes driven behind the sandbag corner
    objs.append(make_cyl_between("Stake1", (0.28, -0.24, 0.0), (0.34, -0.34, 1.08), 0.032, segs=6,
                                 mat=MAT_NATURE, tile="TIMBER_PAVILION", smooth=False))
    objs.append(make_cyl_between("Stake2", (0.82, 0.24, 0.0), (0.90, 0.16, 1.02), 0.032, segs=6,
                                 mat=MAT_NATURE, tile="TIMBER_PAVILION", smooth=False))

    # Survivor supply/ammo crate tucked behind cover
    cx, cy = 0.26, 0.26
    objs.append(make_box("CrateBody", (0.62, 0.42, 0.34), (cx, cy, 0.17), rot=(0, 0, -0.22),
                         mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.008))
    objs.append(make_box("CrateLid", (0.65, 0.45, 0.042), (cx, cy, 0.355), rot=(0, 0, -0.22),
                         mat=MAT_NATURE, tile="TIMBER_PAVILION", bevel=0.006))
    for off_x in (-0.22, 0.22):
        lo = Matrix.Rotation(-0.22, 3, "Z") @ Vector((off_x, 0.0, 0.17))
        objs.append(make_box(f"CrateStrap_{off_x:.2f}", (0.042, 0.44, 0.36), (cx + lo.x, cy + lo.y, 0.18),
                             rot=(0, 0, -0.22), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.003))

    # Folded canvas tarp roll resting beside crate
    objs.append(make_cyl("TarpRoll", 0.095, 0.56, segs=9, loc=(-0.34, 0.18, 0.095),
                         rot=(0, math.pi * 0.5, 0.35), mat=MAT_EXT, tile="TARP_CANVAS_FADED"))

    return _export_prop(objs, out_dir, "Prop_SurvivorWatchpost_V5", target_dims=(2.45, 1.45, 1.18))


def build_field_quarantine_sign(out_dir):
    """11. Prop_FieldQuarantineSign_V5 (0.92 x 0.48 x 1.95 m) — crooked twin-post yellow-black warning sign."""
    clear_scene()
    objs = []
    # Whole sign assembly gets subtle hasty crooked tilt around base
    tilt = Euler((math.radians(2.8), math.radians(-4.2), 0.0), "XYZ")
    tmat = tilt.to_matrix()

    def _tilt_obj(o, lpos, lrot=(0, 0, 0)):
        o.location = tmat @ Vector(lpos)
        o.rotation_euler = (tmat @ Euler(lrot, "XYZ").to_matrix()).to_euler("XYZ")
        return o

    # Twin galvanized tubular posts
    for sx in (-0.28, 0.28):
        p = make_cyl(f"Post_{sx:.2f}", 0.026, 1.90, segs=10, mat=MAT_EXT, tile="GALV_WEATHERED")
        objs.append(_tilt_obj(p, (sx, 0.03, 0.94)))
        cap = make_cyl(f"Cap_{sx:.2f}", 0.030, 0.026, segs=10, mat=MAT_EXT, tile="CAST_IRON_DARK")
        objs.append(_tilt_obj(cap, (sx, 0.03, 1.89)))
        # Mounting clamps gripping posts behind sign
        for cz in (1.22, 1.66):
            cl = make_box(f"Clamp_{sx:.2f}_{cz:.2f}", (0.075, 0.068, 0.038), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.004)
            objs.append(_tilt_obj(cl, (sx, 0.03, cz)))

    # Horizontal rear stiffener C-rails
    for rz in (1.22, 1.66):
        rail = make_box(f"Rail_{rz:.2f}", (0.76, 0.022, 0.036), mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.003)
        objs.append(_tilt_obj(rail, (0.0, 0.004, rz)))

    # Rear galvanized backing metal plate
    back = make_box("SignBack", (0.86, 0.018, 0.64), mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.004)
    objs.append(_tilt_obj(back, (0.0, -0.014, 1.44)))

    # Front graphic plate facing Blender -Y (Unity +Z) with exact face-fit QUARANTINE_SIGN_RUST!
    front = make_face_plate(
        "SignFrontGraphic", (0.84, 0.008, 0.62), mat=MAT_NATURE, tile="QUARANTINE_SIGN_RUST",
        axis="Y", flip_x=False, bevel=0.001,
    )
    objs.append(_tilt_obj(front, (0.0, -0.026, 1.44)))

    # Small lower German red-white diagonal hazard supplemental strip (Zusatztafel)
    hz_back = make_box("HazardBack", (0.64, 0.014, 0.14), mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.003)
    objs.append(_tilt_obj(hz_back, (0.0, -0.012, 0.96)))
    hz_front = make_face_plate(
        "HazardFront", (0.62, 0.006, 0.12), mat=MAT_EXT, tile="SAFETY_ORANGE_STRIPE",
        axis="Y", flip_x=False, bevel=0.001,
    )
    objs.append(_tilt_obj(hz_front, (0.0, -0.022, 0.96)))

    # 3 anchoring fieldstones & small soil mound packed at base
    soil, _ = _make_faceted_rock("BaseSoil", (0.42, 0.22, 0.06), loc=(0.0, 0.02, 0.0),
                                 subdiv=1, seed=6100, tile="SOIL_MULCH_DARK", flat_bottom=0.75, plane_cuts=2, smooth=True)
    objs.append(soil)
    for nm, rads, loc, sd in [
        ("StoneL", (0.16, 0.13, 0.11), (-0.24, -0.08, 0.0), 6101),
        ("StoneR", (0.14, 0.12, 0.095), (0.26, 0.07, 0.0), 6102),
    ]:
        st, _ = _make_faceted_rock(nm, rads, loc=loc, subdiv=1, seed=sd, tile="BOULDER_GRANITE_MOSS",
                                   flat_bottom=0.68, plane_cuts=4)
        objs.append(st)

    return _export_prop(objs, out_dir, "Prop_FieldQuarantineSign_V5", target_dims=(0.92, 0.48, 1.95))


def build_campfire_ring(out_dir):
    """12. Prop_CampfireRing_V5 (O 1.65 x H <= 0.36 m) — 11-stone ring, ash/coal bed, charred logs, seat log."""
    clear_scene()
    objs = []
    # Offset fire pit slightly left-front so sitting log nests inside O 1.65 m overall footprint
    fx, fy = -0.18, -0.04

    # Smooth circular mounded grey ash & charred coal bed
    ash = _make_organic_mound(
        "AshBed", radius_x=0.50, radius_y=0.49, height=0.085, segs_r=16,
        loc=(fx, fy, 0.0), seed=6200, mat=MAT_NATURE, tile="CHARRED_ASH_COALS",
    )
    objs.append(ash)

    # 11 organic varied natural fieldstones forming circular hearth ring (subdiv=2 for rich facets!)
    n_stones = 11
    ring_r = 0.50
    rng = random.Random(6201)
    for i in range(n_stones):
        ang = 2.0 * math.pi * i / n_stones + rng.uniform(-0.08, 0.08)
        rr = ring_r + rng.uniform(-0.03, 0.03)
        sx = fx + math.cos(ang) * rr
        sy = fy + math.sin(ang) * rr
        r_tan = rng.uniform(0.125, 0.16)
        r_rad = rng.uniform(0.095, 0.125)
        r_h = rng.uniform(0.095, 0.145)
        tile = "BOULDER_GRANITE_MOSS" if i % 3 != 0 else "BOULDER_SLATE_LICHEN"
        st, _ = _make_faceted_rock(
            f"RingStone_{i}", (r_tan, r_rad, r_h), loc=(sx, sy, 0.0),
            rot=(rng.uniform(-0.14, 0.14), rng.uniform(-0.14, 0.14), ang + math.pi * 0.5),
            subdiv=2, seed=6210 + i, tile=tile, flat_bottom=0.68, plane_cuts=4,
        )
        objs.append(st)

    # 5 crossed charred firewood logs lying inside the ring (low H <= 0.28 m!)
    logs = [
        ((-0.34, -0.22, 0.08), (0.16, 0.12, 0.17), 0.048, "CHARRED_ASH_COALS"),
        ((-0.02, -0.34, 0.07), (-0.18, 0.20, 0.16), 0.044, "CHARRED_ASH_COALS"),
        ((0.18, -0.04, 0.085), (-0.28, -0.10, 0.18), 0.042, "BARK_FALLEN_OAK"),
        ((0.02, 0.22, 0.075), (-0.10, -0.18, 0.19), 0.036, "CHARRED_ASH_COALS"),
        ((-0.26, 0.16, 0.07), (0.10, -0.04, 0.13), 0.034, "BARK_FALLEN_OAK"),
    ]
    for idx, (p0, p1, rad, tl) in enumerate(logs):
        v0 = Vector((fx + p0[0], fy + p0[1], p0[2]))
        v1 = Vector((fx + p1[0], fy + p1[1], p1[2]))
        objs.append(make_cyl_between(f"CharLog_{idx}", v0, v1, rad, segs=8, mat=MAT_NATURE, tile=tl, r_end=rad * 0.78))

    # 1 low sitting-log section (Sitzstamm) next to ring, height <= 0.34 m!
    seat_bm = _make_curved_log_mesh(
        "SitLog", length=0.72, r_butt=0.148, r_tip=0.138, segs_r=10, segs_l=4,
        seed=6250, sawn_start=True, sawn_end=True, bend_y=0.02, bump_amp=0.010,
    )
    seat_bm.location = Vector((0.60, 0.26, 0.0))
    seat_bm.rotation_euler = Euler((0.0, 0.0, math.radians(-58.0)), "XYZ")
    objs.append(seat_bm)

    # Keep authentic low bivouac height (max H <= 0.36 m) and natural ~1.65 m footprint
    return _export_prop(objs, out_dir, "Prop_CampfireRing_V5", target_dims=None, max_height=0.36)


# ---------------------------------------------------------------------------
# Registry & Look-Dev Sheet
# ---------------------------------------------------------------------------

ASSET_BUILDERS = {
    "Prop_BoulderCluster_A_V5": build_boulder_cluster_a,
    "Prop_BoulderCluster_B_V5": build_boulder_cluster_b,
    "Prop_FallenLog_V5": build_fallen_log,
    "Prop_TreeStumpCluster_V5": build_tree_stump_cluster,
    "Prop_PlaygroundSwing_V5": build_playground_swing,
    "Prop_PlaygroundSandboxSeesaw_V5": build_playground_sandbox_seesaw,
    "Prop_SoccerGoal_V5": build_soccer_goal,
    "Prop_ParkPavilion_V5": build_park_pavilion,
    "Prop_ParkGrillBin_V5": build_park_grill_bin,
    "Prop_SurvivorWatchpost_V5": build_survivor_watchpost,
    "Prop_FieldQuarantineSign_V5": build_field_quarantine_sign,
    "Prop_CampfireRing_V5": build_campfire_ring,
}


def render_nature_lookdev(out_dir=DEFAULT_OUT, out_png=None):
    items = [
        {"fbx": os.path.join(out_dir, "Prop_BoulderCluster_A_V5.fbx"), "label": "BoulderCluster_A", "yaw_deg": 32, "pitch_deg": 24, "dist_mul": 3.20},
        {"fbx": os.path.join(out_dir, "Prop_BoulderCluster_B_V5.fbx"), "label": "BoulderCluster_B", "yaw_deg": 28, "pitch_deg": 26, "dist_mul": 3.25},
        {"fbx": os.path.join(out_dir, "Prop_FallenLog_V5.fbx"), "label": "FallenLog", "yaw_deg": 34, "pitch_deg": 26, "dist_mul": 3.10},
        {"fbx": os.path.join(out_dir, "Prop_TreeStumpCluster_V5.fbx"), "label": "TreeStumpCluster", "yaw_deg": 32, "pitch_deg": 36, "dist_mul": 3.30},
        {"fbx": os.path.join(out_dir, "Prop_PlaygroundSwing_V5.fbx"), "label": "PlaygroundSwing", "yaw_deg": 36, "pitch_deg": 18, "dist_mul": 3.45},
        {"fbx": os.path.join(out_dir, "Prop_PlaygroundSandboxSeesaw_V5.fbx"), "label": "SandboxSeesaw", "yaw_deg": 30, "pitch_deg": 28, "dist_mul": 3.40},
        {"fbx": os.path.join(out_dir, "Prop_SoccerGoal_V5.fbx"), "label": "SoccerGoal", "yaw_deg": 30, "pitch_deg": 18, "dist_mul": 3.50},
        {"fbx": os.path.join(out_dir, "Prop_ParkPavilion_V5.fbx"), "label": "ParkPavilion", "yaw_deg": 36, "pitch_deg": 18, "dist_mul": 3.65},
        {"fbx": os.path.join(out_dir, "Prop_ParkGrillBin_V5.fbx"), "label": "ParkGrillBin", "yaw_deg": 28, "pitch_deg": 20, "dist_mul": 3.70},
        {"fbx": os.path.join(out_dir, "Prop_SurvivorWatchpost_V5.fbx"), "label": "SurvivorWatchpost", "yaw_deg": 42, "pitch_deg": 26, "dist_mul": 3.45},
        {"fbx": os.path.join(out_dir, "Prop_FieldQuarantineSign_V5.fbx"), "label": "QuarantineSign", "yaw_deg": 18, "pitch_deg": 10, "dist_mul": 4.25},
        {"fbx": os.path.join(out_dir, "Prop_CampfireRing_V5.fbx"), "label": "CampfireRing", "yaw_deg": 28, "pitch_deg": 38, "dist_mul": 3.25},
    ]
    if not out_png:
        out_png = os.path.join(REPO_ROOT, "Temp", "lookdev_05_nature_parks_v5.png")
    os.makedirs(os.path.dirname(os.path.abspath(out_png)), exist_ok=True)
    baker.render_lookdev_sheet_v5(items, out_png, cols=4, cell_w=560, cell_h=380, samples=20)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=DEFAULT_OUT)
    parser.add_argument("--all", action="store_true")
    parser.add_argument("--lookdev", action="store_true")
    parser.add_argument("--lookdev-out", default="")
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
            raise ValueError(f"Unknown nature/park prop '{key}'.")
        tri_stats.append((key, ASSET_BUILDERS[key](args.out)))

    if tri_stats:
        counts = [c for _, c in tri_stats]
        print(
            f"[NATURE V5] Exported {len(tri_stats)}/12 props -> {args.out} "
            f"| tris min={min(counts)} max={max(counts)} avg={sum(counts) // len(counts)}"
        )
    if args.lookdev:
        render_nature_lookdev(args.out, out_png=args.lookdev_out or None)


if __name__ == "__main__":
    main()
