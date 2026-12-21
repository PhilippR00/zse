"""
ZSE Map Pipeline v4 — PBR Material, Alpha-Cutout Dressing & Decal Atlas Packer + Look-Dev Sheet

Processes the 10 Nano Banana v4 source textures defined in pbr_manifest_v4.json:
  1. 8 seamless 2K Architecture/Road/Interior PBR sets (Albedo 2K, Normal 2K, AO 1K, MetallicSmoothness 1K)
     -> Assets/_Project/Art/Textures/V4/Architecture/
  2. T_V4_Apoc_IvyAndWeeds_Atlas (2048x2048 RGBA cutout + Normal, left u=[0..0.5] wall ivy, right u=[0.5..1.0] weeds)
     -> Assets/_Project/Art/Textures/V4/ApocDressing/
  3. T_V4_Apoc_Decals_Atlas (2048x2048 RGBA 2x2 cutout + Normal: quarantine posters/graffiti, moss/grime, blood/combat, glass shards)
     -> Assets/_Project/Art/Textures/V4/Decals/
  4. Renders labeled Look-Dev contact sheet -> Temp/lookdev_v4_materials.png

Usage:
  python Tools/ArtPipeline/pack_v4_pbr_and_atlases.py Tools/ArtPipeline/pbr_manifest_v4.json
"""

import json
import os
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, os.path.dirname(__file__))
import bake_pbr_maps as baker
import pack_foliage_atlases as packer


from collections import deque

def extract_panel_alpha(
    panel_rgb: Image.Image,
    white_thresh: float = 234.0,
    soft_band: float = 24.0,
    anchor_bottom: bool = False,
    pad_frac: float = 0.02,
    dilate_iters: int = 24,
    knock_out_holes: bool = True,
    target_size: tuple[int, int] | None = None,
) -> Image.Image:
    if knock_out_holes:
        rgba = packer.extract_alpha_from_white(
            panel_rgb,
            white_thresh=white_thresh,
            soft_band=soft_band,
            anchor_bottom=anchor_bottom,
            pad_frac=pad_frac,
        )
    else:
        # Outer flood-fill only (preserves light paper/glass interiors)
        arr = np.asarray(panel_rgb.convert("RGB"), dtype=np.float32)
        h, w, _ = arr.shape
        min_c = np.min(arr, axis=2)
        max_c = np.max(arr, axis=2)
        chroma = max_c - min_c
        lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
        is_bg_cand = (min_c >= (white_thresh - soft_band)) & (chroma < 20.0) & (lum >= (white_thresh - soft_band * 0.5))
        bg_mask = np.zeros((h, w), dtype=bool)
        q = deque()
        for x in range(w):
            for y in (0, h - 1):
                if is_bg_cand[y, x] and not bg_mask[y, x]:
                    bg_mask[y, x] = True
                    q.append((y, x))
        for y in range(h):
            for x in (0, w - 1):
                if is_bg_cand[y, x] and not bg_mask[y, x]:
                    bg_mask[y, x] = True
                    q.append((y, x))
        while q:
            cy, cx = q.popleft()
            for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
                if 0 <= ny < h and 0 <= nx < w and not bg_mask[ny, nx] and is_bg_cand[ny, nx]:
                    bg_mask[ny, nx] = True
                    q.append((ny, nx))
        dist_from_white = 255.0 - min_c + chroma * 1.4
        soft_alpha = np.clip((dist_from_white - 10.0) / max(1.0, soft_band + 12.0), 0.0, 1.0)
        alpha = np.where(bg_mask, 0.0, np.where(soft_alpha > 0.65, 1.0, soft_alpha))
        rgba_arr = np.zeros((h, w, 4), dtype=np.uint8)
        rgba_arr[:, :, :3] = np.clip(arr, 0, 255).astype(np.uint8)
        rgba_arr[:, :, 3] = np.clip(alpha * 255.0, 0, 255).astype(np.uint8)
        rgba = Image.fromarray(rgba_arr, mode="RGBA")

    if target_size is not None and rgba.size != target_size:
        rgba = rgba.resize(target_size, Image.Resampling.LANCZOS)
    arr = baker.dilate_rgb_into_transparent(np.asarray(rgba, dtype=np.uint8), iterations=dilate_iters)
    return Image.fromarray(arr, mode="RGBA")


def pack_split_half_atlas(cfg: dict, repo_root: Path) -> Path:
    """Packs the 2-column Ivy (left) + Weeds (right) white-background sheet into a 2x2 2048x2048 RGBA + Normal atlas
    matching build_apoc_dressing_v4.py quadrants:
      PIL Top-Left     (UV u=0..0.5, v=0.5..1.0): UV_IVY_TRAIL (full trailing vines)
      PIL Bottom-Left  (UV u=0..0.5, v=0.0..0.5): UV_IVY_DENSE (dense climbing foliage cluster)
      PIL Top-Right    (UV u=0.5..1.0, v=0.5..1.0): UV_WEED_TALL (tall seed-stalk curb weeds, bottom-anchored)
      PIL Bottom-Right (UV u=0.5..1.0, v=0.0..0.5): UV_WEED_LOW  (compact dandelion/plantain crack rosette, bottom-anchored)
    """
    src = Path(cfg["src"])
    if not src.exists():
        raise FileNotFoundError(f"Missing atlas source: {src}")

    out_dir = repo_root / cfg["out_dir"]
    out_dir.mkdir(parents=True, exist_ok=True)
    name = cfg["name"]
    size = int(cfg.get("size", 2048))
    half = size // 2
    split_x = int(round(size * float(cfg.get("split_frac", 0.482))))

    img = Image.open(src).convert("RGB").resize((size, size), Image.Resampling.LANCZOS)
    left_rgb = img.crop((0, 0, split_x, size))
    right_rgb = img.crop((split_x, 0, size, size))

    wt = cfg.get("white_thresh", 236.0)
    sb = cfg.get("soft_band", 22.0)

    # Full trailing ivy -> Top-Left (UV_IVY_TRAIL)
    q_tl = extract_panel_alpha(
        left_rgb.resize((half, half), Image.Resampling.LANCZOS),
        white_thresh=wt, soft_band=sb, anchor_bottom=False, pad_frac=0.02, dilate_iters=24, knock_out_holes=True,
    )
    # Dense upper/mid ivy cluster (cropped + mirrored for natural variety) -> Bottom-Left (UV_IVY_DENSE)
    lw, lh = left_rgb.size
    ivy_dense_crop = left_rgb.crop((0, int(lh * 0.04), lw, int(lh * 0.66))).transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    q_bl = extract_panel_alpha(
        ivy_dense_crop.resize((half, half), Image.Resampling.LANCZOS),
        white_thresh=wt, soft_band=sb, anchor_bottom=False, pad_frac=0.02, dilate_iters=24, knock_out_holes=True,
    )
    # Full tall grass & weed cluster (bottom-anchored) -> Top-Right (UV_WEED_TALL)
    q_tr = extract_panel_alpha(
        right_rgb.resize((half, half), Image.Resampling.LANCZOS),
        white_thresh=wt, soft_band=sb, anchor_bottom=True, pad_frac=0.02, dilate_iters=24, knock_out_holes=True,
    )
    # Compact low crack rosette (lower 52% of right half, mirrored, bottom-anchored) -> Bottom-Right (UV_WEED_LOW)
    rw, rh = right_rgb.size
    weed_low_crop = right_rgb.crop((0, int(rh * 0.44), rw, rh)).transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    q_br = extract_panel_alpha(
        weed_low_crop.resize((half, half), Image.Resampling.LANCZOS),
        white_thresh=wt, soft_band=sb, anchor_bottom=True, pad_frac=0.02, dilate_iters=24, knock_out_holes=True,
    )

    atlas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    atlas.paste(q_tl, (0, 0))
    atlas.paste(q_bl, (0, half))
    atlas.paste(q_tr, (half, 0))
    atlas.paste(q_br, (half, half))

    albedo_path = out_dir / f"{name}_Albedo.png"
    atlas.save(albedo_path, optimize=True)

    arr_f = np.asarray(atlas, dtype=np.float32)
    height = baker.compute_height(arr_f[:, :, :3]) * (arr_f[:, :, 3] / 255.0)
    normal = baker.bake_normal_map(height, strength=cfg.get("normal_strength", 2.4), periodic=False)
    normal_path = out_dir / f"{name}_Normal.png"
    Image.fromarray(normal, mode="RGB").save(normal_path, optimize=True)

    print(f"[OK] 2x2 Ivy/Weeds Cutout Atlas {name} -> {albedo_path} & {normal_path} ({size}x{size})")
    return albedo_path


def pack_2x2_sheet_atlas(cfg: dict, repo_root: Path) -> Path:
    """Packs a single 2x2 white-background sheet into a 2048x2048 RGBA + Normal atlas."""
    src = Path(cfg["src"])
    if not src.exists():
        raise FileNotFoundError(f"Missing 2x2 sheet source: {src}")

    out_dir = repo_root / cfg["out_dir"]
    out_dir.mkdir(parents=True, exist_ok=True)
    name = cfg["name"]
    size = int(cfg.get("size", 2048))
    half = size // 2

    img = Image.open(src).convert("RGB").resize((size, size), Image.Resampling.LANCZOS)
    boxes = [
        (0, 0, half, half),
        (half, 0, size, half),
        (0, half, half, size),
        (half, half, size, size),
    ]
    offsets = [(0, 0), (half, 0), (0, half), (half, half)]
    quad_cfgs = cfg.get("quadrants") or [{} for _ in range(4)]
    atlas = Image.new("RGBA", (size, size), (0, 0, 0, 0))

    for idx, (box, off) in enumerate(zip(boxes, offsets)):
        qcfg = quad_cfgs[idx] if idx < len(quad_cfgs) else {}
        quad_rgb = img.crop(box)
        quad_rgba = extract_panel_alpha(
            quad_rgb,
            white_thresh=qcfg.get("white_thresh", cfg.get("white_thresh", 236.0)),
            soft_band=qcfg.get("soft_band", cfg.get("soft_band", 22.0)),
            anchor_bottom=False,
            pad_frac=0.03,
            dilate_iters=20,
            knock_out_holes=qcfg.get("knock_out_holes", True),
        )
        atlas.paste(quad_rgba, off)

    albedo_path = out_dir / f"{name}_Albedo.png"
    atlas.save(albedo_path, optimize=True)

    arr_f = np.asarray(atlas, dtype=np.float32)
    height = baker.compute_height(arr_f[:, :, :3]) * (arr_f[:, :, 3] / 255.0)
    normal = baker.bake_normal_map(height, strength=cfg.get("normal_strength", 2.2), periodic=False)
    normal_path = out_dir / f"{name}_Normal.png"
    Image.fromarray(normal, mode="RGB").save(normal_path, optimize=True)

    print(f"[OK] 2x2 Decal Cutout Atlas {name} -> {albedo_path} & {normal_path} ({size}x{size})")
    return albedo_path


def make_checkerboard(w: int, h: int, cell: int = 16) -> Image.Image:
    yy, xx = np.mgrid[0:h, 0:w]
    c = ((xx // cell) + (yy // cell)) % 2
    arr = np.where(c[:, :, None] == 0, 42, 62).astype(np.uint8)
    arr = np.repeat(arr, 3, axis=2)
    return Image.fromarray(arr, mode="RGB")


def render_lookdev_sheet(manifest: dict, repo_root: Path, out_png: Path) -> None:
    """Renders a 5x2 labeled Look-Dev contact sheet of all 8 PBR tiles + 2 alpha-cutout atlases."""
    tile_sz = 360
    pad = 24
    header_h = 68
    label_h = 34
    cols, rows = 5, 2

    canvas_w = pad + cols * (tile_sz + pad)
    canvas_h = header_h + pad + rows * (tile_sz + label_h + pad)
    canvas = Image.new("RGB", (canvas_w, canvas_h), (24, 26, 30))
    draw = ImageDraw.Draw(canvas)

    try:
        font_title = ImageFont.truetype("C:/Windows/Fonts/segoeuib.ttf", 28)
        font_label = ImageFont.truetype("C:/Windows/Fonts/segoeuib.ttf", 16)
        font_small = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 13)
    except Exception:
        font_title = ImageFont.load_default()
        font_label = ImageFont.load_default()
        font_small = ImageFont.load_default()

    draw.text(
        (pad, 18),
        "ZSE Pipeline v4 — 2K PBR Architecture Materials, Apoc Cutouts & Decals (Albedo + Normal Inset)",
        fill=(235, 236, 238),
        font=font_title,
    )

    items = []
    arch_dir = repo_root / manifest["out_dir"]
    for entry in manifest["entries"]:
        name = entry["name"]
        items.append(
            (
                name.replace("T_V4_", ""),
                arch_dir / f"{name}_Albedo.png",
                arch_dir / f"{name}_Normal.png",
                False,
            )
        )

    for key in ("ivy_weeds_atlas", "decals_atlas"):
        cfg = manifest.get(key)
        if cfg:
            adir = repo_root / cfg["out_dir"]
            name = cfg["name"]
            items.append(
                (
                    name.replace("T_V4_", "") + " (Alpha)",
                    adir / f"{name}_Albedo.png",
                    adir / f"{name}_Normal.png",
                    True,
                )
            )

    inset_sz = 112
    for idx, (label, albedo_p, normal_p, is_alpha) in enumerate(items[: cols * rows]):
        r = idx // cols
        c = idx % cols
        x0 = pad + c * (tile_sz + pad)
        y0 = header_h + pad + r * (tile_sz + label_h + pad)

        if is_alpha:
            bg = make_checkerboard(tile_sz, tile_sz, cell=14)
            fg = Image.open(albedo_p).convert("RGBA").resize((tile_sz, tile_sz), Image.Resampling.LANCZOS)
            bg.paste(fg, (0, 0), fg)
            tile_img = bg
        else:
            tile_img = Image.open(albedo_p).convert("RGB").resize((tile_sz, tile_sz), Image.Resampling.LANCZOS)

        canvas.paste(tile_img, (x0, y0))

        # Small normal-map inset in bottom-right corner
        if normal_p.exists():
            n_img = Image.open(normal_p).convert("RGB").resize((inset_sz, inset_sz), Image.Resampling.LANCZOS)
            ix = x0 + tile_sz - inset_sz - 6
            iy = y0 + tile_sz - inset_sz - 6
            draw.rectangle((ix - 2, iy - 2, ix + inset_sz + 1, iy + inset_sz + 1), fill=(18, 20, 24))
            canvas.paste(n_img, (ix, iy))
            draw.rectangle((ix, iy, ix + 52, iy + 18), fill=(18, 20, 24))
            draw.text((ix + 4, iy + 2), "Normal", fill=(195, 215, 255), font=font_small)

        draw.rectangle((x0 - 1, y0 - 1, x0 + tile_sz, y0 + tile_sz), outline=(72, 76, 84), width=1)
        draw.text((x0 + 2, y0 + tile_sz + 7), label, fill=(224, 226, 230), font=font_label)

    out_png.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(out_png, optimize=True)
    print(f"[OK] Look-Dev Materials Sheet -> {out_png} ({canvas_w}x{canvas_h})")


def main():
    if len(sys.argv) < 2:
        print("Usage: python pack_v4_pbr_and_atlases.py <pbr_manifest_v4.json> [--atlases-only]")
        sys.exit(1)

    manifest_path = Path(sys.argv[1]).resolve()
    atlases_only = "--atlases-only" in sys.argv[2:]
    repo_root = manifest_path.parents[2]
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))

    if not atlases_only:
        arch_out = repo_root / manifest["out_dir"]
        for entry in manifest["entries"]:
            baker.process_entry(entry, str(arch_out))

    if "ivy_weeds_atlas" in manifest:
        pack_split_half_atlas(manifest["ivy_weeds_atlas"], repo_root)

    if "decals_atlas" in manifest:
        pack_2x2_sheet_atlas(manifest["decals_atlas"], repo_root)

    sheet_out = repo_root / manifest.get("lookdev_sheet", "Temp/lookdev_v4_materials.png")
    render_lookdev_sheet(manifest, repo_root, sheet_out)


if __name__ == "__main__":
    main()
