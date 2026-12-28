"""
ZSE Building & Exfil Signage Texture Generator (Export-Free — zero FBX outputs!)
================================================================================
Generates crisp, weathered, riveted German enamel/metal signage PNGs under
Assets/_Project/Art/Textures/Signs/ matching T_SignApotheke_Albedo.png,
T_Sign_Grundschule.png, and T_SignQuarantine_Albedo.png.

Issue #196:
  - Keeps T_SignApotheke_Albedo.png ("LINDEN-APOTHEKE") strictly on Map01 Linden-Apotheke!
  - Neutral "APOTHEKE" sign for Markt-Apotheke (S02) & Klinik-Apotheke (S04).
  - Exact sector- & name-matching Exfil Tunnel Portal signs for ALL 6 maps (zero wrong "SEKTOR 01"!).
  - Exact POI/landmark signs replacing all misused Mat_SignQuarantine across Sectors 02-06.

VRAM budget: compact 512x128 RGB PNGs (~64 KB BC7 each -> ~1.5 MB total for all signs!).

Run via:
  python Tools/Blender/generate_sector_signs.py
"""

from __future__ import annotations

import math
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFont

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "Signs")

FONT_DIR = r"C:\Windows\Fonts"
FONT_DIN = os.path.join(FONT_DIR, "bahnschrift.ttf")
FONT_STENCIL = os.path.join(FONT_DIR, "STENCIL.TTF")
FONT_BOLD = os.path.join(FONT_DIR, "arialbd.ttf")


def _load_font(path: str, size: int) -> ImageFont.FreeTypeFont:
    for p in (path, FONT_BOLD, os.path.join(FONT_DIR, "arial.ttf")):
        if os.path.exists(p):
            try:
                return ImageFont.truetype(p, size)
            except Exception:
                pass
    return ImageFont.load_default()


def _fit_font(draw: ImageDraw.ImageDraw, text: str, path: str, max_w: int, max_h: int, start_size: int):
    size = start_size
    while size >= 12:
        f = _load_font(path, size)
        bb = draw.textbbox((0, 0), text, font=f)
        tw, th = bb[2] - bb[0], bb[3] - bb[1]
        if tw <= max_w and th <= max_h:
            return f, tw, th, bb[0], bb[1]
        size -= 2
    f = _load_font(path, 12)
    bb = draw.textbbox((0, 0), text, font=f)
    return f, bb[2] - bb[0], bb[3] - bb[1], bb[0], bb[1]


def _add_weathering_and_rivets(img: Image.Image, seed: int, dark_rivets: bool = False) -> Image.Image:
    w, h = img.size
    rng = np.random.default_rng(seed)
    arr = np.asarray(img, dtype=np.float32) / 255.0

    # Subtle grime grain + vertical rain streaks + slight edge rust/darkening
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    nx = xx / max(1.0, w - 1.0)
    ny = yy / max(1.0, h - 1.0)

    grain = rng.normal(0.0, 0.018, (h, w, 1)).astype(np.float32)
    col_streaks = rng.uniform(-0.045, 0.012, (1, w // 4, 1)).astype(np.float32)
    col_streaks = np.repeat(col_streaks, 4, axis=1)[:, :w, :]
    top_fade = np.clip(1.0 - ny * 1.4, 0.0, 1.0)[..., None]
    arr += grain + col_streaks * top_fade

    # Edge wear vignette
    edge_d = np.minimum(np.minimum(nx * 14.0, (1.0 - nx) * 14.0), np.minimum(ny * 5.0, (1.0 - ny) * 5.0))
    vig = np.clip(edge_d, 0.0, 1.0)[..., None]
    arr *= (0.86 + 0.14 * vig)

    # Sparse tiny rust/scuff specks near border
    rust_prob = ((1.0 - vig[..., 0]) ** 2) * 0.04
    rust_mask = (rng.random((h, w)) < rust_prob).astype(np.float32)[..., None]
    rust_col = np.array([0.32, 0.18, 0.10], dtype=np.float32)[None, None, :]
    arr = arr * (1.0 - rust_mask * 0.65) + rust_col * (rust_mask * 0.65)

    out = Image.fromarray((np.clip(arr, 0.0, 1.0) * 255.0).astype(np.uint8), "RGB")
    draw = ImageDraw.Draw(out)
    r_col = (58, 56, 52) if dark_rivets else (165, 168, 170)
    r_hi = (105, 102, 96) if dark_rivets else (210, 212, 215)
    pad_x = max(10, h // 12)
    pad_y = max(10, h // 12)
    rr = max(3, h // 32)
    for rx in (pad_x, w - pad_x):
        for ry in (pad_y, h - pad_y):
            draw.ellipse((rx - rr, ry - rr, rx + rr, ry + rr), fill=r_col, outline=(32, 32, 32))
            draw.ellipse((rx - rr // 2, ry - rr // 2, rx, ry), fill=r_hi)
    return out


def _draw_biohazard_icon(draw: ImageDraw.ImageDraw, cx: float, cy: float, r: float, color, bg_color):
    """Draws a crisp recognizable biohazard trefoil emblem."""
    for i in range(3):
        ang = math.radians(-90 + i * 120)
        ox = cx + math.cos(ang) * r * 0.48
        oy = cy + math.sin(ang) * r * 0.48
        rr = r * 0.48
        draw.ellipse((ox - rr, oy - rr, ox + rr, oy + rr), fill=color)
        ix = cx + math.cos(ang) * r * 0.62
        iy = cy + math.sin(ang) * r * 0.62
        ir = r * 0.34
        draw.ellipse((ix - ir, iy - ir, ix + ir, iy + ir), fill=bg_color)
    draw.ellipse((cx - r * 0.30, cy - r * 0.30, cx + r * 0.30, cy + r * 0.30), outline=color, width=max(2, int(r * 0.12)))
    draw.ellipse((cx - r * 0.15, cy - r * 0.15, cx + r * 0.15, cy + r * 0.15), fill=bg_color)


def _draw_hazard_sign(filename: str, title: str, subtitle: str, seed: int,
                      bg=(218, 174, 42), stripe=(28, 30, 32), biohazard: bool = False,
                      size=(512, 128)):
    w, h = size
    img = Image.new("RGB", (w, h), bg)
    draw = ImageDraw.Draw(img)

    # Diagonal hazard stripes top & bottom
    band_h = max(14, h // 7)
    sw = max(14, band_h)
    for x in range(-h, w + h, sw * 2):
        draw.polygon([(x, 0), (x + sw, 0), (x + sw - band_h, band_h), (x - band_h, band_h)], fill=stripe)
        draw.polygon([(x, h - band_h), (x + sw, h - band_h), (x + sw - band_h, h), (x - band_h, h)], fill=stripe)

    left_pad = 22
    if biohazard:
        _draw_biohazard_icon(draw, 58, h * 0.5, min(34, h * 0.27), stripe, bg)
        left_pad = 108

    avail_w = w - left_pad - 18
    f_t, tw, th, bx, by = _fit_font(draw, title, FONT_STENCIL, avail_w, int(h * 0.34), 40)
    f_s, sw_t, sh_t, sbx, sby = _fit_font(draw, subtitle, FONT_DIN, avail_w, int(h * 0.20), 20)

    total_h = th + 8 + sh_t
    y0 = (h - total_h) // 2
    tx = left_pad + (avail_w - tw) // 2 - bx
    sx = left_pad + (avail_w - sw_t) // 2 - sbx
    draw.text((tx, y0 - by), title, fill=stripe, font=f_t)
    draw.text((sx, y0 + th + 8 - sby), subtitle, fill=stripe, font=f_s)

    img = _add_weathering_and_rivets(img, seed, dark_rivets=True)
    img.save(os.path.join(OUT_DIR, filename))
    print(f"Generated {filename} ({w}x{h})")


def _draw_enamel_sign(filename: str, title: str, subtitle: str, seed: int,
                      bg=(34, 46, 56), frame=(216, 208, 184), accent=(198, 166, 84),
                      text_col=(232, 226, 208), sub_col=(214, 178, 92),
                      size=(512, 128), cross_color=None):
    w, h = size
    img = Image.new("RGB", (w, h), bg)
    draw = ImageDraw.Draw(img)

    # Outer enamel border + inner pinstripe
    draw.rectangle((3, 3, w - 4, h - 4), outline=frame, width=3)
    draw.rectangle((9, 9, w - 10, h - 10), outline=accent, width=2)

    left_pad = 22
    if cross_color is not None:
        cx, cy = 54, h // 2
        arm, thick = int(h * 0.25), int(h * 0.11)
        draw.rectangle((cx - thick, cy - arm, cx + thick, cy + arm), fill=cross_color)
        draw.rectangle((cx - arm, cy - thick, cx + arm, cy + thick), fill=cross_color)
        left_pad = 96

    avail_w = w - left_pad - 20
    f_t, tw, th, bx, by = _fit_font(draw, title, FONT_DIN, avail_w, int(h * 0.36), 44)
    f_s, sw_t, sh_t, sbx, sby = _fit_font(draw, subtitle, FONT_DIN, avail_w, int(h * 0.20), 20)

    total_h = th + 12 + sh_t
    y0 = (h - total_h) // 2
    tx = left_pad + (avail_w - tw) // 2 - bx
    sx = left_pad + (avail_w - sw_t) // 2 - sbx
    draw.text((tx, y0 - by), title, fill=text_col, font=f_t)
    line_y = y0 + th + 6
    draw.line((left_pad + avail_w * 0.14, line_y, left_pad + avail_w * 0.86, line_y), fill=accent, width=2)
    draw.text((sx, y0 + th + 12 - sby), subtitle, fill=sub_col, font=f_s)

    img = _add_weathering_and_rivets(img, seed, dark_rivets=False)
    img.save(os.path.join(OUT_DIR, filename))
    print(f"Generated {filename} ({w}x{h})")


def _draw_generic_apotheke(filename: str, seed: int, size=(512, 128)):
    """Generic German APOTHEKE sign (NO 'Linden', NO 'Sektor 01') for Markt- & Klinik-Apotheke!"""
    w, h = size
    bg = (42, 46, 49)
    img = Image.new("RGB", (w, h), bg)
    draw = ImageDraw.Draw(img)
    draw.rectangle((2, 2, w - 3, h - 3), outline=(92, 96, 100), width=3)

    # White square badge with iconic red German Apotheken-A on left
    bx0, by0, bsz = 26, 18, h - 36
    draw.rounded_rectangle((bx0, by0, bx0 + bsz, by0 + bsz), radius=8, fill=(232, 228, 218))
    red = (182, 34, 30)
    cx = bx0 + bsz * 0.50
    top_y = by0 + bsz * 0.12
    bot_y = by0 + bsz * 0.86
    # Stylized bold gothic-inspired 'A'
    draw.polygon([
        (cx - bsz * 0.08, top_y),
        (cx + bsz * 0.10, top_y),
        (cx + bsz * 0.34, bot_y),
        (cx + bsz * 0.18, bot_y),
        (cx + bsz * 0.01, by0 + bsz * 0.38),
        (cx - bsz * 0.18, bot_y),
        (cx - bsz * 0.34, bot_y),
    ], fill=red)
    draw.rectangle((cx - bsz * 0.24, by0 + bsz * 0.56, cx + bsz * 0.20, by0 + bsz * 0.69), fill=red)
    # Minimal white chalice dot inside
    draw.ellipse((cx - 7, by0 + bsz * 0.44, cx + 7, by0 + bsz * 0.58), fill=(232, 228, 218))

    left_pad = bx0 + bsz + 24
    avail_w = w - left_pad - 20
    f_t, tw, th, tbx, tby = _fit_font(draw, "APOTHEKE", FONT_DIN, avail_w, int(h * 0.44), 56)
    f_s, sw_t, sh_t, sbx, sby = _fit_font(draw, "NOTDIENST · REZEPTUR", FONT_DIN, avail_w, int(h * 0.22), 21)
    total_h = th + 8 + sh_t
    y0 = (h - total_h) // 2
    tx = left_pad + (avail_w - tw) // 2 - tbx
    sx = left_pad + (avail_w - sw_t) // 2 - sbx
    draw.text((tx, y0 - tby), "APOTHEKE", fill=(234, 230, 220), font=f_t)
    draw.text((sx, y0 + th + 8 - sby), "NOTDIENST · REZEPTUR", fill=(208, 168, 66), font=f_s)

    img = _add_weathering_and_rivets(img, seed, dark_rivets=False)
    img.save(os.path.join(OUT_DIR, filename))
    print(f"Generated {filename} ({w}x{h})")


def main():
    os.makedirs(OUT_DIR, exist_ok=True)

    # 1. Generic Pharmacy (Markt-Apotheke S02, Klinik-Apotheke S04) — NEVER "Linden-Apotheke"!
    _draw_generic_apotheke("T_Sign_Apotheke_Generic.png", seed=19601)

    # 2. Neutral Quarantine fallback (used if any unmapped mesh ever needs a quarantine board without wrong Sektor 01!)
    _draw_hazard_sign("T_Sign_Quarantine_Neutral.png", "SPERRZONE", "EVAKUIERUNG · EXFIL", seed=19602, biohazard=True)

    # 3. Exfil Tunnel Portal signs — exact Sector & Exfil Name for ALL 6 Maps!
    exfil_signs = [
        ("T_Sign_Exfil_S01_Nordpark.png",      "NORDPARK-TUNNEL",    "SEKTOR 01 · AUSGANG NORD",    19611),
        ("T_Sign_Exfil_S01_Ostbruecke.png",    "GEWERBE-OSTTUNNEL",  "SEKTOR 01 · AUSGANG OST",     19612),
        ("T_Sign_Exfil_S02_West.png",          "WESTTUNNEL SCHULRING", "SEKTOR 02 · AUSGANG WEST",  19613),
        ("T_Sign_Exfil_S02_Nordwall.png",      "NORDWALL-TUNNEL",    "SEKTOR 02 · AUSGANG NORD",    19614),
        ("T_Sign_Exfil_S03_UferSued.png",      "UFERPFAD SÜD",       "SEKTOR 03 · AUSGANG SÜD",     19615),
        ("T_Sign_Exfil_S03_NordSteg.png",      "OSTUFER-STEG NORD",  "SEKTOR 03 · AUSGANG NORDOST", 19616),
        ("T_Sign_Exfil_S04_Sued.png",          "KLINIKRING SÜD",     "SEKTOR 04 · AUSGANG SÜD",     19617),
        ("T_Sign_Exfil_S04_Nordost.png",       "LOGISTIK-NORDOST",   "SEKTOR 04 · AUSGANG NORDOST", 19618),
        ("T_Sign_Exfil_S05_RangierOst.png",    "RANGIERGLEIS OST",   "SEKTOR 05 · AUSGANG OST",     19619),
        ("T_Sign_Exfil_S05_NordAusfahrt.png",  "NORD-DEPOT AUSFAHRT", "SEKTOR 05 · AUSGANG NORD",   19620),
        ("T_Sign_Exfil_S06_B54.png",           "FERNSTRASSE B54",    "SEKTOR 06 · AUSGANG OST",     19621),
        ("T_Sign_Exfil_S06_NordWerk.png",      "NORD-WERKSEINFAHRT", "SEKTOR 06 · AUSGANG NORD",    19622),
    ]
    for fn, title, sub, sd in exfil_signs:
        _draw_hazard_sign(fn, title, sub, seed=sd, bg=(214, 170, 38), biohazard=True)

    # 4. Sector-specific POI / Landmark signs replacing ALL wrong Mat_SignQuarantine ("SEKTOR 01")!
    # Sector 02 Altstadt
    _draw_enamel_sign("T_Sign_S02_Nordtor.png", "NORDTOR-WACHE", "ALTSTADT · SEKTOR 02", 19631,
                      bg=(44, 52, 58), accent=(196, 168, 92))
    # Sector 03 Klärwerk
    _draw_enamel_sign("T_Sign_S03_Klaerwerk.png", "KLÄRWERK & LABOR", "BETRIEBSGEBÄUDE · SEKTOR 03", 19632,
                      bg=(34, 56, 72), accent=(196, 168, 72))
    _draw_enamel_sign("T_Sign_S03_Schleuse.png", "SCHLEUSENHAUS", "BRÜCKEN-KONTROLLE · SEKTOR 03", 19633,
                      bg=(36, 52, 62), accent=(182, 164, 92))
    _draw_hazard_sign("T_Sign_S03_Sperrlinie.png", "SPERRLINIE OSTUFER", "SEKTOR 03 · ZUTRITT VERBOTEN", 19634, biohazard=False)
    _draw_enamel_sign("T_Sign_S03_Becken.png", "KLÄRBECKEN-BETRIEB", "ANLAGE 01 · SEKTOR 03", 19635,
                      bg=(38, 54, 66), accent=(170, 186, 194))
    # Sector 04 Klinik
    _draw_enamel_sign("T_Sign_S04_Pathologie.png", "PATHOLOGIE · LABOR", "ISOLATIONSBEREICH · SEKTOR 04", 19636,
                      bg=(40, 48, 54), accent=(192, 64, 56), cross_color=(198, 48, 44))
    _draw_enamel_sign("T_Sign_S04_Energie.png", "TECHNIKZENTRALE", "NOTSTROM & KESSEL · SEKTOR 04", 19637,
                      bg=(52, 56, 58), accent=(206, 166, 48))
    _draw_hazard_sign("T_Sign_S04_Helipad.png", "HUBSCHRAUBERLANDEPLATZ", "KLINIK · SEKTOR 04", 19638, biohazard=False)
    # Sector 05 Bahnhof
    _draw_hazard_sign("T_Sign_S05_Checkpoint.png", "MILITÄR-CHECKPOINT", "SEKTOR 05 · AUSWEISKONTROLLE", 19639, biohazard=False)
    _draw_enamel_sign("T_Sign_S05_Rangierhalle.png", "RANGIER- & VERLADEHALLE", "GÜTERBAHNHOF · SEKTOR 05", 19640,
                      bg=(38, 46, 58), accent=(206, 174, 72))
    _draw_hazard_sign("T_Sign_S05_B54.png", "BAHNÜBERGANG B54", "SEKTOR 05 · VORSICHT", 19641, biohazard=False)

    print(f"Done — all signage PNGs generated in {OUT_DIR}")


if __name__ == "__main__":
    main()
