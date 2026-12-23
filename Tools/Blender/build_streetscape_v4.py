"""
ZSE Map-Pipeline v4 — Single-Owner Blender 5.0 Exterior Streetscape, Quarantine & Storytelling Props
Replaces legacy build_streetscape_details_v3.py (deleted in same step).

Exports 20 high-detail props to Assets/_Project/Art/Models/Environment/V3/Streetscape/:
  A) 9 Map02-compatible upgrades (exact existing FBX names preserved!):
     1. Prop_BusStopShelter_V3         (curved glass roof, slatted wood bench, timetable vitrine, H-sign)
     2. Prop_TrafficSign_Vorfahrt_V3   (diamond StVO 306 plate, galv pole, clamps)
     3. Prop_TrafficSign_Tempo30_V3    (circular StVO 274-30 plate, galv pole, clamps)
     4. Prop_TrafficSign_Stopp_V3      (octagonal StVO 206 plate, galv pole, clamps)
     5. Prop_TrafficSign_Ortseingang_V3(twin-pole StVO 310 town-entry sign)
     6. Prop_Mailbox_V3                (yellow German Briefkasten, rain hood, flap, timetable)
     7. Prop_TrashBinEnclosure_V3      (Audit Check L: Mat_PrecastConcrete_Box + Mat_TrashBox_DoorWood!)
     8. Prop_BikeRack_V3               (5 smooth bent tubular U-hoops + anchor flanges)
     9. Prop_WarningBarrier_V3         (StVO 605 red-white beacon, rubber base, amber lamp)

  B) 11 NEW v4 Storytelling, Commercial, Quarantine & Camp Props (Mat_Props_Ext_V4 + 2K Cycles Atlas!):
    10. Prop_ShoppingCart_V4           (open wire basket, red grip & child-seat flap, 4 casters)
    11. Prop_Dumpster_V4               (1100L green bin, ribs, wheels, 1 lid ajar + cardboard)
    12. Prop_ChainlinkFence_4m_V4      (concrete feet, open diamond lattice, Y-barbed-wire crown)
    13. Prop_FloodlightTower_V4        (tripod outriggers, cable reel, telescoping mast, twin lamps)
    14. Prop_Generator_V4              (tubular roll-cage, red fuel tank, exhaust, control panel)
    15. Prop_TriageTent_V4             (walkable 4x4m DRK tent, scissor trusses, red cross, rolled flaps)
    16. Prop_MedicalStretcher_V4       (folding X-frame gurney, wheels, straps, headrest)
    17. Prop_OilDrumCluster_V4         (3 ribbed 200L drums: red/olive/blue, 1 tipped!)
    18. Prop_TireStack_V4              (3 stacked sculpted tires + 1 leaning)
    19. Prop_EvacLuggage_V4            (rolling suitcase, duffel bag, open moving box)
    20. Prop_CampTent_V4               (dome tent + poles, stone campfire ring + logs, crate)

Coordinate Contract:
  - Pivot: exact (0, 0, 0) on ground center (min Z == 0.0).
  - Front: Blender -Y -> Unity +Z (axis_forward='-Z', axis_up='Y', bake_space_transform=True).
  - Blender 5.0: ALWAYS pass explicit profile=0.5 to bmesh.ops.bevel(...)!

Run via:
  blender --background --python Tools/Blender/build_streetscape_v4.py -- --all --lookdev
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

DEFAULT_OUT = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "V3", "Streetscape")
MAT_ATLAS = "Mat_Props_Ext_V4"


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


def _finalize_uv(obj, mat, tile=None, uv_scale=0.6):
    assign_mat(obj, mat)
    if tile is not None and mat == MAT_ATLAS:
        baker.apply_box_atlas_uv(obj, baker.EXT_TILES, tile)
    else:
        apply_box_uv(obj, uv_scale)


def _set_smooth(obj, smooth=False):
    for p in obj.data.polygons:
        p.use_smooth = smooth


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", bevel=0.0, segs=2, uv_scale=0.6, tile=None, smooth=False):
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


def make_cyl(name, r1, depth, segs=16, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Trim_Zinc", r2=None, uv_scale=0.8, tile=None, smooth=True):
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
    _finalize_uv(obj, mat, tile=tile, uv_scale=uv_scale)
    # Keep side walls smooth while keeping flat 90-deg end-caps crisp (zero balloon shading!)
    for p in obj.data.polygons:
        p.use_smooth = smooth and (abs(p.normal.z) < 0.72)
    return obj


def make_tube_path(name, points, radius=0.022, segs=10, mat="Mat_Trim_Zinc", tile=None, closed=False, smooth=True):
    """Builds a smooth tubular pipe mesh along a 3D polyline using parallel-transport frames."""
    pts = [Vector(p) for p in points]
    n_pts = len(pts)
    if n_pts < 2:
        return None
    bm = bmesh.new()
    rings = []
    prev_n = None
    for i, p in enumerate(pts):
        if closed:
            t = (pts[(i + 1) % n_pts] - pts[(i - 1) % n_pts]).normalized()
        elif i == 0:
            t = (pts[1] - pts[0]).normalized()
        elif i == n_pts - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t = ((pts[i + 1] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized())
            if t.length < 1e-5:
                t = (pts[i + 1] - pts[i]).normalized()
            else:
                t.normalize()
        if prev_n is None:
            ref = Vector((0, 0, 1)) if abs(t.z) < 0.85 else Vector((1, 0, 0))
            n_vec = t.cross(ref).normalized()
        else:
            n_vec = prev_n - t * prev_n.dot(t)
            if n_vec.length < 1e-5:
                ref = Vector((0, 0, 1)) if abs(t.z) < 0.85 else Vector((1, 0, 0))
                n_vec = t.cross(ref).normalized()
            else:
                n_vec.normalize()
        b_vec = t.cross(n_vec).normalized()
        prev_n = n_vec
        ring = []
        for s in range(segs):
            ang = 2.0 * math.pi * s / segs
            offset = (n_vec * math.cos(ang) + b_vec * math.sin(ang)) * radius
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)

    count = n_pts if closed else n_pts - 1
    for i in range(count):
        r0 = rings[i]
        r1 = rings[(i + 1) % n_pts]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    if not closed:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    _finalize_uv(obj, mat, tile=tile, uv_scale=1.2)
    _set_smooth(obj, smooth)
    return obj


def make_rod_between(name, p0, p1, radius=0.015, segs=8, mat=MAT_ATLAS, tile="GALV_STEEL"):
    return make_tube_path(name, [p0, p1], radius=radius, segs=segs, mat=mat, tile=tile, smooth=True)


def make_torus_tire(name, outer_r=0.32, width=0.20, inner_r=0.18, segs_maj=20, loc=(0, 0, 0), rot=(0, 0, 0), mat=MAT_ATLAS, tile="RUBBER_TIRE"):
    """Sculpted tire torus with flat tread band & beveled sidewalls."""
    bm = bmesh.new()
    hw = width * 0.5
    # 8-point tire cross-section profile (r, y_axial)
    r_mid = 0.5 * (outer_r + inner_r)
    prof = [
        (inner_r, -hw * 0.72),
        (r_mid, -hw),
        (outer_r * 0.96, -hw * 0.88),
        (outer_r, -hw * 0.62),
        (outer_r, hw * 0.62),
        (outer_r * 0.96, hw * 0.88),
        (r_mid, hw),
        (inner_r, hw * 0.72),
    ]
    rings = []
    for i in range(segs_maj):
        ang = 2.0 * math.pi * i / segs_maj
        ca, sa = math.cos(ang), math.sin(ang)
        ring = [bm.verts.new((pr * ca, py, pr * sa)) for pr, py in prof]
        rings.append(ring)
    np_ = len(prof)
    for i in range(segs_maj):
        r0 = rings[i]
        r1 = rings[(i + 1) % segs_maj]
        for k in range(np_):
            kn = (k + 1) % np_
            bm.faces.new((r0[k], r1[k], r1[kn], r0[kn]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    _finalize_uv(obj, mat, tile=tile, uv_scale=1.5)
    _set_smooth(obj, True)
    return obj


def make_shaped_plate(name, shape, w, h, thick, loc, mat, u0, v0, u1, v1, backing=False):
    """Creates authentic shaped StVO traffic sign geometry facing -Y."""
    bm = bmesh.new()
    hw, hh = w * 0.5, h * 0.5
    if shape == "diamond":
        pts2 = [(0, -hh), (hw, 0), (0, hh), (-hw, 0)]
    elif shape == "circle":
        pts2 = [(hw * math.cos(2 * math.pi * i / 24), hh * math.sin(2 * math.pi * i / 24)) for i in range(24)]
    elif shape == "octagon":
        c = 0.4142
        pts2 = [
            (-hw * c, -hh), (hw * c, -hh), (hw, -hh * c), (hw, hh * c),
            (hw * c, hh), (-hw * c, hh), (-hw, hh * c), (-hw, -hh * c),
        ]
    else:
        pts2 = [(-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh)]

    hy = thick * 0.5
    front = [bm.verts.new((px, -hy, pz)) for px, pz in pts2]
    back = [bm.verts.new((px, hy, pz)) for px, pz in pts2]
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    n = len(pts2)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((front[i], back[i], back[j], front[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    assign_mat(obj, mat)
    if backing:
        apply_box_uv(obj, 1.0)
    else:
        apply_atlas_uv_y(obj, u0, v0, u1, v1, flip_x=False)
    _set_smooth(obj, False)
    return obj


def _ground_and_export(objs, out_dir, name):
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

    # Guarantee exact grounding at min Z == 0.0
    if active.data.vertices:
        min_z = min(v.co.z for v in active.data.vertices)
        if abs(min_z) > 1e-4:
            for v in active.data.vertices:
                v.co.z -= min_z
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
    print(f"[V4 STREET] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | tris={tris} | mats={len(active.data.materials)}")


# ---------------------------------------------------------------------------
# A) 9 MAP02-COMPATIBLE UPGRADED STREETSCAPE PROPS
# ---------------------------------------------------------------------------

def build_bus_stop_shelter(out_dir):
    clear_scene()
    objs = []
    w, d, h = 3.50, 1.56, 2.38
    hx, hy = w * 0.5, d * 0.5

    # Beveled sidewalk concrete slab
    objs.append(make_box("BaseSlab", (w + 0.24, d + 0.24, 0.09), (0, 0, 0.045), mat="Mat_SidewalkConcrete", bevel=0.02))

    # Rear & side steel box columns with bolted anchor plates
    rear_xs = (-hx + 0.09, -0.58, 0.58, hx - 0.09)
    for px in rear_xs:
        objs.append(make_box(f"PostRear_{px:.2f}", (0.085, 0.085, h), (px, hy - 0.08, h * 0.5 + 0.08), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_box(f"PlateRear_{px:.2f}", (0.18, 0.18, 0.025), (px, hy - 0.08, 0.10), mat="Mat_Trim_Zinc", bevel=0.004))
    for sx in (-1, 1):
        cx = sx * (hx - 0.09)
        objs.append(make_box(f"PostSide_{sx}", (0.085, 0.085, h - 0.10), (cx, -hy + 0.16, h * 0.5 + 0.03), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_box(f"PlateSide_{sx}", (0.18, 0.18, 0.025), (cx, -hy + 0.16, 0.10), mat="Mat_Trim_Zinc", bevel=0.004))
        # Side frame rails & windbreak glass
        objs.append(make_box(f"SideRailTop_{sx}", (0.07, d - 0.24, 0.06), (cx, 0.04, h - 0.06), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_box(f"SideRailBot_{sx}", (0.07, d - 0.24, 0.06), (cx, 0.04, 0.26), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_box(f"SideGlass_{sx}", (0.025, d - 0.34, h - 0.38), (cx, 0.04, 1.30), mat="Mat_WindowDark"))

    # Rear top/bottom rails & 3-bay tempered glass panels
    objs.append(make_box("RearRailTop", (w - 0.12, 0.075, 0.07), (0, hy - 0.08, h + 0.05), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box("RearRailBot", (w - 0.12, 0.075, 0.07), (0, hy - 0.08, 0.26), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box("RearKickRail", (w - 0.20, 0.04, 0.05), (0, hy - 0.15, 0.42), mat="Mat_Trim_Zinc", bevel=0.004))
    for bay_x in (-1.12, 0.0, 1.12):
        objs.append(make_box(f"RearGlass_{bay_x:.2f}", (1.04, 0.025, h - 0.32), (bay_x, hy - 0.08, 1.31), mat="Mat_WindowDark"))

    # Barrel-vaulted curved roof arches (steel ribs + curved translucent roof panes + front rain gutter)
    arch_segs = 9
    arch_y0, arch_y1 = -hy - 0.24, hy + 0.18
    arch_pts = []
    for k in range(arch_segs + 1):
        t = k / arch_segs
        ay = arch_y0 + t * (arch_y1 - arch_y0)
        az = h + 0.05 + 0.26 * math.sin(t * math.pi)
        arch_pts.append((0.0, ay, az))
    for rx in rear_xs:
        pts = [(rx, p[1], p[2]) for p in arch_pts]
        objs.append(make_tube_path(f"RoofRib_{rx:.2f}", pts, radius=0.036, segs=8, mat="Mat_MetalDark"))
    for k in range(arch_segs):
        p0, p1 = Vector(arch_pts[k]), Vector(arch_pts[k + 1])
        mid = (p0 + p1) * 0.5
        dy, dz = p1.y - p0.y, p1.z - p0.z
        seg_len = math.hypot(dy, dz) + 0.015
        ang = math.atan2(dz, dy)
        objs.append(make_box(f"RoofGlass_{k}", (w + 0.26, seg_len, 0.03), (0, mid.y, mid.z + 0.028), (ang, 0, 0), mat="Mat_WindowDark"))
    # Front aluminum rain gutter + rear fascia
    objs.append(make_box("RoofGutterF", (w + 0.34, 0.09, 0.075), (0, arch_y0, h + 0.03), mat="Mat_Trim_Zinc", bevel=0.01))
    objs.append(make_box("RoofFasciaB", (w + 0.34, 0.07, 0.08), (0, arch_y1, h + 0.04), mat="Mat_MetalDark", bevel=0.01))

    # Slatted timber waiting bench with curved steel brackets
    bench_x = -0.35
    for si in range(5):
        sy = hy - 0.54 + si * 0.085
        objs.append(make_box(f"BenchSeatSlat_{si}", (2.10, 0.068, 0.036), (bench_x, sy, 0.49), mat="Mat_Trim_WarmWood", bevel=0.006))
    for bi in range(3):
        sz = 0.64 + bi * 0.095
        objs.append(make_box(f"BenchBackSlat_{bi}", (2.10, 0.034, 0.072), (bench_x, hy - 0.22 + bi * 0.015, sz), (-0.16, 0, 0), mat="Mat_Trim_WarmWood", bevel=0.006))
    for lx in (bench_x - 0.88, bench_x, bench_x + 0.88):
        objs.append(make_box(f"BenchLeg_{lx:.2f}", (0.055, 0.06, 0.42), (lx, hy - 0.38, 0.28), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_box(f"BenchArm_{lx:.2f}", (0.055, 0.42, 0.045), (lx, hy - 0.38, 0.46), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_box(f"BenchBackSup_{lx:.2f}", (0.05, 0.05, 0.44), (lx, hy - 0.19, 0.68), (-0.16, 0, 0), mat="Mat_MetalDark", bevel=0.005))

    # Timetable display vitrine (aluminum frame + paper + thin glass cover)
    vx = 1.12
    objs.append(make_box("TimetableBack", (0.74, 0.07, 0.96), (vx, hy - 0.15, 1.44), mat="Mat_Trim_Zinc", bevel=0.008))
    objs.append(make_box("TimetablePaper", (0.62, 0.02, 0.82), (vx, hy - 0.19, 1.44), mat="Mat_Trim_WhitePVC"))
    objs.append(make_box("TimetableGlass", (0.66, 0.015, 0.86), (vx, hy - 0.205, 1.44), mat="Mat_WindowDark"))

    # Iconic German H-Haltestellenschild post on right front corner with clamps
    px_h = hx + 0.28
    py_h = -hy + 0.22
    objs.append(make_cyl("HPost", 0.036, 2.95, 14, (px_h, py_h, 1.51), mat="Mat_Trim_Zinc"))
    objs.append(make_cyl("HPostCap", 0.042, 0.03, 14, (px_h, py_h, 2.99), mat="Mat_MetalDark"))
    objs.append(make_box("HFoot", (0.18, 0.18, 0.06), (px_h, py_h, 0.06), mat="Mat_Concrete", bevel=0.01))
    objs.append(make_shaped_plate("HSignBack", "circle", 0.50, 0.50, 0.028, (px_h, py_h - 0.045, 2.66), "Mat_QuarantineYellow", 0, 0, 1, 1, backing=True))
    objs.append(make_shaped_plate("HSignFace", "circle", 0.44, 0.44, 0.016, (px_h, py_h - 0.062, 2.66), "Mat_StreetSigns_DE_Atlas", 0.635, 0.260, 0.865, 0.490))
    objs.append(make_box("HRoutePlate", (0.42, 0.022, 0.18), (px_h, py_h - 0.046, 2.22), mat="Mat_Trim_WhitePVC", bevel=0.004))
    for cz in (2.52, 2.80, 2.22):
        objs.append(make_cyl(f"HClamp_{cz:.2f}", 0.044, 0.035, 12, (px_h, py_h, cz), mat="Mat_MetalDark"))

    _ground_and_export(objs, out_dir, "Prop_BusStopShelter_V3")


def build_traffic_sign(out_dir, name, shape, u0, v0, u1, v1, twin_post=False, plate_w=0.66, plate_h=0.66):
    clear_scene()
    objs = []
    pole_h = 2.55 if not twin_post else 2.25
    xs = (-0.36, 0.36) if twin_post else (0.0,)
    for sx in xs:
        objs.append(make_box(f"Foot_{sx:.2f}", (0.18, 0.18, 0.09), (sx, 0, 0.045), mat="Mat_Concrete", bevel=0.015))
        objs.append(make_cyl(f"Collar_{sx:.2f}", 0.055, 0.04, 12, (sx, 0, 0.10), mat="Mat_MetalDark"))
        objs.append(make_cyl(f"Pole_{sx:.2f}", 0.032, pole_h, 14, (sx, 0, pole_h * 0.5 + 0.06), mat="Mat_Trim_Zinc"))
        objs.append(make_cyl(f"Cap_{sx:.2f}", 0.038, 0.03, 14, (sx, 0, pole_h + 0.065), mat="Mat_MetalDark"))

    sign_z = pole_h - 0.16 if not twin_post else pole_h - 0.28
    # Rear horizontal stiffening rails + pipe clamps
    for rz in (sign_z - plate_h * 0.22, sign_z + plate_h * 0.22):
        rail_w = plate_w * (0.86 if twin_post else 0.58)
        objs.append(make_box(f"StiffRail_{rz:.2f}", (rail_w, 0.025, 0.036), (0, -0.030, rz), mat="Mat_Trim_Zinc", bevel=0.004))
        for sx in xs:
            objs.append(make_cyl(f"Clamp_{sx:.2f}_{rz:.2f}", 0.044, 0.036, 12, (sx, 0, rz), mat="Mat_MetalDark"))

    # Authentic StVO shaped backing & front graphic plate
    objs.append(make_shaped_plate("SignBacking", shape, plate_w + 0.03, plate_h + 0.03, 0.022, (0, -0.048, sign_z), "Mat_Trim_Zinc", 0, 0, 1, 1, backing=True))
    objs.append(make_shaped_plate("SignFace", shape, plate_w, plate_h, 0.012, (0, -0.062, sign_z), "Mat_StreetSigns_DE_Atlas", u0, v0, u1, v1, backing=False))
    _ground_and_export(objs, out_dir, name)


def build_mailbox(out_dir):
    clear_scene()
    objs = []
    objs.append(make_box("StandFoot", (0.30, 0.30, 0.07), (0, 0, 0.035), mat="Mat_Concrete", bevel=0.018))
    objs.append(make_box("StandFlange", (0.16, 0.16, 0.025), (0, 0.03, 0.08), mat="Mat_MetalDark", bevel=0.005))
    objs.append(make_cyl("StandPost", 0.036, 1.02, 14, (0, 0.03, 0.58), mat="Mat_MetalDark"))
    objs.append(make_box("PostBracket", (0.28, 0.18, 0.06), (0, 0.02, 0.87), mat="Mat_MetalDark", bevel=0.008))

    # Main classic yellow Briefkasten corpus
    objs.append(make_box("BoxBody", (0.44, 0.34, 0.54), (0, -0.01, 1.15), mat="Mat_QuarantineYellow", bevel=0.024))
    # Overhanging sloped rain hood
    objs.append(make_box("BoxRoof", (0.50, 0.41, 0.055), (0, -0.03, 1.43), (0.12, 0, 0), mat="Mat_QuarantineYellow", bevel=0.014))
    objs.append(make_box("RoofTrim", (0.51, 0.42, 0.025), (0, -0.03, 1.46), (0.12, 0, 0), mat="Mat_MetalDark", bevel=0.006))
    # Recessed mail slot + angled hinged flap
    objs.append(make_box("SlotRecess", (0.32, 0.035, 0.058), (0, -0.172, 1.29), mat="Mat_MetalDark", bevel=0.004))
    objs.append(make_box("SlotFlap", (0.31, 0.018, 0.062), (0, -0.194, 1.30), (-0.34, 0, 0), mat="Mat_QuarantineYellow", bevel=0.004))
    # Pickup schedule frame + door seam + lock cylinder
    objs.append(make_box("LabelFrame", (0.29, 0.024, 0.16), (0, -0.176, 1.05), mat="Mat_MetalDark", bevel=0.004))
    objs.append(make_box("LabelPaper", (0.25, 0.016, 0.125), (0, -0.184, 1.05), mat="Mat_Trim_WhitePVC"))
    objs.append(make_box("SideLockPlate", (0.022, 0.05, 0.05), (0.22, -0.06, 1.08), mat="Mat_Trim_Zinc", bevel=0.004))
    _ground_and_export(objs, out_dir, "Prop_Mailbox_V3")


def build_trash_bin_enclosure(out_dir):
    """Audit Check L: MUST use Mat_PrecastConcrete_Box + Mat_TrashBox_DoorWood (ZERO Mat_Concrete!)."""
    clear_scene()
    objs = []
    w, d, h = 1.52, 0.86, 1.22
    # Chamfered precast concrete corpus (Waschbeton)
    objs.append(make_box("EnclBase", (w + 0.08, d + 0.08, 0.10), (0, 0, 0.05), mat="Mat_PrecastConcrete_Box", bevel=0.018, uv_scale=0.45))
    objs.append(make_box("EnclBack", (w, 0.085, h), (0, d * 0.5 - 0.042, h * 0.5 + 0.04), mat="Mat_PrecastConcrete_Box", bevel=0.012, uv_scale=0.45))
    for sx in (-1, 0, 1):
        objs.append(make_box(f"EnclWall_{sx}", (0.085, d, h), (sx * (w * 0.5 - 0.042), 0, h * 0.5 + 0.04), mat="Mat_PrecastConcrete_Box", bevel=0.012, uv_scale=0.45))
    # Rooftop integrated planter tray rim + soil bed
    objs.append(make_box("EnclTopSlab", (w + 0.10, d + 0.10, 0.07), (0, 0, h + 0.05), mat="Mat_PrecastConcrete_Box", bevel=0.015, uv_scale=0.45))
    for ry in (-d * 0.5 - 0.02, d * 0.5 + 0.02):
        objs.append(make_box(f"PlanterRimY_{ry:.2f}", (w + 0.12, 0.06, 0.10), (0, ry, h + 0.115), mat="Mat_PrecastConcrete_Box", bevel=0.010, uv_scale=0.45))
    for rx in (-w * 0.5 - 0.03, w * 0.5 + 0.03):
        objs.append(make_box(f"PlanterRimX_{rx:.2f}", (0.06, d + 0.10, 0.10), (rx, 0, h + 0.115), mat="Mat_PrecastConcrete_Box", bevel=0.010, uv_scale=0.45))
    objs.append(make_box("PlanterSoil", (w - 0.04, d - 0.04, 0.045), (0, 0, h + 0.10), mat="Mat_SoilDark", uv_scale=0.8))
    # Galvanized hollow drip-flashing rim framing top planter tray (leaves soil bed visible!)
    rim_z = h + 0.168
    objs.append(make_box("EnclZincTrimF", (w + 0.16, 0.08, 0.026), (0, -d * 0.5 - 0.025, rim_z), mat="Mat_Trim_Zinc", bevel=0.005))
    objs.append(make_box("EnclZincTrimB", (w + 0.16, 0.08, 0.026), (0, d * 0.5 + 0.025, rim_z), mat="Mat_Trim_Zinc", bevel=0.005))
    objs.append(make_box("EnclZincTrimL", (0.08, d + 0.12, 0.026), (-w * 0.5 - 0.035, 0, rim_z), mat="Mat_Trim_Zinc", bevel=0.005))
    objs.append(make_box("EnclZincTrimR", (0.08, d + 0.12, 0.026), (w * 0.5 + 0.035, 0, rim_z), mat="Mat_Trim_Zinc", bevel=0.005))

    # Twin 3D slatted timber doors with steel frames, ventilation gaps, strap hinges & latch handles
    for idx_d, bx in enumerate((-0.37, 0.37)):
        dw, dh = 0.63, h - 0.14
        dy = -d * 0.5 + 0.02
        cz = h * 0.5 + 0.04
        objs.append(make_box(f"DoorRecess_{idx_d}", (dw - 0.06, 0.02, dh - 0.06), (bx, dy + 0.028, cz), mat="Mat_MetalDark"))
        objs.append(make_box(f"DoorFrameL_{idx_d}", (0.038, 0.055, dh), (bx - dw * 0.5 + 0.019, dy, cz), mat="Mat_Trim_Zinc", bevel=0.005))
        objs.append(make_box(f"DoorFrameR_{idx_d}", (0.038, 0.055, dh), (bx + dw * 0.5 - 0.019, dy, cz), mat="Mat_Trim_Zinc", bevel=0.005))
        objs.append(make_box(f"DoorFrameT_{idx_d}", (dw, 0.055, 0.038), (bx, dy, cz + dh * 0.5 - 0.019), mat="Mat_Trim_Zinc", bevel=0.005))
        objs.append(make_box(f"DoorFrameB_{idx_d}", (dw, 0.055, 0.038), (bx, dy, cz - dh * 0.5 + 0.019), mat="Mat_Trim_Zinc", bevel=0.005))
        n_slats = 7
        slat_span = dh - 0.09
        for si in range(n_slats):
            sz = (cz - slat_span * 0.5) + (si + 0.5) * (slat_span / n_slats)
            objs.append(make_box(f"DoorSlat_{idx_d}_{si}", (dw - 0.08, 0.030, (slat_span / n_slats) - 0.020),
                                 (bx, dy - 0.014, sz), mat="Mat_TrashBox_DoorWood", bevel=0.006, uv_scale=0.85))
        handle_x = bx + (0.22 if idx_d == 0 else -0.22)
        hinge_x = bx + (-0.26 if idx_d == 0 else 0.26)
        objs.append(make_box(f"HandlePlate_{idx_d}", (0.052, 0.024, 0.16), (handle_x, dy - 0.030, 0.72), mat="Mat_MetalDark", bevel=0.004))
        objs.append(make_box(f"HandleGrip_{idx_d}", (0.028, 0.055, 0.115), (handle_x, dy - 0.055, 0.72), mat="Mat_Trim_Zinc", bevel=0.006))
        for hz in (0.30, 0.98):
            objs.append(make_box(f"Hinge_{idx_d}_{hz:.2f}", (0.10, 0.034, 0.042), (hinge_x, dy - 0.024, hz), mat="Mat_MetalDark", bevel=0.004))
    _ground_and_export(objs, out_dir, "Prop_TrashBinEnclosure_V3")


def build_bike_rack(out_dir):
    clear_scene()
    objs = []
    w = 2.28
    # Ground anchor base rails with end caps and anchor bolts
    for ry in (-0.33, 0.33):
        objs.append(make_box(f"BaseRail_{ry:.2f}", (w, 0.085, 0.028), (0, ry, 0.014), mat="Mat_Trim_Zinc", bevel=0.005))
        for bx in (-1.04, 0.0, 1.04):
            objs.append(make_cyl(f"Bolt_{ry:.2f}_{bx:.2f}", 0.014, 0.022, 6, (bx, ry, 0.032), mat="Mat_MetalDark", smooth=False))
    # 5 smoothly curved tubular U-hoops with gusset collars
    for i in range(5):
        hx = -0.92 + i * 0.46
        pts = [(hx, -0.30, 0.025), (hx, -0.30, 0.56)]
        for k in range(11):
            ang = math.pi * (1.0 - k / 10.0)
            pts.append((hx, 0.30 * math.cos(ang), 0.56 + 0.24 * math.sin(ang)))
        pts.append((hx, 0.30, 0.025))
        objs.append(make_tube_path(f"Hoop_{i}", pts, radius=0.024, segs=12, mat="Mat_Trim_Zinc"))
        for fy in (-0.30, 0.30):
            objs.append(make_cyl(f"Collar_{i}_{fy:.2f}", 0.042, 0.032, 12, (hx, fy, 0.038), mat="Mat_MetalDark"))
    _ground_and_export(objs, out_dir, "Prop_BikeRack_V3")


def build_warning_barrier(out_dir):
    clear_scene()
    objs = []
    # Molded rubber base with tapered profile & handle slots
    objs.append(make_box("HeavyBase", (0.44, 0.78, 0.115), (0, 0, 0.058), mat="Mat_RubberDark", bevel=0.026))
    objs.append(make_box("BaseStep", (0.34, 0.62, 0.055), (0, 0, 0.12), mat="Mat_RubberDark", bevel=0.015))
    objs.append(make_box("Socket", (0.14, 0.14, 0.09), (0, 0, 0.165), mat="Mat_MetalDark", bevel=0.008))
    # Board frame + 45-deg diagonal StVO 605 red-white striped faces (UV rotated cleanly so stripes stay bold & diagonal!)
    objs.append(make_box("BoardCore", (0.28, 0.046, 1.04), (0, 0, 0.68), mat="Mat_Trim_WhitePVC", bevel=0.008))

    def _map_bake_stripe(obj, flip_x=False):
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        uv = bm.loops.layers.uv.verify()
        xs = [v.co.x for v in bm.verts]
        zs = [v.co.z for v in bm.verts]
        min_x, max_x = min(xs), max(xs)
        min_z, max_z = min(zs), max(zs)
        sx = max(1e-4, max_x - min_x)
        sz = max(1e-4, max_z - min_z)
        u0, v0, u1, v1 = 0.51, 0.010, 0.99, 0.118
        for face in bm.faces:
            for loop in face.loops:
                # Map vertical board height (Z) along atlas U so diagonal bars stay bold 45 deg!
                along = (loop.vert.co.z - min_z) / sz
                across = (loop.vert.co.x - min_x) / sx
                if flip_x:
                    across = 1.0 - across
                loop[uv].uv = (u0 + along * (u1 - u0), v0 + across * (v1 - v0))
        bm.to_mesh(obj.data)
        bm.free()

    f_stripe = make_box("StripeFront", (0.25, 0.012, 0.99), (0, -0.028, 0.68), mat="Mat_StreetSigns_DE_Atlas")
    _map_bake_stripe(f_stripe, flip_x=False)
    objs.append(f_stripe)
    b_stripe = make_box("StripeBack", (0.25, 0.012, 0.99), (0, 0.028, 0.68), mat="Mat_StreetSigns_DE_Atlas")
    _map_bake_stripe(b_stripe, flip_x=True)
    objs.append(b_stripe)
    # Amber quarantine warning beacon lamp
    objs.append(make_box("LampBracket", (0.10, 0.08, 0.06), (0, 0, 1.22), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box("LampBody", (0.17, 0.11, 0.13), (0, 0, 1.28), mat="Mat_QuarantineYellow", bevel=0.018))
    objs.append(make_cyl("LampLens", 0.072, 0.12, 16, (0, 0, 1.38), (math.pi * 0.5, 0, 0), mat="Mat_AmberEmissive"))
    objs.append(make_cyl("LampRing", 0.080, 0.026, 16, (0, -0.056, 1.38), (math.pi * 0.5, 0, 0), mat="Mat_MetalDark"))
    _ground_and_export(objs, out_dir, "Prop_WarningBarrier_V3")


# ---------------------------------------------------------------------------
# B) 11 NEW V4 EXTERIOR / QUARANTINE / COMMERCIAL / CAMP PROPS
# ---------------------------------------------------------------------------

def build_shopping_cart(out_dir):
    clear_scene()
    objs = []
    # Undercarriage lower tubular frame + 4 swivel casters
    wheel_r = 0.055
    for sx in (-1, 1):
        objs.append(make_tube_path(f"BaseRail_{sx}", [
            (sx * 0.24, -0.44, 0.18), (sx * 0.27, 0.36, 0.18), (sx * 0.27, 0.42, 0.24),
        ], radius=0.015, segs=8, mat=MAT_ATLAS, tile="GALV_STEEL"))
        # Diagonal upright back strut up to handle
        objs.append(make_tube_path(f"BackStrut_{sx}", [
            (sx * 0.27, 0.36, 0.18), (sx * 0.28, 0.44, 0.96),
        ], radius=0.016, segs=8, mat=MAT_ATLAS, tile="GALV_STEEL"))
    objs.append(make_rod_between("BaseCrossF", (-0.24, -0.40, 0.18), (0.24, -0.40, 0.18), 0.014, 8, MAT_ATLAS, "GALV_STEEL"))
    objs.append(make_rod_between("BaseCrossB", (-0.27, 0.32, 0.18), (0.27, 0.32, 0.18), 0.014, 8, MAT_ATLAS, "GALV_STEEL"))
    for wy in (-0.36, 0.32):
        for sx in (-1, 1):
            wx = sx * (0.24 if wy < 0 else 0.26)
            objs.append(make_box(f"Fork_{sx}_{wy:.2f}", (0.04, 0.05, 0.10), (wx, wy, 0.12), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.005))
            objs.append(make_cyl(f"Wheel_{sx}_{wy:.2f}", wheel_r, 0.028, 14, (wx, wy + 0.01, wheel_r), (0, math.pi * 0.5, 0), MAT_ATLAS, tile="RUBBER_TIRE"))

    # Tapered open wire basket!
    z0, z1 = 0.42, 0.90
    levels = [
        (z0, 0.20, 0.24, -0.44, 0.34),
        (0.58, 0.22, 0.255, -0.47, 0.35),
        (0.74, 0.24, 0.27, -0.50, 0.36),
        (z1, 0.26, 0.285, -0.52, 0.37),
    ]
    for li, (zl, x_f, x_b, y_f, y_b) in enumerate(levels):
        r = 0.011 if li == 3 else 0.0065
        pts = [(-x_f, y_f, zl), (x_f, y_f, zl), (x_b, y_b, zl), (-x_b, y_b, zl)]
        objs.append(make_tube_path(f"BasketRing_{li}", pts, radius=r, segs=8, mat=MAT_ATLAS, tile="GALV_STEEL", closed=True))
    # Vertical side & front/back ribs
    for k in range(6):
        t = k / 5.0
        p0 = Vector((-0.20 - t * 0.04, -0.44 + t * 0.78, z0))
        p1 = Vector((-0.26 - t * 0.025, -0.52 + t * 0.89, z1))
        objs.append(make_rod_between(f"RibL_{k}", p0, p1, 0.0055, 6, MAT_ATLAS, "GALV_STEEL"))
        objs.append(make_rod_between(f"RibR_{k}", (-p0.x, p0.y, p0.z), (-p1.x, p1.y, p1.z), 0.0055, 6, MAT_ATLAS, "GALV_STEEL"))
    for k in range(5):
        t = k / 4.0
        xf0, xb0 = -0.20 + t * 0.40, -0.24 + t * 0.48
        xf1, xb1 = -0.26 + t * 0.52, -0.285 + t * 0.57
        objs.append(make_rod_between(f"RibF_{k}", (xf0, -0.44, z0), (xf1, -0.52, z1), 0.0055, 6, MAT_ATLAS, "GALV_STEEL"))
        objs.append(make_rod_between(f"RibB_{k}", (xb0, 0.34, z0), (xb1, 0.37, z1), 0.0055, 6, MAT_ATLAS, "GALV_STEEL"))
        objs.append(make_rod_between(f"BotWire_{k}", (xf0, -0.44, z0), (xb0, 0.34, z0), 0.0055, 6, MAT_ATLAS, "GALV_STEEL"))
    # Push handle with red plastic sleeve & folded child-seat flap
    objs.append(make_rod_between("HandleBar", (-0.28, 0.44, 0.96), (0.28, 0.44, 0.96), 0.022, 10, MAT_ATLAS, "DRUM_RED_RUST"))
    for sx in (-1, 1):
        objs.append(make_box(f"HandleCap_{sx}", (0.04, 0.055, 0.055), (sx * 0.285, 0.44, 0.96), mat=MAT_ATLAS, tile="DRUM_RED_RUST", bevel=0.008))
    objs.append(make_box("ChildSeatFlap", (0.42, 0.20, 0.022), (0, 0.22, 0.72), (0.18, 0, 0), mat=MAT_ATLAS, tile="DRUM_RED_RUST", bevel=0.006))
    _ground_and_export(objs, out_dir, "Prop_ShoppingCart_V4")


def build_dumpster(out_dir):
    clear_scene()
    objs = []
    # 1100L commercial municipal dumpster (1.36 x 1.06 x 1.32m)
    objs.append(make_box("BinBase", (1.32, 0.98, 0.08), (0, 0, 0.24), mat=MAT_ATLAS, tile="DUMPSTER_GREEN", bevel=0.015))
    # Hollow walls so ajar lid reveals dark interior!
    t = 0.05
    bh, bz = 0.92, 0.72
    objs.append(make_box("WallF", (1.36, t, bh), (0, -0.49, bz), mat=MAT_ATLAS, tile="DUMPSTER_GREEN", bevel=0.012))
    objs.append(make_box("WallB", (1.36, t, bh), (0, 0.49, bz), mat=MAT_ATLAS, tile="DUMPSTER_GREEN", bevel=0.012))
    objs.append(make_box("WallL", (t, 1.00, bh), (-0.66, 0, bz), mat=MAT_ATLAS, tile="DUMPSTER_GREEN", bevel=0.012))
    objs.append(make_box("WallR", (t, 1.00, bh), (0.66, 0, bz), mat=MAT_ATLAS, tile="DUMPSTER_GREEN", bevel=0.012))
    # Rolled steel top lip rim
    objs.append(make_box("RimF", (1.44, 0.09, 0.065), (0, -0.51, 1.18), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.01))
    objs.append(make_box("RimB", (1.44, 0.09, 0.065), (0, 0.51, 1.18), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.01))
    objs.append(make_box("RimL", (0.09, 1.08, 0.065), (-0.68, 0, 1.18), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.01))
    objs.append(make_box("RimR", (0.09, 1.08, 0.065), (0.68, 0, 1.18), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.01))
    # Side pressed reinforcing ribs & lifting trunnions
    for rz in (0.48, 0.72, 0.96):
        objs.append(make_box(f"RibF_{rz:.2f}", (1.26, 0.032, 0.045), (0, -0.525, rz), mat=MAT_ATLAS, tile="DUMPSTER_GREEN", bevel=0.008))
        objs.append(make_box(f"RibB_{rz:.2f}", (1.26, 0.032, 0.045), (0, 0.525, rz), mat=MAT_ATLAS, tile="DUMPSTER_GREEN", bevel=0.008))
    for sx in (-1, 1):
        objs.append(make_cyl(f"Trunnion_{sx}", 0.04, 0.14, 12, (sx * 0.73, 0.0, 0.88), (0, math.pi * 0.5, 0), MAT_ATLAS, tile="GALV_STEEL"))
        objs.append(make_box(f"HandleSide_{sx}", (0.04, 0.42, 0.04), (sx * 0.72, -0.10, 1.04), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.006))

    # 4 heavy industrial swivel wheels
    for wx in (-0.52, 0.52):
        for wy in (-0.36, 0.36):
            objs.append(make_box(f"WFork_{wx:.2f}_{wy:.2f}", (0.08, 0.09, 0.14), (wx, wy, 0.15), mat=MAT_ATLAS, tile="GALV_STEEL", bevel=0.006))
            objs.append(make_cyl(f"Wheel_{wx:.2f}_{wy:.2f}", 0.095, 0.055, 16, (wx, wy, 0.095), (0, math.pi * 0.5, 0), MAT_ATLAS, tile="RUBBER_TIRE"))

    # Twin ribbed plastic lids — left closed, right propped open at 28 deg!
    for side, ang in ((-1, 0.0), (1, -0.48)):
        cx = side * 0.335
        lid_piv = Vector((cx, 0.50, 1.21))
        lid = make_box(f"Lid_{side}", (0.65, 1.06, 0.07), (0, -0.53, 0.035), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.018)
        parts = [lid]
        for rx in (-0.20, 0.0, 0.20):
            parts.append(make_box(f"LidRib_{side}_{rx:.2f}", (0.045, 0.88, 0.035), (rx, -0.52, 0.075), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.008))
        rm = Euler((ang, 0, 0), "XYZ")
        for p in parts:
            v = p.location.copy()
            v.rotate(rm)
            p.location = lid_piv + v
            p.rotation_euler.x += ang
            objs.append(p)
    # Crumpled cardboard peeking inside right half
    objs.append(make_box("TrashCarton", (0.42, 0.44, 0.36), (0.30, -0.06, 1.08), (0.24, -0.18, 0.35), mat=MAT_ATLAS, tile="CARDBOARD_KRAFT", bevel=0.008))
    _ground_and_export(objs, out_dir, "Prop_Dumpster_V4")


def build_chainlink_fence_4m(out_dir):
    clear_scene()
    objs = []
    # Two heavy poured concrete Bauzaun foot blocks
    for fx in (-1.90, 1.90):
        objs.append(make_box(f"FootBlock_{fx:.1f}", (0.26, 0.64, 0.16), (fx, 0, 0.08), mat=MAT_ATLAS, tile="CONCRETE_BLOCK", bevel=0.02))
        objs.append(make_cyl(f"FootPipe_{fx:.1f}", 0.032, 0.12, 10, (fx, 0, 0.19), mat=MAT_ATLAS, tile="DARK_STEEL"))
    # 4m tubular perimeter frame (z=0.22..2.02)
    w, z0, z1 = 3.80, 0.22, 2.02
    hx = w * 0.5
    objs.append(make_cyl("PostL", 0.026, z1 - 0.14, 10, (-hx, 0, (z1 + 0.14) * 0.5), mat=MAT_ATLAS, tile="GALV_STEEL"))
    objs.append(make_cyl("PostR", 0.026, z1 - 0.14, 10, (hx, 0, (z1 + 0.14) * 0.5), mat=MAT_ATLAS, tile="GALV_STEEL"))
    objs.append(make_cyl("PostMid", 0.020, z1 - z0, 8, (0, 0, (z0 + z1) * 0.5), mat=MAT_ATLAS, tile="GALV_STEEL"))
    objs.append(make_rod_between("RailBot", (-hx, 0, z0), (hx, 0, z0), 0.022, 8, MAT_ATLAS, "GALV_STEEL"))
    objs.append(make_rod_between("RailTop", (-hx, 0, z1), (hx, 0, z1), 0.022, 8, MAT_ATLAS, "GALV_STEEL"))
    objs.append(make_rod_between("DiagL", (-hx, 0, z0), (0, 0, z1), 0.015, 6, MAT_ATLAS, "GALV_STEEL"))
    objs.append(make_rod_between("DiagR", (hx, 0, z0), (0, 0, z1), 0.015, 6, MAT_ATLAS, "GALV_STEEL"))
    # OPEN see-through diamond lattice wire mesh (so players see straight through!)
    for i in range(13):
        x0 = -hx + 0.06 + i * ((w - 0.12) / 12.0)
        objs.append(make_rod_between(f"MeshV_{i}", (x0, 0, z0), (x0, 0, z1), 0.005, 4, MAT_ATLAS, "GALV_STEEL"))
    for j in range(6):
        zj = z0 + 0.08 + j * ((z1 - z0 - 0.16) / 5.0)
        objs.append(make_rod_between(f"MeshH_{j}", (-hx, 0, zj), (hx, 0, zj), 0.005, 4, MAT_ATLAS, "GALV_STEEL"))
    # Angled Y-shaped barbed-wire crown extension arms + 3 taut wire strands
    for ax in (-hx, 0.0, hx):
        objs.append(make_rod_between(f"YArmF_{ax:.1f}", (ax, 0, z1), (ax, -0.24, z1 + 0.34), 0.016, 6, MAT_ATLAS, "DARK_STEEL"))
        objs.append(make_rod_between(f"YArmB_{ax:.1f}", (ax, 0, z1), (ax, 0.24, z1 + 0.34), 0.016, 6, MAT_ATLAS, "DARK_STEEL"))
    for s_idx, (wy, wz) in enumerate([(-0.10, z1 + 0.16), (-0.23, z1 + 0.33), (0.23, z1 + 0.33)]):
        objs.append(make_rod_between(f"BarbWire_{s_idx}", (-hx, wy, wz), (hx, wy, wz), 0.0045, 4, MAT_ATLAS, "DARK_STEEL"))
    _ground_and_export(objs, out_dir, "Prop_ChainlinkFence_4m_V4")


def build_floodlight_tower(out_dir):
    clear_scene()
    objs = []
    # 3 deployed tripod outrigger legs + leveling pads
    for i in range(3):
        ang = math.radians(i * 120.0 + 30.0)
        dx, dy = math.cos(ang), math.sin(ang)
        objs.append(make_rod_between(f"OutLeg_{i}", (dx * 0.12, dy * 0.12, 0.36), (dx * 0.88, dy * 0.88, 0.06), 0.030, 8, MAT_ATLAS, "SAFETY_YELLOW"))
        objs.append(make_rod_between(f"OutBrace_{i}", (dx * 0.08, dy * 0.08, 0.16), (dx * 0.52, dy * 0.52, 0.20), 0.018, 6, MAT_ATLAS, "DARK_STEEL"))
        objs.append(make_box(f"Pad_{i}", (0.16, 0.16, 0.045), (dx * 0.88, dy * 0.88, 0.022), (0, 0, ang), mat=MAT_ATLAS, tile="RUBBER_TIRE", bevel=0.008))

    # Central collar + cable reel drum at waist height
    objs.append(make_cyl("MastCollarBase", 0.13, 0.28, 14, (0, 0, 0.26), mat=MAT_ATLAS, tile="DARK_STEEL"))
    objs.append(make_cyl("ReelFlangeL", 0.18, 0.025, 16, (-0.18, -0.07, 0.52), (0, math.pi * 0.5, 0), MAT_ATLAS, tile="DRUM_RED_RUST"))
    objs.append(make_cyl("ReelFlangeR", 0.18, 0.025, 16, (-0.18, 0.07, 0.52), (0, math.pi * 0.5, 0), MAT_ATLAS, tile="DRUM_RED_RUST"))
    objs.append(make_cyl("ReelCore", 0.13, 0.12, 16, (-0.18, 0.0, 0.52), (0, math.pi * 0.5, 0), MAT_ATLAS, tile="RUBBER_TIRE"))
    objs.append(make_box("ReelBracket", (0.18, 0.06, 0.08), (-0.09, 0.0, 0.52), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.005))

    # 3-stage telescoping steel mast + locking knobs
    objs.append(make_cyl("MastStage1", 0.048, 1.35, 12, (0, 0, 0.90), mat=MAT_ATLAS, tile="GALV_STEEL"))
    objs.append(make_cyl("MastLock1", 0.062, 0.07, 12, (0, 0, 1.56), mat=MAT_ATLAS, tile="SAFETY_YELLOW"))
    objs.append(make_cyl("MastStage2", 0.036, 1.15, 12, (0, 0, 2.08), mat=MAT_ATLAS, tile="GALV_STEEL"))
    objs.append(make_cyl("MastLock2", 0.050, 0.06, 12, (0, 0, 2.64), mat=MAT_ATLAS, tile="SAFETY_YELLOW"))
    objs.append(make_cyl("MastStage3", 0.026, 0.86, 12, (0, 0, 3.04), mat=MAT_ATLAS, tile="GALV_STEEL"))

    # T-yoke crossbar + dual angled halogen floodlight heads
    objs.append(make_box("TYoke", (0.86, 0.07, 0.06), (0, 0, 3.46), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.008))
    for sx in (-0.34, 0.34):
        objs.append(make_box(f"LampBracket_{sx:.2f}", (0.34, 0.04, 0.22), (sx, 0, 3.58), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.006))
        objs.append(make_box(f"LampHead_{sx:.2f}", (0.32, 0.16, 0.24), (sx, -0.02, 3.64), (0.28, 0, sx * 0.18), mat=MAT_ATLAS, tile="SAFETY_YELLOW", bevel=0.015))
        objs.append(make_box(f"LampLens_{sx:.2f}", (0.26, 0.03, 0.18), (sx, -0.10, 3.62), (0.28, 0, sx * 0.18), mat="Mat_LampEmissive", bevel=0.005))
        objs.append(make_box(f"LampFin_{sx:.2f}", (0.28, 0.06, 0.18), (sx, 0.08, 3.66), (0.28, 0, sx * 0.18), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.006))
    # Subtle hanging power cable running along mast
    objs.append(make_tube_path("PowerCable", [
        (-0.14, -0.08, 0.56), (-0.07, -0.09, 1.35), (0.06, -0.08, 2.20), (-0.05, -0.07, 3.10), (0.0, -0.04, 3.46),
    ], radius=0.010, segs=6, mat=MAT_ATLAS, tile="RUBBER_TIRE"))
    _ground_and_export(objs, out_dir, "Prop_FloodlightTower_V4")


def build_generator(out_dir):
    clear_scene()
    objs = []
    hx, hy, z0, z1 = 0.44, 0.30, 0.08, 0.68
    # Rubber vibration feet
    for fx in (-0.36, 0.36):
        for fy in (-0.24, 0.24):
            objs.append(make_cyl(f"VibFoot_{fx:.2f}_{fy:.2f}", 0.045, 0.08, 12, (fx, fy, 0.04), mat=MAT_ATLAS, tile="RUBBER_TIRE"))
    # Base skid frame + full bent tubular protective roll cage
    objs.append(make_box("SkidTray", (0.86, 0.56, 0.045), (0, 0, z0 + 0.02), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.006))
    cage_pts_l = [(-hx, -hy, z0), (-hx, -hy, z1), (-hx, hy, z1), (-hx, hy, z0)]
    cage_pts_r = [(hx, -hy, z0), (hx, -hy, z1), (hx, hy, z1), (hx, hy, z0)]
    objs.append(make_tube_path("CageL", cage_pts_l, radius=0.022, segs=10, mat=MAT_ATLAS, tile="DARK_STEEL", closed=True))
    objs.append(make_tube_path("CageR", cage_pts_r, radius=0.022, segs=10, mat=MAT_ATLAS, tile="DARK_STEEL", closed=True))
    for cy in (-hy, hy):
        for cz in (z0, z1):
            objs.append(make_rod_between(f"CageCross_{cy:.2f}_{cz:.2f}", (-hx, cy, cz), (hx, cy, cz), 0.022, 10, MAT_ATLAS, "DARK_STEEL"))

    # Top red fuel tank + filler cap
    objs.append(make_box("FuelTank", (0.64, 0.46, 0.16), (-0.04, 0.0, 0.56), mat=MAT_ATLAS, tile="DRUM_RED_RUST", bevel=0.025))
    objs.append(make_cyl("FuelCap", 0.042, 0.045, 12, (0.14, -0.10, 0.655), mat=MAT_ATLAS, tile="DARK_STEEL"))

    # Engine block, alternator drum, muffler & recoil starter
    objs.append(make_box("EngineBlock", (0.34, 0.34, 0.32), (0.12, 0.02, 0.28), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.02))
    objs.append(make_cyl("Alternator", 0.145, 0.34, 18, (-0.18, 0.02, 0.28), (0, math.pi * 0.5, 0), MAT_ATLAS, tile="GALV_STEEL"))
    objs.append(make_cyl("Muffler", 0.085, 0.24, 14, (0.18, 0.16, 0.38), (0, math.pi * 0.5, 0), MAT_ATLAS, tile="DARK_STEEL"))
    objs.append(make_cyl("ExhaustTip", 0.026, 0.10, 10, (0.30, 0.19, 0.40), (0, math.pi * 0.5, 0.35), MAT_ATLAS, tile="GALV_STEEL"))
    objs.append(make_cyl("PullStarter", 0.11, 0.07, 14, (0.30, -0.02, 0.28), (0, math.pi * 0.5, 0), MAT_ATLAS, tile="DRUM_RED_RUST"))

    # Front safety-yellow control panel facing -Y
    objs.append(make_box("CtrlPanel", (0.34, 0.045, 0.26), (-0.18, -0.25, 0.30), mat=MAT_ATLAS, tile="SAFETY_YELLOW", bevel=0.008))
    objs.append(make_cyl("VoltGauge", 0.042, 0.028, 16, (-0.25, -0.275, 0.36), (math.pi * 0.5, 0, 0), MAT_ATLAS, tile="DARK_STEEL"))
    objs.append(make_box("SocketL", (0.06, 0.032, 0.06), (-0.25, -0.275, 0.24), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.006))
    objs.append(make_box("SocketR", (0.06, 0.032, 0.06), (-0.13, -0.275, 0.24), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.006))
    objs.append(make_box("BreakerSw", (0.05, 0.03, 0.05), (-0.13, -0.275, 0.36), mat=MAT_ATLAS, tile="DRUM_RED_RUST", bevel=0.004))
    _ground_and_export(objs, out_dir, "Prop_Generator_V4")


def build_triage_tent(out_dir):
    clear_scene()
    objs = []
    # Walkable 4.0 x 4.0m DRK / Quarantine folding triage tent!
    hw, hd, eave_z, peak_z = 1.98, 1.98, 2.22, 3.16
    # 4 corner telescoping aluminum legs + steel ground plates
    for sx in (-1, 1):
        for sy in (-1, 1):
            px, py = sx * hw, sy * hd
            objs.append(make_box(f"BasePlate_{sx}_{sy}", (0.20, 0.20, 0.028), (px, py, 0.014), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.005))
            objs.append(make_box(f"LegLo_{sx}_{sy}", (0.068, 0.068, 1.25), (px, py, 0.64), mat=MAT_ATLAS, tile="GALV_STEEL", bevel=0.006))
            objs.append(make_box(f"LegHi_{sx}_{sy}", (0.054, 0.054, 1.05), (px, py, 1.72), mat=MAT_ATLAS, tile="GALV_STEEL", bevel=0.005))
    # Visible overhead scissor-truss struts along all 4 eaves
    for side_y in (-hd, hd):
        for k in range(4):
            x0 = -hw + k * (2 * hw / 4.0)
            x1 = x0 + (2 * hw / 4.0)
            objs.append(make_rod_between(f"TrussX1_{side_y:.1f}_{k}", (x0, side_y, eave_z - 0.16), (x1, side_y, eave_z), 0.014, 6, MAT_ATLAS, "GALV_STEEL"))
            objs.append(make_rod_between(f"TrussX2_{side_y:.1f}_{k}", (x0, side_y, eave_z), (x1, side_y, eave_z - 0.16), 0.014, 6, MAT_ATLAS, "GALV_STEEL"))
    for side_x in (-hw, hw):
        for k in range(4):
            y0 = -hd + k * (2 * hd / 4.0)
            y1 = y0 + (2 * hd / 4.0)
            objs.append(make_rod_between(f"TrussY1_{side_x:.1f}_{k}", (side_x, y0, eave_z - 0.16), (side_x, y1, eave_z), 0.014, 6, MAT_ATLAS, "GALV_STEEL"))
            objs.append(make_rod_between(f"TrussY2_{side_x:.1f}_{k}", (side_x, y0, eave_z), (side_x, y1, eave_z - 0.16), 0.014, 6, MAT_ATLAS, "GALV_STEEL"))

    # Peaked 4-sided pyramid canopy roof + thick outer valence skirts
    bm = bmesh.new()
    ov = 0.08
    c0 = bm.verts.new((-hw - ov, -hd - ov, eave_z))
    c1 = bm.verts.new((hw + ov, -hd - ov, eave_z))
    c2 = bm.verts.new((hw + ov, hd + ov, eave_z))
    c3 = bm.verts.new((-hw - ov, hd + ov, eave_z))
    pk = bm.verts.new((0, 0, peak_z))
    b_c0 = bm.verts.new((-hw - ov, -hd - ov, eave_z - 0.05))
    b_c1 = bm.verts.new((hw + ov, -hd - ov, eave_z - 0.05))
    b_c2 = bm.verts.new((hw + ov, hd + ov, eave_z - 0.05))
    b_c3 = bm.verts.new((-hw - ov, hd + ov, eave_z - 0.05))
    b_pk = bm.verts.new((0, 0, peak_z - 0.05))
    for a, b in ((c0, c1), (c1, c2), (c2, c3), (c3, c0)):
        bm.faces.new((a, b, pk))
    for a, b in ((b_c1, b_c0), (b_c2, b_c1), (b_c3, b_c2), (b_c0, b_c3)):
        bm.faces.new((a, b, b_pk))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    rm = bpy.data.meshes.new("TentCanopy")
    bm.to_mesh(rm)
    bm.free()
    canopy = bpy.data.objects.new("TentCanopy", rm)
    bpy.context.collection.objects.link(canopy)
    _finalize_uv(canopy, MAT_ATLAS, tile="TRIAGE_CANVAS")
    _set_smooth(canopy, False)
    objs.append(canopy)

    # Valence hanging skirts + front & back DRK Red Cross emblems flush along roof slope & valence banner!
    slope_ang = math.atan2(peak_z - eave_z, hd + ov)
    for sgn in (-1.0, 1.0):
        sy = sgn * (hd + ov)
        objs.append(make_box(f"ValenceY_{sgn:.0f}", (2 * (hw + ov) + 0.02, 0.036, 0.36), (0, sy, eave_z - 0.14), mat=MAT_ATLAS, tile="TRIAGE_CANVAS", bevel=0.005))
        # Red Cross banner mounted cleanly on vertical valence skirt (visible from street level!)
        vb = make_box(f"RedCrossValence_{sgn:.0f}", (0.34, 0.024, 0.30), (0, sy + sgn * 0.020, eave_z - 0.14), mat=MAT_ATLAS)
        baker.apply_face_fit_atlas_uv(vb, baker.EXT_TILES, "TRIAGE_RED_CROSS", axis="Y")
        objs.append(vb)
        # Flush Red Cross emblem riding cleanly parallel to pyramid roof slope
        t_pos = 0.48
        ey = sgn * (hd + ov) * t_pos
        ez = peak_z - (peak_z - eave_z) * t_pos + 0.032
        em = make_box(f"RedCrossRoof_{sgn:.0f}", (0.92, 0.026, 0.88), (0, ey, ez), (sgn * (math.pi * 0.5 - slope_ang), 0, 0), mat=MAT_ATLAS)
        baker.apply_face_fit_atlas_uv(em, baker.EXT_TILES, "TRIAGE_RED_CROSS", axis="Y")
        objs.append(em)
    for sx in (-hw - ov, hw + ov):
        objs.append(make_box(f"ValenceX_{sx:.2f}", (0.036, 2 * (hd + ov) + 0.02, 0.36), (sx, 0, eave_z - 0.14), mat=MAT_ATLAS, tile="TRIAGE_CANVAS", bevel=0.005))

    # Half-rolled-up side tarp rolls on left & right eaves (keeps interior open & walkable!)
    for sx in (-hw, hw):
        objs.append(make_cyl(f"RolledTarp_{sx:.2f}", 0.10, 3.65, 12, (sx, 0, eave_z - 0.34), (math.pi * 0.5, 0, 0), MAT_ATLAS, tile="TRIAGE_CANVAS"))
        for ty in (-1.2, 0.0, 1.2):
            objs.append(make_cyl(f"RollStrap_{sx:.2f}_{ty:.1f}", 0.108, 0.045, 12, (sx, ty, eave_z - 0.34), (math.pi * 0.5, 0, 0), MAT_ATLAS, tile="DARK_STEEL"))
    _ground_and_export(objs, out_dir, "Prop_TriageTent_V4")


def build_medical_stretcher(out_dir):
    clear_scene()
    objs = []
    # Scissor X-frame folding undercarriage + 4 caster wheels
    for sx in (-0.28, 0.28):
        objs.append(make_rod_between(f"XLegA_{sx:.2f}", (sx, -0.72, 0.12), (sx, 0.72, 0.74), 0.018, 8, MAT_ATLAS, "GALV_STEEL"))
        objs.append(make_rod_between(f"XLegB_{sx:.2f}", (sx, 0.72, 0.12), (sx, -0.72, 0.74), 0.018, 8, MAT_ATLAS, "GALV_STEEL"))
        objs.append(make_rod_between(f"RailBot_{sx:.2f}", (sx, -0.76, 0.12), (sx, 0.76, 0.12), 0.018, 8, MAT_ATLAS, "GALV_STEEL"))
        objs.append(make_rod_between(f"RailTop_{sx:.2f}", (sx, -0.96, 0.75), (sx, 0.96, 0.75), 0.020, 8, MAT_ATLAS, "GALV_STEEL"))
        # Folding side guard rails
        objs.append(make_rod_between(f"SideGuard_{sx:.2f}", (sx * 1.12, -0.45, 0.92), (sx * 1.12, 0.38, 0.92), 0.012, 6, MAT_ATLAS, "GALV_STEEL"))
        for wy in (-0.70, 0.70):
            objs.append(make_cyl(f"Wheel_{sx:.2f}_{wy:.2f}", 0.068, 0.032, 14, (sx, wy, 0.068), (0, math.pi * 0.5, 0), MAT_ATLAS, tile="RUBBER_TIRE"))
    # Padded mattress + angled headrest + folded white sheet + 2 restraint straps
    objs.append(make_box("PadMain", (0.60, 1.32, 0.075), (0, -0.26, 0.80), mat=MAT_ATLAS, tile="LUGGAGE_NAVY", bevel=0.022))
    objs.append(make_box("PadHead", (0.58, 0.56, 0.070), (0, 0.62, 0.88), (-0.28, 0, 0), mat=MAT_ATLAS, tile="LUGGAGE_NAVY", bevel=0.020))
    objs.append(make_box("Pillow", (0.42, 0.24, 0.070), (0, 0.76, 0.97), (-0.28, 0, 0), mat=MAT_ATLAS, tile="TRIAGE_CANVAS", bevel=0.024))
    for sy in (-0.42, 0.14):
        objs.append(make_box(f"Strap_{sy:.2f}", (0.65, 0.065, 0.088), (0, sy, 0.805), mat=MAT_ATLAS, tile="SAFETY_YELLOW", bevel=0.008))
    # Carry handles front & rear
    for hy in (-1.02, 1.02):
        for sx in (-0.28, 0.28):
            objs.append(make_cyl(f"Grip_{hy:.2f}_{sx:.2f}", 0.024, 0.14, 10, (sx, hy, 0.75), (math.pi * 0.5, 0, 0), MAT_ATLAS, tile="RUBBER_TIRE"))
    _ground_and_export(objs, out_dir, "Prop_MedicalStretcher_V4")


def _build_single_drum(prefix, tile, loc, rot):
    parts = []
    r, h = 0.285, 0.88
    parts.append(make_cyl(f"{prefix}_Body", r, h, 22, (0, 0, h * 0.5), (0, 0, 0), MAT_ATLAS, tile=tile))
    # Chime rims top/bottom + 2 rolling hoops
    for hz, hr in ((0.02, r + 0.015), (0.30, r + 0.016), (0.58, r + 0.016), (h - 0.02, r + 0.015)):
        parts.append(make_cyl(f"{prefix}_Hoop_{hz:.2f}", hr, 0.036, 22, (0, 0, hz), (0, 0, 0), MAT_ATLAS, tile=tile))
    # Bung cap & small vent plug on lid
    parts.append(make_cyl(f"{prefix}_BungL", 0.032, 0.028, 12, (-0.11, 0.08, h + 0.008), (0, 0, 0), MAT_ATLAS, tile="GALV_STEEL"))
    parts.append(make_cyl(f"{prefix}_BungS", 0.020, 0.024, 10, (0.12, -0.06, h + 0.006), (0, 0, 0), MAT_ATLAS, tile="DARK_STEEL"))
    # Flush location/rotation into matrix_world before composing cluster transform (Issue #123).
    bpy.context.view_layer.update()
    mat_t = Matrix.Translation(Vector(loc)) @ Euler(rot, "XYZ").to_matrix().to_4x4()
    for p in parts:
        p.matrix_world = mat_t @ p.matrix_world
    return parts


def build_oil_drum_cluster(out_dir):
    clear_scene()
    objs = []
    objs.extend(_build_single_drum("DrumRed", "DRUM_RED_RUST", (-0.36, 0.24, 0.0), (0, 0, 0.4)))
    objs.extend(_build_single_drum("DrumOlive", "DRUM_OLIVE", (0.38, 0.14, 0.0), (0, 0, 1.2)))
    # Tipped blue drum lying cleanly on its rolling hoops (outer hoop radius = 0.285 + 0.016 = 0.301m) with clear separation!
    objs.extend(_build_single_drum("DrumBlueTip", "DRUM_BLUE", (-0.08, -0.52, 0.301), (math.pi * 0.5, 0.0, 0.68)))
    _ground_and_export(objs, out_dir, "Prop_OilDrumCluster_V4")


def build_tire_stack(out_dir):
    clear_scene()
    objs = []
    objs.append(make_torus_tire("Tire0", 0.32, 0.21, 0.18, 22, (0.0, 0.0, 0.105), (math.pi * 0.5, 0, 0.2)))
    objs.append(make_torus_tire("Tire1", 0.32, 0.21, 0.18, 22, (0.04, -0.03, 0.315), (math.pi * 0.5, 0, 1.1)))
    objs.append(make_torus_tire("Tire2", 0.31, 0.20, 0.175, 22, (-0.03, 0.04, 0.520), (math.pi * 0.5, 0, 2.3)))
    # 4th tire leaning against the stack!
    objs.append(make_torus_tire("TireLean", 0.32, 0.21, 0.18, 22, (0.38, -0.18, 0.295), (0.32, -0.34, 0.55)))
    _ground_and_export(objs, out_dir, "Prop_TireStack_V4")


def build_evac_luggage(out_dir):
    clear_scene()
    objs = []
    # Hard-shell navy rolling suitcase with telescoping handle & tiny casters
    objs.append(make_box("Suitcase", (0.46, 0.26, 0.66), (-0.28, 0.06, 0.36), (0, 0, 0.24), mat=MAT_ATLAS, tile="LUGGAGE_NAVY", bevel=0.032))
    objs.append(make_box("SuitZip", (0.47, 0.024, 0.67), (-0.28, 0.06, 0.36), (0, 0, 0.24), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.004))
    for sx in (-0.09, 0.09):
        objs.append(make_rod_between(f"TelPole_{sx:.2f}", (-0.28 + sx, 0.06, 0.68), (-0.28 + sx, 0.06, 0.98), 0.011, 8, MAT_ATLAS, "GALV_STEEL"))
    objs.append(make_rod_between("TelGrip", (-0.38, 0.06, 0.98), (-0.18, 0.06, 0.98), 0.016, 8, MAT_ATLAS, "DARK_STEEL"))
    for cx in (-0.42, -0.14):
        objs.append(make_cyl(f"SCWheel_{cx:.2f}", 0.032, 0.025, 10, (cx, 0.04, 0.032), (0, math.pi * 0.5, 0.24), MAT_ATLAS, tile="RUBBER_TIRE"))

    # Burnt-orange/rust duffel bag resting beside suitcase
    objs.append(make_box("DuffelBody", (0.58, 0.30, 0.28), (0.14, -0.26, 0.14), (0, 0, -0.32), mat=MAT_ATLAS, tile="CAMP_RUST", bevel=0.075, segs=3, smooth=True))
    objs.append(make_box("DuffelPocket", (0.32, 0.06, 0.16), (0.10, -0.39, 0.13), (0, 0, -0.32), mat=MAT_ATLAS, tile="CAMP_OLIVE", bevel=0.025, smooth=True))
    objs.append(make_box("DuffelStrap", (0.04, 0.34, 0.31), (0.14, -0.26, 0.15), (0, 0, -0.32), mat=MAT_ATLAS, tile="DARK_STEEL", bevel=0.008))

    # Half-open corrugated moving box with folded flaps
    bx, by, bh = 0.28, 0.26, 0.38
    objs.append(make_box("MoveBox", (0.48, 0.38, bh), (bx, by, bh * 0.5), (0, 0, -0.16), mat=MAT_ATLAS, tile="CARDBOARD_KRAFT", bevel=0.008))
    objs.append(make_box("BoxFlapF", (0.46, 0.20, 0.018), (bx - 0.03, by - 0.26, bh + 0.05), (-0.72, 0, -0.16), mat=MAT_ATLAS, tile="CARDBOARD_KRAFT", bevel=0.004))
    objs.append(make_box("BoxFlapB", (0.46, 0.20, 0.018), (bx + 0.03, by + 0.25, bh + 0.08), (1.05, 0, -0.16), mat=MAT_ATLAS, tile="CARDBOARD_KRAFT", bevel=0.004))
    _ground_and_export(objs, out_dir, "Prop_EvacLuggage_V4")


def build_camp_tent(out_dir):
    clear_scene()
    objs = []
    # Survivor dome tent with conforming curved rainfly shroud & tightly hugging crossed poles!
    cx, cy = -0.36, 0.26
    rx, ry, hz = 1.02, 1.12, 1.22

    def _dome_pt(theta, phi, scale_out=1.0):
        c_p, s_p = math.cos(phi), math.sin(phi)
        ca, sa = math.cos(theta), math.sin(theta)
        # Smooth superellipse footprint blending circle -> rounded trekking tent square
        p_exp = 0.80
        sx = math.copysign(abs(ca) ** p_exp, ca)
        sy = math.copysign(abs(sa) ** p_exp, sa)
        return (cx + rx * scale_out * c_p * sx, cy + ry * scale_out * c_p * sy, hz * scale_out * s_p)

    # Olive inner dome shell
    segs, rings = 16, 6
    bm = bmesh.new()
    v_rings = [[bm.verts.new(_dome_pt(2 * math.pi * s / segs, (math.pi * 0.5) * ri / rings)) for s in range(segs)] for ri in range(rings)]
    apex = bm.verts.new((cx, cy, hz))
    for ri in range(rings - 1):
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((v_rings[ri][s], v_rings[ri][sn], v_rings[ri + 1][sn], v_rings[ri + 1][s]))
    for s in range(segs):
        sn = (s + 1) % segs
        bm.faces.new((v_rings[-1][s], v_rings[-1][sn], apex))
    bm.faces.new(list(reversed(v_rings[0])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    tm = bpy.data.meshes.new("DomeTentBody")
    bm.to_mesh(tm)
    bm.free()
    tent = bpy.data.objects.new("DomeTentBody", tm)
    bpy.context.collection.objects.link(tent)
    _finalize_uv(tent, MAT_ATLAS, tile="CAMP_OLIVE")
    _set_smooth(tent, True)
    objs.append(tent)

    # Conforming burnt-orange rainfly cap wrapping tightly over upper dome (zero floating square!)
    fbm = bmesh.new()
    fr_rings = [[fbm.verts.new(_dome_pt(2 * math.pi * s / segs, math.radians(40.0 + k * 14.0), 1.032)) for s in range(segs)] for k in range(4)]
    fapex = fbm.verts.new((cx, cy, hz * 1.035))
    for k in range(3):
        for s in range(segs):
            sn = (s + 1) % segs
            fbm.faces.new((fr_rings[k][s], fr_rings[k][sn], fr_rings[k + 1][sn], fr_rings[k + 1][s]))
    for s in range(segs):
        sn = (s + 1) % segs
        fbm.faces.new((fr_rings[-1][s], fr_rings[-1][sn], fapex))
    bmesh.ops.recalc_face_normals(fbm, faces=fbm.faces)
    fm = bpy.data.meshes.new("RainFlyShroud")
    fbm.to_mesh(fm)
    fbm.free()
    fly = bpy.data.objects.new("RainFlyShroud", fm)
    bpy.context.collection.objects.link(fly)
    _finalize_uv(fly, MAT_ATLAS, tile="CAMP_RUST")
    _set_smooth(fly, True)
    objs.append(fly)

    # Recessed dark zippered entrance door arch integrated snugly into -Y front face!
    dbm = bmesh.new()
    dp0 = _dome_pt(-math.pi * 0.64, 0.04, 1.018)
    dp1 = _dome_pt(-math.pi * 0.36, 0.04, 1.018)
    dp2 = _dome_pt(-math.pi * 0.42, 0.56, 1.018)
    dp3 = _dome_pt(-math.pi * 0.50, 0.66, 1.018)
    dp4 = _dome_pt(-math.pi * 0.58, 0.56, 1.018)
    dv = [dbm.verts.new(p) for p in (dp0, dp1, dp2, dp3, dp4)]
    dbm.faces.new(dv)
    bmesh.ops.recalc_face_normals(dbm, faces=dbm.faces)
    dm = bpy.data.meshes.new("TentDoor")
    dbm.to_mesh(dm)
    dbm.free()
    door = bpy.data.objects.new("TentDoor", dm)
    bpy.context.collection.objects.link(door)
    _finalize_uv(door, MAT_ATLAS, tile="DARK_STEEL")
    objs.append(door)

    # Tightly hugging crossed fiberglass poles sampled directly on _dome_pt!
    for theta in (math.pi * 0.25, math.pi * 0.75):
        pts = []
        for k in range(17):
            phi = -math.pi * 0.5 + math.pi * k / 16.0
            th = theta if phi >= 0 else theta + math.pi
            pts.append(_dome_pt(th, abs(phi), 1.022))
        objs.append(make_tube_path(f"TentPole_{theta:.2f}", pts, radius=0.015, segs=6, mat=MAT_ATLAS, tile="DARK_STEEL"))

    # Campfire stone ring + charred crossed logs + ash bed
    rng = random.Random(404)
    fcx, fcy = 1.08, -0.52
    objs.append(make_cyl("AshMound", 0.36, 0.06, 14, (fcx, fcy, 0.03), mat=MAT_ATLAS, tile="DARK_STEEL"))
    for i in range(9):
        ang = 2.0 * math.pi * i / 9.0 + rng.uniform(-0.08, 0.08)
        sr = 0.42 + rng.uniform(-0.04, 0.04)
        objs.append(make_box(f"FireStone_{i}", (rng.uniform(0.18, 0.26), rng.uniform(0.14, 0.20), rng.uniform(0.12, 0.17)),
                             (fcx + math.cos(ang) * sr, fcy + math.sin(ang) * sr, 0.07),
                             (rng.uniform(-0.1, 0.1), rng.uniform(-0.1, 0.1), ang), mat=MAT_ATLAS, tile="CONCRETE_BLOCK", bevel=0.04))
    for i in range(3):
        ang = i * 1.05 + 0.3
        objs.append(make_cyl(f"FireLog_{i}", 0.048, 0.52, 8, (fcx, fcy, 0.10 + i * 0.02), (1.38, 0.0, ang), MAT_ATLAS, tile="DARK_STEEL"))

    # Small supply crate & backpack beside tent
    objs.append(make_box("CampCrate", (0.52, 0.38, 0.32), (0.94, 0.52, 0.16), (0, 0, 0.28), mat=MAT_ATLAS, tile="DRUM_OLIVE", bevel=0.015))
    objs.append(make_box("CampPack", (0.34, 0.22, 0.46), (0.94, 0.52, 0.54), (0.14, 0, -0.45), mat=MAT_ATLAS, tile="CAMP_RUST", bevel=0.05, smooth=True))
    _ground_and_export(objs, out_dir, "Prop_CampTent_V4")


ASSET_BUILDERS = {
    "Prop_BusStopShelter_V3": build_bus_stop_shelter,
    "Prop_TrafficSign_Vorfahrt_V3": lambda d: build_traffic_sign(d, "Prop_TrafficSign_Vorfahrt_V3", "diamond", 0.01, 0.51, 0.49, 0.99, False, 0.68, 0.68),
    "Prop_TrafficSign_Tempo30_V3": lambda d: build_traffic_sign(d, "Prop_TrafficSign_Tempo30_V3", "circle", 0.51, 0.51, 0.99, 0.99, False, 0.66, 0.66),
    "Prop_TrafficSign_Stopp_V3": lambda d: build_traffic_sign(d, "Prop_TrafficSign_Stopp_V3", "octagon", 0.01, 0.258, 0.49, 0.492, False, 0.72, 0.68),
    "Prop_TrafficSign_Ortseingang_V3": lambda d: build_traffic_sign(d, "Prop_TrafficSign_Ortseingang_V3", "rect", 0.01, 0.008, 0.49, 0.242, True, 0.98, 0.58),
    "Prop_Mailbox_V3": build_mailbox,
    "Prop_TrashBinEnclosure_V3": build_trash_bin_enclosure,
    "Prop_BikeRack_V3": build_bike_rack,
    "Prop_WarningBarrier_V3": build_warning_barrier,
    "Prop_ShoppingCart_V4": build_shopping_cart,
    "Prop_Dumpster_V4": build_dumpster,
    "Prop_ChainlinkFence_4m_V4": build_chainlink_fence_4m,
    "Prop_FloodlightTower_V4": build_floodlight_tower,
    "Prop_Generator_V4": build_generator,
    "Prop_TriageTent_V4": build_triage_tent,
    "Prop_MedicalStretcher_V4": build_medical_stretcher,
    "Prop_OilDrumCluster_V4": build_oil_drum_cluster,
    "Prop_TireStack_V4": build_tire_stack,
    "Prop_EvacLuggage_V4": build_evac_luggage,
    "Prop_CampTent_V4": build_camp_tent,
}


def render_exterior_lookdev(out_dir=DEFAULT_OUT):
    v2_dir = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "V2")
    items = [
        {"fbx": os.path.join(out_dir, "Prop_ShoppingCart_V4.fbx"), "label": "ShoppingCart", "yaw_deg": 38, "pitch_deg": 24, "dist_mul": 3.0},
        {"fbx": os.path.join(out_dir, "Prop_TriageTent_V4.fbx"), "label": "TriageTent", "yaw_deg": 32, "pitch_deg": 18, "dist_mul": 3.2},
        {"fbx": os.path.join(out_dir, "Prop_ChainlinkFence_4m_V4.fbx"), "label": "ChainlinkFence", "yaw_deg": 26, "pitch_deg": 16, "dist_mul": 2.9},
        {"fbx": os.path.join(out_dir, "Prop_FloodlightTower_V4.fbx"), "label": "FloodlightTower", "yaw_deg": 36, "pitch_deg": 12, "dist_mul": 4.2},
        {"fbx": os.path.join(out_dir, "Prop_Generator_V4.fbx"), "label": "Generator", "yaw_deg": 35, "pitch_deg": 24, "dist_mul": 3.0},
        {"fbx": os.path.join(out_dir, "Prop_Dumpster_V4.fbx"), "label": "Dumpster", "yaw_deg": 38, "pitch_deg": 24, "dist_mul": 3.1},
        {"fbx": os.path.join(out_dir, "Prop_BusStopShelter_V3.fbx"), "label": "BusStopShelter", "yaw_deg": 30, "pitch_deg": 16, "dist_mul": 3.1},
        {"fbx": os.path.join(out_dir, "Prop_TrashBinEnclosure_V3.fbx"), "label": "TrashBinEnclosure", "yaw_deg": 34, "pitch_deg": 24, "dist_mul": 3.1},
        {"fbx": os.path.join(out_dir, "Prop_OilDrumCluster_V4.fbx"), "label": "OilDrumCluster", "yaw_deg": 36, "pitch_deg": 26, "dist_mul": 3.2},
        {"fbx": os.path.join(out_dir, "Prop_TireStack_V4.fbx"), "label": "TireStack", "yaw_deg": 34, "pitch_deg": 24, "dist_mul": 3.1},
        {"fbx": os.path.join(out_dir, "Prop_EvacLuggage_V4.fbx"), "label": "EvacLuggage", "yaw_deg": 32, "pitch_deg": 26, "dist_mul": 3.2},
        {"fbx": os.path.join(out_dir, "Prop_CampTent_V4.fbx"), "label": "CampTent", "yaw_deg": 34, "pitch_deg": 24, "dist_mul": 3.3},
        {"fbx": os.path.join(out_dir, "Prop_MedicalStretcher_V4.fbx"), "label": "MedicalStretcher", "yaw_deg": 40, "pitch_deg": 24, "dist_mul": 3.2},
        {"fbx": os.path.join(out_dir, "Prop_Mailbox_V3.fbx"), "label": "Mailbox", "yaw_deg": 32, "pitch_deg": 18, "dist_mul": 3.8},
        {"fbx": os.path.join(out_dir, "Prop_WarningBarrier_V3.fbx"), "label": "WarningBarrier", "yaw_deg": 28, "pitch_deg": 16, "dist_mul": 4.1},
        {"fbx": os.path.join(v2_dir, "Prop_GardenShed.fbx"), "label": "GardenShed", "yaw_deg": 34, "pitch_deg": 20, "dist_mul": 3.2},
    ]
    out_png = os.path.join(REPO_ROOT, "Temp", "lookdev_v4_exterior_props.png")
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
            raise ValueError(f"Unknown streetscape prop '{key}'.")
        ASSET_BUILDERS[key](args.out)

    if targets:
        print(f"[V4 STREET] Exported {len(targets)} streetscape/quarantine props -> {args.out}")
    if args.lookdev:
        render_exterior_lookdev(args.out)


if __name__ == "__main__":
    main()
