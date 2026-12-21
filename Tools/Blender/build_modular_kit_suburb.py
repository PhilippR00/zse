"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Modular 2m Architecture Kit + Linden-Apotheke Landmark & Legacy Pharmacy Props
Single-owner builder for all Mod_* modules, Landmark_LindenApotheke_Fascia.fbx, and 5 legacy pharmacy props.

Key v4 Upgrades:
  - ZERO Z-fighting: exact flush 2.000m outer/inner edges, unified cutout wall shells (no overlapping ExtL/ExtR/ExtTop seams),
    recessed internal light-tight seam baffle buried inside wall cavity.
  - Deep Central European architectural depth: 0.18m recessed window reveals, sloped exterior sill with drip edge (Tropfkante),
    soldier/lintel header, profiled multi-chamber window frames (Kämpfer + Kreuzsprossen), interior sill, reflective glass
    (Mat_WindowGlass_Clear).
  - NEW broken window variants (Mod_Wall_Ext_WindowBroken_Clinker_2m / Plaster_2m) with ajar sash, jagged glass shards & spalled chip.
  - Upgraded boarded windows (broken glass behind + 5 unevenly tilted beveled planks + visible nail heads).
  - Deep 0.35m storefront niche (Mod_Wall_Ext_ShopWindow_*_2m) with plinth wall, metal posts, display shelf, glass & roller shutter.
  - Exact 1.52m x 2.38m clear doorway opening on Door walls (jambs sit outside the clear NavMesh opening!).
  - Coffered cassette door leaf (Mod_Door_Leaf) with handles/escutcheons on both sides & 3 hinge barrels on pivot X=0.
  - Mod_Stair_Flight_6m keeps ZERO Handrail*/Post_* child objects (Audit Issue #7!) with beveled treads & smooth soffit.
  - NEW Mod_EntranceSteps_2m (massive -1.40m foundation plinth against slope floating + 3 granite steps + tubular handrails).
  - OG-Plinth Fix: NO hard grey ExtPlinth strip baked into Clinker wall modules (plinth comes from foundation & shader).
  - Inverted LINEAR Vertex Colors ("Col") on all modules matching ZSE_EnvironmentPBR v2:
      R = 1 - grime (under sill & eaves), G = 1 - moss (plinth), B = 1 - edge wear (corners/bevels/nosings).
  - Explicit profile=0.5 on ALL bmesh.ops.bevel(...) calls for Blender 5.0.

Coordinate Convention (Blender -> Unity with axis_forward='-Z', axis_up='Y', bake_space_transform=True):
  Blender +X -> Unity -X
  Blender +Y -> Unity +Z (Exterior side of wall modules! Unity rotY=0 -> North, 90 -> East, 180 -> South, 270 -> West)
  Blender +Z -> Unity +Y (Up)

Run via:
  blender --background --python Tools/Blender/build_modular_kit_suburb.py -- Assets/_Project/Art/Models/Architecture
Optional look-dev render:
  blender --background --python Tools/Blender/build_modular_kit_suburb.py -- Assets/_Project/Art/Models/Architecture --lookdev Temp/lookdev_v4_architecture.png
"""

import math
import os
import random
import sys
import bpy
import bmesh
from mathutils import Vector, Euler, Matrix

CS = 2.0        # Grid cell size (m) — exact flush outer bounds
FH = 3.5        # Floor height (m)
WT_EXT = 0.28   # Exterior wall thickness (m)
WT_INT = 0.18   # Interior wall thickness (m)
DOOR_W = 1.52   # EXACT clear doorway width (m) — First-Person + NavMesh contract
DOOR_H = 2.38   # EXACT clear doorway height (m)
INT_H = FH - 0.08  # 3.42m — ends cleanly inside CeilingSlab (3.32..3.48m, BUG-024 fix!)


# ---------------------------------------------------------------------------
# Scene, Material, UV & Vertex-Color Helpers
# ---------------------------------------------------------------------------

def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


MATERIAL_DEFAULTS = {
    "Slot_ExtWall": (0.56, 0.31, 0.24, 1.0, 0.85, 0.0, 0.0),
    "Slot_IntWall": (0.80, 0.78, 0.73, 1.0, 0.88, 0.0, 0.0),
    "Slot_IntTrim": (0.86, 0.84, 0.80, 1.0, 0.45, 0.0, 0.0),
    "Slot_WindowFrame": (0.88, 0.87, 0.84, 1.0, 0.35, 0.0, 0.0),
    "Slot_Roof": (0.28, 0.29, 0.31, 1.0, 0.72, 0.0, 0.0),
    "Mat_Concrete": (0.52, 0.51, 0.49, 1.0, 0.82, 0.0, 0.0),
    "Mat_ClinkerBrick": (0.50, 0.25, 0.19, 1.0, 0.82, 0.0, 0.0),
    "Mat_RoofSlate": (0.22, 0.24, 0.27, 1.0, 0.65, 0.0, 0.0),
    "Mat_Trim_Zinc": (0.48, 0.51, 0.54, 1.0, 0.38, 0.82, 0.0),
    "Mat_MetalDark": (0.16, 0.17, 0.19, 1.0, 0.42, 0.78, 0.0),
    "Mat_WoodWeathered": (0.34, 0.26, 0.19, 1.0, 0.86, 0.0, 0.0),
    "Mat_Wood_PaintedDoor": (0.28, 0.36, 0.32, 1.0, 0.42, 0.0, 0.0),
    "Mat_WindowDark": (0.05, 0.07, 0.09, 1.0, 0.12, 0.25, 0.0),
    "Mat_WindowGlass_Clear": (0.58, 0.68, 0.72, 1.0, 0.08, 0.0, 0.78),
    "Mat_Interior_WallPlaster": (0.82, 0.80, 0.76, 1.0, 0.90, 0.0, 0.0),
    "Mat_Interior_FloorConcrete": (0.46, 0.45, 0.43, 1.0, 0.78, 0.0, 0.0),
    "Mat_Furn_MutedWood": (0.42, 0.32, 0.23, 1.0, 0.55, 0.0, 0.0),
    "Mat_Furn_SteelGrey": (0.36, 0.38, 0.40, 1.0, 0.38, 0.72, 0.0),
    "Mat_Furn_Cardboard": (0.58, 0.46, 0.32, 1.0, 0.88, 0.0, 0.0),
    "Mat_Furn_MutedFabric": (0.30, 0.35, 0.38, 1.0, 0.92, 0.0, 0.0),
    "Mat_MedicalRed": (0.68, 0.14, 0.14, 1.0, 0.45, 0.0, 0.0),
    "Mat_EmissiveRedCross": (0.88, 0.08, 0.08, 1.0, 0.25, 0.0, 0.0),
    "Mat_SignApotheke": (0.90, 0.89, 0.86, 1.0, 0.35, 0.0, 0.0),
    "Mat_SignQuarantine": (0.82, 0.68, 0.18, 1.0, 0.48, 0.0, 0.0),
}


def get_or_create_material(name: str):
    mat = bpy.data.materials.get(name)
    if mat is None:
        r, g, b, a, rough, metal, trans = MATERIAL_DEFAULTS.get(name, (0.5, 0.5, 0.5, 1.0, 0.75, 0.0, 0.0))
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (r, g, b, a)
            bsdf.inputs["Roughness"].default_value = rough
            bsdf.inputs["Metallic"].default_value = metal
            if trans > 0.0 and "Transmission Weight" in bsdf.inputs:
                bsdf.inputs["Transmission Weight"].default_value = trans
                bsdf.inputs["IOR"].default_value = 1.50
                if "Alpha" in bsdf.inputs:
                    bsdf.inputs["Alpha"].default_value = 0.42
    return mat


def assign_material(obj, mat_name: str):
    mat = get_or_create_material(mat_name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat


def apply_box_uv(obj, texel_scale: float = 0.35):
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x * texel_scale, co.y * texel_scale
            elif ax >= ay and ax >= az:
                u, v = co.y * texel_scale, co.z * texel_scale
            else:
                u, v = co.x * texel_scale, co.z * texel_scale
            loop[uv_layer].uv = (u, v)
    bm.to_mesh(mesh)
    bm.free()


def apply_planar_uv_y_front(obj):
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.verify()
    xs = [v.co.x for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    min_x, max_x = min(xs), max(xs)
    min_z, max_z = min(zs), max(zs)
    span_x = max(1e-4, max_x - min_x)
    span_z = max(1e-4, max_z - min_z)
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            loop[uv_layer].uv = ((co.x - min_x) / span_x, (co.z - min_z) / span_z)
    bm.to_mesh(mesh)
    bm.free()


def apply_vertex_weathering(obj, mode: str = "generic", window_rect=None, eaves_z: float = FH, base_z: float = 0.0):
    """Writes inverted LINEAR vertex color mask ("Col") for ZSE_EnvironmentPBR v2:
       Color = (1 - grime, 1 - moss, 1 - edge_wear, 1.0)
       Untouched white (1, 1, 1, 1) = 0 weathering (100% legacy & Map02 safe!).
    """
    mesh = obj.data
    # Evaluate in local/world space after object matrix
    mw = obj.matrix_world if obj.matrix_world else Matrix.Identity(4)
    loc = obj.location
    rot = obj.rotation_euler.to_matrix()

    col_attr = mesh.color_attributes.get("Col")
    if col_attr is None:
        col_attr = mesh.color_attributes.new(name="Col", type='BYTE_COLOR', domain='CORNER')
    mesh.color_attributes.active_color = col_attr
    mesh.color_attributes.render_color_index = list(mesh.color_attributes).index(col_attr)

    # Precompute vertex world-approx bounds for edge wear heuristics
    verts_w = [loc + (rot @ v.co) for v in mesh.vertices]
    if not verts_w:
        return
    xs = [p.x for p in verts_w]
    zs = [p.z for p in verts_w]
    ys = [p.y for p in verts_w]
    min_x, max_x = min(xs), max(xs)
    min_y, max_y = min(ys), max(ys)
    min_z, max_z = min(zs), max(zs)

    for poly in mesh.polygons:
        n_w = (rot @ poly.normal).normalized()
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            p = verts_w[vi]
            grime = 0.0
            moss = 0.0
            wear = 0.0

            if mode == "ext_wall":
                # Moss near ground contact (0..0.85m, stronger on exterior face) — uniform across X for seamless tiling!
                ext_bias = 1.0 if p.y > 0.0 else 0.12
                if p.z < base_z + 0.85:
                    t = max(0.0, 1.0 - max(0.0, p.z - base_z) / 0.85)
                    moss = 0.56 * (t * t) * ext_bias
                    grime = max(grime, 0.36 * t * ext_bias)
                # Eaves / top-of-wall rain grime runoff — uniform across X for seamless tiling!
                if p.z > eaves_z - 0.65:
                    t = max(0.0, (p.z - (eaves_z - 0.65)) / 0.65)
                    grime = max(grime, 0.44 * (t * t) * ext_bias)
                # Smooth tapered grime streaks strictly beneath windowsill (never hits cell side seams!)
                if window_rect is not None and p.y > 0.02:
                    wx0, wx1, wz0, wz1 = window_rect
                    w_half = 0.5 * (wx1 - wx0)
                    wx_mid = 0.5 * (wx0 + wx1)
                    if p.z <= wz0 + 0.04 and abs(p.x - wx_mid) <= w_half + 0.12:
                        hx_fade = max(0.0, 1.0 - max(0.0, abs(p.x - wx_mid) - w_half * 0.65) / max(0.08, w_half * 0.35 + 0.12))
                        dy = max(0.0, wz0 - p.z)
                        if dy < 0.72:
                            grime = max(grime, 0.64 * (1.0 - dy / 0.72) * hx_fade)
                    # Reveal edge wear right inside/around the window opening only (never on flat cell side edges!)
                    near_x = min(abs(p.x - wx0), abs(p.x - wx1))
                    if near_x < 0.05 and (wz0 - 0.02) <= p.z <= (wz1 + 0.02):
                        wear = max(wear, 0.46)
                        grime = max(grime, 0.28)

            elif mode == "trim_sill":
                # Sills/cornices accumulate top moss/grime and front lip wear
                if n_w.z > 0.5:
                    grime = 0.28
                    moss = 0.22
                elif n_w.z < -0.5:
                    grime = 0.62
                if abs(p.y - max_y) < 0.05 and p.z > (min_z + max_z) * 0.5:
                    wear = 0.42

            elif mode == "frame":
                # Lower corner dirt & slight edge wear
                span_z = max(0.1, max_z - min_z)
                if (p.z - min_z) / span_z < 0.22:
                    grime = 0.28
                if abs(p.x - min_x) < 0.06 or abs(p.x - max_x) < 0.06:
                    wear = 0.24

            elif mode == "plinth_step":
                if p.z < -0.05:
                    t = min(1.0, (-0.05 - p.z) / 1.0)
                    moss = 0.52 * (0.4 + 0.6 * t)
                    grime = 0.48 * (0.4 + 0.6 * t)
                if n_w.z > 0.6 and abs(p.y - max_y) < 0.12:
                    wear = 0.45
                elif n_w.z > 0.6:
                    grime = 0.22

            elif mode == "roof_accent":
                # Chimneys, dormers, gutters — soot/grime at top/bottom edges
                span_z = max(0.1, max_z - min_z)
                tz = (p.z - min_z) / span_z
                if tz > 0.72:
                    grime = 0.55 * ((tz - 0.72) / 0.28)
                elif tz < 0.22:
                    moss = 0.36 * (1.0 - tz / 0.22)
                    grime = 0.28 * (1.0 - tz / 0.22)
                if abs(n_w.x) > 0.6 and abs(n_w.y) > 0.6:
                    wear = 0.25

            elif mode == "stair":
                if abs(p.y) > (CS * 0.5 - 0.16):
                    grime = 0.32
                    wear = 0.20
                if n_w.z > 0.7 and (p.x % 0.30) < 0.06:
                    wear = 0.38

            elif mode == "interior":
                if p.z < 0.35:
                    grime = 0.16 * (1.0 - p.z / 0.35)

            elif mode == "wood_board":
                grime = 0.24
                if abs(p.z - min_z) < 0.06 or abs(p.z - max_z) < 0.06:
                    wear = 0.35

            elif mode == "clean":
                pass

            # Invert into linear RGB so (1,1,1,1) = zero weathering
            r = max(0.0, min(1.0, 1.0 - grime))
            g = max(0.0, min(1.0, 1.0 - moss))
            b = max(0.0, min(1.0, 1.0 - wear))
            col_attr.data[li].color = (r, g, b, 1.0)


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete", bevel=0.0, uv_scale=0.35, vc_mode="clean", segs=1):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segs, profile=0.5, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    apply_vertex_weathering(obj, mode=vc_mode)
    return obj


def make_cylinder(name, radius, depth, segs=12, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", bevel=0.0, vc_mode="clean"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=radius, radius2=radius, depth=depth)
    if bevel > 0.0:
        cap_edges = [e for e in bm.edges if len(e.link_faces) == 2 and abs(e.link_faces[0].normal.dot(e.link_faces[1].normal)) < 0.5]
        if cap_edges:
            bmesh.ops.bevel(bm, geom=cap_edges, offset=bevel, segments=1, profile=0.5, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    assign_material(obj, mat)
    apply_box_uv(obj, 0.5)
    apply_vertex_weathering(obj, mode=vc_mode)
    return obj


def make_tapered_cylinder(name, r1, r2, depth, segs=12, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_MetalDark", vc_mode="clean"):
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
    assign_material(obj, mat)
    apply_box_uv(obj, 0.5)
    apply_vertex_weathering(obj, mode=vc_mode)
    return obj


def make_wall_panel_with_opening(
    name: str,
    width: float,
    height: float,
    y0: float,
    y1: float,
    open_rect: tuple,
    mat: str,
    uv_scale: float = 0.38,
    add_reveal_faces: bool = True,
    vc_mode: str = "ext_wall",
    eaves_z: float = FH,
    subdiv_mid_z: float = None,
):
    """Builds a single continuous watertight wall skin with exact rectangular cutout.
    ZERO coplanar overlaps between L/R/Bot/Top sub-boxes — zero Z-fighting guaranteed!
    open_rect = (ox0, ox1, oz0, oz1) in local X,Z where wall spans [-width/2..+width/2] x [0..height].
    """
    hx = width * 0.5
    ox0, ox1, oz0, oz1 = open_rect
    ox0 = max(-hx, min(hx, ox0))
    ox1 = max(-hx, min(hx, ox1))
    oz0 = max(0.0, min(height, oz0))
    oz1 = max(0.0, min(height, oz1))

    xs = sorted(set([-hx, ox0, ox1, hx]))
    zs = [0.0, 0.85, oz0, oz1, 2.85, height]
    if subdiv_mid_z is not None and 0.0 < subdiv_mid_z < height:
        zs.append(subdiv_mid_z)
    zs = sorted(set(z for z in zs if 0.0 <= z <= height))

    bm = bmesh.new()
    # Grid of vertices on y0 (back/inner) and y1 (front/outer)
    v_y0 = {}
    v_y1 = {}
    for iz, z in enumerate(zs):
        for ix, x in enumerate(xs):
            v_y0[(ix, iz)] = bm.verts.new((x, y0, z))
            v_y1[(ix, iz)] = bm.verts.new((x, y1, z))

    def cell_is_open(ix, iz):
        cx = 0.5 * (xs[ix] + xs[ix + 1])
        cz = 0.5 * (zs[iz] + zs[iz + 1])
        return (ox0 < cx < ox1) and (oz0 < cz < oz1)

    for iz in range(len(zs) - 1):
        for ix in range(len(xs) - 1):
            if cell_is_open(ix, iz):
                continue
            # Outer face (+Y normal)
            bm.faces.new((v_y1[(ix, iz)], v_y1[(ix + 1, iz)], v_y1[(ix + 1, iz + 1)], v_y1[(ix, iz + 1)]))
            # Inner face (-Y normal)
            bm.faces.new((v_y0[(ix + 1, iz)], v_y0[(ix, iz)], v_y0[(ix, iz + 1)], v_y0[(ix + 1, iz + 1)]))

    # Outer perimeter cap edges + inner reveal faces around cutout
    nx = len(xs) - 1
    nz = len(zs) - 1
    for iz in range(nz):
        for ix in range(nx):
            if cell_is_open(ix, iz):
                continue
            # Left edge
            if ix == 0 or (add_reveal_faces and cell_is_open(ix - 1, iz)):
                bm.faces.new((v_y0[(ix, iz)], v_y1[(ix, iz)], v_y1[(ix, iz + 1)], v_y0[(ix, iz + 1)]))
            # Right edge
            if ix == nx - 1 or (add_reveal_faces and cell_is_open(ix + 1, iz)):
                bm.faces.new((v_y1[(ix + 1, iz)], v_y0[(ix + 1, iz)], v_y0[(ix + 1, iz + 1)], v_y1[(ix + 1, iz + 1)]))
            # Bottom edge
            if iz == 0 or (add_reveal_faces and cell_is_open(ix, iz - 1)):
                bm.faces.new((v_y0[(ix, iz)], v_y0[(ix + 1, iz)], v_y1[(ix + 1, iz)], v_y1[(ix, iz)]))
            # Top edge
            if iz == nz - 1 or (add_reveal_faces and cell_is_open(ix, iz + 1)):
                bm.faces.new((v_y1[(ix, iz + 1)], v_y1[(ix + 1, iz + 1)], v_y0[(ix + 1, iz + 1)], v_y0[(ix, iz + 1)]))

    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    apply_vertex_weathering(obj, mode=vc_mode, window_rect=open_rect, eaves_z=eaves_z)
    return obj


def make_glass_shard(name: str, pts_2d: list, y_pos: float, thickness: float = 0.008, mat="Mat_WindowGlass_Clear"):
    """Creates an asymmetric sharp jagged 3D glass shard from a list of (x, z) polygon points."""
    bm = bmesh.new()
    hf = thickness * 0.5
    front = [bm.verts.new((px, y_pos + hf, pz)) for (px, pz) in pts_2d]
    back = [bm.verts.new((px, y_pos - hf, pz)) for (px, pz) in pts_2d]
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    n = len(pts_2d)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((back[i], back[j], front[j], front[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_material(obj, mat)
    apply_box_uv(obj, 1.0)
    apply_vertex_weathering(obj, mode="clean")
    return obj


def make_curved_gutter_trough(name: str, length: float, radius: float, thickness: float, loc=(0, 0, 0), mat="Mat_Trim_Zinc"):
    """Creates a true open half-round rainwater gutter trough running along X."""
    bm = bmesh.new()
    segs = 10
    hx = length * 0.5
    ring_outer_l, ring_outer_r = [], []
    ring_inner_l, ring_inner_r = [], []
    for i in range(segs + 1):
        ang = math.pi + (math.pi * i / segs)  # 180..360 deg (lower half-circle opening upward!)
        cy = math.cos(ang) * radius
        cz = math.sin(ang) * radius
        iy = math.cos(ang) * (radius - thickness)
        iz = math.sin(ang) * (radius - thickness)
        ring_outer_l.append(bm.verts.new((-hx, cy, cz)))
        ring_outer_r.append(bm.verts.new((hx, cy, cz)))
        ring_inner_l.append(bm.verts.new((-hx, iy, iz)))
        ring_inner_r.append(bm.verts.new((hx, iy, iz)))

    for i in range(segs):
        bm.faces.new((ring_outer_l[i], ring_outer_r[i], ring_outer_r[i + 1], ring_outer_l[i + 1]))
        bm.faces.new((ring_inner_r[i], ring_inner_l[i], ring_inner_l[i + 1], ring_inner_r[i + 1]))
    # Top rolled lip faces
    bm.faces.new((ring_outer_l[0], ring_inner_l[0], ring_inner_r[0], ring_outer_r[0]))
    bm.faces.new((ring_inner_l[segs], ring_outer_l[segs], ring_outer_r[segs], ring_inner_r[segs]))
    # End caps (open ends so gutters join seamlessly — just thin crescent walls would z-fight, so keep ends open!)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    assign_material(obj, mat)
    apply_box_uv(obj, 0.7)
    apply_vertex_weathering(obj, mode="roof_accent")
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
    # Ensure active LINEAR color attribute exists after join
    col_attr = active.data.color_attributes.get("Col")
    if col_attr is not None:
        active.data.color_attributes.active_color = col_attr
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    for poly in active.data.polygons:
        poly.use_smooth = False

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
        colors_type='LINEAR',
        path_mode='AUTO',
    )
    tris = sum(max(1, len(p.vertices) - 2) for p in active.data.polygons)
    print(f"[MODULAR V4 FBX] {mesh_name} -> {os.path.basename(filepath)} (tris={tris}, mats={len(active.data.materials)})")


# ---------------------------------------------------------------------------
# 1. Floor, Ceiling, Roof & Parapet Modules (ZERO Z-Fighting!)
# ---------------------------------------------------------------------------

def build_slabs_and_roof(mod_dir: str):
    # Walkable Floor 2x2: EXACT 2.000 x 2.000m top at Z=0.0, recessed lower light-tight rebate flange
    clear_scene()
    objs = [
        make_box("FloorSlabTop", (CS, CS, 0.16), (0, 0, -0.08), mat="Mat_Concrete", uv_scale=0.45, vc_mode="interior"),
        # Recessed sub-slab tongue buried 4cm below walkable top so zero Z-fighting while sealing diagonal light leaks
        make_box("FloorRebate", (CS + 0.04, CS + 0.04, 0.06), (0, 0, -0.11), mat="Mat_Concrete", uv_scale=0.45, vc_mode="clean"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Floor_2x2.fbx"), "Mod_Floor_2x2")

    # Interior Ceiling 2x2: EXACT 2.000 x 2.000m bottom at Z=3.32m, top at Z=3.48m (flush under upper floor!)
    clear_scene()
    objs = [
        make_box("CeilingSlab", (CS, CS, 0.16), (0, 0, FH - 0.10), mat="Mat_Interior_WallPlaster", uv_scale=0.35, vc_mode="clean"),
        make_box("CeilingRebate", (CS + 0.04, CS + 0.04, 0.06), (0, 0, FH - 0.09), mat="Mat_Interior_WallPlaster", uv_scale=0.35, vc_mode="clean"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Ceiling_2x2.fbx"), "Mod_Ceiling_2x2")

    # Flat Roof Deck 2x2: EXACT 2.000 x 2.000m top deck, recessed light-tight lower core
    clear_scene()
    objs = [
        make_box("RoofDeck", (CS, CS, 0.22), (0, 0, 0.11), mat="Mat_RoofSlate", uv_scale=0.35, vc_mode="roof_accent"),
        make_box("RoofRebate", (CS + 0.06, CS + 0.06, 0.08), (0, 0, 0.09), mat="Mat_RoofSlate", uv_scale=0.35, vc_mode="clean"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_RoofSlab_2x2.fbx"), "Mod_RoofSlab_2x2")

    # Roof Parapet Edge 2m (flush CS=2.000m width, profiled zinc coping cap with drip overhangs)
    clear_scene()
    objs = [
        make_box("ParapetWall", (CS, 0.34, 0.60), (0, 0.0, 0.30), mat="Mat_Concrete", bevel=0.012, vc_mode="roof_accent"),
        make_box("ParapetCoping", (CS, 0.42, 0.07), (0, 0.0, 0.635), mat="Mat_Trim_Zinc", bevel=0.012, vc_mode="trim_sill"),
        make_box("ParapetDripOut", (CS, 0.025, 0.035), (0, 0.198, 0.595), mat="Mat_Trim_Zinc", vc_mode="trim_sill"),
        make_box("ParapetDripIn", (CS, 0.025, 0.035), (0, -0.198, 0.595), mat="Mat_Trim_Zinc", vc_mode="trim_sill"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_RoofParapet_2m.fbx"), "Mod_RoofParapet_2m")


# ---------------------------------------------------------------------------
# 2. Shared Detailed Window Assembly Helpers (0.18m deep reveal!)
# ---------------------------------------------------------------------------

def add_window_surround_and_sill(objs, win_w, sill_h, win_top, half_t, is_clinker: bool):
    """Adds sloped exterior stone/metal windowsill with drip edge (Tropfkante), header lintel, and interior sill."""
    # Sloped exterior stone/sheet-metal windowsill (protrudes +0.095m past exterior +half_t, tilted outward ~9 deg!)
    sill_depth = 0.24
    objs.append(make_box(
        "WinSillExt", (win_w + 0.14, sill_depth, 0.068),
        (0, half_t + 0.008, sill_h - 0.018),
        rot=(-0.14, 0, 0),
        mat="Mat_Concrete", bevel=0.010, vc_mode="trim_sill",
    ))
    # Drip edge lip (Tropfkante) under front nose of exterior sill
    objs.append(make_box(
        "WinSillDrip", (win_w + 0.14, 0.028, 0.024),
        (0, half_t + 0.092, sill_h - 0.056),
        mat="Mat_Trim_Zinc", bevel=0.004, vc_mode="trim_sill",
    ))
    # Interior window board protruding -0.055m past interior face
    objs.append(make_box(
        "WinSillInt", (win_w + 0.12, 0.19, 0.042),
        (0, -half_t + 0.035, sill_h + 0.008),
        mat="Slot_IntTrim", bevel=0.009, vc_mode="clean",
    ))
    # Subtle header lintel / soldier course projection (+0.016m proud of wall)
    hdr_mat = "Slot_ExtWall" if is_clinker else "Mat_Concrete"
    objs.append(make_box(
        "WinLintel", (win_w + 0.18, 0.034, 0.14),
        (0, half_t + 0.008, win_top + 0.072),
        mat=hdr_mat, bevel=0.008, uv_scale=0.42, vc_mode="trim_sill",
    ))


def add_detailed_window_frame(objs, win_w, sill_h, win_top, frame_y=-0.04, with_glass=True, broken=False):
    """Profiled multi-chamber window frame recessed 0.18m from exterior (+0.14 -> -0.04)."""
    win_h = win_top - sill_h
    mid_z = sill_h + win_h * 0.5
    transom_z = sill_h + win_h * 0.64  # Classic German Kämpfer at 64% height
    fd = 0.075  # frame depth
    fw = 0.068  # outer frame member width

    # Outer perimeter frame (beveled multi-chamber profile)
    objs.append(make_box("WinFrameL", (fw, fd, win_h), (-win_w * 0.5 + fw * 0.5, frame_y, mid_z), mat="Slot_WindowFrame", bevel=0.008, vc_mode="frame"))
    objs.append(make_box("WinFrameR", (fw, fd, win_h), (win_w * 0.5 - fw * 0.5, frame_y, mid_z), mat="Slot_WindowFrame", bevel=0.008, vc_mode="frame"))
    objs.append(make_box("WinFrameT", (win_w - fw * 2.0, fd, fw), (0, frame_y, win_top - fw * 0.5), mat="Slot_WindowFrame", bevel=0.008, vc_mode="frame"))
    objs.append(make_box("WinFrameB", (win_w - fw * 2.0, fd, fw), (0, frame_y, sill_h + fw * 0.5), mat="Slot_WindowFrame", bevel=0.008, vc_mode="frame"))

    # Center mullion (Setzholz) & upper horizontal transom (Kämpfer)
    inner_h = win_h - fw * 2.0
    inner_w = win_w - fw * 2.0
    objs.append(make_box("WinMullionV", (0.056, fd * 0.85, inner_h), (0, frame_y + 0.004, mid_z), mat="Slot_WindowFrame", bevel=0.006, vc_mode="frame"))
    objs.append(make_box("WinTransomH", (inner_w, fd * 0.82, 0.050), (0, frame_y + 0.006, transom_z), mat="Slot_WindowFrame", bevel=0.005, vc_mode="frame"))

    # Inner stepped casement sashes + Kreuzsprossen (cross muntins)
    pane_w = (inner_w - 0.056) * 0.5
    sash_t = 0.036
    for side in (-1, 1):
        cx = side * (0.028 + pane_w * 0.5)
        if broken and side == 1:
            # Right casement sash sagging ajar / cracked open!
            sag_rot = (0.06, 0.05, -0.14)
            sy = frame_y + 0.045
            objs.append(make_box(f"SashBroken_L", (sash_t, 0.042, inner_h - 0.04), (cx - pane_w * 0.5 + 0.02, sy, mid_z - 0.02), rot=sag_rot, mat="Slot_WindowFrame", bevel=0.004, vc_mode="frame"))
            objs.append(make_box(f"SashBroken_B", (pane_w - 0.04, 0.042, sash_t), (cx, sy + 0.02, sill_h + fw + 0.01), rot=sag_rot, mat="Slot_WindowFrame", bevel=0.004, vc_mode="frame"))
            # Snapped dangling horizontal muntin stick
            objs.append(make_box(f"MuntinSnapped", (pane_w * 0.58, 0.022, 0.022), (cx - 0.09, sy + 0.035, sill_h + (transom_z - sill_h) * 0.45), rot=(0.05, 0.42, -0.12), mat="Slot_WindowFrame", bevel=0.003, vc_mode="frame"))
        else:
            # Thin muntin bars dividing lower casement
            objs.append(make_box(f"SashMuntinV_{side}", (0.022, 0.032, transom_z - sill_h - fw), (cx, frame_y + 0.003, (transom_z + sill_h + fw) * 0.5), mat="Slot_WindowFrame", bevel=0.002))
            objs.append(make_box(f"SashMuntinH_{side}", (pane_w, 0.032, 0.022), (cx, frame_y + 0.003, sill_h + (transom_z - sill_h) * 0.54), mat="Slot_WindowFrame", bevel=0.002))
            # Small interior casement handle (Olivengriff)
            if not broken:
                objs.append(make_box(f"WinHandle_{side}", (0.018, 0.042, 0.095), (side * 0.068, frame_y - 0.042, sill_h + win_h * 0.42), mat="Mat_MetalDark", bevel=0.003))

    if with_glass and not broken:
        objs.append(make_box("WinGlass", (inner_w, 0.010, inner_h), (0, frame_y - 0.004, mid_z), mat="Mat_WindowGlass_Clear", vc_mode="clean"))
    elif broken:
        # Left top pane intact (dusty glass), lower/right panes shattered with sharp asymmetric glass shards!
        lx0, lx1 = -win_w * 0.5 + fw, -0.028
        rx0, rx1 = 0.028, win_w * 0.5 - fw
        bz, tz = sill_h + fw, transom_z - 0.025
        uz0, uz1 = transom_z + 0.025, win_top - fw
        # Upper-left intact pane
        objs.append(make_box("GlassTopLeft", (lx1 - lx0, 0.010, uz1 - uz0), (0.5 * (lx0 + lx1), frame_y - 0.004, 0.5 * (uz0 + uz1)), mat="Mat_WindowGlass_Clear"))
        # Sharp asymmetric jagged shards in corners & edges of broken panes
        shards = [
            [(lx0, bz), (lx0 + 0.24, bz), (lx0 + 0.14, bz + 0.17), (lx0, bz + 0.34)],
            [(lx1, bz), (lx1, bz + 0.28), (lx1 - 0.11, bz + 0.14), (lx1 - 0.20, bz)],
            [(lx0, tz), (lx0 + 0.28, tz), (lx0 + 0.16, tz - 0.22), (lx0, tz - 0.19)],
            [(rx0, uz1), (rx0 + 0.26, uz1), (rx0 + 0.15, uz1 - 0.18), (rx0, uz1 - 0.24)],
            [(rx1, uz0), (rx1, uz0 + 0.22), (rx1 - 0.21, uz0 + 0.08), (rx1 - 0.15, uz0)],
            [(rx1, tz), (rx1 - 0.24, tz), (rx1 - 0.13, tz - 0.26), (rx1, tz - 0.32)],
            [(rx0, bz), (rx0 + 0.19, bz), (rx0 + 0.08, bz + 0.24), (rx0, bz + 0.16)],
        ]
        for idx, pts in enumerate(shards):
            objs.append(make_glass_shard(f"GlassShard_{idx}", pts, frame_y - 0.004, 0.009))


# ---------------------------------------------------------------------------
# 3. Exterior Wall Modules (Solid, Door, Window, WindowBroken, WindowBoarded, ShopWindow, CornerPillar)
#    Exterior face is +Y (+0.14), Interior face is -Y (-0.14)
# ---------------------------------------------------------------------------

def build_exterior_wall_set(mod_dir: str, variant_name: str, is_clinker: bool):
    half_t = WT_EXT * 0.5  # 0.14m
    # NOTE: OG-Sockel-Fix — ZERO hard grey ExtPlinth baked into Clinker or Plaster walls!
    # Clean flush CS=2.000m width & FH=3.500m height (ZERO coplanar overlaps between neighbor modules!).

    # Solid Exterior Wall — horizontal loop-cuts (subdiv) give smooth vertical moss/eaves gradient matching windowed walls!
    clear_scene()
    ext_solid = make_box("ExtSkin", (CS, half_t, FH), (0, half_t * 0.5, FH * 0.5), mat="Slot_ExtWall", uv_scale=0.38, vc_mode="clean")
    bm = bmesh.new()
    bm.from_mesh(ext_solid.data)
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, 0.85), plane_no=(0, 0, 1))
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, 2.85), plane_no=(0, 0, 1))
    bm.to_mesh(ext_solid.data)
    bm.free()
    apply_box_uv(ext_solid, 0.38)
    apply_vertex_weathering(ext_solid, mode="ext_wall")
    objs = [
        ext_solid,
        make_box("IntSkin", (CS, half_t, INT_H), (0, -half_t * 0.5, INT_H * 0.5), mat="Slot_IntWall", uv_scale=0.32, vc_mode="interior"),
        # Internal buried seam baffle (invisible from both sides, eliminates diagonal light leaks at cell joints)
        make_box("SeamBaffle", (CS + 0.02, 0.016, FH - 0.04), (0, 0.0, FH * 0.5), mat="Mat_Concrete", vc_mode="clean"),
        make_box("IntSkirting", (CS, 0.024, 0.115), (0, -half_t - 0.012, 0.0575), mat="Slot_IntTrim", bevel=0.004, vc_mode="interior"),
    ]
    export_fbx(objs, os.path.join(mod_dir, f"Mod_Wall_Ext_{variant_name}_2m.fbx"), f"Mod_Wall_Ext_{variant_name}_2m")

    # B) Exterior Door Wall — EXACT clear opening 1.52m x 2.38m inside jambs!
    # Wall cutout is expanded by jamb thickness (0.06m) so inner clear opening is strictly DOOR_W x DOOR_H.
    jamb_t = 0.06
    cut_w = DOOR_W + jamb_t * 2.0  # 1.64m
    cut_h = DOOR_H + 0.07          # 2.45m
    clear_scene()
    objs = [
        make_wall_panel_with_opening(
            "ExtSkin", CS, FH, 0.0, half_t,
            (-cut_w * 0.5, cut_w * 0.5, 0.0, cut_h),
            mat="Slot_ExtWall", uv_scale=0.38, vc_mode="ext_wall",
        ),
        make_wall_panel_with_opening(
            "IntSkin", CS, INT_H, -half_t, 0.0,
            (-cut_w * 0.5, cut_w * 0.5, 0.0, cut_h),
            mat="Slot_IntWall", uv_scale=0.32, vc_mode="interior",
        ),
        # Profiled exterior + interior door jambs/casing (clear space strictly DOOR_W=1.52m x DOOR_H=2.38m!)
        make_box("DoorFrameL", (jamb_t, WT_EXT + 0.03, DOOR_H + 0.07), (-(DOOR_W * 0.5 + jamb_t * 0.5), 0, (DOOR_H + 0.07) * 0.5), mat="Slot_WindowFrame", bevel=0.008, vc_mode="frame"),
        make_box("DoorFrameR", (jamb_t, WT_EXT + 0.03, DOOR_H + 0.07), ((DOOR_W * 0.5 + jamb_t * 0.5), 0, (DOOR_H + 0.07) * 0.5), mat="Slot_WindowFrame", bevel=0.008, vc_mode="frame"),
        make_box("DoorFrameT", (cut_w + 0.04, WT_EXT + 0.03, 0.07), (0, 0, DOOR_H + 0.035), mat="Slot_WindowFrame", bevel=0.008, vc_mode="frame"),
        # Outer profiled architrave molding trim (slight depth step +0.018m)
        make_box("DoorTrimL", (0.045, 0.024, DOOR_H + 0.11), (-(DOOR_W * 0.5 + jamb_t + 0.018), half_t + 0.012, (DOOR_H + 0.11) * 0.5), mat="Slot_WindowFrame", bevel=0.005, vc_mode="frame"),
        make_box("DoorTrimR", (0.045, 0.024, DOOR_H + 0.11), ((DOOR_W * 0.5 + jamb_t + 0.018), half_t + 0.012, (DOOR_H + 0.11) * 0.5), mat="Slot_WindowFrame", bevel=0.005, vc_mode="frame"),
        make_box("DoorTrimT", (cut_w + 0.12, 0.028, 0.055), (0, half_t + 0.014, DOOR_H + 0.095), mat="Slot_WindowFrame", bevel=0.006, vc_mode="trim_sill"),
        # Stone threshold flush at Z=0.02m (beveled toe-edge)
        make_box("DoorThreshold", (cut_w, WT_EXT + 0.06, 0.026), (0, 0.01, 0.013), mat="Mat_Concrete", bevel=0.005, vc_mode="plinth_step"),
        # Door lintel above opening
        make_box("DoorLintel", (cut_w + 0.16, 0.034, 0.14), (0, half_t + 0.008, cut_h + 0.085), mat="Slot_ExtWall" if is_clinker else "Mat_Concrete", bevel=0.008, vc_mode="trim_sill"),
    ]
    export_fbx(objs, os.path.join(mod_dir, f"Mod_Wall_Ext_Door_{variant_name}_2m.fbx"), f"Mod_Wall_Ext_Door_{variant_name}_2m")

    # C) Exterior Standard Window Wall (0.18m deep recessed reveal, reflective glass!)
    win_w, sill_h, win_top = 1.32, 1.00, 2.45
    clear_scene()
    objs = [
        make_wall_panel_with_opening(
            "ExtSkin", CS, FH, -0.04, half_t,  # 0.18m exterior reveal (+0.14 -> -0.04)!
            (-win_w * 0.5, win_w * 0.5, sill_h, win_top),
            mat="Slot_ExtWall", uv_scale=0.38, vc_mode="ext_wall",
        ),
        make_wall_panel_with_opening(
            "IntSkin", CS, INT_H, -half_t, -0.04,
            (-win_w * 0.5, win_w * 0.5, sill_h, win_top),
            mat="Slot_IntWall", uv_scale=0.32, vc_mode="interior",
        ),
        make_box("IntSkirting", (CS, 0.024, 0.115), (0, -half_t - 0.012, 0.0575), mat="Slot_IntTrim", bevel=0.004, vc_mode="interior"),
    ]
    add_window_surround_and_sill(objs, win_w, sill_h, win_top, half_t, is_clinker)
    add_detailed_window_frame(objs, win_w, sill_h, win_top, frame_y=-0.04, with_glass=True, broken=False)
    export_fbx(objs, os.path.join(mod_dir, f"Mod_Wall_Ext_Window_{variant_name}_2m.fbx"), f"Mod_Wall_Ext_Window_{variant_name}_2m")

    # D) NEW: Broken Exterior Window Variant (ajar sash, jagged glass shards & spalled plaster/brick chip!)
    clear_scene()
    objs = [
        make_wall_panel_with_opening(
            "ExtSkin", CS, FH, -0.04, half_t,
            (-win_w * 0.5, win_w * 0.5, sill_h, win_top),
            mat="Slot_ExtWall", uv_scale=0.38, vc_mode="ext_wall",
        ),
        make_wall_panel_with_opening(
            "IntSkin", CS, INT_H, -half_t, -0.04,
            (-win_w * 0.5, win_w * 0.5, sill_h, win_top),
            mat="Slot_IntWall", uv_scale=0.32, vc_mode="interior",
        ),
        make_box("IntSkirting", (CS, 0.024, 0.115), (0, -half_t - 0.012, 0.0575), mat="Slot_IntTrim", bevel=0.004, vc_mode="interior"),
        # Spalled plaster/chip debris edge patches around damaged upper-right corner
        make_box("SpallChip1", (0.22, 0.022, 0.14), (win_w * 0.5 + 0.07, half_t + 0.004, win_top - 0.10), rot=(0.0, 0.18, 0.04), mat="Mat_Concrete", bevel=0.006, vc_mode="trim_sill"),
        make_box("SpallChip2", (0.12, 0.018, 0.09), (win_w * 0.5 + 0.04, half_t + 0.003, win_top - 0.25), rot=(0.0, -0.22, -0.03), mat="Mat_Concrete", bevel=0.005, vc_mode="trim_sill"),
        # Tiny glass debris resting on sill
        make_box("SillDebris1", (0.09, 0.05, 0.014), (0.34, half_t + 0.02, sill_h + 0.018), rot=(0, 0, 0.42), mat="Mat_WindowGlass_Clear"),
        make_box("SillDebris2", (0.06, 0.04, 0.012), (-0.18, half_t + 0.03, sill_h + 0.016), rot=(0, 0, -0.55), mat="Mat_WindowGlass_Clear"),
    ]
    add_window_surround_and_sill(objs, win_w, sill_h, win_top, half_t, is_clinker)
    add_detailed_window_frame(objs, win_w, sill_h, win_top, frame_y=-0.04, with_glass=False, broken=True)
    export_fbx(objs, os.path.join(mod_dir, f"Mod_Wall_Ext_WindowBroken_{variant_name}_2m.fbx"), f"Mod_Wall_Ext_WindowBroken_{variant_name}_2m")

    # E) Boarded Exterior Window (deep reveal + broken frame/shards behind + 5 tilted beveled planks + nail heads!)
    clear_scene()
    objs = [
        make_wall_panel_with_opening(
            "ExtSkin", CS, FH, -0.04, half_t,
            (-win_w * 0.5, win_w * 0.5, sill_h, win_top),
            mat="Slot_ExtWall", uv_scale=0.38, vc_mode="ext_wall",
        ),
        make_wall_panel_with_opening(
            "IntSkin", CS, INT_H, -half_t, -0.04,
            (-win_w * 0.5, win_w * 0.5, sill_h, win_top),
            mat="Slot_IntWall", uv_scale=0.32, vc_mode="interior",
        ),
        make_box("IntSkirting", (CS, 0.024, 0.115), (0, -half_t - 0.012, 0.0575), mat="Slot_IntTrim", bevel=0.004, vc_mode="interior"),
    ]
    add_window_surround_and_sill(objs, win_w, sill_h, win_top, half_t, is_clinker)
    add_detailed_window_frame(objs, win_w, sill_h, win_top, frame_y=-0.04, with_glass=False, broken=True)

    # 5 uneven weathered planks nailed diagonally/irregularly over the opening (+Y exterior face)
    plank_specs = [
        (0.02, sill_h + 0.22, 1.62, 0.19, 0.032, 0.075, 0.000),
        (-0.04, sill_h + 0.50, 1.56, 0.17, 0.034, -0.062, 0.028),
        (0.05, sill_h + 0.78, 1.68, 0.21, 0.032, 0.048, 0.004),
        (-0.02, sill_h + 1.07, 1.54, 0.18, 0.034, -0.088, 0.030),
        (0.01, sill_h + 1.32, 1.64, 0.16, 0.030, 0.035, 0.006),
    ]
    for i, (px, pz, pw, ph, pt, roll_y, dy) in enumerate(plank_specs):
        by = half_t + 0.022 + dy
        objs.append(make_box(f"Board_{i}", (pw, pt, ph), (px, by, pz), rot=(0, roll_y, 0), mat="Mat_WoodWeathered", bevel=0.006, vc_mode="wood_board"))
        # Two visible nail heads per side
        for side_x in (-win_w * 0.5 - 0.07, win_w * 0.5 + 0.07):
            for nz_off in (-ph * 0.24, ph * 0.24):
                nx = px + side_x
                nz = pz + nz_off - side_x * math.sin(roll_y)
                objs.append(make_cylinder(f"Nail_{i}_{side_x:.2f}_{nz_off:.2f}", 0.011, 0.012, segs=6, loc=(nx, by + pt * 0.5 + 0.004, nz), rot=(math.pi * 0.5, 0, 0), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(mod_dir, f"Mod_Wall_Ext_WindowBoarded_{variant_name}_2m.fbx"), f"Mod_Wall_Ext_WindowBoarded_{variant_name}_2m")

    # F) Corner Pillar (exact WT_EXT x WT_EXT, flush FH height, beveled vertical arris!)
    clear_scene()
    objs = [make_box("CornerPost", (WT_EXT, WT_EXT, FH), (0, 0, FH * 0.5), mat="Slot_ExtWall", bevel=0.008, uv_scale=0.38, vc_mode="ext_wall")]
    export_fbx(objs, os.path.join(mod_dir, f"Mod_CornerPillar_{variant_name}.fbx"), f"Mod_CornerPillar_{variant_name}")


def build_shop_window(mod_dir: str, variant_name: str, is_clinker: bool):
    """Deep 0.35m German storefront niche with plinth wall, metal posts, interior display shelf, glass & roller shutter."""
    half_t = WT_EXT * 0.5  # 0.14m
    sw_w, sw_sill, sw_top = 1.66, 0.62, 2.85
    mid_z = 0.5 * (sw_sill + sw_top)
    niche_back_y = half_t - 0.35  # -0.21m -> EXACT 0.35m storefront recess!
    clear_scene()
    objs = [
        # Outer wall shell framing the deep storefront niche
        make_wall_panel_with_opening(
            "ExtSkin", CS, FH, -0.02, half_t,
            (-sw_w * 0.5, sw_w * 0.5, sw_sill, sw_top),
            mat="Slot_ExtWall", uv_scale=0.38, vc_mode="ext_wall",
        ),
        make_wall_panel_with_opening(
            "IntSkin", CS, INT_H, -half_t, -0.02,
            (-sw_w * 0.5, sw_w * 0.5, sw_sill, sw_top),
            mat="Slot_IntWall", uv_scale=0.32, vc_mode="interior",
        ),
        # Deep interior return casing sides (extends recess depth to 0.35m!)
        make_box("NicheReturnL", (0.045, 0.35, sw_top - sw_sill), (-sw_w * 0.5 + 0.0225, half_t - 0.175, mid_z), mat="Slot_WindowFrame", bevel=0.005, vc_mode="frame"),
        make_box("NicheReturnR", (0.045, 0.35, sw_top - sw_sill), (sw_w * 0.5 - 0.0225, half_t - 0.175, mid_z), mat="Slot_WindowFrame", bevel=0.005, vc_mode="frame"),
        make_box("NicheReturnT", (sw_w, 0.35, 0.055), (0, half_t - 0.175, sw_top - 0.0275), mat="Slot_WindowFrame", bevel=0.005, vc_mode="frame"),
        # Wide interior display shelf (Auslage-Ablage) across the bottom of the niche
        make_box("DisplayShelf", (sw_w - 0.04, 0.44, 0.048), (0, half_t - 0.21, sw_sill + 0.024), mat="Mat_Furn_MutedWood", bevel=0.006, vc_mode="interior"),
        # Sloped exterior stone coping sill + zinc drip edge
        make_box("ShopSillExt", (sw_w + 0.12, 0.22, 0.068), (0, half_t + 0.02, sw_sill - 0.015), rot=(-0.12, 0, 0), mat="Mat_Concrete", bevel=0.009, vc_mode="trim_sill"),
        make_box("ShopDrip", (sw_w + 0.12, 0.024, 0.022), (0, half_t + 0.11, sw_sill - 0.052), mat="Mat_Trim_Zinc", vc_mode="trim_sill"),
        # Sturdy dark metal storefront posts / mullions inside deep niche
        make_box("ShopPostL", (0.072, 0.095, sw_top - sw_sill - 0.05), (-sw_w * 0.5 + 0.08, niche_back_y + 0.06, mid_z), mat="Mat_MetalDark", bevel=0.006, vc_mode="frame"),
        make_box("ShopPostR", (0.072, 0.095, sw_top - sw_sill - 0.05), (sw_w * 0.5 - 0.08, niche_back_y + 0.06, mid_z), mat="Mat_MetalDark", bevel=0.006, vc_mode="frame"),
        make_box("ShopMullionC", (0.048, 0.075, sw_top - sw_sill - 0.05), (0, niche_back_y + 0.05, mid_z), mat="Mat_MetalDark", bevel=0.004, vc_mode="frame"),
        make_box("ShopTransom", (sw_w - 0.10, 0.075, 0.052), (0, niche_back_y + 0.05, sw_top - 0.52), mat="Mat_MetalDark", bevel=0.004, vc_mode="frame"),
        # Reflective glass pane recessed deeply inside niche
        make_box("ShopGlass", (sw_w - 0.16, 0.012, sw_top - sw_sill - 0.10), (0, niche_back_y + 0.04, mid_z), mat="Mat_WindowGlass_Clear", vc_mode="clean"),
        # Roller shutter housing box + profiled partially-drawn slats at top
        make_box("ShutterBox", (sw_w + 0.04, 0.14, 0.22), (0, half_t + 0.05, sw_top + 0.08), mat="Mat_MetalDark", bevel=0.009, vc_mode="trim_sill"),
        make_box("IntSkirting", (CS, 0.024, 0.115), (0, -half_t - 0.012, 0.0575), mat="Slot_IntTrim", bevel=0.004, vc_mode="interior"),
    ]
    for i in range(5):
        objs.append(make_box(f"ShutterSlat_{i}", (sw_w - 0.08, 0.032, 0.11), (0, half_t + 0.025, sw_top - 0.09 - i * 0.12), mat="Mat_Trim_Zinc", bevel=0.005, vc_mode="trim_sill"))
    # Bottom weighted bar of shutter
    objs.append(make_box("ShutterBar", (sw_w - 0.06, 0.048, 0.042), (0, half_t + 0.028, sw_top - 0.65), mat="Mat_MetalDark", bevel=0.005, vc_mode="trim_sill"))
    export_fbx(objs, os.path.join(mod_dir, f"Mod_Wall_Ext_ShopWindow_{variant_name}_2m.fbx"), f"Mod_Wall_Ext_ShopWindow_{variant_name}_2m")


# ---------------------------------------------------------------------------
# 4. Interior Walls, Door Leaf, Staircase, Railing & NEW Entrance Steps
# ---------------------------------------------------------------------------

def build_interior_and_stairs(mod_dir: str):
    # Solid Interior Wall (flush CS=2.000m, ends cleanly inside CeilingSlab!)
    clear_scene()
    objs = [
        make_box("IntWall", (CS, WT_INT, INT_H), (0, 0, INT_H * 0.5), mat="Slot_IntWall", uv_scale=0.32, vc_mode="interior"),
        make_box("SkirtA", (CS, 0.022, 0.11), (0, WT_INT * 0.5 + 0.011, 0.055), mat="Slot_IntTrim", bevel=0.004, vc_mode="interior"),
        make_box("SkirtB", (CS, 0.022, 0.11), (0, -WT_INT * 0.5 - 0.011, 0.055), mat="Slot_IntTrim", bevel=0.004, vc_mode="interior"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Wall_Int_2m.fbx"), "Mod_Wall_Int_2m")

    # Interior Door Wall — EXACT clear 1.52m x 2.38m opening!
    jamb_t = 0.055
    cut_w = DOOR_W + jamb_t * 2.0
    cut_h = DOOR_H + 0.065
    clear_scene()
    objs = [
        make_wall_panel_with_opening(
            "IntWallPanel", CS, INT_H, -WT_INT * 0.5, WT_INT * 0.5,
            (-cut_w * 0.5, cut_w * 0.5, 0.0, cut_h),
            mat="Slot_IntWall", uv_scale=0.32, vc_mode="interior",
        ),
        make_box("FrameL", (jamb_t, WT_INT + 0.03, DOOR_H + 0.065), (-(DOOR_W * 0.5 + jamb_t * 0.5), 0, (DOOR_H + 0.065) * 0.5), mat="Slot_IntTrim", bevel=0.006, vc_mode="frame"),
        make_box("FrameR", (jamb_t, WT_INT + 0.03, DOOR_H + 0.065), ((DOOR_W * 0.5 + jamb_t * 0.5), 0, (DOOR_H + 0.065) * 0.5), mat="Slot_IntTrim", bevel=0.006, vc_mode="frame"),
        make_box("FrameT", (cut_w + 0.02, WT_INT + 0.03, 0.065), (0, 0, DOOR_H + 0.0325), mat="Slot_IntTrim", bevel=0.006, vc_mode="frame"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Wall_Int_Door_2m.fbx"), "Mod_Wall_Int_Door_2m")

    # Hinged Coffered Door Leaf (pivot at hinge X=0, extends along Blender -X -> Unity +X across doorway!)
    # Fits cleanly inside 1.52m x 2.38m clear opening (dw=1.48m, dh=2.34m -> crisp shadow gap!)
    clear_scene()
    dw, dh, dt = 1.48, 2.34, 0.056
    objs = [
        # Main door core
        make_box("DoorCore", (dw, dt, dh), (-dw * 0.5, 0, dh * 0.5 + 0.02), mat="Mat_Wood_PaintedDoor", bevel=0.006, vc_mode="frame"),
        # Coffered cassette panel moldings on BOTH faces (classic German Kassettentür!)
        make_box("StileTop", (dw - 0.10, dt + 0.014, 0.14), (-dw * 0.5, 0, dh - 0.07), mat="Mat_Wood_PaintedDoor", bevel=0.005, vc_mode="frame"),
        make_box("StileMid", (dw - 0.10, dt + 0.014, 0.12), (-dw * 0.5, 0, 0.94), mat="Mat_Wood_PaintedDoor", bevel=0.005, vc_mode="frame"),
        make_box("StileBot", (dw - 0.10, dt + 0.014, 0.22), (-dw * 0.5, 0, 0.13), mat="Mat_Wood_PaintedDoor", bevel=0.005, vc_mode="frame"),
    ]
    # Raised beveled cassette inserts (2 upper, 2 lower)
    for sx in (-dw * 0.28, -dw * 0.72):
        for (cz, ch) in ((1.62, 1.02), (0.56, 0.52)):
            objs.append(make_box(f"PanelRaise_{sx:.2f}_{cz:.2f}", (dw * 0.34, dt + 0.022, ch), (sx, 0, cz), mat="Mat_Wood_PaintedDoor", bevel=0.012, vc_mode="frame"))
    # Bottom stainless/metal kickplate
    objs.append(make_box("KickPlateA", (dw - 0.08, 0.008, 0.18), (-dw * 0.5, dt * 0.5 + 0.008, 0.11), mat="Mat_Trim_Zinc", bevel=0.002))
    objs.append(make_box("KickPlateB", (dw - 0.08, 0.008, 0.18), (-dw * 0.5, -dt * 0.5 - 0.008, 0.11), mat="Mat_Trim_Zinc", bevel=0.002))
    # Metal lever handles + keyhole escutcheons (Schlüsselschild) on BOTH sides
    hx = -(dw - 0.13)
    for side in (-1, 1):
        sy = side * (dt * 0.5 + 0.010)
        objs.append(make_box(f"Escutcheon_{side}", (0.048, 0.012, 0.24), (hx, sy, 1.04), mat="Mat_MetalDark", bevel=0.003))
        objs.append(make_cylinder(f"HandleNeck_{side}", 0.012, 0.052, 8, (hx, sy + side * 0.024, 1.08), rot=(math.pi * 0.5, 0, 0), mat="Mat_Trim_Zinc"))
        objs.append(make_box(f"HandleLever_{side}", (0.145, 0.022, 0.024), (hx + 0.058, sy + side * 0.048, 1.08), mat="Mat_Trim_Zinc", bevel=0.005))
        # Keyhole cylinder plate
        objs.append(make_cylinder(f"KeyCyl_{side}", 0.013, 0.016, 8, (hx, sy + side * 0.004, 0.965), rot=(math.pi * 0.5, 0, 0), mat="Mat_MetalDark"))
    # 3 Hinge barrels aligned directly on pivot axis X=0!
    for hz in (0.38, 1.18, 2.02):
        objs.append(make_cylinder(f"HingePin_{hz:.2f}", 0.014, 0.12, 10, (0.0, 0.0, hz), mat="Mat_MetalDark", bevel=0.002))
        objs.append(make_box(f"HingeStrap_{hz:.2f}", (0.075, dt + 0.016, 0.036), (-0.035, 0.0, hz), mat="Mat_MetalDark", bevel=0.003))
    export_fbx(objs, os.path.join(mod_dir, "Mod_Door_Leaf.fbx"), "Mod_Door_Leaf")

    # 6.0m Straight German Staircase Flight (ZERO Handrail*/Post_* children — Audit Issue #7!)
    # Climbs from Blender X=0, Z=0 -> X=-6.0, Z=3.5m (Unity +X = 0..+6.0m, Y = 0..+3.5m)
    clear_scene()
    run_len = 6.0
    n_steps = 20
    step_d = run_len / n_steps
    step_h = FH / n_steps
    objs = []
    for i in range(n_steps):
        top_z = (i + 1) * step_h
        cx = -(i + 0.5) * step_d
        # Solid riser body + slightly overhanging beveled tread plate
        h_riser = min(top_z, 0.40)
        objs.append(make_box(f"StepRiser_{i}", (step_d, CS - 0.18, h_riser - 0.035), (cx, 0, top_z - 0.035 - (h_riser - 0.035) * 0.5), mat="Mat_Concrete", uv_scale=0.45, vc_mode="stair"))
        objs.append(make_box(f"TreadSlab_{i}", (step_d + 0.032, CS - 0.16, 0.042), (cx + 0.016, 0, top_z - 0.021), mat="Mat_Concrete", bevel=0.006, uv_scale=0.45, vc_mode="stair"))
        # Anti-slip grooved metal nosing strip on leading edge
        objs.append(make_box(f"EdgeStrip_{i}", (0.042, CS - 0.18, 0.018), (-(i * step_d) + 0.012, 0, top_z - 0.006), mat="Mat_MetalDark", bevel=0.003))

    # Sloped structural side stringers + smooth angled underside soffit slab
    slope_len = math.hypot(run_len, FH)
    slope_ang = math.atan2(FH, run_len)
    objs.append(make_box("StringerN", (slope_len, 0.10, 0.36), (-run_len * 0.5, CS * 0.5 - 0.05, FH * 0.5 - 0.11), (0, slope_ang, 0), mat="Mat_Concrete", bevel=0.010, vc_mode="stair"))
    objs.append(make_box("StringerS", (slope_len, 0.10, 0.36), (-run_len * 0.5, -CS * 0.5 + 0.05, FH * 0.5 - 0.11), (0, slope_ang, 0), mat="Mat_Concrete", bevel=0.010, vc_mode="stair"))
    objs.append(make_box("UnderSoffit", (slope_len, CS - 0.16, 0.16), (-run_len * 0.5, 0.0, FH * 0.5 - 0.19), (0, slope_ang, 0), mat="Mat_Concrete", vc_mode="interior"))
    export_fbx(objs, os.path.join(mod_dir, "Mod_Stair_Flight_6m.fbx"), "Mod_Stair_Flight_6m")

    # Stairwell Safety Railing 2m (1.05m tall, beveled balusters & flange caps)
    clear_scene()
    objs = [
        make_box("TopBar", (CS, 0.058, 0.048), (0, 0, 1.03), mat="Mat_MetalDark", bevel=0.008, vc_mode="frame"),
        make_box("MidBar", (CS, 0.036, 0.036), (0, 0, 0.54), mat="Mat_MetalDark", bevel=0.005, vc_mode="frame"),
        make_box("BotKick", (CS, 0.046, 0.10), (0, 0, 0.05), mat="Mat_MetalDark", bevel=0.005, vc_mode="frame"),
        make_box("SupportL", (0.058, 0.058, 1.04), (-CS * 0.5 + 0.04, 0, 0.52), mat="Mat_MetalDark", bevel=0.006),
        make_box("SupportC", (0.048, 0.048, 1.04), (0, 0, 0.52), mat="Mat_MetalDark", bevel=0.005),
        make_box("SupportR", (0.058, 0.058, 1.04), (CS * 0.5 - 0.04, 0, 0.52), mat="Mat_MetalDark", bevel=0.006),
    ]
    for bx in (-0.66, -0.33, 0.33, 0.66):
        objs.append(make_box(f"Baluster_{bx:.2f}", (0.024, 0.024, 0.90), (bx, 0, 0.54), mat="Mat_MetalDark", bevel=0.003))
    export_fbx(objs, os.path.join(mod_dir, "Mod_Railing_2m.fbx"), "Mod_Railing_2m")

    # NEW: Mod_EntranceSteps_2m — Massive concrete/stone entrance landing (-1.40m foundation plinth!) + 3 steps + metal handrail!
    # Back sits flush against exterior wall face (+Y outward from Y=0.0 -> Y=1.95m, landing top flush at Z=-0.02m)
    clear_scene()
    objs = [
        # Deep anti-float foundation core down to Z=-1.40m (strictly recessed inside cheek walls — ZERO Z-fighting!)
        make_box("FoundationPlinth", (1.84, 1.80, 1.24), (0, 0.90, -0.78), mat="Mat_Concrete", bevel=0.012, uv_scale=0.40, vc_mode="plinth_step"),
        # Top entrance landing slab (beveled granite look)
        make_box("LandingSlab", (1.88, 0.96, 0.16), (0, 0.48, -0.10), mat="Mat_Concrete", bevel=0.012, uv_scale=0.45, vc_mode="plinth_step"),
        # Metal boot-scraper grate inset near threshold
        make_box("BootGrate", (0.86, 0.42, 0.016), (0, 0.36, -0.014), mat="Mat_MetalDark", bevel=0.003),
    ]
    # 3 wide descending stone steps outward along +Y (strictly inside X=[-0.94..+0.94] between cheek walls!)
    for s in range(3):
        sz_top = -0.02 - (s + 1) * 0.16  # -0.18, -0.34, -0.50
        sy_center = 0.96 + (s + 0.5) * 0.32
        objs.append(make_box(f"ExtStep_{s}", (1.88, 0.34, 0.16), (0, sy_center + 0.01, sz_top - 0.08), mat="Mat_Concrete", bevel=0.010, uv_scale=0.45, vc_mode="plinth_step"))
        objs.append(make_box(f"ExtStepNose_{s}", (1.84, 0.036, 0.018), (0, sy_center + 0.162, sz_top - 0.006), mat="Mat_MetalDark", bevel=0.002))
    # Side masonry cheek walls (non-overlapping, spanning Z=-1.40..0.0!) + tubular metal handrails!
    slope_rx = -(math.pi * 0.5 + math.atan2(0.50, 0.84))  # slopes cleanly DOWN going +Y!
    slope_len = math.hypot(0.84, 0.50)
    for side in (-1, 1):
        hx = side * 1.01
        objs.append(make_box(f"CheekWall_{side}", (0.14, 1.94, 1.40), (hx, 0.97, -0.70), mat="Mat_Concrete", bevel=0.010, vc_mode="plinth_step"))
        objs.append(make_box(f"CheekCap_{side}", (0.18, 1.98, 0.05), (hx, 0.97, 0.00), mat="Mat_Concrete", bevel=0.008, vc_mode="trim_sill"))
        # Vertical steel posts + base plates (front post ends exactly at Z=0.42 where sloped rail meets it!)
        objs.append(make_box(f"RailBaseBack_{side}", (0.10, 0.10, 0.016), (hx, 0.16, 0.032), mat="Mat_MetalDark", bevel=0.003))
        objs.append(make_cylinder(f"RailPostBack_{side}", 0.022, 0.90, 10, (hx, 0.16, 0.47), mat="Mat_MetalDark"))
        objs.append(make_box(f"RailBaseMid_{side}", (0.10, 0.10, 0.016), (hx, 0.92, 0.032), mat="Mat_MetalDark", bevel=0.003))
        objs.append(make_cylinder(f"RailPostMid_{side}", 0.022, 0.90, 10, (hx, 0.92, 0.47), mat="Mat_MetalDark"))
        objs.append(make_box(f"RailBaseFront_{side}", (0.10, 0.10, 0.016), (hx, 1.76, 0.032), mat="Mat_MetalDark", bevel=0.003))
        objs.append(make_cylinder(f"RailPostFront_{side}", 0.022, 0.42, 10, (hx, 1.76, 0.21), mat="Mat_MetalDark"))
        # Level landing rails + correctly downward-sloped step rails!
        objs.append(make_cylinder(f"RailTopFlat_{side}", 0.025, 0.78, 10, (hx, 0.54, 0.92), rot=(math.pi * 0.5, 0, 0), mat="Mat_MetalDark"))
        objs.append(make_cylinder(f"RailSlope_{side}", 0.025, slope_len, 10, (hx, 1.34, 0.67), rot=(slope_rx, 0, 0), mat="Mat_MetalDark"))
        objs.append(make_cylinder(f"RailMidFlat_{side}", 0.014, 0.76, 8, (hx, 0.54, 0.48), rot=(math.pi * 0.5, 0, 0), mat="Mat_MetalDark"))
        objs.append(make_cylinder(f"RailMidSlope_{side}", 0.014, slope_len, 8, (hx, 1.34, 0.23), rot=(slope_rx, 0, 0), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(mod_dir, "Mod_EntranceSteps_2m.fbx"), "Mod_EntranceSteps_2m")


# ---------------------------------------------------------------------------
# 5. Upgraded Facade Accents (Chimney, Dormer, Downspout, Gutter, Cornice, Shutters, Canopy)
# ---------------------------------------------------------------------------

def build_v3_architectural_accents(mod_dir: str):
    half_t = WT_EXT * 0.5

    # 1. Mod_Chimney_V3 (brick shaft + lead flashing apron + stepped corbel + cap pillars + rain cowl!)
    clear_scene()
    objs = [
        make_box("FlashingApron", (1.02, 1.02, 0.08), (0, 0, 0.04), mat="Mat_Trim_Zinc", bevel=0.012, vc_mode="roof_accent"),
        make_box("ChimneyShaft", (0.78, 0.78, 2.28), (0, 0, 1.14), mat="Mat_ClinkerBrick", bevel=0.010, uv_scale=0.45, vc_mode="roof_accent"),
        make_box("CorbelCourse1", (0.86, 0.86, 0.09), (0, 0, 2.24), mat="Mat_ClinkerBrick", bevel=0.010, vc_mode="roof_accent"),
        make_box("ChimneyCapSlab", (0.98, 0.98, 0.11), (0, 0, 2.34), mat="Mat_Concrete", bevel=0.016, vc_mode="trim_sill"),
        # Ceramic flue liner collar + 4 little pillars + rain hood (Abdeckhaube)
        make_cylinder("ChimneyFlue", 0.15, 0.28, 12, (-0.14, 0.0, 2.52), mat="Mat_MetalDark", bevel=0.008, vc_mode="roof_accent"),
        make_cylinder("ChimneyFlueB", 0.11, 0.22, 12, (0.20, 0.0, 2.49), mat="Mat_MetalDark", bevel=0.006, vc_mode="roof_accent"),
        make_tapered_cylinder("RainCowl", 0.25, 0.03, 0.11, 12, (-0.14, 0.0, 2.75), mat="Mat_Trim_Zinc", vc_mode="roof_accent"),
        make_box("RainHoodFlat", (0.58, 0.56, 0.04), (0.02, 0.0, 2.68), mat="Mat_Trim_Zinc", bevel=0.008, vc_mode="trim_sill"),
    ]
    for px, py in ((-0.26, -0.24), (0.28, -0.24), (-0.26, 0.24), (0.28, 0.24)):
        objs.append(make_box(f"CapPillar_{px:.2f}_{py:.2f}", (0.05, 0.05, 0.28), (px, py, 2.52), mat="Mat_MetalDark", bevel=0.004))
    export_fbx(objs, os.path.join(mod_dir, "Mod_Chimney_V3.fbx"), "Mod_Chimney_V3")

    # 2. Mod_Dormer_V3 (recessed 0.14m window, sloped sill, zinc cheeks/flashing, pitched overhang roof!)
    clear_scene()
    dw, dd, dh = 2.10, 2.20, 1.56
    objs = [
        # Side cheeks + back + top header framing recessed front window!
        make_box("DormerBodyBack", (dw, dd - 0.18, dh), (0, -0.09, dh * 0.5), mat="Slot_ExtWall", bevel=0.010, uv_scale=0.38, vc_mode="roof_accent"),
        make_box("DormerCheekL", (0.30, 0.20, dh), (-(dw - 0.30) * 0.5, dd * 0.5 - 0.10, dh * 0.5), mat="Slot_ExtWall", bevel=0.008, vc_mode="roof_accent"),
        make_box("DormerCheekR", (0.30, 0.20, dh), ((dw - 0.30) * 0.5, dd * 0.5 - 0.10, dh * 0.5), mat="Slot_ExtWall", bevel=0.008, vc_mode="roof_accent"),
        make_box("DormerApron", (dw - 0.60, 0.20, 0.26), (0, dd * 0.5 - 0.10, 0.13), mat="Slot_ExtWall", vc_mode="roof_accent"),
        make_box("DormerHead", (dw - 0.60, 0.20, 0.24), (0, dd * 0.5 - 0.10, dh - 0.12), mat="Slot_ExtWall", vc_mode="roof_accent"),
        # Pitched overhang roof + side zinc flashing + front gutter fascia
        make_box("DormerRoof", (dw + 0.42, dd + 0.48, 0.14), (0, 0.14, dh + 0.10), rot=(0.14, 0, 0), mat="Slot_Roof", bevel=0.014, uv_scale=0.42, vc_mode="roof_accent"),
        make_box("DormerFascia", (dw + 0.44, 0.08, 0.15), (0, dd * 0.5 + 0.36, dh - 0.02), mat="Mat_Trim_Zinc", bevel=0.008, vc_mode="trim_sill"),
        make_box("DormerFlashL", (0.04, dd + 0.44, 0.14), (-(dw + 0.42) * 0.5, 0.14, dh + 0.06), rot=(0.14, 0, 0), mat="Mat_Trim_Zinc", bevel=0.005),
        make_box("DormerFlashR", (0.04, dd + 0.44, 0.14), ((dw + 0.42) * 0.5, 0.14, dh + 0.06), rot=(0.14, 0, 0), mat="Mat_Trim_Zinc", bevel=0.005),
        # Recessed window frame, transom, muntin, sloped sill & reflective glass!
        make_box("DormerGlass", (dw - 0.64, 0.014, dh - 0.54), (0, dd * 0.5 - 0.14, dh * 0.51), mat="Mat_WindowGlass_Clear"),
        make_box("DormerFrameT", (dw - 0.58, 0.08, 0.065), (0, dd * 0.5 - 0.12, dh - 0.25), mat="Slot_WindowFrame", bevel=0.006, vc_mode="frame"),
        make_box("DormerFrameB", (dw - 0.58, 0.08, 0.065), (0, dd * 0.5 - 0.12, 0.27), mat="Slot_WindowFrame", bevel=0.006, vc_mode="frame"),
        make_box("DormerFrameL", (0.065, 0.08, dh - 0.46), (-(dw - 0.62) * 0.5, dd * 0.5 - 0.12, dh * 0.51), mat="Slot_WindowFrame", bevel=0.006, vc_mode="frame"),
        make_box("DormerFrameR", (0.065, 0.08, dh - 0.46), ((dw - 0.62) * 0.5, dd * 0.5 - 0.12, dh * 0.51), mat="Slot_WindowFrame", bevel=0.006, vc_mode="frame"),
        make_box("DormerMullion", (0.046, 0.068, dh - 0.52), (0, dd * 0.5 - 0.11, dh * 0.51), mat="Slot_WindowFrame", bevel=0.004, vc_mode="frame"),
        make_box("DormerTransom", (dw - 0.62, 0.062, 0.040), (0, dd * 0.5 - 0.11, dh * 0.65), mat="Slot_WindowFrame", bevel=0.004),
        make_box("DormerSill", (dw - 0.46, 0.22, 0.068), (0, dd * 0.5 + 0.04, 0.22), rot=(-0.12, 0, 0), mat="Mat_Concrete", bevel=0.009, vc_mode="trim_sill"),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_Dormer_V3.fbx"), "Mod_Dormer_V3")

    # 3. Mod_CornerDownspout_3_5m (zinc pipe + flared hopper + pipe clamps/standoffs + angled kick-out shoe!)
    clear_scene()
    objs = [
        make_cylinder("PipeMain", 0.052, FH - 0.26, 12, (0, 0, FH * 0.5 + 0.04), mat="Mat_Trim_Zinc", vc_mode="roof_accent"),
        # Upper flared rainwater hopper box (Rinnenkasten)
        make_tapered_cylinder("HopperBox", 0.060, 0.115, 0.20, 10, (0, 0, FH - 0.12), mat="Mat_Trim_Zinc", vc_mode="roof_accent"),
        make_box("HopperCollar", (0.24, 0.24, 0.04), (0, 0, FH - 0.02), mat="Mat_Trim_Zinc", bevel=0.006),
        # Angled kick-out elbow shoe (Auslaufbogen) at bottom
        make_cylinder("KickOutShoe", 0.052, 0.26, 12, (0.06, 0.06, 0.10), rot=(0.45, -0.45, 0.0), mat="Mat_Trim_Zinc", vc_mode="plinth_step"),
    ]
    # 4 profiled pipe clamps (Rohrschellen) with standoff wall bolts!
    for cz in (0.48, 1.48, 2.48, 3.22):
        objs.append(make_cylinder(f"ClampRing_{cz:.2f}", 0.064, 0.042, 12, (0, 0, cz), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_box(f"ClampLug_{cz:.2f}", (0.17, 0.036, 0.032), (0, 0, cz), mat="Mat_MetalDark", bevel=0.004))
        objs.append(make_box(f"ClampBoltL_{cz:.2f}", (0.020, 0.056, 0.020), (-0.072, 0, cz), mat="Mat_Trim_Zinc", bevel=0.002))
        objs.append(make_box(f"ClampBoltR_{cz:.2f}", (0.020, 0.056, 0.020), (0.072, 0, cz), mat="Mat_Trim_Zinc", bevel=0.002))
    export_fbx(objs, os.path.join(mod_dir, "Mod_CornerDownspout_3_5m.fbx"), "Mod_CornerDownspout_3_5m")

    # 4. Mod_EavesGutter_2m (TRUE OPEN half-round gutter trough + fascia drip trim + curved brackets!)
    clear_scene()
    gy = half_t + 0.44
    objs = [
        make_curved_gutter_trough("GutterTrough", CS, 0.074, 0.012, loc=(0, gy, 0.035), mat="Mat_Trim_Zinc"),
        make_box("FasciaBoard", (CS, 0.046, 0.17), (0, gy - 0.098, 0.085), mat="Mat_Trim_Zinc", bevel=0.006, vc_mode="trim_sill"),
        make_box("FasciaDripLip", (CS, 0.065, 0.022), (0, gy - 0.082, 0.172), mat="Mat_Trim_Zinc", bevel=0.004),
    ]
    for bx in (-0.76, -0.26, 0.26, 0.76):
        objs.append(make_box(f"HangerBar_{bx:.2f}", (0.028, 0.175, 0.022), (bx, gy - 0.022, 0.068), mat="Mat_MetalDark", bevel=0.003))
        objs.append(make_box(f"HangerStrap_{bx:.2f}", (0.028, 0.024, 0.115), (bx, gy + 0.076, 0.012), mat="Mat_MetalDark", bevel=0.003))
    export_fbx(objs, os.path.join(mod_dir, "Mod_EavesGutter_2m.fbx"), "Mod_EavesGutter_2m")

    # 5. Mod_BeltCornice_2m (multi-stepped German Gesims profile with drip groove!)
    clear_scene()
    objs = [
        make_box("CorniceBase", (CS, 0.085, 0.11), (0, half_t + 0.0425, -0.05), mat="Mat_Concrete", bevel=0.010, vc_mode="trim_sill"),
        make_box("CorniceMid", (CS, 0.125, 0.085), (0, half_t + 0.0625, 0.035), mat="Mat_Concrete", bevel=0.010, vc_mode="trim_sill"),
        make_box("CorniceCrown", (CS, 0.168, 0.062), (0, half_t + 0.084, 0.100), mat="Mat_Concrete", bevel=0.012, vc_mode="trim_sill"),
        make_box("CorniceFlash", (CS, 0.180, 0.018), (0, half_t + 0.090, 0.138), rot=(-0.10, 0, 0), mat="Mat_Trim_Zinc", bevel=0.003),
    ]
    export_fbx(objs, os.path.join(mod_dir, "Mod_BeltCornice_2m.fbx"), "Mod_BeltCornice_2m")

    # 6. Mod_WindowShutters_2m (frame stiles/rails + angled overlapping louvered slats + strap hinges & shutter dogs!)
    clear_scene()
    objs = []
    for sx in (-1, 1):
        px = sx * 0.87
        sy = half_t + 0.034
        # Outer shutter perimeter frame (hollow interior filled with real angled louver slats!)
        objs.append(make_box(f"ShFrameL_{sx}", (0.052, 0.042, 1.44), (px - 0.154, sy, 1.725), mat="Mat_Wood_PaintedDoor", bevel=0.006, vc_mode="frame"))
        objs.append(make_box(f"ShFrameR_{sx}", (0.052, 0.042, 1.44), (px + 0.154, sy, 1.725), mat="Mat_Wood_PaintedDoor", bevel=0.006, vc_mode="frame"))
        objs.append(make_box(f"ShFrameT_{sx}", (0.26, 0.042, 0.065), (px, sy, 2.41), mat="Mat_Wood_PaintedDoor", bevel=0.005, vc_mode="frame"))
        objs.append(make_box(f"ShFrameM_{sx}", (0.26, 0.042, 0.060), (px, sy, 1.725), mat="Mat_Wood_PaintedDoor", bevel=0.005, vc_mode="frame"))
        objs.append(make_box(f"ShFrameB_{sx}", (0.26, 0.042, 0.075), (px, sy, 1.04), mat="Mat_Wood_PaintedDoor", bevel=0.005, vc_mode="frame"))
        # 10 angled overlapping louver slats (Lamellen)!
        for z_idx in range(5):
            objs.append(make_box(f"LouverLo_{sx}_{z_idx}", (0.262, 0.036, 0.018), (px, sy + 0.006, 1.14 + z_idx * 0.112), rot=(-0.48, 0, 0), mat="Mat_Wood_PaintedDoor", bevel=0.002))
            objs.append(make_box(f"LouverHi_{sx}_{z_idx}", (0.262, 0.036, 0.018), (px, sy + 0.006, 1.83 + z_idx * 0.112), rot=(-0.48, 0, 0), mat="Mat_Wood_PaintedDoor", bevel=0.002))
        # Iron strap hinges + wall shutter dog (Ladenhalter)
        for hz in (1.28, 2.18):
            objs.append(make_box(f"ShStrap_{sx}_{hz:.2f}", (0.24, 0.014, 0.030), (px - sx * 0.05, sy + 0.024, hz), mat="Mat_MetalDark", bevel=0.002))
            objs.append(make_cylinder(f"ShPin_{sx}_{hz:.2f}", 0.011, 0.075, 8, (px - sx * 0.175, sy + 0.016, hz), mat="Mat_MetalDark"))
        objs.append(make_box(f"ShutterDog_{sx}", (0.045, 0.030, 0.075), (px + sx * 0.16, sy + 0.024, 1.04), mat="Mat_MetalDark", bevel=0.004))
    export_fbx(objs, os.path.join(mod_dir, "Mod_WindowShutters_2m.fbx"), "Mod_WindowShutters_2m")

    # 7. Mod_EntranceCanopy_2m (sloped zinc/glass awning + profiled fascia + rain gutter lip + gusseted steel braces!)
    clear_scene()
    objs = [
        make_box("AwningWallPlate", (2.14, 0.045, 0.18), (0, half_t + 0.022, 2.72), mat="Mat_MetalDark", bevel=0.006, vc_mode="trim_sill"),
        make_box("AwningFrame", (2.18, 1.16, 0.085), (0, half_t + 0.58, 2.66), rot=(-0.11, 0, 0), mat="Mat_Trim_Zinc", bevel=0.012, vc_mode="trim_sill"),
        make_box("AwningGlaze", (1.96, 0.94, 0.026), (0, half_t + 0.58, 2.69), rot=(-0.11, 0, 0), mat="Mat_WindowGlass_Clear"),
        make_box("AwningFascia", (2.22, 0.068, 0.145), (0, half_t + 1.15, 2.60), mat="Mat_MetalDark", bevel=0.008, vc_mode="trim_sill"),
        make_box("AwningDrip", (2.22, 0.038, 0.022), (0, half_t + 1.17, 2.52), mat="Mat_Trim_Zinc", bevel=0.003),
    ]
    for sx in (-0.90, 0.90):
        objs.append(make_box(f"AwningRib_{sx:.2f}", (0.056, 1.10, 0.068), (sx, half_t + 0.56, 2.62), rot=(-0.11, 0, 0), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_box(f"BracePlate_{sx:.2f}", (0.10, 0.032, 0.22), (sx, half_t + 0.016, 2.18), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_box(f"BraceArm_{sx:.2f}", (0.052, 0.96, 0.052), (sx, half_t + 0.44, 2.38), rot=(0.45, 0, 0), mat="Mat_MetalDark", bevel=0.006))
    export_fbx(objs, os.path.join(mod_dir, "Mod_EntranceCanopy_2m.fbx"), "Mod_EntranceCanopy_2m")


# ---------------------------------------------------------------------------
# 6. Pilot Hero Landmark Overlay: Linden-Apotheke Canopy, Fascia, Red Cross & Roof HVAC
# ---------------------------------------------------------------------------

def build_pharmacy_landmark_overlay(lm_dir: str):
    clear_scene()
    objs = []
    half = 6.0
    roof_z = FH * 2.0
    fx = half + WT_EXT * 0.5

    objs.append(make_box("ShopCanopy", (1.35, 11.8, 0.28), (fx + 0.62, 0.0, 3.45), mat="Mat_Concrete", bevel=0.022, vc_mode="trim_sill"))
    objs.append(make_box("ShopCanopyTrim", (0.06, 11.86, 0.08), (fx + 1.31, 0.0, 3.57), mat="Mat_Trim_Zinc", bevel=0.008))

    # LINDEN-APOTHEKE backlit fascia signboard
    objs.append(make_box("ApothekeSignBacking", (0.22, 5.4, 1.32), (fx + 1.18, 0.0, 3.96), mat="Mat_MetalDark", bevel=0.018))
    sign_face = make_box("ApothekeSignFace", (0.04, 5.2, 1.16), (fx + 1.31, 0.0, 3.96), mat="Mat_SignApotheke")
    mesh = sign_face.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.verify()
    ys = [v.co.y for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    min_y, max_y = min(ys), max(ys)
    min_z, max_z = min(zs), max(zs)
    for face in bm.faces:
        for loop in face.loops:
            u = (loop.vert.co.y - min_y) / max(1e-4, max_y - min_y)
            v = (loop.vert.co.z - min_z) / max(1e-4, max_z - min_z)
            loop[uv_layer].uv = (u, v)
    bm.to_mesh(mesh)
    bm.free()
    objs.append(sign_face)

    # Perpendicular German Pharmacy Red Cross light-box
    objs.append(make_box("CrossBracket", (0.72, 0.12, 0.14), (fx + 0.36, -4.4, 4.25), mat="Mat_MetalDark", bevel=0.008))
    objs.append(make_box("CrossHousing", (1.05, 0.24, 1.05), (fx + 1.10, -4.4, 4.25), mat="Mat_MetalDark", bevel=0.025))
    objs.append(make_box("RedCrossV", (0.28, 0.28, 0.78), (fx + 1.10, -4.4, 4.25), mat="Mat_EmissiveRedCross", bevel=0.008))
    objs.append(make_box("RedCrossH", (0.78, 0.28, 0.28), (fx + 1.10, -4.4, 4.25), mat="Mat_EmissiveRedCross", bevel=0.008))

    # Quarantine Notice Board
    qsign = make_box("PharmacyQuarantineSign", (1.9, 0.08, 0.95), (0.0, -(half + WT_EXT * 0.5 + 0.06), 2.15), mat="Mat_SignQuarantine", bevel=0.006)
    apply_planar_uv_y_front(qsign)
    objs.append(qsign)

    # Rooftop HVAC unit & ventilation duct
    objs.append(make_box("HvacBase", (2.3, 1.7, 1.15), (-1.8, -1.6, roof_z + 0.78), mat="Mat_MetalDark", bevel=0.032, vc_mode="roof_accent"))
    objs.append(make_cylinder("HvacFan", 0.55, 0.22, 16, (-1.8, -1.6, roof_z + 1.40), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_box("HvacDuct", (1.7, 0.55, 0.55), (-0.1, -1.6, roof_z + 0.56), mat="Mat_Trim_Zinc", bevel=0.015))
    export_fbx(objs, os.path.join(lm_dir, "Landmark_LindenApotheke_Fascia.fbx"), "Landmark_LindenApotheke_Fascia")


# ---------------------------------------------------------------------------
# 7. Legacy 5 Interior Props (kept here per single-owner contract!)
# ---------------------------------------------------------------------------

def build_interior_props(prop_dir: str):
    # A) Pharmacy Sales Counter
    clear_scene()
    objs = [
        make_box("CounterBody", (2.0, 0.70, 0.96), (0, 0, 0.48), mat="Mat_Furn_MutedWood", bevel=0.014, vc_mode="interior"),
        make_box("CounterTop", (2.06, 0.78, 0.08), (0, 0, 1.00), mat="Mat_Interior_FloorConcrete", bevel=0.010, vc_mode="clean"),
        make_box("CounterPlinth", (1.96, 0.64, 0.10), (0, 0, 0.05), mat="Mat_Furn_SteelGrey", bevel=0.006),
    ]
    export_fbx(objs, os.path.join(prop_dir, "Prop_PharmacyCounter_2m.fbx"), "Prop_PharmacyCounter_2m")

    # B) Pharmacy Medicine Shelf Unit
    clear_scene()
    objs = [
        make_box("BackPanel", (1.80, 0.05, 2.05), (0, 0.21, 1.025), mat="Mat_Interior_WallPlaster"),
        make_box("SideL", (0.06, 0.46, 2.05), (-0.87, 0, 1.025), mat="Mat_Furn_SteelGrey", bevel=0.006),
        make_box("SideR", (0.06, 0.46, 2.05), (0.87, 0, 1.025), mat="Mat_Furn_SteelGrey", bevel=0.006),
    ]
    for sh_z in (0.12, 0.58, 1.04, 1.50, 1.98):
        objs.append(make_box(f"Shelf_{sh_z:.2f}", (1.76, 0.44, 0.04), (0, 0, sh_z), mat="Mat_Furn_SteelGrey", bevel=0.004))
    box_specs = [
        (-0.55, 0.68, (0.28, 0.22, 0.16), "Mat_MedicalRed"),
        (-0.15, 0.66, (0.24, 0.20, 0.12), "Mat_Interior_WallPlaster"),
        (0.42, 0.70, (0.32, 0.24, 0.20), "Mat_Furn_Cardboard"),
        (-0.38, 1.15, (0.30, 0.22, 0.18), "Mat_Interior_WallPlaster"),
        (0.25, 1.14, (0.26, 0.20, 0.16), "Mat_MedicalRed"),
        (-0.10, 1.61, (0.36, 0.24, 0.18), "Mat_Furn_Cardboard"),
    ]
    for i, (bx, bz, bsz, bmat) in enumerate(box_specs):
        objs.append(make_box(f"MedBox_{i}", bsz, (bx, -0.02, bz), mat=bmat, bevel=0.006))
    export_fbx(objs, os.path.join(prop_dir, "Prop_MedShelf_2m.fbx"), "Prop_MedShelf_2m")

    # C) Industrial Storage Rack
    clear_scene()
    objs = []
    for px in (-0.90, 0.90):
        for py in (-0.28, 0.28):
            objs.append(make_box(f"RackPost_{px}_{py}", (0.06, 0.06, 2.15), (px, py, 1.075), mat="Mat_Furn_SteelGrey", bevel=0.006))
    for rz in (0.18, 0.85, 1.50, 2.10):
        objs.append(make_box(f"RackDeck_{rz:.2f}", (1.86, 0.62, 0.045), (0, 0, rz), mat="Mat_Furn_MutedWood", bevel=0.005))
    objs.append(make_box("CargoA", (0.55, 0.45, 0.42), (-0.42, 0, 0.41), mat="Mat_Furn_Cardboard", bevel=0.010))
    objs.append(make_box("CargoB", (0.48, 0.42, 0.36), (0.36, 0, 1.05), mat="Mat_Furn_SteelGrey", bevel=0.010))
    objs.append(make_box("CargoC", (0.60, 0.44, 0.38), (-0.20, 0, 1.71), mat="Mat_Furn_Cardboard", bevel=0.010))
    export_fbx(objs, os.path.join(prop_dir, "Prop_StorageRack.fbx"), "Prop_StorageRack")

    # D) Office / Break-Room Desk
    clear_scene()
    objs = [
        make_box("DeskTop", (1.60, 0.80, 0.06), (0, 0, 0.75), mat="Mat_Furn_MutedWood", bevel=0.010),
        make_box("DrawerUnit", (0.48, 0.72, 0.72), (0.52, 0, 0.36), mat="Mat_Furn_SteelGrey", bevel=0.008),
        make_box("LegL1", (0.06, 0.06, 0.72), (-0.74, -0.34, 0.36), mat="Mat_Furn_SteelGrey", bevel=0.006),
        make_box("LegL2", (0.06, 0.06, 0.72), (-0.74, 0.34, 0.36), mat="Mat_Furn_SteelGrey", bevel=0.006),
    ]
    export_fbx(objs, os.path.join(prop_dir, "Prop_OfficeDesk.fbx"), "Prop_OfficeDesk")

    # E) Clinic Examination Table
    clear_scene()
    objs = [
        make_box("TableFrame", (1.76, 0.64, 0.08), (0, 0, 0.68), mat="Mat_Furn_SteelGrey", bevel=0.008),
        make_box("Mattress", (1.88, 0.72, 0.14), (0, 0, 0.79), mat="Mat_Furn_MutedFabric", bevel=0.022),
        make_box("HeadRest", (0.42, 0.70, 0.10), (-0.72, 0, 0.90), rot=(0, -0.22, 0), mat="Mat_Furn_MutedFabric", bevel=0.018),
    ]
    for lx in (-0.80, 0.80):
        for ly in (-0.28, 0.28):
            objs.append(make_box(f"Leg_{lx}_{ly}", (0.06, 0.06, 0.68), (lx, ly, 0.34), mat="Mat_Furn_SteelGrey", bevel=0.006))
    export_fbx(objs, os.path.join(prop_dir, "Prop_ExamTable.fbx"), "Prop_ExamTable")


# ---------------------------------------------------------------------------
# 8. Cycles Look-Dev Showcase Renderer (Gate 2 Review!)
# ---------------------------------------------------------------------------

def _make_lookdev_shader(name: str, base_rgb, rough=0.72, metal=0.0, bump_scale=28.0, bump_strength=0.14, brick=False, vc_weather=True):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tex_coord = nt.nodes.new("ShaderNodeTexCoord")
    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = bump_scale
    noise.inputs["Detail"].default_value = 6.0
    noise.inputs["Roughness"].default_value = 0.62
    nt.links.new(tex_coord.outputs["Object"], noise.inputs["Vector"])

    if brick:
        brk = nt.nodes.new("ShaderNodeTexBrick")
        brk.inputs["Scale"].default_value = 2.8
        brk.inputs["Mortar Size"].default_value = 0.024
        brk.inputs["Mortar Smooth"].default_value = 0.15
        brk.inputs["Color1"].default_value = (base_rgb[0] * 0.90, base_rgb[1] * 0.85, base_rgb[2] * 0.80, 1.0)
        brk.inputs["Color2"].default_value = (base_rgb[0] * 1.12, base_rgb[1] * 1.04, base_rgb[2] * 0.95, 1.0)
        brk.inputs["Mortar"].default_value = (0.46, 0.43, 0.39, 1.0)
        brk.inputs["Brick Width"].default_value = 0.48
        brk.inputs["Row Height"].default_value = 0.16
        nt.links.new(tex_coord.outputs["UV"], brk.inputs["Vector"])
        col_sock = brk.outputs["Color"]
        bump = nt.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.32
        bump.inputs["Distance"].default_value = 0.015
        nt.links.new(brk.outputs["Fac"], bump.inputs["Height"])
        nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    else:
        mix_n = nt.nodes.new("ShaderNodeMix")
        mix_n.data_type = 'RGBA'
        mix_n.inputs["Factor"].default_value = 0.18
        mix_n.inputs[6].default_value = (*base_rgb, 1.0)
        mix_n.inputs[7].default_value = (base_rgb[0] * 0.72, base_rgb[1] * 0.70, base_rgb[2] * 0.66, 1.0)
        nt.links.new(noise.outputs["Fac"], mix_n.inputs["Factor"])
        col_sock = mix_n.outputs[2]
        if bump_strength > 0.0:
            bump = nt.nodes.new("ShaderNodeBump")
            bump.inputs["Strength"].default_value = bump_strength
            bump.inputs["Distance"].default_value = 0.008
            nt.links.new(noise.outputs["Fac"], bump.inputs["Height"])
            nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    if vc_weather:
        # Preview our inverted vertex color weathering mask ("Col") right in Cycles!
        vcol = nt.nodes.new("ShaderNodeVertexColor")
        vcol.layer_name = "Col"
        inv = nt.nodes.new("ShaderNodeVectorMath")
        inv.operation = 'SUBTRACT'
        inv.inputs[0].default_value = (1.0, 1.0, 1.0)
        nt.links.new(vcol.outputs["Color"], inv.inputs[1])
        sep = nt.nodes.new("ShaderNodeSeparateXYZ")
        nt.links.new(inv.outputs["Vector"], sep.inputs["Vector"])

        mix_g = nt.nodes.new("ShaderNodeMix")
        mix_g.data_type = 'RGBA'
        mix_g.inputs[7].default_value = (0.14, 0.13, 0.11, 1.0)
        nt.links.new(sep.outputs["X"], mix_g.inputs["Factor"])
        nt.links.new(col_sock, mix_g.inputs[6])

        mix_m = nt.nodes.new("ShaderNodeMix")
        mix_m.data_type = 'RGBA'
        mix_m.inputs[7].default_value = (0.18, 0.25, 0.13, 1.0)
        nt.links.new(sep.outputs["Y"], mix_m.inputs["Factor"])
        nt.links.new(mix_g.outputs[2], mix_m.inputs[6])
        nt.links.new(mix_m.outputs[2], bsdf.inputs["Base Color"])
    else:
        nt.links.new(col_sock, bsdf.inputs["Base Color"])
    return mat


def _make_temp_apoc_atlas_material():
    """Creates a crisp in-memory procedural 2x2 ivy & crack-weed alpha-cutout material for Cycles look-dev ONLY."""
    import numpy as np
    sz = 512
    img = np.zeros((sz, sz, 4), dtype=np.float32)
    rng = random.Random(7711)

    def paint_leaf(cx, cy, rx, ry, ang, col):
        y0, y1 = max(0, int(cy - max(rx, ry) - 2)), min(sz, int(cy + max(rx, ry) + 3))
        x0, x1 = max(0, int(cx - max(rx, ry) - 2)), min(sz, int(cx + max(rx, ry) + 3))
        if x1 <= x0 or y1 <= y0:
            return
        yy, xx = np.mgrid[y0:y1, x0:x1]
        dx, dy = xx - cx, yy - cy
        ca, sa = math.cos(ang), math.sin(ang)
        u = (dx * ca + dy * sa) / max(1.0, rx)
        v = (-dx * sa + dy * ca) / max(1.0, ry)
        mask = (u * u + (v * (1.0 + 0.35 * u)) ** 2) <= 1.0
        img[y0:y1, x0:x1, 0] = np.where(mask, col[0], img[y0:y1, x0:x1, 0])
        img[y0:y1, x0:x1, 1] = np.where(mask, col[1], img[y0:y1, x0:x1, 1])
        img[y0:y1, x0:x1, 2] = np.where(mask, col[2], img[y0:y1, x0:x1, 2])
        img[y0:y1, x0:x1, 3] = np.where(mask, 1.0, img[y0:y1, x0:x1, 3])

    # Q_BL (x=0..256, y=0..256): Dense climbing ivy
    for _ in range(210):
        px = rng.uniform(18, 238)
        py = rng.uniform(16, 240)
        tone = rng.uniform(0.70, 1.18)
        col = (0.14 * tone, 0.25 * tone, 0.09 * tone) if rng.random() > 0.18 else (0.34 * tone, 0.22 * tone, 0.10 * tone)
        paint_leaf(px, py, rng.uniform(8, 17), rng.uniform(6, 13), rng.uniform(0, math.pi), col)

    # Q_TL (x=0..256, y=256..512): Trailing hanging vines
    for s in range(6):
        vx = 36 + s * 36 + rng.uniform(-8, 8)
        for t in range(22):
            py = 270 + t * 10.5
            px = vx + math.sin(t * 0.45 + s) * 14.0
            tone = rng.uniform(0.75, 1.18)
            col = (0.15 * tone, 0.26 * tone, 0.10 * tone) if rng.random() > 0.22 else (0.38 * tone, 0.24 * tone, 0.11 * tone)
            paint_leaf(px, py, rng.uniform(7, 15), rng.uniform(5, 11), rng.uniform(0, math.pi), col)

    # Q_BR (x=256..512, y=0..256) & Q_TR (x=256..512, y=256..512): Crack weeds
    for (y_base, max_h, count) in ((12, 165, 42), (268, 215, 52)):
        for _ in range(count):
            bx = rng.uniform(276, 492)
            lean = rng.uniform(-0.35, 0.35)
            h = rng.uniform(max_h * 0.42, max_h)
            tone = rng.uniform(0.72, 1.15)
            col = (0.24 * tone, 0.30 * tone, 0.12 * tone) if rng.random() > 0.35 else (0.38 * tone, 0.33 * tone, 0.16 * tone)
            for k in range(int(h / 4)):
                py = int(y_base + k * 4)
                px = int(bx + lean * k * 4 + math.sin(k * 0.15) * 4)
                w = max(1, int(4 * (1.0 - k * 4 / (h * 1.15))))
                if 0 <= py < sz and 256 <= px - w and px + w < sz:
                    img[py:min(sz, py + 5), px - w:px + w + 1, :3] = col
                    img[py:min(sz, py + 5), px - w:px + w + 1, 3] = 1.0

    b_img = bpy.data.images.new("TempLookdevIvyWeeds", width=sz, height=sz, alpha=True)
    b_img.pixels.foreach_set(img.ravel())
    b_img.pack()

    mat = bpy.data.materials.new("Mat_Apoc_IvyWeeds_V4")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.72
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = b_img
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def _import_fbx(path: str, loc=(0, 0, 0), rot=(0, 0, 0)):
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    added = [o for o in bpy.context.scene.objects if o not in before]
    # Wrap under a parent Empty so the FBX importer's axis-conversion rotation is 100% preserved!
    empty = bpy.data.objects.new(os.path.splitext(os.path.basename(path))[0] + "_Root", None)
    bpy.context.collection.objects.link(empty)
    empty.location = Vector(loc)
    empty.rotation_euler = Euler(rot, 'XYZ')
    for o in added:
        if o.parent is None:
            o.parent = empty
    return added


def render_architecture_lookdev(mod_dir: str, apoc_dir: str, out_png: str):
    """Renders a Cycles showcase assembling our actual exported v4 2m modules into a 2-story German facade."""
    clear_scene()
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 48
    scene.cycles.use_denoising = False
    scene.render.resolution_x = 1920
    scene.render.resolution_y = 1080
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.exposure = -0.10

    # Late-autumn overcast sky world
    world = bpy.data.worlds.new("LookdevWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.48, 0.54, 0.62, 1.0)
        bg.inputs["Strength"].default_value = 0.72

    # Assemble 5-cell wide (10m) x 2-story facade facing +Y (camera looks from +Y toward -Y!)
    xs = [-4.0, -2.0, 0.0, 2.0, 4.0]
    eg_row = [
        "Mod_Wall_Ext_ShopWindow_Clinker_2m.fbx",
        "Mod_Wall_Ext_Door_Clinker_2m.fbx",
        "Mod_Wall_Ext_Window_Clinker_2m.fbx",
        "Mod_Wall_Ext_WindowBroken_Clinker_2m.fbx",
        "Mod_Wall_Ext_Clinker_2m.fbx",
    ]
    og_row = [
        "Mod_Wall_Ext_Window_Plaster_2m.fbx",
        "Mod_Wall_Ext_WindowBoarded_Plaster_2m.fbx",
        "Mod_Wall_Ext_Plaster_2m.fbx",
        "Mod_Wall_Ext_WindowBroken_Plaster_2m.fbx",
        "Mod_Wall_Ext_Window_Plaster_2m.fbx",
    ]
    for x, fn in zip(xs, eg_row):
        _import_fbx(os.path.join(mod_dir, fn), loc=(x, 0.0, 0.0))
    for x, fn in zip(xs, og_row):
        _import_fbx(os.path.join(mod_dir, fn), loc=(x, 0.0, FH))
        _import_fbx(os.path.join(mod_dir, "Mod_BeltCornice_2m.fbx"), loc=(x, 0.0, FH))
        _import_fbx(os.path.join(mod_dir, "Mod_EavesGutter_2m.fbx"), loc=(x, 0.0, FH * 2.0 - 0.14))
        _import_fbx(os.path.join(mod_dir, "Mod_RoofParapet_2m.fbx"), loc=(x, -0.02, FH * 2.0))
        _import_fbx(os.path.join(mod_dir, "Mod_RoofSlab_2x2.fbx"), loc=(x, -1.0, FH * 2.0))
        _import_fbx(os.path.join(mod_dir, "Mod_RoofSlab_2x2.fbx"), loc=(x, -3.0, FH * 2.0))

    # Corner pillars, shutters, entrance canopy + steps, door leaf, downspout, chimney, dormer
    _import_fbx(os.path.join(mod_dir, "Mod_CornerPillar_Clinker.fbx"), loc=(-5.0, 0.02, 0.0))
    _import_fbx(os.path.join(mod_dir, "Mod_CornerPillar_Clinker.fbx"), loc=(5.0, 0.02, 0.0))
    _import_fbx(os.path.join(mod_dir, "Mod_CornerPillar_Plaster.fbx"), loc=(-5.0, 0.02, FH))
    _import_fbx(os.path.join(mod_dir, "Mod_CornerPillar_Plaster.fbx"), loc=(5.0, 0.02, FH))
    _import_fbx(os.path.join(mod_dir, "Mod_CornerDownspout_3_5m.fbx"), loc=(4.88, 0.24, -0.04))
    _import_fbx(os.path.join(mod_dir, "Mod_CornerDownspout_3_5m.fbx"), loc=(4.88, 0.24, FH - 0.04))
    _import_fbx(os.path.join(mod_dir, "Mod_Door_Leaf.fbx"), loc=(-1.24, -0.02, 0.0))
    _import_fbx(os.path.join(mod_dir, "Mod_EntranceCanopy_2m.fbx"), loc=(-2.0, 0.0, 0.0))
    _import_fbx(os.path.join(mod_dir, "Mod_EntranceSteps_2m.fbx"), loc=(-2.0, 0.14, 0.0))
    _import_fbx(os.path.join(mod_dir, "Mod_WindowShutters_2m.fbx"), loc=(-4.0, 0.0, FH))
    _import_fbx(os.path.join(mod_dir, "Mod_WindowShutters_2m.fbx"), loc=(4.0, 0.0, FH))
    _import_fbx(os.path.join(mod_dir, "Mod_Chimney_V3.fbx"), loc=(2.6, -1.35, FH * 2.0 + 0.16))
    _import_fbx(os.path.join(mod_dir, "Mod_Dormer_V3.fbx"), loc=(-0.2, -1.35, FH * 2.0 + 0.18))

    # Ground asphalt sidewalk plane + foundation plinth + dark interior backing room so windows show real depth
    bpy.ops.mesh.primitive_plane_add(size=40.0, location=(0, 2.0, -0.49))
    ground = bpy.context.active_object
    ground.name = "GroundAsphalt"
    ground.data.materials.append(_make_lookdev_shader("LK_Asphalt", (0.21, 0.21, 0.22), rough=0.82, bump_scale=55.0, bump_strength=0.16, vc_weather=False))

    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, -0.15, -0.25))
    plinth = bpy.context.active_object
    plinth.scale = (10.3, 0.60, 0.50)
    plinth.data.materials.append(_make_lookdev_shader("LK_Plinth", (0.34, 0.34, 0.32), rough=0.86, bump_scale=40.0, vc_weather=False))

    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, -2.5, FH))
    room_back = bpy.context.active_object
    room_back.scale = (11.0, 0.2, FH * 2.2)
    room_back.data.materials.append(_make_lookdev_shader("LK_DarkInt", (0.08, 0.08, 0.09), rough=0.95, bump_strength=0.0, vc_weather=False))

    # Place side walls to close interior light
    for sx in (-5.2, 5.2):
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=(sx, -1.2, FH))
        sw = bpy.context.active_object
        sw.scale = (0.2, 2.6, FH * 2.2)
        sw.data.materials.append(_make_lookdev_shader("LK_DarkInt", (0.08, 0.08, 0.09), rough=0.95, bump_strength=0.0, vc_weather=False))

    # Attach supplemental Apoc Dressing v4 (Wall Ivy & Asphalt Crack Weeds!)
    if os.path.isdir(apoc_dir):
        _import_fbx(os.path.join(apoc_dir, "Prop_Apoc_WallIvy_2m_V4.fbx"), loc=(3.85, 0.14, 0.0))
        _import_fbx(os.path.join(apoc_dir, "Prop_Apoc_WallIvy_Corner_V4.fbx"), loc=(5.12, 0.12, 0.0))
        _import_fbx(os.path.join(apoc_dir, "Prop_Apoc_AsphaltWeeds_V4.fbx"), loc=(-4.0, 0.52, -0.49))
        _import_fbx(os.path.join(apoc_dir, "Prop_Apoc_AsphaltWeedPatch_V4.fbx"), loc=(1.8, 0.48, -0.49))
        _import_fbx(os.path.join(apoc_dir, "Prop_Apoc_AsphaltWeeds_V4.fbx"), loc=(4.1, 0.55, -0.49))

    # Replace placeholder material slots with rich Cycles PBR look-dev shaders
    ivy_mat = _make_temp_apoc_atlas_material()
    mat_overrides = {
        "Slot_ExtWall": _make_lookdev_shader("LK_Clinker", (0.34, 0.13, 0.09), rough=0.82, brick=True, vc_weather=True),
        "Slot_IntWall": _make_lookdev_shader("LK_IntWall", (0.68, 0.66, 0.60), rough=0.90, vc_weather=False),
        "Slot_IntTrim": _make_lookdev_shader("LK_IntTrim", (0.76, 0.74, 0.68), rough=0.45, vc_weather=False),
        "Slot_WindowFrame": _make_lookdev_shader("LK_WinFrame", (0.84, 0.82, 0.78), rough=0.34, bump_strength=0.04, vc_weather=True),
        "Slot_Roof": _make_lookdev_shader("LK_Roof", (0.16, 0.18, 0.21), rough=0.64, bump_scale=45.0, vc_weather=True),
        "Mat_Concrete": _make_lookdev_shader("LK_Concrete", (0.38, 0.37, 0.34), rough=0.86, bump_scale=35.0, vc_weather=True),
        "Mat_ClinkerBrick": _make_lookdev_shader("LK_ClinkerChimney", (0.32, 0.13, 0.09), rough=0.84, brick=True, vc_weather=True),
        "Mat_Trim_Zinc": _make_lookdev_shader("LK_Zinc", (0.44, 0.47, 0.50), rough=0.36, metal=0.86, bump_strength=0.06, vc_weather=True),
        "Mat_MetalDark": _make_lookdev_shader("LK_MetalDark", (0.12, 0.13, 0.15), rough=0.40, metal=0.82, bump_strength=0.05, vc_weather=False),
        "Mat_WoodWeathered": _make_lookdev_shader("LK_WoodWeathered", (0.24, 0.16, 0.10), rough=0.88, bump_scale=50.0, bump_strength=0.22, vc_weather=True),
        "Mat_Wood_PaintedDoor": _make_lookdev_shader("LK_PaintedDoor", (0.14, 0.24, 0.21), rough=0.38, bump_strength=0.05, vc_weather=True),
        "Mat_Apoc_IvyWeeds_V4": ivy_mat,
    }
    plaster_mat = _make_lookdev_shader("LK_Plaster", (0.66, 0.61, 0.52), rough=0.88, bump_scale=45.0, bump_strength=0.14, vc_weather=True)
    glass_mat = bpy.data.materials.new("LK_GlassClear")
    glass_mat.use_nodes = True
    gbsdf = glass_mat.node_tree.nodes.get("Principled BSDF")
    gbsdf.inputs["Base Color"].default_value = (0.68, 0.78, 0.80, 1.0)
    gbsdf.inputs["Roughness"].default_value = 0.08
    gbsdf.inputs["IOR"].default_value = 1.50
    if "Transmission Weight" in gbsdf.inputs:
        gbsdf.inputs["Transmission Weight"].default_value = 0.82
    if "Alpha" in gbsdf.inputs:
        gbsdf.inputs["Alpha"].default_value = 0.35

    for o in bpy.context.scene.objects:
        if o.type != 'MESH':
            continue
        root_name = o.parent.name if o.parent else o.name
        root_z = o.parent.location.z if o.parent else o.location.z
        is_upper_plaster = (root_z >= FH - 0.1 and ("Plaster" in root_name or "Dormer" in root_name))
        for i, slot in enumerate(o.material_slots):
            if slot.material is None:
                continue
            mname = slot.material.name
            base = mname.split(".")[0]
            if base == "Slot_ExtWall" and is_upper_plaster:
                o.data.materials[i] = plaster_mat
            elif base == "Mat_WindowGlass_Clear":
                o.data.materials[i] = glass_mat
            elif base in mat_overrides:
                o.data.materials[i] = mat_overrides[base]

    # Sun + soft fill lights (crisp late-autumn afternoon raking sunlight to highlight 0.18m reveals!)
    bpy.ops.object.light_add(type='SUN', location=(8.0, 10.0, 12.0))
    sun = bpy.context.active_object
    sun.data.energy = 3.8
    sun.data.color = (1.0, 0.91, 0.80)
    sun.data.angle = math.radians(2.6)
    sun.rotation_euler = (math.radians(52), math.radians(8), math.radians(146))

    bpy.ops.object.light_add(type='AREA', location=(-7.0, 10.0, 5.0))
    fill = bpy.context.active_object
    fill.data.energy = 320.0
    fill.data.color = (0.76, 0.86, 1.0)
    fill.data.size = 7.0
    fill.rotation_euler = (math.radians(74), 0.0, math.radians(-145))

    # Camera framed cleanly across entire 10m x 10.5m facade + dormer + chimney cowl with breathing room!
    bpy.ops.object.camera_add(location=(-5.4, 17.6, 4.6))
    cam = bpy.context.active_object
    direction = Vector((0.2, 0.0, 4.4)) - cam.location
    cam.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    cam.data.lens = 30.0
    scene.camera = cam

    os.makedirs(os.path.dirname(out_png), exist_ok=True)
    scene.render.filepath = out_png
    bpy.ops.render.render(write_still=True)
    print(f"[LOOKDEV] Rendered architecture showcase -> {out_png}")


def main():
    argv = sys.argv
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    root_dir = os.path.abspath("Assets/_Project/Art/Models/Architecture")
    lookdev_png = None
    i = 0
    while i < len(args):
        if args[i] == "--lookdev" and i + 1 < len(args):
            lookdev_png = os.path.abspath(args[i + 1])
            i += 2
        else:
            root_dir = os.path.abspath(args[i])
            i += 1

    mod_dir = os.path.join(root_dir, "Modules")
    lm_dir = os.path.join(root_dir, "Landmarks")
    prop_dir = os.path.join(root_dir, "InteriorProps")
    os.makedirs(mod_dir, exist_ok=True)
    os.makedirs(lm_dir, exist_ok=True)
    os.makedirs(prop_dir, exist_ok=True)

    print(f"[ZSE BLENDER V4] Building modular 2m architecture kit -> {root_dir}")
    build_slabs_and_roof(mod_dir)
    build_exterior_wall_set(mod_dir, "Clinker", is_clinker=True)
    build_exterior_wall_set(mod_dir, "Plaster", is_clinker=False)
    build_shop_window(mod_dir, "Clinker", is_clinker=True)
    build_shop_window(mod_dir, "Plaster", is_clinker=False)
    build_interior_and_stairs(mod_dir)
    build_v3_architectural_accents(mod_dir)
    build_pharmacy_landmark_overlay(lm_dir)
    build_interior_props(prop_dir)
    print("[ZSE BLENDER V4] Modular architecture kit complete!")

    if lookdev_png:
        apoc_dir = os.path.abspath(os.path.join(root_dir, "..", "Environment", "V4", "ApocDressing"))
        render_architecture_lookdev(mod_dir, apoc_dir, lookdev_png)


if __name__ == "__main__":
    main()
