"""
ZSE — Single-Owner Blender 5.0 Builder: Core Gameplay, Extraction, Barricade & Street Lighting Props.
Sole owner of the 8 active props under Assets/_Project/Art/Models/Environment/:

  Loot Containers (3 — used by Assets/_Project/Prefabs/Interactables/LootCrate_*.prefab):
    - Prop_LootCrate_Supply.fbx   (Wooden provision crate with steel straps & yellow latch)
    - Prop_LootCrate_Med.fbx      (Medical / antidote case with readable pharmacy red cross)
    - Prop_LootCrate_Tech.fbx     (Tactical ammo / electronics Pelican case)

  Extraction Landmarks (2 — used by Assets/_Project/Prefabs/Interactables/ExfilZone_*.prefab):
    - Prop_Exfil_QuietGate.fbx    (Quiet north evacuation gantry & amber signal beacons)
    - Prop_Exfil_LoudSiren.fbx    (Central alarm relay, generator & 6.4m emergency siren mast)

  Quarantine Barricades & Street Lighting (3 — placed by WorldCompilerEditor.cs):
    - Prop_JerseyBarrier.fbx      (2.2m trapezoidal concrete New Jersey barrier with hazard stripe)
    - Prop_SandbagCluster.fbx     (3-row sculpted quarantine sandbag barricade)
    - Prop_StreetLamp.fbx         (German suburban swan-neck street lamp)

Run via:
  blender --background --python Tools/Blender/build_gameplay_props.py -- Assets/_Project/Art/Models/Environment
  blender --background --python Tools/Blender/build_gameplay_props.py -- --only Prop_JerseyBarrier Prop_SandbagCluster
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

sys.path.insert(0, os.path.dirname(__file__))
import blender_common as env


# ---------------------------------------------------------------------------
# 1. LOOT CONTAINERS (3 Distinct Silhouettes)
# ---------------------------------------------------------------------------

def build_loot_crate_supply(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_box("CrateBody", (0.96, 0.66, 0.56), (0, 0, 0.28), mat="Mat_WoodWeathered", bevel=0.02, uv_scale=0.9))
    objs.append(env.make_box("CrateLid", (1.02, 0.72, 0.12), (0, 0, 0.60), mat="Mat_WoodWeathered", bevel=0.02, uv_scale=0.9))
    for sx in (-0.42, 0.42):
        objs.append(env.make_box("Strap", (0.08, 0.75, 0.68), (sx, 0, 0.34), mat="Mat_MetalDark"))
    objs.append(env.make_box("Latch", (0.16, 0.08, 0.14), (0, -0.37, 0.54), mat="Mat_QuarantineYellow"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_LootCrate_Supply.fbx"), "Prop_LootCrate_Supply")


def build_loot_crate_med(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_box("MedBody", (0.86, 0.58, 0.54), (0, 0, 0.27), mat="Mat_Plaster", bevel=0.04, uv_scale=0.9))
    objs.append(env.make_box("MedLid", (0.90, 0.62, 0.12), (0, 0, 0.58), mat="Mat_Plaster", bevel=0.03, uv_scale=0.9))
    # Red cross on top & both long sides
    objs.append(env.make_box("CrossTopV", (0.12, 0.36, 0.03), (0, 0, 0.65), mat="Mat_EmissiveRedCross"))
    objs.append(env.make_box("CrossTopH", (0.36, 0.12, 0.03), (0, 0, 0.65), mat="Mat_EmissiveRedCross"))
    for sy in (-0.30, 0.30):
        objs.append(env.make_box("CrossSideV", (0.10, 0.03, 0.30), (0, sy, 0.30), mat="Mat_EmissiveRedCross"))
        objs.append(env.make_box("CrossSideH", (0.30, 0.03, 0.10), (0, sy, 0.30), mat="Mat_EmissiveRedCross"))
    objs.append(env.make_box("Handle", (0.28, 0.08, 0.08), (0, 0, 0.69), mat="Mat_MetalDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_LootCrate_Med.fbx"), "Prop_LootCrate_Med")


def build_loot_crate_tech(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_box("CaseBody", (0.94, 0.62, 0.46), (0, 0, 0.23), mat="Mat_MetalDark", bevel=0.04, uv_scale=0.9))
    objs.append(env.make_box("CaseLid", (0.96, 0.64, 0.14), (0, 0, 0.51), mat="Mat_MetalDark", bevel=0.04, uv_scale=0.9))
    for sx in (-0.30, 0.0, 0.30):
        objs.append(env.make_box("Rib", (0.08, 0.66, 0.58), (sx, 0, 0.30), mat="Mat_MetalDark"))
    for sx in (-0.28, 0.28):
        objs.append(env.make_box("YellowClasp", (0.10, 0.06, 0.16), (sx, -0.33, 0.45), mat="Mat_QuarantineYellow"))
    objs.append(env.make_box("StripeTop", (0.86, 0.14, 0.03), (0, 0, 0.59), mat="Mat_QuarantineYellow"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_LootCrate_Tech.fbx"), "Prop_LootCrate_Tech")


# ---------------------------------------------------------------------------
# 2. EXTRACTION LANDMARKS (Quiet Edge Gate & Loud Siren Mast)
# ---------------------------------------------------------------------------

def build_exfil_quiet_gate(out_dir):
    env.clear_scene()
    objs = []
    # Low beveled concrete evac pad (keep thin <= 0.06m so walking on it is completely flat)
    objs.append(env.make_box("EvacPad", (5.4, 5.4, 0.06), (0, 0, 0.03), mat="Mat_Concrete", bevel=0.01))
    for sx in (-2.55, 2.55):
        objs.append(env.make_box("PadStripeX", (0.18, 5.2, 0.07), (sx, 0, 0.035), mat="Mat_QuarantineYellow"))
    for sy in (-2.55, 2.55):
        objs.append(env.make_box("PadStripeY", (5.2, 0.18, 0.07), (0, sy, 0.035), mat="Mat_QuarantineYellow"))

    # Twin steel gantry pillars on north side (+Y) framing the escape gate
    for sx in (-2.5, 2.5):
        objs.append(env.make_box("PillarBase", (0.72, 0.72, 0.65), (sx, 2.6, 0.325), mat="Mat_Concrete", bevel=0.03))
        objs.append(env.make_box("PillarSteel", (0.28, 0.28, 4.0), (sx, 2.6, 2.3), mat="Mat_MetalDark"))
        objs.append(env.make_box("AmberLamp", (0.34, 0.34, 0.38), (sx, 2.6, 4.45), mat="Mat_AmberEmissive", bevel=0.04))
    # Overhead gantry beam + quarantine sign
    objs.append(env.make_box("GantryBeam", (5.5, 0.32, 0.36), (0, 2.6, 4.10), mat="Mat_MetalDark"))
    qsign = env.make_box("ExfilSign", (3.2, 0.12, 1.35), (0, 2.40, 3.65), mat="Mat_SignQuarantine")
    env.apply_planar_uv_face_fit(qsign)
    objs.append(qsign)
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Exfil_QuietGate.fbx"), "Prop_Exfil_QuietGate")


def build_exfil_loud_siren(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_box("LoudPad", (4.6, 4.6, 0.06), (0, 0, 0.03), mat="Mat_Concrete", bevel=0.01))
    for sx in (-2.2, 2.2):
        objs.append(env.make_box("RedStripeX", (0.18, 4.4, 0.07), (sx, 0, 0.035), mat="Mat_EmissiveRedCross"))
    # Generator box offset to side (+X) so player can stand right in center!
    objs.append(env.make_box("GenBase", (1.25, 0.95, 0.92), (1.75, 0.0, 0.46), mat="Mat_MetalDark", bevel=0.03))
    objs.append(env.make_box("GenStripe", (1.28, 0.98, 0.16), (1.75, 0.0, 0.74), mat="Mat_QuarantineYellow"))
    # Tall Siren Mast (6.4m)
    objs.append(env.make_tapered_cylinder("MastPole", 0.14, 0.075, 6.0, 10, (1.75, 0.0, 3.45), mat="Mat_MetalDark"))
    # 4 angled emergency siren megaphone horns
    for i in range(4):
        ang = i * (math.pi * 0.5)
        hx = 1.75 + math.cos(ang) * 0.34
        hy = math.sin(ang) * 0.34
        objs.append(env.make_tapered_cylinder(
            f"SirenHorn_{i}", 0.06, 0.22, 0.52, 10,
            (hx, hy, 5.75),
            (-math.sin(ang) * 1.35, math.cos(ang) * 1.35, 0),
            "Mat_Concrete",
        ))
    # Top glowing red alarm strobe beacon cage
    objs.append(env.make_cylinder("AlarmBeacon", 0.24, 0.42, 12, (1.75, 0.0, 6.52), mat="Mat_EmissiveRedCross"))
    objs.append(env.make_cylinder("AlarmCap", 0.28, 0.08, 12, (1.75, 0.0, 6.76), mat="Mat_MetalDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_Exfil_LoudSiren.fbx"), "Prop_Exfil_LoudSiren")


# ---------------------------------------------------------------------------
# 3. QUARANTINE BARRICADES & STREET LIGHTING
# ---------------------------------------------------------------------------

def build_jersey_barrier(out_dir):
    env.clear_scene()
    objs = []
    # Trapezoidal New Jersey profile extruded along X (length 2.2m)
    bm = bmesh.new()
    hx = 1.10
    profile = [
        (-0.34, 0.0), (0.34, 0.0),
        (0.34, 0.16), (0.19, 0.36),
        (0.13, 0.94), (-0.13, 0.94),
        (-0.19, 0.36), (-0.34, 0.16),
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
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.025, segments=2, affect='EDGES', clamp_overlap=True)
    mesh = bpy.data.meshes.new("JerseyBody")
    bm.to_mesh(mesh)
    bm.free()
    body = bpy.data.objects.new("JerseyBody", mesh)
    bpy.context.collection.objects.link(body)
    env.assign_material(body, "Mat_Concrete")
    env.apply_box_uv(body, 0.6)
    objs.append(body)

    # Quarantine amber hazard stripe cap
    objs.append(env.make_box("HazardBand", (2.14, 0.28, 0.16), (0, 0, 0.84), mat="Mat_QuarantineYellow", bevel=0.01))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_JerseyBarrier.fbx"), "Prop_JerseyBarrier")


def build_sandbag_cluster(out_dir):
    env.clear_scene()
    objs = []
    # 3 staggered rows of sculpted pillow sandbags (width ~2.1m, height ~0.78m)
    rows = [
        (0.12, [-0.72, 0.0, 0.72]),
        (0.35, [-0.52, 0.22, 0.84]),
        (0.57, [-0.26, 0.46]),
    ]
    idx = 0
    for z_h, xs in rows:
        for bx in xs:
            idx += 1
            bm = bmesh.new()
            bmesh.ops.create_cube(bm, size=1.0)
            bmesh.ops.scale(bm, vec=Vector((0.68, 0.36, 0.22)), verts=bm.verts)
            bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.07, segments=2, affect='EDGES', clamp_overlap=True)
            mesh = bpy.data.meshes.new(f"Bag_{idx}")
            bm.to_mesh(mesh)
            bm.free()
            obj = bpy.data.objects.new(f"Bag_{idx}", mesh)
            bpy.context.collection.objects.link(obj)
            obj.location = Vector((bx, (idx % 2) * 0.06 - 0.03, z_h))
            obj.rotation_euler = Euler((0, 0, ((idx * 37) % 11 - 5) * 0.03), 'XYZ')
            env.assign_material(obj, "Mat_Sandbag")
            env.apply_box_uv(obj, 1.4)
            objs.append(obj)

    env.join_and_export(objs, os.path.join(out_dir, "Prop_SandbagCluster.fbx"), "Prop_SandbagCluster")


def build_street_lamp(out_dir):
    env.clear_scene()
    objs = []
    objs.append(env.make_tapered_cylinder("PoleBase", 0.18, 0.13, 0.75, 10, (0, 0, 0.375), mat="Mat_Concrete"))
    objs.append(env.make_tapered_cylinder("PoleShaft", 0.095, 0.062, 4.95, 10, (0, 0, 0.75 + 2.475), mat="Mat_MetalDark"))
    # Angled swan-neck arm extending along +X
    objs.append(env.make_tapered_cylinder("ArmLower", 0.058, 0.048, 0.95, 10, (0.34, 0, 5.88), (0, 0.85, 0), mat="Mat_MetalDark"))
    objs.append(env.make_tapered_cylinder("ArmUpper", 0.048, 0.042, 0.90, 10, (1.06, 0, 6.18), (0, 1.48, 0), mat="Mat_MetalDark"))
    # Lamp hood & emissive glass diffuser
    objs.append(env.make_box("LampHood", (0.72, 0.34, 0.16), (1.58, 0, 6.24), (0, 0.08, 0), mat="Mat_MetalDark", bevel=0.03))
    objs.append(env.make_box("LampBulb", (0.58, 0.24, 0.10), (1.58, 0, 6.14), (0, 0.08, 0), mat="Mat_LampEmissive", bevel=0.02))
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
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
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
            raise ValueError(f"Unknown gameplay prop '{key}'. Available: {list(ASSET_BUILDERS.keys())}")
        ASSET_BUILDERS[key](out_dir)

    print(f"[ZSE BLENDER] Gameplay, barricade & street lighting props ({len(targets)} FBX assets) generated in {out_dir}")


if __name__ == "__main__":
    main()
