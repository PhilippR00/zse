"""
ZSE Sprint 2 — Blender 5.0 Streetscape Details & Horizon Backdrop Builder
Generates:
  - Env_StreetMarkings.fbx       (Sidewalk strips with beveled granite curbs, zebra crosswalk, dashed lane lines, manholes)
  - Prop_SandbagCluster.fbx      (Layered quarantine sandbags for roadblocks & exfil gates)
  - Prop_GarbageBin_DE.fbx       (Classic German suburban Mülltonne wheelie bin + street bollard)
  - Env_BackdropHouse.fbx        (Clean silhouette distant suburban house beyond the 70x70m quarantine perimeter)
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

sys.path.insert(0, os.path.dirname(__file__))
import build_suburb_environment as env


def build_street_markings(out_dir):
    env.clear_scene()
    objs = []

    # Main street runs along Y (Unity Z) from -33 to +33, centered at X=0, width ~12m (-6..+6).
    # Sidewalks on West (-13.5..-6.2) and East (+6.2..+13.5) with very gentle 0.08m height so NavMesh/CC walk right over!
    # We keep central road completely clear and add flush markings at Z=0.015m.
    for sx in (-1, 1):
        # Sidewalk slab (thin bevelled concrete) along main road
        objs.append(env.make_box(f"Sidewalk_{sx}", (6.8, 64.0, 0.08), (sx * 9.8, 0.0, 0.04), mat="Mat_Concrete", bevel=0.015, uv_scale=0.35))
        # Granite kerb stone edge along road border
        objs.append(env.make_box(f"Kerb_{sx}", (0.28, 64.0, 0.11), (sx * 6.32, 0.0, 0.055), mat="Mat_Concrete", bevel=0.02, uv_scale=0.6))

    # Crosswalk zebra stripes near South-Center (Y=-12.5, right in view from player spawn at Y=-22!)
    for ix in range(-5, 6):
        objs.append(env.make_box(f"ZebraS_{ix}", (0.58, 2.45, 0.022), (ix * 1.05, -12.8, 0.011), mat="Mat_RoadPaint"))

    # Second crosswalk near Pharmacy entrance (Y=+6.0)
    for ix in range(-5, 6):
        objs.append(env.make_box(f"ZebraN_{ix}", (0.58, 2.25, 0.022), (ix * 1.05, 6.2, 0.011), mat="Mat_RoadPaint"))

    # Dashed center lane markings along Lindenstraße (skipping crosswalk zones)
    for y in (-29, -24, -19, -8, -3, 1.5, 11, 16, 21, 26):
        objs.append(env.make_box(f"CenterDash_{y}", (0.18, 2.4, 0.020), (0.0, y, 0.010), mat="Mat_RoadPaint"))

    # Cast-iron German street manhole covers & storm drain grates
    for (mx, my) in [(-1.8, -17.5), (2.2, -1.0), (-2.1, 13.5), (1.4, 22.0)]:
        objs.append(env.make_cylinder("ManholeRing", 0.44, 0.028, 16, (mx, my, 0.014), mat="Mat_MetalDark"))
        objs.append(env.make_cylinder("ManholeLid", 0.36, 0.032, 14, (mx, my, 0.016), mat="Mat_RubberDark"))

    for sy in (-20, -9, 2, 14, 24):
        for sx in (-5.95, 5.95):
            objs.append(env.make_box("StormGrate", (0.42, 0.62, 0.024), (sx, sy, 0.012), mat="Mat_MetalDark"))

    env.join_and_export(objs, os.path.join(out_dir, "Env_StreetMarkings.fbx"), "Env_StreetMarkings")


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


def build_garbage_bin(out_dir):
    env.clear_scene()
    objs = []
    # Classic German wheelie bin (Mülltonne 120L)
    objs.append(env.make_box("BinBody", (0.52, 0.56, 0.92), (0, 0, 0.50), mat="Mat_MetalDark", bevel=0.03))
    objs.append(env.make_box("BinLid", (0.56, 0.60, 0.10), (0, 0, 0.99), (0.04, 0, 0), mat="Mat_RubberDark", bevel=0.02))
    objs.append(env.make_cylinder("BinHandle", 0.022, 0.48, 8, (0, -0.32, 0.96), (0, math.pi * 0.5, 0), "Mat_MetalDark"))
    for sx in (-0.27, 0.27):
        objs.append(env.make_cylinder("BinWheel", 0.11, 0.06, 12, (sx, -0.22, 0.11), (0, math.pi * 0.5, 0), "Mat_RubberDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Prop_GarbageBin_DE.fbx"), "Prop_GarbageBin_DE")


def build_backdrop_house(out_dir):
    env.clear_scene()
    objs = []
    w, d, h = 11.0, 9.0, 6.4
    objs.append(env.make_box("Body", (w, d, h), (0, 0, h * 0.5), mat="Mat_Plaster", uv_scale=0.3))
    objs.append(env.make_gable_prism("Roof", w + 0.6, d + 0.6, 3.2, (0, 0, h), ridge_along_y=False, mat="Mat_RoofSlate", uv_scale=0.35))
    objs.append(env.make_box("Chimney", (0.9, 0.9, 2.0), (2.4, 1.2, h + 3.0), mat="Mat_ClinkerBrick"))
    for ix in (-3.2, 0.0, 3.2):
        for iz in (2.2, 4.7):
            objs.append(env.make_box("Win", (1.3, 0.18, 1.4), (ix, -d * 0.5 - 0.04, iz), mat="Mat_WindowDark"))
            objs.append(env.make_box("WinB", (1.3, 0.18, 1.4), (ix, d * 0.5 + 0.04, iz), mat="Mat_WindowDark"))
    env.join_and_export(objs, os.path.join(out_dir, "Env_BackdropHouse.fbx"), "Env_BackdropHouse")


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else os.path.abspath("Assets/_Project/Art/Models/Environment")
    build_street_markings(out_dir)
    build_sandbag_cluster(out_dir)
    build_garbage_bin(out_dir)
    build_backdrop_house(out_dir)
    print("[ZSE BLENDER] Streetscape details & horizon silhouettes complete!")


if __name__ == "__main__":
    main()
