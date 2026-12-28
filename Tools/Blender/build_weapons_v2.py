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

# Explicit Single-Owner FBX manifest for ALL 38 v2 Weapon-Pipeline assets (verified by test_worldgen.py)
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
    # 11 weapon-specific Extended & Quick-Reload magazines (Issue #183)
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
)

WEAPON_MAG_MOD_IDS = (
    "mod_extended_mag_pistol_9mm",
    "mod_quick_mag_pistol_9mm",
    "mod_extended_mag_smg_9mm",
    "mod_quick_mag_smg_9mm",
    "mod_extended_mag_shotgun_12g",
    "mod_extended_mag_carbine_556",
    "mod_quick_mag_carbine_556",
    "mod_extended_mag_dmr_sks",
    "mod_quick_mag_dmr_sks",
    "mod_extended_mag_sniper_308",
    "mod_quick_mag_sniper_308",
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


def _extend_and_cap_fp_arms(rig, arms_mesh, target_upper_len=0.560, ext_len=0.280):
    """
    Fixes Issue #57 at the mesh/rig root strictly for the FP-only viewmodel (FP_Viktor_Arms.fbx):
      1. Smoothly lengthens UpperArm sleeve span (default 0.263m -> 0.560m, keeping ForeArm,
         cuff, glove, and fingers 100% rigid/undeformed!) so BOTH shoulders stay safely behind/below
         the camera frustum even on long rifles + VerticalGrip at 110 deg VFOV / Ultrawide.
      2. Extends and caps BOTH open shoulder sleeve armholes (+0.280m inward/backward, weighted to
         LeftShoulder/RightShoulder) so zero open hollow sleeve edge can ever appear on screen.
    """
    import bmesh
    from mathutils import Vector

    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")

    side_deltas = {}
    for side in ("Left", "Right"):
        eb_arm = rig.data.edit_bones.get(f"mixamorig:{side}Arm")
        eb_fore = rig.data.edit_bones.get(f"mixamorig:{side}ForeArm")
        if eb_arm is None or eb_fore is None:
            continue
        arm_head = eb_arm.head.copy()
        fore_head = eb_fore.head.copy()
        arm_vec = fore_head - arm_head
        cur_len = arm_vec.length
        if cur_len < 1e-4 or cur_len >= target_upper_len - 1e-3:
            continue
        ua_dir = arm_vec / cur_len
        delta_len = target_upper_len - cur_len
        delta_vec = ua_dir * delta_len
        eb_arm.tail = eb_arm.tail + delta_vec

        # Shift ForeArm + all descendant bones (Hand + fingers) rigidly by delta_vec
        prefix = f"mixamorig:{side}"
        for eb in rig.data.edit_bones:
            if eb.name.startswith(prefix + "ForeArm") or eb.name.startswith(prefix + "Hand"):
                eb.head = eb.head + delta_vec
                eb.tail = eb.tail + delta_vec

        side_deltas[side] = (arm_head, ua_dir, cur_len, delta_vec)

    bpy.ops.object.mode_set(mode="OBJECT")

    # Smoothly shift upper-arm sleeve vertices (leaving t<=0.15 pinned and t>=0.72 rigidly moved with ForeArm/Hand!)
    for v in arms_mesh.data.vertices:
        side = "Left" if v.co.x >= 0.0 else "Right"
        if side not in side_deltas:
            continue
        arm_head, ua_dir, cur_len, delta_vec = side_deltas[side]
        t = (v.co - arm_head).dot(ua_dir) / cur_len
        if t <= 0.15:
            factor = 0.0
        elif t >= 0.72:
            factor = 1.0
        else:
            factor = (t - 0.15) / (0.72 - 0.15)
        if factor > 0.0:
            v.co = v.co + delta_vec * factor
    arms_mesh.data.update()

    # Close & extend both open shoulder sleeve loops backward-inward-downward (weighted to *Shoulder!)
    bm = bmesh.new()
    bm.from_mesh(arms_mesh.data)
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    uv_layer = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
    dvert_layer = bm.verts.layers.deform.active

    vg_idx_by_name = {vg.name: vg.index for vg in arms_mesh.vertex_groups}
    ring_steps = [
        (0.070, 0.94, 0.85, 0.15),
        (0.165, 0.76, 0.96, 0.04),
        (0.280, 0.48, 1.00, 0.00),
    ]
    if ext_len != 0.280:
        scale_e = ext_len / 0.280
        ring_steps = [(d * scale_e, r, ws, wa) for (d, r, ws, wa) in ring_steps]

    for side in ("Left", "Right"):
        sign_x = 1.0 if side == "Left" else -1.0
        sh_name = f"mixamorig:{side}Shoulder"
        arm_name = f"mixamorig:{side}Arm"
        sh_idx = vg_idx_by_name.get(sh_name)
        arm_idx = vg_idx_by_name.get(arm_name)
        if sh_idx is None:
            sh_idx = arms_mesh.vertex_groups.new(name=sh_name).index
            vg_idx_by_name[sh_name] = sh_idx
        if arm_idx is None:
            arm_idx = arms_mesh.vertex_groups.new(name=arm_name).index
            vg_idx_by_name[arm_name] = arm_idx

        # Find largest shoulder boundary loop on this side (material_index == 0, |x| < 0.26)
        b_edges = [
            e for e in bm.edges
            if len(e.link_faces) == 1
            and e.link_faces[0].material_index == 0
            and (e.verts[0].co.x * sign_x) > 0.05
            and abs(e.verts[0].co.x) < 0.26
            and abs(e.verts[1].co.x) < 0.26
        ]
        if not b_edges:
            continue

        # Order loop cyclically
        adj = {}
        for e in b_edges:
            v0, v1 = e.verts[0], e.verts[1]
            adj.setdefault(v0, []).append(v1)
            adj.setdefault(v1, []).append(v0)

        visited = set()
        best_loop = []
        for start in adj:
            if start in visited:
                continue
            loop = []
            cur = start
            prev = None
            while cur is not None and cur not in visited:
                visited.add(cur)
                loop.append(cur)
                nxt = None
                for cand in adj.get(cur, []):
                    if cand != prev and cand not in visited:
                        nxt = cand
                        break
                prev, cur = cur, nxt
            if len(loop) > len(best_loop):
                best_loop = loop

        if len(best_loop) < 6:
            continue

        # Sample each boundary vert's UV so the jacket fabric extends seamlessly
        loop_uvs = []
        for v in best_loop:
            uv_val = Vector((0.5, 0.5))
            for f in v.link_faces:
                if f.material_index == 0:
                    for lp in f.loops:
                        if lp.vert == v:
                            uv_val = Vector(lp[uv_layer].uv)
                            break
                    break
            loop_uvs.append(uv_val)

        # Blend original armhole rim gently toward *Shoulder so forward arm raise never kinks the rim
        if dvert_layer is not None:
            for v in best_loop:
                dv = v[dvert_layer]
                for k in list(dv.keys()):
                    del dv[k]
                dv[sh_idx] = 0.60
                dv[arm_idx] = 0.40

        center = sum((v.co for v in best_loop), Vector((0.0, 0.0, 0.0))) / float(len(best_loop))
        # Extend smoothly straight BACK behind the camera (+Y Blender = -Z Unity), slightly inward & down
        back_dir = Vector((-sign_x * 0.28, 0.92, -0.26)).normalized()

        # Project loop offsets perpendicular to back_dir for a kink-free cylindrical shoulder extension
        mean_r = sum(((v.co - center) - back_dir * (v.co - center).dot(back_dir)).length for v in best_loop) / float(len(best_loop))
        prev_ring = best_loop
        prev_uvs = loop_uvs
        for r_i, (dist_b, rad_scale, w_sh, w_arm) in enumerate(ring_steps):
            ring_center = center + back_dir * dist_b
            cur_ring = []
            cur_uvs = []
            smooth_blend = min(1.0, (r_i + 1) * 0.45)
            for v_orig, uv_orig in zip(best_loop, loop_uvs):
                raw_off = v_orig.co - center
                perp = raw_off - back_dir * raw_off.dot(back_dir)
                perp_len = perp.length
                if perp_len > 1e-5:
                    target_perp = (perp / perp_len) * mean_r
                    blended_perp = perp.lerp(target_perp, smooth_blend)
                else:
                    blended_perp = perp
                # Relax axial offset toward flat cross-section as extension progresses backward
                axial = back_dir * (raw_off.dot(back_dir) * (1.0 - smooth_blend))
                nv_co = ring_center + (blended_perp + axial) * rad_scale
                nv = bm.verts.new(nv_co)
                if dvert_layer is not None:
                    dv = nv[dvert_layer]
                    if w_sh > 0.0:
                        dv[sh_idx] = w_sh
                    if w_arm > 0.0:
                        dv[arm_idx] = w_arm
                cur_ring.append(nv)
                cur_uvs.append(Vector((uv_orig.x, uv_orig.y + (r_i + 1) * 0.05)))

            n = len(best_loop)
            for i in range(n):
                j = (i + 1) % n
                v0, v1, v2, v3 = prev_ring[i], prev_ring[j], cur_ring[j], cur_ring[i]
                f_uvs = [prev_uvs[i], prev_uvs[j], cur_uvs[j], cur_uvs[i]]
                n_est = (v1.co - v0.co).cross(v2.co - v0.co)
                mid_est = (v0.co + v1.co + v2.co + v3.co) * 0.25
                if n_est.dot(mid_est - ring_center) < 0.0:
                    f = bm.faces.new((v0, v3, v2, v1))
                    f_uvs = [prev_uvs[i], cur_uvs[i], cur_uvs[j], prev_uvs[j]]
                else:
                    f = bm.faces.new((v0, v1, v2, v3))
                f.material_index = 0
                f.smooth = True
                for lp, uv_c in zip(f.loops, f_uvs):
                    lp[uv_layer].uv = (uv_c.x, uv_c.y)

            prev_ring = cur_ring
            prev_uvs = cur_uvs

        # Watertight rounded rear cap with guaranteed outward normals along back_dir
        cap_v = bm.verts.new(center + back_dir * (ext_len + 0.032))
        if dvert_layer is not None:
            cap_v[dvert_layer][sh_idx] = 1.0
        cap_uv = sum(prev_uvs, Vector((0.0, 0.0))) / float(len(prev_uvs))
        n = len(prev_ring)
        for i in range(n):
            j = (i + 1) % n
            v0, v1 = prev_ring[i], prev_ring[j]
            n_est = (v1.co - v0.co).cross(cap_v.co - v0.co)
            if n_est.dot(back_dir) < 0.0:
                f = bm.faces.new((v0, cap_v, v1))
                f_uvs = (prev_uvs[i], cap_uv, prev_uvs[j])
            else:
                f = bm.faces.new((v0, v1, cap_v))
                f_uvs = (prev_uvs[i], prev_uvs[j], cap_uv)
            f.material_index = 0
            f.smooth = True
            for lp, uv_c in zip(f.loops, f_uvs):
                lp[uv_layer].uv = (uv_c.x, uv_c.y)

    bm.to_mesh(arms_mesh.data)
    bm.free()
    arms_mesh.data.update()

    _tuck_fp_glove_cuff_inside_sleeve(rig, arms_mesh)

    bpy.ops.object.select_all(action="DESELECT")
    arms_mesh.select_set(True)
    bpy.context.view_layer.objects.active = arms_mesh
    bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)

    return core.count_tris(arms_mesh)


def _tuck_fp_glove_cuff_inside_sleeve(rig, arms_mesh, radial_scale=0.62, full_t=1.035, fade_t=1.065):
    """
    Tucks the hidden interior glove cuff collar (material_index == 1 only, t <= 1.065 along
    ForeArm->Hand) gently inward toward the wrist centerline so corners like v1304/v1278/v1025
    can never poke through the olive jacket cuff on sharp wrist bends (Pistol/SMG/FireAxe),
    while leaving the visible palm, thumb base, and fingers (t >= 1.065) 100% untouched.
    """
    from mathutils import Vector

    vert_mats = [set() for _ in range(len(arms_mesh.data.vertices))]
    for poly in arms_mesh.data.polygons:
        for vi in poly.vertices:
            vert_mats[vi].add(poly.material_index)

    for side in ("Left", "Right"):
        sign_x = 1.0 if side == "Left" else -1.0
        b_fore = rig.data.bones.get(f"mixamorig:{side}ForeArm")
        b_hand = rig.data.bones.get(f"mixamorig:{side}Hand")
        if b_fore is None or b_hand is None:
            continue
        fh = b_fore.head_local
        hh = b_hand.head_local
        axis = hh - fh
        fl = axis.length
        if fl < 1e-4:
            continue
        fd = axis / fl

        cuff_offsets = []
        for v in arms_mesh.data.vertices:
            if (v.co.x * sign_x) <= 0.0 or vert_mats[v.index] != {1}:
                continue
            rel = v.co - fh
            t = rel.dot(fd) / fl
            if 0.96 <= t <= fade_t:
                cuff_offsets.append(rel - fd * (t * fl))
        if not cuff_offsets:
            continue
        c_off = sum(cuff_offsets, Vector((0.0, 0.0, 0.0))) / float(len(cuff_offsets))

        for v in arms_mesh.data.vertices:
            if (v.co.x * sign_x) <= 0.0 or vert_mats[v.index] != {1}:
                continue
            rel = v.co - fh
            t = rel.dot(fd) / fl
            if t >= fade_t:
                continue
            if t <= full_t:
                blend = 1.0
            else:
                u = (fade_t - t) / max(1e-5, fade_t - full_t)
                blend = u * u * (3.0 - 2.0 * u)
            scale = 1.0 - blend * (1.0 - radial_scale)
            axis_pt = fh + fd * (t * fl) + c_off
            v.co = axis_pt + (v.co - axis_pt) * scale

    arms_mesh.data.update()


def build_and_export_fp_arms(manifest, skip_preview=False):
    out_model_dir = os.path.join(REPO_ROOT, manifest["outputModelDir"])
    char_tex_dir = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "Characters")
    prev_dir = os.path.join(REPO_ROOT, manifest["previewDir"])

    rig, arms_mesh, stats = core.build_fp_viktor_arms(char_tex_dir)
    new_tris = _extend_and_cap_fp_arms(rig, arms_mesh, target_upper_len=0.580, ext_len=0.280)
    stats["tris"] = new_tris
    print(f"[WEAPON V2 OWNER] Extended & capped FP_Viktor_Arms shoulders/upper-arm: {new_tris} tris")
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

    # Split tagged standard magazine AFTER baking so Mag_Standard shares exact single atlas & AO!
    mag_std_obj = core.separate_standard_mag_child(weapon_obj, child_name="Mag_Standard")
    if mag_std_obj is not None:
        extra_objs = list(extra_objs) + [mag_std_obj]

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
        + list(WEAPON_MAG_MOD_IDS)
        + [
            "mod_suppressor",
            "mod_red_dot",
            "mod_extended_mag",
            "mod_tactical_light",
            "mods",
            "new_mods",
            "weapon_mags",
            "issue_183",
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
    for wa in manifest.get("weaponSpecificAttachments", []):
        atts_by_id[wa["itemId"]] = wa

    if args.only in ("fp_arms", "all"):
        build_and_export_fp_arms(manifest, skip_preview=args.skip_preview)

    target_weapon_ids = []
    if args.only == "all":
        target_weapon_ids = [w["weaponId"] for w in manifest["weapons"]]
    elif args.only == "pilot":
        target_weapon_ids = ["gun_carbine_556", "melee_fire_axe"]
    elif args.only == "phase2":
        target_weapon_ids = ["gun_pistol_9mm", "gun_smg_9mm", "gun_shotgun_12g", "melee_combat_knife", "melee_crowbar"]
    elif args.only == "issue_183":
        target_weapon_ids = [
            "gun_pistol_9mm",
            "gun_smg_9mm",
            "gun_shotgun_12g",
            "gun_carbine_556",
            "gun_dmr_sks",
            "gun_sniper_308",
        ]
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
    if args.only in ("mods", "all"):
        target_att_ids = [a["itemId"] for a in manifest["attachments"]] + list(WEAPON_MAG_MOD_IDS)
    elif args.only == "pilot":
        target_att_ids = [a["itemId"] for a in manifest["attachments"]]
    elif args.only == "weapon_mags":
        target_att_ids = list(WEAPON_MAG_MOD_IDS)
    elif args.only == "issue_183":
        target_att_ids = ["mod_red_dot", "mod_tactical_light", "mod_laser_sight", "mod_tactical_stock"] + list(WEAPON_MAG_MOD_IDS)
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
