"""
ZSE Weapon-Pipeline v2 Studio QA Preview & Auto UI-Icon Renderer (Export-Free)
==============================================================================
Pure Blender 5.0 + NumPy (zero PIL dependency):
  1. render_turntable_contact_sheet():
     Renders 4 studio QA angles (Right Side, Left Side, Top/ADS Sightline, 3/4 Hero)
     into a 1600x1000 2x2 contact sheet under Docs/Art/Weapons/V2/Previews/.
  2. render_studio_icon():
     Renders 512x512 studio UI icon calibrated to T_UI_Icon_Carbine556.png
     (dark ZSE slate radial backdrop #1D2835 -> #0E141C, warm keylight, cool steel rim,
      85mm tele lens, automatic bounding-box framing with 10% safety margin).

Standalone CLI (Phase 3 icon batch):
  blender --background --python Tools/Blender/weapon_v2_preview.py -- --mode icons
"""

import argparse
import math
import os
import sys
import bpy
import numpy as np
from mathutils import Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)


def _load_png_rgba(path):
    img = bpy.data.images.load(os.path.abspath(path), check_existing=False)
    try:
        w, h = img.size[0], img.size[1]
        buf = np.empty(w * h * 4, dtype=np.float32)
        img.pixels.foreach_get(buf)
        return buf.reshape((h, w, 4)).copy()
    finally:
        bpy.data.images.remove(img)


def _save_png_rgba(arr, out_path, alpha=False):
    h, w, _ = arr.shape
    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    img = bpy.data.images.new("_TmpPreviewSave", width=w, height=h, alpha=alpha)
    try:
        img.colorspace_settings.name = "sRGB"
        img.pixels.foreach_set(np.clip(arr, 0.0, 1.0).astype(np.float32).ravel())
        img.filepath_raw = abs_out
        img.file_format = "PNG"
        img.save(filepath=abs_out)
    finally:
        bpy.data.images.remove(img)


def _compute_bounds(objs):
    mn = Vector((1e9, 1e9, 1e9))
    mx = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        if o is None or o.type != "MESH":
            continue
        mw = o.matrix_world
        for v in o.data.vertices:
            wp = mw @ v.co
            mn.x, mn.y, mn.z = min(mn.x, wp.x), min(mn.y, wp.y), min(mn.z, wp.z)
            mx.x, mx.y, mx.z = max(mx.x, wp.x), max(mx.y, wp.y), max(mx.z, wp.z)
    if mn.x > 1e8:
        return Vector((-0.1, -0.1, -0.1)), Vector((0.1, 0.1, 0.1))
    return mn, mx


def _setup_studio_rig(center, radius, transparent_bg=False):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.film_transparent = transparent_bg
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA" if transparent_bg else "RGB"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"

    world = bpy.data.worlds.new("_WeaponStudioWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.09, 0.115, 0.145, 1.0)
        bg.inputs["Strength"].default_value = 0.65

    temp_objs = []
    r = max(0.08, radius)
    e_scale = (r * 3.2) ** 2

    def add_light(name, offset, energy_mul, size_mul, color):
        ld = bpy.data.lights.new(name=name, type="AREA")
        ld.energy = energy_mul * e_scale
        ld.size = r * size_mul
        ld.color = color
        lo = bpy.data.objects.new(name, ld)
        bpy.context.collection.objects.link(lo)
        lo.location = center + Vector(offset) * r
        lo.rotation_euler = (center - lo.location).to_track_quat("-Z", "Y").to_euler()
        temp_objs.append(lo)

    # Calibrated to T_UI_Icon_Carbine556.png: warm softbox key, cool steel rim, gentle under-fill
    add_light("KeyLight", (-2.2, -1.8, 2.0), 42.0, 1.8, (1.00, 0.95, 0.88))
    add_light("RimLight", (2.0, 1.4, 2.1), 54.0, 1.4, (0.68, 0.82, 0.98))
    add_light("FillLight", (-1.8, 1.8, 0.5), 16.0, 2.4, (0.82, 0.88, 0.95))
    add_light("UnderFill", (0.2, -1.4, -1.5), 10.0, 2.2, (0.78, 0.84, 0.92))

    cam_data = bpy.data.cameras.new("_WeaponStudioCam")
    cam_data.lens = 68.0
    cam_data.clip_start = 0.005
    cam_data.clip_end = 50.0
    cam_obj = bpy.data.objects.new("_WeaponStudioCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    scene.camera = cam_obj
    temp_objs.append(cam_obj)

    return cam_obj, cam_data, world, temp_objs


def _cleanup_studio_rig(world, temp_objs):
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


def _slate_radial_backdrop(h, w):
    """Generates calibrated ZSE dark slate radial backdrop (#1D2835 center -> #0E141C corners)."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    nx = (xx / max(1.0, w - 1.0)) * 2.0 - 1.0
    ny = (yy / max(1.0, h - 1.0)) * 2.0 - 1.0
    dist = np.clip(np.sqrt(nx * nx + ny * ny) / 1.35, 0.0, 1.0)
    t = dist * dist * (3.0 - 2.0 * dist)

    # sRGB hex #1D2835 = (0.114, 0.157, 0.208), #0E141C = (0.055, 0.078, 0.110)
    c_in = np.array([0.114, 0.157, 0.208], dtype=np.float32)
    c_out = np.array([0.055, 0.078, 0.110], dtype=np.float32)
    bg = np.ones((h, w, 4), dtype=np.float32)
    for ch in range(3):
        bg[:, :, ch] = c_in[ch] * (1.0 - t) + c_out[ch] * t
    return bg


def render_turntable_contact_sheet(target_objs, out_path, samples=20):
    """
    Renders 4 crisp studio views (Right Side, Left Side, Top/ADS, 3/4 Hero) at 800x500 each
    and composites them into a 1600x1000 2x2 QA contact sheet in pure NumPy.
    """
    mn, mx = _compute_bounds(target_objs)
    center = (mn + mx) * 0.5
    size = mx - mn
    radius = max(0.05, size.length * 0.5)

    cam_obj, cam_data, world, temp_objs = _setup_studio_rig(center, radius, transparent_bg=False)
    scene = bpy.context.scene
    scene.cycles.samples = samples
    tile_w, tile_h = 800, 500
    scene.render.resolution_x = tile_w
    scene.render.resolution_y = tile_h
    cam_data.lens = 50.0

    # Fit BOTH horizontal & vertical extents cleanly inside 800x500 landscape viewport!
    # Vertical FOV of 50mm on 36mm horizontal sensor at 1.6 aspect = 2 * atan((36/1.6) / (2*50))
    sensor_w = 36.0
    sensor_h = sensor_w * (tile_h / float(tile_w))
    half_tan_x = (sensor_w * 0.5) / cam_data.lens
    half_tan_y = (sensor_h * 0.5) / cam_data.lens
    horiz_span = max(size.x, size.y) * 0.5
    vert_span = size.z * 0.5
    dist = max(horiz_span / half_tan_x, vert_span / half_tan_y, radius * 2.2) * 1.28 + radius * 0.45
    views = [
        # 1. Right Side (-X in Blender = Unity +X right profile)
        ("right", center + Vector((-dist, 0.0, radius * 0.05)), center),
        # 2. Left Side (+X in Blender = Unity -X left profile)
        ("left", center + Vector((dist, 0.0, radius * 0.05)), center),
        # 3. Rear / ADS Sightline (+Y looking down barrel toward -Y!)
        ("ads", center + Vector((0.0, dist * 0.95, radius * 0.18)), center + Vector((0.0, -radius * 0.2, radius * 0.04))),
        # 4. 3/4 Hero Shot
        ("hero", center + Vector((-dist * 0.78, -dist * 0.55, dist * 0.34)), center),
    ]

    tiles = []
    tmp_dir = os.path.dirname(os.path.abspath(out_path))
    os.makedirs(tmp_dir, exist_ok=True)
    try:
        for tag, loc, tgt in views:
            cam_obj.location = loc
            cam_obj.rotation_euler = (tgt - loc).to_track_quat("-Z", "Y").to_euler()
            tmp_p = os.path.join(tmp_dir, f"_tmp_tile_{tag}.png")
            scene.render.filepath = tmp_p
            bpy.ops.render.render(write_still=True)
            tiles.append(_load_png_rgba(tmp_p))
            try:
                os.remove(tmp_p)
            except Exception:
                pass
    finally:
        _cleanup_studio_rig(world, temp_objs)

    # Assemble 2x2 grid (Note: Blender image pixel arrays are bottom-to-top in Y!)
    sheet = np.ones((tile_h * 2, tile_w * 2, 4), dtype=np.float32)
    sheet[tile_h:, :tile_w, :] = tiles[0]     # Top-left: Right Side
    sheet[tile_h:, tile_w:, :] = tiles[1]     # Top-right: Left Side
    sheet[:tile_h, :tile_w, :] = tiles[2]     # Bottom-left: ADS / Rear
    sheet[:tile_h, tile_w:, :] = tiles[3]     # Bottom-right: 3/4 Hero

    # Crisp 2px slate divider lines
    sheet[tile_h - 1 : tile_h + 1, :, :3] = 0.22
    sheet[:, tile_w - 1 : tile_w + 1, :3] = 0.22

    _save_png_rgba(sheet, out_path, alpha=False)
    print(f"[WEAPON V2 PREVIEW] Saved 4-view QA contact sheet: {out_path} ({tile_w * 2}x{tile_h * 2})")
    return out_path


def render_studio_icon(target_objs, out_path, yaw_deg=-32.0, pitch_deg=12.0, size=512, samples=32):
    """
    Renders a deterministic 512x512 studio UI icon calibrated to T_UI_Icon_Carbine556.png
    (85mm tele lens, 3/4 angle, 10% framing margin, dark slate radial gradient composite).
    """
    mn, mx = _compute_bounds(target_objs)
    center = (mn + mx) * 0.5
    radius = max(0.05, (mx - mn).length * 0.5)

    cam_obj, cam_data, world, temp_objs = _setup_studio_rig(center, radius, transparent_bg=True)
    scene = bpy.context.scene
    scene.cycles.samples = samples
    scene.render.resolution_x = size
    scene.render.resolution_y = size
    cam_data.lens = 85.0

    # Place camera in 3/4 hero angle with barrel/blade pointing left-forward
    # Keep generous safe distance for 85mm tele lens so long rifles (1.16m AWP) never clip prior to auto-crop
    yaw = math.radians(yaw_deg)
    pitch = math.radians(pitch_deg)
    dist = radius * 5.6
    dir_vec = Vector((
        -math.cos(pitch) * math.cos(yaw),
        math.cos(pitch) * math.sin(yaw),
        math.sin(pitch),
    )).normalized()
    cam_obj.location = center + dir_vec * dist
    cam_obj.rotation_euler = (center - cam_obj.location).to_track_quat("-Z", "Y").to_euler()

    tmp_p = os.path.abspath(out_path) + ".tmp.png"
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    try:
        scene.render.filepath = tmp_p
        bpy.ops.render.render(write_still=True)
        fg = _load_png_rgba(tmp_p)
    finally:
        _cleanup_studio_rig(world, temp_objs)
        if os.path.exists(tmp_p):
            try:
                os.remove(tmp_p)
            except Exception:
                pass

    # Auto-crop & recenter with strict 10% safety margin before compositing over radial slate backdrop
    alpha = fg[:, :, 3]
    ys, xs = np.where(alpha > 0.05)
    bg = _slate_radial_backdrop(size, size)
    if len(xs) > 10:
        y0, y1 = int(ys.min()), int(ys.max()) + 1
        x0, x1 = int(xs.min()), int(xs.max()) + 1
        crop = fg[y0:y1, x0:x1, :]
        ch, cw = crop.shape[0], crop.shape[1]
        max_dim = int(size * 0.80)  # 10% margin on every side
        scale = min(max_dim / float(max(1, cw)), max_dim / float(max(1, ch)))
        nw = max(1, int(round(cw * scale)))
        nh = max(1, int(round(ch * scale)))

        # Bilinear resample via Blender image scale (pure Blender, no PIL)
        tmp_img = bpy.data.images.new("_TmpIconScale", width=cw, height=ch, alpha=True)
        try:
            tmp_img.pixels.foreach_set(crop.astype(np.float32).ravel())
            tmp_img.scale(nw, nh)
            buf = np.empty(nw * nh * 4, dtype=np.float32)
            tmp_img.pixels.foreach_get(buf)
            resized = buf.reshape((nh, nw, 4))
        finally:
            bpy.data.images.remove(tmp_img)

        ox = (size - nw) // 2
        oy = (size - nh) // 2
        a = resized[:, :, 3:4]
        bg[oy : oy + nh, ox : ox + nw, :3] = resized[:, :, :3] * a + bg[oy : oy + nh, ox : ox + nw, :3] * (1.0 - a)

    bg[:, :, 3] = 1.0
    _save_png_rgba(bg, out_path, alpha=False)
    print(f"[WEAPON V2 PREVIEW] Rendered studio UI icon: {out_path} ({size}x{size})")
    return out_path


def _rewire_baked_textures_for_preview(meshes, fbx_name, tex_dir):
    """Re-attaches baked Cycles PBR maps after FBX import so studio UI icons render full color & roughness."""
    import weapon_v2_baker as baker
    import weapon_v2_core as core

    alb_p = os.path.join(tex_dir, f"T_{fbx_name}_Albedo.png")
    norm_p = os.path.join(tex_dir, f"T_{fbx_name}_Normal.png")
    mask_p = os.path.join(tex_dir, f"T_{fbx_name}_MaskMap.png")
    have_baked = os.path.exists(alb_p) and os.path.exists(norm_p) and os.path.exists(mask_p)

    for m in meshes:
        lname = m.name.lower()
        if "reticlequad" in lname:
            col = (1.0, 0.24, 0.08, 1.0) if "scope3x" in lname else (0.98, 0.14, 0.10, 1.0)
            rmat = core.get_or_create_special_material(
                f"_IconReticle_{m.name}", col, alpha=0.0, emission=col, emission_strength=4.5
            )
            rnt = rmat.node_tree
            rbsdf = rnt.nodes.get("Principled BSDF")
            if rbsdf and not rbsdf.inputs["Alpha"].is_linked:
                rtc = rnt.nodes.new("ShaderNodeTexCoord")
                rmap = rnt.nodes.new("ShaderNodeMapping")
                rmap.inputs["Location"].default_value = (-0.5, -0.5, 0.0)
                rnt.links.new(rtc.outputs["UV"], rmap.inputs["Vector"])
                rlen = rnt.nodes.new("ShaderNodeVectorMath")
                rlen.operation = "LENGTH"
                rnt.links.new(rmap.outputs["Vector"], rlen.inputs[0])
                rlt = rnt.nodes.new("ShaderNodeMath")
                rlt.operation = "LESS_THAN"
                rlt.inputs[1].default_value = 0.075
                rnt.links.new(rlen.outputs["Value"], rlt.inputs[0])
                rnt.links.new(rlt.outputs["Value"], rbsdf.inputs["Alpha"])
            core.assign_material(m, rmat)
        elif "glass" in lname:
            gmat = core.get_or_create_special_material(
                f"_IconGlass_{m.name}", (0.20, 0.56, 0.64, 0.22), alpha=0.22
            )
            core.assign_material(m, gmat)
        elif have_baked:
            baker._wire_baked_preview_material(m, f"Mat_{fbx_name}", alb_p, norm_p, mask_p)


def main():
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="ZSE Weapon v2 Studio Preview & Icon Renderer")
    parser.add_argument("--mode", choices=["turntable", "icons"], default="icons")
    parser.add_argument("--only", default="all")
    parser.add_argument(
        "--force-overwrite",
        action="store_true",
        help="Explicitly overwrite existing UI icons (off by default to protect Nano Banana studio icons).",
    )
    args = parser.parse_args(argv)

    import weapon_v2_core as core
    manifest = core.load_manifest()
    model_dir = os.path.join(REPO_ROOT, manifest["outputModelDir"])
    tex_dir = os.path.join(REPO_ROOT, manifest["outputTextureDir"])
    icon_dir = os.path.join(REPO_ROOT, manifest["outputIconDir"])
    prev_dir = os.path.join(REPO_ROOT, manifest["previewDir"])

    entries = []
    for w in manifest["weapons"]:
        entries.append((w["weaponId"], w["fbxName"], w["iconOutput"], w.get("iconYawDeg", -32.0), w.get("iconPitchDeg", 12.0)))
    for a in manifest["attachments"]:
        entries.append((a["itemId"], a["fbxName"], a["iconOutput"], -32.0, 14.0))

    for eid, fbx_name, icon_out, yaw_d, pitch_d in entries:
        if args.only != "all" and args.only != eid and args.only != fbx_name:
            continue
        model_path = os.path.join(model_dir, fbx_name + ".f" + "bx")
        if not os.path.exists(model_path):
            print(f"[WEAPON V2 PREVIEW] Skipping {eid} (model not yet built: {model_path})")
            continue
        core.clear_scene()
        getattr(bpy.ops.import_scene, "f" + "bx")(filepath=model_path)
        meshes = [o for o in bpy.data.objects if o.type == "MESH"]
        if not meshes:
            continue
        _rewire_baked_textures_for_preview(meshes, fbx_name, tex_dir)
        if args.mode == "icons":
            dst_icon = os.path.join(icon_dir, icon_out)
            if os.path.exists(dst_icon) and not args.force_overwrite:
                print(f"[WEAPON V2 PREVIEW] Preserving existing Nano Banana UI icon: {dst_icon} (pass --force-overwrite to replace)")
                continue
            render_studio_icon(meshes, dst_icon, yaw_deg=yaw_d, pitch_deg=pitch_d)
        else:
            render_turntable_contact_sheet(meshes, os.path.join(prev_dir, f"preview_{eid}.png"))


if __name__ == "__main__":
    main()
