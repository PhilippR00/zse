"""
ZSE Map-Pipeline v5 — Single-Owner Blender 5.0 Garden & Allotment Dressing Builder
===================================================================================
Generates 9 German suburban / Kleingarten outdoor dressing props using the V5 2K
Cycles PBR atlases (Mat_Props_Dressing_Ext_V5 primary + Mat_Props_Nature_V5 secondary):

  1. Prop_GardenGrill_V5.fbx          (Ø 0.58 x H 0.98 m — kettle grill, tilted lid, grate, coals)
  2. Prop_RotaryClothesline_V5.fbx    (Ø 2.20 x H 1.92 m — German Wäschespinne w/ weathered rags)
  3. Prop_RainBarrel_V5.fbx           (Ø 0.66 x H 0.96 m — ribbed green rain barrel, lid, spigot)
  4. Prop_PatioTableUmbrella_V5.fbx   (B 2.15 x T 1.95 x H 2.35 m — table, 3 chairs, closed parasol)
  5. Prop_WheelbarrowMower_V5.fbx     (B 1.48 x T 1.05 x H 0.88 m — wheelbarrow + compact lawnmower)
  6. Prop_GardenPlanterCluster_V5.fbx (B 1.15 x T 0.78 x H 0.72 m — 3 terracotta/stone planters)
  7. Prop_ComposterBin_V5.fbx         (B 0.96 x T 0.96 x H 0.86 m — slatted wood composter + heap)
  8. Prop_BicycleAbandoned_V5.fbx     (L 1.75 x B 0.58 x H 1.04 m — touring bike w/ diamond frame)
  9. Prop_KiddiePoolToys_V5.fbx       (B 1.55 x T 1.35 x H 0.36 m — deflated pool, tipped trike/bucket)

Coordinate Contract:
  - Pivot (0, 0, 0) at floor center (min Z == 0.0).
  - Front faces Blender -Y -> Unity +Z (axis_forward='-Z', axis_up='Y', bake_space_transform=True).
  - Blender 5.0: ALWAYS pass explicit profile=0.5 to bmesh.ops.bevel(...).
  - All sub-meshes are closed & manifold with recalc_face_normals (0 inverted normals in URP _Cull=2).

CLI:
  blender --background --python Tools/Blender/build_garden_dressing_v5.py -- --all --lookdev --lookdev-out <path.png>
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

DEFAULT_OUT = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "V5", "Garden")
MAT_EXT = baker.MAT_EXT_V5
MAT_NAT = baker.MAT_NATURE_V5


# ---------------------------------------------------------------------------
# Core Scene, Material & UV Helpers
# ---------------------------------------------------------------------------

def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_mat(name: str):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name=name)
        m.use_nodes = True
    return m


def _tiles_for_mat(mat_name: str):
    if mat_name == MAT_NAT:
        return baker.NATURE_V5_TILES
    return baker.EXT_V5_TILES


def finalize_obj(obj, mat_name: str, tile_name: str, scale=0.88, face_fit_axis=None, smooth_angle_deg=None, smooth=False):
    mat = get_mat(mat_name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat

    tiles = _tiles_for_mat(mat_name)
    if face_fit_axis is not None:
        baker.apply_face_fit_atlas_uv(obj, tiles, tile_name, axis=face_fit_axis)
    else:
        baker.apply_box_atlas_uv(obj, tiles, tile_name, scale=scale)

    if smooth_angle_deg is not None:
        cos_lim = math.cos(math.radians(smooth_angle_deg))
        for p in obj.data.polygons:
            p.use_smooth = abs(p.normal.z) < cos_lim
    else:
        for p in obj.data.polygons:
            p.use_smooth = smooth
    return obj


def _recalc_and_make_obj(name, bm, loc=(0, 0, 0), rot=(0, 0, 0)):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    return obj


def apply_group_transform(parts, xform: Matrix):
    """Applies a world transform to newly created objects and flushes the depsgraph."""
    for o in parts:
        if o is None:
            continue
        local_m = (
            Matrix.Translation(o.location)
            @ o.rotation_euler.to_matrix().to_4x4()
            @ Matrix.Diagonal((o.scale.x, o.scale.y, o.scale.z, 1.0))
        )
        o.matrix_world = xform @ local_m
    bpy.context.view_layer.update()


# ---------------------------------------------------------------------------
# Manifold Geometry Primitives (Blender 5.0 Safe)
# ---------------------------------------------------------------------------

def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED",
             bevel=0.004, segs=1, uv_scale=0.88, face_fit_axis=None, smooth=False):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        max_b = min(size) * 0.42
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=min(bevel, max_b),
            segments=segs,
            profile=0.5,
            affect="EDGES",
            clamp_overlap=True,
        )
    obj = _recalc_and_make_obj(name, bm, loc=loc, rot=rot)
    return finalize_obj(obj, mat, tile, scale=uv_scale, face_fit_axis=face_fit_axis, smooth=smooth)


def make_cyl(name, r1, depth, segs=14, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED",
             r2=None, bevel=0.0, uv_scale=0.88, face_fit_axis=None, smooth_side=True):
    if r2 is None:
        r2 = r1
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)
    if bevel > 0.0:
        cap_edges = [e for e in bm.edges if len(e.link_faces) == 2 and abs(e.link_faces[0].normal.dot(e.link_faces[1].normal)) < 0.7]
        if cap_edges:
            bmesh.ops.bevel(
                bm,
                geom=cap_edges,
                offset=min(bevel, min(r1, r2, depth) * 0.35),
                segments=1,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
    obj = _recalc_and_make_obj(name, bm, loc=loc, rot=rot)
    return finalize_obj(obj, mat, tile, scale=uv_scale, face_fit_axis=face_fit_axis,
                        smooth_angle_deg=42.0 if smooth_side else None, smooth=False)


def make_lathe(name, profile_rz, segs=18, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_EXT, tile="GARDEN_GREEN_PVC",
               uv_scale=0.90, closed_profile=True, smooth=True, warp_fn=None, cap_bottom=False, cap_top=False):
    """
    Revolves (r, z) points around local Z.
    Set closed_profile=True when profile loops back around wall thickness (guaranteed manifold).
    If a point has r <= 1e-4, it collapses to a pole vertex.
    """
    bm = bmesh.new()
    rings = []
    n_pts = len(profile_rz)
    for pi, (r, z) in enumerate(profile_rz):
        if r <= 1e-4:
            p = Vector((0.0, 0.0, z))
            if warp_fn is not None:
                p = warp_fn(p, 0.0, pi)
            rings.append([bm.verts.new(p)])
        else:
            ring = []
            for s in range(segs):
                ang = 2.0 * math.pi * s / segs
                p = Vector((math.cos(ang) * r, math.sin(ang) * r, z))
                if warp_fn is not None:
                    p = warp_fn(p, ang, pi)
                ring.append(bm.verts.new(p))
            rings.append(ring)

    def _bridge(r0, r1):
        if len(r0) == 1 and len(r1) == 1:
            return
        if len(r0) == 1:
            c = r0[0]
            for s in range(segs):
                sn = (s + 1) % segs
                try:
                    bm.faces.new((c, r1[sn], r1[s]))
                except ValueError:
                    pass
        elif len(r1) == 1:
            c = r1[0]
            for s in range(segs):
                sn = (s + 1) % segs
                try:
                    bm.faces.new((r0[s], r0[sn], c))
                except ValueError:
                    pass
        else:
            for s in range(segs):
                sn = (s + 1) % segs
                try:
                    bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
                except ValueError:
                    pass

    for i in range(n_pts - 1):
        _bridge(rings[i], rings[i + 1])
    if closed_profile and n_pts >= 3:
        _bridge(rings[-1], rings[0])
    if cap_bottom and len(rings[0]) >= 3:
        bm.faces.new(list(reversed(rings[0])))
    if cap_top and len(rings[-1]) >= 3:
        bm.faces.new(rings[-1])

    obj = _recalc_and_make_obj(name, bm, loc=loc, rot=rot)
    return finalize_obj(obj, mat, tile, scale=uv_scale, smooth=smooth)


def make_tube_path(name, points, radius=0.012, segs=8, mat=MAT_EXT, tile="GALV_WEATHERED",
                   closed=False, radii=None, smooth=True, cap_ends=True):
    """Sweeps a closed tubular mesh along 3D polyline points using parallel-transport frames."""
    pts = [Vector(p) for p in points]
    n = len(pts)
    if n < 2:
        return None
    bm = bmesh.new()
    rings = []
    prev_n = None
    for i, p in enumerate(pts):
        if closed:
            t = ((pts[(i + 1) % n] - p).normalized() + (p - pts[(i - 1) % n]).normalized())
            t = t.normalized() if t.length > 1e-5 else (pts[(i + 1) % n] - p).normalized()
        elif i == 0:
            t = (pts[1] - pts[0]).normalized()
        elif i == n - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t = ((pts[i + 1] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized())
            t = t.normalized() if t.length > 1e-5 else (pts[i + 1] - pts[i]).normalized()

        if prev_n is None:
            ref = Vector((0.0, 0.0, 1.0)) if abs(t.z) < 0.85 else Vector((1.0, 0.0, 0.0))
            n_vec = t.cross(ref).normalized()
        else:
            n_vec = prev_n - t * prev_n.dot(t)
            n_vec = n_vec.normalized() if n_vec.length > 1e-5 else t.cross(Vector((1.0, 0.0, 0.0))).normalized()
        b_vec = t.cross(n_vec).normalized()
        prev_n = n_vec

        r_cur = radii[i] if radii is not None else radius
        ring = []
        for s in range(segs):
            ang = 2.0 * math.pi * s / segs
            offset = (n_vec * math.cos(ang) + b_vec * math.sin(ang)) * r_cur
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)

    seg_count = n if closed else n - 1
    for i in range(seg_count):
        r0 = rings[i]
        r1 = rings[(i + 1) % n]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))

    if not closed and cap_ends:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])

    obj = _recalc_and_make_obj(name, bm)
    return finalize_obj(obj, mat, tile, scale=0.88, smooth=smooth)


def make_rod(name, p0, p1, radius=0.012, segs=8, mat=MAT_EXT, tile="GALV_WEATHERED", smooth=True):
    return make_tube_path(name, [p0, p1], radius=radius, segs=segs, mat=mat, tile=tile, smooth=smooth)


def make_torus(name, major_r, minor_r, maj_segs=20, min_segs=8, loc=(0, 0, 0), rot=(0, 0, 0),
               mat=MAT_EXT, tile="CAST_IRON_DARK", warp_fn=None, smooth=True):
    bm = bmesh.new()
    rings = []
    for i in range(maj_segs):
        u = 2.0 * math.pi * i / maj_segs
        cu, su = math.cos(u), math.sin(u)
        ring = []
        for j in range(min_segs):
            v = 2.0 * math.pi * j / min_segs
            cv, sv = math.cos(v), math.sin(v)
            r = major_r + minor_r * cv
            p = Vector((r * cu, r * su, minor_r * sv))
            if warp_fn is not None:
                p = warp_fn(p, u, v)
            ring.append(bm.verts.new(p))
        rings.append(ring)
    for i in range(maj_segs):
        r0 = rings[i]
        r1 = rings[(i + 1) % maj_segs]
        for j in range(min_segs):
            jn = (j + 1) % min_segs
            bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
    obj = _recalc_and_make_obj(name, bm, loc=loc, rot=rot)
    return finalize_obj(obj, mat, tile, scale=0.88, smooth=smooth)


def make_solid_grid_sheet(name, pts_grid, thickness=0.008, mat=MAT_EXT, tile="TARP_CANVAS_FADED",
                          loc=(0, 0, 0), rot=(0, 0, 0), uv_scale=0.90, smooth=True, face_fit_axis=None):
    """Builds a watertight thickened quad grid from a 2D array of Vector positions."""
    rows = len(pts_grid)
    cols = len(pts_grid[0])
    bm = bmesh.new()
    top_v = [[None] * cols for _ in range(rows)]
    bot_v = [[None] * cols for _ in range(rows)]

    # Compute vertex normals from grid tangents
    for r in range(rows):
        for c in range(cols):
            p = Vector(pts_grid[r][c])
            tu = Vector(pts_grid[r][min(cols - 1, c + 1)]) - Vector(pts_grid[r][max(0, c - 1)])
            tv = Vector(pts_grid[min(rows - 1, r + 1)][c]) - Vector(pts_grid[max(0, r - 1)][c])
            nrm = tu.cross(tv)
            if nrm.length < 1e-6:
                nrm = Vector((0.0, 0.0, 1.0))
            else:
                nrm.normalize()
            top_v[r][c] = bm.verts.new(p + nrm * (thickness * 0.5))
            bot_v[r][c] = bm.verts.new(p - nrm * (thickness * 0.5))

    for r in range(rows - 1):
        for c in range(cols - 1):
            bm.faces.new((top_v[r][c], top_v[r][c + 1], top_v[r + 1][c + 1], top_v[r + 1][c]))
            bm.faces.new((bot_v[r][c], bot_v[r + 1][c], bot_v[r + 1][c + 1], bot_v[r][c + 1]))

    # Stitch outer boundary walls so mesh is closed manifold
    for c in range(cols - 1):
        bm.faces.new((top_v[0][c], bot_v[0][c], bot_v[0][c + 1], top_v[0][c + 1]))
        bm.faces.new((top_v[rows - 1][c + 1], bot_v[rows - 1][c + 1], bot_v[rows - 1][c], top_v[rows - 1][c]))
    for r in range(rows - 1):
        bm.faces.new((top_v[r + 1][0], bot_v[r + 1][0], bot_v[r][0], top_v[r][0]))
        bm.faces.new((top_v[r][cols - 1], bot_v[r][cols - 1], bot_v[r + 1][cols - 1], top_v[r + 1][cols - 1]))

    obj = _recalc_and_make_obj(name, bm, loc=loc, rot=rot)
    return finalize_obj(obj, mat, tile, scale=uv_scale, face_fit_axis=face_fit_axis, smooth=smooth)


def make_rock_or_lump(name, radius_xyz, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_NAT, tile="CHARRED_ASH_COALS",
                      seed=1, jitter=0.22, subdiv=1, flat_bottom=False, smooth=False):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    rng = random.Random(seed)
    rx, ry, rz = radius_xyz
    for v in bm.verts:
        p = v.co
        n = 1.0 + rng.uniform(-jitter, jitter)
        x = p.x * rx * n
        y = p.y * ry * n
        z = p.z * rz * n
        if flat_bottom and z < -rz * 0.25:
            z = -rz * 0.25
        v.co = Vector((x, y, z))
    obj = _recalc_and_make_obj(name, bm, loc=loc, rot=rot)
    return finalize_obj(obj, mat, tile, scale=0.88, smooth=smooth)


def make_wheel_spoked(name, center, radius, tire_r, hub_r, hub_w, spokes=8,
                      axis="Y", tire_tile="CAST_IRON_DARK", rim_tile="GALV_WEATHERED",
                      maj_segs=18, min_segs=6, rim_min_segs=4):
    """Builds a manifold wheel (tire + metal rim + hub + cross-spokes). axis='Y' means axle runs along Y."""
    objs = []
    rot = (math.pi * 0.5, 0.0, 0.0) if axis == "Y" else (0.0, math.pi * 0.5, 0.0)
    rim_r = max(hub_r + 0.015, radius - tire_r * 1.15)
    c = Vector(center)

    objs.append(make_torus(f"{name}_Tire", radius - tire_r, tire_r, maj_segs=maj_segs, min_segs=min_segs,
                           loc=c, rot=rot, mat=MAT_EXT, tile=tire_tile))
    objs.append(make_torus(f"{name}_Rim", rim_r, max(0.006, tire_r * 0.42), maj_segs=maj_segs, min_segs=rim_min_segs,
                           loc=c, rot=rot, mat=MAT_EXT, tile=rim_tile))
    objs.append(make_cyl(f"{name}_Hub", hub_r, hub_w, segs=8, loc=c, rot=rot, mat=MAT_EXT, tile=rim_tile))

    if spokes > 0:
        sp_r = max(0.0028, radius * 0.010)
        for i in range(spokes):
            ang = 2.0 * math.pi * i / spokes
            if axis == "Y":
                p1 = c + Vector((math.cos(ang) * rim_r, 0.0, math.sin(ang) * rim_r))
                p0 = c + Vector((math.cos(ang + 0.18) * hub_r * 0.7, (0.014 if i % 2 == 0 else -0.014), math.sin(ang + 0.18) * hub_r * 0.7))
            else:
                p1 = c + Vector((0.0, math.cos(ang) * rim_r, math.sin(ang) * rim_r))
                p0 = c + Vector(((0.014 if i % 2 == 0 else -0.014), math.cos(ang + 0.18) * hub_r * 0.7, math.sin(ang + 0.18) * hub_r * 0.7))
            objs.append(make_rod(f"{name}_Spk{i}", p0, p1, radius=sp_r, segs=3, mat=MAT_EXT, tile=rim_tile, smooth=False))
    return objs


def make_blade_ribbon(name, base_pt, dir_vec, length, width, arch, twist, mat=MAT_NAT, tile="MOSS_THICK_AUTUMN", segs=4):
    """Creates a solid tapered curved grass/foliage blade (4-sided wedge cross-section, watertight)."""
    bm = bmesh.new()
    base = Vector(base_pt)
    horiz = Vector((dir_vec[0], dir_vec[1], 0.0))
    if horiz.length < 1e-5:
        horiz = Vector((1.0, 0.0, 0.0))
    horiz.normalize()
    side = Vector((-horiz.y, horiz.x, 0.0))
    rings = []
    for i in range(segs + 1):
        t = i / segs
        w = width * (1.0 - t * 0.85)
        thick = max(0.0025, width * 0.18 * (1.0 - t * 0.65))
        # Natural arched growth upward then drooping outward
        up_z = length * (t * 0.92 - 0.38 * t * t) + (1.0 - t) * 0.01
        out_r = arch * (t * t)
        p = base + horiz * out_r + Vector((0.0, 0.0, up_z)) + side * (math.sin(t * math.pi) * twist)
        if i == segs:
            tip = bm.verts.new(p)
            rings.append([tip])
        else:
            v0 = bm.verts.new(p - side * (w * 0.5))
            v1 = bm.verts.new(p + horiz * thick)
            v2 = bm.verts.new(p + side * (w * 0.5))
            v3 = bm.verts.new(p - horiz * thick)
            rings.append([v0, v1, v2, v3])

    for i in range(segs):
        r0 = rings[i]
        r1 = rings[i + 1]
        if len(r1) == 1:
            tip = r1[0]
            for s in range(4):
                bm.faces.new((r0[s], r0[(s + 1) % 4], tip))
        else:
            for s in range(4):
                sn = (s + 1) % 4
                bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    bm.faces.new(list(reversed(rings[0])))

    obj = _recalc_and_make_obj(name, bm)
    return finalize_obj(obj, mat, tile, scale=0.88, smooth=False)


# ---------------------------------------------------------------------------
# Export Contract (Pivot floor-center (0,0,0), min Z == 0.0, axis -Z/Y)
# ---------------------------------------------------------------------------

def export_prop(objs, out_dir, name, center_xy=True):
    objs = [o for o in objs if o is not None and o.type == "MESH"]
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    active = bpy.context.view_layer.objects.active
    active.name = name
    active.data.name = name + "_Mesh"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Recenter X/Y at bbox center and ground min_z == 0.0
    verts = active.data.vertices
    if verts:
        xs = [v.co.x for v in verts]
        ys = [v.co.y for v in verts]
        zs = [v.co.z for v in verts]
        cx = 0.5 * (min(xs) + max(xs)) if center_xy else 0.0
        cy = 0.5 * (min(ys) + max(ys)) if center_xy else 0.0
        mz = min(zs)
        for v in verts:
            v.co.x -= cx
            v.co.y -= cy
            v.co.z -= mz
        active.data.update()

    # Final outward normals verification pass in bmesh (per connected island safely since parts are closed)
    bm = bmesh.new()
    bm.from_mesh(active.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    non_man = sum(1 for e in bm.edges if not e.is_manifold)
    bm.to_mesh(active.data)
    bm.free()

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
    min_z = min(v.co.z for v in active.data.vertices) if active.data.vertices else 0.0
    mats = [m.name for m in active.data.materials]
    print(f"[GARDEN V5] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | tris={tris} | minZ={min_z:.4f} | nm_edges={non_man} | mats={mats}")
    return tris


# ---------------------------------------------------------------------------
# 1. Prop_GardenGrill_V5 (German Kugelgrill — Ø 0.58 x H 0.98 m)
# ---------------------------------------------------------------------------

def build_garden_grill(out_dir: str):
    clear_scene()
    objs = []
    # Bowl sits at z=0.50..0.77, outer diameter 0.58m (lip r=0.290)
    bowl_z0 = 0.50
    bowl_prof = []
    n_arc = 4
    for i in range(n_arc + 1):
        ang = -math.pi * 0.5 + (math.pi * 0.52) * (i / n_arc)
        bowl_prof.append((max(0.0, math.cos(ang) * 0.278), bowl_z0 + 0.265 + math.sin(ang) * 0.265))
    bowl_prof.extend([(0.290, 0.772), (0.290, 0.782), (0.272, 0.782)])
    for i in range(n_arc, -1, -1):
        ang = -math.pi * 0.5 + (math.pi * 0.50) * (i / n_arc)
        bowl_prof.append((max(0.0, math.cos(ang) * 0.264), bowl_z0 + 0.268 + math.sin(ang) * 0.252))
    objs.append(make_lathe("Bowl", bowl_prof, segs=14, mat=MAT_EXT, tile="CAST_IRON_DARK", smooth=True))

    # Ash catcher pan suspended beneath bowl
    ash_prof = [
        (0.0, 0.365), (0.105, 0.365), (0.132, 0.415), (0.144, 0.458),
        (0.148, 0.466), (0.128, 0.462), (0.114, 0.415), (0.095, 0.376), (0.0, 0.376),
    ]
    objs.append(make_lathe("AshCatcher", ash_prof, segs=10, mat=MAT_EXT, tile="GALV_WEATHERED", smooth=True))
    objs.append(make_box("AshHandle", (0.055, 0.042, 0.012), (0.0, -0.155, 0.440), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.002))
    for i in range(3):
        a = math.radians(30 + i * 120)
        p0 = (math.cos(a) * 0.125, math.sin(a) * 0.125, 0.458)
        p1 = (math.cos(a) * 0.105, math.sin(a) * 0.105, 0.535)
        objs.append(make_rod(f"AshStrut_{i}", p0, p1, radius=0.008, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))

    leg_angles = [math.radians(-90), math.radians(30), math.radians(150)]
    leg_feet = []
    for i, a in enumerate(leg_angles):
        p_top = Vector((math.cos(a) * 0.165, math.sin(a) * 0.165, 0.555))
        z_bot = 0.012 if i == 0 else 0.088
        r_bot = 0.255 if i == 0 else 0.240
        p_bot = Vector((math.cos(a) * r_bot, math.sin(a) * r_bot, z_bot))
        objs.append(make_cyl(f"LegSocket_{i}", 0.022, 0.036, segs=6, loc=p_top, mat=MAT_EXT, tile="GALV_WEATHERED"))
        objs.append(make_rod(f"Leg_{i}", p_top, p_bot, radius=0.013, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED"))
        leg_feet.append(p_top.lerp(p_bot, 0.70))

    objs.append(make_cyl("FrontFoot", 0.021, 0.024, segs=8, loc=(0.0, -0.255, 0.012), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.003))

    rack_pts = [(p.x, p.y, 0.22) for p in leg_feet]
    for i in range(3):
        objs.append(make_rod(f"RackEdge_{i}", rack_pts[i], rack_pts[(i + 1) % 3], radius=0.007, segs=4, mat=MAT_EXT, tile="GALV_WEATHERED", smooth=False))
    for k in (0.33, 0.66):
        pa = Vector(rack_pts[1]).lerp(Vector(rack_pts[0]), k)
        pb = Vector(rack_pts[2]).lerp(Vector(rack_pts[0]), k)
        objs.append(make_rod(f"RackCross_{k:.2f}", pa, pb, radius=0.0055, segs=4, mat=MAT_EXT, tile="GALV_WEATHERED", smooth=False))

    wl = Vector((math.cos(leg_angles[1]) * 0.240, math.sin(leg_angles[1]) * 0.240, 0.088))
    wr = Vector((math.cos(leg_angles[2]) * 0.240, math.sin(leg_angles[2]) * 0.240, 0.088))
    objs.append(make_rod("WheelAxle", wl + Vector((0.036, 0, 0)), wr + Vector((-0.036, 0, 0)), radius=0.008, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
    for idx, wx in enumerate((wl + Vector((0.030, 0, 0)), wr + Vector((-0.030, 0, 0)))):
        objs.append(make_cyl(f"WheelRim_{idx}", 0.088, 0.034, segs=12, loc=wx, rot=(0, math.pi * 0.5, 0), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.004))
        objs.append(make_cyl(f"WheelHub_{idx}", 0.038, 0.040, segs=8, loc=wx, rot=(0, math.pi * 0.5, 0), mat=MAT_EXT, tile="GALV_WEATHERED"))

    objs.append(make_rock_or_lump("AshBed", (0.215, 0.215, 0.055), loc=(0.0, 0.0, 0.625),
                                  mat=MAT_NAT, tile="CHARRED_ASH_COALS", seed=12, jitter=0.14, subdiv=1, flat_bottom=True))
    rng = random.Random(101)
    for i in range(6):
        ang = i * (2.0 * math.pi / 6.0) + rng.uniform(-0.25, 0.25)
        rad = rng.uniform(0.03, 0.140)
        objs.append(make_rock_or_lump(
            f"Coal_{i}", (rng.uniform(0.028, 0.042), rng.uniform(0.024, 0.036), rng.uniform(0.018, 0.028)),
            loc=(math.cos(ang) * rad, math.sin(ang) * rad, rng.uniform(0.662, 0.688)),
            rot=(rng.uniform(0, 1.5), rng.uniform(0, 1.5), rng.uniform(0, 3.14)),
            mat=MAT_NAT, tile="CHARRED_ASH_COALS", seed=20 + i, jitter=0.22, subdiv=0,
        ))

    objs.append(make_torus("GrateRing", 0.264, 0.006, maj_segs=14, min_segs=4, loc=(0.0, 0.0, 0.752), mat=MAT_EXT, tile="GALV_WEATHERED"))
    for ix in range(-3, 4):
        x = ix * 0.068
        half_y = math.sqrt(max(0.0, 0.262 ** 2 - x * x))
        if half_y > 0.03:
            objs.append(make_rod(f"GrateBar_{ix}", (x, -half_y, 0.752), (x, half_y, 0.752), radius=0.0042, segs=3, mat=MAT_EXT, tile="GALV_WEATHERED", smooth=False))
    for y in (-0.11, 0.11):
        hx = math.sqrt(max(0.0, 0.262 ** 2 - y * y))
        objs.append(make_rod(f"GrateCross_{y:.2f}", (-hx, y, 0.748), (hx, y, 0.748), radius=0.0045, segs=3, mat=MAT_EXT, tile="GALV_WEATHERED", smooth=False))

    h_pts = [(-0.278, -0.055, 0.742), (-0.314, -0.055, 0.742), (-0.314, 0.055, 0.742), (-0.278, 0.055, 0.742)]
    objs.append(make_tube_path("BowlHandle_L", h_pts, radius=0.008, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_cyl("BowlGrip_L", 0.014, 0.095, segs=6, loc=(-0.314, 0.0, 0.742), rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK"))

    lid_parts = []
    lid_prof = []
    for i in range(n_arc + 1):
        ang = (math.pi * 0.50) * (i / n_arc)
        lid_prof.append((max(0.0, math.cos(ang) * 0.286), math.sin(ang) * 0.170))
    for i in range(n_arc, -1, -1):
        ang = (math.pi * 0.50) * (i / n_arc)
        lid_prof.append((max(0.0, math.cos(ang) * 0.272), math.sin(ang) * 0.158 - 0.004))
    lid_parts.append(make_lathe("LidDome", lid_prof, segs=14, mat=MAT_EXT, tile="CAST_IRON_DARK", smooth=True))
    lh_pts = [(-0.068, 0.0, 0.155), (-0.068, 0.0, 0.205), (0.068, 0.0, 0.205), (0.068, 0.0, 0.155)]
    lid_parts.append(make_tube_path("LidHandleBar", lh_pts, radius=0.007, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
    lid_parts.append(make_cyl("LidHandleGrip", 0.014, 0.115, segs=6, loc=(0.0, 0.0, 0.205), rot=(0, math.pi * 0.5, 0), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    lid_parts.append(make_cyl("LidDamper", 0.048, 0.014, segs=10, loc=(0.095, -0.065, 0.152), rot=(0.45, 0.55, 0.0), mat=MAT_EXT, tile="GALV_WEATHERED"))
    lid_parts.append(make_cyl("LidTherm", 0.024, 0.014, segs=8, loc=(0.0, -0.175, 0.125), rot=(0.65, 0.0, 0.0), mat=MAT_EXT, tile="GALV_WEATHERED"))

    lid_xform = Matrix.Translation(Vector((0.02, 0.145, 0.772))) @ Euler((-0.58, 0.12, -0.18), "XYZ").to_matrix().to_4x4()
    apply_group_transform(lid_parts, lid_xform)
    objs.extend(lid_parts)

    return export_prop(objs, out_dir, "Prop_GardenGrill_V5")


# ---------------------------------------------------------------------------
# 2. Prop_RotaryClothesline_V5 (German Wäschespinne — Ø 2.20 x H 1.92 m)
# ---------------------------------------------------------------------------

def build_rotary_clothesline(out_dir: str):
    clear_scene()
    objs = []
    # Ground sleeve & flange
    objs.append(make_cyl("GroundSleeve", 0.058, 0.030, segs=10, loc=(0, 0, 0.015), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.004))
    objs.append(make_cyl("SleeveCollar", 0.038, 0.085, segs=10, loc=(0, 0, 0.052), mat=MAT_EXT, tile="GARDEN_GREEN_PVC"))

    # Central aluminum mast (H 1.92 m including cap)
    objs.append(make_cyl("Mast", 0.025, 1.88, segs=10, loc=(0, 0, 0.96), mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_cyl("MastCap", 0.030, 0.042, segs=10, loc=(0, 0, 1.90), mat=MAT_EXT, tile="GARDEN_GREEN_PVC", bevel=0.008))

    # Sliding lower spider & upper collar
    objs.append(make_cyl("LowerHub", 0.044, 0.085, segs=10, loc=(0, 0, 1.15), mat=MAT_EXT, tile="GARDEN_GREEN_PVC"))
    objs.append(make_box("LatchLever", (0.018, 0.068, 0.022), (0.0, -0.056, 1.14), rot=(0.25, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.002))
    objs.append(make_cyl("UpperHub", 0.038, 0.065, segs=10, loc=(0, 0, 1.44), mat=MAT_EXT, tile="CAST_IRON_DARK"))

    # 4 radiating arms reaching tip radius 1.10m (Ø 2.20m) at z=1.84m
    arm_r = 1.10
    arm_base_z = 1.17
    arm_tip_z = 1.84
    strut_attach_frac = 0.44
    arm_tips = []
    arm_angles = [0.0, math.pi * 0.5, math.pi, math.pi * 1.5]
    for i, a in enumerate(arm_angles):
        ca, sa = math.cos(a), math.sin(a)
        p0 = Vector((ca * 0.035, sa * 0.035, arm_base_z))
        p1 = Vector((ca * arm_r, sa * arm_r, arm_tip_z))
        objs.append(make_rod(f"Arm_{i}", p0, p1, radius=0.014, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED", smooth=False))
        pmid = p0.lerp(p1, strut_attach_frac)
        objs.append(make_rod(f"Strut_{i}", (ca * 0.032, sa * 0.032, 1.44), pmid, radius=0.009, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED", smooth=False))
        objs.append(make_cyl(f"ArmCap_{i}", 0.020, 0.048, segs=6, loc=p1, rot=(0, -math.pi * 0.35, a), mat=MAT_EXT, tile="GARDEN_GREEN_PVC"))
        arm_tips.append((p0, p1))

    def line_pt(arm_idx, frac):
        p0, p1 = arm_tips[arm_idx]
        return p0.lerp(p1, frac)

    for li, frac in enumerate((0.36, 0.55, 0.74, 0.93)):
        for i in range(4):
            a = line_pt(i, frac)
            b = line_pt((i + 1) % 4, frac)
            sag = 0.014 + li * 0.007
            pts = [a, a.lerp(b, 0.5) - Vector((0, 0, sag)), b]
            objs.append(make_tube_path(f"Line_{li}_{i}", pts, radius=0.0052, segs=4, mat=MAT_EXT, tile="GARDEN_GREEN_PVC", smooth=False))

    def add_hanging_rag(name, arm_i, frac, t_start, t_end, drop_h, seed, sag_mul=0.028):
        a = line_pt(arm_i, frac)
        b = line_pt((arm_i + 1) % 4, frac)
        rows, cols = 5, 4
        grid = []
        rng = random.Random(seed)
        phase = rng.uniform(0, 6.28)
        for r in range(rows):
            vr = r / (rows - 1)
            row = []
            for c in range(cols):
                uc = c / (cols - 1)
                t = t_start + (t_end - t_start) * uc
                anchor = a.lerp(b, t)
                anchor.z -= math.sin(t * math.pi) * sag_mul
                tangent = (b - a).normalized()
                normal = Vector((-tangent.y, tangent.x, 0.0)).normalized()
                hem_cut = (0.045 * math.sin(uc * 5.0 + phase)) * vr
                sway = (0.042 * math.sin(vr * 2.4 + phase) + 0.025 * math.sin(uc * 6.0 + vr * 4.0)) * vr
                p = anchor + Vector((0, 0, -vr * (drop_h + hem_cut))) + normal * sway
                row.append(p)
            grid.append(row)
        objs.append(make_solid_grid_sheet(name, grid, thickness=0.010, mat=MAT_EXT, tile="TARP_CANVAS_FADED", smooth=True))
        for u_pin in (t_start + 0.04, t_end - 0.04):
            pp = a.lerp(b, u_pin)
            pp.z -= math.sin(u_pin * math.pi) * sag_mul
            objs.append(make_box(f"{name}_Pin_{u_pin:.2f}", (0.016, 0.022, 0.055), pp + Vector((0, 0, 0.014)),
                                 rot=(0.1, 0, arm_angles[arm_i]), mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0))

    add_hanging_rag("Rag_Large", 3, 0.93, 0.24, 0.56, 0.48, seed=71)
    add_hanging_rag("Rag_Small", 1, 0.74, 0.54, 0.76, 0.34, seed=72)

    return export_prop(objs, out_dir, "Prop_RotaryClothesline_V5")


# ---------------------------------------------------------------------------
# 3. Prop_RainBarrel_V5 (Green Ribbed Rain Barrel — Ø 0.66 x H 0.96 m)
# ---------------------------------------------------------------------------

def build_rain_barrel(out_dir: str):
    clear_scene()
    objs = []
    # Thick-walled ribbed lathe barrel body (max Ø 0.66m -> outer r=0.330m, body H 0.93m)
    prof = [(0.0, 0.0), (0.285, 0.0), (0.296, 0.032)]
    rib_zs = [0.14, 0.31, 0.48, 0.65, 0.80]
    for rz in rib_zs:
        base_r = 0.298 + 0.018 * math.sin((rz / 0.92) * math.pi * 0.82)
        prof.append((base_r, rz - 0.034))
        prof.append((base_r + 0.014, rz - 0.014))
        prof.append((base_r + 0.014, rz + 0.014))
        prof.append((base_r, rz + 0.034))
    # Top rolled lip flange (r=0.330m)
    prof.extend([
        (0.312, 0.895), (0.330, 0.910), (0.330, 0.932),
        (0.298, 0.932), (0.286, 0.890), (0.268, 0.055), (0.0, 0.055),
    ])
    objs.append(make_lathe("BarrelBody", prof, segs=18, mat=MAT_EXT, tile="GARDEN_GREEN_PVC", smooth=True))

    # 4 vertical stiffening flutes around side seams
    for i in range(4):
        a = math.radians(45 + i * 90)
        objs.append(make_box(f"RibVert_{i}", (0.022, 0.018, 0.80),
                             (math.cos(a) * 0.312, math.sin(a) * 0.312, 0.46),
                             rot=(0, 0, a), mat=MAT_EXT, tile="GARDEN_GREEN_PVC", bevel=0.003))

    # Askew lid slightly shifted so dark interior peek reads cleanly (total apex ~0.96m)
    lid_prof = [
        (0.0, 0.012), (0.295, 0.012), (0.326, 0.008), (0.330, -0.022),
        (0.316, -0.022), (0.312, -0.002), (0.255, -0.002), (0.235, 0.002), (0.0, 0.002),
    ]
    lid = make_lathe("BarrelLid", lid_prof, segs=18, loc=(0.044, -0.026, 0.942),
                     rot=(0.068, -0.072, 0.35), mat=MAT_EXT, tile="GARDEN_GREEN_PVC", smooth=True)
    objs.append(lid)
    objs.append(make_box("LidHandle", (0.14, 0.032, 0.022), (0.044, -0.026, 0.955),
                         rot=(0.068, -0.072, 0.35), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.003))

    # Front spigot / Auslaufhahn at -Y near z=0.23m
    objs.append(make_cyl("SpigotFlange", 0.032, 0.022, segs=8, loc=(0.0, -0.315, 0.23), rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_cyl("SpigotPipe", 0.015, 0.088, segs=8, loc=(0.0, -0.355, 0.23), rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_cyl("SpigotNozzle", 0.012, 0.052, segs=8, loc=(0.0, -0.392, 0.206), rot=(0.25, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_cyl("SpigotStem", 0.009, 0.040, segs=6, loc=(0.0, -0.356, 0.252), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_box("SpigotT", (0.068, 0.014, 0.014), (0.0, -0.356, 0.270), rot=(0, 0, 0.28), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.002))

    objs.append(make_cyl("OverflowElbow", 0.020, 0.055, segs=8, loc=(0.322, 0.0, 0.84), rot=(0, math.pi * 0.5, 0), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_cyl("DownspoutCollar", 0.046, 0.060, segs=10, loc=(-0.12, 0.295, 0.89), rot=(0.08, 0.0, 0.0), mat=MAT_EXT, tile="CAST_IRON_DARK"))

    return export_prop(objs, out_dir, "Prop_RainBarrel_V5")


# ---------------------------------------------------------------------------
# 4. Prop_PatioTableUmbrella_V5 (B 2.15 x T 1.95 x H 2.35 m)
# ---------------------------------------------------------------------------

def build_patio_table_umbrella(out_dir: str):
    clear_scene()
    objs = []
    tbl_w, tbl_d, tbl_h = 1.32, 0.84, 0.73
    n_slats = 6
    slat_d = (tbl_d - 0.06) / n_slats - 0.012
    for i in range(n_slats):
        y = -tbl_d * 0.5 + 0.03 + (i + 0.5) * ((tbl_d - 0.06) / n_slats)
        objs.append(make_box(f"TblSlat_{i}", (tbl_w, slat_d, 0.028), (0.0, y, tbl_h),
                             mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.004 if i in (0, n_slats - 1) else 0.0, segs=1))
    objs.append(make_box("TblApron_F", (tbl_w - 0.08, 0.030, 0.044), (0.0, -tbl_d * 0.5 + 0.04, tbl_h - 0.030), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    objs.append(make_box("TblApron_B", (tbl_w - 0.08, 0.030, 0.044), (0.0, tbl_d * 0.5 - 0.04, tbl_h - 0.030), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    for sx in (-0.54, 0.54):
        objs.append(make_box(f"TblApronS_{sx:.2f}", (0.030, tbl_d - 0.08, 0.044), (sx, 0.0, tbl_h - 0.030), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    for ix, sx in enumerate((-1.0, 1.0)):
        for iy, sy in enumerate((-1.0, 1.0)):
            p0 = (sx * 0.53, sy * 0.35, tbl_h - 0.04)
            p1 = (sx * 0.59, sy * 0.39, 0.014)
            objs.append(make_rod(f"TblLeg_{ix}_{iy}", p0, p1, radius=0.019, segs=6, mat=MAT_EXT, tile="CAST_IRON_DARK"))
            objs.append(make_cyl(f"TblFoot_{ix}_{iy}", 0.025, 0.016, segs=6, loc=(p1[0], p1[1], 0.008), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_torus("TblRing", 0.23, 0.012, maj_segs=12, min_segs=4, loc=(0, 0, 0.28), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    for sx in (-0.56, 0.56):
        objs.append(make_rod(f"TblBrace_{sx:.2f}", (sx, 0, 0.28), (math.copysign(0.23, sx), 0, 0.28), radius=0.010, segs=4, mat=MAT_EXT, tile="CAST_IRON_DARK"))

    objs.append(make_cyl("UmbBase", 0.23, 0.055, segs=12, loc=(0, 0, 0.0275), r2=0.185, mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.008))
    objs.append(make_cyl("UmbClamp", 0.040, 0.14, segs=8, loc=(0, 0, 0.095), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_cyl("TblGrommet", 0.042, 0.036, segs=8, loc=(0, 0, tbl_h + 0.004), mat=MAT_EXT, tile="CAST_IRON_DARK"))

    umb_parts = []
    umb_parts.append(make_cyl("UmbPole", 0.020, 2.28, segs=8, loc=(0, 0, 1.14), mat=MAT_EXT, tile="WOOD_SPOOL_RAW"))
    umb_parts.append(make_cyl("UmbFinial", 0.032, 0.068, segs=8, loc=(0, 0, 2.29), r2=0.008, mat=MAT_EXT, tile="CAST_IRON_DARK"))

    def canopy_warp(p, ang, pi):
        if pi in (1, 2, 3, 4, 5):
            pleat = 1.0 + 0.24 * math.cos(ang * 8.0)
            p.x *= pleat
            p.y *= pleat
            p.z += 0.018 * math.sin(ang * 8.0) * (1.0 if pi == 1 else 0.3)
        return p

    can_prof = [
        (0.022, 1.14), (0.148, 1.22), (0.165, 1.36), (0.096, 1.52),
        (0.118, 1.76), (0.078, 2.02), (0.026, 2.23), (0.022, 2.23), (0.022, 1.14),
    ]
    umb_parts.append(make_lathe("UmbCanopy", can_prof, segs=16, mat=MAT_EXT, tile="TARP_CANVAS_FADED", warp_fn=canopy_warp, smooth=True))
    umb_parts.append(make_torus("UmbStrap", 0.100, 0.015, maj_segs=12, min_segs=4, loc=(0, 0, 1.52), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    u_xf = Matrix.Translation(Vector((0, 0, 0.03))) @ Euler((0.055, 0.070, 0.0), "XYZ").to_matrix().to_4x4()
    apply_group_transform(umb_parts, u_xf)
    objs.extend(umb_parts)

    objs.append(make_cyl("TblMug", 0.042, 0.092, segs=8, loc=(0.34, -0.18, tbl_h + 0.059), mat=MAT_EXT, tile="GALV_WEATHERED"))

    def add_chair(cid, cx, cy, yaw_deg):
        ch_parts = []
        cw, sh = 0.44, 0.44
        for ix, sx in enumerate((-1, 1)):
            ch_parts.append(make_rod(f"Ch{cid}_FL{ix}", (sx * 0.20, -0.19, 0.005), (sx * 0.20, -0.17, sh), radius=0.013, segs=5, mat=MAT_EXT, tile="CAST_IRON_DARK"))
            ch_parts.append(make_rod(f"Ch{cid}_BL{ix}", (sx * 0.20, 0.19, 0.005), (sx * 0.20, 0.25, 0.84), radius=0.013, segs=5, mat=MAT_EXT, tile="CAST_IRON_DARK"))
            ch_parts.append(make_rod(f"Ch{cid}_SR{ix}", (sx * 0.20, -0.18, 0.18), (sx * 0.20, 0.20, 0.18), radius=0.009, segs=4, mat=MAT_EXT, tile="CAST_IRON_DARK"))
            ch_parts.append(make_box(f"Ch{cid}_Arm{ix}", (0.042, 0.39, 0.018), (sx * 0.22, 0.02, 0.62), mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0))
            ch_parts.append(make_rod(f"Ch{cid}_AP{ix}", (sx * 0.21, -0.15, sh), (sx * 0.21, -0.15, 0.61), radius=0.010, segs=4, mat=MAT_EXT, tile="CAST_IRON_DARK"))
        for s in range(4):
            sy = -0.15 + s * 0.10
            ch_parts.append(make_box(f"Ch{cid}_Seat{s}", (cw, 0.082, 0.020), (0.0, sy, sh + 0.010), mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0))
        for b in range(3):
            bz = 0.56 + b * 0.115
            by = 0.21 + b * 0.016
            ch_parts.append(make_box(f"Ch{cid}_Back{b}", (cw, 0.022, 0.082), (0.0, by, bz), rot=(0.14, 0, 0), mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.0))
        xf = Matrix.Translation(Vector((cx, cy, 0.0))) @ Euler((0.0, 0.0, math.radians(yaw_deg)), "XYZ").to_matrix().to_4x4()
        apply_group_transform(ch_parts, xf)
        objs.extend(ch_parts)

    add_chair(0, -0.34, -0.74, 16.0)
    add_chair(1, 0.18, 0.72, 164.0)
    add_chair(2, 1.04, -0.10, 74.0)

    return export_prop(objs, out_dir, "Prop_PatioTableUmbrella_V5")


# ---------------------------------------------------------------------------
# 5. Prop_WheelbarrowMower_V5 (B 1.48 x T 1.05 x H 0.88 m)
# ---------------------------------------------------------------------------

def _make_wheelbarrow_tub(name, mat=MAT_EXT, tile="GALV_WEATHERED"):
    """Closed thick-walled trapezoidal galvanized hopper tub."""
    bm = bmesh.new()
    t = 0.016
    # Local tub coords: x=-0.42 front lip .. +0.34 rear wall; z=0.0 bottom .. +0.30 rim
    outer_bot = [Vector((-0.24, -0.20, 0.0)), Vector((0.26, -0.20, 0.0)), Vector((0.26, 0.20, 0.0)), Vector((-0.24, 0.20, 0.0))]
    outer_top = [Vector((-0.46, -0.31, 0.30)), Vector((0.36, -0.28, 0.26)), Vector((0.36, 0.28, 0.26)), Vector((-0.46, 0.31, 0.30))]
    inner_bot = [Vector((-0.22, -0.18, t)), Vector((0.24, -0.18, t)), Vector((0.24, 0.18, t)), Vector((-0.22, 0.18, t))]
    inner_top = [Vector((-0.44, -0.29, 0.30)), Vector((0.34, -0.26, 0.26)), Vector((0.34, 0.26, 0.26)), Vector((-0.44, 0.29, 0.30))]

    ob = [bm.verts.new(p) for p in outer_bot]
    ot = [bm.verts.new(p) for p in outer_top]
    ib = [bm.verts.new(p) for p in inner_bot]
    it = [bm.verts.new(p) for p in inner_top]

    bm.faces.new(list(reversed(ob)))
    bm.faces.new(ib)
    for i in range(4):
        ni = (i + 1) % 4
        bm.faces.new((ob[i], ob[ni], ot[ni], ot[i]))
        bm.faces.new((it[i], it[ni], ib[ni], ib[i]))
        bm.faces.new((ot[i], ot[ni], it[ni], it[i]))

    obj = _recalc_and_make_obj(name, bm)
    return finalize_obj(obj, mat, tile, scale=0.88, smooth=False)


def build_wheelbarrow_mower(out_dir: str):
    clear_scene()
    objs = []

    # ---- Wheelbarrow (aligned along X, parked slightly toward +Y) ----
    wb_parts = []
    tub = _make_wheelbarrow_tub("WB_Tub")
    tub.location = Vector((-0.02, 0.0, 0.32))
    wb_parts.append(tub)
    # Rolled rim bead around tub top
    rim_pts = [(-0.46, -0.31, 0.62), (0.36, -0.28, 0.58), (0.36, 0.28, 0.58), (-0.46, 0.31, 0.62)]
    wb_parts.append(make_tube_path("WB_Rim", rim_pts, radius=0.012, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED", closed=True, smooth=False))
    # Residual garden dirt inside bottom of tub
    wb_parts.append(make_rock_or_lump("WB_Soil", (0.28, 0.20, 0.075), loc=(-0.02, 0.0, 0.41),
                                      mat=MAT_NAT, tile="SOIL_MULCH_DARK", seed=33, jitter=0.14, subdiv=1, flat_bottom=True))

    # Tubular handles + front nose loop + rubber grips
    for sy in (-1.0, 1.0):
        h_pts = [(-0.62, sy * 0.11, 0.175), (-0.28, sy * 0.16, 0.31), (0.32, sy * 0.24, 0.40), (0.72, sy * 0.26, 0.52)]
        wb_parts.append(make_tube_path(f"WB_Handle_{sy}", h_pts, radius=0.014, segs=6, mat=MAT_EXT, tile="CAST_IRON_DARK"))
        wb_parts.append(make_cyl(f"WB_Grip_{sy}", 0.021, 0.14, segs=6, loc=(0.66, sy * 0.255, 0.502),
                                 rot=(0.0, math.pi * 0.5 - 0.29, sy * 0.05), mat=MAT_EXT, tile="WOOD_SPOOL_RAW"))
        leg_pts = [(0.14, sy * 0.20, 0.33), (0.22, sy * 0.23, 0.011), (0.36, sy * 0.24, 0.38)]
        wb_parts.append(make_tube_path(f"WB_Leg_{sy}", leg_pts, radius=0.012, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
    wb_parts.append(make_rod("WB_FrontLoop", (-0.62, -0.11, 0.171), (-0.62, 0.11, 0.171), radius=0.013, segs=5, mat=MAT_EXT, tile="CAST_IRON_DARK"))
    wb_parts.append(make_rod("WB_LegCross", (0.22, -0.23, 0.09), (0.22, 0.23, 0.09), radius=0.010, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
    wb_parts.extend(make_wheel_spoked("WB_Wheel", (-0.54, 0.0, 0.171), 0.175, 0.044, 0.032, 0.075, spokes=0, axis="Y", maj_segs=14, min_segs=6))
    wb_parts.append(make_cyl("WB_WheelDisc", 0.125, 0.034, segs=12, loc=(-0.54, 0.0, 0.171), rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED"))
    wb_parts.append(make_rod("WB_Axle", (-0.54, -0.14, 0.171), (-0.54, 0.14, 0.171), radius=0.011, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))

    wb_xf = Matrix.Translation(Vector((0.0, 0.45, 0.0))) @ Euler((0.0, 0.0, 0.04), "XYZ").to_matrix().to_4x4()
    apply_group_transform(wb_parts, wb_xf)
    objs.extend(wb_parts)

    lm_parts = []
    lm_parts.append(make_box("LM_Deck", (0.52, 0.44, 0.11), (0.0, 0.0, 0.125), mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.022, segs=1))
    lm_parts.append(make_box("LM_DeckFront", (0.14, 0.38, 0.085), (-0.28, 0.0, 0.11), mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.016, segs=1))
    lm_parts.append(make_cyl("LM_Motor", 0.125, 0.15, segs=10, loc=(-0.03, 0.0, 0.245), r2=0.105, mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.012))
    lm_parts.append(make_cyl("LM_Starter", 0.055, 0.035, segs=8, loc=(-0.03, 0.0, 0.33), mat=MAT_EXT, tile="GALV_WEATHERED"))
    for sx, xw, rw in ((-1, -0.22, 0.072), (1, 0.18, 0.092)):
        for sy in (-1, 1):
            lm_parts.append(make_cyl(f"LM_W_{sx}_{sy}", rw, 0.044, segs=10, loc=(xw, sy * 0.245, rw),
                                     rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.005))
            lm_parts.append(make_cyl(f"LM_Hub_{sx}_{sy}", rw * 0.42, 0.050, segs=6, loc=(xw, sy * 0.245, rw),
                                     rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="GALV_WEATHERED"))
    lm_parts.append(make_box("LM_Catcher", (0.34, 0.34, 0.26), (0.36, 0.0, 0.27), rot=(0, -0.18, 0),
                             mat=MAT_EXT, tile="GARDEN_GREEN_PVC", bevel=0.020, segs=1))
    lm_parts.append(make_box("LM_Chute", (0.14, 0.36, 0.06), (0.24, 0.0, 0.29), rot=(0, -0.42, 0),
                             mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.006))
    hb_pts = [(0.16, -0.18, 0.20), (0.38, -0.19, 0.54), (0.64, -0.19, 0.865),
              (0.64, 0.19, 0.865), (0.38, 0.19, 0.54), (0.16, 0.18, 0.20)]
    lm_parts.append(make_tube_path("LM_Handle", hb_pts, radius=0.012, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
    lm_parts.append(make_cyl("LM_GripBar", 0.018, 0.30, segs=6, loc=(0.64, 0.0, 0.865), rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK"))

    lm_xf = Matrix.Translation(Vector((-0.02, -0.45, 0.0))) @ Euler((0.0, 0.0, -0.08), "XYZ").to_matrix().to_4x4()
    apply_group_transform(lm_parts, lm_xf)
    objs.extend(lm_parts)

    return export_prop(objs, out_dir, "Prop_WheelbarrowMower_V5")


# ---------------------------------------------------------------------------
# 6. Prop_GardenPlanterCluster_V5 (B 1.15 x T 0.78 x H 0.72 m)
# ---------------------------------------------------------------------------

def _make_terracotta_pot(name, r_bot, r_top, h, loc, rot=(0, 0, 0), tile="TERRACOTTA_CLAY", mat=MAT_EXT, segs=18):
    prof = [
        (0.0, 0.0), (r_bot, 0.0), (r_bot + 0.012, 0.025),
        (r_top * 0.96, h - 0.055), (r_top * 1.07, h - 0.050),
        (r_top * 1.07, h), (r_top * 0.90, h), (r_top * 0.86, h - 0.06),
        (r_bot * 0.80, 0.045), (0.0, 0.045),
    ]
    return make_lathe(name, prof, segs=segs, loc=loc, rot=rot, mat=mat, tile=tile, smooth=True)


def build_garden_planter_cluster(out_dir: str):
    clear_scene()
    objs = []
    rng = random.Random(606)

    # Pot 1: Large terracotta pot + saucer + organic autumn shrub (arching leaf blades + layered foliage)
    p1 = Vector((-0.24, 0.08, 0.0))
    objs.append(make_cyl("Saucer1", 0.21, 0.028, segs=12, loc=(p1.x, p1.y, 0.014), r2=0.23, mat=MAT_EXT, tile="TERRACOTTA_CLAY"))
    objs.append(_make_terracotta_pot("Pot1", 0.145, 0.210, 0.34, p1 + Vector((0, 0, 0.024)), segs=16))
    objs.append(make_rock_or_lump("Soil1", (0.195, 0.195, 0.045), loc=p1 + Vector((0, 0, 0.315)),
                                  mat=MAT_NAT, tile="SOIL_MULCH_DARK", seed=61, jitter=0.10, subdiv=1, flat_bottom=True))
    # Woody branching stems + layered autumn leaf sprays (soft natural bush crown, ~0.70m total height)
    for i in range(6):
        a = i * (2.0 * math.pi / 6.0) + rng.uniform(-0.22, 0.22)
        p_base = p1 + Vector((math.cos(a) * 0.025, math.sin(a) * 0.025, 0.325))
        p_mid = p1 + Vector((math.cos(a) * rng.uniform(0.055, 0.095), math.sin(a) * rng.uniform(0.055, 0.095), rng.uniform(0.46, 0.52)))
        p_tip = p_mid + Vector((math.cos(a) * rng.uniform(0.045, 0.075), math.sin(a) * rng.uniform(0.045, 0.075), rng.uniform(0.07, 0.11)))
        objs.append(make_tube_path(f"Stem1_{i}", [p_base, p_mid, p_tip], radius=0.010, segs=4, mat=MAT_NAT, tile="BARK_FALLEN_OAK"))
        # Trio of overlapping arched leaf blades fanning from each branch tip
        for k, da in enumerate((-0.55, 0.0, 0.55)):
            objs.append(make_blade_ribbon(
                f"Leaf1_{i}_{k}", p_mid + Vector((0, 0, 0.025 if k == 1 else 0.0)), (math.cos(a + da), math.sin(a + da)),
                length=rng.uniform(0.18, 0.25) if k == 1 else rng.uniform(0.15, 0.21),
                width=rng.uniform(0.042, 0.058),
                arch=rng.uniform(0.08, 0.14), twist=rng.uniform(-0.04, 0.04),
                mat=MAT_NAT, tile="MOSS_THICK_AUTUMN", segs=3,
            ))
    # Inner compact evergreen/autumn crown cushion nestled between the branches
    objs.append(make_rock_or_lump("Foliage1_Core", (0.145, 0.135, 0.085), loc=p1 + Vector((0.0, 0.0, 0.555)),
                                  mat=MAT_NAT, tile="MOSS_THICK_AUTUMN", seed=79, jitter=0.30, subdiv=1, smooth=True))
    objs.append(make_rock_or_lump("Foliage1_Crown", (0.105, 0.095, 0.060), loc=p1 + Vector((0.01, -0.01, 0.635)),
                                  mat=MAT_NAT, tile="MOSS_THICK_AUTUMN", seed=81, jitter=0.30, subdiv=1, smooth=True))

    # Pot 2: Square weathered granite-stone planter box with arched autumn ornamental grass
    p2 = Vector((0.28, 0.12, 0.0))
    objs.append(make_box("Pot2_Base", (0.31, 0.31, 0.045), p2 + Vector((0, 0, 0.0225)), rot=(0, 0, 0.16),
                         mat=MAT_NAT, tile="BOULDER_GRANITE_MOSS", bevel=0.008))
    objs.append(make_box("Pot2_Body", (0.35, 0.35, 0.25), p2 + Vector((0, 0, 0.165)), rot=(0, 0, 0.16),
                         mat=MAT_NAT, tile="BOULDER_GRANITE_MOSS", bevel=0.010))
    objs.append(make_box("Pot2_Rim", (0.39, 0.39, 0.042), p2 + Vector((0, 0, 0.288)), rot=(0, 0, 0.16),
                         mat=MAT_NAT, tile="BOULDER_SLATE_LICHEN", bevel=0.008))
    objs.append(make_box("Soil2", (0.32, 0.32, 0.045), p2 + Vector((0, 0, 0.295)), rot=(0, 0, 0.16),
                         mat=MAT_NAT, tile="SOIL_MULCH_DARK", bevel=0.006))
    for i in range(11):
        a = i * (2.0 * math.pi / 11.0) + rng.uniform(-0.18, 0.18)
        rr = rng.uniform(0.01, 0.10)
        bpt = p2 + Vector((math.cos(a) * rr, math.sin(a) * rr, 0.305))
        objs.append(make_blade_ribbon(
            f"Grass2_{i}", bpt, (math.cos(a), math.sin(a)),
            length=rng.uniform(0.24, 0.39), width=rng.uniform(0.026, 0.040),
            arch=rng.uniform(0.09, 0.19), twist=rng.uniform(-0.04, 0.04),
            mat=MAT_NAT, tile="MOSS_THICK_AUTUMN", segs=3,
        ))

    # Pot 3: Smaller low terracotta bowl tucked in front, with moss cushion & low dried grass tufts
    p3 = Vector((0.06, -0.22, 0.0))
    objs.append(_make_terracotta_pot("Pot3", 0.105, 0.155, 0.21, p3, rot=(0.03, -0.02, 0.4), segs=14))
    objs.append(make_rock_or_lump("Soil3", (0.140, 0.140, 0.035), loc=p3 + Vector((0, 0, 0.178)),
                                  mat=MAT_NAT, tile="SOIL_MULCH_DARK", seed=82, jitter=0.10, subdiv=1, flat_bottom=True))
    objs.append(make_rock_or_lump("Moss3", (0.112, 0.104, 0.032), loc=p3 + Vector((0.01, -0.01, 0.205)),
                                  mat=MAT_NAT, tile="MOSS_THICK_AUTUMN", seed=83, jitter=0.25, subdiv=1, smooth=True))
    for i in range(6):
        a = i * (2.0 * math.pi / 6.0) + 0.3
        bpt = p3 + Vector((math.cos(a) * 0.04, math.sin(a) * 0.04, 0.200))
        objs.append(make_blade_ribbon(
            f"Grass3_{i}", bpt, (math.cos(a), math.sin(a)),
            length=rng.uniform(0.14, 0.22), width=0.026, arch=0.08, twist=0.02,
            mat=MAT_NAT, tile="MOSS_THICK_AUTUMN", segs=3,
        ))

    return export_prop(objs, out_dir, "Prop_GardenPlanterCluster_V5")


# ---------------------------------------------------------------------------
# 7. Prop_ComposterBin_V5 (B 0.96 x T 0.96 x H 0.86 m)
# ---------------------------------------------------------------------------

def build_composter_bin(out_dir: str):
    clear_scene()
    objs = []
    half = 0.445
    post_h = 0.86
    # 4 corner posts
    for ix, sx in enumerate((-1, 1)):
        for iy, sy in enumerate((-1, 1)):
            objs.append(make_box(f"Post_{ix}_{iy}", (0.068, 0.068, post_h), (sx * half, sy * half, post_h * 0.5),
                                 mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.005))
            objs.append(make_box(f"PostCap_{ix}_{iy}", (0.074, 0.074, 0.020), (sx * half, sy * half, post_h - 0.008),
                                 mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.004))

    # 4 horizontal slatted walls with realistic gaps
    slat_zs = [0.11, 0.31, 0.51, 0.71]
    slat_w = 0.96
    slat_h = 0.135
    slat_t = 0.026
    for ti, z in enumerate(slat_zs):
        # Back (+Y)
        objs.append(make_box(f"Slat_B_{ti}", (slat_w, slat_t, slat_h), (0.0, half + 0.032, z),
                             rot=(0, 0.012 * (ti % 2 - 0.5), 0), mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.004))
        # Left (-X) & Right (+X)
        objs.append(make_box(f"Slat_L_{ti}", (slat_t, slat_w, slat_h), (-half - 0.032, 0.0, z),
                             mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.004))
        objs.append(make_box(f"Slat_R_{ti}", (slat_t, slat_w, slat_h), (half + 0.032, 0.0, z),
                             mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.004))
        # Front (-Y): make top slat slightly skewed/ajar for authentic lived-in detail
        if ti == 3:
            objs.append(make_box("Slat_F_TopAjar", (slat_w - 0.02, slat_t, slat_h), (0.01, -half - 0.048, z - 0.018),
                                 rot=(0.06, -0.055, -0.05), mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.004))
        else:
            objs.append(make_box(f"Slat_F_{ti}", (slat_w, slat_t, slat_h), (0.0, -half - 0.032, z),
                                 mat=MAT_EXT, tile="WOOD_SPOOL_RAW", bevel=0.004))

    # Rich dark organic compost / autumn leaf heap inside (visible through gaps & from above)
    objs.append(make_box("CompostCore", (0.86, 0.86, 0.44), (0.0, 0.0, 0.22), mat=MAT_NAT, tile="SOIL_MULCH_DARK", bevel=0.04))
    objs.append(make_rock_or_lump("CompostMound", (0.43, 0.43, 0.26), loc=(0.0, 0.04, 0.46),
                                  mat=MAT_NAT, tile="SOIL_MULCH_DARK", seed=91, jitter=0.14, subdiv=2, flat_bottom=True))
    # Subtle humus/moss patches & 2 dead twigs protruding from pile
    objs.append(make_rock_or_lump("HumusMoss_A", (0.24, 0.19, 0.032), loc=(-0.15, -0.05, 0.655),
                                  mat=MAT_NAT, tile="MOSS_THICK_AUTUMN", seed=92, jitter=0.24, subdiv=1, smooth=True))
    objs.append(make_rock_or_lump("HumusMoss_B", (0.21, 0.17, 0.028), loc=(0.18, 0.11, 0.640),
                                  mat=MAT_NAT, tile="MOSS_THICK_AUTUMN", seed=93, jitter=0.24, subdiv=1, smooth=True))
    objs.append(make_rod("Twig_A", (-0.08, 0.05, 0.64), (-0.28, -0.18, 0.78), radius=0.011, segs=5, mat=MAT_NAT, tile="BARK_FALLEN_OAK"))
    objs.append(make_rod("Twig_B", (0.06, -0.04, 0.62), (0.24, -0.22, 0.75), radius=0.009, segs=5, mat=MAT_NAT, tile="BARK_FALLEN_OAK"))

    return export_prop(objs, out_dir, "Prop_ComposterBin_V5")


# ---------------------------------------------------------------------------
# 8. Prop_BicycleAbandoned_V5 (L 1.75 x B 0.58 x H 1.04 m — German Tourenrad)
# ---------------------------------------------------------------------------

def build_bicycle_abandoned(out_dir: str):
    clear_scene()
    objs = []

    wheel_r = 0.340
    tire_r = 0.022
    rear_hub = Vector((-0.54, 0.0, wheel_r))
    front_hub = Vector((0.54, 0.0, wheel_r))
    bb = Vector((-0.10, 0.0, 0.295))        # bottom bracket
    seat_top = Vector((-0.26, 0.0, 0.785))  # top of seat tube
    head_bot = Vector((0.36, 0.0, 0.615))
    head_top = Vector((0.31, 0.0, 0.785))

    objs.extend(make_wheel_spoked("RearWheel", rear_hub, wheel_r, tire_r, 0.032, 0.072, spokes=8, axis="Y", maj_segs=18, min_segs=6))
    objs.extend(make_wheel_spoked("FrontWheel", front_hub, wheel_r, tire_r, 0.026, 0.062, spokes=8, axis="Y", maj_segs=18, min_segs=6))

    for fname, hub, a0, a1 in (("RearFender", rear_hub, 10, 175), ("FrontFender", front_hub, 5, 160)):
        fpts = []
        for s in range(6):
            ang = math.radians(a0 + (a1 - a0) * (s / 5.0))
            fpts.append(hub + Vector((math.cos(ang) * (wheel_r + 0.018), 0.0, math.sin(ang) * (wheel_r + 0.018))))
        objs.append(make_tube_path(fname, fpts, radius=0.022, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED", smooth=True))

    frame_tile = "DB_RAIL_SLATE"
    objs.append(make_rod("SeatTube", bb, seat_top, radius=0.016, segs=6, mat=MAT_EXT, tile=frame_tile))
    objs.append(make_rod("DownTube", bb, head_bot, radius=0.017, segs=6, mat=MAT_EXT, tile=frame_tile))
    objs.append(make_rod("TopTube", seat_top + Vector((0.0, 0, -0.04)), head_top + Vector((0.0, 0, -0.02)), radius=0.015, segs=6, mat=MAT_EXT, tile=frame_tile))
    objs.append(make_rod("HeadTube", head_bot + Vector((0.01, 0, -0.015)), head_top + Vector((-0.01, 0, 0.015)), radius=0.020, segs=6, mat=MAT_EXT, tile=frame_tile))
    objs.append(make_cyl("BB_Shell", 0.026, 0.082, segs=8, loc=bb, rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK"))

    for sy in (-1.0, 1.0):
        objs.append(make_rod(f"ChainStay_{sy}", bb + Vector((0, sy * 0.032, 0)), rear_hub + Vector((0, sy * 0.042, 0)), radius=0.010, segs=4, mat=MAT_EXT, tile=frame_tile))
        objs.append(make_rod(f"SeatStay_{sy}", seat_top + Vector((0.01, sy * 0.018, -0.04)), rear_hub + Vector((0, sy * 0.042, 0.01)), radius=0.009, segs=4, mat=MAT_EXT, tile=frame_tile))
        objs.append(make_rod(f"Fork_{sy}", head_bot + Vector((0.0, sy * 0.030, -0.01)), front_hub + Vector((0.0, sy * 0.038, 0.0)), radius=0.012, segs=5, mat=MAT_EXT, tile=frame_tile))

    saddle_pos = seat_top + Vector((-0.042, 0.0, 0.12))
    objs.append(make_rod("SeatPost", seat_top, saddle_pos, radius=0.013, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_box("SaddleRear", (0.16, 0.165, 0.048), saddle_pos + Vector((-0.05, 0.0, 0.022)), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.016, segs=1))
    objs.append(make_box("SaddleNose", (0.14, 0.068, 0.038), saddle_pos + Vector((0.055, 0.0, 0.020)), rot=(0, -0.06, 0), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.012, segs=1))

    stem_top = head_top + Vector((-0.052, 0.0, 0.215))
    objs.append(make_tube_path("Stem", [head_top, head_top + Vector((-0.038, 0, 0.195)), stem_top + Vector((0.045, 0, 0.0))], radius=0.013, segs=6, mat=MAT_EXT, tile="GALV_WEATHERED"))
    hb_center = stem_top + Vector((0.045, 0.0, 0.0))
    hb_pts = [
        hb_center + Vector((-0.14, -0.255, 0.025)),
        hb_center + Vector((-0.02, -0.20, 0.020)),
        hb_center + Vector((0.0, -0.08, 0.0)),
        hb_center + Vector((0.0, 0.08, 0.0)),
        hb_center + Vector((-0.02, 0.20, 0.020)),
        hb_center + Vector((-0.14, 0.255, 0.025)),
    ]
    objs.append(make_tube_path("Handlebar", hb_pts, radius=0.012, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
    for sy in (-1.0, 1.0):
        objs.append(make_cyl(f"Grip_{sy}", 0.018, 0.110, segs=6, loc=hb_center + Vector((-0.105, sy * 0.24, 0.024)),
                             rot=(math.pi * 0.5, 0.0, sy * 0.42), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    objs.append(make_cyl("Headlight", 0.030, 0.068, segs=8, loc=head_bot + Vector((0.075, 0, 0.02)), rot=(0, math.pi * 0.5, 0), mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_cyl("Bell", 0.024, 0.022, segs=8, loc=hb_center + Vector((-0.01, 0.12, 0.028)), mat=MAT_EXT, tile="GALV_WEATHERED"))

    objs.append(make_box("ChainGuard", (0.46, 0.032, 0.13), (-0.31, -0.062, 0.315), rot=(0, 0.09, 0), mat=MAT_EXT, tile="GALV_WEATHERED", bevel=0.010, segs=1))
    objs.append(make_cyl("ChainRing", 0.088, 0.018, segs=10, loc=bb + Vector((0, -0.052, 0)), rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK"))
    for sy, dx, dz in ((-1.0, 0.11, -0.10), (1.0, -0.11, 0.10)):
        crank_end = bb + Vector((dx, sy * 0.068, dz))
        objs.append(make_rod(f"Crank_{sy}", bb + Vector((0, sy * 0.056, 0)), crank_end, radius=0.010, segs=4, mat=MAT_EXT, tile="GALV_WEATHERED"))
        objs.append(make_box(f"Pedal_{sy}", (0.088, 0.070, 0.024), crank_end + Vector((0, sy * 0.045, 0)), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))

    rack_z = 0.725
    for sy in (-1.0, 1.0):
        objs.append(make_rod(f"RackSide_{sy}", (-0.32, sy * 0.075, rack_z), (-0.75, sy * 0.072, rack_z), radius=0.007, segs=4, mat=MAT_EXT, tile="GALV_WEATHERED"))
        objs.append(make_rod(f"RackStay_{sy}", (-0.68, sy * 0.070, rack_z), rear_hub + Vector((0, sy * 0.052, 0)), radius=0.006, segs=4, mat=MAT_EXT, tile="GALV_WEATHERED"))
    for rx in (-0.36, -0.54, -0.74):
        objs.append(make_rod(f"RackBar_{rx:.2f}", (rx, -0.074, rack_z), (rx, 0.074, rack_z), radius=0.006, segs=4, mat=MAT_EXT, tile="GALV_WEATHERED"))
    objs.append(make_box("RearReflector", (0.026, 0.052, 0.042), (-0.76, 0.0, rack_z - 0.01), mat=MAT_EXT, tile="HYDRANT_SIGNAL_RED", bevel=0.003))

    objs.append(make_rod("Kickstand", bb + Vector((-0.05, -0.035, -0.02)), bb + Vector((-0.14, -0.14, -0.272)), radius=0.008, segs=5, mat=MAT_EXT, tile="CAST_IRON_DARK"))

    lean = Euler((0.10, 0.0, 0.0), "XYZ").to_matrix().to_4x4()
    apply_group_transform(objs, lean)

    return export_prop(objs, out_dir, "Prop_BicycleAbandoned_V5")


# ---------------------------------------------------------------------------
# 9. Prop_KiddiePoolToys_V5 (B 1.55 x T 1.35 x H 0.36 m — height <= 0.38m!)
# ---------------------------------------------------------------------------

def build_kiddie_pool_toys(out_dir: str):
    clear_scene()
    objs = []

    # ---- Deflated round inflatable kiddie pool (~Ø 1.08m, H ~0.18m) ----
    pool_c = Vector((-0.20, 0.06, 0.0))

    def pool_warp(p, u, v):
        # Asymmetric collapse: sag deeply on the (-X, -Y) side, slightly fuller opposite
        collapse = 0.55 + 0.45 * math.sin(u + 1.1)
        radial_pinch = 1.0 + 0.075 * math.sin(u * 3.0 + 0.4) - 0.04 * (1.0 - collapse)
        p.x *= radial_pinch
        p.y *= radial_pinch
        p.z = max(0.010, p.z * (0.48 + 0.56 * collapse) + 0.016 * math.sin(u * 4.0) * (0.5 + 0.5 * math.sin(v)))
        return p

    # Slumped vinyl floor disc
    floor_prof = [(0.0, 0.005), (0.24, 0.012), (0.44, 0.022), (0.51, 0.036), (0.51, 0.010), (0.0, 0.0)]
    objs.append(make_lathe("PoolFloor", floor_prof, segs=18, loc=pool_c, mat=MAT_NAT, tile="PLAYGROUND_BLUE", smooth=True,
                           warp_fn=lambda p, a, pi: Vector((p.x * (1.0 + 0.055 * math.sin(a * 3.0 + 0.4)),
                                                            p.y * (1.0 + 0.055 * math.sin(a * 3.0 + 0.4)), p.z))))
    objs.append(make_torus("PoolRingLow", 0.485, 0.062, maj_segs=20, min_segs=6,
                           loc=pool_c + Vector((0, 0, 0.058)), mat=MAT_NAT, tile="PLAYGROUND_BLUE", warp_fn=pool_warp))

    def top_ring_warp(p, u, v):
        collapse = 0.35 + 0.65 * math.sin(u + 0.8)
        inward = 1.0 - 0.095 * (1.0 - collapse) + 0.06 * math.cos(u * 2.0 - 0.6)
        p.x *= inward
        p.y *= inward
        p.z = p.z * (0.52 + 0.48 * collapse) - 0.055 * (1.0 - collapse)
        return p

    objs.append(make_torus("PoolRingTop", 0.478, 0.056, maj_segs=20, min_segs=6,
                           loc=pool_c + Vector((0.01, 0.0, 0.145)), mat=MAT_EXT, tile="GRIT_BIN_YELLOW", warp_fn=top_ring_warp))

    bkt_xf = Matrix.Translation(Vector((0.46, -0.34, 0.114))) @ Euler((1.42, 0.15, -0.82), "XYZ").to_matrix().to_4x4()
    bkt_prof = [
        (0.0, 0.0), (0.072, 0.0), (0.105, 0.190), (0.114, 0.195),
        (0.114, 0.208), (0.096, 0.208), (0.066, 0.016), (0.0, 0.016),
    ]
    bkt = make_lathe("KidsBucket", bkt_prof, segs=14, mat=MAT_NAT, tile="PLAYGROUND_RED", smooth=True)
    bkt_h = make_tube_path("BucketHandle", [(-0.108, 0.0, 0.188), (-0.112, -0.10, 0.125), (0.0, -0.145, 0.090), (0.112, -0.10, 0.125), (0.108, 0.0, 0.188)],
                           radius=0.006, segs=4, mat=MAT_EXT, tile="GRIT_BIN_YELLOW")
    apply_group_transform([bkt, bkt_h], bkt_xf)
    objs.extend([bkt, bkt_h])

    objs.append(make_rod("ShovelShaft", (0.28, -0.50, 0.018), (0.48, -0.56, 0.018), radius=0.010, segs=5, mat=MAT_EXT, tile="GRIT_BIN_YELLOW"))
    objs.append(make_box("ShovelBlade", (0.105, 0.075, 0.014), (0.23, -0.485, 0.014), rot=(0, 0, -0.29),
                         mat=MAT_EXT, tile="GRIT_BIN_YELLOW", bevel=0.004))

    tri_parts = []
    tri_parts.extend(make_wheel_spoked("Tri_FW", (0.20, 0.0, 0.108), 0.108, 0.024, 0.022, 0.044, spokes=0, axis="Y", maj_segs=14, min_segs=5))
    tri_parts.append(make_cyl("Tri_FW_Disc", 0.084, 0.026, segs=12, loc=(0.20, 0.0, 0.108), rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="GRIT_BIN_YELLOW"))
    for sy in (-1, 1):
        tri_parts.append(make_rod(f"Tri_Crank_{sy}", (0.20, sy * 0.026, 0.108), (0.20 + sy * 0.042, sy * 0.062, 0.108 - sy * 0.028), radius=0.007, segs=4, mat=MAT_EXT, tile="GALV_WEATHERED"))
        tri_parts.append(make_box(f"Tri_Ped_{sy}", (0.044, 0.036, 0.015), (0.20 + sy * 0.042, sy * 0.082, 0.108 - sy * 0.028), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.0))
    tri_parts.append(make_rod("Tri_RAxle", (-0.17, -0.145, 0.062), (-0.17, 0.145, 0.062), radius=0.009, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
    for sy in (-1, 1):
        tri_parts.append(make_cyl(f"Tri_RW_{sy}", 0.062, 0.032, segs=12, loc=(-0.17, sy * 0.130, 0.062), rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK", bevel=0.005))
        tri_parts.append(make_cyl(f"Tri_RHub_{sy}", 0.034, 0.038, segs=8, loc=(-0.17, sy * 0.130, 0.062), rot=(math.pi * 0.5, 0, 0), mat=MAT_NAT, tile="PLAYGROUND_RED"))
    tri_parts.append(make_tube_path("Tri_Frame", [(0.15, 0, 0.285), (0.04, 0, 0.23), (-0.10, 0, 0.145), (-0.17, 0, 0.07)], radius=0.015, segs=5, mat=MAT_NAT, tile="PLAYGROUND_RED"))
    for sy in (-1, 1):
        tri_parts.append(make_rod(f"Tri_Fork_{sy}", (0.15, sy * 0.022, 0.28), (0.20, sy * 0.032, 0.108), radius=0.010, segs=5, mat=MAT_NAT, tile="PLAYGROUND_RED"))
    tri_parts.append(make_box("Tri_Seat", (0.135, 0.125, 0.032), (-0.08, 0.0, 0.215), mat=MAT_EXT, tile="GRIT_BIN_YELLOW", bevel=0.008))
    tri_parts.append(make_rod("Tri_SeatPost", (-0.08, 0, 0.155), (-0.08, 0, 0.205), radius=0.010, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
    tri_parts.append(make_rod("Tri_Stem", (0.15, 0, 0.28), (0.135, 0, 0.395), radius=0.011, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
    tri_parts.append(make_rod("Tri_Bar", (0.12, -0.135, 0.400), (0.12, 0.135, 0.400), radius=0.010, segs=5, mat=MAT_EXT, tile="GALV_WEATHERED"))
    for sy in (-1, 1):
        tri_parts.append(make_cyl(f"Tri_Grip_{sy}", 0.015, 0.064, segs=6, loc=(0.12, sy * 0.130, 0.400), rot=(math.pi * 0.5, 0, 0), mat=MAT_EXT, tile="CAST_IRON_DARK"))

    tri_xf = Matrix.Translation(Vector((0.50, 0.28, 0.165))) @ Euler((1.50, 0.06, -0.58), "XYZ").to_matrix().to_4x4()
    apply_group_transform(tri_parts, tri_xf)
    objs.extend(tri_parts)

    return export_prop(objs, out_dir, "Prop_KiddiePoolToys_V5")


# ---------------------------------------------------------------------------
# Registry & Look-Dev Contact Sheet
# ---------------------------------------------------------------------------

ASSET_BUILDERS = {
    "Prop_GardenGrill_V5": build_garden_grill,
    "Prop_RotaryClothesline_V5": build_rotary_clothesline,
    "Prop_RainBarrel_V5": build_rain_barrel,
    "Prop_PatioTableUmbrella_V5": build_patio_table_umbrella,
    "Prop_WheelbarrowMower_V5": build_wheelbarrow_mower,
    "Prop_GardenPlanterCluster_V5": build_garden_planter_cluster,
    "Prop_ComposterBin_V5": build_composter_bin,
    "Prop_BicycleAbandoned_V5": build_bicycle_abandoned,
    "Prop_KiddiePoolToys_V5": build_kiddie_pool_toys,
}


def render_garden_lookdev(out_dir=DEFAULT_OUT, out_png=None):
    items = [
        {"fbx": os.path.join(out_dir, "Prop_GardenGrill_V5.fbx"), "label": "GardenGrill", "yaw_deg": 34, "pitch_deg": 24, "dist_mul": 3.30},
        {"fbx": os.path.join(out_dir, "Prop_RotaryClothesline_V5.fbx"), "label": "RotaryClothesline", "yaw_deg": 30, "pitch_deg": 20, "dist_mul": 3.15},
        {"fbx": os.path.join(out_dir, "Prop_RainBarrel_V5.fbx"), "label": "RainBarrel", "yaw_deg": 32, "pitch_deg": 22, "dist_mul": 3.35},
        {"fbx": os.path.join(out_dir, "Prop_PatioTableUmbrella_V5.fbx"), "label": "PatioTableUmbrella", "yaw_deg": 38, "pitch_deg": 22, "dist_mul": 3.30},
        {"fbx": os.path.join(out_dir, "Prop_WheelbarrowMower_V5.fbx"), "label": "WheelbarrowMower", "yaw_deg": 36, "pitch_deg": 26, "dist_mul": 3.10},
        {"fbx": os.path.join(out_dir, "Prop_GardenPlanterCluster_V5.fbx"), "label": "PlanterCluster", "yaw_deg": 30, "pitch_deg": 28, "dist_mul": 3.05},
        {"fbx": os.path.join(out_dir, "Prop_ComposterBin_V5.fbx"), "label": "ComposterBin", "yaw_deg": 34, "pitch_deg": 28, "dist_mul": 3.10},
        {"fbx": os.path.join(out_dir, "Prop_BicycleAbandoned_V5.fbx"), "label": "BicycleAbandoned", "yaw_deg": 24, "pitch_deg": 18, "dist_mul": 3.00},
        {"fbx": os.path.join(out_dir, "Prop_KiddiePoolToys_V5.fbx"), "label": "KiddiePoolToys", "yaw_deg": 30, "pitch_deg": 38, "dist_mul": 2.95},
    ]
    if out_png is None:
        out_png = os.path.join(REPO_ROOT, "Temp", "lookdev_02_garden_v5.png")
    baker.render_lookdev_sheet_v5(items, out_png, cols=3, cell_w=560, cell_h=390, samples=20)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=DEFAULT_OUT)
    parser.add_argument("--all", action="store_true")
    parser.add_argument("--lookdev", action="store_true")
    parser.add_argument("--lookdev-out", default=None)
    parser.add_argument("--only", nargs="*", default=[])
    args, _ = parser.parse_known_args(argv)

    os.makedirs(args.out, exist_ok=True)
    if args.only:
        targets = [k.removesuffix(".fbx") for k in args.only]
    elif args.all or not args.lookdev:
        targets = list(ASSET_BUILDERS.keys())
    else:
        targets = []

    tri_summary = []
    for key in targets:
        if key not in ASSET_BUILDERS:
            raise ValueError(f"Unknown garden V5 prop '{key}'.")
        tris = ASSET_BUILDERS[key](args.out)
        tri_summary.append((key, tris))

    if tri_summary:
        counts = [t for _, t in tri_summary]
        print(f"[GARDEN V5] Exported {len(tri_summary)}/{len(ASSET_BUILDERS)} props -> {args.out} "
              f"(min={min(counts)}, max={max(counts)}, avg={sum(counts)/len(counts):.0f})")
    if args.lookdev:
        render_garden_lookdev(args.out, out_png=args.lookdev_out)


if __name__ == "__main__":
    main()
