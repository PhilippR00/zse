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


def _sidewalk_width(kind: str) -> float:
    if kind == "main_road":
        return 2.4
    if kind == "side_street":
        return 1.8
    return 0.0


def _obb_corners_world(cx: float, cz: float, half_w: float, half_d: float, rotation_deg: float) -> list[tuple[float, float]]:
    """World-space corners matching _oriented_rect_sdf rotation convention."""
    rad = math.radians(rotation_deg)
    cos_r = math.cos(rad)
    sin_r = math.sin(rad)
    corners = []
    for lx in (-half_w, half_w):
        for lz in (-half_d, half_d):
            corners.append((cx + lx * cos_r + lz * sin_r, cz - lx * sin_r + lz * cos_r))
    return corners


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
        sf_cfg = data.get("sectorFeatures") or {}
        for ww in sf_cfg.get("waterways", []):
            wpts = ww["points"]
            whw = float(ww.get("widthMeters", 32.0)) * 0.5
            for i in range(len(wpts) - 1):
                d = _dist_to_segment(wx, wz, float(wpts[i][0]), float(wpts[i][1]), float(wpts[i + 1][0]), float(wpts[i + 1][1]))
                corridor_clear = np.minimum(corridor_clear, _smoothstep(whw + 14.0, whw + 38.0, d))
        for rt in sf_cfg.get("railTracks", []):
            rpts = rt["points"]
            rhw = float(rt.get("widthMeters", 4.5)) * 0.5
            for i in range(len(rpts) - 1):
                d = _dist_to_segment(wx, wz, float(rpts[i][0]), float(rpts[i][1]), float(rpts[i + 1][0]), float(rpts[i + 1][1]))
                corridor_clear = np.minimum(corridor_clear, _smoothstep(rhw + 10.0, rhw + 32.0, d))

        heights += rim_h * rim_w * rim_profile * corridor_clear

    # Optional sectorFeatures waterway carving (riverbed channel below banks, before roads/bridges/pads)
    sf_cfg = data.get("sectorFeatures") or {}
    waterway_carve_records = []
    for ww in sf_cfg.get("waterways", []):
        wpts = ww["points"]
        whw = float(ww.get("widthMeters", 32.0)) * 0.5
        wdepth = float(ww.get("depthMeters", 3.6))
        min_d = np.full((res, res), 1e9, dtype=np.float64)
        for i in range(len(wpts) - 1):
            d = _dist_to_segment(wx, wz, float(wpts[i][0]), float(wpts[i][1]), float(wpts[i + 1][0]), float(wpts[i + 1][1]))
            min_d = np.minimum(min_d, d)
        carve_w = 1.0 - _smoothstep(whw * 0.72, whw + 11.0, min_d)
        heights -= wdepth * carve_w
        waterway_carve_records.append((min_d, whw))

    heights = np.clip(heights, 0.5, max_elev - 0.5)
    pre_road_waterway_heights = np.copy(heights) if waterway_carve_records else None
    is_v4 = int((data.get("worldDetails") or {}).get("pipelineVersion", 0)) >= 4

    # 2. Intersection-consistent, level-cross-slope road corridors + plazas
    road_mask_all = np.zeros((res, res), dtype=np.float64)
    splat_r = np.zeros((res, res), dtype=np.float64)  # Asphalt
    splat_g = np.ones((res, res), dtype=np.float64)   # Grass / Soil base
    splat_b = np.zeros((res, res), dtype=np.float64)  # Concrete / Sidewalk / Cobble / Flat-Pads
    splat_a = np.zeros((res, res), dtype=np.float64)  # Gravel / Forest floor

    # First pass: flatten rectangular plazas and collect subdivided non-plaza roads
    plaza_pad_records = []
    road_entries = []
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
            plaza_paint = (1.0 - _smoothstep(-0.65, -0.15, plaza_sdf)) if is_v4 else (1.0 - _smoothstep(-0.2, 0.8, plaza_sdf))
            splat_b = np.maximum(splat_b, plaza_paint)
            plaza_pad_records.append((target_plaza_h, plaza_sdf))
            continue

        # Subdivide long road segments every ~18m so roads follow hills smoothly
        pts = [[float(raw_pts[0][0]), float(raw_pts[0][1])]]
        for i in range(len(raw_pts) - 1):
            ax, az = float(raw_pts[i][0]), float(raw_pts[i][1])
            bx, bz = float(raw_pts[i + 1][0]), float(raw_pts[i + 1][1])
            seg_len = math.hypot(bx - ax, bz - az)
            steps = max(1, int(round(seg_len / 18.0)))
            for s in range(1, steps + 1):
                t = s / steps
                pts.append([ax + t * (bx - ax), az + t * (bz - az)])

        v_heights = [_sample_height_bilinear(heights, world_size, p[0], p[1]) for p in pts]
        sidewalk_w = _sidewalk_width(kind)
        if kind in {"main_road", "side_street", "highway"}:
            core_hw = half_w + sidewalk_w
            grade_hw = core_hw + 6.5
            priority = 2.2 if kind == "highway" else 2.0
        elif kind == "alley":
            core_hw = half_w + 0.4
            grade_hw = core_hw + 5.5
            priority = 1.0
        else:  # footpath
            core_hw = half_w + 0.1
            grade_hw = core_hw + 5.0
            priority = 0.6

        road_entries.append({
            "id": road["id"],
            "kind": kind,
            "surface": surface,
            "half_w": half_w,
            "sidewalk_w": sidewalk_w,
            "core_hw": core_hw,
            "grade_hw": grade_hw,
            "priority": priority,
            "pts": pts,
            "v_heights": v_heights,
        })

    # Cluster shared junction vertices across distinct roads (<= 2.5m) so intersections share one level height
    all_verts = []
    for ri, re in enumerate(road_entries):
        for vi, p in enumerate(re["pts"]):
            all_verts.append((ri, vi, p[0], p[1], re["priority"], re["half_w"], re["core_hw"]))

    parent = list(range(len(all_verts)))

    def _uf_find(a: int) -> int:
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    def _uf_union(a: int, b: int) -> None:
        ra, rb = _uf_find(a), _uf_find(b)
        if ra != rb:
            parent[rb] = ra

    for i in range(len(all_verts)):
        ri, _, xi, zi, _, _, _ = all_verts[i]
        for j in range(i + 1, len(all_verts)):
            rj, _, xj, zj, _, _, _ = all_verts[j]
            if ri == rj:
                continue
            if math.hypot(xi - xj, zi - zj) <= 2.5:
                _uf_union(i, j)

    clusters_map: dict[int, list[int]] = {}
    for idx in range(len(all_verts)):
        r = _uf_find(idx)
        clusters_map.setdefault(r, []).append(idx)

    junction_clusters = []
    clustered_vertex_keys = set()
    for members in clusters_map.values():
        road_ids_in_cluster = {all_verts[m][0] for m in members}
        if len(road_ids_in_cluster) >= 2:
            junction_clusters.append(members)
            for m in members:
                clustered_vertex_keys.add((all_verts[m][0], all_verts[m][1]))

    # Detect endpoint T-junctions where a road endpoint touches another road segment without a shared vertex
    t_junction_links = []
    for ri, re in enumerate(road_entries):
        for vi in (0, len(re["pts"]) - 1):
            if (ri, vi) in clustered_vertex_keys:
                continue
            px, pz = re["pts"][vi]
            best = None
            for rj, other in enumerate(road_entries):
                if rj == ri or other["priority"] < re["priority"]:
                    continue
                opts = other["pts"]
                for k in range(len(opts) - 1):
                    ax, az = opts[k]
                    bx, bz = opts[k + 1]
                    abx, abz = bx - ax, bz - az
                    l2 = abx * abx + abz * abz
                    if l2 < 1e-8:
                        continue
                    t = max(0.0, min(1.0, ((px - ax) * abx + (pz - az) * abz) / l2))
                    d = math.hypot(px - (ax + t * abx), pz - (az + t * abz))
                    if d <= other["half_w"] + 1.0:
                        if best is None or d < best[0]:
                            best = (d, rj, k, t)
            if best is not None:
                _, rj, k, t = best
                t_junction_links.append((ri, vi, rj, k, t))
                clustered_vertex_keys.add((ri, vi))

    # Helper to synchronize junction clusters (and pin vertices inside plazas)
    def _sync_junctions() -> list[tuple[float, float, float, float]]:
        aprons = []
        for members in junction_clusters:
            w_sum = 0.0
            h_sum = 0.0
            xs_c = []
            zs_c = []
            max_hw = 0.0
            has_vehicular = False
            for m in members:
                ri, vi, mx, mz, prio, hw, _ = all_verts[m]
                w_sum += prio
                h_sum += prio * road_entries[ri]["v_heights"][vi]
                xs_c.append(mx)
                zs_c.append(mz)
                max_hw = max(max_hw, hw)
                if road_entries[ri]["kind"] in {"main_road", "side_street", "highway", "alley"}:
                    has_vehicular = True
            jh = h_sum / max(w_sum, 1e-6)
            for m in members:
                ri, vi, _, _, _, _, _ = all_verts[m]
                road_entries[ri]["v_heights"][vi] = jh
            if has_vehicular:
                aprons.append((sum(xs_c) / len(xs_c), sum(zs_c) / len(zs_c), jh, max_hw))
        for ri, vi, rj, k, t in t_junction_links:
            ovh = road_entries[rj]["v_heights"]
            jh = ovh[k] + t * (ovh[k + 1] - ovh[k])
            road_entries[ri]["v_heights"][vi] = jh
        if plaza_pad_records:
            for re in road_entries:
                for vi, (px, pz) in enumerate(re["pts"]):
                    ix = int(round(np.clip(px / world_size, 0.0, 1.0) * (res - 1)))
                    iz = int(round(np.clip(pz / world_size, 0.0, 1.0) * (res - 1)))
                    for target_plaza_h, plaza_sdf in plaza_pad_records:
                        if plaza_sdf[iz, ix] <= 0.5:
                            re["v_heights"][vi] = target_plaza_h
        return aprons

    # Smooth longitudinal profiles while keeping junctions locked so roads slope naturally without bumps or cross-tilt
    junction_aprons = _sync_junctions()
    for _ in range(14):
        for ri, re in enumerate(road_entries):
            vh = re["v_heights"]
            if len(vh) >= 3:
                smoothed = [vh[0]]
                for vi in range(1, len(vh) - 1):
                    if (ri, vi) in clustered_vertex_keys:
                        smoothed.append(vh[vi])
                    else:
                        smoothed.append(0.25 * vh[vi - 1] + 0.50 * vh[vi] + 0.25 * vh[vi + 1])
                smoothed.append(vh[-1])
                if (ri, 0) not in clustered_vertex_keys:
                    smoothed[0] = 0.72 * vh[0] + 0.28 * vh[1]
                if (ri, len(vh) - 1) not in clustered_vertex_keys:
                    smoothed[-1] = 0.72 * vh[-1] + 0.28 * vh[-2]
                re["v_heights"] = smoothed
        junction_aprons = _sync_junctions()

    # Build unified, distance-weighted road height field + corridor protection mask + splatmap layers
    road_num = np.zeros((res, res), dtype=np.float64)
    road_den = np.zeros((res, res), dtype=np.float64)
    road_max_w = np.zeros((res, res), dtype=np.float64)
    road_edge_dist = np.full((res, res), 1e9, dtype=np.float64)
    road_corridor_protected = np.zeros((res, res), dtype=bool)
    level_road_num = np.zeros((res, res), dtype=np.float64)
    level_road_den = np.zeros((res, res), dtype=np.float64)
    level_road_w = np.zeros((res, res), dtype=np.float64)
    level_road_enforce_w = np.zeros((res, res), dtype=np.float64)

    for re in road_entries:
        pts = re["pts"]
        vh = re["v_heights"]
        half_w = re["half_w"]
        sidewalk_w = re["sidewalk_w"]
        core_hw = re["core_hw"]
        grade_hw = re["grade_hw"]
        kind = re["kind"]
        surface = re["surface"]
        priority = re["priority"]

        seg_min_dist = np.full((res, res), 1e9, dtype=np.float64)
        seg_proj_h = np.copy(heights)
        for i in range(len(pts) - 1):
            ax, az = pts[i][0], pts[i][1]
            bx, bz = pts[i + 1][0], pts[i + 1][1]
            ha, hb = vh[i], vh[i + 1]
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

        grade_w = 1.0 - _smoothstep(core_hw, grade_hw, seg_min_dist)
        dist_bias = 1.0 / (0.12 + np.power(np.maximum(0.0, seg_min_dist / max(half_w, 1.0)), 3.0))
        eff_w = priority * grade_w * dist_bias
        road_num += seg_proj_h * eff_w
        road_den += eff_w
        road_max_w = np.maximum(road_max_w, grade_w)
        road_mask_all = np.maximum(road_mask_all, grade_w)

        if kind in {"main_road", "side_street", "highway", "alley"}:
            road_edge_dist = np.minimum(road_edge_dist, np.maximum(0.0, seg_min_dist - core_hw))
            lw = 1.0 - _smoothstep(core_hw, grade_hw, seg_min_dist)
            # Dominant centerline weight prevents adjacent road slopes from tilting a road edge
            l_eff = priority * lw * dist_bias
            level_road_num += seg_proj_h * l_eff
            level_road_den += l_eff
            level_road_w = np.maximum(level_road_w, lw)
            if kind in {"main_road", "side_street", "highway"}:
                road_corridor_protected |= (seg_min_dist <= core_hw + 0.5)
                ew = 1.0 - _smoothstep(core_hw + 0.3, core_hw + 3.0, seg_min_dist)
            else:
                road_corridor_protected |= (seg_min_dist <= half_w + 0.4)
                ew = 1.0 - _smoothstep(half_w + 0.25, half_w + 2.5, seg_min_dist)
            level_road_enforce_w = np.maximum(level_road_enforce_w, ew)

        # Paint splatmap layers (Pipeline v3/v4: razor-sharp boundary stop! Zero concrete/cobble bleed into grass corners!)
        if kind in {"main_road", "side_street", "highway"}:
            if is_v4:
                core_mask = 1.0 - _smoothstep(max(0.4, half_w - 0.36), max(0.5, half_w - 0.12), seg_min_dist)
            else:
                core_mask = 1.0 - _smoothstep(max(0.4, half_w - 0.12), half_w + 0.04, seg_min_dist)
            if sidewalk_w > 0.0:
                if is_v4:
                    # Keep terrain sidewalk splat strictly tucked inside 3D Sidewalks_AllRoads_3D meshes so zero halo bleeds into grass corners
                    sw_inner = _smoothstep(half_w + 0.24, half_w + 0.48, seg_min_dist)
                    sw_outer = 1.0 - _smoothstep(half_w + sidewalk_w - 0.58, half_w + sidewalk_w - 0.18, seg_min_dist)
                    sidewalk_mask = sw_inner * sw_outer
                    splat_b = np.maximum(splat_b, sidewalk_mask * 0.88)
                else:
                    sw_inner = _smoothstep(half_w + 0.06, half_w + 0.18, seg_min_dist)
                    sw_outer = 1.0 - _smoothstep(half_w + sidewalk_w - 0.14, half_w + sidewalk_w + 0.04, seg_min_dist)
                    sidewalk_mask = sw_inner * sw_outer
                    splat_b = np.maximum(splat_b, sidewalk_mask * 0.94)
            elif kind == "highway":
                # Gravel embankment shoulder along highway edges (asphalt R wins on carriageway)
                sh_mask = 1.0 - _smoothstep(half_w + 0.05, half_w + 1.5, seg_min_dist)
                splat_a = np.maximum(splat_a, sh_mask * 0.48)
            if surface == "asphalt" or kind == "highway":
                splat_r = np.maximum(splat_r, core_mask)
            elif surface in {"cobble", "concrete"}:
                splat_b = np.maximum(splat_b, core_mask)
            else:
                splat_a = np.maximum(splat_a, core_mask)
        elif kind in {"alley", "plaza"}:
            if is_v4:
                core_mask = 1.0 - _smoothstep(max(0.4, half_w - 0.32), max(0.5, half_w - 0.08), seg_min_dist)
            else:
                core_mask = 1.0 - _smoothstep(max(0.4, half_w - 0.16), half_w + 0.06, seg_min_dist)
            if surface == "asphalt":
                splat_r = np.maximum(splat_r, core_mask)
            else:
                splat_b = np.maximum(splat_b, core_mask * 0.95)
            if not is_v4 or surface == "gravel":
                shoulder = 1.0 - _smoothstep(half_w + 0.15, half_w + 1.1, seg_min_dist)
                splat_a = np.maximum(splat_a, shoulder * (0.16 if is_v4 else 0.25))
        else:  # footpath
            core_mask = 1.0 - _smoothstep(max(0.4, half_w - 0.35), half_w + 0.25, seg_min_dist)
            splat_a = np.maximum(splat_a, core_mask * 0.92)

    has_road_w = road_den > 1e-8
    road_target_h = np.where(has_road_w, road_num / np.maximum(road_den, 1e-8), heights)
    # Apply level intersection aprons so crossing roads never twist against each other's longitudinal grade
    for jx, jz, jh, max_hw in junction_aprons:
        d_j = np.hypot(wx - jx, wz - jz)
        j_r = max_hw + 1.2
        jw = 1.0 - _smoothstep(j_r, j_r + 8.0, d_j)
        road_target_h = road_target_h * (1.0 - jw) + jh * jw

    heights = heights * (1.0 - road_max_w) + road_target_h * road_max_w

    # Pure level road reference surface for seamless pavedZone aprons and final cross-slope enforcement
    has_level_w = level_road_den > 1e-8
    level_road_target_h = np.where(has_level_w, level_road_num / np.maximum(level_road_den, 1e-8), heights)
    for jx, jz, jh, max_hw in junction_aprons:
        d_j = np.hypot(wx - jx, wz - jz)
        j_r = max_hw + 1.2
        jw = 1.0 - _smoothstep(j_r, j_r + 8.0, d_j)
        level_road_target_h = level_road_target_h * (1.0 - jw) + jh * jw
    road_graded_heights = np.where(level_road_w >= 0.999, level_road_target_h, heights)

    # 3. Guarantee flat pads for ALL POIs (applied AFTER roads so building bases are 100% millimeter-flat,
    #    while protecting road carriageway+sidewalk corridors from one-sided pad-skirt tilt)
    pad_metadata = {"pois": {}, "playerSpawns": {}, "exfils": {}}
    poi_pad_records = []
    poi_target_by_id = {}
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
        # Strict flat zone = footprint + pad_buffer; smooth blend outside without tilting neighboring road corridors
        flat_w = (1.0 - _smoothstep(pad_buffer, pad_buffer + pad_blend, sdf)) * (~road_corridor_protected)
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
        poi_target_by_id[poi["id"]] = round(target_h, 4)
        pad_metadata["pois"][poi["id"]] = {
            "center": [cx, cz],
            "footprintMeters": [fw, fd],
            "rotationY": rot,
            "padElevationMeters": round(target_h, 4),
        }

    # Re-enforce exact flatness for every plaza & POI pad (handles any neighboring blend overlap)
    for target_plaza_h, plaza_sdf in plaza_pad_records:
        heights[plaza_sdf <= 0.5] = target_plaza_h
    for _, target_h, sdf, _, _ in poi_pad_records:
        heights[sdf <= pad_buffer] = target_h

    # Pre-compute pavedZone target elevations BEFORE archetypeBuildings so every building inside a pavedZone
    # gets the exact yard elevation (zero sunken craters around yard sheds/garages — Issue #72!)
    paved_zones = data.get("pavedZones") or []
    arch_to_pz: dict[str, str] = {}
    paved_zone_plans = []
    pz_target_by_id: dict[str, float] = {}
    if paved_zones:
        for pz in paved_zones:
            pzid = pz["id"]
            pcx, pcz = float(pz["center"][0]), float(pz["center"][1])
            psw, psd = float(pz["sizeMeters"][0]), float(pz["sizeMeters"][1])
            prot = float(pz.get("rotationY", 0.0))
            psurf = str(pz.get("surface", "asphalt")).lower()
            poly = pz.get("polygon")
            linked_poi = pz.get("linkedPoiId")
            for cid in pz.get("containedBuildingIds") or []:
                arch_to_pz[cid] = pzid
            if poly and len(poly) >= 3:
                pz_sdf = _polygon_sdf(wx, wz, poly, max_band=14.0)
                poly_pts = [(float(p[0]), float(p[1])) for p in poly]
                sample_pts = poly_pts + [(pcx, pcz)]
                mean_h = sum(_sample_height_bilinear(heights, world_size, sx, sz) for sx, sz in sample_pts) / len(sample_pts)
                local_h = round(mean_h * 20.0) / 20.0
                # Sample adjacent road-ring heights along the polygon perimeter & accessDriveways so pavedZones
                # never lock far above/below bordering streets (eliminates cliff edges!).
                perim_road_hs = []
                n_poly = len(poly_pts)
                for pi in range(n_poly):
                    ax_, az_ = poly_pts[pi]
                    bx_, bz_ = poly_pts[(pi + 1) % n_poly]
                    plen = math.hypot(bx_ - ax_, bz_ - az_)
                    steps = max(2, int(round(plen / 3.5)))
                    for s in range(steps + 1):
                        sx_ = ax_ + (bx_ - ax_) * (s / steps)
                        sz_ = az_ + (bz_ - az_) * (s / steps)
                        ix = int(round(np.clip(sx_ / world_size, 0.0, 1.0) * (res - 1)))
                        iz = int(round(np.clip(sz_ / world_size, 0.0, 1.0) * (res - 1)))
                        if road_edge_dist[iz, ix] <= 10.0:
                            perim_road_hs.append(float(road_graded_heights[iz, ix]))
                for drv in pz.get("accessDriveways") or []:
                    ds = drv.get("start")
                    if ds and len(ds) >= 2:
                        ix = int(round(np.clip(float(ds[0]) / world_size, 0.0, 1.0) * (res - 1)))
                        iz = int(round(np.clip(float(ds[1]) / world_size, 0.0, 1.0) * (res - 1)))
                        perim_road_hs.append(float(road_graded_heights[iz, ix]))
            else:
                pz_sdf = _oriented_rect_sdf(wx, wz, pcx, pcz, psw * 0.5, psd * 0.5, prot)
                local_h = round(_sample_height_bilinear(heights, world_size, pcx, pcz) * 20.0) / 20.0
                perim_road_hs = []
            if perim_road_hs:
                road_med_h = float(np.median(perim_road_hs))
                # Anchor pavedZone strictly to bordering road median so yard ramps stay gentle (<= 10°)
                target_pz_h = road_med_h
            elif linked_poi and linked_poi in poi_target_by_id:
                poi_h = float(poi_target_by_id[linked_poi])
                target_pz_h = poi_h if abs(local_h - poi_h) <= 1.2 else local_h
            else:
                target_pz_h = local_h
            target_pz_h = round(float(np.clip(target_pz_h, 0.5, max_elev - 0.5)) * 20.0) / 20.0
            target_pz_h = float(np.clip(target_pz_h, 0.5, max_elev - 0.5))
            pz_target_by_id[pzid] = target_pz_h
            paved_zone_plans.append({
                "id": pzid,
                "center": [pcx, pcz],
                "sizeMeters": [psw, psd],
                "rotationY": prot,
                "surface": psurf,
                "polygon": poly,
                "sdf": pz_sdf,
                "target_h": target_pz_h,
            })

        # Align every POI belonging to a pavedZone (linkedPoiId, containedBuildingIds, or center inside polygon/OBB)
        # to target_pz_h so zero POIs float on a tall plinth or sit sunken below their own plaza/yard.
        poi_by_id = {p["id"]: p for p in data.get("pois", [])}
        poi_to_pz_h: dict[str, float] = {}
        for pz in paved_zones:
            th_pz = pz_target_by_id[pz["id"]]
            lp = pz.get("linkedPoiId")
            if lp and lp in poi_by_id and lp not in poi_to_pz_h:
                poi_to_pz_h[lp] = th_pz
            for cid in pz.get("containedBuildingIds") or []:
                if cid in poi_by_id and cid not in poi_to_pz_h:
                    poi_to_pz_h[cid] = th_pz
        for plan in paved_zone_plans:
            pz_sdf = plan["sdf"]
            th_pz = plan["target_h"]
            for poi in data.get("pois", []):
                pid = poi["id"]
                if pid in poi_to_pz_h:
                    continue
                pcx_i = int(round(np.clip(float(poi["center"][0]) / world_size, 0.0, 1.0) * (res - 1)))
                pcz_i = int(round(np.clip(float(poi["center"][1]) / world_size, 0.0, 1.0) * (res - 1)))
                if pz_sdf[pcz_i, pcx_i] <= 0.0:
                    poi_to_pz_h[pid] = th_pz

        snapped_any_poi = False
        for i, (pid, cur_h, sdf, fw, fd) in enumerate(poi_pad_records):
            if pid not in poi_to_pz_h:
                continue
            if poi_by_id[pid].get("padElevationOverride") is not None:
                continue
            target_pz_h = float(poi_to_pz_h[pid])
            if abs(cur_h - target_pz_h) > 0.05:
                flat_w = (1.0 - _smoothstep(pad_buffer, pad_buffer + pad_blend, sdf)) * (~road_corridor_protected)
                heights = heights * (1.0 - flat_w) + target_pz_h * flat_w
                heights[sdf <= pad_buffer] = target_pz_h
                poi_pad_records[i] = (pid, target_pz_h, sdf, fw, fd)
                poi_target_by_id[pid] = round(target_pz_h, 4)
                pad_metadata["pois"][pid]["padElevationMeters"] = round(target_pz_h, 4)
                snapped_any_poi = True
        if snapped_any_poi:
            for target_plaza_h, plaza_sdf in plaza_pad_records:
                heights[plaza_sdf <= 0.5] = target_plaza_h
            for _, target_h, sdf, _, _ in poi_pad_records:
                heights[sdf <= pad_buffer] = target_h

    # 3b. Guarantee millimeter-flat pads for ALL Pipeline v4 archetypeBuildings (without disturbing POI/plaza pads)
    poi_protected = np.zeros((res, res), dtype=bool)
    for _, _, sdf, _, _ in poi_pad_records:
        poi_protected |= (sdf <= pad_buffer + 0.5)
    for _, plaza_sdf in plaza_pad_records:
        poi_protected |= (plaza_sdf <= 1.0)

    arch_buildings = data.get("archetypeBuildings") or []
    arch_pad_buffer = 1.6
    arch_pad_blend = 9.0
    arch_pad_records = []
    if arch_buildings:
        pad_metadata["archetypeBuildings"] = {}
        arch_blend_num = np.zeros((res, res), dtype=np.float64)
        arch_blend_den = np.zeros((res, res), dtype=np.float64)
        arch_blend_max_w = np.zeros((res, res), dtype=np.float64)
        for ab in arch_buildings:
            aid = ab["id"]
            cx, cz = float(ab["center"][0]), float(ab["center"][1])
            fw, fd = float(ab["footprintMeters"][0]), float(ab["footprintMeters"][1])
            rot = float(ab.get("rotationY", 0.0))
            override = ab.get("padElevationOverride")
            pzid = ab.get("pavedZoneId") or arch_to_pz.get(aid)
            if override is not None:
                target_h = float(override)
            elif pzid and pzid in pz_target_by_id:
                target_h = pz_target_by_id[pzid]
            else:
                # Sample center + 4 footprint corners + front driveway/walkway ends; favor upper-middle grade
                # so freestanding slope houses never sit deeply buried on the uphill side (Issue #72!)
                sample_pts = [(cx, cz)] + _obb_corners_world(cx, cz, fw * 0.5, fd * 0.5, rot)
                for key in ("driveway", "walkway"):
                    acc = ab.get(key)
                    if isinstance(acc, dict) and acc.get("end"):
                        sample_pts.append((float(acc["end"][0]), float(acc["end"][1])))
                samples = [_sample_height_bilinear(heights, world_size, sx, sz) for sx, sz in sample_pts]
                sampled = float(np.percentile(samples, 65.0))
                target_h = round(sampled * 20.0) / 20.0
            target_h = float(np.clip(target_h, 0.5, max_elev - 0.5))
            sdf = _oriented_rect_sdf(wx, wz, cx, cz, fw * 0.5, fd * 0.5, rot)
            flat_w = 1.0 - _smoothstep(arch_pad_buffer, arch_pad_buffer + arch_pad_blend, sdf)
            # Symmetric distance-weighted blending across neighboring lots so house B never pulls a step
            # right up against house A's pad buffer (keeps inter-house slopes smooth and eliminates pits!).
            dist_beyond = np.maximum(0.0, sdf - arch_pad_buffer)
            eff_w = flat_w / (0.05 + dist_beyond * dist_beyond)
            arch_blend_num += target_h * eff_w
            arch_blend_den += eff_w
            arch_blend_max_w = np.maximum(arch_blend_max_w, flat_w)
            # Pipeline v4: ZERO blurry concrete-to-grass halo around residential houses! Lawns stay 100% grass right up to foundation.
            if not is_v4:
                pad_paint = 1.0 - _smoothstep(max(0.0, arch_pad_buffer - 0.9), arch_pad_buffer + 0.25, sdf)
                splat_b = np.maximum(splat_b, pad_paint * 0.55)
            arch_pad_records.append((aid, target_h, sdf, fw, fd))
            pad_metadata["archetypeBuildings"][aid] = {
                "center": [cx, cz],
                "footprintMeters": [fw, fd],
                "rotationY": rot,
                "padElevationMeters": round(target_h, 4),
            }
        arch_target_field = np.where(arch_blend_den > 1e-8, arch_blend_num / np.maximum(arch_blend_den, 1e-8), heights)
        apply_arch_w = arch_blend_max_w * (~poi_protected) * (~road_corridor_protected)
        heights = heights * (1.0 - apply_arch_w) + arch_target_field * apply_arch_w
        # Re-enforce exact flatness across all archetype, POI, and plaza pads
        for _, target_h, sdf, _, _ in arch_pad_records:
            heights[(sdf <= arch_pad_buffer) & (~poi_protected)] = target_h
        for target_plaza_h, plaza_sdf in plaza_pad_records:
            heights[plaza_sdf <= 0.5] = target_plaza_h
        for _, target_h, sdf, _, _ in poi_pad_records:
            heights[sdf <= pad_buffer] = target_h

    # Protect all building & plaza pads from subsequent spawn, exfil, pavedZone, road-fix, and micro-relief edits
    pad_protected = np.copy(poi_protected)
    for _, _, sdf, _, _ in arch_pad_records:
        pad_protected |= (sdf <= arch_pad_buffer + 0.5)
    # Never let road protection punch into a building pad
    road_corridor_protected &= (~pad_protected)

    # 4. Gently flatten player spawns & exfil zones (radius + 3m) without disturbing building pads or road corridors
    for sp in data.get("playerSpawns", []):
        sx, sz = float(sp["position"][0]), float(sp["position"][1])
        th = round(_sample_height_bilinear(heights, world_size, sx, sz) * 20.0) / 20.0
        dist = np.hypot(wx - sx, wz - sz)
        w = (1.0 - _smoothstep(3.5, 9.0, dist)) * (~pad_protected) * (~road_corridor_protected)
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
        w = (1.0 - _smoothstep(erad + 2.0, erad + 8.0, dist)) * (~pad_protected) * (~road_corridor_protected)
        heights = heights * (1.0 - w) + th * w
        gravel_m = 1.0 - _smoothstep(erad, erad + 2.5, dist)
        splat_a = np.maximum(splat_a, gravel_m * 0.78)
        pad_metadata["exfils"][ex["id"]] = {
            "position": [exx, exz],
            "elevationMeters": round(_sample_height_bilinear(heights, world_size, exx, exz), 4),
        }

    # 4a. Issue #197: Embed quiet_edge exfil bunker portals realistically inside a vegetated earth mound/berm
    # wrapping behind and beside the portal while keeping the front approach lane & trigger zone completely flat!
    roads_for_exfil = data.get("roads", [])
    for ex in data.get("exfils", []):
        if str(ex.get("kind", "")).lower() == "loud_early":
            continue
        exx, exz = float(ex["position"][0]), float(ex["position"][1])
        erad = float(ex.get("radiusMeters", 4.0))
        base_h = _sample_height_bilinear(heights, world_size, exx, exz)

        # Match WorldCompilerEditor.SpawnExtractionZones exact inwardDir logic (within 36m of road endpoint)
        in_dx, in_dz = 300.0 - exx, 300.0 - exz
        in_len = math.hypot(in_dx, in_dz)
        if in_len > 1e-4:
            in_dx, in_dz = in_dx / in_len, in_dz / in_len
        else:
            in_dx, in_dz = 0.0, 1.0
        best_end_d = 36.0
        for rd in roads_for_exfil:
            if rd.get("kind") not in ("main_road", "side_street", "highway"):
                continue
            pts = rd.get("points", [])
            if len(pts) < 2:
                continue
            p0, p1 = pts[0], pts[1]
            d0 = math.hypot(exx - float(p0[0]), exz - float(p0[1]))
            if d0 < best_end_d:
                ddx, ddz = float(p1[0]) - float(p0[0]), float(p1[1]) - float(p0[1])
                dl = math.hypot(ddx, ddz)
                if dl > 1e-4:
                    best_end_d = d0
                    in_dx, in_dz = ddx / dl, ddz / dl
            pN, pPm = pts[-1], pts[-2]
            dN = math.hypot(exx - float(pN[0]), exz - float(pN[1]))
            if dN < best_end_d:
                ddx, ddz = float(pPm[0]) - float(pN[0]), float(pPm[1]) - float(pN[1])
                dl = math.hypot(ddx, ddz)
                if dl > 1e-4:
                    best_end_d = dN
                    in_dx, in_dz = ddx / dl, ddz / dl

        # Portal sits at local -3.4m along inwardDir; berm faces BACKWARD (-inwardDir)
        back_dx, back_dz = -in_dx, -in_dz
        right_dx, right_dz = -in_dz, in_dx
        px = exx + back_dx * 3.4
        pz = exz + back_dz * 3.4

        # Local coords relative to portal threshold: u > 0 is behind portal face, v is lateral
        rel_x = wx - px
        rel_z = wz - pz
        u = rel_x * back_dx + rel_z * back_dz
        v = np.abs(rel_x * right_dx + rel_z * right_dz)

        # Elliptical bunker berm behind the headwall (natural ~32-38° grassy embankment; flat front keeps approach & door 100% open!)
        berm_u = (u - 11.0) / 18.0
        berm_v = v / 22.0
        ell_d = np.hypot(berm_u, berm_v)
        berm_profile = 1.0 - _smoothstep(0.28, 1.0, ell_d)
        rear_gate = _smoothstep(1.0, 9.5, u)
        side_hug = _smoothstep(4.5, 11.0, v) * _smoothstep(-1.5, 6.5, u) * (1.0 - _smoothstep(11.0, 21.0, v)) * (1.0 - _smoothstep(10.0, 21.0, u))
        berm_shape = np.maximum(berm_profile * rear_gate, side_hug * 0.56)
        exfil_clear = _smoothstep(erad + 0.8, erad + 5.5, np.hypot(wx - exx, wz - exz))
        # Subtle organic bumpiness so earth mound feels natural rather than mathematical
        mound_noise = _fbm_noise(nx, nz, world_size, 18.0, seed + 19701)
        mound_h = (5.3 + mound_noise * 0.8) * berm_shape * exfil_clear
        berm_mask = (~pad_protected) & (~road_corridor_protected)
        target_berm_h = np.maximum(heights, base_h + mound_h)
        heights = np.where(berm_mask & (mound_h > 0.01), np.minimum(max_elev - 0.5, target_berm_h), heights)
        # Subtle turf/soil darkening on mound flanks
        splat_a = np.maximum(splat_a, np.clip(berm_shape * exfil_clear * 0.38, 0.0, 0.45))

    # 4b. Flatten & splat explicit Pipeline v4 pavedZones (polygon or OBB, smooth driveway apron flush to roads!)
    paved_zone_mask = np.zeros((res, res), dtype=bool)
    paved_zone_interior = np.zeros((res, res), dtype=bool)
    if paved_zone_plans:
        pad_metadata["pavedZones"] = {}
        # Pure linear-clamped apron (15.0m) minimizes peak slope (1.0/15.0 vs 1.5/9.5 for smoothstep!)
        pz_road_apron_w = np.clip(road_edge_dist / 15.0, 0.0, 1.0)
        for plan in paved_zone_plans:
            pzid = plan["id"]
            pz_sdf = plan["sdf"]
            target_pz_h = plan["target_h"]
            psurf = plan["surface"]
            poly = plan["polygon"]
            # Inside the yard interior keep exact target_pz_h; within ~15.0m of any carriageway+sidewalk edge,
            # ramp smoothly to meet the level road corridor flush (zero step/cliff & zero tilted road!).
            pz_target_field = road_graded_heights * (1.0 - pz_road_apron_w) + target_pz_h * pz_road_apron_w
            pz_w = (1.0 - _smoothstep(0.5, 14.0, pz_sdf)) * (~pad_protected) * (~road_corridor_protected)
            heights = heights * (1.0 - pz_w) + pz_target_field * pz_w
            inside_pz = (pz_sdf <= 0.4) & (~pad_protected) & (~road_corridor_protected)
            heights[inside_pz] = pz_target_field[inside_pz]
            paved_zone_mask |= (pz_sdf <= 1.5)
            paved_zone_interior |= (pz_sdf <= 4.0)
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
                "center": plan["center"],
                "sizeMeters": plan["sizeMeters"],
                "rotationY": plan["rotationY"],
                "surface": psurf,
                "elevationMeters": round(target_pz_h, 4),
            }
            if poly and len(poly) >= 3:
                meta_entry["polygon"] = poly
            pad_metadata["pavedZones"][pzid] = meta_entry

    # 4b-rail. Gently level & gravel-ballast multi-track rail corridors (e.g. Map05 6-track freight yard)
    rail_tracks = sf_cfg.get("railTracks") or []
    rail_corridor_mask = np.zeros((res, res), dtype=bool)
    if rail_tracks:
        rail_min_d = np.full((res, res), 1e9, dtype=np.float64)
        for rt in rail_tracks:
            rpts = rt["points"]
            for i in range(len(rpts) - 1):
                d = _dist_to_segment(wx, wz, float(rpts[i][0]), float(rpts[i][1]), float(rpts[i + 1][0]), float(rpts[i + 1][1]))
                rail_min_d = np.minimum(rail_min_d, d)
        if len(rail_tracks) >= 2:
            sorted_tracks = sorted(rail_tracks, key=lambda tr: sum(float(p[0]) for p in tr["points"]) / max(len(tr["points"]), 1))
            west_pts = sorted_tracks[0]["points"]
            east_pts = sorted_tracks[-1]["points"]
            pad_lat = float(sorted_tracks[0].get("widthMeters", 4.4)) * 0.5 + 2.8
            rail_poly = [[float(p[0]) - pad_lat, float(p[1])] for p in west_pts] + [[float(p[0]) + pad_lat, float(p[1])] for p in reversed(east_pts)]
            rail_sdf = _polygon_sdf(wx, wz, rail_poly, max_band=8.0)
        else:
            pad_lat = float(rail_tracks[0].get("widthMeters", 4.4)) * 0.5 + 2.0
            rail_sdf = rail_min_d - pad_lat
        rail_corridor_mask = rail_sdf <= 1.2
        rail_paint = 1.0 - _smoothstep(-0.35, 0.9, rail_sdf)
        splat_a = np.maximum(splat_a, rail_paint * 0.96)
        # Smooth crosswise elevation inside the rail corridor so neighboring tracks sit on one flat ballast bed
        rail_w = (1.0 - _smoothstep(0.0, 7.5, rail_sdf)) * (~pad_protected) * (~road_corridor_protected)
        rail_inside = rail_sdf <= 0.0
        if np.any(rail_inside):
            target_rail_h = round(float(np.median(heights[rail_inside])) * 20.0) / 20.0
            heights = heights * (1.0 - rail_w * 0.65) + target_rail_h * (rail_w * 0.65)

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
            lot_w = (1.0 - _smoothstep(0.5, 9.5, lot_sdf)) * (~pad_protected) * (~road_corridor_protected)
            heights = heights * (1.0 - lot_w) + lot_h * lot_w
            inside_lot = (lot_sdf <= 0.4) & (~pad_protected) & (~road_corridor_protected)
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
    open_meadow_mask = (~pad_protected) & (~paved_zone_mask) & (~parking_lot_mask) & (~rail_corridor_mask) & (road_mask_all < 0.08)
    micro_relief = _fbm_noise(nx, nz, world_size, 26.0, seed + 51507) * 0.16
    meadow_fade = np.clip(1.0 - road_mask_all * 2.5, 0.0, 1.0) * (~pad_protected) * (~paved_zone_mask) * (~parking_lot_mask) * (~rail_corridor_mask)
    heights = np.clip(heights + micro_relief * meadow_fade, 0.5, max_elev - 0.5)

    # Final safety pass: enforce level road carriageway+sidewalk corridors with smooth shoulder transition (strictly outside building pads)
    enforce_w = level_road_enforce_w * (~pad_protected)
    heights = heights * (1.0 - enforce_w) + level_road_target_h * enforce_w
    enforce_road = road_corridor_protected & (~pad_protected)
    heights[enforce_road] = level_road_target_h[enforce_road]

    # Final safety re-enforcement for all flat pads so quantization/blends never introduce drift
    if arch_pad_records:
        for _, target_h, sdf, _, _ in arch_pad_records:
            heights[(sdf <= arch_pad_buffer) & (~poi_protected)] = target_h
    for target_plaza_h, plaza_sdf in plaza_pad_records:
        heights[plaza_sdf <= 0.5] = target_plaza_h
    for _, target_h, sdf, _, _ in poi_pad_records:
        heights[sdf <= pad_buffer] = target_h

    # Post-enforcement Laplace relaxation inside pavedZone aprons (strictly outside flat pads & protected roads)
    # eliminates any residual slope kink/cliff between building pads, plazas, and adjacent roads!
    if paved_zone_plans:
        relax_mask = paved_zone_interior & (~pad_protected) & (~road_corridor_protected)
        relax_mask[0, :] = False
        relax_mask[-1, :] = False
        relax_mask[:, 0] = False
        relax_mask[:, -1] = False
        if np.any(relax_mask):
            for _ in range(90):
                avg_nb = 0.25 * (
                    heights[:-2, 1:-1] + heights[2:, 1:-1]
                    + heights[1:-1, :-2] + heights[1:-1, 2:]
                )
                sub_m = relax_mask[1:-1, 1:-1]
                heights[1:-1, 1:-1] = np.where(sub_m, avg_nb, heights[1:-1, 1:-1])

    # Re-apply waterway channel floor AFTER road grading so bridge spans never retain earthen dams
    # while abutments/banks outside whw + 5.0m remain flush with road heights (never double-carves).
    if waterway_carve_records and pre_road_waterway_heights is not None:
        channel_mask_all = np.zeros((res, res), dtype=np.float64)
        for min_d, whw in waterway_carve_records:
            channel_w = 1.0 - _smoothstep(whw * 0.72, whw + 5.0, min_d)
            channel_mask_all = np.maximum(channel_mask_all, channel_w)
        apply_ch = channel_mask_all * (~pad_protected)
        bed_target = np.minimum(heights, pre_road_waterway_heights)
        heights = heights * (1.0 - apply_ch) + bed_target * apply_ch
        heights = np.clip(heights, 0.5, max_elev - 0.5)

    # Refresh spawn & exfil elevations after final road enforcement
    for sp in data.get("playerSpawns", []):
        sx, sz = float(sp["position"][0]), float(sp["position"][1])
        pad_metadata["playerSpawns"][sp["id"]]["elevationMeters"] = round(
            _sample_height_bilinear(heights, world_size, sx, sz), 4
        )
    for ex in data.get("exfils", []):
        exx, exz = float(ex["position"][0]), float(ex["position"][1])
        pad_metadata["exfils"][ex["id"]]["elevationMeters"] = round(
            _sample_height_bilinear(heights, world_size, exx, exz), 4
        )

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
