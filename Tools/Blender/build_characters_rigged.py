"""
ZSE Rigged & Animated Hero Character Pipeline (Blender 5.0 + MPFB 2.0 CC0)
Builds anatomically grounded, Clean-Gritty Stylized PBR Unity-Humanoid characters
facing -Y in Blender (-> native +Z forward in Unity, ZERO 180-degree hack!):
  - Phase 2A: Char_Survivor_Hub.fbx  (1.80m layered L0..L4 Viktor + weapon anchors + Idle_Alert)
  - Phase 2B: Char_Zombie_Walker.fbx & Char_Zombie_Runner.fbx (added on same rig)

First-person weapon viewmodels (WP_Crowbar_Hero.fbx, WP_Pistol9mm_Hero.fbx) remain untouched
in build_characters_and_weapons.py.

Run via:
  blender --background --python Tools/Blender/build_characters_rigged.py -- \
      --out Assets/_Project/Art/Models/CharactersAndWeapons \
      --tex Assets/_Project/Art/Textures/Characters \
      --preview Docs/Art/Characters/Previews \
      --only survivor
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

from char_skin_baker import (
    create_normalized_mpfb_human,
    get_viktor_macro,
    remove_helper_geometry,
)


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


def apply_cylindrical_uv(obj, center_xy=(0.0, 0.0), scale_u=2.0, scale_v=2.2):
    """Clean cylindrical UV ideal for knit beanie, neck gaiter, sleeves, and rolled bedroll."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    uv_layer = get_or_create_uv_layer(bm, "UVMap")
    cx, cy = center_xy
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            ang = math.atan2(co.y - cy, co.x - cx)
            u = (ang / (2.0 * math.pi) + 0.5) * scale_u
            v = co.z * scale_v
            loop[uv_layer].uv = (u, v)
    bm.to_mesh(obj.data)
    bm.free()


# ---------------------------------------------------------------------------
# Mesh / Geometry Helpers (Shared by Character-Pipeline v2 Modules)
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


def decimate_mesh(obj, ratio=0.55):
    if ratio >= 0.99:
        return
    mod = obj.modifiers.new("Decimate", "DECIMATE")
    mod.decimate_type = "COLLAPSE"
    mod.ratio = ratio
    mod.use_collapse_triangulate = False
    apply_all_modifiers(obj)


def smooth_mesh(obj, iterations=4, factor=0.5):
    mod = obj.modifiers.new("Smooth", "SMOOTH")
    mod.iterations = iterations
    mod.factor = factor
    apply_all_modifiers(obj)


def add_solidify_rim(obj, thickness=0.004, offset=1.0):
    mod = obj.modifiers.new("Solidify", "SOLIDIFY")
    mod.thickness = thickness
    mod.offset = offset
    mod.use_rim = True
    mod.use_rim_only = False
    apply_all_modifiers(obj)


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


def make_lofted_tube(name, rings, closed_ends=True, mat=None, uv_scale=2.5):
    """
    Creates an organic lofted quad mesh from a list of rings:
      rings = [ [Vector, Vector, ...], ... ] (same vertex count per ring)
    """
    bm = bmesh.new()
    n_rings = len(rings)
    n_seg = len(rings[0])
    vert_rings = []
    for r in rings:
        vert_rings.append([bm.verts.new(Vector(p)) for p in r])

    for i in range(n_rings - 1):
        r0 = vert_rings[i]
        r1 = vert_rings[i + 1]
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))

    if closed_ends:
        bm.faces.new(list(reversed(vert_rings[0])))
        bm.faces.new(list(vert_rings[-1]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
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
# Survivor Part Builders (L0..L4 + Modular Weapon Attachments)
# ---------------------------------------------------------------------------

def build_eyeballs_and_brows(rig, body_ref, mat_eye, mat_brow):
    """Creates realistic 3D UV-mapped eyeballs at LeftEye/RightEye bones (eyebrows painted crisply on 2K skin)."""
    parts = []
    for side, bname in (("L", "mixamorig:LeftEye"), ("R", "mixamorig:RightEye")):
        bone = rig.data.bones[bname]
        center = Vector(bone.head_local)
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=18, v_segments=12, radius=0.0122)
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "X"), verts=bm.verts)
        uv_layer = get_or_create_uv_layer(bm, "UVMap")
        for f in bm.faces:
            for l in f.loops:
                p = l.vert.co
                # Front pole points toward -Y; map front hemisphere cleanly onto iris texture centered at (0.5, 0.5)
                if p.y <= 0.001:
                    u = 0.5 + (p.x / 0.0122) * 0.48
                    v = 0.5 + (p.z / 0.0122) * 0.48
                else:
                    u, v = 0.05, 0.05  # back of eyeball -> sclera
                l[uv_layer].uv = (u, v)
        # Position slightly forward so iris fills the eyelid aperture naturally
        bmesh.ops.translate(bm, vec=center + Vector((0.0, -0.0030, 0.0)), verts=bm.verts)
        mesh = bpy.data.meshes.new(f"Eye_{side}_Mesh")
        bm.to_mesh(mesh)
        bm.free()
        eye_obj = bpy.data.objects.new(f"Eye_{side}", mesh)
        bpy.context.collection.objects.link(eye_obj)
        set_smooth(eye_obj, True)
        assign_mat(eye_obj, mat_eye)
        vg = eye_obj.vertex_groups.new(name=bname)
        vg.add([v.index for v in eye_obj.data.vertices], 1.0, "REPLACE")
        parts.append(eye_obj)

    return parts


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
# Cycles Multi-Angle Preview Renderer (Visual Quality Gate!)
# ---------------------------------------------------------------------------

def render_preview_views(out_dir, prefix, pose_frame=1, char_height=1.80, head_z=None):
    """Renders 5 clean studio Cycles PNGs (Front, Side, Back, 3/4, Face Close-Up) scaled to char_height."""
    out_dir = os.path.abspath(out_dir)
    os.makedirs(out_dir, exist_ok=True)
    scene = bpy.context.scene
    scene.frame_set(pose_frame)
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 36
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 960
    scene.render.resolution_y = 1200
    scene.render.image_settings.file_format = "PNG"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"

    # Neutral mid-cool studio grey world so dark clothes read clearly
    world = bpy.data.worlds.new("PreviewWorld")
    scene.world = world
    wnt = world.node_tree
    bg = wnt.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.10, 0.115, 0.135, 1.0)
        bg.inputs["Strength"].default_value = 0.85

    # Studio 3-point lighting (warm key, cool fill, crisp rim, subtle ground bounce)
    temp_objs = []

    def add_area_light(name, loc, target, energy, size, color):
        ldata = bpy.data.lights.new(name=name, type="AREA")
        ldata.energy = energy
        ldata.size = size
        ldata.color = color
        lobj = bpy.data.objects.new(name, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(loc)
        direction = Vector(target) - Vector(loc)
        lobj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        temp_objs.append(lobj)

    add_area_light("KeyLight", (1.6, -2.2, 2.3), (0.0, 0.0, 1.05), energy=210.0, size=1.4, color=(1.0, 0.94, 0.86))
    add_area_light("FillLight", (-2.0, -1.8, 1.3), (0.0, 0.0, 0.95), energy=95.0, size=1.8, color=(0.78, 0.87, 1.0))
    add_area_light("RimLight", (-1.1, 2.1, 2.2), (0.0, 0.0, 1.15), energy=180.0, size=1.2, color=(0.86, 0.92, 1.0))
    add_area_light("UnderFill", (0.2, -1.6, 0.35), (0.0, 0.0, 0.55), energy=45.0, size=1.2, color=(0.85, 0.90, 0.98))

    # Subtle matte studio floor disc for contact shadow
    bm = bmesh.new()
    bmesh.ops.create_circle(bm, cap_ends=True, radius=2.2, segments=32)
    fmesh = bpy.data.meshes.new("StudioFloor_Mesh")
    bm.to_mesh(fmesh)
    bm.free()
    floor = bpy.data.objects.new("StudioFloor", fmesh)
    bpy.context.collection.objects.link(floor)
    fmat = bpy.data.materials.new("StudioFloorMat")
    fmat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.14, 0.155, 0.175, 1.0)
    fmat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.85
    floor.data.materials.append(fmat)
    temp_objs.append(floor)

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    scene.camera = cam_obj
    temp_objs.append(cam_obj)

    scale_h = max(0.75, char_height / 1.80)
    mid_z = 0.52 * char_height
    dist = 2.75 * max(0.92, scale_h * 1.04)
    hz = head_z if head_z is not None else (0.905 * char_height)
    views = [
        ("Front", (0.0, -dist, mid_z + 0.02), (0.0, 0.0, mid_z), 50.0, (900, 1200)),
        ("Side", (-dist, -0.05, mid_z + 0.02), (0.0, 0.03, mid_z), 50.0, (900, 1200)),
        ("Back", (0.35 * scale_h, dist * 0.93, mid_z + 0.14), (0.0, 0.08, mid_z + 0.08), 50.0, (900, 1200)),
        ("ThreeQuarter", (1.65 * max(0.92, scale_h), -2.25 * max(0.92, scale_h), mid_z + 0.06), (0.0, 0.0, mid_z), 50.0, (900, 1200)),
        ("HeadCloseup", (0.22, -0.82, hz + 0.03), (0.0, -0.02, hz), 62.0, (900, 900)),
    ]

    rendered = []
    for vname, loc, target, lens, (rx, ry) in views:
        scene.render.resolution_x = rx
        scene.render.resolution_y = ry
        cam_data.lens = lens
        cam_obj.location = Vector(loc)
        cam_obj.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        out_p = os.path.join(out_dir, f"{prefix}_{vname}.png")
        scene.render.filepath = out_p
        bpy.ops.render.render(write_still=True)
        rendered.append(out_p)
        print(f"[PREVIEW RENDER] {out_p}")

    # Clean up temporary preview lights/floor/camera before FBX export!
    for o in temp_objs:
        bpy.data.objects.remove(o, do_unlink=True)
    return rendered


# ---------------------------------------------------------------------------
# Character-Pipeline v2 FBX Exporters (Single-Owner for All 5 Characters)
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
    dec = obj.modifiers.new("V3_BudgetDecimate", "DECIMATE")
    dec.decimate_type = "COLLAPSE"
    dec.ratio = ratio
    dec.delimit = {"MATERIAL"}
    dec.use_collapse_triangulate = False
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=dec.name)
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
    Trims non-visible interior/back-of-head/lower-neck polygons while keeping the
    ENTIRE front face, sealed collarbone/V-neck chest skin, and crown dome at 0% decimation!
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
        return cur_tris

    # Protect 100% of front face, crown dome (prevents spikes through beanie/hair!), and narrow front V-neck strip
    vg_dec = head_obj.vertex_groups.get("_V3_NonFace") or head_obj.vertex_groups.new(name="_V3_NonFace")
    nonface = []
    face_prot = []
    for v in head_obj.data.vertices:
        p = v.co
        is_front_face = (
            p.y < eye_y + 0.058
            and p.z >= eye_z - 0.125
            and p.z <= eye_z + 0.068
            and abs(p.x) <= 0.095
        )
        is_crown_dome = (p.z >= eye_z + 0.072 and p.y < eye_y + 0.065)
        is_front_neck = (p.y < eye_y + 0.048 and p.z >= 1.36 and p.z < eye_z - 0.120 and abs(p.x) <= 0.078)
        if is_front_face or is_crown_dome or is_front_neck:
            face_prot.append(v.index)
        else:
            nonface.append(v.index)

    if not nonface:
        head_obj.vertex_groups.remove(vg_dec)
        return cur_tris

    vg_dec.add(nonface, 1.0, "REPLACE")
    if face_prot:
        vg_dec.add(face_prot, 0.0, "REPLACE")

    nonface_set = set(nonface)
    nonface_tris = sum(
        max(0, len(p.vertices) - 2)
        for p in head_obj.data.polygons
        if any(vi in nonface_set for vi in p.vertices)
    )
    face_tris = max(1, cur_tris - nonface_tris)
    desired_nonface = max(650, target_tris - face_tris)
    nf_ratio = max(0.32, min(0.95, float(desired_nonface) / max(1.0, float(nonface_tris))))

    dec = head_obj.modifiers.new("V3_BackHeadDecimate", "DECIMATE")
    dec.decimate_type = "COLLAPSE"
    dec.ratio = nf_ratio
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
    print(f"[CHAR V3] Head optimized (0% front-face/crown decimation!): {cur_tris} -> {final_tris} tris (protected={len(face_prot)} verts)")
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
            if (c - wrist_p).length < 0.14 and (c - wrist_p).dot(up_arm) > forearm_offset:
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
    beard_asset = spec.get("mpfbBeard") or "grinsegold_beard_sigmund_wip"
    beard_obj, beard_dir = v3.load_mpfb_mhclo_v3(body_ref, "clothes", beard_asset, "Clothes")

    # Extract masked head skin (sealed V-neck chest down to 1.36m, 0% front-face decimation!), THEN strip helpers
    head_obj = v3.extract_masked_head_and_hands_v3(
        body_ref, rig, name="L0_HeadSkin", min_z_fallback=1.36, keep_hands=False
    )
    v3.remove_helper_geometry_v3(body_ref)
    _v3_optimize_hidden_head_tris(head_obj, rig, target_tris=5950)

    # Split jacket + collar only (discard casualsuit05 pants since Viktor wears cortu_cargo_pants!)
    jacket_outer, collar_shirt = v3.split_casualsuit05_jacket_only(suit_obj, collar_clearance=0.004, rig=rig)
    gearkit.bind_multi_bone_weights(jacket_outer, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    gearkit.bind_multi_bone_weights(collar_shirt, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    # Trim upper glove cuffs cleanly inside jacket sleeves BEFORE decimation (0% wrist clipping!)
    _v3_trim_glove_cuffs(gloves_obj, rig, forearm_offset=0.015)

    # 3. Fit curated GearKit assets onto jacket/body (0% lapel/strap clipping!)
    pack_obj, harness_obj, pack_bounds = gearkit.fit_survival_pack_to_character(jacket_outer, rig)
    beanie_obj = gearkit.fit_beanie_to_character(body_ref, rig)
    patches_obj = gearkit.fit_coop_patches_to_character(jacket_outer, rig)

    # 4. Budget-tuned LOD0 decimation (0% front-face decimation, delimit MATERIAL!) -> 14,000-19,000 tris total
    _v3_decimate_to_tris(jacket_outer, 1680, delimit_uv=False)
    _v3_decimate_to_tris(collar_shirt, 520, delimit_uv=False)
    _v3_decimate_to_tris(boots_obj, 900, delimit_uv=False)
    _v3_decimate_to_tris(gloves_obj, 880, delimit_uv=False)
    _v3_decimate_to_tris(pack_obj, 2220, delimit_uv=False)
    _v3_decimate_to_tris(harness_obj, 840, delimit_uv=False)
    _v3_decimate_to_tris(beanie_obj, 1180, delimit_uv=False)
    _v3_decimate_to_tris(patches_obj, 480, delimit_uv=False)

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


def _build_and_export_v2_character(assembly_fn, fbx_name, preview_prefix, out_dir, tex_dir, preview_dir=None):
    bcr_mod = sys.modules[__name__]
    res = assembly_fn(bcr_mod, tex_dir)
    rig = res["rig"]
    meshes = res["meshes"]
    anchors = res.get("anchors", [])
    total_tris = res["total_tris"]

    if preview_dir:
        render_preview_views(
            preview_dir,
            preview_prefix,
            pose_frame=1,
            char_height=res.get("char_height", 1.80),
            head_z=res.get("head_z", None),
        )

    fbx_path = os.path.join(out_dir, fbx_name)
    _export_v2_character_fbx(fbx_path, rig, meshes, anchors)
    file_kb = os.path.getsize(fbx_path) / 1024.0
    print(f"[ZSE BLENDER FBX] Exported {fbx_path} ({file_kb:.1f} KB, total_tris={total_tris})")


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
            "survivor", "walker", "runner", "howler", "riot", "crawler", "bruiser",
            "scout", "breacher", "marksman", "leader",
            "zombies", "zombies_new", "raiders", "phase2b", "all",
        ],
    )
    args = parser.parse_args(argv)

    preview_dir = args.preview if args.preview else None
    if args.only in ("survivor", "all"):
        build_survivor_hub_rigged(args.out, args.tex, preview_dir)

    if args.only in ("walker", "zombies", "phase2b", "all"):
        import char_v2_zombies as zv2
        _build_and_export_v2_character(
            zv2.build_zombie_walker_v2_assembly, "Char_Zombie_Walker.fbx", "Preview_Zombie_Walker",
            args.out, args.tex, preview_dir,
        )
    if args.only in ("runner", "zombies", "phase2b", "all"):
        import char_v2_zombies as zv2
        _build_and_export_v2_character(
            zv2.build_zombie_runner_v2_assembly, "Char_Zombie_Runner.fbx", "Preview_Zombie_Runner",
            args.out, args.tex, preview_dir,
        )
    if args.only in ("howler", "zombies_new", "zombies", "phase2b", "all"):
        import char_v2_zombies as zv2
        _build_and_export_v2_character(
            zv2.build_zombie_howler_v2_assembly, "Char_Zombie_Howler.fbx", "Preview_Zombie_Howler",
            args.out, args.tex, preview_dir,
        )
    if args.only in ("riot", "zombies_new", "zombies", "phase2b", "all"):
        import char_v2_zombies as zv2
        _build_and_export_v2_character(
            zv2.build_zombie_riot_v2_assembly, "Char_Zombie_Riot.fbx", "Preview_Zombie_Riot",
            args.out, args.tex, preview_dir,
        )
    if args.only in ("crawler", "zombies_new", "zombies", "phase2b", "all"):
        import char_v2_zombies as zv2
        _build_and_export_v2_character(
            zv2.build_zombie_crawler_v2_assembly, "Char_Zombie_Crawler.fbx", "Preview_Zombie_Crawler",
            args.out, args.tex, preview_dir,
        )
    if args.only in ("bruiser", "zombies_new", "zombies", "phase2b", "all"):
        import char_v2_zombies as zv2
        _build_and_export_v2_character(
            zv2.build_zombie_bruiser_v2_assembly, "Char_Zombie_Bruiser.fbx", "Preview_Zombie_Bruiser",
            args.out, args.tex, preview_dir,
        )
    if args.only in ("scout", "raiders", "phase2b", "all"):
        import char_v2_raiders as rv2
        _build_and_export_v2_character(
            rv2.build_raider_scout_v2_assembly, "Char_Raider_Scout.fbx", "Preview_Raider_Scout",
            args.out, args.tex, preview_dir,
        )
    if args.only in ("breacher", "raiders", "phase2b", "all"):
        import char_v2_raiders as rv2
        _build_and_export_v2_character(
            rv2.build_raider_breacher_v2_assembly, "Char_Raider_Breacher.fbx", "Preview_Raider_Breacher",
            args.out, args.tex, preview_dir,
        )
    if args.only in ("marksman", "raiders", "phase2b", "all"):
        import char_v2_raiders as rv2
        _build_and_export_v2_character(
            rv2.build_raider_marksman_v2_assembly, "Char_Raider_Marksman.fbx", "Preview_Raider_Marksman",
            args.out, args.tex, preview_dir,
        )
    if args.only in ("leader", "raiders", "phase2b", "all"):
        import char_v2_raiders as rv2
        _build_and_export_v2_character(
            rv2.build_raider_leader_v2_assembly, "Char_Raider_Leader.fbx", "Preview_Raider_Leader",
            args.out, args.tex, preview_dir,
        )


if __name__ == "__main__":
    main()
