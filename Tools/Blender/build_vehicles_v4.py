"""
ZSE Map-Generation Pipeline v4 — Blender 5.0 European Vehicles v4 Generator (Weapon-v2 Quality)
================================================================================================
Replaces build_vehicles_v3.py completely. Builds 10 sculpted European vehicle FBXs (7 Map02-
compatible filenames + 3 new v4 storytelling/wreck vehicles), bakes 4 compact 2K Cycles PBR
texture sets via env_v4_baker.py (export-free, pure bpy + numpy), and renders the Gate-2
Cycles Look-Dev showcase sheet (Temp/lookdev_v4_vehicles.png).

Vehicles exported to Assets/_Project/Art/Models/Environment/V3/Vehicles/:
  1. Prop_Veh_Hatchback_V3.fbx          (~1.80 x 4.15 x 1.48m — Golf / Corsa class)
  2. Prop_Veh_Hatchback_V3_Ajar.fbx     (Open driver door w/ inner card + half-open tailgate & trunk!)
  3. Prop_Veh_Sedan_V3.fbx              (~1.84 x 4.65 x 1.46m — German 3-box midsize limousine)
  4. Prop_Veh_Kombi_V3.fbx              (~1.84 x 4.78 x 1.50m — Estate with roof rails & rear wiper)
  5. Prop_Veh_SUV_V3.fbx                (~1.94 x 4.55 x 1.74m — Compact EU SUV w/ arch flares & rails)
  6. Prop_Veh_DeliveryVan_V3.fbx        (~2.04 x 5.28 x 2.40m — Sprinter / Transporter panel van)
  7. Prop_Veh_AmbulanceRTW_V3.fbx       (~2.14 x 5.50 x 2.68m — German RTW w/ Kofferaufbau & blue bar)
  8. Prop_Veh_PoliceTransporter_V4.fbx  (NEW: German Polizei/Quarantäne van w/ bullbar & blue bar)
  9. Prop_Veh_DeliveryVan_Open_V4.fbx   (NEW: Wide-open rear barn doors & visible cargo bay floor!)
 10. Prop_Veh_WreckedCar_V4.fbx         (NEW: Crumpled wreck w/ buckled hood & missing FL wheel!)

Cycles 2K PBR Textures (Assets/_Project/Art/Textures/V4/Vehicles/):
  - T_Veh_V4_BodyWear_{Albedo,Normal,MaskMap}.png
  - T_Veh_V4_Details_{Albedo,Normal,MaskMap}.png
  - T_Veh_V4_RTW_{Albedo,Normal,MaskMap}.png
  - T_Veh_V4_Police_{Albedo,Normal,MaskMap}.png

Coordinate & Slot Contract (Map02 & MapRealismAudit-compatible):
  - Pivot: exact (0, 0, 0) at lowest contact point (min Z == 0.0).
  - Front: Blender -Y -> Unity +Z (axis_forward='-Z', axis_up='Y', bake_space_transform=True).
  - Materials: Slot_CarPaint (or Mat_CarBodyWhite/Mat_CarBodyRescueRed on RTW,
               Mat_CarBodySilver/Mat_CarBodyPoliceBlue on Police),
               Mat_VehicleGlass_Dark (NEVER Mat_WindowDark!),
               Mat_Veh_V4_Trim (T_Veh_V4_Details 2K PBR atlas),
               Mat_StreetSigns_DE_Atlas (EU-D license plates).

Run via:
  "C:\\Program Files\\Blender Foundation\\Blender 5.0\\blender.exe" --background --python Tools/Blender/build_vehicles_v4.py -- --all --bake --lookdev
"""

import argparse
import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler, Matrix

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import env_v4_baker as baker

DEFAULT_VEH_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "V3", "Vehicles")
DEFAULT_TEX_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "V4", "Vehicles")
DEFAULT_LOOKDEV = os.path.join(REPO_ROOT, "Temp", "lookdev_v4_vehicles.png")
SIGN_ATLAS_PATH = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "T_StreetSigns_DE_Atlas_Albedo.png")

# ---------------------------------------------------------------------------
# Shared 4x4 UV Atlas Layout for T_Veh_V4_Details (col, row) where row 0 is bottom
# ---------------------------------------------------------------------------
DETAIL_TILES = {
    "tire_tread":      (0, 3),
    "tire_sidewall":   (1, 3),
    "alloy_rim":       (2, 3),
    "brake_disc":      (3, 3),
    "bumper_plastic":  (0, 2),
    "grille_slats":    (1, 2),
    "headlight_optic": (2, 2),
    "taillight_optic": (3, 2),
    "dark_metal":      (0, 1),
    "underbody_rust":  (1, 1),
    "chrome_exhaust":  (2, 1),
    "cargo_floor":     (3, 1),
    "interior_fabric": (0, 0),
    "interior_dash":   (1, 0),
    "beacon_blue":     (2, 0),
    "beacon_amber":    (3, 0),  # Left half amber, right half crimson reflector
}

# Sub-rects on 2K RTW / Police liveries (u0, v0, u1, v1)
LIVERY_ZONES = {
    "base":    (0.015, 0.015, 0.485, 0.485),
    "stripe":  (0.515, 0.015, 0.985, 0.485),
    "panel":   (0.015, 0.515, 0.485, 0.985),
    "emblem":  (0.515, 0.515, 0.985, 0.985),
}

# EU-D license plate inside T_StreetSigns_DE_Atlas_Albedo.png
PLATE_UV = (0.506, 0.130, 0.992, 0.244)


def tile_uv_rect(tile_name, pad=0.012, sub_u=(0.0, 1.0), sub_v=(0.0, 1.0)):
    col, row = DETAIL_TILES[tile_name]
    u_base = col * 0.25
    v_base = row * 0.25
    su0, su1 = sub_u
    sv0, sv1 = sub_v
    u0 = u_base + 0.25 * (su0 + pad)
    u1 = u_base + 0.25 * (su1 - pad)
    v0 = v_base + 0.25 * (sv0 + pad)
    v1 = v_base + 0.25 * (sv1 - pad)
    return u0, v0, u1, v1


# ---------------------------------------------------------------------------
# Procedural Material Builders (for Cycles 2K Atlas Baking ONLY)
# ---------------------------------------------------------------------------

def _make_proc_mat(name, base_col, rough=0.5, metal=0.0, noise_scale=18.0,
                   col2=None, rough_var=0.14, bump_strength=0.12, bump_scale=42.0,
                   coat=0.0, coat_rough=0.14, emit_col=None, emit_str=0.0):
    m = bpy.data.materials.new(name=name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    ns = nt.nodes.new("ShaderNodeTexNoise")
    ns.inputs["Scale"].default_value = noise_scale
    ns.inputs["Detail"].default_value = 7.0
    ns.inputs["Roughness"].default_value = 0.62
    nt.links.new(tc.outputs["Object"], ns.inputs["Vector"])

    if col2 is not None:
        rmp = nt.nodes.new("ShaderNodeValToRGB")
        rmp.color_ramp.elements[0].position = 0.28
        rmp.color_ramp.elements[0].color = (*base_col, 1.0)
        rmp.color_ramp.elements[1].position = 0.74
        rmp.color_ramp.elements[1].color = (*col2, 1.0)
        nt.links.new(ns.outputs["Fac"], rmp.inputs["Fac"])
        nt.links.new(rmp.outputs["Color"], bsdf.inputs["Base Color"])
    else:
        bsdf.inputs["Base Color"].default_value = (*base_col, 1.0)

    bsdf.inputs["Metallic"].default_value = metal

    mr = nt.nodes.new("ShaderNodeMapRange")
    mr.inputs["To Min"].default_value = max(0.04, rough - rough_var)
    mr.inputs["To Max"].default_value = min(0.98, rough + rough_var)
    nt.links.new(ns.outputs["Fac"], mr.inputs["Value"])
    nt.links.new(mr.outputs["Result"], bsdf.inputs["Roughness"])

    if coat > 0.0 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = coat_rough

    if bump_strength > 0.0:
        bns = nt.nodes.new("ShaderNodeTexNoise")
        bns.inputs["Scale"].default_value = bump_scale
        bns.inputs["Detail"].default_value = 6.0
        nt.links.new(tc.outputs["Object"], bns.inputs["Vector"])
        bmp = nt.nodes.new("ShaderNodeBump")
        bmp.inputs["Strength"].default_value = bump_strength
        bmp.inputs["Distance"].default_value = 0.008
        nt.links.new(bns.outputs["Fac"], bmp.inputs["Height"])
        nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])

    if emit_col is not None and emit_str > 0.0 and "Emission Color" in bsdf.inputs:
        bsdf.inputs["Emission Color"].default_value = (*emit_col, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emit_str
    return m


def _make_uv_gradient_mat(name, builder_fn):
    """Creates a clean procedural shader driven by Object coordinates in [0..2, 0..2]."""
    m = bpy.data.materials.new(name=name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    builder_fn(nt, bsdf)
    return m


def _make_bake_plane(name="BakeQuad", size=2.0):
    bm = bmesh.new()
    v0 = bm.verts.new((0.0, 0.0, 0.0))
    v1 = bm.verts.new((size, 0.0, 0.0))
    v2 = bm.verts.new((size, size, 0.0))
    v3 = bm.verts.new((0.0, size, 0.0))
    f = bm.faces.new((v0, v1, v2, v3))
    uv = bm.loops.layers.uv.verify()
    uvs = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
    for loop, uv_co in zip(f.loops, uvs):
        loop[uv].uv = uv_co
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def _add_relief_box(objs, cx, cy, cz, sx, sy, sz, mat, bevel=0.002, segs=1, rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector((sx, sy, sz)), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segs,
                        profile=0.5, affect="EDGES", clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("_RelBox")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("_RelBox", mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector((cx, cy, cz))
    obj.rotation_euler = Euler(rot, "XYZ")
    obj.data.materials.append(mat)
    objs.append(obj)
    return obj


def _add_relief_cyl(objs, cx, cy, cz, r1, r2, depth, mat, segs=24, rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("_RelCyl")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("_RelCyl", mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector((cx, cy, cz))
    obj.rotation_euler = Euler(rot, "XYZ")
    obj.data.materials.append(mat)
    for p in obj.data.polygons:
        p.use_smooth = True
    objs.append(obj)
    return obj


def _tile_center(col, row):
    return (col * 0.5 + 0.25, row * 0.5 + 0.25)


# ---------------------------------------------------------------------------
# 2K Cycles Relief Atlas Generators
# ---------------------------------------------------------------------------

def bake_details_atlas(tex_dir, size=2048, ao_samples=6):
    """Bakes T_Veh_V4_Details_{Albedo,Normal,MaskMap}.png from true 3D relief tile geometry."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    low = _make_bake_plane("DetailsLow", size=2.0)
    high = []

    m_rubber   = _make_proc_mat("M_Rubber", (0.048, 0.050, 0.054), rough=0.80, col2=(0.095, 0.090, 0.082), noise_scale=32.0, bump_strength=0.14, bump_scale=95.0)
    m_rubber_d = _make_proc_mat("M_RubberDust", (0.095, 0.082, 0.068), rough=0.92, col2=(0.145, 0.125, 0.100), noise_scale=44.0, bump_strength=0.18, bump_scale=110.0)
    m_alloy    = _make_proc_mat("M_Alloy", (0.64, 0.67, 0.71), rough=0.26, metal=0.92, col2=(0.48, 0.50, 0.53), noise_scale=52.0, bump_strength=0.05, bump_scale=160.0)
    m_disc     = _make_proc_mat("M_BrakeDisc", (0.44, 0.45, 0.47), rough=0.34, metal=0.90, col2=(0.28, 0.22, 0.17), noise_scale=40.0, bump_strength=0.09, bump_scale=140.0)
    m_rust_lip = _make_proc_mat("M_RustLip", (0.24, 0.10, 0.045), rough=0.86, metal=0.15, col2=(0.13, 0.065, 0.035), noise_scale=38.0, bump_strength=0.24, bump_scale=90.0)
    m_plastic  = _make_proc_mat("M_Plastic", (0.042, 0.044, 0.048), rough=0.72, col2=(0.075, 0.072, 0.068), noise_scale=30.0, bump_strength=0.22, bump_scale=220.0)
    m_grille_d = _make_proc_mat("M_GrilleBack", (0.025, 0.028, 0.032), rough=0.72, metal=0.35, col2=(0.05, 0.05, 0.055), noise_scale=28.0, bump_strength=0.10)
    m_chrome   = _make_proc_mat("M_Chrome", (0.82, 0.84, 0.87), rough=0.15, metal=0.97, col2=(0.66, 0.68, 0.72), noise_scale=36.0, bump_strength=0.03, bump_scale=120.0)
    m_refl_w   = _make_proc_mat("M_ReflW", (0.88, 0.90, 0.92), rough=0.12, metal=0.92, bump_strength=0.08, bump_scale=180.0, coat=0.7, coat_rough=0.08)
    m_amber    = _make_proc_mat("M_Amber", (0.86, 0.36, 0.025), rough=0.18, metal=0.18, col2=(0.98, 0.56, 0.06), noise_scale=26.0, bump_strength=0.16, bump_scale=140.0, coat=0.85, coat_rough=0.08)
    m_red      = _make_proc_mat("M_RedLens", (0.58, 0.022, 0.018), rough=0.16, metal=0.22, col2=(0.86, 0.06, 0.035), noise_scale=26.0, bump_strength=0.16, bump_scale=140.0, coat=0.85, coat_rough=0.08)
    m_clear    = _make_proc_mat("M_ClearLens", (0.76, 0.79, 0.82), rough=0.14, metal=0.45, bump_strength=0.14, bump_scale=160.0, coat=0.8, coat_rough=0.08)
    m_blue     = _make_proc_mat("M_BlueLens", (0.018, 0.14, 0.84), rough=0.14, metal=0.28, col2=(0.06, 0.34, 0.98), noise_scale=22.0, bump_strength=0.18, bump_scale=150.0, coat=0.9, coat_rough=0.06)
    m_dark_m   = _make_proc_mat("M_DarkMetal", (0.11, 0.115, 0.125), rough=0.44, metal=0.82, col2=(0.065, 0.068, 0.075), noise_scale=34.0, bump_strength=0.09, bump_scale=100.0)
    m_under    = _make_proc_mat("M_Under", (0.085, 0.068, 0.055), rough=0.84, metal=0.45, col2=(0.19, 0.095, 0.048), noise_scale=24.0, bump_strength=0.26, bump_scale=75.0)
    m_plywood  = _make_proc_mat("M_Plywood", (0.14, 0.095, 0.068), rough=0.72, col2=(0.095, 0.065, 0.048), noise_scale=32.0, bump_strength=0.18, bump_scale=160.0)
    m_fabric   = _make_proc_mat("M_SeatFab", (0.09, 0.10, 0.115), rough=0.90, col2=(0.055, 0.062, 0.072), noise_scale=95.0, bump_strength=0.22, bump_scale=260.0)
    m_dash     = _make_proc_mat("M_Dash", (0.058, 0.060, 0.064), rough=0.66, col2=(0.085, 0.088, 0.092), noise_scale=55.0, bump_strength=0.16, bump_scale=240.0)

    # (0,3) Tire Tread — deep directional European winter/all-season blocks
    cx, cy = _tile_center(0, 3)
    _add_relief_box(high, cx, cy, -0.008, 0.50, 0.50, 0.016, m_rubber_d, bevel=0.0)
    for row_i in range(7):
        yy = cy - 0.215 + row_i * 0.071
        for col_i, x_off in enumerate((-0.175, -0.068, 0.068, 0.175)):
            ang = 0.28 if x_off < 0 else -0.28
            bw = 0.105 if abs(x_off) > 0.12 else 0.088
            _add_relief_box(high, cx + x_off, yy + (0.016 if abs(x_off) > 0.12 else 0.0), 0.012,
                            bw, 0.046, 0.022, m_rubber, bevel=0.004, rot=(0, 0, ang))
    # Central rain ribs
    for x_off in (-0.018, 0.018):
        _add_relief_box(high, cx + x_off, cy, 0.008, 0.016, 0.49, 0.014, m_rubber, bevel=0.002)

    # (1,3) Tire Sidewall — concentric molded ribs + dust film
    cx, cy = _tile_center(1, 3)
    _add_relief_box(high, cx, cy, -0.006, 0.50, 0.50, 0.012, m_rubber, bevel=0.0)
    for ri, rr in enumerate((0.225, 0.185, 0.145, 0.115)):
        _add_relief_cyl(high, cx, cy, 0.004 + ri * 0.002, rr, rr - 0.004, 0.008, m_rubber_d if ri == 1 else m_rubber, segs=36)
    for k in range(28):
        a = k * (2.0 * math.pi / 28.0)
        _add_relief_box(high, cx + math.cos(a) * 0.205, cy + math.sin(a) * 0.205, 0.008,
                        0.026, 0.008, 0.009, m_rubber, bevel=0.001, rot=(0, 0, a))

    # (2,3) Alloy Rim — radial brushed silver machining + subtle bolt recesses
    cx, cy = _tile_center(2, 3)
    _add_relief_box(high, cx, cy, 0.0, 0.50, 0.50, 0.010, m_alloy, bevel=0.0)
    for k in range(8):
        rr = 0.04 + k * 0.026
        _add_relief_cyl(high, cx, cy, 0.004, rr, rr - 0.003, 0.005, m_alloy if k % 2 == 0 else m_chrome, segs=32)

    # (3,3) Brake Disc — cross-drilled steel rotor + rusted outer lip
    cx, cy = _tile_center(3, 3)
    _add_relief_box(high, cx, cy, -0.004, 0.50, 0.50, 0.010, m_rust_lip, bevel=0.0)
    _add_relief_cyl(high, cx, cy, 0.006, 0.225, 0.225, 0.012, m_disc, segs=40)
    _add_relief_cyl(high, cx, cy, 0.010, 0.105, 0.105, 0.014, m_dark_m, segs=28)
    for k in range(12):
        a = k * (2.0 * math.pi / 12.0)
        for rr in (0.145, 0.185):
            _add_relief_cyl(high, cx + math.cos(a + rr) * rr, cy + math.sin(a + rr) * rr, 0.012,
                            0.009, 0.009, 0.006, m_grille_d, segs=10)

    # (0,2) Bumper Plastic — textured anthracite cladding + subtle vertical panel edge seams
    cx, cy = _tile_center(0, 2)
    _add_relief_box(high, cx, cy, 0.0, 0.50, 0.50, 0.012, m_plastic, bevel=0.0)
    for sy_off in (-0.18, 0.18):
        _add_relief_box(high, cx, cy + sy_off, 0.006, 0.49, 0.014, 0.008, m_rubber_d, bevel=0.002)

    # (1,2) Radiator Grille Slats — dark radiator backing + 6 crisp horizontal louvers + chrome top edge
    cx, cy = _tile_center(1, 2)
    _add_relief_box(high, cx, cy, -0.010, 0.50, 0.50, 0.016, m_grille_d, bevel=0.0)
    for xi in range(11):
        _add_relief_box(high, cx - 0.22 + xi * 0.044, cy, -0.001, 0.006, 0.48, 0.014, m_dark_m, bevel=0.001)
    for yi in range(7):
        yy = cy - 0.21 + yi * 0.070
        lm = m_chrome if yi in (5, 3) else m_plastic
        _add_relief_box(high, cx, yy, 0.014, 0.48, 0.024, 0.024, lm, bevel=0.004)

    # (2,2) Headlight Optic — dark bezel, dual chrome reflector bowls, projector ring, amber corner
    cx, cy = _tile_center(2, 2)
    _add_relief_box(high, cx, cy, -0.008, 0.50, 0.50, 0.016, m_dark_m, bevel=0.0)
    # Bezel rim
    _add_relief_box(high, cx, cy + 0.215, 0.016, 0.48, 0.032, 0.028, m_chrome, bevel=0.005)
    _add_relief_box(high, cx, cy - 0.215, 0.014, 0.48, 0.028, 0.022, m_chrome, bevel=0.004)
    # Main projector bowl (left-center)
    _add_relief_cyl(high, cx - 0.09, cy + 0.02, 0.004, 0.135, 0.105, 0.024, m_refl_w, segs=28)
    _add_relief_cyl(high, cx - 0.09, cy + 0.02, 0.016, 0.078, 0.068, 0.014, m_clear, segs=24)
    _add_relief_cyl(high, cx - 0.09, cy + 0.02, 0.020, 0.044, 0.040, 0.010, m_chrome, segs=20)
    _add_relief_cyl(high, cx - 0.09, cy + 0.02, 0.024, 0.022, 0.020, 0.008, m_grille_d, segs=16)
    # Secondary high-beam reflector (right-center)
    _add_relief_cyl(high, cx + 0.09, cy + 0.02, 0.004, 0.095, 0.072, 0.022, m_refl_w, segs=24)
    _add_relief_cyl(high, cx + 0.09, cy + 0.02, 0.014, 0.046, 0.040, 0.012, m_clear, segs=18)
    # Amber corner turn strip + DRL bar
    _add_relief_box(high, cx + 0.195, cy + 0.02, 0.012, 0.075, 0.34, 0.020, m_amber, bevel=0.004)
    _add_relief_box(high, cx - 0.04, cy - 0.155, 0.018, 0.38, 0.036, 0.014, m_clear, bevel=0.004)

    # (3,2) Taillight Optic — faceted crimson prism + clear reverse + amber turn bars
    cx, cy = _tile_center(3, 2)
    _add_relief_box(high, cx, cy, -0.006, 0.50, 0.50, 0.014, m_dark_m, bevel=0.0)
    _add_relief_box(high, cx, cy + 0.10, 0.012, 0.46, 0.24, 0.024, m_red, bevel=0.006)
    for ri in range(6):
        _add_relief_box(high, cx - 0.18 + ri * 0.072, cy + 0.10, 0.024, 0.052, 0.21, 0.008, m_red, bevel=0.002)
    _add_relief_box(high, cx, cy - 0.07, 0.013, 0.45, 0.095, 0.022, m_clear, bevel=0.004)
    _add_relief_box(high, cx, cy - 0.175, 0.013, 0.45, 0.095, 0.022, m_amber, bevel=0.004)

    # (0,1) Dark Metal (calipers, wipers, mirror stalks, brackets)
    cx, cy = _tile_center(0, 1)
    _add_relief_box(high, cx, cy, 0.0, 0.50, 0.50, 0.012, m_dark_m, bevel=0.0)
    for yi in range(4):
        _add_relief_box(high, cx, cy - 0.18 + yi * 0.12, 0.006, 0.48, 0.012, 0.008, m_alloy, bevel=0.002)

    # (1,1) Underbody Rust & Grime
    cx, cy = _tile_center(1, 1)
    _add_relief_box(high, cx, cy, 0.0, 0.50, 0.50, 0.012, m_under, bevel=0.0)
    for xi in (-0.14, 0.0, 0.14):
        _add_relief_box(high, cx + xi, cy, 0.008, 0.045, 0.48, 0.012, m_dark_m, bevel=0.003)
        for bi in (-0.17, -0.06, 0.06, 0.17):
            _add_relief_cyl(high, cx + xi, cy + bi, 0.014, 0.012, 0.012, 0.008, m_rust_lip, segs=6)

    # (2,1) Chrome / Brushed Stainless Trim
    cx, cy = _tile_center(2, 1)
    _add_relief_box(high, cx, cy, 0.0, 0.50, 0.50, 0.012, m_chrome, bevel=0.0)
    for yi in (-0.16, 0.0, 0.16):
        _add_relief_box(high, cx, cy + yi, 0.006, 0.48, 0.025, 0.006, m_alloy, bevel=0.002)

    # (3,1) Van Cargo Floor — ribbed dark phenolic plywood + aluminum tie-down tracks
    cx, cy = _tile_center(3, 1)
    _add_relief_box(high, cx, cy, -0.004, 0.50, 0.50, 0.012, m_plywood, bevel=0.0)
    for xi in range(10):
        px = cx - 0.225 + xi * 0.050
        _add_relief_box(high, px, cy, 0.005, 0.036, 0.49, 0.008, m_plywood, bevel=0.002)
    for x_track in (-0.16, 0.16):
        _add_relief_box(high, cx + x_track, cy, 0.009, 0.028, 0.49, 0.010, m_alloy, bevel=0.002)
        for hi in range(6):
            _add_relief_cyl(high, cx + x_track, cy - 0.20 + hi * 0.08, 0.015, 0.006, 0.006, 0.005, m_grille_d, segs=8)

    # (0,0) Interior Woven Seat Fabric w/ stitch piping
    cx, cy = _tile_center(0, 0)
    _add_relief_box(high, cx, cy, 0.0, 0.50, 0.50, 0.012, m_fabric, bevel=0.0)
    for yi in range(5):
        _add_relief_box(high, cx, cy - 0.18 + yi * 0.09, 0.005, 0.44, 0.072, 0.010, m_fabric, bevel=0.006)
    for xi in (-0.17, 0.17):
        _add_relief_box(high, cx + xi, cy, 0.008, 0.012, 0.48, 0.008, m_alloy, bevel=0.002)

    # (1,0) Interior Dash Matte Leatherette
    cx, cy = _tile_center(1, 0)
    _add_relief_box(high, cx, cy, 0.0, 0.50, 0.50, 0.012, m_dash, bevel=0.0)
    _add_relief_box(high, cx, cy + 0.10, 0.005, 0.48, 0.014, 0.006, m_dark_m, bevel=0.002)

    # (2,0) Emergency Blue Strobe Lens (Fresnel ribs)
    cx, cy = _tile_center(2, 0)
    _add_relief_box(high, cx, cy, -0.004, 0.50, 0.50, 0.012, m_blue, bevel=0.0)
    for yi in range(9):
        _add_relief_box(high, cx, cy - 0.21 + yi * 0.052, 0.010, 0.48, 0.036, 0.016, m_blue, bevel=0.006)
    _add_relief_box(high, cx, cy, 0.008, 0.16, 0.48, 0.014, m_clear, bevel=0.004)

    # (3,0) Split Beacon Tile: Left Half Amber Warning / Right Half Crimson Reflector
    cx, cy = _tile_center(3, 0)
    _add_relief_box(high, cx - 0.125, cy, 0.0, 0.25, 0.50, 0.012, m_amber, bevel=0.0)
    _add_relief_box(high, cx + 0.125, cy, 0.0, 0.25, 0.50, 0.012, m_red, bevel=0.0)
    for yi in range(9):
        yy = cy - 0.21 + yi * 0.052
        _add_relief_box(high, cx - 0.125, yy, 0.010, 0.23, 0.036, 0.014, m_amber, bevel=0.005)
        _add_relief_box(high, cx + 0.125, yy, 0.010, 0.23, 0.036, 0.014, m_red, bevel=0.005)

    return baker.bake_relief_atlas_pbr(
        low, high, tex_dir, "T_Veh_V4_Details", size=size, ao_samples=ao_samples,
        extrusion=0.06, max_ray_dist=0.14, cavity_darken=0.30, margin=4,
    )


def bake_body_wear_atlas(tex_dir, size=2048, ao_samples=4):
    """
    Bakes T_Veh_V4_BodyWear_{Albedo,Normal,MaskMap}.png:
    Vertical-normalized clearcoat weathering map (V=0 rocker mud/rust -> V=0.5 metallic clearcoat
    with vertical rain streaks & panel seams -> V=1 roof pollen/leaf-sap dust).
    Kept neutral-light on clean panels so Unity multiplies cleanly with ANY Slot_CarPaint color!
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    low = _make_bake_plane("BodyWearLow", size=2.0)

    def build_shader(nt, bsdf):
        tc = nt.nodes.new("ShaderNodeTexCoord")
        sep = nt.nodes.new("ShaderNodeSeparateXYZ")
        nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])

        # NOTE: High mesh is centered at (1.0, 1.0, 0.0), so Object.Y spans [-1.0..+1.0]!
        # Normalize height V strictly into [0..1] (V=0 rocker sill -> V=1 roof crown).
        v_add = nt.nodes.new("ShaderNodeMath")
        v_add.operation = "ADD"
        v_add.inputs[1].default_value = 1.0
        nt.links.new(sep.outputs["Y"], v_add.inputs[0])
        v_norm = nt.nodes.new("ShaderNodeMath")
        v_norm.operation = "DIVIDE"
        v_norm.inputs[1].default_value = 2.0
        nt.links.new(v_add.outputs["Value"], v_norm.inputs[0])

        # Fine dried road-dust / mud splash noise (ONLY near bottom sill V = 0.00..0.22!)
        n_mud = nt.nodes.new("ShaderNodeTexNoise")
        n_mud.inputs["Scale"].default_value = 22.0
        n_mud.inputs["Detail"].default_value = 9.0
        n_mud.inputs["Roughness"].default_value = 0.68
        nt.links.new(tc.outputs["Object"], n_mud.inputs["Vector"])

        # Vertical rain streak noise (stretched along Y)
        mp_stk = nt.nodes.new("ShaderNodeMapping")
        mp_stk.inputs["Scale"].default_value = (18.0, 1.6, 1.0)
        nt.links.new(tc.outputs["Object"], mp_stk.inputs["Vector"])
        n_stk = nt.nodes.new("ShaderNodeTexNoise")
        n_stk.inputs["Scale"].default_value = 1.8
        n_stk.inputs["Detail"].default_value = 5.0
        nt.links.new(mp_stk.outputs["Vector"], n_stk.inputs["Vector"])

        # Bottom splash mask: strictly subtle on lower rocker/skirt V=0..0.22
        inv_v = nt.nodes.new("ShaderNodeMapRange")
        inv_v.inputs["From Min"].default_value = 0.0
        inv_v.inputs["From Max"].default_value = 0.22
        inv_v.inputs["To Min"].default_value = 0.92
        inv_v.inputs["To Max"].default_value = 0.0
        nt.links.new(v_norm.outputs["Value"], inv_v.inputs["Value"])

        mud_mul = nt.nodes.new("ShaderNodeMath")
        mud_mul.operation = "MULTIPLY"
        nt.links.new(inv_v.outputs["Result"], mud_mul.inputs[0])
        nt.links.new(n_mud.outputs["Fac"], mud_mul.inputs[1])

        mud_rmp = nt.nodes.new("ShaderNodeValToRGB")
        mud_rmp.color_ramp.elements[0].position = 0.24
        mud_rmp.color_ramp.elements[0].color = (0.0, 0.0, 0.0, 1.0)
        mud_rmp.color_ramp.elements[1].position = 0.56
        mud_rmp.color_ramp.elements[1].color = (0.78, 0.78, 0.78, 1.0)
        nt.links.new(mud_mul.outputs["Value"], mud_rmp.inputs["Fac"])

        # Sparse pinch-weld rust flecks ONLY at very bottom edge (V < 0.07)
        rust_v = nt.nodes.new("ShaderNodeMapRange")
        rust_v.inputs["From Min"].default_value = 0.0
        rust_v.inputs["From Max"].default_value = 0.068
        rust_v.inputs["To Min"].default_value = 1.0
        rust_v.inputs["To Max"].default_value = 0.0
        nt.links.new(v_norm.outputs["Value"], rust_v.inputs["Value"])
        rust_mul = nt.nodes.new("ShaderNodeMath")
        rust_mul.operation = "MULTIPLY"
        nt.links.new(rust_v.outputs["Result"], rust_mul.inputs[0])
        nt.links.new(n_mud.outputs["Fac"], rust_mul.inputs[1])
        rust_rmp = nt.nodes.new("ShaderNodeValToRGB")
        rust_rmp.color_ramp.elements[0].position = 0.52
        rust_rmp.color_ramp.elements[0].color = (0.0, 0.0, 0.0, 1.0)
        rust_rmp.color_ramp.elements[1].position = 0.68
        rust_rmp.color_ramp.elements[1].color = (0.85, 0.85, 0.85, 1.0)
        nt.links.new(rust_mul.outputs["Value"], rust_rmp.inputs["Fac"])

        # Gentle autumn pollen/leaf dust settling on roof & hood top (V > 0.80)
        top_v = nt.nodes.new("ShaderNodeMapRange")
        top_v.inputs["From Min"].default_value = 0.80
        top_v.inputs["From Max"].default_value = 0.99
        top_v.inputs["To Min"].default_value = 0.0
        top_v.inputs["To Max"].default_value = 0.24
        nt.links.new(v_norm.outputs["Value"], top_v.inputs["Value"])

        # Base clearcoat albedo (bright neutral so Unity & Cycles paint tints stay vivid & rich!)
        stk_mix = nt.nodes.new("ShaderNodeMix")
        stk_mix.data_type = "RGBA"
        stk_mix.inputs[6].default_value = (0.96, 0.96, 0.96, 1.0)
        stk_mix.inputs[7].default_value = (0.82, 0.80, 0.77, 1.0)
        stk_fac = nt.nodes.new("ShaderNodeMapRange")
        stk_fac.inputs["From Min"].default_value = 0.54
        stk_fac.inputs["From Max"].default_value = 0.84
        stk_fac.inputs["To Min"].default_value = 0.0
        stk_fac.inputs["To Max"].default_value = 0.36
        nt.links.new(n_stk.outputs["Fac"], stk_fac.inputs["Value"])
        nt.links.new(stk_fac.outputs["Result"], stk_mix.inputs[0])

        # Mix top dust
        top_mix = nt.nodes.new("ShaderNodeMix")
        top_mix.data_type = "RGBA"
        top_mix.inputs[7].default_value = (0.64, 0.61, 0.54, 1.0)
        nt.links.new(top_v.outputs["Result"], top_mix.inputs[0])
        nt.links.new(stk_mix.outputs[2], top_mix.inputs[6])

        # Mix lower road splash mud
        mud_mix = nt.nodes.new("ShaderNodeMix")
        mud_mix.data_type = "RGBA"
        mud_mix.inputs[7].default_value = (0.34, 0.28, 0.22, 1.0)
        nt.links.new(mud_rmp.outputs["Color"], mud_mix.inputs[0])
        nt.links.new(top_mix.outputs[2], mud_mix.inputs[6])

        # Mix rust flecks at sill
        rust_mix = nt.nodes.new("ShaderNodeMix")
        rust_mix.data_type = "RGBA"
        rust_mix.inputs[7].default_value = (0.36, 0.14, 0.06, 1.0)
        nt.links.new(rust_rmp.outputs["Color"], rust_mix.inputs[0])
        nt.links.new(mud_mix.outputs[2], rust_mix.inputs[6])
        nt.links.new(rust_mix.outputs[2], bsdf.inputs["Base Color"])

        # Metallic: clearcoat base 0.28 -> 0.0 on dirt/rust
        m_mix = nt.nodes.new("ShaderNodeMapRange")
        m_mix.inputs["From Min"].default_value = 0.0
        m_mix.inputs["From Max"].default_value = 1.0
        m_mix.inputs["To Min"].default_value = 0.28
        m_mix.inputs["To Max"].default_value = 0.02
        nt.links.new(mud_rmp.outputs["Color"], m_mix.inputs["Value"])
        nt.links.new(m_mix.outputs["Result"], bsdf.inputs["Metallic"])

        # Roughness: 0.22 clean clearcoat -> 0.86 mud / 0.52 dusted top
        r_mud = nt.nodes.new("ShaderNodeMapRange")
        r_mud.inputs["To Min"].default_value = 0.22
        r_mud.inputs["To Max"].default_value = 0.88
        nt.links.new(mud_rmp.outputs["Color"], r_mud.inputs["Value"])
        r_add = nt.nodes.new("ShaderNodeMath")
        r_add.operation = "MAXIMUM"
        nt.links.new(r_mud.outputs["Result"], r_add.inputs[0])
        nt.links.new(top_v.outputs["Result"], r_add.inputs[1])
        nt.links.new(r_add.outputs["Value"], bsdf.inputs["Roughness"])

        # Subtle metallic flake + orange peel bump
        n_peel = nt.nodes.new("ShaderNodeTexNoise")
        n_peel.inputs["Scale"].default_value = 95.0
        n_peel.inputs["Detail"].default_value = 4.0
        nt.links.new(tc.outputs["Object"], n_peel.inputs["Vector"])
        bmp = nt.nodes.new("ShaderNodeBump")
        bmp.inputs["Strength"].default_value = 0.06
        bmp.inputs["Distance"].default_value = 0.004
        nt.links.new(n_peel.outputs["Fac"], bmp.inputs["Height"])
        nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])

    m_wear = _make_uv_gradient_mat("M_BodyWear", build_shader)
    high = []
    _add_relief_box(high, 1.0, 1.0, -0.005, 2.0, 2.0, 0.010, m_wear, bevel=0.0)
    # Zero thick fake vertical stripes — real 3D geometry + subtle rain streaks carry clean European panel realism!

    return baker.bake_relief_atlas_pbr(
        low, high, tex_dir, "T_Veh_V4_BodyWear", size=size, ao_samples=ao_samples,
        extrusion=0.04, max_ray_dist=0.10, cavity_darken=0.22, margin=4,
    )


def bake_rtw_atlas(tex_dir, size=2048, ao_samples=6):
    """Bakes T_Veh_V4_RTW_{Albedo,Normal,MaskMap}.png (German Rettungswagen Kofferaufbau & livery)."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    low = _make_bake_plane("RTWLow", size=2.0)
    high = []

    m_white = _make_proc_mat("M_RTWWhite", (0.86, 0.84, 0.80), rough=0.28, metal=0.08, col2=(0.68, 0.65, 0.59), noise_scale=16.0, bump_strength=0.06, bump_scale=85.0, coat=0.65, coat_rough=0.16)
    m_red   = _make_proc_mat("M_RTWRed", (0.76, 0.085, 0.055), rough=0.24, metal=0.05, col2=(0.56, 0.055, 0.038), noise_scale=18.0, bump_strength=0.05, bump_scale=90.0, coat=0.75, coat_rough=0.12)
    m_refl  = _make_proc_mat("M_RTWRefl", (0.95, 0.78, 0.12), rough=0.22, metal=0.25, col2=(0.88, 0.68, 0.08), noise_scale=40.0, bump_strength=0.08, bump_scale=160.0)
    m_alu   = _make_proc_mat("M_RTWAlu", (0.62, 0.64, 0.67), rough=0.36, metal=0.86, col2=(0.48, 0.50, 0.53), noise_scale=32.0, bump_strength=0.08, bump_scale=140.0)
    m_gask  = _make_proc_mat("M_RTWGasket", (0.055, 0.058, 0.062), rough=0.78, metal=0.0, bump_strength=0.12)
    m_dirt  = _make_proc_mat("M_RTWDirt", (0.34, 0.29, 0.23), rough=0.88, metal=0.0, col2=(0.48, 0.42, 0.34), noise_scale=20.0, bump_strength=0.18)

    # Bottom-Left (0..1, 0..1): White RAL-9010 body panels w/ delicate shut-lines & subtle lower dirt
    _add_relief_box(high, 0.5, 0.5, -0.005, 1.0, 1.0, 0.010, m_white, bevel=0.0)
    _add_relief_box(high, 0.5, 0.06, 0.001, 0.99, 0.11, 0.004, m_dirt, bevel=0.002)
    for sx in (0.16, 0.50, 0.84):
        _add_relief_box(high, sx, 0.50, 0.001, 0.004, 0.92, 0.003, m_alu, bevel=0.0)

    # Bottom-Right (1..2, 0..1): Luminous Rescue Red band + crisp reflective safety chevron stripe
    _add_relief_box(high, 1.5, 0.5, -0.005, 1.0, 1.0, 0.010, m_red, bevel=0.0)
    _add_relief_box(high, 1.5, 0.88, 0.004, 0.98, 0.08, 0.006, m_refl, bevel=0.002)
    _add_relief_box(high, 1.5, 0.12, 0.004, 0.98, 0.08, 0.006, m_white, bevel=0.002)
    for k in range(7):
        _add_relief_box(high, 1.12 + k * 0.13, 0.50, 0.004, 0.055, 0.52, 0.005, m_refl, bevel=0.002, rot=(0, 0, 0.55))

    # Top-Left (0..1, 1..2): Roll-up equipment locker shutter + gasket border + stainless handle
    _add_relief_box(high, 0.5, 1.5, -0.005, 1.0, 1.0, 0.010, m_gask, bevel=0.0)
    for yi in range(14):
        yy = 1.08 + yi * 0.062
        _add_relief_box(high, 0.5, yy, 0.008, 0.86, 0.052, 0.014, m_alu, bevel=0.005)
    _add_relief_box(high, 0.5, 1.14, 0.018, 0.28, 0.05, 0.016, m_gask, bevel=0.004)
    _add_relief_box(high, 0.5, 1.14, 0.025, 0.20, 0.024, 0.010, m_alu, bevel=0.003)

    # Top-Right (1..2, 1..2): Crisp German Medical Red Cross Emblem on clean white panel
    _add_relief_box(high, 1.5, 1.5, -0.005, 1.0, 1.0, 0.010, m_white, bevel=0.0)
    _add_relief_box(high, 1.5, 1.5, 0.004, 0.84, 0.84, 0.006, m_white, bevel=0.012)
    # Subtle outer medical border ring
    for (ox, oy, sx, sy) in [
        (0.0, 0.42, 0.84, 0.032), (0.0, -0.42, 0.84, 0.032),
        (0.42, 0.0, 0.032, 0.84), (-0.42, 0.0, 0.032, 0.84),
    ]:
        _add_relief_box(high, 1.5 + ox, 1.5 + oy, 0.008, sx, sy, 0.008, m_red, bevel=0.003)
    # Crisp seamless centered Red Cross (non-overlapping pieces so zero AO darkening at center!)
    _add_relief_box(high, 1.5, 1.5, 0.011, 0.56, 0.18, 0.010, m_red, bevel=0.002)
    _add_relief_box(high, 1.5, 1.5 + 0.19, 0.011, 0.18, 0.20, 0.010, m_red, bevel=0.002)
    _add_relief_box(high, 1.5, 1.5 - 0.19, 0.011, 0.18, 0.20, 0.010, m_red, bevel=0.002)

    return baker.bake_relief_atlas_pbr(
        low, high, tex_dir, "T_Veh_V4_RTW", size=size, ao_samples=ao_samples,
        extrusion=0.05, max_ray_dist=0.12, cavity_darken=0.22, margin=4,
    )


def bake_police_atlas(tex_dir, size=2048, ao_samples=6):
    """Bakes T_Veh_V4_Police_{Albedo,Normal,MaskMap}.png (German Polizei / Quarantäne Transporter)."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    low = _make_bake_plane("PoliceLow", size=2.0)
    high = []

    m_silver = _make_proc_mat("M_PolSilver", (0.64, 0.67, 0.70), rough=0.25, metal=0.72, col2=(0.48, 0.51, 0.55), noise_scale=22.0, bump_strength=0.05, bump_scale=90.0, coat=0.72, coat_rough=0.14)
    m_blue   = _make_proc_mat("M_PolBlue", (0.015, 0.13, 0.44), rough=0.24, metal=0.34, col2=(0.010, 0.085, 0.30), noise_scale=20.0, bump_strength=0.05, bump_scale=85.0, coat=0.78, coat_rough=0.12)
    m_yellow = _make_proc_mat("M_PolYellow", (0.86, 0.90, 0.06), rough=0.24, metal=0.22, col2=(0.74, 0.80, 0.04), noise_scale=38.0, bump_strength=0.08, bump_scale=150.0)
    m_black  = _make_proc_mat("M_PolBlack", (0.065, 0.068, 0.074), rough=0.58, metal=0.72, col2=(0.11, 0.115, 0.12), noise_scale=36.0, bump_strength=0.14, bump_scale=120.0)
    m_dirt   = _make_proc_mat("M_PolDirt", (0.30, 0.26, 0.21), rough=0.88, metal=0.05, col2=(0.44, 0.39, 0.33), noise_scale=22.0, bump_strength=0.16)

    # Bottom-Left (0..1, 0..1): Metallic silver body panels + delicate shut-lines + lower splash dirt
    _add_relief_box(high, 0.5, 0.5, -0.005, 1.0, 1.0, 0.010, m_silver, bevel=0.0)
    _add_relief_box(high, 0.5, 0.07, 0.001, 0.99, 0.13, 0.004, m_dirt, bevel=0.002)
    for sx in (0.20, 0.52, 0.82):
        _add_relief_box(high, sx, 0.52, 0.001, 0.004, 0.90, 0.003, m_black, bevel=0.0)

    # Bottom-Right (1..2, 0..1): Polizei-Blau RAL-5017 band w/ neon signal-yellow safety strips
    _add_relief_box(high, 1.5, 0.5, -0.005, 1.0, 1.0, 0.010, m_blue, bevel=0.0)
    _add_relief_box(high, 1.5, 0.84, 0.004, 0.99, 0.11, 0.006, m_yellow, bevel=0.002)
    _add_relief_box(high, 1.5, 0.16, 0.004, 0.99, 0.08, 0.006, m_silver, bevel=0.002)
    # Clean reflective segmented side bars
    for k in range(6):
        _add_relief_box(high, 1.12 + k * 0.15, 0.50, 0.004, 0.08, 0.06, 0.005, m_yellow, bevel=0.002)

    # Top-Left (0..1, 1..2): Tactical ribbed steel / rear armor & window-grille backing
    _add_relief_box(high, 0.5, 1.5, -0.005, 1.0, 1.0, 0.010, m_black, bevel=0.0)
    for yi in range(10):
        _add_relief_box(high, 0.5, 1.10 + yi * 0.088, 0.007, 0.94, 0.044, 0.010, m_black, bevel=0.004)
    _add_relief_box(high, 0.5, 1.5, 0.010, 0.08, 0.96, 0.008, m_silver, bevel=0.002)

    # Top-Right (1..2, 1..2): Clean Polizei Shield / Geometric Star Emblem on Blue
    _add_relief_box(high, 1.5, 1.5, -0.005, 1.0, 1.0, 0.010, m_blue, bevel=0.0)
    _add_relief_box(high, 1.5, 1.84, 0.005, 0.96, 0.08, 0.006, m_yellow, bevel=0.002)
    _add_relief_box(high, 1.5, 1.16, 0.005, 0.96, 0.08, 0.006, m_yellow, bevel=0.002)
    # Clean Polizei emblem (concentric rings + crisp octagon star without z-overlap!)
    _add_relief_cyl(high, 1.5, 1.5, 0.007, 0.25, 0.25, 0.008, m_silver, segs=32)
    _add_relief_cyl(high, 1.5, 1.5, 0.011, 0.19, 0.19, 0.008, m_blue, segs=32)
    _add_relief_cyl(high, 1.5, 1.5, 0.015, 0.155, 0.155, 0.008, m_silver, segs=8)
    _add_relief_cyl(high, 1.5, 1.5, 0.019, 0.080, 0.080, 0.007, m_yellow, segs=24)

    return baker.bake_relief_atlas_pbr(
        low, high, tex_dir, "T_Veh_V4_Police", size=size, ao_samples=ao_samples,
        extrusion=0.05, max_ray_dist=0.12, cavity_darken=0.22, margin=4,
    )


def ensure_all_bakes(tex_dir, force=False, size=2048):
    expected = {
        "Details": ("T_Veh_V4_Details", bake_details_atlas),
        "BodyWear": ("T_Veh_V4_BodyWear", bake_body_wear_atlas),
        "RTW": ("T_Veh_V4_RTW", bake_rtw_atlas),
        "Police": ("T_Veh_V4_Police", bake_police_atlas),
    }
    paths = {}
    for key, (base, fn) in expected.items():
        ap = os.path.join(tex_dir, f"{base}_Albedo.png")
        np_ = os.path.join(tex_dir, f"{base}_Normal.png")
        mp = os.path.join(tex_dir, f"{base}_MaskMap.png")
        if force or not (os.path.exists(ap) and os.path.exists(np_) and os.path.exists(mp)):
            print(f"[VEH V4] Baking 2K Cycles PBR atlas: {base}...", flush=True)
            paths[key] = fn(tex_dir, size=size)
        else:
            paths[key] = {"albedo": ap, "normal": np_, "mask": mp}
    return paths


# ---------------------------------------------------------------------------
# Runtime Materials for Vehicle Assembly & Look-Dev Showcase
# ---------------------------------------------------------------------------

def get_vehicle_mat(name, tex_paths=None, paint_tint=(0.30, 0.36, 0.44, 1.0), lookdev_glass=True):
    m = bpy.data.materials.get(name)
    if m is not None:
        return m
    if name == "Mat_Veh_V4_Trim" and tex_paths and "Details" in tex_paths:
        d = tex_paths["Details"]
        return baker.build_pbr_material_from_maps(name, d["albedo"], d["normal"], d["mask"],
                                                  ao_mix_fac=0.50, normal_strength=1.0)
    if name == "Slot_CarPaint" and tex_paths and "BodyWear" in tex_paths:
        bw = tex_paths["BodyWear"]
        return baker.build_pbr_material_from_maps(name, bw["albedo"], bw["normal"], bw["mask"],
                                                  tint=paint_tint, ao_mix_fac=0.35,
                                                  normal_strength=0.45, coat_weight=0.82, coat_rough=0.14)
    if name in ("Mat_CarBodyWhite", "Mat_CarBodyRescueRed") and tex_paths and "RTW" in tex_paths:
        r = tex_paths["RTW"]
        return baker.build_pbr_material_from_maps(name, r["albedo"], r["normal"], r["mask"],
                                                  ao_mix_fac=0.35, normal_strength=0.65,
                                                  coat_weight=0.72, coat_rough=0.14)
    if name in ("Mat_CarBodySilver", "Mat_CarBodyPoliceBlue") and tex_paths and "Police" in tex_paths:
        p = tex_paths["Police"]
        return baker.build_pbr_material_from_maps(name, p["albedo"], p["normal"], p["mask"],
                                                  ao_mix_fac=0.35, normal_strength=0.65,
                                                  coat_weight=0.78, coat_rough=0.14)
    if name == "Mat_VehicleGlass_Dark":
        m = bpy.data.materials.new(name=name)
        m.use_nodes = True
        bsdf = m.node_tree.nodes.get("Principled BSDF")
        bsdf.inputs["Base Color"].default_value = (0.04, 0.065, 0.085, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.07
        bsdf.inputs["Metallic"].default_value = 0.0
        if "IOR" in bsdf.inputs:
            bsdf.inputs["IOR"].default_value = 1.50
        if "Coat Weight" in bsdf.inputs:
            bsdf.inputs["Coat Weight"].default_value = 0.90
            bsdf.inputs["Coat Roughness"].default_value = 0.05
        if lookdev_glass and "Alpha" in bsdf.inputs:
            # Slightly translucent smoked glass so interior seats, dash & steering wheel show clearly!
            bsdf.inputs["Alpha"].default_value = 0.48
        return m
    if name == "Mat_StreetSigns_DE_Atlas":
        m = bpy.data.materials.new(name=name)
        m.use_nodes = True
        nt = m.node_tree
        bsdf = nt.nodes.get("Principled BSDF")
        if os.path.exists(SIGN_ATLAS_PATH):
            tex = nt.nodes.new("ShaderNodeTexImage")
            tex.image = bpy.data.images.load(SIGN_ATLAS_PATH, check_existing=True)
            tex.image.colorspace_settings.name = "sRGB"
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        else:
            bsdf.inputs["Base Color"].default_value = (0.90, 0.90, 0.88, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.34
        bsdf.inputs["Metallic"].default_value = 0.15
        return m
    m = bpy.data.materials.new(name=name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = paint_tint
    return m


# ---------------------------------------------------------------------------
# UV & Mesh Primitives Helpers
# ---------------------------------------------------------------------------

def assign_mat_and_tile(obj, mat_name, tex_paths=None, tile_name=None, livery_zone=None,
                        uv_scale=1.6, sub_u=(0.0, 1.0), sub_v=(0.0, 1.0),
                        body_bounds=None, paint_tint=(0.30, 0.36, 0.44, 1.0),
                        smooth_all=True):
    mat = get_vehicle_mat(mat_name, tex_paths=tex_paths, paint_tint=paint_tint)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat

    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv = bm.loops.layers.uv.verify()

    if body_bounds is not None:
        # Seam-free continuous vertical-normalized automotive weathering UV (ZERO axis-jump zig-zags on corners!)
        min_z, max_z, y_front, y_rear = body_bounds
        span_z = max(0.05, max_z - min_z)
        span_y = max(0.05, y_rear - y_front)
        for face in bm.faces:
            is_top = face.normal.z > 0.78
            for loop in face.loops:
                co = loop.vert.co
                # Smooth horizontal wraparound U avoids abrupt seam switching on curved fenders/bumpers!
                u = 0.06 + 0.88 * max(0.0, min(1.0, (co.y - y_front) / span_y))
                if is_top and co.z > min_z + span_z * 0.68:
                    v = 0.84 + 0.12 * max(0.0, min(1.0, (co.x + 1.0) * 0.5))
                else:
                    v = 0.02 + 0.94 * max(0.0, min(1.0, (co.z - min_z) / span_z))
                loop[uv].uv = (u, v)
    elif tile_name is not None:
        u0, v0, u1, v1 = tile_uv_rect(tile_name, pad=0.015, sub_u=sub_u, sub_v=sub_v)
        # Compute local box extents and map cleanly onto the atlas tile
        xs = [v.co.x for v in bm.verts]
        ys = [v.co.y for v in bm.verts]
        zs = [v.co.z for v in bm.verts]
        mnx, mxx = min(xs), max(xs)
        mny, mxy = min(ys), max(ys)
        mnz, mxz = min(zs), max(zs)
        sx, sy, sz = max(1e-4, mxx - mnx), max(1e-4, mxy - mny), max(1e-4, mxz - mnz)
        for face in bm.faces:
            n = face.normal
            ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
            for loop in face.loops:
                co = loop.vert.co
                if az >= ax and az >= ay:
                    tx = (co.x - mnx) / sx
                    ty = (co.y - mny) / sy
                elif ax >= ay and ax >= az:
                    tx = (co.y - mny) / sy
                    ty = (co.z - mnz) / sz
                else:
                    tx = (co.x - mnx) / sx
                    ty = (co.z - mnz) / sz
                loop[uv].uv = (u0 + max(0.0, min(1.0, tx)) * (u1 - u0),
                               v0 + max(0.0, min(1.0, ty)) * (v1 - v0))
    elif livery_zone is not None:
        u0, v0, u1, v1 = LIVERY_ZONES[livery_zone]
        xs = [v.co.x for v in bm.verts]
        ys = [v.co.y for v in bm.verts]
        zs = [v.co.z for v in bm.verts]
        mnx, mxx = min(xs), max(xs)
        mny, mxy = min(ys), max(ys)
        mnz, mxz = min(zs), max(zs)
        sx, sy, sz = max(1e-4, mxx - mnx), max(1e-4, mxy - mny), max(1e-4, mxz - mnz)
        for face in bm.faces:
            n = face.normal
            ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
            for loop in face.loops:
                co = loop.vert.co
                if az >= ax and az >= ay:
                    tx, ty = (co.x - mnx) / sx, (co.y - mny) / sy
                elif ax >= ay and ax >= az:
                    tx, ty = (co.y - mny) / sy, (co.z - mnz) / sz
                else:
                    tx, ty = (co.x - mnx) / sx, (co.z - mnz) / sz
                loop[uv].uv = (u0 + tx * (u1 - u0), v0 + ty * (v1 - v0))
    else:
        for face in bm.faces:
            n = face.normal
            ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
            for loop in face.loops:
                co = loop.vert.co
                if az >= ax and az >= ay:
                    loop[uv].uv = (co.x * uv_scale, co.y * uv_scale)
                elif ax >= ay and ax >= az:
                    loop[uv].uv = (co.y * uv_scale, co.z * uv_scale)
                else:
                    loop[uv].uv = (co.x * uv_scale, co.z * uv_scale)

    for face in bm.faces:
        face.smooth = smooth_all
    bm.to_mesh(mesh)
    bm.free()


def map_plate_uv(obj, flip_x=False):
    u0, v0, u1, v1 = PLATE_UV
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    uv = bm.loops.layers.uv.verify()
    xs = [v.co.x for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    mnx, mxx = min(xs), max(xs)
    mnz, mxz = min(zs), max(zs)
    sx, sz = max(1e-4, mxx - mnx), max(1e-4, mxz - mnz)
    for face in bm.faces:
        for loop in face.loops:
            tx = (loop.vert.co.x - mnx) / sx
            if flip_x:
                tx = 1.0 - tx
            tz = (loop.vert.co.z - mnz) / sz
            loop[uv].uv = (u0 + tx * (u1 - u0), v0 + tz * (v1 - v0))
    bm.to_mesh(obj.data)
    bm.free()


def make_bevel_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Veh_V4_Trim",
                   tile=None, livery=None, body_bounds=None, bevel=0.012, segs=1,
                   tex_paths=None, paint_tint=(0.30, 0.36, 0.44, 1.0), sub_u=(0.0, 1.0), smooth=True):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segs,
                        profile=0.5, affect="EDGES", clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    assign_mat_and_tile(obj, mat, tex_paths=tex_paths, tile_name=tile, livery_zone=livery,
                        body_bounds=body_bounds, paint_tint=paint_tint, sub_u=sub_u, smooth_all=smooth)
    return obj


def make_cyl_part(name, r1, r2, depth, loc=(0, 0, 0), rot=(0, 0, 0), segs=16,
                  mat="Mat_Veh_V4_Trim", tile=None, bevel=0.0, tex_paths=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=[e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle() > 0.6],
                        offset=bevel, segments=1, profile=0.5, affect="EDGES", clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    assign_mat_and_tile(obj, mat, tex_paths=tex_paths, tile_name=tile, smooth_all=True)
    return obj


def make_strut(name, p0, p1, w_x=0.055, w_y=0.065, mat="Mat_Veh_V4_Trim", tile=None,
               livery=None, body_bounds=None, tex_paths=None, paint_tint=(0.30, 0.36, 0.44, 1.0), bevel=0.008):
    """Creates a clean beveled structural pillar/rod oriented between 3D points p0 and p1."""
    v0 = Vector(p0)
    v1 = Vector(p1)
    diff = v1 - v0
    length = max(1e-3, diff.length)
    mid = (v0 + v1) * 0.5
    q = Vector((0.0, 0.0, 1.0)).rotation_difference(diff.normalized())
    return make_bevel_box(name, (w_x, w_y, length), loc=mid, rot=q.to_euler("XYZ"),
                          mat=mat, tile=tile, livery=livery, body_bounds=body_bounds,
                          bevel=bevel, segs=1, tex_paths=tex_paths, paint_tint=paint_tint)


def make_quad_slab(name, corners_4, thick_vec, mat="Mat_VehicleGlass_Dark", tile=None,
                   tex_paths=None, paint_tint=(0.3, 0.36, 0.44, 1.0)):
    """Creates a clean oriented panel/window glass slab from 4 corner vertices."""
    tv = Vector(thick_vec)
    bm = bmesh.new()
    v_f = [bm.verts.new(Vector(p)) for p in corners_4]
    v_b = [bm.verts.new(Vector(p) + tv) for p in corners_4]
    bm.faces.new(v_f)
    bm.faces.new(list(reversed(v_b)))
    for i in range(4):
        ni = (i + 1) % 4
        bm.faces.new((v_f[i], v_b[i], v_b[ni], v_f[ni]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_mat_and_tile(obj, mat, tex_paths=tex_paths, tile_name=tile, paint_tint=paint_tint, smooth_all=True)
    return obj


# ---------------------------------------------------------------------------
# Sculpted Automotive Hull (Multi-Station Loft w/ REAL Open Wheel Arches!)
# ---------------------------------------------------------------------------

def _eval_piecewise(val, pts):
    """Linear interpolation over sorted (x, y) keypoints."""
    if val <= pts[0][0]:
        return pts[0][1]
    for i in range(len(pts) - 1):
        x0, y0 = pts[i]
        x1, y1 = pts[i + 1]
        if x0 <= val <= x1:
            t = (val - x0) / max(1e-5, x1 - x0)
            return y0 + (y1 - y0) * t
    return pts[-1][1]


def build_sculpted_lower_hull(objs, name, y_stations, belt_pts, sill_z, width,
                              y_fa, y_ra, wheel_r, arch_clearance=0.065,
                              nose_taper=0.22, tail_taper=0.16,
                              shoulder_in=0.055, belly_out=0.055, rocker_in=0.065,
                              hood_crown=0.045, mat="Slot_CarPaint", livery=None,
                              body_bounds=None, tex_paths=None, paint_tint=(0.30, 0.36, 0.44, 1.0),
                              skip_hood_front=False, arch_flare_mat="Mat_Veh_V4_Trim",
                              arch_flare_tile="bumper_plastic", flare_thick=0.032,
                              y_front=None, y_rear=None, buckle_fn=None):
    """
    Lofts a genuine contoured European lower car body with:
      - plan-view curved nose/tail wraparound
      - curved flank belly & shoulder tumblehome crease
      - arched hood/trunk lateral crown
      - REAL cutout semicircular wheel arches over both axles (NO boxy overlay cylinders!)
      - dark inner wheelhouse liners + sculpted outer fender flare lips!
    """
    hx = width * 0.5
    yf = y_front if y_front is not None else y_stations[0]
    yr = y_rear if y_rear is not None else y_stations[-1]
    arch_r = wheel_r + arch_clearance

    def arch_lift(y):
        best = sill_z
        in_arch = False
        for ay in (y_fa, y_ra):
            dy = abs(y - ay)
            if dy < arch_r:
                z_a = wheel_r + math.sqrt(max(0.0, arch_r * arch_r - dy * dy)) * 0.90
                if z_a > best:
                    best = z_a
                    in_arch = True
        return best, in_arch

    bm = bmesh.new()
    rings = []
    for y in y_stations:
        z_belt = _eval_piecewise(y, belt_pts)
        z_bot, in_arch = arch_lift(y)
        z_bot = min(z_bot, z_belt - 0.14)
        # End-plan curvature pulls outer X smoothly back into rounded nose/tail!
        t_f = max(0.0, 1.0 - (y - yf) / 0.55)
        t_r = max(0.0, 1.0 - (yr - y) / 0.50)
        end_w_mul = 1.0 - nose_taper * (t_f ** 1.8) - tail_taper * (t_r ** 1.8)
        end_y_push = 0.13 * (t_f ** 1.9) - 0.10 * (t_r ** 1.9)

        flare_add = 0.024 if in_arch else 0.0
        w_rocker = (hx - rocker_in + flare_add) * end_w_mul
        w_belly = (hx + belly_out + flare_add * 0.6) * end_w_mul
        w_shldr = (hx - shoulder_in) * end_w_mul
        w_deck = (hx - shoulder_in - 0.11) * end_w_mul

        z_mid = z_bot + (z_belt - z_bot) * 0.46
        z_shl = z_belt - 0.035

        # Closed cross-section clockwise around YZ plane (center bottom -> +X side -> center top -> -X side)
        pts = [
            (0.0,      y,               sill_z + 0.01),   # 0 bottom center
            (w_rocker, y + end_y_push,  z_bot),           # 1 +X sill / arch edge
            (w_belly,  y + end_y_push,  z_mid),           # 2 +X lower flank bulge
            (w_shldr,  y + end_y_push,  z_shl),           # 3 +X shoulder crease
            (w_deck,   y + end_y_push * 0.5, z_belt),     # 4 +X deck corner
            (0.0,      y,               z_belt + hood_crown * (1.0 - 0.5 * t_f)), # 5 center crown
            (-w_deck,  y + end_y_push * 0.5, z_belt),     # 6 -X deck corner
            (-w_shldr, y + end_y_push,  z_shl),           # 7 -X shoulder crease
            (-w_belly, y + end_y_push,  z_mid),           # 8 -X lower flank bulge
            (-w_rocker, y + end_y_push, z_bot),           # 9 -X sill / arch edge
        ]
        if buckle_fn is not None:
            pts = [buckle_fn(px, py, pz) for (px, py, pz) in pts]
        ring = [bm.verts.new(p) for p in pts]
        rings.append(ring)

    n_pts = len(rings[0])
    for ri in range(len(rings) - 1):
        r0 = rings[ri]
        r1 = rings[ri + 1]
        for pi in range(n_pts):
            if skip_hood_front and pi in (4, 5):
                # Optional open engine-bay gap for WreckedCar buckled hood
                ym = 0.5 * (y_stations[ri] + y_stations[ri + 1])
                if yf + 0.10 <= ym <= y_fa + 0.45:
                    continue
            npi = (pi + 1) % n_pts
            bm.faces.new((r0[pi], r0[npi], r1[npi], r1[pi]))

    # Cap front & rear ends smoothly
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_mat_and_tile(obj, mat, tex_paths=tex_paths, livery_zone=livery,
                        body_bounds=body_bounds, paint_tint=paint_tint, smooth_all=True)
    objs.append(obj)

    # Dark recessed wheelhouse liner arcs + outer sculpted fender arch trim lips!
    arch_segs = 9
    for sx in (-1.0, 1.0):
        for ay in (y_fa, y_ra):
            x_out = sx * (hx + 0.015)
            x_in = sx * (hx - 0.34)
            # Semicircular dark inner liner barrel
            bm_w = bmesh.new()
            v_o = []
            v_i = []
            for k in range(arch_segs + 1):
                ang = math.pi * (k / float(arch_segs))
                py = ay - math.cos(ang) * (arch_r + 0.005)
                pz = wheel_r + math.sin(ang) * (arch_r + 0.005) * 0.90
                v_o.append(bm_w.verts.new((x_out - sx * 0.02, py, pz)))
                v_i.append(bm_w.verts.new((x_in, py, pz)))
            for k in range(arch_segs):
                bm_w.faces.new((v_o[k], v_o[k + 1], v_i[k + 1], v_i[k]))
            # Inner flat vertical backing wall behind brake disc so sky NEVER leaks through wheel well!
            center_v = bm_w.verts.new((x_in, ay, wheel_r))
            for k in range(arch_segs):
                bm_w.faces.new((v_i[k], v_i[k + 1], center_v))
            bmesh.ops.recalc_face_normals(bm_w, faces=bm_w.faces)
            mw = bpy.data.meshes.new(f"WheelHouse_{sx}_{ay:.1f}")
            bm_w.to_mesh(mw)
            bm_w.free()
            ow = bpy.data.objects.new(f"WheelHouse_{sx}_{ay:.1f}", mw)
            bpy.context.collection.objects.link(ow)
            assign_mat_and_tile(ow, "Mat_Veh_V4_Trim", tex_paths=tex_paths, tile_name="underbody_rust")
            objs.append(ow)

            # Outer beveled fender arch flare lip (distinctive SUV / crisp Euro car accent!)
            bm_l = bmesh.new()
            ri_in = arch_r - 0.008
            ri_out = arch_r + flare_thick + 0.015
            x_lip_o = sx * (hx + flare_thick * 0.85)
            x_lip_i = sx * (hx - 0.03)
            ring_prev = None
            for k in range(arch_segs + 1):
                ang = math.pi * (k / float(arch_segs))
                ca, sa = -math.cos(ang), math.sin(ang) * 0.90
                pts_l = [
                    (x_lip_i, ay + ca * ri_in,  wheel_r + sa * ri_in),
                    (x_lip_o, ay + ca * (ri_in + 0.012), wheel_r + sa * (ri_in + 0.012)),
                    (x_lip_o, ay + ca * ri_out, wheel_r + sa * ri_out),
                    (x_lip_i, ay + ca * ri_out, wheel_r + sa * ri_out),
                ]
                ring_cur = [bm_l.verts.new(p) for p in pts_l]
                if ring_prev is not None:
                    for j in range(4):
                        nj = (j + 1) % 4
                        bm_l.faces.new((ring_prev[j], ring_prev[nj], ring_cur[nj], ring_cur[j]))
                ring_prev = ring_cur
            bmesh.ops.recalc_face_normals(bm_l, faces=bm_l.faces)
            ml = bpy.data.meshes.new(f"ArchLip_{sx}_{ay:.1f}")
            bm_l.to_mesh(ml)
            bm_l.free()
            ol = bpy.data.objects.new(f"ArchLip_{sx}_{ay:.1f}", ml)
            bpy.context.collection.objects.link(ol)
            assign_mat_and_tile(ol, arch_flare_mat, tex_paths=tex_paths, tile_name=arch_flare_tile)
            objs.append(ol)
    return obj


# ---------------------------------------------------------------------------
# Hollow Greenhouse + Curved Roof + Pillars + Recessed Glass + Full Interior
# ---------------------------------------------------------------------------

def build_hollow_greenhouse(objs, y_front_bot, y_front_top, y_rear_top, y_rear_bot,
                            z_belt, z_roof, w_belt, tumblehome=0.26,
                            b_pillar_y=0.18, c_pillar_w=0.14, d_pillar_y=None,
                            mat_body="Slot_CarPaint", livery=None, body_bounds=None,
                            tex_paths=None, paint_tint=(0.30, 0.36, 0.44, 1.0),
                            skip_left_front_glass=False, skip_rear_glass=False,
                            include_rear_bench=True, bulkhead_y=None,
                            rear_w_scale=0.96, side_glass_solid_rear=False,
                            roof_crown_z=0.045):
    """Builds a real hollow upper cabin: domed roof, angled A/B/C/D pillars, recessed tinted glass,
    and full dark interior silhouette (floor, console, dash, steering wheel, seats, headrests, mirror)."""
    hw_b = w_belt * 0.5
    hw_r = (w_belt - tumblehome) * 0.5
    hw_rb = hw_b * rear_w_scale
    hw_rr = hw_r * rear_w_scale

    # 1. Domed Roof Cap (3x4 curved surface with real thickness!)
    roof_thick = 0.055
    bm_r = bmesh.new()
    ys_r = [y_front_top, y_front_top + (y_rear_top - y_front_top) * 0.33,
            y_front_top + (y_rear_top - y_front_top) * 0.67, y_rear_top]
    xs_f = [-1.0, -0.5, 0.0, 0.5, 1.0]
    top_grid = []
    bot_grid = []
    for yi, yr in enumerate(ys_r):
        fy = (yr - y_front_top) / max(1e-4, y_rear_top - y_front_top)
        arch_y = math.sin(fy * math.pi) * 0.028
        eff_hw = hw_r + (hw_rr - hw_r) * fy
        t_row, b_row = [], []
        for xf in xs_f:
            arch_x = (1.0 - xf * xf) * roof_crown_z
            px = xf * eff_hw
            pz = z_roof + arch_y + arch_x
            t_row.append(bm_r.verts.new((px, yr, pz)))
            b_row.append(bm_r.verts.new((px, yr, pz - roof_thick)))
        top_grid.append(t_row)
        bot_grid.append(b_row)
    ny, nx = len(ys_r), len(xs_f)
    for j in range(ny - 1):
        for i in range(nx - 1):
            bm_r.faces.new((top_grid[j][i], top_grid[j][i + 1], top_grid[j + 1][i + 1], top_grid[j + 1][i]))
            bm_r.faces.new((bot_grid[j][i], bot_grid[j + 1][i], bot_grid[j + 1][i + 1], bot_grid[j][i + 1]))
    # Roof perimeter walls
    for i in range(nx - 1):
        bm_r.faces.new((top_grid[0][i], bot_grid[0][i], bot_grid[0][i + 1], top_grid[0][i + 1]))
        bm_r.faces.new((top_grid[-1][i], top_grid[-1][i + 1], bot_grid[-1][i + 1], bot_grid[-1][i]))
    for j in range(ny - 1):
        bm_r.faces.new((top_grid[j][0], top_grid[j + 1][0], bot_grid[j + 1][0], bot_grid[j][0]))
        bm_r.faces.new((top_grid[j][-1], bot_grid[j][-1], bot_grid[j + 1][-1], top_grid[j + 1][-1]))
    bmesh.ops.recalc_face_normals(bm_r, faces=bm_r.faces)
    mr = bpy.data.meshes.new("RoofCap")
    bm_r.to_mesh(mr)
    bm_r.free()
    or_ = bpy.data.objects.new("RoofCap", mr)
    bpy.context.collection.objects.link(or_)
    assign_mat_and_tile(or_, mat_body, tex_paths=tex_paths, livery_zone=livery,
                        body_bounds=body_bounds, paint_tint=paint_tint, smooth_all=True)
    objs.append(or_)

    # 2. Structural Pillars (A, B, C, optional D)
    for sx in (-1.0, 1.0):
        # A-pillar (painted outer, tucked neatly into beltline & roof edge)
        objs.append(make_strut(f"APillar_{sx}",
                               (sx * (hw_b - 0.065), y_front_bot + 0.05, z_belt - 0.02),
                               (sx * (hw_r - 0.055), y_front_top + 0.03, z_roof - 0.03),
                               w_x=0.060, w_y=0.062, mat=mat_body, livery=livery,
                               body_bounds=body_bounds, tex_paths=tex_paths, paint_tint=paint_tint))
        # B-pillar (modern gloss-dark blackout trim!)
        objs.append(make_strut(f"BPillar_{sx}",
                               (sx * (hw_b - 0.038), b_pillar_y, z_belt - 0.01),
                               (sx * (hw_r - 0.032), b_pillar_y + 0.05, z_roof - 0.03),
                               w_x=0.048, w_y=0.095, mat="Mat_Veh_V4_Trim", tile="dark_metal", tex_paths=tex_paths))
        if not side_glass_solid_rear:
            # C-pillar (swept painted pillar)
            objs.append(make_strut(f"CPillar_{sx}",
                                   (sx * (hw_rb - 0.045), y_rear_bot - 0.05, z_belt - 0.02),
                                   (sx * (hw_rr - 0.038), y_rear_top - 0.04, z_roof - 0.02),
                                   w_x=0.072, w_y=c_pillar_w, mat=mat_body, livery=livery,
                                   body_bounds=body_bounds, tex_paths=tex_paths, paint_tint=paint_tint))
            if d_pillar_y is not None:
                # Subtle slim black quarter-window divider (Kombi / SUV)
                objs.append(make_strut(f"QtrPost_{sx}",
                                       (sx * (hw_b - 0.04), d_pillar_y, z_belt),
                                       (sx * (hw_r - 0.035), d_pillar_y + 0.04, z_roof - 0.03),
                                       w_x=0.042, w_y=0.068, mat="Mat_Veh_V4_Trim", tile="dark_metal", tex_paths=tex_paths))

    # 3. Recessed Tinted Glass Panes (Mat_VehicleGlass_Dark — NEVER Mat_WindowDark!)
    # Front windshield
    ws_c = [
        (-hw_b + 0.07, y_front_bot + 0.06, z_belt + 0.01),
        ( hw_b - 0.07, y_front_bot + 0.06, z_belt + 0.01),
        ( hw_r - 0.06, y_front_top + 0.04, z_roof - 0.04),
        (-hw_r + 0.06, y_front_top + 0.04, z_roof - 0.04),
    ]
    objs.append(make_quad_slab("WindshieldFront", ws_c, (0.0, 0.016, -0.010),
                               mat="Mat_VehicleGlass_Dark", tex_paths=tex_paths))
    # Rear window
    if not skip_rear_glass and not side_glass_solid_rear:
        rw_c = [
            ( hw_rb - 0.07, y_rear_bot - 0.06, z_belt + 0.01),
            (-hw_rb + 0.07, y_rear_bot - 0.06, z_belt + 0.01),
            (-hw_rr + 0.06, y_rear_top - 0.05, z_roof - 0.04),
            ( hw_rr - 0.06, y_rear_top - 0.05, z_roof - 0.04),
        ]
        objs.append(make_quad_slab("WindshieldRear", rw_c, (0.0, -0.016, -0.010),
                                   mat="Mat_VehicleGlass_Dark", tex_paths=tex_paths))
    # Side windows (split at B-pillar so front driver glass can be omitted on _Ajar!)
    for sx in (-1.0, 1.0):
        # Front door glass
        if not (skip_left_front_glass and sx < 0):
            fg = [
                (sx * (hw_b - 0.046), y_front_bot + 0.09, z_belt + 0.01),
                (sx * (hw_b - 0.046), b_pillar_y - 0.02,  z_belt + 0.01),
                (sx * (hw_r - 0.042), b_pillar_y + 0.02,  z_roof - 0.05),
                (sx * (hw_r - 0.042), y_front_top + 0.06, z_roof - 0.05),
            ]
            objs.append(make_quad_slab(f"SideGlassF_{sx}", fg if sx > 0 else list(reversed(fg)),
                                       (-sx * 0.014, 0.0, 0.0), mat="Mat_VehicleGlass_Dark", tex_paths=tex_paths))
        # Rear side glass (cars/SUVs/Kombi only)
        if not side_glass_solid_rear:
            rg = [
                (sx * (hw_b - 0.046),  b_pillar_y + 0.03,  z_belt + 0.01),
                (sx * (hw_rb - 0.046), y_rear_bot - 0.09,  z_belt + 0.01),
                (sx * (hw_rr - 0.042), y_rear_top - 0.07,  z_roof - 0.05),
                (sx * (hw_r - 0.042),  b_pillar_y + 0.07,  z_roof - 0.05),
            ]
            objs.append(make_quad_slab(f"SideGlassR_{sx}", rg if sx > 0 else list(reversed(rg)),
                                       (-sx * 0.014, 0.0, 0.0), mat="Mat_VehicleGlass_Dark", tex_paths=tex_paths))

    # 4. Modeled Dark Interior Silhouette (clearly visible through smoked auto glass!)
    z_floor = max(0.30, z_belt - 0.56)
    cab_len = max(0.85, (bulkhead_y if bulkhead_y is not None else y_rear_bot - 0.25) - (y_front_bot + 0.05))
    cab_mid_y = (y_front_bot + 0.05) + cab_len * 0.5
    # Floor pan & center console
    objs.append(make_bevel_box("IntFloor", (w_belt - 0.34, cab_len, 0.06),
                               (0, cab_mid_y, z_floor), tile="interior_dash", tex_paths=tex_paths, bevel=0.01, segs=1))
    objs.append(make_bevel_box("IntConsole", (0.20, min(1.05, cab_len * 0.65), 0.24),
                               (0, y_front_bot + 0.58, z_floor + 0.14), tile="interior_dash", tex_paths=tex_paths, bevel=0.02, segs=1))
    # Dashboard cowl + instrument binnacle + rearview mirror
    dash_y = y_front_bot + 0.24
    objs.append(make_bevel_box("IntDash", (w_belt - 0.24, 0.42, 0.26),
                               (0, dash_y, z_belt - 0.10), tile="interior_dash", tex_paths=tex_paths, bevel=0.04, segs=2))
    objs.append(make_bevel_box("IntCluster", (0.34, 0.14, 0.10),
                               (-0.36, dash_y + 0.06, z_belt + 0.02), tile="interior_dash", tex_paths=tex_paths, bevel=0.02, segs=1))
    objs.append(make_bevel_box("RearviewMirror", (0.19, 0.04, 0.06),
                               (0.0, y_front_top + 0.08, z_roof - 0.12), tile="dark_metal", tex_paths=tex_paths, bevel=0.008, segs=1))
    # Steering wheel (LHD driver on -X!)
    sw_loc = (-0.36, dash_y + 0.30, z_belt - 0.02)
    objs.append(make_cyl_part("SteerCol", 0.032, 0.026, 0.18,
                              loc=(sw_loc[0], sw_loc[1] - 0.08, sw_loc[2] - 0.02),
                              rot=(1.22, 0, 0), segs=10, tile="dark_metal", tex_paths=tex_paths))
    # Steering rim torus ring (12 segments)
    bm_sw = bmesh.new()
    maj_r, min_r = 0.165, 0.018
    sw_segs, tube_segs = 14, 6
    rings_sw = []
    rot_m = Euler((1.22, 0, 0), "XYZ").to_matrix()
    for i in range(sw_segs):
        a = i * (2.0 * math.pi / sw_segs)
        c_p = Vector((math.cos(a) * maj_r, math.sin(a) * maj_r, 0.0))
        rad_dir = Vector((math.cos(a), math.sin(a), 0.0))
        ring = []
        for j in range(tube_segs):
            b = j * (2.0 * math.pi / tube_segs)
            lp = c_p + rad_dir * (math.cos(b) * min_r) + Vector((0, 0, math.sin(b) * min_r))
            ring.append(bm_sw.verts.new(Vector(sw_loc) + rot_m @ lp))
        rings_sw.append(ring)
    for i in range(sw_segs):
        ni = (i + 1) % sw_segs
        for j in range(tube_segs):
            nj = (j + 1) % tube_segs
            bm_sw.faces.new((rings_sw[i][j], rings_sw[ni][j], rings_sw[ni][nj], rings_sw[i][nj]))
    bmesh.ops.recalc_face_normals(bm_sw, faces=bm_sw.faces)
    msw = bpy.data.meshes.new("SteeringWheel")
    bm_sw.to_mesh(msw)
    bm_sw.free()
    osw = bpy.data.objects.new("SteeringWheel", msw)
    bpy.context.collection.objects.link(osw)
    assign_mat_and_tile(osw, "Mat_Veh_V4_Trim", tex_paths=tex_paths, tile_name="interior_dash")
    objs.append(osw)

    # 2 Front bucket seats w/ bolsters & headrests
    seat_y = y_front_bot + 0.72
    seat_z = z_floor + 0.14
    for sx in (-1.0, 1.0):
        px = sx * min(0.42, (w_belt - 0.56) * 0.34)
        objs.append(make_bevel_box(f"SeatCush_{sx}", (0.46, 0.48, 0.12),
                                   (px, seat_y, seat_z), tile="interior_fabric", tex_paths=tex_paths, bevel=0.03, segs=1))
        objs.append(make_bevel_box(f"SeatBack_{sx}", (0.44, 0.13, 0.52),
                                   (px, seat_y + 0.22, seat_z + 0.28), rot=(-0.22, 0, 0),
                                   tile="interior_fabric", tex_paths=tex_paths, bevel=0.03, segs=1))
        objs.append(make_bevel_box(f"Headrest_{sx}", (0.23, 0.10, 0.17),
                                   (px, seat_y + 0.28, seat_z + 0.62), rot=(-0.15, 0, 0),
                                   tile="interior_fabric", tex_paths=tex_paths, bevel=0.03, segs=1))

    # Rear bench + headrests OR cargo bulkhead (vans/RTW)
    if include_rear_bench:
        ry = min(y_rear_bot - 0.56, b_pillar_y + 0.72)
        objs.append(make_bevel_box("RearCush", (w_belt - 0.44, 0.46, 0.13),
                                   (0, ry, seat_z + 0.02), tile="interior_fabric", tex_paths=tex_paths, bevel=0.03, segs=1))
        objs.append(make_bevel_box("RearBack", (w_belt - 0.44, 0.13, 0.48),
                                   (0, ry + 0.22, seat_z + 0.28), rot=(-0.20, 0, 0),
                                   tile="interior_fabric", tex_paths=tex_paths, bevel=0.03, segs=1))
        for hx_r in (-0.42, 0.42):
            objs.append(make_bevel_box(f"RearHR_{hx_r:.2f}", (0.21, 0.09, 0.15),
                                       (hx_r, ry + 0.26, seat_z + 0.59), tile="interior_fabric", tex_paths=tex_paths, bevel=0.025, segs=1))
    if bulkhead_y is not None:
        objs.append(make_bevel_box("CabBulkhead", (w_belt - 0.18, 0.05, (z_roof - z_floor) * 0.92),
                                   (0, bulkhead_y, z_floor + (z_roof - z_floor) * 0.46),
                                   tile="dark_metal", tex_paths=tex_paths, bevel=0.008, segs=1))


# ---------------------------------------------------------------------------
# Detailed Wheel Assembly (Profiled Tire + 5-Spoke Concave Alloy + Brake Disc & Caliper)
# ---------------------------------------------------------------------------

def add_detailed_wheel(objs, x, y, wheel_r=0.32, tire_w=0.22, tex_paths=None, utility_steel=False):
    side = -1.0 if x < 0 else 1.0
    rim_r = wheel_r * 0.62
    hw = tire_w * 0.5
    segs = 16

    # 1. Profiled Tire Lathe (rounded sidewalls + beveled tread shoulders!)
    prof = [
        (-hw * 0.80, rim_r),
        (-hw * 0.98, rim_r + (wheel_r - rim_r) * 0.45),
        (-hw * 0.80, wheel_r),
        ( hw * 0.80, wheel_r),
        ( hw * 0.98, rim_r + (wheel_r - rim_r) * 0.45),
        ( hw * 0.80, rim_r),
    ]
    segs = 14
    bm_t = bmesh.new()
    rings = []
    for k in range(segs):
        a = k * (2.0 * math.pi / segs)
        ca, sa = math.cos(a), math.sin(a)
        rings.append([bm_t.verts.new((x + px, y + ca * pr, wheel_r + sa * pr)) for (px, pr) in prof])
    np_ = len(prof)
    for k in range(segs):
        nk = (k + 1) % segs
        for p in range(np_):
            np2 = (p + 1) % np_
            bm_t.faces.new((rings[k][p], rings[nk][p], rings[nk][np2], rings[k][np2]))
    bmesh.ops.recalc_face_normals(bm_t, faces=bm_t.faces)
    uv = bm_t.loops.layers.uv.verify()
    ut0, vt0, ut1, vt1 = tile_uv_rect("tire_tread", pad=0.015)
    us0, vs0, us1, vs1 = tile_uv_rect("tire_sidewall", pad=0.015)
    for f in bm_t.faces:
        f.smooth = True
        is_tread = abs(f.normal.x) < 0.48
        if is_tread:
            for l in f.loops:
                ang = math.atan2(l.vert.co.z - wheel_r, l.vert.co.y - y)
                tx = (ang + math.pi) / (2.0 * math.pi)
                ty = (l.vert.co.x - (x - hw)) / max(1e-4, tire_w)
                l[uv].uv = (ut0 + (tx * 3.0 % 1.0) * (ut1 - ut0), vt0 + max(0.0, min(1.0, ty)) * (vt1 - vt0))
        else:
            for l in f.loops:
                tx = (l.vert.co.y - (y - wheel_r)) / (2.0 * wheel_r)
                ty = (l.vert.co.z) / (2.0 * wheel_r)
                l[uv].uv = (us0 + max(0.0, min(1.0, tx)) * (us1 - us0), vs0 + max(0.0, min(1.0, ty)) * (vs1 - vs0))
    mt = bpy.data.meshes.new(f"Tire_{x:.2f}_{y:.2f}")
    bm_t.to_mesh(mt)
    bm_t.free()
    ot = bpy.data.objects.new(f"Tire_{x:.2f}_{y:.2f}", mt)
    bpy.context.collection.objects.link(ot)
    ot.data.materials.append(get_vehicle_mat("Mat_Veh_V4_Trim", tex_paths=tex_paths))
    objs.append(ot)

    # 2. Outer Rim Barrel Lip + Recessed Inner Dish
    rim_x_out = x + side * (hw * 0.80)
    rim_x_in = x + side * (hw * 0.34)
    rim_tile = "dark_metal" if utility_steel else "alloy_rim"
    # Outer metallic rim lip ring (cylindrical tube)
    bm_r = bmesh.new()
    v_o, v_i, v_d = [], [], []
    for k in range(segs):
        a = k * (2.0 * math.pi / segs)
        ca, sa = math.cos(a), math.sin(a)
        v_o.append(bm_r.verts.new((rim_x_out, y + ca * rim_r, wheel_r + sa * rim_r)))
        v_i.append(bm_r.verts.new((rim_x_out, y + ca * (rim_r * 0.86), wheel_r + sa * (rim_r * 0.86))))
        v_d.append(bm_r.verts.new((rim_x_in,  y + ca * (rim_r * 0.82), wheel_r + sa * (rim_r * 0.82))))
    for k in range(segs):
        nk = (k + 1) % segs
        bm_r.faces.new((v_o[k], v_o[nk], v_i[nk], v_i[k]))
        bm_r.faces.new((v_i[k], v_i[nk], v_d[nk], v_d[k]))
    bmesh.ops.recalc_face_normals(bm_r, faces=bm_r.faces)
    mr = bpy.data.meshes.new(f"RimLip_{x:.2f}_{y:.2f}")
    bm_r.to_mesh(mr)
    bm_r.free()
    or_ = bpy.data.objects.new(f"RimLip_{x:.2f}_{y:.2f}", mr)
    bpy.context.collection.objects.link(or_)
    assign_mat_and_tile(or_, "Mat_Veh_V4_Trim", tex_paths=tex_paths, tile_name="alloy_rim")
    objs.append(or_)

    # 3. 5 Tapered Concave Alloy Spokes (or 6 heavy utility spokes on steel van wheels) + Center Hub
    n_spokes = 6 if utility_steel else 5
    hub_x = x + side * (hw * 0.56)
    objs.append(make_cyl_part(f"Hub_{x:.2f}_{y:.2f}", rim_r * 0.30, rim_r * 0.24, 0.055,
                              loc=(hub_x + side * 0.015, y, wheel_r), rot=(0, math.pi * 0.5, 0),
                              segs=10, tile=rim_tile, tex_paths=tex_paths))
    for k in range(n_spokes):
        a = k * (2.0 * math.pi / n_spokes) + (0.2 if utility_steel else 0.0)
        sy = y + math.cos(a) * (rim_r * 0.54)
        sz = wheel_r + math.sin(a) * (rim_r * 0.54)
        objs.append(make_bevel_box(f"Spoke_{k}_{x:.2f}_{y:.2f}",
                                   (0.036, rim_r * 0.62, 0.064 if utility_steel else 0.048),
                                   loc=(rim_x_out - side * 0.032, sy, sz), rot=(a, side * 0.14, 0),
                                   tile=rim_tile, bevel=0.0, segs=1, tex_paths=tex_paths))

    # 4. Visible Ventilated Brake Disc & Caliper behind spokes!
    disc_x = x + side * (hw * 0.16)
    objs.append(make_cyl_part(f"BrakeDisc_{x:.2f}_{y:.2f}", rim_r * 0.72, rim_r * 0.72, 0.028,
                              loc=(disc_x, y, wheel_r), rot=(0, math.pi * 0.5, 0),
                              segs=12, tile="brake_disc", tex_paths=tex_paths))
    cal_y = y + (0.14 if y < 0 else -0.14)
    objs.append(make_bevel_box(f"Caliper_{x:.2f}_{y:.2f}", (0.062, 0.09, 0.13),
                               loc=(disc_x + side * 0.01, cal_y, wheel_r + 0.04),
                               tile="dark_metal", bevel=0.0, segs=1, tex_paths=tex_paths))


# ---------------------------------------------------------------------------
# Shared Exterior Trim Details (Bumpers, Grille, Lights, Mirrors, Wipers, Plates, Exhaust)
# ---------------------------------------------------------------------------

def add_exterior_trim(objs, w, y_front, y_rear, z_bumper, z_belt,
                      wheel_r, y_fa, y_ra, mirror_y, mirror_z,
                      plate_z_f=0.45, plate_z_r=0.58, headlight_z=None, taillight_z=None,
                      mat_body="Slot_CarPaint", livery=None, body_bounds=None,
                      tex_paths=None, paint_tint=(0.30, 0.36, 0.44, 1.0),
                      skip_fl_wheel=False, utility_steel=False,
                      add_rear_wiper=False, rear_wiper_z=1.02, rear_wiper_y=None,
                      is_van=False, bullbar=False, grille_w_frac=0.46,
                      skip_rear_plate=False):
    hx = w * 0.5
    hl_z = headlight_z if headlight_z is not None else z_bumper + 0.30
    tl_z = taillight_z if taillight_z is not None else z_bumper + 0.40

    # 4 Wheels (optionally skip Front-Left for WreckedCar -> bare tilted brake rotor!)
    for sx in (-1.0, 1.0):
        for ay in (y_fa, y_ra):
            if skip_fl_wheel and sx < 0 and ay == y_fa:
                # Bare hub + brake disc exposed on ground!
                bx = sx * (hx - 0.16)
                objs.append(make_cyl_part("ExposedBrakeDisc", wheel_r * 0.46, wheel_r * 0.46, 0.032,
                                          loc=(bx, ay, wheel_r), rot=(0, math.pi * 0.5, 0),
                                          segs=14, tile="brake_disc", tex_paths=tex_paths))
                objs.append(make_cyl_part("ExposedHub", 0.085, 0.075, 0.09,
                                          loc=(bx - 0.03, ay, wheel_r), rot=(0, math.pi * 0.5, 0),
                                          segs=10, tile="dark_metal", tex_paths=tex_paths))
                objs.append(make_bevel_box("ExposedCaliper", (0.068, 0.095, 0.14),
                                           loc=(bx - 0.01, ay + 0.12, wheel_r + 0.04),
                                           tile="dark_metal", bevel=0.01, segs=1, tex_paths=tex_paths))
            else:
                add_detailed_wheel(objs, sx * (hx - 0.12), ay, wheel_r=wheel_r,
                                   tire_w=0.23 if is_van else 0.215, tex_paths=tex_paths,
                                   utility_steel=utility_steel)

    # Sculpted Front & Rear Bumpers (tapered to hug nose/tail curves!) + Lower Air Intake + Side Rocker Skirts
    objs.append(make_bevel_box("BumperFront", (w * 0.86, 0.24, 0.22),
                               (0, y_front + 0.08, z_bumper), tile="bumper_plastic", bevel=0.045, segs=2, tex_paths=tex_paths))
    objs.append(make_bevel_box("FrontIntake", (w * 0.50, 0.08, 0.10),
                               (0, y_front - 0.01, z_bumper - 0.04), tile="grille_slats", bevel=0.008, segs=1, tex_paths=tex_paths))
    objs.append(make_bevel_box("BumperRear", (w * 0.88, 0.24, 0.23),
                               (0, y_rear - 0.07, z_bumper + 0.02), tile="bumper_plastic", bevel=0.045, segs=2, tex_paths=tex_paths))
    for sx in (-1.0, 1.0):
        # Fog light bezels in lower front bumper
        objs.append(make_cyl_part(f"Fog_{sx}", 0.048, 0.048, 0.04,
                                  loc=(sx * (hx - 0.28), y_front - 0.02, z_bumper - 0.03),
                                  rot=(math.pi * 0.5, 0, 0), segs=10, tile="headlight_optic", tex_paths=tex_paths))
        # Matte lower side rocker trim between wheel arches
        objs.append(make_bevel_box(f"SideSkirt_{sx}", (0.065, max(0.8, abs(y_ra - y_fa) - wheel_r * 2.18), 0.10),
                                   (sx * (hx - 0.05), 0.5 * (y_fa + y_ra), z_bumper - 0.06),
                                   tile="bumper_plastic", bevel=0.018, segs=1, tex_paths=tex_paths))
        # Side mirrors on angled stalks
        objs.append(make_strut(f"MirrorStalk_{sx}",
                               (sx * (hx - 0.07), mirror_y, mirror_z - 0.04),
                               (sx * (hx + 0.09), mirror_y + 0.04, mirror_z + 0.02),
                               w_x=0.038, w_y=0.048, tile="dark_metal", tex_paths=tex_paths, bevel=0.006))
        objs.append(make_bevel_box(f"MirrorCap_{sx}", (0.14 if not is_van else 0.13, 0.11, 0.095 if not is_van else 0.22),
                                   (sx * (hx + 0.11), mirror_y + 0.05, mirror_z + 0.03),
                                   mat=mat_body, livery=livery, body_bounds=body_bounds,
                                   bevel=0.025, segs=2, tex_paths=tex_paths, paint_tint=paint_tint))
        # Contoured door handles (front + rear on cars)
        objs.append(make_bevel_box(f"HandleF_{sx}", (0.042, 0.16, 0.038),
                                   (sx * (hx + 0.03), mirror_y + 0.62, z_belt - 0.08),
                                   tile="dark_metal", bevel=0.010, segs=1, tex_paths=tex_paths))
        if not is_van:
            objs.append(make_bevel_box(f"HandleR_{sx}", (0.042, 0.15, 0.036),
                                       (sx * (hx + 0.03), mirror_y + 1.54, z_belt - 0.07),
                                       tile="dark_metal", bevel=0.010, segs=1, tex_paths=tex_paths))

    # Recessed Multi-Slat Radiator Grille w/ Subtle Chrome Surround Accent
    gw = w * grille_w_frac
    objs.append(make_bevel_box("GrilleFrame", (gw + 0.04, 0.06, 0.21),
                               (0, y_front + 0.025, hl_z - 0.02), tile="chrome_exhaust", bevel=0.012, segs=1, tex_paths=tex_paths))
    objs.append(make_bevel_box("GrilleCore", (gw, 0.07, 0.17),
                               (0, y_front + 0.012, hl_z - 0.02), tile="grille_slats", bevel=0.006, segs=1, tex_paths=tex_paths))

    # Contoured 3D Headlights & Wraparound Taillights (tucked cleanly into fascia corners!)
    for sx in (-1.0, 1.0):
        objs.append(make_bevel_box(f"Headlight_{sx}", (0.31, 0.12, 0.135),
                                   (sx * (hx - 0.32), y_front + 0.08, hl_z),
                                   rot=(0, 0, sx * 0.22), tile="headlight_optic", bevel=0.022, segs=1, tex_paths=tex_paths))
        objs.append(make_bevel_box(f"Taillight_{sx}", (0.34 if not is_van else 0.14, 0.13, 0.155 if not is_van else 0.32),
                                   (sx * (hx - (0.30 if not is_van else 0.14)), y_rear - 0.06, tl_z),
                                   rot=(0, 0, -sx * 0.18), tile="taillight_optic", bevel=0.022, segs=1, tex_paths=tex_paths))

    # Front Windshield Wipers (2 arms resting at cowl)
    for wx_off in (-0.30, 0.26):
        objs.append(make_bevel_box(f"WiperF_{wx_off:.2f}", (0.48, 0.024, 0.022),
                                   (wx_off, mirror_y - 0.34, z_belt + 0.03), rot=(0.1, 0, -0.08),
                                   tile="dark_metal", bevel=0.004, segs=1, tex_paths=tex_paths))
    if add_rear_wiper and rear_wiper_y is not None:
        objs.append(make_bevel_box("WiperR", (0.38, 0.024, 0.022),
                                   (0.12, rear_wiper_y, rear_wiper_z), rot=(0, 0, 0.14),
                                   tile="dark_metal", bevel=0.004, segs=1, tex_paths=tex_paths))

    # Stainless Exhaust Tailpipe at rear left
    objs.append(make_cyl_part("ExhaustTip", 0.042, 0.044, 0.28,
                              loc=(-hx + 0.36, y_rear - 0.05, z_bumper - 0.10),
                              rot=(math.pi * 0.5, 0, 0), segs=12, tile="chrome_exhaust", tex_paths=tex_paths))

    # EU-D License Plates (T_StreetSigns_DE_Atlas)
    objs.append(make_bevel_box("PlateHolderF", (0.55, 0.032, 0.135),
                               (0, y_front - 0.06, plate_z_f), tile="dark_metal", bevel=0.006, segs=1, tex_paths=tex_paths))
    pf = make_bevel_box("PlateFront", (0.52, 0.022, 0.115),
                        (0, y_front - 0.075, plate_z_f), mat="Mat_StreetSigns_DE_Atlas", bevel=0.0, tex_paths=tex_paths)
    map_plate_uv(pf, flip_x=False)
    objs.append(pf)

    if not skip_rear_plate:
        objs.append(make_bevel_box("PlateHolderR", (0.55, 0.032, 0.135),
                                   (0, y_rear + 0.06, plate_z_r), tile="dark_metal", bevel=0.006, segs=1, tex_paths=tex_paths))
        pr = make_bevel_box("PlateRear", (0.52, 0.022, 0.115),
                            (0, y_rear + 0.075, plate_z_r), mat="Mat_StreetSigns_DE_Atlas", bevel=0.0, tex_paths=tex_paths)
        map_plate_uv(pr, flip_x=True)
        objs.append(pr)

    # Optional Heavy Steel Front Bullbar / Grille Guard (Police Transporter v4!)
    if bullbar:
        by = y_front - 0.12
        for sx in (-0.42, 0.42, -0.82, 0.82):
            h_top = hl_z + 0.16 if abs(sx) < 0.5 else hl_z + 0.12
            objs.append(make_cyl_part(f"BullV_{sx:.2f}", 0.030, 0.030, h_top - (z_bumper - 0.12),
                                      loc=(sx, by, 0.5 * (h_top + z_bumper - 0.12)), segs=10,
                                      tile="dark_metal", tex_paths=tex_paths))
        for bz in (z_bumper - 0.02, hl_z - 0.06, hl_z + 0.12):
            objs.append(make_cyl_part(f"BullH_{bz:.2f}", 0.028, 0.028, w * 0.84,
                                      loc=(0, by, bz), rot=(0, math.pi * 0.5, 0), segs=10,
                                      tile="dark_metal", tex_paths=tex_paths))


def add_roof_rails(objs, x_off, y0, y1, z_roof, tex_paths):
    for sx in (-1.0, 1.0):
        rx = sx * x_off
        objs.append(make_bevel_box(f"RoofRail_{sx}", (0.045, y1 - y0, 0.038),
                                   (rx, 0.5 * (y0 + y1), z_roof + 0.085),
                                   tile="chrome_exhaust", bevel=0.012, segs=1, tex_paths=tex_paths))
        for fy in (y0 + 0.08, 0.5 * (y0 + y1), y1 - 0.08):
            objs.append(make_bevel_box(f"RailFoot_{sx}_{fy:.2f}", (0.048, 0.09, 0.075),
                                       (rx, fy, z_roof + 0.042), tile="dark_metal", bevel=0.008, segs=1, tex_paths=tex_paths))


def add_shark_antenna(objs, y, z, tex_paths):
    objs.append(make_bevel_box("SharkFin", (0.055, 0.17, 0.085),
                               (0, y, z + 0.042), rot=(-0.22, 0, 0),
                               tile="dark_metal", bevel=0.015, segs=1, tex_paths=tex_paths))


def add_blue_lightbar(objs, y, z, width=1.42, tex_paths=None):
    """Sleek modern European dual-pod emergency blue strobe lightbar w/ center speaker housing."""
    objs.append(make_bevel_box("LightbarBase", (width, 0.28, 0.065),
                               (0, y, z + 0.04), tile="dark_metal", bevel=0.015, segs=1, tex_paths=tex_paths))
    objs.append(make_bevel_box("LightbarCenter", (0.40, 0.26, 0.11),
                               (0, y, z + 0.095), tile="chrome_exhaust", bevel=0.018, segs=1, tex_paths=tex_paths))
    for sx in (-1.0, 1.0):
        objs.append(make_bevel_box(f"LightbarBlue_{sx}", (width * 0.34, 0.27, 0.12),
                                   (sx * (width * 0.32), y, z + 0.10),
                                   tile="beacon_blue", bevel=0.028, segs=2, tex_paths=tex_paths))


# ---------------------------------------------------------------------------
# Join, Edge-Split Auto-Smooth, Ground to Z=0.0, Export FBX
# ---------------------------------------------------------------------------

def finalize_vehicle_object(objs, name, apply_tilt=None):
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

    if apply_tilt is not None:
        active.rotation_euler = Euler(apply_tilt, "XYZ")
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Apply crisp 58° Edge Split modifier so curved fenders/hoods shade smoothly while hard panel edges stay crisp!
    es = active.modifiers.new("AutoSmoothSplit", type="EDGE_SPLIT")
    es.use_edge_angle = True
    es.split_angle = math.radians(58.0)
    es.use_edge_sharp = True
    bpy.ops.object.modifier_apply(modifier=es.name)

    # Ground lowest point to exact Z = 0.0
    min_z = min(v.co.z for v in active.data.vertices)
    for v in active.data.vertices:
        v.co.z -= min_z
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    return active


def export_vehicle_fbx(obj, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    fp = os.path.join(out_dir, f"{obj.name}.fbx")
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=fp,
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
    bm_chk = bmesh.new()
    bm_chk.from_mesh(obj.data)
    bmesh.ops.triangulate(bm_chk, faces=bm_chk.faces)
    tris = len(bm_chk.faces)
    bm_chk.free()
    dims = obj.dimensions
    min_z = min(v.co.z for v in obj.data.vertices)
    mats = [m.name for m in obj.data.materials if m is not None]
    fsize = os.path.getsize(fp)
    print(f"[VEH V4 EXPORT] {obj.name}.fbx | {dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}m | tris={tris} | minZ={min_z:.4f} | {fsize//1024} KB | slots={mats}", flush=True)
    return {"name": obj.name, "path": fp, "tris": tris, "dims": (dims.x, dims.y, dims.z), "min_z": min_z, "kb": fsize // 1024, "slots": mats}


# ---------------------------------------------------------------------------
# The 10 Vehicle Builders
# ---------------------------------------------------------------------------

def _arch_ys(y_front, y_rear, y_fa, y_ra, r_arch):
    """Generates clean Y-station list denser across both semicircular wheel arches."""
    raw = [y_front, y_front + 0.14, y_front + 0.36]
    for ay in (y_fa, y_ra):
        for f in (-1.0, -0.78, -0.45, 0.0, 0.45, 0.78, 1.0):
            raw.append(ay + f * r_arch)
    raw += [0.5 * (y_fa + y_ra), y_rear - 0.36, y_rear - 0.14, y_rear]
    raw = sorted(y for y in raw if y_front <= y <= y_rear)
    out = [raw[0]]
    for y in raw[1:]:
        if y - out[-1] > 0.035:
            out.append(y)
    return out


def build_hatchback_scene(tex_paths, ajar=False, wrecked=False, paint_tint=(0.24, 0.36, 0.48, 1.0)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    objs = []
    w = 1.80
    yf, yr = -2.06, 2.06
    y_fa, y_ra = -1.28, 1.24
    wr = 0.32
    bb = (0.24, 1.48, yf, yr)
    belt_pts = [(yf, 0.62), (-1.78, 0.80), (-1.06, 0.90), (1.72, 0.94), (yr, 0.84)]
    ys = _arch_ys(yf, yr, y_fa, y_ra, wr + 0.065)

    def wreck_buckle(px, py, pz):
        # Asymmetric front-left crash crumple!
        if py < -1.15:
            t = (-1.15 - py) / (abs(yf) - 1.15)
            side_w = max(0.0, (0.55 - px) / 1.45)
            py += 0.30 * (t ** 1.4) * (0.45 + 0.55 * side_w)
            px += 0.08 * t * side_w
            if pz > 0.55:
                pz -= 0.11 * t * side_w
        return (px, py, pz)

    build_sculpted_lower_hull(objs, "BodyLower", ys, belt_pts, sill_z=0.25, width=w,
                              y_fa=y_fa, y_ra=y_ra, wheel_r=wr, arch_clearance=0.065,
                              nose_taper=0.24, tail_taper=0.18, body_bounds=bb,
                              tex_paths=tex_paths, paint_tint=paint_tint,
                              skip_hood_front=wrecked, y_front=yf, y_rear=yr,
                              buckle_fn=wreck_buckle if wrecked else None)

    if wrecked:
        # Dark crumpled engine-bay radiator core + dramatically buckled folded hood!
        objs.append(make_bevel_box("EngineBayVoid", (1.28, 0.92, 0.32),
                                   (0.0, -1.42, 0.62), tile="underbody_rust", bevel=0.02, segs=1, tex_paths=tex_paths))
        objs.append(make_bevel_box("RadiatorCore", (0.86, 0.08, 0.28),
                                   (-0.04, -1.78, 0.62), rot=(0.18, 0.08, 0.16),
                                   tile="grille_slats", bevel=0.01, segs=1, tex_paths=tex_paths))
        # Buckled hood folded upward in two hinged sections (V-crease!)
        objs.append(make_bevel_box("HoodRearBuckle", (1.36, 0.50, 0.045),
                                   (-0.02, -1.24, 0.98), rot=(0.40, -0.06, 0.04),
                                   mat="Slot_CarPaint", body_bounds=bb, bevel=0.012, segs=1,
                                   tex_paths=tex_paths, paint_tint=paint_tint))
        objs.append(make_bevel_box("HoodFrontBuckle", (1.28, 0.48, 0.045),
                                   (-0.06, -1.62, 0.96), rot=(-0.44, 0.09, -0.06),
                                   mat="Slot_CarPaint", body_bounds=bb, bevel=0.012, segs=1,
                                   tex_paths=tex_paths, paint_tint=paint_tint))

    build_hollow_greenhouse(objs, y_front_bot=-1.04, y_front_top=-0.42, y_rear_top=1.22, y_rear_bot=1.84,
                            z_belt=0.90, z_roof=1.45, w_belt=w - 0.12, tumblehome=0.28,
                            b_pillar_y=0.24, body_bounds=bb, tex_paths=tex_paths, paint_tint=paint_tint,
                            skip_left_front_glass=ajar, skip_rear_glass=ajar, include_rear_bench=True)

    # Ajar Hatchback: REAL swung-open driver door (-X, 38°) w/ inner card + frame + glass,
    # AND propped-open rear tailgate (~34°) w/ hydraulic gas struts & dark visible trunk bay!
    if ajar:
        # Hinged at front (-0.78), closed door extends along +Y.
        # Right-hand +Z rotation by +42 deg swings (0, +Y) OUTWARD toward -X!
        hx_d = (w - 0.12) * 0.5
        hinge = Vector((-hx_d + 0.02, -0.78, 0.58))
        ang_d = math.radians(42.0)
        rot_d = Matrix.Rotation(ang_d, 3, "Z")

        def place_door_part(name, local_pos, size, mat="Slot_CarPaint", tile=None, bb_use=bb):
            wp = hinge + rot_d @ Vector(local_pos)
            o = make_bevel_box(name, size, loc=wp, rot=(0, 0, ang_d), mat=mat, tile=tile,
                               body_bounds=bb_use, bevel=0.014, segs=1, tex_paths=tex_paths, paint_tint=paint_tint)
            objs.append(o)

        # Outer door skin + inner upholstered card + armrest
        place_door_part("OpenDoorSkin",   (0.0, 0.50, 0.02), (0.045, 0.98, 0.62), mat="Slot_CarPaint")
        place_door_part("OpenDoorCard",   (0.042, 0.50, 0.01), (0.040, 0.94, 0.58), mat="Mat_Veh_V4_Trim", tile="interior_dash", bb_use=None)
        place_door_part("OpenDoorArm",    (0.075, 0.44, -0.02), (0.06, 0.42, 0.06), mat="Mat_Veh_V4_Trim", tile="interior_fabric", bb_use=None)
        place_door_part("OpenDoorFrameF", (0.01, 0.18, 0.56), (0.042, 0.055, 0.50), mat="Mat_Veh_V4_Trim", tile="dark_metal", bb_use=None)
        place_door_part("OpenDoorFrameR", (0.01, 0.96, 0.56), (0.042, 0.065, 0.50), mat="Mat_Veh_V4_Trim", tile="dark_metal", bb_use=None)
        place_door_part("OpenDoorFrameT", (0.03, 0.57, 0.80), (0.042, 0.82, 0.050), mat="Slot_CarPaint")
        place_door_part("OpenDoorGlass",  (0.015, 0.57, 0.55), (0.018, 0.74, 0.46), mat="Mat_VehicleGlass_Dark", bb_use=None)

        # Propped-open rear hatchback tailgate (+X right-hand rotation +56 deg lifts rear UP!)
        th = Vector((0.0, 1.24, 1.43))
        t_ang = math.radians(56.0)
        rot_t = Matrix.Rotation(t_ang, 3, "X")
        for n_p, lp, sz, mp, tp in [
            ("TailgateFrame", (0.0, 0.42, -0.26), (1.32, 0.72, 0.055), "Slot_CarPaint", None),
            ("TailgateGlass", (0.0, 0.36, -0.24), (1.08, 0.44, 0.022), "Mat_VehicleGlass_Dark", None),
            ("TailgateInner", (0.0, 0.56, -0.32), (1.24, 0.30, 0.045), "Mat_Veh_V4_Trim", "interior_dash"),
        ]:
            wp = th + rot_t @ Vector(lp)
            objs.append(make_bevel_box(n_p, sz, loc=wp, rot=(t_ang, 0, 0), mat=mp, tile=tp,
                                       body_bounds=bb if mp == "Slot_CarPaint" else None,
                                       bevel=0.014, segs=1, tex_paths=tex_paths, paint_tint=paint_tint))
        # Hydraulic gas struts + visible dark cargo trunk floor
        for sx in (-0.56, 0.56):
            objs.append(make_strut(f"GasStrut_{sx}", (sx, 1.72, 0.96),
                                   th + rot_t @ Vector((sx, 0.38, -0.28)),
                                   w_x=0.018, w_y=0.018, tile="dark_metal", tex_paths=tex_paths, bevel=0.002))
        objs.append(make_bevel_box("TrunkFloor", (1.28, 0.72, 0.045), (0, 1.56, 0.66),
                                   tile="cargo_floor", bevel=0.01, segs=1, tex_paths=tex_paths))

    add_exterior_trim(objs, w, yf if not wrecked else yf + 0.14, yr, z_bumper=0.38, z_belt=0.90,
                      wheel_r=wr, y_fa=y_fa, y_ra=y_ra, mirror_y=-0.68, mirror_z=0.96,
                      body_bounds=bb, tex_paths=tex_paths, paint_tint=paint_tint,
                      skip_fl_wheel=wrecked, add_rear_wiper=not ajar,
                      rear_wiper_y=1.78, rear_wiper_z=1.02)
    add_shark_antenna(objs, 0.88, 1.46, tex_paths)

    if wrecked:
        name = "Prop_Veh_WreckedCar_V4"
        # +X pitch lifts +Y (rear) & drops -Y (front) DOWN onto asphalt; -Y roll drops -X (missing FL wheel) DOWN!
        tilt = (math.radians(4.8), math.radians(-6.8), 0.0)
    elif ajar:
        name = "Prop_Veh_Hatchback_V3_Ajar"
        tilt = None
    else:
        name = "Prop_Veh_Hatchback_V3"
        tilt = None
    return finalize_vehicle_object(objs, name, apply_tilt=tilt)


def build_sedan_scene(tex_paths, paint_tint=(0.46, 0.16, 0.14, 1.0)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    objs = []
    w = 1.84
    yf, yr = -2.32, 2.32
    y_fa, y_ra = -1.42, 1.36
    wr = 0.33
    bb = (0.24, 1.46, yf, yr)
    belt_pts = [(yf, 0.60), (-2.00, 0.78), (-1.06, 0.89), (1.52, 0.92), (2.22, 0.90), (yr, 0.72)]
    ys = _arch_ys(yf, yr, y_fa, y_ra, wr + 0.065)
    build_sculpted_lower_hull(objs, "BodyLower", ys, belt_pts, sill_z=0.24, width=w,
                              y_fa=y_fa, y_ra=y_ra, wheel_r=wr, arch_clearance=0.065,
                              nose_taper=0.24, tail_taper=0.20, body_bounds=bb,
                              tex_paths=tex_paths, paint_tint=paint_tint, y_front=yf, y_rear=yr)
    build_hollow_greenhouse(objs, y_front_bot=-1.02, y_front_top=-0.34, y_rear_top=0.88, y_rear_bot=1.58,
                            z_belt=0.89, z_roof=1.43, w_belt=w - 0.12, tumblehome=0.28,
                            b_pillar_y=0.16, body_bounds=bb, tex_paths=tex_paths, paint_tint=paint_tint)
    add_exterior_trim(objs, w, yf, yr, z_bumper=0.38, z_belt=0.90, wheel_r=wr,
                      y_fa=y_fa, y_ra=y_ra, mirror_y=-0.72, mirror_z=0.96,
                      body_bounds=bb, tex_paths=tex_paths, paint_tint=paint_tint, grille_w_frac=0.50)
    add_shark_antenna(objs, 0.60, 1.44, tex_paths)
    return finalize_vehicle_object(objs, "Prop_Veh_Sedan_V3")


def build_kombi_scene(tex_paths, paint_tint=(0.24, 0.30, 0.25, 1.0)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    objs = []
    w = 1.84
    yf, yr = -2.38, 2.38
    y_fa, y_ra = -1.46, 1.42
    wr = 0.33
    bb = (0.24, 1.50, yf, yr)
    belt_pts = [(yf, 0.62), (-2.02, 0.80), (-1.06, 0.90), (2.18, 0.94), (yr, 0.86)]
    ys = _arch_ys(yf, yr, y_fa, y_ra, wr + 0.065)
    build_sculpted_lower_hull(objs, "BodyLower", ys, belt_pts, sill_z=0.24, width=w,
                              y_fa=y_fa, y_ra=y_ra, wheel_r=wr, arch_clearance=0.065,
                              nose_taper=0.23, tail_taper=0.16, body_bounds=bb,
                              tex_paths=tex_paths, paint_tint=paint_tint, y_front=yf, y_rear=yr)
    build_hollow_greenhouse(objs, y_front_bot=-1.04, y_front_top=-0.36, y_rear_top=1.80, y_rear_bot=2.26,
                            z_belt=0.90, z_roof=1.46, w_belt=w - 0.12, tumblehome=0.26,
                            b_pillar_y=0.14, d_pillar_y=1.10, body_bounds=bb,
                            tex_paths=tex_paths, paint_tint=paint_tint)
    add_roof_rails(objs, 0.56, -0.18, 1.66, 1.47, tex_paths)
    add_shark_antenna(objs, 1.50, 1.47, tex_paths)
    add_exterior_trim(objs, w, yf, yr, z_bumper=0.38, z_belt=0.91, wheel_r=wr,
                      y_fa=y_fa, y_ra=y_ra, mirror_y=-0.72, mirror_z=0.97,
                      body_bounds=bb, tex_paths=tex_paths, paint_tint=paint_tint,
                      add_rear_wiper=True, rear_wiper_y=2.22, rear_wiper_z=1.04)
    return finalize_vehicle_object(objs, "Prop_Veh_Kombi_V3")


def build_suv_scene(tex_paths, paint_tint=(0.48, 0.46, 0.40, 1.0)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    objs = []
    w = 1.94
    yf, yr = -2.26, 2.26
    y_fa, y_ra = -1.38, 1.34
    wr = 0.39
    bb = (0.30, 1.74, yf, yr)
    belt_pts = [(yf, 0.74), (-1.94, 0.96), (-1.04, 1.05), (2.06, 1.08), (yr, 0.96)]
    ys = _arch_ys(yf, yr, y_fa, y_ra, wr + 0.072)
    build_sculpted_lower_hull(objs, "BodyLower", ys, belt_pts, sill_z=0.32, width=w,
                              y_fa=y_fa, y_ra=y_ra, wheel_r=wr, arch_clearance=0.072,
                              nose_taper=0.22, tail_taper=0.16, flare_thick=0.052,
                              body_bounds=bb, tex_paths=tex_paths, paint_tint=paint_tint,
                              y_front=yf, y_rear=yr)
    build_hollow_greenhouse(objs, y_front_bot=-1.00, y_front_top=-0.42, y_rear_top=1.70, y_rear_bot=2.16,
                            z_belt=1.05, z_roof=1.69, w_belt=w - 0.14, tumblehome=0.26,
                            b_pillar_y=0.18, d_pillar_y=1.10, body_bounds=bb,
                            tex_paths=tex_paths, paint_tint=paint_tint)
    add_roof_rails(objs, 0.62, -0.22, 1.56, 1.70, tex_paths)
    add_shark_antenna(objs, 1.40, 1.70, tex_paths)
    add_exterior_trim(objs, w, yf, yr, z_bumper=0.46, z_belt=1.05, wheel_r=wr,
                      y_fa=y_fa, y_ra=y_ra, mirror_y=-0.68, mirror_z=1.12,
                      plate_z_f=0.52, plate_z_r=0.68, headlight_z=0.84, taillight_z=0.90,
                      body_bounds=bb, tex_paths=tex_paths, paint_tint=paint_tint,
                      add_rear_wiper=True, rear_wiper_y=2.14, rear_wiper_z=1.20)
    return finalize_vehicle_object(objs, "Prop_Veh_SUV_V3")


def build_van_scene(tex_paths, open_doors=False, police=False, paint_tint=(0.76, 0.77, 0.75, 1.0)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    objs = []
    w = 2.06 if police else 2.04
    yf, yr = -2.62, 2.62
    y_fa, y_ra = -1.68, 1.56
    wr = 0.37
    z_roof = 2.40 if police else 2.38
    mat_b = "Mat_CarBodySilver" if police else "Slot_CarPaint"
    liv_b = "base" if police else None
    bb = None if police else (0.30, z_roof, yf, yr)

    # Lower nose + sill + wheel-arched side flanks (authentic Mercedes Sprinter / VW Crafter proportions!)
    belt_pts = [(yf, 0.86), (-2.12, 1.28), (-1.45, 1.32), (yr, 1.32)]
    ys = _arch_ys(yf, yr, y_fa, y_ra, wr + 0.070)
    build_sculpted_lower_hull(objs, "VanLower", ys, belt_pts, sill_z=0.32, width=w,
                              y_fa=y_fa, y_ra=y_ra, wheel_r=wr, arch_clearance=0.070,
                              nose_taper=0.22, tail_taper=0.06, shoulder_in=0.05, belly_out=0.045,
                              mat=mat_b, livery=liv_b, body_bounds=bb,
                              tex_paths=tex_paths, paint_tint=paint_tint, y_front=yf, y_rear=yr)

    # Front cab hollow greenhouse (realistic ~0.78m windshield height + painted aerodynamic roof header brow!)
    ws_top_z = 2.12
    build_hollow_greenhouse(objs, y_front_bot=-2.10, y_front_top=-1.44, y_rear_top=-0.46, y_rear_bot=-0.46,
                            z_belt=1.30, z_roof=ws_top_z, w_belt=w - 0.06, tumblehome=0.22,
                            b_pillar_y=-0.90, mat_body=mat_b, livery=liv_b, body_bounds=bb,
                            tex_paths=tex_paths, paint_tint=paint_tint,
                            include_rear_bench=False, bulkhead_y=-0.46,
                            side_glass_solid_rear=True, roof_crown_z=0.04)
    # Seamless flush Sprinter forehead brow curving from windshield header directly into high cargo roof!
    objs.append(make_bevel_box("CabRoofBrow", (w - 0.10, 1.08, 0.28),
                               (0, -0.88, 2.16), rot=(0.18, 0, 0),
                               mat=mat_b, livery=liv_b, body_bounds=bb,
                               bevel=0.055, segs=2, tex_paths=tex_paths, paint_tint=paint_tint))

    # Cargo box upper body (closed OR real hollow interior with wide-open rear barn doors!)
    cargo_y0, cargo_y1 = -0.50, yr
    cargo_h = z_roof - 1.22
    cargo_zc = 1.22 + cargo_h * 0.5
    if open_doors:
        # Hollow cargo bay: floor, left/right walls, roof cap, structural interior ribs!
        objs.append(make_bevel_box("CargoFloor", (w - 0.14, cargo_y1 - cargo_y0, 0.08),
                                   (0, 0.5 * (cargo_y0 + cargo_y1), 0.56), tile="cargo_floor", bevel=0.01, segs=1, tex_paths=tex_paths))
        for sx in (-1.0, 1.0):
            objs.append(make_bevel_box(f"CargoWall_{sx}", (0.10, cargo_y1 - cargo_y0, cargo_h),
                                       (sx * (w * 0.5 - 0.08), 0.5 * (cargo_y0 + cargo_y1), cargo_zc),
                                       mat=mat_b, livery=liv_b, body_bounds=bb,
                                       bevel=0.025, segs=2, tex_paths=tex_paths, paint_tint=paint_tint))
        objs.append(make_bevel_box("CargoRoof", (w - 0.08, cargo_y1 - cargo_y0, 0.10),
                                   (0, 0.5 * (cargo_y0 + cargo_y1), z_roof - 0.05),
                                   mat=mat_b, livery=liv_b, body_bounds=bb,
                                   bevel=0.035, segs=2, tex_paths=tex_paths, paint_tint=paint_tint))
        # Dark interior floor ribs + bulkhead face
        for rx_y in (0.1, 0.85, 1.65, 2.35):
            objs.append(make_bevel_box(f"CargoRib_{rx_y:.1f}", (w - 0.24, 0.06, 0.045),
                                       (0, rx_y, z_roof - 0.11), tile="dark_metal", bevel=0.008, segs=1, tex_paths=tex_paths))
        # Wide-open rear barn doors swung cleanly BEHIND the van (+Z right-hand rule):
        # Left (sx=-1) extends +X closed -> +122 deg swings to (-X, +Y)!
        # Right (sx=+1) extends -X closed -> -134 deg swings to (+X, +Y)!
        for sx, open_deg in ((-1.0, 122.0), (1.0, -134.0)):
            hinge = Vector((sx * (w * 0.5 - 0.06), yr - 0.04, 1.44))
            ang = math.radians(open_deg)
            rm = Matrix.Rotation(ang, 3, "Z")
            dw = (w - 0.16) * 0.5
            wp = hinge + rm @ Vector((-sx * dw * 0.5, 0.0, 0.0))
            objs.append(make_bevel_box(f"BarnDoor_{sx}", (dw, 0.065, cargo_h + 0.54),
                                       loc=wp, rot=(0, 0, ang), mat=mat_b, body_bounds=bb,
                                       bevel=0.016, segs=1, tex_paths=tex_paths, paint_tint=paint_tint))
            wi = hinge + rm @ Vector((-sx * dw * 0.5, -0.04, -0.04))
            objs.append(make_bevel_box(f"BarnInner_{sx}", (dw - 0.10, 0.03, cargo_h + 0.34),
                                       loc=wi, rot=(0, 0, ang), tile="interior_dash",
                                       bevel=0.008, segs=1, tex_paths=tex_paths))
    else:
        objs.append(make_bevel_box("CargoBody", (w - 0.04, cargo_y1 - cargo_y0, cargo_h),
                                   (0, 0.5 * (cargo_y0 + cargo_y1), cargo_zc),
                                   mat=mat_b, livery=liv_b, body_bounds=bb,
                                   bevel=0.055, segs=2, tex_paths=tex_paths, paint_tint=paint_tint))
        # Rear double door rubber seam + door handles
        objs.append(make_bevel_box("RearDoorSeam", (0.035, 0.04, 1.76), (0.0, yr + 0.01, 1.42),
                                   tile="dark_metal", bevel=0.006, segs=1, tex_paths=tex_paths))
        objs.append(make_bevel_box("RearDoorHandle", (0.06, 0.06, 0.18), (0.14, yr + 0.025, 1.15),
                                   tile="dark_metal", bevel=0.01, segs=1, tex_paths=tex_paths))

    # Side molding rub strips + sliding door track rail
    for sx in (-1.0, 1.0):
        objs.append(make_bevel_box(f"SideRub_{sx}", (0.055, 3.85, 0.14),
                                   (sx * (w * 0.5 - 0.01), 0.38, 0.72),
                                   tile="bumper_plastic", bevel=0.014, segs=1, tex_paths=tex_paths))
    objs.append(make_bevel_box("SlideTrackR", (0.045, 1.45, 0.045),
                               (w * 0.5 + 0.005, 0.55, 1.38), tile="dark_metal", bevel=0.008, segs=1, tex_paths=tex_paths))

    # Police / Quarantine Transporter special equipment & livery stripes!
    if police:
        # Polizei-Blau RAL-5017 wrap stripe & hood accent
        for sx in (-1.0, 1.0):
            objs.append(make_bevel_box(f"PolStripe_{sx}", (0.035, 4.35, 0.42),
                                       (sx * (w * 0.5 + 0.002), 0.28, 1.04),
                                       mat="Mat_CarBodyPoliceBlue", livery="stripe", tex_paths=tex_paths, bevel=0.008, segs=1))
            # Crew window w/ protective steel security grille!
            objs.append(make_bevel_box(f"PolCrewWin_{sx}", (0.04, 1.25, 0.56),
                                       (sx * (w * 0.5 - 0.005), 0.18, 1.72),
                                       mat="Mat_VehicleGlass_Dark", tex_paths=tex_paths, bevel=0.008, segs=1))
            for gi in range(5):
                objs.append(make_bevel_box(f"PolGrille_{sx}_{gi}", (0.055, 0.024, 0.58),
                                           (sx * (w * 0.5 + 0.016), -0.34 + gi * 0.26, 1.72),
                                           tile="dark_metal", bevel=0.004, segs=1, tex_paths=tex_paths))
            objs.append(make_bevel_box(f"PolBadge_{sx}", (0.032, 0.62, 0.56),
                                       (sx * (w * 0.5 + 0.005), 1.65, 1.72),
                                       mat="Mat_CarBodyPoliceBlue", livery="emblem", tex_paths=tex_paths, bevel=0.006, segs=1))
        objs.append(make_bevel_box("PolHoodStripe", (w - 0.36, 0.62, 0.05),
                                   (0, -2.32, 1.12), rot=(0.48, 0, 0),
                                   mat="Mat_CarBodyPoliceBlue", livery="stripe", tex_paths=tex_paths, bevel=0.008, segs=1))
        objs.append(make_bevel_box("PolRearStripe", (w - 0.10, 0.04, 0.42),
                                   (0, yr + 0.01, 1.04),
                                   mat="Mat_CarBodyPoliceBlue", livery="stripe", tex_paths=tex_paths, bevel=0.008, segs=1))
        # Roof blue emergency lightbar + compact tactical radio antenna + rear step bumper
        add_blue_lightbar(objs, -1.04, z_roof - 0.04, width=1.48, tex_paths=tex_paths)
        objs.append(make_cyl_part("PolAntenna", 0.012, 0.006, 0.24,
                                  loc=(0.35, 1.85, z_roof + 0.12), segs=6, tile="dark_metal", tex_paths=tex_paths))
        objs.append(make_bevel_box("PolRearStep", (1.92, 0.26, 0.09), (0, yr + 0.16, 0.42),
                                   tile="chrome_exhaust", bevel=0.014, segs=1, tex_paths=tex_paths))

    # Rear loading step on open van too
    if open_doors:
        objs.append(make_bevel_box("OpenVanStep", (1.90, 0.24, 0.08), (0, yr + 0.14, 0.42),
                                   tile="chrome_exhaust", bevel=0.014, segs=1, tex_paths=tex_paths))

    add_exterior_trim(objs, w, yf, yr, z_bumper=0.44, z_belt=1.22, wheel_r=wr,
                      y_fa=y_fa, y_ra=y_ra, mirror_y=-1.48, mirror_z=1.38,
                      plate_z_f=0.48, plate_z_r=0.64, headlight_z=0.86, taillight_z=0.92,
                      mat_body=mat_b, livery=liv_b, body_bounds=bb,
                      tex_paths=tex_paths, paint_tint=paint_tint,
                      utility_steel=True, is_van=True, bullbar=police,
                      grille_w_frac=0.52, skip_rear_plate=open_doors)

    name = "Prop_Veh_PoliceTransporter_V4" if police else (
        "Prop_Veh_DeliveryVan_Open_V4" if open_doors else "Prop_Veh_DeliveryVan_V3"
    )
    return finalize_vehicle_object(objs, name)


def build_ambulance_rtw_scene(tex_paths):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    objs = []
    w_cab = 2.04
    w_box = 2.14
    yf, yr = -2.72, 2.74
    y_fa, y_ra = -1.76, 1.56
    wr = 0.38

    # Sculpted Sprinter cab (realistic ~0.78m windshield + painted forehead brow fairing into Kofferaufbau!)
    cab_belt = [(yf, 0.88), (-2.20, 1.30), (-1.52, 1.34), (-0.54, 1.34), (yr - 0.10, 1.34)]
    ys = _arch_ys(yf, yr - 0.10, y_fa, y_ra, wr + 0.072)
    build_sculpted_lower_hull(objs, "RTW_CabLower", ys, cab_belt, sill_z=0.34, width=w_cab,
                              y_fa=y_fa, y_ra=y_ra, wheel_r=wr, arch_clearance=0.072,
                              nose_taper=0.22, tail_taper=0.04, shoulder_in=0.05, belly_out=0.04,
                              mat="Mat_CarBodyWhite", livery="base", tex_paths=tex_paths,
                              y_front=yf, y_rear=yr - 0.10)
    build_hollow_greenhouse(objs, y_front_bot=-2.18, y_front_top=-1.50, y_rear_top=-0.58, y_rear_bot=-0.58,
                            z_belt=1.32, z_roof=2.14, w_belt=w_cab - 0.06, tumblehome=0.22,
                            b_pillar_y=-0.98, mat_body="Mat_CarBodyWhite", livery="base",
                            tex_paths=tex_paths, include_rear_bench=False, bulkhead_y=-0.58,
                            side_glass_solid_rear=True, roof_crown_z=0.04)
    objs.append(make_bevel_box("RTW_CabBrow", (w_cab - 0.10, 1.02, 0.28),
                               (0, -0.94, 2.18), rot=(0.18, 0, 0),
                               mat="Mat_CarBodyWhite", livery="base", bevel=0.05, segs=2, tex_paths=tex_paths))

    # Kofferaufbau patient module (beveled insulated box body + aero roof fairing!)
    objs.append(make_bevel_box("RTW_Box", (w_box, 3.36, 2.08),
                               (0, 1.08, 1.60), mat="Mat_CarBodyWhite", livery="base",
                               bevel=0.06, segs=2, tex_paths=tex_paths))
    objs.append(make_bevel_box("RTW_AeroFairing", (w_box - 0.12, 0.56, 0.34),
                               (0, -0.78, 2.48), rot=(0.45, 0, 0),
                               mat="Mat_CarBodyWhite", livery="base", bevel=0.04, segs=2, tex_paths=tex_paths))
    # Rescue-red high-vis stripe + hood chevron
    for sx in (-1.0, 1.0):
        objs.append(make_bevel_box(f"RTW_StripeS_{sx}", (0.035, 3.38, 0.40),
                                   (sx * (w_box * 0.5 + 0.002), 1.08, 1.18),
                                   mat="Mat_CarBodyRescueRed", livery="stripe", tex_paths=tex_paths, bevel=0.008, segs=1))
        # Side roll-up equipment compartment doors (mapped to T_Veh_V4_RTW panel tile!)
        for cy_c in (0.12, 2.08):
            objs.append(make_bevel_box(f"RTW_Locker_{sx}_{cy_c:.1f}", (0.04, 0.78, 0.92),
                                       (sx * (w_box * 0.5 + 0.004), cy_c, 0.98),
                                       mat="Mat_CarBodyWhite", livery="panel", tex_paths=tex_paths, bevel=0.010, segs=1))
        # Frosted medical window + Crisp Red Cross emblem
        objs.append(make_bevel_box(f"RTW_Win_{sx}", (0.04, 0.88, 0.54),
                                   (sx * (w_box * 0.5 + 0.008), 0.38, 1.94),
                                   mat="Mat_VehicleGlass_Dark", tex_paths=tex_paths, bevel=0.008, segs=1))
        objs.append(make_bevel_box(f"RTW_Cross_{sx}", (0.032, 0.76, 0.76),
                                   (sx * (w_box * 0.5 + 0.006), 1.66, 1.96),
                                   mat="Mat_CarBodyRescueRed", livery="emblem", tex_paths=tex_paths, bevel=0.006, segs=1))
        # Rear roof corner amber/blue pods
        objs.append(make_bevel_box(f"RTW_RearPod_{sx}", (0.20, 0.14, 0.13),
                                   (sx * 0.84, yr + 0.02, 2.54), tile="beacon_blue",
                                   bevel=0.022, segs=2, tex_paths=tex_paths))

    objs.append(make_bevel_box("RTW_HoodStripe", (w_cab - 0.36, 0.58, 0.05),
                               (0, -2.40, 1.15), rot=(0.45, 0, 0),
                               mat="Mat_CarBodyRescueRed", livery="stripe", tex_paths=tex_paths, bevel=0.008, segs=1))
    objs.append(make_bevel_box("RTW_RearStripe", (w_box - 0.06, 0.04, 0.40),
                               (0, yr + 0.02, 1.18),
                               mat="Mat_CarBodyRescueRed", livery="stripe", tex_paths=tex_paths, bevel=0.008, segs=1))
    objs.append(make_bevel_box("RTW_RearCross", (0.76, 0.034, 0.76),
                               (0, yr + 0.025, 1.96),
                               mat="Mat_CarBodyRescueRed", livery="emblem", tex_paths=tex_paths, bevel=0.006, segs=1))
    objs.append(make_bevel_box("RTW_RearSeam", (0.038, 0.04, 1.88), (0, yr + 0.02, 1.56),
                               tile="dark_metal", bevel=0.006, segs=1, tex_paths=tex_paths))
    objs.append(make_bevel_box("RTW_RearStep", (1.96, 0.30, 0.11), (0, yr + 0.16, 0.42),
                               tile="chrome_exhaust", bevel=0.016, segs=1, tex_paths=tex_paths))
    # Rear stainless grab bars
    for sx in (-0.98, 0.98):
        objs.append(make_cyl_part(f"RTW_Grab_{sx}", 0.018, 0.018, 0.85,
                                  loc=(sx, yr + 0.08, 1.18), segs=8, tile="chrome_exhaust", tex_paths=tex_paths))

    # Front aero blue emergency lightbar!
    add_blue_lightbar(objs, -1.26, 2.50, width=1.62, tex_paths=tex_paths)

    add_exterior_trim(objs, w_cab, yf, yr, z_bumper=0.45, z_belt=1.24, wheel_r=wr,
                      y_fa=y_fa, y_ra=y_ra, mirror_y=-1.52, mirror_z=1.40,
                      plate_z_f=0.50, plate_z_r=0.70, headlight_z=0.88, taillight_z=0.90,
                      mat_body="Mat_CarBodyWhite", livery="base", tex_paths=tex_paths,
                      utility_steel=True, is_van=True, grille_w_frac=0.52)
    return finalize_vehicle_object(objs, "Prop_Veh_AmbulanceRTW_V3")


# ---------------------------------------------------------------------------
# Cycles Look-Dev Showcase Sheet (4x3 Grid = 10 Vehicles + Rear + Close-Up!)
# ---------------------------------------------------------------------------

def render_vehicle_lookdev(tex_paths, out_path, samples=22):
    shots = [
        {"label": "1. HATCHBACK V3 (3/4 FRONT)", "load_fn": lambda: build_hatchback_scene(tex_paths, paint_tint=(0.22, 0.34, 0.46, 1.0)),
         "cam_loc": (-4.4, -4.6, 1.75), "cam_tgt": (0.0, 0.0, 0.72), "studio_scale": 3.4},
        {"label": "2. HATCHBACK AJAR (DOOR+TRUNK)", "load_fn": lambda: build_hatchback_scene(tex_paths, ajar=True, paint_tint=(0.28, 0.42, 0.34, 1.0)),
         "cam_loc": (-4.5, 4.1, 1.95), "cam_tgt": (-0.25, 0.20, 0.80), "studio_scale": 3.6},
        {"label": "3. SEDAN V3 (3/4 FRONT)", "load_fn": lambda: build_sedan_scene(tex_paths, paint_tint=(0.48, 0.14, 0.14, 1.0)),
         "cam_loc": (-4.7, -4.9, 1.72), "cam_tgt": (0.0, 0.0, 0.72), "studio_scale": 3.6},
        {"label": "4. KOMBI V3 (3/4 FRONT)", "load_fn": lambda: build_kombi_scene(tex_paths, paint_tint=(0.24, 0.32, 0.25, 1.0)),
         "cam_loc": (-4.8, -5.0, 1.78), "cam_tgt": (0.0, 0.1, 0.74), "studio_scale": 3.8},

        {"label": "5. SUV V3 (3/4 FRONT)", "load_fn": lambda: build_suv_scene(tex_paths, paint_tint=(0.50, 0.47, 0.40, 1.0)),
         "cam_loc": (-4.7, -4.8, 1.95), "cam_tgt": (0.0, 0.0, 0.85), "studio_scale": 3.8},
        {"label": "6. DELIVERY VAN V3", "load_fn": lambda: build_van_scene(tex_paths, open_doors=False, paint_tint=(0.74, 0.74, 0.71, 1.0)),
         "cam_loc": (-5.5, -5.6, 2.25), "cam_tgt": (0.0, 0.1, 1.15), "studio_scale": 4.4},
        {"label": "7. VAN OPEN V4 (3/4 REAR)", "load_fn": lambda: build_van_scene(tex_paths, open_doors=True, paint_tint=(0.68, 0.70, 0.68, 1.0)),
         "cam_loc": (-5.2, 5.8, 2.20), "cam_tgt": (0.0, 1.0, 1.12), "studio_scale": 4.4},
        {"label": "8. AMBULANCE RTW V3", "load_fn": lambda: build_ambulance_rtw_scene(tex_paths),
         "cam_loc": (-5.8, -5.8, 2.40), "cam_tgt": (0.0, 0.15, 1.28), "studio_scale": 4.6},

        {"label": "9. POLICE TRANSPORTER V4", "load_fn": lambda: build_van_scene(tex_paths, police=True),
         "cam_loc": (-5.5, -5.6, 2.28), "cam_tgt": (0.0, 0.05, 1.18), "studio_scale": 4.4},
        {"label": "10. WRECKED CAR V4 (CRASH)", "load_fn": lambda: build_hatchback_scene(tex_paths, wrecked=True, paint_tint=(0.36, 0.28, 0.22, 1.0)),
         "cam_loc": (-4.1, -4.1, 1.50), "cam_tgt": (-0.15, -0.55, 0.62), "studio_scale": 3.4},
        {"label": "REAR 3/4: KOMBI & PLATES", "load_fn": lambda: build_kombi_scene(tex_paths, paint_tint=(0.24, 0.32, 0.25, 1.0)),
         "cam_loc": (4.4, 4.9, 1.68), "cam_tgt": (0.0, 0.4, 0.74), "studio_scale": 3.8},
        {"label": "CLOSE-UP: WHEEL/LIGHT/CABIN", "load_fn": lambda: build_hatchback_scene(tex_paths, paint_tint=(0.22, 0.34, 0.46, 1.0)),
         "cam_loc": (-2.45, -2.55, 0.92), "cam_tgt": (-0.62, -1.22, 0.56), "lens": 55.0, "studio_scale": 2.8},
    ]
    return baker.render_lookdev_grid(shots, out_path, cols=4, rows=3, out_w=2048, out_h=1280, samples=samples,
                                     header_title="ZSE PIPELINE V4  -  VEHICLES LOOK-DEV (CYCLES 2K PBR)")


# ---------------------------------------------------------------------------
# Main CLI
# ---------------------------------------------------------------------------

def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="ZSE Vehicles v4 Builder & Cycles Baker")
    parser.add_argument("--all", action="store_true", help="Build & export all 10 vehicle FBXs")
    parser.add_argument("--bake", action="store_true", help="Force re-bake of all 4 2K Cycles PBR atlases")
    parser.add_argument("--lookdev", action="store_true", help="Render Cycles look-dev showcase PNG")
    parser.add_argument("--out-dir", default=DEFAULT_VEH_DIR)
    parser.add_argument("--tex-dir", default=DEFAULT_TEX_DIR)
    parser.add_argument("--lookdev-out", default=DEFAULT_LOOKDEV)
    parser.add_argument("--tex-size", type=int, default=2048)
    parser.add_argument("--samples", type=int, default=16)
    args = parser.parse_args(argv)

    if not (args.all or args.bake or args.lookdev):
        args.all = True

    tex_paths = ensure_all_bakes(args.tex_dir, force=args.bake, size=args.tex_size)

    stats = []
    if args.all:
        builders = [
            lambda: build_hatchback_scene(tex_paths, ajar=False, paint_tint=(0.24, 0.36, 0.48, 1.0)),
            lambda: build_hatchback_scene(tex_paths, ajar=True,  paint_tint=(0.30, 0.40, 0.34, 1.0)),
            lambda: build_sedan_scene(tex_paths, paint_tint=(0.48, 0.14, 0.14, 1.0)),
            lambda: build_kombi_scene(tex_paths, paint_tint=(0.24, 0.32, 0.25, 1.0)),
            lambda: build_suv_scene(tex_paths, paint_tint=(0.50, 0.47, 0.40, 1.0)),
            lambda: build_van_scene(tex_paths, open_doors=False, paint_tint=(0.74, 0.74, 0.71, 1.0)),
            lambda: build_van_scene(tex_paths, open_doors=True,  paint_tint=(0.68, 0.70, 0.68, 1.0)),
            lambda: build_ambulance_rtw_scene(tex_paths),
            lambda: build_van_scene(tex_paths, police=True),
            lambda: build_hatchback_scene(tex_paths, wrecked=True, paint_tint=(0.36, 0.28, 0.22, 1.0)),
        ]
        for bfn in builders:
            obj = bfn()
            stats.append(export_vehicle_fbx(obj, args.out_dir))

        print(f"\n[VEH V4] Summary: {len(stats)} FBXs exported to {args.out_dir}")
        for s in stats:
            assert "Mat_WindowDark" not in s["slots"], f"FORBIDDEN Mat_WindowDark on {s['name']}!"
            assert abs(s["min_z"]) < 0.002, f"Bad grounding minZ={s['min_z']} on {s['name']}!"

    if args.lookdev:
        render_vehicle_lookdev(tex_paths, args.lookdev_out, samples=args.samples)

    print("[VEH V4] DONE!")


if __name__ == "__main__":
    main()
