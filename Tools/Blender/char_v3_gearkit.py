"""
ZSE Character-Pipeline v3 — Curated Hard-Surface & Soft-Surface GearKit Builder & Fitter.
Strictly export-free helper module (no mesh-interchange exports, zero primitive cube boxes).

Builds and persists Tools/Blender/Assets/ZSE_CharacterGearKit.blend with 5 hero-grade assets:
  1. ZSE_Gear_SurvivalPack   — Refined CC0 Quaternius survival rucksack + spiral-rolled bedroll,
                               curved leather lashing straps, hollow brass roller buckles,
                               contoured side compression straps w/ D-rings & tri-glides,
                               woven top grab handle, quilted lumbar back pad, amber rescue tag.
  2. ZSE_Gear_PackHarness    — Anatomically S-curved padded shoulder harness (12-seg pillow loft),
                               daisy-chain Cordura webbing, metal D-rings, ladderlock tails,
                               chest sternum strap w/ sculpted 3-piece side-release buckle.
  3. ZSE_Gear_Beanie         — Modular knit watch-cap beanie w/ true double-layer folded ribbed cuff,
                               inner liner thickness, 36-rib knit relief, 6-panel gathered crown seams.
  4. ZSE_Gear_PlateCarrierL3 — Anatomically curved shooter-cut Front/Back SAPI plate bags w/ edge
                               binding, curved PALS/MOLLE rows w/ bar-tacks, Velcro admin panel,
                               padded shoulder sleeves w/ keeper loops, skeletal side cummerbund,
                               3 rounded mag pouches w/ elastic bungee cords & pull-tabs, drag handle.
  5. ZSE_Gear_CoopPatch      — Curved 7.5x5.0 cm tactical Velcro shoulder patch w/ backing pad,
                               woven inner face, subtle center chevron stitch, merrowed edge bead.

CLI usage:
  blender --background --python Tools/Blender/char_v3_gearkit.py -- --build-kit
  blender --background --python Tools/Blender/char_v3_gearkit.py -- --build-kit --preview Temp/gearkit_preview.png
"""

import argparse
import math
import os
import sys
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler


SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
CC0_GEAR_DIR = os.path.join(SCRIPT_DIR, "Assets", "CC0_Gear")
GEARKIT_BLEND_PATH = os.path.join(SCRIPT_DIR, "Assets", "ZSE_CharacterGearKit.blend")

GEARKIT_ASSET_NAMES = (
    "ZSE_Gear_SurvivalPack",
    "ZSE_Gear_PackHarness",
    "ZSE_Gear_Beanie",
    "ZSE_Gear_PlateCarrierL3",
    "ZSE_Gear_CoopPatch",
    "ZSE_Gear_RiotHelmet",
    "ZSE_Gear_RiotVest",
    "ZSE_Gear_WorkHarness",
    "ZSE_Gear_ToolBelt",
)


# ---------------------------------------------------------------------------
# Material Zones (Tagged GearZone_* for Atlas Baker & Preview Rendering)
# ---------------------------------------------------------------------------

def get_or_create_zone_material(
    name,
    rgba,
    roughness=0.72,
    metallic=0.0,
    sheen=0.0,
    bump_scale=0.0,
    bump_strength=0.0,
    alpha=1.0,
    coat_weight=0.0,
    ior=1.45,
):
    """Creates or retrieves a tagged GearZone_* PBR material for preview & atlas mapping."""
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat
    mat = bpy.data.materials.new(name=name)
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    bsdf.inputs["Base Color"].default_value = rgba
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if "IOR" in bsdf.inputs:
        bsdf.inputs["IOR"].default_value = ior
    if "Alpha" in bsdf.inputs and alpha < 1.0:
        bsdf.inputs["Alpha"].default_value = alpha
    if "Coat Weight" in bsdf.inputs and coat_weight > 0.0:
        bsdf.inputs["Coat Weight"].default_value = coat_weight
        if "Coat Roughness" in bsdf.inputs:
            bsdf.inputs["Coat Roughness"].default_value = 0.08
    if "Sheen Weight" in bsdf.inputs and sheen > 0.0:
        bsdf.inputs["Sheen Weight"].default_value = sheen
        if "Sheen Roughness" in bsdf.inputs:
            bsdf.inputs["Sheen Roughness"].default_value = 0.6
    if bump_scale > 0.0 and bump_strength > 0.0:
        tc = nt.nodes.new("ShaderNodeTexCoord")
        noise = nt.nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = bump_scale
        noise.inputs["Detail"].default_value = 6.0
        noise.inputs["Roughness"].default_value = 0.65
        bump = nt.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = bump_strength
        bump.inputs["Distance"].default_value = 0.0025
        nt.links.new(tc.outputs["Object"], noise.inputs["Vector"])
        nt.links.new(noise.outputs["Fac"], bump.inputs["Height"])
        nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    if alpha < 1.0:
        if hasattr(mat, "blend_method"):
            mat.blend_method = "BLEND"
    return mat


def create_gearkit_materials():
    """Creates the canonical GearZone_* material palette for gritty semi-realistic PBR previews."""
    return {
        "pack_canvas": get_or_create_zone_material(
            "GearZone_PackCanvas", (0.165, 0.175, 0.118, 1.0),
            roughness=0.86, metallic=0.0, sheen=0.22, bump_scale=240.0, bump_strength=0.22,
        ),
        "pack_leather": get_or_create_zone_material(
            "GearZone_PackLeather", (0.155, 0.088, 0.048, 1.0),
            roughness=0.52, metallic=0.0, sheen=0.04, bump_scale=180.0, bump_strength=0.16,
        ),
        "pack_bedroll": get_or_create_zone_material(
            "GearZone_PackBedroll", (0.215, 0.185, 0.132, 1.0),
            roughness=0.90, metallic=0.0, sheen=0.28, bump_scale=260.0, bump_strength=0.24,
        ),
        "metal_brass": get_or_create_zone_material(
            "GearZone_MetalBrass", (0.64, 0.46, 0.21, 1.0),
            roughness=0.34, metallic=0.92, bump_scale=320.0, bump_strength=0.08,
        ),
        "amber_tag": get_or_create_zone_material(
            "GearZone_AmberTag", (0.76, 0.48, 0.09, 1.0),
            roughness=0.76, metallic=0.0, sheen=0.18, bump_scale=280.0, bump_strength=0.14,
        ),
        "harness_pad": get_or_create_zone_material(
            "GearZone_HarnessPad", (0.130, 0.138, 0.105, 1.0),
            roughness=0.84, metallic=0.0, sheen=0.20, bump_scale=260.0, bump_strength=0.20,
        ),
        "harness_webbing": get_or_create_zone_material(
            "GearZone_HarnessWebbing", (0.095, 0.098, 0.078, 1.0),
            roughness=0.80, metallic=0.0, sheen=0.15, bump_scale=420.0, bump_strength=0.24,
        ),
        "beanie_wool": get_or_create_zone_material(
            "GearZone_BeanieWool", (0.088, 0.095, 0.104, 1.0),
            roughness=0.95, metallic=0.0, sheen=0.48, bump_scale=380.0, bump_strength=0.34,
        ),
        "cordura": get_or_create_zone_material(
            "GearZone_Cordura", (0.142, 0.146, 0.110, 1.0),
            roughness=0.82, metallic=0.0, sheen=0.18, bump_scale=320.0, bump_strength=0.26,
        ),
        "webbing": get_or_create_zone_material(
            "GearZone_Webbing", (0.098, 0.102, 0.080, 1.0),
            roughness=0.78, metallic=0.0, sheen=0.14, bump_scale=440.0, bump_strength=0.24,
        ),
        "metal_dark": get_or_create_zone_material(
            "GearZone_MetalDark", (0.105, 0.110, 0.118, 1.0),
            roughness=0.42, metallic=0.78, bump_scale=300.0, bump_strength=0.08,
        ),
        "patch_fabric": get_or_create_zone_material(
            "GearZone_PatchFabric", (0.68, 0.50, 0.16, 1.0),
            roughness=0.84, metallic=0.0, sheen=0.25, bump_scale=380.0, bump_strength=0.22,
        ),
        "patch_border": get_or_create_zone_material(
            "GearZone_PatchBorder", (0.10, 0.10, 0.095, 1.0),
            roughness=0.88, metallic=0.0, sheen=0.32, bump_scale=520.0, bump_strength=0.32,
        ),
        "patch_velcro": get_or_create_zone_material(
            "GearZone_PatchVelcro", (0.070, 0.072, 0.068, 1.0),
            roughness=0.96, metallic=0.0, sheen=0.40, bump_scale=580.0, bump_strength=0.35,
        ),
        # --- Zombie v3 Tactical / Industrial GearZone Materials ---
        "riot_shell": get_or_create_zone_material(
            "GearZone_RiotShell", (0.088, 0.112, 0.150, 1.0),
            roughness=0.42, metallic=0.14, bump_scale=260.0, bump_strength=0.14, coat_weight=0.25,
        ),
        "riot_visor": get_or_create_zone_material(
            "GearZone_RiotVisor", (0.42, 0.50, 0.58, 0.42),
            roughness=0.14, metallic=0.10, bump_scale=180.0, bump_strength=0.06,
            alpha=0.42, coat_weight=0.65, ior=1.54,
        ),
        "riot_hardware": get_or_create_zone_material(
            "GearZone_RiotHardware", (0.118, 0.125, 0.135, 1.0),
            roughness=0.36, metallic=0.86, bump_scale=340.0, bump_strength=0.10,
        ),
        "riot_nape": get_or_create_zone_material(
            "GearZone_RiotNape", (0.070, 0.072, 0.076, 1.0),
            roughness=0.82, metallic=0.0, sheen=0.16, bump_scale=360.0, bump_strength=0.26,
        ),
        "riot_stripe": get_or_create_zone_material(
            "GearZone_RiotStripe", (0.44, 0.50, 0.56, 1.0),
            roughness=0.28, metallic=0.42, bump_scale=420.0, bump_strength=0.14,
        ),
        "riot_vest_body": get_or_create_zone_material(
            "GearZone_RiotVestBody", (0.076, 0.094, 0.130, 1.0),
            roughness=0.84, metallic=0.0, sheen=0.18, bump_scale=320.0, bump_strength=0.25,
        ),
        "riot_webbing": get_or_create_zone_material(
            "GearZone_RiotWebbing", (0.064, 0.068, 0.076, 1.0),
            roughness=0.78, metallic=0.0, sheen=0.14, bump_scale=460.0, bump_strength=0.26,
        ),
        "hivis_strap": get_or_create_zone_material(
            "GearZone_HiVisStrap", (0.64, 0.46, 0.065, 1.0),
            roughness=0.80, metallic=0.0, sheen=0.18, bump_scale=340.0, bump_strength=0.24,
        ),
        "hivis_reflective": get_or_create_zone_material(
            "GearZone_HiVisReflective", (0.66, 0.68, 0.70, 1.0),
            roughness=0.26, metallic=0.52, bump_scale=420.0, bump_strength=0.14,
        ),
        "tool_wood": get_or_create_zone_material(
            "GearZone_ToolWood", (0.28, 0.165, 0.082, 1.0),
            roughness=0.64, metallic=0.0, bump_scale=220.0, bump_strength=0.22,
        ),
    }


# ---------------------------------------------------------------------------
# Low-Level Mesh, Loft & Organic/Hard-Surface Geometry Helpers (Zero Boxes!)
# ---------------------------------------------------------------------------

def _set_smooth(obj, smooth=True):
    mesh = obj.data
    if hasattr(mesh, "polygons"):
        vals = [smooth] * len(mesh.polygons)
        mesh.polygons.foreach_set("use_smooth", vals)
        mesh.update()


def _assign_mat(obj, mat):
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def _ensure_canonical_uvmap(obj):
    if not obj.data.uv_layers:
        obj.data.uv_layers.new(name="UVMap")
    else:
        obj.data.uv_layers[0].name = "UVMap"
        obj.data.uv_layers.active_index = 0


def _smart_unwrap(obj, angle_deg=66.0, margin=0.018):
    """Unwraps obj onto canonical non-overlapping 'UVMap' via Smart UV Project + Pack."""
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
        scale_to_bounds=True,
    )
    bpy.ops.object.mode_set(mode="OBJECT")
    obj.data.update()


def _join_objs(objs, name):
    objs = [o for o in objs if o is not None]
    if not objs:
        return None
    for o in objs:
        _ensure_canonical_uvmap(o)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    res = bpy.context.view_layer.objects.active
    res.name = name
    res.data.name = name + "_Mesh"
    return res


def _apply_modifiers(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    for mod in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=mod.name)


def _pillow_profile(hw, hth, segs=12, edge_bead=0.0, crown_boost=0.0):
    """
    Returns (u, v) points of a closed rounded pillow/stadium strap cross-section.
    u = lateral width axis (-hw..+hw), v = normal thickness axis (-hth..+hth).
    """
    pts = []
    # Superellipse exponent gives softly flattened faces with smoothly rounded edges.
    for i in range(segs):
        ang = 2.0 * math.pi * i / segs
        ca = math.cos(ang)
        sa = math.sin(ang)
        sx = math.copysign(abs(ca) ** 0.48, ca) * hw
        sy = math.copysign(abs(sa) ** 0.62, sa) * hth
        if edge_bead > 0.0 and sa > 0.0:
            # Raised stitch bead near outer shoulder edges (|u/hw| ~ 0.72..0.90)
            u_norm = abs(sx) / max(1e-6, hw)
            bead = math.exp(-((u_norm - 0.80) / 0.14) ** 2) * edge_bead
            sy += bead
        if crown_boost > 0.0 and sa > 0.0:
            u_norm = abs(sx) / max(1e-6, hw)
            sy += crown_boost * max(0.0, 1.0 - u_norm * u_norm)
        pts.append((sx, sy))
    return pts


def _make_profile_sweep(name, centers, normals, profiles, closed_loop=False, cap_ends=True, mat=None, xform=None, uv_scale=4.0):
    """
    Sweeps a list of 2D cross-section profiles [(u, v), ...] along 3D centerline points.
    Supports varying width/thickness per station and optional closed rings (buckles, D-rings).
    """
    n_pts = len(centers)
    n_seg = len(profiles[0])
    bm = bmesh.new()
    v_rings = []
    arc_len = 0.0
    arcs = [0.0]
    for i in range(1, n_pts):
        arc_len += (centers[i] - centers[i - 1]).length
        arcs.append(arc_len)

    # Parallel transport frame anchored gently to provided outward normals
    prev_b = None
    for i in range(n_pts):
        if closed_loop:
            tang = (centers[(i + 1) % n_pts] - centers[(i - 1) % n_pts])
        elif i == 0:
            tang = centers[1] - centers[0]
        elif i == n_pts - 1:
            tang = centers[-1] - centers[-2]
        else:
            tang = centers[i + 1] - centers[i - 1]
        if tang.length < 1e-6:
            tang = Vector((0.0, 0.0, 1.0))
        tang.normalize()

        nrm = normals[i].copy()
        nrm = nrm - tang * nrm.dot(tang)
        if nrm.length < 1e-4:
            ref = Vector((0.0, 1.0, 0.0)) if abs(tang.y) < 0.85 else Vector((1.0, 0.0, 0.0))
            nrm = ref - tang * ref.dot(tang)
        nrm.normalize()
        binorm = tang.cross(nrm).normalized()
        if prev_b is not None and binorm.dot(prev_b) < 0.0:
            binorm = -binorm
            nrm = -nrm
        prev_b = binorm

        ring = []
        c = centers[i]
        for u, v in profiles[i]:
            p = c + binorm * u + nrm * v
            if xform is not None:
                p = xform @ p
            ring.append(bm.verts.new(p))
        v_rings.append(ring)

    ring_count = n_pts if closed_loop else n_pts - 1
    uv_layer = bm.loops.layers.uv.new("UVMap")
    for i in range(ring_count):
        r0 = v_rings[i]
        r1 = v_rings[(i + 1) % n_pts]
        v0 = arcs[i] * uv_scale
        v1 = (arc_len + (centers[0] - centers[-1]).length) * uv_scale if (closed_loop and i == n_pts - 1) else arcs[i + 1] * uv_scale
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
            u0 = (j / float(n_seg)) * uv_scale
            u1 = ((j + 1) / float(n_seg)) * uv_scale
            f.loops[0][uv_layer].uv = (u0, v0)
            f.loops[1][uv_layer].uv = (u1, v0)
            f.loops[2][uv_layer].uv = (u1, v1)
            f.loops[3][uv_layer].uv = (u0, v1)

    if not closed_loop and cap_ends:
        # Clean rounded pole fan cap (avoids huge n-gon shading artifacts)
        for end_idx, flip in ((0, True), (-1, False)):
            ring = v_rings[end_idx]
            cen = sum((v.co for v in ring), Vector()) / float(len(ring))
            end_v = bm.verts.new(cen)
            for j in range(n_seg):
                jn = (j + 1) % n_seg
                tri = (ring[jn], ring[j], end_v) if flip else (ring[j], ring[jn], end_v)
                f = bm.faces.new(tri)
                for l in f.loops:
                    l[uv_layer].uv = (0.5, 0.5)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    _set_smooth(obj, True)
    if mat is not None:
        _assign_mat(obj, mat)
    return obj


def _rounded_rect_loop(width, height, corner_r, corner_segs=4):
    """Returns 2D (x, z) points along a rounded rectangle perimeter (centered at 0,0)."""
    hw = width * 0.5
    hh = height * 0.5
    r = min(corner_r, hw * 0.9, hh * 0.9)
    corners = [
        (hw - r, hh - r, 0.0, math.pi * 0.5),
        (-hw + r, hh - r, math.pi * 0.5, math.pi),
        (-hw + r, -hh + r, math.pi, math.pi * 1.5),
        (hw - r, -hh + r, math.pi * 1.5, math.pi * 2.0),
    ]
    pts = []
    for cx, cz, a0, a1 in corners:
        for k in range(corner_segs):
            t = k / float(corner_segs)
            a = a0 + (a1 - a0) * t
            pts.append((cx + math.cos(a) * r, cz + math.sin(a) * r))
    return pts


def _make_tube_wire(name, pts, wire_r, segs=8, closed_loop=False, mat=None, xform=None):
    """Creates a smooth tubular wire mesh along 3D points."""
    n = len(pts)
    normals = []
    for i in range(n):
        if closed_loop:
            t = (pts[(i + 1) % n] - pts[(i - 1) % n]).normalized()
        elif i == 0:
            t = (pts[1] - pts[0]).normalized()
        elif i == n - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t = (pts[i + 1] - pts[i - 1]).normalized()
        ref = Vector((0.0, 1.0, 0.0)) if abs(t.y) < 0.85 else Vector((1.0, 0.0, 0.0))
        normals.append((ref - t * ref.dot(t)).normalized())
    prof = [(math.cos(2.0 * math.pi * j / segs) * wire_r, math.sin(2.0 * math.pi * j / segs) * wire_r) for j in range(segs)]
    return _make_profile_sweep(name, pts, normals, [prof] * n, closed_loop=closed_loop, cap_ends=not closed_loop, mat=mat, xform=xform)


def _make_roller_buckle(name, width=0.028, height=0.032, wire_r=0.0024, mat=None, xform=None, include_prong=True, prong_angle=0.22):
    """
    Sculpted metal roller buckle in local space (frame lies in XZ plane, outward face = +Y):
    rounded hollow rectangular frame + recessed center bar + curved locking prong + roller sleeve.
    """
    parts = []
    pts_2d = _rounded_rect_loop(width, height, corner_r=min(width, height) * 0.24, corner_segs=4)
    # Give slight forward bow so buckle hugs curved leather straps
    frame_pts = [Vector((x, -0.0025 * (z / max(1e-4, height * 0.5)) ** 2, z)) for x, z in pts_2d]
    parts.append(_make_tube_wire(name + "_Frame", frame_pts, wire_r=wire_r, segs=8, closed_loop=True, mat=mat, xform=xform))

    # Center crossbar + thicker roller tube on top edge
    bar_pts = [Vector((-width * 0.48, -0.0005, 0.0)), Vector((0.0, 0.0012, 0.0)), Vector((width * 0.48, -0.0005, 0.0))]
    parts.append(_make_tube_wire(name + "_Bar", bar_pts, wire_r=wire_r * 0.85, segs=8, closed_loop=False, mat=mat, xform=xform))

    roller_pts = [
        Vector((-width * 0.34, -0.0020, height * 0.49)),
        Vector((0.0, -0.0020, height * 0.50)),
        Vector((width * 0.34, -0.0020, height * 0.49)),
    ]
    parts.append(_make_tube_wire(name + "_Roller", roller_pts, wire_r=wire_r * 1.45, segs=8, closed_loop=False, mat=mat, xform=xform))

    if include_prong:
        prong_pts = [
            Vector((0.0, 0.0005, -0.001)),
            Vector((0.0, 0.0038 + math.sin(prong_angle) * 0.003, height * 0.24)),
            Vector((0.0, 0.0026 + math.sin(prong_angle) * 0.002, height * 0.48)),
            Vector((0.0, 0.0010, height * 0.54)),
        ]
        parts.append(_make_tube_wire(name + "_Prong", prong_pts, wire_r=wire_r * 0.68, segs=6, closed_loop=False, mat=mat, xform=xform))

    return _join_objs(parts, name)


def _make_d_ring(name, inner_w=0.024, inner_h=0.020, wire_r=0.0020, mat=None, xform=None):
    """Sculpted tubular metal D-ring in local XZ plane (flat base on -Z, arch to +Z)."""
    hw = inner_w * 0.5 + wire_r
    pts = [
        Vector((-hw, 0.0, -inner_h * 0.32)),
        Vector((0.0, 0.0, -inner_h * 0.34)),
        Vector((hw, 0.0, -inner_h * 0.32)),
    ]
    # Rounded bottom corners + smooth semi-elliptical upper arch
    arch_segs = 12
    for k in range(arch_segs + 1):
        a = math.pi * (k / float(arch_segs))
        pts.append(Vector((math.cos(a) * hw, 0.0, math.sin(a) * (inner_h * 0.92) - inner_h * 0.14)))
    return _make_tube_wire(name, pts, wire_r=wire_r, segs=8, closed_loop=True, mat=mat, xform=xform)


def _make_triglide(name, width=0.028, height=0.022, wire_r=0.0019, mat=None, xform=None):
    """Sculpted 3-bar tactical webbing adjuster/tri-glide in local XZ plane."""
    parts = []
    pts_2d = _rounded_rect_loop(width, height, corner_r=0.004, corner_segs=3)
    frame_pts = [Vector((x, 0.0012 * (1.0 - (z / max(1e-4, height * 0.5)) ** 2), z)) for x, z in pts_2d]
    parts.append(_make_tube_wire(name + "_Frame", frame_pts, wire_r=wire_r, segs=7, closed_loop=True, mat=mat, xform=xform))
    mid_pts = [Vector((-width * 0.46, 0.0018, 0.0)), Vector((0.0, 0.0024, 0.0)), Vector((width * 0.46, 0.0018, 0.0))]
    parts.append(_make_tube_wire(name + "_Mid", mid_pts, wire_r=wire_r * 0.92, segs=7, closed_loop=False, mat=mat, xform=xform))
    return _join_objs(parts, name)


def _make_side_release_buckle(name, width=0.032, length=0.048, thick=0.0095, mat=None, xform=None):
    """
    Sculpted 3-part tactical quick-release sternum/cummerbund buckle (local X=length along strap,
    Z=width across strap, +Y=outward face): female contoured shell + recessed side latches + male fork.
    """
    parts = []
    # Female housing (left half: -length*0.50 .. +0.002)
    f_pts = [
        Vector((-length * 0.50, 0.0, 0.0)),
        Vector((-length * 0.30, 0.0014, 0.0)),
        Vector((-length * 0.08, 0.0018, 0.0)),
        Vector((0.003, 0.0012, 0.0)),
    ]
    f_nrms = [Vector((0.0, 1.0, 0.0))] * len(f_pts)
    f_profs = [
        _pillow_profile(width * 0.44, thick * 0.44, segs=12, edge_bead=0.0005),
        _pillow_profile(width * 0.50, thick * 0.52, segs=12, edge_bead=0.0006),
        _pillow_profile(width * 0.51, thick * 0.52, segs=12, edge_bead=0.0006),
        _pillow_profile(width * 0.42, thick * 0.46, segs=12, edge_bead=0.0003),
    ]
    parts.append(_make_profile_sweep(name + "_Female", f_pts, f_nrms, f_profs, mat=mat, xform=xform))

    # Recessed side latch ears (slight inward button tabs visible on ±Z sides)
    for sign in (-1.0, 1.0):
        ear_pts = [Vector((-0.004, 0.0010, sign * width * 0.44)), Vector((0.011, 0.0008, sign * width * 0.47)), Vector((0.022, 0.0006, sign * width * 0.39))]
        ear_n = [Vector((0.0, 1.0, 0.0))] * 3
        ear_p = [
            _pillow_profile(0.0035, thick * 0.32, segs=8),
            _pillow_profile(0.0052, thick * 0.38, segs=8),
            _pillow_profile(0.0040, thick * 0.30, segs=8),
        ]
        parts.append(_make_profile_sweep(name + f"_Latch_{sign}", ear_pts, ear_n, ear_p, mat=mat, xform=xform))

    # Male end cap bridge + center guide spine
    m_pts = [Vector((0.006, 0.0012, 0.0)), Vector((length * 0.24, 0.0014, 0.0)), Vector((length * 0.50, 0.0, 0.0))]
    m_nrms = [Vector((0.0, 1.0, 0.0))] * 3
    m_profs = [
        _pillow_profile(width * 0.20, thick * 0.36, segs=10),
        _pillow_profile(width * 0.47, thick * 0.48, segs=12),
        _pillow_profile(width * 0.43, thick * 0.42, segs=12),
    ]
    parts.append(_make_profile_sweep(name + "_Male", m_pts, m_nrms, m_profs, mat=mat, xform=xform))

    # Exposed webbing keeper bar loop on both outer ends
    for sign in (-1.0, 1.0):
        x_end = sign * length * 0.52
        pts_bar = [
            Vector((x_end, -0.0018, -width * 0.42)),
            Vector((x_end + sign * 0.004, 0.0015, -width * 0.42)),
            Vector((x_end + sign * 0.004, 0.0015, width * 0.42)),
            Vector((x_end, -0.0018, width * 0.42)),
        ]
        parts.append(_make_tube_wire(name + f"_EndBar_{sign}", pts_bar, wire_r=0.0018, segs=6, closed_loop=False, mat=mat, xform=xform))

    return _join_objs(parts, name)


def _eval_catmull_rom(ctrl_pts, samples_per_seg=4):
    """Smooth Catmull-Rom spline interpolation through a list of Vector control points."""
    if len(ctrl_pts) < 2:
        return list(ctrl_pts)
    ext = [ctrl_pts[0] + (ctrl_pts[0] - ctrl_pts[1])] + list(ctrl_pts) + [ctrl_pts[-1] + (ctrl_pts[-1] - ctrl_pts[-2])]
    out = []
    for i in range(1, len(ext) - 2):
        p0, p1, p2, p3 = ext[i - 1], ext[i], ext[i + 1], ext[i + 2]
        steps = samples_per_seg
        for s in range(steps):
            t = s / float(steps)
            t2 = t * t
            t3 = t2 * t
            pt = 0.5 * (
                (2.0 * p1)
                + (-p0 + p2) * t
                + (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * t2
                + (-p0 + 3.0 * p1 - 3.0 * p2 + p3) * t3
            )
            out.append(pt)
    out.append(ctrl_pts[-1].copy())
    return out


# ---------------------------------------------------------------------------
# Asset 1: ZSE_Gear_SurvivalPack
# ---------------------------------------------------------------------------

def _build_spiral_bedroll(mats, pack_width=0.35, top_z=0.178, center_y=0.088):
    """
    Organic curved rolled bedroll sitting across the top of ZSE_Gear_SurvivalPack:
    - Downward shoulder bow, waist pinching under the two leather straps (X = +-0.084),
    - Longitudinal cloth wrinkle waves,
    - Genuine spiral-rolled layered cloth cross-section at both open ends!
    """
    roll_len = 0.345
    base_r = 0.048
    strap_xs = (-0.084, 0.084)

    # 1) Outer shell body (organic pinched drum with subtle bow)
    nu = 26   # along X length
    nv = 20   # around circumference
    bm = bmesh.new()
    rings = []
    for iu in range(nu + 1):
        u = iu / float(nu)
        x = (u - 0.5) * roll_len
        # Slight natural bow downwards at outer ends
        sag_z = -0.013 * ((u - 0.5) * 2.0) ** 2
        # Waist cinch pinch beneath the two lashing straps
        pinch = 0.0
        for sx in strap_xs:
            pinch += 0.145 * math.exp(-((x - sx) / 0.022) ** 2)
        # Subtle slight flair at very open rolled ends
        end_flare = 0.055 * (abs(u - 0.5) * 2.0) ** 6
        cy = center_y + 0.004 * math.sin(u * math.pi)
        cz = top_z + sag_z
        ring = []
        for iv in range(nv):
            ang = 2.0 * math.pi * iv / nv
            # Slight oval squish (wider Y/Z contact flattening at bottom resting on pack)
            r_local = base_r * (1.0 - pinch + end_flare)
            # Wrinkle modulation concentrated near cinched straps
            wrinkle = 0.0018 * math.sin(ang * 7.0 + x * 24.0) * (0.25 + 1.8 * pinch)
            wrinkle += 0.0012 * math.cos(x * 58.0 + math.sin(ang * 3.0) * 1.4)
            r_f = r_local + wrinkle
            # Soft tuck seam flap spiral ridge along the lower rear edge
            seam = math.exp(-((ang - 0.65) / 0.22) ** 2) * 0.0038
            r_f += seam
            dy = math.cos(ang) * r_f * 1.04
            dz = math.sin(ang) * r_f * 0.96
            if dz < -r_local * 0.72:
                dz = -r_local * 0.72 + (dz + r_local * 0.72) * 0.35
            ring.append(bm.verts.new(Vector((x, cy + dy, cz + dz))))
        rings.append(ring)

    for iu in range(nu):
        for iv in range(nv):
            ivn = (iv + 1) % nv
            bm.faces.new((rings[iu][iv], rings[iu + 1][iv], rings[iu + 1][ivn], rings[iu][ivn]))

    # Recessed spiral-layered end caps (creates crisp authentic rolled-blanket silhouette!)
    for end_i, sign in ((0, -1.0), (nu, 1.0)):
        ring = rings[end_i]
        u = 0.0 if end_i == 0 else 1.0
        x_end = sign * roll_len * 0.5
        sag_z = -0.013
        cy = center_y
        cz = top_z + sag_z
        # 3 inward concentric recessed rings with spiral radial step offset!
        cur_ring = ring
        for step_r in range(1, 5):
            frac = 1.0 - step_r * 0.205
            inset_x = x_end - sign * (0.0025 + step_r * 0.0032)
            inner_ring = []
            for iv in range(nv):
                ang = 2.0 * math.pi * iv / nv
                # Archimedean spiral wobble to imply layered wool blanket roll
                spiral_wave = 0.0028 * math.sin(ang * 2.0 + step_r * 1.8)
                rr = base_r * max(0.10, frac) + spiral_wave
                vy = cy + math.cos(ang) * rr * 1.02
                vz = cz + math.sin(ang) * rr * 0.94
                inner_ring.append(bm.verts.new(Vector((inset_x, vy, vz))))
            for iv in range(nv):
                ivn = (iv + 1) % nv
                if sign > 0:
                    bm.faces.new((cur_ring[iv], inner_ring[iv], inner_ring[ivn], cur_ring[ivn]))
                else:
                    bm.faces.new((cur_ring[iv], cur_ring[ivn], inner_ring[ivn], inner_ring[iv]))
            cur_ring = inner_ring
        cen_v = bm.verts.new(Vector((x_end - sign * 0.019, cy, cz)))
        for iv in range(nv):
            ivn = (iv + 1) % nv
            if sign > 0:
                bm.faces.new((cur_ring[iv], cen_v, cur_ring[ivn]))
            else:
                bm.faces.new((cur_ring[iv], cur_ring[ivn], cen_v))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("Bedroll_Body_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    bedroll = bpy.data.objects.new("Bedroll_Body", mesh)
    bpy.context.collection.objects.link(bedroll)
    _set_smooth(bedroll, True)
    _assign_mat(bedroll, mats["pack_bedroll"])

    parts = [bedroll]

    # 2) Two curved leather lashing straps wrapping snugly around the pinched bedroll waist + roller buckles!
    for idx, sx in enumerate(strap_xs):
        u = (sx / roll_len) + 0.5
        sag_z = -0.013 * ((u - 0.5) * 2.0) ** 2
        cy = center_y + 0.004 * math.sin(u * math.pi)
        cz = top_z + sag_z
        r_strap = base_r * 0.875

        strap_pts = []
        strap_nrms = []
        # Starts behind pack ridge, wraps up and over bedroll, descends onto outer top flap (+Y)
        strap_pts.append(Vector((sx, 0.016, cz - 0.042)))
        strap_nrms.append(Vector((0.0, -0.95, 0.3)))
        wrap_steps = 14
        for k in range(wrap_steps + 1):
            # Sweep from lower back (pi + 0.65) over top (pi/2) to front outer face (-0.52)
            a = math.radians(205.0) - (math.radians(240.0) * k / float(wrap_steps))
            dy = math.cos(a) * r_strap * 1.05
            dz = math.sin(a) * r_strap * 0.98
            if dz < -r_strap * 0.72:
                dz = -r_strap * 0.72 + (dz + r_strap * 0.72) * 0.35
            nrm = Vector((0.0, math.cos(a), math.sin(a))).normalized()
            strap_pts.append(Vector((sx, cy + dy, cz + dz)) + nrm * 0.0032)
            strap_nrms.append(nrm)
        # Continue slightly down onto the upper outer flap (+Y side) where roller buckle locks
        strap_pts.append(Vector((sx, cy + 0.056, cz - 0.048)))
        strap_nrms.append(Vector((0.0, 0.96, 0.25)).normalized())
        strap_pts.append(Vector((sx, cy + 0.068, cz - 0.095)))
        strap_nrms.append(Vector((0.0, 0.98, 0.16)).normalized())

        profs = [_pillow_profile(0.0115, 0.0028, segs=8, edge_bead=0.0005)] * len(strap_pts)
        lstrap = _make_profile_sweep(
            f"Bedroll_Strap_{idx}", strap_pts, strap_nrms, profs, mat=mats["pack_leather"]
        )
        parts.append(lstrap)

        # Leather keeper loop just below the buckle
        k_pos = Vector((sx, cy + 0.066, cz - 0.072))
        k_rot = Euler((math.radians(-10.0), 0.0, 0.0), "XYZ").to_matrix().to_4x4()
        k_pts = [Vector((x, y, 0.0)) for x, y in _rounded_rect_loop(0.026, 0.009, 0.003, 2)]
        parts.append(_make_tube_wire(
            f"Bedroll_Keeper_{idx}", k_pts, wire_r=0.0021, segs=5, closed_loop=True,
            mat=mats["pack_leather"], xform=Matrix.Translation(k_pos) @ k_rot,
        ))

        # Sculpted hollow brass roller buckle seated cleanly on the outer strap curve (+Y)
        b_pos = Vector((sx, cy + 0.055, cz - 0.036))
        b_rot = Euler((math.radians(22.0), 0.0, math.radians(180.0)), "XYZ").to_matrix().to_4x4()
        parts.append(_make_roller_buckle(
            f"Bedroll_Buckle_{idx}", width=0.027, height=0.030, wire_r=0.0021,
            mat=mats["metal_brass"], xform=Matrix.Translation(b_pos) @ b_rot,
        ))

    return parts


def _build_lumbar_back_pad(mats, back_y=0.0):
    """Subtle quilted ergonomic spine/lumbar bolsters on Y=0 so the back panel reads realistic."""
    parts = []
    # Two vertical cushioned bolsters flanking a central ventilation spine channel
    for sign in (-1.0, 1.0):
        pts = [
            Vector((sign * 0.062, back_y + 0.008, -0.155)),
            Vector((sign * 0.064, back_y + 0.004, -0.075)),
            Vector((sign * 0.066, back_y + 0.006, 0.015)),
            Vector((sign * 0.064, back_y + 0.004, 0.105)),
            Vector((sign * 0.058, back_y + 0.010, 0.155)),
        ]
        nrms = [Vector((0.0, -1.0, 0.0))] * len(pts)
        profs = [
            _pillow_profile(0.036, 0.006, segs=12),
            _pillow_profile(0.044, 0.010, segs=12),
            _pillow_profile(0.045, 0.011, segs=12),
            _pillow_profile(0.043, 0.010, segs=12),
            _pillow_profile(0.034, 0.006, segs=12),
        ]
        parts.append(_make_profile_sweep(
            f"Pack_LumbarPad_{sign}", pts, nrms, profs, mat=mats["harness_pad"]
        ))
    return parts


def build_survival_pack_asset(mats):
    """
    Builds ZSE_Gear_SurvivalPack:
      - Refined Quaternius_Backpack_Survival_CC0.glb core (welded, smoothed, crease-preserving SubD,
        old low-poly bedroll & V-straps stripped, proper GearZone_* material mapping)
      - Organic curved spiral-rolled bedroll + 2 leather straps + sculpted brass roller buckles
      - Quilted ergonomic back pad (flat contact plane at Y=0, pockets protruding toward +Y)
      - Bilateral contoured side compression straps w/ D-rings & tri-glides
      - Woven curved top grab handle w/ stitched anchor pads
      - Slightly angled Quarantine-Amber woven rescue tag w/ brass grommet & ring
    Dimensions: W ~0.35m, D ~0.18m, H ~0.48m; back at Y=0; center X=0, Z=0.
    """
    glb_path = os.path.join(CC0_GEAR_DIR, "Quaternius_Backpack_Survival_CC0.glb")
    if not os.path.exists(glb_path):
        raise FileNotFoundError(f"Missing CC0 asset: {glb_path}")

    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=glb_path)
    imported = [o for o in bpy.data.objects if o not in before]
    pack_meshes = [o for o in imported if o.type == "MESH"]
    for o in imported:
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)

    core = _join_objs(pack_meshes, "Pack_CC0_Refined")
    bpy.ops.object.select_all(action="DESELECT")
    core.select_set(True)
    bpy.context.view_layer.objects.active = core
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Identify original glTF material indices before remapping
    orig_mat_names = [m.name if m else "" for m in core.data.materials]
    brown_idxs = {i for i, n in enumerate(orig_mat_names) if "brown" in n.lower()}
    gold_idxs = {i for i, n in enumerate(orig_mat_names) if "gold" in n.lower()}
    dark_green_idxs = {i for i, n in enumerate(orig_mat_names) if n.lower() == "green"}

    # Weld split glTF normals, remove old low-poly bedroll & its 2 V-shaped top straps
    bm = bmesh.new()
    bm.from_mesh(core.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.001)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    # Connected islands
    visited = set()
    to_remove = set()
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
        fs = [f for f in bm.faces if any(vv.index in comp for vv in f.verts)]
        if not fs:
            continue
        mats_in = {f.material_index for f in fs}
        zs = [bm.verts[i].co.z for i in comp]
        zmax = max(zs)
        # Drop the low-poly bedroll island (Brown) and its two tall V-straps (len ~100, zmax > 1.4)
        if mats_in.issubset(brown_idxs) and len(fs) > 120:
            to_remove.update(fs)
        elif zmax > 1.42 and len(fs) >= 85 and not mats_in.intersection(gold_idxs):
            to_remove.update(fs)

    if to_remove:
        bmesh.ops.delete(bm, geom=list(to_remove), context="FACES")
    orphans = [v for v in bm.verts if len(v.link_faces) == 0]
    if orphans:
        bmesh.ops.delete(bm, geom=orphans, context="VERTS")

    # Classify remaining faces to 3 clean zones: 0=Canvas, 1=Leather, 2=Brass
    # (Reassign dark-green strap accent strips & flap straps to weathered leather for Tarkov-Light contrast!)
    for f in bm.faces:
        if f.material_index in gold_idxs:
            f.material_index = 2
        elif f.material_index in dark_green_idxs or f.material_index in brown_idxs:
            f.material_index = 1
        else:
            f.material_index = 0

    # Mark sharp structural creases on strap edges & buckle borders (> 42 deg) before Catmull-Clark
    crease_layer = bm.edges.layers.float.get("crease_edge")
    if crease_layer is None:
        crease_layer = bm.edges.layers.float.new("crease_edge")
    for e in bm.edges:
        if len(e.link_faces) == 2:
            ang = e.calc_face_angle(0.0)
            m0 = e.link_faces[0].material_index
            m1 = e.link_faces[1].material_index
            if m0 == 2 or m1 == 2 or ang > math.radians(52.0):
                e[crease_layer] = 0.72
            elif ang > math.radians(34.0):
                e[crease_layer] = 0.35

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(core.data)
    bm.free()

    # Map clean GearZone_* slots onto core
    core.data.materials.clear()
    core.data.materials.append(mats["pack_canvas"])
    core.data.materials.append(mats["pack_leather"])
    core.data.materials.append(mats["metal_brass"])

    # Gentle organic polish: 1x SubD (keeps buckles/creases sharp, rounds faceted pouches & top flap!)
    # Apply light crease-preserving smoothing; optimize with gentle planar dissolve afterwards so Pack stays lean (~5-6k tris)!
    sub = core.modifiers.new("SubD_Polish", "SUBSURF")
    sub.levels = 1
    sub.render_levels = 1
    sub.use_creases = True
    _apply_modifiers(core)

    sm = core.modifiers.new("Soften_Body", "SMOOTH")
    sm.iterations = 2
    sm.factor = 0.30
    _apply_modifiers(core)

    # Light silhouette-preserving collapse decimate so core stays crisp & game-ready (LOD0 budget friendly!)
    dec = core.modifiers.new("Optimize_Core", "DECIMATE")
    dec.decimate_type = "COLLAPSE"
    dec.ratio = 0.34
    _apply_modifiers(core)
    _set_smooth(core, True)

    # Re-orient so flat back panel (+Y in source glTF) maps to Y=0 facing -Y, outward pockets toward +Y!
    # Normalize core body to W=0.34m, D=0.178m, H=0.40m (leaving top room for curved bedroll to reach ~0.48m total!)
    coords = [v.co.copy() for v in core.data.vertices]
    min_x, max_x = min(c.x for c in coords), max(c.x for c in coords)
    min_y, max_y = min(c.y for c in coords), max(c.y for c in coords)
    min_z, max_z = min(c.z for c in coords), max(c.z for c in coords)
    cx = 0.5 * (min_x + max_x)
    dx = max(1e-4, max_x - min_x)
    dy = max(1e-4, max_y - min_y)
    dz = max(1e-4, max_z - min_z)

    sx = 0.345 / dx
    sy = 0.178 / dy
    sz = 0.405 / dz
    body_bottom_z = -0.240
    for v in core.data.vertices:
        nx = -(v.co.x - cx) * sx
        ny = (max_y - v.co.y) * sy
        nz = body_bottom_z + (v.co.z - min_z) * sz
        # Slightly flatten back-most vertices onto Y=0.008 so lumbar pads sit cleanly against Y=0
        if ny < 0.012:
            ny = 0.008 + (ny * 0.30)
        v.co = Vector((nx, ny, nz))
    core.data.update()

    # Measure side pouch wall X & body top Z for crisp detail attachment
    mid_verts = [v.co for v in core.data.vertices if -0.17 <= v.co.z <= 0.09]
    body_min_x = min(p.x for p in mid_verts)
    body_max_x = max(p.x for p in mid_verts)
    body_max_y = max(v.co.y for v in core.data.vertices)
    body_top_z = max(v.co.z for v in core.data.vertices)

    # Assemble sculpted detail additions (ZERO primitive boxes!)
    parts = [core]
    parts.extend(_build_lumbar_back_pad(mats, back_y=0.0))
    parts.extend(_build_spiral_bedroll(mats, pack_width=0.35, top_z=body_top_z + 0.026, center_y=0.078))

    # Woven curved top grab handle anchored right behind the bedroll on upper shoulder ridge
    handle_pts = _eval_catmull_rom([
        Vector((-0.068, 0.016, body_top_z - 0.022)),
        Vector((-0.052, 0.020, body_top_z + 0.032)),
        Vector((-0.022, 0.024, body_top_z + 0.064)),
        Vector((0.0,    0.025, body_top_z + 0.068)),
        Vector((0.022,  0.024, body_top_z + 0.064)),
        Vector((0.052,  0.020, body_top_z + 0.032)),
        Vector((0.068,  0.016, body_top_z - 0.022)),
    ], samples_per_seg=3)
    h_nrms = [Vector((0.0, -1.0, 0.35)).normalized() for _ in handle_pts]
    h_profs = []
    for i in range(len(handle_pts)):
        t = i / float(len(handle_pts) - 1)
        mid = math.sin(t * math.pi)
        # Wrapped thicker padded grip sleeve in the center!
        h_profs.append(_pillow_profile(0.0115 + 0.0025 * mid, 0.0042 + 0.0028 * mid, segs=12, edge_bead=0.0004))
    parts.append(_make_profile_sweep("Pack_GrabHandle", handle_pts, h_nrms, h_profs, mat=mats["pack_leather"]))

    # Bilateral contoured side compression straps raycast FLUSH against the actual pack mesh
    # (so upper straps hug the narrower upper body wall and lower straps hug the outer side pouches — 0% floating!)
    for sign, side in ((-1.0, "R"), (1.0, "L")):
        for idx, z_lvl in enumerate((-0.115, 0.032)):
            # Sample actual core surface along Y from near-back (0.022) to outer pocket face (0.145)
            sample_ys = (0.024, 0.048, 0.072, 0.096, 0.120, 0.142)
            raw_pts = []
            raw_nrms = []
            for sy_s in sample_ys:
                hit, loc, norm, _ = core.ray_cast(
                    Vector((sign * 0.45, sy_s, z_lvl)),
                    Vector((-sign, 0.0, 0.0)),
                )
                if hit:
                    n_out = norm.normalized()
                    if n_out.x * sign < 0.0:
                        n_out = -n_out
                    n_blend = (n_out * 0.65 + Vector((sign, 0.0, 0.0)) * 0.35).normalized()
                    raw_pts.append(loc + n_blend * 0.0030)
                    raw_nrms.append(n_blend)
            if len(raw_pts) < 3:
                continue
            # Gently tuck first & last anchors inside body seam so ends never poke out
            raw_pts[0] = raw_pts[0] - Vector((sign * 0.012, 0.0, 0.0))
            raw_pts[-1] = raw_pts[-1] - Vector((sign * 0.012, 0.0, 0.0))
            c_pts = _eval_catmull_rom(raw_pts, samples_per_seg=2)
            c_nrms = []
            for i in range(len(c_pts)):
                u = i / float(max(1, len(c_pts) - 1)) * (len(raw_nrms) - 1)
                i0 = min(len(raw_nrms) - 1, int(u))
                i1 = min(len(raw_nrms) - 1, i0 + 1)
                c_nrms.append(raw_nrms[i0].lerp(raw_nrms[i1], u - i0).normalized())
            c_profs = [_pillow_profile(0.0102, 0.0024, segs=8, edge_bead=0.0004)] * len(c_pts)
            parts.append(_make_profile_sweep(
                f"Pack_SideComp_{side}_{idx}", c_pts, c_nrms, c_profs, mat=mats["pack_leather"]
            ))

            # Anchor D-ring and tri-glide strictly onto the sampled outer strap curve!
            mid_i = min(len(c_pts) - 2, max(1, int(len(c_pts) * 0.36)))
            tg_i = min(len(c_pts) - 2, max(1, int(len(c_pts) * 0.68)))
            dr_pos = c_pts[mid_i] + c_nrms[mid_i] * 0.0035
            dr_rot = Euler((0.0, math.radians(-sign * 90.0), math.radians(sign * 90.0)), "XYZ").to_matrix().to_4x4()
            parts.append(_make_d_ring(
                f"Pack_SideDRing_{side}_{idx}", inner_w=0.019, inner_h=0.016, wire_r=0.0017,
                mat=mats["metal_brass"], xform=Matrix.Translation(dr_pos) @ dr_rot,
            ))

            tg_pos = c_pts[tg_i] + c_nrms[tg_i] * 0.0028
            tg_rot = Euler((0.0, 0.0, math.radians(sign * 90.0)), "XYZ").to_matrix().to_4x4()
            parts.append(_make_triglide(
                f"Pack_SideTriGlide_{side}_{idx}", width=0.024, height=0.017, wire_r=0.0016,
                mat=mats["metal_brass"], xform=Matrix.Translation(tg_pos) @ tg_rot,
            ))

    # Quarantine-Amber textile rescue tag (soft folded ribbon w/ curl, grommet & split-ring anchored cleanly to outer pocket face!)
    tag_x = 0.072
    hit_t, loc_t, norm_t, _ = core.ray_cast(Vector((tag_x, 0.40, -0.068)), Vector((0.0, -1.0, 0.0)))
    if hit_t:
        tag_anchor = loc_t + Vector((0.0, 0.006, 0.0))
    else:
        tag_anchor = Vector((tag_x, body_max_y - 0.006, -0.068))
    tag_rot = Euler((math.radians(6.0), math.radians(-12.0), math.radians(6.0)), "XYZ").to_matrix().to_4x4()
    tag_xf = Matrix.Translation(tag_anchor - Vector((0.0, 0.0, 0.030))) @ tag_rot
    t_pts = [
        Vector((0.0, 0.000, 0.032)),
        Vector((0.0, 0.003, 0.018)),
        Vector((0.0, 0.005, 0.000)),
        Vector((0.0, 0.004, -0.018)),
        Vector((0.0, 0.001, -0.032)),
    ]
    t_nrms = [Vector((0.0, 1.0, 0.0))] * len(t_pts)
    t_profs = [
        _pillow_profile(0.0168, 0.0019, segs=8, edge_bead=0.0005),
        _pillow_profile(0.0182, 0.0024, segs=8, edge_bead=0.0006),
        _pillow_profile(0.0184, 0.0024, segs=8, edge_bead=0.0006),
        _pillow_profile(0.0180, 0.0023, segs=8, edge_bead=0.0006),
        _pillow_profile(0.0158, 0.0019, segs=8, edge_bead=0.0005),
    ]
    parts.append(_make_profile_sweep("Pack_AmberTag", t_pts, t_nrms, t_profs, mat=mats["amber_tag"], xform=tag_xf))

    # Metal grommet ring + split attachment ring on top of amber tag
    ring_pts = [Vector((math.cos(a) * 0.0068, 0.001, 0.033 + math.sin(a) * 0.0068)) for a in [2.0 * math.pi * k / 10 for k in range(10)]]
    parts.append(_make_tube_wire("Pack_TagRing", ring_pts, wire_r=0.0014, segs=5, closed_loop=True, mat=mats["metal_brass"], xform=tag_xf))

    pack = _join_objs(parts, "ZSE_Gear_SurvivalPack")

    # Enforce exact flat back plane >= Y=0.0 and center X=0, Z=0 with realistic dimensions (~0.35 x 0.18 x 0.48)
    pts = [v.co for v in pack.data.vertices]
    min_y = min(p.y for p in pts)
    min_z, max_z = min(p.z for p in pts), max(p.z for p in pts)
    min_x, max_x = min(p.x for p in pts), max(p.x for p in pts)
    shift_x = -0.5 * (min_x + max_x)
    shift_y = -min_y
    shift_z = -0.5 * (min_z + max_z)
    for v in pack.data.vertices:
        v.co.x += shift_x
        v.co.y += shift_y
        v.co.z += shift_z
    pack.data.update()

    _smart_unwrap(pack, angle_deg=66.0, margin=0.016)
    _set_smooth(pack, True)
    return pack


# ---------------------------------------------------------------------------
# Asset 2: ZSE_Gear_PackHarness (Reference Mesh + Surface-Draped Fitter)
# ---------------------------------------------------------------------------

def _build_harness_geometry(name, side_guides, mats):
    """
    Constructs anatomically curved padded shoulder straps from left/right guide arrays:
      side_guides = [(sign, side, centers, normals, pad_widths, pad_thicks), ...]
    Adds raised Cordura webbing strips, horizontal keeper loops, chest sternum strap
    with real 3-part quick-release buckle, brass chest D-rings, and lower tri-glides.
    """
    parts = []
    sternum_anchors = {}

    for sign, side, centers, normals, widths, thicks in side_guides:
        # 1) Main padded shoulder strap (10-seg pillow loft tapering smoothly into webbing tail!)
        pad_profs = []
        n_pts = len(centers)
        for i in range(n_pts):
            t = i / float(max(1, n_pts - 1))
            edge_b = 0.0011 if 0.05 < t < 0.72 else 0.0003
            pad_profs.append(_pillow_profile(widths[i], thicks[i], segs=10, edge_bead=edge_b, crown_boost=0.0012 if t < 0.65 else 0.0))

        parts.append(_make_profile_sweep(
            f"Harness_Pad_{side}", centers, normals, pad_profs, mat=mats["harness_pad"]
        ))

        # 2) Raised narrower Cordura daisy-chain webbing strip along upper/front chest pad
        web_end = min(n_pts, max(6, int(n_pts * 0.74)))
        w_centers = [centers[i] + normals[i] * (thicks[i] + 0.0014) for i in range(web_end)]
        w_normals = normals[:web_end]
        w_profs = [_pillow_profile(widths[i] * 0.44, 0.0019, segs=6, edge_bead=0.0003) for i in range(web_end)]
        parts.append(_make_profile_sweep(
            f"Harness_Webbing_{side}", w_centers, w_normals, w_profs, mat=mats["harness_webbing"]
        ))

        # 3) Horizontal elastic keeper loops stitched across webbing strip (tactical hydration/radio route)
        for frac in (0.30, 0.43, 0.56):
            idx = min(web_end - 2, max(1, int(frac * (n_pts - 1))))
            c = centers[idx]
            nrm = normals[idx].normalized()
            tang = (centers[idx + 1] - centers[idx - 1]).normalized()
            binorm = tang.cross(nrm).normalized()
            hw = widths[idx] * 0.64
            loop_pts = [
                c + nrm * (thicks[idx] + 0.0005) - binorm * hw,
                c + nrm * (thicks[idx] + 0.0046) - binorm * (hw * 0.65),
                c + nrm * (thicks[idx] + 0.0052) + binorm * 0.0,
                c + nrm * (thicks[idx] + 0.0046) + binorm * (hw * 0.65),
                c + nrm * (thicks[idx] + 0.0005) + binorm * hw,
            ]
            parts.append(_make_tube_wire(
                f"Harness_Keeper_{side}_{frac:.2f}", loop_pts, wire_r=0.0018, segs=6, mat=mats["harness_webbing"]
            ))

        # 4) Sculpted metal D-ring mounted on upper chest section (approx 36% along spline)
        dr_idx = min(web_end - 2, max(2, int(0.36 * (n_pts - 1))))
        dr_c = centers[dr_idx] + normals[dr_idx] * (thicks[dr_idx] + 0.0045)
        dr_t = (centers[dr_idx + 1] - centers[dr_idx - 1]).normalized()
        dr_n = (normals[dr_idx] - dr_t * normals[dr_idx].dot(dr_t)).normalized()
        dr_b = dr_t.cross(dr_n).normalized()
        dr_mat = Matrix((
            (dr_b.x, dr_n.x, -dr_t.x, dr_c.x),
            (dr_b.y, dr_n.y, -dr_t.y, dr_c.y),
            (dr_b.z, dr_n.z, -dr_t.z, dr_c.z),
            (0.0,    0.0,    0.0,     1.0),
        ))
        parts.append(_make_d_ring(
            f"Harness_DRing_{side}", inner_w=0.022, inner_h=0.018, wire_r=0.0019,
            mat=mats["metal_brass"], xform=dr_mat,
        ))

        # 5) Tri-glide ladderlock adjuster where padded shoulder wing meets lower webbing tail
        tg_idx = min(n_pts - 2, max(4, int(0.72 * (n_pts - 1))))
        tg_c = centers[tg_idx] + normals[tg_idx] * (thicks[tg_idx] + 0.0022)
        tg_t = (centers[tg_idx + 1] - centers[tg_idx - 1]).normalized()
        tg_n = (normals[tg_idx] - tg_t * normals[tg_idx].dot(tg_t)).normalized()
        tg_b = tg_t.cross(tg_n).normalized()
        tg_mat = Matrix((
            (tg_b.x, tg_n.x, -tg_t.x, tg_c.x),
            (tg_b.y, tg_n.y, -tg_t.y, tg_c.y),
            (tg_b.z, tg_n.z, -tg_t.z, tg_c.z),
            (0.0,    0.0,    0.0,     1.0),
        ))
        parts.append(_make_triglide(
            f"Harness_LadderLock_{side}", width=0.028, height=0.020, wire_r=0.0020,
            mat=mats["metal_dark"], xform=tg_mat,
        ))

        # Record sternum attachment station (~48% along spline on front chest)
        st_idx = min(n_pts - 2, max(3, int(0.47 * (n_pts - 1))))
        sternum_anchors[side] = (
            centers[st_idx] + normals[st_idx] * (thicks[st_idx] + 0.0028),
            normals[st_idx].normalized(),
        )

    # 6) Curved sternum chest strap + sculpted 3-piece quick-release buckle!
    if "L" in sternum_anchors and "R" in sternum_anchors:
        p_l, n_l = sternum_anchors["L"]
        p_r, n_r = sternum_anchors["R"]
        mid_n = (n_l + n_r).normalized()
        # Slightly bow chest strap forward to clear shirt buttons/lapels cleanly
        mid_c = (p_l + p_r) * 0.5 + mid_n * 0.014
        st_pts = _eval_catmull_rom([
            p_r,
            p_r.lerp(mid_c, 0.45) + mid_n * 0.004,
            mid_c,
            p_l.lerp(mid_c, 0.45) + mid_n * 0.004,
            p_l,
        ], samples_per_seg=3)
        st_nrms = [mid_n for _ in st_pts]
        st_profs = [_pillow_profile(0.0105, 0.0026, segs=10, edge_bead=0.0004)] * len(st_pts)
        parts.append(_make_profile_sweep("Harness_SternumStrap", st_pts, st_nrms, st_profs, mat=mats["harness_webbing"]))

        # Center side-release buckle aligned to strap tangent
        st_tang = (p_l - p_r).normalized()
        st_up = st_tang.cross(mid_n).normalized()
        bk_mat = Matrix((
            (st_tang.x, mid_n.x, st_up.x, mid_c.x),
            (st_tang.y, mid_n.y, st_up.y, mid_c.y),
            (st_tang.z, mid_n.z, st_up.z, mid_c.z),
            (0.0,       0.0,     0.0,     1.0),
        ))
        parts.append(_make_side_release_buckle(
            "Harness_SternumBuckle", width=0.025, length=0.044, thick=0.0092,
            mat=mats["metal_dark"], xform=bk_mat,
        ))

    harness = _join_objs(parts, name)
    _smart_unwrap(harness, angle_deg=66.0, margin=0.018)
    _set_smooth(harness, True)
    return harness


def _default_harness_guides(back_y=0.0, z_center=0.0):
    """Natural human-proportioned S-curved shoulder harness guide points for standalone GearKit asset."""
    guides = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        ctrl = [
            Vector((sign * 0.095, back_y + 0.008, z_center + 0.165)),
            Vector((sign * 0.104, back_y - 0.036, z_center + 0.215)),
            Vector((sign * 0.114, -0.072,         z_center + 0.245)),
            Vector((sign * 0.122, -0.125,         z_center + 0.232)),
            Vector((sign * 0.130, -0.195,         z_center + 0.180)),
            Vector((sign * 0.136, -0.228,         z_center + 0.105)),
            Vector((sign * 0.142, -0.230,         z_center + 0.025)),
            Vector((sign * 0.150, -0.212,         z_center - 0.055)),
            Vector((sign * 0.164, -0.162,         z_center - 0.118)),
            Vector((sign * 0.172, -0.088,         z_center - 0.152)),
            Vector((sign * 0.158, -0.028,         z_center - 0.166)),
            Vector((sign * 0.128, back_y + 0.004, z_center - 0.170)),
        ]
        norm_ctrl = [
            Vector((0.0, 0.90, 0.42)),
            Vector((0.0, 0.65, 0.76)),
            Vector((0.0, 0.20, 0.98)),
            Vector((sign * 0.10, -0.45, 0.88)),
            Vector((sign * 0.16, -0.86, 0.48)),
            Vector((sign * 0.20, -0.96, 0.10)),
            Vector((sign * 0.24, -0.96, -0.04)),
            Vector((sign * 0.44, -0.88, -0.06)),
            Vector((sign * 0.76, -0.62, -0.06)),
            Vector((sign * 0.96, -0.18, -0.05)),
            Vector((sign * 0.84, 0.48, -0.05)),
            Vector((0.35, 0.92, -0.05)),
        ]
        pts = _eval_catmull_rom(ctrl, samples_per_seg=3)
        nrms = []
        n_c = len(norm_ctrl)
        for i in range(len(pts)):
            u = i / float(len(pts) - 1) * (n_c - 1)
            i0 = min(n_c - 1, int(u))
            i1 = min(n_c - 1, i0 + 1)
            f = u - i0
            nrms.append(norm_ctrl[i0].lerp(norm_ctrl[i1], f).normalized())

        widths = []
        thicks = []
        for i in range(len(pts)):
            t = i / float(len(pts) - 1)
            if t < 0.68:
                # Full contoured padded shoulder wing (0.025..0.031m half-width -> 5-6cm realistic pad!)
                w = 0.025 + 0.006 * math.sin(min(1.0, t / 0.68) * math.pi)
                th = 0.0082 + 0.0018 * math.sin(min(1.0, t / 0.68) * math.pi)
            else:
                # Taper smoothly into 2.6cm nylon adjustment webbing tail
                k = (t - 0.68) / 0.32
                k_s = k * k * (3.0 - 2.0 * k)
                w = 0.025 * (1.0 - k_s) + 0.013 * k_s
                th = 0.0082 * (1.0 - k_s) + 0.0028 * k_s
            widths.append(w)
            thicks.append(th)
        guides.append((sign, side, pts, nrms, widths, thicks))
    return guides


def build_pack_harness_asset(mats):
    """Builds standalone reference mesh ZSE_Gear_PackHarness (back anchor at Y=0, centered Z=0)."""
    return _build_harness_geometry("ZSE_Gear_PackHarness", _default_harness_guides(back_y=0.0, z_center=0.0), mats)


# ---------------------------------------------------------------------------
# Asset 3: ZSE_Gear_Beanie (Double-Layer Ribbed Cuff + 6-Panel Crown Seams)
# ---------------------------------------------------------------------------

def build_beanie_asset(mats):
    """
    Modular watch-cap beanie modeled cleanly around a realistic head silhouette:
    - Double-layer folded ribbed cuff (soft bulbous bottom fold, distinct cuff shelf)
    - 36 crisp-yet-soft vertical knit ribs fading cleanly into the crown body
    - 6-panel gathered crown-dart seam valleys tapering to a softly slouched apex
    - Closed inner fabric liner thickness (zero knife-edge single-sided rim!)
    - Subtle woven front-left cuff brand tab
    """
    rx = 0.090
    ry = 0.106
    h_total = 0.188
    n_seg = 72  # 3 vertices per rib (24 ribs x 3 = 72 -> Nyquist-clean crisp knit ribs!)

    # Profile stations (z, radial_mult, rib_amp, is_cuff, seam_amp) from inner liner -> bottom fold -> cuff -> crown -> apex
    profile_specs = [
        # Inner liner returning upward under cuff (gives real double-layer wool thickness!)
        (0.042, 0.905, 0.0005, False, 0.0000),
        (0.016, 0.915, 0.0008, False, 0.0000),
        (0.003, 0.955, 0.0014, True,  0.0000),
        # Soft bulbous folded bottom edge
        (-0.002, 1.015, 0.0024, True, 0.0002),
        (0.008, 1.060, 0.0034, True,  0.0004),
        (0.025, 1.076, 0.0038, True,  0.0006),
        (0.044, 1.073, 0.0038, True,  0.0007),
        (0.060, 1.060, 0.0035, True,  0.0008),
        # Distinct cuff-fold top shelf stepping cleanly back onto crown body
        (0.065, 1.028, 0.0022, True,  0.0010),
        (0.069, 0.982, 0.0015, False, 0.0014),
        # Crown body rising with gentle curve & 6-panel seam darts
        (0.088, 0.964, 0.0014, False, 0.0022),
        (0.112, 0.918, 0.0012, False, 0.0030),
        (0.138, 0.830, 0.0010, False, 0.0038),
        (0.160, 0.676, 0.0008, False, 0.0040),
        (0.175, 0.452, 0.0005, False, 0.0030),
        (0.184, 0.218, 0.0003, False, 0.0015),
    ]

    bm = bmesh.new()
    v_rings = []
    for z, rm, rib_a, is_cuff, seam_a in profile_specs:
        t_h = max(0.0, min(1.0, z / h_total))
        # Subtle natural slouch backward (+Y) toward crown apex
        slouch_y = 0.016 * (t_h ** 2.1)
        ring = []
        for j in range(n_seg):
            az = 2.0 * math.pi * j / n_seg
            ca, sa = math.cos(az), math.sin(az)
            # Nape sits slightly lower in back (+Y) than forehead (-Y)
            rim_dip = -0.016 * sa * (1.0 - t_h * 0.85)
            # 24 chunky watch-cap vertical knit ribs (Nyquist-clean at 72 segs!)
            rib = rib_a * math.cos(az * 24.0)
            # Subtle 6-panel gathered watch-cap dart seam valleys
            dart = -seam_a * (abs(math.sin(az * 3.0)) ** 8)
            # Micro organic hand-worn asymmetry
            wobble = 0.0009 * math.sin(az * 5.0 + z * 28.0) * (0.4 + 0.6 * t_h)
            rad_scale = rm + (rib + dart + wobble) / 0.095
            vx = ca * rx * rad_scale
            vy = sa * ry * rad_scale + slouch_y
            vz = z + rim_dip - 0.072  # center vertically around Z=0
            ring.append(bm.verts.new(Vector((vx, vy, vz))))
        v_rings.append(ring)

    for ir in range(len(v_rings) - 1):
        r0 = v_rings[ir]
        r1 = v_rings[ir + 1]
        for j in range(n_seg):
            jn = (j + 1) % n_seg
            bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))

    apex_v = bm.verts.new(Vector((0.0, 0.016, h_total - 0.070)))
    for j in range(n_seg):
        jn = (j + 1) % n_seg
        bm.faces.new((v_rings[-1][j], v_rings[-1][jn], apex_v))

    # Close inner liner rim loop gently inside skull dome
    inner_top_v = bm.verts.new(Vector((0.0, 0.0, 0.045 - 0.072)))
    for j in range(n_seg):
        jn = (j + 1) % n_seg
        bm.faces.new((v_rings[0][jn], v_rings[0][j], inner_top_v))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("ZSE_Gear_Beanie_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    beanie = bpy.data.objects.new("ZSE_Gear_Beanie", mesh)
    bpy.context.collection.objects.link(beanie)
    _set_smooth(beanie, True)
    _assign_mat(beanie, mats["beanie_wool"])

    # Tiny woven folded brand tab stitched onto front-left cuff rim (classic survival watch-cap detail!)
    tab_az = math.radians(-118.0)  # front-left (facing -Y, +X)
    tx = math.cos(tab_az) * rx * 1.072
    ty = math.sin(tab_az) * ry * 1.072
    tz = 0.032 - 0.016 * math.sin(tab_az) - 0.072
    tab_n = Vector((math.cos(tab_az), math.sin(tab_az), 0.0)).normalized()
    tab_t = Vector((-math.sin(tab_az), math.cos(tab_az), 0.0)).normalized()
    tab_xf = Matrix((
        (tab_t.x, tab_n.x, 0.0, tx),
        (tab_t.y, tab_n.y, 0.0, ty),
        (0.0,     0.0,     1.0, tz),
        (0.0,     0.0,     0.0, 1.0),
    ))
    tab_pts = [Vector((-0.013, 0.000, 0.0)), Vector((0.0, 0.0018, 0.0)), Vector((0.013, 0.000, 0.0))]
    tab_nrms = [Vector((0.0, 1.0, 0.0))] * 3
    tab_profs = [_pillow_profile(0.0095, 0.0020, segs=8, edge_bead=0.0003)] * 3
    tab = _make_profile_sweep("Beanie_BrandTab", tab_pts, tab_nrms, tab_profs, mat=mats["pack_leather"], xform=tab_xf)

    beanie_full = _join_objs([beanie, tab], "ZSE_Gear_Beanie")
    _smart_unwrap(beanie_full, angle_deg=68.0, margin=0.018)
    _set_smooth(beanie_full, True)
    return beanie_full


# ---------------------------------------------------------------------------
# Asset 4: ZSE_Gear_PlateCarrierL3 (Shooter-Cut SAPI + MOLLE + Mag Pouches)
# ---------------------------------------------------------------------------

def _sapi_half_width(vn, base_hw=0.140):
    """Authentic 5-sided shooter-cut SAPI ballistic plate width envelope (vn=0 bottom, vn=1 top)."""
    if vn < 0.14:
        # Softly rounded lower waist corners
        return base_hw * (0.86 + 0.14 * math.sin((vn / 0.14) * math.pi * 0.5))
    elif vn < 0.58:
        # Slight torso rib flare rising cleanly toward pecs
        t = (vn - 0.14) / 0.44
        return base_hw * (1.0 - 0.04 * math.sin(t * math.pi))
    else:
        # Clipped 45-deg shooter-cut upper shoulder angles for unrestricted rifle weld
        t = (vn - 0.58) / 0.42
        return base_hw * (1.0 - 0.46 * (t ** 1.15))


def _make_sapi_plate_bag(name, width=0.285, height=0.355, thick=0.036, is_back=False, torso_curve_r=0.26, mats=None):
    """
    Anatomically curved shooter-cut SAPI plate bag with pillowed armor contour,
    upper neck scoop, central spine/sternum contour, and raised Cordura edge binding piping!
    Local space: front faces -Y (if not is_back) or +Y (if is_back), base at -height/2.
    """
    sign_y = 1.0 if is_back else -1.0
    nu = 14
    nv = 14
    bm = bmesh.new()
    front_grid = []
    back_grid = []
    hw_max = width * 0.5

    for iv in range(nv + 1):
        vn = iv / float(nv)
        hw = _sapi_half_width(vn, hw_max)
        row_f = []
        row_b = []
        for iu in range(nu + 1):
            un = (iu / float(nu)) * 2.0 - 1.0  # -1..+1
            x = un * hw
            # Upper neck scoop cutout
            neck_scoop = -0.022 * math.exp(-((un) / 0.42) ** 2) * (max(0.0, (vn - 0.72) / 0.28) ** 1.4)
            z = (vn - 0.5) * height + neck_scoop
            # Torso ribcage wrap curvature (edges tuck snugly back around ribs!)
            curve_y = sign_y * (-(x * x) / (2.0 * torso_curve_r))
            # Soft inward slope at upper pecs / upper back shoulder blades
            lean_y = sign_y * (-0.018 * (vn ** 2.2) if not is_back else -0.012 * ((vn - 0.5) ** 2))
            # Pillowed ballistic profile: flat-ish armor plate face, beveled foam perimeter
            edge_dist = min(1.0 - abs(un), vn, 1.0 - vn)
            edge_puff = math.sin(min(1.0, edge_dist / 0.22) * math.pi * 0.5)
            # Subtle centerline relief (spine channel on back, sternum slight hollow on front)
            center_groove = -0.0045 * math.exp(-(un / 0.14) ** 2) if is_back else -0.002 * math.exp(-(un / 0.16) ** 2)
            # Gentle diagonal tension crease near bottom corners
            fold = 0.0012 * math.sin((abs(un) - vn) * 18.0) * (1.0 - edge_puff * 0.4)
            base_y = sign_y * (0.112 + 0.004 * (1.0 if is_back else 0.0)) + curve_y + lean_y
            outer_off = sign_y * (thick * (0.18 + 0.82 * edge_puff) + center_groove + fold)
            inner_off = sign_y * (thick * 0.05 * (1.0 - edge_puff))
            row_f.append(bm.verts.new(Vector((x, base_y + outer_off, z))))
            row_b.append(bm.verts.new(Vector((x, base_y + inner_off, z))))
        front_grid.append(row_f)
        back_grid.append(row_b)

    for iv in range(nv):
        for iu in range(nu):
            if not is_back:
                bm.faces.new((front_grid[iv][iu], front_grid[iv + 1][iu], front_grid[iv + 1][iu + 1], front_grid[iv][iu + 1]))
                bm.faces.new((back_grid[iv][iu], back_grid[iv][iu + 1], back_grid[iv + 1][iu + 1], back_grid[iv + 1][iu]))
            else:
                bm.faces.new((front_grid[iv][iu], front_grid[iv][iu + 1], front_grid[iv + 1][iu + 1], front_grid[iv + 1][iu]))
                bm.faces.new((back_grid[iv][iu], back_grid[iv + 1][iu], back_grid[iv + 1][iu + 1], back_grid[iv][iu + 1]))

    # Stitch outer rim wall cleanly between front & back shells
    for iu in range(nu):
        bm.faces.new((front_grid[0][iu], front_grid[0][iu + 1], back_grid[0][iu + 1], back_grid[0][iu]))
        bm.faces.new((front_grid[nv][iu + 1], front_grid[nv][iu], back_grid[nv][iu], back_grid[nv][iu + 1]))
    for iv in range(nv):
        bm.faces.new((front_grid[iv + 1][0], front_grid[iv][0], back_grid[iv][0], back_grid[iv + 1][0]))
        bm.faces.new((front_grid[iv][nu], front_grid[iv + 1][nu], back_grid[iv + 1][nu], back_grid[iv][nu]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # Capture perimeter points BEFORE freeing bmesh!
    perim = []
    for iu in range(nu):
        perim.append(((front_grid[0][iu].co + back_grid[0][iu].co) * 0.5).copy())
    for iv in range(nv):
        perim.append(((front_grid[iv][nu].co + back_grid[iv][nu].co) * 0.5).copy())
    for iu in range(nu, 0, -1):
        perim.append(((front_grid[nv][iu].co + back_grid[nv][iu].co) * 0.5).copy())
    for iv in range(nv, 0, -1):
        perim.append(((front_grid[iv][0].co + back_grid[iv][0].co) * 0.5).copy())

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    bag = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(bag)
    _set_smooth(bag, True)
    _assign_mat(bag, mats["cordura"])

    # Raised stitched Cordura perimeter binding seam piping
    piping = _make_tube_wire(name + "_Piping", perim, wire_r=0.0052, segs=6, closed_loop=True, mat=mats["webbing"])

    return [bag, piping]


def _make_curved_molle_row(name, z_val, width_x, is_back, torso_curve_r, base_y_off, mats, bartack_count=6):
    """Curved horizontal PALS/MOLLE webbing strip w/ raised vertical bar-tack stitch ribs."""
    sign_y = 1.0 if is_back else -1.0
    parts = []
    pts = []
    nrms = []
    steps = 12
    for i in range(steps + 1):
        un = (i / float(steps)) * 2.0 - 1.0
        x = un * width_x * 0.5
        curve_y = sign_y * (-(x * x) / (2.0 * torso_curve_r))
        y = sign_y * base_y_off + curve_y
        pts.append(Vector((x, y, z_val)))
        nx = x / torso_curve_r
        nrms.append(Vector((nx, sign_y, 0.0)).normalized())
    profs = [_pillow_profile(0.0115, 0.0024, segs=6, edge_bead=0.0003)] * len(pts)
    parts.append(_make_profile_sweep(name + "_Strip", pts, nrms, profs, mat=mats["webbing"]))

    # Vertical bar-tack stitch ribs dividing MOLLE cells
    for k in range(bartack_count):
        un = -0.82 + (1.64 * k / max(1, bartack_count - 1))
        x = un * width_x * 0.5
        curve_y = sign_y * (-(x * x) / (2.0 * torso_curve_r))
        y = sign_y * (base_y_off + 0.0022) + curve_y
        bt_pts = [Vector((x, y, z_val - 0.010)), Vector((x, y, z_val + 0.010))]
        parts.append(_make_tube_wire(name + f"_BT_{k}", bt_pts, wire_r=0.0014, segs=4, mat=mats["metal_dark"]))
    return parts


def _make_rounded_mag_pouch(name, x_center, z_center, torso_curve_r, front_y_base, mats):
    """
    Organic rounded AR/5.56 open-top tactical magazine pouch hugging front plate curvature:
    - Pillowed Cordura gusset pocket body with slightly tapered base & bulging middle
    - Stitched front MOLLE strip & perimeter piping
    - Exposed contoured magazine top floorplate silhouette peeking inside
    - Curved elastic tubular bungee retention loop + molded pull-tab!
    """
    parts = []
    # Curved orientation on front plate
    y_at_x = front_y_base - (x_center * x_center) / (2.0 * torso_curve_r)
    yaw = math.atan2(x_center, torso_curve_r)
    pouch_xf = Matrix.Translation(Vector((x_center, -y_at_x, z_center))) @ Euler((0.0, 0.0, -yaw), "XYZ").to_matrix().to_4x4()

    # Rounded vertical lofted pouch shell (bulges softly low-center like loaded 5.56 mag!)
    pts = [
        Vector((0.0, 0.004, -0.068)),
        Vector((0.0, -0.016, -0.062)),
        Vector((0.0, -0.021, -0.032)),
        Vector((0.0, -0.022, 0.005)),
        Vector((0.0, -0.019, 0.045)),
        Vector((0.0, -0.017, 0.062)),
    ]
    nrms = [Vector((0.0, -1.0, 0.0))] * len(pts)
    profs = [
        _pillow_profile(0.032, 0.008, segs=10, edge_bead=0.0004),
        _pillow_profile(0.037, 0.015, segs=10, edge_bead=0.0006),
        _pillow_profile(0.039, 0.018, segs=10, edge_bead=0.0007),
        _pillow_profile(0.039, 0.018, segs=10, edge_bead=0.0007),
        _pillow_profile(0.038, 0.016, segs=10, edge_bead=0.0006),
        _pillow_profile(0.037, 0.015, segs=10, edge_bead=0.0006),
    ]
    parts.append(_make_profile_sweep(name + "_Body", pts, nrms, profs, mat=mats["cordura"], xform=pouch_xf))

    # Front mini webbing collar band + top mag lip
    band_pts = [Vector((-0.036, -0.032, 0.022)), Vector((0.0, -0.037, 0.022)), Vector((0.036, -0.032, 0.022))]
    band_nrms = [Vector((0.0, -1.0, 0.0))] * 3
    band_profs = [_pillow_profile(0.010, 0.0022, segs=6)] * 3
    parts.append(_make_profile_sweep(name + "_Band", band_pts, band_nrms, band_profs, mat=mats["webbing"], xform=pouch_xf))

    # Exposed contoured dark polymer/metal magazine crown inside top lip (subtle rib ridge silhouette!)
    mag_pts = [Vector((0.0, -0.016, 0.056)), Vector((0.0, -0.015, 0.072)), Vector((0.0, -0.014, 0.088)), Vector((0.0, -0.013, 0.098))]
    mag_nrms = [Vector((0.0, -1.0, 0.0))] * 4
    mag_profs = [
        _pillow_profile(0.028, 0.011, segs=8),
        _pillow_profile(0.029, 0.0118, segs=8),
        _pillow_profile(0.028, 0.011, segs=8),
        _pillow_profile(0.027, 0.0105, segs=8),
    ]
    parts.append(_make_profile_sweep(name + "_MagTop", mag_pts, mag_nrms, mag_profs, mat=mats["metal_dark"], xform=pouch_xf))

    # Elastic tubular bungee retention cord sweeping tautly over top of magazine + sculpted pull-tab!
    cord_pts = _eval_catmull_rom([
        Vector((-0.016, -0.034, 0.048)),
        Vector((-0.014, -0.029, 0.086)),
        Vector((0.0,    -0.013, 0.104)),
        Vector((0.014,  -0.029, 0.086)),
        Vector((0.016,  -0.034, 0.048)),
    ], samples_per_seg=2)
    parts.append(_make_tube_wire(name + "_Bungee", cord_pts, wire_r=0.0020, segs=5, mat=mats["webbing"], xform=pouch_xf))

    # Molded pull-tab loop on top apex of bungee cord
    tab_pts = [
        Vector((-0.008, -0.013, 0.102)),
        Vector((-0.007, -0.021, 0.118)),
        Vector((0.0,    -0.024, 0.122)),
        Vector((0.007,  -0.021, 0.118)),
        Vector((0.008,  -0.013, 0.102)),
    ]
    parts.append(_make_tube_wire(name + "_PullTab", tab_pts, wire_r=0.0025, segs=5, mat=mats["metal_dark"], xform=pouch_xf))
    return parts


def build_plate_carrier_asset(mats):
    """
    Builds ZSE_Gear_PlateCarrierL3 (modular L3 tactical carrier, front facing -Y, centered X=0, Z=0):
      - Anatomically curved Front & Back shooter-cut SAPI plate bags w/ edge piping
      - Curved horizontal PALS/MOLLE rows w/ bar-tacks
      - Upper chest Velcro admin panel w/ zipper welt lip
      - Padded contoured shoulder sleeves w/ comms keeper loops & front adjuster buckles
      - Curved 3-row skeletal side cummerbund w/ front quick-release buckles
      - 3 organic rounded 5.56 mag pouches w/ bungee cords & pull-tabs
      - Rear woven drag handle
    """
    torso_curve_r = 0.27
    parts = []

    # 1) Front & Back shooter-cut SAPI plate bags
    parts.extend(_make_sapi_plate_bag("PC_FrontBag", width=0.285, height=0.355, thick=0.036, is_back=False, torso_curve_r=torso_curve_r, mats=mats))
    parts.extend(_make_sapi_plate_bag("PC_BackBag", width=0.290, height=0.365, thick=0.034, is_back=True, torso_curve_r=torso_curve_r, mats=mats))

    # 2) Curved PALS/MOLLE rows (front lower + full back)
    for idx, z_val in enumerate((-0.115, -0.070, -0.025, 0.020)):
        parts.extend(_make_curved_molle_row(f"PC_FrontMolle_{idx}", z_val, 0.245, False, torso_curve_r, 0.148, mats, bartack_count=6))
    for idx, z_val in enumerate((-0.125, -0.080, -0.035, 0.010, 0.055, 0.100)):
        w_row = 0.250 if z_val < 0.06 else 0.205
        bt_n = 6 if z_val < 0.06 else 5
        parts.extend(_make_curved_molle_row(f"PC_BackMolle_{idx}", z_val, w_row, True, torso_curve_r, 0.149, mats, bartack_count=bt_n))

    # 3) Upper front Velcro admin panel (curved soft panel w/ zipper welt lip & border stitching)
    adm_pts = []
    adm_nrms = []
    for i in range(9):
        un = (i / 8.0) * 2.0 - 1.0
        x = un * 0.095
        y = -0.142 + (x * x) / (2.0 * torso_curve_r)
        adm_pts.append(Vector((x, y, 0.092)))
        adm_nrms.append(Vector((x / torso_curve_r, -1.0, 0.08)).normalized())
    adm_profs = [_pillow_profile(0.032, 0.0038, segs=12, edge_bead=0.0008)] * len(adm_pts)
    parts.append(_make_profile_sweep("PC_AdminPanel", adm_pts, adm_nrms, adm_profs, mat=mats["webbing"]))
    # Subtle admin pouch zipper lip
    zip_pts = [p + n * 0.0042 + Vector((0.0, 0.0, 0.018)) for p, n in zip(adm_pts[1:-1], adm_nrms[1:-1])]
    parts.append(_make_tube_wire("PC_AdminZipLip", zip_pts, wire_r=0.0022, segs=6, mat=mats["metal_dark"]))

    # 4) Three organic rounded 5.56 magazine pouches across lower front
    for idx, xc in enumerate((-0.088, 0.0, 0.088)):
        parts.extend(_make_rounded_mag_pouch(f"PC_MagPouch_{idx}", xc, -0.072, torso_curve_r, 0.150, mats))

    # 5) Padded contoured shoulder sleeves w/ comms loops & front quick-adjust buckles
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        ctrl = [
            Vector((sign * 0.092,  0.105, 0.152)),
            Vector((sign * 0.106,  0.072, 0.212)),
            Vector((sign * 0.114,  0.005, 0.238)),
            Vector((sign * 0.108, -0.056, 0.215)),
            Vector((sign * 0.092, -0.102, 0.152)),
        ]
        nrm_ctrl = [
            Vector((sign * 0.18, 0.85, 0.48)),
            Vector((sign * 0.20, 0.45, 0.87)),
            Vector((sign * 0.22, 0.00, 0.97)),
            Vector((sign * 0.20, -0.52, 0.83)),
            Vector((sign * 0.18, -0.86, 0.48)),
        ]
        pts = _eval_catmull_rom(ctrl, samples_per_seg=3)
        nrms = []
        for i in range(len(pts)):
            u = i / float(len(pts) - 1) * (len(nrm_ctrl) - 1)
            i0 = min(len(nrm_ctrl) - 1, int(u))
            i1 = min(len(nrm_ctrl) - 1, i0 + 1)
            nrms.append(nrm_ctrl[i0].lerp(nrm_ctrl[i1], u - i0).normalized())
        profs = []
        for i in range(len(pts)):
            t = i / float(len(pts) - 1)
            bulge = math.sin(t * math.pi)
            profs.append(_pillow_profile(0.032 + 0.006 * bulge, 0.011 + 0.004 * bulge, segs=14, edge_bead=0.0008))
        parts.append(_make_profile_sweep(f"PC_ShoulderSleeve_{side}", pts, nrms, profs, mat=mats["cordura"]))

        # Hydration/comms elastic tube keeper loops atop shoulder pad
        for frac in (0.35, 0.62):
            idx = int(frac * (len(pts) - 1))
            c = pts[idx]
            n = nrms[idx]
            t = (pts[min(len(pts) - 1, idx + 1)] - pts[max(0, idx - 1)]).normalized()
            b = t.cross(n).normalized()
            lp = [
                c + n * 0.011 - b * 0.030,
                c + n * 0.019 - b * 0.016,
                c + n * 0.020,
                c + n * 0.019 + b * 0.016,
                c + n * 0.011 + b * 0.030,
            ]
            parts.append(_make_tube_wire(f"PC_CommsLoop_{side}_{frac:.2f}", lp, wire_r=0.0022, segs=6, mat=mats["webbing"]))

        # Front shoulder metal adjuster tri-glide
        adj_idx = len(pts) - 3
        ac = pts[adj_idx] + nrms[adj_idx] * 0.014
        at = (pts[adj_idx + 1] - pts[adj_idx - 1]).normalized()
        an = (nrms[adj_idx] - at * nrms[adj_idx].dot(at)).normalized()
        ab = at.cross(an).normalized()
        axf = Matrix((
            (ab.x, an.x, -at.x, ac.x),
            (ab.y, an.y, -at.y, ac.y),
            (ab.z, an.z, -at.z, ac.z),
            (0.0,  0.0,  0.0,   1.0),
        ))
        parts.append(_make_triglide(f"PC_ShoulderBuckle_{side}", width=0.034, height=0.022, wire_r=0.0022, mat=mats["metal_dark"], xform=axf))

    # 6) Curved 3-row skeletal side cummerbund wrapping snugly between front & back plates!
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        for row_i, z_row in enumerate((-0.118, -0.068, -0.018)):
            cb_ctrl = [
                Vector((sign * 0.132,  0.095, z_row)),
                Vector((sign * 0.168,  0.055, z_row)),
                Vector((sign * 0.178,  0.000, z_row)),
                Vector((sign * 0.168, -0.058, z_row)),
                Vector((sign * 0.130, -0.096, z_row)),
            ]
            cb_pts = _eval_catmull_rom(cb_ctrl, samples_per_seg=3)
            cb_nrms = [Vector((sign, 0.0, 0.0)) for _ in cb_pts]
            cb_profs = [_pillow_profile(0.0145, 0.0040, segs=10, edge_bead=0.0005)] * len(cb_pts)
            parts.append(_make_profile_sweep(f"PC_Cummerbund_{side}_{row_i}", cb_pts, cb_nrms, cb_profs, mat=mats["webbing"]))

        # Vertical connector rib & front quick-release cummerbund buckle
        rib_pts = [
            Vector((sign * 0.179, -0.004, -0.132)),
            Vector((sign * 0.179, -0.004, -0.068)),
            Vector((sign * 0.179, -0.004, -0.004)),
        ]
        rib_nrms = [Vector((sign, 0.0, 0.0))] * 3
        rib_profs = [_pillow_profile(0.016, 0.0048, segs=10)] * 3
        parts.append(_make_profile_sweep(f"PC_CumbRib_{side}", rib_pts, rib_nrms, rib_profs, mat=mats["cordura"]))

        bk_xf = Matrix.Translation(Vector((sign * 0.150, -0.088, -0.068))) @ Euler((0.0, 0.0, math.radians(-sign * 52.0)), "XYZ").to_matrix().to_4x4()
        parts.append(_make_side_release_buckle(
            f"PC_CumbBuckle_{side}", width=0.042, length=0.042, thick=0.010, mat=mats["metal_dark"], xform=bk_xf
        ))

    # 7) Rear emergency drag handle tucked cleanly on upper back plate
    drag_pts = _eval_catmull_rom([
        Vector((-0.056, 0.152, 0.125)),
        Vector((-0.048, 0.156, 0.156)),
        Vector((0.0,    0.158, 0.164)),
        Vector((0.048,  0.156, 0.156)),
        Vector((0.056,  0.152, 0.125)),
    ], samples_per_seg=3)
    drag_nrms = [Vector((0.0, 1.0, 0.2)).normalized()] * len(drag_pts)
    drag_profs = [_pillow_profile(0.011, 0.0038, segs=10)] * len(drag_pts)
    parts.append(_make_profile_sweep("PC_DragHandle", drag_pts, drag_nrms, drag_profs, mat=mats["webbing"]))

    carrier = _join_objs(parts, "ZSE_Gear_PlateCarrierL3")
    _smart_unwrap(carrier, angle_deg=66.0, margin=0.016)
    _set_smooth(carrier, True)
    return carrier


# ---------------------------------------------------------------------------
# Asset 5: ZSE_Gear_CoopPatch (Curved 7.5x5.0cm Tactical Velcro Patch)
# ---------------------------------------------------------------------------

def _shield_rect_loop(width=0.075, height=0.050, segs=36):
    """Tactical rounded-rectangle patch silhouette with subtle softened corners."""
    pts = []
    hw = width * 0.5
    hh = height * 0.5
    r = 0.0095
    corners = [
        (hw - r, hh - r, 0.0, math.pi * 0.5),
        (-hw + r, hh - r, math.pi * 0.5, math.pi),
        (-hw + r, -hh + r, math.pi, math.pi * 1.5),
        (hw - r, -hh + r, math.pi * 1.5, math.pi * 2.0),
    ]
    per_c = max(4, segs // 4)
    for cx, cz, a0, a1 in corners:
        for k in range(per_c):
            a = a0 + (a1 - a0) * (k / float(per_c))
            # Slightly shield-tapered bottom corners for tactical silhouette
            taper = 0.94 if cz < 0 else 1.0
            pts.append((cx * taper + math.cos(a) * r, cz + math.sin(a) * r))
    return pts


def build_coop_patch_asset(mats):
    """
    Curved 7.5x5.0 cm tactical Velcro shoulder patch (local outward face = -Y, curved toward +Y
    around sleeve cylinder radius ~0.070m):
      - Velcro loop backing pad (GearZone_PatchVelcro)
      - Woven inner canvas patch face (GearZone_PatchFabric)
      - Raised rounded merrowed embroidered border bead w/ subtle stitch texture (GearZone_PatchBorder)
      - Subtle embroidered inner chevron stripe (reads unmistakably as a callsign patch!)
    """
    sleeve_r = 0.070
    perim_2d = _shield_rect_loop(width=0.075, height=0.050, segs=40)

    def bend(x, y, z):
        # Bend gently inward toward +Y around upper arm cylinder radius
        return Vector((x, y + (x * x) / (2.0 * sleeve_r), z))

    def make_patch_layer(lname, scale_xy, y_front, y_back, mat):
        bm = bmesh.new()
        vf = [bm.verts.new(bend(px * scale_xy, y_front, pz * scale_xy)) for px, pz in perim_2d]
        vb = [bm.verts.new(bend(px * scale_xy, y_back, pz * scale_xy)) for px, pz in perim_2d]
        cf = bm.verts.new(bend(0.0, y_front - 0.0004, 0.0))
        cb = bm.verts.new(bend(0.0, y_back, 0.0))
        n = len(vf)
        for i in range(n):
            inext = (i + 1) % n
            bm.faces.new((vf[i], vf[inext], cf))
            bm.faces.new((vb[inext], vb[i], cb))
            bm.faces.new((vf[i], vb[i], vb[inext], vf[inext]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        m = bpy.data.meshes.new(lname + "_Mesh")
        bm.to_mesh(m)
        bm.free()
        o = bpy.data.objects.new(lname, m)
        bpy.context.collection.objects.link(o)
        _set_smooth(o, True)
        _assign_mat(o, mat)
        return o

    # 1) Slightly wider Velcro loop backing
    velcro = make_patch_layer("Patch_Velcro", 1.03, -0.0012, 0.0006, mats["patch_velcro"])
    # 2) Inner woven fabric face (cleanly takes MPB _PatchColor in Unity!)
    fabric = make_patch_layer("Patch_Fabric", 0.94, -0.0026, -0.0010, mats["patch_fabric"])

    # 3) Raised merrowed embroidered perimeter border bead with subtle organic stitch bumpiness
    border_pts = []
    for i, (px, pz) in enumerate(perim_2d):
        stitch_wave = 0.00022 * math.sin(i * 2.4)
        border_pts.append(bend(px * 0.955, -0.0027 + stitch_wave, pz * 0.955))
    border = _make_tube_wire("Patch_MerrowBorder", border_pts, wire_r=0.0023, segs=6, closed_loop=True, mat=mats["patch_border"])

    # 4) Low-profile flat embroidered tactical callsign chevron stripe (sits flush in fabric face!)
    chev_pts = [
        bend(-0.024, -0.0031, -0.009),
        bend(-0.012, -0.0031,  0.001),
        bend(0.0,    -0.0032,  0.010),
        bend(0.012,  -0.0031,  0.001),
        bend(0.024,  -0.0031, -0.009),
    ]
    chev_nrms = [Vector((0.0, -1.0, 0.0))] * len(chev_pts)
    chev_profs = [_pillow_profile(0.0040, 0.0008, segs=6)] * len(chev_pts)
    chevron = _make_profile_sweep("Patch_Chevron", chev_pts, chev_nrms, chev_profs, mat=mats["patch_border"])

    patch = _join_objs([velcro, fabric, border, chevron], "ZSE_Gear_CoopPatch")
    _smart_unwrap(patch, angle_deg=66.0, margin=0.020)
    _set_smooth(patch, True)
    return patch


# ---------------------------------------------------------------------------
# Asset 6: ZSE_Gear_RiotHelmet (Ballistic Shell + Nape Guard + Swung-Up Visor)
# ---------------------------------------------------------------------------

def _riot_helmet_rim_point(az, rx=0.104, ry=0.124):
    """
    Parametric lower skirt rim of a contoured police riot ballistic shell
    (front = -Y, back = +Y, left = +X, right = -X).
    Produces subtle forward brow peak, raised ear cutouts, and flared rear neck skirt.
    """
    ca = math.cos(az)
    sa = math.sin(az)
    front_w = max(0.0, -sa) ** 1.6
    back_w = max(0.0, sa) ** 1.35
    ear_w = (abs(ca) ** 3.2) * math.exp(-((sa - 0.04) / 0.42) ** 2)
    # Flare slightly outward on ears & rear neck skirt; subtle visor peak at brow
    rad_scale = 1.0 + 0.055 * back_w + 0.050 * ear_w + 0.024 * front_w
    z_rim = 0.030 + 0.012 * front_w - 0.040 * back_w - 0.024 * ear_w
    # Slight upward arch over ears so cheekbones & ear-guard transition reads sharp
    z_rim += 0.010 * (abs(ca) ** 4.0) * math.exp(-((sa + 0.14) / 0.25) ** 2)
    return Vector((ca * rx * rad_scale, sa * ry * rad_scale, z_rim))


def _riot_helmet_shell_point(az, t, rx=0.104, ry=0.124, crown_z=0.136):
    """Evaluates a point on the lofted ballistic riot helmet dome (t=0 rim, t=1 apex)."""
    ca = math.cos(az)
    sa = math.sin(az)
    rim = _riot_helmet_rim_point(az, rx=rx, ry=ry)
    # Smooth ellipsoidal-parabolic dome profile with slight rear occipital fullness
    r_env = math.cos(t * math.pi * 0.5) ** 0.80
    z_env = math.sin(t * math.pi * 0.5) ** 0.88
    occ_bulge = 0.012 * math.sin(t * math.pi) * max(0.0, sa)
    # Crisp dorsal stiffening ridge along top centerline
    ridge = 0.0045 * math.exp(-((ca) / 0.16) ** 2) * (math.sin(t * math.pi) ** 1.2)
    # Subtle lower rim outward bell flare
    bell = 0.007 * ((1.0 - t) ** 3.2) * (0.45 + 0.55 * max(0.0, sa))
    vx = rim.x * r_env + ca * bell * 0.7
    vy = rim.y * r_env + sa * (bell + occ_bulge)
    vz = rim.z * (1.0 - z_env) + crown_z * z_env + ridge
    return Vector((vx, vy, vz))


def build_riot_helmet_asset(mats):
    """
    Builds ZSE_Gear_RiotHelmet (~1,580 tris, strictly box-free, front = -Y, back = +Y):
      - Contoured ballistic shell dome w/ flared rear neck skirt, brow peak & ear cutouts
      - Inner return wall + rolled rubber rim gasket
      - Weathered reflective police stripe band (GearZone_RiotStripe)
      - Quilted rear nape neck-guard flap (GearZone_RiotNape)
      - Inner brow foam padding rim
      - Curved chin strap Y-harness w/ leather chin cup & side-release buckle
      - Machined side visor pivot drums w/ bolt heads & mounting arms
      - Curved smoked polycarbonate riot visor swung UP ~24 degrees w/ crack/fracture grooves
    """
    parts = []
    rx, ry, crown_z = 0.104, 0.124, 0.136

    # 1) Contoured ballistic shell dome + short inner thickness skirt
    n_az = 26
    n_el = 6
    bm = bmesh.new()
    rings = []
    for ie in range(n_el):
        t = ie / float(n_el)
        ring = []
        for ia in range(n_az):
            az = 2.0 * math.pi * ia / n_az
            ring.append(bm.verts.new(_riot_helmet_shell_point(az, t, rx=rx, ry=ry, crown_z=crown_z)))
        rings.append(ring)

    for ie in range(n_el - 1):
        r0, r1 = rings[ie], rings[ie + 1]
        for ia in range(n_az):
            ian = (ia + 1) % n_az
            bm.faces.new((r0[ia], r0[ian], r1[ian], r1[ia]))

    apex_v = bm.verts.new(Vector((0.0, 0.008, crown_z + 0.004)))
    for ia in range(n_az):
        ian = (ia + 1) % n_az
        bm.faces.new((rings[-1][ia], rings[-1][ian], apex_v))

    # Inner shell return (gives real ballistic Kevlar wall thickness looking from below!)
    inner_rim = []
    inner_mid = []
    for ia in range(n_az):
        az = 2.0 * math.pi * ia / n_az
        p0 = _riot_helmet_shell_point(az, 0.0, rx=rx, ry=ry, crown_z=crown_z)
        p1 = _riot_helmet_shell_point(az, 0.22, rx=rx, ry=ry, crown_z=crown_z)
        in_dir0 = Vector((-math.cos(az), -math.sin(az), 0.18)).normalized()
        inner_rim.append(bm.verts.new(p0 + in_dir0 * 0.0072 + Vector((0.0, 0.0, 0.002))))
        inner_mid.append(bm.verts.new(p1 + in_dir0 * 0.0068))
    for ia in range(n_az):
        ian = (ia + 1) % n_az
        bm.faces.new((rings[0][ian], rings[0][ia], inner_rim[ia], inner_rim[ian]))
        bm.faces.new((inner_rim[ian], inner_rim[ia], inner_mid[ia], inner_mid[ian]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    m_shell = bpy.data.meshes.new("RiotHelmet_Shell_Mesh")
    bm.to_mesh(m_shell)
    bm.free()
    shell_obj = bpy.data.objects.new("RiotHelmet_Shell", m_shell)
    bpy.context.collection.objects.link(shell_obj)
    _set_smooth(shell_obj, True)
    _assign_mat(shell_obj, mats["riot_shell"])
    parts.append(shell_obj)

    # 2) Rolled rubber rim gasket hugging exact lower perimeter
    rim_pts = [_riot_helmet_rim_point(2.0 * math.pi * ia / 24, rx=rx, ry=ry) for ia in range(24)]
    parts.append(_make_tube_wire("RiotHelmet_RimGasket", rim_pts, wire_r=0.0054, segs=5, closed_loop=True, mat=mats["riot_nape"]))

    # 3) Weathered reflective police identification band wrapping smoothly around sides & rear occiput
    stripe_pts = []
    stripe_nrms = []
    s_count = 15
    for i in range(s_count):
        az = math.radians(-26.0 + (232.0 * i / float(s_count - 1)))
        p0 = _riot_helmet_shell_point(az, 0.30, rx=rx, ry=ry, crown_z=crown_z)
        p_up = _riot_helmet_shell_point(az, 0.36, rx=rx, ry=ry, crown_z=crown_z)
        p_az = _riot_helmet_shell_point(az + 0.04, 0.30, rx=rx, ry=ry, crown_z=crown_z)
        # Exact outward surface normal via finite differences so ribbon hugs shell curvature 100% flush!
        t_az = (p_az - p0).normalized()
        t_el = (p_up - p0).normalized()
        n = t_az.cross(t_el).normalized()
        if n.dot(Vector((math.cos(az), math.sin(az), 0.2))) < 0.0:
            n = -n
        stripe_pts.append(p0 + n * 0.0014)
        stripe_nrms.append(n)
    stripe_profs = [_pillow_profile(0.0105, 0.0014, segs=4)] * len(stripe_pts)
    parts.append(_make_profile_sweep("RiotHelmet_Stripe", stripe_pts, stripe_nrms, stripe_profs, mat=mats["riot_stripe"]))

    # 4) Quilted rear nape neck-guard flap hanging below rear flared skirt (+Y)
    nu_n = 11
    nv_n = 4
    bm_n = bmesh.new()
    fg_n, bg_n = [], []
    for iv in range(nv_n):
        vn = iv / float(nv_n - 1)  # 0=top tucked under skirt, 1=bottom flap edge
        row_f, row_b = [], []
        for iu in range(nu_n):
            un = iu / float(nu_n - 1) * 2.0 - 1.0  # -1..+1
            az = math.radians(90.0 + un * 58.0)
            rim_p = _riot_helmet_rim_point(az, rx=rx, ry=ry)
            ca, sa = math.cos(az), math.sin(az)
            corner_tuck = 0.016 * (un ** 4) * vn
            drop = vn * (0.074 - corner_tuck)
            flare = 0.014 * (vn ** 1.2)
            # Crisp 4-panel vertical quilted baffle pillows + stitched horizontal bottom hem puff!
            baffle_env = math.sin(vn * math.pi * 0.90 + 0.16)
            baffle = 0.0058 * (abs(math.sin((un * 0.5 + 0.5) * math.pi * 4.0)) ** 0.72) * baffle_env
            base_p = Vector((rim_p.x * (0.98 + 0.04 * vn) + ca * flare * 0.35, rim_p.y + sa * flare, rim_p.z + 0.012 - drop))
            out_n = Vector((ca, sa, 0.10)).normalized()
            row_f.append(bm_n.verts.new(base_p + out_n * (0.0022 + baffle)))
            row_b.append(bm_n.verts.new(base_p - out_n * 0.0032))
        fg_n.append(row_f)
        bg_n.append(row_b)
    for iv in range(nv_n - 1):
        for iu in range(nu_n - 1):
            bm_n.faces.new((fg_n[iv][iu], fg_n[iv][iu + 1], fg_n[iv + 1][iu + 1], fg_n[iv + 1][iu]))
            bm_n.faces.new((bg_n[iv][iu + 1], bg_n[iv][iu], bg_n[iv + 1][iu], bg_n[iv + 1][iu + 1]))
    for iu in range(nu_n - 1):
        bm_n.faces.new((fg_n[0][iu + 1], fg_n[0][iu], bg_n[0][iu], bg_n[0][iu + 1]))
        bm_n.faces.new((fg_n[-1][iu], fg_n[-1][iu + 1], bg_n[-1][iu + 1], bg_n[-1][iu]))
    for iv in range(nv_n - 1):
        bm_n.faces.new((fg_n[iv][0], fg_n[iv + 1][0], bg_n[iv + 1][0], bg_n[iv][0]))
        bm_n.faces.new((fg_n[iv + 1][-1], fg_n[iv][-1], bg_n[iv][-1], bg_n[iv + 1][-1]))
    bmesh.ops.recalc_face_normals(bm_n, faces=bm_n.faces)
    m_nape = bpy.data.meshes.new("RiotHelmet_NapeGuard_Mesh")
    bm_n.to_mesh(m_nape)
    bm_n.free()
    nape_obj = bpy.data.objects.new("RiotHelmet_NapeGuard", m_nape)
    bpy.context.collection.objects.link(nape_obj)
    _set_smooth(nape_obj, True)
    _assign_mat(nape_obj, mats["riot_nape"])
    parts.append(nape_obj)

    # 5) Inner brow foam padding rim tucked inside forehead arch
    brow_pts = []
    brow_nrms = []
    for i in range(7):
        az = math.radians(-136.0 + (92.0 * i / 6.0))
        p = _riot_helmet_rim_point(az, rx=rx * 0.90, ry=ry * 0.91) + Vector((0.0, 0.0, 0.008))
        n = Vector((-math.cos(az), -math.sin(az), -0.25)).normalized()
        brow_pts.append(p)
        brow_nrms.append(n)
    brow_profs = [_pillow_profile(0.011, 0.0055, segs=5)] * len(brow_pts)
    parts.append(_make_profile_sweep("RiotHelmet_BrowPad", brow_pts, brow_nrms, brow_profs, mat=mats["riot_nape"]))

    # 6) Curved chin strap harness + sculpted chin cup + side-release buckle
    chin_center = Vector((0.0, -0.072, -0.106))
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        # Front strap from temple rim to chin cup
        f_pts = _eval_catmull_rom([
            Vector((sign * 0.098, -0.036, 0.010)),
            Vector((sign * 0.088, -0.048, -0.048)),
            Vector((sign * 0.056, -0.066, -0.094)),
            Vector((sign * 0.024, -0.073, -0.105)),
        ], samples_per_seg=1)
        f_nrms = [Vector((sign * 0.85, -0.45, -0.20)).normalized() for _ in f_pts]
        parts.append(_make_profile_sweep(
            f"RiotHelmet_ChinStrap_{side}", f_pts, f_nrms,
            [_pillow_profile(0.0082, 0.0018, segs=4)] * len(f_pts), mat=mats["riot_nape"],
        ))
        # Rear stabilizer strap meeting side-cheek
        r_pts = [
            Vector((sign * 0.096, 0.032, -0.004)),
            Vector((sign * 0.086, -0.008, -0.042)),
            Vector((sign * 0.072, -0.044, -0.072)),
        ]
        r_nrms = [Vector((sign * 0.90, -0.25, -0.25)).normalized() for _ in r_pts]
        parts.append(_make_profile_sweep(
            f"RiotHelmet_ChinBack_{side}", r_pts, r_nrms,
            [_pillow_profile(0.0068, 0.0016, segs=4)] * len(r_pts), mat=mats["riot_nape"],
        ))

    # Curved rounded leather chin cup cradle
    cup_pts = [
        Vector((-0.034, -0.066, -0.098)),
        Vector((-0.018, -0.078, -0.107)),
        Vector((0.0,    -0.081, -0.110)),
        Vector((0.018,  -0.078, -0.107)),
        Vector((0.034,  -0.066, -0.098)),
    ]
    cup_nrms = [Vector((0.0, -0.78, -0.62)).normalized()] * len(cup_pts)
    cup_profs = [
        _pillow_profile(0.010, 0.0024, segs=5),
        _pillow_profile(0.016, 0.0032, segs=5),
        _pillow_profile(0.018, 0.0034, segs=5),
        _pillow_profile(0.016, 0.0032, segs=5),
        _pillow_profile(0.010, 0.0024, segs=5),
    ]
    parts.append(_make_profile_sweep("RiotHelmet_ChinCup", cup_pts, cup_nrms, cup_profs, mat=mats["riot_nape"]))

    # Compact side-release buckle on right jaw strap
    bk_xf = Matrix.Translation(Vector((-0.056, -0.068, -0.088))) @ Euler((math.radians(-18.0), math.radians(-38.0), math.radians(-58.0)), "XYZ").to_matrix().to_4x4()
    bk_pts = [Vector((-0.013, 0.0, 0.0)), Vector((0.0, 0.0012, 0.0)), Vector((0.013, 0.0, 0.0))]
    bk_nrms = [Vector((0.0, 1.0, 0.0))] * 3
    bk_profs = [_pillow_profile(0.009, 0.0038, segs=6), _pillow_profile(0.011, 0.0044, segs=6), _pillow_profile(0.009, 0.0038, segs=6)]
    parts.append(_make_profile_sweep("RiotHelmet_ChinBuckle", bk_pts, bk_nrms, bk_profs, mat=mats["riot_hardware"], xform=bk_xf))

    # 7) Machined side visor pivot drums with bolt heads + exact visor-edge hinge arms!
    pivot_y = -0.014
    pivot_z = 0.036
    visor_tilt_deg = 24.0  # Swung UP ~24 deg so snarling face & teeth read clearly underneath!
    visor_pivot_r = Euler((math.radians(-visor_tilt_deg), 0.0, 0.0), "XYZ").to_matrix()
    pivot_origin = Vector((0.0, pivot_y, pivot_z))

    def _visor_surface_pt(az_deg, vn):
        az = math.radians(az_deg)
        un = (az_deg + 164.0) / 148.0 * 2.0 - 1.0
        rad_x = 0.119 + 0.006 * math.sin(vn * math.pi)
        rad_y = 0.138 + 0.007 * (1.0 - abs(un) ** 1.4)
        lx = math.cos(az) * rad_x
        ly = math.sin(az) * rad_y - pivot_y
        lip_arch = 0.008 * (1.0 - abs(un) ** 2.0)
        lz = -0.006 + vn * 0.098 + lip_arch * (0.4 + 0.6 * vn)
        return pivot_origin + visor_pivot_r @ Vector((lx, ly, lz)), (visor_pivot_r @ Vector((math.cos(az), math.sin(az), 0.10))).normalized()

    for sign, side, end_az_deg in ((1.0, "L", -16.0), (-1.0, "R", -164.0)):
        # Stepped circular machined pivot drum seated cleanly on side shell
        drum_x0 = sign * 0.102
        drum_pts = [
            Vector((drum_x0, pivot_y, pivot_z)),
            Vector((drum_x0 + sign * 0.009, pivot_y, pivot_z)),
            Vector((drum_x0 + sign * 0.014, pivot_y, pivot_z)),
            Vector((drum_x0 + sign * 0.018, pivot_y, pivot_z)),
        ]
        drum_nrms = [Vector((0.0, 0.0, 1.0))] * 4
        def _circ_prof(r, n=8):
            return [(math.cos(2.0 * math.pi * k / n) * r, math.sin(2.0 * math.pi * k / n) * r) for k in range(n)]
        drum_profs = [_circ_prof(0.017, 8), _circ_prof(0.016, 8), _circ_prof(0.010, 8), _circ_prof(0.0055, 8)]
        parts.append(_make_profile_sweep(f"RiotHelmet_PivotDrum_{side}", drum_pts, drum_nrms, drum_profs, mat=mats["riot_hardware"]))

        # Hinge arm connecting pivot drum EXACTLY to the swung-up visor side edge (zero floating horns!)
        vis_anchor_mid, _ = _visor_surface_pt(end_az_deg, 0.42)
        vis_anchor_top, _ = _visor_surface_pt(end_az_deg, 0.85)
        arm_world = [
            Vector((sign * 0.114, pivot_y, pivot_z)),
            Vector((sign * 0.120, pivot_y - 0.014, pivot_z + 0.018)).lerp(vis_anchor_mid, 0.48),
            vis_anchor_mid + Vector((sign * 0.002, 0.0, 0.0)),
            vis_anchor_top + Vector((sign * 0.001, 0.0, 0.0)),
        ]
        arm_nrms = [Vector((sign, 0.0, 0.0))] * len(arm_world)
        arm_profs = [_pillow_profile(0.0085, 0.0028, segs=4)] * len(arm_world)
        parts.append(_make_profile_sweep(f"RiotHelmet_VisorArm_{side}", arm_world, arm_nrms, arm_profs, mat=mats["riot_hardware"]))

    # 8) Curved Smoked Polycarbonate Riot Visor swung UP ~24 deg + molded crack/fracture grooves!
    nu_v = 13
    nv_v = 5
    bm_v = bmesh.new()
    fg_v, bg_v = [], []
    imp_u, imp_v = -0.28, 0.42
    for iv in range(nv_v):
        vn = iv / float(nv_v - 1)
        row_f, row_b = [], []
        for iu in range(nu_v):
            az_deg = -164.0 + (148.0 * (iu / float(nu_v - 1)))
            un = iu / float(nu_v - 1) * 2.0 - 1.0
            p_base, out_n = _visor_surface_pt(az_deg, vn)

            du = un - imp_u
            dv = vn - imp_v
            d_imp = math.sqrt(du * du + dv * dv)
            ang_imp = math.atan2(dv, du)
            crack_groove = 0.0
            for ray_a in (0.35, -0.78, 2.25, -2.10):
                da = abs(math.atan2(math.sin(ang_imp - ray_a), math.cos(ang_imp - ray_a)))
                w_ray = 0.095 + 0.025 * math.sin(d_imp * 14.0)
                if d_imp < 0.72 and da < w_ray:
                    crack_groove -= 0.0028 * (1.0 - da / w_ray) * (1.0 - d_imp / 0.72)
            if 0.03 < d_imp < 0.18:
                crack_groove += 0.0018 * math.sin(((d_imp - 0.03) / 0.15) * math.pi)

            half_t = 0.0026
            row_f.append(bm_v.verts.new(p_base + out_n * (half_t + crack_groove)))
            row_b.append(bm_v.verts.new(p_base - out_n * half_t))
        fg_v.append(row_f)
        bg_v.append(row_b)

    for iv in range(nv_v - 1):
        for iu in range(nu_v - 1):
            bm_v.faces.new((fg_v[iv][iu], fg_v[iv][iu + 1], fg_v[iv + 1][iu + 1], fg_v[iv + 1][iu]))
            bm_v.faces.new((bg_v[iv][iu + 1], bg_v[iv][iu], bg_v[iv + 1][iu], bg_v[iv + 1][iu + 1]))
    for iu in range(nu_v - 1):
        bm_v.faces.new((fg_v[0][iu + 1], fg_v[0][iu], bg_v[0][iu], bg_v[0][iu + 1]))
        bm_v.faces.new((fg_v[-1][iu], fg_v[-1][iu + 1], bg_v[-1][iu + 1], bg_v[-1][iu]))
    for iv in range(nv_v - 1):
        bm_v.faces.new((fg_v[iv][0], fg_v[iv + 1][0], bg_v[iv + 1][0], bg_v[iv][0]))
        bm_v.faces.new((fg_v[iv + 1][-1], fg_v[iv][-1], bg_v[iv][-1], bg_v[iv + 1][-1]))
    bmesh.ops.recalc_face_normals(bm_v, faces=bm_v.faces)
    m_vis = bpy.data.meshes.new("RiotHelmet_Visor_Mesh")
    bm_v.to_mesh(m_vis)
    bm_v.free()
    visor_obj = bpy.data.objects.new("RiotHelmet_Visor", m_vis)
    bpy.context.collection.objects.link(visor_obj)
    _set_smooth(visor_obj, True)
    _assign_mat(visor_obj, mats["riot_visor"])
    parts.append(visor_obj)

    # Fine branching crack-highlight relief seams inside GearZone_RiotVisor (catch specular glints!)
    for c_idx, (az0, v0, az1, v1, az2, v2) in enumerate((
        (-112.0, 0.42, -98.0, 0.64, -84.0, 0.88),
        (-112.0, 0.42, -128.0, 0.28, -142.0, 0.14),
    )):
        cp = [_visor_surface_pt(a, v)[0] + _visor_surface_pt(a, v)[1] * 0.0028 for a, v in ((az0, v0), (az1, v1), (az2, v2))]
        parts.append(_make_tube_wire(f"RiotHelmet_VisorCrack_{c_idx}", cp, wire_r=0.0009, segs=3, mat=mats["riot_visor"]))

    # Top curved rain-gutter visor frame rail (GearZone_RiotHardware)
    rail_pts, rail_nrms = [], []
    for iu in range(11):
        az_deg = -164.0 + (148.0 * (iu / 10.0))
        p_w, n_w = _visor_surface_pt(az_deg, 1.0)
        rail_pts.append(p_w)
        rail_nrms.append(n_w)
    parts.append(_make_profile_sweep(
        "RiotHelmet_VisorRail", rail_pts, rail_nrms,
        [_pillow_profile(0.0062, 0.0040, segs=4)] * len(rail_pts), mat=mats["riot_hardware"],
    ))

    helmet = _join_objs(parts, "ZSE_Gear_RiotHelmet")
    _smart_unwrap(helmet, angle_deg=66.0, margin=0.018)
    _set_smooth(helmet, True)
    return helmet


# ---------------------------------------------------------------------------
# Asset 7: ZSE_Gear_RiotVest (Ballistic Police Vest + Deltoid Pads + Pouches)
# ---------------------------------------------------------------------------

def _make_riot_armor_bag(name, width=0.310, height=0.390, thick=0.036, is_back=False, torso_curve_r=0.27, mats=None):
    """
    Contoured heavy riot-police ballistic armor bag w/ molded horizontal ballistic ribs,
    shoulder cut slope, waist curve, and stitched perimeter edge binding piping.
    """
    sign_y = 1.0 if is_back else -1.0
    nu = 8
    nv = 6
    bm = bmesh.new()
    fg, bg = [], []
    hw_max = width * 0.5

    for iv in range(nv + 1):
        vn = iv / float(nv)
        # Broader shooter-cut ballistic envelope tailored for riot protection
        hw = _sapi_half_width(vn, hw_max)
        if vn < 0.25:
            hw *= 1.04
        row_f, row_b = [], []
        for iu in range(nu + 1):
            un = (iu / float(nu)) * 2.0 - 1.0
            x = un * hw
            neck_scoop = -0.026 * math.exp(-(un / 0.42) ** 2) * (max(0.0, (vn - 0.70) / 0.30) ** 1.35)
            z = (vn - 0.5) * height + neck_scoop
            curve_y = sign_y * (-(x * x) / (2.0 * torso_curve_r))
            lean_y = sign_y * (-0.016 * (vn ** 2.1) if not is_back else -0.010 * ((vn - 0.5) ** 2))
            edge_dist = min(1.0 - abs(un), vn, 1.0 - vn)
            edge_puff = math.sin(min(1.0, edge_dist / 0.24) * math.pi * 0.5)
            # Molded horizontal ballistic stitched ribs (5 crisp armor baffle channels!)
            rib_wave = 0.0042 * abs(math.sin(vn * math.pi * 5.0)) * (0.25 + 0.75 * edge_puff)
            spine_ch = -0.005 * math.exp(-(un / 0.16) ** 2) if is_back else -0.002 * math.exp(-(un / 0.18) ** 2)
            base_y = sign_y * (0.118 + (0.005 if is_back else 0.0)) + curve_y + lean_y
            row_f.append(bm.verts.new(Vector((x, base_y + sign_y * (thick * (0.20 + 0.80 * edge_puff) + rib_wave + spine_ch), z))))
            row_b.append(bm.verts.new(Vector((x, base_y + sign_y * (thick * 0.05 * (1.0 - edge_puff)), z))))
        fg.append(row_f)
        bg.append(row_b)

    for iv in range(nv):
        for iu in range(nu):
            if not is_back:
                bm.faces.new((fg[iv][iu], fg[iv + 1][iu], fg[iv + 1][iu + 1], fg[iv][iu + 1]))
                bm.faces.new((bg[iv][iu], bg[iv][iu + 1], bg[iv + 1][iu + 1], bg[iv + 1][iu]))
            else:
                bm.faces.new((fg[iv][iu], fg[iv][iu + 1], fg[iv + 1][iu + 1], fg[iv + 1][iu]))
                bm.faces.new((bg[iv][iu], bg[iv + 1][iu], bg[iv + 1][iu + 1], bg[iv][iu + 1]))
    for iu in range(nu):
        bm.faces.new((fg[0][iu], fg[0][iu + 1], bg[0][iu + 1], bg[0][iu]))
        bm.faces.new((fg[nv][iu + 1], fg[nv][iu], bg[nv][iu], bg[nv][iu + 1]))
    for iv in range(nv):
        bm.faces.new((fg[iv + 1][0], fg[iv][0], bg[iv][0], bg[iv + 1][0]))
        bm.faces.new((fg[iv][nu], fg[iv + 1][nu], bg[iv + 1][nu], bg[iv][nu]))

    perim = []
    for iu in range(0, nu, 2):
        perim.append(((fg[0][iu].co + bg[0][iu].co) * 0.5).copy())
    for iv in range(0, nv, 2):
        perim.append(((fg[iv][nu].co + bg[iv][nu].co) * 0.5).copy())
    for iu in range(nu, 0, -2):
        perim.append(((fg[nv][iu].co + bg[nv][iu].co) * 0.5).copy())
    for iv in range(nv, 0, -2):
        perim.append(((fg[iv][0].co + bg[iv][0].co) * 0.5).copy())

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    m = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(m)
    bm.free()
    bag = bpy.data.objects.new(name, m)
    bpy.context.collection.objects.link(bag)
    _set_smooth(bag, True)
    _assign_mat(bag, mats["riot_vest_body"])
    piping = _make_tube_wire(name + "_Piping", perim, wire_r=0.0056, segs=4, closed_loop=True, mat=mats["riot_webbing"])
    return [bag, piping]


def _make_rounded_flap_pouch(name, width, height, depth, xform, body_mat, flap_mat, hw_mat):
    """Organic rounded tactical pouch with plump pillow body, curved overlapping flap & domed snap button (ZERO boxes!)."""
    parts = []
    hw = width * 0.5
    hd = depth * 0.5
    pts = [
        Vector((0.0,  0.002, -height * 0.50)),
        Vector((0.0, -hd * 0.85, -height * 0.42)),
        Vector((0.0, -hd, 0.0)),
        Vector((0.0, -hd * 0.90, height * 0.46)),
    ]
    nrms = [Vector((0.0, -1.0, 0.0))] * 4
    profs = [
        _pillow_profile(hw * 0.82, hd * 0.55, segs=8),
        _pillow_profile(hw * 0.98, hd * 0.92, segs=8),
        _pillow_profile(hw,        hd,        segs=8),
        _pillow_profile(hw * 0.95, hd * 0.84, segs=8),
    ]
    parts.append(_make_profile_sweep(name + "_Body", pts, nrms, profs, mat=body_mat, xform=xform))

    # Curved overlapping top flap folding down across front face
    f_pts = [
        Vector((0.0,  0.002, height * 0.36)),
        Vector((0.0, -hd * 1.15, height * 0.52)),
        Vector((0.0, -hd * 1.98, height * 0.24)),
        Vector((0.0, -hd * 1.94, -height * 0.08)),
    ]
    f_nrms = [Vector((0.0, -0.3, 0.95)).normalized(), Vector((0.0, -0.7, 0.7)).normalized(), Vector((0.0, -1.0, 0.0)), Vector((0.0, -1.0, 0.0))]
    f_profs = [
        _pillow_profile(hw * 0.92, 0.0030, segs=6),
        _pillow_profile(hw * 1.02, 0.0036, segs=6),
        _pillow_profile(hw * 1.02, 0.0036, segs=6),
        _pillow_profile(hw * 0.88, 0.0030, segs=6),
    ]
    parts.append(_make_profile_sweep(name + "_Flap", f_pts, f_nrms, f_profs, mat=flap_mat, xform=xform))

    # Domed metal snap button seated flush on flap tip
    s_pts = [Vector((0.0, -hd * 1.96, -height * 0.01)), Vector((0.0, -hd * 2.12, -height * 0.01))]
    s_nrms = [Vector((0.0, 0.0, 1.0)), Vector((0.0, 0.0, 1.0))]
    s_profs = [
        [(math.cos(2.0 * math.pi * k / 6) * 0.0052, math.sin(2.0 * math.pi * k / 6) * 0.0052) for k in range(6)],
        [(math.cos(2.0 * math.pi * k / 6) * 0.0036, math.sin(2.0 * math.pi * k / 6) * 0.0036) for k in range(6)],
    ]
    parts.append(_make_profile_sweep(name + "_Snap", s_pts, s_nrms, s_profs, mat=hw_mat, xform=xform))
    return parts


def _riot_bag_outer_y(x, z, width, height, thick, is_back, torso_curve_r=0.27):
    """Exact analytic outer surface Y coordinate matching _make_riot_armor_bag (0% clipping!)."""
    sign_y = 1.0 if is_back else -1.0
    vn = max(0.0, min(1.0, z / height + 0.5))
    hw = _sapi_half_width(vn, width * 0.5)
    if vn < 0.25:
        hw *= 1.04
    un = max(-1.0, min(1.0, x / max(1e-4, hw)))
    curve_y = sign_y * (-(x * x) / (2.0 * torso_curve_r))
    lean_y = sign_y * (-0.016 * (vn ** 2.1) if not is_back else -0.010 * ((vn - 0.5) ** 2))
    edge_dist = min(1.0 - abs(un), vn, 1.0 - vn)
    edge_puff = math.sin(min(1.0, edge_dist / 0.24) * math.pi * 0.5)
    rib_wave = 0.0042 * abs(math.sin(vn * math.pi * 5.0)) * (0.25 + 0.75 * edge_puff)
    spine_ch = -0.005 * math.exp(-(un / 0.16) ** 2) if is_back else -0.002 * math.exp(-(un / 0.18) ** 2)
    base_y = sign_y * (0.118 + (0.005 if is_back else 0.0)) + curve_y + lean_y
    return base_y + sign_y * (thick * (0.20 + 0.80 * edge_puff) + rib_wave + spine_ch)


def build_riot_vest_asset(mats):
    """
    Builds ZSE_Gear_RiotVest (~2,280 tris, strictly box-free, front = -Y, back = +Y):
      - Anatomically curved shooter-cut front & back ballistic bags w/ horizontal ribs & piping
      - Contoured ballistic collar/throat guard
      - Contoured deltoid shoulder pads w/ keeper loops & faded police trim stripes
      - Curved side cummerbund armor flaps w/ retention buckles
      - Curved MOLLE webbing rows (3 front + 3 back) flush against exact bag surfaces
      - 3 sculpted rounded tactical pouches (radio, mag, utility w/ curved flaps & snaps)
      - Shoulder PTT radio clip w/ short stub antenna & mic cable
    """
    torso_curve_r = 0.27
    fw, fh, ft = 0.315, 0.395, 0.036
    bw, bh, bt = 0.320, 0.405, 0.034
    parts = []

    # 1) Front & Back riot ballistic armor bags + edge piping
    parts.extend(_make_riot_armor_bag("RV_FrontBag", width=fw, height=fh, thick=ft, is_back=False, torso_curve_r=torso_curve_r, mats=mats))
    parts.extend(_make_riot_armor_bag("RV_BackBag", width=bw, height=bh, thick=bt, is_back=True, torso_curve_r=torso_curve_r, mats=mats))

    # 2) Contoured ballistic collar / throat guard wrapping neck base
    col_pts, col_nrms = [], []
    for i in range(11):
        az = math.radians(-30.0 + (240.0 * i / 10.0))
        cx_c = math.cos(az) * 0.118
        cy_c = math.sin(az) * 0.106 + 0.008
        cz_c = 0.205 + 0.016 * math.sin(az)
        col_pts.append(Vector((cx_c, cy_c, cz_c)))
        col_nrms.append(Vector((math.cos(az), math.sin(az), 0.15)).normalized())
    col_profs = [_pillow_profile(0.034, 0.011, segs=6)] * len(col_pts)
    parts.append(_make_profile_sweep("RV_CollarGuard", col_pts, col_nrms, col_profs, mat=mats["riot_vest_body"]))

    bib_pts = [Vector((-0.056, -0.104, 0.188)), Vector((0.0, -0.122, 0.182)), Vector((0.056, -0.104, 0.188))]
    bib_nrms = [Vector((0.0, -0.94, 0.34)).normalized()] * 3
    bib_profs = [_pillow_profile(0.022, 0.009, segs=5)] * 3
    parts.append(_make_profile_sweep("RV_ThroatBib", bib_pts, bib_nrms, bib_profs, mat=mats["riot_vest_body"]))

    # 3) Shoulder bridges + flared deltoid armor pads + keeper loops + police trim stripes
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        sh_pts = _eval_catmull_rom([
            Vector((sign * 0.104,  0.112, 0.168)),
            Vector((sign * 0.124,  0.068, 0.228)),
            Vector((sign * 0.132,  0.000, 0.252)),
            Vector((sign * 0.124, -0.066, 0.228)),
            Vector((sign * 0.104, -0.110, 0.168)),
        ], samples_per_seg=1)
        sh_nrms = [
            Vector((sign * 0.25, 0.85, 0.45)).normalized(),
            Vector((sign * 0.28, 0.45, 0.85)).normalized(),
            Vector((sign * 0.32, 0.00, 0.94)).normalized(),
            Vector((sign * 0.28, -0.45, 0.85)).normalized(),
            Vector((sign * 0.25, -0.85, 0.45)).normalized(),
        ]
        sh_profs = [_pillow_profile(0.038 + 0.006 * math.sin((i / 4.0) * math.pi), 0.012, segs=6) for i in range(len(sh_pts))]
        parts.append(_make_profile_sweep(f"RV_Shoulder_{side}", sh_pts, sh_nrms, sh_profs, mat=mats["riot_vest_body"]))

        dl_pts = [
            Vector((sign * 0.156, 0.000, 0.224)),
            Vector((sign * 0.194, -0.004, 0.172)),
            Vector((sign * 0.214, -0.008, 0.112)),
            Vector((sign * 0.216, -0.008, 0.062)),
        ]
        dl_nrms = [Vector((sign * 0.82, -0.08, 0.56)).normalized(), Vector((sign * 0.96, -0.06, 0.26)).normalized(), Vector((sign, -0.04, 0.05)).normalized(), Vector((sign, -0.04, -0.05)).normalized()]
        dl_profs = [
            _pillow_profile(0.046, 0.009, segs=6),
            _pillow_profile(0.064, 0.012, segs=6),
            _pillow_profile(0.068, 0.012, segs=6),
            _pillow_profile(0.058, 0.009, segs=6),
        ]
        parts.append(_make_profile_sweep(f"RV_DeltoidPad_{side}", dl_pts, dl_nrms, dl_profs, mat=mats["riot_vest_body"]))

        # Police reflective trim stripe seated cleanly proud (+0.0135m outward) on deltoid armor pad!
        st_d_pts = [
            Vector((sign * 0.228, -0.066, 0.110)),
            Vector((sign * 0.230, -0.036, 0.110)),
            Vector((sign * 0.231, -0.008, 0.110)),
            Vector((sign * 0.230,  0.020, 0.110)),
            Vector((sign * 0.228,  0.050, 0.110)),
        ]
        st_d_nrms = [Vector((sign, 0.0, 0.0))] * 5
        parts.append(_make_profile_sweep(
            f"RV_DeltoidStripe_{side}", st_d_pts, st_d_nrms,
            [_pillow_profile(0.011, 0.0020, segs=4)] * 5, mat=mats["riot_stripe"],
        ))

        kp_pts = [
            Vector((sign * 0.100, -0.032, 0.244)),
            Vector((sign * 0.130, -0.032, 0.260)),
            Vector((sign * 0.160, -0.032, 0.242)),
        ]
        parts.append(_make_tube_wire(f"RV_Keeper_{side}", kp_pts, wire_r=0.0024, segs=4, mat=mats["riot_webbing"]))

    # Faded reflective police trim stripes seated strictly FLUSH (+2.5mm proud!) on front & back armor bags
    for is_back, z_st, half_w_st, tag in ((False, 0.088, 0.112, "Front"), (True, 0.098, 0.116, "Back")):
        sign_y = 1.0 if is_back else -1.0
        pts_s, nrms_s = [], []
        for i in range(7):
            un = (i / 6.0) * 2.0 - 1.0
            x = un * half_w_st
            y_surf = _riot_bag_outer_y(x, z_st, bw if is_back else fw, bh if is_back else fh, bt if is_back else ft, is_back, torso_curve_r)
            pts_s.append(Vector((x, y_surf + sign_y * 0.0028, z_st)))
            nrms_s.append(Vector((x / torso_curve_r, sign_y, 0.0)).normalized())
        parts.append(_make_profile_sweep(
            f"RV_PoliceStripe_{tag}", pts_s, nrms_s,
            [_pillow_profile(0.0135, 0.0024, segs=4)] * len(pts_s), mat=mats["riot_stripe"],
        ))

    # 4) Curved side cummerbund armor flaps + retention buckles
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        cb_pts = [
            Vector((sign * 0.138,  0.105, -0.072)),
            Vector((sign * 0.184,  0.056, -0.072)),
            Vector((sign * 0.194,  0.000, -0.072)),
            Vector((sign * 0.184, -0.058, -0.072)),
            Vector((sign * 0.138, -0.106, -0.072)),
        ]
        cb_nrms = [Vector((sign, 0.0, 0.0))] * 5
        cb_profs = [_pillow_profile(0.068, 0.0085, segs=6)] * 5
        parts.append(_make_profile_sweep(f"RV_Cummerbund_{side}", cb_pts, cb_nrms, cb_profs, mat=mats["riot_vest_body"]))

        bk_xf = Matrix.Translation(Vector((sign * 0.168, -0.096, -0.072))) @ Euler((0.0, 0.0, math.radians(-sign * 52.0)), "XYZ").to_matrix().to_4x4()
        bk_pts = [Vector((-0.020, 0.0, 0.0)), Vector((0.0, 0.0018, 0.0)), Vector((0.020, 0.0, 0.0))]
        bk_profs = [_pillow_profile(0.017, 0.0046, segs=6), _pillow_profile(0.020, 0.0052, segs=6), _pillow_profile(0.017, 0.0046, segs=6)]
        parts.append(_make_profile_sweep(f"RV_CumbBuckle_{side}", bk_pts, [Vector((0.0, 1.0, 0.0))] * 3, bk_profs, mat=mats["riot_hardware"], xform=bk_xf))

    # 5) Curved MOLLE webbing rows seated strictly proud (+2.6mm) on exact armor bag surfaces!
    def _riot_molle(mname, z_val, width_x, is_back):
        sign_y = 1.0 if is_back else -1.0
        pts_m, nrms_m = [], []
        for i in range(6):
            un = (i / 5.0) * 2.0 - 1.0
            x = un * width_x * 0.5
            y_surf = _riot_bag_outer_y(x, z_val, bw if is_back else fw, bh if is_back else fh, bt if is_back else ft, is_back, torso_curve_r)
            pts_m.append(Vector((x, y_surf + sign_y * 0.0026, z_val)))
            nrms_m.append(Vector((x / torso_curve_r, sign_y, 0.0)).normalized())
        return _make_profile_sweep(mname, pts_m, nrms_m, [_pillow_profile(0.0110, 0.0024, segs=4)] * len(pts_m), mat=mats["riot_webbing"])

    for idx, z_v in enumerate((-0.118, -0.068, -0.018)):
        parts.append(_riot_molle(f"RV_FrontMolle_{idx}", z_v, 0.258, False))
    for idx, z_v in enumerate((-0.115, -0.048, 0.022)):
        parts.append(_riot_molle(f"RV_BackMolle_{idx}", z_v, 0.258, True))

    # 6) 3 Sculpted Rounded Tactical Pouches seated cleanly outside exact front bag surface!
    pouch_specs = (
        ("RV_Pouch_Radio",   0.098, -0.056, 0.058, 0.116, 0.036, mats["riot_vest_body"], mats["riot_webbing"]),
        ("RV_Pouch_Mag",    -0.004, -0.068, 0.078, 0.122, 0.034, mats["riot_webbing"],   mats["riot_vest_body"]),
        ("RV_Pouch_Utility",-0.098, -0.066, 0.072, 0.106, 0.042, mats["riot_vest_body"], mats["riot_webbing"]),
    )
    for pname, xc, zc, pw, ph, pd, bmat, fmat in pouch_specs:
        y_surf = _riot_bag_outer_y(xc, zc, fw, fh, ft, False, torso_curve_r) - 0.002
        yaw = math.atan2(xc, torso_curve_r)
        pxf = Matrix.Translation(Vector((xc, y_surf, zc))) @ Euler((0.0, 0.0, -yaw), "XYZ").to_matrix().to_4x4()
        parts.extend(_make_rounded_flap_pouch(pname, pw, ph, pd, pxf, bmat, fmat, mats["riot_hardware"]))

    # 7) Small shoulder radio PTT clip + short stub antenna + curved mic cord
    ptt_y = _riot_bag_outer_y(0.094, 0.128, fw, fh, ft, False, torso_curve_r) - 0.004
    rad_xf = Matrix.Translation(Vector((0.094, ptt_y, 0.128))) @ Euler((math.radians(-14.0), math.radians(10.0), math.radians(-18.0)), "XYZ").to_matrix().to_4x4()
    ptt_pts = [Vector((0.0, 0.0, -0.022)), Vector((0.0, -0.008, -0.010)), Vector((0.0, -0.009, 0.016)), Vector((0.0, -0.004, 0.026))]
    ptt_profs = [_pillow_profile(0.016, 0.008, segs=6), _pillow_profile(0.019, 0.010, segs=6), _pillow_profile(0.019, 0.010, segs=6), _pillow_profile(0.015, 0.008, segs=6)]
    parts.append(_make_profile_sweep("RV_RadioPTT", ptt_pts, [Vector((0.0, -1.0, 0.0))] * 4, ptt_profs, mat=mats["metal_dark"], xform=rad_xf))

    ant_y = _riot_bag_outer_y(0.098, 0.002, fw, fh, ft, False, torso_curve_r) - 0.016
    ant_pts = [
        Vector((0.098, ant_y, 0.002)),
        Vector((0.099, ant_y, 0.045)),
        Vector((0.100, ant_y + 0.002, 0.092)),
    ]
    ant_profs = [
        [(math.cos(2.0 * math.pi * k / 5) * 0.0046, math.sin(2.0 * math.pi * k / 5) * 0.0046) for k in range(5)],
        [(math.cos(2.0 * math.pi * k / 5) * 0.0038, math.sin(2.0 * math.pi * k / 5) * 0.0038) for k in range(5)],
        [(math.cos(2.0 * math.pi * k / 5) * 0.0030, math.sin(2.0 * math.pi * k / 5) * 0.0030) for k in range(5)],
    ]
    parts.append(_make_profile_sweep("RV_StubAntenna", ant_pts, [Vector((0.0, -1.0, 0.0))] * 3, ant_profs, mat=mats["metal_dark"]))

    cord_pts = [
        Vector((0.096, ptt_y - 0.008, 0.110)),
        Vector((0.112, ptt_y - 0.022, 0.072)),
        Vector((0.112, ant_y - 0.006, 0.032)),
        Vector((0.104, ant_y, 0.004)),
    ]
    parts.append(_make_tube_wire("RV_RadioCord", cord_pts, wire_r=0.0026, segs=4, mat=mats["riot_webbing"]))

    vest = _join_objs(parts, "ZSE_Gear_RiotVest")
    _smart_unwrap(vest, angle_deg=66.0, margin=0.016)
    _set_smooth(vest, True)
    return vest


# ---------------------------------------------------------------------------
# Asset 8: ZSE_Gear_WorkHarness (Heavy Industrial High-Vis Harness for Bruiser)
# ---------------------------------------------------------------------------

def _make_lean_d_ring(name, inner_w=0.028, inner_h=0.024, wire_r=0.0026, mat=None, xform=None):
    """Low-poly sculpted tubular brass D-ring (~56 tris, crisp smooth arch, zero boxiness)."""
    hw = inner_w * 0.5 + wire_r
    pts = [Vector((-hw, 0.0, -inner_h * 0.30)), Vector((hw, 0.0, -inner_h * 0.30))]
    for k in range(5):
        a = math.pi * (k / 4.0)
        pts.append(Vector((math.cos(a) * hw, 0.0, math.sin(a) * (inner_h * 0.90) - inner_h * 0.12)))
    return _make_tube_wire(name, pts, wire_r=wire_r, segs=4, closed_loop=True, mat=mat, xform=xform)


def _make_lean_triglide(name, width=0.038, height=0.024, wire_r=0.0024, mat=None, xform=None):
    """Low-poly sculpted 3-bar brass webbing adjuster (~48 tris)."""
    hw, hh = width * 0.5, height * 0.5
    pts = [Vector((-hw, 0.0, -hh)), Vector((hw, 0.0, -hh)), Vector((hw, 0.0, hh)), Vector((-hw, 0.0, hh))]
    p1 = _make_tube_wire(name + "_F", pts, wire_r=wire_r, segs=4, closed_loop=True, mat=mat, xform=xform)
    p2 = _make_tube_wire(name + "_M", [Vector((-hw * 0.95, 0.001, 0.0)), Vector((hw * 0.95, 0.001, 0.0))], wire_r=wire_r * 0.9, segs=4, mat=mat, xform=xform)
    return _join_objs([p1, p2], name)


def _build_work_harness_from_guides(name, side_guides, xback_spec, mats):
    """
    Constructs the lean hero-grade industrial WorkHarness (~1,020 tris, zero boxes):
      side_guides: [(sign, side, pts, nrms, widths, thicks), ...] (len(pts) >= 12)
      xback_spec:  dict with 'lr_pts', 'rl_pts', 'pad_pts', 'pad_nrms', 'back_dr_pos', 'back_dr_nrm'
    """
    parts = []
    sternum_pts = {}

    for sign, side, pts, nrms, widths, thicks in side_guides:
        n_pts = len(pts)
        profs = [_pillow_profile(widths[i], thicks[i], segs=6) for i in range(n_pts)]
        parts.append(_make_profile_sweep(f"WH_Strap_{side}", pts, nrms, profs, mat=mats["hivis_strap"]))

        # Flush scuffed silver reflective tape bands wrapping directly over strap surface
        b_back = (max(1, int(n_pts * 0.20)), min(n_pts - 2, int(n_pts * 0.36)))
        b_fu = (max(1, int(n_pts * 0.56)), min(n_pts - 2, int(n_pts * 0.72)))
        b_fl = (max(1, int(n_pts * 0.76)), min(n_pts - 1, int(n_pts * 0.92)))
        for b_tag, (i0, i1) in (("Back", b_back), ("FrontUpper", b_fu), ("FrontLower", b_fl)):
            if i1 <= i0:
                continue
            b_pts = [pts[k] + nrms[k] * (thicks[k] + 0.0014) for k in range(i0, i1 + 1)]
            b_nrms = [nrms[k] for k in range(i0, i1 + 1)]
            b_profs = [_pillow_profile(widths[k] * 0.88, 0.0016, segs=4) for k in range(i0, i1 + 1)]
            parts.append(_make_profile_sweep(f"WH_Reflective_{side}_{b_tag}", b_pts, b_nrms, b_profs, mat=mats["hivis_reflective"]))

        # Chest brass D-ring aligned tightly to exact strap tangent frame
        dr_i = min(n_pts - 2, max(2, int(n_pts * 0.65)))
        dr_t = (pts[dr_i + 1] - pts[dr_i - 1]).normalized()
        dr_n = (nrms[dr_i] - dr_t * nrms[dr_i].dot(dr_t)).normalized()
        dr_b = dr_t.cross(dr_n).normalized()
        dr_c = pts[dr_i] + dr_n * (thicks[dr_i] + 0.0046)
        dr_xf = Matrix((
            (dr_b.x, dr_n.x, -dr_t.x, dr_c.x),
            (dr_b.y, dr_n.y, -dr_t.y, dr_c.y),
            (dr_b.z, dr_n.z, -dr_t.z, dr_c.z),
            (0.0,    0.0,    0.0,     1.0),
        ))
        parts.append(_make_lean_d_ring(f"WH_DRing_{side}", inner_w=0.028, inner_h=0.022, wire_r=0.0026, mat=mats["metal_brass"], xform=dr_xf))

        # Lower front brass tri-glide adjuster aligned flush to strap face
        tg_i = min(n_pts - 2, max(3, int(n_pts * 0.86)))
        tg_t = (pts[tg_i + 1] - pts[tg_i - 1]).normalized()
        tg_n = (nrms[tg_i] - tg_t * nrms[tg_i].dot(tg_t)).normalized()
        tg_b = tg_t.cross(tg_n).normalized()
        tg_c = pts[tg_i] + tg_n * (thicks[tg_i] + 0.0030)
        tg_xf = Matrix((
            (tg_b.x, tg_n.x, -tg_t.x, tg_c.x),
            (tg_b.y, tg_n.y, -tg_t.y, tg_c.y),
            (tg_b.z, tg_n.z, -tg_t.z, tg_c.z),
            (0.0,    0.0,    0.0,     1.0),
        ))
        parts.append(_make_lean_triglide(f"WH_TriGlide_{side}", width=0.044, height=0.024, wire_r=0.0024, mat=mats["metal_brass"], xform=tg_xf))

        st_i = min(n_pts - 2, max(2, int(n_pts * 0.74)))
        sternum_pts[side] = (pts[st_i] + nrms[st_i] * (thicks[st_i] + 0.0022), nrms[st_i])

    # X-back cross straps anchored directly onto back surface
    for x_tag, x_pts, x_nrms in (
        ("LR", xback_spec["lr_pts"], xback_spec["lr_nrms"]),
        ("RL", xback_spec["rl_pts"], xback_spec["rl_nrms"]),
    ):
        parts.append(_make_profile_sweep(
            f"WH_XStrap_{x_tag}", x_pts, x_nrms,
            [_pillow_profile(0.024, 0.0044, segs=4)] * len(x_pts), mat=mats["hivis_strap"],
        ))

    # Sculpted leather X-back junction pad centered behind shoulder blades
    pad_pts = xback_spec["pad_pts"]
    pad_nrms = xback_spec["pad_nrms"]
    pad_profs = [
        _pillow_profile(0.042, 0.006, segs=6),
        _pillow_profile(0.068, 0.0082, segs=6),
        _pillow_profile(0.068, 0.0082, segs=6),
        _pillow_profile(0.042, 0.006, segs=6),
    ]
    parts.append(_make_profile_sweep("WH_BackLeatherPad", pad_pts, pad_nrms, pad_profs, mat=mats["pack_leather"]))

    # Rear safety lanyard brass D-ring seated flush on leather back pad
    bn = xback_spec["back_dr_nrm"].normalized()
    bt = Vector((0.0, 0.0, 1.0))
    bb = bt.cross(bn).normalized()
    bt = bn.cross(bb).normalized()
    bp = xback_spec["back_dr_pos"]
    back_dr_xf = Matrix((
        (bb.x, bn.x, bt.x, bp.x),
        (bb.y, bn.y, bt.y, bp.y),
        (bb.z, bn.z, bt.z, bp.z),
        (0.0,  0.0,  0.0,  1.0),
    ))
    parts.append(_make_lean_d_ring("WH_BackDRing", inner_w=0.036, inner_h=0.030, wire_r=0.0030, mat=mats["metal_brass"], xform=back_dr_xf))

    # Horizontal sternum chest strap bowed cleanly outward + compact 3-piece side-release buckle
    pl, nl = sternum_pts["L"]
    pr, nr = sternum_pts["R"]
    mid_n = (nl + nr).normalized()
    mid_c = xback_spec.get("sternum_mid", (pl + pr) * 0.5 + mid_n * 0.016)
    st_pts = [pr, pr.lerp(mid_c, 0.5) + mid_n * 0.005, mid_c, pl.lerp(mid_c, 0.5) + mid_n * 0.005, pl]
    parts.append(_make_profile_sweep("WH_SternumStrap", st_pts, [mid_n] * 5, [_pillow_profile(0.014, 0.0032, segs=4)] * 5, mat=mats["hivis_strap"]))

    st_tang = (pl - pr).normalized()
    st_up = st_tang.cross(mid_n).normalized()
    bk_xf = Matrix((
        (st_tang.x, mid_n.x, st_up.x, mid_c.x),
        (st_tang.y, mid_n.y, st_up.y, mid_c.y),
        (st_tang.z, mid_n.z, st_up.z, mid_c.z),
        (0.0,       0.0,     0.0,     1.0),
    ))
    bk_f = _make_profile_sweep(
        "WH_Buckle_F", [Vector((-0.026, 0.0, 0.0)), Vector((-0.001, 0.0018, 0.0))],
        [Vector((0.0, 1.0, 0.0))] * 2, [_pillow_profile(0.016, 0.0056, segs=6), _pillow_profile(0.018, 0.0062, segs=6)],
        mat=mats["metal_dark"], xform=bk_xf,
    )
    bk_m = _make_profile_sweep(
        "WH_Buckle_M", [Vector((0.002, 0.0014, 0.0)), Vector((0.026, 0.0, 0.0))],
        [Vector((0.0, 1.0, 0.0))] * 2, [_pillow_profile(0.013, 0.0048, segs=6), _pillow_profile(0.016, 0.0054, segs=6)],
        mat=mats["metal_dark"], xform=bk_xf,
    )
    parts.extend([bk_f, bk_m])

    harness = _join_objs(parts, name)
    _smart_unwrap(harness, angle_deg=66.0, margin=0.018)
    _set_smooth(harness, True)
    return harness


def build_work_harness_asset(mats):
    """
    Builds standalone ZSE_Gear_WorkHarness (~1,020 tris, strictly box-free, front = -Y, back = +Y).
    Anatomical trapezius-hugging contour matching heavy industrial torso proportions.
    """
    side_guides = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        ctrl = [
            Vector((sign * 0.132,  0.128, -0.195)),
            Vector((sign * 0.120,  0.146, -0.075)),
            Vector((sign * 0.104,  0.148,  0.048)),
            Vector((sign * 0.114,  0.112,  0.148)),
            Vector((sign * 0.122,  0.012,  0.206)),
            Vector((sign * 0.130, -0.095,  0.172)),
            Vector((sign * 0.136, -0.158,  0.078)),
            Vector((sign * 0.136, -0.168, -0.025)),
            Vector((sign * 0.132, -0.150, -0.125)),
            Vector((sign * 0.128, -0.128, -0.195)),
        ]
        norm_ctrl = [
            Vector((sign * 0.28,  0.96,  0.0)),
            Vector((sign * 0.22,  0.97,  0.02)),
            Vector((sign * 0.18,  0.96,  0.18)),
            Vector((sign * 0.20,  0.65,  0.72)),
            Vector((sign * 0.20,  0.04,  0.98)),
            Vector((sign * 0.18, -0.68,  0.70)),
            Vector((sign * 0.18, -0.96,  0.22)),
            Vector((sign * 0.18, -0.98,  0.00)),
            Vector((sign * 0.20, -0.97, -0.04)),
            Vector((sign * 0.22, -0.96, -0.08)),
        ]
        pts = _eval_catmull_rom(ctrl, samples_per_seg=2)
        n_pts = len(pts)
        n_c = len(norm_ctrl)
        nrms, widths, thicks = [], [], []
        for i in range(n_pts):
            u = i / float(n_pts - 1) * (n_c - 1)
            i0 = min(n_c - 1, int(u))
            i1 = min(n_c - 1, i0 + 1)
            nrms.append(norm_ctrl[i0].lerp(norm_ctrl[i1], u - i0).normalized())
            arch = math.sin((i / float(n_pts - 1)) * math.pi)
            widths.append(0.028 + 0.013 * arch)
            thicks.append(0.0052 + 0.0056 * arch)
        side_guides.append((sign, side, pts, nrms, widths, thicks))

    xback_spec = {
        "lr_pts": [Vector((0.106, 0.146, 0.088)), Vector((0.0, 0.160, 0.015)), Vector((-0.118, 0.144, -0.068))],
        "lr_nrms": [Vector((0.0, 1.0, 0.0))] * 3,
        "rl_pts": [Vector((-0.106, 0.146, 0.088)), Vector((0.0, 0.160, 0.015)), Vector((0.118, 0.144, -0.068))],
        "rl_nrms": [Vector((0.0, 1.0, 0.0))] * 3,
        "pad_pts": [Vector((0.0, 0.154, -0.048)), Vector((0.0, 0.162, 0.002)), Vector((0.0, 0.162, 0.052)), Vector((0.0, 0.154, 0.098))],
        "pad_nrms": [Vector((0.0, 1.0, 0.0))] * 4,
        "back_dr_pos": Vector((0.0, 0.174, 0.036)),
        "back_dr_nrm": Vector((0.0, 1.0, 0.0)),
    }
    return _build_work_harness_from_guides("ZSE_Gear_WorkHarness", side_guides, xback_spec, mats)


# ---------------------------------------------------------------------------
# Asset 9: ZSE_Gear_ToolBelt (Leather Utility Belt + Pouches + Claw Hammer)
# ---------------------------------------------------------------------------

def _make_riveted_leather_pouch(name, width, height, depth, xform, open_top, mats):
    """Sculpted rounded leather tool pouch w/ pocket welt lip or curved flap & domed brass rivets (ZERO boxes!)."""
    parts = []
    hw = width * 0.5
    hd = depth * 0.5
    pts = [
        Vector((0.0,  0.004, -height * 0.48)),
        Vector((0.0, -hd * 0.90, -height * 0.36)),
        Vector((0.0, -hd, 0.04 * height)),
        Vector((0.0, -hd * 0.88, height * 0.48)),
    ]
    nrms = [Vector((0.0, -1.0, 0.0))] * 4
    profs = [
        _pillow_profile(hw * 0.82, hd * 0.55, segs=8),
        _pillow_profile(hw * 0.98, hd * 0.94, segs=8),
        _pillow_profile(hw,        hd,        segs=8),
        _pillow_profile(hw * 0.96, hd * 0.86, segs=8),
    ]
    parts.append(_make_profile_sweep(name + "_Body", pts, nrms, profs, mat=mats["pack_leather"], xform=xform))

    if open_top:
        # Secondary stepped front tool slip pocket seated strictly proud of main pouch belly (0% V-crease clipping!)
        sub_pts = [
            Vector((0.0, -hd * 1.62, -height * 0.40)),
            Vector((0.0, -hd * 1.98, -height * 0.16)),
            Vector((0.0, -hd * 1.94, height * 0.10)),
        ]
        parts.append(_make_profile_sweep(
            name + "_FrontPocket", sub_pts, [Vector((0.0, -1.0, 0.0))] * 3,
            [_pillow_profile(hw * 0.72, hd * 0.30, segs=6), _pillow_profile(hw * 0.80, hd * 0.38, segs=6), _pillow_profile(hw * 0.78, hd * 0.34, segs=6)],
            mat=mats["pack_leather"], xform=xform,
        ))
        rivet_pts = [(-hw * 0.64, -hd * 2.28, height * 0.04), (hw * 0.64, -hd * 2.28, height * 0.04)]
    else:
        # Heavy curved leather closure flap clearing front belly cleanly (+3mm proud!)
        f_pts = [
            Vector((0.0,  0.002, height * 0.36)),
            Vector((0.0, -hd * 1.18, height * 0.56)),
            Vector((0.0, -hd * 2.10, height * 0.24)),
            Vector((0.0, -hd * 2.08, -height * 0.10)),
        ]
        f_nrms = [Vector((0.0, -0.3, 0.95)).normalized(), Vector((0.0, -0.7, 0.7)).normalized(), Vector((0.0, -1.0, 0.0)), Vector((0.0, -1.0, 0.0))]
        parts.append(_make_profile_sweep(
            name + "_Flap", f_pts, f_nrms,
            [_pillow_profile(hw * 0.94, 0.0038, segs=6), _pillow_profile(hw * 1.04, 0.0042, segs=6), _pillow_profile(hw * 1.04, 0.0042, segs=6), _pillow_profile(hw * 0.88, 0.0036, segs=6)],
            mat=mats["pack_leather"], xform=xform,
        ))
        rivet_pts = [(0.0, -hd * 2.14, -height * 0.02)]

    for idx, (rx_r, ry_r, rz_r) in enumerate(rivet_pts):
        rp0 = Vector((rx_r, ry_r + 0.001, rz_r))
        rp1 = Vector((rx_r, ry_r - 0.0045, rz_r))
        r_prof0 = [(math.cos(2.0 * math.pi * k / 5) * 0.0052, math.sin(2.0 * math.pi * k / 5) * 0.0052) for k in range(5)]
        r_prof1 = [(math.cos(2.0 * math.pi * k / 5) * 0.0034, math.sin(2.0 * math.pi * k / 5) * 0.0034) for k in range(5)]
        parts.append(_make_profile_sweep(name + f"_Rivet_{idx}", [rp0, rp1], [Vector((0.0, 0.0, 1.0))] * 2, [r_prof0, r_prof1], mat=mats["metal_brass"], xform=xform))
    return parts


def build_tool_belt_asset(mats):
    """
    Builds ZSE_Gear_ToolBelt (~1,240 tris, strictly box-free, front = -Y, back = +Y):
    Contoured for the massive 1.96m Bruiser waist (rx=0.198, ry=0.160):
      - Thick rounded leather utility belt strap (GearZone_PackLeather)
      - Chunky brass roller buckle (GearZone_MetalBrass) + leather keeper loops
      - 3 sculpted rounded riveted leather tool pouches (open & flap pockets — ZERO boxes!)
      - Curved steel hammer loop holding a realistic forged claw/machinist hammer
        (contoured hickory handle GearZone_ToolWood + steel head GearZone_MetalDark)
    """
    rx, ry = 0.198, 0.160
    parts = []

    # 1) Thick rounded elliptical leather belt strap w/ subtle front sag under tool weight
    n_belt = 20
    belt_pts = []
    belt_nrms = []
    belt_profs = []
    for i in range(n_belt):
        az = 2.0 * math.pi * i / n_belt
        ca, sa = math.cos(az), math.sin(az)
        sag = -0.012 * max(0.0, -sa)  # slight realistic heavy-belt forward dip
        belt_pts.append(Vector((ca * rx, sa * ry, sag)))
        belt_nrms.append(Vector((ca / rx, sa / ry, 0.0)).normalized())
        # Subtle wider lumbar comfort backing pad on rear (+Y)
        back_w = 1.0 + 0.24 * max(0.0, sa) ** 1.4
        belt_profs.append(_pillow_profile(0.032 * back_w, 0.0085 + 0.003 * max(0.0, sa), segs=8))
    parts.append(_make_profile_sweep("TB_BeltStrap", belt_pts, belt_nrms, belt_profs, closed_loop=True, mat=mats["pack_leather"]))

    # 2) Chunky lean front brass roller buckle (~92 tris!) + 2 leather keeper loops
    bk_xf = Matrix.Translation(Vector((0.0, -ry - 0.011, -0.012))) @ Euler((0.0, 0.0, math.radians(180.0)), "XYZ").to_matrix().to_4x4()
    b_pts_2d = _rounded_rect_loop(0.056, 0.068, corner_r=0.013, corner_segs=2)
    parts.append(_make_tube_wire("TB_BuckleFrame", [Vector((x, 0.0, z)) for x, z in b_pts_2d], wire_r=0.0048, segs=4, closed_loop=True, mat=mats["metal_brass"], xform=bk_xf))
    parts.append(_make_tube_wire("TB_BuckleBar", [Vector((-0.026, 0.0, 0.0)), Vector((0.026, 0.0, 0.0))], wire_r=0.0040, segs=4, mat=mats["metal_brass"], xform=bk_xf))
    parts.append(_make_tube_wire("TB_BuckleProng", [Vector((0.0, 0.001, 0.0)), Vector((0.0, 0.006, 0.032))], wire_r=0.0032, segs=4, mat=mats["metal_brass"], xform=bk_xf))

    for sign, side in ((1.0, "L"), (-1.0, "R")):
        az_k = math.radians(-90.0 + sign * 18.0)
        kc = Vector((math.cos(az_k) * (rx + 0.002), math.sin(az_k) * (ry + 0.002), -0.011))
        kn = Vector((math.cos(az_k) / rx, math.sin(az_k) / ry, 0.0)).normalized()
        kt = Vector((-kn.y, kn.x, 0.0)).normalized()
        kxf = Matrix((
            (kt.x, kn.x, 0.0, kc.x),
            (kt.y, kn.y, 0.0, kc.y),
            (0.0,  0.0,  1.0, kc.z),
            (0.0,  0.0,  0.0, 1.0),
        ))
        k_pts = [Vector((0.0, -0.004, -0.038)), Vector((0.0, 0.012, -0.028)), Vector((0.0, 0.014, 0.0)), Vector((0.0, 0.012, 0.028)), Vector((0.0, -0.004, 0.038))]
        parts.append(_make_profile_sweep(f"TB_Keeper_{side}", k_pts, [Vector((0.0, 1.0, 0.0))] * 5, [_pillow_profile(0.009, 0.0032, segs=4)] * 5, mat=mats["pack_leather"], xform=kxf))

    # 3) 3 Sculpted Rounded Riveted Leather Tool Pouches seated flush along outer waist curve
    def _belt_anchor_xf(az_deg, z_off=-0.056):
        az = math.radians(az_deg)
        ca, sa = math.cos(az), math.sin(az)
        sag = -0.012 * max(0.0, -sa)
        pos = Vector((ca * (rx + 0.008), sa * (ry + 0.008), sag + z_off))
        out_n = Vector((ca / rx, sa / ry, 0.0)).normalized()
        # Local -Y points outward along out_n
        yaw = math.atan2(out_n.x, -out_n.y)
        return Matrix.Translation(pos) @ Euler((0.0, 0.0, yaw), "XYZ").to_matrix().to_4x4()

    # Front-Right open carpenter/wrench pouch, Right-Rear flap pouch, Front-Left utility open pouch
    parts.extend(_make_riveted_leather_pouch("TB_Pouch_FR", 0.132, 0.158, 0.052, _belt_anchor_xf(-132.0, -0.068), open_top=True,  mats=mats))
    parts.extend(_make_riveted_leather_pouch("TB_Pouch_RB", 0.118, 0.146, 0.050, _belt_anchor_xf(-188.0, -0.062), open_top=False, mats=mats))
    parts.extend(_make_riveted_leather_pouch("TB_Pouch_FL", 0.120, 0.152, 0.048, _belt_anchor_xf(-48.0,  -0.064), open_top=True,  mats=mats))

    # 4) Left-Hip Curved Steel Hammer Loop + Realistic Forged Claw/Machinist Hammer
    h_xf = _belt_anchor_xf(16.0, -0.022) @ Euler((math.radians(-14.0), math.radians(8.0), 0.0), "XYZ").to_matrix().to_4x4()

    # Leather hammer hanger backing tab
    tab_pts = [Vector((0.0, 0.004, 0.036)), Vector((0.0, -0.008, 0.0)), Vector((0.0, -0.006, -0.056))]
    parts.append(_make_profile_sweep("TB_HammerTab", tab_pts, [Vector((0.0, -1.0, 0.0))] * 3, [_pillow_profile(0.036, 0.005, segs=6)] * 3, mat=mats["pack_leather"], xform=h_xf))

    # Curved steel U-cradle loop projecting outward around hammer neck
    loop_pts = [
        Vector((-0.028, -0.006, -0.014)),
        Vector((-0.032, -0.046, -0.024)),
        Vector((-0.018, -0.068, -0.030)),
        Vector((0.0,    -0.072, -0.032)),
        Vector((0.018,  -0.068, -0.030)),
        Vector((0.032,  -0.046, -0.024)),
        Vector((0.028,  -0.006, -0.014)),
    ]
    parts.append(_make_tube_wire("TB_HammerLoop", loop_pts, wire_r=0.0046, segs=5, mat=mats["metal_dark"], xform=h_xf))

    # Realistic contoured hickory wooden handle resting smoothly inside steel loop under hammer head!
    han_pts = [
        Vector((0.0, -0.042,  0.026)),
        Vector((0.0, -0.042, -0.028)),
        Vector((0.0, -0.044, -0.105)),
        Vector((0.0, -0.042, -0.195)),
        Vector((0.0, -0.040, -0.275)),
        Vector((0.0, -0.040, -0.296)),
    ]
    han_profs = [
        _pillow_profile(0.013, 0.009, segs=8),
        _pillow_profile(0.012, 0.0085, segs=8),
        _pillow_profile(0.0135, 0.0095, segs=8),
        _pillow_profile(0.0165, 0.0115, segs=8),
        _pillow_profile(0.0185, 0.0128, segs=8),
        _pillow_profile(0.0140, 0.010, segs=8),
    ]
    parts.append(_make_profile_sweep("TB_HammerHandle", han_pts, [Vector((0.0, -1.0, 0.0))] * len(han_pts), han_profs, mat=mats["tool_wood"], xform=h_xf))

    # Forged steel hammer head resting cleanly atop the curved steel cradle loop (y=-0.042, z=+0.008)
    head_pts = [
        Vector((-0.068, -0.042, 0.010)),
        Vector((-0.056, -0.042, 0.010)),
        Vector((-0.034, -0.042, 0.010)),
        Vector((-0.016, -0.042, 0.010)),
        Vector((0.016,  -0.042, 0.010)),
        Vector((0.046,  -0.042, 0.004)),
        Vector((0.072,  -0.042, -0.016)),
    ]
    head_profs = [
        _pillow_profile(0.0155, 0.0155, segs=8),
        _pillow_profile(0.0168, 0.0168, segs=8),
        _pillow_profile(0.0105, 0.0105, segs=8),
        _pillow_profile(0.0165, 0.0180, segs=8),
        _pillow_profile(0.0165, 0.0180, segs=8),
        _pillow_profile(0.0150, 0.0092, segs=8),
        _pillow_profile(0.0110, 0.0032, segs=8),
    ]
    parts.append(_make_profile_sweep("TB_HammerHead", head_pts, [Vector((0.0, -1.0, 0.0))] * len(head_pts), head_profs, mat=mats["metal_dark"], xform=h_xf))

    belt = _join_objs(parts, "ZSE_Gear_ToolBelt")
    _smart_unwrap(belt, angle_deg=66.0, margin=0.016)
    _set_smooth(belt, True)
    return belt


# ---------------------------------------------------------------------------
# Public API: Build, Load, Weight-Transfer & Character Fitting
# ---------------------------------------------------------------------------

def build_gearkit_blend(out_path=GEARKIT_BLEND_PATH):
    """Deterministically builds all 9 high-detail GearKit assets (5 Viktor + 4 Zombie) and saves ZSE_CharacterGearKit.blend."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mats = create_gearkit_materials()

    assets = [
        build_survival_pack_asset(mats),
        build_pack_harness_asset(mats),
        build_beanie_asset(mats),
        build_plate_carrier_asset(mats),
        build_coop_patch_asset(mats),
        build_riot_helmet_asset(mats),
        build_riot_vest_asset(mats),
        build_work_harness_asset(mats),
        build_tool_belt_asset(mats),
    ]

    # Arrange cleanly in a single collection for easy inspection when opening the .blend
    col = bpy.data.collections.new("ZSE_CharacterGearKit")
    bpy.context.scene.collection.children.link(col)
    for obj in assets:
        for old_c in list(obj.users_collection):
            old_c.objects.unlink(obj)
        col.objects.link(obj)
        obj.location = Vector((0.0, 0.0, 0.0))

    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=abs_out)
    print(f"[GEARKIT] Saved {len(assets)} assets to {abs_out}")
    for o in assets:
        tris = sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
        print(f"  - {o.name}: verts={len(o.data.vertices)} tris={tris} mats={[m.name for m in o.data.materials]}")
    return abs_out


def append_gearkit_asset(asset_name, blend_path=GEARKIT_BLEND_PATH):
    """Appends a named object from ZSE_CharacterGearKit.blend into the active scene as a single-user mesh."""
    abs_path = os.path.abspath(blend_path)
    if not os.path.exists(abs_path):
        raise FileNotFoundError(f"GearKit blend file not found: {abs_path}. Run char_v3_gearkit.py --build-kit first.")

    with bpy.data.libraries.load(abs_path, link=False) as (data_from, data_to):
        if asset_name not in data_from.objects:
            raise KeyError(f"Asset '{asset_name}' not found in {abs_path}. Available: {data_from.objects}")
        data_to.objects = [asset_name]

    obj = data_to.objects[0]
    if obj is None:
        raise RuntimeError(f"Failed to append '{asset_name}' from {abs_path}")

    bpy.context.collection.objects.link(obj)
    obj.data = obj.data.copy()
    obj.parent = None
    for m in list(obj.modifiers):
        obj.modifiers.remove(m)
    obj.location = Vector((0.0, 0.0, 0.0))
    obj.rotation_euler = Euler((0.0, 0.0, 0.0), "XYZ")
    obj.scale = Vector((1.0, 1.0, 1.0))
    # Deduplicate appended GearZone_*.001 material slots back to canonical names
    for idx, mat in enumerate(list(obj.data.materials)):
        if mat is not None and "." in mat.name:
            base_name = mat.name.rsplit(".", 1)
            if base_name[1].isdigit() and base_name[0] in bpy.data.materials:
                old_mat = mat
                obj.data.materials[idx] = bpy.data.materials[base_name[0]]
                if old_mat.users == 0:
                    bpy.data.materials.remove(old_mat)
    _ensure_canonical_uvmap(obj)
    _set_smooth(obj, True)
    return obj


def bind_multi_bone_weights(mesh_obj, ref_obj, rig_obj, smooth_iters=3, smooth_factor=0.5):
    """
    Transfers multi-bone skin weights from ref_obj via DATA_TRANSFER (POLYINTERP_NEAREST),
    runs pure-topology Laplacian weight smoothing, limits to 4 bones/vert, and normalizes.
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
        bm_w = bmesh.new()
        bm_w.from_mesh(mesh_obj.data)
        bm_w.verts.ensure_lookup_table()
        neighbors = [[e.other_vert(v).index for e in v.link_edges] for v in bm_w.verts]
        bm_w.free()
        n_verts = len(mesh_obj.data.vertices)
        for _ in range(smooth_iters):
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
    return mesh_obj


def _bind_rigid_bone(mesh_obj, rig_obj, bone_name):
    mesh_obj.vertex_groups.clear()
    vg = mesh_obj.vertex_groups.new(name=bone_name)
    vg.add([v.index for v in mesh_obj.data.vertices], 1.0, "REPLACE")
    mesh_obj.parent = rig_obj
    arm = mesh_obj.modifiers.new("Armature", "ARMATURE")
    arm.object = rig_obj
    arm.use_vertex_groups = True
    return mesh_obj


def _get_spine_torso_frame(rig, jacket_obj):
    """Estimates character torso vertical span & shoulder width from rig bones + jacket mesh."""
    sp1 = Vector(rig.data.bones["mixamorig:Spine1"].head_local)
    sp2 = Vector(rig.data.bones["mixamorig:Spine2"].head_local)
    neck = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    sh_l = Vector(rig.data.bones["mixamorig:LeftShoulder"].head_local)
    sh_r = Vector(rig.data.bones["mixamorig:RightShoulder"].head_local)
    sh_mid_z = 0.5 * (sh_l.z + sh_r.z)
    z_low = sp1.z - 0.04
    z_high = min(neck.z - 0.015, sh_mid_z + 0.075)
    z_center = 0.5 * (z_low + z_high)
    back_ys = sorted(
        v.co.y for v in jacket_obj.data.vertices
        if z_low + 0.04 <= v.co.z <= z_high - 0.02 and abs(v.co.x) < 0.13 and v.co.y > 0.02
    )
    if back_ys:
        p90 = back_ys[min(len(back_ys) - 1, int(len(back_ys) * 0.90))]
        back_y = p90 - 0.008
    else:
        back_y = 0.118
    return {
        "z_low": z_low,
        "z_high": z_high,
        "z_center": z_center,
        "sp2_z": sp2.z,
        "neck_z": neck.z,
        "sh_z": sh_mid_z,
        "back_y": back_y,
    }


def _world_to_local_raycast(obj, origin_w, dir_w):
    """Performs ray_cast in obj's local space and returns world-space (hit, loc, norm)."""
    inv = obj.matrix_world.inverted()
    orig_l = inv @ origin_w
    dir_l = (inv.to_3x3() @ dir_w).normalized()
    hit, loc_l, norm_l, _ = obj.ray_cast(orig_l, dir_l)
    if not hit:
        return False, Vector(), Vector()
    loc_w = obj.matrix_world @ loc_l
    norm_w = (obj.matrix_world.to_3x3().inverted().transposed() @ norm_l).normalized()
    return True, loc_w, norm_w


def build_fitted_pack_harness(jacket_obj, rig, pack_bounds, mats=None):
    """
    Drapes the sculpted padded shoulder harness cleanly over ANY jacket mesh via
    outside-in raycasting (0% lapel clipping, 0% gap!), pushes any residual inner vertices
    outside the jacket, and binds via Multi-Bone DATA_TRANSFER.
    """
    if mats is None:
        mats = create_gearkit_materials()

    tf = _get_spine_torso_frame(rig, jacket_obj)
    back_y = pack_bounds.get("back_y", tf["back_y"])
    pack_top_z = pack_bounds.get("max_z", tf["z_center"] + 0.24)
    pack_bot_z = pack_bounds.get("min_z", tf["z_center"] - 0.24)
    upper_attach_z = min(tf["neck_z"] - 0.06, pack_top_z - 0.075)
    lower_attach_z = max(tf["z_low"] - 0.06, pack_bot_z + 0.065)
    shoulder_top_z = tf["sh_z"] + 0.055

    side_guides = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        # Dense guide stations from upper pack -> trapezius -> pecs -> ribs -> lower pack corner
        # (target_pt, outward_ray_dir, should_cast, pad_half_w, pad_half_thick)
        raw_guides = [
            (Vector((sign * 0.095, back_y + 0.016, upper_attach_z)),        Vector((0.0,  1.0,  0.0)), False, 0.021, 0.0068),
            (Vector((sign * 0.104, back_y - 0.015, upper_attach_z + 0.04)), Vector((0.0,  0.80, 0.60)), True, 0.024, 0.0076),
            (Vector((sign * 0.112,  0.052,         shoulder_top_z - 0.01)), Vector((0.0,  0.40, 0.92)), True, 0.026, 0.0080),
            (Vector((sign * 0.118,  0.000,         shoulder_top_z + 0.01)), Vector((0.0,  0.00, 1.00)), True, 0.027, 0.0084),
            (Vector((sign * 0.122, -0.058,         shoulder_top_z - 0.01)), Vector((0.0, -0.50, 0.86)), True, 0.027, 0.0086),
            (Vector((sign * 0.128, -0.112,         shoulder_top_z - 0.05)), Vector((sign * 0.10, -0.86, 0.50)), True, 0.027, 0.0086),
            (Vector((sign * 0.132, -0.145,         shoulder_top_z - 0.10)), Vector((sign * 0.16, -0.98, 0.12)), True, 0.027, 0.0085),
            (Vector((sign * 0.136, -0.155,         shoulder_top_z - 0.16)), Vector((sign * 0.22, -0.97, 0.00)), True, 0.026, 0.0082),
            (Vector((sign * 0.142, -0.148,         shoulder_top_z - 0.22)), Vector((sign * 0.28, -0.96, 0.00)), True, 0.025, 0.0078),
            (Vector((sign * 0.148, -0.132,         shoulder_top_z - 0.28)), Vector((sign * 0.42, -0.90, 0.00)), True, 0.023, 0.0072),
            (Vector((sign * 0.158, -0.098,         lower_attach_z + 0.09)), Vector((sign * 0.62, -0.78, 0.00)), True, 0.020, 0.0058),
            (Vector((sign * 0.168, -0.048,         lower_attach_z + 0.05)), Vector((sign * 0.86, -0.50, 0.00)), True, 0.017, 0.0044),
            (Vector((sign * 0.172,  0.005,         lower_attach_z + 0.03)), Vector((sign * 1.00,  0.00, 0.00)), True, 0.015, 0.0036),
            (Vector((sign * 0.162,  0.062,         lower_attach_z + 0.01)), Vector((sign * 0.84,  0.52, 0.00)), True, 0.014, 0.0032),
            (Vector((sign * 0.142, back_y - 0.012, lower_attach_z + 0.005)), Vector((sign * 0.45, 0.89, 0.00)), True, 0.013, 0.0030),
            (Vector((sign * 0.120, back_y + 0.018, lower_attach_z)),        Vector((0.0,  1.0,  0.0)), False, 0.013, 0.0028),
        ]

        centers = []
        normals = []
        widths = []
        thicks = []
        for g_pt, ray_out, should_cast, hw, hth in raw_guides:
            out_dir = ray_out.normalized()
            if should_cast:
                hit, loc, norm = _world_to_local_raycast(jacket_obj, g_pt + out_dir * 0.30, -out_dir)
                if not hit:
                    h_cp, loc_cp, norm_cp, _ = jacket_obj.closest_point_on_mesh(jacket_obj.matrix_world.inverted() @ g_pt)
                    if h_cp:
                        hit = True
                        loc = jacket_obj.matrix_world @ loc_cp
                        norm = (jacket_obj.matrix_world.to_3x3().inverted().transposed() @ norm_cp).normalized()
                if hit:
                    if norm.dot(out_dir) < 0.0:
                        norm = -norm
                    n_blend = (norm * 0.55 + out_dir * 0.45).normalized()
                    centers.append(loc + n_blend * (hth + 0.0058))
                    normals.append(n_blend)
                else:
                    centers.append(g_pt)
                    normals.append(out_dir)
            else:
                centers.append(g_pt)
                normals.append(out_dir)
            widths.append(hw)
            thicks.append(hth)

        # Two smooth passes to avoid lapel/pocket steps while staying strictly outside fabric
        for _ in range(2):
            sm_c = list(centers)
            for i in range(1, len(centers) - 1):
                sm_c[i] = centers[i] * 0.62 + (centers[i - 1] + centers[i + 1]) * 0.19
            centers = sm_c

        # Re-project any centerline point that drifted too close to jacket surface
        inv_j = jacket_obj.matrix_world.inverted()
        for i in range(1, len(centers) - 1):
            hit_cp, loc_cp, norm_cp, _ = jacket_obj.closest_point_on_mesh(inv_j @ centers[i])
            if hit_cp:
                loc_w = jacket_obj.matrix_world @ loc_cp
                n_w = (jacket_obj.matrix_world.to_3x3().inverted().transposed() @ norm_cp).normalized()
                dist = (centers[i] - loc_w).dot(n_w)
                min_clear = thicks[i] + 0.0038
                if dist < min_clear:
                    centers[i] = loc_w + n_w * min_clear

        side_guides.append((sign, side, centers, normals, widths, thicks))

    harness_obj = _build_harness_geometry("ZSE_Gear_PackHarness", side_guides, mats)

    # Final vertex-level clearance push so 0% of padded strap edges ever poke into lapels!
    inv_j = jacket_obj.matrix_world.inverted()
    mw_j = jacket_obj.matrix_world
    nmat_j = mw_j.to_3x3().inverted().transposed()
    pushed = 0
    for v in harness_obj.data.vertices:
        if v.co.y > back_y + 0.002:
            continue
        hit_cp, loc_cp, norm_cp, _ = jacket_obj.closest_point_on_mesh(inv_j @ v.co)
        if hit_cp:
            loc_w = mw_j @ loc_cp
            n_w = (nmat_j @ norm_cp).normalized()
            signed = (v.co - loc_w).dot(n_w)
            if signed < 0.0026:
                v.co = loc_w + n_w * 0.0026
                pushed += 1
    if pushed > 0:
        harness_obj.data.update()

    bind_multi_bone_weights(harness_obj, jacket_obj, rig, smooth_iters=4, smooth_factor=0.55)
    return harness_obj


def fit_survival_pack_to_character(jacket_obj, rig, blend_path=GEARKIT_BLEND_PATH):
    """
    Appends ZSE_Gear_SurvivalPack, seats its flat back flush against jacket_obj (+Y),
    generates a custom surface-draped ZSE_Gear_PackHarness via outside-in raycast,
    binds pack rigidly to mixamorig:Spine2 and harness via Multi-Bone DATA_TRANSFER.
    Returns (pack_obj, harness_obj, pack_bounds).
    """
    pack_obj = append_gearkit_asset("ZSE_Gear_SurvivalPack", blend_path=blend_path)
    tf = _get_spine_torso_frame(rig, jacket_obj)
    back_y = tf["back_y"]
    pack_center_z = tf["z_center"] - 0.015

    # Position flat back (local Y=0) flush against jacket back_y
    for v in pack_obj.data.vertices:
        v.co.y += back_y
        v.co.z += pack_center_z
    pack_obj.data.update()

    # Measure exact world-space side envelope for bilateral weapon mounts
    mid_verts = [v.co for v in pack_obj.data.vertices if pack_center_z - 0.19 <= v.co.z <= pack_center_z + 0.12]
    pack_min_x = min(p.x for p in mid_verts) if mid_verts else -0.175
    pack_max_x = max(p.x for p in mid_verts) if mid_verts else 0.175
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

    _bind_rigid_bone(pack_obj, rig, "mixamorig:Spine2")
    harness_obj = build_fitted_pack_harness(jacket_obj, rig, pack_bounds)
    return pack_obj, harness_obj, pack_bounds


def fit_beanie_to_head(beanie_obj, body_ref, rig):
    """
    Fits ANY beanie_obj to ANY male/female head size via radial raycasting from skull center,
    preserving double-layer cuff thickness, knit ribs, 6-panel crown seams, and slight slouch.
    Binds cleanly to mixamorig:Head.
    """
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_z = eye_l.z
    head_pts = [v.co for v in body_ref.data.vertices if v.co.z >= eye_z - 0.015 and abs(v.co.x) < 0.145]
    if not head_pts:
        raise RuntimeError("fit_beanie_to_head: could not locate head vertices above eye level.")

    crown_z = max(p.z for p in head_pts)
    min_x, max_x = min(p.x for p in head_pts), max(p.x for p in head_pts)
    min_y, max_y = min(p.y for p in head_pts), max(p.y for p in head_pts)
    head_rx = 0.5 * (max_x - min_x)
    head_ry = 0.5 * (max_y - min_y)
    skull_cy = 0.5 * (min_y + max_y)
    skull_cx = 0.5 * (min_x + max_x)
    skull_center = Vector((skull_cx, skull_cy, eye_z + 0.024))

    # Measure beanie's own radial envelope to apply accurate proportional scaling
    b_pts = [v.co for v in beanie_obj.data.vertices]
    b_rx = max(0.05, 0.5 * (max(p.x for p in b_pts) - min(p.x for p in b_pts)))
    b_ry = max(0.06, 0.5 * (max(p.y for p in b_pts) - min(p.y for p in b_pts)))
    b_min_z = min(p.z for p in b_pts)
    b_max_z = max(p.z for p in b_pts)
    b_h = max(0.08, b_max_z - b_min_z)

    target_rim_z = eye_z + 0.014
    target_crown_z = crown_z + 0.022
    sx = (head_rx * 1.15) / b_rx
    sy = (head_ry * 1.13) / b_ry
    sz = (target_crown_z - target_rim_z) / b_h

    # Initial proportional seat
    for v in beanie_obj.data.vertices:
        v.co.x = skull_cx + v.co.x * sx
        v.co.y = skull_cy + v.co.y * sy
        v.co.z = target_rim_z + (v.co.z - b_min_z) * sz
    beanie_obj.data.update()

    # Radial raycast clearance pass (keeps outer cuff bulge, knit ribs & crown slouch intact while guaranteeing 0% poke-through!)
    inv_b = body_ref.matrix_world.inverted()
    mw_b = body_ref.matrix_world
    for v in beanie_obj.data.vertices:
        vec = v.co - skull_center
        d_len = vec.length
        if d_len < 1e-4:
            continue
        d = vec / d_len
        hit, loc_w, _ = _world_to_local_raycast(body_ref, skull_center + d * 0.28, -d)
        if not hit:
            h_cp, loc_cp, _, _ = body_ref.closest_point_on_mesh(inv_b @ v.co)
            if h_cp:
                hit = True
                loc_w = mw_b @ loc_cp
        if hit:
            surf_r = (loc_w - skull_center).length
            min_clear = 0.0068
            if d_len < surf_r + min_clear:
                v.co = skull_center + d * (surf_r + min_clear)
    beanie_obj.data.update()

    _bind_rigid_bone(beanie_obj, rig, "mixamorig:Head")
    return beanie_obj


def fit_beanie_to_character(body_ref, rig, blend_path=GEARKIT_BLEND_PATH):
    """Appends ZSE_Gear_Beanie, fits it to body_ref head via radial raycast, and binds to mixamorig:Head."""
    beanie_obj = append_gearkit_asset("ZSE_Gear_Beanie", blend_path=blend_path)
    return fit_beanie_to_head(beanie_obj, body_ref, rig)


def fit_coop_patches_to_jacket(jacket_obj, rig, patch_obj=None, blend_path=GEARKIT_BLEND_PATH):
    """
    Conforms left & right ZSE_Gear_CoopPatch meshes flush onto the upper-arm sleeves of jacket_obj
    via outside-in raycast and binds them via Multi-Bone DATA_TRANSFER.
    """
    sides = []
    for sign, side, arm_b, fore_b in (
        (1.0, "L", "mixamorig:LeftArm", "mixamorig:LeftForeArm"),
        (-1.0, "R", "mixamorig:RightArm", "mixamorig:RightForeArm"),
    ):
        p = patch_obj.copy() if patch_obj is not None else append_gearkit_asset("ZSE_Gear_CoopPatch", blend_path=blend_path)
        if patch_obj is not None:
            p.data = patch_obj.data.copy()
            bpy.context.collection.objects.link(p)
        p.name = f"CoopPatch_{side}"

        arm_h = Vector(rig.data.bones[arm_b].head_local)
        fore_h = Vector(rig.data.bones[fore_b].head_local)
        arm_axis = (fore_h - arm_h).normalized()
        anchor = arm_h.lerp(fore_h, 0.36)

        # Outward lateral direction perpendicular to arm axis (pointing away from torso toward +-X)
        out_dir = Vector((sign, -0.10, 0.16)).normalized()
        out_dir = (out_dir - arm_axis * out_dir.dot(arm_axis)).normalized()

        hit, loc_w, norm_w = _world_to_local_raycast(jacket_obj, anchor + out_dir * 0.25, -out_dir)
        if not hit:
            h_cp, loc_cp, norm_cp, _ = jacket_obj.closest_point_on_mesh(jacket_obj.matrix_world.inverted() @ (anchor + out_dir * 0.065))
            if h_cp:
                loc_w = jacket_obj.matrix_world @ loc_cp
                norm_w = (jacket_obj.matrix_world.to_3x3().inverted().transposed() @ norm_cp).normalized()
            else:
                loc_w = anchor + out_dir * 0.062
                norm_w = out_dir

        if norm_w.dot(out_dir) < 0.0:
            norm_w = -norm_w
        patch_n = (norm_w * 0.72 + out_dir * 0.28).normalized()
        # Local patch: -Y = outward face, +X = horizontal width, +Z = vertical height (down arm)
        patch_z = (-arm_axis - patch_n * (-arm_axis).dot(patch_n)).normalized()
        patch_x = patch_z.cross(-patch_n).normalized()

        inv_j = jacket_obj.matrix_world.inverted()
        mw_j = jacket_obj.matrix_world
        nmat_j = mw_j.to_3x3().inverted().transposed()

        # Conform every vertex directly onto curved sleeve surface preserving patch thickness!
        for v in p.data.vertices:
            lx, ly, lz = v.co.x, v.co.y, v.co.z
            # Base projection point hovering outside sleeve along patch tangent plane
            plane_pt = loc_w + patch_x * lx + patch_z * lz
            rhit, rloc, rnorm = _world_to_local_raycast(jacket_obj, plane_pt + patch_n * 0.14, -patch_n)
            if not rhit:
                h_cp, loc_cp, norm_cp, _ = jacket_obj.closest_point_on_mesh(inv_j @ plane_pt)
                if h_cp:
                    rloc = mw_j @ loc_cp
                    rnorm = (nmat_j @ norm_cp).normalized()
                    rhit = True
            if rhit:
                if rnorm.dot(patch_n) < 0.0:
                    rnorm = -rnorm
                # ly <= 0 means outer face of patch; negate so patch protrudes outward!
                v.co = rloc + rnorm * (max(0.0, -ly) + 0.0014)
            else:
                v.co = plane_pt - patch_n * ly
        p.data.update()
        sides.append(p)

    if patch_obj is not None:
        bpy.data.objects.remove(patch_obj, do_unlink=True)

    patches = _join_objs(sides, "ZSE_Gear_CoopPatches")
    _set_smooth(patches, True)
    bind_multi_bone_weights(patches, jacket_obj, rig, smooth_iters=2, smooth_factor=0.45)
    return patches


def fit_coop_patches_to_character(jacket_obj, rig, blend_path=GEARKIT_BLEND_PATH):
    """Appends ZSE_Gear_CoopPatch, fits left & right shoulder patches onto jacket sleeves, and binds weights."""
    return fit_coop_patches_to_jacket(jacket_obj, rig, patch_obj=None, blend_path=blend_path)


def fit_plate_carrier_to_character(jacket_obj, body_ref, rig, blend_path=GEARKIT_BLEND_PATH):
    """
    Appends ZSE_Gear_PlateCarrierL3, measures torso envelope (respecting Compressed_UnderVest if present),
    scales & conforms plates flush around chest/back/shoulders without clipping, and binds via Multi-Bone DATA_TRANSFER.
    """
    carrier = append_gearkit_asset("ZSE_Gear_PlateCarrierL3", blend_path=blend_path)
    tf = _get_spine_torso_frame(rig, jacket_obj)

    # Measure chest/back depth & rib width around Spine2 height on jacket (or body_ref if jacket is wider)
    z0, z1 = tf["z_low"] + 0.03, tf["z_high"] - 0.02
    torso_verts = [v.co for v in jacket_obj.data.vertices if z0 <= v.co.z <= z1 and abs(v.co.x) < 0.22]
    if not torso_verts:
        torso_verts = [v.co for v in body_ref.data.vertices if z0 <= v.co.z <= z1 and abs(v.co.x) < 0.22]

    min_y = min(p.y for p in torso_verts)
    max_y = max(p.y for p in torso_verts)
    min_x = min(p.x for p in torso_verts)
    max_x = max(p.x for p in torso_verts)
    cy = 0.5 * (min_y + max_y)
    cx = 0.5 * (min_x + max_x)
    half_d = max(0.095, 0.5 * (max_y - min_y))
    half_w = max(0.145, 0.5 * (max_x - min_x))

    # Scale carrier proportionally to target torso envelope
    sx = (half_w * 1.04) / 0.178
    sy = (half_d * 1.08) / 0.114
    sz = max(0.85, min(1.18, (tf["sh_z"] - tf["z_low"] + 0.04) / 0.36))
    z_place = tf["z_center"] - 0.015

    for v in carrier.data.vertices:
        v.co.x = cx + v.co.x * sx
        v.co.y = cy + v.co.y * sy
        v.co.z = z_place + v.co.z * sz
    carrier.data.update()

    # Safety clearance push so 0% of jacket/body penetrates inside SAPI plates or cummerbund
    inv_j = jacket_obj.matrix_world.inverted()
    mw_j = jacket_obj.matrix_world
    nmat_j = mw_j.to_3x3().inverted().transposed()
    for v in carrier.data.vertices:
        h_cp, loc_cp, norm_cp, _ = jacket_obj.closest_point_on_mesh(inv_j @ v.co)
        if h_cp:
            loc_w = mw_j @ loc_cp
            n_w = (nmat_j @ norm_cp).normalized()
            signed = (v.co - loc_w).dot(n_w)
            if signed < 0.0038:
                v.co = loc_w + n_w * 0.0038
    carrier.data.update()

    bind_multi_bone_weights(carrier, jacket_obj, rig, smooth_iters=3, smooth_factor=0.50)
    return carrier


# ---------------------------------------------------------------------------
# Zombie v3 GearKit Fitting Functions (Multi-Bone DATA_TRANSFER + Clearance)
# ---------------------------------------------------------------------------

def _push_mesh_outside_ref(gear_obj, ref_obj, min_clear=0.0040, z_min=None, z_max=None):
    """Pushes any gear_obj vertices penetrating closer than min_clear outward along ref_obj surface normal."""
    inv_r = ref_obj.matrix_world.inverted()
    mw_r = ref_obj.matrix_world
    nmat_r = mw_r.to_3x3().inverted().transposed()
    pushed = 0
    for v in gear_obj.data.vertices:
        if z_min is not None and v.co.z < z_min:
            continue
        if z_max is not None and v.co.z > z_max:
            continue
        h_cp, loc_cp, norm_cp, _ = ref_obj.closest_point_on_mesh(inv_r @ v.co)
        if not h_cp:
            continue
        loc_w = mw_r @ loc_cp
        n_w = (nmat_r @ norm_cp).normalized()
        signed = (v.co - loc_w).dot(n_w)
        if signed < min_clear:
            v.co = loc_w + n_w * min_clear
            pushed += 1
    if pushed > 0:
        gear_obj.data.update()
    return pushed


def _separate_material_slot_to_object(src_obj, mat_name_target, new_obj_name):
    """
    Clean pure-bmesh extraction of all faces matching mat_name_target into a standalone
    object with canonical 'UVMap' (leaving only remaining material slots on src_obj).
    """
    target_idx = -1
    target_mat = None
    for idx, m in enumerate(src_obj.data.materials):
        if m is not None and m.name == mat_name_target:
            target_idx = idx
            target_mat = m
            break
    if target_idx < 0:
        return None

    bm_src = bmesh.new()
    bm_src.from_mesh(src_obj.data)
    uv_src = bm_src.loops.layers.uv.active

    bm_dst = bmesh.new()
    uv_dst = bm_dst.loops.layers.uv.new("UVMap")
    vert_map = {}

    faces_to_move = [f for f in bm_src.faces if f.material_index == target_idx]
    for f in faces_to_move:
        new_verts = []
        for v in f.verts:
            nv = vert_map.get(v.index)
            if nv is None:
                nv = bm_dst.verts.new(v.co)
                vert_map[v.index] = nv
            new_verts.append(nv)
        nf = bm_dst.faces.new(new_verts)
        nf.material_index = 0
        nf.smooth = f.smooth
        if uv_src is not None:
            for l_src, l_dst in zip(f.loops, nf.loops):
                l_dst[uv_dst].uv = l_src[uv_src].uv

    bmesh.ops.delete(bm_src, geom=faces_to_move, context="FACES")
    orphans = [v for v in bm_src.verts if len(v.link_faces) == 0]
    if orphans:
        bmesh.ops.delete(bm_src, geom=orphans, context="VERTS")

    # Remap remaining material slots on src_obj without the extracted slot
    keep_mats = [m for i, m in enumerate(src_obj.data.materials) if i != target_idx]
    for f in bm_src.faces:
        if f.material_index > target_idx:
            f.material_index -= 1

    bm_src.to_mesh(src_obj.data)
    bm_src.free()
    src_obj.data.materials.clear()
    for m in keep_mats:
        src_obj.data.materials.append(m)
    src_obj.data.update()
    _ensure_canonical_uvmap(src_obj)
    _set_smooth(src_obj, True)

    bmesh.ops.recalc_face_normals(bm_dst, faces=bm_dst.faces)
    m_dst = bpy.data.meshes.new(new_obj_name + "_Mesh")
    bm_dst.to_mesh(m_dst)
    bm_dst.free()
    dst_obj = bpy.data.objects.new(new_obj_name, m_dst)
    bpy.context.collection.objects.link(dst_obj)
    dst_obj.data.materials.append(target_mat)
    _ensure_canonical_uvmap(dst_obj)
    _set_smooth(dst_obj, True)
    return dst_obj


def fit_riot_helmet_to_character(head_obj, rig, kit_blend=GEARKIT_BLEND_PATH):
    """
    Appends ZSE_Gear_RiotHelmet, scales & seats it onto head_obj keeping eyes/face/teeth
    clearly exposed under the swung-up visor, pushes any penetrating vertices outward via
    closest_point_on_mesh, separates GearZone_RiotVisor into its own object so it never
    gets flattened into the opaque Outfit UVAtlas, and rigidly binds both to mixamorig:Head.
    Returns (helmet_obj, visor_obj).
    """
    helmet_full = append_gearkit_asset("ZSE_Gear_RiotHelmet", blend_path=kit_blend)
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_z = eye_l.z
    head_pts = [v.co for v in head_obj.data.vertices if v.co.z >= eye_z - 0.11 and abs(v.co.x) < 0.16]
    if not head_pts:
        head_pts = [v.co for v in head_obj.data.vertices]

    upper_pts = [p for p in head_pts if p.z >= eye_z - 0.015] or head_pts
    crown_z = max(p.z for p in upper_pts)
    min_x, max_x = min(p.x for p in upper_pts), max(p.x for p in upper_pts)
    min_y, max_y = min(p.y for p in upper_pts), max(p.y for p in upper_pts)
    head_cx = 0.5 * (min_x + max_x)
    head_cy = 0.5 * (min_y + max_y)
    head_rx = max(0.068, 0.5 * (max_x - min_x))
    head_ry = max(0.082, 0.5 * (max_y - min_y))
    head_top_h = max(0.095, crown_z - eye_z)

    # Fit shell generously around skull leaving brow, eyes & snarling jaw cleanly exposed
    sx = (head_rx * 1.16) / 0.104
    sy = (head_ry * 1.15) / 0.124
    sz = (head_top_h + 0.028) / 0.136
    z_origin = eye_z + 0.002

    for v in helmet_full.data.vertices:
        v.co.x = head_cx + v.co.x * sx
        v.co.y = head_cy + v.co.y * sy
        v.co.z = z_origin + v.co.z * sz
    helmet_full.data.update()

    # Separate transparent visor BEFORE clearance push on chinstrap/shell so visor retains smooth glass curvature!
    visor_obj = _separate_material_slot_to_object(helmet_full, "GearZone_RiotVisor", "ZSE_Gear_RiotVisor")

    # Safety clearance push against head_obj (shell + chinstrap never clip skull/cheeks)
    _push_mesh_outside_ref(helmet_full, head_obj, min_clear=0.0048)
    if visor_obj is not None:
        _push_mesh_outside_ref(visor_obj, head_obj, min_clear=0.0080)
        _smart_unwrap(visor_obj, angle_deg=66.0, margin=0.02)
        _bind_rigid_bone(visor_obj, rig, "mixamorig:Head")

    _smart_unwrap(helmet_full, angle_deg=66.0, margin=0.018)
    _bind_rigid_bone(helmet_full, rig, "mixamorig:Head")
    return helmet_full, visor_obj


def fit_riot_vest_to_character(suit_obj, body_ref, rig, kit_blend=GEARKIT_BLEND_PATH):
    """
    Appends ZSE_Gear_RiotVest, measures torso envelope from suit_obj/body_ref, conforms
    plates/deltoid pads cleanly with closest_point_on_mesh clearance push, and binds via
    Multi-Bone DATA_TRANSFER. Returns vest_obj.
    """
    vest = append_gearkit_asset("ZSE_Gear_RiotVest", blend_path=kit_blend)
    tf = _get_spine_torso_frame(rig, suit_obj)

    z0, z1 = tf["z_low"] + 0.02, tf["z_high"] - 0.01
    torso_verts = [v.co for v in suit_obj.data.vertices if z0 <= v.co.z <= z1 and abs(v.co.x) < 0.25]
    if not torso_verts:
        torso_verts = [v.co for v in body_ref.data.vertices if z0 <= v.co.z <= z1 and abs(v.co.x) < 0.25]

    min_y, max_y = min(p.y for p in torso_verts), max(p.y for p in torso_verts)
    min_x, max_x = min(p.x for p in torso_verts), max(p.x for p in torso_verts)
    cx = 0.5 * (min_x + max_x)
    cy = 0.5 * (min_y + max_y)
    half_d = max(0.105, 0.5 * (max_y - min_y))
    half_w = max(0.160, 0.5 * (max_x - min_x))

    sx = (half_w * 1.05) / 0.194
    sy = (half_d * 1.08) / 0.122
    sz = max(0.88, min(1.22, (tf["sh_z"] - tf["z_low"] + 0.05) / 0.40))
    z_place = tf["z_center"] - 0.012

    for v in vest.data.vertices:
        v.co.x = cx + v.co.x * sx
        v.co.y = cy + v.co.y * sy
        v.co.z = z_place + v.co.z * sz
    vest.data.update()

    _push_mesh_outside_ref(vest, suit_obj, min_clear=0.0042)
    bind_multi_bone_weights(vest, suit_obj, rig, smooth_iters=3, smooth_factor=0.50)
    return vest


def fit_work_harness_to_character(suit_obj, body_ref, rig, kit_blend=GEARKIT_BLEND_PATH):
    """
    Drapes ZSE_Gear_WorkHarness flush onto ANY heavy torso (e.g. 1.96m Bruiser) via
    outside-in raycasting straight onto suit_obj/body_ref (0% floating shoulder arches,
    ends tucked cleanly at top of waist belt line!), runs closest_point_on_mesh clearance
    push, and binds via Multi-Bone DATA_TRANSFER. Returns harness_obj.
    """
    # Load GearZone_* material palette cleanly from kit_blend (keeps exact material slot names!)
    tmpl = append_gearkit_asset("ZSE_Gear_WorkHarness", blend_path=kit_blend)
    mat_lookup = {m.name: m for m in tmpl.data.materials if m is not None}
    bpy.data.objects.remove(tmpl, do_unlink=True)
    fallback_mats = create_gearkit_materials()
    mats = {
        "hivis_strap":      mat_lookup.get("GearZone_HiVisStrap",      fallback_mats["hivis_strap"]),
        "hivis_reflective": mat_lookup.get("GearZone_HiVisReflective", fallback_mats["hivis_reflective"]),
        "metal_brass":      mat_lookup.get("GearZone_MetalBrass",      fallback_mats["metal_brass"]),
        "pack_leather":     mat_lookup.get("GearZone_PackLeather",     fallback_mats["pack_leather"]),
        "metal_dark":       mat_lookup.get("GearZone_MetalDark",       fallback_mats["metal_dark"]),
    }

    hips = Vector(rig.data.bones["mixamorig:Hips"].head_local)
    spine = Vector(rig.data.bones["mixamorig:Spine"].head_local)
    neck = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    sh_l = Vector(rig.data.bones["mixamorig:LeftShoulder"].head_local)
    sh_r = Vector(rig.data.bones["mixamorig:RightShoulder"].head_local)
    sh_z = 0.5 * (sh_l.z + sh_r.z)

    # Bottom tucked cleanly near top rim of ToolBelt (between Hips and Spine + 2.5cm)
    z_belt = hips.z * 0.50 + spine.z * 0.50
    z_bot = z_belt + 0.025
    z_span = max(0.32, (neck.z - 0.02) - z_bot)

    # Measure torso chest envelope for fallback bounds & strap X spacing
    torso_verts = [v.co for v in suit_obj.data.vertices if z_bot <= v.co.z <= neck.z and abs(v.co.x) < 0.30]
    if not torso_verts:
        torso_verts = [v.co for v in body_ref.data.vertices if z_bot <= v.co.z <= neck.z and abs(v.co.x) < 0.30]
    cx = 0.5 * (min(p.x for p in torso_verts) + max(p.x for p in torso_verts))
    cy = 0.5 * (min(p.y for p in torso_verts) + max(p.y for p in torso_verts))
    half_w = max(0.165, 0.5 * (max(p.x for p in torso_verts) - min(p.x for p in torso_verts)))

    arm_l = rig.data.bones.get("mixamorig:LeftArm")
    if arm_l is not None:
        strap_x = max(0.105, min(0.145, abs(arm_l.head_local.x - cx) * 0.58))
    else:
        strap_x = max(0.105, min(0.140, half_w * 0.56))

    def _cast_surface(orig_w, dir_w, fallback_pt, fallback_nrm):
        d = dir_w.normalized()
        for target in (suit_obj, body_ref):
            hit, loc, norm = _world_to_local_raycast(target, orig_w, d)
            if hit:
                if norm.dot(-d) < 0.0:
                    norm = -norm
                return loc, norm.normalized()
        inv_t = suit_obj.matrix_world.inverted()
        h_cp, loc_cp, norm_cp, _ = suit_obj.closest_point_on_mesh(inv_t @ fallback_pt)
        if h_cp:
            loc_w = suit_obj.matrix_world @ loc_cp
            n_w = (suit_obj.matrix_world.to_3x3().inverted().transposed() @ norm_cp).normalized()
            if n_w.dot(-d) < 0.0:
                n_w = -n_w
            return loc_w, n_w
        return fallback_pt.copy(), fallback_nrm.normalized()

    def _sample_trapezius_crown(sx_abs, sign, y_off):
        # Cast straight DOWN onto actual shoulder/trapezius fabric (0% floating jetpack arches!)
        orig = Vector((cx + sign * sx_abs, cy + y_off, neck.z + 0.22))
        loc, nrm = _cast_surface(
            orig, Vector((0.0, 0.0, -1.0)),
            Vector((cx + sign * sx_abs, cy + y_off, sh_z + 0.08)), Vector((0.0, 0.0, 1.0)),
        )
        return loc, (nrm * 0.72 + Vector((sign * 0.12, 0.0, 0.99)) * 0.28).normalized()

    side_guides = []
    for sign, side in ((1.0, "L"), (-1.0, "R")):
        # 18 ordered raycast stations: lower back -> upper back -> trapezius crown -> pecs -> front waist!
        raw_stations = []
        # Back (6 stations climbing from waist belt line up to shoulder blade ridge)
        for k in range(6):
            frac = k / 5.0
            z_s = z_bot + frac * (z_span * 0.86)
            sx_s = strap_x * (0.96 - 0.14 * math.sin(frac * math.pi))
            orig = Vector((cx + sign * sx_s, cy + 0.45, z_s))
            loc, nrm = _cast_surface(orig, Vector((0.0, -1.0, 0.0)), Vector((cx + sign * sx_s, cy + 0.14, z_s)), Vector((0.0, 1.0, 0.0)))
            raw_stations.append((loc, (nrm * 0.70 + Vector((sign * 0.18, 0.98, 0.0)) * 0.30).normalized(), frac * 0.34))

        # Over trapezius crown (4 vertical-angled stations hugging the actual shoulder fabric!)
        for idx_c, (y_off, tilt_y) in enumerate(((0.085, 0.42), (0.032, 0.10), (-0.025, -0.18), (-0.075, -0.52))):
            loc, nrm = _sample_trapezius_crown(strap_x * 0.98, sign, y_off)
            n_blend = (nrm * 0.65 + Vector((sign * 0.15, tilt_y, 0.90)) * 0.35).normalized()
            raw_stations.append((loc, n_blend, 0.40 + idx_c * 0.06))

        # Front chest descending smoothly down pecs & stomach to top of ToolBelt
        for k in range(8):
            frac = k / 7.0
            z_s = (z_bot + z_span * 0.84) - frac * (z_span * 0.84)
            sx_s = strap_x * (1.02 - 0.05 * frac)
            orig = Vector((cx + sign * sx_s, cy - 0.45, z_s))
            loc, nrm = _cast_surface(orig, Vector((0.0, 1.0, 0.0)), Vector((cx + sign * sx_s, cy - 0.15, z_s)), Vector((0.0, -1.0, 0.0)))
            raw_stations.append((loc, (nrm * 0.70 + Vector((sign * 0.16, -0.98, 0.0)) * 0.30).normalized(), 0.62 + frac * 0.38))

        pts, nrms, widths, thicks = [], [], [], []
        for loc, nrm, t in raw_stations:
            arch = math.sin(max(0.0, min(1.0, t)) * math.pi)
            hw = 0.026 + 0.012 * arch
            hth = 0.0050 + 0.0046 * arch
            # Seat inner face ~3.5mm outside fabric (zero floating arch, zero clipping!)
            pts.append(loc + nrm * (hth + 0.0038))
            nrms.append(nrm)
            widths.append(hw)
            thicks.append(hth)

        # Gentle 2-pass smoothing preserving tight contact over trapezius & pecs
        for _ in range(2):
            sm_p = list(pts)
            for i in range(1, len(pts) - 1):
                sm_p[i] = pts[i] * 0.56 + (pts[i - 1] + pts[i + 1]) * 0.22
            pts = sm_p

        # Re-clamp station clearance against suit_obj so smoothing never sinks straps into chest/traps
        inv_s = suit_obj.matrix_world.inverted()
        mw_s = suit_obj.matrix_world
        nmat_s = mw_s.to_3x3().inverted().transposed()
        for i in range(len(pts)):
            h_cp, loc_cp, norm_cp, _ = suit_obj.closest_point_on_mesh(inv_s @ pts[i])
            if h_cp:
                lw = mw_s @ loc_cp
                nw = (nmat_s @ norm_cp).normalized()
                dist = (pts[i] - lw).dot(nw)
                min_c = thicks[i] + 0.0032
                if dist < min_c:
                    pts[i] = lw + nw * min_c
                elif dist > thicks[i] + 0.024:
                    # Pull any outlier arched point snugly back down onto suit surface!
                    pts[i] = lw + nw * (thicks[i] + 0.0050)

        side_guides.append((sign, side, pts, nrms, widths, thicks))

    # Raycast X-back cross straps, leather junction pad & rear brass D-ring flush onto back!
    def _back_pt(x_off, z_val, extra_out=0.006):
        loc, nrm = _cast_surface(
            Vector((cx + x_off, cy + 0.45, z_val)), Vector((0.0, -1.0, 0.0)),
            Vector((cx + x_off, cy + 0.14, z_val)), Vector((0.0, 1.0, 0.0)),
        )
        return loc + nrm * extra_out, nrm

    z_xb_top = z_bot + z_span * 0.72
    z_xb_mid = z_bot + z_span * 0.52
    z_xb_low = z_bot + z_span * 0.30
    l_t, lt_n = _back_pt(strap_x * 0.88, z_xb_top, 0.007)
    r_t, rt_n = _back_pt(-strap_x * 0.88, z_xb_top, 0.007)
    c_m, cm_n = _back_pt(0.0, z_xb_mid, 0.008)
    l_b, lb_n = _back_pt(strap_x * 0.90, z_xb_low, 0.007)
    r_b, rb_n = _back_pt(-strap_x * 0.90, z_xb_low, 0.007)

    pad_pts, pad_nrms = [], []
    for pz in (z_xb_mid - 0.070, z_xb_mid - 0.020, z_xb_mid + 0.030, z_xb_mid + 0.075):
        pp, pn = _back_pt(0.0, pz, 0.011)
        pad_pts.append(pp)
        pad_nrms.append(pn)
    dr_pos, dr_nrm = _back_pt(0.0, z_xb_mid + 0.015, 0.022)

    # Sternum midpoint raycasted cleanly outside chest centerline
    st_l_p = side_guides[0][2][int(len(side_guides[0][2]) * 0.74)]
    st_r_p = side_guides[1][2][int(len(side_guides[1][2]) * 0.74)]
    st_z = 0.5 * (st_l_p.z + st_r_p.z)
    st_mid, _ = _cast_surface(
        Vector((cx, cy - 0.45, st_z)), Vector((0.0, 1.0, 0.0)),
        Vector((cx, cy - 0.16, st_z)), Vector((0.0, -1.0, 0.0)),
    )
    st_mid = st_mid + Vector((0.0, -0.010, 0.0))

    xback_spec = {
        "lr_pts": [l_t, c_m, r_b],
        "lr_nrms": [lt_n, cm_n, rb_n],
        "rl_pts": [r_t, c_m, l_b],
        "rl_nrms": [rt_n, cm_n, lb_n],
        "pad_pts": pad_pts,
        "pad_nrms": pad_nrms,
        "back_dr_pos": dr_pos,
        "back_dr_nrm": dr_nrm,
        "sternum_mid": st_mid,
    }

    harness = _build_work_harness_from_guides("ZSE_Gear_WorkHarness", side_guides, xback_spec, mats)
    _push_mesh_outside_ref(harness, suit_obj, min_clear=0.0032)
    bind_multi_bone_weights(harness, suit_obj, rig, smooth_iters=4, smooth_factor=0.55)
    return harness


def fit_tool_belt_to_character(suit_obj, body_ref, rig, kit_blend=GEARKIT_BLEND_PATH):
    """
    Appends ZSE_Gear_ToolBelt, seats it around the waist between mixamorig:Hips and
    mixamorig:Spine, applies closest_point_on_mesh clearance push strictly around the
    belt zone (keeping hanging hammer rigid & straight!), and binds via Multi-Bone
    DATA_TRANSFER. Returns belt_obj.
    """
    belt = append_gearkit_asset("ZSE_Gear_ToolBelt", blend_path=kit_blend)
    hips = Vector(rig.data.bones["mixamorig:Hips"].head_local)
    spine = Vector(rig.data.bones["mixamorig:Spine"].head_local)
    z_belt = hips.z * 0.50 + spine.z * 0.50

    waist_verts = [v.co for v in suit_obj.data.vertices if z_belt - 0.05 <= v.co.z <= z_belt + 0.05 and abs(v.co.x) < 0.28]
    if not waist_verts:
        waist_verts = [v.co for v in body_ref.data.vertices if z_belt - 0.05 <= v.co.z <= z_belt + 0.05 and abs(v.co.x) < 0.28]

    min_x, max_x = min(p.x for p in waist_verts), max(p.x for p in waist_verts)
    min_y, max_y = min(p.y for p in waist_verts), max(p.y for p in waist_verts)
    cx = 0.5 * (min_x + max_x)
    cy = 0.5 * (min_y + max_y)
    half_w = max(0.145, 0.5 * (max_x - min_x))
    half_d = max(0.112, 0.5 * (max_y - min_y))

    sx = (half_w * 1.04) / 0.198
    sy = (half_d * 1.06) / 0.160
    s_z = 0.5 * (sx + sy)

    for v in belt.data.vertices:
        v.co.x = cx + v.co.x * sx
        v.co.y = cy + v.co.y * sy
        v.co.z = z_belt + v.co.z * s_z
    belt.data.update()

    # Push belt & pouch inner walls outside coveralls; spare lower hanging hammer tip so handle stays straight
    _push_mesh_outside_ref(belt, suit_obj, min_clear=0.0040, z_min=z_belt - 0.18, z_max=z_belt + 0.08)
    bind_multi_bone_weights(belt, suit_obj, rig, smooth_iters=2, smooth_factor=0.45)
    return belt


# ---------------------------------------------------------------------------
# Studio Cycles Preview Contact Sheet Renderer (Zero PIL — pure bpy + numpy!)
# ---------------------------------------------------------------------------

def render_gearkit_preview(out_png_path, blend_path=GEARKIT_BLEND_PATH):
    """
    Renders a crisp 3x2 studio Cycles contact sheet inspecting all 5 GearKit assets:
      [0] SurvivalPack 3/4 Back+Bedroll   [1] SurvivalPack Side+Strap/Tag   [2] PackHarness 3/4
      [3] Beanie 3/4 Cuff+Crown           [4] PlateCarrierL3 Front 3/4      [5] PlateCarrier Back + CoopPatch
    """
    abs_blend = os.path.abspath(blend_path)
    if not os.path.exists(abs_blend):
        raise FileNotFoundError(f"Missing GearKit blend: {abs_blend}")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    with bpy.data.libraries.load(abs_blend, link=False) as (data_from, data_to):
        data_to.objects = [n for n in GEARKIT_ASSET_NAMES if n in data_from.objects]

    loaded = {}
    for o in data_to.objects:
        if o is not None:
            bpy.context.collection.objects.link(o)
            o.hide_render = True
            loaded[o.name] = o

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.render.image_settings.file_format = "PNG"

    world = bpy.data.worlds.new("GearKitStudio")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.11, 0.125, 0.145, 1.0)
        bg.inputs["Strength"].default_value = 0.9

    def add_area(name, loc, target, energy, size, color):
        ld = bpy.data.lights.new(name, "AREA")
        ld.energy = energy
        ld.size = size
        ld.color = color
        lo = bpy.data.objects.new(name, ld)
        scene.collection.objects.link(lo)
        lo.location = Vector(loc)
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        return lo

    l_key = add_area("Key", (0.9, -1.0, 1.1), (0, 0, 0), 42.0, 1.0, (1.0, 0.95, 0.88))
    l_fill = add_area("Fill", (-1.1, -0.7, 0.5), (0, 0, 0), 22.0, 1.4, (0.78, 0.87, 1.0))
    l_rim = add_area("Rim", (-0.6, 1.1, 0.9), (0, 0, 0), 34.0, 0.9, (0.90, 0.95, 1.0))

    cam_d = bpy.data.cameras.new("PreviewCam")
    cam_d.lens = 55.0
    cam = bpy.data.objects.new("PreviewCam", cam_d)
    scene.collection.objects.link(cam)
    scene.camera = cam

    tw, th = 640, 560
    scene.render.resolution_x = tw
    scene.render.resolution_y = th

    # (obj_name, view_dir, dist_mul, title) — 3x3 sheet inspecting all 4 Zombie v3 assets + Viktor sanity check
    panels = [
        ("ZSE_Gear_RiotHelmet",   Vector((0.58, -1.00, 0.22)), 2.35, "RiotHelmet_Front"),
        ("ZSE_Gear_RiotHelmet",   Vector((0.68,  1.00, 0.26)), 2.35, "RiotHelmet_Back"),
        ("ZSE_Gear_RiotVest",     Vector((0.54, -1.00, 0.24)), 2.30, "RiotVest_Front"),
        ("ZSE_Gear_RiotVest",     Vector((0.64,  1.00, 0.26)), 2.30, "RiotVest_Back"),
        ("ZSE_Gear_WorkHarness",  Vector((0.56, -1.00, 0.24)), 2.30, "WorkHarness_Front"),
        ("ZSE_Gear_WorkHarness",  Vector((0.62,  1.00, 0.26)), 2.30, "WorkHarness_Back"),
        ("ZSE_Gear_ToolBelt",     Vector((0.55, -1.00, 0.30)), 2.25, "ToolBelt_Front"),
        ("ZSE_Gear_ToolBelt",     Vector((1.00, -0.18, 0.20)), 2.25, "ToolBelt_HammerSide"),
        ("ZSE_Gear_SurvivalPack", Vector((0.72,  1.00, 0.42)), 2.25, "Pack_SanityCheck"),
    ]

    tmp_dir = os.path.dirname(os.path.abspath(out_png_path))
    os.makedirs(tmp_dir, exist_ok=True)
    tiles = []
    for idx, (oname, vdir, dmul, tag) in enumerate(panels):
        for o in loaded.values():
            o.hide_render = (o.name != oname)
        obj = loaded[oname]
        pts = [v.co for v in obj.data.vertices]
        mn = Vector((min(c.x for c in pts), min(c.y for c in pts), min(c.z for c in pts)))
        mx = Vector((max(c.x for c in pts), max(c.y for c in pts), max(c.z for c in pts)))
        center = (mn + mx) * 0.5
        span = max(mx.x - mn.x, mx.y - mn.y, mx.z - mn.z)
        dist = max(0.08, span * dmul)

        # Reposition lights around the asset proportionally (vital for 7.5cm patch macro!)
        l_key.location = center + Vector((dist * 1.4, -dist * 1.5, dist * 1.6))
        l_key.rotation_euler = (center - l_key.location).to_track_quat("-Z", "Y").to_euler()
        l_key.data.energy = 38.0 * (dist * dist)
        l_key.data.size = dist * 1.8

        l_fill.location = center + Vector((-dist * 1.7, -dist * 0.9, dist * 0.8))
        l_fill.rotation_euler = (center - l_fill.location).to_track_quat("-Z", "Y").to_euler()
        l_fill.data.energy = 20.0 * (dist * dist)
        l_fill.data.size = dist * 2.2

        l_rim.location = center + Vector((-dist * 0.8, dist * 1.6, dist * 1.2))
        l_rim.rotation_euler = (center - l_rim.location).to_track_quat("-Z", "Y").to_euler()
        l_rim.data.energy = 30.0 * (dist * dist)
        l_rim.data.size = dist * 1.6

        cam.location = center + vdir.normalized() * dist
        cam.rotation_euler = (center - cam.location).to_track_quat("-Z", "Y").to_euler()
        cam_d.clip_start = max(0.002, dist * 0.05)
        cam_d.clip_end = max(10.0, dist * 20.0)

        tile_p = os.path.join(tmp_dir, f"_gearkit_tile_{idx}_{tag}.png")
        scene.render.filepath = tile_p
        bpy.ops.render.render(write_still=True)

        img = bpy.data.images.load(tile_p)
        buf = np.empty(tw * th * 4, dtype=np.float32)
        img.pixels.foreach_get(buf)
        tiles.append(buf.reshape((th, tw, 4)).copy())
        bpy.data.images.remove(img)
        try:
            os.remove(tile_p)
        except OSError:
            pass

    # Assemble 3x3 sheet (Blender image rows are bottom-to-top!)
    pad = 4
    cols, rows = 3, 3
    sw = cols * tw + (cols - 1) * pad
    sh = rows * th + (rows - 1) * pad
    sheet = np.full((sh, sw, 4), (0.06, 0.07, 0.08, 1.0), dtype=np.float32)
    for idx, tile in enumerate(tiles):
        r = (rows - 1) - (idx // cols)
        c = idx % cols
        y0 = r * (th + pad)
        x0 = c * (tw + pad)
        sheet[y0:y0 + th, x0:x0 + tw, :] = tile

    out_img = bpy.data.images.new("_GearKitPreviewSheet", width=sw, height=sh, alpha=True)
    out_img.pixels.foreach_set(sheet.ravel())
    abs_out = os.path.abspath(out_png_path)
    out_img.filepath_raw = abs_out
    out_img.file_format = "PNG"
    out_img.save(filepath=abs_out)
    bpy.data.images.remove(out_img)
    print(f"[GEARKIT PREVIEW] Saved contact sheet {abs_out} ({sw}x{sh})")
    return abs_out


# ---------------------------------------------------------------------------
# CLI Entry Point
# ---------------------------------------------------------------------------

def _parse_cli_args():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = []
    parser = argparse.ArgumentParser(description="ZSE Character GearKit v3 Builder")
    parser.add_argument("--build-kit", action="store_true", help="Rebuild ZSE_CharacterGearKit.blend")
    parser.add_argument("--out", default=GEARKIT_BLEND_PATH, help="Output .blend path")
    parser.add_argument("--preview", default="", help="Render 3x2 Cycles contact sheet PNG to this path")
    return parser.parse_args(argv)


if __name__ == "__main__":
    args = _parse_cli_args()
    if args.build_kit:
        build_gearkit_blend(out_path=args.out)
    if args.preview:
        render_gearkit_preview(out_png_path=args.preview, blend_path=args.out)
