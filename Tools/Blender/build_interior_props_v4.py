"""
ZSE Map-Pipeline v4 — Single-Owner Blender 5.0 Interior Furniture & Apocalypse Clutter Builder
Replaces legacy build_interior_props_v3.py (deleted in same step).

Exports 22 props to Assets/_Project/Art/Models/Architecture/InteriorProps/:
  A) 11 Map02-compatible upgraded furniture props (compact depth <= 0.72m for Audit Check E/G/I!):
     1. Prop_FilingCabinet_V3   (top drawer slightly ajar with folders, label frames, lock)
     2. Prop_Workbench_V3       (butcher-block top, pegboard, tool rail, vise, parts bin)
     3. Prop_SofaTable_V3       (tapered wood feet, rolled arms, cushions, throw pillow)
     4. Prop_Bed_V3             (headboard at +Y, mattress, pillow, tousled blanket)
     5. Prop_DoubleBed_V3       (headboard at +Y, twin pillows, layered duvet)
     6. Prop_KitchenCounter_V3  (shaker doors, recessed sink + arched faucet, 4-burner stove)
     7. Prop_PalletStack_V3     (2 authentic Euro-pallets + shifted supply cartons)
     8. Prop_LockerUnit_V3      (sloped hood, louver vents, 1 door swung ajar!)
     9. Prop_CardboardBoxes_V3  (4 varied cartons, 1 open with folded flaps)
    10. Prop_SchoolDeskRow_V3   (beech desk w/ pencil groove & wire shelf, 2 curved chairs)
    11. Prop_SchoolChalkboard_V3(BUGFIX: Mat_Furn_Chalkboard slate green, NOT Mat_Hedge!)

  B) 6 NEW v4 Room Furniture Props (Mat_Props_Int_V4 + 2K Cycles Atlas!):
    12. Prop_DiningTableSet_V4  (oak dining table + 2 skewed chairs + mug/plate)
    13. Prop_Wardrobe_V4        (cornice, panel doors, 1 door ajar showing shelf & rail)
    14. Prop_PharmacyCounter_V4 (teal medical front, glass vitrine, POS cash register)
    15. Prop_ExamTable_V4       (teal vinyl table, paper roll, rolling instrument trolley)
    16. Prop_TippedShelf_V4     (skewed/damaged metal rack with tumbling & fallen boxes)
    17. Prop_BathroomVanity_V4  (ceramic sink, faucet, cabinet, framed mirror)

  C) 5 NEW v4 Non-Colliding Apocalypse Detail-Clutter Props (0 NavMesh block!):
    18. Prop_Clutter_Papers_V4      (flat scattered sheets, folder, magazine < 0.04m tall)
    19. Prop_Clutter_BottlesCans_V4 (tin cans, glass bottles, cardboard scraps)
    20. Prop_Clutter_DebrisGlass_V4 (flat window glass shards & plaster chunks < 0.06m tall)
    21. Prop_CeilingLamp_V4         (hanging fluorescent fixture — PIVOT AT TOP Z == 0.0!)
    22. Prop_WallPosterBoard_V4     (wall cork pinboard w/ quarantine flyers, back at +Y == 0!)

Coordinate Contract:
  - Back side at Blender +Y -> front faces Blender -Y -> Unity +Z.
  - Floor props: Pivot (0, 0, 0) at floor center (min Z == 0.0).
  - Ceiling lamp: Pivot (0, 0, 0) at TOP ceiling mount (max Z == 0.0).
  - Blender 5.0: ALWAYS pass explicit profile=0.5 to bmesh.ops.bevel(...)!

Run via:
  blender --background --python Tools/Blender/build_interior_props_v4.py -- --all --lookdev
"""

import argparse
import math
import os
import random
import sys
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import prop_v4_baker as baker

DEFAULT_OUT = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Architecture", "InteriorProps")
MAT_ATLAS = "Mat_Props_Int_V4"


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_mat(name: str):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name=name)
        m.use_nodes = True
    return m


def assign_mat(obj, name: str):
    m = get_mat(name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(m)
    else:
        obj.data.materials[0] = m


def apply_box_uv(obj, scale=0.6):
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv = bm.loops.layers.uv.verify()
    for face in bm.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                loop[uv].uv = (co.x * scale, co.y * scale)
            elif ax >= ay and ax >= az:
                loop[uv].uv = (co.y * scale, co.z * scale)
            else:
                loop[uv].uv = (co.x * scale, co.z * scale)
    bm.to_mesh(mesh)
    bm.free()


def _finalize_uv(obj, mat, tile=None, uv_scale=0.6):
    assign_mat(obj, mat)
    if tile is not None and mat == MAT_ATLAS:
        baker.apply_box_atlas_uv(obj, baker.INT_TILES, tile)
    else:
        apply_box_uv(obj, uv_scale)


def _set_smooth(obj, smooth=False):
    for p in obj.data.polygons:
        p.use_smooth = smooth


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Furn_MutedWood", bevel=0.008, segs=2, uv_scale=0.55, tile=None, smooth=False):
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
    _finalize_uv(obj, mat, tile=tile, uv_scale=uv_scale)
    _set_smooth(obj, smooth)
    return obj


def make_cyl(name, r1, depth, segs=14, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Furn_SteelGrey", r2=None, tile=None, smooth=True):
    if r2 is None:
        r2 = r1
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    _finalize_uv(obj, mat, tile=tile, uv_scale=0.8)
    for p in obj.data.polygons:
        p.use_smooth = smooth and (abs(p.normal.z) < 0.72)
    return obj


def make_tube_path(name, points, radius=0.015, segs=8, mat="Mat_Trim_Zinc", tile=None):
    pts = [Vector(p) for p in points]
    bm = bmesh.new()
    rings = []
    prev_n = None
    for i, p in enumerate(pts):
        if i == 0:
            t = (pts[1] - pts[0]).normalized()
        elif i == len(pts) - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t = ((pts[i + 1] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized())
            t = t.normalized() if t.length > 1e-5 else (pts[i + 1] - pts[i]).normalized()
        if prev_n is None:
            ref = Vector((0, 0, 1)) if abs(t.z) < 0.85 else Vector((1, 0, 0))
            n_vec = t.cross(ref).normalized()
        else:
            n_vec = prev_n - t * prev_n.dot(t)
            n_vec = n_vec.normalized() if n_vec.length > 1e-5 else t.cross(Vector((1, 0, 0))).normalized()
        b_vec = t.cross(n_vec).normalized()
        prev_n = n_vec
        ring = [bm.verts.new(p + (n_vec * math.cos(2 * math.pi * s / segs) + b_vec * math.sin(2 * math.pi * s / segs)) * radius) for s in range(segs)]
        rings.append(ring)
    for i in range(len(pts) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    _finalize_uv(obj, mat, tile=tile, uv_scale=1.2)
    _set_smooth(obj, True)
    return obj


def _export_prop(objs, out_dir, name, pivot_mode="ground"):
    """pivot_mode: 'ground' (min Z==0), 'top' (max Z==0 for ceiling lamp), 'wall_back' (min Z==0, max Y==0)."""
    objs = [o for o in objs if o is not None]
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    active = bpy.context.view_layer.objects.active
    active.name = name
    active.data.name = name + "_Mesh"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    if active.data.vertices:
        if pivot_mode == "top":
            max_z = max(v.co.z for v in active.data.vertices)
            for v in active.data.vertices:
                v.co.z -= max_z
        else:
            min_z = min(v.co.z for v in active.data.vertices)
            for v in active.data.vertices:
                v.co.z -= min_z
        if pivot_mode == "wall_back":
            max_y = max(v.co.y for v in active.data.vertices)
            for v in active.data.vertices:
                v.co.y -= max_y
        active.data.update()

    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")

    os.makedirs(out_dir, exist_ok=True)
    filepath = os.path.join(out_dir, f"{name}.fbx")
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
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
    dims = active.dimensions
    tris = sum(max(0, len(p.vertices) - 2) for p in active.data.polygons)
    print(f"[V4 FURN] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | tris={tris} | mats={len(active.data.materials)}")


# ---------------------------------------------------------------------------
# A) 11 MAP02-COMPATIBLE UPGRADED INTERIOR FURNITURE PROPS
# ---------------------------------------------------------------------------

def build_filing_cabinet(out_dir):
    clear_scene()
    objs = [
        make_box("Plinth", (0.86, 0.44, 0.06), (0, 0.02, 0.03), mat="Mat_MetalDark", bevel=0.005),
        make_box("CabBody", (0.90, 0.48, 1.29), (0, 0.01, 0.705), mat="Mat_Furn_SteelGrey", bevel=0.012),
        make_box("TopCap", (0.92, 0.50, 0.03), (0, 0.0, 1.355), mat="Mat_Furn_SteelGrey", bevel=0.006),
        make_cyl("KeyLock", 0.016, 0.02, 10, (0.37, -0.24, 1.28), (math.pi * 0.5, 0, 0), "Mat_Trim_Zinc"),
    ]
    for i in range(4):
        dz = 0.22 + i * 0.295
        pull = -0.10 if i == 3 else 0.0  # Top drawer ajar!
        objs.append(make_box(f"Drawer_{i}", (0.82, 0.035, 0.255), (0, -0.238 + pull, dz), mat="Mat_Furn_SteelGrey", bevel=0.008))
        objs.append(make_box(f"Handle_{i}", (0.18, 0.036, 0.024), (0, -0.270 + pull, dz + 0.03), mat="Mat_Trim_Zinc", bevel=0.005))
        objs.append(make_box(f"LabelFrame_{i}", (0.14, 0.018, 0.055), (0, -0.256 + pull, dz + 0.085), mat="Mat_MetalDark", bevel=0.003))
        objs.append(make_box(f"LabelCard_{i}", (0.11, 0.012, 0.038), (0, -0.262 + pull, dz + 0.085), mat="Mat_Trim_WhitePVC", bevel=0.0))
        if i == 3:
            # Side walls & folders peeking inside ajar top drawer
            objs.append(make_box("DrawerBox", (0.78, 0.12, 0.18), (0, -0.20 + pull * 0.5, dz - 0.02), mat="Mat_MetalDark", bevel=0.004))
            for fx in (-0.20, -0.05, 0.14):
                objs.append(make_box(f"Folder_{fx:.2f}", (0.04, 0.10, 0.20), (fx, -0.24, dz + 0.02), (0.08, 0.05, 0), mat="Mat_Furn_Cardboard", bevel=0.003))
    _export_prop(objs, out_dir, "Prop_FilingCabinet_V3")


def build_workbench(out_dir):
    clear_scene()
    objs = [
        make_box("TopSlab", (1.65, 0.66, 0.065), (0, 0, 0.86), mat="Mat_Furn_MutedWood", bevel=0.012),
        make_box("TopLipB", (1.65, 0.04, 0.06), (0, 0.31, 0.915), mat="Mat_Furn_MutedWood", bevel=0.006),
        make_box("LowerShelf", (1.52, 0.54, 0.036), (0, 0.01, 0.22), mat="Mat_Furn_MutedWood", bevel=0.006),
        make_box("Backboard", (1.62, 0.035, 0.44), (0, 0.31, 1.12), mat="Mat_Furn_SteelGrey", bevel=0.008),
        make_box("ToolRail", (1.42, 0.035, 0.035), (0, 0.28, 1.24), mat="Mat_MetalDark", bevel=0.004),
        # Drawer beneath benchtop
        make_box("BenchDrawer", (0.58, 0.52, 0.14), (0.42, -0.02, 0.76), mat="Mat_Furn_SteelGrey", bevel=0.006),
        make_box("DrawerPull", (0.14, 0.035, 0.025), (0.42, -0.295, 0.76), mat="Mat_Trim_Zinc", bevel=0.004),
        # Cast-iron bench vise on front-left corner
        make_box("ViseBase", (0.18, 0.22, 0.05), (-0.60, -0.22, 0.915), mat="Mat_MetalDark", bevel=0.006),
        make_box("ViseJawB", (0.15, 0.07, 0.11), (-0.60, -0.17, 0.97), mat="Mat_MetalDark", bevel=0.008),
        make_box("ViseJawF", (0.15, 0.055, 0.11), (-0.60, -0.29, 0.97), mat="Mat_MetalDark", bevel=0.008),
        make_cyl("ViseHandle", 0.012, 0.22, 8, (-0.60, -0.34, 0.95), (0, math.pi * 0.5, 0.3), "Mat_Trim_Zinc"),
        # Small parts box on lower shelf
        make_box("PartsBox", (0.34, 0.26, 0.18), (-0.42, -0.02, 0.33), (0, 0, 0.14), mat="Mat_Furn_Cardboard", bevel=0.006),
    ]
    for lx in (-0.76, 0.76):
        for ly in (-0.27, 0.27):
            objs.append(make_box(f"Leg_{lx:.2f}_{ly:.2f}", (0.058, 0.058, 0.84), (lx, ly, 0.42), mat="Mat_Furn_SteelGrey", bevel=0.006))
            objs.append(make_box(f"Foot_{lx:.2f}_{ly:.2f}", (0.085, 0.085, 0.02), (lx, ly, 0.01), mat="Mat_MetalDark", bevel=0.004))
        objs.append(make_box(f"Stretcher_{lx:.2f}", (0.045, 0.54, 0.045), (lx, 0, 0.22), mat="Mat_Furn_SteelGrey", bevel=0.004))
    _export_prop(objs, out_dir, "Prop_Workbench_V3")


def build_sofa_table(out_dir):
    clear_scene()
    objs = [
        # Zero coplanar Z-fighting: Base & Back sit strictly BETWEEN the left/right arms (x = -0.70..+0.70)!
        make_box("SofaBase", (1.40, 0.68, 0.20), (0, 0.01, 0.20), mat="Mat_Furn_MutedFabric", bevel=0.032, segs=2, smooth=True),
        make_box("SofaBack", (1.40, 0.19, 0.52), (0, 0.255, 0.56), (-0.08, 0, 0), mat="Mat_Furn_MutedFabric", bevel=0.042, segs=3, smooth=True),
        make_box("ArmL", (0.17, 0.70, 0.44), (-0.785, 0.01, 0.34), mat="Mat_Furn_MutedFabric", bevel=0.04, segs=3, smooth=True),
        make_box("ArmR", (0.17, 0.70, 0.44), (0.785, 0.01, 0.34), mat="Mat_Furn_MutedFabric", bevel=0.04, segs=3, smooth=True),
        make_box("SeatL", (0.68, 0.52, 0.13), (-0.345, -0.05, 0.365), mat="Mat_Furn_MutedFabric", bevel=0.035, segs=3, smooth=True),
        make_box("SeatR", (0.68, 0.52, 0.13), (0.345, -0.05, 0.365), mat="Mat_Furn_MutedFabric", bevel=0.035, segs=3, smooth=True),
        make_box("BackCushL", (0.67, 0.15, 0.38), (-0.345, 0.15, 0.60), (-0.18, 0, 0.02), mat="Mat_Furn_MutedFabric", bevel=0.04, segs=3, smooth=True),
        make_box("BackCushR", (0.67, 0.15, 0.38), (0.345, 0.15, 0.60), (-0.16, 0, -0.02), mat="Mat_Furn_MutedFabric", bevel=0.04, segs=3, smooth=True),
        make_box("ThrowPillow", (0.34, 0.10, 0.30), (-0.52, 0.03, 0.54), (-0.38, 0.25, 0.36), mat="Mat_Trim_WhitePVC", bevel=0.03, segs=2, smooth=True),
    ]
    for lx in (-0.77, 0.77):
        for ly in (-0.28, 0.29):
            objs.append(make_cyl(f"Foot_{lx:.2f}_{ly:.2f}", 0.028, 0.12, 10, (lx, ly, 0.06), mat="Mat_Furn_MutedWood", r2=0.038))
    _export_prop(objs, out_dir, "Prop_SofaTable_V3")


def _build_bed_common(out_dir, name, w):
    clear_scene()
    d = 1.92
    hw, hd = w * 0.5, d * 0.5
    objs = [
        # Frame rails & slats
        make_box("RailL", (0.05, d - 0.12, 0.20), (-hw + 0.025, 0, 0.26), mat="Mat_Furn_MutedWood", bevel=0.008),
        make_box("RailR", (0.05, d - 0.12, 0.20), (hw - 0.025, 0, 0.26), mat="Mat_Furn_MutedWood", bevel=0.008),
        make_box("Headboard", (w + 0.04, 0.075, 0.80), (0, hd - 0.038, 0.42), mat="Mat_Furn_MutedWood", bevel=0.014),
        make_box("HeadCap", (w + 0.08, 0.095, 0.045), (0, hd - 0.038, 0.83), mat="Mat_Furn_MutedWood", bevel=0.008),
        make_box("Footboard", (w + 0.04, 0.065, 0.48), (0, -hd + 0.033, 0.26), mat="Mat_Furn_MutedWood", bevel=0.012),
        # Mattress & tousled woven cloth blanket (NOT metallic steel!)
        make_box("Mattress", (w - 0.08, d - 0.16, 0.19), (0, 0, 0.43), mat="Mat_Furn_MutedFabric", bevel=0.042, segs=3, smooth=True),
        make_box("BlanketMain", (w - 0.03, 1.18, 0.065), (0, -0.28, 0.53), (0.0, 0.0, 0.02), mat=MAT_ATLAS, tile="BLANKET_SLATE", bevel=0.028, segs=2, smooth=True),
        make_box("BlanketFold", (w - 0.02, 0.28, 0.075), (0.02, 0.26, 0.55), (0.06, 0.0, -0.05), mat="Mat_Trim_WhitePVC", bevel=0.028, segs=2, smooth=True),
    ]
    if w > 1.3:
        objs.append(make_box("PillowL", (0.62, 0.36, 0.12), (-0.36, 0.64, 0.57), (0.08, 0, 0.06), mat="Mat_Trim_WhitePVC", bevel=0.038, segs=3, smooth=True))
        objs.append(make_box("PillowR", (0.62, 0.36, 0.12), (0.36, 0.64, 0.57), (0.06, 0, -0.10), mat="Mat_Trim_WhitePVC", bevel=0.038, segs=3, smooth=True))
    else:
        objs.append(make_box("Pillow", (0.64, 0.36, 0.12), (0.0, 0.64, 0.57), (0.08, 0, 0.09), mat="Mat_Trim_WhitePVC", bevel=0.038, segs=3, smooth=True))
    for lx in (-hw + 0.04, hw - 0.04):
        for ly in (-hd + 0.04, hd - 0.04):
            objs.append(make_box(f"Leg_{lx:.2f}_{ly:.2f}", (0.065, 0.065, 0.18), (lx, ly, 0.09), mat="Mat_Furn_MutedWood", bevel=0.006))
    _export_prop(objs, out_dir, name)


def build_kitchen_counter(out_dir):
    clear_scene()
    objs = [
        # Recessed toe-kick + main carcass + beveled stone worktop + backsplash
        make_box("ToeKick", (1.76, 0.50, 0.10), (0, 0.04, 0.05), mat="Mat_MetalDark", bevel=0.004),
        make_box("BaseCab", (1.80, 0.56, 0.75), (0, 0.02, 0.475), mat="Mat_Furn_MutedWood", bevel=0.008),
        make_box("CounterTop", (1.84, 0.62, 0.05), (0, 0.0, 0.875), mat="Mat_Interior_FloorConcrete", bevel=0.008),
        make_box("Backsplash", (1.84, 0.035, 0.11), (0, 0.292, 0.945), mat="Mat_Interior_FloorConcrete", bevel=0.006),
        # Stainless recessed sink rim + basin + arched gooseneck faucet!
        make_box("SinkRim", (0.56, 0.42, 0.018), (0.40, 0.0, 0.905), mat="Mat_Trim_Zinc", bevel=0.005),
        make_box("SinkDrain", (0.06, 0.06, 0.022), (0.40, 0.0, 0.908), mat="Mat_MetalDark", bevel=0.004),
        make_tube_path("FaucetNeck", [
            (0.40, 0.22, 0.90), (0.40, 0.22, 1.07), (0.40, 0.19, 1.13),
            (0.40, 0.13, 1.15), (0.40, 0.08, 1.11), (0.40, 0.07, 1.06),
        ], radius=0.014, segs=10, mat="Mat_Trim_Zinc"),
        make_cyl("FaucetBase", 0.032, 0.04, 12, (0.40, 0.22, 0.92), mat="Mat_Trim_Zinc"),
        make_box("FaucetLever", (0.09, 0.022, 0.02), (0.45, 0.22, 0.97), mat="Mat_Trim_Zinc", bevel=0.004),
        # 4-burner glass-ceramic stovetop on left!
        make_box("StoveTop", (0.58, 0.48, 0.016), (-0.46, 0.0, 0.906), mat="Mat_MetalDark", bevel=0.004),
    ]
    for bx in (-0.60, -0.32):
        for by in (-0.11, 0.11):
            objs.append(make_cyl(f"Burner_{bx:.2f}_{by:.2f}", 0.075, 0.012, 14, (bx, by, 0.916), mat="Mat_Furn_SteelGrey"))
    # Shaker-framed cabinet doors & top drawers + bar handles
    for idx, dx in enumerate((-0.58, 0.0, 0.58)):
        objs.append(make_box(f"Drawer_{idx}", (0.54, 0.028, 0.14), (dx, -0.274, 0.76), mat="Mat_Wood_PaintedDoor", bevel=0.005))
        objs.append(make_box(f"DrawerPull_{idx}", (0.14, 0.028, 0.018), (dx, -0.298, 0.76), mat="Mat_MetalDark", bevel=0.004))
        objs.append(make_box(f"CabDoor_{idx}", (0.54, 0.028, 0.54), (dx, -0.274, 0.39), mat="Mat_Wood_PaintedDoor", bevel=0.006))
        objs.append(make_box(f"DoorPull_{idx}", (0.02, 0.028, 0.13), (dx + 0.18, -0.298, 0.56), mat="Mat_MetalDark", bevel=0.004))
    _export_prop(objs, out_dir, "Prop_KitchenCounter_V3")


def build_pallet_stack(out_dir):
    clear_scene()
    objs = []
    for pi, pz in enumerate((0.0, 0.155)):
        ang = 0.04 if pi == 1 else 0.0
        # 9 spacer blocks, 3 runner boards, 5 top deck planks
        for bx in (-0.52, 0.0, 0.52):
            objs.append(make_box(f"RunBot_{pi}_{bx:.2f}", (0.11, 0.76, 0.024), (bx, 0, pz + 0.012), (0, 0, ang), mat="Mat_Furn_MutedWood", bevel=0.004))
            for by in (-0.31, 0.0, 0.31):
                objs.append(make_box(f"Block_{pi}_{bx:.2f}_{by:.2f}", (0.11, 0.11, 0.085), (bx, by, pz + 0.066), (0, 0, ang), mat="Mat_Furn_MutedWood", bevel=0.004))
        for py in (-0.32, -0.16, 0.0, 0.16, 0.32):
            objs.append(make_box(f"Deck_{pi}_{py:.2f}", (1.18, 0.12, 0.026), (0, py, pz + 0.122), (0, 0, ang), mat="Mat_Furn_MutedWood", bevel=0.004))
    objs.append(make_box("CartonA", (0.50, 0.42, 0.36), (-0.28, -0.06, 0.47), (0, 0, 0.08), mat="Mat_Furn_Cardboard", bevel=0.01))
    objs.append(make_box("CartonB", (0.44, 0.40, 0.30), (0.28, 0.06, 0.44), (0, 0, -0.12), mat="Mat_Furn_Cardboard", bevel=0.01))
    objs.append(make_box("CartonC", (0.34, 0.28, 0.22), (0.22, 0.04, 0.70), (0, 0, 0.24), mat="Mat_Furn_Cardboard", bevel=0.008))
    _export_prop(objs, out_dir, "Prop_PalletStack_V3")


def build_locker_unit(out_dir):
    clear_scene()
    objs = [
        make_box("LockerBody", (1.20, 0.46, 1.72), (0, 0.01, 0.94), mat="Mat_Furn_SteelGrey", bevel=0.010),
        # Sloped hygienic top hood (authentic German Spind!)
        make_box("SlopedHood", (1.21, 0.48, 0.09), (0, 0.01, 1.82), (0.16, 0, 0), mat="Mat_Furn_SteelGrey", bevel=0.008),
    ]
    for lx in (-0.54, 0.54):
        for ly in (-0.18, 0.18):
            objs.append(make_box(f"Leg_{lx:.2f}_{ly:.2f}", (0.05, 0.05, 0.10), (lx, ly, 0.05), mat="Mat_MetalDark", bevel=0.004))
    for i, lx in enumerate((-0.38, 0.0, 0.38)):
        # Middle door swung slightly ajar!
        if i == 1:
            piv = Vector((lx - 0.175, -0.22, 0.94))
            ang = 0.42
            dparts = [
                make_box(f"Door_{i}", (0.35, 0.025, 1.62), (0.175, 0, 0), mat="Mat_Furn_SteelGrey", bevel=0.005),
                make_box(f"Lock_{i}", (0.04, 0.032, 0.09), (0.30, -0.022, 0.08), mat="Mat_MetalDark", bevel=0.003),
            ]
            for vi in range(4):
                dparts.append(make_box(f"Vent_{i}_{vi}", (0.20, 0.018, 0.018), (0.175, -0.018, 0.62 - vi * 0.04), mat="Mat_MetalDark", bevel=0.002))
            rm = Euler((0, 0, -ang), "XYZ")
            for p in dparts:
                v = p.location.copy()
                v.rotate(rm)
                p.location = piv + v
                p.rotation_euler.z -= ang
                objs.append(p)
            objs.append(make_box("InteriorShelf", (0.34, 0.40, 0.02), (lx, 0.02, 1.48), mat="Mat_MetalDark", bevel=0.003))
        else:
            objs.append(make_box(f"Door_{i}", (0.35, 0.025, 1.62), (lx, -0.232, 0.94), mat="Mat_Furn_SteelGrey", bevel=0.005))
            objs.append(make_box(f"Lock_{i}", (0.04, 0.032, 0.09), (lx + 0.125, -0.252, 1.02), mat="Mat_MetalDark", bevel=0.003))
            objs.append(make_box(f"NameTag_{i}", (0.11, 0.014, 0.045), (lx, -0.248, 1.64), mat="Mat_Trim_WhitePVC", bevel=0.002))
            for vi in range(4):
                objs.append(make_box(f"VentT_{i}_{vi}", (0.20, 0.018, 0.018), (lx, -0.248, 1.56 - vi * 0.04), mat="Mat_MetalDark", bevel=0.002))
                objs.append(make_box(f"VentB_{i}_{vi}", (0.20, 0.018, 0.018), (lx, -0.248, 0.28 + vi * 0.04), mat="Mat_MetalDark", bevel=0.002))
    _export_prop(objs, out_dir, "Prop_LockerUnit_V3")


def build_cardboard_boxes(out_dir):
    clear_scene()
    objs = [
        make_box("Box1", (0.48, 0.42, 0.36), (-0.18, 0.08, 0.18), (0, 0, 0.08), mat="Mat_Furn_Cardboard", bevel=0.01),
        make_box("Box2", (0.40, 0.36, 0.30), (0.24, -0.08, 0.15), (0, 0, -0.14), mat="Mat_Furn_Cardboard", bevel=0.01),
        make_box("Box3", (0.36, 0.32, 0.28), (-0.14, 0.06, 0.50), (0, 0, -0.22), mat="Mat_Furn_Cardboard", bevel=0.01),
        # Open top flaps on Box3
        make_box("FlapA", (0.34, 0.16, 0.014), (-0.18, -0.14, 0.68), (-0.85, 0, -0.22), mat="Mat_Furn_Cardboard", bevel=0.003),
        make_box("FlapB", (0.34, 0.16, 0.014), (-0.10, 0.26, 0.67), (0.98, 0, -0.22), mat="Mat_Furn_Cardboard", bevel=0.003),
        make_box("Box4", (0.26, 0.24, 0.18), (0.22, -0.05, 0.39), (0, 0, 0.26), mat="Mat_Furn_Cardboard", bevel=0.008),
    ]
    _export_prop(objs, out_dir, "Prop_CardboardBoxes_V3")


def build_school_desk_row(out_dir):
    clear_scene()
    objs = [
        make_box("DeskTop", (1.36, 0.54, 0.038), (0, 0.08, 0.74), mat="Mat_Furn_MutedWood", bevel=0.008),
        make_box("PencilGroove", (1.18, 0.025, 0.012), (0, 0.27, 0.76), mat="Mat_MetalDark", bevel=0.002),
        make_box("ModestyPanel", (1.26, 0.028, 0.28), (0, 0.30, 0.56), mat="Mat_Furn_MutedWood", bevel=0.005),
        make_box("BookShelf", (1.24, 0.34, 0.022), (0, 0.12, 0.58), mat="Mat_Furn_SteelGrey", bevel=0.004),
    ]
    for lx in (-0.62, 0.62):
        objs.append(make_box(f"DeskSkid_{lx:.2f}", (0.042, 0.50, 0.036), (lx, 0.08, 0.018), mat="Mat_Furn_SteelGrey", bevel=0.005))
        for ly in (-0.12, 0.29):
            objs.append(make_cyl(f"DeskLeg_{lx:.2f}_{ly:.2f}", 0.020, 0.72, 10, (lx, ly, 0.37), mat="Mat_Furn_SteelGrey"))
    for cx in (-0.34, 0.34):
        objs.append(make_box(f"Seat_{cx:.2f}", (0.40, 0.36, 0.028), (cx, -0.22, 0.44), mat="Mat_Furn_MutedWood", bevel=0.008))
        objs.append(make_box(f"Back_{cx:.2f}", (0.38, 0.026, 0.22), (cx, -0.37, 0.70), (-0.10, 0, 0), mat="Mat_Furn_MutedWood", bevel=0.008))
        for clx in (-0.16, 0.16):
            objs.append(make_cyl(f"CLegF_{cx:.2f}_{clx:.2f}", 0.014, 0.44, 8, (cx + clx, -0.07, 0.22), mat="Mat_Furn_SteelGrey"))
            objs.append(make_cyl(f"CLegB_{cx:.2f}_{clx:.2f}", 0.014, 0.78, 8, (cx + clx, -0.35, 0.39), mat="Mat_Furn_SteelGrey"))
    _export_prop(objs, out_dir, "Prop_SchoolDeskRow_V3")


def build_school_chalkboard(out_dir):
    """BUGFIX: Uses Mat_Furn_Chalkboard (authentic dark slate green) — NEVER Mat_Hedge!"""
    clear_scene()
    objs = [
        make_box("FootL", (0.08, 0.38, 0.05), (-0.78, 0.0, 0.025), mat="Mat_Furn_SteelGrey", bevel=0.008),
        make_box("FootR", (0.08, 0.38, 0.05), (0.78, 0.0, 0.025), mat="Mat_Furn_SteelGrey", bevel=0.008),
        make_box("PostL", (0.055, 0.055, 1.88), (-0.78, 0.08, 0.96), mat="Mat_Furn_SteelGrey", bevel=0.006),
        make_box("PostR", (0.055, 0.055, 1.88), (0.78, 0.08, 0.96), mat="Mat_Furn_SteelGrey", bevel=0.006),
        make_box("BoardFrame", (1.84, 0.068, 1.12), (0.0, 0.04, 1.38), mat="Mat_Furn_MutedWood", bevel=0.012),
        # Clean dark slate green chalkboard surface!
        make_box("SlateSurface", (1.72, 0.026, 0.98), (0.0, -0.002, 1.38), mat="Mat_Furn_Chalkboard", bevel=0.004),
        make_box("ChalkTray", (1.78, 0.14, 0.036), (0.0, -0.06, 0.84), mat="Mat_Furn_MutedWood", bevel=0.006),
        make_box("TrayLip", (1.78, 0.02, 0.042), (0.0, -0.125, 0.86), mat="Mat_Furn_MutedWood", bevel=0.004),
        make_box("Sponge", (0.14, 0.08, 0.055), (0.44, -0.07, 0.885), (0, 0, 0.12), mat="Mat_QuarantineYellow", bevel=0.008),
        make_cyl("Chalk1", 0.008, 0.085, 8, (-0.28, -0.07, 0.865), (0, math.pi * 0.5, 0.18), "Mat_Trim_WhitePVC"),
        make_cyl("Chalk2", 0.008, 0.065, 8, (-0.16, -0.06, 0.865), (0, math.pi * 0.5, -0.45), "Mat_Trim_WhitePVC"),
    ]
    _export_prop(objs, out_dir, "Prop_SchoolChalkboard_V3")


# ---------------------------------------------------------------------------
# B) 6 NEW V4 HIGH-DETAIL ROOM FURNITURE PROPS (Mat_Props_Int_V4!)
# ---------------------------------------------------------------------------

def build_dining_table_set(out_dir):
    clear_scene()
    objs = [
        make_box("TableTop", (1.34, 0.84, 0.042), (0, 0, 0.74), mat=MAT_ATLAS, tile="OAK_WARM", bevel=0.010),
        make_box("ApronX1", (1.16, 0.03, 0.075), (0, -0.32, 0.69), mat=MAT_ATLAS, tile="OAK_WARM", bevel=0.004),
        make_box("ApronX2", (1.16, 0.03, 0.075), (0, 0.32, 0.69), mat=MAT_ATLAS, tile="OAK_WARM", bevel=0.004),
        # Ceramic plate & mug on table
        make_cyl("Plate", 0.115, 0.018, 16, (-0.28, -0.14, 0.77), mat=MAT_ATLAS, tile="CERAMIC_WHITE", r2=0.095),
        make_cyl("Mug", 0.042, 0.095, 14, (-0.12, -0.04, 0.808), mat=MAT_ATLAS, tile="PHARMACY_TEAL"),
    ]
    for lx in (-0.56, 0.56):
        for ly in (-0.31, 0.31):
            objs.append(make_box(f"TLeg_{lx:.2f}_{ly:.2f}", (0.055, 0.055, 0.72), (lx, ly, 0.36), mat=MAT_ATLAS, tile="OAK_WARM", bevel=0.006))

    # 2 slightly skewed wooden dining chairs with fabric seats
    for ci, (cx, cy, yaw) in enumerate(((-0.32, -0.44, 0.16), (0.34, 0.44, math.pi - 0.24))):
        piv = Vector((cx, cy, 0.0))
        cparts = [
            make_box(f"ChFrame_{ci}", (0.42, 0.40, 0.04), (0, 0, 0.43), mat=MAT_ATLAS, tile="WALNUT_DARK", bevel=0.006),
            make_box(f"ChPad_{ci}", (0.38, 0.36, 0.036), (0, 0.01, 0.46), mat=MAT_ATLAS, tile="FABRIC_CHARCOAL", bevel=0.012),
            make_box(f"ChBackTop_{ci}", (0.40, 0.03, 0.14), (0, -0.19, 0.78), (0.08, 0, 0), mat=MAT_ATLAS, tile="WALNUT_DARK", bevel=0.006),
            make_box(f"ChBackMid_{ci}", (0.36, 0.025, 0.07), (0, -0.18, 0.62), (0.08, 0, 0), mat=MAT_ATLAS, tile="WALNUT_DARK", bevel=0.004),
        ]
        for lx in (-0.18, 0.18):
            cparts.append(make_box(f"ChLegF_{ci}_{lx:.2f}", (0.036, 0.036, 0.43), (lx, 0.16, 0.215), mat=MAT_ATLAS, tile="WALNUT_DARK", bevel=0.004))
            cparts.append(make_box(f"ChLegB_{ci}_{lx:.2f}", (0.036, 0.036, 0.86), (lx, -0.17, 0.43), mat=MAT_ATLAS, tile="WALNUT_DARK", bevel=0.004))
        rm = Euler((0, 0, yaw), "XYZ")
        for p in cparts:
            v = p.location.copy()
            v.rotate(rm)
            p.location = piv + v
            p.rotation_euler.z += yaw
            objs.append(p)
    _export_prop(objs, out_dir, "Prop_DiningTableSet_V4")


def build_wardrobe(out_dir):
    clear_scene()
    objs = [
        make_box("Plinth", (1.26, 0.50, 0.09), (0, 0.02, 0.045), mat=MAT_ATLAS, tile="WALNUT_DARK", bevel=0.006),
        make_box("CarcassL", (0.04, 0.54, 1.86), (-0.63, 0.01, 1.01), mat=MAT_ATLAS, tile="OAK_WARM", bevel=0.005),
        make_box("CarcassR", (0.04, 0.54, 1.86), (0.63, 0.01, 1.01), mat=MAT_ATLAS, tile="OAK_WARM", bevel=0.005),
        make_box("CarcassB", (1.26, 0.03, 1.86), (0, 0.265, 1.01), mat=MAT_ATLAS, tile="OAK_WARM", bevel=0.004),
        make_box("CarcassT", (1.30, 0.56, 0.05), (0, 0.01, 1.94), mat=MAT_ATLAS, tile="OAK_WARM", bevel=0.006),
        make_box("CrownCornice", (1.38, 0.60, 0.065), (0, -0.01, 1.99), mat=MAT_ATLAS, tile="WALNUT_DARK", bevel=0.012),
        # Interior shelf + hanging clothes rail visible through ajar door!
        make_box("IntShelf", (1.22, 0.46, 0.028), (0, 0.02, 1.56), mat=MAT_ATLAS, tile="PAINTED_CREAM", bevel=0.004),
        make_cyl("HangRail", 0.016, 1.20, 10, (0, 0.0, 1.44), (0, math.pi * 0.5, 0), MAT_ATLAS, tile="STAINLESS"),
        # Left closed paneled door
        make_box("DoorL", (0.60, 0.028, 1.80), (-0.31, -0.26, 1.00), mat=MAT_ATLAS, tile="WALNUT_DARK", bevel=0.006),
        make_box("PanelL", (0.44, 0.014, 1.48), (-0.31, -0.278, 1.00), mat=MAT_ATLAS, tile="OAK_WARM", bevel=0.004),
        make_box("HandleL", (0.024, 0.036, 0.16), (-0.06, -0.295, 1.02), mat=MAT_ATLAS, tile="BLACK_IRON", bevel=0.004),
    ]
    # Right door swung ajar 26 deg!
    piv = Vector((0.61, -0.25, 1.00))
    ang = 0.45
    rparts = [
        make_box("DoorR", (0.60, 0.028, 1.80), (-0.30, 0, 0), mat=MAT_ATLAS, tile="WALNUT_DARK", bevel=0.006),
        make_box("PanelR", (0.44, 0.014, 1.48), (-0.30, -0.018, 0), mat=MAT_ATLAS, tile="OAK_WARM", bevel=0.004),
        make_box("HandleR", (0.024, 0.036, 0.16), (-0.55, -0.035, 0.02), mat=MAT_ATLAS, tile="BLACK_IRON", bevel=0.004),
    ]
    rm = Euler((0, 0, ang), "XYZ")
    for p in rparts:
        v = p.location.copy()
        v.rotate(rm)
        p.location = piv + v
        p.rotation_euler.z += ang
        objs.append(p)
    _export_prop(objs, out_dir, "Prop_Wardrobe_V4")


def build_pharmacy_counter(out_dir):
    clear_scene()
    objs = [
        make_box("ToeKick", (1.80, 0.56, 0.10), (0, 0.02, 0.05), mat=MAT_ATLAS, tile="BLACK_IRON", bevel=0.004),
        make_box("BaseCab", (1.84, 0.62, 0.80), (0, 0, 0.50), mat=MAT_ATLAS, tile="PAINTED_CREAM", bevel=0.008),
        make_box("AccentStripe", (1.86, 0.03, 0.22), (0, -0.315, 0.66), mat=MAT_ATLAS, tile="PHARMACY_TEAL", bevel=0.005),
        make_box("CounterTop", (1.90, 0.66, 0.045), (0, 0, 0.92), mat=MAT_ATLAS, tile="CERAMIC_WHITE", bevel=0.008),
        # Glass display vitrine on left half!
        make_box("VitFrameL", (0.03, 0.36, 0.42), (-0.88, -0.10, 1.15), mat=MAT_ATLAS, tile="STAINLESS", bevel=0.004),
        make_box("VitFrameR", (0.03, 0.36, 0.42), (-0.02, -0.10, 1.15), mat=MAT_ATLAS, tile="STAINLESS", bevel=0.004),
        make_box("VitTop", (0.89, 0.36, 0.025), (-0.45, -0.10, 1.36), mat=MAT_ATLAS, tile="STAINLESS", bevel=0.004),
        make_box("VitGlassF", (0.83, 0.015, 0.39), (-0.45, -0.27, 1.15), mat="Mat_VehicleGlass_Dark", bevel=0.0),
        make_box("VitShelf", (0.82, 0.30, 0.016), (-0.45, -0.10, 1.14), mat=MAT_ATLAS, tile="CERAMIC_WHITE", bevel=0.003),
        # Tiny pill/med boxes inside vitrine
        make_box("MedBox1", (0.14, 0.09, 0.12), (-0.68, -0.12, 1.00), (0, 0, 0.1), mat=MAT_ATLAS, tile="PHARMACY_TEAL", bevel=0.004),
        make_box("MedBox2", (0.12, 0.09, 0.10), (-0.44, -0.08, 0.99), (0, 0, -0.18), mat=MAT_ATLAS, tile="PAPERS_PRINT", bevel=0.004),
        make_box("MedBox3", (0.16, 0.10, 0.13), (-0.22, -0.11, 1.21), (0, 0, 0.05), mat=MAT_ATLAS, tile="CERAMIC_WHITE", bevel=0.004),
        # POS cash register terminal on right side
        make_box("RegBase", (0.36, 0.34, 0.09), (0.48, 0.02, 0.985), mat=MAT_ATLAS, tile="STEEL_SLATE", bevel=0.008),
        make_box("RegMonitor", (0.28, 0.035, 0.22), (0.48, 0.08, 1.16), (-0.24, 0, 0), mat=MAT_ATLAS, tile="BLACK_IRON", bevel=0.006),
        make_box("RegScreen", (0.24, 0.012, 0.18), (0.48, 0.095, 1.16), (-0.24, 0, 0), mat=MAT_ATLAS, tile="PHARMACY_TEAL", bevel=0.0),
    ]
    # Staff-side drawers (+Y)
    for dx in (-0.56, 0.0, 0.56):
        objs.append(make_box(f"StaffDrawer_{dx:.2f}", (0.50, 0.025, 0.18), (dx, 0.315, 0.72), mat=MAT_ATLAS, tile="PAINTED_CREAM", bevel=0.004))
        objs.append(make_box(f"StaffPull_{dx:.2f}", (0.12, 0.026, 0.018), (dx, 0.338, 0.72), mat=MAT_ATLAS, tile="STAINLESS", bevel=0.003))
    _export_prop(objs, out_dir, "Prop_PharmacyCounter_V4")


def build_exam_table(out_dir):
    clear_scene()
    objs = [
        # Steel tubular examination table + teal padded mattress + raised headrest + paper roll!
        make_box("FrameH", (1.68, 0.56, 0.045), (-0.12, 0.0, 0.66), mat=MAT_ATLAS, tile="STEEL_SLATE", bevel=0.006),
        make_box("PadBody", (1.32, 0.64, 0.085), (-0.30, 0.0, 0.73), mat=MAT_ATLAS, tile="PHARMACY_TEAL", bevel=0.026, segs=2, smooth=True),
        make_box("PadHead", (0.52, 0.64, 0.080), (0.54, 0.0, 0.83), (0, -0.34, 0), mat=MAT_ATLAS, tile="PHARMACY_TEAL", bevel=0.024, segs=2, smooth=True),
        make_cyl("PaperRoll", 0.062, 0.58, 16, (0.82, 0.0, 0.74), (math.pi * 0.5, 0, 0), MAT_ATLAS, tile="LINEN_CREAM"),
        make_box("PaperSheet", (0.98, 0.54, 0.008), (-0.12, 0.0, 0.778), mat=MAT_ATLAS, tile="LINEN_CREAM", bevel=0.002),
    ]
    for lx in (-0.88, 0.60):
        for ly in (-0.25, 0.25):
            objs.append(make_cyl(f"Leg_{lx:.2f}_{ly:.2f}", 0.022, 0.66, 10, (lx, ly, 0.33), mat=MAT_ATLAS, tile="STAINLESS"))
            objs.append(make_cyl(f"Foot_{lx:.2f}_{ly:.2f}", 0.032, 0.024, 10, (lx, ly, 0.012), mat=MAT_ATLAS, tile="BLACK_IRON"))
    objs.append(make_box("LowerBar", (1.46, 0.48, 0.032), (-0.14, 0.0, 0.18), mat=MAT_ATLAS, tile="STAINLESS", bevel=0.004))

    # Compact rolling stainless instrument trolley beside table!
    tx, ty = 0.52, -0.58
    for tz in (0.24, 0.76):
        objs.append(make_box(f"Tray_{tz:.2f}", (0.46, 0.36, 0.025), (tx, ty, tz), mat=MAT_ATLAS, tile="STAINLESS", bevel=0.004))
    for lx in (-0.21, 0.21):
        for ly in (-0.16, 0.16):
            objs.append(make_cyl(f"TLeg_{lx:.2f}_{ly:.2f}", 0.012, 0.72, 8, (tx + lx, ty + ly, 0.42), mat=MAT_ATLAS, tile="STAINLESS"))
            objs.append(make_cyl(f"TCaster_{lx:.2f}_{ly:.2f}", 0.032, 0.022, 10, (tx + lx, ty + ly, 0.032), (math.pi * 0.5, 0, 0), MAT_ATLAS, tile="BLACK_IRON"))
    objs.append(make_cyl("KidneyDish", 0.075, 0.025, 14, (tx - 0.08, ty + 0.04, 0.785), mat=MAT_ATLAS, tile="CERAMIC_WHITE"))
    objs.append(make_cyl("MedJar", 0.036, 0.10, 12, (tx + 0.10, ty - 0.06, 0.82), mat=MAT_ATLAS, tile="PHARMACY_TEAL"))
    _export_prop(objs, out_dir, "Prop_ExamTable_V4")


def build_tipped_shelf(out_dir):
    clear_scene()
    objs = []
    # Main steel storage rack tilted/skewed ~11 degrees!
    rack_piv = Vector((-0.08, 0.0, 0.0))
    rack_rot = Euler((0.08, 0.18, -0.10), "XYZ")
    rparts = []
    for lx in (-0.54, 0.54):
        for ly in (-0.22, 0.22):
            rparts.append(make_box(f"Upright_{lx:.2f}_{ly:.2f}", (0.042, 0.042, 1.56), (lx, ly, 0.78), mat=MAT_ATLAS, tile="STEEL_SLATE", bevel=0.004))
    for sz in (0.14, 0.56, 1.00, 1.44):
        rparts.append(make_box(f"Shelf_{sz:.2f}", (1.12, 0.48, 0.028), (0, 0, sz), mat=MAT_ATLAS, tile="STEEL_SLATE", bevel=0.005))
    rparts.append(make_box("ShelfBox1", (0.42, 0.36, 0.32), (-0.24, -0.02, 0.31), (0, 0, 0.18), mat=MAT_ATLAS, tile="CARDBOARD_BOX", bevel=0.008))
    rparts.append(make_box("ShelfBox2", (0.38, 0.34, 0.28), (0.28, 0.04, 0.71), (0, 0.06, -0.22), mat=MAT_ATLAS, tile="CARDBOARD_BOX", bevel=0.008))
    rparts.append(make_box("ShelfBox3", (0.34, 0.30, 0.24), (-0.18, -0.05, 1.13), (0.12, 0.14, 0.35), mat=MAT_ATLAS, tile="CARDBOARD_BOX", bevel=0.008))
    for p in rparts:
        v = p.location.copy()
        v.rotate(rack_rot)
        p.location = rack_piv + v
        p.rotation_euler = (rack_rot.to_matrix() @ p.rotation_euler.to_matrix()).to_euler("XYZ")
        objs.append(p)
    # Fallen looted box & papers spilled on the floor beside the rack
    objs.append(make_box("FallenBox", (0.40, 0.34, 0.28), (0.58, -0.18, 0.14), (0.04, 0.08, 0.48), mat=MAT_ATLAS, tile="CARDBOARD_BOX", bevel=0.008))
    objs.append(make_box("SpillPaper1", (0.22, 0.30, 0.012), (0.46, -0.36, 0.01), (0, 0, 0.32), mat=MAT_ATLAS, tile="PAPERS_PRINT", bevel=0.002))
    _export_prop(objs, out_dir, "Prop_TippedShelf_V4")


def build_bathroom_vanity(out_dir):
    clear_scene()
    objs = [
        make_box("Plinth", (0.76, 0.42, 0.09), (0, 0.02, 0.045), mat=MAT_ATLAS, tile="STEEL_SLATE", bevel=0.004),
        make_box("VanityCab", (0.80, 0.46, 0.72), (0, 0.01, 0.45), mat=MAT_ATLAS, tile="PAINTED_CREAM", bevel=0.008),
        make_box("DoorL", (0.37, 0.024, 0.64), (-0.195, -0.23, 0.45), mat=MAT_ATLAS, tile="PAINTED_CREAM", bevel=0.005),
        make_box("DoorR", (0.37, 0.024, 0.64), (0.195, -0.23, 0.45), mat=MAT_ATLAS, tile="PAINTED_CREAM", bevel=0.005),
        make_box("PullL", (0.02, 0.028, 0.10), (-0.05, -0.255, 0.56), mat=MAT_ATLAS, tile="BLACK_IRON", bevel=0.003),
        make_box("PullR", (0.02, 0.028, 0.10), (0.05, -0.255, 0.56), mat=MAT_ATLAS, tile="BLACK_IRON", bevel=0.003),
        # Porcelain vanity top + oval basin + faucet
        make_box("SinkTop", (0.84, 0.49, 0.06), (0, 0.0, 0.84), mat=MAT_ATLAS, tile="CERAMIC_WHITE", bevel=0.012),
        make_cyl("BasinRim", 0.22, 0.035, 18, (0, -0.02, 0.875), mat=MAT_ATLAS, tile="CERAMIC_WHITE"),
        make_cyl("BasinWell", 0.17, 0.040, 18, (0, -0.02, 0.876), mat=MAT_ATLAS, tile="STEEL_SLATE"),
        make_cyl("Drain", 0.032, 0.044, 12, (0, -0.02, 0.877), mat=MAT_ATLAS, tile="BLACK_IRON"),
        make_tube_path("Faucet", [(0, 0.16, 0.86), (0, 0.16, 0.99), (0, 0.11, 1.04), (0, 0.04, 1.00)], 0.012, 8, MAT_ATLAS, "STAINLESS"),
        # Wall-mounted mirror cabinet & opaque mirror backing behind glass (zero wood bleed-through!)
        make_box("MirrorFrame", (0.76, 0.12, 0.72), (0, 0.18, 1.50), mat=MAT_ATLAS, tile="WALNUT_DARK", bevel=0.010),
        make_box("MirrorBack", (0.65, 0.010, 0.61), (0, 0.119, 1.50), mat=MAT_ATLAS, tile="STAINLESS", bevel=0.0),
        make_box("MirrorGlass", (0.64, 0.012, 0.60), (0, 0.110, 1.50), mat="Mat_WindowDark", bevel=0.0),
        make_box("MirrorShelf", (0.72, 0.12, 0.026), (0, 0.14, 1.12), mat=MAT_ATLAS, tile="CERAMIC_WHITE", bevel=0.004),
        make_cyl("Cup", 0.034, 0.088, 12, (0.20, 0.13, 1.175), mat=MAT_ATLAS, tile="PHARMACY_TEAL"),
    ]
    _export_prop(objs, out_dir, "Prop_BathroomVanity_V4")


# ---------------------------------------------------------------------------
# C) 5 NEW V4 NON-COLLIDING APOCALYPSE DETAIL-CLUTTER ASSETS
# ---------------------------------------------------------------------------

def build_clutter_papers(out_dir):
    clear_scene()
    rng = random.Random(204)
    objs = []
    # Open manila folder + scattered flat sheets & magazine (< 0.04m tall!)
    objs.append(make_box("FolderBase", (0.24, 0.32, 0.012), (-0.12, 0.05, 0.006), (0, 0, 0.24), mat=MAT_ATLAS, tile="CARDBOARD_BOX", bevel=0.002))
    objs.append(make_box("Magazine", (0.21, 0.28, 0.016), (0.28, -0.18, 0.008), (0, 0, -0.46), mat=MAT_ATLAS, tile="PHARMACY_TEAL", bevel=0.002))
    for i in range(9):
        px = rng.uniform(-0.55, 0.55)
        py = rng.uniform(-0.45, 0.45)
        objs.append(make_box(f"Sheet_{i}", (0.21, 0.29, 0.005), (px, py, 0.004 + i * 0.0025), (0, 0, rng.uniform(-1.4, 1.4)), mat=MAT_ATLAS, tile="PAPERS_PRINT", bevel=0.001))
    _export_prop(objs, out_dir, "Prop_Clutter_Papers_V4")


def build_clutter_bottles_cans(out_dir):
    clear_scene()
    objs = [
        # Standing & tipped tin cans
        make_cyl("Can1", 0.042, 0.11, 14, (-0.18, 0.08, 0.055), mat=MAT_ATLAS, tile="BOTTLE_CAN_RUST"),
        make_cyl("Can2", 0.038, 0.10, 14, (-0.06, 0.14, 0.050), mat=MAT_ATLAS, tile="STAINLESS"),
        make_cyl("Can2Label", 0.039, 0.065, 14, (-0.06, 0.14, 0.050), mat=MAT_ATLAS, tile="PAPERS_PRINT"),
        make_cyl("CanTip", 0.042, 0.11, 14, (0.14, -0.12, 0.042), (math.pi * 0.5, 0, 0.72), MAT_ATLAS, tile="BOTTLE_CAN_RUST"),
        # Glass bottles (body + tapered neck + rim)
        make_cyl("Bottle1B", 0.038, 0.16, 14, (0.08, 0.06, 0.08), mat=MAT_ATLAS, tile="PHARMACY_TEAL"),
        make_cyl("Bottle1N", 0.014, 0.10, 12, (0.08, 0.06, 0.20), mat=MAT_ATLAS, tile="PHARMACY_TEAL"),
        make_cyl("Bottle2B", 0.036, 0.15, 14, (-0.28, -0.14, 0.036), (math.pi * 0.5, 0, -0.65), MAT_ATLAS, tile="BOTTLE_CAN_RUST"),
        make_cyl("Bottle2N", 0.013, 0.09, 12, (-0.21, -0.22, 0.036), (math.pi * 0.5, 0, -0.65), MAT_ATLAS, tile="BOTTLE_CAN_RUST"),
        # Torn flat cardboard scrap
        make_box("Scrap", (0.34, 0.24, 0.014), (0.24, 0.16, 0.007), (0, 0, 0.42), mat=MAT_ATLAS, tile="CARDBOARD_BOX", bevel=0.002),
    ]
    _export_prop(objs, out_dir, "Prop_Clutter_BottlesCans_V4")


def build_clutter_debris_glass(out_dir):
    clear_scene()
    rng = random.Random(309)
    objs = []
    # Flat jagged window glass shards (< 0.06m tall)
    for i in range(16):
        bm = bmesh.new()
        r = rng.uniform(0.035, 0.11)
        pts = [Vector((0, 0, 0)), Vector((r, rng.uniform(-0.03, 0.04), 0)), Vector((r * 0.35, rng.uniform(0.04, 0.11), 0))]
        vb = [bm.verts.new(p) for p in pts]
        vt = [bm.verts.new(p + Vector((0, 0, 0.008))) for p in pts]
        bm.faces.new(list(reversed(vb)))
        bm.faces.new(vt)
        for k in range(3):
            kn = (k + 1) % 3
            bm.faces.new((vb[k], vb[kn], vt[kn], vt[k]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        m = bpy.data.meshes.new(f"Shard_{i}")
        bm.to_mesh(m)
        bm.free()
        o = bpy.data.objects.new(f"Shard_{i}", m)
        o.location = Vector((rng.uniform(-0.55, 0.55), rng.uniform(-0.35, 0.35), 0.002))
        o.rotation_euler = Euler((rng.uniform(-0.06, 0.06), rng.uniform(-0.06, 0.06), rng.uniform(0, 6.28)), "XYZ")
        bpy.context.collection.objects.link(o)
        _finalize_uv(o, "Mat_VehicleGlass_Dark")
        objs.append(o)
    # Small plaster chunks
    for i in range(8):
        s = rng.uniform(0.045, 0.095)
        objs.append(make_box(f"Plaster_{i}", (s, s * rng.uniform(0.6, 1.3), rng.uniform(0.02, 0.048)),
                             (rng.uniform(-0.52, 0.52), rng.uniform(-0.32, 0.32), 0.02),
                             (rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), rng.uniform(0, 6.28)),
                             mat=MAT_ATLAS, tile="PAINTED_CREAM", bevel=0.01))
    _export_prop(objs, out_dir, "Prop_Clutter_DebrisGlass_V4")


def build_ceiling_lamp(out_dir):
    """Hanging fluorescent ceiling lamp — PIVOT AT TOP (Z == 0.0, hangs downward!)."""
    clear_scene()
    objs = [
        make_box("CeilingPlate", (0.86, 0.14, 0.028), (0, 0, -0.014), mat=MAT_ATLAS, tile="STEEL_SLATE", bevel=0.005),
        make_cyl("RodL", 0.009, 0.28, 8, (-0.34, 0, -0.15), mat=MAT_ATLAS, tile="STAINLESS"),
        make_cyl("RodR", 0.009, 0.28, 8, (0.34, 0, -0.15), mat=MAT_ATLAS, tile="STAINLESS"),
        make_box("LampHood", (1.28, 0.22, 0.055), (0, 0, -0.30), mat=MAT_ATLAS, tile="STEEL_SLATE", bevel=0.010),
        make_box("EndCapL", (0.032, 0.23, 0.085), (-0.64, 0, -0.315), mat=MAT_ATLAS, tile="BLACK_IRON", bevel=0.006),
        make_box("EndCapR", (0.032, 0.23, 0.085), (0.64, 0, -0.315), mat=MAT_ATLAS, tile="BLACK_IRON", bevel=0.006),
        make_cyl("TubeF", 0.020, 1.22, 12, (0, -0.05, -0.345), (0, math.pi * 0.5, 0), "Mat_LampEmissive"),
        make_cyl("TubeB", 0.020, 1.22, 12, (0, 0.05, -0.345), (0, math.pi * 0.5, 0), "Mat_LampEmissive"),
    ]
    _export_prop(objs, out_dir, "Prop_CeilingLamp_V4", pivot_mode="top")


def build_wall_poster_board(out_dir):
    """Wall-mounted cork pinboard flush against +Y == 0.0 facing -Y (Unity +Z)!"""
    clear_scene()
    objs = [
        make_box("FrameBack", (1.16, 0.032, 0.80), (0, 0.0, 0.40), mat=MAT_ATLAS, tile="OAK_WARM", bevel=0.006),
        make_box("CorkSurface", (1.06, 0.016, 0.70), (0, -0.016, 0.40), mat=MAT_ATLAS, tile="CORK_PINBOARD", bevel=0.002),
    ]
    # 5 pinned flyers & quarantine notices
    flyers = [
        (-0.32, 0.52, 0.22, 0.28, 0.06, "PAPERS_PRINT"),
        (-0.04, 0.50, 0.24, 0.30, -0.08, "PAPERS_PRINT"),
        (0.28, 0.53, 0.22, 0.26, 0.12, "PAPERS_PRINT"),
        (-0.22, 0.24, 0.26, 0.20, -0.14, "PAPERS_PRINT"),
        (0.20, 0.23, 0.20, 0.22, 0.05, "PHARMACY_TEAL"),
    ]
    for i, (fx, fz, fw, fh, rot_y, tile) in enumerate(flyers):
        objs.append(make_box(f"Flyer_{i}", (fw, 0.008, fh), (fx, -0.026, fz), (0, rot_y, 0), mat=MAT_ATLAS, tile=tile, bevel=0.001))
        objs.append(make_cyl(f"Pin_{i}", 0.009, 0.016, 8, (fx, -0.033, fz + fh * 0.38), (math.pi * 0.5, 0, 0), MAT_ATLAS, tile="BLACK_IRON"))
    _export_prop(objs, out_dir, "Prop_WallPosterBoard_V4", pivot_mode="wall_back")


ASSET_BUILDERS = {
    "Prop_FilingCabinet_V3": build_filing_cabinet,
    "Prop_Workbench_V3": build_workbench,
    "Prop_SofaTable_V3": build_sofa_table,
    "Prop_Bed_V3": lambda d: _build_bed_common(d, "Prop_Bed_V3", 1.00),
    "Prop_DoubleBed_V3": lambda d: _build_bed_common(d, "Prop_DoubleBed_V3", 1.64),
    "Prop_KitchenCounter_V3": build_kitchen_counter,
    "Prop_PalletStack_V3": build_pallet_stack,
    "Prop_LockerUnit_V3": build_locker_unit,
    "Prop_CardboardBoxes_V3": build_cardboard_boxes,
    "Prop_SchoolDeskRow_V3": build_school_desk_row,
    "Prop_SchoolChalkboard_V3": build_school_chalkboard,
    "Prop_DiningTableSet_V4": build_dining_table_set,
    "Prop_Wardrobe_V4": build_wardrobe,
    "Prop_PharmacyCounter_V4": build_pharmacy_counter,
    "Prop_ExamTable_V4": build_exam_table,
    "Prop_TippedShelf_V4": build_tipped_shelf,
    "Prop_BathroomVanity_V4": build_bathroom_vanity,
    "Prop_Clutter_Papers_V4": build_clutter_papers,
    "Prop_Clutter_BottlesCans_V4": build_clutter_bottles_cans,
    "Prop_Clutter_DebrisGlass_V4": build_clutter_debris_glass,
    "Prop_CeilingLamp_V4": build_ceiling_lamp,
    "Prop_WallPosterBoard_V4": build_wall_poster_board,
}


def render_interior_lookdev(out_dir=DEFAULT_OUT):
    items = [
        {"fbx": os.path.join(out_dir, "Prop_KitchenCounter_V3.fbx"), "label": "KitchenCounter", "yaw_deg": 32, "pitch_deg": 24, "dist_mul": 3.0},
        {"fbx": os.path.join(out_dir, "Prop_DoubleBed_V3.fbx"), "label": "DoubleBed", "yaw_deg": 36, "pitch_deg": 28, "dist_mul": 3.0},
        {"fbx": os.path.join(out_dir, "Prop_DiningTableSet_V4.fbx"), "label": "DiningTableSet", "yaw_deg": 38, "pitch_deg": 26, "dist_mul": 3.1},
        {"fbx": os.path.join(out_dir, "Prop_Wardrobe_V4.fbx"), "label": "Wardrobe", "yaw_deg": 28, "pitch_deg": 18, "dist_mul": 3.8},
        {"fbx": os.path.join(out_dir, "Prop_PharmacyCounter_V4.fbx"), "label": "PharmacyCounter", "yaw_deg": 34, "pitch_deg": 22, "dist_mul": 3.2},
        {"fbx": os.path.join(out_dir, "Prop_ExamTable_V4.fbx"), "label": "ExamTable", "yaw_deg": 36, "pitch_deg": 24, "dist_mul": 3.2},
        {"fbx": os.path.join(out_dir, "Prop_TippedShelf_V4.fbx"), "label": "TippedShelf", "yaw_deg": 30, "pitch_deg": 20, "dist_mul": 3.4},
        {"fbx": os.path.join(out_dir, "Prop_BathroomVanity_V4.fbx"), "label": "BathroomVanity", "yaw_deg": 30, "pitch_deg": 16, "dist_mul": 3.9},
        {"fbx": os.path.join(out_dir, "Prop_SchoolDeskRow_V3.fbx"), "label": "SchoolDeskRow", "yaw_deg": 36, "pitch_deg": 24, "dist_mul": 3.2},
        {"fbx": os.path.join(out_dir, "Prop_SchoolChalkboard_V3.fbx"), "label": "SchoolChalkboard", "yaw_deg": 22, "pitch_deg": 14, "dist_mul": 3.7},
        {"fbx": os.path.join(out_dir, "Prop_LockerUnit_V3.fbx"), "label": "LockerUnit", "yaw_deg": 30, "pitch_deg": 16, "dist_mul": 3.7},
        {"fbx": os.path.join(out_dir, "Prop_SofaTable_V3.fbx"), "label": "SofaTable", "yaw_deg": 32, "pitch_deg": 24, "dist_mul": 3.0},
        {"fbx": os.path.join(out_dir, "Prop_Clutter_Papers_V4.fbx"), "label": "ClutterPapers", "yaw_deg": 24, "pitch_deg": 48, "dist_mul": 2.9},
        {"fbx": os.path.join(out_dir, "Prop_Clutter_BottlesCans_V4.fbx"), "label": "BottlesCans", "yaw_deg": 32, "pitch_deg": 34, "dist_mul": 3.0},
        {"fbx": os.path.join(out_dir, "Prop_CeilingLamp_V4.fbx"), "label": "CeilingLamp", "yaw_deg": 32, "pitch_deg": -10, "dist_mul": 2.9, "suspend": True},
        {"fbx": os.path.join(out_dir, "Prop_WallPosterBoard_V4.fbx"), "label": "WallPosterBoard", "yaw_deg": 18, "pitch_deg": 10, "dist_mul": 2.9},
    ]
    out_png = os.path.join(REPO_ROOT, "Temp", "lookdev_v4_interior_props.png")
    baker.render_lookdev_sheet(items, out_png, cols=4, cell_w=540, cell_h=380, samples=20)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=DEFAULT_OUT)
    parser.add_argument("--all", action="store_true")
    parser.add_argument("--lookdev", action="store_true")
    parser.add_argument("--only", nargs="*", default=[])
    args, _ = parser.parse_known_args(argv)

    os.makedirs(args.out, exist_ok=True)
    if args.only:
        targets = [k.removesuffix(".fbx") for k in args.only]
    elif args.all or not args.lookdev:
        targets = list(ASSET_BUILDERS.keys())
    else:
        targets = []

    for key in targets:
        if key not in ASSET_BUILDERS:
            raise ValueError(f"Unknown interior prop '{key}'.")
        ASSET_BUILDERS[key](args.out)

    if targets:
        print(f"[V4 FURN] Exported {len(targets)} interior props -> {args.out}")
    if args.lookdev:
        render_interior_lookdev(args.out)


if __name__ == "__main__":
    main()
