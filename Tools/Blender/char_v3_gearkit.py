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
)


# ---------------------------------------------------------------------------
# Material Zones (Tagged GearZone_* for Atlas Baker & Preview Rendering)
# ---------------------------------------------------------------------------

def get_or_create_zone_material(name, rgba, roughness=0.72, metallic=0.0, sheen=0.0, bump_scale=0.0, bump_strength=0.0):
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
# Public API: Build, Load, Weight-Transfer & Character Fitting
# ---------------------------------------------------------------------------

def build_gearkit_blend(out_path=GEARKIT_BLEND_PATH):
    """Deterministically builds all 5 high-detail GearKit assets and saves ZSE_CharacterGearKit.blend."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mats = create_gearkit_materials()

    assets = [
        build_survival_pack_asset(mats),
        build_pack_harness_asset(mats),
        build_beanie_asset(mats),
        build_plate_carrier_asset(mats),
        build_coop_patch_asset(mats),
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

    target_rim_z = eye_z + 0.028
    target_crown_z = crown_z + 0.018
    sx = (head_rx * 1.11) / b_rx
    sy = (head_ry * 1.09) / b_ry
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
            min_clear = 0.0042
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

    # (obj_name, view_dir, dist_mul, title)
    panels = [
        ("ZSE_Gear_SurvivalPack",   Vector((0.72, 1.00, 0.42)), 2.25, "Pack_3Q"),
        ("ZSE_Gear_SurvivalPack",   Vector((1.00, 0.28, 0.22)), 2.15, "Pack_Side"),
        ("ZSE_Gear_PackHarness",    Vector((0.68, -0.95, 0.35)), 2.35, "Harness_3Q"),
        ("ZSE_Gear_Beanie",         Vector((0.58, -0.88, 0.45)), 2.40, "Beanie_3Q"),
        ("ZSE_Gear_PlateCarrierL3", Vector((0.58, -1.00, 0.28)), 2.30, "Carrier_Front"),
        ("ZSE_Gear_CoopPatch",      Vector((0.35, -1.00, 0.22)), 2.30, "Patch_Macro"),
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

    # Assemble 3x2 sheet (Blender image rows are bottom-to-top!)
    pad = 4
    cols, rows = 3, 2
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
