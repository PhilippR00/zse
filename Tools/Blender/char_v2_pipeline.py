"""
ZSE Character-Pipeline v2 Core Module (Export-Free Helper)
Implements the 3-Pillar Character Pipeline on Blender 5.0 + MPFB 2.0 CC0:
  - Pillar 1: Official MPFB2 CC0 .mhclo clothing, boots, gloves, hair & eyes
              with automatic delete_group body-masking and ZERO face decimation.
  - Pillar 2: Modular tactical Hero-Gear (curated CC0 Quaternius Backpack,
              contoured Plate Carrier, ribbed Beanie & Gaiter), Compressed_UnderVest
              & Compressed_Hair ShapeKeys, and Multi-Bone DATA_TRANSFER weighting.
  - Cycles PBR Baking directly on real clothing/gear UVs (AO + Weathering).

Note: Strictly export-free (contains no FBX export calls; build_characters_rigged.py
remains the sole owner of Char_Survivor_Hub).
"""

import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Euler, Matrix

from bl_ext.user_default.mpfb.services.assetservice import AssetService
from bl_ext.user_default.mpfb.services.humanservice import HumanService
from bl_ext.user_default.mpfb.services.targetservice import TargetService


CC0_GEAR_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "Assets", "CC0_Gear")


# ---------------------------------------------------------------------------
# Pillar 1: MPFB2 Normalized Human + Native .mhclo Fitting & Body Masking
# ---------------------------------------------------------------------------

def create_mpfb_human_keep_helpers(macro_dict, target_height=1.80):
    """
    Creates an MPFB2 human + mixamo_unity 64-bone rig normalized to exact target_height
    with feet at Z=0 WHILE KEEPING HelperGeometry vertices intact so that
    HumanService.add_mhclo_asset() barycentric vertex indices remain 100% valid.
    """
    AssetService.update_all_asset_lists()
    h = HumanService.create_human(
        mask_helpers=True,
        detailed_helpers=True,
        extra_vertex_groups=True,
        feet_on_ground=False,
        scale=0.1,
        macro_detail_dict=macro_dict,
    )
    rig = HumanService.add_builtin_rig(h, "mixamo_unity", import_weights=True)
    HumanService.refit(rig)
    TargetService.bake_targets(h)

    helper_idxs = {
        h.vertex_groups[n].index
        for n in ("HelperGeometry", "JointCubes")
        if n in h.vertex_groups
    }
    body_zs = [
        v.co.z
        for v in h.data.vertices
        if not any(g.group in helper_idxs and g.weight > 0.5 for g in v.groups)
    ]
    min_z = min(body_zs)
    max_z = max(body_zs)
    scale_f = target_height / max(0.1, (max_z - min_z))

    for v in h.data.vertices:
        v.co.x *= scale_f
        v.co.y *= scale_f
        v.co.z = (v.co.z - min_z) * scale_f
    h.data.update()

    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for eb in rig.data.edit_bones:
        if eb.name == "mixamorig:Root":
            eb.head = (0.0, 0.0, 0.0)
            eb.tail = (0.0, 0.0, 0.15)
        else:
            eb.head = (
                eb.head.x * scale_f,
                eb.head.y * scale_f,
                (eb.head.z - min_z) * scale_f,
            )
            eb.tail = (
                eb.tail.x * scale_f,
                eb.tail.y * scale_f,
                (eb.tail.z - min_z) * scale_f,
            )
    bpy.ops.object.mode_set(mode="OBJECT")
    return h, rig


def find_mpfb_asset_path(section, stem):
    """Finds an installed CC0 MPFB2 .mhclo asset path by section ('clothes', 'hair', 'eyes', ...)."""
    for p in AssetService.list_mhclo_assets(section):
        if os.path.splitext(os.path.basename(p))[0].lower() == stem.lower():
            return p
    raise FileNotFoundError(
        f"Required MPFB2 CC0 asset '{section}/{stem}' not found! Run Tools/Blender/inspect_mpfb_assets.py."
    )


def ensure_canonical_uvmap(obj):
    """Renames the first UV layer to 'UVMap' so joins never drop UVs."""
    if obj.data.uv_layers:
        obj.data.uv_layers[0].name = "UVMap"
        obj.data.uv_layers.active_index = 0


def load_mpfb_mhclo(basemesh, section, stem, asset_type="Clothes"):
    """Loads & barycentrically fits an MPFB2 .mhclo asset onto basemesh with delete_group masking."""
    path = find_mpfb_asset_path(section, stem)
    obj = HumanService.add_mhclo_asset(
        path,
        basemesh,
        asset_type=asset_type,
        subdiv_levels=0,
        material_type="MAKESKIN",
        set_up_rigging=True,
        interpolate_weights=True,
        import_subrig=False,
        import_weights=True,
    )
    ensure_canonical_uvmap(obj)
    for p in obj.data.polygons:
        p.use_smooth = True
    return obj, os.path.dirname(path)


def extract_masked_body_permanent(basemesh, rig, name="L0_HeadSkin", min_z_fallback=1.45):
    """
    Applies all MPFB2 Mask modifiers (Hide helpers + Delete.* from fitted .mhclo clothes)
    into a clean permanent mesh copy — ZERO face decimation, ZERO hidden body skin triangles!
    """
    # Temporarily disable Armature modifier so evaluated mesh stays in exact rest bind pose
    arm_mods = [m for m in basemesh.modifiers if m.type == "ARMATURE"]
    prev_states = [m.show_viewport for m in arm_mods]
    for m in arm_mods:
        m.show_viewport = False

    deps = bpy.context.evaluated_depsgraph_get()
    eval_obj = basemesh.evaluated_get(deps)
    new_mesh = bpy.data.meshes.new_from_object(eval_obj, preserve_all_data_layers=True, depsgraph=deps)
    new_mesh.name = name + "_Mesh"

    for m, st in zip(arm_mods, prev_states):
        m.show_viewport = st

    obj = bpy.data.objects.new(name, new_mesh)
    bpy.context.collection.objects.link(obj)
    obj.matrix_world = basemesh.matrix_world.copy()

    # Copy vertex group names (new_from_object preserves vertex weights by index)
    for vg in basemesh.vertex_groups:
        if vg.name not in obj.vertex_groups:
            obj.vertex_groups.new(name=vg.name)

    # Also remove any unmasked residual torso/limb faces strictly below collar line so
    # zero covered torso/arm skin ever peeks through modular clothing gaps (ZERO face/head decimation!)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    to_del = []
    for f in bm.faces:
        c = f.calc_center_median()
        if c.z < min_z_fallback or abs(c.x) > 0.145:
            to_del.append(f)
    if to_del:
        bmesh.ops.delete(bm, geom=to_del, context="FACES")
    orphan = [v for v in bm.verts if len(v.link_faces) == 0]
    if orphan:
        bmesh.ops.delete(bm, geom=orphan, context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()

    ensure_canonical_uvmap(obj)
    for p in obj.data.polygons:
        p.use_smooth = True

    return obj


def split_casualsuit05_into_jacket_and_pants(suit_obj):
    """
    Splits MPFB2 male_casualsuit05 into clean connected mesh islands:
      - jacket_outer_obj: main open field jacket + sleeves (largest upper island)
      - collar_shirt_obj: lapel collar + inner shirt (remaining upper islands)
      - pants_obj: trousers island (z_min < 0.35)
    Preserves genuine MakeHuman UVMap and mixamorig: vertex weights!
    """
    # Strip Armature modifier temporarily before duplicating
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
            upper_islands.append((comp, count))

    upper_islands.sort(key=lambda x: -x[1])
    jacket_vidxs = upper_islands[0][0] if upper_islands else set()
    collar_shirt_vidxs = set()
    for comp, _ in upper_islands[1:]:
        collar_shirt_vidxs |= comp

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
        ensure_canonical_uvmap(o)
        for p in o.data.polygons:
            p.use_smooth = True
        return o

    jacket_outer = make_subset(jacket_vidxs, "Viktor_JacketOuter")
    collar_shirt = make_subset(collar_shirt_vidxs, "Viktor_JacketCollarShirt")
    pants_obj = make_subset(pants_vidxs, "Viktor_PantsBase")

    bpy.data.objects.remove(suit_obj, do_unlink=True)
    return jacket_outer, collar_shirt, pants_obj


# ---------------------------------------------------------------------------
# Pillar 2: ShapeKeys (Compressed_UnderVest & Compressed_Hair) + Multi-Bone Weights
# ---------------------------------------------------------------------------

def bind_multi_bone_gear(mesh_obj, ref_obj, rig_obj, smooth_iters=3, smooth_factor=0.5):
    """
    Transfers multi-bone skin weights from ref_obj via DATA_TRANSFER (POLYINTERP_NEAREST),
    smooths shoulder/strap/knee transitions, enforces max 4 bones/vert, and normalizes.
    Eliminates rigid-gear-vs-soft-clothing clipping!
    """
    for m in list(mesh_obj.modifiers):
        mesh_obj.modifiers.remove(m)
    mesh_obj.parent = None
    mesh_obj.vertex_groups.clear()

    for vg in ref_obj.vertex_groups:
        if vg.name.startswith("mixamorig:"):
            mesh_obj.vertex_groups.new(name=vg.name)

    dt = mesh_obj.modifiers.new("WeightTransfer", "DATA_TRANSFER")
    dt.object = ref_obj
    dt.use_vert_data = True
    dt.data_types_verts = {"VGROUP_WEIGHTS"}
    dt.vert_mapping = "POLYINTERP_NEAREST"

    bpy.ops.object.select_all(action="DESELECT")
    mesh_obj.select_set(True)
    bpy.context.view_layer.objects.active = mesh_obj
    bpy.ops.object.modifier_apply(modifier=dt.name)

    for vg in list(mesh_obj.vertex_groups):
        if not vg.name.startswith("mixamorig:"):
            mesh_obj.vertex_groups.remove(vg)

    if smooth_iters > 0:
        # Pure-topology Laplacian weight smoothing (works reliably in headless OBJECT mode!)
        bm_w = bmesh.new()
        bm_w.from_mesh(mesh_obj.data)
        bm_w.verts.ensure_lookup_table()
        neighbors = [[e.other_vert(v).index for e in v.link_edges] for v in bm_w.verts]
        bm_w.free()
        n_verts = len(mesh_obj.data.vertices)
        for _ in range(smooth_iters):
            # Snapshot weights per vertex -> dict(vg_idx -> weight)
            w_cur = [{g.group: g.weight for g in v.groups} for v in mesh_obj.data.vertices]
            for vi in range(n_verts):
                nbs = neighbors[vi]
                if not nbs:
                    continue
                acc = {}
                inv_n = 1.0 / float(len(nbs))
                for nb in nbs:
                    for gi, gw in w_cur[nb].items():
                        acc[gi] = acc.get(gi, 0.0) + gw * inv_n
                keys = set(w_cur[vi].keys()) | set(acc.keys())
                for gi in keys:
                    old_w = w_cur[vi].get(gi, 0.0)
                    avg_w = acc.get(gi, 0.0)
                    new_w = old_w * (1.0 - smooth_factor) + avg_w * smooth_factor
                    if new_w > 1e-4:
                        mesh_obj.vertex_groups[gi].add([vi], new_w, "REPLACE")
                    elif gi in w_cur[vi]:
                        mesh_obj.vertex_groups[gi].remove([vi])

    bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)

    mesh_obj.parent = rig_obj
    arm = mesh_obj.modifiers.new("Armature", "ARMATURE")
    arm.object = rig_obj
    arm.use_vertex_groups = True


def add_compressed_undervest_shapekey(jacket_obj, body_ref, default_value=1.0):
    """
    Adds 'Basis' and 'Compressed_UnderVest' ShapeKeys to L2_Outer_FieldJacket.
    Smoothly pulls torso/chest/back/upper-shoulder jacket fabric inward under the
    Plate Carrier coverage envelope (while staying safely outside body_ref), so
    0% of the jacket ever clips through L3_Armor_PlateCarrierRig when equipped!
    """
    if jacket_obj.data.shape_keys is None:
        jacket_obj.shape_key_add(name="Basis", from_mix=False)
    sk = jacket_obj.shape_key_add(name="Compressed_UnderVest", from_mix=False)

    # Smooth cosine falloff envelope covering BOTH Plate Carrier torso AND Duty Belt waist (z=0.94..1.50, |x|<0.225)
    def smoothstep(e0, e1, x):
        t = max(0.0, min(1.0, (x - e0) / (e1 - e0 + 1e-8)))
        return t * t * (3.0 - 2.0 * t)

    # Precompute rough torso center Y per Z
    body_verts = [v.co for v in body_ref.data.vertices if 0.94 <= v.co.z <= 1.54 and abs(v.co.x) < 0.22]
    torso_cy = sum(p.y for p in body_verts) / max(1, len(body_verts)) if body_verts else 0.0

    for i, v in enumerate(jacket_obj.data.vertices):
        p = v.co.copy()
        ax = abs(p.x)
        # Vertical mask: covers duty belt waist (0.94) through plate carrier chest/back (1.50)
        mz = smoothstep(0.92, 0.98, p.z) * (1.0 - smoothstep(1.44, 1.52, p.z))
        # Lateral mask: strictly torso core (never pinches outstretched sleeves!)
        mx = 1.0 - smoothstep(0.165, 0.235, ax)
        w = mz * mx
        if w > 1e-4:
            rad = Vector((p.x, p.y - torso_cy, 0.0))
            dist = rad.length
            if dist > 0.03:
                inward_dir = -rad / dist
                pull = 0.017 * w
                # Extra front/back flattening under SAPI plates & belt buckle
                if abs(p.y - torso_cy) > 0.075:
                    pull += 0.006 * w
                candidate = p + inward_dir * pull
                # Safety clamp: never sink inside body_ref surface!
                hit, loc, norm, _ = body_ref.closest_point_on_mesh(candidate)
                if hit:
                    to_cand = candidate - loc
                    if to_cand.dot(norm) < 0.0035:
                        candidate = loc + norm * 0.0035
                sk.data[i].co = candidate
            else:
                sk.data[i].co = p
        else:
            sk.data[i].co = p

    sk.value = default_value
    return sk


def add_compressed_hair_shapekey(l0_obj, hair_vert_start_idx, rig, default_value=1.0):
    """
    Adds 'Basis' and 'Compressed_Hair' ShapeKeys on L0_Body_HeadHands so when
    L4_Head_BeanieGaiter is visible, Viktor's real MPFB2 short04 hair tucks cleanly
    inside the skull cap with ZERO strand poke-through; when headgear is off, full hair shows!
    """
    if l0_obj.data.shape_keys is None:
        l0_obj.shape_key_add(name="Basis", from_mix=False)
    sk = l0_obj.shape_key_add(name="Compressed_Hair", from_mix=False)

    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    head_center = Vector((0.0, eye_l.y + 0.085, eye_l.z + 0.015))

    for i, v in enumerate(l0_obj.data.vertices):
        p = v.co.copy()
        if i >= hair_vert_start_idx:
            t_up = max(0.0, min(1.0, (p.z - (eye_l.z - 0.02)) / 0.08))
            to_center = head_center - p
            dist = to_center.length
            if dist > 0.02:
                # Pull both upper crown & lower rear nape hair cleanly inside skull/beanie
                pull = 0.014 + 0.016 * t_up
                p = p + (to_center / dist) * pull
        sk.data[i].co = p

    sk.value = default_value
    return sk


# ---------------------------------------------------------------------------
# Pillar 2: Curated CC0 Survival Backpack (Quaternius_Backpack_Detail_CC0.glb)
# ---------------------------------------------------------------------------

def build_cc0_survival_backpack(
    bcr,
    jacket_obj,
    rig,
    mat_pack_main,
    mat_rig_cordura,
    mat_amber_tag,
    mat_brass,
):
    """
    Imports curated CC0 Quaternius_Backpack_Survival_CC0.glb (survival rucksack + top bedroll
    + front/side pockets + buckles) from Tools/Blender/Assets/CC0_Gear/, aligns its flat back
    panel FLUSH against Viktor's Plate Carrier back (ZERO gap, ZERO floating rods!), applies
    clean Smart-UV projection for Cycles AO baking, and adds snug Multi-Bone DATA_TRANSFER straps.
    """
    glb_path = os.path.join(CC0_GEAR_DIR, "Quaternius_Backpack_Survival_CC0.glb")
    if not os.path.exists(glb_path):
        raise FileNotFoundError(f"Missing curated CC0 backpack asset: {glb_path}")

    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=glb_path)
    imported = [o for o in bpy.data.objects if o not in before]
    pack_meshes = [o for o in imported if o.type == "MESH"]
    for o in imported:
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)

    pack_obj = bcr.join_objects(pack_meshes, "CC0_Backpack_Core")
    bpy.ops.object.select_all(action="DESELECT")
    pack_obj.select_set(True)
    bpy.context.view_layer.objects.active = pack_obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Light clean decimate (1748 -> ~1200 tris, keeping crisp bedroll & pocket silhouette)
    bcr.decimate_mesh(pack_obj, ratio=0.70)

    # Measure exact local bounds: in Quaternius_Backpack_Survival_CC0.glb:
    #   X = width (~3.34), Y = depth (~1.75; +Y is flat back panel, -Y is pocket front!), Z = height (~3.12; top is bedroll!)
    coords = [v.co.copy() for v in pack_obj.data.vertices]
    min_x, max_x = min(c.x for c in coords), max(c.x for c in coords)
    min_y, max_y = min(c.y for c in coords), max(c.y for c in coords)
    min_z, max_z = min(c.z for c in coords), max(c.z for c in coords)
    cx = 0.5 * (min_x + max_x)
    cz = 0.5 * (min_z + max_z)
    dx, dy, dz = max(1e-4, max_x - min_x), max(1e-4, max_y - min_y), max(1e-4, max_z - min_z)

    # Measure exact rear face of Viktor's Plate Carrier back (+Y in Blender is BACK!)
    back_plate = bpy.data.objects.get("L3_Armor_PlateCarrierRig")
    if back_plate is not None:
        bp_ys = [v.co.y for v in back_plate.data.vertices if 1.12 <= v.co.z <= 1.44 and abs(v.co.x) < 0.13]
        back_y = max(bp_ys) - 0.008 if bp_ys else 0.165
    else:
        back_y = max(v.co.y for v in jacket_obj.data.vertices if 1.08 <= v.co.z <= 1.44 and abs(v.co.x) < 0.14) + 0.020

    # Target realistic survival pack + top bedroll: width=0.35m, depth=0.19m, height=0.49m
    sx = 0.355 / dx
    sy = 0.190 / dy
    sz = 0.490 / dz
    # Rotate 180 deg around Z so flat back (+Y local) faces -Y (snug on Viktor's back) and pockets face +Y outward!
    # Shift so local max_y (flat back) maps to y_rot = 0 -> flush at back_y!
    for v in pack_obj.data.vertices:
        rx = -(v.co.x - cx) * sx
        ry = (max_y - v.co.y) * sy   # 0 at flat back panel -> +0.19m at outer rear pockets!
        rz = (v.co.z - cz) * sz
        v.co = Vector((rx, back_y + ry, 1.255 + rz))
    pack_obj.data.update()

    bcr.set_smooth(pack_obj, True)

    # Clean Smart-UV Project onto canonical 'UVMap' for genuine Cycles AO baking!
    for uv in list(pack_obj.data.uv_layers):
        pack_obj.data.uv_layers.remove(uv)
    pack_obj.data.uv_layers.new(name="UVMap")
    bpy.ops.object.select_all(action="DESELECT")
    pack_obj.select_set(True)
    bpy.context.view_layer.objects.active = pack_obj
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.025, area_weight=0.0)
    bpy.ops.object.mode_set(mode="OBJECT")
    bcr.assign_mat(pack_obj, mat_pack_main)

    # Add Quarantine-Amber rescue tag tucked neatly on right side (-X) of backpack
    amber_tag = bcr.make_beveled_box(
        "Backpack_AmberRescueTag",
        (0.012, 0.048, 0.084),
        loc=(-0.172, back_y + 0.095, 1.155),
        rot=(0.06, 0.08, 0.0),
        bevel=0.004,
        segments=1,
        mat=mat_amber_tag,
        uv_scale=6.0,
    )

    # Add snug shoulder-hugging harness straps anchored directly from pack back into shoulder straps (ZERO floating rods!)
    harness_parts = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        h_pts = [
            (sign * 0.105, back_y + 0.012, 1.405),
            (sign * 0.108, back_y - 0.045, 1.470),
            (sign * 0.110, 0.010, 1.522),
            (sign * 0.108, -0.075, 1.488),
            (sign * 0.112, -0.120, 1.405),
            (sign * 0.125, -0.080, 1.245),
            (sign * 0.145, 0.030, 1.135),
            (sign * 0.122, back_y + 0.012, 1.075),
        ]
        h_rings = []
        for hx, hy, hz in h_pts:
            w = 0.013
            t = 0.005
            h_rings.append([
                Vector((hx - w, hy - t, hz)),
                Vector((hx + w, hy - t, hz)),
                Vector((hx + w, hy + t, hz)),
                Vector((hx - w, hy + t, hz)),
            ])
        hstrap = bcr.make_lofted_tube(
            f"Backpack_Harness_{side}", h_rings, closed_ends=True, mat=mat_rig_cordura, uv_scale=3.8
        )
        harness_parts.append(hstrap)

    harness_obj = bcr.join_objects(harness_parts, "L4_Pack_Harness")
    bind_multi_bone_gear(harness_obj, jacket_obj, rig, smooth_iters=4, smooth_factor=0.55)

    return pack_obj, amber_tag, harness_obj


def build_plate_carrier_v2(
    bcr,
    jacket_obj,
    pants_obj,
    body_ref,
    rig,
    mat_rig_cordura,
    mat_pouch_olive,
    mat_leather_dark,
    mat_metal,
    mat_brass_amber,
    mat_lamp_lens,
):
    """
    Builds L3_Armor_PlateCarrierRig on Pillar 2:
      - Hard SAPI front/back ballistic plates + MOLLE + mag pouches + flashlight (Spine2/Spine1)
      - Multi-Bone DATA_TRANSFER weighted shoulder straps, side cummerbund, duty belt,
        holster & tactical knee pads/straps -> ZERO clipping into soft clothing!
    Note: jacket_obj MUST have Compressed_UnderVest active (value=1.0) when calling this
    so the vest hugs the compressed jacket cleanly!
    """
    # Evaluate jacket_obj in its Compressed_UnderVest state as conform target
    deps = bpy.context.evaluated_depsgraph_get()
    eval_j = jacket_obj.evaluated_get(deps)
    j_mesh = bpy.data.meshes.new_from_object(eval_j)
    j_target = bpy.data.objects.new("_JacketCompressedTarget", j_mesh)
    bpy.context.collection.objects.link(j_target)

    core_plate_parts = []
    soft_torso_parts = []
    belt_parts = []
    knee_parts = []

    try:
        front_plate = bcr.make_conformed_patch(
            "PlateCarrier_Front",
            j_target,
            u_range=(-0.140, 0.140),
            z_range=(1.115, 1.440),
            is_front=True,
            nx=6,
            nz=6,
            offset=0.015,
            thickness=0.015,
            taper_top=0.32,
            bevel_corners=True,
            mat=mat_rig_cordura,
            uv_scale=3.4,
        )
        back_plate = bcr.make_conformed_patch(
            "PlateCarrier_Back",
            j_target,
            u_range=(-0.140, 0.140),
            z_range=(1.115, 1.448),
            is_front=False,
            nx=6,
            nz=6,
            offset=0.014,
            thickness=0.015,
            taper_top=0.28,
            bevel_corners=True,
            mat=mat_rig_cordura,
            uv_scale=3.4,
        )
        core_plate_parts.extend([front_plate, back_plate])

        # Horizontal MOLLE webbing bars across upper front plate
        for mz in (1.28, 1.32, 1.36, 1.40):
            half_w = 0.115 if mz < 1.35 else 0.092
            molle = bcr.make_conformed_patch(
                f"MOLLE_{mz:.2f}",
                front_plate,
                u_range=(-half_w, half_w),
                z_range=(mz - 0.007, mz + 0.007),
                is_front=True,
                nx=4,
                nz=1,
                offset=0.004,
                thickness=0.0045,
                bevel_corners=False,
                mat=mat_rig_cordura,
                uv_scale=4.5,
            )
            core_plate_parts.append(molle)

        # Three magazine pouches across lower front plate
        front_y = min(v.co.y for v in front_plate.data.vertices if 1.12 <= v.co.z <= 1.26 and abs(v.co.x) < 0.05)
        for idx, px in enumerate((-0.088, 0.0, 0.088)):
            curve_y = front_y + 0.016 * (abs(px) / 0.088)
            pouch = bcr.make_beveled_box(
                f"MagPouch_{idx}",
                (0.076, 0.048, 0.136),
                loc=(px, curve_y - 0.016, 1.182),
                rot=(0.04, 0.0, -px * 1.4),
                bevel=0.009,
                segments=2,
                mat=mat_pouch_olive,
                uv_scale=3.5,
            )
            flap = bcr.make_beveled_box(
                f"MagPouchFlap_{idx}",
                (0.080, 0.054, 0.046),
                loc=(px, curve_y - 0.018, 1.234),
                rot=(0.08, 0.0, -px * 1.4),
                bevel=0.007,
                segments=2,
                mat=mat_pouch_olive,
                uv_scale=3.5,
            )
            core_plate_parts.extend([pouch, flap])

        # Clipped left-shoulder tactical flashlight
        fl_body = bcr.make_beveled_box(
            "ShoulderFlashlight_Body",
            (0.028, 0.030, 0.102),
            loc=(0.088, front_y - 0.004, 1.385),
            rot=(0.06, 0.0, -0.10),
            bevel=0.007,
            segments=2,
            mat=mat_metal,
            uv_scale=6.0,
        )
        fl_head = bcr.make_beveled_box(
            "ShoulderFlashlight_Head",
            (0.034, 0.040, 0.032),
            loc=(0.088, front_y - 0.015, 1.423),
            rot=(0.0, 0.0, -0.10),
            bevel=0.008,
            segments=2,
            mat=mat_metal,
            uv_scale=6.0,
        )
        fl_lens = bcr.make_beveled_box(
            "ShoulderFlashlight_Lens",
            (0.022, 0.008, 0.022),
            loc=(0.088, front_y - 0.034, 1.423),
            bevel=0.004,
            segments=2,
            mat=mat_lamp_lens,
            uv_scale=6.0,
        )
        core_plate_parts.extend([fl_body, fl_head, fl_lens])

        # Soft-weighted Side Cummerbund Panels & Padded Shoulder Straps (Multi-Bone DATA_TRANSFER!)
        for sign, side in ((1.0, "L"), (-1.0, "R")):
            # Hug ribs snugly inside arm hang width (ZERO boxy side protrusion under elbows!)
            side_pts = [v.co for v in j_target.data.vertices if 1.12 <= v.co.z <= 1.26 and v.co.x * sign > 0.08 and abs(v.co.x) < 0.21]
            sx_edge = min(0.158, max(abs(p.x) for p in side_pts)) if side_pts else 0.150
            cb = bcr.make_beveled_box(
                f"Cummerbund_{side}",
                (0.022, 0.220, 0.126),
                loc=(sign * (sx_edge + 0.002), 0.004, 1.185),
                bevel=0.005,
                segments=1,
                mat=mat_rig_cordura,
                uv_scale=3.8,
            )
            soft_torso_parts.append(cb)

            strap_rings = []
            pts = [
                (sign * 0.092, -0.140, 1.420),
                (sign * 0.106, -0.090, 1.508),
                (sign * 0.110, -0.005, 1.538),
                (sign * 0.106, 0.082, 1.515),
                (sign * 0.092, 0.144, 1.428),
            ]
            for px, py, pz in pts:
                w = 0.024
                t = 0.007
                strap_rings.append([
                    Vector((px - w, py, pz - t)),
                    Vector((px + w, py, pz - t)),
                    Vector((px + w, py, pz + t)),
                    Vector((px - w, py, pz + t)),
                ])
            strap = bcr.make_lofted_tube(f"RigShoulderStrap_{side}", strap_rings, closed_ends=True, mat=mat_rig_cordura, uv_scale=4.0)
            soft_torso_parts.append(strap)

        # Tactical Utility Belt + Brass Cobra Buckle + Left Dump Pouch + Right Pistol Holster
        belt_z = 0.995
        belt_pts = [v.co for v in j_target.data.vertices if abs(v.co.z - belt_z) < 0.045 and abs(v.co.x) < 0.24]
        belt_rx = (max(abs(p.x) for p in belt_pts) + 0.018) if belt_pts else 0.205
        belt_ry_f = (abs(min(p.y for p in belt_pts)) + 0.018) if belt_pts else 0.150
        belt_ry_b = (abs(max(p.y for p in belt_pts)) + 0.018) if belt_pts else 0.145
        belt_rings = []
        n_seg = 24
        for dz, r_off in ((-0.026, 0.0), (-0.026, 0.012), (0.026, 0.012), (0.026, 0.0)):
            ring = []
            for i in range(n_seg):
                a = 2.0 * math.pi * i / n_seg
                ca, sa = math.cos(a), math.sin(a)
                ry = belt_ry_f if sa < 0 else belt_ry_b
                ring.append(Vector((ca * (belt_rx + r_off), sa * (ry + r_off), belt_z + dz)))
            belt_rings.append(ring)
        belt = bcr.make_lofted_tube("UtilityBelt", belt_rings, closed_ends=False, mat=mat_leather_dark, uv_scale=4.0)
        buckle = bcr.make_beveled_box(
            "BeltBuckle_Cobra",
            (0.068, 0.020, 0.054),
            loc=(0.0, -(belt_ry_f + 0.014), belt_z),
            bevel=0.005,
            segments=1,
            mat=mat_brass_amber,
            uv_scale=6.0,
        )
        hip_pouch_l = bcr.make_beveled_box(
            "HipPouch_Left",
            (0.050, 0.088, 0.098),
            loc=(belt_rx + 0.020, -0.015, belt_z - 0.015),
            bevel=0.008,
            segments=1,
            mat=mat_pouch_olive,
            uv_scale=3.8,
        )
        holster = bcr.make_beveled_box(
            "PistolHolster_Right",
            (0.050, 0.096, 0.156),
            loc=(-(belt_rx + 0.018), -0.022, belt_z - 0.075),
            rot=(0.14, -0.06, 0.0),
            bevel=0.010,
            segments=1,
            mat=mat_leather_dark,
            uv_scale=4.2,
        )
        holster_strap = bcr.make_beveled_box(
            "HolsterMountStrap",
            (0.022, 0.048, 0.080),
            loc=(-(belt_rx + 0.004), -0.018, belt_z - 0.014),
            bevel=0.004,
            segments=1,
            mat=mat_rig_cordura,
            uv_scale=4.2,
        )
        belt_parts.extend([belt, buckle, hip_pouch_l, holster, holster_strap])

        # Contoured Tactical Knee Pads + Elastic Straps (Multi-Bone DATA_TRANSFER from pants!)
        for sign, side in ((1.0, "L"), (-1.0, "R")):
            knee_b = rig.data.bones[f"mixamorig:{'Left' if side == 'L' else 'Right'}Leg"]
            kpos = Vector(knee_b.head_local)
            k_pts = [v.co for v in pants_obj.data.vertices if abs(v.co.z - kpos.z) < 0.065 and v.co.x * sign > 0.01]
            kcx = 0.5 * (min(p.x for p in k_pts) + max(p.x for p in k_pts)) if k_pts else kpos.x
            kcy = 0.5 * (min(p.y for p in k_pts) + max(p.y for p in k_pts)) if k_pts else kpos.y
            krx = 0.5 * (max(p.x for p in k_pts) - min(p.x for p in k_pts)) if k_pts else 0.070
            kry = 0.5 * (max(p.y for p in k_pts) - min(p.y for p in k_pts)) if k_pts else 0.074

            bm_k = bmesh.new()
            bmesh.ops.create_uvsphere(bm_k, u_segments=10, v_segments=6, radius=1.0)
            to_del = [f for f in bm_k.faces if f.calc_center_median().y > 0.15]
            bmesh.ops.delete(bm_k, geom=to_del, context="FACES")
            for v in bm_k.verts:
                v.co.x = kcx + v.co.x * (krx * 0.90)
                v.co.y = (kcy - kry * 0.58) + v.co.y * (kry * 0.62)
                v.co.z = kpos.z + v.co.z * 0.068
            kmesh = bpy.data.meshes.new(f"KneePad_{side}_Mesh")
            bm_k.to_mesh(kmesh)
            bm_k.free()
            kpad = bpy.data.objects.new(f"KneePad_{side}", kmesh)
            bpy.context.collection.objects.link(kpad)
            bcr.add_solidify_rim(kpad, thickness=0.008, offset=1.0)
            bcr.set_smooth(kpad, True)
            bcr.apply_triplanar_uv(kpad, scale=4.5)
            bcr.assign_mat(kpad, mat_rig_cordura)
            knee_parts.append(kpad)

            for sz in (kpos.z - 0.038, kpos.z + 0.036):
                s_rings = []
                for dz in (-0.010, 0.010):
                    ring = [
                        Vector((
                            kcx + math.cos(2 * math.pi * i / 14) * (krx + 0.0055),
                            kcy + math.sin(2 * math.pi * i / 14) * (kry + 0.0055),
                            sz + dz,
                        ))
                        for i in range(14)
                    ]
                    s_rings.append(ring)
                kstrap = bcr.make_lofted_tube(f"KneeStrap_{side}_{sz:.2f}", s_rings, closed_ends=False, mat=mat_leather_dark, uv_scale=5.0)
                bcr.add_solidify_rim(kstrap, thickness=0.0045, offset=1.0)
                knee_parts.append(kstrap)
    finally:
        bpy.data.objects.remove(j_target, do_unlink=True)

    # Bind hard ballistic plates to Spine2/Spine1, and ALL straps/cummerbund/belt/kneepads via Multi-Bone DATA_TRANSFER!
    core_obj = bcr.join_objects(core_plate_parts, "L3_Sub_CorePlates")
    bcr.bind_rigid_to_bones(core_obj, rig, [("mixamorig:Spine2", 0.85), ("mixamorig:Spine1", 0.15)])

    soft_obj = bcr.join_objects(soft_torso_parts, "L3_Sub_SoftStraps")
    bind_multi_bone_gear(soft_obj, jacket_obj, rig, smooth_iters=4, smooth_factor=0.50)

    belt_obj = bcr.join_objects(belt_parts, "L3_Sub_Belt")
    bind_multi_bone_gear(belt_obj, body_ref, rig, smooth_iters=3, smooth_factor=0.45)

    knee_obj = bcr.join_objects(knee_parts, "L3_Sub_Knees")
    bind_multi_bone_gear(knee_obj, pants_obj, rig, smooth_iters=3, smooth_factor=0.45)

    for sub in (core_obj, soft_obj, belt_obj, knee_obj):
        sub.modifiers.clear()
        sub.parent = None
    l3_obj = bcr.join_objects([core_obj, soft_obj, belt_obj, knee_obj], "L3_Armor_PlateCarrierRig")
    l3_obj.parent = rig
    arm = l3_obj.modifiers.new("Armature", "ARMATURE")
    arm.object = rig
    arm.use_vertex_groups = True
    return l3_obj


def build_beanie_and_gaiter_v2(bcr, body_ref, rig, mat_wool):
    """
    Builds L4_Head_BeanieGaiter with smooth Multi-Bone DATA_TRANSFER weights across
    Head/Neck/Spine2 so the pleated neck gaiter never clips when turning the head.
    """
    neck_b = rig.data.bones["mixamorig:Neck"]
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_z = eye_l.z

    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= eye_z - 0.01 and abs(v.co.x) < 0.14]
    crown_z = max(p.z for p in head_pts)
    skull_cy = 0.5 * (min(p.y for p in head_pts) + max(p.y for p in head_pts))
    skull_center = Vector((0.0, skull_cy, eye_z + 0.025))

    n_seg = 24
    n_rings = 7
    dome_rings = []
    for ir in range(n_rings):
        t = ir / float(n_rings - 1)
        elev = math.radians(4.0 + t * 82.0)
        ring = []
        for i in range(n_seg):
            az = 2.0 * math.pi * i / n_seg
            ca, sa = math.cos(az), math.sin(az)
            local_elev = elev - math.radians(10.0 * sa) * (1.0 - t)
            d = Vector((ca * math.cos(local_elev), sa * math.cos(local_elev), math.sin(local_elev))).normalized()
            ray_origin = skull_center + d * 0.25
            hit, loc, norm, _ = body_ref.ray_cast(ray_origin, -d)
            if hit:
                surf_p = loc
            else:
                surf_p = skull_center + Vector((d.x * 0.088, d.y * 0.106, d.z * 0.105))
            rib = 0.0014 * math.sin(az * 24.0) * (1.0 - 0.65 * t)
            cuff_bulge = 0.0068 * max(0.0, 1.0 - max(0.0, t - 0.14) / 0.24) if ir >= 1 else 0.0036
            out_dir = (surf_p - skull_center).normalized()
            ring.append(surf_p + out_dir * (0.0080 + cuff_bulge + rib))
        dome_rings.append(ring)

    crown_cap = Vector((0.0, skull_cy + 0.004, crown_z + 0.013))
    bm_b = bmesh.new()
    v_rings = [[bm_b.verts.new(p) for p in r] for r in dome_rings]
    for r_i in range(len(v_rings) - 1):
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm_b.faces.new((v_rings[r_i][j], v_rings[r_i][jn], v_rings[r_i + 1][jn], v_rings[r_i + 1][j]))
    top_v = bm_b.verts.new(crown_cap)
    for j in range(n_seg):
        jn = (j + 1) % n_seg
        bm_b.faces.new((v_rings[-1][j], v_rings[-1][jn], top_v))
    bmesh.ops.recalc_face_normals(bm_b, faces=bm_b.faces)
    bmesh_data = bpy.data.meshes.new("BeanieV2_Mesh")
    bm_b.to_mesh(bmesh_data)
    bm_b.free()
    beanie = bpy.data.objects.new("L4_Sub_Beanie", bmesh_data)
    bpy.context.collection.objects.link(beanie)
    bcr.add_solidify_rim(beanie, thickness=0.005, offset=-1.0)
    bcr.smooth_mesh(beanie, iterations=2, factor=0.35)
    bcr.set_smooth(beanie, True)
    bcr.apply_cylindrical_uv(beanie, center_xy=(0.0, skull_cy), scale_u=2.8, scale_v=3.6)
    bcr.assign_mat(beanie, mat_wool)
    bcr.bind_rigid_to_bones(beanie, rig, [("mixamorig:Head", 1.0)])

    # Pleated knit neck gaiter weighted smoothly via Multi-Bone DATA_TRANSFER!
    gaiter_rings = []
    n_gseg = 20
    neck_c = Vector(neck_b.head_local)
    gaiter_specs = [
        (neck_c.z - 0.028, 0.078, 0.076),
        (neck_c.z - 0.008, 0.073, 0.072),
        (neck_c.z + 0.012, 0.070, 0.070),
        (neck_c.z + 0.028, 0.072, 0.072),
        (neck_c.z + 0.042, 0.068, 0.068),
    ]
    for idx, (gz, rx, ry) in enumerate(gaiter_specs):
        pleat = 1.0 + (0.040 if idx % 2 == 1 else -0.018)
        ring = [
            Vector((
                neck_c.x + math.cos(2 * math.pi * i / n_gseg) * rx * pleat,
                neck_c.y - 0.012 + math.sin(2 * math.pi * i / n_gseg) * ry * pleat,
                gz,
            ))
            for i in range(n_gseg)
        ]
        gaiter_rings.append(ring)
    gaiter = bcr.make_lofted_tube("NeckGaiter", gaiter_rings, closed_ends=False, mat=mat_wool, uv_scale=3.8)
    bcr.add_solidify_rim(gaiter, thickness=0.004, offset=0.0)
    bcr.apply_cylindrical_uv(gaiter, center_xy=(neck_c.x, neck_c.y), scale_u=2.4, scale_v=4.2)
    bcr.assign_mat(gaiter, mat_wool)
    bind_multi_bone_gear(gaiter, body_ref, rig, smooth_iters=3, smooth_factor=0.50)

    for sub in (beanie, gaiter):
        sub.modifiers.clear()
        sub.parent = None
    l4_head = bcr.join_objects([beanie, gaiter], "L4_Head_BeanieGaiter")
    l4_head.parent = rig
    arm = l4_head.modifiers.new("Armature", "ARMATURE")
    arm.object = rig
    arm.use_vertex_groups = True
    return l4_head


# ---------------------------------------------------------------------------
# Cycles PBR Baking on Real UVs (AO + Curvature/Weathering Composite)
# ---------------------------------------------------------------------------

def _bake_single_mesh_ao(target_obj, out_path, size=1024, samples=20):
    """Bakes real Cycles Ambient Occlusion onto target_obj's UVMap and saves grayscale PNG."""
    scene = bpy.context.scene
    prev_engine = scene.render.engine
    prev_samples = scene.cycles.samples
    prev_device = scene.cycles.device

    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = False

    # Save existing materials and assign a temporary bake-target material
    orig_mats = list(target_obj.data.materials)
    img_name = f"_BakeAO_{target_obj.name}"
    if img_name in bpy.data.images:
        bpy.data.images.remove(bpy.data.images[img_name])
    img = bpy.data.images.new(img_name, width=size, height=size, alpha=False)
    img.colorspace_settings.name = "Non-Color"

    bake_mat = bpy.data.materials.new(f"_TempBakeMat_{target_obj.name}")
    nt = bake_mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    nt.nodes.active = tex

    target_obj.data.materials.clear()
    target_obj.data.materials.append(bake_mat)

    bpy.ops.object.select_all(action="DESELECT")
    target_obj.select_set(True)
    bpy.context.view_layer.objects.active = target_obj

    bpy.ops.object.bake(
        type="AO",
        margin=8,
        use_clear=True,
        use_selected_to_active=False,
    )

    buf = np.empty(size * size * 4, dtype=np.float32)
    img.pixels.foreach_get(buf)
    baked_rgba = buf.reshape((size, size, 4)).copy()

    abs_out = os.path.abspath(out_path)
    img.filepath_raw = abs_out
    img.file_format = "PNG"
    img.save(filepath=abs_out)

    # Restore original materials & cleanup
    target_obj.data.materials.clear()
    for m in orig_mats:
        target_obj.data.materials.append(m)
    bpy.data.materials.remove(bake_mat)
    bpy.data.images.remove(img)

    scene.render.engine = prev_engine
    scene.cycles.samples = prev_samples
    scene.cycles.device = prev_device
    print(f"[CYCLES BAKE AO] {abs_out} ({size}x{size}, {samples}spp)")
    return baked_rgba


def _load_rgba_array(path, size):
    """Loads any PNG into a (size, size, 4) float32 numpy array [0..1] using pure Blender API (no PIL)."""
    img = bpy.data.images.load(os.path.abspath(path), check_existing=False)
    try:
        if img.size[0] != size or img.size[1] != size:
            img.scale(size, size)
        buf = np.empty(size * size * 4, dtype=np.float32)
        img.pixels.foreach_get(buf)
        return buf.reshape((size, size, 4))
    finally:
        bpy.data.images.remove(img)


def _save_rgba_array(arr, out_path, colorspace="sRGB", alpha=False):
    """Saves a (H, W, 4) float32 numpy array [0..1] as PNG via pure Blender API."""
    h, w, _ = arr.shape
    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    img = bpy.data.images.new("_TmpSavePng", width=w, height=h, alpha=alpha)
    try:
        img.colorspace_settings.name = colorspace
        flat = np.clip(arr, 0.0, 1.0).astype(np.float32).ravel()
        img.pixels.foreach_set(flat)
        img.filepath_raw = abs_out
        img.file_format = "PNG"
        img.save(filepath=abs_out)
    finally:
        bpy.data.images.remove(img)


def _box_blur_2d(arr, radius=3):
    """Fast pure-NumPy separable box blur for convex edge-wear estimation."""
    k = 2 * radius + 1
    pad = np.pad(arr, ((radius, radius), (radius, radius)), mode="edge")
    cs = np.cumsum(pad, axis=0)
    v = (cs[k:, :] - cs[:-k, :]) / float(k) if cs.shape[0] > k else arr
    # Exact same-shape sliding sum using roll
    acc = np.zeros_like(arr, dtype=np.float32)
    for dy in range(-radius, radius + 1):
        acc += np.roll(arr, dy, axis=0)
    acc /= float(k)
    out = np.zeros_like(arr, dtype=np.float32)
    for dx in range(-radius, radius + 1):
        out += np.roll(acc, dx, axis=1)
    return out / float(k)


def _composite_weathered_garment_textures(
    tex_dir,
    out_prefix,
    baked_ao_path,
    base_rgb,
    mh_normal_path=None,
    mh_ao_path=None,
    weave_tex_path=None,
    size=1024,
    grime_strength=0.16,
    edge_wear=0.10,
):
    """
    Composites Cycles-baked UV AO + MakeHuman artist cloth-fold Normal/AO + subtle ZSE
    fabric micro-weave & cavity grime into clean URP PBR textures using pure Blender + NumPy:
      - {out_prefix}_Albedo.png (sRGB)
      - {out_prefix}_AO.png (linear grayscale)
      - {out_prefix}_Normal.png (if mh_normal_path provided, tangent-space normal)
    """
    ao_rgba = _load_rgba_array(baked_ao_path, size)
    ao_arr = ao_rgba[:, :, 0]

    # Blend MakeHuman's original artist AO map (folds & seam shadows!) with our Cycles self-AO
    if mh_ao_path and os.path.exists(mh_ao_path):
        mh_arr = _load_rgba_array(mh_ao_path, size)[:, :, 0]
        ao_arr = np.clip(ao_arr * 0.62 + mh_arr * 0.38, 0.18, 1.0)
    else:
        ao_arr = np.clip(ao_arr, 0.22, 1.0)

    # Save refined AO map
    ao_out = os.path.join(tex_dir, f"{out_prefix}_AO.png")
    ao_out_rgba = np.ones((size, size, 4), dtype=np.float32)
    ao_out_rgba[:, :, 0] = ao_arr
    ao_out_rgba[:, :, 1] = ao_arr
    ao_out_rgba[:, :, 2] = ao_arr
    _save_rgba_array(ao_out_rgba, ao_out, colorspace="Non-Color", alpha=False)

    # Subtle fabric weave modulation (2x2 tile from existing ZSE character fabric tile)
    if weave_tex_path and os.path.exists(weave_tex_path):
        half = size // 2
        w_tile = _load_rgba_array(weave_tex_path, half)[:, :, 0]
        w_arr = np.tile(w_tile, (2, 2))
        w_mod = 0.84 + 0.32 * w_arr
    else:
        w_mod = np.ones((size, size), dtype=np.float32)

    # Cavity grime (darker earthy brown-charcoal in deep AO creases) + subtle convex edge wear
    cavity = np.clip((0.82 - ao_arr) / 0.62, 0.0, 1.0)
    high_blur = _box_blur_2d(ao_arr, radius=4)
    convex = np.clip((ao_arr - high_blur) * 4.5, 0.0, 1.0)

    alb = np.ones((size, size, 4), dtype=np.float32)
    grime_rgb = (0.14, 0.12, 0.09)
    wear_rgb = (min(1.0, base_rgb[0] * 1.28), min(1.0, base_rgb[1] * 1.26), min(1.0, base_rgb[2] * 1.22))
    for c in range(3):
        col = base_rgb[c] * w_mod
        col = col * (0.72 + 0.28 * ao_arr)
        col = col * (1.0 - cavity * grime_strength) + grime_rgb[c] * (cavity * grime_strength)
        col = col * (1.0 - convex * edge_wear) + wear_rgb[c] * (convex * edge_wear)
        alb[:, :, c] = np.clip(col, 0.0, 1.0)

    alb_out = os.path.join(tex_dir, f"{out_prefix}_Albedo.png")
    _save_rgba_array(alb, alb_out, colorspace="sRGB", alpha=False)

    # Copy/resize MakeHuman's genuine cloth-fold Normal map (ZERO plaster!)
    if mh_normal_path and os.path.exists(mh_normal_path):
        n_rgba = _load_rgba_array(mh_normal_path, size)
        n_rgba[:, :, 3] = 1.0
        n_out = os.path.join(tex_dir, f"{out_prefix}_Normal.png")
        _save_rgba_array(n_rgba, n_out, colorspace="Non-Color", alpha=False)

    print(f"[PBR COMPOSITE] {out_prefix}_Albedo / _AO" + (" / _Normal" if mh_normal_path else ""))


def prepare_viktor_hair_texture(hair_dir, tex_dir):
    """Copies & dark-brown-tints MPFB2 CC0 short04 hair card texture (RGBA) into ZSE character textures."""
    src = os.path.join(hair_dir, "short04_diffuse.png")
    if not os.path.exists(src):
        for fn in os.listdir(hair_dir):
            if fn.lower().endswith(".png"):
                src = os.path.join(hair_dir, fn)
                break
    out_p = os.path.join(tex_dir, "T_Char_Viktor_Hair_Albedo.png")
    if os.path.exists(src):
        arr = _load_rgba_array(src, 512)
        lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
        opaque = arr[:, :, 3] > 0.2
        p90 = float(np.percentile(lum[opaque], 90)) if np.any(opaque) else 0.7
        lum = np.clip(lum / max(0.35, p90), 0.0, 1.0)
        arr[:, :, 0] = np.clip(0.22 * (0.45 + 0.75 * lum), 0.0, 1.0)
        arr[:, :, 1] = np.clip(0.17 * (0.45 + 0.75 * lum), 0.0, 1.0)
        arr[:, :, 2] = np.clip(0.13 * (0.45 + 0.75 * lum), 0.0, 1.0)
        _save_rgba_array(arr, out_p, colorspace="sRGB", alpha=True)
        print(f"[HAIR TEX] Saved {out_p} from CC0 MPFB2 short04")
    return out_p


def bake_viktor_pbr_textures(tex_dir, jacket_obj, pants_obj, pack_obj, suit_dir):
    """Runs the fast Cycles UV AO bake pass for Viktor's Jacket, Pants, and CC0 Backpack."""
    os.makedirs(tex_dir, exist_ok=True)
    mh_norm = os.path.join(suit_dir, "male_casualsuit05_normal.png")
    mh_ao = os.path.join(suit_dir, "male_casualsuit05_ao.png")
    canvas_weave = os.path.join(tex_dir, "T_Char_WaxedCanvas_Olive_Albedo.png")
    ripstop_weave = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")
    leather_weave = os.path.join(tex_dir, "T_Char_WornLeather_Rust_Albedo.png")

    # 1. Bake Jacket AO on real MPFB2 male_casualsuit05 UVs
    j_ao_tmp = os.path.join(tex_dir, "T_Char_Viktor_Jacket_AO.png")
    _bake_single_mesh_ao(jacket_obj, j_ao_tmp, size=1024, samples=16)
    _composite_weathered_garment_textures(
        tex_dir,
        "T_Char_Viktor_Jacket",
        j_ao_tmp,
        base_rgb=(0.30, 0.33, 0.25),  # Weathered olive waxed field canvas
        mh_normal_path=mh_norm,
        mh_ao_path=mh_ao,
        weave_tex_path=canvas_weave,
        size=1024,
        grime_strength=0.22,
        edge_wear=0.14,
    )

    # 2. Bake Pants AO on real MPFB2 pants UVs
    p_ao_tmp = os.path.join(tex_dir, "T_Char_Viktor_Pants_AO.png")
    _bake_single_mesh_ao(pants_obj, p_ao_tmp, size=1024, samples=16)
    _composite_weathered_garment_textures(
        tex_dir,
        "T_Char_Viktor_Pants",
        p_ao_tmp,
        base_rgb=(0.24, 0.26, 0.28),  # Dark slate tactical cargo pants
        mh_normal_path=mh_norm,
        mh_ao_path=mh_ao,
        weave_tex_path=ripstop_weave,
        size=1024,
        grime_strength=0.24,
        edge_wear=0.12,
    )

    # 3. Bake CC0 Backpack AO on its Smart-UV layout
    bk_ao_tmp = os.path.join(tex_dir, "T_Char_Viktor_Pack_AO.png")
    _bake_single_mesh_ao(pack_obj, bk_ao_tmp, size=1024, samples=16)
    _composite_weathered_garment_textures(
        tex_dir,
        "T_Char_Viktor_Pack",
        bk_ao_tmp,
        base_rgb=(0.34, 0.24, 0.18),  # Weathered rust-brown waxed canvas & leather pack
        mh_normal_path=None,
        mh_ao_path=None,
        weave_tex_path=leather_weave,
        size=1024,
        grime_strength=0.28,
        edge_wear=0.16,
    )


def build_viktor_v2_assembly(bcr, tex_dir):
    """
    Full 3-Pillar Pilot Viktor assembly (returns rig + all L0..L4 & weapon anchor objects).
      - Pillar 1: MPFB2 Viktor head (ZERO face decimate!) + delete_group body-masking
                  + real MPFB2 eyes + short04 hair + male_casualsuit05 jacket & pants
                  + shoes03 combat boots + toigo_gloves_short tactical gloves.
      - Pillar 2: Compressed_UnderVest & Compressed_Hair ShapeKeys + Multi-Bone DATA_TRANSFER
                  for Plate Carrier straps/cummerbund/belt/kneepads + curated CC0 Quaternius
                  Backpack + Beanie & Gaiter.
      - Cycles PBR UV-AO & Weathering bake pass on real UVs.
    """
    from char_skin_baker import get_viktor_macro

    bpy.ops.wm.read_factory_settings(use_empty=True)

    # 1. Create normalized 1.80m MPFB2 Viktor WITH HelperGeometry intact for .mhclo fitting!
    body_ref, rig = create_mpfb_human_keep_helpers(get_viktor_macro(), target_height=1.80)
    rig.name = "Char_Survivor_Hub_Rig"
    body_ref.name = "_RefBody_MPFB"
    bcr.set_smooth(body_ref, True)

    # 2. Load & barycentrically fit official MPFB2 CC0 .mhclo assets (automatic delete_group masking!)
    suit_obj, suit_dir = load_mpfb_mhclo(body_ref, "clothes", "male_casualsuit05", "Clothes")
    boots_obj, _ = load_mpfb_mhclo(body_ref, "clothes", "shoes03", "Clothes")
    gloves_obj, _ = load_mpfb_mhclo(body_ref, "clothes", "toigo_gloves_short", "Clothes")
    hair_obj, hair_dir = load_mpfb_mhclo(body_ref, "hair", "short04", "Hair")

    # Prepare Viktor hair texture from MPFB2 CC0 short04
    prepare_viktor_hair_texture(hair_dir, tex_dir)

    # 3. Permanently bake MPFB2 delete_group body-masking -> ZERO hidden torso/leg skin, ZERO face decimation!
    head_obj = extract_masked_body_permanent(body_ref, rig, name="L0_HeadSkin", min_z_fallback=1.45)

    # Now remove HelperGeometry from body_ref so closest_point / ray_cast helpers only see clean body surface
    from char_skin_baker import remove_helper_geometry
    remove_helper_geometry(body_ref)

    # 4. Split male_casualsuit05 cleanly into Jacket Outer, Collar/Undershirt, and Pants
    jacket_outer, collar_shirt, pants_base = split_casualsuit05_into_jacket_and_pants(suit_obj)

    # Optimize dense boots & gloves gently (NEVER touch head/face or jacket!) to hit 10k-16k hero budget
    for obj_opt, ratio in ((boots_obj, 0.28), (gloves_obj, 0.26)):
        for m in list(obj_opt.modifiers):
            obj_opt.modifiers.remove(m)
        obj_opt.parent = None
        bcr.decimate_mesh(obj_opt, ratio=ratio)
        bcr.set_smooth(obj_opt, True)
        ensure_canonical_uvmap(obj_opt)

    # Trim any upper glove cuff faces extending up onto the forearm (prevents grey cuff poking through jacket sleeve!)
    bm_g = bmesh.new()
    bm_g.from_mesh(gloves_obj.data)
    del_g = []
    for side_prefix in ("Left", "Right"):
        w_b = rig.data.bones[f"mixamorig:{side_prefix}Hand"]
        fa_b = rig.data.bones[f"mixamorig:{side_prefix}ForeArm"]
        wrist_p = Vector(w_b.head_local)
        up_arm = (Vector(fa_b.head_local) - wrist_p).normalized()
        for f in bm_g.faces:
            c = f.calc_center_median()
            if (c - wrist_p).length < 0.14 and (c - wrist_p).dot(up_arm) > 0.012:
                del_g.append(f)
    if del_g:
        bmesh.ops.delete(bm_g, geom=list(set(del_g)), context="FACES")
        orph = [v for v in bm_g.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm_g, geom=orph, context="VERTS")
    bm_g.to_mesh(gloves_obj.data)
    bm_g.free()
    gloves_obj.data.update()

    # Add slim contoured cargo thigh pockets on pants_base (preserving pants UV on main mesh)
    body_verts = [v.co for v in pants_base.data.vertices]
    cargo_pockets = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        pts = [p for p in body_verts if abs(p.z - 0.69) <= 0.04 and p.x * sign > 0.01]
        if pts:
            cy_p = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts))
            outer_x = max(abs(p.x) for p in pts)
        else:
            cy_p, outer_x = 0.0, 0.19
        px = sign * (outer_x + 0.005)
        pocket = bcr.make_beveled_box(
            f"CargoPocket_{side}",
            (0.022, 0.110, 0.140),
            loc=(px, cy_p, 0.69),
            rot=(0.0, sign * -0.05, 0.0),
            bevel=0.006,
            segments=1,
            uv_scale=2.8,
        )
        flap = bcr.make_beveled_box(
            f"CargoPocketFlap_{side}",
            (0.026, 0.114, 0.034),
            loc=(px + sign * 0.003, cy_p, 0.752),
            rot=(0.0, sign * -0.08, 0.0),
            bevel=0.004,
            segments=1,
            uv_scale=2.8,
        )
        cargo_pockets.extend([pocket, flap])

    # 5. Create temporary placeholder materials before Cycles bake, then rewire baked PBR maps!
    mat_skin = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_Skin", tex_dir, "T_Char_Survivor_Skin",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.68, normal_strength=0.58, uv_scale=(1.0, 1.0),
    )
    mat_eye = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_Eye", tex_dir, "T_Char_Eye_Viktor",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.06, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    mat_hair = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_Hair", tex_dir, "T_Char_Viktor_Hair",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.78, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )
    # Enable alpha cutout on Viktor hair in Cycles preview
    if mat_hair.node_tree:
        bsdf_h = mat_hair.node_tree.nodes.get("Principled BSDF")
        tex_h = next((n for n in mat_hair.node_tree.nodes if n.type == "TEX_IMAGE"), None)
        if bsdf_h and tex_h:
            mat_hair.node_tree.links.new(tex_h.outputs["Alpha"], bsdf_h.inputs["Alpha"])

    mat_collar = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_Collar", tex_dir, "T_Char_WaxedCanvas_Olive",
        base_tint=(0.34, 0.31, 0.26, 1.0), metallic=0.0, roughness=0.84, normal_strength=0.62, uv_scale=(2.8, 2.8),
    )
    mat_rig = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_Rig", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.34, 0.36, 0.39, 1.0), metallic=0.04, roughness=0.74, normal_strength=0.72, uv_scale=(3.0, 3.0),
    )
    mat_pouch = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_Pouch", tex_dir, "T_Char_WaxedCanvas_Olive",
        base_tint=(0.64, 0.62, 0.50, 1.0), metallic=0.0, roughness=0.78, normal_strength=0.68, uv_scale=(2.8, 2.8),
    )
    mat_leather_dark = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_BootLeather", tex_dir, "T_Char_WornLeather_Rust",
        base_tint=(0.18, 0.16, 0.14, 1.0), metallic=0.02, roughness=0.62, normal_strength=0.65, uv_scale=(2.6, 2.6),
    )
    mat_sole = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_Rubber", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.28, 0.28, 0.27, 1.0), metallic=0.02, roughness=0.82, normal_strength=0.55, uv_scale=(3.2, 3.2),
    )
    mat_wool = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_KnitWool", tex_dir, "T_Char_KnitWool_Charcoal",
        base_tint=(0.36, 0.38, 0.40, 1.0), metallic=0.0, roughness=0.90, normal_strength=0.82, uv_scale=(2.8, 2.8),
    )
    mat_metal = bcr.get_or_create_char_material(
        "Mat_Char_Gunmetal", tex_dir, "T_Char_CorduraNylon_Slate",
        base_tint=(0.36, 0.39, 0.42, 1.0), metallic=0.78, roughness=0.38, normal_strength=0.25, uv_scale=(3.0, 3.0),
    )
    mat_brass = bcr.get_or_create_char_material(
        "Mat_Char_BrassAmber", None, None,
        base_tint=(0.50, 0.35, 0.12, 1.0), metallic=0.72, roughness=0.38,
    )
    mat_amber_tag = bcr.get_or_create_char_material(
        "Mat_Char_QuarantineAmber", tex_dir, "T_Char_WaxedCanvas_Olive",
        base_tint=(0.76, 0.54, 0.13, 1.0), metallic=0.0, roughness=0.62, normal_strength=0.35, uv_scale=(2.0, 2.0),
    )
    mat_lamp_lens = bcr.get_or_create_char_material(
        "Mat_Char_LampEmissive", None, None,
        base_tint=(1.0, 0.92, 0.74, 1.0), metallic=0.0, roughness=0.20, emission=(1.0, 0.88, 0.64, 1.0),
    )
    mat_crowbar_red = bcr.get_or_create_char_material(
        "Mat_Char_CrowbarRed", None, None,
        base_tint=(0.24, 0.05, 0.04, 1.0), metallic=0.38, roughness=0.46,
    )

    # 6. Assemble L2_Outer_FieldJacket + Compressed_UnderVest ShapeKey!
    # Keep jacket_outer & collar_shirt joined cleanly with 2 material slots
    bcr.assign_mat(collar_shirt, mat_collar)
    # Placeholder jacket mat before Cycles bake
    mat_jacket_tmp = bpy.data.materials.new("_TmpJacketMat")
    bcr.assign_mat(jacket_outer, mat_jacket_tmp)
    l2_obj = bcr.join_objects([jacket_outer, collar_shirt], "L2_Outer_FieldJacket")
    bcr.clean_bone_only_vgroups(l2_obj)
    # Refresh clean weights via DATA_TRANSFER from body_ref for smooth elbow/shoulder bends
    bind_multi_bone_gear(l2_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    add_compressed_undervest_shapekey(l2_obj, body_ref, default_value=1.0)

    # 7. Assemble L1_Base_CargoPantsBoots (MPFB2 pants + cargo pockets + shoes03 boots + toigo_gloves_short)
    mat_pants_tmp = bpy.data.materials.new("_TmpPantsMat")
    # Assign pocket material using tiled ripstop/cordura (so baked 1:1 pants UVMap stays 100% overlap-free!)
    bcr.assign_mat(pants_base, mat_pants_tmp)
    for cp in cargo_pockets:
        bcr.assign_mat(cp, mat_rig)
    bcr.assign_mat(boots_obj, mat_leather_dark)
    bcr.assign_mat(gloves_obj, mat_rig)

    # Build L3 Plate Carrier BEFORE Cycles bake so vest-on-jacket contact occlusion is physically accurate!
    l3_obj = build_plate_carrier_v2(
        bcr, l2_obj, pants_base, body_ref, rig,
        mat_rig, mat_pouch, mat_leather_dark, mat_metal, mat_brass, mat_lamp_lens,
    )

    # Import & place CC0 Backpack core first (keeping Smart-UV 100% overlap-free during Cycles AO bake!)
    mat_pack_tmp = bpy.data.materials.new("_TmpPackMat")
    pack_core_only, pack_amber_tag, pack_harness_obj = build_cc0_survival_backpack(
        bcr, l2_obj, rig, mat_pack_tmp, mat_rig, mat_amber_tag, mat_brass,
    )

    # 8. Build L0_Body_HeadHands (ZERO face decimate! + Eyes + MPFB2 short04 Hair with Compressed_Hair ShapeKey!)
    bcr.assign_mat(head_obj, mat_skin)
    bcr.clean_bone_only_vgroups(head_obj)
    eye_parts = bcr.build_eyeballs_and_brows(rig, body_ref, mat_eye, mat_hair)

    for m in list(hair_obj.modifiers):
        hair_obj.modifiers.remove(m)
    hair_obj.parent = None
    bcr.assign_mat(hair_obj, mat_hair)
    bcr.bind_rigid_to_bones(hair_obj, rig, [("mixamorig:Head", 1.0)])
    hair_obj.modifiers.clear()
    hair_obj.parent = None

    # Join head + eyes first, record vertex count, then join hair so Compressed_Hair moves ONLY hair verts!
    l0_base = bcr.join_objects([head_obj] + eye_parts, "L0_HeadEyes_Tmp")
    hair_start_idx = len(l0_base.data.vertices)
    l0_obj = bcr.join_objects([l0_base, hair_obj], "L0_Body_HeadHands")
    l0_obj.parent = rig
    arm0 = l0_obj.modifiers.new("Armature", "ARMATURE")
    arm0.object = rig
    arm0.use_vertex_groups = True
    add_compressed_hair_shapekey(l0_obj, hair_start_idx, rig, default_value=1.0)

    # 9. Build L4_Head_BeanieGaiter (Multi-Bone weighted across Head/Neck/Spine2!)
    l4_head = build_beanie_and_gaiter_v2(bcr, body_ref, rig, mat_wool)

    # 10. Cycles PBR Baking Pass on REAL UVs (Jacket, Pants, CC0 Backpack Core)!
    # Hide removable modular gear (L3 Armor, L4 Pack, L4 Head) & body_ref during Jacket/Pants AO bake
    # so unarmored Viktor has ZERO dark "ghost shadows" from hidden Plate Carrier/Belt/KneePads!
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    for mod_gear in (l3_obj, pack_core_only, pack_amber_tag, pack_harness_obj, l4_head):
        mod_gear.hide_render = True
    # Relax jacket to Basis (uncompressed) for clean self-AO bake, then restore Compressed_UnderVest=1.0
    if l2_obj.data.shape_keys and "Compressed_UnderVest" in l2_obj.data.shape_keys.key_blocks:
        l2_obj.data.shape_keys.key_blocks["Compressed_UnderVest"].value = 0.0

    # Bake Jacket & Pants pure self-AO, then unhide pack for its own AO bake!
    os.makedirs(tex_dir, exist_ok=True)
    mh_norm = os.path.join(suit_dir, "male_casualsuit05_normal.png")
    mh_ao = os.path.join(suit_dir, "male_casualsuit05_ao.png")
    canvas_weave = os.path.join(tex_dir, "T_Char_WaxedCanvas_Olive_Albedo.png")
    ripstop_weave = os.path.join(tex_dir, "T_Char_RipstopCargo_Slate_Albedo.png")
    leather_weave = os.path.join(tex_dir, "T_Char_WornLeather_Rust_Albedo.png")

    j_ao_tmp = os.path.join(tex_dir, "T_Char_Viktor_Jacket_AO.png")
    _bake_single_mesh_ao(l2_obj, j_ao_tmp, size=1024, samples=16)
    _composite_weathered_garment_textures(
        tex_dir, "T_Char_Viktor_Jacket", j_ao_tmp,
        base_rgb=(0.30, 0.33, 0.25), mh_normal_path=mh_norm, mh_ao_path=mh_ao,
        weave_tex_path=canvas_weave, size=1024, grime_strength=0.20, edge_wear=0.14,
    )

    p_ao_tmp = os.path.join(tex_dir, "T_Char_Viktor_Pants_AO.png")
    _bake_single_mesh_ao(pants_base, p_ao_tmp, size=1024, samples=16)
    _composite_weathered_garment_textures(
        tex_dir, "T_Char_Viktor_Pants", p_ao_tmp,
        base_rgb=(0.24, 0.26, 0.28), mh_normal_path=mh_norm, mh_ao_path=mh_ao,
        weave_tex_path=ripstop_weave, size=1024, grime_strength=0.22, edge_wear=0.12,
    )

    for mod_gear in (l3_obj, pack_core_only, pack_amber_tag, pack_harness_obj, l4_head):
        mod_gear.hide_render = False
    if l2_obj.data.shape_keys and "Compressed_UnderVest" in l2_obj.data.shape_keys.key_blocks:
        l2_obj.data.shape_keys.key_blocks["Compressed_UnderVest"].value = 1.0

    bk_ao_tmp = os.path.join(tex_dir, "T_Char_Viktor_Pack_AO.png")
    _bake_single_mesh_ao(pack_core_only, bk_ao_tmp, size=1024, samples=16)
    _composite_weathered_garment_textures(
        tex_dir, "T_Char_Viktor_Pack", bk_ao_tmp,
        base_rgb=(0.34, 0.24, 0.18), mh_normal_path=None, mh_ao_path=None,
        weave_tex_path=leather_weave, size=1024, grime_strength=0.26, edge_wear=0.16,
    )

    # Create final baked PBR materials (1:1 UV scale because baked directly onto garment UVs!)
    mat_jacket = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_Jacket", tex_dir, "T_Char_Viktor_Jacket",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.78, normal_strength=0.80, uv_scale=(1.0, 1.0),
    )
    mat_pants = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_Pants", tex_dir, "T_Char_Viktor_Pants",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.0, roughness=0.82, normal_strength=0.75, uv_scale=(1.0, 1.0),
    )
    mat_pack = bcr.get_or_create_char_material(
        "Mat_Char_Survivor_PackLeather", tex_dir, "T_Char_Viktor_Pack",
        base_tint=(1.0, 1.0, 1.0, 1.0), metallic=0.02, roughness=0.72, normal_strength=0.0, uv_scale=(1.0, 1.0),
    )

    # Swap temporary bake placeholder materials cleanly to final Mat_Char_* URP slots!
    def replace_mat(obj, old_m, new_m):
        for i, m in enumerate(obj.data.materials):
            if m == old_m:
                obj.data.materials[i] = new_m

    replace_mat(l2_obj, mat_jacket_tmp, mat_jacket)
    replace_mat(pants_base, mat_pants_tmp, mat_pants)
    replace_mat(pack_core_only, mat_pack_tmp, mat_pack)
    for tmp_m in (mat_jacket_tmp, mat_pants_tmp, mat_pack_tmp):
        bpy.data.materials.remove(tmp_m)

    # Finalize L4_Pack_SurvivalBackpack (join baked CC0 core + amber tag + soft-weighted harness!)
    bcr.bind_rigid_to_bones(pack_core_only, rig, [("mixamorig:Spine2", 0.88), ("mixamorig:Spine1", 0.12)])
    bcr.bind_rigid_to_bones(pack_amber_tag, rig, [("mixamorig:Spine2", 0.88), ("mixamorig:Spine1", 0.12)])
    for sub in (pack_core_only, pack_amber_tag, pack_harness_obj):
        sub.modifiers.clear()
        sub.parent = None
    l4_pack = bcr.join_objects([pack_core_only, pack_amber_tag, pack_harness_obj], "L4_Pack_SurvivalBackpack")
    l4_pack.parent = rig
    arm_p = l4_pack.modifiers.new("Armature", "ARMATURE")
    arm_p.object = rig
    arm_p.use_vertex_groups = True

    # 11. Finalize L1_Base_CargoPantsBoots (join pants + cargo pockets + boots + gloves, Multi-Bone DATA_TRANSFER!)
    body_ref.hide_viewport = False
    l1_obj = bcr.join_objects([pants_base] + cargo_pockets + [boots_obj, gloves_obj], "L1_Base_CargoPantsBoots")
    bind_multi_bone_gear(l1_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    # 12. Build preserved Bone-Parented Weapon Anchors + Fallback Loadout Weapons
    anc_cb, anc_p9, wp_cb, wp_p9 = bcr.build_loadout_weapon_attachments(rig, mat_metal, mat_crowbar_red, mat_sole)

    # Remove temporary reference body mesh
    bpy.data.objects.remove(body_ref, do_unlink=True)

    return {
        "rig": rig,
        "l0": l0_obj,
        "l1": l1_obj,
        "l2": l2_obj,
        "l3": l3_obj,
        "l4_pack": l4_pack,
        "l4_head": l4_head,
        "anc_cb": anc_cb,
        "anc_p9": anc_p9,
        "wp_cb": wp_cb,
        "wp_p9": wp_p9,
    }
