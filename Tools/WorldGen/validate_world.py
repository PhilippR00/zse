"""
ZSE WorldGen — Macro World Validator
Validates a sector's world_master.json (and generated terrain_heightmap.raw if present):
  - Required fields, coordinate bounds & district integrity
  - Zero POI / flat-pad overlaps (oriented bounding boxes with buffer)
  - Minimum distances: playerSpawn <-> Exfil, playerSpawn <-> Main POI, Exfil edge placement
  - Antidote distribution (>= 2 antidote-eligible POIs across >= 2 districts)
  - Road & footpath network connectivity + 100% POI / Spawn / Exfil access
  - Terrain verification (when terrain_heightmap.raw exists):
      * Exact 16-bit heightmap resolution
      * Every POI footprint is millimeter-flat (delta <= 0.05m)
      * Every road & footpath slope < 32 deg (Unity NavMesh safe)
      * Every spawn & exfil slope < 15 deg

Usage:
  python Tools/WorldGen/validate_world.py <path/to/world_master.json>
"""

import json
import math
import sys
from collections import deque
from pathlib import Path

import numpy as np


def _obb_axes_and_corners(cx: float, cz: float, hw: float, hd: float, rot_deg: float):
    """Matches Unity Y-rotation & generate_terrain._oriented_rect_sdf convention."""
    rad = math.radians(rot_deg)
    c, s = math.cos(rad), math.sin(rad)
    ux, uz = c, -s
    vx, vz = s, c
    corners = [
        (cx + sx * hw * ux + sz * hd * vx, cz + sx * hw * uz + sz * hd * vz)
        for sx, sz in ((-1.0, -1.0), (1.0, -1.0), (1.0, 1.0), (-1.0, 1.0))
    ]
    return [(ux, uz), (vx, vz)], corners


def _point_in_obb(px: float, pz: float, cx: float, cz: float, hw: float, hd: float, rot_deg: float) -> bool:
    rad = math.radians(rot_deg)
    c, s = math.cos(rad), math.sin(rad)
    dx, dz = px - cx, pz - cz
    lx = dx * c - dz * s
    lz = dx * s + dz * c
    return abs(lx) <= hw and abs(lz) <= hd


def _obb_min_dist_to_roads(cx: float, cz: float, hw: float, hd: float, rot_deg: float, roads: list) -> float:
    """Exact minimum 2D clearance from an OBB perimeter to any road carriage edge (0.0 if intersecting)."""
    _, corners = _obb_axes_and_corners(cx, cz, hw, hd, rot_deg)
    edges = [(corners[i], corners[(i + 1) % 4]) for i in range(4)]
    best = 1e9
    for road in roads:
        half_w = float(road["widthMeters"]) * 0.5
        pts = road["points"]
        for i in range(len(pts) - 1):
            a = (float(pts[i][0]), float(pts[i][1]))
            b = (float(pts[i + 1][0]), float(pts[i + 1][1]))
            if _point_in_obb(a[0], a[1], cx, cz, hw, hd, rot_deg) or _point_in_obb(b[0], b[1], cx, cz, hw, hd, rot_deg):
                return 0.0
            for e1, e2 in edges:
                d = _segments_distance(e1, e2, a, b) - half_w
                if d < best:
                    best = d
    return max(0.0, best)


def _sidewalk_width(kind: str) -> float:
    if kind == "main_road":
        return 2.4
    if kind == "side_street":
        return 1.8
    return 0.0


def _point_in_polygon(px: float, pz: float, poly: list) -> bool:
    inside = False
    n = len(poly)
    for i in range(n):
        x1, z1 = float(poly[i][0]), float(poly[i][1])
        x2, z2 = float(poly[(i + 1) % n][0]), float(poly[(i + 1) % n][1])
        if (z1 > pz) != (z2 > pz):
            denom = z2 - z1
            if abs(denom) > 1e-12:
                x_int = x1 + (pz - z1) * (x2 - x1) / denom
                if px < x_int:
                    inside = not inside
    return inside


def _polygon_edge_dist(px: float, pz: float, poly: list) -> float:
    best = 1e9
    n = len(poly)
    for i in range(n):
        a, b = poly[i], poly[(i + 1) % n]
        d = _point_to_segment_dist(px, pz, float(a[0]), float(a[1]), float(b[0]), float(b[1]))
        if d < best:
            best = d
    return best


def _polygon_signed_dist(px: float, pz: float, poly: list) -> float:
    """<= 0 inside polygon, > 0 outside polygon."""
    d = _polygon_edge_dist(px, pz, poly)
    return -d if _point_in_polygon(px, pz, poly) else d


def _paved_zone_polygon(pz: dict) -> list:
    poly = pz.get("polygon")
    if poly and len(poly) >= 3:
        return [(float(p[0]), float(p[1])) for p in poly]
    cx, cz = float(pz["center"][0]), float(pz["center"][1])
    hw, hd = float(pz["sizeMeters"][0]) * 0.5, float(pz["sizeMeters"][1]) * 0.5
    rot = float(pz.get("rotationY", 0.0))
    _, corners = _obb_axes_and_corners(cx, cz, hw, hd, rot)
    return corners


def _polygon_min_dist_to_road_edge(poly: list, road: dict) -> float:
    """Minimum 2D distance from polygon perimeter/interior to road carriageway edge (0.0 if flush/overlapping)."""
    half_w = float(road["widthMeters"]) * 0.5
    pts = road["points"]
    best = 1e9
    n = len(poly)
    for i in range(n):
        e1 = (float(poly[i][0]), float(poly[i][1]))
        e2 = (float(poly[(i + 1) % n][0]), float(poly[(i + 1) % n][1]))
        for j in range(len(pts) - 1):
            a = (float(pts[j][0]), float(pts[j][1]))
            b = (float(pts[j + 1][0]), float(pts[j + 1][1]))
            if _point_in_polygon(a[0], a[1], poly) or _point_in_polygon(b[0], b[1], poly):
                return 0.0
            d = _segments_distance(e1, e2, a, b) - half_w
            if d < best:
                best = d
    return max(0.0, best)


def _polygon_min_dist_to_roads(poly: list, roads: list) -> float:
    if not roads:
        return 1e9
    return min(_polygon_min_dist_to_road_edge(poly, r) for r in roads)


def _polygons_overlap(p1: list, p2: list, edge_tol: float = 0.05) -> bool:
    """True when two simple 2D polygons have positive-area overlap (ignoring flush shared edges)."""
    for x, z in p1:
        if _point_in_polygon(x, z, p2) and _polygon_edge_dist(x, z, p2) > edge_tol:
            return True
    for x, z in p2:
        if _point_in_polygon(x, z, p1) and _polygon_edge_dist(x, z, p1) > edge_tol:
            return True

    def _ccw(p, q, r):
        return (r[1] - p[1]) * (q[0] - p[0]) > (q[1] - p[1]) * (r[0] - p[0])

    n1, n2 = len(p1), len(p2)
    for i in range(n1):
        a1, a2 = p1[i], p1[(i + 1) % n1]
        for j in range(n2):
            b1, b2 = p2[j], p2[(j + 1) % n2]
            if (_ccw(a1, b1, b2) != _ccw(a2, b1, b2)) and (_ccw(a1, a2, b1) != _ccw(a1, a2, b2)):
                if (
                    _point_to_segment_dist(a1[0], a1[1], b1[0], b1[1], b2[0], b2[1]) > edge_tol
                    and _point_to_segment_dist(a2[0], a2[1], b1[0], b1[1], b2[0], b2[1]) > edge_tol
                    and _point_to_segment_dist(b1[0], b1[1], a1[0], a1[1], a2[0], a2[1]) > edge_tol
                    and _point_to_segment_dist(b2[0], b2[1], a1[0], a1[1], a2[0], a2[1]) > edge_tol
                ):
                    return True
    # Check centroid of each clipped-bbox edge midpoint sample for identical/crossing rects
    if n1 >= 3 and n2 >= 3:
        cx1 = sum(p[0] for p in p1) / n1
        cz1 = sum(p[1] for p in p1) / n1
        cx2 = sum(p[0] for p in p2) / n2
        cz2 = sum(p[1] for p in p2) / n2
        if _point_in_polygon(cx1, cz1, p2) and _polygon_edge_dist(cx1, cz1, p2) > edge_tol:
            return True
        if _point_in_polygon(cx2, cz2, p1) and _polygon_edge_dist(cx2, cz2, p1) > edge_tol:
            return True
    return False


def _obb_signed_dist_to_road(cx: float, cz: float, hw: float, hd: float, rot_deg: float, road: dict) -> float:
    """Signed 2D clearance from an OBB to a road carriage edge (< 0 means intruding into carriageway)."""
    _, corners = _obb_axes_and_corners(cx, cz, hw, hd, rot_deg)
    edges = [(corners[i], corners[(i + 1) % 4]) for i in range(4)]
    rhw = float(road["widthMeters"]) * 0.5
    pts = road["points"]
    best = 1e9
    for i in range(len(pts) - 1):
        a = (float(pts[i][0]), float(pts[i][1]))
        b = (float(pts[i + 1][0]), float(pts[i + 1][1]))
        if _point_in_obb(a[0], a[1], cx, cz, hw, hd, rot_deg) or _point_in_obb(b[0], b[1], cx, cz, hw, hd, rot_deg):
            return -rhw
        for e1, e2 in edges:
            d = _segments_distance(e1, e2, a, b) - rhw
            if d < best:
                best = d
    return best


def _sample_height_bilinear_vw(heights: np.ndarray, world_size: float, x: float, z: float) -> float:
    res = heights.shape[0]
    u = float(np.clip(x / world_size, 0.0, 1.0)) * (res - 1)
    v = float(np.clip(z / world_size, 0.0, 1.0)) * (res - 1)
    ix0 = int(math.floor(u))
    iz0 = int(math.floor(v))
    ix1 = min(ix0 + 1, res - 1)
    iz1 = min(iz0 + 1, res - 1)
    tx = u - ix0
    tz = v - iz0
    return float(
        (heights[iz0, ix0] * (1.0 - tx) + heights[iz0, ix1] * tx) * (1.0 - tz)
        + (heights[iz1, ix0] * (1.0 - tx) + heights[iz1, ix1] * tx) * tz
    )


def _obbs_overlap(a, b) -> bool:
    """Separating Axis Theorem test for two 2D oriented bounding boxes."""
    axes_a, corners_a = _obb_axes_and_corners(*a)
    axes_b, corners_b = _obb_axes_and_corners(*b)
    for ax, az in axes_a + axes_b:
        proj_a = [p[0] * ax + p[1] * az for p in corners_a]
        proj_b = [p[0] * ax + p[1] * az for p in corners_b]
        if max(proj_a) <= min(proj_b) or max(proj_b) <= min(proj_a):
            return False
    return True


def _point_to_segment_dist(px: float, pz: float, ax: float, az: float, bx: float, bz: float) -> float:
    abx, abz = bx - ax, bz - az
    len_sq = abx * abx + abz * abz
    if len_sq < 1e-8:
        return math.hypot(px - ax, pz - az)
    t = max(0.0, min(1.0, ((px - ax) * abx + (pz - az) * abz) / len_sq))
    return math.hypot(px - (ax + t * abx), pz - (az + t * abz))


def _segments_distance(a1, a2, b1, b2) -> float:
    """Exact minimum 2D distance between segments a1-a2 and b1-b2."""
    def ccw(p, q, r):
        return (r[1] - p[1]) * (q[0] - p[0]) > (q[1] - p[1]) * (r[0] - p[0])

    def intersect(p1, p2, p3, p4):
        return (ccw(p1, p3, p4) != ccw(p2, p3, p4)) and (ccw(p1, p2, p3) != ccw(p1, p2, p4))

    if intersect(a1, a2, b1, b2):
        return 0.0
    return min(
        _point_to_segment_dist(a1[0], a1[1], b1[0], b1[1], b2[0], b2[1]),
        _point_to_segment_dist(a2[0], a2[1], b1[0], b1[1], b2[0], b2[1]),
        _point_to_segment_dist(b1[0], b1[1], a1[0], a1[1], a2[0], a2[1]),
        _point_to_segment_dist(b2[0], b2[1], a1[0], a1[1], a2[0], a2[1]),
    )


def _min_dist_to_roads(px: float, pz: float, roads: list) -> float:
    best = 1e9
    for road in roads:
        half_w = float(road["widthMeters"]) * 0.5
        pts = road["points"]
        for i in range(len(pts) - 1):
            d = _point_to_segment_dist(px, pz, pts[i][0], pts[i][1], pts[i + 1][0], pts[i + 1][1]) - half_w
            if d < best:
                best = d
    return max(0.0, best)


def _sidewalk_width(kind: str) -> float:
    if kind == "main_road":
        return 2.4
    if kind == "side_street":
        return 1.8
    return 0.0


def _point_in_polygon(px: float, pz: float, poly: list) -> bool:
    inside = False
    n = len(poly)
    for i in range(n):
        x1, z1 = float(poly[i][0]), float(poly[i][1])
        x2, z2 = float(poly[(i + 1) % n][0]), float(poly[(i + 1) % n][1])
        if (z1 > pz) != (z2 > pz):
            denom = z2 - z1
            if abs(denom) > 1e-12:
                x_int = x1 + (pz - z1) * (x2 - x1) / denom
                if px < x_int:
                    inside = not inside
    return inside


def _polygon_edge_dist(px: float, pz: float, poly: list) -> float:
    best = 1e9
    n = len(poly)
    for i in range(n):
        a, b = poly[i], poly[(i + 1) % n]
        d = _point_to_segment_dist(px, pz, float(a[0]), float(a[1]), float(b[0]), float(b[1]))
        if d < best:
            best = d
    return best


def _polygon_signed_dist(px: float, pz: float, poly: list) -> float:
    """<= 0 inside polygon, > 0 outside polygon."""
    d = _polygon_edge_dist(px, pz, poly)
    return -d if _point_in_polygon(px, pz, poly) else d


def _paved_zone_polygon(pz: dict) -> list:
    poly = pz.get("polygon")
    if poly and len(poly) >= 3:
        return [(float(p[0]), float(p[1])) for p in poly]
    cx, cz = float(pz["center"][0]), float(pz["center"][1])
    hw, hd = float(pz["sizeMeters"][0]) * 0.5, float(pz["sizeMeters"][1]) * 0.5
    rot = float(pz.get("rotationY", 0.0))
    _, corners = _obb_axes_and_corners(cx, cz, hw, hd, rot)
    return corners


def _polygon_min_dist_to_road_edge(poly: list, road: dict) -> float:
    """Minimum 2D distance from polygon perimeter/interior to road carriageway edge (0.0 if flush/overlapping)."""
    half_w = float(road["widthMeters"]) * 0.5
    pts = road["points"]
    best = 1e9
    n = len(poly)
    for i in range(n):
        e1 = (float(poly[i][0]), float(poly[i][1]))
        e2 = (float(poly[(i + 1) % n][0]), float(poly[(i + 1) % n][1]))
        for j in range(len(pts) - 1):
            a = (float(pts[j][0]), float(pts[j][1]))
            b = (float(pts[j + 1][0]), float(pts[j + 1][1]))
            if _point_in_polygon(a[0], a[1], poly) or _point_in_polygon(b[0], b[1], poly):
                return 0.0
            d = _segments_distance(e1, e2, a, b) - half_w
            if d < best:
                best = d
    return max(0.0, best)


def _polygon_min_dist_to_roads(poly: list, roads: list) -> float:
    if not roads:
        return 1e9
    return min(_polygon_min_dist_to_road_edge(poly, r) for r in roads)


_DIR_OFFSETS = {"N": (0, 1), "E": (1, 0), "S": (0, -1), "W": (-1, 0)}


def _flip_dir(d: str, mirror_x: bool, mirror_z: bool) -> str:
    up = d.upper()
    if mirror_x:
        up = {"E": "W", "W": "E"}.get(up, up)
    if mirror_z:
        up = {"N": "S", "S": "N"}.get(up, up)
    return up


def _rot_local_pt(lx: float, lz: float, rot_deg: float) -> tuple[float, float]:
    rad = math.radians(rot_deg)
    c, s = math.cos(rad), math.sin(rad)
    return lx * c + lz * s, -lx * s + lz * c


def _inv_rot_pt(wx: float, wz: float, cx: float, cz: float, rot_deg: float) -> tuple[float, float]:
    rad = math.radians(rot_deg)
    c, s = math.cos(rad), math.sin(rad)
    dx, dz = wx - cx, wz - cz
    return dx * c - dz * s, dx * s + dz * c


def _seg_clip_obb(
    a: tuple[float, float],
    b: tuple[float, float],
    cx: float,
    cz: float,
    hw: float,
    hd: float,
    rot_deg: float,
    pad: float = 0.0,
) -> tuple[bool, float]:
    """Liang-Barsky clip of segment a-b against an oriented rectangle padded by `pad`."""
    p0x, p0z = _inv_rot_pt(a[0], a[1], cx, cz, rot_deg)
    p1x, p1z = _inv_rot_pt(b[0], b[1], cx, cz, rot_deg)
    dx, dz = p1x - p0x, p1z - p0z
    t0, t1 = 0.0, 1.0
    hx, hz = hw + pad, hd + pad
    for p, q in ((-dx, p0x + hx), (dx, hx - p0x), (-dz, p0z + hz), (dz, hz - p0z)):
        if abs(p) < 1e-9:
            if q < 0.0:
                return False, 0.0
        else:
            r = q / p
            if p < 0.0:
                if r > t1:
                    return False, 0.0
                if r > t0:
                    t0 = r
            else:
                if r < t0:
                    return False, 0.0
                if r < t1:
                    t1 = r
    if t1 > t0:
        return True, (t1 - t0) * math.hypot(dx, dz)
    return False, 0.0


def _walkway_polyline(wk: dict) -> list[tuple[float, float]]:
    pts_raw = wk.get("points")
    if isinstance(pts_raw, list) and len(pts_raw) >= 2:
        return [(float(p[0]), float(p[1])) for p in pts_raw]
    return [
        (float(wk["start"][0]), float(wk["start"][1])),
        (float(wk["end"][0]), float(wk["end"][1])),
    ]


def _load_mirrored_building_f0(
    building_path: Path,
    obj: dict,
    cache: dict[str, dict],
) -> tuple[list[dict], list[tuple[float, float, float, float, float]]] | tuple[None, None]:
    if not building_path.exists():
        return None, None
    key = str(building_path)
    adata = cache.get(key)
    if adata is None:
        adata = json.loads(building_path.read_text(encoding="utf-8"))
        cache[key] = adata
    gw = int(adata["gridWidth"])
    gd = int(adata["gridDepth"])
    cs = float(adata["gridCellSizeMeters"])
    ox, oz = -gw * cs * 0.5, -gd * cs * 0.5
    mx = bool(obj.get("mirrorX", False))
    mz = bool(obj.get("mirrorZ", False))
    cx, cz = float(obj["center"][0]), float(obj["center"][1])
    rot = float(obj.get("rotationY", 0.0))

    fl0 = adata["floors"][0]
    tiles = fl0["tiles"]
    tile_rects = []
    for z in range(gd):
        sz = gd - 1 - z if mz else z
        for x in range(gw):
            sx = gw - 1 - x if mx else x
            if tiles[sz][sx] == "0":
                continue
            lx = ox + (x + 0.5) * cs
            lz = oz + (z + 0.5) * cs
            rx, rz = _rot_local_pt(lx, lz, rot)
            tile_rects.append((cx + rx, cz + rz, cs * 0.5, cs * 0.5, rot))

    doors = []
    for op in fl0.get("openings") or []:
        if op.get("kind") != "D_EXT":
            continue
        x = gw - 1 - int(op["x"]) if mx else int(op["x"])
        z = gd - 1 - int(op["z"]) if mz else int(op["z"])
        dr = _flip_dir(str(op["dir"]), mx, mz)
        dx, dz = _DIR_OFFSETS[dr]
        lx = ox + (x + 0.5 + dx * 0.5) * cs
        lz = oz + (z + 0.5 + dz * 0.5) * cs
        rx, rz = _rot_local_pt(lx, lz, rot)
        nx, nz = _rot_local_pt(float(dx), float(dz), rot)
        doors.append({
            "pos": (cx + rx, cz + rz),
            "norm": (nx, nz),
            "label": str(op.get("label", "")),
        })
    return doors, tile_rects


def validate_world(world_json_path: Path, check_terrain: bool = True) -> dict:
    data = json.loads(world_json_path.read_text(encoding="utf-8"))
    errors = []
    warnings = []

    required_top = [
        "schemaVersion", "sectorId", "sceneName", "displayName",
        "worldSizeMeters", "seed", "balancing", "terrain",
        "districts", "roads", "pois", "playerSpawns", "exfils",
    ]
    for key in required_top:
        if key not in data:
            errors.append(f"Pflichtfeld '{key}' fehlt in {world_json_path.name}.")

    if errors:
        return {"passed": False, "errors": errors, "warnings": warnings, "stats": {}}

    world_size = float(data["worldSizeMeters"])
    if world_size < 400.0 or world_size > 1200.0:
        errors.append(f"worldSizeMeters={world_size} außerhalb des Groß-Map-Rahmens (400..1200m).")

    bal = data["balancing"]
    raid_dur = int(bal.get("raidDurationSeconds", 0))
    inf_timer = float(bal.get("infectionTimerSeconds", 0.0))
    if world_size >= 600.0 and raid_dur < 1200:
        warnings.append(f"Raid-Dauer {raid_dur}s ist für {world_size:.0f}m-Map kurz (Empfehlung >= 1500s / 25 Min).")
    if world_size >= 600.0 and inf_timer < 300.0:
        warnings.append(f"Infektions-Timer {inf_timer}s ist für {world_size:.0f}m-Map kurz (Empfehlung >= 360s).")

    tcfg = data["terrain"]
    pad_buf = float(tcfg.get("flatPadBufferMeters", 2.5))
    edge_margin = 16.0

    # Districts
    districts = data["districts"]
    district_ids = set()
    if len(districts) < 4:
        errors.append(f"Mindestens 4 taktische Teilbereiche (districts) erforderlich, gefunden: {len(districts)}.")
    for dist in districts:
        did = dist["id"]
        if did in district_ids:
            errors.append(f"Doppelte districtId '{did}'.")
        district_ids.add(did)

    # Roads connectivity
    roads = data["roads"]
    if len(roads) < 3:
        errors.append(f"Zu wenige Straßen/Wege ({len(roads)}, Minimum 3).")

    # Build road-to-road adjacency
    road_adj = {i: set() for i in range(len(roads))}
    for i in range(len(roads)):
        pts_i = roads[i]["points"]
        hw_i = float(roads[i]["widthMeters"]) * 0.5
        for j in range(i + 1, len(roads)):
            pts_j = roads[j]["points"]
            hw_j = float(roads[j]["widthMeters"]) * 0.5
            threshold = hw_i + hw_j + 4.5
            connected = False
            for a in range(len(pts_i) - 1):
                for b in range(len(pts_j) - 1):
                    if _segments_distance(pts_i[a], pts_i[a + 1], pts_j[b], pts_j[b + 1]) <= threshold:
                        connected = True
                        break
                if connected:
                    break
            if connected:
                road_adj[i].add(j)
                road_adj[j].add(i)

    roads_connected = True
    if roads:
        seen = {0}
        q = deque([0])
        while q:
            cur = q.popleft()
            for nxt in road_adj[cur]:
                if nxt not in seen:
                    seen.add(nxt)
                    q.append(nxt)
        if len(seen) < len(roads):
            roads_connected = False
            disconnected = [roads[i]["id"] for i in range(len(roads)) if i not in seen]
            errors.append(f"Straßen-/Pfadnetz ist nicht zusammenhängend! Isoliert: {disconnected}")

    # POIs: bounds, district refs, overlaps, road access, antidote distribution
    pois = data["pois"]
    poi_ids = set()
    poi_obbs = []
    main_pois = []
    secondary_pois = []
    antidote_districts = set()
    antidote_count = 0

    for poi in pois:
        pid = poi["id"]
        if pid in poi_ids:
            errors.append(f"Doppelte POI-ID '{pid}'.")
        poi_ids.add(pid)

        if poi["districtId"] not in district_ids:
            errors.append(f"POI '{pid}' referenziert unbekannten District '{poi['districtId']}'.")

        cx, cz = float(poi["center"][0]), float(poi["center"][1])
        fw, fd = float(poi["footprintMeters"][0]), float(poi["footprintMeters"][1])
        rot = float(poi.get("rotationY", 0.0))
        if rot not in (0.0, 90.0, 180.0, 270.0):
            errors.append(f"POI '{pid}': rotationY={rot} muss Vielfaches von 90° für das 2m-Kit sein.")

        rad_bound = max(fw, fd) * 0.5 + pad_buf
        if cx - rad_bound < edge_margin or cx + rad_bound > world_size - edge_margin or \
           cz - rad_bound < edge_margin or cz + rad_bound > world_size - edge_margin:
            errors.append(f"POI '{pid}' bei ({cx},{cz}) liegt zu nah am Kartenrand (Mindestabstand {edge_margin}m).")

        obb = (cx, cz, fw * 0.5 + pad_buf, fd * 0.5 + pad_buf, rot)
        for other_id, other_obb in poi_obbs:
            if _obbs_overlap(obb, other_obb):
                errors.append(f"Flat-Pad-Kollision zwischen POI '{pid}' und POI '{other_id}'!")
        poi_obbs.append((pid, obb))

        # Distance from POI perimeter to nearest road
        edge_dist = max(0.0, _min_dist_to_roads(cx, cz, roads) - max(fw, fd) * 0.5)
        if edge_dist > 34.0:
            errors.append(f"POI '{pid}' ist {edge_dist:.1f}m von der nächsten Straße/Pfad entfernt (Limit 34m).")

        # Hard clearance check: no POI may intrude into any road carriageway or sidewalk
        for road in roads:
            rkind = road["kind"]
            if rkind == "plaza":
                continue
            if rkind in {"main_road", "side_street", "highway"}:
                req_clr = _sidewalk_width(rkind) + 0.15
            elif rkind == "alley":
                req_clr = 0.80
            else:
                continue
            clr = _obb_signed_dist_to_road(cx, cz, fw * 0.5, fd * 0.5, rot, road)
            if clr < req_clr:
                errors.append(
                    f"POI '{pid}' ragt zu nah an/in Straße '{road['id']}' ({rkind}: Abstand {clr:.2f}m < {req_clr:.2f}m)!"
                )

        if poi["tier"] == "main":
            main_pois.append(poi)
        else:
            secondary_pois.append(poi)

        if poi.get("antidoteEligible"):
            antidote_count += 1
            antidote_districts.add(poi["districtId"])

    if len(main_pois) < 3:
        errors.append(f"Zu wenige Haupt-POIs ({len(main_pois)}, Minimum 3 für 600m-Map).")
    if len(secondary_pois) < 4:
        warnings.append(f"Nur {len(secondary_pois)} Neben-POIs (Empfehlung 5–7 für 600m-Map).")
    if antidote_count < 2 or len(antidote_districts) < 2:
        errors.append(
            f"Gegenmittel-Verteilung unzureichend: {antidote_count} POIs in {len(antidote_districts)} Districts (Minimum >= 2 POIs in >= 2 Districts)."
        )

    # Exfils
    exfils = data["exfils"]
    quiet_exfils = [e for e in exfils if e["kind"] == "quiet_edge"]
    loud_exfils = [e for e in exfils if e["kind"] == "loud_early"]
    if len(quiet_exfils) < 2:
        errors.append(f"Mindestens 2 ruhige Rand-Extraktionen (quiet_edge) erforderlich, gefunden: {len(quiet_exfils)}.")
    if len(loud_exfils) < 1:
        errors.append(f"Mindestens 1 laute Kurz-Extraktion (loud_early) erforderlich, gefunden: {len(loud_exfils)}.")

    for ex in exfils:
        exx, exz = float(ex["position"][0]), float(ex["position"][1])
        if exx < 10.0 or exx > world_size - 10.0 or exz < 10.0 or exz > world_size - 10.0:
            errors.append(f"Exfil '{ex['id']}' liegt außerhalb der spielbaren Welt.")
        dist_edge = min(exx, world_size - exx, exz, world_size - exz)
        if ex["kind"] == "quiet_edge" and dist_edge > 95.0:
            warnings.append(f"Ruhiger Rand-Exfil '{ex['id']}' liegt {dist_edge:.0f}m vom Rand entfernt.")
        if ex["kind"] == "loud_early" and float(ex.get("alarmNoiseRadiusMeters", 0.0)) < 40.0:
            errors.append(f"Lauter Exfil '{ex['id']}' hat zu kleinen Alarm-Radius (< 40m).")
        road_d = _min_dist_to_roads(exx, exz, roads)
        if road_d > 30.0:
            errors.append(f"Exfil '{ex['id']}' ist {road_d:.1f}m von der nächsten Straße/Pfad entfernt (Limit 30m).")

    # Player Spawns
    spawns = data["playerSpawns"]
    if len(spawns) < 3:
        errors.append(f"Mindestens 3 Player-Spawns erforderlich, gefunden: {len(spawns)}.")

    min_spawn_quiet = max(140.0, world_size * 0.30)
    min_spawn_loud = max(100.0, world_size * 0.18)
    min_spawn_to_exfil_observed = 1e9

    for sp in spawns:
        sx, sz = float(sp["position"][0]), float(sp["position"][1])
        if sp["districtId"] not in district_ids:
            errors.append(f"Spawn '{sp['id']}' referenziert unbekannten District '{sp['districtId']}'.")
        if sx < 12.0 or sx > world_size - 12.0 or sz < 12.0 or sz > world_size - 12.0:
            errors.append(f"Spawn '{sp['id']}' liegt zu nah am Kartenrand.")

        road_d = _min_dist_to_roads(sx, sz, roads)
        if road_d > 30.0:
            errors.append(f"Spawn '{sp['id']}' ist {road_d:.1f}m von der nächsten Straße/Pfad entfernt (Limit 30m).")

        for ex in exfils:
            d = math.hypot(sx - ex["position"][0], sz - ex["position"][1])
            min_spawn_to_exfil_observed = min(min_spawn_to_exfil_observed, d)
            req_d = min_spawn_quiet if ex["kind"] == "quiet_edge" else min_spawn_loud
            if d < req_d:
                errors.append(
                    f"Spawn '{sp['id']}' ist nur {d:.1f}m von Exfil '{ex['id']}' entfernt (Minimum {req_d:.0f}m)."
                )

        for poi in main_pois:
            pcx, pcz = float(poi["center"][0]), float(poi["center"][1])
            prad = max(float(poi["footprintMeters"][0]), float(poi["footprintMeters"][1])) * 0.5
            d = math.hypot(sx - pcx, sz - pcz) - prad
            if d < 35.0:
                errors.append(
                    f"Spawn '{sp['id']}' liegt nur {d:.1f}m neben Haupt-POI '{poi['id']}' (Minimum 35m gegen Spawn-Kill)."
                )

    # Pipeline v4: pavedZones, archetypeBuildings, cadastre & storytellingVignettes (optional for backward compatibility)
    roads_by_id = {r["id"]: r for r in roads}
    pois_by_id = {p["id"]: p for p in pois}
    paved_zones = data.get("pavedZones") or []
    arch_buildings = data.get("archetypeBuildings") or []
    arch_by_id = {ab["id"]: ab for ab in arch_buildings}

    pz_ids = set()
    contained_arch_ids = set()
    max_paved_road_gap = 0.0
    max_lot_sidewalk_gap = 0.0
    max_driveway_road_gap = 0.0
    lot_count = 0
    driveway_count = 0

    for pz in paved_zones:
        pzid = pz["id"]
        if pzid in pz_ids:
            errors.append(f"Doppelte pavedZone-ID '{pzid}'.")
        pz_ids.add(pzid)
        linked = pz.get("linkedPoiId")
        if linked is not None and linked not in poi_ids:
            errors.append(f"pavedZone '{pzid}' referenziert unbekannte linkedPoiId '{linked}'.")

        border_style = pz.get("borderStyle")
        if border_style is not None:
            valid_border_styles = ("chainlink", "metal_mesh", "metal_wall", "low_wall", "hedge")
            if border_style not in valid_border_styles:
                errors.append(
                    f"pavedZone '{pzid}' hat ungültigen borderStyle '{border_style}' (erlaubt: {', '.join(valid_border_styles)})."
                )
            elif pz.get("borderFence") is False:
                errors.append(
                    f"pavedZone '{pzid}' setzt borderStyle='{border_style}', aber borderFence ist false."
                )

        raw_poly = pz.get("polygon")
        if raw_poly is not None:
            if len(raw_poly) < 3:
                errors.append(f"pavedZone '{pzid}' polygon benötigt mindestens 3 Eckpunkte.")
                continue
            for vx, vz in raw_poly:
                if float(vx) < 0.0 or float(vx) > world_size or float(vz) < 0.0 or float(vz) > world_size:
                    errors.append(f"pavedZone '{pzid}' Polygon-Punkt ({vx}, {vz}) liegt außerhalb der Weltgrenzen.")
                    break
        else:
            pcx, pcz = float(pz["center"][0]), float(pz["center"][1])
            psw, psd = float(pz["sizeMeters"][0]), float(pz["sizeMeters"][1])
            if pcx - psw * 0.5 < 0.0 or pcx + psw * 0.5 > world_size or pcz - psd * 0.5 < 0.0 or pcz + psd * 0.5 > world_size:
                errors.append(f"pavedZone '{pzid}' ragt über den Kartenrand hinaus.")

        pz_poly = _paved_zone_polygon(pz)

        # 1. Hard check: pavedZone MUST be flush with a road carriageway edge (<= 0.50m gap!)
        min_road_gap = _polygon_min_dist_to_roads(pz_poly, roads)
        max_paved_road_gap = max(max_paved_road_gap, min_road_gap)
        if min_road_gap > 0.50:
            errors.append(
                f"pavedZone '{pzid}' ist nicht straßenbündig (Abstand zur Fahrbahnkante {min_road_gap:.2f}m > 0.50m)!"
            )

        for arid in pz.get("accessRoadIds") or []:
            if arid not in roads_by_id:
                errors.append(f"pavedZone '{pzid}' referenziert unbekannte accessRoadId '{arid}'.")
            else:
                agap = _polygon_min_dist_to_road_edge(pz_poly, roads_by_id[arid])
                max_paved_road_gap = max(max_paved_road_gap, agap)
                if agap > 0.50:
                    errors.append(
                        f"pavedZone '{pzid}' ist nicht bündig zu accessRoad '{arid}' ({agap:.2f}m > 0.50m)!"
                    )

        # 2. Hard check: every building in containedBuildingIds + linkedPoiId must lie fully inside the pavedZone (tol 0.25m)
        check_inside = list(pz.get("containedBuildingIds") or [])
        for cid in check_inside:
            if cid in arch_by_id:
                contained_arch_ids.add(cid)
            elif cid not in pois_by_id:
                errors.append(f"pavedZone '{pzid}' referenziert unbekannte containedBuildingId '{cid}'.")
        if linked is not None and linked not in check_inside:
            check_inside.append(linked)

        for cid in check_inside:
            obj = pois_by_id.get(cid) or arch_by_id.get(cid)
            if obj is None:
                continue
            ocx, ocz = float(obj["center"][0]), float(obj["center"][1])
            ohw, ohd = float(obj["footprintMeters"][0]) * 0.5, float(obj["footprintMeters"][1]) * 0.5
            orot = float(obj.get("rotationY", 0.0))
            _, corners = _obb_axes_and_corners(ocx, ocz, ohw, ohd, orot)
            worst_sd = max(_polygon_signed_dist(cx_, cz_, pz_poly) for cx_, cz_ in corners)
            if worst_sd > 0.25:
                errors.append(
                    f"Gebäude '{cid}' liegt nicht vollständig in pavedZone '{pzid}' (Überstand {worst_sd:.2f}m > 0.25m)!"
                )

        # Hard check: every accessDriveway must reach a road (min(dist_start, dist_end) <= 2.5m)
        for drv in pz.get("accessDriveways") or []:
            ds, de = drv.get("start"), drv.get("end")
            if ds and de:
                d_s = _min_dist_to_roads(float(ds[0]), float(ds[1]), roads)
                d_e = _min_dist_to_roads(float(de[0]), float(de[1]), roads)
                if min(d_s, d_e) > 2.5:
                    errors.append(
                        f"accessDriveway '{drv.get('id')}' in pavedZone '{pzid}' erreicht keine Straße (start={d_s:.2f}m, end={d_e:.2f}m > 2.5m)!"
                    )

    # Hard check: zero overlap between any two pavedZones
    pz_polys = [(pz["id"], _paved_zone_polygon(pz)) for pz in paved_zones]
    for i in range(len(pz_polys)):
        for j in range(i + 1, len(pz_polys)):
            if _polygons_overlap(pz_polys[i][1], pz_polys[j][1]):
                errors.append(f"pavedZone-Überlappung zwischen '{pz_polys[i][0]}' und '{pz_polys[j][0]}'!")

    # Hard check: all silos must stand inside a pavedZone (0 silos on bare grass)
    sf_data = data.get("sectorFeatures") or {}
    for silo in sf_data.get("silos") or []:
        sx_, sz_ = float(silo["center"][0]), float(silo["center"][1])
        if not any(_point_in_polygon(sx_, sz_, poly) for _, poly in pz_polys):
            errors.append(f"Silo '{silo['id']}' bei ({sx_:.1f}, {sz_:.1f}) steht auf nackter Wiese außerhalb jeder pavedZone!")

    # Hard check: no pipeBridge segment may run parallel on top of a road (> 8.0m overlap)
    for pb in sf_data.get("pipeBridges") or []:
        pb_pts = pb.get("points") or []
        for i in range(len(pb_pts) - 1):
            a = (float(pb_pts[i][0]), float(pb_pts[i][1]))
            b = (float(pb_pts[i + 1][0]), float(pb_pts[i + 1][1]))
            dxp, dzp = b[0] - a[0], b[1] - a[1]
            lp = math.hypot(dxp, dzp)
            if lp < 1e-4:
                continue
            for road in roads:
                if road["kind"] not in {"main_road", "side_street", "highway", "alley"}:
                    continue
                rhw = float(road["widthMeters"]) * 0.5
                rpts = road["points"]
                for j in range(len(rpts) - 1):
                    c = (float(rpts[j][0]), float(rpts[j][1]))
                    d_ = (float(rpts[j + 1][0]), float(rpts[j + 1][1]))
                    dxr, dzr = d_[0] - c[0], d_[1] - c[1]
                    lr = math.hypot(dxr, dzr)
                    if lr < 1e-4:
                        continue
                    dot = abs((dxp * dxr + dzp * dzr) / (lp * lr))
                    if dot > 0.85 and _segments_distance(a, b, c, d_) < rhw + 2.0:
                        # Compute projected parallel overlap length onto road direction
                        ux, uz = dxr / lr, dzr / lr
                        pa0 = (a[0] - c[0]) * ux + (a[1] - c[1]) * uz
                        pa1 = (b[0] - c[0]) * ux + (b[1] - c[1]) * uz
                        ovl = max(0.0, min(lr, max(pa0, pa1)) - max(0.0, min(pa0, pa1)))
                        if ovl > 8.0:
                            errors.append(
                                f"pipeBridge '{pb['id']}' Segment {i} läuft {ovl:.1f}m parallel über Straße '{road['id']}' (dot={dot:.2f})!"
                            )

    arch_pad_buf = 1.6
    arch_ids = set()
    arch_obbs = []
    for ab in arch_buildings:
        aid = ab["id"]
        if aid in arch_ids or aid in poi_ids:
            errors.append(f"Doppelte Gebäude-ID '{aid}' in archetypeBuildings.")
        arch_ids.add(aid)
        if ab["districtId"] not in district_ids:
            errors.append(f"Archetype '{aid}' referenziert unbekannten District '{ab['districtId']}'.")
        cx, cz = float(ab["center"][0]), float(ab["center"][1])
        fw, fd = float(ab["footprintMeters"][0]), float(ab["footprintMeters"][1])
        rot = float(ab.get("rotationY", 0.0))
        rad_bound = max(fw, fd) * 0.5 + arch_pad_buf
        if cx - rad_bound < 12.0 or cx + rad_bound > world_size - 12.0 or \
           cz - rad_bound < 12.0 or cz + rad_bound > world_size - 12.0:
            errors.append(f"Archetype '{aid}' bei ({cx},{cz}) liegt zu nah am Kartenrand.")

        obb = (cx, cz, fw * 0.5 + arch_pad_buf, fd * 0.5 + arch_pad_buf, rot)
        for other_id, other_obb in poi_obbs:
            if _obbs_overlap(obb, other_obb):
                errors.append(f"Flat-Pad-Kollision zwischen Archetype '{aid}' und POI '{other_id}'!")
        for other_id, other_obb in arch_obbs:
            if _obbs_overlap(obb, other_obb):
                errors.append(f"Flat-Pad-Kollision zwischen Archetype '{aid}' und Archetype '{other_id}'!")
        arch_obbs.append((aid, obb))

        road_clearance = _obb_min_dist_to_roads(cx, cz, fw * 0.5, fd * 0.5, rot, roads)
        if road_clearance < 2.2:
            errors.append(f"Archetype '{aid}' liegt zu nah an einer Straße (Clearance {road_clearance:.2f}m < 2.2m).")
        if road_clearance > 30.0:
            errors.append(f"Archetype '{aid}' ist {road_clearance:.1f}m von der nächsten Straße entfernt (Limit 30m).")

        # Hard clearance check: no archetypeBuilding may intrude into any road carriageway or sidewalk
        for road in roads:
            rkind = road["kind"]
            if rkind == "plaza":
                continue
            if rkind in {"main_road", "side_street", "highway"}:
                req_clr = _sidewalk_width(rkind) + 0.15
            elif rkind == "alley":
                req_clr = 0.80
            else:
                continue
            clr = _obb_signed_dist_to_road(cx, cz, fw * 0.5, fd * 0.5, rot, road)
            if clr < req_clr:
                errors.append(
                    f"Archetype '{aid}' ragt zu nah an/in Straße '{road['id']}' ({rkind}: Abstand {clr:.2f}m < {req_clr:.2f}m)!"
                )

        for m in spawns + exfils:
            mx, mz = float(m["position"][0]), float(m["position"][1])
            d_m = math.hypot(cx - mx, cz - mz)
            if d_m < 14.0:
                errors.append(f"Archetype '{aid}' liegt zu nah an Marker '{m['id']}' ({d_m:.1f}m < 14m).")

    # 3. Hard cadastre check (lotPolygon, frontRoadId, driveway) for non-yard archetypeBuildings + optional POIs
    cadastre_targets = []
    for ab in arch_buildings:
        if ab["id"] not in contained_arch_ids:
            cadastre_targets.append((ab, True))  # required!
    for poi in pois:
        if poi.get("lotPolygon") is not None:
            cadastre_targets.append((poi, True))

    for obj, required in cadastre_targets:
        oid = obj["id"]
        lot_raw = obj.get("lotPolygon")
        if not lot_raw or len(lot_raw) < 4:
            if required:
                errors.append(f"Kataster-Parzelle fehlt oder hat < 4 Punkte bei '{oid}' (lotPolygon Pflicht außerhalb pavedZone).")
            continue
        lot_poly = [(float(p[0]), float(p[1])) for p in lot_raw]
        lot_count += 1

        # All 4 footprint corners must lie inside lotPolygon (tol 0.10m)
        ocx, ocz = float(obj["center"][0]), float(obj["center"][1])
        ohw, ohd = float(obj["footprintMeters"][0]) * 0.5, float(obj["footprintMeters"][1]) * 0.5
        orot = float(obj.get("rotationY", 0.0))
        _, corners = _obb_axes_and_corners(ocx, ocz, ohw, ohd, orot)
        worst_sd = max(_polygon_signed_dist(cx_, cz_, lot_poly) for cx_, cz_ in corners)
        if worst_sd > 0.10:
            errors.append(f"Gebäude '{oid}' ragt über sein lotPolygon hinaus (Überstand {worst_sd:.2f}m > 0.10m)!")

        # No lotPolygon vertex may intrude into ANY road carriageway
        for vx, vz in lot_poly:
            for road in roads:
                rhw = float(road["widthMeters"]) * 0.5
                rpts = road["points"]
                for i in range(len(rpts) - 1):
                    d_c = _point_to_segment_dist(vx, vz, float(rpts[i][0]), float(rpts[i][1]), float(rpts[i + 1][0]), float(rpts[i + 1][1]))
                    if d_c < rhw - 0.15:
                        errors.append(
                            f"Parzelle '{oid}' ragt mit Eckpunkt ({vx:.1f}, {vz:.1f}) in Fahrbahn '{road['id']}' ({d_c - rhw:.2f}m)!"
                        )
                        break

        # Front edge flush with frontRoadId outer sidewalk (<= 0.65m)
        frid = obj.get("frontRoadId")
        if not frid or frid not in roads_by_id:
            errors.append(f"Parzelle '{oid}' hat fehlende oder unbekannte frontRoadId '{frid}'.")
            continue
        froad = roads_by_id[frid]
        f_hw = float(froad["widthMeters"]) * 0.5
        f_sw = _sidewalk_width(froad["kind"])
        fpts = froad["points"]
        target_sw = f_hw + f_sw
        min_sw_gap = 1e9
        for vx, vz in lot_poly:
            for i in range(len(fpts) - 1):
                d_c = _point_to_segment_dist(vx, vz, float(fpts[i][0]), float(fpts[i][1]), float(fpts[i + 1][0]), float(fpts[i + 1][1]))
                min_sw_gap = min(min_sw_gap, abs(d_c - target_sw))
        max_lot_sidewalk_gap = max(max_lot_sidewalk_gap, min_sw_gap)
        if min_sw_gap > 0.65:
            errors.append(
                f"Parzelle '{oid}' ist nicht bündig am Gehweg von '{frid}' (Abstand {min_sw_gap:.2f}m > 0.65m)!"
            )

        # Driveway start flush with frontRoadId carriageway edge (<= 0.40m)
        drv = obj.get("driveway")
        if isinstance(drv, dict) and drv.get("start"):
            driveway_count += 1
            dsx, dsz = float(drv["start"][0]), float(drv["start"][1])
            d_drv = min(
                abs(_point_to_segment_dist(dsx, dsz, float(fpts[i][0]), float(fpts[i][1]), float(fpts[i + 1][0]), float(fpts[i + 1][1])) - f_hw)
                for i in range(len(fpts) - 1)
            )
            max_driveway_road_gap = max(max_driveway_road_gap, d_drv)
            if d_drv > 0.40:
                errors.append(
                    f"Einfahrt von '{oid}' schließt nicht bündig an Fahrbahn '{frid}' an (Abstand {d_drv:.2f}m > 0.40m)!"
                )

    # 4. Hard walkway & driveway geometry checks for ALL archetypeBuildings (Issues #79 & #83)
    all_building_fps = [
        (p["id"], float(p["center"][0]), float(p["center"][1]), float(p["footprintMeters"][0]) * 0.5, float(p["footprintMeters"][1]) * 0.5, float(p.get("rotationY", 0.0)))
        for p in pois
    ] + [
        (a["id"], float(a["center"][0]), float(a["center"][1]), float(a["footprintMeters"][0]) * 0.5, float(a["footprintMeters"][1]) * 0.5, float(a.get("rotationY", 0.0)))
        for a in arch_buildings
    ]
    arch_cache: dict[str, dict] = {}
    walkway_count = 0
    walkway_multi_count = 0
    max_wk_door_dist = 0.0
    min_wk_door_dot = 1.0

    for ab in arch_buildings:
        aid = ab["id"]
        ocx, ocz = float(ab["center"][0]), float(ab["center"][1])
        ohw, ohd = float(ab["footprintMeters"][0]) * 0.5, float(ab["footprintMeters"][1]) * 0.5
        orot = float(ab.get("rotationY", 0.0))
        arch_ref = ab.get("archetypeRef")
        doors, tile_rects = (None, None)
        if arch_ref:
            doors, tile_rects = _load_mirrored_building_f0(world_json_path.parent / arch_ref, ab, arch_cache)
        own_rects = tile_rects if tile_rects is not None else [(ocx, ocz, ohw, ohd, orot)]

        wk = ab.get("walkway")
        wk_pts: list[tuple[float, float]] = []
        if isinstance(wk, dict) and wk.get("start") and wk.get("end"):
            walkway_count += 1
            raw_pts = wk.get("points")
            if raw_pts is not None:
                if not isinstance(raw_pts, list) or len(raw_pts) < 2:
                    errors.append(f"Gehweg von '{aid}' hat ungültiges points-Array (< 2 Punkte).")
                else:
                    walkway_multi_count += 1 if len(raw_pts) > 2 else 0
                    p0 = (float(raw_pts[0][0]), float(raw_pts[0][1]))
                    pn = (float(raw_pts[-1][0]), float(raw_pts[-1][1]))
                    st = (float(wk["start"][0]), float(wk["start"][1]))
                    en = (float(wk["end"][0]), float(wk["end"][1]))
                    if math.hypot(p0[0] - st[0], p0[1] - st[1]) > 0.05:
                        errors.append(f"Gehweg von '{aid}': points[0] stimmt nicht mit start überein.")
                    if math.hypot(pn[0] - en[0], pn[1] - en[1]) > 0.05:
                        errors.append(f"Gehweg von '{aid}': points[-1] stimmt nicht mit end überein.")
            wk_pts = _walkway_polyline(wk)

            # Segment-vs-footprint checks (own occupied F0 tiles + all other buildings)
            for si in range(len(wk_pts) - 1):
                pa, pb = wk_pts[si], wk_pts[si + 1]
                for tcx, tcz, thw, thd, trot in own_rects:
                    hit_in, l_in = _seg_clip_obb(pa, pb, tcx, tcz, thw, thd, trot, pad=-0.05)
                    if hit_in and l_in > 0.05:
                        errors.append(
                            f"Gehweg von '{aid}' (Segment {si}) schneidet das eigene Gebäude-Innere ({l_in:.2f}m)!"
                        )
                        break
                    if si < len(wk_pts) - 2:
                        hit_buf, l_buf = _seg_clip_obb(pa, pb, tcx, tcz, thw, thd, trot, pad=0.10)
                        if hit_buf and l_buf > 0.05:
                            errors.append(
                                f"Gehweg von '{aid}' (Segment {si}) schneidet den eigenen Wandpuffer ({l_buf:.2f}m)!"
                            )
                            break
                for oid, bx, bz, bhw, bhd, brot in all_building_fps:
                    if oid == aid:
                        continue
                    hit_o, l_o = _seg_clip_obb(pa, pb, bx, bz, bhw, bhd, brot, pad=0.0)
                    if hit_o and l_o > 0.05:
                        errors.append(
                            f"Gehweg von '{aid}' (Segment {si}) schneidet Gebäude '{oid}' ({l_o:.2f}m)!"
                        )

            # Door threshold & outward approach check (when archetype JSON is present)
            if doors:
                ex, ez = wk_pts[-1]
                ax, az = wk_pts[-2]
                slen = math.hypot(ex - ax, ez - az)
                best_d = min(doors, key=lambda d: math.hypot(ex - d["pos"][0], ez - d["pos"][1]))
                d_dist = math.hypot(ex - best_d["pos"][0], ez - best_d["pos"][1])
                dot = (((ax - ex) * best_d["norm"][0] + (az - ez) * best_d["norm"][1]) / slen) if slen > 1e-6 else 0.0
                max_wk_door_dist = max(max_wk_door_dist, d_dist)
                min_wk_door_dot = min(min_wk_door_dot, dot)
                if d_dist > 0.30:
                    errors.append(
                        f"Gehweg von '{aid}' endet {d_dist:.2f}m neben nächster Außentür '{best_d['label']}' (Limit 0.30m)!"
                    )
                if dot < 0.45:
                    errors.append(
                        f"Gehweg von '{aid}' nähert sich Außentür '{best_d['label']}' nicht von außen (dot={dot:.2f} < 0.45)!"
                    )

        drv = ab.get("driveway")
        if isinstance(drv, dict) and drv.get("start") and drv.get("end"):
            da = (float(drv["start"][0]), float(drv["start"][1]))
            db = (float(drv["end"][0]), float(drv["end"][1]))
            dhw = float(drv.get("widthMeters", 3.4)) * 0.5
            for oid, bx, bz, bhw, bhd, brot in all_building_fps:
                hit_d, l_d = _seg_clip_obb(da, db, bx, bz, bhw, bhd, brot, pad=0.0)
                if hit_d and l_d > 0.05:
                    which = "eigenes Gebäude" if oid == aid else f"Gebäude '{oid}'"
                    errors.append(f"Einfahrt von '{aid}' schneidet {which} ({l_d:.2f}m)!")
            if wk_pts and isinstance(wk, dict):
                whw = float(wk.get("widthMeters", 1.5)) * 0.5
                for si in range(len(wk_pts) - 1):
                    d_ovl = _segments_distance(da, db, wk_pts[si], wk_pts[si + 1])
                    if d_ovl < dhw + whw - 0.05:
                        errors.append(
                            f"Einfahrt von '{aid}' überlappt eigenen Gehweg (Abstand {d_ovl:.2f}m < {dhw + whw:.2f}m)!"
                        )

    vignettes = data.get("storytellingVignettes") or []
    vig_ids = set()
    valid_vig_cats = {"evac_traffic_jam", "quarantine_roadblock", "triage_medical", "commercial_yard", "survivor_camp"}
    for vig in vignettes:
        vid = vig["id"]
        if vid in vig_ids:
            errors.append(f"Doppelte storytellingVignette-ID '{vid}'.")
        vig_ids.add(vid)
        if vig.get("category") not in valid_vig_cats:
            errors.append(f"Vignette '{vid}' hat ungültige category '{vig.get('category')}'.")
        vx, vz = float(vig["center"][0]), float(vig["center"][1])
        if vx < 0.0 or vx > world_size or vz < 0.0 or vz > world_size:
            errors.append(f"Vignette '{vid}' liegt außerhalb der Weltgrenzen ({vx}, {vz}).")

    # Terrain verification (if heightmap already generated)
    terrain_stats = {}
    raw_path = world_json_path.parent / "terrain_heightmap.raw"
    if check_terrain and raw_path.exists():
        res = int(tcfg.get("heightmapResolution", 1025))
        max_elev = float(tcfg.get("maxElevationMeters", 16.0))
        raw_bytes = raw_path.read_bytes()
        expected_bytes = res * res * 2
        if len(raw_bytes) != expected_bytes:
            errors.append(f"terrain_heightmap.raw hat {len(raw_bytes)} Bytes, erwartet {expected_bytes} ({res}x{res} uint16).")
        else:
            heights = (np.frombuffer(raw_bytes, dtype="<u2").reshape((res, res)).astype(np.float64) / 65535.0) * max_elev
            cell_step = world_size / (res - 1)
            dz_h, dx_h = np.gradient(heights, cell_step, cell_step)
            slope_deg = np.degrees(np.arctan(np.hypot(dx_h, dz_h)))

            coords = np.linspace(0.0, world_size, res, dtype=np.float64)
            wx, wz = np.meshgrid(coords, coords)

            # Check every POI footprint flatness
            max_poi_delta = 0.0
            for poi in pois:
                cx, cz = float(poi["center"][0]), float(poi["center"][1])
                fw, fd = float(poi["footprintMeters"][0]), float(poi["footprintMeters"][1])
                rot = math.radians(float(poi.get("rotationY", 0.0)))
                c_r, s_r = math.cos(rot), math.sin(rot)
                dx = wx - cx
                dz = wz - cz
                lx = dx * c_r - dz * s_r
                lz = dx * s_r + dz * c_r
                inside = (np.abs(lx) <= fw * 0.5) & (np.abs(lz) <= fd * 0.5)
                if np.any(inside):
                    delta = float(heights[inside].max() - heights[inside].min())
                    max_poi_delta = max(max_poi_delta, delta)
                    if delta > 0.05:
                        errors.append(f"Flat-Pad-Fehler bei POI '{poi['id']}': Höhenabweichung {delta:.3f}m (> 0.05m).")

            # Check every archetype building footprint flatness (Pipeline v4)
            max_arch_delta = 0.0
            for ab in arch_buildings:
                cx, cz = float(ab["center"][0]), float(ab["center"][1])
                fw, fd = float(ab["footprintMeters"][0]), float(ab["footprintMeters"][1])
                rot = math.radians(float(ab.get("rotationY", 0.0)))
                c_r, s_r = math.cos(rot), math.sin(rot)
                dx = wx - cx
                dz = wz - cz
                lx = dx * c_r - dz * s_r
                lz = dx * s_r + dz * c_r
                inside = (np.abs(lx) <= fw * 0.5) & (np.abs(lz) <= fd * 0.5)
                if np.any(inside):
                    delta = float(heights[inside].max() - heights[inside].min())
                    max_arch_delta = max(max_arch_delta, delta)
                    if delta > 0.05:
                        errors.append(f"Flat-Pad-Fehler bei Archetype '{ab['id']}': Höhenabweichung {delta:.3f}m (> 0.05m).")

            # Check road slopes (< 32 deg), skipping spans carried by sectorFeatures.bridges
            bridges = (data.get("sectorFeatures") or {}).get("bridges") or []

            def _is_on_bridge_span(px: float, pz: float) -> bool:
                for br in bridges:
                    bsx, bsz = float(br["start"][0]), float(br["start"][1])
                    bex, bez = float(br["end"][0]), float(br["end"][1])
                    bhw = float(br.get("widthMeters", 6.0)) * 0.5 + 2.0
                    if _point_to_segment_dist(px, pz, bsx, bsz, bex, bez) <= bhw:
                        return True
                return False

            max_road_slope = 0.0
            for road in roads:
                pts = road["points"]
                for i in range(len(pts) - 1):
                    ax, az = float(pts[i][0]), float(pts[i][1])
                    bx, bz = float(pts[i + 1][0]), float(pts[i + 1][1])
                    seg_len = math.hypot(bx - ax, bz - az)
                    samples = max(2, int(seg_len / 2.0))
                    for k in range(samples + 1):
                        t = k / samples
                        px = ax + t * (bx - ax)
                        pz = az + t * (bz - az)
                        if _is_on_bridge_span(px, pz):
                            continue
                        ix = int(round(np.clip(px / world_size, 0.0, 1.0) * (res - 1)))
                        iz = int(round(np.clip(pz / world_size, 0.0, 1.0) * (res - 1)))
                        s = float(slope_deg[iz, ix])
                        if s > max_road_slope:
                            max_road_slope = s
            if max_road_slope >= 32.0:
                errors.append(f"Straßensteigung {max_road_slope:.1f}° überschreitet Limit 32°!")

            # Check cross-slope (<= 3.0 deg) for all main_road, side_street, and highway segments
            max_road_cross_slope = 0.0
            for road in roads:
                if road["kind"] not in {"main_road", "side_street", "highway"}:
                    continue
                half_w = float(road["widthMeters"]) * 0.5
                pts = road["points"]
                for i in range(len(pts) - 1):
                    ax, az = float(pts[i][0]), float(pts[i][1])
                    bx, bz = float(pts[i + 1][0]), float(pts[i + 1][1])
                    seg_len = math.hypot(bx - ax, bz - az)
                    if seg_len < 1e-4:
                        continue
                    nx_r, nz_r = -(bz - az) / seg_len, (bx - ax) / seg_len
                    samples = max(2, int(round(seg_len)))
                    worst_r = (0.0, 0.0, 0.0)
                    for k in range(samples + 1):
                        t = k / samples
                        px = ax + t * (bx - ax)
                        pz_ = az + t * (bz - az)
                        if _is_on_bridge_span(px, pz_):
                            continue
                        hl = _sample_height_bilinear_vw(heights, world_size, px + nx_r * half_w, pz_ + nz_r * half_w)
                        hr = _sample_height_bilinear_vw(heights, world_size, px - nx_r * half_w, pz_ - nz_r * half_w)
                        cd = math.degrees(math.atan2(abs(hl - hr), 2.0 * half_w))
                        if cd > worst_r[0]:
                            worst_r = (cd, px, pz_)
                    max_road_cross_slope = max(max_road_cross_slope, worst_r[0])
                    if worst_r[0] > 3.0:
                        errors.append(
                            f"Querneigung von Straße '{road['id']}' ({road['kind']}) beträgt {worst_r[0]:.2f}° (> 3.0°) bei ({worst_r[1]:.1f}, {worst_r[2]:.1f})!"
                        )

            # Check maximum terrain slope inside every pavedZone (<= 12.0 deg)
            max_pz_slope = 0.0
            for pzid, pz_poly in pz_polys:
                xs_p = [p[0] for p in pz_poly]
                zs_p = [p[1] for p in pz_poly]
                col_c = wx[0, :]
                row_c = wz[:, 0]
                ix0 = max(0, int(np.searchsorted(col_c, min(xs_p), side="left")))
                ix1 = min(res, int(np.searchsorted(col_c, max(xs_p), side="right")))
                iz0 = max(0, int(np.searchsorted(row_c, min(zs_p), side="left")))
                iz1 = min(res, int(np.searchsorted(row_c, max(zs_p), side="right")))
                if ix1 <= ix0 or iz1 <= iz0:
                    continue
                sub_x = wx[iz0:iz1, ix0:ix1]
                sub_z = wz[iz0:iz1, ix0:ix1]
                inside_p = np.zeros(sub_x.shape, dtype=bool)
                np_len = len(pz_poly)
                for pi in range(np_len):
                    ax_, az_ = pz_poly[pi]
                    bx_, bz_ = pz_poly[(pi + 1) % np_len]
                    cond = (az_ > sub_z) != (bz_ > sub_z)
                    dy_ = bz_ - az_
                    safe_dy = dy_ if abs(dy_) >= 1e-12 else 1e-12
                    x_int = ax_ + (sub_z - az_) * (bx_ - ax_) / safe_dy
                    inside_p ^= cond & (sub_x < x_int)
                if np.any(inside_p):
                    p_slope = float(slope_deg[iz0:iz1, ix0:ix1][inside_p].max())
                    max_pz_slope = max(max_pz_slope, p_slope)
                    if p_slope > 12.0:
                        errors.append(
                            f"pavedZone '{pzid}' hat zu steile Terrain-Böschung ({p_slope:.2f}° > 12.0°)!"
                        )

            # Check spawn & exfil slopes (< 15 deg)
            max_marker_slope = 0.0
            for m in spawns + exfils:
                mx, mz = float(m["position"][0]), float(m["position"][1])
                ix = int(round(np.clip(mx / world_size, 0.0, 1.0) * (res - 1)))
                iz = int(round(np.clip(mz / world_size, 0.0, 1.0) * (res - 1)))
                s = float(slope_deg[iz, ix])
                max_marker_slope = max(max_marker_slope, s)
                if s >= 15.0:
                    errors.append(f"Marker '{m['id']}' steht auf zu steilem Hang ({s:.1f}° >= 15°).")

            relief_span = float(heights.max() - heights.min())
            wdet = data.get("worldDetails") or {}
            min_relief = float(wdet.get("minReliefMeters", 0.0))
            if min_relief > 0.0 and relief_span < min_relief:
                errors.append(
                    f"Terrain-Relief ({relief_span:.2f}m) unterschreitet worldDetails.minReliefMeters ({min_relief:.1f}m) — Karte ist zu flach."
                )

            terrain_stats = {
                "heightMinMeters": round(float(heights.min()), 2),
                "heightMaxMeters": round(float(heights.max()), 2),
                "reliefSpanMeters": round(relief_span, 2),
                "maxTerrainSlopeDeg": round(float(slope_deg.max()), 2),
                "maxRoadSlopeDeg": round(max_road_slope, 2),
                "maxRoadCrossSlopeDeg": round(max_road_cross_slope, 2),
                "maxPavedZoneSlopeDeg": round(max_pz_slope, 2),
                "maxPoiPadDeltaMeters": round(max_poi_delta, 4),
                "maxArchPadDeltaMeters": round(max_arch_delta, 4),
                "maxMarkerSlopeDeg": round(max_marker_slope, 2),
            }

    stats = {
        "sectorId": data["sectorId"],
        "displayName": data["displayName"],
        "worldSizeMeters": world_size,
        "districts": len(districts),
        "roads": len(roads),
        "mainPois": len(main_pois),
        "secondaryPois": len(secondary_pois),
        "archetypeBuildings": len(arch_buildings),
        "pavedZones": len(paved_zones),
        "storytellingVignettes": len(vignettes),
        "antidoteEligiblePois": antidote_count,
        "antidoteDistricts": len(antidote_districts),
        "playerSpawns": len(spawns),
        "quietExfils": len(quiet_exfils),
        "loudExfils": len(loud_exfils),
        "minSpawnToExfilMeters": round(min_spawn_to_exfil_observed, 1) if min_spawn_to_exfil_observed < 1e8 else 0.0,
        "cadastre": {
            "lotCount": lot_count,
            "yardContainedBuildings": len(contained_arch_ids),
            "drivewayCount": driveway_count,
            "walkwayCount": walkway_count,
            "walkwayMultiPointCount": walkway_multi_count,
            "maxPavedRoadGapMeters": round(max_paved_road_gap, 4),
            "maxLotSidewalkGapMeters": round(max_lot_sidewalk_gap, 4),
            "maxDrivewayRoadGapMeters": round(max_driveway_road_gap, 4),
            "maxWalkwayDoorDistMeters": round(max_wk_door_dist, 4),
            "minWalkwayDoorDot": round(min_wk_door_dot, 4) if walkway_count else 1.0,
        },
        "terrain": terrain_stats,
    }

    passed = len(errors) == 0
    print(f"=== ZSE Macro World Validator: {data['displayName']} ({world_json_path.name}) ===")
    road_status = "zusammenhängend" if roads_connected else "GETRENNT"
    print(f"  Größe: {world_size:.0f}m × {world_size:.0f}m | Districts: {len(districts)} | Straßen/Wege: {len(roads)} ({road_status})")
    print(f"  POIs: {len(main_pois)} Haupt-POIs, {len(secondary_pois)} Neben-POIs | Gegenmittel-POIs: {antidote_count} (in {len(antidote_districts)} Districts)")
    if arch_buildings or paved_zones or vignettes:
        print(f"  Pipeline v4: Archetypes: {len(arch_buildings)} | PavedZones: {len(paved_zones)} | Vignetten: {len(vignettes)}")
        print(
            f"  Kataster: Parzellen: {lot_count} | Hof-Gebäude: {len(contained_arch_ids)} | Einfahrten: {driveway_count} | "
            f"Gehwege: {walkway_count} ({walkway_multi_count} L/U) | "
            f"Max Hof↔Straße: {max_paved_road_gap:.3f}m | Max Parzelle↔Gehweg: {max_lot_sidewalk_gap:.3f}m | "
            f"Max Einfahrt↔Straße: {max_driveway_road_gap:.3f}m | Max Weg↔Tür: {max_wk_door_dist:.3f}m (min dot {min_wk_door_dot:.2f})"
        )
    print(f"  Spawns: {len(spawns)} | Exfils: {len(quiet_exfils)} Ruhig + {len(loud_exfils)} Laut | Min Spawn↔Exfil: {stats['minSpawnToExfilMeters']:.0f}m")
    if terrain_stats:
        arch_txt = f" | Max Arch-Pad-Delta: {terrain_stats['maxArchPadDeltaMeters']:.4f}m" if arch_buildings else ""
        print(
            f"  Terrain: {terrain_stats['heightMinMeters']:.2f}m..{terrain_stats['heightMaxMeters']:.2f}m "
            f"(Relief: {terrain_stats['reliefSpanMeters']:.2f}m) | "
            f"Max Road-Steigung: {terrain_stats['maxRoadSlopeDeg']:.1f}° (<32°) | "
            f"Max Flat-Pad-Delta: {terrain_stats['maxPoiPadDeltaMeters']:.4f}m (<=0.05m){arch_txt}"
        )
    for w in warnings:
        print(f"  [WARN] {w}")
    for e in errors:
        print(f"  [FAIL] {e}")
    print("RESULT: PASS" if passed else "RESULT: FAILED")

    return {"passed": passed, "errors": errors, "warnings": warnings, "stats": stats}


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print("Usage: python Tools/WorldGen/validate_world.py <world_master.json>")
        sys.exit(2)
    res = validate_world(Path(sys.argv[1]))
    sys.exit(0 if res["passed"] else 1)
