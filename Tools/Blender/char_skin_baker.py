"""
ZSE Character Skin & Eye Texture Baker (Blender 5.0 Cycles + NumPy/Pillow)
Generates anatomical landmark-aligned 2K PBR skin textures directly on the MPFB
human base mesh UVMap (zero projection blur, zero lighting artifacts, real Cycles AO):
  - T_Char_Survivor_Skin_Albedo.png / _Normal.png / _MetallicSmoothness.png / _AO.png
  - T_Char_Eye_Viktor_Albedo.png (512x512 realistic hazel-grey iris + natural sclera)

Run via:
  blender --background --python Tools/Blender/char_skin_baker.py -- <tex_out_dir>
"""

import math
import os
import sys
import bpy
import numpy as np
from mathutils import Vector

from bl_ext.user_default.mpfb.services.humanservice import HumanService
from bl_ext.user_default.mpfb.services.targetservice import TargetService


def get_viktor_macro():
    return {
        "gender": 1.0,
        "age": 0.56,
        "muscle": 0.72,
        "weight": 0.52,
        "proportions": 0.55,
        "height": 0.57,
        "cupsize": 0.5,
        "firmness": 0.5,
        "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
    }


def create_normalized_mpfb_human(macro_dict, target_height=1.80):
    """Creates MPFB human + mixamo_unity rig normalized to exact target_height with feet at Z=0."""
    h = HumanService.create_human(
        mask_helpers=True,
        detailed_helpers=True,
        extra_vertex_groups=True,
        feet_on_ground=False,
        scale=0.1,
        macro_detail_dict=macro_dict,
    )
    rig = HumanService.add_builtin_rig(h, "mixamo_unity", import_weights=True)
    HumanService.refit(rig)
    TargetService.bake_targets(h)

    helper_idxs = {
        h.vertex_groups[n].index
        for n in ("HelperGeometry", "JointCubes")
        if n in h.vertex_groups
    }
    body_zs = [
        v.co.z
        for v in h.data.vertices
        if not any(g.group in helper_idxs and g.weight > 0.5 for g in v.groups)
    ]
    min_z = min(body_zs)
    max_z = max(body_zs)
    scale_f = target_height / max(0.1, (max_z - min_z))

    for v in h.data.vertices:
        v.co.x *= scale_f
        v.co.y *= scale_f
        v.co.z = (v.co.z - min_z) * scale_f
    h.data.update()

    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for eb in rig.data.edit_bones:
        if eb.name == "mixamorig:Root":
            eb.head = (0.0, 0.0, 0.0)
            eb.tail = (0.0, 0.0, 0.15)
        else:
            eb.head = (
                eb.head.x * scale_f,
                eb.head.y * scale_f,
                (eb.head.z - min_z) * scale_f,
            )
            eb.tail = (
                eb.tail.x * scale_f,
                eb.tail.y * scale_f,
                (eb.tail.z - min_z) * scale_f,
            )
    bpy.ops.object.mode_set(mode="OBJECT")
    return h, rig


def remove_helper_geometry(obj):
    """Permanently removes HelperGeometry & JointCubes vertices and drops mask modifiers."""
    for mod in list(obj.modifiers):
        if mod.type == "MASK":
            obj.modifiers.remove(mod)

    helper_idxs = {
        obj.vertex_groups[n].index
        for n in ("HelperGeometry", "JointCubes")
        if n in obj.vertex_groups
    }
    if not helper_idxs:
        return

    import bmesh

    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    dvert_layer = bm.verts.layers.deform.active
    to_del = []
    if dvert_layer is not None:
        for v in bm.verts:
            dv = v[dvert_layer]
            if any(idx in dv and dv[idx] > 0.5 for idx in helper_idxs):
                to_del.append(v)
    if to_del:
        bmesh.ops.delete(bm, geom=to_del, context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def paint_anatomical_face_masks(obj, rig):
    """
    Paints vertex color attributes on the MPFB body mesh using exact 3D bone/vgroup landmarks:
      - 'MaskFacial1': R=stubble_beard, G=eyebrows, B=lips, A=cheek_nose_warmth
      - 'MaskFacial2': R=under_eye_shadow, G=scalp_hairline, B=ear_warmth, A=neck_grime
    """
    mesh = obj.data
    n_verts = len(mesh.vertices)

    left_eye = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    right_eye = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    eye_z = 0.5 * (left_eye.z + right_eye.z)
    eye_x = abs(left_eye.x)
    eye_y = left_eye.y
    head_base = Vector(rig.data.bones["mixamorig:Head"].head_local)
    neck_base = Vector(rig.data.bones["mixamorig:Neck"].head_local)

    def vgroup_weights(name):
        arr = np.zeros(n_verts, dtype=np.float32)
        if name not in obj.vertex_groups:
            return arr
        idx = obj.vertex_groups[name].index
        for v in mesh.vertices:
            for g in v.groups:
                if g.group == idx:
                    arr[v.index] = g.weight
                    break
        return arr

    lips_w = vgroup_weights("lips")
    ears_w = vgroup_weights("ears")
    scalp_w = vgroup_weights("scalp")

    # Find exact lip center Z and Y
    lip_pts = [v.co for v in mesh.vertices if lips_w[v.index] > 0.5]
    lip_z = sum(p.z for p in lip_pts) / max(1, len(lip_pts)) if lip_pts else (eye_z - 0.068)
    lip_y = sum(p.y for p in lip_pts) / max(1, len(lip_pts)) if lip_pts else (eye_y - 0.015)

    def smoothstep(e0, e1, x):
        t = max(0.0, min(1.0, (x - e0) / (e1 - e0 + 1e-8)))
        return t * t * (3.0 - 2.0 * t)

    def gauss(val, center, sigma):
        d = (val - center) / max(1e-5, sigma)
        return math.exp(-0.5 * d * d)

    # Create Float Color attributes on CORNER domain (works cleanly in Cycles ShaderNodeAttribute)
    ca1 = mesh.color_attributes.get("MaskFacial1") or mesh.color_attributes.new("MaskFacial1", "FLOAT_COLOR", "CORNER")
    ca2 = mesh.color_attributes.get("MaskFacial2") or mesh.color_attributes.new("MaskFacial2", "FLOAT_COLOR", "CORNER")

    v_mask1 = np.zeros((n_verts, 4), dtype=np.float32)
    v_mask2 = np.zeros((n_verts, 4), dtype=np.float32)

    for v in mesh.vertices:
        p = v.co
        ax = abs(p.x)
        # Front-facing factor (face looks toward -Y)
        front = smoothstep(-0.04, -0.10, p.y)

        # 1. Realistic Rugged 4-Day Stubble Beard (tight ellipse around mouth seam -> ZERO pale halo!)
        cheek_top_z = lip_z + 0.020 + 0.42 * ax
        below_cheek = 1.0 - smoothstep(cheek_top_z - 0.010, cheek_top_z + 0.010, p.z)
        above_neck = smoothstep(neck_base.z + 0.030, neck_base.z + 0.062, p.z)
        front_jaw = smoothstep(-0.014, -0.060, p.y)
        mustache = gauss(p.z, lip_z + 0.012, 0.0085) * (1.0 - smoothstep(0.024, 0.038, ax)) * smoothstep(-0.105, -0.130, p.y)
        chin_boost = gauss(p.z, lip_z - 0.024, 0.026) * (1.0 - smoothstep(0.028, 0.062, ax)) * smoothstep(-0.085, -0.118, p.y)
        sideburn = smoothstep(0.050, 0.064, ax) * (1.0 - smoothstep(0.088, 0.098, ax)) * smoothstep(lip_z - 0.01, eye_z + 0.005, p.z) * (1.0 - smoothstep(eye_z + 0.015, eye_z + 0.030, p.z)) * smoothstep(-0.082, -0.052, p.y) * smoothstep(-0.018, -0.052, p.y)
        # Tight elliptical mouth cutout ONLY over the actual lips (width ~2.5cm half, height ~0.75cm half!)
        mouth_r = math.sqrt((ax / 0.023) ** 2 + ((p.z - lip_z) / 0.0062) ** 2)
        lip_cut = smoothstep(0.75, 1.05, mouth_r)
        stubble = min(1.0, max(below_cheek * above_neck * front_jaw * 0.96 + chin_boost * 0.42, mustache * 1.0, sideburn * 0.92)) * lip_cut

        # 2. Crisp Natural Masculine Eyebrows (dark defined brow arch matching Viktor turnaround!)
        brow_arch_z = eye_z + 0.0178 + 0.0036 * math.sin(min(math.pi, max(0.0, (ax - 0.010) / 0.040 * math.pi)))
        brow_x = smoothstep(0.009, 0.013, ax) * (1.0 - smoothstep(0.043, 0.052, ax))
        brow_z = gauss(p.z, brow_arch_z, 0.0036)
        brow_y = smoothstep(-0.105, -0.122, p.y)
        eyebrow = min(1.0, (brow_x * brow_z * brow_y) * 1.85)

        # 3. Natural Muted Masculine Lips (strictly inside tight lip ellipse!)
        lips = (1.0 - smoothstep(0.70, 1.08, mouth_r)) * smoothstep(-0.125, -0.145, p.y)

        # 4. Cheek, Nose Bridge & Brow Warmth
        nose_warm = gauss(ax, 0.0, 0.016) * gauss(p.z, eye_z - 0.024, 0.020) * smoothstep(-0.118, -0.152, p.y)
        cheek_warm = gauss(ax, 0.040, 0.022) * gauss(p.z, eye_z - 0.025, 0.018) * front
        warmth = min(1.0, nose_warm * 0.78 + cheek_warm * 0.68)

        # 5. Eyelid Lash-Line & Orbital Socket Depth (frames eyes realistically!)
        eye_dist = math.sqrt((ax - eye_x) ** 2 + ((p.z - (eye_z - 0.002)) * 1.45) ** 2)
        under_eye = min(1.0, (math.exp(-0.5 * (eye_dist / 0.018) ** 2) * 0.75 + math.exp(-0.5 * (eye_dist / 0.010) ** 2) * 0.65) * smoothstep(-0.110, -0.130, p.y))

        # 6. Short Cropped Dark Hairline / Temples (visible around beanie edges & nape)
        nape_hair = (1.0 - smoothstep(-0.04, -0.01, p.y)) * smoothstep(head_base.z - 0.015, head_base.z + 0.020, p.z)
        hairline = min(1.0, max(scalp_w[v.index], nape_hair * 0.85))

        # 7. Ear warmth
        ear_w = smoothstep(0.2, 0.8, ears_w[v.index])

        # 8. Neck & lower face subtle weathering/grime
        neck_grime = (1.0 - smoothstep(neck_base.z + 0.01, head_base.z + 0.03, p.z)) * smoothstep(neck_base.z - 0.08, neck_base.z + 0.02, p.z)

        v_mask1[v.index] = (stubble, eyebrow, lips, warmth)
        v_mask2[v.index] = (under_eye, hairline, ear_w, neck_grime)

    # Write to CORNER domain
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            ca1.data[li].color = tuple(v_mask1[vi])
            ca2.data[li].color = tuple(v_mask2[vi])


def build_viktor_skin_shader(mat):
    """Creates a multi-zone realistic Clean-Gritty European skin shader in Cycles for baking."""
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    # Attributes
    attr1 = nt.nodes.new("ShaderNodeAttribute")
    attr1.attribute_name = "MaskFacial1"
    sep1 = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(attr1.outputs["Color"], sep1.inputs["Color"])

    attr2 = nt.nodes.new("ShaderNodeAttribute")
    attr2.attribute_name = "MaskFacial2"
    sep2 = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(attr2.outputs["Color"], sep2.inputs["Color"])

    texcoord = nt.nodes.new("ShaderNodeTexCoord")

    # Multi-scale organic skin tone mottling (Object coords in meters)
    noise_macro = nt.nodes.new("ShaderNodeTexNoise")
    noise_macro.inputs["Scale"].default_value = 26.0
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.6
    nt.links.new(texcoord.outputs["Object"], noise_macro.inputs["Vector"])

    noise_pores = nt.nodes.new("ShaderNodeTexNoise")
    noise_pores.inputs["Scale"].default_value = 420.0
    noise_pores.inputs["Detail"].default_value = 8.0
    noise_pores.inputs["Roughness"].default_value = 0.65
    nt.links.new(texcoord.outputs["Object"], noise_pores.inputs["Vector"])

    noise_stubble = nt.nodes.new("ShaderNodeTexNoise")
    noise_stubble.inputs["Scale"].default_value = 680.0
    noise_stubble.inputs["Detail"].default_value = 10.0
    noise_stubble.inputs["Roughness"].default_value = 0.72
    nt.links.new(texcoord.outputs["Object"], noise_stubble.inputs["Vector"])

    # Base weathered European skin (rich masculine olive-tan, avoids washed-out peach)
    mix_base = nt.nodes.new("ShaderNodeMix")
    mix_base.data_type = "RGBA"
    mix_base.inputs["A"].default_value = (0.37, 0.205, 0.138, 1.0)
    mix_base.inputs["B"].default_value = (0.26, 0.138, 0.092, 1.0)
    nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])

    # Warmth on nose, cheeks, ears (subtle weathered windburn)
    math_warm = nt.nodes.new("ShaderNodeMath")
    math_warm.operation = "MAXIMUM"
    nt.links.new(attr1.outputs["Alpha"], math_warm.inputs[0])
    nt.links.new(sep2.outputs["Blue"], math_warm.inputs[1])

    warm_scale = nt.nodes.new("ShaderNodeMath")
    warm_scale.operation = "MULTIPLY"
    warm_scale.inputs[1].default_value = 0.34
    nt.links.new(math_warm.outputs["Value"], warm_scale.inputs[0])

    mix_warm = nt.nodes.new("ShaderNodeMix")
    mix_warm.data_type = "RGBA"
    mix_warm.inputs["B"].default_value = (0.42, 0.138, 0.102, 1.0)
    nt.links.new(warm_scale.outputs["Value"], mix_warm.inputs["Factor"])
    nt.links.new(mix_base.outputs["Result"], mix_warm.inputs["A"])

    # Tired under-eye & orbital socket + lash rim depth
    eye_scale = nt.nodes.new("ShaderNodeMath")
    eye_scale.operation = "MULTIPLY"
    eye_scale.inputs[1].default_value = 0.56
    nt.links.new(sep2.outputs["Red"], eye_scale.inputs[0])

    mix_eye = nt.nodes.new("ShaderNodeMix")
    mix_eye.data_type = "RGBA"
    mix_eye.inputs["B"].default_value = (0.11, 0.062, 0.050, 1.0)
    nt.links.new(eye_scale.outputs["Value"], mix_eye.inputs["Factor"])
    nt.links.new(mix_warm.outputs["Result"], mix_eye.inputs["A"])

    # Natural weathered masculine lips (warm muted skin-rose, blends smoothly with stubble)
    lip_scale = nt.nodes.new("ShaderNodeMath")
    lip_scale.operation = "MULTIPLY"
    lip_scale.inputs[1].default_value = 0.62
    nt.links.new(sep1.outputs["Blue"], lip_scale.inputs[0])

    mix_lips = nt.nodes.new("ShaderNodeMix")
    mix_lips.data_type = "RGBA"
    mix_lips.inputs["B"].default_value = (0.21, 0.088, 0.072, 1.0)
    nt.links.new(lip_scale.outputs["Value"], mix_lips.inputs["Factor"])
    nt.links.new(mix_eye.outputs["Result"], mix_lips.inputs["A"])

    # Rugged 4-Day Stubble Beard (unmistakable dark-brown European beard stubble!)
    stubble_grain = nt.nodes.new("ShaderNodeMapRange")
    stubble_grain.inputs["From Min"].default_value = 0.25
    stubble_grain.inputs["From Max"].default_value = 0.75
    stubble_grain.inputs["To Min"].default_value = 0.62
    stubble_grain.inputs["To Max"].default_value = 1.0
    nt.links.new(noise_stubble.outputs["Fac"], stubble_grain.inputs["Value"])

    stubble_fac = nt.nodes.new("ShaderNodeMath")
    stubble_fac.operation = "MULTIPLY"
    nt.links.new(sep1.outputs["Red"], stubble_fac.inputs[0])
    nt.links.new(stubble_grain.outputs["Result"], stubble_fac.inputs[1])

    stubble_str = nt.nodes.new("ShaderNodeMath")
    stubble_str.operation = "MULTIPLY"
    stubble_str.inputs[1].default_value = 0.92
    nt.links.new(stubble_fac.outputs["Value"], stubble_str.inputs[0])

    mix_stubble = nt.nodes.new("ShaderNodeMix")
    mix_stubble.data_type = "RGBA"
    mix_stubble.inputs["B"].default_value = (0.032, 0.022, 0.017, 1.0)
    nt.links.new(stubble_str.outputs["Value"], mix_stubble.inputs["Factor"])
    nt.links.new(mix_lips.outputs["Result"], mix_stubble.inputs["A"])

    # Crisp dark masculine Eyebrows (rich dark espresso-brown, cleanly legible under bunker lighting!)
    brow_sharp = nt.nodes.new("ShaderNodeMapRange")
    brow_sharp.inputs["From Min"].default_value = 0.22
    brow_sharp.inputs["From Max"].default_value = 0.52
    brow_sharp.inputs["To Min"].default_value = 0.0
    brow_sharp.inputs["To Max"].default_value = 0.99
    nt.links.new(sep1.outputs["Green"], brow_sharp.inputs["Value"])

    mix_brow = nt.nodes.new("ShaderNodeMix")
    mix_brow.data_type = "RGBA"
    mix_brow.inputs["B"].default_value = (0.007, 0.005, 0.004, 1.0)
    nt.links.new(brow_sharp.outputs["Result"], mix_brow.inputs["Factor"])
    nt.links.new(mix_stubble.outputs["Result"], mix_brow.inputs["A"])

    # Short cropped dark hair on scalp/temples/nape
    hair_str = nt.nodes.new("ShaderNodeMath")
    hair_str.operation = "MULTIPLY"
    hair_str.inputs[1].default_value = 0.90
    nt.links.new(sep2.outputs["Green"], hair_str.inputs[0])

    mix_hair = nt.nodes.new("ShaderNodeMix")
    mix_hair.data_type = "RGBA"
    mix_hair.inputs["B"].default_value = (0.052, 0.042, 0.036, 1.0)
    nt.links.new(hair_str.outputs["Value"], mix_hair.inputs["Factor"])
    nt.links.new(mix_brow.outputs["Result"], mix_hair.inputs["A"])

    # Subtle skin pore micro-contrast in Albedo
    pore_mix = nt.nodes.new("ShaderNodeMix")
    pore_mix.data_type = "RGBA"
    pore_mix.blend_type = "MULTIPLY"
    pore_mix.inputs["Factor"].default_value = 0.14
    nt.links.new(mix_hair.outputs["Result"], pore_mix.inputs["A"])
    nt.links.new(noise_pores.outputs["Fac"], pore_mix.inputs["B"])

    # Subtle Cycles Ambient Occlusion baked gently into cavities (nostrils, eyelids, ears, under-chin)
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.inputs["Distance"].default_value = 0.045
    ao_ramp = nt.nodes.new("ShaderNodeMapRange")
    ao_ramp.inputs["From Min"].default_value = 0.25
    ao_ramp.inputs["From Max"].default_value = 1.0
    ao_ramp.inputs["To Min"].default_value = 0.62
    ao_ramp.inputs["To Max"].default_value = 1.0
    nt.links.new(ao.outputs["AO"], ao_ramp.inputs["Value"])

    ao_tint = nt.nodes.new("ShaderNodeMix")
    ao_tint.data_type = "RGBA"
    ao_tint.inputs["A"].default_value = (0.28, 0.12, 0.09, 1.0)  # warm dark fleshy cavity shadow (never muddy grey!)
    ao_tint.inputs["B"].default_value = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao_ramp.outputs["Result"], ao_tint.inputs["Factor"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.data_type = "RGBA"
    final_albedo.blend_type = "MULTIPLY"
    final_albedo.inputs["Factor"].default_value = 0.80
    nt.links.new(pore_mix.outputs["Result"], final_albedo.inputs["A"])
    nt.links.new(ao_tint.outputs["Result"], final_albedo.inputs["B"])

    nt.links.new(final_albedo.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.68

    # Micro skin-pore + stubble Bump for Tangent Normal baking
    bump_comb = nt.nodes.new("ShaderNodeMath")
    bump_comb.operation = "MULTIPLY_ADD"
    bump_comb.inputs[1].default_value = 0.45
    nt.links.new(noise_pores.outputs["Fac"], bump_comb.inputs[0])
    nt.links.new(stubble_fac.outputs["Value"], bump_comb.inputs[2])

    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.18
    bump.inputs["Distance"].default_value = 0.0015
    nt.links.new(bump_comb.outputs["Value"], bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    return nt, bsdf, final_albedo, ao


def bake_cycles_image(obj, nt, source_socket, out_path, res=2048, bake_type="EMIT", colorspace="sRGB"):
    """Bakes a socket (via temporary Emission or Normal/AO) on obj's active UVMap."""
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 16 if bake_type in ("AO", "EMIT") else 8
    scene.cycles.use_denoising = False

    img = bpy.data.images.new(name="BakeTmp", width=res, height=res, alpha=False)
    img.colorspace_settings.name = colorspace

    tex_node = nt.nodes.new("ShaderNodeTexImage")
    tex_node.image = img
    for n in nt.nodes:
        n.select = False
    tex_node.select = True
    nt.nodes.active = tex_node

    out_node = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
    old_links = [(l.from_socket, l.to_socket) for l in out_node.inputs["Surface"].links]

    emit_node = None
    if bake_type == "EMIT" and source_socket is not None:
        emit_node = nt.nodes.new("ShaderNodeEmission")
        nt.links.new(source_socket, emit_node.inputs["Color"])
        nt.links.new(emit_node.outputs["Emission"], out_node.inputs["Surface"])

    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    scene.render.bake.margin = 16
    scene.render.bake.use_clear = True
    if bake_type == "NORMAL":
        scene.render.bake.normal_space = "TANGENT"
        scene.render.bake.normal_r = "POS_X"
        scene.render.bake.normal_g = "POS_Y"  # OpenGL (+Y up) for Unity URP!
        scene.render.bake.normal_b = "POS_Z"
        bpy.ops.object.bake(type="NORMAL")
    elif bake_type == "AO":
        bpy.ops.object.bake(type="AO")
    else:
        bpy.ops.object.bake(type="EMIT")

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    img.filepath_raw = out_path
    img.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.color_depth = "8"
    img.save_render(out_path, scene=scene)

    # Restore links & cleanup
    for l in list(out_node.inputs["Surface"].links):
        nt.links.remove(l)
    for f_s, t_s in old_links:
        nt.links.new(f_s, t_s)
    if emit_node:
        nt.nodes.remove(emit_node)
    nt.nodes.remove(tex_node)
    bpy.data.images.remove(img)
    print(f"[BAKE OK] {out_path} ({res}x{res}, {bake_type})")


def _save_np_image_bpy(arr_rgba_float, out_path, colorspace="sRGB", has_alpha=False):
    """Saves a (H, W, 4) float32 [0..1] array (top-down row 0=top) to PNG using bpy.data.images."""
    h, w, _ = arr_rgba_float.shape
    flipped = np.flipud(arr_rgba_float)
    img = bpy.data.images.new("TmpSave", width=w, height=h, alpha=has_alpha)
    img.colorspace_settings.name = colorspace
    img.pixels.foreach_set(np.clip(flipped, 0.0, 1.0).ravel())
    img.filepath_raw = out_path
    img.file_format = "PNG"
    scene = bpy.context.scene
    scene.render.image_settings.color_mode = "RGBA" if has_alpha else "RGB"
    scene.render.image_settings.color_depth = "8"
    img.save_render(out_path, scene=scene)
    bpy.data.images.remove(img)


def generate_eye_texture(out_path, size=512, iris_rgb=(0.36, 0.40, 0.34), sclera_rgb=(0.86, 0.83, 0.80), zombie_mode=False):
    """Generates a realistic polar eye texture (iris centered at UV (0.5, 0.5)) using NumPy + bpy."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32) / float(size)
    dx = (xx - 0.5) * 2.0
    dy = (yy - 0.5) * 2.0
    r = np.sqrt(dx * dx + dy * dy)
    ang = np.arctan2(dy, dx)

    sclera = np.array(sclera_rgb, dtype=np.float32)[None, None, :]
    edge_tint = np.clip((r - 0.36) / 0.64, 0.0, 1.0)[:, :, None]
    vein_tint = np.array([0.74, 0.54, 0.52] if not zombie_mode else [0.58, 0.30, 0.28], dtype=np.float32)[None, None, :]
    img = sclera * (1.0 - edge_tint * 0.28) + vein_tint * (edge_tint * 0.28)

    iris_r = 0.48
    pupil_r = 0.19 if not zombie_mode else 0.14

    fibers = (
        0.5
        + 0.25 * np.sin(ang * 38.0 + np.sin(ang * 11.0) * 1.4)
        + 0.15 * np.sin(ang * 79.0 - r * 28.0)
        + 0.10 * np.cos(ang * 127.0)
    )
    iris_col = np.array(iris_rgb, dtype=np.float32)[None, None, :]
    iris_inner = iris_col * np.array([1.25, 1.05, 0.85], dtype=np.float32)[None, None, :]
    radial_t = np.clip((r - pupil_r) / max(1e-4, (iris_r - pupil_r)), 0.0, 1.0)[:, :, None]
    iris_shaded = (iris_inner * (1.0 - radial_t) + iris_col * radial_t) * (0.76 + 0.42 * fibers[:, :, None])

    limbal = np.exp(-0.5 * ((r - (iris_r - 0.015)) / 0.018) ** 2)[:, :, None]
    iris_shaded *= (1.0 - limbal * 0.58)

    iris_mask = np.clip((iris_r + 0.012 - r) / 0.022, 0.0, 1.0)[:, :, None]
    img = img * (1.0 - iris_mask) + iris_shaded * iris_mask

    pupil_mask = np.clip((pupil_r + 0.008 - r) / 0.014, 0.0, 1.0)[:, :, None]
    pupil_col = np.array([0.02, 0.02, 0.025] if not zombie_mode else [0.22, 0.24, 0.22], dtype=np.float32)[None, None, :]
    img = img * (1.0 - pupil_mask) + pupil_col * pupil_mask

    rgba = np.ones((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = img
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    _save_np_image_bpy(rgba, out_path, colorspace="sRGB", has_alpha=False)
    print(f"[EYE OK] {out_path}")


def generate_skin_metallic_smoothness(albedo_path, ao_path, out_path):
    """Generates Unity URP MetallicSmoothness (RGB=0 metallic, A=organic skin smoothness 0.14..0.34)."""
    img_alb = bpy.data.images.load(albedo_path)
    img_ao = bpy.data.images.load(ao_path)
    w, h = img_alb.size[0], img_alb.size[1]
    alb = np.array(img_alb.pixels[:], dtype=np.float32).reshape((h, w, 4))
    ao = np.array(img_ao.pixels[:], dtype=np.float32).reshape((h, w, 4))[:, :, 0]
    lum = 0.299 * alb[:, :, 0] + 0.587 * alb[:, :, 1] + 0.114 * alb[:, :, 2]
    smooth = np.clip(0.14 + 0.22 * lum * ao, 0.12, 0.36)

    out_img = bpy.data.images.new("TmpMS", width=w, height=h, alpha=True)
    out_img.colorspace_settings.name = "Non-Color"
    rgba = np.zeros((h, w, 4), dtype=np.float32)
    rgba[:, :, 3] = smooth
    out_img.pixels.foreach_set(rgba.ravel())
    out_img.filepath_raw = out_path
    out_img.file_format = "PNG"
    scene = bpy.context.scene
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    out_img.save_render(out_path, scene=scene)
    bpy.data.images.remove(out_img)
    bpy.data.images.remove(img_alb)
    bpy.data.images.remove(img_ao)
    print(f"[MS OK] {out_path}")


def bake_survivor_skin_set(tex_out_dir):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    h, rig = create_normalized_mpfb_human(get_viktor_macro(), target_height=1.80)
    remove_helper_geometry(h)

    # Smooth shading on skin
    for p in h.data.polygons:
        p.use_smooth = True

    paint_anatomical_face_masks(h, rig)

    mat = bpy.data.materials.new("Mat_Bake_ViktorSkin")
    h.data.materials.clear()
    h.data.materials.append(mat)
    nt, bsdf, final_albedo, ao_node = build_viktor_skin_shader(mat)

    albedo_p = os.path.join(tex_out_dir, "T_Char_Survivor_Skin_Albedo.png")
    normal_p = os.path.join(tex_out_dir, "T_Char_Survivor_Skin_Normal.png")
    ao_p = os.path.join(tex_out_dir, "T_Char_Survivor_Skin_AO.png")
    ms_p = os.path.join(tex_out_dir, "T_Char_Survivor_Skin_MetallicSmoothness.png")
    eye_p = os.path.join(tex_out_dir, "T_Char_Eye_Viktor_Albedo.png")

    bake_cycles_image(h, nt, final_albedo.outputs["Result"], albedo_p, res=2048, bake_type="EMIT", colorspace="sRGB")
    bake_cycles_image(h, nt, None, normal_p, res=2048, bake_type="NORMAL", colorspace="Non-Color")
    bake_cycles_image(h, nt, None, ao_p, res=2048, bake_type="AO", colorspace="Non-Color")

    generate_skin_metallic_smoothness(albedo_p, ao_p, ms_p)
    generate_eye_texture(eye_p, size=512, iris_rgb=(0.24, 0.28, 0.22), sclera_rgb=(0.82, 0.79, 0.76), zombie_mode=False)


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else os.path.abspath("Assets/_Project/Art/Textures/Characters")
    os.makedirs(out_dir, exist_ok=True)
    bake_survivor_skin_set(out_dir)


if __name__ == "__main__":
    main()
