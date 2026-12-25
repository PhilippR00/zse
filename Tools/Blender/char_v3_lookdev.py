"""
ZSE Character-Pipeline v3 Studio LookDev Renderer (STRICT EXPORT-FREE, Pure bpy + numpy, 0 PIL)

Renders Cycles studio turnarounds, face close-up, NoBeanie toggle view, and LOD1/LOD2
comparison views under AgX with 3-point lighting, stitches them into a clean 4x2
contact sheet (default 2400x1600 px) with crisp divider lines & bitmap labels,
and optionally saves individual full-res PNG shots for visual review.

STRICT SINGLE-OWNER RULE:
This module is strictly export-free and uses only bpy, bmesh, mathutils, and numpy (no PIL).
"""

import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector


# Minimal 5x7 uppercase bitmap font (pure Python, zero PIL/font-file dependency)
_FONT_5X7 = {
    "A": ["01110", "10001", "10001", "11111", "10001", "10001", "10001"],
    "B": ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
    "C": ["01110", "10001", "10000", "10000", "10000", "10001", "01110"],
    "D": ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
    "E": ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
    "F": ["11111", "10000", "10000", "11110", "10000", "10000", "10000"],
    "G": ["01110", "10001", "10000", "10111", "10001", "10001", "01110"],
    "H": ["10001", "10001", "10001", "11111", "10001", "10001", "10001"],
    "I": ["01110", "00100", "00100", "00100", "00100", "00100", "01110"],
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
    "5": ["11111", "10000", "11110", "00001", "00001", "10001", "01110"],
    "6": ["01110", "10000", "11110", "10001", "10001", "10001", "01110"],
    "7": ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
    "8": ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
    "9": ["01110", "10001", "10001", "01111", "00001", "00001", "01110"],
    " ": ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
    "/": ["00001", "00010", "00010", "00100", "01000", "01000", "10000"],
    "-": ["00000", "00000", "00000", "11111", "00000", "00000", "00000"],
    "+": ["00000", "00100", "00100", "11111", "00100", "00100", "00000"],
    "_": ["00000", "00000", "00000", "00000", "00000", "00000", "11111"],
    "(": ["00010", "00100", "01000", "01000", "01000", "00100", "00010"],
    ")": ["01000", "00100", "00010", "00010", "00010", "00100", "01000"],
    "|": ["00100", "00100", "00100", "00100", "00100", "00100", "00100"],
    ".": ["00000", "00000", "00000", "00000", "00000", "01100", "01100"],
    ":": ["00000", "01100", "01100", "00000", "01100", "01100", "00000"],
}


def _stamp_label(img_arr, text, x0=12, y_top=12, scale=2):
    """Stamps a crisp light label with subtle dark backing plate (row 0 = bottom in Blender array)."""
    h, w, _ = img_arr.shape
    msg = text.upper()
    tw = len(msg) * 6 * scale + 10
    th = 7 * scale + 8
    y_bot = max(0, h - y_top - th)
    y_end = min(h, y_bot + th)
    x_end = min(w, x0 + tw)
    img_arr[y_bot:y_end, x0:x_end, :3] *= 0.25

    cx = x0 + 5
    cy_top = h - y_top - 4
    for ch in msg:
        glyph = _FONT_5X7.get(ch, _FONT_5X7[" "])
        for r_idx, row in enumerate(glyph):
            for c_idx, bit in enumerate(row):
                if bit == "1":
                    py0 = max(0, cy_top - (r_idx + 1) * scale)
                    py1 = min(h, cy_top - r_idx * scale)
                    px0 = max(0, cx + c_idx * scale)
                    px1 = min(w, cx + (c_idx + 1) * scale)
                    img_arr[py0:py1, px0:px1, :3] = (0.94, 0.96, 0.98)
        cx += 6 * scale


def _count_tris(objs):
    if not objs:
        return 0
    total = 0
    for o in objs:
        if o is not None and o.type == "MESH" and o.data is not None:
            total += sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
    return total


def _load_and_fit(path, cw, ch):
    """Loads rendered PNG and scales cleanly to (cw, ch) RGBA float32 (row 0 = bottom)."""
    img = bpy.data.images.load(os.path.abspath(path), check_existing=False)
    try:
        if img.size[0] != cw or img.size[1] != ch:
            img.scale(cw, ch)
        buf = np.empty(cw * ch * 4, dtype=np.float32)
        img.pixels.foreach_get(buf)
        return buf.reshape((ch, cw, 4)).copy()
    finally:
        bpy.data.images.remove(img)


def _save_sheet_rgba(arr, out_path):
    h, w, _ = arr.shape
    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    img = bpy.data.images.new("_V3LookDevSheet", width=w, height=h, alpha=False)
    try:
        img.colorspace_settings.name = "Non-Color"
        img.pixels.foreach_set(np.clip(arr, 0.0, 1.0).astype(np.float32).ravel())
        img.filepath_raw = abs_out
        img.file_format = "PNG"
        img.save(filepath=abs_out)
    finally:
        bpy.data.images.remove(img)
    return abs_out


def _setup_studio_lighting(scene):
    """Builds AgX 3-point studio lighting + subtle contact-shadow disc. Returns temp objects & prev state."""
    prev_state = {
        "engine": scene.render.engine,
        "samples": scene.cycles.samples,
        "device": scene.cycles.device,
        "denoise": scene.cycles.use_denoising,
        "rx": scene.render.resolution_x,
        "ry": scene.render.resolution_y,
        "fmt": scene.render.image_settings.file_format,
        "vt": scene.view_settings.view_transform,
        "look": scene.view_settings.look,
        "world": scene.world,
        "camera": scene.camera,
    }
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.use_denoising = True
    scene.render.image_settings.file_format = "PNG"
    scene.view_settings.view_transform = "AgX"
    try:
        scene.view_settings.look = "AgX - Medium High Contrast"
    except Exception:
        scene.view_settings.look = "None"

    temp_objs = []
    world = bpy.data.worlds.new("_V3LookDevWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.095, 0.110, 0.128, 1.0)
        bg.inputs["Strength"].default_value = 0.85

    def _area(name, loc, target, energy, size, color):
        ld = bpy.data.lights.new(name=name, type="AREA")
        ld.energy = energy
        ld.size = size
        ld.color = color
        lo = bpy.data.objects.new(name, ld)
        bpy.context.collection.objects.link(lo)
        lo.location = Vector(loc)
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        temp_objs.append(lo)

    _area("_V3Key", (1.65, -2.25, 2.35), (0.0, 0.0, 1.05), 220.0, 1.4, (1.0, 0.94, 0.86))
    _area("_V3Fill", (-2.05, -1.75, 1.35), (0.0, 0.0, 0.95), 98.0, 1.9, (0.78, 0.87, 1.0))
    _area("_V3Rim", (-1.15, 2.15, 2.25), (0.0, 0.0, 1.15), 185.0, 1.25, (0.86, 0.92, 1.0))
    _area("_V3Under", (0.20, -1.60, 0.35), (0.0, 0.0, 0.55), 42.0, 1.2, (0.86, 0.90, 0.98))

    bm = bmesh.new()
    bmesh.ops.create_circle(bm, cap_ends=True, radius=2.4, segments=40)
    fmesh = bpy.data.meshes.new("_V3StudioFloor_Mesh")
    bm.to_mesh(fmesh)
    bm.free()
    floor = bpy.data.objects.new("_V3StudioFloor", fmesh)
    bpy.context.collection.objects.link(floor)
    fmat = bpy.data.materials.new("_V3StudioFloorMat")
    fmat.use_nodes = True
    fmat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.135, 0.148, 0.165, 1.0)
    fmat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.88
    floor.data.materials.append(fmat)
    temp_objs.append(floor)

    cam_data = bpy.data.cameras.new("_V3LookDevCam")
    cam_obj = bpy.data.objects.new("_V3LookDevCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    scene.camera = cam_obj
    temp_objs.append(cam_obj)

    return temp_objs, world, fmat, cam_obj, cam_data, prev_state


def _cleanup_studio(scene, temp_objs, world, fmat, prev_state):
    for o in temp_objs:
        if o and o.name in bpy.data.objects:
            bpy.data.objects.remove(o, do_unlink=True)
    if fmat and fmat.name in bpy.data.materials:
        bpy.data.materials.remove(fmat)
    scene.world = prev_state["world"]
    if world and world.name in bpy.data.worlds:
        bpy.data.worlds.remove(world)
    scene.camera = prev_state["camera"]
    scene.render.engine = prev_state["engine"]
    scene.cycles.samples = prev_state["samples"]
    scene.cycles.device = prev_state["device"]
    scene.cycles.use_denoising = prev_state["denoise"]
    scene.render.resolution_x = prev_state["rx"]
    scene.render.resolution_y = prev_state["ry"]
    scene.render.image_settings.file_format = prev_state["fmt"]
    scene.view_settings.view_transform = prev_state["vt"]
    scene.view_settings.look = prev_state["look"]


def render_character_lookdev_sheet(
    out_dir,
    prefix="Viktor",
    char_height=1.80,
    head_z=None,
    beanie_obj=None,
    l0_obj=None,
    lod0_objs=None,
    lod1_obj=None,
    lod2_obj=None,
    samples=32,
    cell_size=(600, 800),
    individual_size=(900, 1200),
    closeup_size=(900, 900),
    save_individual=True,
    divider_px=4,
):
    """
    Renders 8 studio Cycles LookDev views for the character in the current scene:
      Row 0: Front (LOD0), ThreeQuarter (LOD0), Side (LOD0), Back (LOD0)
      Row 1: FaceCloseup (LOD0), NoBeanie (LOD0), LOD1, LOD2
    Stitches all 8 views into {out_dir}/{prefix}_LookDev_Sheet.png (default 2400x1600 px)
    and saves individual full-res PNGs ({prefix}_Front.png, _ThreeQuarter.png, _Back.png,
    _FaceCloseup.png, etc.) when save_individual=True.
    """
    abs_out_dir = os.path.abspath(out_dir)
    os.makedirs(abs_out_dir, exist_ok=True)
    scene = bpy.context.scene
    bpy.context.view_layer.update()

    temp_objs, world, fmat, cam_obj, cam_data, prev_state = _setup_studio_lighting(scene)
    scene.cycles.samples = int(samples)

    # Save visibility & hair shapekey state so we restore scene cleanly
    all_lod_objs = []
    if lod0_objs:
        all_lod_objs.extend([o for o in lod0_objs if o is not None])
    if lod1_obj is not None:
        all_lod_objs.append(lod1_obj)
    if lod2_obj is not None:
        all_lod_objs.append(lod2_obj)
    if beanie_obj is not None and beanie_obj not in all_lod_objs:
        all_lod_objs.append(beanie_obj)

    saved_hide_render = {o.name: o.hide_render for o in all_lod_objs}
    saved_hair_sk = None
    hair_kb = None
    if l0_obj is not None and l0_obj.data.shape_keys and "Compressed_Hair" in l0_obj.data.shape_keys.key_blocks:
        hair_kb = l0_obj.data.shape_keys.key_blocks["Compressed_Hair"]
        saved_hair_sk = float(hair_kb.value)

    lod0_tris = _count_tris(lod0_objs) if lod0_objs else 0
    lod1_tris = _count_tris([lod1_obj]) if lod1_obj else 0
    lod2_tris = _count_tris([lod2_obj]) if lod2_obj else 0

    scale_h = max(0.75, float(char_height) / 1.80)
    mid_z = 0.50 * float(char_height)
    dist = 3.45 * max(0.95, scale_h * 1.04)
    hz = float(head_z) if head_z is not None else (0.905 * float(char_height))

    def _set_lod_mode(mode):
        if lod0_objs:
            show_l0 = mode in ("LOD0", "NOBEANIE")
            for o in lod0_objs:
                if o is not None:
                    o.hide_render = not show_l0
        if lod1_obj is not None:
            lod1_obj.hide_render = mode != "LOD1"
        if lod2_obj is not None:
            lod2_obj.hide_render = mode != "LOD2"
        if beanie_obj is not None:
            beanie_obj.hide_render = (mode == "NOBEANIE") or (mode in ("LOD1", "LOD2"))
        if hair_kb is not None:
            if mode == "NOBEANIE":
                hair_kb.value = 0.0
            elif saved_hair_sk is not None:
                hair_kb.value = saved_hair_sk

    lod0_lbl = f"LOD0 {lod0_tris / 1000.0:.1f}K" if lod0_tris else "LOD0"
    lod1_lbl = f"LOD1 {lod1_tris / 1000.0:.1f}K" if lod1_tris else "LOD1"
    lod2_lbl = f"LOD2 {lod2_tris / 1000.0:.1f}K" if lod2_tris else "LOD2"

    views = [
        ("Front",        f"FRONT / {lod0_lbl}",     (0.0, -dist, mid_z + 0.04),                     (0.0, 0.0, mid_z),        50.0, individual_size, "LOD0"),
        ("ThreeQuarter", f"3/4 / {lod0_lbl}",       (1.95 * scale_h, -2.85 * scale_h, mid_z + 0.08), (0.0, 0.0, mid_z),        50.0, individual_size, "LOD0"),
        ("Side",         f"SIDE / {lod0_lbl}",      (-dist, -0.05, mid_z + 0.04),                   (0.0, 0.03, mid_z),       50.0, individual_size, "LOD0"),
        ("Back",         f"BACK / {lod0_lbl}",      (0.45 * scale_h, dist * 0.96, mid_z + 0.14),    (0.0, 0.06, mid_z + 0.02), 50.0, individual_size, "LOD0"),
        ("FaceCloseup",  "FACE CLOSEUP",            (0.24, -0.96, hz + 0.04),                       (0.0, -0.02, hz + 0.01),  58.0, closeup_size,    "LOD0"),
        ("NoBeanie",     "NO BEANIE",               (0.95 * scale_h, -1.65 * scale_h, mid_z + 0.34), (0.0, -0.02, hz - 0.12), 52.0, individual_size, "NOBEANIE"),
        ("LOD1",         lod1_lbl,                  (1.95 * scale_h, -2.85 * scale_h, mid_z + 0.08), (0.0, 0.0, mid_z),        50.0, cell_size,       "LOD1" if lod1_obj else "LOD0"),
        ("LOD2",         lod2_lbl,                  (1.95 * scale_h, -2.85 * scale_h, mid_z + 0.08), (0.0, 0.0, mid_z),        50.0, cell_size,       "LOD2" if lod2_obj else "LOD0"),
    ]

    rendered_paths = {}
    cw, ch = cell_size
    sheet_w = cw * 4
    sheet_h = ch * 2
    sheet = np.empty((sheet_h, sheet_w, 4), dtype=np.float32)
    sheet[:, :, 0] = 0.065
    sheet[:, :, 1] = 0.075
    sheet[:, :, 2] = 0.088
    sheet[:, :, 3] = 1.0

    tmp_files = []
    try:
        for idx, (vname, label, loc, target, lens, (rx, ry), mode) in enumerate(views):
            _set_lod_mode(mode)
            scene.render.resolution_x = rx
            scene.render.resolution_y = ry
            cam_data.lens = lens
            cam_obj.location = Vector(loc)
            cam_obj.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()

            keep_file = save_individual and vname in ("Front", "ThreeQuarter", "Side", "Back", "FaceCloseup", "NoBeanie")
            out_p = os.path.join(abs_out_dir, f"{prefix}_{vname}.png" if keep_file else f"_tmp_{prefix}_{vname}.png")
            scene.render.filepath = out_p
            bpy.ops.render.render(write_still=True)
            if keep_file:
                rendered_paths[vname] = out_p
            else:
                tmp_files.append(out_p)

            tile = _load_and_fit(out_p, cw, ch)
            _stamp_label(tile, label, x0=14, y_top=14, scale=2)

            col = idx % 4
            row_top = idx // 4  # 0 = top row, 1 = bottom row
            y0 = sheet_h - (row_top + 1) * ch
            x0 = col * cw
            sheet[y0 : y0 + ch, x0 : x0 + cw, :] = tile
            print(f"[CHAR V3 LOOKDEV] Rendered {vname} ({mode}) -> {os.path.basename(out_p)}")

        # Subtle dark-slate divider lines between grid cells
        half_d = max(1, divider_px // 2)
        for c in range(1, 4):
            xs = c * cw
            sheet[:, max(0, xs - half_d) : min(sheet_w, xs + half_d), :3] = (0.20, 0.23, 0.27)
        sheet[max(0, ch - half_d) : min(sheet_h, ch + half_d), :, :3] = (0.20, 0.23, 0.27)

        sheet_path = os.path.join(abs_out_dir, f"{prefix}_LookDev_Sheet.png")
        _save_sheet_rgba(sheet, sheet_path)
        rendered_paths["Sheet"] = sheet_path
        print(f"[CHAR V3 LOOKDEV] Contact sheet saved -> {sheet_path} ({sheet_w}x{sheet_h})")
    finally:
        for tp in tmp_files:
            try:
                if os.path.isfile(tp):
                    os.remove(tp)
            except OSError:
                pass
        for o in all_lod_objs:
            if o.name in saved_hide_render:
                o.hide_render = saved_hide_render[o.name]
        if hair_kb is not None and saved_hair_sk is not None:
            hair_kb.value = saved_hair_sk
        _cleanup_studio(scene, temp_objs, world, fmat, prev_state)

    return rendered_paths


def _wire_imported_v3_materials_for_lookdev(tex_dir):
    """Wires baked v3 PNG textures onto imported FBX materials (Viktor, Zombies, Raiders) so Cycles LookDev matches Unity URP."""
    def _load_img(p, cs):
        if not p or not os.path.isfile(p):
            return None
        ap = os.path.abspath(p)
        for im in bpy.data.images:
            if im.filepath and os.path.abspath(bpy.path.abspath(im.filepath)) == ap:
                return im
        im = bpy.data.images.load(ap)
        try:
            im.colorspace_settings.name = cs
        except Exception:
            pass
        return im

    for mat in list(bpy.data.materials):
        mname = mat.name.split(".")[0]
        if not (mname.startswith("Mat_Char_V3_") or mname == "Mat_Char_LampEmissive"):
            continue
        mat.use_nodes = True
        nt = mat.node_tree
        nt.nodes.clear()
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        tc = nt.nodes.new("ShaderNodeTexCoord")

        if mname == "Mat_Char_V3_Zombie_Eye":
            im = _load_img(os.path.join(tex_dir, "T_Char_Eye_Zombie_Albedo.png"), "sRGB")
            if im:
                t = nt.nodes.new("ShaderNodeTexImage")
                t.image = im
                nt.links.new(tc.outputs["UV"], t.inputs["Vector"])
                nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
            bsdf.inputs["Roughness"].default_value = 0.08
            continue
        if mname in ("Mat_Char_V3_Raider_Eye", "Mat_Char_V3_Viktor_Eye"):
            im = _load_img(os.path.join(tex_dir, "T_Char_Eye_Viktor_Albedo.png"), "sRGB")
            if im:
                t = nt.nodes.new("ShaderNodeTexImage")
                t.image = im
                nt.links.new(tc.outputs["UV"], t.inputs["Vector"])
                nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
            bsdf.inputs["Roughness"].default_value = 0.08
            continue
        if mname == "Mat_Char_V3_Zombie_Teeth":
            bsdf.inputs["Base Color"].default_value = (0.58, 0.52, 0.39, 1.0)
            bsdf.inputs["Roughness"].default_value = 0.58
            continue
        if mname == "Mat_Char_V3_Zombie_Tongue":
            bsdf.inputs["Base Color"].default_value = (0.18, 0.025, 0.025, 1.0)
            bsdf.inputs["Roughness"].default_value = 0.24
            continue
        if mname == "Mat_Char_V3_RiotVisor":
            bsdf.inputs["Base Color"].default_value = (0.26, 0.31, 0.36, 1.0)
            bsdf.inputs["Metallic"].default_value = 0.12
            bsdf.inputs["Roughness"].default_value = 0.14
            bsdf.inputs["Alpha"].default_value = 0.30
            if "IOR" in bsdf.inputs:
                bsdf.inputs["IOR"].default_value = 1.58
            continue
        if mname == "Mat_Char_V3_RaiderLens":
            bsdf.inputs["Base Color"].default_value = (0.08, 0.11, 0.14, 1.0)
            bsdf.inputs["Metallic"].default_value = 0.22
            bsdf.inputs["Roughness"].default_value = 0.09
            bsdf.inputs["Alpha"].default_value = 0.54
            if "IOR" in bsdf.inputs:
                bsdf.inputs["IOR"].default_value = 1.56
            if "Coat Weight" in bsdf.inputs:
                bsdf.inputs["Coat Weight"].default_value = 0.65
            continue
        if mname in ("Mat_Char_V3_RaiderLamp", "Mat_Char_LampEmissive"):
            bsdf.inputs["Base Color"].default_value = (1.0, 0.90, 0.68, 1.0)
            bsdf.inputs["Roughness"].default_value = 0.08
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (1.0, 0.88, 0.62, 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = 8.5
            continue

        # Mat_Char_V3_<Short>_{Head,Outfit,Hair}
        prefix = mname.replace("Mat_Char_V3_", "T_Char_V3_")
        alb_im = _load_img(os.path.join(tex_dir, f"{prefix}_Albedo.png"), "sRGB")
        if alb_im is None:
            continue
        t_alb = nt.nodes.new("ShaderNodeTexImage")
        t_alb.image = alb_im
        nt.links.new(tc.outputs["UV"], t_alb.inputs["Vector"])

        if mname.endswith("_Hair"):
            nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])
            nt.links.new(t_alb.outputs["Alpha"], bsdf.inputs["Alpha"])
            bsdf.inputs["Roughness"].default_value = 0.68
            continue

        color_out = t_alb.outputs["Color"]
        mask_im = _load_img(os.path.join(tex_dir, f"{prefix}_MaskMap.png"), "Non-Color")
        if mask_im is not None:
            t_m = nt.nodes.new("ShaderNodeTexImage")
            t_m.image = mask_im
            nt.links.new(tc.outputs["UV"], t_m.inputs["Vector"])
            sep = nt.nodes.new("ShaderNodeSeparateColor")
            nt.links.new(t_m.outputs["Color"], sep.inputs["Color"])
            ao_mul = nt.nodes.new("ShaderNodeMix")
            ao_mul.data_type = "RGBA"
            ao_mul.blend_type = "MULTIPLY"
            ao_mul.inputs["Factor"].default_value = 0.35 if mname.endswith("_Head") else 0.48
            nt.links.new(color_out, ao_mul.inputs["A"])
            nt.links.new(sep.outputs["Green"], ao_mul.inputs["B"])
            color_out = ao_mul.outputs["Result"]
            nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])
            inv_r = nt.nodes.new("ShaderNodeMath")
            inv_r.operation = "SUBTRACT"
            inv_r.inputs[0].default_value = 1.0
            nt.links.new(t_m.outputs["Alpha"], inv_r.inputs[1])
            nt.links.new(inv_r.outputs["Value"], bsdf.inputs["Roughness"])

        nt.links.new(color_out, bsdf.inputs["Base Color"])
        norm_im = _load_img(os.path.join(tex_dir, f"{prefix}_Normal.png"), "Non-Color")
        if norm_im is not None:
            t_n = nt.nodes.new("ShaderNodeTexImage")
            t_n.image = norm_im
            nt.links.new(tc.outputs["UV"], t_n.inputs["Vector"])
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nm.inputs["Strength"].default_value = 0.92 if mname.endswith("_Head") else 1.08
            nt.links.new(t_n.outputs["Color"], nm.inputs["Color"])
            nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])


def _wire_imported_zombie_materials_for_lookdev(tex_dir):
    """Backwards-compatible alias forwarding to _wire_imported_v3_materials_for_lookdev."""
    return _wire_imported_v3_materials_for_lookdev(tex_dir)


def render_zombies_v3_lookdev_lineup(fbx_dir, out_png, tex_dir=None, samples=28):
    """
    Read-only studio LookDev showcase importing all 9 exported Zombies v3 FBXs:
      - Row 0: Full-height 9-zombie lineup (1.62m..1.96m side-by-side comparison)
      - Row 1: 9 Face close-ups (JawOpen engaged on Howler 0.95, Bruiser/Riot/Crawler/Walkers/Runners 0.45-0.65)
      - Row 2: Riot & WalkerM_A LOD0/LOD1/LOD2 strips + Crawler torn-knees & missing-shoe close-up
    Strictly read-only (ZERO export calls!).
    """
    abs_fbx_dir = os.path.abspath(fbx_dir)
    abs_out_png = os.path.abspath(out_png)
    os.makedirs(os.path.dirname(abs_out_png), exist_ok=True)
    if tex_dir is None:
        tex_dir = os.path.abspath(os.path.join(abs_fbx_dir, "..", "..", "Textures", "Characters"))

    roster = [
        ("WalkerM_A", "Char_Zombie_Walker_MaleA.fbx",   1.80, 0.55),
        ("WalkerF_A", "Char_Zombie_Walker_FemaleA.fbx", 1.68, 0.48),
        ("WalkerM_B", "Char_Zombie_Walker_MaleB.fbx",   1.77, 0.55),
        ("RunnerM",   "Char_Zombie_Runner_Male.fbx",    1.75, 0.60),
        ("RunnerF",   "Char_Zombie_Runner_Female.fbx",  1.66, 0.55),
        ("Howler",    "Char_Zombie_Howler.fbx",         1.72, 0.95),
        ("Riot",      "Char_Zombie_Riot.fbx",           1.84, 0.55),
        ("Crawler",   "Char_Zombie_Crawler.fbx",        1.62, 0.58),
        ("Bruiser",   "Char_Zombie_Bruiser.fbx",        1.96, 0.62),
    ]

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    temp_objs, world, fmat, cam_obj, cam_data, prev_state = _setup_studio_lighting(scene)
    scene.cycles.samples = int(samples)

    # Widen studio floor for 9-character lineup
    floor = bpy.data.objects.get("_V3StudioFloor")
    if floor is not None:
        floor.scale = (4.0, 2.2, 1.0)

    loaded = []
    spacing = 0.78
    x_start = -0.5 * (len(roster) - 1) * spacing

    for idx, (short, fbx_file, h_m, jaw_val) in enumerate(roster):
        fp = os.path.join(abs_fbx_dir, fbx_file)
        if not os.path.isfile(fp):
            print(f"[LOOKDEV WARN] Missing {fp}")
            continue
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=fp)
        added = [o for o in bpy.data.objects if o not in before]
        root_x = x_start + idx * spacing

        rig = next((o for o in added if o.type == "ARMATURE"), None)
        meshes = [o for o in added if o.type == "MESH"]
        lod0 = [m for m in meshes if "_LOD1" not in m.name and "_LOD2" not in m.name]
        lod1 = next((m for m in meshes if "_LOD1" in m.name), None)
        lod2 = next((m for m in meshes if "_LOD2" in m.name), None)

        for o in added:
            if o.parent is None:
                o.location.x += root_x
        if rig is None:
            for m in meshes:
                m.location.x += root_x

        loaded.append({
            "short": short,
            "height": h_m,
            "jaw_val": jaw_val,
            "x": root_x,
            "rig": rig,
            "lod0": lod0,
            "lod1": lod1,
            "lod2": lod2,
            "all_meshes": meshes,
        })

    _wire_imported_zombie_materials_for_lookdev(tex_dir)
    bpy.context.view_layer.update()

    def _set_vis(item, mode):
        for m in item["lod0"]:
            m.hide_render = mode not in ("LOD0",)
        if item["lod1"] is not None:
            item["lod1"].hide_render = (mode != "LOD1")
        if item["lod2"] is not None:
            item["lod2"].hide_render = (mode != "LOD2")

    def _set_jaw(item, val):
        for m in item["lod0"]:
            if m.data.shape_keys and "JawOpen" in m.data.shape_keys.key_blocks:
                m.data.shape_keys.key_blocks["JawOpen"].value = float(val)
            if m.data.shape_keys and "BrowAngry" in m.data.shape_keys.key_blocks:
                m.data.shape_keys.key_blocks["BrowAngry"].value = 0.65 if val > 0.1 else 0.0

    tmp_dir = os.path.join(os.path.dirname(abs_out_png), "_tmp_zombies_lineup")
    os.makedirs(tmp_dir, exist_ok=True)
    tmp_files = []

    def _render_tile(tag, loc, target, lens, rx, ry):
        scene.render.resolution_x = rx
        scene.render.resolution_y = ry
        cam_data.lens = lens
        cam_obj.location = Vector(loc)
        cam_obj.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        p = os.path.join(tmp_dir, f"{tag}.png")
        scene.render.filepath = p
        bpy.ops.render.render(write_still=True)
        tmp_files.append(p)
        return _load_and_fit(p, rx, ry)

    sheet_w = 2700
    row0_h = 820
    row1_h = 340
    row2_h = 520
    sheet_h = row0_h + row1_h + row2_h
    sheet = np.empty((sheet_h, sheet_w, 4), dtype=np.float32)
    sheet[:, :, 0] = 0.06
    sheet[:, :, 1] = 0.07
    sheet[:, :, 2] = 0.08
    sheet[:, :, 3] = 1.0

    try:
        # Brighter wide lights for full 9-zombie row
        key_l = bpy.data.objects.get("_V3Key")
        fill_l = bpy.data.objects.get("_V3Fill")
        rim_l = bpy.data.objects.get("_V3Rim")
        if key_l:
            key_l.location = Vector((2.6, -5.8, 3.6))
            key_l.data.energy = 820.0
            key_l.data.size = 4.2
        if fill_l:
            fill_l.location = Vector((-3.5, -5.0, 2.2))
            fill_l.data.energy = 420.0
            fill_l.data.size = 4.0
        if rim_l:
            rim_l.location = Vector((0.0, 5.2, 3.4))
            rim_l.data.energy = 680.0
            rim_l.data.size = 5.0

        # ROW 0: All 9 full-body side by side (LOD0) — pulled back so WalkerM_A & Bruiser hands never crop!
        for it in loaded:
            _set_vis(it, "LOD0")
            _set_jaw(it, it["jaw_val"] * 0.5)
        r0 = _render_tile("row0_lineup", (0.0, -10.8, 1.38), (0.0, 0.0, 0.96), 42.0, sheet_w, row0_h)
        _stamp_label(r0, "ZOMBIES V3 SMART-ROSTER (1.62M - 1.96M)  WALKER M/F/M  RUNNER M/F  HOWLER  RIOT  CRAWLER  BRUISER", x0=20, y_top=14, scale=2)
        sheet[row1_h + row2_h : sheet_h, :, :] = r0

        # ROW 1: 9 Face close-ups (JawOpen engaged!)
        cw = sheet_w // 9
        if key_l:
            key_l.data.energy = 240.0
            key_l.data.size = 1.6
        if fill_l:
            fill_l.data.energy = 110.0
            fill_l.data.size = 1.8
        for idx, it in enumerate(loaded):
            for other in loaded:
                for m in other["all_meshes"]:
                    m.hide_render = (other is not it)
            _set_vis(it, "LOD0")
            _set_jaw(it, it["jaw_val"])
            hz = it["height"] * 0.905
            if it["rig"] and "mixamorig:LeftEye" in it["rig"].data.bones:
                hz = it["rig"].location.z + it["rig"].data.bones["mixamorig:LeftEye"].head_local.z
            if key_l:
                key_l.location = Vector((it["x"] + 0.7, -1.6, hz + 0.35))
                key_l.rotation_euler = (Vector((it["x"], 0.0, hz)) - key_l.location).to_track_quat("-Z", "Y").to_euler()
            if fill_l:
                fill_l.location = Vector((it["x"] - 0.8, -1.4, hz - 0.10))
                fill_l.rotation_euler = (Vector((it["x"], 0.0, hz)) - fill_l.location).to_track_quat("-Z", "Y").to_euler()
            tile = _render_tile(
                f"face_{it['short']}",
                (it["x"] + 0.10, -0.78, hz + 0.02),
                (it["x"], -0.02, hz - 0.01),
                58.0,
                cw,
                row1_h,
            )
            _stamp_label(tile, f"{it['short']} {it['height']:.2f}M", x0=8, y_top=8, scale=2)
            sheet[row2_h : row2_h + row1_h, idx * cw : (idx + 1) * cw, :] = tile

        # ROW 2: Riot LOD0/1/2 + WalkerM_A LOD0/1/2 + Crawler Knees/Foot + Bruiser Torso/Arm
        r2_specs = []
        riot_it = next((i for i in loaded if i["short"] == "Riot"), None)
        wma_it = next((i for i in loaded if i["short"] == "WalkerM_A"), None)
        crw_it = next((i for i in loaded if i["short"] == "Crawler"), None)
        bru_it = next((i for i in loaded if i["short"] == "Bruiser"), None)
        if riot_it:
            r2_specs.extend([(riot_it, "LOD0", "RIOT LOD0", 0.96, 3.2), (riot_it, "LOD1", "RIOT LOD1", 0.96, 3.2), (riot_it, "LOD2", "RIOT LOD2", 0.96, 3.2)])
        if wma_it:
            r2_specs.extend([(wma_it, "LOD0", "WALKERMA LOD0", 0.94, 3.2), (wma_it, "LOD1", "WALKERMA LOD1", 0.94, 3.2), (wma_it, "LOD2", "WALKERMA LOD2", 0.94, 3.2)])
        if crw_it:
            r2_specs.append((crw_it, "LOD0", "CRAWLER KNEES/FOOT", 0.34, 1.55))
        if bru_it:
            r2_specs.append((bru_it, "LOD0", "BRUISER SLEEVE/BELT", 1.25, 1.95))

        if r2_specs:
            rw = sheet_w // len(r2_specs)
            for idx, (it, mode, lbl, tz, dist) in enumerate(r2_specs):
                for other in loaded:
                    for m in other["all_meshes"]:
                        m.hide_render = (other is not it)
                _set_vis(it, mode)
                _set_jaw(it, 0.0)
                if key_l:
                    key_l.location = Vector((it["x"] + 1.4, -2.5, tz + 0.9))
                    key_l.data.energy = 320.0
                    key_l.rotation_euler = (Vector((it["x"], 0.0, tz)) - key_l.location).to_track_quat("-Z", "Y").to_euler()
                if fill_l:
                    fill_l.location = Vector((it["x"] - 1.5, -2.2, tz + 0.3))
                    fill_l.data.energy = 150.0
                    fill_l.rotation_euler = (Vector((it["x"], 0.0, tz)) - fill_l.location).to_track_quat("-Z", "Y").to_euler()
                t_tris = _count_tris(it["lod0"] if mode == "LOD0" else ([it["lod1"]] if mode == "LOD1" else [it["lod2"]]))
                tile = _render_tile(
                    f"r2_{idx}_{it['short']}_{mode}",
                    (it["x"] + 0.55, -dist, tz + 0.14),
                    (it["x"], 0.0, tz),
                    48.0,
                    rw,
                    row2_h,
                )
                _stamp_label(tile, f"{lbl} {t_tris / 1000.0:.1f}K", x0=8, y_top=10, scale=2)
                sheet[0:row2_h, idx * rw : (idx + 1) * rw, :] = tile

        _save_sheet_rgba(sheet, abs_out_png)
        print(f"[CHAR V3 LOOKDEV] Zombies v3 lineup saved -> {abs_out_png} ({sheet_w}x{sheet_h})")
        return abs_out_png
    finally:
        for tp in tmp_files:
            try:
                if os.path.isfile(tp):
                    os.remove(tp)
            except OSError:
                pass
        try:
            os.rmdir(tmp_dir)
        except OSError:
            pass
        _cleanup_studio(scene, temp_objs, world, fmat, prev_state)


def render_zombies_v3_lineup(fbx_dir, out_png, samples=28):
    """Public alias invoking read-only render_zombies_v3_lookdev_lineup."""
    return render_zombies_v3_lookdev_lineup(fbx_dir, out_png, samples=samples)


def render_raiders_v3_lookdev_lineup(fbx_dir, out_png, tex_dir=None, samples=28):
    """
    Read-only studio LookDev showcase importing all 4 exported Raiders v3 FBXs:
      - Row 0: All 4 Raiders Front (Scout 1.72m, Breacher 1.81m, Marksman 1.83m, Leader 1.88m)
      - Row 1: All 4 Raiders 3/4 view
      - Row 2: All 4 Raiders Back view
      - Row 3: All 4 Face/Gear close-ups (Cap+HalfMask, FM12 GasMask, Cap+Goggles+Beard+Scarf, FASTHelmet+Balaclava+Radio)
      - Row 4: LOD0/LOD1/LOD2 strip for Breacher & Leader (plus tri labels)
    Strictly read-only (ZERO export calls!).
    """
    abs_fbx_dir = os.path.abspath(fbx_dir)
    abs_out_png = os.path.abspath(out_png)
    os.makedirs(os.path.dirname(abs_out_png), exist_ok=True)
    if tex_dir is None:
        tex_dir = os.path.abspath(os.path.join(abs_fbx_dir, "..", "..", "Textures", "Characters"))

    roster = [
        ("Scout",    "Char_Raider_Scout.fbx",    1.72, "CAP+HALFMASK"),
        ("Breacher", "Char_Raider_Breacher.fbx", 1.81, "FM12 GASMASK"),
        ("Marksman", "Char_Raider_Marksman.fbx", 1.83, "CAP+GOGGLES+BEARD+SCARF"),
        ("Leader",   "Char_Raider_Leader.fbx",   1.88, "FAST+BALACLAVA+RADIO"),
    ]

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    temp_objs, world, fmat, cam_obj, cam_data, prev_state = _setup_studio_lighting(scene)
    scene.cycles.samples = int(samples)

    floor = bpy.data.objects.get("_V3StudioFloor")
    if floor is not None:
        floor.scale = (3.4, 2.2, 1.0)

    loaded = []
    spacing = 1.38
    x_start = -0.5 * (len(roster) - 1) * spacing

    for idx, (short, fbx_file, h_m, gear_lbl) in enumerate(roster):
        fp = os.path.join(abs_fbx_dir, fbx_file)
        if not os.path.isfile(fp):
            print(f"[LOOKDEV WARN] Missing {fp}")
            continue
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=fp)
        added = [o for o in bpy.data.objects if o not in before]
        root_x = x_start + idx * spacing

        rig = next((o for o in added if o.type == "ARMATURE"), None)
        meshes = [o for o in added if o.type == "MESH"]
        lod0 = [m for m in meshes if "_LOD1" not in m.name and "_LOD2" not in m.name]
        lod1 = next((m for m in meshes if "_LOD1" in m.name), None)
        lod2 = next((m for m in meshes if "_LOD2" in m.name), None)

        for o in added:
            if o.parent is None:
                o.location.x += root_x
        if rig is None:
            for m in meshes:
                m.location.x += root_x

        loaded.append({
            "short": short,
            "height": h_m,
            "gear_lbl": gear_lbl,
            "x": root_x,
            "rig": rig,
            "lod0": lod0,
            "lod1": lod1,
            "lod2": lod2,
            "all_meshes": meshes,
        })

    _wire_imported_v3_materials_for_lookdev(tex_dir)
    bpy.context.view_layer.update()

    def _set_vis(item, mode):
        for m in item["lod0"]:
            m.hide_render = mode not in ("LOD0",)
        if item["lod1"] is not None:
            item["lod1"].hide_render = (mode != "LOD1")
        if item["lod2"] is not None:
            item["lod2"].hide_render = (mode != "LOD2")

    def _solo(target_item):
        for other in loaded:
            for m in other["all_meshes"]:
                m.hide_render = (other is not target_item)

    def _show_all_lod0():
        for it in loaded:
            _set_vis(it, "LOD0")

    def _set_expr(item, angry=0.0):
        for m in item["lod0"]:
            if m.data.shape_keys and "BrowAngry" in m.data.shape_keys.key_blocks:
                m.data.shape_keys.key_blocks["BrowAngry"].value = float(angry)

    tmp_dir = os.path.join(os.path.dirname(abs_out_png), "_tmp_raiders_lineup")
    os.makedirs(tmp_dir, exist_ok=True)
    tmp_files = []

    def _render_tile(tag, loc, target, lens, rx, ry):
        scene.render.resolution_x = rx
        scene.render.resolution_y = ry
        cam_data.lens = lens
        cam_obj.location = Vector(loc)
        cam_obj.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        p = os.path.join(tmp_dir, f"{tag}.png")
        scene.render.filepath = p
        bpy.ops.render.render(write_still=True)
        tmp_files.append(p)
        return _load_and_fit(p, rx, ry)

    sheet_w = 2400
    row0_h = 780
    row1_h = 560
    row2_h = 560
    row3_h = 460
    row4_h = 480
    sheet_h = row0_h + row1_h + row2_h + row3_h + row4_h
    sheet = np.empty((sheet_h, sheet_w, 4), dtype=np.float32)
    sheet[:, :, 0] = 0.06
    sheet[:, :, 1] = 0.07
    sheet[:, :, 2] = 0.08
    sheet[:, :, 3] = 1.0

    y_r4 = 0
    y_r3 = y_r4 + row4_h
    y_r2 = y_r3 + row3_h
    y_r1 = y_r2 + row2_h
    y_r0 = y_r1 + row1_h

    key_l = bpy.data.objects.get("_V3Key")
    fill_l = bpy.data.objects.get("_V3Fill")
    rim_l = bpy.data.objects.get("_V3Rim")

    def _aim_lights(cx, cz, dist_scale=1.0, energy_scale=1.0):
        if key_l:
            key_l.location = Vector((cx + 1.65 * dist_scale, -2.35 * dist_scale, cz + 1.15 * dist_scale))
            key_l.data.energy = 240.0 * energy_scale
            key_l.data.size = 1.6 * dist_scale
            key_l.rotation_euler = (Vector((cx, 0.0, cz)) - key_l.location).to_track_quat("-Z", "Y").to_euler()
        if fill_l:
            fill_l.location = Vector((cx - 1.95 * dist_scale, -1.85 * dist_scale, cz + 0.35 * dist_scale))
            fill_l.data.energy = 115.0 * energy_scale
            fill_l.data.size = 1.9 * dist_scale
            fill_l.rotation_euler = (Vector((cx, 0.0, cz)) - fill_l.location).to_track_quat("-Z", "Y").to_euler()
        if rim_l:
            rim_l.location = Vector((cx - 0.9 * dist_scale, 2.25 * dist_scale, cz + 1.25 * dist_scale))
            rim_l.data.energy = 195.0 * energy_scale
            rim_l.data.size = 1.5 * dist_scale
            rim_l.rotation_euler = (Vector((cx, 0.0, cz)) - rim_l.location).to_track_quat("-Z", "Y").to_euler()

    try:
        # ROW 0: All 4 Raiders Front side-by-side (native height 1.72m - 1.88m)
        _show_all_lod0()
        for it in loaded:
            _set_expr(it, 0.25)
        if key_l:
            key_l.location = Vector((2.2, -4.6, 3.0))
            key_l.data.energy = 580.0
            key_l.data.size = 3.2
            key_l.rotation_euler = (Vector((0.0, 0.0, 0.98)) - key_l.location).to_track_quat("-Z", "Y").to_euler()
        if fill_l:
            fill_l.location = Vector((-2.8, -4.2, 2.0))
            fill_l.data.energy = 320.0
            fill_l.data.size = 3.2
            fill_l.rotation_euler = (Vector((0.0, 0.0, 0.98)) - fill_l.location).to_track_quat("-Z", "Y").to_euler()
        if rim_l:
            rim_l.location = Vector((0.0, 4.4, 2.9))
            rim_l.data.energy = 520.0
            rim_l.data.size = 3.8
            rim_l.rotation_euler = (Vector((0.0, 0.0, 1.05)) - rim_l.location).to_track_quat("-Z", "Y").to_euler()

        r0 = _render_tile("row0_front", (0.0, -8.65, 1.12), (0.0, 0.0, 0.96), 45.0, sheet_w, row0_h)
        _stamp_label(r0, "RAIDERS V3 FRONT (1.72M - 1.88M)  SCOUT  |  BREACHER  |  MARKSMAN  |  LEADER", x0=18, y_top=12, scale=2)
        r0_horiz = 8.65 * (36.0 / 45.0)
        for it in loaded:
            tx = int(sheet_w * (0.5 + it["x"] / r0_horiz)) - 90
            _stamp_label(r0, f"{it['short']} {it['height']:.2f}M", x0=max(8, min(sheet_w - 220, tx)), y_top=row0_h - 34, scale=2)
        sheet[y_r0 : y_r0 + row0_h, :, :] = r0

        cw4 = sheet_w // 4
        # ROW 1: All 4 Raiders 3/4 view (solo per cell for crisp unobstructed silhouette)
        for idx, it in enumerate(loaded):
            _solo(it)
            _set_vis(it, "LOD0")
            _set_expr(it, 0.35)
            mid_z = 0.50 * it["height"]
            _aim_lights(it["x"], mid_z, dist_scale=1.05, energy_scale=1.15)
            tile = _render_tile(
                f"q34_{it['short']}",
                (it["x"] + 1.65, -2.65, mid_z + 0.10),
                (it["x"], 0.0, mid_z),
                44.0,
                cw4,
                row1_h,
            )
            l0_tris = _count_tris(it["lod0"])
            _stamp_label(tile, f"3/4 {it['short']} {l0_tris / 1000.0:.1f}K", x0=10, y_top=10, scale=2)
            sheet[y_r1 : y_r1 + row1_h, idx * cw4 : (idx + 1) * cw4, :] = tile

        # ROW 2: All 4 Raiders Back view
        for idx, it in enumerate(loaded):
            _solo(it)
            _set_vis(it, "LOD0")
            mid_z = 0.50 * it["height"]
            if key_l:
                key_l.location = Vector((it["x"] + 1.6, 2.7, mid_z + 1.15))
                key_l.data.energy = 260.0
                key_l.data.size = 1.6
                key_l.rotation_euler = (Vector((it["x"], 0.0, mid_z)) - key_l.location).to_track_quat("-Z", "Y").to_euler()
            if fill_l:
                fill_l.location = Vector((it["x"] - 1.9, 2.2, mid_z + 0.35))
                fill_l.data.energy = 140.0
                fill_l.data.size = 1.8
                fill_l.rotation_euler = (Vector((it["x"], 0.0, mid_z)) - fill_l.location).to_track_quat("-Z", "Y").to_euler()
            if rim_l:
                rim_l.location = Vector((it["x"], -2.4, mid_z + 1.0))
                rim_l.data.energy = 180.0
                rim_l.rotation_euler = (Vector((it["x"], 0.0, mid_z)) - rim_l.location).to_track_quat("-Z", "Y").to_euler()
            tile = _render_tile(
                f"back_{it['short']}",
                (it["x"] + 0.45, 3.15, mid_z + 0.14),
                (it["x"], 0.04, mid_z + 0.02),
                44.0,
                cw4,
                row2_h,
            )
            _stamp_label(tile, f"BACK {it['short']}", x0=10, y_top=10, scale=2)
            sheet[y_r2 : y_r2 + row2_h, idx * cw4 : (idx + 1) * cw4, :] = tile

        # ROW 3: All 4 Face/Gear close-ups
        for idx, it in enumerate(loaded):
            _solo(it)
            _set_vis(it, "LOD0")
            _set_expr(it, 0.55)
            hz = it["height"] * 0.895
            if it["rig"] and "mixamorig:LeftEye" in it["rig"].data.bones:
                hz = it["rig"].location.z + it["rig"].data.bones["mixamorig:LeftEye"].head_local.z
            _aim_lights(it["x"], hz - 0.05, dist_scale=0.68, energy_scale=0.92)
            tile = _render_tile(
                f"close_{it['short']}",
                (it["x"] + 0.34, -1.08, hz + 0.04),
                (it["x"], -0.02, hz - 0.07),
                56.0,
                cw4,
                row3_h,
            )
            _stamp_label(tile, f"{it['short']}: {it['gear_lbl']}", x0=8, y_top=10, scale=2)
            sheet[y_r3 : y_r3 + row3_h, idx * cw4 : (idx + 1) * cw4, :] = tile

        # ROW 4: LOD0 / LOD1 / LOD2 strip for Breacher & Leader
        r4_specs = []
        bre_it = next((i for i in loaded if i["short"] == "Breacher"), None)
        ldr_it = next((i for i in loaded if i["short"] == "Leader"), None)
        if bre_it:
            r4_specs.extend([
                (bre_it, "LOD0", "BREACHER LOD0"),
                (bre_it, "LOD1", "BREACHER LOD1"),
                (bre_it, "LOD2", "BREACHER LOD2"),
            ])
        if ldr_it:
            r4_specs.extend([
                (ldr_it, "LOD0", "LEADER LOD0"),
                (ldr_it, "LOD1", "LEADER LOD1"),
                (ldr_it, "LOD2", "LEADER LOD2"),
            ])
        if r4_specs:
            rw = sheet_w // len(r4_specs)
            for idx, (it, mode, lbl) in enumerate(r4_specs):
                _solo(it)
                _set_vis(it, mode)
                _set_expr(it, 0.0)
                mid_z = 0.50 * it["height"]
                _aim_lights(it["x"], mid_z, dist_scale=1.05, energy_scale=1.18)
                t_tris = _count_tris(it["lod0"] if mode == "LOD0" else ([it["lod1"]] if mode == "LOD1" else [it["lod2"]]))
                tile = _render_tile(
                    f"r4_{idx}_{it['short']}_{mode}",
                    (it["x"] + 0.85, -3.05, mid_z + 0.12),
                    (it["x"], 0.0, mid_z),
                    56.0,
                    rw,
                    row4_h,
                )
                _stamp_label(tile, f"{lbl} {t_tris / 1000.0:.1f}K", x0=8, y_top=10, scale=2)
                sheet[y_r4 : y_r4 + row4_h, idx * rw : (idx + 1) * rw, :] = tile

        # Crisp slate divider lines between rows
        for ry_div in (y_r1, y_r2, y_r3, y_r4):
            if 0 < ry_div < sheet_h:
                sheet[max(0, ry_div - 2) : min(sheet_h, ry_div + 2), :, :3] = (0.20, 0.23, 0.27)
        for c in range(1, 4):
            xs = c * cw4
            sheet[y_r3 : y_r0, max(0, xs - 2) : min(sheet_w, xs + 2), :3] = (0.20, 0.23, 0.27)

        _save_sheet_rgba(sheet, abs_out_png)
        print(f"[CHAR V3 LOOKDEV] Raiders v3 lineup saved -> {abs_out_png} ({sheet_w}x{sheet_h})")
        return abs_out_png
    finally:
        for tp in tmp_files:
            try:
                if os.path.isfile(tp):
                    os.remove(tp)
            except OSError:
                pass
        try:
            os.rmdir(tmp_dir)
        except OSError:
            pass
        _cleanup_studio(scene, temp_objs, world, fmat, prev_state)


def render_all_14_characters_v3_lookdev_lineup(fbx_dir, out_png, tex_dir=None, samples=24):
    """
    Read-only panoramic studio LookDev lineup importing ALL 14 ZSE v3 characters side-by-side
    at true native height (Viktor, 3 Walkers, 2 Runners, 4 Specials, 4 Raiders).
    Strictly read-only (ZERO export calls!).
    """
    abs_fbx_dir = os.path.abspath(fbx_dir)
    abs_out_png = os.path.abspath(out_png)
    os.makedirs(os.path.dirname(abs_out_png), exist_ok=True)
    if tex_dir is None:
        tex_dir = os.path.abspath(os.path.join(abs_fbx_dir, "..", "..", "Textures", "Characters"))

    roster = [
        ("VIKTOR",    "Char_Survivor_Hub.fbx",          1.80),
        ("WALKERMA",  "Char_Zombie_Walker_MaleA.fbx",   1.80),
        ("WALKERFA",  "Char_Zombie_Walker_FemaleA.fbx", 1.68),
        ("WALKERMB",  "Char_Zombie_Walker_MaleB.fbx",   1.77),
        ("RUNNERM",   "Char_Zombie_Runner_Male.fbx",    1.75),
        ("RUNNERF",   "Char_Zombie_Runner_Female.fbx",  1.66),
        ("HOWLER",    "Char_Zombie_Howler.fbx",         1.72),
        ("RIOT",      "Char_Zombie_Riot.fbx",           1.84),
        ("CRAWLER",   "Char_Zombie_Crawler.fbx",        1.62),
        ("BRUISER",   "Char_Zombie_Bruiser.fbx",        1.96),
        ("R-SCOUT",   "Char_Raider_Scout.fbx",          1.72),
        ("R-BREACH",  "Char_Raider_Breacher.fbx",       1.81),
        ("R-MARKS",   "Char_Raider_Marksman.fbx",       1.83),
        ("R-LEADER",  "Char_Raider_Leader.fbx",         1.88),
    ]

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    temp_objs, world, fmat, cam_obj, cam_data, prev_state = _setup_studio_lighting(scene)
    scene.cycles.samples = int(samples)

    floor = bpy.data.objects.get("_V3StudioFloor")
    if floor is not None:
        floor.scale = (6.8, 2.6, 1.0)

    loaded = []
    spacing = 0.68
    x_start = -0.5 * (len(roster) - 1) * spacing

    for idx, (short, fbx_file, h_m) in enumerate(roster):
        fp = os.path.join(abs_fbx_dir, fbx_file)
        if not os.path.isfile(fp):
            print(f"[LOOKDEV WARN] Missing {fp}")
            continue
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=fp)
        added = [o for o in bpy.data.objects if o not in before]
        root_x = x_start + idx * spacing

        rig = next((o for o in added if o.type == "ARMATURE"), None)
        meshes = [o for o in added if o.type == "MESH"]
        lod0 = [m for m in meshes if "_LOD1" not in m.name and "_LOD2" not in m.name]
        lod1 = [m for m in meshes if "_LOD1" in m.name]
        lod2 = [m for m in meshes if "_LOD2" in m.name]

        for o in added:
            if o.parent is None:
                o.location.x += root_x
        if rig is None:
            for m in meshes:
                m.location.x += root_x

        for m in lod0:
            m.hide_render = False
        for m in lod1 + lod2:
            m.hide_render = True

        loaded.append({"short": short, "height": h_m, "idx": idx, "x": root_x})

    _wire_imported_v3_materials_for_lookdev(tex_dir)
    bpy.context.view_layer.update()

    key_l = bpy.data.objects.get("_V3Key")
    fill_l = bpy.data.objects.get("_V3Fill")
    rim_l = bpy.data.objects.get("_V3Rim")
    if key_l:
        key_l.location = Vector((3.8, -8.5, 4.4))
        key_l.data.energy = 1550.0
        key_l.data.size = 6.5
        key_l.rotation_euler = (Vector((0.0, 0.0, 0.98)) - key_l.location).to_track_quat("-Z", "Y").to_euler()
    if fill_l:
        fill_l.location = Vector((-4.5, -7.8, 2.8))
        fill_l.data.energy = 820.0
        fill_l.data.size = 6.5
        fill_l.rotation_euler = (Vector((0.0, 0.0, 0.98)) - fill_l.location).to_track_quat("-Z", "Y").to_euler()
    if rim_l:
        rim_l.location = Vector((0.0, 7.6, 4.2))
        rim_l.data.energy = 1150.0
        rim_l.data.size = 8.0
        rim_l.rotation_euler = (Vector((0.0, 0.0, 1.05)) - rim_l.location).to_track_quat("-Z", "Y").to_euler()

    sheet_w = 3360
    sheet_h = 920
    tmp_p = os.path.join(os.path.dirname(abs_out_png), "_tmp_all14_lineup.png")
    try:
        scene.render.resolution_x = sheet_w
        scene.render.resolution_y = sheet_h
        cam_data.lens = 40.0
        cam_dist = 11.4
        cam_obj.location = Vector((0.0, -cam_dist, 1.24))
        cam_obj.rotation_euler = (Vector((0.0, 0.0, 0.94)) - cam_obj.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = tmp_p
        bpy.ops.render.render(write_still=True)

        img_arr = _load_and_fit(tmp_p, sheet_w, sheet_h)
        _stamp_label(
            img_arr,
            "ZSE ALL 14 CHARACTERS V3 (NATIVE HEIGHT 1.62M-1.96M)  |  VIKTOR  |  3 WALKERS  |  2 RUNNERS  |  4 SPECIALS  |  4 RAIDERS",
            x0=20,
            y_top=14,
            scale=3,
        )
        horiz_span = cam_dist * (36.0 / 40.0)
        for idx, (short, _, h_m) in enumerate(roster):
            cx = x_start + idx * spacing
            lx = int(sheet_w * (0.5 + cx / horiz_span)) - 52
            lx = max(6, min(sheet_w - 130, lx))
            _stamp_label(img_arr, f"{short}", x0=lx, y_top=sheet_h - 62, scale=2)
            _stamp_label(img_arr, f"{h_m:.2f}M", x0=lx, y_top=sheet_h - 32, scale=2)

        _save_sheet_rgba(img_arr, abs_out_png)
        print(f"[CHAR V3 LOOKDEV] All-14 v3 lineup saved -> {abs_out_png} ({sheet_w}x{sheet_h})")
        return abs_out_png
    finally:
        try:
            if os.path.isfile(tmp_p):
                os.remove(tmp_p)
        except OSError:
            pass
        _cleanup_studio(scene, temp_objs, world, fmat, prev_state)
