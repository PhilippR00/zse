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
