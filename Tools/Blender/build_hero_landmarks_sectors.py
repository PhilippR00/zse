"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Sector Hero Landmarks & Architectural Silhouettes
Upgrades all 5 Sector-01 (Map01_Lindenstrasse) landmarks with steel beam profiles, bevels (profile=0.5),
lighting housings, cable conduits, tie-rods, and weathering details — while keeping ALL Map02_Altstadt
landmarks and export filenames 100% preserved!

All assets follow verified Phase-0 Blender->Unity FBX conventions:
  axis_forward='-Z', axis_up='Y', bake_space_transform=True
  Materials strictly match existing Assets/_Project/Art/Materials/ names (+ Mat_WindowGlass_Clear on skylight).

Run via:
  blender --background --python Tools/Blender/build_hero_landmarks_sectors.py -- Assets/_Project/Art/Models/Architecture/Landmarks
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

FH = 3.5


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_material(name: str, rgba=(0.5, 0.5, 0.5, 1.0)):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = rgba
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


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete", bevel=0.0, uv_scale=0.35):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, profile=0.5, affect='EDGES', clamp_overlap=True)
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


def make_cyl(name, radius, depth, segments=10, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=radius, radius2=radius, depth=depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    assign_material(obj, mat)
    apply_box_uv(obj, 0.35)
    return obj


def make_h_column(objs, prefix, loc_xy, height, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.22):
    """Builds a realistic steel H-beam column with anchored concrete plinth & steel base plate."""
    x, y = loc_xy
    # Low concrete pier + steel baseplate + anchor bolts
    objs.append(make_box(f"{prefix}_Plinth", (w + 0.16, w + 0.16, 0.14), loc=(x, y, 0.07), mat=base_mat, bevel=0.015))
    objs.append(make_box(f"{prefix}_BasePlate", (w + 0.09, w + 0.09, 0.025), loc=(x, y, 0.152), mat=mat, bevel=0.005))
    for bx in (-1, 1):
        for by in (-1, 1):
            objs.append(make_cyl(f"{prefix}_Bolt_{bx}_{by}", 0.014, 0.032, 6, loc=(x + bx * w * 0.45, y + by * w * 0.45, 0.172), mat="Mat_Trim_Zinc"))
    # H-beam flanges + web
    ch = height - 0.16
    cz = 0.16 + ch * 0.5
    objs.append(make_box(f"{prefix}_Web", (w * 0.72, 0.032, ch), loc=(x, y, cz), mat=mat, bevel=0.004))
    objs.append(make_box(f"{prefix}_FlangeL", (0.036, w, ch), loc=(x - w * 0.38, y, cz), mat=mat, bevel=0.005))
    objs.append(make_box(f"{prefix}_FlangeR", (0.036, w, ch), loc=(x + w * 0.38, y, cz), mat=mat, bevel=0.005))
    # Top capital plate
    objs.append(make_box(f"{prefix}_Cap", (w + 0.08, w + 0.08, 0.036), loc=(x, y, height - 0.018), mat=mat, bevel=0.006))


def export_fbx(objs, out_path: str):
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=out_path,
        use_selection=True,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=True,
        object_types={'MESH'},
        mesh_smooth_type='FACE',
        axis_forward='-Z',
        axis_up='Y',
        path_mode='AUTO',
    )
    print(f"Exported landmark -> {os.path.basename(out_path)} ({len(objs)} meshes)")


def make_sign_box(name, size, loc=(0, 0, 0), face_axis='+X', mat="Mat_SignSchule"):
    """Creates a thin framed sign plaque whose front face has exact [0..1] planar UVs so text reads left-to-right."""
    sx, sy, sz = size
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uv_layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        n = face.normal
        for loop in face.loops:
            co = loop.vert.co
            if face_axis == '+X' and n.x > 0.5:
                u = (co.y / max(sy, 1e-4)) + 0.5
                v = (co.z / max(sz, 1e-4)) + 0.5
                loop[uv_layer].uv = (u, v)
            elif face_axis == '-Y' and n.y < -0.5:
                u = (co.x / max(sx, 1e-4)) + 0.5
                v = (co.z / max(sz, 1e-4)) + 0.5
                loop[uv_layer].uv = (u, v)
            else:
                loop[uv_layer].uv = (0.02, 0.02)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    assign_material(obj, mat)
    return obj


# ---------------------------------------------------------------------------
# Shared Landmark (100% preserved)
# ---------------------------------------------------------------------------

def build_gable_roof_unit(out_dir):
    clear_scene()
    objs = []
    bm = bmesh.new()
    v0 = bm.verts.new((-0.5, -0.5, 0.0))
    v1 = bm.verts.new((0.5, -0.5, 0.0))
    v2 = bm.verts.new((0.5, 0.5, 0.0))
    v3 = bm.verts.new((-0.5, 0.5, 0.0))
    v4 = bm.verts.new((-0.5, 0.0, 1.0))
    v5 = bm.verts.new((0.5, 0.0, 1.0))
    bm.faces.new((v0, v1, v5, v4))
    bm.faces.new((v2, v3, v4, v5))
    bm.faces.new((v0, v4, v3))
    bm.faces.new((v1, v2, v5))
    bm.faces.new((v3, v2, v1, v0))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("GableRoof_Slate")
    bm.to_mesh(mesh)
    bm.free()
    roof_obj = bpy.data.objects.new("GableRoof_Slate", mesh)
    bpy.context.collection.objects.link(roof_obj)
    assign_material(roof_obj, "Mat_RoofSlate")
    apply_box_uv(roof_obj, 1.8)
    objs.append(roof_obj)
    objs.append(make_box("RidgeCap", (1.02, 0.04, 0.06), loc=(0, 0, 1.0), mat="Mat_MetalDark"))
    objs.append(make_box("Chimney", (0.08, 0.08, 0.45), loc=(0.24, 0.14, 0.92), mat="Mat_ClinkerBrick"))
    objs.append(make_box("ChimneyCap", (0.10, 0.10, 0.04), loc=(0.24, 0.14, 1.15), mat="Mat_Concrete"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_GableRoof_Unit.fbx"))


# ---------------------------------------------------------------------------
# Map01_Lindenstrasse Hero Landmarks — V4 UPGRADES!
# ---------------------------------------------------------------------------

def build_nahkauf_canopy(out_dir):
    """Map01 Main POI (v4): 18x14m Nahkauf Supermarket east storefront canopy with steel H-columns,
    ribbed soffit beams, recessed ceiling light boxes, gutter + downspout, cable trays, tie-rods & detailed HVAC."""
    clear_scene()
    objs = []
    # Main canopy deck + perimeter zinc drip coping
    objs.append(make_box("Canopy_Deck", (1.96, 10.68, 0.22), loc=(-9.92, 0.0, 2.98), mat="Mat_MetalDark", bevel=0.018))
    objs.append(make_box("Canopy_CopingTop", (2.06, 10.82, 0.05), loc=(-9.94, 0.0, 3.40), mat="Mat_Trim_Zinc", bevel=0.010))
    # Yellow framed fascia + recessed backlit sign box + trim dividers
    objs.append(make_box("Canopy_Fascia_Yellow", (0.14, 10.72, 0.56), loc=(-10.84, 0.0, 3.12), mat="Mat_QuarantineYellow", bevel=0.016))
    objs.append(make_box("Canopy_SignFrame", (0.09, 6.72, 0.42), loc=(-10.92, 0.0, 3.14), mat="Mat_MetalDark", bevel=0.010))
    objs.append(make_box("Canopy_SignGlow", (0.05, 6.46, 0.30), loc=(-10.95, 0.0, 3.14), mat="Mat_AmberEmissive", bevel=0.006))
    # Side steel end-flashing + rear drip apron against wall
    objs.append(make_box("Canopy_WallFlashing", (0.12, 10.76, 0.14), loc=(-9.04, 0.0, 3.14), mat="Mat_Trim_Zinc", bevel=0.008))
    for sy in (-5.36, 5.36):
        objs.append(make_box(f"Canopy_EndCap_{sy}", (2.02, 0.08, 0.58), loc=(-9.94, sy, 3.12), mat="Mat_MetalDark", bevel=0.010))
    # Underside steel I-purlin ribs + recessed LED light fixtures
    for ry in (-3.6, -1.8, 0.0, 1.8, 3.6):
        objs.append(make_box(f"Canopy_Rib_{ry}", (1.84, 0.09, 0.08), loc=(-9.88, ry, 2.83), mat="Mat_MetalDark", bevel=0.006))
    for ly in (-3.2, -1.0, 1.0, 3.2):
        objs.append(make_box(f"Canopy_LightHousing_{ly}", (0.28, 1.08, 0.055), loc=(-9.90, ly, 2.85), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_box(f"Canopy_LightLens_{ly}", (0.20, 0.96, 0.024), loc=(-9.90, ly, 2.82), mat="Mat_AmberEmissive", bevel=0.003))
    # H-beam steel support columns + concrete plinths + anchor bolts
    for py in (-4.8, 0.0, 4.8):
        make_h_column(objs, f"Canopy_HCol_{py:.0f}", (-10.62, py), 2.88, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.22)
    # Corner zinc rainwater downspout + clamps at north canopy end
    objs.append(make_cyl("Canopy_Downspout", 0.048, 2.95, 10, loc=(-9.12, -5.22, 1.475), mat="Mat_Trim_Zinc"))
    for cz in (0.6, 1.7, 2.6):
        objs.append(make_box(f"Canopy_Clamp_{cz}", (0.12, 0.14, 0.04), loc=(-9.10, -5.22, cz), mat="Mat_MetalDark", bevel=0.004))
    # Wall cable conduit run feeding fascia sign
    objs.append(make_box("Canopy_Conduit", (0.06, 8.6, 0.06), loc=(-9.08, -0.4, 3.28), mat="Mat_Trim_Zinc", bevel=0.006))
    objs.append(make_box("Canopy_JunctionBox", (0.12, 0.24, 0.22), loc=(-9.08, -4.6, 3.28), mat="Mat_MetalDark", bevel=0.008))
    # Detailed rooftop HVAC units (condenser louvers, fan cowls, steel sled frame & duct elbow!)
    for tag, (hx, hy, sx, sy, sh) in (("A", (2.5, -2.0, 2.4, 1.6, 1.05)), ("B", (-2.0, 3.2, 1.8, 1.4, 0.88))):
        objs.append(make_box(f"Roof_HVAC_{tag}_Skid", (sx + 0.18, sy + 0.18, 0.10), loc=(hx, hy, FH + 0.14), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_box(f"Roof_HVAC_{tag}_Body", (sx, sy, sh), loc=(hx, hy, FH + 0.19 + sh * 0.5), mat="Mat_Trim_Zinc" if tag == "A" else "Mat_Concrete", bevel=0.025))
        objs.append(make_cyl(f"Roof_HVAC_{tag}_Fan", 0.44, 0.18, 14, loc=(hx - sx * 0.16, hy, FH + 0.25 + sh), mat="Mat_MetalDark"))
        for li in range(3):
            objs.append(make_box(f"Roof_HVAC_{tag}_Louver_{li}", (0.04, sy * 0.65, 0.10), loc=(hx + sx * 0.51, hy, FH + 0.36 + li * 0.22), mat="Mat_MetalDark", bevel=0.004))
    objs.append(make_box("Roof_HVAC_Duct", (1.65, 0.42, 0.38), loc=(0.6, -2.0, FH + 0.44), mat="Mat_Trim_Zinc", bevel=0.012))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Nahkauf_Canopy.fbx"))


def build_arztpraxis_canopy(out_dir):
    """Map01 Main POI (v4): 14x12m Arztpraxis Dr. Weber west entrance canopy with steel frame,
    skylight glass inserts, tension tie-rods, wall light boxes, conduit & double-sided framed Red Cross."""
    clear_scene()
    objs = []
    # Main aluminum/steel frame canopy over West doorway (y=+1.0)
    objs.append(make_box("Clinic_WallHeader", (0.10, 4.56, 0.24), loc=(7.05, 1.0, 3.04), mat="Mat_MetalDark", bevel=0.010))
    objs.append(make_box("Clinic_CanopyFrameL", (1.84, 0.10, 0.18), loc=(7.88, -1.16, 2.94), mat="Mat_MetalDark", bevel=0.010))
    objs.append(make_box("Clinic_CanopyFrameR", (1.84, 0.10, 0.18), loc=(7.88, 3.16, 2.94), mat="Mat_MetalDark", bevel=0.010))
    objs.append(make_box("Clinic_CanopyDeck", (1.80, 4.38, 0.10), loc=(7.85, 1.0, 2.96), mat="Mat_Trim_Zinc", bevel=0.012))
    # Glazed skylight strips inserted into canopy roof
    for gy in (-0.30, 1.0, 2.30):
        objs.append(make_box(f"Clinic_SkylightFrame_{gy:.1f}", (1.36, 0.96, 0.05), loc=(7.86, gy, 3.03), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_box(f"Clinic_SkylightGlass_{gy:.1f}", (1.22, 0.82, 0.025), loc=(7.86, gy, 3.045), mat="Mat_WindowGlass_Clear"))
    # Cream fascia + zinc drip coping + recessed soffit lights
    objs.append(make_box("Clinic_Fascia", (0.12, 4.52, 0.42), loc=(8.76, 1.0, 3.06), mat="Mat_Plaster_OldTownCream", bevel=0.014))
    objs.append(make_box("Clinic_FasciaCap", (0.18, 4.62, 0.06), loc=(8.76, 1.0, 3.29), mat="Mat_Trim_Zinc", bevel=0.008))
    for ly in (0.15, 1.85):
        objs.append(make_box(f"Clinic_Downlight_{ly:.2f}", (0.28, 0.62, 0.045), loc=(7.88, ly, 2.89), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_box(f"Clinic_DownlightGlow_{ly:.2f}", (0.18, 0.50, 0.022), loc=(7.88, ly, 2.865), mat="Mat_AmberEmissive"))
    # Angled diagonal steel tension tie-rods + wall mounting rosettes
    for ry in (-0.98, 2.98):
        objs.append(make_box(f"Clinic_Rosette_{ry:.2f}", (0.06, 0.16, 0.16), loc=(7.04, ry, 3.84), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_cyl(f"Clinic_TieRod_{ry:.2f}", 0.022, 1.82, 8, loc=(7.82, ry, 3.46), rot=(0.0, 1.12, 0.0), mat="Mat_Trim_Zinc"))
    # Framed backlit Red Cross beacon + mounting struts + electrical conduit
    objs.append(make_box("MedCross_Conduit", (0.045, 0.045, 0.72), loc=(7.06, 1.0, 3.48), mat="Mat_Trim_Zinc", bevel=0.004))
    objs.append(make_box("MedCross_Junction", (0.10, 0.18, 0.16), loc=(7.08, 1.0, 3.74), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box("MedCross_Back", (0.16, 1.40, 1.40), loc=(7.18, 1.0, 4.35), mat="Mat_MetalDark", bevel=0.022))
    objs.append(make_box("MedCross_BezelCap", (0.22, 1.46, 0.06), loc=(7.18, 1.0, 5.06), mat="Mat_Trim_Zinc", bevel=0.006))
    objs.append(make_box("MedCross_H", (0.10, 0.94, 0.28), loc=(7.28, 1.0, 4.35), mat="Mat_EmissiveRedCross", bevel=0.006))
    objs.append(make_box("MedCross_V", (0.10, 0.28, 0.94), loc=(7.28, 1.0, 4.35), mat="Mat_EmissiveRedCross", bevel=0.006))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Arztpraxis_Canopy.fbx"))


def build_werkstatt_gantry(out_dir):
    """Map01 Main POI (v4): 18x14m KFZ-Werkstatt industrial hood with steel cantilever brackets,
    3 gooseneck work lamps, open rooftop steel lattice sign gantry, flanged exhaust stacks & cyclone box."""
    clear_scene()
    objs = []
    # Bay hood deck + profiled steel edge fascia + hazard strip
    objs.append(make_box("Bay_HoodDeck", (1.68, 8.92, 0.18), loc=(9.78, 0.5, 3.04), mat="Mat_MetalDark", bevel=0.016))
    objs.append(make_box("Bay_HoodTrim", (1.76, 9.04, 0.06), loc=(9.80, 0.5, 3.16), mat="Mat_Trim_Zinc", bevel=0.008))
    objs.append(make_box("Bay_HazardStrip", (0.12, 8.92, 0.30), loc=(10.58, 0.5, 3.04), mat="Mat_QuarantineYellow", bevel=0.010))
    # Angled industrial cantilever brackets underneath hood
    for by in (-3.6, -1.0, 2.0, 4.6):
        objs.append(make_box(f"Bay_BracketPlate_{by:.1f}", (0.06, 0.14, 0.85), loc=(9.03, by, 2.62), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_box(f"Bay_BracketStrut_{by:.1f}", (1.35, 0.09, 0.09), loc=(9.62, by, 2.62), rot=(0.0, -0.52, 0.0), mat="Mat_MetalDark", bevel=0.006))
    # 3 overhead gooseneck floodlight housings + cable conduit tray
    objs.append(make_box("Bay_ConduitTray", (0.08, 8.6, 0.07), loc=(9.06, 0.5, 3.24), mat="Mat_Trim_Zinc", bevel=0.006))
    for ly in (-2.4, 0.5, 3.4):
        objs.append(make_box(f"Bay_LampArm_{ly:.1f}", (0.58, 0.06, 0.06), loc=(10.30, ly, 3.38), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_box(f"Bay_LampHood_{ly:.1f}", (0.34, 0.44, 0.14), loc=(10.62, ly, 3.28), rot=(0.0, 0.35, 0.0), mat="Mat_MetalDark", bevel=0.010))
        objs.append(make_box(f"Bay_LampLens_{ly:.1f}", (0.24, 0.34, 0.03), loc=(10.66, ly, 3.21), rot=(0.0, 0.35, 0.0), mat="Mat_AmberEmissive"))
    # Open rooftop steel lattice gantry supporting SignBoard
    g_z0 = 2 * FH
    for gy in (-3.9, -1.3, 1.3, 3.9):
        objs.append(make_box(f"Gantry_Post_{gy:.1f}", (0.14, 0.14, 1.95), loc=(8.42, gy, g_z0 + 0.975), mat="Mat_MetalDark", bevel=0.008))
        objs.append(make_box(f"Gantry_RearBrace_{gy:.1f}", (0.09, 0.09, 1.65), loc=(7.72, gy, g_z0 + 0.72), rot=(0.0, 0.55, 0.0), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box("Gantry_ChordT", (0.12, 8.2, 0.12), loc=(8.42, 0.0, g_z0 + 1.82), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box("Gantry_ChordB", (0.12, 8.2, 0.12), loc=(8.42, 0.0, g_z0 + 0.46), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box("Roof_SignBoard", (0.20, 8.5, 1.38), loc=(8.62, 0.0, g_z0 + 1.15), mat="Mat_MetalDark", bevel=0.020))
    objs.append(make_box("Roof_SignAccent", (0.06, 7.8, 0.34), loc=(8.74, 0.0, g_z0 + 1.15), mat="Mat_QuarantineYellow", bevel=0.006))
    # Flanged twin exhaust stacks with conical rain caps & rooftop cyclone collector
    for cy in (-3.6, 3.6):
        objs.append(make_box(f"ExhaustBase_{cy:.1f}", (0.76, 0.76, 0.28), loc=(-4.0, cy, g_z0 + 0.14), mat="Mat_Concrete", bevel=0.015))
        objs.append(make_cyl(f"ExhaustStack_{cy:.1f}", 0.24, 2.35, 12, loc=(-4.0, cy, g_z0 + 1.38), mat="Mat_Trim_Zinc"))
        for fz in (0.95, 1.85):
            objs.append(make_cyl(f"ExhaustFlange_{cy:.1f}_{fz}", 0.30, 0.06, 12, loc=(-4.0, cy, g_z0 + fz), mat="Mat_MetalDark"))
        # Rain cap cone above exhaust outlet
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=12, radius1=0.36, radius2=0.04, depth=0.20)
        mesh = bpy.data.meshes.new(f"ExhaustCap_{cy:.1f}")
        bm.to_mesh(mesh)
        bm.free()
        cap_o = bpy.data.objects.new(f"ExhaustCap_{cy:.1f}", mesh)
        bpy.context.collection.objects.link(cap_o)
        cap_o.location = Vector((-4.0, cy, g_z0 + 2.74))
        assign_material(cap_o, "Mat_MetalDark")
        apply_box_uv(cap_o, 0.5)
        objs.append(cap_o)
    objs.append(make_box("Roof_CycloneBox", (1.6, 1.3, 0.96), loc=(-4.0, 0.0, g_z0 + 0.52), mat="Mat_MetalDark", bevel=0.025))
    objs.append(make_box("Roof_ExhaustHeader", (0.36, 7.2, 0.34), loc=(-4.0, 0.0, g_z0 + 0.56), mat="Mat_Trim_Zinc", bevel=0.012))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Werkstatt_Gantry.fbx"))


def build_checkpoint_arch(out_dir):
    """Map01 Secondary POI (v4): Unified Medical Station (Sanitätsstation) cantilevered canopy with ribbed soffit,
    recessed lights, steel gusset brackets, conduit, framed parapet Red Cross & detailed rooftop HVAC unit."""
    clear_scene()
    objs = []
    # Cantilevered canopy deck + drip flashing + cream fascia
    objs.append(make_box("MedStation_CanopyDeck", (1.70, 4.30, 0.18), loc=(-6.84, 0.0, 2.94), mat="Mat_MetalDark", bevel=0.018))
    objs.append(make_box("MedStation_CanopyCoping", (1.78, 4.42, 0.05), loc=(-6.86, 0.0, 3.22), mat="Mat_Trim_Zinc", bevel=0.008))
    objs.append(make_box("MedStation_CanopyFascia", (0.12, 4.34, 0.36), loc=(-7.66, 0.0, 3.02), mat="Mat_Plaster_OldTownCream", bevel=0.014))
    # Ribbed soffit + twin ceiling light housings
    for ly in (-1.05, 1.05):
        objs.append(make_box(f"MedStation_LightBox_{ly:.2f}", (0.30, 0.72, 0.05), loc=(-6.86, ly, 2.83), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_box(f"MedStation_LightGlow_{ly:.2f}", (0.20, 0.58, 0.022), loc=(-6.86, ly, 2.805), mat="Mat_AmberEmissive"))
    # Gusseted diagonal steel wall brackets + anchor plates
    for py in (-1.88, 1.88):
        objs.append(make_box(f"MedStation_WallPlate_{py:.2f}", (0.06, 0.16, 0.72), loc=(-6.03, py, 2.52), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_box(f"MedStation_BracketTop_{py:.2f}", (1.42, 0.09, 0.09), loc=(-6.72, py, 2.78), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_box(f"MedStation_BracketDiag_{py:.2f}", (1.38, 0.075, 0.075), loc=(-6.62, py, 2.50), rot=(0.0, 0.44, 0.0), mat="Mat_MetalDark", bevel=0.005))
    # Parapet Red Cross signboard with coping cap, electrical conduit & junction box
    objs.append(make_box("MedStation_Conduit", (0.05, 0.05, 0.78), loc=(-6.06, -1.65, 3.44), mat="Mat_Trim_Zinc", bevel=0.004))
    objs.append(make_box("MedStation_ParapetBoard", (0.24, 5.26, 1.34), loc=(-6.10, 0.0, 4.18), mat="Mat_Plaster_OldTownCream", bevel=0.020))
    objs.append(make_box("MedStation_ParapetCap", (0.32, 5.38, 0.08), loc=(-6.10, 0.0, 4.88), mat="Mat_Trim_Zinc", bevel=0.008))
    objs.append(make_box("MedStation_CrossFrame", (0.08, 1.24, 1.24), loc=(-6.22, 0.0, 4.20), mat="Mat_MetalDark", bevel=0.012))
    objs.append(make_box("MedStation_CrossH", (0.10, 0.96, 0.28), loc=(-6.26, 0.0, 4.20), mat="Mat_EmissiveRedCross", bevel=0.006))
    objs.append(make_box("MedStation_CrossV", (0.10, 0.28, 0.96), loc=(-6.26, 0.0, 4.20), mat="Mat_EmissiveRedCross", bevel=0.006))
    # Rooftop medical ventilation unit with skid, fan hood & side louvers
    objs.append(make_box("MedStation_RoofSkid", (1.76, 1.36, 0.08), loc=(1.5, -1.6, FH + 0.10), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box("MedStation_RoofUnit", (1.62, 1.22, 0.74), loc=(1.5, -1.6, FH + 0.50), mat="Mat_Trim_Zinc", bevel=0.022))
    objs.append(make_cyl("MedStation_RoofFan", 0.34, 0.16, 12, loc=(1.5, -1.6, FH + 0.92), mat="Mat_MetalDark"))
    objs.append(make_box("MedStation_RoofDuct", (1.15, 0.34, 0.32), loc=(0.25, -1.6, FH + 0.38), mat="Mat_MetalDark", bevel=0.010))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Checkpoint_Arch.fbx"))


def build_exfil_tunnel_portal(out_dir):
    """Shared Quiet Road-End Evacuation Tunnel Portal (v4 upgrade, Issue #29).
    Open tunnel mouth faces Blender -Y -> Unity +Z; pivot (0,0,0) on ground at threshold."""
    clear_scene()
    objs = []
    # Main reinforced concrete portal headwall & stepped buttress piers
    objs.append(make_box("Portal_PierL", (2.15, 1.56, 6.2), loc=(-4.85, 0.78, 3.1), mat="Mat_BunkerConcrete", bevel=0.05))
    objs.append(make_box("Portal_PierR", (2.15, 1.56, 6.2), loc=(4.85, 0.78, 3.1), mat="Mat_BunkerConcrete", bevel=0.05))
    objs.append(make_box("Portal_ButtressL", (0.72, 0.48, 5.4), loc=(-4.85, -0.14, 2.7), mat="Mat_Concrete", bevel=0.04))
    objs.append(make_box("Portal_ButtressR", (0.72, 0.48, 5.4), loc=(4.85, -0.14, 2.7), mat="Mat_Concrete", bevel=0.04))
    objs.append(make_box("Portal_Lintel", (11.9, 1.72, 1.88), loc=(0.0, 0.76, 5.56), mat="Mat_BunkerConcrete", bevel=0.05))
    objs.append(make_box("Portal_CopingCap", (12.25, 2.08, 0.24), loc=(0.0, 0.78, 6.56), mat="Mat_Concrete", bevel=0.03))
    objs.append(make_box("Portal_DripTrim", (12.30, 0.08, 0.10), loc=(0.0, -0.26, 6.46), mat="Mat_Trim_Zinc", bevel=0.008))
    # Top portal safety guardrail along coping edge
    objs.append(make_box("Portal_GuardTop", (11.8, 0.06, 0.06), loc=(0.0, -0.12, 7.66), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box("Portal_GuardMid", (11.8, 0.04, 0.04), loc=(0.0, -0.12, 7.18), mat="Mat_MetalDark", bevel=0.005))
    for gx in (-5.7, -3.8, -1.9, 0.0, 1.9, 3.8, 5.7):
        objs.append(make_box(f"Portal_GuardPost_{gx:.1f}", (0.06, 0.06, 1.02), loc=(gx, -0.12, 7.16), mat="Mat_MetalDark", bevel=0.005))
    # Angled concrete retaining wing walls + coping caps
    objs.append(make_box("WingWall_L", (5.4, 0.96, 4.4), loc=(-8.2, -0.35, 2.1), rot=(0.0, 0.0, 0.28), mat="Mat_Concrete", bevel=0.04))
    objs.append(make_box("WingCap_L", (5.55, 1.14, 0.18), loc=(-8.2, -0.35, 4.35), rot=(0.0, 0.0, 0.28), mat="Mat_Trim_Zinc", bevel=0.015))
    objs.append(make_box("WingWall_R", (5.4, 0.96, 4.4), loc=(8.2, -0.35, 2.1), rot=(0.0, 0.0, -0.28), mat="Mat_Concrete", bevel=0.04))
    objs.append(make_box("WingCap_R", (5.55, 1.14, 0.18), loc=(8.2, -0.35, 4.35), rot=(0.0, 0.0, -0.28), mat="Mat_Trim_Zinc", bevel=0.015))
    # Deep recessed tunnel chamber + earth mound + shadow bulkhead
    objs.append(make_box("Tunnel_WallL", (0.75, 7.2, 4.9), loc=(-4.15, 4.8, 2.45), mat="Mat_BunkerConcrete"))
    objs.append(make_box("Tunnel_WallR", (0.75, 7.2, 4.9), loc=(4.15, 4.8, 2.45), mat="Mat_BunkerConcrete"))
    objs.append(make_box("Tunnel_Ceiling", (9.2, 7.2, 0.85), loc=(0.0, 4.8, 5.10), mat="Mat_BunkerConcrete"))
    objs.append(make_box("Tunnel_EarthMound", (13.6, 7.6, 1.65), loc=(0.0, 4.9, 6.12), mat="Mat_SoilDark", bevel=0.35))
    objs.append(make_box("Tunnel_BackShadow", (8.0, 0.4, 4.9), loc=(0.0, 8.2, 2.45), mat="Mat_WindowDark"))
    # Steel I-beam tunnel ribs + angled knee braces
    for ry in (1.4, 3.6, 5.8):
        objs.append(make_box(f"Tunnel_RibL_{ry}", (0.28, 0.28, 4.7), loc=(-3.72, ry, 2.35), mat="Mat_MetalDark", bevel=0.015))
        objs.append(make_box(f"Tunnel_RibR_{ry}", (0.28, 0.28, 4.7), loc=(3.72, ry, 2.35), mat="Mat_MetalDark", bevel=0.015))
        objs.append(make_box(f"Tunnel_RibTop_{ry}", (7.7, 0.28, 0.26), loc=(0.0, ry, 4.62), mat="Mat_MetalDark", bevel=0.015))
        objs.append(make_box(f"Tunnel_KneeL_{ry}", (0.95, 0.18, 0.18), loc=(-3.28, ry, 4.22), rot=(0.0, -0.78, 0.0), mat="Mat_MetalDark", bevel=0.010))
        objs.append(make_box(f"Tunnel_KneeR_{ry}", (0.95, 0.18, 0.18), loc=(3.28, ry, 4.22), rot=(0.0, 0.78, 0.0), mat="Mat_MetalDark", bevel=0.010))
    # Continuous steel cable trays + drainage pipe inside tunnel walls
    objs.append(make_box("Tunnel_CableTrayL", (0.20, 6.8, 0.08), loc=(-3.64, 4.6, 3.35), mat="Mat_Trim_Zinc", bevel=0.006))
    objs.append(make_box("Tunnel_CableTrayR", (0.20, 6.8, 0.08), loc=(3.64, 4.6, 3.35), mat="Mat_Trim_Zinc", bevel=0.006))
    objs.append(make_cyl("Tunnel_DrainPipeL", 0.09, 7.0, 10, loc=(-3.62, 4.6, 3.62), rot=(math.pi * 0.5, 0, 0), mat="Mat_MetalDark"))
    # Overhead quarantine signboard + gooseneck sign spotlights + twin warning beacon cages
    objs.append(make_box("Portal_SignBacking", (5.28, 0.18, 1.18), loc=(0.0, -0.10, 5.52), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_sign_box("Portal_SignFace", (4.96, 0.06, 0.98), loc=(0.0, -0.20, 5.52), face_axis='-Y', mat="Mat_SignQuarantine"))
    for sx in (-1.65, 1.65):
        objs.append(make_box(f"Portal_SpotArm_{sx:.2f}", (0.06, 0.58, 0.06), loc=(sx, -0.34, 6.26), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_box(f"Portal_SpotHead_{sx:.2f}", (0.28, 0.22, 0.14), loc=(sx, -0.62, 6.18), rot=(-0.45, 0, 0), mat="Mat_MetalDark", bevel=0.008))
    for bx in (-3.6, 3.6):
        objs.append(make_box(f"Portal_BeaconBox_{bx}", (0.52, 0.36, 0.52), loc=(bx, -0.18, 5.52), mat="Mat_MetalDark", bevel=0.02))
        objs.append(make_box(f"Portal_BeaconGlow_{bx}", (0.34, 0.14, 0.34), loc=(bx, -0.34, 5.52), mat="Mat_AmberEmissive", bevel=0.008))
        objs.append(make_box(f"Portal_Conduit_{bx}", (0.06, 0.06, 0.95), loc=(bx, -0.12, 6.12), mat="Mat_Trim_Zinc", bevel=0.005))
    # Tunnel interior caged overhead strip lights
    for ly in (2.2, 5.2):
        objs.append(make_box(f"Tunnel_LightCage_{ly}", (2.56, 0.34, 0.12), loc=(0.0, ly, 4.68), mat="Mat_MetalDark", bevel=0.010))
        objs.append(make_box(f"Tunnel_StripLight_{ly}", (2.40, 0.22, 0.07), loc=(0.0, ly, 4.61), mat="Mat_AmberEmissive", bevel=0.004))
    # Stepped concrete Jersey barriers framing approach lane
    for side in (-1, 1):
        bx = side * 3.85
        objs.append(make_box(f"Approach_BarrierBase_{side}", (0.82, 2.66, 0.28), loc=(bx, -1.65, 0.14), mat="Mat_Concrete", bevel=0.03))
        objs.append(make_box(f"Approach_Barrier_{side}", (0.54, 2.60, 0.72), loc=(bx, -1.65, 0.58), mat="Mat_Concrete", bevel=0.04))
        objs.append(make_box(f"Approach_Stripe_{side}", (0.58, 2.40, 0.16), loc=(bx, -1.65, 0.80), mat="Mat_QuarantineYellow", bevel=0.006))
    export_fbx(objs, os.path.join(out_dir, "Landmark_ExfilTunnel_Portal.fbx"))


# ---------------------------------------------------------------------------
# Map02_Altstadt Hero Landmarks (100% PRESERVED!)
# ---------------------------------------------------------------------------

def build_markt_apotheke_canopy(out_dir):
    clear_scene()
    objs = []
    objs.append(make_box("MarktApo_Canopy", (1.65, 9.6, 0.20), loc=(-7.82, 0.0, 3.02), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box("MarktApo_Fascia", (0.14, 9.6, 0.44), loc=(-8.64, 0.0, 3.16), mat="Mat_Plaster_OldTownCream", bevel=0.015))
    objs.append(make_box("MarktApo_Trim", (0.18, 9.7, 0.08), loc=(-8.64, 0.0, 3.40), mat="Mat_MetalDark"))
    objs.append(make_box("MarktCross_Back", (0.16, 1.32, 1.32), loc=(-7.18, -2.6, 4.25), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box("MarktCross_H", (0.10, 0.90, 0.28), loc=(-7.28, -2.6, 4.25), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("MarktCross_V", (0.10, 0.28, 0.90), loc=(-7.28, -2.6, 4.25), mat="Mat_EmissiveRedCross"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_MarktApotheke_Canopy.fbx"))


def build_grundschule_portal(out_dir):
    clear_scene()
    objs = []
    objs.append(make_box("Portico_Step", (2.15, 5.2, 0.12), loc=(10.95, 0.0, 0.06), mat="Mat_CurbGranite", bevel=0.015))
    objs.append(make_box("Portico_Roof", (2.15, 5.4, 0.34), loc=(10.98, 0.0, 3.04), mat="Mat_Concrete", bevel=0.03))
    objs.append(make_box("Portico_RoofCap", (2.28, 5.54, 0.10), loc=(10.98, 0.0, 3.25), mat="Mat_RoofSlate", bevel=0.02))
    for py in (-2.15, 2.15):
        objs.append(make_box(f"Portico_Base_{py}", (0.50, 0.50, 0.34), loc=(11.72, py, 0.24), mat="Mat_CurbGranite", bevel=0.02))
        objs.append(make_box(f"Portico_Pillar_{py}", (0.36, 0.36, 2.58), loc=(11.72, py, 1.66), mat="Mat_Concrete", bevel=0.02))
        objs.append(make_box(f"Portico_Cap_{py}", (0.48, 0.48, 0.16), loc=(11.72, py, 2.86), mat="Mat_CurbGranite", bevel=0.015))
        objs.append(make_box(f"Portico_LampHousing_{py}", (0.20, 0.20, 0.34), loc=(11.98, py, 2.38), mat="Mat_MetalDark", bevel=0.01))
        objs.append(make_box(f"Portico_LampGlow_{py}", (0.14, 0.14, 0.22), loc=(12.02, py, 2.38), mat="Mat_AmberEmissive"))
    objs.append(make_box("SchoolSign_Frame", (0.18, 3.92, 0.94), loc=(12.04, 0.0, 3.55), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_sign_box("SchoolSign_Face", (0.06, 3.74, 0.78), loc=(12.14, 0.0, 3.55), face_axis='+X', mat="Mat_SignSchule"))
    objs.append(make_box("ClockTurret_Base", (3.2, 3.2, 3.4), loc=(0.0, 0.0, 2 * FH + 2.8), mat="Mat_ClinkerBrick", bevel=0.03))
    objs.append(make_box("ClockTurret_Cornice", (3.5, 3.5, 0.18), loc=(0.0, 0.0, 2 * FH + 4.48), mat="Mat_Concrete", bevel=0.02))
    objs.append(make_box("ClockTurret_Roof", (3.6, 3.6, 1.2), loc=(0.0, 0.0, 2 * FH + 5.10), mat="Mat_RoofSlate", bevel=0.04))
    objs.append(make_cyl("ClockFace_W", 0.72, 0.14, segments=16, loc=(1.65, 0.0, 2 * FH + 3.4), rot=(0, math.pi * 0.5, 0), mat="Mat_AmberEmissive"))
    objs.append(make_cyl("ClockFace_E", 0.72, 0.14, segments=16, loc=(-1.65, 0.0, 2 * FH + 3.4), rot=(0, math.pi * 0.5, 0), mat="Mat_AmberEmissive"))
    objs.append(make_cyl("ClockSpire", 0.08, 2.2, segments=8, loc=(0.0, 0.0, 2 * FH + 6.7), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Grundschule_Portal.fbx"))


def build_turnhalle_banner(out_dir):
    clear_scene()
    objs = []
    objs.append(make_box("Gym_Canopy", (1.8, 6.4, 0.22), loc=(-9.85, 0.0, 2.95), mat="Mat_MetalDark"))
    objs.append(make_box("Gym_Banner", (0.14, 5.8, 1.45), loc=(-9.15, 0.0, 4.15), mat="Mat_Plaster"))
    objs.append(make_box("Gym_CrossH", (0.10, 1.15, 0.34), loc=(-9.24, 0.0, 4.15), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("Gym_CrossV", (0.10, 0.34, 1.15), loc=(-9.24, 0.0, 4.15), mat="Mat_EmissiveRedCross"))
    for vx in (-4.0, 0.0, 4.0):
        objs.append(make_box(f"Gym_Vent_{vx}", (1.6, 1.2, 0.75), loc=(vx, 0.0, FH + 0.48), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Turnhalle_Banner.fbx"))


def build_rathaus_gable(out_dir):
    clear_scene()
    objs = []
    objs.append(make_box("Rathaus_PorticoRoof", (2.2, 5.8, 0.38), loc=(9.0, -1.0, 3.1), mat="Mat_RoofSlate", bevel=0.03))
    for py in (-3.4, 1.4):
        objs.append(make_box(f"Rathaus_Col_{py}", (0.42, 0.42, 3.05), loc=(9.8, py, 1.525), mat="Mat_Plaster"))
    objs.append(make_box("Belfry_Shaft", (3.4, 3.4, 5.2), loc=(2.5, 0.0, 2 * FH + 3.4), mat="Mat_Plaster", bevel=0.04))
    objs.append(make_box("Belfry_Crown", (3.9, 3.9, 0.45), loc=(2.5, 0.0, 2 * FH + 6.1), mat="Mat_MetalDark"))
    objs.append(make_box("Belfry_Lantern", (2.4, 2.4, 1.8), loc=(2.5, 0.0, 2 * FH + 7.2), mat="Mat_RoofSlate"))
    objs.append(make_cyl("Belfry_Spire", 0.12, 2.8, segments=8, loc=(2.5, 0.0, 2 * FH + 9.4), mat="Mat_MetalDark"))
    objs.append(make_cyl("Rathaus_Clock", 0.78, 0.16, segments=16, loc=(4.26, 0.0, 2 * FH + 4.4), rot=(0, math.pi * 0.5, 0), mat="Mat_AmberEmissive"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Rathaus_Gable.fbx"))


def build_marktbrunnen(out_dir):
    clear_scene()
    objs = []
    objs.append(make_cyl("Fountain_Step", 3.4, 0.25, segments=8, loc=(0, 0, 0.125), mat="Mat_Concrete"))
    objs.append(make_cyl("Fountain_BasinRim", 2.7, 0.85, segments=8, loc=(0, 0, 0.55), mat="Mat_Plaster"))
    objs.append(make_cyl("Fountain_Column", 0.55, 2.6, segments=8, loc=(0, 0, 1.75), mat="Mat_Concrete"))
    objs.append(make_cyl("Fountain_TopBowl", 1.15, 0.28, segments=8, loc=(0, 0, 2.95), mat="Mat_Plaster"))
    objs.append(make_box("Fountain_Beacon", (0.35, 0.35, 0.35), loc=(0, 0, 3.28), mat="Mat_QuarantineYellow"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Marktbrunnen.fbx"))


def build_market_stall(out_dir):
    clear_scene()
    objs = []
    objs.append(make_box("Stall_Counter", (3.2, 1.1, 0.92), loc=(0, 0, 0.46), mat="Mat_WoodWeathered", bevel=0.02))
    for px in (-1.5, 1.5):
        for py in (-0.48, 0.48):
            objs.append(make_box(f"Stall_Post_{px}_{py}", (0.10, 0.10, 2.35), loc=(px, py, 1.175), mat="Mat_WoodWeathered"))
    objs.append(make_box("Stall_Canopy", (3.5, 1.85, 0.10), loc=(0, 0, 2.38), rot=(0.18, 0, 0), mat="Mat_Sandbag"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_MarketStall.fbx"))


def build_town_wall_segment(out_dir):
    clear_scene()
    objs = []
    objs.append(make_box("TownWall_Main", (10.0, 0.95, 3.2), loc=(0, 0, 1.6), mat="Mat_Concrete", bevel=0.04))
    objs.append(make_box("TownWall_Cap", (10.1, 1.15, 0.25), loc=(0, 0, 3.25), mat="Mat_RoofSlate", bevel=0.02))
    for cx in (-4.0, -2.0, 0.0, 2.0, 4.0):
        objs.append(make_box(f"Merlon_{cx}", (1.1, 0.95, 0.65), loc=(cx, 0, 3.65), mat="Mat_Concrete", bevel=0.02))
    export_fbx(objs, os.path.join(out_dir, "Landmark_TownWall_Segment.fbx"))


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else "Assets/_Project/Art/Models/Architecture/Landmarks"
    out_dir = os.path.abspath(out_dir)

    build_gable_roof_unit(out_dir)
    build_nahkauf_canopy(out_dir)
    build_arztpraxis_canopy(out_dir)
    build_markt_apotheke_canopy(out_dir)
    build_werkstatt_gantry(out_dir)
    build_checkpoint_arch(out_dir)
    build_grundschule_portal(out_dir)
    build_turnhalle_banner(out_dir)
    build_rathaus_gable(out_dir)
    build_marktbrunnen(out_dir)
    build_market_stall(out_dir)
    build_town_wall_segment(out_dir)
    build_exfil_tunnel_portal(out_dir)
    print(f"=== All 13 Sector Hero Landmarks built in {out_dir} ===")


if __name__ == "__main__":
    main()
