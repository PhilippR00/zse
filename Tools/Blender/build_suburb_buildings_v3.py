"""
ZSE Map-Generation Pipeline v3 (AP 4) — Blender 5.0 12 Distinct Central European Building Archetypes
Generates 12 handcrafted low-poly Clean-Gritty Stylized PBR building FBXs replacing 100% of legacy filler boxes:
  Suburb (6):
    1. Env_Suburb_EFH_Gable50s         (10.0 x 8.6 x 8.4m, 2F, 38° gable, chimney, basement windows, steps + canopy)
    2. Env_Suburb_Bungalow_70s         (11.6 x 9.6 x 4.2m, 1F, L-plan, flat parapet, clinker accent, garage)
    3. Env_Suburb_SemiDetached_HipRoof (12.4 x 9.0 x 8.8m, 2F, hip roof, 2 shed dormers, symmetric twin entrances)
    4. Env_Suburb_EFH_HalfHip_Bay      (10.4 x 9.2 x 8.9m, 2F, half-hip/Krüppelwalm roof, ground bay window, upper balcony)
    5. Env_Suburb_MultiFamily_3F       (13.4 x 10.0 x 11.8m, 3F, balcony row, vertical stairwell glazing, canopy)
    6. Env_Suburb_Modern_ShedRoof      (10.2 x 8.8 x 7.6m, 2F, angled 14° shed/Pultdach, plaster-wood contrast, terrace inset)
  Altstadt (3):
    7. Env_Altstadt_Townhouse_Steep    (8.6 x 10.2 x 12.2m, 3F, narrow 48° steep gable, ground shopfront, window surrounds)
    8. Env_Altstadt_HalfTimber         (9.2 x 9.4 x 10.6m, 2.5F, cantilevered upper half-timber floor, shutters, steep gable)
    9. Env_Altstadt_CornerShop         (10.4 x 10.4 x 12.0m, 3F, chamfered corner storefront, upper bay window, hip roof)
  Commercial / Perimeter / Rural (3):
   10. Env_Commercial_WorkshopHall     (13.6 x 9.8 x 6.2m, 1.5F, metal/plaster hall, sectional roll-up door, clerestory, shed roof)
   11. Env_Suburb_GarageRow            (11.2 x 6.2 x 3.2m, 1F, 3-bay garage row with ribbed metal doors, parapet, gutter)
   12. Env_Rural_BarnOrUtility         (9.6 x 7.4 x 6.8m, 1.5F, gable barn / utility outbuilding with timber doors & louvres)

Coordinate & Slot Contracts:
  - Pivot: exact (0, 0, 0) at ground footprint center.
  - Street Front: Blender -Y -> Unity +Z (export axis_forward='-Z', axis_up='Y', bake_space_transform=True).
  - Semantic Material Slots (strictly 8):
      Slot_WallGround, Slot_WallUpper, Slot_Plinth, Slot_Roof,
      Slot_WindowFrame, Slot_WindowGlass, Slot_TrimGutter, Slot_Door

Run via:
  blender --background --python Tools/Blender/build_suburb_buildings_v3.py -- Assets/_Project/Art/Models/Environment/V3/Buildings
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

# Preview RGBAs in Blender (Unity BuildingStylePalette replaces all 8 semantic slots with Shared PBR Materials)
SLOT_COLORS = {
    "Slot_WallGround":  (0.76, 0.70, 0.60, 1.0),
    "Slot_WallUpper":   (0.84, 0.80, 0.72, 1.0),
    "Slot_Plinth":      (0.46, 0.45, 0.43, 1.0),
    "Slot_Roof":        (0.54, 0.25, 0.17, 1.0),
    "Slot_WindowFrame": (0.86, 0.85, 0.82, 1.0),
    "Slot_WindowGlass": (0.12, 0.17, 0.22, 1.0),
    "Slot_TrimGutter":  (0.42, 0.44, 0.46, 1.0),
    "Slot_Door":        (0.36, 0.26, 0.20, 1.0),
}


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_material(name: str):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = SLOT_COLORS.get(name, (0.5, 0.5, 0.5, 1.0))
    return mat


def assign_material(obj, mat_name: str):
    mat = get_or_create_material(mat_name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat


def apply_box_uv(obj, texel_scale: float = 0.36):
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


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Slot_WallGround", bevel=0.0, uv_scale=0.36):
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
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_cyl(name, radius, depth, segs=10, loc=(0, 0, 0), rot=(0, 0, 0), mat="Slot_TrimGutter", uv_scale=0.5):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=radius, radius2=radius, depth=depth)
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
    return obj


def make_prism_from_verts(name, verts_list, faces_list, loc=(0, 0, 0), mat="Slot_Roof", uv_scale=0.40):
    bm = bmesh.new()
    bverts = [bm.verts.new(Vector(v)) for v in verts_list]
    for f in faces_list:
        bm.faces.new([bverts[i] for i in f])
    bm.edges.ensure_lookup_table()
    # Hard watertight manifold check (BUG-025): no open boundary edges allowed on roof/gable solids!
    open_edges = [e for e in bm.edges if len(e.link_faces) != 2]
    if open_edges:
        bm.free()
        raise RuntimeError(f"Non-manifold prism '{name}': {len(open_edges)} open/non-manifold edges!")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # Verify outward normal orientation via signed volume (> 0)
    signed_vol = bm.calc_volume(signed=True)
    if signed_vol < 0.0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


SKIRT_DEPTH = 2.80  # Deep silhouette-exact slope foundation skirt below z=0 (supports maxFootprintTerrainY elevation on hills — BUG-018 & BUG-020!)


def add_plinth_box(objs, name, sx, sy, top_z, cx=0.0, cy=0.0, bevel=0.02):
    """Silhouette-exact foundation plinth extending from -SKIRT_DEPTH up to top_z."""
    h = top_z + SKIRT_DEPTH
    cz = (top_z - SKIRT_DEPTH) * 0.5
    objs.append(make_box(name, (sx, sy, h), (cx, cy, cz), mat="Slot_Plinth", bevel=bevel))


def add_gable_roof(objs, w, d, z_base, ridge_h, overhang=0.40, ridge_along_x=True,
                   gable_mat="Slot_WallUpper", roof_mat="Slot_Roof", trim_mat="Slot_TrimGutter",
                   cx=0.0, cy=0.0):
    """Pitched gable roof with exact 0.40m eaves & verge overhang, flush wall gables, fascia, ridge & gutters."""
    # Flush triangular gable walls matching building wall plane (never floating outside walls!)
    hx, hy = w * 0.5, d * 0.5
    if ridge_along_x:
        # Gable triangles at -hx and +hx
        g_verts = [
            (-hx, -hy, 0), (hx, -hy, 0), (hx, hy, 0), (-hx, hy, 0),
            (-hx, 0, ridge_h), (hx, 0, ridge_h)
        ]
        g_faces = [
            (0, 4, 3), (1, 2, 5), (0, 3, 2, 1),
            (0, 1, 5, 4), (2, 3, 4, 5)
        ]
        objs.append(make_prism_from_verts("GableCore", g_verts, g_faces, (cx, cy, z_base), mat=gable_mat, uv_scale=0.36))

        # Thickened roof slabs extending +overhang on eaves (+/-Y) and verges (+/-X)
        slope_ang = math.atan2(ridge_h, hy)
        run_y = hy + overhang
        drop_z = overhang * math.tan(slope_ang)
        slab_len = math.hypot(run_y, ridge_h + drop_z) + 0.08
        roof_w = w + overhang * 2.0
        slab_t = 0.20
        mid_y = run_y * 0.5
        mid_z = z_base + (ridge_h - drop_z) * 0.5 + slab_t * 0.45

        objs.append(make_box("RoofSlab_Front", (roof_w, slab_len, slab_t),
                             (cx, cy - mid_y, mid_z), (slope_ang, 0, 0), mat=roof_mat, uv_scale=0.42))
        objs.append(make_box("RoofSlab_Back", (roof_w, slab_len, slab_t),
                             (cx, cy + mid_y, mid_z), (-slope_ang, 0, 0), mat=roof_mat, uv_scale=0.42))
        # Ridge cap
        objs.append(make_box("RoofRidge", (roof_w + 0.06, 0.24, 0.16),
                             (cx, cy, z_base + ridge_h + 0.16), mat=roof_mat, bevel=0.02))
        # Eaves gutters along front (-Y) & back (+Y)
        gutter_z = z_base - drop_z + 0.06
        for sy in (-1, 1):
            objs.append(make_cyl(f"Gutter_{sy}", 0.065, roof_w + 0.04, 8,
                                 (cx, cy + sy * (hy + overhang + 0.04), gutter_z), (0, math.pi * 0.5, 0), mat=trim_mat))
        # Vertical corner downspouts (2 diagonally opposite corners)
        for sx, sy in ((-1, -1), (1, 1)):
            ds_x = cx + sx * (hx + 0.06)
            ds_y = cy + sy * (hy + 0.06)
            objs.append(make_cyl(f"Downspout_{sx}_{sy}", 0.048, z_base, 8,
                                 (ds_x, ds_y, z_base * 0.5), mat=trim_mat))
    else:
        # Ridge runs along Y (gable faces street -Y and rear +Y!)
        g_verts = [
            (-hx, -hy, 0), (hx, -hy, 0), (hx, hy, 0), (-hx, hy, 0),
            (0, -hy, ridge_h), (0, hy, ridge_h)
        ]
        g_faces = [
            (0, 1, 4), (2, 3, 5), (0, 3, 2, 1),
            (0, 4, 5, 3), (1, 2, 5, 4)
        ]
        objs.append(make_prism_from_verts("GableCore", g_verts, g_faces, (cx, cy, z_base), mat=gable_mat, uv_scale=0.36))

        slope_ang = math.atan2(ridge_h, hx)
        run_x = hx + overhang
        drop_z = overhang * math.tan(slope_ang)
        slab_len = math.hypot(run_x, ridge_h + drop_z) + 0.08
        roof_d = d + overhang * 2.0
        slab_t = 0.20
        mid_x = run_x * 0.5
        mid_z = z_base + (ridge_h - drop_z) * 0.5 + slab_t * 0.45

        objs.append(make_box("RoofSlab_Left", (slab_len, roof_d, slab_t),
                             (cx - mid_x, cy, mid_z), (0, -slope_ang, 0), mat=roof_mat, uv_scale=0.42))
        objs.append(make_box("RoofSlab_Right", (slab_len, roof_d, slab_t),
                             (cx + mid_x, cy, mid_z), (0, slope_ang, 0), mat=roof_mat, uv_scale=0.42))
        objs.append(make_box("RoofRidge", (0.24, roof_d + 0.06, 0.16),
                             (cx, cy, z_base + ridge_h + 0.16), mat=roof_mat, bevel=0.02))
        gutter_z = z_base - drop_z + 0.06
        for sx in (-1, 1):
            objs.append(make_cyl(f"Gutter_{sx}", 0.065, roof_d + 0.04, 8,
                                 (cx + sx * (hx + overhang + 0.04), cy, gutter_z), (math.pi * 0.5, 0, 0), mat=trim_mat))
        for sx, sy in ((-1, -1), (1, 1)):
            objs.append(make_cyl(f"Downspout_{sx}_{sy}", 0.048, z_base, 8,
                                 (cx + sx * (hx + 0.06), cy + sy * (hy + 0.06), z_base * 0.5), mat=trim_mat))


def add_hip_roof(objs, w, d, z_base, ridge_h, overhang=0.40, ridge_ratio=0.48,
                 roof_mat="Slot_Roof", trim_mat="Slot_TrimGutter", cx=0.0, cy=0.0):
    """True 4-sided Central European Walmdach (hip roof) with 0.40m overhang, soffit & perimeter gutters."""
    ohx = w * 0.5 + overhang
    ohy = d * 0.5 + overhang
    rx = max(0.3, (w * 0.5) * ridge_ratio) if w >= d else 0.0
    ry = 0.0 if w >= d else max(0.3, (d * 0.5) * ridge_ratio)

    verts = [
        (-ohx, -ohy, 0.0), (ohx, -ohy, 0.0), (ohx, ohy, 0.0), (-ohx, ohy, 0.0),
        (-rx, -ry, ridge_h), (rx, ry, ridge_h)
    ]
    if w >= d:
        faces = [
            (0, 1, 5, 4),  # Front (-Y)
            (2, 3, 4, 5),  # Back (+Y)
            (3, 0, 4),     # Left (-X)
            (1, 2, 5),     # Right (+X)
            (3, 2, 1, 0),  # Soffit underside
        ]
    else:
        faces = [
            (0, 1, 4),     # Front (-Y)
            (2, 3, 5),     # Back (+Y)
            (3, 0, 4, 5),  # Left (-X)
            (1, 2, 5, 4),  # Right (+X)
            (3, 2, 1, 0),  # Soffit underside
        ]
    objs.append(make_prism_from_verts("HipRoof", verts, faces, (cx, cy, z_base - 0.10), mat=roof_mat, uv_scale=0.42))
    # Fascia band around eaves
    objs.append(make_box("HipFascia", (ohx * 2.0 + 0.04, ohy * 2.0 + 0.04, 0.16),
                         (cx, cy, z_base - 0.06), mat=trim_mat))
    # Perimeter gutters
    for sy in (-1, 1):
        objs.append(make_cyl(f"HipGutterY_{sy}", 0.06, ohx * 2.0 + 0.08, 8,
                             (cx, cy + sy * (ohy + 0.05), z_base - 0.08), (0, math.pi * 0.5, 0), mat=trim_mat))
    for sx in (-1, 1):
        objs.append(make_cyl(f"HipGutterX_{sx}", 0.06, ohy * 2.0 + 0.08, 8,
                             (cx + sx * (ohx + 0.05), cy, z_base - 0.08), (math.pi * 0.5, 0, 0), mat=trim_mat))
    for sx, sy in ((-1, -1), (1, 1)):
        objs.append(make_cyl(f"Downspout_{sx}_{sy}", 0.048, z_base, 8,
                             (cx + sx * (w * 0.5 + 0.06), cy + sy * (d * 0.5 + 0.06), z_base * 0.5), mat=trim_mat))


def add_half_hip_roof(objs, w, d, z_base, ridge_h, overhang=0.40,
                      gable_mat="Slot_WallUpper", roof_mat="Slot_Roof", trim_mat="Slot_TrimGutter"):
    """Krüppelwalmdach (half-hipped roof): lower gable walls with upper hipped gablets."""
    hx, hy = w * 0.5, d * 0.5
    ohx, ohy = hx + overhang, hy + overhang
    hip_z = ridge_h * 0.54
    hip_y = hy * (1.0 - 0.54)
    ridge_x = hx * 0.62

    # Trapezoidal gable walls up to hip_z
    g_verts = [
        (-hx, -hy, 0), (hx, -hy, 0), (hx, hy, 0), (-hx, hy, 0),
        (-hx, -hip_y, hip_z), (-hx, hip_y, hip_z),
        (hx, -hip_y, hip_z), (hx, hip_y, hip_z),
    ]
    g_faces = [
        (0, 4, 5, 3),  # Left trapezoid
        (1, 2, 7, 6),  # Right trapezoid
        (0, 1, 6, 4), (2, 3, 5, 7), (4, 6, 7, 5), (3, 2, 1, 0),
    ]
    objs.append(make_prism_from_verts("HalfHipCore", g_verts, g_faces, (0, 0, z_base), mat=gable_mat, uv_scale=0.36))

    # Main roof shell with clipped hip ends — 100% closed watertight manifold with planar faces, closed verges & soffit (BUG-025!)
    # Compute exact planar Y at z = hip_z along the front/back slope from (z=-0.10, y=±ohy) to (z=ridge_h, y=0.0)
    ohip_y = ohy * (ridge_h - hip_z) / max(0.05, ridge_h + 0.10)
    r_verts = [
        (-ohx, -ohy, -0.10), (ohx, -ohy, -0.10), (ohx, ohy, -0.10), (-ohx, ohy, -0.10),
        (-ohx, -ohip_y, hip_z), (-ohx, ohip_y, hip_z),
        (ohx, -ohip_y, hip_z), (ohx, ohip_y, hip_z),
        (-ridge_x, 0.0, ridge_h), (ridge_x, 0.0, ridge_h),
    ]
    r_faces = [
        (0, 1, 6, 4),        # Front lower slope (planar)
        (4, 6, 9, 8),        # Front upper slope (planar)
        (2, 3, 5, 7),        # Back lower slope (planar)
        (7, 5, 8, 9),        # Back upper slope (planar)
        (3, 0, 4, 5),        # Left gable-verge end cap (closes left side!)
        (1, 2, 7, 6),        # Right gable-verge end cap (closes right side!)
        (4, 8, 5),           # Left upper half-hip
        (6, 7, 9),           # Right upper half-hip
        (3, 2, 1, 0),        # Closed horizontal soffit underside
    ]
    objs.append(make_prism_from_verts("HalfHipRoof", r_verts, r_faces, (0, 0, z_base), mat=roof_mat, uv_scale=0.42))
    # Eaves fascia band around roof perimeter (clean closed Traufkasten)
    objs.append(make_box("HalfHipFascia", (ohx * 2.0 + 0.04, ohy * 2.0 + 0.04, 0.16), (0, 0, z_base - 0.08), mat=trim_mat))
    objs.append(make_box("HalfHipRidge", (ridge_x * 2.0 + 0.16, 0.22, 0.14), (0, 0, z_base + ridge_h + 0.05), mat=roof_mat))
    for sy in (-1, 1):
        objs.append(make_cyl(f"HHGutter_{sy}", 0.06, ohx * 2.0 + 0.06, 8,
                             (0, sy * (ohy + 0.05), z_base - 0.12), (0, math.pi * 0.5, 0), mat=trim_mat))
    for sx, sy in ((-1, -1), (1, 1)):
        objs.append(make_cyl(f"Downspout_{sx}_{sy}", 0.048, z_base, 8,
                             (sx * (hx + 0.06), sy * (hy + 0.06), z_base * 0.5), mat=trim_mat))


def add_shed_roof(objs, w, d, z_low, z_high, overhang=0.42, slope_to_front=True,
                  wall_mat="Slot_WallUpper", roof_mat="Slot_Roof", trim_mat="Slot_TrimGutter", cx=0.0, cy=0.0):
    """Modern Pultdach (single-slope shed roof) with clerestory wedge & overhang."""
    hx, hy = w * 0.5, d * 0.5
    z_f = z_low if slope_to_front else z_high
    z_b = z_high if slope_to_front else z_low
    w_verts = [
        (-hx, -hy, 0), (hx, -hy, 0), (hx, hy, 0), (-hx, hy, 0),
        (-hx, -hy, z_f - z_low), (hx, -hy, z_f - z_low),
        (hx, hy, z_b - z_low), (-hx, hy, z_b - z_low),
    ]
    # Wedge from z_low to tilted top
    wedge_h = abs(z_high - z_low)
    if slope_to_front:
        w_verts = [
            (-hx, -hy, 0), (hx, -hy, 0), (hx, hy, 0), (-hx, hy, 0),
            (hx, hy, wedge_h), (-hx, hy, wedge_h),
        ]
        w_faces = [(0, 1, 4, 5), (2, 3, 5, 4), (0, 5, 3), (1, 2, 4), (3, 2, 1, 0)]
    else:
        w_verts = [
            (-hx, -hy, 0), (hx, -hy, 0), (hx, hy, 0), (-hx, hy, 0),
            (-hx, -hy, wedge_h), (hx, -hy, wedge_h),
        ]
        w_faces = [(0, 1, 5, 4), (2, 3, 4, 5), (0, 4, 3), (1, 2, 5), (3, 2, 1, 0)]
    objs.append(make_prism_from_verts("ShedWedge", w_verts, w_faces, (cx, cy, z_low), mat=wall_mat, uv_scale=0.36))

    ang = math.atan2(wedge_h, d) * (1.0 if slope_to_front else -1.0)
    slab_d = math.hypot(d + overhang * 2.0, wedge_h * (1.0 + 2.0 * overhang / d))
    slab_w = w + overhang * 2.0
    mid_z = (z_low + z_high) * 0.5 + 0.11
    objs.append(make_box("ShedRoofSlab", (slab_w, slab_d, 0.22), (cx, cy, mid_z), (ang, 0, 0), mat=roof_mat, uv_scale=0.40))
    objs.append(make_box("ShedRoofFascia", (slab_w + 0.04, slab_d + 0.04, 0.14), (cx, cy, mid_z - 0.04), (ang, 0, 0), mat=trim_mat))
    gy = cy - (hy + overhang + 0.05) if slope_to_front else cy + (hy + overhang + 0.05)
    objs.append(make_cyl("ShedGutter", 0.065, slab_w + 0.04, 8, (cx, gy, z_low - 0.06), (0, math.pi * 0.5, 0), mat=trim_mat))
    objs.append(make_cyl("ShedDownspout", 0.048, z_low, 8, (cx - hx - 0.06, cy + (-hy - 0.06 if slope_to_front else hy + 0.06), z_low * 0.5), mat=trim_mat))


def add_chimney(objs, x, y, z_base, height=1.7, size=0.72):
    objs.append(make_box("ChimneyShaft", (size, size, height), (x, y, z_base + height * 0.5), mat="Slot_Plinth", uv_scale=0.45))
    objs.append(make_box("ChimneyCap", (size + 0.14, size + 0.14, 0.10), (x, y, z_base + height + 0.05), mat="Slot_TrimGutter", bevel=0.015))


def add_dormer(objs, x, y, z_base, w=1.85, d=2.10, h=1.35, facing="-Y"):
    """Shed dormer (Schleppgaube) deeply embedded into the roof slope so its base never overhangs the eaves."""
    sign = -1.0 if facing == "-Y" else 1.0
    # Body extends back into the roof volume (centered at y, projecting forward by d*0.42)
    cy = y
    body_h = h + 0.45  # extend 0.45m down into roof prism for zero gap on angled slope
    objs.append(make_box("DormerBody", (w, d, body_h), (x, cy, z_base + h * 0.5 - 0.225), mat="Slot_WallUpper", uv_scale=0.38))
    objs.append(make_box("DormerRoof", (w + 0.30, d + 0.36, 0.14),
                         (x, cy + sign * 0.06, z_base + h + 0.08), (sign * -0.14, 0, 0), mat="Slot_Roof", uv_scale=0.45))
    add_window(objs, (x, cy + sign * (d * 0.5), z_base + h * 0.54), facing, w=w - 0.46, h=h - 0.36, shutters=False)


def add_window(objs, center, facing="-Y", w=1.35, h=1.45, shutters=False, shopfront=False, basement=False):
    """Recessed architectural window (0.12m reveal depth) with sill, frame, mullions & optional shutters."""
    cx, cy, cz = center
    axis_map = {
        "-Y": (0.0, -1.0, 0.0),
        "+Y": (0.0, 1.0, math.pi),
        "-X": (-1.0, 0.0, -math.pi * 0.5),
        "+X": (1.0, 0.0, math.pi * 0.5),
    }
    nx, ny, rot_z = axis_map[facing]
    tx, ty = -ny, nx  # right tangent along wall

    def p(out_d, tan_off, dz):
        return (cx + nx * out_d + tx * tan_off, cy + ny * out_d + ty * tan_off, cz + dz)

    ft = 0.075 if not basement else 0.055
    depth = 0.13 if not basement else 0.09
    # Glass recessed slightly behind outer frame reveal
    objs.append(make_box("WinGlass", (w - ft * 1.2, 0.04, h - ft * 1.2), p(0.025, 0, 0), (0, 0, rot_z), mat="Slot_WindowGlass", uv_scale=0.6))
    # Outer reveal surround box (4 frame bars projecting +0.08..0.12m out for crisp shadow reveal)
    objs.append(make_box("WinFrTop", (w + 0.06, depth, ft), p(depth * 0.45, 0, h * 0.5 - ft * 0.3), (0, 0, rot_z), mat="Slot_WindowFrame"))
    objs.append(make_box("WinFrBot", (w + 0.06, depth, ft), p(depth * 0.45, 0, -h * 0.5 + ft * 0.3), (0, 0, rot_z), mat="Slot_WindowFrame"))
    objs.append(make_box("WinFrL", (ft, depth, h), p(depth * 0.45, -w * 0.5 + ft * 0.3, 0), (0, 0, rot_z), mat="Slot_WindowFrame"))
    objs.append(make_box("WinFrR", (ft, depth, h), p(depth * 0.45, w * 0.5 - ft * 0.3, 0), (0, 0, rot_z), mat="Slot_WindowFrame"))
    if not basement:
        # Center mullion & transom bar
        objs.append(make_box("WinMulV", (0.05, 0.07, h - ft), p(0.055, 0, 0), (0, 0, rot_z), mat="Slot_WindowFrame"))
        if not shopfront and h >= 1.2:
            objs.append(make_box("WinMulH", (w - ft, 0.06, 0.045), p(0.055, 0, h * 0.14), (0, 0, rot_z), mat="Slot_WindowFrame"))
        # Projecting stone sill + lintel
        objs.append(make_box("WinSill", (w + 0.20, 0.22, 0.09), p(0.08, 0, -h * 0.5 - 0.04), (0, 0, rot_z), mat="Slot_Plinth", bevel=0.01))
        if shopfront:
            objs.append(make_box("ShopLintel", (w + 0.24, 0.18, 0.16), p(0.06, 0, h * 0.5 + 0.08), (0, 0, rot_z), mat="Slot_TrimGutter"))
        if shutters:
            sh_w = w * 0.36
            for s in (-1, 1):
                objs.append(make_box(f"Shutter_{s}", (sh_w, 0.05, h - 0.04),
                                     p(0.09, s * (w * 0.5 + sh_w * 0.5 + 0.03), 0), (0, 0, rot_z), mat="Slot_Door", bevel=0.008))


def add_entrance(objs, center, facing="-Y", w=1.18, h=2.24, steps=2, canopy=True, awning_w=None):
    """Recessed residential/commercial front door with frame, steps, handrail & entrance canopy."""
    cx, cy, cz = center
    axis_map = {
        "-Y": (0.0, -1.0, 0.0),
        "+Y": (0.0, 1.0, math.pi),
        "-X": (-1.0, 0.0, -math.pi * 0.5),
        "+X": (1.0, 0.0, math.pi * 0.5),
    }
    nx, ny, rot_z = axis_map[facing]
    tx, ty = -ny, nx

    def p(out_d, tan_off, dz):
        return (cx + nx * out_d + tx * tan_off, cy + ny * out_d + ty * tan_off, cz + dz)

    # Door panel + frame + glazing slit + handle
    objs.append(make_box("DoorLeaf", (w, 0.08, h), p(0.03, 0, h * 0.5), (0, 0, rot_z), mat="Slot_Door", bevel=0.01))
    objs.append(make_box("DoorGlass", (w * 0.34, 0.09, h * 0.42), p(0.04, 0, h * 0.62), (0, 0, rot_z), mat="Slot_WindowGlass"))
    objs.append(make_box("DoorFrameL", (0.10, 0.16, h + 0.08), p(0.06, -w * 0.5 - 0.03, h * 0.5), (0, 0, rot_z), mat="Slot_WindowFrame"))
    objs.append(make_box("DoorFrameR", (0.10, 0.16, h + 0.08), p(0.06, w * 0.5 + 0.03, h * 0.5), (0, 0, rot_z), mat="Slot_WindowFrame"))
    objs.append(make_box("DoorFrameT", (w + 0.24, 0.16, 0.12), p(0.06, 0, h + 0.04), (0, 0, rot_z), mat="Slot_WindowFrame"))
    objs.append(make_box("DoorHandle", (0.04, 0.10, 0.20), p(0.09, w * 0.34, 1.05), (0, 0, rot_z), mat="Slot_TrimGutter"))

    if steps > 0:
        for s in range(steps):
            st_h = (steps - s) * 0.18
            st_d = 0.42 + s * 0.32
            # Extend step foundation down to -SKIRT_DEPTH so steps NEVER float on sloped terrain (BUG-018)!
            full_h = st_h + SKIRT_DEPTH
            center_z = -cz + (st_h - SKIRT_DEPTH) * 0.5
            objs.append(make_box(f"Step_{s}", (w + 0.62, st_d, full_h),
                                 p(st_d * 0.5, 0, center_z), (0, 0, rot_z), mat="Slot_Plinth", bevel=0.01))
        # Metal handrail anchored solidly into the bottom step masonry (never floats above ground — BUG-018!)
        rail_out = 0.42 + (steps - 1) * 0.32 - 0.08
        objs.append(make_box("StepRailPost", (0.055, 0.055, 1.18), p(rail_out, w * 0.5 + 0.22, -cz + 0.44), (0, 0, rot_z), mat="Slot_TrimGutter"))
        objs.append(make_box("StepRailBar", (0.05, rail_out + 0.12, 0.05), p(rail_out * 0.5, w * 0.5 + 0.22, -cz + 1.02), (0.20, 0, rot_z), mat="Slot_TrimGutter"))

    if canopy:
        cw = awning_w if awning_w is not None else (w + 0.95)
        objs.append(make_box("CanopyDeck", (cw, 1.05, 0.12), p(0.54, 0, h + 0.24), (0.08, 0, rot_z), mat="Slot_TrimGutter", bevel=0.015))
        for s in (-1, 1):
            objs.append(make_box(f"CanopyBrace_{s}", (0.06, 0.78, 0.06),
                                 p(0.38, s * (cw * 0.42), h + 0.04), (-0.45, 0, rot_z), mat="Slot_TrimGutter"))


def add_balcony_door(objs, center, facing="-Y", w=1.08, h=1.98, double_leaf=False):
    """Floor-to-ceiling balcony door anchored flush on balcony slab top (no windowsill, solid kickplate & lever handle)."""
    cx, cy, z_bottom = center
    cz = z_bottom + h * 0.5
    axis_map = {
        "-Y": (0.0, -1.0, 0.0),
        "+Y": (0.0, 1.0, math.pi),
        "-X": (-1.0, 0.0, -math.pi * 0.5),
        "+X": (1.0, 0.0, math.pi * 0.5),
    }
    nx, ny, rot_z = axis_map[facing]
    tx, ty = -ny, nx

    def p(out_d, tan_off, dz):
        return (cx + nx * out_d + tx * tan_off, cy + ny * out_d + ty * tan_off, cz + dz)

    ft = 0.075
    depth = 0.14
    kick_h = 0.22

    # Glazed door panel (recessed behind reveal)
    glass_h = h - ft * 1.4 - kick_h
    glass_dz = -h * 0.5 + kick_h + glass_h * 0.5 + ft * 0.35
    objs.append(make_box("BalcDoorGlass", (w - ft * 1.4, 0.04, glass_h), p(0.025, 0, glass_dz), (0, 0, rot_z), mat="Slot_WindowGlass", uv_scale=0.6))
    # Solid lower door kickplate (separates visually from regular windows)
    objs.append(make_box("BalcDoorKick", (w - ft * 1.1, 0.07, kick_h), p(0.04, 0, -h * 0.5 + kick_h * 0.5 + 0.02), (0, 0, rot_z), mat="Slot_WindowFrame"))
    # Outer reveal frame (left, right, top — no projecting stone windowsill!)
    objs.append(make_box("BalcDoorFrTop", (w + 0.06, depth, ft), p(depth * 0.45, 0, h * 0.5 - ft * 0.3), (0, 0, rot_z), mat="Slot_WindowFrame"))
    objs.append(make_box("BalcDoorFrL", (ft, depth, h), p(depth * 0.45, -w * 0.5 + ft * 0.3, 0), (0, 0, rot_z), mat="Slot_WindowFrame"))
    objs.append(make_box("BalcDoorFrR", (ft, depth, h), p(depth * 0.45, w * 0.5 - ft * 0.3, 0), (0, 0, rot_z), mat="Slot_WindowFrame"))
    # Flush low threshold plate resting on balcony slab
    objs.append(make_box("BalcDoorThresh", (w + 0.12, 0.18, 0.045), p(0.06, 0, -h * 0.5 + 0.01), (0, 0, rot_z), mat="Slot_Plinth"))
    # Mid-height transom rail at ~1.02m above slab
    transom_dz = -h * 0.5 + 1.02
    objs.append(make_box("BalcDoorRail", (w - ft, 0.06, 0.05), p(0.055, 0, transom_dz), (0, 0, rot_z), mat="Slot_WindowFrame"))
    if double_leaf:
        # Double-leaf French door center stile + twin lever handles
        objs.append(make_box("BalcDoorStile", (0.075, 0.08, h - ft), p(0.055, 0, 0), (0, 0, rot_z), mat="Slot_WindowFrame"))
        for side in (-1, 1):
            objs.append(make_box(f"BalcDoorHandle_{side}", (0.03, 0.08, 0.15), p(0.095, side * 0.08, transom_dz), (0, 0, rot_z), mat="Slot_TrimGutter"))
    else:
        # Single-leaf vertical lever handle on lock side
        objs.append(make_box("BalcDoorHandle", (0.03, 0.08, 0.15), p(0.095, w * 0.34, transom_dz), (0, 0, rot_z), mat="Slot_TrimGutter"))


def add_balcony(objs, center, facing="-Y", w=3.2, d=1.25):
    cx, cy, cz = center
    axis_map = {"-Y": (0.0, -1.0, 0.0), "+Y": (0.0, 1.0, math.pi), "-X": (-1.0, 0.0, -math.pi * 0.5), "+X": (1.0, 0.0, math.pi * 0.5)}
    nx, ny, rot_z = axis_map[facing]
    tx, ty = -ny, nx

    def p(out_d, tan_off, dz):
        return (cx + nx * out_d + tx * tan_off, cy + ny * out_d + ty * tan_off, cz + dz)

    # Reinforced concrete slab anchored into facade
    objs.append(make_box("BalcSlab", (w, d, 0.20), p(d * 0.5, 0, 0.0), (0, 0, rot_z), mat="Slot_Plinth", bevel=0.015))
    # Front rails (top handrail, mid bar, bottom toe bar)
    objs.append(make_box("BalcRailTop", (w, 0.07, 0.07), p(d - 0.05, 0, 1.04), (0, 0, rot_z), mat="Slot_TrimGutter"))
    objs.append(make_box("BalcRailMid", (w, 0.05, 0.05), p(d - 0.05, 0, 0.56), (0, 0, rot_z), mat="Slot_TrimGutter"))
    objs.append(make_box("BalcRailBot", (w, 0.045, 0.045), p(d - 0.05, 0, 0.20), (0, 0, rot_z), mat="Slot_TrimGutter"))
    # Side rails (top + mid + bottom) + wall-anchor posts cleanly meeting solid plaster wall
    for side_tag, sign in (("L", -1.0), ("R", 1.0)):
        tan_x = sign * (w * 0.5 - 0.04)
        objs.append(make_box(f"BalcSideTop{side_tag}", (0.07, d, 0.07), p(d * 0.5, tan_x, 1.04), (0, 0, rot_z), mat="Slot_TrimGutter"))
        objs.append(make_box(f"BalcSideMid{side_tag}", (0.05, d, 0.05), p(d * 0.5, tan_x, 0.56), (0, 0, rot_z), mat="Slot_TrimGutter"))
        objs.append(make_box(f"BalcSideBot{side_tag}", (0.045, d, 0.045), p(d * 0.5, tan_x, 0.20), (0, 0, rot_z), mat="Slot_TrimGutter"))
        objs.append(make_box(f"BalcWallPost{side_tag}", (0.055, 0.055, 0.96), p(0.04, tan_x, 0.56), (0, 0, rot_z), mat="Slot_TrimGutter"))
        objs.append(make_box(f"BalcSideMidPost{side_tag}", (0.045, 0.045, 0.96), p(d * 0.5, tan_x, 0.56), (0, 0, rot_z), mat="Slot_TrimGutter"))
    n_posts = max(3, int(w / 0.85) + 1)
    for i in range(n_posts):
        u = -0.5 + i / (n_posts - 1)
        objs.append(make_box(f"BalcPost_{i}", (0.05, 0.05, 0.96), p(d - 0.05, u * (w - 0.08), 0.56), (0, 0, rot_z), mat="Slot_TrimGutter"))


def ensure_all_8_slots(active_obj):
    """Guarantees deterministic slot list (no missing slots when BuildingStylePalette remaps)."""
    existing = {m.name for m in active_obj.data.materials if m is not None}
    for slot_name in SLOT_COLORS.keys():
        if slot_name not in existing:
            active_obj.data.materials.append(get_or_create_material(slot_name))


def export_building(objs, out_dir, name):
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

    ensure_all_8_slots(active)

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
    print(f"[V3 BLDG] {name}: {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | polys={len(active.data.polygons)} | mats={len(active.data.materials)}")


# ===========================================================================
# 1. Env_Suburb_EFH_Gable50s — 10.0 x 8.6 x 8.4m (2F, 38° gable, chimney, basement wins, steps)
# ===========================================================================
def build_01_suburb_efh_gable50s(out_dir):
    clear_scene()
    objs = []
    w, d = 10.0, 8.6
    hx, hy = w * 0.5, d * 0.5
    plinth_h = 0.72
    f0_h = 2.65
    f1_h = 2.45
    eaves_z = plinth_h + f0_h + f1_h  # 5.82m; roof ridge +2.60m -> ~8.42m

    add_plinth_box(objs, "Plinth", w + 0.18, d + 0.18, plinth_h, 0, 0, bevel=0.02)
    objs.append(make_box("BodyF0", (w, d, f0_h), (0, 0, plinth_h + f0_h * 0.5), mat="Slot_WallGround"))
    objs.append(make_box("BeltCourse", (w + 0.16, d + 0.16, 0.16), (0, 0, plinth_h + f0_h), mat="Slot_Plinth", bevel=0.015))
    objs.append(make_box("BodyF1", (w, d, f1_h), (0, 0, plinth_h + f0_h + f1_h * 0.5), mat="Slot_WallUpper"))

    add_gable_roof(objs, w, d, eaves_z, ridge_h=2.58, overhang=0.40, ridge_along_x=True)
    add_chimney(objs, 2.2, 1.3, eaves_z + 1.4, height=1.65, size=0.68)

    # Front (-Y) entrance + windows + basement windows
    add_entrance(objs, (-1.6, -hy, plinth_h - 0.18), "-Y", steps=3, canopy=True)
    add_window(objs, (1.6, -hy, plinth_h + 1.45), "-Y", w=1.55, h=1.38, shutters=True)
    add_window(objs, (3.6, -hy, plinth_h + 1.45), "-Y", w=1.25, h=1.38, shutters=True)
    for bx in (1.6, 3.6):
        add_window(objs, (bx, -hy - 0.08, 0.36), "-Y", w=0.82, h=0.42, basement=True)
    # Upper front windows
    for ux in (-3.2, -0.4, 2.8):
        add_window(objs, (ux, -hy, plinth_h + f0_h + 1.22), "-Y", w=1.30, h=1.26, shutters=True)
    # Back (+Y) windows
    for ux in (-3.0, 0.0, 3.0):
        add_window(objs, (ux, hy, plinth_h + 1.42), "+Y", w=1.40, h=1.36)
        add_window(objs, (ux, hy, plinth_h + f0_h + 1.22), "+Y", w=1.30, h=1.24)
    # Side gables (-X / +X)
    for side in ("-X", "+X"):
        sx = -hx if side == "-X" else hx
        add_window(objs, (sx, -1.6, plinth_h + 1.45), side, w=1.18, h=1.30)
        add_window(objs, (sx, 1.8, plinth_h + f0_h + 1.22), side, w=1.18, h=1.22)
        add_window(objs, (sx, 0.0, eaves_z + 1.05), side, w=0.92, h=0.92)

    export_building(objs, out_dir, "Env_Suburb_EFH_Gable50s")


# ===========================================================================
# 2. Env_Suburb_Bungalow_70s — 11.6 x 9.6 x 4.2m (1F, L-plan, flat parapet, clinker accent, garage)
# ===========================================================================
def build_02_suburb_bungalow_70s(out_dir):
    clear_scene()
    objs = []
    # Main horizontal wing (left+center): 11.6 x 6.4, plus projecting garage/living L-wing on right-front
    h_main = 3.55
    plinth_h = 0.42
    # Rear/main block: X in [-5.8, +5.8], Y in [-1.6, +4.8] (depth 6.4)
    add_plinth_box(objs, "PlinthMain", 11.76, 6.56, plinth_h, 0.0, 1.6, bevel=0.015)
    objs.append(make_box("WingMain", (11.6, 6.4, h_main - plinth_h), (0.0, 1.6, plinth_h + (h_main - plinth_h) * 0.5), mat="Slot_WallUpper"))
    # Front-left living projection: X in [-5.8, -0.4] (w=5.4), Y in [-4.8, -1.5] (d=3.3) -> total Y [-4.8, +4.8] = 9.6m
    add_plinth_box(objs, "PlinthL", 5.56, 3.46, plinth_h, -3.1, -3.15, bevel=0.015)
    objs.append(make_box("WingLiving", (5.4, 3.3, h_main - plinth_h), (-3.1, -3.15, plinth_h + (h_main - plinth_h) * 0.5), mat="Slot_WallGround"))
    # Integrated right-side garage wing slightly lower (h=3.15): X in [2.1, 5.8] (w=3.7), Y in [-4.2, -1.5]
    add_plinth_box(objs, "PlinthGar", 3.76, 2.76, 0.08, 3.95, -2.85, bevel=0.01)
    objs.append(make_box("WingGarage", (3.7, 2.7, 3.05), (3.95, -2.85, 1.525), mat="Slot_WallGround"))
    # Garage door facing street (-Y at y = -4.2)
    objs.append(make_box("GarageDoor", (2.75, 0.12, 2.22), (3.95, -4.22, 1.15), mat="Slot_Door", bevel=0.015))
    for rz in (0.45, 0.90, 1.35, 1.80):
        objs.append(make_box(f"GarageRib_{rz}", (2.68, 0.04, 0.04), (3.95, -4.27, rz), mat="Slot_TrimGutter"))

    # Flat roofs + overhanging crisp 70s parapet fascia (height up to 4.18m)
    objs.append(make_box("FlatRoofMain", (12.0, 6.8, 0.42), (0.0, 1.6, h_main + 0.21), mat="Slot_Roof"))
    objs.append(make_box("ParapetTrimMain", (12.12, 6.92, 0.24), (0.0, 1.6, h_main + 0.44), mat="Slot_TrimGutter", bevel=0.015))
    objs.append(make_box("FlatRoofL", (5.8, 3.7, 0.42), (-3.1, -3.15, h_main + 0.21), mat="Slot_Roof"))
    objs.append(make_box("ParapetTrimL", (5.92, 3.82, 0.24), (-3.1, -3.15, h_main + 0.44), mat="Slot_TrimGutter", bevel=0.015))
    objs.append(make_box("FlatRoofGar", (4.0, 3.0, 0.28), (3.95, -2.85, 3.16), mat="Slot_Roof"))
    objs.append(make_box("ParapetTrimGar", (4.10, 3.10, 0.16), (3.95, -2.85, 3.30), mat="Slot_TrimGutter"))
    add_chimney(objs, -1.2, 2.6, h_main + 0.35, height=1.15, size=0.62)

    # Recessed entry porch in the L-corner (X=+0.8, Y=-1.6)
    add_entrance(objs, (0.85, -1.6, plinth_h - 0.15), "-Y", steps=2, canopy=True, awning_w=2.4)
    # Large panoramic 70s living room window on front projection (-Y = -4.8)
    add_window(objs, (-3.1, -4.8, 1.82), "-Y", w=3.20, h=1.58, shopfront=False)
    # Back garden windows (+Y = +4.8)
    add_window(objs, (-3.2, 4.8, 1.82), "+Y", w=2.40, h=1.55)
    add_window(objs, (0.6, 4.8, 1.82), "+Y", w=1.65, h=1.40)
    add_window(objs, (3.6, 4.8, 1.82), "+Y", w=1.45, h=1.40)
    # Side windows
    add_window(objs, (-5.8, 1.6, 1.82), "-X", w=1.60, h=1.40)
    add_window(objs, (5.8, 1.8, 1.82), "+X", w=1.45, h=1.35)
    # Downspouts
    for sx, sy in ((-5.86, -4.86), (5.86, 4.86)):
        objs.append(make_cyl(f"Downspout_{sx}_{sy}", 0.048, h_main, 8, (sx, sy, h_main * 0.5), mat="Slot_TrimGutter"))

    export_building(objs, out_dir, "Env_Suburb_Bungalow_70s")


# ===========================================================================
# 3. Env_Suburb_SemiDetached_HipRoof — 12.4 x 9.0 x 8.8m (2F, Doppelhaus, Walmdach, 2 Gauben)
# ===========================================================================
def build_03_suburb_semidetached_hip(out_dir):
    clear_scene()
    objs = []
    w, d = 12.4, 9.0
    hx, hy = w * 0.5, d * 0.5
    plinth_h = 0.58
    f0_h, f1_h = 2.68, 2.54
    eaves_z = plinth_h + f0_h + f1_h  # 5.80m; hip ridge +3.00m -> 8.80m

    add_plinth_box(objs, "Plinth", w + 0.18, d + 0.18, plinth_h, 0, 0, bevel=0.02)
    objs.append(make_box("BodyF0", (w, d, f0_h), (0, 0, plinth_h + f0_h * 0.5), mat="Slot_WallGround"))
    objs.append(make_box("Belt", (w + 0.14, d + 0.14, 0.16), (0, 0, plinth_h + f0_h), mat="Slot_Plinth"))
    objs.append(make_box("BodyF1", (w, d, f1_h), (0, 0, plinth_h + f0_h + f1_h * 0.5), mat="Slot_WallUpper"))
    # Subtle party-wall pilaster divider in center
    objs.append(make_box("PartyDividerF", (0.20, 0.10, f0_h + f1_h), (0, -hy - 0.03, plinth_h + (f0_h + f1_h) * 0.5), mat="Slot_Plinth"))

    add_hip_roof(objs, w, d, eaves_z, ridge_h=3.02, overhang=0.42, ridge_ratio=0.46)
    add_chimney(objs, 0.0, 0.8, eaves_z + 2.1, height=1.55, size=0.78)
    # 2 symmetric front shed dormers (Schleppgauben) recessed cleanly inside the hip roof slope
    add_dormer(objs, -3.0, -hy + 1.85, eaves_z + 0.48, w=1.90, d=2.10, h=1.30, facing="-Y")
    add_dormer(objs, 3.0, -hy + 1.85, eaves_z + 0.48, w=1.90, d=2.10, h=1.30, facing="-Y")

    # Twin symmetric entrances + flanking windows
    add_entrance(objs, (-1.45, -hy, plinth_h - 0.12), "-Y", steps=2, canopy=True)
    add_entrance(objs, (1.45, -hy, plinth_h - 0.12), "-Y", steps=2, canopy=True)
    for sx in (-4.4, 4.4):
        add_window(objs, (sx, -hy, plinth_h + 1.42), "-Y", w=1.55, h=1.38)
        add_window(objs, (sx, -hy, plinth_h + f0_h + 1.25), "-Y", w=1.45, h=1.28)
    for sx in (-1.45, 1.45):
        add_window(objs, (sx, -hy, plinth_h + f0_h + 1.25), "-Y", w=1.18, h=1.28)
    # Rear windows
    for sx in (-4.2, -1.6, 1.6, 4.2):
        add_window(objs, (sx, hy, plinth_h + 1.42), "+Y", w=1.35, h=1.36)
        add_window(objs, (sx, hy, plinth_h + f0_h + 1.25), "+Y", w=1.35, h=1.26)
    # Side windows
    for side in ("-X", "+X"):
        sx = -hx if side == "-X" else hx
        add_window(objs, (sx, -1.5, plinth_h + 1.42), side, w=1.20, h=1.32)
        add_window(objs, (sx, 1.5, plinth_h + f0_h + 1.25), side, w=1.20, h=1.24)

    export_building(objs, out_dir, "Env_Suburb_SemiDetached_HipRoof")


# ===========================================================================
# 4. Env_Suburb_EFH_HalfHip_Bay — 10.4 x 9.2 x 8.9m (2F, Krüppelwalmdach, EG-Erker, OG-Balkon)
# ===========================================================================
def build_04_suburb_efh_halfhip_bay(out_dir):
    clear_scene()
    objs = []
    w, d = 10.4, 8.2  # + 1.0m front bay projection -> 9.2m depth
    hx, hy = w * 0.5, d * 0.5
    plinth_h = 0.62
    f0_h, f1_h = 2.68, 2.52
    eaves_z = plinth_h + f0_h + f1_h  # 5.82m; roof +3.08m -> 8.90m

    add_plinth_box(objs, "Plinth", w + 0.18, d + 0.18, plinth_h, 0, 0.3, bevel=0.02)
    objs.append(make_box("BodyF0", (w, d, f0_h), (0, 0.3, plinth_h + f0_h * 0.5), mat="Slot_WallGround"))
    objs.append(make_box("BodyF1", (w, d, f1_h), (0, 0.3, plinth_h + f0_h + f1_h * 0.5), mat="Slot_WallUpper"))

    # Ground-floor projecting bay window (Erker) on right front (X=+2.2, projecting 1.1m toward -Y)
    bay_w, bay_d = 3.5, 1.15
    bay_y = 0.3 - hy - bay_d * 0.5
    add_plinth_box(objs, "BayPlinth", bay_w + 0.12, bay_d + 0.12, plinth_h, 2.2, bay_y, bevel=0.015)
    objs.append(make_box("BayBody", (bay_w, bay_d, f0_h), (2.2, bay_y, plinth_h + f0_h * 0.5), mat="Slot_WallGround"))
    add_window(objs, (2.2, bay_y - bay_d * 0.5, plinth_h + 1.44), "-Y", w=2.25, h=1.42)
    add_window(objs, (2.2 - bay_w * 0.5, bay_y, plinth_h + 1.44), "-X", w=0.72, h=1.42)
    add_window(objs, (2.2 + bay_w * 0.5, bay_y, plinth_h + 1.44), "+X", w=0.72, h=1.42)

    # Upper balcony sitting directly on top of the ground-floor bay with real double-leaf balcony door (BUG-031)
    add_balcony(objs, (2.2, 0.3 - hy, plinth_h + f0_h + 0.06), "-Y", w=bay_w + 0.16, d=bay_d + 0.12)
    add_balcony_door(objs, (2.2, 0.3 - hy, plinth_h + f0_h + 0.15), "-Y", w=1.76, h=2.02, double_leaf=True)

    # Half-hip roof centered on main volume (shifted +0.3 in Y)
    roof_objs = []
    add_half_hip_roof(roof_objs, w, d, eaves_z, ridge_h=3.08, overhang=0.40)
    for ro in roof_objs:
        ro.location.y += 0.3
        objs.append(ro)
    add_chimney(objs, -2.2, 1.2, eaves_z + 1.8, height=1.55, size=0.68)

    # Entrance on front left
    add_entrance(objs, (-2.3, 0.3 - hy, plinth_h - 0.12), "-Y", steps=2, canopy=True)
    add_window(objs, (-2.3, 0.3 - hy, plinth_h + f0_h + 1.26), "-Y", w=1.40, h=1.30, shutters=True)
    # Rear & side windows
    for ux in (-3.0, 0.0, 3.0):
        add_window(objs, (ux, 0.3 + hy, plinth_h + 1.44), "+Y", w=1.45, h=1.38)
        add_window(objs, (ux, 0.3 + hy, plinth_h + f0_h + 1.26), "+Y", w=1.35, h=1.26)
    for side in ("-X", "+X"):
        sx = -hx if side == "-X" else hx
        add_window(objs, (sx, 1.6, plinth_h + 1.44), side, w=1.25, h=1.32)
        add_window(objs, (sx, 1.6, plinth_h + f0_h + 1.26), side, w=1.25, h=1.24)

    export_building(objs, out_dir, "Env_Suburb_EFH_HalfHip_Bay")


# ===========================================================================
# 5. Env_Suburb_MultiFamily_3F — 13.4 x 10.0 x 11.8m (3F, MFH, Balkonzeile, Treppenhaus-Glasband)
# ===========================================================================
def build_05_suburb_multifamily_3f(out_dir):
    clear_scene()
    objs = []
    w, d = 13.4, 10.0
    hx, hy = w * 0.5, d * 0.5
    plinth_h = 0.72
    fl_h = 2.72
    eaves_z = plinth_h + 3 * fl_h  # 8.88m; gable +2.92m -> 11.80m

    add_plinth_box(objs, "Plinth", w + 0.18, d + 0.18, plinth_h, 0, 0, bevel=0.02)
    objs.append(make_box("BodyF0", (w, d, fl_h), (0, 0, plinth_h + fl_h * 0.5), mat="Slot_WallGround"))
    objs.append(make_box("Belt1", (w + 0.16, d + 0.16, 0.16), (0, 0, plinth_h + fl_h), mat="Slot_Plinth"))
    objs.append(make_box("BodyUpper", (w, d, fl_h * 2.0), (0, 0, plinth_h + fl_h * 2.0), mat="Slot_WallUpper"))
    objs.append(make_box("Cornice", (w + 0.24, d + 0.24, 0.20), (0, 0, eaves_z - 0.10), mat="Slot_Plinth"))

    add_gable_roof(objs, w, d, eaves_z, ridge_h=2.92, overhang=0.42, ridge_along_x=True)
    add_chimney(objs, -3.5, 1.6, eaves_z + 1.6, height=1.7, size=0.78)
    add_chimney(objs, 3.5, 1.6, eaves_z + 1.6, height=1.7, size=0.78)

    # Central vertical stairwell glass band + main entrance canopy
    add_entrance(objs, (0.0, -hy, plinth_h - 0.16), "-Y", w=1.45, h=2.30, steps=3, canopy=True, awning_w=2.6)
    # Recessed stairwell projection with tall continuous glazing
    objs.append(make_box("StairBandFrame", (2.10, 0.22, fl_h * 2.05), (0.0, -hy - 0.06, plinth_h + fl_h * 1.98), mat="Slot_WindowFrame"))
    objs.append(make_box("StairBandGlass", (1.82, 0.14, fl_h * 1.92), (0.0, -hy - 0.11, plinth_h + fl_h * 1.98), mat="Slot_WindowGlass"))
    for tz in (plinth_h + fl_h * 1.5, plinth_h + fl_h * 2.0, plinth_h + fl_h * 2.5):
        objs.append(make_box(f"StairTransom_{tz:.1f}", (1.96, 0.16, 0.08), (0.0, -hy - 0.12, tz), mat="Slot_WindowFrame"))

    # Balcony row on F1 & F2 (left & right wings) with real floor-to-ceiling balcony doors & zero window clipping (BUG-031)
    for fi in range(3):
        fz = plinth_h + fi * fl_h
        # Rear facade (+Y): 4 standard windows per floor
        for sx in (-4.6, -2.5, 2.5, 4.6):
            add_window(objs, (sx, hy, fz + 1.42), "+Y", w=1.42, h=1.38)
        if fi == 0:
            # Ground floor front (-Y): 4 standard windows
            for sx in (-4.6, -2.5, 2.5, 4.6):
                add_window(objs, (sx, -hy, fz + 1.42), "-Y", w=1.42, h=1.38)
        else:
            # 1. OG & 2. OG front (-Y): 4.20m balconies at +/-3.75m (span [1.65..5.85])
            # Inner opening at +/-2.55m: floor-to-ceiling balcony door (w=1.08, h=1.98, z_bot=fz+0.15 -> top fz+2.13)
            # Outer opening at +/-4.55m: high-sill matching window (w=1.38, h=1.24, cz=fz+1.51 -> sill fz+0.89, top fz+2.13)
            # Side railings at +/-1.69m & +/-5.81m have >=0.29m solid plaster clearance to all frames/sills!
            for sign in (-1.0, 1.0):
                add_balcony(objs, (sign * 3.75, -hy, fz + 0.06), "-Y", w=4.20, d=1.20)
                add_balcony_door(objs, (sign * 2.55, -hy, fz + 0.15), "-Y", w=1.08, h=1.98, double_leaf=False)
                add_window(objs, (sign * 4.55, -hy, fz + 1.51), "-Y", w=1.38, h=1.24)
    # Side windows
    for side in ("-X", "+X"):
        sx = -hx if side == "-X" else hx
        for fi in range(3):
            fz = plinth_h + fi * fl_h + 1.42
            add_window(objs, (sx, -2.0, fz), side, w=1.22, h=1.30)
            add_window(objs, (sx, 2.0, fz), side, w=1.22, h=1.30)

    export_building(objs, out_dir, "Env_Suburb_MultiFamily_3F")


# ===========================================================================
# 6. Env_Suburb_Modern_ShedRoof — 10.2 x 8.8 x 7.6m (2F, Pultdach 14°, Winkelhaus, Terrassen-Einschnitt)
# ===========================================================================
def build_06_suburb_modern_shedroof(out_dir):
    clear_scene()
    objs = []
    w, d = 10.2, 8.8
    hx, hy = w * 0.5, d * 0.5
    plinth_h = 0.38
    f0_h, f1_h = 2.75, 2.55
    z_low = plinth_h + f0_h + f1_h  # 5.68m
    z_high = z_low + d * math.tan(math.radians(13.0))  # ~7.71m

    # Ground floor has a recessed front-right terrace cutout (X in [1.4, 5.1], Y in [-4.4, -2.2])
    add_plinth_box(objs, "Plinth", w + 0.14, d + 0.14, plinth_h, 0, 0, bevel=0.015)
    # Ground main body (full back + left front)
    objs.append(make_box("F0_Back", (w, d - 2.2, f0_h), (0, 1.1, plinth_h + f0_h * 0.5), mat="Slot_WallGround"))
    objs.append(make_box("F0_FrontLeft", (w - 3.6, 2.2, f0_h), (-1.8, -hy + 1.1, plinth_h + f0_h * 0.5), mat="Slot_WallGround"))
    # Terrace corner support column (modern cantilever feel)
    objs.append(make_box("TerraceColumn", (0.28, 0.28, f0_h), (hx - 0.24, -hy + 0.24, plinth_h + f0_h * 0.5), mat="Slot_TrimGutter"))
    # Full upper story overhanging terrace (plaster/wood contrast via Slot_WallUpper)
    objs.append(make_box("BodyF1", (w, d, f1_h), (0, 0, plinth_h + f0_h + f1_h * 0.5), mat="Slot_WallUpper"))
    # Horizontal timber/trim accent band between floors
    objs.append(make_box("ModernBand", (w + 0.14, d + 0.14, 0.20), (0, 0, plinth_h + f0_h), mat="Slot_TrimGutter"))

    add_shed_roof(objs, w, d, z_low=z_low, z_high=z_high, overhang=0.45, slope_to_front=False)

    # Entrance tucked under terrace overhang + large modern windows
    add_entrance(objs, (2.8, -hy + 2.2, plinth_h - 0.08), "-Y", steps=1, canopy=False)
    add_window(objs, (-2.0, -hy, plinth_h + 1.45), "-Y", w=2.70, h=1.70)
    add_window(objs, (-2.6, -hy, plinth_h + f0_h + 1.28), "-Y", w=2.20, h=1.36)
    add_window(objs, (2.2, -hy, plinth_h + f0_h + 1.28), "-Y", w=2.20, h=1.36)
    # High clerestory ribbon windows along taller front/side upper wall
    add_window(objs, (-2.4, hy, plinth_h + 1.45), "+Y", w=2.40, h=1.60)
    add_window(objs, (2.4, hy, plinth_h + 1.45), "+Y", w=2.20, h=1.60)
    add_window(objs, (-2.4, hy, plinth_h + f0_h + 1.28), "+Y", w=1.80, h=1.30)
    add_window(objs, (2.4, hy, plinth_h + f0_h + 1.28), "+Y", w=1.80, h=1.30)
    for side in ("-X", "+X"):
        sx = -hx if side == "-X" else hx
        add_window(objs, (sx, 1.4, plinth_h + 1.45), side, w=1.40, h=1.50)
        add_window(objs, (sx, 1.4, plinth_h + f0_h + 1.28), side, w=1.40, h=1.30)

    export_building(objs, out_dir, "Env_Suburb_Modern_ShedRoof")


# ===========================================================================
# 7. Env_Altstadt_Townhouse_Steep — 8.6 x 10.2 x 12.2m (3F, Bürgerhaus, 48° steiles Satteldach, EG-Laden)
# ===========================================================================
def build_07_altstadt_townhouse_steep(out_dir):
    clear_scene()
    objs = []
    w, d = 8.6, 10.2
    hx, hy = w * 0.5, d * 0.5
    plinth_h = 0.52
    f0_h, f1_h, f2_h = 3.15, 2.65, 2.50
    eaves_z = plinth_h + f0_h + f1_h + f2_h  # 8.82m; steep gable facing street (ridge along Y) +3.45m -> 12.27m

    add_plinth_box(objs, "Plinth", w + 0.16, d + 0.16, plinth_h, 0, 0, bevel=0.02)
    objs.append(make_box("BodyF0", (w, d, f0_h), (0, 0, plinth_h + f0_h * 0.5), mat="Slot_WallGround"))
    objs.append(make_box("ShopCornice", (w + 0.28, d + 0.22, 0.22), (0, 0, plinth_h + f0_h), mat="Slot_Plinth", bevel=0.02))
    objs.append(make_box("BodyUpper", (w, d, f1_h + f2_h), (0, 0, plinth_h + f0_h + (f1_h + f2_h) * 0.5), mat="Slot_WallUpper"))
    objs.append(make_box("BeltF2", (w + 0.16, d + 0.16, 0.14), (0, 0, plinth_h + f0_h + f1_h), mat="Slot_Plinth"))

    # Steep historic gable facing street (ridge_along_x=False -> tall triangular gable faces -Y street!)
    add_gable_roof(objs, w, d, eaves_z, ridge_h=3.45, overhang=0.40, ridge_along_x=False)
    add_chimney(objs, 1.8, 1.4, eaves_z + 2.1, height=1.7, size=0.68)

    # Ground-floor Altstadt shopfront + recessed shop entrance
    add_entrance(objs, (-2.6, -hy, 0.18), "-Y", w=1.22, h=2.36, steps=1, canopy=True, awning_w=1.8)
    add_window(objs, (1.1, -hy, plinth_h + 1.40), "-Y", w=4.20, h=2.15, shopfront=True)
    # Stone quoins / corner pilasters
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(make_box(f"Quoin_{sx}_{sy}", (0.28, 0.28, eaves_z),
                                 (sx * (hx - 0.08), sy * (hy - 0.08), eaves_z * 0.5), mat="Slot_Plinth"))

    # Tall Altstadt upper windows with surrounds & shutters + attic gable window
    for fz in (plinth_h + f0_h + 1.32, plinth_h + f0_h + f1_h + 1.26):
        for ux in (-2.5, 0.0, 2.5):
            add_window(objs, (ux, -hy, fz), "-Y", w=1.18, h=1.52, shutters=True)
            add_window(objs, (ux, hy, fz), "+Y", w=1.18, h=1.48)
    add_window(objs, (0.0, -hy, eaves_z + 1.35), "-Y", w=1.12, h=1.26, shutters=True)
    add_window(objs, (0.0, hy, eaves_z + 1.35), "+Y", w=1.06, h=1.18)
    for side in ("-X", "+X"):
        sx = -hx if side == "-X" else hx
        add_window(objs, (sx, 0.0, plinth_h + f0_h + 1.32), side, w=1.10, h=1.42)
        add_window(objs, (sx, 0.0, plinth_h + f0_h + f1_h + 1.26), side, w=1.10, h=1.38)

    export_building(objs, out_dir, "Env_Altstadt_Townhouse_Steep")


# ===========================================================================
# 8. Env_Altstadt_HalfTimber — 9.2 x 9.4 x 10.6m (2.5F, Fachwerk-Giebelhaus, auskragendes OG, Läden)
# ===========================================================================
def build_08_altstadt_halftimber(out_dir):
    clear_scene()
    objs = []
    w0, d0 = 8.8, 9.0
    w1, d1 = 9.2, 9.4  # Upper story cantilevers +0.20m outward like authentic medieval Fachwerk!
    plinth_h = 0.60
    f0_h, f1_h = 2.95, 2.85
    eaves_z = plinth_h + f0_h + f1_h  # 6.40m; steep gable +4.20m -> 10.60m

    add_plinth_box(objs, "Plinth", w0 + 0.18, d0 + 0.18, plinth_h, 0, 0, bevel=0.02)
    objs.append(make_box("BodyF0", (w0, d0, f0_h), (0, 0, plinth_h + f0_h * 0.5), mat="Slot_WallGround"))
    # Carved oak corbel beam band supporting cantilevered upper half-timber floor
    objs.append(make_box("CantileverBeam", (w1 + 0.12, d1 + 0.12, 0.24), (0, 0, plinth_h + f0_h), mat="Slot_Door"))
    for bx in (-3.8, -1.9, 0.0, 1.9, 3.8):
        objs.append(make_box(f"CorbelF_{bx}", (0.20, 0.34, 0.24), (bx, -d0 * 0.5 - 0.12, plinth_h + f0_h - 0.16), mat="Slot_Door"))
    objs.append(make_box("BodyF1_Fachwerk", (w1, d1, f1_h), (0, 0, plinth_h + f0_h + f1_h * 0.5), mat="Slot_WallUpper"))

    # Exposed structural timber framing accents on front gable (-Y)
    for tx in (-w1 * 0.5 + 0.08, -1.6, 1.6, w1 * 0.5 - 0.08):
        objs.append(make_box(f"TimberPost_{tx:.1f}", (0.16, 0.08, f1_h), (tx, -d1 * 0.5 - 0.02, plinth_h + f0_h + f1_h * 0.5), mat="Slot_Door"))
    objs.append(make_box("TimberBeamTop", (w1 + 0.08, 0.10, 0.18), (0, -d1 * 0.5 - 0.03, eaves_z - 0.06), mat="Slot_Door"))

    add_gable_roof(objs, w1, d1, eaves_z, ridge_h=4.15, overhang=0.44, ridge_along_x=False)
    add_chimney(objs, -1.6, 1.5, eaves_z + 2.4, height=1.8, size=0.68)

    # Entrance & shuttered windows
    add_entrance(objs, (-1.8, -d0 * 0.5, plinth_h - 0.14), "-Y", steps=2, canopy=True)
    add_window(objs, (1.6, -d0 * 0.5, plinth_h + 1.52), "-Y", w=1.60, h=1.45, shutters=True)
    for ux in (-2.6, 0.0, 2.6):
        add_window(objs, (ux, -d1 * 0.5, plinth_h + f0_h + 1.42), "-Y", w=1.18, h=1.38, shutters=True)
        add_window(objs, (ux, d1 * 0.5, plinth_h + f0_h + 1.42), "+Y", w=1.18, h=1.36)
    add_window(objs, (-1.1, -d1 * 0.5, eaves_z + 1.32), "-Y", w=1.05, h=1.18, shutters=True)
    add_window(objs, (1.1, -d1 * 0.5, eaves_z + 1.32), "-Y", w=1.05, h=1.18, shutters=True)
    add_window(objs, (0.0, -d1 * 0.5, eaves_z + 2.95), "-Y", w=0.82, h=0.82)
    for side in ("-X", "+X"):
        sx = -w1 * 0.5 if side == "-X" else w1 * 0.5
        add_window(objs, (sx, -1.6, plinth_h + f0_h + 1.42), side, w=1.12, h=1.34, shutters=True)
        add_window(objs, (sx, 1.8, plinth_h + f0_h + 1.42), side, w=1.12, h=1.34, shutters=True)

    export_building(objs, out_dir, "Env_Altstadt_HalfTimber")


# ===========================================================================
# 9. Env_Altstadt_CornerShop — 10.4 x 10.4 x 12.0m (3F, Eckhaus, abgeschrägte Ecke, Ladenfront, OG-Erker, Walmdach)
# ===========================================================================
def build_09_altstadt_cornershop(out_dir):
    clear_scene()
    objs = []
    w, d = 10.4, 10.4
    hx, hy = w * 0.5, d * 0.5
    cham = 2.1  # 45° chamfer on front-left corner (-hx, -hy)
    plinth_h = 0.48
    f0_h, f1_h, f2_h = 3.25, 2.70, 2.55
    eaves_z = plinth_h + f0_h + f1_h + f2_h  # 8.98m; hip roof +3.02m -> 12.00m

    def make_chamfered_story(name, z0, z1, expand, mat):
        x0, x1 = -hx - expand, hx + expand
        y0, y1 = -hy - expand, hy + expand
        c = cham
        poly = [
            (x0 + c, y0), (x1, y0), (x1, y1), (x0, y1), (x0, y0 + c)
        ]
        verts = [(px, py, z0) for (px, py) in poly] + [(px, py, z1) for (px, py) in poly]
        n = len(poly)
        faces = [list(range(n - 1, -1, -1)), list(range(n, 2 * n))]
        for i in range(n):
            ni = (i + 1) % n
            faces.append([i, ni, n + ni, n + i])
        return make_prism_from_verts(name, verts, faces, mat=mat, uv_scale=0.36)

    objs.append(make_chamfered_story("Plinth", -SKIRT_DEPTH, plinth_h, 0.08, "Slot_Plinth"))
    objs.append(make_chamfered_story("BodyF0", plinth_h, plinth_h + f0_h, 0.0, "Slot_WallGround"))
    objs.append(make_chamfered_story("BeltShop", plinth_h + f0_h - 0.04, plinth_h + f0_h + 0.18, 0.14, "Slot_Plinth"))
    objs.append(make_chamfered_story("BodyUpper", plinth_h + f0_h + 0.18, eaves_z, 0.0, "Slot_WallUpper"))

    # Upper projecting corner bay turret (OG-Erker) over the chamfered corner!
    cx_bay = -hx + cham * 0.45 - 0.18
    cy_bay = -hy + cham * 0.45 - 0.18
    objs.append(make_box("CornerBay", (2.35, 2.35, f1_h + f2_h - 0.1),
                         (cx_bay, cy_bay, plinth_h + f0_h + (f1_h + f2_h) * 0.5), (0, 0, math.pi * 0.25), mat="Slot_WallUpper"))
    objs.append(make_box("CornerBayRoof", (2.65, 2.65, 0.65),
                         (cx_bay, cy_bay, eaves_z + 0.25), (0, 0, math.pi * 0.25), mat="Slot_Roof", bevel=0.06))
    # Corner shop entrance centered on 45° chamfer
    objs.append(make_box("CornerDoor", (1.35, 0.12, 2.45),
                         (-hx + cham * 0.5, -hy + cham * 0.5, 1.30), (0, 0, -math.pi * 0.25), mat="Slot_Door"))
    objs.append(make_box("CornerDoorGlass", (0.75, 0.14, 1.55),
                         (-hx + cham * 0.5, -hy + cham * 0.5, 1.48), (0, 0, -math.pi * 0.25), mat="Slot_WindowGlass"))

    add_hip_roof(objs, w, d, eaves_z, ridge_h=3.02, overhang=0.42, ridge_ratio=0.35)
    add_chimney(objs, 2.0, 2.0, eaves_z + 1.8, height=1.65, size=0.72)

    # Wide storefront windows on both street-facing facades (-Y and -X)
    add_window(objs, (1.4, -hy, plinth_h + 1.42), "-Y", w=4.40, h=2.18, shopfront=True)
    add_window(objs, (-hx, 1.4, plinth_h + 1.42), "-X", w=4.40, h=2.18, shopfront=True)
    # Upper residential windows
    for fz in (plinth_h + f0_h + 1.42, plinth_h + f0_h + f1_h + 1.32):
        for ux in (-0.8, 2.6):
            add_window(objs, (ux, -hy, fz), "-Y", w=1.28, h=1.46, shutters=True)
        for uy in (-0.8, 2.6):
            add_window(objs, (-hx, uy, fz), "-X", w=1.28, h=1.46, shutters=True)
        for ux in (-2.4, 2.4):
            add_window(objs, (ux, hy, fz), "+Y", w=1.28, h=1.42)
        for uy in (-2.4, 2.4):
            add_window(objs, (hx, uy, fz), "+X", w=1.28, h=1.42)

    export_building(objs, out_dir, "Env_Altstadt_CornerShop")


# ===========================================================================
# 10. Env_Commercial_WorkshopHall — 13.6 x 9.8 x 6.2m (1.5F, Trapezblech/Putz, Rolltor, Oberlicht, Pultdach)
# ===========================================================================
def build_10_commercial_workshophall(out_dir):
    clear_scene()
    objs = []
    w, d = 13.6, 9.8
    hx, hy = w * 0.5, d * 0.5
    plinth_h = 1.65  # High concrete/masonry lower industrial skirt
    upper_h = 3.25
    z_low = plinth_h + upper_h  # 4.90m -> rises to 6.18m on street front

    add_plinth_box(objs, "HallFoundationSkirt", w + 0.10, d + 0.10, 0.08, 0, 0, bevel=0.01)
    objs.append(make_box("LowerMasonry", (w + 0.10, d + 0.10, plinth_h + 0.08), (0, 0, plinth_h * 0.5 - 0.04), mat="Slot_WallGround"))
    objs.append(make_box("UpperCladding", (w, d, upper_h), (0, 0, plinth_h + upper_h * 0.5), mat="Slot_WallUpper"))
    # External steel structural pilasters
    for px in (-hx + 0.15, -2.2, 2.2, hx - 0.15):
        objs.append(make_box(f"PilasterF_{px:.1f}", (0.24, 0.16, z_low), (px, -hy - 0.04, z_low * 0.5), mat="Slot_TrimGutter"))
        objs.append(make_box(f"PilasterB_{px:.1f}", (0.24, 0.16, z_low), (px, hy + 0.04, z_low * 0.5), mat="Slot_TrimGutter"))

    add_shed_roof(objs, w, d, z_low=z_low, z_high=6.15, overhang=0.45, slope_to_front=False,
                  wall_mat="Slot_WallUpper", roof_mat="Slot_Roof", trim_mat="Slot_TrimGutter")

    # Wide industrial sectional roll-up door + side personnel door on front (-Y)
    objs.append(make_box("RollDoorFrame", (4.10, 0.20, 3.65), (-2.4, -hy - 0.04, 1.825), mat="Slot_TrimGutter"))
    objs.append(make_box("RollDoorPanel", (3.82, 0.14, 3.45), (-2.4, -hy - 0.06, 1.725), mat="Slot_Door"))
    for rz in (0.55, 1.10, 1.65, 2.20, 2.75, 3.25):
        objs.append(make_box(f"RollRib_{rz:.1f}", (3.78, 0.05, 0.05), (-2.4, -hy - 0.12, rz), mat="Slot_TrimGutter"))
    add_entrance(objs, (3.4, -hy, 0.08), "-Y", w=1.18, h=2.24, steps=1, canopy=True, awning_w=2.1)
    # High clerestory window strip (Oberlichtband) along front & sides
    for cx in (-4.4, 0.0, 4.4):
        add_window(objs, (cx, -hy, 4.45), "-Y", w=3.20, h=0.88, basement=False)
        add_window(objs, (cx, hy, 4.05), "+Y", w=3.00, h=0.88)
    for side in ("-X", "+X"):
        sx = -hx if side == "-X" else hx
        add_window(objs, (sx, -2.0, 4.10), side, w=2.80, h=0.92)
        add_window(objs, (sx, 2.0, 4.10), side, w=2.80, h=0.92)
    # Rooftop ventilation unit
    objs.append(make_box("RoofVent", (1.6, 1.3, 0.85), (3.2, 1.5, 5.75), mat="Slot_TrimGutter", bevel=0.02))

    export_building(objs, out_dir, "Env_Commercial_WorkshopHall")


# ===========================================================================
# 11. Env_Suburb_GarageRow — 11.2 x 6.2 x 3.2m (1F, 3er-Garagenhof, Schwingtore, Attika, Rinne)
# ===========================================================================
def build_11_suburb_garagerow(out_dir):
    clear_scene()
    objs = []
    w, d, h = 11.2, 6.2, 2.86
    hx, hy = w * 0.5, d * 0.5

    add_plinth_box(objs, "Plinth", w + 0.12, d + 0.12, 0.24, 0, 0, bevel=0.01)
    objs.append(make_box("GarageBody", (w, d, h), (0, 0, h * 0.5), mat="Slot_WallGround"))
    # Slight sloped flat roof + parapet fascia (up to 3.22m)
    objs.append(make_box("RoofDeck", (w + 0.36, d + 0.36, 0.24), (0, 0, h + 0.12), (0.025, 0, 0), mat="Slot_Roof"))
    objs.append(make_box("RoofAttika", (w + 0.44, d + 0.44, 0.22), (0, 0, h + 0.22), mat="Slot_TrimGutter", bevel=0.015))
    objs.append(make_cyl("RearGutter", 0.055, w + 0.44, 8, (0, hy + 0.24, h + 0.02), (0, math.pi * 0.5, 0), mat="Slot_TrimGutter"))
    objs.append(make_cyl("RearDownspout", 0.045, h, 8, (-hx - 0.06, hy + 0.08, h * 0.5), mat="Slot_TrimGutter"))

    # 3 distinct garage bays with recessed ribbed metal swing doors + divider piers
    for bx in (-3.45, 0.0, 3.45):
        objs.append(make_box(f"BayFrame_{bx}", (2.82, 0.16, 2.30), (bx, -hy - 0.02, 1.15), mat="Slot_WindowFrame"))
        objs.append(make_box(f"BayDoor_{bx}", (2.62, 0.10, 2.16), (bx, -hy - 0.04, 1.09), mat="Slot_Door"))
        for rx in (-0.95, -0.48, 0.0, 0.48, 0.95):
            objs.append(make_box(f"Rib_{bx}_{rx}", (0.04, 0.04, 2.08), (bx + rx, -hy - 0.09, 1.09), mat="Slot_TrimGutter"))
        objs.append(make_box(f"Handle_{bx}", (0.16, 0.06, 0.05), (bx, -hy - 0.11, 0.92), mat="Slot_TrimGutter"))
    # Small rear ventilation slits
    for bx in (-3.2, 0.0, 3.2):
        add_window(objs, (bx, hy, 2.15), "+Y", w=0.95, h=0.45, basement=True)

    export_building(objs, out_dir, "Env_Suburb_GarageRow")


# ===========================================================================
# 12. Env_Rural_BarnOrUtility — 9.6 x 7.4 x 6.8m (1.5F, Scheune / Technik-Nebengebäude, Satteldach)
# ===========================================================================
def build_12_rural_barn_utility(out_dir):
    clear_scene()
    objs = []
    w, d = 9.6, 7.4
    hx, hy = w * 0.5, d * 0.5
    plinth_h = 0.85
    wall_h = 3.25
    eaves_z = plinth_h + wall_h  # 4.10m; gable +2.70m -> 6.80m

    add_plinth_box(objs, "StonePlinth", w + 0.18, d + 0.18, plinth_h, 0, 0, bevel=0.02)
    objs.append(make_box("BarnBody", (w, d, wall_h), (0, 0, plinth_h + wall_h * 0.5), mat="Slot_WallGround"))
    add_gable_roof(objs, w, d, eaves_z, ridge_h=2.70, overhang=0.44, ridge_along_x=True,
                   gable_mat="Slot_WallUpper")

    # Large double barn/utility sliding gate on front (-Y) + sliding rail
    objs.append(make_box("BarnGateRail", (5.4, 0.14, 0.14), (-0.8, -hy - 0.10, 3.42), mat="Slot_TrimGutter"))
    objs.append(make_box("BarnGateL", (1.62, 0.12, 3.20), (-1.62, -hy - 0.07, 1.66), mat="Slot_Door", bevel=0.015))
    objs.append(make_box("BarnGateR", (1.62, 0.12, 3.20), (0.04, -hy - 0.07, 1.66), mat="Slot_Door", bevel=0.015))
    objs.append(make_box("BarnBrace", (3.20, 0.05, 0.14), (-0.79, -hy - 0.14, 1.66), mat="Slot_WindowFrame"))
    # Side personnel door & louvre vent windows
    add_entrance(objs, (3.1, -hy, 0.10), "-Y", w=1.08, h=2.16, steps=1, canopy=False)
    for sx in (-hx, hx):
        side = "-X" if sx < 0 else "+X"
        add_window(objs, (sx, 0.0, 2.55), side, w=1.40, h=1.05)
        add_window(objs, (sx, 0.0, eaves_z + 1.05), side, w=1.10, h=1.10)
    add_window(objs, (-2.2, hy, 2.45), "+Y", w=1.45, h=1.05)
    add_window(objs, (2.2, hy, 2.45), "+Y", w=1.45, h=1.05)

    export_building(objs, out_dir, "Env_Rural_BarnOrUtility")


def main():
    argv = sys.argv
    extra = argv[argv.index("--") + 1:] if "--" in argv else []
    only_filter = None
    out_dir = os.path.abspath("Assets/_Project/Art/Models/Environment/V3/Buildings")
    i = 0
    while i < len(extra):
        if extra[i] == "--only" and i + 1 < len(extra):
            only_filter = {s.strip() for s in extra[i + 1].split(",") if s.strip()}
            i += 2
        else:
            out_dir = extra[i]
            i += 1
    os.makedirs(out_dir, exist_ok=True)
    builders = [
        ("Env_Suburb_EFH_Gable50s", build_01_suburb_efh_gable50s),
        ("Env_Suburb_Bungalow_70s", build_02_suburb_bungalow_70s),
        ("Env_Suburb_SemiDetached_Hip", build_03_suburb_semidetached_hip),
        ("Env_Suburb_EFH_HalfHip_Bay", build_04_suburb_efh_halfhip_bay),
        ("Env_Suburb_MultiFamily_3F", build_05_suburb_multifamily_3f),
        ("Env_Suburb_Modern_ShedRoof", build_06_suburb_modern_shedroof),
        ("Env_Altstadt_Townhouse_Steep", build_07_altstadt_townhouse_steep),
        ("Env_Altstadt_HalfTimber", build_08_altstadt_halftimber),
        ("Env_Altstadt_CornerShop", build_09_altstadt_cornershop),
        ("Env_Commercial_WorkshopHall", build_10_commercial_workshophall),
        ("Env_Suburb_GarageRow", build_11_suburb_garagerow),
        ("Env_Rural_BarnOrUtility", build_12_rural_barn_utility),
    ]
    selected = [(n, fn) for (n, fn) in builders if only_filter is None or n in only_filter]
    print(f"[ZSE BLENDER v3] Building {len(selected)} Central European building(s) -> {out_dir}")
    for _, fn in selected:
        fn(out_dir)
    print(f"[ZSE BLENDER v3] {len(selected)} v3 building(s) exported cleanly!")


if __name__ == "__main__":
    main()
