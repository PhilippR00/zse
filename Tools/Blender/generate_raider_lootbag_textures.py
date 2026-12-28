"""
Deterministic PBR texture & material generator for Prop_Raider_LootBag (Issue #204).
Generates a 1024x1024 2x2 padded PBR atlas (zero FBX exports — single-owner compliant):
  - T_Prop_Raider_LootBag_Albedo.png             (sRGB RGB)
  - T_Prop_Raider_LootBag_Normal.png             (Linear OpenGL tangent-space RGB)
  - T_Prop_Raider_LootBag_MetallicSmoothness.png (Linear RGBA: R=Metallic, G=AO, B=0, A=Smoothness)
  - Mat_Prop_Raider_LootBag.mat                  (URP Lit, _BaseColor white * _BaseMap atlas)

2x2 Atlas layout (Blender UV origin = bottom-left):
  - Top-Left     (col=0, row=1 | U 0.0..0.5, V 0.5..1.0): Tactical olive/khaki waxed canvas
  - Top-Right    (col=1, row=1 | U 0.5..1.0, V 0.5..1.0): Heavy charcoal nylon webbing / rubber pad
  - Bottom-Left  (col=0, row=0 | U 0.0..0.5, V 0.0..0.5): Brushed gunmetal / zinc buckles & zip pull
  - Bottom-Right (col=1, row=0 | U 0.5..1.0, V 0.0..0.5): Weathered quarantine amber loot tag / patch
"""

from __future__ import annotations

import math
import os
import uuid
import numpy as np
from PIL import Image

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
TEX_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "Props")
MAT_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Materials")

PREFIX = "T_Prop_Raider_LootBag"
MAT_NAME = "Mat_Prop_Raider_LootBag"
URP_LIT_SHADER_GUID = "933532a4fcc9baf4fa0491de14d08ed7"
URP_ASSET_VERSION_SCRIPT_GUID = "d0353a89b1f911e48b9e16bdc9f2e058"

ATLAS_RES = 1024
TILE_RES = ATLAS_RES // 2
SEED = 20401


def _asset_guid(rel_path: str) -> str:
    return uuid.uuid5(uuid.NAMESPACE_URL, f"zse://asset/{rel_path}").hex


def _smoothstep(edge0: float, edge1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - edge0) / max(edge1 - edge0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _tileable_value_noise(res: int, cells: int, rng: np.random.Generator, cells_y: int | None = None) -> np.ndarray:
    cx = max(2, int(cells))
    cy = max(2, int(cells_y if cells_y is not None else cells))
    grid = rng.random((cy, cx), dtype=np.float32)

    xs = np.linspace(0.0, float(cx), res, endpoint=False, dtype=np.float32)
    ys = np.linspace(0.0, float(cy), res, endpoint=False, dtype=np.float32)
    x0 = np.floor(xs).astype(np.int32) % cx
    y0 = np.floor(ys).astype(np.int32) % cy
    x1 = (x0 + 1) % cx
    y1 = (y0 + 1) % cy
    fx = xs - np.floor(xs)
    fy = ys - np.floor(ys)
    ux = fx * fx * (3.0 - 2.0 * fx)
    uy = fy * fy * (3.0 - 2.0 * fy)

    a = grid[np.ix_(y0, x0)]
    b = grid[np.ix_(y0, x1)]
    c = grid[np.ix_(y1, x0)]
    d = grid[np.ix_(y1, x1)]
    top = a * (1.0 - ux[None, :]) + b * ux[None, :]
    bot = c * (1.0 - ux[None, :]) + d * ux[None, :]
    return top * (1.0 - uy[:, None]) + bot * uy[:, None]


def _fbm(res: int, base_cells: int, octaves: int, seed: int, stretch_x: float = 1.0, stretch_y: float = 1.0) -> np.ndarray:
    rng = np.random.default_rng(seed)
    acc = np.zeros((res, res), dtype=np.float32)
    amp = 1.0
    norm = 0.0
    for i in range(octaves):
        freq = 2 ** i
        cx = max(2, int(round(base_cells * freq * stretch_x)))
        cy = max(2, int(round(base_cells * freq * stretch_y)))
        acc += amp * _tileable_value_noise(res, cx, rng, cells_y=cy)
        norm += amp
        amp *= 0.5
    return acc / max(norm, 1e-6)


def _height_to_normal(height: np.ndarray, strength: float) -> np.ndarray:
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nx = -dx
    ny = dy  # OpenGL tangent-space (+Y up)
    nz = np.ones_like(height, dtype=np.float32)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    rgb = np.stack([nx * inv_len * 0.5 + 0.5, ny * inv_len * 0.5 + 0.5, nz * inv_len * 0.5 + 0.5], axis=-1)
    return np.clip(rgb, 0.0, 1.0)


def _lerp_rgb(c0: tuple[float, float, float], c1: tuple[float, float, float], t: np.ndarray) -> np.ndarray:
    tt = np.clip(t, 0.0, 1.0)[:, :, None]
    a = np.array(c0, dtype=np.float32)[None, None, :]
    b = np.array(c1, dtype=np.float32)[None, None, :]
    return a * (1.0 - tt) + b * tt


def _make_canvas_tile(res: int) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """Tactical weathered olive/khaki waxed cotton duck canvas with subtle stitching & dirt wear."""
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) / float(res)
    n_lo = _fbm(res, 4, 4, SEED + 11)
    n_md = _fbm(res, 14, 4, SEED + 23)
    n_hi = _fbm(res, 40, 3, SEED + 37)
    crease = _fbm(res, 7, 3, SEED + 53, stretch_x=0.75, stretch_y=1.6)

    # Woven heavy canvas basket weave (warp & weft alternating over-under relief)
    freq = 86.0 * 2.0 * math.pi
    warp_phase = xx * freq
    weft_phase = yy * freq
    warp = 0.5 + 0.5 * np.sin(warp_phase)
    weft = 0.5 + 0.5 * np.sin(weft_phase)
    checker = (np.floor(xx * 86.0) + np.floor(yy * 86.0)) % 2.0
    weave = np.where(checker > 0.5, warp * 0.72 + weft * 0.28, weft * 0.72 + warp * 0.28).astype(np.float32)
    weave_slub = weave * (0.78 + 0.35 * n_hi)

    # Rich muted tactical olive-khaki (never washed out or white!)
    base = _lerp_rgb((0.28, 0.275, 0.195), (0.415, 0.398, 0.292), n_lo * 0.58 + n_md * 0.26 + weave_slub * 0.16)

    # Subtle fabric fold shading & light waxed abrasion on high spots
    worn = _smoothstep(0.58, 0.88, crease * 0.65 + n_md * 0.35)
    base = base * (1.0 - worn[:, :, None] * 0.22) + np.array([0.46, 0.435, 0.33], dtype=np.float32) * (worn[:, :, None] * 0.22)

    # Darkened dirt / field grime mottling (uniformly distributed so box-UV faces stay seamless)
    grime = _smoothstep(0.50, 0.84, _fbm(res, 6, 4, SEED + 71)) * 0.32
    base = base * (1.0 - grime[:, :, None]) + np.array([0.135, 0.122, 0.095], dtype=np.float32) * grime[:, :, None]

    # Fine weave relief + subtle crease height (no misplaced square stitch box across curved duffel faces)
    height = 0.46 + (weave_slub - 0.5) * 0.38 + (crease - 0.5) * 0.18
    ao = np.clip(0.76 + 0.18 * weave_slub - 0.14 * grime, 0.45, 1.0)
    met = np.zeros((res, res), dtype=np.float32)
    smooth = np.clip(0.11 + 0.07 * weave_slub + 0.08 * worn - 0.05 * grime, 0.07, 0.26)
    return base, height, met, ao, smooth


def _make_webbing_tile(res: int) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """Heavy dark charcoal ballistic nylon webbing & rubberized base pad."""
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) / float(res)
    n_lo = _fbm(res, 5, 4, SEED + 101)
    n_hi = _fbm(res, 38, 3, SEED + 127)

    # Tight ribbed nylon weave
    rib_y = 0.5 + 0.5 * np.sin(yy * 96.0 * 2.0 * math.pi)
    rib_x = 0.5 + 0.5 * np.sin(xx * 48.0 * 2.0 * math.pi + np.floor(yy * 96.0) * math.pi)
    rib = (rib_y * 0.68 + rib_x * 0.32).astype(np.float32)

    base = _lerp_rgb((0.11, 0.118, 0.128), (0.195, 0.205, 0.218), n_lo * 0.45 + rib * 0.35 + n_hi * 0.20)
    # Faint dusty scuffing along ridges
    dust = _smoothstep(0.60, 0.90, _fbm(res, 8, 3, SEED + 149)) * 0.24
    base = base * (1.0 - dust[:, :, None]) + np.array([0.28, 0.265, 0.225], dtype=np.float32) * dust[:, :, None]

    height = 0.48 + (rib - 0.5) * 0.42 + (n_hi - 0.5) * 0.10
    ao = np.clip(0.76 + 0.20 * rib - 0.08 * dust, 0.45, 1.0)
    met = np.full((res, res), 0.04, dtype=np.float32)
    smooth = np.clip(0.22 + 0.10 * rib - 0.08 * dust, 0.14, 0.36)
    return base, height, met, ao, smooth


def _make_metal_tile(res: int) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """Brushed dark gunmetal / anodized zinc hardware (buckles, zip pulls, cord eyelet)."""
    n_lo = _fbm(res, 5, 3, SEED + 211)
    brush = _fbm(res, 6, 4, SEED + 223, stretch_x=0.35, stretch_y=5.5)
    scratch = _smoothstep(0.74, 0.95, _fbm(res, 10, 3, SEED + 241, stretch_x=0.25, stretch_y=6.0))

    base = _lerp_rgb((0.36, 0.385, 0.41), (0.52, 0.545, 0.575), n_lo * 0.35 + brush * 0.65)
    # Bright micro edge wear & scratches
    base = base * (1.0 - scratch[:, :, None] * 0.42) + np.array([0.74, 0.76, 0.78], dtype=np.float32) * (scratch[:, :, None] * 0.42)
    # Light oil/grime recesses
    grime = _smoothstep(0.64, 0.92, _fbm(res, 7, 3, SEED + 263)) * 0.28
    base = base * (1.0 - grime[:, :, None]) + np.array([0.16, 0.155, 0.14], dtype=np.float32) * grime[:, :, None]

    height = 0.5 + (brush - 0.5) * 0.18 + scratch * 0.08 - grime * 0.06
    ao = np.clip(0.84 - grime * 0.28 + brush * 0.10, 0.55, 1.0)
    met = np.clip(0.84 - grime * 0.30, 0.50, 0.92)
    smooth = np.clip(0.46 + 0.14 * brush + 0.10 * scratch - 0.18 * grime, 0.25, 0.68)
    return base, height, met, ao, smooth


def _make_amber_tag_tile(res: int) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """Weathered quarantine amber/ochre PVC/fabric loot tag & top ID patch."""
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32) / float(res)
    n_lo = _fbm(res, 5, 4, SEED + 307)
    n_hi = _fbm(res, 42, 3, SEED + 331)

    grain = 0.5 + 0.5 * np.sin(xx * 68.0 * 2.0 * math.pi) * np.sin(yy * 68.0 * 2.0 * math.pi)
    base = _lerp_rgb((0.68, 0.46, 0.10), (0.85, 0.63, 0.18), n_lo * 0.55 + grain * 0.25 + n_hi * 0.20)

    # Subtle weathered charcoal edge wear & fine diagonal tactical stencil marks
    grime = _smoothstep(0.56, 0.88, _fbm(res, 8, 3, SEED + 353)) * 0.26
    base = base * (1.0 - grime[:, :, None]) + np.array([0.20, 0.17, 0.11], dtype=np.float32) * grime[:, :, None]
    wear_break = _smoothstep(0.32, 0.72, n_hi)
    stripe_mask = ((yy > 0.42) & (yy < 0.46) & (xx > 0.22) & (xx < 0.78)).astype(np.float32)
    stripe_mask2 = ((yy > 0.53) & (yy < 0.565) & (xx > 0.22) & (xx < 0.58)).astype(np.float32)
    stencil = np.clip(stripe_mask + stripe_mask2, 0.0, 1.0) * (0.48 + 0.22 * wear_break)
    base = base * (1.0 - stencil[:, :, None]) + np.array([0.16, 0.145, 0.12], dtype=np.float32) * stencil[:, :, None]

    # Thin outer charcoal trim framing the tag cleanly with zero wide brown padding bands
    dist_edge = np.minimum(np.minimum(xx - 0.075, 0.925 - xx), np.minimum(yy - 0.075, 0.925 - yy))
    border = (1.0 - _smoothstep(0.015, 0.028, dist_edge)) * _smoothstep(-0.02, 0.0, dist_edge)
    border_col = np.array([0.14, 0.135, 0.12], dtype=np.float32)
    base = base * (1.0 - border[:, :, None] * 0.82) + border_col * (border[:, :, None] * 0.82)

    height = 0.5 + (grain - 0.5) * 0.22 + border * 0.14 - stencil * 0.04
    ao = np.clip(0.84 + 0.10 * grain - 0.10 * border - 0.08 * grime, 0.55, 1.0)
    met = np.full((res, res), 0.03, dtype=np.float32)
    smooth = np.clip(0.28 + 0.10 * grain - 0.10 * grime, 0.18, 0.42)
    return base, height, met, ao, smooth


def _write_texture_meta(path: str, guid: str, srgb: bool, is_normal: bool) -> None:
    tex_type = 1 if is_normal else 0
    srgb_val = 1 if srgb else 0
    meta = f"""fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: {srgb_val}
    linearTexture: {0 if srgb else 1}
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 4
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 1
  lightmap: 0
  compressionQuality: 50
  spriteMode: 0
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 100
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: 0
  spriteTessellationMethod: 0
  spriteTessellationDetail: -1
  spriteGeometrySubdivision: -1
  textureType: {tex_type}
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 1
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  - serializedVersion: 4
    buildTarget: Standalone
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 1
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    customData: []
    physicsShape: []
    bones: []
    spriteID: 
    internalID: 0
    vertices: []
    indices: []
    edges: []
    weights: []
    secondaryTextures: []
    spriteCustomMetadata:
      entries: []
    nameFileIdTable: {{}}
  mipmapLimitGroupName: 
  pSDRemoveMatte: 0
  userData: 
  assetBundleName: 
  assetBundleVariant: 
  script: {{fileID: 21037, guid: 0000000000000000e000000000000000, type: 0}}
"""
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(meta)


def _write_material_and_meta(albedo_guid: str, normal_guid: str, ms_guid: str) -> None:
    mat_path = os.path.join(MAT_DIR, f"{MAT_NAME}.mat")
    mat_meta_path = mat_path + ".meta"
    mat_guid = _asset_guid(f"Assets/_Project/Art/Materials/{MAT_NAME}.mat")

    mat_yaml = f"""%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!114 &114000000000000001
MonoBehaviour:
  m_ObjectHideFlags: 11
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: 0}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {URP_ASSET_VERSION_SCRIPT_GUID}, type: 3}}
  m_Name: 
  m_EditorClassIdentifier: Unity.RenderPipelines.Universal.Editor::UnityEditor.Rendering.Universal.AssetVersion
  version: 11
--- !u!21 &2100000
Material:
  serializedVersion: 8
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_Name: {MAT_NAME}
  m_Shader: {{fileID: 4800000, guid: {URP_LIT_SHADER_GUID}, type: 3}}
  m_Parent: {{fileID: 0}}
  m_ModifiedSerializedProperties: 0
  m_ValidKeywords:
  - _METALLICSPECGLOSSMAP
  - _NORMALMAP
  m_InvalidKeywords: []
  m_LightmapFlags: 4
  m_EnableInstancingVariants: 1
  m_DoubleSidedGI: 0
  m_CustomRenderQueue: -1
  stringTagMap:
    RenderType: Opaque
  disabledShaderPasses:
  - MOTIONVECTORS
  m_LockedProperties: 
  m_SavedProperties:
    serializedVersion: 3
    m_TexEnvs:
    - _BaseMap:
        m_Texture: {{fileID: 2800000, guid: {albedo_guid}, type: 3}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _BumpMap:
        m_Texture: {{fileID: 2800000, guid: {normal_guid}, type: 3}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _DetailAlbedoMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _DetailMask:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _DetailNormalMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _EmissionMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _MainTex:
        m_Texture: {{fileID: 2800000, guid: {albedo_guid}, type: 3}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _MetallicGlossMap:
        m_Texture: {{fileID: 2800000, guid: {ms_guid}, type: 3}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _OcclusionMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _ParallaxMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _SpecGlossMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - unity_Lightmaps:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - unity_LightmapsInd:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - unity_ShadowMasks:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    m_Ints: []
    m_Floats:
    - _AddPrecomputedVelocity: 0
    - _AlphaClip: 0
    - _AlphaToMask: 0
    - _Blend: 0
    - _BlendModePreserveSpecular: 1
    - _BumpScale: 0.9
    - _ClearCoatMask: 0
    - _ClearCoatSmoothness: 0
    - _Cull: 2
    - _Cutoff: 0.5
    - _DetailAlbedoMapScale: 1
    - _DetailNormalMapScale: 1
    - _DstBlend: 0
    - _DstBlendAlpha: 0
    - _EnvironmentReflections: 1
    - _GlossMapScale: 0
    - _Glossiness: 0
    - _GlossyReflections: 0
    - _Metallic: 1
    - _OcclusionStrength: 0.85
    - _Parallax: 0.005
    - _QueueOffset: 0
    - _ReceiveFog: 1
    - _ReceiveShadows: 1
    - _ScreenSpaceReflections: 1
    - _ScreenSpaceReflectionsContributeTransparent: 1
    - _Smoothness: 1
    - _SmoothnessTextureChannel: 0
    - _SpecularHighlights: 1
    - _SrcBlend: 1
    - _SrcBlendAlpha: 1
    - _Surface: 0
    - _WorkflowMode: 1
    - _XRMotionVectorsPass: 1
    - _ZWrite: 1
    m_Colors:
    - _BaseColor: {{r: 1, g: 1, b: 1, a: 1}}
    - _Color: {{r: 1, g: 1, b: 1, a: 1}}
    - _EmissionColor: {{r: 0, g: 0, b: 0, a: 1}}
    - _SpecColor: {{r: 0.19999996, g: 0.19999996, b: 0.19999996, a: 1}}
  m_BuildTextureStacks: []
  m_AllowLocking: 1
"""
    mat_meta = f"""fileFormatVersion: 2
guid: {mat_guid}
NativeFormatImporter:
  externalObjects: {{}}
  mainObjectFileID: 2100000
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""
    os.makedirs(MAT_DIR, exist_ok=True)
    with open(mat_path, "w", encoding="utf-8", newline="\n") as f:
        f.write(mat_yaml)
    with open(mat_meta_path, "w", encoding="utf-8", newline="\n") as f:
        f.write(mat_meta)


def generate_all() -> None:
    os.makedirs(TEX_DIR, exist_ok=True)
    albedo = np.zeros((ATLAS_RES, ATLAS_RES, 3), dtype=np.float32)
    normal = np.zeros((ATLAS_RES, ATLAS_RES, 3), dtype=np.float32)
    ms = np.zeros((ATLAS_RES, ATLAS_RES, 4), dtype=np.float32)

    # (col, img_row_top_down, generator, normal_strength)
    quads = [
        (0, 0, _make_canvas_tile, 2.8),     # Top-Left: Olive/Khaki Canvas (V 0.5..1.0)
        (1, 0, _make_webbing_tile, 3.0),    # Top-Right: Charcoal Webbing & Base (V 0.5..1.0)
        (0, 1, _make_metal_tile, 1.8),      # Bottom-Left: Brushed Gunmetal Hardware (V 0.0..0.5)
        (1, 1, _make_amber_tag_tile, 2.2),  # Bottom-Right: Quarantine Amber Tag/Patch (V 0.0..0.5)
    ]

    for col, img_row, fn, n_str in quads:
        alb_t, h_t, met_t, ao_t, sm_t = fn(TILE_RES)
        nrm_t = _height_to_normal(h_t, n_str)
        y0 = img_row * TILE_RES
        y1 = y0 + TILE_RES
        x0 = col * TILE_RES
        x1 = x0 + TILE_RES

        albedo[y0:y1, x0:x1] = np.clip(alb_t, 0.0, 1.0)
        normal[y0:y1, x0:x1] = np.clip(nrm_t, 0.0, 1.0)
        ms[y0:y1, x0:x1, 0] = np.clip(met_t, 0.0, 1.0)
        ms[y0:y1, x0:x1, 1] = np.clip(ao_t, 0.0, 1.0)
        ms[y0:y1, x0:x1, 2] = 0.0
        ms[y0:y1, x0:x1, 3] = np.clip(sm_t, 0.0, 1.0)

    alb_path = os.path.join(TEX_DIR, f"{PREFIX}_Albedo.png")
    nrm_path = os.path.join(TEX_DIR, f"{PREFIX}_Normal.png")
    ms_path = os.path.join(TEX_DIR, f"{PREFIX}_MetallicSmoothness.png")

    Image.fromarray((albedo * 255.0 + 0.5).astype(np.uint8), mode="RGB").save(alb_path)
    Image.fromarray((normal * 255.0 + 0.5).astype(np.uint8), mode="RGB").save(nrm_path)
    Image.fromarray((ms * 255.0 + 0.5).astype(np.uint8), mode="RGBA").save(ms_path)

    alb_guid = _asset_guid(f"Assets/_Project/Art/Textures/Props/{PREFIX}_Albedo.png")
    nrm_guid = _asset_guid(f"Assets/_Project/Art/Textures/Props/{PREFIX}_Normal.png")
    ms_guid = _asset_guid(f"Assets/_Project/Art/Textures/Props/{PREFIX}_MetallicSmoothness.png")

    _write_texture_meta(alb_path + ".meta", alb_guid, srgb=True, is_normal=False)
    _write_texture_meta(nrm_path + ".meta", nrm_guid, srgb=False, is_normal=True)
    _write_texture_meta(ms_path + ".meta", ms_guid, srgb=False, is_normal=False)
    _write_material_and_meta(alb_guid, nrm_guid, ms_guid)

    print(
        f"[LOOTBAG PBR] Generated {ATLAS_RES}x{ATLAS_RES} textures & {MAT_NAME}.mat\n"
        f"  Albedo mean RGB: {tuple(round(float(c), 3) for c in albedo.mean(axis=(0, 1)))}\n"
        f"  GUIDs: alb={alb_guid}, nrm={nrm_guid}, ms={ms_guid}"
    )


if __name__ == "__main__":
    generate_all()
