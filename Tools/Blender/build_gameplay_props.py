"""
ZSE — Single-Owner Blender 5.0 Builder (v4 Upgraded): Core Gameplay, Extraction, Barricade, Street Lighting & Raider Outpost Props.
Sole owner of the exact 13 active props under Assets/_Project/Art/Models/Environment/:
  - Prop_LootCrate_Supply.fbx
  - Prop_LootCrate_Med.fbx
  - Prop_LootCrate_Tech.fbx
  - Prop_Exfil_QuietGate.fbx
  - Prop_Exfil_LoudSiren.fbx
  - Prop_JerseyBarrier.fbx
  - Prop_SandbagCluster.fbx
  - Prop_StreetLamp.fbx
  - Prop_Raider_LootBag.fbx
  - Prop_Raider_OutpostChest.fbx
  - Prop_Raider_BurnBarrel.fbx
  - Prop_Raider_Banner.fbx
  - Prop_Raider_TripwireCan.fbx

All bevel calls explicitly pass profile=0.5 for Blender 5.0 compatibility.
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

sys.path.insert(0, os.path.dirname(__file__))
import blender_common as env


def make_bevel_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete", bevel=0.012, segs=2, uv_scale=0.6):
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
# 1. LOOT CONTAINERS (3 Distinct Detailed Silhouettes)
# ---------------------------------------------------------------------------

def build_loot_crate_supply(out_dir):
    env.clear_scene()
    objs = [
        make_bevel_box("CrateBody", (0.94, 0.64, 0.54), (0, 0, 0.29), mat="Mat_WoodWeathered", bevel=0.016, uv_scale=0.9),
        make_bevel_box("CrateLid", (1.02, 0.72, 0.11), (0, 0, 0.60), mat="Mat_WoodWeathered", bevel=0.018, uv_scale=0.9),
        make_bevel_box("LidCenterBatten", (0.98, 0.12, 0.04), (0, 0, 0.665), mat="Mat_Trim_WarmWood", bevel=0.008),
    ]
    # Corner skids + metal edge brackets + banding straps + carry handles
    for sx in (-0.42, 0.42):
        objs.append(make_bevel_box(f"Skid_{sx:.2f}", (0.10, 0.66, 0.04), (sx, 0, 0.02), mat="Mat_Trim_WarmWood", bevel=0.005))
        objs.append(make_bevel_box(f"Strap_{sx:.2f}", (0.065, 0.74, 0.66), (sx, 0, 0.34), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"Handle_{sx:.2f}", (0.045, 0.24, 0.05), (sx * 1.16, 0, 0.38), mat="Mat_MetalDark", bevel=0.006))
    for sx in (-0.28, 0.28):
        objs.append(make_bevel_box(f"Clasp_{sx:.2f}", (0.09, 0.055, 0.14), (sx, -0.365, 0.54), mat="Mat_QuarantineYellow", bevel=0.008))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_LootCrate_Supply.fbx"), "Prop_LootCrate_Supply")


def build_loot_crate_med(out_dir):
    env.clear_scene()
    objs = [
        make_bevel_box("MedBody", (0.86, 0.58, 0.52), (0, 0, 0.27), mat="Mat_Plaster", bevel=0.036, uv_scale=0.9),
        make_bevel_box("MedLid", (0.90, 0.62, 0.12), (0, 0, 0.58), mat="Mat_Plaster", bevel=0.030, uv_scale=0.9),
        make_bevel_box("SealGasket", (0.89, 0.61, 0.028), (0, 0, 0.52), mat="Mat_MetalDark", bevel=0.005),
        # Red cross on top & both long sides
        make_bevel_box("CrossTopV", (0.11, 0.34, 0.028), (0, 0, 0.648), mat="Mat_EmissiveRedCross", bevel=0.005),
        make_bevel_box("CrossTopH", (0.34, 0.11, 0.028), (0, 0, 0.648), mat="Mat_EmissiveRedCross", bevel=0.005),
        make_bevel_box("HandleGrip", (0.28, 0.065, 0.055), (0, 0, 0.688), mat="Mat_MetalDark", bevel=0.010),
    ]
    for sx in (-0.12, 0.12):
        objs.append(make_bevel_box(f"HandlePost_{sx:.2f}", (0.045, 0.055, 0.05), (sx, 0, 0.655), mat="Mat_MetalDark", bevel=0.005))
    for sy in (-0.295, 0.295):
        objs.append(make_bevel_box(f"CrossSideV_{sy:.2f}", (0.10, 0.026, 0.28), (0, sy, 0.29), mat="Mat_EmissiveRedCross", bevel=0.004))
        objs.append(make_bevel_box(f"CrossSideH_{sy:.2f}", (0.28, 0.026, 0.10), (0, sy, 0.29), mat="Mat_EmissiveRedCross", bevel=0.004))
    for sx in (-0.30, 0.30):
        objs.append(make_bevel_box(f"MedLatch_{sx:.2f}", (0.085, 0.045, 0.11), (sx, -0.31, 0.51), mat="Mat_Trim_Zinc", bevel=0.006))
    for sx in (-0.42, 0.42):
        for sy in (-0.28, 0.28):
            objs.append(make_bevel_box(f"Bumper_{sx:.2f}_{sy:.2f}", (0.08, 0.08, 0.09), (sx, sy, 0.045), mat="Mat_RubberDark", bevel=0.012))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_LootCrate_Med.fbx"), "Prop_LootCrate_Med")


def build_loot_crate_tech(out_dir):
    env.clear_scene()
    objs = [
        make_bevel_box("CaseBody", (0.94, 0.62, 0.45), (0, 0, 0.235), mat="Mat_MetalDark", bevel=0.036, uv_scale=0.9),
        make_bevel_box("CaseLid", (0.97, 0.65, 0.135), (0, 0, 0.51), mat="Mat_MetalDark", bevel=0.032, uv_scale=0.9),
        make_bevel_box("StripeTop", (0.88, 0.13, 0.026), (0, 0, 0.585), mat="Mat_QuarantineYellow", bevel=0.005),
        env.make_cylinder("ValveKnob", 0.038, 0.035, 12, (-0.34, -0.32, 0.26), (math.pi * 0.5, 0, 0), "Mat_Trim_Zinc"),
    ]
    for sx in (-0.32, 0.0, 0.32):
        objs.append(make_bevel_box(f"Rib_{sx:.2f}", (0.075, 0.67, 0.57), (sx, 0, 0.295), mat="Mat_MetalDark", bevel=0.008))
    for sx in (-0.26, 0.26):
        objs.append(make_bevel_box(f"YellowClasp_{sx:.2f}", (0.10, 0.06, 0.155), (sx, -0.335, 0.45), mat="Mat_QuarantineYellow", bevel=0.008))
    for sx in (-0.48, 0.48):
        objs.append(make_bevel_box(f"SideHandle_{sx:.2f}", (0.045, 0.24, 0.05), (sx, 0, 0.32), mat="Mat_Trim_Zinc", bevel=0.008))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_LootCrate_Tech.fbx"), "Prop_LootCrate_Tech")


# ---------------------------------------------------------------------------
# 2. EXTRACTION LANDMARKS
# ---------------------------------------------------------------------------

def build_exfil_quiet_gate(out_dir):
    env.clear_scene()
    objs = [make_bevel_box("EvacPad", (5.4, 5.4, 0.06), (0, 0, 0.03), mat="Mat_Concrete", bevel=0.015)]
    for sx in (-2.55, 2.55):
        objs.append(make_bevel_box(f"PadStripeX_{sx:.1f}", (0.18, 5.2, 0.068), (sx, 0, 0.034), mat="Mat_QuarantineYellow", bevel=0.006))
    for sy in (-2.55, 2.55):
        objs.append(make_bevel_box(f"PadStripeY_{sy:.1f}", (5.2, 0.18, 0.068), (0, sy, 0.034), mat="Mat_QuarantineYellow", bevel=0.006))

    for sx in (-2.5, 2.5):
        objs.append(make_bevel_box(f"PillarBase_{sx:.1f}", (0.76, 0.76, 0.65), (sx, 2.6, 0.325), mat="Mat_Concrete", bevel=0.035))
        objs.append(make_bevel_box(f"PillarFlange_{sx:.1f}", (0.48, 0.48, 0.05), (sx, 2.6, 0.66), mat="Mat_Trim_Zinc", bevel=0.008))
        objs.append(make_bevel_box(f"PillarSteel_{sx:.1f}", (0.28, 0.28, 3.96), (sx, 2.6, 2.62), mat="Mat_MetalDark", bevel=0.018))
        objs.append(make_bevel_box(f"AmberCage_{sx:.1f}", (0.38, 0.38, 0.08), (sx, 2.6, 4.64), mat="Mat_MetalDark", bevel=0.010))
        objs.append(make_bevel_box(f"AmberLamp_{sx:.1f}", (0.32, 0.32, 0.34), (sx, 2.6, 4.44), mat="Mat_AmberEmissive", bevel=0.035))
    objs.append(make_bevel_box("GantryBeam", (5.6, 0.34, 0.34), (0, 2.6, 4.10), mat="Mat_MetalDark", bevel=0.018))
    objs.append(make_bevel_box("GantryCap", (5.65, 0.42, 0.09), (0, 2.6, 4.30), mat="Mat_Trim_Zinc", bevel=0.010))
    qsign = make_bevel_box("ExfilSign", (3.2, 0.12, 1.35), (0, 2.38, 3.62), mat="Mat_SignQuarantine", bevel=0.010)
    env.apply_planar_uv_face_fit(qsign)
    objs.append(qsign)
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Exfil_QuietGate.fbx"), "Prop_Exfil_QuietGate")


def build_exfil_loud_siren(out_dir):
    env.clear_scene()
    objs = [make_bevel_box("LoudPad", (4.6, 4.6, 0.06), (0, 0, 0.03), mat="Mat_Concrete", bevel=0.015)]
    for sx in (-2.2, 2.2):
        objs.append(make_bevel_box(f"RedStripeX_{sx:.1f}", (0.18, 4.4, 0.068), (sx, 0, 0.034), mat="Mat_EmissiveRedCross", bevel=0.006))
    # Generator enclosure with vents & exhaust
    objs.append(make_bevel_box("GenBase", (1.26, 0.96, 0.92), (1.75, 0.0, 0.46), mat="Mat_MetalDark", bevel=0.030))
    objs.append(make_bevel_box("GenStripe", (1.30, 1.00, 0.15), (1.75, 0.0, 0.74), mat="Mat_QuarantineYellow", bevel=0.010))
    objs.append(make_bevel_box("GenControl", (0.42, 0.12, 0.34), (1.75, -0.50, 0.56), mat="Mat_Trim_Zinc", bevel=0.010))
    objs.append(env.make_cylinder("MastFlange", 0.28, 0.06, 12, (1.75, 0.0, 0.94), mat="Mat_Trim_Zinc"))
    objs.append(env.make_tapered_cylinder("MastPole", 0.145, 0.075, 5.95, 14, (1.75, 0.0, 3.88), mat="Mat_MetalDark"))
    for i in range(4):
        ang = i * (math.pi * 0.5)
        hx = 1.75 + math.cos(ang) * 0.34
        hy = math.sin(ang) * 0.34
        objs.append(env.make_tapered_cylinder(
            f"SirenHorn_{i}", 0.06, 0.23, 0.54, 14,
            (hx, hy, 5.82),
            (-math.sin(ang) * 1.35, math.cos(ang) * 1.35, 0),
            "Mat_Concrete",
        ))
    objs.append(env.make_cylinder("AlarmBeacon", 0.24, 0.42, 16, (1.75, 0.0, 6.56), mat="Mat_EmissiveRedCross"))
    objs.append(env.make_cylinder("AlarmCap", 0.29, 0.08, 16, (1.75, 0.0, 6.80), mat="Mat_MetalDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Exfil_LoudSiren.fbx"), "Prop_Exfil_LoudSiren")


# ---------------------------------------------------------------------------
# 3. QUARANTINE BARRICADES & STREET LIGHTING
# ---------------------------------------------------------------------------

def build_jersey_barrier(out_dir):
    env.clear_scene()
    objs = []
    bm = bmesh.new()
    hx = 1.10
    profile = [
        (-0.35, 0.0), (0.35, 0.0),
        (0.35, 0.15), (0.19, 0.36),
        (0.13, 0.94), (-0.13, 0.94),
        (-0.19, 0.36), (-0.35, 0.15),
    ]
    v_back = [bm.verts.new((-hx, py, pz)) for py, pz in profile]
    v_front = [bm.verts.new((hx, py, pz)) for py, pz in profile]
    bm.faces.new(list(reversed(v_back)))
    bm.faces.new(v_front)
    n = len(profile)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((v_back[i], v_back[j], v_front[j], v_front[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.025, segments=2, profile=0.5, affect="EDGES", clamp_overlap=True)
    mesh = bpy.data.meshes.new("JerseyBody")
    bm.to_mesh(mesh)
    bm.free()
    body = bpy.data.objects.new("JerseyBody", mesh)
    bpy.context.collection.objects.link(body)
    env.assign_material(body, "Mat_Concrete")
    env.apply_box_uv(body, 0.6)
    objs.append(body)

    objs.append(make_bevel_box("HazardBand", (2.14, 0.28, 0.16), (0, 0, 0.84), mat="Mat_QuarantineYellow", bevel=0.012))
    # Forklift recess strips & top lifting loops
    for sx in (-0.52, 0.52):
        objs.append(make_bevel_box(f"ForkPocket_{sx:.2f}", (0.30, 0.72, 0.08), (sx, 0, 0.04), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_bevel_box(f"LiftLoop_{sx:.2f}", (0.04, 0.09, 0.07), (sx, 0, 0.96), mat="Mat_Trim_Zinc", bevel=0.006))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_JerseyBarrier.fbx"), "Prop_JerseyBarrier")


def build_sandbag_cluster(out_dir):
    env.clear_scene()
    objs = []
    rows = [
        (0.11, [-0.74, -0.02, 0.72]),
        (0.32, [-0.52, 0.20, 0.86]),
        (0.53, [-0.24, 0.44]),
    ]
    idx = 0
    for z_h, xs in rows:
        for bx in xs:
            idx += 1
            bm = bmesh.new()
            bmesh.ops.create_cube(bm, size=1.0)
            bmesh.ops.scale(bm, vec=Vector((0.68, 0.38, 0.23)), verts=bm.verts)
            bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.078, segments=3, profile=0.5, affect="EDGES", clamp_overlap=True)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            mesh = bpy.data.meshes.new(f"Bag_{idx}")
            bm.to_mesh(mesh)
            bm.free()
            obj = bpy.data.objects.new(f"Bag_{idx}", mesh)
            bpy.context.collection.objects.link(obj)
            obj.location = Vector((bx, (idx % 2) * 0.06 - 0.03, z_h))
            obj.rotation_euler = Euler((((idx * 17) % 5 - 2) * 0.025, ((idx * 13) % 5 - 2) * 0.02, ((idx * 37) % 11 - 5) * 0.035), "XYZ")
            env.assign_material(obj, "Mat_Sandbag")
            env.apply_box_uv(obj, 1.4)
            for p in obj.data.polygons:
                p.use_smooth = True
            objs.append(obj)
    env.join_and_export(objs, os.path.join(out_dir, "Prop_SandbagCluster.fbx"), "Prop_SandbagCluster")


def build_street_lamp(out_dir):
    env.clear_scene()
    objs = [
        env.make_tapered_cylinder("PoleBase", 0.19, 0.135, 0.78, 14, (0, 0, 0.39), mat="Mat_Concrete"),
        env.make_cylinder("BaseFlange", 0.145, 0.05, 14, (0, 0, 0.79), mat="Mat_Trim_Zinc"),
        env.make_tapered_cylinder("PoleShaft", 0.098, 0.060, 4.90, 14, (0, 0, 0.80 + 2.45), mat="Mat_MetalDark"),
        make_bevel_box("InspectDoor", (0.04, 0.085, 0.32), (0.082, 0, 1.42), mat="Mat_Trim_Zinc", bevel=0.004),
        # Smooth multi-segment curved swan-neck arm extending along +X (passes Audit BUG-013 dot > 0.85!)
        env.make_tapered_cylinder("Arm1", 0.056, 0.050, 0.65, 12, (0.20, 0, 5.78), (0, 0.62, 0), mat="Mat_MetalDark"),
        env.make_tapered_cylinder("Arm2", 0.050, 0.045, 0.65, 12, (0.64, 0, 6.10), (0, 1.12, 0), mat="Mat_MetalDark"),
        env.make_tapered_cylinder("Arm3", 0.045, 0.040, 0.56, 12, (1.14, 0, 6.23), (0, 1.48, 0), mat="Mat_MetalDark"),
        make_bevel_box("LampHood", (0.74, 0.36, 0.14), (1.60, 0, 6.26), (0, 0.08, 0), mat="Mat_MetalDark", bevel=0.032),
        make_bevel_box("LampRim", (0.70, 0.32, 0.04), (1.60, 0, 6.18), (0, 0.08, 0), mat="Mat_Trim_Zinc", bevel=0.008),
        make_bevel_box("LampBulb", (0.58, 0.24, 0.085), (1.60, 0, 6.14), (0, 0.08, 0), mat="Mat_LampEmissive", bevel=0.018),
    ]
    env.join_and_export(objs, os.path.join(out_dir, "Prop_StreetLamp.fbx"), "Prop_StreetLamp")


# ---------------------------------------------------------------------------
# 4. RAIDER OUTPOST & TRAP PROPS (5 Distinct High-Readability Silhouettes)
# ---------------------------------------------------------------------------

def _make_segment_rod(name, p0, p1, radius, segments=10, mat="Mat_MetalDark", uv_scale=0.8):
    """Creates a cylinder spanning cleanly from p0 to p1 in world coordinates."""
    v0 = Vector(p0)
    v1 = Vector(p1)
    delta = v1 - v0
    length = delta.length
    mid = (v0 + v1) * 0.5
    quat = delta.normalized().to_track_quat("Z", "Y")
    return env.make_cylinder(name, radius, length, segments, mid, quat.to_euler("XYZ"), mat=mat, uv_scale=uv_scale)


def _make_hollow_ring(name, outer_r, inner_r, height, segments=20, loc=(0, 0, 0), mat="Mat_MetalDark", uv_scale=0.8):
    """Creates a watertight hollow cylindrical ring centered at loc with height along Z."""
    bm = bmesh.new()
    hz = height * 0.5
    outer_bot = []
    outer_top = []
    inner_bot = []
    inner_top = []
    for i in range(segments):
        ang = (2.0 * math.pi * i) / segments
        ca, sa = math.cos(ang), math.sin(ang)
        outer_bot.append(bm.verts.new((outer_r * ca, outer_r * sa, -hz)))
        outer_top.append(bm.verts.new((outer_r * ca, outer_r * sa, hz)))
        inner_bot.append(bm.verts.new((inner_r * ca, inner_r * sa, -hz)))
        inner_top.append(bm.verts.new((inner_r * ca, inner_r * sa, hz)))
    for i in range(segments):
        j = (i + 1) % segments
        bm.faces.new((outer_bot[i], outer_bot[j], outer_top[j], outer_top[i]))
        bm.faces.new((inner_bot[j], inner_bot[i], inner_top[i], inner_top[j]))
        bm.faces.new((outer_top[i], outer_top[j], inner_top[j], inner_top[i]))
        bm.faces.new((inner_bot[i], inner_bot[j], outer_bot[j], outer_bot[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    env.assign_material(obj, mat)
    env.apply_box_uv(obj, uv_scale)
    return obj


def _make_bevel_duffel_body(name, size, loc=(0, 0, 0), mat="Mat_Sandbag", uv_scale=1.5):
    """Creates a softly rounded, gently slumped canvas duffel bag volume grounded flat at its bottom."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.068, segments=3, profile=0.5, affect="EDGES", clamp_overlap=True)
    # Soft organic taper/bulge so the duffel reads clearly as fabric, never a crate.
    half_x = size[0] * 0.5
    half_z = size[2] * 0.5
    for v in bm.verts:
        nx = abs(v.co.x) / max(half_x, 1e-4)
        nz = v.co.z / max(half_z, 1e-4)
        if nz > 0.0:
            v.co.y *= (1.0 - 0.16 * nz)
            v.co.z -= 0.018 * (nx ** 2)
        else:
            # Slightly widen base and clamp flat so it sits firmly on ground.
            v.co.y *= (1.0 + 0.08 * (-nz))
            if v.co.z < -half_z * 0.90:
                v.co.z = -half_z * 0.90
        # Slight midsection belly swell
        v.co.y *= (1.0 + 0.07 * (1.0 - min(1.0, nx ** 2)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    env.assign_material(obj, mat)
    env.apply_box_uv(obj, uv_scale)
    return obj


def build_raider_loot_bag(out_dir):
    env.clear_scene()
    objs = [
        # Grounded rubberized base pad (Z: 0.0 .. 0.020)
        make_bevel_box("BagBasePad", (0.42, 0.25, 0.020), (0, 0, 0.010), mat="Mat_RubberDark", bevel=0.006, uv_scale=1.2),
        # Soft canvas duffel body (~0.46 x 0.30 x 0.23, grounded on base pad)
        _make_bevel_duffel_body("BagMainBody", (0.46, 0.29, 0.225), (-0.01, 0.0, 0.118), mat="Mat_Sandbag", uv_scale=1.5),
        # Asymmetric side end-pocket (+X) and front zip pocket (-Y) -> total ~0.52 x 0.34 m
        make_bevel_box("BagEndPocket", (0.075, 0.20, 0.155), (0.222, 0.0, 0.112), mat="Mat_Sandbag", bevel=0.022, segs=2, uv_scale=1.5),
        make_bevel_box("BagFrontPocket", (0.23, 0.062, 0.132), (-0.015, -0.140, 0.105), mat="Mat_Sandbag", bevel=0.018, segs=2, uv_scale=1.5),
        make_bevel_box("BagFrontPocketZip", (0.19, 0.014, 0.014), (-0.015, -0.172, 0.138), mat="Mat_RubberDark", bevel=0.003),
        # Top storm flap & zipper seam
        make_bevel_box("BagTopFlap", (0.39, 0.056, 0.022), (-0.01, 0.0, 0.226), mat="Mat_RubberDark", bevel=0.006),
        make_bevel_box("BagZipPull", (0.036, 0.024, 0.018), (0.085, 0.0, 0.240), mat="Mat_Trim_Zinc", bevel=0.004),
    ]
    # 2 wraparound compression straps + zinc buckles
    for sx in (-0.125, 0.105):
        objs.append(make_bevel_box(f"StrapBand_{sx:.2f}", (0.038, 0.308, 0.228), (sx, 0.0, 0.122), mat="Mat_RubberDark", bevel=0.008))
        objs.append(make_bevel_box(f"BuckleFront_{sx:.2f}", (0.048, 0.026, 0.046), (sx, -0.156, 0.165), mat="Mat_Trim_Zinc", bevel=0.005))
        objs.append(make_bevel_box(f"BuckleTop_{sx:.2f}", (0.046, 0.040, 0.016), (sx, 0.0, 0.240), mat="Mat_Trim_Zinc", bevel=0.004))
    # Carry handles rising to ~0.28 m total height
    for sy in (-0.048, 0.048):
        for sx in (-0.085, 0.065):
            objs.append(_make_segment_rod(f"HandlePost_{sx:.2f}_{sy:.2f}", (sx, sy, 0.222), (sx, sy * 0.72, 0.270), 0.010, segments=8, mat="Mat_RubberDark"))
        objs.append(_make_segment_rod(f"HandleGrip_{sy:.2f}", (-0.088, sy * 0.72, 0.270), (0.068, sy * 0.72, 0.270), 0.012, segments=10, mat="Mat_RubberDark"))
    # High-visibility loot tag & accent patch so dropped bags pop cleanly on ground
    objs.append(make_bevel_box("LootTagCord", (0.012, 0.012, 0.042), (0.140, -0.150, 0.195), (0.28, 0.0, 0.18), mat="Mat_Trim_Zinc", bevel=0.002))
    objs.append(make_bevel_box("LootTagYellow", (0.082, 0.018, 0.060), (0.152, -0.162, 0.152), (0.22, -0.12, 0.20), mat="Mat_QuarantineYellow", bevel=0.004))
    objs.append(make_bevel_box("LootTopPatch", (0.11, 0.048, 0.014), (-0.01, 0.055, 0.232), mat="Mat_QuarantineYellow", bevel=0.003))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Raider_LootBag.fbx"), "Prop_Raider_LootBag")


def build_raider_outpost_chest(out_dir):
    env.clear_scene()
    objs = [
        # Heavy base skids grounding flush at Z = 0.0
        make_bevel_box("SkidL", (0.11, 0.57, 0.042), (-0.45, 0.0, 0.021), mat="Mat_RubberDark", bevel=0.008),
        make_bevel_box("SkidR", (0.11, 0.57, 0.042), (0.45, 0.0, 0.021), mat="Mat_RubberDark", bevel=0.008),
        # Dark steel chest hull (~1.08 x 0.57 x 0.39)
        make_bevel_box("ChestBody", (1.08, 0.57, 0.39), (0.0, 0.0, 0.237), mat="Mat_MetalDark", bevel=0.018, uv_scale=0.9),
        # Steel lid perimeter frame + recessed weathered wood lid panel (~0.56-0.58 m height)
        make_bevel_box("ChestLidFrame", (1.12, 0.61, 0.072), (0.0, 0.0, 0.464), mat="Mat_MetalDark", bevel=0.014, uv_scale=0.9),
        make_bevel_box("ChestLidWood", (1.02, 0.51, 0.056), (0.0, 0.0, 0.520), mat="Mat_WoodWeathered", bevel=0.012, uv_scale=1.1),
        # Top yellow marker bar for aerial/night loot readability
        make_bevel_box("LidTopStripe", (0.34, 0.11, 0.018), (0.0, 0.0, 0.556), mat="Mat_QuarantineYellow", bevel=0.004),
    ]
    # Vertical structural ribs & steel lid straps
    for sx in (-0.34, 0.0, 0.34):
        objs.append(make_bevel_box(f"BodyRib_{sx:.2f}", (0.058, 0.60, 0.35), (sx, 0.0, 0.238), mat="Mat_MetalDark", bevel=0.006))
        if sx != 0.0:
            objs.append(make_bevel_box(f"LidStrap_{sx:.2f}", (0.068, 0.62, 0.072), (sx, 0.0, 0.522), mat="Mat_MetalDark", bevel=0.008))
            objs.append(make_bevel_box(f"RearHinge_{sx:.2f}", (0.088, 0.042, 0.085), (sx, 0.300, 0.440), mat="Mat_Trim_Zinc", bevel=0.006))
            objs.append(make_bevel_box(f"SideLatch_{sx:.2f}", (0.072, 0.036, 0.105), (sx, -0.304, 0.435), mat="Mat_Trim_Zinc", bevel=0.005))
    # Yellow-black hazard warning segments along front & rear lid band
    for i, hx in enumerate((-0.44, -0.33, -0.22, 0.22, 0.33, 0.44)):
        hmat = "Mat_QuarantineYellow" if (i % 2 == 0) else "Mat_RubberDark"
        objs.append(make_bevel_box(f"HazardFront_{i}", (0.102, 0.018, 0.052), (hx, -0.308, 0.464), mat=hmat, bevel=0.003))
        objs.append(make_bevel_box(f"HazardBack_{i}", (0.102, 0.018, 0.052), (hx, 0.308, 0.464), mat=hmat, bevel=0.003))
    # Reinforced zinc corner angle brackets (8 corners)
    for sx in (-0.542, 0.542):
        for sy in (-0.285, 0.285):
            objs.append(make_bevel_box(f"CornerBot_{sx:.2f}_{sy:.2f}", (0.055, 0.055, 0.115), (sx, sy, 0.095), mat="Mat_Trim_Zinc", bevel=0.006))
            objs.append(make_bevel_box(f"CornerTop_{sx:.2f}_{sy:.2f}", (0.062, 0.062, 0.105), (sx, sy, 0.466), mat="Mat_Trim_Zinc", bevel=0.006))
    # Heavy side carry handles (pushes total width to ~1.16 m)
    for sx in (-1.0, 1.0):
        px = sx * 0.545
        objs.append(make_bevel_box(f"HandlePlate_{sx:.0f}", (0.022, 0.22, 0.10), (px, 0.0, 0.29), mat="Mat_Trim_Zinc", bevel=0.005))
        objs.append(_make_segment_rod(f"HandleBar_{sx:.0f}", (px + sx * 0.028, -0.085, 0.29), (px + sx * 0.028, 0.085, 0.29), 0.014, segments=10, mat="Mat_Trim_Zinc"))
        for sy in (-0.085, 0.085):
            objs.append(_make_segment_rod(f"HandleArm_{sx:.0f}_{sy:.2f}", (px, sy, 0.29), (px + sx * 0.028, sy, 0.29), 0.012, segments=8, mat="Mat_Trim_Zinc"))
    # Prominent central hasp & heavy padlock (instant "locked high-tier chest" silhouette)
    objs.append(make_bevel_box("LockPlate", (0.155, 0.026, 0.165), (0.0, -0.305, 0.400), mat="Mat_Trim_Zinc", bevel=0.005))
    objs.append(make_bevel_box("LockHasp", (0.074, 0.030, 0.175), (0.0, -0.318, 0.435), mat="Mat_Trim_Zinc", bevel=0.006))
    objs.append(make_bevel_box("LockStaple", (0.052, 0.044, 0.046), (0.0, -0.330, 0.352), mat="Mat_Trim_Zinc", bevel=0.006))
    # Padlock shackle + heavy yellow body + keyhole
    objs.append(_make_segment_rod("PadlockShackleL", (-0.032, -0.338, 0.320), (-0.032, -0.338, 0.382), 0.011, segments=8, mat="Mat_Trim_Zinc"))
    objs.append(_make_segment_rod("PadlockShackleR", (0.032, -0.338, 0.320), (0.032, -0.338, 0.382), 0.011, segments=8, mat="Mat_Trim_Zinc"))
    objs.append(_make_segment_rod("PadlockShackleTop", (-0.032, -0.338, 0.382), (0.032, -0.338, 0.382), 0.011, segments=8, mat="Mat_Trim_Zinc"))
    objs.append(make_bevel_box("PadlockBody", (0.122, 0.052, 0.118), (0.0, -0.338, 0.276), mat="Mat_QuarantineYellow", bevel=0.012))
    objs.append(make_bevel_box("PadlockKeyhole", (0.022, 0.012, 0.042), (0.0, -0.365, 0.268), mat="Mat_RubberDark", bevel=0.002))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Raider_OutpostChest.fbx"), "Prop_Raider_OutpostChest")


def build_raider_burn_barrel(out_dir):
    env.clear_scene()
    # Hollow 200L steel drum shell (Ø ~0.58 m, height 0.88 m) with real cut-out vent holes
    segments = 20
    outer_r = 0.285
    z_rings = [0.015, 0.09, 0.19, 0.65, 0.77, 0.865]
    bm = bmesh.new()
    rings = []
    for z in z_rings:
        ring = []
        for i in range(segments):
            ang = (2.0 * math.pi * i) / segments
            ring.append(bm.verts.new((outer_r * math.cos(ang), outer_r * math.sin(ang), z)))
        rings.append(ring)
    # Build shell faces, skipping vent openings in lower intake band (row 1) and upper rim band (row 3)
    for r_idx in range(len(z_rings) - 1):
        for i in range(segments):
            j = (i + 1) % segments
            if r_idx == 1 and i in (0, 5, 10, 15):
                continue
            if r_idx == 3 and i in (2, 6, 10, 14, 18):
                continue
            bm.faces.new((rings[r_idx][i], rings[r_idx][j], rings[r_idx + 1][j], rings[r_idx + 1][i]))
    bmesh.ops.solidify(bm, geom=list(bm.faces), thickness=0.016)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    shell_mesh = bpy.data.meshes.new("BarrelShell")
    bm.to_mesh(shell_mesh)
    bm.free()
    shell_obj = bpy.data.objects.new("BarrelShell", shell_mesh)
    bpy.context.collection.objects.link(shell_obj)
    env.assign_material(shell_obj, "Mat_MetalDark")
    env.apply_box_uv(shell_obj, 0.9)

    objs = [
        shell_obj,
        # Solid bottom base plate grounded flush at Z = 0.0
        env.make_cylinder("BarrelBottom", 0.285, 0.032, segments, (0, 0, 0.016), mat="Mat_MetalDark", uv_scale=0.9),
        # Bottom & top rolled chimes + 2 prominent rolling hoops (Sicken)
        _make_hollow_ring("ChimeBot", 0.296, 0.264, 0.034, segments, (0, 0, 0.017), mat="Mat_MetalDark"),
        _make_hollow_ring("ChimeTop", 0.297, 0.260, 0.036, segments, (0, 0, 0.862), mat="Mat_Trim_Zinc"),
        _make_hollow_ring("RollHoopLow", 0.302, 0.278, 0.040, segments, (0, 0, 0.30), mat="Mat_MetalDark"),
        _make_hollow_ring("RollHoopHigh", 0.302, 0.278, 0.040, segments, (0, 0, 0.58), mat="Mat_MetalDark"),
        # Internal glowing coal/ash bed (visible through top opening & upper/lower vents)
        env.make_faceted_blob("EmberBedLower", 0.245, (0, 0, 0.14), scale=(1.0, 1.0, 0.45), mat="Mat_EmissiveRedCross", seed=11, jitter=0.14, subdiv=2),
        env.make_faceted_blob("EmberBedMain", 0.242, (0, 0, 0.62), scale=(1.0, 1.0, 0.48), mat="Mat_AmberEmissive", seed=23, jitter=0.18, subdiv=2),
        env.make_faceted_blob("EmberCoreHot1", 0.125, (0.04, -0.03, 0.72), scale=(1.1, 0.9, 0.55), mat="Mat_EmissiveRedCross", seed=31, jitter=0.22, subdiv=1),
        env.make_faceted_blob("EmberCoreHot2", 0.105, (-0.07, 0.05, 0.71), scale=(0.95, 1.1, 0.50), mat="Mat_EmissiveRedCross", seed=47, jitter=0.20, subdiv=1),
        env.make_faceted_blob("EmberCoreHot3", 0.092, (0.02, 0.08, 0.74), scale=(1.0, 0.8, 0.48), mat="Mat_AmberEmissive", seed=53, jitter=0.22, subdiv=1),
    ]
    # Crossed charred wooden logs poking slightly out of the barrel rim
    log_specs = [
        ((-0.14, -0.08, 0.52), (0.16, 0.12, 0.96), 0.046),
        ((0.15, -0.10, 0.54), (-0.11, 0.14, 0.94), 0.042),
        ((-0.05, 0.15, 0.50), (0.09, -0.15, 0.92), 0.040),
        ((0.08, 0.06, 0.56), (-0.18, -0.05, 0.90), 0.036),
        ((-0.10, 0.02, 0.58), (0.12, 0.02, 0.86), 0.038),
    ]
    for idx, (p0, p1, rad) in enumerate(log_specs):
        objs.append(_make_segment_rod(f"CharredLog_{idx}", p0, p1, rad, segments=9, mat="Mat_WoodWeathered", uv_scale=1.2))
    # Subtle bent rim notches / improvised carrying tabs at top edge
    for ang_deg in (35, 215):
        ar = math.radians(ang_deg)
        tx, ty = math.cos(ar) * 0.295, math.sin(ar) * 0.295
        objs.append(make_bevel_box(f"RimTab_{ang_deg}", (0.052, 0.026, 0.048), (tx, ty, 0.845), (0.0, 0.0, ar), mat="Mat_Trim_Zinc", bevel=0.004))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Raider_BurnBarrel.fbx"), "Prop_Raider_BurnBarrel")


def _make_tattered_banner_cloth(name, x_left, x_right, z_top_left, z_top_right, z_bot_base, thick=0.022, mat="Mat_Sandbag"):
    """Creates a solid double-sided hanging banner cloth with gentle wave & torn bottom teeth."""
    cols = 8
    rows = 5
    bm = bmesh.new()
    front = []
    back = []
    # Jagged torn bottom offsets per column so silhouette screams Raider banner
    tear_offsets = [0.04, 0.24, 0.10, 0.34, 0.02, 0.28, 0.14, 0.30, 0.06]
    for r in range(rows + 1):
        v = r / rows  # 0 = top bar, 1 = bottom edge
        f_row = []
        b_row = []
        for c in range(cols + 1):
            u = c / cols
            x = x_left + (x_right - x_left) * u
            z_top = z_top_left + (z_top_right - z_top_left) * u
            z_bot = z_bot_base + tear_offsets[c]
            z = z_top + (z_bot - z_top) * v
            # Subtle organic wind flutter along Y
            wave = math.sin(u * math.pi * 1.6 + v * 1.4) * 0.032 * v
            f_row.append(bm.verts.new((x, wave - thick * 0.5, z)))
            b_row.append(bm.verts.new((x, wave + thick * 0.5, z)))
        front.append(f_row)
        back.append(b_row)
    for r in range(rows):
        for c in range(cols):
            bm.faces.new((front[r][c], front[r][c + 1], front[r + 1][c + 1], front[r + 1][c]))
            bm.faces.new((back[r][c + 1], back[r][c], back[r + 1][c], back[r + 1][c + 1]))
    # Close perimeter edges
    for c in range(cols):
        bm.faces.new((front[0][c], back[0][c], back[0][c + 1], front[0][c + 1]))
        bm.faces.new((front[rows][c + 1], back[rows][c + 1], back[rows][c], front[rows][c]))
    for r in range(rows):
        bm.faces.new((front[r][0], front[r + 1][0], back[r + 1][0], back[r][0]))
        bm.faces.new((front[r + 1][cols], front[r][cols], back[r][cols], back[r + 1][cols]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    env.assign_material(obj, mat)
    env.apply_box_uv(obj, 1.1)
    return obj


def build_raider_banner(out_dir):
    env.clear_scene()
    objs = [
        # Stable crossed steel ground base centered around mast & banner CG (Z: 0.0 .. 0.048)
        make_bevel_box("BaseCrossX", (0.76, 0.095, 0.040), (-0.18, 0.0, 0.020), mat="Mat_MetalDark", bevel=0.006),
        make_bevel_box("BaseCrossY", (0.095, 0.56, 0.040), (-0.42, 0.0, 0.020), mat="Mat_MetalDark", bevel=0.006),
        make_bevel_box("BaseFlange", (0.20, 0.20, 0.028), (-0.42, 0.0, 0.046), mat="Mat_Trim_Zinc", bevel=0.006),
        # Main vertical steel mast (height ~2.15 m) + angled crossbar (~1.05 m total span)
        env.make_tapered_cylinder("MastPole", 0.036, 0.028, 2.08, 12, (-0.42, 0.0, 1.07), mat="Mat_MetalDark"),
        env.make_cylinder("MastCapCollar", 0.040, 0.06, 12, (-0.42, 0.0, 2.09), mat="Mat_Trim_Zinc"),
        env.make_tapered_cylinder("MastFinial", 0.030, 0.006, 0.08, 10, (-0.42, 0.0, 2.13), mat="Mat_EmissiveRedCross"),
        # Slightly canted crossbar (X: -0.50 .. +0.52 => ~1.02-1.05 m wide)
        _make_segment_rod("Crossbar", (-0.50, 0.0, 2.00), (0.52, 0.0, 1.84), 0.024, segments=10, mat="Mat_WoodWeathered"),
        _make_segment_rod("CrossbarBracket", (-0.42, 0.0, 1.62), (0.14, 0.0, 1.90), 0.016, segments=8, mat="Mat_MetalDark"),
        make_bevel_box("CrossbarClamp", (0.09, 0.075, 0.09), (-0.42, 0.0, 1.98), mat="Mat_Trim_Zinc", bevel=0.006),
        # Low wooden stabilizer stake clamped to base front
        _make_segment_rod("BaseBrace", (-0.42, 0.0, 0.42), (-0.12, 0.0, 0.035), 0.016, segments=8, mat="Mat_Trim_Zinc"),
        # Tattered fabric banner hanging from angled crossbar
        _make_tattered_banner_cloth("BannerCloth", -0.34, 0.48, 1.94, 1.82, 0.62, thick=0.024, mat="Mat_Sandbag"),
    ]
    # Hanging tie wraps securing cloth to the angled crossbar
    for u in (0.08, 0.34, 0.62, 0.88):
        tx = -0.34 + (0.48 - (-0.34)) * u
        tz = 1.97 + (1.84 - 1.97) * u
        objs.append(make_bevel_box(f"ClothTie_{u:.2f}", (0.026, 0.068, 0.078), (tx, 0.0, tz - 0.01), mat="Mat_RubberDark", bevel=0.004))
    # Bold double-sided Raider warning stripes & X emblem (red + yellow for instant silhouette/night read)
    for side in (-1.0, 1.0):
        sy = side * 0.022
        objs.append(make_bevel_box(f"TopWarnYellow_{side:.0f}", (0.76, 0.014, 0.11), (0.07, sy, 1.72), (0.0, 0.14, 0.0), mat="Mat_QuarantineYellow", bevel=0.003))
        objs.append(make_bevel_box(f"LowerWarnDark_{side:.0f}", (0.74, 0.014, 0.075), (0.07, sy + side * 0.004, 1.08), (0.0, 0.10, 0.0), mat="Mat_RubberDark", bevel=0.003))
        objs.append(make_bevel_box(f"EmblemSlashA_{side:.0f}", (0.56, 0.016, 0.095), (0.07, sy + side * 0.006, 1.38), (0.0, 0.72, 0.0), mat="Mat_EmissiveRedCross", bevel=0.004))
        objs.append(make_bevel_box(f"EmblemSlashB_{side:.0f}", (0.56, 0.016, 0.095), (0.07, sy + side * 0.006, 1.38), (0.0, -0.58, 0.0), mat="Mat_EmissiveRedCross", bevel=0.004))
        objs.append(make_bevel_box(f"LowerWarnRed_{side:.0f}", (0.28, 0.015, 0.070), (0.07, sy + side * 0.008, 0.96), (0.0, 0.08, 0.0), mat="Mat_QuarantineYellow", bevel=0.003))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Raider_Banner.fbx"), "Prop_Raider_Banner")


def build_raider_tripwire_can(out_dir):
    env.clear_scene()
    objs = []
    # 2 driven stakes at X = -0.80 m and +0.80 m (height ~0.34 m), angled gently outward under wire tension
    for sx in (-1.0, 1.0):
        bx = sx * 0.80
        lean_top_x = bx + sx * 0.022
        objs.append(_make_segment_rod(f"StakePost_{sx:.0f}", (bx, 0.0, 0.0), (lean_top_x, 0.0, 0.34), 0.027, segments=8, mat="Mat_WoodWeathered", uv_scale=1.5))
        objs.append(env.make_cylinder(f"StakeBaseCollar_{sx:.0f}", 0.042, 0.028, 10, (bx, 0.0, 0.014), mat="Mat_MetalDark"))
        objs.append(_make_segment_rod(f"StakeCap_{sx:.0f}", (bx + sx * 0.018, 0.0, 0.305), (lean_top_x, 0.0, 0.345), 0.031, segments=8, mat="Mat_MetalDark"))
        objs.append(_make_segment_rod(f"StakeYellowTape_{sx:.0f}", (bx + sx * 0.015, 0.0, 0.252), (bx + sx * 0.018, 0.0, 0.286), 0.030, segments=10, mat="Mat_QuarantineYellow"))
        # Wire eyelet wrap on the inner face at Z = 0.22 m
        objs.append(_make_segment_rod(f"StakeTieWrap_{sx:.0f}", (bx + sx * 0.014, 0.0, 0.214), (bx + sx * 0.014, 0.0, 0.228), 0.032, segments=10, mat="Mat_Trim_Zinc"))
        objs.append(make_bevel_box(f"Eyelet_{sx:.0f}", (0.036, 0.024, 0.030), (bx - sx * 0.012, 0.0, 0.221), mat="Mat_Trim_Zinc", bevel=0.004))
    # Taut tripwire (~0.012 m thick => radius 0.006 m) with tiny catenary sag toward the cans in the center
    wire_pts = [(-0.79, 0.0, 0.222), (-0.28, 0.0, 0.212), (0.28, 0.0, 0.212), (0.79, 0.0, 0.222)]
    for i in range(len(wire_pts) - 1):
        objs.append(_make_segment_rod(f"TripWire_{i}", wire_pts[i], wire_pts[i + 1], 0.006, segments=8, mat="Mat_QuarantineYellow", uv_scale=2.0))
    # Small zinc splice sleeves near stakes
    for sx in (-0.71, 0.71):
        objs.append(_make_segment_rod(f"WireSplice_{sx:.2f}", (sx - 0.025, 0.0, 0.220), (sx + 0.025, 0.0, 0.220), 0.009, segments=8, mat="Mat_Trim_Zinc"))
    # 4 clattering hanging tin cans clustered in the center (cleanly suspended above Z=0.04)
    can_specs = [
        (-0.21, 0.010, 0.118, 0.038, 0.105, (0.08, 0.12, 0.0), "Mat_EmissiveRedCross"),
        (-0.07, -0.014, 0.102, 0.041, 0.112, (-0.10, -0.08, 0.2), "Mat_EmissiveRedCross"),
        (0.08, 0.012, 0.112, 0.036, 0.098, (0.12, -0.10, -0.2), "Mat_QuarantineYellow"),
        (0.22, -0.008, 0.122, 0.039, 0.108, (-0.06, 0.14, 0.1), "Mat_EmissiveRedCross"),
    ]
    for idx, (cx, cy, cz, rad, h, rot, label_mat) in enumerate(can_specs):
        objs.append(_make_segment_rod(f"CanCord_{idx}", (cx, 0.0, 0.212), (cx, cy, cz + h * 0.50), 0.0035, segments=6, mat="Mat_Trim_Zinc"))
        objs.append(env.make_cylinder(f"CanBody_{idx}", rad, h, 14, (cx, cy, cz), rot, mat="Mat_Trim_Zinc", uv_scale=1.6))
        objs.append(env.make_cylinder(f"CanRimTop_{idx}", rad + 0.003, 0.012, 14, (cx, cy, cz + h * 0.46), rot, mat="Mat_MetalDark", uv_scale=1.6))
        objs.append(env.make_cylinder(f"CanRimBot_{idx}", rad + 0.003, 0.012, 14, (cx, cy, cz - h * 0.46), rot, mat="Mat_MetalDark", uv_scale=1.6))
        objs.append(env.make_cylinder(f"CanLabel_{idx}", rad + 0.0018, h * 0.52, 14, (cx, cy, cz), rot, mat=label_mat, uv_scale=1.6))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Raider_TripwireCan.fbx"), "Prop_Raider_TripwireCan")


ASSET_BUILDERS = {
    "Prop_LootCrate_Supply": build_loot_crate_supply,
    "Prop_LootCrate_Med": build_loot_crate_med,
    "Prop_LootCrate_Tech": build_loot_crate_tech,
    "Prop_Exfil_QuietGate": build_exfil_quiet_gate,
    "Prop_Exfil_LoudSiren": build_exfil_loud_siren,
    "Prop_JerseyBarrier": build_jersey_barrier,
    "Prop_SandbagCluster": build_sandbag_cluster,
    "Prop_StreetLamp": build_street_lamp,
    "Prop_Raider_LootBag": build_raider_loot_bag,
    "Prop_Raider_OutpostChest": build_raider_outpost_chest,
    "Prop_Raider_BurnBarrel": build_raider_burn_barrel,
    "Prop_Raider_Banner": build_raider_banner,
    "Prop_Raider_TripwireCan": build_raider_tripwire_can,
}


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out_dir = os.path.abspath("Assets/_Project/Art/Models/Environment")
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
            raise ValueError(f"Unknown gameplay prop '{key}'.")
        ASSET_BUILDERS[key](out_dir)

    print(f"[ZSE BLENDER v4] Gameplay, barricade & street lighting props ({len(targets)} FBX assets) generated in {out_dir}")


if __name__ == "__main__":
    main()
