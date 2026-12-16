"""
Generates sharp, tightly cropped, premultiplied-Lanczos downsampled & size-tuned
unsharp-masked Windows/Standalone application icons from T_UI_ZseEmblem.png (BUG-047),
plus a synchronized multi-resolution Docs/Art/Logo/ZSE_DesktopIcon.ico.
"""
import os
import struct
import io
from PIL import Image, ImageEnhance, ImageFilter

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
MASTER_PATH = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "UI", "T_UI_ZseEmblem.png")
OUT_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "UI", "AppIcons")
ICO_PATH = os.path.join(REPO_ROOT, "Docs", "Art", "Logo", "ZSE_DesktopIcon.ico")

UNITY_SIZES = [1024, 512, 256, 128, 64, 48, 32, 16]
ICO_SIZES = [16, 24, 32, 48, 64, 128, 256]

# Size-tuned sharpening & contrast parameters (radius, percent, threshold, contrast, rim_alpha)
TUNING = {
    1024: (0.0, 0, 0, 1.00, 0),
    512:  (0.8, 55, 2, 1.03, 0),
    256:  (0.9, 85, 2, 1.06, 0),
    128:  (0.9, 115, 2, 1.09, 0),
    64:   (0.85, 145, 2, 1.12, 70),
    48:   (0.80, 175, 1, 1.16, 95),
    32:   (0.75, 200, 1, 1.20, 115),
    24:   (0.70, 210, 1, 1.22, 125),
    16:   (0.65, 225, 1, 1.26, 135),
}


def crop_and_square(img: Image.Image, fill_ratio: float = 0.95) -> Image.Image:
    rgba = img.convert("RGBA")
    alpha = rgba.getchannel("A")
    # Find tight bbox of visible pixels (alpha > 10)
    mask = alpha.point(lambda p: 255 if p > 10 else 0)
    bbox = mask.getbbox()
    if not bbox:
        return rgba

    cropped = rgba.crop(bbox)
    cw, ch = cropped.size
    side = int(round(max(cw, ch) / fill_ratio))
    canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    ox = (side - cw) // 2
    oy = (side - ch) // 2
    canvas.paste(cropped, (ox, oy))
    return canvas


def premultiplied_lanczos_resize(img: Image.Image, size: int) -> Image.Image:
    """Premultiply RGB by Alpha before Lanczos resize, then un-premultiply for fringe-free edges."""
    rgba = img.convert("RGBA")
    w, h = rgba.size
    px = rgba.load()
    premul = Image.new("RGBA", (w, h))
    ppx = premul.load()
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a == 0:
                ppx[x, y] = (0, 0, 0, 0)
            elif a == 255:
                ppx[x, y] = (r, g, b, 255)
            else:
                ppx[x, y] = ((r * a + 127) // 255, (g * a + 127) // 255, (b * a + 127) // 255, a)

    resized = premul.resize((size, size), Image.Resampling.LANCZOS)
    rpx = resized.load()
    out = Image.new("RGBA", (size, size))
    opx = out.load()
    for y in range(size):
        for x in range(size):
            r, g, b, a = rpx[x, y]
            if a == 0:
                opx[x, y] = (0, 0, 0, 0)
            elif a == 255:
                opx[x, y] = (r, g, b, 255)
            else:
                opx[x, y] = (
                    min(255, (r * 255 + a // 2) // a),
                    min(255, (g * 255 + a // 2) // a),
                    min(255, (b * 255 + a // 2) // a),
                    a,
                )
    return out


def render_size(master_square: Image.Image, size: int) -> Image.Image:
    # Multi-step high-quality downsampling when shrinking > 4x keeps fine bevels crisp without aliasing
    cur = master_square
    while cur.width > size * 2 and cur.width > 128:
        cur = premultiplied_lanczos_resize(cur, cur.width // 2)
    img = premultiplied_lanczos_resize(cur, size)

    radius, percent, threshold, contrast, rim_alpha = TUNING[size]

    r, g, b, a = img.split()
    rgb = Image.merge("RGB", (r, g, b))
    if contrast > 1.001:
        rgb = ImageEnhance.Contrast(rgb).enhance(contrast)
    if percent > 0:
        rgb = rgb.filter(ImageFilter.UnsharpMask(radius=radius, percent=percent, threshold=threshold))

    # Slightly tighten soft fringe alpha at small icon sizes so desktop silhouette stays razor-crisp
    if size <= 48:
        a = a.point(lambda p: 0 if p < 24 else (255 if p > 228 else p))

    crisp = Image.merge("RGBA", (*rgb.split(), a))

    # Add subtle 1px dark outer keyline on small sizes so ZSE emblem pops on light & dark wallpapers
    if rim_alpha > 0:
        dilated = a.filter(ImageFilter.MaxFilter(3))
        rim_layer = Image.new("RGBA", (size, size), (14, 18, 24, 0))
        rim_a = dilated.point(lambda p: (p * rim_alpha) // 255)
        rim_layer.putalpha(rim_a)
        crisp = Image.alpha_composite(rim_layer, crisp)

    return crisp


def write_ico_png_embedded(images_by_size: dict, ico_path: str):
    """Writes a standard Windows .ico with crisp PNG-compressed frames for all sizes."""
    os.makedirs(os.path.dirname(ico_path), exist_ok=True)
    entries = []
    for sz in ICO_SIZES:
        im = images_by_size[sz]
        buf = io.BytesIO()
        im.save(buf, format="PNG", optimize=True)
        png_bytes = buf.getvalue()
        entries.append((sz, png_bytes))

    header = struct.pack("<HHH", 0, 1, len(entries))
    offset = 6 + 16 * len(entries)
    dir_bytes = bytearray()
    payload = bytearray()
    for sz, data in entries:
        w_byte = 0 if sz >= 256 else sz
        h_byte = 0 if sz >= 256 else sz
        dir_bytes += struct.pack("<BBBBHHII", w_byte, h_byte, 0, 0, 1, 32, len(data), offset)
        payload += data
        offset += len(data)

    with open(ico_path, "wb") as f:
        f.write(header)
        f.write(dir_bytes)
        f.write(payload)


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    master = Image.open(MASTER_PATH).convert("RGBA")
    master_sq = crop_and_square(master, fill_ratio=0.95)
    print(f"Master: {master.size} -> tight square canvas: {master_sq.size}")

    all_sizes = sorted(set(UNITY_SIZES + ICO_SIZES), reverse=True)
    rendered = {}
    for sz in all_sizes:
        im = render_size(master_sq, sz)
        rendered[sz] = im
        if sz in UNITY_SIZES:
            out_path = os.path.join(OUT_DIR, f"T_AppIcon_{sz}.png")
            im.save(out_path, format="PNG", optimize=True)
            print(f"  Saved {out_path} ({im.size}, {os.path.getsize(out_path)} bytes)")

    write_ico_png_embedded(rendered, ICO_PATH)
    print(f"  Saved {ICO_PATH} ({len(ICO_SIZES)} layers, {os.path.getsize(ICO_PATH)} bytes)")


if __name__ == "__main__":
    main()
