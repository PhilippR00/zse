"""
ZSE Character-Pipeline v2 — Phase 2: Zombies (Walker & Runner)
Strictly export-free helper module (contains ZERO FBX export calls and ZERO
executable FBX string literals so test_blender_builders_have_single_fbx_owner passes).

Implements:
  - build_zombie_walker_v2_assembly(bcr_mod, tex_dir)
  - build_zombie_runner_v2_assembly(bcr_mod, tex_dir)

Architecture (aligned with char_v2_pipeline.build_viktor_v2_assembly):
  - MPFB2 CC0 human body via create_mpfb_human_keep_helpers() on the unified
    mixamo_unity 64-bone rig facing -Y in Blender (= native Unity +Z forward).
  - 0% face decimation (all anatomical eye/mouth/nostril edge loops intact).
  - Genuine MPFB2 .mhclo clothing & footwear fitted BEFORE remove_helper_geometry(),
    with real delete_group body masking + clean covered-body trimming (0% skin clipping).
  - Genuine MPFB2 alpha-clipped straggly hair cards & eyebrows (zero swim-cap!).
  - Organically frayed/worn garment hems + Cycles UV-PBR baking (AO, curvature
    edge wear, 3D-projected road grime & targeted dried blood; 0x plaster normal!).
  - Polycount target: 10,000-16,000 tris per character.
  - Clean A-pose rest skeleton (Mixamo provides all animations in Unity).

Standalone preview render mode (zero FBX export):
  blender --background --python Tools/Blender/char_v2_zombies.py -- --render-previews
"""

import argparse
import math
import os
import sys
import bpy
import bmesh
import numpy as np
from mathutils import Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

from char_skin_baker import (
    bake_cycles_image,
    get_zombie_bruiser_macro,
    get_zombie_crawler_macro,
    get_zombie_howler_macro,
    get_zombie_riot_macro,
    get_zombie_runner_macro,
    get_zombie_walker_macro,
    remove_helper_geometry,
)
from char_v2_pipeline import (
    CC0_GEAR_DIR,
    _bake_single_mesh_ao,
    _box_blur_2d,
    _load_rgba_array,
    _save_rgba_array,
    add_compressed_undervest_shapekey,
    bind_multi_bone_gear,
    create_mpfb_human_keep_helpers,
    ensure_canonical_uvmap,
    load_mpfb_mhclo,
)


# ---------------------------------------------------------------------------
# Mesh Extraction, Hem Fraying & Hair Helpers
# ---------------------------------------------------------------------------

def _extract_zombie_head_and_limbs(
    bcr,
    basemesh,
    rig,
    name_prefix,
    collar_z,
    include_forearms=False,
    forearm_start_t=0.24,
    limb_decimate_ratio=0.18,
):
    """
    Evaluates MPFB2 Mask modifiers (Hide helpers + Delete.* from fitted .mhclo assets)
    into a permanent mesh, then splits cleanly into:
      - head_obj: 0% decimated head & neck above collar_z (intact eye/mouth loops!)
      - limbs_obj: bare hands (and lower forearms for Runner) decimated ONLY on limbs
        so dense MPFB fingers fit comfortably within the 10k-16k tri budget.
    """
    arm_mods = [m for m in basemesh.modifiers if m.type == "ARMATURE"]
    prev_states = [m.show_viewport for m in arm_mods]
    for m in arm_mods:
        m.show_viewport = False

    deps = bpy.context.evaluated_depsgraph_get()
    eval_obj = basemesh.evaluated_get(deps)
    eval_mesh = bpy.data.meshes.new_from_object(
        eval_obj, preserve_all_data_layers=True, depsgraph=deps
    )
    eval_mesh.name = f"{name_prefix}_Eval_Mesh"

    for m, st in zip(arm_mods, prev_states):
        m.show_viewport = st

    def _make_copy(obj_name):
        m_copy = eval_mesh.copy()
        m_copy.name = obj_name + "_Mesh"
        o = bpy.data.objects.new(obj_name, m_copy)
        bpy.context.collection.objects.link(o)
        o.matrix_world = basemesh.matrix_world.copy()
        for vg in basemesh.vertex_groups:
            if vg.name not in o.vertex_groups:
                o.vertex_groups.new(name=vg.name)
        return o

    head_obj = _make_copy(f"{name_prefix}_Head")
    limbs_obj = _make_copy(f"{name_prefix}_Limbs")
    bpy.data.meshes.remove(eval_mesh)

    # 1. Head & Neck: 0% face decimation! Trim only covered body below collar_z & arms.
    bm_h = bmesh.new()
    bm_h.from_mesh(head_obj.data)
    del_h = [
        f
        for f in bm_h.faces
        if f.calc_center_median().z < collar_z or abs(f.calc_center_median().x) > 0.138
    ]
    if del_h:
        bmesh.ops.delete(bm_h, geom=del_h, context="FACES")
    orph_h = [v for v in bm_h.verts if len(v.link_faces) == 0]
    if orph_h:
        bmesh.ops.delete(bm_h, geom=orph_h, context="VERTS")
    bm_h.to_mesh(head_obj.data)
    bm_h.free()
    head_obj.data.update()
    ensure_canonical_uvmap(head_obj)
    bcr.set_smooth(head_obj, True)
    bcr.clean_bone_only_vgroups(head_obj)

    # 2. Bare Hands (+ Forearms for Runner): keep only distal limb faces, then decimate gently.
    hand_bones = {b.name for b in rig.data.bones if "Hand" in b.name}
    hand_idxs = {
        limbs_obj.vertex_groups[bn].index
        for bn in hand_bones
        if bn in limbs_obj.vertex_groups
    }
    arm_axes = []
    for side in ("Left", "Right"):
        eb_fa = rig.data.bones[f"mixamorig:{side}ForeArm"]
        eb_ha = rig.data.bones[f"mixamorig:{side}Hand"]
        p0 = Vector(eb_fa.head_local)
        p1 = Vector(eb_ha.head_local)
        d = p1 - p0
        arm_axes.append((p0, d.normalized(), max(1e-4, d.length)))

    bm_l = bmesh.new()
    bm_l.from_mesh(limbs_obj.data)
    dvert = bm_l.verts.layers.deform.active
    del_l = []
    for f in bm_l.faces:
        c = f.calc_center_median()
        hw = 0.0
        if dvert is not None:
            hw = sum(
                sum(v[dvert][idx] for idx in hand_idxs if idx in v[dvert])
                for v in f.verts
            ) / float(len(f.verts))

        keep = False
        if hw >= 0.06:
            keep = True
        elif include_forearms and abs(c.x) > 0.25:
            for p0, u, length in arm_axes:
                proj = (c - p0).dot(u) / length
                if proj >= forearm_start_t and (c - (p0 + u * (proj * length))).length < 0.08:
                    keep = True
                    break
        if not keep:
            del_l.append(f)

    if del_l:
        bmesh.ops.delete(bm_l, geom=del_l, context="FACES")
    orph_l = [v for v in bm_l.verts if len(v.link_faces) == 0]
    if orph_l:
        bmesh.ops.delete(bm_l, geom=orph_l, context="VERTS")
    bm_l.to_mesh(limbs_obj.data)
    bm_l.free()
    limbs_obj.data.update()

    bcr.decimate_mesh(limbs_obj, ratio=limb_decimate_ratio)
    bcr.set_smooth(limbs_obj, True)
    ensure_canonical_uvmap(limbs_obj)
    bcr.clean_bone_only_vgroups(limbs_obj)
    return head_obj, limbs_obj


def _fray_garment_hem(obj, z_max, amplitude=0.018, radial_flare=0.004, seed_phase=0.0):
    """
    Organically frays/distresses lower boundary hems (jacket bottom, pants cuffs)
    using multi-frequency displacement across boundary edges and their 1-ring neighbors
    (smooth organic wear instead of cartoonish sawtooth spikes).
    """
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()

    boundary_verts = set()
    for e in bm.edges:
        if len(e.link_faces) == 1:
            for v in e.verts:
                if v.co.z <= z_max:
                    boundary_verts.add(v)

    if not boundary_verts:
        bm.free()
        return

    neighbor_verts = set()
    for v in boundary_verts:
        for e in v.link_edges:
            o = e.other_vert(v)
            if o not in boundary_verts and o.co.z <= z_max + 0.06:
                neighbor_verts.add(o)

    def _apply_disp(vert, weight):
        p = vert.co
        ang = math.atan2(p.y, p.x) + seed_phase
        wave = (
            0.52 * math.sin(ang * 5.0 + p.x * 18.0)
            + 0.30 * math.cos(ang * 11.0 - p.y * 23.0)
            + 0.18 * math.sin(ang * 19.0 + 1.3)
        )
        # Asymmetric ragged notch droop (mostly downward/ragged)
        dz = amplitude * (wave - 0.15) * weight
        rad = Vector((p.x, p.y, 0.0))
        if rad.length > 1e-4:
            rad.normalize()
            vert.co += rad * (radial_flare * (0.4 + 0.6 * wave) * weight)
        vert.co.z += dz

    for v in boundary_verts:
        _apply_disp(v, 1.0)
    for v in neighbor_verts:
        _apply_disp(v, 0.38)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def _split_casualsuit05_for_walker(suit_obj):
    """
    Splits MPFB2 male_casualsuit05 into clean connected mesh islands:
      - jacket_obj: outer open parka + lapel collar (Mat_Char_Zombie_Walker_Parka)
      - shirt_obj: inner button-up shirt (Mat_Char_Zombie_Walker_Shirt)
      - pants_obj: worn denim jeans (Mat_Char_Zombie_Walker_Jeans)
    Preserves genuine MakeHuman UVMap and mixamorig: vertex weights!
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
                o = e.other_vert(cur)
                if o.index not in visited:
                    visited.add(o.index)
                    stack.append(o)
        zs = [bm.verts[i].co.z for i in comp]
        islands.append((comp, min(zs), max(zs), len(comp)))
    bm.free()

    pants_vidxs = set()
    upper_islands = []
    for comp, zmin, zmax, count in islands:
        if zmin < 0.40:
            pants_vidxs |= comp
        else:
            upper_islands.append((comp, zmin, zmax, count))

    upper_islands.sort(key=lambda x: -x[3])
    # Largest upper island = outer jacket+sleeves; among remaining upper islands,
    # the lowest-reaching island (waist-level) is the inner shirt and the highest is the lapel collar.
    jacket_vidxs = set(upper_islands[0][0]) if upper_islands else set()
    shirt_vidxs = set()
    rest_upper = sorted(upper_islands[1:], key=lambda x: x[1])  # sort by zmin ascending
    if rest_upper:
        shirt_vidxs |= rest_upper[0][0]
        for comp, _, _, _ in rest_upper[1:]:
            jacket_vidxs |= comp

    def _make_subset(v_keep, obj_name):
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
        ensure_canonical_uvmap(o)
        for p in o.data.polygons:
            p.use_smooth = True
        return o

    jacket_obj = _make_subset(jacket_vidxs, "Walker_ParkaOuter")
    shirt_obj = _make_subset(shirt_vidxs, "Walker_InnerShirt")
    pants_obj = _make_subset(pants_vidxs, "Walker_Jeans")
    bpy.data.objects.remove(suit_obj, do_unlink=True)
    return jacket_obj, shirt_obj, pants_obj


def _build_zombie_eyeballs(bcr, rig, mat_eye):
    """Creates UV-mapped zombie eyeballs (14x8 = 392 tris total) at LeftEye/RightEye bones."""
    from mathutils import Matrix

    parts = []
    for side, bname in (("L", "mixamorig:LeftEye"), ("R", "mixamorig:RightEye")):
        bone = rig.data.bones[bname]
        center = Vector(bone.head_local)
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=14, v_segments=8, radius=0.0122)
        bmesh.ops.rotate(
            bm,
            cent=(0, 0, 0),
            matrix=Matrix.Rotation(math.radians(90.0), 3, "X"),
            verts=bm.verts,
        )
        uv_layer = bcr.get_or_create_uv_layer(bm, "UVMap")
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
        mesh = bpy.data.meshes.new(f"ZombieEye_{side}_Mesh")
        bm.to_mesh(mesh)
        bm.free()
        eye_obj = bpy.data.objects.new(f"ZombieEye_{side}", mesh)
        bpy.context.collection.objects.link(eye_obj)
        bcr.set_smooth(eye_obj, True)
        bcr.assign_mat(eye_obj, mat_eye)
        vg = eye_obj.vertex_groups.new(name=bname)
        vg.add([v.index for v in eye_obj.data.vertices], 1.0, "REPLACE")
        parts.append(eye_obj)
    return parts


def _prepare_straggly_zombie_hair(
    bcr,
    hair_obj,
    hair_dir,
    rig,
    tex_dir,
    tex_out_name,
    tint_rgb=(0.14, 0.12, 0.10),
    keep_fraction=1.0,
    island_seed=1,
    tex_size=1024,
):
    """
    Takes a fitted MPFB2 CC0 alpha-card hair mesh, optionally thins minor rear/side
    strands (never creating bald forehead holes), saves an alpha-clipped hair texture
    under tex_dir with crisp strand contrast, and binds cleanly to mixamorig:Head.
    """
    for m in list(hair_obj.modifiers):
        hair_obj.modifiers.remove(m)
    hair_obj.parent = None

    if keep_fraction < 0.99:
        bm = bmesh.new()
        bm.from_mesh(hair_obj.data)
        bm.verts.ensure_lookup_table()
        vis = set()
        islands = []
        for v in bm.verts:
            if v.index in vis:
                continue
            st = [v]
            comp = set()
            vis.add(v.index)
            while st:
                c = st.pop()
                comp.add(c.index)
                for e in c.link_edges:
                    o = e.other_vert(c)
                    if o.index not in vis:
                        vis.add(o.index)
                        st.append(o)
            cx = sum(bm.verts[i].co.x for i in comp) / len(comp)
            cy = sum(bm.verts[i].co.y for i in comp) / len(comp)
            cz = sum(bm.verts[i].co.z for i in comp) / len(comp)
            islands.append((comp, cx, cy, cz))

        del_verts = []
        for idx, (comp, cx, cy, cz) in enumerate(islands):
            # Never drop large primary crown caps or front forehead coverage
            if len(comp) > 90 or cy < -0.05:
                continue
            h = math.sin(idx * 12.9898 + island_seed * 78.233 + cx * 31.7 + cy * 19.3) * 43758.5453
            frac = h - math.floor(h)
            if frac > keep_fraction:
                for vi in comp:
                    del_verts.append(bm.verts[vi])
        if del_verts:
            bmesh.ops.delete(bm, geom=del_verts, context="VERTS")
        bm.to_mesh(hair_obj.data)
        bm.free()
        hair_obj.data.update()

    # Slightly part/lift the front-right bang sweep on short03 if it drops over the right eye
    if "short03" in hair_dir.lower():
        eye_r_z = rig.data.bones["mixamorig:RightEye"].head_local.z
        for v in hair_obj.data.vertices:
            if v.co.y < -0.065 and v.co.x < 0.025 and v.co.z < eye_r_z + 0.032:
                t = max(0.0, min(1.0, (eye_r_z + 0.032 - v.co.z) / 0.055))
                v.co.z += 0.038 * t
                v.co.x -= 0.012 * t
        hair_obj.data.update()

    ensure_canonical_uvmap(hair_obj)
    bcr.set_smooth(hair_obj, True)
    bcr.bind_rigid_to_bones(hair_obj, rig, [("mixamorig:Head", 1.0)])

    src = None
    for fn in sorted(os.listdir(hair_dir)):
        if fn.lower().endswith(".png") and ("diff" in fn.lower() or "diffuse" in fn.lower()):
            src = os.path.join(hair_dir, fn)
            break
    if src is None:
        for fn in sorted(os.listdir(hair_dir)):
            if fn.lower().endswith(".png") and "norm" not in fn.lower():
                src = os.path.join(hair_dir, fn)
                break

    out_p = os.path.join(tex_dir, tex_out_name)
    if src and os.path.exists(src):
        arr = _load_rgba_array(src, tex_size)
        lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
        opaque = arr[:, :, 3] > 0.15
        p90 = float(np.percentile(lum[opaque], 90)) if np.any(opaque) else 0.7
        lum = np.clip(lum / max(0.30, p90), 0.0, 1.0)
        # Keep rich strand-to-strand dark/highlight contrast instead of flat tinted ribbons
        strand_shade = 0.28 + 1.05 * (lum ** 1.35)
        for c in range(3):
            arr[:, :, c] = np.clip(tint_rgb[c] * strand_shade, 0.0, 1.0)
        _save_rgba_array(arr, out_p, colorspace="sRGB", alpha=True)
        print(f"[ZOMBIE HAIR TEX] Saved {out_p} (from {os.path.basename(src)})")
    return out_p


def _create_hair_alpha_material(bcr, mat_name, tex_dir, tex_prefix):
    """Creates a hair/eyebrow card material with Alpha wired for Cycles cutout preview."""
    mat = bcr.get_or_create_char_material(
        mat_name,
        tex_dir,
        tex_prefix,
        base_tint=(1.0, 1.0, 1.0, 1.0),
        metallic=0.0,
        roughness=0.84,
        normal_strength=0.0,
        uv_scale=(1.0, 1.0),
    )
    if mat.node_tree:
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        tex = next((n for n in mat.node_tree.nodes if n.type == "TEX_IMAGE"), None)
        if bsdf and tex:
            mat.node_tree.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    return mat


def _create_eyebrows_mesh(bcr, body_ref, rig, tex_dir, name, tint_rgb=(0.09, 0.075, 0.065)):
    """Loads MPFB2 CC0 eyebrow005 with its own alpha-clipped eyebrow texture."""
    eb_obj, eb_dir = load_mpfb_mhclo(body_ref, "eyebrows", "eyebrow005", "Eyebrows")
    for m in list(eb_obj.modifiers):
        eb_obj.modifiers.remove(m)
    eb_obj.parent = None
    eb_obj.name = name
    ensure_canonical_uvmap(eb_obj)
    bcr.set_smooth(eb_obj, True)

    src = None
    for fn in sorted(os.listdir(eb_dir)):
        if fn.lower().endswith(".png"):
            src = os.path.join(eb_dir, fn)
            break
    out_p = os.path.join(tex_dir, "T_Char_Zombie_Eyebrow_Albedo.png")
    if src and os.path.exists(src):
        arr = _load_rgba_array(src, 256)
        lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
        for c in range(3):
            arr[:, :, c] = np.clip(tint_rgb[c] * (0.45 + 0.75 * lum), 0.0, 1.0)
        _save_rgba_array(arr, out_p, colorspace="sRGB", alpha=True)

    mat_eb = _create_hair_alpha_material(
        bcr, "Mat_Char_Zombie_Eyebrow", tex_dir, "T_Char_Zombie_Eyebrow"
    )
    bcr.assign_mat(eb_obj, mat_eb)
    bcr.bind_rigid_to_bones(eb_obj, rig, [("mixamorig:Head", 1.0)])
    return eb_obj


# ---------------------------------------------------------------------------
# Cycles 3D Weathering/Blood Mask Bake + UV-PBR Garment Compositor
# ---------------------------------------------------------------------------

def _bake_3d_wear_blood_mask(
    target_obj,
    out_path,
    size=1024,
    chest_blood_z=(1.22, 1.54),
    chest_blood_strength=0.55,
    cuff_blood_strength=0.35,
    mud_top_z=0.52,
    mud_strength=0.55,
):
    """
    Bakes a 3D Object-space spatial weathering mask onto target_obj's real UVMap
    via Cycles EMIT bake:
      - R: targeted dried blood splatters (upper chest/collar drips + distal cuffs/knees)
      - G: lower-hem road mud & grime (strong near ground/ankles/knees)
      - B: organic fabric fade / bleached wear variation
    """
    scene = bpy.context.scene
    prev_engine = scene.render.engine
    prev_samples = scene.cycles.samples

    orig_mats = list(target_obj.data.materials)
    mask_mat = bpy.data.materials.new(f"_TmpWearMaskMat_{target_obj.name}")
    nt = mask_mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])

    # Noise layers in 3D meter space
    n_splat = nt.nodes.new("ShaderNodeTexNoise")
    n_splat.inputs["Scale"].default_value = 16.0
    n_splat.inputs["Detail"].default_value = 8.0
    n_splat.inputs["Roughness"].default_value = 0.68
    nt.links.new(tc.outputs["Object"], n_splat.inputs["Vector"])

    n_fine = nt.nodes.new("ShaderNodeTexNoise")
    n_fine.inputs["Scale"].default_value = 42.0
    n_fine.inputs["Detail"].default_value = 6.0
    n_fine.inputs["Roughness"].default_value = 0.65
    nt.links.new(tc.outputs["Object"], n_fine.inputs["Vector"])

    n_mud = nt.nodes.new("ShaderNodeTexNoise")
    n_mud.inputs["Scale"].default_value = 11.0
    n_mud.inputs["Detail"].default_value = 7.0
    n_mud.inputs["Roughness"].default_value = 0.72
    nt.links.new(tc.outputs["Object"], n_mud.inputs["Vector"])

    # Front-bias (-Y is front) for chest/collar blood drips
    front_map = nt.nodes.new("ShaderNodeMapRange")
    front_map.inputs["From Min"].default_value = 0.02
    front_map.inputs["From Max"].default_value = -0.14
    front_map.inputs["To Min"].default_value = 0.12
    front_map.inputs["To Max"].default_value = 1.0
    nt.links.new(sep.outputs["Y"], front_map.inputs["Value"])

    # Upper chest / collar Z band
    z_chest_lo = nt.nodes.new("ShaderNodeMapRange")
    z_chest_lo.inputs["From Min"].default_value = chest_blood_z[0]
    z_chest_lo.inputs["From Max"].default_value = chest_blood_z[0] + 0.18
    nt.links.new(sep.outputs["Z"], z_chest_lo.inputs["Value"])

    z_chest_hi = nt.nodes.new("ShaderNodeMapRange")
    z_chest_hi.inputs["From Min"].default_value = chest_blood_z[1] + 0.05
    z_chest_hi.inputs["From Max"].default_value = chest_blood_z[1] - 0.06
    nt.links.new(sep.outputs["Z"], z_chest_hi.inputs["Value"])

    z_chest = nt.nodes.new("ShaderNodeMath")
    z_chest.operation = "MULTIPLY"
    nt.links.new(z_chest_lo.outputs["Result"], z_chest.inputs[0])
    nt.links.new(z_chest_hi.outputs["Result"], z_chest.inputs[1])

    chest_front = nt.nodes.new("ShaderNodeMath")
    chest_front.operation = "MULTIPLY"
    nt.links.new(z_chest.outputs["Value"], chest_front.inputs[0])
    nt.links.new(front_map.outputs["Result"], chest_front.inputs[1])

    chest_str = nt.nodes.new("ShaderNodeMath")
    chest_str.operation = "MULTIPLY"
    chest_str.inputs[1].default_value = chest_blood_strength
    nt.links.new(chest_front.outputs["Value"], chest_str.inputs[0])

    # Cuff / distal sleeve / knee blood splatters (|X| > 0.30 or knee Z ~ 0.44..0.64)
    abs_x = nt.nodes.new("ShaderNodeMath")
    abs_x.operation = "ABSOLUTE"
    nt.links.new(sep.outputs["X"], abs_x.inputs[0])

    cuff_map = nt.nodes.new("ShaderNodeMapRange")
    cuff_map.inputs["From Min"].default_value = 0.28
    cuff_map.inputs["From Max"].default_value = 0.44
    cuff_map.inputs["To Min"].default_value = 0.0
    cuff_map.inputs["To Max"].default_value = cuff_blood_strength
    nt.links.new(abs_x.outputs["Value"], cuff_map.inputs["Value"])

    blood_zone = nt.nodes.new("ShaderNodeMath")
    blood_zone.operation = "MAXIMUM"
    nt.links.new(chest_str.outputs["Value"], blood_zone.inputs[0])
    nt.links.new(cuff_map.outputs["Result"], blood_zone.inputs[1])

    splat_thresh = nt.nodes.new("ShaderNodeMapRange")
    splat_thresh.inputs["From Min"].default_value = 0.46
    splat_thresh.inputs["From Max"].default_value = 0.68
    nt.links.new(n_splat.outputs["Fac"], splat_thresh.inputs["Value"])

    blood_r = nt.nodes.new("ShaderNodeMath")
    blood_r.operation = "MULTIPLY"
    nt.links.new(blood_zone.outputs["Value"], blood_r.inputs[0])
    nt.links.new(splat_thresh.outputs["Result"], blood_r.inputs[1])

    # G channel: Road mud & grime (strong near ankles/hem, fading upward)
    mud_z = nt.nodes.new("ShaderNodeMapRange")
    mud_z.inputs["From Min"].default_value = mud_top_z
    mud_z.inputs["From Max"].default_value = 0.05
    mud_z.inputs["To Min"].default_value = 0.14
    mud_z.inputs["To Max"].default_value = 1.0
    nt.links.new(sep.outputs["Z"], mud_z.inputs["Value"])

    mud_n = nt.nodes.new("ShaderNodeMapRange")
    mud_n.inputs["From Min"].default_value = 0.30
    mud_n.inputs["From Max"].default_value = 0.78
    nt.links.new(n_mud.outputs["Fac"], mud_n.inputs["Value"])

    mud_raw = nt.nodes.new("ShaderNodeMath")
    mud_raw.operation = "MULTIPLY"
    nt.links.new(mud_z.outputs["Result"], mud_raw.inputs[0])
    nt.links.new(mud_n.outputs["Result"], mud_raw.inputs[1])

    mud_g = nt.nodes.new("ShaderNodeMath")
    mud_g.operation = "MULTIPLY"
    mud_g.inputs[1].default_value = mud_strength
    nt.links.new(mud_raw.outputs["Value"], mud_g.inputs[0])

    # B channel: Fine fabric discoloration / fading
    fade_b = nt.nodes.new("ShaderNodeMapRange")
    fade_b.inputs["From Min"].default_value = 0.25
    fade_b.inputs["From Max"].default_value = 0.75
    nt.links.new(n_fine.outputs["Fac"], fade_b.inputs["Value"])

    comb = nt.nodes.new("ShaderNodeCombineColor")
    nt.links.new(blood_r.outputs["Value"], comb.inputs["Red"])
    nt.links.new(mud_g.outputs["Value"], comb.inputs["Green"])
    nt.links.new(fade_b.outputs["Result"], comb.inputs["Blue"])

    target_obj.data.materials.clear()
    target_obj.data.materials.append(mask_mat)

    bake_cycles_image(
        target_obj, nt, comb.outputs["Color"], out_path, res=size, bake_type="EMIT", colorspace="Non-Color"
    )

    target_obj.data.materials.clear()
    for m in orig_mats:
        target_obj.data.materials.append(m)
    bpy.data.materials.remove(mask_mat)
    scene.render.engine = prev_engine
    scene.cycles.samples = prev_samples


def _composite_zombie_garment_textures(
    tex_dir,
    out_prefix,
    baked_ao_path,
    wear_mask_path,
    base_rgb,
    mh_normal_path=None,
    mh_ao_path=None,
    mh_diffuse_path=None,
    weave_tex_path=None,
    size=1024,
    ao_size=None,
    grime_strength=0.34,
    edge_wear=0.16,
    blood_strength=0.72,
    use_mh_diffuse_detail=0.22,
    add_track_stripe=False,
    grime_rgb=(0.12, 0.105, 0.085),
    mud_rgb=(0.16, 0.135, 0.10),
    blood_rgb=(0.16, 0.018, 0.015),
    normal_size=None,
    fade_contrast=0.28,
    weave_contrast=0.36,
):
    """
    Composites Cycles UV AO + 3D spatial blood/mud mask + MakeHuman cloth fold Normal/AO
    + ZSE fabric weave into zombie PBR textures using pure Blender + NumPy (NO PIL!):
      - {out_prefix}_Albedo.png (sRGB at `size`)
      - {out_prefix}_AO.png (linear grayscale at `ao_size or size`)
      - {out_prefix}_Normal.png (if mh_normal_path provided, at `normal_size or size`; 0x plaster!)
    """
    ao_out_sz = ao_size if ao_size is not None else size
    norm_out_sz = normal_size if normal_size is not None else size

    ao_small = _load_rgba_array(baked_ao_path, ao_out_sz)[:, :, 0]
    if mh_ao_path and os.path.exists(mh_ao_path):
        mh_small = _load_rgba_array(mh_ao_path, ao_out_sz)[:, :, 0]
        ao_small = np.clip(ao_small * 0.62 + mh_small * 0.38, 0.16, 1.0)
    else:
        ao_small = np.clip(ao_small, 0.18, 1.0)

    ao_out = os.path.join(tex_dir, f"{out_prefix}_AO.png")
    ao_rgba = np.ones((ao_out_sz, ao_out_sz, 4), dtype=np.float32)
    ao_rgba[:, :, 0] = ao_small
    ao_rgba[:, :, 1] = ao_small
    ao_rgba[:, :, 2] = ao_small
    _save_rgba_array(ao_rgba, ao_out, colorspace="Non-Color", alpha=False)

    if ao_out_sz == size:
        ao_arr = ao_small
    else:
        ao_arr = _load_rgba_array(baked_ao_path, size)[:, :, 0]
        if mh_ao_path and os.path.exists(mh_ao_path):
            mh_arr = _load_rgba_array(mh_ao_path, size)[:, :, 0]
            ao_arr = np.clip(ao_arr * 0.62 + mh_arr * 0.38, 0.16, 1.0)
        else:
            ao_arr = np.clip(ao_arr, 0.18, 1.0)

    wear_rgba = _load_rgba_array(wear_mask_path, size)
    blood_m = np.clip(wear_rgba[:, :, 0] * blood_strength, 0.0, 0.94)
    mud_m = np.clip(wear_rgba[:, :, 1], 0.0, 0.88)
    fade_m = wear_rgba[:, :, 2]

    # Subtle fabric weave modulation
    if weave_tex_path and os.path.exists(weave_tex_path):
        half = size // 2
        w_tile = _load_rgba_array(weave_tex_path, half)[:, :, 0]
        w_arr = np.tile(w_tile, (2, 2))
        w_mod = (1.0 - weave_contrast * 0.5) + weave_contrast * w_arr
    else:
        w_mod = np.ones((size, size), dtype=np.float32)

    # Preserve subtle MakeHuman seam/button/panel shading luminance if requested
    if mh_diffuse_path and os.path.exists(mh_diffuse_path) and use_mh_diffuse_detail > 0.0:
        d_arr = _load_rgba_array(mh_diffuse_path, size)
        d_lum = 0.299 * d_arr[:, :, 0] + 0.587 * d_arr[:, :, 1] + 0.114 * d_arr[:, :, 2]
        med = max(0.20, float(np.median(d_lum)))
        d_norm = np.clip(d_lum / med, 0.45, 1.35)
        detail_mod = (1.0 - use_mh_diffuse_detail) + use_mh_diffuse_detail * d_norm
    else:
        detail_mod = np.ones((size, size), dtype=np.float32)

    cavity = np.clip((0.84 - ao_arr) / 0.62, 0.0, 1.0)
    high_blur = _box_blur_2d(ao_arr, radius=4)
    convex = np.clip((ao_arr - high_blur) * 4.8, 0.0, 1.0)

    alb = np.ones((size, size, 4), dtype=np.float32)
    wear_rgb = (
        min(1.0, base_rgb[0] * 1.24 + 0.04),
        min(1.0, base_rgb[1] * 1.22 + 0.03),
        min(1.0, base_rgb[2] * 1.18 + 0.02),
    )

    for c in range(3):
        col = base_rgb[c] * w_mod * detail_mod * ((1.0 - fade_contrast * 0.5) + fade_contrast * fade_m)
        col = col * (0.64 + 0.36 * ao_arr)
        col = col * (1.0 - cavity * grime_strength) + grime_rgb[c] * (cavity * grime_strength)
        col = col * (1.0 - convex * edge_wear) + wear_rgb[c] * (convex * edge_wear)
        col = col * (1.0 - mud_m) + mud_rgb[c] * mud_m
        col = col * (1.0 - blood_m) + blood_rgb[c] * blood_m
        alb[:, :, c] = np.clip(col, 0.0, 1.0)

    # Optional subtle athletic track-stripe accent (for Runner's trackpants along UV side seam)
    if add_track_stripe:
        xs = np.linspace(0.0, 1.0, size, dtype=np.float32)[None, :]
        stripe = np.exp(-0.5 * ((xs - 0.50) / 0.012) ** 2) + np.exp(-0.5 * ((xs - 0.005) / 0.010) ** 2)
        stripe = np.clip(stripe, 0.0, 1.0) * (1.0 - mud_m * 0.65)
        stripe_rgb = (0.58, 0.56, 0.50)
        for c in range(3):
            alb[:, :, c] = np.clip(alb[:, :, c] * (1.0 - stripe * 0.72) + stripe_rgb[c] * (stripe * 0.72), 0.0, 1.0)

    alb_out = os.path.join(tex_dir, f"{out_prefix}_Albedo.png")
    _save_rgba_array(alb, alb_out, colorspace="sRGB", alpha=False)

    if mh_normal_path and os.path.exists(mh_normal_path):
        n_rgba = _load_rgba_array(mh_normal_path, norm_out_sz)
        n_rgba[:, :, 3] = 1.0
        n_out = os.path.join(tex_dir, f"{out_prefix}_Normal.png")
        _save_rgba_array(n_rgba, n_out, colorspace="Non-Color", alpha=False)

    print(f"[ZOMBIE PBR] {out_prefix}_Albedo ({size}) / _AO ({ao_out_sz})" + (f" / _Normal ({norm_out_sz})" if mh_normal_path else ""))


def _swap_material(obj, old_mat, new_mat):
    for i, m in enumerate(obj.data.materials):
        if m == old_mat:
            obj.data.materials[i] = new_mat


# ---------------------------------------------------------------------------
# Phase 2 Assembly 1: Zombie Walker (Heavy Shuffling Civilian Silhouette)
# ---------------------------------------------------------------------------

def build_zombie_walker_v2_assembly(bcr_mod, tex_dir):
    """
    Builds Character-Pipeline v2 Zombie Walker:
      - MPFB2 Walker body (1.78m, get_zombie_walker_macro), mixamo_unity 64-bone rig, -Y forward.
      - 0% face decimation + real 3D zombie eyeballs + MPFB2 eyebrow005 + straggly
        cortu_short_messy_hair alpha-clip hair cards.
      - Genuine .mhclo open parka + inner button shirt + worn jeans (male_casualsuit05)
        and rugged ankle boots (toigo_ankle_boots_male) with Delete.* body masking (0% clipping!).
      - Organically frayed jacket skirt & jeans cuffs + Cycles UV-PBR bake (AO, edge wear,
        3D-projected mud & dried blood; 0x plaster normal!).
      - Target polycount: 10,000-16,000 tris.
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    # 1. Normalized 1.78m MPFB2 Walker with HelperGeometry intact for .mhclo fitting
    body_ref, rig = create_mpfb_human_keep_helpers(get_zombie_walker_macro(), target_height=1.78)
    rig.name = "Char_Zombie_Walker_Rig"
    body_ref.name = "_RefBody_Walker"
    bcr_mod.set_smooth(body_ref, True)

    # 2. Load genuine MPFB2 CC0 .mhclo clothing, boots & hair BEFORE removing helpers
    suit_obj, suit_dir = load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit05", "Clothes")
    boots_obj, boots_dir = load_mpfb_mhclo(body_ref, "clothes", "toigo_ankle_boots_male", "Clothes")
    hair_obj, hair_dir = load_mpfb_mhclo(body_ref, "hair", "short03", "Hair")

    # 3. Extract permanently masked Head (0% face decimation!) & decimated bare Hands
    # collar_z=1.28 ensures solid necrotic upper-chest skin behind open V-collar shirt (0 black gap!)
    head_obj, hands_obj = _extract_zombie_head_and_limbs(
        bcr_mod,
        body_ref,
        rig,
        name_prefix="L0_Walker",
        collar_z=1.28,
        include_forearms=False,
        limb_decimate_ratio=0.15,
    )

    # 4. Split male_casualsuit05 cleanly into Parka, Shirt, Jeans; gently optimize to hit budget
    jacket_obj, shirt_obj, pants_obj = _split_casualsuit05_for_walker(suit_obj)

    for obj_opt, ratio in ((jacket_obj, 0.45), (shirt_obj, 0.55), (pants_obj, 0.45), (boots_obj, 0.17)):
        for m in list(obj_opt.modifiers):
            obj_opt.modifiers.remove(m)
        obj_opt.parent = None
        bcr_mod.decimate_mesh(obj_opt, ratio=ratio)
        bcr_mod.set_smooth(obj_opt, True)
        ensure_canonical_uvmap(obj_opt)

    # Organically fray lower parka hem & worn jeans cuffs (subtle tattered silhouette, not cartoon spikes)
    _fray_garment_hem(jacket_obj, z_max=0.90, amplitude=0.018, radial_flare=0.004, seed_phase=0.4)
    _fray_garment_hem(pants_obj, z_max=0.22, amplitude=0.011, radial_flare=0.002, seed_phase=1.7)

    # 5. Prepare straggly alpha-clip hair cards & eyebrows
    _prepare_straggly_zombie_hair(
        bcr_mod,
        hair_obj,
        hair_dir,
        rig,
        tex_dir,
        "T_Char_Zombie_Walker_Hair_Albedo.png",
        tint_rgb=(0.14, 0.125, 0.105),
        keep_fraction=1.0,
        island_seed=3,
        tex_size=1024,
    )
    mat_hair = _create_hair_alpha_material(
        bcr_mod, "Mat_Char_Zombie_Hair", tex_dir, "T_Char_Zombie_Walker_Hair"
    )
    bcr_mod.assign_mat(hair_obj, mat_hair)
    eyebrows_obj = _create_eyebrows_mesh(bcr_mod, body_ref, rig, tex_dir, "Walker_Eyebrows")

    # Remove HelperGeometry from body_ref now that all .mhclo assets are fitted
    remove_helper_geometry(body_ref)

    # 6. Build L0_Body_ZombieWalker (Head + Eyeballs + Eyebrows + Hair + Bare Hands)
    mat_skin = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Walker_Skin",
        tex_dir,
        "T_Char_Zombie_Walker_Skin",
        base_tint=(1.0, 1.0, 1.0, 1.0),
        metallic=0.0,
        roughness=0.74,
        normal_strength=0.60,
        uv_scale=(1.0, 1.0),
    )
    mat_eye = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Eye",
        tex_dir,
        "T_Char_Eye_Zombie",
        base_tint=(1.0, 1.0, 1.0, 1.0),
        metallic=0.0,
        roughness=0.10,
        normal_strength=0.0,
        uv_scale=(1.0, 1.0),
    )
    bcr_mod.assign_mat(head_obj, mat_skin)
    bcr_mod.assign_mat(hands_obj, mat_skin)
    eye_parts = _build_zombie_eyeballs(bcr_mod, rig, mat_eye)

    for sub in [head_obj, hands_obj, hair_obj, eyebrows_obj] + eye_parts:
        sub.modifiers.clear()
        sub.parent = None
    l0 = bcr_mod.join_objects([head_obj, hands_obj, hair_obj, eyebrows_obj] + eye_parts, "L0_Body_ZombieWalker")
    l0.parent = rig
    arm0 = l0.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    # 7. Cycles UV-PBR Baking on real .mhclo UVs (Parka, Shirt, Jeans, Boots)
    # Hide body_ref and L0 hair cards during clothing AO bake so garments receive clean clothing-to-clothing contact AO
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    l0.hide_render = True

    mat_tmp_p = bpy.data.materials.new("_TmpWalkerParka")
    mat_tmp_s = bpy.data.materials.new("_TmpWalkerShirt")
    mat_tmp_j = bpy.data.materials.new("_TmpWalkerJeans")
    mat_tmp_b = bpy.data.materials.new("_TmpWalkerBoots")
    bcr_mod.assign_mat(jacket_obj, mat_tmp_p)
    bcr_mod.assign_mat(shirt_obj, mat_tmp_s)
    bcr_mod.assign_mat(pants_obj, mat_tmp_j)
    bcr_mod.assign_mat(boots_obj, mat_tmp_b)

    mh_suit_norm = os.path.join(suit_dir, "male_casualsuit05_normal.png")
    mh_suit_ao = os.path.join(suit_dir, "male_casualsuit05_ao.png")
    mh_suit_diff = os.path.join(suit_dir, "male_casualsuit05_diffuse.png")
    mh_boot_norm = os.path.join(boots_dir, "BootsAnkle-norm.png")
    mh_boot_diff = os.path.join(boots_dir, "BootsAnkleM.png")

    canvas_weave = os.path.join(tex_dir, "T_Char_WaxedCanvas_Olive_Albedo.png")
    ripstop_weave = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")
    leather_weave = os.path.join(tex_dir, "T_Char_WornLeather_Rust_Albedo.png")

    # Bake Parka
    ao_tmp = os.path.join(tex_dir, "_tmp_w_parka_ao.png")
    wear_tmp = os.path.join(tex_dir, "_tmp_w_parka_wear.png")
    _bake_single_mesh_ao(jacket_obj, ao_tmp, size=1024, samples=16)
    _bake_3d_wear_blood_mask(
        jacket_obj, wear_tmp, size=1024, chest_blood_z=(1.12, 1.54), chest_blood_strength=0.65,
        cuff_blood_strength=0.45, mud_top_z=1.02, mud_strength=0.48,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Walker_Parka", ao_tmp, wear_tmp,
        base_rgb=(0.27, 0.28, 0.20),
        mh_normal_path=mh_suit_norm, mh_ao_path=mh_suit_ao, mh_diffuse_path=mh_suit_diff,
        weave_tex_path=canvas_weave, size=1024, grime_strength=0.34, edge_wear=0.18,
        blood_strength=0.72, use_mh_diffuse_detail=0.22,
    )

    # Bake Inner Shirt
    ao_tmp = os.path.join(tex_dir, "_tmp_w_shirt_ao.png")
    wear_tmp = os.path.join(tex_dir, "_tmp_w_shirt_wear.png")
    _bake_single_mesh_ao(shirt_obj, ao_tmp, size=1024, samples=16)
    _bake_3d_wear_blood_mask(
        shirt_obj, wear_tmp, size=1024, chest_blood_z=(1.14, 1.54), chest_blood_strength=0.82,
        cuff_blood_strength=0.0, mud_top_z=1.10, mud_strength=0.38,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Walker_Shirt", ao_tmp, wear_tmp,
        base_rgb=(0.44, 0.40, 0.34),
        mh_normal_path=mh_suit_norm, mh_ao_path=mh_suit_ao, mh_diffuse_path=mh_suit_diff,
        weave_tex_path=ripstop_weave, size=1024, grime_strength=0.38, edge_wear=0.10,
        blood_strength=0.85, use_mh_diffuse_detail=0.25,
    )

    # Bake Jeans
    ao_tmp = os.path.join(tex_dir, "_tmp_w_jeans_ao.png")
    wear_tmp = os.path.join(tex_dir, "_tmp_w_jeans_wear.png")
    _bake_single_mesh_ao(pants_obj, ao_tmp, size=1024, samples=16)
    _bake_3d_wear_blood_mask(
        pants_obj, wear_tmp, size=1024, chest_blood_z=(0.40, 0.72), chest_blood_strength=0.32,
        cuff_blood_strength=0.18, mud_top_z=0.58, mud_strength=0.62,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Walker_Jeans", ao_tmp, wear_tmp,
        base_rgb=(0.18, 0.22, 0.28),
        mh_normal_path=mh_suit_norm, mh_ao_path=mh_suit_ao, mh_diffuse_path=mh_suit_diff,
        weave_tex_path=ripstop_weave, size=1024, grime_strength=0.36, edge_wear=0.20,
        blood_strength=0.45, use_mh_diffuse_detail=0.20,
    )

    # Bake Work Boots
    ao_tmp = os.path.join(tex_dir, "_tmp_w_boots_ao.png")
    wear_tmp = os.path.join(tex_dir, "_tmp_w_boots_wear.png")
    _bake_single_mesh_ao(boots_obj, ao_tmp, size=1024, samples=16)
    _bake_3d_wear_blood_mask(
        boots_obj, wear_tmp, size=1024, chest_blood_z=(0.0, 0.14), chest_blood_strength=0.25,
        cuff_blood_strength=0.0, mud_top_z=0.20, mud_strength=0.68,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Walker_Boots", ao_tmp, wear_tmp,
        base_rgb=(0.20, 0.15, 0.11),
        mh_normal_path=mh_boot_norm, mh_ao_path=None, mh_diffuse_path=mh_boot_diff,
        weave_tex_path=leather_weave, size=1024, grime_strength=0.38, edge_wear=0.22,
        blood_strength=0.35, use_mh_diffuse_detail=0.18,
    )

    # Remove temporary bake intermediates
    for tmp_fn in (
        "_tmp_w_parka_ao.png", "_tmp_w_parka_wear.png",
        "_tmp_w_shirt_ao.png", "_tmp_w_shirt_wear.png",
        "_tmp_w_jeans_ao.png", "_tmp_w_jeans_wear.png",
        "_tmp_w_boots_ao.png", "_tmp_w_boots_wear.png",
    ):
        tp = os.path.join(tex_dir, tmp_fn)
        if os.path.exists(tp):
            os.remove(tp)

    l0.hide_render = False
    body_ref.hide_viewport = False

    # 8. Wire final Mat_Char_Zombie_* PBR materials (1:1 UV scale!)
    mat_parka = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Walker_Parka", tex_dir, "T_Char_Zombie_Walker_Parka",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.84, normal_strength=0.78, uv_scale=(1.0, 1.0),
    )
    mat_shirt = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Walker_Shirt", tex_dir, "T_Char_Zombie_Walker_Shirt",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.86, normal_strength=0.65, uv_scale=(1.0, 1.0),
    )
    mat_jeans = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Walker_Jeans", tex_dir, "T_Char_Zombie_Walker_Jeans",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.84, normal_strength=0.72, uv_scale=(1.0, 1.0),
    )
    mat_boots = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_BootLeather", tex_dir, "T_Char_Zombie_Walker_Boots",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.02, roughness=0.74, normal_strength=0.70, uv_scale=(1.0, 1.0),
    )

    _swap_material(jacket_obj, mat_tmp_p, mat_parka)
    _swap_material(shirt_obj, mat_tmp_s, mat_shirt)
    _swap_material(pants_obj, mat_tmp_j, mat_jeans)
    _swap_material(boots_obj, mat_tmp_b, mat_boots)
    for tm in (mat_tmp_p, mat_tmp_s, mat_tmp_j, mat_tmp_b):
        bpy.data.materials.remove(tm)

    # 9. Finalize L1_Base_WalkerJeansBoots & L2_Parka_ZombieWalker with Multi-Bone DATA_TRANSFER weights
    l1 = bcr_mod.join_objects([pants_obj, boots_obj], "L1_Base_WalkerJeansBoots")
    bind_multi_bone_gear(l1, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    l2 = bcr_mod.join_objects([jacket_obj, shirt_obj], "L2_Parka_ZombieWalker")
    bind_multi_bone_gear(l2, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    bpy.data.objects.remove(body_ref, do_unlink=True)

    meshes = [l0, l1, l2]
    total_tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes)
    print("\n=== [ZSE WALKER V2 POLYCOUNT REPORT] ===")
    for o in meshes:
        t = sum(len(p.vertices) - 2 for p in o.data.polygons)
        print(f"  {o.name:28s}: {t:6d} tris | mats={[m.name for m in o.data.materials]}")
    print(f"  TOTAL                       : {total_tris:6d} tris (target: 10,000 - 16,000)\n")

    return {"rig": rig, "meshes": meshes, "total_tris": total_tris}


# ---------------------------------------------------------------------------
# Phase 2 Assembly 2: Zombie Runner (Lean Aggressive Sprinter Silhouette)
# ---------------------------------------------------------------------------

def _trim_sweater_sleeves_pushed_up(sweater_obj, rig, forearm_cut_t=0.36):
    """
    Trims Runner sweater sleeves smoothly at mid-forearm so the bloodstained
    forearms & clawed hands show cleanly, snapping boundary vertices onto a clean
    perpendicular cuff ring (zero jagged triangle teeth!) with a slight outward roll.
    """
    arm_axes = []
    for side in ("Left", "Right"):
        p0 = Vector(rig.data.bones[f"mixamorig:{side}ForeArm"].head_local)
        p1 = Vector(rig.data.bones[f"mixamorig:{side}Hand"].head_local)
        d = p1 - p0
        arm_axes.append((p0, d.normalized(), max(1e-4, d.length)))

    bm = bmesh.new()
    bm.from_mesh(sweater_obj.data)
    del_f = []
    for f in bm.faces:
        c = f.calc_center_median()
        if abs(c.x) < 0.25:
            continue
        for p0, u, length in arm_axes:
            proj = (c - p0).dot(u) / length
            if proj > forearm_cut_t and (c - (p0 + u * (proj * length))).length < 0.12:
                del_f.append(f)
                break
    if del_f:
        bmesh.ops.delete(bm, geom=del_f, context="FACES")
    orph = [v for v in bm.verts if len(v.link_faces) == 0]
    if orph:
        bmesh.ops.delete(bm, geom=orph, context="VERTS")

    # Snap cuff boundary vertices to an even perpendicular cuff ring & flare gently (+4mm)
    bm.edges.ensure_lookup_table()
    for e in bm.edges:
        if len(e.link_faces) == 1:
            for v in e.verts:
                if abs(v.co.x) > 0.28:
                    for p0, u, length in arm_axes:
                        proj = (v.co - p0).dot(u) / length
                        if 0.18 <= proj <= 0.60:
                            plane_pt = p0 + u * (forearm_cut_t * length)
                            rad = v.co - (p0 + u * (proj * length))
                            r_len = rad.length
                            if r_len > 1e-4:
                                v.co = plane_pt + rad.normalized() * (r_len + 0.0038)
                            break

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(sweater_obj.data)
    bm.free()
    sweater_obj.data.update()


def _tuck_waist_under_sweater(pants_obj, sweater_obj, body_ref):
    """
    Deletes upper pants faces strictly covered >= 4cm inside the tight sweater, and
    pulls the remaining waistband overlap band cleanly inside the sweater onto body_ref
    so 0% pants triangles ever clip through the sweater back or sides.
    """
    sw_bot_z = min(v.co.z for v in sweater_obj.data.vertices if abs(v.co.x) < 0.22)

    bm = bmesh.new()
    bm.from_mesh(pants_obj.data)
    del_f = [f for f in bm.faces if f.calc_center_median().z >= sw_bot_z + 0.075]
    if del_f:
        bmesh.ops.delete(bm, geom=del_f, context="FACES")
    orph = [v for v in bm.verts if len(v.link_faces) == 0]
    if orph:
        bmesh.ops.delete(bm, geom=orph, context="VERTS")
    bm.to_mesh(pants_obj.data)
    bm.free()
    pants_obj.data.update()

    z_start = sw_bot_z - 0.015
    for v in pants_obj.data.vertices:
        if v.co.z >= z_start:
            t = min(1.0, (v.co.z - z_start) / 0.055)
            hit, loc, norm, _ = body_ref.closest_point_on_mesh(v.co)
            if hit:
                target = loc + norm * 0.001
                v.co = v.co.lerp(target, 0.94 * t)
    pants_obj.data.update()


def _split_sneakers_socks(sneaker_obj):
    """
    Removes the upper sock-tube islands from MPFB2 shoes06/shoes05 so trackpants cuffs
    meet the low-profile running sneaker collar cleanly without sock poke-through.
    """
    bm = bmesh.new()
    bm.from_mesh(sneaker_obj.data)
    bm.verts.ensure_lookup_table()
    vis = set()
    del_verts = []
    for v in bm.verts:
        if v.index in vis:
            continue
        st = [v]
        comp = set()
        vis.add(v.index)
        while st:
            c = st.pop()
            comp.add(c.index)
            for e in c.link_edges:
                o = e.other_vert(c)
                if o.index not in vis:
                    vis.add(o.index)
                    st.append(o)
        z_min = min(bm.verts[i].co.z for i in comp)
        z_max = max(bm.verts[i].co.z for i in comp)
        # Sock island in shoes05/06 has 144 verts and sits high (z_max > 0.14) with z_min > 0.03
        if len(comp) < 220 and z_max > 0.14 and z_min > 0.025:
            for vi in comp:
                del_verts.append(bm.verts[vi])
    if del_verts:
        bmesh.ops.delete(bm, geom=del_verts, context="VERTS")
    bm.to_mesh(sneaker_obj.data)
    bm.free()
    sneaker_obj.data.update()


def build_zombie_runner_v2_assembly(bcr_mod, tex_dir):
    """
    Builds Character-Pipeline v2 Zombie Runner:
      - MPFB2 Runner body (1.72m, get_zombie_runner_macro), mixamo_unity 64-bone rig, -Y forward.
      - 0% face decimation + real 3D zombie eyeballs + MPFB2 eyebrow005 + straggly
        cortu_short_messy_hair alpha-clip hair cards (distinct patchy sprinter style).
      - Genuine .mhclo tight athletic sweater with pushed-up forearm sleeves (toigo_fisherman_sweater)
        + lean athletic trackpants (toigo_wool_pants) + running sneakers (shoes06) + clean body masking
        exposing ONLY head/neck & bloodstained forearms/hands (0% skin clipping!).
      - Cycles UV-PBR bake (AO, edge wear, 3D-projected dried blood & road grime; 0x plaster normal!).
      - Target polycount: 10,000-16,000 tris.
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    # 1. Normalized 1.72m MPFB2 Runner with HelperGeometry intact for .mhclo fitting
    body_ref, rig = create_mpfb_human_keep_helpers(get_zombie_runner_macro(), target_height=1.72)
    rig.name = "Char_Zombie_Runner_Rig"
    body_ref.name = "_RefBody_Runner"
    bcr_mod.set_smooth(body_ref, True)

    # 2. Load genuine MPFB2 CC0 .mhclo sweater, trackpants, sneakers & straggly hair
    sweater_obj, sweater_dir = load_mpfb_mhclo(body_ref, "clothes", "toigo_fisherman_sweater", "Clothes")
    pants_obj, pants_dir = load_mpfb_mhclo(body_ref, "clothes", "toigo_wool_pants", "Clothes")
    sneaker_obj, sneaker_dir = load_mpfb_mhclo(body_ref, "clothes", "shoes06", "Clothes")
    hair_obj, hair_dir = load_mpfb_mhclo(body_ref, "hair", "cortu_short_messy_hair", "Hair")

    # 3. Extract permanently masked Head (0% face decimation!) & decimated bare Forearms+Hands
    head_obj, limbs_obj = _extract_zombie_head_and_limbs(
        bcr_mod,
        body_ref,
        rig,
        name_prefix="L0_Runner",
        collar_z=1.415,
        include_forearms=True,
        forearm_start_t=0.22,
        limb_decimate_ratio=0.15,
    )

    # 4. Shape & optimize Runner garments cleanly to fit 10k-16k budget
    for obj_opt in (sweater_obj, pants_obj, sneaker_obj):
        for m in list(obj_opt.modifiers):
            obj_opt.modifiers.remove(m)
        obj_opt.parent = None

    _trim_sweater_sleeves_pushed_up(sweater_obj, rig, forearm_cut_t=0.36)
    _split_sneakers_socks(sneaker_obj)

    for obj_opt, ratio in ((sweater_obj, 0.50), (pants_obj, 0.55), (sneaker_obj, 0.24)):
        bcr_mod.decimate_mesh(obj_opt, ratio=ratio)
        bcr_mod.set_smooth(obj_opt, True)
        ensure_canonical_uvmap(obj_opt)

    _fray_garment_hem(sweater_obj, z_max=0.95, amplitude=0.010, radial_flare=0.003, seed_phase=2.1)
    _fray_garment_hem(pants_obj, z_max=0.14, amplitude=0.007, radial_flare=0.002, seed_phase=0.9)

    # 5. Prepare distinct straggly alpha-clip hair cards & eyebrows (100% crown/front -> zero bald hole!)
    _prepare_straggly_zombie_hair(
        bcr_mod,
        hair_obj,
        hair_dir,
        rig,
        tex_dir,
        "T_Char_Zombie_Runner_Hair_Albedo.png",
        tint_rgb=(0.11, 0.095, 0.085),
        keep_fraction=1.0,
        island_seed=11,
        tex_size=512,
    )
    mat_hair = _create_hair_alpha_material(
        bcr_mod, "Mat_Char_Zombie_Hair", tex_dir, "T_Char_Zombie_Runner_Hair"
    )
    bcr_mod.assign_mat(hair_obj, mat_hair)
    eyebrows_obj = _create_eyebrows_mesh(bcr_mod, body_ref, rig, tex_dir, "Runner_Eyebrows")

    # Remove HelperGeometry from body_ref now that all .mhclo assets are fitted
    remove_helper_geometry(body_ref)

    # Tuck pants waistband safely under sweater hem (0% waistband clipping!)
    _tuck_waist_under_sweater(pants_obj, sweater_obj, body_ref)

    # 6. Build L0_Body_ZombieRunner (Head + Eyeballs + Eyebrows + Hair + Bloody Forearms/Hands)
    mat_skin = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Runner_Skin",
        tex_dir,
        "T_Char_Zombie_Runner_Skin",
        base_tint=(1.0, 1.0, 1.0, 1.0),
        metallic=0.0,
        roughness=0.70,
        normal_strength=0.62,
        uv_scale=(1.0, 1.0),
    )
    mat_eye = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Eye",
        tex_dir,
        "T_Char_Eye_Zombie",
        base_tint=(1.0, 1.0, 1.0, 1.0),
        metallic=0.0,
        roughness=0.10,
        normal_strength=0.0,
        uv_scale=(1.0, 1.0),
    )
    bcr_mod.assign_mat(head_obj, mat_skin)
    bcr_mod.assign_mat(limbs_obj, mat_skin)
    eye_parts = _build_zombie_eyeballs(bcr_mod, rig, mat_eye)

    for sub in [head_obj, limbs_obj, hair_obj, eyebrows_obj] + eye_parts:
        sub.modifiers.clear()
        sub.parent = None
    l0 = bcr_mod.join_objects([head_obj, limbs_obj, hair_obj, eyebrows_obj] + eye_parts, "L0_Body_ZombieRunner")
    l0.parent = rig
    arm0 = l0.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    # 7. Cycles UV-PBR Baking on real .mhclo UVs (Sweater, Trackpants, Sneakers)
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    l0.hide_render = True

    mat_tmp_h = bpy.data.materials.new("_TmpRunnerHoodie")
    mat_tmp_p = bpy.data.materials.new("_TmpRunnerPants")
    mat_tmp_s = bpy.data.materials.new("_TmpRunnerSneaker")
    bcr_mod.assign_mat(sweater_obj, mat_tmp_h)
    bcr_mod.assign_mat(pants_obj, mat_tmp_p)
    bcr_mod.assign_mat(sneaker_obj, mat_tmp_s)

    mh_sw_norm = os.path.join(sweater_dir, "shirt-knit-NORM.png")
    mh_sw_diff = os.path.join(sweater_dir, "shirt-knit.png")
    mh_wp_diff = os.path.join(pants_dir, "Pants_wool.png")
    mh_sn_diff = os.path.join(sneaker_dir, "shoes06_diffuse.png")

    knit_weave = os.path.join(tex_dir, "T_Char_KnitWool_Charcoal_Albedo.png")
    knit_norm = os.path.join(tex_dir, "T_Char_KnitWool_Charcoal_Normal.png")
    ripstop_weave = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")
    ripstop_norm = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Normal.png")

    # Bake Sweater / Hoodie (faded rust-crimson sprinter knit with heavy dried chest/sleeve blood)
    ao_tmp = os.path.join(tex_dir, "_tmp_r_hoodie_ao.png")
    wear_tmp = os.path.join(tex_dir, "_tmp_r_hoodie_wear.png")
    _bake_single_mesh_ao(sweater_obj, ao_tmp, size=1024, samples=16)
    _bake_3d_wear_blood_mask(
        sweater_obj, wear_tmp, size=1024, chest_blood_z=(1.08, 1.48), chest_blood_strength=0.78,
        cuff_blood_strength=0.72, mud_top_z=1.02, mud_strength=0.38,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Runner_Hoodie", ao_tmp, wear_tmp,
        base_rgb=(0.46, 0.14, 0.11),
        mh_normal_path=mh_sw_norm, mh_ao_path=None, mh_diffuse_path=mh_sw_diff,
        weave_tex_path=knit_weave, size=1024, grime_strength=0.36, edge_wear=0.14,
        blood_strength=0.78, use_mh_diffuse_detail=0.28,
    )

    # Bake Trackpants (charcoal athletic fleece + faded side stripe + mud & knee grime)
    ao_tmp = os.path.join(tex_dir, "_tmp_r_pants_ao.png")
    wear_tmp = os.path.join(tex_dir, "_tmp_r_pants_wear.png")
    _bake_single_mesh_ao(pants_obj, ao_tmp, size=1024, samples=16)
    _bake_3d_wear_blood_mask(
        pants_obj, wear_tmp, size=1024, chest_blood_z=(0.38, 0.65), chest_blood_strength=0.35,
        cuff_blood_strength=0.15, mud_top_z=0.52, mud_strength=0.64,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Runner_Pants", ao_tmp, wear_tmp,
        base_rgb=(0.17, 0.19, 0.22),
        mh_normal_path=knit_norm, mh_ao_path=None, mh_diffuse_path=mh_wp_diff,
        weave_tex_path=knit_weave, size=1024, grime_strength=0.36, edge_wear=0.14,
        blood_strength=0.45, use_mh_diffuse_detail=0.16, add_track_stripe=False,
    )

    # Bake Sneakers (weathered grey-slate running shoes with panel shading + mud)
    ao_tmp = os.path.join(tex_dir, "_tmp_r_sneak_ao.png")
    wear_tmp = os.path.join(tex_dir, "_tmp_r_sneak_wear.png")
    _bake_single_mesh_ao(sneaker_obj, ao_tmp, size=1024, samples=16)
    _bake_3d_wear_blood_mask(
        sneaker_obj, wear_tmp, size=1024, chest_blood_z=(0.0, 0.08), chest_blood_strength=0.22,
        cuff_blood_strength=0.0, mud_top_z=0.12, mud_strength=0.65,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Runner_Sneaker", ao_tmp, wear_tmp,
        base_rgb=(0.38, 0.37, 0.35),
        mh_normal_path=ripstop_norm, mh_ao_path=None, mh_diffuse_path=mh_sn_diff,
        weave_tex_path=ripstop_weave, size=1024, grime_strength=0.40, edge_wear=0.18,
        blood_strength=0.30, use_mh_diffuse_detail=0.42,
    )

    for tmp_fn in (
        "_tmp_r_hoodie_ao.png", "_tmp_r_hoodie_wear.png",
        "_tmp_r_pants_ao.png", "_tmp_r_pants_wear.png",
        "_tmp_r_sneak_ao.png", "_tmp_r_sneak_wear.png",
    ):
        tp = os.path.join(tex_dir, tmp_fn)
        if os.path.exists(tp):
            os.remove(tp)

    l0.hide_render = False
    body_ref.hide_viewport = False

    # 8. Wire final Mat_Char_Zombie_* PBR materials (1:1 UV scale!)
    mat_hoodie = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Runner_Hoodie", tex_dir, "T_Char_Zombie_Runner_Hoodie",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.86, normal_strength=0.72, uv_scale=(1.0, 1.0),
    )
    mat_pants = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Runner_Pants", tex_dir, "T_Char_Zombie_Runner_Pants",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.86, normal_strength=0.58, uv_scale=(1.0, 1.0),
    )
    mat_sneaker = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Runner_Sneaker", tex_dir, "T_Char_Zombie_Runner_Sneaker",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.82, normal_strength=0.42, uv_scale=(1.0, 1.0),
    )

    _swap_material(sweater_obj, mat_tmp_h, mat_hoodie)
    _swap_material(pants_obj, mat_tmp_p, mat_pants)
    _swap_material(sneaker_obj, mat_tmp_s, mat_sneaker)
    for tm in (mat_tmp_h, mat_tmp_p, mat_tmp_s):
        bpy.data.materials.remove(tm)

    # 9. Finalize L1_Base_RunnerPantsSneakers & L2_Hoodie_ZombieRunner with Multi-Bone DATA_TRANSFER
    l1 = bcr_mod.join_objects([pants_obj, sneaker_obj], "L1_Base_RunnerPantsSneakers")
    bind_multi_bone_gear(l1, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    sweater_obj.name = "L2_Hoodie_ZombieRunner"
    bind_multi_bone_gear(sweater_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    bpy.data.objects.remove(body_ref, do_unlink=True)

    meshes = [l0, l1, sweater_obj]
    total_tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes)
    print("\n=== [ZSE RUNNER V2 POLYCOUNT REPORT] ===")
    for o in meshes:
        t = sum(len(p.vertices) - 2 for p in o.data.polygons)
        print(f"  {o.name:28s}: {t:6d} tris | mats={[m.name for m in o.data.materials]}")
    print(f"  TOTAL                       : {total_tris:6d} tris (target: 10,000 - 16,000)\n")

    return {"rig": rig, "meshes": meshes, "total_tris": total_tris}


# ---------------------------------------------------------------------------
# Phase 2B Shared Helpers (Archetypes: Howler, Riot, Crawler, Bruiser)
# ---------------------------------------------------------------------------

def _sanitize_mesh_for_unity(obj, merge_dist=0.0, recalc_normals=False, fix_non_manifold=False):
    """Eliminates n-gons, non-planar quads, degenerate faces & optional seam doubles/non-manifold wings (0 Unity FBX warnings!)."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    if merge_dist > 0.0:
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=merge_dist)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-4, edges=bm.edges)
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="SHORT_EDGE", ngon_method="BEAUTY")
    bad_f = [f for f in bm.faces if f.calc_area() < 1e-8 or len({v.index for v in f.verts}) < 3]
    if bad_f:
        bmesh.ops.delete(bm, geom=bad_f, context="FACES")
    if fix_non_manifold:
        bm.edges.ensure_lookup_table()
        nm_del = set()
        for e in bm.edges:
            if len(e.link_faces) > 2:
                for extra_f in sorted(e.link_faces, key=lambda f: f.calc_area())[:-2]:
                    nm_del.add(extra_f)
        if nm_del:
            bmesh.ops.delete(bm, geom=list(nm_del), context="FACES")
    orph = [v for v in bm.verts if len(v.link_faces) == 0]
    if orph:
        bmesh.ops.delete(bm, geom=orph, context="VERTS")
    if recalc_normals:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def _beveled_box_p05(bcr, name, size, loc=(0, 0, 0), rot=(0, 0, 0), bevel=0.005, segments=1, mat=None, uv_scale=3.2):
    """Creates a clean beveled box with explicit profile=0.5 (Blender 5.0 safe!)."""
    from mathutils import Euler

    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=bevel,
            segments=segments,
            profile=0.5,
            affect="EDGES",
            clamp_overlap=True,
        )
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, "XYZ")
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bcr.set_smooth(obj, True)
    bcr.apply_triplanar_uv(obj, uv_scale)
    if mat:
        bcr.assign_mat(obj, mat)
    return obj


def _smart_uv(obj, angle_deg=64.0, margin=0.025):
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


def _split_suit_islands(suit_obj, prefix, split_z=0.45):
    """Splits a 2-piece MPFB2 suit into top and pants islands preserving UVMap & weights."""
    for m in list(suit_obj.modifiers):
        suit_obj.modifiers.remove(m)
    suit_obj.parent = None

    bm = bmesh.new()
    bm.from_mesh(suit_obj.data)
    bm.verts.ensure_lookup_table()
    vis = set()
    islands = []
    for v in bm.verts:
        if v.index in vis:
            continue
        st = [v]
        comp = set()
        vis.add(v.index)
        while st:
            cur = st.pop()
            comp.add(cur.index)
            for e in cur.link_edges:
                ov = e.other_vert(cur)
                if ov.index not in vis:
                    vis.add(ov.index)
                    st.append(ov)
        zs = [bm.verts[i].co.z for i in comp]
        islands.append((comp, min(zs), max(zs), len(comp)))
    bm.free()

    pants_v = set()
    top_v = set()
    for comp, zmin, _zmax, _cnt in islands:
        if zmin < split_z:
            pants_v |= comp
        else:
            top_v |= comp

    def _subset(v_keep, nm):
        nd = suit_obj.data.copy()
        nd.name = nm + "_Mesh"
        o = bpy.data.objects.new(nm, nd)
        bpy.context.collection.objects.link(o)
        for vg in suit_obj.vertex_groups:
            if vg.name not in o.vertex_groups:
                o.vertex_groups.new(name=vg.name)
        b = bmesh.new()
        b.from_mesh(o.data)
        b.verts.ensure_lookup_table()
        dv = [v for v in b.verts if v.index not in v_keep]
        if dv:
            bmesh.ops.delete(b, geom=dv, context="VERTS")
        b.to_mesh(o.data)
        b.free()
        o.data.update()
        ensure_canonical_uvmap(o)
        for p in o.data.polygons:
            p.use_smooth = True
        return o

    top_o = _subset(top_v, f"{prefix}_Top")
    pants_o = _subset(pants_v, f"{prefix}_Pants")
    bpy.data.objects.remove(suit_obj, do_unlink=True)
    return top_o, pants_o


def _fray_sleeve_rag(obj, rig, side, proj_t_cut=0.05, use_upper_arm=False, amplitude=0.022, flare=0.005, seed=0.7):
    """
    Jaggedly tears a sleeve on side ('Left' or 'Right') with organic ragged notches & flare.
    If use_upper_arm=True, cuts along LeftArm/RightArm (e.g. Bruiser ripped above elbow).
    """
    if use_upper_arm:
        p0 = Vector(rig.data.bones[f"mixamorig:{side}Arm"].head_local)
        p1 = Vector(rig.data.bones[f"mixamorig:{side}ForeArm"].head_local)
    else:
        p0 = Vector(rig.data.bones[f"mixamorig:{side}ForeArm"].head_local)
        p1 = Vector(rig.data.bones[f"mixamorig:{side}Hand"].head_local)
    d = p1 - p0
    length = max(1e-4, d.length)
    u = d.normalized()
    sign_x = 1.0 if side == "Left" else -1.0

    bm = bmesh.new()
    bm.from_mesh(obj.data)
    elbow_x = Vector(rig.data.bones[f"mixamorig:{side}ForeArm"].head_local).x * sign_x
    # Local subdivide 1x right around cut zone so torn edge is organic & fine (zero giant sawtooth!)
    sub_edges = [
        e for e in bm.edges
        if all(v.co.x * sign_x > (0.14 if use_upper_arm else 0.24) for v in e.verts)
        and abs(((e.verts[0].co + e.verts[1].co) * 0.5 - p0).dot(u) / length - proj_t_cut) < 0.20
    ]
    if sub_edges:
        bmesh.ops.subdivide_edges(bm, edges=sub_edges, cuts=1, use_grid_fill=True)
    bm.faces.ensure_lookup_table()
    del_f = []
    for f in bm.faces:
        c = f.calc_center_median()
        if c.x * sign_x < (0.14 if use_upper_arm else 0.24):
            continue
        rel = c - p0
        proj = rel.dot(u) / length
        radial = rel - u * (proj * length)
        if use_upper_arm and c.x * sign_x > elbow_x * 0.94:
            del_f.append(f)
            continue
        if radial.length > 0.14:
            continue
        ang = math.atan2(radial.z, radial.y) + seed
        cut_wave = 0.045 * math.sin(ang * 5.0) + 0.032 * math.cos(ang * 11.0 + 1.1) + 0.018 * math.sin(ang * 17.0)
        if proj > proj_t_cut + cut_wave:
            del_f.append(f)
    if del_f:
        bmesh.ops.delete(bm, geom=del_f, context="FACES")
    orph = [v for v in bm.verts if len(v.link_faces) == 0]
    if orph:
        bmesh.ops.delete(bm, geom=orph, context="VERTS")

    bm.edges.ensure_lookup_table()
    for e in bm.edges:
        if len(e.link_faces) == 1:
            for v in e.verts:
                if v.co.x * sign_x < (0.16 if use_upper_arm else 0.26):
                    continue
                rel = v.co - p0
                proj = rel.dot(u) / length
                if -0.20 <= proj <= 1.25:
                    radial = rel - u * (proj * length)
                    if radial.length > 1e-4 and radial.length < 0.13:
                        ang = math.atan2(radial.z, radial.y) + seed
                        w = 0.55 * math.sin(ang * 6.0) + 0.30 * math.cos(ang * 13.0) + 0.15 * math.sin(ang * 21.0)
                        v.co += u * (amplitude * w) + radial.normalized() * flare

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def _extract_unmasked_body_parts(bcr, body_ref_no_helpers, rig, name_prefix, keep_pred, decimate_ratio=0.30):
    """Copies specific bare skin regions directly from unmasked body_ref (e.g. knees, bare foot, biceps)."""
    mesh_copy = body_ref_no_helpers.data.copy()
    mesh_copy.name = f"{name_prefix}_Mesh"
    obj = bpy.data.objects.new(name_prefix, mesh_copy)
    bpy.context.collection.objects.link(obj)
    obj.matrix_world = body_ref_no_helpers.matrix_world.copy()
    for vg in body_ref_no_helpers.vertex_groups:
        if vg.name not in obj.vertex_groups:
            obj.vertex_groups.new(name=vg.name)

    bm = bmesh.new()
    bm.from_mesh(obj.data)
    del_f = [f for f in bm.faces if not keep_pred(f.calc_center_median(), f)]
    if del_f:
        bmesh.ops.delete(bm, geom=del_f, context="FACES")
    orph = [v for v in bm.verts if len(v.link_faces) == 0]
    if orph:
        bmesh.ops.delete(bm, geom=orph, context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()

    if decimate_ratio < 0.99:
        bcr.decimate_mesh(obj, ratio=decimate_ratio)
    bcr.set_smooth(obj, True)
    ensure_canonical_uvmap(obj)
    bcr.clean_bone_only_vgroups(obj)
    return obj


def _generate_height_normal_png(height_arr, out_path, strength=2.6):
    """Converts a (H, W) float32 heightfield into an OpenGL (+Y up) tangent-space Normal PNG."""
    gy = np.roll(height_arr, -1, axis=0) - np.roll(height_arr, 1, axis=0)
    gx = np.roll(height_arr, -1, axis=1) - np.roll(height_arr, 1, axis=1)
    nx = -gx * strength
    ny = -gy * strength
    nz = np.ones_like(height_arr, dtype=np.float32)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    rgba = np.ones((height_arr.shape[0], height_arr.shape[1], 4), dtype=np.float32)
    rgba[:, :, 0] = np.clip(nx * inv_len * 0.5 + 0.5, 0.0, 1.0)
    rgba[:, :, 1] = np.clip(ny * inv_len * 0.5 + 0.5, 0.0, 1.0)
    rgba[:, :, 2] = np.clip(nz * inv_len * 0.5 + 0.5, 0.0, 1.0)
    _save_rgba_array(rgba, out_path, colorspace="Non-Color", alpha=False)


def _bake_height_band_mask(target_obj, out_path, size=1024, stripe_z=(1.26, 1.33), molle_freq=36.0):
    """
    Bakes 3D Object-space channels onto target_obj's UVMap via Cycles EMIT:
      - R: crisp horizontal civil-defense reflective stripe band (front & back!)
      - G: horizontal MOLLE webbing ridges
      - B: dried blood splatters (front chest bias)
    """
    scene = bpy.context.scene
    prev_engine, prev_samples = scene.render.engine, scene.cycles.samples
    orig_mats = list(target_obj.data.materials)

    mat = bpy.data.materials.new(f"_TmpVestMask_{target_obj.name}")
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])

    # R: horizontal stripe band (smooth crisp edges, front & back!)
    z_lo = nt.nodes.new("ShaderNodeMapRange")
    z_lo.inputs["From Min"].default_value = stripe_z[0] - 0.004
    z_lo.inputs["From Max"].default_value = stripe_z[0] + 0.004
    nt.links.new(sep.outputs["Z"], z_lo.inputs["Value"])

    z_hi = nt.nodes.new("ShaderNodeMapRange")
    z_hi.inputs["From Min"].default_value = stripe_z[1] + 0.004
    z_hi.inputs["From Max"].default_value = stripe_z[1] - 0.004
    nt.links.new(sep.outputs["Z"], z_hi.inputs["Value"])

    stripe_r = nt.nodes.new("ShaderNodeMath")
    stripe_r.operation = "MULTIPLY"
    nt.links.new(z_lo.outputs["Result"], stripe_r.inputs[0])
    nt.links.new(z_hi.outputs["Result"], stripe_r.inputs[1])

    # G: horizontal MOLLE webbing ridges via sine wave along Z
    z_mul = nt.nodes.new("ShaderNodeMath")
    z_mul.operation = "MULTIPLY"
    z_mul.inputs[1].default_value = molle_freq * math.pi * 2.0
    nt.links.new(sep.outputs["Z"], z_mul.inputs[0])

    z_sin = nt.nodes.new("ShaderNodeMath")
    z_sin.operation = "SINE"
    nt.links.new(z_mul.outputs["Value"], z_sin.inputs[0])

    molle_g = nt.nodes.new("ShaderNodeMapRange")
    molle_g.inputs["From Min"].default_value = -0.35
    molle_g.inputs["From Max"].default_value = 0.55
    nt.links.new(z_sin.outputs["Value"], molle_g.inputs["Value"])

    # B: chest/shoulder blood splatter
    n_splat = nt.nodes.new("ShaderNodeTexNoise")
    n_splat.inputs["Scale"].default_value = 22.0
    n_splat.inputs["Detail"].default_value = 8.0
    n_splat.inputs["Roughness"].default_value = 0.72
    nt.links.new(tc.outputs["Object"], n_splat.inputs["Vector"])

    front_m = nt.nodes.new("ShaderNodeMapRange")
    front_m.inputs["From Min"].default_value = 0.04
    front_m.inputs["From Max"].default_value = -0.14
    front_m.inputs["To Min"].default_value = 0.18
    front_m.inputs["To Max"].default_value = 1.0
    nt.links.new(sep.outputs["Y"], front_m.inputs["Value"])

    splat_t = nt.nodes.new("ShaderNodeMapRange")
    splat_t.inputs["From Min"].default_value = 0.48
    splat_t.inputs["From Max"].default_value = 0.68
    nt.links.new(n_splat.outputs["Fac"], splat_t.inputs["Value"])

    blood_b = nt.nodes.new("ShaderNodeMath")
    blood_b.operation = "MULTIPLY"
    nt.links.new(front_m.outputs["Result"], blood_b.inputs[0])
    nt.links.new(splat_t.outputs["Result"], blood_b.inputs[1])

    comb = nt.nodes.new("ShaderNodeCombineColor")
    nt.links.new(stripe_r.outputs["Value"], comb.inputs["Red"])
    nt.links.new(molle_g.outputs["Result"], comb.inputs["Green"])
    nt.links.new(blood_b.outputs["Value"], comb.inputs["Blue"])

    target_obj.data.materials.clear()
    target_obj.data.materials.append(mat)
    bake_cycles_image(target_obj, nt, comb.outputs["Color"], out_path, res=size, bake_type="EMIT", colorspace="Non-Color")

    target_obj.data.materials.clear()
    for m in orig_mats:
        target_obj.data.materials.append(m)
    bpy.data.materials.remove(mat)
    scene.render.engine, scene.cycles.samples = prev_engine, prev_samples


def _make_conformed_strap(bcr, ref_obj, raw_guides, name, half_width=0.020, half_thick=0.0048, offset_extra=0.0038):
    """Creates a surface-conformed lofted strap hugging ref_obj via outside-in ray_cast."""
    centers, normals = [], []
    for g_pt, ray_out, should_cast in raw_guides:
        out_dir = ray_out.normalized()
        if should_cast:
            hit, loc, norm, _ = ref_obj.ray_cast(g_pt + out_dir * 0.30, -out_dir)
            if not hit:
                hit, loc, norm, _ = ref_obj.closest_point_on_mesh(g_pt)
            if hit:
                if norm.dot(out_dir) < 0.0:
                    norm = -norm
                n_blend = (norm.normalized() * 0.58 + out_dir * 0.42).normalized()
                centers.append(loc + n_blend * (half_thick + offset_extra))
                normals.append(n_blend)
            else:
                centers.append(g_pt)
                normals.append(out_dir)
        else:
            centers.append(g_pt)
            normals.append(out_dir)

    smoothed = list(centers)
    for i in range(1, len(centers) - 1):
        smoothed[i] = centers[i] * 0.65 + (centers[i - 1] + centers[i + 1]) * 0.175
    centers = smoothed

    rings = []
    n_pts = len(centers)
    for i in range(n_pts):
        if i == 0:
            tang = (centers[1] - centers[0]).normalized()
        elif i == n_pts - 1:
            tang = (centers[-1] - centers[-2]).normalized()
        else:
            tang = (centers[i + 1] - centers[i - 1]).normalized()
        nrm = normals[i] - tang * normals[i].dot(tang)
        if nrm.length < 1e-4:
            nrm = Vector((0.0, 1.0, 0.0))
        nrm.normalize()
        binorm = tang.cross(nrm).normalized()
        c = centers[i]
        rings.append([
            c - binorm * half_width - nrm * half_thick,
            c + binorm * half_width - nrm * half_thick,
            c + binorm * half_width + nrm * half_thick,
            c - binorm * half_width + nrm * half_thick,
        ])
    return bcr.make_lofted_tube(name, rings, closed_ends=True, uv_scale=4.0)


def _create_archetype_hair_tex(hair_dir, tex_dir, out_name, tint_rgb, tex_size=512):
    """Saves a crisp 512x512 alpha-cutout hair card texture."""
    src = None
    for fn in sorted(os.listdir(hair_dir)):
        if fn.lower().endswith(".png") and ("diff" in fn.lower() or "diffuse" in fn.lower()):
            src = os.path.join(hair_dir, fn)
            break
    if src is None:
        for fn in sorted(os.listdir(hair_dir)):
            if fn.lower().endswith(".png") and "norm" not in fn.lower():
                src = os.path.join(hair_dir, fn)
                break
    out_p = os.path.join(tex_dir, out_name)
    if src and os.path.exists(src):
        arr = _load_rgba_array(src, tex_size)
        lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
        opaque = arr[:, :, 3] > 0.15
        p90 = float(np.percentile(lum[opaque], 90)) if np.any(opaque) else 0.7
        lum = np.clip(lum / max(0.30, p90), 0.0, 1.0)
        strand = 0.30 + 1.05 * (lum ** 1.35)
        for c in range(3):
            arr[:, :, c] = np.clip(tint_rgb[c] * strand, 0.0, 1.0)
        _save_rgba_array(arr, out_p, colorspace="sRGB", alpha=True)
    return out_p


def _get_shared_reused_materials(bcr, tex_dir):
    """Returns shared reused ZSE materials referencing existing textures without copying PNGs."""
    return {
        "eye": bcr.get_or_create_char_material(
            "Mat_Char_Zombie_Eye", tex_dir, "T_Char_Eye_Zombie",
            base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.10, normal_strength=0.0, uv_scale=(1.0, 1.0),
        ),
        "sneaker": bcr.get_or_create_char_material(
            "Mat_Char_Zombie_Runner_Sneaker", tex_dir, "T_Char_Zombie_Runner_Sneaker",
            base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.82, normal_strength=0.42, uv_scale=(1.0, 1.0),
        ),
        "boots": bcr.get_or_create_char_material(
            "Mat_Char_Zombie_BootLeather", tex_dir, "T_Char_Zombie_Walker_Boots",
            base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.02, roughness=0.74, normal_strength=0.70, uv_scale=(1.0, 1.0),
        ),
        "rubber": bcr.get_or_create_char_material(
            "Mat_Char_Survivor_Rubber", tex_dir, "T_Char_CorduraNylon_Slate",
            base_tint=(0.24, 0.25, 0.26, 1.0), metallic=0.02, roughness=0.78, normal_strength=0.45, uv_scale=(3.2, 3.2),
        ),
        "gunmetal": bcr.get_or_create_char_material(
            "Mat_Char_Gunmetal", tex_dir, "T_Char_CorduraNylon_Slate",
            base_tint=(0.36, 0.39, 0.42, 1.0), metallic=0.78, roughness=0.38, normal_strength=0.25, uv_scale=(3.0, 3.0),
        ),
    }


def _print_poly_report(title, meshes):
    total_tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes)
    print(f"\n=== [{title} POLYCOUNT REPORT] ===")
    for o in meshes:
        t = sum(len(p.vertices) - 2 for p in o.data.polygons)
        print(f"  {o.name:30s}: {t:6d} tris | mats={[m.name for m in o.data.materials]}")
    print(f"  TOTAL                         : {total_tris:6d} tris (target: 10,000 - 16,000)\n")
    return total_tris


def _remove_tmp_files(tex_dir, names):
    for fn in names:
        p = os.path.join(tex_dir, fn)
        if os.path.exists(p):
            os.remove(p)


# ---------------------------------------------------------------------------
# Phase 2B Assembly 3: Zombie Howler (1.84m Emaciated Screamer)
# ---------------------------------------------------------------------------

def build_zombie_howler_v2_assembly(bcr_mod, tex_dir):
    """
    Builds Character-Pipeline v2 Zombie Howler (1.84m, very gaunt/emaciated):
      - Torn blue-grey long-sleeve shirt with stretched bloody collar & tattered hem.
      - Worn dark muddy jeans + distressed sneakers (reuses Mat_Char_Zombie_Runner_Sneaker).
      - Receding wispy grey-brown alpha-card hair (512x512) + extreme bloody jaw & sinewy neck.
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    target_h = 1.84
    body_ref, rig = create_mpfb_human_keep_helpers(get_zombie_howler_macro(), target_height=target_h)
    rig.name = "Char_Zombie_Howler_Rig"
    body_ref.name = "_RefBody_Howler"
    bcr_mod.set_smooth(body_ref, True)

    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z
    eye_z = rig.data.bones["mixamorig:LeftEye"].head_local.z

    shirt_obj, shirt_dir = load_mpfb_mhclo(body_ref, "clothes", "toigo_fisherman_sweater", "Clothes")
    suit2_obj, suit2_dir = load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit02", "Clothes")
    sneaker_obj, _ = load_mpfb_mhclo(body_ref, "clothes", "shoes06", "Clothes")
    hair_obj, hair_dir = load_mpfb_mhclo(body_ref, "hair", "cortu_short_messy_hair", "Hair")

    # Extract 0% decimated head/neck (deep below stretched collar!) + bare hands
    head_obj, hands_obj = _extract_zombie_head_and_limbs(
        bcr_mod, body_ref, rig, name_prefix="L0_Howler",
        collar_z=neck_z - 0.16, include_forearms=False, limb_decimate_ratio=0.14,
    )

    _top_unused, pants_obj = _split_suit_islands(suit2_obj, "Howler_Suit", split_z=0.45)
    bpy.data.objects.remove(_top_unused, do_unlink=True)

    for obj_opt in (shirt_obj, pants_obj, sneaker_obj):
        for m in list(obj_opt.modifiers):
            obj_opt.modifiers.remove(m)
        obj_opt.parent = None

    _split_sneakers_socks(sneaker_obj)
    # Weld any unwelded seam doubles on jeans BEFORE decimate (prevents right-thigh horizontal slit in Unity!)
    bm_hd = bmesh.new()
    bm_hd.from_mesh(pants_obj.data)
    bmesh.ops.remove_doubles(bm_hd, verts=bm_hd.verts, dist=0.0015)
    bm_hd.to_mesh(pants_obj.data)
    bm_hd.free()
    pants_obj.data.update()

    for obj_opt, ratio in ((shirt_obj, 0.54), (pants_obj, 0.65), (sneaker_obj, 0.22)):
        bcr_mod.decimate_mesh(obj_opt, ratio=ratio)
        bcr_mod.set_smooth(obj_opt, True)
        ensure_canonical_uvmap(obj_opt)
    _sanitize_mesh_for_unity(pants_obj, merge_dist=0.001, recalc_normals=False)

    # Stretch the front collar slightly downward to expose Howler's sinewy blood-drenched throat
    for v in shirt_obj.data.vertices:
        if v.co.y < -0.02 and abs(v.co.x) < 0.085 and v.co.z > neck_z - 0.08:
            t_col = max(0.0, 1.0 - abs(v.co.x) / 0.085)
            v.co.z -= 0.052 * (t_col ** 1.4)
            v.co.y -= 0.012 * t_col
    shirt_obj.data.update()

    # Tattered lower shirt hem & jeans cuffs (clean wrist cuffs — zero spikes!)
    _fray_garment_hem(shirt_obj, z_max=neck_z - 0.45, amplitude=0.015, radial_flare=0.003, seed_phase=1.3)
    _fray_garment_hem(pants_obj, z_max=0.16, amplitude=0.010, radial_flare=0.002, seed_phase=0.5)

    # Wild straggly grey-brown hair cards (cortu_short_messy_hair, 512x512 alpha!)
    _prepare_straggly_zombie_hair(
        bcr_mod, hair_obj, hair_dir, rig, tex_dir,
        "T_Char_Zombie_Howler_Hair_Albedo.png",
        tint_rgb=(0.19, 0.17, 0.145), keep_fraction=0.78, island_seed=19, tex_size=512,
    )
    mat_hair = _create_hair_alpha_material(
        bcr_mod, "Mat_Char_Zombie_Howler_Hair", tex_dir, "T_Char_Zombie_Howler_Hair"
    )
    bcr_mod.assign_mat(hair_obj, mat_hair)
    eyebrows_obj = _create_eyebrows_mesh(bcr_mod, body_ref, rig, tex_dir, "Howler_Eyebrows")

    remove_helper_geometry(body_ref)
    _tuck_waist_under_sweater(pants_obj, shirt_obj, body_ref)

    shared = _get_shared_reused_materials(bcr_mod, tex_dir)
    mat_skin = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Howler_Skin", tex_dir, "T_Char_Zombie_Howler_Skin",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.74, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    bcr_mod.assign_mat(head_obj, mat_skin)
    bcr_mod.assign_mat(hands_obj, mat_skin)
    eye_parts = _build_zombie_eyeballs(bcr_mod, rig, shared["eye"])

    for sub in [head_obj, hands_obj, hair_obj, eyebrows_obj] + eye_parts:
        sub.modifiers.clear()
        sub.parent = None
    l0 = bcr_mod.join_objects([head_obj, hands_obj, hair_obj, eyebrows_obj] + eye_parts, "L0_Body_ZombieHowler")
    l0.parent = rig
    arm0 = l0.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    # Bake Shirt & Jeans (Albedo 1024, AO 512, Shirt Normal 1024)
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    l0.hide_render = True

    mat_tmp_s = bpy.data.materials.new("_TmpHowlerShirt")
    mat_tmp_j = bpy.data.materials.new("_TmpHowlerJeans")
    bcr_mod.assign_mat(shirt_obj, mat_tmp_s)
    bcr_mod.assign_mat(pants_obj, mat_tmp_j)

    mh_sw_norm = os.path.join(shirt_dir, "shirt-knit-NORM.png")
    mh_sw_diff = os.path.join(shirt_dir, "shirt-knit.png")
    knit_weave = os.path.join(tex_dir, "T_Char_KnitWool_Charcoal_Albedo.png")
    ripstop_weave = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")

    ao_s = os.path.join(tex_dir, "_tmp_h_shirt_ao.png")
    wear_s = os.path.join(tex_dir, "_tmp_h_shirt_wear.png")
    _bake_single_mesh_ao(shirt_obj, ao_s, size=512, samples=16)
    _bake_3d_wear_blood_mask(
        shirt_obj, wear_s, size=1024,
        chest_blood_z=(neck_z - 0.34, neck_z + 0.04), chest_blood_strength=0.98,
        cuff_blood_strength=0.45, mud_top_z=neck_z - 0.42, mud_strength=0.48,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Howler_Shirt", ao_s, wear_s,
        base_rgb=(0.30, 0.36, 0.41),
        mh_normal_path=mh_sw_norm, mh_ao_path=None, mh_diffuse_path=mh_sw_diff,
        weave_tex_path=knit_weave, size=1024, ao_size=512, normal_size=1024,
        grime_strength=0.38, edge_wear=0.22, blood_strength=0.92, use_mh_diffuse_detail=0.20,
        grime_rgb=(0.16, 0.145, 0.13), mud_rgb=(0.18, 0.16, 0.13), blood_rgb=(0.32, 0.032, 0.026),
        fade_contrast=0.30, weave_contrast=0.38,
    )

    ao_j = os.path.join(tex_dir, "_tmp_h_jeans_ao.png")
    wear_j = os.path.join(tex_dir, "_tmp_h_jeans_wear.png")
    _bake_single_mesh_ao(pants_obj, ao_j, size=512, samples=16)
    _bake_3d_wear_blood_mask(
        pants_obj, wear_j, size=1024,
        chest_blood_z=(0.45, 0.78), chest_blood_strength=0.28,
        cuff_blood_strength=0.14, mud_top_z=0.62, mud_strength=0.62,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Howler_Jeans", ao_j, wear_j,
        base_rgb=(0.36, 0.43, 0.52),
        mh_normal_path=None, mh_ao_path=os.path.join(suit2_dir, "male_casualsuit02_ao.png"),
        mh_diffuse_path=os.path.join(suit2_dir, "male_casualsuit02_diffuse.png"),
        weave_tex_path=ripstop_weave, size=1024, ao_size=512,
        grime_strength=0.30, edge_wear=0.22, blood_strength=0.45, use_mh_diffuse_detail=0.28,
        grime_rgb=(0.19, 0.17, 0.14), mud_rgb=(0.22, 0.19, 0.14), blood_rgb=(0.32, 0.036, 0.030),
        fade_contrast=0.30, weave_contrast=0.38,
    )

    _remove_tmp_files(tex_dir, ("_tmp_h_shirt_ao.png", "_tmp_h_shirt_wear.png", "_tmp_h_jeans_ao.png", "_tmp_h_jeans_wear.png"))
    l0.hide_render = False
    body_ref.hide_viewport = False

    mat_shirt = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Howler_Shirt", tex_dir, "T_Char_Zombie_Howler_Shirt",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.88, normal_strength=0.72, uv_scale=(1.0, 1.0),
    )
    mat_jeans = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Howler_Jeans", tex_dir, "T_Char_Zombie_Howler_Jeans",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.86, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    _swap_material(shirt_obj, mat_tmp_s, mat_shirt)
    _swap_material(pants_obj, mat_tmp_j, mat_jeans)
    bcr_mod.assign_mat(sneaker_obj, shared["sneaker"])
    bpy.data.materials.remove(mat_tmp_s)
    bpy.data.materials.remove(mat_tmp_j)

    l1 = bcr_mod.join_objects([pants_obj, sneaker_obj], "L1_Base_HowlerJeansSneakers")
    bind_multi_bone_gear(l1, body_ref, rig, smooth_iters=3, smooth_factor=0.45)

    shirt_obj.name = "L2_Shirt_ZombieHowler"
    bind_multi_bone_gear(shirt_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    bpy.data.objects.remove(body_ref, do_unlink=True)
    meshes = [l0, l1, shirt_obj]
    total_tris = _print_poly_report("ZSE HOWLER V2", meshes)
    return {"rig": rig, "meshes": meshes, "total_tris": total_tris, "char_height": target_h, "head_z": eye_z + 0.01}


# ---------------------------------------------------------------------------
# Phase 2B Assembly 4: Zombie Riot (1.82m Armored Quarantine Guard)
# ---------------------------------------------------------------------------

def _build_riot_helmet_and_visor(bcr, body_ref, rig, mat_helmet, mat_visor, mat_rubber, mat_metal):
    """
    Models a German Polizei/SEK ballistic riot helmet fitted snugly via raycast to body_ref:
      - Matte charcoal aramid shell dome flared slightly at ears
      - Thick rubber edge rim
      - Curved rear ballistic neck guard
      - Bilateral temple visor hinge pucks + rivets
      - Half-raised curved dark polycarbonate visor (clearly ABOVE brows/eyes!)
      - Snug chin strap
    """
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_z = eye_l.z
    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z
    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= neck_z - 0.01 and abs(v.co.x) < 0.14]
    crown_z = max(p.z for p in head_pts)
    skull_cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts))
    skull_center = Vector((0.0, skull_cy + 0.004, eye_z + 0.022))

    n_seg = 20
    n_rings = 6
    dome_rings = []
    rim_ring = []
    for ir in range(n_rings):
        t = ir / float(n_rings - 1)
        elev = math.radians(10.0 + t * 72.0)
        ring = []
        for i in range(n_seg):
            az = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(az), math.sin(az)
            # Lower rim sits higher over forehead (-Y -> sa<0) to expose brows/eyes cleanly,
            # lower at ears (|ca| high) & rear nape (sa>0)!
            forehead_lift = max(0.0, -sa) * math.radians(14.0)
            ear_drop = (ca * ca) * math.radians(14.0)
            rear_drop = max(0.0, sa) * math.radians(20.0)
            loc_elev = elev + (forehead_lift - ear_drop - rear_drop) * (1.0 - t)
            d = Vector((ca * math.cos(loc_elev), sa * math.cos(loc_elev), math.sin(loc_elev))).normalized()
            hit, loc, _nrm, _ = body_ref.ray_cast(skull_center + d * 0.28, -d)
            if hit:
                surf = loc
            else:
                surf = skull_center + Vector((d.x * 0.095, d.y * 0.112, d.z * 0.108))
            out_dir = (surf - skull_center).normalized()
            thick_off = 0.014 + 0.006 * (1.0 - t) * (0.4 + 0.6 * (ca * ca))
            pt = surf + out_dir * thick_off
            ring.append(pt)
            if ir == 0:
                rim_ring.append(pt)
        dome_rings.append(ring)

    bm = bmesh.new()
    v_rings = [[bm.verts.new(p) for p in r] for r in dome_rings]
    for r_i in range(len(v_rings) - 1):
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm.faces.new((v_rings[r_i][j], v_rings[r_i][jn], v_rings[r_i + 1][jn], v_rings[r_i + 1][j]))
    top_avg_z = sum(p.z for p in dome_rings[-1]) / float(n_seg)
    top_v = bm.verts.new(Vector((0.0, skull_cy + 0.006, min(crown_z + 0.020, top_avg_z + 0.005))))
    for j in range(n_seg):
        jn = (j + 1) % n_seg
        bm.faces.new((v_rings[-1][j], v_rings[-1][jn], top_v))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh_h = bpy.data.meshes.new("RiotHelmet_Shell_Mesh")
    bm.to_mesh(mesh_h)
    bm.free()
    shell = bpy.data.objects.new("RiotHelmet_Shell", mesh_h)
    bpy.context.collection.objects.link(shell)
    bcr.add_solidify_rim(shell, thickness=0.009, offset=-1.0)
    bcr.smooth_mesh(shell, iterations=1, factor=0.28)
    bcr.set_smooth(shell, True)

    # Rear curved ballistic neck guard (wrapping +Y back behind neck over collar)
    ng_rings = []
    for ir, (z_drop, flare_r) in enumerate(((0.002, 0.002), (-0.036, 0.012), (-0.072, 0.024))):
        row = []
        for k in range(11):
            u = (k / 10.0) * 2.0 - 1.0  # -1..+1 across rear hemisphere
            az = math.pi * 0.5 + u * math.radians(74.0)
            ca, sa = math.cos(az), math.sin(az)
            # Sample base radius from helmet rim
            idx_base = int(round((az / (2.0 * math.pi)) * n_seg)) % n_seg
            base_pt = rim_ring[idx_base]
            out_xy = Vector((ca, sa, 0.0)).normalized()
            row.append(Vector((base_pt.x, base_pt.y, base_pt.z + z_drop)) + out_xy * flare_r)
        ng_rings.append(row)
    bm_ng = bmesh.new()
    vr_ng = [[bm_ng.verts.new(p) for p in r] for r in ng_rings]
    for r_i in range(len(vr_ng) - 1):
        for j in range(10):
            bm_ng.faces.new((vr_ng[r_i][j], vr_ng[r_i][j + 1], vr_ng[r_i + 1][j + 1], vr_ng[r_i + 1][j]))
    bmesh.ops.recalc_face_normals(bm_ng, faces=bm_ng.faces)
    m_ng = bpy.data.meshes.new("RiotHelmet_NeckGuard_Mesh")
    bm_ng.to_mesh(m_ng)
    bm_ng.free()
    neck_guard = bpy.data.objects.new("RiotHelmet_NeckGuard", m_ng)
    bpy.context.collection.objects.link(neck_guard)
    bcr.add_solidify_rim(neck_guard, thickness=0.008, offset=1.0)
    bcr.set_smooth(neck_guard, True)

    helmet_core = bcr.join_objects([shell, neck_guard], "RiotHelmet_Core")
    _smart_uv(helmet_core, angle_deg=60.0, margin=0.03)
    bcr.assign_mat(helmet_core, mat_helmet)

    # Rubber bottom trim ring + visor brow gasket + side hinge pucks + rivets + chin strap
    rubber_parts = []
    trim_pts = []
    for i in range(n_seg):
        p = rim_ring[i]
        out_xy = Vector((p.x, p.y - skull_center.y, 0.0))
        if out_xy.length > 1e-4:
            out_xy.normalize()
        trim_pts.append(p + out_xy * 0.002)
    t_rings = []
    for i in range(n_seg):
        p = trim_pts[i]
        nxt = trim_pts[(i + 1) % n_seg]
        prv = trim_pts[(i - 1) % n_seg]
        tang = (nxt - prv).normalized()
        out_n = Vector((p.x, p.y - skull_center.y, 0.0)).normalized()
        up_n = Vector((0.0, 0.0, 1.0))
        hr, hv = 0.0065, 0.0075
        t_rings.append([
            p - out_n * hr - up_n * hv,
            p + out_n * hr - up_n * hv,
            p + out_n * hr + up_n * hv,
            p - out_n * hr + up_n * hv,
        ])
    t_rings.append(list(t_rings[0]))
    rubber_parts.append(bcr.make_lofted_tube("RiotHelmet_RubberRim", t_rings, closed_ends=False, mat=mat_rubber, uv_scale=4.5))

    hinge_x = max(abs(p.x) for p in rim_ring) + 0.005
    hinge_y = skull_cy - 0.012
    hinge_z = eye_z + 0.022
    metal_parts = []
    for sign, side in ((-1.0, "R"), (1.0, "L")):
        # Hinge puck
        bm_d = bmesh.new()
        bmesh.ops.create_cone(bm_d, cap_ends=True, cap_tris=False, segments=14, radius1=0.016, radius2=0.016, depth=0.012)
        from mathutils import Matrix
        bmesh.ops.rotate(bm_d, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "Y"), verts=bm_d.verts)
        bmesh.ops.translate(bm_d, vec=Vector((sign * hinge_x, hinge_y, hinge_z)), verts=bm_d.verts)
        md = bpy.data.meshes.new(f"RiotHinge_{side}_Mesh")
        bm_d.to_mesh(md)
        bm_d.free()
        od = bpy.data.objects.new(f"RiotHinge_{side}", md)
        bpy.context.collection.objects.link(od)
        bcr.set_smooth(od, True)
        bcr.apply_triplanar_uv(od, 5.0)
        bcr.assign_mat(od, mat_rubber)
        rubber_parts.append(od)

        # Rivet bolt head
        rv = _beveled_box_p05(bcr, f"RiotRivet_{side}", (0.014, 0.010, 0.010), loc=(sign * (hinge_x + 0.003), hinge_y, hinge_z), bevel=0.002, mat=mat_metal)
        metal_parts.append(rv)

    # Chin strap curved smoothly around outside of jawline (11 dense points + smooth!)
    jaw_z = eye_z - 0.106
    jaw_y = eye_l.y + 0.004
    cs_guides = [
        (Vector((-hinge_x + 0.018, hinge_y + 0.010, eye_z - 0.014)), Vector((-1.0, 0.0, 0.0)), True),
        (Vector((-0.078, jaw_y - 0.004, jaw_z + 0.044)), Vector((-0.92, -0.30, -0.20)), True),
        (Vector((-0.068, jaw_y - 0.012, jaw_z + 0.018)), Vector((-0.80, -0.45, -0.40)), True),
        (Vector((-0.048, jaw_y - 0.020, jaw_z + 0.000)), Vector((-0.55, -0.52, -0.65)), True),
        (Vector((-0.024, jaw_y - 0.026, jaw_z - 0.009)), Vector((-0.26, -0.50, -0.82)), True),
        (Vector((0.0,    jaw_y - 0.028, jaw_z - 0.012)), Vector((0.0, -0.48, -0.88)), True),
        (Vector((0.024,  jaw_y - 0.026, jaw_z - 0.009)), Vector((0.26, -0.50, -0.82)), True),
        (Vector((0.048,  jaw_y - 0.020, jaw_z + 0.000)), Vector((0.55, -0.52, -0.65)), True),
        (Vector((0.068,  jaw_y - 0.012, jaw_z + 0.018)), Vector((0.80, -0.45, -0.40)), True),
        (Vector((0.078,  jaw_y - 0.004, jaw_z + 0.044)), Vector((0.92, -0.30, -0.20)), True),
        (Vector((hinge_x - 0.018, hinge_y + 0.010, eye_z - 0.014)), Vector((1.0, 0.0, 0.0)), True),
    ]
    chin_strap = _make_conformed_strap(bcr, body_ref, cs_guides, "RiotHelmet_ChinStrap", half_width=0.0052, half_thick=0.0022, offset_extra=0.0045)
    bcr.smooth_mesh(chin_strap, iterations=2, factor=0.45)
    bcr.assign_mat(chin_strap, mat_rubber)
    rubber_parts.append(chin_strap)

    # Rounded dome-hugging half-raised dark polycarbonate visor (0 cat-ears from behind!)
    n_u = 18
    n_v = 5
    vis_r_base = hinge_x + 0.003
    vis_h = 0.076
    visor_base_y = skull_cy - 0.008
    visor_base_z = eye_z + 0.036  # bottom rim rests cleanly just above eyebrows!
    bm_v = bmesh.new()
    v_grid = []
    # 1. Visor wraps cleanly slightly IN FRONT of rubber brow rim (0 intersection!)
    for iv in range(n_v):
        fv = iv / float(n_v - 1)
        row = []
        for iu in range(n_u):
            fu = (iu / float(n_u - 1)) * 2.0 - 1.0  # -1..+1 across front
            corner_t = max(0.0, 1.0 - 0.45 * (fu ** 4))
            local_h = vis_h * corner_t
            z_local = fv * local_h
            ang = fu * math.radians(58.0)
            r_cur = (vis_r_base + 0.008) * (1.0 - 0.12 * fv)
            lx = math.sin(ang) * r_cur
            ly = -math.cos(ang) * (r_cur * 1.05) - 0.016 + fv * 0.034
            rz = z_local * 0.80 + (1.0 - math.cos(ang)) * 0.006 - fv * fv * 0.008
            row.append(bm_v.verts.new(Vector((lx, visor_base_y + ly, visor_base_z + rz))))
        v_grid.append(row)
    for iv in range(n_v - 1):
        for iu in range(n_u - 1):
            bm_v.faces.new((v_grid[iv][iu], v_grid[iv][iu + 1], v_grid[iv + 1][iu + 1], v_grid[iv + 1][iu]))
    bmesh.ops.recalc_face_normals(bm_v, faces=bm_v.faces)
    mv = bpy.data.meshes.new("RiotHelmet_Visor_Mesh")
    bm_v.to_mesh(mv)
    bm_v.free()
    visor = bpy.data.objects.new("RiotHelmet_Visor", mv)
    bpy.context.collection.objects.link(visor)
    bcr.add_solidify_rim(visor, thickness=0.0038, offset=1.0)
    bcr.set_smooth(visor, True)
    bcr.apply_triplanar_uv(visor, 2.5)
    bcr.assign_mat(visor, mat_visor)

    # Compact side arms connecting temple hinge pucks smoothly to visor lower sides
    for sign, side in ((-1.0, "R"), (1.0, "L")):
        edge_pt = Vector((sign * (vis_r_base * math.sin(math.radians(58.0))), visor_base_y - math.cos(math.radians(58.0)) * vis_r_base - 0.002, visor_base_z + 0.014))
        arm_box = _beveled_box_p05(
            bcr, f"RiotVisorArm_{side}", (0.007, 0.014, 0.032),
            loc=((sign * hinge_x + edge_pt.x) * 0.5, (hinge_y + edge_pt.y) * 0.5, (hinge_z + edge_pt.z) * 0.5),
            rot=(-0.50, 0.0, 0.0), bevel=0.002, mat=mat_rubber,
        )
        rubber_parts.append(arm_box)

    rubber_joined = bcr.join_objects(rubber_parts + metal_parts, "RiotHelmet_Trim")
    return helmet_core, visor, rubber_joined


def _build_riot_ballistic_vest(bcr, outer_top, rig):
    """
    Imports CC0 Quaternius_SWAT_Gear_CC0.glb torso shell, adds heavy ballistic stand-up collar,
    4 sculpted front mag pouches, chest radio/utility pouches, and bilateral deltoid shoulder pads!
    """
    import char_v2_raiders as rv2

    vest_core = rv2._fit_cc0_swat_vest(bcr, outer_top, rig, light_variant=False, name="RiotVest_Core")
    # Remove any disabled Armature modifier & enforce solid outward clearance over uncompressed jacket (0% clipping!)
    for m in list(vest_core.modifiers):
        vest_core.modifiers.remove(m)
    vest_core.parent = None
    for v in vest_core.data.vertices:
        hit, loc, nrm, _ = outer_top.closest_point_on_mesh(v.co)
        if hit:
            rad = Vector((loc.x, loc.y, 0.0))
            if rad.length > 0.02 and nrm.dot(rad) < 0.0:
                nrm = -nrm
            if (v.co - loc).dot(nrm) < 0.025:
                v.co = loc + nrm * 0.025
    vest_core.data.update()
    # Tuck lower rear shoulder-strap ends cleanly INSIDE the upper back plate (0 back poke-through!)
    back_ref_ys = sorted(v.co.y for v in vest_core.data.vertices if v.co.y > 0.06 and 1.18 <= v.co.z <= 1.25 and abs(v.co.x) < 0.11)
    plate_rear_y = back_ref_ys[int(len(back_ref_ys) * 0.70)] if back_ref_ys else 0.138
    for v in vest_core.data.vertices:
        if v.co.y > plate_rear_y - 0.002 and 1.26 <= v.co.z <= 1.38 and 0.045 <= abs(v.co.x) <= 0.145:
            v.co.y = plate_rear_y - 0.006
    vest_core.data.update()
    bcr.decimate_mesh(vest_core, ratio=0.70)
    bcr.set_smooth(vest_core, True)

    # Measure exact vest chest/back/shoulder envelope
    v_pts = [v.co for v in vest_core.data.vertices]
    front_pts = [p for p in v_pts if p.y < -0.02 and 1.16 <= p.z <= 1.38]
    back_pts = [p for p in v_pts if p.y > 0.02 and 1.16 <= p.z <= 1.38]
    front_y = min(p.y for p in front_pts) if front_pts else -0.155
    back_y = max(p.y for p in back_pts) if back_pts else 0.140
    z_min_v = min(p.z for p in v_pts)
    z_max_v = max(p.z for p in v_pts)
    neck_p = Vector(rig.data.bones["mixamorig:Neck"].head_local)

    extras = []
    # 1. Snug ballistic stand-up throat collar hugging neck base (never wide tire-tube!)
    c_rings = []
    for z_off, rad_scale in ((0.0, 0.88), (0.032, 0.91), (0.056, 0.89)):
        ring = []
        for k in range(13):
            u = (k / 12.0) * 2.0 - 1.0
            az = math.pi * 0.5 + u * math.radians(122.0)
            ca, sa = math.cos(az), math.sin(az)
            rx = ca * 0.095 * rad_scale
            ry = neck_p.y + sa * 0.094 * rad_scale + 0.008
            ring.append(Vector((rx, ry, z_max_v - 0.022 + z_off)))
        c_rings.append(ring)
    bm_c = bmesh.new()
    vc = [[bm_c.verts.new(p) for p in r] for r in c_rings]
    for r_i in range(len(vc) - 1):
        for j in range(12):
            bm_c.faces.new((vc[r_i][j], vc[r_i][j + 1], vc[r_i + 1][j + 1], vc[r_i + 1][j]))
    bmesh.ops.recalc_face_normals(bm_c, faces=bm_c.faces)
    mc = bpy.data.meshes.new("RiotVest_Collar_Mesh")
    bm_c.to_mesh(mc)
    bm_c.free()
    collar = bpy.data.objects.new("RiotVest_Collar", mc)
    bpy.context.collection.objects.link(collar)
    bcr.add_solidify_rim(collar, thickness=0.015, offset=1.0)
    bcr.set_smooth(collar, True)
    extras.append(collar)

    # 2. Four sculpted front magazine pouches along lower abdomen (below reflective stripe!)
    pouch_z = z_min_v + 0.078
    for idx, px in enumerate((-0.108, -0.044, 0.044, 0.108)):
        # Raycast onto vest front so every pouch sits flush
        hit, loc, _nrm, _ = vest_core.ray_cast(Vector((px, -0.40, pouch_z)), Vector((0.0, 1.0, 0.0)))
        py = (loc.y - 0.016) if hit else (front_y - 0.014)
        rot_z = -0.22 if px < -0.07 else (0.22 if px > 0.07 else 0.0)
        p = _beveled_box_p05(bcr, f"RiotMagPouch_{idx}", (0.048, 0.036, 0.112), loc=(px, py, pouch_z), rot=(0.0, 0.0, rot_z), bevel=0.006, segments=1)
        flap = _beveled_box_p05(bcr, f"RiotMagFlap_{idx}", (0.052, 0.040, 0.032), loc=(px, py - 0.002, pouch_z + 0.044), rot=(0.06, 0.0, rot_z), bevel=0.005, segments=1)
        extras.extend([p, flap])

    # 3. Left-chest radio pouch (+X) & right-chest small utility pouch (-X) above reflective stripe
    up_z = z_max_v - 0.088
    for side, px, sx, sz in (("L", 0.082, 0.044, 0.082), ("R", -0.082, 0.046, 0.066)):
        hit, loc, _nrm, _ = vest_core.ray_cast(Vector((px, -0.40, up_z)), Vector((0.0, 1.0, 0.0)))
        py = (loc.y - 0.014) if hit else (front_y - 0.012)
        extras.append(_beveled_box_p05(bcr, f"RiotChestPouch_{side}", (sx, 0.028, sz), loc=(px, py, up_z), bevel=0.005, segments=1))

    # 4. Bilateral curved deltoid upper-arm armor pads (hugging shoulders!)
    for sign, side in ((1.0, "Left"), (-1.0, "Right")):
        arm_h = Vector(rig.data.bones[f"mixamorig:{side}Arm"].head_local)
        fa_h = Vector(rig.data.bones[f"mixamorig:{side}ForeArm"].head_local)
        arm_dir = (fa_h - arm_h).normalized()
        pad_c = arm_h + arm_dir * 0.085
        pad_rings = []
        for ir, t_a in enumerate((-0.052, -0.015, 0.025, 0.062)):
            c_pt = pad_c + arm_dir * t_a
            row = []
            for k in range(7):
                u = (k / 6.0) * 2.0 - 1.0
                ang = u * math.radians(78.0)
                ray_d = Vector((sign * math.cos(ang), math.sin(ang), 0.35)).normalized()
                hit, loc, _nrm, _ = outer_top.ray_cast(c_pt + ray_d * 0.25, -ray_d)
                if hit:
                    row.append(loc + ray_d * 0.014)
                else:
                    row.append(c_pt + ray_d * 0.068)
            pad_rings.append(row)
        bm_p = bmesh.new()
        vp = [[bm_p.verts.new(p) for p in r] for r in pad_rings]
        for r_i in range(len(vp) - 1):
            for j in range(6):
                bm_p.faces.new((vp[r_i][j], vp[r_i][j + 1], vp[r_i + 1][j + 1], vp[r_i + 1][j]))
        bmesh.ops.recalc_face_normals(bm_p, faces=bm_p.faces)
        mp = bpy.data.meshes.new(f"RiotShoulderPad_{side}_Mesh")
        bm_p.to_mesh(mp)
        bm_p.free()
        op = bpy.data.objects.new(f"RiotShoulderPad_{side}", mp)
        bpy.context.collection.objects.link(op)
        bcr.add_solidify_rim(op, thickness=0.012, offset=1.0)
        bcr.set_smooth(op, True)
        extras.append(op)

    # Smart-UV everything into one clean vest mesh (stripe mask baked in 3D Object-space!)
    vest_all = bcr.join_objects([vest_core] + extras, "L3_Armor_RiotVest")
    bcr.set_smooth(vest_all, True)
    _smart_uv(vest_all, angle_deg=60.0, margin=0.025)
    stripe_z = (z_min_v + 0.165, z_min_v + 0.228)
    return vest_all, stripe_z


def _build_riot_knee_pads(bcr, pants_obj, rig, mat_rubber):
    """Creates contoured tactical knee pads + rear wrap straps on both legs."""
    parts = []
    for side in ("Left", "Right"):
        knee_p = Vector(rig.data.bones[f"mixamorig:{side}Leg"].head_local)
        kp_rings = []
        for dz in (-0.056, -0.020, 0.020, 0.056):
            row = []
            for k in range(7):
                u = (k / 6.0) * 2.0 - 1.0
                ang = u * math.radians(65.0)
                ray_d = Vector((math.sin(ang), -math.cos(ang), 0.0)).normalized()
                origin = knee_p + Vector((0.0, 0.0, dz)) + ray_d * 0.25
                hit, loc, _nrm, _ = pants_obj.ray_cast(origin, -ray_d)
                if hit:
                    row.append(loc + ray_d * 0.010)
                else:
                    row.append(knee_p + Vector((0.0, 0.0, dz)) + ray_d * 0.068)
            kp_rings.append(row)
        bm_k = bmesh.new()
        vk = [[bm_k.verts.new(p) for p in r] for r in kp_rings]
        for r_i in range(len(vk) - 1):
            for j in range(6):
                bm_k.faces.new((vk[r_i][j], vk[r_i][j + 1], vk[r_i + 1][j + 1], vk[r_i + 1][j]))
        bmesh.ops.recalc_face_normals(bm_k, faces=bm_k.faces)
        mk = bpy.data.meshes.new(f"RiotKneePad_{side}_Mesh")
        bm_k.to_mesh(mk)
        bm_k.free()
        ok = bpy.data.objects.new(f"RiotKneePad_{side}", mk)
        bpy.context.collection.objects.link(ok)
        bcr.add_solidify_rim(ok, thickness=0.010, offset=1.0)
        bcr.set_smooth(ok, True)
        bcr.apply_triplanar_uv(ok, 4.0)
        bcr.assign_mat(ok, mat_rubber)
        parts.append(ok)

        # Elastic strap ring strictly wrapping SAME leg (reject rays hitting the opposite leg!)
        for sz in (-0.036, 0.036):
            st_pts = []
            for s in range(14):
                az = 2.0 * math.pi * s / 14.0
                rd = Vector((math.cos(az), math.sin(az), 0.0)).normalized()
                hit, loc, _nrm, _ = pants_obj.ray_cast(knee_p + Vector((0.0, 0.0, sz)) + rd * 0.11, -rd)
                if hit and math.hypot(loc.x - knee_p.x, loc.y - knee_p.y) < 0.095:
                    st_pts.append(loc + rd * 0.005)
                else:
                    st_pts.append(knee_p + Vector((0.0, 0.0, sz)) + rd * 0.068)
            st_rings = []
            for p in st_pts:
                rn = (p - Vector((knee_p.x, knee_p.y, p.z))).normalized()
                un = Vector((0.0, 0.0, 1.0))
                st_rings.append([p - rn * 0.003 - un * 0.009, p + rn * 0.003 - un * 0.009, p + rn * 0.003 + un * 0.009, p - rn * 0.003 + un * 0.009])
            st_rings.append(list(st_rings[0]))
            parts.append(bcr.make_lofted_tube(f"RiotKneeStrap_{side}_{sz:.2f}", st_rings, closed_ends=False, mat=mat_rubber, uv_scale=4.0))
    return parts


def build_zombie_riot_v2_assembly(bcr_mod, tex_dir):
    """
    Builds Character-Pipeline v2 Zombie Riot (1.82m stocky quarantine guard):
      - Dark navy Einsatz-Uniform + cargo thigh pockets + rubberized knee pads + heavy boots + tactical gloves.
      - German ballistic Einsatzhelm with rear neck guard, hinge pucks & half-raised dark polycarbonate visor.
      - Heavy CC0 SWAT-based ballistic vest with stand-up throat collar, 4 mag pouches, chest pouches,
        deltoid shoulder pads, yellow-grey civil-defense reflective stripe & Compressed_UnderVest ShapeKey!
    """
    import char_v2_raiders as rv2

    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    target_h = 1.82
    body_ref, rig = create_mpfb_human_keep_helpers(get_zombie_riot_macro(), target_height=target_h)
    rig.name = "Char_Zombie_Riot_Rig"
    body_ref.name = "_RefBody_Riot"
    bcr_mod.set_smooth(body_ref, True)

    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z
    eye_z = rig.data.bones["mixamorig:LeftEye"].head_local.z

    suit_obj, suit_dir = load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit05", "Clothes")
    boots_obj, _ = load_mpfb_mhclo(body_ref, "clothes", "toigo_ankle_boots_male", "Clothes")
    gloves_obj, _ = load_mpfb_mhclo(body_ref, "clothes", "toigo_gloves_short", "Clothes")

    # Head only (gloves cover hands, helmet covers crown!) — 0% face decimation!
    head_obj, _hands_unused = _extract_zombie_head_and_limbs(
        bcr_mod, body_ref, rig, name_prefix="L0_Riot",
        collar_z=neck_z - 0.14, include_forearms=False, limb_decimate_ratio=0.15,
    )
    bpy.data.objects.remove(_hands_unused, do_unlink=True)
    # Trim strictly upper scalp crown inside helmet (keep forehead/brows/ears intact!)
    bm_hc = bmesh.new()
    bm_hc.from_mesh(head_obj.data)
    del_hc = [f for f in bm_hc.faces if f.calc_center_median().z > eye_z + 0.068]
    if del_hc:
        bmesh.ops.delete(bm_hc, geom=del_hc, context="FACES")
    orph_hc = [v for v in bm_hc.verts if len(v.link_faces) == 0]
    if orph_hc:
        bmesh.ops.delete(bm_hc, geom=orph_hc, context="VERTS")
    bm_hc.to_mesh(head_obj.data)
    bm_hc.free()
    head_obj.data.update()

    eyebrows_obj = _create_eyebrows_mesh(bcr_mod, body_ref, rig, tex_dir, "Riot_Eyebrows")

    jacket_obj, shirt_obj, pants_obj = _split_casualsuit05_for_walker(suit_obj)
    for obj_opt, ratio in ((jacket_obj, 0.30), (shirt_obj, 0.30), (pants_obj, 0.32), (boots_obj, 0.14), (gloves_obj, 0.14)):
        for m in list(obj_opt.modifiers):
            obj_opt.modifiers.remove(m)
        obj_opt.parent = None
        bcr_mod.decimate_mesh(obj_opt, ratio=ratio)
        bcr_mod.set_smooth(obj_opt, True)
        ensure_canonical_uvmap(obj_opt)

    rv2._trim_glove_cuffs(gloves_obj, rig, forearm_offset=0.010)
    cargo_pockets = rv2._build_cargo_pockets(bcr_mod, pants_obj)
    for cp in cargo_pockets:
        bcr_mod.apply_triplanar_uv(cp, 2.5)

    remove_helper_geometry(body_ref)

    shared = _get_shared_reused_materials(bcr_mod, tex_dir)
    mat_skin = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Riot_Skin", tex_dir, "T_Char_Zombie_Riot_Skin",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.76, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    mat_visor = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Riot_Visor", None, None,
        base_tint=(0.035, 0.045, 0.065, 1.0), metallic=0.22, roughness=0.22,
    )

    # Build L2 Uniform Jacket (+ inner shirt so chest is closed!) + Compressed_UnderVest ShapeKey
    uniform_top = bcr_mod.join_objects([jacket_obj, shirt_obj], "L2_Uniform_RiotJacket")
    add_compressed_undervest_shapekey(uniform_top, body_ref, default_value=0.0)

    # Build Heavy Ballistic Vest + Helmet + Knee Pads
    vest_obj, stripe_z = _build_riot_ballistic_vest(bcr_mod, uniform_top, rig)
    _sanitize_mesh_for_unity(vest_obj, merge_dist=0.0, recalc_normals=True, fix_non_manifold=True)
    mat_helmet_tmp = bpy.data.materials.new("_TmpRiotHelmet")
    helmet_core, visor_obj, helmet_trim = _build_riot_helmet_and_visor(
        bcr_mod, body_ref, rig, mat_helmet_tmp, mat_visor, shared["rubber"], shared["gunmetal"],
    )
    _sanitize_mesh_for_unity(helmet_core, merge_dist=0.0, recalc_normals=True, fix_non_manifold=True)
    _sanitize_mesh_for_unity(visor_obj, merge_dist=0.0, recalc_normals=True, fix_non_manifold=True)
    _sanitize_mesh_for_unity(helmet_trim, merge_dist=0.0, recalc_normals=True, fix_non_manifold=True)
    knee_pads = _build_riot_knee_pads(bcr_mod, pants_obj, rig, shared["rubber"])

    # L0 Head + Eyes + Eyebrows
    bcr_mod.assign_mat(head_obj, mat_skin)
    eye_parts = _build_zombie_eyeballs(bcr_mod, rig, shared["eye"])
    for sub in [head_obj, eyebrows_obj] + eye_parts:
        sub.modifiers.clear()
        sub.parent = None
    l0 = bcr_mod.join_objects([head_obj, eyebrows_obj] + eye_parts, "L0_Body_ZombieRiot")
    l0.parent = rig
    arm0 = l0.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    # Cycles PBR Bakes (Albedo 1024, AO 512, Helmet Normal 512, Vest Normal 1024!)
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    l0.hide_render = True
    for o in (vest_obj, helmet_core, visor_obj, helmet_trim):
        o.hide_render = True

    mat_uni_tmp = bpy.data.materials.new("_TmpRiotUni")
    mat_vest_tmp = bpy.data.materials.new("_TmpRiotVest")
    bcr_mod.assign_mat(uniform_top, mat_uni_tmp)
    bcr_mod.assign_mat(pants_obj, mat_uni_tmp)
    bcr_mod.assign_mat(vest_obj, mat_vest_tmp)

    ripstop_weave = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")
    cordura_weave = os.path.join(tex_dir, "T_Char_CorduraNylon_Slate_Albedo.png")

    # 1. Uniform Albedo 1024 + AO 512 (bake across TEMP COPY of jacket+pants so BOTH UV halves fill cleanly!)
    ut_tmp = uniform_top.copy()
    ut_tmp.data = uniform_top.data.copy()
    pn_tmp = pants_obj.copy()
    pn_tmp.data = pants_obj.data.copy()
    bpy.context.collection.objects.link(ut_tmp)
    bpy.context.collection.objects.link(pn_tmp)
    uni_bake_proxy = bcr_mod.join_objects([ut_tmp, pn_tmp], "_TmpRiotUniBake")
    bcr_mod.assign_mat(uni_bake_proxy, mat_uni_tmp)
    uniform_top.hide_render = True
    pants_obj.hide_render = True

    ao_u = os.path.join(tex_dir, "_tmp_ri_uni_ao.png")
    wear_u = os.path.join(tex_dir, "_tmp_ri_uni_wear.png")
    _bake_single_mesh_ao(uni_bake_proxy, ao_u, size=512, samples=16)
    _bake_3d_wear_blood_mask(
        uni_bake_proxy, wear_u, size=1024,
        chest_blood_z=(neck_z - 0.30, neck_z + 0.02), chest_blood_strength=0.68,
        cuff_blood_strength=0.35, mud_top_z=0.58, mud_strength=0.52,
    )
    bpy.data.objects.remove(uni_bake_proxy, do_unlink=True)
    uniform_top.hide_render = False
    pants_obj.hide_render = False
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Riot_Uniform", ao_u, wear_u,
        base_rgb=(0.32, 0.40, 0.52),
        mh_normal_path=None, mh_ao_path=None,
        mh_diffuse_path=None,
        weave_tex_path=ripstop_weave, size=1024, ao_size=512,
        grime_strength=0.28, edge_wear=0.18, blood_strength=0.62, use_mh_diffuse_detail=0.0,
        grime_rgb=(0.17, 0.17, 0.19), mud_rgb=(0.20, 0.18, 0.15), blood_rgb=(0.32, 0.036, 0.030),
        fade_contrast=0.30, weave_contrast=0.38,
    )

    # 2. Vest Albedo 1024 (with yellow-grey civil-defense stripe + grime + blood!) + AO 512 + MOLLE Normal 1024
    for o in (vest_obj, helmet_core, visor_obj, helmet_trim):
        o.hide_render = False
    uniform_top.hide_render = True
    pants_obj.hide_render = True
    ao_v = os.path.join(tex_dir, "_tmp_ri_vest_ao.png")
    mask_v = os.path.join(tex_dir, "_tmp_ri_vest_mask.png")
    _bake_single_mesh_ao(vest_obj, ao_v, size=512, samples=16)
    _bake_height_band_mask(vest_obj, mask_v, size=1024, stripe_z=stripe_z, molle_freq=28.0)

    v_ao_small = _load_rgba_array(ao_v, 512)[:, :, 0]
    v_ao_s_rgba = np.ones((512, 512, 4), dtype=np.float32)
    v_ao_s_rgba[:, :, :3] = np.clip(v_ao_small[:, :, None], 0.18, 1.0)
    _save_rgba_array(v_ao_s_rgba, os.path.join(tex_dir, "T_Char_Zombie_Riot_Vest_AO.png"), colorspace="Non-Color", alpha=False)

    v_ao = _load_rgba_array(ao_v, 1024)[:, :, 0]
    v_mask = _load_rgba_array(mask_v, 1024)
    stripe_m = np.clip(v_mask[:, :, 0], 0.0, 1.0)
    molle_h = v_mask[:, :, 1]
    blood_m = np.clip(v_mask[:, :, 2] * 0.85, 0.0, 0.90)
    cw_tile = _load_rgba_array(cordura_weave, 512)[:, :, 0]
    cw_arr = np.tile(cw_tile, (2, 2))

    # Crisp muted yellow-grey civil-defense reflective band calibrated for Unity URP Linear+ACES!
    vest_base = (0.37, 0.39, 0.42)
    stripe_col = (0.84, 0.78, 0.30)
    blood_col = (0.30, 0.036, 0.030)
    grime_col = (0.19, 0.18, 0.16)
    cavity = np.clip((0.84 - v_ao) / 0.60, 0.0, 1.0)
    scuff = np.clip(0.84 + 0.34 * cw_arr, 0.72, 1.18)

    v_alb = np.ones((1024, 1024, 4), dtype=np.float32)
    for c in range(3):
        col = vest_base[c] * scuff * (0.86 + 0.24 * molle_h)
        col = col * (1.0 - stripe_m * 0.88) + (stripe_col[c] * (0.82 + 0.30 * cw_arr)) * (stripe_m * 0.88)
        col = col * (0.68 + 0.32 * v_ao)
        col = col * (1.0 - cavity * 0.30) + grime_col[c] * (cavity * 0.30)
        col = col * (1.0 - blood_m) + blood_col[c] * blood_m
        v_alb[:, :, c] = np.clip(col, 0.0, 1.0)
    _save_rgba_array(v_alb, os.path.join(tex_dir, "T_Char_Zombie_Riot_Vest_Albedo.png"), colorspace="sRGB", alpha=False)

    # MOLLE + Cordura weave tangent-space Normal (1024x1024, 0x plaster!)
    v_height = np.clip(molle_h * 0.68 + cw_arr * 0.32, 0.0, 1.0)
    _generate_height_normal_png(v_height, os.path.join(tex_dir, "T_Char_Zombie_Riot_Vest_Normal.png"), strength=2.8)

    # 3. Helmet Albedo 1024 + AO 512 + Normal 512 (readable anthracite aramid shell!)
    ao_hm = os.path.join(tex_dir, "_tmp_ri_helm_ao.png")
    wear_hm = os.path.join(tex_dir, "_tmp_ri_helm_wear.png")
    _bake_single_mesh_ao(helmet_core, ao_hm, size=512, samples=16)
    _bake_3d_wear_blood_mask(
        helmet_core, wear_hm, size=1024,
        chest_blood_z=(eye_z - 0.04, eye_z + 0.14), chest_blood_strength=0.45,
        cuff_blood_strength=0.0, mud_top_z=eye_z + 0.08, mud_strength=0.35,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Riot_Helmet", ao_hm, wear_hm,
        base_rgb=(0.37, 0.39, 0.43),
        mh_normal_path=None, mh_ao_path=None, mh_diffuse_path=None,
        weave_tex_path=cordura_weave, size=1024, ao_size=512,
        grime_strength=0.28, edge_wear=0.30, blood_strength=0.50, use_mh_diffuse_detail=0.0,
        grime_rgb=(0.16, 0.15, 0.14), mud_rgb=(0.20, 0.18, 0.15), blood_rgb=(0.30, 0.036, 0.030),
        fade_contrast=0.30, weave_contrast=0.38,
    )
    # Generate 512x512 subtle micro-grain scuffed composite shell normal (0x plaster!)
    h_tile = _load_rgba_array(cordura_weave, 512)[:, :, 0]
    yy, xx = np.mgrid[0:512, 0:512].astype(np.float32) / 512.0
    scratches = 0.08 * np.sin(xx * 95.0 + yy * 38.0) * np.exp(-((np.sin(yy * 27.0) * 8.0) ** 2))
    _generate_height_normal_png(np.clip(h_tile * 0.45 + scratches, 0.0, 1.0), os.path.join(tex_dir, "T_Char_Zombie_Riot_Helmet_Normal.png"), strength=1.5)

    _remove_tmp_files(tex_dir, (
        "_tmp_ri_uni_ao.png", "_tmp_ri_uni_wear.png",
        "_tmp_ri_vest_ao.png", "_tmp_ri_vest_mask.png",
        "_tmp_ri_helm_ao.png", "_tmp_ri_helm_wear.png",
    ))
    uniform_top.hide_render = False
    pants_obj.hide_render = False
    l0.hide_render = False
    body_ref.hide_viewport = False

    # Wire final materials
    mat_uni = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Riot_Uniform", tex_dir, "T_Char_Zombie_Riot_Uniform",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.84, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    mat_vest = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Riot_Vest", tex_dir, "T_Char_Zombie_Riot_Vest",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.04, roughness=0.78, normal_strength=0.80, uv_scale=(1.0, 1.0),
    )
    mat_helmet = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Riot_Helmet", tex_dir, "T_Char_Zombie_Riot_Helmet",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.08, roughness=0.58, normal_strength=0.45, uv_scale=(1.0, 1.0),
    )

    _swap_material(uniform_top, mat_uni_tmp, mat_uni)
    _swap_material(pants_obj, mat_uni_tmp, mat_uni)
    for cp in cargo_pockets:
        bcr_mod.assign_mat(cp, mat_uni)
    _swap_material(vest_obj, mat_vest_tmp, mat_vest)
    _swap_material(helmet_core, mat_helmet_tmp, mat_helmet)
    bcr_mod.assign_mat(boots_obj, shared["boots"])
    bcr_mod.assign_mat(gloves_obj, shared["rubber"])
    for tm in (mat_uni_tmp, mat_vest_tmp, mat_helmet_tmp):
        bpy.data.materials.remove(tm)

    # Bind rigs & finalize L1..L4 meshes
    l1 = bcr_mod.join_objects([pants_obj] + cargo_pockets + knee_pads + [boots_obj, gloves_obj], "L1_Base_RiotPantsBootsGloves")
    bind_multi_bone_gear(l1, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    bind_multi_bone_gear(uniform_top, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    bind_multi_bone_gear(vest_obj, body_ref, rig, smooth_iters=3, smooth_factor=0.45)

    for hsub in (helmet_core, visor_obj, helmet_trim):
        hsub.modifiers.clear()
        hsub.parent = None
    l4_helmet = bcr_mod.join_objects([helmet_core, visor_obj, helmet_trim], "L4_Head_RiotHelmet")
    bcr_mod.bind_rigid_to_bones(l4_helmet, rig, [("mixamorig:Head", 1.0)])

    bpy.data.objects.remove(body_ref, do_unlink=True)
    meshes = [l0, l1, uniform_top, vest_obj, l4_helmet]
    total_tris = _print_poly_report("ZSE RIOT V2", meshes)
    return {"rig": rig, "meshes": meshes, "total_tris": total_tris, "char_height": target_h, "head_z": eye_z + 0.02}


# ---------------------------------------------------------------------------
# Phase 2B Assembly 5: Zombie Crawler (1.58m Compact, Ripped Knees, 1 Shoe)
# ---------------------------------------------------------------------------

def _build_lowered_hood(bcr, hoodie_obj, rig, mat_hood):
    """Models a clean bunched lowered hoodie hood resting behind the neck/upper back (+Y)."""
    neck_p = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    sp2_p = Vector(rig.data.bones["mixamorig:Spine2"].head_local)

    rows = []
    # 5 longitudinal rings softly fanning backward (+Y) and downward (-Z) from the collar seam
    for ir, (y_off, z_off, width_s, arch_h) in enumerate((
        (0.008, -0.022, 0.068, 0.010),
        (0.044, -0.020, 0.092, 0.026),
        (0.088, -0.036, 0.098, 0.032),
        (0.110, -0.072, 0.082, 0.022),
        (0.098, -0.108, 0.046, 0.006),
    )):
        row = []
        for k in range(11):
            u = (k / 10.0) * 2.0 - 1.0
            x = u * width_s
            wave = 0.006 * math.sin(u * math.pi * 2.5 + ir * 0.8)
            curve_y = y_off * (1.0 - 0.35 * u * u) + arch_h * (1.0 - u * u) * 0.65
            z = neck_p.z + z_off + 0.016 * (u * u) * (1.0 - ir / 4.0) + wave
            pt = Vector((x, neck_p.y + curve_y, z))
            # Push cleanly outside hoodie upper back so zero clipping!
            hit, loc, nrm, _ = hoodie_obj.closest_point_on_mesh(pt)
            if hit:
                out_d = (pt - Vector((0.0, sp2_p.y, sp2_p.z + 0.18))).normalized()
                if nrm.dot(out_d) < 0.0:
                    nrm = -nrm
                if (pt - loc).dot(nrm) < 0.008:
                    pt = loc + nrm * 0.008
            row.append(pt)
        rows.append(row)

    bm = bmesh.new()
    vr = [[bm.verts.new(p) for p in r] for r in rows]
    for r_i in range(len(vr) - 1):
        for j in range(10):
            bm.faces.new((vr[r_i][j], vr[r_i][j + 1], vr[r_i + 1][j + 1], vr[r_i + 1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mh = bpy.data.meshes.new("Crawler_LoweredHood_Mesh")
    bm.to_mesh(mh)
    bm.free()
    hood = bpy.data.objects.new("Crawler_LoweredHood", mh)
    bpy.context.collection.objects.link(hood)
    bcr.smooth_mesh(hood, iterations=4, factor=0.50)
    # Push outer hood shell cleanly outside hoodie_obj BEFORE inward solidify (0 self-intersection!)
    for v in hood.data.vertices:
        hit, loc, nrm, _ = hoodie_obj.closest_point_on_mesh(v.co)
        if hit:
            out_d = (v.co - Vector((0.0, sp2_p.y, sp2_p.z + 0.14))).normalized()
            if nrm.dot(out_d) < 0.0:
                nrm = -nrm
            if (v.co - loc).dot(nrm) < 0.022:
                v.co = loc + nrm * 0.022
    hood.data.update()
    bcr.add_solidify_rim(hood, thickness=0.007, offset=-1.0)
    bcr.set_smooth(hood, True)
    _smart_uv(hood, angle_deg=66.0, margin=0.03)
    bcr.assign_mat(hood, mat_hood)
    return hood


def _cut_ripped_knees_in_jeans(pants_obj, rig, body_ref):
    """Subdivides knee & left-cuff regions locally 2x, then cuts organic ragged oval tears (0 Minecraft stairs!)."""
    l_knee = Vector(rig.data.bones["mixamorig:LeftLeg"].head_local)
    r_knee = Vector(rig.data.bones["mixamorig:RightLeg"].head_local)
    l_ankle = Vector(rig.data.bones["mixamorig:LeftFoot"].head_local)

    bm = bmesh.new()
    bm.from_mesh(pants_obj.data)

    # Local 2x subdivision around front knees & left ankle cuff for silky-smooth organic tears!
    sub_edges = []
    for e in bm.edges:
        mid = (e.verts[0].co + e.verts[1].co) * 0.5
        near_knee = any(abs(mid.x - kp.x) < 0.10 and abs(mid.z - kp.z) < 0.10 and mid.y < kp.y + 0.03 for kp in (l_knee, r_knee))
        near_cuff = mid.x > 0.02 and mid.z < l_ankle.z + 0.22
        if near_knee or near_cuff:
            sub_edges.append(e)
    if sub_edges:
        bmesh.ops.subdivide_edges(bm, edges=sub_edges, cuts=1, use_grid_fill=True)

    bm.faces.ensure_lookup_table()
    del_f = []
    for f in bm.faces:
        c = f.calc_center_median()
        # Real organic ragged oval cutout at both front knees (-Y)
        for kp, seed in ((l_knee, 0.3), (r_knee, 2.1)):
            if c.y < kp.y + 0.012:
                ang = math.atan2(c.z - kp.z, c.x - kp.x) + seed
                jag = 1.0 + 0.16 * math.sin(ang * 5.0) + 0.10 * math.cos(ang * 9.0) + 0.06 * math.sin(ang * 15.0)
                rx = (c.x - kp.x) / (0.042 * jag)
                rz = (c.z - (kp.z + 0.008)) / (0.056 * jag)
                if rx * rx + rz * rz < 1.0:
                    del_f.append(f)
                    break
        # Shorter organically tattered LEFT pant cuff (+X) revealing muddy lower shin & ankle!
        ang_c = math.atan2(c.y - l_ankle.y, c.x - l_ankle.x)
        cuff_cut = l_ankle.z + 0.13 + 0.018 * math.sin(ang_c * 4.0) + 0.010 * math.cos(ang_c * 9.0)
        if c.x > 0.02 and c.z < cuff_cut:
            del_f.append(f)

    if del_f:
        bmesh.ops.delete(bm, geom=list(set(del_f)), context="FACES")
    orph = [v for v in bm.verts if len(v.link_faces) == 0]
    if orph:
        bmesh.ops.delete(bm, geom=orph, context="VERTS")

    # Smooth & gently fray boundary verts and keep clear outside knee skin
    bm.edges.ensure_lookup_table()
    b_verts = {v for e in bm.edges if len(e.link_faces) == 1 for v in e.verts}
    for _pass in range(2):
        new_pos = {}
        for v in b_verts:
            nbs = [e.other_vert(v) for e in v.link_edges if e.other_vert(v) in b_verts]
            if len(nbs) >= 2:
                avg = sum((n.co for n in nbs), Vector((0.0, 0.0, 0.0))) / float(len(nbs))
                new_pos[v] = v.co * 0.55 + avg * 0.45
        for v, co in new_pos.items():
            v.co = co
    for v in b_verts:
        for kp in (l_knee, r_knee):
            if v.co.y < kp.y + 0.025 and abs(v.co.z - kp.z) < 0.09 and abs(v.co.x - kp.x) < 0.08:
                hit, loc, nrm, _ = body_ref.closest_point_on_mesh(v.co)
                if hit and (v.co - loc).dot(nrm) < 0.007:
                    v.co = loc + nrm * 0.007

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(pants_obj.data)
    bm.free()
    pants_obj.data.update()


def build_zombie_crawler_v2_assembly(bcr_mod, tex_dir):
    """
    Builds Character-Pipeline v2 Zombie Crawler (1.58m compact/wiry):
      - Torn dark brown hoodie with elbow-ripped sleeves & modeled lowered hood on back.
      - Dirty jeans with REAL polygon cutouts at BOTH knees + torn shorter left cuff!
      - Asymmetric footwear: RIGHT foot (-X) wears worn sneaker (shoes06); LEFT foot (+X) BARE/MUDDY!
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    target_h = 1.58
    body_ref, rig = create_mpfb_human_keep_helpers(get_zombie_crawler_macro(), target_height=target_h)
    rig.name = "Char_Zombie_Crawler_Rig"
    body_ref.name = "_RefBody_Crawler"
    bcr_mod.set_smooth(body_ref, True)

    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z
    eye_z = rig.data.bones["mixamorig:LeftEye"].head_local.z
    l_knee = Vector(rig.data.bones["mixamorig:LeftLeg"].head_local)
    r_knee = Vector(rig.data.bones["mixamorig:RightLeg"].head_local)
    l_ankle = Vector(rig.data.bones["mixamorig:LeftFoot"].head_local)

    hoodie_obj, hoodie_dir = load_mpfb_mhclo(body_ref, "clothes", "toigo_fisherman_sweater", "Clothes")
    suit2_obj, suit2_dir = load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit02", "Clothes")
    sneaker_obj, _ = load_mpfb_mhclo(body_ref, "clothes", "shoes06", "Clothes")
    hair_obj, hair_dir = load_mpfb_mhclo(body_ref, "hair", "cortu_short_messy_hair", "Hair")

    # Extract 0% decimated Head/Neck only (forearms extracted UNMASKED below so elbows never vanish!)
    head_obj, _arms_masked_unused = _extract_zombie_head_and_limbs(
        bcr_mod, body_ref, rig, name_prefix="L0_Crawler",
        collar_z=neck_z - 0.14, include_forearms=False, limb_decimate_ratio=0.18,
    )
    bpy.data.objects.remove(_arms_masked_unused, do_unlink=True)

    _top_unused, pants_obj = _split_suit_islands(suit2_obj, "Crawler_Suit", split_z=0.45)
    bpy.data.objects.remove(_top_unused, do_unlink=True)

    for obj_opt in (hoodie_obj, pants_obj, sneaker_obj):
        for m in list(obj_opt.modifiers):
            obj_opt.modifiers.remove(m)
        obj_opt.parent = None

    # Strip socks & filter shoes06 strictly to RIGHT foot (x < 0.0)!
    _split_sneakers_socks(sneaker_obj)
    bm_sn = bmesh.new()
    bm_sn.from_mesh(sneaker_obj.data)
    del_left_shoe = [v for v in bm_sn.verts if v.co.x > 0.0]
    if del_left_shoe:
        bmesh.ops.delete(bm_sn, geom=del_left_shoe, context="VERTS")
    bm_sn.to_mesh(sneaker_obj.data)
    bm_sn.free()
    sneaker_obj.data.update()

    # Optimize hoodie & single sneaker gently; keep pants dense BEFORE cutting smooth knee ovals!
    for obj_opt, ratio in ((hoodie_obj, 0.30), (sneaker_obj, 0.16)):
        bcr_mod.decimate_mesh(obj_opt, ratio=ratio)
        bcr_mod.set_smooth(obj_opt, True)
        ensure_canonical_uvmap(obj_opt)

    # Torn elbow-length sleeves (fine subdivided organic cloth fray!)
    _fray_sleeve_rag(hoodie_obj, rig, "Left", proj_t_cut=0.16, amplitude=0.007, flare=0.0015, seed=0.6)
    _fray_sleeve_rag(hoodie_obj, rig, "Right", proj_t_cut=0.18, amplitude=0.007, flare=0.0015, seed=2.2)
    _fray_garment_hem(hoodie_obj, z_max=neck_z - 0.42, amplitude=0.011, radial_flare=0.002, seed_phase=1.8)

    # Remove HelperGeometry NOW so we can extract unmasked Forearms+Hands, Knees & Bare Left Foot!
    remove_helper_geometry(body_ref)

    arm_axes = []
    for side in ("Left", "Right"):
        p0 = Vector(rig.data.bones[f"mixamorig:{side}ForeArm"].head_local)
        p1 = Vector(rig.data.bones[f"mixamorig:{side}Hand"].head_local)
        d = p1 - p0
        arm_axes.append((p0, d.normalized(), max(1e-4, d.length), 1.0 if side == "Left" else -1.0))

    def _is_bare_arms_knees_or_left_foot(c, _f):
        # Both bare forearms & hands (starting above elbow so ZERO gap under ripped sleeves!)
        for p0, u, length, sgn in arm_axes:
            if c.x * sgn > 0.20:
                proj = (c - p0).dot(u) / length
                rad = (c - (p0 + u * (proj * length))).length
                if proj >= -0.18 and rad < 0.095:
                    return True
                if proj > 0.85 and rad < 0.14:
                    return True
        # Bare/muddy LEFT foot + lower shin
        if c.x > 0.01 and c.z < l_ankle.z + 0.22:
            return True
        # Both bare scraped knees
        for kp in (l_knee, r_knee):
            if c.y < kp.y + 0.036 and (c - kp).length < 0.098:
                return True
        return False

    arms_knees_foot_obj = _extract_unmasked_body_parts(
        bcr_mod, body_ref, rig, "L0_Crawler_Limbs", _is_bare_arms_knees_or_left_foot, decimate_ratio=0.115,
    )

    # Weld seams BEFORE knee-cut & sanitize/triangulate AFTER (0 thigh slits, 0 Unity n-gons!)
    bm_cd = bmesh.new()
    bm_cd.from_mesh(pants_obj.data)
    bmesh.ops.remove_doubles(bm_cd, verts=bm_cd.verts, dist=0.0015)
    bm_cd.to_mesh(pants_obj.data)
    bm_cd.free()
    pants_obj.data.update()

    # Cut organic ragged knee ovals & left cuff on locally-subdivided jeans (NO heavy post-decimate!)
    _cut_ripped_knees_in_jeans(pants_obj, rig, body_ref)
    _sanitize_mesh_for_unity(pants_obj, merge_dist=0.0008, recalc_normals=False)
    bcr_mod.set_smooth(pants_obj, True)
    ensure_canonical_uvmap(pants_obj)
    _fray_garment_hem(pants_obj, z_max=0.15, amplitude=0.008, radial_flare=0.0015, seed_phase=0.9)
    _tuck_waist_under_sweater(pants_obj, hoodie_obj, body_ref)
    _sanitize_mesh_for_unity(hoodie_obj, merge_dist=0.0, recalc_normals=False)

    # Hair (512x512 alpha!) & Eyebrows
    _prepare_straggly_zombie_hair(
        bcr_mod, hair_obj, hair_dir, rig, tex_dir,
        "T_Char_Zombie_Crawler_Hair_Albedo.png",
        tint_rgb=(0.17, 0.14, 0.11), keep_fraction=1.0, island_seed=23, tex_size=512,
    )
    mat_hair = _create_hair_alpha_material(
        bcr_mod, "Mat_Char_Zombie_Crawler_Hair", tex_dir, "T_Char_Zombie_Crawler_Hair"
    )
    bcr_mod.assign_mat(hair_obj, mat_hair)
    eyebrows_obj = _create_eyebrows_mesh(bcr_mod, body_ref, rig, tex_dir, "Crawler_Eyebrows")

    # Build L0 (Head + Forearms/Hands + Both Knees + Bare Left Foot + Eyes + Hair + Brows)
    shared = _get_shared_reused_materials(bcr_mod, tex_dir)
    mat_skin = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Crawler_Skin", tex_dir, "T_Char_Zombie_Crawler_Skin",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.78, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    bcr_mod.assign_mat(head_obj, mat_skin)
    bcr_mod.assign_mat(arms_knees_foot_obj, mat_skin)
    eye_parts = _build_zombie_eyeballs(bcr_mod, rig, shared["eye"])

    for sub in [head_obj, arms_knees_foot_obj, hair_obj, eyebrows_obj] + eye_parts:
        sub.modifiers.clear()
        sub.parent = None
    l0 = bcr_mod.join_objects([head_obj, arms_knees_foot_obj, hair_obj, eyebrows_obj] + eye_parts, "L0_Body_ZombieCrawler")
    l0.parent = rig
    arm0 = l0.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    # Modeled lowered hood behind neck
    mat_tmp_h = bpy.data.materials.new("_TmpCrawlerHoodie")
    mat_tmp_j = bpy.data.materials.new("_TmpCrawlerJeans")
    lowered_hood = _build_lowered_hood(bcr_mod, hoodie_obj, rig, mat_tmp_h)

    # Bake Hoodie + Hood & Jeans (Albedo 1024, AO 512)
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    l0.hide_render = True
    lowered_hood.hide_render = True
    bcr_mod.assign_mat(hoodie_obj, mat_tmp_h)
    bcr_mod.assign_mat(pants_obj, mat_tmp_j)

    knit_weave = os.path.join(tex_dir, "T_Char_KnitWool_Charcoal_Albedo.png")
    ripstop_weave = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")

    ao_h = os.path.join(tex_dir, "_tmp_c_hoodie_ao.png")
    wear_h = os.path.join(tex_dir, "_tmp_c_hoodie_wear.png")
    _bake_single_mesh_ao(hoodie_obj, ao_h, size=512, samples=16)
    _bake_3d_wear_blood_mask(
        hoodie_obj, wear_h, size=1024,
        chest_blood_z=(neck_z - 0.34, neck_z + 0.02), chest_blood_strength=0.72,
        cuff_blood_strength=0.80, mud_top_z=neck_z - 0.32, mud_strength=0.68,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Crawler_Hoodie", ao_h, wear_h,
        base_rgb=(0.42, 0.34, 0.27),
        mh_normal_path=None, mh_ao_path=None, mh_diffuse_path=os.path.join(hoodie_dir, "shirt-knit.png"),
        weave_tex_path=knit_weave, size=1024, ao_size=512,
        grime_strength=0.40, edge_wear=0.26, blood_strength=0.70, use_mh_diffuse_detail=0.22,
        grime_rgb=(0.18, 0.15, 0.12), mud_rgb=(0.20, 0.17, 0.13), blood_rgb=(0.32, 0.036, 0.030),
        fade_contrast=0.30, weave_contrast=0.38,
    )

    ao_j = os.path.join(tex_dir, "_tmp_c_jeans_ao.png")
    wear_j = os.path.join(tex_dir, "_tmp_c_jeans_wear.png")
    _bake_single_mesh_ao(pants_obj, ao_j, size=512, samples=16)
    _bake_3d_wear_blood_mask(
        pants_obj, wear_j, size=1024,
        chest_blood_z=(l_knee.z - 0.10, l_knee.z + 0.14), chest_blood_strength=0.82,
        cuff_blood_strength=0.25, mud_top_z=l_knee.z + 0.18, mud_strength=0.68,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Crawler_Jeans", ao_j, wear_j,
        base_rgb=(0.37, 0.44, 0.53),
        mh_normal_path=None, mh_ao_path=os.path.join(suit2_dir, "male_casualsuit02_ao.png"),
        mh_diffuse_path=os.path.join(suit2_dir, "male_casualsuit02_diffuse.png"),
        weave_tex_path=ripstop_weave, size=1024, ao_size=512,
        grime_strength=0.30, edge_wear=0.22, blood_strength=0.74, use_mh_diffuse_detail=0.24,
        grime_rgb=(0.19, 0.17, 0.14), mud_rgb=(0.22, 0.19, 0.14), blood_rgb=(0.32, 0.036, 0.030),
        fade_contrast=0.30, weave_contrast=0.38,
    )

    _remove_tmp_files(tex_dir, ("_tmp_c_hoodie_ao.png", "_tmp_c_hoodie_wear.png", "_tmp_c_jeans_ao.png", "_tmp_c_jeans_wear.png"))
    lowered_hood.hide_render = False
    l0.hide_render = False
    body_ref.hide_viewport = False

    mat_hoodie = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Crawler_Hoodie", tex_dir, "T_Char_Zombie_Crawler_Hoodie",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.90, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    mat_jeans = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Crawler_Jeans", tex_dir, "T_Char_Zombie_Crawler_Jeans",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.88, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    _swap_material(hoodie_obj, mat_tmp_h, mat_hoodie)
    _swap_material(lowered_hood, mat_tmp_h, mat_hoodie)
    _swap_material(pants_obj, mat_tmp_j, mat_jeans)
    bcr_mod.assign_mat(sneaker_obj, shared["sneaker"])
    bpy.data.materials.remove(mat_tmp_h)
    bpy.data.materials.remove(mat_tmp_j)

    l1 = bcr_mod.join_objects([pants_obj, sneaker_obj], "L1_Base_CrawlerJeansSneakerR")
    bind_multi_bone_gear(l1, body_ref, rig, smooth_iters=3, smooth_factor=0.45)

    hoodie_joined = bcr_mod.join_objects([hoodie_obj, lowered_hood], "L2_Hoodie_ZombieCrawler")
    bind_multi_bone_gear(hoodie_joined, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    bpy.data.objects.remove(body_ref, do_unlink=True)
    meshes = [l0, l1, hoodie_joined]
    total_tris = _print_poly_report("ZSE CRAWLER V2", meshes)
    return {"rig": rig, "meshes": meshes, "total_tris": total_tris, "char_height": target_h, "head_z": eye_z + 0.01}


# ---------------------------------------------------------------------------
# Phase 2B Assembly 6: Zombie Bruiser (1.96m Massive Workshop Hulk)
# ---------------------------------------------------------------------------

def _build_bruiser_toolbelt_and_tools(bcr, coveralls_obj, rig, mat_belt, mat_metal):
    """
    Builds wide worn leather tool belt conformed via 36 radial raycasts around waist,
    large gunmetal frame buckle, 2 thick 3D leather pouches, right-hip steel wrench,
    and left-hip claw hammer!
    """
    waist_z = rig.data.bones["mixamorig:Hips"].head_local.z + 0.025
    hips_cy = rig.data.bones["mixamorig:Hips"].head_local.y
    n_seg = 36
    belt_pts = []
    for i in range(n_seg):
        az = 2.0 * math.pi * i / n_seg
        rd = Vector((math.cos(az), math.sin(az), 0.0)).normalized()
        hit, loc, _nrm, _ = coveralls_obj.ray_cast(Vector((0.0, hips_cy, waist_z)) + rd * 0.48, -rd)
        if hit:
            belt_pts.append(loc + rd * 0.008)
        else:
            belt_pts.append(Vector((rd.x * 0.23, hips_cy + rd.y * 0.17, waist_z)))

    b_rings = []
    hh = 0.036  # 7.2cm tall rugged leather belt!
    ht = 0.009
    for p in belt_pts:
        rn = Vector((p.x, p.y - hips_cy, 0.0)).normalized()
        un = Vector((0.0, 0.0, 1.0))
        b_rings.append([p - rn * ht - un * hh, p + rn * ht - un * hh, p + rn * ht + un * hh, p - rn * ht + un * hh])
    b_rings.append(list(b_rings[0]))
    belt_strap = bcr.make_lofted_tube("Bruiser_ToolBeltStrap", b_rings, closed_ends=False, uv_scale=3.0)
    _smart_uv(belt_strap, angle_deg=60.0, margin=0.025)

    # Measure front (-Y) and outer hip (-X/+X) anchor points directly on the belt
    front_p = min((p for p in belt_pts if abs(p.x) < 0.05), key=lambda p: p.y)
    r_hip_p = min(belt_pts, key=lambda p: p.x)  # Right hip = -X
    l_hip_p = max(belt_pts, key=lambda p: p.x)  # Left hip = +X

    metal_parts = []
    # Large front steel buckle
    buckle = _beveled_box_p05(bcr, "Bruiser_BeltBuckle", (0.088, 0.022, 0.084), loc=(0.0, front_p.y - 0.012, waist_z), bevel=0.006, mat=mat_metal)
    buckle_pin = _beveled_box_p05(bcr, "Bruiser_BeltPin", (0.012, 0.028, 0.052), loc=(0.0, front_p.y - 0.016, waist_z), bevel=0.002, mat=mat_metal)
    metal_parts.extend([buckle, buckle_pin])

    # Two heavy contoured leather tool pouches on right (-X) and left (+X) hips + loops
    leather_parts = [belt_strap]
    for sign, hp, side in ((-1.0, r_hip_p, "R"), (1.0, l_hip_p, "L")):
        px = hp.x + sign * 0.024
        py = hips_cy - 0.048
        pouch_main = _beveled_box_p05(bcr, f"Bruiser_Pouch_{side}", (0.056, 0.132, 0.155), loc=(px, py, waist_z - 0.072), rot=(0.0, sign * -0.06, 0.0), bevel=0.010, segments=1)
        pouch_front = _beveled_box_p05(bcr, f"Bruiser_PouchMini_{side}", (0.032, 0.098, 0.105), loc=(px + sign * 0.030, py - 0.006, waist_z - 0.088), rot=(0.0, sign * -0.06, 0.0), bevel=0.008, segments=1)
        loop_t = _beveled_box_p05(bcr, f"Bruiser_ToolLoop_{side}", (0.044, 0.058, 0.032), loc=(hp.x + sign * 0.028, hips_cy + 0.065, waist_z - 0.014), bevel=0.005, segments=1)
        leather_parts.extend([pouch_main, pouch_front, loop_t])

    # 3D Open-End Steel Wrench hanging in RIGHT-hip loop (-X)
    wx = r_hip_p.x - 0.038
    wy = hips_cy + 0.065
    w_shaft = _beveled_box_p05(bcr, "Bruiser_WrenchShaft", (0.012, 0.028, 0.275), loc=(wx, wy, waist_z - 0.115), bevel=0.003, mat=mat_metal)
    w_jaw_l = _beveled_box_p05(bcr, "Bruiser_WrenchJawL", (0.014, 0.022, 0.052), loc=(wx, wy - 0.024, waist_z + 0.042), rot=(0.25, 0.0, 0.0), bevel=0.003, mat=mat_metal)
    w_jaw_r = _beveled_box_p05(bcr, "Bruiser_WrenchJawR", (0.014, 0.022, 0.052), loc=(wx, wy + 0.024, waist_z + 0.042), rot=(-0.25, 0.0, 0.0), bevel=0.003, mat=mat_metal)
    w_head = _beveled_box_p05(bcr, "Bruiser_WrenchBase", (0.014, 0.058, 0.032), loc=(wx, wy, waist_z + 0.018), bevel=0.004, mat=mat_metal)
    metal_parts.extend([w_shaft, w_jaw_l, w_jaw_r, w_head])

    # 3D Claw Hammer hanging in LEFT-hip loop (+X): wood/leather handle + steel head
    hx = l_hip_p.x + 0.038
    hy = hips_cy + 0.065
    h_handle = _beveled_box_p05(bcr, "Bruiser_HammerHandle", (0.022, 0.034, 0.305), loc=(hx, hy, waist_z - 0.130), bevel=0.006)
    h_head = _beveled_box_p05(bcr, "Bruiser_HammerHead", (0.034, 0.128, 0.036), loc=(hx, hy - 0.006, waist_z + 0.026), bevel=0.005, mat=mat_metal)
    h_claw = _beveled_box_p05(bcr, "Bruiser_HammerClaw", (0.028, 0.056, 0.020), loc=(hx, hy + 0.064, waist_z + 0.014), rot=(0.45, 0.0, 0.0), bevel=0.004, mat=mat_metal)
    leather_parts.append(h_handle)
    metal_parts.extend([h_head, h_claw])

    leather_joined = bcr.join_objects(leather_parts, "Bruiser_ToolBelt_Leather")
    _smart_uv(leather_joined, angle_deg=60.0, margin=0.025)
    metal_joined = bcr.join_objects(metal_parts, "Bruiser_ToolBelt_Metal")
    bcr.assign_mat(metal_joined, mat_metal)
    return leather_joined, metal_joined, waist_z


def _build_bruiser_safety_harness(bcr, coveralls_obj, rig, waist_z, mat_metal):
    """
    Builds worn yellow-grey safety harness conformed via outside-in raycast:
      - Front 2 vertical straps (belt -> over shoulders)
      - Back X-crossed diagonal straps (left shoulder -> right belt, right shoulder -> left belt!)
      - Horizontal front chest cross-strap + 3 gunmetal adjuster buckles!
    """
    neck_p = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    sp2_z = rig.data.bones["mixamorig:Spine2"].head_local.z
    sh_z = neck_p.z - 0.055
    chest_z = sp2_z + 0.165

    straps = []
    # 2 CONTINUOUS straps: front belt -> chest -> OVER shoulders -> diagonal X across back -> opposite rear belt!
    for sign, side in ((1.0, "L2R"), (-1.0, "R2L")):
        guides = [
            (Vector(( sign * 0.116, -0.18, waist_z + 0.02)),  Vector((0.0, -1.0,  0.0)), True),
            (Vector(( sign * 0.122, -0.19, waist_z + 0.16)),  Vector((0.0, -1.0,  0.0)), True),
            (Vector(( sign * 0.126, -0.19, chest_z)),         Vector((0.0, -1.0,  0.0)), True),
            (Vector(( sign * 0.128, -0.16, sh_z - 0.05)),     Vector((0.0, -0.82, 0.56)), True),
            (Vector(( sign * 0.126, -0.09, sh_z + 0.02)),     Vector((0.0, -0.45, 0.89)), True),
            (Vector(( sign * 0.124, -0.01, sh_z + 0.05)),     Vector((0.0,  0.0,  1.0)), True),
            (Vector(( sign * 0.122,  0.07, sh_z + 0.03)),     Vector((0.0,  0.42, 0.90)), True),
            (Vector(( sign * 0.118,  0.14, sh_z - 0.04)),     Vector((0.0,  0.80, 0.60)), True),
            (Vector(( sign * 0.082,  0.18, chest_z + 0.02)),  Vector((0.0,  1.0,  0.0)), True),
            (Vector(( 0.0,           0.19, chest_z - 0.09)),  Vector((0.0,  1.0,  0.0)), True),
            (Vector((-sign * 0.078,  0.19, waist_z + 0.18)),  Vector((0.0,  1.0,  0.0)), True),
            (Vector((-sign * 0.116,  0.17, waist_z + 0.02)),  Vector((0.0,  1.0,  0.0)), True),
        ]
        straps.append(_make_conformed_strap(
            bcr, coveralls_obj, guides, f"Bruiser_StrapFull_{side}",
            half_width=0.022, half_thick=0.0048, offset_extra=0.0120 if sign > 0 else 0.0100,
        ))

    # Horizontal front chest cross-strap
    chest_guides = [
        (Vector((-0.132, -0.19, chest_z)), Vector((0.0, -1.0, 0.0)), True),
        (Vector((-0.065, -0.20, chest_z)), Vector((0.0, -1.0, 0.0)), True),
        (Vector(( 0.0,   -0.21, chest_z)), Vector((0.0, -1.0, 0.0)), True),
        (Vector(( 0.065, -0.20, chest_z)), Vector((0.0, -1.0, 0.0)), True),
        (Vector(( 0.132, -0.19, chest_z)), Vector((0.0, -1.0, 0.0)), True),
    ]
    straps.append(_make_conformed_strap(bcr, coveralls_obj, chest_guides, "Bruiser_StrapChest", half_width=0.020, half_thick=0.0052, offset_extra=0.0062))

    harness_joined = bcr.join_objects(straps, "L3_Harness_Bruiser")
    # Post-join vertex clearance push over shoulder blades (0% coveralls poke-through!)
    torso_c = Vector((0.0, rig.data.bones["mixamorig:Spine2"].head_local.y, chest_z))
    for v in harness_joined.data.vertices:
        hit, loc, nrm, _ = coveralls_obj.closest_point_on_mesh(v.co)
        if hit:
            out_d = (v.co - torso_c).normalized()
            if nrm.dot(out_d) < 0.0:
                nrm = -nrm
            if (v.co - loc).dot(nrm) < 0.0085:
                v.co = loc + nrm * 0.0085
    harness_joined.data.update()
    _smart_uv(harness_joined, angle_deg=60.0, margin=0.025)

    # Compact steel adjuster buckles on chest strap & front vertical straps
    buckles = []
    for bx, bz, bw, bh, nm in (
        (-0.130, chest_z + 0.068, 0.054, 0.036, "R"),
        ( 0.130, chest_z + 0.068, 0.054, 0.036, "L"),
        ( 0.0,   chest_z,         0.044, 0.050, "C"),
    ):
        hit, loc, _nrm, _ = harness_joined.ray_cast(Vector((bx, -0.45, bz)), Vector((0.0, 1.0, 0.0)))
        by = (loc.y - 0.004) if hit else -0.21
        buckles.append(_beveled_box_p05(bcr, f"Bruiser_HarnessBuckle_{nm}", (bw, 0.015, bh), loc=(bx, by, bz), bevel=0.003, mat=mat_metal))
    buckles_joined = bcr.join_objects(buckles, "Bruiser_HarnessBuckles")
    bcr.assign_mat(buckles_joined, mat_metal)
    return harness_joined, buckles_joined


def build_zombie_bruiser_v2_assembly(bcr_mod, tex_dir):
    """
    Builds Character-Pipeline v2 Zombie Bruiser (1.96m massive broad-shouldered workshop hulk):
      - Oil-stained dark navy mechanic coveralls (male_casualsuit03 collared shirt + pants, stripes ignored!).
      - LEFT sleeve (+X) jaggedly ripped off above elbow showing thick muscular bloody/oily arm!
      - Heavy steel-toe boots (toigo_ankle_boots_male), short greasy dark-brown hair (512 alpha).
      - Wide worn leather tool belt + gunmetal buckle + 2 heavy 3D pouches + wrench + claw hammer!
      - Worn oil-stained yellow-grey safety harness (front vertical + chest bar + back X-cross + buckles)!
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(tex_dir, exist_ok=True)

    target_h = 1.96
    body_ref, rig = create_mpfb_human_keep_helpers(get_zombie_bruiser_macro(), target_height=target_h)
    rig.name = "Char_Zombie_Bruiser_Rig"
    body_ref.name = "_RefBody_Bruiser"
    bcr_mod.set_smooth(body_ref, True)

    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z
    eye_z = rig.data.bones["mixamorig:LeftEye"].head_local.z
    l_arm = Vector(rig.data.bones["mixamorig:LeftArm"].head_local)
    l_ha = Vector(rig.data.bones["mixamorig:LeftHand"].head_local)

    suit_obj, suit_dir = load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit03", "Clothes")
    boots_obj, _ = load_mpfb_mhclo(body_ref, "clothes", "toigo_ankle_boots_male", "Clothes")
    hair_obj, hair_dir = load_mpfb_mhclo(body_ref, "hair", "cortu_short_messy_hair", "Hair")

    # Head/neck (0% face decimate!) + bare right hand
    head_obj, rhand_obj = _extract_zombie_head_and_limbs(
        bcr_mod, body_ref, rig, name_prefix="L0_Bruiser",
        collar_z=neck_z - 0.16, include_forearms=False, limb_decimate_ratio=0.11,
    )

    top_obj, pants_obj = _split_suit_islands(suit_obj, "Bruiser_Suit", split_z=0.45)
    for obj_opt, ratio in ((top_obj, 0.48), (pants_obj, 0.58), (boots_obj, 0.12)):
        for m in list(obj_opt.modifiers):
            obj_opt.modifiers.remove(m)
        obj_opt.parent = None
        bcr_mod.decimate_mesh(obj_opt, ratio=ratio)
        bcr_mod.set_smooth(obj_opt, True)
        ensure_canonical_uvmap(obj_opt)
    boots_obj.name = "L1_Boots_Bruiser"

    # Rip LEFT sleeve (+X) finely off above elbow (removes floating wrist cuff & big sawtooth!)
    _fray_sleeve_rag(top_obj, rig, "Left", proj_t_cut=0.56, use_upper_arm=True, amplitude=0.007, flare=0.0015, seed=1.4)

    # Guarantee OUTWARD normals on top_obj & pants_obj (fixes black Cycles AO bake on Bruiser shirt!)
    for check_o in (top_obj, pants_obj):
        bm_n = bmesh.new()
        bm_n.from_mesh(check_o.data)
        bm_n.faces.ensure_lookup_table()
        out_dots = 0.0
        for f in bm_n.faces:
            c = f.calc_center_median()
            rad = Vector((c.x, c.y, 0.0))
            if rad.length > 0.04:
                out_dots += f.normal.dot(rad.normalized())
        if out_dots < 0.0:
            bmesh.ops.reverse_faces(bm_n, faces=bm_n.faces)
            bm_n.to_mesh(check_o.data)
            check_o.data.update()
        bm_n.free()

    # Rugged cropped messy dark-brown hair (cortu_short_messy_hair, 512x512 alpha!)
    _prepare_straggly_zombie_hair(
        bcr_mod, hair_obj, hair_dir, rig, tex_dir,
        "T_Char_Zombie_Bruiser_Hair_Albedo.png",
        tint_rgb=(0.095, 0.080, 0.065), keep_fraction=1.0, island_seed=31, tex_size=512,
    )
    # Gently tame upper spikes downward so Bruiser reads rugged/stocky instead of teen bangs
    for v in hair_obj.data.vertices:
        if v.co.z > eye_z + 0.09:
            v.co.z -= 0.006
    hair_obj.data.update()
    mat_hair = _create_hair_alpha_material(
        bcr_mod, "Mat_Char_Zombie_Bruiser_Hair", tex_dir, "T_Char_Zombie_Bruiser_Hair"
    )
    bcr_mod.assign_mat(hair_obj, mat_hair)
    eyebrows_obj = _create_eyebrows_mesh(bcr_mod, body_ref, rig, tex_dir, "Bruiser_Eyebrows")

    remove_helper_geometry(body_ref)

    # Extract FULL massive muscular bare LEFT arm (from mid-bicep down to hand!) from unmasked body_ref
    l_dir = (l_ha - l_arm).normalized()
    l_len = max(0.1, (l_ha - l_arm).length)
    def _is_left_arm(c, _f):
        if c.x < l_arm.x * 0.85:
            return False
        proj = (c - l_arm).dot(l_dir) / l_len
        return proj >= 0.24

    larm_obj = _extract_unmasked_body_parts(
        bcr_mod, body_ref, rig, "L0_Bruiser_LeftArm", _is_left_arm, decimate_ratio=0.10,
    )
    # Remove duplicate left-hand faces from rhand_obj so zero double-mesh z-fighting on left hand!
    bm_rh = bmesh.new()
    bm_rh.from_mesh(rhand_obj.data)
    del_lh = [f for f in bm_rh.faces if f.calc_center_median().x > 0.0]
    if del_lh:
        bmesh.ops.delete(bm_rh, geom=del_lh, context="FACES")
    orph_rh = [v for v in bm_rh.verts if len(v.link_faces) == 0]
    if orph_rh:
        bmesh.ops.delete(bm_rh, geom=orph_rh, context="VERTS")
    bm_rh.to_mesh(rhand_obj.data)
    bm_rh.free()
    rhand_obj.data.update()

    # Join top + pants seamlessly as coveralls under the wide tool belt
    _tuck_waist_under_sweater(pants_obj, top_obj, body_ref)
    coveralls = bcr_mod.join_objects([top_obj, pants_obj], "L2_Coveralls_Bruiser")
    _sanitize_mesh_for_unity(coveralls, merge_dist=0.0005, recalc_normals=False)

    shared = _get_shared_reused_materials(bcr_mod, tex_dir)
    mat_skin = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Bruiser_Skin", tex_dir, "T_Char_Zombie_Bruiser_Skin",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.76, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    bcr_mod.assign_mat(head_obj, mat_skin)
    bcr_mod.assign_mat(rhand_obj, mat_skin)
    bcr_mod.assign_mat(larm_obj, mat_skin)
    eye_parts = _build_zombie_eyeballs(bcr_mod, rig, shared["eye"])

    for sub in [head_obj, rhand_obj, larm_obj, hair_obj, eyebrows_obj] + eye_parts:
        sub.modifiers.clear()
        sub.parent = None
    l0 = bcr_mod.join_objects([head_obj, rhand_obj, larm_obj, hair_obj, eyebrows_obj] + eye_parts, "L0_Body_ZombieBruiser")
    l0.parent = rig
    arm0 = l0.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True

    # Build Tool Belt + Tools & Safety Harness
    mat_tmp_cov = bpy.data.materials.new("_TmpBruiserCov")
    mat_tmp_belt = bpy.data.materials.new("_TmpBruiserBelt")
    mat_tmp_harn = bpy.data.materials.new("_TmpBruiserHarn")
    belt_leather, belt_metal, waist_z = _build_bruiser_toolbelt_and_tools(bcr_mod, coveralls, rig, mat_tmp_belt, shared["gunmetal"])
    harness_obj, harness_buckles = _build_bruiser_safety_harness(bcr_mod, coveralls, rig, waist_z, shared["gunmetal"])

    # Bake Coveralls, ToolBelt & Harness (Albedo 1024, AO 512, Coveralls Normal 1024)
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    l0.hide_render = True
    for o in (belt_leather, belt_metal, harness_obj, harness_buckles):
        o.hide_render = True
    bcr_mod.assign_mat(coveralls, mat_tmp_cov)
    bcr_mod.assign_mat(belt_leather, mat_tmp_belt)
    bcr_mod.assign_mat(harness_obj, mat_tmp_harn)

    canvas_weave = os.path.join(tex_dir, "T_Char_WaxedCanvas_Olive_Albedo.png")
    leather_weave = os.path.join(tex_dir, "T_Char_WornLeather_Rust_Albedo.png")
    cordura_weave = os.path.join(tex_dir, "T_Char_CorduraNylon_Slate_Albedo.png")

    ao_c = os.path.join(tex_dir, "_tmp_b_cov_ao.png")
    wear_c = os.path.join(tex_dir, "_tmp_b_cov_wear.png")
    _bake_single_mesh_ao(coveralls, ao_c, size=512, samples=16)
    _bake_3d_wear_blood_mask(
        coveralls, wear_c, size=1024,
        chest_blood_z=(neck_z - 0.30, neck_z + 0.02), chest_blood_strength=0.45,
        cuff_blood_strength=0.42, mud_top_z=0.95, mud_strength=0.42,
    )
    # UNIFIED readable oil-stained mechanic navy blue across BOTH shirt & pants (Unity ACES calibrated!)
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Bruiser_Coveralls", ao_c, wear_c,
        base_rgb=(0.29, 0.37, 0.49),
        mh_normal_path=os.path.join(suit_dir, "male_casualsuit03_normal.png"),
        mh_ao_path=None,
        mh_diffuse_path=None,
        weave_tex_path=canvas_weave, size=1024, ao_size=512, normal_size=1024,
        grime_strength=0.36, edge_wear=0.26, blood_strength=0.46, use_mh_diffuse_detail=0.0,
        grime_rgb=(0.14, 0.14, 0.16), mud_rgb=(0.16, 0.14, 0.12), blood_rgb=(0.30, 0.036, 0.030),
        fade_contrast=0.30, weave_contrast=0.38,
    )

    coveralls.hide_render = True
    belt_leather.hide_render = False
    ao_tb = os.path.join(tex_dir, "_tmp_b_belt_ao.png")
    wear_tb = os.path.join(tex_dir, "_tmp_b_belt_wear.png")
    _bake_single_mesh_ao(belt_leather, ao_tb, size=512, samples=16)
    _bake_3d_wear_blood_mask(
        belt_leather, wear_tb, size=1024,
        chest_blood_z=(waist_z - 0.08, waist_z + 0.06), chest_blood_strength=0.32,
        cuff_blood_strength=0.0, mud_top_z=waist_z + 0.12, mud_strength=0.58,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Bruiser_ToolBelt", ao_tb, wear_tb,
        base_rgb=(0.46, 0.31, 0.20),
        mh_normal_path=None, mh_ao_path=None, mh_diffuse_path=None,
        weave_tex_path=leather_weave, size=1024, ao_size=512,
        grime_strength=0.44, edge_wear=0.34, blood_strength=0.40, use_mh_diffuse_detail=0.0,
        grime_rgb=(0.18, 0.13, 0.09), mud_rgb=(0.18, 0.14, 0.10), blood_rgb=(0.30, 0.036, 0.030),
        fade_contrast=0.30, weave_contrast=0.38,
    )

    belt_leather.hide_render = True
    harness_obj.hide_render = False
    ao_hr = os.path.join(tex_dir, "_tmp_b_harn_ao.png")
    wear_hr = os.path.join(tex_dir, "_tmp_b_harn_wear.png")
    _bake_single_mesh_ao(harness_obj, ao_hr, size=512, samples=16)
    _bake_3d_wear_blood_mask(
        harness_obj, wear_hr, size=1024,
        chest_blood_z=(neck_z - 0.40, neck_z - 0.04), chest_blood_strength=0.45,
        cuff_blood_strength=0.0, mud_top_z=waist_z + 0.58, mud_strength=0.60,
    )
    _composite_zombie_garment_textures(
        tex_dir, "T_Char_Zombie_Bruiser_Harness", ao_hr, wear_hr,
        base_rgb=(0.62, 0.50, 0.18),
        mh_normal_path=None, mh_ao_path=None, mh_diffuse_path=None,
        weave_tex_path=cordura_weave, size=1024, ao_size=512,
        grime_strength=0.50, edge_wear=0.20, blood_strength=0.52, use_mh_diffuse_detail=0.0,
        grime_rgb=(0.20, 0.17, 0.12), mud_rgb=(0.22, 0.18, 0.13), blood_rgb=(0.32, 0.036, 0.030),
        fade_contrast=0.30, weave_contrast=0.38,
    )

    _remove_tmp_files(tex_dir, (
        "_tmp_b_cov_ao.png", "_tmp_b_cov_wear.png",
        "_tmp_b_belt_ao.png", "_tmp_b_belt_wear.png",
        "_tmp_b_harn_ao.png", "_tmp_b_harn_wear.png",
    ))
    coveralls.hide_render = False
    belt_leather.hide_render = False
    belt_metal.hide_render = False
    harness_buckles.hide_render = False
    l0.hide_render = False
    body_ref.hide_viewport = False

    mat_cov = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Bruiser_Coveralls", tex_dir, "T_Char_Zombie_Bruiser_Coveralls",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.86, normal_strength=0.82, uv_scale=(1.0, 1.0),
    )
    mat_belt = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Bruiser_ToolBelt", tex_dir, "T_Char_Zombie_Bruiser_ToolBelt",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.04, roughness=0.72, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    mat_harn = bcr_mod.get_or_create_char_material(
        "Mat_Char_Zombie_Bruiser_Harness", tex_dir, "T_Char_Zombie_Bruiser_Harness",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.82, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )

    _swap_material(coveralls, mat_tmp_cov, mat_cov)
    _swap_material(belt_leather, mat_tmp_belt, mat_belt)
    _swap_material(harness_obj, mat_tmp_harn, mat_harn)
    bcr_mod.assign_mat(boots_obj, shared["boots"])
    for tm in (mat_tmp_cov, mat_tmp_belt, mat_tmp_harn):
        bpy.data.materials.remove(tm)

    bind_multi_bone_gear(coveralls, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    bind_multi_bone_gear(boots_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    # Tool belt rigidly anchored to Hips so steel wrench & hammer NEVER bend like rubber!
    bcr_mod.bind_rigid_to_bones(belt_leather, rig, [("mixamorig:Hips", 1.0)])
    bcr_mod.bind_rigid_to_bones(belt_metal, rig, [("mixamorig:Hips", 1.0)])
    # Safety harness & buckles smoothly deform with torso via Multi-Bone DATA_TRANSFER!
    for sub in (harness_obj, harness_buckles):
        sub.modifiers.clear()
        sub.parent = None
    l3_harness = bcr_mod.join_objects([harness_obj, harness_buckles], "L3_Harness_ZombieBruiser")
    bind_multi_bone_gear(l3_harness, coveralls, rig, smooth_iters=3, smooth_factor=0.45)

    bpy.data.objects.remove(body_ref, do_unlink=True)
    meshes = [l0, coveralls, boots_obj, belt_leather, belt_metal, l3_harness]
    total_tris = _print_poly_report("ZSE BRUISER V2", meshes)
    return {"rig": rig, "meshes": meshes, "total_tris": total_tris, "char_height": target_h, "head_z": eye_z + 0.01}


# ---------------------------------------------------------------------------
# Standalone Diagnostic & Cycles Turnaround Renderer (Export-Free)
# ---------------------------------------------------------------------------

def main():
    repo_root = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="Build & preview ZSE Zombies v2 (export-free).")
    parser.add_argument("--tex", default=os.path.join(repo_root, "Assets", "_Project", "Art", "Textures", "Characters"))
    parser.add_argument("--preview", default=os.path.join(repo_root, "Docs", "Art", "Characters", "V2", "Zombies"))
    parser.add_argument("--only", default="all", choices=["walker", "runner", "all"])
    parser.add_argument("--render-previews", action="store_true")
    args = parser.parse_args(argv)

    import build_characters_rigged as bcr_mod

    if args.only in ("walker", "all"):
        res_w = build_zombie_walker_v2_assembly(bcr_mod, args.tex)
        if args.render_previews:
            bcr_mod.render_preview_views(args.preview, "Preview_Zombie_Walker", pose_frame=1)
        print(f"[DONE] Walker v2 total_tris={res_w['total_tris']}")

    if args.only in ("runner", "all"):
        res_r = build_zombie_runner_v2_assembly(bcr_mod, args.tex)
        if args.render_previews:
            bcr_mod.render_preview_views(args.preview, "Preview_Zombie_Runner", pose_frame=1)
        print(f"[DONE] Runner v2 total_tris={res_r['total_tris']}")


if __name__ == "__main__":
    main()
