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
# Mesh / Sculpt / Garment Extraction Helpers
# ---------------------------------------------------------------------------

def duplicate_mesh_obj(src_obj, name):
    new_data = src_obj.data.copy()
    new_data.name = name + "_Mesh"
    obj = bpy.data.objects.new(name, new_data)
    bpy.context.collection.objects.link(obj)
    obj.matrix_world = src_obj.matrix_world.copy()
    return obj


def filter_faces_keep(obj, keep_fn):
    """Deletes all faces where keep_fn(face_center, face_verts) is False, plus orphaned verts."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    to_del = []
    for f in bm.faces:
        c = f.calc_center_median()
        if not keep_fn(c, f):
            to_del.append(f)
    if to_del:
        bmesh.ops.delete(bm, geom=to_del, context="FACES")
    orphan = [v for v in bm.verts if len(v.link_faces) == 0]
    if orphan:
        bmesh.ops.delete(bm, geom=orphan, context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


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
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segments, affect="EDGES", clamp_overlap=True)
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


def make_conformed_patch(
    name,
    target_obj,
    u_range,
    z_range,
    is_front=True,
    nx=8,
    nz=8,
    offset=0.006,
    thickness=0.012,
    taper_top=0.0,
    bevel_corners=True,
    mat=None,
    uv_scale=3.0,
):
    """
    Builds a curved grid sampled directly from target_obj's front/back surface envelope,
    then gently conformed via NEAREST_SURFACEPOINT Shrinkwrap (ZERO projection spikes!).
    """
    # Build fast lookup of target vertices within the patch's rough bounding box
    t_verts = [
        v.co
        for v in target_obj.data.vertices
        if (u_range[0] - 0.06 <= v.co.x <= u_range[1] + 0.06)
        and (z_range[0] - 0.06 <= v.co.z <= z_range[1] + 0.06)
    ]

    def sample_y(qx, qz):
        best_y = -0.14 if is_front else 0.14
        best_d2 = 1e9
        for p in t_verts:
            if is_front and p.y > 0.02:
                continue
            if (not is_front) and p.y < -0.02:
                continue
            d2 = (p.x - qx) ** 2 + (p.z - qz) ** 2
            if d2 < best_d2:
                best_d2 = d2
                best_y = p.y
        return best_y + (-offset if is_front else offset)

    bm = bmesh.new()
    verts_grid = []
    for iz in range(nz + 1):
        tz = iz / float(nz)
        z = z_range[0] + (z_range[1] - z_range[0]) * tz
        half_w_mul = 1.0 - taper_top * max(0.0, (tz - 0.55) / 0.45)
        row = []
        for ix in range(nx + 1):
            tx = ix / float(nx)
            u_mid = 0.5 * (u_range[0] + u_range[1])
            u_half = 0.5 * (u_range[1] - u_range[0]) * half_w_mul
            x = u_mid + (tx * 2.0 - 1.0) * u_half
            y = sample_y(x, z)
            row.append(bm.verts.new(Vector((x, y, z))))
        verts_grid.append(row)

    for iz in range(nz):
        for ix in range(nx):
            v00 = verts_grid[iz][ix]
            v10 = verts_grid[iz][ix + 1]
            v11 = verts_grid[iz + 1][ix + 1]
            v01 = verts_grid[iz + 1][ix]
            if is_front:
                bm.faces.new((v00, v10, v11, v01))
            else:
                bm.faces.new((v00, v01, v11, v10))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    sw = obj.modifiers.new("Shrinkwrap", "SHRINKWRAP")
    sw.target = target_obj
    sw.wrap_method = "NEAREST_SURFACEPOINT"
    sw.wrap_mode = "OUTSIDE_SURFACE"
    sw.offset = offset
    apply_all_modifiers(obj)

    smooth_mesh(obj, iterations=2, factor=0.40)

    if thickness > 0.0:
        sol = obj.modifiers.new("Solidify", "SOLIDIFY")
        sol.thickness = thickness
        sol.offset = 1.0
        sol.use_rim = True
        apply_all_modifiers(obj)

    if bevel_corners and thickness > 0.004:
        bev = obj.modifiers.new("Bevel", "BEVEL")
        bev.width = min(0.0035, thickness * 0.30)
        bev.segments = 1
        bev.limit_method = "ANGLE"
        bev.angle_limit = math.radians(42.0)
        apply_all_modifiers(obj)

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

def bind_via_data_transfer(mesh_obj, ref_body_obj, rig_obj):
    """Transfers clean artist skin weights from MPFB base mesh to clothing, capped to 4 bones/vert."""
    mesh_obj.vertex_groups.clear()
    for vg in ref_body_obj.vertex_groups:
        if vg.name.startswith("mixamorig:"):
            mesh_obj.vertex_groups.new(name=vg.name)

    dt = mesh_obj.modifiers.new("WeightTransfer", "DATA_TRANSFER")
    dt.object = ref_body_obj
    dt.use_vert_data = True
    dt.data_types_verts = {"VGROUP_WEIGHTS"}
    dt.vert_mapping = "POLYINTERP_NEAREST"
    apply_all_modifiers(mesh_obj)

    # Remove any non-bone vertex groups and enforce Unity's max-4-bones/vertex rule
    for vg in list(mesh_obj.vertex_groups):
        if not vg.name.startswith("mixamorig:"):
            mesh_obj.vertex_groups.remove(vg)

    bpy.ops.object.select_all(action="DESELECT")
    mesh_obj.select_set(True)
    bpy.context.view_layer.objects.active = mesh_obj
    bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)

    # Parent to rig with Armature modifier
    mesh_obj.parent = rig_obj
    arm = mesh_obj.modifiers.new("Armature", "ARMATURE")
    arm.object = rig_obj
    arm.use_vertex_groups = True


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


def build_combat_boots(body_ref, rig, mat_boot_leather, mat_sole_rubber, mat_metal):
    """Builds sculpted, anatomical laced combat/hiking boots around MPFB's exact feet & ankles."""
    boot_parts = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        foot_b = rig.data.bones[f"mixamorig:{'Left' if side == 'L' else 'Right'}Foot"]
        toe_b = rig.data.bones[f"mixamorig:{'Left' if side == 'L' else 'Right'}ToeBase"]
        ankle_pos = Vector(foot_b.head_local)
        toe_pos = Vector(toe_b.tail_local)

        cx = ankle_pos.x
        y_heel = ankle_pos.y + 0.052
        y_toe = toe_pos.y - 0.038
        y_mid = 0.5 * (y_heel + y_toe)

        # 1. Lugged Outsole & Heel Block (contoured foot footprint, NOT a rectangle!)
        n_seg = 12
        sole_rings = []
        sole_levels = [
            (0.000, 0.94),
            (0.014, 1.02),
            (0.030, 1.00),
            (0.038, 0.94),
        ]
        for z_lvl, r_mul in sole_levels:
            ring = []
            for i in range(n_seg):
                a = 2.0 * math.pi * i / n_seg
                ca, sa = math.cos(a), math.sin(a)
                # Foot shape: wider forefoot (-Y), narrower arch, rounded heel (+Y)
                if sa < 0:  # front half toward -Y (toes)
                    y_rad = abs(y_toe - y_mid) * 1.02
                    x_rad = 0.056 * (1.0 - 0.22 * (abs(sa) ** 3))
                else:  # back half toward +Y (heel)
                    y_rad = abs(y_heel - y_mid) * 1.04
                    x_rad = 0.044 * (1.0 - 0.12 * (sa ** 2))
                # Subtle arch pinch on inner side
                if ca * sign < 0 and abs(sa) < 0.45:
                    x_rad *= 0.86
                # Subtle outsole tread notches on bottom edge
                lug = 1.0 + (0.03 if (z_lvl <= 0.015 and i % 2 == 0) else 0.0)
                ring.append(Vector((cx + ca * x_rad * r_mul * lug, y_mid + sa * y_rad * r_mul * lug, z_lvl)))
            sole_rings.append(ring)
        sole = make_lofted_tube(f"BootSole_{side}", sole_rings, closed_ends=True, mat=mat_sole_rubber, uv_scale=4.0)
        boot_parts.append(sole)

        # 2. Contoured Leather Boot Upper + Rounded Toe Box + Padded Ankle Shaft (up to Z=0.22m)
        upper_rings = []
        shaft_specs = [
            # (z, y_front, y_back, rx_front, rx_back)
            (0.032, y_toe + 0.005, y_heel - 0.004, 0.052, 0.042),
            (0.068, y_toe + 0.022, y_heel - 0.008, 0.050, 0.042),
            (0.102, ankle_pos.y - 0.072, y_heel - 0.010, 0.046, 0.043),
            (0.145, ankle_pos.y - 0.054, ankle_pos.y + 0.048, 0.047, 0.046),
            (0.195, ankle_pos.y - 0.052, ankle_pos.y + 0.050, 0.051, 0.050),
            (0.224, ankle_pos.y - 0.055, ankle_pos.y + 0.052, 0.054, 0.053),
        ]
        for z_lvl, yf, yb, rxf, rxb in shaft_specs:
            ym = 0.5 * (yf + yb)
            yr = 0.5 * abs(yb - yf)
            ring = []
            for i in range(n_seg):
                a = 2.0 * math.pi * i / n_seg
                ca, sa = math.cos(a), math.sin(a)
                rx = rxf if sa < 0 else rxb
                ring.append(Vector((cx + ca * rx, ym + sa * yr, z_lvl)))
            upper_rings.append(ring)
        upper = make_lofted_tube(f"BootUpper_{side}", upper_rings, closed_ends=True, mat=mat_boot_leather, uv_scale=3.2)
        boot_parts.append(upper)

        # 3. Crisscross Laces & Eyelets along Front Instep
        for idx in range(5):
            t = idx / 4.0
            lz = 0.095 + t * 0.105
            ly = (ankle_pos.y - 0.076) + t * 0.022
            lace = make_beveled_box(
                f"BootLace_{side}_{idx}",
                (0.044, 0.010, 0.006),
                loc=(cx, ly, lz),
                rot=(0.18, 0.0, 0.0),
                bevel=0.002,
                segments=1,
                mat=mat_sole_rubber,
                uv_scale=6.0,
            )
            boot_parts.append(lace)
            for ex in (-0.024, 0.024):
                eyelet = make_beveled_box(
                    f"BootEyelet_{side}_{idx}_{ex}",
                    (0.006, 0.007, 0.006),
                    loc=(cx + ex, ly + 0.004, lz),
                    bevel=0.0015,
                    segments=1,
                    mat=mat_metal,
                    uv_scale=8.0,
                )
                boot_parts.append(eyelet)

    return boot_parts


def build_cargo_pants_and_gloves(body_ref, rig, mat_pants, mat_glove, mat_knuckle, mat_boot_leather, mat_sole_rubber, mat_metal):
    """
    Builds L1_Base_CargoPantsBoots:
      - Clean anatomically-measured quad-lofted relaxed-fit ripstop cargo trousers (ZERO toothpick shrinking,
        ZERO sawtooth hems, ZERO knee holes, crisp horizontal knee creases & bloused cuffs over boots!)
      - Slim bellowed thigh cargo pockets with flaps
      - Real 5-finger MPFB tactical gloves
      - Sculpted laced combat boots
    """
    parts = []
    pants_only_parts = []

    # Helper: measure real MPFB leg/pelvis cross-section center & radius at a given Z
    body_verts = [v.co for v in body_ref.data.vertices]

    def sample_leg_slice(sign, z_target, half_band=0.032):
        pts = [p for p in body_verts if abs(p.z - z_target) <= half_band and (p.x * sign > 0.005) and abs(p.x) < 0.34]
        if not pts:
            return sign * 0.14, 0.0, 0.075, 0.075
        cx = 0.5 * (min(p.x for p in pts) + max(p.x for p in pts))
        cy = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts))
        rx = 0.5 * (max(p.x for p in pts) - min(p.x for p in pts))
        ry = 0.5 * (max(p.y for p in pts) - min(p.y for p in pts))
        return cx, cy, max(0.048, rx), max(0.048, ry)

    # 1A. Pelvic / Hip Trouser Block (smooth quad-lofted waistband -> hips -> upper thighs, z=0.80..1.03m)
    pelvis_rings = []
    n_pseg = 18
    for z_lvl in (0.79, 0.85, 0.91, 0.97, 1.03):
        pts = [p for p in body_verts if abs(p.z - z_lvl) <= 0.035 and abs(p.x) < 0.30]
        rx = 0.5 * (max(p.x for p in pts) - min(p.x for p in pts)) + 0.018 if pts else 0.185
        ry = 0.5 * (max(p.y for p in pts) - min(p.y for p in pts)) + 0.018 if pts else 0.125
        cy = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts)) if pts else 0.0
        ring = []
        for i in range(n_pseg):
            a = 2.0 * math.pi * i / n_pseg
            ring.append(Vector((math.cos(a) * rx, cy + math.sin(a) * ry, z_lvl)))
        pelvis_rings.append(ring)
    pelvis_mesh = make_lofted_tube("CargoPants_Pelvis", pelvis_rings, closed_ends=True, mat=mat_pants, uv_scale=2.5)
    parts.append(pelvis_mesh)
    pants_only_parts.append(pelvis_mesh)

    # 1B. Relaxed-Fit Tactical Trouser Legs (L & R, 14-seg smooth quad rings from upper thigh to bloused boot cuff!)
    z_levels = [0.185, 0.220, 0.275, 0.365, 0.455, 0.515, 0.575, 0.675, 0.775, 0.865]
    n_lseg = 14
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        leg_rings = []
        for z_lvl in z_levels:
            cx, cy, rx, ry = sample_leg_slice(sign, z_lvl)
            # Relaxed tactical cargo fit: comfortable drape from thigh down to bloused cuff over boot!
            if z_lvl <= 0.215:
                # Neatly gathered cuff tucking over boot collar (boot radius ~0.054m -> pant cuff ~0.066m)
                pad_x, pad_y = 0.020, 0.022
            elif z_lvl <= 0.275:
                # Subtle blousing fold above boot top
                pad_x, pad_y = 0.026, 0.028
            elif 0.45 <= z_lvl <= 0.58:
                # Roomy knee fabric volume + gentle horizontal bend crease
                crease = 0.004 * math.sin((z_lvl - 0.51) * 58.0)
                pad_x, pad_y = 0.022 + crease, 0.024 + crease
            else:
                pad_x, pad_y = 0.022, 0.024

            ring = []
            for i in range(n_lseg):
                a = 2.0 * math.pi * i / n_lseg
                ca, sa = math.cos(a), math.sin(a)
                # Subtle organic cloth-fold undulation
                fold = 1.0 + 0.028 * math.sin(a * 3.0 + z_lvl * 14.0)
                vx = cx + ca * (rx + pad_x) * fold
                vy = cy + sa * (ry + pad_y) * fold
                # Keep inner thigh seam clean without overlapping opposite leg
                if sign > 0 and vx < 0.004 and z_lvl < 0.80:
                    vx = 0.004
                elif sign < 0 and vx > -0.004 and z_lvl < 0.80:
                    vx = -0.004
                ring.append(Vector((vx, vy, z_lvl)))
            leg_rings.append(ring)

        leg_obj = make_lofted_tube(f"CargoPants_Leg_{side}", leg_rings, closed_ends=True, mat=mat_pants, uv_scale=2.5)
        parts.append(leg_obj)
        pants_only_parts.append(leg_obj)

        # 2. Slim Bellowed Side Cargo Thigh Pockets (L & R) conformed snug to outer thigh!
        cx_p, cy_p, rx_p, _ = sample_leg_slice(sign, 0.70)
        outer_x = abs(cx_p) + rx_p + 0.022
        px = sign * (outer_x + 0.006)
        pocket = make_beveled_box(
            f"CargoPocket_{side}",
            (0.024, 0.116, 0.148),
            loc=(px, cy_p, 0.70),
            rot=(0.0, sign * -0.05, 0.0),
            bevel=0.007,
            segments=1,
            mat=mat_pants,
            uv_scale=2.8,
        )
        flap = make_beveled_box(
            f"CargoPocketFlap_{side}",
            (0.028, 0.122, 0.038),
            loc=(px + sign * 0.003, cy_p, 0.764),
            rot=(0.0, sign * -0.08, 0.0),
            bevel=0.005,
            segments=1,
            mat=mat_pants,
            uv_scale=2.8,
        )
        parts.extend([pocket, flap])

    # 3. 5-Finger Articulated Tactical Gloves extracted directly from MPFB hands!
    hand_bones = {b.name for b in rig.data.bones if "Hand" in b.name}
    hand_vg_idxs = {body_ref.vertex_groups[bn].index for bn in hand_bones if bn in body_ref.vertex_groups}

    gloves = duplicate_mesh_obj(body_ref, "TacticalGloves_Base")
    bm = bmesh.new()
    bm.from_mesh(gloves.data)
    dvert = bm.verts.layers.deform.active
    to_del = []
    for f in bm.faces:
        hw = 0.0
        for v in f.verts:
            dv = v[dvert]
            hw += sum(dv[idx] for idx in hand_vg_idxs if idx in dv)
        hw /= len(f.verts)
        if hw < 0.04:
            to_del.append(f)
    if to_del:
        bmesh.ops.delete(bm, geom=to_del, context="FACES")
    orphan = [v for v in bm.verts if len(v.link_faces) == 0]
    if orphan:
        bmesh.ops.delete(bm, geom=orphan, context="VERTS")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for v in bm.verts:
        v.co += v.normal * 0.0032
    bm.to_mesh(gloves.data)
    bm.free()
    gloves.data.update()
    decimate_mesh(gloves, ratio=0.20)
    smooth_mesh(gloves, iterations=1, factor=0.25)
    set_smooth(gloves, True)
    apply_triplanar_uv(gloves, scale=5.0)
    assign_mat(gloves, mat_glove)
    parts.append(gloves)

    # 4. Sculpted Laced Combat Boots
    parts.extend(build_combat_boots(body_ref, rig, mat_boot_leather, mat_sole_rubber, mat_metal))

    l1_obj = join_objects(parts, "L1_Base_CargoPantsBoots")
    bind_via_data_transfer(l1_obj, body_ref, rig)
    return l1_obj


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
# Idle_Alert Skeletal Animation (Clean 4-Second Loop on Unity Humanoid Rig)
# ---------------------------------------------------------------------------

def set_bone_euler_deg(rig, bname, deg_xyz, frame):
    pb = rig.pose.bones.get(bname)
    if pb is None:
        return
    pb.rotation_mode = "XYZ"
    pb.rotation_euler = Euler(tuple(math.radians(a) for a in deg_xyz), "XYZ")
    pb.keyframe_insert(data_path="rotation_euler", frame=frame)


def set_bone_loc(rig, bname, loc_xyz, frame):
    pb = rig.pose.bones.get(bname)
    if pb is None:
        return
    pb.location = Vector(loc_xyz)
    pb.keyframe_insert(data_path="location", frame=frame)


def build_survivor_idle_alert_action(rig):
    """
    Creates a smooth, lifelike 120-frame (4.0s @ 30fps) seamless 'Idle_Alert' animation:
      - Brings arms naturally down from A-pose bind pose into Viktor's confident Hub stance
      - Subtle curled fingers, gentle knees unlock, natural breathing chest rise, subtle weight shift,
        and calm vigilant head micro-scan (replaces old root transform bobbing!).
    """
    action = bpy.data.actions.new(name="Idle_Alert")
    rig.animation_data_create()
    rig.animation_data.action = action

    bpy.context.scene.render.fps = 30
    bpy.context.scene.frame_start = 1
    bpy.context.scene.frame_end = 120

    # Keyframes sampled smoothly every 15 frames so sin/cos breathing & glance loops seamlessly (1 == 121)
    frames = [1, 16, 31, 46, 61, 76, 91, 106, 121]
    for f in frames:
        phase = ((f - 1) / 120.0) * 2.0 * math.pi  # 1 full cycle over 4.0s
        breath = math.sin(phase * 2.0)             # 2 calm breaths per 4s cycle
        sway = math.sin(phase)                     # slow gentle weight shift
        glance = math.sin(phase - 0.6)             # subtle vigilant head look

        # Grounded subtle hip weight shift (tiny vertical settle + minimal lateral shift)
        set_bone_loc(rig, "mixamorig:Hips", (sway * 0.008, 0.0, -0.012 + breath * 0.002), f)
        set_bone_euler_deg(rig, "mixamorig:Hips", (1.2, sway * 1.4, -sway * 0.8), f)

        # Spine breathing expansion & counter-balance
        set_bone_euler_deg(rig, "mixamorig:Spine", (1.0 - breath * 0.8, -sway * 0.6, sway * 0.5), f)
        set_bone_euler_deg(rig, "mixamorig:Spine1", (0.8 - breath * 1.1, -sway * 0.5, 0.0), f)
        set_bone_euler_deg(rig, "mixamorig:Spine2", (-0.6 - breath * 1.2, -sway * 0.6, 0.0), f)

        # Calm vigilant head micro-scan
        set_bone_euler_deg(rig, "mixamorig:Neck", (0.5 + breath * 0.4, glance * 2.2, -sway * 0.5), f)
        set_bone_euler_deg(rig, "mixamorig:Head", (-1.0 + breath * 0.5, glance * 3.8, -glance * 0.8), f)

        # Relaxed arms hanging cleanly PARALLEL right beside Viktor's torso (verified bone axes!)
        set_bone_euler_deg(rig, "mixamorig:LeftShoulder", (0.0, 0.0, -2.5 - breath * 0.8), f)
        set_bone_euler_deg(rig, "mixamorig:RightShoulder", (0.0, 0.0, 2.5 + breath * 0.8), f)

        set_bone_euler_deg(rig, "mixamorig:LeftArm", (0.0, 0.0, -30.5 - breath * 1.0), f)
        set_bone_euler_deg(rig, "mixamorig:RightArm", (0.0, 0.0, 30.5 + breath * 1.0), f)

        set_bone_euler_deg(rig, "mixamorig:LeftForeArm", (-38.0, 0.0, -10.0 + breath * 0.6), f)
        set_bone_euler_deg(rig, "mixamorig:RightForeArm", (-38.0, 0.0, 10.0 - breath * 0.6), f)

        set_bone_euler_deg(rig, "mixamorig:LeftHand", (0.0, 0.0, -4.0), f)
        set_bone_euler_deg(rig, "mixamorig:RightHand", (0.0, 0.0, 4.0), f)

        # Natural relaxed finger curl
        for side_prefix, sgn in (("Left", 1.0), ("Right", -1.0)):
            for fn, base_curl in (("Index", 10.0), ("Middle", 13.0), ("Ring", 16.0), ("Pinky", 19.0)):
                set_bone_euler_deg(rig, f"mixamorig:{side_prefix}Hand{fn}1", (base_curl, 0.0, 0.0), f)
                set_bone_euler_deg(rig, f"mixamorig:{side_prefix}Hand{fn}2", (base_curl * 1.0, 0.0, 0.0), f)
                set_bone_euler_deg(rig, f"mixamorig:{side_prefix}Hand{fn}3", (base_curl * 0.6, 0.0, 0.0), f)
            set_bone_euler_deg(rig, f"mixamorig:{side_prefix}HandThumb1", (8.0, sgn * 8.0, 0.0), f)
            set_bone_euler_deg(rig, f"mixamorig:{side_prefix}HandThumb2", (6.0, 0.0, 0.0), f)

        # Natural narrower upright stance (legs adducted cleanly closer together: ~24cm foot width, feet flat!)
        set_bone_euler_deg(rig, "mixamorig:LeftUpLeg", (1.2, 1.5, 5.6), f)
        set_bone_euler_deg(rig, "mixamorig:LeftLeg", (2.5, 0.0, 0.0), f)
        set_bone_euler_deg(rig, "mixamorig:LeftFoot", (-3.5, 0.0, -5.6), f)

        set_bone_euler_deg(rig, "mixamorig:RightUpLeg", (1.2, -1.5, -5.6), f)
        set_bone_euler_deg(rig, "mixamorig:RightLeg", (2.5, 0.0, 0.0), f)
        set_bone_euler_deg(rig, "mixamorig:RightFoot", (-3.5, 0.0, 5.6), f)

    # Smooth Bezier interpolation on all F-curves (Blender 5.0 Slotted Action API compatible)
    fcurves = []
    if hasattr(action, "fcurves"):
        fcurves = list(action.fcurves)
    elif hasattr(action, "layers"):
        for layer in action.layers:
            for strip in getattr(layer, "strips", []):
                for cb in getattr(strip, "channelbags", []):
                    fcurves.extend(cb.fcurves)
    for fc in fcurves:
        for kp in fc.keyframe_points:
            kp.interpolation = "BEZIER"
            kp.handle_left_type = "AUTO_CLAMPED"
            kp.handle_right_type = "AUTO_CLAMPED"

    return action


# ---------------------------------------------------------------------------
# Cycles Multi-Angle Preview Renderer (Visual Quality Gate!)
# ---------------------------------------------------------------------------

def render_preview_views(out_dir, prefix, pose_frame=1):
    """Renders 4 clean studio Cycles PNGs (Front, Side, 3/4, Face Close-Up) for visual inspection."""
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

    views = [
        ("Front", (0.0, -2.75, 0.96), (0.0, 0.0, 0.93), 50.0, (900, 1200)),
        ("Side", (-2.75, -0.05, 0.96), (0.0, 0.03, 0.93), 50.0, (900, 1200)),
        ("Back", (0.35, 2.55, 1.12), (0.0, 0.08, 1.05), 50.0, (900, 1200)),
        ("ThreeQuarter", (1.65, -2.25, 1.02), (0.0, 0.0, 0.94), 50.0, (900, 1200)),
        ("HeadCloseup", (0.22, -0.78, 1.66), (0.0, -0.02, 1.63), 65.0, (900, 900)),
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
# Survivor Assembly & Export (Phase 2A)
# ---------------------------------------------------------------------------

def build_survivor_hub_rigged(out_dir, tex_dir, preview_dir=None):
    """
    Builds Pilot Viktor (Char_Survivor_Hub.fbx) on the ZSE 3-Pillar Character-Pipeline v2:
      - Pillar 1: Official MPFB2 CC0 .mhclo clothes/boots/gloves/hair + delete_group body masking,
                  ZERO face decimation, Cycles UV-AO & weathering PBR bake.
      - Pillar 2: Modular CC0 Quaternius Backpack + Plate Carrier + Beanie/Gaiter with
                  Compressed_UnderVest & Compressed_Hair ShapeKeys + Multi-Bone DATA_TRANSFER weights.
      - Pillar 3: Unified mixamo_unity 64-bone rig (native -Y -> Unity +Z) + Idle_Alert fallback clip.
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

    # Author Idle_Alert fallback animation clip on the unified Humanoid rig
    build_survivor_idle_alert_action(rig)

    # Report exact polycount & ShapeKey breakdown!
    export_meshes = [o for o in (l0_obj, l1_obj, l2_obj, l3_obj, l4_pack, l4_head, wp_cb, wp_p9) if o is not None]
    total_tris = 0
    print("\n=== [ZSE SURVIVOR V2 POLYCOUNT & SHAPEKEY REPORT] ===")
    for o in export_meshes:
        tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
        total_tris += tris
        sks = [kb.name for kb in o.data.shape_keys.key_blocks] if o.data.shape_keys else []
        print(f"  {o.name:28s}: {tris:6d} tris | shape_keys={sks} | mats={[m.name for m in o.data.materials]}")
    print(f"  TOTAL                       : {total_tris:6d} tris (target: 10,000 - 16,000)\n")

    # Visual Quality Gate: Render Cycles Studio Previews (Full Survival Look + No-Beanie Hair/Collar Check!)
    if preview_dir:
        render_preview_views(preview_dir, "Preview_Survivor_Hub", pose_frame=16)

        # Render No-Beanie check to verify clean neck/collar, MPFB2 short04 hair & bilateral pack weapons!
        l4_head.hide_render = True
        if l0_obj.data.shape_keys and "Compressed_Hair" in l0_obj.data.shape_keys.key_blocks:
            l0_obj.data.shape_keys.key_blocks["Compressed_Hair"].value = 0.0
        render_preview_views(preview_dir, "Preview_Survivor_NoBeanie", pose_frame=16)

        l4_head.hide_render = False

    # Always reset ShapeKeys to 0.0 (Basis) before FBX export (even when preview_dir is None!)
    if l2_obj.data.shape_keys and "Compressed_UnderVest" in l2_obj.data.shape_keys.key_blocks:
        l2_obj.data.shape_keys.key_blocks["Compressed_UnderVest"].value = 0.0
    if l0_obj.data.shape_keys and "Compressed_Hair" in l0_obj.data.shape_keys.key_blocks:
        l0_obj.data.shape_keys.key_blocks["Compressed_Hair"].value = 0.0

    # Reset pose to frame 1 before export (FBX exports clean A-pose rest skeleton + Idle_Alert animation!)
    bpy.context.scene.frame_set(1)

    # Export Unity-Ready Rigged FBX (use_mesh_modifiers=False so Blender preserves ALL ShapeKeys + Armature skinning!)
    os.makedirs(out_dir, exist_ok=True)
    fbx_path = os.path.join(out_dir, "Char_Survivor_Hub.fbx")
    bpy.ops.object.select_all(action="DESELECT")
    for o in [rig, l0_obj, l1_obj, l2_obj, l3_obj, l4_pack, l4_head, anc_cb, anc_fa, wp_cb, wp_p9]:
        if o is not None:
            o.select_set(True)
    for hand_anc in ("Anchor_Hand_R", "Anchor_Hand_L"):
        ho = bpy.data.objects.get(hand_anc)
        if ho:
            ho.select_set(True)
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
        bake_anim=True,
        bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=True,
        bake_anim_force_startend_keying=True,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.25,
        path_mode="AUTO",
    )
    print(f"[ZSE BLENDER FBX] Exported {fbx_path} (total_tris={total_tris})")


def main():
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=os.path.abspath("Assets/_Project/Art/Models/CharactersAndWeapons"))
    parser.add_argument("--tex", default=os.path.abspath("Assets/_Project/Art/Textures/Characters"))
    parser.add_argument("--preview", default="")
    parser.add_argument(
        "--only",
        default="survivor",
        choices=["survivor", "walker", "runner", "raider_firearm", "raider_melee", "zombies", "raiders", "phase2b", "all"],
    )
    args = parser.parse_args(argv)

    preview_dir = args.preview if args.preview else None
    if args.only in ("survivor", "all"):
        build_survivor_hub_rigged(args.out, args.tex, preview_dir)

    if args.only != "survivor":
        import char_phase2b_builders as p2b
        bcr_mod = sys.modules[__name__]
        if args.only in ("walker", "zombies", "phase2b", "all"):
            p2b.build_zombie_walker_rigged(bcr_mod, args.out, args.tex, preview_dir)
        if args.only in ("runner", "zombies", "phase2b", "all"):
            p2b.build_zombie_runner_rigged(bcr_mod, args.out, args.tex, preview_dir)
        if args.only in ("raider_firearm", "raiders", "phase2b", "all"):
            p2b.build_raider_firearm_rigged(bcr_mod, args.out, args.tex, preview_dir)
        if args.only in ("raider_melee", "raiders", "phase2b", "all"):
            p2b.build_raider_melee_rigged(bcr_mod, args.out, args.tex, preview_dir)


if __name__ == "__main__":
    main()
