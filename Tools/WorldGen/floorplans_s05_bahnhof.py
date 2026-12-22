"""
ZSE WorldGen — Sector 05 (Güterbahnhof & Sperr-Checkpoint) Pipeline v4 Floorplans
Exports:
  - build_pois(world: dict, meta: dict) -> dict[str, dict]   (10 bespoke POIs, incl. 3G poi_stellwerk)
  - define_archetypes() -> list[tuple[str, dict]]            (3 reusable Sector 05 archetypes)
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


# =============================================================================
# Sector 05 Facade Styles (shared canonical materials)
# =============================================================================

STYLE_BUNKER = {
    "groundExteriorMaterial": "Mat_Concrete",
    "upperExteriorMaterial": "Mat_Concrete",
    "interiorWallMaterial": "Mat_Interior_WallPlaster",
    "floorMaterial": "Mat_Interior_FloorConcrete",
    "roofStyle": "flat_parapet",
    "roofMaterial": "Mat_Roof_BitumenFlat",
    "windowFrameMaterial": "Mat_MetalDark",
    "facadeAccents": {"downspouts": True, "beltCornice": True},
    "heroLandmark": None,
}

STYLE_INDUSTRIAL_CORR = {
    "groundExteriorMaterial": "Mat_CorrugatedMetal",
    "upperExteriorMaterial": "Mat_CorrugatedMetal",
    "interiorWallMaterial": "Mat_Interior_WallPlaster",
    "floorMaterial": "Mat_Interior_FloorConcrete",
    "roofStyle": "industrial_flat",
    "roofMaterial": "Mat_Roof_BitumenFlat",
    "windowFrameMaterial": "Mat_MetalDark",
    "facadeAccents": {"gutters": True, "downspouts": True},
    "heroLandmark": None,
}

STYLE_CLINKER_RAIL = {
    "groundExteriorMaterial": "Mat_ClinkerBrick",
    "upperExteriorMaterial": "Mat_Clinker_DarkBrown",
    "interiorWallMaterial": "Mat_Interior_WallWarm",
    "floorMaterial": "Mat_Interior_FloorConcrete",
    "roofStyle": "flat_parapet",
    "roofMaterial": "Mat_Roof_BitumenFlat",
    "windowFrameMaterial": "Mat_MetalDark",
    "facadeAccents": {"beltCornice": True, "gutters": True, "downspouts": True},
    "heroLandmark": None,
}

STYLE_MIL_MODULAR = {
    "groundExteriorMaterial": "Mat_Concrete",
    "upperExteriorMaterial": "Mat_Plaster_MutedSage",
    "interiorWallMaterial": "Mat_Interior_WallSage",
    "floorMaterial": "Mat_Interior_FloorTile",
    "roofStyle": "flat_parapet",
    "roofMaterial": "Mat_Roof_BitumenFlat",
    "windowFrameMaterial": "Mat_MetalDark",
    "facadeAccents": {"downspouts": True, "entranceCanopy": True},
    "heroLandmark": None,
}


def _style(base: dict, **overrides) -> dict:
    s = dict(base)
    if "facadeAccents" in base and isinstance(base["facadeAccents"], dict):
        s["facadeAccents"] = dict(base["facadeAccents"])
    s.update(overrides)
    return s


# =============================================================================
# 10 Bespoke POIs for sector_05_bahnhof
# =============================================================================

def build_pois(world: dict, meta: dict) -> dict[str, dict]:
    pois = {p["id"]: p for p in world["pois"]}
    pads = {k: float(v["padElevationMeters"]) for k, v in meta["pois"].items()}
    sid = world["sectorId"]
    out: dict[str, dict] = {}

    # -------------------------------------------------------------------------
    # 1. Militär-Checkpoint Kommando & Waffenlager (10x7 = 20x14m, 2G)
    # -------------------------------------------------------------------------
    p = pois["poi_checkpoint_kommando"]
    t0, r0 = rect_grid(10, 7, "corridor")
    t1, r1 = rect_grid(10, 7, "corridor")

    # F0 layout
    fill_room(r0, 0, 0, 2, 2, "guard_room")
    fill_room(r0, 3, 1, 5, 2, "security_airlock")
    fill_room(r0, 6, 0, 9, 2, "command_post")
    fill_room(r0, 0, 3, 9, 3, "corridor")
    fill_room(r0, 0, 4, 2, 6, "armory")
    fill_room(r0, 3, 4, 4, 6, "office_archive")
    fill_room(r0, 5, 4, 7, 5, "break_room")
    fill_room(r0, 8, 4, 9, 5, "storage_alcove")
    fill_room(r0, 5, 6, 9, 6, "stairwell")

    # F1 layout
    fill_room(r1, 0, 0, 2, 2, "observation_deck")
    fill_room(r1, 3, 1, 5, 2, "observation_deck")
    fill_room(r1, 6, 0, 9, 2, "radio_room")
    fill_room(r1, 0, 3, 9, 3, "corridor")
    fill_room(r1, 0, 4, 2, 6, "armory")
    fill_room(r1, 3, 4, 4, 6, "command_post")
    fill_room(r1, 5, 4, 9, 6, "corridor")

    # Consistent south search-airlock recess (6x2m)
    carve_outside(t0, r0, 3, 0, 5, 0)
    carve_outside(t1, r1, 3, 0, 5, 0)

    stair, rails = apply_stair(
        t0, r0, t1, r1,
        entry_cell=(5, 6), direction="E", corridor_room="corridor",
        stair_id="main_stair", from_floor=0, to_floor=1,
        railing_rooms={"corridor"},
    )

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Checkpoint-Achse (Süden)",
        _style(STYLE_BUNKER, heroLandmark=p.get("heroLandmark")),
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Hauptflur", "corridor"),
            "security_airlock": room_def("Durchsuchungs-Schleuse", "security_airlock", "supply"),
            "guard_room": room_def("Wachstube", "guard_room", "supply"),
            "command_post": room_def("Befehlsstand", "command_post", "tech"),
            "armory": room_def("Waffenkammer", "armory", "weapon_high"),
            "office_archive": room_def("Einsatz-Archiv", "office_archive", "tech"),
            "break_room": room_def("Bereitschaft", "break_room", "supply"),
            "storage_alcove": room_def("Ausrüstung", "storage_alcove", "supply"),
            "radio_room": room_def("Funkzentrale", "radio_room", "tech"),
            "observation_deck": room_def("Überwachungs-Deck", "observation_deck", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Schleuse, Befehlsstand & Waffenkammer)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 4, "z": 1, "dir": "S", "kind": "D_EXT", "label": "Schleuse Süd"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Westtor"},
                    {"x": 9, "z": 1, "dir": "E", "kind": "D_EXT", "label": "Seitenausgang Ost"},
                    {"x": 3, "z": 6, "dir": "N", "kind": "D_EXT", "label": "Hinterausgang Nord"},
                    {"x": 0, "z": 0, "dir": "S", "kind": "WIN_BOARDED"},
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 2, "z": 0, "dir": "E", "kind": "WIN"},
                    {"x": 6, "z": 0, "dir": "W", "kind": "WIN"},
                    {"x": 7, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 8, "z": 0, "dir": "S", "kind": "WIN_BOARDED"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 5, "dir": "W", "kind": "WIN_BOARDED"},
                    {"x": 1, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 9, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 1, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 3, "z": 2, "dir": "N", "kind": "OPEN"},
                    {"x": 4, "z": 2, "dir": "N", "kind": "OPEN"},
                    {"x": 5, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 7, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 2, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 2, "z": 5, "dir": "E", "kind": "D_INT"},
                    {"x": 4, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 6, "dir": "E", "kind": "D_INT"},
                    {"x": 6, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 5, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 7, "z": 4, "dir": "E", "kind": "D_INT"},
                    {"x": 8, "z": 3, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 0, "z": 6, "kind": "LOOT_SUPPLY", "label": "Waffen- & Munitionskiste"},
                    {"x": 9, "z": 0, "kind": "LOOT_TECH", "label": "Einsatz-Funkgerät"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1",
                "label": "1. OG (Überwachungs-Deck, Funk & Waffenlager)",
                "tiles": t1, "roomGrid": r1,
                "openings": [
                    {"x": 0, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 2, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 2, "z": 0, "dir": "E", "kind": "WIN_SHOP"},
                    {"x": 3, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 4, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 5, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 6, "z": 0, "dir": "W", "kind": "WIN"},
                    {"x": 7, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 8, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 9, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 9, "z": 2, "dir": "E", "kind": "WIN_BROKEN"},
                    {"x": 9, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 6, "dir": "N", "kind": "WIN"},
                    {"x": 0, "z": 5, "dir": "W", "kind": "WIN_BOARDED"},
                    {"x": 1, "z": 2, "dir": "N", "kind": "OPEN"},
                    {"x": 4, "z": 2, "dir": "N", "kind": "OPEN"},
                    {"x": 5, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 7, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 1, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 3, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 5, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 5, "dir": "E", "kind": "D_INT"},
                ] + rails,
                "anchors": [
                    {"x": 0, "z": 0, "kind": "LOOT_SUPPLY", "label": "Späh-Ausrüstung"},
                    {"x": 9, "z": 0, "kind": "LOOT_TECH", "label": "Satelliten-Terminal"},
                ],
            },
        ],
        [stair],
        [
            {"zoneId": "f0_chk_front", "floorIndex": 0, "rooms": ["security_airlock", "guard_room", "command_post", "corridor"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.45, "runnerWeight": 0.55},
            {"zoneId": "f0_chk_rear", "floorIndex": 0, "rooms": ["armory", "office_archive", "break_room", "storage_alcove"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.45, "runnerWeight": 0.55},
            {"zoneId": "f1_chk_upper", "floorIndex": 1, "rooms": ["observation_deck", "radio_room", "command_post", "armory", "corridor"], "minCount": 2, "maxCount": 3, "walkerWeight": 0.45, "runnerWeight": 0.55},
        ],
    )

    # -------------------------------------------------------------------------
    # 2. Große Rangier- & Verladehalle (13x8 = 26x16m, 2G)
    # -------------------------------------------------------------------------
    p = pois["poi_rangierhalle"]
    t0, r0 = rect_grid(13, 8, "rail_loading_hall")
    t1, r1 = rect_grid(13, 8, "crane_gallery")

    # F0 layout
    fill_room(r0, 0, 5, 3, 7, "freight_bay")
    fill_room(r0, 4, 6, 7, 7, "storage_alcove")
    fill_room(r0, 5, 0, 7, 1, "tool_cage")
    fill_room(r0, 9, 0, 11, 3, "workshop_bay")
    fill_room(r0, 12, 0, 12, 0, "workshop_bay")

    # F1 layout (mezzanine crane gallery overlooking the yard & tracks)
    fill_room(r1, 9, 0, 11, 2, "break_room")
    fill_room(r1, 12, 0, 12, 1, "break_room")
    fill_room(r1, 0, 5, 4, 7, "office_archive")
    fill_room(r1, 5, 5, 7, 7, "radio_room")
    fill_room(r1, 8, 5, 10, 6, "storage_alcove")

    # Staggered rail loading dock recesses (SW & NE)
    carve_outside(t0, r0, 2, 0, 4, 0)
    carve_outside(t0, r0, 8, 7, 10, 7)
    carve_outside(t1, r1, 2, 0, 4, 0)
    carve_outside(t1, r1, 8, 7, 10, 7)

    stair, rails = apply_stair(
        t0, r0, t1, r1,
        entry_cell=(12, 1), direction="N", corridor_room="crane_gallery",
        stair_id="main_stair", from_floor=0, to_floor=1,
        railing_rooms={"crane_gallery"},
    )

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "Güter-Ladestraße (Westen)",
        _style(STYLE_INDUSTRIAL_CORR, heroLandmark=p.get("heroLandmark")),
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "rail_loading_hall": room_def("Gleis-Verladehalle", "rail_loading_hall", "supply"),
            "freight_bay": room_def("Fracht-Bucht", "freight_bay", "supply"),
            "storage_alcove": room_def("Paletten-Lager", "storage_alcove", "supply"),
            "tool_cage": room_def("Werkzeug-Käfig", "tool_cage", "tech"),
            "workshop_bay": room_def("Wartungs-Werkstatt", "workshop_bay", "tech"),
            "crane_gallery": room_def("Kranführer-Galerie", "crane_gallery", "tech"),
            "office_archive": room_def("Aufsicht / Archiv", "office_archive", "tech"),
            "radio_room": room_def("Kran-Leitstand", "radio_room", "tech"),
            "break_room": room_def("Schichtpause", "break_room", "supply"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Gleis-Verladehalle, Fracht-Buchten & Werkstatt)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Gleistor West"},
                    {"x": 3, "z": 1, "dir": "S", "kind": "D_EXT", "label": "Laderampe Süd"},
                    {"x": 9, "z": 6, "dir": "N", "kind": "D_EXT", "label": "Laderampe Nord"},
                    {"x": 12, "z": 6, "dir": "E", "kind": "D_EXT", "label": "Tor Ost"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 6, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 7, "dir": "N", "kind": "WIN_BOARDED"},
                    {"x": 11, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 12, "z": 7, "dir": "E", "kind": "WIN"},
                    {"x": 12, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 10, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 6, "z": 0, "dir": "S", "kind": "WIN_BOARDED"},
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 1, "z": 4, "dir": "N", "kind": "OPEN"},
                    {"x": 2, "z": 4, "dir": "N", "kind": "OPEN"},
                    {"x": 3, "z": 6, "dir": "E", "kind": "D_INT"},
                    {"x": 5, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 1, "dir": "N", "kind": "D_INT"},
                    {"x": 8, "z": 2, "dir": "E", "kind": "OPEN"},
                    {"x": 8, "z": 3, "dir": "E", "kind": "OPEN"},
                    {"x": 10, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 11, "z": 1, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 7, "kind": "LOOT_SUPPLY", "label": "Fracht-Palette"},
                    {"x": 9, "z": 0, "kind": "LOOT_TECH", "label": "Werkbank-Kiste"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1",
                "label": "1. OG (Kranführer-Galerie, Aufsicht & Leitstand)",
                "tiles": t1, "roomGrid": r1,
                "openings": [
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 2, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 3, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 4, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 6, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 7, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 10, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 12, "z": 0, "dir": "E", "kind": "WIN"},
                    {"x": 12, "z": 6, "dir": "E", "kind": "WIN_SHOP"},
                    {"x": 12, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 9, "z": 6, "dir": "N", "kind": "WIN_BOARDED"},
                    {"x": 6, "z": 7, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 5, "z": 7, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 2, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 0, "z": 6, "dir": "W", "kind": "WIN"},
                    {"x": 10, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 2, "z": 4, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 6, "dir": "E", "kind": "D_INT"},
                    {"x": 6, "z": 4, "dir": "N", "kind": "D_INT"},
                    {"x": 7, "z": 5, "dir": "E", "kind": "D_INT"},
                    {"x": 9, "z": 4, "dir": "N", "kind": "D_INT"},
                    {"x": 10, "z": 5, "dir": "E", "kind": "D_INT"},
                ] + rails,
                "anchors": [
                    {"x": 1, "z": 7, "kind": "LOOT_TECH", "label": "Aufsichts-Akte"},
                    {"x": 6, "z": 7, "kind": "LOOT_TECH", "label": "Kran-Elektronik"},
                ],
            },
        ],
        [stair],
        [
            {"zoneId": "f0_hall", "floorIndex": 0, "rooms": ["rail_loading_hall", "freight_bay"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.50, "runnerWeight": 0.50},
            {"zoneId": "f0_work", "floorIndex": 0, "rooms": ["workshop_bay", "tool_cage", "storage_alcove"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.50, "runnerWeight": 0.50},
            {"zoneId": "f1_gallery", "floorIndex": 1, "rooms": ["crane_gallery", "office_archive", "radio_room", "break_room", "storage_alcove"], "minCount": 2, "maxCount": 3, "walkerWeight": 0.50, "runnerWeight": 0.50},
        ],
    )

    # -------------------------------------------------------------------------
    # 3. Stellwerk-Turm & Funkzentrale (7x6 = 14x12m, **3G: F0 / F1 / F2**)
    # -------------------------------------------------------------------------
    p = pois["poi_stellwerk"]
    t0, r0 = rect_grid(7, 6, "relay_room")
    t1, r1 = rect_grid(7, 6, "corridor")
    t2, r2 = rect_grid(7, 6, "signal_deck")

    # F0: Relaisraum, Schalttechnik & Eingangsflur
    fill_room(r0, 2, 0, 3, 1, "corridor")
    fill_room(r0, 4, 0, 6, 4, "electrical_room")
    fill_room(r0, 6, 5, 6, 5, "electrical_room")

    # F1: Aufenthalt, Dienst-Archiv, Ersatzteile & Flur
    fill_room(r1, 0, 1, 3, 2, "break_room")
    fill_room(r1, 2, 0, 3, 0, "break_room")
    fill_room(r1, 4, 0, 6, 2, "office_archive")
    fill_room(r1, 0, 4, 0, 5, "storage_alcove")
    fill_room(r1, 1, 5, 1, 5, "storage_alcove")

    # F2: Rundum verglaste Stellwerk-Kanzel + Funk-Nische NE
    fill_room(r2, 5, 4, 6, 5, "radio_room")

    # Consistent SW entrance alcove across ALL 3 floors
    carve_outside(t0, r0, 0, 0, 1, 0)
    carve_outside(t1, r1, 0, 0, 1, 0)
    carve_outside(t2, r2, 0, 0, 1, 0)

    # Apply stairs TOP-DOWN (F1->F2 first, then F0->F1) so F0->F1 sees F1's STAIR_RUN_*
    # and never places illegal RAILING openings on stair run cells!
    stair_f1_f2, rails_f2 = apply_stair(
        t1, r1, t2, r2,
        entry_cell=(5, 4), direction="W", corridor_room="signal_deck",
        stair_id="stair_f1_f2", from_floor=1, to_floor=2,
        railing_rooms={"signal_deck"},
    )
    stair_f0_f1, rails_f1 = apply_stair(
        t0, r0, t1, r1,
        entry_cell=(1, 5), direction="E", corridor_room="corridor",
        stair_id="stair_f0_f1", from_floor=0, to_floor=1,
        railing_rooms={"corridor"},
    )

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Rangier-Übergang Nord (Süden)",
        _style(STYLE_CLINKER_RAIL, heroLandmark=p.get("heroLandmark")),
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur", "corridor"),
            "relay_room": room_def("Relaisraum", "relay_room", "tech"),
            "electrical_room": room_def("Schalttechnik", "electrical_room", "tech"),
            "break_room": room_def("Aufenthalt", "break_room", "supply"),
            "office_archive": room_def("Dienst-Archiv", "office_archive", "tech"),
            "storage_alcove": room_def("Ersatzteile", "storage_alcove", "supply"),
            "signal_deck": room_def("Stellwerk-Kanzel", "signal_deck", "tech"),
            "radio_room": room_def("Funk-Nische", "radio_room", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Eingangs-Nische, Relaisraum & Schalttechnik)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 2, "z": 0, "dir": "W", "kind": "D_EXT", "label": "Turmeingang SW"},
                    {"x": 5, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Zugang Gleis Süd"},
                    {"x": 6, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Techniktor Ost"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN_BOARDED"},
                    {"x": 0, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 6, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 2, "z": 1, "dir": "N", "kind": "D_INT"},
                    {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 3, "z": 3, "dir": "E", "kind": "D_INT"},
                    {"x": 1, "z": 4, "dir": "N", "kind": "D_INT"},
                    {"x": 0, "z": 5, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 0, "z": 4, "kind": "LOOT_TECH", "label": "Relais-Schrank"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1",
                "label": "1. OG (Aufenthalt, Dienst-Archiv & Treppenwechsel)",
                "tiles": t1, "roomGrid": r1,
                "openings": [
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 2, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 4, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 5, "z": 0, "dir": "S", "kind": "WIN_BROKEN"},
                    {"x": 6, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 6, "z": 3, "dir": "E", "kind": "WIN"},
                    {"x": 6, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 5, "dir": "S", "kind": "D_INT"},
                    {"x": 6, "z": 4, "dir": "W", "kind": "D_INT"},
                    {"x": 0, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 2, "z": 3, "dir": "S", "kind": "D_INT"},
                    {"x": 5, "z": 3, "dir": "S", "kind": "D_INT"},
                    {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
                ] + rails_f1,
                "anchors": [
                    {"x": 6, "z": 0, "kind": "LOOT_SUPPLY", "label": "Dienst-Vorräte"},
                ],
            },
            {
                "floorIndex": 2, "code": "F2",
                "label": "2. OG (Rundum verglaste Stellwerk-Kanzel & Funk)",
                "tiles": t2, "roomGrid": r2,
                "openings": [
                    # 360-degree panoramic glazing across N / E / S / W
                    {"x": 0, "z": 5, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 1, "z": 5, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 2, "z": 5, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 3, "z": 5, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 4, "z": 5, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 5, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 5, "dir": "E", "kind": "WIN"},
                    {"x": 6, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 6, "z": 3, "dir": "E", "kind": "WIN_SHOP"},
                    {"x": 6, "z": 2, "dir": "E", "kind": "WIN_SHOP"},
                    {"x": 6, "z": 1, "dir": "E", "kind": "WIN_SHOP"},
                    {"x": 6, "z": 0, "dir": "E", "kind": "WIN_SHOP"},
                    {"x": 6, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 5, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 4, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 2, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 2, "z": 0, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 1, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 5, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 4, "z": 5, "dir": "E", "kind": "D_INT"},
                    {"x": 5, "z": 4, "dir": "S", "kind": "D_INT"},
                ] + rails_f2,
                "anchors": [
                    {"x": 6, "z": 5, "kind": "LOOT_TECH", "label": "Zugfunk-Zentrale"},
                    {"x": 6, "z": 3, "kind": "LOOT_TECH", "label": "Stellpult-Optik"},
                ],
            },
        ],
        [stair_f0_f1, stair_f1_f2],
        [
            {"zoneId": "f0_stellwerk", "floorIndex": 0, "rooms": ["relay_room", "electrical_room", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.50, "runnerWeight": 0.50},
            {"zoneId": "f1_stellwerk", "floorIndex": 1, "rooms": ["break_room", "office_archive", "corridor", "storage_alcove"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.50, "runnerWeight": 0.50},
            {"zoneId": "f2_stellwerk", "floorIndex": 2, "rooms": ["signal_deck", "radio_room"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.45, "runnerWeight": 0.55},
        ],
    )

    # -------------------------------------------------------------------------
    # 4. Feld-Lazarett & Evakuierungs-Triage (9x6 = 18x12m, 1G, [ANTIDOT])
    # -------------------------------------------------------------------------
    p = pois["poi_feldlazarett"]
    t0, r0 = rect_grid(9, 6, "field_hospital")
    fill_room(r0, 0, 3, 2, 5, "triage_ward")
    fill_room(r0, 3, 3, 5, 4, "triage_airlock")
    fill_room(r0, 6, 3, 8, 5, "med_vault")
    fill_room(r0, 6, 0, 8, 2, "triage_supply")
    carve_outside(t0, r0, 3, 5, 5, 5)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "N", "Checkpoint-Achse (Norden)",
        _style(STYLE_MIL_MODULAR, heroLandmark=p.get("heroLandmark")),
        {
            "triage_airlock": room_def("Triage-Schleuse", "triage_airlock", "med_standard"),
            "triage_ward": room_def("Sichtung & Triage", "triage_ward", "med_high", antidote=True),
            "field_hospital": room_def("Behandlungs-Halle", "field_hospital", "med_high", antidote=True),
            "med_vault": room_def("Medikamenten-Safe", "med_vault", "med_high", antidote=True),
            "triage_supply": room_def("Sanitäts-Lager", "triage_supply", "med_standard"),
        },
        [{
            "floorIndex": 0, "code": "F0",
            "label": "EG (Triage-Schleuse, Behandlung & Medikamenten-Safe)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 4, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Triage-Schleuse Nord"},
                {"x": 0, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Rettungstor West"},
                {"x": 3, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Notausgang Süd"},
                {"x": 8, "z": 1, "dir": "E", "kind": "D_EXT", "label": "Lieferung Ost"},
                {"x": 1, "z": 5, "dir": "N", "kind": "WIN"},
                {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 4, "z": 0, "dir": "S", "kind": "WIN_BROKEN"},
                {"x": 7, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 8, "z": 4, "dir": "E", "kind": "WIN_BOARDED"},
                {"x": 7, "z": 5, "dir": "N", "kind": "WIN_BOARDED"},
                {"x": 3, "z": 3, "dir": "S", "kind": "OPEN"},
                {"x": 4, "z": 3, "dir": "S", "kind": "OPEN"},
                {"x": 3, "z": 4, "dir": "W", "kind": "D_INT"},
                {"x": 1, "z": 3, "dir": "S", "kind": "D_INT"},
                {"x": 5, "z": 4, "dir": "E", "kind": "D_INT"},
                {"x": 7, "z": 3, "dir": "S", "kind": "D_INT"},
                {"x": 5, "z": 1, "dir": "E", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 8, "z": 5, "kind": "LOOT_MED", "label": "Antidot-Tresor"},
                {"x": 0, "z": 5, "kind": "LOOT_MED", "label": "Triage-Gegenmittel"},
                {"x": 2, "z": 1, "kind": "LOOT_MED", "label": "OP-Medizinkiste"},
                {"x": 8, "z": 0, "kind": "LOOT_SUPPLY", "label": "Feldverbände"},
            ],
        }],
        [],
        [
            {"zoneId": "f0_laz_triage", "floorIndex": 0, "rooms": ["triage_airlock", "triage_ward", "field_hospital"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.55, "runnerWeight": 0.45},
            {"zoneId": "f0_laz_vault", "floorIndex": 0, "rooms": ["med_vault", "triage_supply"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # -------------------------------------------------------------------------
    # 5. Lokschuppen & Wartungsgrube Süd (10x6 = 20x12m, 1G)
    # -------------------------------------------------------------------------
    p = pois["poi_lokschuppen"]
    t0, r0 = rect_grid(10, 6, "loco_pit_bay")
    fill_room(r0, 7, 3, 9, 5, "tool_cage")
    fill_room(r0, 7, 0, 9, 2, "workshop_parts")
    carve_outside(t0, r0, 2, 5, 4, 5)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "N", "Bahnübergang Süd (Norden)",
        _style(STYLE_CLINKER_RAIL, heroLandmark=p.get("heroLandmark")),
        {
            "loco_pit_bay": room_def("Lok-Gruben-Halle", "loco_pit_bay", "supply"),
            "tool_cage": room_def("Werkzeugkammer", "tool_cage", "tech"),
            "workshop_parts": room_def("Ersatzteillager", "workshop_parts", "supply"),
        },
        [{
            "floorIndex": 0, "code": "F0",
            "label": "EG (2 Lok-Gruben, Werkzeugkammer & Ersatzteile)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 2, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Lok-Tor 1"},
                {"x": 4, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Lok-Tor 2"},
                {"x": 2, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Rangiertor Süd"},
                {"x": 9, "z": 1, "dir": "E", "kind": "D_EXT", "label": "Werkstatttor Ost"},
                {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                {"x": 0, "z": 5, "dir": "N", "kind": "WIN"},
                {"x": 6, "z": 5, "dir": "N", "kind": "WIN"},
                {"x": 8, "z": 5, "dir": "N", "kind": "WIN"},
                {"x": 9, "z": 4, "dir": "E", "kind": "WIN_BOARDED"},
                {"x": 4, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 8, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 6, "z": 4, "dir": "E", "kind": "D_INT"},
                {"x": 6, "z": 1, "dir": "E", "kind": "D_INT"},
                {"x": 8, "z": 3, "dir": "S", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 9, "z": 5, "kind": "LOOT_TECH", "label": "Spezialwerkzeug"},
                {"x": 9, "z": 0, "kind": "LOOT_SUPPLY", "label": "Lok-Ersatzteile"},
                {"x": 0, "z": 0, "kind": "LOOT_SUPPLY", "label": "Öl- & Munitionskiste"},
            ],
        }],
        [],
        [
            {"zoneId": "f0_lok_pits", "floorIndex": 0, "rooms": ["loco_pit_bay"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.55, "runnerWeight": 0.45},
            {"zoneId": "f0_lok_shop", "floorIndex": 0, "rooms": ["tool_cage", "workshop_parts"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # -------------------------------------------------------------------------
    # 6. Güterabfertigung & Zoll-Büro (9x6 = 18x12m, 2G)
    # -------------------------------------------------------------------------
    p = pois["poi_gueterabfertigung"]
    t0, r0 = rect_grid(9, 6, "corridor")
    t1, r1 = rect_grid(9, 6, "corridor")

    # F0
    fill_room(r0, 0, 1, 3, 5, "freight_bay")
    fill_room(r0, 2, 0, 3, 0, "freight_bay")
    fill_room(r0, 4, 0, 6, 2, "customs_office")
    fill_room(r0, 7, 0, 8, 2, "storage_alcove")
    fill_room(r0, 4, 3, 8, 4, "corridor")
    fill_room(r0, 4, 5, 8, 5, "stairwell")

    # F1
    fill_room(r1, 0, 3, 3, 5, "office_archive")
    fill_room(r1, 0, 1, 3, 2, "customs_office")
    fill_room(r1, 2, 0, 3, 0, "customs_office")
    fill_room(r1, 4, 0, 8, 2, "break_room")
    fill_room(r1, 4, 3, 8, 5, "corridor")

    carve_outside(t0, r0, 0, 0, 1, 0)
    carve_outside(t1, r1, 0, 0, 1, 0)

    stair, rails = apply_stair(
        t0, r0, t1, r1,
        entry_cell=(4, 5), direction="E", corridor_room="corridor",
        stair_id="main_stair", from_floor=0, to_floor=1,
        railing_rooms={"corridor"},
    )

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "Güter-Ladestraße (Westen)",
        _style(STYLE_CLINKER_RAIL, heroLandmark=p.get("heroLandmark")),
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur", "corridor"),
            "freight_bay": room_def("Frachtannahme", "freight_bay", "supply"),
            "customs_office": room_def("Zoll-Büro", "customs_office", "tech"),
            "storage_alcove": room_def("Zoll-Asservate", "storage_alcove", "tech"),
            "office_archive": room_def("Verwaltung & Archiv", "office_archive", "tech"),
            "break_room": room_def("Sozialraum", "break_room", "supply"),
        },
        [
            {
                "floorIndex": 0, "code": "F0",
                "label": "EG (Rampen-Nische, Frachtannahme & Zoll-Büro)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Frachtrampe West"},
                    {"x": 4, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Zoll-Eingang Süd"},
                    {"x": 8, "z": 3, "dir": "E", "kind": "D_EXT", "label": "Hofausgang Ost"},
                    {"x": 0, "z": 1, "dir": "S", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 6, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 8, "z": 1, "dir": "E", "kind": "WIN_BOARDED"},
                    {"x": 3, "z": 3, "dir": "E", "kind": "OPEN"},
                    {"x": 3, "z": 4, "dir": "E", "kind": "OPEN"},
                    {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 5, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 4, "z": 4, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 0, "z": 5, "kind": "LOOT_SUPPLY", "label": "Zoll-Pakete"},
                    {"x": 8, "z": 0, "kind": "LOOT_TECH", "label": "Asservaten-Tresor"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1",
                "label": "1. OG (Verwaltung, Archiv & Zoll-Leitung)",
                "tiles": t1, "roomGrid": r1,
                "openings": [
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 7, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 8, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 8, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 3, "z": 4, "dir": "E", "kind": "D_INT"},
                    {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 1, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 2, "dir": "N", "kind": "D_INT"},
                ] + rails,
                "anchors": [
                    {"x": 0, "z": 5, "kind": "LOOT_TECH", "label": "Zoll-Akten & Schlüssel"},
                    {"x": 8, "z": 0, "kind": "LOOT_SUPPLY", "label": "Pausen-Vorrat"},
                ],
            },
        ],
        [stair],
        [
            {"zoneId": "f0_abfertigung", "floorIndex": 0, "rooms": ["freight_bay", "customs_office", "storage_alcove", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45},
            {"zoneId": "f1_abfertigung", "floorIndex": 1, "rooms": ["office_archive", "customs_office", "break_room", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # -------------------------------------------------------------------------
    # 7. Militär-Munitionsdepot West (7x5 = 14x10m, 1G)
    # -------------------------------------------------------------------------
    p = pois["poi_munitionsdepot"]
    t0, r0 = rect_grid(7, 5, "security_airlock")
    fill_room(r0, 3, 0, 6, 2, "ammo_bunker")
    fill_room(r0, 0, 3, 3, 4, "armory")
    fill_room(r0, 4, 3, 6, 4, "guard_room")
    carve_outside(t0, r0, 0, 0, 1, 0)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Checkpoint-Hof (Süden)",
        _style(STYLE_BUNKER, heroLandmark=p.get("heroLandmark")),
        {
            "security_airlock": room_def("Blast-Schleuse", "security_airlock", "supply"),
            "ammo_bunker": room_def("Munitions-Bunker", "ammo_bunker", "weapon_high"),
            "armory": room_def("Waffenkammer", "armory", "weapon_high"),
            "guard_room": room_def("Wachraum", "guard_room", "tech"),
        },
        [{
            "floorIndex": 0, "code": "F0",
            "label": "EG (Blast-Schleuse, Munitions-Bunker & Waffenkammer)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 2, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Blast-Tor Süd"},
                {"x": 6, "z": 4, "dir": "E", "kind": "D_EXT", "label": "Notausgang Ost"},
                {"x": 0, "z": 2, "dir": "W", "kind": "WIN_BOARDED"},
                {"x": 4, "z": 0, "dir": "S", "kind": "WIN_BOARDED"},
                {"x": 6, "z": 1, "dir": "E", "kind": "WIN_BOARDED"},
                {"x": 2, "z": 4, "dir": "N", "kind": "WIN"},
                {"x": 5, "z": 4, "dir": "N", "kind": "WIN"},
                {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                {"x": 1, "z": 2, "dir": "N", "kind": "D_INT"},
                {"x": 3, "z": 3, "dir": "E", "kind": "D_INT"},
                {"x": 5, "z": 2, "dir": "N", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 6, "z": 0, "kind": "LOOT_SUPPLY", "label": "Munitions-Paletten"},
                {"x": 0, "z": 4, "kind": "LOOT_SUPPLY", "label": "Waffen-Racks"},
                {"x": 4, "z": 4, "kind": "LOOT_TECH", "label": "Taktik-Koffer"},
            ],
        }],
        [],
        [
            {"zoneId": "f0_depot_bunker", "floorIndex": 0, "rooms": ["ammo_bunker", "armory"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.45, "runnerWeight": 0.55},
            {"zoneId": "f0_depot_guard", "floorIndex": 0, "rooms": ["security_airlock", "guard_room"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.45, "runnerWeight": 0.55},
        ],
    )

    # -------------------------------------------------------------------------
    # 8. Sanitäts-Waggon-Station Ost (7x5 = 14x10m, 1G, [ANTIDOT])
    # -------------------------------------------------------------------------
    p = pois["poi_sanitaets_station_ost"]
    t0, r0 = rect_grid(7, 5, "triage_ward")
    fill_room(r0, 4, 0, 4, 2, "triage_supply")
    fill_room(r0, 5, 1, 6, 2, "triage_supply")
    fill_room(r0, 0, 3, 3, 4, "break_room")
    fill_room(r0, 4, 3, 6, 4, "triage_airlock")
    carve_outside(t0, r0, 5, 0, 6, 0)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "Güter-Ladestraße Ost (Westen)",
        _style(STYLE_MIL_MODULAR, heroLandmark=p.get("heroLandmark")),
        {
            "triage_ward": room_def("Triage-Raum", "triage_ward", "med_high", antidote=True),
            "triage_supply": room_def("Not-Lager", "triage_supply", "med_standard", antidote=True),
            "break_room": room_def("Aufenthalt", "break_room", "supply"),
            "triage_airlock": room_def("Schleuse", "triage_airlock", "med_standard"),
        },
        [{
            "floorIndex": 0, "code": "F0",
            "label": "EG (Bahnsteig-Nische, Triage-Raum & Not-Lager)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 0, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Bahnsteig West"},
                {"x": 5, "z": 1, "dir": "S", "kind": "D_EXT", "label": "Rampen-Tür Süd"},
                {"x": 5, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Zugang Nord"},
                {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                {"x": 2, "z": 4, "dir": "N", "kind": "WIN"},
                {"x": 6, "z": 3, "dir": "E", "kind": "WIN"},
                {"x": 6, "z": 1, "dir": "E", "kind": "WIN_BROKEN"},
                {"x": 3, "z": 2, "dir": "E", "kind": "D_INT"},
                {"x": 1, "z": 2, "dir": "N", "kind": "D_INT"},
                {"x": 3, "z": 3, "dir": "E", "kind": "D_INT"},
                {"x": 5, "z": 2, "dir": "N", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 2, "z": 0, "kind": "LOOT_MED", "label": "Not-Antidot"},
                {"x": 6, "z": 2, "kind": "LOOT_MED", "label": "Med-Kühlbox"},
                {"x": 0, "z": 4, "kind": "LOOT_SUPPLY", "label": "Sanitäts-Proviant"},
            ],
        }],
        [],
        [
            {"zoneId": "f0_san_ost", "floorIndex": 0, "rooms": ["triage_ward", "triage_supply", "break_room", "triage_airlock"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # -------------------------------------------------------------------------
    # 9. Container-Umschlag & Kranwache (7x5 = 14x10m, 1G)
    # -------------------------------------------------------------------------
    p = pois["poi_container_kranwache"]
    t0, r0 = rect_grid(7, 5, "freight_bay")
    fill_room(r0, 3, 2, 6, 4, "control_room")
    fill_room(r0, 3, 0, 6, 1, "guard_room")
    carve_outside(t0, r0, 0, 4, 1, 4)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "N", "Container-Terminal (Norden)",
        _style(STYLE_INDUSTRIAL_CORR, heroLandmark=p.get("heroLandmark")),
        {
            "control_room": room_def("Kran-Leitstand", "control_room", "tech"),
            "freight_bay": room_def("Lager-Bucht", "freight_bay", "supply"),
            "guard_room": room_def("Wach-Nische", "guard_room", "supply"),
        },
        [{
            "floorIndex": 0, "code": "F0",
            "label": "EG (Kran-Leitstand, Lager-Bucht & Wach-Nische)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 4, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Leitstand Nord"},
                {"x": 0, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Lager-Tor West"},
                {"x": 5, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Wach-Ausgang Süd"},
                {"x": 3, "z": 4, "dir": "N", "kind": "WIN_SHOP"},
                {"x": 5, "z": 4, "dir": "N", "kind": "WIN_SHOP"},
                {"x": 6, "z": 3, "dir": "E", "kind": "WIN"},
                {"x": 6, "z": 1, "dir": "E", "kind": "WIN"},
                {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 0, "z": 3, "dir": "N", "kind": "WIN"},
                {"x": 2, "z": 3, "dir": "E", "kind": "D_INT"},
                {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                {"x": 4, "z": 2, "dir": "S", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 6, "z": 4, "kind": "LOOT_TECH", "label": "Kran-Steuerung"},
                {"x": 0, "z": 3, "kind": "LOOT_SUPPLY", "label": "Terminal-Kisten"},
                {"x": 6, "z": 0, "kind": "LOOT_SUPPLY", "label": "Wach-Ausrüstung"},
            ],
        }],
        [],
        [
            {"zoneId": "f0_kranwache", "floorIndex": 0, "rooms": ["control_room", "freight_bay", "guard_room"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # -------------------------------------------------------------------------
    # 10. Bahnübergang-Wachposten Süd (6x4 = 12x8m, 1G)
    # -------------------------------------------------------------------------
    p = pois["poi_bahnuebergang_wache"]
    t0, r0 = rect_grid(6, 4, "guard_room")
    fill_room(r0, 1, 3, 3, 3, "guard_airlock")
    fill_room(r0, 3, 2, 3, 2, "guard_airlock")
    fill_room(r0, 3, 0, 5, 1, "storage_alcove")
    fill_room(r0, 4, 2, 5, 3, "storage_alcove")
    carve_outside(t0, r0, 0, 3, 0, 3)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "N", "Bahnübergang Süd (Norden)",
        _style(STYLE_BUNKER, heroLandmark=p.get("heroLandmark")),
        {
            "guard_room": room_def("Schrankenwärter", "guard_room", "supply"),
            "guard_airlock": room_def("Wach-Schleuse", "guard_airlock", "supply"),
            "storage_alcove": room_def("Munition / Proviant", "storage_alcove", "supply"),
        },
        [{
            "floorIndex": 0, "code": "F0",
            "label": "EG (Schrankenwärter, Schleuse & Kammer)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 2, "z": 3, "dir": "N", "kind": "D_EXT", "label": "Schranken-Tür Nord"},
                {"x": 5, "z": 2, "dir": "E", "kind": "D_EXT", "label": "Posten-Tür Ost"},
                {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 4, "z": 0, "dir": "S", "kind": "WIN_BOARDED"},
                {"x": 4, "z": 3, "dir": "N", "kind": "WIN"},
                {"x": 1, "z": 2, "dir": "N", "kind": "D_INT"},
                {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                {"x": 3, "z": 2, "dir": "E", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 0, "z": 0, "kind": "LOOT_TECH", "label": "Schranken-Pult"},
                {"x": 5, "z": 0, "kind": "LOOT_SUPPLY", "label": "Munition & Proviant"},
            ],
        }],
        [],
        [
            {"zoneId": "f0_wache_sued", "floorIndex": 0, "rooms": ["guard_room", "guard_airlock", "storage_alcove"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    return out


# =============================================================================
# 3 Reusable Sector 05 Archetypes
# =============================================================================

def define_archetypes() -> list[tuple[str, dict]]:
    defs: list[tuple[str, dict]] = []

    # 1. Militär-Baracke (6x4 = 12x8m, 1G, military_archetype)
    t0, r0 = rect_grid(6, 4, "barracks_dorm")
    fill_room(r0, 3, 0, 5, 1, "guard_room")
    fill_room(r0, 3, 2, 5, 3, "armory")
    carve_outside(t0, r0, 0, 0, 0, 0)
    defs.append((
        "building_archetype_militaer_baracke.json",
        make_archetype(
            "building_archetype_militaer_baracke", "arch_militaer_baracke",
            "Militär-Baracke & Wache", "military_archetype",
            6, 4, "S", "Lagergasse (Süden)",
            _style(STYLE_MIL_MODULAR, roofStyle="industrial_shed"),
            {
                "barracks_dorm": room_def("Mannschaftsraum", "barracks_dorm", "supply"),
                "guard_room": room_def("Wachkammer", "guard_room", "supply"),
                "armory": room_def("Waffenkammer", "armory", "weapon_high"),
            },
            [{
                "floorIndex": 0, "code": "F0",
                "label": "EG (Eingangs-Nische, Mannschaft & Wach-/Waffenkammer)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 1, "z": 0, "dir": "W", "kind": "D_EXT", "label": "Eingang SW"},
                    {"x": 4, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Wachtür Süd"},
                    {"x": 5, "z": 3, "dir": "E", "kind": "D_EXT", "label": "Hintertür Ost"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 3, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 3, "dir": "N", "kind": "WIN_BOARDED"},
                    {"x": 5, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 3, "dir": "E", "kind": "D_INT"},
                    {"x": 4, "z": 1, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 0, "z": 3, "kind": "LOOT_SUPPLY", "label": "Spind-Vorräte", "householdLoot": True},
                    {"x": 5, "z": 2, "kind": "LOOT_TECH", "label": "Funk & Munition", "householdLoot": True},
                ],
            }],
            [], 0, 2, 0.35,
            [
                {"zoneId": "f0_baracke", "floorIndex": 0, "rooms": ["barracks_dorm", "guard_room", "armory"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.50, "runnerWeight": 0.50},
            ],
        ),
    ))

    # 2. Weichenwärter- & Gleis-Schuppen (5x4 = 10x8m, 1G, industrial_archetype)
    t0, r0 = rect_grid(5, 4, "workshop_parts")
    fill_room(r0, 3, 0, 4, 2, "relay_room")
    fill_room(r0, 3, 3, 3, 3, "relay_room")
    carve_outside(t0, r0, 4, 3, 4, 3)
    defs.append((
        "building_archetype_bahn_schuppen.json",
        make_archetype(
            "building_archetype_bahn_schuppen", "arch_bahn_schuppen",
            "Gleis- & Weichenschuppen", "industrial_archetype",
            5, 4, "W", "Gleisweg (Westen)",
            _style(STYLE_CLINKER_RAIL, roofStyle="industrial_shed"),
            {
                "workshop_parts": room_def("Werkstattraum", "workshop_parts", "supply"),
                "relay_room": room_def("Schaltkammer", "relay_room", "tech"),
            },
            [{
                "floorIndex": 0, "code": "F0",
                "label": "EG (Laderampen-Nische, Werkstatt & Schaltkammer)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Werkstatt-Tor West"},
                    {"x": 3, "z": 3, "dir": "E", "kind": "D_EXT", "label": "Laderampe NO"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Techniktür Süd"},
                    {"x": 1, "z": 3, "dir": "N", "kind": "WIN"},
                    {"x": 4, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN_BOARDED"},
                    {"x": 2, "z": 2, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 0, "z": 3, "kind": "LOOT_SUPPLY", "label": "Gleis-Werkzeug", "householdLoot": True},
                    {"x": 4, "z": 0, "kind": "LOOT_TECH", "label": "Weichen-Relais", "householdLoot": True},
                ],
            }],
            [], 0, 1, 0.25,
            [
                {"zoneId": "f0_bahn_schuppen", "floorIndex": 0, "rooms": ["workshop_parts", "relay_room"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.65, "runnerWeight": 0.35},
            ],
        ),
    ))

    # 3. Seecontainer-Unterstand (5x3 = 10x6m, 1G, military_archetype — reused in Sector 06!)
    t0, r0 = rect_grid(5, 3, "container_interior")
    fill_room(r0, 3, 0, 4, 2, "storage_alcove")
    carve_outside(t0, r0, 0, 0, 0, 0)
    defs.append((
        "building_archetype_container_bunker.json",
        make_archetype(
            "building_archetype_container_bunker", "arch_container_bunker",
            "Seecontainer-Unterstand", "military_archetype",
            5, 3, "W", "Container-Gasse (Westen)",
            _style(STYLE_INDUSTRIAL_CORR, roofStyle="industrial_flat"),
            {
                "container_interior": room_def("Container-Unterstand", "container_interior", "supply"),
                "storage_alcove": room_def("Lager-Kammer", "storage_alcove", "supply"),
            },
            [{
                "floorIndex": 0, "code": "F0",
                "label": "EG (Schleuse, Container-Innenraum & Lager)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 1, "z": 0, "dir": "W", "kind": "D_EXT", "label": "Container-Schleuse"},
                    {"x": 4, "z": 1, "dir": "E", "kind": "D_EXT", "label": "Notausgang Ost"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN_BOARDED"},
                    {"x": 2, "z": 2, "dir": "N", "kind": "WIN"},
                    {"x": 4, "z": 0, "dir": "S", "kind": "WIN_BOARDED"},
                    {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 3, "z": 2, "kind": "LOOT_SUPPLY", "label": "Militär-Kiste", "householdLoot": True},
                ],
            }],
            [], 0, 1, 0.25,
            [
                {"zoneId": "f0_container", "floorIndex": 0, "rooms": ["container_interior", "storage_alcove"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.60, "runnerWeight": 0.40},
            ],
        ),
    ))

    return defs
