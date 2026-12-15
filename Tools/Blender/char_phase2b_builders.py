"""
ZSE Character-Overhaul Phase 2B Builders (Blender 5.0 + MPFB 2.0.18 CC0)
Shared 64-bone mixamo_unity Humanoid rig facing -Y in Blender (-> native +Z forward in Unity, ZERO 180-deg hack!):
  1. Char_Zombie_Walker.fbx  (6 animations: Idle, Walk_Shamble, Chase, Attack_Bite, Hit_React, Death)
  2. Char_Zombie_Runner.fbx  (4 animations: Idle_Twitch, Sprint_Aggressive, Attack_Slash, Death)
  3. Char_Raider_Firearm.fbx (7 animations + 9mm Pistol on Anchor_Hand_R + MuzzleAnchor)
  4. Char_Raider_Melee.fbx   (7 animations + Machete on Anchor_Hand_R + WeaponTipAnchor)
"""

import math
import os
import bpy
import bmesh
from mathutils import Vector, Euler, Matrix

from char_skin_baker import (
    create_normalized_mpfb_human,
    get_zombie_walker_macro,
    get_zombie_runner_macro,
    get_raider_macro,
    remove_helper_geometry,
)

# Imported lazily from build_characters_rigged at call time to avoid circular import issues.


# ---------------------------------------------------------------------------
# Blender 5.0 Slotted Action Helpers
# ---------------------------------------------------------------------------

def reset_pose_bones(rig):
    for pb in rig.pose.bones:
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_mode = "XYZ"
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)


def begin_action(rig, name, frame_end):
    reset_pose_bones(rig)
    action = bpy.data.actions.new(name=name)
    action.use_fake_user = True
    if rig.animation_data is None:
        rig.animation_data_create()
    rig.animation_data.action = action
    bpy.context.scene.render.fps = 30
    bpy.context.scene.frame_start = 1
    bpy.context.scene.frame_end = frame_end
    return action


def finalize_slotted_action(action):
    """Applies smooth Bezier interpolation across Blender 5.0 Slotted Action channelbags."""
    fcurves = []
    if hasattr(action, "fcurves"):
        fcurves = list(action.fcurves)
    elif hasattr(action, "layers"):
        for layer in action.layers:
            for strip in getattr(layer, "strips", []):
                for cb in getattr(strip, "channelbags", []):
                    fcurves.extend(cb.fcurves)
    for fc in fcurves:
        for kp in fc.keyframe_points:
            kp.interpolation = "BEZIER"
            kp.handle_left_type = "AUTO_CLAMPED"
            kp.handle_right_type = "AUTO_CLAMPED"
    return action


def key_pose_deg(rig, frame, bone_rot_map, hips_loc=None):
    if hips_loc is not None:
        pb_h = rig.pose.bones.get("mixamorig:Hips")
        if pb_h is not None:
            pb_h.location = Vector(hips_loc)
            pb_h.keyframe_insert(data_path="location", frame=frame)
    for bname, deg_xyz in bone_rot_map.items():
        pb = rig.pose.bones.get(bname)
        if pb is None:
            continue
        pb.rotation_mode = "XYZ"
        pb.rotation_euler = Euler(tuple(math.radians(a) for a in deg_xyz), "XYZ")
        pb.keyframe_insert(data_path="rotation_euler", frame=frame)


def key_fingers(rig, frame, curl_deg=18.0, claw=False):
    for side_prefix, sgn in (("Left", 1.0), ("Right", -1.0)):
        for fn, mult in (("Index", 0.9), ("Middle", 1.0), ("Ring", 1.15), ("Pinky", 1.25)):
            c = curl_deg * mult
            key_pose_deg(
                rig,
                frame,
                {
                    f"mixamorig:{side_prefix}Hand{fn}1": (c * (0.6 if claw else 1.0), 0.0, 0.0),
                    f"mixamorig:{side_prefix}Hand{fn}2": (c * (1.45 if claw else 1.0), 0.0, 0.0),
                    f"mixamorig:{side_prefix}Hand{fn}3": (c * (1.25 if claw else 0.7), 0.0, 0.0),
                },
            )
        key_pose_deg(
            rig,
            frame,
            {
                f"mixamorig:{side_prefix}HandThumb1": (curl_deg * 0.45, sgn * 10.0, 0.0),
                f"mixamorig:{side_prefix}HandThumb2": (curl_deg * 0.40, 0.0, 0.0),
            },
        )


def export_rigged_fbx(out_path, objects_to_export, rig):
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects_to_export:
        if o is not None:
            o.select_set(True)
    bpy.context.view_layer.objects.active = rig

    bpy.ops.export_scene.fbx(
        filepath=out_path,
        use_selection=True,
        object_types={"ARMATURE", "MESH", "EMPTY"},
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=False,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        use_armature_deform_only=True,
        add_leaf_bones=False,
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        bake_anim=True,
        bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=True,
        bake_anim_force_startend_keying=True,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.25,
        path_mode="AUTO",
    )


# ---------------------------------------------------------------------------
# Reusable Garment Builders for Zombies & Raiders
# ---------------------------------------------------------------------------

def _extract_body_region(bcr, body_ref, name, keep_fn, decimate_ratio=0.35, mat=None):
    obj = bcr.duplicate_mesh_obj(body_ref, name)
    bcr.filter_faces_keep(obj, keep_fn)
    bcr.decimate_mesh(obj, ratio=decimate_ratio)
    bcr.set_smooth(obj, True)
    if mat is not None:
        bcr.assign_mat(obj, mat)
    bcr.clean_bone_only_vgroups(obj)
    return obj


def _build_hood_up(bcr, body_ref, rig, mat_hood, name="HoodUp", offset_base=0.018, brim_forward=0.028):
    """Builds a clean, non-self-intersecting raised hoodie hood wrapping smoothly from collar over the crown."""
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    neck_b = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= neck_b.z - 0.02]
    crown_z = max(p.z for p in head_pts)
    skull_cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts))
    center = Vector((0.0, skull_cy + 0.012, eye_l.z + 0.008))

    n_seg = 20
    n_rings = 7
    rings = []
    for ir in range(n_rings):
        t = ir / float(n_rings - 1)  # 0 = rear crown, 1 = front hood brim
        ring = []
        for i in range(n_seg):
            u = (i / float(n_seg - 1)) * 2.0 - 1.0  # -1 = left neck, 0 = top crown, +1 = right neck
            ang = u * math.pi * 0.72
            x_dir = math.sin(ang)
            z_dir = math.cos(ang)
            y_dir = -0.25 + (1.0 - t) * 1.10
            d = Vector((x_dir * (0.68 + 0.32 * t), y_dir, z_dir * (0.66 + 0.34 * t))).normalized()

            hit, loc, _, _ = body_ref.ray_cast(center + d * 0.30, -d)
            surf = loc if hit else (center + Vector((d.x * 0.095, d.y * 0.112, d.z * 0.115)))

            drape = offset_base + 0.012 * (1.0 - abs(u) * 0.25)
            p = surf + (surf - center).normalized() * drape
            if t > 0.60:
                p.y -= brim_forward * ((t - 0.60) / 0.40) * (0.35 + 0.65 * max(0.0, z_dir))
            # Smooth collar flare near bottom sides (no abrupt kink -> zero self-intersection!)
            collar_t = max(0.0, (abs(u) - 0.62) / 0.38)
            p.z -= 0.055 * (collar_t * collar_t)
            p.x *= 1.0 + 0.16 * (collar_t * collar_t)
            p.z = min(p.z, crown_z + 0.032)
            ring.append(p)
        rings.append(ring)

    bm = bmesh.new()
    v_rings = [[bm.verts.new(p) for p in r] for r in rings]
    for r_i in range(len(v_rings) - 1):
        for j in range(n_seg - 1):
            bm.faces.new((v_rings[r_i][j], v_rings[r_i][j + 1], v_rings[r_i + 1][j + 1], v_rings[r_i + 1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    hood = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(hood)
    bcr.smooth_mesh(hood, iterations=3, factor=0.45)
    bcr.add_solidify_rim(hood, thickness=0.007, offset=1.0)
    bcr.set_smooth(hood, True)
    bcr.apply_triplanar_uv(hood, scale=2.8)
    bcr.assign_mat(hood, mat_hood)
    bcr.bind_rigid_to_bones(hood, rig, [("mixamorig:Head", 0.78), ("mixamorig:Neck", 0.22)])
    return hood


def _build_face_bandana_or_balaclava(bcr, body_ref, rig, mat_mask, name="FaceMask", high_bridge=True):
    """Builds a clean, zero-clipping tactical lower-face gaiter/bandana covering nose bridge, mouth, chin & neck."""
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    neck_b = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= neck_b.z - 0.03]
    cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts))

    z_top = eye_l.z - (0.014 if high_bridge else 0.026)
    z_bot = neck_b.z - 0.042
    n_seg = 24
    n_rings = 8
    rings = []
    for ir in range(n_rings):
        t = ir / float(n_rings - 1)
        z = z_bot + (z_top - z_bot) * t
        ring = []
        for i in range(n_seg):
            az = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(az), math.sin(az)
            local_z = z + (0.011 * max(0.0, -sa) * t) - (0.010 * max(0.0, sa) * t)
            origin = Vector((0.0, cy, local_z))
            d = Vector((ca, sa, 0.0))
            hit, loc, _, _ = body_ref.ray_cast(origin + d * 0.24, -d)
            surf = loc if hit else (origin + d * 0.075)
            # Generous front clearance over nose bridge & chin -> ZERO skin poke-through!
            front_clear = 0.0085 * max(0.0, -sa)
            pleat = 0.0020 * math.sin(t * math.pi * 4.0)
            out_d = Vector((surf.x, surf.y - cy, 0.0))
            if out_d.length < 1e-4:
                out_d = d
            out_d.normalize()
            ring.append(surf + out_d * (0.0135 + front_clear + pleat))
        rings.append(ring)

    mask = bcr.make_lofted_tube(name, rings, closed_ends=False, mat=mat_mask, uv_scale=3.6)
    bcr.add_solidify_rim(mask, thickness=0.005, offset=1.0)
    bcr.smooth_mesh(mask, iterations=2, factor=0.35)
    bcr.apply_cylindrical_uv(mask, center_xy=(0.0, cy), scale_u=2.6, scale_v=3.8)
    bcr.assign_mat(mask, mat_mask)
    bcr.bind_rigid_to_bones(mask, rig, [("mixamorig:Head", 0.62), ("mixamorig:Neck", 0.38)])
    return mask


def _build_walker_hair_tufts(bcr, body_ref, rig, mat_hair):
    """Builds sparse, matted dark scalp hair silhouette over the Walker's skull matching the turnaround concept."""
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= eye_l.z - 0.01]
    crown_z = max(p.z for p in head_pts)
    skull_cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts))
    center = Vector((0.0, skull_cy, eye_l.z + 0.025))

    n_seg = 20
    n_rings = 6
    rings = []
    for ir in range(n_rings):
        t = ir / float(n_rings - 1)
        elev = math.radians(14.0 + t * 72.0)
        ring = []
        for i in range(n_seg):
            az = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(az), math.sin(az)
            # Receding ragged hairline higher on forehead (-Y), lower at back (+Y)
            local_elev = elev - math.radians(22.0 * sa) * (1.0 - t)
            d = Vector((ca * math.cos(local_elev), sa * math.cos(local_elev), math.sin(local_elev))).normalized()
            hit, loc, _, _ = body_ref.ray_cast(center + d * 0.25, -d)
            surf = loc if hit else (center + d * 0.098)
            tuft = 0.0055 * (0.5 + 0.5 * math.sin(az * 7.0 + t * 4.0)) * (1.0 - 0.4 * t)
            ring.append(surf + (surf - center).normalized() * (0.004 + tuft))
        rings.append(ring)

    bm = bmesh.new()
    vr = [[bm.verts.new(p) for p in r] for r in rings]
    for r_i in range(len(vr) - 1):
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm.faces.new((vr[r_i][j], vr[r_i][jn], vr[r_i + 1][jn], vr[r_i + 1][j]))
    top_v = bm.verts.new(Vector((0.0, skull_cy + 0.006, crown_z + 0.009)))
    for j in range(n_seg):
        jn = (j + 1) % n_seg
        bm.faces.new((vr[-1][j], vr[-1][jn], top_v))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("WalkerHair_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    hair = bpy.data.objects.new("L0_WalkerHair", mesh)
    bpy.context.collection.objects.link(hair)
    bcr.add_solidify_rim(hair, thickness=0.004, offset=1.0)
    bcr.smooth_mesh(hair, iterations=1, factor=0.35)
    bcr.set_smooth(hair, True)
    bcr.apply_cylindrical_uv(hair, center_xy=(0.0, skull_cy), scale_u=3.0, scale_v=3.0)
    bcr.assign_mat(hair, mat_hair)
    bcr.bind_rigid_to_bones(hair, rig, [("mixamorig:Head", 1.0)])
    return hair


def _build_sneakers(bcr, rig, mat_upper, mat_sole):
    """Builds low-profile worn running sneakers for the Runner zombie (distinct silhouette vs heavy boots)."""
    parts = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        foot_b = rig.data.bones[f"mixamorig:{'Left' if side == 'L' else 'Right'}Foot"]
        toe_b = rig.data.bones[f"mixamorig:{'Left' if side == 'L' else 'Right'}ToeBase"]
        ankle_pos = Vector(foot_b.head_local)
        toe_pos = Vector(toe_b.tail_local)

        cx = ankle_pos.x
        y_heel = ankle_pos.y + 0.048
        y_toe = toe_pos.y - 0.036
        y_mid = 0.5 * (y_heel + y_toe)

        n_seg = 12
        sole_rings = []
        for z_lvl, r_mul in ((0.000, 0.96), (0.016, 1.03), (0.028, 0.98)):
            ring = []
            for i in range(n_seg):
                a = 2.0 * math.pi * i / n_seg
                ca, sa = math.cos(a), math.sin(a)
                y_rad = abs(y_toe - y_mid) if sa < 0 else abs(y_heel - y_mid)
                x_rad = 0.052 if sa < 0 else 0.041
                ring.append(Vector((cx + ca * x_rad * r_mul, y_mid + sa * y_rad * r_mul, z_lvl)))
            sole_rings.append(ring)
        parts.append(bcr.make_lofted_tube(f"SneakerSole_{side}", sole_rings, closed_ends=True, mat=mat_sole, uv_scale=4.0))

        up_rings = []
        for z_lvl, yf, yb, rxf, rxb in (
            (0.026, y_toe + 0.004, y_heel - 0.004, 0.050, 0.040),
            (0.058, y_toe + 0.026, y_heel - 0.008, 0.048, 0.040),
            (0.090, ankle_pos.y - 0.062, ankle_pos.y + 0.048, 0.044, 0.043),
            (0.118, ankle_pos.y - 0.048, ankle_pos.y + 0.046, 0.045, 0.044),
        ):
            ym = 0.5 * (yf + yb)
            yr = 0.5 * abs(yb - yf)
            ring = []
            for i in range(n_seg):
                a = 2.0 * math.pi * i / n_seg
                ca, sa = math.cos(a), math.sin(a)
                rx = rxf if sa < 0 else rxb
                ring.append(Vector((cx + ca * rx, ym + sa * yr, z_lvl)))
            up_rings.append(ring)
        parts.append(bcr.make_lofted_tube(f"SneakerUpper_{side}", up_rings, closed_ends=True, mat=mat_upper, uv_scale=3.5))
    return parts


def _build_trousers_generic(bcr, body_ref, rig, mat_pants, z_bottom=0.17, pad_mul=1.0, stripe_mat=None, name_prefix="Pants"):
    """Builds clean quad-lofted jeans or track pants over MPFB legs."""
    body_verts = [v.co for v in body_ref.data.vertices]
    parts = []

    def sample_leg(sign, z_target):
        pts = [p for p in body_verts if abs(p.z - z_target) <= 0.035 and (p.x * sign > 0.005) and abs(p.x) < 0.34]
        if not pts:
            return sign * 0.13, 0.0, 0.068, 0.068
        cx = 0.5 * (min(p.x for p in pts) + max(p.x for p in pts))
        cy = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts))
        rx = max(0.044, 0.5 * (max(p.x for p in pts) - min(p.x for p in pts)))
        ry = max(0.044, 0.5 * (max(p.y for p in pts) - min(p.y for p in pts)))
        return cx, cy, rx, ry

    pelvis_rings = []
    for z_lvl in (0.78, 0.85, 0.92, 0.99):
        pts = [p for p in body_verts if abs(p.z - z_lvl) <= 0.035 and abs(p.x) < 0.28]
        rx = (0.5 * (max(p.x for p in pts) - min(p.x for p in pts)) + 0.015 * pad_mul) if pts else 0.175
        ry = (0.5 * (max(p.y for p in pts) - min(p.y for p in pts)) + 0.015 * pad_mul) if pts else 0.118
        cy = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts)) if pts else 0.0
        pelvis_rings.append([
            Vector((math.cos(2 * math.pi * i / 18) * rx, cy + math.sin(2 * math.pi * i / 18) * ry, z_lvl))
            for i in range(18)
        ])
    parts.append(bcr.make_lofted_tube(f"{name_prefix}_Pelvis", pelvis_rings, closed_ends=True, mat=mat_pants, uv_scale=2.6))

    z_levels = [z_bottom, z_bottom + 0.06, 0.30, 0.42, 0.50, 0.58, 0.70, 0.84]
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        leg_rings = []
        stripe_rings = []
        for z_lvl in z_levels:
            cx, cy, rx, ry = sample_leg(sign, z_lvl)
            pad = (0.016 if z_lvl > 0.22 else 0.011) * pad_mul
            ring = []
            for i in range(14):
                a = 2.0 * math.pi * i / 14
                ca, sa = math.cos(a), math.sin(a)
                fold = 1.0 + 0.032 * math.sin(a * 3.0 + z_lvl * 16.0)
                vx = cx + ca * (rx + pad) * fold
                vy = cy + sa * (ry + pad) * fold
                if sign > 0 and vx < 0.004 and z_lvl < 0.78:
                    vx = 0.004
                elif sign < 0 and vx > -0.004 and z_lvl < 0.78:
                    vx = -0.004
                ring.append(Vector((vx, vy, z_lvl)))
            leg_rings.append(ring)

            if stripe_mat is not None and z_lvl >= z_bottom + 0.02:
                sx = cx + sign * (rx + pad + 0.003)
                stripe_rings.append([
                    Vector((sx, cy - 0.014, z_lvl)),
                    Vector((sx + sign * 0.004, cy - 0.014, z_lvl)),
                    Vector((sx + sign * 0.004, cy + 0.014, z_lvl)),
                    Vector((sx, cy + 0.014, z_lvl)),
                ])

        parts.append(bcr.make_lofted_tube(f"{name_prefix}_Leg_{side}", leg_rings, closed_ends=True, mat=mat_pants, uv_scale=2.6))
        if stripe_mat is not None and len(stripe_rings) >= 2:
            parts.append(bcr.make_lofted_tube(f"{name_prefix}_Stripe_{side}", stripe_rings, closed_ends=True, mat=stripe_mat, uv_scale=4.0))

    return parts


def _build_jacket_or_hoodie(
    bcr,
    body_ref,
    rig,
    mat_outer,
    mat_inner=None,
    open_front=False,
    short_sleeves=False,
    skirt_z=0.78,
    tattered_hem=False,
    kangaroo_pocket=False,
    name="OuterGarment",
):
    """Builds a tailored quad-lofted parka, open zombie coat, or athletic zip-hoodie."""
    body_verts = [v.co for v in body_ref.data.vertices]
    parts = []

    if mat_inner is not None:
        shirt_z = [0.88, 0.98, 1.10, 1.24, 1.36, 1.46]
        s_rings = []
        for z_lvl in shirt_z:
            pts = [p for p in body_verts if abs(p.z - z_lvl) <= 0.035 and abs(p.x) < 0.21]
            rx = (0.5 * (max(p.x for p in pts) - min(p.x for p in pts)) + 0.010) if pts else 0.165
            ry = (0.5 * (max(p.y for p in pts) - min(p.y for p in pts)) + 0.010) if pts else 0.115
            cy = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts)) if pts else 0.0
            s_rings.append([
                Vector((math.cos(2 * math.pi * i / 18) * rx, cy + math.sin(2 * math.pi * i / 18) * ry, z_lvl))
                for i in range(18)
            ])
        parts.append(bcr.make_lofted_tube(f"{name}_InnerShirt", s_rings, closed_ends=True, mat=mat_inner, uv_scale=2.8))

    torso_z = [skirt_z, skirt_z + 0.08, 0.94, 1.05, 1.18, 1.31, 1.40, 1.465, 1.505]
    n_tseg = 22
    torso_rings = []
    for zi, z_lvl in enumerate(torso_z):
        x_lim = 0.215 if z_lvl < 1.34 else 0.24
        pts = [p for p in body_verts if abs(p.z - z_lvl) <= 0.035 and abs(p.x) < x_lim]
        rx = 0.5 * (max(p.x for p in pts) - min(p.x for p in pts)) if pts else 0.175
        ry = 0.5 * (max(p.y for p in pts) - min(p.y for p in pts)) if pts else 0.118
        cy = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts)) if pts else 0.0

        if z_lvl >= 1.495:
            # Smooth rounded neckline opening tucking under collar/hood!
            rx = 0.102
            ry = 0.098
        else:
            pad_x = 0.030 if z_lvl <= 1.02 else (0.022 if z_lvl <= 1.42 else 0.016)
            pad_y = 0.028 if z_lvl <= 1.02 else 0.020
            rx = max(rx + pad_x, 0.178 if z_lvl <= 1.42 else 0.155)
            ry = max(ry + pad_y, 0.130 if z_lvl <= 1.42 else 0.115)

        ring = []
        for i in range(n_tseg):
            if open_front:
                # Open V-front gap showing bloody shirt underneath (-Y is front, angle -pi/2)
                a = -math.pi * 0.34 + (math.pi * 1.68) * (i / float(n_tseg - 1))
            else:
                a = 2.0 * math.pi * i / n_tseg
            ca, sa = math.cos(a), math.sin(a)
            fold = 1.0 + 0.022 * math.sin(a * 4.0 + z_lvl * 15.0)
            sx = math.copysign(abs(ca) ** 0.85, ca) * rx * fold
            sy = math.copysign(abs(sa) ** 0.85, sa) * ry * fold
            dz = (0.024 * math.sin(i * 2.7)) if (tattered_hem and zi == 0) else 0.0
            ring.append(Vector((sx, cy + sy, z_lvl + dz)))
        torso_rings.append(ring)

    if open_front:
        bm = bmesh.new()
        vr = [[bm.verts.new(p) for p in r] for r in torso_rings]
        for r_i in range(len(vr) - 1):
            for j in range(n_tseg - 1):
                bm.faces.new((vr[r_i][j], vr[r_i][j + 1], vr[r_i + 1][j + 1], vr[r_i + 1][j]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        mesh = bpy.data.meshes.new(f"{name}_Torso_Mesh")
        bm.to_mesh(mesh)
        bm.free()
        torso_obj = bpy.data.objects.new(f"{name}_Torso", mesh)
        bpy.context.collection.objects.link(torso_obj)
        bcr.add_solidify_rim(torso_obj, thickness=0.008, offset=1.0)
        bcr.set_smooth(torso_obj, True)
        bcr.apply_triplanar_uv(torso_obj, scale=2.5)
        bcr.assign_mat(torso_obj, mat_outer)
    else:
        torso_obj = bcr.make_lofted_tube(f"{name}_Torso", torso_rings, closed_ends=True, mat=mat_outer, uv_scale=2.5)
    parts.append(torso_obj)

    # Sleeves (full length or pushed-up forearm sleeves for Runner!)
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        pref = "Left" if side == "L" else "Right"
        p_sh = Vector(rig.data.bones[f"mixamorig:{pref}Arm"].head_local)
        p_el = Vector(rig.data.bones[f"mixamorig:{pref}ForeArm"].head_local)
        p_wr = Vector(rig.data.bones[f"mixamorig:{pref}Hand"].head_local)
        p_root = p_sh + Vector((-sign * 0.062, 0.0, -0.015))

        if short_sleeves:
            stations = [
                (p_root, 0.046, 0.050),
                (p_sh, 0.062, 0.064),
                (p_sh.lerp(p_el, 0.45), 0.058, 0.060),
                (p_el, 0.056, 0.058),
                (p_el.lerp(p_wr, 0.24), 0.058, 0.060),
                (p_el.lerp(p_wr, 0.34), 0.050, 0.052),
            ]
        else:
            stations = [
                (p_root, 0.048, 0.052),
                (p_sh, 0.065, 0.067),
                (p_sh.lerp(p_el, 0.35), 0.063, 0.065),
                (p_el, 0.059, 0.061),
                (p_el.lerp(p_wr, 0.45), 0.054, 0.056),
                (p_el.lerp(p_wr, 0.85), 0.049, 0.051),
                (p_wr + (p_wr - p_el).normalized() * 0.008, 0.046, 0.048),
            ]
        s_rings = []
        for idx, (pt, r1, r2) in enumerate(stations):
            if idx == 0:
                tangent = (stations[1][0] - pt).normalized()
            elif idx == len(stations) - 1:
                tangent = (pt - stations[-2][0]).normalized()
            else:
                tangent = (stations[idx + 1][0] - stations[idx - 1][0]).normalized()
            u_dir = tangent.cross(Vector((0.0, 0.0, 1.0)))
            if u_dir.length < 1e-4:
                u_dir = Vector((0.0, 1.0, 0.0))
            u_dir.normalize()
            v_dir = tangent.cross(u_dir).normalized()
            ring = []
            for i in range(14):
                a = 2.0 * math.pi * i / 14
                fold = 1.0 + 0.04 * math.sin(a * 3.0 + idx * 1.5)
                ring.append(pt + (u_dir * math.cos(a) * r1 + v_dir * math.sin(a) * r2) * fold)
            s_rings.append(ring)
        sl = bcr.make_lofted_tube(f"{name}_Sleeve_{side}", s_rings, closed_ends=not short_sleeves, mat=mat_outer, uv_scale=2.8)
        if short_sleeves:
            bcr.add_solidify_rim(sl, thickness=0.005, offset=1.0)
        parts.append(sl)

    if kangaroo_pocket:
        front_y = min(v.co.y for v in torso_obj.data.vertices if 0.94 <= v.co.z <= 1.12 and abs(v.co.x) < 0.08)
        kp = bcr.make_beveled_box(
            f"{name}_KangarooPocket",
            (0.24, 0.030, 0.135),
            loc=(0.0, front_y - 0.004, 1.015),
            bevel=0.010,
            segments=2,
            mat=mat_outer,
            uv_scale=2.8,
        )
        parts.append(kp)

    joined = bcr.join_objects(parts, name)
    bcr.bind_via_data_transfer(joined, body_ref, rig)
    return joined, torso_obj


# ---------------------------------------------------------------------------
# 10 Zombie Combat & Locomotion Animations (6 Walker + 4 Runner)
# ---------------------------------------------------------------------------

def build_walker_animations(rig):
    """Authors 6 distinct Blender-5.0 Slotted Actions for Char_Zombie_Walker."""
    # 1. Idle (90f loop: hunched shambling sway)
    act_idle = begin_action(rig, "Idle", 90)
    for f in range(1, 92, 15):
        ph = ((f - 1) / 90.0) * 2.0 * math.pi
        s = math.sin(ph)
        c = math.cos(ph)
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (5.0 + s * 1.5, s * 3.0, -s * 2.5),
                "mixamorig:Spine": (9.0 + c * 1.8, -s * 2.0, s * 3.0),
                "mixamorig:Spine1": (11.0 + c * 2.0, 0.0, s * 2.0),
                "mixamorig:Spine2": (8.0 + s * 1.5, s * 3.0, -2.0),
                "mixamorig:Neck": (-8.0 + c * 2.5, s * 6.0, 5.0 + s * 3.0),
                "mixamorig:Head": (-10.0 + s * 3.0, s * 9.0, 8.0 + c * 4.0),
                "mixamorig:LeftShoulder": (4.0, 0.0, -5.0),
                "mixamorig:RightShoulder": (4.0, 0.0, 5.0),
                "mixamorig:LeftArm": (14.0 + s * 4.0, 6.0, -24.0),
                "mixamorig:RightArm": (10.0 - s * 3.0, -4.0, 26.0),
                "mixamorig:LeftForeArm": (-28.0 + c * 5.0, 0.0, -6.0),
                "mixamorig:RightForeArm": (-22.0 - c * 4.0, 0.0, 8.0),
                "mixamorig:LeftUpLeg": (-8.0, 2.0, 5.0),
                "mixamorig:LeftLeg": (14.0, 0.0, 0.0),
                "mixamorig:LeftFoot": (-6.0, 0.0, -5.0),
                "mixamorig:RightUpLeg": (-5.0, -2.0, -5.0),
                "mixamorig:RightLeg": (10.0, 0.0, 0.0),
                "mixamorig:RightFoot": (-5.0, 0.0, 5.0),
            },
            hips_loc=(s * 0.022, 0.0, -0.045 + c * 0.008),
        )
        key_fingers(rig, f, curl_deg=26.0, claw=True)
    finalize_slotted_action(act_idle)

    # 2. Walk_Shamble (48f loop: asymmetric dragging step)
    act_walk = begin_action(rig, "Walk_Shamble", 48)
    for f in range(1, 50, 8):
        ph = ((f - 1) / 48.0) * 2.0 * math.pi
        s = math.sin(ph)
        c = math.cos(ph)
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (7.0, s * 6.0, s * 4.5),
                "mixamorig:Spine": (12.0, -s * 5.0, -s * 5.0),
                "mixamorig:Spine1": (12.0 + abs(s) * 3.0, -s * 4.0, 4.0),
                "mixamorig:Spine2": (9.0, -s * 4.0, 3.0),
                "mixamorig:Neck": (-12.0, s * 4.0, 6.0),
                "mixamorig:Head": (-14.0 + c * 4.0, -s * 5.0, 9.0),
                "mixamorig:LeftArm": (28.0 - s * 14.0, 8.0, -20.0),
                "mixamorig:RightArm": (24.0 + s * 10.0, -8.0, 22.0),
                "mixamorig:LeftForeArm": (-34.0, 0.0, -4.0),
                "mixamorig:RightForeArm": (-28.0, 0.0, 6.0),
                "mixamorig:LeftUpLeg": (-8.0 + s * 22.0, 0.0, 4.5),
                "mixamorig:LeftLeg": (16.0 + max(0.0, -s) * 26.0, 0.0, 0.0),
                "mixamorig:LeftFoot": (-8.0 - s * 10.0, 0.0, -4.5),
                "mixamorig:RightUpLeg": (-6.0 - s * 18.0, 0.0, -4.5),
                "mixamorig:RightLeg": (14.0 + max(0.0, s) * 22.0, 0.0, 0.0),
                "mixamorig:RightFoot": (-8.0 + s * 8.0, 0.0, 4.5),
            },
            hips_loc=(s * 0.032, 0.0, -0.055 - abs(s) * 0.025),
        )
        key_fingers(rig, f, curl_deg=28.0, claw=True)
    finalize_slotted_action(act_walk)

    # 3. Chase (32f loop: urgent lunging pursuit, reaching hands forward)
    act_chase = begin_action(rig, "Chase", 32)
    for f in range(1, 34, 4):
        ph = ((f - 1) / 32.0) * 2.0 * math.pi
        s = math.sin(ph)
        c = math.cos(ph)
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (10.0, s * 9.0, s * 4.0),
                "mixamorig:Spine": (14.0, -s * 8.0, -s * 4.0),
                "mixamorig:Spine1": (14.0, -s * 6.0, 0.0),
                "mixamorig:Spine2": (10.0, -s * 6.0, 0.0),
                "mixamorig:Neck": (-16.0, s * 4.0, 3.0),
                "mixamorig:Head": (-18.0 + c * 4.0, 0.0, 4.0),
                "mixamorig:LeftArm": (58.0 - s * 16.0, 14.0, -14.0),
                "mixamorig:RightArm": (58.0 + s * 16.0, -14.0, 14.0),
                "mixamorig:LeftForeArm": (-28.0 + s * 8.0, 0.0, 0.0),
                "mixamorig:RightForeArm": (-28.0 - s * 8.0, 0.0, 0.0),
                "mixamorig:LeftUpLeg": (-12.0 + s * 32.0, 0.0, 4.0),
                "mixamorig:LeftLeg": (20.0 + max(0.0, -s) * 38.0, 0.0, 0.0),
                "mixamorig:LeftFoot": (-8.0 - s * 12.0, 0.0, -4.0),
                "mixamorig:RightUpLeg": (-12.0 - s * 32.0, 0.0, -4.0),
                "mixamorig:RightLeg": (20.0 + max(0.0, s) * 38.0, 0.0, 0.0),
                "mixamorig:RightFoot": (-8.0 + s * 12.0, 0.0, 4.0),
            },
            hips_loc=(s * 0.025, 0.0, -0.075 - abs(s) * 0.032),
        )
        key_fingers(rig, f, curl_deg=34.0, claw=True)
    finalize_slotted_action(act_chase)

    # 4. Attack_Bite (30f one-shot: windup -> vicious lunge/grab/bite -> recover)
    act_atk = begin_action(rig, "Attack_Bite", 30)
    bite_keys = [
        (1, 10.0, 50.0, -25.0, -14.0, -0.05),
        (8, -6.0, 36.0, -55.0, -24.0, -0.03),
        (16, 26.0, 78.0, -16.0, 12.0, -0.10),
        (22, 22.0, 68.0, -24.0, 4.0, -0.08),
        (30, 10.0, 48.0, -28.0, -12.0, -0.05),
    ]
    for f, sp_x, arm_x, fa_x, head_x, hip_z in bite_keys:
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (8.0, 0.0, 0.0),
                "mixamorig:Spine": (sp_x * 0.55, 0.0, 0.0),
                "mixamorig:Spine1": (sp_x * 0.65, 0.0, 0.0),
                "mixamorig:Spine2": (sp_x * 0.50, 0.0, 0.0),
                "mixamorig:Neck": (head_x * 0.5, 0.0, 0.0),
                "mixamorig:Head": (head_x, 0.0, 0.0),
                "mixamorig:LeftArm": (arm_x, 18.0, -10.0),
                "mixamorig:RightArm": (arm_x, -18.0, 10.0),
                "mixamorig:LeftForeArm": (fa_x, 0.0, -8.0),
                "mixamorig:RightForeArm": (fa_x, 0.0, 8.0),
                "mixamorig:LeftUpLeg": (-14.0, 0.0, 4.0),
                "mixamorig:LeftLeg": (24.0, 0.0, 0.0),
                "mixamorig:RightUpLeg": (-10.0, 0.0, -4.0),
                "mixamorig:RightLeg": (18.0, 0.0, 0.0),
            },
            hips_loc=(0.0, -0.06 if f == 16 else 0.0, hip_z),
        )
        key_fingers(rig, f, curl_deg=38.0 if f == 16 else 26.0, claw=True)
    finalize_slotted_action(act_atk)

    # 5. Hit_React (20f one-shot: sharp recoil backward then settle)
    act_hit = begin_action(rig, "Hit_React", 20)
    for f, k in ((1, 0.0), (5, 1.0), (12, 0.45), (20, 0.0)):
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (4.0 - 10.0 * k, -6.0 * k, 0.0),
                "mixamorig:Spine": (8.0 - 18.0 * k, -8.0 * k, 4.0 * k),
                "mixamorig:Spine1": (8.0 - 16.0 * k, 0.0, 0.0),
                "mixamorig:Head": (-10.0 - 24.0 * k, 12.0 * k, 8.0 * k),
                "mixamorig:LeftArm": (16.0 - 18.0 * k, 0.0, -24.0 + 18.0 * k),
                "mixamorig:RightArm": (14.0 - 14.0 * k, 0.0, 24.0 - 12.0 * k),
                "mixamorig:LeftForeArm": (-28.0, 0.0, 0.0),
                "mixamorig:RightForeArm": (-28.0, 0.0, 0.0),
                "mixamorig:LeftUpLeg": (-8.0, 0.0, 4.0),
                "mixamorig:LeftLeg": (16.0, 0.0, 0.0),
                "mixamorig:RightUpLeg": (-8.0, 0.0, -4.0),
                "mixamorig:RightLeg": (16.0, 0.0, 0.0),
            },
            hips_loc=(0.0, 0.08 * k, -0.05),
        )
    finalize_slotted_action(act_hit)

    # 6. Death (36f one-shot: knees buckle -> collapse flat on ground)
    act_death = begin_action(rig, "Death", 36)
    death_keys = [
        (1, (0.0, 0.0, -0.04), 8.0, 12.0, 14.0, 20.0, -24.0),
        (10, (0.0, 0.06, -0.26), 18.0, 24.0, 48.0, 32.0, -14.0),
        (22, (0.04, 0.14, -0.62), 54.0, 18.0, 68.0, 42.0, -4.0),
        (36, (0.06, 0.22, -0.86), 86.0, 6.0, 18.0, 26.0, 6.0),
    ]
    for f, hloc, hip_x, sp_x, knee_x, arm_x, arm_z in death_keys:
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (hip_x, 8.0 if f >= 22 else 0.0, 6.0 if f >= 22 else 0.0),
                "mixamorig:Spine": (sp_x, 0.0, 4.0),
                "mixamorig:Spine1": (sp_x * 0.7, 0.0, 0.0),
                "mixamorig:Head": (-14.0 if f < 22 else 8.0, 18.0 if f >= 22 else 0.0, 12.0),
                "mixamorig:LeftArm": (arm_x, 12.0, arm_z),
                "mixamorig:RightArm": (arm_x * 0.85, -14.0, -arm_z),
                "mixamorig:LeftForeArm": (-24.0, 0.0, 0.0),
                "mixamorig:RightForeArm": (-18.0, 0.0, 0.0),
                "mixamorig:LeftUpLeg": (-knee_x * 0.45, 0.0, 8.0),
                "mixamorig:LeftLeg": (knee_x, 0.0, 0.0),
                "mixamorig:RightUpLeg": (-knee_x * 0.35, 0.0, -8.0),
                "mixamorig:RightLeg": (knee_x * 0.85, 0.0, 0.0),
            },
            hips_loc=hloc,
        )
    finalize_slotted_action(act_death)
    return [act_idle, act_walk, act_chase, act_atk, act_hit, act_death]


def build_runner_animations(rig):
    """Authors 4 distinct Blender-5.0 Slotted Actions for Char_Zombie_Runner (total 10 zombie animations)."""
    # 7. Idle_Twitch (60f loop: deep aggressive predator crouch with sharp nervous twitches)
    act_idle = begin_action(rig, "Idle_Twitch", 60)
    twitch_frames = [
        (1, 0.0, 0.0, 0.0),
        (12, 2.0, -8.0, -5.0),
        (18, -3.0, 14.0, 9.0),
        (24, 1.0, -4.0, -2.0),
        (40, 2.5, 6.0, 4.0),
        (46, -2.0, -15.0, -10.0),
        (52, 1.0, 4.0, 2.0),
        (61, 0.0, 0.0, 0.0),
    ]
    for f, breath, head_y, head_z in twitch_frames:
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (18.0, 0.0, 0.0),
                "mixamorig:Spine": (18.0 + breath, 0.0, 0.0),
                "mixamorig:Spine1": (16.0, 0.0, 0.0),
                "mixamorig:Spine2": (10.0, 0.0, 0.0),
                "mixamorig:Neck": (-22.0, head_y * 0.4, head_z * 0.4),
                "mixamorig:Head": (-26.0, head_y, head_z),
                "mixamorig:LeftArm": (34.0, 14.0, -12.0),
                "mixamorig:RightArm": (34.0, -14.0, 12.0),
                "mixamorig:LeftForeArm": (-48.0, 0.0, -10.0),
                "mixamorig:RightForeArm": (-48.0, 0.0, 10.0),
                "mixamorig:LeftUpLeg": (-26.0, 4.0, 1.5),
                "mixamorig:LeftLeg": (44.0, 0.0, 0.0),
                "mixamorig:LeftFoot": (-18.0, 0.0, -1.5),
                "mixamorig:RightUpLeg": (-26.0, -4.0, -1.5),
                "mixamorig:RightLeg": (44.0, 0.0, 0.0),
                "mixamorig:RightFoot": (-18.0, 0.0, 1.5),
            },
            hips_loc=(0.0, 0.0, -0.17 + breath * 0.004),
        )
        key_fingers(rig, f, curl_deg=42.0, claw=True)
    finalize_slotted_action(act_idle)

    # 8. Sprint_Aggressive (22f loop: explosive low-slung sprint, wide reaching claws)
    act_sprint = begin_action(rig, "Sprint_Aggressive", 22)
    for idx, f in enumerate((1, 4, 7, 10, 13, 16, 19, 23)):
        ph = ((f - 1) / 22.0) * 2.0 * math.pi
        s = math.sin(ph)
        c = math.cos(ph)
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (22.0, s * 14.0, s * 5.0),
                "mixamorig:Spine": (20.0, -s * 12.0, -s * 5.0),
                "mixamorig:Spine1": (16.0, -s * 8.0, 0.0),
                "mixamorig:Spine2": (10.0, -s * 8.0, 0.0),
                "mixamorig:Neck": (-26.0, s * 6.0, 0.0),
                "mixamorig:Head": (-28.0 + c * 5.0, -s * 4.0, 0.0),
                "mixamorig:LeftArm": (42.0 - s * 42.0, 16.0, -10.0),
                "mixamorig:RightArm": (42.0 + s * 42.0, -16.0, 10.0),
                "mixamorig:LeftForeArm": (-52.0 - s * 18.0, 0.0, -6.0),
                "mixamorig:RightForeArm": (-52.0 + s * 18.0, 0.0, 6.0),
                "mixamorig:LeftUpLeg": (-22.0 + s * 46.0, 0.0, 2.0),
                "mixamorig:LeftLeg": (32.0 + max(0.0, -s) * 56.0, 0.0, 0.0),
                "mixamorig:LeftFoot": (-14.0 - s * 16.0, 0.0, -2.0),
                "mixamorig:RightUpLeg": (-22.0 - s * 46.0, 0.0, -2.0),
                "mixamorig:RightLeg": (32.0 + max(0.0, s) * 56.0, 0.0, 0.0),
                "mixamorig:RightFoot": (-14.0 + s * 16.0, 0.0, 2.0),
            },
            hips_loc=(0.0, 0.0, -0.19 - abs(s) * 0.045),
        )
        key_fingers(rig, f, curl_deg=44.0, claw=True)
    finalize_slotted_action(act_sprint)

    # 9. Attack_Slash (24f one-shot: fast ferocious dual-claw lunge slash)
    act_slash = begin_action(rig, "Attack_Slash", 24)
    slash_keys = [
        (1, 0.0, 34.0, 34.0, -45.0, -0.17),
        (6, -18.0, 65.0, 18.0, -68.0, -0.20),
        (13, 24.0, 22.0, 84.0, -14.0, -0.14),
        (18, 12.0, 56.0, 44.0, -32.0, -0.16),
        (24, 0.0, 34.0, 34.0, -45.0, -0.17),
    ]
    for f, twist, l_arm, r_arm, fa, hz in slash_keys:
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (18.0, twist * 0.5, 0.0),
                "mixamorig:Spine": (18.0, twist, 0.0),
                "mixamorig:Spine1": (16.0, twist * 0.8, 0.0),
                "mixamorig:Head": (-26.0, -twist * 0.7, 0.0),
                "mixamorig:LeftArm": (l_arm, 18.0, -12.0),
                "mixamorig:RightArm": (r_arm, -18.0, 12.0),
                "mixamorig:LeftForeArm": (fa, 0.0, -8.0),
                "mixamorig:RightForeArm": (fa, 0.0, 8.0),
                "mixamorig:LeftUpLeg": (-26.0, 0.0, 2.0),
                "mixamorig:LeftLeg": (44.0, 0.0, 0.0),
                "mixamorig:RightUpLeg": (-26.0, 0.0, -2.0),
                "mixamorig:RightLeg": (44.0, 0.0, 0.0),
            },
            hips_loc=(0.0, -0.10 if f == 13 else 0.0, hz),
        )
        key_fingers(rig, f, curl_deg=48.0, claw=True)
    finalize_slotted_action(act_slash)

    # 10. Death (30f one-shot: violent forward skid collapse)
    act_death = begin_action(rig, "Death", 30)
    for f, hloc, hx, spx, kx in (
        (1, (0.0, 0.0, -0.16), 20.0, 18.0, 42.0),
        (10, (0.0, -0.12, -0.44), 56.0, 22.0, 62.0),
        (20, (-0.06, -0.24, -0.76), 82.0, 10.0, 28.0),
        (30, (-0.08, -0.30, -0.88), 90.0, 4.0, 12.0),
    ):
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (hx, -10.0 if f >= 20 else 0.0, -8.0 if f >= 20 else 0.0),
                "mixamorig:Spine": (spx, 0.0, 0.0),
                "mixamorig:Head": (-14.0 if f < 20 else 12.0, -16.0 if f >= 20 else 0.0, 0.0),
                "mixamorig:LeftArm": (48.0 if f >= 20 else 28.0, 20.0, -8.0),
                "mixamorig:RightArm": (32.0, -20.0, 18.0),
                "mixamorig:LeftForeArm": (-20.0, 0.0, 0.0),
                "mixamorig:RightForeArm": (-28.0, 0.0, 0.0),
                "mixamorig:LeftUpLeg": (-kx * 0.35, 0.0, 6.0),
                "mixamorig:LeftLeg": (kx, 0.0, 0.0),
                "mixamorig:RightUpLeg": (-kx * 0.25, 0.0, -8.0),
                "mixamorig:RightLeg": (kx * 0.75, 0.0, 0.0),
            },
            hips_loc=hloc,
        )
    finalize_slotted_action(act_death)
    return [act_idle, act_sprint, act_slash, act_death]


# ---------------------------------------------------------------------------
# 7 Raider Humanoid Combat & Locomotion Animations
# ---------------------------------------------------------------------------

def build_raider_animations(rig, is_firearm=True):
    """Authors 7 Blender-5.0 Slotted Actions for Raider Firearm & Raider Melee."""
    # 1. Idle_Combat (90f loop: tactical combat ready stance — pistol low-ready vs machete stalk)
    act_idle = begin_action(rig, "Idle_Combat", 90)
    for f in range(1, 92, 15):
        ph = ((f - 1) / 90.0) * 2.0 * math.pi
        br = math.sin(ph * 2.0)
        sw = math.sin(ph)
        if is_firearm:
            arms = {
                "mixamorig:LeftShoulder": (2.0, 0.0, -3.0),
                "mixamorig:RightShoulder": (2.0, 0.0, 3.0),
                "mixamorig:LeftArm": (48.0 + br * 1.5, 22.0, -16.0),
                "mixamorig:RightArm": (52.0 + br * 1.5, -18.0, 14.0),
                "mixamorig:LeftForeArm": (-56.0, 18.0, -12.0),
                "mixamorig:RightForeArm": (-42.0, -12.0, 10.0),
                "mixamorig:RightHand": (4.0, 0.0, 0.0),
            }
            crouch_z = -0.032
            spine_x = 4.0
        else:
            arms = {
                "mixamorig:LeftShoulder": (4.0, 0.0, -4.0),
                "mixamorig:RightShoulder": (4.0, 0.0, 4.0),
                "mixamorig:LeftArm": (26.0 + br * 2.0, 10.0, -20.0),
                "mixamorig:RightArm": (22.0 - br * 2.0, -12.0, 18.0),
                "mixamorig:LeftForeArm": (-44.0, 0.0, -10.0),
                "mixamorig:RightForeArm": (-48.0, 0.0, 12.0),
                "mixamorig:RightHand": (-8.0, 0.0, 6.0),
            }
            crouch_z = -0.065
            spine_x = 9.0

        pose = {
            "mixamorig:Hips": (3.0, -8.0 + sw * 2.0, 0.0),
            "mixamorig:Spine": (spine_x - br * 1.0, 4.0, 0.0),
            "mixamorig:Spine1": (spine_x * 0.7 - br * 1.0, 4.0, 0.0),
            "mixamorig:Spine2": (2.0, 2.0, 0.0),
            "mixamorig:Neck": (-3.0, sw * 4.0, 0.0),
            "mixamorig:Head": (-4.0, sw * 6.0, 0.0),
            "mixamorig:LeftUpLeg": (-10.0, 4.0, 4.5),
            "mixamorig:LeftLeg": (18.0, 0.0, 0.0),
            "mixamorig:LeftFoot": (-8.0, 0.0, -4.5),
            "mixamorig:RightUpLeg": (-6.0, -6.0, -4.5),
            "mixamorig:RightLeg": (14.0, 0.0, 0.0),
            "mixamorig:RightFoot": (-8.0, 0.0, 4.5),
        }
        pose.update(arms)
        key_pose_deg(rig, f, pose, hips_loc=(sw * 0.008, 0.0, crouch_z + br * 0.004))
        key_fingers(rig, f, curl_deg=44.0, claw=False)
    finalize_slotted_action(act_idle)

    # 2. Walk_Patrol (36f loop: alert tactical patrol walk)
    act_walk = begin_action(rig, "Walk_Patrol", 36)
    for f in range(1, 38, 6):
        ph = ((f - 1) / 36.0) * 2.0 * math.pi
        s = math.sin(ph)
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (3.0, s * 5.0, s * 2.0),
                "mixamorig:Spine": (5.0, -s * 4.0, -s * 2.0),
                "mixamorig:Spine1": (4.0, -s * 3.0, 0.0),
                "mixamorig:Head": (-4.0, s * 4.0, 0.0),
                "mixamorig:LeftArm": (44.0 if is_firearm else (18.0 - s * 16.0), 18.0 if is_firearm else 6.0, -18.0),
                "mixamorig:RightArm": (46.0 if is_firearm else (20.0 + s * 12.0), -16.0 if is_firearm else -8.0, 16.0),
                "mixamorig:LeftForeArm": (-52.0 if is_firearm else -38.0, 14.0 if is_firearm else 0.0, -10.0),
                "mixamorig:RightForeArm": (-40.0 if is_firearm else -42.0, -10.0 if is_firearm else 0.0, 10.0),
                "mixamorig:LeftUpLeg": (-6.0 + s * 24.0, 0.0, 4.5),
                "mixamorig:LeftLeg": (12.0 + max(0.0, -s) * 28.0, 0.0, 0.0),
                "mixamorig:LeftFoot": (-6.0 - s * 10.0, 0.0, -4.5),
                "mixamorig:RightUpLeg": (-6.0 - s * 24.0, 0.0, -4.5),
                "mixamorig:RightLeg": (12.0 + max(0.0, s) * 28.0, 0.0, 0.0),
                "mixamorig:RightFoot": (-6.0 + s * 10.0, 0.0, 4.5),
            },
            hips_loc=(0.0, 0.0, -0.035 - abs(s) * 0.018),
        )
        key_fingers(rig, f, curl_deg=44.0, claw=False)
    finalize_slotted_action(act_walk)

    # 3. Run_Flank (24f loop: fast tactical flanking run)
    act_run = begin_action(rig, "Run_Flank", 24)
    for f in range(1, 26, 4):
        ph = ((f - 1) / 24.0) * 2.0 * math.pi
        s = math.sin(ph)
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (10.0, s * 10.0, s * 3.0),
                "mixamorig:Spine": (12.0, -s * 8.0, -s * 3.0),
                "mixamorig:Spine1": (8.0, -s * 6.0, 0.0),
                "mixamorig:Head": (-12.0, 0.0, 0.0),
                "mixamorig:LeftArm": (48.0 if is_firearm else (24.0 - s * 34.0), 16.0 if is_firearm else 8.0, -14.0),
                "mixamorig:RightArm": (46.0 if is_firearm else (24.0 + s * 26.0), -14.0 if is_firearm else -10.0, 14.0),
                "mixamorig:LeftForeArm": (-56.0, 12.0 if is_firearm else 0.0, -8.0),
                "mixamorig:RightForeArm": (-48.0, -10.0 if is_firearm else 0.0, 8.0),
                "mixamorig:LeftUpLeg": (-12.0 + s * 38.0, 0.0, 3.5),
                "mixamorig:LeftLeg": (20.0 + max(0.0, -s) * 48.0, 0.0, 0.0),
                "mixamorig:LeftFoot": (-8.0 - s * 14.0, 0.0, -3.5),
                "mixamorig:RightUpLeg": (-12.0 - s * 38.0, 0.0, -3.5),
                "mixamorig:RightLeg": (20.0 + max(0.0, s) * 48.0, 0.0, 0.0),
                "mixamorig:RightFoot": (-8.0 + s * 14.0, 0.0, 3.5),
            },
            hips_loc=(0.0, 0.0, -0.075 - abs(s) * 0.030),
        )
        key_fingers(rig, f, curl_deg=46.0, claw=False)
    finalize_slotted_action(act_run)

    # 4. Aim_Fire_Pistol (24f: crisp two-handed tactical sight picture + recoil kick)
    act_fire = begin_action(rig, "Aim_Fire_Pistol", 24)
    for f, kick in ((1, 0.0), (5, 0.0), (8, 1.0), (13, 0.25), (17, 0.85), (24, 0.0)):
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (4.0, -12.0, 0.0),
                "mixamorig:Spine": (5.0 - kick * 3.0, 8.0, 0.0),
                "mixamorig:Spine1": (4.0 - kick * 2.5, 4.0, 0.0),
                "mixamorig:Head": (-5.0, 0.0, 0.0),
                "mixamorig:LeftArm": (76.0 + kick * 8.0, 32.0, -8.0),
                "mixamorig:RightArm": (80.0 + kick * 10.0, -24.0, 8.0),
                "mixamorig:LeftForeArm": (-28.0, 22.0, -12.0),
                "mixamorig:RightForeArm": (-14.0 - kick * 6.0, -12.0, 8.0),
                "mixamorig:RightHand": (6.0 + kick * 14.0, 0.0, 0.0),
                "mixamorig:LeftUpLeg": (-12.0, 6.0, 4.0),
                "mixamorig:LeftLeg": (20.0, 0.0, 0.0),
                "mixamorig:LeftFoot": (-8.0, 0.0, -4.0),
                "mixamorig:RightUpLeg": (-8.0, -8.0, -4.0),
                "mixamorig:RightLeg": (16.0, 0.0, 0.0),
                "mixamorig:RightFoot": (-8.0, 0.0, 4.0),
            },
            hips_loc=(0.0, 0.015 * kick, -0.045),
        )
        key_fingers(rig, f, curl_deg=50.0, claw=False)
    finalize_slotted_action(act_fire)

    # 5. Attack_Melee (26f one-shot: heavy diagonal right-hand machete chop)
    act_melee = begin_action(rig, "Attack_Melee", 26)
    melee_keys = [
        (1, 0.0, 24.0, -44.0, 16.0),
        (7, -28.0, 96.0, -64.0, 28.0),
        (14, 34.0, 36.0, -14.0, -24.0),
        (20, 18.0, 26.0, -30.0, -8.0),
        (26, 0.0, 24.0, -44.0, 16.0),
    ]
    for f, twist, r_arm_x, r_fa_x, r_arm_z in melee_keys:
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (8.0, twist * 0.45, 0.0),
                "mixamorig:Spine": (10.0, twist * 0.85, 0.0),
                "mixamorig:Spine1": (8.0, twist * 0.70, 0.0),
                "mixamorig:Head": (-10.0, -twist * 0.8, 0.0),
                "mixamorig:LeftArm": (28.0, 12.0, -22.0),
                "mixamorig:LeftForeArm": (-52.0, 0.0, -10.0),
                "mixamorig:RightArm": (r_arm_x, -16.0, r_arm_z),
                "mixamorig:RightForeArm": (r_fa_x, -10.0, 8.0),
                "mixamorig:RightHand": (-10.0, 0.0, 12.0),
                "mixamorig:LeftUpLeg": (-16.0, 0.0, 4.0),
                "mixamorig:LeftLeg": (28.0, 0.0, 0.0),
                "mixamorig:RightUpLeg": (-12.0, 0.0, -4.0),
                "mixamorig:RightLeg": (22.0, 0.0, 0.0),
            },
            hips_loc=(0.0, -0.08 if f == 14 else 0.0, -0.075),
        )
        key_fingers(rig, f, curl_deg=54.0, claw=False)
    finalize_slotted_action(act_melee)

    # 6. Hit_React (18f one-shot)
    act_hit = begin_action(rig, "Hit_React", 18)
    for f, k in ((1, 0.0), (5, 1.0), (11, 0.4), (18, 0.0)):
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (3.0 - 8.0 * k, -6.0 * k, 0.0),
                "mixamorig:Spine": (5.0 - 16.0 * k, -10.0 * k, 4.0 * k),
                "mixamorig:Head": (-4.0 - 18.0 * k, 12.0 * k, 0.0),
                "mixamorig:LeftArm": (36.0 - 16.0 * k, 12.0, -18.0),
                "mixamorig:RightArm": (38.0 - 14.0 * k, -12.0, 18.0),
                "mixamorig:LeftForeArm": (-44.0, 0.0, 0.0),
                "mixamorig:RightForeArm": (-40.0, 0.0, 0.0),
                "mixamorig:LeftUpLeg": (-8.0, 0.0, 4.0),
                "mixamorig:LeftLeg": (16.0, 0.0, 0.0),
                "mixamorig:RightUpLeg": (-8.0, 0.0, -4.0),
                "mixamorig:RightLeg": (16.0, 0.0, 0.0),
            },
            hips_loc=(0.0, 0.07 * k, -0.045),
        )
    finalize_slotted_action(act_hit)

    # 7. Death (34f one-shot: collapse onto back/side)
    act_death = begin_action(rig, "Death", 34)
    for f, hloc, hx, spx, kx in (
        (1, (0.0, 0.0, -0.04), 4.0, 6.0, 14.0),
        (10, (0.0, 0.12, -0.28), -22.0, -14.0, 46.0),
        (22, (0.05, 0.24, -0.66), -64.0, -8.0, 32.0),
        (34, (0.08, 0.30, -0.86), -88.0, -4.0, 12.0),
    ):
        key_pose_deg(
            rig,
            f,
            {
                "mixamorig:Hips": (hx, 12.0 if f >= 22 else 0.0, 6.0 if f >= 22 else 0.0),
                "mixamorig:Spine": (spx, 0.0, 0.0),
                "mixamorig:Head": (12.0 if f >= 22 else -8.0, -14.0 if f >= 22 else 0.0, 0.0),
                "mixamorig:LeftArm": (14.0, 0.0, -8.0 if f >= 22 else -22.0),
                "mixamorig:RightArm": (16.0, 0.0, 10.0 if f >= 22 else 22.0),
                "mixamorig:LeftForeArm": (-18.0, 0.0, 0.0),
                "mixamorig:RightForeArm": (-22.0, 0.0, 0.0),
                "mixamorig:LeftUpLeg": (-kx * 0.3, 0.0, 6.0),
                "mixamorig:LeftLeg": (kx, 0.0, 0.0),
                "mixamorig:RightUpLeg": (-kx * 0.2, 0.0, -6.0),
                "mixamorig:RightLeg": (kx * 0.8, 0.0, 0.0),
            },
            hips_loc=hloc,
        )
    finalize_slotted_action(act_death)
    return [act_idle, act_walk, act_run, act_fire, act_melee, act_hit, act_death]


# ---------------------------------------------------------------------------
# Bone-Parented Raider Hand Weapons + Muzzle/Tip Anchors
# ---------------------------------------------------------------------------

def _make_bone_anchor(rig, name, bone_name, world_pos, world_rot_euler):
    emp = bpy.data.objects.new(name, None)
    emp.empty_display_type = "ARROWS"
    emp.empty_display_size = 0.05
    bpy.context.collection.objects.link(emp)
    emp.parent = rig
    emp.parent_type = "BONE"
    emp.parent_bone = bone_name
    bone = rig.data.bones[bone_name]
    bone_mat = rig.matrix_world @ bone.matrix_local
    tail_offset = Matrix.Translation((0.0, bone.length, 0.0))
    parent_world = bone_mat @ tail_offset
    desired_world = Matrix.Translation(world_pos) @ Euler(world_rot_euler, "XYZ").to_matrix().to_4x4()
    emp.matrix_basis = parent_world.inverted() @ desired_world
    return emp


def _build_raider_hand_pistol(bcr, rig, mat_metal, mat_grip):
    rh = rig.data.bones["mixamorig:RightHand"]
    palm = Vector(rh.head_local).lerp(Vector(rh.tail_local), 0.68) + Vector((0.0, -0.012, -0.012))
    # Align pistol barrel along arm/hand extension so when aiming forward in Aim_Fire_Pistol, barrel points straight -Y (Unity +Z)!
    anc = _make_bone_anchor(rig, "Anchor_Hand_R", "mixamorig:RightHand", palm, (math.radians(-86.0), math.radians(-12.0), math.radians(-16.0)))

    p_parts = [
        bcr.make_beveled_box("RP9_Slide", (0.032, 0.215, 0.038), loc=(0.0, -0.072, 0.044), bevel=0.005, segments=1, mat=mat_metal, uv_scale=6.0),
        bcr.make_beveled_box("RP9_BarrelTip", (0.018, 0.028, 0.018), loc=(0.0, -0.184, 0.044), bevel=0.003, segments=1, mat=mat_metal, uv_scale=6.0),
        bcr.make_beveled_box("RP9_Frame", (0.030, 0.195, 0.024), loc=(0.0, -0.064, 0.016), bevel=0.004, segments=1, mat=mat_grip, uv_scale=6.0),
        bcr.make_beveled_box("RP9_Grip", (0.030, 0.052, 0.112), loc=(0.0, 0.012, -0.042), rot=(0.22, 0.0, 0.0), bevel=0.005, segments=1, mat=mat_grip, uv_scale=6.0),
        bcr.make_beveled_box("RP9_TriggerGuard", (0.012, 0.050, 0.028), loc=(0.0, -0.044, -0.008), bevel=0.002, segments=1, mat=mat_grip, uv_scale=6.0),
    ]
    pistol = bcr.join_objects(p_parts, "Attach_Raider_Pistol9mm")
    pistol.parent = anc
    pistol.matrix_parent_inverse = Matrix.Identity(4)

    muzzle = bpy.data.objects.new("MuzzleAnchor", None)
    muzzle.empty_display_type = "PLAIN_AXES"
    muzzle.empty_display_size = 0.04
    bpy.context.collection.objects.link(muzzle)
    muzzle.parent = pistol
    muzzle.location = Vector((0.0, -0.205, 0.044))
    return anc, pistol, muzzle


def _build_raider_hand_machete(bcr, rig, mat_metal, mat_grip, mat_red):
    rh = rig.data.bones["mixamorig:RightHand"]
    palm = Vector(rh.head_local).lerp(Vector(rh.tail_local), 0.68) + Vector((0.0, -0.012, -0.010))
    # Tilt blade cleanly forward-downward in combat grip so machete silhouette reads sharply!
    anc = _make_bone_anchor(rig, "Anchor_Hand_R", "mixamorig:RightHand", palm, (math.radians(64.0), math.radians(-10.0), math.radians(-14.0)))

    m_parts = [
        bcr.make_beveled_box("Mach_Handle", (0.028, 0.034, 0.155), loc=(0.0, 0.0, 0.0), bevel=0.006, segments=1, mat=mat_grip, uv_scale=6.0),
        bcr.make_beveled_box("Mach_WrapBand", (0.031, 0.038, 0.032), loc=(0.0, 0.0, -0.020), bevel=0.004, segments=1, mat=mat_red, uv_scale=6.0),
        bcr.make_beveled_box("Mach_Guard", (0.034, 0.068, 0.018), loc=(0.0, -0.010, -0.082), bevel=0.004, segments=1, mat=mat_metal, uv_scale=6.0),
        bcr.make_beveled_box("Mach_BladeBase", (0.010, 0.056, 0.240), loc=(0.0, -0.012, -0.210), bevel=0.003, segments=1, mat=mat_metal, uv_scale=5.0),
        bcr.make_beveled_box("Mach_BladeTip", (0.009, 0.068, 0.210), loc=(0.0, -0.020, -0.420), rot=(-0.08, 0.0, 0.0), bevel=0.003, segments=1, mat=mat_metal, uv_scale=5.0),
    ]
    machete = bcr.join_objects(m_parts, "Attach_Raider_Machete")
    machete.parent = anc
    machete.matrix_parent_inverse = Matrix.Identity(4)

    tip = bpy.data.objects.new("WeaponTipAnchor", None)
    tip.empty_display_type = "PLAIN_AXES"
    tip.empty_display_size = 0.04
    bpy.context.collection.objects.link(tip)
    tip.parent = machete
    tip.location = Vector((0.0, -0.025, -0.520))
    return anc, machete, tip


# ---------------------------------------------------------------------------
# Full Character Assembly Functions (Phase 2B)
# ---------------------------------------------------------------------------

def build_zombie_walker_rigged(bcr, out_dir, tex_dir, preview_dir=None):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    body_ref, rig = create_normalized_mpfb_human(get_zombie_walker_macro(), target_height=1.78)
    remove_helper_geometry(body_ref)
    rig.name = "Char_Zombie_Walker_Rig"
    body_ref.name = "_RefBody_Temp"
    bcr.set_smooth(body_ref, True)

    # Materials (all Mat_Char_Zombie_* — 0x plaster normal!)
    mat_skin = bcr.get_or_create_char_material("Mat_Char_Zombie_Walker_Skin", tex_dir, "T_Char_Zombie_Walker_Skin", (1.0, 1.0, 1.0, 1.0), 0.0, 0.72, 0.65, (1.0, 1.0))
    mat_eye = bcr.get_or_create_char_material("Mat_Char_Zombie_Eye", tex_dir, "T_Char_Eye_Zombie", (1.0, 1.0, 1.0, 1.0), 0.0, 0.14, 0.0, (1.0, 1.0))
    mat_parka = bcr.get_or_create_char_material("Mat_Char_Zombie_Walker_Parka", tex_dir, "T_Char_WaxedCanvas_Olive", (0.48, 0.45, 0.34, 1.0), 0.0, 0.84, 0.75, (2.4, 2.4))
    mat_shirt = bcr.get_or_create_char_material("Mat_Char_Zombie_Walker_Shirt", tex_dir, "T_Char_RipstopCargo_Slate", (0.58, 0.49, 0.41, 1.0), 0.0, 0.86, 0.60, (2.8, 2.8))
    mat_jeans = bcr.get_or_create_char_material("Mat_Char_Zombie_Walker_Jeans", tex_dir, "T_Char_RipstopCargo_Slate", (0.28, 0.33, 0.41, 1.0), 0.0, 0.84, 0.68, (2.6, 2.6))
    mat_boot = bcr.get_or_create_char_material("Mat_Char_Zombie_BootLeather", tex_dir, "T_Char_WornLeather_Rust", (0.28, 0.23, 0.18, 1.0), 0.02, 0.74, 0.68, (2.6, 2.6))
    mat_sole = bcr.get_or_create_char_material("Mat_Char_Survivor_Rubber", tex_dir, "T_Char_CorduraNylon_Slate", (0.26, 0.26, 0.25, 1.0), 0.02, 0.84, 0.55, (3.2, 3.2))
    mat_metal = bcr.get_or_create_char_material("Mat_Char_Gunmetal", tex_dir, "T_Char_CorduraNylon_Slate", (0.34, 0.37, 0.40, 1.0), 0.76, 0.42, 0.25, (3.0, 3.0))

    # L0: Head, neck, upper chest & bare undead hands + matted hair tufts
    hand_bones = {b.name for b in rig.data.bones if "Hand" in b.name}
    hand_idxs = {body_ref.vertex_groups[bn].index for bn in hand_bones if bn in body_ref.vertex_groups}

    head_obj = _extract_body_region(
        bcr, body_ref, "L0_Walker_Head", lambda c, f: (c.z >= 1.38) and (abs(c.x) <= 0.145), decimate_ratio=0.30, mat=mat_skin
    )
    mat_hair = bcr.get_or_create_char_material("Mat_Char_Zombie_Hair", tex_dir, "T_Char_KnitWool_Charcoal", (0.20, 0.19, 0.17, 1.0), 0.0, 0.90, 0.55, (4.0, 4.0))
    hair_obj = _build_walker_hair_tufts(bcr, body_ref, rig, mat_hair)
    hair_obj.modifiers.clear()
    hair_obj.parent = None
    hands_obj = bcr.duplicate_mesh_obj(body_ref, "L0_Walker_Hands")
    bm = bmesh.new()
    bm.from_mesh(hands_obj.data)
    dvert = bm.verts.layers.deform.active
    to_del = []
    for f in bm.faces:
        hw = sum(sum(v[dvert][idx] for idx in hand_idxs if idx in v[dvert]) for v in f.verts) / len(f.verts)
        if hw < 0.04:
            to_del.append(f)
    if to_del:
        bmesh.ops.delete(bm, geom=to_del, context="FACES")
    orphan = [v for v in bm.verts if len(v.link_faces) == 0]
    if orphan:
        bmesh.ops.delete(bm, geom=orphan, context="VERTS")
    bm.to_mesh(hands_obj.data)
    bm.free()
    hands_obj.data.update()
    bcr.decimate_mesh(hands_obj, ratio=0.22)
    bcr.set_smooth(hands_obj, True)
    bcr.assign_mat(hands_obj, mat_skin)
    bcr.clean_bone_only_vgroups(hands_obj)

    eyes = bcr.build_eyeballs_and_brows(rig, body_ref, mat_eye, mat_skin)
    l0 = bcr.join_objects([head_obj, hair_obj, hands_obj] + eyes, "L0_Body_ZombieWalker")
    l0.parent = rig
    arm0 = l0.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    # L1: Worn denim jeans & laced work boots
    l1_parts = _build_trousers_generic(bcr, body_ref, rig, mat_jeans, z_bottom=0.18, pad_mul=1.05, name_prefix="WalkerJeans")
    l1_parts.extend(bcr.build_combat_boots(body_ref, rig, mat_boot, mat_sole, mat_metal))
    l1 = bcr.join_objects(l1_parts, "L1_Base_WalkerJeansBoots")
    bcr.bind_via_data_transfer(l1, body_ref, rig)

    # L2: Tattered open olive-brown parka over stained beige shirt
    l2, _ = _build_jacket_or_hoodie(
        bcr,
        body_ref,
        rig,
        mat_outer=mat_parka,
        mat_inner=mat_shirt,
        open_front=True,
        short_sleeves=False,
        skirt_z=0.72,
        tattered_hem=True,
        name="L2_Parka_ZombieWalker",
    )

    bpy.data.objects.remove(body_ref, do_unlink=True)
    actions = build_walker_animations(rig)

    export_meshes = [l0, l1, l2]
    total_tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in export_meshes)
    print(f"[ZSE WALKER] total_tris={total_tris}, actions={[a.name for a in actions]}")

    if preview_dir:
        rig.animation_data.action = actions[1]  # Walk_Shamble pose!
        bcr.render_preview_views(preview_dir, "Preview_Zombie_Walker", pose_frame=12)

    rig.animation_data.action = actions[0]
    bpy.context.scene.frame_set(1)
    fbx_path = os.path.join(out_dir, "Char_Zombie_Walker.fbx")
    export_rigged_fbx(fbx_path, [rig] + export_meshes, rig)
    print(f"[ZSE BLENDER FBX] Exported {fbx_path} (tris={total_tris})")


def build_zombie_runner_rigged(bcr, out_dir, tex_dir, preview_dir=None):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    body_ref, rig = create_normalized_mpfb_human(get_zombie_runner_macro(), target_height=1.72)
    remove_helper_geometry(body_ref)
    rig.name = "Char_Zombie_Runner_Rig"
    body_ref.name = "_RefBody_Temp"
    bcr.set_smooth(body_ref, True)

    # Materials (washed-out rust-red hoodie on neutral ripstop texture -> TRUE rust-red, zero olive cast!)
    mat_skin = bcr.get_or_create_char_material("Mat_Char_Zombie_Runner_Skin", tex_dir, "T_Char_Zombie_Runner_Skin", (1.0, 1.0, 1.0, 1.0), 0.0, 0.70, 0.65, (1.0, 1.0))
    mat_eye = bcr.get_or_create_char_material("Mat_Char_Zombie_Eye", tex_dir, "T_Char_Eye_Zombie", (1.0, 1.0, 1.0, 1.0), 0.0, 0.14, 0.0, (1.0, 1.0))
    mat_hoodie = bcr.get_or_create_char_material("Mat_Char_Zombie_Runner_Hoodie", tex_dir, "T_Char_RipstopCargo_Slate", (0.78, 0.24, 0.19, 1.0), 0.0, 0.85, 0.72, (2.6, 2.6))
    mat_pants = bcr.get_or_create_char_material("Mat_Char_Zombie_Runner_Pants", tex_dir, "T_Char_KnitWool_Charcoal", (0.28, 0.30, 0.34, 1.0), 0.0, 0.86, 0.64, (2.6, 2.6))
    mat_stripe = bcr.get_or_create_char_material("Mat_Char_Zombie_Runner_Stripe", tex_dir, "T_Char_RipstopCargo_Slate", (0.68, 0.69, 0.66, 1.0), 0.0, 0.82, 0.35, (3.0, 3.0))
    mat_sneaker = bcr.get_or_create_char_material("Mat_Char_Zombie_Runner_Sneaker", tex_dir, "T_Char_RipstopCargo_Slate", (0.62, 0.59, 0.52, 1.0), 0.0, 0.82, 0.55, (3.2, 3.2))
    mat_sole = bcr.get_or_create_char_material("Mat_Char_Survivor_Rubber", tex_dir, "T_Char_CorduraNylon_Slate", (0.38, 0.36, 0.33, 1.0), 0.0, 0.84, 0.45, (3.2, 3.2))

    # L0: Head, neck & bare bloodstained forearms + clawed hands!
    arm_bones = {b.name for b in rig.data.bones if ("Hand" in b.name or "ForeArm" in b.name)}
    arm_idxs = {body_ref.vertex_groups[bn].index for bn in arm_bones if bn in body_ref.vertex_groups}

    head_obj = _extract_body_region(
        bcr, body_ref, "L0_Runner_Head", lambda c, f: (c.z >= 1.38) and (abs(c.x) <= 0.125), decimate_ratio=0.30, mat=mat_skin
    )
    arms_obj = bcr.duplicate_mesh_obj(body_ref, "L0_Runner_ForearmsHands")
    bm = bmesh.new()
    bm.from_mesh(arms_obj.data)
    dvert = bm.verts.layers.deform.active
    to_del = []
    for f in bm.faces:
        w = sum(sum(v[dvert][idx] for idx in arm_idxs if idx in v[dvert]) for v in f.verts) / len(f.verts)
        if w < 0.08:
            to_del.append(f)
    if to_del:
        bmesh.ops.delete(bm, geom=to_del, context="FACES")
    orphan = [v for v in bm.verts if len(v.link_faces) == 0]
    if orphan:
        bmesh.ops.delete(bm, geom=orphan, context="VERTS")
    bm.to_mesh(arms_obj.data)
    bm.free()
    arms_obj.data.update()
    bcr.decimate_mesh(arms_obj, ratio=0.22)
    bcr.set_smooth(arms_obj, True)
    bcr.assign_mat(arms_obj, mat_skin)
    bcr.clean_bone_only_vgroups(arms_obj)

    eyes = bcr.build_eyeballs_and_brows(rig, body_ref, mat_eye, mat_skin)
    l0 = bcr.join_objects([head_obj, arms_obj] + eyes, "L0_Body_ZombieRunner")
    l0.parent = rig
    arm0 = l0.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    # L1: Athletic track pants with side stripes + worn sneakers
    l1_parts = _build_trousers_generic(
        bcr, body_ref, rig, mat_pants, z_bottom=0.11, pad_mul=0.92, stripe_mat=mat_stripe, name_prefix="RunnerTrackPants"
    )
    l1_parts.extend(_build_sneakers(bcr, rig, mat_sneaker, mat_sole))
    l1 = bcr.join_objects(l1_parts, "L1_Base_RunnerPantsSneakers")
    bcr.bind_via_data_transfer(l1, body_ref, rig)

    # L2: Washed-out rust-red zip hoodie with pushed-up sleeves + raised hood
    l2_body, _ = _build_jacket_or_hoodie(
        bcr,
        body_ref,
        rig,
        mat_outer=mat_hoodie,
        mat_inner=None,
        open_front=False,
        short_sleeves=True,
        skirt_z=0.86,
        tattered_hem=True,
        kangaroo_pocket=True,
        name="L2_Hoodie_ZombieRunner",
    )
    l2_hood = _build_hood_up(bcr, body_ref, rig, mat_hoodie, name="L2_Hood_ZombieRunner", offset_base=0.014, brim_forward=0.036)

    bpy.data.objects.remove(body_ref, do_unlink=True)
    actions = build_runner_animations(rig)

    export_meshes = [l0, l1, l2_body, l2_hood]
    total_tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in export_meshes)
    print(f"[ZSE RUNNER] total_tris={total_tris}, actions={[a.name for a in actions]}")

    if preview_dir:
        rig.animation_data.action = actions[0]  # Idle_Twitch crouch pose!
        bcr.render_preview_views(preview_dir, "Preview_Zombie_Runner", pose_frame=18)

    rig.animation_data.action = actions[0]
    bpy.context.scene.frame_set(1)
    fbx_path = os.path.join(out_dir, "Char_Zombie_Runner.fbx")
    export_rigged_fbx(fbx_path, [rig] + export_meshes, rig)
    print(f"[ZSE BLENDER FBX] Exported {fbx_path} (tris={total_tris})")


def build_raider_firearm_rigged(bcr, out_dir, tex_dir, preview_dir=None):
    """Upgrades Char_Raider_Firearm.fbx to full MPFB 2.0.18 Viktor-grade layered Humanoid quality."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    body_ref, rig = create_normalized_mpfb_human(get_raider_macro(), target_height=1.80)
    remove_helper_geometry(body_ref)
    rig.name = "Char_Raider_Firearm_Rig"
    body_ref.name = "_RefBody_Temp"
    bcr.set_smooth(body_ref, True)

    mat_skin = bcr.get_or_create_char_material("Mat_Char_Raider_Skin", tex_dir, "T_Char_Raider_Skin", (1.0, 1.0, 1.0, 1.0), 0.0, 0.70, 0.55, (1.0, 1.0))
    mat_eye = bcr.get_or_create_char_material("Mat_Char_Survivor_Eye", tex_dir, "T_Char_Eye_Viktor", (1.0, 1.0, 1.0, 1.0), 0.0, 0.08, 0.0, (1.0, 1.0))
    mat_parka = bcr.get_or_create_char_material("Mat_Char_Raider_Firearm_Parka", tex_dir, "T_Char_RipstopCargo_Slate", (0.86, 0.42, 0.20, 1.0), 0.0, 0.78, 0.72, (2.4, 2.4))
    mat_collar = bcr.get_or_create_char_material("Mat_Char_Raider_Collar", tex_dir, "T_Char_CorduraNylon_Slate", (0.28, 0.24, 0.22, 1.0), 0.0, 0.84, 0.65, (2.8, 2.8))
    mat_pants = bcr.get_or_create_char_material("Mat_Char_Raider_Pants", tex_dir, "T_Char_RipstopCargo_Slate", (0.30, 0.32, 0.34, 1.0), 0.0, 0.82, 0.68, (2.6, 2.6))
    mat_rig = bcr.get_or_create_char_material("Mat_Char_Raider_Rig", tex_dir, "T_Char_CorduraNylon_Slate", (0.25, 0.27, 0.30, 1.0), 0.04, 0.74, 0.72, (3.0, 3.0))
    mat_mask = bcr.get_or_create_char_material("Mat_Char_Raider_Mask", tex_dir, "T_Char_KnitWool_Charcoal", (0.22, 0.23, 0.25, 1.0), 0.0, 0.90, 0.82, (2.8, 2.8))
    mat_pouch = bcr.get_or_create_char_material("Mat_Char_Survivor_PackLeather", tex_dir, "T_Char_WornLeather_Rust", (0.48, 0.34, 0.26, 1.0), 0.02, 0.70, 0.68, (2.4, 2.4))
    mat_boot = bcr.get_or_create_char_material("Mat_Char_Survivor_BootLeather", tex_dir, "T_Char_WornLeather_Rust", (0.20, 0.17, 0.15, 1.0), 0.02, 0.68, 0.68, (2.6, 2.6))
    mat_sole = bcr.get_or_create_char_material("Mat_Char_Survivor_Rubber", tex_dir, "T_Char_CorduraNylon_Slate", (0.28, 0.28, 0.28, 1.0), 0.02, 0.82, 0.55, (3.2, 3.2))
    mat_metal = bcr.get_or_create_char_material("Mat_Char_Gunmetal", tex_dir, "T_Char_CorduraNylon_Slate", (0.36, 0.39, 0.42, 1.0), 0.78, 0.38, 0.25, (3.0, 3.0))
    mat_brass = bcr.get_or_create_char_material("Mat_Char_BrassAmber", None, None, (0.50, 0.35, 0.12, 1.0), 0.72, 0.38)
    mat_amber = bcr.get_or_create_char_material("Mat_Char_QuarantineAmber", tex_dir, "T_Char_WaxedCanvas_Olive", (0.82, 0.58, 0.14, 1.0), 0.0, 0.62, 0.35, (2.0, 2.0))
    mat_lamp = bcr.get_or_create_char_material("Mat_Char_LampEmissive", None, None, (1.0, 0.92, 0.74, 1.0), 0.0, 0.20, emission=(1.0, 0.88, 0.64, 1.0))

    # L0: Head & 3D Eyes
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    head_obj = _extract_body_region(
        bcr,
        body_ref,
        "L0_Raider_HeadSkin",
        lambda c, f: (c.z >= 1.50) and (abs(c.x) <= 0.120) and (c.z <= (eye_l.z + 0.072) - 0.16 * (c.y - eye_l.y)),
        decimate_ratio=0.30,
        mat=mat_skin,
    )
    eyes = bcr.build_eyeballs_and_brows(rig, body_ref, mat_eye, mat_mask)
    l0 = bcr.join_objects([head_obj] + eyes, "L0_Body_RaiderFirearm")
    l0.parent = rig
    arm0 = l0.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    # L1: Tactical Cargo Pants, 5-Finger Gloves & Boots
    l1 = bcr.build_cargo_pants_and_gloves(body_ref, rig, mat_pants, mat_boot, mat_rig, mat_boot, mat_sole, mat_metal)
    l1.name = "L1_Base_RaiderFirearm"

    # L2: Rust-Ochre Field Parka + Quarantine-Amber Raider Armband on Left Upper Arm
    l2 = bcr.build_field_jacket(body_ref, rig, mat_parka, mat_collar, mat_metal)
    l2.name = "L2_Parka_RaiderFirearm"

    # Armband ring on LeftArm
    la_b = rig.data.bones["mixamorig:LeftArm"]
    p_band = Vector(la_b.head_local).lerp(Vector(la_b.tail_local), 0.35)
    axis = (Vector(la_b.tail_local) - Vector(la_b.head_local)).normalized()
    u_dir = axis.cross(Vector((0.0, 0.0, 1.0))).normalized()
    v_dir = axis.cross(u_dir).normalized()
    b_rings = []
    for off in (-0.042, 0.042):
        c = p_band + axis * off
        b_rings.append([c + (u_dir * math.cos(2 * math.pi * i / 16) + v_dir * math.sin(2 * math.pi * i / 16)) * 0.072 for i in range(16)])
    armband = bcr.make_lofted_tube("L3_RaiderArmband", b_rings, closed_ends=False, mat=mat_amber, uv_scale=3.0)
    bcr.add_solidify_rim(armband, thickness=0.005, offset=1.0)
    bcr.bind_rigid_to_bones(armband, rig, [("mixamorig:LeftArm", 1.0)])

    # L3: Tactical Chest Rig, Mag Pouches, Utility Belt & Kneepads
    l3 = bcr.build_plate_carrier_belt_kneepads(l2, l1, body_ref, rig, mat_rig, mat_pouch, mat_boot, mat_metal, mat_brass, mat_lamp)
    l3.name = "L3_Rig_RaiderFirearm"

    # L4: Ribbed Beanie + Raised Tactical Face Mask/Gaiter (eyes stay expressive!)
    l4_beanie = bcr.build_beanie_and_gaiter(body_ref, rig, mat_mask)
    l4_beanie.name = "L4_Head_RaiderBeanie"
    l4_mask = _build_face_bandana_or_balaclava(bcr, body_ref, rig, mat_mask, name="L4_Mask_RaiderFirearm", high_bridge=True)

    # Bone-parented 9mm Pistol + MuzzleAnchor
    anc_r, pistol, muzzle = _build_raider_hand_pistol(bcr, rig, mat_metal, mat_sole)

    bpy.data.objects.remove(body_ref, do_unlink=True)
    actions = build_raider_animations(rig, is_firearm=True)

    export_meshes = [l0, l1, l2, armband, l3, l4_beanie, l4_mask, pistol]
    total_tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in export_meshes)
    print(f"[ZSE RAIDER FIREARM] total_tris={total_tris}, actions={[a.name for a in actions]}")

    if preview_dir:
        rig.animation_data.action = actions[3]  # Aim_Fire_Pistol pose!
        bcr.render_preview_views(preview_dir, "Preview_Raider_Firearm", pose_frame=5)

    rig.animation_data.action = actions[0]
    bpy.context.scene.frame_set(1)
    fbx_path = os.path.join(out_dir, "Char_Raider_Firearm.fbx")
    export_rigged_fbx(fbx_path, [rig, anc_r, muzzle] + export_meshes, rig)
    print(f"[ZSE BLENDER FBX] Exported {fbx_path} (tris={total_tris})")


def build_raider_melee_rigged(bcr, out_dir, tex_dir, preview_dir=None):
    """Upgrades Char_Raider_Melee.fbx to full MPFB 2.0.18 Viktor-grade layered Humanoid quality."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    body_ref, rig = create_normalized_mpfb_human(get_raider_macro(), target_height=1.78)
    remove_helper_geometry(body_ref)
    rig.name = "Char_Raider_Melee_Rig"
    body_ref.name = "_RefBody_Temp"
    bcr.set_smooth(body_ref, True)

    mat_skin = bcr.get_or_create_char_material("Mat_Char_Raider_Skin", tex_dir, "T_Char_Raider_Skin", (1.0, 1.0, 1.0, 1.0), 0.0, 0.70, 0.55, (1.0, 1.0))
    mat_eye = bcr.get_or_create_char_material("Mat_Char_Survivor_Eye", tex_dir, "T_Char_Eye_Viktor", (1.0, 1.0, 1.0, 1.0), 0.0, 0.08, 0.0, (1.0, 1.0))
    mat_hoodie = bcr.get_or_create_char_material("Mat_Char_Raider_Melee_Hoodie", tex_dir, "T_Char_RipstopCargo_Slate", (0.34, 0.41, 0.56, 1.0), 0.0, 0.80, 0.72, (2.6, 2.6))
    mat_pants = bcr.get_or_create_char_material("Mat_Char_Raider_Pants", tex_dir, "T_Char_RipstopCargo_Slate", (0.28, 0.30, 0.32, 1.0), 0.0, 0.82, 0.68, (2.6, 2.6))
    mat_rig = bcr.get_or_create_char_material("Mat_Char_Raider_Rig", tex_dir, "T_Char_CorduraNylon_Slate", (0.24, 0.26, 0.29, 1.0), 0.04, 0.74, 0.72, (3.0, 3.0))
    mat_bandana = bcr.get_or_create_char_material("Mat_Char_Raider_Bandana", tex_dir, "T_Char_KnitWool_Charcoal", (0.46, 0.14, 0.13, 1.0), 0.0, 0.86, 0.78, (2.8, 2.8))
    mat_boot = bcr.get_or_create_char_material("Mat_Char_Survivor_BootLeather", tex_dir, "T_Char_WornLeather_Rust", (0.20, 0.17, 0.15, 1.0), 0.02, 0.68, 0.68, (2.6, 2.6))
    mat_sole = bcr.get_or_create_char_material("Mat_Char_Survivor_Rubber", tex_dir, "T_Char_CorduraNylon_Slate", (0.28, 0.28, 0.28, 1.0), 0.02, 0.82, 0.55, (3.2, 3.2))
    mat_metal = bcr.get_or_create_char_material("Mat_Char_Gunmetal", tex_dir, "T_Char_CorduraNylon_Slate", (0.44, 0.48, 0.52, 1.0), 0.82, 0.34, 0.25, (3.0, 3.0))
    mat_red = bcr.get_or_create_char_material("Mat_Char_CrowbarRed", None, None, (0.36, 0.08, 0.07, 1.0), 0.25, 0.52)

    # L0: Head & Eyes
    head_obj = _extract_body_region(
        bcr, body_ref, "L0_RaiderMelee_HeadSkin", lambda c, f: (c.z >= 1.48) and (abs(c.x) <= 0.120), decimate_ratio=0.30, mat=mat_skin
    )
    eyes = bcr.build_eyeballs_and_brows(rig, body_ref, mat_eye, mat_rig)
    l0 = bcr.join_objects([head_obj] + eyes, "L0_Body_RaiderMelee")
    l0.parent = rig
    arm0 = l0.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    # L1: Tactical Cargo Pants, Gloves & Boots
    l1 = bcr.build_cargo_pants_and_gloves(body_ref, rig, mat_pants, mat_boot, mat_rig, mat_boot, mat_sole, mat_metal)
    l1.name = "L1_Base_RaiderMelee"

    # L2: Slate-Blue Tactical Hoodie + Raised Hood
    l2_hoodie, hoodie_torso = _build_jacket_or_hoodie(
        bcr,
        body_ref,
        rig,
        mat_outer=mat_hoodie,
        mat_inner=None,
        open_front=False,
        short_sleeves=False,
        skirt_z=0.83,
        tattered_hem=False,
        kangaroo_pocket=True,
        name="L2_Hoodie_RaiderMelee",
    )
    l2_hood = _build_hood_up(bcr, body_ref, rig, mat_hoodie, name="L2_Hood_RaiderMelee", offset_base=0.015, brim_forward=0.030)

    # L3: Light Tactical Protective Vest (compact front & back plates + shoulder straps — lighter silhouette than Firearm rig!)
    vest_front = bcr.make_conformed_patch(
        "MeleeVest_Front",
        hoodie_torso,
        u_range=(-0.135, 0.135),
        z_range=(1.13, 1.42),
        is_front=True,
        nx=5,
        nz=5,
        offset=0.015,
        thickness=0.014,
        taper_top=0.30,
        bevel_corners=True,
        mat=mat_rig,
        uv_scale=3.4,
    )
    vest_back = bcr.make_conformed_patch(
        "MeleeVest_Back",
        hoodie_torso,
        u_range=(-0.135, 0.135),
        z_range=(1.13, 1.43),
        is_front=False,
        nx=5,
        nz=5,
        offset=0.014,
        thickness=0.014,
        taper_top=0.26,
        bevel_corners=True,
        mat=mat_rig,
        uv_scale=3.4,
    )
    vest_parts = [vest_front, vest_back]
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        vest_parts.append(
            bcr.make_beveled_box(
                f"MeleeVestStrap_{side}",
                (0.052, 0.24, 0.022),
                loc=(sign * 0.105, 0.0, 1.495),
                bevel=0.005,
                segments=1,
                mat=mat_rig,
                uv_scale=4.0,
            )
        )
    l3_vest = bcr.join_objects(vest_parts, "L3_Vest_RaiderMelee")
    bcr.bind_rigid_to_bones(l3_vest, rig, [("mixamorig:Spine2", 0.85), ("mixamorig:Spine1", 0.15)])

    # L4: Crimson Tactical Face Bandana
    l4_bandana = _build_face_bandana_or_balaclava(bcr, body_ref, rig, mat_bandana, name="L4_Bandana_RaiderMelee", high_bridge=True)

    # Bone-parented Machete + WeaponTipAnchor
    anc_r, machete, tip = _build_raider_hand_machete(bcr, rig, mat_metal, mat_sole, mat_red)

    bpy.data.objects.remove(body_ref, do_unlink=True)
    actions = build_raider_animations(rig, is_firearm=False)

    export_meshes = [l0, l1, l2_hoodie, l2_hood, l3_vest, l4_bandana, machete]
    total_tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in export_meshes)
    print(f"[ZSE RAIDER MELEE] total_tris={total_tris}, actions={[a.name for a in actions]}")

    if preview_dir:
        rig.animation_data.action = actions[0]  # Idle_Combat crouch/machete pose!
        bcr.render_preview_views(preview_dir, "Preview_Raider_Melee", pose_frame=16)

    rig.animation_data.action = actions[0]
    bpy.context.scene.frame_set(1)
    fbx_path = os.path.join(out_dir, "Char_Raider_Melee.fbx")
    export_rigged_fbx(fbx_path, [rig, anc_r, tip] + export_meshes, rig)
    print(f"[ZSE BLENDER FBX] Exported {fbx_path} (tris={total_tris})")
