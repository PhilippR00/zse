"""
ZSE WorldGen — Sector 06: Chemiepark & B54 (Pipeline v4)
Authoring module exporting:
  - build_pois(world: dict, meta: dict) -> dict[str, dict]  (10 POIs incl. 3G poi_leitstand)
  - define_archetypes() -> list[tuple[str, dict]]           (4 industrial/utility archetypes)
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

SECTOR_ID = "sector_06_chemiepark"


def _add_win_row(ops: list[dict], cells: list[tuple[int, int]], dr: str, kind: str = "WIN") -> None:
    for x, z in cells:
        ops.append({"x": x, "z": z, "dir": dr, "kind": kind})


def build_pois(world: dict, meta: dict) -> dict[str, dict]:
    pois = {p["id"]: p for p in world["pois"]}
    pads = {k: v["padElevationMeters"] for k, v in meta["pois"].items()}
    sid = world.get("sectorId", SECTOR_ID)
    out: dict[str, dict] = {}

    # -------------------------------------------------------------------------
    # 1. poi_serum_labor (24x16m = 12x8, 2G, [ANTIDOT])
    #    SE airlock forecourt & NW pipe recess; east main entry into cleanroom.
    # -------------------------------------------------------------------------
    p = pois["poi_serum_labor"]
    t0, r0 = rect_grid(12, 8, "corridor")
    fill_room(r0, 0, 0, 3, 2, "serum_vault")
    fill_room(r0, 0, 3, 3, 7, "serum_lab")
    fill_room(r0, 4, 4, 5, 7, "serum_lab")
    fill_room(r0, 6, 0, 9, 1, "locker_washroom")
    fill_room(r0, 8, 2, 11, 3, "cleanroom_airlock")
    fill_room(r0, 8, 4, 11, 6, "office_archive")
    carve_outside(t0, r0, 10, 0, 11, 1)
    carve_outside(t0, r0, 0, 7, 1, 7)

    t1, r1 = rect_grid(12, 8, "corridor")
    fill_room(r1, 0, 0, 5, 4, "analytics_lab")
    fill_room(r1, 6, 0, 9, 3, "office_archive")
    fill_room(r1, 10, 2, 11, 4, "electrical_room")
    fill_room(r1, 0, 5, 4, 6, "server_room")
    fill_room(r1, 2, 7, 4, 7, "server_room")
    carve_outside(t1, r1, 10, 0, 11, 1)
    carve_outside(t1, r1, 0, 7, 1, 7)

    st_lab, rail_lab = apply_stair(
        t0, r0, t1, r1,
        entry_cell=(7, 7),
        direction="E",
        corridor_room="corridor",
        stair_id="main_stair",
        from_floor=0,
        to_floor=1,
    )

    f0_ops = [
        {"x": 11, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Haupteingang Ost"},
        {"x": 10, "z": 2, "dir": "S", "kind": "D_EXT", "label": "Schleuse SO"},
        {"x": 0, "z": 4, "dir": "W", "kind": "D_EXT", "label": "Liefer-Tor West"},
        {"x": 3, "z": 7, "dir": "N", "kind": "D_EXT", "label": "Nord-Ausgang"},
        {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
        {"x": 3, "z": 3, "dir": "E", "kind": "D_INT"},
        {"x": 4, "z": 4, "dir": "S", "kind": "D_INT"},
        {"x": 5, "z": 5, "dir": "E", "kind": "D_INT"},
        {"x": 6, "z": 0, "dir": "W", "kind": "D_INT"},
        {"x": 8, "z": 1, "dir": "N", "kind": "D_INT"},
        {"x": 8, "z": 3, "dir": "W", "kind": "D_INT"},
        {"x": 8, "z": 5, "dir": "W", "kind": "D_INT"},
        {"x": 6, "z": 7, "dir": "E", "kind": "OPEN"},
        {"x": 7, "z": 6, "dir": "N", "kind": "OPEN"},
    ]
    _add_win_row(f0_ops, [(11, 3), (11, 5), (11, 6)], "E", "WIN")
    _add_win_row(f0_ops, [(1, 0), (2, 0), (7, 0), (8, 0)], "S", "WIN")
    _add_win_row(f0_ops, [(0, 1), (0, 5), (0, 6)], "W", "WIN")
    _add_win_row(f0_ops, [(4, 7), (5, 7)], "N", "WIN")
    f0_ops.append({"x": 9, "z": 0, "dir": "E", "kind": "WIN_BOARDED"})

    f1_ops = list(rail_lab) + [
        {"x": 5, "z": 4, "dir": "N", "kind": "D_INT"},
        {"x": 7, "z": 3, "dir": "N", "kind": "D_INT"},
        {"x": 10, "z": 4, "dir": "N", "kind": "D_INT"},
        {"x": 4, "z": 5, "dir": "E", "kind": "D_INT"},
    ]
    _add_win_row(f1_ops, [(1, 0), (2, 0), (4, 0), (7, 0), (8, 0)], "S", "WIN")
    _add_win_row(f1_ops, [(0, 1), (0, 2), (0, 3), (0, 5)], "W", "WIN")
    _add_win_row(f1_ops, [(11, 3), (11, 5), (11, 6)], "E", "WIN")
    _add_win_row(f1_ops, [(2, 7), (3, 7), (5, 7), (6, 7)], "N", "WIN")

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "E", "Chemiepark Haupt-Werksstraße (Osten)",
        {
            "groundExteriorMaterial": "Mat_Concrete",
            "upperExteriorMaterial": "Mat_Plaster_OldTownCream",
            "interiorWallMaterial": "Mat_Interior_WallSage",
            "floorMaterial": "Mat_Interior_FloorTile",
            "roofStyle": "industrial_flat",
            "roofMaterial": "Mat_Roof_BitumenFlat",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"downspouts": True, "beltCornice": True},
            "heroLandmark": "Labor_BiohazardRoofVents",
        },
        {
            "corridor": room_def("Flur", "corridor"),
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "cleanroom_airlock": room_def("Reinraum-Schleuse", "cleanroom_airlock", "supply"),
            "serum_lab": room_def("Biologielabor", "serum_lab", "med", antidote=True),
            "serum_vault": room_def("Kühl-Tresor", "serum_vault", "med", antidote=True),
            "analytics_lab": room_def("Analytik-Labor", "analytics_lab", "tech"),
            "locker_washroom": room_def("Umkleide & Dusche", "locker_washroom", "supply"),
            "office_archive": room_def("Büro & Archiv", "office_archive", "supply"),
            "electrical_room": room_def("Technik", "electrical_room", "tech"),
            "server_room": room_def("Messdaten-Server", "server_room", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Reinraum-Schleuse, Biologielabor & Kühl-Tresor)",
                "tiles": t0, "roomGrid": r0, "openings": f0_ops,
                "anchors": [
                    {"x": 1, "z": 1, "kind": "LOOT_MED", "label": "Serum-Kühltresor"},
                    {"x": 1, "z": 5, "kind": "LOOT_MED", "label": "Reagenzien-Bank"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1.OG (Analytik-Labor, Server & Archiv)",
                "tiles": t1, "roomGrid": r1, "openings": f1_ops,
                "anchors": [
                    {"x": 2, "z": 2, "kind": "LOOT_TECH", "label": "Chromatograph"},
                    {"x": 8, "z": 1, "kind": "LOOT_SUPPLY", "label": "Labor-Archiv"},
                ],
            },
        ],
        [st_lab],
        [
            {"zoneId": "f0_lab", "floorIndex": 0, "rooms": ["serum_lab", "serum_vault"], "minCount": 2, "maxCount": 3, "walkerWeight": 0.45, "runnerWeight": 0.55},
            {"zoneId": "f0_entry", "floorIndex": 0, "rooms": ["cleanroom_airlock", "corridor", "locker_washroom", "office_archive"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.45, "runnerWeight": 0.55},
            {"zoneId": "f1_upper", "floorIndex": 1, "rooms": ["analytics_lab", "office_archive", "server_room", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.45, "runnerWeight": 0.55},
        ],
    )

    # -------------------------------------------------------------------------
    # 2. poi_reaktorhalle (26x16m = 13x8, 2G)
    #    NW pipe-bridge recess & SE tank recess; tall hall + catwalk gallery OG.
    # -------------------------------------------------------------------------
    p = pois["poi_reaktorhalle"]
    t0, r0 = rect_grid(13, 8, "reactor_hall")
    fill_room(r0, 8, 0, 9, 3, "electrical_room")
    fill_room(r0, 10, 2, 12, 3, "electrical_room")
    fill_room(r0, 8, 4, 12, 7, "safety_control")
    carve_outside(t0, r0, 0, 6, 2, 7)
    carve_outside(t0, r0, 10, 0, 12, 1)

    t1, r1 = rect_grid(13, 8, "catwalk_gallery")
    fill_room(r1, 0, 3, 2, 5, "workshop_parts")
    fill_room(r1, 5, 3, 7, 7, "switchgear_room")
    fill_room(r1, 8, 0, 9, 1, "electrical_room")
    fill_room(r1, 8, 2, 12, 3, "electrical_room")
    fill_room(r1, 8, 4, 12, 7, "safety_control")
    carve_outside(t1, r1, 0, 6, 2, 7)
    carve_outside(t1, r1, 10, 0, 12, 1)

    st_reak, rail_reak = apply_stair(
        t0, r0, t1, r1,
        entry_cell=(3, 0),
        direction="E",
        corridor_room="catwalk_gallery",
        stair_id="main_stair",
        from_floor=0,
        to_floor=1,
    )

    f0_ops = [
        {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Rohrbrücken-Tor"},
        {"x": 12, "z": 5, "dir": "E", "kind": "D_EXT", "label": "Ost-Zugang"},
        {"x": 1, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Tankhof-Tor"},
        {"x": 5, "z": 7, "dir": "N", "kind": "D_EXT", "label": "Nord-Tor"},
        {"x": 7, "z": 2, "dir": "E", "kind": "D_INT"},
        {"x": 7, "z": 5, "dir": "E", "kind": "D_INT"},
        {"x": 9, "z": 3, "dir": "N", "kind": "D_INT"},
        {"x": 2, "z": 0, "dir": "E", "kind": "OPEN"},
        {"x": 3, "z": 1, "dir": "S", "kind": "OPEN"},
    ]
    _add_win_row(f0_ops, [(0, 1), (0, 2), (0, 4), (0, 5)], "W", "WIN")
    _add_win_row(f0_ops, [(3, 7), (4, 7), (6, 7), (7, 7), (9, 7), (11, 7)], "N", "WIN")
    _add_win_row(f0_ops, [(12, 2), (12, 3), (12, 6)], "E", "WIN")
    _add_win_row(f0_ops, [(2, 0), (8, 0), (9, 0)], "S", "WIN_BOARDED")

    f1_ops = list(rail_reak) + [
        {"x": 2, "z": 4, "dir": "E", "kind": "D_INT"},
        {"x": 5, "z": 4, "dir": "W", "kind": "D_INT"},
        {"x": 7, "z": 2, "dir": "E", "kind": "D_INT"},
        {"x": 8, "z": 5, "dir": "W", "kind": "D_INT"},
        {"x": 10, "z": 4, "dir": "S", "kind": "D_INT"},
    ]
    _add_win_row(f1_ops, [(9, 7), (10, 7), (11, 7)], "N", "WIN_SHOP")
    _add_win_row(f1_ops, [(12, 4), (12, 5), (12, 6)], "E", "WIN_SHOP")
    _add_win_row(f1_ops, [(3, 7), (4, 7), (6, 7)], "N", "WIN")
    _add_win_row(f1_ops, [(0, 1), (0, 3), (0, 4)], "W", "WIN")
    _add_win_row(f1_ops, [(1, 0), (2, 0), (8, 0)], "S", "WIN")

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "Reaktorhof & Prozessachse (Westen)",
        {
            "groundExteriorMaterial": "Mat_Concrete",
            "upperExteriorMaterial": "Mat_CorrugatedMetal",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorConcrete",
            "roofStyle": "industrial_flat",
            "roofMaterial": "Mat_Roof_BitumenFlat",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"downspouts": True, "beltCornice": True},
            "heroLandmark": "Reaktor_PipeStacks",
        },
        {
            "reactor_hall": room_def("Reaktorhalle", "reactor_hall", "tech"),
            "catwalk_gallery": room_def("Wartungs-Steg", "catwalk_gallery"),
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "safety_control": room_def("Sicherheits-Warte", "safety_control", "tech"),
            "electrical_room": room_def("Technikraum", "electrical_room", "supply"),
            "switchgear_room": room_def("Schaltanlage", "switchgear_room", "tech"),
            "workshop_parts": room_def("Wartungs-Bühne", "workshop_parts", "supply"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Reaktorhalle, Sicherheits-Warte & Technik)",
                "tiles": t0, "roomGrid": r0, "openings": f0_ops,
                "anchors": [
                    {"x": 2, "z": 4, "kind": "LOOT_TECH", "label": "Reaktor-Steuerpult"},
                    {"x": 11, "z": 2, "kind": "LOOT_SUPPLY", "label": "Ersatzteil-Regal"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1.OG (Wartungs-Steg, Schaltanlage & Warte)",
                "tiles": t1, "roomGrid": r1, "openings": f1_ops,
                "anchors": [
                    {"x": 11, "z": 6, "kind": "LOOT_TECH", "label": "Warten-Konsole"},
                    {"x": 1, "z": 4, "kind": "LOOT_SUPPLY", "label": "Wartungs-Kiste"},
                ],
            },
        ],
        [st_reak],
        [
            {"zoneId": "f0_hall", "floorIndex": 0, "rooms": ["reactor_hall"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.45, "runnerWeight": 0.55},
            {"zoneId": "f0_ctrl", "floorIndex": 0, "rooms": ["safety_control", "electrical_room"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.45, "runnerWeight": 0.55},
            {"zoneId": "f1_upper", "floorIndex": 1, "rooms": ["catwalk_gallery", "safety_control", "switchgear_room", "electrical_room", "workshop_parts"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.45, "runnerWeight": 0.55},
        ],
    )

    # -------------------------------------------------------------------------
    # 3. poi_leitstand (18x14m = 9x7, 3G: F0 / F1 / F2)
    #    SW airlock notch & NE corner notch; dog-leg 3G stairwell:
    #      F0->F1 along z=5 dir E: entry (1,5), run (2..4,5), top (5,5)
    #      F1->F2 along z=4 dir W: entry (5,4), run (4..2,4), top (1,4)
    #    Zero cell overlap on F1 between STAIR_VOID/TOP and STAIR_RUN/SOLID.
    # -------------------------------------------------------------------------
    p = pois["poi_leitstand"]
    t0, r0 = rect_grid(9, 7, "corridor")
    fill_room(r0, 2, 0, 5, 2, "security_airlock")
    fill_room(r0, 6, 0, 8, 2, "electrical_room")
    fill_room(r0, 0, 2, 1, 4, "guard_room")
    fill_room(r0, 7, 3, 8, 5, "office_archive")
    carve_outside(t0, r0, 0, 0, 1, 1)
    carve_outside(t0, r0, 8, 6, 8, 6)

    t1, r1 = rect_grid(9, 7, "corridor")
    fill_room(r1, 2, 0, 5, 3, "server_room")
    fill_room(r1, 6, 0, 8, 3, "electrical_room")
    fill_room(r1, 7, 4, 8, 5, "office_archive")
    carve_outside(t1, r1, 0, 0, 1, 1)
    carve_outside(t1, r1, 8, 6, 8, 6)

    t2, r2 = rect_grid(9, 7, "corridor")
    fill_room(r2, 2, 0, 8, 2, "control_room")
    fill_room(r2, 0, 2, 1, 2, "control_room")
    fill_room(r2, 6, 3, 8, 5, "safety_control")
    carve_outside(t2, r2, 0, 0, 1, 1)
    carve_outside(t2, r2, 8, 6, 8, 6)

    # Apply F0->F1 first; pre-mark F1 stair_f1_f2 run row as 'stairwell' so F0->F1 railings never hit it
    fill_room(r1, 2, 4, 5, 4, "stairwell")
    st_l01, rail_l1 = apply_stair(
        t0, r0, t1, r1,
        entry_cell=(1, 5),
        direction="E",
        corridor_room="corridor",
        stair_id="stair_f0_f1",
        from_floor=0,
        to_floor=1,
    )
    st_l12, rail_l2 = apply_stair(
        t1, r1, t2, r2,
        entry_cell=(5, 4),
        direction="W",
        corridor_room="corridor",
        stair_id="stair_f1_f2",
        from_floor=1,
        to_floor=2,
    )

    f0_ops = [
        {"x": 3, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Haupteingang Süd"},
        {"x": 2, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Schleuse SW"},
        {"x": 8, "z": 4, "dir": "E", "kind": "D_EXT", "label": "Notausgang Ost"},
        {"x": 6, "z": 6, "dir": "N", "kind": "D_EXT", "label": "Nord-Zugang"},
        {"x": 4, "z": 2, "dir": "N", "kind": "D_INT"},
        {"x": 6, "z": 2, "dir": "N", "kind": "D_INT"},
        {"x": 1, "z": 3, "dir": "E", "kind": "D_INT"},
        {"x": 7, "z": 4, "dir": "W", "kind": "D_INT"},
        {"x": 0, "z": 5, "dir": "E", "kind": "OPEN"},
        {"x": 1, "z": 6, "dir": "S", "kind": "OPEN"},
    ]
    _add_win_row(f0_ops, [(4, 0), (5, 0), (7, 0)], "S", "WIN")
    _add_win_row(f0_ops, [(0, 3), (0, 4)], "W", "WIN")
    _add_win_row(f0_ops, [(8, 1), (8, 2)], "E", "WIN_BOARDED")
    _add_win_row(f0_ops, [(2, 6), (3, 6), (4, 6)], "N", "WIN")

    f1_ops = list(rail_l1) + [
        {"x": 5, "z": 5, "dir": "S", "kind": "OPEN"},
        {"x": 2, "z": 3, "dir": "W", "kind": "D_INT"},
        {"x": 5, "z": 3, "dir": "E", "kind": "D_INT"},
        {"x": 6, "z": 3, "dir": "N", "kind": "D_INT"},
        {"x": 7, "z": 5, "dir": "W", "kind": "D_INT"},
    ]
    _add_win_row(f1_ops, [(3, 0), (4, 0), (7, 0)], "S", "WIN")
    _add_win_row(f1_ops, [(8, 1), (8, 2), (8, 4)], "E", "WIN")
    _add_win_row(f1_ops, [(0, 3), (0, 5)], "W", "WIN")
    _add_win_row(f1_ops, [(2, 6), (4, 6), (6, 6)], "N", "WIN")

    f2_ops = list(rail_l2) + [
        {"x": 1, "z": 2, "dir": "N", "kind": "OPEN"},
        {"x": 3, "z": 2, "dir": "N", "kind": "OPEN"},
        {"x": 4, "z": 2, "dir": "N", "kind": "OPEN"},
        {"x": 6, "z": 4, "dir": "W", "kind": "D_INT"},
        {"x": 7, "z": 3, "dir": "S", "kind": "D_INT"},
    ]
    _add_win_row(f2_ops, [(2, 0), (3, 0), (4, 0), (5, 0), (6, 0), (7, 0), (8, 0)], "S", "WIN_SHOP")
    _add_win_row(f2_ops, [(8, 1), (8, 2), (8, 3), (8, 4), (8, 5)], "E", "WIN_SHOP")
    _add_win_row(f2_ops, [(0, 2), (0, 3), (0, 4), (0, 5)], "W", "WIN_SHOP")
    _add_win_row(f2_ops, [(1, 6), (2, 6), (3, 6), (4, 6), (5, 6), (6, 6)], "N", "WIN_SHOP")

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Leitstand-Vorplatz (Süden)",
        {
            "groundExteriorMaterial": "Mat_Concrete",
            "upperExteriorMaterial": "Mat_Concrete",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorTile",
            "roofStyle": "flat_parapet",
            "roofMaterial": "Mat_Roof_BitumenFlat",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"downspouts": True, "beltCornice": True},
            "heroLandmark": "Leitstand_ControlGlass",
        },
        {
            "corridor": room_def("Flur", "corridor"),
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "security_airlock": room_def("Sicherheits-Schleuse", "security_airlock", "supply"),
            "guard_room": room_def("Wachraum", "guard_room", "supply"),
            "office_archive": room_def("Archiv", "office_archive", "supply"),
            "server_room": room_def("Serverraum", "server_room", "tech"),
            "electrical_room": room_def("Technik & USV", "electrical_room", "tech"),
            "control_room": room_def("Kontrollwarte", "control_room", "tech"),
            "safety_control": room_def("Not-Abschaltung", "safety_control", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Schleuse, Wachraum & Technik)",
                "tiles": t0, "roomGrid": r0, "openings": f0_ops,
                "anchors": [
                    {"x": 0, "z": 3, "kind": "LOOT_SUPPLY", "label": "Wach-Spind"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1.OG (Serverraum, USV & Archiv)",
                "tiles": t1, "roomGrid": r1, "openings": f1_ops,
                "anchors": [
                    {"x": 4, "z": 1, "kind": "LOOT_TECH", "label": "Server-Rack"},
                    {"x": 8, "z": 1, "kind": "LOOT_TECH", "label": "USV-Schrank"},
                ],
            },
            {
                "floorIndex": 2, "code": "F2", "label": "2.OG (Panorama-Kontrollwarte & Not-Aus)",
                "tiles": t2, "roomGrid": r2, "openings": f2_ops,
                "anchors": [
                    {"x": 8, "z": 4, "kind": "LOOT_TECH", "label": "Not-Abschalt-Pult"},
                ],
            },
        ],
        [st_l01, st_l12],
        [
            {"zoneId": "f0_sec", "floorIndex": 0, "rooms": ["security_airlock", "guard_room", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.48, "runnerWeight": 0.52},
            {"zoneId": "f1_tech", "floorIndex": 1, "rooms": ["server_room", "electrical_room", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.48, "runnerWeight": 0.52},
            {"zoneId": "f2_ctrl", "floorIndex": 2, "rooms": ["control_room", "safety_control", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.48, "runnerWeight": 0.52},
        ],
    )

    # -------------------------------------------------------------------------
    # 4. poi_werksfeuerwehr (22x14m = 11x7, 2G, [ANTIDOT])
    #    SE decon forecourt; 3 truck bays facing W, decon airlock & crew OG.
    # -------------------------------------------------------------------------
    p = pois["poi_werksfeuerwehr"]
    t0, r0 = rect_grid(11, 7, "corridor")
    fill_room(r0, 0, 0, 5, 4, "fire_truck_bay")
    fill_room(r0, 6, 0, 8, 2, "decon_airlock")
    fill_room(r0, 9, 2, 10, 4, "triage_supply")
    fill_room(r0, 0, 5, 3, 6, "locker_washroom")
    carve_outside(t0, r0, 9, 0, 10, 1)

    t1, r1 = rect_grid(11, 7, "corridor")
    fill_room(r1, 0, 0, 4, 4, "break_room")
    fill_room(r1, 5, 0, 8, 3, "office_archive")
    fill_room(r1, 9, 2, 10, 4, "triage_supply")
    fill_room(r1, 0, 5, 3, 6, "locker_washroom")
    carve_outside(t1, r1, 9, 0, 10, 1)

    st_fw, rail_fw = apply_stair(
        t0, r0, t1, r1,
        entry_cell=(6, 6),
        direction="E",
        corridor_room="corridor",
        stair_id="main_stair",
        from_floor=0,
        to_floor=1,
    )

    f0_ops = [
        {"x": 0, "z": 2, "dir": "W", "kind": "D_EXT", "label": "Löschtor West"},
        {"x": 7, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Dekon-Schleuse"},
        {"x": 10, "z": 5, "dir": "E", "kind": "D_EXT", "label": "Hof-Ausgang Ost"},
        {"x": 4, "z": 6, "dir": "N", "kind": "D_EXT", "label": "Nord-Tor"},
        {"x": 5, "z": 3, "dir": "E", "kind": "D_INT"},
        {"x": 4, "z": 4, "dir": "N", "kind": "D_INT"},
        {"x": 7, "z": 2, "dir": "N", "kind": "D_INT"},
        {"x": 9, "z": 3, "dir": "W", "kind": "D_INT"},
        {"x": 3, "z": 5, "dir": "E", "kind": "D_INT"},
        {"x": 5, "z": 6, "dir": "E", "kind": "OPEN"},
        {"x": 6, "z": 5, "dir": "N", "kind": "OPEN"},
    ]
    _add_win_row(f0_ops, [(0, 1), (0, 3)], "W", "WIN_SHOP")
    _add_win_row(f0_ops, [(1, 0), (3, 0), (4, 0)], "S", "WIN")
    _add_win_row(f0_ops, [(1, 6), (2, 6)], "N", "WIN")
    _add_win_row(f0_ops, [(10, 3), (10, 4)], "E", "WIN")

    f1_ops = list(rail_fw) + [
        {"x": 4, "z": 4, "dir": "N", "kind": "D_INT"},
        {"x": 7, "z": 3, "dir": "N", "kind": "D_INT"},
        {"x": 3, "z": 5, "dir": "E", "kind": "D_INT"},
        {"x": 9, "z": 4, "dir": "N", "kind": "D_INT"},
    ]
    _add_win_row(f1_ops, [(1, 0), (3, 0), (6, 0), (7, 0)], "S", "WIN")
    _add_win_row(f1_ops, [(0, 1), (0, 2), (0, 3)], "W", "WIN")
    _add_win_row(f1_ops, [(1, 6), (2, 6), (5, 6)], "N", "WIN")
    _add_win_row(f1_ops, [(10, 3), (10, 4)], "E", "WIN")

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "Feuerwehr-Zufahrt (Westen)",
        {
            "groundExteriorMaterial": "Mat_ClinkerBrick",
            "upperExteriorMaterial": "Mat_ClinkerBrick",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorConcrete",
            "roofStyle": "flat_parapet",
            "roofMaterial": "Mat_Roof_BitumenFlat",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"downspouts": True, "beltCornice": True},
            "heroLandmark": "Feuerwehr_RedTruckBays",
        },
        {
            "corridor": room_def("Flur", "corridor"),
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "fire_truck_bay": room_def("Löschfahrzeug-Halle", "fire_truck_bay", "supply"),
            "decon_airlock": room_def("Dekon-Schleuse", "decon_airlock", "med", antidote=True),
            "triage_supply": room_def("Ausrüstung", "triage_supply", "supply"),
            "locker_washroom": room_def("Umkleide & Dusche", "locker_washroom", "supply"),
            "break_room": room_def("Bereitschaftsraum", "break_room", "supply"),
            "office_archive": room_def("Einsatzplanung", "office_archive", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (3 Lösch-Hallen, Dekon & Ausrüstung)",
                "tiles": t0, "roomGrid": r0, "openings": f0_ops,
                "anchors": [
                    {"x": 8, "z": 1, "kind": "LOOT_MED", "label": "Dekon-Medikoffer"},
                    {"x": 10, "z": 2, "kind": "LOOT_SUPPLY", "label": "Schutzausrüstung"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1.OG (Bereitschaft, Planung & Reserve)",
                "tiles": t1, "roomGrid": r1, "openings": f1_ops,
                "anchors": [
                    {"x": 6, "z": 1, "kind": "LOOT_TECH", "label": "Einsatz-Funk"},
                    {"x": 1, "z": 2, "kind": "LOOT_SUPPLY", "label": "Mannschafts-Spind"},
                ],
            },
        ],
        [st_fw],
        [
            {"zoneId": "f0_bays", "floorIndex": 0, "rooms": ["fire_truck_bay", "decon_airlock", "triage_supply"], "minCount": 2, "maxCount": 3, "walkerWeight": 0.5, "runnerWeight": 0.5},
            {"zoneId": "f1_crew", "floorIndex": 1, "rooms": ["break_room", "office_archive", "corridor", "locker_washroom"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.5, "runnerWeight": 0.5},
        ],
    )

    # -------------------------------------------------------------------------
    # 5. poi_gefahrstoff_lager (22x12m = 11x6, 1G)
    # -------------------------------------------------------------------------
    p = pois["poi_gefahrstoff_lager"]
    t0, r0 = rect_grid(11, 6, "hazmat_hall")
    fill_room(r0, 7, 2, 10, 5, "chemical_storage")
    fill_room(r0, 7, 0, 10, 1, "loading_dock")
    carve_outside(t0, r0, 0, 4, 2, 5)

    f0_ops = [
        {"x": 4, "z": 5, "dir": "N", "kind": "D_EXT", "label": "Haupttor Nord"},
        {"x": 3, "z": 4, "dir": "W", "kind": "D_EXT", "label": "Laderampe NW"},
        {"x": 10, "z": 0, "dir": "E", "kind": "D_EXT", "label": "Versand Ost"},
        {"x": 6, "z": 3, "dir": "E", "kind": "D_INT"},
        {"x": 6, "z": 1, "dir": "E", "kind": "D_INT"},
        {"x": 9, "z": 1, "dir": "N", "kind": "D_INT"},
    ]
    _add_win_row(f0_ops, [(0, 1), (0, 2)], "W", "WIN")
    _add_win_row(f0_ops, [(2, 0), (4, 0), (5, 0)], "S", "WIN_BOARDED")
    _add_win_row(f0_ops, [(10, 3), (10, 4)], "E", "WIN")
    _add_win_row(f0_ops, [(8, 5), (9, 5)], "N", "WIN")

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "N", "Prozess- & Abfahrtstraße (Norden)",
        {
            "groundExteriorMaterial": "Mat_Concrete",
            "upperExteriorMaterial": "Mat_CorrugatedMetal",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorConcrete",
            "roofStyle": "industrial_flat",
            "roofMaterial": "Mat_Roof_BitumenFlat",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"downspouts": True},
            "heroLandmark": None,
        },
        {
            "hazmat_hall": room_def("Gefahrstoff-Halle", "hazmat_hall", "supply"),
            "chemical_storage": room_def("Chemikalien-Kammer", "chemical_storage", "med"),
            "loading_dock": room_def("Versand", "loading_dock", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Gefahrstoff-Halle, Chemikalien & Versand)",
                "tiles": t0, "roomGrid": r0, "openings": f0_ops,
                "anchors": [
                    {"x": 1, "z": 1, "kind": "LOOT_SUPPLY", "label": "IBC-Paletten"},
                    {"x": 9, "z": 4, "kind": "LOOT_MED", "label": "Reagenzien-Fass"},
                    {"x": 8, "z": 0, "kind": "LOOT_TECH", "label": "Versand-Scanner"},
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_hazmat", "floorIndex": 0, "rooms": ["hazmat_hall", "chemical_storage", "loading_dock"], "minCount": 2, "maxCount": 5, "walkerWeight": 0.5, "runnerWeight": 0.5},
        ],
    )

    # -------------------------------------------------------------------------
    # 6. poi_tank_pumpstation (16x10m = 8x5, 1G)
    # -------------------------------------------------------------------------
    p = pois["poi_tank_pumpstation"]
    t0, r0 = rect_grid(8, 5, "tank_pump_bay")
    fill_room(r0, 5, 2, 7, 4, "switchgear_room")
    fill_room(r0, 5, 0, 7, 1, "workshop_parts")
    carve_outside(t0, r0, 6, 4, 7, 4)

    f0_ops = [
        {"x": 2, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Haupteingang Süd"},
        {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Tankfeld-Zugang"},
        {"x": 7, "z": 3, "dir": "E", "kind": "D_EXT", "label": "Service Ost"},
        {"x": 4, "z": 2, "dir": "E", "kind": "D_INT"},
        {"x": 4, "z": 0, "dir": "E", "kind": "D_INT"},
        {"x": 6, "z": 1, "dir": "N", "kind": "D_INT"},
    ]
    _add_win_row(f0_ops, [(1, 4), (3, 4)], "N", "WIN")
    _add_win_row(f0_ops, [(0, 1)], "W", "WIN")
    _add_win_row(f0_ops, [(6, 0)], "S", "WIN_BOARDED")

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Tanklager-Umfahrung (Süden)",
        {
            "groundExteriorMaterial": "Mat_Concrete",
            "upperExteriorMaterial": "Mat_Concrete",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorConcrete",
            "roofStyle": "industrial_flat",
            "roofMaterial": "Mat_Roof_BitumenFlat",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"downspouts": True},
            "heroLandmark": "Tank_ManifoldBay",
        },
        {
            "tank_pump_bay": room_def("Tank-Pumpenhalle", "tank_pump_bay", "supply"),
            "switchgear_room": room_def("Schaltanlage", "switchgear_room", "tech"),
            "workshop_parts": room_def("Werkstatt-Nische", "workshop_parts", "supply"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Pumpenhalle, Schaltanlage & Werkstatt)",
                "tiles": t0, "roomGrid": r0, "openings": f0_ops,
                "anchors": [
                    {"x": 1, "z": 4, "kind": "LOOT_SUPPLY", "label": "Pumpen-Teile"},
                    {"x": 6, "z": 3, "kind": "LOOT_TECH", "label": "Steuer-Modul"},
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_pump", "floorIndex": 0, "rooms": ["tank_pump_bay", "switchgear_room", "workshop_parts"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # -------------------------------------------------------------------------
    # 7. poi_werkstor_sued (16x10m = 8x5, 1G)
    # -------------------------------------------------------------------------
    p = pois["poi_werkstor_sued"]
    t0, r0 = rect_grid(8, 5, "guard_room")
    fill_room(r0, 0, 0, 2, 4, "gatehouse_security")
    fill_room(r0, 3, 0, 5, 1, "armory")
    carve_outside(t0, r0, 6, 0, 7, 1)

    f0_ops = [
        {"x": 1, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Tor Süd"},
        {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Kontrolle West"},
        {"x": 7, "z": 3, "dir": "E", "kind": "D_EXT", "label": "Wach-Ausgang"},
        {"x": 2, "z": 3, "dir": "E", "kind": "D_INT"},
        {"x": 4, "z": 2, "dir": "S", "kind": "D_INT"},
    ]
    _add_win_row(f0_ops, [(0, 1), (0, 2)], "W", "WIN")
    _add_win_row(f0_ops, [(4, 4), (5, 4), (6, 4)], "N", "WIN")
    _add_win_row(f0_ops, [(6, 2), (7, 2)], "S", "WIN_SHOP")

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Werkstor Süd & B54-Zufahrt",
        {
            "groundExteriorMaterial": "Mat_Concrete",
            "upperExteriorMaterial": "Mat_Concrete",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorConcrete",
            "roofStyle": "flat_parapet",
            "roofMaterial": "Mat_Roof_BitumenFlat",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"downspouts": True},
            "heroLandmark": "Werkstor_SecurityCanopy",
        },
        {
            "gatehouse_security": room_def("Werkschutz-Schleuse", "gatehouse_security", "med"),
            "guard_room": room_def("Wachstube", "guard_room", "tech"),
            "armory": room_def("Waffenkammer", "armory", "supply"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Tor-Schleuse, Wachstube & Waffenkammer)",
                "tiles": t0, "roomGrid": r0, "openings": f0_ops,
                "anchors": [
                    {"x": 5, "z": 0, "kind": "LOOT_SUPPLY", "label": "Munitions-Kiste"},
                    {"x": 6, "z": 4, "kind": "LOOT_TECH", "label": "Schlüsselkarten"},
                    {"x": 0, "z": 1, "kind": "LOOT_MED", "label": "Wach-Sanikasten"},
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_gate", "floorIndex": 0, "rooms": ["gatehouse_security", "guard_room", "armory"], "minCount": 2, "maxCount": 5, "walkerWeight": 0.48, "runnerWeight": 0.52},
        ],
    )

    # -------------------------------------------------------------------------
    # 8. poi_kuehlwerk_no (16x12m = 8x6, 1G)
    # -------------------------------------------------------------------------
    p = pois["poi_kuehlwerk_no"]
    t0, r0 = rect_grid(8, 6, "cooling_plant")
    fill_room(r0, 4, 3, 7, 5, "hv_transformer")
    fill_room(r0, 4, 0, 5, 2, "switchgear_room")
    fill_room(r0, 6, 2, 7, 2, "switchgear_room")
    carve_outside(t0, r0, 6, 0, 7, 1)

    f0_ops = [
        {"x": 1, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Anlagen-Tor"},
        {"x": 7, "z": 4, "dir": "E", "kind": "D_EXT", "label": "Trafo-Tür Ost"},
        {"x": 2, "z": 5, "dir": "N", "kind": "D_EXT", "label": "Kühlhof Nord"},
        {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
        {"x": 3, "z": 4, "dir": "E", "kind": "D_INT"},
        {"x": 5, "z": 2, "dir": "N", "kind": "D_INT"},
    ]
    _add_win_row(f0_ops, [(0, 2), (0, 4)], "W", "WIN")
    _add_win_row(f0_ops, [(5, 5), (6, 5)], "N", "WIN")
    _add_win_row(f0_ops, [(2, 0), (5, 0)], "S", "WIN_BOARDED")

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Feuerwehr-Ring Nord (Süden)",
        {
            "groundExteriorMaterial": "Mat_Concrete",
            "upperExteriorMaterial": "Mat_CorrugatedMetal",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorConcrete",
            "roofStyle": "industrial_flat",
            "roofMaterial": "Mat_Roof_BitumenFlat",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"downspouts": True},
            "heroLandmark": "Kuehlwerk_CoolingFans",
        },
        {
            "cooling_plant": room_def("Kühl-Anlagenhalle", "cooling_plant", "supply"),
            "hv_transformer": room_def("Hochspannungs-Trafo", "hv_transformer", "tech"),
            "switchgear_room": room_def("Schaltwarte", "switchgear_room", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Kühlhalle, Trafo & Schaltwarte)",
                "tiles": t0, "roomGrid": r0, "openings": f0_ops,
                "anchors": [
                    {"x": 6, "z": 5, "kind": "LOOT_TECH", "label": "Trafo-Ersatzteile"},
                    {"x": 0, "z": 3, "kind": "LOOT_SUPPLY", "label": "Kühl-Werkzeug"},
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_cool", "floorIndex": 0, "rooms": ["cooling_plant", "hv_transformer", "switchgear_room"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # -------------------------------------------------------------------------
    # 9. poi_b54_rastposten (14x10m = 7x5, 1G)
    # -------------------------------------------------------------------------
    p = pois["poi_b54_rastposten"]
    t0, r0 = rect_grid(7, 5, "roadside_post")
    fill_room(r0, 4, 0, 6, 2, "armory")
    fill_room(r0, 4, 3, 6, 4, "radio_room")
    carve_outside(t0, r0, 0, 0, 1, 1)

    f0_ops = [
        {"x": 2, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Abfahrt Süd"},
        {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Hof-Zugang"},
        {"x": 6, "z": 4, "dir": "E", "kind": "D_EXT", "label": "B54-Posten Ost"},
        {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
        {"x": 3, "z": 3, "dir": "E", "kind": "D_INT"},
        {"x": 5, "z": 2, "dir": "N", "kind": "D_INT"},
    ]
    _add_win_row(f0_ops, [(1, 4), (2, 4)], "N", "WIN")
    _add_win_row(f0_ops, [(6, 1)], "E", "WIN_BOARDED")
    _add_win_row(f0_ops, [(5, 0)], "S", "WIN_BROKEN")

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "B54-Sperrposten-Hof (Westen)",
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
            "roadside_post": room_def("Militär-Posten", "roadside_post", "med"),
            "armory": room_def("Waffenkammer", "armory", "supply"),
            "radio_room": room_def("Funkraum", "radio_room", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Militär-Posten, Waffenkammer & Funk)",
                "tiles": t0, "roomGrid": r0, "openings": f0_ops,
                "anchors": [
                    {"x": 6, "z": 0, "kind": "LOOT_SUPPLY", "label": "Militär-Munition"},
                    {"x": 5, "z": 4, "kind": "LOOT_TECH", "label": "B54-Funkgerät"},
                    {"x": 1, "z": 4, "kind": "LOOT_MED", "label": "Feldsanitäts-Set"},
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_post", "floorIndex": 0, "rooms": ["roadside_post", "armory", "radio_room"], "minCount": 2, "maxCount": 5, "walkerWeight": 0.48, "runnerWeight": 0.52},
        ],
    )

    # -------------------------------------------------------------------------
    # 10. poi_lkw_waage (14x10m = 7x5, 1G)
    # -------------------------------------------------------------------------
    p = pois["poi_lkw_waage"]
    t0, r0 = rect_grid(7, 5, "loading_dock")
    fill_room(r0, 3, 2, 6, 4, "weighbridge_office")
    fill_room(r0, 3, 0, 4, 1, "break_room")
    carve_outside(t0, r0, 5, 0, 6, 1)

    f0_ops = [
        {"x": 6, "z": 3, "dir": "E", "kind": "D_EXT", "label": "Wiege-Eingang"},
        {"x": 1, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Laderampe Süd"},
        {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "West-Tor"},
        {"x": 2, "z": 3, "dir": "E", "kind": "D_INT"},
        {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
        {"x": 4, "z": 1, "dir": "N", "kind": "D_INT"},
    ]
    _add_win_row(f0_ops, [(3, 4), (4, 4)], "N", "WIN")
    _add_win_row(f0_ops, [(5, 2), (6, 2)], "S", "WIN_SHOP")
    _add_win_row(f0_ops, [(0, 1), (0, 2)], "W", "WIN")

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "E", "Anlieferungs-Straße West (Osten)",
        {
            "groundExteriorMaterial": "Mat_Concrete",
            "upperExteriorMaterial": "Mat_Concrete",
            "interiorWallMaterial": "Mat_Interior_WallPlaster",
            "floorMaterial": "Mat_Interior_FloorTile",
            "roofStyle": "flat_parapet",
            "roofMaterial": "Mat_Roof_BitumenFlat",
            "windowFrameMaterial": "Mat_MetalDark",
            "facadeAccents": {"downspouts": True},
            "heroLandmark": None,
        },
        {
            "weighbridge_office": room_def("Wiege-Büro", "weighbridge_office", "tech"),
            "loading_dock": room_def("Lagerhalle", "loading_dock", "supply"),
            "break_room": room_def("Pausenraum", "break_room", "supply"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Wiege-Büro, Lagerhalle & Pause)",
                "tiles": t0, "roomGrid": r0, "openings": f0_ops,
                "anchors": [
                    {"x": 5, "z": 4, "kind": "LOOT_TECH", "label": "Waagen-Terminal"},
                    {"x": 0, "z": 1, "kind": "LOOT_SUPPLY", "label": "Fracht-Paletten"},
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_waage", "floorIndex": 0, "rooms": ["weighbridge_office", "loading_dock", "break_room"], "minCount": 1, "maxCount": 4, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    return out


def define_archetypes() -> list[tuple[str, dict]]:
    archetypes: list[tuple[str, dict]] = []

    # 1. arch_chemie_modul (12x8m = 6x4, 1G)
    t0, r0 = rect_grid(6, 4, "chem_module")
    fill_room(r0, 1, 0, 3, 1, "cleanroom_airlock")
    fill_room(r0, 4, 0, 5, 3, "chemical_storage")
    carve_outside(t0, r0, 0, 0, 0, 1)
    ops = [
        {"x": 2, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Schleuse Süd"},
        {"x": 5, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Technik Ost"},
        {"x": 2, "z": 1, "dir": "N", "kind": "D_INT"},
        {"x": 3, "z": 3, "dir": "E", "kind": "D_INT"},
        {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
        {"x": 1, "z": 3, "dir": "N", "kind": "WIN"},
    ]
    archetypes.append((
        "building_archetype_chemie_modul.json",
        make_archetype(
            "building_archetype_chemie_modul",
            "arch_chemie_modul",
            "Chemie-Modulbau",
            "industrial_archetype",
            6, 4, "S", "Werksgelände (Süden)",
            {
                "groundExteriorMaterial": "Mat_Concrete",
                "upperExteriorMaterial": "Mat_CorrugatedMetal",
                "interiorWallMaterial": "Mat_Interior_WallSage",
                "floorMaterial": "Mat_Interior_FloorTile",
                "roofStyle": "industrial_flat",
                "roofMaterial": "Mat_Roof_BitumenFlat",
                "windowFrameMaterial": "Mat_MetalDark",
                "facadeAccents": {"downspouts": True},
                "heroLandmark": None,
            },
            {
                "chem_module": room_def("Chemie-Labor", "chem_module", "med"),
                "cleanroom_airlock": room_def("Schleuse", "cleanroom_airlock", "supply"),
                "chemical_storage": room_def("Technik-Kammer", "chemical_storage", "tech"),
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Chemie-Labor, Schleuse & Technik)",
                "tiles": t0, "roomGrid": r0, "openings": ops,
                "anchors": [
                    {"x": 0, "z": 3, "kind": "LOOT_MED", "label": "Labor-Schrank", "householdLoot": True},
                    {"x": 5, "z": 0, "kind": "LOOT_TECH", "label": "Mess-Koffer", "householdLoot": True},
                ],
            }],
            [],
            0, 2, 0.28,
            [{"zoneId": "f0_mod", "floorIndex": 0, "rooms": ["chem_module", "chemical_storage"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.5, "runnerWeight": 0.5}],
        ),
    ))

    # 2. arch_trafo_bunker (10x8m = 5x4, 1G)
    t0, r0 = rect_grid(5, 4, "hv_transformer")
    fill_room(r0, 3, 0, 4, 3, "switchgear_room")
    carve_outside(t0, r0, 4, 3, 4, 3)
    ops = [
        {"x": 1, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Trafo-Tor"},
        {"x": 4, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Schaltraum Ost"},
        {"x": 2, "z": 2, "dir": "E", "kind": "D_INT"},
        {"x": 0, "z": 2, "dir": "W", "kind": "WIN_BOARDED"},
        {"x": 1, "z": 3, "dir": "N", "kind": "WIN"},
    ]
    archetypes.append((
        "building_archetype_trafo_bunker.json",
        make_archetype(
            "building_archetype_trafo_bunker",
            "arch_trafo_bunker",
            "Trafo-Bunker",
            "utility_archetype",
            5, 4, "S", "Werksgelände (Süden)",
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
                "hv_transformer": room_def("Traforaum", "hv_transformer", "supply"),
                "switchgear_room": room_def("Schaltanlage", "switchgear_room", "tech"),
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Traforaum & Schaltanlage)",
                "tiles": t0, "roomGrid": r0, "openings": ops,
                "anchors": [
                    {"x": 4, "z": 0, "kind": "LOOT_TECH", "label": "Schalt-Ersatzteile", "householdLoot": True},
                ],
            }],
            [],
            0, 1, 0.20,
            [{"zoneId": "f0_trafo", "floorIndex": 0, "rooms": ["hv_transformer", "switchgear_room"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.6, "runnerWeight": 0.4}],
        ),
    ))

    # 3. arch_werks_halle_klein (12x8m = 6x4, 1G)
    t0, r0 = rect_grid(6, 4, "workshop_bay")
    fill_room(r0, 4, 0, 5, 3, "workshop_parts")
    carve_outside(t0, r0, 0, 0, 1, 0)
    ops = [
        {"x": 1, "z": 1, "dir": "S", "kind": "D_EXT", "label": "Tor SW"},
        {"x": 5, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Lager-Tür Ost"},
        {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
        {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
        {"x": 2, "z": 3, "dir": "N", "kind": "WIN"},
    ]
    archetypes.append((
        "building_archetype_werks_halle_klein.json",
        make_archetype(
            "building_archetype_werks_halle_klein",
            "arch_werks_halle_klein",
            "Werkshalle Klein",
            "industrial_archetype",
            6, 4, "S", "Werksgelände (Süden)",
            {
                "groundExteriorMaterial": "Mat_Concrete",
                "upperExteriorMaterial": "Mat_CorrugatedMetal",
                "interiorWallMaterial": "Mat_Interior_WallPlaster",
                "floorMaterial": "Mat_Interior_FloorConcrete",
                "roofStyle": "industrial_shed",
                "roofMaterial": "Mat_Roof_BitumenFlat",
                "windowFrameMaterial": "Mat_MetalDark",
                "facadeAccents": {"downspouts": True},
                "heroLandmark": None,
            },
            {
                "workshop_bay": room_def("Werkstatthalle", "workshop_bay", "supply"),
                "workshop_parts": room_def("Teilelager", "workshop_parts", "tech"),
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Werkstatthalle & Teilelager)",
                "tiles": t0, "roomGrid": r0, "openings": ops,
                "anchors": [
                    {"x": 0, "z": 3, "kind": "LOOT_SUPPLY", "label": "Werkbank", "householdLoot": True},
                    {"x": 5, "z": 0, "kind": "LOOT_TECH", "label": "Teile-Regal", "householdLoot": True},
                ],
            }],
            [],
            0, 2, 0.26,
            [{"zoneId": "f0_wk", "floorIndex": 0, "rooms": ["workshop_bay", "workshop_parts"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45}],
        ),
    ))

    # 4. arch_werks_halle_mittel (14x10m = 7x5, 1G)
    t0, r0 = rect_grid(7, 5, "workshop_bay")
    fill_room(r0, 4, 0, 6, 1, "oil_parts")
    fill_room(r0, 4, 2, 6, 4, "workshop_office")
    carve_outside(t0, r0, 0, 4, 1, 4)
    ops = [
        {"x": 1, "z": 3, "dir": "N", "kind": "D_EXT", "label": "Laderampe NW"},
        {"x": 1, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Hallentor Süd"},
        {"x": 6, "z": 3, "dir": "E", "kind": "D_EXT", "label": "Büro-Tür Ost"},
        {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
        {"x": 3, "z": 3, "dir": "E", "kind": "D_INT"},
        {"x": 5, "z": 1, "dir": "N", "kind": "D_INT"},
        {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
        {"x": 5, "z": 4, "dir": "N", "kind": "WIN"},
        {"x": 6, "z": 1, "dir": "E", "kind": "WIN_BOARDED"},
    ]
    archetypes.append((
        "building_archetype_werks_halle_mittel.json",
        make_archetype(
            "building_archetype_werks_halle_mittel",
            "arch_werks_halle_mittel",
            "Werkshalle Mittel",
            "industrial_archetype",
            7, 5, "S", "Werksgelände (Süden)",
            {
                "groundExteriorMaterial": "Mat_Concrete",
                "upperExteriorMaterial": "Mat_CorrugatedMetal",
                "interiorWallMaterial": "Mat_Interior_WallPlaster",
                "floorMaterial": "Mat_Interior_FloorConcrete",
                "roofStyle": "industrial_flat",
                "roofMaterial": "Mat_Roof_BitumenFlat",
                "windowFrameMaterial": "Mat_MetalDark",
                "facadeAccents": {"downspouts": True, "beltCornice": True},
                "heroLandmark": None,
            },
            {
                "workshop_bay": room_def("Montagehalle", "workshop_bay", "supply"),
                "oil_parts": room_def("Öl-Kammer", "oil_parts", "supply"),
                "workshop_office": room_def("Meister-Büro", "workshop_office", "tech"),
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Montagehalle, Öl-Kammer & Büro)",
                "tiles": t0, "roomGrid": r0, "openings": ops,
                "anchors": [
                    {"x": 6, "z": 0, "kind": "LOOT_SUPPLY", "label": "Öl-Kanister", "householdLoot": True},
                    {"x": 5, "z": 4, "kind": "LOOT_TECH", "label": "Meister-Pult", "householdLoot": True},
                ],
            }],
            [],
            0, 2, 0.30,
            [{"zoneId": "f0_wm", "floorIndex": 0, "rooms": ["workshop_bay", "oil_parts", "workshop_office"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.5, "runnerWeight": 0.5}],
        ),
    ))

    return archetypes
