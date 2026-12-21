"""
ZSE Weapon-Pipeline v2 Single-Owner Blender 5.0 FBX Builder
===========================================================
Sole active FBX owner for Weapon-Pipeline v2 assets driven by:
  Tools/Blender/weapon_pipeline_manifest.json

Phase 0 active ownership:
  - FP_Viktor_Arms.fbx (central rigged Viktor v2 First-Person Arm-Rig)
Phase 1 pilot ownership (activated when Phase 1 removes pilot/mods from build_fp_weapons.py):
  - WP_Carbine556.fbx, WP_FireAxe.fbx, WP_Mod_Suppressor.fbx, WP_Mod_RedDot.fbx,
    WP_Mod_ExtMag.fbx, WP_Mod_TacLight.fbx

Usage:
  blender --background --python Tools/Blender/build_weapons_v2.py -- --only fp_arms
  blender --background --python Tools/Blender/build_weapons_v2.py -- --only pilot
  blender --background --python Tools/Blender/build_weapons_v2.py -- --only carbine_556
"""

import argparse
import os
import sys
import bpy

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import weapon_v2_core as core
import weapon_v2_baker as baker
import weapon_v2_preview as preview

# Explicit Single-Owner FBX manifest for ALL 12 v2 Weapon-Pipeline assets (verified by test_worldgen.py)
OWNED_V2_FBX_FILES = (
    "FP_Viktor_Arms.fbx",
    "WP_Carbine556.fbx",
    "WP_FireAxe.fbx",
    "WP_Pistol9mm.fbx",
    "WP_Smg9mm.fbx",
    "WP_Shotgun12g.fbx",
    "WP_CombatKnife.fbx",
    "WP_Crowbar.fbx",
    "WP_Mod_Suppressor.fbx",
    "WP_Mod_RedDot.fbx",
    "WP_Mod_ExtMag.fbx",
    "WP_Mod_TacLight.fbx",
)


def _export_rigid_fbx(objs, filepath):
    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        if o is not None:
            o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        object_types={"MESH", "EMPTY"},
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        bake_space_transform=True,
        path_mode="AUTO",
    )
    print(f"[WEAPON V2 OWNER] Exported rigid FBX: {filepath}")


def _export_skinned_fp_arms_fbx(rig, arms_mesh, filepath):
    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    arms_mesh.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        object_types={"ARMATURE", "MESH", "EMPTY"},
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=False,
        use_mesh_modifiers=False,
        mesh_smooth_type="FACE",
        use_armature_deform_only=True,
        add_leaf_bones=False,
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        bake_anim=False,
        path_mode="AUTO",
    )
    print(f"[WEAPON V2 OWNER] Exported skinned FP Arms FBX: {filepath}")


def build_and_export_fp_arms(manifest, skip_preview=False):
    out_model_dir = os.path.join(REPO_ROOT, manifest["outputModelDir"])
    char_tex_dir = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "Characters")
    prev_dir = os.path.join(REPO_ROOT, manifest["previewDir"])

    rig, arms_mesh, stats = core.build_fp_viktor_arms(char_tex_dir)
    max_tris = int(manifest["fpArms"]["maxTris"])
    if stats["tris"] > max_tris:
        raise RuntimeError(f"FP_Viktor_Arms exceeded poly budget: {stats['tris']} > {max_tris}")

    if not skip_preview:
        preview.render_turntable_contact_sheet(
            [arms_mesh],
            os.path.join(prev_dir, "preview_fp_viktor_arms.png"),
            samples=16,
        )

    fbx_path = os.path.join(out_model_dir, "FP_Viktor_Arms.fbx")
    _export_skinned_fp_arms_fbx(rig, arms_mesh, fbx_path)
    return fbx_path


def build_and_export_weapon(manifest, weapon_entry, skip_bake=False, skip_preview=False):
    out_model_dir = os.path.join(REPO_ROOT, manifest["outputModelDir"])
    out_tex_dir = os.path.join(REPO_ROOT, manifest["outputTextureDir"])
    prev_dir = os.path.join(REPO_ROOT, manifest["previewDir"])

    weapon_obj, anchor_objs, extra_objs, _ = core.build_weapon_asset(weapon_entry, REPO_ROOT)
    fbx_name = weapon_entry["fbxName"]
    tris = core.count_tris([weapon_obj] + extra_objs)
    budget = weapon_entry["polyBudget"]
    if tris < int(budget["minTris"]) or tris > int(budget["maxTris"]):
        raise RuntimeError(
            f"{fbx_name} tri count {tris} outside manifest budget [{budget['minTris']}, {budget['maxTris']}]"
        )

    # Verify required anchors exist
    present_anchors = {a.name for a in anchor_objs}
    missing = [req for req in weapon_entry.get("requiredAnchors", []) if req not in present_anchors]
    if missing:
        raise RuntimeError(f"{fbx_name} missing required anchor(s): {missing}")

    if not skip_bake:
        baker.ensure_shared_micrograin_normal(out_tex_dir, size=256)
        baker.bake_weapon_pbr_maps(
            weapon_obj,
            fbx_name,
            out_tex_dir,
            size=int(weapon_entry.get("textureSize", 1024)),
            samples=int(weapon_entry.get("bakeSamples", 24)),
            extra_hide_objs=extra_objs,
        )

    if not skip_preview:
        preview.render_turntable_contact_sheet(
            [weapon_obj] + extra_objs,
            os.path.join(prev_dir, f"preview_{weapon_entry['weaponId']}.png"),
            samples=20,
        )

    fbx_path = os.path.join(out_model_dir, f"{fbx_name}.fbx")
    _export_rigid_fbx([weapon_obj] + extra_objs + anchor_objs, fbx_path)
    return fbx_path


def build_and_export_attachment(manifest, att_entry, skip_bake=False, skip_preview=False):
    out_model_dir = os.path.join(REPO_ROOT, manifest["outputModelDir"])
    out_tex_dir = os.path.join(REPO_ROOT, manifest["outputTextureDir"])
    prev_dir = os.path.join(REPO_ROOT, manifest["previewDir"])

    att_obj, anchor_objs, extra_objs, _ = core.build_attachment_asset(att_entry)
    fbx_name = att_entry["fbxName"]
    tris = core.count_tris([att_obj] + extra_objs)
    budget = att_entry["polyBudget"]
    if tris < int(budget["minTris"]) or tris > int(budget["maxTris"]):
        raise RuntimeError(
            f"{fbx_name} tri count {tris} outside manifest budget [{budget['minTris']}, {budget['maxTris']}]"
        )

    present_anchors = {a.name for a in anchor_objs}
    missing = [req for req in att_entry.get("requiredAnchors", []) if req not in present_anchors]
    if missing:
        raise RuntimeError(f"{fbx_name} missing required anchor(s): {missing}")

    if not skip_bake:
        baker.ensure_shared_micrograin_normal(out_tex_dir, size=256)
        baker.bake_weapon_pbr_maps(
            att_obj,
            fbx_name,
            out_tex_dir,
            size=int(att_entry.get("textureSize", 512)),
            samples=int(att_entry.get("bakeSamples", 24)),
            extra_hide_objs=extra_objs,
        )

    if not skip_preview:
        preview.render_turntable_contact_sheet(
            [att_obj] + extra_objs,
            os.path.join(prev_dir, f"preview_{att_entry['itemId']}.png"),
            samples=20,
        )

    fbx_path = os.path.join(out_model_dir, f"{fbx_name}.fbx")
    _export_rigid_fbx([att_obj] + extra_objs + anchor_objs, fbx_path)
    return fbx_path


def main():
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="ZSE Weapon-Pipeline v2 Single FBX Owner")
    parser.add_argument(
        "--only",
        default="fp_arms",
        choices=[
            "fp_arms",
            "carbine_556",
            "fire_axe",
            "pistol_9mm",
            "smg_9mm",
            "shotgun_12g",
            "combat_knife",
            "crowbar",
            "mod_suppressor",
            "mod_red_dot",
            "mod_extended_mag",
            "mod_tactical_light",
            "mods",
            "pilot",
            "phase2",
            "all",
        ],
    )
    parser.add_argument("--skip-bake", action="store_true")
    parser.add_argument("--skip-preview", action="store_true")
    args = parser.parse_args(argv)

    manifest = core.load_manifest()
    weapons_by_id = {w["weaponId"]: w for w in manifest["weapons"]}
    atts_by_id = {a["itemId"]: a for a in manifest["attachments"]}

    if args.only in ("fp_arms", "all"):
        build_and_export_fp_arms(manifest, skip_preview=args.skip_preview)

    if args.only in ("carbine_556", "pilot", "all"):
        build_and_export_weapon(manifest, weapons_by_id["gun_carbine_556"], args.skip_bake, args.skip_preview)

    if args.only in ("fire_axe", "pilot", "all"):
        build_and_export_weapon(manifest, weapons_by_id["melee_fire_axe"], args.skip_bake, args.skip_preview)

    if args.only in ("pistol_9mm", "phase2", "all"):
        build_and_export_weapon(manifest, weapons_by_id["gun_pistol_9mm"], args.skip_bake, args.skip_preview)

    if args.only in ("smg_9mm", "phase2", "all"):
        build_and_export_weapon(manifest, weapons_by_id["gun_smg_9mm"], args.skip_bake, args.skip_preview)

    if args.only in ("shotgun_12g", "phase2", "all"):
        build_and_export_weapon(manifest, weapons_by_id["gun_shotgun_12g"], args.skip_bake, args.skip_preview)

    if args.only in ("combat_knife", "phase2", "all"):
        build_and_export_weapon(manifest, weapons_by_id["melee_combat_knife"], args.skip_bake, args.skip_preview)

    if args.only in ("crowbar", "phase2", "all"):
        build_and_export_weapon(manifest, weapons_by_id["melee_crowbar"], args.skip_bake, args.skip_preview)

    if args.only in ("mods", "pilot", "all"):
        for att in manifest["attachments"]:
            if att.get("sourceType") == "proxy_reuse" or not att.get("fbxName"):
                continue
            build_and_export_attachment(manifest, att, args.skip_bake, args.skip_preview)
    elif args.only in atts_by_id:
        att = atts_by_id[args.only]
        if att.get("sourceType") != "proxy_reuse" and att.get("fbxName"):
            build_and_export_attachment(manifest, att, args.skip_bake, args.skip_preview)


if __name__ == "__main__":
    main()
