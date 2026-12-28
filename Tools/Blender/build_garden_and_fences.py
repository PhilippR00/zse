"""
ZSE — Single-Owner Blender 5.0 Builder (v4 Upgraded): Garden, Fences, Block-Infill & Outdoor Furniture Props.
Sole owner of the exact 17 active outdoor parcel/garden/fence/street props under
Assets/_Project/Art/Models/Environment/V2/:
  - Prop_Fence_WoodPicket_4m.fbx
  - Prop_Fence_MetalMesh_4m.fbx
  - Prop_Wall_GardenLow_4m.fbx
  - Prop_Hedge_Trimmed_4m.fbx             (v4: organic sculpted multi-cluster hedge silhouette!)
  - Prop_GardenGate_Open_4m.fbx           (108-deg open wood picket gate leaf, BUG-019)
  - Prop_GardenGate_MetalMesh_Open_4m.fbx (108-deg open dark metal mesh gate leaf, Issue #89)
  - Prop_GardenGate_BrickWall_Open_4m.fbx (108-deg open wrought-iron gate in clinker brick wall, Issue #89)
  - Prop_GardenGate_Hedge_Open_4m.fbx     (108-deg open dark metal gate in trimmed hedge, Issue #89)
  - Prop_GardenShed.fbx                   (v4: Z-brace plank door Mat_ShedDoorWood [Check L!], trim, gutter)
  - Prop_Carport.fbx                 (v4: post shoes, knee braces, rafters, fascia)
  - Prop_RaisedGardenBed.fbx         (v4: stacked sleeper planks, corner posts, soil, herbs)
  - Prop_PicnicTable.fbx             (v4: multi-plank top & benches, A-frame braces)
  - Prop_Woodpile.fbx                (v4: real stacked round firewood logs under roof!)
  - Prop_ShippingContainer_6m.fbx    (v4: corner castings, lock rods, hinges, vents, ribs)
  - Prop_ParkBench.fbx               (v4: curved armrests, multi-slat seat/back)
  - Prop_UtilityBox_DE.fbx           (v4: beveled cabinet, louvers, hinges, handle, plinth)
  - Prop_PlanterBox.fbx              (v4: recessed rim, coping lip, sculpted autumn shrubs)

NOTE: Vegetation is exclusively owned by Tools/Blender/build_vegetation_v3.py.
      All bevel calls explicitly pass profile=0.5 for Blender 5.0 compatibility.
"""

import math
import os
import random
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

sys.path.insert(0, os.path.dirname(__file__))
import blender_common as env


def make_bevel_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete", bevel=0.008, segs=2, uv_scale=0.45):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        max_b = min(size) * 0.42
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=min(bevel, max_b), segments=segs, profile=0.5, affect="EDGES", clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    env.assign_material(obj, mat)
    env.apply_box_uv(obj, uv_scale)
    return obj


# ---------------------------------------------------------------------------
# 1. FENCES, HEDGES & GARDEN WALLS (4.0m modular segments along X)
# ---------------------------------------------------------------------------

def build_fence_wood_picket(out_dir):
    env.clear_scene()
    objs = []
    for px in (-1.94, 0.0, 1.94):
        objs.append(make_bevel_box(f"Post_{px}", (0.125, 0.125, 1.62), (px, 0.0, 0.39), mat="Mat_Concrete", bevel=0.012))
        objs.append(make_bevel_box(f"PostCap_{px}", (0.165, 0.165, 0.048), (px, 0.0, 1.22), mat="Mat_Concrete", bevel=0.010))
    for rz in (0.32, 0.86):
        objs.append(make_bevel_box(f"Rail_{rz}", (3.92, 0.055, 0.085), (0.0, 0.048, rz), mat="Mat_WoodWeathered", bevel=0.006))
    for i in range(18):
        sx = -1.82 + i * (3.64 / 17.0)
        h_var = 1.12 + ((i * 7) % 3 - 1) * 0.025
        objs.append(make_bevel_box(f"Slat_{i}", (0.14, 0.032, h_var), (sx, 0.088, h_var * 0.5 + 0.04), mat="Mat_WoodWeathered", bevel=0.006))
        objs.append(make_bevel_box(f"SlatCap_{i}", (0.10, 0.032, 0.055), (sx, 0.088, h_var + 0.052), (0, math.pi * 0.25, 0), mat="Mat_WoodWeathered", bevel=0.004))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Fence_WoodPicket_4m.fbx"), "Prop_Fence_WoodPicket_4m")


def build_fence_metal_mesh(out_dir):
    env.clear_scene()
    objs = []
    for px in (-1.95, 0.0, 1.95):
        objs.append(make_bevel_box(f"MPost_{px}", (0.075, 0.075, 1.82), (px, 0.0, 0.46), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"MCap_{px}", (0.092, 0.092, 0.028), (px, 0.0, 1.38), mat="Mat_MetalDark", bevel=0.005))
        for cz in (0.34, 0.80, 1.24):
            objs.append(make_bevel_box(f"Clamp_{px}_{cz}", (0.095, 0.092, 0.038), (px, 0.0, cz), mat="Mat_Trim_Zinc", bevel=0.004))
    for rz in (0.18, 0.72, 1.26):
        objs.append(make_bevel_box(f"MRail_{rz}", (3.94, 0.042, 0.042), (0.0, 0.0, rz), mat="Mat_MetalDark", bevel=0.005))
    for i in range(19):
        sx = -1.82 + i * (3.64 / 18.0)
        objs.append(make_bevel_box(f"MBar_{i}", (0.022, 0.022, 1.24), (sx, 0.0, 0.73), mat="Mat_MetalDark", bevel=0.004))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Fence_MetalMesh_4m.fbx"), "Prop_Fence_MetalMesh_4m")


def build_fence_metal_wall_4m(out_dir):
    """Issue #192: Tall opaque industrial corrugated steel perimeter wall (4.0m wide, 2.65m tall above ground, -0.55m buried skirt)."""
    env.clear_scene()
    objs = []
    # Concrete base plinth curb (-0.55m..+0.26m so zero gaps ever appear on slopes!)
    objs.append(make_bevel_box("MW_Curb", (4.02, 0.24, 0.81), (0.0, 0.0, -0.145), mat="Mat_Concrete", bevel=0.012, uv_scale=0.45))
    # Heavy H-beam galvanized/dark steel posts at ends and midpoint
    for px in (-1.94, 0.0, 1.94):
        objs.append(make_bevel_box(f"MW_PostWeb_{px}", (0.12, 0.16, 3.24), (px, 0.0, 1.07), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_bevel_box(f"MW_PostFlangeF_{px}", (0.16, 0.032, 3.24), (px, -0.085, 1.07), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_bevel_box(f"MW_PostFlangeB_{px}", (0.16, 0.032, 3.24), (px, 0.085, 1.07), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_bevel_box(f"MW_PostCap_{px}", (0.18, 0.22, 0.045), (px, 0.0, 2.71), mat="Mat_Trim_Zinc", bevel=0.006))
    # Solid opaque backing sheet + trapezoidal corrugated vertical steel ribs (both sides -> solid sightline blocker!)
    objs.append(make_bevel_box("MW_SheetCore", (3.92, 0.052, 2.38), (0.0, 0.0, 1.44), mat="Mat_Trim_Zinc", bevel=0.004, uv_scale=0.45))
    rib_count = 16
    for ri in range(rib_count):
        rx = -1.78 + ri * (3.56 / (rib_count - 1))
        if abs(rx) < 0.11:
            continue
        objs.append(make_bevel_box(f"MW_RibF_{ri}", (0.095, 0.032, 2.34), (rx, -0.038, 1.44), mat="Mat_Trim_Zinc", bevel=0.006, uv_scale=0.45))
        objs.append(make_bevel_box(f"MW_RibB_{ri}", (0.095, 0.032, 2.34), (rx, 0.038, 1.44), mat="Mat_Trim_Zinc", bevel=0.006, uv_scale=0.45))
    # Horizontal stiffening girts + galvanized top cap coping channel
    for rz in (0.36, 1.44, 2.58):
        objs.append(make_bevel_box(f"MW_Girt_{rz:.2f}", (3.96, 0.118, 0.085), (0.0, 0.0, rz), mat="Mat_MetalDark", bevel=0.008))
    objs.append(make_bevel_box("MW_TopCap", (4.04, 0.165, 0.058), (0.0, 0.0, 2.66), mat="Mat_MetalDark", bevel=0.008))
    # Subtle rusted anti-climb angled outrigger trim along top
    for ox in (-1.94, -0.97, 0.0, 0.97, 1.94):
        objs.append(make_bevel_box(f"MW_Spike_{ox:.2f}", (0.035, 0.035, 0.24), (ox, 0.0, 2.79), mat="Mat_MetalDark", bevel=0.004))
    objs.append(make_bevel_box("MW_TopWireA", (3.96, 0.018, 0.018), (0.0, -0.04, 2.86), mat="Mat_MetalDark"))
    objs.append(make_bevel_box("MW_TopWireB", (3.96, 0.018, 0.018), (0.0, 0.04, 2.86), mat="Mat_MetalDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Fence_MetalWall_4m_V4.fbx"), "Prop_Fence_MetalWall_4m_V4")


def build_wall_garden_low(out_dir):
    env.clear_scene()
    objs = []
    objs.append(make_bevel_box("WallBody", (4.0, 0.34, 1.45), (0.0, 0.0, 0.175), mat="Mat_ClinkerBrick", bevel=0.010, uv_scale=0.45))
    objs.append(make_bevel_box("WallPlinth", (4.02, 0.38, 0.24), (0.0, 0.0, -0.35), mat="Mat_Concrete", bevel=0.010, uv_scale=0.45))
    objs.append(make_bevel_box("WallCoping", (4.06, 0.44, 0.095), (0.0, 0.0, 0.94), mat="Mat_Concrete", bevel=0.018))
    for px in (-1.92, 1.92):
        objs.append(make_bevel_box(f"Pier_{px}", (0.44, 0.44, 1.62), (px, 0.0, 0.26), mat="Mat_ClinkerBrick", bevel=0.012, uv_scale=0.45))
        objs.append(make_bevel_box(f"PierCap_{px}", (0.54, 0.54, 0.085), (px, 0.0, 1.11), mat="Mat_Concrete", bevel=0.022))
        objs.append(make_bevel_box(f"PierCrown_{px}", (0.40, 0.40, 0.055), (px, 0.0, 1.175), mat="Mat_Concrete", bevel=0.016))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Wall_GardenLow_4m.fbx"), "Prop_Wall_GardenLow_4m")


def build_hedge_trimmed_4m(out_dir):
    """v4 sculpted organic privet/thuja hedge — zero boxy slab silhouette!"""
    env.clear_scene()
    objs = []
    rng = random.Random(77)
    # Recessed lower woody/shaded core (-0.38m below ground for hills)
    objs.append(make_bevel_box("HedgeInner", (3.72, 0.54, 1.24), (0.0, 0.0, 0.24), mat="Mat_Hedge", bevel=0.16, segs=2, uv_scale=0.65))
    # Layered organic foliage cushions wrapping front, back, ends, and softly rounded crown
    for i in range(9):
        hx = -1.68 + i * 0.42 + rng.uniform(-0.06, 0.06)
        hy = rng.uniform(-0.10, 0.10)
        hz = 0.44 + rng.uniform(-0.08, 0.08)
        objs.append(env.make_faceted_blob(
            f"HedgeLo_{i}", 0.44, (hx, hy, hz),
            (1.12, rng.uniform(0.92, 1.15), rng.uniform(0.95, 1.12)),
            "Mat_Hedge", seed=200 + i, jitter=0.22, subdiv=2))
    for i in range(8):
        hx = -1.52 + i * 0.435 + rng.uniform(-0.06, 0.06)
        hy = rng.uniform(-0.09, 0.09)
        hz = 0.96 + rng.uniform(-0.08, 0.10)
        objs.append(env.make_faceted_blob(
            f"HedgeTop_{i}", 0.40, (hx, hy, hz),
            (1.18, rng.uniform(0.84, 1.04), rng.uniform(0.72, 0.92)),
            "Mat_Hedge", seed=300 + i, jitter=0.24, subdiv=2))
    # Subtle woody tufts along the front skirt
    for i in range(5):
        hx = -1.55 + i * 0.78
        objs.append(env.make_faceted_blob(f"HedgeCrown_{i}", 0.30, (hx, rng.uniform(-0.12, 0.12), 1.20),
                                          (1.25, 0.85, 0.62), "Mat_Hedge", seed=400 + i, jitter=0.24, subdiv=1))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Hedge_Trimmed_4m.fbx"), "Prop_Hedge_Trimmed_4m")


def build_garden_gate_open_4m(out_dir):
    env.clear_scene()
    objs = []
    for side_sign in (-1.0, 1.0):
        outer_x = side_sign * 1.94
        gate_post_x = side_sign * 0.84
        objs.append(make_bevel_box(f"EndPost_{side_sign}", (0.125, 0.125, 1.66), (outer_x, 0.0, 0.34), mat="Mat_Concrete", bevel=0.012))
        objs.append(make_bevel_box(f"GatePost_{side_sign}", (0.145, 0.145, 1.82), (gate_post_x, 0.0, 0.42), mat="Mat_Concrete", bevel=0.014))
        objs.append(make_bevel_box(f"GatePostCap_{side_sign}", (0.195, 0.195, 0.06), (gate_post_x, 0.0, 1.35), mat="Mat_Concrete", bevel=0.012))
        wing_cx = side_sign * 1.39
        for rz in (0.34, 0.88):
            objs.append(make_bevel_box(f"WingRail_{side_sign}_{rz}", (1.06, 0.055, 0.085), (wing_cx, 0.048, rz), mat="Mat_WoodWeathered", bevel=0.005))
        for k in range(5):
            sx = side_sign * (1.02 + k * 0.19)
            objs.append(make_bevel_box(f"WingSlat_{side_sign}_{k}", (0.13, 0.032, 1.12), (sx, 0.088, 0.60), mat="Mat_WoodWeathered", bevel=0.005))

    pivot = Vector((-0.77, 0.06, 0.0))
    open_ang = math.radians(108.0)
    gate_w = 1.18
    gate_parts = [
        make_bevel_box("GateStileL", (0.08, 0.055, 1.10), (0.04, 0.0, 0.62), mat="Mat_ShedDoorWood", bevel=0.007),
        make_bevel_box("GateStileR", (0.08, 0.055, 1.10), (gate_w - 0.04, 0.0, 0.62), mat="Mat_ShedDoorWood", bevel=0.007),
        make_bevel_box("GateRailTop", (gate_w, 0.055, 0.08), (gate_w * 0.5, 0.0, 1.08), mat="Mat_ShedDoorWood", bevel=0.006),
        make_bevel_box("GateRailBot", (gate_w, 0.055, 0.08), (gate_w * 0.5, 0.0, 0.24), mat="Mat_ShedDoorWood", bevel=0.006),
        make_bevel_box("GateBrace", (1.22, 0.04, 0.075), (gate_w * 0.5, -0.02, 0.66), rot=(0.0, -0.62, 0.0), mat="Mat_ShedDoorWood", bevel=0.005),
        make_bevel_box("GateHingeTop", (0.30, 0.072, 0.045), (0.15, 0.0, 1.02), mat="Mat_MetalDark", bevel=0.004),
        make_bevel_box("GateHingeBot", (0.30, 0.072, 0.045), (0.15, 0.0, 0.30), mat="Mat_MetalDark", bevel=0.004),
        make_bevel_box("GateLatch", (0.10, 0.095, 0.052), (gate_w - 0.08, 0.0, 0.92), mat="Mat_MetalDark", bevel=0.006),
    ]
    for k in range(6):
        px = 0.14 + k * 0.18
        gate_parts.append(make_bevel_box(f"GatePicket_{k}", (0.12, 0.030, 1.08), (px, 0.035, 0.64), mat="Mat_ShedDoorWood", bevel=0.005))

    rot_m = Euler((0.0, 0.0, open_ang), "XYZ")
    for gp in gate_parts:
        v = gp.location.copy()
        v.rotate(rot_m)
        gp.location = pivot + v
        gp.rotation_euler.z += open_ang
        objs.append(gp)

    env.join_and_export(objs, os.path.join(out_dir, "Prop_GardenGate_Open_4m.fbx"), "Prop_GardenGate_Open_4m")


def _apply_gate_swing(gate_parts, pivot, open_ang_rad, dst_objs):
    rot_m = Euler((0.0, 0.0, open_ang_rad), "XYZ")
    for gp in gate_parts:
        v = gp.location.copy()
        v.rotate(rot_m)
        gp.location = pivot + v
        gp.rotation_euler.z += open_ang_rad
        dst_objs.append(gp)


def build_garden_gate_metal_mesh_open_4m(out_dir):
    """Matching 4.0m 108-deg open metal mesh gate for Prop_Fence_MetalMesh_4m."""
    env.clear_scene()
    objs = []
    for side_sign in (-1.0, 1.0):
        outer_x = side_sign * 1.95
        gate_post_x = side_sign * 0.84
        # Outer seam posts match Prop_Fence_MetalMesh_4m exactly
        objs.append(make_bevel_box(f"EndPost_{side_sign}", (0.075, 0.075, 1.82), (outer_x, 0.0, 0.46), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"EndCap_{side_sign}", (0.092, 0.092, 0.028), (outer_x, 0.0, 1.38), mat="Mat_MetalDark", bevel=0.005))
        # Slightly sturdier flanking gate posts (+/-0.84m -> ~1.68m post-center opening)
        objs.append(make_bevel_box(f"GatePost_{side_sign}", (0.095, 0.095, 1.88), (gate_post_x, 0.0, 0.49), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"GatePostCap_{side_sign}", (0.118, 0.118, 0.034), (gate_post_x, 0.0, 1.445), mat="Mat_MetalDark", bevel=0.005))
        for cz in (0.34, 0.80, 1.24):
            objs.append(make_bevel_box(f"EndClamp_{side_sign}_{cz}", (0.095, 0.092, 0.038), (outer_x, 0.0, cz), mat="Mat_Trim_Zinc", bevel=0.004))
            objs.append(make_bevel_box(f"GateClamp_{side_sign}_{cz}", (0.115, 0.112, 0.040), (gate_post_x, 0.0, cz), mat="Mat_Trim_Zinc", bevel=0.004))
        wing_cx = side_sign * 1.395
        for rz in (0.18, 0.72, 1.26):
            objs.append(make_bevel_box(f"WingRail_{side_sign}_{rz}", (1.08, 0.042, 0.042), (wing_cx, 0.0, rz), mat="Mat_MetalDark", bevel=0.005))
        for k in range(5):
            sx = side_sign * (0.99 + k * 0.20)
            objs.append(make_bevel_box(f"WingBar_{side_sign}_{k}", (0.022, 0.022, 1.24), (sx, 0.0, 0.73), mat="Mat_MetalDark", bevel=0.004))

    pivot = Vector((-0.79, 0.03, 0.0))
    open_ang = math.radians(108.0)
    gate_w = 1.18
    gate_parts = [
        make_bevel_box("GateStileL", (0.055, 0.055, 1.24), (0.028, 0.0, 0.72), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("GateStileR", (0.055, 0.055, 1.24), (gate_w - 0.028, 0.0, 0.72), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("GateRailTop", (gate_w, 0.048, 0.048), (gate_w * 0.5, 0.0, 1.26), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("GateRailMid", (gate_w, 0.042, 0.042), (gate_w * 0.5, 0.0, 0.72), mat="Mat_MetalDark", bevel=0.004),
        make_bevel_box("GateRailBot", (gate_w, 0.048, 0.048), (gate_w * 0.5, 0.0, 0.18), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("GateHingeTop", (0.14, 0.072, 0.046), (0.05, 0.0, 1.08), mat="Mat_Trim_Zinc", bevel=0.004),
        make_bevel_box("GateHingeBot", (0.14, 0.072, 0.046), (0.05, 0.0, 0.34), mat="Mat_Trim_Zinc", bevel=0.004),
        make_bevel_box("GateLatch", (0.10, 0.088, 0.050), (gate_w - 0.06, 0.0, 0.88), mat="Mat_Trim_Zinc", bevel=0.005),
        make_bevel_box("GateHandle", (0.042, 0.115, 0.028), (gate_w - 0.08, 0.0, 0.94), mat="Mat_Trim_Zinc", bevel=0.004),
    ]
    for k in range(6):
        px = 0.15 + k * 0.175
        gate_parts.append(make_bevel_box(f"GateBar_{k}", (0.022, 0.022, 1.22), (px, 0.0, 0.73), mat="Mat_MetalDark", bevel=0.004))

    _apply_gate_swing(gate_parts, pivot, open_ang, objs)
    env.join_and_export(objs, os.path.join(out_dir, "Prop_GardenGate_MetalMesh_Open_4m.fbx"), "Prop_GardenGate_MetalMesh_Open_4m")


def build_garden_gate_brick_wall_open_4m(out_dir):
    """Matching 4.0m 108-deg open wrought-iron gate flanked by clinker brick wings for Prop_Wall_GardenLow_4m."""
    env.clear_scene()
    objs = []
    for side_sign in (-1.0, 1.0):
        outer_x = side_sign * 1.92
        gate_pier_x = side_sign * 1.06  # 0.44m piers -> exact 1.68m clear brick opening
        wing_cx = side_sign * 1.49
        # Clinker brick wing + concrete plinth/coping matching Prop_Wall_GardenLow_4m
        objs.append(make_bevel_box(f"WingBody_{side_sign}", (0.86, 0.34, 1.45), (wing_cx, 0.0, 0.175), mat="Mat_ClinkerBrick", bevel=0.010, uv_scale=0.45))
        objs.append(make_bevel_box(f"WingPlinth_{side_sign}", (0.90, 0.38, 0.24), (wing_cx, 0.0, -0.35), mat="Mat_Concrete", bevel=0.010, uv_scale=0.45))
        objs.append(make_bevel_box(f"WingCoping_{side_sign}", (0.92, 0.44, 0.095), (wing_cx, 0.0, 0.94), mat="Mat_Concrete", bevel=0.018))
        # Outer seam pier matching Prop_Wall_GardenLow_4m
        objs.append(make_bevel_box(f"EndPier_{side_sign}", (0.44, 0.44, 1.62), (outer_x, 0.0, 0.26), mat="Mat_ClinkerBrick", bevel=0.012, uv_scale=0.45))
        objs.append(make_bevel_box(f"EndPierCap_{side_sign}", (0.54, 0.54, 0.085), (outer_x, 0.0, 1.11), mat="Mat_Concrete", bevel=0.022))
        objs.append(make_bevel_box(f"EndPierCrown_{side_sign}", (0.40, 0.40, 0.055), (outer_x, 0.0, 1.175), mat="Mat_Concrete", bevel=0.016))
        # Slightly taller flanking gate piers
        objs.append(make_bevel_box(f"GatePier_{side_sign}", (0.44, 0.44, 1.72), (gate_pier_x, 0.0, 0.31), mat="Mat_ClinkerBrick", bevel=0.012, uv_scale=0.45))
        objs.append(make_bevel_box(f"GatePierCap_{side_sign}", (0.54, 0.54, 0.090), (gate_pier_x, 0.0, 1.21), mat="Mat_Concrete", bevel=0.022))
        objs.append(make_bevel_box(f"GatePierCrown_{side_sign}", (0.40, 0.40, 0.060), (gate_pier_x, 0.0, 1.28), mat="Mat_Concrete", bevel=0.016))

    pivot = Vector((-0.82, 0.04, 0.0))
    open_ang = math.radians(108.0)
    gate_w = 1.20
    gate_parts = [
        make_bevel_box("IronStileL", (0.048, 0.048, 1.08), (0.024, 0.0, 0.64), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("IronStileR", (0.048, 0.048, 1.08), (gate_w - 0.024, 0.0, 0.64), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("IronRailTop", (gate_w, 0.044, 0.044), (gate_w * 0.5, 0.0, 1.08), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("IronRailMid", (gate_w, 0.036, 0.036), (gate_w * 0.5, 0.0, 0.62), mat="Mat_MetalDark", bevel=0.004),
        make_bevel_box("IronRailBot", (gate_w, 0.044, 0.044), (gate_w * 0.5, 0.0, 0.18), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("IronHingeTop", (0.16, 0.068, 0.042), (0.05, 0.0, 0.98), mat="Mat_MetalDark", bevel=0.004),
        make_bevel_box("IronHingeBot", (0.16, 0.068, 0.042), (0.05, 0.0, 0.28), mat="Mat_MetalDark", bevel=0.004),
        make_bevel_box("IronLatch", (0.095, 0.086, 0.048), (gate_w - 0.06, 0.0, 0.84), mat="Mat_Trim_Zinc", bevel=0.005),
    ]
    for k in range(7):
        px = 0.14 + k * 0.153
        arch_lift = (1.0 - abs((k - 3.0) / 3.0)) * 0.14
        bar_h = 1.04 + arch_lift
        gate_parts.append(make_bevel_box(f"IronBar_{k}", (0.024, 0.024, bar_h), (px, 0.0, 0.14 + bar_h * 0.5), mat="Mat_MetalDark", bevel=0.004))
        gate_parts.append(make_bevel_box(f"IronFinial_{k}", (0.042, 0.024, 0.042), (px, 0.0, 0.15 + bar_h), (0.0, math.pi * 0.25, 0.0), mat="Mat_MetalDark", bevel=0.003))

    _apply_gate_swing(gate_parts, pivot, open_ang, objs)
    env.join_and_export(objs, os.path.join(out_dir, "Prop_GardenGate_BrickWall_Open_4m.fbx"), "Prop_GardenGate_BrickWall_Open_4m")


def build_garden_gate_hedge_open_4m(out_dir):
    """Matching 4.0m 108-deg open dark metal gate flanked by organic trimmed hedge wings for Prop_Hedge_Trimmed_4m."""
    env.clear_scene()
    objs = []
    rng = random.Random(91)
    for side_sign in (-1.0, 1.0):
        gate_post_x = side_sign * 0.84
        wing_cx = side_sign * 1.46
        # Organic hedge wing core + cushions matching Prop_Hedge_Trimmed_4m
        objs.append(make_bevel_box(f"HedgeWingCore_{side_sign}", (0.94, 0.54, 1.24), (wing_cx, 0.0, 0.24), mat="Mat_Hedge", bevel=0.16, segs=2, uv_scale=0.65))
        for i, x_abs in enumerate((1.14, 1.46, 1.76)):
            hx = side_sign * x_abs + rng.uniform(-0.04, 0.04)
            hy = rng.uniform(-0.08, 0.08)
            hz = 0.44 + rng.uniform(-0.06, 0.06)
            objs.append(env.make_faceted_blob(
                f"HedgeWingLo_{side_sign}_{i}", 0.42, (hx, hy, hz),
                (1.06, rng.uniform(0.92, 1.12), rng.uniform(0.95, 1.10)),
                "Mat_Hedge", seed=500 + (10 if side_sign > 0 else 0) + i, jitter=0.22, subdiv=2))
            objs.append(env.make_faceted_blob(
                f"HedgeWingTop_{side_sign}_{i}", 0.38, (hx, rng.uniform(-0.07, 0.07), 0.96 + rng.uniform(-0.06, 0.08)),
                (1.10, rng.uniform(0.84, 1.02), rng.uniform(0.72, 0.90)),
                "Mat_Hedge", seed=600 + (10 if side_sign > 0 else 0) + i, jitter=0.23, subdiv=2))
        for i, x_abs in enumerate((1.24, 1.66)):
            objs.append(env.make_faceted_blob(
                f"HedgeWingCrown_{side_sign}_{i}", 0.28, (side_sign * x_abs, rng.uniform(-0.10, 0.10), 1.20),
                (1.18, 0.85, 0.62), "Mat_Hedge", seed=700 + (10 if side_sign > 0 else 0) + i, jitter=0.24, subdiv=1))
        # Dark metal gate posts anchoring the opening cleanly inside the hedge wings
        objs.append(make_bevel_box(f"GatePost_{side_sign}", (0.095, 0.095, 1.84), (gate_post_x, 0.0, 0.47), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"GatePostCap_{side_sign}", (0.120, 0.120, 0.036), (gate_post_x, 0.0, 1.40), mat="Mat_MetalDark", bevel=0.005))

    pivot = Vector((-0.79, 0.04, 0.0))
    open_ang = math.radians(108.0)
    gate_w = 1.18
    gate_parts = [
        make_bevel_box("GateStileL", (0.052, 0.052, 1.16), (0.026, 0.0, 0.68), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("GateStileR", (0.052, 0.052, 1.16), (gate_w - 0.026, 0.0, 0.68), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("GateRailTop", (gate_w, 0.046, 0.046), (gate_w * 0.5, 0.0, 1.18), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("GateRailMid", (gate_w, 0.040, 0.040), (gate_w * 0.5, 0.0, 0.68), mat="Mat_MetalDark", bevel=0.004),
        make_bevel_box("GateRailBot", (gate_w, 0.046, 0.046), (gate_w * 0.5, 0.0, 0.20), mat="Mat_MetalDark", bevel=0.005),
        make_bevel_box("GateHingeTop", (0.14, 0.070, 0.044), (0.05, 0.0, 1.04), mat="Mat_Trim_Zinc", bevel=0.004),
        make_bevel_box("GateHingeBot", (0.14, 0.070, 0.044), (0.05, 0.0, 0.34), mat="Mat_Trim_Zinc", bevel=0.004),
        make_bevel_box("GateLatch", (0.095, 0.086, 0.048), (gate_w - 0.06, 0.0, 0.86), mat="Mat_Trim_Zinc", bevel=0.005),
    ]
    for k in range(6):
        px = 0.15 + k * 0.175
        gate_parts.append(make_bevel_box(f"GateBar_{k}", (0.022, 0.022, 1.14), (px, 0.0, 0.69), mat="Mat_MetalDark", bevel=0.004))

    _apply_gate_swing(gate_parts, pivot, open_ang, objs)
    env.join_and_export(objs, os.path.join(out_dir, "Prop_GardenGate_Hedge_Open_4m.fbx"), "Prop_GardenGate_Hedge_Open_4m")


# ---------------------------------------------------------------------------
# 2. GARDENS, BACKYARD & BLOCK INFILL PROPS
# ---------------------------------------------------------------------------

def build_garden_shed(out_dir):
    """Audit Check L: MUST include Mat_ShedDoorWood Z-brace plank door!"""
    env.clear_scene()
    objs = []
    w, d, h = 3.4, 2.8, 2.25
    objs.append(make_bevel_box("ShedPlinth", (w + 0.18, d + 0.18, 1.35), (0, 0, -0.52), mat="Mat_Concrete", bevel=0.015, uv_scale=0.4))
    objs.append(make_bevel_box("ShedBody", (w, d, h), (0, 0, h * 0.5 + 0.10), mat="Mat_WoodWeathered", bevel=0.015, uv_scale=0.5))
    # Vertical corner trim battens
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(make_bevel_box(f"CornerTrim_{sx}_{sy}", (0.09, 0.09, h + 0.02), (sx * (w * 0.5 - 0.01), sy * (d * 0.5 - 0.01), h * 0.5 + 0.10), mat="Mat_Trim_WarmWood", bevel=0.008))
    # Gable roof + bargeboards + ridge beam + zinc front gutter
    objs.append(env.make_gable_prism("ShedRoof", w + 0.58, d + 0.88, 0.96, (0, -0.15, h + 0.09), ridge_along_y=False, mat="Mat_RoofSlate", uv_scale=0.45))
    objs.append(make_bevel_box("RidgeCap", (w + 0.62, 0.14, 0.08), (0, -0.15, h + 1.05), mat="Mat_MetalDark", bevel=0.010))
    objs.append(make_bevel_box("FrontGutter", (w + 0.62, 0.10, 0.085), (0, -d * 0.5 - 0.58, h + 0.08), mat="Mat_Trim_Zinc", bevel=0.010))

    # Z-brace weathered timber door (Mat_ShedDoorWood — Audit Check L!)
    door_cx = -0.55
    door_y = -d * 0.5 - 0.03
    door_w, door_h = 0.92, 1.92
    objs.append(make_bevel_box("ShedDoorThreshold", (door_w + 0.16, 0.18, 0.06), (door_cx, door_y - 0.02, 0.13), mat="Mat_Concrete", bevel=0.008))
    objs.append(make_bevel_box("ShedDoorFrameL", (0.065, 0.10, door_h + 0.06), (door_cx - door_w * 0.5 - 0.02, door_y, 1.12), mat="Mat_Trim_WarmWood", bevel=0.006))
    objs.append(make_bevel_box("ShedDoorFrameR", (0.065, 0.10, door_h + 0.06), (door_cx + door_w * 0.5 + 0.02, door_y, 1.12), mat="Mat_Trim_WarmWood", bevel=0.006))
    objs.append(make_bevel_box("ShedDoorFrameT", (door_w + 0.15, 0.11, 0.075), (door_cx, door_y, 1.12 + door_h * 0.5 + 0.01), mat="Mat_Trim_WarmWood", bevel=0.008))
    n_planks = 5
    plank_w = (door_w - 0.02) / n_planks
    for pi in range(n_planks):
        px = door_cx - (door_w - 0.02) * 0.5 + (pi + 0.5) * plank_w
        objs.append(make_bevel_box(f"ShedDoorPlank_{pi}", (plank_w - 0.010, 0.055, door_h), (px, door_y, 1.10), mat="Mat_ShedDoorWood", bevel=0.007, uv_scale=0.75))
    objs.append(make_bevel_box("ShedDoorLedgeTop", (door_w - 0.04, 0.042, 0.10), (door_cx, door_y - 0.036, 1.80), mat="Mat_Trim_WarmWood", bevel=0.006))
    objs.append(make_bevel_box("ShedDoorLedgeBot", (door_w - 0.04, 0.042, 0.10), (door_cx, door_y - 0.036, 0.44), mat="Mat_Trim_WarmWood", bevel=0.006))
    objs.append(make_bevel_box("ShedDoorZBrace", (0.095, 0.038, 1.48), (door_cx, door_y - 0.032, 1.12), rot=(0.0, 0.50, 0.0), mat="Mat_Trim_WarmWood", bevel=0.006))
    objs.append(make_bevel_box("ShedHingeTop", (0.34, 0.028, 0.050), (door_cx - door_w * 0.5 + 0.18, door_y - 0.056, 1.80), mat="Mat_MetalDark", bevel=0.004))
    objs.append(make_bevel_box("ShedHingeBot", (0.34, 0.028, 0.050), (door_cx - door_w * 0.5 + 0.18, door_y - 0.056, 0.44), mat="Mat_MetalDark", bevel=0.004))
    objs.append(make_bevel_box("ShedHandlePlate", (0.052, 0.030, 0.18), (door_cx + door_w * 0.5 - 0.10, door_y - 0.056, 1.08), mat="Mat_MetalDark", bevel=0.004))
    objs.append(make_bevel_box("ShedHandleLever", (0.135, 0.042, 0.032), (door_cx + door_w * 0.5 - 0.14, door_y - 0.086, 1.10), mat="Mat_Trim_Zinc", bevel=0.006))

    # Recessed framed window with sill & cross-mullions
    win_cx, win_z = 0.78, 1.48
    objs.append(make_bevel_box("ShedWinFrame", (0.92, 0.11, 0.82), (win_cx, door_y, win_z), mat="Mat_Trim_WarmWood", bevel=0.008))
    objs.append(make_bevel_box("ShedWinSill", (1.02, 0.18, 0.055), (win_cx, door_y - 0.03, win_z - 0.43), mat="Mat_Trim_Zinc", bevel=0.006))
    objs.append(make_bevel_box("ShedWinGlass", (0.76, 0.12, 0.66), (win_cx, door_y - 0.01, win_z), mat="Mat_ShedDoorWood", bevel=0.0))
    objs.append(make_bevel_box("ShedWinMulV", (0.048, 0.14, 0.68), (win_cx, door_y - 0.02, win_z), mat="Mat_Trim_WarmWood", bevel=0.005))
    objs.append(make_bevel_box("ShedWinMulH", (0.78, 0.14, 0.048), (win_cx, door_y - 0.02, win_z), mat="Mat_Trim_WarmWood", bevel=0.005))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_GardenShed.fbx"), "Prop_GardenShed")


def build_carport(out_dir):
    env.clear_scene()
    objs = []
    w, d, h = 3.3, 5.2, 2.45
    for sx in (-w * 0.46, w * 0.46):
        for sy in (-d * 0.42, 0.0, d * 0.42):
            objs.append(make_bevel_box(f"CPost_{sx:.2f}_{sy:.2f}", (0.14, 0.14, h + 0.60), (sx, sy, (h - 0.60) * 0.5), mat="Mat_WoodWeathered", bevel=0.008))
            objs.append(make_bevel_box(f"CShoe_{sx:.2f}_{sy:.2f}", (0.18, 0.18, 0.14), (sx, sy, 0.07), mat="Mat_MetalDark", bevel=0.006))
            if sy < d * 0.4:
                objs.append(make_bevel_box(f"CBrace_{sx:.2f}_{sy:.2f}", (0.08, 0.68, 0.09), (sx, sy + 0.24, h - 0.22), (0.78, 0, 0), mat="Mat_WoodWeathered", bevel=0.006))
        objs.append(make_bevel_box(f"CBeam_{sx:.2f}", (0.14, d + 0.26, 0.18), (sx, 0.0, h), mat="Mat_WoodWeathered", bevel=0.008))
    for ry in (-2.2, -1.1, 0.0, 1.1, 2.2):
        objs.append(make_bevel_box(f"CRafter_{ry:.1f}", (w + 0.28, 0.08, 0.12), (0.0, ry, h + 0.08), (0.0, 0.05, 0.0), mat="Mat_WoodWeathered", bevel=0.005))
    objs.append(make_bevel_box("CRoof", (w + 0.40, d + 0.48, 0.10), (0.0, 0.0, h + 0.16), (0.0, 0.05, 0.0), mat="Mat_RoofSlate", bevel=0.015))
    objs.append(make_bevel_box("CFasciaL", (0.06, d + 0.52, 0.18), (-(w + 0.42) * 0.5, 0.0, h + 0.24), mat="Mat_MetalDark", bevel=0.008))
    objs.append(make_bevel_box("CGutterR", (0.10, d + 0.52, 0.10), ((w + 0.46) * 0.5, 0.0, h + 0.06), mat="Mat_Trim_Zinc", bevel=0.010))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Carport.fbx"), "Prop_Carport")


def build_raised_garden_bed(out_dir):
    env.clear_scene()
    objs = []
    # 5 stacked beveled sleeper plank tiers + corner posts + coping rim + soil + herbs
    for ti in range(5):
        tz = -0.18 + ti * 0.19
        objs.append(make_bevel_box(f"PlankF_{ti}", (2.20, 0.075, 0.175), (0, -0.54, tz), mat="Mat_WoodWeathered", bevel=0.010))
        objs.append(make_bevel_box(f"PlankB_{ti}", (2.20, 0.075, 0.175), (0, 0.54, tz), mat="Mat_WoodWeathered", bevel=0.010))
        objs.append(make_bevel_box(f"PlankL_{ti}", (0.075, 1.06, 0.175), (-1.06, 0, tz), mat="Mat_WoodWeathered", bevel=0.010))
        objs.append(make_bevel_box(f"PlankR_{ti}", (0.075, 1.06, 0.175), (1.06, 0, tz), mat="Mat_WoodWeathered", bevel=0.010))
    for sx in (-1.04, 1.04):
        for sy in (-0.52, 0.52):
            objs.append(make_bevel_box(f"Post_{sx:.2f}_{sy:.2f}", (0.12, 0.12, 0.96), (sx, sy, 0.22), mat="Mat_Trim_WarmWood", bevel=0.008))
    objs.append(make_bevel_box("TopCapF", (2.28, 0.14, 0.04), (0, -0.54, 0.70), mat="Mat_Trim_WarmWood", bevel=0.008))
    objs.append(make_bevel_box("TopCapB", (2.28, 0.14, 0.04), (0, 0.54, 0.70), mat="Mat_Trim_WarmWood", bevel=0.008))
    objs.append(make_bevel_box("TopCapL", (0.14, 1.04, 0.04), (-1.06, 0, 0.70), mat="Mat_Trim_WarmWood", bevel=0.008))
    objs.append(make_bevel_box("TopCapR", (0.14, 1.04, 0.04), (1.06, 0, 0.70), mat="Mat_Trim_WarmWood", bevel=0.008))
    objs.append(make_bevel_box("BedSoil", (2.02, 0.96, 0.18), (0, 0, 0.58), mat="Mat_SoilDark", bevel=0.010, uv_scale=0.8))
    for i, bx in enumerate((-0.65, -0.18, 0.28, 0.72)):
        objs.append(env.make_faceted_blob(f"BedPlant_{i}", 0.23, (bx, ((i % 2) * 0.28 - 0.14), 0.74), (1.05, 1.05, 0.78),
                                          "Mat_Hedge" if i % 2 == 0 else "Mat_AutumnFoliageRust", seed=120 + i, jitter=0.24, subdiv=2))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_RaisedGardenBed.fbx"), "Prop_RaisedGardenBed")


def build_picnic_table(out_dir):
    env.clear_scene()
    objs = []
    # Multi-plank beveled tabletop (5 planks with gaps!)
    for pi in range(5):
        py = -0.34 + pi * 0.17
        objs.append(make_bevel_box(f"TopPlank_{pi}", (1.88, 0.145, 0.048), (0, py, 0.76), mat="Mat_WoodWeathered", bevel=0.008))
    # Twin-plank benches
    for sy in (-0.64, 0.64):
        for bi in (-0.08, 0.08):
            objs.append(make_bevel_box(f"Bench_{sy:.2f}_{bi:.2f}", (1.88, 0.135, 0.045), (0, sy + bi, 0.44), mat="Mat_WoodWeathered", bevel=0.008))
    for sx in (-0.68, 0.68):
        objs.append(make_bevel_box(f"Cross_{sx:.2f}", (0.075, 1.56, 0.075), (sx, 0, 0.39), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"TopCross_{sx:.2f}", (0.07, 0.76, 0.065), (sx, 0, 0.71), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"LegA_{sx:.2f}", (0.075, 0.075, 0.88), (sx, -0.30, 0.36), (0.30, 0, 0), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"LegB_{sx:.2f}", (0.075, 0.075, 0.88), (sx, 0.30, 0.36), (-0.30, 0, 0), mat="Mat_MetalDark", bevel=0.006))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_PicnicTable.fbx"), "Prop_PicnicTable")


def build_woodpile(out_dir):
    env.clear_scene()
    objs = []
    rng = random.Random(512)
    objs.append(make_bevel_box("PileBase", (2.14, 0.86, 0.32), (0, 0, 0.01), mat="Mat_Concrete", bevel=0.012))
    # Real stacked round split firewood logs instead of 1 giant cube!
    for row in range(8):
        lz = 0.25 + row * 0.145
        cols = 11 if row % 2 == 0 else 10
        x_start = -0.84 if row % 2 == 0 else -0.76
        for c in range(cols):
            lx = x_start + c * 0.168 + rng.uniform(-0.015, 0.015)
            r = rng.uniform(0.065, 0.082)
            objs.append(env.make_cylinder(f"Log_{row}_{c}", r, rng.uniform(0.58, 0.66), 8,
                                          (lx, rng.uniform(-0.03, 0.03), lz), (math.pi * 0.5, 0, rng.uniform(-0.06, 0.06)),
                                          "Mat_WoodWeathered" if (row + c) % 3 != 0 else "Mat_Trim_WarmWood", uv_scale=1.1))
    for sx in (-0.98, 0.98):
        for sy in (-0.32, 0.32):
            objs.append(make_bevel_box(f"WPost_{sx:.2f}_{sy:.2f}", (0.085, 0.085, 1.56), (sx, sy, 0.82), mat="Mat_Trim_WarmWood", bevel=0.006))
        objs.append(make_bevel_box(f"WBar_{sx:.2f}", (0.06, 0.72, 0.06), (sx, 0, 0.82), mat="Mat_Trim_WarmWood", bevel=0.004))
    objs.append(make_bevel_box("WRoof", (2.28, 1.04, 0.075), (0, 0, 1.62), (0.14, 0, 0), mat="Mat_RoofSlate", bevel=0.012))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Woodpile.fbx"), "Prop_Woodpile")


def build_shipping_container(out_dir):
    env.clear_scene()
    objs = []
    w, d, h = 2.44, 6.06, 2.59
    objs.append(make_bevel_box("ContainerPlinth", (w, d, 0.65), (0, 0, -0.30), mat="Mat_Concrete", bevel=0.015))
    objs.append(make_bevel_box("ContainerCore", (w, d, h), (0, 0, h * 0.5), mat="Mat_ContainerRust", bevel=0.025, uv_scale=0.4))
    # Top/bottom longitudinal steel rails + ISO corner castings
    for sx in (-w * 0.5, w * 0.5):
        for sz in (0.10, h - 0.10):
            objs.append(make_bevel_box(f"Rail_{sx:.2f}_{sz:.2f}", (0.12, d + 0.04, 0.16), (sx, 0, sz), mat="Mat_ContainerRust", bevel=0.012))
        for sy in (-d * 0.5, d * 0.5):
            for sz in (0.10, h - 0.10):
                objs.append(make_bevel_box(f"Corner_{sx:.1f}_{sy:.1f}_{sz:.1f}", (0.20, 0.22, 0.20), (sx, sy, sz), mat="Mat_MetalDark", bevel=0.014))
    # Corrugated ribs along both long sides & roof
    for i in range(12):
        ry = -2.68 + i * 0.487
        for sx in (-w * 0.5 - 0.025, w * 0.5 + 0.025):
            objs.append(make_bevel_box(f"Rib_{i}_{sx:.2f}", (0.065, 0.17, h - 0.36), (sx, ry, h * 0.5), mat="Mat_ContainerRust", bevel=0.008))
        objs.append(make_bevel_box(f"RoofRib_{i}", (w - 0.28, 0.16, 0.055), (0, ry, h + 0.018), mat="Mat_ContainerRust", bevel=0.006))
    # Twin cargo doors seam + 4 lock rods + hinges facing -Y
    objs.append(make_bevel_box("DoorSeam", (0.035, 0.04, h - 0.24), (0, -d * 0.5 - 0.015, h * 0.5), mat="Mat_MetalDark", bevel=0.003))
    for sx in (-0.82, -0.32, 0.32, 0.82):
        objs.append(env.make_cylinder(f"LockBar_{sx:.2f}", 0.026, h - 0.28, 10, (sx, -d * 0.5 - 0.048, h * 0.5), (0, 0, 0), "Mat_MetalDark"))
        objs.append(make_bevel_box(f"LockHandle_{sx:.2f}", (0.14, 0.04, 0.035), (sx + 0.05, -d * 0.5 - 0.072, 1.05), mat="Mat_Trim_Zinc", bevel=0.005))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_ShippingContainer_6m.fbx"), "Prop_ShippingContainer_6m")


# ---------------------------------------------------------------------------
# 3. SIDEWALK & PARK FURNITURE
# ---------------------------------------------------------------------------

def build_park_bench(out_dir):
    env.clear_scene()
    objs = []
    for sx in (-0.74, 0.74):
        objs.append(make_bevel_box(f"LegF_{sx:.2f}", (0.06, 0.07, 0.54), (sx, -0.18, 0.18), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"LegB_{sx:.2f}", (0.06, 0.07, 0.56), (sx, 0.18, 0.18), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"SeatSup_{sx:.2f}", (0.06, 0.48, 0.055), (sx, 0, 0.43), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"BackPost_{sx:.2f}", (0.055, 0.065, 0.54), (sx, 0.24, 0.68), (-0.20, 0, 0), mat="Mat_MetalDark", bevel=0.006))
        # Curved armrest!
        objs.append(make_bevel_box(f"ArmTop_{sx:.2f}", (0.055, 0.44, 0.040), (sx, 0.02, 0.64), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_bevel_box(f"ArmFront_{sx:.2f}", (0.055, 0.055, 0.21), (sx, -0.18, 0.54), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_bevel_box("Stretcher", (1.46, 0.045, 0.045), (0, 0.0, 0.22), mat="Mat_MetalDark", bevel=0.004))
    for si in range(5):
        sy = -0.18 + si * 0.09
        objs.append(make_bevel_box(f"Seat_{si}", (1.74, 0.072, 0.038), (0, sy, 0.465), mat="Mat_WoodWeathered", bevel=0.007))
    for bi in range(3):
        sz = 0.64 + bi * 0.105
        objs.append(make_bevel_box(f"Back_{bi}", (1.74, 0.036, 0.082), (0, 0.24 + bi * 0.021, sz), (-0.20, 0, 0), mat="Mat_WoodWeathered", bevel=0.007))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_ParkBench.fbx"), "Prop_ParkBench")


def build_utility_box_de(out_dir):
    env.clear_scene()
    objs = [
        make_bevel_box("BoxPlinth", (1.06, 0.52, 0.58), (0, 0, 0.02), mat="Mat_Concrete", bevel=0.015),
        make_bevel_box("BoxBody", (0.98, 0.44, 1.16), (0, 0, 0.86), mat="Mat_Plaster", bevel=0.022),
        make_bevel_box("BoxCap", (1.06, 0.50, 0.075), (0, -0.01, 1.46), (0.04, 0, 0), mat="Mat_MetalDark", bevel=0.016),
        make_bevel_box("DoorSeam", (0.026, 0.03, 1.00), (0, -0.22, 0.86), mat="Mat_MetalDark", bevel=0.003),
        make_bevel_box("LockHandle", (0.04, 0.045, 0.15), (-0.08, -0.23, 0.90), mat="Mat_MetalDark", bevel=0.005),
    ]
    for lx in (-0.26, 0.26):
        for vi in range(4):
            objs.append(make_bevel_box(f"Vent_{lx:.2f}_{vi}", (0.28, 0.025, 0.022), (lx, -0.22, 1.24 - vi * 0.04), mat="Mat_MetalDark", bevel=0.003))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_UtilityBox_DE.fbx"), "Prop_UtilityBox_DE")


def build_planter_box(out_dir):
    env.clear_scene()
    objs = [
        make_bevel_box("PlanterBody", (1.36, 1.36, 0.82), (0, 0, 0.24), mat="Mat_Concrete", bevel=0.035, uv_scale=0.5),
        make_bevel_box("PlanterRim", (1.46, 1.46, 0.09), (0, 0, 0.64), mat="Mat_Concrete", bevel=0.020, uv_scale=0.5),
        make_bevel_box("PlanterSoil", (1.16, 1.16, 0.10), (0, 0, 0.65), mat="Mat_SoilDark", bevel=0.008),
        env.make_faceted_blob("PlanterShrubA", 0.44, (-0.06, 0.04, 0.98), (1.18, 1.12, 0.86), "Mat_Hedge", seed=151, jitter=0.22, subdiv=2),
        env.make_faceted_blob("PlanterShrubB", 0.34, (0.28, -0.22, 0.95), (1.05, 1.0, 0.82), "Mat_AutumnFoliageOchre", seed=152, jitter=0.22, subdiv=2),
        env.make_faceted_blob("PlanterShrubC", 0.28, (-0.28, -0.26, 0.88), (0.95, 0.95, 0.72), "Mat_AutumnFoliageRust", seed=153, jitter=0.24, subdiv=1),
    ]
    env.join_and_export(objs, os.path.join(out_dir, "Prop_PlanterBox.fbx"), "Prop_PlanterBox")


ASSET_BUILDERS = {
    "Prop_Fence_WoodPicket_4m": build_fence_wood_picket,
    "Prop_Fence_MetalMesh_4m": build_fence_metal_mesh,
    "Prop_Fence_MetalWall_4m_V4": build_fence_metal_wall_4m,
    "Prop_Wall_GardenLow_4m": build_wall_garden_low,
    "Prop_Hedge_Trimmed_4m": build_hedge_trimmed_4m,
    "Prop_GardenGate_Open_4m": build_garden_gate_open_4m,
    "Prop_GardenGate_MetalMesh_Open_4m": build_garden_gate_metal_mesh_open_4m,
    "Prop_GardenGate_BrickWall_Open_4m": build_garden_gate_brick_wall_open_4m,
    "Prop_GardenGate_Hedge_Open_4m": build_garden_gate_hedge_open_4m,
    "Prop_GardenShed": build_garden_shed,
    "Prop_Carport": build_carport,
    "Prop_RaisedGardenBed": build_raised_garden_bed,
    "Prop_PicnicTable": build_picnic_table,
    "Prop_Woodpile": build_woodpile,
    "Prop_ShippingContainer_6m": build_shipping_container,
    "Prop_ParkBench": build_park_bench,
    "Prop_UtilityBox_DE": build_utility_box_de,
    "Prop_PlanterBox": build_planter_box,
}


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out_dir = os.path.abspath("Assets/_Project/Art/Models/Environment/V2")
    only_targets = []
    i = 0
    while i < len(argv):
        if argv[i] == "--only":
            i += 1
            while i < len(argv) and not argv[i].startswith("--"):
                only_targets.append(argv[i].removesuffix(".fbx"))
                i += 1
        elif not argv[i].startswith("--"):
            out_dir = os.path.abspath(argv[i])
            i += 1
        else:
            i += 1

    os.makedirs(out_dir, exist_ok=True)
    targets = only_targets if only_targets else list(ASSET_BUILDERS.keys())
    for key in targets:
        if key not in ASSET_BUILDERS:
            raise ValueError(f"Unknown garden/fence prop '{key}'.")
        ASSET_BUILDERS[key](out_dir)

    print(f"[ZSE BLENDER v4] Garden, fence & outdoor props ({len(targets)} FBX assets) generated in {out_dir}")


if __name__ == "__main__":
    main()
