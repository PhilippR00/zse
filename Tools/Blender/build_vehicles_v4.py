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
                   tex_paths=None, paint_tint=(0.30, 0.36, 0.44, 1.0),
                   sub_u=(0.0, 1.0), sub_v=(0.0, 1.0), smooth=True):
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
                        body_bounds=body_bounds, paint_tint=paint_tint,
                        sub_u=sub_u, sub_v=sub_v, smooth_all=smooth)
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


def make_hexa_prism(name, ring0_4, ring1_4, mat="Mat_Veh_V4_Trim", tile=None,
                    body_bounds=None, tex_paths=None, paint_tint=(0.70, 0.72, 0.70, 1.0),
                    sub_u=(0.0, 1.0), sub_v=(0.0, 1.0), smooth=False, bevel=0.0):
    """Creates a watertight closed 8-vertex hexahedral prism between two 4-corner quads."""
    bm = bmesh.new()
    r0 = [bm.verts.new(Vector(p)) for p in ring0_4]
    r1 = [bm.verts.new(Vector(p)) for p in ring1_4]
    bm.faces.new(r0)
    bm.faces.new(list(reversed(r1)))
    for i in range(4):
        ni = (i + 1) % 4
        bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1,
                        profile=0.5, affect="EDGES", clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    assign_mat_and_tile(obj, mat, tex_paths=tex_paths, tile_name=tile,
                        body_bounds=body_bounds, paint_tint=paint_tint,
                        sub_u=sub_u, sub_v=sub_v, smooth_all=smooth)
    return obj


# ---------------------------------------------------------------------------
# ZERO-OVERLAP MONOCOQUE VEHICLE BUILDER (Indie-AAA European Fleet V4)
# Single continuous sculpted body shell, topological wheel arches with built-in
# inner wheelhouses, recessed windows carved straight from the cabin shell,
# real A/B/C/D pillars, flush curved fascia optics, and true cutouts for
# Hatchback_Ajar, DeliveryVan_Open, and WreckedCar.
# ---------------------------------------------------------------------------

import bisect

DEFAULT_AUDIT = os.path.join(REPO_ROOT, "Temp", "lookdev_v4_vehicles_audit_v2.png")

# Avoid the tiny chevron bleed at u=0.50 in T_Veh_V4_RTW_Albedo.png
# AND keep base panels strictly above the bottom dirt line (v >= 0.14) unless explicitly mapped!
LIVERY_ZONES["base"] = (0.015, 0.140, 0.475, 0.485)
LIVERY_ZONES["stripe"] = (0.525, 0.015, 0.985, 0.485)


# ---------------------------------------------------------------------------
# Multi-Material BMesh Utilities
# ---------------------------------------------------------------------------

def _get_or_add_slot(mesh, mat_name, tex_paths=None, paint_tint=(0.30, 0.36, 0.44, 1.0)):
    mat = get_vehicle_mat(mat_name, tex_paths=tex_paths, paint_tint=paint_tint)
    for i, existing in enumerate(mesh.materials):
        if existing is not None and existing.name == mat.name:
            return i
    mesh.materials.append(mat)
    return len(mesh.materials) - 1


def _assign_face_uv(face, uv_layer, mat_name, tile_name=None, livery_zone=None,
                    body_bounds=None, uv_box=None, plate_flip_x=False,
                    mirror_u=False, sub_u=(0.0, 1.0), sub_v=(0.0, 1.0), rot_uv=0):
    if mat_name == "Mat_StreetSigns_DE_Atlas":
        u0, v0, u1, v1 = PLATE_UV
        bx0, bx1, bz0, bz1 = uv_box if uv_box is not None else (-0.26, 0.26, 0.0, 0.12)
        sx = max(1e-4, bx1 - bx0)
        sz = max(1e-4, bz1 - bz0)
        for loop in face.loops:
            tx = max(0.0, min(1.0, (loop.vert.co.x - bx0) / sx))
            if plate_flip_x:
                tx = 1.0 - tx
            tz = max(0.0, min(1.0, (loop.vert.co.z - bz0) / sz))
            loop[uv_layer].uv = (u0 + tx * (u1 - u0), v0 + tz * (v1 - v0))
        return

    if mat_name == "Mat_VehicleGlass_Dark":
        for loop in face.loops:
            co = loop.vert.co
            loop[uv_layer].uv = (co.y * 0.5 + 0.5, co.z * 0.5)
        return

    if body_bounds is not None and mat_name == "Slot_CarPaint":
        min_z, max_z, y_front, y_rear = body_bounds
        span_z = max(0.05, max_z - min_z)
        span_y = max(0.05, y_rear - y_front)
        is_top = face.normal.z > 0.72
        for loop in face.loops:
            co = loop.vert.co
            u = 0.05 + 0.90 * max(0.0, min(1.0, (co.y - y_front) / span_y))
            if is_top and co.z > min_z + span_z * 0.55:
                v = 0.82 + 0.13 * max(0.0, min(1.0, (co.x + 1.05) / 2.10))
            else:
                v = 0.03 + 0.92 * max(0.0, min(1.0, (co.z - min_z) / span_z))
            loop[uv_layer].uv = (u, v)
        return

    if tile_name is not None:
        u0, v0, u1, v1 = tile_uv_rect(tile_name, pad=0.015, sub_u=sub_u, sub_v=sub_v)
    elif livery_zone is not None:
        u0, v0, u1, v1 = LIVERY_ZONES[livery_zone]
    else:
        u0, v0, u1, v1 = 0.0, 0.0, 1.0, 1.0

    if uv_box is not None:
        # Project using explicit (axis_pair, a0, a1, b0, b1)
        ax_mode, a0, a1, b0, b1 = uv_box
        sa = max(1e-4, a1 - a0)
        sb = max(1e-4, b1 - b0)
        for loop in face.loops:
            co = loop.vert.co
            if ax_mode == "yz":
                tx, ty = (co.y - a0) / sa, (co.z - b0) / sb
            elif ax_mode == "xz":
                tx, ty = (co.x - a0) / sa, (co.z - b0) / sb
            elif ax_mode == "xy":
                tx, ty = (co.x - a0) / sa, (co.y - b0) / sb
            elif ax_mode == "yx":
                tx, ty = (co.y - a0) / sa, (co.x - b0) / sb
            else:
                tx, ty = 0.5, 0.5
            tx = max(0.0, min(1.0, tx))
            ty = max(0.0, min(1.0, ty))
            if mirror_u:
                tx = 1.0 - tx
            if rot_uv == 90:
                tx, ty = 1.0 - ty, tx
            elif rot_uv == 270:
                tx, ty = ty, 1.0 - tx
            loop[uv_layer].uv = (u0 + tx * (u1 - u0), v0 + ty * (v1 - v0))
    else:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        sc = 0.45
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                tx, ty = (co.x * sc) % 1.0, (co.y * sc) % 1.0
            elif ax >= ay and ax >= az:
                tx, ty = (co.y * sc) % 1.0, (co.z * sc) % 1.0
            else:
                tx, ty = (co.x * sc) % 1.0, (co.z * sc) % 1.0
            if mirror_u:
                tx = 1.0 - tx
            loop[uv_layer].uv = (u0 + tx * (u1 - u0), v0 + ty * (v1 - v0))


def _set_face_mat_uv(bm, face, mesh, mat_name, uv_layer, tex_paths=None,
                     paint_tint=(0.3, 0.36, 0.44, 1.0), tile=None, livery=None,
                     body_bounds=None, uv_box=None, mirror_u=False, plate_flip_x=False,
                     smooth=True, sub_u=(0.0, 1.0), sub_v=(0.0, 1.0)):
    face.material_index = _get_or_add_slot(mesh, mat_name, tex_paths=tex_paths, paint_tint=paint_tint)
    face.smooth = smooth
    _assign_face_uv(face, uv_layer, mat_name, tile_name=tile, livery_zone=livery,
                    body_bounds=body_bounds, uv_box=uv_box, mirror_u=mirror_u,
                    plate_flip_x=plate_flip_x, sub_u=sub_u, sub_v=sub_v)


def _mark_sharp_by_angle_and_mat(bm, angle_deg=43.0):
    """Marks intentional crisp styling creases: material transitions & edges sharper than angle_deg."""
    thr = math.radians(angle_deg)
    for e in bm.edges:
        if len(e.link_faces) != 2:
            e.smooth = False
            continue
        f0, f1 = e.link_faces[0], e.link_faces[1]
        if f0.material_index != f1.material_index:
            e.smooth = False
        elif e.calc_face_angle(0.0) > thr:
            e.smooth = False
        else:
            e.smooth = True


def _recess_face_patch(bm, faces, mesh, uv_layer, depth=0.024,
                       pane_mat="Mat_VehicleGlass_Dark", pane_tile=None,
                       rim_mat="Mat_Veh_V4_Trim", rim_tile="dark_metal",
                       tex_paths=None, paint_tint=(0.3, 0.36, 0.44, 1.0),
                       recess_dir=None, pane_uv_box=None, mirror_u=False,
                       smooth_pane=True, sharp_border=True, mark_tag_layer=None,
                       tag_val=None):
    """
    Carves a connected patch of quads cleanly inward into the single body shell,
    creating real sheet-metal / rubber-gasket reveal walls around the recessed pane!
    Zero extra overlapping objects, zero T-junctions!
    """
    face_set = set(faces)
    if not face_set:
        return []
    # Compute averaged outward normal of patch
    if recess_dir is None:
        n_avg = Vector((0.0, 0.0, 0.0))
        for f in face_set:
            f.normal_update()
            n_avg += f.normal * max(1e-5, f.calc_area())
        if n_avg.length < 1e-6:
            return []
        rdir = -n_avg.normalized()
    else:
        rdir = Vector(recess_dir).normalized()

    # Collect boundary edges (edges with 1 face inside patch & 1 outside)
    boundary_edges = []
    boundary_verts = set()
    for f in face_set:
        for e in f.edges:
            in_cnt = sum(1 for lf in e.link_faces if lf in face_set)
            if in_cnt == 1:
                boundary_edges.append(e)
                boundary_verts.add(e.verts[0])
                boundary_verts.add(e.verts[1])

    # Collect all verts strictly belonging to patch
    patch_verts = set()
    for f in face_set:
        for v in f.verts:
            patch_verts.add(v)

    # Create inset copy of every patch vertex shifted by rdir * depth
    vert_map = {}
    for v in patch_verts:
        nv = bm.verts.new(v.co + rdir * depth)
        vert_map[v] = nv

    # Record outer boundary ordered pairs matching original face winding
    outer_quad_specs = []
    for f in face_set:
        for loop in f.loops:
            e = loop.edge
            if e in boundary_edges:
                v0 = loop.vert
                v1 = loop.link_loop_next.vert
                outer_quad_specs.append((v0, v1, vert_map[v1], vert_map[v0]))

    # Record new recessed pane vertex tuples
    pane_specs = []
    for f in face_set:
        pane_specs.append(tuple(vert_map[v] for v in f.verts))

    # Delete original outer faces (keep boundary verts which are still owned by surrounding shell!)
    bmesh.ops.delete(bm, geom=list(face_set), context="FACES_ONLY")

    # Build clean perimeter reveal quads
    rim_faces = []
    for v0, v1, nv1, nv0 in outer_quad_specs:
        try:
            rf = bm.faces.new((v0, v1, nv1, nv0))
            _set_face_mat_uv(bm, rf, mesh, rim_mat, uv_layer, tex_paths=tex_paths,
                             paint_tint=paint_tint, tile=rim_tile, smooth=False)
            if mark_tag_layer is not None and tag_val is not None:
                rf[mark_tag_layer] = tag_val
            rim_faces.append(rf)
        except ValueError:
            pass

    # Build recessed pane faces
    pane_faces = []
    for vtup in pane_specs:
        try:
            pf = bm.faces.new(vtup)
            _set_face_mat_uv(bm, pf, mesh, pane_mat, uv_layer, tex_paths=tex_paths,
                             paint_tint=paint_tint, tile=pane_tile, uv_box=pane_uv_box,
                             mirror_u=mirror_u, smooth=smooth_pane)
            if mark_tag_layer is not None and tag_val is not None:
                pf[mark_tag_layer] = tag_val
            pane_faces.append(pf)
        except ValueError:
            pass

    # Clean up isolated interior original verts (those not referenced by any remaining face)
    orphan_vs = [v for v in patch_verts if not v.link_faces and v.is_valid]
    if orphan_vs:
        bmesh.ops.delete(bm, geom=orphan_vs, context="VERTS")

    if sharp_border:
        for e in boundary_edges:
            if e.is_valid:
                e.smooth = False
        for rf in rim_faces:
            for e in rf.edges:
                e.smooth = False

    return pane_faces


# ---------------------------------------------------------------------------
# Parametric Vehicle Hull Profile & Arch Math (Single Source of Truth!)
# ---------------------------------------------------------------------------

def _clamp01(x):
    return 0.0 if x < 0.0 else (1.0 if x > 1.0 else x)


def _eval_poly(val, pts):
    """Smooth piecewise interpolation with gentle Hermite softening only at interior plateaus."""
    if val <= pts[0][0]:
        return pts[0][1]
    for i in range(len(pts) - 1):
        x0, y0 = pts[i]
        x1, y1 = pts[i + 1]
        if x0 <= val <= x1:
            t = (val - x0) / max(1e-6, x1 - x0)
            return y0 + (y1 - y0) * t
    return pts[-1][1]


def _plan_width_mul(y, yf, yr, f_len=0.62, r_len=0.54, f_taper=0.14, r_taper=0.11):
    tf = _clamp01(1.0 - (y - yf) / max(1e-4, f_len))
    tr = _clamp01(1.0 - (yr - y) / max(1e-4, r_len))
    return 1.0 - f_taper * (tf ** 2.2) - r_taper * (tr ** 2.2)


def _arch_eval(y, y_fa, y_ra, wr, arch_clear, sill_z):
    """Exact circular semicircular wheel arch meeting sill_z continuously (C0, zero step!)."""
    r_arch = wr + arch_clear
    best_z = sill_z
    in_arch = False
    for ay in (y_fa, y_ra):
        dy = abs(y - ay)
        if dy < r_arch - 1e-4:
            za = wr + math.sqrt(max(0.0, r_arch * r_arch - dy * dy))
            if za > best_z + 1e-4:
                best_z = za
                in_arch = True
    return best_z, in_arch


def _arch_y_stations(ay, wr, arch_clear, sill_z, n_steps=10):
    """Even angular spacing around the circular wheel arch from sill_z up and back to sill_z."""
    r_arch = wr + arch_clear
    sin_min = max(-0.92, min(0.0, (sill_z - wr) / r_arch))
    a_start = math.asin(sin_min)
    a_end = math.pi - a_start
    pts = []
    for k in range(n_steps + 1):
        a = a_start + (a_end - a_start) * (k / float(n_steps))
        pts.append(ay - math.cos(a) * r_arch)
    return sorted(pts)


def eval_hull_station(spec, y):
    """Single source of truth for lower-body outer widths & heights at any Y coordinate."""
    hx = spec["w"] * 0.5
    yf, yr = spec["yf"], spec["yr"]
    sill_z = spec["sill_z"]
    wr = spec["wr"]
    arch_clear = spec["arch_clear"]
    y_fa, y_ra = spec["y_fa"], spec["y_ra"]

    w_mul = _plan_width_mul(
        y, yf, yr,
        f_len=spec.get("f_len", 0.62),
        r_len=spec.get("r_len", 0.54),
        f_taper=spec.get("f_taper", 0.14),
        r_taper=spec.get("r_taper", 0.11),
    )
    z_belt = _eval_poly(y, spec["belt_pts"])
    z_bot, in_arch = _arch_eval(y, y_fa, y_ra, wr, arch_clear, sill_z)
    z_bot = min(z_bot, z_belt - 0.10)

    # Subtle flared muscle over both wheel arches (smooth continuous cosine bell, NO step kink!)
    r_arch = wr + arch_clear
    flare = 0.0
    for ay in (y_fa, y_ra):
        d = abs(y - ay)
        if d < r_arch + 0.16:
            ft = _clamp01(1.0 - d / (r_arch + 0.16))
            flare = max(flare, spec.get("arch_flare", 0.022) * (0.5 - 0.5 * math.cos(ft * math.pi)))

    rocker_in = spec.get("rocker_in", 0.058)
    belly_out = spec.get("belly_out", 0.028)
    shldr_in = spec.get("shldr_in", 0.048)
    belt_in = spec.get("belt_in", 0.095)

    x_sill = (hx - rocker_in + flare) * w_mul
    if in_arch:
        x_sill = (hx - 0.015 + flare + spec.get("suv_cladding_out", 0.0)) * w_mul
    x_belly = (hx + belly_out + flare * 0.55) * w_mul
    x_shldr = (hx - shldr_in + flare * 0.25) * w_mul
    x_belt = (hx - belt_in) * w_mul
    x_lower = x_sill + (x_belly - x_sill) * 0.55

    # Guarantee strictly increasing Z ladder even at tight nose/arch peaks
    rem = max(0.10, z_belt - z_bot)
    clad_h = spec.get("clad_h", 0.046) if in_arch else spec.get("rocker_h", 0.072)
    t5 = min(clad_h, rem * 0.22)
    z_lower = z_bot + t5
    # Push z_belly & z_shldr nicely high near the nose so headlights & grille sit at real EU height!
    t_nose = _clamp01(1.0 - (y - yf) / 0.45)
    f_b = 0.36 + 0.14 * t_nose
    f_s = 0.72 + 0.16 * t_nose
    z_belly = z_lower + (rem - t5) * f_b
    z_shldr = z_lower + (rem - t5) * f_s

    if in_arch:
        x_lower = (hx + spec.get("suv_cladding_out", 0.0) * 0.75 + flare) * w_mul

    # Inner wheelwell backing plane (seals wheel cavity completely from inside!)
    well_depth = spec.get("well_depth", 0.31)
    x_well_in = max(0.28, (hx - well_depth) * w_mul)
    x_lip_in = max(x_well_in + 0.04, x_sill - 0.026)

    return {
        "y": y,
        "w_mul": w_mul,
        "in_arch": in_arch,
        "z_under": sill_z + 0.008,
        "z_bot": z_bot,
        "z_lower": z_lower,
        "z_belly": z_belly,
        "z_shldr": z_shldr,
        "z_belt": z_belt,
        "x_well_in": x_well_in,
        "x_lip_in": x_lip_in,
        "x_sill": x_sill,
        "x_lower": x_lower,
        "x_belly": x_belly,
        "x_shldr": x_shldr,
        "x_belt": x_belt,
    }


def _collect_sorted_ys(spec, g_stations):
    yf, yr = spec["yf"], spec["yr"]
    raw = [
        yf,
        yf + 0.09,
        yf + 0.24,
        yf + 0.44,
        yr - 0.44,
        yr - 0.24,
        yr - 0.09,
        yr,
    ]
    raw += _arch_y_stations(spec["y_fa"], spec["wr"], spec["arch_clear"], spec["sill_z"], n_steps=10)
    raw += _arch_y_stations(spec["y_ra"], spec["wr"], spec["arch_clear"], spec["sill_z"], n_steps=10)
    for pt in spec["belt_pts"]:
        raw.append(pt[0])
    for gs in g_stations:
        raw.append(gs["y_b"])
    for ey in spec.get("extra_ys", ()):
        raw.append(ey)
    raw = sorted(y for y in raw if yf <= y <= yr)
    out = [raw[0]]
    for y in raw[1:]:
        if y - out[-1] > 0.018:
            out.append(y)
    if yr - out[-1] > 0.005:
        out.append(yr)
    else:
        out[-1] = yr
    return out


def _interp_g_station(g_stations, y_b):
    """Linearly interpolates a greenhouse profile station at an exact beltline Y."""
    if y_b <= g_stations[0]["y_b"]:
        return dict(g_stations[0])
    if y_b >= g_stations[-1]["y_b"]:
        return dict(g_stations[-1])
    for i in range(len(g_stations) - 1):
        a, b = g_stations[i], g_stations[i + 1]
        if a["y_b"] <= y_b <= b["y_b"]:
            t = (y_b - a["y_b"]) / max(1e-6, b["y_b"] - a["y_b"])
            out = {}
            for k in ("y_b", "y_r", "z_re", "tumble", "sill_pad", "head_pad", "crown"):
                out[k] = a[k] + (b[k] - a[k]) * t
            out["tag"] = a["tag"]
            return out
    return dict(g_stations[-1])


# ---------------------------------------------------------------------------
# Single Continuous Monocoque Body Shell Builder
# ---------------------------------------------------------------------------

def build_monocoque_body(spec, g_stations, tex_paths, paint_tint=(0.30, 0.36, 0.44, 1.0),
                         mat_body="Slot_CarPaint", mat_accent=None, livery_base=None,
                         livery_accent=None, is_van=False, is_police=False,
                         is_rtw_cab=False, is_ajar=False, is_open_van=False,
                         is_wrecked=False, cabin_recess_depth=0.026,
                         build_interior_flag=True, rear_box_y=None):
    """
    Constructs a single manifold, zero-overlap monocoque vehicle body shell in ONE mesh!
    Returns (body_obj, meta_dict) where meta_dict supplies exact surface anchor positions
    for flush wheels, mirrors, handles, wipers, plates, and (if ajar/open) detached doors.
    """
    mesh = bpy.data.meshes.new(spec["name"] + "_BodyMesh")
    obj = bpy.data.objects.new(spec["name"] + "_Body", mesh)
    bpy.context.collection.objects.link(obj)
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    tag_layer = bm.faces.layers.int.new("part_tag")
    # Tag codes:
    # 0=normal, 1=windshield_f, 2=windshield_r, 3=side_win_fl, 4=side_win_fr,
    # 5=side_win_rl, 6=side_win_rr, 7=side_win_ql, 8=side_win_qr,
    # 9=hood_rear, 10=hood_front, 11=door_fl_panel, 12=tailgate_panel,
    # 13=van_cargo_side_l, 14=van_cargo_side_r, 15=van_rear_open
    yf, yr = spec["yf"], spec["yr"]
    z_max = spec["z_roof_max"]
    bb = None if (is_rtw_cab or is_police) else (spec["sill_z"], z_max, yf, yr)
    mat_b_kwargs = dict(tex_paths=tex_paths, paint_tint=paint_tint, livery=livery_base, body_bounds=bb)

    # 1) Build exact synchronized Y list covering lower hull & greenhouse stations
    ys = _collect_sorted_ys(spec, g_stations)
    g_y0 = g_stations[0]["y_b"]
    g_y1 = g_stations[-1]["y_b"]
    g_map = []
    for y in ys:
        if g_y0 - 1e-4 <= y <= g_y1 + 1e-4:
            # Snap to exact predefined g_station if close
            best = min(g_stations, key=lambda gs: abs(gs["y_b"] - y))
            if abs(best["y_b"] - y) < 0.016:
                g_map.append(dict(best))
            else:
                g_map.append(_interp_g_station(g_stations, y))
        else:
            g_map.append(None)

    # Re-ensure cabin y_b matches snapped g_stations exactly
    stations = [eval_hull_station(spec, (gm["y_b"] if gm is not None else y)) for y, gm in zip(ys, g_map)]

    # 2) Allocate Lower Hull Rings (9 vertices per side, constant topology!)
    # Side +X indices 0..8, Side -X indices 0..8 (index 0 shared center underbody!)
    r_rings = []
    l_rings = []
    for st in stations:
        y = st["y"]
        v_ctr = bm.verts.new((0.0, y, st["z_under"]))
        r_pts = [
            v_ctr,
            bm.verts.new(( st["x_well_in"], y, st["z_under"])),
            bm.verts.new(( st["x_well_in"], y, st["z_bot"] if st["in_arch"] else st["z_under"])),
            bm.verts.new(( st["x_lip_in"],  y, st["z_bot"])),
            bm.verts.new(( st["x_sill"],    y, st["z_bot"])),
            bm.verts.new(( st["x_lower"],   y, st["z_lower"])),
            bm.verts.new(( st["x_belly"],   y, st["z_belly"])),
            bm.verts.new(( st["x_shldr"],   y, st["z_shldr"])),
            bm.verts.new(( st["x_belt"],    y, st["z_belt"])),
        ]
        l_pts = [
            v_ctr,
            bm.verts.new((-st["x_well_in"], y, st["z_under"])),
            bm.verts.new((-st["x_well_in"], y, st["z_bot"] if st["in_arch"] else st["z_under"])),
            bm.verts.new((-st["x_lip_in"],  y, st["z_bot"])),
            bm.verts.new((-st["x_sill"],    y, st["z_bot"])),
            bm.verts.new((-st["x_lower"],   y, st["z_lower"])),
            bm.verts.new((-st["x_belly"],   y, st["z_belly"])),
            bm.verts.new((-st["x_shldr"],   y, st["z_shldr"])),
            bm.verts.new((-st["x_belt"],    y, st["z_belt"])),
        ]
        r_rings.append(r_pts)
        l_rings.append(l_pts)

    n_st = len(stations)
    suv_cladding = spec.get("suv_cladding", False)
    z_bumper_f = spec.get("z_bumper_f", spec["sill_z"] + 0.24)
    z_bumper_r = spec.get("z_bumper_r", spec["sill_z"] + 0.26)

    for i in range(n_st - 1):
        s0, s1 = stations[i], stations[i + 1]
        ym = 0.5 * (s0["y"] + s1["y"])
        arch_seg = (s0["in_arch"] and s1["in_arch"]) or (
            abs(ym - spec["y_fa"]) < spec["wr"] + spec["arch_clear"] - 0.01
            or abs(ym - spec["y_ra"]) < spec["wr"] + spec["arch_clear"] - 0.01
        )
        front_b = ym < yf + 0.42
        rear_b = ym > yr - 0.40

        for side, rings in ((1.0, r_rings), (-1.0, l_rings)):
            a, b = rings[i], rings[i + 1]
            for p in range(8):
                if side > 0:
                    verts = (a[p], b[p], b[p + 1], a[p + 1])
                else:
                    verts = (a[p], a[p + 1], b[p + 1], b[p])
                try:
                    f = bm.faces.new(verts)
                except ValueError:
                    continue

                # Material & tile assignment per strip (ZERO overlapping cladding!)
                if p in (0, 1, 2):
                    # Flat underbody + built-in dark inner wheelhouse wall & barrel!
                    _set_face_mat_uv(bm, f, mesh, "Mat_Veh_V4_Trim", uv_layer,
                                     tex_paths=tex_paths, tile="underbody_rust", smooth=(p == 2 and arch_seg))
                elif p == 3:
                    # Turned-in fender arch lip (suv cladding or body paint) / rocker edge
                    if suv_cladding or not arch_seg:
                        _set_face_mat_uv(bm, f, mesh, "Mat_Veh_V4_Trim", uv_layer,
                                         tex_paths=tex_paths, tile="bumper_plastic", smooth=True)
                    else:
                        _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer,
                                         uv_box=("yz", yf, yr, spec["sill_z"], z_max), **mat_b_kwargs)
                elif p == 4:
                    # Lower rocker skirt / SUV thin black arch ring — keep vans sleek (NO giant high black band!)
                    use_trim_p4 = suv_cladding or (not arch_seg and (not is_van or ym < yf + 0.42 or ym > yr - 0.38))
                    if is_van and not arch_seg and (-1.30 < ym < 1.15):
                        use_trim_p4 = True
                    if use_trim_p4:
                        _set_face_mat_uv(bm, f, mesh, "Mat_Veh_V4_Trim", uv_layer,
                                         tex_paths=tex_paths, tile="bumper_plastic", smooth=True)
                    else:
                        _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer,
                                         uv_box=("yz", yf, yr, spec["sill_z"], z_max), **mat_b_kwargs)
                else:
                    # Main sculpted exterior flank (p=5 lower door, p=6 belly, p=7 shoulder!)
                    use_mat = mat_body
                    use_liv = livery_base
                    use_bb = bb
                    use_tile = None
                    uv_b = ("yz", yf, yr, spec["sill_z"], z_max) if (is_rtw_cab or is_police) else None
                    if is_police and p == 7 and ym > -1.90 and ym < yr - 0.12:
                        use_mat = mat_accent
                        use_liv = livery_accent
                        use_bb = None
                        uv_b = ("yz", -2.2, 2.2, 0.85, 1.32)
                    if use_mat == "Mat_Veh_V4_Trim":
                        _set_face_mat_uv(bm, f, mesh, use_mat, uv_layer, tex_paths=tex_paths, tile=use_tile, smooth=True)
                    else:
                        _set_face_mat_uv(bm, f, mesh, use_mat, uv_layer, tex_paths=tex_paths,
                                         paint_tint=paint_tint, livery=use_liv, body_bounds=use_bb, uv_box=uv_b, smooth=True)
                    # Tag front-left door panel for Hatchback_Ajar real cutout!
                    if is_ajar and side < 0 and spec["door_y0"] - 1e-3 <= ym <= spec["door_y1"] + 1e-3 and p in (5, 6, 7):
                        f[tag_layer] = 11

    # 3) Curved Hood Deck (yf .. g_y0) & Optional Sedan Trunk Deck (g_y1 .. yr)
    nx_cols = 8  # 8 quads across width -> silky-smooth rounded European bow nose, windshield & taillights!
    xs_frac = [-1.0 + 2.0 * (c / float(nx_cols)) for c in range(nx_cols + 1)]
    rear_xs_frac = list(xs_frac)
    if is_open_van:
        # Narrower crisp Sprinter D-pillars (c=0 left, c=7 right) framing the wide open rear cargo bay!
        rear_xs_frac = [-1.0, -0.82, -0.55, -0.275, 0.0, 0.275, 0.55, 0.82, 1.0]

    def build_deck_span(i_start, i_end, crown_h=0.042, tag_fn=None, mat_override=None, liv_override=None):
        rows = []
        for i in range(i_start, i_end + 1):
            st = stations[i]
            y = st["y"]
            xb = st["x_belt"]
            zb = st["z_belt"]
            tf = _clamp01(1.0 - (y - yf) / 0.50)
            tr = _clamp01(1.0 - (yr - y) / 0.45)
            eff_crown = crown_h * (1.0 - 0.55 * tf - 0.45 * tr)
            row = [l_rings[i][8]]
            for c in range(1, nx_cols):
                xf = xs_frac[c]
                px = xf * xb
                py = y - 0.055 * (1.0 - xf * xf) * tf + 0.045 * (1.0 - xf * xf) * tr
                pz = zb + eff_crown * (1.0 - xf * xf)
                row.append(bm.verts.new((px, py, pz)))
            row.append(r_rings[i][8])
            rows.append((y, row))

        for ri in range(len(rows) - 1):
            y0, r0 = rows[ri]
            y1, r1 = rows[ri + 1]
            ym = 0.5 * (y0 + y1)
            for c in range(nx_cols):
                f = bm.faces.new((r0[c], r0[c + 1], r1[c + 1], r1[c]))
                xm = 0.5 * (r0[c].co.x + r0[c + 1].co.x)
                m_use = mat_override if mat_override else mat_body
                l_use = liv_override if liv_override is not None else livery_base
                bb_use = bb if m_use == "Slot_CarPaint" else None
                uv_b = ("xy", -1.0, 1.0, yf, yr) if (is_rtw_cab or is_police) else None
                if is_police and i_end <= n_st // 2 and ym > yf + 0.14 and ym < yf + 0.56 and abs(xm) < 0.72:
                    m_use = mat_accent
                    l_use = livery_accent
                    bb_use = None
                    uv_b = ("xy", -0.8, 0.8, yf + 0.14, yf + 0.56)
                if is_rtw_cab and i_end <= n_st // 2 and ym > yf + 0.16 and ym < yf + 0.56 and abs(xm) < 0.74:
                    m_use = "Mat_CarBodyRescueRed"
                    l_use = "stripe"
                    bb_use = None
                    uv_b = ("xy", -0.8, 0.8, yf + 0.16, yf + 0.56)
                _set_face_mat_uv(bm, f, mesh, m_use, uv_layer, tex_paths=tex_paths,
                                 paint_tint=paint_tint, livery=l_use, body_bounds=bb_use, uv_box=uv_b, smooth=True)
                if tag_fn is not None:
                    f[tag_layer] = tag_fn(ym)
        return rows

    i_g0 = next(i for i, gm in enumerate(g_map) if gm is not None)
    i_g1 = max(i for i, gm in enumerate(g_map) if gm is not None)
    hood_rows = build_deck_span(
        0, i_g0, crown_h=spec.get("hood_crown", 0.042),
        tag_fn=(lambda ym: 10 if ym < spec.get("hood_fold_y", -1.46) else 9) if is_wrecked else None,
    )
    trunk_rows = None
    if i_g1 < n_st - 1:
        trunk_rows = build_deck_span(i_g1, n_st - 1, crown_h=0.026)
        if is_open_van:
            # Remove the 6cm rear belt deck shelf spanning across the open cargo doorway (keep c=0, c=7 pillars!)
            for f in bm.faces:
                if f.is_valid:
                    f.normal_update()
            t_del = [f for f in bm.faces if f.is_valid and f.calc_center_median().y > g_y1 - 1e-3
                     and abs(f.calc_center_median().x) < (stations[-1]["x_belt"] * 0.80)
                     and f.calc_center_median().z > spec["belt_pts"][-1][1] - 0.05
                     and f.normal.z > 0.6]
            if t_del:
                bmesh.ops.delete(bm, geom=t_del, context="FACES_ONLY")

    # 4) Curved Front & Rear Bumper/Fascia Grids (SINGLE watertight curved nose & tail!)
    def build_end_fascia(is_front):
        i = 0 if is_front else n_st - 1
        st = stations[i]
        deck_row = hood_rows[0][1] if is_front else (trunk_rows[-1][1] if trunk_rows else None)
        # Rows from z_under (p0) up through p4, p5, p6, p7, p8!
        edge_ps = (0, 4, 5, 6, 7, 8)
        bulge = spec.get("nose_bulge", 0.068) if is_front else spec.get("tail_bulge", 0.052)
        dir_y = -1.0 if is_front else 1.0
        end_xs = xs_frac if (is_front or not is_open_van) else rear_xs_frac
        grid = []
        for pi in edge_ps:
            vl = l_rings[i][pi]
            vr = r_rings[i][pi]
            if pi == 0:
                row = [vl] * (nx_cols + 1)
                grid.append(row)
                continue
            if pi == 8 and deck_row is not None:
                grid.append(list(deck_row))
                continue
            row = [vl]
            for c in range(1, nx_cols):
                xf = end_xs[c]
                px = xf * vr.co.x
                py = vr.co.y + dir_y * bulge * (1.0 - xf * xf)
                pz = vr.co.z
                # Slight smooth vertical belly tuck near underbody & rounded hood-lip curve at top
                if pi == 4:
                    py -= dir_y * 0.022
                elif pi == 5:
                    py += dir_y * 0.020
                elif pi == 6:
                    py += dir_y * 0.012
                elif pi == 7 and is_front:
                    py -= dir_y * 0.024
                row.append(bm.verts.new((px, py, pz)))
            row.append(vr)
            grid.append(row)

        grille_faces = []
        intake_faces = []
        hl_l_faces, hl_r_faces = [], []
        open_rear_del_fs = []
        for ri in range(len(grid) - 1):
            r0, r1 = grid[ri], grid[ri + 1]
            pi_top = edge_ps[ri + 1]
            for c in range(nx_cols):
                if r0[c] == r0[c + 1]:
                    # Fan triangles from shared center bottom vertex
                    verts = (r0[c], r1[c], r1[c + 1]) if is_front else (r0[c], r1[c + 1], r1[c])
                else:
                    verts = (r0[c], r1[c], r1[c + 1], r0[c + 1]) if is_front else (r0[c], r0[c + 1], r1[c + 1], r1[c])
                try:
                    f = bm.faces.new(verts)
                except ValueError:
                    continue

                if (not is_front) and is_open_van and pi_top in (7, 8) and 1 <= c <= nx_cols - 2:
                    # Exact rear doorway lower cutout (keeps full bumper pi=4,5,6 intact up to z=0.70!)
                    open_rear_del_fs.append(f)
                    continue

                if ri == 0:
                    # Sleek lower bumper chin integrated directly into body shell!
                    _set_face_mat_uv(bm, f, mesh, "Mat_Veh_V4_Trim", uv_layer,
                                     tex_paths=tex_paths, tile="bumper_plastic", smooth=True)
                elif is_front and ri == 1 and 2 <= c <= nx_cols - 3:
                    _set_face_mat_uv(bm, f, mesh, "Mat_Veh_V4_Trim", uv_layer,
                                     tex_paths=tex_paths, tile="bumper_plastic", smooth=True)
                    intake_faces.append(f)
                elif is_front and pi_top in (7, 8) and 2 <= c <= nx_cols - 3:
                    # Center upper radiator grille (recessed cleanly between swept headlamps!)
                    _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer,
                                     uv_box=("xz", -1.0, 1.0, spec["sill_z"], z_max) if (is_rtw_cab or is_police) else None,
                                     **mat_b_kwargs)
                    if pi_top == 7:
                        grille_faces.append(f)
                elif is_front and pi_top in (7, 8) and c in (0, 1):
                    _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer,
                                     uv_box=("xz", -1.0, 1.0, spec["sill_z"], z_max) if (is_rtw_cab or is_police) else None,
                                     **mat_b_kwargs)
                    if pi_top == 7:
                        hl_l_faces.append(f)
                elif is_front and pi_top in (7, 8) and c in (nx_cols - 2, nx_cols - 1):
                    _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer,
                                     uv_box=("xz", -1.0, 1.0, spec["sill_z"], z_max) if (is_rtw_cab or is_police) else None,
                                     **mat_b_kwargs)
                    if pi_top == 7:
                        hl_r_faces.append(f)
                elif (not is_front) and is_open_van and pi_top in (7, 8) and c == 0:
                    _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer, **mat_b_kwargs)
                    hl_l_faces.append(f)
                elif (not is_front) and is_open_van and pi_top in (7, 8) and c == nx_cols - 1:
                    _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer, **mat_b_kwargs)
                    hl_r_faces.append(f)
                elif (not is_front) and (not is_open_van) and pi_top == 7 and c in (0, 1):
                    _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer,
                                     uv_box=("xz", -1.0, 1.0, spec["sill_z"], z_max) if (is_rtw_cab or is_police) else None,
                                     **mat_b_kwargs)
                    hl_l_faces.append(f)
                elif (not is_front) and (not is_open_van) and pi_top == 7 and c in (nx_cols - 2, nx_cols - 1):
                    _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer,
                                     uv_box=("xz", -1.0, 1.0, spec["sill_z"], z_max) if (is_rtw_cab or is_police) else None,
                                     **mat_b_kwargs)
                    hl_r_faces.append(f)
                else:
                    m_u = mat_body
                    l_u = livery_base
                    bb_u = bb
                    uv_b = ("xz", -1.0, 1.0, spec["sill_z"], z_max) if (is_rtw_cab or is_police) else None
                    if is_police and (not is_front) and pi_top == 8:
                        m_u = mat_accent
                        l_u = livery_accent
                        bb_u = None
                        uv_b = ("xz", -1.0, 1.0, 0.8, 1.35)
                    _set_face_mat_uv(bm, f, mesh, m_u, uv_layer, tex_paths=tex_paths,
                                     paint_tint=paint_tint, livery=l_u, body_bounds=bb_u, uv_box=uv_b, smooth=True)

        if open_rear_del_fs:
            bmesh.ops.delete(bm, geom=open_rear_del_fs, context="FACES_ONLY")

        # Recess grille, lower intake, headlights/taillights directly into fascia!
        if is_front:
            if intake_faces:
                _recess_face_patch(bm, intake_faces, mesh, uv_layer, depth=0.018,
                                   pane_mat="Mat_Veh_V4_Trim", pane_tile="grille_slats",
                                   rim_mat="Mat_Veh_V4_Trim", rim_tile="bumper_plastic",
                                   tex_paths=tex_paths, recess_dir=(0.0, 1.0, 0.0),
                                   pane_uv_box=("xz", -0.50, 0.50, st["z_bot"], st["z_lower"] + 0.14))
            if grille_faces:
                _recess_face_patch(bm, grille_faces, mesh, uv_layer, depth=0.018,
                                   pane_mat="Mat_Veh_V4_Trim", pane_tile="grille_slats",
                                   rim_mat="Mat_Veh_V4_Trim", rim_tile="chrome_exhaust",
                                   tex_paths=tex_paths, recess_dir=(0.0, 1.0, 0.0),
                                   pane_uv_box=("xz", -st["x_shldr"] * 0.50, st["x_shldr"] * 0.50, st["z_belly"], st["z_shldr"]))
            if hl_l_faces:
                hx_e = st["x_shldr"]
                if is_wrecked:
                    _recess_face_patch(bm, hl_l_faces, mesh, uv_layer, depth=0.028,
                                       pane_mat="Mat_Veh_V4_Trim", pane_tile="dark_metal",
                                       rim_mat="Mat_Veh_V4_Trim", rim_tile="dark_metal",
                                       tex_paths=tex_paths, recess_dir=(0.15, 1.0, 0.0))
                else:
                    _recess_face_patch(bm, hl_l_faces, mesh, uv_layer, depth=0.008,
                                       pane_mat="Mat_Veh_V4_Trim", pane_tile="headlight_optic",
                                       rim_mat="Mat_Veh_V4_Trim", rim_tile="chrome_exhaust",
                                       tex_paths=tex_paths, recess_dir=(0.0, 1.0, 0.0),
                                       pane_uv_box=("xz", -hx_e, -hx_e * 0.50, st["z_belly"], st["z_shldr"]),
                                       mirror_u=True)
            if hl_r_faces:
                hx_e = st["x_shldr"]
                _recess_face_patch(bm, hl_r_faces, mesh, uv_layer, depth=0.008,
                                   pane_mat="Mat_Veh_V4_Trim", pane_tile="headlight_optic",
                                   rim_mat="Mat_Veh_V4_Trim", rim_tile="chrome_exhaust",
                                   tex_paths=tex_paths, recess_dir=(0.0, 1.0, 0.0),
                                   pane_uv_box=("xz", hx_e * 0.50, hx_e, st["z_belly"], st["z_shldr"]),
                                   mirror_u=False)
        else:
            if hl_l_faces:
                hx_e = st["x_shldr"]
                if is_open_van:
                    tl_x0, tl_x1 = -st["x_belly"], -st["x_shldr"] * 0.82
                    _recess_face_patch(bm, hl_l_faces, mesh, uv_layer, depth=0.005,
                                       pane_mat="Mat_Veh_V4_Trim", pane_tile="taillight_optic",
                                       rim_mat="Mat_Veh_V4_Trim", rim_tile="bumper_plastic",
                                       tex_paths=tex_paths, recess_dir=(0.0, -1.0, 0.0),
                                       pane_uv_box=("xz", tl_x0, tl_x1, st["z_belly"], st["z_belt"]))
                else:
                    _recess_face_patch(bm, hl_l_faces, mesh, uv_layer, depth=0.006,
                                       pane_mat="Mat_Veh_V4_Trim", pane_tile="taillight_optic",
                                       rim_mat="Mat_Veh_V4_Trim", rim_tile="dark_metal",
                                       tex_paths=tex_paths, recess_dir=(0.0, -1.0, 0.0),
                                       pane_uv_box=("xz", -hx_e, -hx_e * 0.50, st["z_belly"], st["z_shldr"]))
            if hl_r_faces:
                hx_e = st["x_shldr"]
                if is_open_van:
                    tl_x0, tl_x1 = st["x_shldr"] * 0.82, st["x_belly"]
                    _recess_face_patch(bm, hl_r_faces, mesh, uv_layer, depth=0.005,
                                       pane_mat="Mat_Veh_V4_Trim", pane_tile="taillight_optic",
                                       rim_mat="Mat_Veh_V4_Trim", rim_tile="bumper_plastic",
                                       tex_paths=tex_paths, recess_dir=(0.0, -1.0, 0.0),
                                       pane_uv_box=("xz", tl_x0, tl_x1, st["z_belly"], st["z_belt"]))
                else:
                    _recess_face_patch(bm, hl_r_faces, mesh, uv_layer, depth=0.006,
                                       pane_mat="Mat_Veh_V4_Trim", pane_tile="taillight_optic",
                                       rim_mat="Mat_Veh_V4_Trim", rim_tile="dark_metal",
                                       tex_paths=tex_paths, recess_dir=(0.0, -1.0, 0.0),
                                       pane_uv_box=("xz", hx_e * 0.50, hx_e, st["z_belly"], st["z_shldr"]))
        return grid

    front_grid = build_end_fascia(True)
    rear_grid = None
    if not is_rtw_cab:
        rear_grid = build_end_fascia(False)

    # 5) Upper Greenhouse Shell (WELDED edge-for-edge to exact lower hull p8 vertices!)
    gh_l_rows = []
    gh_r_rows = []
    gh_top_rows = []
    gh_indices = [i for i, gm in enumerate(g_map) if gm is not None]
    for i in gh_indices:
        st = stations[i]
        gm = g_map[i]
        zb = st["z_belt"]
        xb = st["x_belt"]
        yb = st["y"]
        yr_g = gm["y_r"]
        z_re = gm["z_re"]
        tumble = gm["tumble"]
        x_re = max(0.32, xb - tumble * 0.5)
        sill_pad = gm["sill_pad"]
        head_pad = gm["head_pad"]
        crown = gm["crown"]

        # Exact interpolation fractions for window sill (g1) & window header (g2)
        h_gh = max(0.14, z_re - zb)
        f1 = min(0.24, sill_pad / h_gh)
        f2 = max(f1 + 0.25, 1.0 - min(0.24, head_pad / h_gh))

        def mk_gh_pt(side, f):
            px = side * (xb + (x_re - xb) * f)
            py = yb + (yr_g - yb) * f
            pz = zb + (z_re - zb) * f
            return bm.verts.new((px, py, pz))

        r_row = [r_rings[i][8], mk_gh_pt(1.0, f1), mk_gh_pt(1.0, f2), mk_gh_pt(1.0, 1.0)]
        l_row = [l_rings[i][8], mk_gh_pt(-1.0, f1), mk_gh_pt(-1.0, f2), mk_gh_pt(-1.0, 1.0)]
        # Roof cross-grid connecting l_row[3] -> r_row[3] smoothly with crown!
        t_xs = rear_xs_frac if (is_open_van and i == gh_indices[-1]) else xs_frac
        t_row = [l_row[3]]
        for c in range(1, nx_cols):
            xf = t_xs[c]
            px = xf * x_re
            py = yr_g - (0.045 if (is_van or is_rtw_cab) else 0.032) * (1.0 - xf * xf) * (1.0 if i == gh_indices[0] else 0.0)
            pz = z_re + crown * (1.0 - xf * xf)
            t_row.append(bm.verts.new((px, py, pz)))
        t_row.append(r_row[3])

        gh_l_rows.append((gm, l_row))
        gh_r_rows.append((gm, r_row))
        gh_top_rows.append((gm, t_row))

    # Connect greenhouse side quads & roof quads
    win_patches = {}  # key -> list of faces

    def add_patch_face(key, f):
        win_patches.setdefault(key, []).append(f)

    for k in range(len(gh_indices) - 1):
        gm0, rl0 = gh_l_rows[k]
        gm1, rl1 = gh_l_rows[k + 1]
        _, rr0 = gh_r_rows[k]
        _, rr1 = gh_r_rows[k + 1]
        _, rt0 = gh_top_rows[k]
        _, rt1 = gh_top_rows[k + 1]
        tag = gm0["tag"]

        for side, r0, r1 in ((1.0, rr0, rr1), (-1.0, rl0, rl1)):
            for p in range(3):
                verts = (r0[p], r1[p], r1[p + 1], r0[p + 1]) if side > 0 else (r0[p], r0[p + 1], r1[p + 1], r1[p])
                f = bm.faces.new(verts)
                # Default painted pillar / roof rail
                m_u, l_u, bb_u, t_u = mat_body, livery_base, bb, None
                if p == 1 and tag in ("bpillar", "cpillar_blk"):
                    # Flush OEM gloss-black B-pillar (and thin Kombi/SUV C-pillar divider!)
                    m_u, l_u, bb_u, t_u = "Mat_Veh_V4_Trim", None, None, "dark_metal"
                if m_u == "Mat_Veh_V4_Trim":
                    _set_face_mat_uv(bm, f, mesh, m_u, uv_layer, tex_paths=tex_paths, tile=t_u, smooth=True)
                else:
                    uv_gh = ("yz", yf, yr, spec["sill_z"], z_max) if (is_rtw_cab or is_police) else None
                    _set_face_mat_uv(bm, f, mesh, m_u, uv_layer, tex_paths=tex_paths,
                                     paint_tint=paint_tint, livery=l_u, body_bounds=bb_u, uv_box=uv_gh, smooth=True)
                # Tag side window bays for clean single-mesh recessing!
                if p == 1 and tag in ("win_f", "win_r", "win_q"):
                    side_k = "r" if side > 0 else "l"
                    add_patch_face(f"{tag}_{side_k}", f)
                if p == 1 and tag == "cargo_solid":
                    side_k = "r" if side > 0 else "l"
                    add_patch_face(f"cargo_{side_k}", f)
                if is_ajar and side < 0 and tag == "win_f" and p in (0, 1):
                    f[tag_layer] = 11

        # Roof top panel quads
        for c in range(nx_cols):
            f = bm.faces.new((rt0[c], rt0[c + 1], rt1[c + 1], rt1[c]))
            uv_rt = ("xy", -1.0, 1.0, yf, yr) if (is_rtw_cab or is_police) else None
            _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer, uv_box=uv_rt, **mat_b_kwargs)

    # 6) Front Windshield Wall (connecting hood_rows[-1] -> gh_top_rows[0] across exact shared vertices!)
    ws_bot_row = hood_rows[-1][1]
    ws_top_row = gh_top_rows[0][1]
    ws_mid1 = [gh_l_rows[0][1][1]]
    ws_mid2 = [gh_l_rows[0][1][2]]
    for c in range(1, nx_cols):
        vb = ws_bot_row[c].co
        vt = ws_top_row[c].co
        ws_mid1.append(bm.verts.new(vb.lerp(vt, 0.14)))
        ws_mid2.append(bm.verts.new(vb.lerp(vt, 0.88)))
    ws_mid1.append(gh_r_rows[0][1][1])
    ws_mid2.append(gh_r_rows[0][1][2])
    ws_grid = [ws_bot_row, ws_mid1, ws_mid2, ws_top_row]
    ws_glass_faces = []
    for ri in range(3):
        for c in range(nx_cols):
            f = bm.faces.new((ws_grid[ri][c], ws_grid[ri + 1][c], ws_grid[ri + 1][c + 1], ws_grid[ri][c + 1]))
            if ri == 0 and 1 <= c <= nx_cols - 2:
                _set_face_mat_uv(bm, f, mesh, "Mat_Veh_V4_Trim", uv_layer,
                                 tex_paths=tex_paths, tile="bumper_plastic", smooth=True)
            else:
                uv_ws = ("xz", -1.0, 1.0, spec["sill_z"], z_max) if (is_rtw_cab or is_police) else None
                _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer, uv_box=uv_ws, **mat_b_kwargs)
            if ri == 1 and 1 <= c <= nx_cols - 2:
                ws_glass_faces.append(f)

    # 7) Rear Wall / Rear Windshield / Van Double Doors / Open Van Opening
    rw_bot_row = trunk_rows[0][1] if trunk_rows is not None else None
    rw_top_row = gh_top_rows[-1][1]
    rw_glass_faces = []
    rear_open_meta = None
    if is_rtw_cab:
        # Flat rear bulkhead connecting smoothly behind Sprinter cab!
        st_last = stations[-1]
        rb = [l_rings[-1][8]]
        for c in range(1, nx_cols):
            xf = xs_frac[c]
            rb.append(bm.verts.new((xf * st_last["x_belt"], st_last["y"], st_last["z_belt"])))
        rb.append(r_rings[-1][8])
        rm1 = [gh_l_rows[-1][1][1]]
        rm2 = [gh_l_rows[-1][1][2]]
        for c in range(1, nx_cols):
            rm1.append(bm.verts.new(rb[c].co.lerp(rw_top_row[c].co, 0.25)))
            rm2.append(bm.verts.new(rb[c].co.lerp(rw_top_row[c].co, 0.78)))
        rm1.append(gh_r_rows[-1][1][1])
        rm2.append(gh_r_rows[-1][1][2])
        g_bk = [rb, rm1, rm2, rw_top_row]
        for ri in range(3):
            for c in range(nx_cols):
                f = bm.faces.new((g_bk[ri][c], g_bk[ri][c + 1], g_bk[ri + 1][c + 1], g_bk[ri + 1][c]))
                _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer, **mat_b_kwargs)
    else:
        if rw_bot_row is None:
            # Hatchback / Kombi / SUV / Van: rear upper wall drops right onto rear fascia top row (pi=8)
            rw_bot_row = rear_grid[-1]
        rm1 = [gh_l_rows[-1][1][1]]
        rm2 = [gh_l_rows[-1][1][2]]
        for c in range(1, nx_cols):
            vb, vt = rw_bot_row[c].co, rw_top_row[c].co
            rm1.append(bm.verts.new(vb.lerp(vt, 0.16 if not is_van else (0.18 if is_open_van else 0.24))))
            rm2.append(bm.verts.new(vb.lerp(vt, 0.86 if not is_van else (0.88 if is_open_van else 0.82))))
        rm1.append(gh_r_rows[-1][1][1])
        rm2.append(gh_r_rows[-1][1][2])
        rw_grid = [rw_bot_row, rm1, rm2, rw_top_row]
        for ri in range(3):
            for c in range(nx_cols):
                if is_open_van and 1 <= c <= nx_cols - 2 and ri in (0, 1):
                    # Keep ri == 2 intact as the continuous painted exterior rear roof header!
                    continue
                f = bm.faces.new((rw_grid[ri][c], rw_grid[ri][c + 1], rw_grid[ri + 1][c + 1], rw_grid[ri + 1][c]))
                uv_rw = ("xz", -1.0, 1.0, spec["sill_z"], z_max) if (is_rtw_cab or is_police) else None
                _set_face_mat_uv(bm, f, mesh, mat_body, uv_layer, uv_box=uv_rw, **mat_b_kwargs)
                if is_ajar and 1 <= c <= nx_cols - 2:
                    f[tag_layer] = 12
                elif is_van and is_police and ri == 1 and c in (1, 2, 3, 4):
                    if c in (1, 4):
                        rw_glass_faces.append(f)
                elif (not is_van) and ri == 1 and 1 <= c <= nx_cols - 2:
                    rw_glass_faces.append(f)

        if is_open_van:
            # Export exact single-source-of-truth opening corner coordinates for watertight portal & doors!
            # edge_ps = (0, 4, 5, 6, 7, 8) -> rear_grid[3] is pi=6 (z_belly=0.700), top of rear bumper!
            rear_open_meta = {
                "sill_l": rear_grid[3][1].co.copy(),
                "sill_r": rear_grid[3][nx_cols - 1].co.copy(),
                "sill_mid": rear_grid[3][nx_cols // 2].co.copy(),
                "shldr_l": rear_grid[4][1].co.copy(),
                "shldr_r": rear_grid[4][nx_cols - 1].co.copy(),
                "belt_l": rw_bot_row[1].co.copy(),
                "belt_r": rw_bot_row[nx_cols - 1].co.copy(),
                "head_l": rm2[1].co.copy(),
                "head_r": rm2[nx_cols - 1].co.copy(),
                "head_mid": rm2[nx_cols // 2].co.copy(),
                "top_l": rw_top_row[1].co.copy(),
                "top_r": rw_top_row[nx_cols - 1].co.copy(),
                "top_mid": rw_top_row[nx_cols // 2].co.copy(),
            }

    # 8) Recess Front Windshield, Rear Glass, Side Windows & Van Side Panel Indent!
    if ws_glass_faces:
        _recess_face_patch(bm, ws_glass_faces, mesh, uv_layer, depth=cabin_recess_depth,
                           pane_mat="Mat_VehicleGlass_Dark", rim_mat="Mat_Veh_V4_Trim",
                           rim_tile="dark_metal", tex_paths=tex_paths, sharp_border=True)
    if rw_glass_faces and not is_ajar:
        _recess_face_patch(bm, rw_glass_faces, mesh, uv_layer, depth=cabin_recess_depth,
                           pane_mat="Mat_VehicleGlass_Dark", rim_mat="Mat_Veh_V4_Trim",
                           rim_tile="dark_metal", tex_paths=tex_paths, sharp_border=True)
    for key, f_list in win_patches.items():
        valid_fs = [f for f in f_list if f.is_valid]
        if not valid_fs:
            continue
        if key.startswith("cargo_"):
            if is_police:
                # Recessed crew windows + police emblem panel stay cleanly flush on the van flank!
                # First split front crew bay vs solid rear bay? Handled via tag "win_r" on police!
                _recess_face_patch(bm, valid_fs, mesh, uv_layer, depth=0.012,
                                   pane_mat=mat_body, rim_mat=mat_body,
                                   tex_paths=tex_paths, sharp_border=True)
            else:
                # Subtle real stamped sheet-metal panel groove on Sprinter cargo flank!
                _recess_face_patch(bm, valid_fs, mesh, uv_layer, depth=0.012,
                                   pane_mat=mat_body, rim_mat="Mat_Veh_V4_Trim",
                                   rim_tile="dark_metal", tex_paths=tex_paths, sharp_border=True)
            continue
        if is_ajar and key == "win_f_l":
            # Left front window belongs to the detached open driver door!
            continue
        rdir = (-1.0, 0.0, 0.0) if key.endswith("_r") else (1.0, 0.0, 0.0)
        _recess_face_patch(bm, valid_fs, mesh, uv_layer, depth=cabin_recess_depth,
                           pane_mat="Mat_VehicleGlass_Dark", rim_mat="Mat_Veh_V4_Trim",
                           rim_tile="dark_metal", tex_paths=tex_paths, recess_dir=rdir, sharp_border=True)

    # 9) For Hatchback_Ajar: Extract exact curved driver door & rear tailgate, carve real jamb holes!
    extra_objs = []
    if is_ajar:
        door_fs = [f for f in bm.faces if f.is_valid and f[tag_layer] == 11]
        if door_fs:
            extra_objs.extend(_extract_and_hinge_ajar_door(
                bm, door_fs, mesh, uv_layer, spec, tex_paths, paint_tint, bb
            ))
        tg_fs = [f for f in bm.faces if f.is_valid and f[tag_layer] == 12]
        if tg_fs:
            extra_objs.extend(_extract_and_hinge_tailgate(
                bm, tg_fs, mesh, uv_layer, spec, gh_top_rows[-1][1], tex_paths, paint_tint, bb
            ))

    # 10) For WreckedCar: REAL asymmetric front-left crumple + split V-buckled hood + dark engine bay!
    if is_wrecked:
        _apply_wreck_crumple(bm, spec, tag_layer, mesh, uv_layer, tex_paths, paint_tint, bb)

    # Remove unused internal orphan vertices & recalc clean outward normals
    orphan_vs = [v for v in bm.verts if not v.link_faces]
    if orphan_vs:
        bmesh.ops.delete(bm, geom=orphan_vs, context="VERTS")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    _mark_sharp_by_angle_and_mat(bm, angle_deg=54.0)

    bm.to_mesh(mesh)
    bm.free()

    # Exact surface anchors computed from the same single-source-of-truth hull profile!
    meta = {
        "front_y_ctr": stations[0]["y"] - spec.get("nose_bulge", 0.068),
        "rear_y_ctr": stations[-1]["y"] + spec.get("tail_bulge", 0.052),
        "front_bumper_z": 0.5 * (stations[0]["z_bot"] + stations[0]["z_lower"]) + 0.03,
        "rear_bumper_z": 0.5 * (stations[-1]["z_lower"] + stations[-1]["z_belly"]) + 0.04,
        "mirror_station": eval_hull_station(spec, spec["mirror_y"]),
        "handle_f_station": eval_hull_station(spec, spec["handle_fy"]),
        "handle_r_station": eval_hull_station(spec, spec["handle_ry"]) if not is_van else None,
        "ws_bot_y": g_stations[0]["y_b"],
        "ws_top_y": g_stations[0]["y_r"],
        "ws_bot_z": eval_hull_station(spec, g_stations[0]["y_b"])["z_belt"],
        "ws_top_z": g_stations[0]["z_re"],
        "rw_bot_y": g_stations[-1]["y_b"],
        "rw_top_y": g_stations[-1]["y_r"],
        "rw_bot_z": eval_hull_station(spec, g_stations[-1]["y_b"])["z_belt"],
        "rw_top_z": g_stations[-1]["z_re"],
        "rear_open": rear_open_meta,
    }
    return [obj] + extra_objs, meta


def _extract_and_hinge_ajar_door(bm, door_fs, body_mesh, uv_layer, spec, tex_paths, paint_tint, bb):
    """Duplicates curved outer driver door skin, gives it real thickness + glass + inner card,
    deletes it from body shell, adds stamped door-jamb return lip, and swings it +40 deg outward!"""
    door_bm = bmesh.new()
    door_uv = door_bm.loops.layers.uv.verify()
    door_mesh = bpy.data.meshes.new("OpenDriverDoor_Mesh")
    door_obj = bpy.data.objects.new("OpenDriverDoor", door_mesh)
    bpy.context.collection.objects.link(door_obj)

    # Separate sheet-metal lower door faces from upper window-bay faces
    metal_fs = [f for f in door_fs if f.calc_center_median().z < spec["belt_pts"][3][1] + 0.08]
    win_fs = [f for f in door_fs if f not in metal_fs]

    vmap = {}
    for f in metal_fs:
        verts = []
        for v in f.verts:
            nv = vmap.get(v)
            if nv is None:
                nv = door_bm.verts.new(v.co)
                vmap[v] = nv
            verts.append(nv)
        nf = door_bm.faces.new(verts)
        _set_face_mat_uv(door_bm, nf, door_mesh, "Slot_CarPaint", door_uv,
                         tex_paths=tex_paths, paint_tint=paint_tint, body_bounds=bb, smooth=True)

    # Solidify door panel inward (+0.052m X) with clean inner upholstered trim card!
    orig_faces = list(door_bm.faces)
    res = bmesh.ops.extrude_face_region(door_bm, geom=orig_faces)
    inner_verts = [e for e in res["geom"] if isinstance(e, bmesh.types.BMVert)]
    for v in inner_verts:
        v.co.x += 0.052
    for f in door_bm.faces:
        if f not in orig_faces:
            f.normal_update()
            if f.normal.x > 0.6:
                _set_face_mat_uv(door_bm, f, door_mesh, "Mat_Veh_V4_Trim", door_uv,
                                 tex_paths=tex_paths, tile="interior_dash", smooth=True)
            else:
                _set_face_mat_uv(door_bm, f, door_mesh, "Slot_CarPaint", door_uv,
                                 tex_paths=tex_paths, paint_tint=paint_tint, body_bounds=bb, smooth=False)

    # Compute exact front door hinge & rotate door +40 deg outward around Z (+Z rule: +Y -> -X!)
    xs = [v.co.x for v in door_bm.verts]
    ys = [v.co.y for v in door_bm.verts]
    zs = [v.co.z for v in door_bm.verts]
    hinge = Vector((min(xs) + 0.02, min(ys), 0.5 * (min(zs) + max(zs))))
    ang = math.radians(40.0)
    rot_m = Matrix.Rotation(ang, 3, "Z")

    # Add exact contoured upper door window pane (from win_fs!) + slim outer door frame
    wvmap = {}
    for f in win_fs:
        verts = []
        for v in f.verts:
            nv = wvmap.get(v)
            if nv is None:
                nv = door_bm.verts.new(v.co + Vector((0.022, 0.0, 0.0)))
                wvmap[v] = nv
            verts.append(nv)
        gf = door_bm.faces.new(verts)
        _set_face_mat_uv(door_bm, gf, door_mesh, "Mat_VehicleGlass_Dark", door_uv, tex_paths=tex_paths, smooth=True)

    # Delete door faces from body shell and extrude doorway jamb inward for stamped metal look!
    fset = set(door_fs)
    bnd_edges = [e for f in fset for e in f.edges if sum(1 for lf in e.link_faces if lf in fset) == 1]
    bnd_verts = list({v for e in bnd_edges for v in e.verts})
    bnd_map = {v: bm.verts.new(v.co + Vector((0.068, 0.0, 0.0))) for v in bnd_verts}
    jamb_specs = []
    for f in fset:
        for loop in f.loops:
            if loop.edge in bnd_edges:
                jamb_specs.append((loop.vert, loop.link_loop_next.vert,
                                   bnd_map[loop.link_loop_next.vert], bnd_map[loop.vert]))
    bmesh.ops.delete(bm, geom=door_fs, context="FACES_ONLY")
    for v0, v1, nv1, nv0 in jamb_specs:
        try:
            jf = bm.faces.new((v0, v1, nv1, nv0))
            _set_face_mat_uv(bm, jf, body_mesh, "Mat_Veh_V4_Trim", uv_layer,
                             tex_paths=tex_paths, tile="dark_metal", smooth=False)
        except ValueError:
            pass

    # Slim black outer window frame tubing around extracted door window perimeter
    wf_set = set(win_fs)
    for f in wf_set:
        pass
    # Build top/front/rear slim frame members from the exact window verts
    if wvmap:
        wcos = [nv.co.copy() for nv in wvmap.values()]
        w_top = sorted(wcos, key=lambda c: -c.z)[:2]
        w_bot = sorted(wcos, key=lambda c: c.z)[:2]
        w_front = sorted(wcos, key=lambda c: c.y)[:2]
        w_rear = sorted(wcos, key=lambda c: -c.y)[:2]
        for (pa, pb), mat_f, rad in [
            ((w_top[0], w_top[1]), "Slot_CarPaint", 0.024),
            ((w_front[0], w_front[1]), "Mat_Veh_V4_Trim", 0.020),
            ((w_rear[0], w_rear[1]), "Mat_Veh_V4_Trim", 0.022),
        ]:
            dvec = pb - pa
            if dvec.length > 0.05:
                perp_y = dvec.normalized().cross(Vector((1.0, 0.0, 0.0)))
                if perp_y.length < 0.05:
                    perp_y = Vector((0.0, 0.0, 1.0))
                perp_y.normalize()
                tv = Vector((0.036, 0.0, 0.0))
                pv = perp_y * rad
                b0 = [door_bm.verts.new(pa - pv - tv * 0.5), door_bm.verts.new(pb - pv - tv * 0.5),
                      door_bm.verts.new(pb + pv - tv * 0.5), door_bm.verts.new(pa + pv - tv * 0.5)]
                b1 = [door_bm.verts.new(v.co + tv) for v in b0]
                for quad in ((b0[0], b0[1], b0[2], b0[3]), (b1[3], b1[2], b1[1], b1[0]),
                             (b0[0], b1[0], b1[1], b0[1]), (b0[1], b1[1], b1[2], b0[2]),
                             (b0[2], b1[2], b1[3], b0[3]), (b0[3], b1[3], b1[0], b0[0])):
                    try:
                        ff = door_bm.faces.new(quad)
                        _set_face_mat_uv(door_bm, ff, door_mesh, mat_f, door_uv, tex_paths=tex_paths,
                                         paint_tint=paint_tint, tile="dark_metal" if mat_f != "Slot_CarPaint" else None,
                                         body_bounds=bb if mat_f == "Slot_CarPaint" else None, smooth=False)
                    except ValueError:
                        pass

    # Rotate every vertex of the detached door about hinge by +40°!
    for v in door_bm.verts:
        v.co = hinge + rot_m @ (v.co - hinge)
    bmesh.ops.recalc_face_normals(door_bm, faces=door_bm.faces)
    _mark_sharp_by_angle_and_mat(door_bm, angle_deg=44.0)
    door_bm.to_mesh(door_mesh)
    door_bm.free()

    # Exterior handle rotated with door + inner armrest bar!
    arm_local = Vector((min(xs) + 0.085, 0.5 * (min(ys) + max(ys)), 0.5 * (min(zs) + max(zs)) + 0.06))
    arm_w = hinge + rot_m @ (arm_local - hinge)
    arm_o = make_bevel_box("OpenDoorArm", (0.048, 0.34, 0.052), loc=arm_w, rot=(0, 0, ang),
                           tile="interior_fabric", bevel=0.010, segs=1, tex_paths=tex_paths)
    hdl_local = Vector((min(xs) - 0.012, max(ys) - 0.16, max(zs) - 0.09))
    hdl_w = hinge + rot_m @ (hdl_local - hinge)
    hdl_o = make_bevel_box("OpenDoorHandle", (0.028, 0.145, 0.032), loc=hdl_w, rot=(0, 0, ang),
                           tile="dark_metal", bevel=0.008, segs=1, tex_paths=tex_paths)
    return [door_obj, arm_o, hdl_o]


def _extract_and_hinge_tailgate(bm, tg_fs, body_mesh, uv_layer, spec, roof_top_row, tex_paths, paint_tint, bb):
    """Cuts rear tailgate opening cleanly out of Hatchback rear, builds hollow trunk floor,
    thickens tailgate, adds glass + inner trim + 2 hydraulic gas struts, hinges UP +55°!"""
    tg_bm = bmesh.new()
    tg_uv = tg_bm.loops.layers.uv.verify()
    tg_mesh = bpy.data.meshes.new("OpenTailgate_Mesh")
    tg_obj = bpy.data.objects.new("OpenTailgate", tg_mesh)
    bpy.context.collection.objects.link(tg_obj)

    vmap = {}
    for f in tg_fs:
        verts = []
        for v in f.verts:
            nv = vmap.get(v)
            if nv is None:
                nv = tg_bm.verts.new(v.co)
                vmap[v] = nv
            verts.append(nv)
        nf = tg_bm.faces.new(verts)
        _set_face_mat_uv(tg_bm, nf, tg_mesh, "Slot_CarPaint", tg_uv,
                         tex_paths=tex_paths, paint_tint=paint_tint, body_bounds=bb, smooth=True)

    # Carve recessed rear glass directly on the detached tailgate BEFORE thickening!
    mid_fs = [f for f in tg_bm.faces if 1.02 < f.calc_center_median().z < 1.38]
    if mid_fs:
        _recess_face_patch(tg_bm, mid_fs, tg_mesh, tg_uv, depth=0.020,
                           pane_mat="Mat_VehicleGlass_Dark", rim_mat="Mat_Veh_V4_Trim",
                           rim_tile="dark_metal", tex_paths=tex_paths, recess_dir=(0.0, -1.0, -0.35))

    # Give tailgate real 0.048 m sheet-metal + inner trim thickness
    orig_fs = list(tg_bm.faces)
    res = bmesh.ops.extrude_face_region(tg_bm, geom=orig_fs)
    inner_vs = [e for e in res["geom"] if isinstance(e, bmesh.types.BMVert)]
    for v in inner_vs:
        v.co += Vector((0.0, -0.048, -0.022))
    for f in tg_bm.faces:
        if f not in orig_fs:
            f.normal_update()
            if f.normal.y < -0.5:
                _set_face_mat_uv(tg_bm, f, tg_mesh, "Mat_Veh_V4_Trim", tg_uv,
                                 tex_paths=tex_paths, tile="interior_dash", smooth=True)
            else:
                _set_face_mat_uv(tg_bm, f, tg_mesh, "Slot_CarPaint", tg_uv,
                                 tex_paths=tex_paths, paint_tint=paint_tint, body_bounds=bb, smooth=False)

    # Compute exact top hinge on roof header & swing tailgate +55° UP around +X!
    hinge_y = min(v.co.y for v in roof_top_row) + 0.02
    hinge_z = max(v.co.z for v in roof_top_row) - 0.02
    hinge = Vector((0.0, hinge_y, hinge_z))
    ang = math.radians(55.0)
    rot_m = Matrix.Rotation(ang, 3, "X")
    for v in tg_bm.verts:
        v.co = hinge + rot_m @ (v.co - hinge)
    bmesh.ops.recalc_face_normals(tg_bm, faces=tg_bm.faces)
    _mark_sharp_by_angle_and_mat(tg_bm, angle_deg=44.0)
    tg_bm.to_mesh(tg_mesh)
    tg_bm.free()

    # Delete rear tailgate faces from body shell & add clean jamb rim
    fset = set(tg_fs)
    bnd_edges = [e for f in fset for e in f.edges if sum(1 for lf in e.link_faces if lf in fset) == 1]
    bnd_verts = list({v for e in bnd_edges for v in e.verts})
    bnd_map = {v: bm.verts.new(v.co + Vector((0.0, -0.065, 0.0))) for v in bnd_verts}
    jamb_specs = []
    for f in fset:
        for loop in f.loops:
            if loop.edge in bnd_edges:
                jamb_specs.append((loop.vert, loop.link_loop_next.vert,
                                   bnd_map[loop.link_loop_next.vert], bnd_map[loop.vert]))
    bmesh.ops.delete(bm, geom=tg_fs, context="FACES_ONLY")
    for v0, v1, nv1, nv0 in jamb_specs:
        try:
            jf = bm.faces.new((v0, v1, nv1, nv0))
            _set_face_mat_uv(bm, jf, body_mesh, "Mat_Veh_V4_Trim", uv_layer,
                             tex_paths=tex_paths, tile="dark_metal", smooth=False)
        except ValueError:
            pass

    # Trunk floor & gas struts connecting rear jamb to raised tailgate!
    extras = [tg_obj]
    extras.append(make_bevel_box("TrunkFloor", (1.26, 0.78, 0.045), (0.0, 1.48, 0.62),
                                 tile="cargo_floor", bevel=0.008, segs=1, tex_paths=tex_paths))
    for sx in (-0.54, 0.54):
        extras.append(make_bevel_box(f"TrunkSide_{sx}", (0.055, 0.76, 0.34), (sx * 1.12, 1.48, 0.78),
                                     tile="interior_dash", bevel=0.008, segs=1, tex_paths=tex_paths))
        p_top = hinge + rot_m @ (Vector((sx, 1.62, 1.12)) - hinge)
        extras.append(make_strut(f"GasStrut_{sx}", (sx, 1.76, 0.96), p_top,
                                 w_x=0.016, w_y=0.016, tile="dark_metal", tex_paths=tex_paths, bevel=0.002))
    return extras


def _apply_wreck_crumple(bm, spec, tag_layer, mesh, uv_layer, tex_paths, paint_tint, bb):
    """Realistic front-left collision deformation & cleanly folded V-creased hood directly
    on the single monocoque Hatchback shell (ZERO boxy overlay slabs!)."""
    yf = spec["yf"]
    fold_y = spec.get("hood_fold_y", -1.46)
    # 1) Detach hood faces cleanly from the body edges so they buckle upward cleanly as a hinged sheet!
    hood_r_fs = [f for f in bm.faces if f.is_valid and f[tag_layer] == 9]
    hood_f_fs = [f for f in bm.faces if f.is_valid and f[tag_layer] == 10]
    hood_all = hood_r_fs + hood_f_fs
    hood_verts = list({v for f in hood_all for v in f.verts})
    # Move hood to a slight V-tent pop-up by copying its verts & shifting
    if hood_all:
        h_vmap = {v: bm.verts.new(v.co) for v in hood_verts}
        rear_pivot_y = max(v.co.y for v in hood_verts)
        for v_old, v_new in h_vmap.items():
            side_w = _clamp01((0.65 - v_new.co.x) / 1.45)
            if v_new.co.y >= fold_y:
                # Rear half pops UP cleanly around windshield cowl hinge (~14 deg!)
                dy = rear_pivot_y - v_new.co.y
                v_new.co.z += dy * 0.26 * (0.72 + 0.40 * side_w)
                v_new.co.y += 0.04 * side_w
            else:
                # Front half folds gently downward from the V-peak, ALWAYS clearing engine bay!
                dy_r = rear_pivot_y - fold_y
                z_peak = dy_r * 0.26
                dy_f = fold_y - v_new.co.y
                v_new.co.z += z_peak * (0.72 + 0.40 * side_w) - dy_f * 0.14
                v_new.co.y += 0.11 * (0.45 + 0.55 * side_w)
                v_new.co.x += 0.04 * side_w
        # Build top + solid dark underside faces of buckled hood
        new_top = []
        for f in hood_all:
            nv = [h_vmap[v] for v in f.verts]
            nf = bm.faces.new(nv)
            _set_face_mat_uv(bm, nf, mesh, "Slot_CarPaint", uv_layer,
                             tex_paths=tex_paths, paint_tint=paint_tint, body_bounds=bb, smooth=True)
            new_top.append(nf)
        # Extrude thin 2.0 cm underside thickness for real sheet-metal edge
        u_map = {v: bm.verts.new(v.co + Vector((0.0, 0.0, -0.020))) for v in h_vmap.values()}
        for f in new_top:
            uf = bm.faces.new([u_map[v] for v in reversed(f.verts)])
            _set_face_mat_uv(bm, uf, mesh, "Mat_Veh_V4_Trim", uv_layer,
                             tex_paths=tex_paths, tile="dark_metal", smooth=False)
        bmesh.ops.delete(bm, geom=hood_all, context="FACES_ONLY")

    # 2) Smooth C2 asymmetric front-left crash crumple on remaining front chassis vertices!
    for v in bm.verts:
        if v.co.y < -1.04 and not (v.co.z > 0.90 and v.co.y > -1.45):
            t = _clamp01((-1.04 - v.co.y) / (abs(yf) - 1.04))
            side_w = _clamp01((0.52 - v.co.x) / 1.42)
            # Don't crush detached buckled hood again overly
            push = (t ** 1.5) * (0.35 + 0.65 * side_w)
            v.co.y += 0.28 * push
            v.co.x += 0.095 * push * (1.0 if v.co.x < 0.0 else 0.2)
            if v.co.z < 0.86 and v.co.z > 0.32:
                v.co.z -= 0.075 * push


# ---------------------------------------------------------------------------
# Full Dark Interior (Strictly Clamped Inside Cabin Walls -> ZERO Clipping!)
# ---------------------------------------------------------------------------

def add_fitted_interior(objs, spec, g_stations, tex_paths, include_rear_bench=True,
                        bulkhead_y=None, rear_cargo_open=False, rear_open_meta=None,
                        paint_tint=(0.68, 0.70, 0.68, 1.0)):
    y_ws_b = g_stations[0]["y_b"]
    y_ws_t = g_stations[0]["y_r"]
    y_last_b = g_stations[-1]["y_b"]
    z_belt = eval_hull_station(spec, y_ws_b)["z_belt"]
    z_roof = spec["z_roof_max"]
    w_in = spec["w"] - spec.get("belt_in", 0.095) * 2.0 - 0.14
    z_floor = max(spec["sill_z"] + 0.08, z_belt - 0.56)

    cab_end = bulkhead_y if bulkhead_y is not None else (y_last_b - 0.18)
    cab_len = max(0.75, cab_end - (y_ws_b + 0.06))
    cab_mid_y = (y_ws_b + 0.06) + cab_len * 0.5

    # Floor pan & center console
    objs.append(make_bevel_box("IntFloor", (w_in - 0.06, cab_len, 0.055),
                               (0.0, cab_mid_y, z_floor), tile="interior_dash", tex_paths=tex_paths, bevel=0.01, segs=1))
    objs.append(make_bevel_box("IntConsole", (0.18, min(0.95, cab_len * 0.60), 0.22),
                               (0.0, y_ws_b + 0.54, z_floor + 0.13), tile="interior_dash", tex_paths=tex_paths, bevel=0.02, segs=1))

    # Dashboard + instrument cluster + rearview mirror
    dash_y = y_ws_b + 0.20
    objs.append(make_bevel_box("IntDash", (w_in - 0.06, 0.36, 0.24),
                               (0.0, dash_y, z_belt - 0.10), tile="interior_dash", tex_paths=tex_paths, bevel=0.035, segs=2))
    objs.append(make_bevel_box("IntCluster", (0.30, 0.12, 0.09),
                               (-0.34, dash_y + 0.05, z_belt + 0.01), tile="interior_dash", tex_paths=tex_paths, bevel=0.015, segs=1))
    objs.append(make_bevel_box("RearviewMirror", (0.17, 0.035, 0.052),
                               (0.0, y_ws_t + 0.10, z_roof - 0.12), tile="dark_metal", tex_paths=tex_paths, bevel=0.006, segs=1))

    # LHD Steering wheel (-X)
    sw_loc = (-0.34, dash_y + 0.28, z_belt - 0.02)
    objs.append(make_cyl_part("SteerCol", 0.028, 0.022, 0.16,
                              loc=(sw_loc[0], sw_loc[1] - 0.07, sw_loc[2] - 0.02),
                              rot=(1.22, 0, 0), segs=10, tile="dark_metal", tex_paths=tex_paths))
    bm_sw = bmesh.new()
    maj_r, min_r = 0.155, 0.017
    sw_segs, tube_segs = 14, 6
    rot_m = Euler((1.22, 0, 0), "XYZ").to_matrix()
    rings_sw = []
    for i in range(sw_segs):
        a = i * (2.0 * math.pi / sw_segs)
        cp = Vector((math.cos(a) * maj_r, math.sin(a) * maj_r, 0.0))
        rd = Vector((math.cos(a), math.sin(a), 0.0))
        rings_sw.append([
            bm_sw.verts.new(Vector(sw_loc) + rot_m @ (cp + rd * (math.cos(j * 2 * math.pi / tube_segs) * min_r)
                                                      + Vector((0, 0, math.sin(j * 2 * math.pi / tube_segs) * min_r))))
            for j in range(tube_segs)
        ])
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

    # 2 Front bucket seats strictly inside cabin
    seat_y = y_ws_b + 0.68
    seat_z = z_floor + 0.13
    for sx in (-1.0, 1.0):
        px = sx * min(0.36, (w_in - 0.36) * 0.42)
        objs.append(make_bevel_box(f"SeatCush_{sx}", (0.42, 0.44, 0.11),
                                   (px, seat_y, seat_z), tile="interior_fabric", tex_paths=tex_paths, bevel=0.025, segs=1))
        objs.append(make_bevel_box(f"SeatBack_{sx}", (0.40, 0.12, 0.48),
                                   (px, seat_y + 0.20, seat_z + 0.26), rot=(-0.22, 0, 0),
                                   tile="interior_fabric", tex_paths=tex_paths, bevel=0.025, segs=1))
        objs.append(make_bevel_box(f"Headrest_{sx}", (0.21, 0.09, 0.15),
                                   (px, seat_y + 0.26, seat_z + 0.58), rot=(-0.15, 0, 0),
                                   tile="interior_fabric", tex_paths=tex_paths, bevel=0.025, segs=1))

    if include_rear_bench:
        ry = min(y_last_b - 0.58, seat_y + 0.88)
        objs.append(make_bevel_box("RearCush", (w_in - 0.16, 0.44, 0.12),
                                   (0.0, ry, seat_z + 0.01), tile="interior_fabric", tex_paths=tex_paths, bevel=0.025, segs=1))
        objs.append(make_bevel_box("RearBack", (w_in - 0.16, 0.12, 0.46),
                                   (0.0, ry + 0.20, seat_z + 0.26), rot=(-0.18, 0, 0),
                                   tile="interior_fabric", tex_paths=tex_paths, bevel=0.025, segs=1))
        for hx_r in (-0.36, 0.36):
            objs.append(make_bevel_box(f"RearHR_{hx_r:.2f}", (0.20, 0.085, 0.14),
                                       (hx_r, ry + 0.24, seat_z + 0.56), tile="interior_fabric", tex_paths=tex_paths, bevel=0.02, segs=1))

    if bulkhead_y is not None and not rear_cargo_open:
        h_bh = z_roof - z_floor - 0.18
        objs.append(make_bevel_box("CabBulkhead", (w_in - 0.04, 0.05, h_bh),
                                   (0.0, bulkhead_y, z_floor + h_bh * 0.5 + 0.03),
                                   tile="dark_metal", tex_paths=tex_paths, bevel=0.008, segs=1))

    if rear_cargo_open:
        # Watertight, single-sided Unity backface-proof Mercedes Sprinter / VW Crafter cargo bay!
        # Every seam connects flush to the exact outer doorway vertices from meta["rear_open"].
        ro = rear_open_meta
        y0_c = bulkhead_y
        y1_sill = ro["sill_r"].y + 0.006 if ro else spec["yr"] + 0.01
        y1_belt = ro["belt_r"].y + 0.006 if ro else spec["yr"] + 0.01
        y1_head = ro["head_r"].y + 0.006 if ro else spec["yr"] - 0.08
        y1_top = ro["top_r"].y + 0.006 if ro else spec["yr"] - 0.11

        z_floor_top = ro["sill_mid"].z - 0.018 if ro else 0.682
        z_belt_c = ro["belt_r"].z if ro else 1.30
        z_ceil_bot = (ro["head_mid"].z + 0.024) if ro else (z_roof - 0.11)
        z_ceil_side = (ro["head_r"].z + 0.020) if ro else (z_roof - 0.13)
        z_ceil_top = z_roof - 0.032  # Safely inside outer roof shell (2.36..2.43) -> ZERO Z-fighting!
        z_ceil_top_c = z_roof + 0.010

        # Inner wall coordinates (strictly inside outer tumblehome, wider than rear doorway jambs!)
        x_in_f_bot, x_out_f_bot = 0.855, 0.905
        x_in_f_blt, x_out_f_blt = 0.840, 0.890
        x_in_f_top, x_out_f_top = 0.775, 0.825
        x_in_r_bot, x_out_r_bot = 0.835, 0.885
        x_in_r_blt, x_out_r_blt = 0.820, 0.870
        x_in_r_top, x_out_r_top = 0.755, 0.805

        bb_clean = (0.0, 2.50, spec["yf"], spec["yr"])  # Keeps z >= 0.68 safely above dirt band V=0.22!
        clean_rub = dict(tile="bumper_plastic", sub_v=(0.22, 0.78), tex_paths=tex_paths, smooth=False)
        clean_liner = dict(tile="interior_fabric", sub_u=(0.24, 0.76), tex_paths=tex_paths, smooth=False)
        clean_kick = dict(tile="interior_dash", sub_v=(0.06, 0.60), tex_paths=tex_paths, smooth=False)
        clean_wood = dict(tile="cargo_floor", sub_u=(0.30, 0.70), tex_paths=tex_paths, smooth=False)

        # 1) Solid Cargo Floor (phenolic plywood planks + aluminum L-tracks) spanning wall-to-wall!
        y_fl_end = y1_sill - 0.02
        fl_len = y_fl_end - y0_c
        fl_mid = 0.5 * (y0_c + y_fl_end)
        objs.append(make_bevel_box("CargoFloor", (1.76, fl_len, 0.056),
                                   (0.0, fl_mid, z_floor_top - 0.028),
                                   tile="cargo_floor", bevel=0.004, segs=1, tex_paths=tex_paths, smooth=False))
        # Wide brushed stainless rear loading sill plate closing CargoFloor seamlessly to outer bumper lip!
        sill_y0 = y_fl_end - 0.08
        sill_y1 = y1_sill + 0.012
        objs.append(make_bevel_box("RearThresholdPlate", (1.68, sill_y1 - sill_y0, 0.048),
                                   (0.0, 0.5 * (sill_y0 + sill_y1), z_floor_top - 0.008),
                                   tile="chrome_exhaust", sub_v=(0.12, 0.88), bevel=0.006, segs=1,
                                   tex_paths=tex_paths, smooth=False))
        objs.append(make_bevel_box("RearSillSeal", (1.58, 0.030, 0.018),
                                   (0.0, y1_sill - 0.025, z_floor_top + 0.016),
                                   bevel=0.003, segs=1, **clean_rub))

        # 2) Full-height tapered LEFT & RIGHT Cargo Inner Walls (lower + upper bands, zero gaps!)
        for sx in (-1.0, 1.0):
            # Lower wall (floor -> belt): outer face strictly inside body skin!
            objs.append(make_hexa_prism(
                f"CargoWallLow_{sx}",
                [(sx * x_in_f_bot, y0_c - 0.02, z_floor_top - 0.03),
                 (sx * x_out_f_bot, y0_c - 0.02, z_floor_top - 0.03),
                 (sx * x_out_f_blt, y0_c - 0.02, z_belt_c + 0.02),
                 (sx * x_in_f_blt, y0_c - 0.02, z_belt_c + 0.02)],
                [(sx * x_in_r_bot, y1_sill - 0.01, z_floor_top - 0.03),
                 (sx * x_out_r_bot, y1_sill - 0.01, z_floor_top - 0.03),
                 (sx * x_out_r_blt, y1_belt - 0.01, z_belt_c + 0.02),
                 (sx * x_in_r_blt, y1_belt - 0.01, z_belt_c + 0.02)],
                **clean_kick,
            ))
            # Upper wall (belt -> ceiling): follows tumblehome snugly, closes flush into CargoCeiling!
            objs.append(make_hexa_prism(
                f"CargoWallUp_{sx}",
                [(sx * x_in_f_blt, y0_c - 0.02, z_belt_c),
                 (sx * x_out_f_blt, y0_c - 0.02, z_belt_c),
                 (sx * x_out_f_top, y0_c - 0.02, z_ceil_top + 0.01),
                 (sx * x_in_f_top, y0_c - 0.02, z_ceil_side)],
                [(sx * x_in_r_blt, y1_belt - 0.01, z_belt_c),
                 (sx * x_out_r_blt, y1_belt - 0.01, z_belt_c),
                 (sx * x_out_r_top, y1_head - 0.01, z_ceil_top + 0.01),
                 (sx * x_in_r_top, y1_head - 0.01, z_ceil_side)],
                mat="Slot_CarPaint", body_bounds=bb_clean, tex_paths=tex_paths,
                paint_tint=paint_tint, smooth=False,
            ))
            # Protective wooden scuff battens / slats along inner cargo wall (iconic EU delivery van!)
            for sz_b in (1.06, 1.62):
                t_up = max(0.0, (sz_b - z_belt_c) / max(0.1, z_ceil_side - z_belt_c))
                xf_s = x_in_f_blt + (x_in_f_top - x_in_f_blt) * t_up if sz_b > z_belt_c else x_in_f_bot
                xr_s = x_in_r_blt + (x_in_r_top - x_in_r_blt) * t_up if sz_b > z_belt_c else x_in_r_bot
                y_end_s = y1_head - 0.08 if sz_b > z_belt_c else y1_sill - 0.09
                objs.append(make_hexa_prism(
                    f"CargoSlat_{sx}_{sz_b:.2f}",
                    [(sx * (xf_s - 0.020), y0_c + 0.04, sz_b - 0.045),
                     (sx * (xf_s + 0.005), y0_c + 0.04, sz_b - 0.045),
                     (sx * (xf_s + 0.005), y0_c + 0.04, sz_b + 0.045),
                     (sx * (xf_s - 0.020), y0_c + 0.04, sz_b + 0.045)],
                    [(sx * (xr_s - 0.020), y_end_s, sz_b - 0.045),
                     (sx * (xr_s + 0.005), y_end_s, sz_b - 0.045),
                     (sx * (xr_s + 0.005), y_end_s, sz_b + 0.045),
                     (sx * (xr_s - 0.020), y_end_s, sz_b + 0.045)],
                    bevel=0.003, **clean_wood,
                ))
            # Clean rounded-chamfer rear wheel-arch protective box (100% covers rusty inner wheelhouse!)
            y_ra = spec["y_ra"]
            objs.append(make_bevel_box(
                f"CargoWheelArch_{sx}", (0.28, 1.04, 0.24),
                (sx * 0.77, y_ra, z_floor_top + 0.080),
                bevel=0.028, segs=2, **clean_rub,
            ))

        # 3) FULL SOLID WATER-TIGHT CARGO CEILING (eliminates open sky backface hole completely!)
        y_ce_end = y1_head - 0.005
        for side_s in (-1.0, 1.0):
            # Two angled halves forming a subtle crowned ceiling slab with ZERO gaps to side walls!
            x_e_f = side_s * (x_out_f_top - 0.002)
            x_e_r = side_s * (x_out_r_top - 0.002)
            objs.append(make_hexa_prism(
                f"CargoCeiling_{side_s}",
                [(0.0, y0_c - 0.03, z_ceil_bot),
                 (x_e_f, y0_c - 0.03, z_ceil_side),
                 (x_e_f, y0_c - 0.03, z_ceil_top),
                 (0.0, y0_c - 0.03, z_ceil_top_c)],
                [(0.0, y_ce_end, z_ceil_bot),
                 (x_e_r, y_ce_end, z_ceil_side),
                 (x_e_r, y_ce_end, z_ceil_top),
                 (0.0, y_ce_end, z_ceil_top_c)],
                **clean_liner,
            ))

        # 4) 5 Continuous Structural Steel Wall + Ceiling Ribs (flush underneath CargoCeiling!)
        rib_ys = (-0.18, 0.48, 1.14, 1.80, 2.38)
        for ry_rib in rib_ys:
            t_y = (ry_rib - y0_c) / max(0.1, y_ce_end - y0_c)
            xi_blt = x_in_f_blt + (x_in_r_blt - x_in_f_blt) * t_y
            xi_top = x_in_f_top + (x_in_r_top - x_in_f_top) * t_y
            xi_bot = x_in_f_bot + (x_in_r_bot - x_in_f_bot) * t_y
            # Ceiling bow rib hugging flush against ceiling liner (two pitched halves + center tie)
            for side_s in (-1.0, 1.0):
                objs.append(make_hexa_prism(
                    f"CargoCeilingRib_{side_s}_{ry_rib:.2f}",
                    [(0.0, ry_rib - 0.028, z_ceil_bot - 0.032),
                     (side_s * (xi_top + 0.01), ry_rib - 0.028, z_ceil_side - 0.030),
                     (side_s * (xi_top + 0.01), ry_rib - 0.028, z_ceil_side + 0.012),
                     (0.0, ry_rib - 0.028, z_ceil_bot + 0.012)],
                    [(0.0, ry_rib + 0.028, z_ceil_bot - 0.032),
                     (side_s * (xi_top + 0.01), ry_rib + 0.028, z_ceil_side - 0.030),
                     (side_s * (xi_top + 0.01), ry_rib + 0.028, z_ceil_side + 0.012),
                     (0.0, ry_rib + 0.028, z_ceil_bot + 0.012)],
                    mat="Slot_CarPaint", body_bounds=bb_clean, tex_paths=tex_paths,
                    paint_tint=paint_tint, smooth=False,
                ))
            # Vertical wall ribs seamlessly meeting ceiling bow ribs
            for sx in (-1.0, 1.0):
                objs.append(make_hexa_prism(
                    f"CargoWallRib_{sx}_{ry_rib:.2f}",
                    [(sx * (xi_bot - 0.026), ry_rib - 0.028, z_floor_top),
                     (sx * (xi_bot + 0.006), ry_rib - 0.028, z_floor_top),
                     (sx * (xi_blt + 0.006), ry_rib - 0.028, z_belt_c),
                     (sx * (xi_blt - 0.026), ry_rib - 0.028, z_belt_c)],
                    [(sx * (xi_bot - 0.026), ry_rib + 0.028, z_floor_top),
                     (sx * (xi_bot + 0.006), ry_rib + 0.028, z_floor_top),
                     (sx * (xi_blt + 0.006), ry_rib + 0.028, z_belt_c),
                     (sx * (xi_blt - 0.026), ry_rib + 0.028, z_belt_c)],
                    mat="Slot_CarPaint", body_bounds=bb_clean, tex_paths=tex_paths,
                    paint_tint=paint_tint, smooth=False,
                ))
                objs.append(make_hexa_prism(
                    f"CargoWallRibUp_{sx}_{ry_rib:.2f}",
                    [(sx * (xi_blt - 0.026), ry_rib - 0.028, z_belt_c),
                     (sx * (xi_blt + 0.006), ry_rib - 0.028, z_belt_c),
                     (sx * (xi_top + 0.006), ry_rib - 0.028, z_ceil_side + 0.005),
                     (sx * (xi_top - 0.026), ry_rib - 0.028, z_ceil_side - 0.025)],
                    [(sx * (xi_blt - 0.026), ry_rib + 0.028, z_belt_c),
                     (sx * (xi_blt + 0.006), ry_rib + 0.028, z_belt_c),
                     (sx * (xi_top + 0.006), ry_rib + 0.028, z_ceil_side + 0.005),
                     (sx * (xi_top - 0.026), ry_rib + 0.028, z_ceil_side - 0.025)],
                    mat="Slot_CarPaint", body_bounds=bb_clean, tex_paths=tex_paths,
                    paint_tint=paint_tint, smooth=False,
                ))
        # Subtle centered ceiling LED dome lamp housing (exact midpoint between ribs 0.48 and 1.14)
        objs.append(make_bevel_box("CargoDomeBezel", (0.14, 0.24, 0.022), (0.0, 0.81, z_ceil_bot - 0.010),
                                   bevel=0.004, segs=1, **clean_rub))
        objs.append(make_bevel_box("CargoDomeLens", (0.10, 0.20, 0.018), (0.0, 0.81, z_ceil_bot - 0.015),
                                   tile="chrome_exhaust", sub_v=(0.15, 0.85), bevel=0.003, segs=1,
                                   tex_paths=tex_paths, smooth=False))

        # 5) Full-height sealed CabBulkhead (lower dark panel + upper painted steel + stamped ribs + cab window!)
        objs.append(make_hexa_prism(
            "CabBulkheadLow",
            [(-x_out_f_bot, y0_c - 0.03, z_floor_top - 0.03),
             ( x_out_f_bot, y0_c - 0.03, z_floor_top - 0.03),
             ( x_out_f_blt, y0_c - 0.03, z_belt_c + 0.02),
             (-x_out_f_blt, y0_c - 0.03, z_belt_c + 0.02)],
            [(-x_out_f_bot, y0_c + 0.025, z_floor_top - 0.03),
             ( x_out_f_bot, y0_c + 0.025, z_floor_top - 0.03),
             ( x_out_f_blt, y0_c + 0.025, z_belt_c + 0.02),
             (-x_out_f_blt, y0_c + 0.025, z_belt_c + 0.02)],
            **clean_kick,
        ))
        objs.append(make_hexa_prism(
            "CabBulkheadUp",
            [(-x_out_f_blt, y0_c - 0.03, z_belt_c),
             ( x_out_f_blt, y0_c - 0.03, z_belt_c),
             ( x_out_f_top, y0_c - 0.03, z_ceil_top + 0.01),
             (-x_out_f_top, y0_c - 0.03, z_ceil_top + 0.01)],
            [(-x_out_f_blt, y0_c + 0.025, z_belt_c),
             ( x_out_f_blt, y0_c + 0.025, z_belt_c),
             ( x_out_f_top, y0_c + 0.025, z_ceil_top + 0.01),
             (-x_out_f_top, y0_c + 0.025, z_ceil_top + 0.01)],
            mat="Slot_CarPaint", body_bounds=bb_clean, tex_paths=tex_paths,
            paint_tint=paint_tint, smooth=False,
        ))
        for bz_rib in (0.96, 1.22, 1.48, 2.08):
            objs.append(make_bevel_box(f"BulkheadRib_{bz_rib:.2f}", (1.52, 0.024, 0.042),
                                       (0.0, y0_c + 0.032, bz_rib),
                                       mat="Slot_CarPaint", body_bounds=bb_clean, bevel=0.005, segs=1,
                                       tex_paths=tex_paths, paint_tint=paint_tint, smooth=False))
        # Framed cab bulkhead window with 3 slim vertical steel grille bars
        objs.append(make_bevel_box("BulkheadWinFrame", (0.74, 0.032, 0.42),
                                   (0.0, y0_c + 0.028, 1.78), bevel=0.006, segs=1, **clean_rub))
        objs.append(make_bevel_box("BulkheadWinGlass", (0.66, 0.022, 0.34),
                                   (0.0, y0_c + 0.034, 1.78), mat="Mat_VehicleGlass_Dark",
                                   bevel=0.0, segs=1, tex_paths=tex_paths, smooth=False))
        for gx_b in (-0.18, 0.0, 0.18):
            objs.append(make_bevel_box(f"BulkheadBar_{gx_b:.2f}", (0.016, 0.016, 0.35),
                                       (gx_b, y0_c + 0.048, 1.78), bevel=0.002, segs=1, **clean_rub))

        # 6) Watertight Rear Door Portal Frame (zero protruding outer edges, zero cylindrical bars!)
        if ro is not None:
            sl, sr = ro["sill_l"], ro["sill_r"]
            bl, br = ro["belt_l"], ro["belt_r"]
            hl, hr = ro["head_l"], ro["head_r"]
            tl, tr = ro["top_l"], ro["top_r"]
            hm, tm = ro["head_mid"], ro["top_mid"]

            # Left & Right D-pillar jamb housings (wrap outer rear edge cleanly inward to CargoWall!)
            for sx, ps, pb, ph, pt in ((-1.0, sl, bl, hl, tl), (1.0, sr, br, hr, tr)):
                # Outer X overlaps cleanly into CargoWall (still strictly inside outer skin!); inner X frames doorway!
                s_out = sx * (x_out_r_bot - 0.002)
                s_in = ps.x - sx * 0.036
                b_out = sx * (x_out_r_blt - 0.002)
                b_in = pb.x - sx * 0.036
                h_out = sx * (x_out_r_top - 0.002)
                h_in = ph.x - sx * 0.030
                t_out = sx * (x_out_r_top - 0.002)
                t_in = pt.x - sx * 0.030
                # Lower D-pillar jamb (sill -> belt)
                objs.append(make_hexa_prism(
                    f"RearJambLow_{sx}",
                    [(s_in, ps.y - 0.11, z_floor_top - 0.03),
                     (s_out, ps.y - 0.11, z_floor_top - 0.03),
                     (s_out, ps.y + 0.010, z_floor_top - 0.03),
                     (s_in, ps.y + 0.010, z_floor_top - 0.03)],
                    [(b_in, pb.y - 0.11, pb.z + 0.01),
                     (b_out, pb.y - 0.11, pb.z + 0.01),
                     (b_out, pb.y + 0.010, pb.z + 0.01),
                     (b_in, pb.y + 0.010, pb.z + 0.01)],
                    mat="Slot_CarPaint", body_bounds=bb_clean, tex_paths=tex_paths,
                    paint_tint=paint_tint, smooth=False,
                ))
                # Upper D-pillar jamb (belt -> top roof header, seals cleanly against CargoCeiling!)
                objs.append(make_hexa_prism(
                    f"RearJambUp_{sx}",
                    [(b_in, pb.y - 0.11, pb.z - 0.01),
                     (b_out, pb.y - 0.11, pb.z - 0.01),
                     (b_out, pb.y + 0.010, pb.z - 0.01),
                     (b_in, pb.y + 0.010, pb.z - 0.01)],
                    [(t_in, pt.y - 0.11, z_ceil_top + 0.01),
                     (t_out, pt.y - 0.11, z_ceil_top + 0.01),
                     (t_out, pt.y + 0.010, z_ceil_top + 0.01),
                     (t_in, pt.y + 0.010, z_ceil_top + 0.01)],
                    mat="Slot_CarPaint", body_bounds=bb_clean, tex_paths=tex_paths,
                    paint_tint=paint_tint, smooth=False,
                ))
                # Crisp vertical rubber weatherstrip gasket seated along inner doorway reveal!
                objs.append(make_hexa_prism(
                    f"RearSealLow_{sx}",
                    [(s_in - sx * 0.022, ps.y - 0.048, z_floor_top),
                     (s_in + sx * 0.012, ps.y - 0.048, z_floor_top),
                     (s_in + sx * 0.012, ps.y - 0.008, z_floor_top),
                     (s_in - sx * 0.022, ps.y - 0.008, z_floor_top)],
                    [(b_in - sx * 0.022, pb.y - 0.048, pb.z + 0.005),
                     (b_in + sx * 0.012, pb.y - 0.048, pb.z + 0.005),
                     (b_in + sx * 0.012, pb.y - 0.008, pb.z + 0.005),
                     (b_in - sx * 0.022, pb.y - 0.008, pb.z + 0.005)],
                    **clean_rub,
                ))
                objs.append(make_hexa_prism(
                    f"RearSealUp_{sx}",
                    [(b_in - sx * 0.022, pb.y - 0.048, pb.z - 0.005),
                     (b_in + sx * 0.012, pb.y - 0.048, pb.z - 0.005),
                     (b_in + sx * 0.012, pb.y - 0.008, pb.z - 0.005),
                     (b_in - sx * 0.022, pb.y - 0.008, pb.z - 0.005)],
                    [(h_in - sx * 0.022, ph.y - 0.048, ph.z + 0.005),
                     (h_in + sx * 0.012, ph.y - 0.048, ph.z + 0.005),
                     (h_in + sx * 0.012, ph.y - 0.008, ph.z + 0.005),
                     (h_in - sx * 0.022, ph.y - 0.008, ph.z + 0.005)],
                    **clean_rub,
                ))

            # Solid upper RearDoorHeader lintel (2 arched halves capping ri==2 & sealing CargoCeiling!)
            for side_s, ph, pt in ((-1.0, hl, tl), (1.0, hr, tr)):
                x_e = side_s * (x_out_r_top - 0.002)
                objs.append(make_hexa_prism(
                    f"RearDoorHeader_{side_s}",
                    [(0.0, hm.y - 0.12, hm.z - 0.010),
                     (x_e, ph.y - 0.12, ph.z - 0.010),
                     (x_e, pt.y - 0.12, z_ceil_top + 0.01),
                     (0.0, tm.y - 0.12, z_ceil_top_c + 0.01)],
                    [(0.0, hm.y + 0.014, hm.z - 0.010),
                     (x_e, ph.y + 0.014, ph.z - 0.010),
                     (x_e, pt.y + 0.014, z_ceil_top + 0.01),
                     (0.0, tm.y + 0.014, z_ceil_top_c + 0.01)],
                    mat="Slot_CarPaint", body_bounds=bb_clean, tex_paths=tex_paths,
                    paint_tint=paint_tint, smooth=False,
                ))
                objs.append(make_hexa_prism(
                    f"RearHeaderSeal_{side_s}",
                    [(0.0, hm.y - 0.048, hm.z - 0.028),
                     (ph.x - side_s * 0.018, ph.y - 0.048, ph.z - 0.028),
                     (ph.x - side_s * 0.018, ph.y - 0.048, ph.z + 0.006),
                     (0.0, hm.y - 0.048, hm.z + 0.006)],
                    [(0.0, hm.y - 0.008, hm.z - 0.028),
                     (ph.x - side_s * 0.018, ph.y - 0.008, ph.z - 0.028),
                     (ph.x - side_s * 0.018, ph.y - 0.008, ph.z + 0.006),
                     (0.0, hm.y - 0.008, hm.z + 0.006)],
                    **clean_rub,
                ))


# ---------------------------------------------------------------------------
# Refined 20-Segment Detailed Wheels (Tread + Sidewall + 5/6-Spoke Alloy + Brake Disc)
# ---------------------------------------------------------------------------

def add_detailed_wheel(objs, x, y, wheel_r=0.325, tire_w=0.22, tex_paths=None, utility_steel=False):
    side = -1.0 if x < 0 else 1.0
    rim_r = wheel_r * 0.63
    hw = tire_w * 0.5
    segs = 20

    prof = [
        (-hw * 0.80, rim_r),
        (-hw * 0.96, rim_r + (wheel_r - rim_r) * 0.42),
        (-hw * 0.84, wheel_r * 0.985),
        (-hw * 0.68, wheel_r),
        ( hw * 0.68, wheel_r),
        ( hw * 0.84, wheel_r * 0.985),
        ( hw * 0.96, rim_r + (wheel_r - rim_r) * 0.42),
        ( hw * 0.80, rim_r),
    ]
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
        if abs(f.normal.x) < 0.48:
            for l in f.loops:
                ang = math.atan2(l.vert.co.z - wheel_r, l.vert.co.y - y)
                tx = (ang + math.pi) / (2.0 * math.pi)
                ty = (l.vert.co.x - (x - hw)) / max(1e-4, tire_w)
                l[uv].uv = (ut0 + (tx * 3.0 % 1.0) * (ut1 - ut0), vt0 + _clamp01(ty) * (vt1 - vt0))
        else:
            for l in f.loops:
                tx = (l.vert.co.y - (y - wheel_r)) / (2.0 * wheel_r)
                ty = l.vert.co.z / (2.0 * wheel_r)
                l[uv].uv = (us0 + _clamp01(tx) * (us1 - us0), vs0 + _clamp01(ty) * (vs1 - vs0))
    mt = bpy.data.meshes.new(f"Tire_{x:.2f}_{y:.2f}")
    bm_t.to_mesh(mt)
    bm_t.free()
    ot = bpy.data.objects.new(f"Tire_{x:.2f}_{y:.2f}", mt)
    bpy.context.collection.objects.link(ot)
    ot.data.materials.append(get_vehicle_mat("Mat_Veh_V4_Trim", tex_paths=tex_paths))
    objs.append(ot)

    rim_x_out = x + side * (hw * 0.80)
    rim_x_in = x + side * (hw * 0.34)
    rim_tile = "dark_metal" if utility_steel else "alloy_rim"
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

    n_spokes = 6 if utility_steel else 5
    hub_x = x + side * (hw * 0.56)
    objs.append(make_cyl_part(f"Hub_{x:.2f}_{y:.2f}", rim_r * 0.30, rim_r * 0.24, 0.055,
                              loc=(hub_x + side * 0.014, y, wheel_r), rot=(0, math.pi * 0.5, 0),
                              segs=12, tile=rim_tile, tex_paths=tex_paths))
    for k in range(n_spokes):
        a = k * (2.0 * math.pi / n_spokes) + (0.2 if utility_steel else 0.0)
        sy = y + math.cos(a) * (rim_r * 0.54)
        sz = wheel_r + math.sin(a) * (rim_r * 0.54)
        objs.append(make_bevel_box(f"Spoke_{k}_{x:.2f}_{y:.2f}",
                                   (0.036, rim_r * 0.62, 0.062 if utility_steel else 0.046),
                                   loc=(rim_x_out - side * 0.030, sy, sz), rot=(a, side * 0.14, 0),
                                   tile=rim_tile, bevel=0.0, segs=1, tex_paths=tex_paths))

    disc_x = x + side * (hw * 0.16)
    objs.append(make_cyl_part(f"BrakeDisc_{x:.2f}_{y:.2f}", rim_r * 0.72, rim_r * 0.72, 0.028,
                              loc=(disc_x, y, wheel_r), rot=(0, math.pi * 0.5, 0),
                              segs=16, tile="brake_disc", tex_paths=tex_paths))
    cal_y = y + (0.14 if y < 0 else -0.14)
    objs.append(make_bevel_box(f"Caliper_{x:.2f}_{y:.2f}", (0.060, 0.085, 0.125),
                               loc=(disc_x + side * 0.01, cal_y, wheel_r + 0.04),
                               tile="dark_metal", bevel=0.0, segs=1, tex_paths=tex_paths))


# ---------------------------------------------------------------------------
# Flush Exterior Trim (Surface-Sampled Mirrors, Handles, Wipers, Plates, Exhaust)
# ---------------------------------------------------------------------------

def add_flush_trim(objs, spec, meta, tex_paths, paint_tint=(0.3, 0.36, 0.44, 1.0),
                   mat_body="Slot_CarPaint", livery=None, skip_fl_wheel=False,
                   utility_steel=False, is_van=False, is_ajar=False, is_wrecked=False,
                   add_rear_wiper=False, skip_rear_plate=False, bullbar=False):
    hx = spec["w"] * 0.5
    wr = spec["wr"]
    tire_w = 0.23 if is_van else 0.21
    wheel_x_abs = hx - (0.155 if is_van else 0.140)
    bb = None if mat_body in ("Mat_CarBodyWhite", "Mat_CarBodySilver") else (spec["sill_z"], spec["z_roof_max"], spec["yf"], spec["yr"])

    # 4 Wheels seated cleanly inside the built-in topological wheelhouses!
    for sx in (-1.0, 1.0):
        for ay in (spec["y_fa"], spec["y_ra"]):
            if skip_fl_wheel and sx < 0 and ay == spec["y_fa"]:
                bx = sx * (wheel_x_abs - 0.03)
                objs.append(make_cyl_part("ExposedBrakeDisc", wr * 0.50, wr * 0.50, 0.032,
                                          loc=(bx, ay, wr), rot=(0, math.pi * 0.5, 0),
                                          segs=16, tile="brake_disc", tex_paths=tex_paths))
                objs.append(make_cyl_part("ExposedHub", 0.082, 0.072, 0.085,
                                          loc=(bx - 0.03, ay, wr), rot=(0, math.pi * 0.5, 0),
                                          segs=10, tile="dark_metal", tex_paths=tex_paths))
                objs.append(make_bevel_box("ExposedCaliper", (0.064, 0.09, 0.13),
                                           loc=(bx - 0.01, ay + 0.12, wr + 0.04),
                                           tile="dark_metal", bevel=0.008, segs=1, tex_paths=tex_paths))
            else:
                add_detailed_wheel(objs, sx * wheel_x_abs, ay, wheel_r=wr,
                                   tire_w=tire_w, tex_paths=tex_paths, utility_steel=utility_steel)

    # Side Mirrors on slim angled stalks touching the exact A-pillar base corner!
    ms = meta["mirror_station"]
    mz = ms["z_belt"] + 0.05
    for sx in (-1.0, 1.0):
        x_attach = sx * (ms["x_belt"] - 0.01)
        x_cap = sx * (hx + (0.09 if is_van else 0.075))
        objs.append(make_strut(f"MirrorStalk_{sx}",
                               (x_attach, ms["y"] + 0.02, mz - 0.03),
                               (x_cap - sx * 0.03, ms["y"] + 0.05, mz + 0.02),
                               w_x=0.028, w_y=0.042, tile="dark_metal", tex_paths=tex_paths, bevel=0.004))
        objs.append(make_bevel_box(f"MirrorCap_{sx}",
                                   (0.11 if is_van else 0.135, 0.095, 0.21 if is_van else 0.088),
                                   (x_cap, ms["y"] + 0.06, mz + 0.03),
                                   mat=mat_body, livery=livery, body_bounds=bb,
                                   bevel=0.022, segs=2, tex_paths=tex_paths, paint_tint=paint_tint))

    # Slim contoured door handles seated flush on the exact outer side profile!
    hf = meta["handle_f_station"]
    for sx in (-1.0, 1.0):
        if not (is_ajar and sx < 0):
            objs.append(make_bevel_box(f"HandleF_{sx}", (0.028, 0.145, 0.032),
                                       (sx * (hf["x_shldr"] + 0.008), hf["y"], hf["z_shldr"] - 0.04),
                                       tile="dark_metal", bevel=0.008, segs=1, tex_paths=tex_paths))
    if meta["handle_r_station"] is not None:
        hr = meta["handle_r_station"]
        for sx in (-1.0, 1.0):
            objs.append(make_bevel_box(f"HandleR_{sx}", (0.028, 0.140, 0.030),
                                       (sx * (hr["x_shldr"] + 0.008), hr["y"], hr["z_shldr"] - 0.04),
                                       tile="dark_metal", bevel=0.008, segs=1, tex_paths=tex_paths))

    # Front windshield wipers resting snugly along the exact cowl base!
    for wx_off in (-0.28, 0.25):
        if is_wrecked and wx_off < 0:
            continue
        objs.append(make_bevel_box(f"WiperF_{wx_off:.2f}", (0.44, 0.018, 0.016),
                                   (wx_off, meta["ws_bot_y"] + 0.06, meta["ws_bot_z"] + 0.03),
                                   rot=(0.35, 0.0, -0.06), tile="dark_metal", bevel=0.003, segs=1, tex_paths=tex_paths))
    if add_rear_wiper and not is_ajar:
        objs.append(make_bevel_box("WiperR", (0.36, 0.018, 0.016),
                                   (0.10, meta["rw_bot_y"] - 0.02, meta["rw_bot_z"] + 0.07),
                                   rot=(0.0, 0.0, 0.12), tile="dark_metal", bevel=0.003, segs=1, tex_paths=tex_paths))

    # Subtle chrome exhaust tip tucked cleanly under left rear bumper skirt
    objs.append(make_cyl_part("ExhaustTip", 0.038, 0.040, 0.22,
                              loc=(-hx + 0.38, spec["yr"] - 0.08, spec["sill_z"] + 0.02),
                              rot=(math.pi * 0.5, 0, 0), segs=12, tile="chrome_exhaust", tex_paths=tex_paths))

    # Flush EU-D License Plates (OE ZS 412) hugging exact curved nose & tail!
    pf_y = meta["front_y_ctr"] - 0.016
    pf_z = spec.get("plate_zf", meta["front_bumper_z"])
    objs.append(make_bevel_box("PlateHolderF", (0.54, 0.018, 0.126), (0.0, pf_y + 0.005, pf_z),
                               tile="dark_metal", bevel=0.004, segs=1, tex_paths=tex_paths))
    pf = make_bevel_box("PlateFront", (0.52, 0.012, 0.112), (0.0, pf_y - 0.004, pf_z),
                        mat="Mat_StreetSigns_DE_Atlas", bevel=0.0, tex_paths=tex_paths)
    map_plate_uv(pf, flip_x=False)
    objs.append(pf)

    if not skip_rear_plate:
        pr_y = meta["rear_y_ctr"] + 0.016
        pr_z = spec.get("plate_zr", meta["rear_bumper_z"])
        objs.append(make_bevel_box("PlateHolderR", (0.54, 0.018, 0.126), (0.0, pr_y - 0.005, pr_z),
                                   tile="dark_metal", bevel=0.004, segs=1, tex_paths=tex_paths))
        pr = make_bevel_box("PlateRear", (0.52, 0.012, 0.112), (0.0, pr_y + 0.004, pr_z),
                            mat="Mat_StreetSigns_DE_Atlas", bevel=0.0, tex_paths=tex_paths)
        map_plate_uv(pr, flip_x=True)
        objs.append(pr)

    # Slender contoured tubular front bullbar for Police Transporter
    if bullbar:
        by = meta["front_y_ctr"] - 0.07
        z0 = spec["sill_z"] + 0.10
        z1 = spec["belt_pts"][0][1] + 0.04
        for sx in (-0.38, 0.38):
            objs.append(make_cyl_part(f"BullV_{sx:.2f}", 0.022, 0.022, z1 - z0,
                                      loc=(sx, by, 0.5 * (z0 + z1)), segs=8,
                                      tile="dark_metal", tex_paths=tex_paths))
        for bz in (z0 + 0.08, 0.5 * (z0 + z1) + 0.02, z1 - 0.03):
            objs.append(make_cyl_part(f"BullH_{bz:.2f}", 0.020, 0.020, spec["w"] * 0.68,
                                      loc=(0.0, by, bz), rot=(0.0, math.pi * 0.5, 0.0), segs=8,
                                      tile="dark_metal", tex_paths=tex_paths))


def add_roof_rails_flush(objs, x_off, y0, y1, z_roof, tex_paths):
    for sx in (-1.0, 1.0):
        rx = sx * x_off
        objs.append(make_bevel_box(f"RoofRail_{sx}", (0.038, y1 - y0, 0.030),
                                   (rx, 0.5 * (y0 + y1), z_roof + 0.056),
                                   tile="chrome_exhaust", bevel=0.010, segs=1, tex_paths=tex_paths))
        for fy in (y0 + 0.06, 0.5 * (y0 + y1), y1 - 0.06):
            objs.append(make_bevel_box(f"RailFoot_{sx}_{fy:.2f}", (0.040, 0.08, 0.056),
                                       (rx, fy, z_roof + 0.026), tile="dark_metal", bevel=0.006, segs=1, tex_paths=tex_paths))


def add_shark_antenna(objs, y, z, tex_paths):
    objs.append(make_bevel_box("SharkFin", (0.048, 0.16, 0.078),
                               (0.0, y, z + 0.036), rot=(-0.22, 0.0, 0.0),
                               tile="dark_metal", bevel=0.014, segs=1, tex_paths=tex_paths))


def add_blue_lightbar_sleek(objs, y, z, width=1.42, tex_paths=None):
    """Modern slim European LED emergency blue lightbar on low aero feet."""
    objs.append(make_bevel_box("LightbarBase", (width, 0.24, 0.042),
                               (0.0, y, z + 0.024), tile="dark_metal", bevel=0.012, segs=1, tex_paths=tex_paths))
    objs.append(make_bevel_box("LightbarCenter", (0.36, 0.22, 0.082),
                               (0.0, y, z + 0.068), tile="chrome_exhaust", bevel=0.016, segs=1, tex_paths=tex_paths))
    for sx in (-1.0, 1.0):
        objs.append(make_bevel_box(f"LightbarBlue_{sx}", (width * 0.34, 0.23, 0.088),
                                   (sx * (width * 0.31), y, z + 0.072),
                                   tile="beacon_blue", bevel=0.024, segs=2, tex_paths=tex_paths))


# ---------------------------------------------------------------------------
# Join, Sharp Edge-Split AutoSmooth (44°), Ground to Z=0.0, Export FBX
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

    # Crisp 54° AutoSmooth + preserved sharp material seams (silky smooth fenders, crisp panel cuts!)
    es = active.modifiers.new("AutoSmoothSplit", type="EDGE_SPLIT")
    es.use_edge_angle = True
    es.split_angle = math.radians(54.0)
    es.use_edge_sharp = True
    bpy.ops.object.modifier_apply(modifier=es.name)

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
# Greenhouse Profile Helper
# ---------------------------------------------------------------------------

def _gs(y_b, y_r, z_re, tumble=0.28, sill_pad=0.042, head_pad=0.052, crown=0.036, tag="pillar"):
    return {"y_b": y_b, "y_r": y_r, "z_re": z_re, "tumble": tumble,
            "sill_pad": sill_pad, "head_pad": head_pad, "crown": crown, "tag": tag}


# ---------------------------------------------------------------------------
# THE 10 EUROPEAN VEHICLES (Authentic Proportions, Zero Overlap!)
# ---------------------------------------------------------------------------

def build_hatchback_scene(tex_paths, ajar=False, wrecked=False, paint_tint=(0.24, 0.36, 0.48, 1.0)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    spec = {
        "name": "Hatchback",
        "w": 1.80, "yf": -2.10, "yr": 2.10,
        "y_fa": -1.30, "y_ra": 1.28, "wr": 0.325, "arch_clear": 0.056,
        "sill_z": 0.21, "z_roof_max": 1.46,
        "belt_pts": [(-2.10, 0.72), (-1.92, 0.79), (-1.64, 0.84), (-1.30, 0.87), (-0.90, 0.89), (1.76, 0.94), (2.10, 0.86)],
        "mirror_y": -0.68, "handle_fy": 0.04, "handle_ry": 0.86,
        "door_y0": -0.80, "door_y1": 0.16,
        "hood_fold_y": -1.46,
        "extra_ys": [-1.66, -1.46, -1.22],
        "plate_zf": 0.37, "plate_zr": 0.52,
        "nose_bulge": 0.085, "tail_bulge": 0.060, "f_taper": 0.16, "r_taper": 0.12,
    }
    g_st = [
        _gs(-0.90, -0.26, 1.42, tumble=0.30, tag="apillar"),
        _gs(-0.80, -0.17, 1.43, tumble=0.30, tag="win_f"),
        _gs( 0.16,  0.22, 1.43, tumble=0.30, tag="bpillar"),
        _gs( 0.25,  0.31, 1.43, tumble=0.30, tag="win_r"),
        _gs( 1.22,  1.06, 1.42, tumble=0.30, tag="cpillar"),
        _gs( 1.56,  1.34, 1.40, tumble=0.30, tag="cpillar"),
        _gs( 1.92,  1.36, 1.40, tumble=0.30, tag="end"),
    ]
    objs, meta = build_monocoque_body(
        spec, g_st, tex_paths, paint_tint=paint_tint,
        is_ajar=ajar, is_wrecked=wrecked,
    )
    add_fitted_interior(objs, spec, g_st, tex_paths, include_rear_bench=True)
    if wrecked:
        # Dark recessed engine bay silhouette strictly BELOW the V-buckled hood (zero poke-through!)
        objs.append(make_bevel_box("EngineBayFloor", (1.20, 0.76, 0.14), (0.0, -1.36, 0.44),
                                   tile="underbody_rust", bevel=0.012, segs=1, tex_paths=tex_paths))
        objs.append(make_bevel_box("EngineBlock", (0.56, 0.44, 0.20), (0.06, -1.36, 0.58),
                                   tile="dark_metal", bevel=0.016, segs=1, tex_paths=tex_paths))
        objs.append(make_bevel_box("RadiatorCore", (0.82, 0.06, 0.18), (-0.02, -1.72, 0.56),
                                   rot=(0.12, 0.05, 0.08), tile="grille_slats", bevel=0.008, segs=1, tex_paths=tex_paths))
    add_flush_trim(objs, spec, meta, tex_paths, paint_tint=paint_tint,
                   skip_fl_wheel=wrecked, is_ajar=ajar, is_wrecked=wrecked, add_rear_wiper=not ajar)
    add_shark_antenna(objs, 0.94, 1.44, tex_paths)

    if wrecked:
        name = "Prop_Veh_WreckedCar_V4"
        tilt = (math.radians(4.5), math.radians(-6.4), 0.0)
    elif ajar:
        name = "Prop_Veh_Hatchback_V3_Ajar"
        tilt = None
    else:
        name = "Prop_Veh_Hatchback_V3"
        tilt = None
    return finalize_vehicle_object(objs, name, apply_tilt=tilt)


def build_sedan_scene(tex_paths, paint_tint=(0.48, 0.14, 0.14, 1.0)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    spec = {
        "name": "Sedan",
        "w": 1.82, "yf": -2.34, "yr": 2.34,
        "y_fa": -1.42, "y_ra": 1.38, "wr": 0.330, "arch_clear": 0.056,
        "sill_z": 0.20, "z_roof_max": 1.44,
        "belt_pts": [(-2.34, 0.71), (-2.12, 0.78), (-1.78, 0.84), (-1.40, 0.87), (-0.98, 0.89), (1.62, 0.92), (2.20, 0.89), (2.34, 0.80)],
        "mirror_y": -0.74, "handle_fy": 0.02, "handle_ry": 0.86,
        "plate_zf": 0.36, "plate_zr": 0.54,
        "nose_bulge": 0.088, "tail_bulge": 0.060, "f_taper": 0.17, "r_taper": 0.13,
    }
    g_st = [
        _gs(-0.98, -0.26, 1.40, tumble=0.30, tag="apillar"),
        _gs(-0.88, -0.17, 1.41, tumble=0.30, tag="win_f"),
        _gs( 0.14,  0.20, 1.41, tumble=0.30, tag="bpillar"),
        _gs( 0.23,  0.29, 1.41, tumble=0.30, tag="win_r"),
        _gs( 1.18,  0.96, 1.40, tumble=0.30, tag="cpillar"),
        _gs( 1.66,  1.06, 1.39, tumble=0.30, tag="end"),
    ]
    objs, meta = build_monocoque_body(spec, g_st, tex_paths, paint_tint=paint_tint)
    add_fitted_interior(objs, spec, g_st, tex_paths, include_rear_bench=True)
    add_flush_trim(objs, spec, meta, tex_paths, paint_tint=paint_tint)
    add_shark_antenna(objs, 0.66, 1.42, tex_paths)
    return finalize_vehicle_object(objs, "Prop_Veh_Sedan_V3")


def build_kombi_scene(tex_paths, paint_tint=(0.24, 0.32, 0.25, 1.0)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    spec = {
        "name": "Kombi",
        "w": 1.82, "yf": -2.38, "yr": 2.38,
        "y_fa": -1.46, "y_ra": 1.42, "wr": 0.330, "arch_clear": 0.056,
        "sill_z": 0.21, "z_roof_max": 1.48,
        "belt_pts": [(-2.38, 0.72), (-2.16, 0.79), (-1.80, 0.84), (-1.42, 0.87), (-0.98, 0.89), (2.22, 0.94), (2.38, 0.86)],
        "mirror_y": -0.74, "handle_fy": 0.02, "handle_ry": 0.88,
        "plate_zf": 0.37, "plate_zr": 0.56,
        "nose_bulge": 0.088, "tail_bulge": 0.058, "f_taper": 0.17, "r_taper": 0.12,
    }
    g_st = [
        _gs(-0.98, -0.28, 1.43, tumble=0.28, tag="apillar"),
        _gs(-0.88, -0.19, 1.44, tumble=0.28, tag="win_f"),
        _gs( 0.14,  0.20, 1.44, tumble=0.28, tag="bpillar"),
        _gs( 0.23,  0.29, 1.44, tumble=0.28, tag="win_r"),
        _gs( 1.02,  1.04, 1.44, tumble=0.28, tag="cpillar_blk"),
        _gs( 1.10,  1.12, 1.44, tumble=0.28, tag="win_q"),
        _gs( 1.76,  1.68, 1.43, tumble=0.28, tag="cpillar"),
        _gs( 2.26,  1.84, 1.42, tumble=0.28, tag="end"),
    ]
    objs, meta = build_monocoque_body(spec, g_st, tex_paths, paint_tint=paint_tint)
    add_fitted_interior(objs, spec, g_st, tex_paths, include_rear_bench=True)
    add_roof_rails_flush(objs, 0.56, -0.18, 1.66, 1.45, tex_paths)
    add_shark_antenna(objs, 1.54, 1.46, tex_paths)
    add_flush_trim(objs, spec, meta, tex_paths, paint_tint=paint_tint, add_rear_wiper=True)
    return finalize_vehicle_object(objs, "Prop_Veh_Kombi_V3")


def build_suv_scene(tex_paths, paint_tint=(0.50, 0.47, 0.40, 1.0)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    spec = {
        "name": "SUV",
        "w": 1.90, "yf": -2.26, "yr": 2.26,
        "y_fa": -1.36, "y_ra": 1.34, "wr": 0.385, "arch_clear": 0.062,
        "sill_z": 0.29, "z_roof_max": 1.70,
        "belt_pts": [(-2.26, 0.88), (-2.04, 0.96), (-1.72, 1.00), (-1.34, 1.02), (-0.94, 1.04), (2.10, 1.08), (2.26, 0.98)],
        "mirror_y": -0.68, "handle_fy": 0.08, "handle_ry": 0.90,
        "suv_cladding": True, "suv_cladding_out": 0.018, "clad_h": 0.048, "rocker_h": 0.09,
        "arch_flare": 0.026, "black_bumper_band": False,
        "plate_zf": 0.46, "plate_zr": 0.68,
        "nose_bulge": 0.085, "tail_bulge": 0.058, "f_taper": 0.16, "r_taper": 0.12,
    }
    g_st = [
        _gs(-0.94, -0.34, 1.64, tumble=0.28, crown=0.042, tag="apillar"),
        _gs(-0.84, -0.25, 1.65, tumble=0.28, crown=0.042, tag="win_f"),
        _gs( 0.16,  0.22, 1.66, tumble=0.28, crown=0.042, tag="bpillar"),
        _gs( 0.25,  0.31, 1.66, tumble=0.28, crown=0.042, tag="win_r"),
        _gs( 1.04,  1.06, 1.66, tumble=0.28, crown=0.042, tag="cpillar_blk"),
        _gs( 1.12,  1.14, 1.66, tumble=0.28, crown=0.042, tag="win_q"),
        _gs( 1.72,  1.62, 1.64, tumble=0.28, crown=0.040, tag="cpillar"),
        _gs( 2.16,  1.76, 1.62, tumble=0.28, crown=0.038, tag="end"),
    ]
    objs, meta = build_monocoque_body(spec, g_st, tex_paths, paint_tint=paint_tint)
    add_fitted_interior(objs, spec, g_st, tex_paths, include_rear_bench=True)
    add_roof_rails_flush(objs, 0.60, -0.22, 1.56, 1.67, tex_paths)
    add_shark_antenna(objs, 1.46, 1.68, tex_paths)
    add_flush_trim(objs, spec, meta, tex_paths, paint_tint=paint_tint, add_rear_wiper=True)
    return finalize_vehicle_object(objs, "Prop_Veh_SUV_V3")


def build_van_scene(tex_paths, open_doors=False, police=False, paint_tint=(0.74, 0.74, 0.71, 1.0)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    w = 2.06 if police else 2.04
    yf, yr = (-2.72, 2.73) if police else (-2.70, 2.70)
    z_roof = 2.46 if police else 2.38
    mat_b = "Mat_CarBodySilver" if police else "Slot_CarPaint"
    mat_a = "Mat_CarBodyPoliceBlue" if police else None
    liv_b = "base" if police else None
    liv_a = "stripe" if police else None

    spec = {
        "name": "PoliceVan" if police else ("DeliveryVanOpen" if open_doors else "DeliveryVan"),
        "w": w, "yf": yf, "yr": yr,
        "y_fa": -1.78, "y_ra": 1.62, "wr": 0.375, "arch_clear": 0.060,
        "sill_z": 0.29, "z_roof_max": z_roof + 0.05,
        "belt_pts": [(yf, 1.00), (-2.48, 1.16), (-2.14, 1.30), (yr, 1.30)],
        "mirror_y": -1.78, "handle_fy": -0.92, "handle_ry": None,
        "f_len": 0.56, "r_len": 0.32, "f_taper": 0.15, "r_taper": 0.05,
        "belly_out": 0.022, "shldr_in": 0.028, "belt_in": 0.055, "rocker_in": 0.048,
        "black_bumper_band": False,
        "plate_zf": 0.46, "plate_zr": 0.64,
        "nose_bulge": 0.085, "tail_bulge": 0.040,
    }
    # SINGLE continuous Mercedes Sprinter / VW Crafter monocoque profile (ZERO glued box!)
    if police:
        g_st = [
            _gs(-2.14, -1.36, 2.26, tumble=0.22, sill_pad=0.05, head_pad=0.14, crown=0.048, tag="apillar"),
            _gs(-2.00, -1.24, 2.34, tumble=0.22, sill_pad=0.05, head_pad=0.18, crown=0.050, tag="win_f"),
            _gs(-0.88, -0.84, z_roof, tumble=0.20, sill_pad=0.05, head_pad=0.24, crown=0.052, tag="bpillar"),
            _gs(-0.70, -0.68, z_roof, tumble=0.20, sill_pad=0.05, head_pad=0.24, crown=0.052, tag="win_r"),
            _gs( 0.86,  0.86, z_roof, tumble=0.20, sill_pad=0.05, head_pad=0.24, crown=0.052, tag="cpillar"),
            _gs( 1.06,  1.06, z_roof, tumble=0.20, sill_pad=0.05, head_pad=0.24, crown=0.052, tag="cargo_solid"),
            _gs(yr - 0.06, yr - 0.12, z_roof - 0.02, tumble=0.20, sill_pad=0.05, head_pad=0.24, crown=0.048, tag="end"),
        ]
    else:
        g_st = [
            _gs(-2.14, -1.36, 2.20, tumble=0.22, sill_pad=0.05, head_pad=0.12, crown=0.048, tag="apillar"),
            _gs(-2.00, -1.24, 2.28, tumble=0.22, sill_pad=0.05, head_pad=0.16, crown=0.050, tag="win_f"),
            _gs(-0.88, -0.84, z_roof, tumble=0.20, sill_pad=0.05, head_pad=0.20, crown=0.052, tag="bpillar"),
            _gs(-0.68, -0.66, z_roof, tumble=0.20, sill_pad=0.05, head_pad=0.20, crown=0.052, tag="cargo_solid"),
            _gs(yr - 0.06, yr - 0.12, z_roof - 0.02, tumble=0.20, sill_pad=0.05, head_pad=0.20, crown=0.048, tag="end"),
        ]

    objs, meta = build_monocoque_body(
        spec, g_st, tex_paths, paint_tint=paint_tint,
        mat_body=mat_b, mat_accent=mat_a, livery_base=liv_b, livery_accent=liv_a,
        is_van=True, is_police=police, is_open_van=open_doors,
    )
    add_fitted_interior(objs, spec, g_st, tex_paths, include_rear_bench=False,
                        bulkhead_y=-0.78, rear_cargo_open=open_doors,
                        rear_open_meta=meta.get("rear_open"), paint_tint=paint_tint)

    # Flush Sprinter sliding door track rail on passenger side (+X)
    objs.append(make_bevel_box("SlideTrackR", (0.022, 1.38, 0.032),
                               (w * 0.5 - 0.068, 0.45, 1.36), tile="dark_metal", bevel=0.005, segs=1, tex_paths=tex_paths))

    if open_doors:
        # Authentic Mercedes Sprinter / VW Crafter barn doors sized EXACTLY to rear doorway!
        ro = meta["rear_open"]
        z_d_bot = ro["sill_mid"].z - 0.012
        z_d_top = ro["head_r"].z - 0.010
        dh = z_d_top - z_d_bot  # ~1.53m, flush under RearDoorHeader and above RearThresholdPlate!
        dw = 0.74
        bb_door = (0.0, 2.50, yf, yr)
        d_rub = dict(tile="bumper_plastic", sub_v=(0.22, 0.78), tex_paths=tex_paths, smooth=False)
        d_kick = dict(tile="interior_dash", sub_v=(0.06, 0.60), tex_paths=tex_paths, smooth=False)
        d_upper = dict(tile="interior_fabric", sub_u=(0.24, 0.76), tex_paths=tex_paths, smooth=False)
        d_metal = dict(tile="chrome_exhaust", sub_v=(0.12, 0.88), tex_paths=tex_paths, smooth=False)

        for sx, open_deg in ((-1.0, 132.0), (1.0, -140.0)):
            hinge_x = sx * 0.785
            hinge_y = yr - 0.035
            hinge = Vector((hinge_x, hinge_y, z_d_bot + dh * 0.5))
            ang = math.radians(open_deg)
            rm = Matrix.Rotation(ang, 3, "Z")

            def _dp(lx, ly, lz):
                return hinge + rm @ Vector((-sx * lx, ly, lz))

            # 1) Main painted outer door shell
            objs.append(make_bevel_box(
                f"BarnDoor_{sx}", (dw, 0.048, dh),
                loc=_dp(dw * 0.5, 0.0, 0.0), rot=(0, 0, ang), mat=mat_b,
                body_bounds=bb_door, bevel=0.010, segs=2, tex_paths=tex_paths, paint_tint=paint_tint,
            ))
            # 2) Leading-edge vertical rubber center meeting seam seal
            objs.append(make_bevel_box(
                f"BarnEdgeSeal_{sx}", (0.022, 0.052, dh - 0.02),
                loc=_dp(dw - 0.002, 0.0, 0.0), rot=(0, 0, ang), bevel=0.003, segs=1, **d_rub,
            ))
            # 3) Inner perimeter rubber weatherstrip gasket (4 slim flush strips!)
            for (gx, gz, gsx, gsz) in (
                (dw * 0.5,  dh * 0.5 - 0.035, dw - 0.05, 0.022),
                (dw * 0.5, -dh * 0.5 + 0.035, dw - 0.05, 0.022),
                (0.040, 0.0, 0.022, dh - 0.05),
                (dw - 0.040, 0.0, 0.022, dh - 0.05),
            ):
                objs.append(make_bevel_box(
                    f"BarnSeal_{sx}_{gx:.2f}_{gz:.2f}", (gsx, 0.018, gsz),
                    loc=_dp(gx, -0.025, gz), rot=(0, 0, ang), bevel=0.002, segs=1, **d_rub,
                ))
            # 4) Inner lower hardboard kick panel
            kh = dh * 0.40
            objs.append(make_bevel_box(
                f"BarnLowerCard_{sx}", (dw - 0.13, 0.016, kh),
                loc=_dp(dw * 0.5, -0.024, -dh * 0.5 + 0.075 + kh * 0.5),
                rot=(0, 0, ang), bevel=0.004, segs=1, **d_kick,
            ))
            # 5) Inner horizontal mid-height stamped structural cross-brace
            objs.append(make_bevel_box(
                f"BarnMidBrace_{sx}", (dw - 0.10, 0.022, 0.075),
                loc=_dp(dw * 0.5, -0.026, -0.02), rot=(0, 0, ang),
                mat=mat_b, body_bounds=bb_door, bevel=0.004, segs=1,
                tex_paths=tex_paths, paint_tint=paint_tint, smooth=False,
            ))
            # 6) Inner upper acoustic/stamped recess panel + subtle vertical stiffening rib
            uh = dh * 0.42
            objs.append(make_bevel_box(
                f"BarnUpperCard_{sx}", (dw - 0.14, 0.014, uh),
                loc=_dp(dw * 0.5, -0.023, dh * 0.5 - 0.075 - uh * 0.5),
                rot=(0, 0, ang), bevel=0.004, segs=1, **d_upper,
            ))
            objs.append(make_bevel_box(
                f"BarnUpperRib_{sx}", (0.036, 0.020, uh - 0.04),
                loc=_dp(dw * 0.5, -0.025, dh * 0.5 - 0.075 - uh * 0.5),
                rot=(0, 0, ang), mat=mat_b, body_bounds=bb_door, bevel=0.003, segs=1,
                tex_paths=tex_paths, paint_tint=paint_tint, smooth=False,
            ))
            # 7) Inner latch handle & vertical lock rod (right door) / striker catch (left door)
            if sx > 0:
                objs.append(make_bevel_box(
                    "BarnLockRod", (0.018, 0.020, dh - 0.16),
                    loc=_dp(dw - 0.10, -0.034, 0.0), rot=(0, 0, ang), bevel=0.002, segs=1, **d_metal,
                ))
                objs.append(make_bevel_box(
                    "BarnInnerHandle", (0.11, 0.026, 0.038),
                    loc=_dp(dw - 0.13, -0.040, -0.10), rot=(0, 0, ang), bevel=0.004, segs=1, **d_rub,
                ))
            else:
                objs.append(make_bevel_box(
                    "BarnStriker", (0.055, 0.026, 0.042),
                    loc=_dp(dw - 0.08, -0.036, -0.10), rot=(0, 0, ang), bevel=0.003, segs=1, **d_rub,
                ))
            # 8) Outer blind-window stamped recess molding + exterior door handle + EU-D plate on left door!
            objs.append(make_bevel_box(
                f"BarnOuterMolding_{sx}", (dw - 0.14, 0.012, uh),
                loc=_dp(dw * 0.5, 0.026, dh * 0.5 - 0.08 - uh * 0.5),
                rot=(0, 0, ang), bevel=0.004, segs=1, **d_rub,
            ))
            objs.append(make_bevel_box(
                f"BarnOuterInset_{sx}", (dw - 0.17, 0.012, uh - 0.03),
                loc=_dp(dw * 0.5, 0.029, dh * 0.5 - 0.08 - uh * 0.5),
                rot=(0, 0, ang), mat=mat_b, body_bounds=bb_door, bevel=0.003, segs=1,
                tex_paths=tex_paths, paint_tint=paint_tint, smooth=False,
            ))
            if sx > 0:
                objs.append(make_bevel_box(
                    "BarnOuterHandle", (0.042, 0.032, 0.155),
                    loc=_dp(dw - 0.11, 0.034, -0.22), rot=(0, 0, ang), bevel=0.006, segs=1, **d_rub,
                ))
            else:
                # Real Sprinter EU-D rear license plate mounted on the LEFT barn door outer face!
                objs.append(make_bevel_box(
                    "PlateHolderR", (0.52, 0.016, 0.122),
                    loc=_dp(dw * 0.5, 0.028, -0.34), rot=(0, 0, ang), bevel=0.003, segs=1, **d_rub,
                ))
                pr = make_bevel_box(
                    "PlateRear", (0.49, 0.010, 0.106),
                    loc=(0.0, 0.0, 0.0), rot=(0, 0, 0),
                    mat="Mat_StreetSigns_DE_Atlas", bevel=0.0, tex_paths=tex_paths, smooth=False,
                )
                map_plate_uv(pr, flip_x=True)
                pr.location = _dp(dw * 0.5, 0.036, -0.34)
                pr.rotation_euler = Euler((0, 0, ang), "XYZ")
                objs.append(pr)

            # 9) Compact OEM twin forged hinges anchored flush on D-pillar corner (zero tall poles!)
            for hz in (z_d_bot + 0.22, z_d_top - 0.20):
                # Stationary pillar bracket seated cleanly on D-pillar exterior face
                objs.append(make_bevel_box(
                    f"BarnHingeBase_{sx}_{hz:.2f}", (0.068, 0.056, 0.058),
                    loc=(hinge_x + sx * 0.012, hinge_y - 0.012, hz),
                    bevel=0.006, segs=1, **d_rub,
                ))
                # Moving barrel knuckle + slim door leaf strap
                objs.append(make_cyl_part(
                    f"BarnHingePin_{sx}_{hz:.2f}", 0.018, 0.018, 0.072,
                    loc=(hinge_x, hinge_y + 0.018, hz), segs=12, tile="bumper_plastic", tex_paths=tex_paths,
                ))
                objs.append(make_bevel_box(
                    f"BarnHingeStrap_{sx}_{hz:.2f}", (0.095, 0.022, 0.044),
                    loc=_dp(0.042, 0.028, hz - hinge.z), rot=(0, 0, ang),
                    bevel=0.004, segs=1, **d_rub,
                ))
            # 10) Slim door check-strap limiter arm connecting D-pillar jamb to lower door edge
            p_jamb = Vector((sx * 0.74, hinge_y - 0.06, z_d_bot + 0.34))
            p_door = _dp(0.18, -0.025, z_d_bot + 0.34 - hinge.z)
            objs.append(make_strut(
                f"BarnCheckStrap_{sx}", p_jamb, p_door, w_x=0.012, w_y=0.018,
                tile="bumper_plastic", tex_paths=tex_paths, bevel=0.002,
            ))

        # Rugged dark composite rear step bumper with slim brushed-aluminum anti-slip tread strip!
        objs.append(make_bevel_box("OpenVanStep", (1.84, 0.22, 0.068), (0.0, yr + 0.09, 0.42),
                                   bevel=0.012, segs=1, **d_rub))
        objs.append(make_bevel_box("OpenVanStepTread", (1.72, 0.14, 0.014), (0.0, yr + 0.11, 0.456),
                                   bevel=0.003, segs=1, **d_metal))
        for bx in (-0.58, 0.58):
            objs.append(make_bevel_box(f"OpenVanStepBracket_{bx:.2f}", (0.07, 0.16, 0.075),
                                       (bx, yr - 0.01, 0.39), bevel=0.005, segs=1, **d_rub))
    else:
        # Flush recessed-feel rear double door rubber seam + handle
        objs.append(make_bevel_box("RearDoorSeam", (0.022, 0.018, 1.66), (0.0, meta["rear_y_ctr"] + 0.008, 1.44),
                                   tile="dark_metal", bevel=0.004, segs=1, tex_paths=tex_paths))
        objs.append(make_bevel_box("RearDoorHandle", (0.042, 0.032, 0.16), (0.14, meta["rear_y_ctr"] + 0.018, 1.15),
                                   tile="dark_metal", bevel=0.008, segs=1, tex_paths=tex_paths))

    if police:
        # Fine steel security bars seated flush right inside the recessed crew windows (k=win_r)!
        # At z=1.72, greenhouse panel sits at ~0.939 and recessed glass sits ~0.026 deeper at 0.913.
        wx_bar = 0.924
        for sx in (-1.0, 1.0):
            for gi in range(5):
                gy = -0.58 + gi * 0.34
                objs.append(make_bevel_box(f"PolBar_{sx}_{gi}", (0.014, 0.014, 0.68),
                                           (sx * wx_bar, gy, 1.72), tile="dark_metal", bevel=0.0, segs=1, tex_paths=tex_paths))
            objs.append(make_bevel_box(f"PolBarH_{sx}", (0.014, 1.48, 0.014),
                                       (sx * wx_bar, 0.10, 1.72), tile="dark_metal", bevel=0.0, segs=1, tex_paths=tex_paths))
            # Flush Polizei star emblem strictly on the recessed solid silver flank behind crew window
            objs.append(make_bevel_box(f"PolBadge_{sx}", (0.014, 0.56, 0.56),
                                       (sx * 0.940, 1.80, 1.72),
                                       mat="Mat_CarBodyPoliceBlue", livery="emblem", tex_paths=tex_paths, bevel=0.003, segs=1))
        add_blue_lightbar_sleek(objs, -0.78, z_roof + 0.04, width=1.46, tex_paths=tex_paths)
        objs.append(make_cyl_part("PolAntenna", 0.010, 0.005, 0.24,
                                  loc=(0.32, 1.86, z_roof + 0.16), segs=6, tile="dark_metal", tex_paths=tex_paths))
        objs.append(make_bevel_box("PolRearStep", (1.88, 0.22, 0.07), (0.0, yr + 0.10, 0.42),
                                   tile="chrome_exhaust", bevel=0.012, segs=1, tex_paths=tex_paths))

    add_flush_trim(objs, spec, meta, tex_paths, paint_tint=paint_tint,
                   mat_body=mat_b, livery=liv_b, utility_steel=True, is_van=True,
                   skip_rear_plate=open_doors, bullbar=police)
    name = "Prop_Veh_PoliceTransporter_V4" if police else (
        "Prop_Veh_DeliveryVan_Open_V4" if open_doors else "Prop_Veh_DeliveryVan_V3"
    )
    return finalize_vehicle_object(objs, name)


def build_ambulance_rtw_scene(tex_paths):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    # 1) Sculpted continuous Sprinter front cab (ends cleanly at y = -0.58 — ZERO overlap with Kofferaufbau!)
    cab_spec = {
        "name": "RTWCab",
        "w": 2.04, "yf": -2.86, "yr": -0.58,
        "y_fa": -1.86, "y_ra": 1.60, "wr": 0.380, "arch_clear": 0.060,
        "sill_z": 0.30, "z_roof_max": 2.28,
        "belt_pts": [(-2.86, 1.02), (-2.60, 1.18), (-2.26, 1.32), (-0.58, 1.32)],
        "mirror_y": -1.90, "handle_fy": -1.04, "handle_ry": None,
        "f_len": 0.56, "r_len": 0.01, "f_taper": 0.15, "r_taper": 0.0,
        "belly_out": 0.022, "shldr_in": 0.028, "belt_in": 0.055, "rocker_in": 0.048,
        "black_bumper_band": False,
        "plate_zf": 0.48, "plate_zr": 0.68,
        "nose_bulge": 0.085, "tail_bulge": 0.032,
    }
    g_cab = [
        _gs(-2.26, -1.48, 2.18, tumble=0.22, sill_pad=0.05, head_pad=0.12, crown=0.048, tag="apillar"),
        _gs(-2.12, -1.36, 2.24, tumble=0.22, sill_pad=0.05, head_pad=0.14, crown=0.048, tag="win_f"),
        _gs(-0.96, -0.92, 2.26, tumble=0.20, sill_pad=0.05, head_pad=0.16, crown=0.048, tag="bpillar"),
        _gs(-0.58, -0.58, 2.26, tumble=0.20, sill_pad=0.05, head_pad=0.16, crown=0.048, tag="end"),
    ]
    objs, meta = build_monocoque_body(
        cab_spec, g_cab, tex_paths,
        mat_body="Mat_CarBodyWhite", livery_base="base", is_van=True, is_rtw_cab=True,
    )
    add_fitted_interior(objs, cab_spec, g_cab, tex_paths, include_rear_bench=False, bulkhead_y=-0.64)

    # 2) Clean Insulated Kofferaufbau Patient Module (ZERO overlap with cab; built-in rear wheel arches!)
    w_box = 2.12
    bx0, bx1 = -0.58, 2.89
    z_bot_k = 0.42
    z_top_k = 2.66
    bm_k = bmesh.new()
    uv_k = bm_k.loops.layers.uv.verify()
    k_mesh = bpy.data.meshes.new("RTW_Koffer_Mesh")
    k_obj = bpy.data.objects.new("RTW_Koffer", k_mesh)
    bpy.context.collection.objects.link(k_obj)

    y_ks = sorted(set(
        [bx0, bx0 + 0.08, 0.0, 0.65, 2.18, bx1 - 0.08, bx1]
        + _arch_y_stations(1.60, 0.380, 0.062, z_bot_k, n_steps=10)
    ))
    y_ks_c = [y_ks[0]]
    for y in y_ks[1:]:
        if y - y_ks_c[-1] > 0.02:
            y_ks_c.append(y)
    hx_k = w_box * 0.5
    k_r, k_l = [], []
    for y in y_ks_c:
        za, in_a = _arch_eval(y, 1.60, -99.0, 0.380, 0.062, z_bot_k)
        x_w = hx_k - 0.32
        vc = bm_k.verts.new((0.0, y, z_bot_k + 0.01))
        rp = [
            vc,
            bm_k.verts.new(( x_w, y, z_bot_k + 0.01)),
            bm_k.verts.new(( x_w, y, za if in_a else z_bot_k + 0.01)),
            bm_k.verts.new(( hx_k - 0.025, y, za)),
            bm_k.verts.new(( hx_k, y, za)),
            bm_k.verts.new(( hx_k, y, 1.00)),
            bm_k.verts.new(( hx_k, y, 1.38)),
            bm_k.verts.new(( hx_k, y, 1.62)),
            bm_k.verts.new(( hx_k, y, 2.22)),
            bm_k.verts.new(( hx_k, y, z_top_k - 0.08)),
            bm_k.verts.new(( hx_k - 0.08, y, z_top_k)),
            bm_k.verts.new((0.0, y, z_top_k + 0.03)),
        ]
        lp = [
            vc,
            bm_k.verts.new((-x_w, y, z_bot_k + 0.01)),
            bm_k.verts.new((-x_w, y, za if in_a else z_bot_k + 0.01)),
            bm_k.verts.new((-hx_k + 0.025, y, za)),
            bm_k.verts.new((-hx_k, y, za)),
            bm_k.verts.new((-hx_k, y, 1.00)),
            bm_k.verts.new((-hx_k, y, 1.38)),
            bm_k.verts.new((-hx_k, y, 1.62)),
            bm_k.verts.new((-hx_k, y, 2.22)),
            bm_k.verts.new((-hx_k, y, z_top_k - 0.08)),
            bm_k.verts.new((-hx_k + 0.08, y, z_top_k)),
            rp[-1],
        ]
        k_r.append((in_a, rp))
        k_l.append((in_a, lp))

    win_k_fs = {"l": [], "r": []}
    for i in range(len(y_ks_c) - 1):
        ym = 0.5 * (y_ks_c[i] + y_ks_c[i + 1])
        ia = k_r[i][0] and k_r[i + 1][0]
        for side, arr in ((1.0, k_r), (-1.0, k_l)):
            a, b = arr[i][1], arr[i + 1][1]
            for p in range(11):
                verts = (a[p], b[p], b[p + 1], a[p + 1]) if side > 0 else (a[p], a[p + 1], b[p + 1], b[p])
                try:
                    f = bm_k.faces.new(verts)
                except ValueError:
                    continue
                if p in (0, 1, 2):
                    _set_face_mat_uv(bm_k, f, k_mesh, "Mat_Veh_V4_Trim", uv_k,
                                     tex_paths=tex_paths, tile="underbody_rust", smooth=(p == 2 and ia))
                elif p == 3:
                    _set_face_mat_uv(bm_k, f, k_mesh, "Mat_CarBodyWhite", uv_k,
                                     tex_paths=tex_paths, livery="base",
                                     uv_box=("yz", bx0, bx1, z_bot_k, z_top_k), smooth=True)
                elif p == 5:
                    # Flush RAL-3024 Rescue-Red reflective stripe directly on the Kofferaufbau wall!
                    _set_face_mat_uv(bm_k, f, k_mesh, "Mat_CarBodyRescueRed", uv_k,
                                     tex_paths=tex_paths, livery="stripe",
                                     uv_box=("yz", bx0, bx1, 1.00, 1.38), smooth=False)
                elif p == 7 and 0.0 <= ym <= 0.65:
                    _set_face_mat_uv(bm_k, f, k_mesh, "Mat_CarBodyWhite", uv_k,
                                     tex_paths=tex_paths, livery="base",
                                     uv_box=("yz", bx0, bx1, z_bot_k, z_top_k), smooth=False)
                    win_k_fs["r" if side > 0 else "l"].append(f)
                else:
                    ub_k = ("xy", -hx_k, hx_k, bx0, bx1) if p == 10 else ("yz", bx0, bx1, z_bot_k, z_top_k)
                    _set_face_mat_uv(bm_k, f, k_mesh, "Mat_CarBodyWhite", uv_k,
                                     tex_paths=tex_paths, livery="base", uv_box=ub_k, smooth=(p in (9, 10)))

    # Cap front & rear of Kofferaufbau cleanly (rear has recessed taillights & red stripe!)
    for idx_e, is_front_k in ((0, True), (-1, False)):
        rp = k_r[idx_e][1]
        lp = k_l[idx_e][1]
        # Bridge lp[p]..rp[p] for p in 4..10
        row_prev = [lp[0], rp[0]]
        for p in (4, 5, 6, 7, 8, 9, 10):
            # 3 columns: left, mid-left, mid-right, right
            v_l = lp[p]
            v_r = rp[p]
            row_cur = [
                v_l,
                bm_k.verts.new(v_l.co.lerp(v_r.co, 0.20)),
                bm_k.verts.new(v_l.co.lerp(v_r.co, 0.80)),
                v_r,
            ]
            if p == 4:
                # Cap bottom strip
                for c in range(3):
                    verts = (lp[0], row_cur[c + 1], row_cur[c]) if is_front_k else (lp[0], row_cur[c], row_cur[c + 1])
                    try:
                        f = bm_k.faces.new(verts)
                        _set_face_mat_uv(bm_k, f, k_mesh, "Mat_Veh_V4_Trim", uv_k,
                                         tex_paths=tex_paths, tile="bumper_plastic", smooth=False)
                    except ValueError:
                        pass
            else:
                for c in range(3):
                    verts = (row_prev[c], row_prev[c + 1], row_cur[c + 1], row_cur[c]) if is_front_k else (row_prev[c], row_cur[c], row_cur[c + 1], row_prev[c + 1])
                    f = bm_k.faces.new(verts)
                    if (not is_front_k) and p == 6:
                        _set_face_mat_uv(bm_k, f, k_mesh, "Mat_CarBodyRescueRed", uv_k,
                                         tex_paths=tex_paths, livery="stripe",
                                         uv_box=("xz", -hx_k, hx_k, 1.00, 1.38), smooth=False)
                    elif (not is_front_k) and p == 5 and c in (0, 2):
                        _set_face_mat_uv(bm_k, f, k_mesh, "Mat_Veh_V4_Trim", uv_k,
                                         tex_paths=tex_paths, tile="taillight_optic",
                                         uv_box=("xz", -hx_k if c == 0 else hx_k * 0.6, -hx_k * 0.6 if c == 0 else hx_k, 0.42, 1.00),
                                         smooth=False)
                    else:
                        _set_face_mat_uv(bm_k, f, k_mesh, "Mat_CarBodyWhite", uv_k,
                                         tex_paths=tex_paths, livery="base",
                                         uv_box=("xz", -hx_k, hx_k, z_bot_k, z_top_k), smooth=False)
            row_prev = row_cur
        # Top cap triangle fan to lp[11]
        for c in range(3):
            verts = (row_prev[c], row_prev[c + 1], lp[11]) if is_front_k else (row_prev[c], lp[11], row_prev[c + 1])
            f = bm_k.faces.new(verts)
            _set_face_mat_uv(bm_k, f, k_mesh, "Mat_CarBodyWhite", uv_k,
                             tex_paths=tex_paths, livery="base",
                             uv_box=("xz", -hx_k, hx_k, z_bot_k, z_top_k), smooth=True)

    # Recess frosted medical side windows into Kofferaufbau walls
    for sk, flist in win_k_fs.items():
        if flist:
            _recess_face_patch(bm_k, flist, k_mesh, uv_k, depth=0.024,
                               pane_mat="Mat_VehicleGlass_Dark", rim_mat="Mat_Veh_V4_Trim",
                               rim_tile="dark_metal", tex_paths=tex_paths,
                               recess_dir=(-1.0 if sk == "r" else 1.0, 0.0, 0.0))

    bmesh.ops.recalc_face_normals(bm_k, faces=bm_k.faces)
    _mark_sharp_by_angle_and_mat(bm_k, angle_deg=44.0)
    bm_k.to_mesh(k_mesh)
    bm_k.free()
    objs.append(k_obj)

    # Flush aerodynamic cab-to-Koffer roof spoiler fairing (blends z=2.26 -> z=2.66 smoothly!)
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.verify()
    fm = bpy.data.meshes.new("RTW_Spoiler_Mesh")
    fo = bpy.data.objects.new("RTW_Spoiler", fm)
    bpy.context.collection.objects.link(fo)
    sp_st = [
        (-1.38, 2.24, 0.78),
        (-1.14, 2.38, 0.88),
        (-0.88, 2.52, 0.96),
        (-0.58, 2.66, hx_k - 0.04),
    ]
    sp_rings = []
    for sy, sz, sx_e in sp_st:
        sp_rings.append([
            bm_f.verts.new((-sx_e, sy, 2.18)),
            bm_f.verts.new((-sx_e, sy, sz - 0.05)),
            bm_f.verts.new((-sx_e + 0.08, sy, sz)),
            bm_f.verts.new((0.0, sy, sz + 0.025)),
            bm_f.verts.new((sx_e - 0.08, sy, sz)),
            bm_f.verts.new((sx_e, sy, sz - 0.05)),
            bm_f.verts.new((sx_e, sy, 2.18)),
        ])
    for i in range(len(sp_rings) - 1):
        r0, r1 = sp_rings[i], sp_rings[i + 1]
        for j in range(6):
            f = bm_f.faces.new((r0[j], r1[j], r1[j + 1], r0[j + 1]))
            _set_face_mat_uv(bm_f, f, fm, "Mat_CarBodyWhite", uv_f, tex_paths=tex_paths,
                             livery="base", uv_box=("xy", -hx_k, hx_k, -1.38, -0.58), smooth=True)
    # Close front & rear ends of spoiler
    bm_f.faces.new(list(reversed(sp_rings[0])))
    bm_f.faces.new(sp_rings[-1])
    for f in bm_f.faces:
        if f.material_index == 0:
            _set_face_mat_uv(bm_f, f, fm, "Mat_CarBodyWhite", uv_f, tex_paths=tex_paths,
                             livery="base", uv_box=("xy", -hx_k, hx_k, -1.38, -0.58), smooth=True)
    bmesh.ops.recalc_face_normals(bm_f, faces=bm_f.faces)
    bm_f.to_mesh(fm)
    bm_f.free()
    objs.append(fo)

    # Flush side roll-up shutter lockers, Red Cross emblems & rear corner blue pods
    for sx in (-1.0, 1.0):
        for cy_l in (0.28, 2.44):
            objs.append(make_bevel_box(f"RTW_Locker_{sx}_{cy_l:.2f}", (0.014, 0.66, 0.84),
                                       (sx * (hx_k + 0.002), cy_l, 0.96),
                                       mat="Mat_CarBodyWhite", livery="panel", tex_paths=tex_paths, bevel=0.004, segs=1))
        objs.append(make_bevel_box(f"RTW_Cross_{sx}", (0.012, 0.74, 0.74),
                                   (sx * (hx_k + 0.002), 1.68, 1.98),
                                   mat="Mat_CarBodyRescueRed", livery="emblem", tex_paths=tex_paths, bevel=0.003, segs=1))
        objs.append(make_bevel_box(f"RTW_RearPod_{sx}", (0.18, 0.10, 0.11),
                                   (sx * 0.82, bx1 + 0.02, 2.52), tile="beacon_blue",
                                   bevel=0.018, segs=2, tex_paths=tex_paths))

    objs.append(make_bevel_box("RTW_RearCross", (0.74, 0.012, 0.74),
                               (0.0, bx1 + 0.003, 1.98),
                               mat="Mat_CarBodyRescueRed", livery="emblem", tex_paths=tex_paths, bevel=0.003, segs=1))
    objs.append(make_bevel_box("RTW_RearSeam", (0.022, 0.016, 1.88), (0.0, bx1 + 0.005, 1.56),
                               tile="dark_metal", bevel=0.004, segs=1, tex_paths=tex_paths))
    objs.append(make_bevel_box("RTW_RearStep", (1.94, 0.24, 0.08), (0.0, bx1 + 0.11, 0.42),
                               tile="chrome_exhaust", bevel=0.012, segs=1, tex_paths=tex_paths))
    for sx in (-0.96, 0.96):
        objs.append(make_cyl_part(f"RTW_Grab_{sx}", 0.016, 0.016, 0.82,
                                  loc=(sx, bx1 + 0.055, 1.18), segs=8, tile="chrome_exhaust", tex_paths=tex_paths))

    # Integrated sleek blue emergency lightbar across spoiler crown!
    add_blue_lightbar_sleek(objs, -0.78, 2.66, width=1.60, tex_paths=tex_paths)

    # Trim + 4 wheels (use full RTW wheelbase!)
    full_spec = dict(cab_spec)
    full_spec["yr"] = bx1
    full_spec["y_ra"] = 1.60
    full_meta = dict(meta)
    full_meta["rear_y_ctr"] = bx1
    full_meta["rear_bumper_z"] = 0.68
    add_flush_trim(objs, full_spec, full_meta, tex_paths,
                   mat_body="Mat_CarBodyWhite", livery="base", utility_steel=True, is_van=True)
    return finalize_vehicle_object(objs, "Prop_Veh_AmbulanceRTW_V3")


# ---------------------------------------------------------------------------
# TWO Mandatory Cycles Look-Dev Sheets (12-Tile Showcase + 8-Tile Profile Audit!)
# ---------------------------------------------------------------------------

def render_vehicle_lookdev(tex_paths, out_path, samples=20):
    shots = [
        {"label": "1. HATCHBACK V3 (3/4 FRONT)", "load_fn": lambda: build_hatchback_scene(tex_paths, paint_tint=(0.22, 0.34, 0.46, 1.0)),
         "cam_loc": (-4.4, -4.6, 1.72), "cam_tgt": (0.0, 0.0, 0.72), "studio_scale": 3.4},
        {"label": "2. HATCHBACK AJAR (DOOR+TRUNK)", "load_fn": lambda: build_hatchback_scene(tex_paths, ajar=True, paint_tint=(0.28, 0.42, 0.34, 1.0)),
         "cam_loc": (-4.5, 4.1, 1.92), "cam_tgt": (-0.25, 0.20, 0.78), "studio_scale": 3.6},
        {"label": "3. SEDAN V3 (3/4 FRONT)", "load_fn": lambda: build_sedan_scene(tex_paths, paint_tint=(0.48, 0.14, 0.14, 1.0)),
         "cam_loc": (-4.7, -4.9, 1.70), "cam_tgt": (0.0, 0.0, 0.72), "studio_scale": 3.6},
        {"label": "4. KOMBI V3 (3/4 FRONT)", "load_fn": lambda: build_kombi_scene(tex_paths, paint_tint=(0.24, 0.32, 0.25, 1.0)),
         "cam_loc": (-4.8, -5.0, 1.76), "cam_tgt": (0.0, 0.1, 0.74), "studio_scale": 3.8},

        {"label": "5. SUV V3 (3/4 FRONT)", "load_fn": lambda: build_suv_scene(tex_paths, paint_tint=(0.50, 0.47, 0.40, 1.0)),
         "cam_loc": (-4.7, -4.8, 1.92), "cam_tgt": (0.0, 0.0, 0.85), "studio_scale": 3.8},
        {"label": "6. DELIVERY VAN V3", "load_fn": lambda: build_van_scene(tex_paths, open_doors=False, paint_tint=(0.74, 0.74, 0.71, 1.0)),
         "cam_loc": (-5.5, -5.6, 2.22), "cam_tgt": (0.0, 0.1, 1.15), "studio_scale": 4.4},
        {"label": "7. VAN OPEN V4 (3/4 REAR)", "load_fn": lambda: build_van_scene(tex_paths, open_doors=True, paint_tint=(0.68, 0.70, 0.68, 1.0)),
         "cam_loc": (-5.2, 5.8, 2.18), "cam_tgt": (0.0, 1.0, 1.12), "studio_scale": 4.4},
        {"label": "8. AMBULANCE RTW V3", "load_fn": lambda: build_ambulance_rtw_scene(tex_paths),
         "cam_loc": (-5.9, -5.9, 2.38), "cam_tgt": (0.0, 0.10, 1.28), "studio_scale": 4.6},

        {"label": "9. POLICE TRANSPORTER V4", "load_fn": lambda: build_van_scene(tex_paths, police=True),
         "cam_loc": (-5.5, -5.6, 2.24), "cam_tgt": (0.0, 0.05, 1.18), "studio_scale": 4.4},
        {"label": "10. WRECKED CAR V4 (CRASH)", "load_fn": lambda: build_hatchback_scene(tex_paths, wrecked=True, paint_tint=(0.36, 0.28, 0.22, 1.0)),
         "cam_loc": (-4.1, -4.1, 1.50), "cam_tgt": (-0.15, -0.55, 0.62), "studio_scale": 3.4},
        {"label": "REAR 3/4: KOMBI & PLATES", "load_fn": lambda: build_kombi_scene(tex_paths, paint_tint=(0.24, 0.32, 0.25, 1.0)),
         "cam_loc": (4.4, 4.9, 1.68), "cam_tgt": (0.0, 0.4, 0.74), "studio_scale": 3.8},
        {"label": "CLOSE-UP: ARCH/LIGHT/A-PILLAR", "load_fn": lambda: build_hatchback_scene(tex_paths, paint_tint=(0.22, 0.34, 0.46, 1.0)),
         "cam_loc": (-2.55, -2.90, 0.90), "cam_tgt": (-0.42, -1.48, 0.60), "lens": 50.0, "studio_scale": 2.8},
    ]
    return baker.render_lookdev_grid(shots, out_path, cols=4, rows=3, out_w=2048, out_h=1280, samples=samples,
                                     header_title="ZSE PIPELINE V4  -  MONOCOQUE VEHICLES V2 (ZERO OVERLAP)")


def render_vehicle_audit_lookdev(tex_paths, out_path, samples=16):
    """8-tile pure side-elevation & open-door/cargo audit sheet (long telephoto lens = near-orthographic!)."""
    shots = [
        {"label": "SIDE: HATCHBACK V3", "load_fn": lambda: build_hatchback_scene(tex_paths, paint_tint=(0.22, 0.34, 0.46, 1.0)),
         "cam_loc": (-11.5, 0.0, 0.85), "cam_tgt": (0.0, 0.0, 0.72), "lens": 90.0, "studio_scale": 3.6},
        {"label": "SIDE: SEDAN V3", "load_fn": lambda: build_sedan_scene(tex_paths, paint_tint=(0.48, 0.14, 0.14, 1.0)),
         "cam_loc": (-12.5, 0.0, 0.85), "cam_tgt": (0.0, 0.0, 0.72), "lens": 90.0, "studio_scale": 3.8},
        {"label": "SIDE: KOMBI V3", "load_fn": lambda: build_kombi_scene(tex_paths, paint_tint=(0.24, 0.32, 0.25, 1.0)),
         "cam_loc": (-12.8, 0.0, 0.88), "cam_tgt": (0.0, 0.0, 0.74), "lens": 90.0, "studio_scale": 3.8},
        {"label": "SIDE: SUV V3", "load_fn": lambda: build_suv_scene(tex_paths, paint_tint=(0.50, 0.47, 0.40, 1.0)),
         "cam_loc": (-12.2, 0.0, 0.98), "cam_tgt": (0.0, 0.0, 0.84), "lens": 90.0, "studio_scale": 3.8},

        {"label": "SIDE: DELIVERY VAN V3", "load_fn": lambda: build_van_scene(tex_paths, paint_tint=(0.74, 0.74, 0.71, 1.0)),
         "cam_loc": (-14.5, 0.0, 1.28), "cam_tgt": (0.0, 0.0, 1.18), "lens": 90.0, "studio_scale": 4.4},
        {"label": "SIDE: AMBULANCE RTW V3", "load_fn": lambda: build_ambulance_rtw_scene(tex_paths),
         "cam_loc": (-15.2, 0.0, 1.40), "cam_tgt": (0.0, 0.0, 1.32), "lens": 90.0, "studio_scale": 4.6},
        {"label": "SIDE: POLICE TRANSPORTER V4", "load_fn": lambda: build_van_scene(tex_paths, police=True),
         "cam_loc": (-14.5, 0.0, 1.32), "cam_tgt": (0.0, 0.0, 1.22), "lens": 90.0, "studio_scale": 4.4},
        {"label": "AUDIT: AJAR DOOR + TRUNK", "load_fn": lambda: build_hatchback_scene(tex_paths, ajar=True, paint_tint=(0.28, 0.42, 0.34, 1.0)),
         "cam_loc": (-3.6, 2.5, 1.48), "cam_tgt": (-0.15, 0.45, 0.85), "lens": 45.0, "studio_scale": 3.4},
    ]
    return baker.render_lookdev_grid(shots, out_path, cols=4, rows=2, out_w=2048, out_h=1024, samples=samples,
                                     header_title="ZSE PIPELINE V4  -  SIDE PROFILES & DOOR/CARGO AUDIT V2")


# ---------------------------------------------------------------------------
# Main CLI
# ---------------------------------------------------------------------------

def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="ZSE Vehicles v4 Monocoque Builder & Cycles Baker")
    parser.add_argument("--all", action="store_true", help="Build & export all 10 vehicle FBXs")
    parser.add_argument("--only", action="append", default=None, help="Build & export only matching vehicle name substrings")
    parser.add_argument("--bake", action="store_true", help="Force re-bake of all 4 2K Cycles PBR atlases")
    parser.add_argument("--lookdev", action="store_true", help="Render both Cycles look-dev showcase & audit PNGs")
    parser.add_argument("--out-dir", default=DEFAULT_VEH_DIR)
    parser.add_argument("--tex-dir", default=DEFAULT_TEX_DIR)
    parser.add_argument("--lookdev-out", default=os.path.join(REPO_ROOT, "Temp", "lookdev_v4_vehicles_v2.png"))
    parser.add_argument("--audit-out", default=DEFAULT_AUDIT)
    parser.add_argument("--tex-size", type=int, default=2048)
    parser.add_argument("--samples", type=int, default=16)
    args = parser.parse_args(argv)

    if not (args.all or args.only or args.bake or args.lookdev):
        args.all = True

    tex_paths = ensure_all_bakes(args.tex_dir, force=args.bake, size=args.tex_size)

    stats = []
    if args.all or args.only:
        builders = [
            ("Prop_Veh_Hatchback_V3",          lambda: build_hatchback_scene(tex_paths, ajar=False, paint_tint=(0.24, 0.36, 0.48, 1.0))),
            ("Prop_Veh_Hatchback_V3_Ajar",     lambda: build_hatchback_scene(tex_paths, ajar=True,  paint_tint=(0.30, 0.40, 0.34, 1.0))),
            ("Prop_Veh_Sedan_V3",              lambda: build_sedan_scene(tex_paths, paint_tint=(0.48, 0.14, 0.14, 1.0))),
            ("Prop_Veh_Kombi_V3",              lambda: build_kombi_scene(tex_paths, paint_tint=(0.24, 0.32, 0.25, 1.0))),
            ("Prop_Veh_SUV_V3",                lambda: build_suv_scene(tex_paths, paint_tint=(0.50, 0.47, 0.40, 1.0))),
            ("Prop_Veh_DeliveryVan_V3",        lambda: build_van_scene(tex_paths, open_doors=False, paint_tint=(0.74, 0.74, 0.71, 1.0))),
            ("Prop_Veh_DeliveryVan_Open_V4",   lambda: build_van_scene(tex_paths, open_doors=True,  paint_tint=(0.68, 0.70, 0.68, 1.0))),
            ("Prop_Veh_AmbulanceRTW_V3",       lambda: build_ambulance_rtw_scene(tex_paths)),
            ("Prop_Veh_PoliceTransporter_V4",  lambda: build_van_scene(tex_paths, police=True)),
            ("Prop_Veh_WreckedCar_V4",         lambda: build_hatchback_scene(tex_paths, wrecked=True, paint_tint=(0.36, 0.28, 0.22, 1.0))),
        ]
        for bname, bfn in builders:
            if args.only and not any(tok.lower() in bname.lower() for tok in args.only):
                continue
            obj = bfn()
            stats.append(export_vehicle_fbx(obj, args.out_dir))

        print(f"\n[VEH V4] Summary: {len(stats)} FBXs exported to {args.out_dir}")
        for s in stats:
            assert "Mat_WindowDark" not in s["slots"], f"FORBIDDEN Mat_WindowDark on {s['name']}!"
            assert abs(s["min_z"]) < 0.002, f"Bad grounding minZ={s['min_z']} on {s['name']}!"
            if "Ambulance" in s["name"] or "Police" in s["name"]:
                assert "Slot_CarPaint" not in s["slots"], f"FORBIDDEN Slot_CarPaint leak on {s['name']}!"

    if args.lookdev:
        render_vehicle_lookdev(tex_paths, args.lookdev_out, samples=args.samples)
        render_vehicle_audit_lookdev(tex_paths, args.audit_out, samples=max(12, args.samples - 4))

    print("[VEH V4] DONE!")


if __name__ == "__main__":
    main()
