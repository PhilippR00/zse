"""
ZSE WorldGen — Sector 04: St. Elisabeth Klinik & Gewerbe (Pipeline v4)
Authoring module exporting:
  - build_pois(world, meta) -> dict[str, dict]  (10 POIs, incl. 2 true 3G buildings F0/F1/F2)
  - define_archetypes() -> list[tuple[str, dict]] (5 new Sector 04 archetypes)

Strict 2m grid, floorHeightMeters = 3.5, consistent carve_outside footprints across all floors,
collision-free dog-leg 3G stairwells, anti-camping exterior doors, DoorClearanceZone /
StairClearance compliance (BUG-028), and concise German room labels.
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
# Shared style palettes (using canonical repository Mat_* identifiers)
# =============================================================================

STYLE_HOSPITAL_MAIN = {
    "groundExteriorMaterial": "Mat_Plaster_OldTownCream",
    "upperExteriorMaterial": "Mat_Plaster_OldTownCream",
    "interiorWallMaterial": "Mat_Interior_WallPlaster",
    "floorMaterial": "Mat_Interior_FloorTile",
    "roofStyle": "flat_parapet",
    "roofMaterial": "Mat_Roof_BitumenFlat",
    "windowFrameMaterial": "Mat_Trim_WhitePVC",
    "facadeAccents": {"gutters": True, "downspouts": True, "beltCornice": True, "entranceCanopy": True},
    "heroLandmark": "Klinik_MainEmergencyCanopy",
}

STYLE_HOSPITAL_NORTH = {
    **STYLE_HOSPITAL_MAIN,
    "upperExteriorMaterial": "Mat_Plaster_MutedSage",
    "heroLandmark": "Klinik_SkybridgeNorth",
}

STYLE_PATHOLOGY = {
    "groundExteriorMaterial": "Mat_Concrete",
    "upperExteriorMaterial": "Mat_Plaster_OldTownCream",
    "interiorWallMaterial": "Mat_Interior_WallPlaster",
    "floorMaterial": "Mat_Interior_FloorTile",
    "roofStyle": "flat_parapet",
    "roofMaterial": "Mat_Roof_BitumenFlat",
    "windowFrameMaterial": "Mat_MetalDark",
    "facadeAccents": {"gutters": True, "downspouts": True, "beltCornice": True},
    "heroLandmark": "Klinik_BiohazardWing",
}

STYLE_HOSPITAL_PHARMACY = {
    "groundExteriorMaterial": "Mat_Plaster_MutedSage",
    "upperExteriorMaterial": "Mat_Plaster_OldTownCream",
    "interiorWallMaterial": "Mat_Interior_WallSage",
    "floorMaterial": "Mat_Interior_FloorTile",
    "roofStyle": "flat_parapet",
    "roofMaterial": "Mat_Roof_BitumenFlat",
    "windowFrameMaterial": "Mat_Trim_WhitePVC",
    "facadeAccents": {"gutters": True, "downspouts": True, "entranceCanopy": True},
    "heroLandmark": None,
}

STYLE_INDUSTRIAL = {
    "groundExteriorMaterial": "Mat_CorrugatedMetal",
    "upperExteriorMaterial": "Mat_CorrugatedMetal",
    "interiorWallMaterial": "Mat_Concrete",
    "floorMaterial": "Mat_Interior_FloorConcrete",
    "roofStyle": "industrial_flat",
    "roofMaterial": "Mat_Roof_BitumenFlat",
    "windowFrameMaterial": "Mat_MetalDark",
    "facadeAccents": {"gutters": True, "downspouts": True},
    "heroLandmark": "Gewerbe_LoadingDock",
}

STYLE_CONCRETE_UTILITY = {
    "groundExteriorMaterial": "Mat_Concrete",
    "upperExteriorMaterial": "Mat_Concrete",
    "interiorWallMaterial": "Mat_Interior_WallPlaster",
    "floorMaterial": "Mat_Interior_FloorConcrete",
    "roofStyle": "industrial_flat",
    "roofMaterial": "Mat_Roof_BitumenFlat",
    "windowFrameMaterial": "Mat_MetalDark",
    "facadeAccents": {"downspouts": True},
    "heroLandmark": None,
}

STYLE_PLASTER_MODERN = {
    "groundExteriorMaterial": "Mat_Plaster_WarmSand",
    "upperExteriorMaterial": "Mat_Plaster_OldTownCream",
    "interiorWallMaterial": "Mat_Interior_WallWarm",
    "floorMaterial": "Mat_Interior_FloorTile",
    "roofStyle": "flat_parapet",
    "roofMaterial": "Mat_Roof_BitumenFlat",
    "windowFrameMaterial": "Mat_Trim_WhitePVC",
    "facadeAccents": {"gutters": True, "downspouts": True, "beltCornice": True},
    "heroLandmark": None,
}


# =============================================================================
# 10 Sector 04 POIs (incl. 2 real 3-floor buildings: F0 / F1 / F2)
# =============================================================================

def build_pois(world: dict, meta: dict) -> dict[str, dict]:
    pois = {p["id"]: p for p in world["pois"]}
    pads = {k: float(v["padElevationMeters"]) for k, v in meta["pois"].items()}
    sid = world["sectorId"]
    out: dict[str, dict] = {}

    # -------------------------------------------------------------------------
    # 1. poi_klinik_hauptbau (30x16 m = 15x8, 3G: F0/F1/F2, [ANTIDOT])
    #    South RTW ambulance recess (5..9, 0), 2 congruent dog-leg stairwells
    #    West (x=0..4, z=6..7) & East (x=10..14, z=6..7).
    # -------------------------------------------------------------------------
    p = pois["poi_klinik_hauptbau"]
    t0, r0 = rect_grid(15, 8, "corridor")
    t1, r1 = rect_grid(15, 8, "corridor")
    t2, r2 = rect_grid(15, 8, "corridor")

    # F0: Notaufnahme, RTW-Nische, Schockraum, Triage, Anmeldung, Röntgen, Wartebereich
    fill_room(r0, 0, 0, 2, 3, "shock_room")
    fill_room(r0, 3, 0, 4, 3, "triage_airlock")
    fill_room(r0, 5, 1, 9, 3, "er_foyer")
    fill_room(r0, 10, 0, 11, 3, "reception")
    fill_room(r0, 12, 0, 14, 3, "xray_room")
    fill_room(r0, 0, 4, 14, 5, "corridor")
    fill_room(r0, 0, 7, 4, 7, "storage_alcove")
    fill_room(r0, 5, 6, 9, 7, "clinic_waiting")
    fill_room(r0, 10, 7, 14, 7, "pharmacy_storage")

    # F1: Bettenstation, Behandlung, Tagesraum, Schwestern-Stützpunkt, Med-Lager
    fill_room(r1, 0, 0, 4, 4, "hospital_ward")
    fill_room(r1, 5, 1, 9, 4, "waiting_lounge")
    fill_room(r1, 10, 0, 12, 4, "clinic_exam")
    fill_room(r1, 13, 0, 14, 4, "pharmacy_storage")
    fill_room(r1, 0, 5, 14, 5, "corridor")
    fill_room(r1, 5, 6, 9, 7, "reception")
    fill_room(r1, 0, 6, 4, 7, "corridor")
    fill_room(r1, 10, 6, 14, 7, "corridor")

    # F2: Intensivstation (Antidot), Isolation (Antidot), Labor/Med-Depot, Archiv
    fill_room(r2, 0, 0, 4, 5, "icu_ward")
    fill_room(r2, 5, 1, 9, 5, "isolation_room")
    fill_room(r2, 10, 0, 12, 5, "pharmacy_storage")
    fill_room(r2, 13, 0, 14, 5, "office_archive")
    fill_room(r2, 0, 6, 14, 6, "corridor")
    fill_room(r2, 5, 7, 9, 7, "clinic_lab")
    fill_room(r2, 0, 7, 4, 7, "corridor")
    fill_room(r2, 10, 7, 14, 7, "corridor")

    for t, r in ((t0, r0), (t1, r1), (t2, r2)):
        carve_outside(t, r, 5, 0, 9, 0)

    # Apply F1->F2 BEFORE F0->F1 so F0->F1 railings never target F1 STAIR_RUN / SOLID cells
    sw12, rails_w2 = apply_stair(
        t1, r1, t2, r2, (4, 7), "W", "corridor",
        stair_id="stair_west_12", from_floor=1, to_floor=2,
        railing_rooms={"corridor"},
    )
    se12, rails_e2 = apply_stair(
        t1, r1, t2, r2, (10, 7), "E", "corridor",
        stair_id="stair_east_12", from_floor=1, to_floor=2,
        railing_rooms={"corridor"},
    )
    sw01, rails_w1 = apply_stair(
        t0, r0, t1, r1, (0, 6), "E", "corridor",
        stair_id="stair_west_01", from_floor=0, to_floor=1,
        railing_rooms={"corridor"},
    )
    se01, rails_e1 = apply_stair(
        t0, r0, t1, r1, (14, 6), "W", "corridor",
        stair_id="stair_east_01", from_floor=0, to_floor=1,
        railing_rooms={"corridor"},
    )

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Notaufnahme-Vorplatz (Süden)",
        STYLE_HOSPITAL_MAIN,
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur", "corridor"),
            "er_foyer": room_def("Notaufnahme-Foyer", "er_foyer", "med_standard"),
            "shock_room": room_def("Schockraum", "shock_room", "med_high", antidote=True),
            "triage_airlock": room_def("Triage-Schleuse", "triage_airlock", "med_standard"),
            "reception": room_def("Anmeldung", "reception", "med_standard"),
            "xray_room": room_def("Röntgen", "xray_room", "tech"),
            "clinic_waiting": room_def("Wartebereich", "clinic_waiting", "med_standard"),
            "storage_alcove": room_def("Gerätelager", "storage_alcove", "supply"),
            "pharmacy_storage": room_def("Med-Depot", "pharmacy_storage", "med_high", antidote=True),
            "hospital_ward": room_def("Bettenstation", "hospital_ward", "med_standard"),
            "waiting_lounge": room_def("Tagesraum", "waiting_lounge", "supply"),
            "clinic_exam": room_def("Behandlung", "clinic_exam", "med_high", antidote=True),
            "icu_ward": room_def("Intensivstation", "icu_ward", "med_high", antidote=True),
            "isolation_room": room_def("Isolation", "isolation_room", "med_high", antidote=True),
            "clinic_lab": room_def("Labor-Depot", "clinic_lab", "med_high", antidote=True),
            "office_archive": room_def("Stationsleitung", "office_archive", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Notaufnahme, RTW-Nische, Schockraum & Röntgen)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 7, "z": 1, "dir": "S", "kind": "D_EXT", "label": "RTW-Einfahrt"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "D_EXT", "label": "West-Ausgang"},
                    {"x": 14, "z": 4, "dir": "E", "kind": "D_EXT", "label": "Ost-Ausgang"},
                    {"x": 7, "z": 7, "dir": "N", "kind": "D_EXT", "label": "Nord-Zugang"},
                    {"x": 5, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 6, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 8, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 9, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 11, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 13, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 6, "dir": "W", "kind": "WIN"},
                    {"x": 14, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 14, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 14, "z": 6, "dir": "E", "kind": "WIN"},
                    {"x": 2, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 9, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 12, "z": 7, "dir": "N", "kind": "WIN"},
                    # Interior circulation
                    {"x": 4, "z": 2, "dir": "E", "kind": "OPEN"},
                    {"x": 2, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 1, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 3, "dir": "N", "kind": "OPEN"},
                    {"x": 7, "z": 3, "dir": "N", "kind": "OPEN"},
                    {"x": 8, "z": 3, "dir": "N", "kind": "OPEN"},
                    {"x": 9, "z": 2, "dir": "E", "kind": "OPEN"},
                    {"x": 10, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 11, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 13, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 5, "dir": "N", "kind": "OPEN"},
                    {"x": 8, "z": 5, "dir": "N", "kind": "OPEN"},
                    {"x": 4, "z": 7, "dir": "E", "kind": "D_INT"},
                    {"x": 10, "z": 7, "dir": "W", "kind": "D_INT"},
                    {"x": 0, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 14, "z": 5, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 1, "kind": "LOOT_MED", "label": "Schockraum-Medkit"},
                    {"x": 13, "z": 1, "kind": "LOOT_TECH", "label": "Röntgen-Konsole"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. OG (Bettenstation, Behandlung & Stützpunkt)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails_w1 + rails_e1 + [
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 6, "z": 1, "dir": "S", "kind": "WIN"},
                    {"x": 8, "z": 1, "dir": "S", "kind": "WIN"},
                    {"x": 11, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 13, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 14, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 14, "z": 3, "dir": "E", "kind": "WIN"},
                    {"x": 5, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 7, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 9, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 4, "z": 6, "dir": "N", "kind": "D_INT"},
                    {"x": 10, "z": 6, "dir": "N", "kind": "D_INT"},
                    {"x": 2, "z": 4, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 4, "dir": "N", "kind": "OPEN"},
                    {"x": 8, "z": 4, "dir": "N", "kind": "OPEN"},
                    {"x": 11, "z": 4, "dir": "N", "kind": "D_INT"},
                    {"x": 13, "z": 4, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 5, "dir": "N", "kind": "OPEN"},
                    {"x": 8, "z": 5, "dir": "N", "kind": "OPEN"},
                ],
                "anchors": [
                    {"x": 1, "z": 1, "kind": "LOOT_MED", "label": "Stations-Medizin"},
                ],
            },
            {
                "floorIndex": 2, "code": "F2", "label": "2. OG (Intensivstation, Isolation & Labor-Depot)",
                "tiles": t2, "roomGrid": r2,
                "openings": rails_w2 + rails_e2 + [
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 6, "z": 1, "dir": "S", "kind": "WIN"},
                    {"x": 8, "z": 1, "dir": "S", "kind": "WIN"},
                    {"x": 11, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 13, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 14, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 14, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 6, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 8, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 2, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 11, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 13, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 7, "z": 6, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 1, "kind": "LOOT_MED", "label": "ICU-Gegenmittel"},
                ],
            },
        ],
        [sw01, sw12, se01, se12],
        [
            {"zoneId": "f0_er", "floorIndex": 0, "rooms": ["er_foyer", "shock_room", "triage_airlock", "reception", "xray_room", "clinic_waiting"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.50, "runnerWeight": 0.50},
            {"zoneId": "f1_ward", "floorIndex": 1, "rooms": ["hospital_ward", "waiting_lounge", "clinic_exam", "reception", "pharmacy_storage"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.50, "runnerWeight": 0.50},
            {"zoneId": "f2_icu", "floorIndex": 2, "rooms": ["icu_ward", "isolation_room", "clinic_lab", "pharmacy_storage", "office_archive"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.45, "runnerWeight": 0.55},
        ],
    )

    # -------------------------------------------------------------------------
    # 2. poi_klinik_nordfluegel (28x16 m = 14x8, 3G: F0/F1/F2, [ANTIDOT])
    #    South Skybridge recess (5..8, 0), 2 congruent dog-leg stairwells
    #    West (x=0..4, z=6..7) & East (x=9..13, z=6..7).
    # -------------------------------------------------------------------------
    p = pois["poi_klinik_nordfluegel"]
    t0, r0 = rect_grid(14, 8, "corridor")
    t1, r1 = rect_grid(14, 8, "corridor")
    t2, r2 = rect_grid(14, 8, "corridor")

    # F0: Skybridge-Foyer, Bettenzimmer, Bettenhaus-Korridore, Tagesraum
    fill_room(r0, 0, 0, 4, 3, "hospital_ward")
    fill_room(r0, 5, 1, 8, 3, "entry_hall")
    fill_room(r0, 9, 0, 13, 3, "hospital_ward_b")
    fill_room(r0, 0, 4, 13, 5, "corridor")
    fill_room(r0, 0, 7, 4, 7, "storage_alcove")
    fill_room(r0, 5, 6, 8, 7, "waiting_lounge")
    fill_room(r0, 9, 7, 13, 7, "bathroom")

    # F1: OP-Säle (Antidot), Sterilisation, Aufwachraum
    fill_room(r1, 0, 0, 4, 4, "operating_room")
    fill_room(r1, 5, 1, 8, 4, "recovery_ward")
    fill_room(r1, 9, 0, 13, 4, "operating_room_b")
    fill_room(r1, 0, 5, 13, 5, "corridor")
    fill_room(r1, 5, 6, 8, 7, "sterilization")
    fill_room(r1, 0, 6, 4, 7, "corridor")
    fill_room(r1, 9, 6, 13, 7, "corridor")

    # F2: Chefarzt-Flügel, Diagnostik-Labor, Archiv
    fill_room(r2, 0, 0, 4, 5, "chief_office")
    fill_room(r2, 5, 1, 8, 5, "clinic_lab")
    fill_room(r2, 9, 0, 13, 5, "office_archive")
    fill_room(r2, 0, 6, 13, 6, "corridor")
    fill_room(r2, 5, 7, 8, 7, "storage_alcove")
    fill_room(r2, 0, 7, 4, 7, "corridor")
    fill_room(r2, 9, 7, 13, 7, "corridor")

    for t, r in ((t0, r0), (t1, r1), (t2, r2)):
        carve_outside(t, r, 5, 0, 8, 0)

    nw12, nrails_w2 = apply_stair(
        t1, r1, t2, r2, (4, 7), "W", "corridor",
        stair_id="stair_west_12", from_floor=1, to_floor=2,
        railing_rooms={"corridor"},
    )
    ne12, nrails_e2 = apply_stair(
        t1, r1, t2, r2, (9, 7), "E", "corridor",
        stair_id="stair_east_12", from_floor=1, to_floor=2,
        railing_rooms={"corridor"},
    )
    nw01, nrails_w1 = apply_stair(
        t0, r0, t1, r1, (0, 6), "E", "corridor",
        stair_id="stair_west_01", from_floor=0, to_floor=1,
        railing_rooms={"corridor"},
    )
    ne01, nrails_e1 = apply_stair(
        t0, r0, t1, r1, (13, 6), "W", "corridor",
        stair_id="stair_east_01", from_floor=0, to_floor=1,
        railing_rooms={"corridor"},
    )

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Skybridge-Hof (Süden)",
        STYLE_HOSPITAL_NORTH,
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur", "corridor"),
            "entry_hall": room_def("Skybridge-Foyer", "entry_hall", "med_standard"),
            "hospital_ward": room_def("Bettenstation West", "hospital_ward", "med_standard"),
            "hospital_ward_b": room_def("Bettenstation Ost", "hospital_ward", "med_standard"),
            "waiting_lounge": room_def("Tagesraum", "waiting_lounge", "supply"),
            "storage_alcove": room_def("Aktenlager", "storage_alcove", "supply"),
            "bathroom": room_def("Bad / Wäsche", "bathroom"),
            "operating_room": room_def("OP-Saal 1", "operating_room", "med_high", antidote=True),
            "operating_room_b": room_def("OP-Saal 2", "operating_room", "med_high", antidote=True),
            "recovery_ward": room_def("Aufwachraum", "hospital_ward", "med_standard"),
            "sterilization": room_def("Sterilisation", "sterilization", "med_high"),
            "chief_office": room_def("Chefarzt-Flügel", "chief_office", "tech"),
            "clinic_lab": room_def("Diagnostik-Labor", "clinic_lab", "med_high", antidote=True),
            "office_archive": room_def("Klinik-Archiv", "office_archive", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Skybridge-Foyer, Korridore & Bettenzimmer)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 6, "z": 1, "dir": "S", "kind": "D_EXT", "label": "Skybridge-Portal"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "D_EXT", "label": "West-Ausgang"},
                    {"x": 13, "z": 4, "dir": "E", "kind": "D_EXT", "label": "Ost-Ausgang"},
                    {"x": 7, "z": 7, "dir": "N", "kind": "D_EXT", "label": "Nord-Ausgang"},
                    {"x": 5, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 7, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 8, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 10, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 12, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 13, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 13, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 2, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 5, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 11, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 2, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 3, "dir": "N", "kind": "OPEN"},
                    {"x": 7, "z": 3, "dir": "N", "kind": "OPEN"},
                    {"x": 11, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 5, "dir": "N", "kind": "OPEN"},
                    {"x": 7, "z": 5, "dir": "N", "kind": "OPEN"},
                    {"x": 4, "z": 7, "dir": "E", "kind": "D_INT"},
                    {"x": 9, "z": 7, "dir": "W", "kind": "D_INT"},
                    {"x": 0, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 13, "z": 5, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 1, "kind": "LOOT_MED", "label": "Notfall-Wagen"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. OG (OP-Säle, Sterilisation & Aufwachraum)",
                "tiles": t1, "roomGrid": r1,
                "openings": nrails_w1 + nrails_e1 + [
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 6, "z": 1, "dir": "S", "kind": "WIN"},
                    {"x": 7, "z": 1, "dir": "S", "kind": "WIN"},
                    {"x": 10, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 12, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 13, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 5, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 8, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 4, "z": 6, "dir": "N", "kind": "D_INT"},
                    {"x": 9, "z": 6, "dir": "N", "kind": "D_INT"},
                    {"x": 2, "z": 4, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 4, "dir": "N", "kind": "OPEN"},
                    {"x": 7, "z": 4, "dir": "N", "kind": "OPEN"},
                    {"x": 11, "z": 4, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 5, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 1, "kind": "LOOT_MED", "label": "OP-Antidot-Schrank"},
                    {"x": 7, "z": 7, "kind": "LOOT_SUPPLY", "label": "OP-Besteck"},
                ],
            },
            {
                "floorIndex": 2, "code": "F2", "label": "2. OG (Chefarzt-Flügel, Diagnostik & Archiv)",
                "tiles": t2, "roomGrid": r2,
                "openings": nrails_w2 + nrails_e2 + [
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 6, "z": 1, "dir": "S", "kind": "WIN"},
                    {"x": 7, "z": 1, "dir": "S", "kind": "WIN"},
                    {"x": 10, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 12, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 13, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 13, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 6, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 2, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 11, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 7, "z": 6, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 12, "z": 1, "kind": "LOOT_TECH", "label": "Forschungsdaten"},
                ],
            },
        ],
        [nw01, nw12, ne01, ne12],
        [
            {"zoneId": "f0_ward", "floorIndex": 0, "rooms": ["entry_hall", "hospital_ward", "hospital_ward_b", "waiting_lounge", "corridor"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.50, "runnerWeight": 0.50},
            {"zoneId": "f1_op", "floorIndex": 1, "rooms": ["operating_room", "operating_room_b", "recovery_ward", "sterilization", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.48, "runnerWeight": 0.52},
            {"zoneId": "f2_lab", "floorIndex": 2, "rooms": ["chief_office", "clinic_lab", "office_archive", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.50, "runnerWeight": 0.50},
        ],
    )

    # -------------------------------------------------------------------------
    # 3. poi_pathologie_labor (20x16 m = 10x8, 2G, [ANTIDOT])
    #    NW L-delivery alcove (0..2, 6..7), East stair N (9,0)->(9,4).
    # -------------------------------------------------------------------------
    p = pois["poi_pathologie_labor"]
    t0, r0 = rect_grid(10, 8, "corridor")
    t1, r1 = rect_grid(10, 8, "corridor")

    fill_room(r0, 0, 0, 4, 3, "autopsy_room")
    fill_room(r0, 0, 4, 4, 5, "morgue_cold")
    fill_room(r0, 3, 6, 5, 7, "biohazard_airlock")
    fill_room(r0, 5, 0, 7, 2, "locker_washroom")

    fill_room(r1, 0, 0, 4, 5, "research_lab")
    fill_room(r1, 3, 6, 5, 7, "isolation_room")
    fill_room(r1, 6, 6, 9, 7, "office_archive")
    fill_room(r1, 5, 0, 7, 3, "clinic_lab")

    for t, r in ((t0, r0), (t1, r1)):
        carve_outside(t, r, 0, 6, 2, 7)

    st, rails = apply_stair(t0, r0, t1, r1, (9, 0), "N", "corridor", railing_rooms={"corridor"})
    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "N", "Feuerwehrring (Norden)",
        STYLE_PATHOLOGY,
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur", "corridor"),
            "biohazard_airlock": room_def("Biohazard-Schleuse", "biohazard_airlock", "med_standard"),
            "morgue_cold": room_def("Kühlkammer", "morgue_cold", "med_high"),
            "autopsy_room": room_def("Autopsie-Saal", "autopsy_room", "med_high"),
            "locker_washroom": room_def("Umkleide", "locker_washroom", "supply"),
            "research_lab": room_def("Forschungslabor", "research_lab", "med_high", antidote=True),
            "isolation_room": room_def("Iso-Zelle", "isolation_room", "med_high", antidote=True),
            "clinic_lab": room_def("Analytik", "clinic_lab", "med_high", antidote=True),
            "office_archive": room_def("Labor-Archiv", "office_archive", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Schleuse, Kühlkammer & Autopsie)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 3, "z": 6, "dir": "W", "kind": "D_EXT", "label": "Schleuse NW"},
                    {"x": 7, "z": 7, "dir": "N", "kind": "D_EXT", "label": "Nord-Zugang"},
                    {"x": 9, "z": 6, "dir": "E", "kind": "D_EXT", "label": "Ost-Ausgang"},
                    {"x": 1, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Hof Süd"},
                    {"x": 4, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 9, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN_BOARDED"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 5, "dir": "W", "kind": "WIN"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 6, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 9, "z": 0, "dir": "E", "kind": "WIN"},
                    {"x": 4, "z": 6, "dir": "S", "kind": "D_INT"},
                    {"x": 5, "z": 6, "dir": "E", "kind": "D_INT"},
                    {"x": 4, "z": 4, "dir": "E", "kind": "D_INT"},
                    {"x": 4, "z": 3, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 3, "dir": "N", "kind": "D_INT"},
                    {"x": 7, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 8, "z": 0, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 5, "kind": "LOOT_MED", "label": "Proben-Kühler"},
                    {"x": 1, "z": 1, "kind": "LOOT_SUPPLY", "label": "Sektions-Besteck"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. OG (Forschungslabor, Iso-Zelle & Archiv)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 4, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 7, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 9, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 6, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 9, "z": 5, "dir": "E", "kind": "WIN"},
                    {"x": 4, "z": 4, "dir": "E", "kind": "D_INT"},
                    {"x": 5, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 7, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 6, "z": 3, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 1, "kind": "LOOT_MED", "label": "Serum-Antidot"},
                    {"x": 8, "z": 7, "kind": "LOOT_TECH", "label": "Labor-Server"},
                ],
            },
        ],
        [st],
        [
            {"zoneId": "f0_path", "floorIndex": 0, "rooms": ["autopsy_room", "morgue_cold", "biohazard_airlock", "locker_washroom", "corridor"], "minCount": 2, "maxCount": 3, "walkerWeight": 0.48, "runnerWeight": 0.52},
            {"zoneId": "f1_lab", "floorIndex": 1, "rooms": ["research_lab", "clinic_lab", "isolation_room", "office_archive", "corridor"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.48, "runnerWeight": 0.52},
        ],
    )

    # -------------------------------------------------------------------------
    # 4. poi_gewerbe_medtech (24x16 m = 12x8, 2G)
    #    SW loading bay (0..1, 0..1) + NE loading bay (10..11, 6..7),
    #    North stair E (3,7)->(7,7).
    # -------------------------------------------------------------------------
    p = pois["poi_gewerbe_medtech"]
    t0, r0 = rect_grid(12, 8, "logistics_hall")
    t1, r1 = rect_grid(12, 8, "corridor")

    fill_room(r0, 0, 2, 2, 6, "loading_dock")
    fill_room(r0, 0, 7, 2, 7, "storage_alcove")
    fill_room(r0, 8, 6, 9, 7, "electrical_room")
    fill_room(r0, 9, 0, 11, 2, "reception")
    fill_room(r0, 9, 3, 11, 5, "workshop_office")

    fill_room(r1, 0, 2, 2, 7, "storage_alcove")
    fill_room(r1, 3, 7, 3, 7, "storage_alcove")
    fill_room(r1, 2, 0, 6, 5, "mezzanine_parts")
    fill_room(r1, 7, 0, 11, 5, "office_archive")
    fill_room(r1, 3, 6, 9, 6, "corridor")
    fill_room(r1, 8, 7, 9, 7, "corridor")

    for t, r in ((t0, r0), (t1, r1)):
        carve_outside(t, r, 0, 0, 1, 1)
        carve_outside(t, r, 10, 6, 11, 7)

    st, rails = apply_stair(t0, r0, t1, r1, (3, 7), "E", "corridor", railing_rooms={"corridor"})
    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "Gewerbepark-Achse (Westen)",
        STYLE_INDUSTRIAL,
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Emporen-Gang", "corridor"),
            "logistics_hall": room_def("Hochregal-Halle", "logistics_hall", "supply"),
            "loading_dock": room_def("Versandrampe", "loading_dock", "supply"),
            "reception": room_def("Warenannahme", "reception", "supply"),
            "workshop_office": room_def("Dispo-Büro", "workshop_office", "tech"),
            "electrical_room": room_def("Technikraum", "electrical_room", "tech"),
            "storage_alcove": room_def("Teile-Kammer", "storage_alcove", "supply"),
            "mezzanine_parts": room_def("Teile-Empore", "mezzanine_parts", "supply"),
            "office_archive": room_def("Büro-Empore", "office_archive", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Laderampen, Hochregal-Halle & Dispo)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 0, "z": 4, "dir": "W", "kind": "D_EXT", "label": "Laderampe West"},
                    {"x": 1, "z": 2, "dir": "S", "kind": "D_EXT", "label": "Rolltor SW"},
                    {"x": 11, "z": 1, "dir": "E", "kind": "D_EXT", "label": "Ost-Zugang"},
                    {"x": 10, "z": 5, "dir": "N", "kind": "D_EXT", "label": "Rampe NO"},
                    {"x": 0, "z": 6, "dir": "W", "kind": "WIN"},
                    {"x": 4, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 7, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 10, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 11, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 8, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 2, "z": 3, "dir": "E", "kind": "OPEN"},
                    {"x": 2, "z": 4, "dir": "E", "kind": "OPEN"},
                    {"x": 1, "z": 6, "dir": "N", "kind": "D_INT"},
                    {"x": 2, "z": 7, "dir": "E", "kind": "D_INT"},
                    {"x": 8, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 8, "z": 4, "dir": "E", "kind": "D_INT"},
                    {"x": 8, "z": 6, "dir": "S", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 6, "z": 1, "kind": "LOOT_SUPPLY", "label": "Hochregal-Palette"},
                    {"x": 10, "z": 4, "kind": "LOOT_TECH", "label": "Medtech-Server"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. OG (Teile-Empore & Büro-Empore)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 6, "dir": "W", "kind": "WIN"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 6, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 9, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 11, "z": 2, "dir": "E", "kind": "WIN"},
                    {"x": 11, "z": 4, "dir": "E", "kind": "WIN"},
                    {"x": 10, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 1, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 9, "z": 7, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 6, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 5, "dir": "N", "kind": "D_INT"},
                    {"x": 8, "z": 5, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 4, "z": 2, "kind": "LOOT_SUPPLY", "label": "Ersatzteil-Kisten"},
                    {"x": 10, "z": 2, "kind": "LOOT_TECH", "label": "Archiv-Terminals"},
                ],
            },
        ],
        [st],
        [
            {"zoneId": "f0_hall", "floorIndex": 0, "rooms": ["logistics_hall", "loading_dock", "reception", "workshop_office"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.55, "runnerWeight": 0.45},
            {"zoneId": "f1_mezz", "floorIndex": 1, "rooms": ["mezzanine_parts", "office_archive", "storage_alcove", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # -------------------------------------------------------------------------
    # 5. poi_klinik_apotheke (16x12 m = 8x6, 2G, [ANTIDOT])
    #    SW alcove (0..1, 0), East stair N (7,0)->(7,4).
    # -------------------------------------------------------------------------
    p = pois["poi_klinik_apotheke"]
    t0, r0 = rect_grid(8, 6, "corridor")
    t1, r1 = rect_grid(8, 6, "corridor")

    fill_room(r0, 2, 0, 5, 2, "pharmacy_sales")
    fill_room(r0, 0, 1, 1, 2, "pharmacy_sales")
    fill_room(r0, 0, 3, 2, 5, "apothecary_lab")
    fill_room(r0, 3, 3, 5, 5, "apothecary_vault")
    fill_room(r0, 6, 0, 6, 5, "corridor")
    fill_room(r0, 7, 5, 7, 5, "corridor")

    fill_room(r1, 0, 0, 2, 5, "pharmacy_storage")
    fill_room(r1, 3, 0, 5, 5, "office_archive")
    fill_room(r1, 6, 0, 6, 5, "corridor")
    fill_room(r1, 7, 4, 7, 5, "corridor")

    for t, r in ((t0, r0), (t1, r1)):
        carve_outside(t, r, 0, 0, 1, 0)

    st, rails = apply_stair(t0, r0, t1, r1, (7, 0), "N", "corridor", railing_rooms={"corridor"})
    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Feuerwehrring (Süden)",
        STYLE_HOSPITAL_PHARMACY,
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur", "corridor"),
            "pharmacy_sales": room_def("Zentralausgabe", "pharmacy_sales", "med_standard"),
            "apothecary_lab": room_def("Rezeptur", "apothecary_lab", "med_high", antidote=True),
            "apothecary_vault": room_def("Med-Tresor", "apothecary_vault", "med_high", antidote=True),
            "pharmacy_storage": room_def("Zentrallager", "pharmacy_storage", "med_high", antidote=True),
            "office_archive": room_def("Apotheken-Büro", "office_archive", "tech"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Ausgabe, Rezeptur & Med-Tresor)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 2, "z": 0, "dir": "W", "kind": "D_EXT", "label": "Apotheke SW"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "D_EXT", "label": "West-Tür"},
                    {"x": 4, "z": 5, "dir": "N", "kind": "D_EXT", "label": "Lieferung Nord"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 4, "z": 0, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 1, "dir": "S", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 7, "z": 0, "dir": "E", "kind": "WIN"},
                    {"x": 5, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 6, "z": 0, "dir": "E", "kind": "D_INT"},
                    {"x": 1, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 2, "z": 4, "dir": "E", "kind": "D_INT"},
                    {"x": 5, "z": 4, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 4, "z": 4, "kind": "LOOT_MED", "label": "Tresor-Antidot"},
                    {"x": 0, "z": 5, "kind": "LOOT_MED", "label": "Rezeptur-Medkit"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. OG (Zentrallager & Apotheken-Büro)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 1, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 4, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 5, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 7, "z": 5, "dir": "E", "kind": "WIN"},
                    {"x": 5, "z": 2, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 3, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 4, "z": 4, "kind": "LOOT_TECH", "label": "Bestell-PC"},
                ],
            },
        ],
        [st],
        [
            {"zoneId": "f0_apo", "floorIndex": 0, "rooms": ["pharmacy_sales", "apothecary_lab", "apothecary_vault", "corridor"], "minCount": 1, "maxCount": 3, "walkerWeight": 0.55, "runnerWeight": 0.45},
            {"zoneId": "f1_apo", "floorIndex": 1, "rooms": ["pharmacy_storage", "office_archive", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # -------------------------------------------------------------------------
    # 6. poi_rettungswache (16x12 m = 8x6, 1G)
    #    NE courtyard recess (6..7, 5), 3 RTW bay entrances South + North exit.
    # -------------------------------------------------------------------------
    p = pois["poi_rettungswache"]
    t0, r0 = rect_grid(8, 6, "ambulance_bay")
    fill_room(r0, 5, 0, 7, 2, "break_room")
    fill_room(r0, 0, 4, 4, 5, "triage_supply")
    fill_room(r0, 5, 3, 7, 4, "office_archive")
    fill_room(r0, 5, 5, 5, 5, "office_archive")
    carve_outside(t0, r0, 6, 5, 7, 5)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "S", "Klinik-Allee (Süden)",
        STYLE_CONCRETE_UTILITY,
        {
            "ambulance_bay": room_def("RTW-Halle", "ambulance_bay", "supply"),
            "break_room": room_def("Bereitschaft", "break_room", "supply"),
            "triage_supply": room_def("Material-Lager", "triage_supply", "med_standard"),
            "office_archive": room_def("Wachleitung", "office_archive", "tech"),
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "EG (3 RTW-Buchten, Bereitschaft & Material-Lager)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 0, "z": 0, "dir": "S", "kind": "D_EXT", "label": "RTW-Tor 1"},
                {"x": 2, "z": 0, "dir": "S", "kind": "D_EXT", "label": "RTW-Tor 2"},
                {"x": 4, "z": 0, "dir": "S", "kind": "D_EXT", "label": "RTW-Tor 3"},
                {"x": 5, "z": 5, "dir": "N", "kind": "D_EXT", "label": "Nord-Ausgang"},
                {"x": 7, "z": 1, "dir": "E", "kind": "WIN"},
                {"x": 6, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                {"x": 2, "z": 5, "dir": "N", "kind": "WIN"},
                {"x": 7, "z": 3, "dir": "E", "kind": "WIN"},
                {"x": 4, "z": 1, "dir": "E", "kind": "D_INT"},
                {"x": 2, "z": 3, "dir": "N", "kind": "D_INT"},
                {"x": 4, "z": 3, "dir": "E", "kind": "D_INT"},
                {"x": 6, "z": 2, "dir": "N", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 1, "z": 5, "kind": "LOOT_MED", "label": "Notfall-Rucksack"},
                {"x": 6, "z": 1, "kind": "LOOT_SUPPLY", "label": "Wach-Vorräte"},
                {"x": 7, "z": 4, "kind": "LOOT_TECH", "label": "Einsatzfunk"},
            ],
        }],
        [],
        [
            {"zoneId": "f0_rtw", "floorIndex": 0, "rooms": ["ambulance_bay", "break_room", "triage_supply", "office_archive"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.58, "runnerWeight": 0.42},
        ],
    )

    # -------------------------------------------------------------------------
    # 7. poi_sanitaetshaus (14x12 m = 7x6, 2G, [ANTIDOT])
    #    NW entrance alcove (0..1, 5), East stair N (6,0)->(6,4).
    # -------------------------------------------------------------------------
    p = pois["poi_sanitaetshaus"]
    t0, r0 = rect_grid(7, 6, "corridor")
    t1, r1 = rect_grid(7, 6, "corridor")

    fill_room(r0, 2, 3, 4, 5, "pharmacy_sales")
    fill_room(r0, 0, 3, 1, 4, "pharmacy_sales")
    fill_room(r0, 0, 0, 4, 2, "clinic_exam")
    fill_room(r0, 5, 0, 5, 5, "corridor")
    fill_room(r0, 6, 5, 6, 5, "corridor")

    fill_room(r1, 2, 3, 4, 5, "office_archive")
    fill_room(r1, 0, 3, 1, 4, "office_archive")
    fill_room(r1, 0, 0, 4, 2, "study_room")
    fill_room(r1, 5, 0, 5, 5, "corridor")
    fill_room(r1, 6, 4, 6, 5, "corridor")

    for t, r in ((t0, r0), (t1, r1)):
        carve_outside(t, r, 0, 5, 1, 5)

    st, rails = apply_stair(t0, r0, t1, r1, (6, 0), "N", "corridor", railing_rooms={"corridor"})
    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "N", "Klinik-Allee (Norden)",
        STYLE_PLASTER_MODERN,
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur", "corridor"),
            "pharmacy_sales": room_def("Sanitätshaus", "pharmacy_sales", "med_standard"),
            "clinic_exam": room_def("Praxis-Behandlung", "clinic_exam", "med_high", antidote=True),
            "office_archive": room_def("Praxis-Büro", "office_archive", "tech"),
            "study_room": room_def("Besprechung / Lager", "study_room", "supply"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Schaufenster-Verkauf & Praxis)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 2, "z": 5, "dir": "W", "kind": "D_EXT", "label": "Haupteingang"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Praxis-West"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Hof Süd"},
                    {"x": 3, "z": 5, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 4, "z": 5, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 4, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 1, "z": 4, "dir": "N", "kind": "WIN_SHOP"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN_SHOP"},
                    {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 6, "z": 0, "dir": "E", "kind": "WIN"},
                    {"x": 4, "z": 4, "dir": "E", "kind": "D_INT"},
                    {"x": 4, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 5, "z": 0, "dir": "E", "kind": "D_INT"},
                    {"x": 2, "z": 2, "dir": "N", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 0, "kind": "LOOT_MED", "label": "Praxis-Antidot"},
                    {"x": 4, "z": 3, "kind": "LOOT_SUPPLY", "label": "Sanitäts-Bedarf"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. OG (Praxis-Büro & Besprechung)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 3, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 4, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 6, "z": 5, "dir": "E", "kind": "WIN"},
                    {"x": 4, "z": 4, "dir": "E", "kind": "D_INT"},
                    {"x": 4, "z": 1, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 3, "z": 4, "kind": "LOOT_TECH", "label": "Praxis-EDV"},
                ],
            },
        ],
        [st],
        [
            {"zoneId": "f0_san", "floorIndex": 0, "rooms": ["pharmacy_sales", "clinic_exam", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.60, "runnerWeight": 0.40},
            {"zoneId": "f1_san", "floorIndex": 1, "rooms": ["office_archive", "study_room", "corridor"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.60, "runnerWeight": 0.40},
        ],
    )

    # -------------------------------------------------------------------------
    # 8. poi_energiezentrale (16x12 m = 8x6, 1G)
    #    SE courtyard recess (6..7, 0..1).
    # -------------------------------------------------------------------------
    p = pois["poi_energiezentrale"]
    t0, r0 = rect_grid(8, 6, "boiler_hall")
    fill_room(r0, 4, 2, 7, 3, "generator_hall")
    fill_room(r0, 4, 4, 7, 5, "switchgear_room")
    fill_room(r0, 4, 0, 5, 1, "battery_tools")
    carve_outside(t0, r0, 6, 0, 7, 1)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "N", "Klinik-Nordring (Norden)",
        STYLE_CONCRETE_UTILITY,
        {
            "boiler_hall": room_def("Kesselhalle", "boiler_hall", "supply"),
            "generator_hall": room_def("Generatoren", "generator_hall", "supply"),
            "switchgear_room": room_def("Schaltanlage", "switchgear_room", "tech"),
            "battery_tools": room_def("Werkzeug / Akku", "battery_tools", "supply"),
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "EG (Kesselhalle, Generatoren & Schaltanlage)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 2, "z": 5, "dir": "N", "kind": "D_EXT", "label": "Nord-Tor"},
                {"x": 0, "z": 2, "dir": "W", "kind": "D_EXT", "label": "West-Tür"},
                {"x": 6, "z": 2, "dir": "S", "kind": "D_EXT", "label": "Hof-Zugang"},
                {"x": 1, "z": 0, "dir": "S", "kind": "WIN"},
                {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                {"x": 6, "z": 5, "dir": "N", "kind": "WIN"},
                {"x": 7, "z": 3, "dir": "E", "kind": "WIN"},
                {"x": 3, "z": 2, "dir": "E", "kind": "OPEN"},
                {"x": 3, "z": 4, "dir": "E", "kind": "D_INT"},
                {"x": 3, "z": 0, "dir": "E", "kind": "D_INT"},
                {"x": 5, "z": 3, "dir": "N", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 1, "z": 1, "kind": "LOOT_SUPPLY", "label": "Kraftstoff-Kanister"},
                {"x": 7, "z": 2, "kind": "LOOT_SUPPLY", "label": "Generator-Teile"},
                {"x": 5, "z": 5, "kind": "LOOT_TECH", "label": "Schalt-Elektronik"},
            ],
        }],
        [],
        [
            {"zoneId": "f0_power", "floorIndex": 0, "rooms": ["boiler_hall", "generator_hall", "switchgear_room", "battery_tools"], "minCount": 2, "maxCount": 4, "walkerWeight": 0.60, "runnerWeight": 0.40},
        ],
    )

    # -------------------------------------------------------------------------
    # 9. poi_spedition_nord (20x12 m = 10x6, 1G)
    #    SW loading bay (0..1, 0..1).
    # -------------------------------------------------------------------------
    p = pois["poi_spedition_nord"]
    t0, r0 = rect_grid(10, 6, "logistics_hall")
    fill_room(r0, 6, 0, 7, 5, "loading_dock")
    fill_room(r0, 8, 0, 9, 2, "workshop_office")
    fill_room(r0, 8, 3, 9, 5, "workshop_parts")
    carve_outside(t0, r0, 0, 0, 1, 1)

    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "Gewerbepark-Achse (Westen)",
        STYLE_INDUSTRIAL,
        {
            "logistics_hall": room_def("Speditionshalle", "logistics_hall", "supply"),
            "loading_dock": room_def("Versandrampe", "loading_dock", "supply"),
            "workshop_office": room_def("Dispo-Büro", "workshop_office", "tech"),
            "workshop_parts": room_def("Teile-Lager", "workshop_parts", "supply"),
        },
        [{
            "floorIndex": 0, "code": "F0", "label": "EG (Speditionshalle, Versandrampe & Dispo)",
            "tiles": t0, "roomGrid": r0,
            "openings": [
                {"x": 0, "z": 3, "dir": "W", "kind": "D_EXT", "label": "Rampe West"},
                {"x": 3, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Hof-Tor Süd"},
                {"x": 7, "z": 5, "dir": "N", "kind": "D_EXT", "label": "Rampe Nord"},
                {"x": 9, "z": 1, "dir": "E", "kind": "D_EXT", "label": "Büro Ost"},
                {"x": 0, "z": 5, "dir": "W", "kind": "WIN"},
                {"x": 3, "z": 5, "dir": "N", "kind": "WIN"},
                {"x": 9, "z": 4, "dir": "E", "kind": "WIN"},
                {"x": 5, "z": 2, "dir": "E", "kind": "OPEN"},
                {"x": 5, "z": 3, "dir": "E", "kind": "OPEN"},
                {"x": 7, "z": 1, "dir": "E", "kind": "D_INT"},
                {"x": 7, "z": 4, "dir": "E", "kind": "D_INT"},
            ],
            "anchors": [
                {"x": 1, "z": 5, "kind": "LOOT_SUPPLY", "label": "Paletten-Vorräte"},
                {"x": 9, "z": 5, "kind": "LOOT_SUPPLY", "label": "KFZ-Teile"},
                {"x": 8, "z": 0, "kind": "LOOT_TECH", "label": "Dispo-Rechner"},
            ],
        }],
        [],
        [
            {"zoneId": "f0_sped", "floorIndex": 0, "rooms": ["logistics_hall", "loading_dock", "workshop_office", "workshop_parts"], "minCount": 2, "maxCount": 5, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    # -------------------------------------------------------------------------
    # 10. poi_verwaltung_ost (16x12 m = 8x6, 2G)
    #     SW entrance alcove (0, 0..1), East stair N (7,0)->(7,4).
    # -------------------------------------------------------------------------
    p = pois["poi_verwaltung_ost"]
    t0, r0 = rect_grid(8, 6, "corridor")
    t1, r1 = rect_grid(8, 6, "corridor")

    fill_room(r0, 0, 0, 3, 2, "reception")
    fill_room(r0, 4, 0, 5, 2, "waiting_lounge")
    fill_room(r0, 0, 3, 2, 5, "guard_room")
    fill_room(r0, 3, 3, 5, 5, "electrical_room")
    fill_room(r0, 6, 0, 6, 5, "corridor")
    fill_room(r0, 7, 5, 7, 5, "corridor")

    fill_room(r1, 0, 0, 5, 2, "office_archive")
    fill_room(r1, 0, 3, 5, 5, "study_room")
    fill_room(r1, 6, 0, 6, 5, "corridor")
    fill_room(r1, 7, 4, 7, 5, "corridor")

    for t, r in ((t0, r0), (t1, r1)):
        carve_outside(t, r, 0, 0, 0, 1)

    st, rails = apply_stair(t0, r0, t1, r1, (7, 0), "N", "corridor", railing_rooms={"corridor"})
    out[p["id"]] = make_poi_building(
        sid, p, pads[p["id"]], "W", "Gewerbepark-Achse (Westen)",
        STYLE_PLASTER_MODERN,
        {
            "stairwell": room_def("Treppenhaus", "stairwell"),
            "corridor": room_def("Flur", "corridor"),
            "reception": room_def("Empfang", "reception", "tech"),
            "waiting_lounge": room_def("Wartezone", "waiting_lounge", "supply"),
            "guard_room": room_def("Parkhaus-Loge", "guard_room", "tech"),
            "electrical_room": room_def("Server / Technik", "electrical_room", "tech"),
            "office_archive": room_def("Verwaltungs-Büro", "office_archive", "tech"),
            "study_room": room_def("Archiv / Leitung", "study_room", "supply"),
        },
        [
            {
                "floorIndex": 0, "code": "F0", "label": "EG (Empfang, Parkhaus-Loge & Technik)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 1, "z": 1, "dir": "W", "kind": "D_EXT", "label": "Haupteingang"},
                    {"x": 1, "z": 5, "dir": "N", "kind": "D_EXT", "label": "Parkhaus-Nord"},
                    {"x": 4, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Süd-Ausgang"},
                    {"x": 2, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 4, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 7, "z": 0, "dir": "E", "kind": "WIN"},
                    {"x": 3, "z": 1, "dir": "E", "kind": "OPEN"},
                    {"x": 1, "z": 2, "dir": "N", "kind": "D_INT"},
                    {"x": 5, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 5, "z": 4, "dir": "E", "kind": "D_INT"},
                    {"x": 6, "z": 0, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 0, "z": 4, "kind": "LOOT_TECH", "label": "Schlüsselkarten"},
                    {"x": 4, "z": 5, "kind": "LOOT_TECH", "label": "Netzwerk-Rack"},
                ],
            },
            {
                "floorIndex": 1, "code": "F1", "label": "1. OG (Verwaltungs-Büro & Archiv)",
                "tiles": t1, "roomGrid": r1,
                "openings": rails + [
                    {"x": 2, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 4, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 0, "z": 4, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 4, "z": 5, "dir": "N", "kind": "WIN"},
                    {"x": 7, "z": 5, "dir": "E", "kind": "WIN"},
                    {"x": 5, "z": 1, "dir": "E", "kind": "D_INT"},
                    {"x": 5, "z": 4, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 1, "z": 5, "kind": "LOOT_SUPPLY", "label": "Büro-Kiste"},
                    {"x": 2, "z": 0, "kind": "LOOT_TECH", "label": "Büro-PC"},
                ],
            },
        ],
        [st],
        [
            {"zoneId": "f0_vw", "floorIndex": 0, "rooms": ["reception", "guard_room", "waiting_lounge", "electrical_room", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45},
            {"zoneId": "f1_vw", "floorIndex": 1, "rooms": ["office_archive", "study_room", "corridor"], "minCount": 1, "maxCount": 2, "walkerWeight": 0.55, "runnerWeight": 0.45},
        ],
    )

    return out


# =============================================================================
# 5 New Sector 04 Archetypes (100 % 1:1 Footprint Parity)
# =============================================================================

def define_archetypes() -> list[tuple[str, dict]]:
    defs: list[tuple[str, dict]] = []

    # 1. arch_klinik_nebenbau (14x10 m = 7x5, 1G, commercial_archetype)
    t0, r0 = rect_grid(7, 5, "clinic_waiting")
    fill_room(r0, 0, 2, 2, 4, "clinic_exam")
    fill_room(r0, 3, 2, 4, 4, "break_room")
    fill_room(r0, 5, 0, 6, 4, "storage_alcove")
    carve_outside(t0, r0, 0, 0, 1, 0)
    defs.append((
        "building_archetype_klinik_nebenbau.json",
        make_archetype(
            "building_archetype_klinik_nebenbau", "arch_klinik_nebenbau",
            "Klinik-Nebenbau (Praxis-Pavillon)", "commercial_archetype",
            7, 5, "S", "Campus-Weg (Süden)",
            {**STYLE_HOSPITAL_PHARMACY, "heroLandmark": None},
            {
                "clinic_waiting": room_def("Empfang", "clinic_waiting", "med_standard"),
                "clinic_exam": room_def("Behandlung", "clinic_exam", "med_standard"),
                "break_room": room_def("Personalraum", "break_room", "supply"),
                "storage_alcove": room_def("Lager", "storage_alcove", "supply"),
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Empfang, Behandlung & Personal)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 2, "z": 0, "dir": "W", "kind": "D_EXT", "label": "Eingang"},
                    {"x": 5, "z": 4, "dir": "N", "kind": "D_EXT", "label": "Nord-Tür"},
                    {"x": 6, "z": 1, "dir": "E", "kind": "D_EXT", "label": "Ost-Tür"},
                    {"x": 3, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 1, "z": 1, "dir": "N", "kind": "D_INT"},
                    {"x": 3, "z": 1, "dir": "N", "kind": "D_INT"},
                    {"x": 4, "z": 1, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 0, "z": 4, "kind": "LOOT_MED", "label": "Praxis-Bedarf", "householdLoot": True},
                    {"x": 6, "z": 4, "kind": "LOOT_SUPPLY", "label": "Lager-Kisten", "householdLoot": True},
                ],
            }],
            [], 0, 2, 0.30,
            [{"zoneId": "f0_klinik_nb", "floorIndex": 0, "rooms": ["clinic_waiting", "clinic_exam", "break_room", "storage_alcove"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.70, "runnerWeight": 0.30}],
        ),
    ))

    # 2. arch_klinik_nebenbau_kompakt (12x8 m = 6x4, 1G, commercial_archetype)
    t0, r0 = rect_grid(6, 4, "triage_airlock")
    fill_room(r0, 0, 2, 2, 3, "clinic_exam")
    fill_room(r0, 3, 0, 5, 3, "storage_alcove")
    carve_outside(t0, r0, 0, 0, 0, 0)
    defs.append((
        "building_archetype_klinik_nebenbau_kompakt.json",
        make_archetype(
            "building_archetype_klinik_nebenbau_kompakt", "arch_klinik_nebenbau_kompakt",
            "Triage-Modulbau (Kompakt)", "commercial_archetype",
            6, 4, "S", "Triage-Platz (Süden)",
            {**STYLE_HOSPITAL_PHARMACY, "heroLandmark": None},
            {
                "triage_airlock": room_def("Triage-Warte", "triage_airlock", "med_standard"),
                "clinic_exam": room_def("Behandlung", "clinic_exam", "med_standard"),
                "storage_alcove": room_def("Lager", "storage_alcove", "supply"),
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Triage, Behandlung & Lager)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 1, "z": 0, "dir": "W", "kind": "D_EXT", "label": "Eingang"},
                    {"x": 4, "z": 3, "dir": "N", "kind": "D_EXT", "label": "Nord-Tür"},
                    {"x": 2, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 0, "z": 3, "dir": "W", "kind": "WIN"},
                    {"x": 5, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 1, "z": 1, "dir": "N", "kind": "D_INT"},
                    {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 0, "z": 3, "kind": "LOOT_MED", "label": "Triage-Set", "householdLoot": True},
                    {"x": 5, "z": 0, "kind": "LOOT_SUPPLY", "label": "Modul-Lager", "householdLoot": True},
                ],
            }],
            [], 0, 1, 0.25,
            [{"zoneId": "f0_klinik_nbk", "floorIndex": 0, "rooms": ["triage_airlock", "clinic_exam", "storage_alcove"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.75, "runnerWeight": 0.25}],
        ),
    ))

    # 3. arch_gewerbe_halle_klein (14x10 m = 7x5, 1G, industrial_archetype)
    t0, r0 = rect_grid(7, 5, "logistics_hall")
    fill_room(r0, 4, 0, 6, 2, "workshop_parts")
    fill_room(r0, 4, 3, 6, 4, "workshop_office")
    carve_outside(t0, r0, 0, 4, 1, 4)
    defs.append((
        "building_archetype_gewerbe_halle_klein.json",
        make_archetype(
            "building_archetype_gewerbe_halle_klein", "arch_gewerbe_halle_klein",
            "Kleingewerbe-Lagerhalle", "industrial_archetype",
            7, 5, "S", "Gewerbehof (Süden)",
            {**STYLE_INDUSTRIAL, "heroLandmark": None},
            {
                "logistics_hall": room_def("Rolltor-Halle", "logistics_hall", "supply"),
                "workshop_parts": room_def("Werkstatt", "workshop_parts", "supply"),
                "workshop_office": room_def("Büro", "workshop_office", "tech"),
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Rolltor-Halle, Werkstatt & Büro)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 1, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Rolltor Süd"},
                    {"x": 2, "z": 4, "dir": "W", "kind": "D_EXT", "label": "Rampe NW"},
                    {"x": 6, "z": 3, "dir": "E", "kind": "D_EXT", "label": "Büro Ost"},
                    {"x": 0, "z": 2, "dir": "W", "kind": "WIN"},
                    {"x": 5, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 5, "z": 4, "dir": "N", "kind": "WIN"},
                    {"x": 3, "z": 1, "dir": "E", "kind": "OPEN"},
                    {"x": 3, "z": 3, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 0, "z": 1, "kind": "LOOT_SUPPLY", "label": "Paletten-Loot", "householdLoot": True},
                    {"x": 5, "z": 4, "kind": "LOOT_TECH", "label": "Büro-Kiste", "householdLoot": True},
                ],
            }],
            [], 0, 2, 0.30,
            [{"zoneId": "f0_gew_klein", "floorIndex": 0, "rooms": ["logistics_hall", "workshop_parts", "workshop_office"], "minCount": 0, "maxCount": 2, "walkerWeight": 0.70, "runnerWeight": 0.30}],
        ),
    ))

    # 4. arch_gewerbe_halle_kompakt (12x8 m = 6x4, 1G, industrial_archetype)
    t0, r0 = rect_grid(6, 4, "workshop_bay")
    fill_room(r0, 4, 0, 5, 3, "workshop_parts")
    carve_outside(t0, r0, 0, 3, 0, 3)
    defs.append((
        "building_archetype_gewerbe_halle_kompakt.json",
        make_archetype(
            "building_archetype_gewerbe_halle_kompakt", "arch_gewerbe_halle_kompakt",
            "Gewerbe-Lagerbox (Kompakt)", "industrial_archetype",
            6, 4, "S", "Gewerbehof (Süden)",
            {**STYLE_INDUSTRIAL, "heroLandmark": None},
            {
                "workshop_bay": room_def("Lagerhalle", "workshop_bay", "supply"),
                "workshop_parts": room_def("Ersatzteile", "workshop_parts", "supply"),
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Lagerhalle & Ersatzteil-Kammer)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 1, "z": 0, "dir": "S", "kind": "D_EXT", "label": "Rolltor"},
                    {"x": 5, "z": 3, "dir": "N", "kind": "D_EXT", "label": "Nord-Tür"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 5, "z": 1, "dir": "E", "kind": "WIN"},
                    {"x": 3, "z": 1, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 2, "z": 3, "kind": "LOOT_SUPPLY", "label": "Kisten-Lager", "householdLoot": True},
                    {"x": 5, "z": 0, "kind": "LOOT_SUPPLY", "label": "Ersatzteile", "householdLoot": True},
                ],
            }],
            [], 0, 1, 0.25,
            [{"zoneId": "f0_gew_kompakt", "floorIndex": 0, "rooms": ["workshop_bay", "workshop_parts"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.75, "runnerWeight": 0.25}],
        ),
    ))

    # 5. arch_pfoertner_kiosk (8x6 m = 4x3, 1G, utility_archetype)
    t0, r0 = rect_grid(4, 3, "guard_room")
    fill_room(r0, 3, 0, 3, 2, "electrical_room")
    carve_outside(t0, r0, 0, 0, 0, 0)
    defs.append((
        "building_archetype_pfoertner_kiosk.json",
        make_archetype(
            "building_archetype_pfoertner_kiosk", "arch_pfoertner_kiosk",
            "Pförtner- & Wachhaus", "utility_archetype",
            4, 3, "W", "Zufahrtsschranke (Westen)",
            STYLE_CONCRETE_UTILITY,
            {
                "guard_room": room_def("Pförtner-Loge", "guard_room", "tech"),
                "electrical_room": room_def("Technik / Lager", "electrical_room", "supply"),
            },
            [{
                "floorIndex": 0, "code": "F0", "label": "EG (Pförtner-Loge & Technik)",
                "tiles": t0, "roomGrid": r0,
                "openings": [
                    {"x": 1, "z": 0, "dir": "W", "kind": "D_EXT", "label": "Schranke"},
                    {"x": 3, "z": 2, "dir": "N", "kind": "D_EXT", "label": "Hof-Tür"},
                    {"x": 0, "z": 1, "dir": "W", "kind": "WIN"},
                    {"x": 2, "z": 0, "dir": "S", "kind": "WIN"},
                    {"x": 1, "z": 2, "dir": "N", "kind": "WIN"},
                    {"x": 2, "z": 1, "dir": "E", "kind": "D_INT"},
                ],
                "anchors": [
                    {"x": 0, "z": 2, "kind": "LOOT_TECH", "label": "Wach-Funk", "householdLoot": True},
                ],
            }],
            [], 0, 1, 0.20,
            [{"zoneId": "f0_pfoertner", "floorIndex": 0, "rooms": ["guard_room", "electrical_room"], "minCount": 0, "maxCount": 1, "walkerWeight": 0.80, "runnerWeight": 0.20}],
        ),
    ))

    return defs
