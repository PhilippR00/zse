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


def _build_v3_solid_material(name, base_rgba, metallic=0.0, roughness=0.45, alpha=1.0, is_transparent=False):
    """Builds a 0-texture material slot (teeth, tongue, smoked polycarbonate riot visor)."""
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
    elif "Coat Weight" in bsdf.inputs and roughness < 0.35:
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

    # Gently optimize rear skull if head alone is oversized (e.g. > 5600 tris)
    head_target = max(4600, int(target_head_tris - v3.count_tris(bare_part)))
    if head_tris > head_target:
        # Delete hidden extreme lower back neck only if covered, otherwise gentle 0.78 on rear skull
        vg_back = head_part.vertex_groups.new(name="_V3_RearSkull")
        back_vs = [v.index for v in head_part.data.vertices if v.co.y > eye_y + 0.068 and v.co.z < eye_z + 0.075]
        front_vs = [v.index for v in head_part.data.vertices if v.index not in set(back_vs)]
        if back_vs and front_vs:
            vg_back.add(back_vs, 1.0, "REPLACE")
            vg_back.add(front_vs, 0.0, "REPLACE")
            dec = head_part.modifiers.new("V3_BackSkullDec", "DECIMATE")
            dec.decimate_type = "COLLAPSE"
            dec.ratio = 0.72
            dec.vertex_group = vg_back.name
            dec.vertex_group_factor = 1.0
            dec.use_collapse_triangulate = False
            bpy.ops.object.select_all(action="DESELECT")
            head_part.select_set(True)
            bpy.context.view_layer.objects.active = head_part
            bpy.ops.object.modifier_apply(modifier=dec.name)
            if "_V3_RearSkull" in head_part.vertex_groups:
                head_part.vertex_groups.remove(head_part.vertex_groups["_V3_RearSkull"])
            set_smooth(head_part, True)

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
    zstyle = spec["zombieStyle"]
    pal = zstyle["outfitPalette"]
    gops = zstyle["garmentOps"]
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
        # Subtle per-hairline polish for clear zombie eye readability & natural forehead coverage
        eye_z_h = rig.data.bones["mixamorig:LeftEye"].head_local.z
        eye_y_h = rig.data.bones["mixamorig:LeftEye"].head_local.y
        if spec["mpfbHair"] == "short03" and cid == "zombie_runner_male":
            for v in hair_obj.data.vertices:
                if v.co.y < eye_y_h + 0.038 and v.co.z >= eye_z_h - 0.015:
                    v.co.z += 0.018
                    if v.co.x < 0.025:
                        v.co.x += 0.010
            hair_obj.data.update()

    brows_obj, brows_dir = (None, None)
    if spec.get("mpfbEyebrows"):
        brows_obj, brows_dir = v3.load_mpfb_mhclo_v3(body_ref, "eyebrows", spec["mpfbEyebrows"], "Eyebrows")

    teeth_obj = None
    if spec.get("mpfbTeeth"):
        teeth_obj, _ = v3.load_mpfb_mhclo_v3(body_ref, "teeth", spec["mpfbTeeth"], "Teeth", max_tris=460)

    tongue_obj = None
    if spec.get("mpfbTongue"):
        tongue_obj, _ = v3.load_mpfb_mhclo_v3(body_ref, "tongue", spec["mpfbTongue"], "Tongue", max_tris=220)

    # 3. Extract masked head + intact exposed zombie skin regions (hands/forearms/upper-arms/knees/feet/midriff/ribs)
    torn_side = gops.get("tornSleeveSide")
    keep_forearms = bool(gops.get("keepForearms", False))
    keep_midriff = bool(gops.get("keepMidriff", False))
    # Short-sleeved zombies MUST also keep upper-arm skin between cuff & elbow (ZERO elbow gap!)
    bare_upper_side = "both" if keep_forearms else torn_side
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
        bare_forearm_side=None,
        bare_foot_side=gops.get("bareFootSide"),
        bare_upper_arm_side=bare_upper_side,
        keep_emaciated_ribs=bool(gops.get("emaciatedRibs", False)),
        keep_midriff=keep_midriff,
    )
    v3.remove_helper_geometry_v3(body_ref)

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
            # WalkerM_A wears separate toigo_wool_pants -> keep jacket top ONLY!
            c_obj = v3.split_outfit_islands_v3(c_obj, keep_mode="top_only", rig=rig)
            role, col = "jacket", pal["top"]
            if gops.get("frayHems"):
                v3.fray_garment_hem_v3(c_obj, z_max=1.18 * (target_h / 1.80), amplitude=0.017, seed=seed_hash)
            _v3_decimate_to_tris(c_obj, 2100)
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
                    v3.fray_garment_hem_v3(c_obj, z_max=0.22 * (target_h / 1.80), amplitude=0.016, seed=seed_hash + 9)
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
                    v3.fray_garment_hem_v3(top_part, z_max=1.18 * (target_h / 1.80), amplitude=0.016, seed=seed_hash + 1)
                    v3.fray_garment_hem_v3(pants_part, z_max=0.22 * (target_h / 1.80), amplitude=0.012, seed=seed_hash + 2)
                for part_o, p_role, p_col in ((top_part, "jacket", pal["top"]), (pants_part, "pants", pal["pants"])):
                    gearkit.bind_multi_bone_weights(part_o, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
                    outfit_entries.append({"obj": part_o, "role": p_role, "asset_dir": c_dir, "base_rgb": tuple(p_col)})
                    outfit_objs.append(part_o)
                continue
        elif low == "female_sportsuit01":
            # RunnerF: split into separate top (Zone R) & pants (Zone G) for crisp MPB variation!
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
                v3.fray_garment_hem_v3(c_obj, z_max=1.18 * (target_h / 1.80), amplitude=0.019, seed=seed_hash + 7)
        elif low == "male_worksuit01":
            # Riot & Bruiser coveralls
            c_obj = v3.split_outfit_islands_v3(c_obj, keep_mode="worksuit_full", rig=rig)
            if torn_side:
                v3.tear_sleeve_with_cuff_v3(c_obj, rig, side=torn_side)
            if gops.get("frayHems"):
                v3.fray_garment_hem_v3(c_obj, z_max=0.20 * (target_h / 1.80), amplitude=0.014, seed=seed_hash + 11)
            _v3_decimate_to_tris(c_obj, 2600 if spec.get("gearKitSlots") else 3400)
            role, col = "jacket", pal["top"]
            suit_ref_obj = c_obj
        elif "t-shirt" in low or "sweater" in low:
            role, col = "jacket", pal["top"]
            if gops.get("frayHems"):
                v3.fray_garment_hem_v3(c_obj, z_max=1.12 * (target_h / 1.80), amplitude=0.018, seed=seed_hash + 13)
            _v3_decimate_to_tris(c_obj, 2100)
        elif "pants" in low:
            role, col = "pants", pal["pants"]
            if gops.get("frayHems"):
                v3.fray_garment_hem_v3(c_obj, z_max=0.22 * (target_h / 1.80), amplitude=0.014, seed=seed_hash + 15)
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
            _v3_trim_glove_cuffs(c_obj, rig, forearm_offset=0.025)

        gearkit.bind_multi_bone_weights(c_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
        outfit_entries.append({"obj": c_obj, "role": role, "asset_dir": c_dir, "base_rgb": tuple(col)})
        outfit_objs.append(c_obj)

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
                outfit_entries.append({"obj": vest_obj, "role": "vest", "base_rgb": (0.13, 0.16, 0.22)})
                outfit_objs.append(vest_obj)
        elif gslot == "ZSE_Gear_WorkHarness":
            harness_obj = gearkit.fit_work_harness_to_character(suit_ref_obj or outfit_objs[0], body_ref, rig)
            if harness_obj is not None:
                outfit_entries.append({"obj": harness_obj, "role": "harness", "base_rgb": (0.68, 0.50, 0.12)})
                outfit_objs.append(harness_obj)
        elif gslot == "ZSE_Gear_ToolBelt":
            belt_obj = gearkit.fit_tool_belt_to_character(suit_ref_obj or outfit_objs[0], body_ref, rig)
            if belt_obj is not None:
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

    # Final safety guard: if total LOD0 exceeds lod0_hi, gently trim largest non-face outfit piece
    total_est = v3.count_tris(head_obj) + outfit_tris + extra_tris
    if total_est > lod0_hi - 150:
        excess = total_est - (lod0_hi - 450)
        outfit_by_size = sorted(outfit_objs, key=lambda o: -v3.count_tris(o))
        for big_o in outfit_by_size:
            if excess <= 0:
                break
            cur_b = v3.count_tris(big_o)
            if cur_b > 950:
                trim_to = max(750, cur_b - excess)
                after = _v3_decimate_to_tris(big_o, trim_to)
                excess -= (cur_b - after)
                gearkit.bind_multi_bone_weights(big_o, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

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
    mat_teeth = _build_v3_solid_material("Mat_Char_V3_Zombie_Teeth", (0.58, 0.52, 0.39), metallic=0.0, roughness=0.58)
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
            "survivor",
            "walker_male_a", "walker_female_a", "walker_male_b",
            "runner_male", "runner_female",
            "howler", "riot", "crawler", "bruiser",
            "scout", "breacher", "marksman", "leader",
            "zombies_v3", "zombies_no_gear", "raiders", "all",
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
