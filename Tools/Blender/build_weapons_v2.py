"""
ZSE Weapon-Pipeline v2 Single-Owner Blender 5.0 FBX Builder
===========================================================
Sole active FBX owner for ALL 27 Weapon-Pipeline v2 assets driven by:
  Tools/Blender/weapon_pipeline_manifest.json

Owned assets (27 FBXs):
  - 1 Skinned FP Arms: FP_Viktor_Arms.fbx
  - 14 Weapons: WP_Carbine556, WP_FireAxe, WP_Pistol9mm, WP_Smg9mm, WP_Shotgun12g,
    WP_CombatKnife, WP_Crowbar, WP_PoliceBaton, WP_Machete, WP_PipeWrench,
    WP_BaseballBat, WP_Sledgehammer, WP_DmrSks, WP_Sniper308
  - 12 Attachments: WP_Mod_Suppressor, WP_Mod_MuzzleBrake, WP_Mod_RedDot,
    WP_Mod_Scope3x, WP_Mod_Scope6x, WP_Mod_ExtMag, WP_Mod_QuickMag,
    WP_Mod_TacLight, WP_Mod_LaserSight, WP_Mod_VerticalGrip, WP_Mod_Bipod,
    WP_Mod_TacticalStock

Usage:
  blender --background --python Tools/Blender/build_weapons_v2.py -- --only batch_new
  blender --background --python Tools/Blender/build_weapons_v2.py -- --only all
  blender --background --python Tools/Blender/build_weapons_v2.py -- --only dm_sks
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

# Explicit Single-Owner FBX manifest for ALL 27 v2 Weapon-Pipeline assets (verified by test_worldgen.py)
OWNED_V2_FBX_FILES = (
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
    "WP_Mod_TacLight.fbx",
    "WP_Mod_LaserSight.fbx",
    "WP_Mod_VerticalGrip.fbx",
    "WP_Mod_Bipod.fbx",
    "WP_Mod_TacticalStock.fbx",
)

WEAPON_ALIASES = {
    "carbine_556": "gun_carbine_556",
    "fire_axe": "melee_fire_axe",
    "pistol_9mm": "gun_pistol_9mm",
    "smg_9mm": "gun_smg_9mm",
    "shotgun_12g": "gun_shotgun_12g",
    "combat_knife": "melee_combat_knife",
    "crowbar": "melee_crowbar",
    "police_baton": "melee_police_baton",
    "machete": "melee_machete",
    "pipe_wrench": "melee_pipe_wrench",
    "baseball_bat": "melee_baseball_bat",
    "sledgehammer": "melee_sledgehammer",
    "dmr_sks": "gun_dmr_sks",
    "sniper_308": "gun_sniper_308",
}

NEW_WEAPON_KEYS = (
    "police_baton",
    "machete",
    "pipe_wrench",
    "baseball_bat",
    "sledgehammer",
    "dmr_sks",
    "sniper_308",
)

NEW_MOD_IDS = (
    "mod_muzzle_brake",
    "mod_scope_3x",
    "mod_scope_6x",
    "mod_quick_mag",
    "mod_laser_sight",
    "mod_vertical_grip",
    "mod_bipod",
    "mod_tactical_stock",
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
    else:
        mat_name = f"Mat_{fbx_name}"
        m = bpy.data.materials.get(mat_name) or bpy.data.materials.new(name=mat_name)
        weapon_obj.data.materials.clear()
        weapon_obj.data.materials.append(m)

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
    valid_choices = (
        ["fp_arms"]
        + list(WEAPON_ALIASES.keys())
        + list(NEW_MOD_IDS)
        + [
            "mod_suppressor",
            "mod_red_dot",
            "mod_extended_mag",
            "mod_tactical_light",
            "mods",
            "new_mods",
            "new_weapons",
            "updated_weapons",
            "batch_new",
            "pilot",
            "phase2",
            "all",
        ]
    )
    parser.add_argument("--only", default="fp_arms", choices=valid_choices)
    parser.add_argument("--skip-bake", action="store_true")
    parser.add_argument("--skip-preview", action="store_true")
    args = parser.parse_args(argv)

    manifest = core.load_manifest()
    weapons_by_id = {w["weaponId"]: w for w in manifest["weapons"]}
    atts_by_id = {a["itemId"]: a for a in manifest["attachments"]}

    if args.only in ("fp_arms", "all"):
        build_and_export_fp_arms(manifest, skip_preview=args.skip_preview)

    target_weapon_ids = []
    if args.only == "all":
        target_weapon_ids = [w["weaponId"] for w in manifest["weapons"]]
    elif args.only == "pilot":
        target_weapon_ids = ["gun_carbine_556", "melee_fire_axe"]
    elif args.only == "phase2":
        target_weapon_ids = ["gun_pistol_9mm", "gun_smg_9mm", "gun_shotgun_12g", "melee_combat_knife", "melee_crowbar"]
    elif args.only == "new_weapons":
        target_weapon_ids = [WEAPON_ALIASES[k] for k in NEW_WEAPON_KEYS]
    elif args.only == "updated_weapons":
        target_weapon_ids = ["gun_carbine_556", "gun_smg_9mm", "gun_shotgun_12g", "melee_fire_axe"]
    elif args.only == "batch_new":
        target_weapon_ids = [WEAPON_ALIASES[k] for k in NEW_WEAPON_KEYS] + [
            "gun_carbine_556",
            "gun_smg_9mm",
            "gun_shotgun_12g",
            "melee_fire_axe",
        ]
    elif args.only in WEAPON_ALIASES:
        target_weapon_ids = [WEAPON_ALIASES[args.only]]

    for wid in target_weapon_ids:
        build_and_export_weapon(manifest, weapons_by_id[wid], args.skip_bake, args.skip_preview)

    target_att_ids = []
    if args.only in ("mods", "pilot", "all"):
        target_att_ids = [a["itemId"] for a in manifest["attachments"]]
    elif args.only in ("new_mods", "batch_new"):
        target_att_ids = list(NEW_MOD_IDS)
    elif args.only in atts_by_id:
        target_att_ids = [args.only]

    for aid in target_att_ids:
        att = atts_by_id[aid]
        if att.get("sourceType") != "proxy_reuse" and att.get("fbxName"):
            build_and_export_attachment(manifest, att, args.skip_bake, args.skip_preview)


if __name__ == "__main__":
    main()
