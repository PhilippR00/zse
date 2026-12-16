"""
ZSE Map Pipeline v3 (AP 2) — Alpha-Cutout Foliage & GroundCover Atlas Packer
Converts isolated white-background Nano Banana branch/grass/fern sprites into
production 2048x2048 RGBA 2x2 atlases with:
  - Clean white-matte alpha extraction (outer flood-fill + anti-aliased edge ramp)
  - Optional bottom-anchoring for ground-cover tufts so roots sit flush on terrain
  - Aggressive RGB edge dilation into transparent pixels (zero white mipmap fringes!)
  - Multi-scale Sobel tangent-space Normal map baked from foliage RGB luminance
"""

import json
import os
import sys
from collections import deque
import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(__file__))
import bake_pbr_maps as baker


def extract_alpha_from_white(img_rgb: Image.Image, white_thresh: float = 236.0, soft_band: float = 22.0, anchor_bottom: bool = False, pad_frac: float = 0.03) -> Image.Image:
    arr = np.asarray(img_rgb.convert("RGB"), dtype=np.float32)
    h, w, _ = arr.shape

    # Distance from pure white (255, 255, 255) plus chroma (max - min)
    min_c = np.min(arr, axis=2)
    max_c = np.max(arr, axis=2)
    chroma = max_c - min_c
    lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]

    # Candidate background pixels: very bright AND very low saturation
    is_bg_cand = (min_c >= (white_thresh - soft_band)) & (chroma < 26.0) & (lum >= (white_thresh - soft_band * 0.5))

    # Flood-fill from all 4 image borders so internal bright veins/highlights stay intact,
    # PLUS remove enclosed pure-white gaps inside airy branch clusters (very strict threshold)
    bg_mask = np.zeros((h, w), dtype=bool)
    q = deque()
    for x in range(w):
        if is_bg_cand[0, x]:
            bg_mask[0, x] = True
            q.append((0, x))
        if is_bg_cand[h - 1, x]:
            bg_mask[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if is_bg_cand[y, 0]:
            bg_mask[y, 0] = True
            q.append((y, 0))
        if is_bg_cand[y, w - 1]:
            bg_mask[y, w - 1] = True
            q.append((y, w - 1))

    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not bg_mask[ny, nx] and is_bg_cand[ny, nx]:
                bg_mask[ny, nx] = True
                q.append((ny, nx))

    # Also knock out enclosed pure-white holes between twigs/leaves (airy gaps!)
    pure_white_holes = (min_c >= white_thresh) & (chroma < 14.0) & (lum >= white_thresh + 4.0)
    bg_mask |= pure_white_holes

    # Smooth alpha transition on foreground edge pixels that are slightly blended with white
    dist_from_white = 255.0 - min_c + chroma * 1.4
    soft_alpha = np.clip((dist_from_white - 14.0) / max(1.0, soft_band + 16.0), 0.0, 1.0)
    alpha = np.where(bg_mask, 0.0, np.where(soft_alpha > 0.72, 1.0, soft_alpha))

    # De-fringe white-blended semi-transparent border pixels
    fg_rgb = arr.copy()
    fringe = (alpha > 0.05) & (alpha < 0.98)
    if np.any(fringe):
        a = np.maximum(alpha[fringe], 0.25)[:, None]
        # Un-premultiply white background: C_true = (C_obs - (1 - a) * 255) / a
        fg_rgb[fringe] = np.clip((fg_rgb[fringe] - (1.0 - a) * 255.0) / a, 0.0, 255.0)

    rgba = np.zeros((h, w, 4), dtype=np.uint8)
    rgba[:, :, :3] = np.clip(fg_rgb, 0.0, 255.0).astype(np.uint8)
    rgba[:, :, 3] = np.clip(alpha * 255.0, 0.0, 255.0).astype(np.uint8)

    # Crop to non-transparent bounding box and re-frame cleanly into quadrant
    ys, xs = np.where(rgba[:, :, 3] > 32)
    if len(ys) == 0:
        return Image.fromarray(rgba, mode="RGBA")

    y0, y1 = int(ys.min()), int(ys.max()) + 1
    x0, x1 = int(xs.min()), int(xs.max()) + 1
    cropped = Image.fromarray(rgba[y0:y1, x0:x1], mode="RGBA")

    canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    pad = int(w * pad_frac)
    max_w = w - 2 * pad
    max_h = h - (pad if anchor_bottom else 2 * pad)
    cw, ch = cropped.size
    scale = min(max_w / max(1, cw), max_h / max(1, ch))
    nw = max(1, int(round(cw * scale)))
    nh = max(1, int(round(ch * scale)))
    resized = cropped.resize((nw, nh), Image.Resampling.LANCZOS)

    ox = (w - nw) // 2
    oy = (h - nh) if anchor_bottom else (h - nh) // 2
    canvas.paste(resized, (ox, oy), resized)
    return canvas


def pack_2x2_atlas(name: str, tiles: list, out_dir: str, atlas_size: int = 2048, normal_strength: float = 2.2) -> None:
    """
    tiles: list of 4 dicts in quadrant order:
      [0] Top-Left     (UV u: 0.0..0.5, v: 0.5..1.0)
      [1] Top-Right    (UV u: 0.5..1.0, v: 0.5..1.0)
      [2] Bottom-Left  (UV u: 0.0..0.5, v: 0.0..0.5)
      [3] Bottom-Right (UV u: 0.5..1.0, v: 0.0..0.5)
    """
    half = atlas_size // 2
    atlas = Image.new("RGBA", (atlas_size, atlas_size), (0, 0, 0, 0))
    offsets = [(0, 0), (half, 0), (0, half), (half, half)]

    for idx, tile in enumerate(tiles):
        src = tile["src"]
        if not os.path.exists(src):
            raise FileNotFoundError(f"Missing atlas tile source: {src}")
        img = Image.open(src).convert("RGB").resize((half, half), Image.Resampling.LANCZOS)
        rgba_tile = extract_alpha_from_white(
            img,
            white_thresh=tile.get("white_thresh", 236.0),
            soft_band=tile.get("soft_band", 22.0),
            anchor_bottom=tile.get("anchor_bottom", False),
            pad_frac=tile.get("pad_frac", 0.03),
        )
        # Dilate per-tile first so adjacent quadrants never bleed into each other!
        tile_arr = baker.dilate_rgb_into_transparent(np.asarray(rgba_tile, dtype=np.uint8), iterations=24)
        atlas.paste(Image.fromarray(tile_arr, mode="RGBA"), offsets[idx])

    os.makedirs(out_dir, exist_ok=True)
    albedo_path = os.path.join(out_dir, f"{name}_Albedo.png")
    atlas.save(albedo_path, optimize=True)

    arr = np.asarray(atlas, dtype=np.float32)
    height = baker.compute_height(arr[:, :, :3])
    # Mask normal variation gently on transparent regions
    normal = baker.bake_normal_map(height, strength=normal_strength, periodic=False)
    normal_path = os.path.join(out_dir, f"{name}_Normal.png")
    Image.fromarray(normal, mode="RGB").save(normal_path, optimize=True)

    print(f"[OK] Packed 2x2 Cutout Atlas {name} -> {albedo_path} & {normal_path} ({atlas_size}x{atlas_size})")


def main():
    if len(sys.argv) < 2:
        print("Usage: python pack_foliage_atlases.py <atlas_manifest.json>")
        sys.exit(1)
    with open(sys.argv[1], "r", encoding="utf-8") as f:
        cfg = json.load(f)
    out_dir = cfg["out_dir"]
    for atlas in cfg["atlases"]:
        pack_2x2_atlas(
            atlas["name"],
            atlas["tiles"],
            out_dir,
            atlas_size=atlas.get("size", 2048),
            normal_strength=atlas.get("normal_strength", 2.2),
        )


if __name__ == "__main__":
    main()
