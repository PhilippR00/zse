"""
ZSE MPFB2 CC0 Asset Diagnostics (Export-Free)
Verifies which MPFB2 .mhclo / .mhmat CC0 assets are installed in the local Blender 5.0
MPFB2 user data directory and checks all required ZSE Character-Pipeline v2 base assets.

Run via:
  blender --background --python Tools/Blender/inspect_mpfb_assets.py
"""

import argparse
import json
import os
import sys

from bl_ext.user_default.mpfb.services.assetservice import AssetService
from bl_ext.user_default.mpfb.services.locationservice import LocationService


REQUIRED_ZSE_ASSETS = {
    "clothes": [
        "male_casualsuit05",
        "cortu_cargo_pants",
        "toigo_wool_pants",
        "shoes03",
        "shoes05",
        "toigo_ankle_boots_male",
        "toigo_gloves_short",
        "mrgreaterthan_m1_helmet",
    ],
    "hair": [
        "short01",
        "short04",
        "cortu_short_messy_hair",
    ],
    "eyebrows": [
        "eyebrow005",
    ],
    "eyes": [
        "high-poly",
        "low-poly",
    ],
}


def inspect_mpfb_assets(json_out=None):
    data_dir = LocationService.get_user_data()
    AssetService.update_all_asset_lists()

    sections = ["clothes", "hair", "eyebrows", "eyelashes", "eyes", "teeth", "tongue", "skins"]
    inventory = {}

    print(f"[MPFB2] User data dir: {data_dir}")
    for sec in sections:
        items = AssetService.list_mhmat_assets(sec) if sec == "skins" else AssetService.list_mhclo_assets(sec)
        by_name = {}
        for path in sorted(items):
            stem = os.path.splitext(os.path.basename(path))[0]
            by_name[stem] = path
        inventory[sec] = by_name
        print(f"  [{sec:10s}] {len(by_name):3d} assets available")

    missing = []
    for sec, req_names in REQUIRED_ZSE_ASSETS.items():
        avail = inventory.get(sec, {})
        for name in req_names:
            if name not in avail:
                missing.append(f"{sec}/{name}")

    if missing:
        print(f"[MPFB2][WARN] Missing required ZSE assets ({len(missing)}): {', '.join(missing)}")
    else:
        print("[MPFB2][OK] All required ZSE Character-Pipeline v2 CC0 assets are installed!")

    if json_out:
        os.makedirs(os.path.dirname(os.path.abspath(json_out)), exist_ok=True)
        with open(json_out, "w", encoding="utf-8") as f:
            json.dump(inventory, f, indent=2, ensure_ascii=False)
        print(f"[MPFB2] Inventory JSON written to {json_out}")

    return len(missing) == 0


def main():
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="Inspect installed MPFB2 CC0 assets (export-free).")
    parser.add_argument("--json", default="", help="Optional path to write full asset inventory JSON.")
    args = parser.parse_args(argv)
    ok = inspect_mpfb_assets(args.json if args.json else None)
    if not ok:
        sys.exit(1)


if __name__ == "__main__":
    main()
