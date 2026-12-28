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


def _remap_uv_to_quadrant(obj, col, row_from_bottom, pad=0.04, fit_stretch=False):
    """Maps an object's UVs strictly inside one padded 2x2 atlas quadrant and assigns Mat_Prop_Raider_LootBag."""
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.verify()

    us = [loop[uv_layer].uv.x for f in bm.faces for loop in f.loops]
    vs = [loop[uv_layer].uv.y for f in bm.faces for loop in f.loops]
    if us and vs:
        u_min, u_max = min(us), max(us)
        v_min, v_max = min(vs), max(vs)
        du = max(u_max - u_min, 1e-4)
        dv = max(v_max - v_min, 1e-4)
        u0 = col * 0.5 + pad
        u1 = (col + 1) * 0.5 - pad
        v0 = row_from_bottom * 0.5 + pad
        v1 = (row_from_bottom + 1) * 0.5 - pad
        span_u = max(u1 - u0, 1e-4)
        span_v = max(v1 - v0, 1e-4)
        if fit_stretch:
            su = span_u / du
            sv = span_v / dv
            ou = u0
            ov = v0
        else:
            s = min(span_u / du, span_v / dv)
            su = s
            sv = s
            ou = u0 + (span_u - du * s) * 0.5
            ov = v0 + (span_v - dv * s) * 0.5
        for f in bm.faces:
            for loop in f.loops:
                uv = loop[uv_layer].uv
                nu = min(max(ou + (uv.x - u_min) * su, u0), u1)
                nv = min(max(ov + (uv.y - v_min) * sv, v0), v1)
                loop[uv_layer].uv = (nu, nv)

    bm.to_mesh(mesh)
    bm.free()
    env.assign_material(obj, "Mat_Prop_Raider_LootBag")


def build_raider_loot_bag(out_dir):
    env.clear_scene()
    canvas_parts = []
    webbing_parts = []
    metal_parts = []
    amber_parts = []

    # Grounded rubberized base pad (Z: 0.0 .. 0.020)
    webbing_parts.append(make_bevel_box("BagBasePad", (0.42, 0.25, 0.020), (0, 0, 0.010), mat="Mat_Prop_Raider_LootBag", bevel=0.006, uv_scale=1.2))
    # Soft canvas duffel body (~0.46 x 0.30 x 0.23, grounded on base pad)
    canvas_parts.append(_make_bevel_duffel_body("BagMainBody", (0.46, 0.29, 0.225), (-0.01, 0.0, 0.118), mat="Mat_Prop_Raider_LootBag", uv_scale=1.5))
    # Asymmetric side end-pocket (+X) and front zip pocket (-Y) -> total ~0.52 x 0.34 m
    canvas_parts.append(make_bevel_box("BagEndPocket", (0.075, 0.20, 0.155), (0.222, 0.0, 0.112), mat="Mat_Prop_Raider_LootBag", bevel=0.022, segs=2, uv_scale=1.5))
    canvas_parts.append(make_bevel_box("BagFrontPocket", (0.23, 0.062, 0.132), (-0.015, -0.140, 0.105), mat="Mat_Prop_Raider_LootBag", bevel=0.018, segs=2, uv_scale=1.5))
    webbing_parts.append(make_bevel_box("BagFrontPocketZip", (0.19, 0.014, 0.014), (-0.015, -0.172, 0.138), mat="Mat_Prop_Raider_LootBag", bevel=0.003))
    # Top storm flap & zipper seam
    webbing_parts.append(make_bevel_box("BagTopFlap", (0.39, 0.056, 0.022), (-0.01, 0.0, 0.226), mat="Mat_Prop_Raider_LootBag", bevel=0.006))
    metal_parts.append(make_bevel_box("BagZipPull", (0.036, 0.024, 0.018), (0.085, 0.0, 0.240), mat="Mat_Prop_Raider_LootBag", bevel=0.004))
    # 2 wraparound compression straps + gunmetal buckles
    for sx in (-0.125, 0.105):
        webbing_parts.append(make_bevel_box(f"StrapBand_{sx:.2f}", (0.038, 0.308, 0.228), (sx, 0.0, 0.122), mat="Mat_Prop_Raider_LootBag", bevel=0.008))
        metal_parts.append(make_bevel_box(f"BuckleFront_{sx:.2f}", (0.048, 0.026, 0.046), (sx, -0.156, 0.165), mat="Mat_Prop_Raider_LootBag", bevel=0.005))
        metal_parts.append(make_bevel_box(f"BuckleTop_{sx:.2f}", (0.046, 0.040, 0.016), (sx, 0.0, 0.240), mat="Mat_Prop_Raider_LootBag", bevel=0.004))
    # Carry handles rising to ~0.28 m total height
    for sy in (-0.048, 0.048):
        for sx in (-0.085, 0.065):
            webbing_parts.append(_make_segment_rod(f"HandlePost_{sx:.2f}_{sy:.2f}", (sx, sy, 0.222), (sx, sy * 0.72, 0.270), 0.010, segments=8, mat="Mat_Prop_Raider_LootBag"))
        webbing_parts.append(_make_segment_rod(f"HandleGrip_{sy:.2f}", (-0.088, sy * 0.72, 0.270), (0.068, sy * 0.72, 0.270), 0.012, segments=10, mat="Mat_Prop_Raider_LootBag"))
    # High-visibility weathered amber loot tag & accent patch
    metal_parts.append(make_bevel_box("LootTagCord", (0.012, 0.012, 0.042), (0.140, -0.150, 0.195), (0.28, 0.0, 0.18), mat="Mat_Prop_Raider_LootBag", bevel=0.002))
    amber_parts.append(make_bevel_box("LootTagYellow", (0.082, 0.018, 0.060), (0.152, -0.162, 0.152), (0.22, -0.12, 0.20), mat="Mat_Prop_Raider_LootBag", bevel=0.004))
    amber_parts.append(make_bevel_box("LootTopPatch", (0.11, 0.048, 0.014), (-0.01, 0.055, 0.232), mat="Mat_Prop_Raider_LootBag", bevel=0.003))

    # Map each part into its dedicated 2x2 PBR atlas quadrant (zero bleed, single Mat_Prop_Raider_LootBag slot)
    for o in canvas_parts:
        _remap_uv_to_quadrant(o, col=0, row_from_bottom=1, pad=0.04, fit_stretch=False)
    for o in webbing_parts:
        _remap_uv_to_quadrant(o, col=1, row_from_bottom=1, pad=0.04, fit_stretch=False)
    for o in metal_parts:
        _remap_uv_to_quadrant(o, col=0, row_from_bottom=0, pad=0.04, fit_stretch=False)
    for o in amber_parts:
        _remap_uv_to_quadrant(o, col=1, row_from_bottom=0, pad=0.04, fit_stretch=True)

    objs = canvas_parts + webbing_parts + metal_parts + amber_parts
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Raider_LootBag.fbx"), "Prop_Raider_LootBag")


def _join_group_with_pivot(objs, group_name, pivot_world=(0.0, 0.0, 0.0), smooth_hard=False):
    """Joins a list of objects into one mesh object whose origin sits exactly at pivot_world."""
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    active = bpy.context.view_layer.objects.active
    active.name = group_name
    active.data.name = f"{group_name}_Mesh"
    bpy.context.scene.cursor.location = Vector(pivot_world)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    for poly in active.data.polygons:
        poly.use_smooth = smooth_hard
    return active


def _export_hierarchy(objs, filepath):
    """Exports multiple unjoined sibling mesh objects preserving their exact names and pivot origins for Unity."""
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        object_types={"MESH", "EMPTY"},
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
    summary = ", ".join(f"{o.name}(v={len(o.data.vertices)},p={tuple(round(c,3) for c in o.location)})" for o in objs)
    print(f"[BLENDER FBX HIER] Exported {filepath} -> {summary}")


def _make_shackle_arch(name, half_span_x, y_pos, z_base, z_arc_center, arc_r, tube_r, mat, segs_arc=12, segs_ring=8):
    """Builds a smooth continuous U-shaped steel padlock shackle tube in XZ plane."""
    pts = [
        (-half_span_x, y_pos, z_base),
    ]
    for i in range(segs_arc + 1):
        ang = math.pi - (math.pi * i) / segs_arc
        pts.append((math.cos(ang) * arc_r, y_pos, z_arc_center + math.sin(ang) * arc_r))
    pts.append((half_span_x, y_pos, z_base))

    bm = bmesh.new()
    rings = []
    n = len(pts)
    for i, p in enumerate(pts):
        vp = Vector(p)
        if i == 0:
            tan = (Vector(pts[1]) - vp).normalized()
        elif i == n - 1:
            tan = (vp - Vector(pts[-2])).normalized()
        else:
            tan = (Vector(pts[i + 1]) - Vector(pts[i - 1])).normalized()
        up = Vector((0.0, 1.0, 0.0))
        binorm = tan.cross(up).normalized()
        norm = binorm.cross(tan).normalized()
        ring = []
        for s in range(segs_ring):
            a = (2.0 * math.pi * s) / segs_ring
            ring.append(bm.verts.new(vp + (math.cos(a) * norm + math.sin(a) * binorm) * tube_r))
        rings.append(ring)
    for i in range(n - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(segs_ring):
            sn = (s + 1) % segs_ring
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    env.assign_material(obj, mat)
    env.apply_box_uv(obj, 1.2)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    return obj


def build_raider_outpost_chest(out_dir):
    """Exports a clean 3-object hierarchy (ChestBase, ChestLid pivoted at rear hinge (0,0.300,0.440), ChestPadlock)."""
    env.clear_scene()

    # Exact hinge pivot in Blender right-handed Z-up coordinates.
    # Rear is +Y (+0.300), front with padlock is -Y (-0.338).
    # In Unity (axis_forward='-Z', axis_up='Y'), Blender (x, y, z) -> Unity (-x, z, -y):
    #   pivot = (0.0, 0.440, -0.300), front = +Z, Quaternion.Euler(-58f, 0f, 0f) opens lid UP & BACK!
    hinge_pivot = (0.0, 0.300, 0.440)

    # ------------------------------------------------------------------
    # 1. ChestBase (hollow interior, >= 0.045 m walls, grounded at Z = 0)
    # ------------------------------------------------------------------
    base_objs = [
        # Heavy base skids grounding flush at Z = 0.0
        make_bevel_box("SkidL", (0.11, 0.57, 0.042), (-0.45, 0.0, 0.021), mat="Mat_RubberDark", bevel=0.008),
        make_bevel_box("SkidR", (0.11, 0.57, 0.042), (0.45, 0.0, 0.021), mat="Mat_RubberDark", bevel=0.008),
        # Hollow steel chest hull: outer 1.08 x 0.57 x 0.39 (Z: 0.042 .. 0.432), wall thickness = 0.048 m
        make_bevel_box("ChestFloor", (1.08, 0.57, 0.050), (0.0, 0.0, 0.067), mat="Mat_MetalDark", bevel=0.010, uv_scale=0.9),
        make_bevel_box("ChestWallFront", (1.08, 0.048, 0.390), (0.0, -0.261, 0.237), mat="Mat_MetalDark", bevel=0.010, uv_scale=0.9),
        make_bevel_box("ChestWallBack", (1.08, 0.048, 0.390), (0.0, 0.261, 0.237), mat="Mat_MetalDark", bevel=0.010, uv_scale=0.9),
        make_bevel_box("ChestWallLeft", (0.048, 0.486, 0.390), (-0.516, 0.0, 0.237), mat="Mat_MetalDark", bevel=0.010, uv_scale=0.9),
        make_bevel_box("ChestWallRight", (0.048, 0.486, 0.390), (0.516, 0.0, 0.237), mat="Mat_MetalDark", bevel=0.010, uv_scale=0.9),
        # Dark protective rubber interior floor mat & inner wall liner panels (crisp depth when open!)
        make_bevel_box("InnerFloorLiner", (0.976, 0.466, 0.018), (0.0, 0.0, 0.100), mat="Mat_RubberDark", bevel=0.004, uv_scale=1.2),
        make_bevel_box("InnerWallFront", (0.972, 0.016, 0.310), (0.0, -0.232, 0.260), mat="Mat_RubberDark", bevel=0.003, uv_scale=1.2),
        make_bevel_box("InnerWallBack", (0.972, 0.016, 0.310), (0.0, 0.232, 0.260), mat="Mat_RubberDark", bevel=0.003, uv_scale=1.2),
        make_bevel_box("InnerWallLeft", (0.016, 0.464, 0.310), (-0.484, 0.0, 0.260), mat="Mat_RubberDark", bevel=0.003, uv_scale=1.2),
        make_bevel_box("InnerWallRight", (0.016, 0.464, 0.310), (0.484, 0.0, 0.260), mat="Mat_RubberDark", bevel=0.003, uv_scale=1.2),
        # Weather-seal rim gasket along top perimeter of chest base (Z: 0.428 .. 0.440)
        make_bevel_box("RimGasketFront", (1.07, 0.036, 0.014), (0.0, -0.262, 0.433), mat="Mat_RubberDark", bevel=0.003),
        make_bevel_box("RimGasketBack", (1.07, 0.036, 0.014), (0.0, 0.262, 0.433), mat="Mat_RubberDark", bevel=0.003),
        make_bevel_box("RimGasketLeft", (0.036, 0.50, 0.014), (-0.517, 0.0, 0.433), mat="Mat_RubberDark", bevel=0.003),
        make_bevel_box("RimGasketRight", (0.036, 0.50, 0.014), (0.517, 0.0, 0.433), mat="Mat_RubberDark", bevel=0.003),
        # Interior subtle partition ribs along bottom floor (low height so interior stays unmistakably empty/deep)
        make_bevel_box("InnerFloorRibL", (0.022, 0.46, 0.026), (-0.22, 0.0, 0.120), mat="Mat_MetalDark", bevel=0.004),
        make_bevel_box("InnerFloorRibR", (0.022, 0.46, 0.026), (0.22, 0.0, 0.120), mat="Mat_MetalDark", bevel=0.004),
    ]
    # External vertical structural ribs (outside front & back walls only — never blocking hollow interior!)
    for sx in (-0.34, 0.0, 0.34):
        base_objs.append(make_bevel_box(f"BodyRibFront_{sx:.2f}", (0.058, 0.030, 0.35), (sx, -0.292, 0.238), mat="Mat_MetalDark", bevel=0.006))
        base_objs.append(make_bevel_box(f"BodyRibBack_{sx:.2f}", (0.058, 0.030, 0.35), (sx, 0.292, 0.238), mat="Mat_MetalDark", bevel=0.006))
        if sx != 0.0:
            # Lower hinge leaf + cylindrical hinge pin aligned exactly at Y = +0.300, Z = 0.440
            base_objs.append(make_bevel_box(f"RearHingeBase_{sx:.2f}", (0.088, 0.038, 0.052), (sx, 0.298, 0.410), mat="Mat_Trim_Zinc", bevel=0.005))
            base_objs.append(env.make_cylinder(f"RearHingePin_{sx:.2f}", 0.015, 0.112, 10, (sx, 0.300, 0.440), (0.0, math.pi * 0.5, 0.0), mat="Mat_Trim_Zinc"))
            # Lower latch catch plate on front wall
            base_objs.append(make_bevel_box(f"SideLatchBase_{sx:.2f}", (0.072, 0.032, 0.056), (sx, -0.301, 0.402), mat="Mat_Trim_Zinc", bevel=0.005))
    # Reinforced zinc corner angle brackets (4 bottom corners)
    for sx in (-0.542, 0.542):
        for sy in (-0.285, 0.285):
            base_objs.append(make_bevel_box(f"CornerBot_{sx:.2f}_{sy:.2f}", (0.055, 0.055, 0.115), (sx, sy, 0.095), mat="Mat_Trim_Zinc", bevel=0.006))
    # Heavy side carry handles
    for sx in (-1.0, 1.0):
        px = sx * 0.545
        base_objs.append(make_bevel_box(f"HandlePlate_{sx:.0f}", (0.022, 0.22, 0.10), (px, 0.0, 0.29), mat="Mat_Trim_Zinc", bevel=0.005))
        base_objs.append(_make_segment_rod(f"HandleBar_{sx:.0f}", (px + sx * 0.028, -0.085, 0.29), (px + sx * 0.028, 0.085, 0.29), 0.014, segments=10, mat="Mat_Trim_Zinc"))
        for sy in (-0.085, 0.085):
            base_objs.append(_make_segment_rod(f"HandleArm_{sx:.0f}_{sy:.2f}", (px, sy, 0.29), (px + sx * 0.028, sy, 0.29), 0.012, segments=8, mat="Mat_Trim_Zinc"))
    # Central lower lock mounting plate & padlock staple eye (attached to ChestBase!)
    base_objs.append(make_bevel_box("LockPlate", (0.155, 0.024, 0.120), (0.0, -0.298, 0.372), mat="Mat_Trim_Zinc", bevel=0.005))
    base_objs.append(make_bevel_box("LockStaple", (0.052, 0.044, 0.046), (0.0, -0.326, 0.352), mat="Mat_Trim_Zinc", bevel=0.006))
    chest_base = _join_group_with_pivot(base_objs, "ChestBase", pivot_world=(0.0, 0.0, 0.0))

    # ------------------------------------------------------------------
    # 2. ChestLid (origin EXACTLY on hinge axis (0.0, +0.300, 0.440))
    # ------------------------------------------------------------------
    lid_objs = [
        # Main steel lid perimeter frame (Z: 0.436 .. 0.508 — clears base top & gasket cleanly!)
        make_bevel_box("ChestLidFrame", (1.12, 0.61, 0.072), (0.0, 0.0, 0.472), mat="Mat_MetalDark", bevel=0.014, uv_scale=0.9),
        # Dark recessed underside ceiling liner + reinforcing steel cross-ribs (visible when opened!)
        make_bevel_box("LidInnerLiner", (0.98, 0.47, 0.014), (0.0, 0.0, 0.438), mat="Mat_RubberDark", bevel=0.004, uv_scale=1.2),
        make_bevel_box("LidInnerRibL", (0.042, 0.46, 0.018), (-0.34, 0.0, 0.434), mat="Mat_MetalDark", bevel=0.004),
        make_bevel_box("LidInnerRibR", (0.042, 0.46, 0.018), (0.34, 0.0, 0.434), mat="Mat_MetalDark", bevel=0.004),
        # Recessed weathered wood top panel
        make_bevel_box("ChestLidWood", (1.02, 0.51, 0.056), (0.0, 0.0, 0.524), mat="Mat_WoodWeathered", bevel=0.012, uv_scale=1.1),
        # Top yellow marker bar for aerial/night loot readability
        make_bevel_box("LidTopStripe", (0.34, 0.11, 0.018), (0.0, 0.0, 0.558), mat="Mat_QuarantineYellow", bevel=0.004),
        # Central upper lock hasp swinging UP with the lid!
        make_bevel_box("LockHasp", (0.074, 0.028, 0.145), (0.0, -0.316, 0.438), mat="Mat_Trim_Zinc", bevel=0.006),
    ]
    for sx in (-0.34, 0.34):
        lid_objs.append(make_bevel_box(f"LidStrap_{sx:.2f}", (0.068, 0.62, 0.070), (sx, 0.0, 0.524), mat="Mat_MetalDark", bevel=0.008))
        # Upper hinge knuckle riding cleanly onto RearHingePin at (sx, 0.300, 0.440)
        lid_objs.append(make_bevel_box(f"RearHingeLid_{sx:.2f}", (0.062, 0.040, 0.048), (sx, 0.298, 0.464), mat="Mat_Trim_Zinc", bevel=0.005))
        # Upper latch tongue matching SideLatchBase
        lid_objs.append(make_bevel_box(f"SideLatchLid_{sx:.2f}", (0.064, 0.030, 0.060), (sx, -0.308, 0.456), mat="Mat_Trim_Zinc", bevel=0.005))
    # Yellow-black hazard warning segments along front & rear lid band (bottom Z >= 0.446, cleanly above hinge Z=0.440!)
    for i, hx in enumerate((-0.44, -0.33, -0.22, 0.22, 0.33, 0.44)):
        hmat = "Mat_QuarantineYellow" if (i % 2 == 0) else "Mat_RubberDark"
        lid_objs.append(make_bevel_box(f"HazardFront_{i}", (0.102, 0.018, 0.052), (hx, -0.308, 0.472), mat=hmat, bevel=0.003))
        lid_objs.append(make_bevel_box(f"HazardBack_{i}", (0.102, 0.018, 0.052), (hx, 0.304, 0.472), mat=hmat, bevel=0.003))
    # Top corner brackets moving with ChestLid
    for sx in (-0.542, 0.542):
        for sy in (-0.285, 0.285):
            lid_objs.append(make_bevel_box(f"CornerTop_{sx:.2f}_{sy:.2f}", (0.062, 0.062, 0.088), (sx, sy, 0.474), mat="Mat_Trim_Zinc", bevel=0.006))
    chest_lid = _join_group_with_pivot(lid_objs, "ChestLid", pivot_world=hinge_pivot)

    # ------------------------------------------------------------------
    # 3. ChestPadlock (separate child so Unity hides it cleanly on unlock)
    # ------------------------------------------------------------------
    padlock_objs = [
        _make_shackle_arch("PadlockShackle", 0.032, -0.338, 0.320, 0.354, 0.032, 0.011, "Mat_Trim_Zinc", segs_arc=12, segs_ring=8),
        make_bevel_box("PadlockBody", (0.122, 0.052, 0.118), (0.0, -0.338, 0.276), mat="Mat_QuarantineYellow", bevel=0.012),
        make_bevel_box("PadlockBumper", (0.128, 0.058, 0.024), (0.0, -0.338, 0.228), mat="Mat_RubberDark", bevel=0.006),
        make_bevel_box("PadlockKeyPlate", (0.044, 0.010, 0.054), (0.0, -0.364, 0.270), mat="Mat_Trim_Zinc", bevel=0.003),
        make_bevel_box("PadlockKeyhole", (0.018, 0.012, 0.036), (0.0, -0.366, 0.268), mat="Mat_RubberDark", bevel=0.002),
    ]
    chest_padlock = _join_group_with_pivot(padlock_objs, "ChestPadlock", pivot_world=(0.0, 0.0, 0.0))

    _export_hierarchy([chest_base, chest_lid, chest_padlock], os.path.join(out_dir, "Prop_Raider_OutpostChest.fbx"))


def build_raider_burn_barrel(out_dir):
    env.clear_scene()
    # Clean double-walled hollow 200L steel drum shell (Ø ~0.58 m, wall 17 mm) with crisp vent cutouts!
    segments = 20
    outer_r = 0.285
    inner_r = 0.268
    z_rings = [0.015, 0.09, 0.19, 0.65, 0.77, 0.865]
    n_rows = len(z_rings) - 1

    def is_vent(r_idx, i):
        return (r_idx == 1 and i in (0, 5, 10, 15)) or (r_idx == 3 and i in (2, 6, 10, 14, 18))

    bm = bmesh.new()
    o_rings = []
    i_rings = []
    for z in z_rings:
        oring = []
        iring = []
        for i in range(segments):
            ang = (2.0 * math.pi * i) / segments
            ca, sa = math.cos(ang), math.sin(ang)
            oring.append(bm.verts.new((outer_r * ca, outer_r * sa, z)))
            iring.append(bm.verts.new((inner_r * ca, inner_r * sa, z)))
        o_rings.append(oring)
        i_rings.append(iring)

    for r_idx in range(n_rows):
        for i in range(segments):
            if is_vent(r_idx, i):
                continue
            j = (i + 1) % segments
            # Outer face (CCW outward) & inner face (CCW inward)
            bm.faces.new((o_rings[r_idx][i], o_rings[r_idx][j], o_rings[r_idx + 1][j], o_rings[r_idx + 1][i]))
            bm.faces.new((i_rings[r_idx][j], i_rings[r_idx][i], i_rings[r_idx + 1][i], i_rings[r_idx + 1][j]))
            # Cap only boundary edges adjacent to vent openings or drum top/bottom
            if r_idx == 0 or is_vent(r_idx - 1, i):
                bm.faces.new((i_rings[r_idx][i], i_rings[r_idx][j], o_rings[r_idx][j], o_rings[r_idx][i]))
            if r_idx == n_rows - 1 or is_vent(r_idx + 1, i):
                bm.faces.new((o_rings[r_idx + 1][i], o_rings[r_idx + 1][j], i_rings[r_idx + 1][j], i_rings[r_idx + 1][i]))
            if is_vent(r_idx, (i - 1) % segments):
                bm.faces.new((i_rings[r_idx][i], o_rings[r_idx][i], o_rings[r_idx + 1][i], i_rings[r_idx + 1][i]))
            if is_vent(r_idx, j):
                bm.faces.new((o_rings[r_idx][j], i_rings[r_idx][j], i_rings[r_idx + 1][j], o_rings[r_idx + 1][j]))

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


BANNER_TEAR_OFFSETS = [
    0.04, 0.14, 0.24, 0.17, 0.10, 0.22, 0.34, 0.18,
    0.02, 0.15, 0.28, 0.21, 0.14, 0.22, 0.30, 0.18, 0.06,
]


def _banner_tear_at(u):
    n = len(BANNER_TEAR_OFFSETS) - 1
    f = max(0.0, min(1.0, u)) * n
    i0 = min(int(math.floor(f)), n - 1)
    t = f - i0
    return BANNER_TEAR_OFFSETS[i0] * (1.0 - t) + BANNER_TEAR_OFFSETS[i0 + 1] * t


def _banner_surface(u, v, x_left, x_right, z_top_left, z_top_right, z_bot_base):
    """Shared parametric surface for both cloth and conformal fabric patches (zero gap / zero Z-fighting)."""
    x = x_left + (x_right - x_left) * u
    z_top = z_top_left + (z_top_right - z_top_left) * u
    z_bot = z_bot_base + _banner_tear_at(u)
    z = z_top + (z_bot - z_top) * v
    wave = math.sin(u * math.pi * 1.6 + v * 1.4) * 0.032 * v
    return x, wave, z


def _banner_wave_xz(x, z, x_left, x_right, z_top_left, z_top_right, z_bot_base):
    u = max(0.0, min(1.0, (x - x_left) / max(1e-5, x_right - x_left)))
    z_top = z_top_left + (z_top_right - z_top_left) * u
    z_bot = z_bot_base + _banner_tear_at(u)
    v = max(0.0, min(1.0, (z_top - z) / max(1e-5, z_top - z_bot)))
    return math.sin(u * math.pi * 1.6 + v * 1.4) * 0.032 * v


def _make_tattered_banner_cloth(name, x_left, x_right, z_top_left, z_top_right, z_bot_base, thick=0.024, mat="Mat_Sandbag"):
    """Creates a smooth solid double-sided hanging banner cloth with organic wind wave & torn bottom teeth."""
    cols = 16
    rows = 10
    bm = bmesh.new()
    front = []
    back = []
    for r in range(rows + 1):
        v = r / rows
        f_row = []
        b_row = []
        for c in range(cols + 1):
            u = c / cols
            x, wave, z = _banner_surface(u, v, x_left, x_right, z_top_left, z_top_right, z_bot_base)
            f_row.append(bm.verts.new((x, wave - thick * 0.5, z)))
            b_row.append(bm.verts.new((x, wave + thick * 0.5, z)))
        front.append(f_row)
        back.append(b_row)
    for r in range(rows):
        for c in range(cols):
            bm.faces.new((front[r][c], front[r][c + 1], front[r + 1][c + 1], front[r + 1][c]))
            bm.faces.new((back[r][c + 1], back[r][c], back[r + 1][c], back[r + 1][c + 1]))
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


def _make_conformal_banner_band(
    name, u0, u1, d_top_0, d_top_1, side, layer_offset, thick, cloth_thick,
    x_left, x_right, z_top_left, z_top_right, z_bot_base, mat, cols=16, rows=2,
):
    """Creates a straight crossbar-parallel fabric stripe conformed precisely to BannerCloth's wave surface."""
    bm = bmesh.new()
    inner_grid = []
    outer_grid = []
    y_in = side * (cloth_thick * 0.5 + layer_offset)
    y_out = side * (cloth_thick * 0.5 + layer_offset + thick)
    for r in range(rows + 1):
        d_top = d_top_0 + (d_top_1 - d_top_0) * (r / rows)
        i_row = []
        o_row = []
        for c in range(cols + 1):
            u = u0 + (u1 - u0) * (c / cols)
            x = x_left + (x_right - x_left) * u
            z_top = z_top_left + (z_top_right - z_top_left) * u
            z = z_top - d_top
            wave = _banner_wave_xz(x, z, x_left, x_right, z_top_left, z_top_right, z_bot_base)
            i_row.append(bm.verts.new((x, wave + y_in, z)))
            o_row.append(bm.verts.new((x, wave + y_out, z)))
        inner_grid.append(i_row)
        outer_grid.append(o_row)
    for r in range(rows):
        for c in range(cols):
            if side < 0:
                bm.faces.new((outer_grid[r][c], outer_grid[r][c + 1], outer_grid[r + 1][c + 1], outer_grid[r + 1][c]))
                bm.faces.new((inner_grid[r][c + 1], inner_grid[r][c], inner_grid[r + 1][c], inner_grid[r + 1][c + 1]))
            else:
                bm.faces.new((outer_grid[r][c + 1], outer_grid[r][c], outer_grid[r + 1][c], outer_grid[r + 1][c + 1]))
                bm.faces.new((inner_grid[r][c], inner_grid[r][c + 1], inner_grid[r + 1][c + 1], inner_grid[r + 1][c]))
    for c in range(cols):
        bm.faces.new((inner_grid[0][c], outer_grid[0][c], outer_grid[0][c + 1], inner_grid[0][c + 1]))
        bm.faces.new((inner_grid[rows][c + 1], outer_grid[rows][c + 1], outer_grid[rows][c], inner_grid[rows][c]))
    for r in range(rows):
        bm.faces.new((inner_grid[r][0], inner_grid[r + 1][0], outer_grid[r + 1][0], outer_grid[r][0]))
        bm.faces.new((inner_grid[r + 1][cols], inner_grid[r][cols], outer_grid[r][cols], outer_grid[r + 1][cols]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    env.assign_material(obj, mat)
    env.apply_box_uv(obj, 1.1)
    return obj


def _make_conformal_banner_slash(
    name, cx, cz, length, width, angle_rad, side, layer_offset, thick, cloth_thick,
    x_left, x_right, z_top_left, z_top_right, z_bot_base, mat, segs_len=14,
):
    """Creates a subdivided diagonal cloth appliqué slash hugging the exact wave of BannerCloth."""
    bm = bmesh.new()
    ca, sa = math.cos(angle_rad), math.sin(angle_rad)
    dir_x, dir_z = ca, sa
    perp_x, perp_z = -sa, ca
    y_in = side * (cloth_thick * 0.5 + layer_offset)
    y_out = side * (cloth_thick * 0.5 + layer_offset + thick)

    in_rows = []
    out_rows = []
    for i in range(segs_len + 1):
        s = (i / segs_len - 0.5) * length
        ir = []
        or_ = []
        for t in (-width * 0.5, width * 0.5):
            px = max(x_left + 0.01, min(x_right - 0.01, cx + dir_x * s + perp_x * t))
            pz = cz + dir_z * s + perp_z * t
            wave = _banner_wave_xz(px, pz, x_left, x_right, z_top_left, z_top_right, z_bot_base)
            ir.append(bm.verts.new((px, wave + y_in, pz)))
            or_.append(bm.verts.new((px, wave + y_out, pz)))
        in_rows.append(ir)
        out_rows.append(or_)

    for i in range(segs_len):
        bm.faces.new((out_rows[i][0], out_rows[i][1], out_rows[i + 1][1], out_rows[i + 1][0]))
        bm.faces.new((in_rows[i][1], in_rows[i][0], in_rows[i + 1][0], in_rows[i + 1][1]))
        bm.faces.new((in_rows[i][0], out_rows[i][0], out_rows[i + 1][0], in_rows[i + 1][0]))
        bm.faces.new((out_rows[i][1], in_rows[i][1], in_rows[i + 1][1], out_rows[i + 1][1]))
    bm.faces.new((in_rows[0][0], in_rows[0][1], out_rows[0][1], out_rows[0][0]))
    bm.faces.new((in_rows[-1][1], in_rows[-1][0], out_rows[-1][0], out_rows[-1][1]))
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
    x_l, x_r = -0.34, 0.48
    z_tl, z_tr = 1.94, 1.82
    z_bb = 0.62
    cloth_t = 0.024

    objs = [
        # Stable crossed steel ground base centered around mast & banner CG (Z: 0.0 .. 0.048)
        make_bevel_box("BaseCrossX", (0.76, 0.095, 0.040), (-0.18, 0.0, 0.020), mat="Mat_MetalDark", bevel=0.006),
        make_bevel_box("BaseCrossY", (0.095, 0.56, 0.040), (-0.42, 0.0, 0.020), mat="Mat_MetalDark", bevel=0.006),
        make_bevel_box("BaseFlange", (0.20, 0.20, 0.028), (-0.42, 0.0, 0.046), mat="Mat_Trim_Zinc", bevel=0.006),
        # Main vertical steel mast (height ~2.17 m) + angled crossbar (~1.02 m span)
        env.make_tapered_cylinder("MastPole", 0.036, 0.028, 2.08, 12, (-0.42, 0.0, 1.07), mat="Mat_MetalDark"),
        env.make_cylinder("MastCapCollar", 0.040, 0.06, 12, (-0.42, 0.0, 2.09), mat="Mat_Trim_Zinc"),
        env.make_tapered_cylinder("MastFinial", 0.030, 0.006, 0.08, 10, (-0.42, 0.0, 2.13), mat="Mat_EmissiveRedCross"),
        _make_segment_rod("Crossbar", (-0.50, 0.0, 2.00), (0.52, 0.0, 1.84), 0.024, segments=10, mat="Mat_WoodWeathered"),
        # Rear-offset diagonal brace clears BannerCloth front/back faces cleanly (zero cloth clipping)
        _make_segment_rod("CrossbarBracket", (-0.42, 0.044, 1.62), (0.06, 0.044, 1.912), 0.014, segments=8, mat="Mat_MetalDark"),
        make_bevel_box("CrossbarBracketMastCollar", (0.072, 0.072, 0.045), (-0.42, 0.022, 1.62), mat="Mat_Trim_Zinc", bevel=0.005),
        make_bevel_box("CrossbarBracketTopClamp", (0.055, 0.070, 0.048), (0.06, 0.022, 1.912), mat="Mat_Trim_Zinc", bevel=0.005),
        make_bevel_box("CrossbarClamp", (0.09, 0.075, 0.09), (-0.42, 0.0, 1.98), mat="Mat_Trim_Zinc", bevel=0.006),
        _make_segment_rod("BaseBrace", (-0.42, 0.0, 0.42), (-0.12, 0.0, 0.035), 0.016, segments=8, mat="Mat_Trim_Zinc"),
        # Smooth tattered fabric banner hanging from angled crossbar
        _make_tattered_banner_cloth("BannerCloth", x_l, x_r, z_tl, z_tr, z_bb, thick=cloth_t, mat="Mat_Sandbag"),
    ]
    # Hanging tie wraps cleanly cinching crossbar center down onto BannerCloth top hem
    for u in (0.08, 0.34, 0.62, 0.88):
        tx = x_l + (x_r - x_l) * u
        t_bar = (tx - (-0.50)) / (0.52 - (-0.50))
        z_bar = 2.00 + (1.84 - 2.00) * t_bar
        z_cloth_top = z_tl + (z_tr - z_tl) * u
        z_mid = 0.5 * (z_bar + z_cloth_top)
        tie_h = (z_bar + 0.032) - (z_cloth_top - 0.045)
        objs.append(make_bevel_box(f"ClothTie_{u:.2f}", (0.026, 0.062, tie_h), (tx, 0.0, z_mid), mat="Mat_RubberDark", bevel=0.005))

    # Conformal double-sided Raider cloth stripes (straight, parallel to crossbar, hugging wave!) & red "X" emblem
    for side in (-1.0, 1.0):
        stag = "F" if side < 0 else "B"
        objs.append(_make_conformal_banner_band(
            f"TopWarnYellow_{stag}", 0.005, 0.995, 0.10, 0.21, side, 0.0015, 0.004, cloth_t,
            x_l, x_r, z_tl, z_tr, z_bb, "Mat_QuarantineYellow", cols=16, rows=2,
        ))
        objs.append(_make_conformal_banner_band(
            f"LowerWarnDark_{stag}", 0.005, 0.995, 0.72, 0.80, side, 0.0015, 0.004, cloth_t,
            x_l, x_r, z_tl, z_tr, z_bb, "Mat_RubberDark", cols=16, rows=2,
        ))
        objs.append(_make_conformal_banner_band(
            f"LowerWarnYellow_{stag}", 0.22, 0.78, 0.82, 0.88, side, 0.0015, 0.004, cloth_t,
            x_l, x_r, z_tl, z_tr, z_bb, "Mat_QuarantineYellow", cols=12, rows=2,
        ))
        objs.append(_make_conformal_banner_slash(
            f"EmblemSlashA_{stag}", 0.07, 1.43, 0.50, 0.088, math.radians(-38.0), side, 0.0025, 0.005, cloth_t,
            x_l, x_r, z_tl, z_tr, z_bb, "Mat_EmissiveRedCross", segs_len=14,
        ))
        objs.append(_make_conformal_banner_slash(
            f"EmblemSlashB_{stag}", 0.07, 1.43, 0.50, 0.088, math.radians(38.0), side, 0.0038, 0.005, cloth_t,
            x_l, x_r, z_tl, z_tr, z_bb, "Mat_EmissiveRedCross", segs_len=14,
        ))

    env.join_and_export(objs, os.path.join(out_dir, "Prop_Raider_Banner.fbx"), "Prop_Raider_Banner")


def build_raider_tripwire_can(out_dir):
    env.clear_scene()
    objs = []
    # 2 driven stakes at X = -0.80 m and +0.80 m (height ~0.34 m), angled gently outward under wire tension
    for sx in (-1.0, 1.0):
        bx = sx * 0.80
        lean_top_x = bx + sx * 0.022
        objs.append(_make_segment_rod(f"StakePost_{sx:.0f}", (bx, 0.0, 0.006), (lean_top_x, 0.0, 0.34), 0.027, segments=8, mat="Mat_WoodWeathered", uv_scale=1.5))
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
