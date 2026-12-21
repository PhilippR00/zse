"""
ZSE — Single-Owner Blender 5.0 Builder (v4 Upgraded): Core Gameplay, Extraction, Barricade & Street Lighting Props.
Sole owner of the exact 8 active props under Assets/_Project/Art/Models/Environment/:
  - Prop_LootCrate_Supply.fbx
  - Prop_LootCrate_Med.fbx
  - Prop_LootCrate_Tech.fbx
  - Prop_Exfil_QuietGate.fbx
  - Prop_Exfil_LoudSiren.fbx
  - Prop_JerseyBarrier.fbx
  - Prop_SandbagCluster.fbx
  - Prop_StreetLamp.fbx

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


ASSET_BUILDERS = {
    "Prop_LootCrate_Supply": build_loot_crate_supply,
    "Prop_LootCrate_Med": build_loot_crate_med,
    "Prop_LootCrate_Tech": build_loot_crate_tech,
    "Prop_Exfil_QuietGate": build_exfil_quiet_gate,
    "Prop_Exfil_LoudSiren": build_exfil_loud_siren,
    "Prop_JerseyBarrier": build_jersey_barrier,
    "Prop_SandbagCluster": build_sandbag_cluster,
    "Prop_StreetLamp": build_street_lamp,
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
