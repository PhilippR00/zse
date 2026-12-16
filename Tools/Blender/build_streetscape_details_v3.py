"""
ZSE Map-Generation Pipeline v3 (AP 5) — Blender 5.0 German Streetscape Micro-Details Generator
Creates 9 handcrafted Central European streetscape FBXs (without touching existing v1/v2 sandbags/barriers):
  1. Prop_BusStopShelter_V3         (3.4 x 1.55 x 2.52m — steel/glass Bushaltestelle open toward -Y / Unity +Z + H-sign!)
  2. Prop_TrafficSign_Vorfahrt_V3   (StVO 306 diamond sign on galvanized steel pole)
  3. Prop_TrafficSign_Tempo30_V3    (StVO 274-30 round 30 km/h sign on steel pole)
  4. Prop_TrafficSign_Stopp_V3      (StVO 206 octagonal STOP sign on steel pole)
  5. Prop_TrafficSign_Ortseingang_V3(StVO 310 yellow German town-entry sign on twin poles)
  6. Prop_Mailbox_V3                (Classic German yellow Deutsche Post Briefkasten on stand)
  7. Prop_TrashBinEnclosure_V3      (1.48 x 0.86 x 1.24m — concrete/wood Mülltonnen-Box for 2 bins)
  8. Prop_BikeRack_V3               (2.20 x 0.72 x 0.80m — 5-hoop galvanized Fahrradständer)
  9. Prop_WarningBarrier_V3         (StVO 605 red-white striped Absperrbake + heavy base + amber top lamp)

Coordinate Contract:
  - Pivot: exact (0, 0, 0) on ground center.
  - Front: Blender -Y -> Unity +Z (axis_forward='-Z', axis_up='Y', bake_space_transform=True).

Run via:
  blender --background --python Tools/Blender/build_streetscape_details_v3.py -- Assets/_Project/Art/Models/Environment/V3/Streetscape
"""

import math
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


def apply_atlas_uv_y(obj, u0, v0, u1, v1, flip_x=False):
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv = bm.loops.layers.uv.verify()
    xs = [v.co.x for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    min_x, max_x = min(xs), max(xs)
    min_z, max_z = min(zs), max(zs)
    sx = max(1e-4, max_x - min_x)
    sz = max(1e-4, max_z - min_z)
    for face in bm.faces:
        for loop in face.loops:
            tx = (loop.vert.co.x - min_x) / sx
            if flip_x:
                tx = 1.0 - tx
            tz = (loop.vert.co.z - min_z) / sz
            loop[uv].uv = (u0 + tx * (u1 - u0), v0 + tz * (v1 - v0))
    bm.to_mesh(mesh)
    bm.free()


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", bevel=0.0, uv_scale=0.6):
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


def make_cyl(name, r, depth, segs=12, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Trim_Zinc"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r, radius2=r, depth=depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    assign_mat(obj, mat)
    apply_box_uv(obj, 0.8)
    return obj


def export_prop(objs, out_dir, name):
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
    print(f"[V3 STREET] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | polys={len(active.data.polygons)}")


def build_bus_stop_shelter(out_dir):
    """German Bushaltestelle shelter open toward -Y (Unity +Z = road), with glass panes, bench, timetable & H-sign."""
    clear_scene()
    objs = []
    w, d, h = 3.40, 1.50, 2.48
    hx, hy = w * 0.5, d * 0.5
    # Concrete base pad
    objs.append(make_box("BaseSlab", (w + 0.16, d + 0.16, 0.10), (0, 0, 0.03), mat="Mat_SidewalkConcrete"))
    # Steel frame posts (rear + 2 side posts)
    for px in (-hx + 0.08, 0.0, hx - 0.08):
        objs.append(make_box(f"PostRear_{px:.1f}", (0.09, 0.09, h), (px, hy - 0.08, h * 0.5), mat="Mat_MetalDark"))
    for sx in (-1, 1):
        objs.append(make_box(f"PostSide_{sx}", (0.09, 0.09, h), (sx * (hx - 0.08), -hy + 0.18, h * 0.5), mat="Mat_MetalDark"))
        # Side windbreak glass pane
        objs.append(make_box(f"SideGlass_{sx}", (0.03, d - 0.36, h - 0.55), (sx * (hx - 0.08), 0.06, 1.24), mat="Mat_WindowDark"))
    # Rear glass panes + bottom kick rail
    objs.append(make_box("RearGlass", (w - 0.24, 0.03, h - 0.55), (0, hy - 0.08, 1.24), mat="Mat_WindowDark"))
    objs.append(make_box("RearRailBot", (w - 0.16, 0.07, 0.08), (0, hy - 0.08, 0.24), mat="Mat_MetalDark"))
    # Cantilevered sloped shelter roof
    objs.append(make_box("RoofDeck", (w + 0.34, d + 0.36, 0.12), (0, -0.05, h + 0.06), (0.05, 0, 0), mat="Mat_Trim_Zinc", bevel=0.015))
    objs.append(make_box("RoofFascia", (w + 0.38, d + 0.40, 0.10), (0, -0.05, h + 0.08), (0.05, 0, 0), mat="Mat_MetalDark"))
    # Waiting bench inside shelter
    objs.append(make_box("BenchSeat", (2.15, 0.44, 0.07), (-0.18, hy - 0.38, 0.48), mat="Mat_Trim_WarmWood", bevel=0.01))
    for lx in (-1.05, 0.68):
        objs.append(make_box(f"BenchLeg_{lx}", (0.07, 0.38, 0.46), (lx, hy - 0.38, 0.23), mat="Mat_MetalDark"))
    # Timetable vitrine on right inside wall
    objs.append(make_box("TimetableCase", (0.72, 0.09, 0.94), (1.05, hy - 0.15, 1.44), mat="Mat_Trim_Zinc"))
    objs.append(make_box("TimetablePaper", (0.58, 0.02, 0.78), (1.05, hy - 0.20, 1.44), mat="Mat_Trim_WhitePVC"))
    # Iconic German H-Bushaltestelle sign post attached to right front corner!
    px_h = hx + 0.26
    objs.append(make_cyl("HPost", 0.035, 2.90, 10, (px_h, -hy + 0.20, 1.45), mat="Mat_Trim_Zinc"))
    h_back = make_cyl("HSignBack", 0.24, 0.03, 18, (px_h, -hy + 0.20, 2.66), (math.pi * 0.5, 0, 0), mat="Mat_QuarantineYellow")
    objs.append(h_back)
    h_plate = make_box("HSignFace", (0.42, 0.025, 0.42), (px_h, -hy + 0.18, 2.66), mat="Mat_StreetSigns_DE_Atlas")
    apply_atlas_uv_y(h_plate, 0.635, 0.260, 0.865, 0.490, flip_x=False)
    objs.append(h_plate)
    export_prop(objs, out_dir, "Prop_BusStopShelter_V3")


def build_traffic_sign(out_dir, name, shape, u0, v0, u1, v1, twin_post=False, plate_w=0.64, plate_h=0.64):
    clear_scene()
    objs = []
    pole_h = 2.55 if not twin_post else 2.25
    if twin_post:
        for sx in (-0.36, 0.36):
            objs.append(make_cyl(f"Pole_{sx}", 0.034, pole_h, 10, (sx, 0, pole_h * 0.5), mat="Mat_Trim_Zinc"))
            objs.append(make_box(f"Foot_{sx}", (0.14, 0.14, 0.08), (sx, 0, 0.04), mat="Mat_Concrete"))
    else:
        objs.append(make_cyl("Pole", 0.034, pole_h, 10, (0, 0, pole_h * 0.5), mat="Mat_Trim_Zinc"))
        objs.append(make_box("Foot", (0.16, 0.16, 0.08), (0, 0, 0.04), mat="Mat_Concrete"))

    sign_z = pole_h - 0.15 if not twin_post else pole_h - 0.28
    # Metallic backing plate
    objs.append(make_box("SignBacking", (plate_w + 0.03, 0.02, plate_h + 0.03), (0, -0.042, sign_z), mat="Mat_Trim_Zinc"))
    # Front textured graphic plate facing -Y (Unity +Z)
    face = make_box("SignFace", (plate_w, 0.016, plate_h), (0, -0.056, sign_z), mat="Mat_StreetSigns_DE_Atlas")
    apply_atlas_uv_y(face, u0, v0, u1, v1, flip_x=False)
    objs.append(face)
    export_prop(objs, out_dir, name)


def build_mailbox(out_dir):
    """Classic German yellow postbox (Briefkasten) on steel stand."""
    clear_scene()
    objs = []
    objs.append(make_box("StandFoot", (0.28, 0.28, 0.06), (0, 0, 0.03), mat="Mat_Concrete"))
    objs.append(make_cyl("StandPost", 0.038, 1.05, 10, (0, 0.04, 0.54), mat="Mat_MetalDark"))
    objs.append(make_box("BoxBody", (0.44, 0.32, 0.54), (0, 0, 1.12), mat="Mat_QuarantineYellow", bevel=0.02))
    objs.append(make_box("BoxRoof", (0.48, 0.36, 0.06), (0, -0.01, 1.40), (0.08, 0, 0), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_box("MailSlot", (0.30, 0.04, 0.05), (0, -0.165, 1.27), mat="Mat_MetalDark"))
    objs.append(make_box("LabelPanel", (0.28, 0.02, 0.14), (0, -0.165, 1.05), mat="Mat_Trim_WhitePVC"))
    export_prop(objs, out_dir, "Prop_Mailbox_V3")


def build_trash_bin_enclosure(out_dir):
    """Authentic German 2-bin Waschbeton / precast concrete & slatted timber Mülltonnen-Box (fixes BUG-015!)."""
    clear_scene()
    objs = []
    w, d, h = 1.48, 0.84, 1.20
    # Seamless Waschbeton / precast concrete corpus (Mat_PrecastConcrete_Box — ZERO square sidewalk tile seams!)
    objs.append(make_box("EnclBase", (w + 0.06, d + 0.06, 0.12), (0, 0, 0.02), mat="Mat_PrecastConcrete_Box", uv_scale=0.45))
    objs.append(make_box("EnclBack", (w, 0.08, h), (0, d * 0.5 - 0.04, h * 0.5), mat="Mat_PrecastConcrete_Box", uv_scale=0.45))
    for sx in (-1, 0, 1):
        objs.append(make_box(f"EnclWall_{sx}", (0.08, d, h), (sx * (w * 0.5 - 0.04), 0, h * 0.5), mat="Mat_PrecastConcrete_Box", uv_scale=0.45))
    objs.append(make_box("EnclTop", (w + 0.10, d + 0.10, 0.09), (0, 0, h + 0.03), mat="Mat_PrecastConcrete_Box", bevel=0.018, uv_scale=0.45))
    # Galvanized zinc drip rim along top lid
    objs.append(make_box("EnclTopRim", (w + 0.12, d + 0.12, 0.035), (0, 0, h + 0.08), mat="Mat_Trim_Zinc", bevel=0.008))

    # Twin realistic slatted timber doors with steel framing, ventilation louvers, strap hinges & latch handles!
    for idx_d, bx in enumerate((-0.36, 0.36)):
        dw = 0.62
        dh = h - 0.14
        dy = -d * 0.5 + 0.02
        # Dark recessed interior door backing + galvanized steel surround frame
        objs.append(make_box(f"DoorBack_{idx_d}", (dw - 0.04, 0.025, dh - 0.04), (bx, dy + 0.025, h * 0.5), mat="Mat_MetalDark"))
        objs.append(make_box(f"DoorFrameL_{idx_d}", (0.035, 0.055, dh), (bx - dw * 0.5 + 0.018, dy, h * 0.5), mat="Mat_Trim_Zinc"))
        objs.append(make_box(f"DoorFrameR_{idx_d}", (0.035, 0.055, dh), (bx + dw * 0.5 - 0.018, dy, h * 0.5), mat="Mat_Trim_Zinc"))
        objs.append(make_box(f"DoorFrameT_{idx_d}", (dw, 0.055, 0.035), (bx, dy, h * 0.5 + dh * 0.5 - 0.018), mat="Mat_Trim_Zinc"))
        objs.append(make_box(f"DoorFrameB_{idx_d}", (dw, 0.055, 0.035), (bx, dy, h * 0.5 - dh * 0.5 + 0.018), mat="Mat_Trim_Zinc"))
        # 6 horizontal weathered timber slats (real 3D slat relief + visible grain!)
        n_slats = 6
        slat_span = dh - 0.10
        for si in range(n_slats):
            sz = (h * 0.5 - slat_span * 0.5) + (si + 0.5) * (slat_span / n_slats)
            objs.append(make_box(f"DoorSlat_{idx_d}_{si}", (dw - 0.08, 0.032, (slat_span / n_slats) - 0.022),
                                 (bx, dy - 0.012, sz), mat="Mat_TrashBox_DoorWood", bevel=0.005, uv_scale=0.85))
        # Metal latch handle + hinges
        handle_x = bx + (0.21 if idx_d == 0 else -0.21)
        hinge_x = bx + (-0.25 if idx_d == 0 else 0.25)
        objs.append(make_box(f"DoorHandlePlate_{idx_d}", (0.05, 0.035, 0.16), (handle_x, dy - 0.028, 0.72), mat="Mat_MetalDark"))
        objs.append(make_box(f"DoorHandleGrip_{idx_d}", (0.035, 0.05, 0.11), (handle_x, dy - 0.050, 0.72), mat="Mat_Trim_Zinc"))
        for hz in (0.30, 0.94):
            objs.append(make_box(f"DoorHinge_{idx_d}_{hz:.2f}", (0.08, 0.04, 0.045), (hinge_x, dy - 0.025, hz), mat="Mat_MetalDark"))
    export_prop(objs, out_dir, "Prop_TrashBinEnclosure_V3")


def build_bike_rack(out_dir):
    """5-hoop galvanized steel Fahrradständer (2.20 x 0.72 x 0.80m)."""
    clear_scene()
    objs = []
    w = 2.20
    objs.append(make_box("BaseRailF", (w, 0.07, 0.04), (0, -0.32, 0.02), mat="Mat_Trim_Zinc"))
    objs.append(make_box("BaseRailB", (w, 0.07, 0.04), (0, 0.32, 0.02), mat="Mat_Trim_Zinc"))
    for i in range(5):
        hx = -0.92 + i * 0.46
        objs.append(make_cyl(f"HoopLegF_{i}", 0.024, 0.78, 8, (hx, -0.28, 0.40), mat="Mat_Trim_Zinc"))
        objs.append(make_cyl(f"HoopLegB_{i}", 0.024, 0.78, 8, (hx, 0.28, 0.40), mat="Mat_Trim_Zinc"))
        objs.append(make_cyl(f"HoopTop_{i}", 0.024, 0.60, 8, (hx, 0.0, 0.78), (math.pi * 0.5, 0, 0), mat="Mat_Trim_Zinc"))
    export_prop(objs, out_dir, "Prop_BikeRack_V3")


def build_warning_barrier(out_dir):
    """German StVO 605 red-white striped Absperrbake with heavy black rubber foot & amber beacon."""
    clear_scene()
    objs = []
    objs.append(make_box("HeavyBase", (0.44, 0.72, 0.12), (0, 0, 0.06), mat="Mat_RubberDark", bevel=0.02))
    objs.append(make_box("BoardCore", (0.26, 0.05, 1.04), (0, 0, 0.64), mat="Mat_Trim_WhitePVC"))
    # Front & Back red-white diagonal warning stripe faces mapped to Tile (1,3)
    f_stripe = make_box("StripeFront", (0.25, 0.015, 1.00), (0, -0.032, 0.64), mat="Mat_StreetSigns_DE_Atlas")
    apply_atlas_uv_y(f_stripe, 0.51, 0.008, 0.99, 0.120, flip_x=False)
    objs.append(f_stripe)
    b_stripe = make_box("StripeBack", (0.25, 0.015, 1.00), (0, 0.032, 0.64), mat="Mat_StreetSigns_DE_Atlas")
    apply_atlas_uv_y(b_stripe, 0.51, 0.008, 0.99, 0.120, flip_x=True)
    objs.append(b_stripe)
    # Top quarantine warning lamp
    objs.append(make_box("LampBody", (0.14, 0.10, 0.16), (0, 0, 1.24), mat="Mat_MetalDark", bevel=0.015))
    objs.append(make_cyl("LampLens", 0.065, 0.11, 12, (0, 0, 1.26), (math.pi * 0.5, 0, 0), mat="Mat_AmberEmissive"))
    export_prop(objs, out_dir, "Prop_WarningBarrier_V3")


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else os.path.abspath("Assets/_Project/Art/Models/Environment/V3/Streetscape")
    os.makedirs(out_dir, exist_ok=True)
    print(f"[ZSE BLENDER v3] Building 9 German streetscape micro-details -> {out_dir}")
    build_bus_stop_shelter(out_dir)
    build_traffic_sign(out_dir, "Prop_TrafficSign_Vorfahrt_V3", "diamond", 0.01, 0.51, 0.49, 0.99, False, 0.62, 0.62)
    build_traffic_sign(out_dir, "Prop_TrafficSign_Tempo30_V3", "circle", 0.51, 0.51, 0.99, 0.99, False, 0.62, 0.62)
    build_traffic_sign(out_dir, "Prop_TrafficSign_Stopp_V3", "oct", 0.01, 0.258, 0.49, 0.492, False, 0.66, 0.66)
    build_traffic_sign(out_dir, "Prop_TrafficSign_Ortseingang_V3", "rect", 0.01, 0.008, 0.49, 0.242, True, 0.98, 0.58)
    build_mailbox(out_dir)
    build_trash_bin_enclosure(out_dir)
    build_bike_rack(out_dir)
    build_warning_barrier(out_dir)
    print("[ZSE BLENDER v3] All 9 streetscape details exported cleanly!")


if __name__ == "__main__":
    main()
