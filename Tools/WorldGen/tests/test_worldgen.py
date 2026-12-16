"""
Automated unit & integration tests for ZSE WorldGen tools:
  - schemas/world_master.schema.json & building.schema.json
  - generate_terrain.py (determinism, 16-bit size, flat-pad flatness, splatmap sum == 255)
  - validate_world.py (valid pass + failure detection for overlaps, proximity, connectivity, slopes)
  - render_previews.py (macro world map + building floorplan)
  - validate_floorplan.py (pilot building regression check)

Usage:
  python -m unittest Tools/WorldGen/tests/test_worldgen.py -v
"""

import copy
import json
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

WORLDGEN_DIR = Path(__file__).resolve().parents[1]
REPO_ROOT = WORLDGEN_DIR.parents[1]
sys.path.insert(0, str(WORLDGEN_DIR))

import generate_terrain as gt
import validate_world as vw
import validate_floorplan as vf
import render_previews as rp


def _sample_world() -> dict:
    return {
        "schemaVersion": "1.0",
        "sectorId": "test_sector",
        "sceneName": "Map_Test",
        "displayName": "Test-Vorstadt",
        "subtitle": "Synthetischer Test-Sektor",
        "tier": "suburb_entry",
        "worldSizeMeters": 600.0,
        "seed": 424242,
        "balancing": {
            "raidDurationSeconds": 1500,
            "infectionTimerSeconds": 420.0,
            "noiseScaleMultiplier": 1.35,
            "poiActiveRadiusMeters": 135.0,
            "hordeSpawnConfig": {
                "enabled": True,
                "minIntervalSeconds": 240,
                "maxIntervalSeconds": 420,
                "minSize": 4,
                "maxSize": 7,
                "walkerRatio": 0.7,
            },
        },
        "terrain": {
            "heightmapResolution": 513,
            "maxElevationMeters": 16.0,
            "baseElevationMeters": 4.5,
            "hillAmplitudeMeters": 2.0,
            "noiseScaleMeters": 180.0,
            "flatPadBufferMeters": 2.5,
            "flatPadBlendMeters": 8.0,
        },
        "districts": [
            {"id": "d_west", "name": "West", "theme": "suburb", "center": [150, 300], "radiusMeters": 110},
            {"id": "d_center", "name": "Mitte", "theme": "commerce", "center": [300, 300], "radiusMeters": 110},
            {"id": "d_east", "name": "Ost", "theme": "industrial", "center": [460, 300], "radiusMeters": 110},
            {"id": "d_north", "name": "Nord", "theme": "park", "center": [300, 480], "radiusMeters": 100},
        ],
        "roads": [
            {"id": "r_main", "name": "Hauptstraße", "kind": "main_road", "widthMeters": 10.0, "surface": "asphalt", "points": [[40, 300], [300, 300], [560, 300]]},
            {"id": "r_ns", "name": "Nord-Süd", "kind": "side_street", "widthMeters": 8.0, "surface": "asphalt", "points": [[300, 50], [300, 300], [300, 550]]},
            {"id": "r_ring", "name": "Nordweg", "kind": "footpath", "widthMeters": 4.0, "surface": "gravel", "points": [[120, 300], [120, 480], [300, 480], [480, 480], [480, 300]]},
        ],
        "pois": [
            {"id": "p_med1", "name": "Apotheke", "tier": "main", "districtId": "d_center", "center": [260, 330], "footprintMeters": [14, 14], "rotationY": 0, "lootFocus": "Medizin", "antidoteEligible": True, "walkableInterior": True, "floorsPlanned": 2, "enemyBudget": {"min": 2, "max": 4, "walkerWeight": 0.7, "runnerWeight": 0.3}},
            {"id": "p_med2", "name": "Praxis", "tier": "main", "districtId": "d_east", "center": [450, 330], "footprintMeters": [16, 14], "rotationY": 90, "lootFocus": "Medizin", "antidoteEligible": True, "walkableInterior": True, "floorsPlanned": 2, "enemyBudget": {"min": 2, "max": 5, "walkerWeight": 0.65, "runnerWeight": 0.35}},
            {"id": "p_main3", "name": "Werkstatt", "tier": "main", "districtId": "d_north", "center": [330, 460], "footprintMeters": [18, 12], "rotationY": 0, "lootFocus": "Teile", "antidoteEligible": False, "walkableInterior": True, "floorsPlanned": 1, "enemyBudget": {"min": 2, "max": 4, "walkerWeight": 0.7, "runnerWeight": 0.3}},
            {"id": "p_sec1", "name": "Haus A", "tier": "secondary", "districtId": "d_west", "center": [150, 330], "footprintMeters": [10, 10], "rotationY": 0, "lootFocus": "Vorräte", "antidoteEligible": False, "walkableInterior": True, "floorsPlanned": 1, "enemyBudget": {"min": 1, "max": 2, "walkerWeight": 0.8, "runnerWeight": 0.2}},
            {"id": "p_sec2", "name": "Haus B", "tier": "secondary", "districtId": "d_west", "center": [150, 455], "footprintMeters": [10, 10], "rotationY": 0, "lootFocus": "Vorräte", "antidoteEligible": False, "walkableInterior": True, "floorsPlanned": 1, "enemyBudget": {"min": 1, "max": 2, "walkerWeight": 0.8, "runnerWeight": 0.2}},
            {"id": "p_sec3", "name": "Garage", "tier": "secondary", "districtId": "d_east", "center": [450, 455], "footprintMeters": [12, 8], "rotationY": 0, "lootFocus": "Werkzeug", "antidoteEligible": False, "walkableInterior": True, "floorsPlanned": 1, "enemyBudget": {"min": 1, "max": 2, "walkerWeight": 0.7, "runnerWeight": 0.3}},
            {"id": "p_sec4", "name": "Kiosk", "tier": "secondary", "districtId": "d_center", "center": [275, 160], "footprintMeters": [8, 8], "rotationY": 0, "lootFocus": "Konserven", "antidoteEligible": False, "walkableInterior": False, "floorsPlanned": 0, "enemyBudget": {"min": 0, "max": 2, "walkerWeight": 0.8, "runnerWeight": 0.2}},
        ],
        "playerSpawns": [
            {"id": "sp_w", "name": "West-Zufahrt", "position": [60, 300], "facingDegrees": 90, "districtId": "d_west"},
            {"id": "sp_s", "name": "Süd-Zufahrt", "position": [300, 75], "facingDegrees": 0, "districtId": "d_center"},
            {"id": "sp_sw", "name": "Nordwest-Pfad", "position": [120, 410], "facingDegrees": 135, "districtId": "d_west"},
        ],
        "exfils": [
            {"id": "ex_q_n", "name": "Nord-Tor", "kind": "quiet_edge", "position": [300, 540], "radiusMeters": 4.0, "countdownSeconds": 8.0, "alarmNoiseRadiusMeters": 0.0},
            {"id": "ex_q_e", "name": "Ost-Brücke", "kind": "quiet_edge", "position": [545, 300], "radiusMeters": 4.0, "countdownSeconds": 8.0, "alarmNoiseRadiusMeters": 0.0},
            {"id": "ex_l_c", "name": "Kreuzung-Alarm", "kind": "loud_early", "position": [315, 290], "radiusMeters": 4.0, "countdownSeconds": 10.0, "alarmNoiseRadiusMeters": 55.0},
        ],
    }


class TestWorldGenPipeline(unittest.TestCase):
    def test_schemas_are_valid_json(self):
        for name in ("world_master.schema.json", "building.schema.json"):
            p = WORLDGEN_DIR / "schemas" / name
            self.assertTrue(p.exists(), f"Missing schema: {p}")
            data = json.loads(p.read_text(encoding="utf-8"))
            self.assertIn("$schema", data)
            self.assertIn("required", data)

    def test_terrain_generation_is_deterministic_and_flat_pads_exact(self):
        with tempfile.TemporaryDirectory() as tmp:
            p = Path(tmp) / "world_master.json"
            p.write_text(json.dumps(_sample_world()), encoding="utf-8")

            meta1 = gt.generate_terrain(p)
            raw1 = (Path(tmp) / "terrain_heightmap.raw").read_bytes()
            splat1 = (Path(tmp) / "terrain_splatmap.png").read_bytes()

            meta2 = gt.generate_terrain(p)
            raw2 = (Path(tmp) / "terrain_heightmap.raw").read_bytes()
            splat2 = (Path(tmp) / "terrain_splatmap.png").read_bytes()

            self.assertEqual(raw1, raw2, "Heightmap must be bit-identical for same seed")
            self.assertEqual(splat1, splat2, "Splatmap must be bit-identical for same seed")
            self.assertEqual(len(raw1), 513 * 513 * 2)
            self.assertEqual(meta1["maxTerrainSlopeDegrees"], meta2["maxTerrainSlopeDegrees"])

            # Verify RGBA splatmap sums strictly to 255 everywhere
            arr = np.asarray(Image.open(Path(tmp) / "terrain_splatmap.png").convert("RGBA"), dtype=np.int32)
            self.assertEqual(arr.shape, (513, 513, 4))
            sums = arr.sum(axis=-1)
            self.assertTrue(np.all(sums == 255), f"Splatmap sum mismatch: min={sums.min()} max={sums.max()}")

            # Full validation including heightmap flat pads & slopes must pass
            res = vw.validate_world(p, check_terrain=True)
            self.assertTrue(res["passed"], f"Validation failed: {res['errors']}")
            self.assertLessEqual(res["stats"]["terrain"]["maxPoiPadDeltaMeters"], 0.01)
            self.assertLess(res["stats"]["terrain"]["maxRoadSlopeDeg"], 32.0)

            # Preview renderer must produce PNG without error
            preview_out = Path(tmp) / "world_preview.png"
            rp.render_world_map(p, preview_out)
            self.assertTrue(preview_out.exists() and preview_out.stat().st_size > 10000)

    def test_validator_catches_poi_overlap(self):
        with tempfile.TemporaryDirectory() as tmp:
            w = _sample_world()
            # Move p_sec1 directly on top of p_med1
            w["pois"][3]["center"] = [262, 332]
            p = Path(tmp) / "world_master.json"
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("Flat-Pad-Kollision" in e for e in res["errors"]))

    def test_validator_catches_spawn_too_close_to_exfil(self):
        with tempfile.TemporaryDirectory() as tmp:
            w = _sample_world()
            w["playerSpawns"][0]["position"] = [510, 300]  # 35m from quiet exfil at [545, 300]
            p = Path(tmp) / "world_master.json"
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("Exfil" in e for e in res["errors"]))

    def test_validator_catches_disconnected_roads(self):
        with tempfile.TemporaryDirectory() as tmp:
            w = _sample_world()
            w["roads"].append({
                "id": "r_island", "name": "Inselweg", "kind": "footpath",
                "widthMeters": 3.0, "surface": "gravel", "points": [[40, 40], [90, 40]]
            })
            p = Path(tmp) / "world_master.json"
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("zusammenhängend" in e for e in res["errors"]))

    def test_pilot_floorplan_regression(self):
        pilot = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "pilot_linden_apotheke" / "building_linden_apotheke.json"
        self.assertTrue(pilot.exists())
        self.assertEqual(vf.validate_building(pilot), 0)

    def test_floorplan_validator_rejects_loot_anchor_in_door_clearance_zone(self):
        pilot = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "pilot_linden_apotheke" / "building_linden_apotheke.json"
        bdata = json.loads(pilot.read_text(encoding="utf-8"))
        # Place a loot anchor directly inside an interior doorway cell (2,2) -> E
        bdata["floors"][0]["anchors"].append({"x": 2, "z": 2, "kind": "LOOT_SUPPLY", "label": "BlockedDoorLoot"})
        with tempfile.TemporaryDirectory() as tmp:
            bad_path = Path(tmp) / "bad_building.json"
            bad_path.write_text(json.dumps(bdata), encoding="utf-8")
            self.assertNotEqual(vf.validate_building(bad_path), 0, "Validator must reject loot anchors inside DoorClearanceZone (BUG-028)")

    def test_real_sector_01_and_02_worlds_pass_validation(self):
        for sector_id in ("sector_01_lindenstrasse", "sector_02_altstadt"):
            world_json = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / sector_id / "world_master.json"
            self.assertTrue(world_json.exists(), f"Missing {world_json}")
            res = vw.validate_world(world_json, check_terrain=True)
            self.assertTrue(res["passed"], f"{sector_id} failed validation: {res['errors']}")
            self.assertEqual(res["warnings"], [], f"{sector_id} unexpected warnings: {res['warnings']}")
            self.assertLessEqual(res["stats"]["terrain"]["maxPoiPadDeltaMeters"], 0.01)
            self.assertLess(res["stats"]["terrain"]["maxRoadSlopeDeg"], 32.0)
            self.assertGreaterEqual(res["stats"]["terrain"]["reliefSpanMeters"], 14.0, f"{sector_id} terrain must have real v2 hill relief")

    def test_v2_perimeter_hills_and_min_relief_validator(self):
        with tempfile.TemporaryDirectory() as tmp:
            w = _sample_world()
            w["terrain"]["maxElevationMeters"] = 32.0
            w["terrain"]["baseElevationMeters"] = 9.0
            w["terrain"]["hillAmplitudeMeters"] = 4.2
            w["terrain"]["perimeterHills"] = {"enabled": True, "bandWidthMeters": 55.0, "heightMeters": 8.0, "roughness": 0.4}
            w["worldDetails"] = {"minReliefMeters": 10.0}
            p = Path(tmp) / "world_master.json"
            p.write_text(json.dumps(w), encoding="utf-8")

            gt.generate_terrain(p)
            res = vw.validate_world(p, check_terrain=True)
            self.assertTrue(res["passed"], f"v2 hilly world failed: {res['errors']}")
            self.assertGreaterEqual(res["stats"]["terrain"]["reliefSpanMeters"], 10.0)

            # Raising minReliefMeters beyond actual relief must be caught
            w["worldDetails"]["minReliefMeters"] = 35.0
            p.write_text(json.dumps(w), encoding="utf-8")
            res_fail = vw.validate_world(p, check_terrain=True)
            self.assertFalse(res_fail["passed"])
            self.assertTrue(any("minReliefMeters" in e for e in res_fail["errors"]))

    def test_all_sector_01_and_02_floorplans_pass_validation_and_match_world(self):
        checked = 0
        for sector_id in ("sector_01_lindenstrasse", "sector_02_altstadt"):
            sdir = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / sector_id
            world = json.loads((sdir / "world_master.json").read_text(encoding="utf-8"))
            for poi in world["pois"]:
                bpath = sdir / poi["buildingRef"]
                self.assertTrue(bpath.exists(), f"Missing floorplan {bpath}")
                self.assertEqual(vf.validate_building(bpath), 0, f"Floorplan failed: {bpath}")
                bdata = json.loads(bpath.read_text(encoding="utf-8"))
                self.assertAlmostEqual(bdata["gridWidth"] * bdata["gridCellSizeMeters"], poi["footprintMeters"][0], places=3)
                self.assertAlmostEqual(bdata["gridDepth"] * bdata["gridCellSizeMeters"], poi["footprintMeters"][1], places=3)
                self.assertAlmostEqual(bdata["worldPlacement"]["centerX"], poi["center"][0], places=3)
                self.assertAlmostEqual(bdata["worldPlacement"]["centerZ"], poi["center"][1], places=3)
                checked += 1
        self.assertEqual(checked, 20)


if __name__ == "__main__":
    unittest.main()
