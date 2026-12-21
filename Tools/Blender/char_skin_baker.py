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


def get_zombie_walker_macro():
    return {
        "gender": 1.0,
        "age": 0.72,
        "muscle": 0.42,
        "weight": 0.36,
        "proportions": 0.50,
        "height": 0.54,
        "cupsize": 0.5,
        "firmness": 0.5,
        "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
    }


def get_zombie_runner_macro():
    return {
        "gender": 1.0,
        "age": 0.48,
        "muscle": 0.56,
        "weight": 0.24,
        "proportions": 0.48,
        "height": 0.48,
        "cupsize": 0.5,
        "firmness": 0.5,
        "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
    }


def get_zombie_howler_macro():
    return {
        "gender": 1.0,
        "age": 0.78,
        "muscle": 0.22,
        "weight": 0.06,
        "proportions": 0.45,
        "height": 0.58,
        "cupsize": 0.5,
        "firmness": 0.5,
        "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
    }


def get_zombie_riot_macro():
    return {
        "gender": 1.0,
        "age": 0.56,
        "muscle": 0.78,
        "weight": 0.62,
        "proportions": 0.56,
        "height": 0.56,
        "cupsize": 0.5,
        "firmness": 0.5,
        "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
    }


def get_zombie_crawler_macro():
    return {
        "gender": 1.0,
        "age": 0.52,
        "muscle": 0.34,
        "weight": 0.18,
        "proportions": 0.44,
        "height": 0.36,
        "cupsize": 0.5,
        "firmness": 0.5,
        "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
    }


def get_zombie_bruiser_macro():
    return {
        "gender": 1.0,
        "age": 0.60,
        "muscle": 0.92,
        "weight": 0.88,
        "proportions": 0.62,
        "height": 0.72,
        "cupsize": 0.5,
        "firmness": 0.5,
        "race": {"asian": 0.0, "caucasian": 1.0, "african": 0.0},
    }


def get_raider_macro():
    return {
        "gender": 1.0,
        "age": 0.52,
        "muscle": 0.68,
        "weight": 0.48,
        "proportions": 0.54,
        "height": 0.56,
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

        # 1. Clean Subtle Groomed Short Stubble (tightly along jaw/chin/mustache ONLY -> never muddy smudges on cheeks!)
        cheek_top_z = lip_z + 0.008 + 0.28 * ax
        below_cheek = 1.0 - smoothstep(cheek_top_z - 0.009, cheek_top_z + 0.009, p.z)
        above_neck = smoothstep(neck_base.z + 0.044, neck_base.z + 0.070, p.z)
        front_jaw = smoothstep(-0.024, -0.072, p.y)
        mustache = gauss(p.z, lip_z + 0.011, 0.0068) * (1.0 - smoothstep(0.020, 0.032, ax)) * smoothstep(-0.110, -0.132, p.y)
        chin_boost = gauss(p.z, lip_z - 0.024, 0.022) * (1.0 - smoothstep(0.024, 0.050, ax)) * smoothstep(-0.095, -0.122, p.y)
        sideburn = smoothstep(0.054, 0.066, ax) * (1.0 - smoothstep(0.088, 0.096, ax)) * smoothstep(lip_z, eye_z + 0.004, p.z) * (1.0 - smoothstep(eye_z + 0.012, eye_z + 0.024, p.z)) * smoothstep(-0.080, -0.054, p.y) * smoothstep(-0.022, -0.052, p.y)
        mouth_r = math.sqrt((ax / 0.022) ** 2 + ((p.z - lip_z) / 0.0062) ** 2)
        lip_cut = smoothstep(0.75, 1.05, mouth_r)
        stubble = min(1.0, max(below_cheek * above_neck * front_jaw * 0.72 + chin_boost * 0.25, mustache * 0.75, sideburn * 0.65)) * lip_cut

        # 2. Slim, Natural, Tapered Masculine Eyebrows sitting right on the brow ridge (ZERO thick fuzzy blocks!)
        brow_t = max(0.0, min(1.0, (ax - 0.012) / 0.036))
        brow_arch_z = eye_z + 0.0148 + 0.0032 * math.sin(brow_t * math.pi)
        brow_taper = 1.0 - 0.55 * (brow_t ** 1.8)
        brow_x = smoothstep(0.011, 0.015, ax) * (1.0 - smoothstep(0.044, 0.051, ax))
        brow_z = gauss(p.z, brow_arch_z, 0.0021 * brow_taper)
        brow_y = smoothstep(-0.108, -0.124, p.y)
        eyebrow = min(1.0, (brow_x * brow_z * brow_y) * 1.45)

        # 3. Natural Muted Masculine Lips (strictly inside tight lip ellipse!)
        lips = (1.0 - smoothstep(0.70, 1.08, mouth_r)) * smoothstep(-0.125, -0.145, p.y)

        # 4. Subtle Natural Cheek & Nose Vitality
        nose_warm = gauss(ax, 0.0, 0.015) * gauss(p.z, eye_z - 0.024, 0.018) * smoothstep(-0.120, -0.152, p.y)
        cheek_warm = gauss(ax, 0.040, 0.022) * gauss(p.z, eye_z - 0.025, 0.018) * front
        warmth = min(1.0, nose_warm * 0.45 + cheek_warm * 0.40)

        # 5. Very Gentle Natural Eyelid Crease (NO dark raccoon circles!)
        eye_dist = math.sqrt((ax - eye_x) ** 2 + ((p.z - (eye_z + 0.001)) * 1.6) ** 2)
        under_eye = min(1.0, math.exp(-0.5 * (eye_dist / 0.012) ** 2) * smoothstep(-0.115, -0.132, p.y))

        # 6. Short Cropped Dark Hairline ONLY on BACK of head (+Y > 0.0) & scalp (NEVER across front face -Y!)
        nape_hair = smoothstep(-0.015, 0.025, p.y) * smoothstep(head_base.z - 0.020, head_base.z + 0.015, p.z)
        hairline = min(1.0, max(scalp_w[v.index] * smoothstep(-0.095, -0.060, p.y), nape_hair * 0.85))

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

    # Clean, Natural, Even European Skin Tone (no patchy dirt/soot blotches!)
    mix_base = nt.nodes.new("ShaderNodeMix")
    mix_base.data_type = "RGBA"
    mix_base.inputs["A"].default_value = (0.46, 0.275, 0.195, 1.0)
    mix_base.inputs["B"].default_value = (0.39, 0.225, 0.158, 1.0)
    nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])

    # Gentle natural cheek & nose warmth
    math_warm = nt.nodes.new("ShaderNodeMath")
    math_warm.operation = "MAXIMUM"
    nt.links.new(attr1.outputs["Alpha"], math_warm.inputs[0])
    nt.links.new(sep2.outputs["Blue"], math_warm.inputs[1])

    warm_scale = nt.nodes.new("ShaderNodeMath")
    warm_scale.operation = "MULTIPLY"
    warm_scale.inputs[1].default_value = 0.22
    nt.links.new(math_warm.outputs["Value"], warm_scale.inputs[0])

    mix_warm = nt.nodes.new("ShaderNodeMix")
    mix_warm.data_type = "RGBA"
    mix_warm.inputs["B"].default_value = (0.48, 0.195, 0.145, 1.0)
    nt.links.new(warm_scale.outputs["Value"], mix_warm.inputs["Factor"])
    nt.links.new(mix_base.outputs["Result"], mix_warm.inputs["A"])

    # Subtle natural eyelid lash-line (ZERO dark raccoon eye rings!)
    eye_scale = nt.nodes.new("ShaderNodeMath")
    eye_scale.operation = "MULTIPLY"
    eye_scale.inputs[1].default_value = 0.20
    nt.links.new(sep2.outputs["Red"], eye_scale.inputs[0])

    mix_eye = nt.nodes.new("ShaderNodeMix")
    mix_eye.data_type = "RGBA"
    mix_eye.inputs["B"].default_value = (0.22, 0.135, 0.105, 1.0)
    nt.links.new(eye_scale.outputs["Value"], mix_eye.inputs["Factor"])
    nt.links.new(mix_warm.outputs["Result"], mix_eye.inputs["A"])

    # Natural masculine lips
    lip_scale = nt.nodes.new("ShaderNodeMath")
    lip_scale.operation = "MULTIPLY"
    lip_scale.inputs[1].default_value = 0.50
    nt.links.new(sep1.outputs["Blue"], lip_scale.inputs[0])

    mix_lips = nt.nodes.new("ShaderNodeMix")
    mix_lips.data_type = "RGBA"
    mix_lips.inputs["B"].default_value = (0.29, 0.135, 0.110, 1.0)
    nt.links.new(lip_scale.outputs["Value"], mix_lips.inputs["Factor"])
    nt.links.new(mix_eye.outputs["Result"], mix_lips.inputs["A"])

    # Subtle, Clean Groomed Short 2-Day Stubble (clean cool-charcoal tone, never muddy brown blotches!)
    stubble_grain = nt.nodes.new("ShaderNodeMapRange")
    stubble_grain.inputs["From Min"].default_value = 0.30
    stubble_grain.inputs["From Max"].default_value = 0.78
    stubble_grain.inputs["To Min"].default_value = 0.45
    stubble_grain.inputs["To Max"].default_value = 1.0
    nt.links.new(noise_stubble.outputs["Fac"], stubble_grain.inputs["Value"])

    stubble_fac = nt.nodes.new("ShaderNodeMath")
    stubble_fac.operation = "MULTIPLY"
    nt.links.new(sep1.outputs["Red"], stubble_fac.inputs[0])
    nt.links.new(stubble_grain.outputs["Result"], stubble_fac.inputs[1])

    stubble_str = nt.nodes.new("ShaderNodeMath")
    stubble_str.operation = "MULTIPLY"
    stubble_str.inputs[1].default_value = 0.34
    nt.links.new(stubble_fac.outputs["Value"], stubble_str.inputs[0])

    mix_stubble = nt.nodes.new("ShaderNodeMix")
    mix_stubble.data_type = "RGBA"
    mix_stubble.inputs["B"].default_value = (0.095, 0.082, 0.076, 1.0)
    nt.links.new(stubble_str.outputs["Value"], mix_stubble.inputs["Factor"])
    nt.links.new(mix_lips.outputs["Result"], mix_stubble.inputs["A"])

    # Slim, crisp natural dark-brown Eyebrows
    brow_sharp = nt.nodes.new("ShaderNodeMapRange")
    brow_sharp.inputs["From Min"].default_value = 0.32
    brow_sharp.inputs["From Max"].default_value = 0.68
    brow_sharp.inputs["To Min"].default_value = 0.0
    brow_sharp.inputs["To Max"].default_value = 0.90
    nt.links.new(sep1.outputs["Green"], brow_sharp.inputs["Value"])

    mix_brow = nt.nodes.new("ShaderNodeMix")
    mix_brow.data_type = "RGBA"
    mix_brow.inputs["B"].default_value = (0.032, 0.023, 0.018, 1.0)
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

    # Very gentle Cycles Ambient Occlusion in Albedo (let Unity URP real-time lighting shade the face cleanly!)
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.inputs["Distance"].default_value = 0.030
    ao_ramp = nt.nodes.new("ShaderNodeMapRange")
    ao_ramp.inputs["From Min"].default_value = 0.20
    ao_ramp.inputs["From Max"].default_value = 1.0
    ao_ramp.inputs["To Min"].default_value = 0.78
    ao_ramp.inputs["To Max"].default_value = 1.0
    nt.links.new(ao.outputs["AO"], ao_ramp.inputs["Value"])

    ao_tint = nt.nodes.new("ShaderNodeMix")
    ao_tint.data_type = "RGBA"
    ao_tint.inputs["A"].default_value = (0.42, 0.22, 0.16, 1.0)
    ao_tint.inputs["B"].default_value = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao_ramp.outputs["Result"], ao_tint.inputs["Factor"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.data_type = "RGBA"
    final_albedo.blend_type = "MULTIPLY"
    final_albedo.inputs["Factor"].default_value = 0.45
    nt.links.new(pore_mix.outputs["Result"], final_albedo.inputs["A"])
    nt.links.new(ao_tint.outputs["Result"], final_albedo.inputs["B"])

    nt.links.new(final_albedo.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.72

    # Clean, ultra-fine micro skin pores only (ZERO noisy jaw bump!)
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.06
    bump.inputs["Distance"].default_value = 0.0008
    nt.links.new(noise_pores.outputs["Fac"], bump.inputs["Height"])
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


def paint_zombie_masks(obj, rig, blood_forearms=False):
    """
    Paints zombie landmark vertex color masks on MPFB base mesh (-Y is FRONT!):
      - 'MaskZombie1': R=eye_hollow, G=mouth_blood, B=hand_blood, A=neck_chest_grime
      - 'MaskZombie2': R=thinning_hair, G=cheek_hollow, B=lip_rot, A=forearm_veins
    """
    mesh = obj.data
    n_verts = len(mesh.vertices)

    left_eye = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    right_eye = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    eye_z = 0.5 * (left_eye.z + right_eye.z)
    eye_x = abs(left_eye.x)
    head_base = Vector(rig.data.bones["mixamorig:Head"].head_local)
    neck_base = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    el_l = Vector(rig.data.bones["mixamorig:LeftForeArm"].head_local)
    ha_l = Vector(rig.data.bones["mixamorig:LeftHand"].head_local)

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
    scalp_w = vgroup_weights("scalp")
    lip_pts = [v.co for v in mesh.vertices if lips_w[v.index] > 0.5]
    lip_z = sum(p.z for p in lip_pts) / max(1, len(lip_pts)) if lip_pts else (eye_z - 0.068)

    hand_bones = {b.name for b in rig.data.bones if ("Hand" in b.name or (blood_forearms and "ForeArm" in b.name))}
    hand_idxs = {obj.vertex_groups[bn].index for bn in hand_bones if bn in obj.vertex_groups}

    def smoothstep(e0, e1, x):
        t = max(0.0, min(1.0, (x - e0) / (e1 - e0 + 1e-8)))
        return t * t * (3.0 - 2.0 * t)

    def gauss(val, center, sigma):
        d = (val - center) / max(1e-5, sigma)
        return math.exp(-0.5 * d * d)

    ca1 = mesh.color_attributes.get("MaskZombie1") or mesh.color_attributes.new("MaskZombie1", "FLOAT_COLOR", "CORNER")
    ca2 = mesh.color_attributes.get("MaskZombie2") or mesh.color_attributes.new("MaskZombie2", "FLOAT_COLOR", "CORNER")

    v_m1 = np.zeros((n_verts, 4), dtype=np.float32)
    v_m2 = np.zeros((n_verts, 4), dtype=np.float32)

    for v in mesh.vertices:
        p = v.co
        ax = abs(p.x)
        # Front-facing (-Y is front!)
        front = smoothstep(-0.04, -0.105, p.y)

        # Sunken dark necrotic eye sockets
        eye_d = math.sqrt(((ax - eye_x) / 0.022) ** 2 + ((p.z - (eye_z - 0.002)) / 0.014) ** 2)
        eye_hollow = math.exp(-0.5 * eye_d * eye_d) * smoothstep(-0.095, -0.125, p.y)

        # Dried blood around mouth, chin, and dripping slightly down jaw
        mouth_d = math.sqrt((ax / 0.036) ** 2 + ((p.z - (lip_z - 0.012)) / 0.026) ** 2)
        mouth_blood = math.exp(-0.5 * mouth_d * mouth_d) * smoothstep(-0.095, -0.128, p.y)

        # Bloody hands & (for runner) forearms
        hw = 0.0
        for g in v.groups:
            if g.group in hand_idxs:
                hw += g.weight
        hand_blood = min(1.0, hw * (0.95 if blood_forearms else 0.55))
        if blood_forearms and ax > abs(el_l.x) * 0.85 and p.z < el_l.z + 0.05:
            dist_factor = smoothstep(abs(el_l.x), abs(ha_l.x), ax)
            hand_blood = max(hand_blood, 0.35 + 0.65 * dist_factor)

        # Neck & upper chest grime / bruising
        neck_grime = smoothstep(neck_base.z - 0.14, neck_base.z + 0.02, p.z) * (1.0 - smoothstep(head_base.z, head_base.z + 0.05, p.z))

        # Sparse dark matted hair on scalp/nape (strictly +Y back / top, NEVER across front face -Y!)
        nape = smoothstep(-0.015, 0.030, p.y) * smoothstep(head_base.z - 0.015, head_base.z + 0.02, p.z)
        thin_hair = min(1.0, max(scalp_w[v.index] * smoothstep(-0.088, -0.045, p.y), nape * 0.82))

        # Hollow gaunt cheeks
        cheek_h = gauss(ax, 0.046, 0.016) * gauss(p.z, lip_z + 0.014, 0.016) * front

        # Dark rotted lips
        lip_rot = lips_w[v.index] * smoothstep(-0.11, -0.135, p.y)

        # Subtle arm/neck vein contrast
        forearm_v = min(1.0, hw * 0.7 + neck_grime * 0.5)

        v_m1[v.index] = (eye_hollow, mouth_blood, hand_blood, neck_grime)
        v_m2[v.index] = (thin_hair, cheek_h, lip_rot, forearm_v)

    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            ca1.data[li].color = tuple(v_m1[vi])
            ca2.data[li].color = tuple(v_m2[vi])


def build_zombie_skin_shader(mat, variant="walker"):
    """Creates Clean-Gritty Stylized PBR necrotic zombie skin shader for Cycles baking."""
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    attr1 = nt.nodes.new("ShaderNodeAttribute")
    attr1.attribute_name = "MaskZombie1"
    sep1 = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(attr1.outputs["Color"], sep1.inputs["Color"])

    attr2 = nt.nodes.new("ShaderNodeAttribute")
    attr2.attribute_name = "MaskZombie2"
    sep2 = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(attr2.outputs["Color"], sep2.inputs["Color"])

    tc = nt.nodes.new("ShaderNodeTexCoord")

    n_mottle = nt.nodes.new("ShaderNodeTexNoise")
    n_mottle.inputs["Scale"].default_value = 18.0
    n_mottle.inputs["Detail"].default_value = 7.0
    n_mottle.inputs["Roughness"].default_value = 0.65
    nt.links.new(tc.outputs["Object"], n_mottle.inputs["Vector"])

    n_grime = nt.nodes.new("ShaderNodeTexNoise")
    n_grime.inputs["Scale"].default_value = 55.0
    n_grime.inputs["Detail"].default_value = 8.0
    n_grime.inputs["Roughness"].default_value = 0.72
    nt.links.new(tc.outputs["Object"], n_grime.inputs["Vector"])

    n_pores = nt.nodes.new("ShaderNodeTexNoise")
    n_pores.inputs["Scale"].default_value = 340.0
    n_pores.inputs["Detail"].default_value = 8.0
    n_pores.inputs["Roughness"].default_value = 0.68
    nt.links.new(tc.outputs["Object"], n_pores.inputs["Vector"])

    # Necrotic pale grey-olive skin (runner slightly paler & higher contrast)
    is_runner = variant == "runner"
    skin_a = (0.31, 0.32, 0.27, 1.0) if not is_runner else (0.35, 0.34, 0.31, 1.0)
    skin_b = (0.21, 0.23, 0.19, 1.0) if not is_runner else (0.22, 0.22, 0.21, 1.0)

    mix_base = nt.nodes.new("ShaderNodeMix")
    mix_base.data_type = "RGBA"
    mix_base.inputs["A"].default_value = skin_a
    mix_base.inputs["B"].default_value = skin_b
    nt.links.new(n_mottle.outputs["Fac"], mix_base.inputs["Factor"])

    # Gaunt cheek & neck bruising
    bruise_fac = nt.nodes.new("ShaderNodeMath")
    bruise_fac.operation = "MAXIMUM"
    nt.links.new(sep2.outputs["Green"], bruise_fac.inputs[0])
    nt.links.new(attr1.outputs["Alpha"], bruise_fac.inputs[1])

    bruise_str = nt.nodes.new("ShaderNodeMath")
    bruise_str.operation = "MULTIPLY"
    bruise_str.inputs[1].default_value = 0.55
    nt.links.new(bruise_fac.outputs["Value"], bruise_str.inputs[0])

    mix_bruise = nt.nodes.new("ShaderNodeMix")
    mix_bruise.data_type = "RGBA"
    mix_bruise.inputs["B"].default_value = (0.14, 0.13, 0.14, 1.0)
    nt.links.new(bruise_str.outputs["Value"], mix_bruise.inputs["Factor"])
    nt.links.new(mix_base.outputs["Result"], mix_bruise.inputs["A"])

    # Deep dark eye sockets
    eye_str = nt.nodes.new("ShaderNodeMath")
    eye_str.operation = "MULTIPLY"
    eye_str.inputs[1].default_value = 0.86
    nt.links.new(sep1.outputs["Red"], eye_str.inputs[0])

    mix_eye = nt.nodes.new("ShaderNodeMix")
    mix_eye.data_type = "RGBA"
    mix_eye.inputs["B"].default_value = (0.055, 0.048, 0.050, 1.0)
    nt.links.new(eye_str.outputs["Value"], mix_eye.inputs["Factor"])
    nt.links.new(mix_bruise.outputs["Result"], mix_eye.inputs["A"])

    # Dried dark crimson blood on mouth/chin and hands/forearms
    blood_raw = nt.nodes.new("ShaderNodeMath")
    blood_raw.operation = "MAXIMUM"
    nt.links.new(sep1.outputs["Green"], blood_raw.inputs[0])
    nt.links.new(sep1.outputs["Blue"], blood_raw.inputs[1])

    blood_tex = nt.nodes.new("ShaderNodeMapRange")
    blood_tex.inputs["From Min"].default_value = 0.25
    blood_tex.inputs["From Max"].default_value = 0.78
    blood_tex.inputs["To Min"].default_value = 0.30
    blood_tex.inputs["To Max"].default_value = 1.0
    nt.links.new(n_grime.outputs["Fac"], blood_tex.inputs["Value"])

    blood_fac = nt.nodes.new("ShaderNodeMath")
    blood_fac.operation = "MULTIPLY"
    nt.links.new(blood_raw.outputs["Value"], blood_fac.inputs[0])
    nt.links.new(blood_tex.outputs["Result"], blood_fac.inputs[1])

    blood_str = nt.nodes.new("ShaderNodeMath")
    blood_str.operation = "MULTIPLY"
    blood_str.inputs[1].default_value = 0.85 if is_runner else 0.76
    nt.links.new(blood_fac.outputs["Value"], blood_str.inputs[0])

    mix_blood = nt.nodes.new("ShaderNodeMix")
    mix_blood.data_type = "RGBA"
    mix_blood.inputs["B"].default_value = (0.19, 0.025, 0.020, 1.0)
    nt.links.new(blood_str.outputs["Value"], mix_blood.inputs["Factor"])
    nt.links.new(mix_eye.outputs["Result"], mix_blood.inputs["A"])

    # Dark necrotic lips
    mix_lips = nt.nodes.new("ShaderNodeMix")
    mix_lips.data_type = "RGBA"
    mix_lips.inputs["B"].default_value = (0.09, 0.032, 0.030, 1.0)
    nt.links.new(sep2.outputs["Blue"], mix_lips.inputs["Factor"])
    nt.links.new(mix_blood.outputs["Result"], mix_lips.inputs["A"])

    # Thinning matted dark grey-brown scalp hair
    hair_str = nt.nodes.new("ShaderNodeMath")
    hair_str.operation = "MULTIPLY"
    hair_str.inputs[1].default_value = 0.78
    nt.links.new(sep2.outputs["Red"], hair_str.inputs[0])

    mix_hair = nt.nodes.new("ShaderNodeMix")
    mix_hair.data_type = "RGBA"
    mix_hair.inputs["B"].default_value = (0.065, 0.060, 0.052, 1.0)
    nt.links.new(hair_str.outputs["Value"], mix_hair.inputs["Factor"])
    nt.links.new(mix_lips.outputs["Result"], mix_hair.inputs["A"])

    # Cycles AO
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.inputs["Distance"].default_value = 0.040
    ao_ramp = nt.nodes.new("ShaderNodeMapRange")
    ao_ramp.inputs["From Min"].default_value = 0.15
    ao_ramp.inputs["From Max"].default_value = 1.0
    ao_ramp.inputs["To Min"].default_value = 0.62
    ao_ramp.inputs["To Max"].default_value = 1.0
    nt.links.new(ao.outputs["AO"], ao_ramp.inputs["Value"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.data_type = "RGBA"
    final_albedo.blend_type = "MULTIPLY"
    final_albedo.inputs["Factor"].default_value = 0.60
    nt.links.new(mix_hair.outputs["Result"], final_albedo.inputs["A"])
    nt.links.new(ao_ramp.outputs["Result"], final_albedo.inputs["B"])

    nt.links.new(final_albedo.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.74

    # Subtle weathered skin bump (pores + mottled creases, NEVER plaster!)
    bump_mix = nt.nodes.new("ShaderNodeMath")
    bump_mix.operation = "MULTIPLY_ADD"
    bump_mix.inputs[1].default_value = 0.45
    nt.links.new(n_grime.outputs["Fac"], bump_mix.inputs[0])
    nt.links.new(n_pores.outputs["Fac"], bump_mix.inputs[2])

    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.12
    bump.inputs["Distance"].default_value = 0.0012
    nt.links.new(bump_mix.outputs["Value"], bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    return nt, bsdf, final_albedo, ao


def bake_zombie_skin_sets(tex_out_dir):
    for variant, macro_fn, height, prefix, blood_arms in (
        ("walker", get_zombie_walker_macro, 1.78, "T_Char_Zombie_Walker_Skin", False),
        ("runner", get_zombie_runner_macro, 1.72, "T_Char_Zombie_Runner_Skin", True),
    ):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        h, rig = create_normalized_mpfb_human(macro_fn(), target_height=height)
        remove_helper_geometry(h)
        for p in h.data.polygons:
            p.use_smooth = True

        paint_zombie_masks(h, rig, blood_forearms=blood_arms)
        mat = bpy.data.materials.new(f"Mat_Bake_Zombie_{variant}")
        h.data.materials.clear()
        h.data.materials.append(mat)
        nt, bsdf, final_albedo, ao_node = build_zombie_skin_shader(mat, variant=variant)

        albedo_p = os.path.join(tex_out_dir, f"{prefix}_Albedo.png")
        normal_p = os.path.join(tex_out_dir, f"{prefix}_Normal.png")
        ao_p = os.path.join(tex_out_dir, f"{prefix}_AO.png")
        ms_p = os.path.join(tex_out_dir, f"{prefix}_MetallicSmoothness.png")

        bake_cycles_image(h, nt, final_albedo.outputs["Result"], albedo_p, res=2048, bake_type="EMIT", colorspace="sRGB")
        bake_cycles_image(h, nt, None, normal_p, res=2048, bake_type="NORMAL", colorspace="Non-Color")
        bake_cycles_image(h, nt, None, ao_p, res=2048, bake_type="AO", colorspace="Non-Color")
        generate_skin_metallic_smoothness(albedo_p, ao_p, ms_p)

    # Milky bloodshot zombie eye texture
    eye_p = os.path.join(tex_out_dir, "T_Char_Eye_Zombie_Albedo.png")
    generate_eye_texture(eye_p, size=512, iris_rgb=(0.56, 0.58, 0.50), sclera_rgb=(0.68, 0.56, 0.52), zombie_mode=True)


def _bake_cycles_image_exact(obj, nt, source_socket, out_path, res=1024, bake_type="EMIT", colorspace="sRGB", samples=16):
    """Bakes a socket cleanly WITHOUT AgX view-transform washout (Standard sRGB / Raw Non-Color)."""
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = False

    prev_vt = scene.view_settings.view_transform
    prev_look = scene.view_settings.look
    prev_exp = scene.view_settings.exposure
    prev_gam = scene.view_settings.gamma

    img = bpy.data.images.new(name="BakeExactTmp", width=res, height=res, alpha=False)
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

    scene.render.bake.margin = max(8, res // 64)
    scene.render.bake.use_clear = True
    if bake_type == "AO":
        bpy.ops.object.bake(type="AO")
    else:
        bpy.ops.object.bake(type="EMIT")

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    img.filepath_raw = out_path
    img.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.color_depth = "8"
    if colorspace == "sRGB":
        scene.view_settings.view_transform = "Standard"
        scene.view_settings.look = "None"
        scene.view_settings.exposure = 0.0
        scene.view_settings.gamma = 1.0
        img.save_render(out_path, scene=scene)
    else:
        scene.view_settings.view_transform = "Raw"
        scene.view_settings.look = "None"
        scene.view_settings.exposure = 0.0
        scene.view_settings.gamma = 1.0
        img.save(filepath=out_path)

    scene.view_settings.view_transform = prev_vt
    scene.view_settings.look = prev_look
    scene.view_settings.exposure = prev_exp
    scene.view_settings.gamma = prev_gam

    for l in list(out_node.inputs["Surface"].links):
        nt.links.remove(l)
    for f_s, t_s in old_links:
        nt.links.new(f_s, t_s)
    if emit_node:
        nt.nodes.remove(emit_node)
    nt.nodes.remove(tex_node)
    bpy.data.images.remove(img)
    print(f"[BAKE EXACT OK] {out_path} ({res}x{res}, {bake_type})")


def paint_zombie_archetype_masks(obj, rig, variant):
    """
    Paints rich anatomical zombie masks for the 4 v2 archetypes (-Y is FRONT):
      - 'MaskZ1': R=eye_hollow, G=mouth_jaw_blood, B=limb_blood (hands/forearms/knees/left arm), A=neck_bruise_tendons
      - 'MaskZ2': R=scalp_hairline, G=cheek_hollow_brow, B=lip_rot_stubble, A=mud_oil_sock
    """
    mesh = obj.data
    n_verts = len(mesh.vertices)

    left_eye = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    right_eye = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    eye_z = 0.5 * (left_eye.z + right_eye.z)
    eye_x = abs(left_eye.x)
    head_base = Vector(rig.data.bones["mixamorig:Head"].head_local)
    neck_base = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    l_arm = Vector(rig.data.bones["mixamorig:LeftArm"].head_local)
    l_fa = Vector(rig.data.bones["mixamorig:LeftForeArm"].head_local)
    l_ha = Vector(rig.data.bones["mixamorig:LeftHand"].head_local)
    l_knee = Vector(rig.data.bones["mixamorig:LeftLeg"].head_local)
    r_knee = Vector(rig.data.bones["mixamorig:RightLeg"].head_local)
    l_foot = Vector(rig.data.bones["mixamorig:LeftFoot"].head_local)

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
    scalp_w = vgroup_weights("scalp")
    lip_pts = [v.co for v in mesh.vertices if lips_w[v.index] > 0.5]
    lip_z = sum(p.z for p in lip_pts) / max(1, len(lip_pts)) if lip_pts else (eye_z - 0.068)

    hand_bones = {b.name for b in rig.data.bones if "Hand" in b.name}
    hand_idxs = {obj.vertex_groups[bn].index for bn in hand_bones if bn in obj.vertex_groups}
    l_fa_bones = {b.name for b in rig.data.bones if "LeftForeArm" in b.name or "LeftHand" in b.name}
    l_fa_idxs = {obj.vertex_groups[bn].index for bn in l_fa_bones if bn in obj.vertex_groups}
    r_fa_bones = {b.name for b in rig.data.bones if "RightForeArm" in b.name or "RightHand" in b.name}
    r_fa_idxs = {obj.vertex_groups[bn].index for bn in r_fa_bones if bn in obj.vertex_groups}

    def smoothstep(e0, e1, x):
        t = max(0.0, min(1.0, (x - e0) / (e1 - e0 + 1e-8)))
        return t * t * (3.0 - 2.0 * t)

    def gauss(val, center, sigma):
        d = (val - center) / max(1e-5, sigma)
        return math.exp(-0.5 * d * d)

    ca1 = mesh.color_attributes.get("MaskZ1") or mesh.color_attributes.new("MaskZ1", "FLOAT_COLOR", "CORNER")
    ca2 = mesh.color_attributes.get("MaskZ2") or mesh.color_attributes.new("MaskZ2", "FLOAT_COLOR", "CORNER")

    v_m1 = np.zeros((n_verts, 4), dtype=np.float32)
    v_m2 = np.zeros((n_verts, 4), dtype=np.float32)

    for v in mesh.vertices:
        p = v.co
        ax = abs(p.x)
        front = smoothstep(-0.02, -0.095, p.y)

        # Deep sunken necrotic eye sockets (stronger on Howler & Riot so eyes pop ominously!)
        eye_rx = 0.028 if variant in ("howler", "riot") else 0.024
        eye_rz = 0.020 if variant in ("howler", "riot") else 0.016
        eye_d = math.sqrt(((ax - eye_x) / eye_rx) ** 2 + ((p.z - (eye_z - 0.002)) / eye_rz) ** 2)
        eye_hollow = math.exp(-0.5 * eye_d * eye_d) * smoothstep(-0.080, -0.115, p.y)

        # Heavy crusty mouth/jaw/chin blood (Howler extends vertically down entire sinewy front throat!)
        jaw_span = 0.068 if variant == "howler" else 0.042
        jaw_center_z = (lip_z - 0.040) if variant == "howler" else (lip_z - 0.018)
        mouth_d = math.sqrt((ax / (0.046 if variant == "howler" else 0.040)) ** 2 + ((p.z - jaw_center_z) / jaw_span) ** 2)
        mouth_blood = math.exp(-0.5 * mouth_d * mouth_d) * smoothstep(-0.070, -0.115, p.y)
        if variant == "howler":
            # Heavy vertical dark-crimson blood streaks running down entire throat & clavicles
            throat_drip = (
                smoothstep(neck_base.z - 0.18, neck_base.z - 0.01, p.z)
                * (1.0 - smoothstep(head_base.z - 0.01, head_base.z + 0.04, p.z))
                * (1.0 - smoothstep(0.038, 0.074, ax))
                * smoothstep(-0.038, -0.090, p.y)
            )
            drip_streak = 0.65 + 0.35 * (math.sin(p.x * 195.0) ** 2)
            mouth_blood = max(mouth_blood, throat_drip * drip_streak)

        # Limb blood: hands, forearms (Crawler both, Bruiser full LEFT arm), knees (Crawler)
        hw = sum(g.weight for g in v.groups if g.group in hand_idxs)
        l_faw = sum(g.weight for g in v.groups if g.group in l_fa_idxs)
        r_faw = sum(g.weight for g in v.groups if g.group in r_fa_idxs)

        limb_blood = min(1.0, hw * 0.85)
        mud_oil = 0.0

        if variant == "howler":
            limb_blood = min(1.0, hw * 0.72)
            mud_oil = min(1.0, hw * 0.45)
        elif variant == "crawler":
            limb_blood = min(1.0, max(hw * 1.0, (l_faw + r_faw) * 0.78))
            mud_oil = min(1.0, max(hw * 0.95, (l_faw + r_faw) * 0.78))
            # Scraped raw bloody knees (both legs front)
            for kp in (l_knee, r_knee):
                kd = math.sqrt(((p.x - kp.x) / 0.052) ** 2 + ((p.z - (kp.z + 0.008)) / 0.064) ** 2)
                if p.y < kp.y + 0.028:
                    km = math.exp(-0.5 * kd * kd)
                    limb_blood = max(limb_blood, km * 1.0)
                    mud_oil = max(mud_oil, km * 0.78)
            # Heavily caked dark asphalt mud & blood on bare LEFT foot + ankle/shin (torn sock feel!)
            if p.x > 0.01 and p.z < l_foot.z + 0.22:
                mud_foot = smoothstep(l_foot.z + 0.22, l_foot.z + 0.06, p.z)
                mud_oil = max(mud_oil, 0.78 + 0.22 * mud_foot)
                limb_blood = max(limb_blood, smoothstep(l_foot.z + 0.09, l_foot.z - 0.01, p.z) * 0.55)
        elif variant == "bruiser":
            # Thick muscular bloody & oil-stained LEFT arm/forearm (+X), strictly near arm axis!
            arm_t = 0.0
            if p.x > l_arm.x * 0.9:
                arm_vec = l_ha - l_arm
                arm_len = max(0.05, arm_vec.length)
                arm_u = arm_vec / arm_len
                proj = (p - l_arm).dot(arm_u)
                radial = (p - (l_arm + arm_u * proj)).length
                if radial < 0.14 and proj > 0.0:
                    arm_t = smoothstep(0.18, 0.65, proj / arm_len)
            limb_blood = min(1.0, max(hw * 0.88, l_faw * 0.94, arm_t * 0.88))
            mud_oil = min(1.0, max(hw * 0.98, l_faw * 0.96, arm_t * 0.92))
            # Heavy oily grime on rugged face, thick neck & exposed chest V-neck
            if p.z > neck_base.z - 0.18:
                mud_oil = max(mud_oil, 0.52 * smoothstep(-0.01, -0.10, p.y))
        elif variant == "riot":
            mud_oil = min(1.0, smoothstep(neck_base.z - 0.06, head_base.z + 0.06, p.z) * 0.48)

        # Neck bruising & sinewy vertical tendons (extra prominent on emaciated Howler!)
        neck_band = smoothstep(neck_base.z - 0.16, neck_base.z + 0.01, p.z) * (1.0 - smoothstep(head_base.z + 0.01, head_base.z + 0.06, p.z))
        if variant == "howler":
            tendons = 0.55 + 0.45 * math.cos(p.x * 165.0) ** 2
            neck_bruise = neck_band * tendons * (0.65 + 0.35 * front)
        else:
            neck_bruise = neck_band * (0.55 + 0.30 * front)

        # Sparse scalp hairline on top/back (+Y) so no bright skin peeks under hair cards or helmet
        nape = smoothstep(-0.015, 0.025, p.y) * smoothstep(head_base.z - 0.015, head_base.z + 0.025, p.z)
        scalp_hair = min(1.0, max(scalp_w[v.index] * smoothstep(-0.088, -0.045, p.y), nape * 0.85))
        if variant == "riot":
            # Keep dark shadow under helmet rim
            scalp_hair = max(scalp_hair, smoothstep(eye_z + 0.032, eye_z + 0.062, p.z) * 0.78)

        # Gaunt sunken cheeks & temporal hollows + nasal bridge grime
        cheek_sig = 0.020 if variant == "howler" else 0.016
        cheek_h = gauss(ax, 0.046, cheek_sig) * gauss(p.z, lip_z + 0.016, 0.020) * front
        nose_h = gauss(ax, 0.0, 0.014) * gauss(p.z, eye_z - 0.024, 0.016) * front
        cheek_brow = min(1.0, cheek_h * (1.15 if variant == "howler" else 0.80) + nose_h * 0.38)

        # Dark rotted lips + subtle necrotic stubble shadow on jaw (Bruiser/Howler/Riot)
        lip_rot = lips_w[v.index] * smoothstep(-0.095, -0.130, p.y)
        if variant in ("bruiser", "riot", "howler"):
            jaw_stubble = (
                (1.0 - smoothstep(lip_z + 0.008, lip_z + 0.032, p.z))
                * smoothstep(neck_base.z + 0.045, neck_base.z + 0.082, p.z)
                * smoothstep(-0.025, -0.095, p.y)
                * (0.45 if variant == "bruiser" else 0.28)
            )
            lip_rot = max(lip_rot, jaw_stubble * (1.0 - lips_w[v.index] * 0.4))

        v_m1[v.index] = (eye_hollow, mouth_blood, limb_blood, neck_bruise)
        v_m2[v.index] = (scalp_hair, cheek_brow, lip_rot, mud_oil)

    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            ca1.data[li].color = tuple(v_m1[vi])
            ca2.data[li].color = tuple(v_m2[vi])


def build_zombie_archetype_skin_shader(mat, variant="howler"):
    """Rich, moody, high-contrast necrotic zombie skin shader matching ZSE v2 reference sheets."""
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    a1 = nt.nodes.new("ShaderNodeAttribute")
    a1.attribute_name = "MaskZ1"
    s1 = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(a1.outputs["Color"], s1.inputs["Color"])

    a2 = nt.nodes.new("ShaderNodeAttribute")
    a2.attribute_name = "MaskZ2"
    s2 = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(a2.outputs["Color"], s2.inputs["Color"])

    tc = nt.nodes.new("ShaderNodeTexCoord")

    n_mottle = nt.nodes.new("ShaderNodeTexNoise")
    n_mottle.inputs["Scale"].default_value = 20.0
    n_mottle.inputs["Detail"].default_value = 7.0
    n_mottle.inputs["Roughness"].default_value = 0.68
    nt.links.new(tc.outputs["Object"], n_mottle.inputs["Vector"])

    n_splat = nt.nodes.new("ShaderNodeTexNoise")
    n_splat.inputs["Scale"].default_value = 34.0
    n_splat.inputs["Detail"].default_value = 9.0
    n_splat.inputs["Roughness"].default_value = 0.78
    nt.links.new(tc.outputs["Object"], n_splat.inputs["Vector"])

    n_fine = nt.nodes.new("ShaderNodeTexNoise")
    n_fine.inputs["Scale"].default_value = 110.0
    n_fine.inputs["Detail"].default_value = 8.0
    n_fine.inputs["Roughness"].default_value = 0.72
    nt.links.new(tc.outputs["Object"], n_fine.inputs["Vector"])

    # Calibrated to match Walker/Runner sRGB benchmark (p50 ~ 118-128, p90 ~ 138-155)
    # so faces remain crystal clear in Unity URP Linear+ACES Day & Night while keeping
    # deep sunken eye hollows and dark coagulated crimson blood crust!
    palettes = {
        "howler":  ((0.37, 0.34, 0.29, 1.0),  (0.27, 0.245, 0.21, 1.0),  (0.145, 0.011, 0.009, 1.0), 1.0),
        "riot":    ((0.365, 0.355, 0.32, 1.0), (0.265, 0.255, 0.23, 1.0), (0.150, 0.012, 0.010, 1.0), 0.96),
        "crawler": ((0.40, 0.36, 0.31, 1.0),  (0.295, 0.265, 0.225, 1.0), (0.148, 0.011, 0.009, 1.0), 1.0),
        "bruiser": ((0.40, 0.355, 0.305, 1.0), (0.295, 0.26, 0.22, 1.0),  (0.140, 0.011, 0.009, 1.0), 0.96),
    }
    skin_a, skin_b, blood_col, blood_gain = palettes[variant]

    # Sharp mottled corpse skin base (keeps Walker/Runner luminance readability!)
    mottle_ramp = nt.nodes.new("ShaderNodeMapRange")
    mottle_ramp.inputs["From Min"].default_value = 0.28
    mottle_ramp.inputs["From Max"].default_value = 0.72
    nt.links.new(n_mottle.outputs["Fac"], mottle_ramp.inputs["Value"])

    mix_base = nt.nodes.new("ShaderNodeMix")
    mix_base.data_type = "RGBA"
    mix_base.inputs["A"].default_value = skin_a
    mix_base.inputs["B"].default_value = skin_b
    nt.links.new(mottle_ramp.outputs["Result"], mix_base.inputs["Factor"])

    # Bruised cheeks, brow, forehead mottling & sinewy neck tendons
    bruise_max = nt.nodes.new("ShaderNodeMath")
    bruise_max.operation = "MAXIMUM"
    nt.links.new(s2.outputs["Green"], bruise_max.inputs[0])
    nt.links.new(a1.outputs["Alpha"], bruise_max.inputs[1])

    bruise_s = nt.nodes.new("ShaderNodeMath")
    bruise_s.operation = "MULTIPLY"
    bruise_s.inputs[1].default_value = 0.72 if variant == "howler" else 0.58
    nt.links.new(bruise_max.outputs["Value"], bruise_s.inputs[0])

    mix_bruise = nt.nodes.new("ShaderNodeMix")
    mix_bruise.data_type = "RGBA"
    mix_bruise.inputs["B"].default_value = (0.11, 0.095, 0.090, 1.0)
    nt.links.new(bruise_s.outputs["Value"], mix_bruise.inputs["Factor"])
    nt.links.new(mix_base.outputs["Result"], mix_bruise.inputs["A"])

    # Fine grit/dirt mottling across face & body (textured without crushing p50!)
    grit_ramp = nt.nodes.new("ShaderNodeMapRange")
    grit_ramp.inputs["From Min"].default_value = 0.42
    grit_ramp.inputs["From Max"].default_value = 0.80
    grit_ramp.inputs["To Min"].default_value = 0.0
    grit_ramp.inputs["To Max"].default_value = 0.20
    nt.links.new(n_fine.outputs["Fac"], grit_ramp.inputs["Value"])

    mix_grit = nt.nodes.new("ShaderNodeMix")
    mix_grit.data_type = "RGBA"
    mix_grit.inputs["B"].default_value = (0.095, 0.080, 0.068, 1.0)
    nt.links.new(grit_ramp.outputs["Result"], mix_grit.inputs["Factor"])
    nt.links.new(mix_bruise.outputs["Result"], mix_grit.inputs["A"])

    # Dark mud / motor oil grime (Crawler foot/knees/hands, Bruiser left arm/face/neck)
    oil_ramp = nt.nodes.new("ShaderNodeMapRange")
    oil_ramp.inputs["From Min"].default_value = 0.26
    oil_ramp.inputs["From Max"].default_value = 0.70
    oil_ramp.inputs["To Min"].default_value = 0.42
    oil_ramp.inputs["To Max"].default_value = 1.0
    nt.links.new(n_fine.outputs["Fac"], oil_ramp.inputs["Value"])

    oil_fac = nt.nodes.new("ShaderNodeMath")
    oil_fac.operation = "MULTIPLY"
    nt.links.new(a2.outputs["Alpha"], oil_fac.inputs[0])
    nt.links.new(oil_ramp.outputs["Result"], oil_fac.inputs[1])

    oil_s = nt.nodes.new("ShaderNodeMath")
    oil_s.operation = "MULTIPLY"
    oil_s.inputs[1].default_value = 0.86 if variant in ("crawler", "bruiser") else 0.56
    nt.links.new(oil_fac.outputs["Value"], oil_s.inputs[0])

    mix_oil = nt.nodes.new("ShaderNodeMix")
    mix_oil.data_type = "RGBA"
    mix_oil.inputs["B"].default_value = (0.055, 0.045, 0.036, 1.0)
    nt.links.new(oil_s.outputs["Value"], mix_oil.inputs["Factor"])
    nt.links.new(mix_grit.outputs["Result"], mix_oil.inputs["A"])

    # Deep dark sunken necrotic eye sockets (strong contrast against pale corpse skin!)
    eye_s = nt.nodes.new("ShaderNodeMath")
    eye_s.operation = "MULTIPLY"
    eye_s.inputs[1].default_value = 0.94
    nt.links.new(s1.outputs["Red"], eye_s.inputs[0])

    mix_eye = nt.nodes.new("ShaderNodeMix")
    mix_eye.data_type = "RGBA"
    mix_eye.inputs["B"].default_value = (0.024, 0.020, 0.022, 1.0)
    nt.links.new(eye_s.outputs["Value"], mix_eye.inputs["Factor"])
    nt.links.new(mix_oil.outputs["Result"], mix_eye.inputs["A"])

    # High-contrast dried deep-crimson coagulated blood crusts (ZERO pale pink!)
    blood_raw = nt.nodes.new("ShaderNodeMath")
    blood_raw.operation = "MAXIMUM"
    nt.links.new(s1.outputs["Green"], blood_raw.inputs[0])
    nt.links.new(s1.outputs["Blue"], blood_raw.inputs[1])

    blood_noise = nt.nodes.new("ShaderNodeMapRange")
    blood_noise.inputs["From Min"].default_value = 0.30
    blood_noise.inputs["From Max"].default_value = 0.56
    blood_noise.inputs["To Min"].default_value = 0.0
    blood_noise.inputs["To Max"].default_value = 1.0
    nt.links.new(n_splat.outputs["Fac"], blood_noise.inputs["Value"])

    blood_fac = nt.nodes.new("ShaderNodeMath")
    blood_fac.operation = "MULTIPLY"
    nt.links.new(blood_raw.outputs["Value"], blood_fac.inputs[0])
    nt.links.new(blood_noise.outputs["Result"], blood_fac.inputs[1])

    blood_s = nt.nodes.new("ShaderNodeMath")
    blood_s.operation = "MULTIPLY"
    blood_s.inputs[1].default_value = blood_gain
    nt.links.new(blood_fac.outputs["Value"], blood_s.inputs[0])

    blood_crust = nt.nodes.new("ShaderNodeMix")
    blood_crust.data_type = "RGBA"
    blood_crust.inputs["A"].default_value = (0.042, 0.005, 0.004, 1.0)
    blood_crust.inputs["B"].default_value = blood_col
    nt.links.new(n_fine.outputs["Fac"], blood_crust.inputs["Factor"])

    mix_blood = nt.nodes.new("ShaderNodeMix")
    mix_blood.data_type = "RGBA"
    nt.links.new(blood_s.outputs["Value"], mix_blood.inputs["Factor"])
    nt.links.new(mix_eye.outputs["Result"], mix_blood.inputs["A"])
    nt.links.new(blood_crust.outputs["Result"], mix_blood.inputs["B"])

    # Dark necrotic lips / heavy jaw stubble shadow
    lip_noise = nt.nodes.new("ShaderNodeMapRange")
    lip_noise.inputs["From Min"].default_value = 0.25
    lip_noise.inputs["From Max"].default_value = 0.78
    lip_noise.inputs["To Min"].default_value = 0.60
    lip_noise.inputs["To Max"].default_value = 1.0
    nt.links.new(n_fine.outputs["Fac"], lip_noise.inputs["Value"])

    lip_fac = nt.nodes.new("ShaderNodeMath")
    lip_fac.operation = "MULTIPLY"
    nt.links.new(s2.outputs["Blue"], lip_fac.inputs[0])
    nt.links.new(lip_noise.outputs["Result"], lip_fac.inputs[1])

    mix_lips = nt.nodes.new("ShaderNodeMix")
    mix_lips.data_type = "RGBA"
    mix_lips.inputs["B"].default_value = (0.068, 0.028, 0.026, 1.0)
    nt.links.new(lip_fac.outputs["Value"], mix_lips.inputs["Factor"])
    nt.links.new(mix_blood.outputs["Result"], mix_lips.inputs["A"])

    # Sparse dark scalp hairline / shadow under helmet
    hair_s = nt.nodes.new("ShaderNodeMath")
    hair_s.operation = "MULTIPLY"
    hair_s.inputs[1].default_value = 0.88
    nt.links.new(s2.outputs["Red"], hair_s.inputs[0])

    mix_hair = nt.nodes.new("ShaderNodeMix")
    mix_hair.data_type = "RGBA"
    mix_hair.inputs["B"].default_value = (0.065, 0.056, 0.048, 1.0)
    nt.links.new(hair_s.outputs["Value"], mix_hair.inputs["Factor"])
    nt.links.new(mix_lips.outputs["Result"], mix_hair.inputs["A"])

    # Balanced Cycles AO so folds read clearly without crushing p50 below Walker/Runner!
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.inputs["Distance"].default_value = 0.045
    ao_ramp = nt.nodes.new("ShaderNodeMapRange")
    ao_ramp.inputs["From Min"].default_value = 0.18
    ao_ramp.inputs["From Max"].default_value = 1.0
    ao_ramp.inputs["To Min"].default_value = 0.68
    ao_ramp.inputs["To Max"].default_value = 1.0
    nt.links.new(ao.outputs["AO"], ao_ramp.inputs["Value"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.data_type = "RGBA"
    final_albedo.blend_type = "MULTIPLY"
    final_albedo.inputs["Factor"].default_value = 0.44
    nt.links.new(mix_hair.outputs["Result"], final_albedo.inputs["A"])
    nt.links.new(ao_ramp.outputs["Result"], final_albedo.inputs["B"])

    nt.links.new(final_albedo.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.76
    return nt, bsdf, final_albedo, ao


def bake_zombie_archetype_skin_sets(tex_out_dir):
    """Bakes 1024x1024 Albedo + 512x512 AO (VRAM-disciplined!) for Howler, Riot, Crawler, Bruiser."""
    specs = (
        ("howler",  get_zombie_howler_macro,  1.84, "T_Char_Zombie_Howler_Skin"),
        ("riot",    get_zombie_riot_macro,    1.82, "T_Char_Zombie_Riot_Skin"),
        ("crawler", get_zombie_crawler_macro, 1.58, "T_Char_Zombie_Crawler_Skin"),
        ("bruiser", get_zombie_bruiser_macro, 1.96, "T_Char_Zombie_Bruiser_Skin"),
    )
    for variant, macro_fn, height, prefix in specs:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        h, rig = create_normalized_mpfb_human(macro_fn(), target_height=height)
        remove_helper_geometry(h)
        for p in h.data.polygons:
            p.use_smooth = True

        paint_zombie_archetype_masks(h, rig, variant)
        mat = bpy.data.materials.new(f"Mat_Bake_Zombie_{variant}")
        h.data.materials.clear()
        h.data.materials.append(mat)
        nt, bsdf, final_albedo, ao_node = build_zombie_archetype_skin_shader(mat, variant=variant)

        albedo_p = os.path.join(tex_out_dir, f"{prefix}_Albedo.png")
        ao_p = os.path.join(tex_out_dir, f"{prefix}_AO.png")

        _bake_cycles_image_exact(h, nt, final_albedo.outputs["Result"], albedo_p, res=1024, bake_type="EMIT", colorspace="sRGB", samples=16)
        _bake_cycles_image_exact(h, nt, None, ao_p, res=512, bake_type="AO", colorspace="Non-Color", samples=16)


def bake_raider_skin_set(tex_out_dir):
    """Bakes weathered European raider skin on MPFB UVs (slightly grittier brow/eye zone over mask)."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    h, rig = create_normalized_mpfb_human(get_raider_macro(), target_height=1.80)
    remove_helper_geometry(h)
    for p in h.data.polygons:
        p.use_smooth = True

    paint_anatomical_face_masks(h, rig)
    mat = bpy.data.materials.new("Mat_Bake_RaiderSkin")
    h.data.materials.clear()
    h.data.materials.append(mat)
    nt, bsdf, final_albedo, ao_node = build_viktor_skin_shader(mat)

    # Slightly darker, weathered sun/grime tone for hostile scavengers
    tint = nt.nodes.new("ShaderNodeMix")
    tint.data_type = "RGBA"
    tint.blend_type = "MULTIPLY"
    tint.inputs["Factor"].default_value = 0.25
    tint.inputs["B"].default_value = (0.76, 0.68, 0.62, 1.0)
    nt.links.new(final_albedo.outputs["Result"], tint.inputs["A"])

    albedo_p = os.path.join(tex_out_dir, "T_Char_Raider_Skin_Albedo.png")
    normal_p = os.path.join(tex_out_dir, "T_Char_Raider_Skin_Normal.png")
    ao_p = os.path.join(tex_out_dir, "T_Char_Raider_Skin_AO.png")
    ms_p = os.path.join(tex_out_dir, "T_Char_Raider_Skin_MetallicSmoothness.png")

    bake_cycles_image(h, nt, tint.outputs["Result"], albedo_p, res=2048, bake_type="EMIT", colorspace="sRGB")
    bake_cycles_image(h, nt, None, normal_p, res=2048, bake_type="NORMAL", colorspace="Non-Color")
    bake_cycles_image(h, nt, None, ao_p, res=2048, bake_type="AO", colorspace="Non-Color")
    generate_skin_metallic_smoothness(albedo_p, ao_p, ms_p)


def main():
    import argparse

    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    # Backward compatibility: single positional arg = out_dir
    if len(argv) == 1 and not argv[0].startswith("-"):
        out_dir = argv[0]
        only = "survivor"
    else:
        parser = argparse.ArgumentParser()
        parser.add_argument("--out", default=os.path.abspath("Assets/_Project/Art/Textures/Characters"))
        parser.add_argument("--only", default="all", choices=["survivor", "zombie", "zombies_new", "raider", "phase2b", "all"])
        args = parser.parse_args(argv)
        out_dir = args.out
        only = args.only

    os.makedirs(out_dir, exist_ok=True)
    if only in ("survivor", "all"):
        bake_survivor_skin_set(out_dir)
    if only in ("zombie", "phase2b", "all"):
        bake_zombie_skin_sets(out_dir)
    if only in ("zombies_new", "all"):
        bake_zombie_archetype_skin_sets(out_dir)
    if only in ("raider", "phase2b", "all"):
        bake_raider_skin_set(out_dir)


if __name__ == "__main__":
    main()
