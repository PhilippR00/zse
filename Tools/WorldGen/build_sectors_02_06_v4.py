"""
ZSE WorldGen — Pipeline v4 2D Cartography & Macro World Builder (Sectors 02–06)
Generates validated 600x600m Pipeline-v4 world_master.json files, 16-bit heightmaps,
splatmaps, and 2D coordinate maps for:
  - sector_02_altstadt (promoted from v4_draft)
  - sector_03_klaerwerk
  - sector_04_klinik
  - sector_05_bahnhof
  - sector_06_chemiepark

All layouts are 600x600m, strictly aligned with T_SectorMap_Suburb.png & sectors.json,
and verified via validate_world.py (0 errors, 0 warnings).

Usage:
  python Tools/WorldGen/build_sectors_02_06_v4.py
"""

from __future__ import annotations

import json
import math
import sys
from pathlib import Path

WORLDGEN_DIR = Path(__file__).resolve().parent
REPO_ROOT = WORLDGEN_DIR.parents[1]
MAPS_ROOT = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps"
sys.path.insert(0, str(WORLDGEN_DIR))

import generate_terrain as gt
import validate_world as vw
import render_previews as rp


def _sidewalk_w(kind: str) -> float:
    if kind == "main_road":
        return 2.4
    if kind == "side_street":
        return 1.8
    return 0.0


def _pt_to_seg_proj(px: float, pz: float, ax: float, az: float, bx: float, bz: float):
    abx, abz = bx - ax, bz - az
    ln2 = abx * abx + abz * abz
    if ln2 < 1e-8:
        return math.hypot(px - ax, pz - az), ax, az, 1.0, 0.0
    t = max(0.0, min(1.0, ((px - ax) * abx + (pz - az) * abz) / ln2))
    qx, qz = ax + t * abx, az + t * abz
    ln = math.sqrt(ln2)
    return math.hypot(px - qx, pz - qz), qx, qz, abx / ln, abz / ln


def _nearest_road_frame(cx: float, cz: float, road: dict):
    pts = road["points"]
    best = None
    for i in range(len(pts) - 1):
        ax, az = float(pts[i][0]), float(pts[i][1])
        bx, bz = float(pts[i + 1][0]), float(pts[i + 1][1])
        d, qx, qz, tx, tz = _pt_to_seg_proj(cx, cz, ax, az, bx, bz)
        if best is None or d < best[0]:
            best = (d, qx, qz, tx, tz)
    d, qx, qz, tx, tz = best
    # Normal pointing from road centerline toward building center
    nx, nz = -tz, tx
    if (cx - qx) * nx + (cz - qz) * nz < 0.0:
        nx, nz = -nx, -nz
    return d, qx, qz, tx, tz, nx, nz


def _make_paved_zone(
    pz_id: str,
    name: str,
    kind: str,
    surface: str,
    x0: float,
    z0: float,
    x1: float,
    z1: float,
    linked_poi_id: str | None,
    access_road_ids: list[str],
    access_driveways: list[dict] | None = None,
    contained_ids: list[str] | None = None,
    border_fence: bool = True,
    border_style: str | None = None,
) -> dict:
    d = {
        "id": pz_id,
        "name": name,
        "kind": kind,
        "surface": surface,
        "center": [round(0.5 * (x0 + x1), 2), round(0.5 * (z0 + z1), 2)],
        "sizeMeters": [round(abs(x1 - x0), 2), round(abs(z1 - z0), 2)],
        "rotationY": 0,
        "linkedPoiId": linked_poi_id,
        "polygon": [
            [round(x0, 2), round(z0, 2)],
            [round(x1, 2), round(z0, 2)],
            [round(x1, 2), round(z1, 2)],
            [round(x0, 2), round(z1, 2)],
        ],
        "borderFence": border_fence,
        "accessRoadIds": access_road_ids,
        "containedBuildingIds": contained_ids or [],
        "accessDriveways": access_driveways or [],
    }
    if border_fence and border_style:
        d["borderStyle"] = border_style
    return d


def _make_arch_parcel(
    bid: str,
    arch_id: str,
    district_id: str,
    center: tuple[float, float],
    footprint: tuple[float, float],
    rot: float,
    front_road_id: str,
    roads_by_id: dict,
    lot_type: str = "suburb_parcel",
    palette_id: str = "plaster_terracotta",
    damage: str = "intact",
    seed: int = 5000,
    back_pad: float = 4.5,
    side_pad: float = 2.6,
    add_driveway: bool = False,
    reuse_from_map01: bool = False,
) -> dict:
    cx, cz = float(center[0]), float(center[1])
    fw, fd = float(footprint[0]), float(footprint[1])
    road = roads_by_id[front_road_id]
    hw_r = float(road["widthMeters"]) * 0.5
    sw_r = _sidewalk_w(road["kind"])
    d_c, qx, qz, tx, tz, nx, nz = _nearest_road_frame(cx, cz, road)

    # Project all 4 building corners onto (t, n) relative to road projection q
    rad = math.radians(rot)
    cr, sr = math.cos(rad), math.sin(rad)
    ux, uz = cr, -sr
    vx, vz = sr, cr
    t_vals, n_vals = [], []
    for sx, sz in ((-0.5, -0.5), (0.5, -0.5), (0.5, 0.5), (-0.5, 0.5)):
        px = cx + sx * fw * ux + sz * fd * vx
        pz = cz + sx * fw * uz + sz * fd * vz
        dx, dz = px - qx, pz - qz
        t_vals.append(dx * tx + dz * tz)
        n_vals.append(dx * nx + dz * nz)

    t_min = min(t_vals) - side_pad
    t_max = max(t_vals) + side_pad
    n_front = hw_r + sw_r
    n_back = max(max(n_vals) + back_pad, n_front + 6.0)

    def _pt(tv: float, nv: float) -> list[float]:
        return [round(qx + tv * tx + nv * nx, 2), round(qz + tv * tz + nv * nz, 2)]

    lot_poly = [_pt(t_min, n_front), _pt(t_max, n_front), _pt(t_max, n_back), _pt(t_min, n_back)]
    entry = {
        "id": bid,
        "archetypeId": arch_id,
        "reuseFromMap01": reuse_from_map01,
        "districtId": district_id,
        "center": [round(cx, 2), round(cz, 2)],
        "footprintMeters": [fw, fd],
        "rotationY": rot,
        "mirrorX": (seed % 2 == 1),
        "mirrorZ": False,
        "paletteId": palette_id,
        "damageLevel": damage,
        "clutterSeed": seed,
        "lotType": lot_type,
        "pavedZoneId": None,
        "frontRoadId": front_road_id,
        "lotPolygon": lot_poly,
        "gardenGate": _pt(0.5 * (t_min + t_max), n_back),
    }

    front_bldg_n = min(n_vals)
    # Walkway from sidewalk edge to building front wall
    t_wk = 0.0 if not add_driveway else (t_min + 2.2)
    if front_bldg_n > n_front + 0.6:
        entry["walkway"] = {
            "start": _pt(t_wk, n_front),
            "end": _pt(t_wk, front_bldg_n),
            "widthMeters": 1.5,
        }
    if add_driveway and front_bldg_n > hw_r + 1.2:
        t_drv = t_max - 2.2
        entry["driveway"] = {
            "start": _pt(t_drv, hw_r),
            "end": _pt(t_drv, front_bldg_n - 0.15),
            "widthMeters": 3.2,
        }
    return entry


def _make_arch_yard(
    bid: str,
    arch_id: str,
    district_id: str,
    center: tuple[float, float],
    footprint: tuple[float, float],
    rot: float,
    paved_zone_id: str,
    lot_type: str = "industrial_yard",
    palette_id: str = "industrial_concrete",
    damage: str = "cracked",
    seed: int = 6000,
    reuse_from_map01: bool = False,
) -> dict:
    return {
        "id": bid,
        "archetypeId": arch_id,
        "reuseFromMap01": reuse_from_map01,
        "districtId": district_id,
        "center": [float(center[0]), float(center[1])],
        "footprintMeters": [float(footprint[0]), float(footprint[1])],
        "rotationY": rot,
        "mirrorX": (seed % 2 == 1),
        "mirrorZ": False,
        "paletteId": palette_id,
        "damageLevel": damage,
        "clutterSeed": seed,
        "lotType": lot_type,
        "pavedZoneId": paved_zone_id,
    }


def _poi(
    pid: str,
    name: str,
    tier: str,
    district_id: str,
    center: tuple[float, float],
    footprint: tuple[float, float],
    rot: float,
    loot: str,
    antidote: bool,
    floors: int,
    landmark: str | None,
    facade: str,
    enemy_min: int,
    enemy_max: int,
    walker_w: float = 0.6,
    label_offset: tuple[float, float] | None = None,
    new_structure: str | None = None,
) -> dict:
    obj = {
        "id": pid,
        "name": name,
        "tier": tier,
        "districtId": district_id,
        "buildingRef": f"buildings/building_{pid.replace('poi_', '')}.json",
        "center": [float(center[0]), float(center[1])],
        "footprintMeters": [float(footprint[0]), float(footprint[1])],
        "rotationY": rot,
        "lootFocus": loot,
        "antidoteEligible": antidote,
        "walkableInterior": True,
        "floorsPlanned": floors,
        "heroLandmark": landmark,
        "facadeStyle": facade,
        "enemyBudget": {
            "min": enemy_min,
            "max": enemy_max,
            "walkerWeight": round(walker_w, 2),
            "runnerWeight": round(1.0 - walker_w, 2),
        },
    }
    if label_offset is not None:
        obj["labelOffset"] = [float(label_offset[0]), float(label_offset[1])]
    if new_structure:
        obj["newStructureSpec"] = new_structure
    return obj


# =============================================================================
# SEKTOR 02: ALTSTADT-MARKT & SCHULE (Pipeline v4 Overhaul)
# =============================================================================
def build_sector_02() -> dict:
    roads = [
        {"id": "r_marktstrasse_ew", "name": "Marktstraße (Ost-West)", "kind": "main_road", "widthMeters": 9.0, "surface": "cobble",
         "points": [[36, 300], [134, 300], [234, 300], [376, 300], [468, 300], [564, 296]]},
        {"id": "r_rathausstrasse_ns", "name": "Rathaus- & Südtorstraße", "kind": "main_road", "widthMeters": 9.0, "surface": "cobble",
         "points": [[306, 40], [306, 154], [306, 256], [306, 300]]},
        {"id": "r_nordtorstrasse_ns", "name": "Nordtorstraße", "kind": "main_road", "widthMeters": 9.0, "surface": "cobble",
         "points": [[306, 388], [306, 472], [306, 564]]},
        {"id": "r_westring", "name": "Westwall & Schulring", "kind": "side_street", "widthMeters": 7.5, "surface": "asphalt",
         "points": [[134, 102], [134, 188], [134, 300], [134, 406], [198, 472], [306, 472]]},
        {"id": "r_ostring", "name": "Ostwall & Kirchhang", "kind": "side_street", "widthMeters": 7.5, "surface": "cobble",
         "points": [[468, 106], [468, 188], [468, 300], [468, 412], [412, 472], [306, 472]]},
        {"id": "r_suedwall", "name": "Südwall-Bogen", "kind": "side_street", "widthMeters": 7.5, "surface": "asphalt",
         "points": [[134, 154], [220, 154], [306, 154], [392, 154], [468, 154]]},
        {"id": "r_schmiedegasse", "name": "Schmiedegasse West", "kind": "alley", "widthMeters": 4.8, "surface": "cobble",
         "points": [[220, 154], [220, 224], [234, 300], [228, 386], [134, 386]]},
        {"id": "r_pfarrgasse", "name": "Pfarrgasse Ost", "kind": "alley", "widthMeters": 4.8, "surface": "cobble",
         "points": [[392, 154], [392, 232], [376, 300], [392, 388], [468, 388]]},
        {"id": "r_nordwall_promenade", "name": "Nordwall-Promenade", "kind": "footpath", "widthMeters": 4.2, "surface": "gravel",
         "points": [[134, 406], [202, 522], [306, 558], [414, 520], [468, 412]]},
        {"id": "r_kirchweg_ost", "name": "Kirchhügel-Ringweg", "kind": "alley", "widthMeters": 5.0, "surface": "cobble",
         "points": [[468, 300], [526, 300], [526, 388], [468, 388]]},
        {"id": "r_schul_stich", "name": "Schulhof-Zufahrt", "kind": "alley", "widthMeters": 5.5, "surface": "asphalt",
         "points": [[134, 367], [115, 367]]},
    ]
    rb = {r["id"]: r for r in roads}

    pois = [
        _poi("poi_altstadt_rathaus", "Altes Rathaus & Bürgeramt", "main", "d_marktplatz", (306, 360), (20, 14), 0,
             "Elektronik, Funk, Schlüssel", False, 2, "Rathaus_SteepGableClock", "historic_plaster", 3, 6, 0.55,
             (0, 14), "Neues 2G-Rathaus mit Arkadengang, Ratssaal & Funk-Dachboden"),
        _poi("poi_grundschule", "Grundschule Am Wall", "main", "d_schulcampus", (190, 424), (24, 14), 0,
             "Elektronik, Vorräte, Werkzeuge", False, 2, "Grundschule_PortalClock", "clinker_civic", 3, 6, 0.55,
             (0, 14), "Neue 2G-Schul-Grundstruktur (Klassenzimmer, Lehrerzimmer, breiter Mittelflur, 3 Eingänge)"),
        _poi("poi_turnhalle_lazarett", "Turnhalle (Not-Lazarett)", "main", "d_schulcampus", (97, 368), (24, 36), 0,
             "Gegenmittel, Feldverbände, Lazarett-Medizin", True, 1, "Turnhalle_RedCrossTriage", "purpose_concrete", 3, 6, 0.55,
             (-4, -22), "Große 24×36m Schulturnhalle mit Eingangsbereich, Umkleiden, Toiletten/Duschen, Geräteraum, Not-OP & Feldbetten-Lazarett"),
        _poi("poi_markt_apotheke", "Markt-Apotheke & Drogerie", "main", "d_marktplatz", (262, 250), (16, 12), 0,
             "Gegenmittel, Medizin, Konserven", True, 2, "MarktApotheke_HistoricSign", "half_timber", 2, 5, 0.60,
             (-16, -12), "Überarbeitete 2G-Fachwerk-Apotheke mit Eck-Schaufenster & Keller-Tresor"),
        _poi("poi_kirche_pfarrheim", "St.-Jakobus-Kirche & Pfarrheim", "secondary", "d_kirchviertel", (496, 344), (20, 14), 0,
             "Hilfsstation, Gegenmittel-Chance, Konserven", True, 2, "Kirche_BellTower", "historic_stone", 2, 5, 0.60,
             (0, 14), "Neue Kirchenschiff-/Pfarrsaal-Grundstruktur mit Schutzraum & Empore"),
        _poi("poi_postamt_ost", "Altes Postamt & Paketlager", "secondary", "d_kirchviertel", (428, 260), (14, 10), 0,
             "Elektronik, Pakete, Kleinteile", False, 2, None, "plaster_civic", 1, 4, 0.65, (0, -11),
             "Neue 2G-Postfiliale mit Schalterhalle & Paket-Sortierraum"),
        _poi("poi_eisenwaren_sued", "Eisenwaren & Schlosser-Hof", "secondary", "d_handwerker_gassen", (352, 192), (14, 10), 0,
             "Werkzeuge, Bunker-Material, Schrott", False, 1, None, "clinker_shop", 1, 3, 0.65, (0, 11),
             "Überarbeitete Werkstatt + geschlossener Schlosser-Ladehof"),
        _poi("poi_baeckerei_sw", "Eck-Bäckerei & Café", "secondary", "d_handwerker_gassen", (184, 192), (14, 10), 0,
             "Konserven, Vorräte, Haushalt", False, 2, None, "half_timber", 1, 3, 0.70, (0, 11),
             "Neue 2G-Eck-Bäckerei mit Backstube & Café-Gastraum"),
        _poi("poi_nordtor_wache", "Nordtor-Wachhaus & Sperrposten", "secondary", "d_nordwall", (346, 502), (12, 8), 0,
             "9mm-Munition, Taktik-Loot", False, 1, "Nordtor_StoneArch", "stone_guardhouse", 1, 4, 0.55, (14, 8),
             "Überarbeitetes Stadttor-Wachhaus + Barrikaden-Schleuse"),
        _poi("poi_buergerhaus_no", "Buchhandlung & Bürgerhaus NO", "secondary", "d_kirchviertel", (428, 424), (14, 10), 0,
             "Vorräte, Werkzeuge, Dokumente", False, 2, None, "historic_plaster", 1, 3, 0.65, (0, 11),
             "Neues 2G-Altstadt-Bürgerhaus mit Laden-EG"),
    ]

    # Yard-contained Altstadt market & courtyard buildings
    yard_archs = [
        _make_arch_yard("alt_markt_kiosk_w", "arch_markt_pavillon", "d_marktplatz", (262, 336), (8, 6), 0, "pz_altstadt_marktplatz", "market_stall_hub", "half_timber", "cracked", 2001),
        _make_arch_yard("alt_markt_wache_o", "arch_altstadt_buergerhaus", "d_marktplatz", (352, 336), (12, 10), 0, "pz_altstadt_marktplatz", "main_street_altstadt", "historic_cream", "boarded", 2002),
        _make_arch_yard("alt_markt_laden_so", "arch_altstadt_eckhaus", "d_marktplatz", (352, 250), (14, 12), 0, "pz_altstadt_marktplatz", "main_street_altstadt", "half_timber", "cracked", 2003),
        _make_arch_yard("alt_schule_hausmeister", "arch_garage_doppel", "d_schulcampus", (162, 356), (10, 8), 0, "pz_schulcampus_hof", "garage_annex", "clinker_slate", "intact", 2004, reuse_from_map01=True),
        _make_arch_yard("alt_schlosser_schuppen", "arch_gartenhaus_schuppen", "d_handwerker_gassen", (376, 192), (8, 6), 0, "pz_eisenwaren_hof", "garden_shed", "wood_dark", "cracked", 2005, reuse_from_map01=True),
    ]

    paved_zones = [
        _make_paved_zone(
            "pz_altstadt_marktplatz", "Historischer Altstadt-Marktplatz (Kopfsteinpflaster & Marktstände)", "plaza", "concrete",
            252, 236, 366, 371, "poi_altstadt_rathaus", ["r_marktstrasse_ew", "r_rathausstrasse_ns"],
            [
                {"id": "acc_markt_w", "roadId": "r_marktstrasse_ew", "start": [246, 300], "end": [264, 300], "widthMeters": 7.5},
                {"id": "acc_markt_e", "roadId": "r_marktstrasse_ew", "start": [366, 300], "end": [348, 300], "widthMeters": 7.5},
                {"id": "acc_markt_s", "roadId": "r_rathausstrasse_ns", "start": [306, 236], "end": [306, 254], "widthMeters": 7.5},
            ],
            ["poi_altstadt_rathaus", "poi_markt_apotheke", "alt_markt_kiosk_w", "alt_markt_wache_o", "alt_markt_laden_so"],
            border_fence=False,
        ),
        _make_paved_zone(
            "pz_schulcampus_hof", "Schulhof & Not-Lazarett-Vorplatz", "commercial_yard", "asphalt",
            82, 338, 214, 444, "poi_grundschule", ["r_westring", "r_schul_stich"],
            [
                {"id": "acc_schule_e", "roadId": "r_westring", "start": [134, 404], "end": [152, 404], "widthMeters": 6.5},
                {"id": "acc_lazarett_w", "roadId": "r_schul_stich", "start": [126, 367], "end": [115, 367], "widthMeters": 6.0},
            ],
            ["poi_grundschule", "poi_turnhalle_lazarett", "alt_schule_hausmeister"],
            border_fence=True,
            border_style="metal_mesh",
        ),
        _make_paved_zone(
            "pz_kirchplatz_ost", "Kirchplatz & Pfarrhof Ost", "plaza", "concrete",
            471.75, 316, 523.5, 378, "poi_kirche_pfarrheim", ["r_ostring", "r_kirchweg_ost"],
            [{"id": "acc_kirch_w", "roadId": "r_ostring", "start": [472, 344], "end": [484, 344], "widthMeters": 5.5}],
            ["poi_kirche_pfarrheim"],
            border_fence=False,
        ),
        _make_paved_zone(
            "pz_eisenwaren_hof", "Eisenwaren- & Schlosser-Werkhof", "commercial_yard", "asphalt",
            336, 157.75, 389.6, 208, "poi_eisenwaren_sued", ["r_suedwall", "r_pfarrgasse"],
            [{"id": "acc_eisen_s", "roadId": "r_suedwall", "start": [356, 158], "end": [356, 174], "widthMeters": 6.0}],
            ["poi_eisenwaren_sued", "alt_schlosser_schuppen"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_post_hof", "Post-Ladehof & Paketrampe", "commercial_yard", "asphalt",
            408, 244, 464.25, 295.5, "poi_postamt_ost", ["r_marktstrasse_ew", "r_ostring"],
            [{"id": "acc_post_n", "roadId": "r_marktstrasse_ew", "start": [434, 295.5], "end": [434, 278], "widthMeters": 6.0}],
            ["poi_postamt_ost"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_nordtor_apron", "Nordtor-Wachhaus Vorplatz & Stadtmauer-Schleuse", "forecourt", "concrete",
            310.65, 490, 358, 514, "poi_nordtor_wache", ["r_nordtorstrasse_ns"],
            [{"id": "acc_nordtor_w", "roadId": "r_nordtorstrasse_ns", "start": [310.65, 502], "end": [326, 502], "widthMeters": 6.0}],
            ["poi_nordtor_wache"],
            border_fence=True,
            border_style="chainlink",
        ),
    ]

    # Street-facing walkable Altstadt & outer-ring houses (cadastre-exact)
    parcel_specs = [
        # Westwall & Market West (Altstadt Bürgerhäuser + Fachwerk)
        ("alt_w01", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (108, 214), (12, 10), 90, "r_westring", "main_street_altstadt", "half_timber", False),
        ("alt_w02", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (108, 254), (12, 10), 90, "r_westring", "main_street_altstadt", "historic_cream", False),
        ("alt_w03", "arch_altstadt_eckhaus", "d_marktplatz", (174, 272), (14, 12), 0, "r_marktstrasse_ew", "main_street_altstadt", "clinker_terracotta", False),
        ("alt_w04", "arch_altstadt_buergerhaus", "d_marktplatz", (202, 272), (12, 10), 0, "r_marktstrasse_ew", "main_street_altstadt", "half_timber", False),
        ("alt_w05", "arch_altstadt_buergerhaus", "d_marktplatz", (174, 326), (12, 10), 0, "r_marktstrasse_ew", "main_street_altstadt", "plaster_sage", False),
        ("alt_w06", "arch_altstadt_eckhaus", "d_marktplatz", (202, 326), (14, 12), 0, "r_marktstrasse_ew", "main_street_altstadt", "historic_cream", False),
        # Südwall & Handwerker-Gassen
        ("alt_s01", "arch_altstadt_handwerker", "d_handwerker_gassen", (184, 126), (12, 10), 0, "r_suedwall", "suburb_parcel", "clinker_dark", True),
        ("alt_s02", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (222, 126), (12, 10), 0, "r_suedwall", "main_street_altstadt", "half_timber", False),
        ("alt_s03", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (262, 126), (12, 10), 0, "r_suedwall", "main_street_altstadt", "historic_cream", False),
        ("alt_s04", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (262, 184), (12, 10), 0, "r_suedwall", "main_street_altstadt", "plaster_terracotta", False),
        ("alt_s05", "arch_altstadt_handwerker", "d_handwerker_gassen", (352, 126), (12, 10), 0, "r_suedwall", "suburb_parcel", "clinker_terracotta", True),
        ("alt_s06", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (392, 126), (12, 10), 0, "r_suedwall", "main_street_altstadt", "half_timber", False),
        ("alt_s07", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (432, 126), (12, 10), 0, "r_suedwall", "main_street_altstadt", "plaster_sage", False),
        ("alt_s08", "arch_altstadt_handwerker", "d_handwerker_gassen", (432, 184), (12, 10), 0, "r_suedwall", "suburb_parcel", "historic_cream", True),
        # Südtorstraße Zufahrt (reused Map01 residential/MFH)
        ("alt_st01", "arch_reihenhaus_2g", "d_handwerker_gassen", (278, 92), (12, 8), 90, "r_rathausstrasse_ns", "suburb_parcel", "clinker_terracotta", True),
        ("alt_st02", "arch_reihenhaus_2g", "d_handwerker_gassen", (334, 92), (12, 8), 90, "r_rathausstrasse_ns", "suburb_parcel", "plaster_sage", True),
        # Ostwall & Kirchviertel
        ("alt_o01", "arch_altstadt_buergerhaus", "d_kirchviertel", (496, 214), (12, 10), 90, "r_ostring", "main_street_altstadt", "half_timber", False),
        ("alt_o02", "arch_altstadt_buergerhaus", "d_kirchviertel", (496, 254), (12, 10), 90, "r_ostring", "main_street_altstadt", "historic_cream", False),
        ("alt_o03", "arch_altstadt_buergerhaus", "d_kirchviertel", (424, 330), (12, 10), 0, "r_marktstrasse_ew", "main_street_altstadt", "clinker_terracotta", False),
        ("alt_o04", "arch_altstadt_eckhaus", "d_kirchviertel", (424, 366), (14, 12), 0, "r_pfarrgasse", "main_street_altstadt", "half_timber", False),
        ("alt_o05", "arch_efh_satteldach_a", "d_kirchviertel", (496, 174), (12, 10), 90, "r_ostring", "suburb_parcel", "plaster_terracotta", True),
        # Nordwall & Rathausstraße Nord
        ("alt_n01", "arch_altstadt_buergerhaus", "d_nordwall", (276, 412), (12, 10), 90, "r_nordtorstrasse_ns", "main_street_altstadt", "historic_cream", False),
        ("alt_n02", "arch_altstadt_buergerhaus", "d_nordwall", (276, 446), (12, 10), 90, "r_nordtorstrasse_ns", "main_street_altstadt", "half_timber", False),
        ("alt_n03", "arch_altstadt_buergerhaus", "d_nordwall", (336, 412), (12, 10), 90, "r_nordtorstrasse_ns", "main_street_altstadt", "clinker_terracotta", False),
        ("alt_n04", "arch_altstadt_buergerhaus", "d_nordwall", (336, 446), (12, 10), 90, "r_nordtorstrasse_ns", "main_street_altstadt", "plaster_sage", False),
        ("alt_n05", "arch_mfh_eckhaus_2g", "d_nordwall", (264, 502), (14, 12), 0, "r_westring", "main_street", "historic_cream", False),
        ("alt_n06", "arch_efh_satteldach_a", "d_nordwall", (166, 496), (12, 10), 0, "r_nordwall_promenade", "suburb_parcel", "plaster_terracotta", False),
        ("alt_n07", "arch_efh_bungalow", "d_nordwall", (446, 496), (12, 10), 0, "r_nordwall_promenade", "suburb_parcel", "plaster_sage", False),
        ("alt_n08", "arch_efh_satteldach_a", "d_schulcampus", (94, 272), (12, 10), 0, "r_marktstrasse_ew", "suburb_parcel", "clinker_terracotta", True),
        ("alt_n09", "arch_efh_satteldach_a", "d_schulcampus", (94, 326), (12, 10), 0, "r_marktstrasse_ew", "suburb_parcel", "historic_cream", True),
    ]

    map01_reused = {"arch_efh_satteldach_a", "arch_efh_bungalow", "arch_reihenhaus_2g", "arch_doppelhaus", "arch_mfh_eckhaus_2g", "arch_garage_doppel", "arch_gartenhaus_schuppen"}
    parcel_archs = []
    for idx, (bid, aid, did, ctr, fp, rot, frid, ltype, pal, drv) in enumerate(parcel_specs):
        parcel_archs.append(_make_arch_parcel(
            bid, aid, did, ctr, fp, rot, frid, rb,
            lot_type=ltype, palette_id=pal, damage=("cracked" if idx % 3 == 0 else "intact"),
            seed=2100 + idx, back_pad=3.2, side_pad=1.8, add_driveway=drv,
            reuse_from_map01=(aid in map01_reused),
        ))

    return {
        "schemaVersion": "1.0",
        "sectorId": "sector_02_altstadt",
        "sceneName": "Map02_Altstadt",
        "displayName": "Sektor 02: Altstadt-Markt & Schule (v4)",
        "subtitle": "600×600 m Historischer Ortskern · Neuer Marktplatz, Schulcampus, Lazarett, Kirchhügel & 100 % begehbare Altstadt-Gassen",
        "tier": "suburb_entry",
        "worldSizeMeters": 600.0,
        "seed": 20260204,
        "balancing": {
            "raidDurationSeconds": 1680,
            "infectionTimerSeconds": 420.0,
            "noiseScaleMultiplier": 1.30,
            "poiActiveRadiusMeters": 135.0,
            "hordeSpawnConfig": {"enabled": True, "minIntervalSeconds": 210.0, "maxIntervalSeconds": 360.0, "minSize": 5, "maxSize": 8, "walkerRatio": 0.6},
        },
        "terrain": {
            "heightmapResolution": 1025,
            "layerPreset": "altstadt_historic",
            "maxElevationMeters": 40.0,
            "baseElevationMeters": 10.0,
            "hillAmplitudeMeters": 4.2,
            "noiseScaleMeters": 130.0,
            "flatPadBufferMeters": 2.5,
            "flatPadBlendMeters": 14.0,
            "slopeDirection": [0.80, 0.55],
            "slopeDeltaMeters": 6.4,
            "perimeterHills": {"enabled": True, "bandWidthMeters": 70.0, "heightMeters": 15.0, "roughness": 0.52},
            "elevationFeatures": [
                {"kind": "hill", "center": [556, 352], "radiusMeters": 95.0, "deltaMeters": 3.5},
                {"kind": "ridge", "center": [306, 530], "radiusMeters": 115.0, "deltaMeters": 4.2},
                {"kind": "basin", "center": [165, 220], "radiusMeters": 90.0, "deltaMeters": -2.2},
                {"kind": "hill", "center": [105, 470], "radiusMeters": 95.0, "deltaMeters": 4.8},
            ],
        },
        "districts": [
            {"id": "d_marktplatz", "name": "Altstadt-Marktplatz", "theme": "historic_market", "center": [306, 302], "radiusMeters": 92.0, "labelPos": [232, 404], "colorHint": "#D9A426"},
            {"id": "d_schulcampus", "name": "Schulcampus & Lazarett", "theme": "school_shelter", "center": [152, 388], "radiusMeters": 96.0, "labelPos": [112, 476], "colorHint": "#4A90B8"},
            {"id": "d_handwerker_gassen", "name": "Handwerker-Gassen Süd", "theme": "dense_alleys", "center": [296, 164], "radiusMeters": 105.0, "labelPos": [210, 88], "colorHint": "#B86B4B"},
            {"id": "d_kirchviertel", "name": "Kirchhügel & Pfarrviertel", "theme": "church_hill", "center": [472, 336], "radiusMeters": 96.0, "labelPos": [512, 466], "colorHint": "#C74C3C"},
            {"id": "d_nordwall", "name": "Stadtmauer & Nordwall", "theme": "wall_park", "center": [306, 496], "radiusMeters": 92.0, "labelPos": [224, 558], "colorHint": "#4E8A57"},
        ],
        "roads": roads,
        "pois": pois,
        "pavedZones": paved_zones,
        "archetypeBuildings": yard_archs + parcel_archs,
        "playerSpawns": [
            {"id": "sp_suedtor", "name": "Südtor-Zufahrt", "position": [306, 56], "facingDegrees": 0, "districtId": "d_handwerker_gassen"},
            {"id": "sp_sw_gasse", "name": "Südwest-Wall", "position": [134, 112], "facingDegrees": 25, "districtId": "d_handwerker_gassen"},
            {"id": "sp_ost_hang", "name": "Kirchhang Ost", "position": [548, 296], "facingDegrees": 270, "districtId": "d_kirchviertel"},
            {"id": "sp_so_mauer", "name": "Südost-Stadtmauer", "position": [468, 112], "facingDegrees": 335, "districtId": "d_handwerker_gassen"},
        ],
        "exfils": [
            {"id": "ex_quiet_west", "name": "Westtunnel Schulring (Ruhig)", "kind": "quiet_edge", "position": [48, 300], "radiusMeters": 4.2, "countdownSeconds": 8.0, "alarmNoiseRadiusMeters": 0.0, "labelOffset": [18, -16]},
            {"id": "ex_quiet_nordwall", "name": "Nordwall-Tunnel (Ruhig)", "kind": "quiet_edge", "position": [306, 558], "radiusMeters": 4.2, "countdownSeconds": 8.0, "alarmNoiseRadiusMeters": 0.0, "labelOffset": [0, -16]},
            {"id": "ex_loud_marktbrunnen", "name": "Marktbrunnen-Alarm (Laut)", "kind": "loud_early", "position": [306, 300], "radiusMeters": 4.0, "countdownSeconds": 10.0, "alarmNoiseRadiusMeters": 60.0, "labelOffset": [0, -16]},
            {"id": "ex_loud_kirchplatz", "name": "Kirchplatz-Glocke (Laut)", "kind": "loud_early", "position": [468, 388], "radiusMeters": 4.0, "countdownSeconds": 10.0, "alarmNoiseRadiusMeters": 55.0, "labelOffset": [26, 12]},
        ],
        "storytellingVignettes": [
            {"id": "vig_markt_staende", "category": "commercial_yard", "name": "Geplünderter Wochenmarkt & Brunnen-Barrikade", "center": [306, 316], "radiusMeters": 20.0},
            {"id": "vig_markt_apotheke_stau", "category": "evac_traffic_jam", "name": "Evakuierungs-Stau Marktstraße West", "center": [196, 300], "radiusMeters": 18.0},
            {"id": "vig_schule_triage", "category": "triage_medical", "name": "Not-Lazarett Triage-Zelte & RTW", "center": [106, 398], "radiusMeters": 18.0},
            {"id": "vig_suedtor_sperre", "category": "quarantine_roadblock", "name": "Quarantäne-Sperre Südtor", "center": [306, 154], "radiusMeters": 16.0},
            {"id": "vig_nordtor_sperre", "category": "quarantine_roadblock", "name": "Stadtmauer-Sperre Nordtor", "center": [306, 472], "radiusMeters": 16.0},
            {"id": "vig_kirch_triage", "category": "triage_medical", "name": "Pfarrhof-Hilfsstation & Vorräte", "center": [474, 344], "radiusMeters": 14.0},
            {"id": "vig_ost_stau", "category": "evac_traffic_jam", "name": "Flucht-Stau Ost-Ausfahrt", "center": [508, 298], "radiusMeters": 16.0},
            {"id": "vig_eisen_hof", "category": "commercial_yard", "name": "Schlosser-Hof mit Paletten & Werkbänken", "center": [366, 174], "radiusMeters": 14.0},
            {"id": "vig_post_hof", "category": "commercial_yard", "name": "Post-Transporter & Pakete", "center": [442, 278], "radiusMeters": 14.0},
            {"id": "vig_nordwall_camp", "category": "survivor_camp", "name": "Überlebenden-Lager am Nordwall", "center": [216, 514], "radiusMeters": 16.0},
            {"id": "vig_pfarrgarten_camp", "category": "survivor_camp", "name": "Späher-Camp im Kirchhang-Wald", "center": [526, 412], "radiusMeters": 14.0},
            {"id": "vig_west_sperre", "category": "quarantine_roadblock", "name": "Westwall-Barrikade", "center": [104, 300], "radiusMeters": 14.0},
        ],
        "dressingZones": [
            {"id": "dz_forest_nw", "kind": "forest_edge", "center": [62, 520], "radiusMeters": 72.0, "density": 0.90},
            {"id": "dz_forest_ne", "kind": "forest_edge", "center": [538, 520], "radiusMeters": 72.0, "density": 0.90},
            {"id": "dz_forest_sw", "kind": "forest_edge", "center": [62, 82], "radiusMeters": 70.0, "density": 0.90},
            {"id": "dz_forest_se", "kind": "forest_edge", "center": [538, 82], "radiusMeters": 70.0, "density": 0.90},
            {"id": "dz_nordwall_park_w", "kind": "park_trees", "center": [214, 526], "radiusMeters": 56.0, "density": 0.80},
            {"id": "dz_nordwall_park_e", "kind": "park_trees", "center": [406, 526], "radiusMeters": 56.0, "density": 0.80},
        ],
        "worldDetails": {"minReliefMeters": 14.0},
    }


# =============================================================================
# SEKTOR 03: KLÄRWERK & KLEINGÄRTEN (eng an T_SectorMap_Suburb.png)
# =============================================================================
def build_sector_03() -> dict:
    roads = [
        {"id": "r_uferstrasse_ns", "name": "Uferstraße (Nord-Süd)", "kind": "main_road", "widthMeters": 9.0, "surface": "asphalt",
         "points": [[248, 560], [242, 456], [238, 356], [256, 266], [286, 178], [334, 118], [406, 52]]},
        {"id": "r_klaerwerk_ost", "name": "Klärwerks-Zufahrt & Schleusenstraße", "kind": "main_road", "widthMeters": 8.5, "surface": "asphalt",
         "points": [[56, 356], [148, 356], [238, 356], [300, 326], [374, 296], [420, 226], [510, 226], [546, 226]]},
        {"id": "r_klaerwerk_ring", "name": "Klärwerk-Betriebsring", "kind": "side_street", "widthMeters": 7.5, "surface": "asphalt",
         "points": [[242, 456], [312, 496], [414, 496], [426, 412], [418, 336], [374, 296]]},
        {"id": "r_nordsteg_weg", "name": "Nord-Rohrsteg (Flussbrücke)", "kind": "footpath", "widthMeters": 4.2, "surface": "concrete",
         "points": [[414, 496], [472, 504], [534, 514]]},
        {"id": "r_kleingarten_haupt", "name": "Kleingarten-Hauptweg", "kind": "side_street", "widthMeters": 6.5, "surface": "asphalt",
         "points": [[58, 186], [146, 186], [224, 186], [286, 178]]},
        {"id": "r_kleingarten_nord", "name": "Laubenweg Nord", "kind": "alley", "widthMeters": 4.5, "surface": "gravel",
         "points": [[146, 186], [146, 266], [256, 266]]},
        {"id": "r_kleingarten_sued", "name": "Laubenweg Süd & Feldweg", "kind": "footpath", "widthMeters": 4.2, "surface": "gravel",
         "points": [[160, 62], [160, 128], [224, 128], [224, 186]]},
        {"id": "r_kleingarten_mitte", "name": "Parzellen-Quergang", "kind": "footpath", "widthMeters": 3.8, "surface": "gravel",
         "points": [[146, 266], [146, 356]]},
        {"id": "r_sued_uferpfad", "name": "Uferpfad Süd (Anglerweg)", "kind": "footpath", "widthMeters": 4.2, "surface": "gravel",
         "points": [[420, 226], [412, 148], [406, 52]]},
        {"id": "r_anglerheim_stegweg", "name": "Anglerheim-Uferweg", "kind": "footpath", "widthMeters": 3.6, "surface": "gravel",
         "points": [[412, 148], [438, 134]]},
        {"id": "r_becken_betriebsweg", "name": "Klärbecken-Wartungssteg", "kind": "footpath", "widthMeters": 3.6, "surface": "concrete",
         "points": [[242, 434], [308, 434], [345, 390], [374, 390]]},
        {"id": "r_kleingarten_west", "name": "Laubenweg West", "kind": "footpath", "widthMeters": 3.6, "surface": "gravel",
         "points": [[94, 128], [94, 186], [94, 266], [146, 266]]},
        {"id": "r_kleingarten_sued_quer", "name": "Garten-Querweg Süd", "kind": "footpath", "widthMeters": 3.6, "surface": "gravel",
         "points": [[94, 128], [160, 128]]},
    ]
    rb = {r["id"]: r for r in roads}

    pois = [
        _poi("poi_klaerwerk_labor", "Klärwerk Betriebsgebäude & Labor", "main", "d_klaerwerk_becken", (278, 412), (20, 14), 0,
             "Chemikalien, Labor-Medizin, Elektronik", True, 2, "Klaerwerk_ControlFacade", "industrial_concrete", 3, 6, 0.55,
             (-16, 14), "Neues 2G-Klärwerks-Betriebsgebäude mit Wasser-Labor, Leitwarte & Chemikalienlager"),
        _poi("poi_pumpwerk_rechen", "Pumpwerk & Rechenhalle", "main", "d_klaerwerk_becken", (400, 390), (18, 12), 0,
             "Ersatzteile, Werkbank-Material, Generatoren", False, 2, "Pumpwerk_PipeManifold", "corrugated_industrial", 3, 6, 0.55,
             (14, 14), "Neue 2G-Maschinenhalle mit Großpumpen, Laufkatze & Rohrkeller"),
        _poi("poi_schleusenhaus", "Schleusen-Kontrollhaus & Posten", "main", "d_flussufer_schleuse", (426, 252), (16, 12), 0,
             "Taktik-Loot, Werkzeug, Munition", False, 2, "Schleuse_ControlBridge", "concrete_panel", 3, 5, 0.55,
             (-14, 12), "Neues 2G-Schleusen-Wachhaus direkt vor der Quarantäne-Flussbrücke"),
        _poi("poi_vereinsheim_triage", "Kleingarten-Vereinsheim & Sanitätszelt", "main", "d_kleingaerten_sw", (204, 232), (16, 12), 0,
             "Gegenmittel-Depot, Vorräte, Gartengeräte", True, 1, "Vereinsheim_PorchSign", "plaster_wood", 2, 5, 0.60,
             (-12, -13), "Neues 1G-Vereinsheim mit Schankraum, Vorratskeller & Sanitäts-Vorplatz"),
        _poi("poi_schlammhalle", "Schlamm-Trockenhalle & Werkhof", "secondary", "d_betriebshof_nord", (276, 368), (18, 10), 0,
             "Chemikalien, Ersatzteile", False, 1, None, "corrugated_industrial", 2, 4, 0.60, (0, -11),
             "Neue 1G-Industriehalle mit offenen Werkbänken & IBC-Tanks"),
        _poi("poi_trafo_nord", "Trafo- & Notstromhaus Nord", "secondary", "d_betriebshof_nord", (212, 488), (12, 10), 0,
             "Elektronik, Werkbank-Material", False, 1, None, "concrete_panel", 1, 3, 0.65, (-12, 11),
             "Neues 1G-Schaltwerk & Diesel-Generator-Raum"),
        _poi("poi_gaertnerei", "Gärtnerei & Gewächshaus-Lager", "secondary", "d_vorstadt_rand", (112, 316), (14, 10), 0,
             "Vorräte, Chemikalien, Werkzeuge", False, 1, "Gaertnerei_GlassRoof", "glass_wood", 1, 3, 0.65, (-6, -11),
             "Neues begehbares Glas-Gewächshaus + Verkaufs-Schuppen"),
        _poi("poi_anglerheim", "Anglerheim & Bootshaus Süd", "secondary", "d_flussufer_schleuse", (451, 134), (14, 10), 0,
             "Vorräte, Ersatzteile, Erste-Hilfe", False, 1, "Bootshaus_Pier", "wood_weathered", 1, 3, 0.65, (-14, -11),
             "Neues 1G-Holz-Bootshaus am Flussufer"),
        _poi("poi_duengerlager", "Geräte- & Düngerlager West", "secondary", "d_kleingaerten_sw", (104, 154), (12, 8), 0,
             "Chemikalien, Werkzeuge", False, 1, None, "corrugated_industrial", 1, 3, 0.65, (0, -10),
             "Begehbare Metall-Lagerhalle am Kleingarten-Westrand"),
        _poi("poi_ostufer_bunker", "Ostufer-Wachbunker (Sperrlinie)", "secondary", "d_flussufer_schleuse", (530, 254), (12, 10), 0,
             "Munition, Militär-Vorräte, Schutzwesten", False, 1, "Sperrlinie_Watchtower", "concrete_bunker", 2, 4, 0.50, (0, 12),
             "Neuer befestigter 1G-Brückenkopf-Wachbunker jenseits des Flusses"),
    ]

    yard_archs = [
        _make_arch_yard("kw_pump_kiosk_1", "arch_pump_kiosk", "d_klaerwerk_becken", (302, 448), (8, 6), 0, "pz_klaerwerk_gelaende", "utility_kiosk", "concrete_panel", "cracked", 3001),
        _make_arch_yard("kw_pump_kiosk_2", "arch_pump_kiosk", "d_klaerwerk_becken", (392, 444), (8, 6), 0, "pz_klaerwerk_gelaende", "utility_kiosk", "concrete_panel", "cracked", 3002),
        _make_arch_yard("kw_werk_garage", "arch_garage_doppel", "d_betriebshof_nord", (282, 444), (10, 8), 0, "pz_klaerwerk_gelaende", "garage_annex", "clinker_dark", "intact", 3003, reuse_from_map01=True),
        _make_arch_yard("kw_schleuse_hut", "arch_gartenhaus_schuppen", "d_flussufer_schleuse", (412, 268), (8, 6), 0, "pz_schleusen_hof", "garden_shed", "timber_shed", "cracked", 3004, reuse_from_map01=True),
    ]

    paved_zones = [
        _make_paved_zone(
            "pz_klaerwerk_gelaende", "Klärwerk-Betriebsgelände & Becken-Umfeld", "commercial_yard", "concrete",
            245.5, 342, 421.5, 488.0, "poi_klaerwerk_labor", ["r_uferstrasse_ns", "r_klaerwerk_ring"],
            [
                {"id": "acc_kw_w", "roadId": "r_uferstrasse_ns", "start": [244, 412], "end": [260, 412], "widthMeters": 6.5},
                {"id": "acc_kw_n", "roadId": "r_klaerwerk_ring", "start": [316, 492], "end": [316, 476], "widthMeters": 6.5},
            ],
            ["poi_klaerwerk_labor", "poi_pumpwerk_rechen", "poi_schlammhalle", "kw_pump_kiosk_1", "kw_pump_kiosk_2", "kw_werk_garage"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_schleusen_hof", "Schleusen-Vorplatz & Brücken-Checkpoint", "commercial_yard", "asphalt",
            402, 230.35, 444, 278, "poi_schleusenhaus", ["r_klaerwerk_ost"],
            [{"id": "acc_schleuse_w", "roadId": "r_klaerwerk_ost", "start": [424, 230.35], "end": [424, 242], "widthMeters": 6.5}],
            ["poi_schleusenhaus", "kw_schleuse_hut"],
            border_fence=True,
            border_style="chainlink",
        ),
        _make_paved_zone(
            "pz_vereins_parkplatz", "Kleingarten-Vereinsplatz & Sanitäts-Parkplatz", "parking_lot", "asphalt",
            182, 189.25, 236, 256, "poi_vereinsheim_triage", ["r_kleingarten_haupt"],
            [{"id": "acc_verein_s", "roadId": "r_kleingarten_haupt", "start": [204, 189.25], "end": [204, 206], "widthMeters": 6.0}],
            ["poi_vereinsheim_triage"],
            border_fence=True,
            border_style="low_wall",
        ),
    ]

    # Kleingarten-Lauben (reused arch_gartenhaus_schuppen!) + Vorstadt-Randhäuser NW (reused Map01 EFHs!)
    parcel_specs = [
        # Vorstadt-Rand NW entlang r_klaerwerk_ost (Wiederverwendung Map01-Wohnhäuser!)
        ("kw_res_nw1", "arch_efh_satteldach_a", "d_vorstadt_rand", (102, 384), (12, 10), 0, "r_klaerwerk_ost", "suburb_parcel", "clinker_terracotta", True),
        ("kw_res_nw2", "arch_efh_bungalow", "d_vorstadt_rand", (142, 384), (12, 10), 0, "r_klaerwerk_ost", "suburb_parcel", "plaster_sage", True),
        ("kw_res_nw3", "arch_doppelhaus", "d_vorstadt_rand", (184, 384), (16, 10), 0, "r_klaerwerk_ost", "suburb_parcel", "historic_cream", True),
        ("kw_res_nw4", "arch_efh_satteldach_a", "d_vorstadt_rand", (206, 428), (12, 10), 90, "r_uferstrasse_ns", "suburb_parcel", "plaster_terracotta", True),
        ("kw_res_nw5", "arch_garage_doppel", "d_vorstadt_rand", (184, 326), (10, 8), 0, "r_klaerwerk_ost", "garage_annex", "clinker_slate", True),
        # Dichtes Kleingarten-Areal SW (Lauben auf Parzellen — Wiederverwendung arch_gartenhaus_schuppen + neues Gewächshaus!)
        ("kg_01", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (112, 214), (8, 6), 0, "r_kleingarten_haupt", "garden_shed", "wood_weathered", False),
        ("kg_02", "arch_gewaechshaus_schuppen", "d_kleingaerten_sw", (166, 214), (8, 6), 0, "r_kleingarten_haupt", "garden_shed", "glass_wood", False),
        ("kg_03", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (122, 236), (8, 6), 90, "r_kleingarten_nord", "garden_shed", "wood_dark", False),
        ("kg_04", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (122, 254), (8, 6), 90, "r_kleingarten_nord", "garden_shed", "wood_weathered", False),
        ("kg_05", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (174, 294), (8, 6), 0, "r_kleingarten_nord", "garden_shed", "wood_weathered", False),
        ("kg_06", "arch_gewaechshaus_schuppen", "d_kleingaerten_sw", (214, 294), (8, 6), 0, "r_kleingarten_nord", "garden_shed", "glass_wood", False),
        ("kg_07", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (134, 158), (8, 6), 0, "r_kleingarten_haupt", "garden_shed", "wood_dark", False),
        ("kg_08", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (166, 158), (8, 6), 0, "r_kleingarten_haupt", "garden_shed", "wood_weathered", False),
        ("kg_09", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (196, 158), (8, 6), 0, "r_kleingarten_haupt", "garden_shed", "wood_dark", False),
        ("kg_10", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (134, 102), (8, 6), 90, "r_kleingarten_sued", "garden_shed", "wood_weathered", False),
        ("kg_11", "arch_gewaechshaus_schuppen", "d_kleingaerten_sw", (190, 102), (8, 6), 0, "r_kleingarten_sued", "garden_shed", "glass_wood", False),
        ("kg_12", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (254, 146), (8, 6), 90, "r_kleingarten_sued", "garden_shed", "wood_dark", False),
        ("kg_13", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (254, 212), (8, 6), 90, "r_uferstrasse_ns", "garden_shed", "wood_weathered", False),
        ("kg_14", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (312, 218), (8, 6), 90, "r_uferstrasse_ns", "garden_shed", "wood_dark", False),
        ("kg_15", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (286, 134), (8, 6), 0, "r_uferstrasse_ns", "garden_shed", "wood_weathered", False),
        ("kg_16", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (342, 86), (8, 6), 0, "r_uferstrasse_ns", "garden_shed", "wood_dark", False),
    ]
    map01_reused = {"arch_efh_satteldach_a", "arch_efh_bungalow", "arch_doppelhaus", "arch_garage_doppel", "arch_gartenhaus_schuppen"}
    parcel_archs = [
        _make_arch_parcel(
            bid, aid, did, ctr, fp, rot, frid, rb,
            lot_type=ltype, palette_id=pal, damage=("cracked" if i % 2 == 0 else "boarded"),
            seed=3100 + i, back_pad=2.8, side_pad=1.8, add_driveway=drv,
            reuse_from_map01=(aid in map01_reused),
        )
        for i, (bid, aid, did, ctr, fp, rot, frid, ltype, pal, drv) in enumerate(parcel_specs)
    ]

    return {
        "schemaVersion": "1.0",
        "sectorId": "sector_03_klaerwerk",
        "sceneName": "Map03_Klaerwerk",
        "displayName": "Sektor 03: Klärwerk & Kleingärten",
        "subtitle": "600×600 m Flussufer & Becken-Anlage · 4 Runde Klärbecken, Pumpwerk, verwucherte Kleingärten & Quarantäne-Schleuse",
        "tier": "mid_river_industry",
        "worldSizeMeters": 600.0,
        "seed": 20260304,
        "balancing": {
            "raidDurationSeconds": 1800,
            "infectionTimerSeconds": 420.0,
            "noiseScaleMultiplier": 1.30,
            "poiActiveRadiusMeters": 140.0,
            "hordeSpawnConfig": {"enabled": True, "minIntervalSeconds": 200.0, "maxIntervalSeconds": 330.0, "minSize": 5, "maxSize": 8, "walkerRatio": 0.58},
        },
        "terrain": {
            "heightmapResolution": 1025,
            "layerPreset": "industrial_decay",
            "maxElevationMeters": 38.0,
            "baseElevationMeters": 11.5,
            "hillAmplitudeMeters": 3.6,
            "noiseScaleMeters": 135.0,
            "flatPadBufferMeters": 2.5,
            "flatPadBlendMeters": 14.0,
            "slopeDirection": [-0.85, 0.35],
            "slopeDeltaMeters": 6.0,
            "perimeterHills": {"enabled": True, "bandWidthMeters": 68.0, "heightMeters": 14.5, "roughness": 0.50},
            "elevationFeatures": [
                {"kind": "hill", "center": [95, 470], "radiusMeters": 115.0, "deltaMeters": 2.4},
                {"kind": "hill", "center": [540, 390], "radiusMeters": 90.0, "deltaMeters": 5.5},
                {"kind": "basin", "center": [350, 120], "radiusMeters": 95.0, "deltaMeters": -3.2},
            ],
        },
        "sectorFeatures": {
            "waterways": [
                {"id": "ww_quarantaene_fluss", "name": "Quarantäne-Fluss", "widthMeters": 36.0, "depthMeters": 3.8,
                 "points": [[476, 600], [472, 504], [462, 390], [464, 290], [468, 226], [482, 130], [504, 0]]},
            ],
            "bridges": [
                {"id": "br_schleusenbruecke", "roadId": "r_klaerwerk_ost", "start": [442, 226], "end": [496, 226], "widthMeters": 9.5},
                {"id": "br_nord_rohrsteg", "roadId": "r_nordsteg_weg", "start": [446, 501], "end": [500, 509], "widthMeters": 4.8},
            ],
            "clarifierBasins": [
                {"id": "cb_round_nw", "kind": "circular", "center": [326, 412], "radiusMeters": 14.5, "bridgeAngleDeg": 30},
                {"id": "cb_round_ne", "kind": "circular", "center": [364, 412], "radiusMeters": 14.5, "bridgeAngleDeg": 120},
                {"id": "cb_round_sw", "kind": "circular", "center": [326, 368], "radiusMeters": 14.5, "bridgeAngleDeg": 65},
                {"id": "cb_round_se", "kind": "circular", "center": [364, 368], "radiusMeters": 14.5, "bridgeAngleDeg": 150},
                {"id": "cb_rect_w", "kind": "rectangular", "center": [328, 468], "sizeMeters": [26.0, 13.0], "rotationY": 0},
                {"id": "cb_rect_e", "kind": "rectangular", "center": [370, 468], "sizeMeters": [26.0, 13.0], "rotationY": 0},
            ],
        },
        "districts": [
            {"id": "d_klaerwerk_becken", "name": "Klärwerk & Becken-Anlage", "theme": "water_plant", "center": [344, 412], "radiusMeters": 92.0, "labelPos": [346, 520], "colorHint": "#3BA3B8"},
            {"id": "d_betriebshof_nord", "name": "Pumpwerk & Werkhof Nord", "theme": "industrial_yard", "center": [248, 424], "radiusMeters": 86.0, "labelPos": [162, 526], "colorHint": "#D9A426"},
            {"id": "d_kleingaerten_sw", "name": "Kleingärten & Parzellen", "theme": "allotments", "center": [182, 188], "radiusMeters": 108.0, "labelPos": [92, 118], "colorHint": "#5EA352"},
            {"id": "d_vorstadt_rand", "name": "Uferstraße & Vorstadtrand", "theme": "suburb_edge", "center": [134, 354], "radiusMeters": 84.0, "labelPos": [92, 434], "colorHint": "#B87A50"},
            {"id": "d_flussufer_schleuse", "name": "Flussufer & Schleusenlinie", "theme": "river_checkpoint", "center": [454, 214], "radiusMeters": 96.0, "labelPos": [518, 138], "colorHint": "#C74C3C"},
        ],
        "roads": roads,
        "pois": pois,
        "pavedZones": paved_zones,
        "archetypeBuildings": yard_archs + parcel_archs,
        "playerSpawns": [
            {"id": "sp_nw_vorstadt", "name": "Vorstadt-Zufahrt NW", "position": [68, 356], "facingDegrees": 90, "districtId": "d_vorstadt_rand"},
            {"id": "sp_west_garten", "name": "Kleingarten-Pfad West", "position": [66, 186], "facingDegrees": 90, "districtId": "d_kleingaerten_sw"},
            {"id": "sp_nord_damm", "name": "Norddamm-Zufahrt", "position": [248, 548], "facingDegrees": 180, "districtId": "d_betriebshof_nord"},
            {"id": "sp_sw_feldweg", "name": "Südwest-Feldweg", "position": [160, 68], "facingDegrees": 0, "districtId": "d_kleingaerten_sw"},
        ],
        "exfils": [
            {"id": "ex_quiet_ufer_sued", "name": "Uferpfad Süd (Ruhig)", "kind": "quiet_edge", "position": [406, 56], "radiusMeters": 4.2, "countdownSeconds": 8.0, "alarmNoiseRadiusMeters": 0.0, "labelOffset": [0, 16]},
            {"id": "ex_quiet_nord_steg", "name": "Ostufer-Steg Nord (Ruhig)", "kind": "quiet_edge", "position": [534, 514], "radiusMeters": 4.2, "countdownSeconds": 8.0, "alarmNoiseRadiusMeters": 0.0, "labelOffset": [-10, -16]},
            {"id": "ex_loud_schleuse", "name": "Schleusenbrücke (Laut)", "kind": "loud_early", "position": [468, 226], "radiusMeters": 4.2, "countdownSeconds": 10.0, "alarmNoiseRadiusMeters": 60.0, "labelOffset": [12, -18]},
            {"id": "ex_loud_becken", "name": "Klärbecken-Sirene (Laut)", "kind": "loud_early", "position": [345, 390], "radiusMeters": 4.0, "countdownSeconds": 10.0, "alarmNoiseRadiusMeters": 56.0, "labelOffset": [0, -16]},
        ],
        "storytellingVignettes": [
            {"id": "vig_schleuse_sperre", "category": "quarantine_roadblock", "name": "Sperrlinie & Sandsack-Schleuse vor Brücke", "center": [432, 226], "radiusMeters": 18.0},
            {"id": "vig_bruecke_stau", "category": "evac_traffic_jam", "name": "Blockierte Flucht-Autos vor der Schleusenbrücke", "center": [356, 296], "radiusMeters": 18.0},
            {"id": "vig_verein_triage", "category": "triage_medical", "name": "Improvisiertes Sanitätszelt am Vereinsheim", "center": [224, 212], "radiusMeters": 14.0},
            {"id": "vig_kw_hof", "category": "commercial_yard", "name": "Chemikalien-Fässer & Wartungs-LKW", "center": [286, 386], "radiusMeters": 16.0},
            {"id": "vig_pump_hof", "category": "commercial_yard", "name": "Rohr-Lager & Notstrom-Anhänger", "center": [406, 352], "radiusMeters": 14.0},
            {"id": "vig_ufer_camp", "category": "survivor_camp", "name": "Verlassenes Angler-Camp am Fluss", "center": [362, 178], "radiusMeters": 15.0},
            {"id": "vig_garten_camp", "category": "survivor_camp", "name": "Plünderer-Lager zwischen Lauben", "center": [86, 292], "radiusMeters": 14.0},
            {"id": "vig_ost_sperre", "category": "quarantine_roadblock", "name": "Stacheldraht-Sperre Ostufer", "center": [512, 226], "radiusMeters": 14.0},
            {"id": "vig_west_stau", "category": "evac_traffic_jam", "name": "Abgestellte PKW am Vorstadtrand", "center": [146, 356], "radiusMeters": 16.0},
            {"id": "vig_nord_sperre", "category": "quarantine_roadblock", "name": "Tor-Barrikade Klärwerk Nord", "center": [244, 488], "radiusMeters": 14.0},
        ],
        "dressingZones": [
            {"id": "dz_forest_nw", "kind": "forest_edge", "center": [64, 520], "radiusMeters": 82.0, "density": 0.90},
            {"id": "dz_forest_sw", "kind": "forest_edge", "center": [62, 72], "radiusMeters": 72.0, "density": 0.90},
            {"id": "dz_forest_ost_n", "kind": "forest_edge", "center": [548, 420], "radiusMeters": 64.0, "density": 0.85},
            {"id": "dz_forest_ost_s", "kind": "forest_edge", "center": [552, 108], "radiusMeters": 72.0, "density": 0.90},
            {"id": "dz_ufer_baeume", "kind": "park_trees", "center": [356, 206], "radiusMeters": 52.0, "density": 0.70},
        ],
        "worldDetails": {"minReliefMeters": 14.0},
    }


# =============================================================================
# SEKTOR 04: ST. ELISABETH KLINIK & GEWERBE (eng an T_SectorMap_Suburb.png)
# =============================================================================
def build_sector_04() -> dict:
    roads = [
        {"id": "r_klinikallee_ew", "name": "Klinik-Allee (Hauptzufahrt)", "kind": "main_road", "widthMeters": 10.0, "surface": "asphalt",
         "points": [[40, 240], [148, 240], [248, 240], [344, 274], [434, 274], [556, 334]]},
        {"id": "r_gewerbering_ns", "name": "Gewerbepark-Achse Ost", "kind": "main_road", "widthMeters": 9.0, "surface": "asphalt",
         "points": [[434, 86], [434, 174], [434, 274], [434, 398], [434, 558]]},
        {"id": "r_klinik_ring_n", "name": "Klinik-Nordring", "kind": "side_street", "widthMeters": 8.0, "surface": "asphalt",
         "points": [[148, 240], [148, 366], [176, 456], [286, 466], [434, 444]]},
        {"id": "r_helipad_zufahrt", "name": "Rettungszufahrt Helipad Süd", "kind": "side_street", "widthMeters": 7.5, "surface": "asphalt",
         "points": [[248, 240], [300, 174], [434, 174]]},
        {"id": "r_klinikpark_sued", "name": "Klinikpark-Promenade Süd", "kind": "footpath", "widthMeters": 4.2, "surface": "gravel",
         "points": [[108, 86], [194, 134], [300, 174]]},
        {"id": "r_gewerbe_suedost", "name": "Südost-Umfahrung", "kind": "side_street", "widthMeters": 7.5, "surface": "asphalt",
         "points": [[434, 108], [526, 108], [534, 242], [434, 274]]},
        {"id": "r_parkpfad_nw", "name": "Klinikwald-Pfad NW", "kind": "footpath", "widthMeters": 4.2, "surface": "gravel",
         "points": [[104, 496], [176, 456]]},
        {"id": "r_ost_logistik", "name": "Logistik-Stichstraße Ost", "kind": "alley", "widthMeters": 6.5, "surface": "asphalt",
         "points": [[434, 398], [516, 398], [516, 334]]},
        {"id": "r_klinik_innenweg", "name": "Klinik-Campus Feuerwehrring", "kind": "alley", "widthMeters": 5.2, "surface": "asphalt",
         "points": [[148, 336], [260, 344], [308, 344], [316, 346], [362, 346], [434, 346]]},
        {"id": "r_klinik_nord_stich", "name": "Klinik-Nord-Zufahrt", "kind": "alley", "widthMeters": 5.0, "surface": "asphalt",
         "points": [[216, 340.9], [216, 459.6]]},
        {"id": "r_helipad_zufahrt_ost", "name": "Helipad-Rettungsgasse", "kind": "alley", "widthMeters": 5.2, "surface": "asphalt",
         "points": [[364, 174], [364, 224], [434, 224]]},
    ]
    rb = {r["id"]: r for r in roads}

    # Großer mehrflügeliger St. Elisabeth Klinik-Komplex (wie auf T_SectorMap_Suburb.png!) + Gewerbepark Ost
    pois = [
        _poi("poi_klinik_hauptbau", "St. Elisabeth Hauptbau & Notaufnahme", "main", "d_klinik_komplex", (254, 314), (30, 16), 0,
             "Gegenmittel, Chirurgie-Medkits, Notaufnahme", True, 3, "Klinik_MainEmergencyCanopy", "hospital_modern", 4, 7, 0.50,
             (0, -15), "Neuer 3G-Krankenhaus-Hauptflügel mit RTW-Liegendanfahrt, Lobby & Intensivstation"),
        _poi("poi_klinik_nordfluegel", "Klinik-Nordflügel (Bettenhaus & OP)", "main", "d_klinik_komplex", (266, 376), (28, 16), 0,
             "Chirurgie-Medkits, Stations-Loot", True, 3, "Klinik_SkybridgeNorth", "hospital_modern", 4, 7, 0.50,
             (0, 15), "Neuer 3G-Bettenhaus- & OP-Flügel mit verglaster Verbindungsbrücke zu M1"),
        _poi("poi_pathologie_labor", "Pathologie & Isolations-Labor", "main", "d_klinik_komplex", (332, 330), (20, 16), 0,
             "Labor-Proben, Serum-Reagenzien, Gegenmittel", True, 2, "Klinik_BiohazardWing", "hospital_modern", 3, 6, 0.48,
             (20, 14), "Neuer 2G-Labor- & Isolations-Ostflügel mit Schleusen & Kühlkammern"),
        _poi("poi_gewerbe_medtech", "Medizintechnik- & Logistik-Halle Ost", "main", "d_gewerbe_ost", (482, 344), (24, 16), 0,
             "High-End-Technik, Elektronik, Vorräte", False, 2, "Gewerbe_LoadingDock", "corrugated_industrial", 3, 6, 0.55,
             (0, 15), "Neue 2G-Gewerbehalle mit Hochregal-Lager, Laderampen & Büro-Empore"),
        _poi("poi_klinik_apotheke", "Klinik-Apotheke & Zentrallager", "secondary", "d_klinik_komplex", (196, 354), (16, 12), 0,
             "Gegenmittel, Medizin, Konserven", True, 2, None, "hospital_modern", 2, 5, 0.55, (-16, 13),
             "Neuer 2G-Westflügel für Krankenhaus-Zentralapotheke"),
        _poi("poi_rettungswache", "Rettungswache & RTW-Depot", "secondary", "d_triage_vorplatz", (174, 274), (16, 12), 0,
             "Feldverbände, Fahrzeugteile, Medizin", False, 1, "RTW_GarageDoors", "purpose_concrete", 2, 4, 0.58, (-16, 12),
             "Neue 1G-Rettungswache mit 3 RTW-Einfahrten & Bereitschaftsraum"),
        _poi("poi_sanitaetshaus", "Sanitätshaus & Praxis-Pavillon", "secondary", "d_triage_vorplatz", (196, 198), (14, 12), 0,
             "Medizin, Gegenmittel-Chance, Büro-Elektronik", True, 2, None, "plaster_modern", 1, 4, 0.60, (-12, -13),
             "Neues 2G-Ärztehaus gegenüber der Notaufnahme"),
        _poi("poi_energiezentrale", "Technikzentrale & Notstrom-Kesselhaus", "secondary", "d_gewerbe_nord", (332, 422), (16, 12), 0,
             "Werkbank-Material, Kraftstoff, Ersatzteile", False, 1, "Klinik_ChimneyStack", "industrial_concrete", 2, 4, 0.60, (0, 12),
             "Neue 1G-Klinik-Energiezentrale mit Großgeneratoren"),
        _poi("poi_spedition_nord", "Spedition & Laderampe Nord", "secondary", "d_gewerbe_nord", (476, 474), (20, 12), 0,
             "Groß-Vorräte, Werkzeug, Fahrzeug-Teile", False, 1, "Spedition_TruckBay", "corrugated_industrial", 2, 5, 0.55, (0, 12),
             "Neue 1G-Speditionshalle direkt am Fahrzeug-Exfil Nord"),
        _poi("poi_verwaltung_ost", "Klinik-Verwaltung & Parkhaus-Wache", "secondary", "d_gewerbe_ost", (482, 214), (16, 12), 0,
             "Schlüsselkarten, Elektronik, Taktik-Loot", False, 2, None, "plaster_modern", 2, 4, 0.55, (0, -13),
             "Neues 2G-Verwaltungsgebäude am Ost-Gewerbering"),
    ]

    yard_archs = [
        _make_arch_yard("kl_pfoertner", "arch_pfoertner_kiosk", "d_triage_vorplatz", (214, 268), (8, 6), 0, "pz_klinik_campus", "utility_kiosk", "hospital_modern", "cracked", 4001),
        _make_arch_yard("kl_triage_modul", "arch_klinik_nebenbau_kompakt", "d_triage_vorplatz", (174, 218), (12, 8), 0, "pz_triage_parkplatz", "clinic_annex", "hospital_modern", "boarded", 4002),
        _make_arch_yard("kl_heliwache", "arch_pfoertner_kiosk", "d_helipad_park", (392, 238), (8, 6), 0, "pz_helipad_apron", "utility_kiosk", "concrete_panel", "cracked", 4003),
        _make_arch_yard("kl_gew_box1", "arch_gewerbe_halle_klein", "d_gewerbe_ost", (482, 378), (14, 10), 0, "pz_gewerbehof_ost", "industrial_yard", "corrugated_industrial", "cracked", 4004),
        _make_arch_yard("kl_gew_box2", "arch_gewerbe_halle_klein", "d_gewerbe_nord", (462, 434), (14, 10), 0, "pz_spedition_nord", "industrial_yard", "corrugated_industrial", "intact", 4005),
        _make_arch_yard("kl_garage_n", "arch_garage_doppel", "d_gewerbe_nord", (376, 420), (10, 8), 0, "pz_klinik_campus", "garage_annex", "clinker_slate", "intact", 4006, reuse_from_map01=True),
        _make_arch_yard("kl_garage_so", "arch_garage_doppel", "d_gewerbe_ost", (458, 166), (10, 8), 0, "pz_verwaltung_hof", "garage_annex", "clinker_slate", "cracked", 4007, reuse_from_map01=True),
        _make_arch_yard("kl_nebenbau_nw", "arch_klinik_nebenbau", "d_klinik_komplex", (234, 412), (14, 10), 0, "pz_klinik_campus", "clinic_annex", "hospital_modern", "cracked", 4008),
    ]

    paved_zones = [
        {
            "id": "pz_klinik_campus",
            "name": "St. Elisabeth Klinik-Campus & Innenhöfe",
            "kind": "commercial_yard",
            "surface": "concrete",
            "center": [290.0, 355.0],
            "sizeMeters": [277.5, 210.0],
            "rotationY": 0,
            "linkedPoiId": "poi_klinik_hauptbau",
            "polygon": [
                [152.2, 245.1],
                [247.5, 245.1],
                [343.2, 279.1],
                [429.4, 279.1],
                [429.4, 440.5],
                [286.0, 461.8],
                [179.2, 452.0],
                [152.2, 365.5],
            ],
            "borderFence": True,
            "borderStyle": "chainlink",
            "accessRoadIds": ["r_klinikallee_ew", "r_klinik_ring_n"],
            "containedBuildingIds": [
                "poi_klinik_hauptbau", "poi_klinik_nordfluegel", "poi_pathologie_labor", "poi_klinik_apotheke",
                "poi_rettungswache", "poi_energiezentrale", "kl_pfoertner", "kl_garage_n", "kl_nebenbau_nw",
            ],
            "accessDriveways": [
                {"id": "acc_kl_s", "roadId": "r_klinikallee_ew", "start": [247.5, 245.1], "end": [247.5, 266], "widthMeters": 8.0},
                {"id": "acc_kl_w", "roadId": "r_klinik_ring_n", "start": [152.2, 314], "end": [172, 314], "widthMeters": 7.0},
                {"id": "acc_kl_n", "roadId": "r_klinik_ring_n", "start": [286, 461.8], "end": [286, 444], "widthMeters": 7.0},
            ],
        },
        _make_paved_zone(
            "pz_triage_parkplatz", "Notaufnahme Besucher-Parkplatz & Triage-Zone", "parking_lot", "asphalt",
            148, 174, 244, 235, "poi_sanitaetshaus", ["r_klinikallee_ew"],
            [{"id": "acc_triage_n", "roadId": "r_klinikallee_ew", "start": [206, 235], "end": [206, 220], "widthMeters": 7.5}],
            ["poi_sanitaetshaus", "kl_triage_modul"],
            border_fence=True,
            border_style="low_wall",
        ),
        {
            "id": "pz_helipad_apron",
            "name": "Klinik-Helipad & Rettungs-Apron",
            "kind": "commercial_yard",
            "surface": "concrete",
            "center": [377.75, 223.3],
            "sizeMeters": [103.5, 91.0],
            "rotationY": 0,
            "linkedPoiId": None,
            "polygon": [
                [326.0, 177.85],
                [429.4, 177.85],
                [429.4, 268.85],
                [344.8, 268.85],
                [326.0, 262.0],
            ],
            "borderFence": True,
            "borderStyle": "chainlink",
            "accessRoadIds": ["r_helipad_zufahrt", "r_klinikallee_ew", "r_gewerbering_ns"],
            "containedBuildingIds": ["kl_heliwache"],
            "accessDriveways": [
                {"id": "acc_heli_s", "roadId": "r_helipad_zufahrt", "start": [364, 177.85], "end": [364, 194], "widthMeters": 7.0},
                {"id": "acc_heli_e", "roadId": "r_gewerbering_ns", "start": [429.4, 224], "end": [412, 224], "widthMeters": 6.5},
            ],
        },
        _make_paved_zone(
            "pz_gewerbehof_ost", "Gewerbepark Ost (Medizintechnik-Hof)", "commercial_yard", "asphalt",
            438.5, 306, 512, 416, "poi_gewerbe_medtech", ["r_gewerbering_ns", "r_ost_logistik"],
            [{"id": "acc_gew_w", "roadId": "r_gewerbering_ns", "start": [438.5, 344], "end": [454, 344], "widthMeters": 7.5}],
            ["poi_gewerbe_medtech", "kl_gew_box1"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_spedition_nord", "Speditionshof & Laderampe Nord", "commercial_yard", "asphalt",
            438.5, 420, 514, 502, "poi_spedition_nord", ["r_gewerbering_ns"],
            [{"id": "acc_sped_w", "roadId": "r_gewerbering_ns", "start": [438.5, 474], "end": [454, 474], "widthMeters": 8.0}],
            ["poi_spedition_nord", "kl_gew_box2"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_verwaltung_hof", "Verwaltungs- & Parkhaus-Hof SO", "parking_lot", "asphalt",
            438.5, 111.75, 518, 236, "poi_verwaltung_ost", ["r_gewerbering_ns", "r_gewerbe_suedost"],
            [{"id": "acc_verw_w", "roadId": "r_gewerbering_ns", "start": [438.5, 196], "end": [454, 196], "widthMeters": 7.0}],
            ["poi_verwaltung_ost", "kl_garage_so"],
            border_fence=True,
            border_style="metal_mesh",
        ),
    ]

    # Personalwohnheime & Randhäuser am Klinik-Westrand (reused Map01 MFH/EFH!)
    parcel_specs = [
        ("kl_wohn_w1", "arch_mfh_eckhaus_2g", "d_triage_vorplatz", (116, 286), (14, 12), 90, "r_klinik_ring_n", "main_street", "plaster_sage", False),
        ("kl_wohn_w2", "arch_mfh_eckhaus_2g", "d_triage_vorplatz", (116, 336), (14, 12), 90, "r_klinik_ring_n", "main_street", "historic_cream", False),
        ("kl_wohn_w3", "arch_efh_bungalow", "d_triage_vorplatz", (112, 206), (12, 10), 0, "r_klinikallee_ew", "suburb_parcel", "plaster_terracotta", True),
        ("kl_wohn_w4", "arch_efh_bungalow", "d_triage_vorplatz", (76, 206), (12, 10), 0, "r_klinikallee_ew", "suburb_parcel", "clinker_terracotta", True),
        ("kl_wohn_n1", "arch_klinik_nebenbau", "d_gewerbe_nord", (254, 496), (14, 10), 0, "r_klinik_ring_n", "suburb_parcel", "hospital_modern", True),
        ("kl_wohn_n2", "arch_klinik_nebenbau", "d_gewerbe_nord", (312, 496), (14, 10), 0, "r_klinik_ring_n", "suburb_parcel", "hospital_modern", True),
        ("kl_wohn_n3", "arch_gewerbe_halle_klein", "d_gewerbe_nord", (404, 502), (14, 10), 90, "r_gewerbering_ns", "suburb_parcel", "corrugated_industrial", True),
        ("kl_wohn_s1", "arch_efh_satteldach_a", "d_helipad_park", (326, 148), (12, 10), 0, "r_helipad_zufahrt", "suburb_parcel", "plaster_sage", True),
        ("kl_wohn_s2", "arch_efh_satteldach_a", "d_helipad_park", (366, 148), (12, 10), 0, "r_helipad_zufahrt", "suburb_parcel", "clinker_terracotta", True),
        ("kl_wohn_s3", "arch_garage_doppel", "d_helipad_park", (404, 148), (10, 8), 0, "r_helipad_zufahrt", "garage_annex", "clinker_slate", True),
    ]
    map01_reused = {"arch_efh_satteldach_a", "arch_efh_bungalow", "arch_mfh_eckhaus_2g", "arch_garage_doppel"}
    parcel_archs = [
        _make_arch_parcel(
            bid, aid, did, ctr, fp, rot, frid, rb,
            lot_type=ltype, palette_id=pal, damage=("cracked" if i % 2 == 0 else "intact"),
            seed=4100 + i, back_pad=3.2, side_pad=2.0, add_driveway=drv,
            reuse_from_map01=(aid in map01_reused),
        )
        for i, (bid, aid, did, ctr, fp, rot, frid, ltype, pal, drv) in enumerate(parcel_specs)
    ]

    return {
        "schemaVersion": "1.0",
        "sectorId": "sector_04_klinik",
        "sceneName": "Map04_Klinik",
        "displayName": "Sektor 04: St. Elisabeth Klinik & Gewerbe",
        "subtitle": "600×600 m Großklinikum & Gewerbepark · Mehrflügeliger Klinik-Komplex, Helipad, Triage-Vorplatz & Spedition Nord",
        "tier": "mid_river_industry",
        "worldSizeMeters": 600.0,
        "seed": 20260404,
        "balancing": {
            "raidDurationSeconds": 2100,
            "infectionTimerSeconds": 450.0,
            "noiseScaleMultiplier": 1.35,
            "poiActiveRadiusMeters": 140.0,
            "hordeSpawnConfig": {"enabled": True, "minIntervalSeconds": 180.0, "maxIntervalSeconds": 300.0, "minSize": 6, "maxSize": 9, "walkerRatio": 0.52},
        },
        "terrain": {
            "heightmapResolution": 1025,
            "layerPreset": "industrial_decay",
            "maxElevationMeters": 40.0,
            "baseElevationMeters": 11.0,
            "hillAmplitudeMeters": 3.4,
            "noiseScaleMeters": 140.0,
            "flatPadBufferMeters": 2.5,
            "flatPadBlendMeters": 14.0,
            "slopeDirection": [0.60, 0.70],
            "slopeDeltaMeters": 5.5,
            "perimeterHills": {"enabled": True, "bandWidthMeters": 68.0, "heightMeters": 15.0, "roughness": 0.50},
            "elevationFeatures": [
                {"kind": "hill", "center": [105, 515], "radiusMeters": 105.0, "deltaMeters": 6.4},
                {"kind": "ridge", "center": [535, 480], "radiusMeters": 95.0, "deltaMeters": 5.6},
                {"kind": "basin", "center": [210, 105], "radiusMeters": 90.0, "deltaMeters": -3.6},
            ],
        },
        "sectorFeatures": {
            "helipads": [
                {"id": "hp_st_elisabeth", "center": [364, 224], "radiusMeters": 15.5, "label": "HELIPAD"},
            ],
        },
        "districts": [
            {"id": "d_klinik_komplex", "name": "St. Elisabeth Klinik-Komplex", "theme": "hospital_core", "center": [268, 344], "radiusMeters": 106.0, "labelPos": [254, 422], "colorHint": "#C7382B"},
            {"id": "d_triage_vorplatz", "name": "Notaufnahme & Triage-Platz", "theme": "triage_plaza", "center": [174, 224], "radiusMeters": 86.0, "labelPos": [92, 162], "colorHint": "#D9A426"},
            {"id": "d_helipad_park", "name": "Helipad & Klinikpark Süd", "theme": "helipad_zone", "center": [356, 202], "radiusMeters": 86.0, "labelPos": [314, 96], "colorHint": "#E6B83A"},
            {"id": "d_gewerbe_nord", "name": "Logistik & Laderampe Nord", "theme": "logistics_north", "center": [424, 468], "radiusMeters": 92.0, "labelPos": [346, 542], "colorHint": "#5B9BD5"},
            {"id": "d_gewerbe_ost", "name": "Gewerbepark Ost", "theme": "commercial_east", "center": [486, 294], "radiusMeters": 92.0, "labelPos": [526, 280], "colorHint": "#7B8FA1"},
        ],
        "roads": roads,
        "pois": pois,
        "pavedZones": paved_zones,
        "archetypeBuildings": yard_archs + parcel_archs,
        "playerSpawns": [
            {"id": "sp_west_allee", "name": "Klinik-Allee West", "position": [56, 240], "facingDegrees": 90, "districtId": "d_triage_vorplatz"},
            {"id": "sp_sw_park", "name": "Klinikpark Südwest", "position": [112, 92], "facingDegrees": 45, "districtId": "d_triage_vorplatz"},
            {"id": "sp_so_ring", "name": "Südost-Gewerbering", "position": [518, 108], "facingDegrees": 315, "districtId": "d_gewerbe_ost"},
            {"id": "sp_nw_wald", "name": "Nordwest-Waldweg", "position": [108, 492], "facingDegrees": 135, "districtId": "d_klinik_komplex"},
        ],
        "exfils": [
            {"id": "ex_quiet_laderampe", "name": "Laderampe Nord (Fahrzeug)", "kind": "quiet_edge", "position": [434, 550], "radiusMeters": 4.5, "countdownSeconds": 9.0, "alarmNoiseRadiusMeters": 0.0, "labelOffset": [0, -16]},
            {"id": "ex_quiet_ost_umgehung", "name": "Gewerbe-Ost Ausfahrt (Fahrzeug)", "kind": "quiet_edge", "position": [548, 330], "radiusMeters": 4.5, "countdownSeconds": 9.0, "alarmNoiseRadiusMeters": 0.0, "labelOffset": [-20, 16]},
            {"id": "ex_loud_helipad", "name": "Klinik-Helipad (Laut)", "kind": "loud_early", "position": [364, 224], "radiusMeters": 4.5, "countdownSeconds": 12.0, "alarmNoiseRadiusMeters": 65.0, "labelOffset": [0, -22]},
            {"id": "ex_loud_notaufnahme", "name": "Notaufnahme-Sirene (Laut)", "kind": "loud_early", "position": [248, 274], "radiusMeters": 4.2, "countdownSeconds": 12.0, "alarmNoiseRadiusMeters": 60.0, "labelOffset": [-18, -14]},
        ],
        "storytellingVignettes": [
            {"id": "vig_notaufnahme_triage", "category": "triage_medical", "name": "Große Triage-Zeltstadt & 4 RTW vor Notaufnahme", "center": [248, 286], "radiusMeters": 22.0},
            {"id": "vig_klinik_stau", "category": "evac_traffic_jam", "name": "Blockierte Patienten- & Krankenwagen-Kolonne", "center": [168, 240], "radiusMeters": 20.0},
            {"id": "vig_triage_parkplatz", "category": "triage_medical", "name": "Evakuierungs-Sammelplatz & Feldbetten", "center": [214, 214], "radiusMeters": 18.0},
            {"id": "vig_helipad_sperre", "category": "quarantine_roadblock", "name": "Abgebrochene Heli-Evakuierung & Absperrung", "center": [356, 250], "radiusMeters": 16.0},
            {"id": "vig_innen_hof", "category": "triage_medical", "name": "Klinik-Innenhof Quarantäne-Schleuse", "center": [264, 344], "radiusMeters": 14.0},
            {"id": "vig_spedition_hof", "category": "commercial_yard", "name": "Med-Paletten & Gabelstapler Laderampe Nord", "center": [456, 460], "radiusMeters": 16.0},
            {"id": "vig_medtech_hof", "category": "commercial_yard", "name": "Liefer-LKW & Container Gewerbepark Ost", "center": [464, 368], "radiusMeters": 16.0},
            {"id": "vig_west_sperre", "category": "quarantine_roadblock", "name": "Militär-Abriegelung Klinik-Allee West", "center": [108, 240], "radiusMeters": 16.0},
            {"id": "vig_ost_sperre", "category": "quarantine_roadblock", "name": "Sperr-Schranke Ost-Ausfahrt", "center": [512, 312], "radiusMeters": 15.0},
            {"id": "vig_park_camp", "category": "survivor_camp", "name": "Überlebenden-Camp im Klinikpark Süd", "center": [286, 96], "radiusMeters": 16.0},
            {"id": "vig_nord_camp", "category": "survivor_camp", "name": "Späher-Lager am Klinik-Nordwald", "center": [174, 474], "radiusMeters": 14.0},
        ],
        "dressingZones": [
            {"id": "dz_forest_nw", "kind": "forest_edge", "center": [64, 520], "radiusMeters": 74.0, "density": 0.90},
            {"id": "dz_forest_ne", "kind": "forest_edge", "center": [544, 536], "radiusMeters": 68.0, "density": 0.88},
            {"id": "dz_forest_sw", "kind": "forest_edge", "center": [68, 76], "radiusMeters": 76.0, "density": 0.90},
            {"id": "dz_forest_se", "kind": "forest_edge", "center": [548, 72], "radiusMeters": 68.0, "density": 0.88},
            {"id": "dz_klinikpark", "kind": "park_trees", "center": [230, 128], "radiusMeters": 62.0, "density": 0.78},
        ],
        "worldDetails": {"minReliefMeters": 14.0},
    }


# =============================================================================
# SEKTOR 05: GÜTERBAHNHOF & SPERR-CHECKPOINT (eng an T_SectorMap_Suburb.png)
# =============================================================================
def build_sector_05() -> dict:
    roads = [
        {"id": "r_b54_zubringer", "name": "B54-Sperrlinie & Überführung", "kind": "highway", "widthMeters": 13.0, "surface": "asphalt",
         "points": [[28, 600], [62, 540], [116, 444], [148, 300], [122, 174], [68, 78], [24, 0]]},
        {"id": "r_checkpoint_ew", "name": "Checkpoint-Achse & Bahnüberführung", "kind": "main_road", "widthMeters": 9.5, "surface": "asphalt",
         "points": [[148, 300], [224, 300], [348, 300], [434, 300], [556, 304]]},
        {"id": "r_west_ladestrasse", "name": "Depot- & Stellwerkstraße West", "kind": "side_street", "widthMeters": 8.0, "surface": "asphalt",
         "points": [[212, 102], [234, 200], [244, 300], [244, 428], [268, 558]]},
        {"id": "r_ost_ladestrasse", "name": "Güter-Ladestraße Ost", "kind": "side_street", "widthMeters": 8.5, "surface": "asphalt",
         "points": [[488, 62], [434, 152], [434, 300], [434, 444], [452, 480], [528, 518]]},
        {"id": "r_sued_querung", "name": "Bahnübergang Süd (Lokschuppen)", "kind": "side_street", "widthMeters": 7.5, "surface": "asphalt",
         "points": [[122, 174], [234, 174], [348, 174], [434, 174]]},
        {"id": "r_nord_querung", "name": "Rangier-Übergang Nord", "kind": "alley", "widthMeters": 6.5, "surface": "asphalt",
         "points": [[244, 444], [348, 444], [434, 444]]},
        {"id": "r_munitions_stich", "name": "Militär-Depot-Zufahrt NW", "kind": "alley", "widthMeters": 6.0, "surface": "asphalt",
         "points": [[116, 444], [186, 444], [244, 428]]},
        {"id": "r_container_ring", "name": "Container-Terminal Ost", "kind": "alley", "widthMeters": 6.5, "surface": "asphalt",
         "points": [[434, 174], [516, 174], [516, 304]]},
        {"id": "r_checkpoint_service", "name": "Checkpoint-Barackenweg", "kind": "alley", "widthMeters": 5.0, "surface": "asphalt",
         "points": [[136, 368], [244, 368]]},
        {"id": "r_gueter_nord_stich", "name": "Rangierhalle-Zufahrt Ost", "kind": "alley", "widthMeters": 5.0, "surface": "asphalt",
         "points": [[434, 412], [504, 412]]},
    ]
    rb = {r["id"]: r for r in roads}

    pois = [
        _poi("poi_checkpoint_kommando", "Militär-Checkpoint Kommando & Waffenlager", "main", "d_checkpoint_west", (196, 344), (20, 14), 0,
             "Schusswaffen, 9mm-/7.62-Munition, Schutzwesten", False, 2, "Checkpoint_WatchtowerGate", "concrete_bunker", 4, 7, 0.45,
             (0, 14), "Neue 2G-Militär-Kommandobaracke mit Waffenkammer, Sandsack-Deck & Schleusentor"),
        _poi("poi_rangierhalle", "Große Rangier- & Verladehalle", "main", "d_gueter_ost", (474, 376), (26, 16), 0,
             "Schusswaffen, Werkzeuge, Elektronik", False, 2, "Bahnhof_CranesAndBay", "corrugated_industrial", 4, 7, 0.50,
             (0, 15), "Neue 2G-Bahnhalle mit Gleisrampe, Brückenkran & Aufsichts-Galerie"),
        _poi("poi_stellwerk", "Stellwerk-Turm & Funkzentrale", "main", "d_rangier_nord", (272, 474), (14, 12), 0,
             "Optik/Mods, Elektronik, Taktik-Loot", False, 3, "Stellwerk_GlassTower", "clinker_industrial", 3, 6, 0.48,
             (0, 14), "Neuer 3G-Stellwerk-Turm mit Rundumblick über alle 6 Gleise"),
        _poi("poi_feldlazarett", "Feld-Lazarett & Evakuierungs-Triage", "main", "d_checkpoint_west", (184, 232), (18, 12), 0,
             "Gegenmittel, Medizin, Feldverbände", True, 1, "Lazarett_MilitaryTent", "military_modular", 3, 6, 0.55,
             (0, -13), "Neuer 1G-Militär-Sanitätscontainer-Komplex mit Triage-Schleuse"),
        _poi("poi_lokschuppen", "Lokschuppen & Wartungsgrube Süd", "secondary", "d_lokschuppen_sued", (268, 134), (20, 12), 0,
             "Werkzeug, Fahrzeugteile, Munition", False, 1, "Lokschuppen_ArchDoors", "clinker_industrial", 2, 5, 0.55,
             (0, -13), "Neuer 1G-Backstein-Lokschuppen mit 2 Gleis-Toren & Wartungsgrube"),
        _poi("poi_gueterabfertigung", "Güterabfertigung & Zoll-Büro", "secondary", "d_gueter_ost", (474, 246), (18, 12), 0,
             "Vorräte, Waffen-Teile, Schlüssel", False, 2, None, "clinker_industrial", 2, 4, 0.55, (0, -13),
             "Neues 2G-Bahnhofs-Verwaltungs- & Zollgebäude"),
        _poi("poi_munitionsdepot", "Militär-Munitionsdepot West", "secondary", "d_checkpoint_west", (156, 412), (14, 10), 0,
             "Munition, Schutzwesten, Taktik", False, 1, None, "concrete_bunker", 2, 5, 0.45, (-14, -11),
             "Neuer befestigter 1G-Munitions-Bunker mit Blast-Wänden"),
        _poi("poi_sanitaets_station_ost", "Sanitäts-Waggon-Station Ost", "secondary", "d_rangier_nord", (468, 466), (14, 10), 0,
             "Not-Medizin, Gegenmittel-Chance", True, 1, None, "military_modular", 2, 4, 0.55, (14, -12),
             "Begehbare Hilfsstation am Nordost-Bahnsteig"),
        _poi("poi_container_kranwache", "Container-Umschlag & Kranwache", "secondary", "d_gueter_ost", (482, 134), (14, 10), 0,
             "Elektronik, Vorräte, Schutzwesten", False, 1, "Container_Gantry", "corrugated_industrial", 2, 4, 0.55, (0, -12),
             "Neuer 1G-Terminal-Leitstand zwischen Seecontainern"),
        _poi("poi_bahnuebergang_wache", "Bahnübergang-Wachposten Süd", "secondary", "d_lokschuppen_sued", (184, 134), (12, 8), 0,
             "Munition, Proviant", False, 1, None, "concrete_bunker", 1, 3, 0.55, (0, -11),
             "Kleines 1G-Schrankenwärter- & Militär-Wachhaus"),
    ]

    yard_archs = [
        _make_arch_yard("bhf_baracke_w1", "arch_militaer_baracke", "d_checkpoint_west", (196, 392), (12, 8), 0, "pz_checkpoint_nord", "military_yard", "military_olive", "cracked", 5001),
        _make_arch_yard("bhf_baracke_w2", "arch_militaer_baracke", "d_checkpoint_west", (196, 268), (12, 8), 0, "pz_checkpoint_sued", "military_yard", "military_olive", "boarded", 5002),
        _make_arch_yard("bhf_cont_w1", "arch_container_bunker", "d_checkpoint_west", (168, 344), (10, 6), 0, "pz_checkpoint_nord", "military_yard", "industrial_rust", "cracked", 5003),
        _make_arch_yard("bhf_cont_o1", "arch_container_bunker", "d_gueter_ost", (474, 336), (10, 6), 0, "pz_gueter_nord", "industrial_yard", "industrial_rust", "cracked", 5004),
        _make_arch_yard("bhf_cont_o2", "arch_container_bunker", "d_gueter_ost", (474, 206), (10, 6), 0, "pz_gueter_sued", "industrial_yard", "industrial_blue", "intact", 5005),
        _make_arch_yard("bhf_schuppen_n1", "arch_bahn_schuppen", "d_rangier_nord", (272, 412), (10, 8), 0, "pz_stellwerk_hof", "industrial_yard", "clinker_dark", "cracked", 5006),
        _make_arch_yard("bhf_schuppen_s1", "arch_bahn_schuppen", "d_lokschuppen_sued", (246, 154), (10, 8), 0, "pz_lokschuppen_hof", "industrial_yard", "clinker_dark", "cracked", 5007),
        _make_arch_yard("bhf_garage_o", "arch_garage_doppel", "d_gueter_ost", (464, 431), (10, 8), 0, "pz_gueter_nord", "garage_annex", "clinker_slate", "intact", 5008, reuse_from_map01=True),
        _make_arch_yard("bhf_shed_s", "arch_gartenhaus_schuppen", "d_lokschuppen_sued", (202, 152), (8, 6), 0, "pz_lokschuppen_hof", "garden_shed", "wood_dark", "boarded", 5009, reuse_from_map01=True),
        _make_arch_yard("bhf_cont_o3", "arch_container_bunker", "d_gueter_ost", (462, 154), (10, 6), 0, "pz_container_terminal", "industrial_yard", "industrial_rust", "cracked", 5010),
    ]

    paved_zones = [
        _make_paved_zone(
            "pz_checkpoint_nord", "Militär-Checkpoint Nord (Waffen- & Fahrzeug-Schleuse)", "commercial_yard", "concrete",
            142, 304.75, 240, 441, "poi_checkpoint_kommando", ["r_checkpoint_ew", "r_west_ladestrasse", "r_munitions_stich"],
            [
                {"id": "acc_chk_s", "roadId": "r_checkpoint_ew", "start": [196, 304.75], "end": [196, 322], "widthMeters": 8.0},
                {"id": "acc_chk_e", "roadId": "r_west_ladestrasse", "start": [240, 356], "end": [224, 356], "widthMeters": 7.0},
            ],
            ["poi_checkpoint_kommando", "poi_munitionsdepot", "bhf_baracke_w1", "bhf_cont_w1"],
            border_fence=True,
            border_style="chainlink",
        ),
        _make_paved_zone(
            "pz_checkpoint_sued", "Evakuierungs- & Feldlazarett-Platz Süd", "parking_lot", "asphalt",
            146, 177.75, 232, 295.25, "poi_feldlazarett", ["r_checkpoint_ew", "r_sued_querung"],
            [{"id": "acc_laz_n", "roadId": "r_checkpoint_ew", "start": [188, 295.25], "end": [188, 276], "widthMeters": 7.5}],
            ["poi_feldlazarett", "bhf_baracke_w2"],
            border_fence=True,
            border_style="chainlink",
        ),
        _make_paved_zone(
            "pz_gueter_nord", "Rangierhalle & Verlade-Terminal Nordost", "commercial_yard", "concrete",
            438.25, 304.75, 510, 440, "poi_rangierhalle", ["r_ost_ladestrasse", "r_checkpoint_ew"],
            [{"id": "acc_rng_w", "roadId": "r_ost_ladestrasse", "start": [438.25, 376], "end": [452, 376], "widthMeters": 8.0}],
            ["poi_rangierhalle", "bhf_cont_o1", "bhf_garage_o"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_gueter_sued", "Güterabfertigung & Zoll-Ladehof", "commercial_yard", "asphalt",
            438.25, 177.25, 510, 295.25, "poi_gueterabfertigung", ["r_ost_ladestrasse", "r_checkpoint_ew", "r_container_ring"],
            [{"id": "acc_zoll_w", "roadId": "r_ost_ladestrasse", "start": [438.25, 246], "end": [452, 246], "widthMeters": 7.5}],
            ["poi_gueterabfertigung", "bhf_cont_o2"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_stellwerk_hof", "Stellwerk-Betriebshof Nord", "commercial_yard", "concrete",
            248, 396, 294, 496, "poi_stellwerk", ["r_west_ladestrasse", "r_nord_querung"],
            [{"id": "acc_stw_w", "roadId": "r_west_ladestrasse", "start": [248, 444], "end": [262, 444], "widthMeters": 6.5}],
            ["poi_stellwerk", "bhf_schuppen_n1"],
            border_fence=True,
            border_style="chainlink",
        ),
        _make_paved_zone(
            "pz_lokschuppen_hof", "Lokschuppen & Wartungs-Hof Süd", "commercial_yard", "concrete",
            170, 114, 294, 170.1, "poi_lokschuppen", ["r_sued_querung", "r_west_ladestrasse"],
            [{"id": "acc_lok_n", "roadId": "r_sued_querung", "start": [256, 170.1], "end": [256, 156], "widthMeters": 7.5}],
            ["poi_lokschuppen", "poi_bahnuebergang_wache", "bhf_schuppen_s1", "bhf_shed_s"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_container_terminal", "Container-Umschlagplatz Südost", "commercial_yard", "asphalt",
            436, 114, 512, 170.75, "poi_container_kranwache", ["r_ost_ladestrasse", "r_container_ring"],
            [{"id": "acc_cnt_n", "roadId": "r_container_ring", "start": [474, 170.75], "end": [474, 156], "widthMeters": 7.5}],
            ["poi_container_kranwache", "bhf_cont_o3"],
            border_fence=True,
            border_style="metal_wall",
        ),
    ]

    # Additional perimeter railway / military huts
    parcel_specs = [
        ("bhf_p01", "arch_militaer_baracke", "d_checkpoint_west", (102, 342), (12, 8), 90, "r_b54_zubringer", "military_yard", "military_olive", False),
        ("bhf_p02", "arch_militaer_baracke", "d_checkpoint_west", (102, 264), (12, 8), 90, "r_b54_zubringer", "military_yard", "military_olive", False),
        ("bhf_p03", "arch_bahn_schuppen", "d_rangier_nord", (222, 496), (10, 8), 90, "r_west_ladestrasse", "industrial_yard", "clinker_dark", False),
        ("bhf_p04", "arch_bahn_schuppen", "d_rangier_nord", (464, 502), (10, 8), 0, "r_ost_ladestrasse", "industrial_yard", "clinker_dark", False),
        ("bhf_p05", "arch_garage_doppel", "d_gueter_ost", (536, 246), (10, 8), 90, "r_container_ring", "garage_annex", "clinker_slate", True),
        ("bhf_p06", "arch_gartenhaus_schuppen", "d_lokschuppen_sued", (448, 86), (8, 6), 0, "r_ost_ladestrasse", "garden_shed", "wood_dark", False),
    ]
    map01_reused = {"arch_garage_doppel", "arch_gartenhaus_schuppen"}
    parcel_archs = [
        _make_arch_parcel(
            bid, aid, did, ctr, fp, rot, frid, rb,
            lot_type=ltype, palette_id=pal, damage="cracked",
            seed=5100 + i, back_pad=2.8, side_pad=1.8, add_driveway=drv,
            reuse_from_map01=(aid in map01_reused),
        )
        for i, (bid, aid, did, ctr, fp, rot, frid, ltype, pal, drv) in enumerate(parcel_specs)
    ]

    # 6 parallel North-South railway tracks + 20 tactical railcars!
    track_xs = [312, 328, 344, 360, 378, 396]
    rail_tracks = [
        {"id": f"rt_gleis_{i+1}", "name": f"Rangiergleis {i+1}", "widthMeters": 4.4,
         "points": [[x - 8, 12], [x - 4, 150], [x, 300], [x - 2, 450], [x - 10, 588]]}
        for i, x in enumerate(track_xs)
    ]
    rail_cars = [
        {"center": [312, 232], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": 1, "kind": "boxcar"},
        {"center": [312, 252], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": 1, "kind": "boxcar"},
        {"center": [312, 364], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -1, "kind": "tanker"},
        {"center": [312, 384], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -1, "kind": "tanker"},
        {"center": [328, 118], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": 2, "kind": "flatbed"},
        {"center": [328, 214], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": 1, "kind": "boxcar"},
        {"center": [328, 342], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -1, "kind": "boxcar"},
        {"center": [328, 496], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -2, "kind": "tanker"},
        {"center": [344, 246], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": 1, "kind": "flatbed"},
        {"center": [344, 386], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -1, "kind": "boxcar"},
        {"center": [344, 406], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -1, "kind": "boxcar"},
        {"center": [360, 128], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": 2, "kind": "tanker"},
        {"center": [360, 226], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": 1, "kind": "boxcar"},
        {"center": [360, 356], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -1, "kind": "flatbed"},
        {"center": [360, 488], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -2, "kind": "boxcar"},
        {"center": [378, 252], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": 1, "kind": "tanker"},
        {"center": [378, 336], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -1, "kind": "boxcar"},
        {"center": [378, 396], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -1, "kind": "boxcar"},
        {"center": [396, 134], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": 2, "kind": "boxcar"},
        {"center": [396, 222], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": 1, "kind": "flatbed"},
        {"center": [396, 368], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -1, "kind": "boxcar"},
        {"center": [396, 482], "lengthMeters": 16, "widthMeters": 3.4, "rotationY": -2, "kind": "tanker"},
    ]

    return {
        "schemaVersion": "1.0",
        "sectorId": "sector_05_bahnhof",
        "sceneName": "Map05_Bahnhof",
        "displayName": "Sektor 05: Güterbahnhof & Sperr-Checkpoint",
        "subtitle": "600×600 m Gleisfeld & Militär-Posten · 6 Gleise, 22 Güterwaggons, Stellwerk, Rangierhalle & B54-Checkpoint",
        "tier": "endgame_complex",
        "worldSizeMeters": 600.0,
        "seed": 20260504,
        "balancing": {
            "raidDurationSeconds": 2100,
            "infectionTimerSeconds": 450.0,
            "noiseScaleMultiplier": 1.40,
            "poiActiveRadiusMeters": 145.0,
            "hordeSpawnConfig": {"enabled": True, "minIntervalSeconds": 165.0, "maxIntervalSeconds": 280.0, "minSize": 6, "maxSize": 10, "walkerRatio": 0.48},
        },
        "terrain": {
            "heightmapResolution": 1025,
            "layerPreset": "industrial_decay",
            "maxElevationMeters": 38.0,
            "baseElevationMeters": 10.5,
            "hillAmplitudeMeters": 2.8,
            "noiseScaleMeters": 145.0,
            "flatPadBufferMeters": 2.5,
            "flatPadBlendMeters": 14.0,
            "slopeDirection": [-0.70, 0.30],
            "slopeDeltaMeters": 4.2,
            "perimeterHills": {"enabled": True, "bandWidthMeters": 66.0, "heightMeters": 15.0, "roughness": 0.50},
            "elevationFeatures": [
                {"kind": "hill", "center": [82, 300], "radiusMeters": 110.0, "deltaMeters": 3.0},
                {"kind": "ridge", "center": [548, 415], "radiusMeters": 105.0, "deltaMeters": 1.8},
                {"kind": "basin", "center": [350, 92], "radiusMeters": 85.0, "deltaMeters": -2.8},
            ],
        },
        "sectorFeatures": {
            "railTracks": rail_tracks,
            "railCars": rail_cars,
            "bridges": [
                {"id": "br_gleis_ueberfuehrung", "roadId": "r_checkpoint_ew", "start": [298, 300], "end": [412, 300], "widthMeters": 10.5},
            ],
        },
        "districts": [
            {"id": "d_checkpoint_west", "name": "Militär-Checkpoint & B54-Stau", "theme": "military_checkpoint", "center": [156, 306], "radiusMeters": 102.0, "labelPos": [116, 486], "colorHint": "#C7382B"},
            {"id": "d_gleisfeld_mitte", "name": "Gleisfeld & Waggon-Labyrinth", "theme": "railyard_tracks", "center": [352, 300], "radiusMeters": 94.0, "labelPos": [352, 266], "colorHint": "#D9A426"},
            {"id": "d_rangier_nord", "name": "Stellwerk & Rangier-Nord", "theme": "rail_north", "center": [346, 474], "radiusMeters": 94.0, "labelPos": [348, 542], "colorHint": "#5B9BD5"},
            {"id": "d_gueter_ost", "name": "Güterabfertigung & Container", "theme": "freight_east", "center": [482, 294], "radiusMeters": 96.0, "labelPos": [518, 424], "colorHint": "#7B8FA1"},
            {"id": "d_lokschuppen_sued", "name": "Lokschuppen & Depot Süd", "theme": "rail_depot", "center": [264, 134], "radiusMeters": 92.0, "labelPos": [234, 72], "colorHint": "#B86B4B"},
        ],
        "roads": roads,
        "pois": pois,
        "pavedZones": paved_zones,
        "archetypeBuildings": yard_archs + parcel_archs,
        "playerSpawns": [
            {"id": "sp_nw_b54", "name": "B54-Zufahrt Nordwest", "position": [74, 514], "facingDegrees": 145, "districtId": "d_checkpoint_west"},
            {"id": "sp_sw_b54", "name": "B54-Damm Südwest", "position": [78, 102], "facingDegrees": 45, "districtId": "d_checkpoint_west"},
            {"id": "sp_so_gleis", "name": "Südost-Ladestraße", "position": [486, 68], "facingDegrees": 340, "districtId": "d_gueter_ost"},
            {"id": "sp_no_rampe", "name": "Nordost-Ladestraße", "position": [524, 514], "facingDegrees": 225, "districtId": "d_rangier_nord"},
        ],
        "exfils": [
            {"id": "ex_quiet_rangier_ost", "name": "Rangiergleis Ost (Fahrzeug)", "kind": "quiet_edge", "position": [552, 304], "radiusMeters": 4.5, "countdownSeconds": 10.0, "alarmNoiseRadiusMeters": 0.0, "labelOffset": [-24, 16]},
            {"id": "ex_quiet_nord_ausfahrt", "name": "Nord-Depot Ausfahrt (Fahrzeug)", "kind": "quiet_edge", "position": [268, 554], "radiusMeters": 4.5, "countdownSeconds": 10.0, "alarmNoiseRadiusMeters": 0.0, "labelOffset": [0, -16]},
            {"id": "ex_loud_checkpoint", "name": "Checkpoint-Tor (Laut)", "kind": "loud_early", "position": [196, 300], "radiusMeters": 4.5, "countdownSeconds": 12.0, "alarmNoiseRadiusMeters": 65.0, "labelOffset": [0, -18]},
            {"id": "ex_loud_rampe", "name": "Verladerampe-Sirene (Laut)", "kind": "loud_early", "position": [434, 322], "radiusMeters": 4.2, "countdownSeconds": 12.0, "alarmNoiseRadiusMeters": 62.0, "labelOffset": [20, -16]},
        ],
        "storytellingVignettes": [
            {"id": "vig_b54_stau_n", "category": "evac_traffic_jam", "name": "Massiver B54-Fluchtstau vor Checkpoint Nord", "center": [134, 386], "radiusMeters": 22.0},
            {"id": "vig_b54_stau_s", "category": "evac_traffic_jam", "name": "Verkeilte PKW-Kolonne B54 Süd", "center": [134, 220], "radiusMeters": 22.0},
            {"id": "vig_checkpoint_tor", "category": "quarantine_roadblock", "name": "Militär-Schleuse, Sandsäcke & Flutlicht", "center": [172, 300], "radiusMeters": 18.0},
            {"id": "vig_bruecke_barrikade", "category": "quarantine_roadblock", "name": "Panzer-Sperre auf Gleis-Überführung", "center": [354, 300], "radiusMeters": 16.0},
            {"id": "vig_feldlazarett_triage", "category": "triage_medical", "name": "Militär-Triage & Sanitäts-LKW", "center": [168, 260], "radiusMeters": 16.0},
            {"id": "vig_ost_sanitaet", "category": "triage_medical", "name": "Sanitäts-Zug-Umschlag Bahnsteig Ost", "center": [448, 456], "radiusMeters": 14.0},
            {"id": "vig_rangier_hof", "category": "commercial_yard", "name": "Militär-Kisten & Gabelstapler Rangierhalle", "center": [454, 362], "radiusMeters": 16.0},
            {"id": "vig_container_hof", "category": "commercial_yard", "name": "Container-Stapel & Portalkran", "center": [474, 152], "radiusMeters": 16.0},
            {"id": "vig_lok_hof", "category": "commercial_yard", "name": "Wartungshof & Werkzeug-Wagen", "center": [266, 174], "radiusMeters": 15.0},
            {"id": "vig_gleis_camp", "category": "survivor_camp", "name": "Plünderer-Unterschlupf zwischen Waggons", "center": [352, 424], "radiusMeters": 14.0},
            {"id": "vig_sued_sperre", "category": "quarantine_roadblock", "name": "Schranken-Barrikade Bahnübergang Süd", "center": [234, 174], "radiusMeters": 14.0},
            {"id": "vig_ost_stau", "category": "evac_traffic_jam", "name": "Aufgegebene LKW-Konvois Ost-Ausfahrt", "center": [504, 302], "radiusMeters": 16.0},
        ],
        "dressingZones": [
            {"id": "dz_forest_nw", "kind": "forest_edge", "center": [56, 540], "radiusMeters": 68.0, "density": 0.88},
            {"id": "dz_forest_sw", "kind": "forest_edge", "center": [58, 58], "radiusMeters": 68.0, "density": 0.88},
            {"id": "dz_forest_ne", "kind": "forest_edge", "center": [552, 546], "radiusMeters": 66.0, "density": 0.85},
            {"id": "dz_forest_se", "kind": "forest_edge", "center": [552, 62], "radiusMeters": 66.0, "density": 0.88},
        ],
        "worldDetails": {"minReliefMeters": 14.0},
    }


# =============================================================================
# SEKTOR 06: CHEMIEPARK & B54 (eng an T_SectorMap_Suburb.png)
# =============================================================================
def build_sector_06() -> dict:
    roads = [
        {"id": "r_b54_fernstrasse", "name": "Fernstraße B54 (4-spurig)", "kind": "highway", "widthMeters": 15.0, "surface": "asphalt",
         "points": [[330, 12], [412, 86], [486, 168], [546, 242], [588, 300]]},
        {"id": "r_werksachse_ns", "name": "Chemiepark Haupt-Werksstraße (N-S)", "kind": "main_road", "widthMeters": 9.5, "surface": "asphalt",
         "points": [[272, 562], [272, 466], [272, 348], [272, 232], [326, 134], [386, 62]]},
        {"id": "r_werksachse_ew", "name": "Prozess- & Abfahrtstraße (W-O)", "kind": "main_road", "widthMeters": 9.5, "surface": "asphalt",
         "points": [[56, 300], [164, 300], [272, 300], [388, 300], [462, 248], [516, 206]]},
        {"id": "r_nordring_werk", "name": "Labor- & Feuerwehr-Ring Nord", "kind": "side_street", "widthMeters": 8.0, "surface": "asphalt",
         "points": [[72, 488], [164, 488], [272, 488], [388, 488], [526, 512]]},
        {"id": "r_ostring_werk", "name": "Feuerwehr- & Silo-Achse Ost", "kind": "side_street", "widthMeters": 8.0, "surface": "asphalt",
         "points": [[388, 488], [388, 388], [388, 300], [388, 174], [326, 134]]},
        {"id": "r_tanklager_ring", "name": "Tanklager-Umfahrung Südwest", "kind": "side_street", "widthMeters": 7.5, "surface": "asphalt",
         "points": [[72, 108], [164, 108], [272, 134], [326, 134]]},
        {"id": "r_west_ring", "name": "Anlieferungs-Straße West", "kind": "side_street", "widthMeters": 7.5, "surface": "asphalt",
         "points": [[128, 108], [128, 300], [128, 488]]},
        {"id": "r_tank_stich", "name": "Tankfeld-Wartungsgasse", "kind": "alley", "widthMeters": 5.5, "surface": "concrete",
         "points": [[128, 204], [272, 204]]},
        {"id": "r_werk_service_mitte", "name": "Werks-Feuerwehrgasse Mitte", "kind": "alley", "widthMeters": 5.5, "surface": "asphalt",
         "points": [[128, 380], [272, 380], [388, 380], [492, 380]]},
        {"id": "r_werk_service_sued", "name": "Gefahrstoff-Ladeweg", "kind": "alley", "widthMeters": 5.2, "surface": "asphalt",
         "points": [[272, 248], [388, 248]]},
    ]
    rb = {r["id"]: r for r in roads}

    pois = [
        _poi("poi_serum_labor", "Synthese- & Serum-Labor", "main", "d_labor_nord", (222, 434), (24, 16), 0,
             "Serum-Reagenzien, Gegenmittel, High-End-Technik", True, 2, "Labor_BiohazardRoofVents", "industrial_lab", 4, 7, 0.45,
             (0, 15), "Neues 2G-Chemie- & Serum-Labor mit Reinraum-Schleusen, Labortischen & Kühl-Tresor"),
        _poi("poi_reaktorhalle", "Reaktorhalle & Prozess-Anlage", "main", "d_synthese_kern", (330, 356), (26, 16), 0,
             "High-End-Technik, Fahrzeug-Upgrades, Elektronik", False, 2, "Reaktor_PipeStacks", "corrugated_industrial", 4, 8, 0.45,
             (0, 15), "Neue 2G-Industrie-Reaktorhalle mit Stahl-Laufstegen, Kesseln & Rohrbrücken-Anschluss"),
        _poi("poi_leitstand", "Werks-Leitstand & Kontrollzentrum", "main", "d_synthese_kern", (186, 356), (18, 14), 0,
             "Elektronik, Sicherheits-Karten, Taktik-Loot", False, 3, "Leitstand_ControlGlass", "concrete_panel", 3, 6, 0.48,
             (0, 14), "Neues 3G-Kontrollzentrum mit Monitor-Warte, Serverraum & Not-Abschaltung"),
        _poi("poi_werksfeuerwehr", "Werksfeuerwehr & Dekon-Station", "main", "d_feuerwehr_ost", (446, 424), (22, 14), 0,
             "Schutzrüstung, Gegenmittel, Werkzeuge", True, 2, "Feuerwehr_RedTruckBays", "clinker_civic", 3, 6, 0.50,
             (0, 14), "Neue 2G-Werksfeuerwache mit 3 Fahrzeughallen, Dekontaminations-Schleuse & Ausrüstung"),
        _poi("poi_gefahrstoff_lager", "Gefahrstoff-Lager & Abfüllhalle", "secondary", "d_synthese_kern", (330, 232), (22, 12), 0,
             "Serum-Reagenzien, Chemikalien", False, 1, None, "corrugated_industrial", 2, 5, 0.50, (0, -13),
             "Neue 1G-Gefahrstoff-Halle mit IBC-Regalen & Auffangwanne"),
        _poi("poi_tank_pumpstation", "Pump- & Mischstation Tanklager", "secondary", "d_tanklager_sw", (184, 146), (16, 10), 0,
             "Fahrzeug-Upgrades, Ersatzteile", False, 1, "Tank_ManifoldBay", "industrial_concrete", 2, 4, 0.55, (0, -12),
             "Neues 1G-Pumpenhaus direkt am 8-Tank-Feld"),
        _poi("poi_werkstor_sued", "Werkstor Süd & Sicherheits-Schleuse", "secondary", "d_b54_werkstor", (332, 168), (16, 10), 0,
             "Waffen/Munition, Schlüsselkarten", False, 1, "Werkstor_SecurityCanopy", "concrete_bunker", 2, 5, 0.48, (-20, 12),
             "Befestigtes 1G-Werkschutz-Torhaus an der Süd-Ausfahrt"),
        _poi("poi_kuehlwerk_no", "Kühlwerk & Umspannstation NO", "secondary", "d_feuerwehr_ost", (446, 514), (16, 12), 0,
             "Elektronik, High-End-Teile", False, 1, "Kuehlwerk_CoolingFans", "industrial_concrete", 2, 4, 0.55, (0, 13),
             "Neue 1G-Kühl- & Trafo-Anlage"),
        _poi("poi_b54_rastposten", "B54-Sperrposten & Abfahrt-Wache", "secondary", "d_b54_werkstor", (446, 214), (14, 10), 0,
             "Militär-Vorräte, Munition, Fahrzeugteile", False, 1, None, "concrete_bunker", 2, 5, 0.48, (-16, -12),
             "Neuer 1G-Militär-Abfahrtposten direkt an der B54"),
        _poi("poi_lkw_waage", "LKW-Waage & Versand-Büro West", "secondary", "d_labor_nord", (94, 412), (14, 10), 0,
             "Vorräte, Werkzeuge, Elektronik", False, 1, None, "concrete_panel", 1, 4, 0.55, (0, -12),
             "Neues 1G-Versand- & Wiegehaus am West-Zugang"),
    ]

    yard_archs = [
        _make_arch_yard("ch_lab_mod1", "arch_chemie_modul", "d_labor_nord", (222, 398), (12, 8), 0, "pz_labor_nord", "industrial_yard", "industrial_lab", "cracked", 6001),
        _make_arch_yard("ch_trafo_1", "arch_trafo_bunker", "d_synthese_kern", (330, 398), (10, 8), 0, "pz_reaktor_kern", "utility_kiosk", "concrete_panel", "cracked", 6002),
        _make_arch_yard("ch_wartung_1", "arch_werks_halle_klein", "d_synthese_kern", (330, 268), (12, 8), 0, "pz_gefahrstoff_hof", "industrial_yard", "corrugated_industrial", "cracked", 6003),
        _make_arch_yard("ch_fw_garage", "arch_garage_doppel", "d_feuerwehr_ost", (446, 396), (10, 8), 0, "pz_feuerwehr_hof", "garage_annex", "clinker_terracotta", "intact", 6004, reuse_from_map01=True),
        _make_arch_yard("ch_cont_1", "arch_container_bunker", "d_feuerwehr_ost", (482, 404), (10, 6), 90, "pz_feuerwehr_hof", "military_yard", "industrial_rust", "cracked", 6005),
        _make_arch_yard("ch_trafo_2", "arch_trafo_bunker", "d_tanklager_sw", (236, 152), (10, 8), 0, "pz_tanklager_sw", "utility_kiosk", "concrete_panel", "boarded", 6006),
        _make_arch_yard("ch_mod_w", "arch_chemie_modul", "d_synthese_kern", (186, 398), (12, 8), 0, "pz_leitstand_hof", "industrial_yard", "concrete_panel", "cracked", 6007),
        _make_arch_yard("ch_cont_2", "arch_container_bunker", "d_b54_werkstor", (418, 252), (10, 6), 0, "pz_b54_abfahrt_hof", "military_yard", "military_olive", "cracked", 6008),
    ]

    paved_zones = [
        _make_paved_zone(
            "pz_tanklager_sw", "Tanklager-Auffangwanne Südwest (8 Großtanks)", "commercial_yard", "concrete",
            131.75, 111.75, 267.25, 295.25, "poi_tank_pumpstation", ["r_west_ring", "r_werksachse_ns", "r_tanklager_ring"],
            [
                {"id": "acc_tank_e", "roadId": "r_werksachse_ns", "start": [267.25, 250], "end": [250, 250], "widthMeters": 7.0},
                {"id": "acc_tank_s", "roadId": "r_tanklager_ring", "start": [184, 111.75], "end": [184, 128], "widthMeters": 7.0},
            ],
            ["poi_tank_pumpstation", "ch_trafo_2"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_reaktor_kern", "Reaktor- & Prozesshof Zentrum", "commercial_yard", "concrete",
            276.75, 304.75, 384, 424, "poi_reaktorhalle", ["r_werksachse_ns", "r_werksachse_ew", "r_ostring_werk"],
            [
                {"id": "acc_reak_w", "roadId": "r_werksachse_ns", "start": [276.75, 356], "end": [294, 356], "widthMeters": 8.0},
                {"id": "acc_reak_e", "roadId": "r_ostring_werk", "start": [384, 356], "end": [368, 356], "widthMeters": 7.5},
            ],
            ["poi_reaktorhalle", "ch_trafo_1"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_gefahrstoff_hof", "Gefahrstoff- & Abfüllhof Süd", "commercial_yard", "asphalt",
            276.75, 198, 384, 295.25, "poi_gefahrstoff_lager", ["r_werksachse_ns", "r_werksachse_ew", "r_ostring_werk"],
            [{"id": "acc_gef_n", "roadId": "r_werksachse_ew", "start": [330, 295.25], "end": [330, 280], "widthMeters": 7.5}],
            ["poi_gefahrstoff_lager", "ch_wartung_1"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_labor_nord", "Serum-Forschungs- & Labor-Komplex", "commercial_yard", "concrete",
            199.5, 384, 267.25, 484, "poi_serum_labor", ["r_werksachse_ns", "r_nordring_werk"],
            [{"id": "acc_lab_e", "roadId": "r_werksachse_ns", "start": [267.25, 434], "end": [250, 434], "widthMeters": 7.5}],
            ["poi_serum_labor", "ch_lab_mod1"],
            border_fence=True,
            border_style="chainlink",
        ),
        _make_paved_zone(
            "pz_leitstand_hof", "Leitstand & Kontroll-Vorplatz", "commercial_yard", "concrete",
            131.75, 304.75, 198, 412, "poi_leitstand", ["r_west_ring", "r_werksachse_ew"],
            [{"id": "acc_leit_s", "roadId": "r_werksachse_ew", "start": [186, 304.75], "end": [186, 322], "widthMeters": 7.0}],
            ["poi_leitstand", "ch_mod_w"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_feuerwehr_hof", "Werksfeuerwehr- & Dekon-Hof Ost", "commercial_yard", "asphalt",
            392, 366, 512, 466, "poi_werksfeuerwehr", ["r_ostring_werk"],
            [{"id": "acc_fw_w", "roadId": "r_ostring_werk", "start": [392, 424], "end": [408, 424], "widthMeters": 8.0}],
            ["poi_werksfeuerwehr", "ch_fw_garage", "ch_cont_1"],
            border_fence=True,
            border_style="metal_wall",
        ),
        _make_paved_zone(
            "pz_tanklager_ost", "Silo-Auffangwanne Ost (6 Drucksilos)", "industrial_yard", "concrete",
            392.1, 302, 488, 348, None, ["r_ostring_werk"],
            [{"id": "acc_tank_o_w", "roadId": "r_ostring_werk", "start": [392.1, 325], "end": [408, 325], "widthMeters": 7.5}],
            [],
            border_fence=True,
            border_style="metal_wall",
        ),
        {
            "id": "pz_werkstor_sued_apron",
            "name": "Werkstor Süd Vorplatz & Kontroll-Zufahrt",
            "kind": "forecourt",
            "surface": "asphalt",
            "center": [332.0, 162.0],
            "sizeMeters": [36.0, 38.0],
            "rotationY": 0,
            "linkedPoiId": "poi_werkstor_sued",
            "polygon": [
                [312.5, 168.0],
                [328.0, 141.0],
                [348.0, 152.0],
                [348.0, 178.0],
                [314.0, 178.0],
            ],
            "borderFence": True,
            "borderStyle": "chainlink",
            "accessRoadIds": ["r_werksachse_ns", "r_ostring_werk"],
            "containedBuildingIds": ["poi_werkstor_sued"],
            "accessDriveways": [
                {"id": "acc_werkstor_s", "roadId": "r_ostring_werk", "start": [336.0, 145.4], "end": [336.0, 160.0], "widthMeters": 7.0},
            ],
        },
        _make_paved_zone(
            "pz_b54_abfahrt_hof", "B54-Sperrposten & Silo-Hof Ost", "commercial_yard", "asphalt",
            392, 198, 476, 294, "poi_b54_rastposten", ["r_ostring_werk", "r_werksachse_ew"],
            [{"id": "acc_b54_w", "roadId": "r_ostring_werk", "start": [392, 234], "end": [408, 234], "widthMeters": 7.0}],
            ["poi_b54_rastposten", "ch_cont_2"],
            border_fence=True,
            border_style="metal_wall",
        ),
    ]

    parcel_specs = [
        ("ch_p01", "arch_werks_halle_mittel", "d_labor_nord", (94, 344), (14, 10), 90, "r_west_ring", "industrial_yard", "corrugated_industrial", True),
        ("ch_p02", "arch_chemie_modul", "d_labor_nord", (156, 520), (12, 8), 0, "r_nordring_werk", "industrial_yard", "industrial_lab", False),
        ("ch_p03", "arch_trafo_bunker", "d_labor_nord", (222, 520), (10, 8), 0, "r_nordring_werk", "utility_kiosk", "concrete_panel", False),
        ("ch_p04", "arch_werks_halle_mittel", "d_feuerwehr_ost", (330, 520), (14, 10), 0, "r_nordring_werk", "industrial_yard", "corrugated_industrial", True),
        ("ch_p05", "arch_garage_doppel", "d_tanklager_sw", (94, 152), (10, 8), 90, "r_west_ring", "garage_annex", "clinker_slate", True),
        ("ch_p06", "arch_container_bunker", "d_tanklager_sw", (94, 242), (10, 6), 90, "r_west_ring", "military_yard", "industrial_rust", False),
    ]
    map01_reused = {"arch_garage_doppel"}
    parcel_archs = [
        _make_arch_parcel(
            bid, aid, did, ctr, fp, rot, frid, rb,
            lot_type=ltype, palette_id=pal, damage="cracked",
            seed=6100 + i, back_pad=2.8, side_pad=1.8, add_driveway=drv,
            reuse_from_map01=(aid in map01_reused),
        )
        for i, (bid, aid, did, ctr, fp, rot, frid, ltype, pal, drv) in enumerate(parcel_specs)
    ]

    # 14 industrial silos/tanks (8 big tanks in 2x4 grid SW + 6 pressure silos in East battery — matching T_SectorMap_Suburb.png!)
    silos = [
        {"id": "silo_sw_1", "center": [158, 266], "radiusMeters": 9.5, "kind": "tank"},
        {"id": "silo_sw_2", "center": [186, 266], "radiusMeters": 9.5, "kind": "tank"},
        {"id": "silo_sw_3", "center": [214, 266], "radiusMeters": 9.5, "kind": "tank"},
        {"id": "silo_sw_4", "center": [242, 266], "radiusMeters": 9.5, "kind": "tank"},
        {"id": "silo_sw_5", "center": [158, 232], "radiusMeters": 9.5, "kind": "tank"},
        {"id": "silo_sw_6", "center": [186, 232], "radiusMeters": 9.5, "kind": "tank"},
        {"id": "silo_sw_7", "center": [214, 232], "radiusMeters": 9.5, "kind": "tank"},
        {"id": "silo_sw_8", "center": [242, 232], "radiusMeters": 9.5, "kind": "tank"},
        # East pressure silo battery (2x3)
        {"id": "silo_e_1", "center": [424, 336], "radiusMeters": 7.0, "kind": "silo"},
        {"id": "silo_e_2", "center": [448, 336], "radiusMeters": 7.0, "kind": "silo"},
        {"id": "silo_e_3", "center": [472, 336], "radiusMeters": 7.0, "kind": "silo"},
        {"id": "silo_e_4", "center": [424, 314], "radiusMeters": 7.0, "kind": "silo"},
        {"id": "silo_e_5", "center": [448, 314], "radiusMeters": 7.0, "kind": "silo"},
        {"id": "silo_e_6", "center": [472, 314], "radiusMeters": 7.0, "kind": "silo"},
    ]
    pipe_bridges = [
        {"id": "pb_tank_to_reaktor", "widthMeters": 3.8, "points": [[242, 266], [242, 286], [306, 286], [306, 356], [317, 356]]},
        {"id": "pb_reaktor_to_labor", "widthMeters": 3.6, "points": [[322, 364], [322, 434], [234, 434]]},
        {"id": "pb_reaktor_to_silo_e", "widthMeters": 3.6, "points": [[343, 356], [424, 356], [424, 343]]},
    ]

    return {
        "schemaVersion": "1.0",
        "sectorId": "sector_06_chemiepark",
        "sceneName": "Map06_Chemiepark",
        "displayName": "Sektor 06: Chemiepark & B54",
        "subtitle": "600×600 m Endgame-Industrie · 14 Chemie-Silos, Rohrbrücken, Serum-Labor, Werksfeuerwehr & Fernstraße B54",
        "tier": "endgame_complex",
        "worldSizeMeters": 600.0,
        "seed": 20260604,
        "balancing": {
            "raidDurationSeconds": 2400,
            "infectionTimerSeconds": 480.0,
            "noiseScaleMultiplier": 1.45,
            "poiActiveRadiusMeters": 145.0,
            "hordeSpawnConfig": {"enabled": True, "minIntervalSeconds": 150.0, "maxIntervalSeconds": 250.0, "minSize": 7, "maxSize": 11, "walkerRatio": 0.44},
        },
        "terrain": {
            "heightmapResolution": 1025,
            "layerPreset": "industrial_decay",
            "maxElevationMeters": 40.0,
            "baseElevationMeters": 11.0,
            "hillAmplitudeMeters": 2.8,
            "noiseScaleMeters": 145.0,
            "flatPadBufferMeters": 2.5,
            "flatPadBlendMeters": 14.0,
            "slopeDirection": [-0.50, 0.70],
            "slopeDeltaMeters": 4.8,
            "perimeterHills": {"enabled": True, "bandWidthMeters": 66.0, "heightMeters": 15.5, "roughness": 0.52},
            "elevationFeatures": [
                {"kind": "hill", "center": [85, 530], "radiusMeters": 100.0, "deltaMeters": 6.0},
                {"kind": "ridge", "center": [535, 455], "radiusMeters": 95.0, "deltaMeters": 5.8},
                {"kind": "basin", "center": [490, 95], "radiusMeters": 90.0, "deltaMeters": -3.4},
            ],
        },
        "sectorFeatures": {
            "silos": silos,
            "pipeBridges": pipe_bridges,
        },
        "districts": [
            {"id": "d_tanklager_sw", "name": "Tanklager & Silo-Feld SW", "theme": "tank_farm", "center": [186, 214], "radiusMeters": 98.0, "labelPos": [146, 178], "colorHint": "#7B8FA1"},
            {"id": "d_synthese_kern", "name": "Reaktor- & Synthese-Kern", "theme": "chemical_core", "center": [296, 326], "radiusMeters": 102.0, "labelPos": [330, 444], "colorHint": "#D9A426"},
            {"id": "d_labor_nord", "name": "Serum-Forschung & Leitstand", "theme": "bio_lab", "center": [210, 448], "radiusMeters": 92.0, "labelPos": [142, 548], "colorHint": "#C7382B"},
            {"id": "d_feuerwehr_ost", "name": "Werksfeuerwehr & Silos Ost", "theme": "fire_decon", "center": [448, 412], "radiusMeters": 96.0, "labelPos": [512, 368], "colorHint": "#DF5B49"},
            {"id": "d_b54_werkstor", "name": "Werkstor Süd & Fernstraße B54", "theme": "highway_b54", "center": [442, 168], "radiusMeters": 104.0, "labelPos": [492, 92], "colorHint": "#5B9BD5"},
        ],
        "roads": roads,
        "pois": pois,
        "pavedZones": paved_zones,
        "archetypeBuildings": yard_archs + parcel_archs,
        "playerSpawns": [
            {"id": "sp_nw_zaun", "name": "Nordwest-Werkzaun", "position": [74, 488], "facingDegrees": 90, "districtId": "d_labor_nord"},
            {"id": "sp_sw_anlieferung", "name": "Südwest-Anlieferung", "position": [74, 108], "facingDegrees": 90, "districtId": "d_tanklager_sw"},
            {"id": "sp_no_trasse", "name": "Nordost-Rohrtrasse", "position": [524, 512], "facingDegrees": 225, "districtId": "d_feuerwehr_ost"},
            {"id": "sp_west_schleuse", "name": "West-Schleuse", "position": [62, 300], "facingDegrees": 90, "districtId": "d_tanklager_sw"},
        ],
        "exfils": [
            {"id": "ex_quiet_b54", "name": "Fernstraße B54 (Fahrzeug)", "kind": "quiet_edge", "position": [546, 242], "radiusMeters": 4.8, "countdownSeconds": 11.0, "alarmNoiseRadiusMeters": 0.0, "labelOffset": [-24, 18]},
            {"id": "ex_quiet_nord_werk", "name": "Nord-Werkseinfahrt (Fahrzeug)", "kind": "quiet_edge", "position": [272, 556], "radiusMeters": 4.5, "countdownSeconds": 11.0, "alarmNoiseRadiusMeters": 0.0, "labelOffset": [0, -16]},
            {"id": "ex_loud_werkstor", "name": "Werkstor Süd (Laut)", "kind": "loud_early", "position": [326, 134], "radiusMeters": 4.5, "countdownSeconds": 14.0, "alarmNoiseRadiusMeters": 68.0, "labelOffset": [-18, -18]},
            {"id": "ex_loud_reaktor", "name": "Reaktor-Notfall-Sirene (Laut)", "kind": "loud_early", "position": [330, 300], "radiusMeters": 4.2, "countdownSeconds": 14.0, "alarmNoiseRadiusMeters": 65.0, "labelOffset": [22, -16]},
        ],
        "storytellingVignettes": [
            {"id": "vig_b54_megastau", "category": "evac_traffic_jam", "name": "Endzeit-Autobahnstau auf der B54", "center": [472, 152], "radiusMeters": 24.0},
            {"id": "vig_b54_abfahrt_stau", "category": "evac_traffic_jam", "name": "Tanklaster-Unfall B54-Abfahrt", "center": [498, 224], "radiusMeters": 18.0},
            {"id": "vig_werkstor_sperre", "category": "quarantine_roadblock", "name": "Schwere Werkschutz-Sperre Süd", "center": [356, 98], "radiusMeters": 18.0},
            {"id": "vig_dekon_triage", "category": "triage_medical", "name": "Dekontaminations-Zelte vor Werksfeuerwehr", "center": [416, 424], "radiusMeters": 16.0},
            {"id": "vig_labor_triage", "category": "triage_medical", "name": "Biohazard-Schleuse & Not-RTW vor Serum-Labor", "center": [264, 434], "radiusMeters": 15.0},
            {"id": "vig_reaktor_hof", "category": "commercial_yard", "name": "IBC-Container & Gefahrgut-LKW am Reaktor", "center": [296, 356], "radiusMeters": 16.0},
            {"id": "vig_gefahrstoff_hof", "category": "commercial_yard", "name": "Ausgelaufene Fässer & Gabelstapler", "center": [356, 252], "radiusMeters": 16.0},
            {"id": "vig_tank_sperre", "category": "quarantine_roadblock", "name": "Gefahrgut-Absperrung Tanklager", "center": [272, 204], "radiusMeters": 14.0},
            {"id": "vig_nord_sperre", "category": "quarantine_roadblock", "name": "Werkzaun-Barrikade Nord-Einfahrt", "center": [272, 512], "radiusMeters": 15.0},
            {"id": "vig_west_camp", "category": "survivor_camp", "name": "Plünderer-Lager an der LKW-Waage", "center": [108, 456], "radiusMeters": 14.0},
            {"id": "vig_b54_camp", "category": "survivor_camp", "name": "Verlassenes Späher-Nest an der B54-Böschung", "center": [536, 152], "radiusMeters": 15.0},
        ],
        "dressingZones": [
            {"id": "dz_forest_nw", "kind": "forest_edge", "center": [56, 542], "radiusMeters": 68.0, "density": 0.90},
            {"id": "dz_forest_sw", "kind": "forest_edge", "center": [56, 56], "radiusMeters": 68.0, "density": 0.90},
            {"id": "dz_forest_ne", "kind": "forest_edge", "center": [552, 546], "radiusMeters": 66.0, "density": 0.88},
            {"id": "dz_forest_se", "kind": "forest_edge", "center": [552, 62], "radiusMeters": 68.0, "density": 0.90},
        ],
        "worldDetails": {"minReliefMeters": 14.0},
    }


_MAP01_REUSED = {
    "arch_efh_satteldach_a", "arch_efh_bungalow", "arch_reihenhaus_2g",
    "arch_doppelhaus", "arch_mfh_eckhaus_2g", "arch_garage_doppel", "arch_gartenhaus_schuppen",
}


def _candidate_clear_of_features(cx: float, cz: float, fw: float, fd: float, sf: dict) -> bool:
    rad = math.hypot(fw * 0.5, fd * 0.5)
    for ww in sf.get("waterways", []):
        whw = float(ww.get("widthMeters", 32.0)) * 0.5 + rad + 4.5
        wpts = ww["points"]
        for i in range(len(wpts) - 1):
            if vw._point_to_segment_dist(cx, cz, float(wpts[i][0]), float(wpts[i][1]), float(wpts[i + 1][0]), float(wpts[i + 1][1])) < whw:
                return False
    for cb in sf.get("clarifierBasins", []):
        bcx, bcz = float(cb["center"][0]), float(cb["center"][1])
        if cb.get("kind", "circular") == "circular":
            if math.hypot(cx - bcx, cz - bcz) < float(cb.get("radiusMeters", 14.0)) + rad + 3.5:
                return False
        else:
            sz = cb.get("sizeMeters", [24.0, 14.0])
            if abs(cx - bcx) < float(sz[0]) * 0.5 + fw * 0.5 + 3.0 and abs(cz - bcz) < float(sz[1]) * 0.5 + fd * 0.5 + 3.0:
                return False
    for rt in sf.get("railTracks", []):
        rhw = float(rt.get("widthMeters", 4.5)) * 0.5 + rad + 2.5
        rpts = rt["points"]
        for i in range(len(rpts) - 1):
            if vw._point_to_segment_dist(cx, cz, float(rpts[i][0]), float(rpts[i][1]), float(rpts[i + 1][0]), float(rpts[i + 1][1])) < rhw:
                return False
    for sl in sf.get("silos", []):
        if math.hypot(cx - float(sl["center"][0]), cz - float(sl["center"][1])) < float(sl.get("radiusMeters", 9.0)) + rad + 3.5:
            return False
    for hp in sf.get("helipads", []):
        if math.hypot(cx - float(hp["center"][0]), cz - float(hp["center"][1])) < float(hp.get("radiusMeters", 15.0)) + rad + 4.5:
            return False
    return True


def _append_dense_infill(code: str, data: dict, extra_yards: list, extra_parcels: list) -> None:
    world_size = float(data["worldSizeMeters"])
    roads = data["roads"]
    roads_by_id = {r["id"]: r for r in roads}
    pz_by_id = {p["id"]: p for p in data.get("pavedZones", [])}
    sf = data.get("sectorFeatures") or {}
    markers = data.get("playerSpawns", []) + data.get("exfils", [])
    pad_buf = float(data["terrain"].get("flatPadBufferMeters", 2.5))
    arch_buf = 1.6

    existing_ids = {p["id"] for p in data["pois"]} | {a["id"] for a in data["archetypeBuildings"]}
    obbs = [
        (float(p["center"][0]), float(p["center"][1]), float(p["footprintMeters"][0]) * 0.5 + pad_buf, float(p["footprintMeters"][1]) * 0.5 + pad_buf, float(p.get("rotationY", 0.0)))
        for p in data["pois"]
    ] + [
        (float(a["center"][0]), float(a["center"][1]), float(a["footprintMeters"][0]) * 0.5 + arch_buf, float(a["footprintMeters"][1]) * 0.5 + arch_buf, float(a.get("rotationY", 0.0)))
        for a in data["archetypeBuildings"]
    ]

    def _base_ok(cx: float, cz: float, fw: float, fd: float, rot: float) -> bool:
        rb_m = max(fw, fd) * 0.5 + arch_buf
        if cx - rb_m < 14.0 or cx + rb_m > world_size - 14.0 or cz - rb_m < 14.0 or cz + rb_m > world_size - 14.0:
            return False
        if not _candidate_clear_of_features(cx, cz, fw, fd, sf):
            return False
        cand_obb = (cx, cz, fw * 0.5 + arch_buf, fd * 0.5 + arch_buf, rot)
        for o in obbs:
            if vw._obbs_overlap(cand_obb, o):
                return False
        rc = vw._obb_min_dist_to_roads(cx, cz, fw * 0.5, fd * 0.5, rot, roads)
        if rc < 2.35 or rc > 29.0:
            return False
        for m in markers:
            if math.hypot(cx - float(m["position"][0]), cz - float(m["position"][1])) < 15.0:
                return False
        return True

    added_y, added_p = 0, 0
    for idx, spec in enumerate(extra_yards):
        bid, aid, did, ctr, fp, rot, pzid, ltype, pal = spec
        if bid in existing_ids or pzid not in pz_by_id:
            continue
        cx, cz = float(ctr[0]), float(ctr[1])
        fw, fd = float(fp[0]), float(fp[1])
        if not _base_ok(cx, cz, fw, fd, rot):
            continue
        pz = pz_by_id[pzid]
        pz_poly = vw._paved_zone_polygon(pz)
        _, corners = vw._obb_axes_and_corners(cx, cz, fw * 0.5, fd * 0.5, rot)
        if max(vw._polygon_signed_dist(x_, z_, pz_poly) for x_, z_ in corners) > 0.15:
            continue
        entry = _make_arch_yard(
            bid, aid, did, ctr, fp, rot, pzid, ltype, pal,
            damage=("cracked" if idx % 2 == 0 else "intact"),
            seed=7000 + idx, reuse_from_map01=(aid in _MAP01_REUSED),
        )
        data["archetypeBuildings"].append(entry)
        pz["containedBuildingIds"].append(bid)
        existing_ids.add(bid)
        obbs.append((cx, cz, fw * 0.5 + arch_buf, fd * 0.5 + arch_buf, rot))
        added_y += 1

    for idx, spec in enumerate(extra_parcels):
        bid, aid, did, ctr, fp, rot, frid, ltype, pal, drv = spec
        if bid in existing_ids or frid not in roads_by_id:
            continue
        cx, cz = float(ctr[0]), float(ctr[1])
        fw, fd = float(fp[0]), float(fp[1])
        if not _base_ok(cx, cz, fw, fd, rot):
            continue
        entry = _make_arch_parcel(
            bid, aid, did, ctr, fp, rot, frid, roads_by_id,
            lot_type=ltype, palette_id=pal,
            damage=("cracked" if idx % 3 == 0 else "intact"),
            seed=8000 + idx, back_pad=2.4, side_pad=1.3, add_driveway=drv,
            reuse_from_map01=(aid in _MAP01_REUSED),
        )
        lot_poly = [(float(p[0]), float(p[1])) for p in entry["lotPolygon"]]
        _, corners = vw._obb_axes_and_corners(cx, cz, fw * 0.5, fd * 0.5, rot)
        if max(vw._polygon_signed_dist(x_, z_, lot_poly) for x_, z_ in corners) > 0.08:
            continue
        # Ensure lot vertices do not intrude into any road carriageway
        bad = False
        for vx, vz in lot_poly:
            for r in roads:
                rhw = float(r["widthMeters"]) * 0.5
                rpts = r["points"]
                for i in range(len(rpts) - 1):
                    if vw._point_to_segment_dist(vx, vz, float(rpts[i][0]), float(rpts[i][1]), float(rpts[i + 1][0]), float(rpts[i + 1][1])) < rhw - 0.10:
                        bad = True
                        break
                if bad:
                    break
            if bad:
                break
        if bad:
            continue
        # Ensure front edge flush with frontRoadId outer sidewalk
        froad = roads_by_id[frid]
        target_sw = float(froad["widthMeters"]) * 0.5 + _sidewalk_w(froad["kind"])
        fpts = froad["points"]
        min_sw = min(
            abs(vw._point_to_segment_dist(vx, vz, float(fpts[i][0]), float(fpts[i][1]), float(fpts[i + 1][0]), float(fpts[i + 1][1])) - target_sw)
            for vx, vz in lot_poly for i in range(len(fpts) - 1)
        )
        if min_sw > 0.55:
            continue
        # Ensure driveway (if any) flush with frontRoadId and clear of buildings
        if "driveway" in entry:
            dsx, dsz = entry["driveway"]["start"]
            f_hw = float(froad["widthMeters"]) * 0.5
            d_drv = min(
                abs(vw._point_to_segment_dist(dsx, dsz, float(fpts[i][0]), float(fpts[i][1]), float(fpts[i + 1][0]), float(fpts[i + 1][1])) - f_hw)
                for i in range(len(fpts) - 1)
            )
            if d_drv > 0.35:
                del entry["driveway"]
        data["archetypeBuildings"].append(entry)
        existing_ids.add(bid)
        obbs.append((cx, cz, fw * 0.5 + arch_buf, fd * 0.5 + arch_buf, rot))
        added_p += 1

    print(f"  [Densify {code}] +{added_y} yard / +{added_p} parcel buildings -> total {len(data['archetypeBuildings'])} archetypes (+{len(data['pois'])} POIs = {len(data['archetypeBuildings']) + len(data['pois'])} walkable)")


def _densify_sector(code: str, data: dict) -> None:
    if code == "sector_02":
        extra_yards = [
            ("alt_m_stand_nw", "arch_markt_pavillon", "d_marktplatz", (264, 316), (8, 6), 0, "pz_altstadt_marktplatz", "market_stall_hub", "half_timber"),
            ("alt_m_stand_ne", "arch_markt_pavillon", "d_marktplatz", (348, 316), (8, 6), 0, "pz_altstadt_marktplatz", "market_stall_hub", "half_timber"),
            ("alt_m_stand_sw", "arch_markt_pavillon", "d_marktplatz", (279, 266), (8, 6), 0, "pz_altstadt_marktplatz", "market_stall_hub", "historic_cream"),
            ("alt_m_stand_se", "arch_markt_pavillon", "d_marktplatz", (333, 266), (8, 6), 0, "pz_altstadt_marktplatz", "market_stall_hub", "historic_cream"),
            ("alt_schule_anbau", "arch_altstadt_handwerker", "d_schulcampus", (134, 424), (12, 10), 0, "pz_schulcampus_hof", "school_annex", "clinker_terracotta"),
            ("alt_post_garage", "arch_garage_doppel", "d_kirchviertel", (452, 260), (10, 8), 90, "pz_post_hof", "garage_annex", "clinker_slate"),
        ]
        extra_parcels = [
            # Westwall & West-Gassen dense historic perimeter blocks
            ("alt_d_w1", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (108, 174), (12, 10), 90, "r_westring", "main_street_altstadt", "half_timber", False),
            ("alt_d_w2", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (108, 134), (12, 10), 90, "r_westring", "main_street_altstadt", "clinker_terracotta", False),
            ("alt_d_w3", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (160, 214), (12, 10), 90, "r_westring", "main_street_altstadt", "historic_cream", False),
            ("alt_d_w4", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (160, 246), (12, 10), 90, "r_westring", "main_street_altstadt", "plaster_sage", False),
            ("alt_d_w5", "arch_altstadt_handwerker", "d_handwerker_gassen", (158, 126), (12, 10), 0, "r_suedwall", "main_street_altstadt", "clinker_dark", False),
            ("alt_d_w6", "arch_altstadt_buergerhaus_schmal", "d_marktplatz", (196, 224), (10, 10), 90, "r_schmiedegasse", "main_street_altstadt", "half_timber", False),
            ("alt_d_w7", "arch_altstadt_buergerhaus_schmal", "d_marktplatz", (244, 214), (10, 10), 90, "r_schmiedegasse", "main_street_altstadt", "historic_cream", False),
            ("alt_d_w8", "arch_altstadt_buergerhaus_schmal", "d_handwerker_gassen", (244, 184), (10, 10), 90, "r_schmiedegasse", "main_street_altstadt", "plaster_terracotta", False),
            ("alt_d_w9", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (108, 102), (12, 10), 90, "r_westring", "main_street_altstadt", "half_timber", False),
            ("alt_d_w10", "arch_altstadt_buergerhaus", "d_marktplatz", (240, 366), (12, 10), 90, "r_schmiedegasse", "main_street_altstadt", "historic_cream", False),
            ("alt_d_w11", "arch_altstadt_buergerhaus", "d_schulcampus", (168, 362), (12, 10), 0, "r_schmiedegasse", "main_street_altstadt", "clinker_terracotta", False),
            # Rathausstraße Süd & Nord dense rows
            ("alt_d_m1", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (278, 186), (12, 10), 90, "r_rathausstrasse_ns", "main_street_altstadt", "half_timber", False),
            ("alt_d_m2", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (278, 218), (12, 10), 90, "r_rathausstrasse_ns", "main_street_altstadt", "historic_cream", False),
            ("alt_d_m3", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (334, 218), (12, 10), 90, "r_rathausstrasse_ns", "main_street_altstadt", "clinker_terracotta", False),
            ("alt_d_m4", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (278, 124), (12, 10), 90, "r_rathausstrasse_ns", "main_street_altstadt", "plaster_sage", False),
            ("alt_d_m5", "arch_altstadt_buergerhaus", "d_handwerker_gassen", (334, 124), (12, 10), 90, "r_rathausstrasse_ns", "main_street_altstadt", "half_timber", False),
            ("alt_d_m6", "arch_altstadt_buergerhaus", "d_nordwall", (276, 382), (12, 10), 90, "r_nordtorstrasse_ns", "main_street_altstadt", "half_timber", False),
            ("alt_d_m7", "arch_altstadt_buergerhaus", "d_nordwall", (336, 382), (12, 10), 90, "r_nordtorstrasse_ns", "main_street_altstadt", "historic_cream", False),
            ("alt_d_m8", "arch_reihenhaus_2g", "d_nordwall", (278, 524), (12, 8), 90, "r_nordtorstrasse_ns", "suburb_parcel", "clinker_terracotta", True),
            ("alt_d_m9", "arch_reihenhaus_2g", "d_nordwall", (334, 524), (12, 8), 90, "r_nordtorstrasse_ns", "suburb_parcel", "plaster_sage", True),
            ("alt_d_m10", "arch_reihenhaus_2g", "d_handwerker_gassen", (278, 66), (12, 8), 90, "r_rathausstrasse_ns", "suburb_parcel", "historic_cream", True),
            ("alt_d_m11", "arch_reihenhaus_2g", "d_handwerker_gassen", (334, 66), (12, 8), 90, "r_rathausstrasse_ns", "suburb_parcel", "clinker_terracotta", True),
            # Pfarrgasse & Ostwall dense Altstadt blocks
            ("alt_d_o1", "arch_altstadt_buergerhaus_schmal", "d_handwerker_gassen", (368, 224), (10, 10), 90, "r_pfarrgasse", "main_street_altstadt", "half_timber", False),
            ("alt_d_o2", "arch_altstadt_buergerhaus", "d_kirchviertel", (374, 366), (12, 10), 90, "r_pfarrgasse", "main_street_altstadt", "historic_cream", False),
            ("alt_d_o3", "arch_altstadt_buergerhaus", "d_kirchviertel", (418, 214), (12, 10), 90, "r_pfarrgasse", "main_street_altstadt", "clinker_terracotta", False),
            ("alt_d_o4", "arch_altstadt_buergerhaus_schmal", "d_kirchviertel", (444, 214), (10, 10), 90, "r_ostring", "main_street_altstadt", "plaster_sage", False),
            ("alt_d_o5", "arch_altstadt_buergerhaus", "d_kirchviertel", (496, 134), (12, 10), 90, "r_ostring", "main_street_altstadt", "half_timber", False),
            ("alt_d_o6", "arch_altstadt_buergerhaus", "d_kirchviertel", (496, 276), (12, 10), 0, "r_marktstrasse_ew", "main_street_altstadt", "historic_cream", False),
            ("alt_d_o7", "arch_altstadt_buergerhaus_schmal", "d_kirchviertel", (444, 366), (10, 10), 90, "r_ostring", "main_street_altstadt", "half_timber", False),
            ("alt_d_o8", "arch_efh_satteldach_a", "d_nordwall", (232, 496), (12, 10), 0, "r_westring", "suburb_parcel", "plaster_terracotta", True),
            ("alt_d_o9", "arch_efh_satteldach_a", "d_nordwall", (386, 496), (12, 10), 0, "r_ostring", "suburb_parcel", "clinker_terracotta", True),
            ("alt_d_o10", "arch_altstadt_buergerhaus", "d_marktplatz", (232, 424), (12, 10), 90, "r_westring", "main_street_altstadt", "historic_cream", False),
            ("alt_d_o11", "arch_altstadt_buergerhaus", "d_kirchviertel", (386, 424), (12, 10), 90, "r_pfarrgasse", "main_street_altstadt", "half_timber", False),
        ]
        _append_dense_infill(code, data, extra_yards, extra_parcels)

    elif code == "sector_03":
        extra_yards = [
            ("kw_d_kiosk3", "arch_pump_kiosk", "d_klaerwerk_becken", (352, 444), (8, 6), 0, "pz_klaerwerk_gelaende", "utility_kiosk", "concrete_panel"),
            ("kw_d_kiosk4", "arch_pump_kiosk", "d_klaerwerk_becken", (400, 356), (8, 6), 0, "pz_klaerwerk_gelaende", "utility_kiosk", "concrete_panel"),
            ("kw_d_shed1", "arch_gartenhaus_schuppen", "d_klaerwerk_becken", (292, 476), (8, 6), 0, "pz_klaerwerk_gelaende", "utility_kiosk", "corrugated_industrial"),
            ("kw_d_schleuse2", "arch_pump_kiosk", "d_flussufer_schleuse", (432, 268), (8, 6), 0, "pz_schleusen_hof", "utility_kiosk", "exposed_concrete"),
            ("kw_d_verein2", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (192, 204), (8, 6), 0, "pz_vereins_parkplatz", "garden_shed", "wood_weathered"),
        ]
        extra_parcels = [
            # Vorstadtrand NW (matching Nano Banana's richer suburb houses!)
            ("kw_d_nw1", "arch_efh_satteldach_a", "d_vorstadt_rand", (74, 384), (12, 10), 0, "r_klaerwerk_ost", "suburb_parcel", "clinker_terracotta", True),
            ("kw_d_nw2", "arch_efh_bungalow", "d_vorstadt_rand", (158, 326), (12, 10), 0, "r_klaerwerk_ost", "suburb_parcel", "plaster_terracotta", True),
            ("kw_d_nw3", "arch_efh_satteldach_a", "d_vorstadt_rand", (212, 326), (12, 10), 0, "r_klaerwerk_ost", "suburb_parcel", "historic_cream", True),
            ("kw_d_nw4", "arch_efh_satteldach_a", "d_vorstadt_rand", (214, 384), (12, 10), 0, "r_klaerwerk_ost", "suburb_parcel", "plaster_sage", True),
            ("kw_d_nw5", "arch_garage_doppel", "d_betriebshof_nord", (212, 456), (10, 8), 90, "r_uferstrasse_ns", "garage_annex", "clinker_slate", True),
            ("kw_d_nw6", "arch_efh_bungalow", "d_betriebshof_nord", (212, 522), (12, 10), 90, "r_uferstrasse_ns", "suburb_parcel", "clinker_terracotta", True),
            ("kw_d_nw7", "arch_pump_kiosk", "d_betriebshof_nord", (276, 518), (8, 6), 90, "r_uferstrasse_ns", "utility_kiosk", "concrete_panel", False),
            ("kw_d_nw8", "arch_pump_kiosk", "d_klaerwerk_becken", (346, 514), (8, 6), 0, "r_klaerwerk_ring", "utility_kiosk", "concrete_panel", False),
            ("kw_d_nw9", "arch_pump_kiosk", "d_klaerwerk_becken", (394, 514), (8, 6), 0, "r_klaerwerk_ring", "utility_kiosk", "concrete_panel", False),
            # Dense Kleingärten SW (double shed & greenhouse count!)
            ("kg_d_01", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (74, 214), (8, 6), 90, "r_kleingarten_west", "garden_shed", "wood_weathered", False),
            ("kg_d_02", "arch_gewaechshaus_schuppen", "d_kleingaerten_sw", (74, 238), (8, 6), 90, "r_kleingarten_west", "garden_shed", "glass_wood", False),
            ("kg_d_03", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (74, 262), (8, 6), 90, "r_kleingarten_west", "garden_shed", "wood_dark", False),
            ("kg_d_04", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (114, 286), (8, 6), 0, "r_kleingarten_west", "garden_shed", "wood_weathered", False),
            ("kg_d_05", "arch_gewaechshaus_schuppen", "d_kleingaerten_sw", (174, 244), (8, 6), 0, "r_kleingarten_nord", "garden_shed", "glass_wood", False),
            ("kg_d_06", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (166, 278), (8, 6), 0, "r_kleingarten_nord", "garden_shed", "wood_dark", False),
            ("kg_d_07", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (236, 294), (8, 6), 0, "r_kleingarten_nord", "garden_shed", "wood_weathered", False),
            ("kg_d_08", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (74, 152), (8, 6), 90, "r_kleingarten_west", "garden_shed", "wood_dark", False),
            ("kg_d_09", "arch_gewaechshaus_schuppen", "d_kleingaerten_sw", (74, 118), (8, 6), 90, "r_kleingarten_west", "garden_shed", "glass_wood", False),
            ("kg_d_10", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (112, 108), (8, 6), 0, "r_kleingarten_sued_quer", "garden_shed", "wood_weathered", False),
            ("kg_d_11", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (134, 144), (8, 6), 0, "r_kleingarten_sued_quer", "garden_shed", "wood_dark", False),
            ("kg_d_12", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (184, 144), (8, 6), 0, "r_kleingarten_sued", "garden_shed", "wood_weathered", False),
            ("kg_d_13", "arch_gewaechshaus_schuppen", "d_kleingaerten_sw", (222, 102), (8, 6), 0, "r_kleingarten_sued", "garden_shed", "glass_wood", False),
            ("kg_d_14", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (246, 174), (8, 6), 90, "r_kleingarten_sued", "garden_shed", "wood_dark", False),
            ("kg_d_15", "arch_gartenhaus_schuppen", "d_kleingaerten_sw", (298, 252), (8, 6), 90, "r_uferstrasse_ns", "garden_shed", "wood_weathered", False),
            ("kg_d_16", "arch_gartenhaus_schuppen", "d_flussufer_schleuse", (358, 168), (8, 6), 0, "r_uferstrasse_ns", "garden_shed", "wood_dark", False),
            ("kg_d_17", "arch_gartenhaus_schuppen", "d_flussufer_schleuse", (376, 94), (8, 6), 90, "r_sued_uferpfad", "garden_shed", "wood_weathered", False),
            ("kg_d_18", "arch_gartenhaus_schuppen", "d_flussufer_schleuse", (426, 166), (8, 6), 90, "r_sued_uferpfad", "garden_shed", "wood_dark", False),
        ]
        _append_dense_infill(code, data, extra_yards, extra_parcels)

    elif code == "sector_04":
        extra_yards = [
            ("kl_d_c1", "arch_klinik_nebenbau_kompakt", "d_klinik_komplex", (204, 314), (12, 8), 0, "pz_klinik_campus", "clinic_annex", "hospital_modern"),
            ("kl_d_c2", "arch_klinik_nebenbau", "d_klinik_komplex", (332, 376), (14, 10), 0, "pz_klinik_campus", "clinic_annex", "hospital_modern"),
            ("kl_d_c3", "arch_klinik_nebenbau", "d_klinik_komplex", (386, 376), (14, 10), 0, "pz_klinik_campus", "clinic_annex", "hospital_modern"),
            ("kl_d_c4", "arch_pfoertner_kiosk", "d_klinik_komplex", (392, 326), (8, 6), 0, "pz_klinik_campus", "utility_kiosk", "hospital_modern"),
            ("kl_d_c5", "arch_klinik_nebenbau", "d_klinik_komplex", (312, 288), (14, 10), 0, "pz_klinik_campus", "clinic_annex", "clinic_panels"),
            ("kl_d_c6", "arch_pfoertner_kiosk", "d_triage_vorplatz", (230, 198), (8, 6), 0, "pz_triage_parkplatz", "utility_kiosk", "hospital_modern"),
            ("kl_d_c7", "arch_pfoertner_kiosk", "d_helipad_park", (342, 196), (8, 6), 0, "pz_helipad_apron", "utility_kiosk", "concrete_panel"),
            ("kl_d_c8", "arch_gewerbe_halle_kompakt", "d_gewerbe_ost", (462, 318), (12, 8), 0, "pz_gewerbehof_ost", "industrial_yard", "corrugated_industrial"),
            ("kl_d_c9", "arch_gewerbe_halle_kompakt", "d_gewerbe_nord", (496, 434), (12, 8), 0, "pz_spedition_nord", "industrial_yard", "corrugated_industrial"),
            ("kl_d_c10", "arch_pfoertner_kiosk", "d_gewerbe_nord", (452, 492), (8, 6), 0, "pz_spedition_nord", "utility_kiosk", "concrete_panel"),
            ("kl_d_c11", "arch_gewerbe_halle_klein", "d_gewerbe_ost", (496, 166), (14, 10), 0, "pz_verwaltung_hof", "industrial_yard", "corrugated_industrial"),
            ("kl_d_c12", "arch_garage_doppel", "d_gewerbe_ost", (462, 130), (10, 8), 0, "pz_verwaltung_hof", "garage_annex", "clinker_slate"),
        ]
        extra_parcels = [
            # West Staff & Suburb housing (matching Nano Banana!)
            ("kl_d_w1", "arch_efh_satteldach_a", "d_triage_vorplatz", (76, 274), (12, 10), 0, "r_klinikallee_ew", "suburb_parcel", "clinker_terracotta", True),
            ("kl_d_w2", "arch_efh_satteldach_a", "d_triage_vorplatz", (112, 268), (12, 10), 0, "r_klinikallee_ew", "suburb_parcel", "plaster_sage", True),
            ("kl_d_w3", "arch_efh_satteldach_a", "d_klinik_komplex", (116, 376), (12, 10), 90, "r_klinik_ring_n", "suburb_parcel", "historic_cream", True),
            ("kl_d_w4", "arch_efh_bungalow", "d_klinik_komplex", (128, 418), (12, 10), 90, "r_klinik_ring_n", "suburb_parcel", "plaster_terracotta", True),
            # North Staff housing row (matching Nano Banana!)
            ("kl_d_n1", "arch_efh_satteldach_a", "d_gewerbe_nord", (214, 492), (12, 10), 0, "r_klinik_ring_n", "suburb_parcel", "clinker_terracotta", True),
            ("kl_d_n2", "arch_efh_satteldach_a", "d_gewerbe_nord", (284, 496), (12, 10), 0, "r_klinik_ring_n", "suburb_parcel", "plaster_sage", True),
            ("kl_d_n3", "arch_efh_satteldach_a", "d_gewerbe_nord", (348, 492), (12, 10), 0, "r_klinik_ring_n", "suburb_parcel", "historic_cream", True),
            ("kl_d_n4", "arch_gewerbe_halle_kompakt", "d_gewerbe_nord", (404, 468), (12, 8), 90, "r_gewerbering_ns", "industrial_yard", "corrugated_industrial", True),
            ("kl_d_n5", "arch_gewerbe_halle_kompakt", "d_gewerbe_nord", (404, 534), (12, 8), 90, "r_gewerbering_ns", "industrial_yard", "corrugated_industrial", True),
            ("kl_d_n6", "arch_gewerbe_halle_klein", "d_gewerbe_nord", (470, 524), (14, 10), 90, "r_gewerbering_ns", "industrial_yard", "corrugated_industrial", True),
            # South & East rows (matching Nano Banana!)
            ("kl_d_s1", "arch_efh_satteldach_a", "d_helipad_park", (292, 148), (12, 10), 0, "r_helipad_zufahrt", "suburb_parcel", "clinker_terracotta", True),
            ("kl_d_s2", "arch_efh_bungalow", "d_triage_vorplatz", (234, 134), (12, 10), 0, "r_klinikpark_sued", "suburb_parcel", "plaster_terracotta", False),
            ("kl_d_s3", "arch_efh_satteldach_a", "d_helipad_park", (404, 114), (12, 10), 90, "r_gewerbering_ns", "suburb_parcel", "historic_cream", True),
            ("kl_d_o1", "arch_gewerbe_halle_klein", "d_gewerbe_ost", (536, 368), (14, 10), 90, "r_ost_logistik", "industrial_yard", "corrugated_industrial", True),
            ("kl_d_o2", "arch_gewerbe_halle_kompakt", "d_gewerbe_ost", (538, 286), (12, 8), 0, "r_klinikallee_ew", "industrial_yard", "corrugated_industrial", True),
            ("kl_d_o3", "arch_garage_doppel", "d_gewerbe_ost", (482, 84), (10, 8), 0, "r_gewerbe_suedost", "garage_annex", "clinker_slate", True),
        ]
        _append_dense_infill(code, data, extra_yards, extra_parcels)

    elif code == "sector_05":
        extra_yards = [
            # Military Checkpoint NW & SW packed barracks & containers
            ("bhf_d_w1", "arch_militaer_baracke", "d_checkpoint_west", (222, 392), (12, 8), 0, "pz_checkpoint_nord", "military_yard", "military_olive"),
            ("bhf_d_w2", "arch_container_bunker", "d_checkpoint_west", (196, 424), (10, 6), 0, "pz_checkpoint_nord", "military_yard", "industrial_rust"),
            ("bhf_d_w3", "arch_container_bunker", "d_checkpoint_west", (222, 326), (10, 6), 0, "pz_checkpoint_nord", "military_yard", "military_olive"),
            ("bhf_d_w4", "arch_militaer_baracke", "d_checkpoint_west", (172, 268), (12, 8), 0, "pz_checkpoint_sued", "military_yard", "military_olive"),
            ("bhf_d_w5", "arch_container_bunker", "d_checkpoint_west", (162, 198), (10, 6), 0, "pz_checkpoint_sued", "military_yard", "industrial_rust"),
            ("bhf_d_w6", "arch_container_bunker", "d_checkpoint_west", (214, 200), (10, 6), 0, "pz_checkpoint_sued", "military_yard", "military_olive"),
            ("bhf_d_w7", "arch_militaer_baracke", "d_checkpoint_west", (216, 232), (12, 8), 90, "pz_checkpoint_sued", "military_yard", "military_olive"),
            # Stellwerk & Lokschuppen depot yards
            ("bhf_d_s1", "arch_bahn_schuppen", "d_rangier_nord", (272, 444), (10, 8), 0, "pz_stellwerk_hof", "industrial_yard", "clinker_dark"),
            ("bhf_d_s2", "arch_container_bunker", "d_lokschuppen_sued", (236, 128), (10, 6), 0, "pz_lokschuppen_hof", "industrial_yard", "corrugated_rust"),
            ("bhf_d_s3", "arch_bahn_schuppen", "d_lokschuppen_sued", (282, 156), (10, 8), 0, "pz_lokschuppen_hof", "industrial_yard", "clinker_dark"),
            # Freight & Container Terminal Ost
            ("bhf_d_o1", "arch_container_bunker", "d_gueter_ost", (496, 336), (10, 6), 0, "pz_gueter_nord", "industrial_yard", "industrial_blue"),
            ("bhf_d_o2", "arch_bahn_schuppen", "d_gueter_ost", (496, 432), (10, 8), 0, "pz_gueter_nord", "industrial_yard", "clinker_dark"),
            ("bhf_d_o3", "arch_container_bunker", "d_gueter_ost", (452, 336), (10, 6), 0, "pz_gueter_nord", "industrial_yard", "industrial_rust"),
            ("bhf_d_o4", "arch_container_bunker", "d_gueter_ost", (452, 206), (10, 6), 0, "pz_gueter_sued", "industrial_yard", "industrial_rust"),
            ("bhf_d_o5", "arch_container_bunker", "d_gueter_ost", (496, 206), (10, 6), 0, "pz_gueter_sued", "industrial_yard", "industrial_blue"),
            ("bhf_d_o6", "arch_bahn_schuppen", "d_gueter_ost", (496, 276), (10, 8), 0, "pz_gueter_sued", "industrial_yard", "clinker_dark"),
            ("bhf_d_o7", "arch_container_bunker", "d_gueter_ost", (496, 154), (10, 6), 0, "pz_container_terminal", "industrial_yard", "industrial_blue"),
            ("bhf_d_o8", "arch_container_bunker", "d_gueter_ost", (446, 154), (10, 6), 0, "pz_container_terminal", "industrial_yard", "industrial_rust"),
        ]
        extra_parcels = [
            ("bhf_dp_1", "arch_militaer_baracke", "d_checkpoint_west", (166, 466), (12, 8), 0, "r_munitions_stich", "military_yard", "military_olive", False),
            ("bhf_dp_2", "arch_militaer_baracke", "d_checkpoint_west", (204, 466), (12, 8), 0, "r_munitions_stich", "military_yard", "military_olive", False),
            ("bhf_dp_3", "arch_militaer_baracke", "d_checkpoint_west", (92, 386), (12, 8), 90, "r_b54_zubringer", "military_yard", "military_olive", False),
            ("bhf_dp_4", "arch_militaer_baracke", "d_checkpoint_west", (92, 218), (12, 8), 90, "r_b54_zubringer", "military_yard", "military_olive", False),
            ("bhf_dp_5", "arch_bahn_schuppen", "d_rangier_nord", (222, 526), (10, 8), 90, "r_west_ladestrasse", "industrial_yard", "clinker_dark", False),
            ("bhf_dp_6", "arch_bahn_schuppen", "d_lokschuppen_sued", (272, 266), (10, 8), 90, "r_west_ladestrasse", "industrial_yard", "clinker_dark", False),
            ("bhf_dp_7", "arch_bahn_schuppen", "d_rangier_nord", (272, 344), (10, 8), 90, "r_west_ladestrasse", "industrial_yard", "clinker_dark", False),
            ("bhf_dp_8", "arch_garage_doppel", "d_gueter_ost", (536, 206), (10, 8), 90, "r_container_ring", "garage_annex", "clinker_slate", True),
            ("bhf_dp_9", "arch_container_bunker", "d_gueter_ost", (536, 276), (10, 6), 90, "r_container_ring", "industrial_yard", "industrial_rust", False),
            ("bhf_dp_10", "arch_bahn_schuppen", "d_rangier_nord", (496, 466), (10, 8), 0, "r_ost_ladestrasse", "industrial_yard", "clinker_dark", False),
        ]
        _append_dense_infill(code, data, extra_yards, extra_parcels)

    elif code == "sector_06":
        extra_yards = [
            # Labor Nord & Leitstand annexes
            ("ch_d_1", "arch_chemie_modul", "d_labor_nord", (250, 398), (12, 8), 0, "pz_labor_nord", "industrial_yard", "industrial_lab"),
            ("ch_d_2", "arch_trafo_bunker", "d_labor_nord", (212, 466), (10, 8), 0, "pz_labor_nord", "utility_kiosk", "concrete_panel"),
            ("ch_d_3", "arch_chemie_modul", "d_synthese_kern", (152, 356), (12, 8), 0, "pz_leitstand_hof", "industrial_yard", "concrete_panel"),
            ("ch_d_4", "arch_trafo_bunker", "d_synthese_kern", (152, 398), (10, 8), 0, "pz_leitstand_hof", "utility_kiosk", "concrete_panel"),
            # Reaktor-Kern & Gefahrstoff-Hof
            ("ch_d_5", "arch_werks_halle_klein", "d_synthese_kern", (296, 398), (12, 8), 0, "pz_reaktor_kern", "industrial_yard", "corrugated_industrial"),
            ("ch_d_6", "arch_trafo_bunker", "d_synthese_kern", (366, 398), (10, 8), 0, "pz_reaktor_kern", "utility_kiosk", "concrete_panel"),
            ("ch_d_7", "arch_container_bunker", "d_synthese_kern", (296, 324), (10, 6), 0, "pz_reaktor_kern", "industrial_yard", "industrial_rust"),
            ("ch_d_8", "arch_container_bunker", "d_synthese_kern", (366, 324), (10, 6), 0, "pz_reaktor_kern", "industrial_yard", "industrial_rust"),
            ("ch_d_9", "arch_trafo_bunker", "d_synthese_kern", (296, 268), (10, 8), 0, "pz_gefahrstoff_hof", "utility_kiosk", "concrete_panel"),
            ("ch_d_10", "arch_werks_halle_klein", "d_synthese_kern", (366, 268), (12, 8), 0, "pz_gefahrstoff_hof", "industrial_yard", "corrugated_industrial"),
            ("ch_d_11", "arch_container_bunker", "d_synthese_kern", (296, 212), (10, 6), 0, "pz_gefahrstoff_hof", "industrial_yard", "industrial_rust"),
            # Tanklager SW pump/control huts
            ("ch_d_12", "arch_trafo_bunker", "d_tanklager_sw", (152, 182), (10, 8), 0, "pz_tanklager_sw", "utility_kiosk", "concrete_panel"),
            ("ch_d_13", "arch_chemie_modul", "d_tanklager_sw", (222, 182), (12, 8), 0, "pz_tanklager_sw", "industrial_yard", "concrete_panel"),
            # Werksfeuerwehr & B54-Abfahrt
            ("ch_d_14", "arch_werks_halle_klein", "d_feuerwehr_ost", (416, 396), (12, 8), 0, "pz_feuerwehr_hof", "industrial_yard", "corrugated_industrial"),
            ("ch_d_15", "arch_container_bunker", "d_feuerwehr_ost", (492, 448), (10, 6), 90, "pz_feuerwehr_hof", "military_yard", "industrial_rust"),
            ("ch_d_16", "arch_trafo_bunker", "d_feuerwehr_ost", (492, 396), (10, 8), 0, "pz_feuerwehr_hof", "utility_kiosk", "concrete_panel"),
            ("ch_d_17", "arch_werks_halle_klein", "d_b54_werkstor", (446, 268), (12, 8), 0, "pz_b54_abfahrt_hof", "industrial_yard", "corrugated_industrial"),
            ("ch_d_18", "arch_container_bunker", "d_b54_werkstor", (412, 214), (10, 6), 0, "pz_b54_abfahrt_hof", "military_yard", "military_olive"),
        ]
        extra_parcels = [
            ("ch_dp_1", "arch_werks_halle_mittel", "d_tanklager_sw", (94, 198), (14, 10), 90, "r_west_ring", "industrial_yard", "corrugated_industrial", True),
            ("ch_dp_2", "arch_trafo_bunker", "d_tanklager_sw", (94, 274), (10, 8), 90, "r_west_ring", "utility_kiosk", "concrete_panel", False),
            ("ch_dp_3", "arch_chemie_modul", "d_labor_nord", (94, 456), (12, 8), 90, "r_west_ring", "industrial_yard", "industrial_lab", False),
            ("ch_dp_4", "arch_chemie_modul", "d_labor_nord", (156, 456), (12, 8), 0, "r_nordring_werk", "industrial_yard", "industrial_lab", False),
            ("ch_dp_5", "arch_trafo_bunker", "d_labor_nord", (298, 520), (10, 8), 0, "r_nordring_werk", "utility_kiosk", "concrete_panel", False),
            ("ch_dp_6", "arch_werks_halle_klein", "d_feuerwehr_ost", (396, 518), (12, 8), 0, "r_nordring_werk", "industrial_yard", "corrugated_industrial", True),
            ("ch_dp_7", "arch_container_bunker", "d_feuerwehr_ost", (488, 536), (10, 6), 0, "r_nordring_werk", "military_yard", "industrial_rust", False),
            ("ch_dp_8", "arch_garage_doppel", "d_b54_werkstor", (366, 152), (10, 8), 0, "r_ostring_werk", "garage_annex", "clinker_slate", True),
        ]
        _append_dense_infill(code, data, extra_yards, extra_parcels)


def _assign_sector_palettes_v4(code: str, data: dict) -> None:
    """Assigns rich sector-authentic Pipeline v4 material palettes (zero dead legacy paletteIds)."""
    sector_rotations = {
        "sector_02": [
            "altstadt_sandstone", "altstadt_fachwerk", "terracotta_slate",
            "altstadt_fachwerk_ochre", "paleochre_brown", "redbrick_anthracite",
        ],
        "sector_03": [
            "exposed_concrete", "corrugated_steel", "corrugated_bluegrey",
            "corrugated_rust", "timber_shed", "paleochre_brown",
        ],
        "sector_04": [
            "clinic_panels", "clinic_panels_warm", "exposed_concrete",
            "corrugated_steel", "corrugated_bluegrey", "dustyblue_anthracite",
            "terracotta_slate",
        ],
        "sector_05": [
            "exposed_concrete", "corrugated_steel", "corrugated_rust",
            "clinker_dark", "clinic_panels_warm", "military_olive",
        ],
        "sector_06": [
            "exposed_concrete", "corrugated_steel", "corrugated_bluegrey",
            "corrugated_rust", "clinic_panels", "clinker_dark",
        ],
    }
    res_rot_s03 = ["terracotta_slate", "paleochre_brown", "dustyblue_anthracite", "redbrick_anthracite", "clinker_dark"]
    res_rot_s04 = ["terracotta_slate", "dustyblue_anthracite", "paleochre_brown", "redbrick_anthracite", "clinic_panels_warm"]
    ind_rot = ["corrugated_steel", "corrugated_bluegrey", "corrugated_rust", "exposed_concrete"]
    rot = sector_rotations.get(code, [])
    if not rot:
        return
    for i, ab in enumerate(data.get("archetypeBuildings", [])):
        aid = ab["archetypeId"]
        if code == "sector_02":
            if aid in ("arch_garage_doppel",):
                ab["paletteId"] = "exposed_concrete"
            elif aid in ("arch_gartenhaus_schuppen",):
                ab["paletteId"] = "timber_shed"
            elif aid in ("arch_markt_pavillon",):
                ab["paletteId"] = "altstadt_fachwerk" if i % 2 == 0 else "altstadt_fachwerk_ochre"
            elif aid in ("arch_altstadt_buergerhaus", "arch_altstadt_buergerhaus_schmal", "arch_altstadt_eckhaus", "arch_altstadt_handwerker"):
                ab["paletteId"] = rot[i % len(rot)]
            else:
                ab["paletteId"] = (["terracotta_slate", "paleochre_brown", "redbrick_anthracite", "altstadt_sandstone"])[i % 4]
        elif code == "sector_03":
            if aid in ("arch_gartenhaus_schuppen", "arch_gewaechshaus_schuppen"):
                ab["paletteId"] = "timber_shed" if i % 4 != 3 else "paleochre_brown"
            elif aid in ("arch_pump_kiosk",):
                ab["paletteId"] = "exposed_concrete" if i % 3 != 2 else "corrugated_bluegrey"
            elif aid in ("arch_garage_doppel",):
                ab["paletteId"] = "corrugated_steel" if i % 2 == 0 else "exposed_concrete"
            else:
                ab["paletteId"] = res_rot_s03[i % len(res_rot_s03)]
        elif code == "sector_04":
            if aid in ("arch_klinik_nebenbau", "arch_klinik_nebenbau_kompakt", "arch_pfoertner_kiosk"):
                ab["paletteId"] = "clinic_panels" if i % 2 == 0 else "clinic_panels_warm"
            elif aid in ("arch_gewerbe_halle_klein",):
                ab["paletteId"] = "corrugated_steel" if i % 2 == 0 else "corrugated_bluegrey"
            elif aid in ("arch_garage_doppel",):
                ab["paletteId"] = "exposed_concrete"
            else:
                ab["paletteId"] = res_rot_s04[i % len(res_rot_s04)]
        elif code == "sector_05":
            if aid == "arch_militaer_baracke":
                ab["paletteId"] = "military_olive" if i % 3 != 2 else "clinic_panels_warm"
            elif aid == "arch_container_bunker":
                ab["paletteId"] = "corrugated_rust" if i % 2 == 0 else "corrugated_steel"
            elif aid == "arch_bahn_schuppen":
                ab["paletteId"] = "clinker_dark" if i % 2 == 0 else "exposed_concrete"
            elif aid == "arch_garage_doppel":
                ab["paletteId"] = "exposed_concrete"
            else:
                ab["paletteId"] = "timber_shed"
        elif code == "sector_06":
            if aid == "arch_chemie_modul":
                ab["paletteId"] = "clinic_panels" if i % 2 == 0 else "exposed_concrete"
            elif aid == "arch_trafo_bunker":
                ab["paletteId"] = "exposed_concrete" if i % 3 != 2 else "clinker_dark"
            elif aid in ("arch_werks_halle_klein", "arch_werks_halle_mittel"):
                ab["paletteId"] = ind_rot[i % 3]
            elif aid == "arch_container_bunker":
                ab["paletteId"] = "corrugated_rust" if i % 2 == 0 else "corrugated_bluegrey"
            else:
                ab["paletteId"] = "clinker_dark"


def _assign_archetype_refs_and_metadata(code: str, data: dict) -> None:
    """Assigns canonical 1:1 archetypeRef paths (reusing Map01 & Map05 shared JSONs) and Pipeline v4 metadata."""
    wdet = data.setdefault("worldDetails", {})
    wdet["pipelineVersion"] = 4
    wdet["zeroFakeFillers"] = True
    map01_prefix = "../sector_01_lindenstrasse/buildings/archetypes/"
    for ab in data.get("archetypeBuildings", []):
        aid = ab["archetypeId"]
        stem = aid[len("arch_"):] if aid.startswith("arch_") else aid
        fname = f"building_archetype_{stem}.json"
        if aid in _MAP01_REUSED:
            ab["archetypeRef"] = f"{map01_prefix}{fname}"
            ab["reuseFromMap01"] = True
        elif aid == "arch_container_bunker" and code == "sector_06":
            ab["archetypeRef"] = f"../sector_05_bahnhof/buildings/archetypes/{fname}"
            ab["reuseFromMap01"] = False
        else:
            ab["archetypeRef"] = f"buildings/archetypes/{fname}"
            ab["reuseFromMap01"] = False


def _snap_parcel_walkways_to_doors(world_dir: Path, data: dict) -> None:
    """
    Routes every parcel building's walkway directly from its frontRoadId outer sidewalk
    to the best street-facing D_EXT door threshold (dist == 0.000m, outward dot >= 0.90),
    using straight or L/U-shaped multi-point polylines that stay strictly outside own F0 tiles,
    other buildings, and own driveways (matching Map01 Issues #79 & #83).
    """
    roads_by_id = {r["id"]: r for r in data.get("roads", [])}
    pois = data.get("pois", [])
    archs = data.get("archetypeBuildings", [])
    all_fps = [
        (p["id"], float(p["center"][0]), float(p["center"][1]), float(p["footprintMeters"][0]) * 0.5, float(p["footprintMeters"][1]) * 0.5, float(p.get("rotationY", 0.0)))
        for p in pois
    ] + [
        (a["id"], float(a["center"][0]), float(a["center"][1]), float(a["footprintMeters"][0]) * 0.5, float(a["footprintMeters"][1]) * 0.5, float(a.get("rotationY", 0.0)))
        for a in archs
    ]
    arch_cache: dict[str, dict] = {}

    def _r2(pt: tuple[float, float]) -> list[float]:
        return [round(float(pt[0]), 2), round(float(pt[1]), 2)]

    def _path_ok(
        aid: str,
        pts: list[tuple[float, float]],
        own_rects: list,
        door: dict,
        drv: dict | None,
        wk_w: float,
    ) -> bool:
        if len(pts) < 2:
            return False
        # Verify outward approach at door
        ex, ez = pts[-1]
        ax, az = pts[-2]
        slen = math.hypot(ex - ax, ez - az)
        if slen < 0.25:
            return False
        d_dist = math.hypot(ex - door["pos"][0], ez - door["pos"][1])
        if d_dist > 0.10:
            return False
        dot = ((ax - ex) * door["norm"][0] + (az - ez) * door["norm"][1]) / slen
        if dot < 0.60:
            return False
        for si in range(len(pts) - 1):
            pa, pb = pts[si], pts[si + 1]
            if math.hypot(pb[0] - pa[0], pb[1] - pa[1]) < 0.10:
                return False
            for tcx, tcz, thw, thd, trot in own_rects:
                hit_in, l_in = vw._seg_clip_obb(pa, pb, tcx, tcz, thw, thd, trot, pad=-0.05)
                if hit_in and l_in > 0.04:
                    return False
                if si < len(pts) - 2:
                    hit_buf, l_buf = vw._seg_clip_obb(pa, pb, tcx, tcz, thw, thd, trot, pad=0.14)
                    if hit_buf and l_buf > 0.04:
                        return False
            for oid, bx, bz, bhw, bhd, brot in all_fps:
                if oid == aid:
                    continue
                hit_o, l_o = vw._seg_clip_obb(pa, pb, bx, bz, bhw, bhd, brot, pad=0.05)
                if hit_o and l_o > 0.04:
                    return False
        if isinstance(drv, dict) and drv.get("start") and drv.get("end"):
            da = (float(drv["start"][0]), float(drv["start"][1]))
            db = (float(drv["end"][0]), float(drv["end"][1]))
            dhw = float(drv.get("widthMeters", 3.2)) * 0.5
            whw = wk_w * 0.5
            for si in range(len(pts) - 1):
                if vw._segments_distance(da, db, pts[si], pts[si + 1]) < dhw + whw:
                    return False
        return True

    def _drv_ok(aid: str, drv: dict) -> bool:
        da = (float(drv["start"][0]), float(drv["start"][1]))
        db = (float(drv["end"][0]), float(drv["end"][1]))
        for oid, bx, bz, bhw, bhd, brot in all_fps:
            hit_d, l_d = vw._seg_clip_obb(da, db, bx, bz, bhw, bhd, brot, pad=0.0)
            if hit_d and l_d > 0.04:
                return False
        return True

    def _poly_len(pts: list[tuple[float, float]]) -> float:
        return sum(math.hypot(pts[i + 1][0] - pts[i][0], pts[i + 1][1] - pts[i][1]) for i in range(len(pts) - 1))

    for ab in archs:
        if ab.get("pavedZoneId") is not None:
            continue
        wk = ab.get("walkway")
        if not isinstance(wk, dict):
            continue
        arch_ref = ab.get("archetypeRef")
        frid = ab.get("frontRoadId")
        if not arch_ref or not frid or frid not in roads_by_id:
            continue
        arch_path = world_dir / arch_ref
        if not arch_path.exists():
            continue

        road = roads_by_id[frid]
        hw_r = float(road["widthMeters"]) * 0.5
        sw_r = _sidewalk_w(road["kind"])
        n_front = hw_r + sw_r
        cx, cz = float(ab["center"][0]), float(ab["center"][1])
        fw, fd = float(ab["footprintMeters"][0]), float(ab["footprintMeters"][1])
        rot = float(ab.get("rotationY", 0.0))
        _, qx, qz, tx, tz, nx, nz = _nearest_road_frame(cx, cz, road)

        # Compute building (t, n) extents relative to road frame
        rad = math.radians(rot)
        cr, sr = math.cos(rad), math.sin(rad)
        ux, uz = cr, -sr
        vx, vz = sr, cr
        t_vals, n_vals = [], []
        for sx, sz in ((-0.5, -0.5), (0.5, -0.5), (0.5, 0.5), (-0.5, 0.5)):
            px = cx + sx * fw * ux + sz * fd * vx
            pz = cz + sx * fw * uz + sz * fd * vz
            t_vals.append((px - qx) * tx + (pz - qz) * tz)
            n_vals.append((px - qx) * nx + (pz - qz) * nz)
        t_min_b, t_max_b = min(t_vals), max(t_vals)
        n_min_b, n_max_b = min(n_vals), max(n_vals)

        def _pt(tv: float, nv: float) -> tuple[float, float]:
            return (qx + tv * tx + nv * nx, qz + tv * tz + nv * nz)

        def _to_tn(pt: tuple[float, float]) -> tuple[float, float]:
            dx_, dz_ = pt[0] - qx, pt[1] - qz
            return (dx_ * tx + dz_ * tz, dx_ * nx + dz_ * nz)

        wk_w = float(wk.get("widthMeters", 1.5))
        orig_mx = bool(ab.get("mirrorX", False))
        orig_drv = ab.get("driveway")

        # Try keeping original mirrorX first, then flipped mirrorX if needed; also allow swapping driveway side
        best_solution = None
        for try_mx in (orig_mx, not orig_mx):
            ab["mirrorX"] = try_mx
            doors, tile_rects = vw._load_mirrored_building_f0(arch_path, ab, arch_cache)
            if not doors or not tile_rects:
                continue

            drv_candidates: list[dict | None] = [orig_drv]
            if isinstance(orig_drv, dict):
                # Also allow alternative side of front yard for driveway if original side blocks door walkway
                for alt_t in (t_min_b - 0.6, t_max_b + 0.6, t_min_b + 1.4, t_max_b - 1.4):
                    if n_min_b > hw_r + 1.2:
                        alt_drv = {
                            "start": _r2(_pt(alt_t, hw_r)),
                            "end": _r2(_pt(alt_t, n_min_b - 0.15)),
                            "widthMeters": float(orig_drv.get("widthMeters", 3.2)),
                        }
                        if _drv_ok(ab["id"], alt_drv):
                            drv_candidates.append(alt_drv)
                drv_candidates.append(None)

            for drv_idx, cand_drv in enumerate(drv_candidates):
                for door in doors:
                    dpos = door["pos"]
                    dnorm = door["norm"]
                    dt, dn = _to_tn(dpos)
                    nt_d = dnorm[0] * tx + dnorm[1] * tz
                    nn_d = dnorm[0] * nx + dnorm[1] * nz

                    # Preference: front-facing or primary door (lower score is better)
                    lbl_l = door["label"].lower()
                    is_garden = any(k in lbl_l for k in ("garten", "terrasse", "hinten", "hof"))
                    pref_pen = (0.0 if nn_d < -0.5 else (3.0 if abs(nn_d) <= 0.5 else 10.0)) + (4.0 if is_garden else 0.0)
                    drv_pen = 0.0 if drv_idx == 0 else (2.0 if cand_drv is not None else 25.0)
                    mx_pen = 0.0 if try_mx == orig_mx else 1.5

                    cands: list[list[tuple[float, float]]] = []
                    # 1) Direct straight walkway from sidewalk to front-facing door
                    if nn_d < -0.5 and dn > n_front + 0.35:
                        cands.append([_pt(dt, n_front), dpos])
                    # 2) L-shaped walkway: sidewalk -> (p_out_t, n_front) -> p_out -> door
                    for off in (1.1, 1.5, 2.0, 0.8):
                        p_out = (dpos[0] + dnorm[0] * off, dpos[1] + dnorm[1] * off)
                        ot, on = _to_tn(p_out)
                        if on > n_front + 0.25:
                            cands.append([_pt(ot, n_front), p_out, dpos])
                        # Also try routing via front corridor just outside sidewalk
                        n_mid = max(n_front + 0.5, min(n_min_b - 0.9, n_front + 1.2))
                        if n_min_b - n_front > 1.2:
                            cands.append([_pt(ot, n_front), _pt(ot, n_mid), p_out, dpos])
                        # Side-bypass U/L route for back-facing doors
                        for side_t in (t_min_b - 1.35, t_max_b + 1.35):
                            cands.append([_pt(side_t, n_front), _pt(side_t, on), p_out, dpos])

                    for raw_pts in cands:
                        # Clean near-duplicate consecutive vertices while keeping exact door endpoint
                        clean_pts = [raw_pts[0]]
                        for p_ in raw_pts[1:-1]:
                            if math.hypot(p_[0] - clean_pts[-1][0], p_[1] - clean_pts[-1][1]) >= 0.20:
                                clean_pts.append(p_)
                        if math.hypot(raw_pts[-1][0] - clean_pts[-1][0], raw_pts[-1][1] - clean_pts[-1][1]) >= 0.20:
                            clean_pts.append(raw_pts[-1])
                        if not _path_ok(ab["id"], clean_pts, tile_rects, door, cand_drv, wk_w):
                            continue
                        score = pref_pen + drv_pen + mx_pen + _poly_len(clean_pts) * 0.25 + (len(clean_pts) - 2) * 0.6
                        if best_solution is None or score < best_solution[0]:
                            best_solution = (score, try_mx, cand_drv, clean_pts)

        if best_solution is not None:
            _, best_mx, best_drv, best_pts = best_solution
            ab["mirrorX"] = best_mx
            if best_drv is None:
                ab.pop("driveway", None)
            else:
                ab["driveway"] = best_drv
            pts_json = [_r2(p_) for p_ in best_pts]
            # Snap start vertex cleanly onto actual nearest frontRoadId outer sidewalk (handles curved bends like kl_d_w3!)
            fpts = road["points"]
            sx0, sz0 = pts_json[0]
            best_sw = None
            for fi in range(len(fpts) - 1):
                ax_, az_ = float(fpts[fi][0]), float(fpts[fi][1])
                bx_, bz_ = float(fpts[fi + 1][0]), float(fpts[fi + 1][1])
                dd, qx_, qz_, _, _ = _pt_to_seg_proj(sx0, sz0, ax_, az_, bx_, bz_)
                if best_sw is None or dd < best_sw[0]:
                    vx_, vz_ = sx0 - qx_, sz0 - qz_
                    vn = math.hypot(vx_, vz_)
                    if vn > 1e-6:
                        best_sw = (dd, qx_ + (vx_ / vn) * n_front, qz_ + (vz_ / vn) * n_front)
            if best_sw is not None and abs(best_sw[0] - n_front) > 0.25:
                pts_json[0] = [round(best_sw[1], 2), round(best_sw[2], 2)]
            ab["walkway"] = {
                "start": pts_json[0],
                "end": pts_json[-1],
                "points": pts_json,
                "widthMeters": wk_w,
            }
        else:
            ab["mirrorX"] = orig_mx
            ab.pop("walkway", None)


def main() -> int:
    sectors = [
        ("sector_02", MAPS_ROOT / "sector_02_altstadt", build_sector_02),
        ("sector_03", MAPS_ROOT / "sector_03_klaerwerk", build_sector_03),
        ("sector_04", MAPS_ROOT / "sector_04_klinik", build_sector_04),
        ("sector_05", MAPS_ROOT / "sector_05_bahnhof", build_sector_05),
        ("sector_06", MAPS_ROOT / "sector_06_chemiepark", build_sector_06),
    ]
    only = set(sys.argv[1:])
    all_ok = True
    for code, out_dir, builder in sectors:
        if only and code not in only:
            continue
        out_dir.mkdir(parents=True, exist_ok=True)
        world_path = out_dir / "world_master.json"
        data = builder()
        _densify_sector(code, data)
        _assign_sector_palettes_v4(code, data)
        _assign_archetype_refs_and_metadata(code, data)
        _snap_parcel_walkways_to_doors(out_dir, data)
        world_path.write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

        gt.generate_terrain(world_path)
        res = vw.validate_world(world_path, check_terrain=True)
        if not res["passed"] or res["warnings"]:
            all_ok = False
            print(f"[ERROR] {code} failed or had warnings: errors={len(res['errors'])}, warnings={len(res['warnings'])}")

        preview_path = REPO_ROOT / "Docs" / "Art" / "WorldGenPreviews" / out_dir.name / f"{code}_coordinate_map_v4.png"
        preview_path.parent.mkdir(parents=True, exist_ok=True)
        rp.render_world_map(world_path, preview_path)

    return 0 if all_ok else 1


if __name__ == "__main__":
    sys.exit(main())
