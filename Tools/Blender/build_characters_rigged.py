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


def build_field_jacket(body_ref, rig, mat_jacket, mat_collar_dark, mat_metal):
    """
    Builds L2_Outer_FieldJacket using clean anatomically-sampled quad-lofted torso & sleeves:
      - ZERO decimate/smooth sleeve shrinking (full structured waxed-canvas sleeves down to wrist cuffs!)
      - Full straight-draped jacket skirt covering CargoPants_Pelvis cleanly down to Z=0.80m
      - Snug chest zone under L3 Plate Carrier
      - Crisp folded turn-down European field collar, storm placket, snap buttons, and hip field pockets
    """
    body_verts = [v.co for v in body_ref.data.vertices]
    parts = []

    # 1A. Clean Quad-Lofted Jacket Torso (z=0.795 .. 1.505m, generously covering pants pelvis!)
    torso_z = [0.795, 0.855, 0.925, 0.995, 1.075, 1.155, 1.245, 1.335, 1.420, 1.480, 1.515]
    n_tseg = 22
    torso_rings = []
    for z_lvl in torso_z:
        # Restrict X to torso core (< 0.24m) so outstretched A-pose arms don't widen chest measurement
        x_lim = 0.215 if z_lvl < 1.34 else 0.245
        pts = [p for p in body_verts if abs(p.z - z_lvl) <= 0.035 and abs(p.x) < x_lim]
        if pts:
            rx = 0.5 * (max(p.x for p in pts) - min(p.x for p in pts))
            ry = 0.5 * (max(p.y for p in pts) - min(p.y for p in pts))
            cy = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts))
        else:
            rx, ry, cy = 0.185, 0.120, 0.0

        # Structured field jacket drape profile:
        if z_lvl <= 1.02:
            # Jacket skirt hangs cleanly OUTSIDE CargoPants_Pelvis (+30mm!)
            rx = max(rx + 0.032, 0.218)
            ry = max(ry + 0.032, 0.152)
        elif z_lvl <= 1.42:
            # Structured waxed-canvas torso (slightly tighter in mid-chest for Plate Carrier)
            rx = max(rx + 0.022, 0.188)
            ry = max(ry + 0.020, 0.138)
        elif z_lvl <= 1.48:
            # Broad athletic shoulder yoke tapering smoothly toward neck base
            rx = max(rx + 0.022, 0.210)
            ry = max(ry + 0.018, 0.120)
        else:
            # Neckline opening tucking neatly under collar/gaiter
            rx = 0.105
            ry = 0.100

        ring = []
        for i in range(n_tseg):
            a = 2.0 * math.pi * i / n_tseg
            ca, sa = math.cos(a), math.sin(a)
            # Superellipse rounded-torso cross section + subtle fabric fold ripples
            fold = 1.0 + 0.016 * math.sin(a * 4.0 + z_lvl * 18.0)
            sx = math.copysign(abs(ca) ** 0.85, ca) * rx * fold
            sy = math.copysign(abs(sa) ** 0.85, sa) * ry * fold
            ring.append(Vector((sx, cy + sy, z_lvl)))
        torso_rings.append(ring)

    jacket_torso = make_lofted_tube("FieldJacket_Torso", torso_rings, closed_ends=True, mat=mat_jacket, uv_scale=2.5)
    parts.append(jacket_torso)

    # 1B. Clean Quad-Lofted Structured Sleeves (L & R) following Shoulder -> Elbow -> Wrist!
    n_sseg = 14
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        pref = "Left" if side == "L" else "Right"
        sh_b = rig.data.bones[f"mixamorig:{pref}Arm"]
        el_b = rig.data.bones[f"mixamorig:{pref}ForeArm"]
        ha_b = rig.data.bones[f"mixamorig:{pref}Hand"]

        p_sh = Vector(sh_b.head_local)
        p_el = Vector(el_b.head_local)
        p_wr = Vector(ha_b.head_local)
        # Rounded deltoid sleeve cap tucked smoothly inside shoulder yoke (ZERO corner bulge when arms hang parallel!)
        p_root = p_sh + Vector((-sign * 0.068, 0.0, -0.018))

        sleeve_stations = [
            (p_root, 0.048, 0.052),
            (p_sh + Vector((-sign * 0.012, 0.0, -0.008)), 0.066, 0.068),
            (p_sh.lerp(p_el, 0.25), 0.065, 0.068),
            (p_sh.lerp(p_el, 0.62), 0.062, 0.064),
            (p_el, 0.060, 0.062),
            (p_el.lerp(p_wr, 0.35), 0.057, 0.059),
            (p_el.lerp(p_wr, 0.72), 0.051, 0.053),
            (p_el.lerp(p_wr, 0.94), 0.048, 0.050),
            (p_wr + (p_wr - p_el).normalized() * 0.010, 0.045, 0.047),
        ]
        sleeve_rings = []
        for idx, (pt, r1, r2) in enumerate(sleeve_stations):
            if idx == 0:
                tangent = (sleeve_stations[1][0] - pt).normalized()
            elif idx == len(sleeve_stations) - 1:
                tangent = (pt - sleeve_stations[-2][0]).normalized()
            else:
                tangent = (sleeve_stations[idx + 1][0] - sleeve_stations[idx - 1][0]).normalized()
            up_ref = Vector((0.0, 0.0, 1.0))
            u_dir = tangent.cross(up_ref)
            if u_dir.length < 1e-4:
                u_dir = Vector((0.0, 1.0, 0.0))
            u_dir.normalize()
            v_dir = tangent.cross(u_dir).normalized()
            ring = []
            for i in range(n_sseg):
                a = 2.0 * math.pi * i / n_sseg
                # Subtle elbow cloth crease ripple
                fold = 1.0 + (0.04 * math.sin(a * 3.0 + idx * 1.4) if 2 <= idx <= 6 else 0.0)
                offset = (u_dir * math.cos(a) * r1 + v_dir * math.sin(a) * r2) * fold
                ring.append(pt + offset)
            sleeve_rings.append(ring)

        sleeve_obj = make_lofted_tube(f"FieldJacket_Sleeve_{side}", sleeve_rings, closed_ends=True, mat=mat_jacket, uv_scale=2.8)
        parts.append(sleeve_obj)

        # Crisp Folded Wrist Cuff Band overlapping the glove wrist cleanly!
        axis = (p_wr - p_el).normalized()
        u_dir = axis.cross(Vector((0.0, 0.0, 1.0))).normalized()
        v_dir = axis.cross(u_dir).normalized()
        cuff_rings = []
        for s_off, rc in ((-0.036, 0.053), (-0.014, 0.052), (0.010, 0.048)):
            c = p_wr + axis * s_off
            cuff_rings.append([
                c + (u_dir * math.cos(2 * math.pi * i / 14) + v_dir * math.sin(2 * math.pi * i / 14)) * rc
                for i in range(14)
            ])
        cuff_obj = make_lofted_tube(f"JacketWristCuff_{side}", cuff_rings, closed_ends=False, mat=mat_jacket, uv_scale=3.2)
        add_solidify_rim(cuff_obj, thickness=0.004, offset=1.0)
        parts.append(cuff_obj)

    # 2. Sleek Flat Folded European Field Jacket Collar (open V-lapel sitting neatly over shoulders!)
    neck_pos = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    collar_rings = []
    n_seg = 16
    for z_off, rx, ry in (
        (-0.044, 0.098, 0.094),
        (-0.008, 0.092, 0.088),
        (0.010, 0.098, 0.094),
        (-0.020, 0.130, 0.116),
    ):
        ring = []
        for i in range(n_seg):
            ang = -math.pi * 0.30 + (math.pi * 1.60) * (i / float(n_seg - 1))
            x = neck_pos.x + math.cos(ang) * rx
            y = neck_pos.y - 0.010 + math.sin(ang) * ry
            front_drop = -0.022 * max(0.0, -math.sin(ang))
            z = neck_pos.z + z_off + front_drop
            ring.append(Vector((x, y, z)))
        collar_rings.append(ring)
    collar = make_lofted_tube("JacketCollar", collar_rings, closed_ends=False, mat=mat_collar_dark, uv_scale=3.5)
    add_solidify_rim(collar, thickness=0.004, offset=0.0)
    parts.append(collar)

    # 3. Front Zipper Storm-Flap Placket (conformed flush to clean lofted jacket torso!)
    placket = make_conformed_patch(
        "JacketPlacket",
        jacket_torso,
        u_range=(-0.022, 0.022),
        z_range=(0.805, 1.46),
        is_front=True,
        nx=2,
        nz=7,
        offset=0.005,
        thickness=0.005,
        bevel_corners=False,
        mat=mat_jacket,
        uv_scale=3.0,
    )
    parts.append(placket)

    # 4. Crisp Lower Hip Bellowed Field Jacket Pockets (L & R, flush on jacket front!)
    front_hip_y = min(v.co.y for v in jacket_torso.data.vertices if 0.82 <= v.co.z <= 0.95 and abs(v.co.x) < 0.08)
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        hip_p = make_beveled_box(
            f"JacketHipPocket_{side}",
            (0.110, 0.024, 0.118),
            loc=(sign * 0.106, front_hip_y + 0.004, 0.878),
            rot=(0.03, 0.0, sign * -0.22),
            bevel=0.006,
            segments=1,
            mat=mat_jacket,
            uv_scale=3.0,
        )
        hip_flap = make_beveled_box(
            f"JacketHipPocketFlap_{side}",
            (0.114, 0.028, 0.032),
            loc=(sign * 0.107, front_hip_y + 0.001, 0.928),
            rot=(0.06, 0.0, sign * -0.22),
            bevel=0.005,
            segments=1,
            mat=mat_jacket,
            uv_scale=3.0,
        )
        parts.extend([hip_p, hip_flap])

    # Snap Buttons along lower storm placket
    for bz in (0.84, 0.895, 0.945):
        btn = make_beveled_box(
            f"JacketSnap_{bz:.2f}",
            (0.011, 0.008, 0.011),
            loc=(0.0, front_hip_y - 0.009, bz),
            bevel=0.003,
            segments=1,
            mat=mat_metal,
            uv_scale=8.0,
        )
        parts.append(btn)

    l2_obj = join_objects(parts, "L2_Outer_FieldJacket")
    bind_via_data_transfer(l2_obj, body_ref, rig)
    return l2_obj


def build_plate_carrier_belt_kneepads(
    jacket_obj,
    pants_obj,
    body_ref,
    rig,
    mat_rig_cordura,
    mat_pouch_olive,
    mat_leather_dark,
    mat_metal,
    mat_brass_amber,
    mat_lamp_lens,
):
    """
    Builds L3_Armor_PlateCarrierRig:
      - Contoured hexagonal SAPI front & back armor plates + MOLLE webbing + shoulder straps + cummerbund
      - 3 beveled Cordura magazine pouches across lower front plate
      - Clipped left-shoulder tactical flashlight
      - Utility belt with weathered brass/amber Cobra buckle, left hip dump pouch, right hip holster
      - Contoured molded tactical knee pads with wraparound leg straps
    Uses anatomically appropriate bone weighting (rigid plates -> Spine2, belt -> Hips, knee pads -> Leg)!
    """
    spine2_parts = []
    hips_parts = []
    knee_l_parts = []
    knee_r_parts = []

    # 1. Front & Back Contoured SAPI Plate Carrier Shells conformed cleanly OUTSIDE L2 Jacket (zero olive poke-through!)
    front_plate = make_conformed_patch(
        "PlateCarrier_Front",
        jacket_obj,
        u_range=(-0.145, 0.145),
        z_range=(1.11, 1.445),
        is_front=True,
        nx=6,
        nz=6,
        offset=0.018,
        thickness=0.016,
        taper_top=0.32,
        bevel_corners=True,
        mat=mat_rig_cordura,
        uv_scale=3.4,
    )
    back_plate = make_conformed_patch(
        "PlateCarrier_Back",
        jacket_obj,
        u_range=(-0.145, 0.145),
        z_range=(1.11, 1.455),
        is_front=False,
        nx=6,
        nz=6,
        offset=0.016,
        thickness=0.016,
        taper_top=0.28,
        bevel_corners=True,
        mat=mat_rig_cordura,
        uv_scale=3.4,
    )
    spine2_parts.extend([front_plate, back_plate])

    # Horizontal MOLLE Webbing Bars across Upper Chest
    for mz in (1.28, 1.32, 1.36, 1.40):
        half_w = 0.120 if mz < 1.35 else 0.096
        molle = make_conformed_patch(
            f"MOLLE_{mz:.2f}",
            front_plate,
            u_range=(-half_w, half_w),
            z_range=(mz - 0.007, mz + 0.007),
            is_front=True,
            nx=4,
            nz=1,
            offset=0.004,
            thickness=0.005,
            bevel_corners=False,
            mat=mat_rig_cordura,
            uv_scale=4.5,
        )
        spine2_parts.append(molle)

    # Side Cummerbund Panels wrapping ribs (L & R)
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        cb = make_beveled_box(
            f"Cummerbund_{side}",
            (0.036, 0.245, 0.145),
            loc=(sign * 0.174, 0.005, 1.185),
            bevel=0.007,
            segments=2,
            mat=mat_rig_cordura,
            uv_scale=3.8,
        )
        spine2_parts.append(cb)

        # Padded Shoulder Straps arching visibly OVER jacket shoulders onto Plate Carrier!
        strap_rings = []
        pts = [
            (sign * 0.095, -0.145, 1.425),
            (sign * 0.112, -0.095, 1.508),
            (sign * 0.116, -0.008, 1.538),
            (sign * 0.112, 0.082, 1.515),
            (sign * 0.095, 0.148, 1.432),
        ]
        for px, py, pz in pts:
            w = 0.028
            t = 0.008
            strap_rings.append([
                Vector((px - w, py, pz - t)),
                Vector((px + w, py, pz - t)),
                Vector((px + w, py, pz + t)),
                Vector((px - w, py, pz + t)),
            ])
        strap = make_lofted_tube(f"RigShoulderStrap_{side}", strap_rings, closed_ends=True, mat=mat_rig_cordura, uv_scale=4.0)
        spine2_parts.append(strap)

    # 2. Three Contoured Olive-Tan Magazine Pouches across lower front plate!
    front_y = min(v.co.y for v in front_plate.data.vertices if 1.12 <= v.co.z <= 1.26 and abs(v.co.x) < 0.05)
    for idx, px in enumerate((-0.092, 0.0, 0.092)):
        curve_y = front_y + 0.018 * (abs(px) / 0.092)
        pouch = make_beveled_box(
            f"MagPouch_{idx}",
            (0.078, 0.052, 0.140),
            loc=(px, curve_y - 0.018, 1.182),
            rot=(0.04, 0.0, -px * 1.4),
            bevel=0.010,
            segments=2,
            mat=mat_pouch_olive,
            uv_scale=3.5,
        )
        flap = make_beveled_box(
            f"MagPouchFlap_{idx}",
            (0.082, 0.058, 0.048),
            loc=(px, curve_y - 0.020, 1.236),
            rot=(0.08, 0.0, -px * 1.4),
            bevel=0.008,
            segments=2,
            mat=mat_pouch_olive,
            uv_scale=3.5,
        )
        spine2_parts.extend([pouch, flap])

    # 3. Machined Tactical Shoulder Flashlight clipped to Left Chest Strap (+X in Blender = Viktor's Left!)
    fl_body = make_beveled_box(
        "ShoulderFlashlight_Body",
        (0.030, 0.032, 0.105),
        loc=(0.092, front_y - 0.005, 1.385),
        rot=(0.06, 0.0, -0.10),
        bevel=0.008,
        segments=2,
        mat=mat_metal,
        uv_scale=6.0,
    )
    fl_head = make_beveled_box(
        "ShoulderFlashlight_Head",
        (0.036, 0.042, 0.034),
        loc=(0.092, front_y - 0.016, 1.425),
        rot=(0.0, 0.0, -0.10),
        bevel=0.009,
        segments=2,
        mat=mat_metal,
        uv_scale=6.0,
    )
    fl_lens = make_beveled_box(
        "ShoulderFlashlight_Lens",
        (0.024, 0.008, 0.024),
        loc=(0.092, front_y - 0.036, 1.425),
        bevel=0.005,
        segments=2,
        mat=mat_lamp_lens,
        uv_scale=6.0,
    )
    spine2_parts.extend([fl_body, fl_head, fl_lens])

    # 4. Contoured Tactical Utility Belt + Weathered Brass Cobra Buckle + Left Dump Pouch + Right Hip Holster
    belt_z = 0.995
    belt_pts = [v.co for v in jacket_obj.data.vertices if abs(v.co.z - belt_z) < 0.035 and abs(v.co.x) < 0.25]
    belt_rx = (max(abs(p.x) for p in belt_pts) + 0.008) if belt_pts else 0.205
    belt_ry_f = (abs(min(p.y for p in belt_pts)) + 0.008) if belt_pts else 0.145
    belt_ry_b = (abs(max(p.y for p in belt_pts)) + 0.008) if belt_pts else 0.140
    belt_rings = []
    n_seg = 28
    for dz, r_off in ((-0.028, 0.0), (-0.028, 0.012), (0.028, 0.012), (0.028, 0.0)):
        ring = []
        for i in range(n_seg):
            a = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(a), math.sin(a)
            ry = belt_ry_f if sa < 0 else belt_ry_b
            ring.append(Vector((ca * (belt_rx + r_off), sa * (ry + r_off), belt_z + dz)))
        belt_rings.append(ring)
    belt = make_lofted_tube("UtilityBelt", belt_rings, closed_ends=False, mat=mat_leather_dark, uv_scale=4.0)
    buckle = make_beveled_box(
        "BeltBuckle_Cobra",
        (0.072, 0.022, 0.058),
        loc=(0.0, -(belt_ry_f + 0.014), belt_z),
        bevel=0.006,
        segments=2,
        mat=mat_brass_amber,
        uv_scale=6.0,
    )
    # Left hip compact utility pouch (+X)
    hip_pouch_l = make_beveled_box(
        "HipPouch_Left",
        (0.056, 0.095, 0.105),
        loc=(belt_rx + 0.024, -0.015, belt_z - 0.015),
        bevel=0.010,
        segments=2,
        mat=mat_pouch_olive,
        uv_scale=3.8,
    )
    # Right hip contoured pistol holster (-X = Viktor's Right!)
    holster = make_beveled_box(
        "PistolHolster_Right",
        (0.054, 0.102, 0.165),
        loc=(-(belt_rx + 0.022), -0.022, belt_z - 0.078),
        rot=(0.14, -0.06, 0.0),
        bevel=0.012,
        segments=2,
        mat=mat_leather_dark,
        uv_scale=4.2,
    )
    holster_strap = make_beveled_box(
        "HolsterMountStrap",
        (0.024, 0.055, 0.085),
        loc=(-(belt_rx + 0.006), -0.018, belt_z - 0.015),
        bevel=0.005,
        segments=1,
        mat=mat_rig_cordura,
        uv_scale=4.2,
    )
    hips_parts.extend([belt, buckle, hip_pouch_l, holster, holster_strap])

    # 5. Contoured Molded Tactical Knee Pads + Snug Fitted Elastic Straps (L & R, ZERO clipping!)
    for sign, side, target_list in ((1.0, "L", knee_l_parts), (-1.0, "R", knee_r_parts)):
        knee_b = rig.data.bones[f"mixamorig:{'Left' if side == 'L' else 'Right'}Leg"]
        kpos = Vector(knee_b.head_local)
        # Measure exact front & circumference of our new full-volume cargo pants at knee height!
        k_pts = [v.co for v in pants_obj.data.vertices if abs(v.co.z - kpos.z) < 0.055 and v.co.x * sign > 0.01]
        kcx = 0.5 * (min(p.x for p in k_pts) + max(p.x for p in k_pts)) if k_pts else kpos.x
        kcy = 0.5 * (min(p.y for p in k_pts) + max(p.y for p in k_pts)) if k_pts else kpos.y
        krx = 0.5 * (max(p.x for p in k_pts) - min(p.x for p in k_pts)) if k_pts else 0.075
        kry = 0.5 * (max(p.y for p in k_pts) - min(p.y for p in k_pts)) if k_pts else 0.078

        # Curved oval tactical knee shell hugging the front of the knee (+6mm outside cargo pants!)
        bm_k = bmesh.new()
        bmesh.ops.create_uvsphere(bm_k, u_segments=12, v_segments=8, radius=1.0)
        # Keep front hemisphere cap & flatten gently into an ergonomic armored knee cup!
        to_del = [f for f in bm_k.faces if f.calc_center_median().y > 0.15]
        bmesh.ops.delete(bm_k, geom=to_del, context="FACES")
        for v in bm_k.verts:
            v.co.x = kcx + v.co.x * (krx * 0.88)
            v.co.y = (kcy - kry * 0.55) + v.co.y * (kry * 0.62)
            v.co.z = kpos.z + v.co.z * 0.072
        kmesh = bpy.data.meshes.new(f"KneePad_{side}_Mesh")
        bm_k.to_mesh(kmesh)
        bm_k.free()
        kpad = bpy.data.objects.new(f"KneePad_{side}", kmesh)
        bpy.context.collection.objects.link(kpad)
        add_solidify_rim(kpad, thickness=0.009, offset=1.0)
        set_smooth(kpad, True)
        apply_triplanar_uv(kpad, scale=4.5)
        assign_mat(kpad, mat_rig_cordura)
        target_list.append(kpad)

        # Dual snug flat elastic straps hugging the exact knee trouser ellipse (+4mm outside pants!)
        for sz in (kpos.z - 0.042, kpos.z + 0.038):
            s_rings = []
            for dz in (-0.011, 0.011):
                ring = [
                    Vector((
                        kcx + math.cos(2 * math.pi * i / 18) * (krx + 0.004),
                        kcy + math.sin(2 * math.pi * i / 18) * (kry + 0.004),
                        sz + dz,
                    ))
                    for i in range(18)
                ]
                s_rings.append(ring)
            kstrap = make_lofted_tube(f"KneeStrap_{side}_{sz:.2f}", s_rings, closed_ends=False, mat=mat_leather_dark, uv_scale=5.0)
            add_solidify_rim(kstrap, thickness=0.0045, offset=1.0)
            target_list.append(kstrap)

    # Bind each rigid gear subgroup cleanly to its anatomical bone, then merge into single L3 SkinnedMeshRenderer!
    s2_obj = join_objects(spine2_parts, "L3_Sub_Rig")
    bind_rigid_to_bones(s2_obj, rig, [("mixamorig:Spine2", 0.85), ("mixamorig:Spine1", 0.15)])

    hp_obj = join_objects(hips_parts, "L3_Sub_Belt")
    bind_rigid_to_bones(hp_obj, rig, [("mixamorig:Hips", 0.85), ("mixamorig:Spine", 0.15)])

    kl_obj = join_objects(knee_l_parts, "L3_Sub_KneeL")
    bind_rigid_to_bones(kl_obj, rig, [("mixamorig:LeftLeg", 0.82), ("mixamorig:LeftUpLeg", 0.18)])

    kr_obj = join_objects(knee_r_parts, "L3_Sub_KneeR")
    bind_rigid_to_bones(kr_obj, rig, [("mixamorig:RightLeg", 0.82), ("mixamorig:RightUpLeg", 0.18)])

    # Merge preserving exact per-vertex bone weights!
    for sub in (s2_obj, hp_obj, kl_obj, kr_obj):
        sub.modifiers.clear()
        sub.parent = None
    l3_obj = join_objects([s2_obj, hp_obj, kl_obj, kr_obj], "L3_Armor_PlateCarrierRig")
    l3_obj.parent = rig
    arm = l3_obj.modifiers.new("Armature", "ARMATURE")
    arm.object = rig
    arm.use_vertex_groups = True
    return l3_obj


def build_survival_backpack(jacket_obj, rig, mat_leather_rust, mat_bedroll_olive, mat_rig_cordura, mat_amber_tag, mat_brass):
    """Builds L4_Pack_SurvivalBackpack: organically sculpted daypack + bedroll + straps + amber rescue tag."""
    parts = []

    # Measure back of torso/plate carrier (+Y in Blender is BACK!)
    back_y = max(v.co.y for v in jacket_obj.data.vertices if 1.05 <= v.co.z <= 1.45 and abs(v.co.x) < 0.14) + 0.025

    # 1. Organically Tapered Main Rucksack Compartment (lofted rounded profile, NOT a flat box!)
    pack_rings = []
    n_seg = 24
    pack_specs = [
        # (z, y_front, y_back, half_w)
        (0.995, back_y + 0.008, back_y + 0.165, 0.135),
        (1.045, back_y + 0.000, back_y + 0.195, 0.168),
        (1.220, back_y + 0.000, back_y + 0.205, 0.174),
        (1.390, back_y + 0.005, back_y + 0.185, 0.162),
        (1.468, back_y + 0.015, back_y + 0.145, 0.135),
        (1.492, back_y + 0.035, back_y + 0.115, 0.095),
    ]
    for z, yf, yb, hw in pack_specs:
        ym = 0.5 * (yf + yb)
        ry = 0.5 * (yb - yf)
        ring = []
        for i in range(n_seg):
            a = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(a), math.sin(a)
            # Superellipse rounded-rectangle cross section (n=3.2) for authentic canvas backpack volume!
            sx = math.copysign(abs(ca) ** 0.62, ca) * hw
            sy = math.copysign(abs(sa) ** 0.62, sa) * ry
            ring.append(Vector((sx, ym + sy, z)))
        pack_rings.append(ring)
    pack_main = make_lofted_tube("Backpack_Main", pack_rings, closed_ends=True, mat=mat_leather_rust, uv_scale=2.5)
    parts.append(pack_main)

    # 2. Outer Rear Zippered Pocket + Side Utility Pockets
    rear_pocket = make_beveled_box(
        "Backpack_RearPocket",
        (0.245, 0.075, 0.205),
        loc=(0.0, back_y + 0.215, 1.155),
        rot=(-0.06, 0.0, 0.0),
        bevel=0.022,
        segments=2,
        mat=mat_leather_rust,
        uv_scale=2.8,
    )
    parts.append(rear_pocket)

    for sign, side in ((1.0, "L"), (-1.0, "R")):
        sp = make_beveled_box(
            f"Backpack_SidePocket_{side}",
            (0.056, 0.110, 0.165),
            loc=(sign * 0.182, back_y + 0.095, 1.145),
            bevel=0.015,
            segments=2,
            mat=mat_leather_rust,
            uv_scale=3.0,
        )
        parts.append(sp)

        # Flush leather compression straps resting directly on the rear pocket face (ZERO floating rods!)
        cstrap = make_beveled_box(
            f"Backpack_CinchStrap_{side}",
            (0.022, 0.012, 0.215),
            loc=(sign * 0.072, back_y + 0.248, 1.158),
            rot=(-0.06, 0.0, 0.0),
            bevel=0.003,
            segments=1,
            mat=mat_rig_cordura,
            uv_scale=4.5,
        )
        cbuckle = make_beveled_box(
            f"Backpack_Buckle_{side}",
            (0.028, 0.016, 0.026),
            loc=(sign * 0.072, back_y + 0.255, 1.215),
            bevel=0.003,
            segments=1,
            mat=mat_brass,
            uv_scale=6.0,
        )
        parts.extend([cstrap, cbuckle])

        # Clean Contoured Backpack Shoulder Harness Straps tucked cleanly inside torso width (zero sleeve clipping!)
        h_pts = [
            (sign * 0.112, back_y + 0.010, 1.440),
            (sign * 0.128, 0.045, 1.495),
            (sign * 0.130, -0.045, 1.468),
            (sign * 0.132, -0.106, 1.380),
            (sign * 0.136, -0.102, 1.255),
            (sign * 0.146, -0.015, 1.158),
            (sign * 0.144, 0.088, 1.095),
            (sign * 0.128, back_y + 0.015, 1.060),
        ]
        h_rings = []
        for hx, hy, hz in h_pts:
            w = 0.014
            t = 0.006
            h_rings.append([
                Vector((hx - w, hy - t, hz)),
                Vector((hx + w, hy - t, hz)),
                Vector((hx + w, hy + t, hz)),
                Vector((hx - w, hy + t, hz)),
            ])
        hstrap = make_lofted_tube(f"Backpack_Harness_{side}", h_rings, closed_ends=True, mat=mat_leather_rust, uv_scale=3.8)
        parts.append(hstrap)

    # 3. Tightly Rolled Olive Sleeping Mat / Bedroll strapped horizontally across top!
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=22, radius1=0.072, radius2=0.072, depth=0.390)
    bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "Y"), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector((0.0, back_y + 0.092, 1.522)), verts=bm.verts)
    # Subtle soft-roll radial pinch where bedroll straps cinch it!
    for v in bm.verts:
        for sx in (-0.115, 0.115):
            pinch = math.exp(-0.5 * ((v.co.x - sx) / 0.018) ** 2)
            dy = v.co.y - (back_y + 0.092)
            dz = v.co.z - 1.522
            v.co.y = (back_y + 0.092) + dy * (1.0 - 0.12 * pinch)
            v.co.z = 1.522 + dz * (1.0 - 0.12 * pinch)
    bmesh.ops.bevel(bm, geom=[e for e in bm.edges if abs(abs(e.verts[0].co.x) - 0.195) < 0.005], offset=0.010, segments=2, affect="EDGES", clamp_overlap=True)
    bed_mesh = bpy.data.meshes.new("Backpack_Bedroll_Mesh")
    bm.to_mesh(bed_mesh)
    bm.free()
    bedroll = bpy.data.objects.new("Backpack_Bedroll", bed_mesh)
    bpy.context.collection.objects.link(bedroll)
    set_smooth(bedroll, True)
    apply_triplanar_uv(bedroll, scale=3.2)
    assign_mat(bedroll, mat_bedroll_olive)
    parts.append(bedroll)

    # Twin bedroll retention straps
    for sx in (-0.115, 0.115):
        bm2 = bmesh.new()
        bmesh.ops.create_cone(bm2, cap_ends=False, segments=20, radius1=0.074, radius2=0.074, depth=0.022)
        bmesh.ops.rotate(bm2, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "Y"), verts=bm2.verts)
        bmesh.ops.translate(bm2, vec=Vector((sx, back_y + 0.092, 1.522)), verts=bm2.verts)
        sm = bpy.data.meshes.new(f"BedrollStrap_{sx}_Mesh")
        bm2.to_mesh(sm)
        bm2.free()
        so = bpy.data.objects.new(f"BedrollStrap_{sx}", sm)
        bpy.context.collection.objects.link(so)
        add_solidify_rim(so, thickness=0.005, offset=1.0)
        set_smooth(so, True)
        apply_triplanar_uv(so, scale=5.0)
        assign_mat(so, mat_rig_cordura)
        parts.append(so)

    # 4. Iconic Quarantine-Amber Rescue Tag hanging on the Right Side Pocket (-X)!
    tag = make_beveled_box(
        "Backpack_AmberRescueTag",
        (0.012, 0.056, 0.096),
        loc=(-0.214, back_y + 0.105, 1.135),
        rot=(0.06, 0.08, 0.0),
        bevel=0.004,
        segments=1,
        mat=mat_amber_tag,
        uv_scale=6.0,
    )
    parts.append(tag)

    l4_pack = join_objects(parts, "L4_Pack_SurvivalBackpack")
    bind_rigid_to_bones(l4_pack, rig, [("mixamorig:Spine2", 0.90), ("mixamorig:Spine1", 0.10)])
    return l4_pack


def build_beanie_and_gaiter(body_ref, rig, mat_wool):
    """
    Builds L4_Head_BeanieGaiter:
      - Razor-smooth ray-cast-conformed ribbed watch-cap beanie + folded thick cuff (ZERO sawtooth hem,
        ZERO beret overhang — hugs Viktor's skull cleanly right above the eyebrows!)
      - Snug pleated knit neck gaiter sitting cleanly below the chin and inside the field jacket collar
    """
    neck_b = rig.data.bones["mixamorig:Neck"]
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_z = eye_l.z
    eye_y = eye_l.y

    # Measure exact skull center & crown from body_ref
    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= eye_z - 0.01]
    crown_z = max(p.z for p in head_pts)
    skull_cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts))
    skull_center = Vector((0.0, skull_cy, eye_z + 0.025))

    # Build clean smooth polar dome rings ray-sampled outward from skull_center onto body_ref!
    n_seg = 22
    n_rings = 7
    dome_rings = []
    # Polar elevation starting low (+3 deg right above eyebrows/temples) up to crown (+86 deg) -> ZERO forehead gap!
    for ir in range(n_rings):
        t = ir / float(n_rings - 1)
        elev = math.radians(3.0 + t * 83.0)
        ring = []
        for i in range(n_seg):
            az = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(az), math.sin(az)
            # Tilt rim gently higher over forehead (-Y) and lower over back of head (+Y)
            local_elev = elev - math.radians(10.0 * sa) * (1.0 - t)
            d = Vector((ca * math.cos(local_elev), sa * math.cos(local_elev), math.sin(local_elev))).normalized()
            ray_origin = skull_center + d * 0.25
            hit, loc, norm, _ = body_ref.ray_cast(ray_origin, -d)
            if hit:
                surf_p = loc
            else:
                surf_p = skull_center + Vector((d.x * 0.088, d.y * 0.106, d.z * 0.105))
            rib = 0.0012 * math.sin(az * 22.0) * (1.0 - 0.7 * t)
            cuff_bulge = 0.0062 * max(0.0, 1.0 - max(0.0, t - 0.14) / 0.24) if ir >= 1 else 0.0032
            out_dir = (surf_p - skull_center).normalized()
            ring.append(surf_p + out_dir * (0.0065 + cuff_bulge + rib))
        dome_rings.append(ring)

    # Cap crown smoothly at top
    crown_cap = Vector((0.0, skull_cy + 0.004, crown_z + 0.011))
    bm_b = bmesh.new()
    v_rings = [[bm_b.verts.new(p) for p in r] for r in dome_rings]
    for r_i in range(len(v_rings) - 1):
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm_b.faces.new((v_rings[r_i][j], v_rings[r_i][jn], v_rings[r_i + 1][jn], v_rings[r_i + 1][j]))
    top_v = bm_b.verts.new(crown_cap)
    for j in range(n_seg):
        jn = (j + 1) % n_seg
        bm_b.faces.new((v_rings[-1][j], v_rings[-1][jn], top_v))
    bmesh.ops.recalc_face_normals(bm_b, faces=bm_b.faces)
    bmesh_data = bpy.data.meshes.new("BeanieClean_Mesh")
    bm_b.to_mesh(bmesh_data)
    bm_b.free()
    beanie = bpy.data.objects.new("L4_Sub_Beanie", bmesh_data)
    bpy.context.collection.objects.link(beanie)
    add_solidify_rim(beanie, thickness=0.005, offset=-1.0)
    smooth_mesh(beanie, iterations=2, factor=0.35)
    set_smooth(beanie, True)
    apply_cylindrical_uv(beanie, center_xy=(0.0, skull_cy), scale_u=2.8, scale_v=3.6)
    assign_mat(beanie, mat_wool)
    bind_rigid_to_bones(beanie, rig, [("mixamorig:Head", 1.0)])

    # 2. Snug Pleated Knit Neck Gaiter (below chin, neatly inside field jacket collar!)
    gaiter_rings = []
    n_gseg = 20
    neck_c = Vector(neck_b.head_local)
    gaiter_specs = [
        (neck_c.z - 0.030, 0.078, 0.076),
        (neck_c.z - 0.010, 0.073, 0.072),
        (neck_c.z + 0.010, 0.070, 0.070),
        (neck_c.z + 0.028, 0.072, 0.072),
        (neck_c.z + 0.042, 0.067, 0.068),
    ]
    for idx, (gz, rx, ry) in enumerate(gaiter_specs):
        pleat = 1.0 + (0.042 if idx % 2 == 1 else -0.020)
        ring = [
            Vector((neck_c.x + math.cos(2 * math.pi * i / n_gseg) * rx * pleat, neck_c.y - 0.014 + math.sin(2 * math.pi * i / n_gseg) * ry * pleat, gz))
            for i in range(n_gseg)
        ]
        gaiter_rings.append(ring)
    gaiter = make_lofted_tube("NeckGaiter", gaiter_rings, closed_ends=False, mat=mat_wool, uv_scale=3.8)
    add_solidify_rim(gaiter, thickness=0.004, offset=0.0)
    apply_cylindrical_uv(gaiter, center_xy=(neck_c.x, neck_c.y), scale_u=2.4, scale_v=4.2)
    assign_mat(gaiter, mat_wool)
    bind_rigid_to_bones(gaiter, rig, [("mixamorig:Neck", 0.72), ("mixamorig:Spine2", 0.28)])

    for sub in (beanie, gaiter):
        sub.modifiers.clear()
        sub.parent = None
    l4_head = join_objects([beanie, gaiter], "L4_Head_BeanieGaiter")
    l4_head.parent = rig
    arm = l4_head.modifiers.new("Armature", "ARMATURE")
    arm.object = rig
    arm.use_vertex_groups = True
    return l4_head


def build_loadout_weapon_attachments(rig, mat_metal, mat_crowbar_red, mat_grip):
    """
    Creates clean Bone-Parented Weapon Anchors on the Humanoid rig plus modular 3D world-space
    Loadout weapons (toggled live via LoadoutSelection in HubBunkerSceneController):
      - Anchor_Back_Crowbar -> Attach_Weapon_Crowbar (tucked on right side of backpack)
      - Anchor_Hip_Pistol   -> Attach_Weapon_Pistol9mm (seated cleanly in right hip holster)
      - Anchor_Hand_R / Anchor_Hand_L (future Co-op third-person weapon holding)
    """
    anchors = {}

    def make_bone_anchor(name, bone_name, world_pos, world_rot_euler):
        emp = bpy.data.objects.new(name, None)
        emp.empty_display_type = "ARROWS"
        emp.empty_display_size = 0.06
        bpy.context.collection.objects.link(emp)
        emp.parent = rig
        emp.parent_type = "BONE"
        emp.parent_bone = bone_name
        # Convert desired world transform into bone-tail local space
        bone = rig.data.bones[bone_name]
        bone_mat = rig.matrix_world @ bone.matrix_local
        tail_offset = Matrix.Translation((0.0, bone.length, 0.0))
        parent_world = bone_mat @ tail_offset
        desired_world = Matrix.Translation(world_pos) @ Euler(world_rot_euler, "XYZ").to_matrix().to_4x4()
        emp.matrix_basis = parent_world.inverted() @ desired_world
        anchors[name] = emp
        return emp

    # Back crowbar anchor tucked diagonally along the right side of the backpack (-X, +Y back)
    anc_crowbar = make_bone_anchor(
        "Anchor_Back_Crowbar",
        "mixamorig:Spine2",
        Vector((-0.205, 0.245, 1.18)),
        (0.24, 0.12, 0.20),
    )
    # Right hip holster anchor (-X = Viktor's right hip)
    anc_pistol = make_bone_anchor(
        "Anchor_Hip_Pistol",
        "mixamorig:Hips",
        Vector((-0.232, -0.024, 0.935)),
        (math.radians(-78.0), 0.0, math.radians(-10.0)),
    )
    # Future Co-op hand anchors
    rh = rig.data.bones["mixamorig:RightHand"]
    lh = rig.data.bones["mixamorig:LeftHand"]
    make_bone_anchor("Anchor_Hand_R", "mixamorig:RightHand", Vector(rh.tail_local), (0.0, 0.0, 0.0))
    make_bone_anchor("Anchor_Hand_L", "mixamorig:LeftHand", Vector(lh.tail_local), (0.0, 0.0, 0.0))

    # 1. Attach_Weapon_Crowbar (compact forged steel crowbar in local anchor space, Z along shaft)
    cb_parts = []
    cb_parts.append(make_beveled_box("CB_ShaftLower", (0.022, 0.020, 0.24), loc=(0, 0, -0.14), bevel=0.004, segments=1, mat=mat_grip, uv_scale=5.0))
    cb_parts.append(make_beveled_box("CB_ShaftMid", (0.020, 0.018, 0.26), loc=(0, 0, 0.10), bevel=0.004, segments=1, mat=mat_crowbar_red, uv_scale=5.0))
    cb_parts.append(make_beveled_box("CB_Hook1", (0.020, 0.018, 0.095), loc=(0, 0.032, 0.255), rot=(0.68, 0, 0), bevel=0.004, segments=1, mat=mat_metal, uv_scale=6.0))
    cb_parts.append(make_beveled_box("CB_Hook2", (0.022, 0.014, 0.090), loc=(0, 0.088, 0.275), rot=(1.42, 0, 0), bevel=0.003, segments=1, mat=mat_metal, uv_scale=6.0))
    cb_parts.append(make_beveled_box("CB_Chisel", (0.028, 0.010, 0.065), loc=(0, -0.014, -0.285), rot=(-0.38, 0, 0), bevel=0.002, segments=1, mat=mat_metal, uv_scale=6.0))
    cb_obj = join_objects(cb_parts, "Attach_Weapon_Crowbar")
    cb_obj.parent = anc_crowbar
    cb_obj.matrix_parent_inverse = Matrix.Identity(4)

    # 2. Attach_Weapon_Pistol9mm (compact 9mm service pistol seated in right holster!)
    p_parts = []
    p_parts.append(make_beveled_box("P9_Slide", (0.030, 0.195, 0.034), loc=(0, 0.045, 0.038), bevel=0.005, segments=1, mat=mat_metal, uv_scale=6.0))
    p_parts.append(make_beveled_box("P9_Frame", (0.028, 0.180, 0.022), loc=(0, 0.040, 0.014), bevel=0.004, segments=1, mat=mat_grip, uv_scale=6.0))
    p_parts.append(make_beveled_box("P9_Grip", (0.029, 0.048, 0.105), loc=(0, -0.025, -0.042), rot=(-0.22, 0, 0), bevel=0.005, segments=1, mat=mat_grip, uv_scale=6.0))
    p_parts.append(make_beveled_box("P9_TriggerGuard", (0.012, 0.048, 0.026), loc=(0, 0.034, -0.008), bevel=0.002, segments=1, mat=mat_grip, uv_scale=6.0))
    p_obj = join_objects(p_parts, "Attach_Weapon_Pistol9mm")
    p_obj.parent = anc_pistol
    p_obj.matrix_parent_inverse = Matrix.Identity(4)

    return anc_crowbar, anc_pistol, cb_obj, p_obj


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
    bpy.ops.wm.read_factory_settings(use_empty=True)

    # 1. Create normalized 1.80m MPFB Viktor anatomical mesh + mixamo_unity 64-bone rig
    body_ref, rig = create_normalized_mpfb_human(get_viktor_macro(), target_height=1.80)
    remove_helper_geometry(body_ref)
    rig.name = "Char_Survivor_Hub_Rig"
    body_ref.name = "_RefBody_Temp"
    set_smooth(body_ref, True)

    # 2. Create calibrated Character PBR Materials matching Viktor turnaround sheet (rich gritty darks, never washed-out grey!)
    mat_skin = get_or_create_char_material(
        "Mat_Char_Survivor_Skin", tex_dir, "T_Char_Survivor_Skin",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.68, normal_strength=0.60, uv_scale=(1.0, 1.0),
    )
    mat_eye = get_or_create_char_material(
        "Mat_Char_Survivor_Eye", tex_dir, "T_Char_Eye_Viktor",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.06, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    mat_brow = get_or_create_char_material(
        "Mat_Char_Survivor_Hair", tex_dir, "T_Char_KnitWool_Charcoal",
        base_tint=(0.24, 0.19, 0.15, 1.0), metallic=0.0, roughness=0.84, normal_strength=0.35, uv_scale=(4.0, 4.0),
    )
    mat_jacket = get_or_create_char_material(
        "Mat_Char_Survivor_Jacket", tex_dir, "T_Char_WaxedCanvas_Olive",
        base_tint=(0.56, 0.58, 0.48, 1.0), metallic=0.0, roughness=0.78, normal_strength=0.72, uv_scale=(2.4, 2.4),
    )
    mat_collar = get_or_create_char_material(
        "Mat_Char_Survivor_Collar", tex_dir, "T_Char_WaxedCanvas_Olive",
        base_tint=(0.42, 0.36, 0.28, 1.0), metallic=0.0, roughness=0.82, normal_strength=0.65, uv_scale=(2.8, 2.8),
    )
    mat_pants = get_or_create_char_material(
        "Mat_Char_Survivor_Pants", tex_dir, "T_Char_RipstopCargo_Slate",
        base_tint=(0.38, 0.40, 0.40, 1.0), metallic=0.0, roughness=0.82, normal_strength=0.68, uv_scale=(2.6, 2.6),
    )
    mat_rig = get_or_create_char_material(
        "Mat_Char_Survivor_Rig", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.35, 0.37, 0.39, 1.0), metallic=0.04, roughness=0.74, normal_strength=0.72, uv_scale=(3.0, 3.0),
    )
    mat_pouch = get_or_create_char_material(
        "Mat_Char_Survivor_Pouch", tex_dir, "T_Char_WaxedCanvas_Olive",
        base_tint=(0.66, 0.64, 0.52, 1.0), metallic=0.0, roughness=0.78, normal_strength=0.68, uv_scale=(2.8, 2.8),
    )
    mat_leather_rust = get_or_create_char_material(
        "Mat_Char_Survivor_PackLeather", tex_dir, "T_Char_WornLeather_Rust",
        base_tint=(0.46, 0.36, 0.29, 1.0), metallic=0.02, roughness=0.68, normal_strength=0.68, uv_scale=(2.2, 2.2),
    )
    mat_leather_dark = get_or_create_char_material(
        "Mat_Char_Survivor_BootLeather", tex_dir, "T_Char_WornLeather_Rust",
        base_tint=(0.20, 0.17, 0.15, 1.0), metallic=0.02, roughness=0.68, normal_strength=0.68, uv_scale=(2.6, 2.6),
    )
    mat_sole = get_or_create_char_material(
        "Mat_Char_Survivor_Rubber", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.30, 0.30, 0.29, 1.0), metallic=0.02, roughness=0.82, normal_strength=0.55, uv_scale=(3.2, 3.2),
    )
    mat_wool = get_or_create_char_material(
        "Mat_Char_Survivor_KnitWool", tex_dir, "T_Char_KnitWool_Charcoal",
        base_tint=(0.38, 0.40, 0.42, 1.0), metallic=0.0, roughness=0.90, normal_strength=0.82, uv_scale=(2.8, 2.8),
    )
    mat_metal = get_or_create_char_material(
        "Mat_Char_Gunmetal", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.36, 0.39, 0.42, 1.0), metallic=0.78, roughness=0.38, normal_strength=0.25, uv_scale=(3.0, 3.0),
    )
    mat_brass = get_or_create_char_material(
        "Mat_Char_BrassAmber", None, None,
        base_tint=(0.50, 0.35, 0.12, 1.0), metallic=0.72, roughness=0.38,
    )
    mat_amber_tag = get_or_create_char_material(
        "Mat_Char_QuarantineAmber", tex_dir, "T_Char_WaxedCanvas_Olive",
        base_tint=(0.76, 0.54, 0.13, 1.0), metallic=0.0, roughness=0.62, normal_strength=0.35, uv_scale=(2.0, 2.0),
    )
    mat_lamp_lens = get_or_create_char_material(
        "Mat_Char_LampEmissive", None, None,
        base_tint=(1.0, 0.92, 0.74, 1.0), metallic=0.0, roughness=0.20, emission=(1.0, 0.88, 0.64, 1.0),
    )
    mat_crowbar_red = get_or_create_char_material(
        "Mat_Char_CrowbarRed", None, None,
        base_tint=(0.24, 0.05, 0.04, 1.0), metallic=0.38, roughness=0.46,
    )

    # 3. Build L0_Body_HeadHands (strictly head & neck only: abs(x)<0.125 -> ZERO shoulder skin poking through jacket!)
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    head_obj = duplicate_mesh_obj(body_ref, "L0_HeadSkin")
    filter_faces_keep(
        head_obj,
        lambda c, f: (c.z >= 1.505) and (abs(c.x) <= 0.120) and (c.z <= (eye_l.z + 0.072) - 0.16 * (c.y - eye_l.y)),
    )
    decimate_mesh(head_obj, ratio=0.32)
    assign_mat(head_obj, mat_skin)
    set_smooth(head_obj, True)
    clean_bone_only_vgroups(head_obj)

    eye_brow_parts = build_eyeballs_and_brows(rig, body_ref, mat_eye, mat_brow)
    l0_obj = join_objects([head_obj] + eye_brow_parts, "L0_Body_HeadHands")
    l0_obj.parent = rig
    arm0 = l0_obj.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    # 4. Build L1..L4 Layered Skinned Clothing & Gear
    l1_obj = build_cargo_pants_and_gloves(
        body_ref, rig, mat_pants, mat_leather_dark, mat_rig, mat_leather_dark, mat_sole, mat_metal
    )
    l2_obj = build_field_jacket(body_ref, rig, mat_jacket, mat_collar, mat_metal)
    l3_obj = build_plate_carrier_belt_kneepads(
        l2_obj, l1_obj, body_ref, rig, mat_rig, mat_pouch, mat_leather_dark, mat_metal, mat_brass, mat_lamp_lens
    )
    l4_pack = build_survival_backpack(l2_obj, rig, mat_leather_rust, mat_pouch, mat_rig, mat_amber_tag, mat_brass)
    l4_head = build_beanie_and_gaiter(body_ref, rig, mat_wool)

    # 5. Build Bone-Parented Weapon Anchors + Modular Loadout Weapons
    anc_cb, anc_p9, wp_cb, wp_p9 = build_loadout_weapon_attachments(rig, mat_metal, mat_crowbar_red, mat_sole)

    # Remove temporary reference body mesh before animation/preview/export
    bpy.data.objects.remove(body_ref, do_unlink=True)

    # 6. Author Idle_Alert animation clip on the unified Humanoid rig
    build_survivor_idle_alert_action(rig)

    # Report exact polycount breakdown!
    export_meshes = [l0_obj, l1_obj, l2_obj, l3_obj, l4_pack, l4_head, wp_cb, wp_p9]
    total_tris = 0
    print("\n=== [ZSE SURVIVOR POLYCOUNT REPORT] ===")
    for o in export_meshes:
        tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
        total_tris += tris
        print(f"  {o.name:28s}: {tris:6d} tris | mats={[m.name for m in o.data.materials]}")
    print(f"  TOTAL                       : {total_tris:6d} tris (target: 8,000 - 15,000)\n")

    # 7. Visual Quality Gate: Render Cycles Studio Preview (Front, Side, 3/4, Face Close-up) in Idle_Alert pose!
    if preview_dir:
        render_preview_views(preview_dir, "Preview_Survivor_Hub", pose_frame=16)

    # Reset pose to frame 1 before export (FBX exports clean A-pose rest skeleton + Idle_Alert animation!)
    bpy.context.scene.frame_set(1)

    # 8. Export Unity-Ready Rigged FBX (facing -Y in Blender -> native +Z forward in Unity!)
    os.makedirs(out_dir, exist_ok=True)
    fbx_path = os.path.join(out_dir, "Char_Survivor_Hub.fbx")
    bpy.ops.object.select_all(action="DESELECT")
    for o in [rig, l0_obj, l1_obj, l2_obj, l3_obj, l4_pack, l4_head, anc_cb, anc_p9, wp_cb, wp_p9]:
        o.select_set(True)
    # Also select hand anchors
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
        use_mesh_modifiers=True,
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
