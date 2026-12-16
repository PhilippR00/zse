"""
ZSE Map Pipeline v3 (AP 3) — 2K Dry Street & Decay Decal Atlas Generator
Produces a single 2048x1024 (4x2 grid of 512x512 tiles) RGBA decal atlas + Normal map
under Assets/_Project/Art/Textures/:
  Row 0 (UV v: 0.5..1.0):
    (0,0) Asphalt Cracks & Dry Tar Seam
    (1,0) Weathered German Crosswalk (Zebrastreifen)
    (2,0) Weathered Road Centerline / Stop Marking
    (3,0) German Cast-Iron Manhole Cover (Kanaldeckel)
  Row 1 (UV v: 0.0..0.5):
    (0,1) Dry Fallen Autumn Leaf Drift (Nano Banana alpha-extracted)
    (1,1) Matte Dry Oil / Soot Drip Stain (under vehicles)
    (2,1) Dry Plinth Moss & Dust Weathering
    (3,1) Faded Quarantine Hazard Stencil & Dry Decay Mark
"""

import math
import os
import random
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

sys.path.insert(0, os.path.dirname(__file__))
import bake_pbr_maps as baker
import pack_foliage_atlases as packer


def fbm_noise(h, w, seed=1, scales=(8, 16, 32, 64)):
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w), dtype=np.float32)
    weight_sum = 0.0
    for idx, s in enumerate(scales):
        wt = 0.55 ** idx
        small = rng.random((max(2, h // s), max(2, w // s)), dtype=np.float32)
        up = np.asarray(Image.fromarray((small * 255).astype(np.uint8)).resize((w, h), Image.Resampling.BICUBIC), dtype=np.float32) / 255.0
        acc += up * wt
        weight_sum += wt
    return acc / max(1e-5, weight_sum)


def make_asphalt_cracks(size=512):
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    rng = random.Random(301)

    def draw_crack(x0, y0, angle, length, width, depth=0):
        x, y = x0, y0
        steps = max(4, int(length / 10))
        seg = length / steps
        for s in range(steps):
            angle += rng.uniform(-0.32, 0.32)
            nx = x + math.cos(angle) * seg
            ny = y + math.sin(angle) * seg
            # Tar seal shoulder (subtle matte dark grey-brown)
            if depth == 0:
                draw.line((x, y, nx, ny), fill=(36, 38, 41, 165), width=max(3, int(width * 2.8)))
            # Deep dry crack core
            draw.line((x, y, nx, ny), fill=(18, 20, 22, 238), width=max(1, int(width)))
            # Dry dusty pale edge fleck
            if depth == 0 and s % 3 == 0:
                draw.line((x + 2, y + 1, nx + 2, ny + 1), fill=(72, 73, 70, 95), width=1)
            if depth < 2 and rng.random() < 0.22 and 1 < s < steps - 1:
                branch_ang = angle + rng.choice((-1, 1)) * rng.uniform(0.45, 0.95)
                draw_crack(nx, ny, branch_ang, length * rng.uniform(0.32, 0.58), max(1, width * 0.6), depth + 1)
            x, y = nx, ny

    draw_crack(48, 240, 0.05, 410, 4.0, 0)
    draw_crack(170, 82, 1.38, 330, 3.0, 0)
    draw_crack(310, 120, 1.95, 290, 2.5, 1)

    # Fade cleanly near tile border
    arr = np.asarray(img, dtype=np.float32)
    yy, xx = np.mgrid[0:size, 0:size]
    edge = np.minimum(np.minimum(xx, size - 1 - xx), np.minimum(yy, size - 1 - yy))
    mask = np.clip(edge / 32.0, 0.0, 1.0)
    arr[:, :, 3] *= mask
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGBA")


def make_crosswalk(size=512):
    arr = np.zeros((size, size, 4), dtype=np.float32)
    wear = fbm_noise(size, size, seed=302, scales=(6, 16, 40))
    fine = fbm_noise(size, size, seed=303, scales=(2, 5))

    # 5 crisp weathered German zebra stripes (matte off-white traffic paint)
    stripe_count = 5
    margin_x = 34
    margin_y = 44
    pitch = (size - 2 * margin_y) / stripe_count
    stripe_h = pitch * 0.56

    for i in range(stripe_count):
        y0 = int(margin_y + i * pitch + (pitch - stripe_h) * 0.5)
        y1 = int(y0 + stripe_h)
        arr[y0:y1, margin_x:size - margin_x, 0] = 208.0
        arr[y0:y1, margin_x:size - margin_x, 1] = 204.0
        arr[y0:y1, margin_x:size - margin_x, 2] = 192.0
        arr[y0:y1, margin_x:size - margin_x, 3] = 215.0

    # Tire track wear bands along the center of crossing lanes + chipped paint
    xx = np.linspace(0, 1, size, dtype=np.float32)[None, :]
    tire_wear = np.exp(-((xx - 0.30) / 0.09) ** 2) * 0.42 + np.exp(-((xx - 0.70) / 0.09) ** 2) * 0.42
    chip = np.clip((wear - 0.36) * 2.2, 0.0, 1.0) * 0.55 + (1.0 - fine) * 0.18
    arr[:, :, 3] *= np.clip(1.0 - tire_wear - chip * 0.58, 0.0, 1.0)
    # Slight dusty darkening on worn edges
    tint = 0.86 + 0.14 * fine
    arr[:, :, 0] *= tint
    arr[:, :, 1] *= tint
    arr[:, :, 2] *= tint
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGBA")


def make_road_marking(size=512):
    arr = np.zeros((size, size, 4), dtype=np.float32)
    wear = fbm_noise(size, size, seed=304, scales=(4, 14, 36))
    # Centered crisp dashed traffic stripe (horizontal along U so yaw aligns along road)
    x0, x1 = 44, size - 44
    y0, y1 = size // 2 - 42, size // 2 + 42
    arr[y0:y1, x0:x1, 0] = 210.0
    arr[y0:y1, x0:x1, 1] = 206.0
    arr[y0:y1, x0:x1, 2] = 194.0
    arr[y0:y1, x0:x1, 3] = 220.0
    chip = np.clip((wear - 0.38) * 2.5, 0.0, 1.0) * 0.55
    arr[:, :, 3] *= np.clip(1.0 - chip, 0.0, 1.0)
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGBA")


def make_manhole_cover(size=512):
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx, cy = size // 2, size // 2
    r_outer = int(size * 0.41)
    r_frame = int(size * 0.37)
    r_lid = int(size * 0.33)

    # Concrete/asphalt collar shadow & dusty ring
    draw.ellipse((cx - r_outer, cy - r_outer, cx + r_outer, cy + r_outer), fill=(76, 78, 76, 210))
    draw.ellipse((cx - r_frame, cy - r_frame, cx + r_frame, cy + r_frame), fill=(44, 46, 48, 252))
    draw.ellipse((cx - r_lid - 5, cy - r_lid - 5, cx + r_lid + 5, cy + r_lid + 5), fill=(24, 26, 28, 255))
    draw.ellipse((cx - r_lid, cy - r_lid, cx + r_lid, cy + r_lid), fill=(58, 56, 54, 255))

    # Concentric German DIN Kanaldeckel rings & waffle ribs
    for frac in (0.86, 0.68, 0.48, 0.24):
        rr = int(r_lid * frac)
        draw.ellipse((cx - rr, cy - rr, cx + rr, cy + rr), outline=(34, 35, 36, 255), width=5)

    for i in range(16):
        ang = (i / 16.0) * math.pi * 2.0
        x0 = cx + math.cos(ang) * (r_lid * 0.26)
        y0 = cy + math.sin(ang) * (r_lid * 0.26)
        x1 = cx + math.cos(ang) * (r_lid * 0.92)
        y1 = cy + math.sin(ang) * (r_lid * 0.92)
        draw.line((x0, y0, x1, y1), fill=(36, 37, 38, 240), width=4)

    # Vent slots (classic German manhole slots)
    for i in range(8):
        ang = (i / 8.0) * math.pi * 2.0 + 0.2
        sx = cx + math.cos(ang) * (r_lid * 0.58)
        sy = cy + math.sin(ang) * (r_lid * 0.58)
        draw.ellipse((sx - 10, sy - 10, sx + 10, sy + 10), fill=(16, 18, 20, 255))

    # Dry rust-iron & dust grain modulation
    arr = np.asarray(img, dtype=np.float32)
    n = fbm_noise(size, size, seed=305, scales=(3, 10, 28))
    arr[:, :, 0] *= (0.84 + 0.34 * n)
    arr[:, :, 1] *= (0.82 + 0.28 * n)
    arr[:, :, 2] *= (0.80 + 0.24 * n)
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGBA")


def make_dry_oil_stain(size=512):
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / size - 0.5) * 2.0
    ny = (yy / size - 0.5) * 2.0
    n1 = fbm_noise(size, size, seed=306, scales=(10, 28, 64))
    n2 = fbm_noise(size, size, seed=307, scales=(4, 12))

    # Multi-lobe organic engine drip silhouette
    d1 = np.sqrt((nx * 1.1) ** 2 + (ny * 1.25) ** 2)
    d2 = np.sqrt(((nx - 0.28) * 1.6) ** 2 + ((ny + 0.18) * 1.5) ** 2)
    d3 = np.sqrt(((nx + 0.24) * 1.8) ** 2 + ((ny - 0.22) * 1.7) ** 2)
    field = np.minimum(d1, np.minimum(d2, d3)) - (n1 - 0.5) * 0.45
    alpha = np.clip((0.72 - field) * 2.6, 0.0, 1.0)
    alpha = (alpha ** 1.35) * (0.62 + 0.28 * n2)

    arr = np.zeros((size, size, 4), dtype=np.float32)
    # Strictly matte dry dark soot/oil charcoal-brown
    arr[:, :, 0] = 28.0 + 18.0 * n2
    arr[:, :, 1] = 27.0 + 16.0 * n2
    arr[:, :, 2] = 25.0 + 15.0 * n2
    arr[:, :, 3] = alpha * 195.0
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGBA")


def make_dry_moss_stain(size=512):
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / size - 0.5) * 2.0
    ny = (yy / size - 0.5) * 2.0
    n1 = fbm_noise(size, size, seed=308, scales=(6, 18, 48))
    n2 = fbm_noise(size, size, seed=309, scales=(2, 7))

    dist = np.sqrt((nx * 0.95) ** 2 + (ny * 1.15) ** 2)
    mask = np.clip((0.82 - dist) * 2.2, 0.0, 1.0) * np.clip((n1 - 0.28) * 2.4, 0.0, 1.0)
    arr = np.zeros((size, size, 4), dtype=np.float32)
    # Dry olive-moss & dusty mineral grime
    arr[:, :, 0] = 56.0 + 36.0 * n2
    arr[:, :, 1] = 68.0 + 32.0 * n2
    arr[:, :, 2] = 44.0 + 22.0 * n2
    arr[:, :, 3] = mask * 185.0
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGBA")


def make_quarantine_stencil(size=512):
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    amber = (206, 154, 38, 225)
    dark = (32, 34, 36, 215)

    # Outer weathered warning border & diagonal quarantine chevrons (clipped cleanly inside border)
    draw.rectangle((42, 92, size - 42, size - 92), outline=amber, width=18)
    for i in range(6):
        x = 84 + i * 64
        poly = [(x, 120), (x + 30, 120), (x - 16, 206), (x - 46, 206)]
        clipped = [(max(62, min(size - 62, px)), py) for px, py in poly]
        draw.polygon(clipped, fill=amber)
    # Clean hazard bar below
    draw.rectangle((72, 240, size - 72, 305), fill=dark)
    draw.rectangle((86, 252, size - 86, 293), outline=amber, width=6)
    # Quarantine bio/cross emblem bars
    cx, cy = size // 2, 355
    draw.rectangle((cx - 48, cy - 12, cx + 48, cy + 12), fill=amber)
    draw.rectangle((cx - 12, cy - 48, cx + 12, cy + 48), fill=amber)

    # Heavy weathered paint scuffing so it looks authentically sprayed onto rough asphalt/concrete
    arr = np.asarray(img, dtype=np.float32)
    wear = fbm_noise(size, size, seed=310, scales=(4, 12, 32))
    scuff = np.clip((wear - 0.34) * 2.4, 0.0, 1.0)
    arr[:, :, 3] *= np.clip(1.0 - scuff * 0.68, 0.0, 1.0)
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGBA")


def main():
    leaves_src = sys.argv[1] if len(sys.argv) > 1 else "C:/Users/phili/.gemini/antigravity/brain/6edc0ae1-ed26-4a0a-9f30-9bf8fb485231/sprite_decal_dryleaves_src_1797415805564.jpg"
    out_dir = sys.argv[2] if len(sys.argv) > 2 else "C:/Atlas/code/zse/Assets/_Project/Art/Textures"

    tile_sz = 512
    atlas = Image.new("RGBA", (tile_sz * 4, tile_sz * 2), (0, 0, 0, 0))

    # Row 0 (top in image = UV v 0.5..1.0)
    tiles_row0 = [
        make_asphalt_cracks(tile_sz),
        make_crosswalk(tile_sz),
        make_road_marking(tile_sz),
        make_manhole_cover(tile_sz),
    ]

    # Row 1 (bottom in image = UV v 0.0..0.5)
    leaves_img = Image.open(leaves_src).convert("RGB").resize((tile_sz, tile_sz), Image.Resampling.LANCZOS)
    leaves_rgba = packer.extract_alpha_from_white(leaves_img, white_thresh=236.0, soft_band=24.0, anchor_bottom=False, pad_frac=0.04)

    tiles_row1 = [
        leaves_rgba,
        make_dry_oil_stain(tile_sz),
        make_dry_moss_stain(tile_sz),
        make_quarantine_stencil(tile_sz),
    ]

    for col, tile in enumerate(tiles_row0):
        arr = baker.dilate_rgb_into_transparent(np.asarray(tile, dtype=np.uint8), iterations=12)
        atlas.paste(Image.fromarray(arr, mode="RGBA"), (col * tile_sz, 0))

    for col, tile in enumerate(tiles_row1):
        arr = baker.dilate_rgb_into_transparent(np.asarray(tile, dtype=np.uint8), iterations=12)
        atlas.paste(Image.fromarray(arr, mode="RGBA"), (col * tile_sz, tile_sz))

    os.makedirs(out_dir, exist_ok=True)
    albedo_path = os.path.join(out_dir, "T_Decal_StreetAndDecay_Atlas_Albedo.png")
    atlas.save(albedo_path, optimize=True)

    arr_f = np.asarray(atlas, dtype=np.float32)
    height = baker.compute_height(arr_f[:, :, :3]) * (arr_f[:, :, 3] / 255.0)
    normal = baker.bake_normal_map(height, strength=2.6, periodic=False)
    normal_path = os.path.join(out_dir, "T_Decal_StreetAndDecay_Atlas_Normal.png")
    Image.fromarray(normal, mode="RGB").save(normal_path, optimize=True)

    print(f"[OK] Dry 2K Decal Atlas -> {albedo_path} & {normal_path} (2048x1024, 4x2 tiles)")


if __name__ == "__main__":
    main()
