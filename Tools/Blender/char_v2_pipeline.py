"""
ZSE Character-Pipeline v2 Core Module (Export-Free Helper)
Implements the 3-Pillar Character Pipeline on Blender 5.0 + MPFB 2.0 CC0:
  - Pillar 1: Official MPFB2 CC0 .mhclo clothing, boots, gloves, hair & eyes
              with automatic delete_group body-masking and ZERO face decimation.
  - Pillar 2: Clean survivalist Hero-Gear (curated CC0 Quaternius Backpack with
              surface-conformed shoulder straps & bilateral side weapon compression straps,
              ribbed Beanie without neck gaiter), Compressed_UnderVest (ready for future
              armor slots) & Compressed_Hair ShapeKeys, and Multi-Bone DATA_TRANSFER weighting.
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
    skull_back_y = eye_l.y + 0.095

    for i, v in enumerate(l0_obj.data.vertices):
        p = v.co.copy()
        if i >= hair_vert_start_idx:
            t_up = max(0.0, min(1.0, (p.z - (eye_l.z - 0.02)) / 0.08))
            to_center = head_center - p
            dist = to_center.length
            if dist > 0.02:
                # Pull upper crown AND lower rear nape hair cleanly inside skull/beanie
                pull = 0.016 + 0.016 * t_up
                p = p + (to_center / dist) * pull
                # Lift very low rear nape strands up slightly so nothing pokes below the beanie rim
                if p.y > skull_back_y and p.z < eye_l.z - 0.005:
                    p.z += 0.022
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
    panel FLUSH directly against Viktor's Field Jacket back (ZERO armor spacer, ZERO gap!),
    applies clean Smart-UV projection for Cycles AO baking, adds bilateral side weapon lashing
    straps, and conforms padded shoulder straps directly to the jacket surface via Multi-Bone
    DATA_TRANSFER weighting.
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

    # Measure exact rear face of Viktor's uncompressed Field Jacket back (+Y in Blender is BACK!)
    jacket_back_ys = sorted(
        v.co.y for v in jacket_obj.data.vertices
        if 1.12 <= v.co.z <= 1.44 and abs(v.co.x) < 0.13 and v.co.y > 0.02
    )
    if jacket_back_ys:
        p90_idx = min(len(jacket_back_ys) - 1, int(len(jacket_back_ys) * 0.90))
        back_y = jacket_back_ys[p90_idx] - 0.008
    else:
        back_y = 0.118

    # Target realistic survival pack + top bedroll: width=0.355m, depth=0.185m, height=0.485m
    sx = 0.355 / dx
    sy = 0.185 / dy
    sz = 0.485 / dz
    # Rotate 180 deg around Z so flat back (+Y local) faces -Y (snug on Viktor's jacket) and pockets face +Y outward!
    # Shift so local max_y (flat back) maps to y_rot = 0 -> flush at back_y!
    for v in pack_obj.data.vertices:
        rx = -(v.co.x - cx) * sx
        ry = (max_y - v.co.y) * sy   # 0 at flat back panel -> +0.185m at outer rear pockets!
        rz = (v.co.z - cz) * sz
        v.co = Vector((rx, back_y + ry, 1.255 + rz))
    pack_obj.data.update()

    # Measure exact world-space side envelope of the main pack body (1.06 <= z <= 1.38) for bilateral weapon mounts!
    side_verts = [v.co for v in pack_obj.data.vertices if 1.06 <= v.co.z <= 1.38]
    pack_min_x = min(p.x for p in side_verts) if side_verts else -0.175
    pack_max_x = max(p.x for p in side_verts) if side_verts else 0.175
    pack_min_y = min(v.co.y for v in pack_obj.data.vertices)
    pack_max_y = max(v.co.y for v in pack_obj.data.vertices)
    pack_min_z = min(v.co.z for v in pack_obj.data.vertices)
    pack_max_z = max(v.co.z for v in pack_obj.data.vertices)
    pack_bounds = {
        "min_x": pack_min_x,
        "max_x": pack_max_x,
        "min_y": pack_min_y,
        "max_y": pack_max_y,
        "side_y": back_y + 0.095,
        "min_z": pack_min_z,
        "max_z": pack_max_z,
        "back_y": back_y,
    }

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

    # Quarantine-Amber rescue tag tucked cleanly onto the lower rear outer face of the pack (clear of side weapon mounts!)
    amber_tag = bcr.make_beveled_box(
        "Backpack_AmberRescueTag",
        (0.036, 0.008, 0.062),
        loc=(0.072, pack_max_y - 0.006, 1.135),
        rot=(0.06, 0.0, 0.04),
        bevel=0.002,
        segments=1,
        mat=mat_amber_tag,
        uv_scale=6.0,
    )

    # Bilateral side weapon lashing / compression straps (right side = Melee, left side = Firearm)
    side_strap_parts = [amber_tag]
    for sign, side in ((-1.0, "R"), (1.0, "L")):
        sx_wall = pack_min_x if sign < 0 else pack_max_x
        for idx, sz_bar in enumerate((1.145, 1.325)):
            # Compact Cordura compression strap hugging the pack side with subtle brass buckle
            strap_band = bcr.make_beveled_box(
                f"PackSideLash_{side}_{idx}",
                (0.010, 0.092, 0.020),
                loc=(sx_wall + sign * 0.003, back_y + 0.095, sz_bar),
                bevel=0.0025,
                segments=1,
                mat=mat_rig_cordura,
                uv_scale=4.5,
            )
            buckle_tab = bcr.make_beveled_box(
                f"PackSideBuckle_{side}_{idx}",
                (0.013, 0.018, 0.024),
                loc=(sx_wall + sign * 0.005, back_y + 0.112, sz_bar),
                bevel=0.002,
                segments=1,
                mat=mat_brass,
                uv_scale=6.0,
            )
            side_strap_parts.extend([strap_band, buckle_tab])

    pack_extras_obj = bcr.join_objects(side_strap_parts, "Backpack_Extras")

    # Surface-conformed padded shoulder harness straps hugging the OUTSIDE of Viktor's Field Jacket
    # via outside-in ray_cast (never dips inside jacket lapels or chest pockets!)
    harness_parts = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        # Dense guide spline: upper pack -> over shoulder -> down outer chest -> around ribs under arm -> lower pack
        # Each tuple: (ray_target_on_body, ray_from_dir, should_raycast, half_width, half_thick)
        raw_guides = [
            (Vector((sign * 0.100, back_y + 0.018, 1.405)), Vector((0.0,  1.0,  0.0)), False, 0.017, 0.0045),
            (Vector((sign * 0.106, back_y - 0.015, 1.448)), Vector((0.0,  0.8,  0.6)), True,  0.019, 0.0050),
            (Vector((sign * 0.114,  0.055,         1.495)), Vector((0.0,  0.4,  0.9)), True,  0.020, 0.0050),
            (Vector((sign * 0.120,  0.000,         1.515)), Vector((0.0,  0.0,  1.0)), True,  0.020, 0.0050),
            (Vector((sign * 0.124, -0.055,         1.495)), Vector((0.0, -0.5,  0.85)), True, 0.020, 0.0050),
            (Vector((sign * 0.128, -0.105,         1.455)), Vector((0.0, -0.85, 0.5)), True,  0.020, 0.0050),
            (Vector((sign * 0.132, -0.135,         1.405)), Vector((sign * 0.1, -1.0, 0.1)), True, 0.020, 0.0050),
            (Vector((sign * 0.136, -0.145,         1.350)), Vector((sign * 0.15, -1.0, 0.0)), True, 0.019, 0.0050),
            (Vector((sign * 0.140, -0.142,         1.295)), Vector((sign * 0.2, -1.0, 0.0)), True, 0.019, 0.0048),
            (Vector((sign * 0.145, -0.130,         1.240)), Vector((sign * 0.35, -0.95, 0.0)), True, 0.018, 0.0045),
            (Vector((sign * 0.152, -0.105,         1.190)), Vector((sign * 0.55, -0.80, 0.0)), True, 0.017, 0.0042),
            (Vector((sign * 0.162, -0.060,         1.152)), Vector((sign * 0.80, -0.55, 0.0)), True, 0.016, 0.0040),
            (Vector((sign * 0.168, -0.005,         1.125)), Vector((sign * 1.00,  0.00, 0.0)), True, 0.015, 0.0038),
            (Vector((sign * 0.160,  0.055,         1.105)), Vector((sign * 0.85,  0.50, 0.0)), True, 0.015, 0.0038),
            (Vector((sign * 0.142, back_y - 0.015, 1.090)), Vector((sign * 0.45,  0.90, 0.0)), True, 0.015, 0.0038),
            (Vector((sign * 0.118, back_y + 0.018, 1.078)), Vector((0.0,  1.0,  0.0)), False, 0.015, 0.0038),
        ]

        centers = []
        normals = []
        widths = []
        thicks = []
        for g_pt, ray_out, should_cast, hw, hth in raw_guides:
            out_dir = ray_out.normalized()
            if should_cast:
                # Cast from outside (0.28m away) inward onto the outermost jacket surface (clears lapels & pockets!)
                ray_origin = g_pt + out_dir * 0.28
                hit, loc, norm, _ = jacket_obj.ray_cast(ray_origin, -out_dir)
                if not hit:
                    hit, loc, norm, _ = jacket_obj.closest_point_on_mesh(g_pt)
                if hit:
                    if norm.dot(out_dir) < 0.0:
                        norm = -norm
                    # Blend surface normal with outward guide direction so strap stays smooth over pocket edges
                    n_blend = (norm.normalized() * 0.60 + out_dir * 0.40).normalized()
                    centers.append(loc + n_blend * (hth + 0.0042))
                    normals.append(n_blend)
                else:
                    centers.append(g_pt)
                    normals.append(out_dir)
            else:
                centers.append(g_pt)
                normals.append(out_dir)
            widths.append(hw)
            thicks.append(hth)

        # Gently smooth intermediate centerline points (1 pass) so strap drapes cleanly without kinks
        smoothed = list(centers)
        for i in range(1, len(centers) - 1):
            smoothed[i] = centers[i] * 0.65 + (centers[i - 1] + centers[i + 1]) * 0.175
        centers = smoothed

        h_rings = []
        n_pts = len(centers)
        for i in range(n_pts):
            if i == 0:
                tang = (centers[1] - centers[0]).normalized()
            elif i == n_pts - 1:
                tang = (centers[-1] - centers[-2]).normalized()
            else:
                tang = (centers[i + 1] - centers[i - 1]).normalized()
            nrm = normals[i]
            nrm = nrm - tang * nrm.dot(tang)
            if nrm.length < 1e-4:
                nrm = Vector((0.0, 1.0, 0.0))
            nrm.normalize()
            binorm = tang.cross(nrm).normalized()
            hw = widths[i]
            hth = thicks[i]
            c = centers[i]
            h_rings.append([
                c - binorm * hw - nrm * hth,
                c + binorm * hw - nrm * hth,
                c + binorm * hw + nrm * hth,
                c - binorm * hw + nrm * hth,
            ])

        hstrap = bcr.make_lofted_tube(
            f"Backpack_Harness_{side}", h_rings, closed_ends=True, mat=mat_rig_cordura, uv_scale=4.0
        )
        harness_parts.append(hstrap)

    harness_obj = bcr.join_objects(harness_parts, "L4_Pack_Harness")
    bind_multi_bone_gear(harness_obj, jacket_obj, rig, smooth_iters=4, smooth_factor=0.55)

    return pack_obj, pack_extras_obj, harness_obj, pack_bounds


def build_beanie_v2(bcr, body_ref, rig, mat_wool):
    """
    Builds L4_Head_Beanie (ribbed knit survival beanie ONLY — neck gaiter completely removed
    so Viktor's neck and field jacket collar read cleanly!). Bound cleanly to mixamorig:Head.
    """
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
    bmesh_data = bpy.data.meshes.new("L4_Head_Beanie_Mesh")
    bm_b.to_mesh(bmesh_data)
    bm_b.free()
    beanie = bpy.data.objects.new("L4_Head_Beanie", bmesh_data)
    bpy.context.collection.objects.link(beanie)
    bcr.add_solidify_rim(beanie, thickness=0.005, offset=-1.0)
    bcr.smooth_mesh(beanie, iterations=2, factor=0.35)
    bcr.set_smooth(beanie, True)
    bcr.apply_cylindrical_uv(beanie, center_xy=(0.0, skull_cy), scale_u=2.8, scale_v=3.6)
    bcr.assign_mat(beanie, mat_wool)
    bcr.bind_rigid_to_bones(beanie, rig, [("mixamorig:Head", 1.0)])
    return beanie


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

    # Add slim contoured cargo thigh pockets on pants_base (tucked flat on outer thighs, clear of hands!)
    body_verts = [v.co for v in pants_base.data.vertices]
    cargo_pockets = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        pts = [p for p in body_verts if abs(p.z - 0.72) <= 0.04 and p.x * sign > 0.01]
        if pts:
            cy_p = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts))
            outer_x = max(abs(p.x) for p in pts)
        else:
            cy_p, outer_x = 0.0, 0.19
        px = sign * (outer_x - 0.004)
        pocket = bcr.make_beveled_box(
            f"CargoPocket_{side}",
            (0.013, 0.096, 0.122),
            loc=(px, cy_p, 0.72),
            rot=(0.0, sign * -0.05, 0.0),
            bevel=0.004,
            segments=1,
            uv_scale=2.8,
        )
        flap = bcr.make_beveled_box(
            f"CargoPocketFlap_{side}",
            (0.016, 0.100, 0.028),
            loc=(px + sign * 0.0015, cy_p, 0.774),
            rot=(0.0, sign * -0.08, 0.0),
            bevel=0.003,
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

    # 6. Assemble L2_Outer_FieldJacket + Compressed_UnderVest ShapeKey (default=0.0: relaxed clean survival jacket!)
    # Keep jacket_outer & collar_shirt joined cleanly with 2 material slots
    bcr.assign_mat(collar_shirt, mat_collar)
    # Placeholder jacket mat before Cycles bake
    mat_jacket_tmp = bpy.data.materials.new("_TmpJacketMat")
    bcr.assign_mat(jacket_outer, mat_jacket_tmp)
    l2_obj = bcr.join_objects([jacket_outer, collar_shirt], "L2_Outer_FieldJacket")
    bcr.clean_bone_only_vgroups(l2_obj)
    # Refresh clean weights via DATA_TRANSFER from body_ref for smooth elbow/shoulder bends
    bind_multi_bone_gear(l2_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)
    add_compressed_undervest_shapekey(l2_obj, body_ref, default_value=0.0)

    # 7. Assemble L1_Base_CargoPantsBoots (MPFB2 pants + slim cargo pockets + shoes03 boots + toigo_gloves_short)
    mat_pants_tmp = bpy.data.materials.new("_TmpPantsMat")
    # Assign pocket material using tiled ripstop/cordura (so baked 1:1 pants UVMap stays 100% overlap-free!)
    bcr.assign_mat(pants_base, mat_pants_tmp)
    for cp in cargo_pockets:
        bcr.assign_mat(cp, mat_rig)
    bcr.assign_mat(boots_obj, mat_leather_dark)
    bcr.assign_mat(gloves_obj, mat_rig)

    # Clean survivalist Pilot Viktor: NO Plate Carrier / Vest / Utility Belt / Holster / Knee Pads!
    # Import & place CC0 Backpack flush directly on Viktor's Field Jacket back!
    mat_pack_tmp = bpy.data.materials.new("_TmpPackMat")
    pack_core_only, pack_extras_obj, pack_harness_obj, pack_bounds = build_cc0_survival_backpack(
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

    # 9. Build L4_Head_Beanie (clean ribbed beanie ONLY — no neck gaiter!)
    l4_head = build_beanie_v2(bcr, body_ref, rig, mat_wool)

    # 10. Cycles PBR Baking Pass on REAL UVs (Jacket, Pants, CC0 Backpack Core)!
    # Hide removable modular gear (L4 Pack, L4 Head) & body_ref during Jacket/Pants AO bake
    # so base clothing has clean self-AO with ZERO ghost shadows!
    body_ref.hide_render = True
    body_ref.hide_viewport = True
    for mod_gear in (pack_core_only, pack_extras_obj, pack_harness_obj, l4_head):
        mod_gear.hide_render = True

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

    for mod_gear in (pack_core_only, pack_extras_obj, pack_harness_obj, l4_head):
        mod_gear.hide_render = False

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

    # Finalize L4_Pack_SurvivalBackpack (join baked CC0 core + rescue tag + side lashing straps + soft-weighted harness!)
    bcr.bind_rigid_to_bones(pack_core_only, rig, [("mixamorig:Spine2", 0.88), ("mixamorig:Spine1", 0.12)])
    bcr.bind_rigid_to_bones(pack_extras_obj, rig, [("mixamorig:Spine2", 0.88), ("mixamorig:Spine1", 0.12)])
    for sub in (pack_core_only, pack_extras_obj, pack_harness_obj):
        sub.modifiers.clear()
        sub.parent = None
    l4_pack = bcr.join_objects([pack_core_only, pack_extras_obj, pack_harness_obj], "L4_Pack_SurvivalBackpack")
    l4_pack.parent = rig
    arm_p = l4_pack.modifiers.new("Armature", "ARMATURE")
    arm_p.object = rig
    arm_p.use_vertex_groups = True

    # 11. Finalize L1_Base_CargoPantsBoots (join pants + cargo pockets + boots + gloves, Multi-Bone DATA_TRANSFER!)
    body_ref.hide_viewport = False
    l1_obj = bcr.join_objects([pants_base] + cargo_pockets + [boots_obj, gloves_obj], "L1_Base_CargoPantsBoots")
    bind_multi_bone_gear(l1_obj, body_ref, rig, smooth_iters=2, smooth_factor=0.35)

    # 12. Build bilateral Spine2 Backpack Weapon Anchors (Right=Melee, Left=Firearm) + Fallback Loadout Weapons
    anc_cb, anc_fa, wp_cb, wp_p9 = bcr.build_loadout_weapon_attachments(
        rig, mat_metal, mat_crowbar_red, mat_sole, pack_bounds=pack_bounds
    )

    # Remove temporary reference body mesh
    bpy.data.objects.remove(body_ref, do_unlink=True)

    return {
        "rig": rig,
        "l0": l0_obj,
        "l1": l1_obj,
        "l2": l2_obj,
        "l3": None,
        "l4_pack": l4_pack,
        "l4_head": l4_head,
        "anc_cb": anc_cb,
        "anc_fa": anc_fa,
        "wp_cb": wp_cb,
        "wp_p9": wp_p9,
    }
