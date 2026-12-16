"""
ZSE WorldGen Pipeline v2 — Blender 5.0 Environment, Vegetation, Parcel & Streetscape Asset Pack
Generates stylized Clean-Gritty PBR FBX assets under Assets/_Project/Art/Models/Environment/V2/:
  Vegetation:
    - Prop_Tree_AutumnOak_V2.fbx      (Gnarled oak with multi-clustered autumn foliage, ochre + rust)
    - Prop_Tree_Birch_V2.fbx          (Slender white-bark birch with golden-ochre crown)
    - Prop_Tree_Spruce_V2.fbx         (Tall Central European conifer with tiered boughs)
    - Prop_Tree_BareAutumn_V2.fbx     (Atmospheric late-autumn bare branching tree)
    - Prop_Bush_AutumnCluster.fbx     (Multi-lobe undergrowth bush / bramble shrub)
    - Prop_GrassClump_Autumn.fbx      (Low-poly 3D grass/weed tuft for Unity Terrain Details)
    - Prop_FernWeed_Clump.fbx         (Low-poly autumn fern/bramble tuft for Unity Terrain Details)
  Fences, Hedges & Walls:
    - Prop_Fence_WoodPicket_4m.fbx    (4m German wooden garden fence with concrete posts)
    - Prop_Fence_MetalMesh_4m.fbx     (4m German Stabmattenzaun metal garden/industrial fence)
    - Prop_Wall_GardenLow_4m.fbx      (4m low clinker brick garden wall with concrete coping)
    - Prop_Hedge_Trimmed_4m.fbx       (4m sculpted multi-segment privet/thuja hedge)
  Gardens & Block Infill:
    - Prop_GardenShed.fbx             (Kleingarten-Laube / backyard wooden shed with slope skirt)
    - Prop_Carport.fbx                (Open timber/steel residential driveway carport)
    - Prop_RaisedGardenBed.fbx        (Wooden Hochbeet with dark soil & autumn stalks)
    - Prop_PicnicTable.fbx            (Garden/park wooden table + benches)
    - Prop_Woodpile.fbx               (Covered stacked firewood rack)
    - Prop_ShippingContainer_6m.fbx   (Corrugated industrial cargo container)
  Streetscape Details:
    - Prop_ParkBench.fbx              (German wooden & iron sidewalk/park bench)
    - Prop_StreetSign_DE.fbx          (German street sign pole + sign plate)
    - Prop_UtilityBox_DE.fbx          (German sidewalk Stromkasten cabinet)
    - Prop_Bollard_DE.fbx             (Urban steel bollard with warning collar)
    - Prop_PlanterBox.fbx             (Concrete town-square planter with autumn shrub)
  Vehicles:
    - Prop_Car_Sedan_Silver.fbx       (European hatchback/sedan in muted slate-silver)
    - Prop_Car_Wagon_Olive.fbx        (European Kombi station wagon in muted olive)
    - Prop_Van_Delivery_White.fbx     (European delivery van / Kleintransporter in off-white)

Run via:
  blender --background --python Tools/Blender/build_worldgen_v2_assets.py -- Assets/_Project/Art/Models/Environment/V2
"""

import math
import os
import random
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

sys.path.insert(0, os.path.dirname(__file__))
import build_suburb_environment as env


def make_faceted_blob(name, radius, loc, scale=(1.0, 1.0, 1.0), mat="Mat_AutumnFoliageOchre", seed=1, jitter=0.18, subdiv=2):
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
    env.assign_material(obj, mat)
    env.apply_box_uv(obj, 0.55)
    return obj


def make_tapered_limb(name, p0, p1, r0, r1, segs=7, mat="Mat_WoodWeathered"):
    v0 = Vector(p0)
    v1 = Vector(p1)
    dv = v1 - v0
    length = dv.length
    if length < 1e-4:
        return None
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=r0,
        radius2=r1,
        depth=length,
    )
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = (v0 + v1) * 0.5
    q = Vector((0, 0, 1)).rotation_difference(dv.normalized())
    obj.rotation_euler = q.to_euler()
    env.assign_material(obj, mat)
    env.apply_box_uv(obj, 0.6)
    return obj


# ---------------------------------------------------------------------------
# 1. VEGETATION (Multi-Species Trees, Bushes & 3D Terrain Detail Clumps)
# ---------------------------------------------------------------------------

def build_tree_autumn_oak(out_dir):
    env.clear_scene()
    objs = []
    # Root flare + sturdy trunk extending -0.35m below z=0 for slopes
    objs.append(make_tapered_limb("RootFlare", (0, 0, -0.35), (0, 0, 0.85), 0.44, 0.28, 8, "Mat_WoodWeathered"))
    objs.append(make_tapered_limb("Trunk", (0, 0, 0.75), (0.08, -0.05, 3.15), 0.29, 0.20, 8, "Mat_WoodWeathered"))

    # 4 main diverging limbs
    limbs = [
        ((0.06, -0.04, 2.75), (1.35, 0.85, 4.75), 0.16, 0.08),
        ((0.05, -0.04, 2.90), (-1.40, 0.65, 4.95), 0.16, 0.08),
        ((0.06, -0.04, 2.80), (-0.45, -1.45, 4.60), 0.15, 0.07),
        ((0.08, -0.04, 3.05), (0.65, -1.15, 5.25), 0.14, 0.07),
        ((0.08, -0.04, 3.10), (0.05, 0.10, 5.85), 0.15, 0.07),
    ]
    for i, (a, b, r0, r1) in enumerate(limbs):
        objs.append(make_tapered_limb(f"Limb_{i}", a, b, r0, r1, 6, "Mat_WoodWeathered"))

    # Rich multi-cluster organic canopy (11 clusters, varied ochre/rust/gold tones)
    clusters = [
        ((0.0, 0.1, 6.25), 1.45, (1.15, 1.10, 0.85), "Mat_AutumnFoliageOchre", 11),
        ((1.55, 0.95, 5.10), 1.25, (1.15, 1.05, 0.82), "Mat_AutumnFoliageRust", 12),
        ((-1.55, 0.75, 5.30), 1.30, (1.10, 1.15, 0.84), "Mat_AutumnFoliageOchre", 13),
        ((-0.55, -1.55, 4.95), 1.18, (1.15, 1.05, 0.80), "Mat_AutumnFoliageRust", 14),
        ((0.85, -1.25, 5.45), 1.15, (1.05, 1.10, 0.82), "Mat_AutumnFoliageGold", 15),
        ((1.10, -0.25, 6.05), 1.05, (1.05, 1.00, 0.80), "Mat_AutumnFoliageOchre", 16),
        ((-0.95, -0.40, 6.15), 1.10, (1.05, 1.05, 0.82), "Mat_AutumnFoliageGold", 17),
        ((0.15, 1.35, 5.45), 1.12, (1.10, 1.00, 0.78), "Mat_AutumnFoliageRust", 18),
        ((-0.20, 0.25, 7.10), 1.08, (1.12, 1.08, 0.76), "Mat_AutumnFoliageGold", 19),
    ]
    for i, (loc, rad, sc, mat, sd) in enumerate(clusters):
        objs.append(make_faceted_blob(f"Canopy_{i}", rad, loc, sc, mat, seed=sd, jitter=0.22, subdiv=2))

    env.join_and_export(objs, os.path.join(out_dir, "Prop_Tree_AutumnOak_V2.fbx"), "Prop_Tree_AutumnOak_V2")


def build_tree_birch(out_dir):
    env.clear_scene()
    objs = []
    # Slender curving white-bark birch trunk
    objs.append(make_tapered_limb("BirchBase", (0, 0, -0.35), (0.04, 0.02, 2.2), 0.20, 0.14, 7, "Mat_BirchBark"))
    objs.append(make_tapered_limb("BirchMid", (0.04, 0.02, 2.1), (-0.06, 0.08, 4.8), 0.14, 0.09, 7, "Mat_BirchBark"))
    objs.append(make_tapered_limb("BirchTop", (-0.06, 0.08, 4.7), (0.02, 0.04, 7.1), 0.09, 0.04, 6, "Mat_BirchBark"))
    # Dark bark bands/knots
    for bz in (0.9, 1.8, 2.9, 3.8):
        objs.append(env.make_box(f"Knot_{bz}", (0.31, 0.10, 0.14), (0.0, 0.04, bz), mat="Mat_MetalDark"))

    branches = [
        ((0.0, 0.04, 3.2), (1.05, 0.45, 4.9), 0.06, 0.03),
        ((-0.02, 0.05, 3.6), (-1.10, -0.35, 5.4), 0.06, 0.03),
        ((-0.04, 0.06, 4.5), (0.55, -0.95, 6.2), 0.05, 0.025),
        ((-0.04, 0.06, 4.9), (-0.45, 0.95, 6.6), 0.05, 0.025),
    ]
    for i, (a, b, r0, r1) in enumerate(branches):
        objs.append(make_tapered_limb(f"BBranch_{i}", a, b, r0, r1, 5, "Mat_BirchBark"))

    clusters = [
        ((0.0, 0.05, 7.35), 1.05, (0.95, 0.95, 1.15), "Mat_AutumnFoliageGold", 21),
        ((0.95, 0.45, 5.35), 0.98, (1.05, 0.95, 0.95), "Mat_AutumnFoliageGold", 22),
        ((-1.05, -0.35, 5.70), 1.02, (1.00, 1.05, 0.95), "Mat_AutumnFoliageOchre", 23),
        ((0.55, -0.85, 6.35), 0.92, (0.98, 0.98, 0.92), "Mat_AutumnFoliageGold", 24),
        ((-0.45, 0.90, 6.55), 0.94, (1.02, 0.95, 0.95), "Mat_AutumnFoliageOchre", 25),
        ((0.10, 0.0, 6.20), 1.00, (1.05, 1.05, 0.90), "Mat_AutumnFoliageGold", 26),
    ]
    for i, (loc, rad, sc, mat, sd) in enumerate(clusters):
        objs.append(make_faceted_blob(f"BirchLeaf_{i}", rad, loc, sc, mat, seed=sd, jitter=0.25, subdiv=2))

    env.join_and_export(objs, os.path.join(out_dir, "Prop_Tree_Birch_V2.fbx"), "Prop_Tree_Birch_V2")


def build_tree_spruce(out_dir):
    env.clear_scene()
    objs = []
    objs.append(make_tapered_limb("SpruceTrunk", (0, 0, -0.40), (0, 0, 8.6), 0.28, 0.05, 7, "Mat_WoodWeathered"))
    # 6 staggered irregular jagged conifer tiers
    rng = random.Random(303)
    tiers = [
        (1.9, 2.25, 2.05),
        (3.1, 1.95, 1.90),
        (4.3, 1.65, 1.75),
        (5.45, 1.32, 1.60),
        (6.55, 0.96, 1.45),
        (7.60, 0.58, 1.35),
    ]
    for ti, (z_base, rad, h) in enumerate(tiers):
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=True, segments=10, radius1=rad, radius2=rad * 0.14, depth=h)
        for v in bm.verts:
            if v.co.z < 0:
                ang = math.atan2(v.co.y, v.co.x)
                jag = 1.0 + 0.18 * math.sin(ang * 5.0 + ti * 1.1) + rng.uniform(-0.08, 0.08)
                v.co.x *= jag
                v.co.y *= jag
                v.co.z -= rng.uniform(0.0, 0.22)
        mesh = bpy.data.meshes.new(f"SpruceTier_{ti}")
        bm.to_mesh(mesh)
        bm.free()
        obj = bpy.data.objects.new(f"SpruceTier_{ti}", mesh)
        bpy.context.collection.objects.link(obj)
        obj.location = Vector((0, 0, z_base + h * 0.45))
        obj.rotation_euler = Euler((0, 0, ti * 0.48), 'XYZ')
        env.assign_material(obj, "Mat_Hedge")
        env.apply_box_uv(obj, 0.5)
        objs.append(obj)

    env.join_and_export(objs, os.path.join(out_dir, "Prop_Tree_Spruce_V2.fbx"), "Prop_Tree_Spruce_V2")


def build_tree_bare_autumn(out_dir):
    env.clear_scene()
    objs = []
    objs.append(make_tapered_limb("BareTrunk", (0, 0, -0.35), (0.05, 0.0, 2.8), 0.30, 0.18, 7, "Mat_WoodWeathered"))
    limbs = [
        ((0.04, 0.0, 2.4), (1.35, 0.75, 4.6), 0.14, 0.05),
        ((1.35, 0.75, 4.6), (2.05, 1.15, 5.7), 0.05, 0.02),
        ((0.04, 0.0, 2.6), (-1.25, 0.65, 4.8), 0.14, 0.05),
        ((-1.25, 0.65, 4.8), (-1.95, 1.00, 6.0), 0.05, 0.02),
        ((0.04, 0.0, 2.5), (-0.55, -1.30, 4.5), 0.13, 0.045),
        ((0.05, 0.0, 2.75), (0.65, -1.10, 5.1), 0.12, 0.04),
        ((0.05, 0.0, 2.75), (0.0, 0.15, 5.6), 0.13, 0.045),
        ((0.0, 0.15, 5.6), (0.45, 0.55, 6.8), 0.045, 0.018),
    ]
    for i, (a, b, r0, r1) in enumerate(limbs):
        objs.append(make_tapered_limb(f"BareLimb_{i}", a, b, r0, r1, 5, "Mat_WoodWeathered"))

    # A few sparse clinging late-autumn rust leaves
    for i, loc in enumerate([(1.7, 0.95, 5.2), (-1.6, 0.85, 5.5), (0.3, 0.4, 6.4)]):
        objs.append(make_faceted_blob(f"SparseLeaf_{i}", 0.55, loc, (1.1, 0.9, 0.7), "Mat_AutumnFoliageRust", seed=40 + i, jitter=0.28, subdiv=1))

    env.join_and_export(objs, os.path.join(out_dir, "Prop_Tree_BareAutumn_V2.fbx"), "Prop_Tree_BareAutumn_V2")


def build_bush_cluster(out_dir):
    env.clear_scene()
    objs = []
    lobes = [
        ((0.0, 0.0, 0.52), 0.72, (1.25, 1.15, 0.82), "Mat_Hedge", 51),
        ((0.72, 0.30, 0.42), 0.56, (1.15, 1.05, 0.78), "Mat_Hedge", 52),
        ((-0.68, -0.25, 0.44), 0.58, (1.10, 1.15, 0.80), "Mat_Hedge", 53),
        ((0.20, -0.58, 0.36), 0.48, (1.12, 1.00, 0.72), "Mat_AutumnFoliageRust", 54),
        ((-0.25, 0.55, 0.38), 0.45, (1.05, 1.10, 0.75), "Mat_AutumnFoliageOchre", 55),
    ]
    for i, (loc, rad, sc, mat, sd) in enumerate(lobes):
        objs.append(make_faceted_blob(f"BushLobe_{i}", rad, loc, sc, mat, seed=sd, jitter=0.25, subdiv=1))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Bush_AutumnCluster.fbx"), "Prop_Bush_AutumnCluster")


def build_grass_clump(out_dir):
    """Low-poly 3D tuft of grass blades for Unity Terrain Detail Prototypes (zero alpha-sorting issues!)."""
    env.clear_scene()
    bm = bmesh.new()
    rng = random.Random(707)
    blade_count = 7
    for i in range(blade_count):
        ang = (i / blade_count) * math.pi * 2.0 + rng.uniform(-0.25, 0.25)
        r_off = rng.uniform(0.02, 0.14)
        bx = math.cos(ang) * r_off
        by = math.sin(ang) * r_off
        w = rng.uniform(0.055, 0.085)
        h = rng.uniform(0.32, 0.58)
        lean = rng.uniform(0.10, 0.22)
        px = -math.sin(ang) * w
        py = math.cos(ang) * w
        lx = math.cos(ang) * lean
        ly = math.sin(ang) * lean

        v0 = bm.verts.new((bx - px, by - py, -0.04))
        v1 = bm.verts.new((bx + px, by + py, -0.04))
        v2 = bm.verts.new((bx + px * 0.55 + lx * 0.5, by + py * 0.55 + ly * 0.5, h * 0.55))
        v3 = bm.verts.new((bx - px * 0.55 + lx * 0.5, by - py * 0.55 + ly * 0.5, h * 0.55))
        v4 = bm.verts.new((bx + lx, by + ly, h))

        bm.faces.new((v0, v1, v2, v3))
        bm.faces.new((v3, v2, v4))

    mesh = bpy.data.meshes.new("GrassClump")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("GrassClump", mesh)
    bpy.context.collection.objects.link(obj)
    env.assign_material(obj, "Mat_GrassTuft")
    env.apply_box_uv(obj, 1.5)
    env.join_and_export([obj], os.path.join(out_dir, "Prop_GrassClump_Autumn.fbx"), "Prop_GrassClump_Autumn")


def build_fern_weed_clump(out_dir):
    """Low-poly 3D autumn fern / bramble tuft for Unity Terrain Detail Prototypes."""
    env.clear_scene()
    bm = bmesh.new()
    rng = random.Random(808)
    fronds = 6
    for i in range(fronds):
        ang = (i / fronds) * math.pi * 2.0 + rng.uniform(-0.2, 0.2)
        dx, dy = math.cos(ang), math.sin(ang)
        px, py = -dy * 0.13, dx * 0.13
        h_mid = rng.uniform(0.32, 0.48)
        h_tip = rng.uniform(0.24, 0.36)
        r_mid = rng.uniform(0.26, 0.38)
        r_tip = rng.uniform(0.52, 0.68)

        v0 = bm.verts.new((-px * 0.4, -py * 0.4, -0.03))
        v1 = bm.verts.new((px * 0.4, py * 0.4, -0.03))
        v2 = bm.verts.new((dx * r_mid + px, dy * r_mid + py, h_mid))
        v3 = bm.verts.new((dx * r_mid - px, dy * r_mid - py, h_mid))
        v4 = bm.verts.new((dx * r_tip, dy * r_tip, h_tip))

        bm.faces.new((v0, v1, v2, v3))
        bm.faces.new((v3, v2, v4))

    mesh = bpy.data.meshes.new("FernClump")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("FernClump", mesh)
    bpy.context.collection.objects.link(obj)
    env.assign_material(obj, "Mat_WeedRust")
    env.apply_box_uv(obj, 1.4)
    env.join_and_export([obj], os.path.join(out_dir, "Prop_FernWeed_Clump.fbx"), "Prop_FernWeed_Clump")


# ---------------------------------------------------------------------------
# 2. FENCES, HEDGES & GARDEN WALLS (4.0m modular segments along X)
# ---------------------------------------------------------------------------

def build_fence_wood_picket(out_dir):
    env.clear_scene()
    objs = []
    # Concrete posts at ends & center (extending -0.45m down for hills!)
    for px in (-1.94, 0.0, 1.94):
        objs.append(env.make_box(f"Post_{px}", (0.12, 0.12, 1.60), (px, 0.0, 0.38), mat="Mat_Concrete", bevel=0.01))
    # Two horizontal wooden stringers
    for rz in (0.34, 0.88):
        objs.append(env.make_box(f"Rail_{rz}", (3.92, 0.06, 0.09), (0.0, 0.05, rz), mat="Mat_WoodWeathered"))
    # Vertical wooden slats (18 slats across 4m)
    for i in range(18):
        sx = -1.82 + i * (3.64 / 17.0)
        h_var = 1.12 + ((i * 7) % 3 - 1) * 0.03
        objs.append(env.make_box(f"Slat_{i}", (0.14, 0.035, h_var), (sx, 0.09, h_var * 0.5 + 0.04), mat="Mat_WoodWeathered"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Fence_WoodPicket_4m.fbx"), "Prop_Fence_WoodPicket_4m")


def build_fence_metal_mesh(out_dir):
    env.clear_scene()
    objs = []
    for px in (-1.95, 0.0, 1.95):
        objs.append(env.make_box(f"MPost_{px}", (0.08, 0.08, 1.80), (px, 0.0, 0.45), mat="Mat_MetalDark"))
    # Top/mid/bottom horizontal double-rod rails (German Stabmattenzaun)
    for rz in (0.18, 0.72, 1.28):
        objs.append(env.make_box(f"MRail_{rz}", (3.94, 0.04, 0.045), (0.0, 0.0, rz), mat="Mat_MetalDark"))
    # Vertical steel pickets
    for i in range(15):
        sx = -1.78 + i * (3.56 / 14.0)
        objs.append(env.make_box(f"MBar_{i}", (0.03, 0.03, 1.22), (sx, 0.0, 0.72), mat="Mat_MetalDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Fence_MetalMesh_4m.fbx"), "Prop_Fence_MetalMesh_4m")


def build_wall_garden_low(out_dir):
    env.clear_scene()
    objs = []
    # Clinker brick garden wall with -0.55m slope foundation
    objs.append(env.make_box("WallBody", (4.0, 0.34, 1.45), (0.0, 0.0, 0.175), mat="Mat_ClinkerBrick", uv_scale=0.45))
    objs.append(env.make_box("WallCoping", (4.06, 0.42, 0.10), (0.0, 0.0, 0.94), mat="Mat_Concrete", bevel=0.015))
    for px in (-1.92, 1.92):
        objs.append(env.make_box(f"Pier_{px}", (0.44, 0.44, 1.62), (px, 0.0, 0.26), mat="Mat_ClinkerBrick", uv_scale=0.45))
        objs.append(env.make_box(f"PierCap_{px}", (0.52, 0.52, 0.11), (px, 0.0, 1.12), mat="Mat_Concrete", bevel=0.02))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Wall_GardenLow_4m.fbx"), "Prop_Wall_GardenLow_4m")


def build_hedge_trimmed_4m(out_dir):
    env.clear_scene()
    objs = []
    # Main trimmed body extending -0.4m below ground for hills + organic top bumps
    objs.append(env.make_box("HedgeCore", (3.95, 0.85, 1.68), (0.0, 0.0, 0.44), mat="Mat_Hedge", bevel=0.14, uv_scale=0.6))
    for i, hx in enumerate((-1.4, -0.5, 0.45, 1.38)):
        objs.append(make_faceted_blob(f"HedgeTuft_{i}", 0.46, (hx, ((i % 2) * 0.12 - 0.06), 1.12), (1.15, 0.85, 0.65), "Mat_Hedge", seed=90 + i, jitter=0.20, subdiv=1))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Hedge_Trimmed_4m.fbx"), "Prop_Hedge_Trimmed_4m")


# ---------------------------------------------------------------------------
# 3. GARDENS, BACKYARD & BLOCK INFILL PROPS
# ---------------------------------------------------------------------------

def build_garden_gate_open_4m(out_dir):
    """4.0m modular wooden fence segment with two sturdy posts & a 110-deg open swung garden gate leaf (BUG-019)."""
    env.clear_scene()
    objs = []
    # Left & right short fence wings (-2.0..-0.86 and +0.86..+2.0) -> leaves 1.56m wide clear NavMesh opening!
    for side_sign in (-1.0, 1.0):
        outer_x = side_sign * 1.94
        gate_post_x = side_sign * 0.84
        # Outer concrete post & sturdy timber gate post (extending -0.50m into slope)
        objs.append(env.make_box(f"EndPost_{side_sign}", (0.12, 0.12, 1.66), (outer_x, 0.0, 0.34), mat="Mat_Concrete", bevel=0.01))
        objs.append(env.make_box(f"GatePost_{side_sign}", (0.14, 0.14, 1.82), (gate_post_x, 0.0, 0.42), mat="Mat_Concrete", bevel=0.012))
        objs.append(env.make_box(f"GatePostCap_{side_sign}", (0.18, 0.18, 0.06), (gate_post_x, 0.0, 1.34), mat="Mat_Concrete", bevel=0.008))
        wing_cx = side_sign * 1.39
        wing_w = 1.06
        for rz in (0.34, 0.88):
            objs.append(env.make_box(f"WingRail_{side_sign}_{rz}", (wing_w, 0.06, 0.09), (wing_cx, 0.05, rz), mat="Mat_WoodWeathered"))
        for k in range(5):
            sx = side_sign * (1.02 + k * 0.19)
            objs.append(env.make_box(f"WingSlat_{side_sign}_{k}", (0.13, 0.035, 1.12), (sx, 0.09, 0.60), mat="Mat_WoodWeathered"))

    # Swung-open wooden garden gate leaf hinged on left gate post (-0.77, 0.0) opened 108 deg inward (+Y)
    pivot = Vector((-0.77, 0.06, 0.0))
    open_ang = math.radians(108.0)
    gate_w = 1.18
    gate_parts = [
        env.make_box("GateStileL", (0.08, 0.055, 1.10), (0.04, 0.0, 0.62), mat="Mat_ShedDoorWood", bevel=0.006),
        env.make_box("GateStileR", (0.08, 0.055, 1.10), (gate_w - 0.04, 0.0, 0.62), mat="Mat_ShedDoorWood", bevel=0.006),
        env.make_box("GateRailTop", (gate_w, 0.055, 0.08), (gate_w * 0.5, 0.0, 1.08), mat="Mat_ShedDoorWood"),
        env.make_box("GateRailBot", (gate_w, 0.055, 0.08), (gate_w * 0.5, 0.0, 0.24), mat="Mat_ShedDoorWood"),
        env.make_box("GateBrace", (1.22, 0.04, 0.075), (gate_w * 0.5, -0.02, 0.66), rot=(0.0, -0.62, 0.0), mat="Mat_ShedDoorWood"),
        env.make_box("GateHingeTop", (0.28, 0.07, 0.045), (0.14, 0.0, 1.02), mat="Mat_MetalDark"),
        env.make_box("GateHingeBot", (0.28, 0.07, 0.045), (0.14, 0.0, 0.30), mat="Mat_MetalDark"),
        env.make_box("GateLatch", (0.09, 0.09, 0.05), (gate_w - 0.08, 0.0, 0.92), mat="Mat_MetalDark"),
    ]
    for k in range(6):
        px = 0.14 + k * 0.18
        gate_parts.append(env.make_box(f"GatePicket_{k}", (0.12, 0.032, 1.08), (px, 0.035, 0.64), mat="Mat_ShedDoorWood"))

    rot_m = Euler((0.0, 0.0, open_ang), 'XYZ')
    for gp in gate_parts:
        v = gp.location.copy()
        v.rotate(rot_m)
        gp.location = pivot + v
        gp.rotation_euler.z += open_ang
        objs.append(gp)

    env.join_and_export(objs, os.path.join(out_dir, "Prop_GardenGate_Open_4m.fbx"), "Prop_GardenGate_Open_4m")


def build_garden_shed(out_dir):
    env.clear_scene()
    objs = []
    w, d, h = 3.4, 2.8, 2.25
    # Deep concrete slope plinth (-1.2m to +0.15m)
    objs.append(env.make_box("ShedPlinth", (w + 0.16, d + 0.16, 1.35), (0, 0, -0.52), mat="Mat_Concrete", uv_scale=0.4))
    # Timber cabin body
    objs.append(env.make_box("ShedBody", (w, d, h), (0, 0, h * 0.5 + 0.10), mat="Mat_WoodWeathered", uv_scale=0.5))
    # Pitched gable roof with porch overhang
    objs.append(env.make_gable_prism("ShedRoof", w + 0.55, d + 0.85, 0.95, (0, -0.15, h + 0.10), ridge_along_y=False, mat="Mat_RoofSlate", uv_scale=0.45))

    # Readable weathered wooden shed door with planks, Z-brace, strap hinges & latch (fixes BUG-021 pitch-black door!)
    door_cx = -0.55
    door_y = -d * 0.5 - 0.03
    door_w, door_h = 0.90, 1.90
    # Door jamb surround frame
    objs.append(env.make_box("ShedDoorFrameL", (0.06, 0.10, door_h + 0.06), (door_cx - door_w * 0.5 - 0.02, door_y, 1.10), mat="Mat_Trim_WarmWood"))
    objs.append(env.make_box("ShedDoorFrameR", (0.06, 0.10, door_h + 0.06), (door_cx + door_w * 0.5 + 0.02, door_y, 1.10), mat="Mat_Trim_WarmWood"))
    objs.append(env.make_box("ShedDoorFrameT", (door_w + 0.14, 0.10, 0.07), (door_cx, door_y, 1.10 + door_h * 0.5 + 0.01), mat="Mat_Trim_WarmWood"))
    # Vertical wooden planks (5 slightly beveled slats in lighter weathered shed-door timber)
    n_planks = 5
    plank_w = (door_w - 0.02) / n_planks
    for pi in range(n_planks):
        px = door_cx - (door_w - 0.02) * 0.5 + (pi + 0.5) * plank_w
        objs.append(env.make_box(f"ShedDoorPlank_{pi}", (plank_w - 0.008, 0.06, door_h), (px, door_y, 1.08), mat="Mat_ShedDoorWood", bevel=0.006, uv_scale=0.75))
    # Horizontal top/bottom ledges + classic diagonal Z-brace
    objs.append(env.make_box("ShedDoorLedgeTop", (door_w - 0.04, 0.045, 0.11), (door_cx, door_y - 0.035, 1.78), mat="Mat_Trim_WarmWood", bevel=0.005))
    objs.append(env.make_box("ShedDoorLedgeBot", (door_w - 0.04, 0.045, 0.11), (door_cx, door_y - 0.035, 0.42), mat="Mat_Trim_WarmWood", bevel=0.005))
    objs.append(env.make_box("ShedDoorZBrace", (0.10, 0.04, 1.48), (door_cx, door_y - 0.032, 1.10), rot=(0.0, 0.50, 0.0), mat="Mat_Trim_WarmWood", bevel=0.005))
    # Iron strap hinges on left side + latch handle on right side
    objs.append(env.make_box("ShedHingeTop", (0.34, 0.03, 0.055), (door_cx - door_w * 0.5 + 0.18, door_y - 0.055, 1.78), mat="Mat_MetalDark"))
    objs.append(env.make_box("ShedHingeBot", (0.34, 0.03, 0.055), (door_cx - door_w * 0.5 + 0.18, door_y - 0.055, 0.42), mat="Mat_MetalDark"))
    objs.append(env.make_box("ShedHandlePlate", (0.05, 0.035, 0.18), (door_cx + door_w * 0.5 - 0.10, door_y - 0.055, 1.06), mat="Mat_MetalDark"))
    objs.append(env.make_box("ShedHandleLever", (0.13, 0.045, 0.035), (door_cx + door_w * 0.5 - 0.14, door_y - 0.085, 1.08), mat="Mat_Trim_Zinc"))

    # Lighter framed window with cross-mullions + subtle weathered wood shutter slats
    win_cx = 0.75
    win_z = 1.48
    objs.append(env.make_box("ShedWinFrame", (0.92, 0.12, 0.82), (win_cx, door_y, win_z), mat="Mat_Trim_WarmWood"))
    objs.append(env.make_box("ShedWinGlass", (0.76, 0.13, 0.66), (win_cx, door_y - 0.01, win_z), mat="Mat_ShedDoorWood"))
    objs.append(env.make_box("ShedWinMulV", (0.05, 0.15, 0.68), (win_cx, door_y - 0.02, win_z), mat="Mat_Trim_WarmWood"))
    objs.append(env.make_box("ShedWinMulH", (0.78, 0.15, 0.05), (win_cx, door_y - 0.02, win_z), mat="Mat_Trim_WarmWood"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_GardenShed.fbx"), "Prop_GardenShed")


def build_carport(out_dir):
    env.clear_scene()
    objs = []
    w, d, h = 3.3, 5.2, 2.45
    # 6 sturdy posts extending -0.6m into slope
    for sx in (-w * 0.46, w * 0.46):
        for sy in (-d * 0.42, 0.0, d * 0.42):
            objs.append(env.make_box(f"CPost_{sx}_{sy}", (0.14, 0.14, h + 0.6), (sx, sy, (h - 0.6) * 0.5), mat="Mat_WoodWeathered"))
    # Side beams + sloped flat metal roof
    for sx in (-w * 0.46, w * 0.46):
        objs.append(env.make_box(f"CBeam_{sx}", (0.14, d + 0.2, 0.18), (sx, 0.0, h), mat="Mat_WoodWeathered"))
    objs.append(env.make_box("CRoof", (w + 0.35, d + 0.45, 0.14), (0.0, 0.0, h + 0.14), rot=(0.0, 0.05, 0.0), mat="Mat_RoofSlate", bevel=0.02))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Carport.fbx"), "Prop_Carport")


def build_raised_garden_bed(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_box("BedFrame", (2.2, 1.15, 0.95), (0, 0, 0.22), mat="Mat_WoodWeathered", bevel=0.02, uv_scale=0.6))
    objs.append(env.make_box("BedSoil", (2.02, 0.98, 0.18), (0, 0, 0.64), mat="Mat_SoilDark", uv_scale=0.8))
    for i, bx in enumerate((-0.65, -0.15, 0.35, 0.72)):
        objs.append(make_faceted_blob(f"BedPlant_{i}", 0.22, (bx, ((i % 2) * 0.28 - 0.14), 0.78), (1.0, 1.0, 0.75), "Mat_Hedge" if i % 2 == 0 else "Mat_AutumnFoliageRust", seed=120 + i, jitter=0.24, subdiv=1))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_RaisedGardenBed.fbx"), "Prop_RaisedGardenBed")


def build_picnic_table(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_box("TableTop", (1.85, 0.82, 0.07), (0, 0, 0.76), mat="Mat_WoodWeathered", bevel=0.01))
    for sy in (-0.64, 0.64):
        objs.append(env.make_box(f"Bench_{sy}", (1.85, 0.30, 0.06), (0, sy, 0.44), mat="Mat_WoodWeathered", bevel=0.01))
    for sx in (-0.68, 0.68):
        objs.append(env.make_box(f"Cross_{sx}", (0.08, 1.48, 0.08), (sx, 0, 0.40), mat="Mat_MetalDark"))
        objs.append(env.make_box(f"LegA_{sx}", (0.08, 0.08, 0.92), (sx, -0.32, 0.36), rot=(0.28, 0, 0), mat="Mat_MetalDark"))
        objs.append(env.make_box(f"LegB_{sx}", (0.08, 0.08, 0.92), (sx, 0.32, 0.36), rot=(-0.28, 0, 0), mat="Mat_MetalDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_PicnicTable.fbx"), "Prop_PicnicTable")


def build_woodpile(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_box("PileBase", (2.1, 0.85, 0.30), (0, 0, 0.0), mat="Mat_Concrete"))
    objs.append(env.make_box("LogsMass", (1.92, 0.68, 1.25), (0, 0, 0.72), mat="Mat_WoodWeathered", bevel=0.04, uv_scale=0.9))
    for sx in (-0.98, 0.98):
        objs.append(env.make_box(f"WPost_{sx}", (0.09, 0.76, 1.55), (sx, 0, 0.82), mat="Mat_WoodWeathered"))
    objs.append(env.make_box("WRoof", (2.25, 0.98, 0.08), (0, 0, 1.62), rot=(0.12, 0, 0), mat="Mat_RoofSlate"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Woodpile.fbx"), "Prop_Woodpile")


def build_shipping_container(out_dir):
    env.clear_scene()
    objs = []
    w, d, h = 2.44, 6.06, 2.59
    objs.append(env.make_box("ContainerPlinth", (w, d, 0.65), (0, 0, -0.30), mat="Mat_Concrete"))
    objs.append(env.make_box("ContainerCore", (w, d, h), (0, 0, h * 0.5), mat="Mat_ContainerRust", bevel=0.03, uv_scale=0.4))
    # Corrugation ribs along both long sides
    for i in range(11):
        ry = -2.65 + i * 0.53
        for sx in (-w * 0.5 - 0.03, w * 0.5 + 0.03):
            objs.append(env.make_box(f"Rib_{i}_{sx}", (0.07, 0.18, h - 0.24), (sx, ry, h * 0.5), mat="Mat_ContainerRust"))
    # Corner castings & lock bars
    for sx in (-0.4, 0.4):
        objs.append(env.make_cylinder(f"LockBar_{sx}", 0.03, h - 0.3, 8, (sx, -d * 0.5 - 0.04, h * 0.5), (0, 0, 0), "Mat_MetalDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_ShippingContainer_6m.fbx"), "Prop_ShippingContainer_6m")


# ---------------------------------------------------------------------------
# 4. STREETSCAPE DETAILS
# ---------------------------------------------------------------------------

def build_park_bench(out_dir):
    env.clear_scene()
    objs = []
    for sx in (-0.72, 0.72):
        objs.append(env.make_box(f"Leg_{sx}", (0.07, 0.52, 0.62), (sx, 0, 0.20), mat="Mat_MetalDark"))
        objs.append(env.make_box(f"BackPost_{sx}", (0.06, 0.07, 0.55), (sx, 0.24, 0.68), rot=(-0.18, 0, 0), mat="Mat_MetalDark"))
    for sy in (-0.16, 0.0, 0.16):
        objs.append(env.make_box(f"Seat_{sy}", (1.72, 0.13, 0.045), (0, sy, 0.46), mat="Mat_WoodWeathered", bevel=0.008))
    for sz in (0.68, 0.84):
        objs.append(env.make_box(f"Back_{sz}", (1.72, 0.045, 0.12), (0, 0.24 + (sz - 0.68) * 0.18, sz), rot=(-0.18, 0, 0), mat="Mat_WoodWeathered", bevel=0.008))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_ParkBench.fbx"), "Prop_ParkBench")


def build_street_sign_de(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_cylinder("SignPole", 0.036, 2.85, 8, (0, 0, 1.25), (0, 0, 0), "Mat_MetalDark"))
    # Diamond German Vorfahrt / Priority sign (yellow center + dark metal rim)
    objs.append(env.make_box("SignRim", (0.58, 0.03, 0.58), (0, -0.045, 2.38), rot=(0, math.pi * 0.25, 0), mat="Mat_Concrete"))
    objs.append(env.make_box("SignFace", (0.44, 0.036, 0.44), (0, -0.050, 2.38), rot=(0, math.pi * 0.25, 0), mat="Mat_QuarantineYellow"))
    # Small white/grey street name plaque below
    objs.append(env.make_box("StreetNamePlate", (0.68, 0.03, 0.16), (0.22, -0.04, 1.88), mat="Mat_Concrete"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_StreetSign_DE.fbx"), "Prop_StreetSign_DE")


def build_utility_box_de(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_box("BoxPlinth", (1.06, 0.52, 0.55), (0, 0, 0.02), mat="Mat_Concrete"))
    objs.append(env.make_box("BoxBody", (0.98, 0.44, 1.18), (0, 0, 0.85), mat="Mat_Plaster", bevel=0.025))
    objs.append(env.make_box("BoxCap", (1.04, 0.48, 0.08), (0, 0, 1.46), mat="Mat_MetalDark", bevel=0.015))
    objs.append(env.make_box("BoxSeam", (0.04, 0.46, 0.96), (0, 0, 0.84), mat="Mat_MetalDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_UtilityBox_DE.fbx"), "Prop_UtilityBox_DE")


def build_bollard_de(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_cylinder("BollardPost", 0.068, 1.12, 10, (0, 0, 0.42), (0, 0, 0), "Mat_MetalDark"))
    objs.append(env.make_cylinder("BollardBand", 0.072, 0.14, 10, (0, 0, 0.78), (0, 0, 0), "Mat_QuarantineYellow"))
    objs.append(env.make_cylinder("BollardCap", 0.075, 0.04, 10, (0, 0, 0.99), (0, 0, 0), "Mat_MetalDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Bollard_DE.fbx"), "Prop_Bollard_DE")


def build_planter_box(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_box("PlanterBody", (1.35, 1.35, 0.82), (0, 0, 0.25), mat="Mat_Concrete", bevel=0.04, uv_scale=0.5))
    objs.append(env.make_box("PlanterSoil", (1.15, 1.15, 0.12), (0, 0, 0.63), mat="Mat_SoilDark"))
    objs.append(make_faceted_blob("PlanterShrubA", 0.46, (0.0, 0.0, 0.98), (1.15, 1.15, 0.85), "Mat_Hedge", seed=151, jitter=0.22, subdiv=1))
    objs.append(make_faceted_blob("PlanterShrubB", 0.32, (0.28, -0.22, 0.95), (1.0, 1.0, 0.8), "Mat_AutumnFoliageOchre", seed=152, jitter=0.22, subdiv=1))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_PlanterBox.fbx"), "Prop_PlanterBox")


# ---------------------------------------------------------------------------
# 5. ADDITIONAL VEHICLE VARIANTS (Clean European Proportions)
# ---------------------------------------------------------------------------

def _build_vehicle_common(out_dir, filename, obj_name, body_mat, body_size, cabin_size, cabin_loc, has_rack=False):
    env.clear_scene()
    objs = []
    bw, bd, bh = body_size
    cw, cd, ch = cabin_size
    # Lower chassis
    objs.append(env.make_box("Chassis", (bw, bd, bh), (0, 0, 0.34 + bh * 0.5), mat=body_mat, bevel=0.08, uv_scale=0.5))
    # Upper cabin
    objs.append(env.make_box("Cabin", (cw, cd, ch), cabin_loc, mat=body_mat, bevel=0.07, uv_scale=0.5))
    # Darkened windows wrap (clean automotive glass, zero house blind stripes — BUG-026)
    objs.append(env.make_box("GlassSide", (cw + 0.04, cd - 0.28, ch * 0.62), (cabin_loc[0], cabin_loc[1], cabin_loc[2] + 0.03), mat="Mat_VehicleGlass_Dark"))
    objs.append(env.make_box("GlassFrontBack", (cw - 0.24, cd + 0.04, ch * 0.60), (cabin_loc[0], cabin_loc[1], cabin_loc[2] + 0.02), mat="Mat_VehicleGlass_Dark"))
    # Bumpers & grille
    objs.append(env.make_box("BumperF", (bw + 0.04, 0.20, 0.26), (0, -bd * 0.5 - 0.02, 0.42), mat="Mat_RubberDark", bevel=0.03))
    objs.append(env.make_box("BumperR", (bw + 0.04, 0.20, 0.26), (0, bd * 0.5 + 0.02, 0.42), mat="Mat_RubberDark", bevel=0.03))
    # Headlights & Taillights
    for sx in (-bw * 0.34, bw * 0.34):
        objs.append(env.make_box(f"Headlight_{sx}", (0.30, 0.06, 0.14), (sx, -bd * 0.5 - 0.02, 0.72), mat="Mat_Concrete"))
        objs.append(env.make_box(f"Taillight_{sx}", (0.30, 0.06, 0.14), (sx, bd * 0.5 + 0.02, 0.72), mat="Mat_MedicalRed"))
    # 4 Wheels
    wheel_y = bd * 0.31
    for sx in (-bw * 0.48, bw * 0.48):
        for sy in (-wheel_y, wheel_y):
            objs.append(env.make_cylinder(f"Tire_{sx}_{sy}", 0.33, 0.24, 12, (sx, sy, 0.33), (0, math.pi * 0.5, 0), "Mat_RubberDark"))
            objs.append(env.make_cylinder(f"Rim_{sx}_{sy}", 0.19, 0.26, 10, (sx, sy, 0.33), (0, math.pi * 0.5, 0), "Mat_MetalDark"))
    if has_rack:
        for sx in (-cw * 0.40, cw * 0.40):
            objs.append(env.make_box(f"RoofRail_{sx}", (0.05, cd * 0.78, 0.07), (sx, cabin_loc[1], cabin_loc[2] + ch * 0.5 + 0.05), mat="Mat_MetalDark"))
    env.join_and_export(objs, os.path.join(out_dir, filename), obj_name)


def build_vehicles_v2(out_dir):
    # Compact European Sedan/Hatchback (Silver-Slate)
    _build_vehicle_common(
        out_dir, "Prop_Car_Sedan_Silver.fbx", "Prop_Car_Sedan_Silver", "Mat_CarBodySilver",
        body_size=(1.78, 4.25, 0.62), cabin_size=(1.54, 2.15, 0.56), cabin_loc=(0, 0.18, 1.20), has_rack=False
    )
    # European Kombi / Station Wagon (Muted Olive)
    _build_vehicle_common(
        out_dir, "Prop_Car_Wagon_Olive.fbx", "Prop_Car_Wagon_Olive", "Mat_CarBodyOlive",
        body_size=(1.84, 4.68, 0.66), cabin_size=(1.60, 2.85, 0.62), cabin_loc=(0, 0.32, 1.26), has_rack=True
    )
    # European Delivery Van / Kleintransporter (Weathered Off-White)
    _build_vehicle_common(
        out_dir, "Prop_Van_Delivery_White.fbx", "Prop_Van_Delivery_White", "Mat_CarBodyWhite",
        body_size=(2.02, 5.15, 0.82), cabin_size=(1.94, 3.85, 1.18), cabin_loc=(0, 0.38, 1.66), has_rack=True
    )


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else os.path.abspath("Assets/_Project/Art/Models/Environment/V2")
    os.makedirs(out_dir, exist_ok=True)

    # 1. Vegetation — OWNED BY Tools/Blender/build_vegetation_v3.py (Pipeline v3 alpha-cutout leaf-card trees, bushes, grass & ferns)!
    # NEVER overwrite the 7 v3 foliage FBXs here unless --include-legacy-vegetation is explicitly passed.
    if "--include-legacy-vegetation" in argv:
        build_tree_autumn_oak(out_dir)
        build_tree_birch(out_dir)
        build_tree_spruce(out_dir)
        build_tree_bare_autumn(out_dir)
        build_bush_cluster(out_dir)
        build_grass_clump(out_dir)
        build_fern_weed_clump(out_dir)
    else:
        print("[ZSE BLENDER] Skipping legacy v2 vegetation (protected: managed by Tools/Blender/build_vegetation_v3.py)")

    # 2. Fences, Hedges & Walls
    build_fence_wood_picket(out_dir)
    build_fence_metal_mesh(out_dir)
    build_wall_garden_low(out_dir)
    build_hedge_trimmed_4m(out_dir)
    build_garden_gate_open_4m(out_dir)

    # 3. Gardens & Infill
    build_garden_shed(out_dir)
    build_carport(out_dir)
    build_raised_garden_bed(out_dir)
    build_picnic_table(out_dir)
    build_woodpile(out_dir)
    build_shipping_container(out_dir)

    # 4. Streetscape Details
    build_park_bench(out_dir)
    build_street_sign_de(out_dir)
    build_utility_box_de(out_dir)
    build_bollard_de(out_dir)
    build_planter_box(out_dir)

    # 5. Vehicles
    build_vehicles_v2(out_dir)

    print(f"[ZSE BLENDER] WorldGen Pipeline v2 asset pack (25 FBX assets) generated in {out_dir}")


if __name__ == "__main__":
    main()
