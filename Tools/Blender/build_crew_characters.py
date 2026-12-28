"""
ZSE Crew Specialists v3 Character Builder (Blender 5.0 + MPFB 2.0 CC0)
STRICT SINGLE-OWNER EXPORTER for the 5 Hub-Bunker Crew FBXs (Issue #176):
  - Char_Crew_Medic.fbx     (Dr. Lukas Weber — field jacket, knit sweater, stethoscope, red cross patch)
  - Char_Crew_Weapons.fbx   (Klara Novak — low bun, shooting glasses on forehead, tactical sling & pouch)
  - Char_Crew_Armor.fbx     (Sven Richter — short beard, heavy charcoal plate carrier vest)
  - Char_Crew_Cook.fbx      (Hannah Beck — olive headscarf, auburn bun, flannel shirt, waxed canvas apron)
  - Char_Crew_Mechanic.fbx  (Marek Kowalski — rugged graying hair, grease-stained zip work jacket)

Reuses pure export-free helpers (char_v3_core, char_v3_baker, char_v3_gearkit, char_v3_lookdev)
without modifying build_characters_rigged.py's 14-FBX single-owner set.

Run via:
  blender --background --python Tools/Blender/build_crew_characters.py -- \
      --out Assets/_Project/Art/Models/CharactersAndWeapons \
      --tex Assets/_Project/Art/Textures/Characters \
      --preview Temp/CrewV3Verify \
      --only all
"""

import argparse
import math
import os
import sys
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Euler, Matrix

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import char_v3_core as v3
import char_v3_baker as baker
import char_v3_gearkit as gearkit
import char_v3_lookdev as lookdev


# ---------------------------------------------------------------------------
# Low-level Material & Geometry Helpers
# ---------------------------------------------------------------------------

def _load_image_cached(path, colorspace="sRGB"):
    if not path or not os.path.exists(path):
        return None
    abs_p = os.path.abspath(path)
    for img in bpy.data.images:
        if os.path.abspath(bpy.path.abspath(img.filepath)) == abs_p:
            return img
    img = bpy.data.images.load(abs_p)
    try:
        img.colorspace_settings.name = colorspace
    except Exception:
        pass
    return img


def _set_smooth(obj, smooth=True):
    if obj and obj.type == "MESH":
        for p in obj.data.polygons:
            p.use_smooth = smooth


def _assign_mat(obj, mat):
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def _clean_bone_only_vgroups(mesh_obj):
    for vg in list(mesh_obj.vertex_groups):
        if not vg.name.startswith("mixamorig:"):
            mesh_obj.vertex_groups.remove(vg)
    bpy.ops.object.select_all(action="DESELECT")
    mesh_obj.select_set(True)
    bpy.context.view_layer.objects.active = mesh_obj
    if mesh_obj.vertex_groups:
        bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
        bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)


def _bind_rigid_to_bones(mesh_obj, rig_obj, bone_weights):
    mesh_obj.vertex_groups.clear()
    all_v = [v.index for v in mesh_obj.data.vertices]
    total = sum(w for _, w in bone_weights)
    for bname, w in bone_weights:
        vg = mesh_obj.vertex_groups.new(name=bname)
        vg.add(all_v, w / max(1e-6, total), "REPLACE")
    mesh_obj.parent = rig_obj
    arm = mesh_obj.modifiers.new("Armature", "ARMATURE")
    arm.object = rig_obj
    arm.use_vertex_groups = True


def _join_objs(objs, final_name):
    objs = [o for o in objs if o is not None]
    if not objs:
        return None
    for o in objs:
        v3.ensure_canonical_uvmap(o)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    res = bpy.context.view_layer.objects.active
    res.name = final_name
    res.data.name = final_name + "_Mesh"
    return res


def _decimate_to_tris(obj, target_tris):
    if obj is None or obj.type != "MESH" or target_tris <= 0:
        return 0
    cur_tris = v3.count_tris(obj)
    if cur_tris <= int(target_tris):
        return cur_tris
    saved_parent = obj.parent
    saved_arms = [(m.name, m.object) for m in obj.modifiers if m.type == "ARMATURE"]
    for m in list(obj.modifiers):
        if m.type == "ARMATURE":
            obj.modifiers.remove(m)
    obj.parent = None
    ratio = max(0.08, min(0.99, float(target_tris) / float(cur_tris)))
    dec = obj.modifiers.new("V3_CrewDecimate", "DECIMATE")
    dec.decimate_type = "COLLAPSE"
    dec.ratio = ratio
    dec.delimit = {"MATERIAL"}
    dec.use_collapse_triangulate = False
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=dec.name)
    _set_smooth(obj, True)
    v3.ensure_canonical_uvmap(obj)
    if saved_parent is not None:
        obj.parent = saved_parent
    for aname, aobj in saved_arms:
        am = obj.modifiers.new(aname, "ARMATURE")
        am.object = aobj
        am.use_vertex_groups = True
    return v3.count_tris(obj)


def _trim_hidden_body_keep_head_and_hands(head_obj, rig, target_tris=6400):
    """Keeps full front/back skull, ears, full neck, collarbone V-neck skin & BOTH bare human hands."""
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_y, eye_z = eye_l.y, eye_l.z
    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z

    hand_vg_idxs = {
        vg.index for vg in head_obj.vertex_groups
        if "hand" in vg.name.lower() or "forearm" in vg.name.lower()
    }
    bm = bmesh.new()
    bm.from_mesh(head_obj.data)
    dvert_layer = bm.verts.layers.deform.active
    del_f = []
    for f in bm.faces:
        c = f.calc_center_median()
        if c.z >= neck_z - 0.025:
            continue
        if c.y < 0.068 and abs(c.x) < 0.140 and c.z >= 1.33:
            continue
        # Preserve bare hands & wrist bridge down inside cuff
        if dvert_layer is not None and hand_vg_idxs:
            if any(gi in v[dvert_layer] and v[dvert_layer][gi] > 0.18 for v in f.verts for gi in hand_vg_idxs):
                continue
        del_f.append(f)
    if del_f:
        bmesh.ops.delete(bm, geom=del_f, context="FACES")
        orph = [v for v in bm.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm, geom=orph, context="VERTS")
    bm.to_mesh(head_obj.data)
    bm.free()
    head_obj.data.update()

    cur_tris = v3.count_tris(head_obj)
    if cur_tris <= target_tris:
        return cur_tris

    vg_dec = head_obj.vertex_groups.get("_CrewNonFace") or head_obj.vertex_groups.new(name="_CrewNonFace")
    nonface = []
    prot = []
    for v in head_obj.data.vertices:
        p = v.co
        is_face = (p.y < eye_y + 0.090 and p.z >= eye_z - 0.135 and p.z <= eye_z + 0.080 and abs(p.x) <= 0.11)
        is_crown = (p.z >= eye_z + 0.065)
        is_neck = (p.z >= neck_z - 0.04 and p.z <= eye_z - 0.05)
        is_hand = (abs(p.x) >= 0.24 and p.z <= 1.25)
        if is_face or is_crown or is_neck or is_hand:
            prot.append(v.index)
        else:
            nonface.append(v.index)

    if len(nonface) < 40:
        head_obj.vertex_groups.remove(vg_dec)
        return cur_tris

    vg_dec.add(nonface, 1.0, "REPLACE")
    if prot:
        vg_dec.add(prot, 0.0, "REPLACE")
    safe_ratio = max(0.84, min(0.99, float(target_tris) / float(cur_tris)))
    if safe_ratio < 0.985:
        dec = head_obj.modifiers.new("CrewBackHeadDec", "DECIMATE")
        dec.decimate_type = "COLLAPSE"
        dec.ratio = safe_ratio
        dec.vertex_group = vg_dec.name
        dec.vertex_group_factor = 1.0
        dec.use_collapse_triangulate = False
        bpy.ops.object.select_all(action="DESELECT")
        head_obj.select_set(True)
        bpy.context.view_layer.objects.active = head_obj
        bpy.ops.object.modifier_apply(modifier=dec.name)
    if "_CrewNonFace" in head_obj.vertex_groups:
        head_obj.vertex_groups.remove(head_obj.vertex_groups["_CrewNonFace"])
    _set_smooth(head_obj, True)
    return v3.count_tris(head_obj)


def _trim_sleeves_reveal_wrists(jacket_obj, rig, wrist_clearance=0.015):
    """Ensures jacket cuffs stop neatly at the wrists so bare human hands emerge cleanly."""
    if jacket_obj is None:
        return
    bm = bmesh.new()
    bm.from_mesh(jacket_obj.data)
    del_f = []
    for side in ("Left", "Right"):
        wb = rig.data.bones[f"mixamorig:{side}Hand"]
        fb = rig.data.bones[f"mixamorig:{side}ForeArm"]
        wp = Vector(wb.head_local)
        to_hand = (Vector(wb.tail_local) - wp).normalized()
        to_elbow = (Vector(fb.head_local) - wp).normalized()
        for f in bm.faces:
            c = f.calc_center_median()
            if (c - wp).length < 0.22 and (c - wp).dot(to_elbow) < wrist_clearance:
                if (c - wp).dot(to_hand) > -wrist_clearance:
                    del_f.append(f)
    if del_f:
        bmesh.ops.delete(bm, geom=list(set(del_f)), context="FACES")
        orph = [v for v in bm.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm, geom=orph, context="VERTS")
    bm.to_mesh(jacket_obj.data)
    bm.free()
    jacket_obj.data.update()


def _build_v3_preview_material(name, albedo_path, normal_path=None, mask_path=None, is_skin=False, is_hair=False, is_eye=False):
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
    t_alb = nt.nodes.new("ShaderNodeTexImage")
    t_alb.image = _load_image_cached(albedo_path, "sRGB")
    nt.links.new(tc.outputs["UV"], t_alb.inputs["Vector"])

    if is_hair:
        nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])
        nt.links.new(t_alb.outputs["Alpha"], bsdf.inputs["Alpha"])
        bsdf.inputs["Roughness"].default_value = 0.66
        return mat

    if is_eye:
        nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])
        bsdf.inputs["Roughness"].default_value = 0.06
        if "Coat Weight" in bsdf.inputs:
            bsdf.inputs["Coat Weight"].default_value = 1.0
        return mat

    color_out = t_alb.outputs["Color"]
    if mask_path and os.path.isfile(mask_path):
        t_mask = nt.nodes.new("ShaderNodeTexImage")
        t_mask.image = _load_image_cached(mask_path, "Non-Color")
        nt.links.new(tc.outputs["UV"], t_mask.inputs["Vector"])
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t_mask.outputs["Color"], sep.inputs["Color"])
        ao_mul = nt.nodes.new("ShaderNodeMix")
        ao_mul.data_type = "RGBA"
        ao_mul.blend_type = "MULTIPLY"
        ao_mul.inputs["Factor"].default_value = 0.35 if is_skin else 0.48
        nt.links.new(color_out, ao_mul.inputs["A"])
        nt.links.new(sep.outputs["Green"], ao_mul.inputs["B"])
        color_out = ao_mul.outputs["Result"]
        nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])
        inv_r = nt.nodes.new("ShaderNodeMath")
        inv_r.operation = "SUBTRACT"
        inv_r.inputs[0].default_value = 1.0
        nt.links.new(t_mask.outputs["Alpha"], inv_r.inputs[1])
        nt.links.new(inv_r.outputs["Value"], bsdf.inputs["Roughness"])
    else:
        bsdf.inputs["Roughness"].default_value = 0.58 if is_skin else 0.78

    nt.links.new(color_out, bsdf.inputs["Base Color"])

    if normal_path and os.path.isfile(normal_path):
        t_n = nt.nodes.new("ShaderNodeTexImage")
        t_n.image = _load_image_cached(normal_path, "Non-Color")
        nt.links.new(tc.outputs["UV"], t_n.inputs["Vector"])
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = 0.75 if is_skin else 1.0
        nt.links.new(t_n.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])

    if is_skin and "Subsurface Weight" in bsdf.inputs:
        bsdf.inputs["Subsurface Weight"].default_value = 0.05
        bsdf.inputs["Subsurface Scale"].default_value = 0.005
    elif "Sheen Weight" in bsdf.inputs:
        bsdf.inputs["Sheen Weight"].default_value = 0.22
    return mat


def _build_solid_glass_material(name, rgb=(0.72, 0.78, 0.82), alpha=0.40, roughness=0.08):
    old = bpy.data.materials.get(name)
    if old is not None:
        bpy.data.materials.remove(old)
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = 0.15
    if "Alpha" in bsdf.inputs:
        bsdf.inputs["Alpha"].default_value = alpha
    if "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = 0.85
    return mat


# ---------------------------------------------------------------------------
# Procedural Bespoke 3D Crew Gear Sculptors (Zero Ugly Boxes!)
# ---------------------------------------------------------------------------

def _smart_uv(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    for uv in list(obj.data.uv_layers):
        obj.data.uv_layers.remove(uv)
    obj.data.uv_layers.new(name="UVMap")
    obj.data.uv_layers.active_index = 0
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.02, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode="OBJECT")
    obj.data.update()


def _make_tube_along_pts(name, ctrl_pts, radius, segs=10, mat=None):
    pts = gearkit._eval_catmull_rom([Vector(p) for p in ctrl_pts], samples_per_seg=4)
    obj = gearkit._make_tube_wire(name, pts, wire_r=radius, segs=segs, closed_loop=False, mat=mat)
    return obj


def _make_disc(name, radius, thickness, pos, normal_dir, segs=20, mat=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=radius, radius2=radius, depth=thickness)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.update()
    rot = Vector(normal_dir).normalized().to_track_quat('Z', 'Y').to_matrix().to_4x4()
    obj.matrix_world = Matrix.Translation(Vector(pos)) @ rot
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    _set_smooth(obj, True)
    _smart_uv(obj)
    if mat:
        _assign_mat(obj, mat)
    return obj


def _make_curved_patch_mesh(name, size_xy, center, normal_dir, curve_r=0.055, thick=0.005, mat=None):
    w, h = size_xy
    bm = bmesh.new()
    nx, nz = 6, 4
    grid_f, grid_b = [], []
    for iz in range(nz + 1):
        v = (iz / nz - 0.5) * h
        row_f, row_b = [], []
        for ix in range(nx + 1):
            u = (ix / nx - 0.5) * w
            bow = -(u * u) / (2.0 * max(0.02, curve_r))
            row_f.append(bm.verts.new((u, bow + thick * 0.5, v)))
            row_b.append(bm.verts.new((u, bow - thick * 0.5, v)))
        grid_f.append(row_f)
        grid_b.append(row_b)
    for iz in range(nz):
        for ix in range(nx):
            bm.faces.new((grid_f[iz][ix], grid_f[iz][ix + 1], grid_f[iz + 1][ix + 1], grid_f[iz + 1][ix]))
            bm.faces.new((grid_b[iz][ix + 1], grid_b[iz][ix], grid_b[iz + 1][ix], grid_b[iz + 1][ix + 1]))
    # Stitch rim
    for ix in range(nx):
        bm.faces.new((grid_b[0][ix], grid_b[0][ix + 1], grid_f[0][ix + 1], grid_f[0][ix]))
        bm.faces.new((grid_f[nz][ix], grid_f[nz][ix + 1], grid_b[nz][ix + 1], grid_b[nz][ix]))
    for iz in range(nz):
        bm.faces.new((grid_b[iz][0], grid_f[iz][0], grid_f[iz + 1][0], grid_b[iz + 1][0]))
        bm.faces.new((grid_f[iz][nx], grid_b[iz][nx], grid_b[iz + 1][nx], grid_f[iz + 1][nx]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.update()
    n = Vector(normal_dir).normalized()
    quat = n.to_track_quat('Y', 'Z')
    obj.matrix_world = Matrix.Translation(Vector(center)) @ quat.to_matrix().to_4x4()
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    _set_smooth(obj, True)
    _smart_uv(obj)
    if mat:
        _assign_mat(obj, mat)
    return obj


def _sample_front_surface_y(obj, target_x, target_z, search_dx=0.045, search_dz=0.045, fallback_y=-0.12):
    """Returns the most-forward (-Y) vertex Y on obj near (target_x, target_z)."""
    ys = [
        v.co.y for v in obj.data.vertices
        if abs(v.co.x - target_x) <= search_dx and abs(v.co.z - target_z) <= search_dz
    ]
    return min(ys) if ys else fallback_y


def _sample_back_surface_y(obj, target_x, target_z, search_dx=0.045, search_dz=0.045, fallback_y=0.10):
    ys = [
        v.co.y for v in obj.data.vertices
        if abs(v.co.x - target_x) <= search_dx and abs(v.co.z - target_z) <= search_dz
    ]
    return max(ys) if ys else fallback_y


def build_medic_gear(jacket_obj, head_obj, rig):
    """
    Dr. Lukas Weber (T_UI_Crew_Medic.png):
      - Black rubber stethoscope draped around neck with metallic binaural ear-tips & chestpiece disc
      - Left upper-arm olive Velcro backing pad + crimson red cross emblem
    """
    m_rubber = gearkit.get_or_create_zone_material("GearZone_MedicRubber", (0.04, 0.042, 0.046, 1.0), roughness=0.45)
    m_steel = gearkit.get_or_create_zone_material("GearZone_MedicSteel", (0.76, 0.78, 0.80, 1.0), roughness=0.22, metallic=0.92)
    m_pad = gearkit.get_or_create_zone_material("GearZone_MedicPad", (0.19, 0.21, 0.14, 1.0), roughness=0.88)
    m_cross = gearkit.get_or_create_zone_material("GearZone_MedicCross", (0.68, 0.10, 0.08, 1.0), roughness=0.72)

    neck_p = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    sp2_p = Vector(rig.data.bones["mixamorig:Spine2"].head_local)
    nz = neck_p.z

    # Sample chest front (-Y) dynamically so tubing rides outside jacket collar & chest!
    y_l_mid = _sample_front_surface_y(jacket_obj, 0.095, sp2_p.z + 0.05) - 0.011
    y_l_bot = _sample_front_surface_y(jacket_obj, 0.092, sp2_p.z - 0.06) - 0.014
    y_r_mid = _sample_front_surface_y(jacket_obj, -0.095, sp2_p.z + 0.05) - 0.011
    y_back = _sample_back_surface_y(jacket_obj, 0.0, nz + 0.01) + 0.016

    tube_pts = [
        (0.088, y_l_bot, sp2_p.z - 0.075),           # Left chestpiece end (Blender +X = character left!)
        (0.098, y_l_mid - 0.004, sp2_p.z + 0.045),   # Left chest
        (0.082, _sample_front_surface_y(jacket_obj, 0.082, nz - 0.025) - 0.018, nz - 0.01),
        (0.068, 0.018, nz + 0.028),                  # Left neck drape
        (0.000, max(0.085, y_back), nz + 0.032),     # Behind neck
        (-0.068, 0.018, nz + 0.028),                 # Right neck drape
        (-0.082, _sample_front_surface_y(jacket_obj, -0.082, nz - 0.025) - 0.018, nz - 0.01),
        (-0.098, y_r_mid - 0.004, sp2_p.z + 0.055),  # Right chest Y-junction
    ]
    parts = [_make_tube_along_pts("Steth_MainTube", tube_pts, 0.0056, segs=10, mat=m_rubber)]

    # Binaural steel forks hanging down on right chest (character right = Blender -X)
    y_fork = y_r_mid - 0.004
    for dx in (-0.022, 0.022):
        b_pts = [
            (-0.098, y_fork, sp2_p.z + 0.055),
            (-0.098 + dx * 0.85, y_fork - 0.008, sp2_p.z + 0.008),
            (-0.098 + dx * 1.15, y_fork - 0.010, sp2_p.z - 0.045),
        ]
        parts.append(_make_tube_along_pts(f"Steth_Fork_{dx:.2f}", b_pts, 0.0030, segs=8, mat=m_steel))
        parts.append(_make_disc(f"Steth_Tip_{dx:.2f}", 0.0052, 0.008, (-0.098 + dx * 1.15, y_fork - 0.012, sp2_p.z - 0.050), (0, -0.3, -1), segs=10, mat=m_rubber))

    # Brushed steel diaphragm chestpiece on character's LEFT chest pocket (matches T_UI_Crew_Medic.png!)
    cp_pos = (0.088, y_l_bot - 0.008, sp2_p.z - 0.082)
    parts.append(_make_disc("Steth_ChestBase", 0.023, 0.010, cp_pos, (0.12, -1.0, 0.08), segs=22, mat=m_steel))
    parts.append(_make_disc("Steth_ChestRing", 0.017, 0.013, (cp_pos[0], cp_pos[1] - 0.002, cp_pos[2]), (0.12, -1.0, 0.08), segs=22, mat=m_rubber))
    steth_obj = _join_objs(parts, "CrewGear_MedicStethoscope")
    gearkit.bind_multi_bone_weights(steth_obj, jacket_obj, rig, smooth_iters=2, smooth_factor=0.35)

    # Red Cross Velcro Sleeve Patch on LEFT upper arm (Blender +X!)
    la_head = Vector(rig.data.bones["mixamorig:LeftArm"].head_local)
    la_tail = Vector(rig.data.bones["mixamorig:LeftArm"].tail_local)
    p_arm = la_head.lerp(la_tail, 0.42)
    arm_xs = [v.co.x for v in jacket_obj.data.vertices if abs(v.co.z - p_arm.z) < 0.045 and v.co.x > p_arm.x - 0.02 and abs(v.co.y - p_arm.y) < 0.06]
    surf_x = (max(arm_xs) - 0.002) if arm_xs else (p_arm.x + 0.056)
    p_center = (surf_x, p_arm.y, p_arm.z)
    p_pad = _make_curved_patch_mesh("MedicPatch_Pad", (0.068, 0.068), p_center, (1.0, 0.0, 0.0), curve_r=0.062, thick=0.005, mat=m_pad)
    p_cv = _make_curved_patch_mesh("MedicPatch_CrossV", (0.017, 0.046), (surf_x + 0.004, p_arm.y, p_arm.z), (1.0, 0.0, 0.0), curve_r=0.062, thick=0.004, mat=m_cross)
    p_ch = _make_curved_patch_mesh("MedicPatch_CrossH", (0.046, 0.017), (surf_x + 0.004, p_arm.y, p_arm.z), (1.0, 0.0, 0.0), curve_r=0.062, thick=0.004, mat=m_cross)
    patch_obj = _join_objs([p_pad, p_cv, p_ch], "CrewGear_MedicPatch")
    _bind_rigid_to_bones(patch_obj, rig, [("mixamorig:LeftArm", 1.0)])

    return [(steth_obj, "stethoscope", {
        "gearzone_medicrubber": {"base_rgb": (0.07, 0.075, 0.08), "smoothness": 0.48},
        "gearzone_medicsteel": {"base_rgb": (0.76, 0.78, 0.80), "metallic": 0.90, "smoothness": 0.72},
    }), (patch_obj, "medicpatch", {
        "gearzone_medicpad": {"base_rgb": (0.24, 0.25, 0.17), "smoothness": 0.15},
        "gearzone_mediccross": {"base_rgb": (0.68, 0.12, 0.10), "smoothness": 0.24},
    })]


def build_weapons_gear(jacket_obj, head_obj, rig):
    """
    Klara Novak (T_UI_Crew_Weapons.png):
      - Clear ballistic shooting glasses pushed up onto her forehead
      - Heavy olive diagonal webbing sling strap + chest pouch across left shoulder to right hip
    """
    m_frame = gearkit.get_or_create_zone_material("GearZone_GlassFrame", (0.06, 0.065, 0.07, 1.0), roughness=0.38, metallic=0.18)
    m_lens = _build_solid_glass_material("Mat_Char_V3_CrewGlass", (0.76, 0.82, 0.86), alpha=0.34, roughness=0.06)
    m_sling = gearkit.get_or_create_zone_material("GearZone_WeaponsSling", (0.18, 0.19, 0.13, 1.0), roughness=0.84)
    m_buck = gearkit.get_or_create_zone_material("GearZone_WeaponsBuckle", (0.34, 0.34, 0.32, 1.0), roughness=0.35, metallic=0.85)

    # 1. Shooting Glasses resting cleanly on forehead above brow ridge (Blender -Y = forward!)
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    fh_z = eye_l.z + 0.064
    fh_y = _sample_front_surface_y(head_obj, 0.0, fh_z, search_dx=0.04, search_dz=0.018, fallback_y=eye_l.y - 0.055)
    # Brow bar sweeping across forehead + two temples curving back above ears
    brow_pts = [
        (-0.076, fh_y + 0.088, fh_z - 0.008),
        (-0.066, fh_y + 0.024, fh_z + 0.004),
        (-0.036, fh_y - 0.006, fh_z + 0.008),
        (0.000,  fh_y - 0.012, fh_z + 0.004),
        (0.036,  fh_y - 0.006, fh_z + 0.008),
        (0.066,  fh_y + 0.024, fh_z + 0.004),
        (0.076,  fh_y + 0.088, fh_z - 0.008),
    ]
    g_frame = _make_tube_along_pts("Glasses_Frame", brow_pts, 0.0038, segs=8, mat=m_frame)
    nose_pts = [(-0.009, fh_y - 0.010, fh_z + 0.002), (0.0, fh_y - 0.016, fh_z - 0.013), (0.009, fh_y - 0.010, fh_z + 0.002)]
    g_nose = _make_tube_along_pts("Glasses_Nose", nose_pts, 0.0028, segs=6, mat=m_frame)
    frame_obj = _join_objs([g_frame, g_nose], "CrewGear_WeaponsGlassesFrame")
    _bind_rigid_to_bones(frame_obj, rig, [("mixamorig:Head", 1.0)])

    # Wrap-around clear polycarbonate lens tilted slightly back against forehead
    bm = bmesh.new()
    nx, nz = 12, 3
    verts_f, verts_b = [], []
    for iz in range(nz + 1):
        vf = iz / nz
        z_off = (vf - 0.5) * 0.034
        rf, rb = [], []
        for ix in range(nx + 1):
            uf = ix / nx - 0.5
            ang = uf * 1.48
            x = math.sin(ang) * 0.072
            y = fh_y - 0.013 + (1.0 - math.cos(ang)) * 0.038 + vf * 0.010
            # Nose notch in bottom center
            nz_cut = 0.012 * math.exp(-(uf / 0.14) ** 2) * (1.0 - vf)
            rf.append(bm.verts.new((x, y - 0.0014, fh_z - 0.012 + z_off + nz_cut)))
            rb.append(bm.verts.new((x, y + 0.0014, fh_z - 0.012 + z_off + nz_cut)))
        verts_f.append(rf)
        verts_b.append(rb)
    for iz in range(nz):
        for ix in range(nx):
            bm.faces.new((verts_f[iz][ix], verts_f[iz][ix + 1], verts_f[iz + 1][ix + 1], verts_f[iz + 1][ix]))
            bm.faces.new((verts_b[iz][ix + 1], verts_b[iz][ix], verts_b[iz + 1][ix], verts_b[iz + 1][ix + 1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    lm = bpy.data.meshes.new("Glasses_Lens_Mesh")
    bm.to_mesh(lm)
    bm.free()
    lens_obj = bpy.data.objects.new("CrewGear_WeaponsGlassesLens", lm)
    bpy.context.collection.objects.link(lens_obj)
    _set_smooth(lens_obj, True)
    _smart_uv(lens_obj)
    _assign_mat(lens_obj, m_lens)
    _bind_rigid_to_bones(lens_obj, rig, [("mixamorig:Head", 1.0)])

    # 2. Diagonal tactical webbing sling strap from LEFT shoulder (Blender +X) down across chest to RIGHT hip (-X)
    sp2 = Vector(rig.data.bones["mixamorig:Spine2"].head_local)
    sp0 = Vector(rig.data.bones["mixamorig:Spine"].head_local)
    s_pts_raw = [
        Vector((0.118, _sample_front_surface_y(jacket_obj, 0.118, sp2.z + 0.14) - 0.022, sp2.z + 0.148)),
        Vector((0.068, _sample_front_surface_y(jacket_obj, 0.068, sp2.z + 0.06) - 0.025, sp2.z + 0.062)),
        Vector((0.000, _sample_front_surface_y(jacket_obj, 0.000, sp2.z - 0.04) - 0.026, sp2.z - 0.040)),
        Vector((-0.092, _sample_front_surface_y(jacket_obj, -0.092, sp0.z + 0.05) - 0.026, sp0.z + 0.045)),
        Vector((-0.162, 0.010, sp0.z - 0.020)),
        Vector((-0.105, _sample_back_surface_y(jacket_obj, -0.105, sp0.z + 0.06) + 0.032, sp0.z + 0.065)),
        Vector((0.010, _sample_back_surface_y(jacket_obj, 0.010, sp2.z - 0.02) + 0.036, sp2.z - 0.015)),
        Vector((0.112, _sample_back_surface_y(jacket_obj, 0.112, sp2.z + 0.11) + 0.028, sp2.z + 0.118)),
        Vector((0.118, _sample_front_surface_y(jacket_obj, 0.118, sp2.z + 0.14) - 0.022, sp2.z + 0.148)),
    ]
    c_pts = gearkit._eval_catmull_rom(s_pts_raw, samples_per_seg=3)
    c_nrms = [Vector((p.x * 0.4, p.y, 0.25 if p.z > sp2.z + 0.08 else 0.0)).normalized() for p in c_pts]
    prof = gearkit._pillow_profile(0.024, 0.007, segs=10, edge_bead=0.0012)
    sling_strap = gearkit._make_profile_sweep("Sling_Strap", c_pts, c_nrms, [prof] * len(c_pts), closed_loop=False, cap_ends=True, mat=m_sling)
    # Small stitched tactical sling pouch & adjuster buckle on front chest
    y_pouch = _sample_front_surface_y(jacket_obj, 0.045, sp2.z + 0.02) - 0.024
    pouch = _make_curved_patch_mesh("Sling_Pouch", (0.056, 0.095), (0.042, y_pouch, sp2.z + 0.015), (0.1, -1.0, 0.1), curve_r=0.14, thick=0.026, mat=m_sling)
    buckle = _make_curved_patch_mesh("Sling_Buckle", (0.052, 0.026), (-0.012, _sample_front_surface_y(jacket_obj, -0.012, sp2.z - 0.06) - 0.024, sp2.z - 0.060), (-0.1, -1.0, 0.0), curve_r=0.20, thick=0.010, mat=m_buck)
    sling_obj = _join_objs([sling_strap, pouch, buckle], "CrewGear_WeaponsSling")
    gearkit.bind_multi_bone_weights(sling_obj, jacket_obj, rig, smooth_iters=2, smooth_factor=0.35)

    return [
        (frame_obj, "glasses_frame", {"gearzone_glassframe": {"base_rgb": (0.08, 0.085, 0.09), "metallic": 0.25, "smoothness": 0.52}}),
        (sling_obj, "sling", {
            "gearzone_weaponssling": {"base_rgb": (0.24, 0.25, 0.17), "smoothness": 0.16},
            "gearzone_weaponsbuckle": {"base_rgb": (0.42, 0.42, 0.40), "metallic": 0.85, "smoothness": 0.52},
        }),
    ], [lens_obj]


def build_cook_gear(jacket_obj, head_obj, hair_obj, rig):
    """
    Hannah Beck (T_UI_Crew_Cook.png):
      - Olive fabric headscarf / bandana wrapped over upper hair crown + tied knot behind bun
      - Waxed olive-brown canvas apron with neck loop, waist ties, brass rivets & chest pocket
    """
    m_scarf = gearkit.get_or_create_zone_material("GearZone_CookScarf", (0.22, 0.23, 0.15, 1.0), roughness=0.88)
    m_apron = gearkit.get_or_create_zone_material("GearZone_CookApron", (0.26, 0.22, 0.13, 1.0), roughness=0.72)
    m_brass = gearkit.get_or_create_zone_material("GearZone_CookBrass", (0.72, 0.56, 0.26, 1.0), roughness=0.30, metallic=0.90)

    # 1. Olive Headscarf wrapping cleanly over skull crown (derived from head_obj vertices!)
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    head_pts = [v.co for v in head_obj.data.vertices if v.co.z >= eye_l.z + 0.015]
    cx = 0.0
    cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts)) + 0.008
    cz = eye_l.z + 0.025
    rx = (max(p.x for p in head_pts) - min(p.x for p in head_pts)) * 0.5 + 0.008
    ry = (max(p.y for p in head_pts) - min(p.y for p in head_pts)) * 0.5 + 0.012
    rz = (max(p.z for p in head_pts) - cz) * 0.78 + 0.008

    bm = bmesh.new()
    n_u, n_v = 28, 12
    rings = []
    for iv in range(n_v + 1):
        vf = iv / n_v  # 0=edge rim near forehead/ears, 1=crown
        phi = vf * (math.pi * 0.49)
        ring = []
        for iu in range(n_u):
            theta = (iu / n_u) * math.tau
            sx, sy = math.cos(theta), math.sin(theta)
            # Soft wrapped bandana angle: higher on forehead (-Y), draped down toward nape bun (+Y)
            rim_shift = (-0.008 * (-sy) if sy < 0 else -0.042 * sy) * (1.0 - vf)
            fold = 0.0025 * math.sin(theta * 6.0 + vf * 5.0) * (1.0 - vf * 0.5)
            x = cx + sx * (rx * math.cos(phi) + fold)
            y = cy + sy * (ry * math.cos(phi) + fold)
            z = cz + 0.008 + math.sin(phi) * rz + rim_shift
            ring.append(bm.verts.new((x, y, z)))
        rings.append(ring)
    for iv in range(n_v):
        for iu in range(n_u):
            ni = (iu + 1) % n_u
            bm.faces.new((rings[iv][iu], rings[iv][ni], rings[iv + 1][ni], rings[iv + 1][iu]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    sm = bpy.data.meshes.new("CookScarf_Cap_Mesh")
    bm.to_mesh(sm)
    bm.free()
    scarf_cap = bpy.data.objects.new("CookScarf_Cap", sm)
    bpy.context.collection.objects.link(scarf_cap)
    # Give cloth thickness via Solidify modifier applied cleanly
    sol = scarf_cap.modifiers.new("Solidify", "SOLIDIFY")
    sol.thickness = 0.0045
    sol.offset = 1.0
    bpy.ops.object.select_all(action="DESELECT")
    scarf_cap.select_set(True)
    bpy.context.view_layer.objects.active = scarf_cap
    bpy.ops.object.modifier_apply(modifier=sol.name)
    _set_smooth(scarf_cap, True)
    _smart_uv(scarf_cap)
    _assign_mat(scarf_cap, m_scarf)

    # Small knotted scarf tails draping gently down behind nape
    tail_l = _make_tube_along_pts("Scarf_TailL", [(-0.01, cy + ry * 0.88, cz + 0.00), (-0.025, cy + ry + 0.018, cz - 0.048), (-0.032, cy + ry + 0.012, cz - 0.095)], 0.011, segs=8, mat=m_scarf)
    tail_r = _make_tube_along_pts("Scarf_TailR", [(0.01, cy + ry * 0.88, cz + 0.00), (0.028, cy + ry + 0.020, cz - 0.042), (0.040, cy + ry + 0.014, cz - 0.088)], 0.010, segs=8, mat=m_scarf)
    scarf_obj = _join_objs([scarf_cap, tail_l, tail_r], "CrewGear_CookScarf")
    _bind_rigid_to_bones(scarf_obj, rig, [("mixamorig:Head", 1.0)])

    # Tuck upper hair crown cleanly inside headscarf so zero strands poke through!
    if hair_obj is not None:
        for v in hair_obj.data.vertices:
            if v.co.z > cz + 0.025 and v.co.y < cy + ry * 0.65:
                v.co.x = cx + (v.co.x - cx) * 0.86
                v.co.y = cy + (v.co.y - cy) * 0.86
                v.co.z = min(v.co.z, cz + rz * 0.88 + 0.015)
        hair_obj.data.update()

    # 2. Waxed Olive-Brown Canvas Apron contoured cleanly over chest, waist & upper lap (0 clipping!)
    hips_z = rig.data.bones["mixamorig:Hips"].head_local.z
    sp2_z = rig.data.bones["mixamorig:Spine2"].head_local.z
    top_z = sp2_z + 0.095
    bot_z = hips_z - 0.14
    bm_a = bmesh.new()
    nx, nz = 12, 14
    grid = []
    for iz in range(nz + 1):
        vf = iz / nz  # 0=bottom hem, 1=chest bib top
        z = bot_z + vf * (top_z - bot_z)
        # Bib narrows above waist (vf > 0.55)
        half_w = 0.125 if vf > 0.62 else (0.185 - 0.060 * max(0.0, (vf - 0.44) / 0.18))
        if vf > 0.52 and vf <= 0.62:
            half_w = 0.125 + (0.62 - vf) * 0.40
        row = []
        for ix in range(nx + 1):
            uf = (ix / nx - 0.5) * 2.0
            x = uf * half_w
            # Always clear the most-forward (-Y) jacket surface across full apron width so 0 pants/jacket poke-through!
            surf_y = _sample_front_surface_y(jacket_obj, x, max(z, hips_z - 0.08), search_dx=0.055, search_dz=0.065, fallback_y=-0.135)
            bow = 0.036 * (uf * uf)
            y = surf_y - 0.024 + bow
            row.append(bm_a.verts.new((x, y, z)))
        grid.append(row)
    for iz in range(nz):
        for ix in range(nx):
            bm_a.faces.new((grid[iz][ix], grid[iz][ix + 1], grid[iz + 1][ix + 1], grid[iz + 1][ix]))
    bmesh.ops.recalc_face_normals(bm_a, faces=bm_a.faces)
    am = bpy.data.meshes.new("CookApron_Bib_Mesh")
    bm_a.to_mesh(am)
    bm_a.free()
    apron_bib = bpy.data.objects.new("CookApron_Bib", am)
    bpy.context.collection.objects.link(apron_bib)
    sol_a = apron_bib.modifiers.new("Solidify", "SOLIDIFY")
    sol_a.thickness = 0.006
    sol_a.offset = 0.0
    bpy.ops.object.select_all(action="DESELECT")
    apron_bib.select_set(True)
    bpy.context.view_layer.objects.active = apron_bib
    bpy.ops.object.modifier_apply(modifier=sol_a.name)
    _set_smooth(apron_bib, True)
    _smart_uv(apron_bib)
    _assign_mat(apron_bib, m_apron)

    # Neck strap + 2 brass bib corner rivets + chest pocket + waist tie
    ap_parts = [apron_bib]
    for sx in (-1.0, 1.0):
        px = sx * 0.105
        py = _sample_front_surface_y(jacket_obj, px, top_z, search_dx=0.03, search_dz=0.03, fallback_y=-0.115) - 0.015
        ap_parts.append(_make_disc(f"Apron_Rivet_{sx}", 0.007, 0.006, (px, py - 0.003, top_z - 0.012), (0, -1, 0), segs=10, mat=m_brass))
        # Shoulder-to-neck strap curving behind collar
        st_pts = [
            (px, py, top_z),
            (sx * 0.092, -0.02, top_z + 0.095),
            (sx * 0.055, _sample_back_surface_y(jacket_obj, sx * 0.055, top_z + 0.08) + 0.015, top_z + 0.075),
        ]
        ap_parts.append(_make_tube_along_pts(f"Apron_NeckStrap_{sx}", st_pts, 0.0075, segs=6, mat=m_apron))

    # Waist strap band hugging snugly inside jacket contour (no floating loops!)
    wz = hips_z + 0.085
    w_pts = [
        (-0.155, _sample_front_surface_y(jacket_obj, -0.13, wz) - 0.018, wz),
        (-0.165, 0.0, wz),
        (-0.125, _sample_back_surface_y(jacket_obj, -0.12, wz) + 0.008, wz),
        (0.0, _sample_back_surface_y(jacket_obj, 0.0, wz) + 0.010, wz),
        (0.125, _sample_back_surface_y(jacket_obj, 0.12, wz) + 0.008, wz),
        (0.165, 0.0, wz),
        (0.155, _sample_front_surface_y(jacket_obj, 0.13, wz) - 0.018, wz),
    ]
    ap_parts.append(_make_tube_along_pts("Apron_WaistTie", w_pts, 0.009, segs=6, mat=m_apron))

    # Chest pocket with tiny brass rivets
    pk_z = sp2_z - 0.03
    pk_y = _sample_front_surface_y(jacket_obj, 0.0, pk_z) - 0.021
    ap_parts.append(_make_curved_patch_mesh("Apron_Pocket", (0.125, 0.105), (0.0, pk_y, pk_z), (0, -1, 0), curve_r=0.22, thick=0.008, mat=m_apron))
    apron_obj = _join_objs(ap_parts, "CrewGear_CookApron")
    gearkit.bind_multi_bone_weights(apron_obj, jacket_obj, rig, smooth_iters=2, smooth_factor=0.35)

    return [
        (scarf_obj, "cookscarf", {"gearzone_cookscarf": {"base_rgb": (0.28, 0.29, 0.19), "smoothness": 0.12}}),
        (apron_obj, "cookapron", {
            "gearzone_cookapron": {"base_rgb": (0.31, 0.26, 0.16), "smoothness": 0.22},
            "gearzone_cookbrass": {"base_rgb": (0.76, 0.60, 0.30), "metallic": 0.88, "smoothness": 0.65},
        }),
    ]


def _paint_plaid_flannel_on_outfit(albedo_path, uv_transforms, jacket_rect_key="jacket"):
    """Overlays a subtle dark slate/olive plaid flannel check pattern directly onto Hannah's baked jacket albedo using bpy+numpy."""
    if not os.path.isfile(albedo_path) or jacket_rect_key not in uv_transforms:
        return
    img = bpy.data.images.load(os.path.abspath(albedo_path))
    w, h = img.size[0], img.size[1]
    arr = np.array(img.pixels[:], dtype=np.float32).reshape((h, w, 4))
    rect_entry = uv_transforms[jacket_rect_key]
    u0, v0, u1, v1 = [float(x) for x in rect_entry["rect"]]
    x0, x1 = max(0, int(u0 * w)), min(w, int(u1 * w))
    # Blender image pixels are stored bottom-to-top (row 0 = v0!)
    y0, y1 = max(0, int(v0 * h)), min(h, int(v1 * h))
    if x1 <= x0 or y1 <= y0:
        bpy.data.images.remove(img)
        return
    patch = arr[y0:y1, x0:x1, :3].copy()
    ph, pw, _ = patch.shape
    yy, xx = np.mgrid[0:ph, 0:pw]
    step = max(14, pw // 22)
    gx = (xx % step) / float(step)
    gy = (yy % step) / float(step)
    band_x = (gx < 0.24).astype(np.float32)
    band_y = (gy < 0.24).astype(np.float32)
    thin_x = ((gx > 0.58) & (gx < 0.65)).astype(np.float32)
    thin_y = ((gy > 0.58) & (gy < 0.65)).astype(np.float32)
    dark_mask = np.clip(0.55 * (band_x + band_y), 0.0, 0.85)[..., None]
    light_mask = np.clip(0.45 * (thin_x + thin_y), 0.0, 0.65)[..., None]
    patch = patch * (1.0 - dark_mask * 0.48)
    warm_stripe = np.array([0.46, 0.44, 0.36], dtype=np.float32)
    patch = patch * (1.0 - light_mask * 0.38) + warm_stripe * (light_mask * 0.38)
    arr[y0:y1, x0:x1, :3] = np.clip(patch, 0.0, 1.0)
    img.pixels.foreach_set(arr.ravel())
    img.filepath_raw = os.path.abspath(albedo_path)
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


# ---------------------------------------------------------------------------
# Declarative Crew Roster Specifications (Matched to T_UI_Crew_*.png)
# ---------------------------------------------------------------------------

CREW_SPECS = [
    {
        "id": "crew_medic",
        "fbxStem": "Char_Crew_Medic",
        "shortName": "CrewMedic",
        "gender": "male",
        "targetHeight": 1.81,
        "macro": {
            "gender": 1.0, "age": 0.54, "muscle": 0.56, "weight": 0.48,
            "proportions": 0.54, "height": 0.58, "cupsize": 0.5, "firmness": 0.5,
            "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
        },
        "faceMorphs": {
            "chin/chin-prominent-incr.target.gz": 0.24,
            "chin/chin-width-incr.target.gz": 0.22,
            "cheek/l-cheek-bones-incr.target.gz": 0.30,
            "cheek/r-cheek-bones-incr.target.gz": 0.30,
            "nose/nose-hump-incr.target.gz": 0.22,
            "eyes/l-eye-bag-incr.target.gz": 0.30,
            "eyes/r-eye-bag-incr.target.gz": 0.30,
            "head/head-age-incr.target.gz": 0.18,
            "mouth/mouth-laugh-lines-in.target.gz": 0.28,
        },
        "mpfbSkin": "middleage_caucasian_male",
        "mpfbHair": "short02",
        "mpfbEyebrows": "eyebrow012",
        "mpfbEyelashes": "eyelashes01",
        "mpfbBeard": None,
        "mpfbBoots": "toigo_ankle_boots_male",
        "stubbleStrength": 0.85,
        "weatheringStrength": 0.38,
        "grimeStrength": 0.28,
        "scuffStrength": 0.24,
        "palette": {
            "jacket": (0.20, 0.22, 0.20),   # Slate-olive field jacket
            "collar": (0.26, 0.29, 0.19),   # Olive knit sweater inside
            "pants":  (0.16, 0.17, 0.18),
            "boots":  (0.15, 0.105, 0.075),
            "hair":   (0.19, 0.15, 0.12),
            "brows":  (0.16, 0.12, 0.10),
            "iris":   (0.28, 0.36, 0.30),
        },
    },
    {
        "id": "crew_weapons",
        "fbxStem": "Char_Crew_Weapons",
        "shortName": "CrewWeapons",
        "gender": "female",
        "targetHeight": 1.69,
        "macro": {
            "gender": 0.0, "age": 0.44, "muscle": 0.50, "weight": 0.44,
            "proportions": 0.52, "height": 0.46, "cupsize": 0.46, "firmness": 0.52,
            "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
        },
        "faceMorphs": {
            "cheek/l-cheek-bones-incr.target.gz": 0.36,
            "cheek/r-cheek-bones-incr.target.gz": 0.36,
            "chin/chin-prominent-incr.target.gz": 0.18,
            "eyebrows/eyebrows-angle-down.target.gz": 0.10,
            "head/head-oval.target.gz": 0.28,
            "eyes/l-eye-bag-incr.target.gz": 0.18,
            "eyes/r-eye-bag-incr.target.gz": 0.18,
            "mouth/mouth-laugh-lines-in.target.gz": 0.20,
        },
        "mpfbSkin": "middleage_caucasian_female",
        "mpfbHair": "rehmanpolanski_hair_bun_brown",
        "mpfbEyebrows": "eyebrow004",
        "mpfbEyelashes": "eyelashes01",
        "mpfbBeard": None,
        "mpfbBoots": "toigo_ankle_boots_female",
        "stubbleStrength": 0.0,
        "weatheringStrength": 0.34,
        "grimeStrength": 0.30,
        "scuffStrength": 0.26,
        "palette": {
            "jacket": (0.18, 0.20, 0.18),   # Charcoal-olive zip tactical jacket
            "collar": (0.24, 0.26, 0.18),   # Olive undershirt
            "pants":  (0.15, 0.16, 0.17),
            "boots":  (0.13, 0.10, 0.08),
            "hair":   (0.12, 0.09, 0.075),
            "brows":  (0.11, 0.085, 0.07),
            "iris":   (0.28, 0.35, 0.28),
        },
    },
    {
        "id": "crew_armor",
        "fbxStem": "Char_Crew_Armor",
        "shortName": "CrewArmor",
        "gender": "male",
        "targetHeight": 1.84,
        "macro": {
            "gender": 1.0, "age": 0.48, "muscle": 0.80, "weight": 0.62,
            "proportions": 0.56, "height": 0.61, "cupsize": 0.5, "firmness": 0.5,
            "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
        },
        "faceMorphs": {
            "chin/chin-width-incr.target.gz": 0.38,
            "chin/chin-prominent-incr.target.gz": 0.28,
            "head/head-rectangular.target.gz": 0.26,
            "cheek/l-cheek-bones-incr.target.gz": 0.26,
            "cheek/r-cheek-bones-incr.target.gz": 0.26,
            "nose/nose-width2-incr.target.gz": 0.18,
            "eyes/l-eye-bag-incr.target.gz": 0.20,
            "eyes/r-eye-bag-incr.target.gz": 0.20,
        },
        "mpfbSkin": "middleage_caucasian_male",
        "mpfbHair": "short02",
        "mpfbEyebrows": "eyebrow008",
        "mpfbEyelashes": "eyelashes01",
        "mpfbBeard": "wdg_scruffy_beard",
        "mpfbBoots": "toigo_ankle_boots_male",
        "stubbleStrength": 0.72,
        "weatheringStrength": 0.32,
        "grimeStrength": 0.32,
        "scuffStrength": 0.30,
        "usePlateCarrier": True,
        "palette": {
            "jacket": (0.14, 0.15, 0.17),   # Charcoal combat shirt
            "collar": (0.19, 0.21, 0.16),   # Dark olive undershirt
            "pants":  (0.14, 0.15, 0.16),
            "boots":  (0.10, 0.095, 0.095),
            "carrier": (0.095, 0.10, 0.11), # Deep matte charcoal plate carrier (T_UI_Crew_Armor.png)
            "hair":   (0.36, 0.29, 0.22),   # Short dirty-blonde/light-brown hair
            "beard":  (0.32, 0.25, 0.19),
            "brows":  (0.28, 0.23, 0.18),
            "iris":   (0.28, 0.35, 0.40),
        },
    },
    {
        "id": "crew_cook",
        "fbxStem": "Char_Crew_Cook",
        "shortName": "CrewCook",
        "gender": "female",
        "targetHeight": 1.67,
        "macro": {
            "gender": 0.0, "age": 0.56, "muscle": 0.40, "weight": 0.52,
            "proportions": 0.50, "height": 0.43, "cupsize": 0.50, "firmness": 0.42,
            "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
        },
        "faceMorphs": {
            "head/head-oval.target.gz": 0.32,
            "cheek/l-cheek-bones-incr.target.gz": 0.22,
            "cheek/r-cheek-bones-incr.target.gz": 0.22,
            "mouth/mouth-laugh-lines-in.target.gz": 0.30,
            "mouth/mouth-angles-down.target.gz": -0.18,
            "eyes/l-eye-bag-incr.target.gz": 0.22,
            "eyes/r-eye-bag-incr.target.gz": 0.22,
        },
        "mpfbSkin": "middleage_caucasian_female",
        "mpfbHair": "rehmanpolanski_hair_bun_brown",
        "mpfbEyebrows": "eyebrow003",
        "mpfbEyelashes": "eyelashes01",
        "mpfbBeard": None,
        "mpfbBoots": "toigo_ankle_boots_female",
        "stubbleStrength": 0.0,
        "weatheringStrength": 0.22,
        "grimeStrength": 0.20,
        "scuffStrength": 0.18,
        "paintPlaid": True,
        "palette": {
            "jacket": (0.20, 0.23, 0.25),   # Base plaid slate flannel
            "collar": (0.31, 0.32, 0.32),   # Grey ribbed turtleneck
            "pants":  (0.16, 0.17, 0.19),
            "boots":  (0.16, 0.11, 0.08),
            "hair":   (0.32, 0.14, 0.08),   # Auburn hair bun
            "brows":  (0.24, 0.12, 0.08),
            "iris":   (0.30, 0.37, 0.29),
        },
    },
    {
        "id": "crew_mechanic",
        "fbxStem": "Char_Crew_Mechanic",
        "shortName": "CrewMechanic",
        "gender": "male",
        "targetHeight": 1.79,
        "macro": {
            "gender": 1.0, "age": 0.70, "muscle": 0.62, "weight": 0.56,
            "proportions": 0.54, "height": 0.55, "cupsize": 0.5, "firmness": 0.5,
            "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
        },
        "faceMorphs": {
            "head/head-age-incr.target.gz": 0.36,
            "head/head-rectangular.target.gz": 0.24,
            "chin/chin-width-incr.target.gz": 0.34,
            "eyes/l-eye-bag-incr.target.gz": 0.44,
            "eyes/r-eye-bag-incr.target.gz": 0.44,
            "mouth/mouth-laugh-lines-in.target.gz": 0.42,
            "forehead/forehead-trans-forward.target.gz": 0.24,
            "cheek/l-cheek-bones-incr.target.gz": 0.26,
            "cheek/r-cheek-bones-incr.target.gz": 0.26,
        },
        "mpfbSkin": "old_caucasian_male",
        "mpfbHair": "short01",
        "mpfbEyebrows": "eyebrow007",
        "mpfbEyelashes": "eyelashes01",
        "mpfbBeard": None,
        "mpfbBoots": "toigo_ankle_boots_male",
        "stubbleStrength": 0.85,
        "weatheringStrength": 0.56,
        "grimeStrength": 0.62,
        "scuffStrength": 0.45,
        "palette": {
            "jacket": (0.18, 0.21, 0.25),   # Grease-stained charcoal-blue zip mechanic jacket
            "collar": (0.24, 0.26, 0.18),   # Olive-green undershirt
            "pants":  (0.15, 0.17, 0.20),
            "boots":  (0.13, 0.095, 0.07),
            "hair":   (0.18, 0.17, 0.16),   # Dark graying hair
            "brows":  (0.16, 0.15, 0.14),
            "iris":   (0.28, 0.34, 0.36),
        },
    },
]


# ---------------------------------------------------------------------------
# Single-Character Builder & FBX Exporter
# ---------------------------------------------------------------------------

def _export_crew_fbx(fbx_path, rig, meshes):
    for m in meshes:
        if m is not None and m.type == "MESH" and m.data.shape_keys:
            for kb in m.data.shape_keys.key_blocks:
                kb.value = 0.0
    if rig is not None and rig.pose:
        for pb in rig.pose.bones:
            pb.location = (0.0, 0.0, 0.0)
            pb.rotation_mode = "XYZ"
            pb.rotation_euler = (0.0, 0.0, 0.0)
            pb.scale = (1.0, 1.0, 1.0)
    bpy.context.scene.frame_set(1)
    bpy.context.view_layer.update()

    os.makedirs(os.path.dirname(fbx_path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    for o in meshes:
        if o is not None:
            o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=True,
        object_types={"ARMATURE", "MESH"},
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=False,
        use_mesh_modifiers=False,
        mesh_smooth_type="FACE",
        use_armature_deform_only=True,
        add_leaf_bones=False,
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        bake_anim=False,
        path_mode="AUTO",
    )


def build_crew_member(spec, out_dir, tex_dir, preview_dir=None):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    cid = spec["id"]
    short = spec["shortName"]
    fbx_stem = spec["fbxStem"]
    pal = spec["palette"]
    head_prefix = f"T_Char_V3_{short}_Head"
    outfit_prefix = f"T_Char_V3_{short}_Outfit"
    hair_prefix = f"T_Char_V3_{short}_Hair"

    print(f"\n[CREW V3] Building {cid} -> {fbx_stem}.fbx ...")

    body_ref, rig = v3.create_mpfb_human_v3(
        spec["macro"],
        face_morphs=spec["faceMorphs"],
        target_height=float(spec["targetHeight"]),
    )
    rig.name = f"{fbx_stem}_Rig"
    body_ref.name = "_RefBody_Crew"
    _set_smooth(body_ref, True)

    # Fit MPFB2 garments BEFORE stripping HelperGeometry
    suit_obj, suit_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", "male_casualsuit05", "Clothes")
    pants_obj, pants_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", "cortu_cargo_pants", "Clothes")
    boots_obj, boots_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", spec["mpfbBoots"], "Clothes")
    hair_obj, hair_dir = v3.load_mpfb_mhclo_v3(body_ref, "hair", spec["mpfbHair"], "Hair")
    brows_obj, brows_dir = v3.load_mpfb_mhclo_v3(body_ref, "eyebrows", spec["mpfbEyebrows"], "Eyebrows")
    lashes_obj, lashes_dir = v3.load_mpfb_mhclo_v3(body_ref, "eyelashes", spec["mpfbEyelashes"], "Eyelashes")

    # Trim lashes subtly for natural civil look
    eye_l_v = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_r_v = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    for lv in lashes_obj.data.vertices:
        ec = eye_l_v if lv.co.x >= 0.0 else eye_r_v
        hinge = Vector((lv.co.x, ec.y - 0.0082, ec.z + (0.0040 if lv.co.z >= ec.z else -0.0038)))
        if lv.co.y < hinge.y:
            lv.co.y = hinge.y + (lv.co.y - hinge.y) * 0.62
        lv.co.z = hinge.z + (lv.co.z - hinge.z) * 0.68
    lashes_obj.data.update()

    beard_obj, beard_dir = (None, None)
    if spec.get("mpfbBeard"):
        beard_obj, beard_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", spec["mpfbBeard"], "Clothes")

    # Keep BOTH bare hands + full skull + V-neck collar chest skin
    head_obj = v3.extract_masked_head_and_hands_v3(
        body_ref, rig, name="L0_HeadHands", min_z_fallback=1.33, keep_hands=True, keep_forearms=False
    )
    v3.remove_helper_geometry_v3(body_ref)
    _trim_hidden_body_keep_head_and_hands(head_obj, rig, target_tris=6400)

    jacket_outer, collar_shirt = v3.split_casualsuit05_jacket_only(suit_obj, collar_clearance=0.0025, rig=rig)
    _trim_sleeves_reveal_wrists(jacket_outer, rig, wrist_clearance=0.015)

    # Decimate garment pieces gently before gear fitting/baking
    _decimate_to_tris(jacket_outer, 1650)
    _decimate_to_tris(collar_shirt, 820)
    _decimate_to_tris(pants_obj, 1550)
    _decimate_to_tris(boots_obj, 860)

    gearkit.bind_multi_bone_weights(jacket_outer, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    gearkit.bind_multi_bone_weights(collar_shirt, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    gearkit.bind_multi_bone_weights(pants_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    gearkit.bind_multi_bone_weights(boots_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    if beard_obj is not None:
        gearkit.bind_multi_bone_weights(beard_obj, head_obj, rig, smooth_iters=2, smooth_factor=0.35)

    # Assemble bespoke role gear
    outfit_entries = [
        {"obj": jacket_outer, "role": "jacket", "asset_dir": suit_dir, "base_rgb": tuple(pal["jacket"])},
        {"obj": collar_shirt, "role": "collar", "asset_dir": suit_dir, "base_rgb": tuple(pal["collar"])},
        {"obj": pants_obj, "role": "pants", "asset_dir": pants_dir, "base_rgb": tuple(pal["pants"])},
        {"obj": boots_obj, "role": "boots", "asset_dir": boots_dir, "base_rgb": tuple(pal["boots"])},
    ]
    outfit_objs = [jacket_outer, collar_shirt, pants_obj, boots_obj]
    extra_transparent_objs = []

    if cid == "crew_medic":
        for go, role, zones in build_medic_gear(jacket_outer, head_obj, rig):
            outfit_entries.append({"obj": go, "role": role, "base_rgb": (0.20, 0.21, 0.16), "material_zones": zones})
            outfit_objs.append(go)
    elif cid == "crew_weapons":
        items, trans = build_weapons_gear(jacket_outer, head_obj, rig)
        for go, role, zones in items:
            outfit_entries.append({"obj": go, "role": role, "base_rgb": (0.20, 0.21, 0.16), "material_zones": zones})
            outfit_objs.append(go)
        extra_transparent_objs.extend(trans)
    elif cid == "crew_armor" and spec.get("usePlateCarrier"):
        pc_obj = gearkit.fit_plate_carrier_to_character(jacket_outer, body_ref, rig)
        _decimate_to_tris(pc_obj, 1450)
        gearkit.bind_multi_bone_weights(pc_obj, jacket_outer, rig, smooth_iters=3, smooth_factor=0.45)
        pc_col = tuple(pal["carrier"])
        pc_zones = {
            "gearzone_cordura": {"base_rgb": pc_col, "smoothness": 0.16},
            "gearzone_webbing": {"base_rgb": (0.075, 0.08, 0.085), "smoothness": 0.14},
            "gearzone_metaldark": {"base_rgb": (0.14, 0.15, 0.16), "metallic": 0.78, "smoothness": 0.42},
        }
        outfit_entries.append({"obj": pc_obj, "role": "plate_carrier", "base_rgb": pc_col, "material_zones": pc_zones})
        outfit_objs.append(pc_obj)
    elif cid == "crew_cook":
        for go, role, zones in build_cook_gear(jacket_outer, head_obj, hair_obj, rig):
            outfit_entries.append({"obj": go, "role": role, "base_rgb": (0.26, 0.25, 0.18), "material_zones": zones})
            outfit_objs.append(go)

    # Safeguard Blender 5.0.1 active_render UV flag before Cycles bake
    _orig_atlas_pass = baker._bake_atlas_pass
    def _safe_atlas_pass(entries_data, bake_type, size, samples, mode_label, **kw):
        for _ed in entries_data:
            _uvm = _ed["obj"].data.uv_layers.get("UVMap")
            if _uvm is not None:
                _uvm.active_render = True
        return _orig_atlas_pass(entries_data, bake_type, size, samples, mode_label, **kw)
    baker._bake_atlas_pass = _safe_atlas_pass

    try:
        seed_hash = sum(ord(ch) * (i + 7) for i, ch in enumerate(short))
        baker.ensure_shared_character_detail_normals(tex_dir, size=256)

        head_maps = baker.bake_character_head_skin_set_v3(
            head_obj, rig, tex_dir,
            skin_asset_stem=spec["mpfbSkin"],
            prefix=head_prefix,
            albedo_size=1024, map_size=512,
            beard_stubble_strength=float(spec.get("stubbleStrength", 0.0)),
            weathering_strength=float(spec.get("weatheringStrength", 0.35)),
            zombie_preset=None,
            ao_samples=14, normal_samples=8,
        )

        outfit_maps = baker.bake_character_outfit_atlas_v3(
            outfit_entries, tex_dir,
            prefix=outfit_prefix,
            albedo_size=1024, map_size=1024, zone_mask_size=512,
            ao_samples=12, normal_samples=6,
            raider_weathering={
                "grimeStrength": float(spec.get("grimeStrength", 0.30)),
                "scuffStrength": float(spec.get("scuffStrength", 0.25)),
                "bloodSplatter": 0.0,
                "seed": seed_hash,
            },
        )
        if spec.get("paintPlaid"):
            _paint_plaid_flannel_on_outfit(outfit_maps["albedo"], outfit_maps["uvTransforms"], "jacket")
    finally:
        baker._bake_atlas_pass = _orig_atlas_pass

    hair_dict = {
        "hair": {"obj": hair_obj, "asset_dir": hair_dir, "tint": tuple(pal["hair"])},
        "eyebrows": {"obj": brows_obj, "asset_dir": brows_dir, "tint": tuple(pal["brows"])},
        "eyelashes": {"obj": lashes_obj, "asset_dir": lashes_dir, "tint": (0.07, 0.055, 0.048)},
    }
    if beard_obj is not None:
        bm_mask = baker.compute_beard_boundary_fade_mask(beard_obj, size=256, fade_dist_m=0.014)
        hair_dict["beard"] = {"obj": beard_obj, "asset_dir": beard_dir, "tint": tuple(pal["beard"]), "boundary_mask": bm_mask}

    hair_maps = baker.bake_character_hair_atlas_v3(hair_dict, tex_dir, prefix=hair_prefix, size=512)

    eye_path = os.path.join(tex_dir, "T_Char_Eye_Viktor_Albedo.png")
    if not os.path.isfile(eye_path):
        baker.generate_eye_texture_v3(eye_path, size=512, iris_rgb=tuple(pal["iris"]), zombie_mode=False)

    # Canonical Unity material slot names (1:1 matched by CharacterOverhaulBuilder!)
    mat_head = _build_v3_preview_material(f"Mat_Char_V3_{short}_Head", head_maps["albedo"], head_maps["normal"], head_maps["maskMap"], is_skin=True)
    mat_outfit = _build_v3_preview_material(f"Mat_Char_V3_{short}_Outfit", outfit_maps["albedo"], outfit_maps["normal"], outfit_maps["maskMap"])
    mat_hair = _build_v3_preview_material(f"Mat_Char_V3_{short}_Hair", hair_maps["albedo"], is_hair=True)
    mat_eye = _build_v3_preview_material("Mat_Char_V3_Viktor_Eye", eye_path, is_eye=True)

    _assign_mat(head_obj, mat_head)
    eye_objs = v3.build_eyeballs_v3(rig, mat_eye=mat_eye, radius=0.0124, y_offset=-0.0028)
    for ho in (hair_obj, brows_obj, lashes_obj, beard_obj):
        if ho is not None:
            _assign_mat(ho, mat_hair)
    for oo in outfit_objs:
        _assign_mat(oo, mat_outfit)

    l0_dict = {
        "head": head_obj, "eyes": eye_objs,
        "lashes": lashes_obj, "brows": brows_obj, "hair": hair_obj,
    }
    if beard_obj is not None:
        l0_dict["beard"] = beard_obj

    l0_obj, part_ranges = v3.join_l0_parts_with_ranges(l0_dict, rig, name=f"L0_{short}_HeadHands_LOD0")
    v3.add_facial_blendshapes_v3(
        l0_obj, rig, body_ref=body_ref, part_ranges=part_ranges,
        include_blink=True, include_brow_angry=True, include_jaw_open=True, include_compressed_hair=False,
    )

    for oo in outfit_objs:
        for m in list(oo.modifiers):
            if m.type == "ARMATURE":
                oo.modifiers.remove(m)
        oo.parent = None
        v3.ensure_canonical_uvmap(oo)
    l1_outfit = _join_objs(outfit_objs, f"L1_{short}_OutfitGear_LOD0")
    _clean_bone_only_vgroups(l1_outfit)
    l1_outfit.parent = rig
    l1_outfit.modifiers.new("Armature", "ARMATURE").object = rig

    lod0_meshes = [l0_obj, l1_outfit]
    for idx, to in enumerate(extra_transparent_objs):
        for m in list(to.modifiers):
            if m.type == "ARMATURE":
                to.modifiers.remove(m)
        to.parent = None
        v3.ensure_canonical_uvmap(to)
        _clean_bone_only_vgroups(to)
        to.parent = rig
        to.modifiers.new("Armature", "ARMATURE").object = rig
        to.name = f"L2_{short}_Glass_{idx}_LOD0"
        lod0_meshes.append(to)

    lod_res = v3.generate_character_lods_v3(
        rig, lod0_meshes, prefix=fbx_stem,
        lod1_target=5200, lod2_target=2100,
        head_protect_z=1.48,
        exclude_lod_keywords=("eyelash", "lashes", "glass"),
    )
    lod1_obj, lod2_obj, lod_stats = lod_res["lod1"], lod_res["lod2"], lod_res["stats"]

    bpy.data.objects.remove(body_ref, do_unlink=True)

    if preview_dir:
        os.makedirs(preview_dir, exist_ok=True)
        lod1_obj.hide_render = True
        lod2_obj.hide_render = True
        lookdev.render_character_lookdev_sheet(
            preview_dir,
            prefix=short,
            char_height=float(spec["targetHeight"]),
            head_z=float(rig.data.bones["mixamorig:LeftEye"].head_local.z),
            beanie_obj=None,
            l0_obj=l0_obj,
            lod0_objs=lod0_meshes,
            lod1_obj=lod1_obj,
            lod2_obj=lod2_obj,
            samples=20,
            save_individual=False,
        )

    fbx_path = os.path.join(out_dir, f"{fbx_stem}.fbx")
    export_meshes = lod0_meshes + [lod1_obj, lod2_obj]
    _export_crew_fbx(fbx_path, rig, export_meshes)
    kb = os.path.getsize(fbx_path) / 1024.0
    print(f"[CREW V3 FBX] Exported {fbx_path} ({kb:.1f} KB) | LOD0={lod_stats['LOD0']} | LOD1={lod_stats['LOD1']} | LOD2={lod_stats['LOD2']} | Mats={sorted({m.name for o in export_meshes for m in o.data.materials if m})}")
    return fbx_path


def main():
    repo_root = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=os.path.join(repo_root, "Assets", "_Project", "Art", "Models", "CharactersAndWeapons"))
    parser.add_argument("--tex", default=os.path.join(repo_root, "Assets", "_Project", "Art", "Textures", "Characters"))
    parser.add_argument("--preview", default="")
    parser.add_argument("--only", default="all")
    args = parser.parse_args(argv)

    preview_dir = args.preview if args.preview else None
    wanted = {s.strip().lower() for s in args.only.split(",")}
    for spec in CREW_SPECS:
        if "all" in wanted or spec["id"].lower() in wanted or spec["shortName"].lower() in wanted:
            build_crew_member(spec, args.out, args.tex, preview_dir)


if __name__ == "__main__":
    main()
