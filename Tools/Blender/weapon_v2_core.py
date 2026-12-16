"""
ZSE Weapon-Pipeline v2 Core Module (Strictly Export-Free)
=========================================================
Shared Blender 5.0 geometry, CC0 normalization, hard-surface modeling (explicit
profile=0.5 on every bevel), UV preparation, anchor placement, and Viktor v2
First-Person Arm-Rig extraction.

Export-free invariant:
  This module NEVER calls bpy.ops.export_scene.* and contains NO executable
  model-filename export strings. Tools/Blender/build_weapons_v2.py is the sole
  FBX owner.

Coordinate convention (Blender 5.0 -> Unity with axis_forward='-Z', axis_up='Y'):
  - Rigid weapons & mods (bake_space_transform=True):
      Unity(ux, uy, uz) = (-bx, bz, -by)
      * Firearms & Mods: Blender -Y = forward (+Z Unity), +Z = up (+Y Unity), +X = left (-X Unity)
      * Melee:           Blender +Z = shaft up (+Y Unity), -Y = cutting edge forward (+Z Unity)
  - Skinned FP Arms (bake_space_transform=False):
      MPFB2 standard: Blender -Y = facing forward (+Z Unity), +Z = up (+Y Unity)
"""

import json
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


# ---------------------------------------------------------------------------
# Manifest Loading & General Helpers
# ---------------------------------------------------------------------------

def load_manifest(manifest_path=None):
    path = manifest_path or os.path.join(SCRIPT_DIR, "weapon_pipeline_manifest.json")
    with open(path, "r", encoding="utf-8") as f:
        return json.load(f)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def count_tris(objs):
    if not isinstance(objs, (list, tuple)):
        objs = [objs]
    total = 0
    for o in objs:
        if o is None or o.type != "MESH" or o.data is None:
            continue
        total += sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
    return total


def ensure_canonical_uvmap(obj):
    if obj.data.uv_layers:
        obj.data.uv_layers[0].name = "UVMap"
        obj.data.uv_layers.active_index = 0
        while len(obj.data.uv_layers) > 1:
            obj.data.uv_layers.remove(obj.data.uv_layers[-1])
    else:
        obj.data.uv_layers.new(name="UVMap")


def set_smooth_weighted(obj, angle_deg=35.0):
    """Sets clean smooth shading with sharp creases preserved (Blender 5.0 compatible)."""
    mesh = obj.data
    for poly in mesh.polygons:
        poly.use_smooth = True
    # Mark edges sharper than angle_deg as sharp so shading never pillows on hard-surface faces
    bm = bmesh.new()
    bm.from_mesh(mesh)
    thresh = math.radians(angle_deg)
    for edge in bm.edges:
        if len(edge.link_faces) == 2:
            ang = edge.calc_face_angle(0.0)
            edge.smooth = ang < thresh
        else:
            edge.smooth = False
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def smart_unwrap_uv(obj, angle_deg=58.0, margin=0.014):
    """Generates clean, non-overlapping 'UVMap' for Cycles PBR baking."""
    ensure_canonical_uvmap(obj)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(angle_deg),
        island_margin=margin,
        area_weight=0.0,
        correct_aspect=True,
        scale_to_bounds=True,
    )
    bpy.ops.object.mode_set(mode="OBJECT")


def join_mesh_objects(objs, name):
    valid = [o for o in objs if o is not None and o.type == "MESH"]
    if not valid:
        raise RuntimeError(f"join_mesh_objects('{name}') received no valid meshes.")
    for o in valid:
        ensure_canonical_uvmap(o)
    bpy.ops.object.select_all(action="DESELECT")
    for o in valid:
        o.select_set(True)
    bpy.context.view_layer.objects.active = valid[0]
    if len(valid) > 1:
        bpy.ops.object.join()
    out = bpy.context.view_layer.objects.active
    out.name = name
    out.data.name = name + "_Mesh"
    return out


def create_anchor_empties(parent_obj, anchors_dict):
    """Creates unit-scale child Empty objects for all required Anchor_* slots."""
    created = []
    for anc_name, spec in anchors_dict.items():
        if isinstance(spec, (tuple, list)) and len(spec) == 2 and isinstance(spec[0], (tuple, list, Vector)):
            loc, rot = spec
        else:
            loc, rot = spec, (0.0, 0.0, 0.0)
        emp = bpy.data.objects.new(anc_name, None)
        emp.empty_display_type = "ARROWS"
        emp.empty_display_size = 0.025
        bpy.context.collection.objects.link(emp)
        emp.parent = parent_obj
        emp.location = Vector(loc)
        emp.rotation_euler = Euler(rot, "XYZ")
        emp.scale = Vector((1.0, 1.0, 1.0))
        created.append(emp)
    return created


def compute_world_bounds(objs):
    if not isinstance(objs, (list, tuple)):
        objs = [objs]
    mn = Vector((1e9, 1e9, 1e9))
    mx = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        if o is None or o.type != "MESH":
            continue
        mw = o.matrix_world
        for v in o.data.vertices:
            wp = mw @ v.co
            mn.x, mn.y, mn.z = min(mn.x, wp.x), min(mn.y, wp.y), min(mn.z, wp.z)
            mx.x, mx.y, mx.z = max(mx.x, wp.x), max(mx.y, wp.y), max(mx.z, wp.z)
    return mn, mx


# ---------------------------------------------------------------------------
# Procedural Zone Materials for Cycles Baking (Clean-Gritty Stylized PBR)
# ---------------------------------------------------------------------------

ZONE_PRESETS = {
    # All colors in Blender scene-linear space (matches T_WP_Carbine556 & T_UI_Icon_Carbine556 palette)
    "Zone_GunmetalSteel": {
        "color": (0.042, 0.048, 0.056, 1.0),
        "color_var": (0.072, 0.080, 0.094, 1.0),
        "metallic": 0.84,
        "roughness": 0.42,
        "noise_scale": 65.0,
        "bump_strength": 0.08,
    },
    "Zone_DarkSteel": {
        "color": (0.016, 0.018, 0.022, 1.0),
        "color_var": (0.030, 0.034, 0.040, 1.0),
        "metallic": 0.66,
        "roughness": 0.58,
        "noise_scale": 80.0,
        "bump_strength": 0.10,
    },
    "Zone_AnodizedAlu": {
        "color": (0.032, 0.036, 0.044, 1.0),
        "color_var": (0.056, 0.064, 0.076, 1.0),
        "metallic": 0.74,
        "roughness": 0.44,
        "noise_scale": 90.0,
        "bump_strength": 0.06,
    },
    "Zone_HonedSteel": {
        "color": (0.32, 0.35, 0.39, 1.0),
        "color_var": (0.48, 0.51, 0.55, 1.0),
        "metallic": 0.92,
        "roughness": 0.26,
        "noise_scale": 120.0,
        "bump_strength": 0.05,
    },
    "Zone_TacticalPolymer": {
        "color": (0.018, 0.020, 0.024, 1.0),
        "color_var": (0.032, 0.035, 0.042, 1.0),
        "metallic": 0.03,
        "roughness": 0.66,
        "noise_scale": 180.0,
        "bump_strength": 0.14,
    },
    "Zone_GripRubber": {
        "color": (0.012, 0.013, 0.015, 1.0),
        "color_var": (0.022, 0.024, 0.027, 1.0),
        "metallic": 0.0,
        "roughness": 0.80,
        "noise_scale": 240.0,
        "bump_strength": 0.18,
    },
    "Zone_FireAxeRed": {
        "color": (0.28, 0.018, 0.014, 1.0),
        "color_var": (0.42, 0.032, 0.022, 1.0),
        "metallic": 0.20,
        "roughness": 0.46,
        "noise_scale": 48.0,
        "bump_strength": 0.10,
    },
    "Zone_HickoryWood": {
        "color": (0.16, 0.065, 0.022, 1.0),
        "color_var": (0.28, 0.135, 0.052, 1.0),
        "metallic": 0.0,
        "roughness": 0.64,
        "noise_scale": 18.0,
        "wood_stretch": (1.0, 1.0, 12.0),
        "bump_strength": 0.14,
    },
    "Zone_AccentRed": {
        "color": (0.36, 0.024, 0.018, 1.0),
        "color_var": (0.48, 0.038, 0.026, 1.0),
        "metallic": 0.12,
        "roughness": 0.48,
        "noise_scale": 90.0,
        "bump_strength": 0.05,
    },
    "Zone_Brass": {
        "color": (0.34, 0.20, 0.045, 1.0),
        "color_var": (0.48, 0.30, 0.080, 1.0),
        "metallic": 0.86,
        "roughness": 0.34,
        "noise_scale": 100.0,
        "bump_strength": 0.04,
    },
    "Zone_LampLens": {
        "color": (0.85, 0.76, 0.56, 1.0),
        "color_var": (0.98, 0.90, 0.70, 1.0),
        "metallic": 0.10,
        "roughness": 0.12,
        "noise_scale": 40.0,
        "bump_strength": 0.0,
        "emission": (1.0, 0.91, 0.72, 1.0),
        "emission_strength": 1.6,
    },
    "Zone_BoreDark": {
        "color": (0.005, 0.006, 0.008, 1.0),
        "color_var": (0.010, 0.012, 0.015, 1.0),
        "metallic": 0.40,
        "roughness": 0.85,
        "noise_scale": 50.0,
        "bump_strength": 0.0,
    },
}


def get_or_create_zone_material(zone_name):
    """Creates a Cycles-ready procedural PBR zone material (used as input to Cycles baking)."""
    mat = bpy.data.materials.get(zone_name)
    if mat is not None:
        return mat

    preset = ZONE_PRESETS.get(zone_name, ZONE_PRESETS["Zone_GunmetalSteel"])
    mat = bpy.data.materials.new(name=zone_name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    mapping = nt.nodes.new("ShaderNodeMapping")
    stretch = preset.get("wood_stretch", (1.0, 1.0, 1.0))
    mapping.inputs["Scale"].default_value = stretch
    nt.links.new(tc.outputs["Object"], mapping.inputs["Vector"])

    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = preset["noise_scale"]
    noise.inputs["Detail"].default_value = 6.0
    noise.inputs["Roughness"].default_value = 0.6
    nt.links.new(mapping.outputs["Vector"], noise.inputs["Vector"])

    mix_col = nt.nodes.new("ShaderNodeMix")
    mix_col.data_type = "RGBA"
    mix_col.inputs[6].default_value = preset["color"]
    mix_col.inputs[7].default_value = preset["color_var"]
    nt.links.new(noise.outputs["Fac"], mix_col.inputs[0])

    # Subtle edge highlight via Pointiness for clean-gritty readability
    geom = nt.nodes.new("ShaderNodeNewGeometry")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.51
    ramp.color_ramp.elements[0].color = (0.0, 0.0, 0.0, 1.0)
    ramp.color_ramp.elements[1].position = 0.58
    ramp.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(geom.outputs["Pointiness"], ramp.inputs["Fac"])

    wear_mix = nt.nodes.new("ShaderNodeMix")
    wear_mix.data_type = "RGBA"
    wear_mix.inputs[7].default_value = (0.24, 0.26, 0.30, 1.0) if preset["metallic"] > 0.2 else (0.10, 0.095, 0.09, 1.0)
    nt.links.new(mix_col.outputs[2], wear_mix.inputs[6])

    wear_scale = nt.nodes.new("ShaderNodeMath")
    wear_scale.operation = "MULTIPLY"
    wear_scale.inputs[1].default_value = 0.22 if preset["metallic"] > 0.2 else 0.12
    nt.links.new(ramp.outputs["Color"], wear_scale.inputs[0])
    nt.links.new(wear_scale.outputs["Value"], wear_mix.inputs[0])

    nt.links.new(wear_mix.outputs[2], bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = preset["metallic"]

    # Subtle roughness breakup
    rough_map = nt.nodes.new("ShaderNodeMapRange")
    r_base = preset["roughness"]
    rough_map.inputs["To Min"].default_value = max(0.08, r_base - 0.06)
    rough_map.inputs["To Max"].default_value = min(0.95, r_base + 0.06)
    nt.links.new(noise.outputs["Fac"], rough_map.inputs["Value"])
    nt.links.new(rough_map.outputs["Result"], bsdf.inputs["Roughness"])

    if preset.get("bump_strength", 0.0) > 0.001:
        bump = nt.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = preset["bump_strength"]
        bump.inputs["Distance"].default_value = 0.0025
        nt.links.new(noise.outputs["Fac"], bump.inputs["Height"])
        nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    if "emission" in preset:
        bsdf.inputs["Emission Color"].default_value = preset["emission"]
        bsdf.inputs["Emission Strength"].default_value = preset.get("emission_strength", 1.5)

    return mat


def get_or_create_special_material(name, rgba, alpha=1.0, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Alpha"].default_value = alpha
        bsdf.inputs["Roughness"].default_value = 0.08
        if emission is not None:
            bsdf.inputs["Emission Color"].default_value = emission
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def assign_material(obj, mat):
    if isinstance(mat, str):
        mat = get_or_create_zone_material(mat)
    obj.data.materials.clear()
    obj.data.materials.append(mat)


# ---------------------------------------------------------------------------
# Blender 5.0 Hard-Surface Primitives (EXPLICIT profile=0.5 on ALL bevels!)
# ---------------------------------------------------------------------------

def make_hs_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), bevel=0.003, segments=2, mat="Zone_DarkSteel"):
    """Beveled hard-surface block with explicit profile=0.5 (zero Blender 5.0 concave notches)."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=bevel,
            segments=segments,
            profile=0.5,
            affect="EDGES",
            clamp_overlap=True,
        )
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    set_smooth_weighted(obj, 35.0)
    assign_material(obj, mat)
    return obj


def make_hs_cylinder(name, r1, r2, depth, segments=16, loc=(0, 0, 0), rot=(0, 0, 0), bevel=0.0012, bevel_segments=1, mat="Zone_GunmetalSteel"):
    """Beveled hard-surface cylinder/cone with explicit profile=0.5 on end rims."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=r1, radius2=r2, depth=depth)
    if bevel > 0.0:
        rim_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(40.0)]
        if rim_edges:
            bmesh.ops.bevel(
                bm,
                geom=rim_edges,
                offset=bevel,
                segments=bevel_segments,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    set_smooth_weighted(obj, 35.0)
    assign_material(obj, mat)
    return obj


def make_lofted_profile(name, rings, closed_ends=True, mat="Zone_HickoryWood", end_bevel=0.0):
    """Creates a clean continuous spline-lofted quad mesh from cross-section rings."""
    bm = bmesh.new()
    n_rings = len(rings)
    n_seg = len(rings[0])
    v_rings = [[bm.verts.new(Vector(p)) for p in r] for r in rings]
    for i in range(n_rings - 1):
        r0, r1 = v_rings[i], v_rings[i + 1]
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
    if closed_ends:
        cap0 = bm.faces.new(list(reversed(v_rings[0])))
        cap1 = bm.faces.new(list(v_rings[-1]))
        bmesh.ops.triangulate(bm, faces=[cap0, cap1])
    bmesh.ops.dissolve_degenerate(bm, dist=1e-5, edges=bm.edges)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if end_bevel > 0.0:
        sharp = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(55.0)]
        if sharp:
            bmesh.ops.bevel(
                bm,
                geom=sharp,
                offset=end_bevel,
                segments=2,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
    ngons = [f for f in bm.faces if len(f.verts) > 4]
    if ngons:
        bmesh.ops.triangulate(bm, faces=ngons)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-5, edges=bm.edges)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    set_smooth_weighted(obj, 38.0)
    assign_material(obj, mat)
    return obj


def make_picatinny_clamp(prefix, length_y=0.042, z_base=0.0, width_x=0.025, mat_body="Zone_AnodizedAlu", mat_bolt="Zone_GunmetalSteel"):
    """Authentic Picatinny rail clamp base with side locking bar and knurled cross-bolt nut."""
    parts = [
        # Main dovetail clamp saddle straddling the rail at Z=z_base
        make_hs_box(f"{prefix}_ClampBody", (width_x, length_y, 0.0095), (0.0, 0.0, z_base + 0.0048), bevel=0.0014, segments=1, mat=mat_body),
        # Lower jaw rails hugging Picatinny undercut
        make_hs_box(f"{prefix}_JawL", (0.0048, length_y * 0.92, 0.0055), (width_x * 0.45, 0.0, z_base + 0.0015), bevel=0.0008, segments=1, mat=mat_body),
        make_hs_box(f"{prefix}_JawR", (0.0048, length_y * 0.92, 0.0055), (-width_x * 0.45, 0.0, z_base + 0.0015), bevel=0.0008, segments=1, mat=mat_body),
        # Locking plate + hex/knurled thumb nut on left side (+X in Blender = -X Unity left)
        make_hs_box(f"{prefix}_ClampPlate", (0.004, length_y * 0.72, 0.0085), (width_x * 0.52, 0.0, z_base + 0.0045), bevel=0.0008, segments=1, mat=mat_bolt),
        make_hs_cylinder(f"{prefix}_ThumbNut", 0.0052, 0.0052, 0.0065, 12, (width_x * 0.58, 0.0, z_base + 0.0045), (0.0, math.pi * 0.5, 0.0), bevel=0.0008, mat=mat_bolt),
    ]
    return parts


# ---------------------------------------------------------------------------
# 1. CENTRAL VIKTOR v2 FIRST-PERSON ARM RIG (FP_Viktor_Arms)
# ---------------------------------------------------------------------------

ARM_BONE_PREFIXES = (
    "mixamorig:LeftShoulder",
    "mixamorig:LeftArm",
    "mixamorig:LeftForeArm",
    "mixamorig:LeftHand",
    "mixamorig:RightShoulder",
    "mixamorig:RightArm",
    "mixamorig:RightForeArm",
    "mixamorig:RightHand",
)


def _is_arm_bone(bone_name):
    return any(bone_name.startswith(p) for p in ARM_BONE_PREFIXES)


def build_fp_viktor_arms(char_tex_dir):
    """
    Extracts the central, rigged Viktor v2 First-Person Arm-Rig directly from
    char_v2_pipeline (MPFB2 male_casualsuit05 sleeves + toigo_gloves_short gloves
    + mixamo_unity arm/hand/finger bone hierarchy).
    Uses Viktor v2's existing materials (Mat_Char_Survivor_Jacket & Mat_Char_Survivor_Rig)
    -> 100% visual coherence at 0.0 MB extra VRAM!
    Returns (rig_obj, arms_mesh_obj, stats_dict).
    """
    import char_v2_pipeline as cv2
    from char_skin_baker import get_viktor_macro, remove_helper_geometry

    clear_scene()

    # 1. Create normalized 1.80m MPFB2 Viktor with helper geometry intact for .mhclo fitting
    body_ref, rig = cv2.create_mpfb_human_keep_helpers(get_viktor_macro(), target_height=1.80)
    rig.name = "FP_Viktor_Arms_Rig"

    # 2. Fit Viktor's exact MPFB2 CC0 jacket & gloves
    suit_obj, _ = cv2.load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit05", "Clothes")
    gloves_obj, _ = cv2.load_mpfb_mhclo(body_ref, "clothes", "toigo_gloves_short", "Clothes")
    remove_helper_geometry(body_ref)

    jacket_outer, collar_shirt, pants_base = cv2.split_casualsuit05_into_jacket_and_pants(suit_obj)
    bpy.data.objects.remove(collar_shirt, do_unlink=True)
    bpy.data.objects.remove(pants_base, do_unlink=True)

    # Refresh clean weights from body_ref onto jacket_outer BEFORE sleeve isolation
    cv2.bind_multi_bone_gear(jacket_outer, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    # 3. Isolate ONLY the sleeves (upper arm -> cuff) from jacket_outer
    for m in list(jacket_outer.modifiers):
        jacket_outer.modifiers.remove(m)
    jacket_outer.parent = None

    arm_vg_idxs = {
        vg.index for vg in jacket_outer.vertex_groups
        if vg.name in (
            "mixamorig:LeftArm", "mixamorig:LeftForeArm", "mixamorig:LeftHand",
            "mixamorig:RightArm", "mixamorig:RightForeArm", "mixamorig:RightHand",
        )
    }
    torso_vg_idxs = {
        vg.index for vg in jacket_outer.vertex_groups
        if vg.name in (
            "mixamorig:Hips", "mixamorig:Spine", "mixamorig:Spine1", "mixamorig:Spine2",
            "mixamorig:LeftUpLeg", "mixamorig:RightUpLeg",
        )
    }

    bm_s = bmesh.new()
    bm_s.from_mesh(jacket_outer.data)
    dvert = bm_s.verts.layers.deform.active
    del_faces = []
    for f in bm_s.faces:
        arm_w = 0.0
        torso_w = 0.0
        for v in f.verts:
            dv = v[dvert]
            arm_w += sum(dv[idx] for idx in arm_vg_idxs if idx in dv)
            torso_w += sum(dv[idx] for idx in torso_vg_idxs if idx in dv)
        arm_w /= max(1, len(f.verts))
        torso_w /= max(1, len(f.verts))
        # Strictly keep ONLY sleeve + deltoid faces (ZERO torso skirt / waist pocket flaps!)
        if arm_w < 0.55 or torso_w > 0.30:
            del_faces.append(f)
    if del_faces:
        bmesh.ops.delete(bm_s, geom=del_faces, context="FACES")
        orph = [v for v in bm_s.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm_s, geom=orph, context="VERTS")
    bm_s.to_mesh(jacket_outer.data)
    bm_s.free()
    jacket_outer.data.update()
    jacket_outer.name = "FP_Viktor_Sleeves"
    ensure_canonical_uvmap(jacket_outer)

    # 4. Optimize gloves cleanly (preserving articulated 5 fingers) + trim upper cuff inside sleeve
    for m in list(gloves_obj.modifiers):
        gloves_obj.modifiers.remove(m)
    gloves_obj.parent = None

    dec = gloves_obj.modifiers.new("Decimate", "DECIMATE")
    dec.decimate_type = "COLLAPSE"
    dec.ratio = 0.24
    dec.use_collapse_triangulate = False
    bpy.ops.object.select_all(action="DESELECT")
    gloves_obj.select_set(True)
    bpy.context.view_layer.objects.active = gloves_obj
    bpy.ops.object.modifier_apply(modifier=dec.name)

    bm_g = bmesh.new()
    bm_g.from_mesh(gloves_obj.data)
    del_g = []
    for side_prefix in ("Left", "Right"):
        w_b = rig.data.bones[f"mixamorig:{side_prefix}Hand"]
        fa_b = rig.data.bones[f"mixamorig:{side_prefix}ForeArm"]
        wrist_p = Vector(w_b.head_local)
        up_arm = (Vector(fa_b.head_local) - wrist_p).normalized()
        for f in bm_g.faces:
            c = f.calc_center_median()
            if (c - wrist_p).length < 0.14 and (c - wrist_p).dot(up_arm) > 0.015:
                del_g.append(f)
    if del_g:
        bmesh.ops.delete(bm_g, geom=list(set(del_g)), context="FACES")
        orph = [v for v in bm_g.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm_g, geom=orph, context="VERTS")
    bm_g.to_mesh(gloves_obj.data)
    bm_g.free()
    gloves_obj.data.update()
    ensure_canonical_uvmap(gloves_obj)

    # 5. Wire Viktor v2's exact material names (shared in Unity at 0 MB extra VRAM!)
    mat_jacket = _create_preview_char_mat(
        "Mat_Char_Survivor_Jacket", char_tex_dir, "T_Char_Viktor_Jacket",
        base_tint=(1.0, 1.0, 1.0, 1.0), roughness=0.78, uv_scale=1.0,
    )
    mat_gloves = _create_preview_char_mat(
        "Mat_Char_Survivor_Rig", char_tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.34, 0.36, 0.39, 1.0), roughness=0.74, uv_scale=3.0,
    )
    assign_material(jacket_outer, mat_jacket)
    assign_material(gloves_obj, mat_gloves)

    # Lightly optimize sleeves only if combined tris > 5200
    combined_tris = count_tris([jacket_outer, gloves_obj])
    if combined_tris > 5000:
        ratio = max(0.45, (4700 - count_tris(gloves_obj)) / max(1, count_tris(jacket_outer)))
        if ratio < 0.98:
            dm = jacket_outer.modifiers.new("DecimateSleeves", "DECIMATE")
            dm.decimate_type = "COLLAPSE"
            dm.ratio = ratio
            dm.use_collapse_triangulate = False
            bpy.ops.object.select_all(action="DESELECT")
            jacket_outer.select_set(True)
            bpy.context.view_layer.objects.active = jacket_outer
            bpy.ops.object.modifier_apply(modifier=dm.name)

    # Join sleeves + gloves into one 2-material SkinnedMesh and transfer clean weights from body_ref
    arms_obj = join_mesh_objects([jacket_outer, gloves_obj], "FP_Viktor_Arms_Mesh")
    for p in arms_obj.data.polygons:
        p.use_smooth = True
    cv2.bind_multi_bone_gear(arms_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.30)

    # 6. Prune skeleton to FP_Arms_Root + L/R Shoulder -> Arm -> ForeArm -> Hand -> Fingers
    #    and shift origin to shoulder-center (0, 0, 0) so Unity weaponPivot alignment is effortless!
    l_arm_head = Vector(rig.data.bones["mixamorig:LeftArm"].head_local)
    r_arm_head = Vector(rig.data.bones["mixamorig:RightArm"].head_local)
    shoulder_center = (l_arm_head + r_arm_head) * 0.5
    shift = Vector((-shoulder_center.x, -shoulder_center.y, -shoulder_center.z))

    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")

    # Create clean FP_Arms_Root bone at origin (0, 0, 0)
    root_eb = rig.data.edit_bones.new("FP_Arms_Root")
    root_eb.head = Vector((0.0, 0.0, -0.05))
    root_eb.tail = Vector((0.0, 0.0, 0.05))

    # Reparent LeftShoulder & RightShoulder to FP_Arms_Root, remove all non-arm bones
    for bn in ("mixamorig:LeftShoulder", "mixamorig:RightShoulder"):
        eb = rig.data.edit_bones.get(bn)
        if eb is not None:
            eb.use_connect = False
            eb.parent = root_eb

    to_remove = [
        eb for eb in list(rig.data.edit_bones)
        if eb.name != "FP_Arms_Root" and not _is_arm_bone(eb.name)
    ]
    for eb in to_remove:
        rig.data.edit_bones.remove(eb)

    # Shift all kept arm bones by -shoulder_center
    for eb in rig.data.edit_bones:
        if eb.name != "FP_Arms_Root":
            eb.head = eb.head + shift
            eb.tail = eb.tail + shift

    bpy.ops.object.mode_set(mode="OBJECT")

    # Shift mesh vertices by exact same delta and purge non-arm vertex groups
    for v in arms_obj.data.vertices:
        v.co += shift
    arms_obj.data.update()

    kept_bone_names = {b.name for b in rig.data.bones}
    for vg in list(arms_obj.vertex_groups):
        if vg.name not in kept_bone_names:
            arms_obj.vertex_groups.remove(vg)

    # Re-normalize remaining arm weights (assign any stray shoulder-border vert to LeftArm/RightArm)
    l_sh_vg = arms_obj.vertex_groups.get("mixamorig:LeftShoulder") or arms_obj.vertex_groups.new(name="mixamorig:LeftShoulder")
    r_sh_vg = arms_obj.vertex_groups.get("mixamorig:RightShoulder") or arms_obj.vertex_groups.new(name="mixamorig:RightShoulder")
    for v in arms_obj.data.vertices:
        tot = sum(g.weight for g in v.groups)
        if tot < 1e-4:
            (l_sh_vg if v.co.x >= 0.0 else r_sh_vg).add([v.index], 1.0, "REPLACE")
    bpy.ops.object.select_all(action="DESELECT")
    arms_obj.select_set(True)
    bpy.context.view_layer.objects.active = arms_obj
    bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)

    # Cleanup reference body
    bpy.data.objects.remove(body_ref, do_unlink=True)

    tris = count_tris(arms_obj)
    stats = {
        "tris": tris,
        "bones": len(rig.data.bones),
        "materials": [m.name for m in arms_obj.data.materials],
    }
    print(f"[WEAPON V2 CORE] Built FP_Viktor_Arms: {tris} tris, {len(rig.data.bones)} bones, mats={stats['materials']}")
    return rig, arms_obj, stats


def _create_preview_char_mat(name, tex_dir, prefix, base_tint=(1, 1, 1, 1), roughness=0.76, uv_scale=1.0):
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    bsdf.inputs["Base Color"].default_value = base_tint
    bsdf.inputs["Roughness"].default_value = roughness

    alb_p = os.path.join(tex_dir, f"{prefix}_Albedo.png") if tex_dir else ""
    norm_p = os.path.join(tex_dir, f"{prefix}_Normal.png") if tex_dir else ""
    if alb_p and os.path.exists(alb_p):
        tc = nt.nodes.new("ShaderNodeTexCoord")
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (uv_scale, uv_scale, 1.0)
        nt.links.new(tc.outputs["UV"], mp.inputs["Vector"])
        t_alb = nt.nodes.new("ShaderNodeTexImage")
        t_alb.image = bpy.data.images.load(os.path.abspath(alb_p))
        nt.links.new(mp.outputs["Vector"], t_alb.inputs["Vector"])
        if base_tint != (1.0, 1.0, 1.0, 1.0):
            mx = nt.nodes.new("ShaderNodeMix")
            mx.data_type = "RGBA"
            mx.blend_type = "MULTIPLY"
            mx.inputs[0].default_value = 1.0
            mx.inputs[7].default_value = base_tint
            nt.links.new(t_alb.outputs["Color"], mx.inputs[6])
            nt.links.new(mx.outputs[2], bsdf.inputs["Base Color"])
        else:
            nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])
        if norm_p and os.path.exists(norm_p):
            t_n = nt.nodes.new("ShaderNodeTexImage")
            t_n.image = bpy.data.images.load(os.path.abspath(norm_p))
            t_n.image.colorspace_settings.name = "Non-Color"
            nt.links.new(mp.outputs["Vector"], t_n.inputs["Vector"])
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nm.inputs["Strength"].default_value = 0.72
            nt.links.new(t_n.outputs["Color"], nm.inputs["Color"])
            nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


# ---------------------------------------------------------------------------
# 2. CC0 FIREARM IMPORT & ZSE NORMALIZATION (Pilot: gun_carbine_556)
# ---------------------------------------------------------------------------

def _import_cc0_file(abs_path):
    """Imports a CC0 3D asset (.glb/.gltf/.obj/model), baking parent transforms before cleanup."""
    ext = os.path.splitext(abs_path)[1].lower().lstrip(".")
    before = set(bpy.data.objects)
    if ext in ("glb", "gltf"):
        bpy.ops.import_scene.gltf(filepath=abs_path)
    elif ext == "obj":
        bpy.ops.wm.obj_import(filepath=abs_path)
    else:
        getattr(bpy.ops.import_scene, ext)(filepath=abs_path)
    bpy.context.view_layer.update()
    imported = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in imported if o.type == "MESH"]
    # CRITICAL: bake full world transform (including any FBX/GLB parent empty rotation/scale) BEFORE unparenting!
    for o in meshes:
        mw = o.matrix_world.copy()
        o.parent = None
        o.matrix_world = Matrix.Identity(4)
        o.data.transform(mw)
        o.data.update()
    for o in imported:
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    return meshes


def _build_m4a1_textured_source_material(tex_dir):
    """Wires BigWhyaaa's verified CC0 M4A1 PBR textures into Principled BSDF for Cycles baking."""
    mat = bpy.data.materials.new("Zone_CC0_Carbine_PBR")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    def load_tex(fname, cs="sRGB"):
        p = os.path.join(tex_dir, fname)
        if not os.path.exists(p):
            return None
        img = bpy.data.images.load(os.path.abspath(p))
        try:
            img.colorspace_settings.name = cs
        except Exception:
            pass
        node = nt.nodes.new("ShaderNodeTexImage")
        node.image = img
        return node

    t_col = load_tex("M4A1_Base_Color.png", "sRGB")
    t_met = load_tex("M4A1_Metallic.png", "Non-Color")
    t_rgh = load_tex("M4A1_Roughness.png", "Non-Color")
    t_nrm = load_tex("M4A1_Normal.png", "Non-Color")

    if t_col:
        # Calibrate slightly into ZSE Clean-Gritty gunmetal range (avoid pitch-black crush)
        bc = nt.nodes.new("ShaderNodeBrightContrast")
        bc.inputs["Bright"].default_value = 0.035
        bc.inputs["Contrast"].default_value = 0.04
        nt.links.new(t_col.outputs["Color"], bc.inputs["Color"])
        nt.links.new(bc.outputs["Color"], bsdf.inputs["Base Color"])
    else:
        bsdf.inputs["Base Color"].default_value = (0.18, 0.20, 0.23, 1.0)

    if t_met:
        nt.links.new(t_met.outputs["Color"], bsdf.inputs["Metallic"])
    else:
        bsdf.inputs["Metallic"].default_value = 0.72

    if t_rgh:
        nt.links.new(t_rgh.outputs["Color"], bsdf.inputs["Roughness"])
    else:
        bsdf.inputs["Roughness"].default_value = 0.46

    if t_nrm:
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = 0.85
        nt.links.new(t_nrm.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def build_cc0_carbine_556(weapon_entry, repo_root=REPO_ROOT):
    """
    Imports & normalizes BigWhyaaa's CC0 1.0 M4A1 Assault Rifle into ZSE's
    WP_Carbine556 contract:
      - Native Blender -Y forward (+Z Unity), +Z up (+Y Unity)
      - Scaled to exact targetLengthMeters (0.82m)
      - Origin (0,0,0) on receiver/grip reference axis (X=0)
      - Clean optimization into [3500, 8000] tris preserving original CC0 UVs
      - Exact measured Anchor_* empties (Grip_R, Grip_L, Muzzle, Optic, IronSight, Mag, Rail, Eject)
    Returns (weapon_obj, anchor_empties, extra_objects, bake_info).
    """
    clear_scene()
    src_rel = weapon_entry["sourceFile"]
    src_abs = os.path.join(repo_root, src_rel)
    if not os.path.exists(src_abs):
        raise FileNotFoundError(f"Missing CC0 source asset: {src_abs}")

    meshes = _import_cc0_file(src_abs)
    if not meshes:
        raise RuntimeError(f"No meshes imported from {src_abs}")

    # Apply transforms so all sub-mesh vertices live in world space for exact measurement
    for o in meshes:
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        ensure_canonical_uvmap(o)

    # Determine muzzle direction from Barrel vs Stock sub-meshes (ensure muzzle points along -Y!)
    by_name = {o.name.lower(): o for o in meshes}
    barrel_obj = by_name.get("barrel")
    stock_obj = by_name.get("stock")
    if barrel_obj and stock_obj:
        b_mn, b_mx = compute_world_bounds(barrel_obj)
        s_mn, s_mx = compute_world_bounds(stock_obj)
        b_cy = 0.5 * (b_mn.y + b_mx.y)
        s_cy = 0.5 * (s_mn.y + s_mx.y)
        if b_cy > s_cy:
            # Muzzle currently points +Y -> rotate 180 deg around Z so muzzle points -Y (Unity +Z)!
            for o in meshes:
                for v in o.data.vertices:
                    v.co.x = -v.co.x
                    v.co.y = -v.co.y
                o.data.update()

    # Measure total bounds and uniformly scale to targetLengthMeters (0.82m)
    mn, mx = compute_world_bounds(meshes)
    cur_len = max(1e-4, mx.y - mn.y)
    target_len = float(weapon_entry.get("targetLengthMeters", 0.82))
    scale_f = target_len / cur_len

    # Measure Base (receiver/pistol-grip) center to establish crisp pivot at trigger/receiver core
    base_obj = by_name.get("base", meshes[0])
    base_mn, base_mx = compute_world_bounds(base_obj)
    cx = 0.5 * (mn.x + mx.x)
    # Place origin at receiver center X=0, rear-lower trigger area Y, bore-minus-0.056m Z
    origin_y = base_mn.y + (base_mx.y - base_mn.y) * 0.52
    origin_z = base_mn.z + (base_mx.z - base_mn.z) * 0.58

    for o in meshes:
        for v in o.data.vertices:
            v.co.x = (v.co.x - cx) * scale_f
            v.co.y = (v.co.y - origin_y) * scale_f
            v.co.z = (v.co.z - origin_z) * scale_f
        o.data.update()

    # Lower rear sight assembly ('Sight' + 'Sight_2') slightly into low-profile backup stance
    # so WP_Mod_RedDot sits cleanly above it with unobstructed Lower-1/3 co-witness!
    rear_sight = by_name.get("sight")
    rear_sight_2 = by_name.get("sight_2")
    for rs_obj in (rear_sight, rear_sight_2):
        if rs_obj:
            rs_mn, _ = compute_world_bounds(rs_obj)
            rs_base_z = rs_mn.z
            for v in rs_obj.data.vertices:
                if v.co.z > rs_base_z + 0.006:
                    v.co.z = rs_base_z + 0.006 + (v.co.z - (rs_base_z + 0.006)) * 0.55
            rs_obj.data.update()

    # Measure exact feature bounds AFTER normalization for millimeter-accurate anchors!
    all_mn, all_mx = compute_world_bounds(meshes)
    b_mn, b_mx = compute_world_bounds(barrel_obj) if barrel_obj else (all_mn, all_mx)
    base_mn, base_mx = compute_world_bounds(base_obj)
    mag_obj = by_name.get("magazine")
    mag_mn, mag_mx = compute_world_bounds(mag_obj) if mag_obj else (base_mn, base_mx)
    trig_obj = by_name.get("trigger")
    trig_mn, trig_mx = compute_world_bounds(trig_obj) if trig_obj else (base_mn, base_mx)
    ej_obj = by_name.get("ejector_lid") or by_name.get("ejector_2")
    ej_mn, ej_mx = compute_world_bounds(ej_obj) if ej_obj else (base_mn, base_mx)

    # Top rail surface height (measure upper receiver top around Y in [base_mn.y, base_mx.y])
    top_rail_zs = [
        v.co.z for v in base_obj.data.vertices
        if abs(v.co.x) < 0.012 and (base_mn.y + 0.02) <= v.co.y <= (base_mx.y - 0.02)
    ]
    top_rail_z = max(top_rail_zs) if top_rail_zs else base_mx.z

    # Barrel bore center Z (from muzzle tip vertices near all_mn.y)
    muzzle_verts = [v.co for v in (barrel_obj or base_obj).data.vertices if v.co.y < all_mn.y + 0.025]
    muzzle_z = (sum(p.z for p in muzzle_verts) / len(muzzle_verts)) if muzzle_verts else (top_rail_z - 0.036)

    # Iron sight height: align cleanly with the M4A1 front sight post apex on Barrel
    iron_sight_z = (b_mx.z - 0.006) if barrel_obj else (top_rail_z + 0.024)

    # Handguard / bottom rail center Y (between receiver front and gas block)
    rail_y = base_mn.y - 0.105
    # Measure underside of handguard at rail_y for Anchor_Rail
    hg_verts = [v.co for v in (barrel_obj or base_obj).data.vertices if abs(v.co.y - rail_y) < 0.045]
    rail_z = min(p.z for p in hg_verts) if hg_verts else (muzzle_z - 0.030)

    # Right-hand pistol grip palm center (just behind/below trigger)
    grip_r_y = trig_mx.y + 0.032
    grip_r_z = trig_mn.z - 0.038

    # Left-hand support grip center underneath forend handguard
    grip_l_y = base_mn.y - 0.105
    grip_l_z = rail_z - 0.014

    # All anchors in Blender space (muzzle along -Y -> Unity +Z, +Z -> Unity +Y, +X -> Unity -X!)
    anchors = {
        "Anchor_Grip_R": ((0.0, grip_r_y, grip_r_z), (0.0, 0.0, 0.0)),
        "Anchor_Grip_L": ((0.005, grip_l_y, grip_l_z), (0.0, 0.0, 0.0)),
        "Anchor_Muzzle": ((0.0, all_mn.y, muzzle_z), (0.0, 0.0, 0.0)),
        "Anchor_Optic": ((0.0, 0.5 * (base_mn.y + base_mx.y) - 0.012, top_rail_z), (0.0, 0.0, 0.0)),
        "Anchor_IronSight": ((0.0, base_mx.y - 0.035, iron_sight_z), (0.0, 0.0, 0.0)),
        "Anchor_Mag": ((0.0, 0.5 * (mag_mn.y + mag_mx.y) + 0.008, 0.5 * (mag_mn.z + mag_mx.z) + 0.035), (0.0, 0.0, 0.0)),
        "Anchor_Rail": ((0.0, rail_y, rail_z), (0.0, 0.0, 0.0)),
        "Anchor_Eject": ((-0.020, 0.5 * (ej_mn.y + ej_mx.y), 0.5 * (ej_mn.z + ej_mx.z)), (0.0, 0.0, 0.0)),
    }

    # Assign BigWhyaaa's CC0 PBR texture set onto all sub-meshes before joining
    cc0_tex_dir = os.path.join(os.path.dirname(src_abs), "m4a1_textures")
    src_mat = _build_m4a1_textured_source_material(cc0_tex_dir)
    for o in meshes:
        assign_material(o, src_mat)
        set_smooth_weighted(o, 38.0)

    weapon_obj = join_mesh_objects(meshes, weapon_entry["fbxName"])
    ensure_canonical_uvmap(weapon_obj)

    # Gentle optimization only if above maxTris (9236 -> ~7200 tris, keeping sharp silhouette & UVs intact)
    max_tris = int(weapon_entry["polyBudget"]["maxTris"])
    cur_tris = count_tris(weapon_obj)
    if cur_tris > max_tris - 300:
        ratio = (max_tris - 600) / float(cur_tris)
        dm = weapon_obj.modifiers.new("DecimateBudget", "DECIMATE")
        dm.decimate_type = "COLLAPSE"
        dm.ratio = max(0.55, min(0.95, ratio))
        dm.use_collapse_triangulate = False
        bpy.ops.object.select_all(action="DESELECT")
        weapon_obj.select_set(True)
        bpy.context.view_layer.objects.active = weapon_obj
        bpy.ops.object.modifier_apply(modifier=dm.name)
        set_smooth_weighted(weapon_obj, 38.0)

    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")

    anchor_objs = create_anchor_empties(weapon_obj, anchors)
    final_tris = count_tris(weapon_obj)
    print(f"[WEAPON V2 CORE] Built {weapon_obj.name} from CC0 M4A1: {final_tris} tris, len={target_len:.2f}m, anchors={len(anchor_objs)}")
    return weapon_obj, anchor_objs, [], {"preserve_existing_uv": True, "source_tex_dir": cc0_tex_dir}


# ---------------------------------------------------------------------------
# 3. BLENDER 5.0 HARD-SURFACE BUILDERS (Pilot: FireAxe + All 4 Mods)
# ---------------------------------------------------------------------------

def build_fire_axe(weapon_entry):
    """
    High-detail Blender 5.0 Hard-Surface Firefighter Axe (melee_fire_axe):
      - Ergonomically S-curved hickory haft (lofted oval profile + fawn's-foot swell)
      - Ribbed vulcanized rubber lower grip wrap + steel collar/wedge
      - Forged firefighter axe head (weathered red enamel cheeks + dual-beveled
        honed steel cutting bit + conical rear breaching pick)
      - Explicit profile=0.5 on all bevels, +Z shaft up (Unity +Y), -Y cutting bit forward (Unity +Z)
      - Origin (0,0,0) = Anchor_Grip_R (lower grip center)
    """
    clear_scene()
    parts = []

    # 1. Ergonomic S-curved Hickory Haft (total ~0.82m from z=-0.16 to z=+0.66)
    # Centerline curve y(z) gives authentic firefighter axe sweep + fawn's foot flare at bottom!
    z_samples = [
        -0.165, -0.145, -0.115, -0.070, -0.015, 0.045, 0.110, 0.180,
         0.255,  0.335,  0.415,  0.495,  0.565, 0.625, 0.670,
    ]
    n_seg = 16
    grip_rings = []
    wood_rings = []

    def haft_profile(z):
        t = (z + 0.165) / 0.835
        # Classic S-curve: slight rearward fawn's foot at bottom (+Y), forward belly mid, straight into eye
        cy = 0.018 * math.exp(-((t / 0.14) ** 2)) - 0.012 * math.sin(t * math.pi * 1.15)
        rx = 0.0135 + 0.0045 * math.exp(-((t / 0.12) ** 2)) + 0.0025 * (t ** 2)
        ry = 0.0205 + 0.0105 * math.exp(-((t / 0.11) ** 2)) + 0.0055 * (t ** 1.5)
        ring = []
        for i in range(n_seg):
            a = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(a), math.sin(a)
            # Subtle egg-oval cross-section (slightly fuller toward blade edge -Y)
            squeeze = 1.0 - 0.08 * sa
            ring.append(Vector((ca * rx * squeeze, cy + sa * ry, z)))
        return ring, cy

    for z in z_samples:
        r, cy = haft_profile(z)
        if z <= 0.115:
            # Rubber grip sleeve sits +1.4mm outside hickory haft to prevent any coplanar z-fighting!
            ctr = Vector((0.0, cy, z))
            grip_rings.append([ctr + (p - ctr) * 1.08 for p in r])
        if z >= 0.040:
            wood_rings.append(r)

    parts.append(make_lofted_profile("Axe_RubberGrip", grip_rings, closed_ends=True, mat="Zone_GripRubber", end_bevel=0.002))
    parts.append(make_lofted_profile("Axe_HickoryHaft", wood_rings, closed_ends=True, mat="Zone_HickoryWood", end_bevel=0.002))

    # Tactile grip wrap ridges along lower handle (z=-0.085..+0.085)
    for idx in range(7):
        zr = -0.075 + idx * 0.025
        _, cy = haft_profile(zr)
        ring_a = []
        ring_b = []
        for i in range(n_seg):
            a = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(a), math.sin(a)
            ring_a.append(Vector((ca * 0.0160, cy + sa * 0.0235, zr - 0.0055)))
            ring_b.append(Vector((ca * 0.0160, cy + sa * 0.0235, zr + 0.0055)))
        parts.append(make_lofted_profile(f"Axe_GripBand_{idx}", [ring_a, ring_b], closed_ends=True, mat="Zone_TacticalPolymer"))

    # Upper rubber overstrike guard collar right below axe head (z=0.51..0.58)
    collar_rings = []
    for zc, expand in ((0.505, 1.12), (0.535, 1.18), (0.568, 1.18), (0.582, 1.10)):
        r_base, _ = haft_profile(zc)
        ctr = sum(r_base, Vector()) / len(r_base)
        collar_rings.append([ctr + (p - ctr) * expand for p in r_base])
    parts.append(make_lofted_profile("Axe_OverstrikeGuard", collar_rings, closed_ends=True, mat="Zone_DarkSteel", end_bevel=0.0012))

    # 2. Forged Firefighter Axe Head (mounted around z=0.58..0.675, blade pointing -Y = Unity +Z!)
    # Central eye / lug socket (weathered red enamel)
    eye_rings = []
    for ze, sx, sy in ((0.578, 0.021, 0.036), (0.598, 0.023, 0.040), (0.650, 0.023, 0.040), (0.670, 0.020, 0.035)):
        ring = []
        for i in range(16):
            a = 2.0 * math.pi * i / 16
            ring.append(Vector((math.cos(a) * sx, -0.003 + math.sin(a) * sy, ze)))
        eye_rings.append(ring)
    parts.append(make_lofted_profile("Axe_HeadEye", eye_rings, closed_ends=True, mat="Zone_FireAxeRed", end_bevel=0.002))

    # Steel haft wedge peeking out top of eye
    parts.append(make_hs_box("Axe_TopWedge", (0.012, 0.036, 0.008), (0.0, -0.003, 0.672), bevel=0.0015, segments=1, mat="Zone_GunmetalSteel"))

    # Red painted blade cheek body (flaring forward along -Y from y=-0.032 to y=-0.125)
    cheek_stations = [
        (-0.028, 0.019, 0.036, 0.624),
        (-0.055, 0.016, 0.044, 0.624),
        (-0.090, 0.012, 0.055, 0.625),
        (-0.122, 0.0085, 0.064, 0.626),
    ]
    cheek_rings = []
    for y_pos, hx, hz, zc in cheek_stations:
        # 12-point smooth convex cheek cross-section in X-Z plane
        pts = [
            Vector((0.0, y_pos, zc + hz)),
            Vector((hx * 0.62, y_pos, zc + hz * 0.86)),
            Vector((hx, y_pos, zc + hz * 0.42)),
            Vector((hx, y_pos, zc - hz * 0.42)),
            Vector((hx * 0.62, y_pos, zc - hz * 0.86)),
            Vector((0.0, y_pos, zc - hz)),
            Vector((-hx * 0.62, y_pos, zc - hz * 0.86)),
            Vector((-hx, y_pos, zc - hz * 0.42)),
            Vector((-hx, y_pos, zc + hz * 0.42)),
            Vector((-hx * 0.62, y_pos, zc + hz * 0.86)),
        ]
        cheek_rings.append(pts)
    parts.append(make_lofted_profile("Axe_HeadCheeks", cheek_rings, closed_ends=True, mat="Zone_FireAxeRed", end_bevel=0.0015))

    # Honed curved cutting edge (bright forged steel bevel from y=-0.120 to curved bit y=-0.168)
    bit_stations = [
        (-0.120, 0.0086, 0.064, 0.626, 0.0),
        (-0.144, 0.0046, 0.069, 0.626, 0.008),
        (-0.164, 0.0011, 0.072, 0.626, 0.014),
    ]
    bit_rings = []
    for y_base, hx, hz, zc, curve_y in bit_stations:
        pts = []
        # 10 points matching cheek topology with curved edge sweep (center projects further forward -Y)
        angles_z = [1.0, 0.84, 0.42, -0.42, -0.84, -1.0, -0.84, -0.42, 0.42, 0.84]
        scales_x = [0.0, 0.65, 1.0, 1.0, 0.65, 0.0, -0.65, -1.0, -1.0, -0.65]
        for az, sx in zip(angles_z, scales_x):
            # Parabolic edge curvature: belly at az=0 projects forward
            y_c = y_base - curve_y * (1.0 - az * az)
            pts.append(Vector((sx * hx, y_c, zc + az * hz)))
        bit_rings.append(pts)
    parts.append(make_lofted_profile("Axe_HonedCuttingBit", bit_rings, closed_ends=True, mat="Zone_HonedSteel"))

    # Rear breaching spike / pick (curved slightly downward along +Y from eye back y=+0.028 to y=+0.145)
    pick_stations = [
        (0.028, 0.015, 0.019, 0.630),
        (0.060, 0.012, 0.015, 0.628),
        (0.095, 0.0085, 0.0105, 0.622),
        (0.125, 0.0052, 0.0062, 0.614),
        (0.146, 0.0018, 0.0022, 0.606),
    ]
    pick_rings = []
    for y_pos, hx, hz, zc in pick_stations:
        # Chamfered diamond/octagon breaching pick profile
        pts = [
            Vector((0.0, y_pos, zc + hz)),
            Vector((hx * 0.72, y_pos, zc + hz * 0.68)),
            Vector((hx, y_pos, zc)),
            Vector((hx * 0.72, y_pos, zc - hz * 0.68)),
            Vector((0.0, y_pos, zc - hz)),
            Vector((-hx * 0.72, y_pos, zc - hz * 0.68)),
            Vector((-hx, y_pos, zc)),
            Vector((-hx * 0.72, y_pos, zc + hz * 0.68)),
        ]
        pick_rings.append(pts)
    parts.append(make_lofted_profile("Axe_RearBreachingPick", pick_rings, closed_ends=True, mat="Zone_GunmetalSteel"))

    axe_obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")

    # Normalize exact length along Z to targetLengthMeters (0.86m) while keeping grip near origin
    mn, mx = compute_world_bounds(axe_obj)
    cur_len = max(1e-4, mx.z - mn.z)
    target_len = float(weapon_entry.get("targetLengthMeters", 0.86))
    sf = target_len / cur_len
    for v in axe_obj.data.vertices:
        v.co *= sf
    axe_obj.data.update()

    smart_unwrap_uv(axe_obj, angle_deg=56.0, margin=0.014)

    # Exact hand grip anchors (Grip_R at lower grip origin, Grip_L upper mid-haft)
    anchors = {
        "Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0)),
        "Anchor_Grip_L": ((0.0, -0.008 * sf, 0.30 * sf), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(axe_obj, anchors)
    print(f"[WEAPON V2 CORE] Built {axe_obj.name} (Hard-Surface): {count_tris(axe_obj)} tris, len={target_len:.2f}m")
    return axe_obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_mod_suppressor(att_entry):
    """
    Blender 5.0 Hard-Surface Tactical Suppressor (WP_Mod_Suppressor):
      - Origin (0,0,0) = rear QD muzzle thread mount, extends forward along -Y (Unity +Z)
      - CNC QD locking collar, knurled heat-dissipation rings, welded baffle body,
        stepped front endcap with chamfered bore, Anchor_Muzzle at forward tip.
    """
    clear_scene()
    parts = []
    rx = math.pi * 0.5  # align cylinder Z axis to Blender Y axis

    # QD mounting collar & locking ratchet teeth
    parts.append(make_hs_cylinder("Sup_QDCollar", 0.0145, 0.0165, 0.018, 16, (0, -0.009, 0), (rx, 0, 0), bevel=0.001, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("Sup_QDRing", 0.0182, 0.0182, 0.010, 16, (0, -0.022, 0), (rx, 0, 0), bevel=0.001, mat="Zone_DarkSteel"))
    for i in range(6):
        ang = 2.0 * math.pi * i / 6
        parts.append(make_hs_box(
            f"Sup_QDTooth_{i}",
            (0.0032, 0.009, 0.0032),
            (math.cos(ang) * 0.0178, -0.022, math.sin(ang) * 0.0178),
            (0.0, ang, 0.0),
            bevel=0.0005, segments=1, mat="Zone_GunmetalSteel",
        ))

    # Main suppressor tube with welded baffle seam rings
    parts.append(make_hs_cylinder("Sup_MainTube", 0.0185, 0.0185, 0.132, 18, (0, -0.092, 0), (rx, 0, 0), bevel=0.0012, mat="Zone_DarkSteel"))
    for idx, y_ring in enumerate((-0.044, -0.088, -0.136)):
        parts.append(make_hs_cylinder(f"Sup_WeldRing_{idx}", 0.0193, 0.0193, 0.0055, 18, (0, y_ring, 0), (rx, 0, 0), bevel=0.0008, mat="Zone_GunmetalSteel"))

    # Longitudinal heat-dissipation flutes along mid-section
    for i in range(6):
        ang = 2.0 * math.pi * i / 6
        parts.append(make_hs_box(
            f"Sup_Flute_{i}",
            (0.0030, 0.076, 0.0022),
            (math.cos(ang) * 0.0184, -0.090, math.sin(ang) * 0.0184),
            (0.0, ang, 0.0),
            bevel=0.0005, segments=1, mat="Zone_TacticalPolymer",
        ))

    # Tapered front flash-hider endcap + chamfered dark bore recess (matte dark steel so night flashlight never blows it out)
    parts.append(make_hs_cylinder("Sup_Endcap", 0.0142, 0.0185, 0.014, 18, (0, -0.163, 0), (rx, 0, 0), bevel=0.0012, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("Sup_Bore", 0.0068, 0.0068, 0.008, 12, (0, -0.168, 0), (rx, 0, 0), bevel=0.0, mat="Zone_BoreDark"))

    obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=58.0, margin=0.018)

    anchors = {
        "Anchor_Muzzle": ((0.0, -0.172, 0.0), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(obj, anchors)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris")
    return obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_mod_red_dot(att_entry):
    """
    Blender 5.0 Hard-Surface Reflex Red-Dot Sight (WP_Mod_RedDot):
      - Origin (0,0,0) = bottom center of Picatinny clamp base, -Y forward (+Z Unity), +Z up
      - Rugged Aimpoint Micro / Holosun-style housing with genuine Picatinny clamp,
        open tubular/beveled sight frame, windage & elevation turrets, battery cap.
      - Separate child meshes (NOT baked into opaque housing!):
          * RedDot_Glass       -> Mat_WP_ReflexGlass (ZSE/ReflexGlass transparent Fresnel)
          * RedDot_ReticleQuad -> Mat_WP_ReflexReticle (ZSE/ReflexReticle additive SDF)
      - Anchor_Reticle centered at exact optical reticle center (0, 0, 0.032).
    """
    clear_scene()
    parts = []
    reticle_z = 0.033

    # 1. Genuine Picatinny rail mount + slim skeletonized riser
    parts.extend(make_picatinny_clamp("Optic", length_y=0.048, z_base=0.0, width_x=0.025))
    parts.append(make_hs_box("Optic_RiserDeck", (0.024, 0.044, 0.0065), (0.0, 0.0, 0.0125), bevel=0.0012, segments=2, mat="Zone_AnodizedAlu"))

    # 2. Hollow octagonal/chamfered reflex tube body (CLEAR open sightline along Y!)
    # Build an open-ended thick-walled beveled octagonal ring extruded along Y from y=+0.024 (rear) to y=-0.028 (front)
    bm = bmesh.new()
    n_seg = 16
    r_in = 0.0122
    r_out = 0.0156
    y_rear = 0.024
    y_front = -0.028

    def ring_verts(y_val, radius):
        vs = []
        for i in range(n_seg):
            a = 2.0 * math.pi * i / n_seg + (math.pi / n_seg)
            # Slightly squircle/tactical profile (flat bottom & subtle top shoulders)
            cx = math.cos(a) * radius * 1.06
            cz = math.sin(a) * radius * 0.98
            vs.append(bm.verts.new((cx, y_val, reticle_z + cz)))
        return vs

    in_r = ring_verts(y_rear, r_in)
    out_r = ring_verts(y_rear, r_out)
    in_f = ring_verts(y_front, r_in)
    out_f = ring_verts(y_front, r_out)

    for i in range(n_seg):
        j = (i + 1) % n_seg
        # Outer wall
        bm.faces.new((out_r[i], out_f[i], out_f[j], out_r[j]))
        # Inner bore wall
        bm.faces.new((in_r[j], in_f[j], in_f[i], in_r[i]))
        # Rear rim
        bm.faces.new((out_r[i], out_r[j], in_r[j], in_r[i]))
        # Front rim
        bm.faces.new((out_f[j], out_f[i], in_f[i], in_f[j]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    rim_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(45.0)]
    if rim_edges:
        bmesh.ops.bevel(bm, geom=rim_edges, offset=0.0010, segments=2, profile=0.5, affect="EDGES", clamp_overlap=True)
    tube_mesh = bpy.data.meshes.new("Optic_Tube_Mesh")
    bm.to_mesh(tube_mesh)
    bm.free()
    tube_obj = bpy.data.objects.new("Optic_Tube", tube_mesh)
    bpy.context.collection.objects.link(tube_obj)
    set_smooth_weighted(tube_obj, 35.0)
    assign_material(tube_obj, "Zone_AnodizedAlu")
    parts.append(tube_obj)

    # 3. Structural saddle cradle connecting tube bottom to riser deck
    parts.append(make_hs_box("Optic_Saddle", (0.022, 0.044, 0.0075), (0.0, -0.002, 0.0178), bevel=0.0012, segments=2, mat="Zone_DarkSteel"))

    # 4. Elevation turret (top), Windage turret (right = -X Blender -> +X Unity), Battery/Brightness dial (left-top)
    parts.append(make_hs_cylinder("Optic_ElevTurret", 0.0046, 0.0046, 0.0065, 14, (0.0, -0.004, reticle_z + 0.0175), (0, 0, 0), bevel=0.0007, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("Optic_WindTurret", 0.0044, 0.0044, 0.0065, 14, (-0.0185, -0.004, reticle_z), (0, math.pi * 0.5, 0), bevel=0.0007, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("Optic_BatteryCap", 0.0072, 0.0072, 0.0080, 16, (-0.0145, -0.006, reticle_z + 0.0115), (0, math.radians(52.0), 0), bevel=0.0009, mat="Zone_DarkSteel"))
    # Subtle brightness +/- rubber buttons on left flank (+X Blender)
    parts.append(make_hs_box("Optic_BtnPod", (0.0042, 0.016, 0.0075), (0.0168, 0.002, reticle_z + 0.002), bevel=0.0008, segments=1, mat="Zone_GripRubber"))

    housing_obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(housing_obj, angle_deg=56.0, margin=0.018)

    # 5. Separate transparent Reflex Glass disc inside front aperture (y = -0.020)
    bm_gl = bmesh.new()
    gl_verts = []
    for i in range(20):
        a = 2.0 * math.pi * i / 20
        gl_verts.append(bm_gl.verts.new((math.cos(a) * 0.0124, -0.020, reticle_z + math.sin(a) * 0.0118)))
    gl_center = bm_gl.verts.new((0.0, -0.0208, reticle_z))
    for i in range(20):
        j = (i + 1) % 20
        bm_gl.faces.new((gl_center, gl_verts[i], gl_verts[j]))
    bmesh.ops.recalc_face_normals(bm_gl, faces=bm_gl.faces)
    uv_gl = bm_gl.loops.layers.uv.new("UVMap")
    for f in bm_gl.faces:
        for lp in f.loops:
            lp[uv_gl].uv = (lp.vert.co.x / 0.025 + 0.5, (lp.vert.co.z - reticle_z) / 0.025 + 0.5)
    gl_mesh = bpy.data.meshes.new("RedDot_Glass_Mesh")
    bm_gl.to_mesh(gl_mesh)
    bm_gl.free()
    glass_obj = bpy.data.objects.new("RedDot_Glass", gl_mesh)
    bpy.context.collection.objects.link(glass_obj)
    glass_obj.parent = housing_obj
    for p in glass_obj.data.polygons:
        p.use_smooth = True
    assign_material(glass_obj, get_or_create_special_material("Mat_WP_ReflexGlass", (0.28, 0.62, 0.68, 0.14), alpha=0.14))

    # 6. Separate SDF Reticle Quad centered EXACTLY at Anchor_Reticle (0, -0.014, reticle_z)
    bm_rq = bmesh.new()
    hw = 0.0112
    v0 = bm_rq.verts.new((-hw, -0.014, reticle_z - hw))
    v1 = bm_rq.verts.new((hw, -0.014, reticle_z - hw))
    v2 = bm_rq.verts.new((hw, -0.014, reticle_z + hw))
    v3 = bm_rq.verts.new((-hw, -0.014, reticle_z + hw))
    face_rq = bm_rq.faces.new((v0, v1, v2, v3))
    uv_rq = bm_rq.loops.layers.uv.new("UVMap")
    uv_coords = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
    for lp, uv_c in zip(face_rq.loops, uv_coords):
        lp[uv_rq].uv = uv_c
    rq_mesh = bpy.data.meshes.new("RedDot_ReticleQuad_Mesh")
    bm_rq.to_mesh(rq_mesh)
    bm_rq.free()
    reticle_obj = bpy.data.objects.new("RedDot_ReticleQuad", rq_mesh)
    bpy.context.collection.objects.link(reticle_obj)
    reticle_obj.parent = housing_obj
    assign_material(
        reticle_obj,
        get_or_create_special_material(
            "Mat_WP_ReflexReticle",
            (0.95, 0.14, 0.10, 1.0),
            alpha=0.0,
            emission=(1.0, 0.18, 0.12, 1.0),
            emission_strength=4.5,
        ),
    )
    # Give Blender preview a crisp center dot alpha mask on Mat_WP_ReflexReticle (Unity uses ZSE/ReflexReticle SDF!)
    rmat = reticle_obj.data.materials[0]
    rnt = rmat.node_tree
    rbsdf = rnt.nodes.get("Principled BSDF")
    if rbsdf:
        rtc = rnt.nodes.new("ShaderNodeTexCoord")
        rmap = rnt.nodes.new("ShaderNodeMapping")
        rmap.inputs["Location"].default_value = (-0.5, -0.5, 0.0)
        rnt.links.new(rtc.outputs["UV"], rmap.inputs["Vector"])
        rlen = rnt.nodes.new("ShaderNodeVectorMath")
        rlen.operation = "LENGTH"
        rnt.links.new(rmap.outputs["Vector"], rlen.inputs[0])
        rlt = rnt.nodes.new("ShaderNodeMath")
        rlt.operation = "LESS_THAN"
        rlt.inputs[1].default_value = 0.065
        rnt.links.new(rlen.outputs["Value"], rlt.inputs[0])
        rnt.links.new(rlt.outputs["Value"], rbsdf.inputs["Alpha"])

    anchors = {
        "Anchor_Reticle": ((0.0, -0.014, reticle_z), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(housing_obj, anchors)
    total_t = count_tris([housing_obj, glass_obj, reticle_obj])
    print(f"[WEAPON V2 CORE] Built {housing_obj.name}: {total_t} tris (housing + Glass + ReticleQuad + Anchor_Reticle)")
    return housing_obj, anchor_objs, [glass_obj, reticle_obj], {"preserve_existing_uv": False}


def build_mod_ext_mag(att_entry):
    """
    Blender 5.0 Hard-Surface Extended Tactical Magazine (WP_Mod_ExtMag):
      - Origin (0,0,0) = magwell interface, extends down (-Z) with authentic forward curve (-Y)
      - Longitudinal PMAG-style reinforcement ribs, witness-window slots, rubberized floorplate,
        takedown detent button, subtle tactical red identifier band.
    """
    clear_scene()
    parts = []

    # Curved magazine body lofted along 9 stations downward (-Z) curving gently forward (-Y)
    mag_rings = []
    n_stations = 9
    for i in range(n_stations):
        t = i / float(n_stations - 1)
        z = -0.002 - t * 0.108
        cy = -0.018 * (t ** 1.75)
        hx = 0.0124
        hy = 0.0255
        cham = 0.0032
        ring = [
            Vector((hx - cham, cy - hy, z)),
            Vector((hx, cy - hy + cham, z)),
            Vector((hx, cy + hy - cham, z)),
            Vector((hx - cham, cy + hy, z)),
            Vector((-hx + cham, cy + hy, z)),
            Vector((-hx, cy + hy - cham, z)),
            Vector((-hx, cy - hy + cham, z)),
            Vector((-hx + cham, cy - hy, z)),
        ]
        mag_rings.append(ring)
    parts.append(make_lofted_profile("ExtMag_Body", mag_rings, closed_ends=True, mat="Zone_TacticalPolymer", end_bevel=0.0012))

    # Upper steel feed-collar seating flush into magwell
    parts.append(make_hs_box("ExtMag_Collar", (0.027, 0.054, 0.014), (0.0, 0.0, -0.007), bevel=0.0016, segments=2, mat="Zone_GunmetalSteel"))

    # Waffle / PMAG horizontal grip ribs wrapping both sides
    for idx in range(4):
        t = 0.22 + idx * 0.18
        z = -0.002 - t * 0.108
        cy = -0.018 * (t ** 1.75)
        pitch = -0.20 * t
        parts.append(make_hs_box(f"ExtMag_Rib_{idx}", (0.0272, 0.048, 0.0055), (0.0, cy, z), (pitch, 0.0, 0.0), bevel=0.0010, segments=1, mat="Zone_GripRubber"))

    # Witness window side frame recesses (both sides)
    for sx in (-0.0126, 0.0126):
        parts.append(make_hs_box(f"ExtMag_Window_{sx:.3f}", (0.0022, 0.012, 0.036), (sx, -0.006, -0.058), (-0.12, 0.0, 0.0), bevel=0.0006, segments=1, mat="Zone_Brass"))

    # Heavy tactical extended basepad + red identification stripe + takedown stud
    parts.append(make_hs_box("ExtMag_Basepad", (0.030, 0.060, 0.018), (0.0, -0.020, -0.114), (-0.22, 0.0, 0.0), bevel=0.0025, segments=2, mat="Zone_GripRubber"))
    parts.append(make_hs_box("ExtMag_RedBand", (0.0308, 0.056, 0.0045), (0.0, -0.018, -0.103), (-0.20, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_AccentRed"))
    parts.append(make_hs_cylinder("ExtMag_Detent", 0.0038, 0.0038, 0.004, 12, (0.0, -0.024, -0.124), (-0.22, 0.0, 0.0), bevel=0.0006, mat="Zone_GunmetalSteel"))

    obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.018)

    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris")
    return obj, [], [], {"preserve_existing_uv": False}


def build_mod_tac_light(att_entry):
    """
    Blender 5.0 Hard-Surface Tactical Weapon Light (WP_Mod_TacLight):
      - Origin (0,0,0) = top Picatinny rail clamp, hangs cleanly below (-Z), beam faces -Y (+Z Unity)
      - SureFire/Streamlight-style rail clamp, knurled aluminum tube, cooling fins,
        crenellated strike bezel, recessed reflector lens (0 Unity Lights!).
    """
    clear_scene()
    parts = []
    rx = math.pi * 0.5
    cz = -0.021

    # Inverted Picatinny clamp hugging bottom rail at Z=0
    parts.extend(make_picatinny_clamp("TacLight", length_y=0.038, z_base=-0.010, width_x=0.024))
    parts.append(make_hs_box("TacLight_Neck", (0.018, 0.036, 0.009), (0.0, 0.0, -0.011), bevel=0.0012, segments=1, mat="Zone_AnodizedAlu"))

    # Main knurled aluminum flashlight tube
    parts.append(make_hs_cylinder("TacLight_Body", 0.0120, 0.0120, 0.068, 16, (0.0, -0.006, cz), (rx, 0, 0), bevel=0.0010, mat="Zone_AnodizedAlu"))
    # Knurled grip sleeve rings
    for idx in range(3):
        parts.append(make_hs_cylinder(f"TacLight_Knurl_{idx}", 0.0128, 0.0128, 0.0045, 16, (0.0, 0.008 - idx * 0.012, cz), (rx, 0, 0), bevel=0.0006, mat="Zone_DarkSteel"))

    # Rear tailcap switch + pressure shroud
    parts.append(make_hs_cylinder("TacLight_Tailcap", 0.0118, 0.0108, 0.014, 14, (0.0, 0.034, cz), (rx, 0, 0), bevel=0.0010, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("TacLight_Button", 0.0068, 0.0068, 0.005, 12, (0.0, 0.042, cz), (rx, 0, 0), bevel=0.0008, mat="Zone_GripRubber"))

    # Flared head housing + heat-sink cooling fins
    parts.append(make_hs_cylinder("TacLight_HeadFlare", 0.0154, 0.0126, 0.016, 16, (0.0, -0.046, cz), (rx, 0, 0), bevel=0.0010, mat="Zone_AnodizedAlu"))
    for idx in range(2):
        parts.append(make_hs_cylinder(f"TacLight_Fin_{idx}", 0.0162, 0.0162, 0.0032, 16, (0.0, -0.043 - idx * 0.008, cz), (rx, 0, 0), bevel=0.0005, mat="Zone_GunmetalSteel"))

    # Front bezel collar + 4 tactical strike crenellations
    parts.append(make_hs_cylinder("TacLight_Bezel", 0.0156, 0.0156, 0.014, 16, (0.0, -0.060, cz), (rx, 0, 0), bevel=0.0010, mat="Zone_GunmetalSteel"))
    for i in range(4):
        ang = 2.0 * math.pi * i / 4 + math.pi * 0.25
        parts.append(make_hs_box(
            f"TacLight_Cren_{i}",
            (0.0046, 0.0050, 0.0032),
            (math.cos(ang) * 0.0142, -0.068, cz + math.sin(ang) * 0.0142),
            (0.0, ang, 0.0),
            bevel=0.0005, segments=1, mat="Zone_GunmetalSteel",
        ))

    # Recessed reflector glass lens (emissive warm tint, ZERO Unity Lights!)
    parts.append(make_hs_cylinder("TacLight_Lens", 0.0124, 0.0124, 0.003, 14, (0.0, -0.064, cz), (rx, 0, 0), bevel=0.0, mat="Zone_LampLens"))

    obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.018)

    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris")
    return obj, [], [], {"preserve_existing_uv": False}


# ---------------------------------------------------------------------------
# Dispatcher for build_weapons_v2.py
# ---------------------------------------------------------------------------

def build_weapon_asset(weapon_entry, repo_root=REPO_ROOT):
    wid = weapon_entry["weaponId"]
    if wid == "gun_carbine_556":
        return build_cc0_carbine_556(weapon_entry, repo_root)
    if wid == "melee_fire_axe":
        return build_fire_axe(weapon_entry)
    raise NotImplementedError(f"Weapon v2 builder for '{wid}' is scheduled for Phase 2.")


def build_attachment_asset(att_entry):
    iid = att_entry["itemId"]
    if iid == "mod_suppressor":
        return build_mod_suppressor(att_entry)
    if iid == "mod_red_dot":
        return build_mod_red_dot(att_entry)
    if iid == "mod_extended_mag":
        return build_mod_ext_mag(att_entry)
    if iid == "mod_tactical_light":
        return build_mod_tac_light(att_entry)
    raise NotImplementedError(f"Unknown attachment '{iid}'.")
