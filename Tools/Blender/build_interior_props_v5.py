"""
ZSE Map-Pipeline v5 — Blender 5.0 Interior World-Dressing Prop Builder (18 Props)
=================================================================================
Single owner for all 18 V5 interior FBX exports in:
  Assets/_Project/Art/Models/Architecture/InteriorProps/V5/

Uses a single shared 2K Cycles PBR atlas material (Mat_Props_Dressing_Int_V5)
from Tools/Blender/prop_v5_baker.py (INT_V5_TILES).

Exports 18 props:
  1. Prop_TvSideboard_V5        (Lowboard + ajar door + cable box + cracked flat-screen TV)
  2. Prop_Bookshelf_V5          (Half-looted 5-shelf oak bookcase + standing & fallen books)
  3. Prop_Armchair_V5           (Tapered legs, flared arms, sculpted taupe cushions, navy pillow)
  4. Prop_FloorLamp_V5          (Stepped metal base, slender shaft, hollow linen shade)
  5. Prop_Rug_V5                (Subtly rippled woven rust rug, face-fit Z, thin fringe edges)
  6. Prop_Fridge_V5             (German freestanding fridge, ajar upper door, interior shelves)
  7. Prop_WashingMachine_V5     (Front-loader, recessed chrome porthole, detergent drawer, dial)
  8. Prop_Toilet_V5             (Lofted ceramic bowl, cistern, dual-flush button, tilted lid)
  9. Prop_BathtubShower_V5      (Hollow tub, mixer bar, shower rail, hose, glass shower screen)
 10. Prop_Nightstand_V5         (2-drawer bedside table, small lamp, retro alarm clock)
 11. Prop_CoatRack_V5           (Slim <=0.34m hallway rack, hooks, hat shelf, bench, 2 shoe pairs)
 12. Prop_Radiator_V5           (Wall-back +Y==0, <=0.16m ribbed German radiator + thermostat)
 13. Prop_WallFramesMirror_V5   (Wall-back +Y==0, <=0.08m mirror + 2 framed paintings, 1 crooked)
 14. Prop_WindowCurtain_V5      (Wall-back +Y==0, rod, rings, thick pleated worn linen curtains)
 15. Prop_TippedChair_V5        (Wooden slatted chair resting naturally on its side)
 16. Prop_OfficeChairMonitor_V5 (5-star swivel chair + compact angled PC desk/monitor/keyboard)
 17. Prop_ShopCheckout_V5       (Supermarket belt, dividers, scanner, POS screen, bagging tray)
 18. Prop_ToolCartCompressor_V5 (Red 5-drawer rolling tool cart + compact horizontal air compressor)

Coordinate Contract:
  - Back side at Blender +Y -> front faces Blender -Y -> Unity +Z.
  - Floor props: Pivot (0, 0, 0) at floor center (min Z == 0.0).
  - Wall props (Radiator, WallFramesMirror, WindowCurtain): back flush at +Y == 0.0, min Z == 0.0.
  - Blender 5.0: explicit profile=0.5 on every bmesh.ops.bevel(...) call.
  - Closed manifold sub-meshes with recalc_face_normals() for outward Unity URP (_Cull=2) faces.

Run via:
  blender --background --python Tools/Blender/build_interior_props_v5.py -- --all --lookdev
"""

import argparse
import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import prop_v5_baker as baker

DEFAULT_OUT = os.path.join(
    REPO_ROOT, "Assets", "_Project", "Art", "Models", "Architecture", "InteriorProps", "V5"
)
MAT_INT_V5 = baker.MAT_INT_V5
INT_TILES = baker.INT_V5_TILES


# ---------------------------------------------------------------------------
# Scene, Material & UV Helpers
# ---------------------------------------------------------------------------

def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_mat(name: str):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name=name)
        m.use_nodes = True
    return m


def assign_mat(obj, name: str = MAT_INT_V5):
    m = get_mat(name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(m)
    else:
        obj.data.materials[0] = m


def apply_subrect_atlas_uv(obj, tile_name: str, subrect=(0.0, 0.0, 1.0, 1.0), axis="Y", flip_x=False, pad=baker.UV_PAD):
    """Maps planar projection across `axis` into a normalized sub-rectangle (su0, sv0, su1, sv1) inside an atlas tile."""
    u0, v0, u1, v1 = baker.tile_uv_rect(INT_TILES, tile_name, pad=pad)
    du, dv = u1 - u0, v1 - v0
    su0, sv0, su1, sv1 = subrect
    ru0 = u0 + su0 * du
    rv0 = v0 + sv0 * dv
    rdu = (su1 - su0) * du
    rdv = (sv1 - sv0) * dv

    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv = bm.loops.layers.uv.verify()
    xs = [v.co.x for v in bm.verts]
    ys = [v.co.y for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    if not xs:
        bm.free()
        return
    min_x, max_x = min(xs), max(xs)
    min_y, max_y = min(ys), max(ys)
    min_z, max_z = min(zs), max(zs)
    sx = max(1e-4, max_x - min_x)
    sy = max(1e-4, max_y - min_y)
    sz = max(1e-4, max_z - min_z)

    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            if axis == "Z":
                tx = (co.x - min_x) / sx
                tz = (co.y - min_y) / sy
            elif axis == "X":
                tx = (co.y - min_y) / sy
                tz = (co.z - min_z) / sz
            else:
                tx = (co.x - min_x) / sx
                tz = (co.z - min_z) / sz
            if flip_x:
                tx = 1.0 - tx
            tx = max(0.0, min(1.0, tx))
            tz = max(0.0, min(1.0, tz))
            loop[uv].uv = (ru0 + tx * rdu, rv0 + tz * rdv)

    bm.to_mesh(mesh)
    bm.free()


def finalize_uv(obj, tile: str, uv_mode="box", uv_axis="Y", uv_scale=0.85, flip_x=False, uv_subrect=None):
    assign_mat(obj, MAT_INT_V5)
    if uv_subrect is not None:
        apply_subrect_atlas_uv(obj, tile, subrect=uv_subrect, axis=uv_axis, flip_x=flip_x)
    elif uv_mode == "fit":
        baker.apply_face_fit_atlas_uv(obj, INT_TILES, tile, axis=uv_axis, flip_x=flip_x)
    else:
        baker.apply_box_atlas_uv(obj, INT_TILES, tile, scale=uv_scale)


def set_smooth(obj, smooth=False, angle_z_flat=False):
    for p in obj.data.polygons:
        if angle_z_flat:
            p.use_smooth = smooth and (abs(p.normal.z) < 0.72)
        else:
            p.use_smooth = smooth


def transform_group(objs, pivot, rot_euler, offset=(0, 0, 0)):
    """Rotates and translates a list of Blender objects around `pivot` without negative scaling."""
    piv = Vector(pivot)
    off = Vector(offset)
    rm = Euler(rot_euler, "XYZ").to_matrix()
    for p in objs:
        if p is None:
            continue
        rel = p.location - piv
        rel.rotate(rm)
        p.location = piv + off + rel
        cur_m = p.rotation_euler.to_matrix()
        p.rotation_euler = (rm @ cur_m).to_euler("XYZ")
    return objs


# ---------------------------------------------------------------------------
# Procedural Manifold Geometry Primitives (Blender 5.0 Safe)
# ---------------------------------------------------------------------------

def _new_obj_from_bm(name, bm, loc=(0, 0, 0), rot=(0, 0, 0), tile="OAK_LIGHT",
                     uv_mode="box", uv_axis="Y", uv_scale=0.85, flip_x=False,
                     uv_subrect=None, smooth=False, angle_z_flat=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    finalize_uv(obj, tile, uv_mode=uv_mode, uv_axis=uv_axis, uv_scale=uv_scale,
                flip_x=flip_x, uv_subrect=uv_subrect)
    set_smooth(obj, smooth=smooth, angle_z_flat=angle_z_flat)
    return obj


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), tile="OAK_LIGHT",
             bevel=0.006, segs=1, uv_mode="box", uv_axis="Y", uv_scale=0.85,
             flip_x=False, uv_subrect=None, smooth=False):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        max_b = min(size) * 0.44
        bmesh.ops.bevel(
            bm, geom=list(bm.edges), offset=min(bevel, max_b),
            segments=segs, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, uv_mode=uv_mode,
        uv_axis=uv_axis, uv_scale=uv_scale, flip_x=flip_x,
        uv_subrect=uv_subrect, smooth=smooth,
    )


def make_cyl(name, r1, depth, segs=12, loc=(0, 0, 0), rot=(0, 0, 0),
             tile="CHROME_STEEL", r2=None, bevel=0.0, uv_mode="box",
             uv_axis="Y", uv_scale=0.85, uv_subrect=None, smooth=True):
    if r2 is None:
        r2 = r1
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=r1, radius2=r2, depth=depth,
    )
    if bevel > 0.0:
        rim_edges = [
            e for e in bm.edges
            if len(e.link_faces) == 2 and abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-4
        ]
        if rim_edges:
            bmesh.ops.bevel(
                bm, geom=rim_edges, offset=min(bevel, min(r1, r2, depth) * 0.32),
                segments=1, profile=0.5, affect="EDGES", clamp_overlap=True,
            )
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, uv_mode=uv_mode,
        uv_axis=uv_axis, uv_scale=uv_scale, uv_subrect=uv_subrect,
        smooth=smooth, angle_z_flat=True,
    )


def make_tube_path(name, points, radius=0.012, segs=6, tile="CHROME_STEEL",
                   loc=(0, 0, 0), rot=(0, 0, 0), smooth=True, uv_scale=0.85):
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
        ring = [
            bm.verts.new(
                p + (n_vec * math.cos(2 * math.pi * s / segs) + b_vec * math.sin(2 * math.pi * s / segs)) * radius
            )
            for s in range(segs)
        ]
        rings.append(ring)
    for i in range(len(pts) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, uv_scale=uv_scale, smooth=smooth,
    )


def make_lathe(name, profile_rz, segs=24, loc=(0, 0, 0), rot=(0, 0, 0),
               tile="PORCELAIN_CERAMIC", cap_bottom=True, cap_top=True,
               uv_mode="box", uv_axis="Y", uv_scale=0.85, smooth=True, angle_z_flat=False):
    """Revolves a list of (radius, z) points around local Z axis into a closed manifold."""
    bm = bmesh.new()
    rings = []
    for r, z in profile_rz:
        rr = max(0.0005, float(r))
        ring = [
            bm.verts.new((math.cos(2 * math.pi * s / segs) * rr,
                          math.sin(2 * math.pi * s / segs) * rr,
                          float(z)))
            for s in range(segs)
        ]
        rings.append(ring)
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    if cap_bottom:
        bm.faces.new(list(reversed(rings[0])))
    if cap_top:
        bm.faces.new(rings[-1])
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, uv_mode=uv_mode,
        uv_axis=uv_axis, uv_scale=uv_scale, smooth=smooth, angle_z_flat=angle_z_flat,
    )


def make_loft_closed(name, rings_pts, loc=(0, 0, 0), rot=(0, 0, 0),
                     tile="PORCELAIN_CERAMIC", uv_mode="box", uv_axis="Y",
                     uv_scale=0.85, smooth=True):
    """Lofts a sequence of closed vertex loops (equal length) and caps both ends."""
    bm = bmesh.new()
    rings = [[bm.verts.new(Vector(p)) for p in r] for r in rings_pts]
    n = len(rings[0])
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(n):
            sn = (s + 1) % n
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, uv_mode=uv_mode,
        uv_axis=uv_axis, uv_scale=uv_scale, smooth=smooth,
    )


def make_hollow_shell_lathe(name, outer_rz, inner_rz, segs=24, loc=(0, 0, 0), rot=(0, 0, 0),
                            tile="CURTAIN_LINEN_WORN", uv_mode="box", uv_axis="Y", smooth=True):
    """Builds a closed hollow revolved shell (like a lampshade) joining outer (bot->top) and inner (top->bot)."""
    profile = list(outer_rz) + list(inner_rz)
    bm = bmesh.new()
    rings = []
    for r, z in profile:
        rr = max(0.001, float(r))
        rings.append([
            bm.verts.new((math.cos(2 * math.pi * s / segs) * rr,
                          math.sin(2 * math.pi * s / segs) * rr,
                          float(z)))
            for s in range(segs)
        ])
    m = len(rings)
    for i in range(m):
        r0, r1 = rings[i], rings[(i + 1) % m]
        for s in range(segs):
            sn = (s + 1) % segs
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    return _new_obj_from_bm(
        name, bm, loc=loc, rot=rot, tile=tile, uv_mode=uv_mode,
        uv_axis=uv_axis, smooth=smooth, angle_z_flat=False,
    )


def make_capsule_tank(name, radius, length, segs=20, cap_rings=4, loc=(0, 0, 0), rot=(0, 0, 0),
                      tile="TOOL_RED_METAL"):
    """Closed cylinder with smooth domed hemispherical ends along local Z."""
    half = max(0.01, length * 0.5 - radius)
    prof = []
    for i in range(cap_rings):
        ang = -math.pi * 0.5 + (math.pi * 0.5) * (i / float(cap_rings))
        prof.append((max(0.004, math.cos(ang) * radius), -half + math.sin(ang) * radius))
    prof.append((radius, -half))
    prof.append((radius, half))
    for i in range(1, cap_rings + 1):
        ang = (math.pi * 0.5) * (i / float(cap_rings))
        prof.append((max(0.004, math.cos(ang) * radius), half + math.sin(ang) * radius))
    return make_lathe(name, prof, segs=segs, loc=loc, rot=rot, tile=tile, smooth=True)


def make_ring_torus(name, major_r, minor_r, maj_segs=24, min_segs=10, loc=(0, 0, 0), rot=(0, 0, 0),
                    tile="CHROME_STEEL", smooth=True, oval_xy=(1.0, 1.0)):
    bm = bmesh.new()
    rings = []
    ox, oy = oval_xy
    for i in range(maj_segs):
        theta = 2.0 * math.pi * i / maj_segs
        ct, st = math.cos(theta), math.sin(theta)
        cx, cy = ct * major_r * ox, st * major_r * oy
        rad_dir = Vector((ct, st, 0.0)).normalized()
        ring = []
        for j in range(min_segs):
            phi = 2.0 * math.pi * j / min_segs
            p = Vector((cx, cy, 0.0)) + rad_dir * (math.cos(phi) * minor_r) + Vector((0, 0, math.sin(phi) * minor_r))
            ring.append(bm.verts.new(p))
        rings.append(ring)
    for i in range(maj_segs):
        r0, r1 = rings[i], rings[(i + 1) % maj_segs]
        for j in range(min_segs):
            jn = (j + 1) % min_segs
            bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
    return _new_obj_from_bm(name, bm, loc=loc, rot=rot, tile=tile, smooth=smooth)


# ---------------------------------------------------------------------------
# Export Contract Helper
# ---------------------------------------------------------------------------

def export_prop(objs, out_dir, name, pivot_mode="ground"):
    """
    pivot_mode:
      - 'ground': X/Y centered at (0, 0), min Z == 0.0 exact.
      - 'wall_back': X centered at 0.0, max Y == 0.0 exact (flush against +Y wall), min Z == 0.0 exact.
    """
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

    # Guarantee single V5 material slot
    if len(active.data.materials) > 1:
        m0 = get_mat(MAT_INT_V5)
        active.data.materials.clear()
        active.data.materials.append(m0)
        for p in active.data.polygons:
            p.material_index = 0

    if active.data.vertices:
        xs = [v.co.x for v in active.data.vertices]
        ys = [v.co.y for v in active.data.vertices]
        zs = [v.co.z for v in active.data.vertices]
        cx = 0.5 * (min(xs) + max(xs))
        min_z = min(zs)
        if pivot_mode == "wall_back":
            shift_y = max(ys)
        else:
            shift_y = 0.5 * (min(ys) + max(ys))
        for v in active.data.vertices:
            v.co.x -= cx
            v.co.y -= shift_y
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
    zs2 = [v.co.z for v in active.data.vertices]
    ys2 = [v.co.y for v in active.data.vertices]
    print(
        f"[V5 INT] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | tris={tris} "
        f"| minZ={min(zs2):.3f} | maxY={max(ys2):.3f} | mats={len(active.data.materials)}"
    )
    return {"name": name, "dims": (dims.x, dims.y, dims.z), "tris": tris}


# ---------------------------------------------------------------------------
# 18 V5 INTERIOR PROP BUILDERS
# ---------------------------------------------------------------------------

def build_tv_sideboard(out_dir):
    clear_scene()
    objs = []
    # Lowboard (W 1.45 x D 0.42 x H 0.48 m)
    # 4 splayed tapered wooden legs + rubber floor glides
    for lx in (-0.62, 0.62):
        for ly in (-0.14, 0.14):
            tx = 0.09 if lx < 0 else -0.09
            ty = 0.07 if ly < 0 else -0.07
            objs.append(make_cyl(f"Leg_{lx:.2f}_{ly:.2f}", 0.017, 0.14, 10, (lx, ly, 0.07), (ty, tx, 0), tile="WALNUT_VENEER", r2=0.026))
            objs.append(make_cyl(f"Glide_{lx:.2f}_{ly:.2f}", 0.018, 0.012, 10, (lx + (-0.008 if lx < 0 else 0.008), ly + (-0.005 if ly < 0 else 0.005), 0.006), tile="DARK_PLASTIC_MATTE"))
    # Carcass panels (oak outer shell, walnut front doors)
    objs += [
        make_box("BaseApron", (1.42, 0.39, 0.026), (0, 0, 0.145), tile="WALNUT_VENEER", bevel=0.004),
        make_box("TopSlab", (1.45, 0.42, 0.032), (0, 0, 0.464), tile="OAK_LIGHT", bevel=0.006),
        make_box("SideL", (0.028, 0.40, 0.31), (-0.71, 0, 0.305), tile="OAK_LIGHT", bevel=0.005),
        make_box("SideR", (0.028, 0.40, 0.31), (0.71, 0, 0.305), tile="OAK_LIGHT", bevel=0.005),
        make_box("BackPanel", (1.40, 0.018, 0.30), (0, 0.19, 0.305), tile="WALNUT_VENEER", bevel=0.002),
        make_box("DivL", (0.022, 0.38, 0.295), (-0.25, 0.005, 0.305), tile="OAK_LIGHT", bevel=0.004),
        make_box("DivR", (0.022, 0.38, 0.295), (0.25, 0.005, 0.305), tile="OAK_LIGHT", bevel=0.004),
        make_box("MidShelf", (0.48, 0.36, 0.018), (0, 0.01, 0.29), tile="OAK_LIGHT", bevel=0.003),
        # Left closed cabinet door + handle
        make_box("DoorL", (0.445, 0.022, 0.285), (-0.48, -0.195, 0.305), tile="WALNUT_VENEER", bevel=0.005),
        make_box("HandleL", (0.14, 0.022, 0.016), (-0.36, -0.214, 0.38), tile="CHROME_STEEL", bevel=0.003),
    ]
    # Right cabinet door swung slightly ajar (~11 deg)
    r_piv = Vector((0.70, -0.192, 0.305))
    r_door = [
        make_box("DoorR", (0.445, 0.022, 0.285), (0.48, -0.195, 0.305), tile="WALNUT_VENEER", bevel=0.005),
        make_box("HandleR", (0.14, 0.022, 0.016), (0.36, -0.214, 0.38), tile="CHROME_STEEL", bevel=0.003),
    ]
    transform_group(r_door, r_piv, (0, 0, 0.20))
    objs += r_door
    # Center bay cable box / receiver + remote + lean cases
    objs += [
        make_box("CableBox", (0.34, 0.24, 0.068), (-0.02, -0.02, 0.335), (0, 0, 0.04), tile="DARK_PLASTIC_MATTE", bevel=0.006),
        make_box("BoxPanel", (0.30, 0.010, 0.036), (-0.02, -0.142, 0.335), (0, 0, 0.04), tile="CHROME_STEEL", bevel=0.002, uv_subrect=(0.1, 0.2, 0.9, 0.8), uv_axis="Y"),
        make_box("Remote", (0.048, 0.16, 0.018), (0.50, -0.10, 0.49), (0, 0, -0.35), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("CaseStack1", (0.19, 0.14, 0.018), (-0.10, 0.0, 0.168), (0, 0, 0.12), tile="UPHOLSTERY_NAVY", bevel=0.002),
        make_box("CaseStack2", (0.19, 0.14, 0.018), (-0.09, -0.01, 0.187), (0, 0, -0.08), tile="TOOL_RED_METAL", bevel=0.002),
        make_tube_path("HdmiCable", [(0.08, 0.08, 0.34), (0.12, 0.17, 0.41), (0.08, 0.17, 0.50), (0.04, 0.08, 0.62)], radius=0.006, segs=6, tile="DARK_PLASTIC_MATTE"),
    ]
    # Flat-screen TV (slightly angled -5 deg yaw, top at Z == 1.12 m)
    tv_parts = [
        make_box("TvBase", (0.44, 0.22, 0.020), (0, 0.0, 0.490), tile="DARK_PLASTIC_MATTE", bevel=0.005),
        make_box("TvBaseTrim", (0.36, 0.04, 0.008), (0, -0.08, 0.502), tile="CHROME_STEEL", bevel=0.002),
        make_box("TvNeck", (0.14, 0.042, 0.11), (0, 0.035, 0.545), (-0.10, 0, 0), tile="DARK_PLASTIC_MATTE", bevel=0.005),
        make_box("TvBackHump", (0.76, 0.042, 0.40), (0, 0.042, 0.78), tile="DARK_PLASTIC_MATTE", bevel=0.012, segs=1),
        make_box("TvChassis", (1.06, 0.034, 0.60), (0, 0.015, 0.82), tile="DARK_PLASTIC_MATTE", bevel=0.006, segs=1),
        # Cracked screen slab flush at front bezel
        make_box("TvScreen", (1.01, 0.014, 0.55), (0, -0.002, 0.822), tile="TV_SCREEN_CRACKED", bevel=0.0, uv_mode="fit", uv_axis="Y"),
        # Slim bottom bezel accent bar + power LED boss
        make_box("TvBezelBot", (1.06, 0.022, 0.026), (0, -0.001, 0.533), tile="CHROME_STEEL", bevel=0.0),
    ]
    transform_group(tv_parts, (0, 0.0, 0.48), (0, 0, -0.09))
    objs += tv_parts
    return export_prop(objs, out_dir, "Prop_TvSideboard_V5", pivot_mode="ground")


def build_bookshelf(out_dir):
    clear_scene()
    w, d, h = 0.95, 0.34, 1.82
    objs = [
        make_box("Plinth", (w - 0.04, d - 0.04, 0.08), (0, 0.01, 0.04), tile="WALNUT_VENEER", bevel=0.005),
        make_box("SideL", (0.028, d, h - 0.04), (-w * 0.5 + 0.014, 0, h * 0.5 - 0.02), tile="OAK_LIGHT", bevel=0.005),
        make_box("SideR", (0.028, d, h - 0.04), (w * 0.5 - 0.014, 0, h * 0.5 - 0.02), tile="OAK_LIGHT", bevel=0.005),
        make_box("BackBoard", (w - 0.02, 0.018, h - 0.10), (0, d * 0.5 - 0.012, h * 0.5 + 0.02), tile="WALNUT_VENEER", bevel=0.002),
        make_box("TopCap", (w + 0.03, d + 0.02, 0.038), (0, -0.008, h - 0.019), tile="OAK_LIGHT", bevel=0.006),
    ]
    shelf_zs = [0.09, 0.43, 0.77, 1.11, 1.45]
    for i, sz in enumerate(shelf_zs):
        objs.append(make_box(f"Shelf_{i}", (w - 0.04, d - 0.02, 0.026), (0, 0.004, sz), tile="OAK_LIGHT", bevel=0.004))

    # Half-looted book clusters using crisp single-row subrects of BOOK_SPINES_MIX!
    row_bot = (0.075, 0.465)
    row_top = (0.575, 0.955)
    clusters = [
        # (shelf_idx, x_center, width, height, depth, row_v, u_slice)
        (0, -0.22, 0.36, 0.25, 0.22, row_bot, (0.02, 0.46)),
        (1, 0.16, 0.42, 0.26, 0.22, row_top, (0.28, 0.78)),
        (2, -0.26, 0.30, 0.24, 0.21, row_bot, (0.48, 0.88)),
        (3, 0.24, 0.32, 0.25, 0.21, row_top, (0.04, 0.44)),
        (4, -0.18, 0.34, 0.24, 0.20, row_bot, (0.14, 0.56)),
    ]
    for ci, (si, xc, bw, bh, bd, rv, us) in enumerate(clusters):
        sz = shelf_zs[si] + 0.013 + bh * 0.5
        objs.append(
            make_box(
                f"BookCluster_{ci}", (bw, bd, bh), (xc, 0.02, sz),
                tile="BOOK_SPINES_MIX", bevel=0.003, segs=1,
                uv_subrect=(us[0], rv[0], us[1], rv[1]), uv_axis="Y",
            )
        )

    # Individual 3D hero standing, leaning & fallen books / binders for broken silhouettes!
    book_specs = [
        # shelf, x, y, w, d, h, rot(x,y,z), tile
        (0, 0.01, 0.01, 0.042, 0.21, 0.24, (0, 0.24, 0.04), "TOOL_RED_METAL"),
        (0, 0.24, -0.02, 0.24, 0.19, 0.036, (0, 0, 0.18), "UPHOLSTERY_NAVY"),
        (0, 0.25, -0.03, 0.21, 0.17, 0.032, (0, 0, -0.14), "CURTAIN_LINEN_WORN"),
        (1, -0.32, 0.01, 0.055, 0.23, 0.27, (0, 0.0, 0.02), "UPHOLSTERY_NAVY"),
        (1, -0.25, 0.01, 0.048, 0.23, 0.25, (0, -0.08, -0.05), "TOOL_RED_METAL"),
        (1, -0.14, -0.02, 0.040, 0.20, 0.22, (0, 0.42, 0.10), "OAK_LIGHT"),
        (2, -0.05, 0.0, 0.040, 0.21, 0.24, (0, 0.36, 0.0), "CURTAIN_LINEN_WORN"),
        (2, 0.22, -0.02, 0.24, 0.22, 0.17, (0, 0, -0.12), "DARK_PLASTIC_MATTE"),  # storage box
        (3, -0.26, -0.01, 0.23, 0.18, 0.038, (0, 0, 0.22), "TOOL_RED_METAL"),
        (3, -0.24, -0.02, 0.20, 0.16, 0.030, (0, 0, -0.06), "UPHOLSTERY_TAUPE"),
        (3, 0.04, 0.0, 0.038, 0.21, 0.23, (0, -0.28, 0.05), "UPHOLSTERY_NAVY"),
        (4, 0.20, 0.01, 0.060, 0.22, 0.26, (0, -0.14, 0.02), "UPHOLSTERY_NAVY"),
        (4, 0.27, 0.01, 0.052, 0.22, 0.25, (0, 0.0, -0.02), "TOOL_RED_METAL"),
    ]
    for bi, (si, bx, by, bw, bd, bh, brot, btile) in enumerate(book_specs):
        base_z = shelf_zs[si] + 0.013
        # Offset z slightly higher when tilted so corners never punch through shelf
        tilt_lift = abs(math.sin(brot[1])) * (bw * 0.5)
        objs.append(make_box(f"HeroBook_{bi}", (bw, bd, bh), (bx, by, base_z + bh * 0.5 + tilt_lift * 0.3), brot, tile=btile, bevel=0.004))

    return export_prop(objs, out_dir, "Prop_Bookshelf_V5", pivot_mode="ground")


def build_armchair(out_dir):
    clear_scene()
    objs = []
    # 4 tapered wooden legs (H 0.16 m)
    for lx in (-0.31, 0.31):
        for ly in (-0.27, 0.27):
            rx = -0.10 if ly < 0 else 0.10
            ry = 0.08 if lx < 0 else -0.08
            objs.append(make_cyl(f"Leg_{lx:.2f}_{ly:.2f}", 0.020, 0.17, 10, (lx, ly, 0.085), (rx, ry, 0), tile="WALNUT_VENEER", r2=0.032))
    # Wooden apron rail frame
    objs.append(make_box("WoodBase", (0.72, 0.66, 0.048), (0, 0.01, 0.175), tile="WALNUT_VENEER", bevel=0.008))
    # Upholstered seat deck + flared outer armrests + backrest frame (zero coplanar overlap!)
    objs += [
        make_box("SeatDeck", (0.58, 0.66, 0.14), (0, 0.0, 0.265), tile="UPHOLSTERY_TAUPE", bevel=0.026, segs=3, smooth=True),
        # Rolled tapered outer armrests
        make_box("ArmL", (0.135, 0.68, 0.38), (-0.352, 0.0, 0.385), (0, -0.06, 0), tile="UPHOLSTERY_TAUPE", bevel=0.042, segs=3, smooth=True),
        make_box("ArmR", (0.135, 0.68, 0.38), (0.352, 0.0, 0.385), (0, 0.06, 0), tile="UPHOLSTERY_TAUPE", bevel=0.042, segs=3, smooth=True),
        # Curved flared top caps on armrests
        make_cyl("ArmRollL", 0.068, 0.67, 14, (-0.36, 0.0, 0.56), (math.pi * 0.5, 0, 0), tile="UPHOLSTERY_TAUPE", smooth=True),
        make_cyl("ArmRollR", 0.068, 0.67, 14, (0.36, 0.0, 0.56), (math.pi * 0.5, 0, 0), tile="UPHOLSTERY_TAUPE", smooth=True),
        # Reclined backrest shell
        make_box("BackShell", (0.64, 0.15, 0.56), (0, 0.275, 0.58), (-0.14, 0, 0), tile="UPHOLSTERY_TAUPE", bevel=0.044, segs=3, smooth=True),
        # Plump removable seat cushion
        make_box("SeatCushion", (0.565, 0.55, 0.145), (0, -0.065, 0.40), (0.04, 0, 0), tile="UPHOLSTERY_TAUPE", bevel=0.045, segs=3, smooth=True),
        # Plush upper back cushion with slight forward sag
        make_box("BackCushion", (0.56, 0.14, 0.42), (0, 0.19, 0.62), (-0.18, 0, 0), tile="UPHOLSTERY_TAUPE", bevel=0.046, segs=3, smooth=True),
        # Subtle tufted button accents on backrest
        make_cyl("TuftL", 0.015, 0.014, 8, (-0.12, 0.12, 0.64), (math.pi * 0.5 - 0.18, 0, 0), tile="UPHOLSTERY_NAVY"),
        make_cyl("TuftR", 0.015, 0.014, 8, (0.12, 0.12, 0.64), (math.pi * 0.5 - 0.18, 0, 0), tile="UPHOLSTERY_NAVY"),
        # Navy accent throw pillow tucked naturally at angle
        make_box("ThrowPillow", (0.32, 0.10, 0.27), (-0.13, 0.04, 0.55), (-0.36, 0.22, 0.34), tile="UPHOLSTERY_NAVY", bevel=0.036, segs=3, smooth=True),
    ]
    return export_prop(objs, out_dir, "Prop_Armchair_V5", pivot_mode="ground")


def build_floor_lamp(out_dir):
    clear_scene()
    objs = [
        # Stepped circular weighted chrome/dark metal base (O 0.32 m)
        make_lathe(
            "BasePlate",
            [(0.16, 0.0), (0.16, 0.016), (0.15, 0.028), (0.11, 0.036), (0.042, 0.048), (0.030, 0.072), (0.016, 0.088)],
            segs=18, tile="DARK_PLASTIC_MATTE", smooth=True, angle_z_flat=True,
        ),
        make_box("FootSwitch", (0.055, 0.055, 0.022), (0.15, -0.09, 0.011), (0, 0, 0.4), tile="DARK_PLASTIC_MATTE", bevel=0.006),
        make_tube_path("PowerCord", [(0.11, 0.07, 0.010), (0.17, 0.0, 0.009), (0.15, -0.09, 0.010), (0.06, -0.16, 0.009)], radius=0.005, segs=6, tile="DARK_PLASTIC_MATTE"),
        # Slender shaft + decorative collar joints
        make_cyl("ShaftLow", 0.012, 0.62, 10, (0, 0, 0.39), tile="DARK_PLASTIC_MATTE"),
        make_cyl("Joint1", 0.020, 0.038, 10, (0, 0, 0.70), tile="CHROME_STEEL", bevel=0.004),
        make_cyl("ShaftMid", 0.011, 0.56, 10, (0, 0, 0.99), tile="CHROME_STEEL"),
        make_cyl("Joint2", 0.018, 0.032, 10, (0, 0, 1.27), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_cyl("ShaftTop", 0.010, 0.16, 10, (0, 0, 1.36), tile="CHROME_STEEL"),
        # Socket & bulb inside shade
        make_cyl("Socket", 0.024, 0.058, 10, (0, 0, 1.44), tile="DARK_PLASTIC_MATTE"),
        make_lathe("Bulb", [(0.018, 1.46), (0.034, 1.495), (0.032, 1.525), (0.010, 1.54)], segs=10, tile="PORCELAIN_CERAMIC"),
        # Pull chain
        make_cyl("PullChain", 0.003, 0.11, 6, (0.032, -0.01, 1.34), tile="CHROME_STEEL"),
        make_cyl("PullBead", 0.008, 0.016, 6, (0.032, -0.01, 1.285), tile="CHROME_STEEL"),
        # Hollow tapered linen lampshade (bottom O 0.36 m, top O 0.24 m, H 0.28 m -> top at 1.62 m)
        make_hollow_shell_lathe(
            "Shade",
            outer_rz=[(0.180, 1.34), (0.152, 1.48), (0.120, 1.62)],
            inner_rz=[(0.112, 1.62), (0.144, 1.48), (0.172, 1.34)],
            segs=20, tile="CURTAIN_LINEN_WORN", uv_mode="box", smooth=True,
        ),
        make_ring_torus("ShadeRimBot", 0.176, 0.006, 20, 6, (0, 0, 1.34), tile="WALNUT_VENEER"),
        make_ring_torus("ShadeRimTop", 0.116, 0.005, 20, 6, (0, 0, 1.62), tile="WALNUT_VENEER"),
    ]
    # 3 spider support spokes inside shade
    for ang_deg in (0, 120, 240):
        a = math.radians(ang_deg)
        objs.append(make_tube_path(
            f"Spoke_{ang_deg}",
            [(0, 0, 1.43), (math.cos(a) * 0.145, math.sin(a) * 0.145, 1.43)],
            radius=0.0035, segs=6, tile="CHROME_STEEL",
        ))
    return export_prop(objs, out_dir, "Prop_FloorLamp_V5", pivot_mode="ground")


def build_rug(out_dir):
    clear_scene()
    w, d, th = 2.20, 1.50, 0.014
    nx, ny = 12, 8
    bm = bmesh.new()
    top_grid = []
    bot_grid = []
    for j in range(ny + 1):
        ty = j / float(ny)
        y = (ty - 0.5) * d
        t_row, b_row = [], []
        for i in range(nx + 1):
            tx = i / float(nx)
            x = (tx - 0.5) * w
            # Gentle organic corner curl & subtle low-amplitude woven ripple (stays <= 0.022m)
            edge_x = max(0.0, abs(tx - 0.5) * 2.0 - 0.72) / 0.28
            edge_y = max(0.0, abs(ty - 0.5) * 2.0 - 0.72) / 0.28
            corner_a = max(0.0, (tx - 0.80) / 0.20) * max(0.0, (0.22 - ty) / 0.22)
            corner_b = max(0.0, (0.18 - tx) / 0.18) * max(0.0, (ty - 0.78) / 0.22)
            wave = (
                math.sin(tx * 11.0 + ty * 4.0) * 0.0018
                + math.sin(ty * 9.0 - tx * 3.0) * 0.0014
                + (edge_x * edge_y) * 0.0015
                + (corner_a * 0.0065)
                + (corner_b * 0.0045)
            )
            z_bot = max(0.0, corner_a * 0.0055 + corner_b * 0.0038)
            z_top = z_bot + th + wave
            # Slight organic border wobble in XY
            wx = x + math.sin(ty * 14.0) * 0.004 * (edge_x + 0.2)
            wy = y + math.sin(tx * 16.0) * 0.003 * (edge_y + 0.2)
            t_row.append(bm.verts.new((wx, wy, z_top)))
            b_row.append(bm.verts.new((wx, wy, z_bot)))
        top_grid.append(t_row)
        bot_grid.append(b_row)

    for j in range(ny):
        for i in range(nx):
            bm.faces.new((top_grid[j][i], top_grid[j][i + 1], top_grid[j + 1][i + 1], top_grid[j + 1][i]))
            bm.faces.new((bot_grid[j][i], bot_grid[j + 1][i], bot_grid[j + 1][i + 1], bot_grid[j][i + 1]))
    # Closed outer rim walls
    for i in range(nx):
        bm.faces.new((bot_grid[0][i], bot_grid[0][i + 1], top_grid[0][i + 1], top_grid[0][i]))
        bm.faces.new((top_grid[ny][i], top_grid[ny][i + 1], bot_grid[ny][i + 1], bot_grid[ny][i]))
    for j in range(ny):
        bm.faces.new((top_grid[j][0], top_grid[j + 1][0], bot_grid[j + 1][0], bot_grid[j][0]))
        bm.faces.new((bot_grid[j][nx], bot_grid[j + 1][nx], top_grid[j + 1][nx], top_grid[j][nx]))

    rug = _new_obj_from_bm("RugBody", bm, tile="RUG_WOVEN_RUST", uv_mode="fit", uv_axis="Z", smooth=True)
    objs = [rug]
    # Subtle short woven fringe clusters along ±X edges
    for side in (-1, 1):
        for fi in range(10):
            fy = -d * 0.45 + (d * 0.90) * (fi / 9.0)
            objs.append(make_box(f"Fringe_{side}_{fi}", (0.042, 0.056, 0.006), (side * (w * 0.5 + 0.018), fy, 0.004), (0, 0, math.sin(fi * 1.9) * 0.14), tile="CURTAIN_LINEN_WORN", bevel=0.0))
    return export_prop(objs, out_dir, "Prop_Rug_V5", pivot_mode="ground")


def build_fridge(out_dir):
    clear_scene()
    w, d, h = 0.62, 0.54, 1.82
    objs = [
        # Base feet & dark compressor plinth
        make_box("Plinth", (w - 0.06, d - 0.08, 0.05), (0, 0.03, 0.025), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_cyl("FootFL", 0.024, 0.032, 10, (-0.25, -0.20, 0.016), tile="DARK_PLASTIC_MATTE"),
        make_cyl("FootFR", 0.024, 0.032, 10, (0.25, -0.20, 0.016), tile="DARK_PLASTIC_MATTE"),
        # Rear & side walls + lower freezer solid core + divider + top cap (leaving upper fridge HOLLOW!)
        make_box("LowerCore", (w, d, 0.62), (0, 0.02, 0.36), tile="WHITE_APPLIANCE", bevel=0.018, segs=2),
        make_box("RearWall", (w, 0.045, 1.14), (0, d * 0.5 - 0.002, 1.23), tile="WHITE_APPLIANCE", bevel=0.008),
        make_box("SideL", (0.045, d, 1.14), (-w * 0.5 + 0.022, 0.02, 1.23), tile="WHITE_APPLIANCE", bevel=0.014),
        make_box("SideR", (0.045, d, 1.14), (w * 0.5 - 0.022, 0.02, 1.23), tile="WHITE_APPLIANCE", bevel=0.014),
        make_box("TopCap", (w + 0.008, d + 0.01, 0.055), (0, 0.02, h - 0.028), tile="WHITE_APPLIANCE", bevel=0.014),
        make_box("Divider", (w - 0.04, d - 0.04, 0.038), (0, 0.02, 0.68), tile="WHITE_APPLIANCE", bevel=0.006),
        # Dark rubber gasket strip around upper opening
        make_box("GasketT", (w - 0.06, 0.02, 0.02), (0, -0.245, 1.77), tile="DARK_PLASTIC_MATTE", bevel=0.003),
        make_box("GasketL", (0.02, 0.02, 1.10), (-w * 0.5 + 0.05, -0.245, 1.23), tile="DARK_PLASTIC_MATTE", bevel=0.003),
        # Interior shelves, crisper drawer & small props visible through ajar door
        make_box("IntShelf1", (w - 0.10, d - 0.12, 0.016), (0, 0.03, 0.96), tile="MIRROR_GLASS", bevel=0.003),
        make_box("IntShelf2", (w - 0.10, d - 0.12, 0.016), (0, 0.03, 1.24), tile="MIRROR_GLASS", bevel=0.003),
        make_box("IntShelf3", (w - 0.10, d - 0.12, 0.016), (0, 0.03, 1.50), tile="MIRROR_GLASS", bevel=0.003),
        make_box("Crisper", (w - 0.11, 0.40, 0.19), (0, 0.03, 0.79), tile="PORCELAIN_CERAMIC", bevel=0.008),
        make_cyl("IntBottle", 0.036, 0.21, 12, (-0.14, -0.06, 1.07), tile="UPHOLSTERY_NAVY"),
        make_box("IntCarton", (0.085, 0.085, 0.19), (0.06, -0.05, 1.34), (0, 0, 0.18), tile="TOOL_RED_METAL", bevel=0.004),
        # Closed lower freezer door + chrome bar handle + hinges
        make_box("FreezerDoor", (w - 0.01, 0.048, 0.60), (0, -0.268, 0.365), tile="WHITE_APPLIANCE", bevel=0.014),
        make_box("FreezerSeal", (w - 0.03, 0.022, 0.58), (0, -0.246, 0.365), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_tube_path("FreezerHandle", [(-0.24, -0.285, 0.57), (-0.24, -0.325, 0.56), (-0.24, -0.325, 0.40), (-0.24, -0.285, 0.39)], radius=0.011, segs=8, tile="CHROME_STEEL"),
        make_box("HingeMid", (0.045, 0.052, 0.028), (w * 0.5 - 0.03, -0.255, 0.675), tile="CHROME_STEEL", bevel=0.004),
        make_box("HingeTop", (0.045, 0.052, 0.028), (w * 0.5 - 0.03, -0.255, 1.79), tile="CHROME_STEEL", bevel=0.004),
    ]
    # Slightly ajar upper fridge door (~12 deg swing on right hinge so depth stays crisp ~0.65m!)
    d_piv = Vector((w * 0.5 - 0.02, -0.255, 1.23))
    upper_door = [
        make_box("FridgeDoor", (w - 0.01, 0.048, 1.09), (0, -0.268, 1.235), tile="WHITE_APPLIANCE", bevel=0.014),
        make_box("FridgeSeal", (w - 0.04, 0.022, 1.06), (0, -0.246, 1.235), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("DoorBin1", (w - 0.14, 0.08, 0.06), (0, -0.215, 0.96), tile="PORCELAIN_CERAMIC", bevel=0.005),
        make_box("DoorBin2", (w - 0.14, 0.08, 0.06), (0, -0.215, 1.32), tile="PORCELAIN_CERAMIC", bevel=0.005),
        make_tube_path("FridgeHandle", [(-0.24, -0.285, 1.20), (-0.24, -0.326, 1.18), (-0.24, -0.326, 0.92), (-0.24, -0.285, 0.90)], radius=0.012, segs=8, tile="CHROME_STEEL"),
        # Small magnets & pinned note on fridge front
        make_box("Note", (0.11, 0.008, 0.13), (0.04, -0.295, 1.44), (0, 0.12, 0), tile="CURTAIN_LINEN_WORN", bevel=0.001),
        make_cyl("MagRed", 0.016, 0.014, 10, (0.04, -0.300, 1.495), (math.pi * 0.5, 0, 0), tile="TOOL_RED_METAL"),
        make_cyl("MagNavy", 0.015, 0.014, 10, (0.14, -0.296, 1.33), (math.pi * 0.5, 0, 0), tile="UPHOLSTERY_NAVY"),
        make_box("Badge", (0.12, 0.008, 0.024), (0.0, -0.294, 1.69), tile="CHROME_STEEL", bevel=0.002),
    ]
    transform_group(upper_door, d_piv, (0, 0, 0.22))
    objs += upper_door
    return export_prop(objs, out_dir, "Prop_Fridge_V5", pivot_mode="ground")


def build_washing_machine(out_dir):
    clear_scene()
    w, d, h = 0.60, 0.58, 0.85
    objs = []
    # 4 rubber leveling feet
    for fx in (-0.24, 0.24):
        for fy in (-0.21, 0.21):
            objs.append(make_cyl(f"Foot_{fx:.2f}_{fy:.2f}", 0.024, 0.032, 10, (fx, fy, 0.016), tile="DARK_PLASTIC_MATTE"))
    objs += [
        # Lower kick strip & service flap
        make_box("KickStrip", (w - 0.02, d - 0.06, 0.09), (0, 0.02, 0.072), tile="WHITE_APPLIANCE", bevel=0.006),
        make_box("FilterFlap", (0.11, 0.016, 0.072), (0.17, -0.258, 0.072), tile="WHITE_APPLIANCE", bevel=0.004),
        # Main cabinet body & overhanging top plate
        make_box("CabBody", (w, d - 0.04, 0.72), (0, 0.01, 0.46), tile="WHITE_APPLIANCE", bevel=0.018, segs=2),
        make_box("TopPlate", (w + 0.006, d, 0.036), (0, 0.0, h - 0.018), tile="WHITE_APPLIANCE", bevel=0.008),
        # Recessed panel fascia strip + slight detergent drawer ajar!
        make_box("FasciaPanel", (w - 0.016, 0.022, 0.14), (0, -0.268, 0.75), tile="WHITE_APPLIANCE", bevel=0.006),
        make_box("DetergentDrawer", (0.16, 0.036, 0.105), (-0.195, -0.290, 0.752), tile="WHITE_APPLIANCE", bevel=0.005),
        make_box("DetergentRecess", (0.10, 0.014, 0.026), (-0.195, -0.305, 0.78), tile="DARK_PLASTIC_MATTE", bevel=0.003),
        # Rotary program dial + buttons + tiny dark display
        make_cyl("DialBezel", 0.036, 0.022, 18, (0.0, -0.278, 0.752), (math.pi * 0.5, 0, 0), tile="CHROME_STEEL", bevel=0.003),
        make_cyl("DialKnob", 0.026, 0.034, 16, (0.0, -0.288, 0.752), (math.pi * 0.5, 0, 0), tile="DARK_PLASTIC_MATTE", bevel=0.003),
        make_box("LedScreen", (0.10, 0.014, 0.042), (0.17, -0.279, 0.764), tile="TV_SCREEN_CRACKED", bevel=0.002, uv_subrect=(0.68, 0.08, 0.96, 0.34), uv_axis="Y"),
    ]
    for bi, bx in enumerate((0.11, 0.15, 0.19, 0.23)):
        objs.append(make_box(f"Btn_{bi}", (0.022, 0.014, 0.016), (bx, -0.281, 0.722), tile="CHROME_STEEL", bevel=0.002))
    # Prominent front porthole drum (Bullauge)
    dc = (0.0, -0.265, 0.42)
    objs += [
        make_ring_torus("DoorRingOuter", 0.185, 0.032, 16, 7, dc, (math.pi * 0.5, 0, 0), tile="CHROME_STEEL"),
        make_ring_torus("DoorGasket", 0.152, 0.018, 14, 6, (0, -0.258, 0.42), (math.pi * 0.5, 0, 0), tile="DARK_PLASTIC_MATTE"),
        # Recessed dark interior drum cavity + clean glossy dark glass front disc
        make_cyl("InnerDrum", 0.150, 0.024, 14, (0, -0.248, 0.42), (math.pi * 0.5, 0, 0), tile="CHROME_STEEL"),
        make_lathe("DoorGlass", [(0.004, -0.026), (0.095, -0.020), (0.148, 0.0), (0.148, 0.012), (0.004, 0.012)], segs=14, loc=(0, -0.262, 0.42), rot=(-math.pi * 0.5, 0, 0), tile="DARK_PLASTIC_MATTE", smooth=True),
        # Side hinge & handle grip
        make_box("DrumHinge", (0.042, 0.036, 0.075), (-0.198, -0.268, 0.42), tile="CHROME_STEEL", bevel=0.005),
        make_box("DrumLatch", (0.042, 0.036, 0.088), (0.188, -0.278, 0.42), tile="DARK_PLASTIC_MATTE", bevel=0.006),
        # Back inlet/drain hose stub
        make_tube_path("DrainStub", [(0.16, 0.27, 0.62), (0.16, 0.285, 0.42), (0.10, 0.285, 0.18)], radius=0.013, segs=6, tile="DARK_PLASTIC_MATTE"),
    ]
    return export_prop(objs, out_dir, "Prop_WashingMachine_V5", pivot_mode="ground")


def build_toilet(out_dir):
    clear_scene()
    # Sculpted German ceramic WC (B 0.40 x T 0.64 x H 0.78 m, cistern at +Y)
    def oval_ring(rx, ry, z, cy, segs=16):
        return [(math.cos(2 * math.pi * i / segs) * rx, cy + math.sin(2 * math.pi * i / segs) * ry, z) for i in range(segs)]

    pedestal_rings = [
        oval_ring(0.115, 0.195, 0.00, 0.04),
        oval_ring(0.105, 0.180, 0.12, 0.03),
        oval_ring(0.130, 0.215, 0.24, -0.02),
        oval_ring(0.175, 0.255, 0.35, -0.05),
        oval_ring(0.192, 0.265, 0.40, -0.05),
    ]
    objs = [
        make_loft_closed("BowlOuter", pedestal_rings, tile="PORCELAIN_CERAMIC", smooth=True),
        # Rounded hollow seat flange rim
        make_ring_torus("BowlRim", 0.165, 0.030, 18, 7, (0, -0.06, 0.405), tile="PORCELAIN_CERAMIC", oval_xy=(1.04, 1.38)),
        # Dark recessed interior bowl well + water pool hint
        make_cyl("BowlInner", 0.130, 0.018, 14, (0, -0.06, 0.376), tile="DARK_PLASTIC_MATTE"),
        make_cyl("BowlWell", 0.088, 0.014, 12, (0, -0.04, 0.383), tile="MIRROR_GLASS"),
        # Rear ceramic bridge connecting bowl to cistern base
        make_box("RearBridge", (0.28, 0.22, 0.40), (0, 0.19, 0.20), tile="PORCELAIN_CERAMIC", bevel=0.024, segs=1, smooth=True),
        # Wall-flush cistern tank & beveled lid + chrome dual-flush button
        make_box("CisternBody", (0.37, 0.19, 0.36), (0, 0.22, 0.56), tile="PORCELAIN_CERAMIC", bevel=0.020, segs=1, smooth=True),
        make_box("CisternLid", (0.39, 0.21, 0.042), (0, 0.22, 0.745), tile="PORCELAIN_CERAMIC", bevel=0.012, segs=1, smooth=True),
        make_cyl("FlushBezel", 0.032, 0.018, 12, (0, 0.22, 0.770), tile="CHROME_STEEL", bevel=0.0),
        make_box("FlushSplit", (0.004, 0.046, 0.020), (0, 0.22, 0.772), tile="DARK_PLASTIC_MATTE", bevel=0.0),
        # Chrome seat hinges
        make_cyl("HingeL", 0.014, 0.042, 8, (-0.08, 0.10, 0.43), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"),
        make_cyl("HingeR", 0.014, 0.042, 8, (0.08, 0.10, 0.43), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"),
        # Closed ceramic seat ring resting on rim (slightly crooked!)
        make_ring_torus("SeatRing", 0.168, 0.022, 18, 7, (0.005, -0.062, 0.436), (0, 0, 0.04), tile="WHITE_APPLIANCE", oval_xy=(1.04, 1.38)),
    ]
    # Raised toilet lid leaning against cistern (proportioned inside cistern height -> total H ~0.78m!)
    lid = [
        make_cyl("RaisedLid", 0.168, 0.024, 18, (0, 0.10, 0.59), (math.pi * 0.5 - 0.14, 0, 0.09), tile="WHITE_APPLIANCE", bevel=0.006),
    ]
    lid[0].scale = Vector((1.00, 1.12, 1.0))
    objs += lid
    return export_prop(objs, out_dir, "Prop_Toilet_V5", pivot_mode="ground")


def build_bathtub_shower(out_dir):
    clear_scene()
    L, W, H = 1.55, 0.74, 0.56
    objs = [
        # Recessed dark plinth kick + clean outer porcelain built-in skirt panels (ZERO coplanar overlap!)
        make_box("ToeKick", (L - 0.04, W - 0.04, 0.06), (0, 0.0, 0.03), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("TubBase", (L - 0.004, W - 0.004, 0.07), (0, 0, 0.095), tile="PORCELAIN_CERAMIC", bevel=0.006),
        # 4 non-overlapping outer walls forming a REAL hollow tub interior (Z: 0.13..0.525)
        make_box("WallFront", (L, 0.085, 0.395), (0, -W * 0.5 + 0.0425, 0.3275), tile="PORCELAIN_CERAMIC", bevel=0.008),
        make_box("WallBack", (L, 0.085, 0.395), (0, W * 0.5 - 0.0425, 0.3275), tile="PORCELAIN_CERAMIC", bevel=0.008),
        make_box("WallLeft", (0.10, W - 0.172, 0.395), (-L * 0.5 + 0.05, 0, 0.3275), tile="PORCELAIN_CERAMIC", bevel=0.006),
        make_box("WallRight", (0.12, W - 0.172, 0.395), (L * 0.5 - 0.06, 0, 0.3275), tile="PORCELAIN_CERAMIC", bevel=0.006),
        # Non-overlapping outer flat deck rim around top perimeter (Z: 0.525..0.561)
        make_box("RimF", (L + 0.008, 0.11, 0.036), (0, -W * 0.5 + 0.055, 0.543), tile="PORCELAIN_CERAMIC", bevel=0.008),
        make_box("RimB", (L + 0.008, 0.11, 0.036), (0, W * 0.5 - 0.055, 0.543), tile="PORCELAIN_CERAMIC", bevel=0.008),
        make_box("RimL", (0.12, W - 0.222, 0.036), (-L * 0.5 + 0.06, 0, 0.543), tile="PORCELAIN_CERAMIC", bevel=0.008),
        make_box("RimR", (0.13, W - 0.222, 0.036), (L * 0.5 - 0.065, 0, 0.543), tile="PORCELAIN_CERAMIC", bevel=0.008),
        # Sloped inner backrest tucked cleanly inside walls + inspection hatch on front skirt
        make_box("SlopeBack", (0.16, W - 0.19, 0.38), (L * 0.5 - 0.21, 0, 0.29), (0, -0.30, 0), tile="PORCELAIN_CERAMIC", bevel=0.018, segs=1, smooth=True),
        make_box("InspHatch", (0.32, 0.012, 0.24), (-0.42, -W * 0.5 - 0.004, 0.28), tile="PORCELAIN_CERAMIC", bevel=0.003),
        # Chrome drain & overflow ring on left end
        make_cyl("Drain", 0.036, 0.012, 12, (-0.54, 0, 0.132), tile="CHROME_STEEL"),
        make_cyl("Overflow", 0.030, 0.012, 12, (-0.67, 0, 0.42), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"),
        # Thermostatic mixer bar & bath spout at left end (-X)
        make_cyl("MixerBar", 0.022, 0.24, 12, (-L * 0.5 + 0.04, 0.0, 0.80), (math.pi * 0.5, 0, 0), tile="CHROME_STEEL"),
        make_cyl("MixerKnob1", 0.026, 0.048, 10, (-L * 0.5 + 0.04, -0.14, 0.80), (math.pi * 0.5, 0, 0), tile="CHROME_STEEL"),
        make_cyl("MixerKnob2", 0.026, 0.048, 10, (-L * 0.5 + 0.04, 0.14, 0.80), (math.pi * 0.5, 0, 0), tile="CHROME_STEEL"),
        make_box("Spout", (0.14, 0.036, 0.026), (-L * 0.5 + 0.09, 0.0, 0.78), tile="CHROME_STEEL", bevel=0.005),
        make_cyl("MixMount1", 0.030, 0.045, 10, (-L * 0.5 + 0.015, -0.06, 0.80), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"),
        make_cyl("MixMount2", 0.030, 0.045, 10, (-L * 0.5 + 0.015, 0.06, 0.80), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"),
        # Tall vertical chrome shower rail + slider + showerhead + curved hose (top at Z == 1.75 m)
        make_cyl("ShowerRail", 0.013, 0.86, 10, (-L * 0.5 + 0.035, 0.10, 1.30), tile="CHROME_STEEL"),
        make_box("RailBrkTop", (0.06, 0.036, 0.036), (-L * 0.5 + 0.02, 0.10, 1.72), tile="CHROME_STEEL", bevel=0.004),
        make_box("RailBrkBot", (0.06, 0.036, 0.036), (-L * 0.5 + 0.02, 0.10, 0.90), tile="CHROME_STEEL", bevel=0.004),
        make_box("Slider", (0.048, 0.044, 0.044), (-L * 0.5 + 0.045, 0.10, 1.56), tile="DARK_PLASTIC_MATTE", bevel=0.005),
        make_cyl("HeadArm", 0.012, 0.14, 8, (-L * 0.5 + 0.095, 0.10, 1.60), (0, 0.95, 0), tile="CHROME_STEEL"),
        make_cyl("ShowerHead", 0.056, 0.026, 14, (-L * 0.5 + 0.16, 0.10, 1.635), (0, 0.52, 0), tile="CHROME_STEEL", r2=0.032),
        make_tube_path("ShowerHose", [
            (-L * 0.5 + 0.05, 0.0, 0.78), (-L * 0.5 + 0.12, 0.04, 0.58),
            (-L * 0.5 + 0.13, 0.10, 0.76), (-L * 0.5 + 0.09, 0.10, 1.18),
            (-L * 0.5 + 0.07, 0.10, 1.53),
        ], radius=0.0085, segs=6, tile="CHROME_STEEL"),
        # Framed half-glass shower screen on REAR rim (+Y) so front view showcases mixer, hose & tub!
        make_box("GlassChannel", (0.028, 0.036, 1.18), (-L * 0.5 + 0.018, W * 0.5 - 0.055, 1.16), tile="CHROME_STEEL", bevel=0.004),
        make_box("GlassBotSeal", (0.72, 0.026, 0.026), (-L * 0.5 + 0.37, W * 0.5 - 0.055, 0.585), tile="CHROME_STEEL", bevel=0.004),
        make_box("GlassTopBar", (0.72, 0.024, 0.022), (-L * 0.5 + 0.37, W * 0.5 - 0.055, 1.74), tile="CHROME_STEEL", bevel=0.004),
        make_box("GlassPane", (0.69, 0.014, 1.13), (-L * 0.5 + 0.375, W * 0.5 - 0.055, 1.162), tile="MIRROR_GLASS", bevel=0.0, uv_mode="fit", uv_axis="Y"),
        make_box("GlassEdge", (0.022, 0.024, 1.16), (-L * 0.5 + 0.725, W * 0.5 - 0.055, 1.162), tile="CHROME_STEEL", bevel=0.004),
    ]
    return export_prop(objs, out_dir, "Prop_BathtubShower_V5", pivot_mode="ground")


def build_nightstand(out_dir):
    clear_scene()
    w, d, h = 0.48, 0.38, 0.56
    objs = []
    # 4 tapered walnut legs (H 0.16 m)
    for lx in (-0.19, 0.19):
        for ly in (-0.14, 0.14):
            objs.append(make_cyl(f"Leg_{lx:.2f}_{ly:.2f}", 0.015, 0.16, 10, (lx, ly, 0.08), tile="WALNUT_VENEER", r2=0.023))
    objs += [
        # Carcass & overhanging top slab
        make_box("Body", (w - 0.02, d - 0.02, 0.37), (0, 0.005, 0.345), tile="OAK_LIGHT", bevel=0.008),
        make_box("TopSlab", (w, d, 0.032), (0, 0, h - 0.016), tile="OAK_LIGHT", bevel=0.007),
        # Upper drawer closed, lower drawer pulled slightly ajar
        make_box("DrawerTop", (w - 0.06, 0.024, 0.145), (0, -0.18, 0.43), tile="WALNUT_VENEER", bevel=0.005),
        make_cyl("KnobTop", 0.015, 0.026, 12, (0, -0.198, 0.43), (math.pi * 0.5, 0, 0), tile="CHROME_STEEL"),
        make_box("DrawerBot", (w - 0.06, 0.024, 0.145), (0, -0.215, 0.26), tile="WALNUT_VENEER", bevel=0.005),
        make_box("DrawerBoxL", (0.016, 0.06, 0.12), (-0.19, -0.185, 0.26), tile="OAK_LIGHT", bevel=0.002),
        make_box("DrawerBoxR", (0.016, 0.06, 0.12), (0.19, -0.185, 0.26), tile="OAK_LIGHT", bevel=0.002),
        make_cyl("KnobBot", 0.015, 0.026, 12, (0, -0.233, 0.26), (math.pi * 0.5, 0, 0), tile="CHROME_STEEL"),
        # Small bedside lamp on left back corner
        make_lathe("LampBase", [(0.064, 0.56), (0.064, 0.58), (0.048, 0.62), (0.034, 0.67), (0.042, 0.72), (0.014, 0.75)], segs=18, loc=(-0.10, 0.04, 0), tile="PORCELAIN_CERAMIC"),
        make_cyl("LampStem", 0.009, 0.10, 10, (-0.10, 0.04, 0.79), tile="CHROME_STEEL"),
        make_hollow_shell_lathe(
            "LampShade",
            outer_rz=[(0.105, 0.76), (0.088, 0.85), (0.072, 0.93)],
            inner_rz=[(0.066, 0.93), (0.082, 0.85), (0.099, 0.76)],
            segs=22, loc=(-0.10, 0.04, 0), tile="CURTAIN_LINEN_WORN",
        ),
        # Retro bedside alarm clock tilted toward front-right
        make_box("ClockBody", (0.11, 0.062, 0.078), (0.12, -0.05, 0.606), (0, 0, -0.24), tile="DARK_PLASTIC_MATTE", bevel=0.008),
        make_box("ClockFace", (0.090, 0.010, 0.056), (0.113, -0.078, 0.606), (0, 0, -0.24), tile="TV_SCREEN_CRACKED", bevel=0.0, uv_subrect=(0.70, 0.10, 0.94, 0.32), uv_axis="Y"),
        make_cyl("ClockFootL", 0.010, 0.014, 8, (0.085, -0.04, 0.567), tile="CHROME_STEEL"),
        make_cyl("ClockFootR", 0.010, 0.014, 8, (0.155, -0.06, 0.567), tile="CHROME_STEEL"),
    ]
    return export_prop(objs, out_dir, "Prop_Nightstand_V5", pivot_mode="ground")


def build_coat_rack(out_dir):
    clear_scene()
    # STRICTLY depth <= 0.32 m! B 0.92 x T 0.32 x H 1.82 m
    w, d, h = 0.92, 0.31, 1.82
    back_y = d * 0.5 - 0.018
    objs = [
        # 2 slender dark steel upright posts + top/bottom crossbars
        make_box("PostL", (0.028, 0.028, h), (-0.43, back_y - 0.01, h * 0.5), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("PostR", (0.028, 0.028, h), (0.43, back_y - 0.01, h * 0.5), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("RailTop", (w - 0.04, 0.026, 0.032), (0, back_y - 0.012, 1.48), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("RailMid", (w - 0.04, 0.026, 0.032), (0, back_y - 0.012, 0.98), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        # Upper hat shelf + brackets + clothes hanging rod
        make_box("HatShelf", (w, 0.24, 0.028), (0, back_y - 0.11, 1.72), tile="OAK_LIGHT", bevel=0.005),
        make_cyl("HangRod", 0.010, w - 0.08, 12, (0, back_y - 0.17, 1.65), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"),
        make_box("RodBrkL", (0.018, 0.16, 0.07), (-0.43, back_y - 0.09, 1.675), tile="DARK_PLASTIC_MATTE", bevel=0.003),
        make_box("RodBrkR", (0.018, 0.16, 0.07), (0.43, back_y - 0.09, 1.675), tile="DARK_PLASTIC_MATTE", bevel=0.003),
        # Lower shoe bench frame (front posts + oak seat + lower wire shoe tier)
        make_box("FrontPostL", (0.028, 0.028, 0.44), (-0.43, -d * 0.5 + 0.022, 0.22), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("FrontPostR", (0.028, 0.028, 0.44), (0.43, -d * 0.5 + 0.022, 0.22), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("SideBarL", (0.026, d - 0.03, 0.026), (-0.43, 0.0, 0.16), tile="DARK_PLASTIC_MATTE", bevel=0.003),
        make_box("SideBarR", (0.026, d - 0.03, 0.026), (0.43, 0.0, 0.16), tile="DARK_PLASTIC_MATTE", bevel=0.003),
        make_box("BenchTop", (w, d, 0.032), (0, 0.0, 0.455), tile="OAK_LIGHT", bevel=0.006),
        # Slatted lower shoe shelf bars
        make_box("ShoeBar1", (w - 0.06, 0.024, 0.016), (0, -0.08, 0.16), tile="DARK_PLASTIC_MATTE", bevel=0.002),
        make_box("ShoeBar2", (w - 0.06, 0.024, 0.016), (0, 0.01, 0.16), tile="DARK_PLASTIC_MATTE", bevel=0.002),
        make_box("ShoeBar3", (w - 0.06, 0.024, 0.016), (0, 0.10, 0.16), tile="DARK_PLASTIC_MATTE", bevel=0.002),
    ]
    # 6 vertical oak wall slats
    for si in range(6):
        sx = -0.35 + si * 0.14
        objs.append(make_box(f"Slat_{si}", (0.105, 0.020, 1.16), (sx, back_y, 1.18), tile="OAK_LIGHT", bevel=0.004))
    # 5 chrome J-hooks staggered across rail
    for hi, hx in enumerate((-0.34, -0.17, 0.0, 0.17, 0.34)):
        objs.append(make_tube_path(
            f"Hook_{hi}",
            [(hx, back_y - 0.015, 1.48), (hx, back_y - 0.075, 1.46), (hx, back_y - 0.085, 1.495)],
            radius=0.007, segs=8, tile="CHROME_STEEL",
        ))
    # 2 pairs of stylized worn shoes on lower shoe shelf
    for si, (sx, sy, yaw, tile_shoe, is_boot) in enumerate([
        (-0.26, -0.01, 0.12, "UPHOLSTERY_NAVY", False),
        (-0.14, 0.01, -0.08, "UPHOLSTERY_NAVY", False),
        (0.14, -0.01, 0.06, "WALNUT_VENEER", True),
        (0.27, 0.01, -0.16, "WALNUT_VENEER", True),
    ]):
        base_z = 0.168
        sp = [
            make_box(f"Sole_{si}", (0.092, 0.245, 0.024), (sx, sy, base_z + 0.012), (0, 0, yaw), tile="PORCELAIN_CERAMIC" if not is_boot else "DARK_PLASTIC_MATTE", bevel=0.006, segs=1),
            make_box(f"Vamp_{si}", (0.084, 0.16, 0.062), (sx, sy - 0.03, base_z + 0.048), (0.08, 0, yaw), tile=tile_shoe, bevel=0.018, segs=1, smooth=True),
            make_box(f"Heel_{si}", (0.080, 0.10, 0.13 if is_boot else 0.085), (sx, sy + 0.06, base_z + (0.082 if is_boot else 0.060)), (0, 0, yaw), tile=tile_shoe, bevel=0.016, segs=1, smooth=True),
        ]
        objs += sp
    return export_prop(objs, out_dir, "Prop_CoatRack_V5", pivot_mode="ground")


def build_radiator(out_dir):
    clear_scene()
    # STRICTLY wall-back at +Y == 0.0, depth <= 0.14 m! B 1.05 x T 0.14 x H 0.62 m
    w, d, h = 1.00, 0.092, 0.58
    objs = [
        # Main radiator core plate mapped with fluted RADIATOR_ENAMEL face-fit
        make_box("CorePanel", (w - 0.04, d - 0.016, h - 0.04), (-0.02, -0.072, h * 0.5 + 0.02), tile="RADIATOR_ENAMEL", bevel=0.006, uv_mode="fit", uv_axis="Y"),
        # Top vent grille cap & bottom header bar
        make_box("TopCap", (w, d + 0.008, 0.028), (-0.02, -0.072, h + 0.014), tile="RADIATOR_ENAMEL", bevel=0.005),
        make_box("TopVentSlot", (w - 0.06, 0.042, 0.010), (-0.02, -0.072, h + 0.026), tile="DARK_PLASTIC_MATTE", bevel=0.002),
        make_box("BotHeader", (w - 0.02, d, 0.030), (-0.02, -0.072, 0.035), tile="RADIATOR_ENAMEL", bevel=0.005),
        # 2 rear wall brackets flush to +Y == 0.0
        make_box("BrkL", (0.042, 0.034, 0.42), (-0.36, -0.017, 0.31), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("BrkR", (0.042, 0.034, 0.42), (0.32, -0.017, 0.31), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        # 18 physical front vertical ribs for crisp raking-light silhouettes
    ]
    for ri in range(18):
        rx = -0.47 + ri * (0.90 / 17.0)
        objs.append(make_box(f"Rib_{ri}", (0.030, 0.024, h - 0.05), (rx, -0.118, h * 0.5 + 0.02), tile="RADIATOR_ENAMEL", bevel=0.008, segs=1))
    # Right-side thermostatic valve head (Heizkorperthermostat) + supply pipe elbow
    objs += [
        make_cyl("ValveNut", 0.020, 0.038, 12, (0.49, -0.072, 0.56), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"),
        make_cyl("Thermostat", 0.027, 0.078, 16, (0.545, -0.072, 0.56), (0, math.pi * 0.5, 0), tile="PORCELAIN_CERAMIC", bevel=0.005),
        make_tube_path("PipeIn", [(0.48, -0.072, 0.56), (0.495, -0.072, 0.48), (0.495, -0.012, 0.48)], radius=0.010, segs=8, tile="CHROME_STEEL"),
        # Bottom-right return pipe elbow + top-left bleed valve
        make_tube_path("PipeOut", [(0.46, -0.072, 0.06), (0.495, -0.072, 0.06), (0.495, -0.012, 0.06)], radius=0.010, segs=8, tile="CHROME_STEEL"),
        make_cyl("BleedValve", 0.014, 0.028, 10, (-0.525, -0.072, 0.56), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"),
    ]
    return export_prop(objs, out_dir, "Prop_Radiator_V5", pivot_mode="wall_back")


def build_wall_frames_mirror(out_dir):
    clear_scene()
    # STRICTLY wall-back at +Y == 0.0, depth <= 0.06 m! B 1.18 x T 0.06 x H 0.72 m
    objs = []
    # Left tall hallway mirror (back flush at Y = 0.0)
    mx = -0.39
    objs += [
        make_box("MirrorBack", (0.38, 0.014, 0.68), (mx, -0.007, 0.36), tile="WALNUT_VENEER", bevel=0.002),
        make_box("MirrorFrL", (0.042, 0.046, 0.72), (mx - 0.175, -0.023, 0.36), tile="WALNUT_VENEER", bevel=0.006),
        make_box("MirrorFrR", (0.042, 0.046, 0.72), (mx + 0.175, -0.023, 0.36), tile="WALNUT_VENEER", bevel=0.006),
        make_box("MirrorFrT", (0.38, 0.046, 0.042), (mx, -0.023, 0.699), tile="WALNUT_VENEER", bevel=0.006),
        make_box("MirrorFrB", (0.38, 0.046, 0.042), (mx, -0.023, 0.021), tile="WALNUT_VENEER", bevel=0.006),
        make_box("MirrorPane", (0.31, 0.012, 0.64), (mx, -0.022, 0.36), tile="MIRROR_GLASS", bevel=0.0, uv_mode="fit", uv_axis="Y"),
    ]
    # Upper-right landscape framed painting — tilted slightly crooked around Y (back stays flat on +Y == 0!)
    px, pz = 0.25, 0.49
    art1 = [
        make_box("Art1Back", (0.48, 0.012, 0.36), (px, -0.006, pz), tile="OAK_LIGHT", bevel=0.002),
        make_box("Art1FrL", (0.032, 0.040, 0.39), (px - 0.23, -0.020, pz), tile="OAK_LIGHT", bevel=0.005),
        make_box("Art1FrR", (0.032, 0.040, 0.39), (px + 0.23, -0.020, pz), tile="OAK_LIGHT", bevel=0.005),
        make_box("Art1FrT", (0.49, 0.040, 0.032), (px, -0.020, pz + 0.18), tile="OAK_LIGHT", bevel=0.005),
        make_box("Art1FrB", (0.49, 0.040, 0.032), (px, -0.020, pz - 0.18), tile="OAK_LIGHT", bevel=0.005),
        make_box("Art1Mat", (0.43, 0.008, 0.33), (px, -0.016, pz), tile="PORCELAIN_CERAMIC", bevel=0.0),
        make_box("Art1Canvas", (0.36, 0.010, 0.26), (px, -0.022, pz), tile="ART_FRAME_CANVAS", bevel=0.0, uv_mode="fit", uv_axis="Y"),
    ]
    transform_group(art1, (px, 0.0, pz), (0, -0.095, 0))
    objs += art1

    # Lower-right smaller framed print with dark frame & warm cropped diptych detail
    qx, qz = 0.36, 0.16
    objs += [
        make_box("Art2Back", (0.32, 0.012, 0.26), (qx, -0.006, qz), tile="DARK_PLASTIC_MATTE", bevel=0.002),
        make_box("Art2FrL", (0.024, 0.034, 0.28), (qx - 0.155, -0.017, qz), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("Art2FrR", (0.024, 0.034, 0.28), (qx + 0.155, -0.017, qz), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("Art2FrT", (0.335, 0.034, 0.024), (qx, -0.017, qz + 0.13), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("Art2FrB", (0.335, 0.034, 0.024), (qx, -0.017, qz - 0.13), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("Art2Mat", (0.29, 0.008, 0.24), (qx, -0.015, qz), tile="PORCELAIN_CERAMIC", bevel=0.0),
        make_box("Art2Canvas", (0.23, 0.010, 0.18), (qx, -0.021, qz), tile="ART_FRAME_CANVAS", bevel=0.0, uv_subrect=(0.18, 0.18, 0.85, 0.72), uv_axis="Y"),
    ]
    return export_prop(objs, out_dir, "Prop_WallFramesMirror_V5", pivot_mode="wall_back")


def _make_pleated_curtain_panel(name, x0, x1, z0, z1, y_back=-0.012, depth=0.068, thick=0.014,
                                pleat_count=4.5, nx=12, nz=3, side_gather=-1, fray_seed=0.0):
    """Builds a closed thick pleated curtain panel with gentle drape gathering & subtle worn bottom hem."""
    bm = bmesh.new()
    front_g, back_g = [], []
    for j in range(nz + 1):
        tz = j / float(nz)  # 0 bottom, 1 top
        f_row, b_row = [], []
        # Subtle inward gather flare & worn uneven hem
        pinch = math.sin(tz * math.pi) * 0.045 * (1.0 - tz * 0.5)
        for i in range(nx + 1):
            tx = i / float(nx)
            x = x0 + (x1 - x0) * tx
            # Pull inner edge slightly outward near middle for softly parted drape
            if side_gather < 0:
                x -= pinch * tx
            else:
                x += pinch * (1.0 - tx)
            hem_drop = (1.0 - tz) * (math.sin(tx * 13.0 + fray_seed) * 0.014 + math.cos(tx * 21.0 + fray_seed) * 0.008)
            z = z0 + (z1 - z0) * tz + hem_drop
            amp = depth * (0.46 + 0.54 * (1.0 - tz * 0.35))
            wave = (math.sin(tx * pleat_count * 2.0 * math.pi) * 0.5 + 0.5) * amp
            yf = y_back - thick - wave
            yb = y_back - wave * 0.45
            f_row.append(bm.verts.new((x, yf, z)))
            b_row.append(bm.verts.new((x, yb, z)))
        front_g.append(f_row)
        back_g.append(b_row)

    for j in range(nz):
        for i in range(nx):
            bm.faces.new((front_g[j][i], front_g[j][i + 1], front_g[j + 1][i + 1], front_g[j + 1][i]))
            bm.faces.new((back_g[j][i], back_g[j + 1][i], back_g[j + 1][i + 1], back_g[j][i + 1]))
    for i in range(nx):
        bm.faces.new((back_g[0][i], back_g[0][i + 1], front_g[0][i + 1], front_g[0][i]))
        bm.faces.new((front_g[nz][i], front_g[nz][i + 1], back_g[nz][i + 1], back_g[nz][i]))
    for j in range(nz):
        bm.faces.new((back_g[j][0], front_g[j][0], front_g[j + 1][0], back_g[j + 1][0]))
        bm.faces.new((front_g[j][nx], back_g[j][nx], back_g[j + 1][nx], front_g[j + 1][nx]))

    return _new_obj_from_bm(name, bm, tile="CURTAIN_LINEN_WORN", uv_mode="fit", uv_axis="Y", smooth=True)


def build_window_curtain(out_dir):
    clear_scene()
    # STRICTLY wall-back at +Y == 0.0, depth <= 0.14 m! B 1.62 x T 0.14 x H 1.55 m
    rod_z = 1.495
    rod_y = -0.075
    objs = [
        # Curtain rod + turned end finials + 3 wall brackets flush at +Y == 0
        make_cyl("Rod", 0.013, 1.54, 14, (0, rod_y, rod_z), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"),
        make_lathe("FinialL", [(0.008, 0.0), (0.024, 0.018), (0.026, 0.032), (0.012, 0.044)], segs=12, loc=(-0.77, rod_y, rod_z), rot=(0, -math.pi * 0.5, 0), tile="DARK_PLASTIC_MATTE"),
        make_lathe("FinialR", [(0.008, 0.0), (0.024, 0.018), (0.026, 0.032), (0.012, 0.044)], segs=12, loc=(0.77, rod_y, rod_z), rot=(0, math.pi * 0.5, 0), tile="DARK_PLASTIC_MATTE"),
        make_box("BrkBaseL", (0.032, 0.012, 0.068), (-0.64, -0.006, rod_z), tile="DARK_PLASTIC_MATTE", bevel=0.003),
        make_box("BrkArmL", (0.018, 0.078, 0.022), (-0.64, -0.042, rod_z), tile="CHROME_STEEL", bevel=0.003),
        make_box("BrkBaseC", (0.030, 0.012, 0.060), (0.0, -0.006, rod_z), tile="DARK_PLASTIC_MATTE", bevel=0.003),
        make_box("BrkArmC", (0.016, 0.078, 0.020), (0.0, -0.042, rod_z), tile="CHROME_STEEL", bevel=0.003),
        make_box("BrkBaseR", (0.032, 0.012, 0.068), (0.64, -0.006, rod_z), tile="DARK_PLASTIC_MATTE", bevel=0.003),
        make_box("BrkArmR", (0.018, 0.078, 0.022), (0.64, -0.042, rod_z), tile="CHROME_STEEL", bevel=0.003),
        # Thick pleated left & right worn linen curtains (subtle asymmetric parting!)
        _make_pleated_curtain_panel("CurtainL", -0.74, -0.28, 0.02, 1.485, y_back=-0.022, depth=0.068, thick=0.014, pleat_count=4.0, side_gather=-1, fray_seed=0.4),
        _make_pleated_curtain_panel("CurtainR", 0.24, 0.74, 0.00, 1.485, y_back=-0.022, depth=0.072, thick=0.014, pleat_count=4.5, side_gather=1, fray_seed=2.1),
    ]
    # Curtain rings along rod
    for rx in (-0.72, -0.58, -0.44, -0.30, 0.26, 0.42, 0.58, 0.72):
        objs.append(make_ring_torus(f"Ring_{rx:.2f}", 0.021, 0.004, 10, 5, (rx, rod_y, rod_z), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"))
    return export_prop(objs, out_dir, "Prop_WindowCurtain_V5", pivot_mode="wall_back")


def build_tipped_chair(out_dir):
    clear_scene()
    # Upright slatted wooden chair built cleanly first, then rotated onto its side on floor!
    objs = [
        # Seat frame & upholstered inset cushion
        make_box("SeatFrame", (0.43, 0.42, 0.036), (0, 0.0, 0.44), tile="OAK_LIGHT", bevel=0.007),
        make_box("SeatPad", (0.37, 0.36, 0.024), (0, -0.01, 0.464), tile="UPHOLSTERY_TAUPE", bevel=0.008),
        # Front legs & rear stiles continuing up to backrest
        make_box("LegFL", (0.036, 0.036, 0.44), (-0.18, -0.175, 0.22), tile="OAK_LIGHT", bevel=0.005),
        make_box("LegFR", (0.036, 0.036, 0.44), (0.18, -0.175, 0.22), tile="OAK_LIGHT", bevel=0.005),
        make_box("LegBL", (0.036, 0.036, 0.44), (-0.18, 0.175, 0.22), tile="OAK_LIGHT", bevel=0.005),
        make_box("LegBR", (0.036, 0.036, 0.44), (0.18, 0.175, 0.22), tile="OAK_LIGHT", bevel=0.005),
        make_box("BackStileL", (0.034, 0.036, 0.42), (-0.18, 0.20, 0.64), (-0.12, 0, 0), tile="OAK_LIGHT", bevel=0.005),
        make_box("BackStileR", (0.034, 0.036, 0.42), (0.18, 0.20, 0.64), (-0.12, 0, 0), tile="OAK_LIGHT", bevel=0.005),
        # Lower stretchers
        make_box("StretchL", (0.022, 0.33, 0.028), (-0.18, 0.0, 0.15), tile="OAK_LIGHT", bevel=0.004),
        make_box("StretchR", (0.022, 0.33, 0.028), (0.18, 0.0, 0.15), tile="OAK_LIGHT", bevel=0.004),
        make_box("StretchF", (0.34, 0.022, 0.028), (0.0, -0.175, 0.15), tile="OAK_LIGHT", bevel=0.004),
        make_box("StretchB", (0.34, 0.022, 0.028), (0.0, 0.175, 0.18), tile="OAK_LIGHT", bevel=0.004),
        # 3 horizontal slatted backrest rails
        make_box("Slat1", (0.35, 0.018, 0.056), (0.0, 0.194, 0.59), (-0.12, 0, 0), tile="OAK_LIGHT", bevel=0.005),
        make_box("Slat2", (0.35, 0.018, 0.056), (0.0, 0.207, 0.70), (-0.12, 0, 0), tile="OAK_LIGHT", bevel=0.005),
        make_box("Slat3", (0.35, 0.022, 0.072), (0.0, 0.220, 0.81), (-0.12, 0, 0), tile="OAK_LIGHT", bevel=0.006),
    ]
    # Tip cleanly onto its side (lying across X, backrest & legs clearly readable!)
    transform_group(objs, (0, 0, 0.44), (0.04, 1.54, 0.16))
    return export_prop(objs, out_dir, "Prop_TippedChair_V5", pivot_mode="ground")


def build_office_chair_monitor(out_dir):
    clear_scene()
    # Compact unit: B ~0.78 x T ~0.72 x H ~1.05 m
    objs = []
    # 1) Minimal compact dark-frame PC desk return at rear (+Y) supporting monitor, keyboard & mouse
    desk_y = 0.19
    desk_objs = [
        make_box("DeskTop", (0.74, 0.30, 0.028), (0.0, desk_y, 0.72), tile="OAK_LIGHT", bevel=0.005),
        make_box("DeskModesty", (0.68, 0.018, 0.26), (0.0, desk_y + 0.125, 0.58), tile="WALNUT_VENEER", bevel=0.003),
        make_box("DeskLegL", (0.026, 0.026, 0.71), (-0.34, desk_y + 0.11, 0.355), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("DeskLegR", (0.026, 0.026, 0.71), (0.34, desk_y + 0.11, 0.355), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("DeskFootL", (0.028, 0.26, 0.024), (-0.34, desk_y, 0.012), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("DeskFootR", (0.028, 0.26, 0.024), (0.34, desk_y, 0.012), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        # Monitor stand + widescreen monitor (top reaches ~1.05 m!)
        make_box("MonBase", (0.19, 0.14, 0.014), (-0.04, desk_y + 0.04, 0.741), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("MonNeck", (0.042, 0.028, 0.16), (-0.04, desk_y + 0.075, 0.82), (-0.12, 0, 0), tile="CHROME_STEEL", bevel=0.004),
        make_box("MonBody", (0.48, 0.028, 0.29), (-0.04, desk_y + 0.055, 0.905), (-0.05, 0, 0.12), tile="DARK_PLASTIC_MATTE", bevel=0.006),
        make_box("MonScreen", (0.45, 0.012, 0.258), (-0.042, desk_y + 0.042, 0.905), (-0.05, 0, 0.12), tile="TV_SCREEN_CRACKED", bevel=0.0, uv_mode="fit", uv_axis="Y"),
        # Slim keyboard & wireless mouse
        make_box("Keyboard", (0.34, 0.115, 0.016), (-0.04, desk_y - 0.065, 0.742), (0.06, 0, 0.08), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("KeyBlock", (0.31, 0.088, 0.008), (-0.04, desk_y - 0.064, 0.750), (0.06, 0, 0.08), tile="CHROME_STEEL", bevel=0.002),
        make_box("Mouse", (0.055, 0.092, 0.024), (0.21, desk_y - 0.065, 0.744), (0, 0, -0.22), tile="DARK_PLASTIC_MATTE", bevel=0.010, smooth=True),
    ]
    objs += desk_objs

    # 2) Swivel office chair tucked neatly at front edge (compact ~0.73m depth!)
    ch_piv = Vector((0.10, -0.09, 0.0))
    ch_parts = [
        make_cyl("GasBase", 0.036, 0.08, 12, (0, 0, 0.09), tile="DARK_PLASTIC_MATTE"),
        make_cyl("GasLift", 0.022, 0.28, 12, (0, 0, 0.27), tile="CHROME_STEEL"),
        make_box("TiltBox", (0.18, 0.20, 0.065), (0, 0.02, 0.41), tile="DARK_PLASTIC_MATTE", bevel=0.008),
        make_box("ChairSeat", (0.44, 0.42, 0.075), (0, 0.0, 0.465), tile="UPHOLSTERY_NAVY", bevel=0.022, segs=2, smooth=True),
        # Curved backrest spine & navy contoured backrest
        make_tube_path("BackSpine", [(0, 0.14, 0.42), (0, 0.24, 0.48), (0, 0.245, 0.66), (0, 0.23, 0.78)], radius=0.018, segs=8, tile="DARK_PLASTIC_MATTE"),
        make_box("ChairBack", (0.39, 0.068, 0.44), (0, 0.21, 0.76), (-0.12, 0, 0), tile="UPHOLSTERY_NAVY", bevel=0.022, segs=2, smooth=True),
        # T-armrests
        make_box("ArmPostL", (0.026, 0.032, 0.18), (-0.235, 0.01, 0.54), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("ArmPostR", (0.026, 0.032, 0.18), (0.235, 0.01, 0.54), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("ArmPadL", (0.056, 0.24, 0.028), (-0.235, 0.0, 0.63), tile="DARK_PLASTIC_MATTE", bevel=0.008),
        make_box("ArmPadR", (0.056, 0.24, 0.028), (0.235, 0.0, 0.63), tile="DARK_PLASTIC_MATTE", bevel=0.008),
    ]
    # 5-star caster base legs + twin-wheel casters
    for i in range(5):
        ang = (2.0 * math.pi * i) / 5.0 + 0.3
        dx, dy = math.cos(ang) * 0.22, math.sin(ang) * 0.22
        ch_parts.append(make_tube_path(f"StarArm_{i}", [(0, 0, 0.105), (dx * 0.6, dy * 0.6, 0.088), (dx, dy, 0.052)], radius=0.017, segs=8, tile="DARK_PLASTIC_MATTE"))
        ch_parts.append(make_cyl(f"CasterStem_{i}", 0.011, 0.032, 8, (dx, dy, 0.044), tile="CHROME_STEEL"))
        ch_parts.append(make_cyl(f"Caster_{i}", 0.024, 0.032, 12, (dx, dy, 0.024), (math.pi * 0.5, 0, ang), tile="DARK_PLASTIC_MATTE"))
    transform_group(ch_parts, (0, 0, 0), (0, 0, 2.52), offset=ch_piv)
    objs += ch_parts
    return export_prop(objs, out_dir, "Prop_OfficeChairMonitor_V5", pivot_mode="ground")


def build_shop_checkout(out_dir):
    clear_scene()
    # Supermarket checkout counter: B 1.75 x T 0.76 x H 0.96 m
    w, d = 1.75, 0.74
    objs = [
        # Recessed kick base & white/red supermarket cabinet shell
        make_box("KickBase", (w - 0.08, d - 0.08, 0.10), (0, 0, 0.05), tile="DARK_PLASTIC_MATTE", bevel=0.005),
        make_box("CabBody", (w - 0.02, d - 0.04, 0.64), (0, 0, 0.42), tile="WHITE_APPLIANCE", bevel=0.012),
        # Red supermarket accent brand stripe front & end cap
        make_box("AccentF", (w - 0.01, 0.022, 0.14), (0, -d * 0.5 + 0.02, 0.56), tile="TOOL_RED_METAL", bevel=0.004),
        make_box("AccentL", (0.022, d - 0.04, 0.14), (-w * 0.5 + 0.01, 0, 0.56), tile="TOOL_RED_METAL", bevel=0.004),
        make_box("BumperF", (w, 0.034, 0.045), (0, -d * 0.5 + 0.008, 0.73), tile="DARK_PLASTIC_MATTE", bevel=0.008),
        make_box("BumperB", (w, 0.034, 0.045), (0, d * 0.5 - 0.008, 0.73), tile="DARK_PLASTIC_MATTE", bevel=0.008),
        # Main deck top plate
        make_box("DeckTop", (w, d, 0.038), (0, 0, 0.755), tile="CHROME_STEEL", bevel=0.006),
        # Black rubber conveyor belt (left ~0.94 m) with raised side guide rails
        make_box("Belt", (0.94, 0.44, 0.016), (-0.37, -0.02, 0.782), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_box("BeltRailF", (0.96, 0.028, 0.044), (-0.37, -0.254, 0.794), tile="CHROME_STEEL", bevel=0.005),
        make_box("BeltRailB", (0.96, 0.028, 0.044), (-0.37, 0.214, 0.794), tile="CHROME_STEEL", bevel=0.005),
        make_box("BeltStopL", (0.032, 0.48, 0.044), (-0.855, -0.02, 0.794), tile="DARK_PLASTIC_MATTE", bevel=0.005),
        # Two triangular/prism customer dividers (Warentrenner) on belt
        make_box("DividerRed", (0.034, 0.30, 0.028), (-0.52, -0.02, 0.804), (0, 0, 0.08), tile="TOOL_RED_METAL", bevel=0.006),
        make_box("DividerNavy", (0.034, 0.30, 0.028), (-0.18, -0.03, 0.804), (0, 0, -0.14), tile="UPHOLSTERY_NAVY", bevel=0.006),
        # Scanner glass bed flush in cashier zone
        make_box("ScannerFrame", (0.28, 0.36, 0.018), (0.24, -0.02, 0.781), tile="CHROME_STEEL", bevel=0.004),
        make_box("ScannerGlass", (0.22, 0.28, 0.014), (0.24, -0.02, 0.786), tile="TV_SCREEN_CRACKED", bevel=0.0, uv_subrect=(0.68, 0.08, 0.96, 0.34), uv_axis="Z"),
        # Cash drawer under scanner facing cashier (+Y)
        make_box("CashDrawer", (0.36, 0.024, 0.12), (0.24, d * 0.5 - 0.02, 0.65), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        # Stainless sloped bagging area (right side) + divider rail
        make_box("BagTray", (0.44, 0.52, 0.032), (0.64, -0.02, 0.768), (0, 0.04, 0), tile="CHROME_STEEL", bevel=0.006),
        make_box("BagLipR", (0.026, 0.54, 0.056), (0.86, -0.02, 0.786), tile="DARK_PLASTIC_MATTE", bevel=0.005),
        make_box("BagLipF", (0.44, 0.024, 0.056), (0.64, -0.285, 0.788), tile="DARK_PLASTIC_MATTE", bevel=0.005),
        # Low-profile POS touchscreen monitor & card payment terminal (top at EXACT H ~0.96 m!)
        make_cyl("PosStem", 0.018, 0.12, 10, (0.22, 0.21, 0.82), tile="CHROME_STEEL"),
        make_box("PosMonitor", (0.24, 0.026, 0.16), (0.22, 0.20, 0.885), (-0.36, 0, -0.35), tile="DARK_PLASTIC_MATTE", bevel=0.006),
        make_box("PosScreen", (0.21, 0.010, 0.132), (0.216, 0.188, 0.889), (-0.36, 0, -0.35), tile="TV_SCREEN_CRACKED", bevel=0.0, uv_subrect=(0.68, 0.08, 0.96, 0.34), uv_axis="Y"),
        make_cyl("CardPost", 0.013, 0.09, 10, (0.14, -0.22, 0.82), tile="DARK_PLASTIC_MATTE"),
        make_box("CardTerm", (0.092, 0.14, 0.032), (0.14, -0.22, 0.865), (0.38, 0, 0.32), tile="DARK_PLASTIC_MATTE", bevel=0.006),
    ]
    return export_prop(objs, out_dir, "Prop_ShopCheckout_V5", pivot_mode="ground")


def build_tool_cart_compressor(out_dir):
    clear_scene()
    # Combined workshop unit: B 1.12 x T 0.56 x H 0.96 m
    objs = []
    # 1) Red rolling 5-drawer tool cart (left side, X = -0.22)
    cx = -0.22
    cw, cd = 0.64, 0.44
    # 4 industrial swivel casters (height 0.11 m)
    for lx in (-0.25, 0.25):
        for ly in (-0.16, 0.16):
            objs.append(make_box(f"CPlate_{lx:.2f}_{ly:.2f}", (0.07, 0.07, 0.018), (cx + lx, ly, 0.105), tile="CHROME_STEEL", bevel=0.0))
            objs.append(make_cyl(f"CWheel_{lx:.2f}_{ly:.2f}", 0.048, 0.034, 10, (cx + lx, ly, 0.048), (math.pi * 0.5, 0, 0), tile="DARK_PLASTIC_MATTE"))
            objs.append(make_cyl(f"CHub_{lx:.2f}_{ly:.2f}", 0.022, 0.038, 8, (cx + lx, ly, 0.048), (math.pi * 0.5, 0, 0), tile="TOOL_RED_METAL"))
    objs += [
        make_box("CartBody", (cw, cd, 0.72), (cx, 0.0, 0.47), tile="TOOL_RED_METAL", bevel=0.010),
        make_box("CartTopRim", (cw + 0.016, cd + 0.016, 0.036), (cx, 0.0, 0.845), tile="TOOL_RED_METAL", bevel=0.005),
        make_box("RubberMat", (cw - 0.02, cd - 0.02, 0.014), (cx, 0.0, 0.866), tile="DARK_PLASTIC_MATTE", bevel=0.0),
        # Tubular chrome push handle on left side (-X) bringing top slightly up to ~0.91 m
        make_tube_path("PushHandle", [(cx - cw * 0.5, -0.14, 0.82), (cx - cw * 0.5 - 0.068, -0.14, 0.86), (cx - cw * 0.5 - 0.068, 0.14, 0.86), (cx - cw * 0.5, 0.14, 0.82)], radius=0.013, segs=6, tile="CHROME_STEEL"),
        # Small spray can & oil bottle resting flush on top rubber mat (top Z ~0.96 m!)
        make_cyl("SprayCan", 0.028, 0.074, 10, (cx - 0.16, 0.06, 0.910), tile="CHROME_STEEL"),
        make_cyl("SprayCap", 0.029, 0.020, 10, (cx - 0.16, 0.06, 0.950), tile="TOOL_RED_METAL"),
        make_box("OilBottle", (0.075, 0.048, 0.076), (cx + 0.18, -0.05, 0.911), (0, 0, 0.35), tile="DARK_PLASTIC_MATTE", bevel=0.006),
    ]
    # 5 stacked red drawers with aluminum edge pulls (2nd from top slightly ajar with wrench!)
    drawer_zs = [(0.19, 0.13), (0.34, 0.13), (0.48, 0.11), (0.60, 0.095), (0.72, 0.095)]
    for di, (dz, dh) in enumerate(drawer_zs):
        pull = -0.068 if di == 3 else 0.0
        objs.append(make_box(f"Drawer_{di}", (cw - 0.05, 0.024, dh - 0.008), (cx, -cd * 0.5 + 0.002 + pull, dz), tile="TOOL_RED_METAL", bevel=0.004))
        objs.append(make_box(f"Pull_{di}", (cw - 0.10, 0.018, 0.016), (cx, -cd * 0.5 - 0.012 + pull, dz + dh * 0.25), tile="CHROME_STEEL", bevel=0.003))
        if di == 3:
            objs.append(make_box("OpenTraySideL", (0.014, 0.08, 0.065), (cx - 0.27, -cd * 0.5 - 0.02, dz - 0.01), tile="DARK_PLASTIC_MATTE", bevel=0.002))
            objs.append(make_box("OpenTraySideR", (0.014, 0.08, 0.065), (cx + 0.27, -cd * 0.5 - 0.02, dz - 0.01), tile="DARK_PLASTIC_MATTE", bevel=0.002))
            objs.append(make_box("Wrench", (0.20, 0.022, 0.010), (cx - 0.04, -cd * 0.5 - 0.032, dz + 0.012), (0, 0, 0.14), tile="CHROME_STEEL", bevel=0.002))

    # 2) Compact horizontal air compressor standing right beside the cart (+X)
    kx, ky = 0.34, 0.03
    objs += [
        make_capsule_tank("CompTank", 0.125, 0.44, segs=12, cap_rings=2, loc=(kx, ky, 0.215), rot=(math.pi * 0.5, 0, 0), tile="TOOL_RED_METAL"),
        # Rear rubberized wheels + front vibration pad foot
        make_cyl("CompWhL", 0.082, 0.030, 12, (kx - 0.145, ky + 0.13, 0.082), (0, math.pi * 0.5, 0), tile="DARK_PLASTIC_MATTE"),
        make_cyl("CompWhR", 0.082, 0.030, 12, (kx + 0.145, ky + 0.13, 0.082), (0, math.pi * 0.5, 0), tile="DARK_PLASTIC_MATTE"),
        make_cyl("CompAxle", 0.010, 0.32, 6, (kx, ky + 0.13, 0.082), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"),
        make_cyl("CompFoot", 0.028, 0.10, 8, (kx, ky - 0.11, 0.05), tile="DARK_PLASTIC_MATTE"),
        # Welded tank top cradle + finned motor + pump head + gauge + handle
        make_box("CompSaddle", (0.14, 0.22, 0.028), (kx, ky, 0.342), tile="DARK_PLASTIC_MATTE", bevel=0.004),
        make_cyl("CompMotor", 0.072, 0.15, 12, (kx, ky + 0.04, 0.425), (math.pi * 0.5, 0, 0), tile="DARK_PLASTIC_MATTE", bevel=0.0),
        make_box("CompPump", (0.092, 0.095, 0.13), (kx, ky - 0.07, 0.425), tile="CHROME_STEEL", bevel=0.006),
        make_cyl("GaugeBezel", 0.030, 0.024, 10, (kx - 0.068, ky - 0.08, 0.48), (0, math.pi * 0.5, 0), tile="CHROME_STEEL"),
        make_cyl("GaugeFace", 0.023, 0.026, 10, (kx - 0.070, ky - 0.08, 0.48), (0, math.pi * 0.5, 0), tile="PORCELAIN_CERAMIC"),
        make_tube_path("CompHandle", [(kx - 0.075, ky - 0.16, 0.29), (kx - 0.075, ky - 0.21, 0.46), (kx + 0.075, ky - 0.21, 0.46), (kx + 0.075, ky - 0.16, 0.29)], radius=0.011, segs=6, tile="DARK_PLASTIC_MATTE"),
        # Coiled air hose loop draped across compressor front
        make_tube_path("AirHose", [
            (kx + 0.055, ky - 0.08, 0.45), (kx + 0.14, ky - 0.14, 0.36),
            (kx + 0.12, ky - 0.20, 0.24), (kx + 0.01, ky - 0.18, 0.19),
            (kx - 0.04, ky - 0.10, 0.29),
        ], radius=0.008, segs=6, tile="DARK_PLASTIC_MATTE"),
    ]
    return export_prop(objs, out_dir, "Prop_ToolCartCompressor_V5", pivot_mode="ground")


# ---------------------------------------------------------------------------
# Registry & Look-Dev Sheet Configuration
# ---------------------------------------------------------------------------

ASSET_BUILDERS = {
    "Prop_TvSideboard_V5": build_tv_sideboard,
    "Prop_Bookshelf_V5": build_bookshelf,
    "Prop_Armchair_V5": build_armchair,
    "Prop_FloorLamp_V5": build_floor_lamp,
    "Prop_Rug_V5": build_rug,
    "Prop_Fridge_V5": build_fridge,
    "Prop_WashingMachine_V5": build_washing_machine,
    "Prop_Toilet_V5": build_toilet,
    "Prop_BathtubShower_V5": build_bathtub_shower,
    "Prop_Nightstand_V5": build_nightstand,
    "Prop_CoatRack_V5": build_coat_rack,
    "Prop_Radiator_V5": build_radiator,
    "Prop_WallFramesMirror_V5": build_wall_frames_mirror,
    "Prop_WindowCurtain_V5": build_window_curtain,
    "Prop_TippedChair_V5": build_tipped_chair,
    "Prop_OfficeChairMonitor_V5": build_office_chair_monitor,
    "Prop_ShopCheckout_V5": build_shop_checkout,
    "Prop_ToolCartCompressor_V5": build_tool_cart_compressor,
}

LOOKDEV_ITEMS = [
    ("Prop_TvSideboard_V5", "01 TV SIDEBOARD", 28, 18, 3.05),
    ("Prop_Bookshelf_V5", "02 BOOKSHELF", 26, 15, 4.05),
    ("Prop_Armchair_V5", "03 ARMCHAIR", 34, 22, 3.10),
    ("Prop_FloorLamp_V5", "04 FLOOR LAMP", 28, 14, 4.30),
    ("Prop_Rug_V5", "05 RUG", 24, 52, 2.75),
    ("Prop_Fridge_V5", "06 FRIDGE", -30, 14, 4.25),
    ("Prop_WashingMachine_V5", "07 WASHING MACH", 28, 18, 3.15),
    ("Prop_Toilet_V5", "08 TOILET", 36, 22, 3.30),
    ("Prop_BathtubShower_V5", "09 BATHTUB SHWR", 32, 25, 3.35),
    ("Prop_Nightstand_V5", "10 NIGHTSTAND", 32, 20, 3.75),
    ("Prop_CoatRack_V5", "11 COAT RACK", 30, 14, 4.25),
    ("Prop_Radiator_V5", "12 RADIATOR", 24, 16, 3.05),
    ("Prop_WallFramesMirror_V5", "13 FRAMES MIRR", 18, 10, 2.95),
    ("Prop_WindowCurtain_V5", "14 WIN CURTAIN", 18, 12, 3.35),
    ("Prop_TippedChair_V5", "15 TIPPED CHAIR", 34, 28, 2.95),
    ("Prop_OfficeChairMonitor_V5", "16 OFFICE PC", 38, 22, 3.35),
    ("Prop_ShopCheckout_V5", "17 CHECKOUT", 32, 24, 3.05),
    ("Prop_ToolCartCompressor_V5", "18 TOOL CART", 30, 20, 3.25),
]


def render_interior_v5_lookdev(out_dir=DEFAULT_OUT, lookdev_out=None, samples=20):
    items = [
        {
            "fbx": os.path.join(out_dir, f"{name}.fbx"),
            "label": label,
            "yaw_deg": yaw,
            "pitch_deg": pitch,
            "dist_mul": dist,
        }
        for name, label, yaw, pitch, dist in LOOKDEV_ITEMS
    ]
    if not lookdev_out:
        lookdev_out = os.path.join(REPO_ROOT, "Temp", "lookdev_01_interior_v5.png")
    os.makedirs(os.path.dirname(os.path.abspath(lookdev_out)), exist_ok=True)
    baker.render_lookdev_sheet_v5(
        items, lookdev_out, cols=4, cell_w=560, cell_h=380, samples=samples, atlas_dir=baker.ATLAS_DIR
    )


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=DEFAULT_OUT)
    parser.add_argument("--all", action="store_true")
    parser.add_argument("--lookdev", action="store_true")
    parser.add_argument("--lookdev-out", default="")
    parser.add_argument("--samples", type=int, default=20)
    parser.add_argument("--only", nargs="*", default=[])
    args, _ = parser.parse_known_args(argv)

    os.makedirs(args.out, exist_ok=True)
    if args.only:
        targets = [k.removesuffix(".fbx") for k in args.only]
    elif args.all or not args.lookdev:
        targets = list(ASSET_BUILDERS.keys())
    else:
        targets = []

    stats = []
    for key in targets:
        if key not in ASSET_BUILDERS:
            raise ValueError(f"Unknown V5 interior prop '{key}'.")
        st = ASSET_BUILDERS[key](args.out)
        if st:
            stats.append(st)

    if stats:
        tris_list = [s["tris"] for s in stats]
        avg_t = sum(tris_list) / float(len(tris_list))
        print(
            f"[V5 INT] SUMMARY: {len(stats)}/{len(ASSET_BUILDERS)} exported -> {args.out} "
            f"| tris min={min(tris_list)} max={max(tris_list)} avg={avg_t:.1f}"
        )

    if args.lookdev:
        render_interior_v5_lookdev(args.out, lookdev_out=args.lookdev_out or None, samples=args.samples)


if __name__ == "__main__":
    main()
