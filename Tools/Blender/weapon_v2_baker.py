"""
ZSE Weapon-Pipeline v2 Cycles PBR Baker (Strictly Export-Free, Pure Blender + NumPy)
====================================================================================
Bakes clean URP-ready Clean-Gritty PBR texture sets directly onto each weapon/mod's
canonical 'UVMap' (1024x1024 for weapons, 512x512 for attachments) without PIL:
  1. T_<FbxName>_Albedo.png  (sRGB)
  2. T_<FbxName>_Normal.png  (Non-Color, Tangent-Space)
  3. T_<FbxName>_MaskMap.png (Linear RGBA: R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness)
Plus 1 shared tileable 256x256 micro-grain normal map:
  - T_WP_DetailMicroGrain_Normal.png (ZERO plaster normal maps!)
"""

import os
import bpy
import numpy as np


def _read_image_rgba(img, size):
    buf = np.empty(size * size * 4, dtype=np.float32)
    img.pixels.foreach_get(buf)
    return buf.reshape((size, size, 4)).copy()


def _save_rgba_png(arr, out_path, colorspace="sRGB", alpha=False):
    h, w, _ = arr.shape
    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    img = bpy.data.images.new("_TmpWeaponBakeSave", width=w, height=h, alpha=alpha)
    try:
        img.colorspace_settings.name = colorspace
        flat = np.clip(arr, 0.0, 1.0).astype(np.float32).ravel()
        img.pixels.foreach_set(flat)
        img.filepath_raw = abs_out
        img.file_format = "PNG"
        img.save(filepath=abs_out)
    finally:
        bpy.data.images.remove(img)


def _box_blur_2d(arr, radius=3):
    k = 2 * radius + 1
    acc = np.zeros_like(arr, dtype=np.float32)
    for dy in range(-radius, radius + 1):
        acc += np.roll(arr, dy, axis=0)
    acc /= float(k)
    out = np.zeros_like(arr, dtype=np.float32)
    for dx in range(-radius, radius + 1):
        out += np.roll(acc, dx, axis=1)
    return out / float(k)


def _attach_bake_target_to_materials(obj, bake_img):
    """Adds an unconnected active ShaderNodeTexImage pointing to bake_img on every material slot."""
    added = []
    for mat in obj.data.materials:
        if mat is None or not mat.use_nodes:
            continue
        nt = mat.node_tree
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = bake_img
        nt.nodes.active = tex
        added.append((nt, tex))
    return added


def _remove_bake_targets(added):
    for nt, tex in added:
        try:
            nt.nodes.remove(tex)
        except Exception:
            pass


def _make_channel_emit_material(src_mat, channel_kind):
    """
    Duplicates src_mat and reroutes Base Color (ALBEDO), Metallic, Roughness, or
    Geometry.Pointiness into an Emission shader so Cycles EMIT bake extracts exact
    per-pixel values cleanly WITHOUT metallic darkening Base Color!
    """
    dup = src_mat.copy()
    dup.name = f"_TmpEmit_{channel_kind}_{src_mat.name}"
    nt = dup.node_tree
    bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
    out = next((n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"), None)
    if out is None:
        out = nt.nodes.new("ShaderNodeOutputMaterial")

    emit = nt.nodes.new("ShaderNodeEmission")
    emit.inputs["Strength"].default_value = 1.0

    if channel_kind == "POINTINESS":
        geom = nt.nodes.new("ShaderNodeNewGeometry")
        ramp = nt.nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].position = 0.505
        ramp.color_ramp.elements[0].color = (0.0, 0.0, 0.0, 1.0)
        ramp.color_ramp.elements[1].position = 0.595
        ramp.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
        nt.links.new(geom.outputs["Pointiness"], ramp.inputs["Fac"])
        nt.links.new(ramp.outputs["Color"], emit.inputs["Color"])
    elif bsdf is not None:
        if channel_kind == "ALBEDO":
            inp = bsdf.inputs.get("Base Color")
            if inp is not None and inp.is_linked:
                nt.links.new(inp.links[0].from_socket, emit.inputs["Color"])
            elif inp is not None:
                emit.inputs["Color"].default_value = tuple(inp.default_value)
            else:
                emit.inputs["Color"].default_value = (0.25, 0.25, 0.25, 1.0)
        else:
            inp_name = "Metallic" if channel_kind == "METALLIC" else "Roughness"
            inp = bsdf.inputs.get(inp_name)
            if inp is not None and inp.is_linked:
                src_sock = inp.links[0].from_socket
                nt.links.new(src_sock, emit.inputs["Color"])
            else:
                val = float(inp.default_value) if inp is not None else (0.0 if channel_kind == "METALLIC" else 0.5)
                emit.inputs["Color"].default_value = (val, val, val, 1.0)
    else:
        val = 0.25 if channel_kind == "ALBEDO" else (0.0 if channel_kind == "METALLIC" else 0.5)
        emit.inputs["Color"].default_value = (val, val, val, 1.0)

    for lnk in list(out.inputs["Surface"].links):
        nt.links.remove(lnk)
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
    return dup


def _run_cycles_bake_pass(obj, bake_type, size, samples=24, margin=8, colorspace="Non-Color"):
    img = bpy.data.images.new(f"_Bake_{bake_type}", width=size, height=size, alpha=False)
    img.colorspace_settings.name = colorspace
    added = _attach_bake_target_to_materials(obj, img)
    try:
        scene = bpy.context.scene
        scene.render.engine = "CYCLES"
        scene.cycles.device = "CPU"
        scene.cycles.samples = samples
        scene.cycles.use_denoising = False
        scene.render.bake.margin = margin
        scene.render.bake.use_clear = True
        scene.render.bake.use_selected_to_active = False

        if bake_type == "DIFFUSE":
            scene.render.bake.use_pass_direct = False
            scene.render.bake.use_pass_indirect = False
            scene.render.bake.use_pass_color = True
        elif bake_type == "NORMAL":
            scene.render.bake.normal_space = "TANGENT"
            scene.render.bake.normal_r = "POS_X"
            scene.render.bake.normal_g = "POS_Y"
            scene.render.bake.normal_b = "POS_Z"

        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.bake(type=bake_type)
        return _read_image_rgba(img, size)
    finally:
        _remove_bake_targets(added)
        bpy.data.images.remove(img)


def _wire_baked_preview_material(obj, mat_name, alb_path, norm_path, mask_path):
    """Replaces zone materials with one clean Unity-slot material pointing at the baked PBR maps."""
    mat = bpy.data.materials.get(mat_name)
    if mat is not None:
        bpy.data.materials.remove(mat)
    mat = bpy.data.materials.new(name=mat_name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.image = bpy.data.images.load(os.path.abspath(alb_path))
    tex_alb.image.colorspace_settings.name = "sRGB"

    tex_mask = nt.nodes.new("ShaderNodeTexImage")
    tex_mask.image = bpy.data.images.load(os.path.abspath(mask_path))
    tex_mask.image.colorspace_settings.name = "Non-Color"

    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(tex_mask.outputs["Color"], sep.inputs["Color"])

    # Multiply Albedo by AO (G) subtly for Cycles studio previews (Blender 5.0 RGBA sockets are [0]=Fac, [6]=A, [7]=B, out[2]=Result)
    ao_mix = nt.nodes.new("ShaderNodeMix")
    ao_mix.data_type = "RGBA"
    ao_mix.blend_type = "MULTIPLY"
    ao_mix.inputs[0].default_value = 0.65
    nt.links.new(tex_alb.outputs["Color"], ao_mix.inputs[6])
    nt.links.new(sep.outputs["Green"], ao_mix.inputs[7])
    nt.links.new(ao_mix.outputs[2], bsdf.inputs["Base Color"])

    # Metallic from MaskMap.R
    nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])

    # Roughness = 1 - Smoothness (MaskMap.A)
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(tex_mask.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])

    # Normal from baked tangent normal map
    tex_n = nt.nodes.new("ShaderNodeTexImage")
    tex_n.image = bpy.data.images.load(os.path.abspath(norm_path))
    tex_n.image.colorspace_settings.name = "Non-Color"
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 0.85
    nt.links.new(tex_n.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    obj.data.materials.clear()
    obj.data.materials.append(mat)
    return mat


def bake_weapon_pbr_maps(obj, fbx_name, out_tex_dir, size=1024, samples=24, extra_hide_objs=None):
    """
    Runs the full Cycles PBR Bake pass on obj's canonical 'UVMap' and writes:
      - T_<fbx_name>_Albedo.png   (sRGB)
      - T_<fbx_name>_Normal.png   (Non-Color, Tangent-Space)
      - T_<fbx_name>_MaskMap.png  (Linear RGBA: R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness)
    Then rewires obj to a single clean material Mat_<fbx_name> for preview & Unity remap.
    """
    os.makedirs(out_tex_dir, exist_ok=True)
    hidden = []
    if extra_hide_objs:
        for eo in extra_hide_objs:
            if eo is not None and not eo.hide_render:
                eo.hide_render = True
                hidden.append(eo)

    orig_mats = list(obj.data.materials)
    try:
        # 1. Normal (Tangent Space)
        nrm_rgba = _run_cycles_bake_pass(obj, "NORMAL", size=size, samples=8, margin=8, colorspace="Non-Color")

        # 2. Ambient Occlusion (Cycles raytraced self-AO)
        ao_rgba = _run_cycles_bake_pass(obj, "AO", size=size, samples=samples, margin=8, colorspace="Non-Color")
        ao = np.clip(ao_rgba[:, :, 0], 0.14, 1.0)

        # 3. Albedo (via EMIT so metallic steel never darkens!), Metallic, Roughness & Pointiness
        def bake_channel(kind, cs="Non-Color", full_rgba=False):
            # Replace material slots IN-PLACE (NEVER obj.data.materials.clear()!) so every polygon's
            # material_index stays intact across multi-zone weapons and mods.
            temp_mats = []
            for idx, om in enumerate(orig_mats):
                if om is not None:
                    tm = _make_channel_emit_material(om, kind)
                    temp_mats.append(tm)
                    obj.data.materials[idx] = tm
            try:
                res = _run_cycles_bake_pass(obj, "EMIT", size=size, samples=2, margin=8, colorspace=cs)
                return np.clip(res, 0.0, 1.0) if full_rgba else np.clip(res[:, :, 0], 0.0, 1.0)
            finally:
                for idx, om in enumerate(orig_mats):
                    obj.data.materials[idx] = om
                for tm in temp_mats:
                    bpy.data.materials.remove(tm)

        alb_rgba = bake_channel("ALBEDO", cs="sRGB", full_rgba=True)
        metallic = bake_channel("METALLIC")
        roughness = bake_channel("ROUGHNESS")
        pointiness = bake_channel("POINTINESS")
    finally:
        for eo in hidden:
            eo.hide_render = False

    # Combine Pointiness + AO-difference convex highlight for crisp B=Curvature/Edge-Wear channel
    ao_blur = _box_blur_2d(ao, radius=max(2, size // 256))
    convex_ao = np.clip((ao - ao_blur) * 5.2, 0.0, 1.0)
    curvature = np.clip(pointiness * 0.65 + convex_ao * 0.75, 0.0, 1.0)
    smoothness = np.clip(1.0 - roughness, 0.08, 0.92)

    # Subtle cavity deepening in Albedo so crevices read crisply even under ambient fill
    cavity = np.clip((0.78 - ao) / 0.64, 0.0, 1.0)
    alb_out = alb_rgba.copy()
    for c in range(3):
        alb_out[:, :, c] = np.clip(alb_out[:, :, c] * (1.0 - cavity * 0.24), 0.0, 1.0)
    alb_out[:, :, 3] = 1.0

    # Pack MaskMap RGBA: R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness
    mask_rgba = np.empty((size, size, 4), dtype=np.float32)
    mask_rgba[:, :, 0] = metallic
    mask_rgba[:, :, 1] = ao
    mask_rgba[:, :, 2] = curvature
    mask_rgba[:, :, 3] = smoothness

    # Ensure valid tangent normal Z (avoid zero-alpha/black padding pixels on UV borders)
    nrm_out = nrm_rgba.copy()
    bad_n = (nrm_out[:, :, 2] < 0.1)
    nrm_out[bad_n, 0] = 0.5
    nrm_out[bad_n, 1] = 0.5
    nrm_out[bad_n, 2] = 1.0
    nrm_out[:, :, 3] = 1.0

    alb_path = os.path.join(out_tex_dir, f"T_{fbx_name}_Albedo.png")
    norm_path = os.path.join(out_tex_dir, f"T_{fbx_name}_Normal.png")
    mask_path = os.path.join(out_tex_dir, f"T_{fbx_name}_MaskMap.png")

    _save_rgba_png(alb_out, alb_path, colorspace="sRGB", alpha=False)
    _save_rgba_png(nrm_out, norm_path, colorspace="Non-Color", alpha=False)
    _save_rgba_png(mask_rgba, mask_path, colorspace="Non-Color", alpha=True)

    # Replace zone materials with clean single baked material slot Mat_<fbx_name>
    mat_name = f"Mat_{fbx_name}"
    _wire_baked_preview_material(obj, mat_name, alb_path, norm_path, mask_path)
    print(f"[WEAPON V2 BAKER] Baked {fbx_name} ({size}x{size}, {samples}spp) -> Albedo / Normal / MaskMap (slot={mat_name})")
    return {"albedo": alb_path, "normal": norm_path, "mask": mask_path, "material": mat_name}


def ensure_shared_micrograin_normal(out_tex_dir, size=256):
    """
    Generates a clean, seamless 256x256 micro-metal/polymer grain normal map in pure NumPy
    (NEVER plaster!). Safe, subtle tactile grain for close-up FP weapon inspection (~0.08 MB BC5).
    """
    out_path = os.path.join(out_tex_dir, "T_WP_DetailMicroGrain_Normal.png")
    os.makedirs(out_tex_dir, exist_ok=True)
    rng = np.random.default_rng(20261217)
    # Periodic multi-octave fine bead-blasted metal/polymer height field
    h1 = rng.standard_normal((size, size)).astype(np.float32)
    h2 = _box_blur_2d(h1, radius=1)
    h3 = _box_blur_2d(h1, radius=2)
    height = (h1 * 0.45 + h2 * 0.35 + h3 * 0.20) * 0.18

    # Finite-difference tangent normal (periodic wrap via np.roll -> 100% seamless!)
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 1.4
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 1.4
    nz = np.ones_like(height)
    inv_len = 1.0 / np.sqrt(dx * dx + dy * dy + nz * nz + 1e-8)

    nrm = np.empty((size, size, 4), dtype=np.float32)
    nrm[:, :, 0] = np.clip(-dx * inv_len * 0.5 + 0.5, 0.0, 1.0)
    nrm[:, :, 1] = np.clip(-dy * inv_len * 0.5 + 0.5, 0.0, 1.0)
    nrm[:, :, 2] = np.clip(nz * inv_len * 0.5 + 0.5, 0.0, 1.0)
    nrm[:, :, 3] = 1.0

    _save_rgba_png(nrm, out_path, colorspace="Non-Color", alpha=False)
    print(f"[WEAPON V2 BAKER] Generated shared micro-grain detail normal: {out_path} ({size}x{size})")
    return out_path
