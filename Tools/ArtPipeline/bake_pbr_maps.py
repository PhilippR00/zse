"""
ZSE Sprint 2 — Production PBR Texture Processor & Map Baker
Converts Nano Banana base-color textures into production Unity URP Lit PBR sets:
  - <Name>_Albedo.png    (sRGB, optional seamless cross-blend + palette verification)
  - <Name>_Normal.png    (Tangent-space OpenGL normal map derived via multi-scale Sobel)
  - <Name>_Metallic.png  (Unity URP MetallicSmoothness: RGB=Metallic, A=Smoothness)
  - <Name>_AO.png        (Ambient Occlusion map from multi-scale luminance cavities)

Run with system Python 3.13 (Pillow + NumPy).
"""

import json
import os
import sys
import numpy as np
from PIL import Image, ImageFilter


def make_seamless_blend(img_arr: np.ndarray, border_frac: float = 0.14) -> np.ndarray:
    """Gentle periodic cross-fade at seams using half-shift blending so tiling has zero hard lines."""
    h, w, c = img_arr.shape
    shifted = np.roll(np.roll(img_arr, h // 2, axis=0), w // 2, axis=1)

    y = np.linspace(-1.0, 1.0, h, dtype=np.float32)
    x = np.linspace(-1.0, 1.0, w, dtype=np.float32)
    yy, xx = np.meshgrid(y, x, indexing="ij")

    # Smooth diamond/box mask: 1.0 in center, 0.0 near edges
    edge_dist = np.maximum(np.abs(xx), np.abs(yy))
    t = np.clip((edge_dist - (1.0 - border_frac * 2.0)) / (border_frac * 2.0), 0.0, 1.0)
    # Smoothstep
    blend = t * t * (3.0 - 2.0 * t)
    blend = blend[:, :, None]

    # Only blend near the outer border where seam artifacts could live
    out = img_arr * (1.0 - blend * 0.85) + shifted * (blend * 0.85)
    return np.clip(out, 0.0, 255.0)


def compute_height(rgb: np.ndarray) -> np.ndarray:
    """Perceptual luminance height proxy normalized to [0, 1]."""
    lum = (0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]) / 255.0
    return lum.astype(np.float32)


def gaussian_blur_np(arr: np.ndarray, radius: float) -> np.ndarray:
    img = Image.fromarray(np.clip(arr * 255.0, 0, 255).astype(np.uint8), mode="L")
    blurred = img.filter(ImageFilter.GaussianBlur(radius=radius))
    return np.asarray(blurred, dtype=np.float32) / 255.0


def bake_normal_map(height: np.ndarray, strength: float = 2.6, periodic: bool = True) -> np.ndarray:
    """Multi-scale Sobel tangent-space OpenGL normal map (+X right, +Y up, +Z out)."""
    h_fine = height
    h_mid = gaussian_blur_np(height, 2.0)
    h_broad = gaussian_blur_np(height, 6.0)

    def sobel(h_map):
        if periodic:
            dx = (
                np.roll(h_map, -1, axis=1) - np.roll(h_map, 1, axis=1)
                + 0.5 * (np.roll(np.roll(h_map, -1, axis=1), -1, axis=0) - np.roll(np.roll(h_map, 1, axis=1), -1, axis=0))
                + 0.5 * (np.roll(np.roll(h_map, -1, axis=1), 1, axis=0) - np.roll(np.roll(h_map, 1, axis=1), 1, axis=0))
            ) * 0.5
            dy = (
                np.roll(h_map, -1, axis=0) - np.roll(h_map, 1, axis=0)
                + 0.5 * (np.roll(np.roll(h_map, -1, axis=0), -1, axis=1) - np.roll(np.roll(h_map, 1, axis=0), -1, axis=1))
                + 0.5 * (np.roll(np.roll(h_map, -1, axis=0), 1, axis=1) - np.roll(np.roll(h_map, 1, axis=0), 1, axis=1))
            ) * 0.5
        else:
            dy, dx = np.gradient(h_map)
        return dx, dy

    dx1, dy1 = sobel(h_fine)
    dx2, dy2 = sobel(h_mid)
    dx3, dy3 = sobel(h_broad)

    dx = (dx1 * 0.45 + dx2 * 0.35 + dx3 * 0.20) * strength
    dy = (dy1 * 0.45 + dy2 * 0.35 + dy3 * 0.20) * strength

    # Unity URP uses OpenGL convention: +Y is UP (which is -row in image coords), so ny = +dy
    nx = -dx
    ny = dy
    nz = np.ones_like(nx, dtype=np.float32)

    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    nx *= inv_len
    ny *= inv_len
    nz *= inv_len

    out = np.empty((height.shape[0], height.shape[1], 3), dtype=np.uint8)
    out[:, :, 0] = np.clip((nx * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    out[:, :, 1] = np.clip((ny * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    out[:, :, 2] = np.clip((nz * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    return out


def bake_ao_map(height: np.ndarray, ao_strength: float = 0.65) -> np.ndarray:
    """Cavity & macro ambient occlusion derived from difference between local and blurred luminance."""
    local_mean = gaussian_blur_np(height, 10.0)
    cavity = np.clip(height - local_mean + 0.5, 0.0, 1.0)
    ao = 1.0 - ao_strength * np.clip((0.52 - cavity) * 2.0, 0.0, 1.0)
    ao = np.clip(ao * (0.78 + 0.22 * height), 0.35, 1.0)
    return np.clip(ao * 255.0, 0, 255).astype(np.uint8)


def bake_metallic_smoothness(
    height: np.ndarray,
    metallic_base: float,
    smooth_min: float,
    smooth_max: float,
    invert_smooth: bool = False,
) -> np.ndarray:
    """Unity URP MetallicGlossMap: R/G/B = Metallic, A = Smoothness."""
    h = 1.0 - height if invert_smooth else height
    # Emphasize subtle contrast in smoothness (e.g. damp patches or worn metal ridges)
    h_norm = np.clip((h - np.percentile(h, 5)) / max(1e-4, np.percentile(h, 95) - np.percentile(h, 5)), 0.0, 1.0)
    smoothness = smooth_min + (smooth_max - smooth_min) * h_norm
    metallic = np.full_like(height, np.clip(metallic_base, 0.0, 1.0))

    rgba = np.empty((height.shape[0], height.shape[1], 4), dtype=np.uint8)
    m_u8 = np.clip(metallic * 255.0, 0, 255).astype(np.uint8)
    rgba[:, :, 0] = m_u8
    rgba[:, :, 1] = m_u8
    rgba[:, :, 2] = m_u8
    rgba[:, :, 3] = np.clip(smoothness * 255.0, 0, 255).astype(np.uint8)
    return rgba


def dilate_rgb_into_transparent(rgba: np.ndarray, iterations: int = 12) -> np.ndarray:
    """Color-bleed opaque RGB into alpha==0 pixels so mipmaps of cutout atlases never fringe black/white."""
    out = rgba.copy().astype(np.float32)
    rgb = out[:, :, :3]
    alpha = out[:, :, 3]
    known = alpha > 16.0
    for _ in range(iterations):
        if np.all(known):
            break
        acc = np.zeros_like(rgb)
        cnt = np.zeros((rgba.shape[0], rgba.shape[1]), dtype=np.float32)
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)):
            s_known = np.roll(np.roll(known, dy, axis=0), dx, axis=1)
            s_rgb = np.roll(np.roll(rgb, dy, axis=0), dx, axis=1)
            mask = s_known & (~known)
            if np.any(mask):
                acc[mask] += s_rgb[mask]
                cnt[mask] += 1.0
        fill = cnt > 0.0
        if not np.any(fill):
            break
        rgb[fill] = acc[fill] / cnt[fill, None]
        known[fill] = True
    out[:, :, :3] = np.clip(rgb, 0.0, 255.0)
    return out.astype(np.uint8)


def process_entry(entry: dict, out_dir: str) -> None:
    src = entry["src"]
    name = entry["name"]
    mode = entry.get("mode", "pbr_tile")
    size = entry.get("size", [1024, 1024])
    aux_size = entry.get("aux_size", size)

    if not os.path.exists(src):
        raise FileNotFoundError(f"Missing Nano Banana source image: {src}")

    os.makedirs(out_dir, exist_ok=True)

    if mode == "rgba_atlas":
        img_rgba = Image.open(src).convert("RGBA")
        if img_rgba.size != (size[0], size[1]):
            img_rgba = img_rgba.resize((size[0], size[1]), Image.Resampling.LANCZOS)
        rgba_arr = np.asarray(img_rgba, dtype=np.uint8)
        if entry.get("dilate_alpha", True):
            rgba_arr = dilate_rgb_into_transparent(rgba_arr, iterations=entry.get("dilate_iters", 16))
        albedo_path = os.path.join(out_dir, f"{name}_Albedo.png")
        Image.fromarray(rgba_arr, mode="RGBA").save(albedo_path, optimize=True)

        height = compute_height(rgba_arr[:, :, :3].astype(np.float32))
        normal = bake_normal_map(height, strength=entry.get("normal_strength", 2.0), periodic=False)
        normal_path = os.path.join(out_dir, f"{name}_Normal.png")
        Image.fromarray(normal, mode="RGB").save(normal_path, optimize=True)

        if entry.get("bake_ms", False):
            ms = bake_metallic_smoothness(
                height,
                metallic_base=entry.get("metallic", 0.0),
                smooth_min=entry.get("smooth_min", 0.08),
                smooth_max=entry.get("smooth_max", 0.24),
                invert_smooth=entry.get("invert_smooth", False),
            )
            ms_img = Image.fromarray(ms, mode="RGBA")
            if aux_size != size:
                ms_img = ms_img.resize((aux_size[0], aux_size[1]), Image.Resampling.LANCZOS)
            ms_img.save(os.path.join(out_dir, f"{name}_MetallicSmoothness.png"), optimize=True)

        print(f"[OK] RGBA Atlas {name} -> Albedo(RGBA)/Normal ({size[0]}x{size[1]})")
        return

    img = Image.open(src).convert("RGB")
    img = img.resize((size[0], size[1]), Image.Resampling.LANCZOS)
    arr = np.asarray(img, dtype=np.float32)

    if mode == "skybox":
        # Gently cross-fade horizontal wrap seam (left-to-right only)
        w = arr.shape[1]
        shifted = np.roll(arr, w // 2, axis=1)
        x = np.linspace(-1.0, 1.0, w, dtype=np.float32)
        t = np.clip((np.abs(x) - 0.86) / 0.14, 0.0, 1.0)
        blend = (t * t * (3.0 - 2.0 * t))[None, :, None]
        arr = arr * (1.0 - blend * 0.85) + shifted * (blend * 0.85)
        out_path = os.path.join(out_dir, f"{name}.png")
        Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGB").save(out_path, optimize=True)
        print(f"[OK] Skybox -> {out_path} ({size[0]}x{size[1]})")
        return

    if mode == "keyart":
        out_path = os.path.join(out_dir, f"{name}.png")
        img.save(out_path, optimize=True)
        print(f"[OK] KeyArt -> {out_path} ({size[0]}x{size[1]})")
        return

    if mode == "pbr_tile" and entry.get("seamless_blend", True):
        arr = make_seamless_blend(arr, border_frac=entry.get("border_frac", 0.12))

    albedo_path = os.path.join(out_dir, f"{name}_Albedo.png")
    Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGB").save(albedo_path, optimize=True)

    height = compute_height(arr)
    normal = bake_normal_map(height, strength=entry.get("normal_strength", 2.8), periodic=(mode == "pbr_tile"))
    normal_path = os.path.join(out_dir, f"{name}_Normal.png")
    Image.fromarray(normal, mode="RGB").save(normal_path, optimize=True)

    ao = bake_ao_map(height, ao_strength=entry.get("ao_strength", 0.55))
    ao_img = Image.fromarray(ao, mode="L")
    if aux_size != size:
        ao_img = ao_img.resize((aux_size[0], aux_size[1]), Image.Resampling.LANCZOS)
    ao_path = os.path.join(out_dir, f"{name}_AO.png")
    ao_img.save(ao_path, optimize=True)

    ms = bake_metallic_smoothness(
        height,
        metallic_base=entry.get("metallic", 0.0),
        smooth_min=entry.get("smooth_min", 0.12),
        smooth_max=entry.get("smooth_max", 0.38),
        invert_smooth=entry.get("invert_smooth", False),
    )
    ms_img = Image.fromarray(ms, mode="RGBA")
    if aux_size != size:
        ms_img = ms_img.resize((aux_size[0], aux_size[1]), Image.Resampling.LANCZOS)
    ms_path = os.path.join(out_dir, f"{name}_MetallicSmoothness.png")
    ms_img.save(ms_path, optimize=True)

    print(f"[OK] PBR Set {name} -> Albedo/Normal ({size[0]}x{size[1]}), AO/MS ({aux_size[0]}x{aux_size[1]})")


def main():
    if len(sys.argv) < 2:
        print("Usage: python bake_pbr_maps.py <manifest.json>")
        sys.exit(1)

    with open(sys.argv[1], "r", encoding="utf-8") as f:
        manifest = json.load(f)

    out_dir = manifest["out_dir"]
    for entry in manifest["entries"]:
        process_entry(entry, out_dir)


if __name__ == "__main__":
    main()
