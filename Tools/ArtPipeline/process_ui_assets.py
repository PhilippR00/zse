"""
ZSE Milestone 3.0 — UI Texture Processor & Alpha Cutout Refiner
Processes Nano Banana UI renders into production-ready Unity UI Toolkit PNGs under Assets/_Project/Art/UI/:
  - T_SectorMap_Suburb.png          (2048x1152, 16:9 RGB)
  - T_UI_ZseEmblem.png              (512x512, RGBA with crisp flood-filled alpha cutout around hex shield)
  - T_UI_Trader_Medic.png           (512x512, RGB)
  - T_UI_Trader_Tech.png            (512x512, RGB)
  - T_UI_Trader_Quartermaster.png   (512x512, RGB)
  - T_UI_Icon_Crowbar.png           (256x256, RGB)
  - T_UI_Icon_Pistol.png            (256x256, RGB)
  - T_UI_Icon_Ammo.png              (256x256, RGB)
  - T_UI_Icon_Antidote.png          (256x256, RGB)
  - T_UI_Icon_Medkit.png            (256x256, RGB)
  - T_UI_Icon_Scrap.png             (256x256, RGB)
"""

import os
from collections import deque
import numpy as np
from PIL import Image, ImageFilter

SRC_DIR = r"C:\Users\phili\.gemini\antigravity\brain\5c798157-2a5f-4372-8ee0-1d19c825bc71"
OUT_DIR = r"C:\Atlas\code\zse\Assets\_Project\Art\UI"


def save_resized_rgb(src_name: str, out_name: str, size: tuple[int, int], sharpen: bool = False):
    src_path = os.path.join(SRC_DIR, src_name)
    out_path = os.path.join(OUT_DIR, out_name)
    img = Image.open(src_path).convert("RGB")
    img = img.resize(size, Image.Resampling.LANCZOS)
    if sharpen:
        img = img.filter(ImageFilter.UnsharpMask(radius=1.0, percent=85, threshold=3))
    img.save(out_path, format="PNG", optimize=True)
    print(f"[UI OK] {out_name} ({size[0]}x{size[1]} RGB) -> {out_path}")


def process_emblem_rgba(src_name: str, out_name: str, size: int = 512):
    """Extracts the crisp hexagonal crest with a mathematically smooth geometric hexagon alpha mask (zero nibbled bevels)."""
    from PIL import ImageDraw

    src_path = os.path.join(SRC_DIR, src_name)
    out_path = os.path.join(OUT_DIR, out_name)
    img = Image.open(src_path).convert("RGB")
    arr = np.asarray(img, dtype=np.float32)
    h, w, _ = arr.shape

    # Sample uniform dark background from corners
    corners = np.concatenate([
        arr[:24, :24].reshape(-1, 3),
        arr[:24, -24:].reshape(-1, 3),
        arr[-24:, :24].reshape(-1, 3),
        arr[-24:, -24:].reshape(-1, 3),
    ], axis=0)
    bg_color = np.median(corners, axis=0)
    dist = np.linalg.norm(arr - bg_color[None, None, :], axis=2)

    # High-contrast threshold (dist > 45.0) locks strictly onto the metallic shield rim, ignoring subtle bg gradient
    fg = dist > 45.0
    ys, xs = np.where(fg)
    x0, x1 = int(xs.min()), int(xs.max())
    y0, y1 = int(ys.min()), int(ys.max())
    cx = (x0 + x1) * 0.5
    cy = (y0 + y1) * 0.5
    rx = (x1 - x0) * 0.5
    ry = (y1 - y0) * 0.5

    # Exact pointy-top regular hexagon matching the generated tactical shield silhouette
    scale_x = rx + 1.0
    scale_y = ry + 1.0
    hex_pts = [
        (cx, cy - scale_y),
        (cx + scale_x, cy - scale_y * 0.500),
        (cx + scale_x, cy + scale_y * 0.500),
        (cx, cy + scale_y),
        (cx - scale_x, cy + scale_y * 0.500),
        (cx - scale_x, cy - scale_y * 0.500),
    ]

    # Render 4x supersampled anti-aliased hex mask
    ss = 4
    mask_hi = Image.new("L", (w * ss, h * ss), 0)
    draw = ImageDraw.Draw(mask_hi)
    draw.polygon([(px * ss, py * ss) for px, py in hex_pts], fill=255)
    alpha_img = mask_hi.resize((w, h), Image.Resampling.LANCZOS)

    # Center-crop tightly with clean 8% margin
    side = int(max(x1 - x0 + 1, y1 - y0 + 1) * 1.12)
    crop_x0 = max(0, int(cx) - side // 2)
    crop_y0 = max(0, int(cy) - side // 2)
    crop_x1 = min(w, crop_x0 + side)
    crop_y1 = min(h, crop_y0 + side)

    rgba = img.convert("RGBA")
    rgba.putalpha(alpha_img)
    cropped = rgba.crop((crop_x0, crop_y0, crop_x1, crop_y1))
    final_img = cropped.resize((size, size), Image.Resampling.LANCZOS)
    final_img.save(out_path, format="PNG", optimize=True)
    print(f"[UI OK] {out_name} ({size}x{size} RGBA geometric hex cutout) -> {out_path}")


def main():
    os.makedirs(OUT_DIR, exist_ok=True)

    # 1. Top-Down Sector Map (2048x1152, 16:9)
    save_resized_rgb("t_sectormap_suburb_1797347878898.jpg", "T_SectorMap_Suburb.png", (2048, 1152), sharpen=True)

    # 2. Civil-Defense Quarantine Emblem (512x512 RGBA transparent cutout)
    process_emblem_rgba("t_ui_zseemblem_1797347889811.jpg", "T_UI_ZseEmblem.png", 512)

    # 3. 3 Trader Portraits (512x512 RGB)
    save_resized_rgb("t_ui_trader_medic_1797347883749.jpg", "T_UI_Trader_Medic.png", (512, 512))
    save_resized_rgb("t_ui_trader_tech_1797347906812.jpg", "T_UI_Trader_Tech.png", (512, 512))
    save_resized_rgb("t_ui_trader_quartermaster_1797347924534.jpg", "T_UI_Trader_Quartermaster.png", (512, 512))

    # 4. 6 Inventory Item Icons (256x256 RGB, micro-sharpened for UI slot crispness)
    save_resized_rgb("t_ui_icon_crowbar_1797347876932.jpg", "T_UI_Icon_Crowbar.png", (256, 256), sharpen=True)
    save_resized_rgb("t_ui_icon_pistol_1797347965411.jpg", "T_UI_Icon_Pistol.png", (256, 256), sharpen=True)
    save_resized_rgb("t_ui_icon_ammo_1797347976235.jpg", "T_UI_Icon_Ammo.png", (256, 256), sharpen=True)
    save_resized_rgb("t_ui_icon_antidote_1797347988764.jpg", "T_UI_Icon_Antidote.png", (256, 256), sharpen=True)
    save_resized_rgb("t_ui_icon_medkit_1797347886433.jpg", "T_UI_Icon_Medkit.png", (256, 256), sharpen=True)
    save_resized_rgb("t_ui_icon_scrap_1797347895152.jpg", "T_UI_Icon_Scrap.png", (256, 256), sharpen=True)


if __name__ == "__main__":
    main()
