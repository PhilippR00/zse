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


def build_survivor_hub_rigged(out_dir, tex_dir, preview_dir=None):
    """
    Builds Pilot Viktor (Char_Survivor_Hub.fbx) on the ZSE 3-Pillar Character-Pipeline v2:
      - Pillar 1: Official MPFB2 CC0 .mhclo clothes/boots/gloves/hair + delete_group body masking,
                  ZERO face decimation, Cycles UV-AO & weathering PBR bake.
      - Pillar 2: Modular CC0 Quaternius Backpack + Plate Carrier + Beanie/Gaiter with
                  Compressed_UnderVest & Compressed_Hair ShapeKeys + Multi-Bone DATA_TRANSFER weights.
      - Pillar 3: Clean A-pose rest mixamo_unity 64-bone rig (native -Y -> Unity +Z; Mixamo provides clips).
    """
    import char_v2_pipeline as v2

    bcr_mod = sys.modules[__name__]
    parts = v2.build_viktor_v2_assembly(bcr_mod, tex_dir)
    rig = parts["rig"]
    l0_obj = parts["l0"]
    l1_obj = parts["l1"]
    l2_obj = parts["l2"]
    l3_obj = parts.get("l3")
    l4_pack = parts["l4_pack"]
    l4_head = parts["l4_head"]
    anc_cb = parts["anc_cb"]
    anc_fa = parts["anc_fa"]
    wp_cb = parts["wp_cb"]
    wp_p9 = parts["wp_p9"]

    export_meshes = [o for o in (l0_obj, l1_obj, l2_obj, l3_obj, l4_pack, l4_head, wp_cb, wp_p9) if o is not None]
    total_tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in export_meshes)

    if preview_dir:
        render_preview_views(preview_dir, "Preview_Survivor_Hub", pose_frame=1)
        l4_head.hide_render = True
        if l0_obj.data.shape_keys and "Compressed_Hair" in l0_obj.data.shape_keys.key_blocks:
            l0_obj.data.shape_keys.key_blocks["Compressed_Hair"].value = 0.0
        render_preview_views(preview_dir, "Preview_Survivor_NoBeanie", pose_frame=1)
        l4_head.hide_render = False

    anchors = [o for o in (anc_cb, anc_fa) if o is not None]
    for hand_anc in ("Anchor_Hand_R", "Anchor_Hand_L"):
        ho = bpy.data.objects.get(hand_anc)
        if ho is not None:
            anchors.append(ho)

    fbx_path = os.path.join(out_dir, "Char_Survivor_Hub.fbx")
    _export_v2_character_fbx(fbx_path, rig, export_meshes, anchors)
    print(f"[ZSE BLENDER FBX] Exported {fbx_path} (total_tris={total_tris})")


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
