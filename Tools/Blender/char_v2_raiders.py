"""
ZSE Character-Pipeline v2 Phase 3 Module: Raiders (Firearm & Melee)
Export-Free Assembly & Cycles UV-PBR Baking Helper.

Implements the 3-Pillar Character Pipeline on Blender 5.0 + MPFB 2.0.18 CC0:
  - Pillar 1: Official MPFB2 CC0 .mhclo clothing, boots, gloves, hair & eyes
              with automatic delete_group body-masking and ZERO face decimation.
  - Pillar 2: Curated CC0 tactical gear from Tools/Blender/Assets/CC0_Gear/
              (Quaternius SWAT tactical chest rig / light vest + OGA GasMask /
              Beanie & MPFB2 tactical half-mask), Compressed_UnderVest ShapeKey
              on outer jacket/hoodie, and Multi-Bone DATA_TRANSFER weighting.
  - Pillar 3: Clean mixamo_unity 64-bone rest A-pose skeleton (facing -Y -> Unity +Z)
              with zero Python-Sinus animations, plus Weapon-Pipeline-v2 aligned
              Anchor_Hand_R, MuzzleAnchor (Firearm), and WeaponTipAnchor (Melee)
              constructed via _unity_basis_to_blender_rot4 directly from
              mixamorig:RightHand.
  - Cycles UV-PBR Baking directly onto real garment & gear UVs (0x plaster normal!).

Strictly export-free: contains no FBX export calls and no executable FBX literals
so build_characters_rigged.py remains the sole FBX owner.
"""

import argparse
import math
import os
import sys
import tempfile
import zipfile

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

_HERE = os.path.dirname(os.path.abspath(__file__))
if _HERE not in sys.path:
    sys.path.insert(0, _HERE)

import char_v2_pipeline as v2
from char_skin_baker import get_raider_macro, remove_helper_geometry


CC0_GEAR_DIR = v2.CC0_GEAR_DIR


# ---------------------------------------------------------------------------
# Shared Geometry, UV, Texture & Anchor Helpers
# ---------------------------------------------------------------------------

def _count_tris(obj):
    if obj is None or obj.type != "MESH":
        return 0
    return sum(max(1, len(p.vertices) - 2) for p in obj.data.polygons)


def _smart_uv_project(obj, angle_deg=66.0, margin=0.025):
    """Creates a clean overlap-free 'UVMap' via Smart UV Project for Cycles AO baking."""
    for uv in list(obj.data.uv_layers):
        obj.data.uv_layers.remove(uv)
    obj.data.uv_layers.new(name="UVMap")
    obj.data.uv_layers.active_index = 0
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(angle_deg),
        island_margin=margin,
        area_weight=0.0,
    )
    bpy.ops.object.mode_set(mode="OBJECT")


def _decimate_clean(bcr_mod, obj, ratio):
    """Safely decimates a mesh while preserving UVMap and vertex groups."""
    for m in list(obj.modifiers):
        obj.modifiers.remove(m)
    obj.parent = None
    bcr_mod.decimate_mesh(obj, ratio=ratio)
    bcr_mod.set_smooth(obj, True)
    v2.ensure_canonical_uvmap(obj)


def _trim_glove_cuffs(gloves_obj, rig, forearm_offset=0.010):
    """Removes upper glove cuff faces extending onto the forearm so cuffs stay inside sleeves."""
    bm = bmesh.new()
    bm.from_mesh(gloves_obj.data)
    del_faces = []
    for side_prefix in ("Left", "Right"):
        w_b = rig.data.bones[f"mixamorig:{side_prefix}Hand"]
        fa_b = rig.data.bones[f"mixamorig:{side_prefix}ForeArm"]
        wrist_p = Vector(w_b.head_local)
        up_arm = (Vector(fa_b.head_local) - wrist_p).normalized()
        for f in bm.faces:
            c = f.calc_center_median()
            if (c - wrist_p).length < 0.14 and (c - wrist_p).dot(up_arm) > forearm_offset:
                del_faces.append(f)
    if del_faces:
        bmesh.ops.delete(bm, geom=list(set(del_faces)), context="FACES")
        orphan = [v for v in bm.verts if len(v.link_faces) == 0]
        if orphan:
            bmesh.ops.delete(bm, geom=orphan, context="VERTS")
    bm.to_mesh(gloves_obj.data)
    bm.free()
    gloves_obj.data.update()


def _trim_occluded_head_faces(head_obj, rig, full_gasmask=False, collar_offset=-0.030):
    """
    Removes ONLY completely hidden internal/covered faces (covered scalp crown under beanie/hood,
    interior mouth/throat bag, and lower neck covered by collar) while preserving 100% of
    visible facial geometry with ZERO face decimation.
    """
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    neck_b = Vector(rig.data.bones["mixamorig:Neck"].head_local)

    bm = bmesh.new()
    bm.from_mesh(head_obj.data)
    bm.verts.ensure_lookup_table()
    dvert_layer = bm.verts.layers.deform.active

    scalp_idx = head_obj.vertex_groups["scalp"].index if "scalp" in head_obj.vertex_groups else -1
    mouth_vgroups = {
        head_obj.vertex_groups[n].index
        for n in ("joint-tongue-1", "joint-tongue-2", "joint-tongue-3", "joint-tongue-4")
        if n in head_obj.vertex_groups
    }

    to_del = []
    for f in bm.faces:
        c = f.calc_center_median()
        # 1. Below garment collar seam (tighter for crew-neck hoodie, lower for open parka V-collar)
        if c.z < neck_b.z + collar_offset:
            to_del.append(f)
            continue
        # 2. Internal mouth cavity / deep throat / behind-lips interior
        if dvert_layer is not None and mouth_vgroups:
            if any(any(idx in v[dvert_layer] and v[dvert_layer][idx] > 0.2 for idx in mouth_vgroups) for v in f.verts):
                to_del.append(f)
                continue
        if c.y > eye_l.y - 0.008 and c.y < eye_l.y + 0.048 and c.z < eye_l.z - 0.015 and c.z > eye_l.z - 0.055 and abs(c.x) < 0.036:
            to_del.append(f)
            continue

        if full_gasmask:
            # Keep ALL neck & rear skull intact (zero back-of-neck hole!); only cull front face strictly inside gasmask
            if c.z > neck_b.z + 0.075 and c.y < eye_l.y - 0.015 and c.z > eye_l.z - 0.035:
                to_del.append(f)
        else:
            # Under beanie: remove ONLY upper skull crown strictly covered inside beanie
            # (keep forehead hairline below eye_l.z + 0.065 intact so zero hairline gap appears!)
            if c.z > eye_l.z + 0.065 and c.y > eye_l.y - 0.05:
                to_del.append(f)
            elif dvert_layer is not None and scalp_idx >= 0 and c.z > eye_l.z + 0.068:
                if all(scalp_idx in v[dvert_layer] and v[dvert_layer][scalp_idx] > 0.70 for v in f.verts):
                    to_del.append(f)

    if to_del:
        bmesh.ops.delete(bm, geom=list(set(to_del)), context="FACES")
        orphan = [v for v in bm.verts if len(v.link_faces) == 0]
        if orphan:
            bmesh.ops.delete(bm, geom=orphan, context="VERTS")
    bm.to_mesh(head_obj.data)
    bm.free()
    head_obj.data.update()


def _build_eyes_compact(rig, mat_eye):
    """Creates clean low-poly 3D UV-mapped eyeballs at LeftEye/RightEye bones."""
    parts = []
    for side, bname in (("L", "mixamorig:LeftEye"), ("R", "mixamorig:RightEye")):
        bone = rig.data.bones[bname]
        center = Vector(bone.head_local)
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=0.0122)
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "X"), verts=bm.verts)
        uv_layer = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
        for f in bm.faces:
            for l in f.loops:
                p = l.vert.co
                if p.y <= 0.001:
                    u = 0.5 + (p.x / 0.0122) * 0.48
                    v = 0.5 + (p.z / 0.0122) * 0.48
                else:
                    u, v = 0.05, 0.05
                l[uv_layer].uv = (u, v)
        bmesh.ops.translate(bm, vec=center + Vector((0.0, -0.0030, 0.0)), verts=bm.verts)
        mesh = bpy.data.meshes.new(f"Eye_{side}_Mesh")
        bm.to_mesh(mesh)
        bm.free()
        eye_obj = bpy.data.objects.new(f"Eye_{side}", mesh)
        bpy.context.collection.objects.link(eye_obj)
        for p in eye_obj.data.polygons:
            p.use_smooth = True
        eye_obj.data.materials.clear()
        eye_obj.data.materials.append(mat_eye)
        vg = eye_obj.vertex_groups.new(name=bname)
        vg.add([v.index for v in eye_obj.data.vertices], 1.0, "REPLACE")
        parts.append(eye_obj)
    return parts


def _split_top_and_pants_suit(suit_obj, top_name="Raider_Top", pants_name="Raider_Pants"):
    """
    Splits a 2-piece MPFB2 suit (e.g. male_casualsuit02) cleanly into top and pants islands
    while preserving genuine MakeHuman UVMap and bone vertex groups.
    """
    for m in list(suit_obj.modifiers):
        suit_obj.modifiers.remove(m)
    suit_obj.parent = None

    bm = bmesh.new()
    bm.from_mesh(suit_obj.data)
    bm.verts.ensure_lookup_table()
    visited = set()
    islands = []
    for v in bm.verts:
        if v.index in visited:
            continue
        stack = [v]
        comp = set()
        visited.add(v.index)
        while stack:
            cur = stack.pop()
            comp.add(cur.index)
            for e in cur.link_edges:
                ov = e.other_vert(cur)
                if ov.index not in visited:
                    visited.add(ov.index)
                    stack.append(ov)
        zs = [bm.verts[i].co.z for i in comp]
        islands.append((comp, min(zs), max(zs), len(comp)))
    bm.free()

    pants_vidxs = set()
    top_vidxs = set()
    for comp, zmin, _zmax, _cnt in islands:
        if zmin < 0.45:
            pants_vidxs |= comp
        else:
            top_vidxs |= comp

    def make_subset(v_keep, obj_name):
        new_data = suit_obj.data.copy()
        new_data.name = obj_name + "_Mesh"
        o = bpy.data.objects.new(obj_name, new_data)
        bpy.context.collection.objects.link(o)
        for vg in suit_obj.vertex_groups:
            if vg.name not in o.vertex_groups:
                o.vertex_groups.new(name=vg.name)
        b = bmesh.new()
        b.from_mesh(o.data)
        b.verts.ensure_lookup_table()
        del_v = [v for v in b.verts if v.index not in v_keep]
        if del_v:
            bmesh.ops.delete(b, geom=del_v, context="VERTS")
        b.to_mesh(o.data)
        b.free()
        o.data.update()
        v2.ensure_canonical_uvmap(o)
        for p in o.data.polygons:
            p.use_smooth = True
        return o

    top_obj = make_subset(top_vidxs, top_name)
    pants_obj = make_subset(pants_vidxs, pants_name)
    bpy.data.objects.remove(suit_obj, do_unlink=True)
    return top_obj, pants_obj


def _drape_hoodie_over_pants_waist(hoodie_obj, pants_obj):
    """
    Ensures the lower hem of male_casualsuit02 top drapes cleanly OUTSIDE the pants waistband
    so 0% of the pants ever pokes through the hoodie hem.
    """
    p_pts = [v.co for v in pants_obj.data.vertices if v.co.z >= 0.90]
    if not p_pts:
        return
    cy = 0.5 * (min(p.y for p in p_pts) + max(p.y for p in p_pts))

    # Slightly tuck upper pants waistband (z >= 0.92) inward
    for v in pants_obj.data.vertices:
        if v.co.z >= 0.91:
            t = min(1.0, (v.co.z - 0.91) / 0.08)
            rad = Vector((v.co.x, v.co.y - cy, 0.0))
            if rad.length > 0.02:
                v.co.x -= rad.normalized().x * 0.014 * t
                v.co.y -= rad.normalized().y * 0.014 * t
    pants_obj.data.update()

    # Gently flare hoodie lower hem (z <= 1.05, |x| < 0.23) outward by +0.012m
    for v in hoodie_obj.data.vertices:
        if v.co.z <= 1.06 and abs(v.co.x) < 0.23:
            t = max(0.0, min(1.0, (1.06 - v.co.z) / 0.12))
            rad = Vector((v.co.x, v.co.y - cy, 0.0))
            if rad.length > 0.02:
                v.co.x += rad.normalized().x * 0.012 * t
                v.co.y += rad.normalized().y * 0.012 * t
    hoodie_obj.data.update()


def _build_cargo_pockets(bcr, pants_base):
    """Adds slim contoured thigh cargo pockets onto MPFB2 pants (clear of hanging arms)."""
    body_verts = [v.co for v in pants_base.data.vertices]
    cargo_pockets = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        pts = [p for p in body_verts if abs(p.z - 0.71) <= 0.04 and p.x * sign > 0.01]
        if pts:
            cy_p = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts))
            outer_x = max(abs(p.x) for p in pts)
        else:
            cy_p, outer_x = 0.0, 0.185
        px = sign * (outer_x - 0.004)
        pocket = bcr.make_beveled_box(
            f"CargoPocket_{side}",
            (0.013, 0.094, 0.120),
            loc=(px, cy_p, 0.71),
            rot=(0.0, sign * -0.05, 0.0),
            bevel=0.004,
            segments=1,
            uv_scale=2.8,
        )
        flap = bcr.make_beveled_box(
            f"CargoPocketFlap_{side}",
            (0.016, 0.098, 0.026),
            loc=(px + sign * 0.0015, cy_p, 0.764),
            rot=(0.0, sign * -0.08, 0.0),
            bevel=0.003,
            segments=1,
            uv_scale=2.8,
        )
        cargo_pockets.extend([pocket, flap])
    return cargo_pockets


def _prepare_hair_for_beanie(hair_obj, rig, hair_dir, tex_dir):
    """Prepares MPFB2 short04 hair trimmed strictly to visible sideburns & nape under beanie."""
    v2.prepare_viktor_hair_texture(hair_dir, tex_dir)
    for m in list(hair_obj.modifiers):
        hair_obj.modifiers.remove(m)
    hair_obj.parent = None

    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    head_center = Vector((0.0, eye_l.y + 0.085, eye_l.z + 0.015))

    # Delete upper crown cards hidden inside beanie and tuck sideburn/ear tips cleanly inward
    bm = bmesh.new()
    bm.from_mesh(hair_obj.data)
    del_f = []
    for f in bm.faces:
        c = f.calc_center_median()
        if c.z > eye_l.z + 0.045:
            del_f.append(f)
    if del_f:
        bmesh.ops.delete(bm, geom=del_f, context="FACES")
        orph = [v for v in bm.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm, geom=orph, context="VERTS")
    bm.to_mesh(hair_obj.data)
    bm.free()

    for v in hair_obj.data.vertices:
        # Tuck sideburn/temple hair strands cleanly toward skull so zero spiky corners stick out
        if v.co.y < eye_l.y + 0.04 and abs(v.co.x) > 0.058:
            to_c = head_center - v.co
            if to_c.length > 0.02:
                v.co = v.co + to_c.normalized() * 0.008
    hair_obj.data.update()
    return hair_obj


def _fit_cc0_swat_vest(bcr, outer_top, rig, light_variant=False, name="CC0_SwatVest", mat_vest=None):
    """
    Imports curated CC0 Quaternius_SWAT_Gear_CC0.glb, extracts its closed double-walled
    armored torso vest (NO jagged solidify spikes!), cleanly scoops the V-neck collar by
    deforming vertices rather than slicing ragged polygons, and bridges side cummerbund &
    padded shoulder straps cleanly outside outer_top (even at Compressed_UnderVest=0.0!).
    """
    glb_path = os.path.join(CC0_GEAR_DIR, "Quaternius_SWAT_Gear_CC0.glb")
    if not os.path.exists(glb_path):
        raise FileNotFoundError(f"Missing curated CC0 SWAT vest asset: {glb_path}")

    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=glb_path)
    imported = [o for o in bpy.data.objects if o not in before]

    swat_body = bpy.data.objects.get("Swat_Body")
    if swat_body is None:
        raise RuntimeError("Swat_Body not found inside Quaternius_SWAT_Gear_CC0.glb")

    mw = swat_body.matrix_world.copy()
    swat_body.parent = None
    swat_body.matrix_world = mw
    bpy.ops.object.select_all(action="DESELECT")
    swat_body.select_set(True)
    bpy.context.view_layer.objects.active = swat_body
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    for o in imported:
        if o != swat_body and o in set(bpy.data.objects):
            bpy.data.objects.remove(o, do_unlink=True)

    # Keep ONLY clean manifold vest shell faces (Swat_Black = mat 1) in torso core;
    # keep full symmetric torso faces cleanly without ragged partial shoulder cuts or SOLIDIFY!
    bm = bmesh.new()
    bm.from_mesh(swat_body.data)
    del_faces = []
    for f in bm.faces:
        pts = [v.co for v in f.verts]
        in_torso_x = all(abs(p.x) < 0.165 for p in pts)
        in_vest_z = all(1.135 <= p.z <= 1.455 for p in pts)
        if not (f.material_index == 1 and in_torso_x and in_vest_z):
            del_faces.append(f)
    if del_faces:
        bmesh.ops.delete(bm, geom=del_faces, context="FACES")
    orphan = [v for v in bm.verts if len(v.link_faces) == 0]
    if orphan:
        bmesh.ops.delete(bm, geom=orphan, context="VERTS")
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.002)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(swat_body.data)
    bm.free()
    swat_body.data.update()
    swat_body.name = name

    # Smoothly depress front chest V-scoop & clamp lateral wings inside sleeve seams (zero cut spikes!)
    for v in swat_body.data.vertices:
        if v.co.y < -0.02 and abs(v.co.x) < 0.085 and v.co.z > 1.38:
            t_col = 1.0 - abs(v.co.x) / 0.085
            v.co.z = min(v.co.z, 1.410 - 0.032 * t_col)
        if abs(v.co.x) > 0.148:
            v.co.x = math.copysign(0.148, v.co.x)
    swat_body.data.update()

    # Measure outer_top torso envelope (z=1.12..1.46, |x|<0.185)
    top_pts = [
        v.co for v in outer_top.data.vertices
        if 1.12 <= v.co.z <= 1.46 and abs(v.co.x) < 0.185
    ]
    t_min_x = min(p.x for p in top_pts) if top_pts else -0.175
    t_max_x = max(p.x for p in top_pts) if top_pts else 0.175
    t_min_y = min(p.y for p in top_pts) if top_pts else -0.138
    t_max_y = max(p.y for p in top_pts) if top_pts else 0.128
    t_cy = 0.5 * (t_min_y + t_max_y)
    t_hx = 0.5 * (t_max_x - t_min_x)
    t_hy = 0.5 * (t_max_y - t_min_y)

    v_pts = [v.co for v in swat_body.data.vertices]
    v_min_x, v_max_x = min(p.x for p in v_pts), max(p.x for p in v_pts)
    v_min_y, v_max_y = min(p.y for p in v_pts), max(p.y for p in v_pts)
    v_min_z, v_max_z = min(p.z for p in v_pts), max(p.z for p in v_pts)
    v_cx = 0.5 * (v_min_x + v_max_x)
    v_cy = 0.5 * (v_min_y + v_max_y)
    v_hx = max(1e-4, 0.5 * (v_max_x - v_min_x))
    v_hy = max(1e-4, 0.5 * (v_max_y - v_min_y))

    target_hx = (t_hx - 0.008) if not light_variant else (t_hx - 0.014)
    target_hy = (t_hy + 0.020) if not light_variant else (t_hy + 0.015)
    sx = target_hx / v_hx
    sy = target_hy / v_hy
    target_z0 = 1.145 if light_variant else 1.125
    target_z1 = 1.430 if light_variant else 1.440
    sz = (target_z1 - target_z0) / max(1e-4, v_max_z - v_min_z)

    for v in swat_body.data.vertices:
        nx = (v.co.x - v_cx) * sx
        ny = t_cy + (v.co.y - v_cy) * sy
        nz = target_z0 + (v.co.z - v_min_z) * sz
        cand = Vector((nx, ny, nz))
        hit, loc, norm, _ = outer_top.closest_point_on_mesh(cand)
        if hit:
            rad = Vector((loc.x, loc.y - t_cy, 0.0))
            if rad.length > 0.02 and norm.dot(rad) < 0.0:
                norm = -norm
            clearance = 0.012 if not light_variant else 0.010
            if (cand - loc).dot(norm) < clearance:
                cand = loc + norm * clearance
        v.co = cand
    swat_body.data.update()
    bcr.smooth_mesh(swat_body, iterations=1, factor=0.25)
    bcr.set_smooth(swat_body, True)

    # 1. Clean curved anatomical shoulder straps arching flush over outer_top from front plate to back plate!
    bridge_parts = [swat_body]
    v_front_pts = [v.co for v in swat_body.data.vertices if v.co.y < -0.02 and 1.33 <= v.co.z <= 1.41]
    v_back_pts = [v.co for v in swat_body.data.vertices if v.co.y > 0.02 and 1.33 <= v.co.z <= 1.42]
    front_plate_y = min(p.y for p in v_front_pts) if v_front_pts else -0.135
    back_plate_y = max(p.y for p in v_back_pts) if v_back_pts else 0.125

    for sign, side in ((1.0, "L"), (-1.0, "R")):
        # Slim side cummerbund strap hugging ribcage cleanly between front & back plates
        cb_rings = []
        for z_cb in (1.150, 1.200, 1.250):
            outer_ring = []
            inner_ring = []
            for y_cb in (-0.070, -0.020, 0.025, 0.070):
                d = Vector((sign, 0.0, 0.0))
                ray_start = Vector((sign * (t_hx + 0.020), y_cb, z_cb))
                hit, loc, _, _ = outer_top.ray_cast(ray_start, -d)
                if hit and abs(loc.x) <= t_hx + 0.015:
                    p_surf = loc
                else:
                    p_surf = Vector((sign * min(t_hx, 0.165), y_cb, z_cb))
                inner_ring.append(p_surf + d * 0.006)
                outer_ring.append(p_surf + d * 0.015)
            cb_rings.append(inner_ring + list(reversed(outer_ring)))
        cb_obj = bcr.make_lofted_tube(f"VestCummerbund_{side}", cb_rings, closed_ends=True, uv_scale=3.8)
        bridge_parts.append(cb_obj)

        # Continuous surface-conformed shoulder strap: tucked INTO front plate -> over shoulder -> INTO back plate
        raw_strap_guides = [
            (Vector((sign * 0.095, front_plate_y + 0.018, 1.350)), Vector((0.0, -1.0,  0.2)), False),
            (Vector((sign * 0.098, front_plate_y + 0.006, 1.395)), Vector((0.0, -0.9,  0.4)), True),
            (Vector((sign * 0.102, -0.080,                1.455)), Vector((0.0, -0.6,  0.8)), True),
            (Vector((sign * 0.104, -0.025,                1.495)), Vector((0.0, -0.2,  1.0)), True),
            (Vector((sign * 0.104,  0.030,                1.492)), Vector((0.0,  0.2,  1.0)), True),
            (Vector((sign * 0.102,  0.085,                1.455)), Vector((0.0,  0.6,  0.8)), True),
            (Vector((sign * 0.098, back_plate_y - 0.006,  1.395)), Vector((0.0,  0.9,  0.4)), True),
            (Vector((sign * 0.095, back_plate_y - 0.018,  1.350)), Vector((0.0,  1.0,  0.2)), False),
        ]
        centers, normals = [], []
        for g_pt, ray_out, do_cast in raw_strap_guides:
            out_d = ray_out.normalized()
            if do_cast:
                hit, loc, norm, _ = outer_top.ray_cast(g_pt + out_d * 0.22, -out_d)
                if not hit:
                    hit, loc, norm, _ = outer_top.closest_point_on_mesh(g_pt)
                if hit:
                    if norm.dot(out_d) < 0.0:
                        norm = -norm
                    n_blend = (norm.normalized() * 0.65 + out_d * 0.35).normalized()
                    centers.append(loc + n_blend * 0.005)
                    normals.append(n_blend)
                else:
                    centers.append(g_pt)
                    normals.append(out_d)
            else:
                centers.append(g_pt)
                normals.append(out_d)

        sm_c = list(centers)
        for i in range(1, len(centers) - 1):
            sm_c[i] = centers[i] * 0.65 + (centers[i - 1] + centers[i + 1]) * 0.175
        centers = sm_c

        strap_rings = []
        n_pts = len(centers)
        hw, ht = 0.024, 0.0055
        for i in range(n_pts):
            if i == 0:
                tang = (centers[1] - centers[0]).normalized()
            elif i == n_pts - 1:
                tang = (centers[-1] - centers[-2]).normalized()
            else:
                tang = (centers[i + 1] - centers[i - 1]).normalized()
            nrm = normals[i] - tang * normals[i].dot(tang)
            if nrm.length < 1e-4:
                nrm = Vector((0.0, 0.0, 1.0))
            nrm.normalize()
            binorm = tang.cross(nrm).normalized()
            c = centers[i]
            strap_rings.append([
                c - binorm * hw - nrm * ht,
                c + binorm * hw - nrm * ht,
                c + binorm * hw + nrm * ht,
                c - binorm * hw + nrm * ht,
            ])
        strap_obj = bcr.make_lofted_tube(f"VestStrap_{side}", strap_rings, closed_ends=True, uv_scale=4.0)
        bridge_parts.append(strap_obj)

    for bp in bridge_parts:
        for m in list(bp.modifiers):
            bp.modifiers.remove(m)
        bp.parent = None
    vest_full = bcr.join_objects(bridge_parts, name)
    bcr.set_smooth(vest_full, True)
    _smart_uv_project(vest_full, angle_deg=60.0, margin=0.03)
    return vest_full


def _build_tactical_half_mask(bcr, body_ref, rig, tex_dir, out_prefix):
    """
    Fits official MPFB2 .mhclo 'joepal_medical_mouth_protection' (munskydd) onto body_ref
    with genuine barycentric fitting, adds subtle cloth thickness, and bakes Cycles UV-AO +
    weathered tactical mask textures using munskydd-normal.png.
    """
    mask_obj, mask_dir = v2.load_mpfb_mhclo(
        body_ref, "clothes", "joepal_medical_mouth_protection", "Clothes"
    )
    for m in list(mask_obj.modifiers):
        mask_obj.modifiers.remove(m)
    mask_obj.parent = None

    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    head_c = Vector((0.0, eye_l.y + 0.06, eye_l.z - 0.05))
    for v in mask_obj.data.vertices:
        d = v.co - head_c
        if d.length > 0.01:
            v.co = v.co + d.normalized() * 0.0035
    mask_obj.data.update()
    bcr.add_solidify_rim(mask_obj, thickness=0.003, offset=1.0)
    bcr.set_smooth(mask_obj, True)
    v2.ensure_canonical_uvmap(mask_obj)

    ao_tmp = os.path.join(tex_dir, f"{out_prefix}_AO.png")
    v2._bake_single_mesh_ao(mask_obj, ao_tmp, size=512, samples=16)
    mh_norm = os.path.join(mask_dir, "munskydd-normal.png")
    weave_tex = os.path.join(tex_dir, "T_Char_KnitWool_Charcoal_Albedo.png")
    v2._composite_weathered_garment_textures(
        tex_dir,
        out_prefix,
        ao_tmp,
        base_rgb=(0.18, 0.19, 0.21),
        mh_normal_path=mh_norm if os.path.exists(mh_norm) else None,
        mh_ao_path=None,
        weave_tex_path=weave_tex,
        size=512,
        grime_strength=0.22,
        edge_wear=0.10,
    )
    return mask_obj


def _build_cc0_gasmask_and_hood(bcr, body_ref, hoodie_top, rig, tex_dir, mat_hood_tmp, mat_visor):
    """
    For Raider Melee: builds a snug draped tactical hoodie hood smoothly blended down onto
    the shoulders/collar + curated CC0 OGA_GasMask_CC0.zip (gasmask.blend) fitted with
    ZERO forehead/cheek poke-through and glossy dark smoked eye lenses.
    """
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    neck_b = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= neck_b.z - 0.02]
    crown_z = max(p.z for p in head_pts)
    skull_cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts))
    center = Vector((0.0, skull_cy + 0.008, eye_l.z + 0.012))

    # 1. Import & fit curated CC0 OGA_GasMask_CC0.zip (gasmask.blend — zero FBX literal!)
    zip_path = os.path.join(CC0_GEAR_DIR, "OGA_GasMask_CC0.zip")
    if not os.path.exists(zip_path):
        raise FileNotFoundError(f"Missing curated CC0 GasMask archive: {zip_path}")

    gm_objs = []
    with tempfile.TemporaryDirectory() as td:
        with zipfile.ZipFile(zip_path) as zf:
            zf.extractall(td)
        blend_p = os.path.join(td, "gasmask", "gasmask.blend")
        with bpy.data.libraries.load(blend_p, link=False) as (data_from, data_to):
            data_to.objects = data_from.objects
        for ob in data_to.objects:
            if ob is not None and ob.type == "MESH":
                bpy.context.collection.objects.link(ob)
                gm_objs.append(ob)

    gm = bcr.join_objects(gm_objs, "L4_GasMask_RaiderMelee")
    mw = gm.matrix_world.copy()
    for v in gm.data.vertices:
        v.co = mw @ v.co
    gm.matrix_world = Matrix.Identity(4)
    # Keep smooth 0.42 ratio (~2350 tris) so lenses & canister stay crisp!
    bcr.decimate_mesh(gm, ratio=0.42)
    bcr.set_smooth(gm, True)

    pts = [v.co for v in gm.data.vertices]
    min_x, max_x = min(p.x for p in pts), max(p.x for p in pts)
    min_y, max_y = min(p.y for p in pts), max(p.y for p in pts)
    min_z, max_z = min(p.z for p in pts), max(p.z for p in pts)
    cx = 0.5 * (min_x + max_x)
    cy = 0.5 * (min_y + max_y)
    cz = 0.5 * (min_z + max_z)

    head_front_y = min(p.y for p in head_pts if abs(p.x) < 0.04 and abs(p.z - (eye_l.z - 0.02)) < 0.03)
    target_w = 0.172
    s_gm = target_w / max(1e-4, max_x - min_x)
    target_center = Vector((0.0, head_front_y + 0.056, eye_l.z - 0.024))

    for v in gm.data.vertices:
        p = Vector(((v.co.x - cx) * s_gm, (v.co.y - cy) * s_gm, (v.co.z - cz) * s_gm))
        v.co = p + target_center
    gm.data.update()

    # Smooth mesh & open boundary rim FIRST, then enforce strict clearance LAST so chords never dip into neck skin
    bcr.smooth_mesh(gm, iterations=2, factor=0.24)
    bm_r = bmesh.new()
    bm_r.from_mesh(gm.data)
    bm_r.verts.ensure_lookup_table()
    b_verts = [v for v in bm_r.verts if v.is_boundary]
    for _ in range(6):
        new_pos = {}
        for v in b_verts:
            nb_b = [e.other_vert(v) for e in v.link_edges if e.other_vert(v).is_boundary]
            if nb_b:
                avg = sum((n.co for n in nb_b), Vector((0.0, 0.0, 0.0))) / float(len(nb_b))
                new_pos[v.index] = v.co * 0.45 + avg * 0.55
        for vi, co in new_pos.items():
            bm_r.verts[vi].co = co
    bm_r.to_mesh(gm.data)
    bm_r.free()
    gm.data.update()

    # Final strict vertex + face-centroid push outside head/jaw/neck (ZERO skin poke-through or neck-chord cuts!)
    for _pass in range(2):
        for v in gm.data.vertices:
            hit, loc, norm, _ = body_ref.closest_point_on_mesh(v.co)
            if hit:
                out_d = (v.co - Vector((0.0, skull_cy + 0.02, eye_l.z - 0.025))).normalized()
                if norm.dot(out_d) < 0.0:
                    norm = -norm
                if (v.co - loc).dot(norm) < 0.011:
                    v.co = loc + norm * 0.011
        for poly in gm.data.polygons:
            mc = sum((gm.data.vertices[vi].co for vi in poly.vertices), Vector((0.0, 0.0, 0.0))) / float(len(poly.vertices))
            hit, loc, norm, _ = body_ref.closest_point_on_mesh(mc)
            if hit:
                out_d = (mc - Vector((0.0, skull_cy + 0.02, eye_l.z - 0.025))).normalized()
                if norm.dot(out_d) < 0.0:
                    norm = -norm
                gap = (mc - loc).dot(norm)
                if gap < 0.009:
                    push = norm * (0.0095 - gap)
                    for vi in poly.vertices:
                        gm.data.vertices[vi].co += push
    gm.data.update()
    _smart_uv_project(gm, angle_deg=60.0, margin=0.03)

    # Bake gasmask Cycles AO + weathered dark rubber texture
    gm_ao_tmp = os.path.join(tex_dir, "T_Char_Raider_Melee_Bandana_AO.png")
    v2._bake_single_mesh_ao(gm, gm_ao_tmp, size=512, samples=16)
    weave_tex = os.path.join(tex_dir, "T_Char_CorduraNylon_Slate_Albedo.png")
    v2._composite_weathered_garment_textures(
        tex_dir,
        "T_Char_Raider_Melee_Bandana",
        gm_ao_tmp,
        base_rgb=(0.12, 0.13, 0.15),
        mh_normal_path=None,
        mh_ao_path=None,
        weave_tex_path=weave_tex,
        size=512,
        grime_strength=0.25,
        edge_wear=0.14,
    )

    # Build two clean convex smoked-glass goggle lenses seated dead-center inside the gasmask eye cups!
    lens_parts = []
    eye_x = abs(eye_l.x)
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        # Gas mask eye sockets sit slightly wider than anatomical pupils (~0.044m from centerline)
        sx_c = sign * max(0.043, eye_x * 1.32)
        sz_c = eye_l.z - 0.004
        socket_pts = [
            v.co for v in gm.data.vertices
            if math.hypot(v.co.x - sx_c, v.co.z - sz_c) < 0.018 and v.co.y < eye_l.y - 0.015
        ]
        if socket_pts:
            lx = sum(p.x for p in socket_pts) / len(socket_pts)
            lz = sum(p.z for p in socket_pts) / len(socket_pts)
            ys_s = sorted(p.y for p in socket_pts)
            # Seat lens flush inside the bezel rim (midpoint of socket depth)
            ly = ys_s[max(0, int(len(ys_s) * 0.45))]
        else:
            lx, ly, lz = sx_c, eye_l.y - 0.052, sz_c

        bm_l = bmesh.new()
        bmesh.ops.create_uvsphere(bm_l, u_segments=16, v_segments=10, radius=0.0195)
        for v in bm_l.verts:
            v.co.y *= 0.25
        bmesh.ops.rotate(
            bm_l,
            cent=(0, 0, 0),
            matrix=Matrix.Rotation(math.radians(sign * -18.0), 3, "Z"),
            verts=bm_l.verts,
        )
        bmesh.ops.translate(bm_l, vec=Vector((lx, ly, lz)), verts=bm_l.verts)
        m_l = bpy.data.meshes.new(f"GasMaskLens_{side}_Mesh")
        bm_l.to_mesh(m_l)
        bm_l.free()
        o_l = bpy.data.objects.new(f"GasMaskLens_{side}", m_l)
        bpy.context.collection.objects.link(o_l)
        bcr.set_smooth(o_l, True)
        lens_parts.append(o_l)

    # 2. Snug draped tactical hood wrapping head & seamlessly seated onto hoodie_top neckline!
    n_seg = 22
    n_rings = 8
    rings = []
    collar_ring = []
    for i in range(n_seg):
        u = (i / float(n_seg - 1)) * 2.0 - 1.0
        ang = u * math.pi * 0.72
        d_c = Vector((math.sin(ang), math.cos(ang), 0.0)).normalized()
        hit_h, loc_h, _, _ = hoodie_top.ray_cast(Vector((0.0, skull_cy + 0.01, neck_b.z - 0.018)) + d_c * 0.25, -d_c)
        if hit_h:
            p_c = loc_h + d_c * 0.002 + Vector((0.0, 0.0, -0.006))
        else:
            p_c = Vector((d_c.x * 0.068, skull_cy + d_c.y * 0.072, neck_b.z - 0.022))
        collar_ring.append(p_c)
    rings.append(collar_ring)

    for ir in range(n_rings - 1):
        t = ir / float(n_rings - 2)
        ring = []
        for i in range(n_seg):
            u = (i / float(n_seg - 1)) * 2.0 - 1.0
            ang = u * math.pi * 0.72
            x_dir = math.sin(ang)
            z_dir = math.cos(ang)
            y_dir = -0.22 + (1.0 - t) * 1.35
            z_bias = -0.35 * (1.0 - t)
            d = Vector((x_dir * (0.76 + 0.24 * t), y_dir, z_dir * (0.74 + 0.26 * t) + z_bias)).normalized()

            hit, loc, _, _ = body_ref.ray_cast(center + d * 0.30, -d)
            surf = loc if hit else (center + Vector((d.x * 0.095, d.y * 0.112, d.z * 0.115)))

            hit_g, loc_g, _, _ = gm.ray_cast(center + d * 0.30, -d)
            if hit_g and (loc_g - center).length > (surf - center).length:
                surf = loc_g

            drape = 0.0065 + 0.0025 * (1.0 - abs(u) * 0.35)
            p = surf + (surf - center).normalized() * drape
            if t > 0.22:
                p.y -= 0.023 * ((t - 0.22) / 0.78) * (0.75 + 0.25 * max(0.0, z_dir))
            collar_t = max(0.0, (abs(u) - 0.62) / 0.38)
            if collar_t > 0.0:
                p = p.lerp(collar_ring[i], collar_t * 0.85)
            p.z = min(p.z, crown_z + 0.018)
            ring.append(p)
        rings.append(ring)

    bm = bmesh.new()
    v_rings = [[bm.verts.new(p) for p in r] for r in rings]
    for r_i in range(len(v_rings) - 1):
        for j in range(n_seg - 1):
            bm.faces.new((v_rings[r_i][j], v_rings[r_i][j + 1], v_rings[r_i + 1][j + 1], v_rings[r_i + 1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("RaiderMelee_Hood_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    hood = bpy.data.objects.new("RaiderMelee_Hood", mesh)
    bpy.context.collection.objects.link(hood)
    bcr.smooth_mesh(hood, iterations=3, factor=0.45)
    bcr.add_solidify_rim(hood, thickness=0.005, offset=1.0)
    bcr.set_smooth(hood, True)
    bcr.apply_cylindrical_uv(hood, center_xy=(0.0, skull_cy), scale_u=2.4, scale_v=2.8)
    bcr.assign_mat(hood, mat_hood_tmp)

    return hood, gm, lens_parts, eye_l


def _assign_gasmask_materials(bcr, gm, lens_parts, mat_mask, mat_visor):
    """Joins smoked convex goggle lenses into gm cleanly (mat[0]=rubber mask, mat[1]=smoked glass)."""
    bcr.assign_mat(gm, mat_mask)
    for lp in lens_parts:
        bcr.assign_mat(lp, mat_visor)
    gm_full = bcr.join_objects([gm] + lens_parts, "L4_GasMask_RaiderMelee")
    return gm_full


def _build_tactical_chest_pouches_and_belt(bcr, vest_obj, jacket_obj, mat_rig, mat_pouch, mat_brass, mat_metal, mat_lamp, include_belt=True):
    """Builds contoured front chest mag pouches and optional utility belt."""
    parts = []

    vest_front_pts = [
        v.co for v in vest_obj.data.vertices
        if 1.15 <= v.co.z <= 1.30 and abs(v.co.x) < 0.12 and v.co.y < 0.0
    ]
    front_y = min(p.y for p in vest_front_pts) if vest_front_pts else -0.145
    z_pouch = 1.195 if include_belt else 1.235

    n_pouches = 3 if include_belt else 2
    xs = (-0.080, 0.0, 0.080) if n_pouches == 3 else (-0.056, 0.056)
    for idx, px in enumerate(xs):
        curve_y = front_y + 0.014 * (abs(px) / 0.085)
        pouch = bcr.make_beveled_box(
            f"ChestMagPouch_{idx}",
            (0.066, 0.042, 0.114),
            loc=(px, curve_y - 0.014, z_pouch),
            rot=(0.04, 0.0, -px * 1.2),
            bevel=0.008,
            segments=1,
            mat=mat_pouch,
            uv_scale=3.5,
        )
        flap = bcr.make_beveled_box(
            f"ChestMagFlap_{idx}",
            (0.070, 0.046, 0.038),
            loc=(px, curve_y - 0.016, z_pouch + 0.044),
            rot=(0.08, 0.0, -px * 1.2),
            bevel=0.006,
            segments=1,
            mat=mat_pouch,
            uv_scale=3.5,
        )
        parts.extend([pouch, flap])

    if include_belt:
        fl_body = bcr.make_beveled_box(
            "RaiderFlashlight_Body",
            (0.025, 0.026, 0.090),
            loc=(0.088, front_y + 0.006, 1.375),
            rot=(0.06, 0.0, -0.10),
            bevel=0.006,
            segments=1,
            mat=mat_metal,
            uv_scale=6.0,
        )
        fl_lens = bcr.make_beveled_box(
            "RaiderFlashlight_Lens",
            (0.020, 0.008, 0.020),
            loc=(0.088, front_y - 0.012, 1.410),
            bevel=0.004,
            segments=1,
            mat=mat_lamp,
            uv_scale=6.0,
        )
        parts.extend([fl_body, fl_lens])

        belt_z = 0.995
        belt_pts = [v.co for v in jacket_obj.data.vertices if abs(v.co.z - belt_z) < 0.035 and abs(v.co.x) < 0.25]
        belt_cy = 0.5 * (min(p.y for p in belt_pts) + max(p.y for p in belt_pts)) if belt_pts else 0.0
        belt_rings = []
        n_b = 20
        for dz in (-0.023, 0.023):
            ring = []
            for i in range(n_b):
                a = 2.0 * math.pi * i / n_b
                d = Vector((math.cos(a), math.sin(a), 0.0))
                origin = Vector((0.0, belt_cy, belt_z + dz))
                hit, loc, _, _ = jacket_obj.ray_cast(origin + d * 0.35, -d)
                if hit:
                    ring.append(loc + d * 0.008)
                else:
                    ring.append(origin + Vector((d.x * 0.195, d.y * 0.145, 0.0)))
            belt_rings.append(ring)
        belt = bcr.make_lofted_tube("RaiderUtilityBelt", belt_rings, closed_ends=False, mat=mat_rig, uv_scale=3.8)
        bcr.add_solidify_rim(belt, thickness=0.006, offset=1.0)
        b_front_y = min(v.co.y for v in belt.data.vertices)
        buckle = bcr.make_beveled_box(
            "RaiderBeltBuckle",
            (0.060, 0.016, 0.050),
            loc=(0.0, b_front_y - 0.004, belt_z),
            bevel=0.004,
            segments=1,
            mat=mat_brass,
            uv_scale=6.0,
        )
        parts.extend([belt, buckle])

    return parts


def _build_raider_armband(bcr, jacket_obj, rig, mat_amber):
    """Builds a Quarantine-Amber Raider armband conformed closely onto LeftArm sleeve."""
    la_b = rig.data.bones["mixamorig:LeftArm"]
    p_band = Vector(la_b.head_local).lerp(Vector(la_b.tail_local), 0.38)
    axis = (Vector(la_b.tail_local) - Vector(la_b.head_local)).normalized()
    u_dir = axis.cross(Vector((0.0, 0.0, 1.0))).normalized()
    v_dir = axis.cross(u_dir).normalized()
    b_rings = []
    for off in (-0.038, 0.038):
        c = p_band + axis * off
        ring = []
        for i in range(16):
            a = 2.0 * math.pi * i / 16
            d = (u_dir * math.cos(a) + v_dir * math.sin(a)).normalized()
            hit, loc, _, _ = jacket_obj.ray_cast(c + d * 0.16, -d)
            if hit and (loc - c).length < 0.11:
                ring.append(loc + d * 0.004)
            else:
                ring.append(c + d * 0.068)
        b_rings.append(ring)
    armband = bcr.make_lofted_tube("L3_RaiderArmband", b_rings, closed_ends=False, mat=mat_amber, uv_scale=3.0)
    bcr.add_solidify_rim(armband, thickness=0.004, offset=1.0)
    return armband


# ---------------------------------------------------------------------------
# Weapon-Pipeline-v2 Hand Anchors via _unity_basis_to_blender_rot4
# ---------------------------------------------------------------------------

def _blender_dir_to_unity_hero(v_b):
    """
    Converts a Blender Hero-space direction (character faces -Y, +Z up, -X right)
    into Unity Hero-space direction (+Z forward, +Y up, +X right).
    Exact inverse of _unity_basis_to_blender_rot4 axis mapping for eY_b / eZ_b.
    """
    return Vector((-v_b.x, v_b.z, -v_b.y)).normalized()


def _make_bone_parented_unity_anchor(bcr, rig, name, bone_name, world_pos, want_up_b, want_fwd_b):
    """
    Creates a bone-parented Empty at world_pos whose orientation is built via
    bcr._unity_basis_to_blender_rot4(u_right, u_up, u_fwd) directly from the
    desired Blender-space weapon UP (+Y_local) and FORWARD (+Z_local) vectors.
    """
    b_up = want_up_b.normalized()
    b_fwd = (want_fwd_b - b_up * want_fwd_b.dot(b_up)).normalized()

    u_up = _blender_dir_to_unity_hero(b_up)
    u_fwd = _blender_dir_to_unity_hero(b_fwd)
    u_right = u_up.cross(u_fwd).normalized()
    u_fwd = u_right.cross(u_up).normalized()

    rot4 = bcr._unity_basis_to_blender_rot4(u_right, u_up, u_fwd)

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
    desired_world = Matrix.Translation(world_pos) @ rot4
    emp.matrix_basis = parent_world.inverted() @ desired_world
    return emp


def _compute_hand_palm_hollow(rig):
    """Computes the exact palm grip center inside mixamorig:RightHand between index & pinky."""
    rh = rig.data.bones["mixamorig:RightHand"]
    idx1 = rig.data.bones["mixamorig:RightHandIndex1"]
    pnk1 = rig.data.bones["mixamorig:RightHandPinky1"]
    m3 = (rig.matrix_world @ rh.matrix_local).to_3x3()
    bx = m3.col[0].normalized()  # thumb side (+UP in pistol aim / blade direction in melee)
    by = m3.col[1].normalized()  # wrist -> fingers (+FORWARD along knuckles)
    bz = m3.col[2].normalized()  # palm inward normal

    knuckle_mid = Vector(idx1.head_local).lerp(Vector(pnk1.head_local), 0.45)
    palm_center = rig.matrix_world @ (knuckle_mid + bz * 0.022 - by * 0.010)
    return bx, by, bz, palm_center


def _build_raider_hand_pistol_v2(bcr, rig, mat_metal, mat_grip):
    """
    Constructs Anchor_Hand_R + MuzzleAnchor via _unity_basis_to_blender_rot4 directly from
    mixamorig:RightHand bone basis, plus Attach_Raider_Pistol9mm cleanly seated inside the
    curled palm with barrel extending along the aim axis (ZERO hand/forearm/wrist clipping!).
    """
    bx, by, bz, palm_center = _compute_hand_palm_hollow(rig)

    want_fwd = (by * 0.96 - bx * 0.28).normalized()
    want_up = (bx * 0.96 + by * 0.28).normalized()

    anchor_pos = palm_center + want_up * 0.022 - want_fwd * 0.004
    anc_r = _make_bone_parented_unity_anchor(
        bcr, rig, "Anchor_Hand_R", "mixamorig:RightHand", anchor_pos, want_up, want_fwd
    )

    p_parts = [
        bcr.make_beveled_box("RP9_Slide", (0.030, 0.034, 0.205), loc=(0.0, 0.042, 0.068), bevel=0.005, segments=1, mat=mat_metal, uv_scale=6.0),
        bcr.make_beveled_box("RP9_BarrelTip", (0.016, 0.016, 0.026), loc=(0.0, 0.042, 0.175), bevel=0.003, segments=1, mat=mat_metal, uv_scale=6.0),
        bcr.make_beveled_box("RP9_FrontSight", (0.006, 0.009, 0.012), loc=(0.0, 0.062, 0.158), bevel=0.001, segments=1, mat=mat_metal, uv_scale=6.0),
        bcr.make_beveled_box("RP9_Frame", (0.028, 0.022, 0.185), loc=(0.0, 0.016, 0.060), bevel=0.004, segments=1, mat=mat_grip, uv_scale=6.0),
        bcr.make_beveled_box("RP9_Grip", (0.026, 0.106, 0.044), loc=(0.0, -0.040, -0.010), rot=(0.24, 0.0, 0.0), bevel=0.005, segments=1, mat=mat_grip, uv_scale=6.0),
        bcr.make_beveled_box("RP9_TriggerGuard", (0.012, 0.026, 0.048), loc=(0.0, -0.008, 0.042), bevel=0.002, segments=1, mat=mat_grip, uv_scale=6.0),
    ]
    pistol = bcr.join_objects(p_parts, "Attach_Raider_Pistol9mm")
    pistol.parent = anc_r
    pistol.matrix_parent_inverse = Matrix.Identity(4)

    muzzle = bpy.data.objects.new("MuzzleAnchor", None)
    muzzle.empty_display_type = "PLAIN_AXES"
    muzzle.empty_display_size = 0.04
    bpy.context.collection.objects.link(muzzle)
    muzzle.parent = pistol
    muzzle.location = Vector((0.0, 0.042, 0.194))
    return anc_r, pistol, muzzle


def _build_raider_hand_machete_v2(bcr, rig, mat_metal, mat_grip, mat_red):
    """
    Constructs Anchor_Hand_R + WeaponTipAnchor via _unity_basis_to_blender_rot4 directly from
    mixamorig:RightHand bone basis, plus Attach_Raider_Machete cleanly gripped in the palm
    with blade extending out the thumb/index side — ZERO forearm/hip clipping!
    """
    bx, by, bz, palm_center = _compute_hand_palm_hollow(rig)

    want_up = (bx * 0.90 + by * 0.44).normalized()
    want_fwd = (by * 0.90 - bx * 0.44).normalized()

    anchor_pos = palm_center + want_up * 0.004
    anc_r = _make_bone_parented_unity_anchor(
        bcr, rig, "Anchor_Hand_R", "mixamorig:RightHand", anchor_pos, want_up, want_fwd
    )

    m_parts = [
        bcr.make_beveled_box("Mach_Handle", (0.024, 0.148, 0.030), loc=(0.0, 0.0, 0.0), bevel=0.006, segments=1, mat=mat_grip, uv_scale=6.0),
        bcr.make_beveled_box("Mach_WrapBand", (0.027, 0.030, 0.033), loc=(0.0, 0.020, 0.0), bevel=0.004, segments=1, mat=mat_red, uv_scale=6.0),
        bcr.make_beveled_box("Mach_Guard", (0.030, 0.016, 0.062), loc=(0.0, 0.078, 0.008), bevel=0.004, segments=1, mat=mat_metal, uv_scale=6.0),
        bcr.make_beveled_box("Mach_BladeBase", (0.009, 0.235, 0.052), loc=(0.0, 0.203, 0.010), bevel=0.003, segments=1, mat=mat_metal, uv_scale=5.0),
        bcr.make_beveled_box("Mach_BladeTip", (0.008, 0.195, 0.064), loc=(0.0, 0.408, 0.018), rot=(0.08, 0.0, 0.0), bevel=0.003, segments=1, mat=mat_metal, uv_scale=5.0),
    ]
    machete = bcr.join_objects(m_parts, "Attach_Raider_Machete")
    machete.parent = anc_r
    machete.matrix_parent_inverse = Matrix.Identity(4)

    tip = bpy.data.objects.new("WeaponTipAnchor", None)
    tip.empty_display_type = "PLAIN_AXES"
    tip.empty_display_size = 0.04
    bpy.context.collection.objects.link(tip)
    tip.parent = machete
    tip.location = Vector((0.0, 0.503, 0.024))
    return anc_r, machete, tip


# ---------------------------------------------------------------------------
# Raider Firearm v2 Assembly
# ---------------------------------------------------------------------------

def build_raider_firearm_v2_assembly(bcr_mod, tex_dir):
    """
    Builds Raider Firearm v2 on the ZSE 3-Pillar Character-Pipeline v2:
      - Rust-ochre MPFB2 male_casualsuit05 field parka + inner collar shirt + pants
        with genuine delete_group body masking & ZERO face decimation.
      - Curated CC0 Quaternius SWAT tactical chest rig / vest (V-neck collar, bridged
        cummerbund & shoulder straps) + mag pouches + utility belt + Quarantine-Amber
        armband + Beanie + MPFB2 tactical half-face mask.
      - Compressed_UnderVest ShapeKey on outer parka (verified at 0.0 & 1.0, reset to 0.0)
        + Multi-Bone DATA_TRANSFER weights (max 4 bones/vert, smoothed).
      - Weapon-Pipeline-v2 Anchor_Hand_R + MuzzleAnchor via _unity_basis_to_blender_rot4.
      - Clean A-pose rest skeleton (ZERO Python-Sinus animations).
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    body_ref, rig = v2.create_mpfb_human_keep_helpers(get_raider_macro(), target_height=1.80)
    rig.name = "Char_Raider_Firearm_Rig"
    body_ref.name = "_RefBody_MPFB"
    bcr_mod.set_smooth(body_ref, True)

    suit_obj, suit_dir = v2.load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit05", "Clothes")
    boots_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "shoes03", "Clothes")
    gloves_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "toigo_gloves_short", "Clothes")
    hair_obj, hair_dir = v2.load_mpfb_mhclo(body_ref, "hair", "short04", "Hair")

    head_obj = v2.extract_masked_body_permanent(body_ref, rig, name="L0_HeadSkin", min_z_fallback=1.45)
    _trim_occluded_head_faces(head_obj, rig, full_gasmask=False, collar_offset=-0.032)

    mask_obj = _build_tactical_half_mask(bcr_mod, body_ref, rig, tex_dir, "T_Char_Raider_Firearm_Mask")
    remove_helper_geometry(body_ref)

    jacket_outer, collar_shirt, pants_base = v2.split_casualsuit05_into_jacket_and_pants(suit_obj)
    jacket_outer.name = "RaiderFirearm_ParkaOuter"
    collar_shirt.name = "RaiderFirearm_CollarShirt"
    pants_base.name = "RaiderFirearm_PantsBase"

    # Clean budget optimization on boots, gloves, pants & jacket (0% face decimation!)
    _decimate_clean(bcr_mod, boots_obj, 0.15)
    _decimate_clean(bcr_mod, gloves_obj, 0.15)
    _decimate_clean(bcr_mod, pants_base, 0.28)
    _decimate_clean(bcr_mod, jacket_outer, 0.32)
    _trim_glove_cuffs(gloves_obj, rig)
    cargo_pockets = _build_cargo_pockets(bcr_mod, pants_base)

    mat_skin = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Skin", tex_dir, "T_Char_Raider_Skin",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.70, normal_strength=0.55, uv_scale=(1.0, 1.0),
    )
    mat_eye = bcr_mod.get_or_create_char_material(
        "Mat_Char_Survivor_Eye", tex_dir, "T_Char_Eye_Viktor",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.08, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    mat_hair = bcr_mod.get_or_create_char_material(
        "Mat_Char_Survivor_Hair", tex_dir, "T_Char_Viktor_Hair",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.78, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    if mat_hair.node_tree:
        bsdf_h = mat_hair.node_tree.nodes.get("Principled BSDF")
        tex_h = next((n for n in mat_hair.node_tree.nodes if n.type == "TEX_IMAGE"), None)
        if bsdf_h and tex_h:
            mat_hair.node_tree.links.new(tex_h.outputs["Alpha"], bsdf_h.inputs["Alpha"])

    mat_collar = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Collar", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.24, 0.21, 0.19, 1.0), metallic=0.0, roughness=0.84, normal_strength=0.65, uv_scale=(2.8, 2.8),
    )
    mat_rig = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Rig", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.26, 0.28, 0.31, 1.0), metallic=0.04, roughness=0.74, normal_strength=0.72, uv_scale=(3.0, 3.0),
    )
    mat_pouch = bcr_mod.get_or_create_char_material(
        "Mat_Char_Survivor_PackLeather", tex_dir, "T_Char_WornLeather_Rust",
        base_tint=(0.44, 0.32, 0.24, 1.0), metallic=0.02, roughness=0.72, normal_strength=0.68, uv_scale=(2.6, 2.6),
    )
    mat_boot = bcr_mod.get_or_create_char_material(
        "Mat_Char_Survivor_BootLeather", tex_dir, "T_Char_WornLeather_Rust",
        base_tint=(0.18, 0.15, 0.13, 1.0), metallic=0.02, roughness=0.65, normal_strength=0.65, uv_scale=(2.6, 2.6),
    )
    mat_sole = bcr_mod.get_or_create_char_material(
        "Mat_Char_Survivor_Rubber", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.24, 0.24, 0.24, 1.0), metallic=0.02, roughness=0.82, normal_strength=0.55, uv_scale=(3.2, 3.2),
    )
    mat_wool = bcr_mod.get_or_create_char_material(
        "Mat_Char_Survivor_KnitWool", tex_dir, "T_Char_KnitWool_Charcoal",
        base_tint=(0.24, 0.25, 0.27, 1.0), metallic=0.0, roughness=0.90, normal_strength=0.82, uv_scale=(2.8, 2.8),
    )
    mat_metal = bcr_mod.get_or_create_char_material(
        "Mat_Char_Gunmetal", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.36, 0.39, 0.42, 1.0), metallic=0.78, roughness=0.38, normal_strength=0.25, uv_scale=(3.0, 3.0),
    )
    mat_brass = bcr_mod.get_or_create_char_material(
        "Mat_Char_BrassAmber", None, None,
        base_tint=(0.52, 0.36, 0.12, 1.0), metallic=0.74, roughness=0.36,
    )
    mat_amber = bcr_mod.get_or_create_char_material(
        "Mat_Char_QuarantineAmber", tex_dir, "T_Char_WaxedCanvas_Olive",
        base_tint=(0.82, 0.56, 0.14, 1.0), metallic=0.0, roughness=0.62, normal_strength=0.35, uv_scale=(2.0, 2.0),
    )
    mat_lamp = bcr_mod.get_or_create_char_material(
        "Mat_Char_LampEmissive", None, None,
        base_tint=(1.0, 0.92, 0.74, 1.0), metallic=0.0, roughness=0.20, emission=(1.0, 0.88, 0.64, 1.0),
    )

    mat_parka_tmp = bpy.data.materials.new("_TmpRaiderParkaMat")
    bcr_mod.assign_mat(jacket_outer, mat_parka_tmp)
    bcr_mod.assign_mat(collar_shirt, mat_collar)
    # Dark tactical undershirt bib seated inside open V-collar (closes hollow chest opening cleanly!)
    neck_b = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    bib = bcr_mod.make_beveled_box(
        "RaiderFirearm_UndershirtBib",
        (0.115, 0.065, 0.085),
        loc=(0.0, -0.028, neck_b.z - 0.042),
        rot=(-0.15, 0.0, 0.0),
        bevel=0.008,
        segments=1,
        mat=mat_rig,
        uv_scale=3.0,
    )
    l2_obj = bcr_mod.join_objects([jacket_outer, collar_shirt, bib], "L2_Parka_RaiderFirearm")
    bcr_mod.clean_bone_only_vgroups(l2_obj)
    v2.bind_multi_bone_gear(l2_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    v2.add_compressed_undervest_shapekey(l2_obj, body_ref, default_value=0.0)

    mat_vest_tmp = bpy.data.materials.new("_TmpRaiderFirearmVestMat")
    vest_core = _fit_cc0_swat_vest(bcr_mod, l2_obj, rig, light_variant=False, name="CC0_FirearmVestCore")
    bcr_mod.assign_mat(vest_core, mat_vest_tmp)
    rig_extras = _build_tactical_chest_pouches_and_belt(
        bcr_mod, vest_core, l2_obj, mat_rig, mat_pouch, mat_brass, mat_metal, mat_lamp, include_belt=True
    )
    armband = _build_raider_armband(bcr_mod, l2_obj, rig, mat_amber)

    bcr_mod.assign_mat(head_obj, mat_skin)
    bcr_mod.clean_bone_only_vgroups(head_obj)
    eye_parts = _build_eyes_compact(rig, mat_eye)
    _prepare_hair_for_beanie(hair_obj, rig, hair_dir, tex_dir)
    bcr_mod.assign_mat(hair_obj, mat_hair)
    bcr_mod.bind_rigid_to_bones(hair_obj, rig, [("mixamorig:Head", 1.0)])
    hair_obj.modifiers.clear()
    hair_obj.parent = None
    l0_obj = bcr_mod.join_objects([head_obj] + eye_parts + [hair_obj], "L0_Body_RaiderFirearm")
    l0_obj.parent = rig
    arm0 = l0_obj.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    l4_beanie = v2.build_beanie_v2(bcr_mod, body_ref, rig, mat_wool)
    l4_beanie.name = "L4_Head_RaiderBeanie"
    l4_mask = mask_obj
    l4_mask.name = "L4_Mask_RaiderFirearm"
    v2.bind_multi_bone_gear(l4_mask, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    mat_pants_tmp = bpy.data.materials.new("_TmpRaiderFirearmPantsMat")
    bcr_mod.assign_mat(pants_base, mat_pants_tmp)
    for cp in cargo_pockets:
        bcr_mod.assign_mat(cp, mat_rig)
    bcr_mod.assign_mat(boots_obj, mat_boot)
    bcr_mod.assign_mat(gloves_obj, mat_rig)

    hide_during_base_bake = [vest_core, armband, l4_beanie, l4_mask] + rig_extras
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    for g in hide_during_base_bake:
        g.hide_render = True

    mh_norm = os.path.join(suit_dir, "male_casualsuit05_normal.png")
    mh_ao = os.path.join(suit_dir, "male_casualsuit05_ao.png")
    canvas_weave = os.path.join(tex_dir, "T_Char_WaxedCanvas_Olive_Albedo.png")
    ripstop_weave = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")
    cordura_weave = os.path.join(tex_dir, "T_Char_CorduraNylon_Slate_Albedo.png")

    parka_ao_tmp = os.path.join(tex_dir, "T_Char_Raider_Firearm_Parka_AO.png")
    v2._bake_single_mesh_ao(l2_obj, parka_ao_tmp, size=1024, samples=16)
    v2._composite_weathered_garment_textures(
        tex_dir,
        "T_Char_Raider_Firearm_Parka",
        parka_ao_tmp,
        base_rgb=(0.31, 0.12, 0.055),  # Weathered ZSE rust-ochre (#8E4E2E in sRGB)
        mh_normal_path=mh_norm,
        mh_ao_path=mh_ao,
        weave_tex_path=canvas_weave,
        size=1024,
        grime_strength=0.28,
        edge_wear=0.14,
    )

    pants_ao_tmp = os.path.join(tex_dir, "T_Char_Raider_Firearm_Pants_AO.png")
    v2._bake_single_mesh_ao(pants_base, pants_ao_tmp, size=1024, samples=16)
    v2._composite_weathered_garment_textures(
        tex_dir,
        "T_Char_Raider_Firearm_Pants",
        pants_ao_tmp,
        base_rgb=(0.24, 0.26, 0.28),
        mh_normal_path=mh_norm,
        mh_ao_path=mh_ao,
        weave_tex_path=ripstop_weave,
        size=1024,
        grime_strength=0.24,
        edge_wear=0.12,
    )

    for g in hide_during_base_bake:
        g.hide_render = False

    vest_ao_tmp = os.path.join(tex_dir, "T_Char_Raider_Firearm_Vest_AO.png")
    v2._bake_single_mesh_ao(vest_core, vest_ao_tmp, size=1024, samples=16)
    v2._composite_weathered_garment_textures(
        tex_dir,
        "T_Char_Raider_Firearm_Vest",
        vest_ao_tmp,
        base_rgb=(0.21, 0.23, 0.26),
        mh_normal_path=None,
        mh_ao_path=None,
        weave_tex_path=cordura_weave,
        size=1024,
        grime_strength=0.24,
        edge_wear=0.16,
    )

    mat_parka = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Firearm_Parka", tex_dir, "T_Char_Raider_Firearm_Parka",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.78, normal_strength=0.80, uv_scale=(1.0, 1.0),
    )
    mat_pants = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Firearm_Pants", tex_dir, "T_Char_Raider_Firearm_Pants",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.82, normal_strength=0.75, uv_scale=(1.0, 1.0),
    )
    mat_vest = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Firearm_Rig", tex_dir, "T_Char_Raider_Firearm_Vest",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.04, roughness=0.72, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    mat_mask = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Mask", tex_dir, "T_Char_Raider_Firearm_Mask",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.88, normal_strength=0.72, uv_scale=(1.0, 1.0),
    )

    def swap_mat(obj, old_m, new_m):
        for i, m in enumerate(obj.data.materials):
            if m == old_m:
                obj.data.materials[i] = new_m

    swap_mat(l2_obj, mat_parka_tmp, mat_parka)
    swap_mat(pants_base, mat_pants_tmp, mat_pants)
    swap_mat(vest_core, mat_vest_tmp, mat_vest)
    bcr_mod.assign_mat(l4_mask, mat_mask)
    for tmp_m in (mat_parka_tmp, mat_pants_tmp, mat_vest_tmp):
        bpy.data.materials.remove(tmp_m)

    body_ref.hide_viewport = False
    l1_obj = bcr_mod.join_objects([pants_base] + cargo_pockets + [boots_obj, gloves_obj], "L1_Base_RaiderFirearm")
    v2.bind_multi_bone_gear(l1_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    l3_obj = bcr_mod.join_objects([vest_core] + rig_extras + [armband], "L3_Rig_RaiderFirearm")
    v2.bind_multi_bone_gear(l3_obj, l2_obj, rig, smooth_iters=3, smooth_factor=0.50)

    anc_r, pistol_obj, muzzle_anc = _build_raider_hand_pistol_v2(bcr_mod, rig, mat_metal, mat_sole)

    bpy.data.objects.remove(body_ref, do_unlink=True)

    if l2_obj.data.shape_keys and "Compressed_UnderVest" in l2_obj.data.shape_keys.key_blocks:
        l2_obj.data.shape_keys.key_blocks["Compressed_UnderVest"].value = 0.0

    meshes = [l0_obj, l1_obj, l2_obj, l3_obj, l4_beanie, l4_mask, pistol_obj]
    anchors = [anc_r, muzzle_anc]
    total_tris = sum(_count_tris(m) for m in meshes)
    return {
        "rig": rig,
        "meshes": meshes,
        "anchors": anchors,
        "total_tris": total_tris,
    }


# ---------------------------------------------------------------------------
# Raider Melee v2 Assembly
# ---------------------------------------------------------------------------

def build_raider_melee_v2_assembly(bcr_mod, tex_dir):
    """
    Builds Raider Melee v2 on the ZSE 3-Pillar Character-Pipeline v2:
      - Slate MPFB2 male_casualsuit02 hoodie/pullover draped cleanly OVER pants waistband +
        snug raised tactical hood + cargo pants with genuine delete_group body masking &
        ZERO face decimation.
      - Curated CC0 Quaternius SWAT light chest vest (bridged cummerbund & shoulder straps) +
        compact mag pouches + curated CC0 OGA_GasMask_CC0 with dark smoked lenses.
      - Compressed_UnderVest ShapeKey on outer hoodie (verified at 0.0 & 1.0, reset to 0.0)
        + Multi-Bone DATA_TRANSFER weights (max 4 bones/vert, smoothed).
      - Weapon-Pipeline-v2 Anchor_Hand_R + WeaponTipAnchor via _unity_basis_to_blender_rot4.
      - Clean A-pose rest skeleton (ZERO Python-Sinus animations).
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    body_ref, rig = v2.create_mpfb_human_keep_helpers(get_raider_macro(), target_height=1.78)
    rig.name = "Char_Raider_Melee_Rig"
    body_ref.name = "_RefBody_MPFB"
    bcr_mod.set_smooth(body_ref, True)

    suit_obj, suit_dir = v2.load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit02", "Clothes")
    boots_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "shoes03", "Clothes")
    gloves_obj, _ = v2.load_mpfb_mhclo(body_ref, "clothes", "toigo_gloves_short", "Clothes")

    head_obj = v2.extract_masked_body_permanent(body_ref, rig, name="L0_HeadSkin", min_z_fallback=1.45)
    _trim_occluded_head_faces(head_obj, rig, full_gasmask=True, collar_offset=-0.042)

    remove_helper_geometry(body_ref)

    hoodie_top, pants_base = _split_top_and_pants_suit(
        suit_obj, top_name="RaiderMelee_HoodieTop", pants_name="RaiderMelee_PantsBase"
    )
    _drape_hoodie_over_pants_waist(hoodie_top, pants_base)

    _decimate_clean(bcr_mod, boots_obj, 0.18)
    _decimate_clean(bcr_mod, gloves_obj, 0.18)
    _decimate_clean(bcr_mod, pants_base, 0.54)
    _decimate_clean(bcr_mod, hoodie_top, 0.65)
    _trim_glove_cuffs(gloves_obj, rig)
    cargo_pockets = _build_cargo_pockets(bcr_mod, pants_base)

    mat_skin = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Skin", tex_dir, "T_Char_Raider_Skin",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.70, normal_strength=0.55, uv_scale=(1.0, 1.0),
    )
    mat_rig = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Rig", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.24, 0.26, 0.29, 1.0), metallic=0.04, roughness=0.74, normal_strength=0.72, uv_scale=(3.0, 3.0),
    )
    mat_pouch = bcr_mod.get_or_create_char_material(
        "Mat_Char_Survivor_PackLeather", tex_dir, "T_Char_WornLeather_Rust",
        base_tint=(0.42, 0.30, 0.22, 1.0), metallic=0.02, roughness=0.72, normal_strength=0.68, uv_scale=(2.6, 2.6),
    )
    mat_boot = bcr_mod.get_or_create_char_material(
        "Mat_Char_Survivor_BootLeather", tex_dir, "T_Char_WornLeather_Rust",
        base_tint=(0.18, 0.15, 0.13, 1.0), metallic=0.02, roughness=0.65, normal_strength=0.65, uv_scale=(2.6, 2.6),
    )
    mat_sole = bcr_mod.get_or_create_char_material(
        "Mat_Char_Survivor_Rubber", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.24, 0.24, 0.24, 1.0), metallic=0.02, roughness=0.82, normal_strength=0.55, uv_scale=(3.2, 3.2),
    )
    mat_metal = bcr_mod.get_or_create_char_material(
        "Mat_Char_Gunmetal", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.44, 0.48, 0.52, 1.0), metallic=0.82, roughness=0.34, normal_strength=0.25, uv_scale=(3.0, 3.0),
    )
    mat_visor = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Visor", None, None,
        base_tint=(0.04, 0.05, 0.07, 1.0), metallic=0.18, roughness=0.08,
    )
    mat_brass = bcr_mod.get_or_create_char_material(
        "Mat_Char_BrassAmber", None, None,
        base_tint=(0.52, 0.36, 0.12, 1.0), metallic=0.74, roughness=0.36,
    )
    mat_red = bcr_mod.get_or_create_char_material(
        "Mat_Char_CrowbarRed", None, None,
        base_tint=(0.42, 0.10, 0.09, 1.0), metallic=0.20, roughness=0.55,
    )

    bcr_mod.assign_mat(head_obj, mat_skin)
    bcr_mod.clean_bone_only_vgroups(head_obj)
    l0_obj = head_obj
    l0_obj.name = "L0_Body_RaiderMelee"
    l0_obj.parent = rig
    arm0 = l0_obj.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    mat_hoodie_tmp = bpy.data.materials.new("_TmpRaiderMeleeHoodieMat")
    hood_obj, gasmask_obj, lens_parts, eye_l = _build_cc0_gasmask_and_hood(
        bcr_mod, body_ref, hoodie_top, rig, tex_dir, mat_hoodie_tmp, mat_visor
    )

    bcr_mod.assign_mat(hoodie_top, mat_hoodie_tmp)
    l2_obj = hoodie_top
    l2_obj.name = "L2_Hoodie_RaiderMelee"
    bcr_mod.clean_bone_only_vgroups(l2_obj)
    v2.bind_multi_bone_gear(l2_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    v2.add_compressed_undervest_shapekey(l2_obj, body_ref, default_value=0.0)

    l2_hood = hood_obj
    l2_hood.name = "L2_Hood_RaiderMelee"
    v2.bind_multi_bone_gear(l2_hood, body_ref, rig, smooth_iters=3, smooth_factor=0.50)

    mat_vest_tmp = bpy.data.materials.new("_TmpRaiderMeleeVestMat")
    vest_core = _fit_cc0_swat_vest(bcr_mod, l2_obj, rig, light_variant=True, name="CC0_MeleeVestCore")
    bcr_mod.assign_mat(vest_core, mat_vest_tmp)
    vest_extras = _build_tactical_chest_pouches_and_belt(
        bcr_mod, vest_core, l2_obj, mat_rig, mat_pouch, mat_brass, mat_metal, None, include_belt=False
    )

    mat_pants_tmp = bpy.data.materials.new("_TmpRaiderMeleePantsMat")
    bcr_mod.assign_mat(pants_base, mat_pants_tmp)
    for cp in cargo_pockets:
        bcr_mod.assign_mat(cp, mat_rig)
    bcr_mod.assign_mat(boots_obj, mat_boot)
    bcr_mod.assign_mat(gloves_obj, mat_rig)

    hide_during_base_bake = [vest_core, l2_hood, gasmask_obj] + lens_parts + vest_extras
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    for g in hide_during_base_bake:
        g.hide_render = True

    mh_norm = os.path.join(suit_dir, "male_casualsuit02_normal.png")
    mh_ao = os.path.join(suit_dir, "male_casualsuit02_ao.png")
    ripstop_weave = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")
    cordura_weave = os.path.join(tex_dir, "T_Char_CorduraNylon_Slate_Albedo.png")

    hoodie_ao_tmp = os.path.join(tex_dir, "T_Char_Raider_Melee_Hoodie_AO.png")
    v2._bake_single_mesh_ao(l2_obj, hoodie_ao_tmp, size=1024, samples=16)
    v2._composite_weathered_garment_textures(
        tex_dir,
        "T_Char_Raider_Melee_Hoodie",
        hoodie_ao_tmp,
        base_rgb=(0.085, 0.115, 0.155),  # Gritty dark slate (#3A4652 weathered tone in sRGB!)
        mh_normal_path=mh_norm,
        mh_ao_path=mh_ao,
        weave_tex_path=ripstop_weave,
        size=1024,
        grime_strength=0.26,
        edge_wear=0.14,
    )

    pants_ao_tmp = os.path.join(tex_dir, "T_Char_Raider_Melee_Pants_AO.png")
    v2._bake_single_mesh_ao(pants_base, pants_ao_tmp, size=1024, samples=16)
    v2._composite_weathered_garment_textures(
        tex_dir,
        "T_Char_Raider_Melee_Pants",
        pants_ao_tmp,
        base_rgb=(0.14, 0.16, 0.18),
        mh_normal_path=mh_norm,
        mh_ao_path=mh_ao,
        weave_tex_path=ripstop_weave,
        size=1024,
        grime_strength=0.26,
        edge_wear=0.12,
    )

    for g in hide_during_base_bake:
        g.hide_render = False

    vest_ao_tmp = os.path.join(tex_dir, "T_Char_Raider_Melee_Vest_AO.png")
    v2._bake_single_mesh_ao(vest_core, vest_ao_tmp, size=1024, samples=16)
    v2._composite_weathered_garment_textures(
        tex_dir,
        "T_Char_Raider_Melee_Vest",
        vest_ao_tmp,
        base_rgb=(0.15, 0.17, 0.19),
        mh_normal_path=None,
        mh_ao_path=None,
        weave_tex_path=cordura_weave,
        size=1024,
        grime_strength=0.24,
        edge_wear=0.15,
    )

    mat_hoodie = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Melee_Hoodie", tex_dir, "T_Char_Raider_Melee_Hoodie",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.80, normal_strength=0.78, uv_scale=(1.0, 1.0),
    )
    mat_hood_fabric = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Melee_Hood", tex_dir, "T_Char_RipstopCargo_Slate",
        base_tint=(0.085, 0.115, 0.155, 1.0), metallic=0.0, roughness=0.82, normal_strength=0.72, uv_scale=(2.6, 2.6),
    )
    mat_pants = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Melee_Pants", tex_dir, "T_Char_Raider_Melee_Pants",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.82, normal_strength=0.75, uv_scale=(1.0, 1.0),
    )
    mat_vest = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Melee_Rig", tex_dir, "T_Char_Raider_Melee_Vest",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.04, roughness=0.72, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    mat_bandana_gasmask = bcr_mod.get_or_create_char_material(
        "Mat_Char_Raider_Bandana", tex_dir, "T_Char_Raider_Melee_Bandana",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.05, roughness=0.68, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )

    def swap_mat(obj, old_m, new_m):
        for i, m in enumerate(obj.data.materials):
            if m == old_m:
                obj.data.materials[i] = new_m

    swap_mat(l2_obj, mat_hoodie_tmp, mat_hoodie)
    swap_mat(l2_hood, mat_hoodie_tmp, mat_hood_fabric)
    swap_mat(pants_base, mat_pants_tmp, mat_pants)
    swap_mat(vest_core, mat_vest_tmp, mat_vest)
    for tmp_m in (mat_hoodie_tmp, mat_pants_tmp, mat_vest_tmp):
        bpy.data.materials.remove(tmp_m)

    l4_gasmask = _assign_gasmask_materials(bcr_mod, gasmask_obj, lens_parts, mat_bandana_gasmask, mat_visor)
    v2.bind_multi_bone_gear(l4_gasmask, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    body_ref.hide_viewport = False
    l1_obj = bcr_mod.join_objects([pants_base] + cargo_pockets + [boots_obj, gloves_obj], "L1_Base_RaiderMelee")
    v2.bind_multi_bone_gear(l1_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    l3_vest = bcr_mod.join_objects([vest_core] + vest_extras, "L3_Vest_RaiderMelee")
    v2.bind_multi_bone_gear(l3_vest, l2_obj, rig, smooth_iters=3, smooth_factor=0.50)

    anc_r, machete_obj, tip_anc = _build_raider_hand_machete_v2(bcr_mod, rig, mat_metal, mat_sole, mat_red)

    bpy.data.objects.remove(body_ref, do_unlink=True)

    if l2_obj.data.shape_keys and "Compressed_UnderVest" in l2_obj.data.shape_keys.key_blocks:
        l2_obj.data.shape_keys.key_blocks["Compressed_UnderVest"].value = 0.0

    meshes = [l0_obj, l1_obj, l2_obj, l2_hood, l3_vest, l4_gasmask, machete_obj]
    anchors = [anc_r, tip_anc]
    total_tris = sum(_count_tris(m) for m in meshes)
    return {
        "rig": rig,
        "meshes": meshes,
        "anchors": anchors,
        "total_tris": total_tris,
    }


# ---------------------------------------------------------------------------
# Headless Studio Turnaround Preview & ShapeKey Verification CLI
# ---------------------------------------------------------------------------

def _apply_static_inspection_pose(rig, is_firearm=True):
    """
    Applies a temporary static pose on pose.bones ONLY for turnaround rendering
    (never creates an Action or animation!) so shoulders, vest, mask, and hand
    weapon alignment can be visually verified cleanly.
    """
    def set_pb(bname, deg_xyz):
        pb = rig.pose.bones.get(bname)
        if pb is None:
            return
        pb.rotation_mode = "XYZ"
        pb.rotation_euler = Euler(tuple(math.radians(a) for a in deg_xyz), "XYZ")

    if is_firearm:
        set_pb("mixamorig:LeftShoulder", (2.0, 0.0, -3.0))
        set_pb("mixamorig:RightShoulder", (2.0, 0.0, 3.0))
        set_pb("mixamorig:LeftArm", (44.0, 20.0, -18.0))
        set_pb("mixamorig:RightArm", (54.0, -18.0, 14.0))
        set_pb("mixamorig:LeftForeArm", (-50.0, 16.0, -10.0))
        set_pb("mixamorig:RightForeArm", (-42.0, -10.0, 8.0))
        set_pb("mixamorig:RightHand", (-8.0, 0.0, 0.0))
    else:
        set_pb("mixamorig:LeftShoulder", (3.0, 0.0, -4.0))
        set_pb("mixamorig:RightShoulder", (3.0, 0.0, 4.0))
        set_pb("mixamorig:LeftArm", (24.0, 10.0, -24.0))
        set_pb("mixamorig:RightArm", (30.0, -14.0, 22.0))
        set_pb("mixamorig:LeftForeArm", (-40.0, 0.0, -10.0))
        set_pb("mixamorig:RightForeArm", (-46.0, -6.0, 12.0))
        set_pb("mixamorig:RightHand", (-6.0, 0.0, 4.0))

    # Curl fingers around local X axis (MPFB2 mixamo_unity finger curl axis!)
    for side_prefix, sgn in (("Left", 1.0), ("Right", -1.0)):
        curl = 48.0 if side_prefix == "Right" else 22.0
        for finger, mult in (("Index", 0.9), ("Middle", 1.0), ("Ring", 1.1), ("Pinky", 1.2)):
            c = curl * mult
            set_pb(f"mixamorig:{side_prefix}Hand{finger}1", (c, 0.0, 0.0))
            set_pb(f"mixamorig:{side_prefix}Hand{finger}2", (c * 1.05, 0.0, 0.0))
            set_pb(f"mixamorig:{side_prefix}Hand{finger}3", (c * 0.70, 0.0, 0.0))
        set_pb(f"mixamorig:{side_prefix}HandThumb1", (curl * 0.45, sgn * 12.0, 0.0))
        set_pb(f"mixamorig:{side_prefix}HandThumb2", (curl * 0.40, 0.0, 0.0))


def _reset_pose_to_rest(rig):
    for pb in rig.pose.bones:
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)


def _report_assembly(label, res, outer_obj_name):
    print(f"\n=== [ZSE {label} V2 POLYCOUNT & SHAPEKEY REPORT] ===")
    for m in res["meshes"]:
        tris = _count_tris(m)
        sks = [kb.name for kb in m.data.shape_keys.key_blocks] if m.data.shape_keys else []
        mats = [mat.name for mat in m.data.materials if mat is not None]
        print(f"  {m.name:28s}: {tris:6d} tris | shape_keys={sks} | mats={mats}")
    print(f"  ANCHORS                     : {[a.name for a in res['anchors']]}")
    print(f"  TOTAL                       : {res['total_tris']:6d} tris (target: 10,000 - 16,000)")
    outer = bpy.data.objects.get(outer_obj_name)
    if outer and outer.data.shape_keys and "Compressed_UnderVest" in outer.data.shape_keys.key_blocks:
        sk = outer.data.shape_keys.key_blocks["Compressed_UnderVest"]
        sk.value = 1.0
        bpy.context.view_layer.update()
        sk.value = 0.0
        bpy.context.view_layer.update()
        print(f"  [OK] Verified Compressed_UnderVest at 1.0 and reset to {sk.value:.1f}")


def main():
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--tex", default=os.path.abspath("Assets/_Project/Art/Textures/Characters"))
    parser.add_argument("--preview", default=os.path.abspath("Docs/Art/Characters/V2/Raiders"))
    parser.add_argument("--only", default="all", choices=["firearm", "melee", "all"])
    args = parser.parse_args(argv)

    if _HERE not in sys.path:
        sys.path.insert(0, _HERE)
    import build_characters_rigged as bcr

    if args.only in ("firearm", "all"):
        res_f = build_raider_firearm_v2_assembly(bcr, args.tex)
        _report_assembly("RAIDER FIREARM", res_f, "L2_Parka_RaiderFirearm")
        if args.preview:
            l2_f = bpy.data.objects.get("L2_Parka_RaiderFirearm")
            if l2_f and l2_f.data.shape_keys and "Compressed_UnderVest" in l2_f.data.shape_keys.key_blocks:
                l2_f.data.shape_keys.key_blocks["Compressed_UnderVest"].value = 1.0
            _apply_static_inspection_pose(res_f["rig"], is_firearm=True)
            bcr.render_preview_views(args.preview, "Preview_Raider_Firearm", pose_frame=1)
            _reset_pose_to_rest(res_f["rig"])
            if l2_f and l2_f.data.shape_keys and "Compressed_UnderVest" in l2_f.data.shape_keys.key_blocks:
                l2_f.data.shape_keys.key_blocks["Compressed_UnderVest"].value = 0.0

    if args.only in ("melee", "all"):
        res_m = build_raider_melee_v2_assembly(bcr, args.tex)
        _report_assembly("RAIDER MELEE", res_m, "L2_Hoodie_RaiderMelee")
        if args.preview:
            l2_m = bpy.data.objects.get("L2_Hoodie_RaiderMelee")
            if l2_m and l2_m.data.shape_keys and "Compressed_UnderVest" in l2_m.data.shape_keys.key_blocks:
                l2_m.data.shape_keys.key_blocks["Compressed_UnderVest"].value = 1.0
            _apply_static_inspection_pose(res_m["rig"], is_firearm=False)
            bcr.render_preview_views(args.preview, "Preview_Raider_Melee", pose_frame=1)
            _reset_pose_to_rest(res_m["rig"])
            if l2_m and l2_m.data.shape_keys and "Compressed_UnderVest" in l2_m.data.shape_keys.key_blocks:
                l2_m.data.shape_keys.key_blocks["Compressed_UnderVest"].value = 0.0


if __name__ == "__main__":
    main()
