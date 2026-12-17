"""
ZSE Map-Generation Pipeline v3 (AP 5) — Blender 5.0 Wall-/Corner-Hugging Interior Furniture Generator
Generates 8 shallow, matte-toned Low-Poly interior props (0.48–0.82m deep) that snap cleanly against walls
leaving >= 1.6m clear central combat & NavMesh aisles and keeping loot crates immediately readable:
  1. Prop_FilingCabinet_V3   (0.90 x 0.52 x 1.35m — 4-drawer steel archive cabinet)
  2. Prop_Workbench_V3       (1.65 x 0.68 x 0.90m — workshop bench with backboard & vise)
  3. Prop_SofaTable_V3       (1.75 x 0.80 x 0.82m — muted fabric sofa for residential rooms)
  4. Prop_Bed_V3             (1.92 x 0.82 x 0.68m — wall-hugging single bed/cot + pillow)
  5. Prop_KitchenCounter_V3  (1.80 x 0.62 x 0.90m — kitchen cabinets, sink & faucet)
  6. Prop_PalletStack_V3     (1.20 x 0.80 x 0.65m — stacked Euro-pallets + supply cartons)
  7. Prop_LockerUnit_V3      (1.20 x 0.50 x 1.85m — 3-door steel locker bank)
  8. Prop_CardboardBoxes_V3  (0.90 x 0.65 x 0.72m — clustered matte cardboard storage boxes)

Coordinate Contract:
  - Back side at Blender +Y -> open front faces Blender -Y -> Unity +Z (transform.forward)!
  - Pivot: exact (0, 0, 0) at floor footprint center.
  - Muted matte furniture materials: Mat_Furn_MutedWood, Mat_Furn_MutedFabric, Mat_Furn_SteelGrey, Mat_Furn_Cardboard.

Run via:
  blender --background --python Tools/Blender/build_interior_props_v3.py -- Assets/_Project/Art/Models/Architecture/InteriorProps
"""

import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler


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


def apply_box_uv(obj, scale=0.55):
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


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Furn_MutedWood", bevel=0.01, uv_scale=0.55):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    assign_mat(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def export_furniture(objs, out_dir, name):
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
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    for poly in active.data.polygons:
        poly.use_smooth = False

    os.makedirs(out_dir, exist_ok=True)
    filepath = os.path.join(out_dir, f"{name}.fbx")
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
    dims = active.dimensions
    print(f"[V3 FURN] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | polys={len(active.data.polygons)}")


def build_filing_cabinet(out_dir):
    clear_scene()
    objs = [make_box("CabBody", (0.90, 0.50, 1.35), (0, 0, 0.675), mat="Mat_Furn_SteelGrey", bevel=0.012)]
    for i in range(4):
        dz = 0.20 + i * 0.31
        objs.append(make_box(f"Drawer_{i}", (0.82, 0.04, 0.27), (0, -0.255, dz), mat="Mat_Furn_SteelGrey", bevel=0.008))
        objs.append(make_box(f"Handle_{i}", (0.16, 0.04, 0.03), (0, -0.285, dz + 0.04), mat="Mat_MetalDark", bevel=0.004))
    export_furniture(objs, out_dir, "Prop_FilingCabinet_V3")


def build_workbench(out_dir):
    clear_scene()
    objs = [
        make_box("TopSlab", (1.65, 0.68, 0.07), (0, 0, 0.865), mat="Mat_Furn_MutedWood", bevel=0.012),
        make_box("LowerShelf", (1.52, 0.58, 0.04), (0, 0, 0.22), mat="Mat_Furn_MutedWood", bevel=0.008),
        make_box("Backboard", (1.62, 0.04, 0.42), (0, 0.31, 1.09), mat="Mat_Furn_SteelGrey", bevel=0.008),
        make_box("BenchVise", (0.20, 0.26, 0.16), (-0.62, -0.24, 0.96), mat="Mat_MetalDark", bevel=0.01),
    ]
    for lx in (-0.76, 0.76):
        for ly in (-0.28, 0.28):
            objs.append(make_box(f"Leg_{lx}_{ly}", (0.06, 0.06, 0.84), (lx, ly, 0.42), mat="Mat_Furn_SteelGrey", bevel=0.006))
    export_furniture(objs, out_dir, "Prop_Workbench_V3")


def build_sofa_table(out_dir):
    clear_scene()
    objs = [
        make_box("SofaBase", (1.72, 0.78, 0.26), (0, 0, 0.20), mat="Mat_Furn_MutedFabric", bevel=0.03),
        make_box("SofaBack", (1.72, 0.22, 0.56), (0, 0.28, 0.54), mat="Mat_Furn_MutedFabric", bevel=0.035),
        make_box("ArmL", (0.18, 0.78, 0.46), (-0.78, 0, 0.38), mat="Mat_Furn_MutedFabric", bevel=0.03),
        make_box("ArmR", (0.18, 0.78, 0.46), (0.78, 0, 0.38), mat="Mat_Furn_MutedFabric", bevel=0.03),
        make_box("CushionL", (0.66, 0.56, 0.14), (-0.34, -0.06, 0.39), mat="Mat_Furn_MutedFabric", bevel=0.03),
        make_box("CushionR", (0.66, 0.56, 0.14), (0.34, -0.06, 0.39), mat="Mat_Furn_MutedFabric", bevel=0.03),
    ]
    for lx in (-0.78, 0.78):
        for ly in (-0.32, 0.32):
            objs.append(make_box(f"Foot_{lx}_{ly}", (0.06, 0.06, 0.08), (lx, ly, 0.04), mat="Mat_Furn_MutedWood", bevel=0.005))
    export_furniture(objs, out_dir, "Prop_SofaTable_V3")


def build_bed(out_dir):
    """Single bed oriented headboard-against-wall (+Y) extending into room (-Y -> Unity +Z) (BUG-023)."""
    clear_scene()
    objs = [
        make_box("Frame", (0.98, 1.92, 0.22), (0, 0, 0.24), mat="Mat_Furn_MutedWood", bevel=0.012),
        make_box("Headboard", (1.02, 0.08, 0.78), (0, 0.92, 0.39), mat="Mat_Furn_MutedWood", bevel=0.012),
        make_box("Footboard", (1.02, 0.07, 0.46), (0, -0.92, 0.23), mat="Mat_Furn_MutedWood", bevel=0.012),
        make_box("Mattress", (0.90, 1.78, 0.18), (0, 0, 0.42), mat="Mat_Furn_MutedFabric", bevel=0.035),
        make_box("Pillow", (0.64, 0.36, 0.11), (0, 0.64, 0.55), mat="Mat_Trim_WhitePVC", bevel=0.03),
    ]
    for lx in (-0.44, 0.44):
        for ly in (-0.88, 0.88):
            objs.append(make_box(f"Leg_{lx}_{ly}", (0.06, 0.06, 0.14), (lx, ly, 0.07), mat="Mat_Furn_MutedWood"))
    export_furniture(objs, out_dir, "Prop_Bed_V3")


def build_double_bed(out_dir):
    """Double bed oriented headboard-against-wall (+Y) extending into room (-Y -> Unity +Z) (BUG-023)."""
    clear_scene()
    objs = [
        make_box("Frame", (1.62, 1.94, 0.22), (0, 0, 0.24), mat="Mat_Furn_MutedWood", bevel=0.012),
        make_box("Headboard", (1.68, 0.09, 0.84), (0, 0.93, 0.42), mat="Mat_Furn_MutedWood", bevel=0.014),
        make_box("Footboard", (1.68, 0.07, 0.48), (0, -0.93, 0.24), mat="Mat_Furn_MutedWood", bevel=0.012),
        make_box("Mattress", (1.54, 1.80, 0.19), (0, 0, 0.43), mat="Mat_Furn_MutedFabric", bevel=0.035),
        make_box("BlanketFold", (1.56, 1.15, 0.06), (0, -0.26, 0.52), mat="Mat_Furn_SteelGrey", bevel=0.025),
        make_box("PillowL", (0.64, 0.36, 0.11), (-0.38, 0.65, 0.56), mat="Mat_Trim_WhitePVC", bevel=0.03),
        make_box("PillowR", (0.64, 0.36, 0.11), (0.38, 0.65, 0.56), mat="Mat_Trim_WhitePVC", bevel=0.03),
    ]
    for lx in (-0.76, 0.76):
        for ly in (-0.89, 0.89):
            objs.append(make_box(f"Leg_{lx}_{ly}", (0.07, 0.07, 0.14), (lx, ly, 0.07), mat="Mat_Furn_MutedWood"))
    export_furniture(objs, out_dir, "Prop_DoubleBed_V3")


def build_kitchen_counter(out_dir):
    clear_scene()
    objs = [
        make_box("BaseCab", (1.80, 0.58, 0.84), (0, 0.01, 0.42), mat="Mat_Furn_MutedWood", bevel=0.01),
        make_box("CounterTop", (1.84, 0.62, 0.06), (0, 0, 0.87), mat="Mat_Interior_FloorConcrete", bevel=0.008),
        make_box("SinkBasin", (0.52, 0.40, 0.03), (0.36, 0.0, 0.905), mat="Mat_Furn_SteelGrey", bevel=0.005),
        make_box("FaucetPost", (0.04, 0.04, 0.22), (0.36, 0.22, 1.00), mat="Mat_Trim_Zinc", bevel=0.005),
        make_box("FaucetSpout", (0.04, 0.14, 0.04), (0.36, 0.15, 1.10), mat="Mat_Trim_Zinc", bevel=0.005),
    ]
    for dx in (-0.58, 0.0, 0.58):
        objs.append(make_box(f"CabDoor_{dx}", (0.52, 0.03, 0.66), (dx, -0.29, 0.46), mat="Mat_Wood_PaintedDoor", bevel=0.006))
        objs.append(make_box(f"CabHandle_{dx}", (0.03, 0.03, 0.12), (dx + 0.18, -0.315, 0.64), mat="Mat_MetalDark", bevel=0.004))
    export_furniture(objs, out_dir, "Prop_KitchenCounter_V3")


def build_pallet_stack(out_dir):
    clear_scene()
    objs = []
    # Two stacked Euro-pallets
    for pz in (0.0, 0.15):
        for sx in (-0.52, 0.0, 0.52):
            objs.append(make_box(f"PalletRun_{pz}_{sx}", (0.12, 0.78, 0.09), (sx, 0, pz + 0.045), mat="Mat_Furn_MutedWood", bevel=0.005))
        for py in (-0.30, -0.10, 0.10, 0.30):
            objs.append(make_box(f"PalletDeck_{pz}_{py}", (1.18, 0.14, 0.03), (0, py, pz + 0.115), mat="Mat_Furn_MutedWood", bevel=0.004))
    # Supply cartons on top
    objs.append(make_box("CartonA", (0.52, 0.44, 0.36), (-0.26, -0.08, 0.47), (0, 0, 0.04), mat="Mat_Furn_Cardboard", bevel=0.01))
    objs.append(make_box("CartonB", (0.46, 0.42, 0.32), (0.28, 0.06, 0.45), (0, 0, -0.06), mat="Mat_Furn_Cardboard", bevel=0.01))
    export_furniture(objs, out_dir, "Prop_PalletStack_V3")


def build_locker_unit(out_dir):
    clear_scene()
    objs = [make_box("LockerBody", (1.20, 0.48, 1.85), (0, 0, 0.925), mat="Mat_Furn_SteelGrey", bevel=0.012)]
    for lx in (-0.38, 0.0, 0.38):
        objs.append(make_box(f"Door_{lx}", (0.35, 0.03, 1.72), (lx, -0.245, 0.94), mat="Mat_Furn_SteelGrey", bevel=0.006))
        objs.append(make_box(f"Vent_{lx}", (0.20, 0.02, 0.10), (lx, -0.265, 1.56), mat="Mat_MetalDark", bevel=0.003))
        objs.append(make_box(f"Lock_{lx}", (0.04, 0.03, 0.10), (lx + 0.12, -0.265, 1.02), mat="Mat_MetalDark", bevel=0.003))
    export_furniture(objs, out_dir, "Prop_LockerUnit_V3")


def build_cardboard_boxes(out_dir):
    clear_scene()
    objs = [
        make_box("Box1", (0.48, 0.42, 0.38), (-0.18, 0.06, 0.19), (0, 0, 0.05), mat="Mat_Furn_Cardboard", bevel=0.01),
        make_box("Box2", (0.40, 0.38, 0.34), (0.24, -0.06, 0.17), (0, 0, -0.08), mat="Mat_Furn_Cardboard", bevel=0.01),
        make_box("Box3", (0.38, 0.34, 0.30), (-0.14, 0.04, 0.53), (0, 0, -0.14), mat="Mat_Furn_Cardboard", bevel=0.01),
    ]
    export_furniture(objs, out_dir, "Prop_CardboardBoxes_V3")


def build_school_desk_row(out_dir):
    """German 2-seat classroom desk with tubular-steel frame & two wooden chairs (Issue #16)."""
    clear_scene()
    objs = [
        # Beechwood desktop (1.36 x 0.56m at height 0.74m)
        make_box("DeskTop", (1.36, 0.56, 0.045), (0, 0.14, 0.74), mat="Mat_Furn_MutedWood", bevel=0.008),
        make_box("ModestyPanel", (1.26, 0.03, 0.28), (0, 0.36, 0.56), mat="Mat_Furn_MutedWood", bevel=0.005),
        make_box("BookShelf", (1.24, 0.36, 0.025), (0, 0.18, 0.58), mat="Mat_Furn_SteelGrey", bevel=0.004),
    ]
    for lx in (-0.62, 0.62):
        for ly in (-0.10, 0.36):
            objs.append(make_box(f"DeskLeg_{lx}_{ly}", (0.04, 0.04, 0.72), (lx, ly, 0.36), mat="Mat_Furn_SteelGrey", bevel=0.004))
    # Two tucked classroom chairs facing the desk
    for cx in (-0.34, 0.34):
        objs.append(make_box(f"Seat_{cx}", (0.40, 0.38, 0.035), (cx, -0.22, 0.44), mat="Mat_Furn_MutedWood", bevel=0.006))
        objs.append(make_box(f"Back_{cx}", (0.38, 0.03, 0.24), (cx, -0.39, 0.70), mat="Mat_Furn_MutedWood", bevel=0.006))
        for clx in (-0.16, 0.16):
            objs.append(make_box(f"ChairLegF_{cx}_{clx}", (0.03, 0.03, 0.43), (cx + clx, -0.06, 0.215), mat="Mat_Furn_SteelGrey"))
            objs.append(make_box(f"ChairLegB_{cx}_{clx}", (0.03, 0.03, 0.78), (cx + clx, -0.38, 0.39), mat="Mat_Furn_SteelGrey"))
    export_furniture(objs, out_dir, "Prop_SchoolDeskRow_V3")


def build_school_chalkboard(out_dir):
    """Wall-hugging German green classroom chalkboard (Schultafel) with wooden frame & chalk tray (Issue #16)."""
    clear_scene()
    objs = [
        # Support frame feet hugging back wall (+Y)
        make_box("FootL", (0.08, 0.34, 0.06), (-0.78, 0.0, 0.03), mat="Mat_Furn_SteelGrey", bevel=0.006),
        make_box("FootR", (0.08, 0.34, 0.06), (0.78, 0.0, 0.03), mat="Mat_Furn_SteelGrey", bevel=0.006),
        make_box("PostL", (0.06, 0.06, 1.84), (-0.78, 0.08, 0.94), mat="Mat_Furn_SteelGrey", bevel=0.005),
        make_box("PostR", (0.06, 0.06, 1.84), (0.78, 0.08, 0.94), mat="Mat_Furn_SteelGrey", bevel=0.005),
        # Wooden outer frame + classic dark-green writing slate
        make_box("BoardFrame", (1.84, 0.07, 1.12), (0.0, 0.04, 1.38), mat="Mat_Furn_MutedWood", bevel=0.01),
        make_box("SlateSurface", (1.72, 0.03, 0.98), (0.0, -0.005, 1.38), mat="Mat_Hedge", bevel=0.004),
        # Chalk & sponge ledge at bottom of board
        make_box("ChalkTray", (1.78, 0.14, 0.04), (0.0, -0.06, 0.84), mat="Mat_Furn_MutedWood", bevel=0.006),
        make_box("Sponge", (0.14, 0.08, 0.06), (0.42, -0.07, 0.89), mat="Mat_QuarantineYellow", bevel=0.006),
    ]
    export_furniture(objs, out_dir, "Prop_SchoolChalkboard_V3")


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else os.path.abspath("Assets/_Project/Art/Models/Architecture/InteriorProps")
    os.makedirs(out_dir, exist_ok=True)
    print(f"[ZSE BLENDER v3] Building 11 wall-hugging interior furniture props -> {out_dir}")
    build_filing_cabinet(out_dir)
    build_workbench(out_dir)
    build_sofa_table(out_dir)
    build_bed(out_dir)
    build_double_bed(out_dir)
    build_kitchen_counter(out_dir)
    build_pallet_stack(out_dir)
    build_locker_unit(out_dir)
    build_cardboard_boxes(out_dir)
    build_school_desk_row(out_dir)
    build_school_chalkboard(out_dir)
    print("[ZSE BLENDER v3] All 11 interior furniture props exported cleanly!")


if __name__ == "__main__":
    main()
