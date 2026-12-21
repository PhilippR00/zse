"""
ZSE WorldGen Pipeline v4 — Supplemental Apocalypse Dressing (Blender 5.0)
Generates 4 separate ivy/vine & asphalt-crack weed FBX assets strictly mapped onto a
2x2 atlas UV layout matching T_V4_Apoc_IvyAndWeeds_Atlas:
  - Left column  u in [0.0, 0.5]: Wall ivy & trailing vines
      - Q_BL (u=0.0..0.5, v=0.0..0.5): Dense climbing wall ivy
      - Q_TL (u=0.0..0.5, v=0.5..1.0): Trailing / draping vine shoots
  - Right column u in [0.5, 1.0]: Asphalt & curb crack weeds
      - Q_BR (u=0.5..1.0, v=0.0..0.5): Compact asphalt crack weed tufts
      - Q_TR (u=0.5..1.0, v=0.5..1.0): Tall curb / joint weed cluster

NOTE: Does NOT touch Vegetation v3 assets or shaders.
Material slot on all 4 exports: Mat_Apoc_IvyWeeds_V4 (Alpha-Cutout in Unity).

Run via:
  blender --background --python Tools/Blender/build_apoc_dressing_v4.py -- Assets/_Project/Art/Models/Environment/V4/ApocDressing
"""

import math
import os
import random
import sys
import bpy
import bmesh
from mathutils import Vector, Euler, Matrix

MAT_NAME = "Mat_Apoc_IvyWeeds_V4"

# Atlas UV quadrants (u0, v0, u1, v1) with tiny 0.01 inset to prevent mip bleeding
UV_IVY_DENSE = (0.01, 0.01, 0.49, 0.49)
UV_IVY_TRAIL = (0.01, 0.51, 0.49, 0.99)
UV_WEED_LOW = (0.51, 0.01, 0.99, 0.49)
UV_WEED_TALL = (0.51, 0.51, 0.99, 0.99)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_material(name: str = MAT_NAME):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (0.18, 0.27, 0.14, 1.0)
            bsdf.inputs["Roughness"].default_value = 0.72
    return mat


def make_curved_card(
    name: str,
    width: float,
    height: float,
    uv_rect: tuple,
    segs_x: int = 3,
    segs_y: int = 4,
    arch_depth: float = 0.05,
    droop: float = 0.0,
    wave_amp: float = 0.018,
    wave_phase: float = 0.0,
    pivot_bottom: bool = True,
    loc=(0, 0, 0),
    rot=(0, 0, 0),
    double_sided: bool = False,
):
    """Creates a subdivided curved foliage card facing +Y (normal ~ +Y) with clean quadrant UVs."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    u0, v0, u1, v1 = uv_rect

    verts_grid = []
    for j in range(segs_y + 1):
        tv = j / segs_y
        z = tv * height if pivot_bottom else (tv - 0.5) * height
        row = []
        for i in range(segs_x + 1):
            tu = i / segs_x
            x = (tu - 0.5) * width
            # Gentle convex belly + sine edge curl so card reads organically at grazing angles
            belly = arch_depth * math.sin(tu * math.pi) * (0.35 + 0.65 * math.sin(tv * math.pi))
            curl = wave_amp * math.sin(tv * math.pi * 2.0 + wave_phase + tu * 2.2)
            y = belly + curl + droop * (tv * tv)
            v = bm.verts.new((x, y, z))
            row.append((v, tu, tv))
        verts_grid.append(row)

    for j in range(segs_y):
        for i in range(segs_x):
            v00, u00, w00 = verts_grid[j][i]
            v10, u10, w10 = verts_grid[j][i + 1]
            v11, u11, w11 = verts_grid[j + 1][i + 1]
            v01, u01, w01 = verts_grid[j + 1][i]
            f = bm.faces.new((v00, v10, v11, v01))
            f.smooth = True
            uvs = [
                (u0 + (u1 - u0) * u00, v0 + (v1 - v0) * w00),
                (u0 + (u1 - u0) * u10, v0 + (v1 - v0) * w10),
                (u0 + (u1 - u0) * u11, v0 + (v1 - v0) * w11),
                (u0 + (u1 - u0) * u01, v0 + (v1 - v0) * w01),
            ]
            for loop, uv in zip(f.loops, uvs):
                loop[uv_layer].uv = uv

    if double_sided:
        # Mirror back face offset by 0.002m so single-sided cutout shaders render both directions without Z-fighting
        b_grid = []
        for j in range(segs_y + 1):
            row = []
            for i in range(segs_x + 1):
                fv, tu, tv = verts_grid[j][i]
                bv = bm.verts.new((fv.co.x, fv.co.y - 0.003, fv.co.z))
                row.append((bv, tu, tv))
            b_grid.append(row)
        for j in range(segs_y):
            for i in range(segs_x):
                v00, u00, w00 = b_grid[j][i]
                v10, u10, w10 = b_grid[j][i + 1]
                v11, u11, w11 = b_grid[j + 1][i + 1]
                v01, u01, w01 = b_grid[j + 1][i]
                f = bm.faces.new((v00, v01, v11, v10))
                f.smooth = True
                uvs = [
                    (u0 + (u1 - u0) * u00, v0 + (v1 - v0) * w00),
                    (u0 + (u1 - u0) * u01, v0 + (v1 - v0) * w01),
                    (u0 + (u1 - u0) * u11, v0 + (v1 - v0) * w11),
                    (u0 + (u1 - u0) * u10, v0 + (v1 - v0) * w10),
                ]
                for loop, uv in zip(f.loops, uvs):
                    loop[uv_layer].uv = uv

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    mat = get_or_create_material(MAT_NAME)
    obj.data.materials.append(mat)
    return obj


def export_fbx(objs, filepath: str, mesh_name: str):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    active = bpy.context.view_layer.objects.active
    active.name = mesh_name
    active.data.name = mesh_name + "_Mesh"
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    for poly in active.data.polygons:
        poly.use_smooth = True

    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z',
        axis_up='Y',
        use_mesh_modifiers=True,
        mesh_smooth_type='FACE',
        bake_space_transform=True,
        path_mode='AUTO',
    )
    zs = [v.co.z for v in active.data.vertices]
    tris = sum(max(1, len(p.vertices) - 2) for p in active.data.polygons)
    print(f"[APOC V4 FBX] {mesh_name} -> {filepath} (tris={tris}, minZ={min(zs):.3f}, maxZ={max(zs):.3f}, mats={[m.name for m in active.data.materials]})")


def build_asphalt_weeds(out_dir: str):
    """1. Prop_Apoc_AsphaltWeeds_V4.fbx (~1.2m x 0.35m crossed/arched crack weed tufts)."""
    clear_scene()
    rng = random.Random(4101)
    objs = []
    # Main crack line running along X (-0.58 .. +0.58m), crossed angled sprigs so reads from every azimuth
    specs = [
        (-0.42, 0.01, 0.42, 0.24, 0.14, 0.22, UV_WEED_LOW),
        (-0.14, -0.02, 0.48, 0.34, -0.18, 0.26, UV_WEED_TALL),
        (0.16, 0.02, 0.44, 0.29, 0.28, 0.20, UV_WEED_LOW),
        (0.43, -0.01, 0.38, 0.22, -0.24, 0.18, UV_WEED_LOW),
        # Crossed perpendicular blades for 360-degree volume
        (-0.22, 0.00, 0.36, 0.26, 1.32, 0.28, UV_WEED_LOW),
        (0.06, 0.01, 0.42, 0.32, 1.48, 0.30, UV_WEED_TALL),
        (0.32, -0.02, 0.34, 0.23, -1.28, 0.24, UV_WEED_LOW),
    ]
    for idx, (px, py, w, h, yaw, tilt, uv) in enumerate(specs):
        card = make_curved_card(
            f"WeedCard_{idx}",
            width=w,
            height=h,
            uv_rect=uv,
            segs_x=2,
            segs_y=3,
            arch_depth=0.04,
            droop=0.09 + rng.uniform(0.0, 0.04),
            wave_amp=0.015,
            wave_phase=rng.uniform(0.0, math.pi * 2.0),
            pivot_bottom=True,
            loc=(px, py, 0.0),
            rot=(tilt, rng.uniform(-0.12, 0.12), yaw),
            double_sided=True,
        )
        objs.append(card)
    export_fbx(objs, os.path.join(out_dir, "Prop_Apoc_AsphaltWeeds_V4.fbx"), "Prop_Apoc_AsphaltWeeds_V4")


def build_asphalt_weed_patch(out_dir: str):
    """2. Prop_Apoc_AsphaltWeedPatch_V4.fbx (~2.2m x 0.45m wide curb/joint weed strip)."""
    clear_scene()
    rng = random.Random(4202)
    objs = []
    # Front-to-back staggered joint strip along X (-1.08 .. +1.08m)
    xs = [-0.90, -0.64, -0.36, -0.08, 0.20, 0.48, 0.74, 0.94]
    for idx, px in enumerate(xs):
        uv = UV_WEED_TALL if idx in (1, 3, 5) else UV_WEED_LOW
        h = rng.uniform(0.34, 0.45) if uv == UV_WEED_TALL else rng.uniform(0.19, 0.30)
        w = rng.uniform(0.42, 0.56)
        py = rng.uniform(-0.07, 0.07)
        yaw = rng.uniform(-0.38, 0.38)
        card = make_curved_card(
            f"PatchMain_{idx}",
            width=w,
            height=h,
            uv_rect=uv,
            segs_x=3,
            segs_y=3,
            arch_depth=0.045,
            droop=0.11 + rng.uniform(0.0, 0.05),
            wave_amp=0.018,
            wave_phase=rng.uniform(0.0, math.pi * 2.0),
            pivot_bottom=True,
            loc=(px, py, 0.0),
            rot=(rng.uniform(0.16, 0.36), rng.uniform(-0.14, 0.14), yaw),
            double_sided=True,
        )
        objs.append(card)
    # Crossed low flare tufts along curb edge so profile never vanishes from along-street sightlines
    for idx, px in enumerate([-0.72, -0.24, 0.16, 0.62]):
        card = make_curved_card(
            f"PatchCross_{idx}",
            width=0.40,
            height=rng.uniform(0.22, 0.35),
            uv_rect=UV_WEED_LOW if idx % 2 == 0 else UV_WEED_TALL,
            segs_x=2,
            segs_y=3,
            arch_depth=0.04,
            droop=0.10,
            wave_amp=0.014,
            wave_phase=idx * 1.4,
            pivot_bottom=True,
            loc=(px, rng.uniform(-0.04, 0.06), 0.0),
            rot=(0.24, rng.uniform(-0.12, 0.12), (math.pi * 0.45) if idx % 2 == 0 else (-math.pi * 0.42)),
            double_sided=True,
        )
        objs.append(card)
    export_fbx(objs, os.path.join(out_dir, "Prop_Apoc_AsphaltWeedPatch_V4.fbx"), "Prop_Apoc_AsphaltWeedPatch_V4")


def build_wall_ivy_2m(out_dir: str):
    """3. Prop_Apoc_WallIvy_2m_V4.fbx (~2.0m x 2.8m layered 3D wall ivy, offset 0.02..0.10m proud of Y=0)."""
    clear_scene()
    objs = []
    # Base wall-hugging dense ivy sheets (offset +0.025..0.065m from Y=0 -> zero Z-fighting against facade!)
    layers = [
        # (name, x, y, z, w, h, uv, arch, droop, rot, phase)
        ("IvyBaseL", -0.46, 0.028, 0.00, 1.06, 2.05, UV_IVY_DENSE, 0.036, 0.015, (0.0, 0.03, 0.0), 0.2),
        ("IvyBaseR", 0.48, 0.034, 0.08, 1.04, 1.72, UV_IVY_DENSE, 0.038, 0.020, (0.0, -0.04, 0.0), 1.8),
        ("IvyMidCluster", -0.04, 0.056, 0.85, 1.24, 1.45, UV_IVY_DENSE, 0.044, 0.030, (0.03, 0.02, 0.02), 3.1),
        # Trailing top vines curving outward to ~0.095m for genuine 3D silhouette parallax
        ("IvyTrailL", -0.58, 0.062, 1.55, 0.86, 1.25, UV_IVY_TRAIL, 0.042, 0.055, (0.04, 0.08, 0.05), 0.9),
        ("IvyTrailR", 0.44, 0.058, 1.42, 0.92, 1.32, UV_IVY_TRAIL, 0.040, 0.050, (0.05, -0.06, -0.04), 2.5),
        ("IvyPeelCorner", 0.06, 0.072, 0.22, 0.72, 0.96, UV_IVY_TRAIL, 0.038, 0.040, (-0.04, 0.05, -0.06), 4.2),
    ]
    for name, px, py, pz, w, h, uv, arch, droop, rot, phase in layers:
        card = make_curved_card(
            name,
            width=w,
            height=h,
            uv_rect=uv,
            segs_x=3,
            segs_y=4,
            arch_depth=arch,
            droop=droop,
            wave_amp=0.014,
            wave_phase=phase,
            pivot_bottom=True,
            loc=(px, py, pz),
            rot=rot,
            double_sided=True,
        )
        objs.append(card)
    export_fbx(objs, os.path.join(out_dir, "Prop_Apoc_WallIvy_2m_V4.fbx"), "Prop_Apoc_WallIvy_2m_V4")


def build_wall_ivy_corner(out_dir: str):
    """4. Prop_Apoc_WallIvy_Corner_V4.fbx (~1.4m x 1.4m x 3.2m wrapping an exterior corner at X=0, Y=0)."""
    clear_scene()
    objs = []
    # Corner sits at (0, 0): wall A faces +Y (extends along -X: -1.35..0), wall B faces +X (extends along -Y: -1.35..0)
    # Face A (+Y outward)
    face_a = [
        ("CornerA_Low", -0.58, 0.030, 0.00, 1.24, 2.05, UV_IVY_DENSE, 0.036, 0.020, (0.0, 0.02, 0.0), 0.4),
        ("CornerA_Top", -0.46, 0.052, 1.60, 1.02, 1.60, UV_IVY_TRAIL, 0.042, 0.045, (0.03, -0.04, 0.0), 1.9),
        ("CornerA_Edge", -0.22, 0.068, 0.72, 0.64, 1.45, UV_IVY_DENSE, 0.038, 0.030, (0.02, 0.04, 0.04), 3.3),
    ]
    for name, px, py, pz, w, h, uv, arch, droop, rot, phase in face_a:
        objs.append(make_curved_card(
            name, w, h, uv, segs_x=3, segs_y=4, arch_depth=arch, droop=droop,
            wave_amp=0.015, wave_phase=phase, pivot_bottom=True,
            loc=(px, py, pz), rot=rot, double_sided=True,
        ))
    # Face B (+X outward -> rotate card around Z by -pi/2 so its +Y normal points +X!)
    face_b = [
        ("CornerB_Low", 0.030, -0.58, 0.04, 1.24, 1.95, UV_IVY_DENSE, 0.036, 0.020, (0.0, 0.02, -math.pi * 0.5), 1.1),
        ("CornerB_Top", 0.052, -0.48, 1.52, 1.04, 1.68, UV_IVY_TRAIL, 0.042, 0.048, (0.03, 0.03, -math.pi * 0.5), 2.7),
        ("CornerB_Edge", 0.066, -0.24, 0.90, 0.68, 1.38, UV_IVY_DENSE, 0.036, 0.028, (0.02, -0.03, -math.pi * 0.5 - 0.04), 4.0),
    ]
    for name, px, py, pz, w, h, uv, arch, droop, rot, phase in face_b:
        objs.append(make_curved_card(
            name, w, h, uv, segs_x=3, segs_y=4, arch_depth=arch, droop=droop,
            wave_amp=0.015, wave_phase=phase, pivot_bottom=True,
            loc=(px, py, pz), rot=rot, double_sided=True,
        ))
    # Diagonal bridging tendril sheets wrapping cleanly around the 90-degree corner arris (0, 0)
    for idx, (pz, w, h, uv, rad) in enumerate([
        (0.18, 0.62, 1.48, UV_IVY_DENSE, 0.065),
        (1.40, 0.68, 1.62, UV_IVY_TRAIL, 0.075),
    ]):
        objs.append(make_curved_card(
            f"CornerWrap_{idx}", w, h, uv, segs_x=3, segs_y=4, arch_depth=0.048, droop=0.035,
            wave_amp=0.016, wave_phase=idx * 2.1, pivot_bottom=True,
            loc=(rad, rad, pz), rot=(0.02, 0.0, -math.pi * 0.25), double_sided=True,
        ))
    export_fbx(objs, os.path.join(out_dir, "Prop_Apoc_WallIvy_Corner_V4.fbx"), "Prop_Apoc_WallIvy_Corner_V4")


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else os.path.abspath("Assets/_Project/Art/Models/Environment/V4/ApocDressing")
    os.makedirs(out_dir, exist_ok=True)
    print(f"[APOC V4] Building 4 supplemental apocalypse dressing FBXs -> {out_dir}")
    build_asphalt_weeds(out_dir)
    build_asphalt_weed_patch(out_dir)
    build_wall_ivy_2m(out_dir)
    build_wall_ivy_corner(out_dir)
    print("[APOC V4] Done!")


if __name__ == "__main__":
    main()
