"""
ZSE Map-Generation Pipeline v3 (AP 5) — Blender 5.0 European Vehicles v3 Generator (Controlled Decay)
Replaces 100% of legacy blocky vehicles with 6 realistic European vehicle archetypes (+ Ajar variant):
  1. Prop_Veh_Hatchback_V3      (1.78 x 4.08 x 1.48m — VW Golf / Corsa class)
  2. Prop_Veh_Hatchback_V3_Ajar (same hatchback with subtly 11° ajar driver door!)
  3. Prop_Veh_Sedan_V3          (1.84 x 4.62 x 1.46m — 3-box German midsize sedan)
  4. Prop_Veh_Kombi_V3          (1.84 x 4.74 x 1.50m — European estate / Kombi with roof rails)
  5. Prop_Veh_SUV_V3            (1.92 x 4.52 x 1.72m — Compact European SUV / crossover)
  6. Prop_Veh_DeliveryVan_V3    (2.04 x 5.25 x 2.38m — Sprinter / Transporter panel van)
  7. Prop_Veh_AmbulanceRTW_V3   (2.12 x 5.45 x 2.68m — German Rettungswagen / Quarantine RTW)

Coordinate & Slot Contract:
  - Pivot: exact (0, 0, 0) at ground tire contact center (lowest tire vertex Z == 0.0).
  - Front: Blender -Y -> Unity +Z (export axis_forward='-Z', axis_up='Y', bake_space_transform=True).
  - Body paint slot: Slot_CarPaint (Unity maps to 6 T_CarPaint_Detail Shared Materials; RTW uses Mat_CarBodyWhite + Mat_CarBodyRescueRed).
  - Windows: Mat_WindowDark (reflective T_WindowGlass_Suburb).
  - License plates: Mat_StreetSigns_DE_Atlas mapped cleanly to EU-D plate tile u=[0.505..0.995], v=[0.13..0.245].

Run via:
  blender --background --python Tools/Blender/build_vehicles_v3.py -- Assets/_Project/Art/Models/Environment/V3/Vehicles
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

MAT_PREVIEW = {
    "Slot_CarPaint":           (0.45, 0.50, 0.56, 1.0),
    "Mat_CarBodyWhite":        (0.88, 0.87, 0.84, 1.0),
    "Mat_CarBodyRescueRed":    (0.76, 0.16, 0.14, 1.0),
    "Mat_WindowDark":          (0.10, 0.14, 0.18, 1.0),
    "Mat_RubberDark":          (0.12, 0.12, 0.13, 1.0),
    "Mat_MetalDark":           (0.24, 0.25, 0.27, 1.0),
    "Mat_Trim_Zinc":           (0.62, 0.64, 0.67, 1.0),
    "Mat_AmberEmissive":       (0.95, 0.72, 0.25, 1.0),
    "Mat_MedicalRed":          (0.72, 0.12, 0.12, 1.0),
    "Mat_EmissiveRedCross":    (0.88, 0.15, 0.15, 1.0),
    "Mat_StreetSigns_DE_Atlas":(0.90, 0.90, 0.90, 1.0),
}


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_mat(name: str):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name=name)
        m.use_nodes = True
        bsdf = m.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = MAT_PREVIEW.get(name, (0.5, 0.5, 0.5, 1.0))
    return m


def assign_mat(obj, name: str):
    m = get_mat(name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(m)
    else:
        obj.data.materials[0] = m


def apply_box_uv(obj, scale=0.65):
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
    """Maps front (-Y) or rear (+Y) plate cleanly onto a sub-rect of T_StreetSigns_DE_Atlas."""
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


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Slot_CarPaint", bevel=0.0, segs=1, uv_scale=0.65):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segs, affect='EDGES', clamp_overlap=True)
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


def make_cyl(name, r1, r2, depth, segs=16, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_RubberDark"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)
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


def make_extruded_profile(name, profile_yz, width_x, top_taper_x=0.0, loc=(0, 0, 0), mat="Slot_CarPaint", bevel=0.04):
    """Creates a clean sculpted car silhouette by extruding a 2D side profile (y, z) across X, with optional upper cabin taper."""
    bm = bmesh.new()
    hx = width_x * 0.5
    min_z = min(z for _, z in profile_yz)
    max_z = max(z for _, z in profile_yz)
    span_z = max(1e-4, max_z - min_z)

    left_verts = []
    right_verts = []
    for (py, pz) in profile_yz:
        z_frac = (pz - min_z) / span_z
        # Subtle automotive tumblehome (inward taper toward roof!)
        eff_hx = hx - top_taper_x * (z_frac ** 1.6)
        left_verts.append(bm.verts.new((-eff_hx, py, pz)))
        right_verts.append(bm.verts.new((eff_hx, py, pz)))

    n = len(profile_yz)
    bm.faces.new(list(reversed(left_verts)))
    bm.faces.new(right_verts)
    for i in range(n):
        ni = (i + 1) % n
        bm.faces.new((left_verts[i], right_verts[i], right_verts[ni], left_verts[ni]))

    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    assign_mat(obj, mat)
    apply_box_uv(obj, 0.65)
    return obj


def add_cabin_glazing(objs, cabin_prof, cabin_w, cabin_taper_x, include_rear=True):
    """Adds real flush-proud reflective glass panels (front windshield, optional rear window, and left/right side windows)
    that protrude +0.026m BEYOND CabinShell while leaving real painted A/C pillars at the corners."""
    # cabin_prof has 4 points: [0]=front_bot (-Y), [1]=front_top (-Y), [2]=rear_top (+Y), [3]=rear_bot (+Y)
    (y0, z0), (y1, z1), (y2, z2), (y3, z3) = cabin_prof[0], cabin_prof[1], cabin_prof[2], cabin_prof[3]
    min_z = min(z0, z3)
    max_z = max(z1, z2)
    span_z = max(1e-4, max_z - min_z)

    def half_x_at(z):
        f = max(0.0, min(1.0, (z - min_z) / span_z))
        return cabin_w * 0.5 - cabin_taper_x * (f ** 1.6)

    # 1. Side windows (protruding +0.022m in X beyond CabinShell, inset along Y & Z so roof rail and A/C pillars show!)
    side_prof = [
        (y0 + 0.14, z0 + 0.06),
        (y1 + 0.08, z1 - 0.07),
        (y2 - 0.08, z2 - 0.07),
        (y3 - 0.14, z3 + 0.06),
    ]
    objs.append(make_extruded_profile("SideGlass", side_prof, cabin_w + 0.044, top_taper_x=cabin_taper_x, mat="Mat_WindowDark", bevel=0.01))

    # 2. Front windshield slab protruding +0.028m outward along the sloped windshield normal (-Y, +Z), inset in X for A-pillars
    def make_sloped_glass(name, ya, za, yb, zb, out_sign_y):
        # Trim 8% off bottom & 11% off top along slope so roof header & cowl stay painted
        fa, fb = 0.08, 0.89
        py_a = ya + (yb - ya) * fa
        pz_a = za + (zb - za) * fa
        py_b = ya + (yb - ya) * fb
        pz_b = za + (zb - za) * fb
        dy = py_b - py_a
        dz = pz_b - pz_a
        seg_len = max(1e-4, math.hypot(dy, dz))
        # Outward normal in YZ plane (pointing toward out_sign_y and +Z)
        ny = out_sign_y * abs(dz) / seg_len
        nz = abs(dy) / seg_len
        off = 0.028
        thick = 0.032
        hxa = max(0.25, half_x_at(pz_a) - 0.10)
        hxb = max(0.25, half_x_at(pz_b) - 0.10)

        bm = bmesh.new()
        # Outer quad (proud of cabin) and inner quad (tucked inside cabin)
        v_out = [
            bm.verts.new((-hxa, py_a + ny * off, pz_a + nz * off)),
            bm.verts.new(( hxa, py_a + ny * off, pz_a + nz * off)),
            bm.verts.new(( hxb, py_b + ny * off, pz_b + nz * off)),
            bm.verts.new((-hxb, py_b + ny * off, pz_b + nz * off)),
        ]
        v_in = [
            bm.verts.new((-hxa, py_a - ny * thick, pz_a - nz * thick)),
            bm.verts.new(( hxa, py_a - ny * thick, pz_a - nz * thick)),
            bm.verts.new(( hxb, py_b - ny * thick, pz_b - nz * thick)),
            bm.verts.new((-hxb, py_b - ny * thick, pz_b - nz * thick)),
        ]
        bm.faces.new(v_out)
        bm.faces.new(list(reversed(v_in)))
        for k in range(4):
            nk = (k + 1) % 4
            bm.faces.new((v_out[k], v_in[k], v_in[nk], v_out[nk]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        assign_mat(obj, "Mat_WindowDark")
        apply_box_uv(obj, 0.75)
        return obj

    objs.append(make_sloped_glass("WindshieldFront", y0, z0, y1, z1, out_sign_y=-1.0))
    if include_rear:
        objs.append(make_sloped_glass("WindshieldRear", y3, z3, y2, z2, out_sign_y=+1.0))


def add_wheel_assembly(objs, x, y, wheel_r=0.32, tire_w=0.22, arch_mat="Mat_RubberDark"):
    """Real tire + recessed 5-spoke metallic rim + dark wheel arch liner."""
    side = -1.0 if x < 0 else 1.0
    # Dark inner wheelhouse cavity
    objs.append(make_cyl(f"WheelWell_{x:.1f}_{y:.1f}", wheel_r + 0.055, wheel_r + 0.055, tire_w + 0.08, 14,
                         (x - side * 0.06, y, wheel_r + 0.03), (0, math.pi * 0.5, 0), mat=arch_mat))
    # Tire (bottom touches exact Z=0.0!)
    objs.append(make_cyl(f"Tire_{x:.1f}_{y:.1f}", wheel_r, wheel_r, tire_w, 16,
                         (x, y, wheel_r), (0, math.pi * 0.5, 0), mat="Mat_RubberDark"))
    # Outer metallic rim + center hub + 5 spokes
    rim_x = x + side * (tire_w * 0.44)
    objs.append(make_cyl(f"Rim_{x:.1f}_{y:.1f}", wheel_r * 0.62, wheel_r * 0.62, 0.05, 14,
                         (rim_x, y, wheel_r), (0, math.pi * 0.5, 0), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl(f"Hub_{x:.1f}_{y:.1f}", wheel_r * 0.20, wheel_r * 0.20, 0.07, 10,
                         (rim_x + side * 0.01, y, wheel_r), (0, math.pi * 0.5, 0), mat="Mat_MetalDark"))
    for k in range(5):
        ang = k * (2.0 * math.pi / 5.0)
        sy = y + math.cos(ang) * (wheel_r * 0.36)
        sz = wheel_r + math.sin(ang) * (wheel_r * 0.36)
        objs.append(make_box(f"Spoke_{k}_{x:.1f}_{y:.1f}", (0.04, wheel_r * 0.48, 0.045),
                             (rim_x + side * 0.015, sy, sz), (ang, 0, 0), mat="Mat_Trim_Zinc"))


def add_common_car_details(objs, w, length, y_front, y_rear, z_bumper, z_belt,
                           wheel_r, y_front_axle, y_rear_axle,
                           paint_mat="Slot_CarPaint", mirror_y=-0.55, mirror_z=0.98,
                           plate_z_f=0.46, plate_z_r=0.58):
    """Adds bumpers, grille, headlights, taillights, mirrors, door handles, wheel arches & EU-D license plates."""
    hx = w * 0.5
    # 4 Wheels
    for sx in (-1, 1):
        for ay in (y_front_axle, y_rear_axle):
            add_wheel_assembly(objs, sx * (hx - 0.11), ay, wheel_r=wheel_r, tire_w=0.22)
            # Subtle fender flare arch trim
            objs.append(make_box(f"FenderLip_{sx}_{ay:.1f}", (0.07, wheel_r * 2.1, 0.06),
                                 (sx * (hx - 0.01), ay, wheel_r * 2.04), mat="Mat_RubberDark", bevel=0.015))

    # Front & rear sculpted bumpers + side skirts
    objs.append(make_box("BumperFront", (w + 0.02, 0.22, 0.26), (0, y_front + 0.04, z_bumper), mat="Mat_RubberDark", bevel=0.04))
    objs.append(make_box("BumperRear", (w + 0.02, 0.22, 0.28), (0, y_rear - 0.04, z_bumper + 0.02), mat="Mat_RubberDark", bevel=0.04))
    for sx in (-1, 1):
        objs.append(make_box(f"SideSkirt_{sx}", (0.08, abs(y_rear_axle - y_front_axle) - wheel_r * 2.2, 0.12),
                             (sx * (hx - 0.03), 0.5 * (y_front_axle + y_rear_axle), z_bumper - 0.05), mat="Mat_RubberDark"))

    # Radiator grille + headlights (front = -Y)
    objs.append(make_box("Grille", (w * 0.44, 0.08, 0.22), (0, y_front + 0.02, z_bumper + 0.26), mat="Mat_MetalDark", bevel=0.015))
    for sx in (-1, 1):
        objs.append(make_box(f"Headlight_{sx}", (0.34, 0.10, 0.16), (sx * (hx - 0.28), y_front + 0.03, z_bumper + 0.30), mat="Mat_AmberEmissive", bevel=0.02))
        objs.append(make_box(f"Taillight_{sx}", (0.34, 0.10, 0.18), (sx * (hx - 0.26), y_rear - 0.03, z_bumper + 0.36), mat="Mat_MedicalRed", bevel=0.02))
        # Side mirrors
        objs.append(make_box(f"MirrorArm_{sx}", (0.12, 0.06, 0.05), (sx * (hx + 0.02), mirror_y, mirror_z), mat="Mat_MetalDark"))
        objs.append(make_box(f"MirrorCap_{sx}", (0.14, 0.11, 0.10), (sx * (hx + 0.10), mirror_y + 0.02, mirror_z + 0.02), mat=paint_mat, bevel=0.025))
        # Door handles
        objs.append(make_box(f"HandleF_{sx}", (0.04, 0.14, 0.035), (sx * (hx + 0.01), mirror_y + 0.55, z_belt - 0.06), mat="Mat_MetalDark"))

    # Front & Rear EU-D License Plates (UV mapped to Tile (1,2) of T_StreetSigns_DE_Atlas!)
    pf = make_box("PlateFront", (0.52, 0.025, 0.115), (0, y_front - 0.075, plate_z_f), mat="Mat_StreetSigns_DE_Atlas")
    apply_atlas_uv_y(pf, 0.506, 0.130, 0.992, 0.244, flip_x=False)
    objs.append(pf)

    pr = make_box("PlateRear", (0.52, 0.025, 0.115), (0, y_rear + 0.075, plate_z_r), mat="Mat_StreetSigns_DE_Atlas")
    apply_atlas_uv_y(pr, 0.506, 0.130, 0.992, 0.244, flip_x=True)
    objs.append(pr)


def export_vehicle(objs, out_dir, name):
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
    # Ground lowest point to exact Z=0.0 and center XY at (0,0)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    min_z = min(v.co.z for v in active.data.vertices)
    for v in active.data.vertices:
        v.co.z -= min_z
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')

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
    print(f"[V3 VEH] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | polys={len(active.data.polygons)} | mats={len(active.data.materials)}")


# ===========================================================================
# 1 & 2. Hatchback (Golf / Corsa class) + _Ajar variant
# ===========================================================================
def build_hatchback(out_dir, ajar=False):
    clear_scene()
    objs = []
    w = 1.76
    # Side profile (y, z) — front is -Y (-2.04), rear is +Y (+2.04)
    lower_prof = [
        (-2.02, 0.28), (-2.04, 0.66), (-1.75, 0.84), (-1.05, 0.92),
        (1.65, 0.94), (2.02, 0.86), (2.04, 0.34), (1.72, 0.26), (-1.72, 0.26)
    ]
    cabin_prof = [
        (-1.02, 0.88), (-0.42, 1.46), (1.18, 1.46), (1.82, 0.90)
    ]
    objs.append(make_extruded_profile("BodyLower", lower_prof, w, top_taper_x=0.06, mat="Slot_CarPaint", bevel=0.045))
    objs.append(make_extruded_profile("CabinShell", cabin_prof, w - 0.14, top_taper_x=0.22, mat="Slot_CarPaint", bevel=0.04))
    add_cabin_glazing(objs, cabin_prof, w - 0.14, cabin_taper_x=0.22, include_rear=True)
    # B-pillars & roof trim
    for sx in (-1, 1):
        objs.append(make_box(f"BPillar_{sx}", (0.06, 0.12, 0.50), (sx * (w * 0.5 - 0.14), 0.22, 1.16), mat="Mat_MetalDark"))

    if ajar:
        # Subtle 11° ajar driver door on left side (Blender +X -> Unity -X = European left driver side!)
        door_pivot = Vector((w * 0.5 - 0.02, -0.70, 0.72))
        ang = math.radians(-11.5)
        door_panel = make_box("AjarDoorLower", (0.09, 0.96, 0.64), (0, 0.48, 0), mat="Slot_CarPaint", bevel=0.02)
        door_frame = make_box("AjarDoorGlass", (0.06, 0.84, 0.44), (-0.06, 0.52, 0.52), (0, -0.22, 0), mat="Mat_WindowDark")
        for dpart in (door_panel, door_frame):
            dpart.location.rotate(Euler((0, 0, ang), 'XYZ'))
            dpart.location += door_pivot
            dpart.rotation_euler.z += ang
            objs.append(dpart)

    add_common_car_details(objs, w, 4.08, y_front=-2.04, y_rear=2.04, z_bumper=0.38, z_belt=0.90,
                           wheel_r=0.31, y_front_axle=-1.26, y_rear_axle=1.24, mirror_y=-0.68, mirror_z=0.96)
    export_vehicle(objs, out_dir, "Prop_Veh_Hatchback_V3_Ajar" if ajar else "Prop_Veh_Hatchback_V3")


# ===========================================================================
# 3. Sedan (German 3-box Limousine)
# ===========================================================================
def build_sedan(out_dir):
    clear_scene()
    objs = []
    w = 1.82
    lower_prof = [
        (-2.30, 0.27), (-2.32, 0.64), (-1.95, 0.83), (-1.05, 0.91),
        (1.35, 0.93), (2.22, 0.92), (2.30, 0.72), (2.28, 0.32), (1.92, 0.26), (-1.90, 0.26)
    ]
    cabin_prof = [
        (-1.00, 0.88), (-0.35, 1.44), (0.86, 1.44), (1.58, 0.92)
    ]
    objs.append(make_extruded_profile("BodyLower", lower_prof, w, top_taper_x=0.06, mat="Slot_CarPaint", bevel=0.045))
    objs.append(make_extruded_profile("CabinShell", cabin_prof, w - 0.14, top_taper_x=0.22, mat="Slot_CarPaint", bevel=0.04))
    add_cabin_glazing(objs, cabin_prof, w - 0.14, cabin_taper_x=0.22, include_rear=True)
    for sx in (-1, 1):
        objs.append(make_box(f"BPillar_{sx}", (0.06, 0.12, 0.48), (sx * (w * 0.5 - 0.14), 0.15, 1.15), mat="Mat_MetalDark"))

    add_common_car_details(objs, w, 4.62, y_front=-2.31, y_rear=2.30, z_bumper=0.38, z_belt=0.90,
                           wheel_r=0.32, y_front_axle=-1.42, y_rear_axle=1.36, mirror_y=-0.72, mirror_z=0.95)
    export_vehicle(objs, out_dir, "Prop_Veh_Sedan_V3")


# ===========================================================================
# 4. Kombi (European Station Wagon with Roof Rails)
# ===========================================================================
def build_kombi(out_dir):
    clear_scene()
    objs = []
    w = 1.82
    lower_prof = [
        (-2.36, 0.27), (-2.38, 0.65), (-1.98, 0.84), (-1.05, 0.92),
        (2.15, 0.95), (2.36, 0.84), (2.34, 0.33), (1.96, 0.26), (-1.95, 0.26)
    ]
    cabin_prof = [
        (-1.02, 0.88), (-0.36, 1.48), (1.76, 1.46), (2.26, 0.92)
    ]
    objs.append(make_extruded_profile("BodyLower", lower_prof, w, top_taper_x=0.06, mat="Slot_CarPaint", bevel=0.045))
    objs.append(make_extruded_profile("CabinShell", cabin_prof, w - 0.14, top_taper_x=0.20, mat="Slot_CarPaint", bevel=0.04))
    add_cabin_glazing(objs, cabin_prof, w - 0.14, cabin_taper_x=0.20, include_rear=True)
    # Roof rails (classic German Kombi silhouette!)
    for sx in (-1, 1):
        objs.append(make_box(f"RoofRail_{sx}", (0.045, 2.05, 0.045), (sx * 0.56, 0.68, 1.53), mat="Mat_MetalDark"))
        objs.append(make_box(f"BPillar_{sx}", (0.06, 0.12, 0.50), (sx * (w * 0.5 - 0.14), 0.12, 1.18), mat="Mat_MetalDark"))
        objs.append(make_box(f"CPillar_{sx}", (0.06, 0.14, 0.50), (sx * (w * 0.5 - 0.14), 1.05, 1.18), mat="Mat_MetalDark"))

    add_common_car_details(objs, w, 4.74, y_front=-2.37, y_rear=2.36, z_bumper=0.38, z_belt=0.91,
                           wheel_r=0.32, y_front_axle=-1.46, y_rear_axle=1.42, mirror_y=-0.72, mirror_z=0.96)
    export_vehicle(objs, out_dir, "Prop_Veh_Kombi_V3")


# ===========================================================================
# 5. SUV (European Crossover / Geländewagen)
# ===========================================================================
def build_suv(out_dir):
    clear_scene()
    objs = []
    w = 1.90
    lower_prof = [
        (-2.24, 0.36), (-2.26, 0.78), (-1.92, 0.98), (-1.02, 1.05),
        (2.02, 1.07), (2.24, 0.96), (2.22, 0.40), (1.88, 0.34), (-1.88, 0.34)
    ]
    cabin_prof = [
        (-0.98, 1.02), (-0.42, 1.69), (1.66, 1.68), (2.14, 1.04)
    ]
    objs.append(make_extruded_profile("BodyLower", lower_prof, w, top_taper_x=0.06, mat="Slot_CarPaint", bevel=0.05))
    objs.append(make_extruded_profile("CabinShell", cabin_prof, w - 0.14, top_taper_x=0.20, mat="Slot_CarPaint", bevel=0.045))
    add_cabin_glazing(objs, cabin_prof, w - 0.14, cabin_taper_x=0.20, include_rear=True)
    for sx in (-1, 1):
        objs.append(make_box(f"RoofRail_{sx}", (0.055, 1.95, 0.055), (sx * 0.60, 0.58, 1.74), mat="Mat_Trim_Zinc"))
        objs.append(make_box(f"BPillar_{sx}", (0.06, 0.13, 0.56), (sx * (w * 0.5 - 0.14), 0.16, 1.32), mat="Mat_MetalDark"))

    add_common_car_details(objs, w, 4.52, y_front=-2.25, y_rear=2.24, z_bumper=0.46, z_belt=1.04,
                           wheel_r=0.38, y_front_axle=-1.38, y_rear_axle=1.34, mirror_y=-0.68, mirror_z=1.10,
                           plate_z_f=0.52, plate_z_r=0.66)
    export_vehicle(objs, out_dir, "Prop_Veh_SUV_V3")


# ===========================================================================
# 6. Delivery Van (Sprinter / Transporter)
# ===========================================================================
def build_delivery_van(out_dir):
    clear_scene()
    objs = []
    w = 2.02
    body_prof = [
        (-2.60, 0.34), (-2.62, 0.92), (-2.12, 1.24), (-1.45, 2.34),
        (2.42, 2.36), (2.60, 2.20), (2.62, 0.40), (2.25, 0.34), (-2.25, 0.34)
    ]
    objs.append(make_extruded_profile("VanBody", body_prof, w, top_taper_x=0.12, mat="Slot_CarPaint", bevel=0.05))
    # Flush-proud front windshield + front cab side windows (solid cargo sides!)
    van_cab_ref = [(-2.12, 1.24), (-1.45, 2.34), (-0.50, 2.34), (-0.50, 1.24)]
    add_cabin_glazing(objs, van_cab_ref, w - 0.04, cabin_taper_x=0.10, include_rear=False)
    # Side sliding door seam + rear double-door handles + side molding strip
    for sx in (-1, 1):
        objs.append(make_box(f"SideRubStrip_{sx}", (0.06, 3.85, 0.14), (sx * (w * 0.5 - 0.01), 0.32, 0.68), mat="Mat_RubberDark"))
    objs.append(make_box("RearDoorSeam", (0.04, 0.06, 1.65), (0.0, 2.61, 1.28), mat="Mat_MetalDark"))

    add_common_car_details(objs, w, 5.25, y_front=-2.61, y_rear=2.61, z_bumper=0.44, z_belt=1.18,
                           wheel_r=0.37, y_front_axle=-1.68, y_rear_axle=1.55, mirror_y=-1.45, mirror_z=1.34,
                           plate_z_f=0.48, plate_z_r=0.62)
    export_vehicle(objs, out_dir, "Prop_Veh_DeliveryVan_V3")


# ===========================================================================
# 7. German Ambulance RTW (Rettungswagen / Quarantine Medical Transporter)
# ===========================================================================
def build_ambulance_rtw(out_dir):
    clear_scene()
    objs = []
    w_cab = 2.02
    w_box = 2.14
    # Front cab (white paint)
    cab_prof = [
        (-2.70, 0.36), (-2.72, 0.95), (-2.22, 1.28), (-1.52, 2.38),
        (-0.55, 2.38), (-0.55, 0.36), (-2.30, 0.36)
    ]
    objs.append(make_extruded_profile("RTW_Cab", cab_prof, w_cab, top_taper_x=0.10, mat="Mat_CarBodyWhite", bevel=0.045))
    rtw_cab_ref = [(-2.22, 1.28), (-1.52, 2.38), (-0.62, 2.38), (-0.62, 1.28)]
    add_cabin_glazing(objs, rtw_cab_ref, w_cab - 0.04, cabin_taper_x=0.09, include_rear=False)

    # Rear box-body patient module (Kofferaufbau — iconic German RTW silhouette!)
    objs.append(make_box("RTW_Box", (w_box, 3.30, 2.12), (0, 1.06, 1.56), mat="Mat_CarBodyWhite", bevel=0.05))
    # High-visibility rescue red stripe wrap around box + cab hood accent
    objs.append(make_box("RTW_StripeBox", (w_box + 0.03, 3.32, 0.38), (0, 1.06, 1.18), mat="Mat_CarBodyRescueRed"))
    objs.append(make_box("RTW_StripeHood", (w_cab - 0.25, 0.55, 0.06), (0, -2.35, 1.18), (0.35, 0, 0), mat="Mat_CarBodyRescueRed"))
    # Side & rear frosted medical windows + Red Cross markings
    for sx in (-1, 1):
        objs.append(make_box(f"RTW_SideWin_{sx}", (0.05, 0.95, 0.56), (sx * (w_box * 0.5 + 0.01), 0.35, 1.88), mat="Mat_WindowDark"))
        objs.append(make_box(f"RTW_CrossH_{sx}", (0.04, 0.72, 0.22), (sx * (w_box * 0.5 + 0.02), 1.65, 1.88), mat="Mat_EmissiveRedCross"))
        objs.append(make_box(f"RTW_CrossV_{sx}", (0.04, 0.22, 0.72), (sx * (w_box * 0.5 + 0.02), 1.65, 1.88), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("RTW_RearCrossH", (0.72, 0.04, 0.22), (0, 2.72, 1.92), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("RTW_RearCrossV", (0.22, 0.04, 0.72), (0, 2.72, 1.92), mat="Mat_EmissiveRedCross"))
    # Roof aero fairing + emergency lightbar (front & rear) + rear step bumper
    objs.append(make_box("RTW_LightbarF", (1.62, 0.28, 0.18), (0, -1.25, 2.52), mat="Mat_MetalDark", bevel=0.03))
    for sx in (-0.56, 0.56):
        objs.append(make_box(f"RTW_BeaconF_{sx}", (0.42, 0.26, 0.16), (sx, -1.25, 2.55), mat="Mat_AmberEmissive", bevel=0.02))
    objs.append(make_box("RTW_RearStep", (1.92, 0.28, 0.12), (0, 2.80, 0.42), mat="Mat_Trim_Zinc"))

    add_common_car_details(objs, w_cab, 5.45, y_front=-2.71, y_rear=2.71, z_bumper=0.45, z_belt=1.22,
                           wheel_r=0.38, y_front_axle=-1.75, y_rear_axle=1.55,
                           paint_mat="Mat_CarBodyWhite", mirror_y=-1.52, mirror_z=1.38,
                           plate_z_f=0.50, plate_z_r=0.68)
    export_vehicle(objs, out_dir, "Prop_Veh_AmbulanceRTW_V3")


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else os.path.abspath("Assets/_Project/Art/Models/Environment/V3/Vehicles")
    os.makedirs(out_dir, exist_ok=True)
    print(f"[ZSE BLENDER v3] Building 7 European v3 vehicle FBXs -> {out_dir}")
    build_hatchback(out_dir, ajar=False)
    build_hatchback(out_dir, ajar=True)
    build_sedan(out_dir)
    build_kombi(out_dir)
    build_suv(out_dir)
    build_delivery_van(out_dir)
    build_ambulance_rtw(out_dir)
    print("[ZSE BLENDER v3] All v3 vehicles exported cleanly!")


if __name__ == "__main__":
    main()
