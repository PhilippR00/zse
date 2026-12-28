"""
ZSE WorldGen — Sektor 02: Altstadt-Markt & Schule (Pipeline v4 Floorplans)
Exports:
  - build_pois(world: dict, meta: dict) -> dict[str, dict]  (10 bespoken Altstadt POIs)
  - define_archetypes() -> list[tuple[str, dict]]           (5 Altstadt archetypes)

All floorplans follow strict Pipeline v4 rules:
  - Exact 2m grid matching world_master.json footprints & floorsPlanned (floorHeightMeters=3.5)
  - True architectural outlines via carve_outside (consistent across F0/F1 on 2G)
  - Anti-camping: main POIs 3-4 D_EXT on >=2 sides, secondary POIs & archetypes >=2 D_EXT on >=2 sides
  - 4-direction NavMesh-safe 30.3° stairs via apply_stair with RAILING beside STAIR_VOID
  - Strict DoorClearanceZone & StairClearance (BUG-028): no loot anchor on door or stair cells
"""

from __future__ import annotations

from floorplans_v4_common import (
    apply_stair,
    carve_outside,
    fill_room,
    make_archetype,
    make_poi_building,
    rect_grid,
    room_def,
)


def _floor(idx: int, code: str, label: str, tiles, rgrid, openings: list, anchors: list) -> dict:
    return {
        "floorIndex": idx,
        "code": code,
        "label": label,
        "tiles": tiles,
        "roomGrid": rgrid,
        "openings": openings,
        "anchors": anchors,
    }


def _zone(zone_id: str, floor_idx: int, rooms: list[str], min_c: int, max_c: int, ww: float, rw: float) -> dict:
    return {
        "zoneId": zone_id,
        "floorIndex": floor_idx,
        "rooms": rooms,
        "minCount": int(min_c),
        "maxCount": int(max_c),
        "walkerWeight": float(ww),
        "runnerWeight": float(rw),
    }


def _op(x: int, z: int, dr: str, kind: str, label: str | None = None) -> dict:
    d = {"x": x, "z": z, "dir": dr, "kind": kind}
    if label:
        d["label"] = label
    return d


def _anc(x: int, z: int, kind: str, label: str, household: bool = False) -> dict:
    d = {"x": x, "z": z, "kind": kind, "label": label}
    if household:
        d["householdLoot"] = True
    return d


def build_pois(world: dict, meta: dict) -> dict[str, dict]:
    """Builds all 10 walkable POIs for sector_02_altstadt (Pipeline v4)."""
    pois = {p["id"]: p for p in world["pois"]}
    pads = {k: float(v["padElevationMeters"]) for k, v in meta["pois"].items()}
    sid = world["sectorId"]
    out: dict[str, dict] = {}

    # ------------------------------------------------------------------
    # 1. poi_altstadt_rathaus (20x14m = 10x7, 2G, Main)
    #    Arkadengang Süd (carve_outside 2..7,0), Bürgeramt-Foyer, Archiv,
    #    Ratssaal OG, Funk-Dachkammer OG.
    # ------------------------------------------------------------------
    p = pois["poi_altstadt_rathaus"]
    t0, r0 = rect_grid(10, 7, "civic_foyer")
    t1, r1 = rect_grid(10, 7, "corridor")

    # F0 rooms
    fill_room(r0, 0, 0, 1, 2, "guard_room")
    fill_room(r0, 0, 3, 1, 6, "office_archive")
    fill_room(r0, 2, 1, 7, 1, "arcade_porch")
    fill_room(r0, 2, 2, 7, 5, "civic_foyer")
    fill_room(r0, 8, 0, 9, 6, "secretariat")
    fill_room(r0, 7, 6, 7, 6, "secretariat")

    # F1 rooms
    fill_room(r1, 0, 0, 1, 3, "studio_office")
    fill_room(r1, 0, 4, 1, 6, "radio_room")
    fill_room(r1, 2, 1, 7, 4, "council_hall")
    fill_room(r1, 2, 5, 7, 5, "corridor")
    fill_room(r1, 2, 6, 2, 6, "corridor")
    fill_room(r1, 6, 6, 7, 6, "corridor")
    fill_room(r1, 8, 0, 9, 6, "office_archive")

    # Consistent Arkadengang recess on both floors
    carve_outside(t0, r0, 2, 0, 7, 0)
    carve_outside(t1, r1, 2, 0, 7, 0)

    stair, railings = apply_stair(t0, r0, t1, r1, (2, 6), "E", "corridor")

    f0_ops = [
        _op(5, 1, "S", "D_EXT", "Arkaden-Portal"),
        _op(0, 1, "W", "D_EXT", "Pforte West"),
        _op(9, 2, "E", "D_EXT", "Ost-Eingang"),
        _op(7, 6, "N", "D_EXT", "Nord-Ausgang"),
        # Arcade glazing & windows
        _op(2, 1, "S", "WIN_SHOP"),
        _op(3, 1, "S", "WIN_SHOP"),
        _op(4, 1, "S", "WIN_SHOP"),
        _op(6, 1, "S", "WIN_SHOP"),
        _op(7, 1, "S", "WIN_SHOP"),
        _op(1, 0, "S", "WIN"),
        _op(0, 0, "S", "WIN"),
        _op(8, 0, "S", "WIN"),
        _op(9, 0, "S", "WIN"),
        _op(0, 3, "W", "WIN"),
        _op(0, 5, "W", "WIN"),
        _op(1, 6, "N", "WIN"),
        _op(8, 6, "N", "WIN"),
        _op(9, 5, "E", "WIN"),
        _op(9, 1, "E", "WIN"),
        # Interior connections
        _op(3, 1, "N", "OPEN"),
        _op(4, 1, "N", "OPEN"),
        _op(5, 1, "N", "OPEN"),
        _op(6, 1, "N", "OPEN"),
        _op(2, 5, "N", "OPEN"),
        _op(1, 1, "E", "D_INT"),
        _op(1, 2, "N", "D_INT"),
        _op(1, 4, "E", "D_INT"),
        _op(7, 2, "E", "D_INT"),
        _op(7, 4, "E", "D_INT"),
        _op(7, 5, "N", "D_INT"),
    ]
    f1_ops = [
        _op(3, 1, "S", "WIN"),
        _op(4, 1, "S", "WIN"),
        _op(5, 1, "S", "WIN"),
        _op(6, 1, "S", "WIN"),
        _op(0, 0, "S", "WIN"),
        _op(0, 2, "W", "WIN"),
        _op(0, 5, "W", "WIN"),
        _op(1, 6, "N", "WIN"),
        _op(9, 1, "E", "WIN"),
        _op(9, 4, "E", "WIN"),
        _op(8, 6, "N", "WIN"),
        # Interior connections
        _op(2, 5, "W", "D_INT"),
        _op(2, 2, "W", "D_INT"),
        _op(1, 3, "N", "D_INT"),
        _op(3, 4, "N", "D_INT"),
        _op(6, 4, "N", "D_INT"),
        _op(7, 5, "E", "D_INT"),
        _op(7, 2, "E", "D_INT"),
    ] + railings

    out[p["id"]] = make_poi_building(
        sid,
        p,
        pads[p["id"]],
        "S",
        "Altstadt-Marktplatz",
        {
            "groundExteriorMaterial": "Mat_Plaster_OldTownCream",
            "upperExteriorMaterial": "Mat_Plaster_OldTownCream",
            "interiorWallMaterial": "Mat_Interior_WallWarm",
            "floorMaterial": "Mat_Interior_FloorTile",
            "roofStyle": "gable_terracotta",
            "roofMaterial": "Mat_RoofTiles_Terracotta",
            "windowFrameMaterial": "Mat_Trim_WarmWood",
            "facadeAccents": {"beltCornice": True, "dormers": True, "gutters": True, "downspouts": True, "shutters": True},
            "heroLandmark": p["heroLandmark"],
        },
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur OG", "corridor"),
            "arcade_porch": room_def("Arkadengang", "arcade_porch", "supply"),
            "civic_foyer": room_def("Bürgeramt", "civic_foyer", "supply"),
            "guard_room": room_def("Pforte", "guard_room", "supply"),
            "office_archive": room_def("Archiv", "office_archive", "tech"),
            "secretariat": room_def("Meldeamt", "secretariat", "tech"),
            "council_hall": room_def("Ratssaal", "council_hall", "tech"),
            "studio_office": room_def("Amtszimmer", "studio_office", "tech"),
            "radio_room": room_def("Funkkammer", "radio_room", "tech"),
        },
        [
            _floor(0, "F0", "EG (Arkaden & Bürgeramt)", t0, r0, f0_ops, [
                _anc(9, 0, "LOOT_TECH", "Amts-PC"),
                _anc(0, 6, "LOOT_SUPPLY", "Archiv-Kiste"),
            ]),
            _floor(1, "F1", "OG (Ratssaal & Funkkammer)", t1, r1, f1_ops, [
                _anc(0, 6, "LOOT_TECH", "Funkgerät"),
                _anc(4, 2, "LOOT_SUPPLY", "Rats-Kassette"),
            ]),
        ],
        [stair],
        [
            _zone("f0_civic", 0, ["civic_foyer", "arcade_porch", "secretariat", "office_archive", "guard_room"], 1, 3, 0.55, 0.45),
            _zone("f1_council", 1, ["council_hall", "corridor", "radio_room", "studio_office", "office_archive"], 2, 3, 0.55, 0.45),
        ],
    )

    # ------------------------------------------------------------------
    # 2. poi_grundschule (24x14m = 12x7, 2G, Main)
    #    Eingangs-Rücksprung Süd (4..7,0), breiter 4m-Mittelflur,
    #    5 Klassenzimmer, Lehrerzimmer, Sekretariat, Werkraum, 4 Ausgänge.
    # ------------------------------------------------------------------
    p = pois["poi_grundschule"]
    t0, r0 = rect_grid(12, 7, "school_hall")
    t1, r1 = rect_grid(12, 7, "school_hall")

    # F0 rooms
    fill_room(r0, 0, 0, 3, 1, "woodshop")
    fill_room(r0, 8, 0, 11, 1, "secretariat")
    fill_room(r0, 0, 2, 10, 3, "school_hall")
    fill_room(r0, 4, 1, 7, 1, "school_hall")
    fill_room(r0, 0, 4, 3, 6, "classroom_1")
    fill_room(r0, 4, 4, 7, 6, "classroom_2")
    fill_room(r0, 8, 4, 10, 6, "teachers_lounge")
    fill_room(r0, 11, 6, 11, 6, "teachers_lounge")

    # F1 rooms
    fill_room(r1, 0, 0, 3, 1, "classroom_5")
    fill_room(r1, 8, 0, 11, 1, "studio_office")
    fill_room(r1, 0, 2, 10, 3, "school_hall")
    fill_room(r1, 4, 1, 7, 1, "school_hall")
    fill_room(r1, 10, 4, 10, 5, "school_hall")
    fill_room(r1, 11, 5, 11, 6, "school_hall")
    fill_room(r1, 0, 4, 3, 6, "classroom_3")
    fill_room(r1, 4, 4, 7, 6, "classroom_4")
    fill_room(r1, 8, 4, 9, 6, "office_archive")
    fill_room(r1, 10, 6, 10, 6, "office_archive")

    # Consistent entrance recess on both floors
    carve_outside(t0, r0, 4, 0, 7, 0)
    carve_outside(t1, r1, 4, 0, 7, 0)

    stair, railings = apply_stair(t0, r0, t1, r1, (11, 1), "N", "school_hall")

    f0_ops = [
        _op(5, 1, "S", "D_EXT", "Haupteingang"),
        _op(1, 0, "S", "D_EXT", "Werkraum-Tor"),
        _op(0, 2, "W", "D_EXT", "Schulhof West"),
        _op(10, 6, "N", "D_EXT", "Hof-Tür Nord"),
        # Windows
        _op(4, 1, "S", "WIN"),
        _op(6, 1, "S", "WIN"),
        _op(7, 1, "S", "WIN"),
        _op(0, 0, "S", "WIN"),
        _op(3, 0, "S", "WIN"),
        _op(9, 0, "S", "WIN"),
        _op(10, 0, "S", "WIN"),
        _op(0, 3, "W", "WIN"),
        _op(0, 5, "W", "WIN"),
        _op(1, 6, "N", "WIN"),
        _op(2, 6, "N", "WIN"),
        _op(5, 6, "N", "WIN"),
        _op(6, 6, "N", "WIN"),
        _op(9, 6, "N", "WIN"),
        _op(11, 0, "E", "WIN"),
        _op(11, 6, "E", "WIN"),
        # Interior connections
        _op(10, 1, "E", "OPEN"),
        _op(2, 1, "N", "D_INT"),
        _op(9, 1, "N", "D_INT"),
        _op(2, 3, "N", "D_INT"),
        _op(5, 3, "N", "D_INT"),
        _op(9, 3, "N", "D_INT"),
    ]
    f1_ops = [
        _op(4, 1, "S", "WIN"),
        _op(5, 1, "S", "WIN"),
        _op(6, 1, "S", "WIN"),
        _op(1, 0, "S", "WIN"),
        _op(2, 0, "S", "WIN"),
        _op(9, 0, "S", "WIN"),
        _op(11, 0, "E", "WIN"),
        _op(0, 2, "W", "WIN"),
        _op(0, 5, "W", "WIN"),
        _op(1, 6, "N", "WIN"),
        _op(2, 6, "N", "WIN"),
        _op(5, 6, "N", "WIN"),
        _op(6, 6, "N", "WIN"),
        _op(9, 6, "N", "WIN"),
        _op(11, 6, "E", "WIN"),
        # Interior connections
        _op(2, 1, "N", "D_INT"),
        _op(9, 1, "N", "D_INT"),
        _op(2, 3, "N", "D_INT"),
        _op(5, 3, "N", "D_INT"),
        _op(9, 3, "N", "D_INT"),
    ] + railings

    out[p["id"]] = make_poi_building(
        sid,
        p,
        pads[p["id"]],
        "S",
        "Schulhof",
        {
            "groundExteriorMaterial": "Mat_ClinkerBrick",
            "upperExteriorMaterial": "Mat_ClinkerBrick",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorTile",
            "roofStyle": "hip_slate",
            "roofMaterial": "Mat_RoofSlate",
            "windowFrameMaterial": "Mat_Trim_WhitePVC",
            "facadeAccents": {"beltCornice": True, "gutters": True, "downspouts": True, "entranceCanopy": True},
            "heroLandmark": p["heroLandmark"],
        },
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "school_hall": room_def("Mittelflur", "school_hall", "supply"),
            "woodshop": room_def("Werkraum", "woodshop", "supply"),
            "secretariat": room_def("Sekretariat", "secretariat", "tech"),
            "teachers_lounge": room_def("Lehrerzimmer", "teachers_lounge", "tech"),
            "studio_office": room_def("Rektorat", "studio_office", "tech"),
            "office_archive": room_def("Lehrmittel", "office_archive", "tech"),
            "classroom_1": room_def("Klasse 1A", "classroom", "supply"),
            "classroom_2": room_def("Klasse 1B", "classroom", "supply"),
            "classroom_3": room_def("Klasse 2A", "classroom", "supply"),
            "classroom_4": room_def("Klasse 2B", "classroom", "supply"),
            "classroom_5": room_def("Klasse 2C", "classroom", "supply"),
        },
        [
            _floor(0, "F0", "EG (Flur, Werkraum & Klassen)", t0, r0, f0_ops, [
                _anc(0, 0, "LOOT_SUPPLY", "Werkbank"),
                _anc(8, 6, "LOOT_TECH", "Lehrer-PC"),
            ]),
            _floor(1, "F1", "OG (Klassen & Rektorat)", t1, r1, f1_ops, [
                _anc(0, 6, "LOOT_SUPPLY", "Schul-Vorrat"),
                _anc(11, 0, "LOOT_TECH", "Rektor-PC"),
            ]),
        ],
        [stair],
        [
            _zone("f0_hall", 0, ["school_hall", "woodshop", "secretariat", "classroom_1", "classroom_2", "teachers_lounge"], 2, 3, 0.55, 0.45),
            _zone("f1_classes", 1, ["school_hall", "classroom_3", "classroom_4", "classroom_5", "studio_office"], 1, 3, 0.55, 0.45),
        ],
    )

    # ------------------------------------------------------------------
    # 3. poi_turnhalle_lazarett (24x36m = 12x18, 1G, Main, [ANTIDOT])
    #    Echte große deutsche Schulturnhalle:
    #      - Große stützenfreie Sporthalle (gym_court: 16x36m = 8x18) mit Feldbetten & Lazarett-Kisten
    #      - Eingangsbereich / Foyer (gym_foyer: 8x8m)
    #      - Umkleiden (gym_locker: 8x8m)
    #      - Toiletten & Duschen (bathroom: 8x6m)
    #      - Geräteraum & Med-Lager (storage_alcove: 8x6m)
    #      - Not-OP / Antidot-Abteil (emergency_op: 8x8m)
    # ------------------------------------------------------------------
    p = pois["poi_turnhalle_lazarett"]
    t0, r0 = rect_grid(12, 18, "gym_court")

    # Main open gymnasium court (West wing: 16m x 36m = 576 m²)
    fill_room(r0, 0, 0, 7, 17, "gym_court")
    # Functional East wing (8m wide) facing Schulhof-Zufahrt
    fill_room(r0, 8, 0, 11, 3, "emergency_op")
    fill_room(r0, 8, 4, 11, 6, "storage_alcove")
    fill_room(r0, 8, 7, 11, 10, "gym_foyer")
    fill_room(r0, 8, 11, 11, 14, "gym_locker")
    fill_room(r0, 8, 15, 11, 17, "bathroom")

    f0_ops = [
        # 5 exterior doors across all 4 facades (anti-camping compliant)
        _op(11, 8, "E", "D_EXT", "Haupteingang Turnhalle"),
        _op(11, 1, "E", "D_EXT", "Not-OP Zufahrt"),
        _op(3, 0, "S", "D_EXT", "Süd-Ausgang"),
        _op(3, 17, "N", "D_EXT", "Nord-Ausgang"),
        _op(0, 8, "W", "D_EXT", "Notausgang West"),
        # Wide daylight windows around the big sports hall + side wing
        _op(0, 2, "W", "WIN"),
        _op(0, 3, "W", "WIN"),
        _op(0, 5, "W", "WIN"),
        _op(0, 6, "W", "WIN"),
        _op(0, 10, "W", "WIN"),
        _op(0, 11, "W", "WIN"),
        _op(0, 13, "W", "WIN"),
        _op(0, 14, "W", "WIN"),
        _op(0, 16, "W", "WIN"),
        _op(1, 0, "S", "WIN"),
        _op(5, 0, "S", "WIN"),
        _op(6, 0, "S", "WIN"),
        _op(9, 0, "S", "WIN"),
        _op(10, 0, "S", "WIN"),
        _op(1, 17, "N", "WIN"),
        _op(5, 17, "N", "WIN"),
        _op(6, 17, "N", "WIN"),
        _op(9, 17, "N", "WIN"),
        _op(10, 17, "N", "WIN"),
        _op(11, 4, "E", "WIN"),
        _op(11, 6, "E", "WIN"),
        _op(11, 7, "E", "WIN"),
        _op(11, 10, "E", "WIN"),
        _op(11, 12, "E", "WIN"),
        _op(11, 13, "E", "WIN"),
        _op(11, 16, "E", "WIN"),
        # Interior connections: wide OPEN portals into gym_court, doors to functional rooms
        _op(8, 8, "W", "OPEN"),
        _op(8, 9, "W", "OPEN"),
        _op(9, 10, "N", "D_INT"),
        _op(9, 7, "S", "D_INT"),
        _op(9, 14, "N", "D_INT"),
        _op(8, 12, "W", "D_INT"),
        _op(8, 5, "W", "OPEN"),
        _op(9, 4, "S", "D_INT"),
        _op(8, 2, "W", "D_INT"),
    ]

    out[p["id"]] = make_poi_building(
        sid,
        p,
        pads[p["id"]],
        "E",
        "Schulhof-Zufahrt",
        {
            "groundExteriorMaterial": "Mat_ClinkerBrick",
            "upperExteriorMaterial": "Mat_ClinkerBrick",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_WoodFloor",
            "roofStyle": "flat_parapet",
            "roofMaterial": "Mat_Roof_BitumenFlat",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"gutters": True, "downspouts": True, "entranceCanopy": False},
            "heroLandmark": p["heroLandmark"],
        },
        {
            "gym_court": room_def("Große Turnhalle", "gym_court", "med"),
            "gym_foyer": room_def("Eingangsbereich", "gym_foyer", "supply"),
            "gym_locker": room_def("Umkleiden", "gym_locker", "supply"),
            "bathroom": room_def("Toiletten & Duschen", "bathroom", "supply"),
            "storage_alcove": room_def("Geräteraum & Med-Lager", "storage_alcove", "supply"),
            "emergency_op": room_def("Not-OP", "emergency_op", "med", antidote=True),
        },
        [
            _floor(0, "F0", "EG (Turnhalle, Foyer, Umkleiden & Not-Lazarett)", t0, r0, f0_ops, [
                _anc(10, 0, "LOOT_MED", "Not-OP Antidot"),
                _anc(4, 5, "LOOT_MED", "Lazarett-Arzneimittel"),
                _anc(4, 12, "LOOT_MED", "Feldbett-Med-Kiste"),
                _anc(10, 13, "LOOT_SUPPLY", "Umkleide-Vorrat"),
            ]),
        ],
        [],
        [
            _zone("f0_court", 0, ["gym_court", "gym_foyer"], 2, 4, 0.55, 0.45),
            _zone("f0_side", 0, ["gym_locker", "storage_alcove", "bathroom", "emergency_op"], 1, 2, 0.55, 0.45),
        ],
    )

    # ------------------------------------------------------------------
    # 4. poi_markt_apotheke (16x12m = 8x6, 2G, Main, [ANTIDOT])
    #    Fachwerk-Eckapotheke mit Eck-Schaufenster, Rezeptur, Tresor (Antidot)
    #    und Wohnung OG.
    # ------------------------------------------------------------------
    p = pois["poi_markt_apotheke"]
    t0, r0 = rect_grid(8, 6, "pharmacy_sales")
    t1, r1 = rect_grid(8, 6, "corridor")

    # F0 rooms
    fill_room(r0, 0, 3, 4, 5, "pharmacy_sales")
    fill_room(r0, 5, 3, 7, 5, "apothecary_lab")
    fill_room(r0, 0, 1, 4, 2, "shop_storage")
    fill_room(r0, 5, 0, 7, 2, "apothecary_vault")

    # F1 rooms
    fill_room(r1, 0, 1, 4, 1, "corridor")
    fill_room(r1, 0, 0, 0, 0, "corridor")
    fill_room(r1, 0, 2, 2, 5, "apartment_living")
    fill_room(r1, 3, 2, 4, 5, "apartment_kitchen")
    fill_room(r1, 5, 3, 7, 5, "apartment_bed")
    fill_room(r1, 5, 1, 7, 2, "bathroom")

    # Consistent SE delivery recess on both floors
    carve_outside(t0, r0, 6, 0, 7, 0)
    carve_outside(t1, r1, 6, 0, 7, 0)

    stair, railings = apply_stair(t0, r0, t1, r1, (0, 0), "E", "corridor")

    f0_ops = [
        _op(2, 5, "N", "D_EXT", "Haupteingang"),
        _op(0, 4, "W", "D_EXT", "Eck-Eingang"),
        _op(7, 4, "E", "D_EXT", "Liefer-Tür"),
        _op(0, 0, "S", "D_EXT", "Hintertür"),
        # Eck-Schaufenster (N + W)
        _op(0, 5, "N", "WIN_SHOP"),
        _op(1, 5, "N", "WIN_SHOP"),
        _op(3, 5, "N", "WIN_SHOP"),
        _op(4, 5, "N", "WIN_SHOP"),
        _op(0, 5, "W", "WIN_SHOP"),
        _op(0, 3, "W", "WIN_SHOP"),
        _op(6, 5, "N", "WIN"),
        _op(7, 3, "E", "WIN"),
        _op(0, 2, "W", "WIN"),
        # Interior connections
        _op(0, 0, "N", "OPEN"),
        _op(2, 2, "N", "D_INT"),
        _op(4, 4, "E", "D_INT"),
        _op(6, 2, "N", "D_INT"),
        _op(4, 1, "E", "D_INT"),
    ]
    f1_ops = [
        _op(0, 5, "N", "WIN"),
        _op(1, 5, "N", "WIN"),
        _op(3, 5, "N", "WIN"),
        _op(6, 5, "N", "WIN"),
        _op(0, 3, "W", "WIN"),
        _op(7, 4, "E", "WIN"),
        _op(7, 1, "S", "WIN"),
        # Interior connections
        _op(1, 1, "N", "D_INT"),
        _op(3, 1, "N", "D_INT"),
        _op(2, 4, "E", "D_INT"),
        _op(4, 4, "E", "D_INT"),
        _op(4, 1, "E", "D_INT"),
    ] + railings

    out[p["id"]] = make_poi_building(
        sid,
        p,
        pads[p["id"]],
        "N",
        "Marktstraße",
        {
            "groundExteriorMaterial": "Mat_Plaster_OldTownCream",
            "upperExteriorMaterial": "Mat_HalfTimber_Altstadt",
            "interiorWallMaterial": "Mat_Interior_WallWarm",
            "floorMaterial": "Mat_Interior_WoodFloor",
            "roofStyle": "gable_terracotta",
            "roofMaterial": "Mat_RoofTiles_Terracotta",
            "windowFrameMaterial": "Mat_Trim_WarmWood",
            "facadeAccents": {"beltCornice": True, "dormers": True, "gutters": True, "downspouts": True, "shutters": True},
            "heroLandmark": p["heroLandmark"],
        },
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur OG", "corridor"),
            "pharmacy_sales": room_def("Apotheke", "pharmacy_sales", "med"),
            "apothecary_lab": room_def("Rezeptur", "apothecary_lab", "med"),
            "apothecary_vault": room_def("Med-Tresor", "apothecary_vault", "med", antidote=True),
            "shop_storage": room_def("Nebenlager", "shop_storage", "supply"),
            "apartment_living": room_def("Wohnzimmer", "apartment_living", "supply"),
            "apartment_kitchen": room_def("Küche", "apartment_kitchen", "supply"),
            "apartment_bed": room_def("Schlafzimmer", "apartment_bed", "supply"),
            "bathroom": room_def("Bad", "bathroom", "med"),
        },
        [
            _floor(0, "F0", "EG (Apotheke, Rezeptur & Tresor)", t0, r0, f0_ops, [
                _anc(7, 1, "LOOT_MED", "Antidot-Tresor"),
                _anc(1, 4, "LOOT_MED", "Offizin-Medizin"),
                _anc(7, 5, "LOOT_TECH", "Labor-Analyse"),
            ]),
            _floor(1, "F1", "OG (Apotheker-Wohnung)", t1, r1, f1_ops, [
                _anc(0, 5, "LOOT_SUPPLY", "Haus-Vorrat"),
            ]),
        ],
        [stair],
        [
            _zone("f0_shop", 0, ["pharmacy_sales", "apothecary_lab", "apothecary_vault", "shop_storage"], 1, 3, 0.6, 0.4),
            _zone("f1_apt", 1, ["apartment_living", "apartment_kitchen", "apartment_bed", "corridor"], 1, 2, 0.6, 0.4),
        ],
    )

    # ------------------------------------------------------------------
    # 5. poi_kirche_pfarrheim (20x14m = 10x7, 2G, Secondary, [ANTIDOT])
    #    Kirchenschiff mit eingezogenem Chor (carve_outside Ost-Ecken),
    #    Empore OG, Sakristei & Pfarr-Hilfsstation (Antidot).
    # ------------------------------------------------------------------
    p = pois["poi_kirche_pfarrheim"]
    t0, r0 = rect_grid(10, 7, "church_nave")
    t1, r1 = rect_grid(10, 7, "church_gallery")

    # F0 rooms
    fill_room(r0, 0, 2, 7, 4, "church_nave")
    fill_room(r0, 8, 2, 9, 4, "church_nave")
    fill_room(r0, 0, 5, 4, 5, "church_nave")
    fill_room(r0, 5, 5, 7, 6, "sacristy")
    fill_room(r0, 0, 0, 4, 1, "parish_hall")
    fill_room(r0, 5, 0, 7, 1, "triage_supply")

    # F1 rooms
    fill_room(r1, 0, 2, 5, 5, "church_gallery")
    fill_room(r1, 0, 6, 0, 6, "church_gallery")
    fill_room(r1, 4, 6, 4, 6, "church_gallery")
    fill_room(r1, 5, 6, 5, 6, "church_gallery")
    fill_room(r1, 6, 5, 7, 6, "studio_office")
    fill_room(r1, 6, 2, 9, 4, "sacristy_og")
    fill_room(r1, 0, 0, 4, 1, "living_quarter")
    fill_room(r1, 5, 0, 7, 1, "triage_supply")

    # Consistent cruciform/chancel apse cutouts on both floors
    carve_outside(t0, r0, 8, 0, 9, 1)
    carve_outside(t0, r0, 8, 5, 9, 6)
    carve_outside(t1, r1, 8, 0, 9, 1)
    carve_outside(t1, r1, 8, 5, 9, 6)

    stair, railings = apply_stair(t0, r0, t1, r1, (0, 6), "E", "church_gallery")

    f0_ops = [
        _op(0, 3, "W", "D_EXT", "Hauptportal"),
        _op(2, 0, "S", "D_EXT", "Pfarrsaal-Tür"),
        _op(7, 6, "N", "D_EXT", "Sakristei-Tür"),
        # Windows
        _op(0, 2, "W", "WIN"),
        _op(0, 4, "W", "WIN"),
        _op(0, 0, "S", "WIN"),
        _op(4, 0, "S", "WIN"),
        _op(6, 0, "S", "WIN"),
        _op(9, 2, "E", "WIN"),
        _op(9, 3, "E", "WIN"),
        _op(9, 4, "E", "WIN"),
        _op(5, 6, "N", "WIN"),
        _op(8, 4, "N", "WIN"),
        # Interior connections
        _op(0, 6, "S", "OPEN"),
        _op(2, 1, "N", "D_INT"),
        _op(4, 0, "E", "D_INT"),
        _op(6, 1, "N", "D_INT"),
        _op(4, 5, "E", "D_INT"),
        _op(5, 4, "N", "D_INT"),
    ]
    f1_ops = [
        _op(0, 3, "W", "WIN"),
        _op(0, 4, "W", "WIN"),
        _op(1, 0, "S", "WIN"),
        _op(3, 0, "S", "WIN"),
        _op(6, 0, "S", "WIN"),
        _op(9, 3, "E", "WIN"),
        _op(6, 6, "N", "WIN"),
        _op(7, 5, "E", "WIN"),
        # Interior connections
        _op(2, 1, "N", "D_INT"),
        _op(4, 0, "E", "D_INT"),
        _op(5, 1, "N", "D_INT"),
        _op(5, 5, "E", "D_INT"),
        _op(5, 3, "E", "D_INT"),
    ] + railings

    out[p["id"]] = make_poi_building(
        sid,
        p,
        pads[p["id"]],
        "W",
        "Kirchplatz",
        {
            "groundExteriorMaterial": "Mat_Plaster_WarmSand",
            "upperExteriorMaterial": "Mat_Plaster_WarmSand",
            "interiorWallMaterial": "Mat_Interior_WallWarm",
            "floorMaterial": "Mat_Interior_FloorConcrete",
            "roofStyle": "gable_slate",
            "roofMaterial": "Mat_RoofSlate",
            "windowFrameMaterial": "Mat_Trim_WarmWood",
            "facadeAccents": {"beltCornice": True, "gutters": True, "downspouts": True},
            "heroLandmark": p["heroLandmark"],
        },
        {
            "stairwell": room_def("Turmtreppe", "stairwell"),
            "church_nave": room_def("Kirchenschiff", "church_nave", "med"),
            "church_gallery": room_def("Empore", "church_gallery", "supply"),
            "sacristy": room_def("Sakristei", "sacristy", "med"),
            "sacristy_og": room_def("Chor-Kammer", "sacristy", "supply"),
            "parish_hall": room_def("Pfarr-Hilfsst.", "parish_hall", "med", antidote=True),
            "triage_supply": room_def("Hilfslager", "triage_supply", "supply"),
            "living_quarter": room_def("Notunterkunft", "living_quarter", "supply"),
            "studio_office": room_def("Pfarrbüro", "studio_office", "tech"),
        },
        [
            _floor(0, "F0", "EG (Schiff, Sakristei & Hilfsstation)", t0, r0, f0_ops, [
                _anc(0, 0, "LOOT_MED", "Hilfs-Antidot"),
                _anc(7, 0, "LOOT_SUPPLY", "Konserven"),
                _anc(9, 3, "LOOT_MED", "Altar-Koffer"),
            ]),
            _floor(1, "F1", "OG (Empore & Pfarrbüro)", t1, r1, f1_ops, [
                _anc(7, 6, "LOOT_TECH", "Pfarr-Funk"),
            ]),
        ],
        [stair],
        [
            _zone("f0_church", 0, ["church_nave", "sacristy", "parish_hall", "triage_supply"], 1, 3, 0.6, 0.4),
            _zone("f1_gallery", 1, ["church_gallery", "living_quarter", "triage_supply", "studio_office", "sacristy_og"], 1, 2, 0.6, 0.4),
        ],
    )

    # ------------------------------------------------------------------
    # 6. poi_postamt_ost (14x10m = 7x5, 2G, Secondary)
    #    Schalterhalle, Paket-Sortierung, Büro/Archiv OG, Ladehof-Nische SO.
    # ------------------------------------------------------------------
    p = pois["poi_postamt_ost"]
    t0, r0 = rect_grid(7, 5, "mail_sorting")
    t1, r1 = rect_grid(7, 5, "corridor")

    # F0 rooms
    fill_room(r0, 0, 0, 2, 3, "post_counter")
    fill_room(r0, 3, 0, 4, 3, "mail_sorting")
    fill_room(r0, 5, 1, 6, 4, "mail_sorting")

    # F1 rooms
    fill_room(r1, 0, 3, 4, 3, "corridor")
    fill_room(r1, 0, 4, 0, 4, "corridor")
    fill_room(r1, 0, 0, 3, 2, "office_archive")
    fill_room(r1, 4, 0, 4, 2, "studio_office")
    fill_room(r1, 5, 1, 6, 2, "studio_office")
    fill_room(r1, 5, 3, 6, 4, "break_room")

    carve_outside(t0, r0, 5, 0, 6, 0)
    carve_outside(t1, r1, 5, 0, 6, 0)

    stair, railings = apply_stair(t0, r0, t1, r1, (0, 4), "E", "corridor")

    f0_ops = [
        _op(0, 1, "W", "D_EXT", "Kundeneingang"),
        _op(4, 0, "S", "D_EXT", "Paketrampe Süd"),
        _op(6, 3, "E", "D_EXT", "Ladehof Ost"),
        # Windows
        _op(0, 2, "W", "WIN_SHOP"),
        _op(0, 0, "S", "WIN_SHOP"),
        _op(1, 0, "S", "WIN_SHOP"),
        _op(2, 0, "S", "WIN"),
        _op(5, 4, "N", "WIN"),
        _op(6, 4, "N", "WIN"),
        _op(6, 2, "E", "WIN"),
        # Interior connections
        _op(0, 3, "N", "OPEN"),
        _op(2, 2, "E", "D_INT"),
    ]
    f1_ops = [
        _op(0, 0, "S", "WIN"),
        _op(2, 0, "S", "WIN"),
        _op(0, 1, "W", "WIN"),
        _op(0, 3, "W", "WIN"),
        _op(4, 0, "S", "WIN"),
        _op(6, 2, "E", "WIN"),
        _op(5, 4, "N", "WIN"),
        _op(6, 4, "N", "WIN"),
        # Interior connections
        _op(1, 3, "S", "D_INT"),
        _op(4, 3, "S", "D_INT"),
        _op(4, 3, "E", "D_INT"),
        _op(3, 1, "E", "D_INT"),
    ] + railings

    out[p["id"]] = make_poi_building(
        sid,
        p,
        pads[p["id"]],
        "W",
        "Pfarrgasse",
        {
            "groundExteriorMaterial": "Mat_Plaster_OldTownCream",
            "upperExteriorMaterial": "Mat_Plaster_WarmSand",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorTile",
            "roofStyle": "hip_terracotta",
            "roofMaterial": "Mat_RoofTiles_Terracotta",
            "windowFrameMaterial": "Mat_Trim_WhitePVC",
            "facadeAccents": {"beltCornice": True, "gutters": True, "downspouts": True},
            "heroLandmark": None,
        },
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur OG", "corridor"),
            "post_counter": room_def("Schalterhalle", "post_counter", "tech"),
            "mail_sorting": room_def("Sortierung", "mail_sorting", "supply"),
            "office_archive": room_def("Post-Archiv", "office_archive", "tech"),
            "studio_office": room_def("Postleitung", "studio_office", "tech"),
            "break_room": room_def("Pause", "break_room", "supply"),
        },
        [
            _floor(0, "F0", "EG (Schalter & Paketlager)", t0, r0, f0_ops, [
                _anc(6, 4, "LOOT_SUPPLY", "Paketlager"),
                _anc(0, 0, "LOOT_TECH", "Schalter-PC"),
            ]),
            _floor(1, "F1", "OG (Archiv & Büro)", t1, r1, f1_ops, [
                _anc(0, 0, "LOOT_TECH", "Post-Elektronik"),
            ]),
        ],
        [stair],
        [
            _zone("f0_post", 0, ["post_counter", "mail_sorting"], 1, 2, 0.65, 0.35),
            _zone("f1_post", 1, ["office_archive", "studio_office", "break_room", "corridor"], 0, 2, 0.65, 0.35),
        ],
    )

    # ------------------------------------------------------------------
    # 7. poi_eisenwaren_sued (14x10m = 7x5, 1G, Secondary)
    #    Eisenwaren-Laden, Schlosser-Werkstatt, Laderampen-Nische SO.
    # ------------------------------------------------------------------
    p = pois["poi_eisenwaren_sued"]
    t0, r0 = rect_grid(7, 5, "hardware_shop")

    fill_room(r0, 0, 2, 3, 4, "hardware_shop")
    fill_room(r0, 0, 0, 3, 1, "storage_alcove")
    fill_room(r0, 4, 0, 4, 4, "craft_workshop")
    fill_room(r0, 5, 1, 6, 4, "craft_workshop")

    carve_outside(t0, r0, 5, 0, 6, 0)

    f0_ops = [
        _op(2, 4, "N", "D_EXT", "Ladeneingang"),
        _op(0, 3, "W", "D_EXT", "Seiten-Tür"),
        _op(5, 1, "S", "D_EXT", "Laderampe"),
        # Windows
        _op(0, 4, "N", "WIN_SHOP"),
        _op(1, 4, "N", "WIN_SHOP"),
        _op(3, 4, "N", "WIN_SHOP"),
        _op(0, 4, "W", "WIN_SHOP"),
        _op(0, 1, "W", "WIN"),
        _op(5, 4, "N", "WIN"),
        _op(6, 3, "E", "WIN"),
        _op(6, 2, "E", "WIN"),
        # Interior connections
        _op(3, 3, "E", "D_INT"),
        _op(1, 2, "S", "D_INT"),
        _op(3, 1, "E", "D_INT"),
    ]

    out[p["id"]] = make_poi_building(
        sid,
        p,
        pads[p["id"]],
        "N",
        "Südwall / Schmiedegasse",
        {
            "groundExteriorMaterial": "Mat_Clinker_DarkBrown",
            "upperExteriorMaterial": "Mat_Clinker_DarkBrown",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorConcrete",
            "roofStyle": "gable_brown",
            "roofMaterial": "Mat_RoofTiles_WeatheredBrown",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"gutters": True, "downspouts": True},
            "heroLandmark": None,
        },
        {
            "hardware_shop": room_def("Eisenwaren", "hardware_shop", "supply"),
            "craft_workshop": room_def("Schlosserei", "craft_workshop", "supply"),
            "storage_alcove": room_def("Metalllager", "storage_alcove", "tech"),
        },
        [
            _floor(0, "F0", "EG (Laden & Schlosserei)", t0, r0, f0_ops, [
                _anc(0, 4, "LOOT_SUPPLY", "Werkzeug-Regal"),
                _anc(6, 4, "LOOT_SUPPLY", "Schlosser-Stahl"),
                _anc(0, 0, "LOOT_TECH", "Ersatzteile"),
            ]),
        ],
        [],
        [
            _zone("f0_shop", 0, ["hardware_shop", "craft_workshop", "storage_alcove"], 1, 3, 0.65, 0.35),
        ],
    )

    # ------------------------------------------------------------------
    # 8. poi_baeckerei_sw (14x10m = 7x5, 2G, Secondary)
    #    Eck-Café/Verkauf (WIN_SHOP), Backstube, Bäcker-Wohnung OG.
    # ------------------------------------------------------------------
    p = pois["poi_baeckerei_sw"]
    t0, r0 = rect_grid(7, 5, "bakery_shop")
    t1, r1 = rect_grid(7, 5, "corridor")

    # F0 rooms
    fill_room(r0, 0, 2, 3, 4, "bakery_shop")
    fill_room(r0, 0, 1, 3, 1, "pantry")
    fill_room(r0, 4, 1, 6, 4, "bakery_oven")

    # F1 rooms
    fill_room(r1, 0, 1, 4, 1, "corridor")
    fill_room(r1, 0, 0, 0, 0, "corridor")
    fill_room(r1, 0, 2, 2, 4, "apartment_living")
    fill_room(r1, 3, 2, 4, 4, "apartment_kitchen")
    fill_room(r1, 5, 2, 6, 4, "apartment_bed")
    fill_room(r1, 5, 1, 6, 1, "bathroom")

    carve_outside(t0, r0, 5, 0, 6, 0)
    carve_outside(t1, r1, 5, 0, 6, 0)

    stair, railings = apply_stair(t0, r0, t1, r1, (0, 0), "E", "corridor")

    f0_ops = [
        _op(1, 4, "N", "D_EXT", "Café-Eingang"),
        _op(0, 3, "W", "D_EXT", "Eck-Eingang"),
        _op(6, 1, "S", "D_EXT", "Backhof-Tür"),
        # Corner café glazing
        _op(0, 4, "N", "WIN_SHOP"),
        _op(2, 4, "N", "WIN_SHOP"),
        _op(3, 4, "N", "WIN_SHOP"),
        _op(0, 4, "W", "WIN_SHOP"),
        _op(0, 2, "W", "WIN_SHOP"),
        _op(5, 4, "N", "WIN"),
        _op(6, 3, "E", "WIN"),
        # Interior connections
        _op(0, 0, "N", "OPEN"),
        _op(3, 3, "E", "D_INT"),
        _op(2, 2, "S", "D_INT"),
        _op(3, 1, "E", "D_INT"),
    ]
    f1_ops = [
        _op(0, 4, "N", "WIN"),
        _op(2, 4, "N", "WIN"),
        _op(3, 4, "N", "WIN"),
        _op(5, 4, "N", "WIN"),
        _op(0, 3, "W", "WIN"),
        _op(6, 3, "E", "WIN"),
        _op(6, 1, "S", "WIN"),
        # Interior connections
        _op(1, 1, "N", "D_INT"),
        _op(3, 1, "N", "D_INT"),
        _op(4, 3, "E", "D_INT"),
        _op(4, 1, "E", "D_INT"),
    ] + railings

    out[p["id"]] = make_poi_building(
        sid,
        p,
        pads[p["id"]],
        "N",
        "Westwall / Schmiedegasse",
        {
            "groundExteriorMaterial": "Mat_Plaster_WarmSand",
            "upperExteriorMaterial": "Mat_HalfTimber_Altstadt",
            "interiorWallMaterial": "Mat_Interior_WallWarm",
            "floorMaterial": "Mat_Interior_WoodFloor",
            "roofStyle": "gable_terracotta",
            "roofMaterial": "Mat_RoofTiles_Terracotta",
            "windowFrameMaterial": "Mat_Trim_WarmWood",
            "facadeAccents": {"beltCornice": True, "shutters": True, "gutters": True, "downspouts": True},
            "heroLandmark": None,
        },
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur OG", "corridor"),
            "bakery_shop": room_def("Café / Verkauf", "bakery_shop", "supply"),
            "bakery_oven": room_def("Backstube", "bakery_oven", "supply"),
            "pantry": room_def("Mehl-Lager", "pantry", "supply"),
            "apartment_living": room_def("Wohnzimmer", "apartment_living", "supply"),
            "apartment_kitchen": room_def("Küche", "apartment_kitchen", "supply"),
            "apartment_bed": room_def("Schlafzimmer", "apartment_bed", "supply"),
            "bathroom": room_def("Bad", "bathroom", "none"),
        },
        [
            _floor(0, "F0", "EG (Café & Backstube)", t0, r0, f0_ops, [
                _anc(6, 4, "LOOT_SUPPLY", "Backofen-Vorrat"),
                _anc(3, 2, "LOOT_SUPPLY", "Mehl-Säcke"),
            ]),
            _floor(1, "F1", "OG (Bäcker-Wohnung)", t1, r1, f1_ops, [
                _anc(0, 4, "LOOT_SUPPLY", "Bäcker-Kiste"),
            ]),
        ],
        [stair],
        [
            _zone("f0_bakery", 0, ["bakery_shop", "bakery_oven", "pantry"], 1, 2, 0.7, 0.3),
            _zone("f1_apt", 1, ["apartment_living", "apartment_kitchen", "apartment_bed", "corridor"], 0, 1, 0.7, 0.3),
        ],
    )

    # ------------------------------------------------------------------
    # 9. poi_nordtor_wache (12x8m = 6x4, 1G, Secondary)
    #    Tor-Schleuse, Wachstube, Waffenkammer, SW Bastions-Rücksprung.
    # ------------------------------------------------------------------
    p = pois["poi_nordtor_wache"]
    t0, r0 = rect_grid(6, 4, "guard_room")

    fill_room(r0, 1, 0, 3, 1, "guard_airlock")
    fill_room(r0, 0, 2, 3, 3, "guard_room")
    fill_room(r0, 4, 0, 5, 3, "armory")

    carve_outside(t0, r0, 0, 0, 0, 0)

    f0_ops = [
        _op(2, 0, "S", "D_EXT", "Südtor-Schleuse"),
        _op(1, 3, "N", "D_EXT", "Nordtor-Ausgang"),
        _op(0, 2, "W", "D_EXT", "Seiten-Posten"),
        # Windows (armory intentionally windowless)
        _op(3, 0, "S", "WIN_BOARDED"),
        _op(2, 3, "N", "WIN"),
        _op(0, 3, "W", "WIN"),
        # Interior connections
        _op(2, 1, "N", "D_INT"),
        _op(3, 2, "E", "D_INT"),
        _op(3, 0, "E", "D_INT"),
    ]

    out[p["id"]] = make_poi_building(
        sid,
        p,
        pads[p["id"]],
        "S",
        "Rathaus- & Nordtorstraße",
        {
            "groundExteriorMaterial": "Mat_Concrete",
            "upperExteriorMaterial": "Mat_Concrete",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorConcrete",
            "roofStyle": "gable_slate",
            "roofMaterial": "Mat_RoofSlate",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"gutters": True, "downspouts": True},
            "heroLandmark": p["heroLandmark"],
        },
        {
            "guard_airlock": room_def("Tor-Schleuse", "guard_airlock", "supply"),
            "guard_room": room_def("Wachstube", "guard_room", "med"),
            "armory": room_def("Waffenkammer", "armory", "tech"),
        },
        [
            _floor(0, "F0", "EG (Schleuse, Wache & Waffen)", t0, r0, f0_ops, [
                _anc(5, 3, "LOOT_SUPPLY", "9mm-Munition"),
                _anc(5, 0, "LOOT_TECH", "Taktik-Funk"),
                _anc(0, 3, "LOOT_MED", "Sanitäts-Pack"),
            ]),
        ],
        [],
        [
            _zone("f0_guard", 0, ["guard_airlock", "guard_room", "armory"], 1, 4, 0.55, 0.45),
        ],
    )

    # ------------------------------------------------------------------
    # 10. poi_buergerhaus_no (14x10m = 7x5, 2G, Secondary)
    #     Buchhandlung-EG, Lager/Antiquariat, Wohnung OG, NW Hof-Nische.
    # ------------------------------------------------------------------
    p = pois["poi_buergerhaus_no"]
    t0, r0 = rect_grid(7, 5, "corner_shop")
    t1, r1 = rect_grid(7, 5, "corridor")

    # F0 rooms
    fill_room(r0, 2, 2, 6, 4, "corner_shop")
    fill_room(r0, 0, 1, 1, 3, "shop_storage")
    fill_room(r0, 2, 1, 4, 1, "shop_storage")
    fill_room(r0, 5, 0, 6, 1, "office_archive")

    # F1 rooms
    fill_room(r1, 0, 1, 4, 1, "corridor")
    fill_room(r1, 0, 0, 0, 0, "corridor")
    fill_room(r1, 0, 2, 1, 3, "apartment_kitchen")
    fill_room(r1, 2, 2, 4, 4, "apartment_living")
    fill_room(r1, 5, 2, 6, 4, "apartment_bed")
    fill_room(r1, 5, 1, 6, 1, "bathroom")

    carve_outside(t0, r0, 0, 4, 1, 4)
    carve_outside(t1, r1, 0, 4, 1, 4)

    stair, railings = apply_stair(t0, r0, t1, r1, (0, 0), "E", "corridor")

    f0_ops = [
        _op(6, 3, "E", "D_EXT", "Buchladen-Tür"),
        _op(4, 4, "N", "D_EXT", "Nord-Eingang"),
        _op(0, 2, "W", "D_EXT", "Lager-Tür"),
        # Windows
        _op(6, 4, "E", "WIN_SHOP"),
        _op(6, 2, "E", "WIN_SHOP"),
        _op(6, 4, "N", "WIN_SHOP"),
        _op(5, 4, "N", "WIN_SHOP"),
        _op(3, 4, "N", "WIN_SHOP"),
        _op(2, 4, "N", "WIN"),
        _op(0, 3, "N", "WIN"),
        _op(5, 0, "S", "WIN"),
        # Interior connections
        _op(0, 0, "N", "OPEN"),
        _op(3, 1, "N", "D_INT"),
        _op(4, 1, "E", "D_INT"),
        _op(5, 1, "N", "D_INT"),
    ]
    f1_ops = [
        _op(0, 3, "N", "WIN"),
        _op(3, 4, "N", "WIN"),
        _op(4, 4, "N", "WIN"),
        _op(6, 4, "N", "WIN"),
        _op(6, 3, "E", "WIN"),
        _op(6, 1, "E", "WIN"),
        _op(0, 2, "W", "WIN"),
        # Interior connections
        _op(1, 1, "N", "D_INT"),
        _op(3, 1, "N", "D_INT"),
        _op(1, 3, "E", "D_INT"),
        _op(4, 3, "E", "D_INT"),
        _op(4, 1, "E", "D_INT"),
    ] + railings

    out[p["id"]] = make_poi_building(
        sid,
        p,
        pads[p["id"]],
        "E",
        "Ostwall",
        {
            "groundExteriorMaterial": "Mat_Plaster_MutedSage",
            "upperExteriorMaterial": "Mat_Plaster_MutedSage",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_WoodFloor",
            "roofStyle": "gable_brown",
            "roofMaterial": "Mat_RoofTiles_WeatheredBrown",
            "windowFrameMaterial": "Mat_Trim_WarmWood",
            "facadeAccents": {"beltCornice": True, "dormers": True, "shutters": True, "gutters": True, "downspouts": True},
            "heroLandmark": None,
        },
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur OG", "corridor"),
            "corner_shop": room_def("Buchhandlung", "corner_shop", "supply"),
            "shop_storage": room_def("Buchlager", "shop_storage", "supply"),
            "office_archive": room_def("Antiquariat", "office_archive", "tech"),
            "apartment_living": room_def("Wohnzimmer", "apartment_living", "supply"),
            "apartment_kitchen": room_def("Küche", "apartment_kitchen", "supply"),
            "apartment_bed": room_def("Schlafzimmer", "apartment_bed", "supply"),
            "bathroom": room_def("Bad", "bathroom", "none"),
        },
        [
            _floor(0, "F0", "EG (Buchhandlung & Lager)", t0, r0, f0_ops, [
                _anc(6, 0, "LOOT_TECH", "Dokumente"),
                _anc(0, 3, "LOOT_SUPPLY", "Buch-Kisten"),
            ]),
            _floor(1, "F1", "OG (Wohnung)", t1, r1, f1_ops, [
                _anc(6, 4, "LOOT_SUPPLY", "Vorrat OG"),
            ]),
        ],
        [stair],
        [
            _zone("f0_book", 0, ["corner_shop", "shop_storage", "office_archive"], 1, 2, 0.65, 0.35),
            _zone("f1_apt", 1, ["apartment_living", "apartment_kitchen", "apartment_bed", "corridor"], 0, 1, 0.65, 0.35),
        ],
    )

    return out


def define_archetypes() -> list[tuple[str, dict]]:
    """Returns all 5 reusable Sector 02 Altstadt building archetypes as (filename, dict)."""
    items: list[tuple[str, dict]] = []

    # ------------------------------------------------------------------
    # A1. arch_altstadt_buergerhaus (12x10m = 6x5, 2G, commercial_archetype)
    # ------------------------------------------------------------------
    t0, r0 = rect_grid(6, 5, "corner_shop")
    t1, r1 = rect_grid(6, 5, "corridor")
    fill_room(r0, 0, 2, 3, 4, "corner_shop")
    fill_room(r0, 4, 4, 4, 4, "corner_shop")
    fill_room(r0, 0, 1, 3, 1, "shop_storage")
    fill_room(r0, 4, 1, 5, 3, "pantry")
    fill_room(r0, 5, 0, 5, 0, "pantry")

    fill_room(r1, 0, 1, 4, 1, "corridor")
    fill_room(r1, 0, 0, 0, 0, "corridor")
    fill_room(r1, 0, 2, 2, 4, "apartment_living")
    fill_room(r1, 3, 2, 4, 4, "apartment_kitchen")
    fill_room(r1, 5, 0, 5, 3, "apartment_bed")

    carve_outside(t0, r0, 5, 4, 5, 4)
    carve_outside(t1, r1, 5, 4, 5, 4)
    st, rail = apply_stair(t0, r0, t1, r1, (0, 0), "E", "corridor")

    items.append((
        "building_archetype_altstadt_buergerhaus.json",
        make_archetype(
            "building_archetype_altstadt_buergerhaus",
            "arch_altstadt_buergerhaus",
            "Altstadt-Bürgerhaus (Laden + Wohnung)",
            "commercial_archetype",
            6, 5, "N", "Altstadt-Gasse",
            {
                "groundExteriorMaterial": "Mat_Plaster_OldTownCream",
                "upperExteriorMaterial": "Mat_HalfTimber_Altstadt",
                "interiorWallMaterial": "Mat_Interior_WallWarm",
                "floorMaterial": "Mat_Interior_WoodFloor",
                "roofStyle": "gable_terracotta",
                "roofMaterial": "Mat_RoofTiles_Terracotta",
                "windowFrameMaterial": "Mat_Trim_WarmWood",
                "facadeAccents": {"beltCornice": True, "shutters": True, "gutters": True, "downspouts": True},
                "heroLandmark": None,
            },
            {
                "stairwell": room_def("Treppenhaus", "stairwell"),
                "corridor": room_def("Flur OG", "corridor"),
                "corner_shop": room_def("Laden EG", "corner_shop", "supply"),
                "shop_storage": room_def("Lager", "shop_storage", "supply"),
                "pantry": room_def("Hinterraum", "pantry", "supply"),
                "apartment_living": room_def("Wohnzimmer", "apartment_living", "supply"),
                "apartment_kitchen": room_def("Küche", "apartment_kitchen", "supply"),
                "apartment_bed": room_def("Schlafzimmer", "apartment_bed", "supply"),
            },
            [
                _floor(0, "F0", "EG (Laden & Lager)", t0, r0, [
                    _op(1, 4, "N", "D_EXT", "Ladentür"),
                    _op(5, 1, "E", "D_EXT", "Hoftür"),
                    _op(0, 4, "N", "WIN_SHOP"),
                    _op(2, 4, "N", "WIN_SHOP"),
                    _op(3, 4, "N", "WIN_SHOP"),
                    _op(0, 3, "W", "WIN_SHOP"),
                    _op(5, 2, "E", "WIN"),
                    _op(0, 0, "N", "OPEN"),
                    _op(2, 1, "N", "D_INT"),
                    _op(3, 3, "E", "D_INT"),
                    _op(3, 1, "E", "D_INT"),
                ], [
                    _anc(5, 0, "LOOT_SUPPLY", "Laden-Vorrat", household=True),
                ]),
                _floor(1, "F1", "OG (Wohnung)", t1, r1, [
                    _op(0, 4, "N", "WIN"),
                    _op(2, 4, "N", "WIN"),
                    _op(3, 4, "N", "WIN"),
                    _op(0, 3, "W", "WIN"),
                    _op(5, 2, "E", "WIN"),
                    _op(1, 1, "N", "D_INT"),
                    _op(3, 1, "N", "D_INT"),
                    _op(4, 1, "E", "D_INT"),
                    _op(4, 3, "E", "D_INT"),
                ] + rail, [
                    _anc(0, 4, "LOOT_SUPPLY", "Haus-Vorrat", household=True),
                ]),
            ],
            [st],
            0, 2, 0.25,
            [
                _zone("f0_shop", 0, ["corner_shop", "pantry", "shop_storage"], 0, 1, 0.7, 0.3),
                _zone("f1_apt", 1, ["apartment_living", "apartment_kitchen", "apartment_bed"], 0, 1, 0.7, 0.3),
            ],
        ),
    ))

    # ------------------------------------------------------------------
    # A2. arch_altstadt_buergerhaus_schmal (10x10m = 5x5, 2G, residential_archetype)
    # ------------------------------------------------------------------
    t0, r0 = rect_grid(5, 5, "entry_hall")
    t1, r1 = rect_grid(5, 5, "corridor")
    fill_room(r0, 0, 1, 1, 4, "entry_hall")
    fill_room(r0, 2, 2, 4, 3, "corner_shop")
    fill_room(r0, 2, 4, 3, 4, "corner_shop")
    fill_room(r0, 2, 1, 4, 1, "pantry")

    fill_room(r1, 0, 1, 4, 1, "corridor")
    fill_room(r1, 0, 0, 0, 0, "corridor")
    fill_room(r1, 0, 2, 1, 4, "apartment_living")
    fill_room(r1, 2, 2, 3, 4, "apartment_bed")
    fill_room(r1, 4, 2, 4, 3, "bathroom")

    carve_outside(t0, r0, 4, 4, 4, 4)
    carve_outside(t1, r1, 4, 4, 4, 4)
    st, rail = apply_stair(t0, r0, t1, r1, (0, 0), "E", "corridor")

    items.append((
        "building_archetype_altstadt_buergerhaus_schmal.json",
        make_archetype(
            "building_archetype_altstadt_buergerhaus_schmal",
            "arch_altstadt_buergerhaus_schmal",
            "Schmales Altstadt-Gassenhaus",
            "residential_archetype",
            5, 5, "N", "Altstadt-Gasse",
            {
                "groundExteriorMaterial": "Mat_Plaster_WarmSand",
                "upperExteriorMaterial": "Mat_Plaster_WarmSand",
                "interiorWallMaterial": "Mat_Interior_WallWarm",
                "floorMaterial": "Mat_Interior_WoodFloor",
                "roofStyle": "gable_slate",
                "roofMaterial": "Mat_RoofSlate",
                "windowFrameMaterial": "Mat_Trim_WarmWood",
                "facadeAccents": {"shutters": True, "gutters": True, "downspouts": True},
                "heroLandmark": None,
            },
            {
                "stairwell": room_def("Treppenhaus", "stairwell"),
                "corridor": room_def("Flur OG", "corridor"),
                "entry_hall": room_def("Diele", "entry_hall", "supply"),
                "corner_shop": room_def("Gassenladen", "corner_shop", "supply"),
                "pantry": room_def("Kammer", "pantry", "supply"),
                "apartment_living": room_def("Wohnen", "apartment_living", "supply"),
                "apartment_bed": room_def("Schlafen", "apartment_bed", "supply"),
                "bathroom": room_def("Bad", "bathroom", "none"),
            },
            [
                _floor(0, "F0", "EG (Diele & Gassenladen)", t0, r0, [
                    _op(2, 4, "N", "D_EXT", "Eingang Nord"),
                    _op(4, 1, "E", "D_EXT", "Hoftür Ost"),
                    _op(3, 4, "N", "WIN_SHOP"),
                    _op(0, 4, "N", "WIN"),
                    _op(0, 2, "W", "WIN"),
                    _op(4, 3, "E", "WIN"),
                    _op(0, 0, "N", "OPEN"),
                    _op(1, 3, "E", "D_INT"),
                    _op(1, 1, "E", "D_INT"),
                    _op(3, 1, "N", "D_INT"),
                ], [
                    _anc(4, 3, "LOOT_SUPPLY", "Regal-Vorrat", household=True),
                ]),
                _floor(1, "F1", "OG (Wohnung)", t1, r1, [
                    _op(0, 4, "N", "WIN"),
                    _op(2, 4, "N", "WIN"),
                    _op(0, 3, "W", "WIN"),
                    _op(4, 2, "E", "WIN"),
                    _op(1, 1, "N", "D_INT"),
                    _op(2, 1, "N", "D_INT"),
                    _op(4, 1, "N", "D_INT"),
                ] + rail, [
                    _anc(3, 4, "LOOT_SUPPLY", "Wohnung", household=True),
                ]),
            ],
            [st],
            0, 2, 0.20,
            [
                _zone("f0_res", 0, ["entry_hall", "corner_shop", "pantry"], 0, 1, 0.75, 0.25),
                _zone("f1_res", 1, ["apartment_living", "apartment_bed", "corridor"], 0, 1, 0.75, 0.25),
            ],
        ),
    ))

    # ------------------------------------------------------------------
    # A3. arch_altstadt_eckhaus (14x12m = 7x6, 2G, commercial_archetype)
    #     SW-Eck-Nische (carve_outside 0..1,0), großer Eckladen, 2-Zi.-Whg.
    # ------------------------------------------------------------------
    t0, r0 = rect_grid(7, 6, "corner_shop")
    t1, r1 = rect_grid(7, 6, "corridor")
    fill_room(r0, 0, 2, 4, 5, "corner_shop")
    fill_room(r0, 0, 1, 4, 1, "entry_hall")
    fill_room(r0, 5, 1, 6, 5, "shop_storage")

    fill_room(r1, 2, 1, 6, 1, "corridor")
    fill_room(r1, 2, 0, 2, 0, "corridor")
    fill_room(r1, 0, 1, 1, 1, "bathroom")
    fill_room(r1, 0, 2, 2, 5, "apartment_living")
    fill_room(r1, 3, 2, 4, 5, "apartment_kitchen")
    fill_room(r1, 5, 2, 6, 5, "apartment_bed")

    carve_outside(t0, r0, 0, 0, 1, 0)
    carve_outside(t1, r1, 0, 0, 1, 0)
    st, rail = apply_stair(t0, r0, t1, r1, (2, 0), "E", "corridor")

    items.append((
        "building_archetype_altstadt_eckhaus.json",
        make_archetype(
            "building_archetype_altstadt_eckhaus",
            "arch_altstadt_eckhaus",
            "Altstadt-Eckhaus (Eckladen + 2-Zi.-Whg.)",
            "commercial_archetype",
            7, 6, "N", "Altstadt-Platz",
            {
                "groundExteriorMaterial": "Mat_Plaster_MutedSage",
                "upperExteriorMaterial": "Mat_HalfTimber_Altstadt",
                "interiorWallMaterial": "Mat_Interior_WallWarm",
                "floorMaterial": "Mat_Interior_WoodFloor",
                "roofStyle": "hip_terracotta",
                "roofMaterial": "Mat_RoofTiles_Terracotta",
                "windowFrameMaterial": "Mat_Trim_WarmWood",
                "facadeAccents": {"beltCornice": True, "dormers": True, "shutters": True, "gutters": True, "downspouts": True},
                "heroLandmark": None,
            },
            {
                "stairwell": room_def("Treppenhaus", "stairwell"),
                "corridor": room_def("Flur OG", "corridor"),
                "entry_hall": room_def("Ladengang", "entry_hall", "supply"),
                "corner_shop": room_def("Eckladen", "corner_shop", "supply"),
                "shop_storage": room_def("Warenlager", "shop_storage", "supply"),
                "apartment_living": room_def("Wohnzimmer", "apartment_living", "supply"),
                "apartment_kitchen": room_def("Küche", "apartment_kitchen", "supply"),
                "apartment_bed": room_def("Schlafzimmer", "apartment_bed", "supply"),
                "bathroom": room_def("Bad", "bathroom", "none"),
            },
            [
                _floor(0, "F0", "EG (Eckladen & Lager)", t0, r0, [
                    _op(2, 5, "N", "D_EXT", "Haupteingang"),
                    _op(0, 1, "S", "D_EXT", "SW-Nische"),
                    _op(6, 3, "E", "D_EXT", "Liefer-Tür"),
                    _op(0, 5, "N", "WIN_SHOP"),
                    _op(1, 5, "N", "WIN_SHOP"),
                    _op(3, 5, "N", "WIN_SHOP"),
                    _op(4, 5, "N", "WIN_SHOP"),
                    _op(0, 5, "W", "WIN_SHOP"),
                    _op(0, 3, "W", "WIN_SHOP"),
                    _op(6, 4, "E", "WIN"),
                    _op(2, 0, "N", "OPEN"),
                    _op(1, 1, "N", "D_INT"),
                    _op(4, 4, "E", "D_INT"),
                    _op(4, 1, "E", "D_INT"),
                ], [
                    _anc(6, 5, "LOOT_SUPPLY", "Lager-Kisten", household=True),
                ]),
                _floor(1, "F1", "OG (2-Zimmer-Wohnung)", t1, r1, [
                    _op(0, 5, "N", "WIN"),
                    _op(2, 5, "N", "WIN"),
                    _op(3, 5, "N", "WIN"),
                    _op(5, 5, "N", "WIN"),
                    _op(0, 3, "W", "WIN"),
                    _op(6, 3, "E", "WIN"),
                    _op(2, 1, "W", "D_INT"),
                    _op(2, 1, "N", "D_INT"),
                    _op(3, 1, "N", "D_INT"),
                    _op(4, 4, "E", "D_INT"),
                    _op(5, 1, "N", "D_INT"),
                ] + rail, [
                    _anc(0, 5, "LOOT_SUPPLY", "Wohnungs-Vorrat", household=True),
                ]),
            ],
            [st],
            0, 3, 0.30,
            [
                _zone("f0_eck", 0, ["corner_shop", "shop_storage", "entry_hall"], 0, 2, 0.65, 0.35),
                _zone("f1_eck", 1, ["apartment_living", "apartment_kitchen", "apartment_bed", "corridor"], 0, 1, 0.65, 0.35),
            ],
        ),
    ))

    # ------------------------------------------------------------------
    # A4. arch_altstadt_handwerker (12x10m = 6x5, 2G, commercial_archetype)
    #     Werkstatt EG + Hof-Nische SO + Wohnung OG.
    # ------------------------------------------------------------------
    t0, r0 = rect_grid(6, 5, "craft_workshop")
    t1, r1 = rect_grid(6, 5, "corridor")
    fill_room(r0, 0, 0, 3, 3, "craft_workshop")
    fill_room(r0, 4, 0, 4, 3, "storage_alcove")
    fill_room(r0, 5, 1, 5, 4, "storage_alcove")

    fill_room(r1, 0, 3, 4, 3, "corridor")
    fill_room(r1, 0, 4, 0, 4, "corridor")
    fill_room(r1, 0, 0, 2, 2, "apartment_living")
    fill_room(r1, 3, 0, 4, 2, "apartment_kitchen")
    fill_room(r1, 5, 1, 5, 4, "apartment_bed")

    carve_outside(t0, r0, 5, 0, 5, 0)
    carve_outside(t1, r1, 5, 0, 5, 0)
    st, rail = apply_stair(t0, r0, t1, r1, (0, 4), "E", "corridor")

    items.append((
        "building_archetype_altstadt_handwerker.json",
        make_archetype(
            "building_archetype_altstadt_handwerker",
            "arch_altstadt_handwerker",
            "Handwerker-Haus (Werkstatt + Wohnung)",
            "commercial_archetype",
            6, 5, "W", "Handwerker-Gasse",
            {
                "groundExteriorMaterial": "Mat_ClinkerBrick",
                "upperExteriorMaterial": "Mat_Plaster_OldTownCream",
                "interiorWallMaterial": "Mat_Interior_WallPlaster",
                "floorMaterial": "Mat_Interior_FloorConcrete",
                "roofStyle": "gable_brown",
                "roofMaterial": "Mat_RoofTiles_WeatheredBrown",
                "windowFrameMaterial": "Mat_Trim_WarmWood",
                "facadeAccents": {"beltCornice": True, "gutters": True, "downspouts": True},
                "heroLandmark": None,
            },
            {
                "stairwell": room_def("Treppenhaus", "stairwell"),
                "corridor": room_def("Flur OG", "corridor"),
                "craft_workshop": room_def("Werkstatt", "craft_workshop", "supply"),
                "storage_alcove": room_def("Material", "storage_alcove", "supply"),
                "apartment_living": room_def("Wohnzimmer", "apartment_living", "supply"),
                "apartment_kitchen": room_def("Küche", "apartment_kitchen", "supply"),
                "apartment_bed": room_def("Schlafzimmer", "apartment_bed", "supply"),
            },
            [
                _floor(0, "F0", "EG (Werkstatt & Material)", t0, r0, [
                    _op(0, 1, "W", "D_EXT", "Werkstatt-Tor"),
                    _op(5, 1, "S", "D_EXT", "Hof-Nische"),
                    _op(5, 3, "E", "D_EXT", "Seiten-Tür"),
                    _op(1, 0, "S", "WIN"),
                    _op(2, 0, "S", "WIN"),
                    _op(0, 3, "W", "WIN"),
                    _op(5, 4, "N", "WIN"),
                    _op(0, 4, "S", "OPEN"),
                    _op(3, 2, "E", "D_INT"),
                ], [
                    _anc(3, 0, "LOOT_SUPPLY", "Werkbank", household=True),
                ]),
                _floor(1, "F1", "OG (Wohnung)", t1, r1, [
                    _op(1, 0, "S", "WIN"),
                    _op(3, 0, "S", "WIN"),
                    _op(0, 1, "W", "WIN"),
                    _op(5, 4, "N", "WIN"),
                    _op(5, 2, "E", "WIN"),
                    _op(1, 3, "S", "D_INT"),
                    _op(3, 3, "S", "D_INT"),
                    _op(4, 3, "E", "D_INT"),
                    _op(4, 2, "E", "D_INT"),
                ] + rail, [
                    _anc(0, 0, "LOOT_SUPPLY", "Vorrat OG", household=True),
                ]),
            ],
            [st],
            0, 2, 0.25,
            [
                _zone("f0_craft", 0, ["craft_workshop", "storage_alcove"], 0, 1, 0.65, 0.35),
                _zone("f1_apt", 1, ["apartment_living", "apartment_kitchen", "apartment_bed"], 0, 1, 0.65, 0.35),
            ],
        ),
    ))

    # ------------------------------------------------------------------
    # A5. arch_markt_pavillon (8x6m = 4x3, 1G, commercial_archetype)
    #     Begehbarer Marktpavillon mit überdachter Verkaufs-Nische SO.
    # ------------------------------------------------------------------
    t0, r0 = rect_grid(4, 3, "market_stall")
    carve_outside(t0, r0, 3, 0, 3, 0)

    items.append((
        "building_archetype_markt_pavillon.json",
        make_archetype(
            "building_archetype_markt_pavillon",
            "arch_markt_pavillon",
            "Altstadt-Marktpavillon",
            "commercial_archetype",
            4, 3, "S", "Altstadt-Marktplatz",
            {
                "groundExteriorMaterial": "Mat_WoodWeathered",
                "upperExteriorMaterial": "Mat_WoodWeathered",
                "interiorWallMaterial": "Mat_Interior_WallWarm",
                "floorMaterial": "Mat_Interior_WoodFloor",
                "roofStyle": "hip_brown",
                "roofMaterial": "Mat_RoofTiles_WeatheredBrown",
                "windowFrameMaterial": "Mat_Trim_WarmWood",
                "facadeAccents": {"gutters": True},
                "heroLandmark": None,
            },
            {
                "market_stall": room_def("Marktstand", "market_stall", "supply"),
            },
            [
                _floor(0, "F0", "EG (Marktpavillon)", t0, r0, [
                    _op(1, 0, "S", "D_EXT", "Stand-Eingang Süd"),
                    _op(2, 2, "N", "D_EXT", "Stand-Eingang Nord"),
                    _op(0, 2, "N", "WIN_SHOP"),
                    _op(1, 2, "N", "WIN_SHOP"),
                    _op(3, 2, "N", "WIN_SHOP"),
                    _op(3, 1, "E", "WIN_SHOP"),
                    _op(3, 1, "S", "WIN_SHOP"),
                    _op(2, 0, "S", "WIN_SHOP"),
                    _op(0, 1, "W", "WIN_SHOP"),
                    _op(0, 0, "W", "WIN_SHOP"),
                ], [
                    _anc(0, 2, "LOOT_SUPPLY", "Markt-Kisten", household=True),
                ]),
            ],
            [],
            0, 1, 0.15,
            [
                _zone("f0_stall", 0, ["market_stall"], 0, 1, 0.8, 0.2),
            ],
        ),
    ))

    return items
