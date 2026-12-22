"""
ZSE WorldGen — Shared Pipeline v4 Floorplan Authoring Helpers (Sectors 02–06)
Supports 1G, 2G, and 3G (F0/F1/F2) walkable 2m-grid buildings & reusable archetypes
with L-form / alcove cutouts, 4-direction NavMesh-safe stairs (30.3°), and strict
DoorClearanceZone / StairClearance compliance.
"""

from __future__ import annotations

from pathlib import Path

STAIR_DIRS = {
    "E": (1, 0),
    "W": (-1, 0),
    "N": (0, 1),
    "S": (0, -1),
}
STAIR_OPPOSITE = {"E": "W", "W": "E", "N": "S", "S": "N"}


def rect_grid(w: int, d: int, default_room: str) -> tuple[list[list[str]], list[list[str]]]:
    tiles = [["F" for _ in range(w)] for _ in range(d)]
    rooms = [[default_room for _ in range(w)] for _ in range(d)]
    return tiles, rooms


def fill_room(rgrid: list[list[str]], x0: int, z0: int, x1: int, z1: int, room_id: str) -> None:
    for z in range(z0, z1 + 1):
        for x in range(x0, x1 + 1):
            rgrid[z][x] = room_id


def carve_outside(tiles: list[list[str]], rgrid: list[list[str]], x0: int, z0: int, x1: int, z1: int) -> None:
    """Marks a rectangular exterior recess/arcade/loading-bay/courtyard as '0' tiles."""
    for z in range(z0, z1 + 1):
        for x in range(x0, x1 + 1):
            tiles[z][x] = "0"
            rgrid[z][x] = ""


def apply_stair(
    from_tiles: list[list[str]],
    from_rooms: list[list[str]],
    to_tiles: list[list[str]],
    to_rooms: list[list[str]],
    entry_cell: tuple[int, int],
    direction: str,
    corridor_room: str,
    stair_id: str = "main_stair",
    from_floor: int = 0,
    to_floor: int = 1,
    railing_rooms=None,
    stairwell_room: str = "stairwell",
    solid_under_top: bool = True,
) -> tuple[dict, list[dict]]:
    """
    Generic 4-direction (E/W/N/S) NavMesh-safe 30.3° stairwell helper for 2G and 3G buildings:
      entry = (ex, ez)           -> from_floor 'F' (stairwell_room)
      run_k = (ex+k*dx, ez+k*dz) -> from_floor 'STAIR_RUN_k' (stairwell_room), to_floor 'STAIR_VOID' ('')
      top   = (ex+4*dx, ez+4*dz) -> from_floor 'SOLID' ('') [if solid_under_top], to_floor 'STAIR_TOP' (corridor_room)
    Call AFTER populating to_rooms so RAILING openings are placed strictly along open
    walkable hallway neighbors beside STAIR_VOID (never on exterior walls, STAIR_TOP, STAIR_RUN, or '0').
    Returns (stair_def, to_floor_railings).
    """
    if direction not in STAIR_DIRS:
        raise ValueError(f"Unsupported stair direction '{direction}' (expected E/W/N/S)")
    dx, dz = STAIR_DIRS[direction]
    ex, ez = int(entry_cell[0]), int(entry_cell[1])
    d = len(from_tiles)
    w = len(from_tiles[0])

    # Bottom entry landing
    from_tiles[ez][ex] = "F"
    from_rooms[ez][ex] = stairwell_room

    # 3 stair run cells (6.0m run -> 30.3° slope for 3.5m floor height)
    run_cells = []
    for k in (1, 2, 3):
        rx, rz = ex + k * dx, ez + k * dz
        from_tiles[rz][rx] = f"STAIR_RUN_{k}"
        from_rooms[rz][rx] = stairwell_room
        to_tiles[rz][rx] = "STAIR_VOID"
        to_rooms[rz][rx] = ""
        run_cells.append([rx, rz])

    # Top landing + solid column beneath on from_floor (when cell is not already STAIR_VOID/STAIR_TOP)
    tx, tz = ex + 4 * dx, ez + 4 * dz
    if solid_under_top:
        from_tiles[tz][tx] = "SOLID"
        from_rooms[tz][tx] = ""
    to_tiles[tz][tx] = "STAIR_TOP"
    to_rooms[tz][tx] = corridor_room

    allowed = {corridor_room} if railing_rooms is None else set(railing_rooms)
    railings = []
    seen = set()
    for rx, rz in run_cells:
        for ndr, (ndx, ndz) in STAIR_DIRS.items():
            nx, nz = rx + ndx, rz + ndz
            if not (0 <= nx < w and 0 <= nz < d):
                continue
            nt = to_tiles[nz][nx]
            # Place RAILING only on flat floor 'F' (never on STAIR_TOP or another STAIR_RUN)
            if nt != "F":
                continue
            nrid = to_rooms[nz][nx]
            if allowed and nrid not in allowed:
                continue
            rdir = STAIR_OPPOSITE[ndr]
            key = (nx, nz, rdir)
            if key not in seen:
                seen.add(key)
                railings.append({"x": nx, "z": nz, "dir": rdir, "kind": "RAILING"})

    stair = {
        "id": stair_id,
        "fromFloor": int(from_floor),
        "toFloor": int(to_floor),
        "runCells": run_cells,
        "bottomEntryCell": [ex, ez],
        "topLandingCell": [tx, tz],
        "direction": direction,
    }
    return stair, railings


def room_def(label: str, room_type: str, loot_tier: str = "none", antidote: bool = False) -> dict:
    return {
        "label": label,
        "roomType": room_type,
        "lootTier": loot_tier,
        "antidoteEligible": bool(antidote),
    }


def make_poi_building(
    sector_id: str,
    poi: dict,
    pad_y: float,
    front_side: str,
    front_street: str,
    style: dict,
    rooms: dict,
    floors: list,
    stairs: list,
    zones: list,
) -> dict:
    fw, fd = float(poi["footprintMeters"][0]), float(poi["footprintMeters"][1])
    w = int(round(fw / 2.0))
    d = int(round(fd / 2.0))
    eb = poi["enemyBudget"]
    return {
        "schemaVersion": "1.0",
        "buildingId": Path(poi["buildingRef"]).stem,
        "displayName": poi["name"],
        "sectorId": sector_id,
        "gridCellSizeMeters": 2.0,
        "floorHeightMeters": 3.5,
        "gridWidth": w,
        "gridDepth": d,
        "worldPlacement": {
            "centerX": float(poi["center"][0]),
            "baseY": round(float(pad_y), 4),
            "centerZ": float(poi["center"][1]),
            "rotationY": float(poi.get("rotationY", 0.0)),
            "frontSide": front_side,
            "frontStreetLabel": front_street,
        },
        "style": style,
        "rooms": rooms,
        "floors": floors,
        "enemySpawnZones": {
            "buildingMinEnemies": int(eb["min"]),
            "buildingMaxEnemies": int(eb["max"]),
            "zones": zones,
        },
        "stairs": stairs,
    }


def make_archetype(
    building_id: str,
    archetype_id: str,
    display_name: str,
    building_role: str,
    grid_w: int,
    grid_d: int,
    front_side: str,
    front_street: str,
    style: dict,
    rooms: dict,
    floors: list,
    stairs: list,
    min_enemies: int,
    max_enemies: int,
    spawn_chance: float,
    zones: list,
    sector_id: str = "shared_v4",
) -> dict:
    return {
        "schemaVersion": "1.0",
        "buildingId": building_id,
        "archetypeId": archetype_id,
        "buildingRole": building_role,
        "displayName": display_name,
        "sectorId": sector_id,
        "gridCellSizeMeters": 2.0,
        "floorHeightMeters": 3.5,
        "gridWidth": int(grid_w),
        "gridDepth": int(grid_d),
        "worldPlacement": {
            "centerX": 0.0,
            "baseY": 0.0,
            "centerZ": 0.0,
            "rotationY": 0.0,
            "frontSide": front_side,
            "frontStreetLabel": front_street,
        },
        "style": style,
        "rooms": rooms,
        "floors": floors,
        "enemySpawnZones": {
            "buildingMinEnemies": int(min_enemies),
            "buildingMaxEnemies": int(max_enemies),
            "spawnChance": float(spawn_chance),
            "zones": zones,
        },
        "stairs": stairs,
    }
