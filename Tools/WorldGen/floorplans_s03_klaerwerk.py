"""
ZSE WorldGen — Sektor 03: Klärwerk & Kleingärten (Pipeline v4)
Exports:
  - build_pois(world: dict, meta: dict) -> dict[str, dict]  (10 POIs)
  - define_archetypes() -> list[tuple[str, dict]]           (2 new Sector-03 archetypes)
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


def _style(
    ground: str,
    upper: str,
    interior_wall: str,
    floor_mat: str,
    roof_style: str,
    roof_mat: str,
    window_frame: str,
    hero_landmark: str | None = None,
    accents: dict | None = None,
) -> dict:
    return {
        "groundExteriorMaterial": ground,
        "upperExteriorMaterial": upper,
        "interiorWallMaterial": interior_wall,
        "floorMaterial": floor_mat,
        "roofStyle": roof_style,
        "roofMaterial": roof_mat,
        "windowFrameMaterial": window_frame,
        "facadeAccents": accents or {"gutters": True, "downspouts": True},
        "heroLandmark": hero_landmark,
    }


def _op(x: int, z: int, dr: str, kind: str, label: str | None = None) -> dict:
    d = {"x": int(x), "z": int(z), "dir": dr, "kind": kind}
    if label:
        d["label"] = label
    return d


def _anc(x: int, z: int, kind: str, label: str, household: bool = False) -> dict:
    d = {"x": int(x), "z": int(z), "kind": kind, "label": label}
    if household:
        d["householdLoot"] = True
    return d


def build_pois(world: dict, meta: dict) -> dict[str, dict]:
    pois = {p["id"]: p for p in world["pois"]}
    pads = {k: float(v["padElevationMeters"]) for k, v in meta["pois"].items()}
    sid = world["sectorId"]
    out: dict[str, dict] = {}

    # ------------------------------------------------------------------
    # 1. poi_klaerwerk_labor (10x7 = 20x14m, 2G, [ANTIDOT])
    # ------------------------------------------------------------------
    p = pois["poi_klaerwerk_labor"]
    t0, r0 = rect_grid(10, 7, "corridor")
    fill_room(r0, 0, 0, 2, 1, "locker_washroom")
    fill_room(r0, 1, 2, 3, 4, "entry_hall")
    fill_room(r0, 0, 5, 3, 6, "chemical_storage")
    fill_room(r0, 4, 2, 9, 6, "water_lab")
    carve_outside(t0, r0, 0, 2, 0, 4)

    t1, r1 = rect_grid(10, 7, "corridor")
    fill_room(r1, 0, 0, 3, 1, "office_archive")
    fill_room(r1, 0, 5, 3, 6, "radio_room")
    fill_room(r1, 4, 2, 9, 6, "control_room")
    carve_outside(t1, r1, 0, 2, 0, 4)

    st, rl = apply_stair(t0, r0, t1, r1, (5, 0), "E", "corridor", stair_id="main_stair")
    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "Uferstraße / Betriebseinfahrt (Westen)",
        _style(
            "Mat_Concrete", "Mat_Concrete", "Mat_Interior_WallPlaster", "Mat_Interior_FloorTile",
            "industrial_flat", "Mat_Roof_BitumenFlat", "Mat_MetalDark",
            hero_landmark=p.get("heroLandmark"),
            accents={"gutters": True, "downspouts": True, "entranceCanopy": True},
        ),
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur", "corridor"),
            "entry_hall": room_def("Empfang", "entry_hall"),
            "locker_washroom": room_def("Umkleide & Bad", "locker_washroom"),
            "chemical_storage": room_def("Chemikalienlager", "chemical_storage", "supply"),
            "water_lab": room_def("Wasser-Labor", "water_lab", "med", antidote=True),
            "control_room": room_def("Leitwarte", "control_room", "tech"),
            "office_archive": room_def("Büro & Archiv", "office_archive", "supply"),
            "radio_room": room_def("Mess- & Funkraum", "radio_room", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Eingangs-Nische, Labor, Chemikalien & Umkleide)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    _op(1, 3, "W", "D_EXT", "Haupteingang"),
                    _op(1, 6, "N", "D_EXT", "Chemikalien-Tor"),
                    _op(9, 1, "E", "D_EXT", "Becken-Ausgang"),
                    _op(4, 0, "S", "D_EXT", "Süd-Ausgang"),
                    _op(0, 0, "W", "WIN"),
                    _op(1, 0, "S", "WIN"),
                    _op(0, 1, "W", "WIN"),
                    _op(0, 1, "N", "WIN"),
                    _op(0, 5, "W", "WIN"),
                    _op(0, 5, "S", "WIN"),
                    _op(3, 6, "N", "WIN_BOARDED"),
                    _op(5, 6, "N", "WIN"),
                    _op(7, 6, "N", "WIN_BROKEN"),
                    _op(9, 5, "E", "WIN_SHOP"),
                    _op(9, 3, "E", "WIN_SHOP"),
                    _op(1, 2, "W", "WIN"),
                    _op(1, 4, "W", "WIN"),
                    _op(2, 1, "E", "D_INT"),
                    _op(3, 2, "S", "D_INT"),
                    _op(3, 3, "E", "D_INT"),
                    _op(2, 4, "N", "D_INT"),
                    _op(4, 1, "N", "D_INT"),
                    _op(3, 5, "E", "D_INT"),
                    _op(4, 0, "E", "OPEN"),
                    _op(5, 1, "S", "OPEN"),
                ],
                "anchors": [
                    _anc(9, 5, "LOOT_MED", "Antidot-Kühlschrank Labor"),
                    _anc(0, 6, "LOOT_SUPPLY", "Chemikalien-Schrank"),
                ],
            },
            {
                "floorIndex": 1, "code": "F1",
                "label": "OG (Leitwarte, Büro/Archiv & Messraum)",
                "tiles": t1, "roomGrid": r1,
                "openings": rl + [
                    _op(0, 0, "W", "WIN"),
                    _op(2, 0, "S", "WIN"),
                    _op(0, 1, "N", "WIN"),
                    _op(0, 5, "W", "WIN"),
                    _op(1, 6, "N", "WIN"),
                    _op(3, 6, "N", "WIN"),
                    _op(5, 6, "N", "WIN_SHOP"),
                    _op(7, 6, "N", "WIN_SHOP"),
                    _op(9, 6, "E", "WIN_SHOP"),
                    _op(9, 5, "E", "WIN_SHOP"),
                    _op(9, 4, "E", "WIN_SHOP"),
                    _op(9, 3, "E", "WIN_SHOP"),
                    _op(9, 2, "E", "WIN_SHOP"),
                    _op(1, 3, "W", "WIN"),
                    _op(3, 1, "E", "D_INT"),
                    _op(3, 2, "E", "D_INT"),
                    _op(5, 1, "N", "D_INT"),
                    _op(3, 4, "N", "D_INT"),
                    _op(3, 6, "E", "D_INT"),
                ],
                "anchors": [
                    _anc(9, 5, "LOOT_TECH", "Leitwarten-Terminals"),
                    _anc(0, 0, "LOOT_SUPPLY", "Archiv-Aktenschrank"),
                ],
            },
        ],
        [st],
        [
            {"zoneId": "f0_lab", "floorIndex": 0, "rooms": ["water_lab", "chemical_storage", "entry_hall", "corridor"], "minCount": 2, "maxCount": 3, "walkerWeight": 0.55, "runnerWeight": 0.45},
            {"zoneId": "f1_control", "floorIndex": 1, "rooms": ["control_room", "office_archive", "radio_room", "corridor"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # ------------------------------------------------------------------
    # 2. poi_pumpwerk_rechen (9x6 = 18x12m, 2G)
    # ------------------------------------------------------------------
    p = pois["poi_pumpwerk_rechen"]
    t0, r0 = rect_grid(9, 6, "pump_hall")
    fill_room(r0, 0, 2, 2, 5, "switchgear_room")
    fill_room(r0, 6, 0, 8, 1, "storage_alcove")
    carve_outside(t0, r0, 0, 0, 1, 1)

    t1, r1 = rect_grid(9, 6, "pipe_gallery")
    fill_room(r1, 0, 2, 2, 5, "office_archive")
    carve_outside(t1, r1, 0, 0, 1, 1)

    st, rl = apply_stair(t0, r0, t1, r1, (4, 5), "E", "pipe_gallery", stair_id="main_stair")
    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "Klärbecken-Wartungssteg (Westen)",
        _style(
            "Mat_CorrugatedMetal", "Mat_CorrugatedMetal", "Mat_Interior_WallPlaster", "Mat_Interior_FloorConcrete",
            "industrial_shed", "Mat_CorrugatedMetal", "Mat_MetalDark",
            hero_landmark=p.get("heroLandmark"),
            accents={"gutters": True, "downspouts": True},
        ),
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "pump_hall": room_def("Pumpenhalle", "pump_hall", "supply"),
            "switchgear_room": room_def("Schaltanlage", "switchgear_room", "tech"),
            "storage_alcove": room_def("Rohrkeller-Nische", "storage_alcove", "supply"),
            "pipe_gallery": room_def("Wartungs-Galerie", "pipe_gallery", "supply"),
            "office_archive": room_def("Leitstand-Büro", "office_archive", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Rohrbucht, Pumpenhalle, Schaltanlage & Rohrkeller)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    _op(2, 1, "W", "D_EXT", "Rohrbucht-Zugang"),
                    _op(4, 0, "S", "D_EXT", "Südtor Pumpenhalle"),
                    _op(8, 3, "E", "D_EXT", "Osttor Betriebsring"),
                    _op(2, 5, "N", "D_EXT", "Schaltanlagen-Tür"),
                    _op(0, 3, "W", "WIN"),
                    _op(0, 5, "N", "WIN"),
                    _op(1, 2, "S", "WIN"),
                    _op(6, 0, "S", "WIN_BOARDED"),
                    _op(8, 1, "E", "WIN"),
                    _op(8, 2, "E", "WIN"),
                    _op(8, 4, "E", "WIN_BROKEN"),
                    _op(2, 3, "E", "D_INT"),
                    _op(6, 1, "N", "D_INT"),
                    _op(3, 5, "E", "OPEN"),
                    _op(4, 4, "N", "OPEN"),
                ],
                "anchors": [
                    _anc(0, 2, "LOOT_TECH", "Schaltschrank-Relais"),
                    _anc(8, 0, "LOOT_SUPPLY", "Ersatzteil-Kiste Rohrkeller"),
                ],
            },
            {
                "floorIndex": 1, "code": "F1",
                "label": "OG (Wartungs-Galerie & Leitstand-Büro)",
                "tiles": t1, "roomGrid": r1,
                "openings": rl + [
                    _op(0, 3, "W", "WIN"),
                    _op(0, 4, "W", "WIN"),
                    _op(1, 5, "N", "WIN"),
                    _op(3, 0, "S", "WIN_SHOP"),
                    _op(5, 0, "S", "WIN_SHOP"),
                    _op(7, 0, "S", "WIN"),
                    _op(8, 2, "E", "WIN"),
                    _op(8, 4, "E", "WIN"),
                    _op(2, 3, "E", "D_INT"),
                    _op(2, 5, "E", "D_INT"),
                ],
                "anchors": [
                    _anc(0, 5, "LOOT_TECH", "Leitstand-Konsole"),
                    _anc(8, 0, "LOOT_SUPPLY", "Wartungs-Werkzeug"),
                ],
            },
        ],
        [st],
        [
            {"zoneId": "f0_pumps", "floorIndex": 0, "rooms": ["pump_hall", "switchgear_room", "storage_alcove"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.55, "runnerWeight": 0.45},
            {"zoneId": "f1_gallery", "floorIndex": 1, "rooms": ["pipe_gallery", "office_archive"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # ------------------------------------------------------------------
    # 3. poi_schleusenhaus (8x6 = 16x12m, 2G)
    # ------------------------------------------------------------------
    p = pois["poi_schleusenhaus"]
    t0, r0 = rect_grid(8, 6, "guard_room")
    fill_room(r0, 0, 1, 1, 5, "sluice_control")
    fill_room(r0, 2, 3, 3, 5, "sluice_control")
    fill_room(r0, 4, 3, 7, 5, "armory")
    carve_outside(t0, r0, 0, 0, 1, 0)

    t1, r1 = rect_grid(8, 6, "observation_deck")
    fill_room(r1, 0, 3, 2, 5, "radio_room")
    carve_outside(t1, r1, 0, 0, 1, 0)

    st, rl = apply_stair(t0, r0, t1, r1, (7, 0), "N", "observation_deck", stair_id="main_stair")
    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Schleusenstraße / Brücke (Süden)",
        _style(
            "Mat_Concrete", "Mat_Concrete", "Mat_Interior_WallPlaster", "Mat_Interior_FloorConcrete",
            "flat_parapet", "Mat_Roof_BitumenFlat", "Mat_MetalDark",
            hero_landmark=p.get("heroLandmark"),
            accents={"gutters": True, "downspouts": True, "entranceCanopy": True},
        ),
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "sluice_control": room_def("Brücken-Kontrolle", "sluice_control", "tech"),
            "guard_room": room_def("Wachstube", "guard_room", "supply"),
            "armory": room_def("Waffenkammer", "armory", "supply"),
            "observation_deck": room_def("Aussichtsetage", "observation_deck", "supply"),
            "radio_room": room_def("Funkraum", "radio_room", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Brücken-Kontrolle, Wachstube & Waffenkammer)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    _op(2, 0, "W", "D_EXT", "Brücken-Posten"),
                    _op(4, 0, "S", "D_EXT", "Südtor Vorplatz"),
                    _op(2, 5, "N", "D_EXT", "Nord-Ausgang"),
                    _op(0, 2, "W", "WIN"),
                    _op(0, 4, "W", "WIN"),
                    _op(0, 5, "N", "WIN"),
                    _op(6, 0, "S", "WIN"),
                    _op(5, 5, "N", "WIN_BOARDED"),
                    _op(7, 5, "E", "WIN_BOARDED"),
                    _op(2, 2, "N", "D_INT"),
                    _op(2, 1, "W", "D_INT"),
                    _op(3, 4, "E", "D_INT"),
                    _op(5, 2, "N", "D_INT"),
                    _op(6, 0, "E", "OPEN"),
                ],
                "anchors": [
                    _anc(6, 5, "LOOT_SUPPLY", "Munitionskiste Waffenkammer"),
                    _anc(0, 5, "LOOT_TECH", "Schleusen-Schaltpult"),
                ],
            },
            {
                "floorIndex": 1, "code": "F1",
                "label": "OG (Aussichtsetage mit Rundum-Fenstern & Funkraum)",
                "tiles": t1, "roomGrid": r1,
                "openings": rl + [
                    _op(0, 1, "W", "WIN_SHOP"),
                    _op(0, 2, "W", "WIN_SHOP"),
                    _op(1, 1, "S", "WIN_SHOP"),
                    _op(2, 0, "S", "WIN_SHOP"),
                    _op(4, 0, "S", "WIN_SHOP"),
                    _op(6, 0, "S", "WIN_SHOP"),
                    _op(3, 5, "N", "WIN_SHOP"),
                    _op(5, 5, "N", "WIN_SHOP"),
                    _op(6, 5, "N", "WIN_SHOP"),
                    _op(7, 5, "E", "WIN_SHOP"),
                    _op(0, 4, "W", "WIN"),
                    _op(1, 5, "N", "WIN"),
                    _op(2, 3, "E", "D_INT"),
                    _op(1, 3, "S", "D_INT"),
                ],
                "anchors": [
                    _anc(0, 5, "LOOT_TECH", "Funkgerät-Station"),
                ],
            },
        ],
        [st],
        [
            {"zoneId": "f0_guard", "floorIndex": 0, "rooms": ["guard_room", "sluice_control", "armory"], "minCount": 2, "maxCount": 3, "walkerWeight": 0.55, "runnerWeight": 0.45},
            {"zoneId": "f1_obs", "floorIndex": 1, "rooms": ["observation_deck", "radio_room"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # ------------------------------------------------------------------
    # 4. poi_vereinsheim_triage (8x6 = 16x12m, 1G, [ANTIDOT])
    # ------------------------------------------------------------------
    p = pois["poi_vereinsheim_triage"]
    t0, r0 = rect_grid(8, 6, "tavern_hall")
    fill_room(r0, 0, 4, 2, 5, "kitchen")
    fill_room(r0, 3, 4, 4, 5, "pantry")
    fill_room(r0, 5, 0, 7, 5, "triage_ward")
    carve_outside(t0, r0, 1, 0, 4, 0)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Vereinsplatz & Sanitäts-Parkplatz (Süden)",
        _style(
            "Mat_Plaster_WarmSand", "Mat_WoodWeathered", "Mat_Interior_WallWarm", "Mat_Interior_WoodFloor",
            "gable_terracotta", "Mat_RoofTiles_Terracotta", "Mat_Trim_WarmWood",
            hero_landmark=p.get("heroLandmark"),
            accents={"chimney": True, "gutters": True, "downspouts": True, "entranceCanopy": True},
        ),
        {
            "tavern_hall": room_def("Schankraum", "tavern_hall", "supply"),
            "kitchen": room_def("Küche", "kitchen", "supply"),
            "pantry": room_def("Vorratskammer", "pantry", "supply"),
            "triage_ward": room_def("Sanitätsraum", "triage_ward", "med", antidote=True),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Veranda, Schankraum, Küche, Vorrat & Sanität)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    _op(2, 1, "S", "D_EXT", "Haupteingang Veranda"),
                    _op(6, 0, "S", "D_EXT", "Sanitäts-Zugang"),
                    _op(7, 3, "E", "D_EXT", "RTW-Zufahrt Ost"),
                    _op(0, 5, "N", "D_EXT", "Küchen-Hintertür"),
                    _op(0, 1, "W", "WIN"),
                    _op(0, 2, "W", "WIN"),
                    _op(3, 1, "S", "WIN_SHOP"),
                    _op(4, 1, "S", "WIN_SHOP"),
                    _op(1, 5, "N", "WIN"),
                    _op(4, 5, "N", "WIN"),
                    _op(6, 5, "N", "WIN"),
                    _op(7, 1, "E", "WIN"),
                    _op(7, 5, "E", "WIN_BROKEN"),
                    _op(1, 3, "N", "D_INT"),
                    _op(2, 5, "E", "D_INT"),
                    _op(4, 2, "E", "D_INT"),
                    _op(4, 4, "E", "D_INT"),
                ],
                "anchors": [
                    _anc(7, 5, "LOOT_MED", "Antidot-Depot Sanität"),
                    _anc(3, 4, "LOOT_SUPPLY", "Vereins-Vorräte"),
                    _anc(0, 0, "LOOT_SUPPLY", "Schankraum-Konserven"),
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_hall", "floorIndex": 0, "rooms": ["tavern_hall", "kitchen", "pantry"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.60, "runnerWeight": 0.40},
            {"zoneId": "f0_triage", "floorIndex": 0, "rooms": ["triage_ward"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.60, "runnerWeight": 0.40},
        ],
    )

    # ------------------------------------------------------------------
    # 5. poi_schlammhalle (9x5 = 18x10m, 1G)
    # ------------------------------------------------------------------
    p = pois["poi_schlammhalle"]
    t0, r0 = rect_grid(9, 5, "sludge_bay")
    fill_room(r0, 5, 2, 8, 4, "chemical_storage")
    fill_room(r0, 5, 0, 8, 1, "workshop_parts")
    carve_outside(t0, r0, 7, 0, 8, 0)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Klärwerk-Zufahrt (Süden)",
        _style(
            "Mat_CorrugatedMetal", "Mat_CorrugatedMetal", "Mat_Interior_WallPlaster", "Mat_Interior_FloorConcrete",
            "industrial_shed", "Mat_CorrugatedMetal", "Mat_MetalDark",
            hero_landmark=p.get("heroLandmark"),
            accents={"gutters": True, "downspouts": True},
        ),
        {
            "sludge_bay": room_def("Trockenhalle", "sludge_bay", "supply"),
            "chemical_storage": room_def("Chemikalienlager", "chemical_storage", "supply"),
            "workshop_parts": room_def("Werkstatt-Bucht", "workshop_parts", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Laderampe, Trockenhalle, Chemikalien & Werkstatt)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    _op(7, 1, "S", "D_EXT", "Laderampe Werkstatt"),
                    _op(0, 2, "W", "D_EXT", "Nebentor West"),
                    _op(8, 3, "E", "D_EXT", "Chemikalien-Tor Ost"),
                    _op(2, 0, "S", "WIN_BOARDED"),
                    _op(4, 0, "S", "WIN"),
                    _op(1, 4, "N", "WIN"),
                    _op(3, 4, "N", "WIN"),
                    _op(6, 4, "N", "WIN"),
                    _op(8, 4, "N", "WIN_BROKEN"),
                    _op(8, 2, "E", "WIN"),
                    _op(4, 3, "E", "D_INT"),
                    _op(4, 1, "E", "D_INT"),
                    _op(6, 1, "N", "D_INT"),
                ],
                "anchors": [
                    _anc(0, 4, "LOOT_SUPPLY", "IBC-Chemietank"),
                    _anc(8, 4, "LOOT_SUPPLY", "Fässer & Filter"),
                    _anc(5, 0, "LOOT_TECH", "Werkbank-Ersatzteile"),
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_sludge", "floorIndex": 0, "rooms": ["sludge_bay", "chemical_storage", "workshop_parts"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.60, "runnerWeight": 0.40},
        ],
    )

    # ------------------------------------------------------------------
    # 6. poi_trafo_nord (6x5 = 12x10m, 1G)
    # ------------------------------------------------------------------
    p = pois["poi_trafo_nord"]
    t0, r0 = rect_grid(6, 5, "hv_transformer")
    fill_room(r0, 0, 3, 5, 4, "switchgear_room")
    fill_room(r0, 3, 0, 5, 2, "generator_hall")
    carve_outside(t0, r0, 0, 4, 0, 4)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "E", "Uferstraße (Osten)",
        _style(
            "Mat_Concrete", "Mat_Concrete", "Mat_Interior_WallPlaster", "Mat_Interior_FloorConcrete",
            "industrial_flat", "Mat_Roof_BitumenFlat", "Mat_MetalDark",
            hero_landmark=p.get("heroLandmark"),
            accents={"gutters": True, "downspouts": True},
        ),
        {
            "hv_transformer": room_def("Traforaum", "hv_transformer", "tech"),
            "switchgear_room": room_def("Schaltwarte", "switchgear_room", "tech"),
            "generator_hall": room_def("Diesel-Notstrom", "generator_hall", "supply"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Trafo, Schaltwarte & Diesel-Notstrom)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    _op(5, 1, "E", "D_EXT", "Generator-Tor"),
                    _op(1, 4, "W", "D_EXT", "Wartungstür Nische"),
                    _op(1, 0, "S", "D_EXT", "Trafo-Zugang"),
                    _op(0, 1, "W", "WIN_BOARDED"),
                    _op(3, 4, "N", "WIN"),
                    _op(5, 4, "N", "WIN"),
                    _op(5, 3, "E", "WIN"),
                    _op(2, 2, "N", "D_INT"),
                    _op(4, 2, "N", "D_INT"),
                ],
                "anchors": [
                    _anc(5, 4, "LOOT_TECH", "Schaltwarten-Elektronik"),
                    _anc(3, 0, "LOOT_SUPPLY", "Diesel- & Werkzeug-Kiste"),
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_trafo", "floorIndex": 0, "rooms": ["hv_transformer", "switchgear_room", "generator_hall"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.65, "runnerWeight": 0.35},
        ],
    )

    # ------------------------------------------------------------------
    # 7. poi_gaertnerei (7x5 = 14x10m, 1G)
    # ------------------------------------------------------------------
    p = pois["poi_gaertnerei"]
    t0, r0 = rect_grid(7, 5, "greenhouse_hall")
    fill_room(r0, 0, 1, 1, 4, "corner_shop")
    carve_outside(t0, r0, 0, 0, 1, 0)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "N", "Klärwerks-Zufahrt (Norden)",
        _style(
            "Mat_WoodWeathered", "Mat_WoodWeathered", "Mat_Interior_WallWarm", "Mat_Interior_FloorConcrete",
            "gable_slate", "Mat_RoofSlate", "Mat_Trim_WhitePVC",
            hero_landmark=p.get("heroLandmark"),
            accents={"gutters": True, "downspouts": True},
        ),
        {
            "greenhouse_hall": room_def("Glas-Gewächshaus", "greenhouse_hall", "supply"),
            "corner_shop": room_def("Verkaufsraum", "corner_shop", "supply"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Gewächshaus, Verkaufsraum & Lager-Nische)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    _op(0, 3, "W", "D_EXT", "Laden-Eingang"),
                    _op(4, 4, "N", "D_EXT", "Gewächshaus-Nordtür"),
                    _op(2, 0, "W", "D_EXT", "Lager-Nische"),
                    _op(0, 2, "W", "WIN_SHOP"),
                    _op(0, 4, "N", "WIN_SHOP"),
                    _op(2, 4, "N", "WIN_SHOP"),
                    _op(3, 4, "N", "WIN_SHOP"),
                    _op(5, 4, "N", "WIN_SHOP"),
                    _op(6, 4, "N", "WIN_SHOP"),
                    _op(6, 3, "E", "WIN_SHOP"),
                    _op(6, 2, "E", "WIN_BROKEN"),
                    _op(6, 1, "E", "WIN_SHOP"),
                    _op(6, 0, "E", "WIN_SHOP"),
                    _op(5, 0, "S", "WIN"),
                    _op(3, 0, "S", "WIN"),
                    _op(1, 2, "E", "D_INT"),
                    _op(1, 4, "E", "D_INT"),
                ],
                "anchors": [
                    _anc(6, 0, "LOOT_SUPPLY", "Dünger- & Saatgut-Regal"),
                    _anc(0, 1, "LOOT_SUPPLY", "Kassen- & Gartenbedarf"),
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_garden", "floorIndex": 0, "rooms": ["greenhouse_hall", "corner_shop"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.65, "runnerWeight": 0.35},
        ],
    )

    # ------------------------------------------------------------------
    # 8. poi_anglerheim (7x5 = 14x10m, 1G)
    # ------------------------------------------------------------------
    p = pois["poi_anglerheim"]
    t0, r0 = rect_grid(7, 5, "tavern_hall")
    fill_room(r0, 0, 3, 2, 4, "garden_shed")
    fill_room(r0, 3, 3, 6, 4, "boathouse_bay")
    carve_outside(t0, r0, 6, 0, 6, 2)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "E", "Uferpfad Süd / Fluss (Osten)",
        _style(
            "Mat_WoodWeathered", "Mat_WoodWeathered", "Mat_Interior_WallWarm", "Mat_Interior_WoodFloor",
            "gable_brown", "Mat_RoofTiles_WeatheredBrown", "Mat_Trim_WarmWood",
            hero_landmark=p.get("heroLandmark"),
            accents={"chimney": True, "gutters": True, "downspouts": True},
        ),
        {
            "tavern_hall": room_def("Vereinsstube", "tavern_hall", "supply"),
            "boathouse_bay": room_def("Bootshaus-Bucht", "boathouse_bay", "supply"),
            "garden_shed": room_def("Geräteraum", "garden_shed", "supply"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Fluss-Veranda, Vereinsstube, Bootshaus & Geräteraum)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    _op(5, 1, "E", "D_EXT", "Veranda-Tür"),
                    _op(6, 4, "E", "D_EXT", "Bootshaus-Tor"),
                    _op(1, 0, "S", "D_EXT", "Seiten-Eingang Süd"),
                    _op(3, 0, "S", "WIN"),
                    _op(5, 0, "S", "WIN"),
                    _op(5, 2, "E", "WIN_SHOP"),
                    _op(0, 1, "W", "WIN"),
                    _op(0, 4, "W", "WIN"),
                    _op(1, 4, "N", "WIN"),
                    _op(4, 4, "N", "WIN_BROKEN"),
                    _op(2, 2, "N", "D_INT"),
                    _op(4, 2, "N", "D_INT"),
                    _op(2, 4, "E", "D_INT"),
                ],
                "anchors": [
                    _anc(0, 0, "LOOT_SUPPLY", "Vereinsstuben-Vorräte"),
                    _anc(0, 4, "LOOT_SUPPLY", "Angel- & Boot-Werkzeug"),
                    _anc(5, 4, "LOOT_MED", "Bootshaus-Verbandskasten"),
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_angler", "floorIndex": 0, "rooms": ["tavern_hall", "boathouse_bay", "garden_shed"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.65, "runnerWeight": 0.35},
        ],
    )

    # ------------------------------------------------------------------
    # 9. poi_duengerlager (6x4 = 12x8m, 1G)
    # ------------------------------------------------------------------
    p = pois["poi_duengerlager"]
    t0, r0 = rect_grid(6, 4, "fertilizer_bay")
    fill_room(r0, 4, 0, 5, 3, "tool_cage")
    carve_outside(t0, r0, 0, 3, 1, 3)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "N", "Kleingarten-Hauptweg (Norden)",
        _style(
            "Mat_CorrugatedMetal", "Mat_CorrugatedMetal", "Mat_Interior_WallPlaster", "Mat_Interior_FloorConcrete",
            "industrial_shed", "Mat_CorrugatedMetal", "Mat_MetalDark",
            hero_landmark=p.get("heroLandmark"),
            accents={"gutters": True, "downspouts": True},
        ),
        {
            "fertilizer_bay": room_def("Düngerlager", "fertilizer_bay", "supply"),
            "tool_cage": room_def("Werkzeug-Kammer", "tool_cage", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Laderampe, Düngerlager & Werkzeug-Kammer)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    _op(1, 2, "N", "D_EXT", "Laderampe Nord"),
                    _op(5, 1, "E", "D_EXT", "Werkzeug-Tür Ost"),
                    _op(2, 0, "S", "D_EXT", "Hoftor Süd"),
                    _op(0, 1, "W", "WIN"),
                    _op(3, 3, "N", "WIN_BOARDED"),
                    _op(5, 3, "N", "WIN"),
                    _op(4, 0, "S", "WIN"),
                    _op(3, 2, "E", "D_INT"),
                ],
                "anchors": [
                    _anc(0, 0, "LOOT_SUPPLY", "Dünger-Palette"),
                    _anc(5, 3, "LOOT_TECH", "Gartengeräte & Werkzeug"),
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_fert", "floorIndex": 0, "rooms": ["fertilizer_bay", "tool_cage"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.65, "runnerWeight": 0.35},
        ],
    )

    # ------------------------------------------------------------------
    # 10. poi_ostufer_bunker (6x5 = 12x10m, 1G)
    # ------------------------------------------------------------------
    p = pois["poi_ostufer_bunker"]
    t0, r0 = rect_grid(6, 5, "bunker_hall")
    fill_room(r0, 4, 0, 5, 4, "bunker_armory")
    fill_room(r0, 0, 3, 3, 4, "radio_room")
    carve_outside(t0, r0, 0, 0, 1, 0)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "Quarantäne-Brückenkopf (Westen)",
        _style(
            "Mat_Concrete", "Mat_Concrete", "Mat_Concrete", "Mat_Interior_FloorConcrete",
            "flat_parapet", "Mat_Concrete", "Mat_MetalDark",
            hero_landmark=p.get("heroLandmark"),
            accents={"downspouts": True},
        ),
        {
            "bunker_hall": room_def("Bunker-Wachhalle", "bunker_hall", "supply"),
            "bunker_armory": room_def("Waffenkammer", "bunker_armory", "supply"),
            "radio_room": room_def("Funk-Nische", "radio_room", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Schleuse, Wachhalle, Waffenkammer & Funk-Nische)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    _op(2, 0, "W", "D_EXT", "Bunkerschleuse"),
                    _op(3, 0, "S", "D_EXT", "Brücken-Ausgang"),
                    _op(1, 4, "N", "D_EXT", "Flucht-Ausgang Nord"),
                    _op(0, 1, "W", "WIN_BOARDED"),
                    _op(0, 3, "W", "WIN"),
                    _op(5, 2, "E", "WIN_BOARDED"),
                    _op(3, 4, "N", "WIN"),
                    _op(1, 2, "N", "D_INT"),
                    _op(3, 1, "E", "D_INT"),
                    _op(3, 3, "E", "D_INT"),
                ],
                "anchors": [
                    _anc(5, 0, "LOOT_SUPPLY", "Munitions-Depot"),
                    _anc(5, 4, "LOOT_SUPPLY", "Militär-Vorräte"),
                    _anc(0, 4, "LOOT_TECH", "Sperrlinien-Funk"),
                ],
            },
        ],
        [],
        [
            {"zoneId": "f0_bunker", "floorIndex": 0, "rooms": ["bunker_hall", "bunker_armory", "radio_room"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.50, "runnerWeight": 0.50},
        ],
    )

    return out


def define_archetypes() -> list[tuple[str, dict]]:
    defs: list[tuple[str, dict]] = []

    # 1. Gewächshaus-Schuppen (4x3 = 8x6m, 1G, utility_archetype)
    t0, r0 = rect_grid(4, 3, "greenhouse_hall")
    fill_room(r0, 0, 1, 0, 2, "garden_shed")
    carve_outside(t0, r0, 0, 0, 0, 0)
    defs.append((
        "building_archetype_gewaechshaus_schuppen.json",
        make_archetype(
            "building_archetype_gewaechshaus_schuppen",
            "arch_gewaechshaus_schuppen",
            "Kleingarten-Gewächshaus (1G)",
            "utility_archetype",
            4, 3, "S", "Parzellenweg (Süden)",
            _style(
                "Mat_WoodWeathered", "Mat_WoodWeathered", "Mat_Interior_WallWarm", "Mat_Interior_FloorConcrete",
                "gable_slate", "Mat_RoofSlate", "Mat_Trim_WhitePVC",
                hero_landmark=None,
                accents={"gutters": True, "downspouts": True},
            ),
            {
                "greenhouse_hall": room_def("Gewächshaus", "greenhouse_hall", "supply"),
                "garden_shed": room_def("Gerätekammer", "garden_shed", "supply"),
            },
            [
                {
                    "floorIndex": 0, "code": "F0",
                    "label": "EG (Eingangs-Nische, Gewächshaus & Gerätekammer)",
                    "tiles": t0, "roomGrid": r0,
                    "openings": [
                        _op(1, 0, "W", "D_EXT", "Eingangs-Nische"),
                        _op(3, 2, "N", "D_EXT", "Gartentür"),
                        _op(2, 0, "S", "WIN_SHOP"),
                        _op(3, 0, "S", "WIN_SHOP"),
                        _op(3, 1, "E", "WIN_SHOP"),
                        _op(2, 2, "N", "WIN_SHOP"),
                        _op(1, 2, "N", "WIN"),
                        _op(0, 1, "W", "WIN"),
                        _op(0, 2, "E", "D_INT"),
                    ],
                    "anchors": [
                        _anc(0, 1, "LOOT_SUPPLY", "Pflanz- & Gerätekiste", household=True),
                        _anc(3, 0, "LOOT_SUPPLY", "Saatgut & Konserven", household=True),
                    ],
                },
            ],
            [], 0, 1, 0.25,
            [
                {"zoneId": "f0_greenhouse", "floorIndex": 0, "rooms": ["greenhouse_hall", "garden_shed"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.90, "runnerWeight": 0.10},
            ],
        ),
    ))

    # 2. Pumpenhäuschen / Kiosk (4x3 = 8x6m, 1G, utility_archetype)
    t0, r0 = rect_grid(4, 3, "pump_hall")
    fill_room(r0, 2, 0, 3, 2, "switchgear_room")
    carve_outside(t0, r0, 3, 2, 3, 2)
    defs.append((
        "building_archetype_pump_kiosk.json",
        make_archetype(
            "building_archetype_pump_kiosk",
            "arch_pump_kiosk",
            "Becken-Pumpenhäuschen (1G)",
            "utility_archetype",
            4, 3, "S", "Becken-Wartungsweg (Süden)",
            _style(
                "Mat_Concrete", "Mat_Concrete", "Mat_Interior_WallPlaster", "Mat_Interior_FloorConcrete",
                "industrial_flat", "Mat_Roof_BitumenFlat", "Mat_MetalDark",
                hero_landmark=None,
                accents={"downspouts": True},
            ),
            {
                "pump_hall": room_def("Pumpenraum", "pump_hall", "supply"),
                "switchgear_room": room_def("Schaltkammer", "switchgear_room", "tech"),
            },
            [
                {
                    "floorIndex": 0, "code": "F0",
                    "label": "EG (Pumpenraum, Schaltkammer & Rohr-Nische)",
                    "tiles": t0, "roomGrid": r0,
                    "openings": [
                        _op(1, 0, "S", "D_EXT", "Pumpentür"),
                        _op(2, 2, "E", "D_EXT", "Rohr-Nische"),
                        _op(0, 1, "W", "WIN"),
                        _op(1, 2, "N", "WIN"),
                        _op(3, 1, "E", "WIN_BOARDED"),
                        _op(1, 1, "E", "D_INT"),
                    ],
                    "anchors": [
                        _anc(3, 0, "LOOT_TECH", "Ventil- & Schaltkasten", household=True),
                    ],
                },
            ],
            [], 0, 1, 0.25,
            [
                {"zoneId": "f0_kiosk", "floorIndex": 0, "rooms": ["pump_hall", "switchgear_room"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.85, "runnerWeight": 0.15},
            ],
        ),
    ))

    return defs
