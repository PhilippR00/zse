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
    get_zombie_runner_macro,
    get_zombie_walker_macro,
    remove_helper_geometry,
)
from char_v2_pipeline import (
    _bake_single_mesh_ao,
    _box_blur_2d,
    _load_rgba_array,
    _save_rgba_array,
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
    grime_strength=0.34,
    edge_wear=0.16,
    blood_strength=0.72,
    use_mh_diffuse_detail=0.22,
    add_track_stripe=False,
):
    """
    Composites Cycles UV AO + 3D spatial blood/mud mask + MakeHuman cloth fold Normal/AO
    + ZSE fabric weave into zombie PBR textures using pure Blender + NumPy (NO PIL!):
      - {out_prefix}_Albedo.png (sRGB)
      - {out_prefix}_AO.png (linear grayscale)
      - {out_prefix}_Normal.png (if mh_normal_path provided, 0x plaster!)
    """
    ao_arr = _load_rgba_array(baked_ao_path, size)[:, :, 0]
    if mh_ao_path and os.path.exists(mh_ao_path):
        mh_arr = _load_rgba_array(mh_ao_path, size)[:, :, 0]
        ao_arr = np.clip(ao_arr * 0.62 + mh_arr * 0.38, 0.16, 1.0)
    else:
        ao_arr = np.clip(ao_arr, 0.18, 1.0)

    ao_out = os.path.join(tex_dir, f"{out_prefix}_AO.png")
    ao_rgba = np.ones((size, size, 4), dtype=np.float32)
    ao_rgba[:, :, 0] = ao_arr
    ao_rgba[:, :, 1] = ao_arr
    ao_rgba[:, :, 2] = ao_arr
    _save_rgba_array(ao_rgba, ao_out, colorspace="Non-Color", alpha=False)

    wear_rgba = _load_rgba_array(wear_mask_path, size)
    blood_m = np.clip(wear_rgba[:, :, 0] * blood_strength, 0.0, 0.92)
    mud_m = np.clip(wear_rgba[:, :, 1], 0.0, 0.85)
    fade_m = wear_rgba[:, :, 2]

    # Subtle fabric weave modulation
    if weave_tex_path and os.path.exists(weave_tex_path):
        half = size // 2
        w_tile = _load_rgba_array(weave_tex_path, half)[:, :, 0]
        w_arr = np.tile(w_tile, (2, 2))
        w_mod = 0.82 + 0.36 * w_arr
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
    grime_rgb = (0.12, 0.105, 0.085)
    mud_rgb = (0.16, 0.135, 0.10)
    blood_rgb = (0.18, 0.025, 0.020)
    wear_rgb = (
        min(1.0, base_rgb[0] * 1.24 + 0.04),
        min(1.0, base_rgb[1] * 1.22 + 0.03),
        min(1.0, base_rgb[2] * 1.18 + 0.02),
    )

    for c in range(3):
        col = base_rgb[c] * w_mod * detail_mod * (0.86 + 0.28 * fade_m)
        col = col * (0.66 + 0.34 * ao_arr)
        col = col * (1.0 - cavity * grime_strength) + grime_rgb[c] * (cavity * grime_strength)
        col = col * (1.0 - convex * edge_wear) + wear_rgb[c] * (convex * edge_wear)
        col = col * (1.0 - mud_m) + mud_rgb[c] * mud_m
        col = col * (1.0 - blood_m) + blood_rgb[c] * blood_m
        alb[:, :, c] = np.clip(col, 0.0, 1.0)

    # Optional subtle athletic track-stripe accent (for Runner's trackpants along UV side seam)
    if add_track_stripe:
        # Pants_wool.png UV side seams run near u=0.0..0.04 and u=0.48..0.52
        xs = np.linspace(0.0, 1.0, size, dtype=np.float32)[None, :]
        stripe = np.exp(-0.5 * ((xs - 0.50) / 0.012) ** 2) + np.exp(-0.5 * ((xs - 0.005) / 0.010) ** 2)
        stripe = np.clip(stripe, 0.0, 1.0) * (1.0 - mud_m * 0.65)
        stripe_rgb = (0.58, 0.56, 0.50)
        for c in range(3):
            alb[:, :, c] = np.clip(alb[:, :, c] * (1.0 - stripe * 0.72) + stripe_rgb[c] * (stripe * 0.72), 0.0, 1.0)

    alb_out = os.path.join(tex_dir, f"{out_prefix}_Albedo.png")
    _save_rgba_array(alb, alb_out, colorspace="sRGB", alpha=False)

    if mh_normal_path and os.path.exists(mh_normal_path):
        n_rgba = _load_rgba_array(mh_normal_path, size)
        n_rgba[:, :, 3] = 1.0
        n_out = os.path.join(tex_dir, f"{out_prefix}_Normal.png")
        _save_rgba_array(n_rgba, n_out, colorspace="Non-Color", alpha=False)

    print(f"[ZOMBIE PBR] {out_prefix}_Albedo / _AO" + (" / _Normal" if mh_normal_path else ""))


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
