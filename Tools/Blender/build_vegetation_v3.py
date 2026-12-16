"""
ZSE Map Pipeline v3 (AP 2) — Blender 5.0 Alpha-Cutout Vegetation Builder
Replaces low-poly icosphere blob trees and untextured triangle grass with
semi-realistic Clean-Gritty Stylized PBR vegetation:
  - Branching trunks & limbs with real cylindrical bark UVs (Mat_Bark_OakDark, Mat_Bark_Birch, Mat_Bark_Pine)
  - Curved cupped alpha-cutout branch/leaf cards mapped to 2K T_Foliage_AutumnBranchAtlas (2x2 quadrants)
  - Spherical outward-blended custom vertex normals for soft volumetric canopy lighting
  - Vertex colors: R = wind sway weight (0 at roots/trunk, 1 at branch/blade tips), G = vertical root-to-tip factor
  - Real Unity LOD0 / LOD1 / LOD2 sub-meshes for all trees

Run via:
  blender --background --python Tools/Blender/build_vegetation_v3.py -- Assets/_Project/Art/Models/Environment/V2
"""

import math
import os
import random
import sys
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

sys.path.insert(0, os.path.dirname(__file__))
import build_suburb_environment as env

# UV quadrants in 2x2 atlas (with 0.015 inset margin to eliminate cross-quadrant mip bleed)
QUAD_TL = (0.015, 0.515, 0.485, 0.985)  # Oak / Grass
QUAD_TR = (0.515, 0.515, 0.985, 0.985)  # Birch / WildGrass
QUAD_BL = (0.015, 0.015, 0.485, 0.485)  # Spruce / Fern
QUAD_BR = (0.515, 0.015, 0.985, 0.485)  # Bush / Weeds


def ensure_material(name):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    return mat


def get_mat_index(obj, mat_name):
    mat = ensure_material(mat_name)
    for i, m in enumerate(obj.data.materials):
        if m == mat:
            return i
    obj.data.materials.append(mat)
    return len(obj.data.materials) - 1


def build_bark_limb_mesh(bm, uv_layer, col_layer, mat_idx, p0, p1, r0, r1, segs=7, rings=3, uv_v_start=0.0, wind_w0=0.0, wind_w1=0.05):
    """Creates a smooth tapered branch cylinder with cylindrical bark UVs and vertex color wind weights."""
    v0 = Vector(p0)
    v1 = Vector(p1)
    dv = v1 - v0
    length = dv.length
    if length < 1e-4:
        return uv_v_start

    axis = dv.normalized()
    up_ref = Vector((0, 0, 1)) if abs(axis.z) < 0.92 else Vector((1, 0, 0))
    side_u = axis.cross(up_ref).normalized()
    side_v = axis.cross(side_u).normalized()

    ring_verts = []
    for ri in range(rings + 1):
        t = ri / float(rings)
        center = v0.lerp(v1, t)
        rad = r0 + (r1 - r0) * t
        # Subtle organic bow
        bow = math.sin(t * math.pi) * length * 0.03
        center = center + side_u * bow
        row = []
        for si in range(segs):
            ang = (si / float(segs)) * math.pi * 2.0
            dir_v = side_u * math.cos(ang) + side_v * math.sin(ang)
            v = bm.verts.new(center + dir_v * rad)
            row.append(v)
        ring_verts.append((t, row))

    v_scale = length / max(0.35, (r0 + r1) * math.pi)
    for ri in range(rings):
        t0, row0 = ring_verts[ri]
        t1, row1 = ring_verts[ri + 1]
        v_coord0 = uv_v_start + t0 * v_scale
        v_coord1 = uv_v_start + t1 * v_scale
        w0 = wind_w0 + (wind_w1 - wind_w0) * t0
        w1 = wind_w0 + (wind_w1 - wind_w0) * t1

        for si in range(segs):
            si_next = (si + 1) % segs
            u0 = si / float(segs)
            u1 = (si + 1) / float(segs)
            f = bm.faces.new((row0[si], row0[si_next], row1[si_next], row1[si]))
            f.material_index = mat_idx
            f.smooth = True
            uvs = ((u0, v_coord0), (u1, v_coord0), (u1, v_coord1), (u0, v_coord1))
            ws = (w0, w0, w1, w1)
            for loop, uv, w in zip(f.loops, uvs, ws):
                loop[uv_layer].uv = uv
                loop[col_layer] = (w, 1.0, 0.0, 1.0)

    return uv_v_start + v_scale


def add_cupped_leaf_card(bm, uv_layer, col_layer, mat_idx, center, rot_euler, width, height, uv_quad, cup_depth=0.18, wind_base=0.45, wind_tip=1.0, root_g_bottom=1.0, root_g_top=1.0, pivot_bottom=False, flip_u=False):
    """
    Creates a 3x3-vertex (4-quad) gently cupped branch/leaf card so foliage has rich 3D volume
    from every viewing angle without flat billboard artifacts.
    """
    u0, v0, u1, v1 = uv_quad
    if flip_u:
        u0, u1 = u1, u0

    rot_m = Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    c_vec = Vector(center)

    grid = []
    for iy in range(3):
        ty = iy / 2.0  # 0..1
        ly = (ty * height) if pivot_bottom else ((ty - 0.5) * height)
        row = []
        for ix in range(3):
            tx = ix / 2.0  # 0..1
            lx = (tx - 0.5) * width
            # Gentle cup/arch: center bulges forward (+Z local), edges curve back slightly
            dx = (tx - 0.5) * 2.0
            dy = (ty - 0.5) * 2.0
            lz = cup_depth * (1.0 - 0.55 * (dx * dx + dy * dy))
            world_p = c_vec + (rot_m @ Vector((lx, lz, ly)))
            row.append(bm.verts.new(world_p))
        grid.append(row)

    for iy in range(2):
        for ix in range(2):
            v_bl = grid[iy][ix]
            v_br = grid[iy][ix + 1]
            v_tr = grid[iy + 1][ix + 1]
            v_tl = grid[iy + 1][ix]
            f = bm.faces.new((v_bl, v_br, v_tr, v_tl))
            f.material_index = mat_idx
            f.smooth = True

            corners = ((ix, iy), (ix + 1, iy), (ix + 1, iy + 1), (ix, iy + 1))
            for loop, (cx, cy) in zip(f.loops, corners):
                tx = cx / 2.0
                ty = cy / 2.0
                loop[uv_layer].uv = (u0 + (u1 - u0) * tx, v0 + (v1 - v0) * ty)
                edge_f = max(abs(tx - 0.5) * 2.0, ty if pivot_bottom else abs(ty - 0.5) * 2.0)
                w = wind_base + (wind_tip - wind_base) * edge_f
                g = root_g_bottom + (root_g_top - root_g_bottom) * ty
                loop[col_layer] = (min(1.0, max(0.0, w)), min(1.0, max(0.0, g)), 0.0, 1.0)


def finalize_mesh_with_spherical_foliage_normals(obj, foliage_mat_indices, canopy_center, normal_up_bias=0.28):
    """
    Replaces flat leaf-card normals with smooth spherical outward normals radiating from
    canopy_center, while preserving authentic smooth cylinder normals on bark trunks!
    """
    mesh = obj.data
    mesh.update()
    center = Vector(canopy_center)

    loop_normals = []
    # Compute smooth vertex normals first for bark faces
    for poly in mesh.polygons:
        is_foliage = poly.material_index in foliage_mat_indices
        for loop_idx in poly.loop_indices:
            v_idx = mesh.loops[loop_idx].vertex_index
            vert = mesh.vertices[v_idx]
            if is_foliage:
                radial = vert.co - center
                if radial.length < 1e-4:
                    radial = Vector((0, 0, 1))
                else:
                    radial.normalize()
                blended = (radial + Vector((0, 0, normal_up_bias))).normalized()
                loop_normals.append(blended)
            else:
                loop_normals.append(vert.normal.normalized())

    mesh.normals_split_custom_set(loop_normals)


def export_lod_fbx(lod_objs, filepath):
    """Exports one or more LOD objects (named *_LOD0, *_LOD1, *_LOD2) cleanly to a Unity FBX."""
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in lod_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = lod_objs[0]

    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z',
        axis_up='Y',
        bake_space_transform=True,
        object_types={'MESH'},
        mesh_smooth_type='FACE',
        use_custom_props=False,
        colors_type='SRGB',
    )


def create_mesh_object(name, mat_names):
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for mn in mat_names:
        obj.data.materials.append(ensure_material(mn))
    return obj


# ---------------------------------------------------------------------------
# 1. AUTUMN OAK (Prop_Tree_AutumnOak_V2.fbx — LOD0, LOD1, LOD2)
# ---------------------------------------------------------------------------

def build_oak_lod(name, card_count, card_scale, limb_segs, seed, include_sub_limbs=True):
    rng = random.Random(seed)
    obj = create_mesh_object(name, ["Mat_Bark_OakDark", "Mat_Foliage_Oak"])
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    col_layer = bm.loops.layers.color.new("Color")

    # Root flare + sturdy slightly curving oak trunk (-0.40m to 3.1m)
    build_bark_limb_mesh(bm, uv_layer, col_layer, 0, (0, 0, -0.40), (0.04, -0.02, 0.95), 0.44, 0.27, segs=limb_segs, rings=2, wind_w0=0.0, wind_w1=0.01)
    build_bark_limb_mesh(bm, uv_layer, col_layer, 0, (0.04, -0.02, 0.85), (0.10, -0.05, 3.10), 0.28, 0.19, segs=limb_segs, rings=3, uv_v_start=1.2, wind_w0=0.01, wind_w1=0.04)

    main_limbs = [
        ((0.08, -0.04, 2.70), (1.55, 0.95, 4.85), 0.16, 0.07),
        ((0.07, -0.04, 2.85), (-1.60, 0.72, 5.05), 0.16, 0.07),
        ((0.08, -0.04, 2.75), (-0.52, -1.62, 4.70), 0.15, 0.065),
        ((0.09, -0.04, 3.00), (0.88, -1.30, 5.35), 0.14, 0.06),
        ((0.09, -0.04, 3.05), (0.04, 0.12, 6.05), 0.15, 0.06),
    ]
    for a, b, r0, r1 in main_limbs:
        build_bark_limb_mesh(bm, uv_layer, col_layer, 0, a, b, r0, r1, segs=max(5, limb_segs - 1), rings=2, wind_w0=0.04, wind_w1=0.12)

    if include_sub_limbs:
        sub_limbs = [
            ((1.10, 0.65, 4.20), (2.15, 0.20, 5.35), 0.07, 0.025),
            ((1.10, 0.65, 4.20), (1.35, 1.75, 5.55), 0.065, 0.025),
            ((-1.10, 0.50, 4.35), (-2.25, 1.25, 5.65), 0.07, 0.025),
            ((-1.10, 0.50, 4.35), (-1.75, -0.35, 5.45), 0.065, 0.025),
            ((-0.35, -1.15, 4.10), (-1.15, -2.00, 5.15), 0.06, 0.025),
            ((0.60, -0.90, 4.65), (1.55, -1.75, 5.85), 0.06, 0.025),
            ((0.05, 0.08, 5.10), (-0.75, 0.85, 6.65), 0.065, 0.025),
            ((0.05, 0.08, 5.10), (0.85, -0.35, 6.75), 0.065, 0.025),
        ]
        for a, b, r0, r1 in sub_limbs:
            build_bark_limb_mesh(bm, uv_layer, col_layer, 0, a, b, r0, r1, segs=4, rings=1, wind_w0=0.10, wind_w1=0.22)

    # Billowing organic sub-crown centers around branch tips
    sub_crowns = [
        (0.0, 0.1, 6.40, 1.55),
        (1.65, 0.90, 5.20, 1.35),
        (-1.65, 0.75, 5.40, 1.40),
        (-0.60, -1.55, 5.00, 1.28),
        (0.95, -1.25, 5.55, 1.25),
        (1.20, -0.25, 6.15, 1.15),
        (-1.00, -0.35, 6.20, 1.18),
        (0.15, 1.45, 5.55, 1.20),
        (-0.15, 0.20, 7.25, 1.12),
    ]

    for ci in range(card_count):
        cx, cy, cz, cr = sub_crowns[ci % len(sub_crowns)]
        # Distribute on outer shell of each sub-crown so canopy is full yet airy
        theta = rng.uniform(0.0, math.pi * 2.0)
        phi = rng.uniform(-0.35, 0.85)
        r = cr * rng.uniform(0.28, 0.95)
        px = cx + math.cos(theta) * math.cos(phi) * r
        py = cy + math.sin(theta) * math.cos(phi) * r
        pz = cz + math.sin(phi) * r * 0.75

        out_dir = Vector((px, py, pz - 5.6)).normalized()
        yaw = math.atan2(out_dir.y, out_dir.x) + rng.uniform(-0.65, 0.65)
        pitch = rng.uniform(-0.65, 0.65)
        roll = rng.uniform(-0.75, 0.75)

        w = card_scale * rng.uniform(0.82, 1.25)
        h = card_scale * rng.uniform(0.80, 1.20)
        # Mix mostly Oak Q0 with occasional warm Birch Q1 highlights for golden autumn richness
        quad = QUAD_TL if rng.random() < 0.84 else QUAD_TR
        add_cupped_leaf_card(
            bm, uv_layer, col_layer, 1,
            center=(px, py, pz),
            rot_euler=(pitch, roll, yaw),
            width=w, height=h,
            uv_quad=quad,
            cup_depth=0.22 * card_scale,
            wind_base=0.35, wind_tip=1.0,
            flip_u=(ci % 2 == 0),
        )

    bm.to_mesh(obj.data)
    bm.free()
    finalize_mesh_with_spherical_foliage_normals(obj, {1}, canopy_center=(0.0, 0.0, 5.55), normal_up_bias=0.32)
    return obj


def build_tree_autumn_oak_v3(out_dir):
    env.clear_scene()
    lods = [
        build_oak_lod("Prop_Tree_AutumnOak_V2_LOD0", card_count=92, card_scale=1.55, limb_segs=8, seed=101, include_sub_limbs=True),
        build_oak_lod("Prop_Tree_AutumnOak_V2_LOD1", card_count=44, card_scale=2.05, limb_segs=6, seed=102, include_sub_limbs=False),
        build_oak_lod("Prop_Tree_AutumnOak_V2_LOD2", card_count=16, card_scale=2.85, limb_segs=5, seed=103, include_sub_limbs=False),
    ]
    export_lod_fbx(lods, os.path.join(out_dir, "Prop_Tree_AutumnOak_V2.fbx"))


# ---------------------------------------------------------------------------
# 2. SILVER BIRCH (Prop_Tree_Birch_V2.fbx — LOD0, LOD1, LOD2)
# ---------------------------------------------------------------------------

def build_birch_lod(name, card_count, card_scale, limb_segs, seed, include_twigs=True):
    rng = random.Random(seed)
    obj = create_mesh_object(name, ["Mat_Bark_Birch", "Mat_Foliage_Birch"])
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    col_layer = bm.loops.layers.color.new("Color")

    # Slender curving silver birch trunk (zero metal knot boxes — real T_Bark_Birch!)
    build_bark_limb_mesh(bm, uv_layer, col_layer, 0, (0, 0, -0.38), (0.05, 0.02, 2.3), 0.21, 0.14, segs=limb_segs, rings=2, wind_w0=0.0, wind_w1=0.03)
    build_bark_limb_mesh(bm, uv_layer, col_layer, 0, (0.05, 0.02, 2.2), (-0.06, 0.08, 4.9), 0.14, 0.09, segs=limb_segs, rings=2, uv_v_start=2.0, wind_w0=0.03, wind_w1=0.09)
    build_bark_limb_mesh(bm, uv_layer, col_layer, 0, (-0.06, 0.08, 4.8), (0.02, 0.04, 7.4), 0.09, 0.035, segs=max(5, limb_segs - 1), rings=2, uv_v_start=4.0, wind_w0=0.09, wind_w1=0.18)

    branches = [
        ((0.01, 0.04, 3.1), (1.15, 0.50, 5.0), 0.06, 0.025),
        ((-0.02, 0.05, 3.5), (-1.18, -0.40, 5.5), 0.06, 0.025),
        ((-0.04, 0.06, 4.4), (0.62, -1.05, 6.3), 0.05, 0.02),
        ((-0.04, 0.06, 4.8), (-0.52, 1.05, 6.7), 0.05, 0.02),
        ((-0.02, 0.06, 5.6), (0.75, 0.45, 7.2), 0.04, 0.018),
        ((-0.02, 0.06, 5.9), (-0.70, -0.50, 7.5), 0.04, 0.018),
    ]
    for i, (a, b, r0, r1) in enumerate(branches):
        if not include_twigs and i >= 4:
            continue
        build_bark_limb_mesh(bm, uv_layer, col_layer, 0, a, b, r0, r1, segs=4, rings=1, wind_w0=0.08, wind_w1=0.22)

    sub_crowns = [
        (0.02, 0.05, 7.55, 1.15),
        (1.05, 0.48, 5.35, 1.15),
        (-1.10, -0.35, 5.75, 1.18),
        (0.60, -0.95, 6.45, 1.05),
        (-0.50, 0.98, 6.65, 1.08),
        (0.08, 0.0, 6.25, 1.20),
        (0.10, 0.10, 4.75, 1.10),
    ]

    for ci in range(card_count):
        cx, cy, cz, cr = sub_crowns[ci % len(sub_crowns)]
        theta = rng.uniform(0.0, math.pi * 2.0)
        phi = rng.uniform(-0.45, 0.85)
        r = cr * rng.uniform(0.22, 0.95)
        px = cx + math.cos(theta) * math.cos(phi) * r
        py = cy + math.sin(theta) * math.cos(phi) * r
        pz = cz + math.sin(phi) * r * 0.95

        yaw = theta + rng.uniform(-0.7, 0.7)
        pitch = rng.uniform(-0.55, 0.55)
        roll = rng.uniform(-0.7, 0.7)

        w = card_scale * rng.uniform(0.80, 1.22)
        h = card_scale * rng.uniform(0.85, 1.25)
        add_cupped_leaf_card(
            bm, uv_layer, col_layer, 1,
            center=(px, py, pz),
            rot_euler=(pitch, roll, yaw),
            width=w, height=h,
            uv_quad=QUAD_TR,
            cup_depth=0.18 * card_scale,
            wind_base=0.45, wind_tip=1.0,
            flip_u=(ci % 2 == 1),
        )

    bm.to_mesh(obj.data)
    bm.free()
    finalize_mesh_with_spherical_foliage_normals(obj, {1}, canopy_center=(0.0, 0.05, 6.10), normal_up_bias=0.35)
    return obj


def build_tree_birch_v3(out_dir):
    env.clear_scene()
    lods = [
        build_birch_lod("Prop_Tree_Birch_V2_LOD0", card_count=82, card_scale=1.35, limb_segs=7, seed=201, include_twigs=True),
        build_birch_lod("Prop_Tree_Birch_V2_LOD1", card_count=38, card_scale=1.80, limb_segs=5, seed=202, include_twigs=False),
        build_birch_lod("Prop_Tree_Birch_V2_LOD2", card_count=14, card_scale=2.55, limb_segs=4, seed=203, include_twigs=False),
    ]
    export_lod_fbx(lods, os.path.join(out_dir, "Prop_Tree_Birch_V2.fbx"))


# ---------------------------------------------------------------------------
# 3. CENTRAL EUROPEAN SPRUCE (Prop_Tree_Spruce_V2.fbx — LOD0, LOD1, LOD2)
# ---------------------------------------------------------------------------

def build_spruce_lod(name, tier_specs, trunk_segs, seed):
    rng = random.Random(seed)
    obj = create_mesh_object(name, ["Mat_Bark_Pine", "Mat_Foliage_Spruce"])
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    col_layer = bm.loops.layers.color.new("Color")

    # Tall tapered conifer trunk
    build_bark_limb_mesh(bm, uv_layer, col_layer, 0, (0, 0, -0.45), (0, 0, 9.2), 0.28, 0.04, segs=trunk_segs, rings=4, wind_w0=0.0, wind_w1=0.14)

    for ti, (z_base, bough_len, bough_w, count, droop_rad) in enumerate(tier_specs):
        ang_offset = ti * 0.72
        for bi in range(count):
            ang = ang_offset + (bi / float(count)) * math.pi * 2.0 + rng.uniform(-0.18, 0.18)
            z_j = z_base + rng.uniform(-0.18, 0.18)
            # Place bough card radiating outward and drooping gracefully
            dist = bough_len * 0.52
            px = math.cos(ang) * dist
            py = math.sin(ang) * dist
            pz = z_j - math.sin(droop_rad) * dist * 0.45

            # Horizontal-sloping bough plane facing up-outward
            pitch = (math.pi * 0.5) - droop_rad + rng.uniform(-0.12, 0.12)
            yaw = ang - math.pi * 0.5
            roll = rng.uniform(-0.22, 0.22)

            add_cupped_leaf_card(
                bm, uv_layer, col_layer, 1,
                center=(px, py, pz),
                rot_euler=(pitch, roll, yaw),
                width=bough_w * rng.uniform(0.90, 1.12),
                height=bough_len * rng.uniform(0.92, 1.12),
                uv_quad=QUAD_BL,
                cup_depth=0.16,
                wind_base=0.15, wind_tip=0.75,
                flip_u=(bi % 2 == 0),
            )

            # Vertical intersecting twin card on larger lower boughs for lush side silhouette
            if bough_len > 1.35 and (bi % 2 == 0):
                add_cupped_leaf_card(
                    bm, uv_layer, col_layer, 1,
                    center=(px, py, pz - 0.12),
                    rot_euler=(0.35 + droop_rad * 0.4, rng.uniform(-0.2, 0.2), yaw),
                    width=bough_w * 0.78,
                    height=bough_len * 0.80,
                    uv_quad=QUAD_BL,
                    cup_depth=0.10,
                    wind_base=0.15, wind_tip=0.75,
                    flip_u=True,
                )

    # Crown spire crossed cards at very top
    for sa in (0.0, math.pi * 0.5, math.pi * 0.25):
        add_cupped_leaf_card(
            bm, uv_layer, col_layer, 1,
            center=(0.0, 0.0, 9.05),
            rot_euler=(0.0, 0.0, sa),
            width=1.05, height=1.55,
            uv_quad=QUAD_BL,
            cup_depth=0.06,
            wind_base=0.30, wind_tip=0.85,
        )

    bm.to_mesh(obj.data)
    bm.free()
    finalize_mesh_with_spherical_foliage_normals(obj, {1}, canopy_center=(0.0, 0.0, 5.20), normal_up_bias=0.45)
    return obj


def build_tree_spruce_v3(out_dir):
    env.clear_scene()
    tiers_lod0 = [
        (1.85, 2.45, 1.95, 9, 0.42),
        (2.75, 2.25, 1.82, 9, 0.38),
        (3.65, 2.02, 1.68, 8, 0.35),
        (4.55, 1.78, 1.54, 8, 0.32),
        (5.40, 1.56, 1.42, 7, 0.28),
        (6.20, 1.38, 1.32, 7, 0.24),
        (6.95, 1.20, 1.22, 6, 0.20),
        (7.65, 1.02, 1.12, 6, 0.16),
        (8.30, 0.84, 0.98, 5, 0.12),
    ]
    tiers_lod1 = [
        (2.15, 2.50, 2.20, 6, 0.40),
        (3.55, 2.10, 1.90, 6, 0.35),
        (4.95, 1.75, 1.65, 6, 0.30),
        (6.35, 1.42, 1.42, 5, 0.24),
        (7.70, 1.05, 1.18, 5, 0.18),
    ]
    tiers_lod2 = [
        (2.50, 2.70, 2.60, 4, 0.38),
        (4.90, 2.05, 2.15, 4, 0.30),
        (7.20, 1.40, 1.55, 4, 0.22),
    ]
    lods = [
        build_spruce_lod("Prop_Tree_Spruce_V2_LOD0", tiers_lod0, trunk_segs=7, seed=301),
        build_spruce_lod("Prop_Tree_Spruce_V2_LOD1", tiers_lod1, trunk_segs=5, seed=302),
        build_spruce_lod("Prop_Tree_Spruce_V2_LOD2", tiers_lod2, trunk_segs=4, seed=303),
    ]
    export_lod_fbx(lods, os.path.join(out_dir, "Prop_Tree_Spruce_V2.fbx"))


# ---------------------------------------------------------------------------
# 4. BARE LATE-AUTUMN TREE (Prop_Tree_BareAutumn_V2.fbx — LOD0, LOD1)
# ---------------------------------------------------------------------------

def build_bare_lod(name, card_count, limb_segs, seed, include_twigs=True):
    rng = random.Random(seed)
    obj = create_mesh_object(name, ["Mat_Bark_OakDark", "Mat_Foliage_Oak"])
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    col_layer = bm.loops.layers.color.new("Color")

    build_bark_limb_mesh(bm, uv_layer, col_layer, 0, (0, 0, -0.38), (0.06, -0.02, 2.85), 0.32, 0.18, segs=limb_segs, rings=3, wind_w0=0.0, wind_w1=0.04)

    limbs = [
        ((0.05, -0.02, 2.45), (1.35, 0.78, 4.65), 0.14, 0.055),
        ((0.04, -0.02, 2.65), (-1.28, 0.68, 4.85), 0.14, 0.055),
        ((0.04, -0.02, 2.55), (-0.58, -1.35, 4.55), 0.13, 0.05),
        ((0.06, -0.02, 2.80), (0.68, -1.15, 5.15), 0.12, 0.045),
        ((0.06, -0.02, 2.80), (0.02, 0.15, 5.75), 0.13, 0.045),
    ]
    for a, b, r0, r1 in limbs:
        build_bark_limb_mesh(bm, uv_layer, col_layer, 0, a, b, r0, r1, segs=max(4, limb_segs - 1), rings=2, wind_w0=0.04, wind_w1=0.14)

    twigs = [
        ((1.35, 0.78, 4.65), (2.15, 1.20, 5.85), 0.055, 0.018),
        ((1.35, 0.78, 4.65), (1.65, 0.05, 5.70), 0.045, 0.016),
        ((-1.28, 0.68, 4.85), (-2.05, 1.05, 6.10), 0.055, 0.018),
        ((-1.28, 0.68, 4.85), (-1.65, -0.15, 5.85), 0.045, 0.016),
        ((-0.58, -1.35, 4.55), (-1.15, -2.05, 5.55), 0.048, 0.016),
        ((0.68, -1.15, 5.15), (1.25, -1.80, 6.20), 0.045, 0.016),
        ((0.02, 0.15, 5.75), (0.55, 0.65, 7.05), 0.045, 0.016),
        ((0.02, 0.15, 5.75), (-0.55, 0.45, 6.95), 0.042, 0.015),
    ]
    if include_twigs:
        for a, b, r0, r1 in twigs:
            build_bark_limb_mesh(bm, uv_layer, col_layer, 0, a, b, r0, r1, segs=4, rings=1, wind_w0=0.12, wind_w1=0.25)

    clinging_spots = [
        (1.85, 1.02, 5.45), (-1.75, 0.88, 5.65), (0.35, 0.45, 6.65),
        (-0.92, -1.72, 5.15), (1.02, -1.52, 5.80), (-0.38, 0.35, 6.55),
    ]
    for ci in range(card_count):
        cx, cy, cz = clinging_spots[ci % len(clinging_spots)]
        px = cx + rng.uniform(-0.35, 0.35)
        py = cy + rng.uniform(-0.35, 0.35)
        pz = cz + rng.uniform(-0.25, 0.30)
        add_cupped_leaf_card(
            bm, uv_layer, col_layer, 1,
            center=(px, py, pz),
            rot_euler=(rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), rng.uniform(0, math.pi * 2.0)),
            width=rng.uniform(0.95, 1.35),
            height=rng.uniform(0.90, 1.25),
            uv_quad=QUAD_TL,
            cup_depth=0.15,
            wind_base=0.45, wind_tip=1.0,
            flip_u=(ci % 2 == 0),
        )

    bm.to_mesh(obj.data)
    bm.free()
    finalize_mesh_with_spherical_foliage_normals(obj, {1}, canopy_center=(0.0, 0.0, 5.4), normal_up_bias=0.30)
    return obj


def build_tree_bare_autumn_v3(out_dir):
    env.clear_scene()
    lods = [
        build_bare_lod("Prop_Tree_BareAutumn_V2_LOD0", card_count=16, limb_segs=7, seed=401, include_twigs=True),
        build_bare_lod("Prop_Tree_BareAutumn_V2_LOD1", card_count=6, limb_segs=5, seed=402, include_twigs=False),
    ]
    export_lod_fbx(lods, os.path.join(out_dir, "Prop_Tree_BareAutumn_V2.fbx"))


# ---------------------------------------------------------------------------
# 5. UNDERGROWTH BUSH (Prop_Bush_AutumnCluster.fbx)
# ---------------------------------------------------------------------------

def build_bush_cluster_v3(out_dir):
    env.clear_scene()
    rng = random.Random(505)
    obj = create_mesh_object("Prop_Bush_AutumnCluster", ["Mat_Foliage_Bush"])
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    col_layer = bm.loops.layers.color.new("Color")

    # 26 crossed & outward-fanned curved shrub branch cards anchored at z=-0.16m
    card_count = 26
    for i in range(card_count):
        ang = (i / float(card_count)) * math.pi * 2.0 + rng.uniform(-0.22, 0.22)
        ring_r = rng.uniform(0.05, 0.62)
        px = math.cos(ang) * ring_r
        py = math.sin(ang) * ring_r
        pz = rng.uniform(0.32, 0.68)

        pitch = rng.uniform(-0.42, 0.42)
        roll = rng.uniform(-0.38, 0.38)
        yaw = ang + rng.uniform(-0.55, 0.55)
        w = rng.uniform(0.82, 1.25)
        h = rng.uniform(0.76, 1.12)
        quad = QUAD_BR if rng.random() < 0.85 else QUAD_TL

        add_cupped_leaf_card(
            bm, uv_layer, col_layer, 0,
            center=(px, py, pz),
            rot_euler=(pitch, roll, yaw),
            width=w, height=h,
            uv_quad=quad,
            cup_depth=0.14,
            wind_base=0.10, wind_tip=0.75,
            root_g_bottom=0.25, root_g_top=1.0,
            flip_u=(i % 2 == 0),
        )

    # Low skirt cards dipping below z=0 so bush never floats on slopes
    for i in range(6):
        ang = (i / 6.0) * math.pi * 2.0
        add_cupped_leaf_card(
            bm, uv_layer, col_layer, 0,
            center=(math.cos(ang) * 0.45, math.sin(ang) * 0.45, 0.22),
            rot_euler=(0.25, 0.0, ang + math.pi * 0.5),
            width=0.95, height=0.82,
            uv_quad=QUAD_BR,
            cup_depth=0.12,
            wind_base=0.05, wind_tip=0.45,
            root_g_bottom=0.15, root_g_top=0.85,
        )

    bm.to_mesh(obj.data)
    bm.free()
    finalize_mesh_with_spherical_foliage_normals(obj, {0}, canopy_center=(0.0, 0.0, 0.42), normal_up_bias=0.48)
    export_lod_fbx([obj], os.path.join(out_dir, "Prop_Bush_AutumnCluster.fbx"))


# ---------------------------------------------------------------------------
# 6. GROUNDCOVER ALPHA-CUTOUT CARDS (Grass & Fern/Weeds)
# ---------------------------------------------------------------------------

def build_groundcover_clump(out_dir, filename, obj_name, mat_name, quads, width_range, height_range, seed):
    env.clear_scene()
    rng = random.Random(seed)
    obj = create_mesh_object(obj_name, [mat_name])
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    col_layer = bm.loops.layers.color.new("Color")

    # 3 intersecting 60-deg star cards (3x3 cupped grid = 27 verts total per clump -> crisp silhouette from all angles!)
    for i in range(3):
        yaw = (i / 3.0) * math.pi + rng.uniform(-0.18, 0.18)
        tilt = rng.uniform(-0.14, 0.14)
        w = rng.uniform(*width_range)
        h = rng.uniform(*height_range)
        q = quads[i % len(quads)]
        add_cupped_leaf_card(
            bm, uv_layer, col_layer, 0,
            center=(rng.uniform(-0.04, 0.04), rng.uniform(-0.04, 0.04), -0.03),
            rot_euler=(tilt, rng.uniform(-0.10, 0.10), yaw),
            width=w, height=h,
            uv_quad=q,
            cup_depth=0.07,
            wind_base=0.0, wind_tip=0.95,
            root_g_bottom=0.0, root_g_top=1.0,
            pivot_bottom=True,
            flip_u=(i % 2 == 1),
        )

    bm.to_mesh(obj.data)
    bm.free()
    # Soft upward terrain-blended normals so grass tufts blend seamlessly into lawn!
    mesh = obj.data
    mesh.update()
    loop_normals = []
    for poly in mesh.polygons:
        for loop_idx in poly.loop_indices:
            v = mesh.vertices[mesh.loops[loop_idx].vertex_index].co
            n = Vector((v.x * 0.35, v.y * 0.35, 1.0)).normalized()
            loop_normals.append(n)
    mesh.normals_split_custom_set(loop_normals)
    export_lod_fbx([obj], os.path.join(out_dir, filename))


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else os.path.abspath("Assets/_Project/Art/Models/Environment/V2")
    os.makedirs(out_dir, exist_ok=True)

    build_tree_autumn_oak_v3(out_dir)
    build_tree_birch_v3(out_dir)
    build_tree_spruce_v3(out_dir)
    build_tree_bare_autumn_v3(out_dir)
    build_bush_cluster_v3(out_dir)
    build_groundcover_clump(
        out_dir, "Prop_GrassClump_Autumn.fbx", "Prop_GrassClump_Autumn",
        "Mat_GroundCover_Grass", [QUAD_TL, QUAD_TR, QUAD_TL],
        width_range=(0.56, 0.72), height_range=(0.34, 0.48), seed=707
    )
    build_groundcover_clump(
        out_dir, "Prop_FernWeed_Clump.fbx", "Prop_FernWeed_Clump",
        "Mat_GroundCover_Fern", [QUAD_BL, QUAD_BR, QUAD_BL],
        width_range=(0.68, 0.86), height_range=(0.38, 0.52), seed=808
    )

    print(f"[ZSE BLENDER] Pipeline v3 alpha-cutout vegetation pack (7 FBXs with LODs & spherical normals) generated in {out_dir}")


if __name__ == "__main__":
    main()
