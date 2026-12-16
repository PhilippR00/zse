"""
ZSE Map-Generation Pipeline v3 (AP 5) — German StVO Street Signs & EU License Plate Atlas Generator
Creates a crisp, compact 512x512 RGBA atlas (T_StreetSigns_DE_Atlas_Albedo.png, ~0.34 MB BC7 in Unity)
with subtle dry late-autumn weathering so signs and plates fit ZSE's Clean-Gritty Stylized PBR palette.

UV Layout (Unity bottom-left origin: u in [0,1] left->right, v in [0,1] bottom->top):
  - Vorfahrt (StVO 306):       u=[0.00, 0.50], v=[0.50, 1.00]  (PNG pixels x:0..256,   y:0..256)
  - Tempo 30 (StVO 274-30):    u=[0.50, 1.00], v=[0.50, 1.00]  (PNG pixels x:256..512, y:0..256)
  - STOP (StVO 206):           u=[0.00, 0.50], v=[0.25, 0.50]  (PNG pixels x:0..256,   y:256..384)
  - Bushaltestelle H (StVO224):u=[0.50, 1.00], v=[0.25, 0.50]  (PNG pixels x:256..512, y:256..384)
  - Ortseingang (StVO 310):    u=[0.00, 0.50], v=[0.00, 0.25]  (PNG pixels x:0..256,   y:384..512)
  - EU-D Kennzeichen Plate:    u=[0.50, 1.00], v=[0.125,0.25]  (PNG pixels x:256..512, y:384..448)
  - Absperrbake Stripes (605): u=[0.50, 1.00], v=[0.00, 0.125] (PNG pixels x:256..512, y:448..512)

Run via:
  python Tools/ArtPipeline/build_street_signs_atlas_v3.py
"""

import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

REPO_ROOT = Path(__file__).resolve().parents[2]
OUT_PATH = REPO_ROOT / "Assets/_Project/Art/Textures/T_StreetSigns_DE_Atlas_Albedo.png"


def load_font(size: int, bold: bool = True):
    candidates = [
        "C:/Windows/Fonts/arialbd.ttf" if bold else "C:/Windows/Fonts/arial.ttf",
        "C:/Windows/Fonts/seguisb.ttf",
        "C:/Windows/Fonts/calibri.ttf",
    ]
    for path in candidates:
        p = Path(path)
        if p.exists():
            try:
                return ImageFont.truetype(str(p), size)
            except Exception:
                pass
    return ImageFont.load_default()


def draw_centered_text(draw: ImageDraw.ImageDraw, cx: float, cy: float, text: str, font, fill):
    bbox = draw.textbbox((0, 0), text, font=font)
    tw = bbox[2] - bbox[0]
    th = bbox[3] - bbox[1]
    draw.text((cx - tw * 0.5 - bbox[0], cy - th * 0.5 - bbox[1]), text, font=font, fill=fill)


def build_atlas():
    W, H = 512, 512
    # Slightly off-white / muted background
    img = Image.new("RGBA", (W, H), (222, 220, 212, 255))
    draw = ImageDraw.Draw(img)

    # Palette (ZSE dry late-autumn muted realism — never oversaturated neon!)
    WHITE = (232, 229, 220, 255)
    BLACK = (28, 30, 32, 255)
    YELLOW = (218, 174, 42, 255)
    RED = (186, 40, 36, 255)
    GREEN = (32, 110, 62, 255)
    EU_BLUE = (28, 62, 134, 255)

    # 1. Tile (0,0): Vorfahrt (StVO 306 — rotated yellow diamond inside white/black diamond)
    draw.rectangle([0, 0, 255, 255], fill=WHITE)
    cx, cy = 128, 128
    # Outer white diamond with black outline
    def diamond(r):
        return [(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)]
    draw.polygon(diamond(118), fill=BLACK)
    draw.polygon(diamond(112), fill=WHITE)
    draw.polygon(diamond(78), fill=BLACK)
    draw.polygon(diamond(73), fill=YELLOW)

    # 2. Tile (1,0): Tempo 30 (StVO 274-30 — red ring, white center, bold 30)
    draw.rectangle([256, 0, 511, 255], fill=WHITE)
    cx, cy = 384, 128
    draw.ellipse([cx - 114, cy - 114, cx + 114, cy + 114], fill=RED)
    draw.ellipse([cx - 84, cy - 84, cx + 84, cy + 84], fill=WHITE)
    draw_centered_text(draw, cx, cy - 2, "30", load_font(112, True), BLACK)

    # 3. Tile (0,1): STOP (StVO 206 — red octagon, white border, bold STOP) -> x:0..256, y:256..384
    draw.rectangle([0, 256, 255, 383], fill=RED)
    cx, cy = 128, 320
    def octagon(rx, ry):
        pts = []
        for k in range(8):
            ang = math.radians(22.5 + k * 45.0)
            pts.append((cx + math.cos(ang) * rx, cy + math.sin(ang) * ry))
        return pts
    draw.polygon(octagon(118, 59), fill=WHITE)
    draw.polygon(octagon(108, 53), fill=RED)
    draw_centered_text(draw, cx, cy, "STOP", load_font(56, True), WHITE)

    # 4. Tile (1,1): Bushaltestelle H (StVO 224 — yellow circle, green border, bold green H) -> x:256..512, y:256..384
    draw.rectangle([256, 256, 511, 383], fill=YELLOW)
    cx, cy = 384, 320
    draw.ellipse([cx - 58, cy - 58, cx + 58, cy + 58], fill=GREEN)
    draw.ellipse([cx - 46, cy - 46, cx + 46, cy + 46], fill=YELLOW)
    draw_centered_text(draw, cx, cy - 2, "H", load_font(76, True), GREEN)

    # 5. Tile (0,2): Ortseingang (StVO 310 — yellow German town entry plate) -> x:0..256, y:384..512
    draw.rectangle([0, 384, 255, 511], fill=YELLOW)
    draw.rectangle([8, 392, 247, 503], outline=BLACK, width=5)
    draw_centered_text(draw, 128, 434, "Lindenbach", load_font(34, True), BLACK)
    draw_centered_text(draw, 128, 476, "Kreis Olpe", load_font(22, False), BLACK)

    # 6. Tile (1,2): EU-D License Plate -> x:256..512, y:384..448
    draw.rectangle([256, 384, 511, 447], fill=WHITE)
    draw.rectangle([258, 386, 509, 445], outline=BLACK, width=3)
    draw.rectangle([260, 388, 290, 443], fill=EU_BLUE)
    draw_centered_text(draw, 275, 428, "D", load_font(22, True), WHITE)
    # Subtle EU star ring dot hint
    draw.ellipse([268, 394, 282, 408], outline=YELLOW, width=2)
    draw_centered_text(draw, 398, 416, "OE · ZS 412", load_font(32, True), BLACK)

    # 7. Tile (1,3): Red-White Diagonal Warning Barrier Stripes (StVO 605) -> x:256..512, y:448..512 (strictly clipped!)
    stripe_tile = Image.new("RGBA", (256, 64), WHITE)
    sdraw = ImageDraw.Draw(stripe_tile)
    for sx in range(-64, 320, 48):
        poly = [(sx, 64), (sx + 24, 64), (sx + 56, 0), (sx + 32, 0)]
        sdraw.polygon(poly, fill=RED)
    sdraw.rectangle([0, 0, 255, 63], outline=BLACK, width=2)
    img.paste(stripe_tile, (256, 448))

    # Apply subtle deterministic dry-autumn dust & micro-grunge grain (zero pristine plastic!)
    arr = np.asarray(img, dtype=np.float32)
    rng = np.random.default_rng(20260501)
    grain = rng.normal(0.0, 4.5, size=(H, W, 1))
    # Gentle brownish dust drift slightly heavier near bottom of each tile
    y_grid = np.linspace(0.0, 1.0, H).reshape(H, 1, 1)
    dust = (rng.uniform(0.0, 1.0, size=(H, W, 1)) * 0.08) * np.array([150.0, 138.0, 118.0, 0.0]).reshape(1, 1, 4)
    arr[..., :3] = np.clip(arr[..., :3] * 0.94 + dust[..., :3] + grain, 0.0, 255.0)
    arr[..., 3] = 255.0

    OUT_PATH.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(arr.astype(np.uint8), mode="RGBA").save(OUT_PATH)
    print(f"[ATLAS v3] Generated {OUT_PATH} ({W}x{H} RGBA, {OUT_PATH.stat().st_size / 1024:.1f} KB)")


if __name__ == "__main__":
    build_atlas()
