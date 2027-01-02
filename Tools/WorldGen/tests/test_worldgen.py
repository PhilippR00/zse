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

import ast
import copy
import json
import os
import sys
import tempfile
import unittest
from collections import defaultdict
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
            self.assertLessEqual(res["stats"]["terrain"]["maxRoadCrossSlopeDeg"], 3.0)
            self.assertLessEqual(res["stats"]["terrain"]["maxPavedZoneSlopeDeg"], 12.0)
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
                total_loot_anchors = sum(len(fl.get("anchors", [])) for fl in bdata["floors"])
                self.assertTrue(2 <= total_loot_anchors <= 4, f"{bpath.name}: expected 2..4 loot anchors, got {total_loot_anchors}")
                checked += 1
        self.assertEqual(checked, 20)
        pilot = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "pilot_linden_apotheke" / "building_linden_apotheke.json"
        pilot_data = json.loads(pilot.read_text(encoding="utf-8"))
        pilot_loot_anchors = sum(len(fl.get("anchors", [])) for fl in pilot_data["floors"])
        self.assertTrue(2 <= pilot_loot_anchors <= 4, f"{pilot.name}: expected 2..4 loot anchors, got {pilot_loot_anchors}")

    def test_blender_builders_have_single_fbx_owner(self):
        """Enforces the strict Single-Owner rule for all Blender scripts under Tools/Blender/.

        Fails immediately if:
          1. Any superseded legacy builder file reappears in Tools/Blender/.
          2. Any two active Blender scripts export the same *.fbx filename.
          3. Any active Blender script exports a forbidden superseded legacy FBX
             (v1/v2 buildings, v1/v2 vehicles, old Sprint-2 vegetation/props).
          4. Any protected v3 asset or refactored prop group loses its sole owner.
          5. Any Blender script imports a deleted legacy builder module.
        """
        blender_dir = REPO_ROOT / "Tools" / "Blender"
        self.assertTrue(blender_dir.exists(), f"Missing {blender_dir}")

        forbidden_builder_files = {
            "build_worldgen_v2_assets.py",
            "build_suburb_environment.py",
            "build_streetscape_details.py",
            "build_streetscape_details_v3.py",
            "build_interior_props_v3.py",
            "build_vehicles_v3.py",
            "build_characters_and_weapons.py",
            "build_milestone36_assets.py",
            "build_fp_weapons.py",
            "build_suburb_buildings_v3.py",
            "char_phase2b_builders.py",
            "char_v2_zombies.py",
            "char_v2_raiders.py",
            "char_v2_pipeline.py",
            "char_skin_baker.py",
        }
        forbidden_legacy_fbx_exports = {
            "Env_Rowhouse_West.fbx",
            "Env_Pharmacy_East.fbx",
            "Env_Garage_NW.fbx",
            "Env_House_SE.fbx",
            "Env_BackdropHouse.fbx",
            "Env_StreetMarkings.fbx",
            "Prop_AbandonedCar.fbx",
            "Prop_Car_Sedan_Silver.fbx",
            "Prop_Car_Wagon_Olive.fbx",
            "Prop_Van_Delivery_White.fbx",
            "Prop_AutumnTree_Oak.fbx",
            "Prop_AutumnTree_Pine.fbx",
            "Prop_HedgeWall.fbx",
            "Prop_PerimeterWall_10m.fbx",
            "Prop_GarbageBin_DE.fbx",
            "Prop_StreetSign_DE.fbx",
            "Prop_Bollard_DE.fbx",
            "WP_Carbine556_Hero.fbx",
            "WP_Carbine556_World.fbx",
            "WP_FireAxe_Hero.fbx",
            "WP_FireAxe_World.fbx",
            "WP_Pistol9mm_Hero.fbx",
            "WP_Pistol9mm_World.fbx",
            "WP_Smg9mm_Hero.fbx",
            "WP_Smg9mm_World.fbx",
            "WP_Shotgun12g_Hero.fbx",
            "WP_Shotgun12g_World.fbx",
            "WP_CombatKnife_Hero.fbx",
            "WP_CombatKnife_World.fbx",
            "WP_Crowbar_Hero.fbx",
            "WP_Crowbar_World.fbx",
            "Landmark_MarktApotheke_Canopy.fbx",
            "Landmark_Grundschule_Portal.fbx",
            "Landmark_Turnhalle_Banner.fbx",
            "Landmark_Rathaus_Gable.fbx",
            # Phase 6: 37 superseded legacy POI overlay FBXs replaced by 60 bespoke POI_V6_S0X_*.fbx assets
            # build_hero_landmarks_sectors.py (4)
            "Landmark_Nahkauf_Canopy.fbx",
            "Landmark_Arztpraxis_Canopy.fbx",
            "Landmark_Werkstatt_Gantry.fbx",
            "Landmark_Checkpoint_Arch.fbx",
            # build_sector02_altstadt_kit.py (6)
            "Landmark_Rathaus_SteepGableClock.fbx",
            "Landmark_Grundschule_PortalClock.fbx",
            "Landmark_Turnhalle_RedCrossTriage.fbx",
            "Landmark_MarktApotheke_HistoricSign.fbx",
            "Landmark_Kirche_BellTower.fbx",
            "Landmark_Nordtor_StoneArch.fbx",
            # build_sector03_klaerwerk_kit.py (7)
            "Landmark_Klaerwerk_ControlFacade.fbx",
            "Landmark_Pumpwerk_PipeManifold.fbx",
            "Landmark_Schleuse_ControlBridge.fbx",
            "Landmark_Vereinsheim_PorchSign.fbx",
            "Landmark_Gaertnerei_GlassRoof.fbx",
            "Landmark_Bootshaus_Pier.fbx",
            "Landmark_Sperrlinie_Watchtower.fbx",
            # build_sector04_klinik_kit.py (7)
            "Landmark_Klinik_MainEmergencyCanopy.fbx",
            "Landmark_Klinik_SkybridgeNorth.fbx",
            "Landmark_Klinik_BiohazardWing.fbx",
            "Landmark_Gewerbe_LoadingDock.fbx",
            "Landmark_RTW_GarageDoors.fbx",
            "Landmark_Klinik_ChimneyStack.fbx",
            "Landmark_Spedition_TruckBay.fbx",
            # build_sector05_bahnhof_kit.py (6)
            "Landmark_Checkpoint_WatchtowerGate.fbx",
            "Landmark_Bahnhof_CranesAndBay.fbx",
            "Landmark_Stellwerk_GlassTower.fbx",
            "Landmark_Lazarett_MilitaryTent.fbx",
            "Landmark_Lokschuppen_ArchDoors.fbx",
            "Landmark_Container_Gantry.fbx",
            # build_sector06_chemiepark_kit.py (7)
            "Landmark_Labor_BiohazardRoofVents.fbx",
            "Landmark_Reaktor_PipeStacks.fbx",
            "Landmark_Leitstand_ControlGlass.fbx",
            "Landmark_Feuerwehr_RedTruckBays.fbx",
            "Landmark_Tank_ManifoldBay.fbx",
            "Landmark_Werkstor_SecurityCanopy.fbx",
            "Landmark_Kuehlwerk_CoolingFans.fbx",
            "Char_Zombie_Walker.fbx",
            "Char_Zombie_Runner.fbx",
        }
        forbidden_imports = {Path(f).stem for f in forbidden_builder_files}

        def extract_exported_fbxs(py_path: Path) -> set[str]:
            src = py_path.read_text(encoding="utf-8")
            tree = ast.parse(src, filename=str(py_path))

            # Verify no script imports a deleted legacy builder
            for node in ast.walk(tree):
                if isinstance(node, ast.Import):
                    for alias in node.names:
                        self.assertNotIn(
                            alias.name,
                            forbidden_imports,
                            f"{py_path.name} imports forbidden legacy builder '{alias.name}'",
                        )
                elif isinstance(node, ast.ImportFrom) and node.module:
                    self.assertNotIn(
                        node.module,
                        forbidden_imports,
                        f"{py_path.name} imports from forbidden legacy builder '{node.module}'",
                    )

            # Collect docstring AST nodes AND read-only lookdev preview functions (which only import FBXs to render
            # showcase contact sheets; assert they never call export_scene.fbx!)
            skip_nodes = set()
            for node in ast.walk(tree):
                for attr in ("body", "orelse", "finalbody"):
                    lst = getattr(node, attr, None)
                    if (
                        isinstance(lst, list)
                        and lst
                        and isinstance(lst[0], ast.Expr)
                        and isinstance(lst[0].value, ast.Constant)
                        and isinstance(lst[0].value.value, str)
                    ):
                        skip_nodes.add(lst[0].value)
                if isinstance(node, ast.FunctionDef) and "lookdev" in node.name.lower():
                    for sub in ast.walk(node):
                        if isinstance(sub, ast.Attribute) and sub.attr == "fbx" and isinstance(sub.value, ast.Attribute) and sub.value.attr == "export_scene":
                            self.fail(f"{py_path.name}:{node.name} is a lookdev function and must not call export_scene.fbx")
                        skip_nodes.add(sub)

            found: set[str] = set()

            # 1) Direct executable string literals ending with .fbx
            for node in ast.walk(tree):
                if node in skip_nodes:
                    continue
                if isinstance(node, ast.Constant) and isinstance(node.value, str):
                    val = node.value.strip()
                    if val.lower().endswith(".fbx"):
                        base = os.path.basename(val)
                        # Skip pure f-string suffix fragments like ".fbx" or "_2m.fbx"
                        if base.lower() != ".fbx" and not base.startswith("_"):
                            found.add(base)

            # 2) Dynamic export helpers that append ".fbx" internally
            helper_names = {
                "export_building",
                "export_vehicle",
                "finalize_vehicle_object",
                "export_prop",
                "_export_prop",
                "_ground_and_export",
                "_ground_center_and_export",
                "_build_bed_common",
                "export_furniture",
                "build_traffic_sign",
                "build_groundcover_clump",
                "build_autumn_tree",
                "export_poi_v6_fbx",
            }
            asset_prefixes = ("Env_", "Prop_", "Mod_", "Landmark_", "Char_", "WP_", "Item_", "POI_V6_")

            def _record_asset_str(val: str) -> None:
                if val.startswith(asset_prefixes):
                    found.add(val if val.lower().endswith(".fbx") else f"{val}.fbx")

            for node in ast.walk(tree):
                if node in skip_nodes:
                    continue
                if isinstance(node, ast.Constant) and isinstance(node.value, str) and node.value.startswith(("Prop_Veh_", "Char_Crew_")):
                    _record_asset_str(node.value)
                if not isinstance(node, ast.Call):
                    continue
                fname = (
                    node.func.id
                    if isinstance(node.func, ast.Name)
                    else (node.func.attr if isinstance(node.func, ast.Attribute) else "")
                )
                if fname in helper_names:
                    for arg in node.args:
                        if isinstance(arg, ast.Constant) and isinstance(arg.value, str):
                            _record_asset_str(arg.value)
                        elif isinstance(arg, ast.IfExp):
                            for branch in (arg.body, arg.orelse):
                                if isinstance(branch, ast.Constant) and isinstance(branch.value, str):
                                    _record_asset_str(branch.value)
                elif fname == "build_exterior_wall_set" and len(node.args) >= 2:
                    if isinstance(node.args[1], ast.Constant) and isinstance(node.args[1].value, str):
                        v = node.args[1].value
                        for tmpl in (
                            f"Mod_Wall_Ext_{v}_2m.fbx",
                            f"Mod_Wall_Ext_Door_{v}_2m.fbx",
                            f"Mod_Wall_Ext_Window_{v}_2m.fbx",
                            f"Mod_Wall_Ext_WindowBroken_{v}_2m.fbx",
                            f"Mod_Wall_Ext_WindowBoarded_{v}_2m.fbx",
                            f"Mod_CornerPillar_{v}.fbx",
                        ):
                            found.add(tmpl)
                elif fname == "build_shop_window" and len(node.args) >= 2:
                    if isinstance(node.args[1], ast.Constant) and isinstance(node.args[1].value, str):
                        found.add(f"Mod_Wall_Ext_ShopWindow_{node.args[1].value}_2m.fbx")

            return found

        py_files = sorted(blender_dir.glob("*.py"))
        self.assertGreater(len(py_files), 8, "Expected active Blender builder scripts under Tools/Blender/")

        present_names = {p.name for p in py_files}
        reappeared = sorted(present_names & forbidden_builder_files)
        self.assertEqual(
            reappeared,
            [],
            f"Forbidden superseded legacy Blender builder(s) present in Tools/Blender/: {reappeared}",
        )

        fbx_owners: dict[str, list[str]] = defaultdict(list)
        script_exports: dict[str, set[str]] = {}
        legacy_violations: list[str] = []

        for py_path in py_files:
            exports = extract_exported_fbxs(py_path)
            script_exports[py_path.name] = exports
            for fbx in sorted(exports):
                fbx_owners[fbx.lower()].append(f"{py_path.name}:{fbx}")
                if fbx in forbidden_legacy_fbx_exports:
                    legacy_violations.append(f"{py_path.name} -> {fbx}")

        self.assertEqual(
            legacy_violations,
            [],
            f"Forbidden legacy FBX export(s) detected in Tools/Blender/: {legacy_violations}",
        )

        duplicates = {k: v for k, v in sorted(fbx_owners.items()) if len(v) > 1}
        self.assertEqual(
            duplicates,
            {},
            f"Single-Owner violation! Multiple Blender builders export the same FBX: {duplicates}",
        )

        # Shared pure helper modules must export 0 FBXs
        self.assertEqual(script_exports.get("blender_common.py"), set())
        self.assertEqual(script_exports.get("char_v3_core.py"), set())
        self.assertEqual(script_exports.get("char_v3_baker.py"), set())
        self.assertEqual(script_exports.get("char_v3_gearkit.py"), set())
        self.assertEqual(script_exports.get("char_v3_lookdev.py"), set())
        self.assertEqual(script_exports.get("weapon_v2_core.py"), set())
        self.assertEqual(script_exports.get("weapon_v2_baker.py"), set())
        self.assertEqual(script_exports.get("weapon_v2_preview.py"), set())
        self.assertEqual(script_exports.get("env_v4_baker.py"), set())
        self.assertEqual(script_exports.get("prop_v4_baker.py"), set())
        self.assertEqual(script_exports.get("prop_v5_baker.py"), set())
        for helper_name in ("poi_v6_common.py", "poi_v6_baker.py"):
            if helper_name in script_exports:
                self.assertEqual(script_exports[helper_name], set())

        # Single character builder must own ALL 14 official Humanoid character FBXs (Viktor + 9 Zombies v3 + 4 Raiders)
        expected_characters_all = {
            "Char_Survivor_Hub.fbx",
            "Char_Zombie_Walker_MaleA.fbx",
            "Char_Zombie_Walker_FemaleA.fbx",
            "Char_Zombie_Walker_MaleB.fbx",
            "Char_Zombie_Runner_Male.fbx",
            "Char_Zombie_Runner_Female.fbx",
            "Char_Zombie_Howler.fbx",
            "Char_Zombie_Riot.fbx",
            "Char_Zombie_Crawler.fbx",
            "Char_Zombie_Bruiser.fbx",
            "Char_Raider_Scout.fbx",
            "Char_Raider_Breacher.fbx",
            "Char_Raider_Marksman.fbx",
            "Char_Raider_Leader.fbx",
        }
        self.assertEqual(script_exports.get("build_characters_rigged.py"), expected_characters_all)

        # Crew V3 character builder must own ALL 5 Crew FBXs
        expected_crew_v3 = {
            "Char_Crew_Medic.fbx",
            "Char_Crew_Weapons.fbx",
            "Char_Crew_Armor.fbx",
            "Char_Crew_Cook.fbx",
            "Char_Crew_Mechanic.fbx",
        }
        self.assertEqual(script_exports.get("build_crew_characters.py"), expected_crew_v3)

        # Weapon v2 builder must own ALL 38 official v2 FBXs (1 FP Arms + 14 Weapons + 12 Base Mods + 11 Weapon-Specific Mags)
        expected_weapons_v2_all = {
            "FP_Viktor_Arms.fbx",
            "WP_Carbine556.fbx",
            "WP_FireAxe.fbx",
            "WP_Pistol9mm.fbx",
            "WP_Smg9mm.fbx",
            "WP_Shotgun12g.fbx",
            "WP_CombatKnife.fbx",
            "WP_Crowbar.fbx",
            "WP_PoliceBaton.fbx",
            "WP_Machete.fbx",
            "WP_PipeWrench.fbx",
            "WP_BaseballBat.fbx",
            "WP_Sledgehammer.fbx",
            "WP_DmrSks.fbx",
            "WP_Sniper308.fbx",
            "WP_Mod_Suppressor.fbx",
            "WP_Mod_MuzzleBrake.fbx",
            "WP_Mod_RedDot.fbx",
            "WP_Mod_Scope3x.fbx",
            "WP_Mod_Scope6x.fbx",
            "WP_Mod_ExtMag.fbx",
            "WP_Mod_QuickMag.fbx",
            "WP_Mod_ExtMag_Pistol9mm.fbx",
            "WP_Mod_QuickMag_Pistol9mm.fbx",
            "WP_Mod_ExtMag_Smg9mm.fbx",
            "WP_Mod_QuickMag_Smg9mm.fbx",
            "WP_Mod_ExtMag_Shotgun12g.fbx",
            "WP_Mod_ExtMag_Carbine556.fbx",
            "WP_Mod_QuickMag_Carbine556.fbx",
            "WP_Mod_ExtMag_DmrSks.fbx",
            "WP_Mod_QuickMag_DmrSks.fbx",
            "WP_Mod_ExtMag_Sniper308.fbx",
            "WP_Mod_QuickMag_Sniper308.fbx",
            "WP_Mod_TacLight.fbx",
            "WP_Mod_LaserSight.fbx",
            "WP_Mod_VerticalGrip.fbx",
            "WP_Mod_Bipod.fbx",
            "WP_Mod_TacticalStock.fbx",
        }
        self.assertEqual(script_exports.get("build_weapons_v2.py"), expected_weapons_v2_all)

        # World items builder must own ALL 14 bespoke non-weapon/non-mod pickup FBXs
        expected_world_items_all = {
            "Item_Med_Antidote.fbx",
            "Item_Med_Bandage.fbx",
            "Item_MedKit.fbx",
            "Item_CannedFood.fbx",
            "Item_WaterBottle.fbx",
            "Item_MedSupplies.fbx",
            "Item_Ammo_9mm.fbx",
            "Item_Ammo_12g.fbx",
            "Item_Ammo_556.fbx",
            "Item_Electronics.fbx",
            "Item_ScrapMetal.fbx",
            "Item_VehicleParts.fbx",
            "Item_FuelCanister.fbx",
            "Item_Key_RaiderOutpost.fbx",
        }
        self.assertEqual(script_exports.get("build_world_items.py"), expected_world_items_all)

        # Pin critical v3 & refactored single-owner domains so ownership cannot drift
        expected_v3_vegetation = {
            "Prop_Tree_AutumnOak_V2.fbx",
            "Prop_Tree_Birch_V2.fbx",
            "Prop_Tree_Spruce_V2.fbx",
            "Prop_Tree_BareAutumn_V2.fbx",
            "Prop_Bush_AutumnCluster.fbx",
            "Prop_GrassClump_Autumn.fbx",
            "Prop_FernWeed_Clump.fbx",
        }
        self.assertEqual(script_exports.get("build_vegetation_v3.py"), expected_v3_vegetation)
        expected_sector02_altstadt_kit = {
            "Landmark_Marktbrunnen.fbx",
            "Landmark_MarketStall.fbx",
            "Landmark_MarketStall_Goods.fbx",
            "Landmark_TownWall_Segment.fbx",
        }
        self.assertEqual(script_exports.get("build_sector02_altstadt_kit.py"), expected_sector02_altstadt_kit)
        expected_sector03_klaerwerk_kit = {
            "Landmark_S03_ClarifierRound_29m.fbx",
            "Landmark_S03_ClarifierRect_26x13m.fbx",
            "Landmark_S03_Bridge_Schleuse.fbx",
            "Landmark_S03_Bridge_NordSteg.fbx",
            "Landmark_S03_PipeRack_8m.fbx",
        }
        self.assertEqual(script_exports.get("build_sector03_klaerwerk_kit.py"), expected_sector03_klaerwerk_kit)
        expected_sector04_klinik_kit = {
            "Landmark_S04_Helipad_31m.fbx",
            "Prop_HospitalBed_V4.fbx",
            "Prop_OperatingTable_V4.fbx",
            "Prop_LabBench_V4.fbx",
        }
        self.assertEqual(script_exports.get("build_sector04_klinik_kit.py"), expected_sector04_klinik_kit)
        expected_sector05_bahnhof_kit = {
            "Landmark_S05_RailTrack_12m.fbx",
            "Landmark_S05_Waggon_Boxcar.fbx",
            "Landmark_S05_Waggon_Tanker.fbx",
            "Landmark_S05_Waggon_Flatbed.fbx",
            "Landmark_S05_Overpass_B54.fbx",
            "Landmark_S05_HescoWall_6m.fbx",
            "Landmark_S05_MilitaryWatchtower.fbx",
            "Landmark_S05_CheckpointGate_Arch.fbx",
        }
        self.assertEqual(script_exports.get("build_sector05_bahnhof_kit.py"), expected_sector05_bahnhof_kit)
        expected_sector06_chemiepark_kit = {
            "Landmark_S06_TankLarge_9_5m.fbx",
            "Landmark_S06_SiloMed_7m.fbx",
            "Landmark_S06_PipeBridge_12m.fbx",
            "Landmark_S06_DekonArch.fbx",
            "Landmark_S06_IbcPalletCluster.fbx",
            "Landmark_S06_B54GantrySign.fbx",
            "Landmark_S06_TankerWreck.fbx",
        }
        self.assertEqual(script_exports.get("build_sector06_chemiepark_kit.py"), expected_sector06_chemiepark_kit)

        # Phase 6: 60 unique POI V6 building FBXs + 30 unique Hero-Prop FBXs across 6 single-owner sector builders
        all_v6_pois: set[str] = set()
        all_v6_props: set[str] = set()
        for s_idx in range(1, 7):
            s_code = f"S0{s_idx}"
            bname = f"build_poi_v6_sector0{s_idx}.py"
            exports = script_exports.get(bname, set())
            self.assertEqual(
                len(exports),
                15,
                f"{bname}: expected 15 FBXs (10 POIs + 5 hero props), got {len(exports)}: {sorted(exports)}",
            )
            poi_fbxs = {f for f in exports if f.startswith(f"POI_V6_{s_code}_") and f.lower().endswith(".fbx")}
            prop_fbxs = {f for f in exports if f.startswith(f"POI_V6_Prop_{s_code}_") and f.lower().endswith(".fbx")}
            self.assertEqual(
                len(poi_fbxs),
                10,
                f"{bname}: expected 10 POI_V6_{s_code}_*.fbx, got {len(poi_fbxs)}: {sorted(poi_fbxs)}",
            )
            self.assertEqual(
                len(prop_fbxs),
                5,
                f"{bname}: expected 5 POI_V6_Prop_{s_code}_*.fbx, got {len(prop_fbxs)}: {sorted(prop_fbxs)}",
            )
            all_v6_pois |= poi_fbxs
            all_v6_props |= prop_fbxs
        self.assertEqual(len(all_v6_pois), 60, f"Expected 60 unique POI_V6_S0X_*.fbx, got {len(all_v6_pois)}")
        self.assertEqual(len(all_v6_props), 30, f"Expected 30 unique POI_V6_Prop_S0X_*.fbx, got {len(all_v6_props)}")

        # POI-V6 Doors & Portals Overhaul: 16 single-owner FBXs in build_poi_v6_doors.py
        expected_poi_v6_doors = {
            "POI_V6_Door_AutoSlideGlass_1Cell.fbx",
            "POI_V6_Door_AutoSlideGlass_2Cell.fbx",
            "POI_V6_Door_ClinicDoubleSwing_1Cell.fbx",
            "POI_V6_Door_ClinicDoubleSwing_2Cell.fbx",
            "POI_V6_Door_GlassAluDouble_1Cell.fbx",
            "POI_V6_Door_GlassAluDouble_2Cell.fbx",
            "POI_V6_Door_HistoricPortalDouble_1Cell.fbx",
            "POI_V6_Door_HistoricPortalDouble_2Cell.fbx",
            "POI_V6_Door_HistoricPortalGothic_1Cell.fbx",
            "POI_V6_Door_IndustrialSteelDouble_1Cell.fbx",
            "POI_V6_Door_IndustrialSteelDouble_2Cell.fbx",
            "POI_V6_Door_BunkerBlast_1Cell.fbx",
            "POI_V6_Door_TentVestibule_1Cell.fbx",
            "POI_V6_Door_ClinicSingle_1Cell.fbx",
            "POI_V6_Door_SteelSingle_1Cell.fbx",
            "POI_V6_Door_HistoricSingleGlass_1Cell.fbx",
        }
        self.assertEqual(script_exports.get("build_poi_v6_doors.py"), expected_poi_v6_doors)
        self.assertEqual(len(script_exports.get("build_vehicles_v4.py", set())), 10)
        self.assertIn("Prop_Veh_PoliceTransporter_V4.fbx", script_exports.get("build_vehicles_v4.py", set()))
        self.assertIn("Prop_Veh_AmbulanceRTW_V3.fbx", script_exports.get("build_vehicles_v4.py", set()))
        self.assertEqual(len(script_exports.get("build_streetscape_v4.py", set())), 20)
        self.assertIn("Prop_TriageTent_V4.fbx", script_exports.get("build_streetscape_v4.py", set()))
        self.assertEqual(len(script_exports.get("build_interior_props_v4.py", set())), 22)
        self.assertIn("Prop_SchoolDeskRow_V3.fbx", script_exports.get("build_interior_props_v4.py", set()))
        self.assertIn("Prop_SchoolChalkboard_V3.fbx", script_exports.get("build_interior_props_v4.py", set()))
        self.assertEqual(
            script_exports.get("build_apoc_dressing_v4.py", set()),
            {
                "Prop_Apoc_AsphaltWeeds_V4.fbx",
                "Prop_Apoc_AsphaltWeedPatch_V4.fbx",
                "Prop_Apoc_WallIvy_2m_V4.fbx",
                "Prop_Apoc_WallIvy_Corner_V4.fbx",
            },
        )
        self.assertIn("Mod_EntranceSteps_2m.fbx", script_exports.get("build_modular_kit_suburb.py", set()))
        self.assertIn("Mod_Door_Leaf.fbx", script_exports.get("build_modular_kit_suburb.py", set()))
        self.assertIn("Mod_Wall_Ext_WindowBroken_Clinker_2m.fbx", script_exports.get("build_modular_kit_suburb.py", set()))
        self.assertIn("Landmark_ExfilTunnel_Portal.fbx", script_exports.get("build_hero_landmarks_sectors.py", set()))
        self.assertEqual(len(script_exports.get("build_garden_and_fences.py", set())), 18)
        self.assertIn("Prop_Fence_MetalWall_4m_V4.fbx", script_exports.get("build_garden_and_fences.py", set()))
        for gate_fbx in (
            "Prop_GardenGate_Open_4m.fbx",
            "Prop_GardenGate_MetalMesh_Open_4m.fbx",
            "Prop_GardenGate_BrickWall_Open_4m.fbx",
            "Prop_GardenGate_Hedge_Open_4m.fbx",
        ):
            self.assertIn(gate_fbx, script_exports.get("build_garden_and_fences.py", set()))
        self.assertEqual(len(script_exports.get("build_loot_containers.py", set())), 25)
        self.assertIn("Prop_Loot_FilingCabinet.fbx", script_exports.get("build_loot_containers.py", set()))
        for new_loot_fbx in (
            "Prop_Loot_Fridge.fbx",
            "Prop_Loot_Dresser.fbx",
            "Prop_Loot_WoodShelf.fbx",
            "Prop_Loot_DuffelBag.fbx",
        ):
            self.assertIn(new_loot_fbx, script_exports.get("build_loot_containers.py", set()))
        self.assertEqual(len(script_exports.get("build_gameplay_props.py", set())), 13)
        for raider_fbx in (
            "Prop_Raider_LootBag.fbx",
            "Prop_Raider_OutpostChest.fbx",
            "Prop_Raider_BurnBarrel.fbx",
            "Prop_Raider_Banner.fbx",
            "Prop_Raider_TripwireCan.fbx",
        ):
            self.assertIn(raider_fbx, script_exports.get("build_gameplay_props.py", set()))

        # V5 World-Dressing & Prop Density Overhaul (67 single-owner FBXs across 5 builders)
        expected_v5_interior = {
            "Prop_TvSideboard_V5.fbx",
            "Prop_Bookshelf_V5.fbx",
            "Prop_Armchair_V5.fbx",
            "Prop_FloorLamp_V5.fbx",
            "Prop_Rug_V5.fbx",
            "Prop_Fridge_V5.fbx",
            "Prop_WashingMachine_V5.fbx",
            "Prop_Toilet_V5.fbx",
            "Prop_BathtubShower_V5.fbx",
            "Prop_Nightstand_V5.fbx",
            "Prop_CoatRack_V5.fbx",
            "Prop_Radiator_V5.fbx",
            "Prop_WallFramesMirror_V5.fbx",
            "Prop_WindowCurtain_V5.fbx",
            "Prop_TippedChair_V5.fbx",
            "Prop_OfficeChairMonitor_V5.fbx",
            "Prop_ShopCheckout_V5.fbx",
            "Prop_ToolCartCompressor_V5.fbx",
        }
        self.assertEqual(script_exports.get("build_interior_props_v5.py"), expected_v5_interior)

        expected_v5_garden = {
            "Prop_GardenGrill_V5.fbx",
            "Prop_RotaryClothesline_V5.fbx",
            "Prop_RainBarrel_V5.fbx",
            "Prop_PatioTableUmbrella_V5.fbx",
            "Prop_WheelbarrowMower_V5.fbx",
            "Prop_GardenPlanterCluster_V5.fbx",
            "Prop_ComposterBin_V5.fbx",
            "Prop_BicycleAbandoned_V5.fbx",
            "Prop_KiddiePoolToys_V5.fbx",
        }
        self.assertEqual(script_exports.get("build_garden_dressing_v5.py"), expected_v5_garden)

        expected_v5_street_courtyard = {
            "Prop_StreetTrashCan_V5.fbx",
            "Prop_FireHydrant_DE_V5.fbx",
            "Prop_GlassRecycleBank_V5.fbx",
            "Prop_LitfassColumn_V5.fbx",
            "Prop_ParcelLockerTicket_V5.fbx",
            "Prop_ConstructionBarrierSet_V5.fbx",
            "Prop_TrafficConesCluster_V5.fbx",
            "Prop_CableSpool_V5.fbx",
            "Prop_MeshCageBox_V5.fbx",
            "Prop_PalletJack_V5.fbx",
            "Prop_Forklift_V5.fbx",
            "Prop_GasCylinderCage_V5.fbx",
            "Prop_TrashBagPile_V5.fbx",
            "Prop_GritBin_V5.fbx",
        }
        self.assertEqual(script_exports.get("build_street_courtyard_v5.py"), expected_v5_street_courtyard)

        expected_v5_sector_accents = {
            "Prop_S02_MarketStall_V5.fbx",
            "Prop_S02_CafeTableSet_V5.fbx",
            "Prop_S02_HistoricBollardTrough_V5.fbx",
            "Prop_S03_PipeRack_V5.fbx",
            "Prop_S03_PumpSkid_V5.fbx",
            "Prop_S03_MaintScaffold_V5.fbx",
            "Prop_S04_TriagePrivacyScreen_V5.fbx",
            "Prop_S04_MedCartIvCluster_V5.fbx",
            "Prop_S04_OxygenRack_V5.fbx",
            "Prop_S05_TicketMachine_V5.fbx",
            "Prop_S05_PlatformBenchLuggage_V5.fbx",
            "Prop_S05_SignalRelayBox_V5.fbx",
            "Prop_S06_FlangePipeBundle_V5.fbx",
            "Prop_S06_DekonBasinHose_V5.fbx",
        }
        self.assertEqual(script_exports.get("build_sector_accents_v5.py"), expected_v5_sector_accents)

        expected_v5_nature_parks = {
            "Prop_BoulderCluster_A_V5.fbx",
            "Prop_BoulderCluster_B_V5.fbx",
            "Prop_FallenLog_V5.fbx",
            "Prop_TreeStumpCluster_V5.fbx",
            "Prop_PlaygroundSwing_V5.fbx",
            "Prop_PlaygroundSandboxSeesaw_V5.fbx",
            "Prop_SoccerGoal_V5.fbx",
            "Prop_ParkPavilion_V5.fbx",
            "Prop_ParkGrillBin_V5.fbx",
            "Prop_SurvivorWatchpost_V5.fbx",
            "Prop_FieldQuarantineSign_V5.fbx",
            "Prop_CampfireRing_V5.fbx",
        }
        self.assertEqual(script_exports.get("build_nature_and_parks_v5.py"), expected_v5_nature_parks)

        expected_v5_poi_specials = {
            "Prop_ChurchPew_V5.fbx",
            "Prop_ChurchAltarLectern_V5.fbx",
            "Prop_ControlConsole_V5.fbx",
            "Prop_ServerSwitchgearRack_V5.fbx",
            "Prop_TavernBarCounter_V5.fbx",
            "Prop_DeliBakeryDisplay_V5.fbx",
            "Prop_GreenhousePlantTable_V5.fbx",
            "Prop_IndustrialValveManifold_V5.fbx",
        }
        self.assertEqual(script_exports.get("build_poi_specials_v5.py"), expected_v5_poi_specials)

    def test_weapon_pipeline_v2_manifest_and_visuals_parity(self):
        """Verifies weapon_pipeline_manifest.json <-> weapons.json <-> weapon_visuals.json parity."""
        manifest_path = REPO_ROOT / "Tools" / "Blender" / "weapon_pipeline_manifest.json"
        weapons_path = REPO_ROOT / "Assets" / "_Project" / "Data" / "weapons.json"
        visuals_path = REPO_ROOT / "Assets" / "_Project" / "Data" / "weapon_visuals.json"

        self.assertTrue(manifest_path.exists(), f"Missing {manifest_path}")
        self.assertTrue(weapons_path.exists(), f"Missing {weapons_path}")
        self.assertTrue(visuals_path.exists(), f"Missing {visuals_path}")

        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        weapons_cfg = json.loads(weapons_path.read_text(encoding="utf-8"))
        visuals_cfg = json.loads(visuals_path.read_text(encoding="utf-8"))

        self.assertEqual(manifest.get("schemaVersion"), "2.0")
        self.assertEqual(visuals_cfg.get("schemaVersion"), "2.0")

        sim_weapon_ids = {w["weaponId"] for w in weapons_cfg["weapons"]}
        man_weapon_ids = {w["weaponId"] for w in manifest["weapons"]}
        vis_weapon_ids = {w["weaponId"] for w in visuals_cfg["weapons"]}
        self.assertEqual(man_weapon_ids, sim_weapon_ids, "Manifest weapons must match weapons.json 1:1")
        self.assertEqual(vis_weapon_ids, sim_weapon_ids, "weapon_visuals.json must match weapons.json 1:1")

        sim_att_ids = {a["itemId"] for a in weapons_cfg["attachments"]}
        man_att_ids = {a["itemId"] for a in manifest["attachments"]}
        vis_att_ids = {a["itemId"] for a in visuals_cfg["attachments"]}
        self.assertEqual(man_att_ids, sim_att_ids, "Manifest attachments must match weapons.json 1:1")
        self.assertEqual(vis_att_ids, sim_att_ids, "weapon_visuals.json attachments must match weapons.json 1:1")

        # Verify zero profile=0.0 bevel mistakes in weapon_v2_core.py
        core_src = (REPO_ROOT / "Tools" / "Blender" / "weapon_v2_core.py").read_text(encoding="utf-8")
        tree = ast.parse(core_src)
        for node in ast.walk(tree):
            if isinstance(node, ast.Call) and isinstance(node.func, ast.Attribute) and node.func.attr == "bevel":
                kw_names = {kw.arg for kw in node.keywords}
                self.assertIn("profile", kw_names, "Every bmesh.ops.bevel in weapon_v2_core.py MUST explicitly pass profile=0.5!")

    def test_sector_01_v4_archetypes_paved_zones_and_vignettes(self):
        """Verifies Pipeline v4 Pilot Map01: 0 fake fillers, 7 walkable archetypes, >= 50 instances, >= 5 pavedZones & all 5 vignette categories."""
        sdir = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "sector_01_lindenstrasse"
        world = json.loads((sdir / "world_master.json").read_text(encoding="utf-8"))

        wdet = world.get("worldDetails") or {}
        self.assertEqual(wdet.get("pipelineVersion"), 4)
        self.assertTrue(wdet.get("zeroFakeFillers"))

        archetype_files = sorted((sdir / "buildings" / "archetypes").glob("building_archetype_*.json"))
        self.assertEqual(len(archetype_files), 7, f"Expected 7 walkable building archetypes, found {len(archetype_files)}")

        arch_by_ref = {}
        for ap in archetype_files:
            self.assertEqual(vf.validate_building(ap), 0, f"Archetype floorplan failed: {ap.name}")
            adata = json.loads(ap.read_text(encoding="utf-8"))
            self.assertIn(adata.get("buildingRole"), {"residential_archetype", "garage_archetype", "shed_archetype"})
            rel = ap.relative_to(sdir).as_posix()
            arch_by_ref[rel] = adata

        instances = world.get("archetypeBuildings") or []
        self.assertGreaterEqual(len(instances), 50, f"Expected >= 50 walkable archetype instances, found {len(instances)}")
        used_refs = set()
        for inst in instances:
            ref = inst["archetypeRef"]
            self.assertIn(ref, arch_by_ref, f"Instance '{inst['id']}' references unknown archetype '{ref}'")
            used_refs.add(ref)
            adata = arch_by_ref[ref]
            self.assertAlmostEqual(adata["gridWidth"] * adata["gridCellSizeMeters"], inst["footprintMeters"][0], places=3)
            self.assertAlmostEqual(adata["gridDepth"] * adata["gridCellSizeMeters"], inst["footprintMeters"][1], places=3)
        self.assertEqual(len(used_refs), 7, "All 7 walkable building archetypes must be used on Map01")

        paved = world.get("pavedZones") or []
        self.assertGreaterEqual(len(paved), 5, f"Expected >= 5 POI pavedZones, found {len(paved)}")
        for pz in paved:
            self.assertIn("polygon", pz, f"pavedZone '{pz['id']}' must define exact road-flush polygon")
            self.assertGreaterEqual(len(pz["polygon"]), 4)

        vignettes = world.get("storytellingVignettes") or []
        self.assertGreaterEqual(len(vignettes), 12, f"Expected >= 12 storytelling vignettes, found {len(vignettes)}")
        cats = {v["category"] for v in vignettes}
        expected_cats = {"evac_traffic_jam", "quarantine_roadblock", "triage_medical", "commercial_yard", "survivor_camp"}
        self.assertEqual(cats, expected_cats, f"Missing storytelling vignette categories: {expected_cats - cats}")

        res = vw.validate_world(sdir / "world_master.json", check_terrain=True)
        self.assertTrue(res["passed"], f"sector_01 validation failed: {res['errors']}")
        cad = res["stats"]["cadastre"]
        self.assertLessEqual(cad["maxPavedRoadGapMeters"], 0.50)
        self.assertLessEqual(cad["maxLotSidewalkGapMeters"], 0.65)
        self.assertLessEqual(cad["maxDrivewayRoadGapMeters"], 0.40)
        self.assertGreaterEqual(cad["lotCount"], 50)
        self.assertEqual(cad["walkwayCount"], 56)
        self.assertGreater(cad["walkwayMultiPointCount"], 0)
        self.assertLessEqual(cad["maxWalkwayDoorDistMeters"], 0.30)
        self.assertGreaterEqual(cad["minWalkwayDoorDot"], 0.45)

    def _sample_cadastre_world(self) -> dict:
        w = _sample_world()
        # r_main: y=300, width=10 (halfW=5.0, sidewalk=2.4 => outer sidewalk at 292.6 / 307.4)
        # p_med1: center=[260, 330], fp=[14, 14] => x=[253,267], z=[323,337]
        w["pavedZones"] = [{
            "id": "pz_med1_yard",
            "name": "Apotheke Hof",
            "kind": "forecourt",
            "surface": "concrete",
            "center": [260, 323],
            "sizeMeters": [24, 36],
            "rotationY": 0,
            "linkedPoiId": "p_med1",
            "borderFence": True,
            "accessRoadIds": ["r_main"],
            "containedBuildingIds": [],
            "polygon": [[248.0, 304.85], [272.0, 304.85], [272.0, 341.0], [248.0, 341.0]],
        }]
        # Non-yard residential house north of r_main: center=[200, 322], fp=[12, 10] => x=[194,206], z=[317,327]
        # Front edge flush on outer sidewalk z = 300 + 5.0 + 2.4 = 307.4
        # Driveway start flush on carriageway edge z = 300 + 5.0 = 305.0
        w["archetypeBuildings"] = [{
            "id": "ab_test_01",
            "archetypeId": "arch_efh_satteldach_a",
            "archetypeRef": "buildings/archetypes/building_archetype_efh_satteldach_a.json",
            "districtId": "d_west",
            "center": [200.0, 322.0],
            "footprintMeters": [12.0, 10.0],
            "rotationY": 0,
            "lotType": "suburb_parcel",
            "frontRoadId": "r_main",
            "lotPolygon": [[188.0, 307.4], [212.0, 307.4], [212.0, 336.0], [188.0, 336.0]],
            "driveway": {"start": [209.0, 305.0], "end": [209.0, 321.0], "widthMeters": 3.4},
            "walkway": {"start": [200.0, 307.4], "end": [200.0, 317.0], "widthMeters": 1.5},
            "gardenGate": [200.0, 336.0],
        }]
        return w

    def test_cadastre_polygon_terrain_and_flush_checks(self):
        with tempfile.TemporaryDirectory() as tmp:
            p = Path(tmp) / "world_master.json"
            p.write_text(json.dumps(self._sample_cadastre_world()), encoding="utf-8")
            gt.generate_terrain(p)
            arr = np.asarray(Image.open(Path(tmp) / "terrain_splatmap.png").convert("RGBA"), dtype=np.int32)
            self.assertTrue(np.all(arr.sum(axis=-1) == 255))
            res = vw.validate_world(p, check_terrain=True)
            self.assertTrue(res["passed"], f"Expected flush cadastre world to pass: {res['errors']}")
            self.assertEqual(res["stats"]["cadastre"]["maxPavedRoadGapMeters"], 0.0)

    def test_validator_catches_floating_paved_zone_and_bad_lot(self):
        with tempfile.TemporaryDirectory() as tmp:
            p = Path(tmp) / "world_master.json"

            # 1) Floating pavedZone (> 3m away from road) must FAIL
            w = self._sample_cadastre_world()
            w["pavedZones"][0]["polygon"] = [[248.0, 309.0], [272.0, 309.0], [272.0, 341.0], [248.0, 341.0]]
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("bündig" in e and "pz_med1_yard" in e for e in res["errors"]), res["errors"])

            # 2) Missing lotPolygon on non-yard archetypeBuilding must FAIL
            w = self._sample_cadastre_world()
            del w["archetypeBuildings"][0]["lotPolygon"]
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("lotPolygon" in e for e in res["errors"]), res["errors"])

            # 3) Detached driveway.start must FAIL
            w = self._sample_cadastre_world()
            w["archetypeBuildings"][0]["driveway"]["start"] = [209.0, 308.5]
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("Einfahrt" in e for e in res["errors"]), res["errors"])

            # 4) lotPolygon intruding onto carriageway must FAIL
            w = self._sample_cadastre_world()
            w["archetypeBuildings"][0]["lotPolygon"][0] = [188.0, 302.0]
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("Fahrbahn" in e for e in res["errors"]), res["errors"])

            # 5) Building sticking outside pavedZone must FAIL
            w = self._sample_cadastre_world()
            w["pavedZones"][0]["polygon"] = [[256.0, 304.85], [272.0, 304.85], [272.0, 341.0], [256.0, 341.0]]
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("vollständig" in e for e in res["errors"]), res["errors"])

            # 6) Walkway cutting through own house footprint must FAIL (Issue #79 regression)
            w = self._sample_cadastre_world()
            w["archetypeBuildings"][0]["walkway"] = {
                "start": [200.0, 307.4],
                "end": [200.0, 327.0],
                "widthMeters": 1.5,
            }
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("Gehweg" in e and "eigene Gebäude" in e for e in res["errors"]), res["errors"])

            # 7) Walkway points mismatch with start/end must FAIL
            w = self._sample_cadastre_world()
            w["archetypeBuildings"][0]["walkway"] = {
                "start": [200.0, 307.4],
                "end": [200.0, 317.0],
                "widthMeters": 1.5,
                "points": [[198.0, 307.4], [200.0, 317.0]],
            }
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("points[0]" in e for e in res["errors"]), res["errors"])

            # 8) Driveway intersecting own house footprint must FAIL
            w = self._sample_cadastre_world()
            w["archetypeBuildings"][0]["driveway"] = {
                "start": [202.0, 305.0],
                "end": [202.0, 324.0],
                "widthMeters": 3.4,
            }
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("Einfahrt" in e and "eigenes Gebäude" in e for e in res["errors"]), res["errors"])

            # 9) Driveway overlapping own walkway must FAIL
            w = self._sample_cadastre_world()
            w["archetypeBuildings"][0]["walkway"] = {
                "start": [207.5, 307.4],
                "end": [207.5, 317.0],
                "widthMeters": 1.5,
            }
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("überlappt" in e for e in res["errors"]), res["errors"])

    def test_validator_catches_bad_walkway_door_and_dot(self):
        """Regression test for Issues #79 & #83 against a real Map01 archetype JSON."""
        sdir = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "sector_01_lindenstrasse"
        wm = json.loads((sdir / "world_master.json").read_text(encoding="utf-8"))
        # Move res_w11_birken_s1 walkway end 2.0m off its Haustür
        target = next(ab for ab in wm["archetypeBuildings"] if ab["id"] == "res_w11_birken_s1")
        orig_end = list(target["walkway"]["end"])
        target["walkway"]["end"] = [orig_end[0], orig_end[1] + 2.0]
        target["walkway"]["points"][-1] = list(target["walkway"]["end"])
        tmp_path = sdir / "_tmp_test_world_bad_wk.json"
        try:
            tmp_path.write_text(json.dumps(wm), encoding="utf-8")
            res = vw.validate_world(tmp_path, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("res_w11_birken_s1" in e and "Außentür" in e for e in res["errors"]), res["errors"])

            # Restore end but approach from inside the house (negative dot product)
            target["walkway"]["end"] = orig_end
            target["walkway"]["points"][-1] = orig_end
            target["walkway"]["points"][-2] = [orig_end[0] - 2.0, orig_end[1]]
            tmp_path.write_text(json.dumps(wm), encoding="utf-8")
            res2 = vw.validate_world(tmp_path, check_terrain=False)
            self.assertFalse(res2["passed"])
            self.assertTrue(any("res_w11_birken_s1" in e and "von außen" in e for e in res2["errors"]), res2["errors"])
        finally:
            if tmp_path.exists():
                tmp_path.unlink()

    def test_map01_walkways_and_garden_doors_regression(self):
        """Regression test for Issues #79 & #83: key houses have L-paths to Haustür & garden doors in backyard."""
        sdir = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "sector_01_lindenstrasse"
        wm = json.loads((sdir / "world_master.json").read_text(encoding="utf-8"))
        by_id = {ab["id"]: ab for ab in wm["archetypeBuildings"]}
        roads_by_id = {r["id"]: r for r in wm["roads"]}
        arch_cache: dict[str, dict] = {}

        for aid in ("res_w13_birken_n2", "res_w11_birken_s1", "res_w12_birken_n1", "res_w10_eichen_n2", "res_sw03_kast_s1", "res_se05_acker_n1", "res_pk03_shed_kleingarten"):
            ab = by_id[aid]
            doors, _ = vw._load_mirrored_building_f0(sdir / ab["archetypeRef"], ab, arch_cache)
            self.assertIsNotNone(doors)
            road = roads_by_id[ab["frontRoadId"]]
            pts_r = road["points"]

            def rdist(pt):
                return min(
                    vw._point_to_segment_dist(pt[0], pt[1], float(pts_r[i][0]), float(pts_r[i][1]), float(pts_r[i + 1][0]), float(pts_r[i + 1][1]))
                    - float(road["widthMeters"]) * 0.5
                    for i in range(len(pts_r) - 1)
                )

            front_d = [d for d in doors if any(k in d["label"].lower() for k in ("haustür", "veranda"))]
            garden_d = [d for d in doors if any(k in d["label"].lower() for k in ("garten", "terrasse"))]
            self.assertTrue(front_d and garden_d, f"{aid} missing expected front/garden door")
            self.assertLess(min(rdist(d["pos"]) for d in front_d), min(rdist(d["pos"]) for d in garden_d), f"{aid}: garden door closer to street than front door")
            self.assertGreaterEqual(len(vw._walkway_polyline(ab["walkway"])), 3, f"{aid}: expected L-shaped multi-point walkway")

    def _load_map01_terrain(self):
        sdir = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "sector_01_lindenstrasse"
        wm = json.loads((sdir / "world_master.json").read_text(encoding="utf-8"))
        tm = json.loads((sdir / "terrain_metadata.json").read_text(encoding="utf-8"))
        res = int(tm["heightmapResolution"])
        ws = float(tm["worldSizeMeters"])
        max_e = float(tm["maxElevationMeters"])
        heights = (
            np.fromfile(sdir / tm["heightmapFile"], dtype="<u2").reshape((res, res)).astype(np.float64)
            / 65535.0
            * max_e
        )
        return wm, tm, heights, ws, res

    def test_map01_roads_have_level_cross_slope(self):
        """Regression test for Issue #71: every main_road/side_street stays level crosswise (<= 2.0°) & realistic lengthwise (<= 8.0°)."""
        import math

        wm, _, heights, ws, _ = self._load_map01_terrain()
        worst_cross = (0.0, "")
        worst_long = (0.0, "")
        for road in wm.get("roads", []):
            if road["kind"] not in {"main_road", "side_street"}:
                continue
            pts = road["points"]
            half_w = float(road["widthMeters"]) * 0.5
            for i in range(len(pts) - 1):
                ax, az = float(pts[i][0]), float(pts[i][1])
                bx, bz = float(pts[i + 1][0]), float(pts[i + 1][1])
                seg_len = math.hypot(bx - ax, bz - az)
                if seg_len < 1e-4:
                    continue
                tx, tz = (bx - ax) / seg_len, (bz - az) / seg_len
                nx, nz = -tz, tx
                steps = max(1, int(round(seg_len)))
                prev_c = None
                for s in range(steps + 1):
                    t = s / steps
                    px, pz = ax + t * (bx - ax), az + t * (bz - az)
                    hl = gt._sample_height_bilinear(heights, ws, px + nx * half_w, pz + nz * half_w)
                    hr = gt._sample_height_bilinear(heights, ws, px - nx * half_w, pz - nz * half_w)
                    hc = gt._sample_height_bilinear(heights, ws, px, pz)
                    cross_deg = math.degrees(math.atan2(abs(hl - hr), 2.0 * half_w))
                    if cross_deg > worst_cross[0]:
                        worst_cross = (cross_deg, f"{road['id']} @ ({px:.1f},{pz:.1f})")
                    self.assertLessEqual(
                        cross_deg,
                        2.0,
                        f"Issue #71 regression: {road['id']} cross-slope {cross_deg:.2f}° > 2.0° at ({px:.1f}, {pz:.1f})",
                    )
                    if prev_c is not None:
                        long_deg = math.degrees(math.atan2(abs(hc - prev_c), seg_len / steps))
                        if long_deg > worst_long[0]:
                            worst_long = (long_deg, f"{road['id']} @ ({px:.1f},{pz:.1f})")
                        self.assertLessEqual(
                            long_deg,
                            8.0,
                            f"Issue #71 regression: {road['id']} longitudinal slope {long_deg:.2f}° > 8.0° at ({px:.1f}, {pz:.1f})",
                        )
                    prev_c = hc
        self.assertLessEqual(worst_cross[0], 2.0)
        self.assertLessEqual(worst_long[0], 8.0)

    def test_map01_paved_zone_buildings_flush_and_no_sunken_pits(self):
        """Regression test for Issue #72: pavedZone buildings are flush (<= 0.05m) and no Map01 building sits in a pit (> 0.50m)."""
        wm, tm, heights, ws, res = self._load_map01_terrain()
        coords = np.linspace(0.0, ws, res, dtype=np.float64)
        wx, wz = np.meshgrid(coords, coords)

        # 1) Every building inside a pavedZone (containedBuildingIds, pavedZoneId, or linkedPoiId) matches yard elevation
        pz_meta = tm.get("pavedZones", {})
        pz_by_id = {pz["id"]: pz for pz in wm.get("pavedZones", [])}
        b_to_pz: dict[str, str] = {}
        for pz in wm.get("pavedZones", []):
            for cid in pz.get("containedBuildingIds") or []:
                b_to_pz[cid] = pz["id"]
            if pz.get("linkedPoiId"):
                b_to_pz[pz["linkedPoiId"]] = pz["id"]
        for ab in wm.get("archetypeBuildings", []):
            if ab.get("pavedZoneId"):
                b_to_pz[ab["id"]] = ab["pavedZoneId"]

        self.assertGreaterEqual(len(b_to_pz), 6)
        for bid, pzid in sorted(b_to_pz.items()):
            pad_h = float(
                tm["pois"][bid]["padElevationMeters"]
                if bid in tm["pois"]
                else tm["archetypeBuildings"][bid]["padElevationMeters"]
            )
            pz_elev = float(pz_meta[pzid]["elevationMeters"])
            self.assertLessEqual(
                abs(pad_h - pz_elev),
                0.05,
                f"Issue #72 regression: '{bid}' pad={pad_h:.3f}m != pavedZone '{pzid}' elev={pz_elev:.3f}m",
            )
            pz_sdf = gt._polygon_sdf(wx, wz, pz_by_id[pzid]["polygon"], max_band=1.0)
            pz_med = float(np.median(heights[pz_sdf <= 0.0]))
            self.assertLessEqual(
                pz_med - pad_h,
                0.25,
                f"Issue #72 regression: '{bid}' sits below pavedZone '{pzid}' median ({pz_med - pad_h:+.3f}m)",
            )

        # 2) No POI or archetypeBuilding sits in an immediate pit (SDF<=2.5m max - pad <= 0.50m)
        #    or sunken bowl (SDF 3..5.5m median - pad <= 0.50m)
        for kind, items in (("pois", wm.get("pois", [])), ("archetypeBuildings", wm.get("archetypeBuildings", []))):
            mdict = tm[kind]
            for obj in items:
                oid = obj["id"]
                pad_h = float(mdict[oid]["padElevationMeters"])
                cx, cz = float(obj["center"][0]), float(obj["center"][1])
                fw, fd = float(obj["footprintMeters"][0]), float(obj["footprintMeters"][1])
                rot = float(obj.get("rotationY", 0.0))
                sdf = gt._oriented_rect_sdf(wx, wz, cx, cz, fw * 0.5, fd * 0.5, rot)
                near_ring = (sdf >= 0.0) & (sdf <= 2.5)
                outer_ring = (sdf >= 3.0) & (sdf <= 5.5)
                near_sink = float(heights[near_ring].max()) - pad_h
                med_sink = float(np.median(heights[outer_ring])) - pad_h
                self.assertLessEqual(
                    near_sink,
                    0.50,
                    f"Issue #72 regression: '{oid}' near-ring pit {near_sink:+.3f}m > 0.50m (pad={pad_h:.2f}m)",
                )
                self.assertLessEqual(
                    med_sink,
                    0.50,
                    f"Issue #72 regression: '{oid}' outer-ring median sink {med_sink:+.3f}m > 0.50m (pad={pad_h:.2f}m)",
                )

    def test_floorplan_validator_3g_stair_checks(self):
        """Verifies 3G (F0/F1/F2) stair validation accepts valid 3G POIs and rejects F0->F2 skips & overlapping runCells."""
        stellwerk = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "sector_05_bahnhof" / "buildings" / "building_stellwerk.json"
        self.assertTrue(stellwerk.exists(), f"Missing {stellwerk}")
        self.assertEqual(vf.validate_building(stellwerk), 0)

        with tempfile.TemporaryDirectory() as tmp:
            # 1) Stair skipping a floor (F0 -> F2) must FAIL
            bad_skip = json.loads(stellwerk.read_text(encoding="utf-8"))
            bad_skip["stairs"][0]["toFloor"] = 2
            p_skip = Path(tmp) / "bad_skip.json"
            p_skip.write_text(json.dumps(bad_skip), encoding="utf-8")
            self.assertNotEqual(vf.validate_building(p_skip), 0)

            # 2) Duplicate stair runCell on same floor must FAIL
            bad_dup = json.loads(stellwerk.read_text(encoding="utf-8"))
            bad_dup["stairs"].append(copy.deepcopy(bad_dup["stairs"][0]))
            bad_dup["stairs"][-1]["id"] = "dup_stair"
            p_dup = Path(tmp) / "bad_dup.json"
            p_dup.write_text(json.dumps(bad_dup), encoding="utf-8")
            self.assertNotEqual(vf.validate_building(p_dup), 0)

    def test_sectors_02_to_06_v4_worlds_floorplans_and_cad_sheets(self):
        """Regression test for Pipeline v4 Phase 2 (Gate 2): 50 POIs (incl. 4x 3G), 19 new archetypes, 240 instances & 15 CAD sheets."""
        maps_root = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps"
        sector_specs = [
            ("sector_02", maps_root / "sector_02_altstadt", 5),
            ("sector_03", maps_root / "sector_03_klaerwerk", 2),
            ("sector_04", maps_root / "sector_04_klinik", 5),
            ("sector_05", maps_root / "sector_05_bahnhof", 3),
            ("sector_06", maps_root / "sector_06_chemiepark", 4),
        ]
        expected_3g_pois = {
            "poi_klinik_hauptbau",
            "poi_klinik_nordfluegel",
            "poi_stellwerk",
            "poi_leitstand",
        }
        total_pois = 0
        total_new_archs = 0
        total_instances = 0
        found_3g = set()

        for code, sdir, expected_new_arch_count in sector_specs:
            world_path = sdir / "world_master.json"
            self.assertTrue(world_path.exists(), f"Missing {world_path}")
            res = vw.validate_world(world_path, check_terrain=True)
            self.assertTrue(res["passed"], f"{code} world failed: {res['errors']}")
            self.assertEqual(res["warnings"], [], f"{code} world warnings: {res['warnings']}")
            cad = res["stats"]["cadastre"]
            self.assertLessEqual(cad["maxWalkwayDoorDistMeters"], 0.30, f"{code}: walkway door dist > 0.30m")
            self.assertGreaterEqual(cad["minWalkwayDoorDot"], 0.45, f"{code}: walkway approach dot < 0.45")
            self.assertLessEqual(res["stats"]["terrain"]["maxRoadCrossSlopeDeg"], 3.0, f"{code}: road cross-slope > 3.0°")
            self.assertLessEqual(res["stats"]["terrain"]["maxPavedZoneSlopeDeg"], 12.0, f"{code}: pavedZone slope > 12.0°")

            world = json.loads(world_path.read_text(encoding="utf-8"))
            wdet = world.get("worldDetails") or {}
            self.assertEqual(wdet.get("pipelineVersion"), 4)
            self.assertTrue(wdet.get("zeroFakeFillers"))

            # Verify all 10 POIs
            self.assertEqual(len(world["pois"]), 10, f"{code}: expected 10 POIs")
            for poi in world["pois"]:
                bpath = sdir / poi["buildingRef"]
                self.assertTrue(bpath.exists(), f"Missing POI floorplan: {bpath}")
                self.assertEqual(vf.validate_building(bpath), 0, f"POI floorplan failed: {bpath}")
                bdata = json.loads(bpath.read_text(encoding="utf-8"))
                self.assertAlmostEqual(bdata["gridWidth"] * bdata["gridCellSizeMeters"], poi["footprintMeters"][0], places=3)
                self.assertAlmostEqual(bdata["gridDepth"] * bdata["gridCellSizeMeters"], poi["footprintMeters"][1], places=3)
                self.assertAlmostEqual(bdata["worldPlacement"]["centerX"], poi["center"][0], places=3)
                self.assertAlmostEqual(bdata["worldPlacement"]["centerZ"], poi["center"][1], places=3)
                self.assertEqual(len(bdata["floors"]), int(poi["floorsPlanned"]), f"{poi['id']}: floor count mismatch")
                if len(bdata["floors"]) == 3:
                    found_3g.add(poi["id"])
                total_anc = sum(len(fl.get("anchors", [])) for fl in bdata["floors"])
                self.assertTrue(2 <= total_anc <= 4, f"{poi['id']}: expected 2..4 loot anchors, got {total_anc}")
                if poi.get("antidoteEligible"):
                    has_med_antidote = any(
                        anc["kind"] == "LOOT_MED"
                        and bdata["rooms"][fl["roomGrid"][anc["z"]][anc["x"]]].get("antidoteEligible")
                        for fl in bdata["floors"]
                        for anc in fl.get("anchors", [])
                    )
                    self.assertTrue(has_med_antidote, f"{poi['id']}: antidoteEligible POI needs LOOT_MED in antidoteEligible room")
                total_pois += 1

            # Verify all new sector archetypes
            arch_files = sorted((sdir / "buildings" / "archetypes").glob("building_archetype_*.json"))
            self.assertEqual(len(arch_files), expected_new_arch_count, f"{code}: expected {expected_new_arch_count} new archetypes")
            for ap in arch_files:
                self.assertEqual(vf.validate_building(ap), 0, f"Archetype failed: {ap}")
                adata = json.loads(ap.read_text(encoding="utf-8"))
                self.assertTrue(str(adata.get("buildingRole", "")).endswith("_archetype"), f"{ap.name}: bad buildingRole")
                ancs = [anc for fl in adata["floors"] for anc in fl.get("anchors", [])]
                self.assertTrue(1 <= len(ancs) <= 2, f"{ap.name}: expected 1..2 householdLoot anchors, got {len(ancs)}")
                self.assertTrue(all(a.get("householdLoot") is True for a in ancs), f"{ap.name}: all anchors must set householdLoot=True")
                total_new_archs += 1

            # Verify 100% 1:1 footprint parity across ALL archetype instances (reused + new)
            for inst in world.get("archetypeBuildings", []):
                aref = inst.get("archetypeRef")
                self.assertTrue(aref, f"{code}/{inst['id']}: missing archetypeRef")
                apath = (sdir / aref).resolve()
                self.assertTrue(apath.exists(), f"{code}/{inst['id']}: archetypeRef not found -> {apath}")
                adata = json.loads(apath.read_text(encoding="utf-8"))
                self.assertAlmostEqual(adata["gridWidth"] * adata["gridCellSizeMeters"], inst["footprintMeters"][0], places=3, msg=f"{code}/{inst['id']} width mismatch")
                self.assertAlmostEqual(adata["gridDepth"] * adata["gridCellSizeMeters"], inst["footprintMeters"][1], places=3, msg=f"{code}/{inst['id']} depth mismatch")
                total_instances += 1

            # Verify all 3 Gate-2 CAD overview sheets exist
            for suffix in ("main_pois", "secondary_pois", "archetypes_new"):
                sheet = REPO_ROOT / "Docs" / "Art" / "WorldGenPreviews" / sdir.name / f"{code}_v4_cad_{suffix}.png"
                self.assertTrue(sheet.exists() and sheet.stat().st_size > 20000, f"Missing/empty CAD sheet: {sheet}")

        self.assertEqual(total_pois, 50)
        self.assertEqual(total_new_archs, 19)
        self.assertEqual(total_instances, 241)
        self.assertEqual(found_3g, expected_3g_pois)

    def test_validator_catches_polish_regressions(self):
        """Hard regression checks added in v4 polish: road intrusion, pz overlap, silo on grass, driveway gap, parallel pipeBridge."""
        with tempfile.TemporaryDirectory() as tmp:
            p = Path(tmp) / "world_master.json"

            # 1) POI intruding into road/sidewalk must FAIL
            w = self._sample_cadastre_world()
            w["pois"][0]["center"] = [260.0, 310.0]  # r_main y=300 hw=5 sw=2.4 => edge 307.4; poi south wall at 303.0
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("p_med1" in e and "Straße" in e for e in res["errors"]), res["errors"])

            # 2) Two overlapping pavedZones must FAIL
            w = self._sample_cadastre_world()
            w["pavedZones"].append({
                "id": "pz_overlap_test",
                "name": "Overlap",
                "kind": "parking_lot",
                "surface": "asphalt",
                "center": [266.0, 323.0],
                "sizeMeters": [16.0, 20.0],
                "rotationY": 0,
                "linkedPoiId": None,
                "borderFence": False,
                "accessRoadIds": ["r_main"],
                "containedBuildingIds": [],
                "polygon": [[260.0, 304.85], [280.0, 304.85], [280.0, 330.0], [260.0, 330.0]],
            })
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("Überlappung" in e for e in res["errors"]), res["errors"])

            # 3) Silo outside any pavedZone must FAIL
            w = self._sample_cadastre_world()
            w["sectorFeatures"] = {"silos": [{"id": "silo_grass", "center": [100.0, 100.0], "radiusMeters": 7.0, "kind": "silo"}]}
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("silo_grass" in e and "Wiese" in e for e in res["errors"]), res["errors"])

            # 4) Detached accessDriveway (> 2.5m from any road) must FAIL
            w = self._sample_cadastre_world()
            w["pavedZones"][0]["accessDriveways"] = [{"id": "acc_bad", "roadId": "r_main", "start": [260.0, 320.0], "end": [260.0, 330.0], "widthMeters": 6.0}]
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("acc_bad" in e for e in res["errors"]), res["errors"])

            # 5) pipeBridge running parallel along a road (> 8.0m) must FAIL
            w = self._sample_cadastre_world()
            w["sectorFeatures"] = {"pipeBridges": [{"id": "pb_bad", "widthMeters": 3.5, "points": [[120.0, 300.0], [200.0, 300.0]]}]}
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("pb_bad" in e and "parallel" in e for e in res["errors"]), res["errors"])

    def test_highway_terrain_level_and_asphalt_splat(self):
        """Regression test for Map05 r_b54_zubringer bug: highway must have <= 3.0° cross-slope & asphalt splat."""
        with tempfile.TemporaryDirectory() as tmp:
            w = _sample_world()
            w["terrain"]["slopeDirection"] = [1.0, 0.0]
            w["terrain"]["slopeDeltaMeters"] = 8.0
            w["roads"].append({
                "id": "r_hw", "name": "B54", "kind": "highway",
                "widthMeters": 13.0, "surface": "asphalt",
                "points": [[80.0, 40.0], [80.0, 300.0], [80.0, 560.0]],
            })
            w["roads"][0]["points"] = [[40.0, 300.0], [80.0, 300.0], [300.0, 300.0], [560.0, 300.0]]
            p = Path(tmp) / "world_master.json"
            p.write_text(json.dumps(w), encoding="utf-8")
            gt.generate_terrain(p)
            res = vw.validate_world(p, check_terrain=True)
            self.assertTrue(res["passed"], f"Highway validation failed: {res['errors']}")
            self.assertLessEqual(res["stats"]["terrain"]["maxRoadCrossSlopeDeg"], 3.0)
            arr = np.asarray(Image.open(Path(tmp) / "terrain_splatmap.png").convert("RGBA"), dtype=np.uint8)
            # Sample midpoint of highway at (80, 160) => PNG row inverted (y=0 at bottom)
            res_n = arr.shape[0]
            ix = int(round((80.0 / 600.0) * (res_n - 1)))
            iy = res_n - 1 - int(round((160.0 / 600.0) * (res_n - 1)))
            r_val, g_val, b_val, a_val = [int(v) for v in arr[iy, ix]]
            self.assertGreater(r_val, 200, f"Highway centerline must be asphalt (R), got RGBA=({r_val},{g_val},{b_val},{a_val})")

    def test_sector_01_paved_zone_perimeters_and_border_style_validation(self):
        """Regression test for Issue #94: Map01 yards use fences and shop parking lots use walls/hedges."""
        s01_path = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "sector_01_lindenstrasse" / "world_master.json"
        s01 = json.loads(s01_path.read_text(encoding="utf-8"))
        pz_by_id = {pz["id"]: pz for pz in s01["pavedZones"]}

        expected_styles = {
            "pz_nahkauf_parking": "hedge",
            "pz_apotheke_forecourt": "low_wall",
            "pz_arztpraxis_apron": "hedge",
            "pz_werkstatt_yard_nord": "chainlink",
            "pz_werkstatt_yard_sued": "chainlink",
            "pz_checkpoint_triage": "chainlink",
            "pz_garagenhof_yard": "metal_mesh",
            "pz_trafo_yard": "chainlink",
        }
        for pzid, style in expected_styles.items():
            self.assertIn(pzid, pz_by_id, f"Missing pavedZone '{pzid}' in sector_01")
            pz = pz_by_id[pzid]
            self.assertTrue(pz.get("borderFence"), f"{pzid} must have borderFence=true (Issue #94)")
            self.assertEqual(pz.get("borderStyle"), style, f"{pzid} borderStyle mismatch")

        with tempfile.TemporaryDirectory() as tmp:
            p = Path(tmp) / "world_master.json"
            w = self._sample_cadastre_world()
            w["pavedZones"][0]["borderFence"] = True
            w["pavedZones"][0]["borderStyle"] = "invalid_picket"
            p.write_text(json.dumps(w), encoding="utf-8")
            res = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res["passed"])
            self.assertTrue(any("borderStyle" in e for e in res["errors"]), res["errors"])

            w["pavedZones"][0]["borderFence"] = False
            w["pavedZones"][0]["borderStyle"] = "chainlink"
            p.write_text(json.dumps(w), encoding="utf-8")
            res2 = vw.validate_world(p, check_terrain=False)
            self.assertFalse(res2["passed"])
            self.assertTrue(any("borderFence ist false" in e for e in res2["errors"]), res2["errors"])

    def test_issue_132_terraces_stay_inside_lots_and_clear_of_fences(self):
        """Regression test for Issue #132 (Map02_Altstadt alt_d_m6 & systemic Sectors 01-06).

        Ensures WorldCompilerEditor.BuildV4TerracesAndFurniture enforces own-lotPolygon containment,
        neighboring lotPolygon exclusion, PlacementCategory.Fence OBB clearance, safe depth/width
        fitting, and bounded TerraceFurniture clamping — and verifies the site-fitted terrace rule
        against all 6 sectors (including alt_d_m6 at (276, 382), south fence Z=374.7).
        """
        import math

        compiler_path = REPO_ROOT / "Tools" / "UnityBuilders" / "WorldCompilerEditor.cs"
        src = compiler_path.read_text(encoding="utf-8")
        marker = "private static int BuildV4TerracesAndFurniture("
        start = src.find(marker)
        self.assertGreater(start, 0, "BuildV4TerracesAndFurniture missing in WorldCompilerEditor.cs")
        end = src.find("private static int PopulateV4StorytellingVignettes(", start)
        self.assertGreater(end, start, "End marker PopulateV4StorytellingVignettes missing in WorldCompilerEditor.cs")
        body = src[start:end]
        for token in (
            "QuadViolatesLotBoundaries",
            "QuadOverlapsAnyFence",
            "PlacementCategory.Fence",
            "lotEdgeMargin",
            "furnLotMargin",
            "if (maxFurnOff < minFurnOff) continue;",
            "obbFitsTerraceAndLot",
        ):
            self.assertIn(token, body, f"Missing Issue #132 guard '{token}' in BuildV4TerracesAndFurniture")

        def pt_in_poly(x, z, poly):
            inside = False
            n = len(poly)
            for i in range(n):
                x1, z1 = poly[i]
                x2, z2 = poly[(i + 1) % n]
                if ((z1 > z) != (z2 > z)) and (x < (x2 - x1) * (z - z1) / (z2 - z1 + 1e-12) + x1):
                    inside = not inside
            return inside

        def poly_signed_dist(x, z, poly):
            min_d = min(
                vw._point_to_segment_dist(x, z, poly[i][0], poly[i][1], poly[(i + 1) % len(poly)][0], poly[(i + 1) % len(poly)][1])
                for i in range(len(poly))
            )
            return -min_d if pt_in_poly(x, z, poly) else min_d

        def transform_local(lx, lz, cx, cz, rot_deg):
            rad = math.radians(rot_deg)
            c, s = math.cos(rad), math.sin(rad)
            return (cx + lx * c + lz * s, cz - lx * s + lz * c)

        def dir_to_world(d, rot_deg):
            vx, vz = {"N": (0, 1), "S": (0, -1), "E": (1, 0), "W": (-1, 0)}[d]
            rad = math.radians(rot_deg)
            c, s = math.cos(rad), math.sin(rad)
            return (vx * c + vz * s, -vx * s + vz * c)

        def fit_terrace(wx, wz, odx, odz, tx, tz, own_lot, other_lots, margin=0.22):
            for d_end in (3.24, 2.64, 2.24):
                for w_try in (4.4, 3.8, 3.2):
                    hw = w_try * 0.5
                    p0l = (wx + odx * 0.04 - tx * hw, wz + odz * 0.04 - tz * hw)
                    p0r = (wx + odx * 0.04 + tx * hw, wz + odz * 0.04 + tz * hw)
                    p1r = (wx + odx * d_end + tx * hw, wz + odz * d_end + tz * hw)
                    p1l = (wx + odx * d_end - tx * hw, wz + odz * d_end - tz * hw)
                    mid = (0.25 * (p0l[0] + p0r[0] + p1r[0] + p1l[0]), 0.25 * (p0l[1] + p0r[1] + p1r[1] + p1l[1]))
                    spts = [p0l, p0r, p1r, p1l, mid,
                            (0.5 * (p0l[0] + p0r[0]), 0.5 * (p0l[1] + p0r[1])),
                            (0.5 * (p1l[0] + p1r[0]), 0.5 * (p1l[1] + p1r[1])),
                            (0.5 * (p0l[0] + p1l[0]), 0.5 * (p0l[1] + p1l[1])),
                            (0.5 * (p0r[0] + p1r[0]), 0.5 * (p0r[1] + p1r[1]))]
                    if own_lot and any(poly_signed_dist(px, pz, own_lot) > -margin for px, pz in spts):
                        continue
                    if any(poly_signed_dist(px, pz, ol) < margin for ol in other_lots for px, pz in spts):
                        continue
                    return spts
            return None

        maps_dir = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps"
        for sector_dir in sorted(maps_dir.glob("sector_*")):
            wm_path = sector_dir / "world_master.json"
            if not wm_path.exists():
                continue
            wm = json.loads(wm_path.read_text(encoding="utf-8"))
            all_lots = [(ab["id"], ab["lotPolygon"]) for ab in wm.get("archetypeBuildings", []) if ab.get("lotPolygon")]
            for ab in wm.get("archetypeBuildings", []):
                bid = ab["id"]
                if any(s in bid.lower() for s in ("garage", "gartenhaus", "schuppen", "mfh", "markt_pavillon")):
                    continue
                aref = ab.get("archetypeRef")
                if not aref:
                    continue
                ap = sector_dir / aref
                if not ap.exists():
                    continue
                arch = json.loads(ap.read_text(encoding="utf-8"))
                f0 = arch["floors"][0]
                cs, gw, gd = arch["gridCellSizeMeters"], arch["gridWidth"], arch["gridDepth"]
                ox, oz = -gw * cs * 0.5, -gd * cs * 0.5
                cx, cz = ab["center"]
                rot = ab.get("rotationY", 0)
                mx, mz = bool(ab.get("mirrorX", False)), bool(ab.get("mirrorZ", False))
                own_lot = ab.get("lotPolygon")
                other_lots = [lp for oid, lp in all_lots if oid != bid]
                for op in f0.get("openings", []):
                    if op.get("kind") != "D_EXT":
                        continue
                    lbl = (op.get("label") or "").lower()
                    if not any(k in lbl for k in ("terrasse", "garten", "hinter", "hof")):
                        continue
                    x, z, d = op["x"], op["z"], op["dir"]
                    if mx:
                        x = gw - 1 - x
                        d = {"E": "W", "W": "E"}.get(d, d)
                    if mz:
                        z = gd - 1 - z
                        d = {"N": "S", "S": "N"}.get(d, d)
                    ldir = {"N": (0, 1), "S": (0, -1), "E": (1, 0), "W": (-1, 0)}[d]
                    wx, wz = transform_local(ox + (x + 0.5) * cs + ldir[0] * cs * 0.5, oz + (z + 0.5) * cs + ldir[1] * cs * 0.5, cx, cz, rot)
                    odx, odz = dir_to_world(d, rot)
                    fitted = fit_terrace(wx, wz, odx, odz, -odz, odx, own_lot, other_lots)
                    if sector_dir.name == "sector_02_altstadt" and bid == "alt_d_m6" and "hof" in lbl:
                        self.assertIsNone(fitted, "alt_d_m6 south Hoftür (1.3m setback to fence Z=374.7) must NOT emit a protruding terrace!")
                    if fitted is not None and own_lot is not None:
                        self.assertLessEqual(
                            max(poly_signed_dist(px, pz, own_lot) for px, pz in fitted),
                            -0.22 + 1e-6,
                            f"{sector_dir.name}/{bid}: fitted terrace intrudes past lotPolygon fence!",
                        )

    def test_all_six_sectors_terrain_slopes_and_contract_visit_pois(self):
        """Closes Sector 02-06 blindspots: validates terrain/slopes for all 6 sectors and all 22 VisitPoi contract targets."""
        maps_root = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps"
        all_sectors = (
            "sector_01_lindenstrasse",
            "sector_02_altstadt",
            "sector_03_klaerwerk",
            "sector_04_klinik",
            "sector_05_bahnhof",
            "sector_06_chemiepark",
        )
        pois_by_sector: dict[str, list[str]] = {}
        for sector_id in all_sectors:
            world_json = maps_root / sector_id / "world_master.json"
            self.assertTrue(world_json.exists(), f"Missing {world_json}")
            res = vw.validate_world(world_json, check_terrain=True)
            self.assertTrue(res["passed"], f"{sector_id} failed validation: {res['errors']}")
            self.assertEqual(res["warnings"], [], f"{sector_id} unexpected warnings: {res['warnings']}")
            terrain_stats = res["stats"]["terrain"]
            self.assertLessEqual(terrain_stats["maxPoiPadDeltaMeters"], 0.01, f"{sector_id}: maxPoiPadDeltaMeters > 0.01")
            self.assertLess(terrain_stats["maxRoadSlopeDeg"], 32.0, f"{sector_id}: maxRoadSlopeDeg >= 32.0")
            self.assertLessEqual(terrain_stats["maxRoadCrossSlopeDeg"], 3.0, f"{sector_id}: maxRoadCrossSlopeDeg > 3.0")
            self.assertLessEqual(terrain_stats["maxPavedZoneSlopeDeg"], 12.0, f"{sector_id}: maxPavedZoneSlopeDeg > 12.0")

            world_data = json.loads(world_json.read_text(encoding="utf-8"))
            pois_by_sector[sector_id] = [poi["id"] for poi in world_data.get("pois", [])]

        contracts_path = REPO_ROOT / "Assets" / "_Project" / "Data" / "contracts.json"
        self.assertTrue(contracts_path.exists(), f"Missing {contracts_path}")
        contracts_data = json.loads(contracts_path.read_text(encoding="utf-8"))

        visit_poi_objectives = []
        for group_key in ("storyContracts", "repeatableTemplates"):
            for entry in contracts_data.get(group_key, []):
                entry_id = entry.get("contractId") or entry.get("templateId") or "<unknown>"
                for obj in entry.get("objectives", []):
                    if obj.get("type") == "VisitPoi":
                        visit_poi_objectives.append((entry_id, obj.get("sectorId", ""), obj.get("targetId", "")))

        self.assertEqual(len(visit_poi_objectives), 22, f"Expected 22 VisitPoi objectives in contracts.json, got {len(visit_poi_objectives)}")
        for entry_id, sector_id, target_id in visit_poi_objectives:
            self.assertIn(sector_id, pois_by_sector, f"{entry_id}: unknown VisitPoi sectorId '{sector_id}'")
            matches = [pid for pid in pois_by_sector[sector_id] if pid == target_id]
            self.assertEqual(
                len(matches),
                1,
                f"{entry_id}: VisitPoi target '{target_id}' expected uniquely (1x) in {sector_id}/world_master.json, found {len(matches)}",
            )

    def test_bugfixes_156_157_164_167_168_contracts(self):
        """Guards enlarged Turnhalle (#156/#157), Clarifier NavMesh exclusion (#164), smooth curves (#167), and garage-door green-smoke quiet exfils (#168)."""
        # #156 & #157: Turnhalle size, rooms, wood sports floor, and authentic signage (no giant roof crosses)
        s02_dir = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "sector_02_altstadt"
        wm02 = json.loads((s02_dir / "world_master.json").read_text(encoding="utf-8"))
        poi = next(p for p in wm02["pois"] if p["id"] == "poi_turnhalle_lazarett")
        self.assertGreaterEqual(poi["footprintMeters"][0], 24.0)
        self.assertGreaterEqual(poi["footprintMeters"][1], 36.0)

        bdata = json.loads((s02_dir / poi["buildingRef"]).read_text(encoding="utf-8"))
        self.assertEqual(bdata["style"]["floorMaterial"], "Mat_POI_S02_GymSportsParquet")
        self.assertEqual(vf.validate_building(s02_dir / poi["buildingRef"]), 0)
        for req_room in ("gym_court", "gym_foyer", "gym_locker", "bathroom", "storage_alcove", "emergency_op"):
            self.assertIn(req_room, bdata["rooms"], f"Turnhalle missing room '{req_room}'")
        self.assertTrue(bdata["rooms"]["emergency_op"].get("antidoteEligible"))

        import re

        s02_v6_src = (REPO_ROOT / "Tools" / "Blender" / "build_poi_v6_sector02.py").read_text(encoding="utf-8")
        turnhalle_start = s02_v6_src.find("def build_turnhalle_lazarett()")
        self.assertGreater(turnhalle_start, 0, "Missing build_turnhalle_lazarett() in build_poi_v6_sector02.py")
        turnhalle_end = s02_v6_src.find("\ndef build_", turnhalle_start + 1)
        turnhalle_body = s02_v6_src[turnhalle_start:turnhalle_end if turnhalle_end > turnhalle_start else len(s02_v6_src)]
        self.assertIn("POI_V6_S02_turnhalle_lazarett.fbx", turnhalle_body)
        self.assertIn("slot_idx=2", turnhalle_body)
        cross_dirs = re.findall(r'add_red_cross_3d\([^)]*face_dir="([A-Z]+)"', turnhalle_body)
        self.assertGreaterEqual(len(cross_dirs), 1, "Turnhalle V6 must mount facade 3D red cross markers")
        self.assertTrue(set(cross_dirs).issubset({"N", "S", "E", "W"}), f"Turnhalle red crosses must be facade-mounted (no roof cross), got {cross_dirs}")
        self.assertNotIn("Triage_BannerBack", s02_v6_src)
        self.assertNotIn("Triage_CrossH_", s02_v6_src)

        # #168: Quiet tunnel portal closed steel garage door
        hero_src = (REPO_ROOT / "Tools" / "Blender" / "build_hero_landmarks_sectors.py").read_text(encoding="utf-8")
        self.assertIn("GarageDoor_Panel_", hero_src)
        self.assertIn("GarageDoor_HeaderBox", hero_src)
        self.assertIn("GarageDoor_Handle", hero_src)

        # #156/#157, #164, #167, #168 in WorldCompilerEditor.cs
        wc_src = (REPO_ROOT / "Tools" / "UnityBuilders" / "WorldCompilerEditor.cs").read_text(encoding="utf-8")
        for token in (
            "FieldBed_W0",
            "MedShelf_W0",
            "MarkNotWalkableNavMeshModifier(basinGo);",
            "BuildFilletedRoadRows",
            "EmitCrownedPairedStrip",
            "new Color(0.12f, 0.88f, 0.24f, 0.90f)",
            "childLight.color = new Color(0.18f, 0.92f, 0.34f);",
        ):
            self.assertIn(token, wc_src, f"Missing expected fix token '{token}' in WorldCompilerEditor.cs")

    def test_all_60_pois_use_pipeline_v6_and_unique_fbx_assets(self):
        """Phase 6 gate: all 60 POIs across S01..S06 use poi_v6, unique existing FBXs, and only Mat_POI_S0X_* materials."""
        forbidden_exact = {
            "Mat_Plaster",
            "Mat_Plaster_WarmSand",
            "Mat_Plaster_MutedSage",
            "Mat_Plaster_OldTownCream",
            "Mat_ClinkerBrick",
            "Mat_Clinker_DarkBrown",
            "Mat_Concrete",
            "Mat_CorrugatedMetal",
            "Mat_HalfTimber_Altstadt",
            "Mat_RoofSlate",
            "Mat_RoofTiles_Terracotta",
            "Mat_RoofTiles_WeatheredBrown",
            "Mat_Roof_BitumenFlat",
            "Mat_Interior_WallPlaster",
            "Mat_Interior_WallSage",
            "Mat_Interior_WallWarm",
            "Mat_Interior_WallCool",
            "Mat_Interior_FloorTile",
            "Mat_Interior_FloorConcrete",
            "Mat_Interior_WoodFloor",
        }
        forbidden_prefixes = (
            "Mat_V4_Plaster_",
            "Mat_V4_Clinker_",
            "Mat_V4_RoofTiles_",
            "Mat_V4_RoofSlate_",
            "Mat_V4_Interior_",
        )
        sector_specs = (
            ("S01", "sector_01_lindenstrasse"),
            ("S02", "sector_02_altstadt"),
            ("S03", "sector_03_klaerwerk"),
            ("S04", "sector_04_klinik"),
            ("S05", "sector_05_bahnhof"),
            ("S06", "sector_06_chemiepark"),
        )
        maps_root = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps"
        unique_assets: set[str] = set()
        total_pois = 0

        for s_code, sector_id in sector_specs:
            expected_prefix = f"Mat_POI_{s_code}_"
            sdir = maps_root / sector_id
            world = json.loads((sdir / "world_master.json").read_text(encoding="utf-8"))
            pois = world.get("pois") or []
            self.assertEqual(len(pois), 10, f"{sector_id}: expected 10 POIs, got {len(pois)}")

            for poi in pois:
                bpath = sdir / poi["buildingRef"]
                self.assertTrue(bpath.exists(), f"{sector_id}/{poi['id']}: missing buildingRef {bpath}")
                bdata = json.loads(bpath.read_text(encoding="utf-8"))
                self.assertEqual(
                    bdata.get("architecturePipeline"),
                    "poi_v6",
                    f"{bpath.name}: expected architecturePipeline == 'poi_v6'",
                )
                self.assertEqual(
                    bdata.get("v6SectorCode"),
                    s_code,
                    f"{bpath.name}: expected v6SectorCode == '{s_code}'",
                )
                mesh_rel = bdata.get("v6MeshAsset") or ""
                self.assertTrue(mesh_rel, f"{bpath.name}: missing v6MeshAsset")
                mesh_path = REPO_ROOT / mesh_rel
                self.assertTrue(mesh_path.exists(), f"{bpath.name}: v6MeshAsset does not exist on disk: {mesh_rel}")
                self.assertNotIn(mesh_rel.lower(), unique_assets, f"{bpath.name}: duplicate v6MeshAsset '{mesh_rel}'")
                unique_assets.add(mesh_rel.lower())

                style = bdata.get("style") or {}
                checked_mats = 0
                for key, val in style.items():
                    if not key.endswith("Material") or not isinstance(val, str):
                        continue
                    checked_mats += 1
                    self.assertNotIn(val, forbidden_exact, f"{bpath.name} style.{key}: forbidden standard material '{val}'")
                    self.assertFalse(
                        val.startswith(forbidden_prefixes),
                        f"{bpath.name} style.{key}: forbidden residential V4 material '{val}'",
                    )
                    self.assertTrue(
                        val.startswith(expected_prefix),
                        f"{bpath.name} style.{key}: expected '{expected_prefix}*', got '{val}'",
                    )
                self.assertGreaterEqual(checked_mats, 4, f"{bpath.name}: expected >= 4 *Material fields in style")
                total_pois += 1

        self.assertEqual(total_pois, 60)
        self.assertEqual(len(unique_assets), 60)

    def test_s04_klinik_skybridge_spans_nordfluegel_to_hauptbau(self):
        """Regression guard: S04 V6 skybridge spans continuously from Nordfluegel to Hauptbau across r_klinik_innenweg."""
        import re

        s04_src = (REPO_ROOT / "Tools" / "Blender" / "build_poi_v6_sector04.py").read_text(encoding="utf-8")
        start = s04_src.find("def build_klinik_nordfluegel()")
        self.assertGreater(start, 0, "Missing build_klinik_nordfluegel() in build_poi_v6_sector04.py")
        end = s04_src.find("\ndef build_", start + 1)
        body = s04_src[start:end if end > start else len(s04_src)]

        span_match = re.search(r"sb_z0\s*,\s*sb_z1\s*=\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)", body)
        self.assertIsNotNone(span_match, "Expected explicit sb_z0, sb_z1 span in build_klinik_nordfluegel()")
        sb_z0 = float(span_match.group(1))
        sb_z1 = float(span_match.group(2))
        self.assertLessEqual(sb_z0, -51.5, f"Skybridge must reach Hauptbau north wall (<= -51.5), got {sb_z0}")
        self.assertGreaterEqual(sb_z1, -7.5, f"Skybridge must embed into Nordfluegel south wall (>= -7.5), got {sb_z1}")
        self.assertGreaterEqual(sb_z1 - sb_z0, 44.0, f"Skybridge span must be >= 44.0 m, got {sb_z1 - sb_z0:.2f} m")

        # Dedicated walkable floor, solid parapet/bulkhead, ceiling, detail, glass, and grounded piers submeshes
        for bucket in (
            "V6_Floor_Skybridge_Col",
            "V6_HeroSolid_Skybridge_Col",
            "V6_Ceiling_Skybridge_Col",
            "V6_Detail_Skybridge_NoCol",
            "V6_Glass_Skybridge_NoCol",
            "V6_Detail_SkybridgePiers_NoCol",
        ):
            self.assertIn(bucket, body, f"build_klinik_nordfluegel() must emit submesh '{bucket}'")

        # Bridge centered at sb_cx = -3.0, width 4.0m (framed between Hauptbau facade fins X=261..265)
        cx_match = re.search(r"sb_cx\s*,\s*sb_w\s*=\s*(-?\d+(?:\.\d+)?)\s*,\s*(\d+(?:\.\d+)?)", body)
        self.assertIsNotNone(cx_match, "Expected explicit sb_cx, sb_w in build_klinik_nordfluegel()")
        self.assertAlmostEqual(float(cx_match.group(1)), -3.0, places=3)
        self.assertAlmostEqual(float(cx_match.group(2)), 4.0, places=3)

        # Two pier pairs straddling r_klinik_innenweg (local z = -32.0)
        piers_match = re.search(r"for\s+pz\s+in\s*\(([^)]+)\)", body)
        self.assertIsNotNone(piers_match, "Expected pier pair loop 'for pz in (-21.0, -41.0)'")
        pier_zs = [float(tok.strip()) for tok in piers_match.group(1).split(",") if tok.strip()]
        self.assertEqual(sorted(pier_zs), [-41.0, -21.0], f"Expected piers north/south of road at [-41.0, -21.0], got {pier_zs}")

        # Walkable floor top strictly y=4.000m and structural deck/collars strictly >= 3.74m
        floor_box_ys = [
            (float(cy), float(sy))
            for cy, sy in re.findall(
                r'add_box_unity\(\s*"V6_Floor_Skybridge_Col"\s*,\s*[^,]+,\s*(-?\d+(?:\.\d+)?)\s*,\s*[^,]+,\s*[^,]+,\s*(\d+(?:\.\d+)?)',
                body,
            )
        ]
        self.assertGreaterEqual(len(floor_box_ys), 4, "Expected deck, linoleum, and both threshold tongues in V6_Floor_Skybridge_Col")
        self.assertAlmostEqual(max(cy + sy * 0.5 for cy, sy in floor_box_ys), 4.000, places=3)
        self.assertGreaterEqual(min(cy - sy * 0.5 for cy, sy in floor_box_ys), 3.759)

        skybridge_box_ys = [
            (float(cy), float(sy))
            for cy, sy in re.findall(
                r'add_box_unity\(\s*"(?:V6_HeroSolid_Skybridge_Col|V6_Ceiling_Skybridge_Col|V6_Detail_Skybridge_NoCol|V6_Glass_Skybridge_NoCol)"\s*,\s*[^,]+,\s*(-?\d+(?:\.\d+)?)\s*,\s*[^,]+,\s*[^,]+,\s*(\d+(?:\.\d+)?)',
                body,
            )
        ]
        self.assertGreaterEqual(len(skybridge_box_ys), 10, "Expected elevated skybridge kick rail/DIN rails/ceiling/glass/collar boxes")
        for cy, sy in skybridge_box_ys:
            self.assertGreaterEqual(cy - sy * 0.5, 3.739, f"Skybridge element bottom {cy - sy * 0.5:.3f}m < 3.74m")

        # Floor-to-ceiling panoramic glazing (y=4.10..7.22), low kick rail (4.00..4.12), DIN guardrails
        # (4.55, 5.05, 6.05, 7.05) with all clear vertical gaps <= 0.95m, and no half-height knee wall
        glass_boxes = [
            (float(cy), float(sy))
            for cy, sy in re.findall(
                r'add_box_unity\(\s*"V6_Glass_Skybridge_NoCol"\s*,\s*[^,]+,\s*(-?\d+(?:\.\d+)?)\s*,\s*[^,]+,\s*[^,]+,\s*(\d+(?:\.\d+)?)',
                body,
            )
        ]
        self.assertEqual(len(glass_boxes), 1, "Expected continuous floor-to-ceiling glass box in sgn loop")
        g_cy, g_sy = glass_boxes[0]
        self.assertAlmostEqual(g_cy - g_sy * 0.5, 4.10, places=3, msg="Glass must reach down into kick rail (4.10m)")
        self.assertAlmostEqual(g_cy + g_sy * 0.5, 7.22, places=3, msg="Glass must reach ceiling (7.22m)")

        solid_rails = [
            (float(cy), float(sy), mat)
            for cy, sy, mat in re.findall(
                r'add_box_unity\(\s*"V6_HeroSolid_Skybridge_Col"\s*,\s*sb_cx\s*\+\s*sgn\s*\*\s*[^,]+,\s*(-?\d+(?:\.\d+)?)\s*,\s*deck_cz\s*,\s*[^,]+,\s*(\d+(?:\.\d+)?)\s*,\s*deck_len\s*,\s*([A-Z0-9_]+)',
                body,
            )
        ]
        self.assertEqual(len(solid_rails), 5, f"Expected kick rail + 4 DIN horizontal rails, got {solid_rails}")
        rail_ys = sorted(cy for cy, _, _ in solid_rails)
        self.assertEqual(rail_ys, [4.06, 4.55, 5.05, 6.05, 7.05])
        kick_cy, kick_sy, kick_mat = next(r for r in solid_rails if r[0] == 4.06)
        self.assertAlmostEqual(kick_cy - kick_sy * 0.5, 4.00, places=3)
        self.assertAlmostEqual(kick_cy + kick_sy * 0.5, 4.12, places=3)
        self.assertEqual(kick_mat, "M_ALU_DARK")
        sorted_spans = sorted((cy - sy * 0.5, cy + sy * 0.5) for cy, sy, _ in solid_rails)
        for (_, prev_top), (next_bot, _) in zip(sorted_spans, sorted_spans[1:]):
            self.assertLessEqual(next_bot - prev_top, 0.95, f"Clear gap {next_bot - prev_top:.3f}m > 0.95m DIN limit")
        self.assertTrue(
            all(sy < 0.20 for _, sy, _ in solid_rails),
            f"Half-height knee wall must be removed from V6_HeroSolid_Skybridge_Col, got {solid_rails}",
        )
        self.assertIn(
            'add_box_unity("V6_Detail_Skybridge_NoCol", sb_cx + sgn * 1.84, 4.58, bz, 0.04, 0.96, 0.04, M_FRAME_ANO)',
            body,
            "Expected slender vertical guardrail stanchions anchoring kick rail, guard rail & handrail",
        )
        self.assertIn("for bi in range(0, n_bays + 1, 2):", body, "Expected guardrail stanchions every 2 bays")
        self.assertNotIn("4.92", body, "Legacy parapet handrail (y=4.92) must be removed")
        self.assertNotIn("5.07", body, "Legacy parapet sill (y=5.07) must be removed")

        # F1 OPEN portals in both clinic building JSONs
        nf_path = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "sector_04_klinik" / "buildings" / "building_klinik_nordfluegel.json"
        hb_path = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps" / "sector_04_klinik" / "buildings" / "building_klinik_hauptbau.json"
        nf_f1_ops = json.loads(nf_path.read_text(encoding="utf-8"))["floors"][1]["openings"]
        hb_f1_ops = json.loads(hb_path.read_text(encoding="utf-8"))["floors"][1]["openings"]
        self.assertTrue(any(o["x"] == 5 and o["z"] == 1 and o["dir"] == "S" and o["kind"] == "OPEN" for o in nf_f1_ops))
        self.assertTrue(any(o["x"] == 6 and o["z"] == 1 and o["dir"] == "S" and o["kind"] == "OPEN" for o in nf_f1_ops))
        self.assertTrue(any(o["x"] == 7 and o["z"] == 1 and o["dir"] == "S" and o["kind"] == "WIN" for o in nf_f1_ops))
        self.assertTrue(any(o["x"] == 12 and o["z"] == 9 and o["dir"] == "N" and o["kind"] == "OPEN" for o in hb_f1_ops))
        self.assertTrue(any(o["x"] == 11 and o["z"] == 9 and o["dir"] == "E" and o["kind"] == "OPEN" for o in hb_f1_ops))

        # Old stub end-sign must be removed; no forbidden standard materials in builder function
        self.assertNotIn("-20.28", body, "Legacy stub skybridge south end-sign must be removed")
        for forbidden in ("Mat_Plaster", "Mat_Concrete", "Mat_ClinkerBrick", "Mat_CorrugatedMetal", "Mat_RoofSlate", "Mat_V4_"):
            self.assertNotIn(forbidden, body, f"Forbidden standard material '{forbidden}' in build_klinik_nordfluegel()")

        # Confirm pier guard exists in both CatA6 audit files and interior showcase cameras are wired
        qa_test_src = (REPO_ROOT / "Assets" / "_Project" / "Tests" / "EditMode" / "MapFullQaAndInvisibleWallAuditTests.cs").read_text(encoding="utf-8")
        qa_runner_src = (REPO_ROOT / "Tools" / "UnityBuilders" / "MapQaDiagnosticAndScreenshotRunner.cs").read_text(encoding="utf-8")
        self.assertIn('IndexOf("Pier", StringComparison.OrdinalIgnoreCase) < 0', qa_test_src)
        self.assertIn('IndexOf("Pier", StringComparison.OrdinalIgnoreCase) < 0', qa_runner_src)
        self.assertIn("poi_klinik_skybridge_span_day.png", qa_runner_src)
        self.assertIn("poi_klinik_skybridge_span_east_day.png", qa_runner_src)
        self.assertIn("poi_klinik_skybridge_interior_day.png", qa_runner_src)
        self.assertIn("poi_klinik_skybridge_hauptbau_portal_day.png", qa_runner_src)

    def test_validate_floorplan_door_style_and_portal_group_rules(self):
        """Unit test for doorStyle, portalGroup, and styled-OPEN clearance rules in building.schema.json & validate_floorplan.py."""
        expected_styles = {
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
        expected_2cell = {
            "auto_slide_glass",
            "clinic_double_swing",
            "glass_alu_double",
            "historic_portal_double",
            "industrial_steel_double",
        }
        self.assertEqual(vf.VALID_DOOR_STYLES, expected_styles)
        self.assertEqual(vf.STYLES_WITH_2CELL, expected_2cell)

        schema = json.loads((WORLDGEN_DIR / "schemas" / "building.schema.json").read_text(encoding="utf-8"))
        opening_item = schema["properties"]["floors"]["items"]["properties"]["openings"]["items"]
        self.assertEqual(set(opening_item["properties"]["doorStyle"]["enum"]), expected_styles)
        self.assertEqual(opening_item["properties"]["portalGroup"]["type"], "string")
        self.assertGreaterEqual(opening_item["properties"]["portalGroup"]["minLength"], 1)

        def _base_building() -> dict:
            return {
                "schemaVersion": "1.0",
                "buildingId": "test_doors",
                "displayName": "Test Doors",
                "sectorId": "test",
                "gridCellSizeMeters": 2.0,
                "floorHeightMeters": 3.6,
                "gridWidth": 4,
                "gridDepth": 3,
                "worldPlacement": {"centerX": 0, "baseY": 0, "centerZ": 0, "rotationY": 0},
                "style": {
                    "groundExteriorMaterial": "M",
                    "upperExteriorMaterial": "M",
                    "interiorWallMaterial": "M",
                    "floorMaterial": "M",
                    "roofStyle": "flat_parapet",
                },
                "rooms": {
                    "r_a": {"label": "A", "roomType": "hall"},
                    "r_b": {"label": "B", "roomType": "office"},
                },
                "floors": [
                    {
                        "floorIndex": 0,
                        "code": "EG",
                        "label": "EG",
                        "tiles": [
                            ["F", "F", "F", "F"],
                            ["F", "F", "F", "F"],
                            ["F", "F", "F", "F"],
                        ],
                        "roomGrid": [
                            ["r_a", "r_a", "r_b", "r_b"],
                            ["r_a", "r_a", "r_b", "r_b"],
                            ["r_a", "r_a", "r_b", "r_b"],
                        ],
                        "openings": [
                            {"x": 0, "z": 0, "dir": "S", "kind": "D_EXT", "doorStyle": "glass_alu_double", "portalGroup": "main_south"},
                            {"x": 1, "z": 0, "dir": "S", "kind": "D_EXT", "doorStyle": "glass_alu_double", "portalGroup": "main_south"},
                            {"x": 3, "z": 2, "dir": "N", "kind": "D_EXT", "doorStyle": "steel_single"},
                            {"x": 1, "z": 1, "dir": "E", "kind": "D_INT", "doorStyle": "clinic_single"},
                            {"x": 3, "z": 1, "dir": "E", "kind": "OPEN", "doorStyle": "clinic_double_swing"},
                        ],
                        "anchors": [],
                    }
                ],
                "stairs": [],
            }

        def _validate(bdata: dict) -> int:
            with tempfile.TemporaryDirectory() as tmp:
                p = Path(tmp) / "test_doors.json"
                p.write_text(json.dumps(bdata), encoding="utf-8")
                return vf.validate_building(p)

        # 1) Valid baseline passes (including 2-cell D_EXT, 1-cell D_EXT/D_INT, and styled OPEN)
        self.assertEqual(_validate(_base_building()), 0)

        # 2) Valid 2-cell OPEN portalGroup passes
        b = _base_building()
        b["floors"][0]["openings"].extend([
            {"x": 0, "z": 2, "dir": "N", "kind": "OPEN", "doorStyle": "clinic_double_swing", "portalGroup": "sky_n"},
            {"x": 1, "z": 2, "dir": "N", "kind": "OPEN", "doorStyle": "clinic_double_swing", "portalGroup": "sky_n"},
        ])
        self.assertEqual(_validate(b), 0)

        # 3) Invalid doorStyle token fails
        b = _base_building()
        b["floors"][0]["openings"][2]["doorStyle"] = "wooden_fantasy_gate"
        self.assertNotEqual(_validate(b), 0)

        # 4) doorStyle on WIN fails
        b = _base_building()
        b["floors"][0]["openings"].append({"x": 0, "z": 1, "dir": "W", "kind": "WIN", "doorStyle": "steel_single"})
        self.assertNotEqual(_validate(b), 0)

        # 5) Single orphan portalGroup fails
        b = _base_building()
        b["floors"][0]["openings"][1].pop("portalGroup")
        self.assertNotEqual(_validate(b), 0)

        # 6) portalGroup with 3 members fails
        b = _base_building()
        b["floors"][0]["openings"].append(
            {"x": 2, "z": 0, "dir": "S", "kind": "D_EXT", "doorStyle": "glass_alu_double", "portalGroup": "main_south"}
        )
        self.assertNotEqual(_validate(b), 0)

        # 7) Mismatched dir fails
        b = _base_building()
        b["floors"][0]["openings"][1] = {"x": 0, "z": 0, "dir": "W", "kind": "D_EXT", "doorStyle": "glass_alu_double", "portalGroup": "main_south"}
        self.assertNotEqual(_validate(b), 0)

        # 8) Non-adjacent cells fail (gap of 2 along S wall)
        b = _base_building()
        b["floors"][0]["openings"][1]["x"] = 2
        self.assertNotEqual(_validate(b), 0)

        # 9) Adjacent perpendicular to wall tangent fails (x equal on E wall vs z equal check)
        b = _base_building()
        b["floors"][0]["openings"][0] = {"x": 0, "z": 0, "dir": "W", "kind": "D_EXT", "doorStyle": "glass_alu_double", "portalGroup": "side_w"}
        b["floors"][0]["openings"][1] = {"x": 1, "z": 0, "dir": "W", "kind": "D_EXT", "doorStyle": "glass_alu_double", "portalGroup": "side_w"}
        self.assertNotEqual(_validate(b), 0)

        # 10) Non-2cell style in portalGroup fails
        b = _base_building()
        b["floors"][0]["openings"][0]["doorStyle"] = "bunker_blast"
        b["floors"][0]["openings"][1]["doorStyle"] = "bunker_blast"
        self.assertNotEqual(_validate(b), 0)

        # 11) Mismatched doorStyle within portalGroup fails
        b = _base_building()
        b["floors"][0]["openings"][1]["doorStyle"] = "auto_slide_glass"
        self.assertNotEqual(_validate(b), 0)

        # 12) Mismatched kind within portalGroup fails
        b = _base_building()
        b["floors"][0]["openings"][1]["kind"] = "OPEN"
        self.assertNotEqual(_validate(b), 0)

        # 13) Loot anchor in OPEN + doorStyle clearance cell fails
        b = _base_building()
        b["floors"][0]["anchors"].append({"x": 3, "z": 1, "kind": "LOOT_MED", "label": "BlockedSkybridge"})
        self.assertNotEqual(_validate(b), 0)

    def test_all_60_poi_v6_floorplans_have_valid_door_styles_and_zero_tent_wood_doors(self):
        """Integration gate: all 60 poi_v6 floorplans pass validation with valid doorStyles & flagship 2-cell portals."""
        maps_root = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps"
        sectors = (
            "sector_01_lindenstrasse",
            "sector_02_altstadt",
            "sector_03_klaerwerk",
            "sector_04_klinik",
            "sector_05_bahnhof",
            "sector_06_chemiepark",
        )
        total_pois = 0
        pois_with_portal_group: set[str] = set()
        seen_buildings: dict[str, dict] = {}

        for sector_id in sectors:
            sdir = maps_root / sector_id
            world = json.loads((sdir / "world_master.json").read_text(encoding="utf-8"))
            for poi in world.get("pois") or []:
                bpath = sdir / poi["buildingRef"]
                self.assertEqual(vf.validate_building(bpath), 0, f"Floorplan failed validation: {bpath}")
                bdata = json.loads(bpath.read_text(encoding="utf-8"))
                bid = bdata["buildingId"]
                seen_buildings[bid] = bdata
                total_pois += 1

                for fl in bdata["floors"]:
                    fi = int(fl["floorIndex"])
                    for op in fl.get("openings", []):
                        kind = op["kind"]
                        if kind in ("D_EXT", "D_INT"):
                            style = op.get("doorStyle")
                            self.assertIn(
                                style,
                                vf.VALID_DOOR_STYLES,
                                f"{bpath.name} F{fi} ({op['x']},{op['z']},{op['dir']}) {kind}: missing/invalid doorStyle={style!r}",
                            )
                        if op.get("portalGroup"):
                            pois_with_portal_group.add(bid)

        self.assertEqual(total_pois, 60)
        self.assertGreaterEqual(
            len(pois_with_portal_group),
            12,
            f"Expected >= 12 flagship POIs with 2-cell portalGroup, got {len(pois_with_portal_group)}: {sorted(pois_with_portal_group)}",
        )

        # Map04 Klinik Skybridge F1 OPEN portals must carry clinic_double_swing
        hb = seen_buildings["building_klinik_hauptbau"]
        hb_f1 = next(fl for fl in hb["floors"] if int(fl["floorIndex"]) == 1)
        hb_portal = next(o for o in hb_f1["openings"] if o["x"] == 12 and o["z"] == 9 and o["dir"] == "N")
        self.assertEqual(hb_portal["kind"], "OPEN")
        self.assertEqual(hb_portal.get("doorStyle"), "clinic_double_swing")

        nf = seen_buildings["building_klinik_nordfluegel"]
        nf_f1 = next(fl for fl in nf["floors"] if int(fl["floorIndex"]) == 1)
        for px in (5, 6):
            nf_portal = next(o for o in nf_f1["openings"] if o["x"] == px and o["z"] == 1 and o["dir"] == "S")
            self.assertEqual(nf_portal["kind"], "OPEN")
            self.assertEqual(nf_portal.get("doorStyle"), "clinic_double_swing")

        # Tents must strictly use tent_vestibule on 100% of their door openings (zero wood/metal doors)
        for tent_id in ("building_sanitaetsstation_sued", "building_feldlazarett"):
            t_data = seen_buildings[tent_id]
            checked_tent_ops = 0
            for fl in t_data["floors"]:
                for op in fl.get("openings", []):
                    if op["kind"] in ("D_EXT", "D_INT") or (op["kind"] == "OPEN" and "doorStyle" in op):
                        checked_tent_ops += 1
                        self.assertEqual(
                            op.get("doorStyle"),
                            "tent_vestibule",
                            f"{tent_id} ({op['x']},{op['z']},{op['dir']}) {op['kind']} must use tent_vestibule, got {op.get('doorStyle')!r}",
                        )
            self.assertGreater(checked_tent_ops, 0, f"{tent_id}: expected door openings")

        # Church main west portal must use historic_portal_gothic
        kirche = seen_buildings["building_kirche_pfarrheim"]
        kirche_f0 = next(fl for fl in kirche["floors"] if int(fl["floorIndex"]) == 0)
        main_west = next(o for o in kirche_f0["openings"] if o["x"] == 0 and o["z"] == 3 and o["dir"] == "W")
        self.assertEqual(main_west.get("doorStyle"), "historic_portal_gothic")

    def test_all_60_poi_v6_structural_realism_gates(self):
        """Regression audit over all 60 POIs (#229, #230, #235, #236, #238, #239, #241)."""
        blender_dir = REPO_ROOT / "Tools" / "Blender"
        maps_root = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps"

        # Load all 60 building JSONs by filename
        bdata_by_file: dict[str, dict] = {}
        for jpath in sorted(maps_root.glob("sector_0*/buildings/building_*.json")):
            bdata_by_file[jpath.name] = json.loads(jpath.read_text(encoding="utf-8"))
        self.assertGreaterEqual(len(bdata_by_file), 60)

        # 1) poi_v6_common.py stair void fascia, ceiling separation, grid skip, closed door seal & glass col
        common_src = (blender_dir / "poi_v6_common.py").read_text(encoding="utf-8")
        self.assertIn('next_tiles[z][x]) == "STAIR_VOID"', common_src)
        self.assertIn("_omitted_ceiling_cells", common_src)
        self.assertIn("Treppenloch-Stirnblende", common_src)
        self.assertIn("upper_slab", common_src)
        self.assertIn("double_sided", common_src)
        self.assertIn("seal_h", common_src)
        # tent_flap must emit WIN_BROKEN shards in V6_Glass_NoCol rather than returning early with V6_Glass_Col
        self.assertGreaterEqual(common_src.count('if op_kind == "WIN_BROKEN":'), 2)
        tent_block = common_src.split('if style == "tent_flap":', 1)[1].split("return", 1)[0]
        self.assertIn('if op_kind == "WIN_BROKEN":', tent_block)
        self.assertIn("V6_Glass_NoCol", tent_block)
        # serum_labor must not place a freestanding glass panel across interior door (3,2,E)/(4,2,W)
        s06_src = (blender_dir / "build_poi_v6_sector06.py").read_text(encoding="utf-8")
        self.assertNotIn('"V6_Glass_Col", -5.0, 1.65, -3.9', s06_src)

        # 2) Intact glazing MUST use V6_Glass_Col; only shards / tiny bottles / skybridge remain NoCol
        for py_path in [blender_dir / "poi_v6_common.py"] + [
            blender_dir / f"build_poi_v6_sector0{i}.py" for i in range(1, 7)
        ]:
            for lineno, line in enumerate(py_path.read_text(encoding="utf-8").splitlines(), 1):
                if "V6_Glass_" in line and "NoCol" in line and not line.lstrip().startswith("#"):
                    allowed = (
                        "V6_Glass_Skybridge_NoCol" in line
                        or (py_path.name == "poi_v6_common.py" and "add_tri_unity" in line)
                        or (py_path.name == "build_poi_v6_sector03.py" and "p.cyl(bx, 1.08" in line)
                        or (py_path.name == "build_poi_v6_sector05.py" and "p.cyl(-1.08, 1.72" in line)
                    )
                    self.assertTrue(allowed, f"Unexpected V6_Glass_*NoCol at {py_path.name}:{lineno}: {line.strip()}")

        # 3) Every sectional door (incl. loop doors) & every steel roof truss across S01-S06
        def _ops_behind(bd: dict, fd: str, cx: float, cz: float, w: float) -> list[dict]:
            gw, gd = int(bd["gridWidth"]), int(bd["gridDepth"])
            cs = float(bd["gridCellSizeMeters"])
            ox, oz = -gw * cs * 0.5, -gd * cs * 0.5
            dx, dz = {"N": (0, 1), "S": (0, -1), "E": (1, 0), "W": (-1, 0)}[fd]
            hits = []
            for op in bd["floors"][0].get("openings", []):
                if str(op["dir"]).upper() != fd:
                    continue
                ex = ox + (int(op["x"]) + 0.5 + dx * 0.5) * cs
                ez = oz + (int(op["z"]) + 0.5 + dz * 0.5) * cs
                # Match actual opening width (WIN ~1.64m, D_EXT ~1.50m) against sectional door width
                if fd in ("N", "S"):
                    if abs(ez - cz) < 0.8 and abs(ex - cx) < (w * 0.5 + 0.82):
                        hits.append(op)
                else:
                    if abs(ex - cx) < 0.8 and abs(ez - cz) < (w * 0.5 + 0.82):
                        hits.append(op)
            return hits

        def _check_door(label: str, bd: dict, fd: str, cx: float, cz: float, w: float, of: float) -> None:
            hits = _ops_behind(bd, fd, cx, cz, w)
            win_hits = [h for h in hits if "WIN" in str(h["kind"]).upper()]
            door_hits = [h for h in hits if str(h["kind"]).upper() in ("D_EXT", "OPEN")]
            self.assertEqual(win_hits, [], f"{label}: WIN hidden behind sectional door: {win_hits}")
            if not door_hits:
                self.assertEqual(of, 0.0, f"{label}: blind sectional door must be closed flush (open_fraction=0.0), got {of}")

        truss_count = 0
        for s_idx in range(1, 7):
            py_path = blender_dir / f"build_poi_v6_sector0{s_idx}.py"
            tree = ast.parse(py_path.read_text(encoding="utf-8"), filename=str(py_path))
            for fn in tree.body:
                if not isinstance(fn, ast.FunctionDef) or not fn.name.startswith("build_") or fn.name.startswith("build_prop_"):
                    continue
                json_file = None
                for node in ast.walk(fn):
                    if isinstance(node, ast.Call) and isinstance(node.func, ast.Name) and node.func.id == "_make_builder":
                        if node.args and isinstance(node.args[0], ast.Constant):
                            json_file = str(node.args[0].value)
                if not json_file or json_file not in bdata_by_file:
                    continue
                bd = bdata_by_file[json_file]
                for node in ast.walk(fn):
                    if not (isinstance(node, ast.Call) and isinstance(node.func, ast.Attribute)):
                        continue
                    if node.func.attr == "add_steel_truss_roof":
                        truss_count += 1
                        kw = {k.arg: ast.unparse(k.value) for k in node.keywords}
                        self.assertEqual(kw.get("flat_top"), "True", f"{fn.name}: truss must use flat_top=True")
                        self.assertTrue("y_top" in kw or "y_top_fn" in kw, f"{fn.name}: truss must specify y_top or y_top_fn")
                    elif node.func.attr == "add_sectional_door":
                        args = [ast.unparse(a) for a in node.args]
                        kw = {k.arg: ast.unparse(k.value) for k in node.keywords}
                        try:
                            cx = float(eval(args[0]))
                            cz = float(eval(args[2]))
                            w = float(eval(kw.get("width", args[3] if len(args) > 3 else "3.0")))
                            fd = str(eval(kw.get("face_dir", args[5] if len(args) > 5 else "'S'"))).upper()
                            of = float(eval(kw.get("open_fraction", "0.0")))
                            _check_door(f"{py_path.name}:{fn.name}:L{node.lineno}", bd, fd, cx, cz, w, of)
                        except NameError:
                            # Explicitly validate dynamic loop builders below
                            continue

        # Explicit check for the 3 loop-based sectional door builders
        for bx, bw in ((-8.90, 2.05), (-3.0, 3.20), (3.0, 3.20)):
            _check_door("S04:rettungswache", bdata_by_file["building_rettungswache.json"], "S", bx, -7.2, bw, 0.76)
        for lcx in (-9.0, -3.0, 3.0):
            _check_door("S05:lokschuppen", bdata_by_file["building_lokschuppen.json"], "N", lcx, 7.22, 3.2, 0.72)
        for bz, of in ((-6.0, 0.78), (-2.0, 0.0), (2.0, 0.78), (6.0, 0.0)):
            _check_door("S06:werksfeuerwehr", bdata_by_file["building_werksfeuerwehr.json"], "W", -13.22, bz, 3.15, of)
        self.assertGreaterEqual(truss_count, 15)

        # 4) Garden V5 separation & depsgraph flush guard (#229, #230)
        garden_src = (blender_dir / "build_garden_dressing_v5.py").read_text(encoding="utf-8")
        self.assertIn("bpy.context.view_layer.update()", garden_src)
        self.assertIn("Vector((0.0, 0.45, 0.0))", garden_src)
        self.assertIn("Vector((-0.02, -0.45, 0.0))", garden_src)

    def test_poi_v6_stairwell_glass_and_door_clearance_guards(self):
        """Regression guards for #244, #245, #246, #247 (S01..S06 POI V6 geometry)."""
        blender_dir = REPO_ROOT / "Tools" / "Blender"
        common_src = (blender_dir / "poi_v6_common.py").read_text(encoding="utf-8")
        s05_src = (blender_dir / "build_poi_v6_sector05.py").read_text(encoding="utf-8")
        s06_src = (blender_dir / "build_poi_v6_sector06.py").read_text(encoding="utf-8")

        # 1) #246: Watertight outward-raked frustum glazing ring (no inverted -cant_angle_deg tilted boxes!)
        self.assertIn("def add_raked_panoramic_glazing_ring(", common_src)
        self.assertNotIn("rot_x_deg=-cant_angle_deg", common_src)
        self.assertNotIn("rot_x_deg=-11.0", s05_src)
        self.assertIn("add_raked_panoramic_glazing_ring(", s05_src)

        # 2) #247: Stellwerk must NOT emit a solid 15.6x13.6 slab covering F2 STAIR_VOID!
        self.assertNotIn('b.add_box_unity("V6_Detail_NoCol", 0.0, 7.98, 0.0, 15.6, 0.34, 13.6', s05_src)

        # 3) #244/#245: Kranwache must NOT have a fake decorative V6_Detail_NoCol exterior staircase!
        s05_tree = ast.parse(s05_src, filename="build_poi_v6_sector05.py")
        kran_fn = next(
            fn for fn in s05_tree.body
            if isinstance(fn, ast.FunctionDef) and fn.name == "build_container_kranwache"
        )
        kran_src = ast.get_source_segment(s05_src, kran_fn) or ""
        self.assertNotIn("M_STAIR", kran_src)

        # 4) #247: Belt cornice & S06 hazard band must skip exterior doorways; S06 louver slats pitch on rot_x_deg!
        self.assertIn("skip_doors: bool = True", common_src)
        self.assertIn("skip_by_side", s06_src)
        self.assertIn("rot_x_deg=rot_x, rot_z_deg=0.0", s06_src)

        # 5) All S01..S06 building floorplans keep STAIR_VOID clear of SOLID and D_EXT/D_INT valid
        maps_dir = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps"
        for sdir in sorted(maps_dir.glob("sector_0*")):
            bdir = sdir / "buildings"
            if not bdir.is_dir():
                continue
            for jp in sorted(bdir.glob("building_*.json")):
                self.assertEqual(vf.validate_building(jp), 0, f"Floorplan validation failed: {jp}")

    def test_survivor_coop_patch_winding_and_no_destructive_decimate_issue266(self):
        """Regression guard for #266 (Survivor left/right shoulder patch inverted winding, pre-bend collapse & decimation)."""
        blender_dir = REPO_ROOT / "Tools" / "Blender"
        gearkit_src = (blender_dir / "char_v3_gearkit.py").read_text(encoding="utf-8")
        chars_src = (blender_dir / "build_characters_rigged.py").read_text(encoding="utf-8")

        # 1) Right-handed patch basis [patch_x, -patch_n, patch_z] (det = +1); never patch_z.cross(-patch_n)!
        self.assertIn("patch_x = (-patch_n).cross(patch_z).normalized()", gearkit_src)
        self.assertNotIn("patch_x = patch_z.cross(-patch_n).normalized()", gearkit_src)

        # 2) Strip pre-bend curvature before computing uniform outward layer_offset so edges never flatten/Z-fight
        self.assertIn("COOP_PATCH_SLEEVE_RADIUS", gearkit_src)
        self.assertIn("pre_bend_y = (lx * lx) / (2.0 * COOP_PATCH_SLEEVE_RADIUS)", gearkit_src)
        self.assertIn("ly_flat = ly - pre_bend_y", gearkit_src)
        self.assertIn("v.co = rloc + patch_n * layer_offset", gearkit_src)

        # 3) Never run Collapse Decimate on patches_obj (delimit=MATERIAL shreds merrow border & chevron into shards)
        self.assertNotIn("_v3_decimate_to_tris(patches_obj", chars_src)
        # Fit patches AFTER jacket_outer decimation so they conform to the shipped sleeve surface
        dec_idx = chars_src.index("_v3_decimate_to_tris(jacket_outer, 1680")
        fit_idx = chars_src.index("patches_obj = gearkit.fit_coop_patches_to_character(jacket_outer, rig)")
        self.assertGreater(fit_idx, dec_idx)


if __name__ == "__main__":
    unittest.main()
