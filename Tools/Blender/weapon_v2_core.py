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


MAG_STD_VGROUP = "_IsMagStandard"


def tag_standard_mag(objs):
    """Marks all vertices of removable standard magazine sub-meshes with a temporary
    vertex group so Cycles bakes them in-place (clean AO/single atlas) and
    separate_standard_mag_child() splits them out as child 'Mag_Standard' afterwards."""
    if not isinstance(objs, (list, tuple)):
        objs = [objs]
    for o in objs:
        if o is None or o.type != "MESH" or o.data is None:
            continue
        vg = o.vertex_groups.get(MAG_STD_VGROUP) or o.vertex_groups.new(name=MAG_STD_VGROUP)
        all_idx = [v.index for v in o.data.vertices]
        if all_idx:
            vg.add(all_idx, 1.0, "REPLACE")


def separate_standard_mag_child(weapon_obj, child_name="Mag_Standard"):
    """Splits polygons tagged with MAG_STD_VGROUP into a child mesh object sharing
    the exact same UVMap and baked Mat_<FbxName> material (0 extra VRAM/textures!)."""
    vg = weapon_obj.vertex_groups.get(MAG_STD_VGROUP)
    if vg is None:
        return None
    vg_idx = vg.index

    bm = bmesh.new()
    bm.from_mesh(weapon_obj.data)
    dvert_layer = bm.verts.layers.deform.active
    if dvert_layer is None:
        bm.free()
        weapon_obj.vertex_groups.remove(vg)
        return None

    mag_faces = []
    for f in bm.faces:
        hits = sum(1 for v in f.verts if v[dvert_layer].get(vg_idx, 0.0) > 0.5)
        if hits >= max(1, len(f.verts) - 1) and hits == len(f.verts):
            mag_faces.append(f)

    if not mag_faces:
        bm.free()
        weapon_obj.vertex_groups.remove(vg)
        return None

    # Create child mesh by keeping only mag faces in a duplicate mesh
    bm_mag = bm.copy()
    bm_mag.faces.ensure_lookup_table()
    dvert_m = bm_mag.verts.layers.deform.active
    non_mag_faces = []
    for f in bm_mag.faces:
        hits = sum(1 for v in f.verts if v[dvert_m].get(vg_idx, 0.0) > 0.5)
        if hits < len(f.verts):
            non_mag_faces.append(f)
    if non_mag_faces:
        bmesh.ops.delete(bm_mag, geom=non_mag_faces, context="FACES")
    orph_m = [v for v in bm_mag.verts if len(v.link_faces) == 0]
    if orph_m:
        bmesh.ops.delete(bm_mag, geom=orph_m, context="VERTS")

    bmesh.ops.delete(bm, geom=mag_faces, context="FACES")
    orph_w = [v for v in bm.verts if len(v.link_faces) == 0]
    if orph_w:
        bmesh.ops.delete(bm, geom=orph_w, context="VERTS")

    bm.to_mesh(weapon_obj.data)
    bm.free()
    weapon_obj.data.update()

    mag_mesh = bpy.data.meshes.new(child_name + "_Mesh")
    bm_mag.to_mesh(mag_mesh)
    bm_mag.free()
    for m in weapon_obj.data.materials:
        mag_mesh.materials.append(m)

    mag_obj = bpy.data.objects.new(child_name, mag_mesh)
    bpy.context.collection.objects.link(mag_obj)
    mag_obj.parent = weapon_obj
    mag_obj.location = Vector((0.0, 0.0, 0.0))
    mag_obj.rotation_euler = Euler((0.0, 0.0, 0.0), "XYZ")
    mag_obj.scale = Vector((1.0, 1.0, 1.0))

    # Strip temporary vertex group from both objects
    weapon_obj.vertex_groups.remove(vg)
    mg_vg = mag_obj.vertex_groups.get(MAG_STD_VGROUP)
    if mg_vg is not None:
        mag_obj.vertex_groups.remove(mg_vg)

    print(f"[WEAPON V2 CORE] Separated {child_name} from {weapon_obj.name}: {count_tris(mag_obj)} tris (shared baked UV/mat)")
    return mag_obj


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
    "Zone_TritiumGreen": {
        "color": (0.12, 0.85, 0.24, 1.0),
        "color_var": (0.22, 0.96, 0.34, 1.0),
        "metallic": 0.0,
        "roughness": 0.18,
        "noise_scale": 40.0,
        "bump_strength": 0.0,
        "emission": (0.18, 1.0, 0.30, 1.0),
        "emission_strength": 2.4,
    },
    "Zone_AwpOlive": {
        "color": (0.030, 0.046, 0.018, 1.0),
        "color_var": (0.056, 0.080, 0.032, 1.0),
        "metallic": 0.02,
        "roughness": 0.64,
        "noise_scale": 140.0,
        "bump_strength": 0.12,
    },
    "Zone_WalnutWood": {
        "color": (0.072, 0.022, 0.007, 1.0),
        "color_var": (0.155, 0.052, 0.016, 1.0),
        "metallic": 0.0,
        "roughness": 0.54,
        "noise_scale": 16.0,
        "wood_stretch": (1.0, 12.0, 1.0),
        "bump_strength": 0.14,
    },
    "Zone_ForgedBladeDark": {
        "color": (0.014, 0.014, 0.015, 1.0),
        "color_var": (0.034, 0.031, 0.028, 1.0),
        "metallic": 0.54,
        "roughness": 0.62,
        "noise_scale": 110.0,
        "bump_strength": 0.14,
    },
    "Zone_FiberOpticRed": {
        "color": (0.68, 0.05, 0.03, 1.0),
        "color_var": (0.92, 0.12, 0.06, 1.0),
        "metallic": 0.0,
        "roughness": 0.16,
        "noise_scale": 60.0,
        "bump_strength": 0.0,
        "emission": (0.95, 0.14, 0.06, 1.0),
        "emission_strength": 1.8,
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


def _apply_atlas_uv_transform(obj, tf, pad=0.004):
    """Remaps primary UVMap affinely into Viktor v3's consolidated outfit atlas slot."""
    import numpy as np

    mesh = obj.data
    if not mesh.uv_layers:
        return
    uv_layer = mesh.uv_layers[0]
    uv_layer.name = "UVMap"
    n_loops = len(uv_layer.data)
    if n_loops == 0:
        return
    raw = np.empty(n_loops * 2, dtype=np.float32)
    uv_layer.data.foreach_get("uv", raw)
    uvs = raw.reshape((n_loops, 2))
    rect = tf["rect"]
    ru0, rv0, ru1, rv1 = float(rect[0]) + pad, float(rect[1]) + pad, float(rect[2]) - pad, float(rect[3]) - pad
    su, sv = float(tf["scale"][0]), float(tf["scale"][1])
    ou, ov = float(tf["offset"][0]), float(tf["offset"][1])
    out_uvs = np.empty_like(uvs)
    out_uvs[:, 0] = np.clip(uvs[:, 0] * su + ou, ru0, ru1)
    out_uvs[:, 1] = np.clip(uvs[:, 1] * sv + ov, rv0, rv1)
    uv_layer.data.foreach_set("uv", out_uvs.ravel())


def _create_v3_outfit_material(char_tex_dir, outfit_prefix="T_Char_V3_Viktor_Outfit"):
    """Creates Mat_Char_V3_Viktor_Outfit matching Char_Survivor_Hub.fbx 1:1 (0 MB extra VRAM!)."""
    name = "Mat_Char_V3_Viktor_Outfit"
    old = bpy.data.materials.get(name)
    if old is not None:
        bpy.data.materials.remove(old)
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    alb_p = os.path.join(char_tex_dir, f"{outfit_prefix}_Albedo.png")
    norm_p = os.path.join(char_tex_dir, f"{outfit_prefix}_Normal.png")
    mask_p = os.path.join(char_tex_dir, f"{outfit_prefix}_MaskMap.png")

    alb_node = None
    if os.path.isfile(alb_p):
        t_alb = nt.nodes.new("ShaderNodeTexImage")
        t_alb.image = bpy.data.images.load(os.path.abspath(alb_p), check_existing=True)
        nt.links.new(tc.outputs["UV"], t_alb.inputs["Vector"])
        alb_node = t_alb.outputs["Color"]
    if os.path.isfile(mask_p):
        t_m = nt.nodes.new("ShaderNodeTexImage")
        t_m.image = bpy.data.images.load(os.path.abspath(mask_p), check_existing=True)
        t_m.image.colorspace_settings.name = "Non-Color"
        nt.links.new(tc.outputs["UV"], t_m.inputs["Vector"])
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t_m.outputs["Color"], sep.inputs["Color"])
        if alb_node is not None:
            ao_mul = nt.nodes.new("ShaderNodeMix")
            ao_mul.data_type = "RGBA"
            ao_mul.blend_type = "MULTIPLY"
            ao_mul.inputs["Factor"].default_value = 0.48
            nt.links.new(alb_node, ao_mul.inputs["A"])
            nt.links.new(sep.outputs["Green"], ao_mul.inputs["B"])
            nt.links.new(ao_mul.outputs["Result"], bsdf.inputs["Base Color"])
        nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])
        inv_r = nt.nodes.new("ShaderNodeMath")
        inv_r.operation = "SUBTRACT"
        inv_r.inputs[0].default_value = 1.0
        nt.links.new(t_m.outputs["Alpha"], inv_r.inputs[1])
        nt.links.new(inv_r.outputs["Value"], bsdf.inputs["Roughness"])
    else:
        if alb_node is not None:
            nt.links.new(alb_node, bsdf.inputs["Base Color"])
        bsdf.inputs["Roughness"].default_value = 0.78
    if os.path.isfile(norm_p):
        t_n = nt.nodes.new("ShaderNodeTexImage")
        t_n.image = bpy.data.images.load(os.path.abspath(norm_p), check_existing=True)
        t_n.image.colorspace_settings.name = "Non-Color"
        nt.links.new(tc.outputs["UV"], t_n.inputs["Vector"])
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = 0.90
        nt.links.new(t_n.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def _tuck_gloves_obj_cuff(rig, gloves_obj, radial_scale=0.62, full_t=1.035, fade_t=1.065):
    """
    Tucks the interior glove cuff radially inward BEFORE joining with sleeves into the
    single-material Mat_Char_V3_Viktor_Outfit mesh (so zero glove corners can poke out
    on sharp wrist bends even after material slot merging!).
    """
    for side in ("Left", "Right"):
        sign_x = 1.0 if side == "Left" else -1.0
        b_fore = rig.data.bones.get(f"mixamorig:{side}ForeArm")
        b_hand = rig.data.bones.get(f"mixamorig:{side}Hand")
        if b_fore is None or b_hand is None:
            continue
        fh = b_fore.head_local
        hh = b_hand.head_local
        axis = hh - fh
        fl = axis.length
        if fl < 1e-4:
            continue
        fd = axis / fl
        cuff_offsets = []
        for v in gloves_obj.data.vertices:
            if (v.co.x * sign_x) <= 0.0:
                continue
            rel = v.co - fh
            t = rel.dot(fd) / fl
            if 0.96 <= t <= fade_t:
                cuff_offsets.append(rel - fd * (t * fl))
        if not cuff_offsets:
            continue
        c_off = sum(cuff_offsets, Vector((0.0, 0.0, 0.0))) / float(len(cuff_offsets))
        for v in gloves_obj.data.vertices:
            if (v.co.x * sign_x) <= 0.0:
                continue
            rel = v.co - fh
            t = rel.dot(fd) / fl
            if t >= fade_t:
                continue
            if t <= full_t:
                blend = 1.0
            else:
                u = (fade_t - t) / max(1e-5, fade_t - full_t)
                blend = u * u * (3.0 - 2.0 * u)
            scale = 1.0 - blend * (1.0 - radial_scale)
            axis_pt = fh + fd * (t * fl) + c_off
            v.co = axis_pt + (v.co - axis_pt) * scale
    gloves_obj.data.update()


def build_fp_viktor_arms(char_tex_dir):
    """
    Extracts the central, rigged Viktor v3 First-Person Arm-Rig directly from
    char_v3_core (MPFB2 male_casualsuit05 sleeves + toigo_gloves_short gloves
    + mixamo_unity arm/hand/finger bone hierarchy).
    Remaps sleeve & glove UVs identically into Viktor v3's consolidated outfit atlas
    -> 1 Material (Mat_Char_V3_Viktor_Outfit), 0.0 MB extra VRAM, 100% 1st/3rd parity!
    Returns (rig_obj, arms_mesh_obj, stats_dict).
    """
    import char_v3_core as v3
    import char_v3_baker as baker
    import char_v3_gearkit as gearkit

    clear_scene()
    spec = v3.get_character_spec("survivor_viktor")
    outfit_prefix = spec["textures"]["outfitPrefix"]

    # 1. Create normalized 1.80m MPFB2 Viktor v3 (exact same macro + 21 faceMorphs!)
    body_ref, rig = v3.create_mpfb_human_v3(
        spec["macro"],
        face_morphs=spec["faceMorphs"],
        target_height=spec["targetHeight"],
    )
    rig.name = "FP_Viktor_Arms_Rig"

    # 2. Fit Viktor's exact MPFB2 CC0 jacket & gloves BEFORE HelperGeometry removal
    suit_obj, _ = v3.load_mpfb_mhclo_v3(body_ref, "clothes", "male_casualsuit05", "Clothes")
    gloves_obj, _ = v3.load_mpfb_mhclo_v3(body_ref, "clothes", "toigo_gloves_short", "Clothes")
    v3.remove_helper_geometry_v3(body_ref)

    jacket_outer, collar_shirt = v3.split_casualsuit05_jacket_only(suit_obj, collar_clearance=0.004, rig=rig)
    bpy.data.objects.remove(collar_shirt, do_unlink=True)

    # Refresh clean weights from body_ref onto jacket_outer BEFORE sleeve isolation
    gearkit.bind_multi_bone_weights(jacket_outer, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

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

    # Tuck hidden glove cuff radially inside sleeve BEFORE joining (since both share 1 material!)
    _tuck_gloves_obj_cuff(rig, gloves_obj)

    # 5. Remap sleeve & glove UVs identically into Viktor v3's consolidated outfit atlas
    uv_cache_path = os.path.join(SCRIPT_DIR, "char_v3_viktor_uv_cache.json")
    uv_transforms = None
    if os.path.isfile(uv_cache_path):
        with open(uv_cache_path, "r", encoding="utf-8") as fh:
            uv_transforms = json.load(fh).get("uvTransforms")

    def _fallback_tf(role):
        rect = baker._DEFAULT_ATLAS_RECTS[role]
        pad = 0.004
        ru0, rv0, ru1, rv1 = rect[0] + pad, rect[1] + pad, rect[2] - pad, rect[3] - pad
        return {"rect": list(rect), "scale": [ru1 - ru0, rv1 - rv0], "offset": [ru0, rv0]}

    tf_jacket = (uv_transforms or {}).get("jacket") or _fallback_tf("jacket")
    tf_gloves = (uv_transforms or {}).get("gloves") or _fallback_tf("gloves")
    _apply_atlas_uv_transform(jacket_outer, tf_jacket)
    _apply_atlas_uv_transform(gloves_obj, tf_gloves)

    # Single shared Viktor v3 outfit material (0 MB extra VRAM in Unity!)
    mat_outfit = _create_v3_outfit_material(char_tex_dir, outfit_prefix=outfit_prefix)
    assign_material(jacket_outer, mat_outfit)
    assign_material(gloves_obj, mat_outfit)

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

    # Join sleeves + gloves into one single-material SkinnedMesh and transfer clean weights from body_ref
    arms_obj = join_mesh_objects([jacket_outer, gloves_obj], "FP_Viktor_Arms_Mesh")
    for p in arms_obj.data.polygons:
        p.use_smooth = True
    gearkit.bind_multi_bone_weights(arms_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.30)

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

    root_eb = rig.data.edit_bones.new("FP_Arms_Root")
    root_eb.head = Vector((0.0, 0.0, -0.05))
    root_eb.tail = Vector((0.0, 0.0, 0.05))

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

    for eb in rig.data.edit_bones:
        if eb.name != "FP_Arms_Root":
            eb.head = eb.head + shift
            eb.tail = eb.tail + shift

    bpy.ops.object.mode_set(mode="OBJECT")

    for v in arms_obj.data.vertices:
        v.co += shift
    arms_obj.data.update()

    kept_bone_names = {b.name for b in rig.data.bones}
    for vg in list(arms_obj.vertex_groups):
        if vg.name not in kept_bone_names:
            arms_obj.vertex_groups.remove(vg)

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

    bpy.data.objects.remove(body_ref, do_unlink=True)

    tris = count_tris(arms_obj)
    stats = {
        "tris": tris,
        "bones": len(rig.data.bones),
        "materials": [m.name for m in arms_obj.data.materials],
    }
    print(f"[WEAPON V2 CORE] Built FP_Viktor_Arms (v3 synced): {tris} tris, {len(rig.data.bones)} bones, mats={stats['materials']}")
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

    # Handguard / bottom quad-rail & right-side rail coordinates (6-slot collision-free layout!)
    under_y = base_mn.y - 0.100
    hg_verts = [v.co for v in (barrel_obj or base_obj).data.vertices if abs(v.co.y - under_y) < 0.045]
    rail_z = min(p.z for p in hg_verts) if hg_verts else (muzzle_z - 0.030)
    hg_right_x = min(p.x for p in hg_verts) if hg_verts else -0.0286
    side_rail_y = base_mn.y - 0.145
    # Measure stock rear face & comb height at 0.071m forward of buttplate (flush with WP_Mod_TacticalStock!)
    s_mn, s_mx = compute_world_bounds(stock_obj) if stock_obj else (all_mn, all_mx)
    stock_anchor_y = s_mx.y - 0.071
    comb_zs = [
        v.co.z for v in (stock_obj or base_obj).data.vertices
        if abs(v.co.y - stock_anchor_y) < 0.030 and abs(v.co.x) < 0.016
    ]
    # Align cheek-riser flush with stock top crest (prevents sinking into crane stock top!)
    stock_anchor_z = max(s_mx.z, max(comb_zs) if comb_zs else s_mx.z)

    # Shift Anchor_Optic forward onto mid-front upper rail so Scope3x rear clears rear flip-up Sight (+0.0254)!
    optic_anchor_y = base_mx.y - 0.1465

    # Right-hand pistol grip palm center (just behind/below trigger)
    grip_r_y = trig_mx.y + 0.032
    grip_r_z = trig_mn.z - 0.038

    # Left-hand support grip center underneath forend handguard
    grip_l_y = under_y
    grip_l_z = rail_z - 0.014

    # All 10 anchors in Blender space (muzzle along -Y -> Unity +Z, +Z -> Unity +Y, +X -> Unity -X!)
    # Anchor_Rail sits rotated on the RIGHT quad-rail (-X Blender = +X Unity) so TacLight/Laser NEVER
    # collide with VerticalGrip/Bipod on Anchor_Underbarrel!
    anchors = {
        "Anchor_Grip_R": ((0.0, grip_r_y, grip_r_z), (0.0, 0.0, 0.0)),
        "Anchor_Grip_L": ((0.005, grip_l_y, grip_l_z), (0.0, 0.0, 0.0)),
        "Anchor_Muzzle": ((0.0, all_mn.y, muzzle_z), (0.0, 0.0, 0.0)),
        "Anchor_Optic": ((0.0, optic_anchor_y, top_rail_z), (0.0, 0.0, 0.0)),
        "Anchor_IronSight": ((0.0, base_mx.y - 0.035, iron_sight_z), (0.0, 0.0, 0.0)),
        "Anchor_Mag": ((0.0, 0.5 * (mag_mn.y + mag_mx.y) + 0.008, 0.5 * (mag_mn.z + mag_mx.z) + 0.035), (0.0, 0.0, 0.0)),
        "Anchor_Rail": ((hg_right_x, side_rail_y, muzzle_z), (0.0, math.pi * 0.5, 0.0)),
        "Anchor_Underbarrel": ((0.0, under_y, rail_z), (0.0, 0.0, 0.0)),
        "Anchor_Stock": ((0.0, stock_anchor_y, stock_anchor_z), (0.0, 0.0, 0.0)),
        "Anchor_Eject": ((-0.020, 0.5 * (ej_mn.y + ej_mx.y), 0.5 * (ej_mn.z + ej_mx.z)), (0.0, 0.0, 0.0)),
    }

    # Tag CC0 standard Magazine BEFORE joining so separate_standard_mag_child() can split it cleanly after bake
    if mag_obj is not None:
        tag_standard_mag([mag_obj])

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

    # Exact hand grip anchors (right-handed ready stance matching ref_pose_melee_twohand.jpg):
    # Grip_R (dominant hand) holds upper-mid hickory shaft near balance point;
    # Grip_L (support hand) holds lower rubber grip right above fawn's-foot flare!
    anchors = {
        "Anchor_Grip_R": ((0.0, -0.006 * sf, 0.22 * sf), (0.0, 0.0, 0.0)),
        "Anchor_Grip_L": ((0.0, 0.005 * sf, -0.068 * sf), (0.0, 0.0, 0.0)),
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
    Blender 5.0 Hard-Surface Open Reflex Red-Dot Sight (WP_Mod_RedDot):
      - Matches T_UI_Icon_ModRedDot.png silhouette:
          * Picatinny rail clamp base with side locking bar & round cross-bolt nut
          * Low stepped rear emitter deck with twin slotted adjustment dials & side screw detail
          * Wide open angled protective front hood / window frame (NO tubular scope body!)
      - Origin (0,0,0) = bottom center of Picatinny clamp base, -Y forward (+Z Unity), +Z up
      - Separate child meshes (NOT baked into opaque housing!):
          * RedDot_Glass       -> Mat_WP_ReflexGlass (ZSE/ReflexGlass transparent Fresnel)
          * RedDot_ReticleQuad -> Mat_WP_ReflexReticle (ZSE/ReflexReticle pinpoint red dot SDF)
      - Anchor_Reticle centered at exact optical reticle center (0, -0.013, 0.037) — clears M4A1
        A2 front sight post cleanly (authentic co-witness) & SKS front sight hood!
    """
    clear_scene()
    parts = []
    ret_lift = 0.004
    reticle_z = 0.033 + ret_lift

    # 1. Picatinny rail clamp base + lower dovetail locking plate & cross-bolt knob
    parts.extend(make_picatinny_clamp("Optic", length_y=0.056, z_base=0.0, width_x=0.025))
    parts.append(make_hs_cylinder("Optic_ClampNutSlot", 0.0030, 0.0030, 0.0074, 10, (0.0155, 0.0, 0.0045), (0.0, math.pi * 0.5, 0.0), bevel=0.0005, mat="Zone_DarkSteel"))

    # 2. Low stepped deck & rear emitter body (matches flat rear deck in T_UI_Icon_ModRedDot.png)
    parts.append(make_hs_box("Optic_BaseDeck", (0.0268, 0.060, 0.0125), (0.0, 0.004, 0.0152), bevel=0.0012, segments=1, mat="Zone_AnodizedAlu"))
    # Rear emitter/battery housing block behind open hood
    parts.append(make_hs_box("Optic_RearDeck", (0.0258, 0.036, 0.0088), (0.0, 0.017, 0.0185 + ret_lift), bevel=0.0014, segments=1, mat="Zone_AnodizedAlu"))
    # Chamfered tail bevel cap at very back of deck (+Y rear)
    parts.append(make_hs_box("Optic_RearTail", (0.0226, 0.012, 0.0068), (0.0, 0.033, 0.0172 + ret_lift), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))
    # Subtle side armor rails + hex bolt heads & latch bar matching icon flank detail
    for sx, side_tag in ((1.0, "L"), (-1.0, "R")):
        parts.append(make_hs_box(f"Optic_SidePlate_{side_tag}", (0.0032, 0.024, 0.0062), (sx * 0.0132, 0.008, 0.0174 + ret_lift), bevel=0.0007, segments=1, mat="Zone_DarkSteel"))
        parts.append(make_hs_cylinder(f"Optic_HexRear_{side_tag}", 0.0020, 0.0020, 0.0022, 6, (sx * 0.0145, 0.019, 0.0174 + ret_lift), (0.0, math.pi * 0.5, 0.0), bevel=0.0003, mat="Zone_GunmetalSteel"))
        parts.append(make_hs_cylinder(f"Optic_HexMid_{side_tag}", 0.0020, 0.0020, 0.0022, 6, (sx * 0.0145, -0.002, 0.0174 + ret_lift), (0.0, math.pi * 0.5, 0.0), bevel=0.0003, mat="Zone_GunmetalSteel"))

    # Twin low-profile slotted adjustment dials on rear deck + recessed emitter trough
    parts.append(make_hs_cylinder("Optic_ElevDial", 0.0046, 0.0046, 0.0034, 12, (0.0, 0.023, 0.0238 + ret_lift), (0.0, 0.0, 0.0), bevel=0.0006, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("Optic_WindDial", 0.0038, 0.0038, 0.0030, 10, (-0.0085, 0.009, 0.0234 + ret_lift), (0.0, 0.0, 0.0), bevel=0.0005, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_box("Optic_EmitterBridge", (0.0062, 0.010, 0.0028), (0.0045, 0.009, 0.0228 + ret_lift), bevel=0.0006, segments=1, mat="Zone_DarkSteel"))
    # Side brightness control button pod on left flank (+X Blender = -X Unity)
    parts.append(make_hs_box("Optic_BtnBar", (0.0030, 0.012, 0.0042), (0.0146, 0.008, 0.0178 + ret_lift), bevel=0.0006, segments=1, mat="Zone_GripRubber"))
    # Small side windage lock screw on right flank (-X Blender)
    parts.append(make_hs_cylinder("Optic_SideLock", 0.0032, 0.0032, 0.0028, 10, (-0.0148, 0.018, 0.0180 + ret_lift), (0.0, math.pi * 0.5, 0.0), bevel=0.0004, mat="Zone_GunmetalSteel"))
    # Small rear latch nub below tail (matches icon's rear underside knob)
    parts.append(make_hs_cylinder("Optic_RearLatch", 0.0040, 0.0036, 0.0055, 10, (0.0105, 0.028, 0.0095 + ret_lift * 0.5), (0.0, 0.0, 0.0), bevel=0.0006, mat="Zone_DarkSteel"))

    # 3. Wide open chamfered protective hood/shroud (CLEAR rectangular-chamfered window along Y!)
    z_bot_out, z_top_out = 0.0180 + ret_lift, 0.0472 + ret_lift
    z_bot_in, z_top_in = 0.0222 + ret_lift, 0.0438 + ret_lift

    def hood_y_rear(z_val):
        t = (z_val - z_bot_out) / max(1e-5, z_top_out - z_bot_out)
        # Rear pillar sweeps forward from y=+0.007 at deck level to y=-0.004 at roof (matches icon!)
        return 0.0070 * (1.0 - t) + (-0.0045) * t

    def hood_y_front(z_val):
        t = (z_val - z_bot_out) / max(1e-5, z_top_out - z_bot_out)
        # Front visor overhangs gently forward toward -Y
        return -0.0235 * (1.0 - t) + (-0.0268) * t

    # 12-point symmetric chamfered-rectangle window profile (flat bottom, angled side shoulders, flat top)
    outer_pts = [
        (-0.0138, z_bot_out),
        ( 0.0138, z_bot_out),
        ( 0.0172, 0.0224 + ret_lift),
        ( 0.0172, 0.0368 + ret_lift),
        ( 0.0160, 0.0424 + ret_lift),
        ( 0.0124, 0.0462 + ret_lift),
        ( 0.0080, z_top_out),
        (-0.0080, z_top_out),
        (-0.0124, 0.0462 + ret_lift),
        (-0.0160, 0.0424 + ret_lift),
        (-0.0172, 0.0368 + ret_lift),
        (-0.0172, 0.0224 + ret_lift),
    ]
    inner_pts = [
        (-0.0102, z_bot_in),
        ( 0.0102, z_bot_in),
        ( 0.0134, 0.0252 + ret_lift),
        ( 0.0134, 0.0366 + ret_lift),
        ( 0.0126, 0.0406 + ret_lift),
        ( 0.0098, 0.0432 + ret_lift),
        ( 0.0064, z_top_in),
        (-0.0064, z_top_in),
        (-0.0098, 0.0432 + ret_lift),
        (-0.0126, 0.0406 + ret_lift),
        (-0.0134, 0.0366 + ret_lift),
        (-0.0134, 0.0252 + ret_lift),
    ]

    bm = bmesh.new()
    out_r = [bm.verts.new((px, hood_y_rear(pz), pz)) for px, pz in outer_pts]
    out_f = [bm.verts.new((px, hood_y_front(pz), pz)) for px, pz in outer_pts]
    in_r = [bm.verts.new((px, hood_y_rear(pz), pz)) for px, pz in inner_pts]
    in_f = [bm.verts.new((px, hood_y_front(pz), pz)) for px, pz in inner_pts]
    n_p = len(outer_pts)
    for i in range(n_p):
        j = (i + 1) % n_p
        bm.faces.new((out_r[i], out_f[i], out_f[j], out_r[j]))
        bm.faces.new((in_r[j], in_f[j], in_f[i], in_r[i]))
        bm.faces.new((out_r[i], out_r[j], in_r[j], in_r[i]))
        bm.faces.new((out_f[j], out_f[i], in_f[i], in_f[j]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    rim_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(38.0)]
    if rim_edges:
        bmesh.ops.bevel(bm, geom=rim_edges, offset=0.0009, segments=1, profile=0.5, affect="EDGES", clamp_overlap=True)
    hood_mesh = bpy.data.meshes.new("Optic_Hood_Mesh")
    bm.to_mesh(hood_mesh)
    bm.free()
    hood_obj = bpy.data.objects.new("Optic_Hood", hood_mesh)
    bpy.context.collection.objects.link(hood_obj)
    set_smooth_weighted(hood_obj, 34.0)
    assign_material(hood_obj, "Zone_AnodizedAlu")
    parts.append(hood_obj)

    # Sturdy inner window bezel sill block tying hood bottom cleanly to base deck
    parts.append(make_hs_box("Optic_WindowSill", (0.0285, 0.030, 0.0060), (0.0, -0.009, 0.0176 + ret_lift), bevel=0.0010, segments=1, mat="Zone_DarkSteel"))

    housing_obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(housing_obj, angle_deg=56.0, margin=0.018)

    # 4. Separate slightly curved anti-reflective Reflex Glass window matching inner chamfered rectangle
    bm_gl = bmesh.new()
    gl_y_base = -0.0192
    gl_ring = []
    for px, pz in inner_pts:
        gx = px * 0.99
        gz = reticle_z + (pz - reticle_z) * 0.99
        gl_ring.append(bm_gl.verts.new((gx, gl_y_base, gz)))
    gl_center = bm_gl.verts.new((0.0, gl_y_base - 0.0020, reticle_z))
    n_g = len(gl_ring)
    for i in range(n_g):
        j = (i + 1) % n_g
        bm_gl.faces.new((gl_center, gl_ring[i], gl_ring[j]))
    bmesh.ops.recalc_face_normals(bm_gl, faces=bm_gl.faces)
    uv_gl = bm_gl.loops.layers.uv.new("UVMap")
    for f in bm_gl.faces:
        for lp in f.loops:
            lp[uv_gl].uv = (lp.vert.co.x / 0.027 + 0.5, (lp.vert.co.z - reticle_z) / 0.023 + 0.5)
    gl_mesh = bpy.data.meshes.new("RedDot_Glass_Mesh")
    bm_gl.to_mesh(gl_mesh)
    bm_gl.free()
    glass_obj = bpy.data.objects.new("RedDot_Glass", gl_mesh)
    bpy.context.collection.objects.link(glass_obj)
    glass_obj.parent = housing_obj
    for p in glass_obj.data.polygons:
        p.use_smooth = True
    assign_material(glass_obj, get_or_create_special_material("Mat_WP_ReflexGlass", (0.28, 0.62, 0.68, 0.14), alpha=0.14))

    # 5. Separate SDF Reticle Quad centered EXACTLY at Anchor_Reticle (0, -0.013, reticle_z)
    bm_rq = bmesh.new()
    hw = 0.0108
    v0 = bm_rq.verts.new((-hw, -0.013, reticle_z - hw))
    v1 = bm_rq.verts.new((hw, -0.013, reticle_z - hw))
    v2 = bm_rq.verts.new((hw, -0.013, reticle_z + hw))
    v3 = bm_rq.verts.new((-hw, -0.013, reticle_z + hw))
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
            (0.95, 0.06, 0.05, 1.0),
            alpha=0.0,
            emission=(1.0, 0.06, 0.05, 1.0),
            emission_strength=3.6,
        ),
    )
    # Give Blender preview a tiny crisp center red dot alpha mask (Unity uses ZSE/ReflexReticle SDF!)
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
        rlt.inputs[1].default_value = 0.026
        rnt.links.new(rlen.outputs["Value"], rlt.inputs[0])
        rnt.links.new(rlt.outputs["Value"], rbsdf.inputs["Alpha"])

    anchors = {
        "Anchor_Reticle": ((0.0, -0.013, reticle_z), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(housing_obj, anchors)
    total_t = count_tris([housing_obj, glass_obj, reticle_obj])
    print(f"[WEAPON V2 CORE] Built open reflex {housing_obj.name}: {total_t} tris (housing + Glass + ReticleQuad + Anchor_Reticle)")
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
    Blender 5.0 Hard-Surface Compact Tactical Weapon Light (WP_Mod_TacLight, ~80mm):
      - Origin (0,0,0) = top Picatinny rail clamp, hangs cleanly below (-Z), beam faces -Y (+Z Unity)
      - Compact X300/TLR-1/Mini-Scout footprint (rear ends at +0.024m!) so it clears the Glock
        trigger guard by >13mm AND fits cleanly on all rifle/SMG/shotgun side rails!
    """
    clear_scene()
    parts = []
    rx = math.pi * 0.5
    cz = -0.021

    # Inverted Picatinny clamp hugging bottom/side rail at Z=0
    parts.extend(make_picatinny_clamp("TacLight", length_y=0.034, z_base=-0.010, width_x=0.024))
    parts.append(make_hs_box("TacLight_Neck", (0.018, 0.032, 0.009), (0.0, -0.002, -0.011), bevel=0.0012, segments=1, mat="Zone_AnodizedAlu"))

    # Compact knurled aluminum flashlight tube (y=+0.014 to -0.030)
    parts.append(make_hs_cylinder("TacLight_Body", 0.0115, 0.0115, 0.044, 16, (0.0, -0.008, cz), (rx, 0, 0), bevel=0.0010, mat="Zone_AnodizedAlu"))
    for idx in range(2):
        parts.append(make_hs_cylinder(f"TacLight_Knurl_{idx}", 0.0124, 0.0124, 0.0042, 16, (0.0, 0.002 - idx * 0.012, cz), (rx, 0, 0), bevel=0.0006, mat="Zone_DarkSteel"))

    # Compact rear tailcap switch (ends at y=+0.024 — clears pistol trigger guard cleanly!)
    parts.append(make_hs_cylinder("TacLight_Tailcap", 0.0114, 0.0104, 0.010, 14, (0.0, 0.017, cz), (rx, 0, 0), bevel=0.0010, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("TacLight_Button", 0.0064, 0.0064, 0.004, 12, (0.0, 0.022, cz), (rx, 0, 0), bevel=0.0008, mat="Zone_GripRubber"))

    # Flared head housing + heat-sink cooling fins
    parts.append(make_hs_cylinder("TacLight_HeadFlare", 0.0148, 0.0122, 0.014, 16, (0.0, -0.034, cz), (rx, 0, 0), bevel=0.0010, mat="Zone_AnodizedAlu"))
    for idx in range(2):
        parts.append(make_hs_cylinder(f"TacLight_Fin_{idx}", 0.0156, 0.0156, 0.0030, 16, (0.0, -0.031 - idx * 0.007, cz), (rx, 0, 0), bevel=0.0005, mat="Zone_GunmetalSteel"))

    # Front bezel collar + 4 tactical strike crenellations (front tip y=-0.056)
    parts.append(make_hs_cylinder("TacLight_Bezel", 0.0150, 0.0150, 0.012, 16, (0.0, -0.047, cz), (rx, 0, 0), bevel=0.0010, mat="Zone_GunmetalSteel"))
    for i in range(4):
        ang = 2.0 * math.pi * i / 4 + math.pi * 0.25
        parts.append(make_hs_box(
            f"TacLight_Cren_{i}",
            (0.0044, 0.0046, 0.0030),
            (math.cos(ang) * 0.0136, -0.054, cz + math.sin(ang) * 0.0136),
            (0.0, ang, 0.0),
            bevel=0.0005, segments=1, mat="Zone_GunmetalSteel",
        ))

    # Recessed reflector glass lens (emissive warm tint, ZERO Unity Lights!)
    parts.append(make_hs_cylinder("TacLight_Lens", 0.0118, 0.0118, 0.003, 14, (0.0, -0.051, cz), (rx, 0, 0), bevel=0.0, mat="Zone_LampLens"))

    obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.018)

    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris")
    return obj, [], [], {"preserve_existing_uv": False}


# ---------------------------------------------------------------------------
# 4. PHASE 2 WEAPONS (CC0 Pistol 9mm + Hard-Surface SMG, Shotgun, Knife, Crowbar)
# ---------------------------------------------------------------------------

def _make_picatinny_rail_strip(prefix, y_rear, y_front, z_top, width_x=0.021, tooth_count=10, mat="Zone_DarkSteel"):
    """Builds a real notched Picatinny rail strip with beveled cross-slots (profile=0.5)."""
    parts = []
    length_y = abs(y_rear - y_front)
    y_mid = 0.5 * (y_rear + y_front)
    parts.append(make_hs_box(
        f"{prefix}_RailBase",
        (width_x * 0.84, length_y, 0.0042),
        (0.0, y_mid, z_top - 0.0042),
        bevel=0.0006, segments=1, mat=mat,
    ))
    step = length_y / max(1, tooth_count)
    tooth_len = step * 0.54
    for i in range(tooth_count):
        ty = y_rear - (i + 0.5) * step
        parts.append(make_hs_box(
            f"{prefix}_Tooth_{i}",
            (width_x, tooth_len, 0.0034),
            (0.0, ty, z_top - 0.0017),
            bevel=0.0005, segments=1, mat=mat,
        ))
    return parts


def _make_side_picatinny_rail_strip(prefix, x_outer, y_rear, y_front, z_center, height_z=0.020, tooth_count=5, mat="Zone_AnodizedAlu"):
    """Builds a real notched right-flank (-X Blender) Picatinny rail strip facing outward (-X)."""
    parts = []
    length_y = abs(y_rear - y_front)
    y_mid = 0.5 * (y_rear + y_front)
    parts.append(make_hs_box(
        f"{prefix}_SideRailBase",
        (0.0042, length_y, height_z * 0.84),
        (x_outer + 0.0042, y_mid, z_center),
        bevel=0.0006, segments=1, mat=mat,
    ))
    step = length_y / max(1, tooth_count)
    tooth_len = step * 0.54
    for i in range(tooth_count):
        ty = y_rear - (i + 0.5) * step
        parts.append(make_hs_box(
            f"{prefix}_SideTooth_{i}",
            (0.0034, tooth_len, height_z),
            (x_outer + 0.0017, ty, z_center),
            bevel=0.0005, segments=1, mat=mat,
        ))
    return parts


def _make_hollow_tube_section(name, stations, mat="Zone_AnodizedAlu", n_seg=20, bevel=0.0008):
    """Builds a continuous thick-walled HOLLOW optical tube along Y with CLEAR unobstructed sightline.
    stations: list of (y_pos, r_in, r_out, z_center).
    """
    bm = bmesh.new()
    in_rings = []
    out_rings = []
    for y_val, r_in, r_out, zc in stations:
        ri, ro = [], []
        for i in range(n_seg):
            a = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(a), math.sin(a)
            ri.append(bm.verts.new((ca * r_in, y_val, zc + sa * r_in)))
            ro.append(bm.verts.new((ca * r_out, y_val, zc + sa * r_out)))
        in_rings.append(ri)
        out_rings.append(ro)
    n_st = len(stations)
    for k in range(n_st - 1):
        for i in range(n_seg):
            j = (i + 1) % n_seg
            bm.faces.new((out_rings[k][i], out_rings[k + 1][i], out_rings[k + 1][j], out_rings[k][j]))
            bm.faces.new((in_rings[k][j], in_rings[k + 1][j], in_rings[k + 1][i], in_rings[k][i]))
    for i in range(n_seg):
        j = (i + 1) % n_seg
        bm.faces.new((out_rings[0][i], out_rings[0][j], in_rings[0][j], in_rings[0][i]))
        bm.faces.new((out_rings[-1][j], out_rings[-1][i], in_rings[-1][i], in_rings[-1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if bevel > 0.0:
        sharp = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(52.0)]
        if sharp:
            bmesh.ops.bevel(bm, geom=sharp, offset=bevel, segments=1, profile=0.5, affect="EDGES", clamp_overlap=True)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    set_smooth_weighted(obj, 36.0)
    assign_material(obj, mat)
    return obj


def _make_scope_glass_and_reticle(housing_obj, prefix, reticle_y, reticle_z, glass_y, glass_radius, reticle_half, reticle_mat_name, reticle_color=(0.95, 0.16, 0.10, 1.0)):
    """Creates separate child Glass (Mat_WP_ReflexGlass) and ReticleQuad meshes for hollow scopes."""
    bm_gl = bmesh.new()
    gl_verts = []
    for i in range(20):
        a = 2.0 * math.pi * i / 20
        gl_verts.append(bm_gl.verts.new((math.cos(a) * glass_radius, glass_y, reticle_z + math.sin(a) * glass_radius)))
    gl_center = bm_gl.verts.new((0.0, glass_y - 0.0012, reticle_z))
    for i in range(20):
        j = (i + 1) % 20
        bm_gl.faces.new((gl_center, gl_verts[i], gl_verts[j]))
    bmesh.ops.recalc_face_normals(bm_gl, faces=bm_gl.faces)
    uv_gl = bm_gl.loops.layers.uv.new("UVMap")
    diam = max(1e-4, glass_radius * 2.0)
    for f in bm_gl.faces:
        for lp in f.loops:
            lp[uv_gl].uv = (lp.vert.co.x / diam + 0.5, (lp.vert.co.z - reticle_z) / diam + 0.5)
    gl_mesh = bpy.data.meshes.new(f"{prefix}_Glass_Mesh")
    bm_gl.to_mesh(gl_mesh)
    bm_gl.free()
    glass_obj = bpy.data.objects.new(f"{prefix}_Glass", gl_mesh)
    bpy.context.collection.objects.link(glass_obj)
    glass_obj.parent = housing_obj
    for p in glass_obj.data.polygons:
        p.use_smooth = True
    assign_material(glass_obj, get_or_create_special_material("Mat_WP_ReflexGlass", (0.24, 0.58, 0.66, 0.16), alpha=0.16))

    bm_rq = bmesh.new()
    hw = reticle_half
    v0 = bm_rq.verts.new((-hw, reticle_y, reticle_z - hw))
    v1 = bm_rq.verts.new((hw, reticle_y, reticle_z - hw))
    v2 = bm_rq.verts.new((hw, reticle_y, reticle_z + hw))
    v3 = bm_rq.verts.new((-hw, reticle_y, reticle_z + hw))
    face_rq = bm_rq.faces.new((v0, v1, v2, v3))
    uv_rq = bm_rq.loops.layers.uv.new("UVMap")
    for lp, uv_c in zip(face_rq.loops, [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]):
        lp[uv_rq].uv = uv_c
    rq_mesh = bpy.data.meshes.new(f"{prefix}_ReticleQuad_Mesh")
    bm_rq.to_mesh(rq_mesh)
    bm_rq.free()
    reticle_obj = bpy.data.objects.new(f"{prefix}_ReticleQuad", rq_mesh)
    bpy.context.collection.objects.link(reticle_obj)
    reticle_obj.parent = housing_obj
    rmat = get_or_create_special_material(
        reticle_mat_name,
        reticle_color,
        alpha=0.0,
        emission=reticle_color,
        emission_strength=4.2,
    )
    assign_material(reticle_obj, rmat)
    rnt = rmat.node_tree
    rbsdf = rnt.nodes.get("Principled BSDF")
    if rbsdf and not rbsdf.inputs["Alpha"].is_linked:
        rtc = rnt.nodes.new("ShaderNodeTexCoord")
        rmap = rnt.nodes.new("ShaderNodeMapping")
        rmap.inputs["Location"].default_value = (-0.5, -0.5, 0.0)
        rnt.links.new(rtc.outputs["UV"], rmap.inputs["Vector"])
        rlen = rnt.nodes.new("ShaderNodeVectorMath")
        rlen.operation = "LENGTH"
        rnt.links.new(rmap.outputs["Vector"], rlen.inputs[0])
        rlt = rnt.nodes.new("ShaderNodeMath")
        rlt.operation = "LESS_THAN"
        rlt.inputs[1].default_value = 0.055
        rnt.links.new(rlen.outputs["Value"], rlt.inputs[0])
        rnt.links.new(rlt.outputs["Value"], rbsdf.inputs["Alpha"])
    return glass_obj, reticle_obj


def build_cc0_pistol_9mm(weapon_entry, repo_root=REPO_ROOT):
    """
    Imports verified CC0 1.0 High-Poly Glock 18 (cc0_pistol_9mm.obj), normalizes to 0.21m
    along Blender -Y Forward / +Z Up, splits steel slide vs polymer frame material zones,
    adds 3-dot green tritium sights + bottom Picatinny rail + low-profile optic cut, and
    places all 8 millimeter-accurate Anchor_* empties.
    """
    clear_scene()
    src_rel = weapon_entry["sourceFile"]
    src_abs = os.path.join(repo_root, src_rel)
    if not os.path.isfile(src_abs):
        raise FileNotFoundError(f"Missing CC0 pistol source file: {src_abs}")

    meshes = _import_cc0_file(src_abs)
    if not meshes:
        raise RuntimeError(f"No meshes imported from {src_abs}")

    pistol = join_mesh_objects(meshes, weapon_entry["fbxName"] + "_Raw")

    # Normalize orientation from arbitrary OBJ axes:
    #   longest axis  -> Y (length ~0.21m, muzzle along -Y)
    #   middle axis   -> Z (height ~0.13m, slide at +Z, grip at -Z)
    #   shortest axis -> X (slide thickness ~0.032m)
    def apply_xform(o):
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    mn, mx = compute_world_bounds(pistol)
    dims = mx - mn
    # Step 1: move longest axis onto Y
    if dims.x >= dims.y and dims.x >= dims.z:
        pistol.rotation_euler = Euler((0.0, 0.0, math.pi * 0.5), "XYZ")
        apply_xform(pistol)
    elif dims.z >= dims.x and dims.z >= dims.y:
        pistol.rotation_euler = Euler((math.pi * 0.5, 0.0, 0.0), "XYZ")
        apply_xform(pistol)

    # Step 2: ensure thickness (shortest axis) is on X and height (middle axis) is on Z
    mn, mx = compute_world_bounds(pistol)
    dims = mx - mn
    if dims.x > dims.z:
        pistol.rotation_euler = Euler((0.0, math.pi * 0.5, 0.0), "XYZ")
        apply_xform(pistol)

    # Step 3: ensure slide (wider/full-length top half) is at +Z and grip (narrower rear half) is at -Z
    mn, mx = compute_world_bounds(pistol)
    mid_z = 0.5 * (mn.z + mx.z)
    top_ys = [v.co.y for v in pistol.data.vertices if v.co.z >= mid_z]
    bot_ys = [v.co.y for v in pistol.data.vertices if v.co.z < mid_z]
    top_span = (max(top_ys) - min(top_ys)) if top_ys else 0.0
    bot_span = (max(bot_ys) - min(bot_ys)) if bot_ys else 0.0
    if bot_span > top_span:
        pistol.rotation_euler = Euler((0.0, math.pi, 0.0), "XYZ")
        apply_xform(pistol)

    # Step 4: ensure grip sits at REAR (+Y) and muzzle at FRONT (-Y)
    mn, mx = compute_world_bounds(pistol)
    z_low_thresh = mn.z + (mx.z - mn.z) * 0.28
    low_ys = [v.co.y for v in pistol.data.vertices if v.co.z <= z_low_thresh]
    mean_low_y = (sum(low_ys) / len(low_ys)) if low_ys else 0.0
    mid_y = 0.5 * (mn.y + mx.y)
    if mean_low_y < mid_y:
        pistol.rotation_euler = Euler((0.0, 0.0, math.pi), "XYZ")
        apply_xform(pistol)

    # Scale uniformly to real-world Glock 17/18 length (0.21 m)
    mn, mx = compute_world_bounds(pistol)
    cur_len = max(1e-4, mx.y - mn.y)
    target_len = float(weapon_entry.get("targetLengthMeters", 0.21))
    scale_f = target_len / cur_len
    pistol.scale = (scale_f, scale_f, scale_f)
    bpy.ops.object.select_all(action="DESELECT")
    pistol.select_set(True)
    bpy.context.view_layer.objects.active = pistol
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Center X=0 and shift origin (0,0,0) onto ergonomic grip palm center (Anchor_Grip_R)
    mn, mx = compute_world_bounds(pistol)
    height = mx.z - mn.z
    low_grip_verts = [v.co for v in pistol.data.vertices if v.co.z < mn.z + height * 0.48]
    grip_y = (sum(p.y for p in low_grip_verts) / len(low_grip_verts)) if low_grip_verts else (mx.y - 0.042)
    grip_z = mn.z + height * 0.34
    cx = 0.5 * (mn.x + mx.x)
    pistol.location = (-cx, -grip_y, -grip_z)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Optimize high-poly Glock (30k -> ~4000 tris) before adding crisp ZSE detail parts
    max_tris = int(weapon_entry["polyBudget"]["maxTris"])
    cur_tris = count_tris(pistol)
    target_base_tris = max(2800, max_tris - 1100)
    if cur_tris > target_base_tris:
        dm = pistol.modifiers.new("DecimateBudget", "DECIMATE")
        dm.decimate_type = "COLLAPSE"
        dm.ratio = max(0.08, min(0.95, target_base_tris / float(cur_tris)))
        dm.use_collapse_triangulate = False
        bpy.ops.object.select_all(action="DESELECT")
        pistol.select_set(True)
        bpy.context.view_layer.objects.active = pistol
        bpy.ops.object.modifier_apply(modifier=dm.name)

    # Split multi-zone PBR materials directly onto the Glock polygons (Slide steel vs Polymer frame)
    mn, mx = compute_world_bounds(pistol)
    slide_split_z = mx.z - (mx.z - mn.z) * 0.28
    mat_slide = get_or_create_zone_material("Zone_DarkSteel")
    mat_frame = get_or_create_zone_material("Zone_TacticalPolymer")
    mat_metal = get_or_create_zone_material("Zone_GunmetalSteel")
    pistol.data.materials.clear()
    pistol.data.materials.append(mat_frame)   # slot 0
    pistol.data.materials.append(mat_slide)   # slot 1
    pistol.data.materials.append(mat_metal)   # slot 2
    for poly in pistol.data.polygons:
        c = poly.center
        if c.z >= slide_split_z:
            poly.material_index = 1
        elif c.z >= slide_split_z - 0.016 and abs(c.x) > 0.012:
            poly.material_index = 2
        else:
            poly.material_index = 0
    set_smooth_weighted(pistol, 36.0)

    # Measure key slide/barrel/frame landmarks for crisp ZSE tactical upgrades & exact anchors
    slide_top_z = mx.z - 0.002
    muzzle_y = mn.y
    rear_slide_y = mx.y - 0.008
    bore_z = slide_top_z - 0.0145
    rail_y = muzzle_y + 0.036
    # Measure under-barrel dustcover bottom near rail_y
    dust_verts = [v.co.z for v in pistol.data.vertices if abs(v.co.y - rail_y) < 0.018 and abs(v.co.x) < 0.014]
    dust_bottom_z = min(dust_verts) if dust_verts else (bore_z - 0.022)

    extras = [pistol]
    # 1. Crisp 3-dot green tritium sights (matches T_UI_Icon_Pistol.png!)
    extras.append(make_hs_box("P9_RearSightL", (0.0042, 0.0075, 0.0055), (-0.0052, rear_slide_y - 0.012, slide_top_z + 0.0025), bevel=0.0006, segments=1, mat="Zone_DarkSteel"))
    extras.append(make_hs_box("P9_RearSightR", (0.0042, 0.0075, 0.0055), (0.0052, rear_slide_y - 0.012, slide_top_z + 0.0025), bevel=0.0006, segments=1, mat="Zone_DarkSteel"))
    extras.append(make_hs_box("P9_RearDotL", (0.0018, 0.0016, 0.0018), (-0.0052, rear_slide_y - 0.0082, slide_top_z + 0.0034), bevel=0.0, segments=1, mat="Zone_TritiumGreen"))
    extras.append(make_hs_box("P9_RearDotR", (0.0018, 0.0016, 0.0018), (0.0052, rear_slide_y - 0.0082, slide_top_z + 0.0034), bevel=0.0, segments=1, mat="Zone_TritiumGreen"))
    extras.append(make_hs_box("P9_FrontSight", (0.0036, 0.0090, 0.0060), (0.0, muzzle_y + 0.012, slide_top_z + 0.0028), bevel=0.0006, segments=1, mat="Zone_DarkSteel"))
    extras.append(make_hs_box("P9_FrontDot", (0.0018, 0.0016, 0.0018), (0.0, muzzle_y + 0.0166, slide_top_z + 0.0038), bevel=0.0, segments=1, mat="Zone_TritiumGreen"))

    # 2. Dark muzzle bore + threaded barrel crown
    extras.append(make_hs_cylinder("P9_BarrelCrown", 0.0068, 0.0068, 0.006, 14, (0.0, muzzle_y - 0.002, bore_z), (math.pi * 0.5, 0.0, 0.0), bevel=0.0006, mat="Zone_GunmetalSteel"))
    extras.append(make_hs_cylinder("P9_BoreDark", 0.0046, 0.0046, 0.006, 12, (0.0, muzzle_y - 0.004, bore_z), (math.pi * 0.5, 0.0, 0.0), bevel=0.0, mat="Zone_BoreDark"))

    # 3. Compact under-barrel tactical accessory rail
    extras.extend(_make_picatinny_rail_strip("P9_Rail", rail_y + 0.022, rail_y - 0.022, dust_bottom_z + 0.001, width_x=0.020, tooth_count=4, mat="Zone_TacticalPolymer"))

    weapon_obj = join_mesh_objects(extras, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(weapon_obj, angle_deg=56.0, margin=0.014)

    # All 8 required anchors (Blender -Y forward -> Unity +Z)
    # Anchor_Mag sits flush at Glock grip bottom (z=-0.0410) angled +18° around +X so -Z follows grip slope rearward!
    # Anchor_Rail sits at forward dustcover rail (y=muzzle_y+0.031) so compact TacLight/Laser clear trigger guard >13mm!
    anchors = {
        "Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0)),
        "Anchor_Grip_L": ((0.012, -0.014, -0.006), (0.0, 0.0, 0.0)),
        "Anchor_Muzzle": ((0.0, muzzle_y - 0.005, bore_z), (0.0, 0.0, 0.0)),
        "Anchor_Optic": ((0.0, rear_slide_y - 0.058, slide_top_z + 0.0025), (0.0, 0.0, 0.0)),
        "Anchor_IronSight": ((0.0, rear_slide_y - 0.012, slide_top_z + 0.0038), (0.0, 0.0, 0.0)),
        "Anchor_Mag": ((0.0, 0.0076, -0.0410), (math.radians(18.0), 0.0, 0.0)),
        "Anchor_Rail": ((0.0, muzzle_y + 0.031, dust_bottom_z - 0.003), (0.0, 0.0, 0.0)),
        "Anchor_Eject": ((-0.014, rear_slide_y - 0.072, bore_z + 0.004), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(weapon_obj, anchors)
    print(f"[WEAPON V2 CORE] Built {weapon_obj.name} from CC0 Glock 18: {count_tris(weapon_obj)} tris, len={target_len:.2f}m")
    return weapon_obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_smg_9mm(weapon_entry):
    """
    High-detail Blender 5.0 Hard-Surface HK MP5A3 Tactical 9mm SMG (WP_Smg9mm):
      - Matches T_UI_Icon_Smg9mm.png silhouette (0.62 m length, Blender -Y forward, +Z up)
      - Stamped steel upper receiver + cylindrical cocking tube + left folding charging handle
      - Full top Picatinny rail + rear diopter drum sight + hooded front sight post
      - Contoured Navy polymer lower + curved 30-rd steel MP5 magazine + telescoping A3 stock
      - Ergonomic tropical forend handguard with handstop lug + bottom tactical rail
      - Origin (0,0,0) = Anchor_Grip_R (ergonomic pistol grip center), profile=0.5 everywhere.
    """
    clear_scene()
    parts = []
    rx = math.pi * 0.5

    # Coordinate frame: Anchor_Grip_R at (0,0,0); bore axis at Z = +0.088; muzzle at Y = -0.375; buttpad at Y = +0.245 (total 0.62m!)
    bore_z = 0.088
    tube_z = 0.114
    rec_top_z = 0.128

    # 1. Stamped Steel Upper Receiver (chamfered octagonal-profile body from Y=+0.085 to Y=-0.165)
    parts.append(make_hs_box("MP5_UpperRec", (0.036, 0.250, 0.044), (0.0, -0.040, 0.094), bevel=0.0038, segments=2, mat="Zone_DarkSteel"))
    # Side stamping ribs & stock guide rails along receiver flanks
    for sx in (-1.0, 1.0):
        parts.append(make_hs_box(f"MP5_StockChannel_{sx:+.0f}", (0.0046, 0.235, 0.0080), (sx * 0.0185, -0.032, 0.078), bevel=0.0010, segments=1, mat="Zone_DarkSteel"))
    # Right-side recessed ejection port + gleaming bolt face (-X in Blender = +X Unity right)
    parts.append(make_hs_box("MP5_EjectPort", (0.004, 0.048, 0.016), (-0.0178, -0.064, 0.096), bevel=0.0010, segments=1, mat="Zone_HonedSteel"))

    # 2. Iconic Upper Cylindrical Cocking Tube + Folding Charging Handle (left = +X Blender)
    parts.append(make_hs_cylinder("MP5_CockingTube", 0.0135, 0.0135, 0.365, 16, (0.0, -0.118, tube_z), (rx, 0.0, 0.0), bevel=0.0012, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("MP5_TubeCap", 0.0142, 0.0125, 0.014, 14, (0.0, -0.304, tube_z), (rx, 0.0, 0.0), bevel=0.0010, mat="Zone_GunmetalSteel"))
    # Charging handle stem & angled polymer knob on left side (+X)
    parts.append(make_hs_box("MP5_ChargeArm", (0.022, 0.009, 0.009), (0.018, -0.238, tube_z + 0.004), (0.0, -0.35, 0.0), bevel=0.0010, segments=1, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("MP5_ChargeKnob", 0.0072, 0.0062, 0.024, 12, (0.032, -0.236, tube_z + 0.009), (0.0, 1.15, 0.0), bevel=0.0012, mat="Zone_GripRubber"))

    # 3. Full-length Top Picatinny Rail (Y=+0.045 to Y=-0.255)
    parts.extend(_make_picatinny_rail_strip("MP5_TopRail", 0.038, -0.242, rec_top_z + 0.006, width_x=0.021, tooth_count=14, mat="Zone_AnodizedAlu"))

    # 4. Rear Hollow HK Diopter Sight (unobstructed aperture, clears Scope6x outer eyepiece!) & Hooded MP5 Front Sight
    rs_y = 0.058
    fs_y = -0.296
    fs_z = rec_top_z + 0.016  # 0.144m: keeps rear top (0.1534) below Scope6x outer (0.1544) & front hood top (0.1520) below optics!
    parts.append(make_hs_box("MP5_RearSightBase", (0.020, 0.016, 0.010), (0.0, rs_y, 0.1310), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))
    # Open hollow rear diopter ring (r_in=0.0076, r_out=0.0094, depth=0.006m, strictly clear bore along -Y)
    parts.append(_make_hollow_tube_section(
        "MP5_DiopterDrum",
        [(rs_y + 0.003, 0.0076, 0.0094, fs_z), (rs_y - 0.003, 0.0076, 0.0094, fs_z)],
        mat="Zone_DarkSteel",
        n_seg=24,
        bevel=0.0004,
    ))
    # Subtle outer rotary drum flank ears strictly outside aperture bore (|x_in| = 0.0086 > r_in 0.0076)
    for sx in (-1.0, 1.0):
        parts.append(make_hs_box(f"MP5_DiopterEar_{sx:+.0f}", (0.0032, 0.0075, 0.0090), (sx * 0.0102, rs_y, fs_z - 0.0040), bevel=0.0008, segments=1, mat="Zone_GunmetalSteel"))
    # Hooded Front Sight Ring + Tower (stops inside hood bottom wall, NEVER enters bore!) + Center Post
    parts.append(make_hs_box("MP5_FrontTower", (0.014, 0.018, 0.042), (0.0, fs_y, 0.1155), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))
    parts.append(_make_hollow_tube_section(
        "MP5_FrontHood",
        [(fs_y + 0.006, 0.0064, 0.0080, fs_z), (fs_y - 0.006, 0.0064, 0.0080, fs_z)],
        mat="Zone_DarkSteel",
        n_seg=24,
        bevel=0.0004,
    ))
    # Front post rises from bottom hood wall (0.1365) to exactly fs_z - 0.0005 (0.1435) for crisp flat-top sight picture
    parts.append(make_hs_box("MP5_FrontPost", (0.0016, 0.0024, 0.0070), (0.0, fs_y, 0.1400), bevel=0.0, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("MP5_FrontPostDot", (0.0015, 0.0006, 0.0015), (0.0, fs_y + 0.0011, 0.1426), bevel=0.0, segments=1, mat="Zone_TritiumGreen"))

    # 5. Barrel + 3-Lug Mount + Ported Flash Hider
    parts.append(make_hs_cylinder("MP5_Barrel", 0.0095, 0.0095, 0.092, 16, (0.0, -0.305, bore_z), (rx, 0.0, 0.0), bevel=0.0008, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("MP5_FlashHider", 0.0118, 0.0112, 0.038, 16, (0.0, -0.356, bore_z), (rx, 0.0, 0.0), bevel=0.0010, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("MP5_Bore", 0.0052, 0.0052, 0.010, 12, (0.0, -0.372, bore_z), (rx, 0.0, 0.0), bevel=0.0, mat="Zone_BoreDark"))

    # 6. Contoured Polymer Tropical Forend Handguard + Front Handstop + Bottom Tactical Rail
    hg_rings = []
    for y_pos, rx_w, rz_h, z_c in (
        (-0.158, 0.020, 0.024, 0.088),
        (-0.195, 0.023, 0.027, 0.086),
        (-0.245, 0.022, 0.026, 0.086),
        (-0.285, 0.019, 0.022, 0.088),
    ):
        ring = []
        for i in range(14):
            a = 2.0 * math.pi * i / 14
            ring.append((math.cos(a) * rx_w, y_pos, z_c + math.sin(a) * rz_h))
        hg_rings.append(ring)
    parts.append(make_lofted_profile("MP5_Handguard", hg_rings, closed_ends=True, mat="Zone_TacticalPolymer", end_bevel=0.002))
    parts.append(make_hs_box("MP5_Handstop", (0.016, 0.014, 0.020), (0.0, -0.278, 0.056), (0.28, 0.0, 0.0), bevel=0.0018, segments=1, mat="Zone_TacticalPolymer"))
    parts.extend(_make_picatinny_rail_strip("MP5_BotRail", -0.185, -0.258, 0.060, width_x=0.020, tooth_count=5, mat="Zone_AnodizedAlu"))
    # Compact right-side mini Picatinny rail (-X Blender = +X Unity) so TacLight/Laser clear underbarrel!
    parts.extend(_make_side_picatinny_rail_strip("MP5_RightRail", -0.027, -0.205, -0.265, 0.084, height_z=0.018, tooth_count=4, mat="Zone_AnodizedAlu"))

    # 7. Polymer Navy Lower Receiver, Ergonomic Pistol Grip, Trigger Guard, Selector & Curved Mag
    parts.append(make_hs_box("MP5_LowerRec", (0.032, 0.145, 0.036), (0.0, -0.030, 0.058), bevel=0.0030, segments=2, mat="Zone_TacticalPolymer"))
    # Lofted ergonomic pistol grip centered on (0,0,0) = Anchor_Grip_R!
    grip_rings = []
    for z_g, y_g, w_x, d_y in (
        (0.044, -0.006, 0.0155, 0.023),
        (0.015, 0.000, 0.0162, 0.025),
        (-0.020, 0.008, 0.0165, 0.026),
        (-0.056, 0.018, 0.0170, 0.027),
    ):
        ring = []
        for i in range(12):
            a = 2.0 * math.pi * i / 12
            ring.append((math.cos(a) * w_x, y_g + math.sin(a) * d_y, z_g))
        grip_rings.append(ring)
    parts.append(make_lofted_profile("MP5_PistolGrip", grip_rings, closed_ends=True, mat="Zone_GripRubber", end_bevel=0.0018))
    # Trigger guard + curved trigger + ambidextrous fire selector
    parts.append(make_hs_box("MP5_TrigGuardBot", (0.012, 0.044, 0.0055), (0.0, -0.046, 0.022), bevel=0.0010, segments=1, mat="Zone_TacticalPolymer"))
    parts.append(make_hs_box("MP5_TrigGuardFront", (0.012, 0.006, 0.024), (0.0, -0.066, 0.033), (-0.25, 0.0, 0.0), bevel=0.0010, segments=1, mat="Zone_TacticalPolymer"))
    parts.append(make_hs_box("MP5_Trigger", (0.0045, 0.006, 0.018), (0.0, -0.042, 0.034), (0.32, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_box("MP5_Selector", (0.006, 0.018, 0.007), (0.018, -0.012, 0.062), (0.20, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_DarkSteel"))

    # Magwell + Curved 30-rd 9mm Steel Magazine
    parts.append(make_hs_box("MP5_Magwell", (0.028, 0.042, 0.040), (0.0, -0.118, 0.056), (0.12, 0.0, 0.0), bevel=0.0022, segments=2, mat="Zone_DarkSteel"))
    mag_rings = []
    for k in range(7):
        t = k / 6.0
        mz = 0.046 - t * 0.165
        my = -0.118 - (t * t) * 0.036 - t * 0.008
        mw = 0.0108
        md = 0.0175
        ring = [
            (-mw, my - md, mz), (mw, my - md, mz),
            (mw, my + md, mz), (-mw, my + md, mz),
        ]
        mag_rings.append(ring)
    mp5_std_mag = make_lofted_profile("MP5_CurvedMag", mag_rings, closed_ends=True, mat="Zone_GunmetalSteel", end_bevel=0.0014)
    mp5_std_bp = make_hs_box("MP5_MagBaseplate", (0.024, 0.039, 0.008), (0.0, -0.163, -0.120), (0.34, 0.0, 0.0), bevel=0.0012, segments=1, mat="Zone_TacticalPolymer")
    tag_standard_mag([mp5_std_mag, mp5_std_bp])
    parts.append(mp5_std_mag)
    parts.append(mp5_std_bp)

    # 8. Telescoping A3 Collapsible Stock (chamfered endcap + slim dark-steel twin rails + rubber buttpad)
    parts.append(make_hs_box("MP5_StockEndcap", (0.040, 0.030, 0.048), (0.0, 0.092, 0.086), bevel=0.0038, segments=2, mat="Zone_DarkSteel"))
    for sx in (-1.0, 1.0):
        parts.append(make_hs_box(f"MP5_StockBar_{sx:+.0f}", (0.0042, 0.145, 0.0074), (sx * 0.0175, 0.165, 0.076), bevel=0.0008, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("MP5_Buttplate", (0.040, 0.022, 0.086), (0.0, 0.236, 0.052), (0.06, 0.0, 0.0), bevel=0.0045, segments=2, mat="Zone_GripRubber"))

    weapon_obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(weapon_obj, angle_deg=56.0, margin=0.014)

    anchors = {
        "Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0)),
        "Anchor_Grip_L": ((0.004, -0.225, 0.052), (0.0, 0.0, 0.0)),
        "Anchor_Muzzle": ((0.0, -0.375, bore_z), (0.0, 0.0, 0.0)),
        "Anchor_Optic": ((0.0, -0.055, rec_top_z + 0.006), (0.0, 0.0, 0.0)),
        "Anchor_IronSight": ((0.0, rs_y, fs_z), (0.0, 0.0, 0.0)),
        "Anchor_Mag": ((0.0, -0.118, 0.036), (0.0, 0.0, 0.0)),
        "Anchor_Rail": ((-0.027, -0.235, 0.084), (0.0, math.pi * 0.5, 0.0)),
        "Anchor_Underbarrel": ((0.0, -0.222, 0.0566), (0.0, 0.0, 0.0)),
        "Anchor_Stock": ((0.0, 0.177, 0.0953), (0.0, 0.0, 0.0)),
        "Anchor_Eject": ((-0.020, -0.064, 0.096), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(weapon_obj, anchors)
    print(f"[WEAPON V2 CORE] Built {weapon_obj.name} (MP5A3 Hard-Surface): {count_tris(weapon_obj)} tris, len=0.62m")
    return weapon_obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_shotgun_12g(weapon_entry):
    """
    High-detail Blender 5.0 Hard-Surface Remington 870 / Mossberg 590 Tactical 12G Pump-Action (WP_Shotgun12g):
      - Matches T_UI_Icon_Shotgun12g.png silhouette (0.96 m length, Blender -Y forward, +Z up)
      - Lofted ergonomic polymer semi-pistol stock + rubber recoil pad
      - Rounded-top machined steel receiver + recessed ejection port + steel bolt + top Picatinny rail
      - Heavy 18.5" 12G barrel + under-barrel tubular magazine + barrel clamp + ramped tritium front sight
      - Deep-ribbed polymer pump forend + dual steel action bars + bottom mini-rail
      - Origin (0,0,0) = Anchor_Grip_R (stock grip wrist), profile=0.5 everywhere.
    """
    clear_scene()
    parts = []
    rx = math.pi * 0.5

    # Coordinate frame: Anchor_Grip_R at (0,0,0); buttpad at Y=+0.305, muzzle at Y=-0.655 (total 0.96m!)
    bore_z = 0.078
    mag_tube_z = 0.048
    rec_top_z = 0.092

    # 1. Lofted Ergonomic Polymer Semi-Pistol Grip Stock + Rubber Recoil Pad
    stock_rings = []
    stock_profile = [
        (-0.042, 0.017, 0.024, 0.040),   # Receiver tang junction
        (-0.008, 0.016, 0.023, 0.016),   # Grip wrist (right at Anchor_Grip_R!)
        ( 0.028, 0.017, 0.028, 0.004),   # Semi-pistol comb flare
        ( 0.088, 0.018, 0.036, 0.010),   # Mid stock
        ( 0.185, 0.020, 0.048, 0.002),   # Rear stock swell
        ( 0.280, 0.021, 0.058, -0.008),  # Butt junction
    ]
    for y_p, rx_w, rz_h, z_c in stock_profile:
        ring = []
        for i in range(14):
            a = 2.0 * math.pi * i / 14
            ring.append((math.cos(a) * rx_w, y_p, z_c + math.sin(a) * rz_h))
        stock_rings.append(ring)
    parts.append(make_lofted_profile("SG_Stock", stock_rings, closed_ends=True, mat="Zone_TacticalPolymer", end_bevel=0.0022))
    parts.append(make_hs_box("SG_RecoilPad", (0.042, 0.024, 0.118), (0.0, 0.294, -0.008), (0.06, 0.0, 0.0), bevel=0.0050, segments=2, mat="Zone_GripRubber"))

    # 2. Machined Rounded-Top Steel Receiver (Y=-0.035 to Y=-0.245)
    rec_rings = []
    for y_r in (-0.035, -0.052, -0.228, -0.245):
        s = 0.94 if y_r in (-0.035, -0.245) else 1.0
        ring = [
            (-0.019 * s, y_r, 0.026), ( 0.019 * s, y_r, 0.026),
            ( 0.020 * s, y_r, 0.072), ( 0.015 * s, y_r, 0.088),
            ( 0.000,     y_r, rec_top_z),
            (-0.015 * s, y_r, 0.088), (-0.020 * s, y_r, 0.072),
        ]
        rec_rings.append(ring)
    parts.append(make_lofted_profile("SG_Receiver", rec_rings, closed_ends=True, mat="Zone_DarkSteel", end_bevel=0.0018))
    # Ejection port & gleaming steel bolt on right (-X Blender) + bottom shell carrier
    parts.append(make_hs_box("SG_EjectBolt", (0.0045, 0.074, 0.020), (-0.0195, -0.148, 0.070), bevel=0.0012, segments=1, mat="Zone_HonedSteel"))
    parts.append(make_hs_box("SG_LoadingGate", (0.022, 0.076, 0.005), (0.0, -0.145, 0.025), bevel=0.0010, segments=1, mat="Zone_GunmetalSteel"))
    # Trigger guard + curved trigger
    parts.append(make_hs_box("SG_TrigGuard", (0.014, 0.054, 0.024), (0.0, -0.064, 0.014), bevel=0.0020, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("SG_Trigger", (0.0045, 0.006, 0.018), (0.0, -0.058, 0.015), (0.30, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_GunmetalSteel"))

    # 3. Low-profile Top Picatinny Rail on Receiver + Ghost-Ring Rear Sight
    parts.extend(_make_picatinny_rail_strip("SG_TopRail", -0.062, -0.222, rec_top_z + 0.006, width_x=0.021, tooth_count=10, mat="Zone_AnodizedAlu"))
    parts.append(make_hs_box("SG_RearSight", (0.016, 0.012, 0.010), (0.0, -0.052, rec_top_z + 0.009), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))

    # 4. Heavy 12-Gauge Cylindrical Barrel + Bore + Under-Barrel Tubular Magazine + Barrel Clamp
    parts.append(make_hs_cylinder("SG_Barrel", 0.0118, 0.0126, 0.420, 18, (0.0, -0.448, bore_z), (rx, 0.0, 0.0), bevel=0.0008, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("SG_Bore", 0.0092, 0.0092, 0.012, 14, (0.0, -0.654, bore_z), (rx, 0.0, 0.0), bevel=0.0, mat="Zone_BoreDark"))
    parts.append(make_hs_cylinder("SG_MagTube", 0.0128, 0.0128, 0.395, 16, (0.0, -0.436, mag_tube_z), (rx, 0.0, 0.0), bevel=0.0008, mat="Zone_GunmetalSteel"))
    sg_std_cap = make_hs_cylinder("SG_MagCap", 0.0144, 0.0138, 0.022, 16, (0.0, -0.638, mag_tube_z), (rx, 0.0, 0.0), bevel=0.0014, mat="Zone_DarkSteel")
    tag_standard_mag([sg_std_cap])
    parts.append(sg_std_cap)
    # Barrel-to-Mag Clamp Band + Elevated Ghost-Ring Rear + Ramped Tritium Front Sight (clear over TopRail!)
    parts.append(make_hs_box("SG_BarrelClamp", (0.026, 0.020, 0.052), (0.0, -0.614, 0.063), bevel=0.0018, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("SG_FrontSightRamp", (0.0075, 0.026, 0.022), (0.0, -0.632, bore_z + 0.021), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("SG_FrontDot", (0.0034, 0.0024, 0.0034), (0.0, -0.619, rec_top_z + 0.015), bevel=0.0, segments=1, mat="Zone_TritiumGreen"))

    # 5. Deeply Ribbed Tactical Polymer Pump Forend + Dual Action Bars + Bottom Accessory Rail
    pump_y0, pump_y1 = -0.345, -0.535
    pump_mid = 0.5 * (pump_y0 + pump_y1)
    parts.append(make_hs_cylinder("SG_PumpCore", 0.0215, 0.0225, abs(pump_y1 - pump_y0), 16, (0.0, pump_mid, mag_tube_z + 0.004), (rx, 0.0, 0.0), bevel=0.0022, mat="Zone_TacticalPolymer"))
    for i in range(13):
        ry = pump_y0 - 0.014 - i * 0.0135
        parts.append(make_hs_cylinder(f"SG_PumpRib_{i}", 0.0240, 0.0240, 0.0062, 14, (0.0, ry, mag_tube_z + 0.004), (rx, 0.0, 0.0), bevel=0.0008, mat="Zone_GripRubber"))
    # Dual steel pump action bars connecting forend to receiver
    for sx in (-1.0, 1.0):
        parts.append(make_hs_box(f"SG_ActionBar_{sx:+.0f}", (0.0038, 0.135, 0.0085), (sx * 0.016, -0.295, mag_tube_z + 0.004), bevel=0.0006, segments=1, mat="Zone_GunmetalSteel"))
    # Bottom rail beneath pump forend (VerticalGrip/Bipod) + compact right-side clamp rail (TacLight/Laser)
    parts.extend(_make_picatinny_rail_strip("SG_PumpBotRail", -0.402, -0.478, mag_tube_z - 0.018, width_x=0.020, tooth_count=5, mat="Zone_AnodizedAlu"))
    parts.extend(_make_picatinny_rail_strip("SG_BotRail", -0.555, -0.618, mag_tube_z - 0.014, width_x=0.020, tooth_count=4, mat="Zone_AnodizedAlu"))
    parts.extend(_make_side_picatinny_rail_strip("SG_RightRail", -0.020, -0.574, -0.626, 0.063, height_z=0.018, tooth_count=3, mat="Zone_AnodizedAlu"))

    weapon_obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(weapon_obj, angle_deg=56.0, margin=0.014)

    anchors = {
        "Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0)),
        "Anchor_Grip_L": ((0.004, pump_mid, mag_tube_z - 0.022), (0.0, 0.0, 0.0)),
        "Anchor_Muzzle": ((0.0, -0.658, bore_z), (0.0, 0.0, 0.0)),
        "Anchor_Optic": ((0.0, -0.140, rec_top_z + 0.006), (0.0, 0.0, 0.0)),
        "Anchor_IronSight": ((0.0, -0.052, rec_top_z + 0.015), (0.0, 0.0, 0.0)),
        # Shotgun 12G uses a tubular magazine UNDER the barrel — Anchor_Mag sits at the front end of SG_MagTube!
        "Anchor_Mag": ((0.0, -0.6335, mag_tube_z), (0.0, 0.0, 0.0)),
        "Anchor_Rail": ((-0.020, -0.600, 0.063), (0.0, math.pi * 0.5, 0.0)),
        "Anchor_Underbarrel": ((0.0, pump_mid, 0.0266), (0.0, 0.0, 0.0)),
        "Anchor_Stock": ((0.0, 0.236, 0.0515), (0.0, 0.0, 0.0)),
        "Anchor_Eject": ((-0.022, -0.148, 0.070), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(weapon_obj, anchors)
    print(f"[WEAPON V2 CORE] Built {weapon_obj.name} (12G Pump Hard-Surface): {count_tris(weapon_obj)} tris, len=0.96m")
    return weapon_obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_combat_knife(weapon_entry):
    """
    High-detail Blender 5.0 Hard-Surface Full-Tang Tactical Clip-Point Combat Knife (WP_CombatKnife):
      - Matches T_UI_Icon_CombatKnife.png (0.31 m total length, +Z blade UP, -Y cutting edge FORWARD!)
      - Lofted clip-point blade (dark coated steel flats + gleaming honed steel cutting edge)
      - Machined fuller blood-groove on both cheeks + spine thumb jimping
      - Contoured double steel crossguard + ribbed oval G10/rubber handle with hex tang bolts + steel pommel
      - Origin (0,0,0) = Anchor_Grip_R (handle center), profile=0.5 everywhere.
    """
    clear_scene()
    parts = []

    # Coordinate frame: Origin (0,0,0) = handle center; pommel Z = -0.074; guard Z = +0.066; blade tip Z = +0.236 (total 0.310 m!)
    # Cutting edge faces -Y (Unity +Z Forward!), spine faces +Y!

    # 1. Ergonomic Ribbed Oval Handle (Z = -0.062 to +0.060)
    handle_rings = []
    for z_h, rx_w, ry_d in (
        (-0.062, 0.0125, 0.0168),
        (-0.048, 0.0110, 0.0148),
        (-0.018, 0.0128, 0.0164),
        ( 0.018, 0.0128, 0.0164),
        ( 0.046, 0.0112, 0.0150),
        ( 0.060, 0.0126, 0.0172),
    ):
        ring = []
        for i in range(16):
            a = 2.0 * math.pi * i / 16
            ring.append((math.cos(a) * rx_w, math.sin(a) * ry_d, z_h))
        handle_rings.append(ring)
    parts.append(make_lofted_profile("Knife_Handle", handle_rings, closed_ends=True, mat="Zone_TacticalPolymer", end_bevel=0.0014))

    # 5 circumferential rubber grip ribs around handle core
    for idx in range(5):
        rz = -0.036 + idx * 0.018
        rib_rings = []
        for dz, sc in ((-0.0042, 0.96), (0.0, 1.09), (0.0042, 0.96)):
            ring = []
            for i in range(16):
                a = 2.0 * math.pi * i / 16
                ring.append((math.cos(a) * 0.0128 * sc, math.sin(a) * 0.0165 * sc, rz + dz))
            rib_rings.append(ring)
        parts.append(make_lofted_profile(f"Knife_GripRib_{idx}", rib_rings, closed_ends=True, mat="Zone_GripRubber", end_bevel=0.0))

    # Recessed hex tang bolts on both grip bolsters
    for bz in (-0.048, 0.048):
        parts.append(make_hs_cylinder(f"Knife_Bolt_{bz:+.3f}", 0.0032, 0.0032, 0.0255, 8, (0.0, 0.0, bz), (0.0, math.pi * 0.5, 0.0), bevel=0.0005, mat="Zone_GunmetalSteel"))

    # 2. Steel Pommel Cap + Lanyard Lug (Z = -0.074 to -0.060)
    parts.append(make_hs_box("Knife_Pommel", (0.024, 0.032, 0.014), (0.0, 0.0, -0.067), bevel=0.0022, segments=2, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("Knife_LanyardLug", (0.010, 0.012, 0.009), (0.0, 0.015, -0.072), bevel=0.0014, segments=1, mat="Zone_GunmetalSteel"))

    # 3. Symmetrical Contoured Steel Double Crossguard (Z = +0.060 to +0.070)
    parts.append(make_hs_box("Knife_Guard", (0.024, 0.068, 0.0085), (0.0, 0.0, 0.0645), bevel=0.0018, segments=2, mat="Zone_DarkSteel"))

    # 4. Clip-Point Full-Tang Blade: Dark Steel Blade Body + Gleaming Honed Cutting Edge
    # Loft cross-section from ricasso (Z=0.069) -> belly sweep -> clip-point tip (Z=0.236)
    blade_specs = [
        # (z, y_edge(-Y), y_spine(+Y), half_thick_spine, y_bevel_line)
        (0.069, -0.0165,  0.0165, 0.0034, -0.0105),
        (0.088, -0.0178,  0.0165, 0.0034, -0.0100),
        (0.130, -0.0185,  0.0162, 0.0033, -0.0102),
        (0.172, -0.0175,  0.0152, 0.0030, -0.0095),
        (0.200, -0.0125,  0.0075, 0.0022, -0.0062),   # Clip-point swedge drop!
        (0.222, -0.0052,  0.0028, 0.0012, -0.0024),
        (0.236, -0.0005,  0.0008, 0.0004, -0.0002),   # Razor point
    ]
    # Main dark blade flats (spine -> bevel shoulder)
    flat_rings = []
    edge_rings = []
    for z_b, ye, ys, ht, y_bev in blade_specs:
        # 6-point hexagonal spine-to-bevel cross-section
        flat_rings.append([
            (-ht * 0.72, ys, z_b), (ht * 0.72, ys, z_b),
            (ht, y_bev, z_b), (ht * 0.55, ye * 0.86 + y_bev * 0.14, z_b),
            (-ht * 0.55, ye * 0.86 + y_bev * 0.14, z_b), (-ht, y_bev, z_b),
        ])
        # Gleaming honed steel cutting edge wedge (bevel shoulder -> razor edge)
        edge_rings.append([
            (-ht * 0.92, y_bev + 0.0008, z_b), (ht * 0.92, y_bev + 0.0008, z_b),
            (0.00035, ye, z_b), (-0.00035, ye, z_b),
        ])
    parts.append(make_lofted_profile("Knife_BladeBody", flat_rings, closed_ends=True, mat="Zone_DarkSteel", end_bevel=0.0))
    parts.append(make_lofted_profile("Knife_HonedEdge", edge_rings, closed_ends=True, mat="Zone_HonedSteel", end_bevel=0.0))

    # Raised fuller groove borders + spine thumb jimping notches
    for sx in (-1.0, 1.0):
        parts.append(make_hs_box(f"Knife_Fuller_{sx:+.0f}", (0.0012, 0.0048, 0.078), (sx * 0.0030, 0.0055, 0.128), bevel=0.0005, segments=1, mat="Zone_GunmetalSteel"))
    for j in range(6):
        parts.append(make_hs_box(f"Knife_Jimp_{j}", (0.0052, 0.0022, 0.0026), (0.0, 0.0172, 0.078 + j * 0.0052), bevel=0.0004, segments=1, mat="Zone_DarkSteel"))

    weapon_obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(weapon_obj, angle_deg=56.0, margin=0.014)

    anchors = {
        "Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(weapon_obj, anchors)
    print(f"[WEAPON V2 CORE] Built {weapon_obj.name} (Clip-Point Hard-Surface): {count_tris(weapon_obj)} tris, len=0.31m")
    return weapon_obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_crowbar(weapon_entry):
    """
    High-detail Blender 5.0 Hard-Surface Forged Octagonal Gooseneck Crowbar (WP_Crowbar):
      - Matches T_UI_Icon_Crowbar.png (0.72 m length, +Z gooseneck hook UP, claw curves toward -Y = Unity +Z Forward!)
      - Continuous spline-lofted 8-sided forged steel shaft (zero seams or box joints!)
      - Weathered fire-red enamel mid-shaft + wrapped black ribbed grip tape around Anchor_Grip_R
      - Forged bare-steel curved gooseneck + split beveled V-notch nail-puller claw + tapered flat chisel end
      - Origin (0,0,0) = Anchor_Grip_R (wrapped handle center), profile=0.5 everywhere.
    """
    clear_scene()
    parts = []

    # Coordinate frame: Anchor_Grip_R at (0,0,0); chisel tip at Z = -0.265; gooseneck apex at Z = +0.455 (total 0.720 m!)
    def build_oct_spline_section(name, centerline_pts, mat):
        """Sweeps a clean 8-sided octagonal cross-section smoothly along centerline_pts [(y, z, rx, ry), ...]."""
        rings = []
        n = len(centerline_pts)
        for idx, (cy, cz, rx_w, ry_d) in enumerate(centerline_pts):
            # Tangent in YZ plane
            if idx == 0:
                ty, tz = centerline_pts[1][0] - cy, centerline_pts[1][1] - cz
            elif idx == n - 1:
                ty, tz = cy - centerline_pts[idx - 1][0], cz - centerline_pts[idx - 1][1]
            else:
                ty = centerline_pts[idx + 1][0] - centerline_pts[idx - 1][0]
                tz = centerline_pts[idx + 1][1] - centerline_pts[idx - 1][1]
            tl = math.hypot(ty, tz) or 1.0
            ty /= tl
            tz /= tl
            # Normal in YZ plane perpendicular to tangent
            ny, nz = tz, -ty
            ring = []
            for k in range(8):
                a = 2.0 * math.pi * k / 8 + math.pi / 8.0
                px = math.cos(a) * rx_w
                pn = math.sin(a) * ry_d
                ring.append((px, cy + ny * pn, cz + nz * pn))
            rings.append(ring)
        return make_lofted_profile(name, rings, closed_ends=True, mat=mat, end_bevel=0.0010)

    # 1. Bottom Tapered Flat Chisel Pry End (gleaming scraped steel, Z = -0.265 to -0.175)
    chisel_pts = [
        ( 0.032, -0.265, 0.0155, 0.0022),  # Sharp wide flat chisel edge
        ( 0.022, -0.242, 0.0148, 0.0048),
        ( 0.010, -0.212, 0.0125, 0.0082),
        ( 0.002, -0.175, 0.0106, 0.0106),
    ]
    parts.append(build_oct_spline_section("Crowbar_ChiselEnd", chisel_pts, "Zone_HonedSteel"))

    # 2. Main Forged 8-Sided Weathered Red-Enamel Shaft (Z = -0.178 to +0.340)
    shaft_pts = [
        ( 0.002, -0.178, 0.0106, 0.0106),
        ( 0.000, -0.110, 0.0106, 0.0106),
        ( 0.000,  0.000, 0.0106, 0.0106),
        ( 0.000,  0.145, 0.0106, 0.0106),
        ( 0.000,  0.265, 0.0106, 0.0106),
        (-0.004,  0.340, 0.0110, 0.0106),
    ]
    parts.append(build_oct_spline_section("Crowbar_RedShaft", shaft_pts, "Zone_FireAxeRed"))

    # 3. Continuous Curved Gooseneck Hook (bare worn forged steel curving smoothly toward -Y!)
    # Parametric arc from (y=-0.004, z=0.338) -> apex (y=-0.056, z=0.452) -> claw neck (y=-0.118, z=0.374)
    hook_pts = []
    arc_steps = 11
    for i in range(arc_steps):
        t = i / float(arc_steps - 1)
        # Smooth gooseneck sweep: angle from 0° (vertical +Z) through 90° (apex -Y) to 155° (angled claw down-forward)
        ang = t * math.radians(152.0)
        rad = 0.058
        cy = -0.060 + math.cos(ang) * rad
        cz =  0.392 + math.sin(ang) * rad
        if i == 0:
            cy, cz = -0.004, 0.338
        elif i == 1:
            cy, cz = -0.006, 0.372
        rx_w = 0.0110 + t * 0.0045     # Widens gradually into the forged claw paddle
        ry_d = 0.0106 - t * 0.0038     # Flattens into beveled claw thickness
        hook_pts.append((cy, cz, rx_w, ry_d))
    parts.append(build_oct_spline_section("Crowbar_Gooseneck", hook_pts, "Zone_GunmetalSteel"))

    # 4. Split Beveled V-Notch Nail-Puller Claw (two separate honed prongs extending from hook tip!)
    tip_y, tip_z = hook_pts[-1][0], hook_pts[-1][1]
    dir_y, dir_z = -0.48, -0.88   # Claw tip direction continuing the 152° gooseneck bend
    norm_y, norm_z = dir_z, -dir_y
    for sx in (-1.0, 1.0):
        prong_rings = []
        for s_dist, x_in, x_out, half_th in (
            (0.000, 0.0022, 0.0155, 0.0066),
            (0.022, 0.0032, 0.0158, 0.0046),
            (0.044, 0.0042, 0.0142, 0.0018),
        ):
            py = tip_y + dir_y * s_dist
            pz = tip_z + dir_z * s_dist
            xi = sx * x_in
            xo = sx * x_out
            x_min, x_max = min(xi, xo), max(xi, xo)
            prong_rings.append([
                (x_min, py - norm_y * half_th, pz - norm_z * half_th),
                (x_max, py - norm_y * half_th, pz - norm_z * half_th),
                (x_max, py + norm_y * half_th, pz + norm_z * half_th),
                (x_min, py + norm_y * half_th, pz + norm_z * half_th),
            ])
        parts.append(make_lofted_profile(f"Crowbar_ClawProng_{sx:+.0f}", prong_rings, closed_ends=True, mat="Zone_HonedSteel", end_bevel=0.0006))

    # 5. Wrapped Matte Black Ribbed Grip Tape around Handle Zone (Z = -0.095 to +0.095, +12% radial clearance)
    tape_rings = []
    for k in range(17):
        tz = -0.095 + k * (0.190 / 16.0)
        # Alternating wrap ridge height for authentic layered grip tape silhouette
        rad = 0.0124 + (0.0010 if (k % 2 == 1) else 0.0)
        ring = []
        for i in range(12):
            a = 2.0 * math.pi * i / 12
            ring.append((math.cos(a) * rad, math.sin(a) * rad, tz))
        tape_rings.append(ring)
    parts.append(make_lofted_profile("Crowbar_GripTape", tape_rings, closed_ends=True, mat="Zone_GripRubber", end_bevel=0.0008))

    weapon_obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(weapon_obj, angle_deg=56.0, margin=0.014)

    anchors = {
        "Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(weapon_obj, anchors)
    print(f"[WEAPON V2 CORE] Built {weapon_obj.name} (Octagonal Gooseneck Hard-Surface): {count_tris(weapon_obj)} tris, len=0.72m")
    return weapon_obj, anchor_objs, [], {"preserve_existing_uv": False}


# ---------------------------------------------------------------------------
# 5. EXPANSION WEAPONS (5 Melee + SKS 7.62 + AWP .308)
# ---------------------------------------------------------------------------

def build_police_baton(weapon_entry):
    """Tactical Steel Police Baton (WP_PoliceBaton, 0.58m, +Z shaft up, Origin = Anchor_Grip_R)."""
    clear_scene()
    parts = []
    # Total Z: -0.110 (steel pommel end) -> +0.470 (beveled tip) = 0.580m
    # 1. Brushed steel flared pommel cap + neck groove
    parts.append(make_hs_cylinder("Baton_PommelBase", 0.0175, 0.0195, 0.014, 20, (0, 0, -0.103), bevel=0.0022, bevel_segments=2, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("Baton_PommelCollar", 0.0190, 0.0168, 0.012, 20, (0, 0, -0.091), bevel=0.0012, mat="Zone_DarkSteel"))

    # 2. Contoured ribbed rubber grip sleeve (-0.086 -> +0.086)
    grip_rings = []
    n_seg = 16
    for zg, rad in [
        (-0.086, 0.0154), (-0.060, 0.0166), (-0.010, 0.0176),
        (0.040, 0.0170), (0.086, 0.0158),
    ]:
        grip_rings.append([(math.cos(2 * math.pi * i / n_seg) * rad, math.sin(2 * math.pi * i / n_seg) * rad, zg) for i in range(n_seg)])
    parts.append(make_lofted_profile("Baton_GripCore", grip_rings, closed_ends=True, mat="Zone_GripRubber", end_bevel=0.0010))
    for idx in range(13):
        rz = -0.074 + idx * 0.0122
        t = (rz + 0.086) / 0.172
        rad = 0.0168 + 0.0019 * math.sin(t * math.pi)
        parts.append(make_hs_cylinder(f"Baton_GripRib_{idx}", rad, rad, 0.0062, 12, (0, 0, rz), bevel=0.0, mat="Zone_TacticalPolymer"))

    # 3. Iconic flanged round steel handguard ring/disc (+0.086 -> +0.106)
    parts.append(make_hs_cylinder("Baton_GuardRear", 0.0195, 0.0225, 0.006, 16, (0, 0, 0.089), bevel=0.0010, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("Baton_GuardDisc", 0.0345, 0.0345, 0.0085, 22, (0, 0, 0.096), bevel=0.0020, bevel_segments=2, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("Baton_GuardFront", 0.0225, 0.0185, 0.007, 16, (0, 0, 0.103), bevel=0.0010, mat="Zone_DarkSteel"))

    # 4. Matte tactical steel shaft with subtle taper + locking collar + domed impact tip
    parts.append(make_hs_cylinder("Baton_LockCollar", 0.0164, 0.0156, 0.016, 16, (0, 0, 0.114), bevel=0.0010, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("Baton_ShaftMain", 0.0146, 0.0130, 0.332, 18, (0, 0, 0.288), bevel=0.0010, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("Baton_TipBand", 0.0134, 0.0132, 0.010, 18, (0, 0, 0.452), bevel=0.0008, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("Baton_TipDome", 0.0130, 0.0068, 0.015, 18, (0, 0, 0.4625), bevel=0.0024, bevel_segments=2, mat="Zone_GunmetalSteel"))

    obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.014)
    anchors = {"Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0))}
    anchor_objs = create_anchor_empties(obj, anchors)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris, len=0.58m")
    return obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_machete(weapon_entry):
    """Full-Tang Tactical Bush Machete (WP_Machete, 0.56m, +Z blade up, -Y edge forward)."""
    clear_scene()
    parts = []
    # Total Z: -0.085 (pommel butt) -> +0.475 (tip) = 0.560m
    # 1. Full-tang exposed steel core through entire handle (-0.084 -> +0.095)
    tang_stations = [
        (-0.084,  0.004, 0.022),
        (-0.064, -0.014, 0.024),
        (-0.025, -0.017, 0.019),
        ( 0.032, -0.016, 0.019),
        ( 0.072, -0.019, 0.020),
        ( 0.092, -0.034, 0.020),  # Lower finger-guard choil hook!
        ( 0.105, -0.018, 0.020),
    ]
    tang_rings = []
    for zt, ye, ys in tang_stations:
        tang_rings.append([(-0.0034, ye, zt), (0.0034, ye, zt), (0.0034, ys, zt), (-0.0034, ys, zt)])
    parts.append(make_lofted_profile("Mac_FullTang", tang_rings, closed_ends=True, mat="Zone_DarkSteel", end_bevel=0.0008))

    # 2. Two-tone grip scales matching ref_weapons_melee_5.jpg: black rear butt + warm wood mid-scale + front finger bolster
    rear_scale_stations = [
        (-0.080,  0.002, 0.022),
        (-0.060, -0.013, 0.023),
        (-0.036, -0.016, 0.019),
    ]
    wood_scale_stations = [
        (-0.035, -0.0155, 0.0185),
        ( 0.005, -0.0155, 0.0180),
        ( 0.056, -0.0170, 0.0192),
        ( 0.080, -0.0220, 0.0195),
        ( 0.089, -0.0315, 0.0190),
    ]
    for sx in (-1.0, 1.0):
        x_in, x_out = sx * 0.0035, sx * 0.0118
        for sname, sts, smat in (("RearScale", rear_scale_stations, "Zone_GripRubber"), ("WoodScale", wood_scale_stations, "Zone_HickoryWood")):
            rings = []
            for zs, ye, ys in sts:
                ym = 0.5 * (ye + ys)
                xr_min, xr_max = min(x_in, x_out), max(x_in, x_out)
                if sx > 0:
                    rings.append([(xr_min, ye, zs), (xr_max, ye + 0.003, zs), (xr_max, ym, zs), (xr_max, ys - 0.003, zs), (xr_min, ys, zs)])
                else:
                    rings.append([(xr_max, ye, zs), (xr_min, ye + 0.003, zs), (xr_min, ym, zs), (xr_min, ys - 0.003, zs), (xr_max, ys, zs)])
            parts.append(make_lofted_profile(f"Mac_{sname}_{sx:+.0f}", rings, closed_ends=True, mat=smat, end_bevel=0.0018))

    # 3 recessed Allen tang bolts + hollow lanyard hole rim at pommel
    for bz, by in ((-0.056, 0.005), (-0.006, 0.002), (0.050, 0.002)):
        parts.append(make_hs_cylinder(f"Mac_Bolt_{bz:+.3f}", 0.0038, 0.0038, 0.0258, 8, (0, by, bz), (0, math.pi * 0.5, 0), bevel=0.0005, mat="Zone_GunmetalSteel"))
    # Hollow pommel lanyard ring accent
    parts.append(make_hs_cylinder("Mac_LanyardRing", 0.0046, 0.0046, 0.0095, 10, (0, 0.012, -0.072), (0, math.pi * 0.5, 0), bevel=0.0006, mat="Zone_BoreDark"))

    # 3. Broad Dark Forged Machete Blade + Bright Dual-Beveled Honed Cutting Edge (-Y)
    blade_specs = [
        # (z, y_edge(-Y), y_spine(+Y), half_thick_spine, y_bevel_shoulder)
        (0.102, -0.0215, 0.0200, 0.0030, -0.0135),
        (0.165, -0.0255, 0.0215, 0.0030, -0.0155),
        (0.245, -0.0295, 0.0225, 0.0029, -0.0180),
        (0.325, -0.0335, 0.0225, 0.0027, -0.0205),
        (0.388, -0.0345, 0.0215, 0.0025, -0.0205),
        (0.432, -0.0275, 0.0185, 0.0021, -0.0155),
        (0.460, -0.0130, 0.0138, 0.0014, -0.0055),
        (0.475,  0.0085, 0.0105, 0.0006,  0.0088),
    ]
    flat_rings, edge_rings = [], []
    for zb, ye, ys, ht, y_bev in blade_specs:
        flat_rings.append([
            (-ht * 0.78, ys, zb), (ht * 0.78, ys, zb),
            (ht, y_bev, zb), (ht * 0.58, ye * 0.85 + y_bev * 0.15, zb),
            (-ht * 0.58, ye * 0.85 + y_bev * 0.15, zb), (-ht, y_bev, zb),
        ])
        edge_rings.append([
            (-ht * 0.94, y_bev + 0.0010, zb), (ht * 0.94, y_bev + 0.0010, zb),
            (0.00035, ye, zb), (-0.00035, ye, zb),
        ])
    parts.append(make_lofted_profile("Mac_BladeForged", flat_rings, closed_ends=True, mat="Zone_ForgedBladeDark", end_bevel=0.0))
    parts.append(make_lofted_profile("Mac_BladeHonedEdge", edge_rings, closed_ends=True, mat="Zone_HonedSteel", end_bevel=0.0))

    # Crisp fuller stamp rib along blade spine
    for sx in (-1.0, 1.0):
        parts.append(make_hs_box(f"Mac_SpineBevel_{sx:+.0f}", (0.0009, 0.0055, 0.255), (sx * 0.0027, 0.013, 0.245), bevel=0.0003, segments=1, mat="Zone_DarkSteel"))

    obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.014)
    anchors = {"Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0))}
    anchor_objs = create_anchor_empties(obj, anchors)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris, len=0.56m")
    return obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_pipe_wrench(weapon_entry):
    """Heavy Cast-Iron Red Pipe Wrench (WP_PipeWrench, 0.48m, +Z jaws up, -Y jaw mouth forward)."""
    clear_scene()
    parts = []
    # Total Z: -0.165 (hanging eye tip) -> +0.315 (top of curved upper hook jaw) = 0.480m
    # 1. Heavy Red Cast-Iron I-Beam Handle (-0.130 -> +0.165)
    parts.append(make_hs_box("PW_HandleWeb", (0.0095, 0.024, 0.295), (0.0, 0.002, 0.018), bevel=0.0014, segments=1, mat="Zone_FireAxeRed"))
    parts.append(make_hs_box("PW_FlangeFront", (0.022, 0.011, 0.300), (0.0, -0.012, 0.020), bevel=0.0022, segments=2, mat="Zone_FireAxeRed"))
    parts.append(make_hs_box("PW_FlangeBack", (0.022, 0.011, 0.300), (0.0, 0.016, 0.020), bevel=0.0022, segments=2, mat="Zone_FireAxeRed"))
    # Hollow hanging eye loop at bottom of handle (-0.165 -> -0.125)
    for sx_y in (-0.012, 0.014):
        parts.append(make_hs_box(f"PW_EyeSide_{sx_y:+.3f}", (0.020, 0.009, 0.036), (0.0, sx_y, -0.140), bevel=0.0018, segments=1, mat="Zone_FireAxeRed"))
    parts.append(make_hs_box("PW_EyeEnd", (0.020, 0.034, 0.012), (0.0, 0.001, -0.159), bevel=0.0026, segments=2, mat="Zone_FireAxeRed"))

    # 2. Massive Cast-Iron Red Jaw Housing / Frame (+0.150 -> +0.268) with open slot window for adjusting nut!
    parts.append(make_hs_box("PW_HouseNeck", (0.030, 0.048, 0.026), (0.0, -0.004, 0.162), bevel=0.0028, segments=2, mat="Zone_FireAxeRed"))
    parts.append(make_hs_box("PW_HouseFront", (0.032, 0.024, 0.088), (0.0, -0.024, 0.214), bevel=0.0026, segments=2, mat="Zone_FireAxeRed"))
    parts.append(make_hs_box("PW_HouseBack", (0.030, 0.020, 0.082), (0.0, 0.022, 0.210), bevel=0.0024, segments=2, mat="Zone_FireAxeRed"))
    parts.append(make_hs_box("PW_HouseTopBridge", (0.033, 0.068, 0.022), (0.0, -0.002, 0.260), bevel=0.0028, segments=2, mat="Zone_FireAxeRed"))
    # Side rivets & pivot pin on jaw housing
    for pz in (0.172, 0.256):
        parts.append(make_hs_cylinder(f"PW_Pin_{pz:.3f}", 0.0052, 0.0052, 0.036, 10, (0, -0.024, pz), (0, math.pi * 0.5, 0), bevel=0.0008, mat="Zone_GunmetalSteel"))

    # 3. Knurled Steel Adjusting Ring Nut (prominent in housing window around z=0.212!)
    parts.append(make_hs_cylinder("PW_AdjNutCore", 0.0205, 0.0205, 0.026, 18, (0, 0.000, 0.212), bevel=0.0014, mat="Zone_GunmetalSteel"))
    for i in range(14):
        ang = 2.0 * math.pi * i / 14
        parts.append(make_hs_box(
            f"PW_NutKnurl_{i}",
            (0.0034, 0.0034, 0.023),
            (math.cos(ang) * 0.0212, math.sin(ang) * 0.0212, 0.212),
            (0.0, 0.0, ang),
            bevel=0.0005, segments=1, mat="Zone_DarkSteel",
        ))

    # 4. Adjustable Forged Steel Upper Hook Jaw (threaded shank + curved L-hook + sharp teeth!)
    parts.append(make_hs_box("PW_HookShank", (0.022, 0.026, 0.168), (0.0, 0.000, 0.228), bevel=0.0018, segments=1, mat="Zone_GunmetalSteel"))
    # Thread serrations along rear (+Y) & bottom of upper jaw shank
    for t_idx in range(10):
        tz = 0.148 + t_idx * 0.0115
        if 0.194 <= tz <= 0.230:
            continue
        parts.append(make_hs_box(f"PW_Thread_{t_idx}", (0.023, 0.0045, 0.0042), (0, 0.0135, tz), bevel=0.0005, segments=1, mat="Zone_DarkSteel"))

    # Curved 90-degree forged upper L-hook swept cleanly along perpendicular YZ spline normals (zero twist!)
    hook_pts = [
        ( 0.000, 0.278, 0.0115, 0.0135),
        (-0.008, 0.296, 0.0115, 0.0135),
        (-0.032, 0.305, 0.0115, 0.0132),
        (-0.064, 0.302, 0.0115, 0.0128),
        (-0.090, 0.286, 0.0115, 0.0122),
        (-0.098, 0.260, 0.0115, 0.0118),
        (-0.094, 0.228, 0.0112, 0.0115),
    ]
    hook_rings = []
    n_hk = len(hook_pts)
    for idx, (cy, cz, hx, hn) in enumerate(hook_pts):
        if idx == 0:
            ty, tz = hook_pts[1][0] - cy, hook_pts[1][1] - cz
        elif idx == n_hk - 1:
            ty, tz = cy - hook_pts[idx - 1][0], cz - hook_pts[idx - 1][1]
        else:
            ty = hook_pts[idx + 1][0] - hook_pts[idx - 1][0]
            tz = hook_pts[idx + 1][1] - hook_pts[idx - 1][1]
        tl = math.hypot(ty, tz) or 1.0
        ty /= tl
        tz /= tl
        ny, nz = tz, -ty
        # Chamfered octagonal forged jaw cross-section
        hook_rings.append([
            (-hx * 0.82, cy - ny * hn, cz - nz * hn),
            ( hx * 0.82, cy - ny * hn, cz - nz * hn),
            ( hx,        cy - ny * hn * 0.65, cz - nz * hn * 0.65),
            ( hx,        cy + ny * hn * 0.65, cz + nz * hn * 0.65),
            ( hx * 0.82, cy + ny * hn, cz + nz * hn),
            (-hx * 0.82, cy + ny * hn, cz + nz * hn),
            (-hx,        cy + ny * hn * 0.65, cz + nz * hn * 0.65),
            (-hx,        cy - ny * hn * 0.65, cz - nz * hn * 0.65),
        ])
    parts.append(make_lofted_profile("PW_UpperHookJaw", hook_rings, closed_ends=True, mat="Zone_GunmetalSteel", end_bevel=0.0014))
    # 7 angled honed gripping teeth seated directly into the inner (+Y) jaw face
    for i in range(7):
        t = i / 6.0
        ty = -0.084 - t * 0.003
        tz = 0.230 + t * 0.044
        parts.append(make_hs_box(f"PW_UpperTooth_{i}", (0.020, 0.0075, 0.0044), (0.0, ty, tz), (-0.42, 0.0, 0.0), bevel=0.0005, segments=1, mat="Zone_HonedSteel"))

    # 5. Fixed Forged Steel Lower Heel Jaw extending forward toward -Y from red housing
    parts.append(make_hs_box("PW_HeelJawBody", (0.024, 0.036, 0.056), (0.0, -0.044, 0.228), (0.08, 0.0, 0.0), bevel=0.0020, segments=2, mat="Zone_GunmetalSteel"))
    for i in range(6):
        tz = 0.205 + i * 0.0092
        parts.append(make_hs_box(f"PW_LowerTooth_{i}", (0.023, 0.0075, 0.0046), (0.0, -0.060, tz), (0.42, 0.0, 0.0), bevel=0.0005, segments=1, mat="Zone_HonedSteel"))

    obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.014)
    anchors = {"Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0))}
    anchor_objs = create_anchor_empties(obj, anchors)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris, len=0.48m")
    return obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_baseball_bat(weapon_entry):
    """Lathe-Turned Hickory Baseball Bat with Spiral Grip Tape (WP_BaseballBat, 0.84m)."""
    clear_scene()
    parts = []
    # Total Z: -0.175 (knob bottom) -> +0.665 (barrel crown) = 0.840m
    # 1. Smoothly lathe-turned ash wood bat profile (24 radial segments!)
    profile = [
        (-0.175, 0.0155),
        (-0.168, 0.0255),
        (-0.156, 0.0268),
        (-0.145, 0.0195),
        (-0.132, 0.0142),
        (-0.080, 0.0138),
        ( 0.000, 0.0144),
        ( 0.085, 0.0154),
        ( 0.165, 0.0172),
        ( 0.245, 0.0212),
        ( 0.325, 0.0264),
        ( 0.405, 0.0308),
        ( 0.495, 0.0328),
        ( 0.585, 0.0332),
        ( 0.642, 0.0315),
        ( 0.658, 0.0250),
        ( 0.665, 0.0125),
    ]
    n_seg = 24
    bat_rings = []
    for zb, rb in profile:
        bat_rings.append([(math.cos(2 * math.pi * i / n_seg) * rb, math.sin(2 * math.pi * i / n_seg) * rb, zb) for i in range(n_seg)])
    parts.append(make_lofted_profile("Bat_WoodBody", bat_rings, closed_ends=True, mat="Zone_HickoryWood", end_bevel=0.0012))

    # 2. Continuous lofted spiral-wrapped black grip tape (-0.142 -> +0.162, clean helical ridges!)
    def bat_radius(z):
        for i in range(len(profile) - 1):
            z0, r0 = profile[i]
            z1, r1 = profile[i + 1]
            if z0 <= z <= z1:
                t = (z - z0) / max(1e-5, z1 - z0)
                return r0 + (r1 - r0) * t
        return 0.014

    tape_rings = []
    t_seg = 18
    n_steps = 46
    for k in range(n_steps):
        u = k / float(n_steps - 1)
        zw = -0.140 + u * 0.298
        base_r = bat_radius(zw) + 0.0014
        ring = []
        for i in range(t_seg):
            a = 2.0 * math.pi * i / t_seg
            # True helical overlap wave running around the shaft like wrapped athletic tape!
            phase = (zw / 0.022 + a / (2.0 * math.pi)) % 1.0
            bump = 0.0014 * (phase if phase < 0.85 else (1.0 - phase) / 0.15)
            r = base_r + bump
            ring.append((math.cos(a) * r, math.sin(a) * r, zw))
        tape_rings.append(ring)
    parts.append(make_lofted_profile("Bat_SpiralTape", tape_rings, closed_ends=True, mat="Zone_GripRubber", end_bevel=0.0008))
    # Crisp tape finishing collar band at upper end
    rw_top = bat_radius(0.158) + 0.0026
    parts.append(make_hs_cylinder("Bat_TapeCollar", rw_top, rw_top + 0.0006, 0.014, 18, (0, 0, 0.160), bevel=0.0007, mat="Zone_TacticalPolymer"))

    obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.014)

    # Tight stacked 2-hand baseball grip matching ref_pose_melee_twohand.jpg! (~0.095m spacing!)
    anchors = {
        "Anchor_Grip_L": ((0.0, 0.0, -0.095), (0.0, 0.0, 0.0)),
        "Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(obj, anchors)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris, len=0.84m")
    return obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_sledgehammer(weapon_entry):
    """Heavy Forged Octagonal Sledgehammer (WP_Sledgehammer, 0.92m, +Z shaft up)."""
    clear_scene()
    parts = []
    # Total Z: -0.440 (butt end) -> +0.480 (top of head) = 0.920m
    # 1. Long ovalized hickory handle (-0.440 -> +0.476)
    z_samples = [
        (-0.440, 0.0175, 0.0240),
        (-0.390, 0.0160, 0.0220),
        (-0.240, 0.0155, 0.0210),
        (-0.100, 0.0158, 0.0215),
        ( 0.080, 0.0165, 0.0225),
        ( 0.250, 0.0176, 0.0240),
        ( 0.370, 0.0190, 0.0265),
        ( 0.474, 0.0202, 0.0285),
    ]
    n_seg = 16
    wood_rings, rubber_rings = [], []
    for zs, rx, ry in z_samples:
        ring = [(math.cos(2 * math.pi * i / n_seg) * rx, math.sin(2 * math.pi * i / n_seg) * ry, zs) for i in range(n_seg)]
        if zs >= -0.140:
            wood_rings.append(ring)
        if zs <= -0.100:
            rubber_rings.append([(p[0] * 1.12, p[1] * 1.10, p[2]) for p in ring])
    parts.append(make_lofted_profile("Sledge_WoodShaft", wood_rings, closed_ends=True, mat="Zone_HickoryWood", end_bevel=0.0014))
    parts.append(make_lofted_profile("Sledge_RubberGrip", rubber_rings, closed_ends=True, mat="Zone_GripRubber", end_bevel=0.0020))
    # Subtle grip traction ribs along lower rubber sleeve (matches heavy industrial sledgehammer!)
    for gi in range(9):
        gz = -0.405 + gi * 0.033
        parts.append(make_hs_cylinder(f"Sledge_GripRib_{gi}", 0.0205, 0.0205, 0.006, 16, (0, 0, gz), bevel=0.0008, mat="Zone_TacticalPolymer"))
    # Subtle grip cuff ring at top of rubber sleeve (-0.100) + flared steel butt cap
    parts.append(make_hs_cylinder("Sledge_GripCuff", 0.0222, 0.0222, 0.010, 16, (0, 0, -0.100), bevel=0.0012, mat="Zone_TacticalPolymer"))
    parts.append(make_hs_cylinder("Sledge_ButtCap", 0.0245, 0.0220, 0.012, 16, (0, 0, -0.434), bevel=0.0018, mat="Zone_GripRubber"))
    # Overstrike protective collar + twin hex retaining bolts under head
    parts.append(make_hs_cylinder("Sledge_Overstrike", 0.0265, 0.0290, 0.024, 16, (0, 0, 0.368), bevel=0.0016, mat="Zone_DarkSteel"))
    for bz in (0.363, 0.375):
        parts.append(make_hs_cylinder(f"Sledge_Pin_{bz:.3f}", 0.0040, 0.0040, 0.056, 8, (0, 0, bz), (0, math.pi * 0.5, 0), bevel=0.0006, mat="Zone_GunmetalSteel"))

    # 2. Massive Forged Octagonal Steel Sledgehammer Head (Z = 0.380 -> 0.476, Y = -0.098 -> +0.098!)
    head_stations = [
        # (y_pos, half_x, half_z, chamfer_ratio)
        (-0.098, 0.032, 0.036, 0.56),  # Chamfered striking crown edge (-Y)
        (-0.088, 0.041, 0.046, 0.56),  # Outer beveled face flare
        (-0.052, 0.043, 0.048, 0.56),
        (-0.028, 0.041, 0.046, 0.56),  # Slight waist near eye
        ( 0.000, 0.040, 0.045, 0.56),
        ( 0.028, 0.041, 0.046, 0.56),
        ( 0.052, 0.043, 0.048, 0.56),
        ( 0.088, 0.041, 0.046, 0.56),
        ( 0.098, 0.032, 0.036, 0.56),  # Rear chamfered striking face (+Y)
    ]
    zc = 0.428
    # Main dark forged steel body (-0.088 -> +0.088)
    body_rings = []
    for yp, hx, hz, cr in head_stations[1:-1]:
        body_rings.append([
            (-hx * cr, yp, zc + hz), (hx * cr, yp, zc + hz),
            (hx, yp, zc + hz * cr), (hx, yp, zc - hz * cr),
            (hx * cr, yp, zc - hz), (-hx * cr, yp, zc - hz),
            (-hx, yp, zc - hz * cr), (-hx, yp, zc + hz * cr),
        ])
    parts.append(make_lofted_profile("Sledge_HeadBody", body_rings, closed_ends=True, mat="Zone_ForgedBladeDark", end_bevel=0.0018))
    # Bright honed steel beveled striking caps on both -Y and +Y ends!
    for end_name, st_a, st_b in (
        ("FrontFace", head_stations[0], head_stations[1]),
        ("RearFace", head_stations[-2], head_stations[-1]),
    ):
        f_rings = []
        for yp, hx, hz, cr in (st_a, st_b):
            f_rings.append([
                (-hx * cr, yp, zc + hz), (hx * cr, yp, zc + hz),
                (hx, yp, zc + hz * cr), (hx, yp, zc - hz * cr),
                (hx * cr, yp, zc - hz), (-hx * cr, yp, zc - hz),
                (-hx, yp, zc - hz * cr), (-hx, yp, zc + hz * cr),
            ])
        parts.append(make_lofted_profile(f"Sledge_{end_name}", f_rings, closed_ends=True, mat="Zone_HonedSteel", end_bevel=0.0010))
    # Steel eye wedge peeking out top of hammer head
    parts.append(make_hs_box("Sledge_TopWedge", (0.014, 0.046, 0.008), (0.0, 0.0, 0.476), bevel=0.0015, segments=1, mat="Zone_GunmetalSteel"))

    obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.014)

    # 2-hand wide sledgehammer stance matching ref_pose_melee_twohand.jpg!
    anchors = {
        "Anchor_Grip_L": ((0.0, 0.0, -0.340), (0.0, 0.0, 0.0)),
        "Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(obj, anchors)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris, len=0.92m")
    return obj, anchor_objs, [], {"preserve_existing_uv": False}


def _make_under_picatinny_rail_strip(prefix, y_rear, y_front, z_top_embed, tooth_depth=0.0046, width_x=0.0212, tooth_count=6, mat="Zone_AnodizedAlu"):
    """Builds an inverted downward-facing (-Z) Picatinny rail strip embedded solidly into the chassis above."""
    parts = []
    length_y = abs(y_rear - y_front)
    y_mid = 0.5 * (y_rear + y_front)
    spine_h = 0.0062
    parts.append(make_hs_box(
        f"{prefix}_RailBase",
        (width_x * 0.83, length_y, spine_h),
        (0.0, y_mid, z_top_embed - spine_h * 0.5),
        bevel=0.0005, segments=1, mat=mat,
    ))
    z_teeth_top = z_top_embed - spine_h + 0.0012
    step = length_y / max(1, tooth_count)
    tooth_len = step * 0.54
    for i in range(tooth_count):
        ty = y_rear - (i + 0.5) * step
        parts.append(make_hs_box(
            f"{prefix}_Tooth_{i}",
            (width_x, tooth_len, tooth_depth),
            (0.0, ty, z_teeth_top - tooth_depth * 0.5),
            bevel=0.0005, segments=1, mat=mat,
        ))
    return parts


def _make_tilted_oct_mag_body(name, stations, mat="Zone_TacticalPolymer", bevel=0.0010):
    """Lofts a chamfered rectangular magazine tube where each station tilts by pitch (rad around +X):
    stations = [(z_center, cy, hx, hy, cham, pitch), ...].
    Guarantees 100% parallel flush seams with tilted ribs/bands/basepads!"""
    rings = []
    for zc, cy, hx, hy, c, pitch in stations:
        tp = math.tan(pitch)
        pts_2d = [
            (hx - c, cy - hy), (hx, cy - hy + c),
            (hx, cy + hy - c), (hx - c, cy + hy),
            (-hx + c, cy + hy), (-hx, cy + hy - c),
            (-hx, cy - hy + c), (-hx + c, cy - hy),
        ]
        rings.append([Vector((px, py, zc + (py - cy) * tp)) for (px, py) in pts_2d])
    return make_lofted_profile(name, rings, closed_ends=True, mat=mat, end_bevel=bevel)


def build_dmr_sks(weapon_entry):
    """Modern Black Tactical 7.62x39 SKS DMR (WP_DmrSks, 1.02m, 0 wood, integrated rails, Blender -Y Forward, +Z Up)."""
    clear_scene()
    parts = []
    rx = math.pi * 0.5
    # Frame: Origin (0,0,0) = Anchor_Grip_R (semi-pistol wrist); buttpad rear = +0.296; muzzle = -0.725 (1.021m!)
    bore_z = 0.088
    rec_top_z = 0.112
    chassis_bot_z = 0.044  # Flat horizontal lower deck across receiver & forend so rails integrate with 0 air gap!

    # 1. Modern Black Tactical Polymer Chassis Stock (0 wood! Smooth curved wrist + full FAB/Archangel buttstock)
    stock_profile = [
        # (y, half_x, z_bot, z_top, cham)
        ( 0.282, 0.0190, -0.062, 0.048, 0.0042),  # Buttpad junction
        ( 0.226, 0.0186, -0.048, 0.050, 0.0042),  # Comb anchor zone (top=+0.050, width=37.2mm -> fits TacticalStock!)
        ( 0.155, 0.0178, -0.034, 0.049, 0.0040),  # Fuller mid buttstock profile
        ( 0.095, 0.0168, -0.024, 0.042, 0.0040),  # Rear wrist blend
        ( 0.045, 0.0158, -0.021, 0.030, 0.0040),  # Smooth comb drop into wrist
        ( 0.000, 0.0152, -0.021, 0.023, 0.0040),  # Semi-pistol wrist (Anchor_Grip_R!)
        (-0.032, 0.0158, -0.004, 0.038, 0.0038),  # Smooth upward curve behind trigger guard
        (-0.065, 0.0176,  0.022, 0.062, 0.0036),  # Trigger housing transition
        (-0.098, 0.0198,  0.044, 0.080, 0.0034),  # Flush join into flat chassis body (z=0.044!)
    ]
    stock_rings = []
    for yp, hx, zb, zt, ch in stock_profile:
        stock_rings.append([
            (-hx + ch, yp, zb), (hx - ch, yp, zb),
            (hx, yp, zb + ch), (hx, yp, zt - ch),
            (hx - ch, yp, zt), (-hx + ch, yp, zt),
            (-hx, yp, zt - ch), (-hx, yp, zb + ch),
        ])
    parts.append(make_lofted_profile("SKS_TacticalStock", stock_rings, closed_ends=True, mat="Zone_TacticalPolymer", end_bevel=0.0016))

    # Flat-sided tactical polymer chassis body under receiver (-0.094 -> -0.268, flat bottom z=0.044!)
    parts.append(make_hs_box("SKS_ChassisBody", (0.0410, 0.176, 0.038), (0.0, -0.181, chassis_bot_z + 0.019), bevel=0.0020, segments=1, mat="Zone_TacticalPolymer"))
    # Flared modern tactical magwell skirt (hides mag neck seam cleanly for Std/Ext/Quick mags!)
    parts.append(make_hs_box("SKS_Magwell", (0.0380, 0.138, 0.024), (0.0, -0.172, chassis_bot_z + 0.004), bevel=0.0018, segments=1, mat="Zone_TacticalPolymer"))
    parts.append(make_hs_box("SKS_MagwellLip", (0.0402, 0.134, 0.006), (0.0, -0.172, chassis_bot_z - 0.005), bevel=0.0010, segments=1, mat="Zone_DarkSteel"))

    # Buttstock subtle dark cheek-riser panels, TRUE framed recessed skeleton pockets, QD sling cups & ribbed rubber pad
    for sx in (-1.0, 1.0):
        # Flush matte-rubber cheek panels (outer ±0.0203, stays well inside WP_Mod_TacticalStock ±0.0241!)
        parts.append(make_hs_box(f"SKS_CheekPanel_{sx:+.0f}", (0.0032, 0.102, 0.024), (sx * 0.0185, 0.214, 0.031), bevel=0.0008, segments=1, mat="Zone_GripRubber"))
        for cy in (0.176, 0.252):
            parts.append(make_hs_cylinder(f"SKS_CheekBolt_{sx:+.0f}_{cy:.3f}", 0.0034, 0.0034, 0.0035, 8, (sx * 0.0204, cy, 0.031), (0, math.pi * 0.5, 0), bevel=0.0004, mat="Zone_GunmetalSteel"))
        # Framed recessed weight-relief pocket (raised top/bot/front/rear dark polymer ribs around flush dark interior!)
        parts.append(make_hs_box(f"SKS_PocketBack_{sx:+.0f}", (0.0018, 0.088, 0.020), (sx * 0.0182, 0.214, -0.012), (0.14, 0.0, 0.0), bevel=0.0, segments=1, mat="Zone_BoreDark"))
        parts.append(make_hs_box(f"SKS_PocketRimTop_{sx:+.0f}", (0.0032, 0.098, 0.006), (sx * 0.0187, 0.213, 0.001), (0.14, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_DarkSteel"))
        parts.append(make_hs_box(f"SKS_PocketRimBot_{sx:+.0f}", (0.0032, 0.098, 0.006), (sx * 0.0187, 0.215, -0.025), (0.14, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_DarkSteel"))
        parts.append(make_hs_box(f"SKS_PocketRimF_{sx:+.0f}", (0.0032, 0.008, 0.030), (sx * 0.0187, 0.168, -0.018), (0.14, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_DarkSteel"))
        parts.append(make_hs_box(f"SKS_PocketRimR_{sx:+.0f}", (0.0032, 0.008, 0.030), (sx * 0.0187, 0.260, -0.006), (0.14, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_DarkSteel"))
        # Recessed QD sling cup collar
        parts.append(make_hs_cylinder(f"SKS_QDCup_{sx:+.0f}", 0.0058, 0.0058, 0.0035, 10, (sx * 0.0190, 0.264, 0.014), (0, math.pi * 0.5, 0), bevel=0.0005, mat="Zone_GunmetalSteel"))
        # Subtle low-profile rubberized wrist grip wrap around Anchor_Grip_R
        parts.append(make_hs_box(f"SKS_WristGrip_{sx:+.0f}", (0.0022, 0.046, 0.028), (sx * 0.0154, 0.002, 0.002), (0.14, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_GripRubber"))
        # Dark steel chassis reinforcement rail + non-overlapping hex bolts (clears SKS_CrossBolt at -0.115/-0.195!)
        parts.append(make_hs_box(f"SKS_ChassisPlate_{sx:+.0f}", (0.0028, 0.150, 0.019), (sx * 0.0205, -0.174, 0.068), bevel=0.0008, segments=1, mat="Zone_DarkSteel"))
        for by in (-0.142, -0.174, -0.228):
            parts.append(make_hs_cylinder(f"SKS_ChassisBolt_{sx:+.0f}_{by:.3f}", 0.0030, 0.0030, 0.0032, 8, (sx * 0.0220, by, 0.068), (0, math.pi * 0.5, 0), bevel=0.0004, mat="Zone_GunmetalSteel"))

    # Tactical spacer plate + thick ribbed rubber recoil pad (rear face at EXACT +0.296!)
    parts.append(make_hs_box("SKS_ButtSpacer", (0.0395, 0.006, 0.112), (0.0, 0.281, -0.007), (0.04, 0.0, 0.0), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("SKS_RecoilPad", (0.0410, 0.014, 0.115), (0.0, 0.289, -0.007), (0.04, 0.0, 0.0), bevel=0.0026, segments=2, mat="Zone_GripRubber"))
    for i in range(5):
        rz = -0.046 + i * 0.020
        parts.append(make_hs_box(f"SKS_PadRib_{i}", (0.037, 0.0040, 0.0075), (0.0, 0.295, rz), (0.04, 0.0, 0.0), bevel=0.0006, segments=1, mat="Zone_TacticalPolymer"))
    parts.append(make_hs_box("SKS_SlingSwivel", (0.006, 0.016, 0.011), (0.0, 0.195, -0.048), bevel=0.0010, segments=1, mat="Zone_GunmetalSteel"))

    # Side receiver optic mount bracket + crossbolts
    parts.append(make_hs_box("SKS_SideRailMount", (0.0075, 0.132, 0.021), (0.021, -0.155, 0.088), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))
    for sy_b in (-0.115, -0.195):
        parts.append(make_hs_cylinder(f"SKS_CrossBolt_{sy_b:.3f}", 0.0042, 0.0042, 0.046, 10, (0, sy_b, 0.072), (0, math.pi * 0.5, 0), bevel=0.0005, mat="Zone_GunmetalSteel"))

    # 2. Dark Steel Receiver Housing + Sloped Dust Cover + Subdued Tactical Bolt Carrier
    rec_rings = []
    for yr, z_bot, z_top, s in (
        (-0.018, 0.050, 0.068, 0.84),
        (-0.036, 0.054, 0.096, 0.94),
        (-0.058, 0.056, rec_top_z, 1.00),
        (-0.254, 0.056, rec_top_z, 1.00),
        (-0.278, 0.060, 0.104, 0.92),
    ):
        z_sh = z_bot + (z_top - z_bot) * 0.72
        z_up = z_bot + (z_top - z_bot) * 0.93
        rec_rings.append([
            (-0.0185 * s, yr, z_bot), (0.0185 * s, yr, z_bot),
            (0.0188 * s, yr, z_sh), (0.0140 * s, yr, z_up),
            (0.0, yr, z_top),
            (-0.0140 * s, yr, z_up), (-0.0188 * s, yr, z_sh),
        ])
    parts.append(make_lofted_profile("SKS_Receiver", rec_rings, closed_ends=True, mat="Zone_DarkSteel", end_bevel=0.0014))
    # Subtle contrasting gunmetal bolt carrier + honed edge strip + knurled black tactical charging handle (-X right)
    parts.append(make_hs_box("SKS_BoltCarrier", (0.0068, 0.088, 0.022), (-0.0172, -0.172, 0.091), bevel=0.0012, segments=1, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_box("SKS_BoltStrip", (0.0020, 0.072, 0.0055), (-0.0202, -0.172, 0.091), bevel=0.0004, segments=1, mat="Zone_HonedSteel"))
    parts.append(make_hs_cylinder("SKS_ChargeStem", 0.0044, 0.0044, 0.024, 10, (-0.028, -0.158, 0.092), (0, math.pi * 0.5, 0), bevel=0.0005, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("SKS_ChargeKnob", 0.0076, 0.0062, 0.013, 12, (-0.040, -0.158, 0.092), (0, math.pi * 0.5, 0), bevel=0.0010, mat="Zone_DarkSteel"))

    # 3. Compact Modern Black 10-Round Standard Magazine (Mag_Standard!) + Trigger Guard
    mag_rings = [
        [(-0.0132, -0.108, 0.052), (0.0132, -0.108, 0.052), (0.0132, -0.232, 0.052), (-0.0132, -0.232, 0.052)],
        [(-0.0124, -0.116, 0.008), (0.0124, -0.116, 0.008), (0.0124, -0.214, 0.024), (-0.0124, -0.214, 0.024)],
        [(-0.0112, -0.124, -0.016), (0.0112, -0.124, -0.016), (0.0112, -0.184, -0.004), (-0.0112, -0.184, -0.004)],
    ]
    sks_std_mag = make_lofted_profile("SKS_FixedMag", mag_rings, closed_ends=True, mat="Zone_TacticalPolymer", end_bevel=0.0012)
    sks_std_bp = make_hs_box("SKS_FixedMagBP", (0.0252, 0.064, 0.006), (0.0, -0.154, -0.012), (-0.20, 0.0, 0.0), bevel=0.0010, segments=1, mat="Zone_DarkSteel")
    tag_standard_mag([sks_std_mag, sks_std_bp])
    parts.extend([sks_std_mag, sks_std_bp])
    parts.append(make_hs_box("SKS_TrigGuard", (0.013, 0.058, 0.022), (0.0, -0.072, 0.022), bevel=0.0018, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("SKS_Trigger", (0.0045, 0.006, 0.018), (0.0, -0.068, 0.024), (0.30, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_GunmetalSteel"))

    # 4. Raised Top Optic Picatinny Rail (clears Scope6x objective bell!) + Rear Leaf Sight
    parts.append(make_hs_box("SKS_TopRailRiser", (0.016, 0.156, 0.006), (0.0, -0.152, rec_top_z + 0.004), bevel=0.0008, segments=1, mat="Zone_DarkSteel"))
    parts.extend(_make_picatinny_rail_strip("SKS_TopRail", -0.072, -0.232, rec_top_z + 0.012, width_x=0.021, tooth_count=10, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("SKS_RearSightBase", (0.018, 0.044, 0.020), (0.0, -0.268, rec_top_z + 0.009), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("SKS_RearSightLeaf", (0.014, 0.036, 0.005), (0.0, -0.270, rec_top_z + 0.022), (0.06, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_GunmetalSteel"))

    # 5. Integrated Modern Black Tactical Handguard (Lower + Upper + TRUE 3D Recessed M-LOK Slots + Embedded Rail Bosses!)
    # Lower tactical forend shroud: straight flat bottom at z=0.044 across -0.240..-0.478!
    lhg_rings = []
    for yh, hx, zb, zt, ch in (
        (-0.240, 0.0196, chassis_bot_z, 0.094, 0.0030),
        (-0.340, 0.0200, chassis_bot_z, 0.095, 0.0030),
        (-0.476, 0.0200, chassis_bot_z, 0.095, 0.0030),
        (-0.494, 0.0184, chassis_bot_z + 0.004, 0.092, 0.0028),
    ):
        lhg_rings.append([
            (-hx + ch, yh, zb), (hx - ch, yh, zb),
            (hx, yh, zb + ch), (hx, yh, zt - ch),
            (hx - ch, yh, zt), (-hx + ch, yh, zt),
            (-hx, yh, zt - ch), (-hx, yh, zb + ch),
        ])
    parts.append(make_lofted_profile("SKS_LowerHG", lhg_rings, closed_ends=True, mat="Zone_TacticalPolymer", end_bevel=0.0014))

    # TRUE 3D recessed M-LOK slot rails: dark core recessed behind raised top bar, bottom bar & pillar bridges!
    for sx in (-1.0, 1.0):
        # Outer dark slot backing flush against core wall (seen inside true recessed windows!)
        parts.append(make_hs_box(f"SKS_LHGSlotBack_{sx:+.0f}", (0.0016, 0.146, 0.016), (sx * 0.0194, -0.336, 0.074), bevel=0.0, segments=1, mat="Zone_BoreDark"))
        # Raised top & bottom DarkSteel armor rails framing the 3 M-LOK openings
        parts.append(make_hs_box(f"SKS_LHGRailTop_{sx:+.0f}", (0.0038, 0.232, 0.0085), (sx * 0.0208, -0.368, 0.0855), bevel=0.0008, segments=1, mat="Zone_DarkSteel"))
        parts.append(make_hs_box(f"SKS_LHGRailBot_{sx:+.0f}", (0.0038, 0.232, 0.0095), (sx * 0.0208, -0.368, 0.0620), bevel=0.0008, segments=1, mat="Zone_DarkSteel"))
        # Vertical bridge pillars creating 3 crisp recessed slots (-0.278..-0.312, -0.324..-0.358, -0.370..-0.404)!
        for py, plen in ((-0.264, 0.024), (-0.318, 0.012), (-0.364, 0.012), (-0.446, 0.080)):
            parts.append(make_hs_box(f"SKS_LHGPillar_{sx:+.0f}_{py:.3f}", (0.0038, plen, 0.018), (sx * 0.0208, py, 0.074), bevel=0.0006, segments=1, mat="Zone_DarkSteel"))
        # Subtle lower rubberized foregrip traction strip behind the underrail (bare-hand Anchor_Grip_L!)
        parts.append(make_hs_box(f"SKS_ForeGripPad_{sx:+.0f}", (0.0022, 0.084, 0.011), (sx * 0.0198, -0.304, 0.052), bevel=0.0006, segments=1, mat="Zone_GripRubber"))

    # Gas tube + Modern Black Angular Ventilated Upper Handguard (TRUE recessed side slots, stays <= 0.128!)
    parts.append(make_hs_cylinder("SKS_GasTube", 0.0096, 0.0096, 0.280, 14, (0.0, -0.405, 0.114), (rx, 0, 0), bevel=0.0008, mat="Zone_DarkSteel"))
    uhg_rings = []
    for yh in (-0.278, -0.312, -0.456, -0.482):
        uhg_rings.append([
            (-0.0156, yh, 0.092), (0.0156, yh, 0.092),
            (0.0164, yh, 0.115), (0.0108, yh, 0.126), (-0.0108, yh, 0.126),
            (-0.0164, yh, 0.115),
        ])
    parts.append(make_lofted_profile("SKS_UpperTacticalHG", uhg_rings, closed_ends=True, mat="Zone_DarkSteel", end_bevel=0.0012))
    for sx in (-1.0, 1.0):
        # Dark recessed vent core behind upper frame rails & pillars -> 3 true recessed cooling vents per flank!
        parts.append(make_hs_box(f"SKS_UHGSlotBack_{sx:+.0f}", (0.0016, 0.148, 0.012), (sx * 0.0158, -0.380, 0.109), bevel=0.0, segments=1, mat="Zone_BoreDark"))
        parts.append(make_hs_box(f"SKS_UHGRailTop_{sx:+.0f}", (0.0032, 0.194, 0.0065), (sx * 0.0168, -0.380, 0.1175), bevel=0.0006, segments=1, mat="Zone_TacticalPolymer"))
        parts.append(make_hs_box(f"SKS_UHGRailBot_{sx:+.0f}", (0.0032, 0.194, 0.0065), (sx * 0.0168, -0.380, 0.1005), bevel=0.0006, segments=1, mat="Zone_TacticalPolymer"))
        for py, plen in ((-0.296, 0.026), (-0.348, 0.012), (-0.398, 0.012), (-0.456, 0.036)):
            parts.append(make_hs_box(f"SKS_UHGPillar_{sx:+.0f}_{py:.3f}", (0.0032, plen, 0.013), (sx * 0.0168, py, 0.109), bevel=0.0005, segments=1, mat="Zone_TacticalPolymer"))
    # Low-profile matte cooling ribs across flat top of upper handguard
    for ri in range(5):
        parts.append(make_hs_box(f"SKS_UHGTopRib_{ri}", (0.017, 0.015, 0.0024), (0.0, -0.312 - ri * 0.034, 0.1268), bevel=0.0004, segments=1, mat="Zone_TacticalPolymer"))
    # Retaining steel ferrules / tactical handguard collar caps
    parts.append(make_hs_box("SKS_FerruleRear", (0.038, 0.016, 0.056), (0.0, -0.274, 0.100), bevel=0.0014, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("SKS_FerruleFront", (0.039, 0.018, 0.072), (0.0, -0.490, 0.088), bevel=0.0018, segments=1, mat="Zone_DarkSteel"))

    # 6. Integrated Underbarrel Rail Boss + Inverted Picatinny Rail (ZERO air gap!) + Integrated Right Rail Boss + Side Rail
    parts.append(make_hs_box("SKS_UnderRailBoss", (0.028, 0.112, 0.014), (0.0, -0.405, chassis_bot_z + 0.003), bevel=0.0014, segments=1, mat="Zone_DarkSteel"))
    parts.extend(_make_under_picatinny_rail_strip("SKS_UnderRail", -0.360, -0.450, z_top_embed=0.0435, tooth_depth=0.0048, width_x=0.0212, tooth_count=6, mat="Zone_DarkSteel"))
    # Side mounting boss embedded deep inside flat right wall (-0.0227) of SKS_LHGPillar!
    parts.append(make_hs_box("SKS_RightRailBoss", (0.009, 0.078, 0.022), (-0.0190, -0.454, 0.074), bevel=0.0010, segments=1, mat="Zone_DarkSteel"))
    parts.extend(_make_side_picatinny_rail_strip("SKS_RightRail", -0.0262, -0.422, -0.486, 0.074, height_z=0.018, tooth_count=4, mat="Zone_DarkSteel"))

    # 7. Long Slender Blackened 7.62 Barrel + Gas Block + Cleaning Rod + Ringed Front Sight Hood
    parts.append(make_hs_cylinder("SKS_Barrel", 0.0092, 0.0106, 0.465, 18, (0.0, -0.492, bore_z), (rx, 0, 0), bevel=0.0008, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("SKS_Bore", 0.0046, 0.0046, 0.012, 12, (0.0, -0.722, bore_z), (rx, 0, 0), bevel=0.0, mat="Zone_BoreDark"))
    parts.append(make_hs_box("SKS_GasBlock", (0.018, 0.036, 0.044), (0.0, -0.542, 0.102), bevel=0.0018, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("SKS_BayonetLug", (0.012, 0.026, 0.012), (0.0, -0.635, 0.070), bevel=0.0010, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("SKS_CleaningRod", 0.0032, 0.0032, 0.235, 10, (0.0, -0.588, 0.072), (rx, 0, 0), bevel=0.0005, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("SKS_RodTip", 0.0048, 0.0048, 0.010, 10, (0.0, -0.706, 0.072), (rx, 0, 0), bevel=0.0006, mat="Zone_GunmetalSteel"))

    # Front sight tower + hollow circular ring hood + post (elevated cleanly above TopRail sightline!)
    fs_y, fs_z = -0.695, 0.136
    parts.append(make_hs_box("SKS_FrontTower", (0.014, 0.020, 0.054), (0.0, fs_y, 0.106), bevel=0.0014, segments=1, mat="Zone_DarkSteel"))
    parts.append(_make_hollow_tube_section("SKS_FrontHood", [(fs_y + 0.007, 0.0078, 0.0102, fs_z), (fs_y - 0.007, 0.0078, 0.0102, fs_z)], mat="Zone_DarkSteel", n_seg=14, bevel=0.0005))
    parts.append(make_hs_box("SKS_FrontPost", (0.0018, 0.0022, 0.009), (0.0, fs_y, fs_z - 0.0035), bevel=0.0, segments=1, mat="Zone_DarkSteel"))

    weapon_obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(weapon_obj, angle_deg=56.0, margin=0.014)

    # All 10 anchors (buttpad rear at +0.296 -> Anchor_Stock at +0.226 = exact 0.070m!)
    anchors = {
        "Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0)),
        "Anchor_Grip_L": ((0.004, -0.350, 0.038), (0.0, 0.0, 0.0)),
        "Anchor_Muzzle": ((0.0, -0.725, bore_z), (0.0, 0.0, 0.0)),
        "Anchor_Optic": ((0.0, -0.146, rec_top_z + 0.012), (0.0, 0.0, 0.0)),
        "Anchor_IronSight": ((0.0, -0.268, fs_z), (0.0, 0.0, 0.0)),
        "Anchor_Mag": ((0.0, -0.170, 0.044), (0.0, 0.0, 0.0)),
        "Anchor_Rail": ((-0.0252, -0.454, 0.074), (0.0, math.pi * 0.5, 0.0)),
        "Anchor_Underbarrel": ((0.0, -0.405, 0.0390), (0.0, 0.0, 0.0)),
        "Anchor_Stock": ((0.0, 0.226, 0.0495), (0.0, 0.0, 0.0)),
        "Anchor_Eject": ((-0.022, -0.172, 0.092), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(weapon_obj, anchors)
    print(f"[WEAPON V2 CORE] Built {weapon_obj.name} (7.62 SKS Black Tactical): {count_tris(weapon_obj)} tris, len=1.02m")
    return weapon_obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_sniper_308(weapon_entry):
    """Accuracy International .308 AWP Olive Thumbhole Sniper (WP_Sniper308, 1.16m)."""
    clear_scene()
    parts = []
    rx = math.pi * 0.5
    # Frame: Origin (0,0,0) = Anchor_Grip_R (thumbhole pistol grip bridge); buttpad rear = +0.340; muzzle = -0.820 (1.160m!)
    bore_z = 0.094
    rec_top_z = 0.118

    # 1. Iconic Matte Olive Polymer Chassis (Zone_AwpOlive) with TRUE HOLLOW THUMBHOLE!
    # 1a. Front chassis block + sculpted forend (-0.025 -> -0.470)
    parts.append(make_hs_box("AWP_ChassisMid", (0.042, 0.235, 0.056), (0.0, -0.145, 0.062), bevel=0.0040, segments=2, mat="Zone_AwpOlive"))
    parts.append(make_hs_box("AWP_Forend", (0.040, 0.230, 0.048), (0.0, -0.355, 0.066), bevel=0.0038, segments=2, mat="Zone_AwpOlive"))
    parts.append(make_hs_box("AWP_ForendCap", (0.036, 0.024, 0.040), (0.0, -0.468, 0.068), bevel=0.0032, segments=2, mat="Zone_AwpOlive"))
    # 1b. Sculpted ergonomic pistol grip bridge sweeping rearward (front edge of oval thumbhole!)
    grip_rings = [
        [(-0.017, -0.028, 0.056), (0.017, -0.028, 0.056), (0.017, 0.026, 0.056), (-0.017, 0.026, 0.056)],
        [(-0.016, -0.020, 0.008), (0.016, -0.020, 0.008), (0.016, 0.020, 0.008), (-0.016, 0.020, 0.008)],
        [(-0.017, -0.012, -0.036), (0.017, -0.012, -0.036), (0.017, 0.036, -0.036), (-0.017, 0.036, -0.036)],
        [(-0.018,  0.004, -0.056), (0.018,  0.004, -0.056), (0.018, 0.058, -0.056), (-0.018, 0.058, -0.056)],
    ]
    parts.append(make_lofted_profile("AWP_GripBridge", grip_rings, closed_ends=True, mat="Zone_AwpOlive", end_bevel=0.0038))
    # 1c. Upper comb beam spanning OVER thumbhole with curved inner corner gussets!
    parts.append(make_hs_box("AWP_ThumbUpperBar", (0.034, 0.195, 0.030), (0.0, 0.068, 0.065), bevel=0.0045, segments=2, mat="Zone_AwpOlive"))
    # 1d. Lower curved toe bar spanning UNDER thumbhole
    toe_rings = [
        [(-0.017, 0.034, -0.056), (0.017, 0.034, -0.056), (0.017, 0.034, -0.026), (-0.017, 0.034, -0.026)],
        [(-0.017, 0.088, -0.062), (0.017, 0.088, -0.062), (0.017, 0.088, -0.034), (-0.017, 0.088, -0.034)],
        [(-0.017, 0.158, -0.056), (0.017, 0.158, -0.056), (0.017, 0.158, -0.024), (-0.017, 0.158, -0.024)],
    ]
    parts.append(make_lofted_profile("AWP_ThumbLowerBar", toe_rings, closed_ends=True, mat="Zone_AwpOlive", end_bevel=0.0036))
    # 4 smooth interior corner fillet gussets turning the rectangular slot into an iconic AWP OVAL thumbhole!
    for gy, gz, grot in (
        (0.030,  0.044,  0.78),
        (0.148,  0.044, -0.78),
        (0.148, -0.020,  0.78),
        (0.036, -0.022, -0.78),
    ):
        parts.append(make_hs_box(f"AWP_HoleFillet_{gy:.3f}_{gz:+.3f}", (0.032, 0.040, 0.024), (0.0, gy, gz), (grot, 0.0, 0.0), bevel=0.0040, segments=2, mat="Zone_AwpOlive"))
    # 1e. Thick rear buttstock block behind thumbhole (y=+0.152 -> +0.312) with monopod hook notch!
    parts.append(make_hs_box("AWP_ButtMain", (0.042, 0.162, 0.122), (0.0, 0.233, 0.008), bevel=0.0052, segments=2, mat="Zone_AwpOlive"))
    parts.append(make_hs_box("AWP_ButtToeStep", (0.040, 0.068, 0.020), (0.0, 0.278, -0.056), bevel=0.0036, segments=2, mat="Zone_AwpOlive"))

    # Recessed dark steel chassis assembly bolts on both olive flanks (signature AWP detail!)
    for bx_y, bx_z in ((-0.415, 0.068), (-0.285, 0.068), (-0.115, 0.068), (0.205, 0.032), (0.265, 0.032), (0.220, -0.026)):
        parts.append(make_hs_cylinder(f"AWP_Bolt_{bx_y:.3f}_{bx_z:.3f}", 0.0042, 0.0042, 0.045, 8, (0, bx_y, bx_z), (0, math.pi * 0.5, 0), bevel=0.0006, mat="Zone_DarkSteel"))

    # 2. Raised Black Cheekpiece + Thick Ribbed Rubber Recoil Pad (rear face at +0.340!)
    parts.append(make_hs_box("AWP_Cheekpiece", (0.040, 0.112, 0.018), (0.0, 0.252, 0.073), bevel=0.0032, segments=2, mat="Zone_TacticalPolymer"))
    parts.append(make_hs_box("AWP_RecoilPad", (0.043, 0.028, 0.126), (0.0, 0.326, 0.008), bevel=0.0052, segments=2, mat="Zone_GripRubber"))
    for i in range(6):
        rz = -0.040 + i * 0.019
        parts.append(make_hs_box(f"AWP_PadRib_{i}", (0.040, 0.0045, 0.008), (0.0, 0.339, rz), bevel=0.0008, segments=1, mat="Zone_TacticalPolymer"))

    # 3. Machined Flat-Sided Bolt-Action Steel Receiver + Oversized Bolt Knob (-X Right Side!)
    parts.append(make_hs_box("AWP_Receiver", (0.038, 0.228, 0.042), (0.0, -0.145, 0.098), bevel=0.0035, segments=2, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("AWP_BoltBody", 0.0105, 0.0105, 0.092, 14, (-0.014, -0.148, 0.098), (rx, 0, 0), bevel=0.0008, mat="Zone_HonedSteel"))
    parts.append(make_hs_cylinder("AWP_BoltShroud", 0.0145, 0.0135, 0.026, 14, (0.0, -0.022, 0.098), (rx, 0, 0), bevel=0.0012, mat="Zone_GunmetalSteel"))
    # Iconic swept-down bolt handle + big round matte black knob protruding on RIGHT side (-X)!
    parts.append(make_hs_box("AWP_BoltArm", (0.034, 0.009, 0.009), (-0.028, -0.068, 0.082), (0.0, 0.62, -0.15), bevel=0.0012, segments=1, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("AWP_BoltKnob", 0.0115, 0.0115, 0.024, 16, (-0.044, -0.062, 0.064), (0.0, 0.40, 0.0), bevel=0.0052, bevel_segments=2, mat="Zone_TacticalPolymer"))

    # 4. Full-Length Raised Top Picatinny Rail + Trigger Guard + Detachable 5-Round Steel Mag
    parts.extend(_make_picatinny_rail_strip("AWP_TopRail", -0.038, -0.252, rec_top_z + 0.008, width_x=0.021, tooth_count=14, mat="Zone_AnodizedAlu"))
    parts.append(make_hs_box("AWP_TrigGuard", (0.015, 0.056, 0.026), (0.0, -0.056, 0.022), bevel=0.0020, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("AWP_Trigger", (0.0045, 0.006, 0.018), (0.0, -0.052, 0.025), (0.30, 0.0, 0.0), bevel=0.0008, segments=1, mat="Zone_GunmetalSteel"))
    # Detachable straight 5-rd .308 box magazine (tagged as Mag_Standard child!)
    awp_mag_parts = [
        make_hs_box("AWP_Magazine", (0.028, 0.092, 0.096), (0.0, -0.168, -0.004), bevel=0.0020, segments=2, mat="Zone_GunmetalSteel"),
        make_hs_box("AWP_MagBasepad", (0.031, 0.096, 0.010), (0.0, -0.168, -0.054), bevel=0.0014, segments=1, mat="Zone_DarkSteel"),
    ]
    for sx in (-0.0145, 0.0145):
        awp_mag_parts.append(make_hs_box(f"AWP_MagRib_{sx:+.3f}", (0.002, 0.016, 0.072), (sx, -0.168, -0.002), bevel=0.0005, segments=1, mat="Zone_DarkSteel"))
    tag_standard_mag(awp_mag_parts)
    parts.extend(awp_mag_parts)

    # 5. Long Heavy Free-Floating Fluted .308 Barrel + Integral Target Muzzle Brake!
    parts.append(make_hs_cylinder("AWP_Barrel", 0.0110, 0.0132, 0.515, 18, (0.0, -0.512, bore_z), (rx, 0, 0), bevel=0.0008, mat="Zone_DarkSteel"))
    for f_i in range(6):
        ang = 2.0 * math.pi * f_i / 6
        parts.append(make_hs_box(
            f"AWP_Flute_{f_i}",
            (0.0036, 0.340, 0.0024),
            (math.cos(ang) * 0.0120, -0.515, bore_z + math.sin(ang) * 0.0120),
            (0.0, ang, 0.0),
            bevel=0.0004, segments=1, mat="Zone_GunmetalSteel",
        ))
    # Integral crowned muzzle brake at front (-0.768 -> -0.820)
    parts.append(make_hs_cylinder("AWP_BrakeCollar", 0.0155, 0.0138, 0.016, 16, (0.0, -0.774, bore_z), (rx, 0, 0), bevel=0.0010, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_box("AWP_BrakeTop", (0.028, 0.042, 0.008), (0.0, -0.799, bore_z + 0.011), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("AWP_BrakeBot", (0.028, 0.042, 0.008), (0.0, -0.799, bore_z - 0.011), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("AWP_BrakeWallMid", (0.028, 0.008, 0.026), (0.0, -0.798, bore_z), bevel=0.0010, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("AWP_BrakeFront", (0.028, 0.008, 0.026), (0.0, -0.816, bore_z), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("AWP_Bore", 0.0062, 0.0062, 0.014, 12, (0.0, -0.816, bore_z), (rx, 0, 0), bevel=0.0, mat="Zone_BoreDark"))

    # 6. Front Underbarrel Picatinny Rail (Bipod/Grip) + Right-Side Mini Rail (TacLight/Laser)
    parts.extend(_make_picatinny_rail_strip("AWP_UnderRail", -0.375, -0.462, 0.044, width_x=0.020, tooth_count=6, mat="Zone_AnodizedAlu"))
    parts.extend(_make_side_picatinny_rail_strip("AWP_RightRail", -0.026, -0.395, -0.455, 0.070, height_z=0.018, tooth_count=4, mat="Zone_AnodizedAlu"))

    weapon_obj = join_mesh_objects(parts, weapon_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(weapon_obj, angle_deg=56.0, margin=0.014)

    # All 10 anchors (buttpad rear at +0.340 -> Anchor_Stock at +0.270 = exact 0.070m!)
    anchors = {
        "Anchor_Grip_R": ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0)),
        "Anchor_Grip_L": ((0.004, -0.325, 0.040), (0.0, 0.0, 0.0)),
        "Anchor_Muzzle": ((0.0, -0.820, bore_z), (0.0, 0.0, 0.0)),
        "Anchor_Optic": ((0.0, -0.145, rec_top_z + 0.008), (0.0, 0.0, 0.0)),
        "Anchor_IronSight": ((0.0, -0.045, rec_top_z + 0.014), (0.0, 0.0, 0.0)),
        "Anchor_Mag": ((0.0, -0.168, 0.038), (0.0, 0.0, 0.0)),
        "Anchor_Rail": ((-0.026, -0.425, 0.070), (0.0, math.pi * 0.5, 0.0)),
        "Anchor_Underbarrel": ((0.0, -0.418, 0.0406), (0.0, 0.0, 0.0)),
        "Anchor_Stock": ((0.0, 0.270, 0.0820), (0.0, 0.0, 0.0)),
        "Anchor_Eject": ((-0.022, -0.152, 0.098), (0.0, 0.0, 0.0)),
    }
    anchor_objs = create_anchor_empties(weapon_obj, anchors)
    print(f"[WEAPON V2 CORE] Built {weapon_obj.name} (.308 AWP Olive): {count_tris(weapon_obj)} tris, len=1.16m")
    return weapon_obj, anchor_objs, [], {"preserve_existing_uv": False}


# ---------------------------------------------------------------------------
# 6. EXPANSION ATTACHMENTS (8 New Hard-Surface Tactical Mods, 512px Bake)
# ---------------------------------------------------------------------------

def build_mod_muzzle_brake(att_entry):
    """2-Chamber Side-Vented Tactical Muzzle Brake (WP_Mod_MuzzleBrake, Origin = rear thread collar)."""
    clear_scene()
    parts = []
    rx = math.pi * 0.5
    # Rear threaded collar + hex wrench flats (0.0 -> -0.022)
    parts.append(make_hs_cylinder("MB_ThreadCollar", 0.0145, 0.0145, 0.010, 18, (0, -0.005, 0), (rx, 0, 0), bevel=0.0008, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("MB_HexWrench", 0.0168, 0.0168, 0.012, 6, (0, -0.016, 0), (rx, 0, 0), bevel=0.0012, mat="Zone_DarkSteel"))

    # Hollow 2-chamber side-baffle brake body (-0.022 -> -0.074)
    parts.append(make_hs_box("MB_TopRailPlate", (0.026, 0.052, 0.0072), (0, -0.048, 0.0122), bevel=0.0014, segments=2, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("MB_BotRailPlate", (0.026, 0.052, 0.0072), (0, -0.048, -0.0122), bevel=0.0014, segments=2, mat="Zone_DarkSteel"))
    # Rear bulkhead, central baffle divider & front muzzle bulkhead (narrower/shorter to eliminate coplanar Z-fighting!)
    for b_name, by, blen in (("RearWall", -0.025, 0.007), ("MidBaffle", -0.048, 0.008), ("FrontWall", -0.070, 0.008)):
        parts.append(make_hs_box(f"MB_{b_name}", (0.0236, blen, 0.020), (0, by, 0), bevel=0.0012, segments=1, mat="Zone_GunmetalSteel"))
    # Subtle side deflector lips
    for sx in (-1.0, 1.0):
        parts.append(make_hs_box(f"MB_DeflectRear_{sx:+.0f}", (0.0038, 0.008, 0.018), (sx * 0.0125, -0.036, 0), (0, 0, sx * 0.25), bevel=0.0006, segments=1, mat="Zone_DarkSteel"))
        parts.append(make_hs_box(f"MB_DeflectFront_{sx:+.0f}", (0.0038, 0.008, 0.018), (sx * 0.0125, -0.060, 0), (0, 0, sx * 0.25), bevel=0.0006, segments=1, mat="Zone_DarkSteel"))
    # Front chamfered muzzle ring & dark recessed bore
    parts.append(make_hs_cylinder("MB_FrontRing", 0.0122, 0.0145, 0.006, 16, (0, -0.074, 0), (rx, 0, 0), bevel=0.0008, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("MB_BoreDark", 0.0068, 0.0068, 0.014, 14, (0, -0.070, 0), (rx, 0, 0), bevel=0.0, mat="Zone_BoreDark"))

    obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.018)
    anchors = {"Anchor_Muzzle": ((0.0, -0.077, 0.0), (0.0, 0.0, 0.0))}
    anchor_objs = create_anchor_empties(obj, anchors)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris")
    return obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_mod_scope_3x(att_entry):
    """ACOG-Style Compact 3x Combat Prism Scope (WP_Mod_Scope3x, HOLLOW sightline!)."""
    clear_scene()
    parts = []
    reticle_z = 0.036

    # 1. Picatinny clamp + dual-bolt riser pedestal
    parts.extend(make_picatinny_clamp("S3x", length_y=0.072, z_base=0.0, width_x=0.025))
    parts.append(make_hs_box("S3x_RiserBase", (0.024, 0.068, 0.012), (0, -0.002, 0.015), bevel=0.0016, segments=2, mat="Zone_AnodizedAlu"))
    parts.append(make_hs_box("S3x_RiserFront", (0.022, 0.022, 0.016), (0, -0.036, 0.016), (0.28, 0, 0), bevel=0.0014, segments=1, mat="Zone_DarkSteel"))

    # 2. HOLLOW stepped ACOG optical housing (CLEAR free sightline straight through Y!)
    stations = [
        ( 0.056, 0.0112, 0.0148, reticle_z),  # Rear eyepiece bell
        ( 0.044, 0.0112, 0.0146, reticle_z),
        ( 0.030, 0.0108, 0.0138, reticle_z),  # Eyepiece shoulder
        (-0.024, 0.0112, 0.0148, reticle_z),  # Mid prism tube
        (-0.048, 0.0148, 0.0195, reticle_z),  # Tapered objective bell
        (-0.070, 0.0168, 0.0218, reticle_z),  # Front shaded objective hood!
    ]
    parts.append(_make_hollow_tube_section("S3x_HollowBody", stations, mat="Zone_AnodizedAlu", n_seg=20, bevel=0.0008))

    # 3. Structural top fiber-optic light collector tube + capped elevation/windage turrets + backup ears
    parts.append(make_hs_box("S3x_FiberHousing", (0.011, 0.068, 0.0085), (0, -0.014, reticle_z + 0.0175), bevel=0.0014, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("S3x_FiberRod", 0.0026, 0.0026, 0.058, 10, (0, -0.014, reticle_z + 0.0228), (math.pi * 0.5, 0, 0), bevel=0.0004, mat="Zone_FiberOpticRed"))
    parts.append(make_hs_cylinder("S3x_ElevCap", 0.0068, 0.0068, 0.009, 14, (0, 0.026, reticle_z + 0.019), bevel=0.0009, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("S3x_WindCap", 0.0066, 0.0066, 0.009, 14, (-0.0195, 0.000, reticle_z), (0, math.pi * 0.5, 0), bevel=0.0009, mat="Zone_GunmetalSteel"))
    # Rear backup micro-iron sight ears
    for sx in (-0.006, 0.006):
        parts.append(make_hs_box(f"S3x_BUIS_{sx:+.3f}", (0.0032, 0.007, 0.009), (sx, 0.048, reticle_z + 0.018), bevel=0.0005, segments=1, mat="Zone_DarkSteel"))
    # Saddle gusset tying housing solidly onto riser
    parts.append(make_hs_box("S3x_Saddle", (0.024, 0.064, 0.010), (0, -0.006, 0.021), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))

    housing_obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(housing_obj, angle_deg=56.0, margin=0.018)

    glass_obj, reticle_obj = _make_scope_glass_and_reticle(
        housing_obj, "Scope3x", reticle_y=-0.012, reticle_z=reticle_z,
        glass_y=-0.062, glass_radius=0.0158, reticle_half=0.0108,
        reticle_mat_name="Mat_WP_Scope3xReticle", reticle_color=(1.0, 0.24, 0.08, 1.0),
    )
    anchors = {"Anchor_Reticle": ((0.0, -0.012, reticle_z), (0.0, 0.0, 0.0))}
    anchor_objs = create_anchor_empties(housing_obj, anchors)
    print(f"[WEAPON V2 CORE] Built {housing_obj.name}: {count_tris([housing_obj, glass_obj, reticle_obj])} tris")
    return housing_obj, anchor_objs, [glass_obj, reticle_obj], {"preserve_existing_uv": False}


def build_mod_scope_6x(att_entry):
    """Long 6x Tactical Sniper Scope w/ Twin Rings (WP_Mod_Scope6x, HOLLOW sightline!)."""
    clear_scene()
    parts = []
    reticle_z = 0.039

    # 1. TWO authentic Picatinny scope mount rings + cap straps + side hex nuts
    for r_tag, ry in (("RearRing", 0.036), ("FrontRing", -0.044)):
        clamp_parts = make_picatinny_clamp(f"S6x_{r_tag}", length_y=0.024, z_base=0.0, width_x=0.025)
        for p in clamp_parts:
            for v in p.data.vertices:
                v.co.y += ry
            p.data.update()
        parts.extend(clamp_parts)
        parts.append(make_hs_box(f"S6x_{r_tag}_Stem", (0.022, 0.022, 0.022), (0, ry, 0.018), bevel=0.0014, segments=1, mat="Zone_DarkSteel"))
        # Ring clamp collar around 30mm main tube (hollow ring!)
        parts.append(_make_hollow_tube_section(f"S6x_{r_tag}_Collar", [(ry + 0.011, 0.0148, 0.0196, reticle_z), (ry - 0.011, 0.0148, 0.0196, reticle_z)], mat="Zone_DarkSteel", n_seg=18, bevel=0.0006))
        for sx in (-1.0, 1.0):
            parts.append(make_hs_box(f"S6x_{r_tag}_Tab_{sx:+.0f}", (0.007, 0.022, 0.008), (sx * 0.020, ry, reticle_z), bevel=0.0008, segments=1, mat="Zone_GunmetalSteel"))

    # 2. Continuous HOLLOW 30mm Sniper Tube + Eyepiece + Flared Objective Bell + Sunshade!
    stations = [
        ( 0.130, 0.0135, 0.0186, reticle_z),  # Rear eyepiece lip
        ( 0.104, 0.0135, 0.0186, reticle_z),  # Eyepiece housing
        ( 0.088, 0.0124, 0.0172, reticle_z),  # Magnification throw ring
        ( 0.068, 0.0120, 0.0150, reticle_z),  # 30mm rear tube
        (-0.064, 0.0120, 0.0150, reticle_z),  # 30mm front tube
        (-0.102, 0.0192, 0.0228, reticle_z),  # Flared objective bell
        (-0.156, 0.0208, 0.0242, reticle_z),  # Anti-glare sunshade front!
    ]
    parts.append(_make_hollow_tube_section("S6x_HollowTube", stations, mat="Zone_AnodizedAlu", n_seg=22, bevel=0.0008))
    # Subtle knurled magnification throw-lever tab on eyepiece
    parts.append(make_hs_box("S6x_ThrowLever", (0.006, 0.008, 0.012), (0.0, 0.090, reticle_z + 0.020), bevel=0.0008, segments=1, mat="Zone_GunmetalSteel"))

    # 3. Hollow Turret Hub + Tall Knurled Tactical Turrets (Elev Top, Wind Right, Parallax Left)
    parts.append(_make_hollow_tube_section("S6x_TurretHub", [(0.013, 0.0120, 0.0185, reticle_z), (-0.021, 0.0120, 0.0185, reticle_z)], mat="Zone_DarkSteel", n_seg=18, bevel=0.0008))
    parts.append(make_hs_cylinder("S6x_ElevTurret", 0.0108, 0.0102, 0.018, 16, (0, -0.004, reticle_z + 0.025), bevel=0.0012, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("S6x_WindTurret", 0.0102, 0.0098, 0.016, 16, (-0.024, -0.004, reticle_z), (0, math.pi * 0.5, 0), bevel=0.0012, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("S6x_ParallaxDrum", 0.0110, 0.0106, 0.015, 16, (0.0235, -0.004, reticle_z), (0, math.pi * 0.5, 0), bevel=0.0012, mat="Zone_GunmetalSteel"))

    housing_obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(housing_obj, angle_deg=56.0, margin=0.018)

    glass_obj, reticle_obj = _make_scope_glass_and_reticle(
        housing_obj, "Scope6x", reticle_y=-0.008, reticle_z=reticle_z,
        glass_y=-0.132, glass_radius=0.0200, reticle_half=0.0118,
        reticle_mat_name="Mat_WP_Scope6xReticle", reticle_color=(0.98, 0.12, 0.10, 1.0),
    )
    anchors = {"Anchor_Reticle": ((0.0, -0.008, reticle_z), (0.0, 0.0, 0.0))}
    anchor_objs = create_anchor_empties(housing_obj, anchors)
    print(f"[WEAPON V2 CORE] Built {housing_obj.name}: {count_tris([housing_obj, glass_obj, reticle_obj])} tris")
    return housing_obj, anchor_objs, [glass_obj, reticle_obj], {"preserve_existing_uv": False}


def build_mod_quick_mag(att_entry):
    """Ribbed Polymer Quick-Reload Mag w/ Hollow Rubber Ranger-Plate Pull Loop (WP_Mod_QuickMag)."""
    clear_scene()
    parts = []
    # 1. Curved compact PMAG body (0.0 -> -0.094)
    mag_rings = []
    for i in range(8):
        t = i / 7.0
        z = -0.002 - t * 0.092
        cy = -0.014 * (t ** 1.7)
        hx, hy, cham = 0.0124, 0.0252, 0.0030
        mag_rings.append([
            Vector((hx - cham, cy - hy, z)), Vector((hx, cy - hy + cham, z)),
            Vector((hx, cy + hy - cham, z)), Vector((hx - cham, cy + hy, z)),
            Vector((-hx + cham, cy + hy, z)), Vector((-hx, cy + hy - cham, z)),
            Vector((-hx, cy - hy + cham, z)), Vector((-hx + cham, cy - hy, z)),
        ])
    parts.append(make_lofted_profile("QMag_Body", mag_rings, closed_ends=True, mat="Zone_TacticalPolymer", end_bevel=0.0012))
    parts.append(make_hs_box("QMag_Collar", (0.027, 0.053, 0.013), (0, 0, -0.0065), bevel=0.0015, segments=2, mat="Zone_GunmetalSteel"))
    # Waffle grip ribs
    for idx in range(4):
        t = 0.24 + idx * 0.19
        z = -0.002 - t * 0.092
        cy = -0.014 * (t ** 1.7)
        parts.append(make_hs_box(f"QMag_Rib_{idx}", (0.0272, 0.047, 0.0052), (0, cy, z), (-0.18 * t, 0, 0), bevel=0.0009, segments=1, mat="Zone_GripRubber"))
    for sx in (-0.0126, 0.0126):
        parts.append(make_hs_box(f"QMag_Window_{sx:+.3f}", (0.0022, 0.012, 0.032), (sx, -0.005, -0.048), (-0.10, 0, 0), bevel=0.0006, segments=1, mat="Zone_Brass"))

    # 2. Ranger-Plate base collar (seated flush with zero hairline gap!) + TRUE HOLLOW rubberized pull loop
    parts.append(make_hs_box("QMag_Baseplate", (0.029, 0.058, 0.016), (0, -0.015, -0.094), (-0.18, 0, 0), bevel=0.0022, segments=2, mat="Zone_GripRubber"))
    parts.append(make_hs_box("QMag_FrontLeg", (0.022, 0.0075, 0.026), (0, -0.037, -0.111), (-0.20, 0, 0), bevel=0.0015, segments=1, mat="Zone_GripRubber"))
    parts.append(make_hs_box("QMag_RearLeg", (0.022, 0.0075, 0.026), (0, 0.005, -0.113), (-0.16, 0, 0), bevel=0.0015, segments=1, mat="Zone_GripRubber"))
    parts.append(make_hs_box("QMag_PullBar", (0.023, 0.048, 0.009), (0, -0.017, -0.125), (-0.18, 0, 0), bevel=0.0024, segments=2, mat="Zone_GripRubber"))

    obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.018)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris")
    return obj, [], [], {"preserve_existing_uv": False}


def build_mod_laser_sight(att_entry):
    """Compact DBAL/PEQ-Style Tactical Laser/IR Box (WP_Mod_LaserSight, ~70mm).
    Rear ends at y=+0.023m so it clears pistol trigger guards (>14mm) AND fits all side rails cleanly!
    """
    clear_scene()
    parts = []
    rx = math.pi * 0.5
    # Inverted Picatinny clamp at Z=-0.010..0.0 -> drops straight onto right-side or bottom rail!
    parts.extend(make_picatinny_clamp("LS", length_y=0.038, z_base=-0.010, width_x=0.024))
    # Main chamfered tactical enclosure (y=+0.016 to -0.036)
    parts.append(make_hs_box("LS_MainBox", (0.044, 0.052, 0.021), (0, -0.010, -0.020), bevel=0.0024, segments=2, mat="Zone_TacticalPolymer"))
    parts.append(make_hs_box("LS_StepDeck", (0.025, 0.042, 0.008), (0.009, -0.008, -0.030), bevel=0.0014, segments=1, mat="Zone_DarkSteel"))

    # Twin recessed cylindrical laser emitter barrels facing -Y (front tip y=-0.047)
    parts.append(make_hs_cylinder("LS_EmitL", 0.0078, 0.0078, 0.013, 16, (0.011, -0.039, -0.020), (rx, 0, 0), bevel=0.0010, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("LS_LensRed", 0.0052, 0.0052, 0.004, 14, (0.011, -0.045, -0.020), (rx, 0, 0), bevel=0.0, mat="Zone_FiberOpticRed"))
    parts.append(make_hs_cylinder("LS_EmitR", 0.0088, 0.0088, 0.014, 16, (-0.011, -0.040, -0.020), (rx, 0, 0), bevel=0.0010, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("LS_LensIR", 0.0060, 0.0060, 0.004, 14, (-0.011, -0.0455, -0.020), (rx, 0, 0), bevel=0.0, mat="Zone_BoreDark"))
    for gi in range(3):
        parts.append(make_hs_box(f"LS_GripRib_{gi}", (0.003, 0.005, 0.015), (-0.0225, -0.022 + gi * 0.012, -0.020), bevel=0.0005, segments=1, mat="Zone_DarkSteel"))

    # Compact rear battery cap (ends at y=+0.023 — clears Glock trigger guard!), rotary mode dial & button
    parts.append(make_hs_cylinder("LS_BattCap", 0.0084, 0.0080, 0.008, 14, (-0.011, 0.019, -0.020), (rx, 0, 0), bevel=0.0009, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_cylinder("LS_ModeDial", 0.0078, 0.0078, 0.005, 14, (0.011, 0.002, -0.032), bevel=0.0008, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_box("LS_FireButton", (0.013, 0.014, 0.005), (-0.009, 0.000, -0.031), bevel=0.0010, segments=1, mat="Zone_GripRubber"))
    parts.append(make_hs_cylinder("LS_TurretTop", 0.0046, 0.0046, 0.005, 12, (-0.009, -0.019, -0.031), bevel=0.0006, mat="Zone_DarkSteel"))

    obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.018)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris")
    return obj, [], [], {"preserve_existing_uv": False}


def build_mod_vertical_grip(att_entry):
    """Tactical Ribbed Polymer Vertical Foregrip (WP_Mod_VerticalGrip, Anchor_Grip_L centered!)."""
    clear_scene()
    parts = []
    # Inverted Picatinny clamp flush at Z=-0.010..0.0 with dual mounting cross-bolts
    parts.extend(make_picatinny_clamp("VG", length_y=0.044, z_base=-0.010, width_x=0.025))
    parts.append(make_hs_cylinder("VG_Bolt2", 0.0048, 0.0048, 0.030, 12, (0, -0.012, -0.005), (0, math.pi * 0.5, 0), bevel=0.0007, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_box("VG_Collar", (0.032, 0.040, 0.014), (0, 0, -0.015), bevel=0.0022, segments=2, mat="Zone_DarkSteel"))

    # Contoured cylindrical grip shaft (-0.020 -> -0.106)
    parts.append(make_hs_cylinder("VG_CoreShaft", 0.0152, 0.0168, 0.088, 20, (0, 0, -0.063), bevel=0.0014, mat="Zone_TacticalPolymer"))
    # 5 tactile rubberized grip bands
    for idx in range(5):
        gz = -0.032 - idx * 0.0158
        parts.append(make_hs_cylinder(f"VG_Band_{idx}", 0.0176, 0.0176, 0.0085, 20, (0, 0, gz), bevel=0.0012, bevel_segments=1, mat="Zone_GripRubber"))
    # Threaded knurled bottom storage endcap
    parts.append(make_hs_cylinder("VG_Endcap", 0.0170, 0.0148, 0.014, 18, (0, 0, -0.111), bevel=0.0020, bevel_segments=2, mat="Zone_DarkSteel"))

    obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.018)

    # Exact left-hand wrap center!
    anchors = {"Anchor_Grip_L": ((0.0, 0.0, -0.062), (0.0, 0.0, 0.0))}
    anchor_objs = create_anchor_empties(obj, anchors)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris")
    return obj, anchor_objs, [], {"preserve_existing_uv": False}


def build_mod_bipod(att_entry):
    """Tactical Splayed Spring-Loaded Harris-Style Bipod (WP_Mod_Bipod)."""
    clear_scene()
    parts = []
    # Inverted Picatinny clamp + swivel tension cradle (-0.010 -> -0.032)
    parts.extend(make_picatinny_clamp("BP", length_y=0.042, z_base=-0.010, width_x=0.025))
    parts.append(make_hs_box("BP_Cradle", (0.044, 0.038, 0.016), (0, 0, -0.018), bevel=0.0022, segments=2, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("BP_TensionKnob", 0.0075, 0.0075, 0.012, 12, (0, 0.018, -0.024), (math.pi * 0.5, 0, 0), bevel=0.0010, mat="Zone_GunmetalSteel"))

    # Two splayed forward-angled telescopic legs with coil springs & rubber feet (zero collision!)
    for sx in (-1.0, 1.0):
        # Pivot clevis ear
        parts.append(make_hs_box(f"BP_Ear_{sx:+.0f}", (0.012, 0.022, 0.022), (sx * 0.022, 0.0, -0.025), bevel=0.0014, segments=1, mat="Zone_GunmetalSteel"))
        # Leg direction vector: outward X, slightly forward -Y, downward -Z
        leg_start = Vector((sx * 0.026, -0.004, -0.028))
        leg_dir = Vector((sx * 0.42, -0.26, -0.87)).normalized()
        leg_rot = leg_dir.to_track_quat("-Z", "Y").to_euler()

        # Upper outer sleeve tube
        p_up = leg_start + leg_dir * 0.052
        parts.append(make_hs_cylinder(f"BP_Outer_{sx:+.0f}", 0.0078, 0.0082, 0.104, 14, p_up, leg_rot, bevel=0.0008, mat="Zone_DarkSteel"))
        # Notched leg-lock collar
        p_lock = leg_start + leg_dir * 0.106
        parts.append(make_hs_cylinder(f"BP_Lock_{sx:+.0f}", 0.0098, 0.0098, 0.014, 12, p_lock, leg_rot, bevel=0.0008, mat="Zone_GunmetalSteel"))
        # Lower inner telescopic tube
        p_in = leg_start + leg_dir * 0.138
        parts.append(make_hs_cylinder(f"BP_Inner_{sx:+.0f}", 0.0058, 0.0062, 0.064, 12, p_in, leg_rot, bevel=0.0006, mat="Zone_GunmetalSteel"))
        # Flared ridged rubber foot pad
        p_foot = leg_start + leg_dir * 0.172
        parts.append(make_hs_cylinder(f"BP_Foot_{sx:+.0f}", 0.0128, 0.0095, 0.014, 14, p_foot, leg_rot, bevel=0.0018, mat="Zone_GripRubber"))

        # Exposed coiled external tension spring with solid steel core rod + end tabs connecting cradle <-> leg!
        sp_start = Vector((sx * 0.022, 0.015, -0.020))
        sp_end = leg_start + leg_dir * 0.095 + Vector((sx * 0.006, 0.013, 0.0))
        sp_vec = sp_end - sp_start
        sp_len = sp_vec.length
        sp_rot = sp_vec.normalized().to_track_quat("-Z", "Y").to_euler()
        parts.append(make_hs_cylinder(f"BP_SpringCore_{sx:+.0f}", 0.0022, 0.0022, sp_len, 8, sp_start.lerp(sp_end, 0.5), sp_rot, bevel=0.0, mat="Zone_DarkSteel"))
        # Top/bottom end-brackets solidly pinning spring into cradle & leg collar
        parts.append(make_hs_box(f"BP_SpringPinTop_{sx:+.0f}", (0.008, 0.014, 0.006), sp_start - Vector((0, 0.005, 0)), bevel=0.0006, segments=1, mat="Zone_GunmetalSteel"))
        parts.append(make_hs_box(f"BP_SpringPinBot_{sx:+.0f}", (0.010, 0.016, 0.006), sp_end - Vector((sx * 0.003, 0.006, 0)), bevel=0.0006, segments=1, mat="Zone_GunmetalSteel"))
        for ci in range(7):
            t = (ci + 0.5) / 7.0
            cp = sp_start.lerp(sp_end, t)
            parts.append(make_hs_cylinder(f"BP_Spring_{sx:+.0f}_{ci}", 0.0040, 0.0040, 0.0046, 8, cp, sp_rot, bevel=0.0, mat="Zone_HonedSteel"))

    obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.018)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris")
    return obj, [], [], {"preserve_existing_uv": False}


def build_mod_tactical_stock(att_entry):
    """Tactical Cheek-Riser Saddle + QD Sling + Recoil Pad Extension (WP_Mod_TacticalStock).
    Origin (0,0,0) = underside center of cheek-riser saddle; buttplate rear sits at y = +0.070m
    across ALL 5 compatible long guns (Carbine556, Smg9mm, Shotgun12g, DmrSks, Sniper308)!
    """
    clear_scene()
    parts = []
    # 1. Arched polymer cheek-riser saddle (inner gap 48.2mm so it clears AWP bolts & all 5 buttstocks!)
    parts.append(make_hs_box("TS_CheekTop", (0.056, 0.114, 0.016), (0, -0.002, 0.010), bevel=0.0045, segments=2, mat="Zone_TacticalPolymer"))
    parts.append(make_hs_box("TS_CheekPad", (0.049, 0.104, 0.006), (0, -0.002, 0.019), bevel=0.0020, segments=2, mat="Zone_GripRubber"))
    for sx in (-1.0, 1.0):
        # Side skirt walls hugging outside of stock flanks (±0.0272 center, inner face ±0.0241!)
        parts.append(make_hs_box(f"TS_SideWall_{sx:+.0f}", (0.0062, 0.108, 0.040), (sx * 0.0272, -0.002, -0.010), bevel=0.0014, segments=1, mat="Zone_TacticalPolymer"))
        # 2 recessed gunmetal clamping bolts per flank
        for by in (-0.036, 0.030):
            parts.append(make_hs_cylinder(f"TS_Bolt_{sx:+.0f}_{by:+.3f}", 0.0048, 0.0048, 0.0055, 10, (sx * 0.0314, by, -0.016), (0, math.pi * 0.5, 0), bevel=0.0008, mat="Zone_GunmetalSteel"))
        # QD sling swivel socket collar near rear flank
        parts.append(make_hs_cylinder(f"TS_QD_{sx:+.0f}", 0.0068, 0.0068, 0.0060, 12, (sx * 0.0312, 0.046, -0.020), (0, math.pi * 0.5, 0), bevel=0.0008, mat="Zone_DarkSteel"))
        # Rear connector arm linking cheek saddle to rubber recoil extension pad at y = +0.070!
        parts.append(make_hs_box(f"TS_RearArm_{sx:+.0f}", (0.0065, 0.030, 0.014), (sx * 0.0251, 0.062, -0.018), bevel=0.0012, segments=1, mat="Zone_AnodizedAlu"))

    # 2. Contoured ribbed rubber recoil pad extension seated flush behind buttplate (y = +0.071..+0.089!)
    parts.append(make_hs_box("TS_PadCore", (0.050, 0.018, 0.098), (0, 0.080, -0.032), bevel=0.0040, segments=2, mat="Zone_GripRubber"))
    parts.append(make_hs_box("TS_PadBackPlate", (0.048, 0.006, 0.092), (0, 0.072, -0.032), bevel=0.0012, segments=1, mat="Zone_DarkSteel"))
    for i in range(6):
        rz = -0.068 + i * 0.0145
        parts.append(make_hs_box(f"TS_PadRib_{i}", (0.044, 0.0045, 0.0072), (0, 0.0895, rz), bevel=0.0008, segments=1, mat="Zone_TacticalPolymer"))

    obj = join_mesh_objects(parts, att_entry["fbxName"])
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.018)
    print(f"[WEAPON V2 CORE] Built {obj.name}: {count_tris(obj)} tris")
    return obj, [], [], {"preserve_existing_uv": False}


# ---------------------------------------------------------------------------
# 6b. 11 WEAPON-SPECIFIC MAGAZINE MODS (Issue #183 — unique realistic mags!)
# ---------------------------------------------------------------------------

def _finalize_mag_obj(parts, fbx_name):
    obj = join_mesh_objects(parts, fbx_name)
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smart_unwrap_uv(obj, angle_deg=56.0, margin=0.018)
    print(f"[WEAPON V2 CORE] Built weapon-specific mag {obj.name}: {count_tris(obj)} tris")
    return obj, [], [], {"preserve_existing_uv": False}


def _make_oct_mag_body(name, stations, mat="Zone_TacticalPolymer", bevel=0.0010):
    """Lofts a chamfered rectangular magazine tube from stations [(z, cy, hx, hy, cham), ...]."""
    rings = []
    for z, cy, hx, hy, c in stations:
        rings.append([
            Vector((hx - c, cy - hy, z)), Vector((hx, cy - hy + c, z)),
            Vector((hx, cy + hy - c, z)), Vector((hx - c, cy + hy, z)),
            Vector((-hx + c, cy + hy, z)), Vector((-hx, cy + hy - c, z)),
            Vector((-hx, cy - hy + c, z)), Vector((-hx + c, cy - hy, z)),
        ])
    return make_lofted_profile(name, rings, closed_ends=True, mat=mat, end_bevel=bevel)


def build_mod_ext_mag_pistol_9mm(att_entry):
    """33-rd Glock 9mm Extended Stick Magazine (flush against angled grip bottom at z=0!)."""
    clear_scene()
    parts = []
    # Top seating lip seats +4mm inside grip bottom rim (no gap), body extends 124mm down along +18° grip axis
    parts.append(make_hs_box("P9Ext_Lip", (0.0205, 0.0320, 0.010), (0.0, 0.0, 0.002), bevel=0.0012, segments=1, mat="Zone_GunmetalSteel"))
    parts.append(_make_oct_mag_body("P9Ext_Body", [
        ( 0.000, 0.000, 0.0108, 0.0170, 0.0024),
        (-0.042, 0.000, 0.0108, 0.0170, 0.0024),
        (-0.088, 0.000, 0.0108, 0.0170, 0.0024),
        (-0.118, 0.000, 0.0110, 0.0174, 0.0024),
    ], mat="Zone_TacticalPolymer"))
    # Rear brass witness holes + polymer collar bumper + subtle red basepad stripe
    for i in range(6):
        wz = -0.020 - i * 0.014
        parts.append(make_hs_cylinder(f"P9Ext_Wit_{i}", 0.0022, 0.0022, 0.003, 8, (0.0, 0.0172, wz), (math.pi * 0.5, 0, 0), bevel=0.0, mat="Zone_Brass"))
    for idx in range(4):
        rz = -0.016 - idx * 0.024
        parts.append(make_hs_box(f"P9Ext_Rib_{idx}", (0.0226, 0.0315, 0.0040), (0.0, 0.0, rz), bevel=0.0007, segments=1, mat="Zone_GripRubber"))
    parts.append(make_hs_box("P9Ext_BaseCollar", (0.0248, 0.0410, 0.010), (0.0, 0.001, -0.120), bevel=0.0018, segments=2, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("P9Ext_RedBand", (0.0254, 0.0402, 0.0032), (0.0, 0.001, -0.113), bevel=0.0006, segments=1, mat="Zone_AccentRed"))
    parts.append(make_hs_box("P9Ext_Basepad", (0.0256, 0.0435, 0.009), (0.0, 0.002, -0.127), bevel=0.0018, segments=2, mat="Zone_GripRubber"))
    return _finalize_mag_obj(parts, att_entry["fbxName"])


def build_mod_quick_mag_pistol_9mm(att_entry):
    """Glock 17+2 Tactical Weighted Aluminum Speed-Basepad w/ Pull Tab."""
    clear_scene()
    parts = []
    # Flared aluminum competition magwell basepad extending cleanly ~36mm below grip rim
    parts.append(make_hs_box("P9Q_Neck", (0.0218, 0.0365, 0.012), (0.0, 0.0, -0.001), bevel=0.0014, segments=1, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_box("P9Q_Pad", (0.0268, 0.0470, 0.018), (0.0, 0.002, -0.014), bevel=0.0028, segments=2, mat="Zone_AnodizedAlu"))
    for sx in (-1.0, 1.0):
        parts.append(make_hs_box(f"P9Q_Ser_{sx:+.0f}_0", (0.0028, 0.032, 0.0032), (sx * 0.0138, 0.002, -0.011), bevel=0.0005, segments=1, mat="Zone_GripRubber"))
        parts.append(make_hs_box(f"P9Q_Ser_{sx:+.0f}_1", (0.0028, 0.032, 0.0032), (sx * 0.0138, 0.002, -0.018), bevel=0.0005, segments=1, mat="Zone_GripRubber"))
    parts.append(make_hs_box("P9Q_RedStripe", (0.0274, 0.0445, 0.0034), (0.0, 0.002, -0.023), bevel=0.0006, segments=1, mat="Zone_AccentRed"))
    # Low-profile braided rubber pull-loop for rapid mag-pouch extraction
    parts.append(make_hs_box("P9Q_LoopF", (0.017, 0.0055, 0.014), (0.0, -0.012, -0.031), bevel=0.0012, segments=1, mat="Zone_GripRubber"))
    parts.append(make_hs_box("P9Q_LoopR", (0.017, 0.0055, 0.014), (0.0,  0.016, -0.031), bevel=0.0012, segments=1, mat="Zone_GripRubber"))
    parts.append(make_hs_box("P9Q_LoopBar", (0.018, 0.034, 0.0062), (0.0, 0.002, -0.038), bevel=0.0016, segments=2, mat="Zone_GripRubber"))
    return _finalize_mag_obj(parts, att_entry["fbxName"])


def build_mod_ext_mag_smg_9mm(att_entry):
    """50-rd 9mm HK MP5 Tactical Drum Magazine w/ Feed Tower (clears VerticalGrip!)."""
    clear_scene()
    parts = []
    rx = math.pi * 0.5
    # Narrow steel feed tower seating deep inside MP5 magwell (z=+0.016 -> -0.048)
    parts.append(make_hs_box("MP5D_Tower", (0.0218, 0.0355, 0.068), (0.0, 0.0, -0.018), bevel=0.0016, segments=2, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_box("MP5D_Collar", (0.0258, 0.0405, 0.012), (0.0, 0.0, -0.046), bevel=0.0014, segments=1, mat="Zone_DarkSteel"))
    # Compact cylindrical 9mm drum body (radius 0.052m -> width X=0.104, depth Y=0.052, clears trigger guard & VerticalGrip!)
    cy, cz = -0.006, -0.098
    parts.append(make_hs_cylinder("MP5D_Drum", 0.052, 0.052, 0.050, 24, (0.0, cy, cz), (rx, 0, 0), bevel=0.0028, bevel_segments=2, mat="Zone_TacticalPolymer"))
    parts.append(make_hs_cylinder("MP5D_RearPlate", 0.046, 0.044, 0.008, 22, (0.0, cy + 0.026, cz), (rx, 0, 0), bevel=0.0014, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("MP5D_WinderHub", 0.018, 0.016, 0.012, 16, (0.0, cy - 0.027, cz), (rx, 0, 0), bevel=0.0014, mat="Zone_GunmetalSteel"))
    parts.append(make_hs_box("MP5D_WinderBar", (0.032, 0.006, 0.009), (0.0, cy - 0.032, cz), (0.0, 0.35, 0.0), bevel=0.0010, segments=1, mat="Zone_DarkSteel"))
    # Radial molded strengthening spokes + tactical red ring marker
    for i in range(6):
        ang = 2.0 * math.pi * i / 6
        parts.append(make_hs_box(
            f"MP5D_Spoke_{i}",
            (0.0065, 0.0535, 0.022),
            (math.cos(ang) * 0.032, cy, cz + math.sin(ang) * 0.032),
            (0.0, -ang + math.pi * 0.5, 0.0),
            bevel=0.0008, segments=1, mat="Zone_GripRubber",
        ))
    parts.append(make_hs_cylinder("MP5D_RedRing", 0.026, 0.026, 0.004, 16, (0.0, cy + 0.0295, cz), (rx, 0, 0), bevel=0.0006, mat="Zone_AccentRed"))
    return _finalize_mag_obj(parts, att_entry["fbxName"])


def build_mod_quick_mag_smg_9mm(att_entry):
    """Coupled Dual Curved 9mm MP5 Steel Magazines w/ Twin Clamp & Pull Tabs."""
    clear_scene()
    parts = []
    # Main mag centered at x=0 (in magwell), secondary spare mag coupled on right flank (-X Blender, x=-0.031)
    for tag, ox, z_off, tape_mat in (("Main", 0.0, 0.0, "Zone_GripRubber"), ("Spare", -0.031, -0.016, "Zone_AccentRed")):
        rings = []
        for k in range(7):
            t = k / 6.0
            mz = 0.014 + z_off - t * 0.165
            my = -(t * t) * 0.036 - t * 0.008
            rings.append([
                (ox - 0.0108, my - 0.0175, mz), (ox + 0.0108, my - 0.0175, mz),
                (ox + 0.0108, my + 0.0175, mz), (ox - 0.0108, my + 0.0175, mz),
            ])
        parts.append(make_lofted_profile(f"MP5Q_Mag_{tag}", rings, closed_ends=True, mat="Zone_GunmetalSteel", end_bevel=0.0012))
        parts.append(make_hs_box(f"MP5Q_BP_{tag}", (0.024, 0.039, 0.008), (ox, -0.045, -0.151 + z_off), (0.34, 0, 0), bevel=0.0012, segments=1, mat="Zone_TacticalPolymer"))
        parts.append(make_hs_box(f"MP5Q_Tape_{tag}", (0.0235, 0.037, 0.012), (ox, -0.024, -0.098 + z_off), (0.20, 0, 0), bevel=0.0008, segments=1, mat=tape_mat))
        # Exposed brass 9mm dummy top round on spare coupled magazine!
        if tag == "Spare":
            parts.append(make_hs_cylinder("MP5Q_TopRound", 0.0046, 0.0038, 0.027, 10, (ox, 0.0, 0.017 + z_off), (math.pi * 0.5, 0, 0), bevel=0.0006, mat="Zone_Brass"))
        # Pull loop at bottom of each curved mag
        parts.append(make_hs_box(f"MP5Q_LoopF_{tag}", (0.018, 0.006, 0.018), (ox, -0.059, -0.163 + z_off), (0.34, 0, 0), bevel=0.0010, segments=1, mat="Zone_GripRubber"))
        parts.append(make_hs_box(f"MP5Q_LoopR_{tag}", (0.018, 0.006, 0.018), (ox, -0.034, -0.172 + z_off), (0.34, 0, 0), bevel=0.0010, segments=1, mat="Zone_GripRubber"))
        parts.append(make_hs_box(f"MP5Q_LoopBar_{tag}", (0.019, 0.034, 0.007), (ox, -0.050, -0.178 + z_off), (0.34, 0, 0), bevel=0.0014, segments=2, mat="Zone_GripRubber"))
    # Twin machined aluminum magazine coupler clamps binding both curved MP5 mags
    for cz_c, cy_c in ((-0.052, -0.008), (-0.098, -0.020)):
        parts.append(make_hs_box(f"MP5Q_Clamp_{cz_c:.3f}", (0.058, 0.038, 0.018), (-0.0155, cy_c, cz_c), (0.16, 0, 0), bevel=0.0018, segments=1, mat="Zone_AnodizedAlu"))
    parts.append(make_hs_cylinder("MP5Q_ClampBolt", 0.0044, 0.0044, 0.062, 10, (-0.0155, -0.014, -0.075), (0, math.pi * 0.5, 0), bevel=0.0006, mat="Zone_DarkSteel"))
    return _finalize_mag_obj(parts, att_entry["fbxName"])


def build_mod_ext_mag_shotgun_12g(att_entry):
    """12G +2/+3 Under-Barrel Tubular Magazine Extension (threads onto SG_MagTube front!)."""
    clear_scene()
    parts = []
    rx = math.pi * 0.5
    # Origin (0,0,0) = exact front end of SG_MagTube (y=-0.6335, z=+0.048); barrel center is at z=+0.030!
    # Knurled steel coupling nut threading onto SG_MagTube
    parts.append(make_hs_cylinder("SGExt_Coupler", 0.0156, 0.0156, 0.026, 18, (0.0, -0.010, 0.0), (rx, 0, 0), bevel=0.0012, mat="Zone_DarkSteel"))
    for i in range(6):
        ang = 2.0 * math.pi * i / 6
        parts.append(make_hs_box(
            f"SGExt_Rib_{i}",
            (0.0032, 0.020, 0.0028),
            (math.cos(ang) * 0.0155, -0.010, math.sin(ang) * 0.0155),
            (0.0, ang, 0.0),
            bevel=0.0004, segments=1, mat="Zone_GunmetalSteel",
        ))
    # Main 12-gauge extension tube extending 118mm forward along -Y (clears MuzzleBrake at z=+0.030!)
    parts.append(make_hs_cylinder("SGExt_Tube", 0.0124, 0.0124, 0.104, 18, (0.0, -0.068, 0.0), (rx, 0, 0), bevel=0.0008, mat="Zone_GunmetalSteel"))
    # Barrel-to-extension machined clamp strap embracing SG_Barrel (placed at y_local=-0.014 -> clears BOTH SG_BarrelClamp & MuzzleBrake!)
    parts.append(make_hs_box("SGExt_ClampBody", (0.029, 0.015, 0.056), (0.0, -0.014, 0.015), bevel=0.0020, segments=2, mat="Zone_DarkSteel"))
    parts.append(make_hs_cylinder("SGExt_ClampBolt", 0.0044, 0.0044, 0.033, 10, (0.0, -0.014, 0.015), (0, math.pi * 0.5, 0), bevel=0.0006, mat="Zone_HonedSteel"))
    # Knurled matte red-banded front endcap + spring detent (y_local=-0.123 -> 21mm ahead of MuzzleBrake!)
    parts.append(make_hs_cylinder("SGExt_RedBand", 0.0132, 0.0132, 0.0045, 16, (0.0, -0.114, 0.0), (rx, 0, 0), bevel=0.0005, mat="Zone_AccentRed"))
    parts.append(make_hs_cylinder("SGExt_Endcap", 0.0138, 0.0128, 0.018, 18, (0.0, -0.123, 0.0), (rx, 0, 0), bevel=0.0018, bevel_segments=2, mat="Zone_DarkSteel"))
    return _finalize_mag_obj(parts, att_entry["fbxName"])


def build_mod_ext_mag_carbine_556(att_entry):
    """60-rd 5.56 SureFire-Style Quad-Stack Casket Curved High-Capacity Magazine."""
    clear_scene()
    parts = []
    # Narrow upper STANAG feed neck seats straight inside M4A1 magwell (+26mm upward!)
    parts.append(make_hs_box("C556E_FeedNeck", (0.0192, 0.058, 0.048), (0.0, -0.002, 0.006), bevel=0.0014, segments=1, mat="Zone_GunmetalSteel"))
    # Flared quad-stack casket body widening dramatically below the magwell (unmistakable 60-rd silhouette!)
    parts.append(_make_oct_mag_body("C556E_Casket", [
        (-0.014, -0.002, 0.0124, 0.029, 0.0028),
        (-0.036, -0.006, 0.0218, 0.031, 0.0042),
        (-0.072, -0.014, 0.0242, 0.0315, 0.0045),
        (-0.116, -0.025, 0.0242, 0.0315, 0.0045),
        (-0.148, -0.034, 0.0236, 0.031, 0.0042),
    ], mat="Zone_TacticalPolymer"))
    # Vertical strengthening flutes & horizontal grip ribs along both wide casket flanks
    for sx in (-1.0, 1.0):
        for dy in (-0.015, 0.004):
            parts.append(make_hs_box(f"C556E_Flute_{sx:+.0f}_{dy:+.3f}", (0.0032, 0.009, 0.098), (sx * 0.0240, dy - 0.018, -0.092), (-0.22, 0, 0), bevel=0.0006, segments=1, mat="Zone_DarkSteel"))
        parts.append(make_hs_box(f"C556E_Wit_{sx:+.0f}", (0.0024, 0.011, 0.046), (sx * 0.0245, -0.022, -0.094), (-0.22, 0, 0), bevel=0.0005, segments=1, mat="Zone_Brass"))
    # Heavy rubberized floorplate + tactical red high-cap ID stripe
    parts.append(make_hs_box("C556E_RedBand", (0.0496, 0.064, 0.0055), (0.0, -0.033, -0.140), (-0.24, 0, 0), bevel=0.0008, segments=1, mat="Zone_AccentRed"))
    parts.append(make_hs_box("C556E_Basepad", (0.0510, 0.068, 0.016), (0.0, -0.036, -0.152), (-0.24, 0, 0), bevel=0.0024, segments=2, mat="Zone_GripRubber"))
    return _finalize_mag_obj(parts, att_entry["fbxName"])


def build_mod_quick_mag_carbine_556(att_entry):
    """Coupled Dual 5.56 Waffle-Ribbed PMAGs w/ Aluminum Clamp & Hollow Ranger Pull Loop."""
    clear_scene()
    parts = []
    # Main PMAG at x=0 (seats +26mm into magwell!), coupled spare PMAG at x=-0.034 (right side)
    for tag, ox, z_off, band_mat in (("Main", 0.0, 0.0, "Zone_GripRubber"), ("Spare", -0.034, -0.020, "Zone_AccentRed")):
        body_obj = _make_oct_mag_body(f"C556Q_Body_{tag}", [
            ( 0.026 + z_off,  0.000, 0.0108, 0.0285, 0.0026),
            (-0.014 + z_off, -0.001, 0.0118, 0.0285, 0.0028),
            (-0.056 + z_off, -0.007, 0.0120, 0.0285, 0.0028),
            (-0.104 + z_off, -0.018, 0.0120, 0.0285, 0.0028),
        ], mat="Zone_TacticalPolymer")
        if abs(ox) > 1e-6:
            for v in body_obj.data.vertices:
                v.co.x += ox
            body_obj.data.update()
        parts.append(body_obj)
        for idx in range(4):
            t = 0.25 + idx * 0.20
            rz = -0.004 + z_off - t * 0.098
            cy = -0.018 * (t ** 1.65)
            parts.append(make_hs_box(f"C556Q_Rib_{tag}_{idx}", (0.0258, 0.052, 0.0052), (ox, cy, rz), (-0.18 * t, 0, 0), bevel=0.0008, segments=1, mat=band_mat if idx == 3 else "Zone_GripRubber"))
        if tag == "Spare":
            parts.append(make_hs_box("C556Q_BrassTop", (0.011, 0.044, 0.006), (ox, 0.0, 0.028 + z_off), bevel=0.0010, segments=1, mat="Zone_Brass"))
        # Ranger-Plate hollow pull loop
        parts.append(make_hs_box(f"C556Q_BP_{tag}", (0.027, 0.060, 0.013), (ox, -0.019, -0.108 + z_off), (-0.20, 0, 0), bevel=0.0020, segments=2, mat="Zone_GripRubber"))
        parts.append(make_hs_box(f"C556Q_LoopF_{tag}", (0.021, 0.007, 0.024), (ox, -0.041, -0.123 + z_off), (-0.20, 0, 0), bevel=0.0012, segments=1, mat="Zone_GripRubber"))
        parts.append(make_hs_box(f"C556Q_LoopR_{tag}", (0.021, 0.007, 0.024), (ox,  0.001, -0.125 + z_off), (-0.18, 0, 0), bevel=0.0012, segments=1, mat="Zone_GripRubber"))
        parts.append(make_hs_box(f"C556Q_LoopBar_{tag}", (0.022, 0.048, 0.0085), (ox, -0.021, -0.136 + z_off), (-0.20, 0, 0), bevel=0.0020, segments=2, mat="Zone_GripRubber"))
    # Twin anodized magazine coupler clamp binding both PMAGs
    for cz_c, cy_c in ((-0.052, -0.006), (-0.088, -0.015)):
        parts.append(make_hs_box(f"C556Q_Clamp_{cz_c:.3f}", (0.064, 0.058, 0.016), (-0.017, cy_c, cz_c), (-0.14, 0, 0), bevel=0.0018, segments=1, mat="Zone_AnodizedAlu"))
    parts.append(make_hs_cylinder("C556Q_Bolt", 0.0046, 0.0046, 0.068, 10, (-0.017, -0.010, -0.070), (0, math.pi * 0.5, 0), bevel=0.0006, mat="Zone_GunmetalSteel"))
    return _finalize_mag_obj(parts, att_entry["fbxName"])


def build_mod_ext_mag_dmr_sks(att_entry):
    """Compact 15-rd Modern Black 7.62x39mm SKS Extended Box Magazine (short ~2.5cm extension, 0 gap!)."""
    clear_scene()
    parts = []
    pitch = -0.14
    # Flush seating collar inside SKS_Magwell (z=+0.014 -> -0.008; weapon z=+0.058 -> +0.036)
    parts.append(make_hs_box("SKSE_Neck", (0.0260, 0.104, 0.024), (0.0, -0.002, 0.004), bevel=0.0014, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("SKSE_Duckbill", (0.020, 0.028, 0.014), (0.0, -0.042, 0.004), (-0.22, 0, 0), bevel=0.0012, segments=1, mat="Zone_GunmetalSteel"))
    # Tilted parallel stations so bottom face, red band & basepad are 100% flush (0 wedge gap!)
    parts.append(_make_tilted_oct_mag_body("SKSE_Body", [
        (-0.002, -0.001, 0.0138, 0.0455, 0.0026, 0.0),
        (-0.026, -0.005, 0.0138, 0.0420, 0.0026, pitch * 0.5),
        (-0.050, -0.010, 0.0138, 0.0390, 0.0026, pitch * 0.85),
        (-0.072, -0.015, 0.0140, 0.0365, 0.0026, pitch),
    ], mat="Zone_TacticalPolymer"))
    # 3 crisp dark steel reinforcement ribs parallel to tilt
    for idx, (rz, cy, hy, rp) in enumerate((
        (-0.022, -0.004, 0.0405, pitch * 0.45),
        (-0.040, -0.008, 0.0382, pitch * 0.72),
        (-0.057, -0.012, 0.0362, pitch * 0.92),
    )):
        parts.append(make_hs_box(f"SKSE_Rib_{idx}", (0.0294, hy * 1.92, 0.0044), (0.0, cy, rz), (rp, 0, 0), bevel=0.0007, segments=1, mat="Zone_DarkSteel"))
    # Subtle red capacity band + rubberized bumper seated flush with 3mm overlap into tilted body bottom!
    parts.append(make_hs_box("SKSE_RedBand", (0.0298, 0.072, 0.0038), (0.0, -0.015, -0.0685), (pitch, 0, 0), bevel=0.0005, segments=1, mat="Zone_AccentRed"))
    parts.append(make_hs_box("SKSE_Basepad", (0.0310, 0.076, 0.0120), (0.0, -0.015, -0.0748), (pitch, 0, 0), bevel=0.0018, segments=2, mat="Zone_GripRubber"))
    return _finalize_mag_obj(parts, att_entry["fbxName"])


def build_mod_quick_mag_dmr_sks(att_entry):
    """Ultra-Compact 10-rd Modern Black 7.62x39 SKS Low-Profile Quick-Swap Mag (0 gap, NO dangling loop!)."""
    clear_scene()
    parts = []
    pitch = -0.10
    # Flush seating collar inside SKS_Magwell (z=+0.014 -> -0.008)
    parts.append(make_hs_box("SKSQ_Neck", (0.0260, 0.102, 0.022), (0.0, -0.001, 0.004), bevel=0.0014, segments=1, mat="Zone_DarkSteel"))
    parts.append(make_hs_box("SKSQ_Duckbill", (0.020, 0.026, 0.013), (0.0, -0.040, 0.004), (-0.20, 0, 0), bevel=0.0012, segments=1, mat="Zone_GunmetalSteel"))
    # Ultra-compact body almost flush with standard 10-rd mag; tilted parallel bottom guarantees 0 wedge gap!
    parts.append(_make_tilted_oct_mag_body("SKSQ_Body", [
        (-0.002, -0.001, 0.0138, 0.0445, 0.0026, 0.0),
        (-0.028, -0.004, 0.0138, 0.0400, 0.0026, pitch * 0.6),
        (-0.052, -0.009, 0.0140, 0.0360, 0.0026, pitch),
    ], mat="Zone_TacticalPolymer"))
    # Tactile rubberized speed-grip sleeve + crisp dark steel vertical grab bars (visually distinct from ExtMag!)
    parts.append(make_hs_box("SKSQ_GripSleeve", (0.0306, 0.068, 0.024), (0.0, -0.006, -0.034), (pitch * 0.8, 0, 0), bevel=0.0016, segments=1, mat="Zone_GripRubber"))
    for sx in (-1.0, 1.0):
        for gi in range(3):
            parts.append(make_hs_box(f"SKSQ_SlotRib_{sx:+.0f}_{gi}", (0.0024, 0.009, 0.019), (sx * 0.0158, -0.022 + gi * 0.016, -0.034), (pitch * 0.8, 0, 0), bevel=0.0005, segments=1, mat="Zone_GunmetalSteel"))
    # Flush low-profile speed basepad overlapping 4mm up into body bottom + subtle molded front finger lip!
    parts.append(make_hs_box("SKSQ_Basepad", (0.0322, 0.075, 0.0110), (0.0, -0.009, -0.0545), (pitch, 0, 0), bevel=0.0018, segments=2, mat="Zone_GripRubber"))
    parts.append(make_hs_box("SKSQ_FingerLip", (0.0260, 0.010, 0.0085), (0.0, -0.0445, -0.0510), (pitch, 0, 0), bevel=0.0014, segments=1, mat="Zone_DarkSteel"))
    return _finalize_mag_obj(parts, att_entry["fbxName"])


def build_mod_ext_mag_sniper_308(att_entry):
    """10-rd .308 Win Accuracy International Extended Steel Box Magazine (exact AWP footprint!)."""
    clear_scene()
    parts = []
    # Matches AWP_Magazine width=0.028, depth=0.092; extends deeper down (-0.160m from Anchor_Mag!)
    parts.append(make_hs_box("AWPE_Body", (0.0282, 0.092, 0.164), (0.0, 0.0, -0.072), bevel=0.0022, segments=2, mat="Zone_GunmetalSteel"))
    for sx in (-0.0148, 0.0148):
        for dy in (-0.024, 0.0, 0.024):
            parts.append(make_hs_box(f"AWPE_Flute_{sx:+.3f}_{dy:+.3f}", (0.0024, 0.010, 0.132), (sx, dy, -0.074), bevel=0.0005, segments=1, mat="Zone_DarkSteel"))
        # Brass .308 witness indicator slits
        parts.append(make_hs_box(f"AWPE_Wit_{sx:+.3f}", (0.0026, 0.008, 0.044), (sx, 0.035, -0.105), bevel=0.0004, segments=1, mat="Zone_Brass"))
    # Extended reinforced steel floorplate + subtle tactical red match band
    parts.append(make_hs_box("AWPE_RedBand", (0.0318, 0.096, 0.0050), (0.0, 0.0, -0.146), bevel=0.0008, segments=1, mat="Zone_AccentRed"))
    parts.append(make_hs_box("AWPE_Basepad", (0.0324, 0.099, 0.014), (0.0, 0.0, -0.156), bevel=0.0020, segments=2, mat="Zone_DarkSteel"))
    return _finalize_mag_obj(parts, att_entry["fbxName"])


def build_mod_quick_mag_sniper_308(att_entry):
    """5-rd .308 Win AI Tactical Fast-Swap Magazine w/ Grip Sleeve & Heavy Pull Loop."""
    clear_scene()
    parts = []
    # Exact 5-rd AWP body height (-0.098m from Anchor_Mag) + ribbed rubber grip sleeve + heavy base pull loop
    parts.append(make_hs_box("AWPQ_Body", (0.0282, 0.092, 0.104), (0.0, 0.0, -0.044), bevel=0.0022, segments=2, mat="Zone_GunmetalSteel"))
    for sx in (-0.0148, 0.0148):
        parts.append(make_hs_box(f"AWPQ_Rib_{sx:+.3f}", (0.0022, 0.016, 0.072), (sx, 0.0, -0.042), bevel=0.0005, segments=1, mat="Zone_DarkSteel"))
    for idx in range(2):
        parts.append(make_hs_box(f"AWPQ_Band_{idx}", (0.0314, 0.095, 0.009), (0.0, 0.0, -0.068 - idx * 0.016), bevel=0.0012, segments=1, mat="Zone_GripRubber"))
    parts.append(make_hs_box("AWPQ_Basepad", (0.0328, 0.099, 0.014), (0.0, 0.0, -0.096), bevel=0.0022, segments=2, mat="Zone_GripRubber"))
    # Robust front-to-rear Ranger pull loop sized for gloved bolt-action reloads
    parts.append(make_hs_box("AWPQ_LoopF", (0.025, 0.009, 0.025), (0.0, -0.036, -0.112), bevel=0.0014, segments=1, mat="Zone_GripRubber"))
    parts.append(make_hs_box("AWPQ_LoopR", (0.025, 0.009, 0.025), (0.0,  0.036, -0.112), bevel=0.0014, segments=1, mat="Zone_GripRubber"))
    parts.append(make_hs_box("AWPQ_LoopBar", (0.026, 0.082, 0.0095), (0.0, 0.0, -0.125), bevel=0.0022, segments=2, mat="Zone_GripRubber"))
    return _finalize_mag_obj(parts, att_entry["fbxName"])


# ---------------------------------------------------------------------------
# Dispatcher for build_weapons_v2.py
# ---------------------------------------------------------------------------

def build_weapon_asset(weapon_entry, repo_root=REPO_ROOT):
    wid = weapon_entry["weaponId"]
    if wid == "gun_carbine_556":
        return build_cc0_carbine_556(weapon_entry, repo_root)
    if wid == "melee_fire_axe":
        return build_fire_axe(weapon_entry)
    if wid == "gun_pistol_9mm":
        return build_cc0_pistol_9mm(weapon_entry, repo_root)
    if wid == "gun_smg_9mm":
        return build_smg_9mm(weapon_entry)
    if wid == "gun_shotgun_12g":
        return build_shotgun_12g(weapon_entry)
    if wid == "melee_combat_knife":
        return build_combat_knife(weapon_entry)
    if wid == "melee_crowbar":
        return build_crowbar(weapon_entry)
    if wid == "melee_police_baton":
        return build_police_baton(weapon_entry)
    if wid == "melee_machete":
        return build_machete(weapon_entry)
    if wid == "melee_pipe_wrench":
        return build_pipe_wrench(weapon_entry)
    if wid == "melee_baseball_bat":
        return build_baseball_bat(weapon_entry)
    if wid == "melee_sledgehammer":
        return build_sledgehammer(weapon_entry)
    if wid == "gun_dmr_sks":
        return build_dmr_sks(weapon_entry)
    if wid == "gun_sniper_308":
        return build_sniper_308(weapon_entry)
    raise NotImplementedError(f"Unknown weaponId '{wid}'.")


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
    if iid == "mod_muzzle_brake":
        return build_mod_muzzle_brake(att_entry)
    if iid == "mod_scope_3x":
        return build_mod_scope_3x(att_entry)
    if iid == "mod_scope_6x":
        return build_mod_scope_6x(att_entry)
    if iid == "mod_quick_mag":
        return build_mod_quick_mag(att_entry)
    if iid == "mod_laser_sight":
        return build_mod_laser_sight(att_entry)
    if iid == "mod_vertical_grip":
        return build_mod_vertical_grip(att_entry)
    if iid == "mod_bipod":
        return build_mod_bipod(att_entry)
    if iid == "mod_tactical_stock":
        return build_mod_tactical_stock(att_entry)
    if iid == "mod_extended_mag_pistol_9mm":
        return build_mod_ext_mag_pistol_9mm(att_entry)
    if iid == "mod_quick_mag_pistol_9mm":
        return build_mod_quick_mag_pistol_9mm(att_entry)
    if iid == "mod_extended_mag_smg_9mm":
        return build_mod_ext_mag_smg_9mm(att_entry)
    if iid == "mod_quick_mag_smg_9mm":
        return build_mod_quick_mag_smg_9mm(att_entry)
    if iid == "mod_extended_mag_shotgun_12g":
        return build_mod_ext_mag_shotgun_12g(att_entry)
    if iid == "mod_extended_mag_carbine_556":
        return build_mod_ext_mag_carbine_556(att_entry)
    if iid == "mod_quick_mag_carbine_556":
        return build_mod_quick_mag_carbine_556(att_entry)
    if iid == "mod_extended_mag_dmr_sks":
        return build_mod_ext_mag_dmr_sks(att_entry)
    if iid == "mod_quick_mag_dmr_sks":
        return build_mod_quick_mag_dmr_sks(att_entry)
    if iid == "mod_extended_mag_sniper_308":
        return build_mod_ext_mag_sniper_308(att_entry)
    if iid == "mod_quick_mag_sniper_308":
        return build_mod_quick_mag_sniper_308(att_entry)
    raise NotImplementedError(f"Unknown attachment '{iid}'.")
