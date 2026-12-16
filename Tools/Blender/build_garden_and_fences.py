"""
ZSE — Single-Owner Blender 5.0 Builder: Garden, Fences, Block-Infill & Outdoor Furniture Props.
Sole owner of the 14 active outdoor parcel/garden/fence/street props under
Assets/_Project/Art/Models/Environment/V2/:

  Fences, Hedges & Garden Walls (5):
    - Prop_Fence_WoodPicket_4m.fbx   (4m German wooden garden fence with concrete posts)
    - Prop_Fence_MetalMesh_4m.fbx    (4m German Stabmattenzaun metal garden/industrial fence)
    - Prop_Wall_GardenLow_4m.fbx     (4m low clinker brick garden wall with concrete coping)
    - Prop_Hedge_Trimmed_4m.fbx      (4m sculpted multi-segment privet/thuja hedge)
    - Prop_GardenGate_Open_4m.fbx    (4m wooden fence segment with 108-deg open swung gate leaf, BUG-019)

  Gardens & Block Infill (6):
    - Prop_GardenShed.fbx            (Kleingarten-Laube wooden shed with Z-brace door & slope skirt, BUG-021)
    - Prop_Carport.fbx               (Open timber/steel residential driveway carport)
    - Prop_RaisedGardenBed.fbx       (Wooden Hochbeet with dark soil & autumn stalks)
    - Prop_PicnicTable.fbx           (Garden/park wooden table + benches)
    - Prop_Woodpile.fbx              (Covered stacked firewood rack)
    - Prop_ShippingContainer_6m.fbx  (Corrugated industrial cargo container)

  Sidewalk & Park Furniture (3):
    - Prop_ParkBench.fbx             (German wooden & iron sidewalk/park bench)
    - Prop_UtilityBox_DE.fbx         (German sidewalk Stromkasten cabinet)
    - Prop_PlanterBox.fbx            (Concrete town-square planter with autumn shrub)

NOTE: Vegetation is exclusively owned by Tools/Blender/build_vegetation_v3.py.
      Vehicles are exclusively owned by Tools/Blender/build_vehicles_v3.py.
      v3 streetscape details are exclusively owned by Tools/Blender/build_streetscape_details_v3.py.

Run via:
  blender --background --python Tools/Blender/build_garden_and_fences.py -- Assets/_Project/Art/Models/Environment/V2
  blender --background --python Tools/Blender/build_garden_and_fences.py -- --only Prop_GardenShed Prop_GardenGate_Open_4m
"""

import math
import os
import sys
from mathutils import Vector, Euler

sys.path.insert(0, os.path.dirname(__file__))
import blender_common as env


# ---------------------------------------------------------------------------
# 1. FENCES, HEDGES & GARDEN WALLS (4.0m modular segments along X)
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
        objs.append(env.make_faceted_blob(f"HedgeTuft_{i}", 0.46, (hx, ((i % 2) * 0.12 - 0.06), 1.12), (1.15, 0.85, 0.65), "Mat_Hedge", seed=90 + i, jitter=0.20, subdiv=1))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Hedge_Trimmed_4m.fbx"), "Prop_Hedge_Trimmed_4m")


def build_garden_gate_open_4m(out_dir):
    """4.0m modular wooden fence segment with two sturdy posts & a 108-deg open swung garden gate leaf (BUG-019)."""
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


# ---------------------------------------------------------------------------
# 2. GARDENS, BACKYARD & BLOCK INFILL PROPS
# ---------------------------------------------------------------------------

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
        objs.append(env.make_faceted_blob(f"BedPlant_{i}", 0.22, (bx, ((i % 2) * 0.28 - 0.14), 0.78), (1.0, 1.0, 0.75), "Mat_Hedge" if i % 2 == 0 else "Mat_AutumnFoliageRust", seed=120 + i, jitter=0.24, subdiv=1))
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
# 3. SIDEWALK & PARK FURNITURE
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


def build_utility_box_de(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_box("BoxPlinth", (1.06, 0.52, 0.55), (0, 0, 0.02), mat="Mat_Concrete"))
    objs.append(env.make_box("BoxBody", (0.98, 0.44, 1.18), (0, 0, 0.85), mat="Mat_Plaster", bevel=0.025))
    objs.append(env.make_box("BoxCap", (1.04, 0.48, 0.08), (0, 0, 1.46), mat="Mat_MetalDark", bevel=0.015))
    objs.append(env.make_box("BoxSeam", (0.04, 0.46, 0.96), (0, 0, 0.84), mat="Mat_MetalDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_UtilityBox_DE.fbx"), "Prop_UtilityBox_DE")


def build_planter_box(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_box("PlanterBody", (1.35, 1.35, 0.82), (0, 0, 0.25), mat="Mat_Concrete", bevel=0.04, uv_scale=0.5))
    objs.append(env.make_box("PlanterSoil", (1.15, 1.15, 0.12), (0, 0, 0.63), mat="Mat_SoilDark"))
    objs.append(env.make_faceted_blob("PlanterShrubA", 0.46, (0.0, 0.0, 0.98), (1.15, 1.15, 0.85), "Mat_Hedge", seed=151, jitter=0.22, subdiv=1))
    objs.append(env.make_faceted_blob("PlanterShrubB", 0.32, (0.28, -0.22, 0.95), (1.0, 1.0, 0.8), "Mat_AutumnFoliageOchre", seed=152, jitter=0.22, subdiv=1))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_PlanterBox.fbx"), "Prop_PlanterBox")


ASSET_BUILDERS = {
    "Prop_Fence_WoodPicket_4m": build_fence_wood_picket,
    "Prop_Fence_MetalMesh_4m": build_fence_metal_mesh,
    "Prop_Wall_GardenLow_4m": build_wall_garden_low,
    "Prop_Hedge_Trimmed_4m": build_hedge_trimmed_4m,
    "Prop_GardenGate_Open_4m": build_garden_gate_open_4m,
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
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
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
            raise ValueError(f"Unknown garden/fence prop '{key}'. Available: {list(ASSET_BUILDERS.keys())}")
        ASSET_BUILDERS[key](out_dir)

    print(f"[ZSE BLENDER] Garden, fence & outdoor props ({len(targets)} FBX assets) generated in {out_dir}")


if __name__ == "__main__":
    main()
