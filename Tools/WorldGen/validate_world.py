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

    # Pipeline v4: pavedZones, archetypeBuildings & storytellingVignettes (optional for backward compatibility)
    paved_zones = data.get("pavedZones") or []
    pz_ids = set()
    for pz in paved_zones:
        pzid = pz["id"]
        if pzid in pz_ids:
            errors.append(f"Doppelte pavedZone-ID '{pzid}'.")
        pz_ids.add(pzid)
        linked = pz.get("linkedPoiId")
        if linked is not None and linked not in poi_ids:
            errors.append(f"pavedZone '{pzid}' referenziert unbekannte linkedPoiId '{linked}'.")
        pcx, pcz = float(pz["center"][0]), float(pz["center"][1])
        psw, psd = float(pz["sizeMeters"][0]), float(pz["sizeMeters"][1])
        if pcx - psw * 0.5 < 0.0 or pcx + psw * 0.5 > world_size or pcz - psd * 0.5 < 0.0 or pcz + psd * 0.5 > world_size:
            errors.append(f"pavedZone '{pzid}' ragt über den Kartenrand hinaus.")

    arch_buildings = data.get("archetypeBuildings") or []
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

        for m in spawns + exfils:
            mx, mz = float(m["position"][0]), float(m["position"][1])
            d_m = math.hypot(cx - mx, cz - mz)
            if d_m < 14.0:
                errors.append(f"Archetype '{aid}' liegt zu nah an Marker '{m['id']}' ({d_m:.1f}m < 14m).")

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

            # Check road slopes (< 32 deg)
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
                        ix = int(round(np.clip(px / world_size, 0.0, 1.0) * (res - 1)))
                        iz = int(round(np.clip(pz / world_size, 0.0, 1.0) * (res - 1)))
                        s = float(slope_deg[iz, ix])
                        if s > max_road_slope:
                            max_road_slope = s
            if max_road_slope >= 32.0:
                errors.append(f"Straßensteigung {max_road_slope:.1f}° überschreitet Limit 32°!")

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
        "terrain": terrain_stats,
    }

    passed = len(errors) == 0
    print(f"=== ZSE Macro World Validator: {data['displayName']} ({world_json_path.name}) ===")
    road_status = "zusammenhängend" if roads_connected else "GETRENNT"
    print(f"  Größe: {world_size:.0f}m × {world_size:.0f}m | Districts: {len(districts)} | Straßen/Wege: {len(roads)} ({road_status})")
    print(f"  POIs: {len(main_pois)} Haupt-POIs, {len(secondary_pois)} Neben-POIs | Gegenmittel-POIs: {antidote_count} (in {len(antidote_districts)} Districts)")
    if arch_buildings or paved_zones or vignettes:
        print(f"  Pipeline v4: Archetypes: {len(arch_buildings)} | PavedZones: {len(paved_zones)} | Vignetten: {len(vignettes)}")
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
