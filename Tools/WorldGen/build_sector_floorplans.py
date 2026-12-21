"""
ZSE WorldGen — Deterministic Sector Floorplan Authoring Builder
Generates all 20 bespoke walkable building_*.json floorplans for:
  - sector_01_lindenstrasse (10 POIs: 4 Main + 6 Secondary)
  - sector_02_altstadt      (10 POIs: 4 Main + 6 Secondary)
Each floorplan is synced directly to world_master.json & terrain_metadata.json,
validated by validate_floorplan.py, and rendered to individual CAD PNGs + overview sheets.

Usage:
  python Tools/WorldGen/build_sector_floorplans.py [--archetypes-only | --sector01-only]
"""

import json
import sys
from pathlib import Path

WORLDGEN_DIR = Path(__file__).resolve().parent
REPO_ROOT = WORLDGEN_DIR.parents[1]
sys.path.insert(0, str(WORLDGEN_DIR))

import validate_floorplan as vf
import render_previews as rp


def _rect_grid(w: int, d: int, default_room: str):
    tiles = [["F" for _ in range(w)] for _ in range(d)]
    rooms = [[default_room for _ in range(w)] for _ in range(d)]
    return tiles, rooms


def _fill_room(rgrid, x0: int, z0: int, x1: int, z1: int, room_id: str):
    for z in range(z0, z1 + 1):
        for x in range(x0, x1 + 1):
            rgrid[z][x] = room_id


def _apply_standard_stair(f0_tiles, f0_rooms, f1_tiles, f1_rooms, corridor_room="corridor"):
    """
    Verified Phase-0 30.3° NavMesh-safe stairwell along south edge (z=0, x=0..5):
      F0: x=0..1 F (entry), x=2..4 STAIR_RUN_1..3, x=5 SOLID
      F1: x=2..4 STAIR_VOID, x=5 STAIR_TOP (corridor)
    Returns (stair_def, f1_railings).
    """
    f0_tiles[0][0] = "F"
    f0_tiles[0][1] = "F"
    f0_tiles[0][2] = "STAIR_RUN_1"
    f0_tiles[0][3] = "STAIR_RUN_2"
    f0_tiles[0][4] = "STAIR_RUN_3"
    f0_tiles[0][5] = "SOLID"
    for x in range(0, 5):
        f0_rooms[0][x] = "stairwell"
    f0_rooms[0][5] = ""

    f1_tiles[0][2] = "STAIR_VOID"
    f1_tiles[0][3] = "STAIR_VOID"
    f1_tiles[0][4] = "STAIR_VOID"
    f1_tiles[0][5] = "STAIR_TOP"
    f1_rooms[0][2] = ""
    f1_rooms[0][3] = ""
    f1_rooms[0][4] = ""
    f1_rooms[0][5] = corridor_room

    stair = {
        "id": "main_stair",
        "fromFloor": 0,
        "toFloor": 1,
        "runCells": [[2, 0], [3, 0], [4, 0]],
        "bottomEntryCell": [1, 0],
        "topLandingCell": [5, 0],
        "direction": "E",
    }
    railings = [
        {"x": 2, "z": 1, "dir": "S", "kind": "RAILING"},
        {"x": 3, "z": 1, "dir": "S", "kind": "RAILING"},
        {"x": 4, "z": 1, "dir": "S", "kind": "RAILING"},
    ]
    return stair, railings


def _make_building(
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


def _build_sector_01_buildings(world: dict, meta: dict) -> dict:
    pois = {p["id"]: p for p in world["pois"]}
    pads = {k: v["padElevationMeters"] for k, v in meta["pois"].items()}
    sid = world["sectorId"]
    out = {}

    # 1. Linden-Apotheke (6x6, 2G) — reuse verified Phase-0 pilot synced to 600m world
    pilot_path = REPO_ROOT / "Assets/_Project/Data/Maps/pilot_linden_apotheke/building_linden_apotheke.json"
    apotheke = json.loads(pilot_path.read_text(encoding="utf-8"))
    p = pois["poi_linden_apotheke"]
    apotheke["displayName"] = p["name"]
    apotheke["worldPlacement"]["centerX"] = float(p["center"][0])
    apotheke["worldPlacement"]["baseY"] = round(float(pads[p["id"]]), 4)
    apotheke["worldPlacement"]["centerZ"] = float(p["center"][1])
    apotheke["enemySpawnZones"]["buildingMinEnemies"] = p["enemyBudget"]["min"]
    apotheke["enemySpawnZones"]["buildingMaxEnemies"] = p["enemyBudget"]["max"]
    out[p["id"]] = apotheke

    # 2. Nahkauf-Supermarkt (9x7, 1G)
    p = pois["poi_nahkauf_markt"]
    t0, r0 = _rect_grid(9, 7, "market_aisles")
    _fill_room(r0, 6, 0, 8, 4, "market_checkout")
    _fill_room(r0, 0, 4, 4, 6, "market_stockroom")
    _fill_room(r0, 5, 5, 8, 6, "office_archive")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "E", "Lindenstraße (Osten)",
        {"groundExteriorMaterial": "Mat_Plaster_OldTownCream", "upperExteriorMaterial": "Mat_Plaster_OldTownCream", "interiorWallMaterial": "Mat_Interior_WallPlaster", "floorMaterial": "Mat_Interior_FloorTile", "roofStyle": "flat_parapet", "roofMaterial": "Mat_Roof_BitumenFlat", "windowFrameMaterial": "Mat_MetalDark", "facadeAccents": {"downspouts": True}, "heroLandmark": "Nahkauf_CanopySign"},
        {
            "market_aisles": {"label": "Verkaufsfläche", "roomType": "market_aisles", "lootTier": "supply", "antidoteEligible": False},
            "market_checkout": {"label": "Kassenbereich", "roomType": "market_checkout", "lootTier": "supply", "antidoteEligible": False},
            "market_stockroom": {"label": "Warenlager", "roomType": "market_stockroom", "lootTier": "supply", "antidoteEligible": False},
            "office_archive": {"label": "Marktleitung", "roomType": "office_archive", "lootTier": "tech", "antidoteEligible": False},
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Supermarkt & Lager)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 8, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Haupteingang"},
                {"x": 2, "z": 6, "dir": "N", "kind": "D_EXT", "label": "Laderampe Nord"},
                {"x": 0, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Notausgang West"},
                {"x": 8, "z": 0, "dir": "E", "kind": "WIN_SHOP"},
                {"x": 8, "z": 1, "dir": "E", "kind": "WIN_SHOP"},
                {"x": 8, "z": 3, "dir": "E", "kind": "WIN_SHOP"},
                {"x": 8, "z": 4, "dir": "E", "kind": "WIN_SHOP"},
                {"x": 2, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                {"x": 4, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                {"x": 0, "z": 5, "dir": "W", "kind": "WIN_BOARDED"},
                {"x": 7, "z": 6, "dir": "N", "kind": "WIN"},
                {"x": 5, "z": 1, "dir": "E", "kind": "OPEN"},
                {"x": 5, "z": 2, "dir": "E", "kind": "OPEN"},
                {"x": 5, "z": 3, "dir": "E", "kind": "OPEN"},
                {"x": 2, "z": 3, "dir": "N", "kind": "D_INT"},
                {"x": 4, "z": 5, "dir": "E", "kind": "D_INT"},
                {"x": 6, "z": 4, "dir": "N", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 7, "z": 1, "kind": "LOOT_SUPPLY", "label": "Kassen-Vorräte"},
                {"x": 1, "z": 5, "kind": "LOOT_SUPPLY", "label": "Paletten-Lager"},
                {"x": 7, "z": 5, "kind": "LOOT_TECH", "label": "Büro-Elektronik"},
                {"x": 4, "z": 2, "kind": "LOOT_MED", "label": "Erste-Hilfe-Kasten"},
            ],
        }],
        [],
        [
            {"zoneId": "f0_sales", "floorIndex": 0, "rooms": ["market_aisles", "market_checkout"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.65, "runnerWeight": 0.35},
            {"zoneId": "f0_stock", "floorIndex": 0, "rooms": ["market_stockroom", "office_archive"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.65, "runnerWeight": 0.35},
        ],
    )

    # 3. Arztpraxis Dr. Weber (7x6, 2G, Antidot)
    p = pois["poi_arztpraxis_nord"]
    t0, r0 = _rect_grid(7, 6, "clinic_waiting")
    t1, r1 = _rect_grid(7, 6, "corridor")
    stair, rails = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 6, 0, 6, 2, "clinic_lab")
    _fill_room(r0, 4, 1, 6, 3, "clinic_lab")
    _fill_room(r0, 0, 4, 3, 5, "clinic_exam")
    _fill_room(r0, 4, 4, 6, 5, "pharmacy_storage")
    _fill_room(r1, 0, 0, 1, 2, "living_quarter")
    _fill_room(r1, 0, 3, 3, 5, "clinic_exam")
    _fill_room(r1, 4, 3, 6, 5, "office_archive")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "W", "Lindenstraße Nord (Westen)",
        {"groundExteriorMaterial": "Mat_Plaster_MutedSage", "upperExteriorMaterial": "Mat_Plaster_OldTownCream", "interiorWallMaterial": "Mat_Interior_WallSage", "floorMaterial": "Mat_Interior_FloorTile", "roofStyle": "hip_slate", "roofMaterial": "Mat_RoofSlate", "windowFrameMaterial": "Mat_Trim_WhitePVC", "facadeAccents": {"chimney": True, "dormers": True, "gutters": True, "downspouts": True, "beltCornice": True}, "heroLandmark": "Arztpraxis_EntranceCanopy"},
        {
            "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
            "corridor": {"label": "Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
            "clinic_waiting": {"label": "Empfang & Warten", "roomType": "clinic_waiting", "lootTier": "med_standard", "antidoteEligible": False},
            "clinic_lab": {"label": "Impf- & Blutlabor", "roomType": "clinic_lab", "lootTier": "med_high", "antidoteEligible": True},
            "clinic_exam": {"label": "Behandlungsraum", "roomType": "clinic_exam", "lootTier": "med_high", "antidoteEligible": True},
            "pharmacy_storage": {"label": "Medikamenten-Lager", "roomType": "pharmacy_storage", "lootTier": "med_high", "antidoteEligible": True},
            "office_archive": {"label": "Patienten-Archiv", "roomType": "office_archive", "lootTier": "tech", "antidoteEligible": False},
            "living_quarter": {"label": "Bereitschaftsraum", "roomType": "living_quarter", "lootTier": "supply", "antidoteEligible": False},
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Empfang & Labor)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 2, "dir": "W", "kind": "D_EXT", "label": "Praxiseingang"},
                    {"x": 5, "z": 5, "dir": "N", "kind": "D_EXT", "label": "Park-Zugang"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 6, "z": 4, "dir": "E", "kind": "WIN_BOARDED"},
                    {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                    {"x": 3, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 5, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 3, "z": 4, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 5, "z": 2, "kind": "LOOT_MED", "label": "Kühlschrank-Antidot"},
                    {"x": 6, "z": 5, "kind": "LOOT_SUPPLY", "label": "Verbands-Lager"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. Obergeschoss (Praxis 2 & Archiv)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 6, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 5, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 3, "z": 4, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 4, "kind": "LOOT_MED", "label": "OP-Schrank"},
                    {"x": 5, "z": 4, "kind": "LOOT_TECH", "label": "Diagnose-PC"},
                ],
            },
        ],
        [stair],
        [
            {"zoneId": "f0_clinic", "floorIndex": 0, "rooms": ["clinic_waiting", "clinic_lab", "clinic_exam", "pharmacy_storage"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.6, "runnerWeight": 0.4},
            {"zoneId": "f1_clinic", "floorIndex": 1, "rooms": ["clinic_exam", "office_archive", "corridor", "living_quarter"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.6, "runnerWeight": 0.4},
        ],
    )

    # 4. KFZ-Werkstatt & Gewerbehof (9x7, 2G)
    p = pois["poi_kfz_werkstatt"]
    t0, r0 = _rect_grid(9, 7, "workshop_bay")
    t1, r1 = _rect_grid(9, 7, "corridor")
    stair, rails = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 6, 0, 8, 3, "workshop_parts")
    _fill_room(r0, 6, 4, 8, 6, "workshop_office")
    _fill_room(r1, 0, 0, 1, 2, "living_quarter")
    _fill_room(r1, 0, 3, 4, 6, "workshop_parts")
    _fill_room(r1, 5, 3, 8, 6, "workshop_office")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "W", "Industriering Ost (Westen)",
        {"groundExteriorMaterial": "Mat_Concrete", "upperExteriorMaterial": "Mat_CorrugatedMetal", "interiorWallMaterial": "Mat_Interior_WallPlaster", "floorMaterial": "Mat_Interior_FloorConcrete", "roofStyle": "industrial_flat", "roofMaterial": "Mat_Roof_BitumenFlat", "windowFrameMaterial": "Mat_MetalDark", "facadeAccents": {"downspouts": True, "beltCornice": True}, "heroLandmark": "Werkstatt_GantrySign"},
        {
            "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
            "corridor": {"label": "Galerie-Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
            "workshop_bay": {"label": "Montagehalle", "roomType": "workshop_bay", "lootTier": "tech", "antidoteEligible": False},
            "workshop_parts": {"label": "Ersatzteil-Lager", "roomType": "workshop_parts", "lootTier": "tech", "antidoteEligible": False},
            "workshop_office": {"label": "Disposition & Büro", "roomType": "workshop_office", "lootTier": "tech", "antidoteEligible": False},
            "living_quarter": {"label": "Pausenraum", "roomType": "living_quarter", "lootTier": "supply", "antidoteEligible": False},
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Montagehalle & Teilelager)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Hallentor West"},
                    {"x": 3, "z": 6, "dir": "N", "kind": "D_EXT", "label": "Hoftor Nord"},
                    {"x": 8, "z": 5, "dir": "E", "kind": "D_EXT", "label": "Büroeingang Ost"},
                    {"x": 0, "z": 5, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 7, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 8, "z": 2, "dir": "E", "kind": "WIN_BOARDED"},
                    {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                    {"x": 5, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 5, "z": 5, "dir": "E", "kind": "D_INT"},
                    {"x": 7, "z": 3, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 7, "z": 1, "kind": "LOOT_TECH", "label": "KFZ-Ersatzteile"},
                    {"x": 7, "z": 5, "kind": "LOOT_SUPPLY", "label": "Werkzeugkoffer"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. Obergeschoss (Teile-Empore & Büro)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 8, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 8, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 5, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 5, "kind": "LOOT_TECH", "label": "Batterien & Kabel"},
                    {"x": 0, "z": 1, "kind": "LOOT_MED", "label": "Betriebs-Verbandkasten"},
                ],
            },
        ],
        [stair],
        [
            {"zoneId": "f0_bay", "floorIndex": 0, "rooms": ["workshop_bay", "workshop_parts", "workshop_office"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.6, "runnerWeight": 0.4},
            {"zoneId": "f1_upper", "floorIndex": 1, "rooms": ["workshop_parts", "workshop_office", "corridor", "living_quarter"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.6, "runnerWeight": 0.4},
        ],
    )

    # 5. Klinker-Reihenhaus West (6x5, 2G — schmaler Flur, Wohnküche, Bad, Büro & Gästezimmer)
    p = pois["poi_reihenhaus_west"]
    t0, r0 = _rect_grid(6, 5, "kitchen")
    t1, r1 = _rect_grid(6, 5, "corridor")
    st, rl = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 0, 1, 0, 4, "corridor")
    _fill_room(r0, 1, 1, 3, 1, "bathroom")
    _fill_room(r0, 1, 2, 3, 4, "kitchen")
    _fill_room(r0, 4, 1, 5, 2, "living_quarter")
    _fill_room(r0, 4, 3, 5, 4, "living_room")
    _fill_room(r1, 0, 0, 1, 1, "bedroom")
    _fill_room(r1, 0, 2, 2, 4, "living_quarter")
    _fill_room(r1, 3, 2, 5, 4, "bathroom")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "W", "Eichenweg (Westen)",
        {
            "groundExteriorMaterial": "Mat_ClinkerBrick",
            "upperExteriorMaterial": "Mat_ClinkerBrick",
            "interiorWallMaterial": "Mat_Interior_WallWarm",
            "floorMaterial": "Mat_Interior_WoodFloor",
            "roofStyle": "gable_terracotta",
            "roofMaterial": "Mat_RoofTiles_Terracotta",
            "windowFrameMaterial": "Mat_Trim_WhitePVC",
            "facadeAccents": {
                "chimney": True, "dormers": True, "gutters": True, "downspouts": True,
                "beltCornice": True, "shutters": True, "entranceCanopy": True,
            },
            "heroLandmark": None,
        },
        {
            "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
            "corridor": {"label": "Schmaler Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
            "bathroom": {"label": "Bad / WC", "roomType": "bathroom", "lootTier": "med_standard", "antidoteEligible": False},
            "kitchen": {"label": "Wohnküche", "roomType": "kitchen", "lootTier": "supply", "antidoteEligible": False},
            "living_room": {"label": "Wohnstube", "roomType": "living_room", "lootTier": "supply", "antidoteEligible": False},
            "living_quarter": {"label": "Büro / Gast", "roomType": "living_quarter", "lootTier": "tech", "antidoteEligible": False},
            "bedroom": {"label": "Schlafzimmer", "roomType": "bedroom", "lootTier": "supply", "antidoteEligible": False},
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Flur, Wohnküche, Bad & Büro)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 2, "dir": "W", "kind": "D_EXT", "label": "Haustür"},
                    {"x": 5, "z": 4, "dir": "E", "kind": "D_EXT", "label": "Gartentür Ost"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 1, "dir": "E", "kind": "WIN_BOARDED"},
                    {"x": 5, "z": 3, "dir": "E", "kind": "WIN_BROKEN"},
                    {"x": 0, "z": 1, "dir": "S", "kind": "D_INT"},
                    {"x": 0, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 0, "z": 3, "dir": "E", "kind": "D_INT"},
                    {"x": 3, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 3, "z": 3, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 2, "z": 4, "kind": "LOOT_SUPPLY", "label": "Speisekammer"},
                    {"x": 5, "z": 1, "kind": "LOOT_TECH", "label": "Home-Office-PC"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. Obergeschoss (Schlaf-, Gästezimmer & Bad)",
                "tiles": t1, "roomGrid": r1,
                "openings": rl + [
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 4, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 3, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 1, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 1, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 4, "z": 4, "kind": "LOOT_MED", "label": "Badschrank-Apotheke"},
                    {"x": 0, "z": 4, "kind": "LOOT_SUPPLY", "label": "Kleiderschrank"},
                ],
            },
        ],
        [st],
        [
            {"zoneId": "f0_rhw", "floorIndex": 0, "rooms": ["kitchen", "living_room", "living_quarter"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.75, "runnerWeight": 0.25},
            {"zoneId": "f1_rhw", "floorIndex": 1, "rooms": ["bedroom", "living_quarter", "corridor"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.75, "runnerWeight": 0.25},
        ],
    )

    # 6. Einfamilienhaus am Park (6x5, 2G — offenes Terrassen-Wohnzimmer & Walmdach!)
    p = pois["poi_efh_park"]
    t0, r0 = _rect_grid(6, 5, "living_room")
    t1, r1 = _rect_grid(6, 5, "corridor")
    st, rl = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 4, 1, 5, 1, "bathroom")
    _fill_room(r0, 4, 2, 5, 4, "kitchen")
    _fill_room(r1, 0, 0, 1, 2, "bedroom")
    _fill_room(r1, 2, 2, 3, 2, "corridor")
    _fill_room(r1, 4, 2, 5, 4, "bathroom")
    _fill_room(r1, 0, 3, 3, 4, "living_quarter")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "W", "Eichenweg Nord",
        {
            "groundExteriorMaterial": "Mat_Plaster_WarmSand",
            "upperExteriorMaterial": "Mat_Plaster_OldTownCream",
            "interiorWallMaterial": "Mat_Interior_WallWarm",
            "floorMaterial": "Mat_Interior_WoodFloor",
            "roofStyle": "hip_terracotta",
            "roofMaterial": "Mat_RoofTiles_Terracotta",
            "windowFrameMaterial": "Mat_Trim_WarmWood",
            "facadeAccents": {
                "chimney": True, "dormers": True, "gutters": True, "downspouts": True,
                "beltCornice": True, "shutters": True, "entranceCanopy": True,
            },
            "heroLandmark": None,
        },
        {
            "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
            "corridor": {"label": "Galerie-Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
            "living_room": {"label": "Wohn- & Essbereich", "roomType": "living_room", "lootTier": "supply", "antidoteEligible": False},
            "kitchen": {"label": "Offene Küche", "roomType": "kitchen", "lootTier": "supply", "antidoteEligible": False},
            "bathroom": {"label": "Bad / Dusche", "roomType": "bathroom", "lootTier": "med_standard", "antidoteEligible": False},
            "bedroom": {"label": "Eltern-Schlafzimmer", "roomType": "bedroom", "lootTier": "supply", "antidoteEligible": False},
            "living_quarter": {"label": "Kinderzimmer", "roomType": "living_quarter", "lootTier": "tech", "antidoteEligible": False},
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Offenes Wohnen & Parkterrasse)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 2, "dir": "W", "kind": "D_EXT", "label": "Haustür"},
                    {"x": 2, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Terrassentür Park"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 4, "dir": "N", "kind": "WIN_BROKEN"},
                    {"x": 5, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 5, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                    {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 3, "z": 3, "dir": "E", "kind": "OPEN"},
                    {"x": 3, "z": 4, "dir": "E", "kind": "OPEN"},
                ],
                "anchors": [
                    {"x": 5, "z": 3, "kind": "LOOT_SUPPLY", "label": "Küchen-Insel"},
                    {"x": 1, "z": 3, "kind": "LOOT_SUPPLY", "label": "Parkblick-Schrank"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. Obergeschoss (Eltern, Kinder & Bad)",
                "tiles": t1, "roomGrid": r1,
                "openings": rl + [
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 3, "dir": "E", "kind": "WIN"},
                    {"x": 5, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 1, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 5, "z": 4, "kind": "LOOT_MED", "label": "Hausapotheke"},
                    {"x": 0, "z": 4, "kind": "LOOT_TECH", "label": "Schreibtisch-Loot"},
                ],
            },
        ],
        [st],
        [
            {"zoneId": "f0_efhp", "floorIndex": 0, "rooms": ["living_room", "kitchen"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.75, "runnerWeight": 0.25},
            {"zoneId": "f1_efhp", "floorIndex": 1, "rooms": ["bedroom", "living_quarter", "corridor"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.75, "runnerWeight": 0.25},
        ],
    )

    # 7. Garagenhof Südwest (6x4, 1G)
    p = pois["poi_garagenhof_sw"]
    t0, r0 = _rect_grid(6, 4, "garage_bay")
    _fill_room(r0, 4, 0, 5, 3, "workshop_parts")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "W", "Eichenweg Süd",
        {"groundExteriorMaterial": "Mat_Concrete", "upperExteriorMaterial": "Mat_Concrete", "interiorWallMaterial": "Mat_Interior_WallPlaster", "floorMaterial": "Mat_Interior_FloorConcrete", "roofStyle": "flat_parapet", "roofMaterial": "Mat_Roof_BitumenFlat", "windowFrameMaterial": "Mat_MetalDark", "facadeAccents": {"downspouts": True}, "heroLandmark": None},
        {
            "garage_bay": {"label": "Doppelgarage", "roomType": "garage_bay", "lootTier": "supply", "antidoteEligible": False},
            "workshop_parts": {"label": "Werkbank-Kammer", "roomType": "workshop_parts", "lootTier": "tech", "antidoteEligible": False},
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Garagenhof)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 0, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Garagentor West"},
                {"x": 2, "z": 3, "dir": "N", "kind": "D_EXT", "label": "Hoftür Nord"},
                {"x": 5, "z": 2, "dir": "E", "kind": "WIN_BOARDED"},
                {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 3, "z": 2, "dir": "E", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 1, "z": 2, "kind": "LOOT_SUPPLY", "label": "Kofferraum-Kiste"},
                {"x": 4, "z": 1, "kind": "LOOT_TECH", "label": "Werkzeug-Schrank"},
            ],
        }],
        [],
        [{"zoneId": "f0_garage", "floorIndex": 0, "rooms": ["garage_bay", "workshop_parts"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.75, "runnerWeight": 0.25}],
    )

    # 8. Sanitätsstation Checkpoint (6x5, 1G, 3 Räume, Antidot) — Unified German Medical Station Concept (Issue #26)
    p = pois["poi_sanitaetszelt_sued"]
    t0, r0 = _rect_grid(6, 5, "reception")
    _fill_room(r0, 0, 2, 3, 4, "triage_ward")
    _fill_room(r0, 0, 0, 3, 1, "triage_supply")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "E", "Checkpoint Süd (Lindenstraße)",
        {
            "groundExteriorMaterial": "Mat_Plaster_OldTownCream",
            "upperExteriorMaterial": "Mat_Plaster_OldTownCream",
            "interiorWallMaterial": "Mat_Interior_WallSage",
            "floorMaterial": "Mat_Interior_FloorTile",
            "roofStyle": "flat_parapet",
            "roofMaterial": "Mat_Roof_BitumenFlat",
            "windowFrameMaterial": "Mat_Trim_WhitePVC",
            "facadeAccents": {"downspouts": True},
            "heroLandmark": "Checkpoint_QuarantineArch",
        },
        {
            "reception": {"label": "Empfang & Triage", "roomType": "clinic_waiting", "lootTier": "med_standard", "antidoteEligible": False},
            "triage_ward": {"label": "Behandlungsraum", "roomType": "triage_ward", "lootTier": "med_high", "antidoteEligible": True},
            "triage_supply": {"label": "Med-Lager", "roomType": "triage_supply", "lootTier": "med_high", "antidoteEligible": True},
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Empfang, Behandlung & Med-Lager)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 5, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Praxis-Haupteingang Ost"},
                {"x": 2, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Nord-Zugang"},
                {"x": 5, "z": 0, "dir": "E", "kind": "WIN"},
                {"x": 5, "z": 4, "dir": "E", "kind": "WIN"},
                {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                {"x": 0, "z": 4, "dir": "N", "kind": "WIN_BROKEN"},
                {"x": 2, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 4, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 3, "z": 3, "dir": "E", "kind": "D_INT"},
                {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
                {"x": 1, "z": 1, "dir": "N", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 4, "z": 0, "kind": "LOOT_SUPPLY", "label": "Notrationen"},
                {"x": 1, "z": 3, "kind": "LOOT_MED", "label": "Behandlungs-Wagen"},
                {"x": 0, "z": 0, "kind": "LOOT_MED", "label": "Quarantäne-Antidot"},
            ],
        }],
        [],
        [{"zoneId": "f0_triage", "floorIndex": 0, "rooms": ["reception", "triage_ward", "triage_supply"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.6, "runnerWeight": 0.4}],
    )

    # 9. Sperr-Wachposten Südost (5x4, 1G)
    p = pois["poi_wachposten_so"]
    t0, r0 = _rect_grid(5, 4, "guard_room")
    _fill_room(r0, 3, 0, 4, 3, "armory")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "S", "Sperrlinie Süd",
        {"groundExteriorMaterial": "Mat_Plaster_WarmSand", "upperExteriorMaterial": "Mat_Plaster_WarmSand", "interiorWallMaterial": "Mat_Interior_WallPlaster", "floorMaterial": "Mat_Interior_FloorConcrete", "roofStyle": "hip_brown", "roofMaterial": "Mat_RoofTiles_WeatheredBrown", "windowFrameMaterial": "Mat_Trim_WarmWood", "facadeAccents": {"chimney": True, "gutters": True, "downspouts": True, "entranceCanopy": True}, "heroLandmark": None},
        {
            "guard_room": {"label": "Wachstube", "roomType": "guard_room", "lootTier": "supply", "antidoteEligible": False},
            "armory": {"label": "Funk & Munition", "roomType": "armory", "lootTier": "tech", "antidoteEligible": False},
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Wachposten)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 1, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Posten-Tür Süd"},
                {"x": 4, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Ausgang Ost"},
                {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                {"x": 1, "z": 3, "dir": "N", "kind": "WIN"},
                {"x": 2, "z": 2, "dir": "E", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 1, "z": 2, "kind": "LOOT_SUPPLY", "label": "Wach-Spind"},
                {"x": 4, "z": 1, "kind": "LOOT_TECH", "label": "Munitions- & Funkkiste"},
            ],
        }],
        [],
        [{"zoneId": "f0_guard", "floorIndex": 0, "rooms": ["guard_room", "armory"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.65, "runnerWeight": 0.35}],
    )

    # 10. Trafo- & Lagerhaus Nordost (5x4, 1G)
    p = pois["poi_trafo_nordost"]
    t0, r0 = _rect_grid(5, 4, "electrical_room")
    _fill_room(r0, 3, 0, 4, 3, "workshop_parts")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "E", "Industriering Nordost",
        {"groundExteriorMaterial": "Mat_Clinker_DarkBrown", "upperExteriorMaterial": "Mat_Clinker_DarkBrown", "interiorWallMaterial": "Mat_Interior_WallPlaster", "floorMaterial": "Mat_Interior_FloorConcrete", "roofStyle": "industrial_shed", "roofMaterial": "Mat_Roof_BitumenFlat", "windowFrameMaterial": "Mat_Trim_WhitePVC", "facadeAccents": {"gutters": True, "downspouts": True}, "heroLandmark": None},
        {
            "electrical_room": {"label": "Schaltanlage", "roomType": "electrical_room", "lootTier": "tech", "antidoteEligible": False},
            "workshop_parts": {"label": "Batterie-Lager", "roomType": "workshop_parts", "lootTier": "tech", "antidoteEligible": False},
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Trafo-Station)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 4, "z": 1, "dir": "E", "kind": "D_EXT", "label": "Techniktür Ost"},
                {"x": 1, "z": 3, "dir": "N", "kind": "D_EXT", "label": "Wartungstür Nord"},
                {"x": 0, "z": 1, "dir": "W", "kind": "WIN_BOARDED"},
                {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 1, "z": 1, "kind": "LOOT_TECH", "label": "Schaltschrank-Teile"},
                {"x": 4, "z": 2, "kind": "LOOT_TECH", "label": "Akku-Regal"},
            ],
        }],
        [],
        [{"zoneId": "f0_trafo", "floorIndex": 0, "rooms": ["electrical_room", "workshop_parts"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.7, "runnerWeight": 0.3}],
    )

    return out


def _build_sector_02_buildings(world: dict, meta: dict) -> dict:
    pois = {p["id"]: p for p in world["pois"]}
    pads = {k: v["padElevationMeters"] for k, v in meta["pois"].items()}
    sid = world["sectorId"]
    out = {}

    # 1. Grundschule Am Wall (10x7, 2G, Main)
    p = pois["poi_grundschule"]
    t0, r0 = _rect_grid(10, 7, "school_hall")
    t1, r1 = _rect_grid(10, 7, "school_hall")
    stair, rails = _apply_standard_stair(t0, r0, t1, r1, "school_hall")
    _fill_room(r0, 6, 0, 9, 2, "office_archive")
    _fill_room(r0, 0, 4, 4, 6, "classroom")
    _fill_room(r0, 5, 4, 9, 6, "teachers_lounge")
    _fill_room(r1, 0, 0, 1, 2, "office_archive")
    _fill_room(r1, 0, 4, 4, 6, "classroom")
    _fill_room(r1, 5, 4, 9, 6, "teachers_lounge")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "W", "Schulhof & Schulring (Westen)",
        {"groundExteriorMaterial": "Mat_ClinkerBrick", "upperExteriorMaterial": "Mat_ClinkerBrick", "interiorWallMaterial": "Mat_Interior_WallPlaster", "floorMaterial": "Mat_Interior_FloorTile", "roofStyle": "gable_terracotta", "roofMaterial": "Mat_RoofTiles_Terracotta", "windowFrameMaterial": "Mat_Trim_WhitePVC", "facadeAccents": {"gutters": True, "downspouts": True, "beltCornice": True}, "heroLandmark": "Grundschule_ClockPortal"},
        {
            "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
            "school_hall": {"label": "Schulflur", "roomType": "school_hall", "lootTier": "none", "antidoteEligible": False},
            "classroom": {"label": "Klassenzimmer", "roomType": "classroom", "lootTier": "supply", "antidoteEligible": False},
            "teachers_lounge": {"label": "Lehrerzimmer", "roomType": "teachers_lounge", "lootTier": "supply", "antidoteEligible": False},
            "office_archive": {"label": "Sekretariat / Technik", "roomType": "office_archive", "lootTier": "tech", "antidoteEligible": False},
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Schulfoyer, Klassen & Sekretariat)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Schulhof-Portal"},
                    {"x": 9, "z": 3, "dir": "E", "kind": "D_EXT", "label": "Ost-Ausgang"},
                    {"x": 3, "z": 6, "dir": "N", "kind": "D_EXT", "label": "Nordwall-Tür"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 5, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 7, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 8, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 9, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 9, "z": 5, "dir": "E", "kind": "WIN"},
                    {"x": 7, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 8, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                    {"x": 6, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 2, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 7, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 5, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 8, "z": 1, "kind": "LOOT_TECH", "label": "Sekretariat-Funk"},
                    {"x": 7, "z": 5, "kind": "LOOT_MED", "label": "Schul-Sanitätskasten"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. Obergeschoss (Klassenräume & Lehrmittel)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 5, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 8, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 9, "z": 5, "dir": "E", "kind": "WIN"},
                    {"x": 9, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 7, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 1, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 7, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 5, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 0, "z": 1, "kind": "LOOT_TECH", "label": "Lehrmittel-Elektronik"},
                    {"x": 1, "z": 5, "kind": "LOOT_SUPPLY", "label": "Rucksack-Depot"},
                ],
            },
        ],
        [stair],
        [
            {"zoneId": "f0_school", "floorIndex": 0, "rooms": ["school_hall", "classroom", "teachers_lounge", "office_archive"], "minCount": 2, "maxCount": 3, "walkerWeight": 0.55, "runnerWeight": 0.45},
            {"zoneId": "f1_school", "floorIndex": 1, "rooms": ["school_hall", "classroom", "teachers_lounge", "office_archive"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # 2. Turnhalle (Not-Lazarett) (9x6, 1G, Main, Antidot)
    p = pois["poi_turnhalle_lazarett"]
    t0, r0 = _rect_grid(9, 6, "gym_court")
    _fill_room(r0, 0, 0, 2, 2, "triage_supply")
    _fill_room(r0, 0, 3, 2, 5, "gym_locker")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "E", "Schulhof (Osten)",
        {"groundExteriorMaterial": "Mat_Concrete", "upperExteriorMaterial": "Mat_CorrugatedMetal", "interiorWallMaterial": "Mat_Interior_WallSage", "floorMaterial": "Mat_Interior_FloorConcrete", "roofStyle": "industrial_flat", "roofMaterial": "Mat_Roof_BitumenFlat", "windowFrameMaterial": "Mat_MetalDark", "facadeAccents": {"downspouts": True}, "heroLandmark": "Turnhalle_RedCrossBanner"},
        {
            "gym_court": {"label": "Lazarett-Halle", "roomType": "gym_court", "lootTier": "med_high", "antidoteEligible": True},
            "triage_supply": {"label": "Antidot-Depot", "roomType": "triage_supply", "lootTier": "med_high", "antidoteEligible": True},
            "gym_locker": {"label": "Umkleide & Gerät", "roomType": "gym_locker", "lootTier": "supply", "antidoteEligible": False},
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Turnhalle · Not-Lazarett)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 8, "z": 3, "dir": "E", "kind": "D_EXT", "label": "Haupteingang Schulhof"},
                {"x": 5, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Süd-Tor"},
                {"x": 0, "z": 4, "dir": "W", "kind": "D_EXT", "label": "Notausgang West"},
                {"x": 8, "z": 1, "dir": "E", "kind": "WIN"},
                {"x": 8, "z": 5, "dir": "E", "kind": "WIN"},
                {"x": 4, "z": 5, "dir": "N", "kind": "WIN"},
                {"x": 6, "z": 5, "dir": "N", "kind": "WIN"},
                {"x": 0, "z": 1, "dir": "W", "kind": "WIN_BOARDED"},
                {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                {"x": 2, "z": 4, "dir": "E", "kind": "D_INT"},
                {"x": 1, "z": 2, "dir": "N", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 5, "z": 3, "kind": "LOOT_MED", "label": "Feldbett-Triage"},
                {"x": 1, "z": 1, "kind": "LOOT_MED", "label": "Not-Lazarett-Antidot"},
                {"x": 1, "z": 4, "kind": "LOOT_SUPPLY", "label": "Umkleide-Vorräte"},
                {"x": 7, "z": 4, "kind": "LOOT_TECH", "label": "Notstrom-Technik"},
            ],
        }],
        [],
        [
            {"zoneId": "f0_gym", "floorIndex": 0, "rooms": ["gym_court"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.55, "runnerWeight": 0.45},
            {"zoneId": "f0_locker", "floorIndex": 0, "rooms": ["triage_supply", "gym_locker"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # 3. Altes Rathaus & Bürgeramt (8x7, 2G, Main)
    p = pois["poi_altstadt_rathaus"]
    t0, r0 = _rect_grid(8, 7, "civic_foyer")
    t1, r1 = _rect_grid(8, 7, "corridor")
    stair, rails = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 6, 0, 7, 3, "office_archive")
    _fill_room(r0, 0, 4, 3, 6, "council_hall")
    _fill_room(r0, 4, 4, 7, 6, "office_archive")
    _fill_room(r1, 0, 0, 1, 2, "office_archive")
    _fill_room(r1, 0, 3, 4, 6, "council_hall")
    _fill_room(r1, 5, 3, 7, 6, "office_archive")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "W", "Marktplatz (Südwesten)",
        {"groundExteriorMaterial": "Mat_Plaster_OldTownCream", "upperExteriorMaterial": "Mat_Plaster_OldTownCream", "interiorWallMaterial": "Mat_Interior_WallWarm", "floorMaterial": "Mat_Interior_FloorTile", "roofStyle": "gable_terracotta", "roofMaterial": "Mat_RoofTiles_Terracotta", "windowFrameMaterial": "Mat_Trim_WarmWood", "facadeAccents": {"gutters": True, "downspouts": True, "beltCornice": True, "shutters": True}, "heroLandmark": "Rathaus_GableArch"},
        {
            "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
            "corridor": {"label": "Galerie-Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
            "civic_foyer": {"label": "Bürger-Foyer", "roomType": "civic_foyer", "lootTier": "supply", "antidoteEligible": False},
            "council_hall": {"label": "Ratssaal / Krisenstab", "roomType": "council_hall", "lootTier": "tech", "antidoteEligible": False},
            "office_archive": {"label": "Archiv & Funk", "roomType": "office_archive", "lootTier": "tech", "antidoteEligible": False},
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Bürger-Foyer & Krisenstab)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 2, "dir": "W", "kind": "D_EXT", "label": "Rathaus-Portal"},
                    {"x": 5, "z": 6, "dir": "N", "kind": "D_EXT", "label": "Hinterhof Nord"},
                    {"x": 0, "z": 5, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 7, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 7, "z": 1, "dir": "E", "kind": "WIN_BOARDED"},
                    {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                    {"x": 5, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 5, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 3, "z": 5, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 5, "kind": "LOOT_TECH", "label": "Krisenstab-Funk"},
                    {"x": 6, "z": 1, "kind": "LOOT_SUPPLY", "label": "Notfall-Vorrat"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. Obergeschoss (Großer Ratssaal & Büro)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 7, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 7, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 5, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 2, "z": 5, "kind": "LOOT_TECH", "label": "Ratssaal-Technik"},
                    {"x": 6, "z": 4, "kind": "LOOT_MED", "label": "Bürgermeister-Medkit"},
                ],
            },
        ],
        [stair],
        [
            {"zoneId": "f0_rathaus", "floorIndex": 0, "rooms": ["civic_foyer", "council_hall", "office_archive"], "minCount": 2, "maxCount": 3, "walkerWeight": 0.6, "runnerWeight": 0.4},
            {"zoneId": "f1_rathaus", "floorIndex": 1, "rooms": ["council_hall", "office_archive", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.6, "runnerWeight": 0.4},
        ],
    )

    # 4. Markt-Apotheke & Drogerie (7x6, 2G, Main, Antidot)
    p = pois["poi_markt_apotheke"]
    t0, r0 = _rect_grid(7, 6, "pharmacy_sales")
    t1, r1 = _rect_grid(7, 6, "corridor")
    stair, rails = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 0, 1, 2, 3, "pharmacy_backroom")
    _fill_room(r0, 0, 4, 2, 5, "pharmacy_storage")
    _fill_room(r1, 0, 0, 1, 2, "bedroom")
    _fill_room(r1, 0, 3, 3, 5, "living_room")
    _fill_room(r1, 4, 3, 6, 5, "office_archive")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "E", "Marktplatz (Nordosten)",
        {"groundExteriorMaterial": "Mat_ClinkerBrick", "upperExteriorMaterial": "Mat_HalfTimber_Altstadt", "interiorWallMaterial": "Mat_Interior_WallSage", "floorMaterial": "Mat_Interior_FloorTile", "roofStyle": "gable_brown", "roofMaterial": "Mat_RoofTiles_WeatheredBrown", "windowFrameMaterial": "Mat_Trim_WhitePVC", "facadeAccents": {"chimney": True, "dormers": True, "gutters": True, "downspouts": True, "beltCornice": True, "shutters": True}, "heroLandmark": "MarktApotheke_Sign"},
        {
            "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
            "corridor": {"label": "Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
            "pharmacy_sales": {"label": "Markt-Apotheke", "roomType": "pharmacy_sales", "lootTier": "med_standard", "antidoteEligible": True},
            "pharmacy_backroom": {"label": "Rezeptur-Labor", "roomType": "pharmacy_backroom", "lootTier": "med_high", "antidoteEligible": True},
            "pharmacy_storage": {"label": "Drogerie-Lager", "roomType": "pharmacy_storage", "lootTier": "supply", "antidoteEligible": False},
            "living_room": {"label": "Apotheker-Wohnung", "roomType": "living_room", "lootTier": "supply", "antidoteEligible": False},
            "bedroom": {"label": "Schlafkammer", "roomType": "bedroom", "lootTier": "supply", "antidoteEligible": False},
            "office_archive": {"label": "Kontor & Tresor", "roomType": "office_archive", "lootTier": "med_high", "antidoteEligible": True},
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Apotheke & Drogerie)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 6, "z": 3, "dir": "E", "kind": "D_EXT", "label": "Markt-Eingang"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "D_EXT", "label": "Schmiedegasse"},
                    {"x": 6, "z": 1, "dir": "E", "kind": "WIN_SHOP"},
                    {"x": 6, "z": 2, "dir": "E", "kind": "WIN_SHOP"},
                    {"x": 6, "z": 4, "dir": "E", "kind": "WIN_SHOP"},
                    {"x": 4, "z": 5, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 5, "z": 5, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN_BOARDED"},
                    {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                    {"x": 2, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 4, "dir": "E", "kind": "D_INT"},
                    {"x": 1, "z": 3, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 2, "kind": "LOOT_MED", "label": "Rezeptur-Antidot"},
                    {"x": 1, "z": 5, "kind": "LOOT_SUPPLY", "label": "Drogerie-Vorräte"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. Obergeschoss (Wohnung & Kontor)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 6, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 5, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 3, "z": 4, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 5, "z": 4, "kind": "LOOT_MED", "label": "Kontor-Giftschrank"},
                    {"x": 1, "z": 4, "kind": "LOOT_SUPPLY", "label": "Wohnungs-Vorräte"},
                ],
            },
        ],
        [stair],
        [
            {"zoneId": "f0_mapo", "floorIndex": 0, "rooms": ["pharmacy_sales", "pharmacy_backroom", "pharmacy_storage"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.6, "runnerWeight": 0.4},
            {"zoneId": "f1_mapo", "floorIndex": 1, "rooms": ["living_room", "office_archive", "corridor", "bedroom"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.6, "runnerWeight": 0.4},
        ],
    )

    # 5. Pfarrheim & Hilfsstation (7x6, 2G, Secondary, Antidot)
    p = pois["poi_pfarrheim_ost"]
    t0, r0 = _rect_grid(7, 6, "parish_hall")
    t1, r1 = _rect_grid(7, 6, "corridor")
    stair, rails = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 4, 1, 6, 3, "soup_kitchen")
    _fill_room(r0, 6, 0, 6, 0, "soup_kitchen")
    _fill_room(r0, 4, 4, 6, 5, "triage_supply")
    _fill_room(r1, 0, 0, 1, 2, "office_archive")
    _fill_room(r1, 0, 3, 3, 5, "parish_hall")
    _fill_room(r1, 4, 3, 6, 5, "living_quarter")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "W", "Kirchgasse Ost (Westen)",
        {"groundExteriorMaterial": "Mat_Clinker_DarkBrown", "upperExteriorMaterial": "Mat_Plaster_OldTownCream", "interiorWallMaterial": "Mat_Interior_WallWarm", "floorMaterial": "Mat_Interior_WoodFloor", "roofStyle": "hip_terracotta", "roofMaterial": "Mat_RoofTiles_Terracotta", "windowFrameMaterial": "Mat_Trim_WhitePVC", "facadeAccents": {"chimney": True, "dormers": True, "gutters": True, "downspouts": True, "beltCornice": True, "entranceCanopy": True}, "heroLandmark": None},
        {
            "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
            "corridor": {"label": "Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
            "parish_hall": {"label": "Gemeindesaal", "roomType": "parish_hall", "lootTier": "supply", "antidoteEligible": False},
            "soup_kitchen": {"label": "Suppenküche", "roomType": "soup_kitchen", "lootTier": "supply", "antidoteEligible": False},
            "triage_supply": {"label": "Hilfs-Medizinraum", "roomType": "triage_supply", "lootTier": "med_high", "antidoteEligible": True},
            "office_archive": {"label": "Pfarrbüro", "roomType": "office_archive", "lootTier": "tech", "antidoteEligible": False},
            "living_quarter": {"label": "Unterkunft", "roomType": "living_quarter", "lootTier": "supply", "antidoteEligible": False},
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Saal, Küche & Hilfsstation)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Kirchplatz-Portal"},
                    {"x": 5, "z": 5, "dir": "N", "kind": "D_EXT", "label": "Garteneingang"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                    {"x": 3, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 3, "z": 4, "dir": "E", "kind": "D_INT"},
                    {"x": 5, "z": 3, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 6, "z": 5, "kind": "LOOT_MED", "label": "Hilfsstation-Antidot"},
                    {"x": 5, "z": 2, "kind": "LOOT_SUPPLY", "label": "Suppenküchen-Konserven"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. Obergeschoss (Gruppenraum & Büro)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 5, "z": 2, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 4, "kind": "LOOT_SUPPLY", "label": "Spenden-Kisten"},
                    {"x": 0, "z": 1, "kind": "LOOT_TECH", "label": "Pfarrbüro-Funk"},
                ],
            },
        ],
        [stair],
        [
            {"zoneId": "f0_pfarr", "floorIndex": 0, "rooms": ["parish_hall", "soup_kitchen", "triage_supply"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.65, "runnerWeight": 0.35},
            {"zoneId": "f1_pfarr", "floorIndex": 1, "rooms": ["parish_hall", "living_quarter", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.65, "runnerWeight": 0.35},
        ],
    )

    # 6. Altes Postamt (6x5, 1G)
    p = pois["poi_postamt_ost"]
    t0, r0 = _rect_grid(6, 5, "post_counter")
    _fill_room(r0, 0, 2, 2, 4, "mail_sorting")
    _fill_room(r0, 3, 3, 5, 4, "office_archive")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "N", "Marktstraße Ost (Norden)",
        {"groundExteriorMaterial": "Mat_Plaster_WarmSand", "upperExteriorMaterial": "Mat_Plaster_WarmSand", "interiorWallMaterial": "Mat_Interior_WallPlaster", "floorMaterial": "Mat_Interior_FloorTile", "roofStyle": "hip_slate", "roofMaterial": "Mat_RoofSlate", "windowFrameMaterial": "Mat_Trim_WhitePVC", "facadeAccents": {"chimney": True, "gutters": True, "downspouts": True, "entranceCanopy": True}, "heroLandmark": None},
        {
            "post_counter": {"label": "Schalterhalle", "roomType": "post_counter", "lootTier": "supply", "antidoteEligible": False},
            "mail_sorting": {"label": "Paket-Sortierung", "roomType": "mail_sorting", "lootTier": "tech", "antidoteEligible": False},
            "office_archive": {"label": "Tresor-Büro", "roomType": "office_archive", "lootTier": "tech", "antidoteEligible": False},
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Postamt)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 5, "z": 1, "dir": "E", "kind": "D_EXT", "label": "Schalter-Eingang"},
                {"x": 1, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Paket-Rampe"},
                {"x": 4, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                {"x": 2, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                {"x": 0, "z": 3, "dir": "W", "kind": "WIN_BOARDED"},
                {"x": 2, "z": 2, "dir": "E", "kind": "D_INT"},
                {"x": 4, "z": 2, "dir": "N", "kind": "D_INT"},
                {"x": 2, "z": 3, "dir": "E", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 1, "z": 3, "kind": "LOOT_TECH", "label": "Unzugestellte Pakete"},
                {"x": 4, "z": 4, "kind": "LOOT_TECH", "label": "Post-Tresor"},
            ],
        }],
        [],
        [{"zoneId": "f0_post", "floorIndex": 0, "rooms": ["post_counter", "mail_sorting", "office_archive"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.65, "runnerWeight": 0.35}],
    )

    # 7. Eisenwaren & Werkstatt (6x5, 1G)
    p = pois["poi_eisenwaren_sued"]
    t0, r0 = _rect_grid(6, 5, "hardware_shop")
    _fill_room(r0, 3, 2, 5, 4, "workshop_parts")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "W", "Südtorstraße (Westen)",
        {"groundExteriorMaterial": "Mat_ClinkerBrick", "upperExteriorMaterial": "Mat_ClinkerBrick", "interiorWallMaterial": "Mat_Interior_WallPlaster", "floorMaterial": "Mat_Interior_FloorConcrete", "roofStyle": "gable_brown", "roofMaterial": "Mat_RoofTiles_WeatheredBrown", "windowFrameMaterial": "Mat_Trim_WarmWood", "facadeAccents": {"chimney": True, "gutters": True, "downspouts": True, "entranceCanopy": True}, "heroLandmark": None},
        {
            "hardware_shop": {"label": "Eisenwarenladen", "roomType": "hardware_shop", "lootTier": "supply", "antidoteEligible": False},
            "workshop_parts": {"label": "Werkzeug-Lager", "roomType": "workshop_parts", "lootTier": "tech", "antidoteEligible": False},
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Eisenwaren & Werkbank)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 0, "z": 2, "dir": "W", "kind": "D_EXT", "label": "Laden-Eingang"},
                {"x": 4, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Hof-Ausgang"},
                {"x": 0, "z": 1, "dir": "W", "kind": "WIN_SHOP"},
                {"x": 0, "z": 3, "dir": "W", "kind": "WIN_SHOP"},
                {"x": 5, "z": 2, "dir": "E", "kind": "WIN_BOARDED"},
                {"x": 2, "z": 3, "dir": "E", "kind": "D_INT"},
                {"x": 4, "z": 1, "dir": "N", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 1, "z": 3, "kind": "LOOT_SUPPLY", "label": "Werkzeug-Regal"},
                {"x": 4, "z": 3, "kind": "LOOT_TECH", "label": "Bunker-Materialien"},
            ],
        }],
        [],
        [{"zoneId": "f0_hw", "floorIndex": 0, "rooms": ["hardware_shop", "workshop_parts"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.65, "runnerWeight": 0.35}],
    )

    # 8. Eck-Bäckerei & Wohnhaus (6x5, 2G)
    p = pois["poi_baeckerei_sw"]
    t0, r0 = _rect_grid(6, 5, "bakery_shop")
    t1, r1 = _rect_grid(6, 5, "corridor")
    stair, rails = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 0, 1, 2, 4, "bakery_oven")
    _fill_room(r1, 0, 0, 1, 2, "bedroom")
    _fill_room(r1, 0, 3, 2, 4, "living_room")
    _fill_room(r1, 3, 2, 5, 4, "kitchen")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "E", "Schmiedegasse (Osten)",
        {"groundExteriorMaterial": "Mat_Plaster_OldTownCream", "upperExteriorMaterial": "Mat_HalfTimber_Altstadt", "interiorWallMaterial": "Mat_Interior_WallWarm", "floorMaterial": "Mat_Interior_WoodFloor", "roofStyle": "gable_terracotta", "roofMaterial": "Mat_RoofTiles_Terracotta", "windowFrameMaterial": "Mat_Trim_WarmWood", "facadeAccents": {"chimney": True, "dormers": True, "gutters": True, "downspouts": True, "beltCornice": True, "shutters": True, "entranceCanopy": True}, "heroLandmark": None},
        {
            "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
            "corridor": {"label": "Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
            "bakery_shop": {"label": "Bäckerei-Laden", "roomType": "bakery_shop", "lootTier": "supply", "antidoteEligible": False},
            "bakery_oven": {"label": "Backstube & Mehl", "roomType": "bakery_oven", "lootTier": "supply", "antidoteEligible": False},
            "living_room": {"label": "Wohnstube", "roomType": "living_room", "lootTier": "supply", "antidoteEligible": False},
            "kitchen": {"label": "Vorratsküche", "roomType": "kitchen", "lootTier": "supply", "antidoteEligible": False},
            "bedroom": {"label": "Schlafkammer", "roomType": "bedroom", "lootTier": "supply", "antidoteEligible": False},
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Bäckerei & Backstube)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 5, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Bäckerei-Tür"},
                    {"x": 1, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Backstuben-Hof"},
                    {"x": 5, "z": 3, "dir": "E", "kind": "WIN_SHOP"},
                    {"x": 4, "z": 4, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN_BOARDED"},
                    {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                    {"x": 2, "z": 2, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 4, "z": 3, "kind": "LOOT_SUPPLY", "label": "Theken-Vorräte"},
                    {"x": 1, "z": 3, "kind": "LOOT_SUPPLY", "label": "Mehl- & Konservenlager"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. Obergeschoss (Bäckerwohnung)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 4, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 3, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 3, "dir": "S", "kind": "D_INT"},
                    {"x": 4, "z": 1, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 4, "z": 3, "kind": "LOOT_SUPPLY", "label": "Speisekammer"},
                    {"x": 1, "z": 4, "kind": "LOOT_MED", "label": "Haus-Verbandkasten"},
                ],
            },
        ],
        [stair],
        [
            {"zoneId": "f0_bak", "floorIndex": 0, "rooms": ["bakery_shop", "bakery_oven"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.7, "runnerWeight": 0.3},
            {"zoneId": "f1_bak", "floorIndex": 1, "rooms": ["living_room", "kitchen", "bedroom", "corridor"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.7, "runnerWeight": 0.3},
        ],
    )

    # 9. Nordtor-Wachhaus (6x4, 1G)
    p = pois["poi_nordtor_wache"]
    t0, r0 = _rect_grid(6, 4, "guard_room")
    _fill_room(r0, 3, 0, 5, 3, "armory")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "W", "Rathausstraße Nordtor",
        {"groundExteriorMaterial": "Mat_Clinker_DarkBrown", "upperExteriorMaterial": "Mat_Clinker_DarkBrown", "interiorWallMaterial": "Mat_Interior_WallPlaster", "floorMaterial": "Mat_Interior_FloorConcrete", "roofStyle": "hip_slate", "roofMaterial": "Mat_RoofSlate", "windowFrameMaterial": "Mat_Trim_WhitePVC", "facadeAccents": {"chimney": True, "gutters": True, "downspouts": True, "entranceCanopy": True}, "heroLandmark": None},
        {
            "guard_room": {"label": "Tor-Wachstube", "roomType": "guard_room", "lootTier": "supply", "antidoteEligible": False},
            "armory": {"label": "Munitions-Kammer", "roomType": "armory", "lootTier": "tech", "antidoteEligible": False},
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Nordtor-Wachhaus)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 0, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Tor-Eingang West"},
                {"x": 4, "z": 3, "dir": "N", "kind": "D_EXT", "label": "Nordwall-Ausgang"},
                {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 5, "z": 1, "dir": "E", "kind": "WIN_BOARDED"},
                {"x": 2, "z": 2, "dir": "E", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 1, "z": 2, "kind": "LOOT_SUPPLY", "label": "Wach-Rucksack"},
                {"x": 4, "z": 1, "kind": "LOOT_TECH", "label": "9mm-Munitionskiste"},
            ],
        }],
        [],
        [{"zoneId": "f0_nwache", "floorIndex": 0, "rooms": ["guard_room", "armory"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.6, "runnerWeight": 0.4}],
    )

    # 10. Bürgerhaus Nordost (6x5, 2G)
    p = pois["poi_buergerhaus_no"]
    t0, r0 = _rect_grid(6, 5, "living_room")
    t1, r1 = _rect_grid(6, 5, "corridor")
    stair, rails = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 3, 1, 5, 4, "kitchen")
    _fill_room(r1, 0, 0, 1, 2, "bedroom")
    _fill_room(r1, 0, 3, 2, 4, "living_quarter")
    _fill_room(r1, 3, 2, 5, 4, "office_archive")
    out[p["id"]] = _make_building(
        sid, p, pads[p["id"]], "E", "Ostwall (Osten)",
        {"groundExteriorMaterial": "Mat_Plaster_MutedSage", "upperExteriorMaterial": "Mat_HalfTimber_Altstadt", "interiorWallMaterial": "Mat_Interior_WallWarm", "floorMaterial": "Mat_Interior_WoodFloor", "roofStyle": "gable_terracotta", "roofMaterial": "Mat_RoofTiles_Terracotta", "windowFrameMaterial": "Mat_Trim_WhitePVC", "facadeAccents": {"chimney": True, "dormers": True, "gutters": True, "downspouts": True, "beltCornice": True, "shutters": True, "entranceCanopy": True}, "heroLandmark": None},
        {
            "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
            "corridor": {"label": "Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
            "living_room": {"label": "Stube", "roomType": "living_room", "lootTier": "supply", "antidoteEligible": False},
            "kitchen": {"label": "Küche", "roomType": "kitchen", "lootTier": "supply", "antidoteEligible": False},
            "bedroom": {"label": "Kammer", "roomType": "bedroom", "lootTier": "supply", "antidoteEligible": False},
            "living_quarter": {"label": "Dachstube", "roomType": "living_quarter", "lootTier": "supply", "antidoteEligible": False},
            "office_archive": {"label": "Werkstatt-Zimmer", "roomType": "office_archive", "lootTier": "tech", "antidoteEligible": False},
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "Erdgeschoss (Stube & Küche)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 5, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Ostwall-Tür"},
                    {"x": 1, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Hof-Tür Nord"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 4, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                    {"x": 2, "z": 2, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 4, "z": 3, "kind": "LOOT_SUPPLY", "label": "Küchen-Vorräte"},
                    {"x": 1, "z": 3, "kind": "LOOT_SUPPLY", "label": "Truhe"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. Obergeschoss (Kammern & Werkstatt)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 3, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 3, "dir": "S", "kind": "D_INT"},
                    {"x": 4, "z": 1, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 4, "z": 3, "kind": "LOOT_TECH", "label": "Werkzeug-Kiste"},
                    {"x": 1, "z": 4, "kind": "LOOT_SUPPLY", "label": "Kleiderschrank"},
                ],
            },
        ],
        [stair],
        [
            {"zoneId": "f0_bh", "floorIndex": 0, "rooms": ["living_room", "kitchen"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.65, "runnerWeight": 0.35},
            {"zoneId": "f1_bh", "floorIndex": 1, "rooms": ["living_quarter", "office_archive", "bedroom", "corridor"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.65, "runnerWeight": 0.35},
        ],
    )

    return out


def _make_archetype(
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
    sector_id: str = "sector_01_lindenstrasse",
) -> dict:
    return {
        "schemaVersion": "1.0",
        "buildingId": building_id,
        "displayName": display_name,
        "sectorId": sector_id,
        "buildingRole": building_role,
        "archetypeId": archetype_id,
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


def _define_sector_01_archetypes() -> list:
    """Returns ordered list of (filename, archetype_dict, group) for all 7 v4 walkable archetypes."""
    defs = []

    # 1. EFH Satteldach A (6x5, 2G, gable_terracotta)
    t0, r0 = _rect_grid(6, 5, "living_room")
    t1, r1 = _rect_grid(6, 5, "corridor")
    st, rl = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 0, 1, 2, 1, "corridor")
    _fill_room(r0, 3, 1, 5, 1, "bathroom")
    _fill_room(r0, 0, 2, 3, 4, "living_room")
    _fill_room(r0, 4, 2, 5, 4, "kitchen")
    _fill_room(r1, 0, 0, 1, 2, "living_quarter")
    _fill_room(r1, 2, 2, 3, 2, "corridor")
    _fill_room(r1, 4, 2, 5, 4, "bathroom")
    _fill_room(r1, 0, 3, 3, 4, "bedroom")
    defs.append((
        "building_archetype_efh_satteldach_a.json",
        _make_archetype(
            "building_archetype_efh_satteldach_a", "arch_efh_satteldach_a",
            "EFH Satteldach A", "residential_archetype",
            6, 5, "W", "Straßenseite (Westen)",
            {
                "groundExteriorMaterial": "Mat_Plaster_OldTownCream",
                "upperExteriorMaterial": "Mat_Plaster_WarmSand",
                "interiorWallMaterial": "Mat_Interior_WallWarm",
                "floorMaterial": "Mat_Interior_WoodFloor",
                "roofStyle": "gable_terracotta",
                "roofMaterial": "Mat_RoofTiles_Terracotta",
                "windowFrameMaterial": "Mat_Trim_WhitePVC",
                "facadeAccents": {
                    "chimney": True, "dormers": True, "gutters": True, "downspouts": True,
                    "beltCornice": True, "shutters": True, "entranceCanopy": True,
                },
                "heroLandmark": None,
            },
            {
                "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
                "corridor": {"label": "Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
                "living_room": {"label": "Wohnzimmer", "roomType": "living_room", "lootTier": "supply", "antidoteEligible": False},
                "kitchen": {"label": "Küche", "roomType": "kitchen", "lootTier": "supply", "antidoteEligible": False},
                "bathroom": {"label": "Bad / Gäste-WC", "roomType": "bathroom", "lootTier": "none", "antidoteEligible": False},
                "bedroom": {"label": "Eltern-Schlafzimmer", "roomType": "bedroom", "lootTier": "supply", "antidoteEligible": False},
                "living_quarter": {"label": "Kinder-/Arbeitszimmer", "roomType": "living_quarter", "lootTier": "supply", "antidoteEligible": False},
            },
            [
                {
                    "floorIndex": 0, "code": "F0", "label": "EG (Flur, Wohnen, Küche & Gäste-Bad)",
                    "tiles": t0, "roomGrid": r0,
                    "openings": [
                        {"x": 0, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Haustür"},
                        {"x": 1, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Gartentür"},
                        {"x": 0, "z": 0, "dir": "W", "kind": "WIN"},
                        {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                        {"x": 0, "z": 4, "dir": "W", "kind": "WIN_BROKEN"},
                        {"x": 2, "z": 4, "dir": "N", "kind": "WIN"},
                        {"x": 4, "z": 4, "dir": "N", "kind": "WIN"},
                        {"x": 5, "z": 3, "dir": "E", "kind": "WIN"},
                        {"x": 5, "z": 1, "dir": "E", "kind": "WIN"},
                        {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                        {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                        {"x": 1, "z": 1, "dir": "N", "kind": "D_INT"},
                        {"x": 3, "z": 3, "dir": "E", "kind": "D_INT"},
                    ],
                    "anchors": [
                        {"x": 5, "z": 3, "kind": "LOOT_SUPPLY", "label": "Vorratsschrank", "householdLoot": True},
                    ],
                },
                {
                    "floorIndex": 1, "code": "F1", "label": "OG (Flur, Eltern, Kind/Arbeit & Bad)",
                    "tiles": t1, "roomGrid": r1,
                    "openings": rl + [
                        {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                        {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                        {"x": 1, "z": 4, "dir": "N", "kind": "WIN"},
                        {"x": 3, "z": 4, "dir": "N", "kind": "WIN"},
                        {"x": 5, "z": 3, "dir": "E", "kind": "WIN"},
                        {"x": 5, "z": 1, "dir": "E", "kind": "WIN"},
                        {"x": 1, "z": 1, "dir": "E", "kind": "D_INT"},
                        {"x": 2, "z": 2, "dir": "N", "kind": "D_INT"},
                        {"x": 4, "z": 1, "dir": "N", "kind": "D_INT"},
                    ],
                    "anchors": [
                        {"x": 1, "z": 4, "kind": "LOOT_SUPPLY", "label": "Schlafzimmer-Schrank", "householdLoot": True},
                    ],
                },
            ],
            [st], 0, 1, 0.30,
            [
                {"zoneId": "f0_efh", "floorIndex": 0, "rooms": ["living_room", "kitchen"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.85, "runnerWeight": 0.15},
                {"zoneId": "f1_efh", "floorIndex": 1, "rooms": ["bedroom", "living_quarter", "corridor"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.85, "runnerWeight": 0.15},
            ],
        ),
        "residential",
    ))

    # 2. EFH Bungalow (6x5, 1G, hip_brown)
    t0, r0 = _rect_grid(6, 5, "living_room")
    _fill_room(r0, 0, 0, 2, 1, "bedroom")
    _fill_room(r0, 3, 0, 5, 1, "bathroom")
    _fill_room(r0, 0, 2, 3, 2, "corridor")
    _fill_room(r0, 0, 3, 3, 4, "living_room")
    _fill_room(r0, 4, 2, 5, 4, "kitchen")
    defs.append((
        "building_archetype_efh_bungalow.json",
        _make_archetype(
            "building_archetype_efh_bungalow", "arch_efh_bungalow",
            "EFH Bungalow (1G)", "residential_archetype",
            6, 5, "W", "Straßenseite (Westen)",
            {
                "groundExteriorMaterial": "Mat_Plaster_WarmSand",
                "upperExteriorMaterial": "Mat_Plaster_WarmSand",
                "interiorWallMaterial": "Mat_Interior_WallWarm",
                "floorMaterial": "Mat_Interior_WoodFloor",
                "roofStyle": "hip_brown",
                "roofMaterial": "Mat_RoofTiles_WeatheredBrown",
                "windowFrameMaterial": "Mat_Trim_WarmWood",
                "facadeAccents": {
                    "chimney": True, "gutters": True, "downspouts": True,
                    "shutters": True, "entranceCanopy": True,
                },
                "heroLandmark": None,
            },
            {
                "corridor": {"label": "Diele", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
                "living_room": {"label": "Wohn-/Esszimmer", "roomType": "living_room", "lootTier": "supply", "antidoteEligible": False},
                "kitchen": {"label": "Küche", "roomType": "kitchen", "lootTier": "supply", "antidoteEligible": False},
                "bedroom": {"label": "Schlafzimmer", "roomType": "bedroom", "lootTier": "supply", "antidoteEligible": False},
                "bathroom": {"label": "Bad", "roomType": "bathroom", "lootTier": "med_standard", "antidoteEligible": False},
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Diele, Wohnen, Küche, Schlafzimmer & Bad)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 2, "dir": "W", "kind": "D_EXT", "label": "Haustür"},
                    {"x": 2, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Terrassentür"},
                    {"x": 0, "z": 0, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 4, "dir": "N", "kind": "WIN_BROKEN"},
                    {"x": 4, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 3, "dir": "E", "kind": "WIN"},
                    {"x": 5, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 5, "z": 0, "dir": "E", "kind": "WIN_BOARDED"},
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 4, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 1, "z": 2, "dir": "S", "kind": "D_INT"},
                    {"x": 3, "z": 2, "dir": "S", "kind": "D_INT"},
                    {"x": 2, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 3, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 3, "z": 3, "dir": "E", "kind": "OPEN"},
                ],
                "anchors": [
                    {"x": 5, "z": 4, "kind": "LOOT_SUPPLY", "label": "Kühl- & Vorratsschrank", "householdLoot": True},
                    {"x": 5, "z": 1, "kind": "LOOT_MED", "label": "Hausapotheke", "householdLoot": True},
                ],
            }],
            [], 0, 1, 0.25,
            [
                {"zoneId": "f0_bungalow", "floorIndex": 0, "rooms": ["living_room", "kitchen", "bedroom"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.90, "runnerWeight": 0.10},
            ],
        ),
        "residential",
    ))

    # 3. Reihenhaus 2G (6x4, 2G, gable_slate)
    t0, r0 = _rect_grid(6, 4, "living_room")
    t1, r1 = _rect_grid(6, 4, "corridor")
    st, rl = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 3, 1, 5, 3, "kitchen")
    _fill_room(r1, 0, 0, 1, 1, "bedroom")
    _fill_room(r1, 0, 2, 2, 3, "living_quarter")
    _fill_room(r1, 3, 2, 5, 3, "bathroom")
    defs.append((
        "building_archetype_reihenhaus_2g.json",
        _make_archetype(
            "building_archetype_reihenhaus_2g", "arch_reihenhaus_2g",
            "Klinker-Reihenhaus (2G)", "residential_archetype",
            6, 4, "W", "Straßenseite (Westen)",
            {
                "groundExteriorMaterial": "Mat_ClinkerBrick",
                "upperExteriorMaterial": "Mat_ClinkerBrick",
                "interiorWallMaterial": "Mat_Interior_WallWarm",
                "floorMaterial": "Mat_Interior_WoodFloor",
                "roofStyle": "gable_slate",
                "roofMaterial": "Mat_RoofSlate",
                "windowFrameMaterial": "Mat_Trim_WhitePVC",
                "facadeAccents": {
                    "chimney": True, "dormers": True, "gutters": True, "downspouts": True,
                    "beltCornice": True, "shutters": True, "entranceCanopy": True,
                },
                "heroLandmark": None,
            },
            {
                "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
                "corridor": {"label": "Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
                "living_room": {"label": "Wohnzimmer", "roomType": "living_room", "lootTier": "supply", "antidoteEligible": False},
                "kitchen": {"label": "Küche", "roomType": "kitchen", "lootTier": "supply", "antidoteEligible": False},
                "bedroom": {"label": "Schlafzimmer", "roomType": "bedroom", "lootTier": "supply", "antidoteEligible": False},
                "living_quarter": {"label": "Arbeitszimmer", "roomType": "living_quarter", "lootTier": "supply", "antidoteEligible": False},
                "bathroom": {"label": "Bad", "roomType": "bathroom", "lootTier": "none", "antidoteEligible": False},
            },
            [
                {
                    "floorIndex": 0, "code": "F0", "label": "EG (Wohnen & Küche)",
                    "tiles": t0, "roomGrid": r0,
                    "openings": [
                        {"x": 0, "z": 2, "dir": "W", "kind": "D_EXT", "label": "Haustür"},
                        {"x": 5, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Gartentür"},
                        {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                        {"x": 1, "z": 3, "dir": "N", "kind": "WIN"},
                        {"x": 4, "z": 3, "dir": "N", "kind": "WIN"},
                        {"x": 5, "z": 1, "dir": "E", "kind": "WIN_BOARDED"},
                        {"x": 5, "z": 3, "dir": "E", "kind": "WIN_BROKEN"},
                        {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                        {"x": 2, "z": 2, "dir": "E", "kind": "D_INT"},
                    ],
                    "anchors": [
                        {"x": 4, "z": 1, "kind": "LOOT_SUPPLY", "label": "Speisekammer", "householdLoot": True},
                    ],
                },
                {
                    "floorIndex": 1, "code": "F1", "label": "OG (Flur, Schlaf-, Arbeitszimmer & Bad)",
                    "tiles": t1, "roomGrid": r1,
                    "openings": rl + [
                        {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                        {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                        {"x": 1, "z": 3, "dir": "N", "kind": "WIN"},
                        {"x": 4, "z": 3, "dir": "N", "kind": "WIN"},
                        {"x": 5, "z": 3, "dir": "E", "kind": "WIN"},
                        {"x": 5, "z": 1, "dir": "E", "kind": "WIN"},
                        {"x": 1, "z": 1, "dir": "E", "kind": "D_INT"},
                        {"x": 2, "z": 1, "dir": "N", "kind": "D_INT"},
                        {"x": 4, "z": 1, "dir": "N", "kind": "D_INT"},
                    ],
                    "anchors": [],
                },
            ],
            [st], 0, 1, 0.25,
            [
                {"zoneId": "f0_rh", "floorIndex": 0, "rooms": ["living_room", "kitchen"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.85, "runnerWeight": 0.15},
                {"zoneId": "f1_rh", "floorIndex": 1, "rooms": ["bedroom", "living_quarter", "corridor"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.85, "runnerWeight": 0.15},
            ],
        ),
        "residential",
    ))

    # 4. Doppelhaus (8x5, 2G, hip_terracotta — 2 Hälften mit Plünderer-Durchbruch in EG & OG!)
    t0, r0 = _rect_grid(8, 5, "living_room")
    t1, r1 = _rect_grid(8, 5, "corridor")
    st, rl = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 6, 0, 7, 0, "living_room_b")
    _fill_room(r0, 4, 1, 7, 2, "living_room_b")
    _fill_room(r0, 0, 3, 3, 4, "kitchen")
    _fill_room(r0, 4, 3, 7, 4, "kitchen_b")
    _fill_room(r1, 0, 0, 1, 1, "living_quarter")
    _fill_room(r1, 6, 0, 7, 1, "bathroom")
    _fill_room(r1, 0, 2, 3, 4, "bedroom")
    _fill_room(r1, 4, 2, 7, 4, "bedroom_b")
    defs.append((
        "building_archetype_doppelhaus.json",
        _make_archetype(
            "building_archetype_doppelhaus", "arch_doppelhaus",
            "Doppelhaus (2G · Durchbruch)", "residential_archetype",
            8, 5, "W", "Straßenseite (West/Ost)",
            {
                "groundExteriorMaterial": "Mat_Plaster_OldTownCream",
                "upperExteriorMaterial": "Mat_Plaster_MutedSage",
                "interiorWallMaterial": "Mat_Interior_WallWarm",
                "floorMaterial": "Mat_Interior_WoodFloor",
                "roofStyle": "hip_terracotta",
                "roofMaterial": "Mat_RoofTiles_Terracotta",
                "windowFrameMaterial": "Mat_Trim_WhitePVC",
                "facadeAccents": {
                    "chimney": True, "dormers": True, "gutters": True, "downspouts": True,
                    "beltCornice": True, "shutters": True, "entranceCanopy": True,
                },
                "heroLandmark": None,
            },
            {
                "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
                "corridor": {"label": "Flur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
                "living_room": {"label": "Wohnstube West", "roomType": "living_room", "lootTier": "supply", "antidoteEligible": False},
                "kitchen": {"label": "Küche West", "roomType": "kitchen", "lootTier": "supply", "antidoteEligible": False},
                "living_room_b": {"label": "Wohnstube Ost", "roomType": "living_room", "lootTier": "supply", "antidoteEligible": False},
                "kitchen_b": {"label": "Küche Ost", "roomType": "kitchen", "lootTier": "supply", "antidoteEligible": False},
                "bedroom": {"label": "Schlafzimmer West", "roomType": "bedroom", "lootTier": "supply", "antidoteEligible": False},
                "bedroom_b": {"label": "Schlafzimmer Ost", "roomType": "bedroom", "lootTier": "supply", "antidoteEligible": False},
                "living_quarter": {"label": "Arbeitszimmer", "roomType": "living_quarter", "lootTier": "supply", "antidoteEligible": False},
                "bathroom": {"label": "Bad", "roomType": "bathroom", "lootTier": "none", "antidoteEligible": False},
            },
            [
                {
                    "floorIndex": 0, "code": "F0", "label": "EG (2 Hälften · Plünderer-Durchbruch)",
                    "tiles": t0, "roomGrid": r0,
                    "openings": [
                        {"x": 0, "z": 2, "dir": "W", "kind": "D_EXT", "label": "Haustür West"},
                        {"x": 7, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Haustür Ost"},
                        {"x": 1, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Gartentür Nord"},
                        {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                        {"x": 0, "z": 4, "dir": "W", "kind": "WIN_BROKEN"},
                        {"x": 2, "z": 4, "dir": "N", "kind": "WIN"},
                        {"x": 5, "z": 4, "dir": "N", "kind": "WIN"},
                        {"x": 6, "z": 4, "dir": "N", "kind": "WIN_BOARDED"},
                        {"x": 7, "z": 3, "dir": "E", "kind": "WIN"},
                        {"x": 7, "z": 0, "dir": "S", "kind": "WIN"},
                        {"x": 6, "z": 0, "dir": "S", "kind": "WIN"},
                        {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                        {"x": 2, "z": 2, "dir": "N", "kind": "D_INT"},
                        {"x": 5, "z": 2, "dir": "N", "kind": "D_INT"},
                        {"x": 3, "z": 3, "dir": "E", "kind": "OPEN", "label": "Plünderer-Durchbruch"},
                    ],
                    "anchors": [
                        {"x": 6, "z": 4, "kind": "LOOT_SUPPLY", "label": "Vorratsregal Ost", "householdLoot": True},
                    ],
                },
                {
                    "floorIndex": 1, "code": "F1", "label": "OG (Flur, 2 Schlafz., Arbeit, Bad & Durchbruch)",
                    "tiles": t1, "roomGrid": r1,
                    "openings": rl + [
                        {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                        {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                        {"x": 1, "z": 4, "dir": "N", "kind": "WIN"},
                        {"x": 6, "z": 4, "dir": "N", "kind": "WIN"},
                        {"x": 7, "z": 3, "dir": "E", "kind": "WIN_BROKEN"},
                        {"x": 7, "z": 1, "dir": "E", "kind": "WIN"},
                        {"x": 6, "z": 0, "dir": "S", "kind": "WIN"},
                        {"x": 1, "z": 1, "dir": "E", "kind": "D_INT"},
                        {"x": 5, "z": 1, "dir": "E", "kind": "D_INT"},
                        {"x": 2, "z": 1, "dir": "N", "kind": "D_INT"},
                        {"x": 5, "z": 1, "dir": "N", "kind": "D_INT"},
                        {"x": 3, "z": 3, "dir": "E", "kind": "OPEN", "label": "Plünderer-Durchbruch"},
                    ],
                    "anchors": [
                        {"x": 0, "z": 4, "kind": "LOOT_SUPPLY", "label": "Kleiderschrank West", "householdLoot": True},
                    ],
                },
            ],
            [st], 0, 2, 0.35,
            [
                {"zoneId": "f0_dh", "floorIndex": 0, "rooms": ["living_room", "kitchen", "living_room_b", "kitchen_b"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.80, "runnerWeight": 0.20},
                {"zoneId": "f1_dh", "floorIndex": 1, "rooms": ["bedroom", "bedroom_b", "living_quarter", "corridor"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.80, "runnerWeight": 0.20},
            ],
        ),
        "residential",
    ))

    # 5. MFH Eckhaus 2G (7x6, 2G, hip_slate — Eck-Laden + Wohnungen)
    t0, r0 = _rect_grid(7, 6, "living_room")
    t1, r1 = _rect_grid(7, 6, "corridor")
    st, rl = _apply_standard_stair(t0, r0, t1, r1, "corridor")
    _fill_room(r0, 0, 1, 2, 1, "corridor")
    _fill_room(r0, 0, 2, 2, 5, "corner_shop")
    _fill_room(r0, 3, 4, 6, 5, "kitchen")
    _fill_room(r1, 0, 0, 1, 2, "bedroom")
    _fill_room(r1, 6, 0, 6, 2, "bathroom")
    _fill_room(r1, 0, 3, 3, 5, "living_quarter")
    _fill_room(r1, 4, 3, 6, 5, "kitchen_og")
    defs.append((
        "building_archetype_mfh_eckhaus_2g.json",
        _make_archetype(
            "building_archetype_mfh_eckhaus_2g", "arch_mfh_eckhaus_2g",
            "MFH Eckhaus & Laden (2G)", "residential_archetype",
            7, 6, "W", "Hauptachse (West/Süd)",
            {
                "groundExteriorMaterial": "Mat_Clinker_DarkBrown",
                "upperExteriorMaterial": "Mat_Plaster_OldTownCream",
                "interiorWallMaterial": "Mat_Interior_WallPlaster",
                "floorMaterial": "Mat_Interior_FloorTile",
                "roofStyle": "hip_slate",
                "roofMaterial": "Mat_RoofSlate",
                "windowFrameMaterial": "Mat_Trim_WhitePVC",
                "facadeAccents": {
                    "chimney": True, "dormers": True, "gutters": True, "downspouts": True,
                    "beltCornice": True, "entranceCanopy": True,
                },
                "heroLandmark": None,
            },
            {
                "stairwell": {"label": "Treppenhaus", "roomType": "stairwell", "lootTier": "none", "antidoteEligible": False},
                "corridor": {"label": "Hausflur", "roomType": "corridor", "lootTier": "none", "antidoteEligible": False},
                "corner_shop": {"label": "Eck-Laden / Bäckerei", "roomType": "market_aisles", "lootTier": "supply", "antidoteEligible": False},
                "living_room": {"label": "EG-Wohnzimmer", "roomType": "living_room", "lootTier": "supply", "antidoteEligible": False},
                "kitchen": {"label": "EG-Küche", "roomType": "kitchen", "lootTier": "supply", "antidoteEligible": False},
                "bedroom": {"label": "Schlafzimmer", "roomType": "bedroom", "lootTier": "supply", "antidoteEligible": False},
                "living_quarter": {"label": "Wohn-/Arbeitszimmer", "roomType": "living_quarter", "lootTier": "supply", "antidoteEligible": False},
                "kitchen_og": {"label": "Wohnküche OG", "roomType": "kitchen", "lootTier": "tech", "antidoteEligible": False},
                "bathroom": {"label": "Bad OG", "roomType": "bathroom", "lootTier": "none", "antidoteEligible": False},
            },
            [
                {
                    "floorIndex": 0, "code": "F0", "label": "EG (Eck-Laden & EG-Wohnung)",
                    "tiles": t0, "roomGrid": r0,
                    "openings": [
                        {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Ladeneingang West"},
                        {"x": 0, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Hauseingang Süd"},
                        {"x": 6, "z": 4, "dir": "E", "kind": "D_EXT", "label": "Hofeingang Ost"},
                        {"x": 0, "z": 2, "dir": "W", "kind": "WIN_SHOP"},
                        {"x": 0, "z": 4, "dir": "W", "kind": "WIN_SHOP"},
                        {"x": 0, "z": 5, "dir": "W", "kind": "WIN_SHOP"},
                        {"x": 1, "z": 5, "dir": "N", "kind": "WIN_SHOP"},
                        {"x": 2, "z": 5, "dir": "N", "kind": "WIN_SHOP"},
                        {"x": 4, "z": 5, "dir": "N", "kind": "WIN"},
                        {"x": 6, "z": 5, "dir": "N", "kind": "WIN_BROKEN"},
                        {"x": 6, "z": 2, "dir": "E", "kind": "WIN"},
                        {"x": 6, "z": 0, "dir": "S", "kind": "WIN"},
                        {"x": 1, "z": 1, "dir": "S", "kind": "D_INT"},
                        {"x": 1, "z": 1, "dir": "N", "kind": "D_INT"},
                        {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                        {"x": 2, "z": 4, "dir": "E", "kind": "D_INT"},
                        {"x": 4, "z": 3, "dir": "N", "kind": "D_INT"},
                    ],
                    "anchors": [
                        {"x": 1, "z": 5, "kind": "LOOT_SUPPLY", "label": "Laden-Regal", "householdLoot": True},
                    ],
                },
                {
                    "floorIndex": 1, "code": "F1", "label": "OG (2 Wohnungen, Wohnküche & Bad)",
                    "tiles": t1, "roomGrid": r1,
                    "openings": rl + [
                        {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                        {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                        {"x": 1, "z": 5, "dir": "N", "kind": "WIN"},
                        {"x": 3, "z": 5, "dir": "N", "kind": "WIN"},
                        {"x": 5, "z": 5, "dir": "N", "kind": "WIN"},
                        {"x": 6, "z": 4, "dir": "E", "kind": "WIN"},
                        {"x": 6, "z": 1, "dir": "E", "kind": "WIN"},
                        {"x": 6, "z": 0, "dir": "S", "kind": "WIN"},
                        {"x": 1, "z": 1, "dir": "E", "kind": "D_INT"},
                        {"x": 5, "z": 1, "dir": "E", "kind": "D_INT"},
                        {"x": 2, "z": 2, "dir": "N", "kind": "D_INT"},
                        {"x": 4, "z": 2, "dir": "N", "kind": "D_INT"},
                        {"x": 3, "z": 4, "dir": "E", "kind": "D_INT"},
                    ],
                    "anchors": [
                        {"x": 5, "z": 4, "kind": "LOOT_TECH", "label": "Wohnung-Elektronik", "householdLoot": True},
                    ],
                },
            ],
            [st], 0, 2, 0.35,
            [
                {"zoneId": "f0_mfh", "floorIndex": 0, "rooms": ["corner_shop", "living_room", "kitchen"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.75, "runnerWeight": 0.25},
                {"zoneId": "f1_mfh", "floorIndex": 1, "rooms": ["bedroom", "living_quarter", "kitchen_og", "corridor"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.75, "runnerWeight": 0.25},
            ],
        ),
        "residential",
    ))

    # 6. Doppelgarage (5x4, 1G, flat_parapet)
    t0, r0 = _rect_grid(5, 4, "garage_bay")
    _fill_room(r0, 3, 0, 4, 3, "workshop_parts")
    defs.append((
        "building_archetype_garage_doppel.json",
        _make_archetype(
            "building_archetype_garage_doppel", "arch_garage_doppel",
            "Doppelgarage & Werkbank", "garage_archetype",
            5, 4, "W", "Einfahrt (Westen)",
            {
                "groundExteriorMaterial": "Mat_Concrete",
                "upperExteriorMaterial": "Mat_Concrete",
                "interiorWallMaterial": "Mat_Interior_WallPlaster",
                "floorMaterial": "Mat_Interior_FloorConcrete",
                "roofStyle": "flat_parapet",
                "roofMaterial": "Mat_Roof_BitumenFlat",
                "windowFrameMaterial": "Mat_MetalDark",
                "facadeAccents": {"downspouts": True},
                "heroLandmark": None,
            },
            {
                "garage_bay": {"label": "Doppelgaragen-Bucht", "roomType": "garage_bay", "lootTier": "supply", "antidoteEligible": False},
                "workshop_parts": {"label": "Werkbank & Lager", "roomType": "workshop_parts", "lootTier": "tech", "antidoteEligible": False},
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Doppelgarage & Werkbank)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Garagentor West"},
                    {"x": 2, "z": 3, "dir": "N", "kind": "D_EXT", "label": "Hof-Nebentür Nord"},
                    {"x": 4, "z": 2, "dir": "E", "kind": "WIN_BOARDED"},
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 4, "z": 0, "kind": "LOOT_TECH", "label": "Werkbank & Werkzeug", "householdLoot": True},
                ],
            }],
            [], 0, 1, 0.20,
            [
                {"zoneId": "f0_garage_arch", "floorIndex": 0, "rooms": ["garage_bay", "workshop_parts"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.85, "runnerWeight": 0.15},
            ],
        ),
        "utility",
    ))

    # 7. Gartenhaus / Schuppen (4x3, 1G, industrial_shed)
    t0, r0 = _rect_grid(4, 3, "garden_shed")
    _fill_room(r0, 2, 0, 3, 2, "storage_alcove")
    defs.append((
        "building_archetype_gartenhaus_schuppen.json",
        _make_archetype(
            "building_archetype_gartenhaus_schuppen", "arch_gartenhaus_schuppen",
            "Gartenhaus & Schuppen", "shed_archetype",
            4, 3, "W", "Gartenweg (Westen)",
            {
                "groundExteriorMaterial": "Mat_WoodWeathered",
                "upperExteriorMaterial": "Mat_WoodWeathered",
                "interiorWallMaterial": "Mat_Interior_WallPlaster",
                "floorMaterial": "Mat_Interior_FloorConcrete",
                "roofStyle": "industrial_shed",
                "roofMaterial": "Mat_Roof_BitumenFlat",
                "windowFrameMaterial": "Mat_Trim_WarmWood",
                "facadeAccents": {"gutters": True, "downspouts": True},
                "heroLandmark": None,
            },
            {
                "garden_shed": {"label": "Geräteraum", "roomType": "garden_shed", "lootTier": "supply", "antidoteEligible": False},
                "storage_alcove": {"label": "Vorrats-Alkoven", "roomType": "workshop_parts", "lootTier": "supply", "antidoteEligible": False},
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Geräteraum & Vorrats-Alkoven)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Gartentür West"},
                    {"x": 1, "z": 2, "dir": "N", "kind": "D_EXT", "label": "Seitentür Nord"},
                    {"x": 3, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 2, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 1, "z": 1, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 3, "z": 2, "kind": "LOOT_SUPPLY", "label": "Gartenvorräte", "householdLoot": True},
                ],
            }],
            [], 0, 1, 0.15,
            [
                {"zoneId": "f0_shed_arch", "floorIndex": 0, "rooms": ["garden_shed", "storage_alcove"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.90, "runnerWeight": 0.10},
            ],
        ),
        "utility",
    ))

    return defs


def build_sector_01_archetypes() -> int:
    sdir = REPO_ROOT / "Assets/_Project/Data/Maps/sector_01_lindenstrasse"
    arch_dir = sdir / "buildings" / "archetypes"
    arch_dir.mkdir(parents=True, exist_ok=True)
    cad_dir = sdir / "previews" / "floorplans" / "archetypes"
    cad_dir.mkdir(parents=True, exist_ok=True)

    res_paths = []
    util_paths = []
    total_ok = 0
    total_fail = 0

    for fname, bdata, grp in _define_sector_01_archetypes():
        out_path = arch_dir / fname
        out_path.write_text(json.dumps(bdata, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

        rc = vf.validate_building(out_path)
        if rc == 0:
            total_ok += 1
        else:
            total_fail += 1

        rp.render_building(out_path, cad_dir / f"{bdata['buildingId']}_cad.png")
        if grp == "residential":
            res_paths.append(out_path)
        else:
            util_paths.append(out_path)

    rp.render_floorplan_sheet(
        res_paths,
        "PIPELINE v4 · SEKTOR 01 LINDENSTRASSE — WOHN-ARCHETYPEN (5 Gebäude)",
        sdir / "previews" / "sector_01_v4_cad_archetypes_residential.png",
    )
    rp.render_floorplan_sheet(
        util_paths,
        "PIPELINE v4 · SEKTOR 01 LINDENSTRASSE — NUTZ-ARCHETYPEN (2 Gebäude)",
        sdir / "previews" / "sector_01_v4_cad_archetypes_utility.png",
    )

    print(f"\n=== ARCHETYPES SUMMARY: {total_ok} PASS / {total_fail} FAIL ===")
    return 0 if total_fail == 0 else 1


def build_all(sector_ids=None, include_archetypes: bool = True) -> int:
    builders = {
        "sector_01_lindenstrasse": _build_sector_01_buildings,
        "sector_02_altstadt": _build_sector_02_buildings,
    }
    if sector_ids is None:
        sector_ids = list(builders.keys())

    total_ok = 0
    total_fail = 0

    for sector_id in sector_ids:
        fn = builders[sector_id]
        sdir = REPO_ROOT / "Assets/_Project/Data/Maps" / sector_id
        world = json.loads((sdir / "world_master.json").read_text(encoding="utf-8"))
        meta = json.loads((sdir / "terrain_metadata.json").read_text(encoding="utf-8"))
        bmap = fn(world, meta)

        main_paths = []
        sec_paths = []
        for poi in world["pois"]:
            pid = poi["id"]
            bdata = bmap[pid]
            out_path = sdir / poi["buildingRef"]
            out_path.parent.mkdir(parents=True, exist_ok=True)
            out_path.write_text(json.dumps(bdata, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

            rc = vf.validate_building(out_path)
            if rc == 0:
                total_ok += 1
            else:
                total_fail += 1

            cad_out = sdir / "previews" / "floorplans" / f"{bdata['buildingId']}_cad.png"
            rp.render_building(out_path, cad_out)

            if poi["tier"] == "main":
                main_paths.append(out_path)
            else:
                sec_paths.append(out_path)

        if sector_id == "sector_01_lindenstrasse":
            rp.render_floorplan_sheet(
                main_paths,
                f"PIPELINE v4 · {world['displayName'].upper()} — HAUPT-POIs (4 Gebäude)",
                sdir / "previews" / "sector_01_v4_cad_main_pois.png",
            )
            rp.render_floorplan_sheet(
                sec_paths,
                f"PIPELINE v4 · {world['displayName'].upper()} — NEBEN-POIs (6 Gebäude)",
                sdir / "previews" / "sector_01_v4_cad_secondary_pois.png",
            )
        else:
            # Keep sector_02 legacy Gate-2 sheet naming untouched
            rp.render_floorplan_sheet(
                main_paths,
                f"GATE 2 · {world['displayName'].upper()} — HAUPT-POIs (4 Gebäude)",
                sdir / "previews" / f"{sector_id}_gate2_main_pois.png",
            )
            rp.render_floorplan_sheet(
                sec_paths,
                f"GATE 2 · {world['displayName'].upper()} — NEBEN-POIs (6 Gebäude)",
                sdir / "previews" / f"{sector_id}_gate2_secondary_pois.png",
            )

    arch_rc = 0
    if include_archetypes:
        arch_rc = build_sector_01_archetypes()

    print(f"\n=== ALL FLOORPLANS SUMMARY: {total_ok} PASS / {total_fail} FAIL (archetypes rc={arch_rc}) ===")
    return 0 if (total_fail == 0 and arch_rc == 0) else 1


if __name__ == "__main__":
    args = set(sys.argv[1:])
    if "--archetypes-only" in args:
        sys.exit(build_sector_01_archetypes())
    elif "--sector01-only" in args:
        sys.exit(build_all(sector_ids=["sector_01_lindenstrasse"], include_archetypes=True))
    else:
        sys.exit(build_all())
