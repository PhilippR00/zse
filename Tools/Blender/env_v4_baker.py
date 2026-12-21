"""
ZSE Environment-Pipeline v4 Cycles PBR Baker & Look-Dev Renderer (Strictly Export-Free)
======================================================================================
Pure Blender 5.0 + NumPy (zero PIL dependency, ZERO FBX exports!).

Provides:
  1. bake_object_pbr_maps():
       Direct Cycles bake onto an object's canonical 'UVMap' (Albedo / Normal / MaskMap).
  2. bake_relief_atlas_pbr():
       High-to-low Cycles bake from procedural 3D relief tile geometry onto a flat UV
       quad [0..2, 0..2] -> 2048x2048 URP-ready PBR sets:
         - *_Albedo.png  (sRGB)
         - *_Normal.png  (Non-Color, Tangent-Space OpenGL +X/+Y/+Z)
         - *_MaskMap.png (Linear RGBA: R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness)
  3. render_lookdev_grid():
       Late-autumn overcast softbox Cycles studio showcase renderer with contact-shadow
       ground plane, AgX tone mapping, pure-NumPy compositing & crisp bitmap labels.
"""

import math
import os
import bpy
import numpy as np
from mathutils import Vector


# ---------------------------------------------------------------------------
# Low-level Image & NumPy Helpers (No PIL)
# ---------------------------------------------------------------------------

def read_image_rgba(img):
    w, h = img.size[0], img.size[1]
    buf = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(buf)
    return buf.reshape((h, w, 4)).copy()


def load_png_rgba(path):
    img = bpy.data.images.load(os.path.abspath(path), check_existing=False)
    try:
        return read_image_rgba(img)
    finally:
        bpy.data.images.remove(img)


def save_rgba_png(arr, out_path, colorspace="sRGB", alpha=False):
    h, w, _ = arr.shape
    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    img = bpy.data.images.new("_TmpEnvV4Save", width=w, height=h, alpha=alpha, float_buffer=False)
    try:
        img.colorspace_settings.name = colorspace
        flat = np.clip(arr, 0.0, 1.0).astype(np.float32).ravel()
        img.pixels.foreach_set(flat)
        img.filepath_raw = abs_out
        img.file_format = "PNG"
        img.save(filepath=abs_out)
    finally:
        bpy.data.images.remove(img)


def box_blur_2d(arr, radius=3):
    k = 2 * radius + 1
    acc = np.zeros_like(arr, dtype=np.float32)
    for dy in range(-radius, radius + 1):
        acc += np.roll(arr, dy, axis=0)
    acc /= float(k)
    out = np.zeros_like(arr, dtype=np.float32)
    for dx in range(-radius, radius + 1):
        out += np.roll(acc, dx, axis=1)
    return out / float(k)


def _linear_to_srgb_np(x):
    x = np.clip(x, 0.0, 1.0)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1.0 / 2.4) - 0.055)


# Minimal 5x7 uppercase/digit/symbol bitmap font for crisp pure-NumPy showcase labels
_FONT_5X7 = {
    "A": ["01110", "10001", "10001", "11111", "10001", "10001", "10001"],
    "B": ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
    "C": ["01111", "10000", "10000", "10000", "10000", "10000", "01111"],
    "D": ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
    "E": ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
    "F": ["11111", "10000", "10000", "11110", "10000", "10000", "10000"],
    "G": ["01111", "10000", "10000", "10111", "10001", "10001", "01110"],
    "H": ["10001", "10001", "10001", "11111", "10001", "10001", "10001"],
    "I": ["01110", "00100", "00100", "00100", "00100", "00100", "01110"],
    "J": ["00111", "00010", "00010", "00010", "10010", "10010", "01100"],
    "K": ["10001", "10010", "10100", "11000", "10100", "10010", "10001"],
    "L": ["10000", "10000", "10000", "10000", "10000", "10000", "11111"],
    "M": ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],
    "N": ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
    "O": ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
    "P": ["11110", "10001", "10001", "11110", "10000", "10000", "10000"],
    "Q": ["01110", "10001", "10001", "10001", "10101", "10010", "01101"],
    "R": ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
    "S": ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
    "T": ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
    "U": ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
    "V": ["10001", "10001", "10001", "10001", "10001", "01010", "00100"],
    "W": ["10001", "10001", "10001", "10101", "10101", "11011", "10001"],
    "X": ["10001", "10001", "01010", "00100", "01010", "10001", "10001"],
    "Y": ["10001", "10001", "01010", "00100", "00100", "00100", "00100"],
    "Z": ["11111", "00001", "00010", "00100", "01000", "10000", "11111"],
    "0": ["01110", "10011", "10101", "10101", "11001", "10001", "01110"],
    "1": ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
    "2": ["01110", "10001", "00001", "00110", "01000", "10000", "11111"],
    "3": ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
    "4": ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
    "5": ["11111", "10000", "10000", "11110", "00001", "00001", "11110"],
    "6": ["01110", "10000", "10000", "11110", "10001", "10001", "01110"],
    "7": ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
    "8": ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
    "9": ["01110", "10001", "10001", "01111", "00001", "00001", "01110"],
    "/": ["00001", "00010", "00010", "00100", "01000", "01000", "10000"],
    "-": ["00000", "00000", "00000", "11111", "00000", "00000", "00000"],
    "_": ["00000", "00000", "00000", "00000", "00000", "00000", "11111"],
    ".": ["00000", "00000", "00000", "00000", "00000", "01100", "01100"],
    ":": ["00000", "01100", "01100", "00000", "01100", "01100", "00000"],
    "&": ["01100", "10010", "10100", "01000", "10101", "10010", "01101"],
    "+": ["00000", "00100", "00100", "11111", "00100", "00100", "00000"],
    " ": ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
}


def draw_label_on_rgba(img, text, x_left, y_top_from_top, scale=2, color=(0.94, 0.96, 0.98), bg_alpha=0.68):
    """Draws crisp bitmap label onto bottom-to-top Blender RGBA float array."""
    h, w, _ = img.shape
    txt = text.upper()
    char_w = 6 * scale
    box_w = len(txt) * char_w + 8 * scale
    box_h = 9 * scale + 2 * scale
    y_max = h - int(y_top_from_top)
    y_min = max(0, y_max - box_h)
    x_min = max(0, int(x_left))
    x_max = min(w, x_min + box_w)
    if x_min >= x_max or y_min >= y_max:
        return
    # Subtle dark translucent badge behind label
    img[y_min:y_max, x_min:x_max, 0] *= (1.0 - bg_alpha)
    img[y_min:y_max, x_min:x_max, 1] *= (1.0 - bg_alpha)
    img[y_min:y_max, x_min:x_max, 2] *= (1.0 - bg_alpha)
    img[y_min:y_max, x_min:x_max, 0] += 0.04 * bg_alpha
    img[y_min:y_max, x_min:x_max, 1] += 0.05 * bg_alpha
    img[y_min:y_max, x_min:x_max, 2] += 0.07 * bg_alpha

    cy = y_max - 2 * scale
    cx = x_min + 4 * scale
    for ch in txt:
        glyph = _FONT_5X7.get(ch, _FONT_5X7[" "])
        for r, row in enumerate(glyph):
            for c, bit in enumerate(row):
                if bit == "1":
                    py1 = cy - r * scale
                    py0 = max(0, py1 - scale)
                    px0 = cx + c * scale
                    px1 = min(w, px0 + scale)
                    if 0 <= py0 < py1 <= h and 0 <= px0 < px1 <= w:
                        img[py0:py1, px0:px1, 0] = color[0]
                        img[py0:py1, px0:px1, 1] = color[1]
                        img[py0:py1, px0:px1, 2] = color[2]
        cx += char_w


# ---------------------------------------------------------------------------
# Cycles PBR Baking Helpers (Pure Blender 5.0)
# ---------------------------------------------------------------------------

def _attach_bake_target(objs, bake_img):
    added = []
    seen_mats = set()
    for obj in objs:
        for mat in obj.data.materials:
            if mat is None or not mat.use_nodes or mat.name in seen_mats:
                continue
            seen_mats.add(mat.name)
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
    dup = src_mat.copy()
    dup.name = f"_TmpEmitV4_{channel_kind}_{src_mat.name}"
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
        ramp.color_ramp.elements[0].position = 0.503
        ramp.color_ramp.elements[0].color = (0.0, 0.0, 0.0, 1.0)
        ramp.color_ramp.elements[1].position = 0.590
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
                nt.links.new(inp.links[0].from_socket, emit.inputs["Color"])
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


def _configure_cycles_bake(scene, samples, margin, selected_to_active=False, extrusion=0.06, max_ray_dist=0.14):
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.max_bounces = 1
    scene.cycles.diffuse_bounces = 0
    scene.cycles.glossy_bounces = 0
    scene.cycles.transmission_bounces = 0
    scene.cycles.volume_bounces = 0
    scene.cycles.transparent_max_bounces = 0
    scene.cycles.ao_bounces = 1
    scene.cycles.ao_bounces_render = 1
    scene.cycles.sample_clamp_indirect = 0.0
    try:
        scene.cycles.use_denoising = False
    except Exception:
        pass
    scene.render.bake.margin = margin
    scene.render.bake.margin_type = "EXTEND"
    scene.render.bake.use_clear = True
    scene.render.bake.use_selected_to_active = selected_to_active
    if selected_to_active:
        scene.render.bake.cage_extrusion = extrusion
        scene.render.bake.max_ray_distance = max_ray_dist


def _run_bake_pass(low_obj, high_objs, bake_type, size, samples=16, margin=8,
                   colorspace="Non-Color", float_buf=True, extrusion=0.06, max_ray_dist=0.14):
    img = bpy.data.images.new(f"_BakeV4_{bake_type}", width=size, height=size, alpha=False, float_buffer=float_buf)
    img.colorspace_settings.name = colorspace
    s2a = bool(high_objs)
    added = _attach_bake_target([low_obj], img)
    try:
        scene = bpy.context.scene
        _configure_cycles_bake(scene, samples=samples, margin=margin,
                               selected_to_active=s2a, extrusion=extrusion, max_ray_dist=max_ray_dist)
        if bake_type == "NORMAL":
            scene.render.bake.normal_space = "TANGENT"
            scene.render.bake.normal_r = "POS_X"
            scene.render.bake.normal_g = "POS_Y"
            scene.render.bake.normal_b = "POS_Z"
        bpy.ops.object.select_all(action="DESELECT")
        if s2a:
            for ho in high_objs:
                ho.select_set(True)
        low_obj.select_set(True)
        bpy.context.view_layer.objects.active = low_obj
        bpy.ops.object.bake(type=bake_type)
        return read_image_rgba(img)
    finally:
        _remove_bake_targets(added)
        bpy.data.images.remove(img)


def bake_relief_atlas_pbr(low_obj, high_objs, out_tex_dir, base_name,
                          size=2048, ao_samples=16, extrusion=0.08, max_ray_dist=0.22,
                          cavity_darken=0.26, ao_floor=0.18, margin=12,
                          normal_strength=1.0, smooth_clamp=(0.06, 0.94)):
    """
    Bakes a full URP-ready 2K PBR texture set from 3D high-detail relief geometry (high_objs)
    onto a flat UV quad (low_obj) with zero PIL dependency:
      - <base_name>_Albedo.png  (sRGB)
      - <base_name>_Normal.png  (Non-Color, Tangent-Space OpenGL +X/+Y/+Z)
      - <base_name>_MaskMap.png (Linear RGBA: R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness)
    """
    os.makedirs(out_tex_dir, exist_ok=True)

    # Join high_objs into a single mesh for dramatically faster Cycles BVH & bake passes
    if len(high_objs) > 1:
        bpy.ops.object.select_all(action="DESELECT")
        for ho in high_objs:
            ho.select_set(True)
        bpy.context.view_layer.objects.active = high_objs[0]
        bpy.ops.object.join()
        high_objs = [bpy.context.view_layer.objects.active]
        high_objs[0].name = f"_HighJoined_{base_name}"

    saved_mats = {ho.name: list(ho.data.materials) for ho in high_objs}

    # Ensure low_obj has a valid dummy material so active target node works cleanly
    if len(low_obj.data.materials) == 0:
        dm = bpy.data.materials.new("_BakeTargetMat")
        dm.use_nodes = True
        low_obj.data.materials.append(dm)

    # 1. Tangent-Space Normal (3D relief + shader Bump!)
    print(f"[ENV V4 BAKER] {base_name}: pass 1/6 NORMAL ({size}x{size})...", flush=True)
    nrm_rgba = _run_bake_pass(low_obj, high_objs, "NORMAL", size=size, samples=1,
                              margin=margin, colorspace="Non-Color", float_buf=True,
                              extrusion=extrusion, max_ray_dist=max_ray_dist)

    # 2. Raytraced Ambient Occlusion
    print(f"[ENV V4 BAKER] {base_name}: pass 2/6 AO ({ao_samples}spp)...", flush=True)
    ao_rgba = _run_bake_pass(low_obj, high_objs, "AO", size=size, samples=ao_samples,
                             margin=margin, colorspace="Non-Color", float_buf=True,
                             extrusion=extrusion, max_ray_dist=max_ray_dist)
    ao = np.clip(ao_rgba[:, :, 0], ao_floor, 1.0)

    # 3. EMIT channels (exact linear albedo without metallic darkening, metallic, roughness, pointiness)
    def bake_channel(kind, full_rgba=False):
        print(f"[ENV V4 BAKER] {base_name}: pass EMIT {kind}...", flush=True)
        temp_mats = []
        mat_map = {}
        try:
            for ho in high_objs:
                for idx, om in enumerate(saved_mats[ho.name]):
                    if om is None:
                        continue
                    if om.name not in mat_map:
                        tm = _make_channel_emit_material(om, kind)
                        mat_map[om.name] = tm
                        temp_mats.append(tm)
                    ho.data.materials[idx] = mat_map[om.name]
            res = _run_bake_pass(low_obj, high_objs, "EMIT", size=size, samples=1,
                                 margin=margin, colorspace="Non-Color", float_buf=True,
                                 extrusion=extrusion, max_ray_dist=max_ray_dist)
            return np.clip(res, 0.0, 1.0) if full_rgba else np.clip(res[:, :, 0], 0.0, 1.0)
        finally:
            for ho in high_objs:
                for idx, om in enumerate(saved_mats[ho.name]):
                    ho.data.materials[idx] = om
            for tm in temp_mats:
                bpy.data.materials.remove(tm)

    alb_lin = bake_channel("ALBEDO", full_rgba=True)
    metallic = bake_channel("METALLIC")
    roughness = bake_channel("ROUGHNESS")
    pointiness = bake_channel("POINTINESS")

    # Compute rich B = Curvature / Edge-Wear from Cycles Pointiness + multi-scale AO ridge difference
    ao_blur = box_blur_2d(ao, radius=max(3, size // 256))
    convex_ao = np.clip((ao - ao_blur) * 5.0, 0.0, 1.0)
    curvature = np.clip(pointiness * 0.62 + convex_ao * 0.80, 0.0, 1.0)
    smoothness = np.clip(1.0 - roughness, smooth_clamp[0], smooth_clamp[1])

    # Subtle cavity deepening in Albedo (linear space)
    cavity = np.clip((0.82 - ao) / max(0.05, 0.82 - ao_floor), 0.0, 1.0)
    alb_out_lin = alb_lin.copy()
    for c in range(3):
        alb_out_lin[:, :, c] = np.clip(alb_out_lin[:, :, c] * (1.0 - cavity * cavity_darken), 0.0, 1.0)
    # Save sRGB PNG directly (convert linear -> sRGB explicitly only when writing non-color buffer,
    # OR pass linear float pixels into float_buffer=False with colorspace="sRGB" — explicit sRGB conversion
    # stored in Non-Color bypasses any Blender OCIO ambiguity and guarantees exact sRGB PNG bytes!)
    alb_out_srgb = np.ones((size, size, 4), dtype=np.float32)
    alb_out_srgb[:, :, :3] = _linear_to_srgb_np(alb_out_lin[:, :, :3])

    # MaskMap RGBA: R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness (Linear)
    mask_rgba = np.empty((size, size, 4), dtype=np.float32)
    mask_rgba[:, :, 0] = metallic
    mask_rgba[:, :, 1] = ao
    mask_rgba[:, :, 2] = curvature
    mask_rgba[:, :, 3] = smoothness

    # Tangent Normal validation & optional strength scaling
    nrm_out = nrm_rgba.copy()
    nx = (nrm_out[:, :, 0] - 0.5) * 2.0 * normal_strength
    ny = (nrm_out[:, :, 1] - 0.5) * 2.0 * normal_strength
    nz = np.maximum(0.01, (nrm_out[:, :, 2] - 0.5) * 2.0)
    inv_l = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    nrm_out[:, :, 0] = np.clip(nx * inv_l * 0.5 + 0.5, 0.0, 1.0)
    nrm_out[:, :, 1] = np.clip(ny * inv_l * 0.5 + 0.5, 0.0, 1.0)
    nrm_out[:, :, 2] = np.clip(nz * inv_l * 0.5 + 0.5, 0.0, 1.0)
    bad_n = (nrm_rgba[:, :, 2] < 0.08)
    nrm_out[bad_n, 0] = 0.5
    nrm_out[bad_n, 1] = 0.5
    nrm_out[bad_n, 2] = 1.0
    nrm_out[:, :, 3] = 1.0

    alb_path = os.path.join(out_tex_dir, f"{base_name}_Albedo.png")
    norm_path = os.path.join(out_tex_dir, f"{base_name}_Normal.png")
    mask_path = os.path.join(out_tex_dir, f"{base_name}_MaskMap.png")

    # Note: write pre-encoded sRGB pixels with Non-Color metadata to avoid double-gamma on Blender save
    # Wait: verify Blender 5.0 PNG save behavior — saving linear into sRGB PNG works reliably via
    # colorspace="sRGB" when passing linear pixels, whereas Non-Color writes raw bytes!
    # We use Non-Color raw-bytes with explicit _linear_to_srgb_np so PNG byte values are 100% deterministic!
    save_rgba_png(alb_out_srgb, alb_path, colorspace="Non-Color", alpha=False)
    save_rgba_png(nrm_out, norm_path, colorspace="Non-Color", alpha=False)
    save_rgba_png(mask_rgba, mask_path, colorspace="Non-Color", alpha=True)

    print(f"[ENV V4 BAKER] Baked {base_name} ({size}x{size}, AO {ao_samples}spp) -> Albedo / Normal / MaskMap", flush=True)
    return {"albedo": alb_path, "normal": norm_path, "mask": mask_path}


def bake_object_pbr_maps(obj, out_tex_dir, base_name, size=2048, ao_samples=20, margin=10):
    """Direct Cycles PBR bake onto obj's canonical 'UVMap' (reuses same URP MaskMap contract)."""
    return bake_relief_atlas_pbr(
        low_obj=obj, high_objs=[], out_tex_dir=out_tex_dir, base_name=base_name,
        size=size, ao_samples=ao_samples, margin=margin,
    )


def build_pbr_material_from_maps(mat_name, alb_path, norm_path, mask_path,
                                 tint=(1.0, 1.0, 1.0, 1.0), ao_mix_fac=0.45,
                                 normal_strength=0.90, coat_weight=0.0, coat_rough=0.14):
    """Creates/updates a Principled BSDF material wired to baked Albedo/Normal/MaskMap PNGs."""
    mat = bpy.data.materials.get(mat_name)
    if mat is None:
        mat = bpy.data.materials.new(name=mat_name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    if coat_weight > 0.0 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat_weight
        bsdf.inputs["Coat Roughness"].default_value = coat_rough
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.image = bpy.data.images.load(os.path.abspath(alb_path), check_existing=True)
    tex_alb.image.colorspace_settings.name = "sRGB"

    tex_mask = nt.nodes.new("ShaderNodeTexImage")
    tex_mask.image = bpy.data.images.load(os.path.abspath(mask_path), check_existing=True)
    tex_mask.image.colorspace_settings.name = "Non-Color"

    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(tex_mask.outputs["Color"], sep.inputs["Color"])

    # Tint * Albedo (Blender 5.0 ShaderNodeMix RGBA sockets: [0]=Fac, [6]=A, [7]=B, out[2]=Result)
    tint_mix = nt.nodes.new("ShaderNodeMix")
    tint_mix.data_type = "RGBA"
    tint_mix.blend_type = "MULTIPLY"
    tint_mix.inputs[0].default_value = 1.0
    tint_mix.inputs[7].default_value = tint
    nt.links.new(tex_alb.outputs["Color"], tint_mix.inputs[6])

    ao_mix = nt.nodes.new("ShaderNodeMix")
    ao_mix.data_type = "RGBA"
    ao_mix.blend_type = "MULTIPLY"
    ao_mix.inputs[0].default_value = ao_mix_fac
    nt.links.new(tint_mix.outputs[2], ao_mix.inputs[6])
    nt.links.new(sep.outputs["Green"], ao_mix.inputs[7])
    nt.links.new(ao_mix.outputs[2], bsdf.inputs["Base Color"])

    nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])

    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(tex_mask.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])

    tex_n = nt.nodes.new("ShaderNodeTexImage")
    tex_n.image = bpy.data.images.load(os.path.abspath(norm_path), check_existing=True)
    tex_n.image.colorspace_settings.name = "Non-Color"
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = normal_strength
    nt.links.new(tex_n.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


# ---------------------------------------------------------------------------
# Cycles Late-Autumn Softbox Look-Dev Studio Renderer
# ---------------------------------------------------------------------------

def setup_late_autumn_studio(center, scale=3.0, samples=28, ground_z=0.0):
    """Sets up neutral overcast late-autumn softbox lighting + matte asphalt-grey shadow floor."""
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.04
    scene.cycles.max_bounces = 4
    scene.cycles.diffuse_bounces = 2
    scene.cycles.glossy_bounces = 2
    scene.cycles.transmission_bounces = 3
    scene.cycles.transparent_max_bounces = 4
    try:
        scene.cycles.use_denoising = True
    except Exception:
        pass
    scene.render.film_transparent = False
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.view_settings.view_transform = "AgX"
    try:
        scene.view_settings.look = "AgX - Medium High Contrast"
    except Exception:
        pass

    world = bpy.data.worlds.new("_LookDevAutumnWorld")
    scene.world = world
    world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    tex_coord = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.0
    ramp.color_ramp.elements[0].color = (0.14, 0.16, 0.18, 1.0)
    ramp.color_ramp.elements[1].position = 0.55
    ramp.color_ramp.elements[1].color = (0.50, 0.57, 0.67, 1.0)
    nt.links.new(tex_coord.outputs["Generated"], sep.inputs["Vector"])
    nt.links.new(sep.outputs["Z"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = 1.15
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    temp_objs = []

    # Matte neutral studio asphalt/concrete ground plane receiving crisp contact shadows
    bpy.ops.mesh.primitive_plane_add(size=max(40.0, scale * 18.0), location=(center.x, center.y, ground_z))
    floor = bpy.context.active_object
    floor.name = "_LookDevGround"
    fm = bpy.data.materials.new("_LookDevGroundMat")
    fm.use_nodes = True
    fnt = fm.node_tree
    fbsdf = fnt.nodes.get("Principled BSDF")
    tc = fnt.nodes.new("ShaderNodeTexCoord")
    ns = fnt.nodes.new("ShaderNodeTexNoise")
    ns.inputs["Scale"].default_value = 14.0
    ns.inputs["Detail"].default_value = 6.0
    rmp = fnt.nodes.new("ShaderNodeValToRGB")
    rmp.color_ramp.elements[0].color = (0.12, 0.125, 0.132, 1.0)
    rmp.color_ramp.elements[1].color = (0.19, 0.195, 0.202, 1.0)
    fnt.links.new(tc.outputs["Object"], ns.inputs["Vector"])
    fnt.links.new(ns.outputs["Fac"], rmp.inputs["Fac"])
    fnt.links.new(rmp.outputs["Color"], fbsdf.inputs["Base Color"])
    fbsdf.inputs["Roughness"].default_value = 0.88
    floor.data.materials.append(fm)
    temp_objs.append(floor)

    def add_area(name, offset, energy_mul, size_val, color):
        ld = bpy.data.lights.new(name=name, type="AREA")
        ld.shape = "RECTANGLE"
        ld.size = size_val
        ld.size_y = size_val * 0.65
        ld.energy = energy_mul * (scale ** 2)
        ld.color = color
        lo = bpy.data.objects.new(name, ld)
        bpy.context.collection.objects.link(lo)
        lo.location = center + Vector(offset) * scale
        lo.rotation_euler = (center - lo.location).to_track_quat("-Z", "Y").to_euler()
        temp_objs.append(lo)

    # Late-autumn overcast softbox + gentle low warm break-through key + cool rim
    add_area("AutumnKeySoftbox", (-2.6, -2.2, 2.2), 34.0, scale * 2.2, (1.00, 0.94, 0.86))
    add_area("AutumnCoolFill",   (2.8, -1.5, 1.8),  16.0, scale * 2.8, (0.76, 0.86, 1.00))
    add_area("AutumnRearRim",    (1.4,  2.8, 2.4),  28.0, scale * 2.2, (0.84, 0.91, 1.00))
    add_area("AutumnTopDiff",    (0.0, -0.2, 3.6),  20.0, scale * 3.4, (0.90, 0.93, 0.98))

    cam_data = bpy.data.cameras.new("_LookDevCam")
    cam_data.lens = 50.0
    cam_data.clip_start = 0.05
    cam_data.clip_end = 150.0
    cam_obj = bpy.data.objects.new("_LookDevCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    scene.camera = cam_obj
    temp_objs.append(cam_obj)
    return cam_obj, cam_data, world, temp_objs


def cleanup_lookdev_studio(world, temp_objs):
    for o in temp_objs:
        try:
            bpy.data.objects.remove(o, do_unlink=True)
        except Exception:
            pass
    if world is not None:
        try:
            bpy.data.worlds.remove(world)
        except Exception:
            pass


def render_lookdev_grid(shots, out_path, cols=4, rows=3, out_w=2048, out_h=1280, samples=24, header_title=""):
    """
    Renders a list of prepared studio shots into a crisp contact sheet PNG (out_w x out_h).
    Each item in `shots` is a dict:
      {
        "label": str,
        "load_fn": callable() -> list[bpy.types.Object],   # populates clean scene OR returns objects
        "cam_loc": tuple/Vector,
        "cam_tgt": tuple/Vector,
        "lens": float (optional, default 48.0),
        "studio_center": tuple/Vector (optional),
        "studio_scale": float (optional, default 3.0),
      }
    Pure Blender Cycles + NumPy, zero PIL!
    """
    tile_w = out_w // cols
    tile_h = out_h // rows
    sheet = np.ones((out_h, out_w, 4), dtype=np.float32)
    sheet[:, :, 0] = 0.07
    sheet[:, :, 1] = 0.08
    sheet[:, :, 2] = 0.095
    sheet[:, :, 3] = 1.0

    tmp_dir = os.path.dirname(os.path.abspath(out_path))
    os.makedirs(tmp_dir, exist_ok=True)
    tmp_png = os.path.join(tmp_dir, "_tmp_lookdev_tile.png")

    for idx, shot in enumerate(shots[: cols * rows]):
        r = idx // cols
        c = idx % cols
        bpy.ops.wm.read_factory_settings(use_empty=True)
        shot["load_fn"]()
        sc = Vector(shot.get("studio_center", (0.0, 0.0, 0.85)))
        scale = float(shot.get("studio_scale", 3.2))
        cam_obj, cam_data, world, temp_objs = setup_late_autumn_studio(sc, scale=scale, samples=samples, ground_z=0.0)
        scene = bpy.context.scene
        scene.render.resolution_x = tile_w
        scene.render.resolution_y = tile_h
        cam_data.lens = float(shot.get("lens", 48.0))
        cam_loc = Vector(shot["cam_loc"])
        cam_tgt = Vector(shot["cam_tgt"])
        cam_obj.location = cam_loc
        cam_obj.rotation_euler = (cam_tgt - cam_loc).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = tmp_png
        print(f"[ENV V4 LOOKDEV] Rendering tile {idx + 1}/{len(shots)}: {shot['label']}...", flush=True)
        bpy.ops.render.render(write_still=True)
        tile = load_png_rgba(tmp_png)
        cleanup_lookdev_studio(world, temp_objs)

        # Place tile top-to-bottom (remember NumPy axis 0 is bottom-to-top!)
        y1 = out_h - r * tile_h
        y0 = y1 - tile_h
        x0 = c * tile_w
        x1 = x0 + tile_w
        sheet[y0:y1, x0:x1, :] = tile
        draw_label_on_rgba(sheet, shot["label"], x0 + 10, r * tile_h + 10, scale=2)

    try:
        if os.path.exists(tmp_png):
            os.remove(tmp_png)
    except Exception:
        pass

    # Crisp 2px slate borders
    for r in range(1, rows):
        yy = r * tile_h
        sheet[yy - 1 : yy + 1, :, :3] = 0.24
    for c in range(1, cols):
        xx = c * tile_w
        sheet[:, xx - 1 : xx + 1, :3] = 0.24

    if header_title:
        draw_label_on_rgba(sheet, header_title, 12, out_h - 30, scale=2, color=(0.86, 0.90, 0.96), bg_alpha=0.75)

    save_rgba_png(sheet, out_path, colorspace="Non-Color", alpha=False)
    print(f"[ENV V4 LOOKDEV] Saved showcase sheet: {out_path} ({out_w}x{out_h}, {len(shots)} shots)", flush=True)
    return out_path
