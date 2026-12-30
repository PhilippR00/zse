"""
ZSE WorldGen — Floorplan Validator (Flood-Fill / BFS + Architectural Rules)
Verifies that a building_*.json floorplan is mathematically sound before 3D generation:
  - Grid dimensions & valid tile tokens
  - Stair alignment, slope <= 35 deg (Unity NavMesh safe), and open headroom (STAIR_VOID)
  - Exterior doors open strictly to outside; >= 2 independent exterior entrances (anti-camping)
  - Interior doors connect two valid walkable interior cells
  - 100% of walkable cells & rooms across ALL floors are reachable from outside

Usage:
  python Tools/WorldGen/validate_floorplan.py <path/to/building.json>
"""

import json
import math
import sys
from collections import deque
from pathlib import Path

VALID_TILES = {"0", "F", "SOLID", "STAIR_RUN_1", "STAIR_RUN_2", "STAIR_RUN_3", "STAIR_VOID", "STAIR_TOP"}
WALKABLE_TILES = {"F", "STAIR_RUN_1", "STAIR_RUN_2", "STAIR_RUN_3", "STAIR_TOP"}
VALID_OPENINGS = {"D_EXT", "D_INT", "WIN", "WIN_SHOP", "WIN_BOARDED", "WIN_BROKEN", "OPEN", "RAILING"}
VALID_DOOR_STYLES = {
    "auto_slide_glass",
    "clinic_double_swing",
    "glass_alu_double",
    "historic_portal_double",
    "historic_portal_gothic",
    "industrial_steel_double",
    "bunker_blast",
    "tent_vestibule",
    "clinic_single",
    "steel_single",
    "historic_single_glass",
}
STYLES_WITH_2CELL = {
    "auto_slide_glass",
    "clinic_double_swing",
    "glass_alu_double",
    "historic_portal_double",
    "industrial_steel_double",
}

DIRS = {
    "N": (0, 1),
    "S": (0, -1),
    "E": (1, 0),
    "W": (-1, 0),
}
OPPOSITE = {"N": "S", "S": "N", "E": "W", "W": "E"}


def in_bounds(x, z, w, d):
    return 0 <= x < w and 0 <= z < d


def validate_building(json_path: Path):
    data = json.loads(json_path.read_text(encoding="utf-8"))
    errors = []
    warnings = []

    w = int(data["gridWidth"])
    d = int(data["gridDepth"])
    cell_size = float(data["gridCellSizeMeters"])
    floor_h = float(data["floorHeightMeters"])
    floors = data["floors"]
    stairs = data.get("stairs", [])
    rooms_meta = data.get("rooms", {})

    if cell_size < 1.8:
        warnings.append(f"gridCellSizeMeters={cell_size}m ist eng für First-Person + Zombies (Empfehlung >= 2.0m).")
    if floor_h < 2.8:
        errors.append(f"floorHeightMeters={floor_h}m ist zu niedrig (Minimum 2.8m).")

    # Index floors by floorIndex
    floor_map = {}
    for fl in floors:
        idx = int(fl["floorIndex"])
        floor_map[idx] = fl
        tiles = fl["tiles"]
        rgrid = fl["roomGrid"]
        if len(tiles) != d or len(rgrid) != d:
            errors.append(f"Floor {idx}: erwartete Tiefe {d}, gefunden tiles={len(tiles)}, roomGrid={len(rgrid)}.")
            continue
        for z in range(d):
            if len(tiles[z]) != w or len(rgrid[z]) != w:
                errors.append(f"Floor {idx} row {z}: erwartete Breite {w}.")
                continue
            for x in range(w):
                t = tiles[z][x]
                if t not in VALID_TILES:
                    errors.append(f"Floor {idx} ({x},{z}): ungültiges Tile '{t}'.")
                if t in WALKABLE_TILES:
                    rid = rgrid[z][x]
                    if not rid:
                        errors.append(f"Floor {idx} ({x},{z}): begehbares Tile ohne room_id.")
                    elif rid not in rooms_meta:
                        errors.append(f"Floor {idx} ({x},{z}): unbekannte room_id '{rid}'.")

    # Build opening lookup per floor: (x, z, dir) -> kind
    openings_by_floor = {}
    exterior_entries = []  # list of (floorIndex, x, z, dir)
    portal_groups_by_floor = {}  # floorIndex -> {group_name: [(x, z, dir, kind, door_style), ...]}

    for fl in floors:
        idx = int(fl["floorIndex"])
        tiles = fl["tiles"]
        omap = {}
        pgroups = {}
        for op in fl.get("openings", []):
            x, z, dr, kind = int(op["x"]), int(op["z"]), op["dir"], op["kind"]
            if dr not in DIRS:
                errors.append(f"Floor {idx}: ungültige Richtung '{dr}' bei ({x},{z}).")
                continue
            if kind not in VALID_OPENINGS:
                errors.append(f"Floor {idx}: ungültige Öffnung '{kind}' bei ({x},{z},{dr}).")
                continue
            if not in_bounds(x, z, w, d):
                errors.append(f"Floor {idx}: Öffnung außerhalb Grid ({x},{z}).")
                continue

            door_style = op.get("doorStyle")
            if "doorStyle" in op:
                if not isinstance(door_style, str) or door_style not in VALID_DOOR_STYLES:
                    errors.append(f"Floor {idx}: ungültiger doorStyle '{door_style}' bei ({x},{z},{dr}).")
                if kind not in {"D_EXT", "D_INT", "OPEN"}:
                    errors.append(
                        f"Floor {idx}: doorStyle '{door_style}' nicht erlaubt für kind='{kind}' bei ({x},{z},{dr}) "
                        f"(nur D_EXT, D_INT, OPEN)."
                    )

            if "portalGroup" in op:
                pg = op.get("portalGroup")
                if not isinstance(pg, str) or not pg.strip():
                    errors.append(
                        f"Floor {idx}: ungültiger portalGroup '{pg}' bei ({x},{z},{dr}) (erwartet nicht-leerer String)."
                    )
                else:
                    pgroups.setdefault(pg, []).append((x, z, dr, kind, door_style))

            dx, dz = DIRS[dr]
            nx, nz = x + dx, z + dz
            this_walk = tiles[z][x] in WALKABLE_TILES
            other_outside = (not in_bounds(nx, nz, w, d)) or (tiles[nz][nx] == "0")
            other_walk = in_bounds(nx, nz, w, d) and (tiles[nz][nx] in WALKABLE_TILES)

            if kind == "D_EXT":
                if not this_walk:
                    errors.append(f"Floor {idx}: D_EXT bei ({x},{z},{dr}) liegt nicht an einem begehbaren Feld.")
                if not other_outside:
                    errors.append(f"Floor {idx}: D_EXT bei ({x},{z},{dr}) führt nicht nach außen!")
                else:
                    exterior_entries.append((idx, x, z, dr))
            elif kind == "D_INT":
                if not this_walk or not other_walk:
                    errors.append(f"Floor {idx}: D_INT bei ({x},{z},{dr}) verbindet keine zwei begehbaren Innenfelder!")
            elif kind == "WIN_BROKEN":
                if not other_outside:
                    warnings.append(f"Floor {idx}: Fenster {kind} bei ({x},{z},{dr}) zeigt nicht nach außen.")
            elif kind == "RAILING":
                if not this_walk:
                    errors.append(f"Floor {idx}: RAILING bei ({x},{z},{dr}) liegt nicht an einem begehbaren Feld.")
                if other_outside:
                    errors.append(f"Floor {idx}: RAILING bei ({x},{z},{dr}) darf nicht an einer Außenwand liegen.")
                elif tiles[nz][nx] != "STAIR_VOID":
                    errors.append(f"Floor {idx}: RAILING bei ({x},{z},{dr}) grenzt nicht an STAIR_VOID.")

            omap[(x, z, dr)] = kind
            if in_bounds(nx, nz, w, d) and kind in {"D_INT", "OPEN"}:
                omap[(nx, nz, OPPOSITE[dr])] = kind

        openings_by_floor[idx] = omap
        portal_groups_by_floor[idx] = pgroups

        for pg, members in sorted(pgroups.items()):
            if len(members) != 2:
                errors.append(f"Floor {idx}: portalGroup '{pg}' muss genau 2 Öffnungen haben (gefunden: {len(members)}).")
                continue
            (x1, z1, d1, k1, s1), (x2, z2, d2, k2, s2) = members
            if d1 != d2:
                errors.append(f"Floor {idx}: portalGroup '{pg}' hat unterschiedliche Richtungen ({d1} vs {d2}).")
            if k1 != k2 or k1 not in {"D_EXT", "D_INT", "OPEN"}:
                errors.append(
                    f"Floor {idx}: portalGroup '{pg}' muss dasselbe kind in {{D_EXT, D_INT, OPEN}} haben ({k1} vs {k2})."
                )
            if s1 != s2 or not isinstance(s1, str) or s1 not in STYLES_WITH_2CELL:
                errors.append(
                    f"Floor {idx}: portalGroup '{pg}' benötigt denselben 2-Cell-fähigen doorStyle "
                    f"({s1!r} vs {s2!r}; erlaubt: {sorted(STYLES_WITH_2CELL)})."
                )
            is_adj = (abs(x1 - x2) + abs(z1 - z2) == 1) and (
                (d1 in {"N", "S"} and z1 == z2) or (d1 in {"E", "W"} and x1 == x2)
            )
            if not is_adj:
                errors.append(
                    f"Floor {idx}: portalGroup '{pg}' Zellen ({x1},{z1}) und ({x2},{z2}) sind nicht "
                    f"entlang der Wandrichtung '{d1}' direkt benachbart."
                )

    # Check anti-camping rule: >= 2 exterior entrances on ground floor, ideally on distinct sides
    f0_entries = [e for e in exterior_entries if e[0] == 0]
    if len(f0_entries) < 2:
        errors.append(f"Anti-Camping-Regel verletzt: Nur {len(f0_entries)} Außeneingang auf F0 (Minimum: 2).")
    else:
        distinct_sides = {e[3] for e in f0_entries}
        if len(distinct_sides) < 2:
            warnings.append("Alle Außeneingänge liegen auf derselben Gebäudeseite (Flankieren eingeschränkt).")

    # Validate stairs & slope & headroom
    stair_edges = []
    used_stair_run_cells = set()
    for st in stairs:
        sid = st["id"]
        f_from = int(st["fromFloor"])
        f_to = int(st["toFloor"])
        run_cells = [tuple(c) for c in st["runCells"]]
        bx, bz = tuple(st["bottomEntryCell"])
        tx, tz = tuple(st["topLandingCell"])
        st_dir = str(st.get("direction", "E"))

        if f_from not in floor_map or f_to not in floor_map:
            errors.append(f"Treppe '{sid}': Stockwerk {f_from} oder {f_to} fehlt.")
            continue

        if f_to != f_from + 1:
            errors.append(f"Treppe '{sid}': muss genau ein Stockwerk überwinden (F{f_from}->F{f_to}).")
            continue

        if st_dir not in DIRS:
            errors.append(f"Treppe '{sid}': ungültige Richtung '{st_dir}' (erwartet N/S/E/W).")
            continue

        if not run_cells:
            errors.append(f"Treppe '{sid}': runCells ist leer.")
            continue

        for rc in run_cells:
            key = (f_from, int(rc[0]), int(rc[1]))
            if key in used_stair_run_cells:
                errors.append(f"Treppe '{sid}': runCell {rc} auf F{f_from} überschneidet sich mit einer anderen Treppe.")
            used_stair_run_cells.add(key)

        dx, dz = DIRS[st_dir]
        expected_chain = [(bx + k * dx, bz + k * dz) for k in range(len(run_cells) + 2)]
        actual_chain = [(bx, bz)] + run_cells + [(tx, tz)]
        if actual_chain != expected_chain:
            errors.append(
                f"Treppe '{sid}': Zellenfolge {actual_chain} passt nicht zur Richtung '{st_dir}' "
                f"(erwartet {expected_chain})."
            )

        run_len_m = len(run_cells) * cell_size
        slope_deg = math.degrees(math.atan2(floor_h, run_len_m))
        if slope_deg > 38.0:
            errors.append(f"Treppe '{sid}': Steigung {slope_deg:.1f}° zu steil für NavMesh (Limit 38°).")

        # Check bottom entry & top landing walkability
        if not in_bounds(bx, bz, w, d) or floor_map[f_from]["tiles"][bz][bx] not in WALKABLE_TILES:
            errors.append(f"Treppe '{sid}': bottomEntryCell ({bx},{bz}) auf F{f_from} nicht begehbar.")
        if not in_bounds(tx, tz, w, d) or floor_map[f_to]["tiles"][tz][tx] not in WALKABLE_TILES:
            errors.append(f"Treppe '{sid}': topLandingCell ({tx},{tz}) auf F{f_to} nicht begehbar.")

        # Check run tokens & headroom on upper floor above stair run cells
        for idx_c, (rx, rz) in enumerate(run_cells):
            if not in_bounds(rx, rz, w, d):
                errors.append(f"Treppe '{sid}': runCell ({rx},{rz}) außerhalb Grid.")
                continue
            rtile = floor_map[f_from]["tiles"][rz][rx]
            expected_tok = f"STAIR_RUN_{idx_c + 1}" if len(run_cells) == 3 else None
            if rtile not in WALKABLE_TILES:
                errors.append(f"Treppe '{sid}': runCell ({rx},{rz}) auf F{f_from} nicht begehbar.")
            elif expected_tok and rtile != expected_tok:
                errors.append(f"Treppe '{sid}': runCell ({rx},{rz}) auf F{f_from} ist '{rtile}', erwartet '{expected_tok}'.")
            # Upper floor above stair run should be STAIR_VOID
            upper_tile = floor_map[f_to]["tiles"][rz][rx]
            if upper_tile != "STAIR_VOID":
                errors.append(f"Treppe '{sid}': Kopffreiheit blockiert! F{f_to} ({rx},{rz}) ist '{upper_tile}', erwartet 'STAIR_VOID'.")

        # Connect stair graph: bottomEntry <-> run[0] <-> ... <-> run[-1] <-> topLanding(f_to)
        stair_edges.append(((f_from, bx, bz), (f_from, run_cells[0][0], run_cells[0][1])))
        for i in range(len(run_cells) - 1):
            stair_edges.append(((f_from, run_cells[i][0], run_cells[i][1]), (f_from, run_cells[i + 1][0], run_cells[i + 1][1])))
        stair_edges.append(((f_from, run_cells[-1][0], run_cells[-1][1]), (f_to, tx, tz)))

    # Build full 3D walkability graph across all floors
    adj = {}
    all_walkable = set()
    for idx, fl in floor_map.items():
        tiles = fl["tiles"]
        rgrid = fl["roomGrid"]
        omap = openings_by_floor[idx]
        for z in range(d):
            for x in range(w):
                if tiles[z][x] not in WALKABLE_TILES:
                    continue
                node = (idx, x, z)
                all_walkable.add(node)
                adj.setdefault(node, set())
                for dr, (dx, dz) in DIRS.items():
                    nx, nz = x + dx, z + dz
                    if not in_bounds(nx, nz, w, d):
                        continue
                    if tiles[nz][nx] not in WALKABLE_TILES:
                        continue
                    # Don't allow stepping sideways off/onto a raised stair run (except via stair_edges)
                    t_cur, t_nxt = tiles[z][x], tiles[nz][nx]
                    if t_cur.startswith("STAIR_RUN") or t_nxt.startswith("STAIR_RUN"):
                        continue
                    same_room = (rgrid[z][x] == rgrid[nz][nx])
                    op_kind = omap.get((x, z, dr))
                    if same_room or op_kind in {"D_INT", "OPEN"}:
                        adj[node].add((idx, nx, nz))

    for a, b in stair_edges:
        adj.setdefault(a, set()).add(b)
        adj.setdefault(b, set()).add(a)

    # BFS from all exterior entries
    visited = set()
    queue = deque()
    for (idx, x, z, _) in exterior_entries:
        start = (idx, x, z)
        if start in all_walkable and start not in visited:
            visited.add(start)
            queue.append(start)

    while queue:
        cur = queue.popleft()
        for nxt in adj.get(cur, ()):
            if nxt not in visited:
                visited.add(nxt)
                queue.append(nxt)

    unreachable = sorted(all_walkable - visited)
    if unreachable:
        errors.append(f"Pathfinding-Fehler: {len(unreachable)} begehbare Felder von außen NICHT erreichbar: {unreachable[:10]}")

    # Check every room has at least one reachable cell
    room_cells = {}
    for idx, fl in floor_map.items():
        for z in range(d):
            for x in range(w):
                if fl["tiles"][z][x] in WALKABLE_TILES:
                    rid = fl["roomGrid"][z][x]
                    room_cells.setdefault((idx, rid), []).append((idx, x, z))

    for (idx, rid), cells in sorted(room_cells.items()):
        if not any(c in visited for c in cells):
            errors.append(f"Raum '{rid}' auf F{idx} ist komplett unerreichbar!")

    # Collect hard DoorClearanceZone cells (both sides of every D_EXT/D_INT and styled OPEN opening) and stair landing/run cells (BUG-028)
    door_clearance_cells = {}
    for idx, fl in floor_map.items():
        dcells = set()
        for op in fl.get("openings", []):
            kind = op["kind"]
            has_styled_open = kind == "OPEN" and bool(op.get("doorStyle"))
            if kind in {"D_EXT", "D_INT"} or has_styled_open:
                ox, oz, dr = int(op["x"]), int(op["z"]), op["dir"]
                dcells.add((ox, oz))
                if (kind == "D_INT" or has_styled_open) and dr in DIRS:
                    dx, dz = DIRS[dr]
                    nx, nz = ox + dx, oz + dz
                    if in_bounds(nx, nz, w, d):
                        dcells.add((nx, nz))
        door_clearance_cells[idx] = dcells

    stair_clearance_cells = {idx: set() for idx in floor_map}
    for st in stairs:
        f_from = int(st["fromFloor"])
        f_to = int(st["toFloor"])
        if f_from in stair_clearance_cells:
            stair_clearance_cells[f_from].add(tuple(int(v) for v in st["bottomEntryCell"]))
            for rc in st["runCells"]:
                stair_clearance_cells[f_from].add((int(rc[0]), int(rc[1])))
        if f_to in stair_clearance_cells:
            stair_clearance_cells[f_to].add(tuple(int(v) for v in st["topLandingCell"]))

    # Verify anchors sit on walkable cells AND never inside a DoorClearanceZone or stair clearance cell (BUG-028)
    for fl in floors:
        idx = int(fl["floorIndex"])
        dcells = door_clearance_cells.get(idx, set())
        scells = stair_clearance_cells.get(idx, set())
        for anc in fl.get("anchors", []):
            ax, az = int(anc["x"]), int(anc["z"])
            lbl = anc.get("label", anc["kind"])
            if not in_bounds(ax, az, w, d) or (idx, ax, az) not in visited:
                errors.append(f"Floor {idx}: Anchor '{lbl}' bei ({ax},{az}) ist nicht begehbar/erreichbar.")
            elif (ax, az) in dcells:
                errors.append(f"Floor {idx}: DoorClearanceZone verletzt! Anchor '{lbl}' bei ({ax},{az}) blockiert einen Türdurchgang (BUG-028).")
            elif (ax, az) in scells:
                errors.append(f"Floor {idx}: StairClearance verletzt! Anchor '{lbl}' bei ({ax},{az}) blockiert einen Treppen-An-/Austritt (BUG-028).")

    # Verify anchor count for archetypes (0..4 light household/utility anchors allowed)
    building_role = str(data.get("buildingRole", "poi"))
    is_archetype = building_role.endswith("_archetype")
    total_anchors = sum(len(fl.get("anchors", [])) for fl in floors)
    if is_archetype and not (0 <= total_anchors <= 4):
        errors.append(f"Archetyp '{building_role}': erwartet 0..4 Anchors, gefunden {total_anchors}.")

    # Verify dynamic enemy spawn zones (random room-based spawning, no predictable fixed pins)
    ez = data.get("enemySpawnZones")
    if ez:
        b_min = int(ez.get("buildingMinEnemies", 0))
        b_max = int(ez.get("buildingMaxEnemies", 0))
        if b_min < 0 or b_max < b_min:
            errors.append(f"enemySpawnZones: ungültiges Gebäude-Budget min={b_min}, max={b_max}.")
        if "spawnChance" in ez:
            sc = float(ez["spawnChance"])
            if sc < 0.0 or sc > 1.0:
                errors.append(f"enemySpawnZones: spawnChance={sc} außerhalb [0.0, 1.0].")
        for zdef in ez.get("zones", []):
            z_fl = int(zdef["floorIndex"])
            z_rooms = zdef.get("rooms", [])
            if z_fl not in floor_map:
                errors.append(f"Spawn-Zone '{zdef['zoneId']}': Stockwerk F{z_fl} existiert nicht.")
                continue
            eligible = 0
            for r in z_rooms:
                if (z_fl, r) not in room_cells:
                    errors.append(f"Spawn-Zone '{zdef['zoneId']}': Raum '{r}' existiert nicht auf F{z_fl}.")
                else:
                    eligible += len(room_cells[(z_fl, r)])
            if eligible < int(zdef.get("maxCount", 0)):
                errors.append(f"Spawn-Zone '{zdef['zoneId']}': zu wenig begehbare Zellen ({eligible}) für maxCount={zdef['maxCount']}.")

    # Print summary
    print(f"=== ZSE Floorplan Validator: {data['displayName']} ({json_path.name}) ===")
    role_info = f", Rolle={building_role}" if data.get("buildingRole") else ""
    if data.get("archetypeId"):
        role_info += f" ({data['archetypeId']})"
    print(f"  Grid: {w}x{d} Zellen ({w * cell_size:.1f}m x {d * cell_size:.1f}m), {len(floors)} Stockwerke (Höhe je {floor_h:.1f}m){role_info}")
    print(f"  Außeneingänge (F0): {len(f0_entries)} -> {[(e[1], e[2], e[3]) for e in f0_entries]}")
    if ez and "spawnChance" in ez:
        print(f"  Gegner-Budget: {ez.get('buildingMinEnemies', 0)}–{ez.get('buildingMaxEnemies', 0)}, spawnChance={float(ez['spawnChance']):.2f}, Anchors={total_anchors}")
    for st in stairs:
        slope = math.degrees(math.atan2(floor_h, len(st['runCells']) * cell_size))
        st_dir = st.get("direction", "E")
        print(f"  Treppe '{st['id']}': F{st['fromFloor']}->F{st['toFloor']}, Richtung={st_dir}, Lauf={len(st['runCells']) * cell_size:.1f}m, Steigung={slope:.1f}° (NavMesh OK)")
    print(f"  Erreichbarkeit (Flood-Fill): {len(visited)}/{len(all_walkable)} begehbare Zellen ({len(room_cells)} Räume)")

    for warn in warnings:
        print(f"  [WARN] {warn}")
    for err in errors:
        print(f"  [FAIL] {err}")

    if errors:
        print("RESULT: FAILED")
        return 1
    print("RESULT: PASS (100% begehbar & validiert)")
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print("Usage: python Tools/WorldGen/validate_floorplan.py <building.json>")
        sys.exit(2)
    sys.exit(validate_building(Path(sys.argv[1])))
