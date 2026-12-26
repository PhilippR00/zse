"""
ZSE WorldGen — Pipeline v4 Sector 02–06 Floorplan Master Builder (Gate 2)
Generates and validates all 50 bespoke POI building_*.json floorplans and all
19 new sector archetype building_archetype_*.json floorplans across:
  - sector_02_altstadt (promoted from v4_draft)
  - sector_03_klaerwerk
  - sector_04_klinik
  - sector_05_bahnhof
  - sector_06_chemiepark

After generating & validating every floorplan JSON (validate_floorplan.py, exit 0),
harmonizes/snaps parcel walkways to exact archetype D_EXT door thresholds in all 5
world_master.json files, runs validate_world.py --check-terrain on all 5 sectors,
and renders individual CAD blueprints + 15 compact Gate-2 overview sheets:
  - sector_0X_v4_cad_main_pois.png
  - sector_0X_v4_cad_secondary_pois.png
  - sector_0X_v4_cad_archetypes_new.png

Usage:
  python Tools/WorldGen/build_sectors_02_06_floorplans.py [sector_02 sector_03 ...]
"""

from __future__ import annotations

import json
import sys
from pathlib import Path

WORLDGEN_DIR = Path(__file__).resolve().parent
REPO_ROOT = WORLDGEN_DIR.parents[1]
MAPS_ROOT = REPO_ROOT / "Assets" / "_Project" / "Data" / "Maps"
sys.path.insert(0, str(WORLDGEN_DIR))

import validate_floorplan as vf
import validate_world as vw
import render_previews as rp
import build_sectors_02_06_v4 as world_v4

import floorplans_s02_altstadt as fp_s02
import floorplans_s03_klaerwerk as fp_s03
import floorplans_s04_klinik as fp_s04
import floorplans_s05_bahnhof as fp_s05
import floorplans_s06_chemiepark as fp_s06


SECTOR_SPECS = [
    ("sector_02", "sector_02_altstadt", MAPS_ROOT / "sector_02_altstadt", fp_s02, world_v4.build_sector_02),
    ("sector_03", "sector_03_klaerwerk", MAPS_ROOT / "sector_03_klaerwerk", fp_s03, world_v4.build_sector_03),
    ("sector_04", "sector_04_klinik", MAPS_ROOT / "sector_04_klinik", fp_s04, world_v4.build_sector_04),
    ("sector_05", "sector_05_bahnhof", MAPS_ROOT / "sector_05_bahnhof", fp_s05, world_v4.build_sector_05),
    ("sector_06", "sector_06_chemiepark", MAPS_ROOT / "sector_06_chemiepark", fp_s06, world_v4.build_sector_06),
]


def build_all(only_codes: set[str] | None = None, skip_world_regen: bool = False) -> int:
    total_poi_ok = 0
    total_poi_fail = 0
    total_arch_ok = 0
    total_arch_fail = 0
    world_fail = 0

    # Phase A: Generate & validate ALL 19 new sector archetypes first (so sector_06 can reference sector_05's container_bunker!)
    arch_paths_by_code: dict[str, list[Path]] = {}
    for code, sector_id, sdir, mod, _ in SECTOR_SPECS:
        if only_codes and code not in only_codes:
            continue
        arch_dir = sdir / "buildings" / "archetypes"
        arch_dir.mkdir(parents=True, exist_ok=True)
        pdir = REPO_ROOT / "Docs" / "Art" / "WorldGenPreviews" / sector_id
        cad_arch_dir = pdir / "floorplans" / "archetypes"
        cad_arch_dir.mkdir(parents=True, exist_ok=True)

        paths = []
        for fname, bdata in mod.define_archetypes():
            out_path = arch_dir / fname
            out_path.write_text(json.dumps(bdata, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
            rc = vf.validate_building(out_path)
            if rc == 0:
                total_arch_ok += 1
            else:
                total_arch_fail += 1
            rp.render_building(out_path, cad_arch_dir / f"{bdata['buildingId']}_cad.png")
            paths.append(out_path)
        arch_paths_by_code[code] = paths

    # Phase B: Rebuild harmonized world_master.json (with archetypeRef + door-snapped walkways + terrain) and generate all 50 POIs
    for code, sector_id, sdir, mod, world_builder in SECTOR_SPECS:
        if only_codes and code not in only_codes:
            continue

        pdir = REPO_ROOT / "Docs" / "Art" / "WorldGenPreviews" / sector_id
        pdir.mkdir(parents=True, exist_ok=True)
        world_path = sdir / "world_master.json"
        if not skip_world_regen:
            wdata = world_builder()
            world_v4._densify_sector(code, wdata)
            world_v4._assign_archetype_refs_and_metadata(code, wdata)
            world_v4._snap_parcel_walkways_to_doors(sdir, wdata)
            world_path.write_text(json.dumps(wdata, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
            world_v4.gt.generate_terrain(world_path)
            rp.render_world_map(world_path, pdir / f"{code}_coordinate_map_v4.png")

        world = json.loads(world_path.read_text(encoding="utf-8"))
        meta = json.loads((sdir / "terrain_metadata.json").read_text(encoding="utf-8"))

        # Validate updated world_master.json (including walkway-to-door checks & terrain flat pads!)
        wres = vw.validate_world(world_path, check_terrain=True)
        if not wres["passed"] or wres["warnings"]:
            world_fail += 1
            print(f"[ERROR] World validation failed/warned for {code}: errors={wres['errors']}, warnings={wres['warnings']}")

        # Build & validate all 10 POIs
        bmap = mod.build_pois(world, meta)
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
                total_poi_ok += 1
            else:
                total_poi_fail += 1

            cad_out = pdir / "floorplans" / f"{bdata['buildingId']}_cad.png"
            cad_out.parent.mkdir(parents=True, exist_ok=True)
            rp.render_building(out_path, cad_out)

            if poi["tier"] == "main":
                main_paths.append(out_path)
            else:
                sec_paths.append(out_path)

        # Render the 3 Gate-2 CAD overview sheets for this sector
        disp = world["displayName"].upper()
        rp.render_floorplan_sheet(
            main_paths,
            f"PIPELINE v4 (GATE 2) · {disp} — HAUPT-POIs ({len(main_paths)} Gebäude)",
            pdir / f"{code}_v4_cad_main_pois.png",
        )
        rp.render_floorplan_sheet(
            sec_paths,
            f"PIPELINE v4 (GATE 2) · {disp} — NEBEN-POIs ({len(sec_paths)} Gebäude)",
            pdir / f"{code}_v4_cad_secondary_pois.png",
        )
        arch_paths = arch_paths_by_code.get(code, [])
        if arch_paths:
            rp.render_floorplan_sheet(
                arch_paths,
                f"PIPELINE v4 (GATE 2) · {disp} — NEUE SEKTOR-ARCHETYPEN ({len(arch_paths)} Typen)",
                pdir / f"{code}_v4_cad_archetypes_new.png",
            )

    print(
        f"\n=== SECTORS 02–06 FLOORPLANS SUMMARY ===\n"
        f"  POIs:       {total_poi_ok} PASS / {total_poi_fail} FAIL\n"
        f"  Archetypes: {total_arch_ok} PASS / {total_arch_fail} FAIL\n"
        f"  Worlds:     {5 - world_fail if not only_codes else len(only_codes) - world_fail} PASS / {world_fail} FAIL"
    )
    return 0 if (total_poi_fail == 0 and total_arch_fail == 0 and world_fail == 0) else 1


if __name__ == "__main__":
    raw_args = sys.argv[1:]
    skip_world = "--skip-world-regen" in raw_args
    codes = {a for a in raw_args if not a.startswith("--")}
    sys.exit(build_all(only_codes=(codes or None), skip_world_regen=skip_world))
