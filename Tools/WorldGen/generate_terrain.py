"""
ZSE WorldGen — Deterministic Terrain, Flat-Pad & Splatmap Generator
Generates Unity-ready 16-bit heightmap (.raw), normalized RGBA splatmap (.png),
and exact pad-elevation metadata (.json) from a validated world_master.json.

Coordinate Conventions (matching Unity Terrain & Texture2D):
  - World space: X in [0, worldSizeMeters] (West -> East),
                 Z in [0, worldSizeMeters] (South -> North).
  - terrain_heightmap.raw: 16-bit unsigned little-endian (<u2), shape (res, res)
    indexed as heights[iz, ix] where iz=0 is South (z=0) and ix=0 is West (x=0).
    Directly maps to Unity TerrainData.SetHeights(0, 0, heights[z, x]).
  - terrain_splatmap.png: RGBA PNG (res x res) with North at top (row 0 = z=worldSize)
    so it is both human-readable AND directly matches Unity Texture2D.GetPixel(x, y)
    where y=0 is South (bottom of PNG).
    Channels (normalized R+G+B+A = 255):
      R = Asphalt (main roads, side streets)
      G = Grass / Soil / Moss (parks, gardens, outer ground)
      B = Concrete / Sidewalk / Cobble (sidewalks, plazas, building flat-pads, alleys)
      A = Gravel / Forest Floor (footpaths, gravel shoulders, barricade zones)

Usage:
  python Tools/WorldGen/generate_terrain.py <path/to/world_master.json>
"""

import json
import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image


def _smoothstep(edge0: float, edge1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - edge0) / max(edge1 - edge0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _value_noise_2d(gx: np.ndarray, gz: np.ndarray, grid_cells: int, seed: int) -> np.ndarray:
    """Deterministic smooth 2D value noise in [-1, 1] without external noise packages."""
    rng = np.random.default_rng(seed)
    lattice = rng.uniform(-1.0, 1.0, size=(grid_cells + 2, grid_cells + 2)).astype(np.float64)

    fx = gx * grid_cells
    fz = gz * grid_cells
    ix = np.floor(fx).astype(np.int32)
    iz = np.floor(fz).astype(np.int32)
    tx = fx - ix
    tz = fz - iz

    ux = tx * tx * (3.0 - 2.0 * tx)
    uz = tz * tz * (3.0 - 2.0 * tz)

    v00 = lattice[iz, ix]
    v10 = lattice[iz, ix + 1]
    v01 = lattice[iz + 1, ix]
    v11 = lattice[iz + 1, ix + 1]

    nx0 = v00 * (1.0 - ux) + v10 * ux
    nx1 = v01 * (1.0 - ux) + v11 * ux
    return nx0 * (1.0 - uz) + nx1 * uz


def _fbm_noise(nx: np.ndarray, nz: np.ndarray, world_size: float, base_scale: float, seed: int) -> np.ndarray:
    """Multi-octave gentle Central European rolling hills noise in [-1, 1]."""
    total = np.zeros_like(nx, dtype=np.float64)
    amp = 0.55
    freq_cells = max(2, int(round(world_size / max(base_scale, 40.0))))
    norm = 0.0
    for octave in range(4):
        total += amp * _value_noise_2d(nx, nz, freq_cells, seed + octave * 7919)
        norm += amp
        amp *= 0.48
        freq_cells = min(64, freq_cells * 2)
    return total / max(norm, 1e-6)


def _dist_to_segment(px: np.ndarray, pz: np.ndarray, ax: float, az: float, bx: float, bz: float) -> np.ndarray:
    abx = bx - ax
    abz = bz - az
    ab_len_sq = abx * abx + abz * abz
    if ab_len_sq < 1e-8:
        return np.hypot(px - ax, pz - az)
    t = np.clip(((px - ax) * abx + (pz - az) * abz) / ab_len_sq, 0.0, 1.0)
    cx = ax + t * abx
    cz = az + t * abz
    return np.hypot(px - cx, pz - cz)


def _oriented_rect_sdf(
    px: np.ndarray,
    pz: np.ndarray,
    cx: float,
    cz: float,
    half_w: float,
    half_d: float,
    rotation_deg: float,
) -> np.ndarray:
    """Signed distance to an oriented rectangle (<= 0 inside, > 0 outside)."""
    rad = math.radians(rotation_deg)
    cos_r = math.cos(rad)
    sin_r = math.sin(rad)
    dx = px - cx
    dz = pz - cz
    # Rotate into local building space
    lx = dx * cos_r - dz * sin_r
    lz = dx * sin_r + dz * cos_r
    qx = np.abs(lx) - half_w
    qz = np.abs(lz) - half_d
    outside = np.hypot(np.maximum(qx, 0.0), np.maximum(qz, 0.0))
    inside = np.minimum(np.maximum(qx, qz), 0.0)
    return outside + inside


def _polygon_sdf(px: np.ndarray, pz: np.ndarray, poly: list, max_band: float = 12.0) -> np.ndarray:
    """
    Fast exact signed distance to a simple 2D polygon (<= 0 inside, > 0 outside).
    Evaluated strictly inside the polygon's padded bounding box; pixels outside the
    bbox receive a conservative positive distance (always > max_band).
    """
    pts = [(float(p[0]), float(p[1])) for p in poly]
    xs = [p[0] for p in pts]
    zs = [p[1] for p in pts]
    min_x, max_x = min(xs) - max_band, max(xs) + max_band
    min_z, max_z = min(zs) - max_band, max(zs) + max_band

    sdf = np.full(px.shape, max_band + 10.0, dtype=np.float64)
    # Extract contiguous slice bounds from rectilinear meshgrid (axis 0 = Z, axis 1 = X)
    col_coords = px[0, :]
    row_coords = pz[:, 0]
    ix0 = int(np.searchsorted(col_coords, min_x, side="left"))
    ix1 = int(np.searchsorted(col_coords, max_x, side="right"))
    iz0 = int(np.searchsorted(row_coords, min_z, side="left"))
    iz1 = int(np.searchsorted(row_coords, max_z, side="right"))
    ix0 = max(0, ix0)
    iz0 = max(0, iz0)
    ix1 = min(px.shape[1], ix1)
    iz1 = min(px.shape[0], iz1)
    if ix1 <= ix0 or iz1 <= iz0:
        return sdf

    sub_x = px[iz0:iz1, ix0:ix1]
    sub_z = pz[iz0:iz1, ix0:ix1]
    min_d = np.full(sub_x.shape, 1e9, dtype=np.float64)
    inside = np.zeros(sub_x.shape, dtype=bool)
    n = len(pts)
    for i in range(n):
        ax, az = pts[i]
        bx, bz = pts[(i + 1) % n]
        d = _dist_to_segment(sub_x, sub_z, ax, az, bx, bz)
        min_d = np.minimum(min_d, d)
        cond = (az > sub_z) != (bz > sub_z)
        dy = bz - az
        safe_dy = dy if abs(dy) >= 1e-12 else 1e-12
        x_int = ax + (sub_z - az) * (bx - ax) / safe_dy
        inside ^= cond & (sub_x < x_int)

    sdf[iz0:iz1, ix0:ix1] = np.where(inside, -min_d, min_d)
    return sdf


def _sample_height_bilinear(heights: np.ndarray, world_size: float, x: float, z: float) -> float:
    res = heights.shape[0]
    u = np.clip(x / world_size, 0.0, 1.0) * (res - 1)
    v = np.clip(z / world_size, 0.0, 1.0) * (res - 1)
    ix0 = int(math.floor(u))
    iz0 = int(math.floor(v))
    ix1 = min(ix0 + 1, res - 1)
    iz1 = min(iz0 + 1, res - 1)
    tx = u - ix0
    tz = v - iz0
    h00 = heights[iz0, ix0]
    h10 = heights[iz0, ix1]
    h01 = heights[iz1, ix0]
    h11 = heights[iz1, ix1]
    return float(
        (h00 * (1.0 - tx) + h10 * tx) * (1.0 - tz)
        + (h01 * (1.0 - tx) + h11 * tx) * tz
    )


def generate_terrain(world_json_path: Path) -> dict:
    data = json.loads(world_json_path.read_text(encoding="utf-8"))
    out_dir = world_json_path.parent

    world_size = float(data["worldSizeMeters"])
    seed = int(data["seed"])
    tcfg = data["terrain"]
    res = int(tcfg.get("heightmapResolution", 1025))
    max_elev = float(tcfg.get("maxElevationMeters", 16.0))
    base_elev = float(tcfg.get("baseElevationMeters", 4.0))
    hill_amp = float(tcfg.get("hillAmplitudeMeters", 2.2))
    noise_scale = float(tcfg.get("noiseScaleMeters", 180.0))
    pad_buffer = float(tcfg.get("flatPadBufferMeters", 2.5))
    pad_blend = float(tcfg.get("flatPadBlendMeters", 8.0))

    coords = np.linspace(0.0, world_size, res, dtype=np.float64)
    wx, wz = np.meshgrid(coords, coords)  # shape (res, res): axis 0 = Z (South->North), axis 1 = X (West->East)
    nx = wx / world_size
    nz = wz / world_size

    # 1. Base rolling terrain
    heights = np.full((res, res), base_elev, dtype=np.float64)
    heights += hill_amp * _fbm_noise(nx, nz, world_size, noise_scale, seed)

    # Optional directional macro slope (e.g., slight hillside)
    slope_dir = tcfg.get("slopeDirection")
    slope_delta = float(tcfg.get("slopeDeltaMeters", 0.0))
    if slope_dir and abs(slope_delta) > 1e-4:
        sdx, sdz = float(slope_dir[0]), float(slope_dir[1])
        slen = math.hypot(sdx, sdz)
        if slen > 1e-6:
            sdx /= slen
            sdz /= slen
            proj = (nx - 0.5) * sdx + (nz - 0.5) * sdz
            heights += proj * slope_delta

    # Optional localized elevation features (hills, basins, ridges)
    for feat in tcfg.get("elevationFeatures", []):
        fcx, fcz = float(feat["center"][0]), float(feat["center"][1])
        frad = float(feat["radiusMeters"])
        fdelta = float(feat["deltaMeters"])
        fkind = str(feat.get("kind", "hill")).lower()
        dist = np.hypot(wx - fcx, wz - fcz)
        falloff = 1.0 - _smoothstep(0.0, frad, dist)
        if fkind == "ridge":
            falloff = np.power(np.clip(falloff, 0.0, 1.0), 1.35)
        heights += fdelta * falloff

    # Optional natural perimeter hills (frames the 600-1000m horizon so the map never looks like a floating slab)
    perim_cfg = tcfg.get("perimeterHills")
    if isinstance(perim_cfg, dict) and perim_cfg.get("enabled", False):
        band_w = float(perim_cfg.get("bandWidthMeters", 58.0))
        rim_h = float(perim_cfg.get("heightMeters", 9.0))
        rough = float(perim_cfg.get("roughness", 0.45))
        d_edge = np.minimum(np.minimum(wx, world_size - wx), np.minimum(wz, world_size - wz))
        rim_w = 1.0 - _smoothstep(0.0, band_w, d_edge)
        rim_noise = _fbm_noise(nx, nz, world_size, 95.0, seed + 31337)
        rim_profile = np.clip(0.62 + rough * (0.5 + 0.5 * rim_noise), 0.25, 1.25)

        # Smoothly attenuate perimeter hills around roads, POIs, spawns and exfils so corridors stay gentle
        corridor_clear = np.ones((res, res), dtype=np.float64)
        for road in data.get("roads", []):
            pts = road["points"]
            rw = float(road["widthMeters"]) * 0.5
            for i in range(len(pts) - 1):
                d = _dist_to_segment(wx, wz, float(pts[i][0]), float(pts[i][1]), float(pts[i + 1][0]), float(pts[i + 1][1]))
                corridor_clear = np.minimum(corridor_clear, _smoothstep(rw + 10.0, rw + 34.0, d))
        for m in data.get("playerSpawns", []) + data.get("exfils", []):
            mx, mz = float(m["position"][0]), float(m["position"][1])
            d = np.hypot(wx - mx, wz - mz)
            corridor_clear = np.minimum(corridor_clear, _smoothstep(16.0, 42.0, d))
        for poi in data.get("pois", []):
            px, pz = float(poi["center"][0]), float(poi["center"][1])
            pr = max(float(poi["footprintMeters"][0]), float(poi["footprintMeters"][1])) * 0.5
            d = np.hypot(wx - px, wz - pz)
            corridor_clear = np.minimum(corridor_clear, _smoothstep(pr + 12.0, pr + 36.0, d))
        for ab in data.get("archetypeBuildings", []):
            ax, az = float(ab["center"][0]), float(ab["center"][1])
            ar = max(float(ab["footprintMeters"][0]), float(ab["footprintMeters"][1])) * 0.5
            d = np.hypot(wx - ax, wz - az)
            corridor_clear = np.minimum(corridor_clear, _smoothstep(ar + 10.0, ar + 30.0, d))

        heights += rim_h * rim_w * rim_profile * corridor_clear

    heights = np.clip(heights, 0.5, max_elev - 0.5)

    # 2. Smooth road corridors so roads follow rolling terrain naturally without harsh cuts or steep side-tilt
    road_mask_all = np.zeros((res, res), dtype=np.float64)
    splat_r = np.zeros((res, res), dtype=np.float64)  # Asphalt
    splat_g = np.ones((res, res), dtype=np.float64)   # Grass / Soil base
    splat_b = np.zeros((res, res), dtype=np.float64)  # Concrete / Sidewalk / Cobble / Flat-Pads
    splat_a = np.zeros((res, res), dtype=np.float64)  # Gravel / Forest floor

    # First pass: compute subdivided road distance fields for splatmap + corridor grading
    plaza_pad_records = []
    for road in data.get("roads", []):
        raw_pts = road["points"]
        half_w = float(road["widthMeters"]) * 0.5
        kind = road["kind"]
        surface = road["surface"]

        # Full interior flattening & cobble splat for rectangular plazas (e.g., Map02 Marktplatz — Issue #15)
        if kind == "plaza" and len(raw_pts) >= 3:
            xs = [float(p[0]) for p in raw_pts]
            zs = [float(p[1]) for p in raw_pts]
            min_x, max_x = min(xs) - half_w, max(xs) + half_w
            min_z, max_z = min(zs) - half_w, max(zs) + half_w
            pcx = 0.5 * (min_x + max_x)
            pcz = 0.5 * (min_z + max_z)
            phw = 0.5 * (max_x - min_x)
            phd = 0.5 * (max_z - min_z)
            plaza_sdf = _oriented_rect_sdf(wx, wz, pcx, pcz, phw, phd, 0.0)
            target_plaza_h = round(_sample_height_bilinear(heights, world_size, pcx, pcz) * 20.0) / 20.0
            target_plaza_h = float(np.clip(target_plaza_h, 0.5, max_elev - 0.5))
            plaza_w = 1.0 - _smoothstep(0.5, 9.5, plaza_sdf)
            heights = heights * (1.0 - plaza_w) + target_plaza_h * plaza_w
            heights[plaza_sdf <= 0.5] = target_plaza_h
            road_mask_all = np.maximum(road_mask_all, plaza_w)
            plaza_paint = 1.0 - _smoothstep(-0.2, 0.8, plaza_sdf)
            splat_b = np.maximum(splat_b, plaza_paint)
            plaza_pad_records.append((target_plaza_h, plaza_sdf))
            continue

        # Subdivide long road segments every ~22m so roads follow hills smoothly
        pts = [[float(raw_pts[0][0]), float(raw_pts[0][1])]]
        for i in range(len(raw_pts) - 1):
            ax, az = float(raw_pts[i][0]), float(raw_pts[i][1])
            bx, bz = float(raw_pts[i + 1][0]), float(raw_pts[i + 1][1])
            seg_len = math.hypot(bx - ax, bz - az)
            steps = max(1, int(round(seg_len / 22.0)))
            for s in range(1, steps + 1):
                t = s / steps
                pts.append([ax + t * (bx - ax), az + t * (bz - az)])

        seg_min_dist = np.full((res, res), 1e9, dtype=np.float64)
        seg_proj_h = np.copy(heights)

        # Sample smooth elevation along subdivided polyline vertices
        v_heights = [_sample_height_bilinear(heights, world_size, p[0], p[1]) for p in pts]
        if len(v_heights) >= 3:
            for _ in range(2):
                smoothed = [v_heights[0]]
                for i in range(1, len(v_heights) - 1):
                    smoothed.append(0.24 * v_heights[i - 1] + 0.52 * v_heights[i] + 0.24 * v_heights[i + 1])
                smoothed.append(v_heights[-1])
                v_heights = smoothed

        for i in range(len(pts) - 1):
            ax, az = pts[i][0], pts[i][1]
            bx, bz = pts[i + 1][0], pts[i + 1][1]
            ha, hb = v_heights[i], v_heights[i + 1]
            abx, abz = bx - ax, bz - az
            ab_len_sq = abx * abx + abz * abz
            if ab_len_sq < 1e-8:
                continue
            t = np.clip(((wx - ax) * abx + (wz - az) * abz) / ab_len_sq, 0.0, 1.0)
            cx = ax + t * abx
            cz = az + t * abz
            d = np.hypot(wx - cx, wz - cz)
            closer = d < seg_min_dist
            seg_min_dist = np.where(closer, d, seg_min_dist)
            seg_proj_h = np.where(closer, ha + t * (hb - ha), seg_proj_h)

        # Grade terrain smoothly across road width + sidewalk + embankment shoulder
        grade_w = 1.0 - _smoothstep(half_w + 1.8, half_w + 7.5, seg_min_dist)
        heights = heights * (1.0 - grade_w * 0.88) + seg_proj_h * (grade_w * 0.88)
        road_mask_all = np.maximum(road_mask_all, grade_w)

        # Paint splatmap layers (Pipeline v3 AP 4: razor-sharp boundary stop! Zero concrete bleed under curbs/asphalt!)
        if kind in {"main_road", "side_street"}:
            sidewalk_w = 2.4 if kind == "main_road" else 1.8
            core_mask = 1.0 - _smoothstep(max(0.4, half_w - 0.12), half_w + 0.04, seg_min_dist)
            # Sidewalk splat strictly restricted to [half_w + 0.14, half_w + sidewalk_w - 0.10] (stops BEFORE curb & lawn edge!)
            sw_inner = _smoothstep(half_w + 0.06, half_w + 0.18, seg_min_dist)
            sw_outer = 1.0 - _smoothstep(half_w + sidewalk_w - 0.14, half_w + sidewalk_w + 0.04, seg_min_dist)
            sidewalk_mask = sw_inner * sw_outer
            splat_b = np.maximum(splat_b, sidewalk_mask * 0.94)
            if surface == "asphalt":
                splat_r = np.maximum(splat_r, core_mask)
            elif surface in {"cobble", "concrete"}:
                splat_b = np.maximum(splat_b, core_mask)
            else:
                splat_a = np.maximum(splat_a, core_mask)
        elif kind in {"alley", "plaza"}:
            core_mask = 1.0 - _smoothstep(max(0.4, half_w - 0.16), half_w + 0.06, seg_min_dist)
            if surface == "asphalt":
                splat_r = np.maximum(splat_r, core_mask)
            else:
                splat_b = np.maximum(splat_b, core_mask * 0.95)
            shoulder = 1.0 - _smoothstep(half_w + 0.15, half_w + 1.1, seg_min_dist)
            splat_a = np.maximum(splat_a, shoulder * 0.25)
        else:  # footpath
            core_mask = 1.0 - _smoothstep(max(0.4, half_w - 0.35), half_w + 0.25, seg_min_dist)
            splat_a = np.maximum(splat_a, core_mask * 0.92)

    is_v4 = int((data.get("worldDetails") or {}).get("pipelineVersion", 0)) >= 4

    # 3. Guarantee flat pads for ALL POIs (applied AFTER roads so building bases are 100% millimeter-flat)
    pad_metadata = {"pois": {}, "playerSpawns": {}, "exfils": {}}
    poi_pad_records = []
    for poi in data.get("pois", []):
        cx, cz = float(poi["center"][0]), float(poi["center"][1])
        fw, fd = float(poi["footprintMeters"][0]), float(poi["footprintMeters"][1])
        rot = float(poi.get("rotationY", 0.0))
        override = poi.get("padElevationOverride")
        if override is not None:
            target_h = float(override)
        else:
            sampled = _sample_height_bilinear(heights, world_size, cx, cz)
            target_h = round(sampled * 20.0) / 20.0  # snap to 5 cm increments

        target_h = float(np.clip(target_h, 0.5, max_elev - 0.5))
        sdf = _oriented_rect_sdf(wx, wz, cx, cz, fw * 0.5, fd * 0.5, rot)
        # Strict flat zone = footprint + pad_buffer; smooth blend outside
        flat_w = 1.0 - _smoothstep(pad_buffer, pad_buffer + pad_blend, sdf)
        heights = heights * (1.0 - flat_w) + target_h * flat_w
        # Ensure exact flatness inside footprint + pad_buffer (no floating residual)
        inside_pad = sdf <= pad_buffer
        heights[inside_pad] = target_h

        # Paint concrete/paved yard around building pad (legacy v3 only! On Pipeline v4, crisp 3D pavedZones
        # & 3D terraces handle hard surfaces while houses sit directly on clean lawn grass with ZERO blurry halo!)
        if not is_v4:
            pad_paint = 1.0 - _smoothstep(pad_buffer - 0.4, pad_buffer + 1.6, sdf)
            splat_b = np.maximum(splat_b, pad_paint * 0.88)

        poi_pad_records.append((poi["id"], target_h, sdf, fw, fd))
        pad_metadata["pois"][poi["id"]] = {
            "center": [cx, cz],
            "footprintMeters": [fw, fd],
            "rotationY": rot,
            "padElevationMeters": round(target_h, 4),
        }

    # Re-enforce exact flatness for every plaza & POI pad (handles any neighboring blend overlap)
    for target_plaza_h, plaza_sdf in plaza_pad_records:
        heights[plaza_sdf <= 0.5] = target_plaza_h
    for poi_id, target_h, sdf, _, _ in poi_pad_records:
        heights[sdf <= pad_buffer] = target_h

    # 3b. Guarantee millimeter-flat pads for ALL Pipeline v4 archetypeBuildings (without disturbing POI/plaza pads)
    poi_protected = np.zeros((res, res), dtype=bool)
    for _, _, sdf, _, _ in poi_pad_records:
        poi_protected |= (sdf <= pad_buffer + 0.5)
    for _, plaza_sdf in plaza_pad_records:
        poi_protected |= (plaza_sdf <= 1.0)

    arch_buildings = data.get("archetypeBuildings") or []
    arch_pad_buffer = 1.6
    arch_pad_blend = 7.5
    arch_pad_records = []
    if arch_buildings:
        pad_metadata["archetypeBuildings"] = {}
        for ab in arch_buildings:
            cx, cz = float(ab["center"][0]), float(ab["center"][1])
            fw, fd = float(ab["footprintMeters"][0]), float(ab["footprintMeters"][1])
            rot = float(ab.get("rotationY", 0.0))
            override = ab.get("padElevationOverride")
            if override is not None:
                target_h = float(override)
            else:
                sampled = _sample_height_bilinear(heights, world_size, cx, cz)
                target_h = round(sampled * 20.0) / 20.0
            target_h = float(np.clip(target_h, 0.5, max_elev - 0.5))
            sdf = _oriented_rect_sdf(wx, wz, cx, cz, fw * 0.5, fd * 0.5, rot)
            flat_w = (1.0 - _smoothstep(arch_pad_buffer, arch_pad_buffer + arch_pad_blend, sdf)) * (~poi_protected)
            heights = heights * (1.0 - flat_w) + target_h * flat_w
            inside_pad = (sdf <= arch_pad_buffer) & (~poi_protected)
            heights[inside_pad] = target_h
            # Pipeline v4: ZERO blurry concrete-to-grass halo around residential houses! Lawns stay 100% grass right up to foundation.
            if not is_v4:
                pad_paint = 1.0 - _smoothstep(max(0.0, arch_pad_buffer - 0.9), arch_pad_buffer + 0.25, sdf)
                splat_b = np.maximum(splat_b, pad_paint * 0.55)
            arch_pad_records.append((ab["id"], target_h, sdf, fw, fd))
            pad_metadata["archetypeBuildings"][ab["id"]] = {
                "center": [cx, cz],
                "footprintMeters": [fw, fd],
                "rotationY": rot,
                "padElevationMeters": round(target_h, 4),
            }
        # Re-enforce exact flatness across all archetype, POI, and plaza pads
        for _, target_h, sdf, _, _ in arch_pad_records:
            heights[(sdf <= arch_pad_buffer) & (~poi_protected)] = target_h
        for target_plaza_h, plaza_sdf in plaza_pad_records:
            heights[plaza_sdf <= 0.5] = target_plaza_h
        for _, target_h, sdf, _, _ in poi_pad_records:
            heights[sdf <= pad_buffer] = target_h

    # Protect all building & plaza pads from subsequent spawn, exfil, pavedZone, and micro-relief edits
    pad_protected = np.copy(poi_protected)
    for _, _, sdf, _, _ in arch_pad_records:
        pad_protected |= (sdf <= arch_pad_buffer + 0.5)

    # 4. Gently flatten player spawns & exfil zones (radius + 3m) without disturbing building pads
    for sp in data.get("playerSpawns", []):
        sx, sz = float(sp["position"][0]), float(sp["position"][1])
        th = round(_sample_height_bilinear(heights, world_size, sx, sz) * 20.0) / 20.0
        dist = np.hypot(wx - sx, wz - sz)
        w = (1.0 - _smoothstep(3.5, 9.0, dist)) * (~pad_protected)
        heights = heights * (1.0 - w) + th * w
        pad_metadata["playerSpawns"][sp["id"]] = {
            "position": [sx, sz],
            "elevationMeters": round(_sample_height_bilinear(heights, world_size, sx, sz), 4),
        }

    for ex in data.get("exfils", []):
        exx, exz = float(ex["position"][0]), float(ex["position"][1])
        erad = float(ex.get("radiusMeters", 4.0))
        th = round(_sample_height_bilinear(heights, world_size, exx, exz) * 20.0) / 20.0
        dist = np.hypot(wx - exx, wz - exz)
        w = (1.0 - _smoothstep(erad + 2.0, erad + 8.0, dist)) * (~pad_protected)
        heights = heights * (1.0 - w) + th * w
        gravel_m = 1.0 - _smoothstep(erad, erad + 2.5, dist)
        splat_a = np.maximum(splat_a, gravel_m * 0.78)
        pad_metadata["exfils"][ex["id"]] = {
            "position": [exx, exz],
            "elevationMeters": round(_sample_height_bilinear(heights, world_size, exx, exz), 4),
        }

    # 4b. Flatten & splat explicit Pipeline v4 pavedZones (polygon or OBB, flush right up to roads!)
    paved_zones = data.get("pavedZones") or []
    paved_zone_mask = np.zeros((res, res), dtype=bool)
    if paved_zones:
        pad_metadata["pavedZones"] = {}
        for pz in paved_zones:
            pcx, pcz = float(pz["center"][0]), float(pz["center"][1])
            psw, psd = float(pz["sizeMeters"][0]), float(pz["sizeMeters"][1])
            prot = float(pz.get("rotationY", 0.0))
            psurf = str(pz.get("surface", "asphalt")).lower()
            poly = pz.get("polygon")
            linked_poi = pz.get("linkedPoiId")
            if poly and len(poly) >= 3:
                pz_sdf = _polygon_sdf(wx, wz, poly, max_band=10.0)
                sample_pts = [(float(p[0]), float(p[1])) for p in poly] + [(pcx, pcz)]
                mean_h = sum(_sample_height_bilinear(heights, world_size, sx, sz) for sx, sz in sample_pts) / len(sample_pts)
                local_h = round(mean_h * 20.0) / 20.0
            else:
                pz_sdf = _oriented_rect_sdf(wx, wz, pcx, pcz, psw * 0.5, psd * 0.5, prot)
                local_h = round(_sample_height_bilinear(heights, world_size, pcx, pcz) * 20.0) / 20.0
            if linked_poi and linked_poi in pad_metadata["pois"]:
                poi_h = float(pad_metadata["pois"][linked_poi]["padElevationMeters"])
                target_pz_h = poi_h if abs(local_h - poi_h) <= 2.2 else local_h
            else:
                target_pz_h = local_h
            target_pz_h = float(np.clip(target_pz_h, 0.5, max_elev - 0.5))
            pz_w = (1.0 - _smoothstep(0.5, 7.5, pz_sdf)) * (~pad_protected)
            heights = heights * (1.0 - pz_w) + target_pz_h * pz_w
            inside_pz = (pz_sdf <= 0.4) & (~pad_protected)
            heights[inside_pz] = target_pz_h
            paved_zone_mask |= (pz_sdf <= 1.5)
            # On Pipeline v4 keep splat strictly INSIDE the sharp 3D pavedZone polygon (-0.45m inset) so zero blurry splat bleeds onto grass!
            if is_v4:
                pz_paint = 1.0 - _smoothstep(-0.65, -0.15, pz_sdf)
            else:
                pz_paint = 1.0 - _smoothstep(-0.20, 0.22, pz_sdf)
            if psurf == "concrete":
                splat_b = np.maximum(splat_b, pz_paint * 0.96)
            else:
                splat_r = np.maximum(splat_r, pz_paint)
            meta_entry = {
                "center": [pcx, pcz],
                "sizeMeters": [psw, psd],
                "rotationY": prot,
                "surface": psurf,
                "elevationMeters": round(target_pz_h, 4),
            }
            if poly and len(poly) >= 3:
                meta_entry["polygon"] = poly
            pad_metadata["pavedZones"][pz["id"]] = meta_entry

    # 4c. Splat driveways & front walkways from cadastral lot definitions (legacy v3 only; v4 uses crisp 3D meshes on clean lawn!)
    if not is_v4:
        for obj in list(arch_buildings) + list(data.get("pois") or []):
            drv = obj.get("driveway")
            if isinstance(drv, dict) and drv.get("start") and drv.get("end"):
                ax, az = float(drv["start"][0]), float(drv["start"][1])
                bx, bz = float(drv["end"][0]), float(drv["end"][1])
                hw_d = float(drv.get("widthMeters", 3.4)) * 0.5
                d_drv = _dist_to_segment(wx, wz, ax, az, bx, bz)
                drv_paint = 1.0 - _smoothstep(max(0.15, hw_d - 0.14), hw_d + 0.18, d_drv)
                splat_b = np.maximum(splat_b, drv_paint * 0.95)
            wlk = obj.get("walkway")
            if isinstance(wlk, dict) and wlk.get("start") and wlk.get("end"):
                ax, az = float(wlk["start"][0]), float(wlk["start"][1])
                bx, bz = float(wlk["end"][0]), float(wlk["end"][1])
                hw_w = float(wlk.get("widthMeters", 1.5)) * 0.5
                d_wlk = _dist_to_segment(wx, wz, ax, az, bx, bz)
                wlk_paint = 1.0 - _smoothstep(max(0.10, hw_w - 0.12), hw_w + 0.16, d_wlk)
                splat_b = np.maximum(splat_b, wlk_paint * 0.88)

    # 5. Subtle organic noise on grass/gravel in dressing zones + slope/meadow variation so open ground never looks flat
    parking_lot_mask = np.zeros((res, res), dtype=bool)
    for dz in data.get("dressingZones", []):
        dcx, dcz = float(dz["center"][0]), float(dz["center"][1])
        drad = float(dz["radiusMeters"])
        dkind = dz["kind"]
        if dkind == "parking_lot":
            # Issue #33: Flat rectangular 32m x 28m asphalt parking lot pad (zero cars on bare grass!)
            lot_sdf = _oriented_rect_sdf(wx, wz, dcx, dcz, 16.0, 14.0, 0.0)
            lot_h = round(_sample_height_bilinear(heights, world_size, dcx, dcz) * 20.0) / 20.0
            lot_h = float(np.clip(lot_h, 0.5, max_elev - 0.5))
            lot_w = (1.0 - _smoothstep(0.5, 9.5, lot_sdf)) * (~pad_protected)
            heights = heights * (1.0 - lot_w) + lot_h * lot_w
            inside_lot = (lot_sdf <= 0.4) & (~pad_protected)
            heights[inside_lot] = lot_h
            parking_lot_mask |= (lot_sdf <= 2.5)
            lot_asphalt = (1.0 - _smoothstep(-0.3, 0.35, lot_sdf)) * (~pad_protected)
            splat_r = np.maximum(splat_r, lot_asphalt)
            continue
        dist = np.hypot(wx - dcx, wz - dcz)
        mask = 1.0 - _smoothstep(drad * 0.5, drad, dist)
        if dkind in {"quarantine_barricade", "construction_yard", "market_stalls"}:
            splat_a = np.maximum(splat_a, mask * 0.6)
        elif dkind in {"park_trees", "allotment_gardens", "forest_edge"}:
            splat_a = np.maximum(splat_a, mask * 0.42)

    # Issue #25: Rich multi-scale organic ground variation (autumn leaf mulch, worn earth pockets & gentle micro-undulation on open meadows)
    open_meadow_mask = (~pad_protected) & (~paved_zone_mask) & (~parking_lot_mask) & (road_mask_all < 0.08)
    micro_relief = _fbm_noise(nx, nz, world_size, 26.0, seed + 51507) * 0.16
    meadow_fade = np.clip(1.0 - road_mask_all * 2.5, 0.0, 1.0) * (~pad_protected) * (~paved_zone_mask) * (~parking_lot_mask)
    heights = np.clip(heights + micro_relief * meadow_fade, 0.5, max_elev - 0.5)

    # Final safety re-enforcement for all flat pads so quantization/blends never introduce drift
    if arch_pad_records:
        for _, target_h, sdf, _, _ in arch_pad_records:
            heights[(sdf <= arch_pad_buffer) & (~poi_protected)] = target_h
        for target_plaza_h, plaza_sdf in plaza_pad_records:
            heights[plaza_sdf <= 0.5] = target_plaza_h
        for _, target_h, sdf, _, _ in poi_pad_records:
            heights[sdf <= pad_buffer] = target_h

    cell_step_pre = world_size / (res - 1)
    dz_pre, dx_pre = np.gradient(heights, cell_step_pre, cell_step_pre)
    slope_deg_pre = np.degrees(np.arctan(np.hypot(dx_pre, dz_pre)))
    slope_gravel = _smoothstep(9.0, 20.0, slope_deg_pre) * 0.58
    meadow_macro = _fbm_noise(nx, nz, world_size, 42.0, seed + 90210)
    meadow_detail = _fbm_noise(nx, nz, world_size, 17.0, seed + 13379)
    meadow_combined = 0.62 * meadow_macro + 0.38 * meadow_detail
    meadow_patch = _smoothstep(0.06, 0.58, meadow_combined) * 0.56
    trail_ribbons = (1.0 - np.abs(_fbm_noise(nx, nz, world_size, 32.0, seed + 42424)))
    trail_patch = _smoothstep(0.84, 0.96, trail_ribbons) * 0.46
    splat_a = np.maximum(splat_a, np.maximum(slope_gravel, np.maximum(meadow_patch, trail_patch) * open_meadow_mask))

    # 6. Normalize splatmap channels with clear priority: Asphalt (R) > Concrete/Sidewalk (B) > Gravel (A) > Grass (G)
    r_final = np.clip(splat_r, 0.0, 1.0)
    rem = 1.0 - r_final
    b_final = np.minimum(np.clip(splat_b, 0.0, 1.0), rem)
    rem = np.maximum(0.0, rem - b_final)
    a_final = np.minimum(np.clip(splat_a, 0.0, 1.0), rem)
    g_final = np.maximum(0.0, 1.0 - r_final - b_final - a_final)

    # Quantize to uint8 summing strictly to 255
    r_u8 = np.rint(r_final * 255.0).astype(np.int32)
    b_u8 = np.rint(b_final * 255.0).astype(np.int32)
    a_u8 = np.rint(a_final * 255.0).astype(np.int32)
    g_u8 = 255 - r_u8 - b_u8 - a_u8
    # Fix any rounding overshoot
    neg = g_u8 < 0
    if np.any(neg):
        a_u8 = np.where(neg, np.maximum(0, a_u8 + g_u8), a_u8)
        g_u8 = 255 - r_u8 - b_u8 - a_u8
        neg2 = g_u8 < 0
        if np.any(neg2):
            b_u8 = np.where(neg2, np.maximum(0, b_u8 + g_u8), b_u8)
            g_u8 = 255 - r_u8 - b_u8 - a_u8

    rgba = np.stack([r_u8, g_u8, b_u8, a_u8], axis=-1).astype(np.uint8)
    # Flip vertically so PNG row 0 = North (human-readable & Unity Texture2D y=0 = South)
    rgba_png = np.flipud(rgba)

    # 7. Write 16-bit little-endian heightmap
    heights_norm = np.clip(heights / max_elev, 0.0, 1.0)
    heights_u16 = np.rint(heights_norm * 65535.0).astype("<u2")

    raw_path = out_dir / "terrain_heightmap.raw"
    raw_path.write_bytes(heights_u16.tobytes())

    splat_path = out_dir / "terrain_splatmap.png"
    Image.fromarray(rgba_png, mode="RGBA").save(splat_path)

    # Compute slope statistics for metadata
    cell_step = world_size / (res - 1)
    dz_h, dx_h = np.gradient(heights, cell_step, cell_step)
    slope_deg = np.degrees(np.arctan(np.hypot(dx_h, dz_h)))

    metadata = {
        "sectorId": data["sectorId"],
        "worldSizeMeters": world_size,
        "heightmapResolution": res,
        "maxElevationMeters": max_elev,
        "minHeightMeters": round(float(heights.min()), 4),
        "maxHeightMeters": round(float(heights.max()), 4),
        "maxTerrainSlopeDegrees": round(float(slope_deg.max()), 2),
        "meanTerrainSlopeDegrees": round(float(slope_deg.mean()), 2),
        "heightmapFile": raw_path.name,
        "splatmapFile": splat_path.name,
        **pad_metadata,
    }

    meta_path = out_dir / "terrain_metadata.json"
    meta_path.write_text(json.dumps(metadata, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    print(
        f"Terrain generated -> {raw_path.name} ({res}x{res} 16-bit), {splat_path.name}, {meta_path.name} | "
        f"Elev: {metadata['minHeightMeters']:.2f}m..{metadata['maxHeightMeters']:.2f}m | "
        f"MaxSlope: {metadata['maxTerrainSlopeDegrees']:.1f}°"
    )
    return metadata


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print("Usage: python Tools/WorldGen/generate_terrain.py <world_master.json>")
        sys.exit(2)
    generate_terrain(Path(sys.argv[1]))
