"""
ZSE Rigged & Animated Hero Character Pipeline v3 (Blender 5.0 + MPFB 2.0 CC0)
Single-Owner FBX exporter for all 14 Unity-Humanoid v3 characters facing -Y in Blender
(-> native +Z forward in Unity, ZERO 180-degree hack!):
  - Char_Survivor_Hub.fbx        (1.80m layered L0..L4 Viktor v3 + weapon anchors)
  - 9 Zombie v3 archetypes       (WalkerM_A/F_A/M_B, RunnerM/F, Howler, Riot, Crawler, Bruiser)
  - 4 Raider v3 archetypes       (Scout, Breacher, Marksman, Leader)

Run via:
  blender --background --python Tools/Blender/build_characters_rigged.py -- \
      --out Assets/_Project/Art/Models/CharactersAndWeapons \
      --tex Assets/_Project/Art/Textures/Characters \
      --preview Docs/Art/Characters/V3 \
      --only all
"""

import argparse
import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler, Matrix

# Allow sibling imports from Tools/Blender
SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

# Sibling imports from Tools/Blender are loaded lazily per builder (v3 Single-Owner pipeline)


# ---------------------------------------------------------------------------
# Material & PBR Texture Wiring (Preview + Unity Material Slot Naming)
# ---------------------------------------------------------------------------

def load_image_cached(path, colorspace="sRGB"):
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


def get_or_create_char_material(
    name: str,
    tex_dir: str,
    tex_prefix: str = None,
    base_tint=(1.0, 1.0, 1.0, 1.0),
    metallic=0.0,
    roughness=0.72,
    normal_strength=0.65,
    uv_scale=(1.0, 1.0),
    emission=None,
):
    """Creates a named Mat_Char_* material with real PBR maps for Cycles preview and Unity slot mapping."""
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat

    mat = bpy.data.materials.new(name=name)
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    bsdf.inputs["Base Color"].default_value = base_tint
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness

    if emission is not None:
        bsdf.inputs["Emission Color"].default_value = emission
        bsdf.inputs["Emission Strength"].default_value = 3.0

    if tex_prefix and tex_dir:
        tc = nt.nodes.new("ShaderNodeTexCoord")
        mapping = nt.nodes.new("ShaderNodeMapping")
        mapping.inputs["Scale"].default_value = (uv_scale[0], uv_scale[1], 1.0)
        nt.links.new(tc.outputs["UV"], mapping.inputs["Vector"])

        alb_p = os.path.join(tex_dir, f"{tex_prefix}_Albedo.png")
        norm_p = os.path.join(tex_dir, f"{tex_prefix}_Normal.png")
        ao_p = os.path.join(tex_dir, f"{tex_prefix}_AO.png")
        ms_p = os.path.join(tex_dir, f"{tex_prefix}_MetallicSmoothness.png")

        alb_img = load_image_cached(alb_p, "sRGB")
        ao_img = load_image_cached(ao_p, "Non-Color")
        norm_img = load_image_cached(norm_p, "Non-Color")
        ms_img = load_image_cached(ms_p, "Non-Color")

        color_out = None
        if alb_img is not None:
            tex_alb = nt.nodes.new("ShaderNodeTexImage")
            tex_alb.image = alb_img
            nt.links.new(mapping.outputs["Vector"], tex_alb.inputs["Vector"])
            if base_tint != (1.0, 1.0, 1.0, 1.0):
                mul = nt.nodes.new("ShaderNodeMix")
                mul.data_type = "RGBA"
                mul.blend_type = "MULTIPLY"
                mul.inputs["Factor"].default_value = 1.0
                mul.inputs["B"].default_value = base_tint
                nt.links.new(tex_alb.outputs["Color"], mul.inputs["A"])
                color_out = mul.outputs["Result"]
            else:
                color_out = tex_alb.outputs["Color"]

        if color_out is not None and ao_img is not None:
            tex_ao = nt.nodes.new("ShaderNodeTexImage")
            tex_ao.image = ao_img
            nt.links.new(mapping.outputs["Vector"], tex_ao.inputs["Vector"])
            ao_mul = nt.nodes.new("ShaderNodeMix")
            ao_mul.data_type = "RGBA"
            ao_mul.blend_type = "MULTIPLY"
            ao_mul.inputs["Factor"].default_value = 0.55
            nt.links.new(color_out, ao_mul.inputs["A"])
            nt.links.new(tex_ao.outputs["Color"], ao_mul.inputs["B"])
            color_out = ao_mul.outputs["Result"]

        if color_out is not None:
            nt.links.new(color_out, bsdf.inputs["Base Color"])

        if norm_img is not None:
            tex_n = nt.nodes.new("ShaderNodeTexImage")
            tex_n.image = norm_img
            nt.links.new(mapping.outputs["Vector"], tex_n.inputs["Vector"])
            nmap = nt.nodes.new("ShaderNodeNormalMap")
            nmap.inputs["Strength"].default_value = normal_strength
            nt.links.new(tex_n.outputs["Color"], nmap.inputs["Color"])
            nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

        if ms_img is not None:
            tex_ms = nt.nodes.new("ShaderNodeTexImage")
            tex_ms.image = ms_img
            nt.links.new(mapping.outputs["Vector"], tex_ms.inputs["Vector"])
            inv = nt.nodes.new("ShaderNodeMath")
            inv.operation = "SUBTRACT"
            inv.inputs[0].default_value = 1.0
            nt.links.new(tex_ms.outputs["Alpha"], inv.inputs[1])
            nt.links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])

    return mat


def assign_mat(obj, mat):
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def set_smooth(obj, smooth=True):
    for p in obj.data.polygons:
        p.use_smooth = smooth


# ---------------------------------------------------------------------------
# UV Helpers
# ---------------------------------------------------------------------------

def get_or_create_uv_layer(bm, name="UVMap"):
    """Always uses the canonical 'UVMap' name so bpy.ops.object.join() never drops UVs to (0,0)!"""
    uv = bm.loops.layers.uv.get(name)
    if uv is None:
        uv = bm.loops.layers.uv.new(name)
    return uv


def apply_triplanar_uv(obj, scale=2.6):
    """Clean continuous world-scale triplanar/box UV for fabric & gear meshes."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    uv_layer = get_or_create_uv_layer(bm, "UVMap")
    for face in bm.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x * scale, co.y * scale
            elif ax >= ay and ax >= az:
                u, v = co.y * scale, co.z * scale
            else:
                u, v = co.x * scale, co.z * scale
            loop[uv_layer].uv = (u, v)
    bm.to_mesh(obj.data)
    bm.free()


# ---------------------------------------------------------------------------
# Mesh / Geometry Helpers (Shared by Character-Pipeline v3 Modules)
# ---------------------------------------------------------------------------

def apply_all_modifiers(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    for mod in list(obj.modifiers):
        try:
            bpy.ops.object.modifier_apply(modifier=mod.name)
        except Exception as exc:
            print(f"[WARN] modifier_apply {obj.name}/{mod.name}: {exc}")
            obj.modifiers.remove(mod)


def make_beveled_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), bevel=0.008, segments=2, mat=None, uv_scale=3.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segments, profile=0.5, affect="EDGES", clamp_overlap=True)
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
    set_smooth(obj, True)
    apply_triplanar_uv(obj, uv_scale)
    if mat:
        assign_mat(obj, mat)
    return obj


def join_objects(objs, final_name):
    objs = [o for o in objs if o is not None]
    if not objs:
        return None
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


# ---------------------------------------------------------------------------
# Weighting & Rig Binding Helpers
# ---------------------------------------------------------------------------

def bind_rigid_to_bones(mesh_obj, rig_obj, bone_weights):
    """Assigns rigid (non-stretchy) bone weights (e.g. [('mixamorig:Spine2', 1.0)]) to hard gear."""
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


def clean_bone_only_vgroups(mesh_obj):
    for vg in list(mesh_obj.vertex_groups):
        if not vg.name.startswith("mixamorig:"):
            mesh_obj.vertex_groups.remove(vg)
    bpy.ops.object.select_all(action="DESELECT")
    mesh_obj.select_set(True)
    bpy.context.view_layer.objects.active = mesh_obj
    bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)


# ---------------------------------------------------------------------------
# Survivor Loadout Weapon Attachment Helpers
# ---------------------------------------------------------------------------

def _unity_basis_to_blender_rot4(u_right, u_up, u_fwd):
    """
    Converts a desired Unity Hero-space orthonormal basis (u_right, u_up, u_fwd)
    where Unity (+X=right, +Y=up, +Z=forward) and cross(u_up, u_fwd) == u_right
    into the exact Blender 4x4 rotation matrix for a bone-parented Empty exported
    with axis_forward='-Z', axis_up='Y', bake_space_transform=False.
    Verified mapping:
      Unity R (+X_local) = (+eX_b.x, -eX_b.z, +eX_b.y)
      Unity U (+Y_local) = (-eY_b.x, +eY_b.z, -eY_b.y)
      Unity F (+Z_local) = (-eZ_b.x, +eZ_b.z, -eZ_b.y)
    """
    eX_b = Vector((+u_right.x, +u_right.z, -u_right.y)).normalized()
    eY_b = Vector((-u_up.x,    -u_up.z,    +u_up.y)).normalized()
    eZ_b = Vector((-u_fwd.x,   -u_fwd.z,   +u_fwd.y)).normalized()
    return Matrix((
        (eX_b.x, eY_b.x, eZ_b.x, 0.0),
        (eX_b.y, eY_b.y, eZ_b.y, 0.0),
        (eX_b.z, eY_b.z, eZ_b.z, 0.0),
        (0.0,    0.0,    0.0,    1.0),
    ))


def build_loadout_weapon_attachments(rig, mat_metal, mat_crowbar_red, mat_grip, pack_bounds=None):
    """
    Creates exact Unity-axis-calibrated Bone-Parented Weapon Anchors on mixamorig:Spine2
    directly on BOTH sides of Viktor's Survival Backpack (ZERO hip holster, ZERO clipping!):
      - Anchor_Back_Crowbar (RIGHT side of pack, Blender -X / Unity +X): ALL Melee World weapons
        (WP_Crowbar_World, WP_CombatKnife_World, WP_FireAxe_World; shaft +Y up, claw/blade -Z back)
      - Anchor_Back_Firearm (LEFT side of pack, Blender +X / Unity -X): ALL Firearm World weapons
        (WP_Pistol9mm_World, WP_Smg9mm_World, WP_Shotgun12g_World, WP_Carbine556_World;
         top rail +Y forward behind arm, grip/mag -Y backward, barrel -Z up for long guns / flipped down for pistol)
      - Anchor_Hand_R / Anchor_Hand_L (Co-op third-person weapon holding)
    """
    anchors = {}

    def make_bone_anchor_mat(name, bone_name, world_pos, rot_mat4):
        emp = bpy.data.objects.new(name, None)
        emp.empty_display_type = "ARROWS"
        emp.empty_display_size = 0.06
        bpy.context.collection.objects.link(emp)
        emp.parent = rig
        emp.parent_type = "BONE"
        emp.parent_bone = bone_name
        bone = rig.data.bones[bone_name]
        bone_mat = rig.matrix_world @ bone.matrix_local
        tail_offset = Matrix.Translation((0.0, bone.length, 0.0))
        parent_world = bone_mat @ tail_offset
        desired_world = Matrix.Translation(world_pos) @ rot_mat4
        emp.matrix_basis = parent_world.inverted() @ desired_world
        anchors[name] = emp
        return emp

    if pack_bounds:
        pack_min_x = pack_bounds["min_x"]
        pack_max_x = pack_bounds["max_x"]
        pack_side_y = pack_bounds["side_y"]
    else:
        pack_min_x = -0.175
        pack_max_x = 0.175
        pack_side_y = 0.215

    rake = math.radians(5.0)
    cos_r = math.cos(rake)
    sin_r = math.sin(rake)

    # 1. RIGHT side of backpack (Blender -X = Unity +X): Melee weapons (shaft +Y up, claw/blade -Z backward!)
    melee_rot4 = _unity_basis_to_blender_rot4(
        u_right=Vector((1.0, 0.0, 0.0)),
        u_up=Vector((0.0, cos_r, -sin_r)),
        u_fwd=Vector((0.0, sin_r, cos_r)),
    )
    anc_crowbar = make_bone_anchor_mat(
        "Anchor_Back_Crowbar",
        "mixamorig:Spine2",
        Vector((pack_min_x - 0.017, pack_side_y, 1.235)),
        melee_rot4,
    )

    # 2. LEFT side of backpack (Blender +X = Unity -X): ALL Firearms (top rail +Y forward, grip/mag -Y back, muzzle -Z up!)
    firearm_rot4 = _unity_basis_to_blender_rot4(
        u_right=Vector((1.0, 0.0, 0.0)),
        u_up=Vector((0.0, sin_r, cos_r)),
        u_fwd=Vector((0.0, -cos_r, sin_r)),
    )
    anc_firearm = make_bone_anchor_mat(
        "Anchor_Back_Firearm",
        "mixamorig:Spine2",
        Vector((pack_max_x + 0.022, pack_side_y + 0.010, 1.225)),
        firearm_rot4,
    )

    # Co-op hand anchors (preserved untouched)
    rh = rig.data.bones["mixamorig:RightHand"]
    lh = rig.data.bones["mixamorig:LeftHand"]
    make_bone_anchor_mat("Anchor_Hand_R", "mixamorig:RightHand", Vector(rh.tail_local), Matrix.Identity(4))
    make_bone_anchor_mat("Anchor_Hand_L", "mixamorig:LeftHand", Vector(lh.tail_local), Matrix.Identity(4))

    # 3. Preview fallback Attach_Weapon_Crowbar in EXACT WP_Crowbar_World local space (+Y shaft up, -Z claw back, seamlessly welded!)
    cb_parts = []
    cb_parts.append(make_beveled_box("CB_ShaftLower", (0.020, 0.28, 0.020), loc=(0, -0.14, 0), bevel=0.004, segments=1, mat=mat_grip, uv_scale=5.0))
    cb_parts.append(make_beveled_box("CB_ShaftMid", (0.019, 0.30, 0.019), loc=(0, 0.14, 0), bevel=0.004, segments=1, mat=mat_crowbar_red, uv_scale=5.0))
    cb_parts.append(make_beveled_box("CB_Hook1", (0.019, 0.095, 0.019), loc=(0, 0.312, -0.024), rot=(-0.62, 0, 0), bevel=0.004, segments=1, mat=mat_metal, uv_scale=6.0))
    cb_parts.append(make_beveled_box("CB_Hook2", (0.020, 0.095, 0.015), loc=(0, 0.342, -0.084), rot=(-1.35, 0, 0), bevel=0.003, segments=1, mat=mat_metal, uv_scale=6.0))
    cb_parts.append(make_beveled_box("CB_HookTip", (0.028, 0.014, 0.068), loc=(0, 0.320, -0.145), rot=(-0.48, 0, 0), bevel=0.002, segments=1, mat=mat_metal, uv_scale=6.0))
    cb_parts.append(make_beveled_box("CB_Chisel", (0.026, 0.068, 0.012), loc=(0, -0.302, 0.008), rot=(-0.28, 0, 0), bevel=0.002, segments=1, mat=mat_metal, uv_scale=6.0))
    cb_obj = join_objects(cb_parts, "Attach_Weapon_Crowbar")
    cb_obj.parent = anc_crowbar
    cb_obj.matrix_parent_inverse = Matrix.Identity(4)

    # 4. Preview fallback Attach_Weapon_Pistol9mm on LEFT side of backpack (barrel down +Z_anchor, grip back -Y_anchor)
    p_parts = []
    p_parts.append(make_beveled_box("P9_Slide", (0.032, 0.038, 0.220), loc=(0, 0.044, 0.035), bevel=0.005, segments=1, mat=mat_metal, uv_scale=6.0))
    p_parts.append(make_beveled_box("P9_Frame", (0.030, 0.024, 0.200), loc=(0, 0.018, 0.028), bevel=0.004, segments=1, mat=mat_grip, uv_scale=6.0))
    p_parts.append(make_beveled_box("P9_Grip", (0.030, 0.115, 0.052), loc=(0, -0.044, -0.060), rot=(-0.22, 0, 0), bevel=0.005, segments=1, mat=mat_grip, uv_scale=6.0))
    p_parts.append(make_beveled_box("P9_TriggerGuard", (0.014, 0.028, 0.052), loc=(0, -0.008, 0.008), bevel=0.002, segments=1, mat=mat_grip, uv_scale=6.0))
    p_obj = join_objects(p_parts, "Attach_Weapon_Pistol9mm")
    p_obj.parent = anc_firearm
    p_obj.matrix_parent_inverse = Matrix.Identity(4)

    return anc_crowbar, anc_firearm, cb_obj, p_obj


# ---------------------------------------------------------------------------
# Character-Pipeline v3 FBX Exporters (Single-Owner for All 14 Characters)
# ---------------------------------------------------------------------------

def _reset_shapekeys_and_pose(rig, meshes):
    """Resets all ShapeKeys to 0.0 (Basis) and restores clean A-pose rest skeleton."""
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


def _export_v2_character_fbx(fbx_path, rig, meshes, anchors=None):
    """Exports a clean A-pose rest-bind Unity Humanoid FBX (Mixamo provides animations in Unity)."""
    _reset_shapekeys_and_pose(rig, meshes)
    os.makedirs(os.path.dirname(fbx_path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    for o in meshes:
        if o is not None:
            o.select_set(True)
    if anchors:
        for a in anchors:
            if a is not None:
                a.select_set(True)
    bpy.context.view_layer.objects.active = rig

    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=True,
        object_types={"ARMATURE", "MESH", "EMPTY"},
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


def _v3_decimate_to_tris(obj, target_tris, delimit_uv=False):
    """Safely collapses a rigged or static mesh down to ~target_tris while preserving material boundaries & UVs."""
    if obj is None or obj.type != "MESH" or target_tris <= 0:
        return 0
    cur_tris = sum(max(0, len(p.vertices) - 2) for p in obj.data.polygons)
    if cur_tris <= int(target_tris):
        return cur_tris
    saved_parent = obj.parent
    saved_arms = [(m.name, m.object) for m in obj.modifiers if m.type == "ARMATURE"]
    for m in list(obj.modifiers):
        if m.type == "ARMATURE":
            obj.modifiers.remove(m)
    obj.parent = None
    ratio = max(0.06, min(0.99, float(target_tris) / float(cur_tris)))
    hero_verts = set()
    if "v3_lod_protect" in obj.data.attributes:
        _pattr = obj.data.attributes["v3_lod_protect"]
        if len(_pattr.data) == len(obj.data.vertices):
            hero_verts = {i for i, d in enumerate(_pattr.data) if int(d.value) > 0}
    _vg_prot_name = None
    if hero_verts:
        _vg_p = obj.vertex_groups.get("_LOD_Protect") or obj.vertex_groups.new(name="_LOD_Protect")
        _all_i = set(range(len(obj.data.vertices)))
        _non_p = sorted(_all_i - hero_verts)
        if _non_p:
            _vg_p.add(_non_p, 1.0, "REPLACE")
        _vg_p.add(sorted(hero_verts), 0.02, "REPLACE")
        _vg_prot_name = _vg_p.name
    dec = obj.modifiers.new("V3_BudgetDecimate", "DECIMATE")
    dec.decimate_type = "COLLAPSE"
    dec.ratio = ratio
    dec.delimit = {"MATERIAL"}
    if _vg_prot_name is not None:
        dec.vertex_group = _vg_prot_name
        dec.vertex_group_factor = 1.0
    dec.use_collapse_triangulate = False
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=dec.name)
    if _vg_prot_name is not None and _vg_prot_name in obj.vertex_groups:
        obj.vertex_groups.remove(obj.vertex_groups[_vg_prot_name])
    set_smooth(obj, True)
    if obj.data.uv_layers:
        obj.data.uv_layers[0].name = "UVMap"
        obj.data.uv_layers.active_index = 0
        obj.data.uv_layers[0].active_render = True
    if saved_parent is not None:
        obj.parent = saved_parent
    for aname, aobj in saved_arms:
        am = obj.modifiers.new(aname, "ARMATURE")
        am.object = aobj
        am.use_vertex_groups = True
    return sum(max(0, len(p.vertices) - 2) for p in obj.data.polygons)


def _v3_optimize_hidden_head_tris(head_obj, rig, target_tris=5950):
    """
    Trims non-visible body polygons below the collar while keeping the ENTIRE front face,
    rounded occiput/back-of-head skull, ears, full 360-degree neck cylinder, sealed
    collarbone/V-neck chest skin, and crown dome intact (ZERO missing back-of-head!).
    """
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_y = eye_l.y
    eye_z = eye_l.z
    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z

    # Keep full front chest/clavicle/neck skin down to z=1.36 (abs(x)<0.135, y<0.065)
    # so open shirt collar has ZERO black voids from any camera angle!
    bm = bmesh.new()
    bm.from_mesh(head_obj.data)
    del_f = []
    for f in bm.faces:
        c = f.calc_center_median()
        in_vneck_chest = (c.y < 0.065 and abs(c.x) < 0.135 and c.z >= 1.36)
        if c.z < neck_z - 0.025 and not in_vneck_chest:
            del_f.append(f)
    if del_f:
        bmesh.ops.delete(bm, geom=del_f, context="FACES")
        orph = [v for v in bm.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm, geom=orph, context="VERTS")
    bm.to_mesh(head_obj.data)
    bm.free()
    head_obj.data.update()

    cur_tris = sum(max(0, len(p.vertices) - 2) for p in head_obj.data.polygons)
    if cur_tris <= target_tris:
        print(f"[CHAR V3] Head kept intact (0% decimation): {cur_tris} tris")
        return cur_tris

    # Protect 100% of front face, crown dome, ears, FULL occiput silhouette, and FULL 360-deg neck!
    # Note: In Blender DECIMATE, ratio applies to the ENTIRE mesh face count, NOT just vertex-group faces.
    # Never pass desired_nonface/nonface_tris as ratio with weight=0.0 on protected verts — that collapses
    # the entire unprotected back-of-head & neck into a flat vertical slice!
    vg_dec = head_obj.vertex_groups.get("_V3_NonFace") or head_obj.vertex_groups.new(name="_V3_NonFace")
    nonface = []
    face_prot = []
    for v in head_obj.data.vertices:
        p = v.co
        is_front_face = (
            p.y < eye_y + 0.088
            and p.z >= eye_z - 0.135
            and p.z <= eye_z + 0.078
            and abs(p.x) <= 0.105
        )
        is_crown_dome = (p.z >= eye_z + 0.068)
        is_neck_ring = (p.z >= neck_z - 0.035 and p.z <= eye_z - 0.055)
        is_front_neck = (p.y < eye_y + 0.065 and p.z >= 1.36 and p.z < eye_z - 0.120 and abs(p.x) <= 0.085)
        if is_front_face or is_crown_dome or is_neck_ring or is_front_neck:
            face_prot.append(v.index)
        else:
            nonface.append(v.index)

    if not nonface or len(nonface) < 40:
        head_obj.vertex_groups.remove(vg_dec)
        print(f"[CHAR V3] Head kept intact (full skull & neck preserved): {cur_tris} tris")
        return cur_tris

    vg_dec.add(nonface, 1.0, "REPLACE")
    if face_prot:
        vg_dec.add(face_prot, 0.0, "REPLACE")

    nonface_set = set(nonface)
    nonface_tris = sum(
        max(0, len(p.vertices) - 2)
        for p in head_obj.data.polygons
        if all(vi in nonface_set for vi in p.vertices)
    )
    if nonface_tris < 40:
        head_obj.vertex_groups.remove(vg_dec)
        print(f"[CHAR V3] Head kept intact (nonface interior too small={nonface_tris}): {cur_tris} tris")
        return cur_tris

    # Keep at least 72% of back-of-head topology AND compute the TRUE total-mesh ratio!
    min_nonface_keep = int(nonface_tris * 0.72)
    desired_nonface = max(min_nonface_keep, nonface_tris - max(0, cur_tris - target_tris))
    total_target = cur_tris - max(0, nonface_tris - desired_nonface)
    safe_total_ratio = max(0.84, min(0.99, float(total_target) / max(1.0, float(cur_tris))))
    if safe_total_ratio >= 0.985:
        head_obj.vertex_groups.remove(vg_dec)
        print(f"[CHAR V3] Head kept intact (ratio={safe_total_ratio:.3f}): {cur_tris} tris")
        return cur_tris

    dec = head_obj.modifiers.new("V3_BackHeadDecimate", "DECIMATE")
    dec.decimate_type = "COLLAPSE"
    dec.ratio = safe_total_ratio
    dec.vertex_group = vg_dec.name
    dec.vertex_group_factor = 1.0
    dec.use_collapse_triangulate = False
    bpy.ops.object.select_all(action="DESELECT")
    head_obj.select_set(True)
    bpy.context.view_layer.objects.active = head_obj
    bpy.ops.object.modifier_apply(modifier=dec.name)
    if "_V3_NonFace" in head_obj.vertex_groups:
        head_obj.vertex_groups.remove(head_obj.vertex_groups["_V3_NonFace"])
    set_smooth(head_obj, True)
    final_tris = sum(max(0, len(p.vertices) - 2) for p in head_obj.data.polygons)
    print(f"[CHAR V3] Head optimized safely (full skull & neck kept!): {cur_tris} -> {final_tris} tris (ratio={safe_total_ratio:.3f}, protected={len(face_prot)} verts)")
    return final_tris


def _v3_trim_glove_cuffs(gloves_obj, rig, forearm_offset=0.014):
    """Trims upper glove cuffs cleanly inside the jacket sleeves to guarantee 0% wrist clipping."""
    bm = bmesh.new()
    bm.from_mesh(gloves_obj.data)
    del_faces = []
    for side_prefix in ("Left", "Right"):
        w_b = rig.data.bones[f"mixamorig:{side_prefix}Hand"]
        fa_b = rig.data.bones[f"mixamorig:{side_prefix}ForeArm"]
        wrist_p = Vector(w_b.head_local)
        up_arm = (Vector(fa_b.head_local) - wrist_p).normalized()
        for f in bm.faces:
            c = f.calc_center_median()
            if (c - wrist_p).length < 0.30 and (c - wrist_p).dot(up_arm) > forearm_offset:
                del_faces.append(f)
    if del_faces:
        bmesh.ops.delete(bm, geom=list(set(del_faces)), context="FACES")
        orphan = [v for v in bm.verts if len(v.link_faces) == 0]
        if orphan:
            bmesh.ops.delete(bm, geom=orphan, context="VERTS")
    bm.to_mesh(gloves_obj.data)
    bm.free()
    gloves_obj.data.update()


def _build_v3_preview_material(name, albedo_path, normal_path=None, mask_path=None, is_skin=False, is_hair=False, is_eye=False, alpha_cutoff=0.25):
    """Builds a Cycles-accurate material wired to the newly baked v3 texture set (Unity slot name matches 1:1)."""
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
    t_alb.image = load_image_cached(albedo_path, "sRGB")
    nt.links.new(tc.outputs["UV"], t_alb.inputs["Vector"])

    if is_hair:
        nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])
        # Soft feathered alpha in Cycles preview (matches Unity ZSE/CharacterPBR dithered ClipHairDithered!)
        nt.links.new(t_alb.outputs["Alpha"], bsdf.inputs["Alpha"])
        bsdf.inputs["Roughness"].default_value = 0.68
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.34
        return mat

    if is_eye:
        nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])
        bsdf.inputs["Roughness"].default_value = 0.06
        if "Coat Weight" in bsdf.inputs:
            bsdf.inputs["Coat Weight"].default_value = 1.0
            bsdf.inputs["Coat Roughness"].default_value = 0.02
        return mat

    color_out = t_alb.outputs["Color"]
    if mask_path and os.path.isfile(mask_path):
        t_mask = nt.nodes.new("ShaderNodeTexImage")
        t_mask.image = load_image_cached(mask_path, "Non-Color")
        nt.links.new(tc.outputs["UV"], t_mask.inputs["Vector"])
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t_mask.outputs["Color"], sep.inputs["Color"])

        # AO (G) gentle multiply for Cycles preview depth
        ao_mul = nt.nodes.new("ShaderNodeMix")
        ao_mul.data_type = "RGBA"
        ao_mul.blend_type = "MULTIPLY"
        ao_mul.inputs["Factor"].default_value = 0.35 if is_skin else 0.48
        nt.links.new(color_out, ao_mul.inputs["A"])
        nt.links.new(sep.outputs["Green"], ao_mul.inputs["B"])
        color_out = ao_mul.outputs["Result"]

        # Metallic (R)
        nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])

        # Roughness = 1 - Smoothness (A)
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
        t_n.image = load_image_cached(normal_path, "Non-Color")
        nt.links.new(tc.outputs["UV"], t_n.inputs["Vector"])
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = 0.78 if is_skin else 1.05
        nt.links.new(t_n.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])

    if is_skin:
        if "Subsurface Weight" in bsdf.inputs:
            bsdf.inputs["Subsurface Weight"].default_value = 0.05
        if "Subsurface Scale" in bsdf.inputs:
            bsdf.inputs["Subsurface Scale"].default_value = 0.005
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.36
    elif "Sheen Weight" in bsdf.inputs:
        bsdf.inputs["Sheen Weight"].default_value = 0.20

    return mat


def build_survivor_hub_rigged(out_dir, tex_dir, preview_dir=None):
    """
    Builds Hero Pilot Viktor v3 (Char_Survivor_Hub.fbx) from character_pipeline_manifest.json:
      - 1.80m MPFB2 human with all 21 facial morph targets (0% face decimation!)
      - Real MPFB2 assets: male_casualsuit05 (jacket+collar only), cortu_cargo_pants,
        toigo_ankle_boots_male, toigo_gloves_short, short04, mindfront_eyebrows_05 (card carrier),
        eyelashes01, wdg_scruffy_beard, polar eyeballs
      - Curated GearKit: ZSE_Gear_SurvivalPack, ZSE_Gear_PackHarness, ZSE_Gear_Beanie, ZSE_Gear_CoopPatch
      - Consolidated 2 main texture sets (Head + Outfit Atlas w/ ZoneMask) + Hair 4-Q RGBA Atlas + Eye + Detail Normals
      - Exact uvTransforms persisted to Tools/Blender/char_v3_viktor_uv_cache.json for 1:1 FP_Viktor_Arms parity
      - BlendShapes: Blink, BrowAngry, JawOpen, Compressed_Hair (L0), Compressed_UnderVest (L2)
      - 3-tier LODs: LOD0 (14k-19k), Char_Survivor_LOD1 (~5.5k, 4-bone), Char_Survivor_LOD2 (~2.2k, 2-bone)
    """
    import json
    import char_v3_core as v3
    import char_v3_baker as baker
    import char_v3_gearkit as gearkit
    import char_v3_lookdev as lookdev

    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)
    spec = v3.get_character_spec("survivor_viktor")
    tex_cfg = spec["textures"]
    pal = spec["palette"]

    # 1. Create 1.80m MPFB2 Viktor with all 21 face morphs; keep HelperGeometry until AFTER all .mhclo fits!
    body_ref, rig = v3.create_mpfb_human_v3(
        spec["macro"],
        face_morphs=spec["faceMorphs"],
        target_height=spec["targetHeight"],
    )
    rig.name = "Char_Survivor_Hub_Rig"
    body_ref.name = "_RefBody_MPFB"
    set_smooth(body_ref, True)

    # 2. Fit all MPFB2 garments & facial hair assets BEFORE stripping HelperGeometry
    suit_obj, suit_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", "male_casualsuit05", "Clothes")
    pants_obj, pants_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", "cortu_cargo_pants", "Clothes")
    boots_obj, boots_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", "toigo_ankle_boots_male", "Clothes")
    gloves_obj, gloves_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", "toigo_gloves_short", "Clothes")
    hair_obj, hair_dir = v3.load_mpfb_mhclo_v3(body_ref, "hair", spec["mpfbHair"], "Hair")
    brows_obj, brows_dir = v3.load_mpfb_mhclo_v3(body_ref, "eyebrows", spec["mpfbEyebrows"], "Eyebrows")
    lashes_obj, lashes_dir = v3.load_mpfb_mhclo_v3(body_ref, "eyelashes", spec["mpfbEyelashes"], "Eyelashes")
    # Subtle masculine eyelashes: trim length/protrusion back 32% toward eyelid rim (0 mascara look!)
    eye_l_v = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_r_v = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    for lv in lashes_obj.data.vertices:
        ec = eye_l_v if lv.co.x >= 0.0 else eye_r_v
        hinge = Vector((lv.co.x, ec.y - 0.0082, ec.z + (0.0040 if lv.co.z >= ec.z else -0.0038)))
        if lv.co.y < hinge.y:
            lv.co.y = hinge.y + (lv.co.y - hinge.y) * 0.62
        lv.co.z = hinge.z + (lv.co.z - hinge.z) * 0.68
    lashes_obj.data.update()
    beard_asset = spec.get("mpfbBeard") or "grinsegold_beard_sigmund_wip"
    beard_obj, beard_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", beard_asset, "Clothes")

    # Extract masked head skin (sealed V-neck chest down to 1.36m, 0% front-face decimation!), THEN strip helpers
    head_obj = v3.extract_masked_head_and_hands_v3(
        body_ref, rig, name="L0_HeadSkin", min_z_fallback=1.36, keep_hands=False
    )
    v3.remove_helper_geometry_v3(body_ref)
    _v3_optimize_hidden_head_tris(head_obj, rig, target_tris=5950)

    # Split jacket + collar only (discard casualsuit05 pants since Viktor wears cortu_cargo_pants!)
    jacket_outer, collar_shirt = v3.split_casualsuit05_jacket_only(suit_obj, collar_clearance=0.0025, rig=rig)
    gearkit.bind_multi_bone_weights(jacket_outer, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    gearkit.bind_multi_bone_weights(collar_shirt, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    # Trim upper glove cuffs cleanly inside jacket sleeves BEFORE decimation (0% wrist clipping!)
    _v3_trim_glove_cuffs(gloves_obj, rig, forearm_offset=0.015)

    # 3. Fit curated GearKit assets onto jacket/body (0% lapel/strap clipping!)
    pack_obj, harness_obj, pack_bounds = gearkit.fit_survival_pack_to_character(jacket_outer, rig)
    beanie_obj = gearkit.fit_beanie_to_character(body_ref, rig)

    # 4. Budget-tuned LOD0 decimation (0% front-face decimation, delimit MATERIAL!) -> 14,000-19,000 tris total
    _v3_decimate_to_tris(jacket_outer, 1680, delimit_uv=False)
    _v3_decimate_to_tris(collar_shirt, 900, delimit_uv=False)
    _v3_decimate_to_tris(boots_obj, 900, delimit_uv=False)
    _v3_decimate_to_tris(gloves_obj, 880, delimit_uv=False)
    _v3_decimate_to_tris(pack_obj, 1960, delimit_uv=False)
    _v3_decimate_to_tris(harness_obj, 840, delimit_uv=False)
    _v3_decimate_to_tris(beanie_obj, 980, delimit_uv=False)

    # Fit shoulder patches AFTER jacket decimation so they conform to the final shipped sleeves.
    # Keep ZSE_Gear_CoopPatch un-decimated: Collapse Decimate with delimit=MATERIAL destroys border/chevron (#266).
    bpy.context.view_layer.update()
    patches_obj = gearkit.fit_coop_patches_to_character(jacket_outer, rig)

    # Refresh clean weights onto decimated wearable gear
    gearkit.bind_multi_bone_weights(jacket_outer, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    gearkit.bind_multi_bone_weights(collar_shirt, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    gearkit.bind_multi_bone_weights(boots_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    gearkit.bind_multi_bone_weights(gloves_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    gearkit.bind_multi_bone_weights(pants_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    gearkit.bind_multi_bone_weights(beard_obj, head_obj, rig, smooth_iters=2, smooth_factor=0.35)
    gearkit.bind_multi_bone_weights(harness_obj, jacket_outer, rig, smooth_iters=3, smooth_factor=0.50)
    gearkit.bind_multi_bone_weights(patches_obj, jacket_outer, rig, smooth_iters=2, smooth_factor=0.45)

    # 5. Bake shared micro-detail normals + Set A (Head) + Set B (Outfit Atlas) + Hair Atlas + Eye
    baker.ensure_shared_character_detail_normals(tex_dir, size=256)

    head_maps = baker.bake_character_head_skin_set_v3(
        head_obj,
        rig,
        tex_dir,
        skin_asset_stem=spec["mpfbSkin"],
        prefix=tex_cfg["headPrefix"],
        albedo_size=int(tex_cfg["headAlbedoSize"]),
        map_size=int(tex_cfg["headMapSize"]),
        beard_stubble_strength=0.80,
        weathering_strength=0.45,
    )

    outfit_entries = [
        {"obj": jacket_outer, "role": "jacket",  "asset_dir": suit_dir,   "base_rgb": tuple(pal["jacket"])},
        {"obj": collar_shirt, "role": "collar",  "asset_dir": suit_dir,   "base_rgb": tuple(pal["collar"])},
        {"obj": patches_obj,  "role": "patch",   "base_rgb": tuple(pal["patch"]),
         "material_zones": {
             "gearzone_patchfabric": {"base_rgb": tuple(pal["patch"]), "zone_rgb": (0.0, 0.0, 1.0)},
             "gearzone_patchvelcro": {"base_rgb": (0.14, 0.14, 0.13), "zone_rgb": (0.0, 0.0, 0.0)},
             "gearzone_patchborder": {"base_rgb": (0.16, 0.16, 0.15), "zone_rgb": (0.0, 0.0, 0.0)},
         }},
        {"obj": pants_obj,    "role": "pants",   "asset_dir": pants_dir,  "base_rgb": tuple(pal["pants"])},
        {"obj": boots_obj,    "role": "boots",   "asset_dir": boots_dir,  "base_rgb": tuple(pal["boots"])},
        {"obj": gloves_obj,   "role": "gloves",  "asset_dir": gloves_dir, "base_rgb": tuple(pal["gloves"])},
        {"obj": pack_obj,     "role": "pack",    "base_rgb": tuple(pal["pack"])},
        {"obj": harness_obj,  "role": "harness", "base_rgb": tuple(pal["harness"])},
        {"obj": beanie_obj,   "role": "beanie",  "base_rgb": tuple(pal["beanie"])},
    ]
    outfit_maps = baker.bake_character_outfit_atlas_v3(
        outfit_entries,
        tex_dir,
        prefix=tex_cfg["outfitPrefix"],
        albedo_size=int(tex_cfg["outfitAlbedoSize"]),
        map_size=int(tex_cfg["outfitMapSize"]),
        zone_mask_size=int(tex_cfg["zoneMaskSize"]),
    )

    # Persist exact uvTransforms deterministically for FP_Viktor_Arms parity!
    uv_cache_path = os.path.join(SCRIPT_DIR, "char_v3_viktor_uv_cache.json")
    with open(uv_cache_path, "w", encoding="utf-8") as fh:
        json.dump(
            {
                "schemaVersion": "3.0",
                "outfitPrefix": tex_cfg["outfitPrefix"],
                "uvTransforms": outfit_maps["uvTransforms"],
            },
            fh,
            indent=2,
        )
    print(f"[CHAR V3] Saved Viktor UV cache -> {uv_cache_path}")

    beard_boundary_mask = baker.compute_beard_boundary_fade_mask(
        beard_obj, size=int(tex_cfg["hairAtlasSize"]) // 2, fade_dist_m=0.014
    )
    hair_maps = baker.bake_character_hair_atlas_v3(
        {
            "hair":      {"obj": hair_obj,   "asset_dir": hair_dir,   "tint": tuple(pal["hair"])},
            "beard":     {"obj": beard_obj,  "asset_dir": beard_dir,  "tint": tuple(pal["beard"]), "boundary_mask": beard_boundary_mask},
            "eyebrows":  {"obj": brows_obj,  "asset_dir": brows_dir,  "tint": (0.21, 0.16, 0.12)},
            "eyelashes": {"obj": lashes_obj, "asset_dir": lashes_dir, "tint": (0.07, 0.055, 0.048)},
        },
        tex_dir,
        prefix=tex_cfg["hairPrefix"],
        size=int(tex_cfg["hairAtlasSize"]),
    )

    eye_path = baker.generate_eye_texture_v3(
        os.path.join(tex_dir, "T_Char_Eye_Viktor_Albedo.png"),
        size=512,
        iris_rgb=tuple(pal["iris"]),
        zombie_mode=False,
    )

    # 6. Create canonical Unity material slots (1:1 match with CharacterOverhaulBuilder.cs)
    mat_head = _build_v3_preview_material(
        "Mat_Char_V3_Viktor_Head",
        head_maps["albedo"],
        head_maps["normal"],
        head_maps["maskMap"],
        is_skin=True,
    )
    mat_eye = _build_v3_preview_material("Mat_Char_V3_Viktor_Eye", eye_path, is_eye=True)
    mat_hair = _build_v3_preview_material(
        "Mat_Char_V3_Viktor_Hair", hair_maps["albedo"], is_hair=True, alpha_cutoff=0.22
    )
    mat_outfit = _build_v3_preview_material(
        "Mat_Char_V3_Viktor_Outfit",
        outfit_maps["albedo"],
        outfit_maps["normal"],
        outfit_maps["maskMap"],
    )

    # Fallback weapon materials (preserved identically for Attach_Weapon_*)
    mat_metal = get_or_create_char_material(
        "Mat_Char_Gunmetal", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.36, 0.39, 0.42, 1.0), metallic=0.78, roughness=0.38, normal_strength=0.25, uv_scale=(3.0, 3.0),
    )
    mat_crowbar_red = get_or_create_char_material(
        "Mat_Char_CrowbarRed", None, None,
        base_tint=(0.24, 0.05, 0.04, 1.0), metallic=0.38, roughness=0.46,
    )
    mat_sole = get_or_create_char_material(
        "Mat_Char_Survivor_Rubber", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.28, 0.28, 0.27, 1.0), metallic=0.02, roughness=0.82, normal_strength=0.55, uv_scale=(3.2, 3.2),
    )

    # Assign exact materials prior to layer joins
    assign_mat(head_obj, mat_head)
    eye_objs = v3.build_eyeballs_v3(rig, mat_eye=mat_eye, radius=0.0124, y_offset=-0.0028)
    for ho in (hair_obj, beard_obj, brows_obj, lashes_obj):
        assign_mat(ho, mat_hair)
    for oo in (jacket_outer, collar_shirt, patches_obj, pants_obj, boots_obj, gloves_obj, pack_obj, harness_obj, beanie_obj):
        assign_mat(oo, mat_outfit)

    # 7. Join canonical LOD0 Layer Meshes & add BlendShapes
    l0_obj, part_ranges = v3.join_l0_parts_with_ranges(
        {
            "head": head_obj,
            "eyes": eye_objs,
            "lashes": lashes_obj,
            "brows": brows_obj,
            "beard": beard_obj,
            "hair": hair_obj,
        },
        rig,
        name="L0_Body_HeadHands_LOD0",
    )
    v3.add_facial_blendshapes_v3(
        l0_obj,
        rig,
        body_ref=body_ref,
        part_ranges=part_ranges,
        include_blink=True,
        include_brow_angry=True,
        include_jaw_open=True,
        include_compressed_hair=True,
    )

    for grp_obj in (pants_obj, boots_obj, gloves_obj, jacket_outer, collar_shirt, patches_obj, pack_obj, harness_obj, beanie_obj):
        for m in list(grp_obj.modifiers):
            if m.type == "ARMATURE":
                grp_obj.modifiers.remove(m)
        grp_obj.parent = None
        v3.ensure_canonical_uvmap(grp_obj)

    l1_obj = join_objects([pants_obj, boots_obj, gloves_obj], "L1_Base_CargoPantsBoots_LOD0")
    clean_bone_only_vgroups(l1_obj)
    l1_obj.parent = rig
    l1_obj.modifiers.new("Armature", "ARMATURE").object = rig

    l2_obj = join_objects([jacket_outer, collar_shirt, patches_obj], "L2_Outer_FieldJacket_LOD0")
    clean_bone_only_vgroups(l2_obj)
    v3.add_compressed_undervest_shapekey_v3(l2_obj, body_ref, default_value=0.0)
    l2_obj.parent = rig
    l2_obj.modifiers.new("Armature", "ARMATURE").object = rig

    l4_pack = join_objects([pack_obj, harness_obj], "L4_Pack_SurvivalBackpack_LOD0")
    clean_bone_only_vgroups(l4_pack)
    l4_pack.parent = rig
    l4_pack.modifiers.new("Armature", "ARMATURE").object = rig

    l4_head = beanie_obj
    l4_head.name = "L4_Head_Beanie_LOD0"
    l4_head.data.name = "L4_Head_Beanie_LOD0_Mesh"
    clean_bone_only_vgroups(l4_head)
    l4_head.parent = rig
    l4_head.modifiers.new("Armature", "ARMATURE").object = rig

    # 8. Generate LOD1 (~5.5k, 4-bone) and LOD2 (~2.2k, 2-bone) while leaving LOD0 untouched!
    lod0_layers = [l0_obj, l1_obj, l2_obj, l4_pack, l4_head]
    lod_res = v3.generate_character_lods_v3(
        rig,
        lod0_layers,
        prefix="Char_Survivor",
        lod1_target=5500,
        lod2_target=2200,
        head_protect_z=1.50,
    )
    lod1_obj = lod_res["lod1"]
    lod2_obj = lod_res["lod2"]
    lod_stats = lod_res["stats"]

    # 9. Bilateral weapon anchors on Spine2 + hand anchors + fallback loadout weapons
    anc_cb, anc_fa, wp_cb, wp_p9 = build_loadout_weapon_attachments(
        rig, mat_metal, mat_crowbar_red, mat_sole, pack_bounds=pack_bounds
    )

    # Delete body_ref BEFORE LookDev rendering and FBX export!
    head_z = float(rig.data.bones["mixamorig:LeftEye"].head_local.z)
    bpy.data.objects.remove(body_ref, do_unlink=True)

    # 10. Optional LookDev Studio Contact Sheet & Individual PNGs
    if preview_dir:
        lod1_obj.hide_render = True
        lod2_obj.hide_render = True
        lookdev.render_character_lookdev_sheet(
            preview_dir,
            prefix="Viktor",
            char_height=float(spec["targetHeight"]),
            head_z=head_z,
            beanie_obj=l4_head,
            l0_obj=l0_obj,
            lod0_objs=lod0_layers + [wp_cb, wp_p9],
            lod1_obj=lod1_obj,
            lod2_obj=lod2_obj,
            samples=32,
            save_individual=True,
        )

    # 11. Reset ALL ShapeKeys to 0.0 (Basis) & reset pose before exporting clean A-pose FBX
    export_meshes = lod0_layers + [lod1_obj, lod2_obj, wp_cb, wp_p9]
    anchors = [o for o in (anc_cb, anc_fa) if o is not None]
    for hand_anc in ("Anchor_Hand_R", "Anchor_Hand_L"):
        ho = bpy.data.objects.get(hand_anc)
        if ho is not None:
            anchors.append(ho)

    fbx_path = os.path.join(out_dir, "Char_Survivor_Hub.fbx")
    _export_v2_character_fbx(fbx_path, rig, export_meshes, anchors)

    print(
        f"[ZSE BLENDER FBX] Exported {fbx_path} | "
        f"LOD0={lod_stats['LOD0']} (per-mesh={lod_stats['perMeshLOD0']}) | "
        f"LOD1={lod_stats['LOD1']} | LOD2={lod_stats['LOD2']}"
    )
    print(
        f"[CHAR V3 SUMMARY] L0_BlendShapes="
        f"{[kb.name for kb in l0_obj.data.shape_keys.key_blocks] if l0_obj.data.shape_keys else []} | "
        f"L2_BlendShapes="
        f"{[kb.name for kb in l2_obj.data.shape_keys.key_blocks] if l2_obj.data.shape_keys else []}"
    )
    print(
        f"[CHAR V3 SUMMARY] Materials="
        f"{sorted({m.name for o in export_meshes for m in o.data.materials if m})}"
    )
    print(
        f"[CHAR V3 SUMMARY] UVs="
        f"{ {o.name: [u.name for u in o.data.uv_layers] for o in export_meshes} }"
    )


def _build_v3_solid_material(
    name,
    base_rgba,
    metallic=0.0,
    roughness=0.45,
    alpha=1.0,
    is_transparent=False,
    emission=None,
    emission_strength=0.0,
    coat_weight=0.0,
):
    """Builds a 0-texture material slot (teeth, tongue, riot visor, raider lens, emissive lamp)."""
    old = bpy.data.materials.get(name)
    if old is not None:
        bpy.data.materials.remove(old)
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (base_rgba[0], base_rgba[1], base_rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if is_transparent:
        bsdf.inputs["Alpha"].default_value = alpha
        if "Transmission Weight" in bsdf.inputs:
            bsdf.inputs["Transmission Weight"].default_value = 0.55
        if "IOR" in bsdf.inputs:
            bsdf.inputs["IOR"].default_value = 1.58
    if emission is not None and emission_strength > 0.0:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (emission[0], emission[1], emission[2], 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = float(emission_strength)
    if coat_weight > 0.0 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = float(coat_weight)
        bsdf.inputs["Coat Roughness"].default_value = 0.08
    elif (not is_transparent) and "Coat Weight" in bsdf.inputs and roughness < 0.35 and emission is None:
        bsdf.inputs["Coat Weight"].default_value = 0.5
        bsdf.inputs["Coat Roughness"].default_value = 0.14
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def _v3_optimize_zombie_skin_tris(skin_obj, rig, target_head_tris=5200, keep_bare_body=False):
    """
    Safely optimizes zombie skin geometry PER REGION (ZERO vertex-group hand annihilation!):
      - Keeps 100% of front face, eyes, mouth, crown & front neck at full detail (0% decimation!)
      - Splits off bare hands / forearms / knees / feet / ribs so each region collapses gently
        and evenly (preserving ALL 5 fingers on every bare hand!)
      - Returns the updated skin_obj (rejoined cleanly with canonical UVMap).
    """
    import char_v3_core as v3
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_y = eye_l.y
    eye_z = eye_l.z
    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z

    cur_tris = v3.count_tris(skin_obj)
    if cur_tris <= target_head_tris:
        return cur_tris

    # Classify faces into head/neck vs bare body appendages (hands/arms/knees/feet/chest)
    bm = bmesh.new()
    bm.from_mesh(skin_obj.data)
    bm.verts.ensure_lookup_table()
    head_vidxs = set()
    bare_vidxs = set()
    for f in bm.faces:
        c = f.calc_center_median()
        is_head_island = (c.z >= neck_z - 0.17 and abs(c.x) <= 0.165)
        if is_head_island:
            for v in f.verts:
                head_vidxs.add(v.index)
        else:
            for v in f.verts:
                bare_vidxs.add(v.index)
    bm.free()

    # If no bare appendages exist, apply a gentle safe uniform decimation only to rear skull!
    if not bare_vidxs:
        return cur_tris

    # Build temporary bare-body subset and head subset (never mix VG ratios across both!)
    def _split_mesh(keep_set, nm):
        d_copy = skin_obj.data.copy()
        d_copy.name = nm + "_Mesh"
        o = bpy.data.objects.new(nm, d_copy)
        bpy.context.collection.objects.link(o)
        for vg in skin_obj.vertex_groups:
            if vg.name not in o.vertex_groups:
                o.vertex_groups.new(name=vg.name)
        b = bmesh.new()
        b.from_mesh(o.data)
        b.verts.ensure_lookup_table()
        # Keep faces where majority of verts are in keep_set (prevents orphan cracks!)
        del_f = [f for f in b.faces if sum(1 for v in f.verts if v.index in keep_set) < len(f.verts) * 0.5]
        if del_f:
            bmesh.ops.delete(b, geom=del_f, context="FACES")
            orph = [v for v in b.verts if len(v.link_faces) == 0]
            if orph:
                bmesh.ops.delete(b, geom=orph, context="VERTS")
        b.to_mesh(o.data)
        b.free()
        o.data.update()
        v3.ensure_canonical_uvmap(o)
        set_smooth(o, True)
        return o

    # Split cleanly along exact face predicate (0 shared face loss!)
    head_part = _split_mesh(head_vidxs, "_TmpZHead")
    bare_part = _split_mesh(bare_vidxs - head_vidxs, "_TmpZBare")

    # Trim only hidden back-of-head lightly (keep ALL front face & crown untouched!)
    head_tris = v3.count_tris(head_part)
    bare_tris = v3.count_tris(bare_part)
    bare_target = max(1450, min(3200, int(target_head_tris * 0.42)))
    if bare_tris > bare_target:
        # Uniform decimation across hands/forearms/knees/feet preserves EVERY finger & knee roundness!
        _v3_decimate_to_tris(bare_part, bare_target)

    # Gently optimize ONLY covered upper rear scalp if head alone exceeds head_target.
    # CRITICAL: Keep 100% of neck cylinder & back-of-head silhouette intact!
    # In Blender DECIMATE, dec.ratio is applied to the ENTIRE mesh face count, NOT just the vertex group.
    # Passing a hard ratio like 0.72 with weight=0 on front verts collapses the entire back of the skull
    # and neck down to 0-1 vertices with giant stretched skin triangles poking through collars/shirts (#162)!
    head_target = max(4600, int(target_head_tris - v3.count_tris(bare_part)))
    if head_tris > head_target:
        vg_back = head_part.vertex_groups.new(name="_V3_RearSkull")
        back_vs = [
            v.index for v in head_part.data.vertices
            if v.co.y > eye_y + 0.072 and (eye_z - 0.015) <= v.co.z <= (eye_z + 0.075)
        ]
        back_set = set(back_vs)
        front_vs = [v.index for v in head_part.data.vertices if v.index not in back_set]
        back_tris = sum(
            max(0, len(p.vertices) - 2)
            for p in head_part.data.polygons
            if all(vi in back_set for vi in p.vertices)
        )
        if back_vs and front_vs and back_tris >= 80:
            # Keep at least 68% of upper rear scalp tris and compute TRUE total-mesh ratio!
            min_back_keep = int(back_tris * 0.68)
            desired_back = max(min_back_keep, back_tris - (head_tris - head_target))
            total_target = head_tris - max(0, back_tris - desired_back)
            safe_ratio = max(0.86, min(0.99, float(total_target) / max(1.0, float(head_tris))))
            if safe_ratio < 0.985:
                vg_back.add(back_vs, 1.0, "REPLACE")
                vg_back.add(front_vs, 0.0, "REPLACE")
                dec = head_part.modifiers.new("V3_BackSkullDec", "DECIMATE")
                dec.decimate_type = "COLLAPSE"
                dec.ratio = safe_ratio
                dec.vertex_group = vg_back.name
                dec.vertex_group_factor = 1.0
                dec.use_collapse_triangulate = False
                bpy.ops.object.select_all(action="DESELECT")
                head_part.select_set(True)
                bpy.context.view_layer.objects.active = head_part
                bpy.ops.object.modifier_apply(modifier=dec.name)
                set_smooth(head_part, True)
        if "_V3_RearSkull" in head_part.vertex_groups:
            head_part.vertex_groups.remove(head_part.vertex_groups["_V3_RearSkull"])

    # Replace skin_obj mesh data in-place with cleanly joined head_part + bare_part!
    old_name = skin_obj.name
    old_data = skin_obj.data
    bpy.ops.object.select_all(action="DESELECT")
    head_part.select_set(True)
    bare_part.select_set(True)
    bpy.context.view_layer.objects.active = head_part
    bpy.ops.object.join()
    joined = bpy.context.view_layer.objects.active
    skin_obj.data = joined.data
    skin_obj.data.name = old_name + "_Mesh"
    v3.ensure_canonical_uvmap(skin_obj)
    set_smooth(skin_obj, True)
    bpy.data.objects.remove(joined, do_unlink=True)
    if old_data.users == 0:
        bpy.data.meshes.remove(old_data)

    final_tris = v3.count_tris(skin_obj)
    print(f"[CHAR V3 ZOMBIE] Skin optimized per-region (0% face loss, fingers kept!): {cur_tris} -> {final_tris} tris")
    return final_tris


_ZOMBIE_V3_FBX_MAP = {
    "zombie_walker_male_a":   "Char_Zombie_Walker_MaleA.fbx",
    "zombie_walker_female_a": "Char_Zombie_Walker_FemaleA.fbx",
    "zombie_walker_male_b":   "Char_Zombie_Walker_MaleB.fbx",
    "zombie_runner_male":     "Char_Zombie_Runner_Male.fbx",
    "zombie_runner_female":   "Char_Zombie_Runner_Female.fbx",
    "zombie_howler":          "Char_Zombie_Howler.fbx",
    "zombie_riot":            "Char_Zombie_Riot.fbx",
    "zombie_crawler":         "Char_Zombie_Crawler.fbx",
    "zombie_bruiser":         "Char_Zombie_Bruiser.fbx",
}

_ZOMBIE_V3_CLI_ALIAS = {
    "walker_male_a":   "zombie_walker_male_a",
    "walker_female_a": "zombie_walker_female_a",
    "walker_male_b":   "zombie_walker_male_b",
    "runner_male":     "zombie_runner_male",
    "runner_female":   "zombie_runner_female",
    "howler":          "zombie_howler",
    "riot":            "zombie_riot",
    "crawler":         "zombie_crawler",
    "bruiser":         "zombie_bruiser",
}


def build_zombie_v3_from_manifest(char_id, out_dir, tex_dir, preview_dir=None):
    """
    Declaratively builds & exports any of the 9 Paket-2 Zombies v3 strictly from
    character_pipeline_manifest.json + export-free char_v3_* modules via the
    Single-Owner _export_v2_character_fbx exporter.
    """
    import char_v3_core as v3
    import char_v3_baker as baker
    import char_v3_gearkit as gearkit

    cid = _ZOMBIE_V3_CLI_ALIAS.get(char_id.strip().lower(), char_id.strip().lower())
    if cid not in _ZOMBIE_V3_FBX_MAP:
        raise KeyError(f"Unknown zombie v3 id: {char_id}")
    fbx_name = _ZOMBIE_V3_FBX_MAP[cid]

    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)
    spec = v3.get_character_spec(cid)
    short = spec.get("shortName") or spec["textures"]["headPrefix"].replace("T_Char_V3_", "").replace("_Head", "")
    tex_cfg = spec["textures"]
    zstyle = dict(spec["zombieStyle"])
    pal = dict(zstyle["outfitPalette"])
    gops = dict(zstyle["garmentOps"])
    is_runner = cid in ("zombie_runner_male", "zombie_runner_female")
    if is_runner:
        # Issue #163: Runners wear a vivid signal-red T-shirt for instant combat readability!
        pal["top"] = [0.82, 0.055, 0.055]
    target_h = float(spec["targetHeight"])

    # 1. Create individualized MPFB2 human + rig (10-14 facial morph targets, 0 clones!)
    body_ref, rig = v3.create_mpfb_human_v3(
        spec["macro"],
        face_morphs=spec["faceMorphs"],
        target_height=target_h,
    )
    rig_stem = os.path.splitext(fbx_name)[0]
    rig.name = f"{rig_stem}_Rig"
    body_ref.name = "_RefBody_MPFB"
    set_smooth(body_ref, True)

    # 2. Load & fit ALL MPFB2 garments, hair, brows, teeth, tongue BEFORE stripping HelperGeometry!
    loaded_clothes = []
    for c_stem in spec["mpfbClothes"]:
        c_max = None
        if c_stem == "culturalibre_male_boots":
            c_max = 1100
        elif c_stem == "toigo_gloves_medium":
            c_max = 900
        elif c_stem == "shoes03":
            c_max = 950
        elif c_stem in ("shoes01", "shoes02", "shoes05"):
            c_max = 880
        elif c_stem == "toigo_ankle_boots_female":
            c_max = 920
        c_obj, c_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", c_stem, "Clothes", max_tris=c_max)
        loaded_clothes.append((c_stem, c_obj, c_dir))

    hair_obj, hair_dir = (None, None)
    if spec.get("mpfbHair"):
        h_max = 2200 if spec["mpfbHair"] == "elvs_unkempt_french_braid" else 1850
        hair_obj, hair_dir = v3.load_mpfb_mhclo_v3(body_ref, "hair", spec["mpfbHair"], "Hair", max_tris=h_max)

    brows_obj, brows_dir = (None, None)
    if spec.get("mpfbEyebrows"):
        brows_obj, brows_dir = v3.load_mpfb_mhclo_v3(body_ref, "eyebrows", spec["mpfbEyebrows"], "Eyebrows")

    teeth_obj = None
    if spec.get("mpfbTeeth"):
        teeth_obj, _ = v3.load_mpfb_mhclo_v3(body_ref, "teeth", spec["mpfbTeeth"], "Teeth", max_tris=460)
        # Inset teeth +0.006m into oral cavity & narrow X=0.90 (0 buck teeth poking out at JawOpen=0!)
        t_verts = [v.co for v in teeth_obj.data.vertices]
        if t_verts:
            tcx = sum(p.x for p in t_verts) / len(t_verts)
            for v in teeth_obj.data.vertices:
                v.co.x = tcx + (v.co.x - tcx) * 0.90
                v.co.y += 0.010
            teeth_obj.data.update()

    tongue_obj = None
    if spec.get("mpfbTongue"):
        tongue_obj, _ = v3.load_mpfb_mhclo_v3(body_ref, "tongue", spec["mpfbTongue"], "Tongue", max_tris=220)

    # 3. Extract masked head + intact exposed zombie skin regions (hands/forearms/upper-arms/knees/feet/midriff/ribs)
    torn_side = gops.get("tornSleeveSide")
    keep_forearms = bool(gops.get("keepForearms", False))
    keep_midriff = bool(gops.get("keepMidriff", False))
    # Short-sleeved zombies keep both upper arms; Bruiser (1 long + 1 torn sleeve) keeps torn side ONLY!
    bare_forearm_side = torn_side if (torn_side and cid == "zombie_bruiser") else None
    bare_upper_side = torn_side if torn_side else ("both" if keep_forearms else None)
    keep_any_bare = bool(
        gops.get("keepHands")
        or keep_forearms
        or gops.get("keepKnees")
        or gops.get("keepFeet")
        or bare_upper_side
        or gops.get("emaciatedRibs")
        or keep_midriff
    )
    # Keep chest skin above shirt collar line (z >= neck_z - 0.10) so zero breast/chest skin pokes through tight tops!
    neck_cut = rig.data.bones["mixamorig:Neck"].head_local.z - 0.10
    head_obj = v3.extract_masked_head_and_hands_v3(
        body_ref,
        rig,
        name="L0_HeadSkin",
        min_z_fallback=neck_cut,
        keep_hands=bool(gops.get("keepHands", True)),
        keep_forearms=keep_forearms,
        keep_knees=bool(gops.get("keepKnees", False)),
        keep_feet=bool(gops.get("keepFeet", False)),
        bare_forearm_side=bare_forearm_side,
        bare_foot_side=gops.get("bareFootSide"),
        bare_upper_arm_side=bare_upper_side,
        keep_emaciated_ribs=bool(gops.get("emaciatedRibs", False)),
        keep_midriff=keep_midriff,
    )
    v3.remove_helper_geometry_v3(body_ref)

    # Strictly clamp EVERY tooth vertex behind outer lip surface of head_obj (0 teeth peeking through closed mouth!)
    if teeth_obj is not None:
        clamped_t = 0
        for v in teeth_obj.data.vertices:
            hit_l, loc_l, _, _ = head_obj.ray_cast(Vector((v.co.x, -0.55, v.co.z)), Vector((0.0, 1.0, 0.0)))
            if hit_l and loc_l.y < v.co.y + 0.004:
                if v.co.y < loc_l.y + 0.0028:
                    v.co.y = loc_l.y + 0.0028
                    clamped_t += 1
        if clamped_t:
            teeth_obj.data.update()
            print(f"[CHAR V3 TEETH] Clamped {clamped_t} teeth verts behind outer lips on '{short}'")

    # Post-decimation scalp clearance on ALL hairy zombies (eliminates scalp poking through hair!)
    if hair_obj is not None:
        _push_object_outside_obj(hair_obj, head_obj, min_clear=0.0032)

    # 4. Split multi-part suits & apply organic garment damage BEFORE atlas baking!
    outfit_entries = []
    outfit_objs = []
    suit_ref_obj = None
    helmet_obj = None
    visor_obj = None
    seed_hash = sum(ord(ch) * (i + 3) for i, ch in enumerate(short))

    for c_stem, c_obj, c_dir in loaded_clothes:
        low = c_stem.lower()
        role = "default"
        col = pal["top"]

        if low == "male_casualsuit03":
            # WalkerM_A, Riot & Bruiser wear long-sleeved casualsuit03 top (full sleeves to wrists!)
            c_obj = v3.split_outfit_islands_v3(c_obj, keep_mode="top_only", rig=rig)
            role, col = "jacket", pal["top"]
            if torn_side and cid == "zombie_bruiser":
                # Bruiser: 1 real long left sleeve to wrist + 1 cleanly torn right upper-arm sleeve (no detached cuff!)
                v3.tear_sleeve_with_cuff_v3(c_obj, rig, side=torn_side, body_ref=body_ref)
                # Pull shirt hem -6cm lower over pants waistband so Charge forward bend never opens a gap!
                hips_z_b = rig.data.bones["mixamorig:Hips"].head_local.z
                sp1_z_b = rig.data.bones["mixamorig:Spine1"].head_local.z
                hem_hi = max(hips_z_b + 0.22, sp1_z_b + 0.04)
                for bv in c_obj.data.vertices:
                    if abs(bv.co.x) < 0.24 and bv.co.z < hem_hi:
                        t_hem = max(0.0, min(1.0, (hem_hi - bv.co.z) / 0.16))
                        bv.co.z -= 0.060 * t_hem
                c_obj.data.update()
            if gops.get("frayHems"):
                hem_z_top = (1.12 if cid == "zombie_bruiser" else 1.18) * (target_h / 1.80)
                v3.fray_garment_hem_v3(c_obj, z_max=hem_z_top, amplitude=0.013, seed=seed_hash)
            _v3_decimate_to_tris(c_obj, 2100)
            if cid == "zombie_bruiser":
                # Guarantee Bruiser's lower shirt torso sits +8mm outside body_ref (0 bare belly poke-through!)
                # and 100% of single-sided shirt faces point outward for Unity URP _Cull=2!
                _hips_zb = rig.data.bones["mixamorig:Hips"].head_local.z
                _sh_zb = 0.5 * (rig.data.bones["mixamorig:LeftShoulder"].head_local.z + rig.data.bones["mixamorig:RightShoulder"].head_local.z)
                _sp2_yb = rig.data.bones["mixamorig:Spine2"].head_local.y
                _moved_sh = 0
                for _sv in c_obj.data.vertices:
                    if abs(_sv.co.x) > 0.25 or _sv.co.z > _sh_zb or _sv.co.z < _hips_zb - 0.10:
                        continue
                    if _sv.co.y < _sp2_yb:
                        _hit, _loc, _, _ = body_ref.ray_cast(Vector((_sv.co.x, -0.65, _sv.co.z)), Vector((0.0, 1.0, 0.0)))
                        if _hit and _loc.y < _sp2_yb and _sv.co.y > _loc.y - 0.008:
                            _sv.co.y = _loc.y - 0.008
                            _moved_sh += 1
                    else:
                        _hit, _loc, _, _ = body_ref.ray_cast(Vector((_sv.co.x, 0.65, _sv.co.z)), Vector((0.0, -1.0, 0.0)))
                        if _hit and _loc.y > _sp2_yb and _sv.co.y < _loc.y + 0.008:
                            _sv.co.y = _loc.y + 0.008
                            _moved_sh += 1
                if _moved_sh:
                    c_obj.data.update()
                    print(f"[CHAR V3 BRUISER] Pushed {_moved_sh} shirt torso verts >=8mm outside body_ref")
                _p_lsh = Vector(rig.data.bones["mixamorig:LeftArm"].head_local)
                _p_lwr = Vector(rig.data.bones["mixamorig:LeftHand"].head_local)
                _ensure_outward_normals_v3(
                    c_obj,
                    lambda p, sy=_sp2_yb, a=_p_lsh, b=_p_lwr: _closest_pt_on_segment(p, a, b) if p.x > 0.24 else Vector((0.0, sy, p.z)),
                )
            suit_ref_obj = c_obj
        elif low == "male_casualsuit06":
            # RunnerM wears separate elvs_crude_t-shirt_male -> keep pants ONLY!
            c_obj = v3.split_outfit_islands_v3(c_obj, keep_mode="pants_only", rig=rig)
            role, col = "pants", pal["pants"]
            if gops.get("frayHems"):
                v3.fray_garment_hem_v3(c_obj, z_max=0.22 * (target_h / 1.80), amplitude=0.014, seed=seed_hash + 5)
        elif low == "female_casualsuit01":
            if gops.get("keepPantsOnly"):
                # Howler & Crawler keep pants ONLY!
                c_obj = v3.split_outfit_islands_v3(c_obj, keep_mode="pants_only", rig=rig)
                role, col = "pants", pal["pants"]
                if gops.get("rippedKnees"):
                    v3.cut_and_roll_torn_knees_v3(c_obj, rig, side="both")
                if gops.get("frayHems"):
                    v3.fray_garment_hem_v3(c_obj, z_max=0.22 * (target_h / 1.80), amplitude=0.014, seed=seed_hash + 9)
            elif cid == "zombie_runner_female":
                # RunnerF: closed athletic top ONLY over female_sportsuit01 joggers (NO crop-top midriff!)
                c_obj = v3.split_outfit_islands_v3(c_obj, keep_mode="top_only", rig=rig)
                role, col = "jacket", pal["top"]
                if gops.get("frayHems"):
                    v3.fray_garment_hem_v3(c_obj, z_max=1.10 * (target_h / 1.80), amplitude=0.012, seed=seed_hash + 1)
            else:
                # WalkerF_A: split into separate jacket (Zone R) & pants (Zone G) for crisp MPB variation!
                top_copy = c_obj.data.copy()
                top_obj = bpy.data.objects.new(f"{c_obj.name}_TopSrc", top_copy)
                bpy.context.collection.objects.link(top_obj)
                for vg in c_obj.vertex_groups:
                    if vg.name not in top_obj.vertex_groups:
                        top_obj.vertex_groups.new(name=vg.name)
                top_obj["v3_asset_dir"] = c_dir
                top_part = v3.split_outfit_islands_v3(top_obj, keep_mode="top_only", rig=rig)
                pants_part = v3.split_outfit_islands_v3(c_obj, keep_mode="pants_only", rig=rig)
                if gops.get("frayHems"):
                    v3.fray_garment_hem_v3(top_part, z_max=1.18 * (target_h / 1.80), amplitude=0.013, seed=seed_hash + 1)
                    v3.fray_garment_hem_v3(pants_part, z_max=0.22 * (target_h / 1.80), amplitude=0.011, seed=seed_hash + 2)
                for part_o, p_role, p_col in ((top_part, "jacket", pal["top"]), (pants_part, "pants", pal["pants"])):
                    gearkit.bind_multi_bone_weights(part_o, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
                    outfit_entries.append({"obj": part_o, "role": p_role, "asset_dir": c_dir, "base_rgb": tuple(p_col)})
                    outfit_objs.append(part_o)
                continue
        elif low == "female_sportsuit01":
            if cid == "zombie_runner_female":
                # RunnerF keeps sportsuit01 joggers/pants ONLY (closed top comes from female_casualsuit01!)
                c_obj = v3.split_outfit_islands_v3(c_obj, keep_mode="pants_only", rig=rig)
                role, col = "pants", pal["pants"]
                if gops.get("frayHems"):
                    v3.fray_garment_hem_v3(c_obj, z_max=0.22 * (target_h / 1.80), amplitude=0.011, seed=seed_hash + 4)
            else:
                top_copy = c_obj.data.copy()
                top_obj = bpy.data.objects.new(f"{c_obj.name}_TopSrc", top_copy)
                bpy.context.collection.objects.link(top_obj)
                for vg in c_obj.vertex_groups:
                    if vg.name not in top_obj.vertex_groups:
                        top_obj.vertex_groups.new(name=vg.name)
                top_obj["v3_asset_dir"] = c_dir
                top_part = v3.split_outfit_islands_v3(top_obj, keep_mode="top_only", rig=rig)
                pants_part = v3.split_outfit_islands_v3(c_obj, keep_mode="pants_only", rig=rig)
                if gops.get("frayHems"):
                    v3.fray_garment_hem_v3(top_part, z_max=1.28 * (target_h / 1.80), amplitude=0.015, seed=seed_hash + 3)
                    v3.fray_garment_hem_v3(pants_part, z_max=0.22 * (target_h / 1.80), amplitude=0.012, seed=seed_hash + 4)
                for part_o, p_role, p_col in ((top_part, "jacket", pal["top"]), (pants_part, "pants", pal["pants"])):
                    gearkit.bind_multi_bone_weights(part_o, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
                    outfit_entries.append({"obj": part_o, "role": p_role, "asset_dir": c_dir, "base_rgb": tuple(p_col)})
                    outfit_objs.append(part_o)
                continue
        elif low == "female_casualsuit02":
            # Crawler: keep hoodie/top island ONLY (drops skirt!)
            c_obj = v3.split_outfit_islands_v3(c_obj, keep_mode="top_only", rig=rig)
            role, col = "jacket", pal["top"]
            if gops.get("frayHems"):
                v3.fray_garment_hem_v3(c_obj, z_max=1.18 * (target_h / 1.80), amplitude=0.015, seed=seed_hash + 7)
        elif low == "male_worksuit01":
            # Riot & Bruiser: keep heavy worksuit trousers below waist (paired with long-sleeved casualsuit03 top!)
            h_sc_w = target_h / 1.80
            hips_z_w = rig.data.bones["mixamorig:Hips"].head_local.z if "mixamorig:Hips" in rig.data.bones else 0.94 * h_sc_w
            bm_w = bmesh.new()
            bm_w.from_mesh(c_obj.data)
            cut_z_w = hips_z_w + 0.08 * h_sc_w
            del_wf = [f for f in bm_w.faces if f.calc_center_median().z > cut_z_w]
            if del_wf:
                bmesh.ops.delete(bm_w, geom=del_wf, context="FACES")
                orph_w = [v for v in bm_w.verts if len(v.link_faces) == 0]
                if orph_w:
                    bmesh.ops.delete(bm_w, geom=orph_w, context="VERTS")
            bm_w.to_mesh(c_obj.data)
            bm_w.free()
            c_obj.data.update()
            _v3_decimate_to_tris(c_obj, 1850)
            role, col = "pants", pal["pants"]
        elif "t-shirt" in low or "sweater" in low:
            role, col = "jacket", pal["top"]
            if gops.get("frayHems"):
                amp_t = 0.010 if "sweater" in low else 0.014
                v3.fray_garment_hem_v3(c_obj, z_max=1.12 * (target_h / 1.80), amplitude=amp_t, seed=seed_hash + 13)
            _v3_decimate_to_tris(c_obj, 2100)
        elif "pants" in low:
            role, col = "pants", pal["pants"]
            if gops.get("frayHems"):
                v3.fray_garment_hem_v3(c_obj, z_max=0.22 * (target_h / 1.80), amplitude=0.012, seed=seed_hash + 15)
        elif "shoe" in low or "boot" in low:
            role, col = "boots", pal["shoes"]
            if low == "culturalibre_male_boots":
                # Trim bulky upper calf cuff on tactical combat boots so pants drape sleekly over ankles!
                bm_b = bmesh.new()
                bm_b.from_mesh(c_obj.data)
                b_cut_z = 0.215 * (target_h / 1.80)
                del_bf = [f for f in bm_b.faces if f.calc_center_median().z > b_cut_z]
                if del_bf:
                    bmesh.ops.delete(bm_b, geom=del_bf, context="FACES")
                    orph_b = [v for v in bm_b.verts if len(v.link_faces) == 0]
                    if orph_b:
                        bmesh.ops.delete(bm_b, geom=orph_b, context="VERTS")
                bm_b.to_mesh(c_obj.data)
                bm_b.free()
                c_obj.data.update()
            if gops.get("missingShoeSide"):
                v3.remove_one_shoe_v3(c_obj, rig, drop_side=gops["missingShoeSide"])
        elif "glove" in low:
            role, col = "gloves", pal.get("gloves", (0.11, 0.11, 0.12))
            _v3_trim_glove_cuffs(c_obj, rig, forearm_offset=0.048)

        gearkit.bind_multi_bone_weights(c_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
        outfit_entries.append({"obj": c_obj, "role": role, "asset_dir": c_dir, "base_rgb": tuple(col)})
        outfit_objs.append(c_obj)

    # Layering clearances: shirt necklines off skin, sweater/top hems outside pants, pant cuffs over boot shafts!
    _z_jackets = [e["obj"] for e in outfit_entries if e["role"] == "jacket"]
    _z_pants = [e["obj"] for e in outfit_entries if e["role"] == "pants"]
    _z_boots = [e["obj"] for e in outfit_entries if e["role"] == "boots"]
    sh_z_z = 0.5 * (rig.data.bones["mixamorig:LeftShoulder"].head_local.z + rig.data.bones["mixamorig:RightShoulder"].head_local.z)
    hips_z_z = rig.data.bones["mixamorig:Hips"].head_local.z
    if cid in ("zombie_walker_female_a", "zombie_crawler", "zombie_runner_female") and _z_jackets:
        # Smoothly blend upper-chest collarbone clearance (zero razor-sharp horizontal Z cliff across bust!)
        _j_fem = _z_jackets[0]
        _z_lo_f = sh_z_z - 0.15
        _z_hi_f = sh_z_z - 0.05
        _moved_f = 0
        for _fv in _j_fem.data.vertices:
            if _fv.co.y > 0.03 or _fv.co.z < _z_lo_f:
                continue
            _tf = max(0.0, min(1.0, (_fv.co.z - _z_lo_f) / max(1e-4, _z_hi_f - _z_lo_f)))
            _wf = _tf * _tf * (3.0 - 2.0 * _tf)
            _hit, _loc, _nrm, _ = head_obj.closest_point_on_mesh(_fv.co)
            if _hit and (_fv.co - _loc).dot(_nrm) < 0.0040:
                _target_co = _loc + _nrm * 0.0040
                _fv.co = _fv.co.lerp(_target_co, _wf)
                _moved_f += 1
        if _moved_f:
            _j_fem.data.update()
            print(f"[CHAR V3 CLEAR] Smoothly cleared {_moved_f} collarbone verts on '{_j_fem.name}' (z=[{_z_lo_f:.3f},{_z_hi_f:.3f}])")
        if cid in ("zombie_walker_female_a", "zombie_runner_female"):
            # Clear tight female_casualsuit01 upper back, shoulder blades & sleeves cleanly outside closed body_ref
            # (zero skin poke-through on RunnerF / WalkerF_A backs & sleeves!).
            _back_moved = 0
            for _fv in _j_fem.data.vertices:
                if _fv.co.z < hips_z_z + 0.10:
                    continue
                if _fv.co.z >= sh_z_z - 0.22 or _fv.co.y > 0.025 or abs(_fv.co.x) > 0.145:
                    _hit, _loc, _nrm, _ = body_ref.closest_point_on_mesh(_fv.co)
                    if _hit and (_fv.co - _loc).dot(_nrm) < 0.0065:
                        _fv.co = _loc + _nrm * 0.0065
                        _back_moved += 1
            if _back_moved:
                _j_fem.data.update()
                print(f"[CHAR V3 CLEAR] Pushed {_back_moved} upper-back/shoulder/sleeve verts clear of body_ref on '{_j_fem.name}'")
            # Protect female_casualsuit01 upper-chest, upper-back & shoulder panels from collapsing
            _pa_f = _j_fem.data.attributes.get("v3_lod_protect") or _j_fem.data.attributes.new("v3_lod_protect", "INT", "POINT")
            _pvals_f = [
                1 if ((sh_z_z - 0.18) <= _fv.co.z <= (sh_z_z + 0.06) and abs(_fv.co.x) < 0.22) else 0
                for _fv in _j_fem.data.vertices
            ]
            _pa_f.data.foreach_set("value", _pvals_f)
    if _z_jackets and _z_pants and cid in ("zombie_walker_male_b", "zombie_runner_female", "zombie_riot", "zombie_bruiser"):
        _push_object_outside_obj(_z_jackets[0], _z_pants[0], min_clear=0.0038, z_max=hips_z_z + 0.16)
    if _z_pants and _z_boots and cid in ("zombie_bruiser", "zombie_riot"):
        _push_object_outside_obj(_z_pants[0], _z_boots[0], min_clear=0.0045, z_max=0.30 * (target_h / 1.80))

    # 5. Fit curated Paket-2 GearKit items for Riot & Bruiser (ZERO primitive boxes!)
    gear_slots = list(spec.get("gearKitSlots") or [])
    for gslot in gear_slots:
        if gslot == "ZSE_Gear_RiotHelmet":
            fit_res = gearkit.fit_riot_helmet_to_character(head_obj, rig)
            if isinstance(fit_res, (tuple, list)) and len(fit_res) >= 2:
                helmet_obj, visor_obj = fit_res[0], fit_res[1]
            else:
                helmet_obj, visor_obj = fit_res, None
            if helmet_obj is not None:
                outfit_entries.append({"obj": helmet_obj, "role": "helmet", "base_rgb": (0.12, 0.15, 0.20)})
                outfit_objs.append(helmet_obj)
        elif gslot == "ZSE_Gear_RiotVest":
            vest_obj = gearkit.fit_riot_vest_to_character(suit_ref_obj or outfit_objs[0], body_ref, rig)
            if vest_obj is not None:
                _seat_carrier_flush_on_shoulders_v3(vest_obj, suit_ref_obj or outfit_objs[0], rig, body_ref=body_ref)
                gearkit.bind_multi_bone_weights(vest_obj, suit_ref_obj or outfit_objs[0], rig, smooth_iters=3, smooth_factor=0.50)
                outfit_entries.append({"obj": vest_obj, "role": "vest", "base_rgb": (0.13, 0.16, 0.22)})
                outfit_objs.append(vest_obj)
        elif gslot == "ZSE_Gear_WorkHarness":
            harness_obj = gearkit.fit_work_harness_to_character(suit_ref_obj or outfit_objs[0], body_ref, rig)
            if harness_obj is not None:
                # Guarantee WorkHarness sits visibly OUTSIDE loose male_casualsuit03 chest/belly & back!
                # Exclude body_ref (which has head/ears!) from downward shoulder raycast so straps NEVER shoot up next to ears!
                _h_refs = [o for o in ([suit_ref_obj] + _z_pants + [body_ref]) if o is not None]
                _h_refs_sh = [o for o in ([suit_ref_obj] + _z_pants) if o is not None]
                _sh_z_h = 0.5 * (rig.data.bones["mixamorig:LeftShoulder"].head_local.z + rig.data.bones["mixamorig:RightShoulder"].head_local.z)
                _neck_z_h = rig.data.bones["mixamorig:Neck"].head_local.z
                _torso_cy_h = rig.data.bones["mixamorig:Spine2"].head_local.y
                for hv in harness_obj.data.vertices:
                    if hv.co.z >= _sh_z_h - 0.02 and abs(hv.co.y - _torso_cy_h) < 0.14:
                        best_z = min(hv.co.z, _neck_z_h - 0.008)
                        for ro in _h_refs_sh:
                            hit, loc, _, _ = ro.ray_cast(Vector((hv.co.x, hv.co.y, _neck_z_h + 0.08)), Vector((0.0, 0.0, -1.0)))
                            if hit and (_sh_z_h - 0.08) <= loc.z <= (_neck_z_h - 0.018):
                                best_z = max(best_z, loc.z + 0.010)
                        hv.co.z = min(best_z, _neck_z_h - 0.005)
                    elif hv.co.y < _torso_cy_h:
                        best_y = hv.co.y
                        for ro in _h_refs:
                            hit, loc, _, _ = ro.ray_cast(Vector((hv.co.x, -0.65, hv.co.z)), Vector((0.0, 1.0, 0.0)))
                            if hit and loc.y < _torso_cy_h:
                                best_y = min(best_y, loc.y - 0.010)
                        hv.co.y = best_y
                    else:
                        best_y = hv.co.y
                        for ro in _h_refs:
                            hit, loc, _, _ = ro.ray_cast(Vector((hv.co.x, 0.65, hv.co.z)), Vector((0.0, -1.0, 0.0)))
                            if hit and loc.y > _torso_cy_h:
                                best_y = max(best_y, loc.y + 0.010)
                        hv.co.y = best_y
                harness_obj.data.update()
                # Note: Do NOT call _push_object_outside_obj (closest_point_on_mesh) on single-sided
                # male_casualsuit03 — inward/open-collar normals pull WorkHarness straps inside the shirt!
                gearkit.bind_multi_bone_weights(harness_obj, suit_ref_obj or outfit_objs[0], rig, smooth_iters=3, smooth_factor=0.50)
                # Strip ALL non-Spine groups so arms/hips NEVER pull or clip WorkHarness straps!
                _spine_allowed = {"mixamorig:Spine", "mixamorig:Spine1", "mixamorig:Spine2"}
                for _bn_sp in _spine_allowed:
                    if _bn_sp not in harness_obj.vertex_groups:
                        harness_obj.vertex_groups.new(name=_bn_sp)
                for _vg in list(harness_obj.vertex_groups):
                    if _vg.name not in _spine_allowed:
                        harness_obj.vertex_groups.remove(_vg)
                _sp1_z_h = rig.data.bones["mixamorig:Spine1"].head_local.z
                _vg_sp1 = harness_obj.vertex_groups["mixamorig:Spine1"]
                _vg_sp2 = harness_obj.vertex_groups["mixamorig:Spine2"]
                for _hv in harness_obj.data.vertices:
                    _ws = [(_g.group, _g.weight) for _g in _hv.groups if _g.weight > 1e-4]
                    _wsum = sum(w for _, w in _ws)
                    if _wsum <= 1e-4:
                        (_vg_sp2 if _hv.co.z >= _sp1_z_h else _vg_sp1).add([_hv.index], 1.0, "REPLACE")
                    elif abs(_wsum - 1.0) > 1e-3:
                        for _gi, _gw in _ws:
                            harness_obj.vertex_groups[_gi].add([_hv.index], _gw / _wsum, "REPLACE")
                outfit_entries.append({"obj": harness_obj, "role": "harness", "base_rgb": (0.46, 0.33, 0.11)})
                outfit_objs.append(harness_obj)
        elif gslot == "ZSE_Gear_ToolBelt":
            belt_obj = gearkit.fit_tool_belt_to_character(suit_ref_obj or outfit_objs[0], body_ref, rig)
            if belt_obj is not None:
                # Guarantee ToolBelt wraps cleanly OUTSIDE loose shirt hem & pants waist (keep hanging tools outside hip!)
                _b_refs = [o for o in ([suit_ref_obj] + _z_pants + [body_ref]) if o is not None]
                _hips_b = rig.data.bones["mixamorig:Hips"].head_local
                _b_zs = [v.co.z for v in belt_obj.data.vertices]
                _belt_band_lo = _hips_b.z - 0.04
                _belt_band_hi = _hips_b.z + 0.14
                # Measure max waist expansion ratio so tools/pouches shift rigidly with the belt strap!
                _sx_req, _sy_req = 1.0, 1.0
                for k in range(16):
                    ang = 2.0 * math.pi * k / 16.0
                    d_xy = Vector((math.cos(ang), math.sin(ang), 0.0))
                    r_env = 0.0
                    for z_probe in (_hips_b.z + 0.02, _hips_b.z + 0.08):
                        orig_b = Vector((_hips_b.x, _hips_b.y, z_probe)) + d_xy * 0.55
                        for ro in _b_refs:
                            hit, loc, _, _ = ro.ray_cast(orig_b, -d_xy)
                            if hit:
                                r_hit = (Vector((loc.x, loc.y, 0.0)) - Vector((_hips_b.x, _hips_b.y, 0.0))).dot(d_xy)
                                if 0.08 < r_hit < 0.34:
                                    r_env = max(r_env, r_hit)
                    r_belt = 0.0
                    for bv in belt_obj.data.vertices:
                        if _belt_band_lo <= bv.co.z <= _belt_band_hi:
                            rel = Vector((bv.co.x - _hips_b.x, bv.co.y - _hips_b.y, 0.0))
                            if rel.length > 0.08 and rel.normalized().dot(d_xy) > 0.90:
                                r_belt = max(r_belt, rel.dot(d_xy))
                    if r_env > 0.08 and r_belt > 0.08 and r_env + 0.014 > r_belt:
                        ratio = (r_env + 0.014) / r_belt
                        if abs(d_xy.x) > 0.5:
                            _sx_req = max(_sx_req, min(1.38, ratio))
                        if abs(d_xy.y) > 0.5:
                            _sy_req = max(_sy_req, min(1.38, ratio))
                if _sx_req > 1.01 or _sy_req > 1.01:
                    for bv in belt_obj.data.vertices:
                        bv.co.x = _hips_b.x + (bv.co.x - _hips_b.x) * _sx_req
                        bv.co.y = _hips_b.y + (bv.co.y - _hips_b.y) * _sy_req
                    belt_obj.data.update()
                    print(f"[CHAR V3 BELT] Expanded ToolBelt flush outside shirt/pants: sx={_sx_req:.3f} sy={_sy_req:.3f}")
                # Lock ToolBelt (belt + pouches + hammer) 100% rigidly to mixamorig:Hips (0 arm/hand/leg warping!)
                for _mod in list(belt_obj.modifiers):
                    if _mod.type == "ARMATURE":
                        belt_obj.modifiers.remove(_mod)
                bind_rigid_to_bones(belt_obj, rig, [("mixamorig:Hips", 1.0)])
                outfit_entries.append({"obj": belt_obj, "role": "toolbelt", "base_rgb": (0.24, 0.15, 0.09)})
                outfit_objs.append(belt_obj)

    # Optimize head/skin geometry cleanly WITHOUT touching front face or crown!
    # Reserve budget dynamically so LOD0 stays strictly inside manifest lodBudgets!
    outfit_tris = sum(v3.count_tris(o) for o in outfit_objs)
    extra_tris = (v3.count_tris(hair_obj) if hair_obj else 0) + (v3.count_tris(brows_obj) if brows_obj else 0) + (v3.count_tris(teeth_obj) if teeth_obj else 0) + (v3.count_tris(tongue_obj) if tongue_obj else 0) + (v3.count_tris(visor_obj) if visor_obj else 0) + 384  # eyeballs
    lod0_lo, lod0_hi = spec["lodBudgets"]["LOD0"]
    # Target mid-high LOD0 budget comfortably inside [lod0_lo, lod0_hi]
    head_budget = max(3800, min(6800, int((lod0_lo + lod0_hi) * 0.50) - outfit_tris - extra_tris))
    if keep_any_bare:
        _v3_optimize_zombie_skin_tris(head_obj, rig, target_head_tris=max(4600, head_budget), keep_bare_body=True)
    else:
        _v3_optimize_zombie_skin_tris(head_obj, rig, target_head_tris=head_budget, keep_bare_body=False)

    # Final safety guard: if total LOD0 exceeds lod0_hi, gently trim largest non-protected outfit piece
    total_est = v3.count_tris(head_obj) + outfit_tris + extra_tris
    if total_est > lod0_hi - 150:
        excess = total_est - (lod0_hi - 450)
        _protected_z_roles = {"toolbelt", "harness"}
        outfit_by_size = sorted(
            [e for e in outfit_entries if e["role"] not in _protected_z_roles],
            key=lambda e: -v3.count_tris(e["obj"]),
        )
        for _ent in outfit_by_size:
            if excess <= 0:
                break
            big_o = _ent["obj"]
            cur_b = v3.count_tris(big_o)
            if cur_b > 950:
                trim_to = max(750, cur_b - excess)
                after = _v3_decimate_to_tris(big_o, trim_to)
                excess -= (cur_b - after)
                gearkit.bind_multi_bone_weights(big_o, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    # Post-optimization clearance: keep scalp skin cleanly inside hair (0% bald holes!)
    # Note: Never call closest_point_on_mesh from a full shirt onto open-bottom head_obj — that pulls
    # lower shirt vertices upward onto the open collar rim and folds/tears the shirt!
    if hair_obj is not None:
        _push_object_outside_obj(hair_obj, head_obj, min_clear=0.0038)

    # 6. Bake Set A (Head + bare skin w/ TRUE normal-map wounds) + Set B (Outfit/Gear Atlas) + Hair Atlas
    baker.ensure_shared_character_detail_normals(tex_dir, size=256)
    head_maps = baker.bake_character_head_skin_set_v3(
        head_obj,
        rig,
        tex_dir,
        skin_asset_stem=spec["mpfbSkin"],
        prefix=tex_cfg["headPrefix"],
        albedo_size=int(tex_cfg["headAlbedoSize"]),
        map_size=int(tex_cfg["headMapSize"]),
        beard_stubble_strength=float(zstyle.get("stubbleStrength", 0.0)),
        weathering_strength=0.65,
        zombie_preset=zstyle,
        ao_samples=14,
        normal_samples=8,
    )

    outfit_maps = baker.bake_character_outfit_atlas_v3(
        outfit_entries,
        tex_dir,
        prefix=tex_cfg["outfitPrefix"],
        albedo_size=int(tex_cfg["outfitAlbedoSize"]),
        map_size=int(tex_cfg["outfitMapSize"]),
        zone_mask_size=int(tex_cfg["zoneMaskSize"]),
        ao_samples=12,
        normal_samples=6,
        zombie_weathering={
            "bloodSplatter": float(gops.get("bloodSplatter", 0.65)),
            "grimeStrength": float(gops.get("grimeStrength", 0.72)),
            "oilStains": float(gops.get("oilStains", 0.0)),
            "seed": seed_hash,
            "preserveZoneRVivid": is_runner,
        },
    )

    hair_dict = {}
    if hair_obj is not None:
        hair_dict["hair"] = {"obj": hair_obj, "asset_dir": hair_dir, "tint": tuple(zstyle.get("hairTint", (0.16, 0.13, 0.10)))}
    if brows_obj is not None:
        hair_dict["eyebrows"] = {"obj": brows_obj, "asset_dir": brows_dir, "tint": tuple(zstyle.get("browTint", (0.13, 0.11, 0.09)))}
    hair_maps = baker.bake_character_hair_atlas_v3(
        hair_dict,
        tex_dir,
        prefix=tex_cfg["hairPrefix"],
        size=int(tex_cfg["hairAtlasSize"]),
    )

    # Preserve existing shared T_Char_Eye_Zombie_Albedo.png untouched!
    zombie_eye_path = os.path.join(tex_dir, "T_Char_Eye_Zombie_Albedo.png")
    if not os.path.isfile(zombie_eye_path):
        baker.generate_eye_texture_v3(
            zombie_eye_path, size=512, iris_rgb=(0.56, 0.58, 0.50), sclera_rgb=(0.74, 0.68, 0.62), zombie_mode=True
        )

    # 7. Exact canonical Unity material slots matching CharacterOverhaulBuilder.cs
    mat_head = _build_v3_preview_material(
        f"Mat_Char_V3_{short}_Head", head_maps["albedo"], head_maps["normal"], head_maps["maskMap"], is_skin=True
    )
    mat_outfit = _build_v3_preview_material(
        f"Mat_Char_V3_{short}_Outfit", outfit_maps["albedo"], outfit_maps["normal"], outfit_maps["maskMap"]
    )
    mat_hair = _build_v3_preview_material(
        f"Mat_Char_V3_{short}_Hair", hair_maps["albedo"], is_hair=True, alpha_cutoff=0.24
    )
    mat_eye = _build_v3_preview_material("Mat_Char_V3_Zombie_Eye", zombie_eye_path, is_eye=True)
    mat_teeth = _build_v3_solid_material("Mat_Char_V3_Zombie_Teeth", (0.38, 0.31, 0.22), metallic=0.0, roughness=0.62)
    mat_tongue = _build_v3_solid_material("Mat_Char_V3_Zombie_Tongue", (0.18, 0.025, 0.025), metallic=0.0, roughness=0.24)
    mat_visor = _build_v3_solid_material(
        "Mat_Char_V3_RiotVisor", (0.26, 0.31, 0.36), metallic=0.12, roughness=0.14, alpha=0.30, is_transparent=True
    )

    assign_mat(head_obj, mat_head)
    eye_objs = v3.build_eyeballs_v3(rig, mat_eye=mat_eye, radius=0.0124, y_offset=-0.0028)
    if hair_obj is not None:
        assign_mat(hair_obj, mat_hair)
    if brows_obj is not None:
        assign_mat(brows_obj, mat_hair)
    if teeth_obj is not None:
        assign_mat(teeth_obj, mat_teeth)
    if tongue_obj is not None:
        assign_mat(tongue_obj, mat_tongue)
    for oo in outfit_objs:
        assign_mat(oo, mat_outfit)
    if visor_obj is not None:
        assign_mat(visor_obj, mat_visor)
        v3.ensure_canonical_uvmap(visor_obj)
        if not visor_obj.vertex_groups:
            bind_rigid_to_bones(visor_obj, rig, [("mixamorig:Head", 1.0)])
        elif visor_obj.parent != rig:
            visor_obj.parent = rig
            am = visor_obj.modifiers.get("Armature") or visor_obj.modifiers.new("Armature", "ARMATURE")
            am.object = rig
            am.use_vertex_groups = True

    # 8. Join L0 (Head + bare skin + Eyes + Teeth + Tongue + Brows + Hair) & add JawOpen + BrowAngry!
    l0_dict = {"head": head_obj, "eyes": eye_objs}
    if teeth_obj is not None:
        l0_dict["teeth"] = teeth_obj
    if tongue_obj is not None:
        l0_dict["tongue"] = tongue_obj
    if brows_obj is not None:
        l0_dict["brows"] = brows_obj
    if hair_obj is not None:
        l0_dict["hair"] = hair_obj

    l0_obj, part_ranges = v3.join_l0_parts_with_ranges(l0_dict, rig, name=f"L0_{short}_HeadBody_LOD0")
    v3.add_facial_blendshapes_v3(
        l0_obj,
        rig,
        body_ref=body_ref,
        part_ranges=part_ranges,
        jaw_open_scale=float(spec.get("jawOpenScale", 1.0)),
        include_blink=False,
        include_brow_angry=True,
        include_jaw_open=True,
        include_compressed_hair=False,
    )

    # Join Outfit + GearKit into clean L1_Outfit_LOD0
    for oo in outfit_objs:
        for m in list(oo.modifiers):
            if m.type == "ARMATURE":
                oo.modifiers.remove(m)
        oo.parent = None
        v3.ensure_canonical_uvmap(oo)
    l1_outfit = join_objects(outfit_objs, f"L1_{short}_OutfitGear_LOD0")
    clean_bone_only_vgroups(l1_outfit)
    l1_outfit.parent = rig
    l1_outfit.modifiers.new("Armature", "ARMATURE").object = rig

    lod0_meshes = [l0_obj, l1_outfit]
    if visor_obj is not None:
        visor_obj.name = f"L2_{short}_RiotVisor_LOD0"
        visor_obj.data.name = f"L2_{short}_RiotVisor_LOD0_Mesh"
        clean_bone_only_vgroups(visor_obj)
        lod0_meshes.append(visor_obj)

    # 9. Generate automatic 3-tier LOD1 (~5.5k, 4-bone) and LOD2 (~2.2k, 2-bone) (excluding teeth/tongue/lashes!)
    lod_res = v3.generate_character_lods_v3(
        rig,
        lod0_meshes,
        prefix=rig_stem,
        lod1_target=5500,
        lod2_target=2200,
        head_protect_z=rig.data.bones["mixamorig:Neck"].head_local.z - 0.04,
        exclude_lod_keywords=("eyelash", "lashes", "teeth", "tongue"),
    )
    lod1_obj = lod_res["lod1"]
    lod2_obj = lod_res["lod2"]
    lod_stats = lod_res["stats"]

    # Hand anchors matching standard Unity Combat/Hitbox rig
    rh = rig.data.bones["mixamorig:RightHand"]
    lh = rig.data.bones["mixamorig:LeftHand"]
    anchors = []
    for aname, bname, pos in (
        ("Anchor_Hand_R", "mixamorig:RightHand", Vector(rh.tail_local)),
        ("Anchor_Hand_L", "mixamorig:LeftHand", Vector(lh.tail_local)),
    ):
        emp = bpy.data.objects.new(aname, None)
        emp.empty_display_type = "ARROWS"
        emp.empty_display_size = 0.05
        bpy.context.collection.objects.link(emp)
        emp.parent = rig
        emp.parent_type = "BONE"
        emp.parent_bone = bname
        bone = rig.data.bones[bname]
        parent_world = rig.matrix_world @ bone.matrix_local @ Matrix.Translation((0.0, bone.length, 0.0))
        emp.matrix_basis = parent_world.inverted() @ Matrix.Translation(pos)
        anchors.append(emp)

    bpy.data.objects.remove(body_ref, do_unlink=True)

    # 10. Optional single-zombie LookDev check sheet
    if preview_dir:
        import char_v3_lookdev as lookdev
        lod1_obj.hide_render = True
        lod2_obj.hide_render = True
        lookdev.render_character_lookdev_sheet(
            preview_dir,
            prefix=short,
            char_height=target_h,
            head_z=float(rig.data.bones["mixamorig:LeftEye"].head_local.z),
            beanie_obj=None,
            l0_obj=l0_obj,
            lod0_objs=lod0_meshes,
            lod1_obj=lod1_obj,
            lod2_obj=lod2_obj,
            samples=24,
            save_individual=False,
        )

    # 11. Export strictly via Single-Owner _export_v2_character_fbx!
    export_meshes = lod0_meshes + [lod1_obj, lod2_obj]
    fbx_path = os.path.join(out_dir, fbx_name)
    _export_v2_character_fbx(fbx_path, rig, export_meshes, anchors)
    file_kb = os.path.getsize(fbx_path) / 1024.0
    print(
        f"[ZSE BLENDER FBX] Exported {fbx_path} ({file_kb:.1f} KB) | "
        f"LOD0={lod_stats['LOD0']} (budget {lod0_lo}-{lod0_hi}) | "
        f"LOD1={lod_stats['LOD1']} | LOD2={lod_stats['LOD2']} | "
        f"Materials={sorted({m.name for o in export_meshes for m in o.data.materials if m})}"
    )
    return lod_stats


_RAIDER_V3_FBX_MAP = {
    "raider_scout":    "Char_Raider_Scout.fbx",
    "raider_breacher": "Char_Raider_Breacher.fbx",
    "raider_marksman": "Char_Raider_Marksman.fbx",
    "raider_leader":   "Char_Raider_Leader.fbx",
}

_RAIDER_V3_CLI_ALIAS = {
    "scout":    "raider_scout",
    "breacher": "raider_breacher",
    "marksman": "raider_marksman",
    "leader":   "raider_leader",
}


def _blender_dir_to_unity_hero(v_b):
    return Vector((-v_b.x, v_b.z, -v_b.y)).normalized()


def _make_bone_parented_unity_anchor(rig, name, bone_name, world_pos, want_up_b, want_fwd_b):
    b_up = want_up_b.normalized()
    b_fwd = (want_fwd_b - b_up * want_fwd_b.dot(b_up)).normalized()
    u_up = _blender_dir_to_unity_hero(b_up)
    u_fwd = _blender_dir_to_unity_hero(b_fwd)
    u_right = u_up.cross(u_fwd).normalized()
    u_fwd = u_right.cross(u_up).normalized()
    rot4 = _unity_basis_to_blender_rot4(u_right, u_up, u_fwd)

    emp = bpy.data.objects.new(name, None)
    emp.empty_display_type = "ARROWS"
    emp.empty_display_size = 0.05
    bpy.context.collection.objects.link(emp)
    emp.parent = rig
    emp.parent_type = "BONE"
    emp.parent_bone = bone_name
    bone = rig.data.bones[bone_name]
    parent_world = (rig.matrix_world @ bone.matrix_local) @ Matrix.Translation((0.0, bone.length, 0.0))
    emp.matrix_basis = parent_world.inverted() @ (Matrix.Translation(world_pos) @ rot4)
    return emp


def _compute_hand_palm_hollow(rig):
    rh = rig.data.bones["mixamorig:RightHand"]
    idx1 = rig.data.bones["mixamorig:RightHandIndex1"]
    pnk1 = rig.data.bones["mixamorig:RightHandPinky1"]
    m3 = (rig.matrix_world @ rh.matrix_local).to_3x3()
    bx, by, bz = m3.col[0].normalized(), m3.col[1].normalized(), m3.col[2].normalized()
    knuckle_mid = Vector(idx1.head_local).lerp(Vector(pnk1.head_local), 0.45)
    return bx, by, bz, rig.matrix_world @ (knuckle_mid + bz * 0.022 - by * 0.010)


def _build_raider_anchors(rig, flashlight_bone, lens_front_pos, include_weapon_tip=False):
    """
    Creates Unity-axis-calibrated Raider anchors matching RaiderEnemyController.cs & AuditTests:
      - Anchor_Hand_R (on mixamorig:RightHand, exact weapon basis)
      - Anchor_Hand_L (on mixamorig:LeftHand)
      - MuzzleAnchor (child of Anchor_Hand_R, local (0, 0.04, 0.36))
      - WeaponTipAnchor (child of Anchor_Hand_R, local (0, 0.02, 0.48), Breacher only)
      - Anchor_Flashlight (on Spine2 or Head, strictly forward Blender -Y -> Unity +Z, up +Z -> +Y)
    """
    rh = rig.data.bones["mixamorig:RightHand"]
    anc_r = bpy.data.objects.new("Anchor_Hand_R", None)
    anc_r.empty_display_type = "ARROWS"
    anc_r.empty_display_size = 0.06
    bpy.context.collection.objects.link(anc_r)
    anc_r.parent = rig
    anc_r.parent_type = "BONE"
    anc_r.parent_bone = "mixamorig:RightHand"
    rh_parent_world = (rig.matrix_world @ rh.matrix_local) @ Matrix.Translation((0.0, rh.length, 0.0))
    anc_r.matrix_basis = rh_parent_world.inverted() @ (Matrix.Translation(Vector(rh.tail_local)) @ Matrix.Identity(4))

    lh = rig.data.bones["mixamorig:LeftHand"]
    anc_l = bpy.data.objects.new("Anchor_Hand_L", None)
    anc_l.empty_display_type = "ARROWS"
    anc_l.empty_display_size = 0.05
    bpy.context.collection.objects.link(anc_l)
    anc_l.parent = rig
    anc_l.parent_type = "BONE"
    anc_l.parent_bone = "mixamorig:LeftHand"
    lh_parent_world = (rig.matrix_world @ lh.matrix_local) @ Matrix.Translation((0.0, lh.length, 0.0))
    anc_l.matrix_basis = lh_parent_world.inverted() @ Matrix.Translation(Vector(lh.tail_local))

    bx, by, _bz, _palm_center = _compute_hand_palm_hollow(rig)
    want_fwd = (by * 0.96 - bx * 0.28).normalized()
    want_up = (bx * 0.96 + by * 0.28).normalized()

    muzzle = bpy.data.objects.new("MuzzleAnchor", None)
    muzzle.empty_display_type = "PLAIN_AXES"
    muzzle.empty_display_size = 0.04
    bpy.context.collection.objects.link(muzzle)
    muzzle.parent = anc_r
    muzzle.matrix_parent_inverse = Matrix.Identity(4)
    # Anchor_Hand_R has Matrix.Identity(4) in Blender world, so local offset = world offset along forearm/palm axis!
    muzzle.location = want_fwd * 0.36 + want_up * 0.04

    anchors = [anc_r, anc_l, muzzle]
    if include_weapon_tip:
        tip = bpy.data.objects.new("WeaponTipAnchor", None)
        tip.empty_display_type = "PLAIN_AXES"
        tip.empty_display_size = 0.04
        bpy.context.collection.objects.link(tip)
        tip.parent = anc_r
        tip.matrix_parent_inverse = Matrix.Identity(4)
        tip.location = want_fwd * 0.48 + want_up * 0.02
        anchors.append(tip)

    fl_pos = lens_front_pos if lens_front_pos is not None else (
        Vector(rig.data.bones[flashlight_bone].head_local) + Vector((0.10, -0.17, 0.08))
    )
    anc_fl = _make_bone_parented_unity_anchor(
        rig,
        "Anchor_Flashlight",
        flashlight_bone,
        fl_pos + Vector((0.0, -0.008, 0.0)),
        Vector((0.0, 0.0, 1.0)),
        Vector((0.0, -1.0, 0.0)),
    )
    anchors.append(anc_fl)

    bpy.context.view_layer.update()
    # Export uses axis_forward='-Z', axis_up='Y': anchor local +Z in Blender (-Y) maps to Unity +Z forward!
    fl_world_rot = anc_fl.matrix_world.to_3x3()
    fl_local_z_in_b = fl_world_rot.col[2].normalized()
    fl_unity_fwd = _blender_dir_to_unity_hero(fl_local_z_in_b)
    dot_fwd = fl_unity_fwd.dot(Vector((0.0, 0.0, 1.0)))
    print(
        f"[CHAR V3 ANCHOR] {rig.name}: Flash({flashlight_bone}) "
        f"pos=({anc_fl.matrix_world.translation.x:.3f}, {anc_fl.matrix_world.translation.y:.3f}, {anc_fl.matrix_world.translation.z:.3f}) "
        f"unity_fwd_dot={dot_fwd:.4f} | HandR={anc_r.name} | Muzzle={muzzle.name} | WeaponTip={include_weapon_tip}"
    )
    return anchors


def _ensure_outward_normals_v3(obj, ref_fn):
    """
    Fixes inverted single-sided or multi-island normals (critical for Unity URP _Cull=2!)
    by running recalc_face_normals per connected face island and orienting each island's
    area-weighted normal sum outward relative to ref_fn(poly_center).
    """
    if obj is None or obj.type != "MESH" or len(obj.data.polygons) == 0:
        return obj
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.faces.ensure_lookup_table()
    visited = set()
    flipped_islands = 0
    for f in bm.faces:
        if f.index in visited:
            continue
        stack = [f]
        comp = []
        visited.add(f.index)
        while stack:
            cur = stack.pop()
            comp.append(cur)
            for e in cur.edges:
                for lf in e.link_faces:
                    if lf.index not in visited:
                        visited.add(lf.index)
                        stack.append(lf)
        if not comp:
            continue
        bmesh.ops.recalc_face_normals(bm, faces=comp)
        score = 0.0
        for pf in comp:
            c = pf.calc_center_median()
            ref = ref_fn(c)
            dv = c - ref
            if dv.length > 1e-4:
                score += pf.calc_area() * pf.normal.dot(dv.normalized())
        if score < 0.0:
            bmesh.ops.reverse_faces(bm, faces=comp)
            flipped_islands += 1
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    set_smooth(obj, True)
    if flipped_islands:
        print(f"[CHAR V3 NORMALS] Flipped {flipped_islands} inward island(s) outward on '{obj.name}'")
    return obj


def _closest_pt_on_segment(p, a, b):
    ab = b - a
    d2 = ab.length_squared
    if d2 < 1e-8:
        return a
    t = max(0.0, min(1.0, (p - a).dot(ab) / d2))
    return a + ab * t


def _ensure_glove_outward_normals_v3(gloves_obj, rig):
    """Ensures left & right glove shells (and every finger island) point strictly outward for Unity _Cull=2."""
    segs = []
    for side in ("Left", "Right"):
        fa = Vector(rig.data.bones[f"mixamorig:{side}ForeArm"].head_local)
        hb = Vector(rig.data.bones[f"mixamorig:{side}Hand"].head_local)
        ht = Vector(rig.data.bones[f"mixamorig:{side}Hand"].tail_local)
        segs.append((fa, hb, ht))
        for fbone in ("Index", "Middle", "Ring", "Pinky", "Thumb"):
            b1 = rig.data.bones.get(f"mixamorig:{side}Hand{fbone}1")
            b3 = rig.data.bones.get(f"mixamorig:{side}Hand{fbone}3")
            if b1 is not None and b3 is not None:
                segs.append((Vector(b1.head_local), Vector(b3.head_local), Vector(b3.tail_local)))

    def _ref_glove(p):
        best_q = None
        best_d = 1e9
        for a, b, c in segs:
            for s0, s1 in ((a, b), (b, c)):
                q = _closest_pt_on_segment(p, s0, s1)
                d = (p - q).length_squared
                if d < best_d:
                    best_d = d
                    best_q = q
        return best_q if best_q is not None else Vector((0.0, 0.0, p.z))

    _ensure_outward_normals_v3(gloves_obj, _ref_glove)


def _trim_bare_forearm_inside_glove_cuff_v3(head_obj, rig, cuff_in_from_wrist=0.036):
    """
    Trims bare forearm/hand skin cleanly inside the glove cuff opening on short-sleeved Raiders
    so ZERO skin ever pokes into the palm or fights the glove cuff, while keeping zero wrist gap.
    """
    wrists = [
        (
            Vector(rig.data.bones[f"mixamorig:{s}Hand"].head_local),
            Vector(rig.data.bones[f"mixamorig:{s}ForeArm"].head_local),
        )
        for s in ("Left", "Right")
    ]
    bm = bmesh.new()
    bm.from_mesh(head_obj.data)
    del_f = []
    for f in bm.faces:
        c = f.calc_center_median()
        if abs(c.x) < 0.22:
            continue
        for wp, fp in wrists:
            up_arm = (fp - wp).normalized()
            dist_w = (c - wp).length
            proj = (c - wp).dot(up_arm)
            if dist_w < 0.145 and proj < cuff_in_from_wrist:
                del_f.append(f)
                break
    if del_f:
        bmesh.ops.delete(bm, geom=del_f, context="FACES")
        orph = [v for v in bm.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm, geom=orph, context="VERTS")
    bm.to_mesh(head_obj.data)
    bm.free()
    head_obj.data.update()
    print(f"[CHAR V3 WRIST] Trimmed {len(del_f)} bare palm/wrist faces inside glove cuff (<{cuff_in_from_wrist*1000:.0f}mm)")


def _cull_head_skin_inside_balaclava_v3(head_obj, rig, keep_back_neck=True, keep_front_neck_above=0.035):
    """
    Removes occluded scalp, ears, lower face, lips & chin skin faces strictly inside
    a worn Balaclava while preserving:
      - eye/eyelid/brow aperture ring for Blink + BrowAngry
      - FULL 360° neck cylinder below neck_z + keep_front_neck_above (ZERO white sky gap at collar!)
      - all bare arm/forearm skin (abs(x) > 0.175)
    """
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_r = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    eye_y = 0.5 * (eye_l.y + eye_r.y)
    eye_z = 0.5 * (eye_l.z + eye_r.z)
    neck_z = Vector(rig.data.bones["mixamorig:Neck"].head_local).z
    bm = bmesh.new()
    bm.from_mesh(head_obj.data)
    del_f = []
    for f in bm.faces:
        c = f.calc_center_median()
        if abs(c.x) > 0.175:
            continue
        # Keep full sealed 360-degree neck & collarbone cylinder cleanly down inside shirt/carrier collar!
        if c.z < neck_z + keep_front_neck_above:
            continue
        in_aperture = (
            abs(c.x) <= 0.068
            and (eye_z - 0.020) <= c.z <= (eye_z + 0.044)
            and c.y <= (eye_y + 0.032)
        )
        if in_aperture:
            continue
        if keep_back_neck and c.z < eye_z - 0.075 and c.y > eye_y + 0.035:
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
    print(f"[CHAR V3 BALACLAVA] Culled {len(del_f)} occluded head/chin/lip skin faces (neck sealed < {neck_z+0.035:.3f}m!)")


def _conform_armband_flush_v3(ab_obj, jacket_obj, body_ref, rig, side="Left", min_gap=0.0048, max_gap=0.0082):
    """Conforms ZSE_Gear_Armband softly around the sleeve/arm using a smooth uniform radial fit (zero stripes/Z-fighting!)."""
    if ab_obj is None:
        return
    p_sh = Vector(rig.data.bones[f"mixamorig:{side}Arm"].head_local)
    p_el = Vector(rig.data.bones[f"mixamorig:{side}ForeArm"].head_local)
    axis = p_el - p_sh
    arm_len_sq = max(1e-6, axis.length_squared)

    # First pass: measure the smooth outer envelope radius (85th percentile across sleeve + arm)
    # so the cloth band wraps cleanly over a sleeve-hem seam without dipping inside skin/cloth!
    radii = []
    for v in ab_obj.data.vertices:
        p = v.co
        t = max(0.0, min(1.0, (p - p_sh).dot(axis) / arm_len_sq))
        ax_pt = p_sh + axis * t
        rad_v = p - ax_pt
        cur_r = rad_v.length
        if cur_r < 0.020:
            continue
        out_dir = rad_v / cur_r
        r_surf = None
        for ref_o in (jacket_obj, body_ref):
            if ref_o is None:
                continue
            hit, loc, _, _ = ref_o.ray_cast(ax_pt + out_dir * 0.22, -out_dir)
            if hit:
                rh = (loc - ax_pt).dot(out_dir)
                if 0.028 < rh < 0.086:
                    if r_surf is None or rh > r_surf:
                        r_surf = rh
        if r_surf is not None:
            radii.append((v.index, ax_pt, out_dir, cur_r, r_surf))

    if not radii:
        return
    surf_vals = sorted(r[4] for r in radii)
    env_r = surf_vals[min(len(surf_vals) - 1, int(len(surf_vals) * 0.72))]

    moved = 0
    for vi, ax_pt, out_dir, cur_r, r_surf in radii:
        # Clamp smoothly around whichever is larger: local surface OR smooth cuff envelope (0% clipping stripes!)
        ref_r = max(r_surf, env_r * 0.97)
        lo_r = ref_r + min_gap
        hi_r = ref_r + max_gap
        if cur_r < lo_r:
            ab_obj.data.vertices[vi].co = ax_pt + out_dir * lo_r
            moved += 1
        elif cur_r > hi_r:
            ab_obj.data.vertices[vi].co = ax_pt + out_dir * hi_r
            moved += 1
    if moved:
        ab_obj.data.update()
        print(f"[CHAR V3 ARMBAND] Conformed {moved} verts smoothly (env_r={env_r*1000:.1f}mm, gap={min_gap*1000:.1f}-{max_gap*1000:.1f}mm)")


def _seat_carrier_flush_on_shoulders_v3(carrier_obj, jacket_obj, rig, body_ref=None):
    """
    Conforms hovering upper shoulder-strap arches on chest rigs & plate carriers snugly onto
    the sloping jacket/body trapezius (+1.2cm strap pad height) via per-vertex downward raycast,
    keeping front pouches/shells/radio untouched and translating whip antennas rigidly with radio.
    """
    if carrier_obj is None or jacket_obj is None:
        return
    sp2 = Vector(rig.data.bones["mixamorig:Spine2"].head_local)
    sh_l = Vector(rig.data.bones["mixamorig:LeftShoulder"].head_local)
    sh_r = Vector(rig.data.bones["mixamorig:RightShoulder"].head_local)
    sh_z = 0.5 * (sh_l.z + sh_r.z)

    # First compute uniform baseline drop for the whole strap crown + antenna shift
    strap_zs = [
        v.co.z for v in carrier_obj.data.vertices
        if 0.060 <= abs(v.co.x) <= 0.165 and (sh_z - 0.05) <= v.co.z <= (sh_z + 0.14)
    ]
    if not strap_zs:
        return
    strap_zs.sort()
    carrier_top_z = strap_zs[min(len(strap_zs) - 1, int(len(strap_zs) * 0.94))]

    j_zs = []
    for sx in (-0.13, -0.10, -0.07, 0.07, 0.10, 0.13):
        for sy in (-0.025, 0.0, 0.025):
            hit, loc, _, _ = jacket_obj.ray_cast(Vector((sx, sy, sh_z + 0.25)), Vector((0.0, 0.0, -1.0)))
            if hit and (sh_z - 0.08) <= loc.z <= (sh_z + 0.14):
                j_zs.append(float(loc.z))
    target_top_z = (sum(j_zs) / float(len(j_zs)) + 0.011) if j_zs else (sh_z + 0.014)
    base_drop = max(0.0, carrier_top_z - target_top_z)

    mid_z = sp2.z + 0.01
    span = max(0.07, carrier_top_z - mid_z)
    moved = 0
    for v in carrier_obj.data.vertices:
        if v.co.z <= mid_z:
            continue
        # Preserve whip antenna rigidly (shifts with base_drop, no local raycast bend)
        if v.co.z > sh_z + 0.095:
            v.co.z -= base_drop
            moved += 1
            continue
        t = min(1.0, (v.co.z - mid_z) / span)
        t_smooth = t * t * (3.0 - 2.0 * t)
        desired_drop = base_drop * t_smooth
        # Extra per-vertex trapezius drape on upper outer shoulder arches
        if 0.045 <= abs(v.co.x) <= 0.195 and v.co.z >= sh_z - 0.055 and abs(v.co.y) <= 0.115:
            surf_z = None
            for ref_o in (jacket_obj, body_ref):
                if ref_o is None:
                    continue
                hit, loc, _, _ = ref_o.ray_cast(Vector((v.co.x, v.co.y, sh_z + 0.22)), Vector((0.0, 0.0, -1.0)))
                if hit and (sh_z - 0.10) <= loc.z <= (sh_z + 0.12):
                    if surf_z is None or loc.z > surf_z:
                        surf_z = float(loc.z)
            if surf_z is not None:
                new_z = v.co.z - desired_drop
                # Keep straps hugging sloping trapezius snugly (+6.5..17mm so zero shirt triangles poke through!)
                max_allow = surf_z + 0.017
                min_allow = surf_z + 0.0065
                if new_z > max_allow:
                    new_z = new_z * 0.25 + max_allow * 0.75
                elif new_z < min_allow:
                    new_z = min_allow
                v.co.z = new_z
                moved += 1
                continue
        v.co.z -= desired_drop
        moved += 1
    if moved:
        carrier_obj.data.update()
        _push_object_outside_obj(carrier_obj, jacket_obj, min_clear=0.0045, z_min=sh_z - 0.18)
        print(f"[CHAR V3 CLEAR] Draped '{carrier_obj.name}' straps snug onto shoulders (base_drop={base_drop*1000:.1f}mm, verts={moved})")


def _reposition_chest_flashlight_to_front_v3(fl_obj, fl_lamp, carrier_obj, jacket_obj, rig, side="Left"):
    """
    Guarantees ChestFlashlight is mounted cleanly on the FRONT (-Y) chest surface of
    carrier_obj or jacket_obj — never passing through an open chest-rig gap onto the back strap!
    Returns exact corrected lens_front_world_pos.
    """
    sign = 1.0 if side == "Left" else -1.0
    sp2 = Vector(rig.data.bones["mixamorig:Spine2"].head_local)
    sh_l = Vector(rig.data.bones["mixamorig:LeftShoulder"].head_local)
    sh_r = Vector(rig.data.bones["mixamorig:RightShoulder"].head_local)
    tx = sp2.x + sign * 0.095
    tz = 0.5 * (sh_l.z + sh_r.z) - 0.068

    best_y = None
    best_src = "fallback"
    for lbl, ref_o in (("carrier", carrier_obj), ("jacket", jacket_obj)):
        if ref_o is None:
            continue
        hit, loc, _, _ = ref_o.ray_cast(Vector((tx, -0.55, tz)), Vector((0.0, 1.0, 0.0)))
        if hit and loc.y < -0.06:
            if best_y is None or loc.y < best_y:
                best_y = float(loc.y)
                best_src = lbl
    # If carrier raycast hit an open gap or missed above the placard, probe slightly lower too
    if best_y is None and jacket_obj is not None:
        hit, loc, _, _ = jacket_obj.ray_cast(Vector((tx, -0.55, tz - 0.035)), Vector((0.0, 1.0, 0.0)))
        if hit and loc.y < -0.06:
            best_y = float(loc.y)
            best_src = "jacket_low"

    if best_y is None:
        best_y = float(sp2.y - 0.145)

    # Seat body cleanly flush on chest surface (flashlight body sticks out ~2.2cm forward of mount point)
    target_anchor_y = best_y - 0.018
    # Measure current back face of flashlight (max_y)
    cur_back_y = max(v.co.y for v in fl_obj.data.vertices)
    # Shift so back clip sits snugly at (best_y + 0.002) against chest fabric/rig
    dy = (best_y + 0.002) - cur_back_y
    if abs(dy) > 0.001:
        for v in fl_obj.data.vertices:
            v.co.y += dy
        fl_obj.data.update()
        if fl_lamp is not None:
            for v in fl_lamp.data.vertices:
                v.co.y += dy
            fl_lamp.data.update()

    if fl_lamp is not None and len(fl_lamp.data.vertices) > 0:
        pts_l = [fl_lamp.matrix_world @ v.co for v in fl_lamp.data.vertices]
        cx_l = sum(p.x for p in pts_l) / float(len(pts_l))
        cz_l = sum(p.z for p in pts_l) / float(len(pts_l))
        min_y_l = min(p.y for p in pts_l)
        lens_pos = Vector((cx_l, min_y_l - 0.001, cz_l))
    else:
        lens_pos = Vector((tx, target_anchor_y - 0.035, tz))
    print(f"[CHAR V3 FLASH] Grounded ChestFlashlight on {best_src} (hit_y={best_y:.3f}, dy={dy:+.3f}) -> lens_y={lens_pos.y:.3f}")
    return lens_pos


def _trim_worksuit_to_jacket_v3(suit_obj, rig):
    """Trims trouser legs off male_worksuit01 coveralls below hips so cortu_cargo_pants never Z-fights."""
    h_scale = float(rig.data.bones["mixamorig:Head"].tail_local.z / 1.80) if "mixamorig:Head" in rig.data.bones else 1.0
    hips_z = rig.data.bones["mixamorig:Hips"].head_local.z if "mixamorig:Hips" in rig.data.bones else 0.94 * h_scale
    cut_z = hips_z - 0.055 * h_scale
    bm = bmesh.new()
    bm.from_mesh(suit_obj.data)
    del_f = []
    for f in bm.faces:
        c = f.calc_center_median()
        if c.z < cut_z and abs(c.x) < 0.245 * h_scale:
            del_f.append(f)
    if del_f:
        bmesh.ops.delete(bm, geom=del_f, context="FACES")
        orph = [v for v in bm.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm, geom=orph, context="VERTS")
    bm.to_mesh(suit_obj.data)
    bm.free()
    suit_obj.data.update()
    print(f"[CHAR V3 RAIDER] Trimmed worksuit trouser region below z={cut_z:.3f}m (deleted={len(del_f)} faces)")
    return suit_obj


def _trim_head_skin_keep_wrists_only(head_obj, rig, wrist_reach=0.115):
    """Keeps head/neck skin plus a tight forearm/wrist bridge around each hand bone to prevent sleeve-glove gaps."""
    neck_cut = rig.data.bones["mixamorig:Neck"].head_local.z - 0.11
    wrists = [
        (Vector(rig.data.bones[f"mixamorig:{s}Hand"].head_local), Vector(rig.data.bones[f"mixamorig:{s}ForeArm"].head_local))
        for s in ("Left", "Right")
    ]
    bm = bmesh.new()
    bm.from_mesh(head_obj.data)
    del_f = []
    for f in bm.faces:
        c = f.calc_center_median()
        if c.z >= neck_cut and abs(c.x) <= 0.17:
            continue
        keep_wrist = False
        for wp, fp in wrists:
            up_arm = (fp - wp).normalized()
            if (c - wp).length <= wrist_reach + 0.055 and -0.04 <= (c - wp).dot(up_arm) <= wrist_reach:
                keep_wrist = True
                break
        if not keep_wrist:
            del_f.append(f)
    if del_f:
        bmesh.ops.delete(bm, geom=del_f, context="FACES")
        orph = [v for v in bm.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm, geom=orph, context="VERTS")
    bm.to_mesh(head_obj.data)
    bm.free()
    head_obj.data.update()


def _push_glove_cuff_over_forearm_v3(gloves_obj, head_obj, rig, wrist_min_proj=0.016, min_clear=0.0032):
    """
    Radially expands ONLY glove cuff vertices overlapping the bare forearm skin stub —
    NEVER touches palm/finger vertices (avoids folding fingers inside-out on the cut wrist edge!).
    """
    moved = 0
    for s in ("Left", "Right"):
        wp = Vector(rig.data.bones[f"mixamorig:{s}Hand"].head_local)
        fp = Vector(rig.data.bones[f"mixamorig:{s}ForeArm"].head_local)
        axis = (fp - wp).normalized()
        for v in gloves_obj.data.vertices:
            rel = v.co - wp
            proj = rel.dot(axis)
            if proj < wrist_min_proj or proj > 0.12 or rel.length > 0.15:
                continue
            rad_v = rel - axis * proj
            cur_r = rad_v.length
            if cur_r < 0.012:
                continue
            out_d = rad_v / cur_r
            ax_pt = wp + axis * proj
            hit, loc, _, _ = head_obj.ray_cast(ax_pt + out_d * 0.18, -out_d)
            if hit:
                r_skin = (loc - ax_pt).dot(out_d)
                if 0.014 < r_skin < 0.085 and cur_r < r_skin + min_clear:
                    v.co = ax_pt + out_d * (r_skin + min_clear)
                    moved += 1
    if moved:
        gloves_obj.data.update()
        print(f"[CHAR V3 WRIST] Radially cleared {moved} glove cuff verts over bare forearm (>={min_clear*1000:.1f}mm)")


def _ensure_clean_wrist_seam_v3(gloves_obj, rig, cuff_len=0.060, tuck_from=0.024, tuck_in=0.0028):
    """
    Keeps glove cuff extending cleanly inside jacket sleeve (up to cuff_len above wrist) and
    gently tapers the upper cuff inward radially so it nests inside sleeves with 0% Z-fighting or gaps.
    """
    _v3_trim_glove_cuffs(gloves_obj, rig, forearm_offset=cuff_len)
    bm = bmesh.new()
    bm.from_mesh(gloves_obj.data)
    for s in ("Left", "Right"):
        wp = Vector(rig.data.bones[f"mixamorig:{s}Hand"].head_local)
        fp = Vector(rig.data.bones[f"mixamorig:{s}ForeArm"].head_local)
        axis = (fp - wp).normalized()
        for v in bm.verts:
            rel = v.co - wp
            proj = rel.dot(axis)
            rad_v = rel - axis * proj
            if tuck_from < proj <= cuff_len + 0.015 and 0.015 < rad_v.length < 0.085:
                t = max(0.0, min(1.0, (proj - tuck_from) / max(0.012, cuff_len - tuck_from)))
                shrink = min(rad_v.length - 0.012, tuck_in * (0.4 + 0.6 * t))
                v.co -= rad_v.normalized() * shrink
    bm.to_mesh(gloves_obj.data)
    bm.free()
    gloves_obj.data.update()
    set_smooth(gloves_obj, True)


def _push_object_outside_obj(moving_obj, ref_obj, min_clear=0.0038, y_min=None, y_max=None, z_min=None, z_max=None):
    """Pushes vertices of moving_obj outside ref_obj along outward surface normal within optional bounds."""
    if moving_obj is None or ref_obj is None:
        return
    moved = 0
    for v in moving_obj.data.vertices:
        p = v.co
        if y_min is not None and p.y < y_min:
            continue
        if y_max is not None and p.y > y_max:
            continue
        if z_min is not None and p.z < z_min:
            continue
        if z_max is not None and p.z > z_max:
            continue
        hit, loc, norm, _ = ref_obj.closest_point_on_mesh(p)
        if hit and (p - loc).dot(norm) < min_clear:
            v.co = loc + norm * min_clear
            moved += 1
    if moved:
        moving_obj.data.update()
        print(f"[CHAR V3 CLEAR] Pushed {moved} verts of '{moving_obj.name}' clear of '{ref_obj.name}' (>={min_clear*1000:.1f}mm)")


def _tuck_hair_under_cap_v3(hair_obj, cap_obj, rig, preserve_ponytail=False):
    """
    Permanently tucks crown/upper-side hair vertices inside cap_obj rest geometry so hair
    never clips through caps in Unity (even with all ShapeKeys reset to 0.0).
    When preserve_ponytail=True, rear ponytail tail strands remain free to exit out the cap's rear opening.
    """
    if hair_obj is None or cap_obj is None:
        return
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_r = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    eye_y = 0.5 * (eye_l.y + eye_r.y)
    eye_z = 0.5 * (eye_l.z + eye_r.z)
    head_center = Vector((0.0, eye_y + 0.088, eye_z + 0.022))

    cap_zs = [v.co.z for v in cap_obj.data.vertices]
    cap_top_z = max(cap_zs) if cap_zs else (eye_z + 0.14)
    cap_ys = [v.co.y for v in cap_obj.data.vertices if v.co.z >= eye_z + 0.045]
    cap_back_y = max(cap_ys) if cap_ys else (eye_y + 0.165)

    tucked = 0
    for v in hair_obj.data.vertices:
        p = v.co
        # Preserve ponytail tail exiting cleanly rearward through the cap's rear opening
        if preserve_ponytail and p.y > cap_back_y - 0.032 and p.z < eye_z + 0.056 and abs(p.x) < 0.068:
            if p.y > cap_back_y - 0.020 and p.z >= eye_z + 0.018:
                v.co.z -= min(0.010, max(0.0, (p.z - (eye_z + 0.028)) * 0.45))
            continue

        if p.z < eye_z + 0.010:
            continue

        to_c = head_center - p
        dist = to_c.length
        if dist < 0.02:
            continue

        # Initial radial tuck under crown/temples
        in_crown = (p.z >= eye_z + 0.024)
        in_temple = (abs(p.x) > 0.052 and p.y < eye_y + 0.070 and p.z >= eye_z + 0.010)
        if in_crown:
            t_up = max(0.0, min(1.0, (p.z - (eye_z + 0.024)) / max(0.03, cap_top_z - (eye_z + 0.024))))
            pull = 0.012 + 0.018 * t_up
            v.co = p + (to_c / dist) * pull
            tucked += 1
        elif in_temple:
            v.co = p + (to_c / dist) * 0.008
            tucked += 1

        # Exact surface guard: never remain outside cap crown dome above the brim
        if v.co.z >= eye_z + 0.036 and v.co.y <= cap_back_y - 0.018:
            hit, loc, norm, _ = cap_obj.closest_point_on_mesh(v.co)
            if hit:
                signed = (v.co - loc).dot(norm)
                # Ensure vertex sits safely on the inward side of cap wall toward head_center
                if signed > -0.0045 and (v.co - head_center).length >= (loc - head_center).length - 0.004:
                    in_dir = (head_center - loc).normalized()
                    v.co = loc + in_dir * 0.0065
                    tucked += 1

    hair_obj.data.update()
    print(f"[CHAR V3 HAIR] Tucked '{hair_obj.name}' cleanly inside '{cap_obj.name}' (moved={tucked}, ponytail={preserve_ponytail})")


def _append_undecimated_detail_to_lod(lod_obj, detail_objs, rig, bone_limit=4):
    """Appends tiny transparent lenses / emissive lamps verbatim onto a finished LOD mesh (zero decimation artifacts!)."""
    extras = [o for o in detail_objs if o is not None and o.type == "MESH" and len(o.data.polygons) > 0]
    if not extras or lod_obj is None:
        return lod_obj
    import char_v3_core as v3

    dups = []
    for src in extras:
        mc = src.data.copy()
        mc.name = f"{lod_obj.name}_{src.name}_DetMesh"
        d = bpy.data.objects.new(f"{lod_obj.name}_{src.name}_Det", mc)
        bpy.context.collection.objects.link(d)
        d.matrix_world = src.matrix_world.copy()
        for m in list(d.modifiers):
            d.modifiers.remove(m)
        d.parent = None
        if d.data.shape_keys:
            d.shape_key_clear()
        v3.ensure_canonical_uvmap(d)
        dups.append(d)

    for m in list(lod_obj.modifiers):
        if m.type == "ARMATURE":
            lod_obj.modifiers.remove(m)
    lod_obj.parent = None
    v3.ensure_canonical_uvmap(lod_obj)

    orig_name = lod_obj.name
    bpy.ops.object.select_all(action="DESELECT")
    lod_obj.select_set(True)
    for d in dups:
        d.select_set(True)
    bpy.context.view_layer.objects.active = lod_obj
    bpy.ops.object.join()
    res = bpy.context.view_layer.objects.active
    res.name = orig_name
    res.data.name = orig_name + "_Mesh"
    v3.ensure_canonical_uvmap(res)
    v3._clean_mixamo_vgroups(res, bone_limit=bone_limit)
    res.parent = rig
    am = res.modifiers.new("Armature", "ARMATURE")
    am.object = rig
    am.use_vertex_groups = True
    return res


def _seat_pack_behind_carrier_v3(pack_obj, carrier_obj, min_clear=0.0045):
    """Shifts backpack rearward (+Y) if its front torso wall intersects a worn plate carrier or chest rig rear."""
    if pack_obj is None or carrier_obj is None:
        return
    c_ys = [v.co.y for v in carrier_obj.data.vertices if abs(v.co.x) < 0.16]
    if not c_ys:
        return
    carrier_back_y = max(c_ys)
    # Measure pack front-most flat pad vertices facing -Y inside torso width
    p_ys = [v.co.y for v in pack_obj.data.vertices if abs(v.co.x) < 0.14]
    if not p_ys:
        return
    pack_front_y = min(p_ys)
    needed_shift = (carrier_back_y + min_clear) - pack_front_y
    if needed_shift > 0.002:
        shift = min(0.085, needed_shift)
        for v in pack_obj.data.vertices:
            v.co.y += shift
        pack_obj.data.update()
        print(f"[CHAR V3 CLEAR] Shifted '{pack_obj.name}' +{shift*1000:.1f}mm rearward behind '{carrier_obj.name}'")


def _compute_armband_lerp_t_clear_of_deltoid(carrier_obj, rig, side="Left", base_lerp=0.40):
    """Bumps armband lerp_t down along the upper arm when a plate carrier has deltoid shoulder pads."""
    if carrier_obj is None:
        return base_lerp
    sh_b = rig.data.bones[f"mixamorig:{side}Arm"]
    el_b = rig.data.bones[f"mixamorig:{side}ForeArm"]
    p_sh = Vector(sh_b.head_local)
    p_el = Vector(el_b.head_local)
    sign_x = 1.0 if side == "Left" else -1.0
    pad_zs = [
        v.co.z for v in carrier_obj.data.vertices
        if (v.co.x * sign_x) >= abs(p_sh.x) + 0.012
        and v.co.z <= p_sh.z + 0.08
        and v.co.z >= p_el.z + 0.02
    ]
    if not pad_zs:
        return base_lerp
    pad_bottom_z = min(pad_zs)
    arm_dz = p_sh.z - p_el.z
    if arm_dz < 0.06:
        return max(base_lerp, 0.58)
    # Place armband center 5.6cm below deltoid bottom rim (armband half-height ~4.2cm + 1.4cm clearance!)
    target_z = pad_bottom_z - 0.056
    needed_t = (p_sh.z - target_z) / arm_dz
    chosen = max(base_lerp, min(0.74, needed_t))
    print(f"[CHAR V3 ARMBAND] Deltoid rim z={pad_bottom_z:.3f}m -> armband lerp_t={chosen:.2f} (base={base_lerp:.2f})")
    return chosen


def build_raider_v3_from_manifest(char_id, out_dir, tex_dir, preview_dir=None):
    """
    Declaratively builds & exports any of the 4 Paket-3 Raiders v3 strictly from
    character_pipeline_manifest.json + export-free char_v3_* modules via the
    Single-Owner _export_v2_character_fbx exporter.
    """
    import char_v3_core as v3
    import char_v3_baker as baker
    import char_v3_gearkit as gearkit

    cid = _RAIDER_V3_CLI_ALIAS.get(char_id.strip().lower(), char_id.strip().lower())
    if cid not in _RAIDER_V3_FBX_MAP:
        raise KeyError(f"Unknown raider v3 id: {char_id}")
    fbx_name = _RAIDER_V3_FBX_MAP[cid]

    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)
    spec = v3.get_character_spec(cid)
    short = spec.get("shortName") or spec["textures"]["headPrefix"].replace("T_Char_V3_", "").replace("_Head", "")
    tex_cfg = spec["textures"]
    pal = spec["palette"]
    rstyle = spec.get("raiderStyle") or {}
    target_h = float(spec["targetHeight"])
    gear_slots = list(spec.get("gearKitSlots") or [])
    blend_reqs = set(spec.get("blendShapes") or [])
    rig_stem = os.path.splitext(fbx_name)[0]

    # 1. Individualized MPFB2 human + mixamo_unity 64-bone rig (HelperGeometry kept until AFTER all .mhclo fits!)
    body_ref, rig = v3.create_mpfb_human_v3(
        spec["macro"],
        face_morphs=spec["faceMorphs"],
        target_height=target_h,
    )
    rig.name = f"{rig_stem}_Rig"
    body_ref.name = "_RefBody_MPFB"
    set_smooth(body_ref, True)

    # 2. Load & fit ALL MPFB2 garments, hair, brows, lashes, beard BEFORE stripping HelperGeometry!
    loaded_clothes = []
    for c_stem in spec["mpfbClothes"]:
        c_max = None
        if c_stem == "culturalibre_male_boots":
            c_max = 760
        elif c_stem == "toigo_ankle_boots_female" or c_stem == "toigo_ankle_boots_male":
            c_max = 720
        elif c_stem == "toigo_gloves_medium":
            c_max = 760
        elif c_stem == "toigo_gloves_short":
            c_max = 720
        elif c_stem == "culturalibre_hero-heroine_hood_1":
            c_max = 780
        c_obj, c_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", c_stem, "Clothes", max_tris=c_max)
        loaded_clothes.append((c_stem, c_obj, c_dir))

    hair_obj, hair_dir = (None, None)
    if spec.get("mpfbHair"):
        h_max = 1050 if spec["mpfbHair"] == "ponytail01" else 820
        hair_obj, hair_dir = v3.load_mpfb_mhclo_v3(body_ref, "hair", spec["mpfbHair"], "Hair", max_tris=h_max)

    brows_obj, brows_dir = (None, None)
    if spec.get("mpfbEyebrows"):
        brows_obj, brows_dir = v3.load_mpfb_mhclo_v3(body_ref, "eyebrows", spec["mpfbEyebrows"], "Eyebrows")

    lashes_obj, lashes_dir = (None, None)
    if spec.get("mpfbEyelashes"):
        lashes_obj, lashes_dir = v3.load_mpfb_mhclo_v3(body_ref, "eyelashes", spec["mpfbEyelashes"], "Eyelashes")

    beard_obj, beard_dir = (None, None)
    if spec.get("mpfbBeard"):
        beard_obj, beard_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", spec["mpfbBeard"], "Clothes", max_tris=720)

    # 3. Extract masked head skin + full bare arms ONLY for short-sleeved Raider (Scout)!
    # Breacher, Marksman & Leader all wear full long-sleeved male_casualsuit02/03 down into gloves!
    has_short_sleeves = cid in ("raider_scout",)
    neck_cut = rig.data.bones["mixamorig:Neck"].head_local.z - 0.11
    head_obj = v3.extract_masked_head_and_hands_v3(
        body_ref,
        rig,
        name="L0_HeadSkin",
        min_z_fallback=neck_cut,
        keep_hands=False,
        keep_forearms=True,
        bare_upper_arm_side=("both" if has_short_sleeves else None),
    )
    if not has_short_sleeves:
        _trim_head_skin_keep_wrists_only(head_obj, rig, wrist_reach=0.068)
    v3.remove_helper_geometry_v3(body_ref)

    # 4. Split multi-part suits & prepare clean base garments
    outfit_entries = []
    outfit_objs = []
    jacket_obj = None
    pants_obj = None
    hood_obj = None

    for c_stem, c_obj, c_dir in loaded_clothes:
        low = c_stem.lower()
        role = "default"
        col = pal.get("jacket", (0.20, 0.20, 0.20))

        if low in ("female_casualsuit02", "male_casualsuit04", "male_casualsuit02", "male_casualsuit03"):
            c_obj = v3.split_outfit_islands_v3(c_obj, keep_mode="top_only", rig=rig)
            zs = [v.co.z for v in c_obj.data.vertices]
            print(f"[CHAR V3 RAIDER] {short} top '{c_stem}' split top_only: z=[{min(zs):.3f}, {max(zs):.3f}] tris={v3.count_tris(c_obj)}")
            _v3_decimate_to_tris(c_obj, 1480)
            role, col = "jacket", pal.get("jacket", col)
            jacket_obj = c_obj
        elif low == "male_worksuit01":
            c_obj = _trim_worksuit_to_jacket_v3(c_obj, rig)
            _v3_decimate_to_tris(c_obj, 1400)
            role, col = "jacket", pal.get("jacket", col)
            jacket_obj = c_obj
        elif "hood" in low:
            role, col = "hood", pal.get("hood", (0.11, 0.14, 0.18))
            hood_obj = c_obj
        elif "pants" in low:
            _v3_decimate_to_tris(c_obj, 1500)
            role, col = "pants", pal.get("pants", (0.15, 0.16, 0.15))
            pants_obj = c_obj
        elif "boot" in low or "shoe" in low:
            role, col = "boots", pal.get("boots", (0.12, 0.10, 0.08))
            if low == "culturalibre_male_boots":
                bm_b = bmesh.new()
                bm_b.from_mesh(c_obj.data)
                b_cut_z = 0.215 * (target_h / 1.80)
                del_bf = [f for f in bm_b.faces if f.calc_center_median().z > b_cut_z]
                if del_bf:
                    bmesh.ops.delete(bm_b, geom=del_bf, context="FACES")
                    orph_b = [v for v in bm_b.verts if len(v.link_faces) == 0]
                    if orph_b:
                        bmesh.ops.delete(bm_b, geom=orph_b, context="VERTS")
                bm_b.to_mesh(c_obj.data)
                bm_b.free()
                c_obj.data.update()
        elif "glove" in low:
            role, col = "gloves", pal.get("gloves", (0.12, 0.12, 0.12))
            if low == "toigo_gloves_medium":
                if has_short_sleeves:
                    # Short-sleeved Raiders (Breacher, Leader): sleek wrist glove (cuff_len=22mm, skin trimmed 12mm inside -> 0 mid-arm ring!)
                    _trim_bare_forearm_inside_glove_cuff_v3(head_obj, rig, cuff_in_from_wrist=0.010)
                    _ensure_clean_wrist_seam_v3(c_obj, rig, cuff_len=0.022, tuck_from=0.045, tuck_in=0.0)
                    _push_glove_cuff_over_forearm_v3(c_obj, head_obj, rig, wrist_min_proj=0.008, min_clear=0.0032)
                else:
                    _ensure_clean_wrist_seam_v3(c_obj, rig, cuff_len=0.068, tuck_from=0.024, tuck_in=0.0032)
            else:
                if has_short_sleeves:
                    _trim_bare_forearm_inside_glove_cuff_v3(head_obj, rig, cuff_in_from_wrist=0.010)
                    _ensure_clean_wrist_seam_v3(c_obj, rig, cuff_len=0.024, tuck_from=0.045, tuck_in=0.0)
                    _push_glove_cuff_over_forearm_v3(c_obj, head_obj, rig, wrist_min_proj=0.008, min_clear=0.0032)
                else:
                    _ensure_clean_wrist_seam_v3(c_obj, rig, cuff_len=0.036, tuck_from=0.016, tuck_in=0.0022)
            _ensure_glove_outward_normals_v3(c_obj, rig)

        gearkit.bind_multi_bone_weights(c_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
        outfit_entries.append({"obj": c_obj, "role": role, "asset_dir": c_dir, "base_rgb": tuple(col)})
        outfit_objs.append(c_obj)

    # Raider hem/collar clearances: zero collarbone holes, zero jagged hip/parka hem gaps!
    sh_z_sc = 0.5 * (rig.data.bones["mixamorig:LeftShoulder"].head_local.z + rig.data.bones["mixamorig:RightShoulder"].head_local.z)
    hips_z_r = rig.data.bones["mixamorig:Hips"].head_local.z
    if cid == "raider_scout" and jacket_obj is not None:
        _push_object_outside_obj(jacket_obj, head_obj, min_clear=0.0032, z_min=sh_z_sc - 0.08, y_max=0.02)
        if pants_obj is not None:
            _push_object_outside_obj(jacket_obj, pants_obj, min_clear=0.0032, z_max=hips_z_r + 0.16)
    if cid in ("raider_marksman", "raider_leader", "raider_breacher") and jacket_obj is not None and pants_obj is not None:
        _push_object_outside_obj(jacket_obj, pants_obj, min_clear=0.0040, z_max=hips_z_r + 0.20)

    if hood_obj is not None and jacket_obj is not None:
        _push_object_outside_obj(hood_obj, head_obj, min_clear=0.0036)
        _push_object_outside_obj(hood_obj, jacket_obj, min_clear=0.0036)

    # 5. Fit curated Paket-3 GearKit items in proper inner-to-outer layering order
    lens_objs = []
    lamp_objs = []
    cap_obj = None
    balaclava_obj = None
    carrier_obj = None
    flashlight_bone = "mixamorig:Spine2"
    lens_front_pos = None

    # Inner head layer first (balaclava / halfmask / scarf)
    # Preserve full unculled head geometry for FASTHelmet fitting (so culling inside balaclava never shrinks/shifts helmet!)
    full_head_ref = None
    if "ZSE_Gear_FASTHelmet" in gear_slots:
        fh_mesh = head_obj.data.copy()
        fh_mesh.name = "_TmpFullHeadRef_Mesh"
        full_head_ref = bpy.data.objects.new("_TmpFullHeadRef", fh_mesh)
        bpy.context.collection.objects.link(full_head_ref)
        full_head_ref.matrix_world = head_obj.matrix_world.copy()

    # Breacher ALSO wears a dark tactical balaclava underneath FM12GasMask so 0% bare scalp/ears/chin show!
    if "ZSE_Gear_Balaclava" in gear_slots or cid == "raider_breacher":
        balaclava_obj = gearkit.fit_balaclava_to_character(head_obj, jacket_obj, rig)
        _v3_decimate_to_tris(balaclava_obj, 1080)
        _push_object_outside_obj(balaclava_obj, head_obj, min_clear=0.0048)
        eye_b = rig.data.bones["mixamorig:LeftEye"].head_local
        neck_z_b = Vector(rig.data.bones["mixamorig:Neck"].head_local).z
        head_c_b = Vector((0.0, eye_b.y + 0.088, eye_b.z + 0.022))
        # Extend bottom neck ring -3.2cm downward deeply into shirt/carrier collar & seal chin/jaw +4.5mm forward!
        for v in balaclava_obj.data.vertices:
            if v.co.z < neck_z_b + 0.024:
                t_ext = max(0.0, min(1.0, ((neck_z_b + 0.024) - v.co.z) / 0.065))
                v.co.z -= 0.032 * t_ext
                if v.co.y < eye_b.y + 0.065:
                    v.co.y -= 0.0045 * t_ext
            if cid == "raider_leader" and v.co.z > eye_b.z + 0.036:
                v.co = head_c_b + (v.co - head_c_b) * 0.91
        balaclava_obj.data.update()
        _push_object_outside_obj(balaclava_obj, head_obj, min_clear=0.0045, z_max=eye_b.z - 0.012)
        if cid == "raider_breacher":
            # Seal lower chin/jaw face flap cleanly forward & -6mm lower so ZERO pink chin strip peeks below FM12!
            _push_object_outside_obj(balaclava_obj, head_obj, min_clear=0.0065, y_max=eye_b.y + 0.055, z_min=neck_z_b - 0.020, z_max=eye_b.z - 0.045)
        # CRITICAL ORDER: bind weights against FULL UNCULLED head_obj BEFORE culling occluded chin/skin faces!
        gearkit.bind_multi_bone_weights(balaclava_obj, head_obj, rig, smooth_iters=2, smooth_factor=0.45)
        if hood_obj is not None:
            _push_object_outside_obj(hood_obj, head_obj, min_clear=0.0045)
            _push_object_outside_obj(hood_obj, balaclava_obj, min_clear=0.0038)
            gearkit.bind_multi_bone_weights(hood_obj, head_obj, rig, smooth_iters=2, smooth_factor=0.45)
        _keep_nk_front = 0.004 if cid == "raider_breacher" else 0.035
        _cull_head_skin_inside_balaclava_v3(head_obj, rig, keep_back_neck=True, keep_front_neck_above=_keep_nk_front)
        _ensure_outward_normals_v3(balaclava_obj, lambda p, hc=head_c_b: Vector((0.0, hc.y, min(hc.z, p.z))))
        bal_col = (0.085, 0.098, 0.118) if cid == "raider_breacher" else tuple(pal.get("balaclava", (0.095, 0.10, 0.105)))
        outfit_entries.append({"obj": balaclava_obj, "role": "balaclava", "base_rgb": bal_col})
        outfit_objs.append(balaclava_obj)

    if "ZSE_Gear_HalfMask" in gear_slots:
        hm_obj = gearkit.fit_half_mask_to_character(head_obj, rig)
        eye_b = rig.data.bones["mixamorig:LeftEye"].head_local
        front_top_zs = [v.co.z for v in hm_obj.data.vertices if abs(v.co.x) < 0.042 and v.co.y < eye_b.y + 0.020]
        if front_top_zs:
            # Lower mask top rim cleanly below lower eyelids (-2.2cm under pupil center -> nose bridge!)
            dz_hm = max(-0.048, min(-0.012, (eye_b.z - 0.022) - max(front_top_zs)))
            for v in hm_obj.data.vertices:
                v.co.z += dz_hm
            hm_obj.data.update()
            print(f"[CHAR V3 MASK] Lowered HalfMask by {dz_hm*1000:.1f}mm so eyes/brows read clearly")
        _v3_decimate_to_tris(hm_obj, 520)
        _push_object_outside_obj(hm_obj, head_obj, min_clear=0.0036)
        hc_hm = Vector((0.0, eye_b.y + 0.075, eye_b.z - 0.055))
        _ensure_outward_normals_v3(hm_obj, lambda p, hc=hc_hm: hc)
        gearkit.bind_multi_bone_weights(hm_obj, head_obj, rig, smooth_iters=1, smooth_factor=0.35)
        outfit_entries.append({"obj": hm_obj, "role": "halfmask", "base_rgb": tuple(pal.get("halfmask", (0.14, 0.15, 0.14)))})
        outfit_objs.append(hm_obj)

    if "ZSE_Gear_Scarf" in gear_slots:
        sc_obj = gearkit.fit_scarf_to_character(head_obj, jacket_obj, rig)
        eye_b = rig.data.bones["mixamorig:LeftEye"].head_local
        neck_c = rig.data.bones["mixamorig:Neck"].head_local
        sc_top_z = max(v.co.z for v in sc_obj.data.vertices)
        for v in sc_obj.data.vertices:
            v.co.z -= 0.012
            if v.co.y < eye_b.y + 0.045 and v.co.z > sc_top_z - 0.048:
                rad = Vector((v.co.x - neck_c.x, v.co.y - neck_c.y, 0.0))
                if rad.length > 0.04:
                    v.co -= rad.normalized() * 0.0025
        sc_obj.data.update()
        _v3_decimate_to_tris(sc_obj, 880)
        _ensure_outward_normals_v3(sc_obj, lambda p, nc=neck_c: Vector((nc.x, nc.y, p.z)))
        gearkit.bind_multi_bone_weights(sc_obj, jacket_obj, rig, smooth_iters=2, smooth_factor=0.45)
        outfit_entries.append({"obj": sc_obj, "role": "scarf", "base_rgb": tuple(pal.get("scarf", (0.18, 0.15, 0.12)))})
        outfit_objs.append(sc_obj)

    # Outer head layer (caps, goggles, FAST helmet, FM12 gas mask)
    if "ZSE_Gear_TacticalCap" in gear_slots:
        cap_obj, cap_lens = gearkit.fit_tactical_cap_to_character(head_obj, body_ref, rig, has_goggles=False)
        eye_b = rig.data.bones["mixamorig:LeftEye"].head_local
        pivot = Vector((0.0, eye_b.y + 0.088, eye_b.z + 0.025))
        # Lower slightly & hug temples snug (-2mm Z, X*1.02, gentle -3.0 deg back tilt -> 0 bare temples!)
        tilt_m = Matrix.Rotation(math.radians(-3.0), 3, "X")
        for v in cap_obj.data.vertices:
            co = pivot + tilt_m @ (v.co - pivot) + Vector((0.0, 0.0, -0.002))
            co.x *= 1.02
            v.co = co
        cap_obj.data.update()
        _v3_decimate_to_tris(cap_obj, 820)
        _ensure_outward_normals_v3(cap_obj, lambda p, hc=pivot: hc)
        outfit_entries.append({"obj": cap_obj, "role": "cap", "base_rgb": tuple(pal.get("cap", (0.20, 0.23, 0.19)))})
        outfit_objs.append(cap_obj)
        if cap_lens is not None:
            lens_objs.append(cap_lens)

    if "ZSE_Gear_BoonieOrCapWithGoggles" in gear_slots:
        cap_obj, gog_lens = gearkit.fit_tactical_cap_to_character(head_obj, body_ref, rig, has_goggles=True)
        eye_b = rig.data.bones["mixamorig:LeftEye"].head_local
        pivot_m = Vector((0.0, eye_b.y + 0.088, eye_b.z + 0.025))
        _v3_decimate_to_tris(cap_obj, 1020)
        _ensure_outward_normals_v3(cap_obj, lambda p, hc=pivot_m: hc)
        outfit_entries.append({"obj": cap_obj, "role": "cap", "base_rgb": tuple(pal.get("cap", (0.22, 0.25, 0.17)))})
        outfit_objs.append(cap_obj)
        if gog_lens is not None:
            _ensure_outward_normals_v3(gog_lens, lambda p, hc=pivot_m: hc)
            lens_objs.append(gog_lens)

    # Tuck hair cleanly inside cap rest geometry AFTER cap fitting (0% crown clipping at rest!)
    if hair_obj is not None and cap_obj is not None:
        _tuck_hair_under_cap_v3(
            hair_obj,
            cap_obj,
            rig,
            preserve_ponytail=(spec.get("mpfbHair") == "ponytail01"),
        )

    if "ZSE_Gear_FASTHelmet" in gear_slots:
        # CRITICAL: fit against full_head_ref (BEFORE balaclava culling!) so helmet covers ENTIRE skull front-to-back!
        h_fit_ref = full_head_ref if full_head_ref is not None else head_obj
        helmet_obj, helmet_lamp, helmet_lens_pos = gearkit.fit_fast_helmet_to_character(h_fit_ref, rig)
        _push_object_outside_obj(helmet_obj, h_fit_ref, min_clear=0.0040)

        # Verify & enforce full coverage outside balaclava upper skull (keep helmet_lamp locked to shell!)
        eye_bh = rig.data.bones["mixamorig:LeftEye"].head_local
        if balaclava_obj is not None:
            bal_up = [v.co for v in balaclava_obj.data.vertices if v.co.z >= eye_bh.z - 0.015]
            if bal_up:
                bx0, bx1 = min(p.x for p in bal_up), max(p.x for p in bal_up)
                by0, by1 = min(p.y for p in bal_up), max(p.y for p in bal_up)
                bz1 = max(p.z for p in bal_up)
                h_shell = [v.co for v in helmet_obj.data.vertices if v.co.z >= eye_bh.z + 0.015]
                if h_shell:
                    hx0, hx1 = min(p.x for p in h_shell), max(p.x for p in h_shell)
                    hy0, hy1 = min(p.y for p in h_shell), max(p.y for p in h_shell)
                    hz1 = max(p.z for p in h_shell)
                    bal_cx, bal_cy = 0.5 * (bx0 + bx1), 0.5 * (by0 + by1)
                    h_cx, h_cy = 0.5 * (hx0 + hx1), 0.5 * (hy0 + hy1)
                    sx_fix = max(1.0, ((bx1 - bx0) + 0.028) / max(0.08, hx1 - hx0))
                    sy_fix = max(1.0, ((by1 - by0) + 0.028) / max(0.08, hy1 - hy0))
                    dy_fix = bal_cy - h_cy
                    dz_fix = max(0.0, (bz1 + 0.018) - hz1)
                    if sx_fix > 1.005 or sy_fix > 1.005 or abs(dy_fix) > 0.004 or dz_fix > 0.002:
                        piv_h = Vector((h_cx, h_cy, eye_bh.z + 0.020))
                        tgt_h = Vector((bal_cx, bal_cy, eye_bh.z + 0.020 + dz_fix))
                        for mo in (helmet_obj, helmet_lamp):
                            if mo is None:
                                continue
                            for v in mo.data.vertices:
                                v.co = Vector((
                                    tgt_h.x + (v.co.x - piv_h.x) * sx_fix,
                                    tgt_h.y + (v.co.y - piv_h.y) * sy_fix,
                                    tgt_h.z + (v.co.z - piv_h.z),
                                ))
                            mo.data.update()
                        print(f"[CHAR V3 HELMET] Re-centered/scaled FASTHelmet + lamp: sx={sx_fix:.3f} sy={sy_fix:.3f} dy={dy_fix:+.3f} dz={dz_fix:+.3f}")

                h_all = [v.co for v in helmet_obj.data.vertices]
                print(
                    f"[CHAR V3 HELMET] Balaclava upper x=[{bx0:.3f},{bx1:.3f}] y=[{by0:.3f},{by1:.3f}] zmax={bz1:.3f} | "
                    f"FASTHelmet x=[{min(p.x for p in h_all):.3f},{max(p.x for p in h_all):.3f}] "
                    f"y=[{min(p.y for p in h_all):.3f},{max(p.y for p in h_all):.3f}] z=[{min(p.z for p in h_all):.3f},{max(p.z for p in h_all):.3f}]"
                )

        if full_head_ref is not None:
            bpy.data.objects.remove(full_head_ref, do_unlink=True)
            full_head_ref = None

        _v3_decimate_to_tris(helmet_obj, 2050)
        hc_fh = Vector((0.0, eye_bh.y + 0.088, eye_bh.z + 0.022))
        _ensure_outward_normals_v3(helmet_obj, lambda p, hc=hc_fh: hc)
        # Re-lock 100% rigid Head bone weights on BOTH helmet & integrated rail lamp AFTER decimation!
        for _mo in (helmet_obj, helmet_lamp):
            if _mo is not None:
                for _mod in list(_mo.modifiers):
                    if _mod.type == "ARMATURE":
                        _mo.modifiers.remove(_mod)
                bind_rigid_to_bones(_mo, rig, [("mixamorig:Head", 1.0)])
        if helmet_lamp is not None and len(helmet_lamp.data.vertices) > 0:
            pts_hl = [helmet_lamp.matrix_world @ v.co for v in helmet_lamp.data.vertices]
            helmet_lens_pos = Vector((
                sum(p.x for p in pts_hl) / len(pts_hl),
                min(p.y for p in pts_hl) - 0.001,
                sum(p.z for p in pts_hl) / len(pts_hl),
            ))
            print(f"[CHAR V3 HELMET] Updated rail-lamp lens_front_pos=({helmet_lens_pos.x:.3f},{helmet_lens_pos.y:.3f},{helmet_lens_pos.z:.3f}) | 100% Head-weighted")

        h_zones = {
            "gearzone_helmetfast": {"base_rgb": tuple(pal.get("helmet", (0.16, 0.17, 0.15)))},
            "gearzone_armbandamber": {"base_rgb": tuple(pal.get("armband", (0.85, 0.64, 0.15))), "smoothness": 0.18},
        }
        # Tag FAST_AmberBand vertices as hero LOD-protected so yellow command band survives LOD1 & LOD2!
        _ab_mat_idxs = {si for si, m in enumerate(helmet_obj.data.materials) if m and "armbandamber" in m.name.lower()}
        if _ab_mat_idxs:
            _pa = helmet_obj.data.attributes.get("v3_lod_protect") or helmet_obj.data.attributes.new("v3_lod_protect", "INT", "POINT")
            _pvals = [0] * len(helmet_obj.data.vertices)
            for _poly in helmet_obj.data.polygons:
                if _poly.material_index in _ab_mat_idxs:
                    for _vi in _poly.vertices:
                        _pvals[_vi] = 1
            _pa.data.foreach_set("value", _pvals)
        outfit_entries.append({"obj": helmet_obj, "role": "fasthelmet", "base_rgb": tuple(pal.get("helmet", (0.16, 0.17, 0.15))), "material_zones": h_zones})
        outfit_objs.append(helmet_obj)
        if helmet_lamp is not None:
            lamp_objs.append(helmet_lamp)
            flashlight_bone = "mixamorig:Head"
            lens_front_pos = helmet_lens_pos

    if "ZSE_Gear_FM12GasMask" in gear_slots:
        # CRITICAL: pass hood_obj=None so the hood's inner brow/neck edge never blows mask verts outward!
        gm_obj, gm_lens = gearkit.fit_fm12_gasmask_to_character(head_obj, None, rig)
        _v3_decimate_to_tris(gm_obj, 1580)
        eye_y_gm = float(rig.data.bones["mixamorig:LeftEye"].head_local.y)
        eye_z_gm = float(rig.data.bones["mixamorig:LeftEye"].head_local.z)
        # Seal lower FM12 chin skirt -6mm downward over chin/neck (eliminates pink chin strip under mask!)
        for _mv in gm_obj.data.vertices:
            if _mv.co.z < eye_z_gm - 0.068 and _mv.co.y < eye_y_gm + 0.015:
                _t_chin = max(0.0, min(1.0, ((eye_z_gm - 0.068) - _mv.co.z) / 0.036))
                _mv.co.z -= 0.006 * _t_chin
        gm_obj.data.update()
        if hood_obj is not None:
            # Gently push ONLY rear mask head-straps behind skull clear of hood (0% distortion to front mask!)
            _push_object_outside_obj(gm_obj, hood_obj, min_clear=0.0030, y_min=eye_y_gm + 0.045)
        hc_gm = Vector((0.0, eye_y_gm + 0.088, eye_z_gm - 0.015))
        _ensure_outward_normals_v3(gm_obj, lambda p, hc=hc_gm: hc)
        # Force ALL FM12 hardware/strap/filter-band slots strictly dark gunmetal (zone_rgb=(0,0,0), zero yellow!)
        gm_zones = {
            "gearzone_armbandamber": {"base_rgb": (0.14, 0.145, 0.15), "metallic": 0.72, "smoothness": 0.42, "zone_rgb": (0.0, 0.0, 0.0)},
        }
        outfit_entries.append({"obj": gm_obj, "role": "gasmask", "base_rgb": tuple(pal.get("gasmask", (0.09, 0.095, 0.10))), "material_zones": gm_zones})
        outfit_objs.append(gm_obj)
        if gm_lens is not None:
            _ensure_outward_normals_v3(gm_lens, lambda p, hc=hc_gm: hc)
            lens_objs.append(gm_lens)

    # Torso rigs / plate carriers (drape shoulder straps snugly onto jacket/body trapezius!)
    for rig_slot in ("ZSE_Gear_LightChestRig", "ZSE_Gear_SlimRig762"):
        if rig_slot in gear_slots:
            carrier_obj = gearkit.fit_chest_rig_to_character(rig_slot, jacket_obj, body_ref, rig)
            _seat_carrier_flush_on_shoulders_v3(carrier_obj, jacket_obj, rig, body_ref=body_ref)
            _v3_decimate_to_tris(carrier_obj, 1080)
            gearkit.bind_multi_bone_weights(carrier_obj, jacket_obj, rig, smooth_iters=3, smooth_factor=0.50)
            outfit_entries.append({"obj": carrier_obj, "role": "rig", "base_rgb": tuple(pal.get("rig", (0.19, 0.22, 0.18)))})
            outfit_objs.append(carrier_obj)

    for pc_slot in ("ZSE_Gear_BreacherPlateCarrier", "ZSE_Gear_HeavyPlateCarrier"):
        if pc_slot in gear_slots:
            carrier_obj = gearkit.fit_plate_carrier_role_to_character(pc_slot, jacket_obj, body_ref, rig)
            _seat_carrier_flush_on_shoulders_v3(carrier_obj, jacket_obj, rig, body_ref=body_ref)
            _v3_decimate_to_tris(carrier_obj, 1600 if pc_slot == "ZSE_Gear_HeavyPlateCarrier" else 1550)
            gearkit.bind_multi_bone_weights(carrier_obj, jacket_obj, rig, smooth_iters=3, smooth_factor=0.50)
            pc_zones = {}
            pc_col = tuple(pal.get("plate_carrier", (0.14, 0.16, 0.14)))
            if pc_slot == "ZSE_Gear_BreacherPlateCarrier":
                pc_zones = {
                    "gearzone_shellred": {"base_rgb": tuple(pal.get("shell_red", (0.62, 0.08, 0.07)))},
                    "gearzone_metalbrass": {"base_rgb": tuple(pal.get("shell_brass", (0.68, 0.52, 0.20)))},
                }
                # Tag 6x red 12G shotgun shells as hero LOD-protected so they remain crisp on LOD1 & LOD2!
                _sh_idxs = {si for si, m in enumerate(carrier_obj.data.materials) if m and ("shellred" in m.name.lower() or "metalbrass" in m.name.lower())}
                if _sh_idxs:
                    _pa = carrier_obj.data.attributes.get("v3_lod_protect") or carrier_obj.data.attributes.new("v3_lod_protect", "INT", "POINT")
                    _pvals = [0] * len(carrier_obj.data.vertices)
                    for _poly in carrier_obj.data.polygons:
                        if _poly.material_index in _sh_idxs:
                            for _vi in _poly.vertices:
                                _pvals[_vi] = 1
                    _pa.data.foreach_set("value", _pvals)
            elif pc_slot == "ZSE_Gear_HeavyPlateCarrier":
                pc_col = (0.115, 0.128, 0.125)
                pc_zones = {
                    "gearzone_radiobody": {"base_rgb": tuple(pal.get("radio", (0.10, 0.11, 0.12)))},
                    "gearzone_armbandamber": {"base_rgb": tuple(pal.get("armband", (0.85, 0.64, 0.15)))},
                }
                # Lock Leader's shoulder PRC radio + whip antenna rigidly to mixamorig:Spine2 (0 face/neck shear!)
                _rad_idxs = {si for si, m in enumerate(carrier_obj.data.materials) if m and "radiobody" in m.name.lower()}
                if _rad_idxs and "mixamorig:Spine2" in carrier_obj.vertex_groups:
                    _vg_sp2 = carrier_obj.vertex_groups["mixamorig:Spine2"]
                    _rad_verts = set()
                    for _poly in carrier_obj.data.polygons:
                        if _poly.material_index in _rad_idxs:
                            for _vi in _poly.vertices:
                                _rad_verts.add(_vi)
                    for _vg in carrier_obj.vertex_groups:
                        if _vg.name != "mixamorig:Spine2" and _rad_verts:
                            _vg.remove(sorted(_rad_verts))
                    if _rad_verts:
                        _vg_sp2.add(sorted(_rad_verts), 1.0, "REPLACE")
                        _pa = carrier_obj.data.attributes.get("v3_lod_protect") or carrier_obj.data.attributes.new("v3_lod_protect", "INT", "POINT")
                        _pvals = [0] * len(carrier_obj.data.vertices)
                        for _vi in _rad_verts:
                            _pvals[_vi] = 1
                        _pa.data.foreach_set("value", _pvals)
            outfit_entries.append({
                "obj": carrier_obj,
                "role": "plate_carrier",
                "base_rgb": pc_col,
                "material_zones": pc_zones,
            })
            outfit_objs.append(carrier_obj)

    # Limb gear (holster rigidly bound to RightUpLeg, kneepads, armband rigidly bound to LeftArm!)
    if "ZSE_Gear_DropLegHolster" in gear_slots and pants_obj is not None:
        hol_obj = gearkit.fit_drop_leg_holster_to_character(pants_obj, rig, side="Right")
        _v3_decimate_to_tris(hol_obj, 520)
        for _mod in list(hol_obj.modifiers):
            if _mod.type == "ARMATURE":
                hol_obj.modifiers.remove(_mod)
        bind_rigid_to_bones(hol_obj, rig, [("mixamorig:RightUpLeg", 1.0)])
        outfit_entries.append({"obj": hol_obj, "role": "holster", "base_rgb": tuple(pal.get("holster", (0.11, 0.115, 0.12)))})
        outfit_objs.append(hol_obj)

    if "ZSE_Gear_KneePads" in gear_slots and pants_obj is not None:
        kp_obj = gearkit.fit_knee_pads_to_character(pants_obj, rig)
        _v3_decimate_to_tris(kp_obj, 560)
        gearkit.bind_multi_bone_weights(kp_obj, pants_obj, rig, smooth_iters=2, smooth_factor=0.45)
        outfit_entries.append({"obj": kp_obj, "role": "kneepads", "base_rgb": tuple(pal.get("kneepads", (0.11, 0.115, 0.12)))})
        outfit_objs.append(kp_obj)

    if "ZSE_Gear_Armband" in gear_slots and jacket_obj is not None:
        ab_lerp = _compute_armband_lerp_t_clear_of_deltoid(
            carrier_obj if cid == "raider_leader" else None,
            rig,
            side="Left",
            base_lerp=0.40,
        )
        ab_obj = gearkit.fit_armband_to_character(jacket_obj, rig, side="Left", lerp_t=ab_lerp)
        _conform_armband_flush_v3(ab_obj, jacket_obj, body_ref, rig, side="Left", min_gap=0.0028, max_gap=0.0052)
        _v3_decimate_to_tris(ab_obj, 340)
        p_sh_ab = Vector(rig.data.bones["mixamorig:LeftArm"].head_local)
        p_el_ab = Vector(rig.data.bones["mixamorig:LeftForeArm"].head_local)
        _ensure_outward_normals_v3(ab_obj, lambda p, a=p_sh_ab, b=p_el_ab: _closest_pt_on_segment(p, a, b))
        for _mod in list(ab_obj.modifiers):
            if _mod.type == "ARMATURE":
                ab_obj.modifiers.remove(_mod)
        bind_rigid_to_bones(ab_obj, rig, [("mixamorig:LeftArm", 1.0)])
        _pa_ab = ab_obj.data.attributes.get("v3_lod_protect") or ab_obj.data.attributes.new("v3_lod_protect", "INT", "POINT")
        _pa_ab.data.foreach_set("value", [1] * len(ab_obj.data.vertices))
        ab_zones = {"gearzone_armbandamber": {"base_rgb": tuple(pal.get("armband", (0.85, 0.64, 0.15))), "smoothness": 0.16}}
        outfit_entries.append({"obj": ab_obj, "role": "armband", "base_rgb": tuple(pal.get("armband", (0.85, 0.64, 0.15))), "material_zones": ab_zones})
        outfit_objs.append(ab_obj)

    # Backpacks (Marksman SurvivalPack scaled 1.20x for adult proportions; drop harness to avoid double straps!)
    if "ZSE_Gear_SurvivalPack" in gear_slots and jacket_obj is not None:
        sp_scale = 1.20 if cid == "raider_marksman" else 1.0
        sp_obj, sp_harness, _ = gearkit.fit_survival_pack_to_character(jacket_obj, rig, scale=sp_scale)
        if sp_harness is not None:
            bpy.data.objects.remove(sp_harness, do_unlink=True)
        _seat_pack_behind_carrier_v3(sp_obj, carrier_obj, min_clear=0.0045)
        _v3_decimate_to_tris(sp_obj, 1480)
        outfit_entries.append({"obj": sp_obj, "role": "pack", "base_rgb": tuple(pal.get("pack", (0.24, 0.21, 0.16)))})
        outfit_objs.append(sp_obj)

    if "ZSE_Gear_DetailPack" in gear_slots and jacket_obj is not None:
        dp_obj, _ = gearkit.fit_detail_pack_to_character(carrier_obj or jacket_obj, rig)
        _seat_pack_behind_carrier_v3(dp_obj, carrier_obj, min_clear=0.0065)
        _v3_decimate_to_tris(dp_obj, 1520)
        dp_ys = [v.co.y for v in dp_obj.data.vertices]
        dp_zs = [v.co.z for v in dp_obj.data.vertices]
        print(f"[CHAR V3 PACK] DetailPack y=[{min(dp_ys):.3f}, {max(dp_ys):.3f}] z=[{min(dp_zs):.3f}, {max(dp_zs):.3f}] tris={v3.count_tris(dp_obj)}")
        # Rich slate-umber/khaki contrast so Leader's pack pops crisply behind darker HeavyPlateCarrier
        dp_zones = {
            "gearzone_packcanvas": {"base_rgb": (0.27, 0.22, 0.16)},
            "gearzone_packbedroll": {"base_rgb": (0.31, 0.29, 0.22)},
            "gearzone_packleather": {"base_rgb": (0.18, 0.12, 0.075)},
        }
        outfit_entries.append({"obj": dp_obj, "role": "pack", "base_rgb": (0.27, 0.22, 0.16), "material_zones": dp_zones})
        outfit_objs.append(dp_obj)

    # Chest flashlight (Scout, Breacher, Marksman — Leader uses integrated FASTHelmet rail light!)
    if "ZSE_Gear_ChestFlashlight" in gear_slots:
        fl_obj, fl_lamp, fl_lens_pos = gearkit.fit_chest_flashlight_to_character(carrier_obj or jacket_obj, rig, side="Left")
        fl_lens_pos = _reposition_chest_flashlight_to_front_v3(fl_obj, fl_lamp, carrier_obj, jacket_obj, rig, side="Left")
        _v3_decimate_to_tris(fl_obj, 380)
        # Ensure emissive lamp disc always sits cleanly in front of decimated bezel lip
        if fl_lamp is not None and len(fl_lamp.data.vertices) > 0 and len(fl_obj.data.vertices) > 0:
            fl_min_y = min(v.co.y for v in fl_obj.data.vertices)
            lp_min_y = min(v.co.y for v in fl_lamp.data.vertices)
            if lp_min_y > fl_min_y - 0.0015:
                nudge = (fl_min_y - 0.0020) - lp_min_y
                for v in fl_lamp.data.vertices:
                    v.co.y += nudge
                fl_lamp.data.update()
                fl_lens_pos = Vector((fl_lens_pos.x, min(v.co.y for v in fl_lamp.data.vertices) - 0.001, fl_lens_pos.z))
                print(f"[CHAR V3 FLASH] Nudged emissive lamp lens {nudge*1000:.1f}mm past bezel rim -> y={fl_lens_pos.y:.3f}")
        outfit_entries.append({"obj": fl_obj, "role": "flashlight", "base_rgb": tuple(pal.get("flashlight", (0.18, 0.20, 0.22)))})
        outfit_objs.append(fl_obj)
        if fl_lamp is not None:
            lamp_objs.append(fl_lamp)
        flashlight_bone = "mixamorig:Spine2"
        lens_front_pos = fl_lens_pos

    # 6. Dynamic LOD0 triangle budget guard (0% front-face decimation, preserve hero gear!)
    lod0_lo, lod0_hi = spec["lodBudgets"]["LOD0"]
    extra_tris = (
        (v3.count_tris(hair_obj) if hair_obj else 0)
        + (v3.count_tris(brows_obj) if brows_obj else 0)
        + (v3.count_tris(lashes_obj) if lashes_obj else 0)
        + (v3.count_tris(beard_obj) if beard_obj else 0)
        + sum(v3.count_tris(o) for o in lens_objs)
        + sum(v3.count_tris(o) for o in lamp_objs)
        + 384
    )
    outfit_tris = sum(v3.count_tris(o) for o in outfit_objs)
    head_budget = max(4600, min(6800, int((lod0_lo + lod0_hi) * 0.48) - outfit_tris - extra_tris))
    _v3_optimize_zombie_skin_tris(head_obj, rig, target_head_tris=head_budget, keep_bare_body=True)

    # Trim oversized non-hero garment/pack pieces cleanly ONLY if total LOD0 still exceeds lod0_hi - 180
    total_est = v3.count_tris(head_obj) + outfit_tris + extra_tris
    if total_est > lod0_hi - 180:
        excess = total_est - (lod0_hi - 350)
        protect_roles = {"armband", "flashlight", "halfmask", "gasmask", "fasthelmet", "balaclava", "holster", "plate_carrier"}
        candidates = sorted(
            [e for e in outfit_entries if e["role"] not in protect_roles],
            key=lambda e: -v3.count_tris(e["obj"]),
        )
        for ent in candidates:
            if excess <= 0:
                break
            big_o = ent["obj"]
            cur_b = v3.count_tris(big_o)
            floor_b = 880 if ent["role"] in ("jacket", "pants", "plate_carrier", "pack") else 460
            if cur_b > floor_b:
                trim_to = max(floor_b, cur_b - excess)
                after = _v3_decimate_to_tris(big_o, trim_to)
                excess -= (cur_b - after)
                gearkit.bind_multi_bone_weights(big_o, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    print(
        f"[CHAR V3 BUDGET] {short}: head={v3.count_tris(head_obj)} outfit={sum(v3.count_tris(o) for o in outfit_objs)} "
        f"extra={extra_tris} total={v3.count_tris(head_obj) + sum(v3.count_tris(o) for o in outfit_objs) + extra_tris} "
        f"(budget {lod0_lo}-{lod0_hi}) | pieces={[(e['role'], v3.count_tris(e['obj'])) for e in outfit_entries]}"
    )

    # 7. Bake Set A (Head) + Set B (Outfit Atlas w/ raider_weathering!) + optional Hair Atlas
    # Safeguard against Blender 5.0.1 OIIO ustring crash when UVMap.active_render is False after decimation
    _orig_atlas_pass = baker._bake_atlas_pass
    def _safe_atlas_pass(entries_data, bake_type, size, samples, mode_label, **kw):
        for _ed in entries_data:
            _uvm = _ed["obj"].data.uv_layers.get("UVMap")
            if _uvm is not None:
                _uvm.active_render = True
        return _orig_atlas_pass(entries_data, bake_type, size, samples, mode_label, **kw)
    baker._bake_atlas_pass = _safe_atlas_pass
    try:
        seed_hash = sum(ord(ch) * (i + 5) for i, ch in enumerate(short))
        baker.ensure_shared_character_detail_normals(tex_dir, size=256)
        head_maps = baker.bake_character_head_skin_set_v3(
            head_obj,
            rig,
            tex_dir,
            skin_asset_stem=spec["mpfbSkin"],
            prefix=tex_cfg["headPrefix"],
            albedo_size=int(tex_cfg["headAlbedoSize"]),
            map_size=int(tex_cfg["headMapSize"]),
            beard_stubble_strength=float(rstyle.get("stubbleStrength", 0.0)),
            weathering_strength=float(rstyle.get("weatheringStrength", 0.40)),
            zombie_preset=None,
            ao_samples=14,
            normal_samples=8,
        )

        outfit_maps = baker.bake_character_outfit_atlas_v3(
            outfit_entries,
            tex_dir,
            prefix=tex_cfg["outfitPrefix"],
            albedo_size=int(tex_cfg["outfitAlbedoSize"]),
            map_size=int(tex_cfg["outfitMapSize"]),
            zone_mask_size=int(tex_cfg["zoneMaskSize"]),
            ao_samples=12,
            normal_samples=6,
            raider_weathering={
                "grimeStrength": float(rstyle.get("grimeStrength", 0.36)),
                "scuffStrength": float(rstyle.get("scuffStrength", 0.32)),
                "bloodSplatter": float(rstyle.get("bloodSplatter", 0.0)),
                "seed": seed_hash,
            },
        )
    finally:
        baker._bake_atlas_pass = _orig_atlas_pass

    hair_dict = {}
    if hair_obj is not None:
        hair_dict["hair"] = {"obj": hair_obj, "asset_dir": hair_dir, "tint": tuple(rstyle.get("hairTint") or (0.16, 0.11, 0.08))}
    if brows_obj is not None:
        hair_dict["eyebrows"] = {"obj": brows_obj, "asset_dir": brows_dir, "tint": tuple(rstyle.get("browTint") or (0.13, 0.09, 0.07))}
    if lashes_obj is not None:
        hair_dict["eyelashes"] = {"obj": lashes_obj, "asset_dir": lashes_dir, "tint": (0.065, 0.05, 0.045)}
    if beard_obj is not None:
        b_mask = baker.compute_beard_boundary_fade_mask(
            beard_obj, size=int(tex_cfg["hairAtlasSize"]) // 2, fade_dist_m=0.014
        )
        hair_dict["beard"] = {
            "obj": beard_obj,
            "asset_dir": beard_dir,
            "tint": tuple(rstyle.get("beardTint") or (0.19, 0.16, 0.13)),
            "boundary_mask": b_mask,
        }

    hair_maps = None
    if hair_dict:
        hair_maps = baker.bake_character_hair_atlas_v3(
            hair_dict,
            tex_dir,
            prefix=tex_cfg["hairPrefix"],
            size=int(tex_cfg["hairAtlasSize"]),
        )

    # Shared 0-extra-tex Raider eye texture (never overwrite Viktor's existing file!)
    eye_path = os.path.join(tex_dir, "T_Char_Eye_Viktor_Albedo.png")
    if not os.path.isfile(eye_path):
        baker.generate_eye_texture_v3(eye_path, size=512, iris_rgb=(0.28, 0.33, 0.24), zombie_mode=False)

    # 8. Exact canonical Unity material slots matching CharacterOverhaulBuilder.cs
    mat_head = _build_v3_preview_material(
        f"Mat_Char_V3_{short}_Head", head_maps["albedo"], head_maps["normal"], head_maps["maskMap"], is_skin=True
    )
    mat_outfit = _build_v3_preview_material(
        f"Mat_Char_V3_{short}_Outfit", outfit_maps["albedo"], outfit_maps["normal"], outfit_maps["maskMap"]
    )
    mat_hair = (
        _build_v3_preview_material(f"Mat_Char_V3_{short}_Hair", hair_maps["albedo"], is_hair=True, alpha_cutoff=0.22)
        if hair_maps is not None
        else None
    )
    mat_eye = _build_v3_preview_material("Mat_Char_V3_Raider_Eye", eye_path, is_eye=True)
    mat_lens = _build_v3_solid_material(
        "Mat_Char_V3_RaiderLens",
        (0.08, 0.11, 0.14),
        metallic=0.22,
        roughness=0.09,
        alpha=0.54,
        is_transparent=True,
        coat_weight=0.65,
    )
    mat_lamp = _build_v3_solid_material(
        "Mat_Char_LampEmissive",
        (1.0, 0.90, 0.68),
        metallic=0.0,
        roughness=0.08,
        emission=(1.0, 0.88, 0.62),
        emission_strength=8.5,
    )

    assign_mat(head_obj, mat_head)
    eye_objs = v3.build_eyeballs_v3(rig, mat_eye=mat_eye, radius=0.0124, y_offset=-0.0028)
    for ho in (hair_obj, brows_obj, lashes_obj, beard_obj):
        if ho is not None and mat_hair is not None:
            assign_mat(ho, mat_hair)
    for oo in outfit_objs:
        assign_mat(oo, mat_outfit)
    for lo in lens_objs:
        assign_mat(lo, mat_lens)
        v3.ensure_canonical_uvmap(lo)
    for lmp in lamp_objs:
        assign_mat(lmp, mat_lamp)
        v3.ensure_canonical_uvmap(lmp)

    # 9. Join L0 (Head+WristBridge + Eyes + optional Hair/Brows/Lashes/Beard) & add BlendShapes
    l0_dict = {"head": head_obj, "eyes": eye_objs}
    if lashes_obj is not None:
        l0_dict["lashes"] = lashes_obj
    if brows_obj is not None:
        l0_dict["brows"] = brows_obj
    if beard_obj is not None:
        l0_dict["beard"] = beard_obj
    if hair_obj is not None:
        l0_dict["hair"] = hair_obj

    l0_obj, part_ranges = v3.join_l0_parts_with_ranges(l0_dict, rig, name=f"L0_{short}_HeadBody_LOD0")
    v3.add_facial_blendshapes_v3(
        l0_obj,
        rig,
        body_ref=body_ref,
        part_ranges=part_ranges,
        include_blink=("Blink" in blend_reqs),
        include_brow_angry=("BrowAngry" in blend_reqs),
        include_jaw_open=False,
        include_compressed_hair=False,
    )

    # Join Outfit + GearKit into clean L1_{short}_OutfitGear_LOD0
    for oo in outfit_objs:
        for m in list(oo.modifiers):
            if m.type == "ARMATURE":
                oo.modifiers.remove(m)
        oo.parent = None
        v3.ensure_canonical_uvmap(oo)
    l1_outfit = join_objects(outfit_objs, f"L1_{short}_OutfitGear_LOD0")
    clean_bone_only_vgroups(l1_outfit)
    l1_outfit.parent = rig
    l1_outfit.modifiers.new("Armature", "ARMATURE").object = rig

    lod0_meshes = [l0_obj, l1_outfit]
    detail_keep_objs = []
    if lens_objs:
        for lo in lens_objs:
            for m in list(lo.modifiers):
                if m.type == "ARMATURE":
                    lo.modifiers.remove(m)
            lo.parent = None
            v3.ensure_canonical_uvmap(lo)
        lens_joined = join_objects(lens_objs, f"L2_{short}_RaiderLens_LOD0")
        clean_bone_only_vgroups(lens_joined)
        lens_joined.parent = rig
        lens_joined.modifiers.new("Armature", "ARMATURE").object = rig
        lod0_meshes.append(lens_joined)
        detail_keep_objs.append(lens_joined)

    if lamp_objs:
        for lmp in lamp_objs:
            for m in list(lmp.modifiers):
                if m.type == "ARMATURE":
                    lmp.modifiers.remove(m)
            lmp.parent = None
            v3.ensure_canonical_uvmap(lmp)
        lamp_joined = join_objects(lamp_objs, f"L3_{short}_LampEmissive_LOD0")
        clean_bone_only_vgroups(lamp_joined)
        lamp_joined.parent = rig
        lamp_joined.modifiers.new("Armature", "ARMATURE").object = rig
        lod0_meshes.append(lamp_joined)
        detail_keep_objs.append(lamp_joined)

    # 10. Generate 3-tier LODs (excluding lashes, glass lenses & emissive lamps from decimation!)
    lod_res = v3.generate_character_lods_v3(
        rig,
        lod0_meshes,
        prefix=rig_stem,
        lod1_target=5500,
        lod2_target=(2600 if cid == "raider_leader" else 2200),
        head_protect_z=neck_cut + 0.02,
        exclude_lod_keywords=("eyelash", "lashes", "teeth", "tongue", "raiderlens", "lampemissive"),
    )
    lod1_obj = lod_res["lod1"]
    lod2_obj = lod_res["lod2"]
    lod_stats = lod_res["stats"]

    # Append crisp undecimated glass/lamp meshes onto LOD1/LOD2 so lenses & flashlight glow stay intact
    if detail_keep_objs:
        lod1_obj = _append_undecimated_detail_to_lod(lod1_obj, detail_keep_objs, rig, bone_limit=4)
        lod2_obj = _append_undecimated_detail_to_lod(lod2_obj, detail_keep_objs, rig, bone_limit=2)
        lod_stats["LOD1"] = v3.count_tris(lod1_obj)
        lod_stats["LOD2"] = v3.count_tris(lod2_obj)

    # 11. Exact Unity-axis-calibrated anchors (Hand_R, Hand_L, MuzzleAnchor, WeaponTipAnchor, Anchor_Flashlight)
    anchors = _build_raider_anchors(
        rig,
        flashlight_bone=flashlight_bone,
        lens_front_pos=lens_front_pos,
        include_weapon_tip=(cid == "raider_breacher"),
    )

    bpy.data.objects.remove(body_ref, do_unlink=True)

    # 12. Optional single-Raider LookDev check sheet
    if preview_dir:
        import char_v3_lookdev as lookdev
        lod1_obj.hide_render = True
        lod2_obj.hide_render = True
        lookdev.render_character_lookdev_sheet(
            preview_dir,
            prefix=short,
            char_height=target_h,
            head_z=float(rig.data.bones["mixamorig:LeftEye"].head_local.z),
            beanie_obj=None,
            l0_obj=l0_obj,
            lod0_objs=lod0_meshes,
            lod1_obj=lod1_obj,
            lod2_obj=lod2_obj,
            samples=24,
            save_individual=False,
        )

    # 13. Export strictly via Single-Owner _export_v2_character_fbx!
    export_meshes = lod0_meshes + [lod1_obj, lod2_obj]
    fbx_path = os.path.join(out_dir, fbx_name)
    _export_v2_character_fbx(fbx_path, rig, export_meshes, anchors)
    file_kb = os.path.getsize(fbx_path) / 1024.0
    print(
        f"[ZSE BLENDER FBX] Exported {fbx_path} ({file_kb:.1f} KB) | "
        f"LOD0={lod_stats['LOD0']} (budget {lod0_lo}-{lod0_hi}) | "
        f"LOD1={lod_stats['LOD1']} | LOD2={lod_stats['LOD2']} | "
        f"BlendShapes={[kb.name for kb in l0_obj.data.shape_keys.key_blocks] if l0_obj.data.shape_keys else []} | "
        f"Materials={sorted({m.name for o in export_meshes for m in o.data.materials if m})}"
    )
    return lod_stats


def main():
    repo_root = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=os.path.join(repo_root, "Assets", "_Project", "Art", "Models", "CharactersAndWeapons"))
    parser.add_argument("--tex", default=os.path.join(repo_root, "Assets", "_Project", "Art", "Textures", "Characters"))
    parser.add_argument("--preview", default="")
    parser.add_argument(
        "--only",
        default="survivor",
        choices=[
            "survivor",
            "walker_male_a", "walker_female_a", "walker_male_b",
            "runner_male", "runner_female",
            "howler", "riot", "crawler", "bruiser",
            "scout", "breacher", "marksman", "leader",
            "zombies_v3", "zombies_no_gear", "raiders", "raiders_v3", "all",
        ],
    )
    args = parser.parse_args(argv)

    preview_dir = args.preview if args.preview else None
    if args.only in ("survivor", "all"):
        build_survivor_hub_rigged(args.out, args.tex, preview_dir)

    zombie_no_gear_ids = [
        "walker_male_a", "walker_female_a", "walker_male_b",
        "runner_male", "runner_female",
        "howler", "crawler",
    ]
    zombie_gear_ids = ["riot", "bruiser"]
    for zid in zombie_no_gear_ids + zombie_gear_ids:
        run_it = (
            args.only == zid
            or args.only in ("zombies_v3", "all")
            or (args.only == "zombies_no_gear" and zid in zombie_no_gear_ids)
        )
        if run_it:
            build_zombie_v3_from_manifest(zid, args.out, args.tex, preview_dir)

    raider_ids = ["scout", "breacher", "marksman", "leader"]
    for rid in raider_ids:
        if args.only == rid or args.only in ("raiders_v3", "raiders", "all"):
            build_raider_v3_from_manifest(rid, args.out, args.tex, preview_dir)


if __name__ == "__main__":
    main()
