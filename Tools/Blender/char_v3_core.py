"""
ZSE Character-Pipeline v3 Core Module (STRICT EXPORT-FREE)

Provides declarative manifest loading, MPFB2 human creation with real facial morph
targets, full-section .mhclo asset fitting (before HelperGeometry removal), clean
masked head extraction, jacket-only splitting for male_casualsuit05, automatic
facial/layer BlendShapes (Blink, BrowAngry, JawOpen, Compressed_UnderVest,
Compressed_Hair), and 3-tier LOD0/LOD1/LOD2 generation.

STRICT SINGLE-OWNER RULE:
This module is strictly export-free and never writes 3D interchange files.
"""

import json
import math
import os
import bpy
import bmesh
from mathutils import Vector, Matrix
from mathutils.kdtree import KDTree

from bl_ext.user_default.mpfb.services.assetservice import AssetService
from bl_ext.user_default.mpfb.services.humanservice import HumanService
from bl_ext.user_default.mpfb.services.locationservice import LocationService
from bl_ext.user_default.mpfb.services.targetservice import TargetService


SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
DEFAULT_MANIFEST_PATH = os.path.join(SCRIPT_DIR, "character_pipeline_manifest.json")

_EXPRESSION_UNIT_MAP = {
    "blink_l": "expression/units/caucasian/eye-left-closure.target.gz",
    "blink_r": "expression/units/caucasian/eye-right-closure.target.gz",
    "brow_l": "expression/units/caucasian/eyebrows-left-down.target.gz",
    "brow_r": "expression/units/caucasian/eyebrows-right-down.target.gz",
    "nose_comp": "expression/units/caucasian/nose-compression.target.gz",
    "mouth_open": "expression/units/caucasian/mouth-open.target.gz",
}

_SECTION_ALIASES = {
    "beard": "clothes",
    "beards": "clothes",
    "clothe": "clothes",
    "clothing": "clothes",
    "brow": "eyebrows",
    "brows": "eyebrows",
    "lash": "eyelashes",
    "lashes": "eyelashes",
    "eye": "eyes",
    "tooth": "teeth",
}


# ---------------------------------------------------------------------------
# Manifest & Geometry Utility Helpers
# ---------------------------------------------------------------------------

def load_manifest(manifest_path=None):
    """Loads character_pipeline_manifest.json (schemaVersion 3.0)."""
    path = os.path.abspath(manifest_path or DEFAULT_MANIFEST_PATH)
    if not os.path.exists(path):
        raise FileNotFoundError(f"Character pipeline manifest not found: {path}")
    with open(path, "r", encoding="utf-8") as fh:
        data = json.load(fh)
    if data.get("schemaVersion") != "3.0":
        raise ValueError(f"Unsupported character manifest schemaVersion: {data.get('schemaVersion')}")
    return data


def get_character_spec(char_id, manifest_path=None):
    """Returns the declarative spec dictionary for a character id or fbxStem."""
    manifest = load_manifest(manifest_path)
    needle = char_id.strip().lower()
    for entry in manifest.get("characters", []):
        if entry.get("id", "").lower() == needle or entry.get("fbxStem", "").lower() == needle:
            return entry
    raise KeyError(f"Character spec '{char_id}' not found in manifest.")


def count_tris(obj):
    """Returns exact triangulated triangle count for a Blender mesh object."""
    if obj is None or obj.type != "MESH" or obj.data is None:
        return 0
    return sum(max(0, len(p.vertices) - 2) for p in obj.data.polygons)


def count_total_tris(objs):
    """Returns total triangle count across an iterable of mesh objects."""
    return sum(count_tris(o) for o in objs if o is not None and o.type == "MESH")


def ensure_canonical_uvmap(obj, uv_name="UVMap"):
    """Ensures a single primary UV layer named 'UVMap' (drops duplicate layers so joins never create UVMap.001)."""
    if obj is None or obj.type != "MESH" or not obj.data.uv_layers:
        return None
    while len(obj.data.uv_layers) > 1:
        obj.data.uv_layers.remove(obj.data.uv_layers[-1])
    layer = obj.data.uv_layers[0]
    layer.name = uv_name
    obj.data.uv_layers.active_index = 0
    layer.active_render = True
    return layer


def _set_smooth(obj, smooth=True):
    if obj and obj.type == "MESH":
        for p in obj.data.polygons:
            p.use_smooth = smooth


def _smoothstep(edge0, edge1, x):
    t = max(0.0, min(1.0, (x - edge0) / (edge1 - edge0 + 1e-8)))
    return t * t * (3.0 - 2.0 * t)


def _apply_modifier_safe(obj, mod):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)


def _clean_mixamo_vgroups(obj, bone_limit=4):
    for vg in list(obj.vertex_groups):
        if not vg.name.startswith("mixamorig:"):
            obj.vertex_groups.remove(vg)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    if obj.vertex_groups:
        bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=bone_limit)
        bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)


# ---------------------------------------------------------------------------
# MPFB2 Target & Asset Resolution
# ---------------------------------------------------------------------------

def resolve_mpfb_target_path(rel_target):
    """
    Resolves a relative MPFB2 target path (e.g. 'chin/chin-prominent-incr.target.gz')
    inside LocationService.get_mpfb_data('targets').
    """
    tdir = str(LocationService.get_mpfb_data("targets"))
    rel_clean = str(rel_target).replace("\\", "/").lstrip("/")

    candidates = [
        os.path.join(tdir, *rel_clean.split("/")),
    ]
    if not rel_clean.lower().endswith((".target.gz", ".target")):
        candidates.append(os.path.join(tdir, *(rel_clean + ".target.gz").split("/")))
        candidates.append(os.path.join(tdir, *(rel_clean + ".target").split("/")))

    for cand in candidates:
        if os.path.isfile(cand):
            return os.path.abspath(cand)

    # Case-insensitive basename fallback scan
    want_names = {os.path.basename(rel_clean).lower()}
    base_no_ext = os.path.basename(rel_clean).lower()
    if not base_no_ext.endswith((".target.gz", ".target")):
        want_names.add(base_no_ext + ".target.gz")
        want_names.add(base_no_ext + ".target")
    for root, _, files in os.walk(tdir):
        for fn in files:
            if fn.lower() in want_names:
                return os.path.abspath(os.path.join(root, fn))

    raise FileNotFoundError(f"MPFB2 target '{rel_target}' not found under '{tdir}'.")


def find_mpfb_asset_path(section, stem):
    """
    Finds an installed CC0 MPFB2 .mhclo asset path across all sections:
    clothes, hair, eyebrows, eyelashes, eyes, teeth, tongue (plus beard -> clothes).
    """
    AssetService.update_all_asset_lists()
    sec_norm = _SECTION_ALIASES.get(section.strip().lower(), section.strip().lower())
    search_sections = [sec_norm]
    if sec_norm != "clothes":
        search_sections.append("clothes")

    stem_low = stem.strip().lower()
    for sec in search_sections:
        try:
            assets = AssetService.list_mhclo_assets(sec)
        except Exception:
            continue
        for p in assets:
            ps = str(p)
            if os.path.splitext(os.path.basename(ps))[0].lower() == stem_low:
                return os.path.abspath(ps)

    raise FileNotFoundError(
        f"MPFB2 asset '{section}/{stem}' not found in sections {search_sections}."
    )


def resolve_mpfb_skin_diffuse(skin_stem):
    """
    Resolves the real diffuse PNG path for an installed MPFB2 skin mhmat asset
    (e.g. 'middleage_caucasian_male' -> '.../middleage_lightskinned_male_diffuse.png').
    """
    AssetService.update_all_asset_lists()
    needle = skin_stem.strip().lower()
    for p in AssetService.list_mhmat_assets("skins"):
        ps = str(p)
        if os.path.splitext(os.path.basename(ps))[0].lower() == needle:
            sdir = os.path.dirname(ps)
            with open(ps, "r", encoding="utf-8", errors="ignore") as fh:
                for line in fh:
                    stripped = line.strip()
                    if stripped.lower().startswith("diffusetexture"):
                        parts = stripped.split(None, 1)
                        if len(parts) == 2:
                            cand = os.path.join(sdir, parts[1].strip())
                            if os.path.isfile(cand):
                                return os.path.abspath(cand)
            for fn in sorted(os.listdir(sdir)):
                if fn.lower().endswith((".png", ".jpg", ".tga")):
                    return os.path.abspath(os.path.join(sdir, fn))
    raise FileNotFoundError(f"MPFB2 skin diffuse texture for '{skin_stem}' not found.")


# ---------------------------------------------------------------------------
# MPFB2 Human Factory (with Facial Morph Targets & HelperGeometry Kept)
# ---------------------------------------------------------------------------

def create_mpfb_human_v3(macro_dict, face_morphs=None, target_height=1.80):
    """
    Creates an MPFB2 human + mixamo_unity 64-bone rig with real facial morph targets
    applied before refit/bake, normalized to exact target_height with feet at Z=0.
    HelperGeometry remains intact so .mhclo barycentric fitting stays 100% valid.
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

    applied_morphs = 0
    if face_morphs:
        items = face_morphs.items() if isinstance(face_morphs, dict) else face_morphs
        for rel_target, weight in items:
            w = float(weight)
            if abs(w) < 1e-5:
                continue
            full_path = resolve_mpfb_target_path(rel_target)
            TargetService.load_target(h, full_path, weight=w)
            applied_morphs += 1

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
    scale_f = float(target_height) / max(0.1, (max_z - min_z))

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

    h["v3_applied_morphs"] = applied_morphs
    h["v3_target_height"] = float(target_height)
    print(f"[CHAR V3] Human created (height={target_height:.2f}m, face_morphs={applied_morphs})")
    return h, rig


def remove_helper_geometry_v3(obj):
    """Permanently strips Mask modifiers and HelperGeometry/JointCubes vertices."""
    for mod in list(obj.modifiers):
        if mod.type == "MASK":
            obj.modifiers.remove(mod)

    helper_idxs = {
        obj.vertex_groups[n].index
        for n in ("HelperGeometry", "JointCubes")
        if n in obj.vertex_groups
    }
    if not helper_idxs:
        return

    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    dvert_layer = bm.verts.layers.deform.active
    to_del = []
    if dvert_layer is not None:
        for v in bm.verts:
            dv = v[dvert_layer]
            if any(idx in dv and dv[idx] > 0.5 for idx in helper_idxs):
                to_del.append(v)
    if to_del:
        bmesh.ops.delete(bm, geom=to_del, context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


# ---------------------------------------------------------------------------
# Full-Section .mhclo Asset Loader & Masking
# ---------------------------------------------------------------------------

def _dir_has_image(asset_dir):
    return any(fn.lower().endswith((".png", ".jpg", ".tga")) for fn in os.listdir(asset_dir))


def load_mpfb_mhclo_v3(
    basemesh,
    section,
    stem,
    asset_type="Clothes",
    max_tris=None,
    fallback_eyebrow_card="eyebrow005",
    allow_heavy_strand_eyebrows=False,
):
    """
    Loads and barycentrically fits an MPFB2 .mhclo asset onto basemesh BEFORE
    removing HelperGeometry. Automatically normalizes UVs to 'UVMap' and smooth shading.

    For ultra-dense untextured strand eyebrows (e.g. mindfront_eyebrows_05 at 35k tris),
    unless allow_heavy_strand_eyebrows=True, replaces the runtime mesh carrier with
    the clean curved alpha-card mesh ('eyebrow005', 192 tris) while preserving the
    original asset directory metadata so LOD0 stays strictly within 14k-19k tris.
    """
    sec_norm = _SECTION_ALIASES.get(section.strip().lower(), section.strip().lower())
    path = find_mpfb_asset_path(sec_norm, stem)
    asset_dir = os.path.dirname(path)
    used_carrier_path = path
    used_carrier_dir = asset_dir
    used_carrier_swap = False

    if (
        sec_norm == "eyebrows"
        and not allow_heavy_strand_eyebrows
        and not _dir_has_image(asset_dir)
    ):
        # Measure OBJ face count before loading 21k-vert hair-strand eyebrow asset
        obj_files = [f for f in os.listdir(asset_dir) if f.lower().endswith(".obj")]
        face_count = 0
        if obj_files:
            with open(os.path.join(asset_dir, obj_files[0]), "r", encoding="utf-8", errors="ignore") as fh:
                face_count = sum(1 for line in fh if line.startswith("f "))
        if face_count > 1200 and fallback_eyebrow_card:
            used_carrier_path = find_mpfb_asset_path("eyebrows", fallback_eyebrow_card)
            used_carrier_dir = os.path.dirname(used_carrier_path)
            used_carrier_swap = True
            print(
                f"[CHAR V3] Dense strand eyebrows '{stem}' ({face_count} polys, no texture) "
                f"mapped onto low-poly carrier '{fallback_eyebrow_card}' for real-time LOD0 budget."
            )

    obj = HumanService.add_mhclo_asset(
        used_carrier_path,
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
    _set_smooth(obj, True)

    if max_tris is not None and count_tris(obj) > int(max_tris):
        cur_tris = count_tris(obj)
        ratio = max(0.08, min(0.99, float(max_tris) / float(cur_tris)))
        saved_parent = obj.parent
        saved_arms = [(m.name, m.object) for m in obj.modifiers if m.type == "ARMATURE"]
        for m in list(obj.modifiers):
            if m.type == "ARMATURE":
                obj.modifiers.remove(m)
        obj.parent = None
        dec = obj.modifiers.new("V3_OptDecimate", "DECIMATE")
        dec.decimate_type = "COLLAPSE"
        dec.ratio = ratio
        dec.use_collapse_triangulate = False
        _apply_modifier_safe(obj, dec)
        _set_smooth(obj, True)
        ensure_canonical_uvmap(obj)
        if saved_parent is not None:
            obj.parent = saved_parent
        for aname, aobj in saved_arms:
            am = obj.modifiers.new(aname, "ARMATURE")
            am.object = aobj
            am.use_vertex_groups = True

    obj["v3_section"] = sec_norm
    obj["v3_asset_stem"] = stem
    obj["v3_asset_dir"] = used_carrier_dir
    obj["v3_source_asset_dir"] = asset_dir
    obj["v3_carrier_swap"] = used_carrier_swap
    return obj, used_carrier_dir


def _mesh_islands(obj):
    """Returns connected vertex-component islands sorted descending by vertex count."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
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
        xs = [bm.verts[i].co.x for i in comp]
        islands.append({
            "verts": comp,
            "count": len(comp),
            "zmin": min(zs),
            "zmax": max(zs),
            "xmin": min(xs),
            "xmax": max(xs),
            "xmean": sum(xs) / max(1, len(xs)),
        })
    bm.free()
    islands.sort(key=lambda d: -d["count"])
    return islands


def _make_vertex_subset(src_obj, v_keep, obj_name):
    new_data = src_obj.data.copy()
    new_data.name = obj_name + "_Mesh"
    o = bpy.data.objects.new(obj_name, new_data)
    bpy.context.collection.objects.link(o)
    for vg in src_obj.vertex_groups:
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
    _set_smooth(o, True)
    for key in ("v3_asset_dir", "v3_source_asset_dir", "v3_asset_stem"):
        if key in src_obj:
            o[key] = src_obj[key]
    return o


def extract_masked_head_and_hands_v3(
    basemesh,
    rig,
    name="L0_HeadSkin",
    min_z_fallback=1.45,
    keep_hands=False,
    keep_forearms=False,
    keep_knees=False,
    keep_feet=False,
    bare_forearm_side=None,
    bare_foot_side=None,
    bare_upper_arm_side=None,
    keep_emaciated_ribs=False,
    keep_midriff=False,
):
    """
    Applies MPFB2 Mask modifiers into a clean permanent mesh copy — ZERO face/head decimation!
    When zombie bare regions are requested (keep_hands/keep_forearms/keep_knees/keep_feet/
    bare_upper_arm_side/keep_midriff), covered garment Delete.* mask modifiers are temporarily
    disabled so exposed skin under torn knees, torn sleeves, short sleeves, crop tops, or
    removed shoes is 100% solid & leak-proof while keeping MPFB2's unified body UV.
    """
    need_bare_under_cloth = bool(
        keep_forearms or keep_knees or keep_feet or bare_upper_arm_side or keep_emaciated_ribs or keep_midriff
    )
    arm_mods = [m for m in basemesh.modifiers if m.type == "ARMATURE"]
    prev_arm_states = [m.show_viewport for m in arm_mods]
    for m in arm_mods:
        m.show_viewport = False

    # Temporarily disable garment Delete.* masks if we need real intact skin under ripped knees/sleeves/missing shoes
    disabled_masks = []
    if need_bare_under_cloth:
        for m in basemesh.modifiers:
            if m.type == "MASK" and m.show_viewport:
                vg_name = (m.vertex_group or "").lower()
                if "helper" not in vg_name and "joint" not in vg_name:
                    m.show_viewport = False
                    disabled_masks.append(m)

    deps = bpy.context.evaluated_depsgraph_get()
    eval_obj = basemesh.evaluated_get(deps)
    new_mesh = bpy.data.meshes.new_from_object(eval_obj, preserve_all_data_layers=True, depsgraph=deps)
    new_mesh.name = name + "_Mesh"

    for m in disabled_masks:
        m.show_viewport = True
    for m, st in zip(arm_mods, prev_arm_states):
        m.show_viewport = st

    obj = bpy.data.objects.new(name, new_mesh)
    bpy.context.collection.objects.link(obj)
    obj.matrix_world = basemesh.matrix_world.copy()

    for vg in basemesh.vertex_groups:
        if vg.name not in obj.vertex_groups:
            obj.vertex_groups.new(name=vg.name)

    def _side_matches(x_val, side_spec):
        if side_spec is None or side_spec == "both":
            return True
        if side_spec == "right":
            return x_val <= 0.02
        if side_spec == "left":
            return x_val >= -0.02
        return True

    hand_vg_idxs = set()
    forearm_vg_idxs = set()
    upperarm_vg_idxs = set()
    if keep_hands or keep_forearms or bare_upper_arm_side:
        for vg in obj.vertex_groups:
            low = vg.name.lower()
            if "hand" in low:
                hand_vg_idxs.add(vg.index)
            if "forearm" in low:
                forearm_vg_idxs.add(vg.index)
            if low.endswith(":leftarm") or low.endswith(":rightarm"):
                upperarm_vg_idxs.add(vg.index)

    knee_centers = []
    if keep_knees:
        for bn in ("mixamorig:LeftLeg", "mixamorig:RightLeg"):
            if bn in rig.data.bones:
                knee_centers.append(Vector(rig.data.bones[bn].head_local))

    foot_centers = []
    if keep_feet:
        for side_lbl, bn in (("left", "mixamorig:LeftFoot"), ("right", "mixamorig:RightFoot")):
            if bn in rig.data.bones and _side_matches(rig.data.bones[bn].head_local.x, bare_foot_side):
                foot_centers.append(Vector(rig.data.bones[bn].head_local))

    neck_z = rig.data.bones["mixamorig:Neck"].head_local.z if "mixamorig:Neck" in rig.data.bones else (min_z_fallback + 0.08)
    spine2_z = rig.data.bones["mixamorig:Spine2"].head_local.z if "mixamorig:Spine2" in rig.data.bones else (neck_z - 0.30)

    # Remove HelperGeometry/JointCubes vertices just in case any slipped through
    helper_idxs = {
        obj.vertex_groups[n].index
        for n in ("HelperGeometry", "JointCubes")
        if n in obj.vertex_groups
    }

    bm = bmesh.new()
    bm.from_mesh(obj.data)
    dvert_layer = bm.verts.layers.deform.active
    to_del = []
    for f in bm.faces:
        c = f.calc_center_median()
        if dvert_layer is not None and helper_idxs:
            if any(gi in v[dvert_layer] and v[dvert_layer][gi] > 0.5 for v in f.verts for gi in helper_idxs):
                to_del.append(f)
                continue

        is_head = (c.z >= min_z_fallback and abs(c.x) <= 0.145)
        if is_head:
            continue

        keep_it = False
        # Exposed collar / upper chest / emaciated ribcage strip
        if keep_emaciated_ribs and c.y < 0.055 and abs(c.x) <= 0.165 and (spine2_z - 0.04) <= c.z <= (neck_z + 0.02):
            keep_it = True

        # Midriff/waist band for crop-top or heavy forward-bending torso garments (e.g. Bruiser Charge!)
        if not keep_it and keep_midriff:
            hips_z = rig.data.bones["mixamorig:Hips"].head_local.z if "mixamorig:Hips" in rig.data.bones else 0.90
            if abs(c.x) <= 0.185 and (hips_z - 0.04) <= c.z <= (spine2_z + 0.12):
                keep_it = True

        if not keep_it and dvert_layer is not None:
            if keep_hands and hand_vg_idxs:
                for v in f.verts:
                    dv = v[dvert_layer]
                    if any(gi in dv and dv[gi] > 0.22 for gi in hand_vg_idxs):
                        keep_it = True
                        break
            if not keep_it and keep_forearms and forearm_vg_idxs and _side_matches(c.x, bare_forearm_side):
                for v in f.verts:
                    dv = v[dvert_layer]
                    if any(gi in dv and dv[gi] > 0.20 for gi in forearm_vg_idxs):
                        keep_it = True
                        break
            if not keep_it and bare_upper_arm_side and upperarm_vg_idxs and _side_matches(c.x, bare_upper_arm_side):
                h_sc = float(rig.data.bones["mixamorig:Head"].tail_local.z / 1.80) if (rig and "mixamorig:Head" in rig.data.bones) else 1.0
                if abs(c.x) >= 0.19 * h_sc:
                    for v in f.verts:
                        dv = v[dvert_layer]
                        if any(gi in dv and dv[gi] > 0.20 for gi in upperarm_vg_idxs):
                            keep_it = True
                            break

        if not keep_it and keep_knees and knee_centers:
            for kc in knee_centers:
                if abs(c.z - kc.z) <= 0.105 and math.hypot(c.x - kc.x, c.y - kc.y) <= 0.105:
                    keep_it = True
                    break

        if not keep_it and keep_feet and foot_centers:
            for fc in foot_centers:
                if c.z <= fc.z + 0.145 and abs(c.x - fc.x) <= 0.115:
                    keep_it = True
                    break

        if not keep_it:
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
    _set_smooth(obj, True)
    return obj


def split_outfit_islands_v3(suit_obj, keep_mode="all", rig=None):
    """
    Splits MPFB2 multi-part suits (casualsuit03/01/06/02, worksuit01, sportsuit01) cleanly.
    keep_mode:
      - 'all': keep all major islands (drops tiny <12-vert specks)
      - 'top_only': keep upper garment/collar/sleeves (drops trousers & female_casualsuit02 skirt!)
      - 'pants_only': keep only trouser/leg island (zmin < 0.48)
      - 'worksuit_full': keep suit body + sleeves + belt loops (drops tiny <12-vert floating dots)
    """
    for m in list(suit_obj.modifiers):
        suit_obj.modifiers.remove(m)
    suit_obj.parent = None

    islands = _mesh_islands(suit_obj)
    if not islands:
        return suit_obj

    h_scale = float(rig.data.bones["mixamorig:Head"].tail_local.z / 1.80) if (rig and "mixamorig:Head" in rig.data.bones) else 1.0
    knee_cut_z = 0.48 * h_scale
    skirt_max_z = 1.15 * h_scale

    keep_verts = set()
    for isl in islands:
        if isl["count"] < 12:
            continue
        is_pants = isl["zmin"] < knee_cut_z and isl["zmax"] < 1.25 * h_scale
        is_skirt_or_belt = (isl["zmax"] <= skirt_max_z and isl["zmin"] >= knee_cut_z * 1.1)
        if keep_mode == "pants_only":
            if is_pants:
                keep_verts |= isl["verts"]
        elif keep_mode == "top_only":
            if not is_pants and not is_skirt_or_belt:
                keep_verts |= isl["verts"]
        elif keep_mode in ("all", "worksuit_full"):
            keep_verts |= isl["verts"]
        else:
            keep_verts |= isl["verts"]

    if not keep_verts:
        # Safety fallback: never return an empty mesh
        keep_verts = islands[0]["verts"]

    out_name = f"{suit_obj.name}_{keep_mode}"
    subset = _make_vertex_subset(suit_obj, keep_verts, out_name)
    bpy.data.objects.remove(suit_obj, do_unlink=True)
    return subset


def _curl_open_boundary_cuff(bm, boundary_edges, center_ref, out_push=0.0045, fold_len=0.0085, thickness=0.0032):
    """
    Creates a thick rolled/curled cloth cuff along a newly cut open edge loop
    so torn knees and torn sleeves look like folded fabric instead of paper-thin holes!
    """
    if not boundary_edges:
        return
    # Duplicate boundary verts to build outer lip + folded rim ring
    lip_geom = bmesh.ops.extrude_edge_only(bm, edges=boundary_edges)["geom"]
    lip_verts = [g for g in lip_geom if isinstance(g, bmesh.types.BMVert)]
    lip_edges = [g for g in lip_geom if isinstance(g, bmesh.types.BMEdge)]
    if not lip_verts:
        return
    bm.normal_update()
    for v in lip_verts:
        rad = v.co - center_ref
        if rad.length > 1e-4:
            rad_n = rad.normalized()
        else:
            rad_n = v.normal
        v.co += rad_n * out_push + v.normal * (thickness * 0.5)

    # Second short roll-back ring creating real 3D cuff thickness
    roll_geom = bmesh.ops.extrude_edge_only(bm, edges=lip_edges)["geom"]
    roll_verts = [g for g in roll_geom if isinstance(g, bmesh.types.BMVert)]
    bm.normal_update()
    for v in roll_verts:
        rad = v.co - center_ref
        rad_n = rad.normalized() if rad.length > 1e-4 else v.normal
        v.co += rad_n * (out_push * 0.65) + Vector((0.0, 0.0, -fold_len * 0.35))
        # Subtle organic fold wobble
        wob = 0.0014 * math.sin(v.co.x * 95.0 + v.co.z * 110.0)
        v.co += rad_n * wob
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)


def cut_and_roll_torn_knees_v3(pants_obj, rig, side="both"):
    """
    Subdivides front knee quads for smooth organic elliptical openings over Crawler's
    knee(s) on pants_obj and folds a thin realistic frayed denim rim (0% blocky steps,
    0% thick lip-like welts) revealing intact scraped knee skin underneath.
    """
    bm = bmesh.new()
    bm.from_mesh(pants_obj.data)
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    targets = []
    if side in ("both", "right") and "mixamorig:RightLeg" in rig.data.bones:
        targets.append(("right", Vector(rig.data.bones["mixamorig:RightLeg"].head_local), 0.044, 0.052, 0.006))
    if side in ("both", "left") and "mixamorig:LeftLeg" in rig.data.bones:
        targets.append(("left", Vector(rig.data.bones["mixamorig:LeftLeg"].head_local), 0.040, 0.046, -0.009))

    # Subdivide front knee region 1x before cutting so openings are rounded & organic (0 rectangular stairs!)
    sub_edges = set()
    for _lbl, kc, rx, rz, z_bias in targets:
        for e in bm.edges:
            mid = 0.5 * (e.verts[0].co + e.verts[1].co)
            if mid.y <= kc.y + 0.028 and abs(mid.x - kc.x) <= rx * 1.9 and abs(mid.z - (kc.z + z_bias)) <= rz * 1.9:
                sub_edges.add(e)
    if sub_edges:
        bmesh.ops.subdivide_edges(bm, edges=list(sub_edges), cuts=1, use_grid_fill=True)
        bm.verts.ensure_lookup_table()
        bm.edges.ensure_lookup_table()
        bm.faces.ensure_lookup_table()

    all_del_faces = set()
    cut_info = []
    for lbl, kc, rx, rz, z_bias in targets:
        del_faces = []
        for f in bm.faces:
            c = f.calc_center_median()
            # Front of knee only (-Y is forward in Blender!)
            if c.y > kc.y + 0.012:
                continue
            if abs(c.x - kc.x) > rx * 1.40:
                continue
            dz = c.z - (kc.z + z_bias)
            dx = c.x - kc.x
            ang = math.atan2(dz, dx)
            # Subtle organic asymmetric rip perturbation (slightly taller than wide!)
            rip_mod = 1.0 + 0.16 * math.sin(ang * 3.0 + (0.7 if lbl == "right" else 2.1)) + 0.09 * math.cos(ang * 5.0)
            norm_d = math.sqrt((dx / (rx * rip_mod)) ** 2 + (dz / (rz * rip_mod)) ** 2)
            if norm_d < 1.0:
                del_faces.append(f)
        if del_faces:
            cut_info.append((lbl, kc))
            all_del_faces.update(del_faces)

    if all_del_faces:
        bmesh.ops.delete(bm, geom=list(all_del_faces), context="FACES")
        bm.edges.ensure_lookup_table()
        # Thin frayed denim edge (ZERO bulky double-welt "lips" on knees!)
        for lbl, kc in cut_info:
            ring_edges = [
                e for e in bm.edges
                if len(e.link_faces) == 1
                and e.verts[0].co.y <= kc.y + 0.024
                and abs(e.verts[0].co.z - kc.z) <= 0.095
                and abs(e.verts[0].co.x - kc.x) <= 0.085
            ]
            _curl_open_boundary_cuff(bm, ring_edges, kc, out_push=0.0018, fold_len=0.0036, thickness=0.0012)

    bm.to_mesh(pants_obj.data)
    bm.free()
    pants_obj.data.update()
    ensure_canonical_uvmap(pants_obj)
    _set_smooth(pants_obj, True)
    print(f"[CHAR V3] Cut & frayed torn knees ({side}) on '{pants_obj.name}' (deleted={len(all_del_faces)} faces)")
    return pants_obj


def tear_sleeve_with_cuff_v3(suit_obj, rig, side="right", body_ref=None):
    """
    Trims one sleeve cleanly at mid-upper-arm (~50% shoulder -> elbow) on Bruiser and
    rolls/frays a clean torn fabric cuff rim exposing bulky bare arm skin underneath.
    Removes ALL forearm/hand-weighted faces and any detached wrist cuff islands regardless
    of arm bend or radial distance from the upper-arm axis.
    """
    is_right = (side == "right")
    side_pfx = "Right" if is_right else "Left"
    arm_bn = f"mixamorig:{side_pfx}Arm"
    fa_bn = f"mixamorig:{side_pfx}ForeArm"
    ha_bn = f"mixamorig:{side_pfx}Hand"
    if arm_bn not in rig.data.bones or fa_bn not in rig.data.bones:
        return suit_obj

    p_sh = Vector(rig.data.bones[arm_bn].head_local)
    p_el = Vector(rig.data.bones[fa_bn].head_local)
    p_wr = Vector(rig.data.bones[ha_bn].head_local) if ha_bn in rig.data.bones else (p_el + (p_el - p_sh))
    p_tip = Vector(rig.data.bones[ha_bn].tail_local) if ha_bn in rig.data.bones else (p_wr + (p_wr - p_el) * 0.45)
    axis = p_el - p_sh
    arm_len = max(0.08, axis.length)
    axis_n = axis / arm_len

    def _seg_dist(pt, a, b):
        ab = b - a
        l2 = ab.length_squared
        if l2 < 1e-8:
            return (pt - a).length
        t = max(0.0, min(1.0, (pt - a).dot(ab) / l2))
        return (pt - (a + ab * t)).length

    # Build optional bone-weight lookup from suit_obj or body_ref (catches detached cuffs even when bent off-axis!)
    lower_vg_names = {fa_bn, ha_bn}
    lower_suit_idxs = {vg.index for vg in suit_obj.vertex_groups if vg.name in lower_vg_names}
    kd_body = None
    body_is_lower = []
    if body_ref is not None and body_ref.type == "MESH":
        b_lower_idxs = {vg.index for vg in body_ref.vertex_groups if vg.name in lower_vg_names}
        if b_lower_idxs:
            b_verts = body_ref.data.vertices
            kd_body = KDTree(len(b_verts))
            for i, bv in enumerate(b_verts):
                kd_body.insert(bv.co, i)
                w_low = sum(g.weight for g in bv.groups if g.group in b_lower_idxs)
                body_is_lower.append(w_low >= 0.22)
            kd_body.balance()

    bm = bmesh.new()
    bm.from_mesh(suit_obj.data)
    bm.verts.ensure_lookup_table()
    dvert_layer = bm.verts.layers.deform.active

    del_faces = []
    for f in bm.faces:
        c = f.calc_center_median()
        if (is_right and c.x > -0.14) or ((not is_right) and c.x < 0.14):
            continue

        # 1) Delete ANY face weighted to ForeArm/Hand (on suit_obj or nearest body_ref vertex)
        is_lower_bone = False
        if dvert_layer is not None and lower_suit_idxs:
            for v in f.verts:
                dv = v[dvert_layer]
                if any(gi in dv and dv[gi] >= 0.15 for gi in lower_suit_idxs):
                    is_lower_bone = True
                    break
        if not is_lower_bone and kd_body is not None:
            for v in f.verts:
                _loc, b_idx, b_dist = kd_body.find(v.co)
                if b_dist <= 0.085 and body_is_lower[b_idx]:
                    is_lower_bone = True
                    break
        if not is_lower_bone:
            # 2) Delete ANY face close to ForeArm -> Hand -> HandTip segment (no rad_dist blindspot!)
            if _seg_dist(c, p_el, p_wr) <= 0.135 or _seg_dist(c, p_wr, p_tip) <= 0.125:
                is_lower_bone = True

        if is_lower_bone:
            del_faces.append(f)
            continue

        # 3) Organic tear at mid-upper-arm (~0.50 shoulder -> elbow, smooth amplitude, no shoulder sawtooth)
        rel = c - p_sh
        proj = rel.dot(axis_n)
        rad_vec = rel - axis_n * proj
        rad_dist = rad_vec.length
        if rad_dist > 0.155:
            continue
        ang = math.atan2(rad_vec.z, rad_vec.y)
        cut_t = 0.50 + 0.055 * math.sin(ang * 3.0 + 0.8) + 0.025 * math.cos(ang * 5.0 - 1.1)
        if proj > arm_len * cut_t:
            del_faces.append(f)

    if del_faces:
        bmesh.ops.delete(bm, geom=del_faces, context="FACES")

        # 4) Remove any orphaned/detached small sleeve-cuff island remaining past the upper-arm midpoint on torn side
        bm.verts.ensure_lookup_table()
        visited = set()
        extra_del_v = []
        for v in bm.verts:
            if v.index in visited:
                continue
            comp = []
            stack = [v]
            visited.add(v.index)
            while stack:
                cur = stack.pop()
                comp.append(cur)
                for e in cur.link_edges:
                    ov = e.other_vert(cur)
                    if ov.index not in visited:
                        visited.add(ov.index)
                        stack.append(ov)
            if len(comp) < 220:
                cx = sum(u.co.x for u in comp) / len(comp)
                if (is_right and cx < -0.26) or ((not is_right) and cx > 0.26):
                    extra_del_v.extend(comp)
        if extra_del_v:
            bmesh.ops.delete(bm, geom=extra_del_v, context="VERTS")

        bm.edges.ensure_lookup_table()
        cut_center = p_sh + axis_n * (arm_len * 0.50)
        cuff_edges = []
        for e in bm.edges:
            if len(e.link_faces) != 1:
                continue
            mid = 0.5 * (e.verts[0].co + e.verts[1].co)
            if (is_right and mid.x > -0.14) or ((not is_right) and mid.x < 0.14):
                continue
            rel = mid - p_sh
            proj = rel.dot(axis_n)
            rad_d = (rel - axis_n * proj).length
            if arm_len * 0.30 <= proj <= arm_len * 0.78 and rad_d <= 0.145:
                cuff_edges.append(e)
        _curl_open_boundary_cuff(bm, cuff_edges, cut_center, out_push=0.0022, fold_len=0.0048, thickness=0.0016)

    bm.to_mesh(suit_obj.data)
    bm.free()
    suit_obj.data.update()
    ensure_canonical_uvmap(suit_obj)
    _set_smooth(suit_obj, True)
    print(f"[CHAR V3] Torn sleeve with rolled cuff ({side}) on '{suit_obj.name}' (deleted={len(del_faces)} faces)")
    return suit_obj


def remove_one_shoe_v3(shoe_obj, rig=None, drop_side="right"):
    """Cleanly drops one shoe island (Blender -X = right, +X = left when facing -Y)."""
    islands = _mesh_islands(shoe_obj)
    if len(islands) <= 1:
        # Fallback vertex split by X sign
        bm = bmesh.new()
        bm.from_mesh(shoe_obj.data)
        del_v = [v for v in bm.verts if (v.co.x < 0.0 if drop_side == "right" else v.co.x > 0.0)]
        if del_v:
            bmesh.ops.delete(bm, geom=del_v, context="VERTS")
        bm.to_mesh(shoe_obj.data)
        bm.free()
        shoe_obj.data.update()
        return shoe_obj

    keep_verts = set()
    for isl in islands:
        is_right_shoe = isl["xmean"] < 0.0
        if (drop_side == "right" and not is_right_shoe) or (drop_side == "left" and is_right_shoe):
            keep_verts |= isl["verts"]

    bm = bmesh.new()
    bm.from_mesh(shoe_obj.data)
    bm.verts.ensure_lookup_table()
    del_v = [v for v in bm.verts if v.index not in keep_verts]
    if del_v:
        bmesh.ops.delete(bm, geom=del_v, context="VERTS")
    bm.to_mesh(shoe_obj.data)
    bm.free()
    shoe_obj.data.update()
    ensure_canonical_uvmap(shoe_obj)
    _set_smooth(shoe_obj, True)
    print(f"[CHAR V3] Removed {drop_side} shoe island from '{shoe_obj.name}' (kept_verts={len(keep_verts)})")
    return shoe_obj


def fray_garment_hem_v3(obj, z_max, amplitude=0.018, seed=17):
    """Organic ragged hem weathering on bottom open garment hems (not cartoonish sawtooth!)."""
    if obj is None or obj.type != "MESH":
        return obj
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.normal_update()

    # Collect open boundary vertices near or below z_max
    hem_verts = set()
    for e in bm.edges:
        if len(e.link_faces) == 1:
            for v in e.verts:
                if v.co.z <= z_max:
                    hem_verts.add(v.index)

    phase = float(seed) * 0.73
    for vi in hem_verts:
        v = bm.verts[vi]
        ang = math.atan2(v.co.y, v.co.x)
        # Multi-frequency organic wave (gentle uneven tears, never sharp zigzag!)
        wave = (
            0.52 * math.sin(ang * 3.0 + phase + v.co.x * 11.0)
            + 0.30 * math.sin(ang * 7.0 - phase * 1.4 + v.co.y * 17.0)
            + 0.18 * math.cos(ang * 13.0 + phase * 2.1)
        )
        v.co.z += amplitude * wave
        # Tiny outward curl simulating worn/stretched loose hem fabric
        out_xy = Vector((v.co.x, v.co.y, 0.0))
        if out_xy.length > 0.02:
            v.co += out_xy.normalized() * (0.0022 * max(0.0, -wave))

    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    _set_smooth(obj, True)
    print(f"[CHAR V3] Frayed hem on '{obj.name}' (z<={z_max:.2f}, hem_verts={len(hem_verts)})")
    return obj


def split_casualsuit05_jacket_only(suit_obj, collar_clearance=0.0025, rig=None):
    """
    Splits MPFB2 male_casualsuit05 into (jacket_outer, collar_shirt) and DISCARDS the
    pants island (Viktor v3 wears genuine cortu_cargo_pants!).
    Applies gentle outward collar/lapel clearance to prevent neck or strap clipping.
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

    upper_islands = []
    for comp, zmin, zmax, count in islands:
        if zmin >= 0.40:
            upper_islands.append((comp, count))

    upper_islands.sort(key=lambda x: -x[1])
    jacket_vidxs = upper_islands[0][0] if upper_islands else set()
    collar_vidxs = set()
    for comp, _ in upper_islands[1:]:
        collar_vidxs |= comp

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
        _set_smooth(o, True)
        return o

    jacket_outer = _make_subset(jacket_vidxs, "V3_JacketOuter")
    collar_shirt = _make_subset(collar_vidxs, "V3_JacketCollarShirt")

    # Gentle lapel / collar clearance push so straps & neck skin never clip through lapels
    if collar_clearance > 0.0 and len(collar_shirt.data.vertices) > 0:
        neck_z = 1.49
        if rig is not None and "mixamorig:Neck" in rig.data.bones:
            neck_z = rig.data.bones["mixamorig:Neck"].head_local.z
        bm_c = bmesh.new()
        bm_c.from_mesh(collar_shirt.data)
        bm_c.normal_update()
        for v in bm_c.verts:
            if v.co.z >= neck_z - 0.14 and abs(v.co.x) < 0.125:
                out_vec = Vector((v.co.x, v.co.y, 0.0))
                if out_vec.length > 0.015:
                    out_dir = out_vec.normalized()
                    w = _smoothstep(neck_z - 0.14, neck_z - 0.02, v.co.z)
                    # Push upper lapel gently backward/outward off neck, keep front tidy
                    if v.co.y < -0.02:
                        v.co += out_dir * (collar_clearance * 0.65 * w)
                    else:
                        v.co += out_dir * (collar_clearance * w)
        bm_c.to_mesh(collar_shirt.data)
        bm_c.free()
        collar_shirt.data.update()

    # Copy metadata from source suit
    for key in ("v3_asset_dir", "v3_source_asset_dir", "v3_asset_stem"):
        if key in suit_obj:
            jacket_outer[key] = suit_obj[key]
            collar_shirt[key] = suit_obj[key]

    bpy.data.objects.remove(suit_obj, do_unlink=True)
    return jacket_outer, collar_shirt


def build_eyeballs_v3(rig, mat_eye=None, radius=0.0124, y_offset=-0.0028):
    """Creates left & right polar-UV eyeballs aligned to mixamorig:LeftEye / RightEye."""
    parts = []
    for side, bname in (("L", "mixamorig:LeftEye"), ("R", "mixamorig:RightEye")):
        center = Vector(rig.data.bones[bname].head_local)
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=radius)
        bmesh.ops.rotate(
            bm,
            cent=(0.0, 0.0, 0.0),
            matrix=Matrix.Rotation(math.radians(90.0), 3, "X"),
            verts=bm.verts,
        )
        uv_layer = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
        for f in bm.faces:
            for l in f.loops:
                p = l.vert.co
                if p.y <= 0.001:
                    u = 0.5 + (p.x / radius) * 0.48
                    v = 0.5 + (p.z / radius) * 0.48
                else:
                    u, v = 0.05, 0.05
                l[uv_layer].uv = (u, v)
        bmesh.ops.translate(bm, vec=center + Vector((0.0, y_offset, 0.0)), verts=bm.verts)
        mesh = bpy.data.meshes.new(f"Eye_{side}_Mesh")
        bm.to_mesh(mesh)
        bm.free()
        eye_obj = bpy.data.objects.new(f"Eye_{side}", mesh)
        bpy.context.collection.objects.link(eye_obj)
        _set_smooth(eye_obj, True)
        if mat_eye is not None:
            eye_obj.data.materials.clear()
            eye_obj.data.materials.append(mat_eye)
        vg = eye_obj.vertex_groups.new(name=bname)
        vg.add([v.index for v in eye_obj.data.vertices], 1.0, "REPLACE")
        parts.append(eye_obj)
    return parts


_PART_ID_MAP = {
    "head": 1,
    "eyes": 2,
    "teeth": 3,
    "tongue": 4,
    "lashes": 5,
    "brows": 6,
    "beard": 7,
    "hair": 8,
}


def _tag_part_id(obj, part_id):
    attr = obj.data.attributes.get("v3_part_id")
    if attr is None:
        attr = obj.data.attributes.new(name="v3_part_id", type="INT", domain="POINT")
    vals = [int(part_id)] * len(obj.data.vertices)
    attr.data.foreach_set("value", vals)


def join_l0_parts_with_ranges(parts_dict, rig, name="L0_Body_HeadHands_LOD0"):
    """
    Joins L0 head/facial parts in deterministic sequential order AND tags each vertex
    with an integer 'v3_part_id' attribute so BlendShape targeting is 100% immune to
    Blender join vertex reordering. Returns (l0_obj, part_ranges).
    """
    ordered_keys = ("head", "eyes", "teeth", "tongue", "lashes", "brows", "beard", "hair")
    extra_keys = [k for k in parts_dict.keys() if k not in ordered_keys]
    ordered_entries = []

    for key in list(ordered_keys) + extra_keys:
        val = parts_dict.get(key)
        if not val:
            continue
        items = val if isinstance(val, (list, tuple)) else [val]
        items = [o for o in items if o is not None and o.type == "MESH"]
        if not items:
            continue
        pid = _PART_ID_MAP.get(key, 99)
        for o in items:
            for m in list(o.modifiers):
                if m.type == "ARMATURE":
                    o.modifiers.remove(m)
            o.parent = None
            ensure_canonical_uvmap(o)
            _tag_part_id(o, pid)
            ordered_entries.append((key, o))

    if not ordered_entries:
        raise ValueError("join_l0_parts_with_ranges received zero valid mesh objects.")

    # Join sequentially pair-by-pair so ranges stay clean as well
    acc = ordered_entries[0][1]
    part_ranges = {}
    first_key = ordered_entries[0][0]
    part_ranges[first_key] = [0, len(acc.data.vertices)]

    for key, obj in ordered_entries[1:]:
        bpy.ops.object.select_all(action="DESELECT")
        acc.select_set(True)
        obj.select_set(True)
        bpy.context.view_layer.objects.active = acc
        prev_n = len(acc.data.vertices)
        bpy.ops.object.join()
        acc = bpy.context.view_layer.objects.active
        new_n = len(acc.data.vertices)
        if key in part_ranges:
            part_ranges[key][1] = new_n
        else:
            part_ranges[key] = [prev_n, new_n]

    part_ranges = {k: (v[0], v[1]) for k, v in part_ranges.items()}
    acc.name = name
    acc.data.name = name + "_Mesh"
    ensure_canonical_uvmap(acc)
    _clean_mixamo_vgroups(acc, bone_limit=4)

    acc.parent = rig
    arm = acc.modifiers.new("Armature", "ARMATURE")
    arm.object = rig
    arm.use_vertex_groups = True
    acc["part_ranges_json"] = json.dumps(part_ranges)
    return acc, part_ranges


# ---------------------------------------------------------------------------
# Automatic Facial & Layer BlendShapes
# ---------------------------------------------------------------------------

def _extract_mpfb_unit_deltas(body_ref, target_specs, min_z):
    """
    Computes per-vertex anatomical deltas on a temporary copy of body_ref by applying
    real MPFB2 expression unit targets (without modifying body_ref!).
    MPFB2 target deltas are authored in decimeters; post-bake copies lose MPFB's 0.1
    scale property, so deltas are automatically normalized back to scene meters.
    Returns (pts, kd, deltas).
    """
    tmp_mesh = body_ref.data.copy()
    tmp_obj = bpy.data.objects.new("_TmpExprEval", tmp_mesh)
    bpy.context.collection.objects.link(tmp_obj)
    try:
        if tmp_obj.data.shape_keys:
            tmp_obj.shape_key_clear()
        rest_co = [v.co.copy() for v in tmp_obj.data.vertices]
        for rel_path, weight in target_specs:
            full_path = resolve_mpfb_target_path(rel_path)
            TargetService.load_target(tmp_obj, full_path, weight=float(weight))
        deps = bpy.context.evaluated_depsgraph_get()
        ev = tmp_obj.evaluated_get(deps)
        new_co = [v.co.copy() for v in ev.data.vertices]
        raw_deltas = [new_co[i] - rest_co[i] for i in range(len(rest_co))]
    finally:
        bpy.data.objects.remove(tmp_obj, do_unlink=True)
        bpy.data.meshes.remove(tmp_mesh)

    # Post-bake MPFB2 copies load raw decimeter targets (10x meters): rescale safely to scene meters
    target_h = float(body_ref.get("v3_target_height", 1.80))
    max_raw = max((d.length for d in raw_deltas), default=0.0)
    unit_scale = 0.1 * (target_h / 1.75) if max_raw > 0.04 else 1.0
    deltas = [d * unit_scale for d in raw_deltas]

    pts = [(i, rest_co[i]) for i in range(len(rest_co)) if rest_co[i].z >= min_z]
    kd = KDTree(len(pts))
    for k_idx, (_, co) in enumerate(pts):
        kd.insert(co, k_idx)
    kd.balance()
    return pts, kd, deltas


def _sample_idw_delta(kd, pts, deltas, pos, k=3, max_dist=0.025):
    hits = kd.find_n(pos, k)
    if not hits:
        return Vector((0.0, 0.0, 0.0))
    if hits[0][2] > max_dist:
        return Vector((0.0, 0.0, 0.0))
    if hits[0][2] < 1e-6:
        return deltas[pts[hits[0][1]][0]].copy()
    acc = Vector((0.0, 0.0, 0.0))
    wsum = 0.0
    for _, k_idx, dist in hits:
        if dist > max_dist:
            continue
        w = 1.0 / max(1e-6, dist * dist)
        acc += deltas[pts[k_idx][0]] * w
        wsum += w
    return acc / wsum if wsum > 1e-8 else Vector((0.0, 0.0, 0.0))


def _in_ranges(idx, ranges_list):
    for s, e in ranges_list:
        if s <= idx < e:
            return True
    return False


def add_facial_blendshapes_v3(
    l0_obj,
    rig,
    body_ref=None,
    part_ranges=None,
    hair_vert_start_idx=None,
    jaw_open_scale=1.0,
    include_blink=True,
    include_brow_angry=True,
    include_jaw_open=True,
    include_compressed_hair=True,
):
    """
    Adds clean, eyeball-safe ShapeKeys directly onto L0_Body_HeadHands_LOD0:
      - 'Blink': real MPFB2 eye closure deltas transferred to head + eyelashes (0 eyeball movement!).
      - 'BrowAngry': real MPFB2 brow-down/furrow deltas transferred to head + 3D eyebrows.
      - 'JawOpen': anatomical TMJ rotation + mouth-open delta on lower jaw/chin/lip/beard/lower-teeth.
      - 'Compressed_Hair': tucks ONLY hair vertices cleanly under a beanie/helmet.
    """
    if l0_obj.data.shape_keys is None:
        l0_obj.shape_key_add(name="Basis", from_mix=False)

    verts = l0_obj.data.vertices
    n_verts = len(verts)
    basis_co = [v.co.copy() for v in verts]

    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_r = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    eye_z = 0.5 * (eye_l.z + eye_r.z)
    eye_x = 0.5 * (abs(eye_l.x) + abs(eye_r.x))
    eye_y = 0.5 * (eye_l.y + eye_r.y)
    head_base_z = rig.data.bones["mixamorig:Head"].head_local.z
    min_head_z = eye_z - 0.16

    # Resolve exact per-vertex part membership via 'v3_part_id' attribute first (immune to join order!)
    part_ids = None
    pid_attr = l0_obj.data.attributes.get("v3_part_id")
    if pid_attr is not None and len(pid_attr.data) == n_verts:
        part_ids = [int(d.value) for d in pid_attr.data]

    pr = dict(part_ranges or {})
    if not pr and "part_ranges_json" in l0_obj:
        try:
            pr = {k: tuple(v) for k, v in json.loads(l0_obj["part_ranges_json"]).items()}
        except Exception:
            pr = {}

    if part_ids is not None:
        id_to_name = {v: k for k, v in _PART_ID_MAP.items()}
        vert_role = [id_to_name.get(pid, "head") for pid in part_ids]
    elif pr:
        vert_role = ["head"] * n_verts
        for role_name, (s, e) in pr.items():
            for i in range(max(0, s), min(n_verts, e)):
                vert_role[i] = role_name
    else:
        split_idx = int(hair_vert_start_idx) if hair_vert_start_idx is not None else n_verts
        vert_role = ["head" if i < split_idx else "hair" for i in range(n_verts)]

    has_hair = any(r == "hair" for r in vert_role)

    created_keys = {}

    def _new_key(sk_name, default_val=0.0):
        existing = l0_obj.data.shape_keys.key_blocks.get(sk_name)
        if existing is not None:
            l0_obj.shape_key_remove(existing)
        sk = l0_obj.shape_key_add(name=sk_name, from_mix=False)
        sk.value = default_val
        return sk

    use_mpfb_expr = body_ref is not None
    if use_mpfb_expr:
        try:
            resolve_mpfb_target_path(_EXPRESSION_UNIT_MAP["blink_l"])
        except FileNotFoundError:
            use_mpfb_expr = False

    # --- 1. Blink ---
    if include_blink:
        sk_blink = _new_key("Blink", 0.0)
        blink_data = None
        if use_mpfb_expr:
            pts, kd, deltas = _extract_mpfb_unit_deltas(
                body_ref,
                [
                    (_EXPRESSION_UNIT_MAP["blink_l"], 1.0),
                    (_EXPRESSION_UNIT_MAP["blink_r"], 1.0),
                ],
                min_z=eye_z - 0.06,
            )
            blink_data = (pts, kd, deltas)

        # Eyelid hinge centers for natural downward rotation of eyelashes (no forward horizontal flare!)
        lash_hinges = {
            "L": Vector((eye_l.x, eye_l.y - 0.0085, eye_l.z + 0.0042)),
            "R": Vector((eye_r.x, eye_r.y - 0.0085, eye_r.z + 0.0042)),
        }
        lash_rot_dn = Matrix.Rotation(math.radians(-38.0), 3, "X")

        for i in range(n_verts):
            p = basis_co[i]
            role = vert_role[i]
            if role == "lashes":
                # Rotate upper lashes cleanly downward around eyelid hinge; nudge lower lashes gently up
                h_key = "L" if p.x >= 0.0 else "R"
                hinge = lash_hinges[h_key]
                if p.z >= eye_z - 0.0012:
                    rel = p - hinge
                    cand = hinge + lash_rot_dn @ rel
                    # Keep tips neatly tucked close to closed upper lid
                    cand.z -= 0.0018
                    cand.y = max(cand.y, p.y - 0.0004)
                else:
                    cand = p + Vector((0.0, 0.0006, 0.0016))
                sk_blink.data[i].co = cand
                continue
            if role != "head":
                sk_blink.data[i].co = p
                continue
            if blink_data is not None:
                pts, kd, deltas = blink_data
                d = _sample_idw_delta(kd, pts, deltas, p, k=3, max_dist=0.022)
                cand = p + d
                # Safety cushion in front of eyeballs so cornea never pokes through closed eyelid
                if d.length > 0.0008 and p.y < eye_y - 0.004:
                    for ec in (eye_l, eye_r):
                        ec_f = ec + Vector((0.0, -0.0028, 0.0))
                        to_v = cand - ec_f
                        if to_v.length < 0.0138 and to_v.y < 0.002:
                            cand = ec_f + to_v.normalized() * 0.0138
                sk_blink.data[i].co = cand
            else:
                cand = p.copy()
                ax = abs(p.x)
                dx = (ax - eye_x) / 0.016
                dz = (p.z - eye_z) / 0.011
                if p.y < eye_y - 0.003 and abs(dx) < 1.25 and abs(dz) < 1.4:
                    wx = max(0.0, 1.0 - (dx / 1.25) ** 2)
                    if p.z >= eye_z - 0.002:
                        wz = _smoothstep(eye_z + 0.014, eye_z + 0.002, p.z)
                        cand.z -= 0.0085 * wx * wz
                        cand.y -= 0.0014 * wx * wz
                    else:
                        wz = _smoothstep(eye_z - 0.012, eye_z - 0.002, p.z)
                        cand.z += 0.0035 * wx * wz
                        cand.y -= 0.0008 * wx * wz
                sk_blink.data[i].co = cand
        created_keys["Blink"] = sk_blink

    # --- 2. BrowAngry ---
    if include_brow_angry:
        sk_brow = _new_key("BrowAngry", 0.0)
        brow_data = None
        if use_mpfb_expr:
            pts, kd, deltas = _extract_mpfb_unit_deltas(
                body_ref,
                [
                    (_EXPRESSION_UNIT_MAP["brow_l"], 1.0),
                    (_EXPRESSION_UNIT_MAP["brow_r"], 1.0),
                    (_EXPRESSION_UNIT_MAP["nose_comp"], 0.65),
                ],
                min_z=eye_z - 0.04,
            )
            brow_data = (pts, kd, deltas)

        for i in range(n_verts):
            p = basis_co[i]
            role = vert_role[i]
            if role not in ("head", "brows"):
                sk_brow.data[i].co = p
                continue
            cand = p.copy()
            if brow_data is not None:
                pts, kd, deltas = brow_data
                d = _sample_idw_delta(kd, pts, deltas, p, k=3, max_dist=0.025)
                cand += d
            ax = abs(p.x)
            if p.y < eye_y - 0.004 and eye_z + 0.002 <= p.z <= eye_z + 0.048 and ax < 0.056:
                wz = _smoothstep(eye_z + 0.002, eye_z + 0.014, p.z) * (1.0 - _smoothstep(eye_z + 0.032, eye_z + 0.048, p.z))
                wx = 1.0 - _smoothstep(0.018, 0.054, ax)
                w = wz * wx
                cand.z -= 0.0055 * w
                if ax > 0.002:
                    cand.x -= math.copysign(0.0028 * w, p.x)
                cand.y -= 0.0012 * w
            sk_brow.data[i].co = cand
        created_keys["BrowAngry"] = sk_brow

    # --- 3. JawOpen (real MPFB2 anatomical mouth-open target + jaw/teeth/tongue drop!) ---
    if include_jaw_open:
        sk_jaw = _new_key("JawOpen", 0.0)
        jaw_pivot = Vector((0.0, eye_y + 0.086, eye_z - 0.044))
        mouth_z = eye_z - 0.068
        # Refine mouth_z & teeth parting plane directly from actual teeth/lips geometry
        teeth_zs = [basis_co[i].z for i in range(n_verts) if vert_role[i] == "teeth"]
        teeth_split_z = mouth_z
        if len(teeth_zs) >= 8:
            t_sorted = sorted(teeth_zs)
            lo_i = max(1, int(len(t_sorted) * 0.20))
            hi_i = min(len(t_sorted) - 1, int(len(t_sorted) * 0.80))
            best_gap = -1.0
            best_z = 0.5 * (t_sorted[0] + t_sorted[-1])
            for k in range(lo_i, hi_i):
                gap = t_sorted[k] - t_sorted[k - 1]
                if gap > best_gap:
                    best_gap = gap
                    best_z = 0.5 * (t_sorted[k] + t_sorted[k - 1])
            teeth_split_z = best_z
            mouth_z = best_z
        elif "lips" in l0_obj.vertex_groups:
            lidx = l0_obj.vertex_groups["lips"].index
            lzs = [basis_co[v.index].z for v in verts if vert_role[v.index] == "head" and any(g.group == lidx and g.weight > 0.5 for g in v.groups)]
            if lzs:
                mouth_z = sum(lzs) / len(lzs)

        # Evaluate real MPFB2 mouth-open.target.gz as clean anatomical base (0 skin tearing!)
        mouth_expr = None
        if use_mpfb_expr:
            try:
                pts_m, kd_m, deltas_m = _extract_mpfb_unit_deltas(
                    body_ref,
                    [(_EXPRESSION_UNIT_MAP["mouth_open"], min(1.0, 0.76 * float(jaw_open_scale)))],
                    min_z=eye_z - 0.16,
                )
                mouth_expr = (pts_m, kd_m, deltas_m)
            except FileNotFoundError:
                mouth_expr = None

        # Measure ACTUAL front neck wall Y (strictly below chin/lips, around neck_z!)
        neck_z = rig.data.bones["mixamorig:Neck"].head_local.z if "mixamorig:Neck" in rig.data.bones else (head_base_z - 0.10)
        neck_front_pts = [
            basis_co[i].y for i in range(n_verts)
            if vert_role[i] == "head"
            and (neck_z - 0.010) <= basis_co[i].z <= (neck_z + 0.032)
            and abs(basis_co[i].x) < 0.036
            and basis_co[i].y < eye_y + 0.065
        ]
        neck_front_y = min(neck_front_pts) if neck_front_pts else (eye_y + 0.036)
        lower_lip_pts = [
            basis_co[i].y for i in range(n_verts)
            if vert_role[i] == "head"
            and (mouth_z - 0.032) <= basis_co[i].z <= (mouth_z + 0.002)
            and abs(basis_co[i].x) < 0.028
            and basis_co[i].y < eye_y + 0.025
        ]
        lower_lip_y = min(lower_lip_pts) if lower_lip_pts else (eye_y - 0.016)
        tongue_pts = [basis_co[i] for i in range(n_verts) if vert_role[i] == "tongue"]
        if tongue_pts:
            t_max_y = max(tp.y for tp in tongue_pts)
            t_back = [tp for tp in tongue_pts if tp.y >= t_max_y - 0.016]
            tongue_root = Vector((
                sum(tp.x for tp in t_back) / len(t_back),
                sum(tp.y for tp in t_back) / len(t_back),
                sum(tp.z for tp in t_back) / len(t_back),
            ))
        else:
            tongue_root = Vector((0.0, eye_y + 0.060, mouth_z - 0.004))

        # Single gentle clamped extra jaw rotation when mouth-open.target.gz already supplies full opening
        scream_extra = max(0.0, float(jaw_open_scale) - 1.15)
        extra_amp = max(0.0, float(jaw_open_scale) - 0.85)
        if mouth_expr is None:
            open_angle = math.radians(16.0) * min(1.20, float(jaw_open_scale))
        elif scream_extra > 0.01:
            open_angle = math.radians(3.5 + 2.8 * min(0.65, extra_amp))
        else:
            open_angle = math.radians(7.0 * min(0.6, extra_amp) + 3.0)
        rot_mat = Matrix.Rotation(open_angle, 3, "X")

        for i in range(n_verts):
            p = basis_co[i]
            role = vert_role[i]
            if role not in ("head", "beard", "teeth", "tongue"):
                sk_jaw.data[i].co = p
                continue

            if role == "teeth":
                # Upper teeth stay rigidly at 0.0; lower teeth rotate cleanly inside open mouth!
                if p.z < teeth_split_z:
                    t_scale = min(1.16, float(jaw_open_scale)) if scream_extra > 0.01 else float(jaw_open_scale)
                    t_ang = math.radians(15.5) * t_scale
                    cand = jaw_pivot + Matrix.Rotation(t_ang, 3, "X") @ (p - jaw_pivot)
                    cand.y += 0.0032
                    sk_jaw.data[i].co = cand
                else:
                    sk_jaw.data[i].co = p
                continue

            if role == "tongue":
                # Shorten around tongue root (0.72x), retract +10mm back (+Y), rotate gently <= 6 deg,
                # and strictly clamp INSIDE the open screaming oral cavity (never pierces chin/neck!)
                p_short = tongue_root + (p - tongue_root) * 0.72
                tip_t = max(0.0, min(1.0, ((tongue_root.y) - p_short.y) / 0.055))
                t_ang = min(math.radians(6.0), math.radians(4.2 + 1.8 * tip_t) * min(1.0, float(jaw_open_scale)))
                cand = jaw_pivot + Matrix.Rotation(t_ang, 3, "X") @ (p_short - jaw_pivot)
                cand.y += 0.010
                cand.z = max(cand.z, mouth_z - 0.022)
                cand.y = max(cand.y, lower_lip_y + 0.006)
                sk_jaw.data[i].co = cand
                continue

            cand = p.copy()
            if mouth_expr is not None:
                pts_m, kd_m, deltas_m = mouth_expr
                d_m = _sample_idw_delta(kd_m, pts_m, deltas_m, p, k=3, max_dist=0.025)
                # Softly fade mouth-open delta below chin into front neck so no horizontal shelf/slit forms under chin!
                if p.z < mouth_z - 0.024:
                    d_m *= _smoothstep(neck_z + 0.008, mouth_z - 0.024, p.z)
                cand += d_m

            # Soft parting gated strictly anterior to jaw pivot and smoothly faded across chin -> neck (0 slit/tearing!)
            part_band = 0.014 if scream_extra > 0.01 else 0.006
            lat_lo, lat_hi = (0.036, 0.082) if scream_extra > 0.01 else (0.046, 0.084)
            if p.z <= mouth_z + 0.001 and p.y < jaw_pivot.y - 0.015:
                t_f = max(0.0, min(1.0, ((jaw_pivot.y - 0.015) - p.y) / max(1e-4, (jaw_pivot.y - 0.015) - (eye_y - 0.012))))
                w_front = t_f * t_f * (3.0 - 2.0 * t_f)
                t_part = max(0.0, min(1.0, ((mouth_z + 0.001) - p.z) / part_band))
                w_part = t_part * t_part * (3.0 - 2.0 * t_part)
                w_bot = _smoothstep(neck_z + 0.012, mouth_z - 0.012, p.z)
                w_lat = 1.0 - _smoothstep(lat_lo, lat_hi, abs(p.x))
                w = w_front * w_part * w_bot * w_lat
                if w > 1e-4:
                    rotated = jaw_pivot + rot_mat @ (cand - jaw_pivot)
                    cand = cand.lerp(rotated, w)
            elif scream_extra > 0.02 and p.y < eye_y + 0.012 and p.z <= mouth_z + 0.020 and abs(p.x) < 0.036:
                wx = 1.0 - _smoothstep(0.015, 0.036, abs(p.x))
                wz = 1.0 - _smoothstep(mouth_z + 0.005, mouth_z + 0.020, p.z)
                cand.z += 0.0026 * scream_extra * wx * wz

            # Prevent submental skin from clipping backward INTO the actual neck wall (never pull chin forward!)
            if p.z < mouth_z - 0.024 and p.y > eye_y + 0.005 and abs(p.x) < 0.048:
                max_back_y = neck_front_y - 0.003
                if cand.y > max_back_y and p.y < max_back_y:
                    cand.y = max_back_y

            sk_jaw.data[i].co = cand
        created_keys["JawOpen"] = sk_jaw

    # --- 4. Compressed_Hair ---
    if include_compressed_hair and has_hair:
        sk_hair = _new_key("Compressed_Hair", 1.0)
        head_center = Vector((0.0, eye_y + 0.085, eye_z + 0.018))
        skull_back_y = eye_y + 0.095
        for i in range(n_verts):
            p = basis_co[i].copy()
            if vert_role[i] == "hair":
                to_center = head_center - p
                dist = to_center.length
                if dist > 0.02:
                    if abs(p.x) > 0.056 and p.y < eye_y + 0.058 and p.z >= eye_z - 0.014:
                        # Tuck stray front temple hairline cleanly inside lowered beanie cuff (0% specks!)
                        t_tmp = _smoothstep(eye_z - 0.014, eye_z + 0.014, p.z)
                        pull = 0.008 + 0.014 * t_tmp
                    elif p.z < eye_z + 0.012:
                        # Keep nape hair peeking organically beneath rear beanie cuff
                        pull = 0.0020
                    else:
                        t_up = max(0.0, min(1.0, (p.z - (eye_z + 0.012)) / 0.055))
                        pull = 0.013 + 0.021 * t_up
                    p = p + (to_center / dist) * pull
                    if p.y > skull_back_y and p.z > eye_z + 0.006 and p.z < eye_z + 0.045:
                        p.z += 0.009
                # Clamp strictly outside head/temple skin + 0.002m (NEVER press hair into temple flesh!)
                if body_ref is not None:
                    hit_h, loc_h, norm_h, _ = body_ref.closest_point_on_mesh(p)
                    if hit_h and (p - loc_h).dot(norm_h) < 0.002:
                        p = loc_h + norm_h * 0.002
            sk_hair.data[i].co = p
        created_keys["Compressed_Hair"] = sk_hair

    # Remove temporary vertex part-id attribute so exported mesh stays lean
    if "v3_part_id" in l0_obj.data.attributes:
        l0_obj.data.attributes.remove(l0_obj.data.attributes["v3_part_id"])

    print(f"[CHAR V3] BlendShapes added on '{l0_obj.name}': {list(created_keys.keys())}")
    return created_keys


def add_compressed_undervest_shapekey_v3(jacket_obj, body_ref, default_value=0.0):
    """
    Adds 'Basis' and 'Compressed_UnderVest' ShapeKeys to L2_Outer_FieldJacket_LOD0.
    Smoothly pulls torso/chest/back jacket fabric inward under a Plate Carrier / Duty Belt
    while clamping safely outside body_ref + 0.0035m.
    """
    if jacket_obj.data.shape_keys is None:
        jacket_obj.shape_key_add(name="Basis", from_mix=False)
    existing = jacket_obj.data.shape_keys.key_blocks.get("Compressed_UnderVest")
    if existing is not None:
        jacket_obj.shape_key_remove(existing)
    sk = jacket_obj.shape_key_add(name="Compressed_UnderVest", from_mix=False)

    body_verts = [v.co for v in body_ref.data.vertices if 0.94 <= v.co.z <= 1.54 and abs(v.co.x) < 0.22]
    torso_cy = sum(p.y for p in body_verts) / max(1, len(body_verts)) if body_verts else 0.0

    for i, v in enumerate(jacket_obj.data.vertices):
        p = v.co.copy()
        ax = abs(p.x)
        mz = _smoothstep(0.92, 0.98, p.z) * (1.0 - _smoothstep(1.44, 1.52, p.z))
        mx = 1.0 - _smoothstep(0.165, 0.235, ax)
        w = mz * mx
        if w > 1e-4:
            rad = Vector((p.x, p.y - torso_cy, 0.0))
            dist = rad.length
            if dist > 0.03:
                inward_dir = -rad / dist
                pull = 0.017 * w
                if abs(p.y - torso_cy) > 0.075:
                    pull += 0.006 * w
                candidate = p + inward_dir * pull
                hit, loc, norm, _ = body_ref.closest_point_on_mesh(candidate)
                if hit and (candidate - loc).dot(norm) < 0.0035:
                    candidate = loc + norm * 0.0035
                sk.data[i].co = candidate
            else:
                sk.data[i].co = p
        else:
            sk.data[i].co = p

    sk.value = float(default_value)
    return sk


# ---------------------------------------------------------------------------
# Automatic 3-Tier Character LOD Generator (LOD0 Untouched / LOD1 4-Bone / LOD2 2-Bone)
# ---------------------------------------------------------------------------

def _should_exclude_from_lod(obj, exclude_keywords):
    low = obj.name.lower()
    if any(k in low for k in exclude_keywords):
        return True
    if obj.data and obj.data.materials and len(obj.data.materials) == 1 and obj.data.materials[0]:
        ml = obj.data.materials[0].name.lower()
        if any(k in ml for k in exclude_keywords):
            return True
    return False


def _remove_excluded_material_faces(obj, exclude_keywords):
    """Strips tiny eyelash/teeth/tongue material faces AND removes their empty material slots from LOD1/LOD2."""
    drop_slot_idxs = set()
    for si, mat in enumerate(obj.data.materials):
        if mat and any(k in mat.name.lower() for k in exclude_keywords):
            drop_slot_idxs.add(si)
    if not drop_slot_idxs:
        return
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    to_del = [f for f in bm.faces if f.material_index in drop_slot_idxs]
    if to_del:
        bmesh.ops.delete(bm, geom=to_del, context="FACES")
        orph = [v for v in bm.verts if len(v.link_faces) == 0]
        if orph:
            bmesh.ops.delete(bm, geom=orph, context="VERTS")
    # Pop excluded material slots in REVERSE index order (NEVER call .clear(), which resets all poly material_index to 0!)
    bm.to_mesh(obj.data)
    bm.free()
    for si in sorted(drop_slot_idxs, reverse=True):
        obj.data.materials.pop(index=si)
    obj.data.update()


def _create_lod_copy_from_sources(rig, source_objs, name, exclude_keywords):
    dups = []
    for src in source_objs:
        if src is None or src.type != "MESH" or _should_exclude_from_lod(src, exclude_keywords):
            continue
        mesh_copy = src.data.copy()
        mesh_copy.name = f"{name}_{src.name}_TmpMesh"
        dup = bpy.data.objects.new(f"{name}_{src.name}_Tmp", mesh_copy)
        bpy.context.collection.objects.link(dup)
        dup.matrix_world = src.matrix_world.copy()
        for m in list(dup.modifiers):
            dup.modifiers.remove(m)
        dup.parent = None
        # Bake active evaluated ShapeKey mix (e.g. Compressed_Hair = 1.0 under beanie!) before clearing ShapeKeys
        if dup.data.shape_keys and len(dup.data.shape_keys.key_blocks) > 1:
            kbs = dup.data.shape_keys.key_blocks
            if any(abs(kb.value) > 1e-4 for kb in kbs[1:]):
                mix_key = dup.shape_key_add(name="_V3_ActiveMix", from_mix=True)
                n_v = len(dup.data.vertices)
                coords = [0.0] * (n_v * 3)
                mix_key.data.foreach_get("co", coords)
                dup.shape_key_clear()
                dup.data.vertices.foreach_set("co", coords)
                dup.data.update()
            else:
                dup.shape_key_clear()
        elif dup.data.shape_keys:
            dup.shape_key_clear()
        ensure_canonical_uvmap(dup)
        dups.append(dup)

    if not dups:
        raise ValueError(f"No valid source meshes to build '{name}'.")

    bpy.ops.object.select_all(action="DESELECT")
    for d in dups:
        d.select_set(True)
    bpy.context.view_layer.objects.active = dups[0]
    if len(dups) > 1:
        bpy.ops.object.join()
    joined = bpy.context.view_layer.objects.active
    joined.name = name
    joined.data.name = name + "_Mesh"
    _remove_excluded_material_faces(joined, exclude_keywords)
    _set_smooth(joined, True)
    return joined


def _decimate_smart(obj, target_tris, protect_head_z=None, protect_weight=0.80, protect_hero_attr=True):
    cur = count_tris(obj)
    if cur <= target_tris:
        return

    ratio = max(0.05, min(0.98, float(target_tris) / float(cur)))

    # Collect protected hero detail vertices (e.g. Breacher 6x 12G shotgun shells, Leader FAST amber band, Armband)
    hero_verts = set()
    if protect_hero_attr and "v3_lod_protect" in obj.data.attributes:
        pattr = obj.data.attributes["v3_lod_protect"]
        if len(pattr.data) == len(obj.data.vertices):
            hero_verts = {i for i, d in enumerate(pattr.data) if int(d.value) > 0}

    head_verts = set()
    if protect_head_z is not None:
        head_mat_idxs = {
            si for si, m in enumerate(obj.data.materials)
            if m and any(tag in m.name.lower() for tag in ("head", "skin", "eye"))
        }
        if head_mat_idxs:
            for p in obj.data.polygons:
                if p.material_index in head_mat_idxs and p.center.z >= protect_head_z:
                    for vi in p.vertices:
                        head_verts.add(vi)
        else:
            for v in obj.data.vertices:
                if v.co.z >= protect_head_z:
                    head_verts.add(v.index)

    if head_verts or hero_verts:
        vg_prot = obj.vertex_groups.get("_LOD_Protect") or obj.vertex_groups.new(name="_LOD_Protect")
        all_idxs = set(range(len(obj.data.vertices)))
        non_prot = sorted(all_idxs - head_verts - hero_verts)
        head_only = sorted(head_verts - hero_verts)
        hero_list = sorted(hero_verts)
        if non_prot:
            vg_prot.add(non_prot, 1.0, "REPLACE")
        if head_only:
            vg_prot.add(head_only, max(0.05, 1.0 - protect_weight), "REPLACE")
        if hero_list:
            # Tiny weight locks hero micro-details (6x red 12G shells, amber band) against collapse on LOD1 & LOD2!
            vg_prot.add(hero_list, 0.01, "REPLACE")
        vg_prot_name = vg_prot.name

        dec = obj.modifiers.new("V3_LOD_Decimate", "DECIMATE")
        dec.decimate_type = "COLLAPSE"
        dec.ratio = ratio
        dec.delimit = {"MATERIAL", "UV"}
        dec.vertex_group = vg_prot_name
        dec.vertex_group_factor = 1.0
        dec.use_collapse_triangulate = False
        _apply_modifier_safe(obj, dec)

        # Second gentle pass if vertex-group protection stopped above target — KEEP delimits & hero protection!
        cur2 = count_tris(obj)
        if cur2 > target_tris * 1.06:
            ratio2 = max(0.08, min(0.98, float(target_tris) / float(cur2)))
            dec2 = obj.modifiers.new("V3_LOD_Decimate_Clamp", "DECIMATE")
            dec2.decimate_type = "COLLAPSE"
            dec2.ratio = ratio2
            dec2.delimit = {"MATERIAL", "UV"}
            if vg_prot_name in obj.vertex_groups:
                dec2.vertex_group = vg_prot_name
                dec2.vertex_group_factor = 1.0
            dec2.use_collapse_triangulate = False
            _apply_modifier_safe(obj, dec2)

        if vg_prot_name in obj.vertex_groups:
            obj.vertex_groups.remove(obj.vertex_groups[vg_prot_name])
        _set_smooth(obj, True)
        return

    dec = obj.modifiers.new("V3_LOD_Decimate", "DECIMATE")
    dec.decimate_type = "COLLAPSE"
    dec.ratio = ratio
    dec.delimit = {"MATERIAL", "UV"}
    dec.use_collapse_triangulate = False
    _apply_modifier_safe(obj, dec)
    _set_smooth(obj, True)


def _bind_armature(obj, rig, bone_limit=4):
    _clean_mixamo_vgroups(obj, bone_limit=bone_limit)
    obj.parent = rig
    arm = obj.modifiers.new("Armature", "ARMATURE")
    arm.object = rig
    arm.use_vertex_groups = True


def generate_character_lods_v3(
    rig,
    lod0_meshes,
    prefix="Char_Survivor",
    lod1_target=5500,
    lod2_target=2200,
    head_protect_z=1.50,
    exclude_lod_keywords=("eyelash", "lashes", "teeth", "tongue"),
):
    """
    Leaves all LOD0 meshes completely untouched (0% face decimation, all ShapeKeys intact)
    and creates <prefix>_LOD1 (~5.5k tris, 4-bone skinning) and <prefix>_LOD2 (~2.2k tris,
    2-bone skinning) on the same mixamo_unity rig.
    """
    lod0_valid = [m for m in lod0_meshes if m is not None and m.type == "MESH"]
    per_mesh_lod0 = {m.name: count_tris(m) for m in lod0_valid}
    lod0_tris = sum(per_mesh_lod0.values())

    # LOD1 (~5.5k tris, 4-bone, head + hero details protected, no shape keys, no tiny lashes/teeth)
    lod1_obj = _create_lod_copy_from_sources(rig, lod0_valid, f"{prefix}_LOD1", exclude_lod_keywords)
    _decimate_smart(lod1_obj, int(lod1_target), protect_head_z=head_protect_z, protect_weight=0.78, protect_hero_attr=True)
    _bind_armature(lod1_obj, rig, bone_limit=4)
    lod1_tris = count_tris(lod1_obj)

    # LOD2 (~2.2k tris, 2-bone, silhouette simplified, hero details still protected!)
    lod2_obj = _create_lod_copy_from_sources(rig, [lod1_obj], f"{prefix}_LOD2", exclude_lod_keywords)
    _decimate_smart(lod2_obj, int(lod2_target), protect_head_z=None, protect_hero_attr=True)
    _bind_armature(lod2_obj, rig, bone_limit=2)
    lod2_tris = count_tris(lod2_obj)

    # Clean up temporary v3_lod_protect attribute across LOD0/LOD1/LOD2 before export
    for mo in list(lod0_valid) + [lod1_obj, lod2_obj]:
        if mo is not None and mo.data and "v3_lod_protect" in mo.data.attributes:
            mo.data.attributes.remove(mo.data.attributes["v3_lod_protect"])

    stats = {
        "LOD0": lod0_tris,
        "LOD1": lod1_tris,
        "LOD2": lod2_tris,
        "LOD1_ratio": round(lod1_tris / max(1.0, float(lod0_tris)), 3),
        "LOD2_ratio": round(lod2_tris / max(1.0, float(lod0_tris)), 3),
        "perMeshLOD0": per_mesh_lod0,
    }
    print(
        f"[CHAR V3 LOD] {prefix}: LOD0={lod0_tris} tris | "
        f"LOD1={lod1_tris} tris (4-bone) | LOD2={lod2_tris} tris (2-bone)"
    )
    return {"lod1": lod1_obj, "lod2": lod2_obj, "stats": stats}
