"""
ZSE POI V6 Shared Blender 5.0 Architecture Library (STRICTLY EXPORT-FREE)
==========================================================================
Shared procedural building shell & architectural detail builder for all
six sector generators (`build_poi_v6_sector01.py` .. `06.py`).

Design Guarantees:
  - Coordinate convention matches Blender -> Unity export
    (`axis_forward='-Z', axis_up='Y', bake_space_transform=True`):
      Blender (bx, by, bz) -> Unity (-bx, +bz, -by)
      Inverse: u2b(ux, uy, uz) -> (-ux, -uz, uy)
      Unity +X = Blender -X, Unity +Z = Blender -Y, Unity +Y = Blender +Z
  - Every `bmesh.ops.bevel(...)` passes explicit `profile=0.5` (Blender 5.0).
  - Outward normals enforced via `bmesh.ops.recalc_face_normals`.
  - World-space Box UVs (`texel_scale=0.5`, i.e. 1 UV tile = 2.0 m) across
    all walls, floors, ceilings, roofs, and architectural details.
  - Linear inverted vertex colors `"Col"` = `(1 - grime, 1 - moss, 1 - wear, 1.0)`
    matching `ZSE/EnvironmentPBR` v2.
  - Strictly export-free: no hardcoded output asset literals anywhere in this
    module; `export_poi_v6_fbx(objs, filepath)` accepts `filepath` purely as a
    caller-supplied parameter.
"""

from __future__ import annotations

import json
import math
import os
import random
from typing import Callable, Dict, Iterable, List, Optional, Sequence, Set, Tuple

import bmesh
import bpy
from mathutils import Matrix, Vector

# ---------------------------------------------------------------------------
# Grid & Contract Constants (1:1 with WorldCompilerEditor.cs)
# ---------------------------------------------------------------------------

DIR_INFO: Dict[str, Tuple[int, int, float]] = {
    "N": (0, 1, 180.0),
    "E": (1, 0, 270.0),
    "S": (0, -1, 0.0),
    "W": (-1, 0, 90.0),
}
OPPOSITE_DIR: Dict[str, str] = {"N": "S", "S": "N", "E": "W", "W": "E"}

DOOR_CLEAR_W: float = 1.50   # Exact clear doorway width (m)
DOOR_CLEAR_H: float = 2.38   # Exact clear doorway height (m)
PORTAL_2CELL_W: float = 3.50     # Exact clear 2-cell grand portal width (m)
PORTAL_2CELL_H_MAX: float = 2.85 # Max clear 2-cell grand portal height (m)
DEFAULT_TEXEL_SCALE: float = 0.5  # 1 UV tile = 2.0 m

CANONICAL_ROOF_KINDS: Dict[str, str] = {
    "gable": "Gable",
    "hip": "Hip",
    "flat": "Flat",
    "mansard": "Mansard",
    "shed": "Shed",
    "sawtooth": "Sawtooth",
    "tent": "Tent",
    "greenhouse": "Greenhouse",
    "bunker": "Bunker",
    "spire": "Spire",
}

WINDOW_STYLES = (
    "standard",
    "ribbon_clinic",
    "storefront",
    "gothic_arch",
    "round_arch_rail",
    "clerestory_gym",
    "panoramic_tower",
    "industrial_grid",
    "bunker_slit",
    "tent_flap",
    "greenhouse_full",
)

# ---------------------------------------------------------------------------
# Unity <-> Blender Coordinate & Rotation Math
# ---------------------------------------------------------------------------

# Matrix mapping Unity local (ux, uy, uz) -> Blender (bx, by, bz) = (-ux, -uz, uy)
# Exact inverse of Blender FBX Export (axis_forward='-Z', axis_up='Y', bake_space_transform=True)
# which maps Blender (bx, by, bz) -> Unity (-bx, +bz, -by).
# Determinant = -1 in Blender, canceling Unity's RH->LH FBX import mirror (net det = +1).
_M_U2B = Matrix((
    (-1.0, 0.0, 0.0),
    (0.0, 0.0, -1.0),
    (0.0, 1.0, 0.0),
))
_M_U2B_T = _M_U2B.transposed()


def u2b(ux: float, uy: float, uz: float) -> Vector:
    """Convert Unity local coordinates (X right, Y up, Z north) to Blender."""
    return Vector((-ux, -uz, uy))


def b2u(bx: float, by: float, bz: float) -> Tuple[float, float, float]:
    """Inverse of u2b: convert Blender (bx, by, bz) back to Unity (ux, uy, uz)."""
    return (-bx, bz, -by)


def _unity_rot_matrix(rx_deg: float = 0.0, ry_deg: float = 0.0, rz_deg: float = 0.0) -> Matrix:
    """Exact Unity left-handed Euler (Z, then X, then Y) 3x3 rotation matrix."""
    rx = math.radians(rx_deg)
    ry = math.radians(ry_deg)
    rz = math.radians(rz_deg)

    cx, sx = math.cos(rx), math.sin(rx)
    cy, sy = math.cos(ry), math.sin(ry)
    cz, sz = math.cos(rz), math.sin(rz)

    # Unity left-handed axis rotations:
    #   +Y curls +Z -> +X, +X curls +Y -> +Z, +Z curls +X -> +Y
    r_y = Matrix((
        (cy, 0.0, sy),
        (0.0, 1.0, 0.0),
        (-sy, 0.0, cy),
    ))
    r_x = Matrix((
        (1.0, 0.0, 0.0),
        (0.0, cx, -sx),
        (0.0, sx, cx),
    ))
    r_z = Matrix((
        (cz, -sz, 0.0),
        (sz, cz, 0.0),
        (0.0, 0.0, 1.0),
    ))
    return r_y @ r_x @ r_z


def _unity_rot_to_blender(rx_deg: float = 0.0, ry_deg: float = 0.0, rz_deg: float = 0.0) -> Matrix:
    """Similarity transform mapping Unity Euler rotation directly into Blender space."""
    if abs(rx_deg) < 1e-6 and abs(ry_deg) < 1e-6 and abs(rz_deg) < 1e-6:
        return Matrix.Identity(3)
    return _M_U2B @ _unity_rot_matrix(rx_deg, ry_deg, rz_deg) @ _M_U2B_T


def _face_dir_basis(face_dir: str | float) -> Tuple[Vector, Vector, Vector]:
    """Return Unity-space (right, up, out_normal) orthonormal basis for a facade direction."""
    if isinstance(face_dir, (int, float)):
        a = math.radians(float(face_dir))
        out_n = Vector((math.sin(a), 0.0, math.cos(a)))
    else:
        d = str(face_dir).upper()
        if d == "N":
            out_n = Vector((0.0, 0.0, 1.0))
        elif d == "S":
            out_n = Vector((0.0, 0.0, -1.0))
        elif d == "E":
            out_n = Vector((1.0, 0.0, 0.0))
        elif d == "W":
            out_n = Vector((-1.0, 0.0, 0.0))
        else:
            out_n = Vector((0.0, 0.0, 1.0))
    up = Vector((0.0, 1.0, 0.0))
    # Viewer looking at the face (-out_n) has viewer-right = up x out_n
    # Check N (0,0,1): up x out_n = (1,0,0)? Wait:
    # For N viewer faces -Z, viewer's right is -X = (-1,0,0) = out_n x up!
    right = out_n.cross(up).normalized()
    return right, up, out_n


def _face_dir_yaw(face_dir: str | float) -> float:
    """Unity Y-rotation (degrees) aligning local +Z to face_dir."""
    if isinstance(face_dir, (int, float)):
        return float(face_dir)
    d = str(face_dir).upper()
    return {"N": 0.0, "E": 90.0, "S": 180.0, "W": 270.0}.get(d, 0.0)


def sign_atlas_uv_rect(slot_index: int, cols: int = 2, rows: int = 4, pad_u: float = 0.008, pad_v: float = 0.015) -> Tuple[float, float, float, float]:
    """Return inset (u0, v0, u1, v1) for an 8-slot 2x4 signage atlas (slot 0 = top-left)."""
    slot = max(0, min(cols * rows - 1, int(slot_index)))
    col = slot % cols
    row_top = slot // cols
    row_bot = (rows - 1) - row_top
    u0 = col / float(cols) + pad_u
    u1 = (col + 1) / float(cols) - pad_u
    v0 = row_bot / float(rows) + pad_v
    v1 = (row_bot + 1) / float(rows) - pad_v
    return (u0, v0, u1, v1)


# ---------------------------------------------------------------------------
# Scene & Material Preview Helpers
# ---------------------------------------------------------------------------

def clear_scene() -> None:
    """Reset Blender to a completely empty scene."""
    bpy.ops.wm.read_factory_settings(use_empty=True)


def _infer_preview_material_props(name: str) -> Tuple[Tuple[float, float, float, float], float, float, float, Tuple[float, float, float]]:
    """Heuristic (rgba, roughness, metallic, transmission, emission_rgb) for Blender viewport/lookdev."""
    nl = name.lower()
    emit = (0.0, 0.0, 0.0)
    if "emissive" in nl:
        if "redcross" in nl or "red" in nl:
            emit = (0.95, 0.12, 0.10)
        elif "amber" in nl:
            emit = (0.98, 0.62, 0.14)
        elif "cyan" in nl:
            emit = (0.20, 0.85, 0.92)
        elif "green" in nl:
            emit = (0.18, 0.88, 0.36)
        elif "cool" in nl:
            emit = (0.76, 0.86, 1.00)
        else:
            emit = (1.00, 0.86, 0.64)
        return ((emit[0], emit[1], emit[2], 1.0), 0.25, 0.0, 0.0, emit)
    if "glass" in nl:
        if "stained" in nl:
            return ((0.36, 0.48, 0.66, 0.55), 0.12, 0.0, 0.68, emit)
        if "frosted" in nl:
            return ((0.74, 0.78, 0.80, 0.72), 0.38, 0.0, 0.52, emit)
        if "tinted" in nl:
            return ((0.22, 0.28, 0.34, 0.55), 0.08, 0.0, 0.72, emit)
        return ((0.64, 0.74, 0.78, 0.38), 0.06, 0.0, 0.82, emit)
    if "copperpatina" in nl:
        return ((0.36, 0.54, 0.48, 1.0), 0.52, 0.65, 0.0, emit)
    if "rust" in nl:
        return ((0.36, 0.22, 0.14, 1.0), 0.72, 0.68, 0.0, emit)
    if any(k in nl for k in ("metaldark", "steeltruss", "grating", "doormetal")):
        return ((0.20, 0.22, 0.24, 1.0), 0.44, 0.82, 0.0, emit)
    if any(k in nl for k in ("metalzinc", "galvanized", "alucobond", "chemalu", "stainless", "frameanodized", "standingseam", "medtech", "railsteel", "isocontainer", "petrolsteel")):
        if "petrol" in nl:
            return ((0.18, 0.34, 0.38, 1.0), 0.42, 0.72, 0.0, emit)
        return ((0.52, 0.55, 0.58, 1.0), 0.38, 0.78, 0.0, emit)
    if "emsred" in nl or "accentred" in nl:
        return ((0.66, 0.16, 0.14, 1.0), 0.42, 0.12, 0.0, emit)
    if "accentyellow" in nl or "hazard" in nl:
        return ((0.80, 0.64, 0.16, 1.0), 0.52, 0.08, 0.0, emit)
    if "accentgreen" in nl:
        return ((0.20, 0.44, 0.28, 1.0), 0.48, 0.06, 0.0, emit)
    if "accentblue" in nl:
        return ((0.20, 0.36, 0.56, 1.0), 0.48, 0.08, 0.0, emit)
    if "clinker" in nl:
        return ((0.44, 0.24, 0.19, 1.0), 0.82, 0.0, 0.0, emit)
    if "sandstone" in nl:
        return ((0.68, 0.60, 0.48, 1.0), 0.84, 0.0, 0.0, emit)
    if "quarrystone" in nl or "flagstone" in nl:
        return ((0.42, 0.41, 0.39, 1.0), 0.86, 0.0, 0.0, emit)
    if "slate" in nl or "bitumen" in nl or "roofmembrane" in nl or "chemroof" in nl:
        return ((0.24, 0.25, 0.27, 1.0), 0.72, 0.08, 0.0, emit)
    if "olive" in nl:
        return ((0.33, 0.36, 0.25, 1.0), 0.88, 0.0, 0.0, emit)
    if "tent" in nl:
        return ((0.76, 0.74, 0.68, 1.0), 0.88, 0.0, 0.0, emit)
    if "tarred" in nl:
        return ((0.20, 0.16, 0.13, 1.0), 0.82, 0.0, 0.0, emit)
    if any(k in nl for k in ("parquet", "wood", "timber", "dock", "plank", "door")):
        return ((0.46, 0.34, 0.23, 1.0), 0.64, 0.0, 0.0, emit)
    if "framewhite" in nl or "ceiling" in nl or "sterile" in nl or "hygiene" in nl or "waterlab" in nl:
        return ((0.84, 0.84, 0.81, 1.0), 0.48, 0.0, 0.0, emit)
    if any(k in nl for k in ("plaster", "putz", "stationplaster", "acousticlab")):
        return ((0.76, 0.73, 0.67, 1.0), 0.88, 0.0, 0.0, emit)
    if any(k in nl for k in ("concrete", "plinth", "stair", "bunker", "blast", "epoxy", "terrazzo", "linoleum")):
        return ((0.48, 0.48, 0.46, 1.0), 0.78, 0.0, 0.0, emit)
    return ((0.54, 0.54, 0.52, 1.0), 0.72, 0.0, 0.0, emit)


def _find_baked_texture(mat_name: str, suffix: str) -> Optional[str]:
    """Locate optional baked POI_V6 PNG texture under Assets/_Project/Art/Textures/POI_V6/."""
    parts = mat_name.split("_")
    if len(parts) < 4 or parts[0] != "Mat" or parts[1] != "POI":
        return None
    sec = parts[2]
    base_name = "_".join(parts[3:])
    if base_name == "SignAtlas":
        rel = os.path.join("Assets", "_Project", "Art", "Textures", "POI_V6", sec, f"T_POI_{sec}_Signs_Albedo.png")
    else:
        rel = os.path.join("Assets", "_Project", "Art", "Textures", "POI_V6", sec, f"T_POI_{sec}_{base_name}_{suffix}.png")
    root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    p = os.path.join(root, rel)
    return p if os.path.isfile(p) else None


def get_or_create_v6_material(name: str) -> bpy.types.Material:
    """Create or reuse a Blender preview material carrying the exact Unity slot name."""
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat
    rgba, rough, metal, trans, emit = _infer_preview_material_props(name)
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    if bsdf is not None:
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal
        if trans > 0.0 and "Transmission Weight" in bsdf.inputs:
            bsdf.inputs["Transmission Weight"].default_value = trans
            bsdf.inputs["IOR"].default_value = 1.50
            if "Alpha" in bsdf.inputs:
                bsdf.inputs["Alpha"].default_value = rgba[3]
        if max(emit) > 0.0 and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (emit[0], emit[1], emit[2], 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = 3.2

        alb_path = _find_baked_texture(name, "Albedo")
        if alb_path and trans == 0.0:
            tex = nt.nodes.new("ShaderNodeTexImage")
            tex.image = bpy.data.images.load(alb_path, check_existing=True)
            tex.image.colorspace_settings.name = "sRGB"
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        nrm_path = _find_baked_texture(name, "Normal")
        if nrm_path and trans == 0.0 and "SignAtlas" not in name:
            tex_n = nt.nodes.new("ShaderNodeTexImage")
            tex_n.image = bpy.data.images.load(nrm_path, check_existing=True)
            tex_n.image.colorspace_settings.name = "Non-Color"
            nrm = nt.nodes.new("ShaderNodeNormalMap")
            nrm.inputs["Strength"].default_value = 0.85
            nt.links.new(tex_n.outputs["Color"], nrm.inputs["Color"])
            nt.links.new(nrm.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


# ---------------------------------------------------------------------------
# Sub-Mesh Bucket Container
# ---------------------------------------------------------------------------

class _MeshBucket:
    """Accumulates geometry in Blender space with material slots, UVs, and linear Col."""

    def __init__(self, name: str):
        self.name = name
        self.bm = bmesh.new()
        self.uv_layer = self.bm.loops.layers.uv.verify()
        self.col_layer = self.bm.loops.layers.float_color.new("_vc_lin")
        self.mat_to_idx: Dict[str, int] = {}
        self.idx_to_mat: List[str] = []

    def mat_index(self, mat_name: str) -> int:
        idx = self.mat_to_idx.get(mat_name)
        if idx is None:
            idx = len(self.idx_to_mat)
            self.mat_to_idx[mat_name] = idx
            self.idx_to_mat.append(mat_name)
        return idx

    def is_empty(self) -> bool:
        return len(self.bm.faces) == 0

    def to_object(self, collection: Optional[bpy.types.Collection] = None) -> Optional[bpy.types.Object]:
        if self.is_empty():
            self.bm.free()
            return None
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)

        # Capture linear vertex colors before converting and dropping temp layer
        saved_cols: List[Tuple[float, float, float, float]] = []
        for f in self.bm.faces:
            for l in f.loops:
                c = l[self.col_layer]
                saved_cols.append((float(c[0]), float(c[1]), float(c[2]), float(c[3])))
        self.bm.loops.layers.float_color.remove(self.col_layer)

        mesh = bpy.data.meshes.new(self.name + "_Mesh")
        self.bm.to_mesh(mesh)
        self.bm.free()

        for mat_name in self.idx_to_mat:
            mesh.materials.append(get_or_create_v6_material(mat_name))

        col_attr = mesh.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
        li = 0
        for poly in mesh.polygons:
            poly.use_smooth = False
            for loop_idx in poly.loop_indices:
                if li < len(saved_cols):
                    col_attr.data[loop_idx].color = saved_cols[li]
                else:
                    col_attr.data[loop_idx].color = (1.0, 1.0, 1.0, 1.0)
                li += 1
        mesh.color_attributes.active_color = col_attr
        mesh.color_attributes.render_color_index = list(mesh.color_attributes).index(col_attr)

        obj = bpy.data.objects.new(self.name, mesh)
        target_col = collection if collection is not None else bpy.context.collection
        target_col.objects.link(obj)
        return obj


# ---------------------------------------------------------------------------
# 2D Greedy Maximal Rectangle Decomposition (for L/U/T roof layouts)
# ---------------------------------------------------------------------------

def decompose_occupied_rects(occupied_grid: List[List[bool]]) -> List[Tuple[int, int, int, int]]:
    """Decompose a 2D boolean mask [z][x] into non-overlapping rectangles (x0, z0, x1, z1) exclusive."""
    gd = len(occupied_grid)
    if gd == 0:
        return []
    gw = len(occupied_grid[0])
    used = [[False] * gw for _ in range(gd)]
    rects: List[Tuple[int, int, int, int]] = []

    while True:
        best_area = 0
        best_rect = None
        for z0 in range(gd):
            for x0 in range(gw):
                if not occupied_grid[z0][x0] or used[z0][x0]:
                    continue
                max_w = gw - x0
                for z1 in range(z0 + 1, gd + 1):
                    w = 0
                    while w < max_w and occupied_grid[z1 - 1][x0 + w] and not used[z1 - 1][x0 + w]:
                        w += 1
                    if w == 0:
                        break
                    max_w = w
                    area = w * (z1 - z0)
                    if area > best_area:
                        best_area = area
                        best_rect = (x0, z0, x0 + w, z1)
        if best_rect is None:
            break
        x0, z0, x1, z1 = best_rect
        for z in range(z0, z1):
            for x in range(x0, x1):
                used[z][x] = True
        rects.append(best_rect)
    return rects


# ---------------------------------------------------------------------------
# Vertex Weathering Helper (linear inverted mask: 1 - grime, 1 - moss, 1 - wear)
# ---------------------------------------------------------------------------

def _eval_vc_linear(
    ux: float,
    uy: float,
    uz: float,
    ny: float,
    mode: str,
    base_y: float,
    top_y: float,
    grime: Optional[float] = None,
    moss: Optional[float] = None,
    wear: Optional[float] = None,
    vc_override: Optional[Tuple[float, float, float]] = None,
) -> Tuple[float, float, float, float]:
    if vc_override is not None:
        return (
            max(0.0, min(1.0, vc_override[0])),
            max(0.0, min(1.0, vc_override[1])),
            max(0.0, min(1.0, vc_override[2])),
            1.0,
        )
    g = 0.0
    m = 0.0
    w = 0.0
    if mode == "ext_wall":
        if uy < base_y + 0.90:
            t = max(0.0, min(1.0, 1.0 - max(0.0, uy - base_y) / 0.90))
            m = 0.48 * (t * t)
            g = max(g, 0.34 * t)
        if uy > top_y - 0.65:
            t = max(0.0, min(1.0, (uy - (top_y - 0.65)) / 0.65))
            g = max(g, 0.42 * (t * t))
    elif mode == "int_wall":
        if uy < base_y + 0.38:
            t = max(0.0, min(1.0, 1.0 - max(0.0, uy - base_y) / 0.38))
            g = 0.16 * t
    elif mode == "plinth":
        if uy < 0.02:
            t = min(1.0, max(0.0, (0.02 - uy) / 1.2))
            m = 0.52 * (0.35 + 0.65 * t)
            g = 0.44 * (0.35 + 0.65 * t)
        if ny > 0.6:
            w = 0.28
    elif mode == "roof":
        g = 0.22 if ny > 0.3 else 0.32
        m = 0.20 if ny > 0.45 else 0.06
        w = 0.10
    elif mode == "trim":
        if ny > 0.55:
            g = 0.24
            m = 0.16
        elif ny < -0.55:
            g = 0.52
        else:
            w = 0.26
    elif mode == "floor":
        g = 0.08
    elif mode == "detail":
        g = 0.16
        w = 0.16

    if grime is not None:
        g = grime
    if moss is not None:
        m = moss
    if wear is not None:
        w = wear

    return (
        max(0.0, min(1.0, 1.0 - g)),
        max(0.0, min(1.0, 1.0 - m)),
        max(0.0, min(1.0, 1.0 - w)),
        1.0,
    )


# ---------------------------------------------------------------------------
# Main Builder Class
# ---------------------------------------------------------------------------

class PoiV6Builder:
    """Builds multi-bucket POI V6 building geometry directly from a building JSON."""

    def __init__(self, building_json_path: str, sector_code: str, palette: Optional[Dict[str, str]] = None):
        self.json_path = os.path.abspath(building_json_path)
        with open(self.json_path, "r", encoding="utf-8") as f:
            self.data = json.load(f)

        self.sector_code = sector_code.upper()
        self.palette: Dict[str, str] = dict(palette or {})
        self.building_id: str = self.data.get("buildingId", os.path.splitext(os.path.basename(self.json_path))[0])
        self.display_name: str = self.data.get("displayName", self.building_id)
        self.gw: int = int(self.data["gridWidth"])
        self.gd: int = int(self.data["gridDepth"])
        self.cs: float = float(self.data.get("gridCellSizeMeters", 2.0))
        self.fh: float = float(self.data.get("floorHeightMeters", 3.5))
        self.ox: float = -self.gw * self.cs * 0.5
        self.oz: float = -self.gd * self.cs * 0.5
        self.front_side: str = str(self.data.get("worldPlacement", {}).get("frontSide", "S")).upper()
        self.rooms: Dict[str, dict] = self.data.get("rooms", {})
        self.floors: List[dict] = sorted(self.data.get("floors", []), key=lambda fl: int(fl["floorIndex"]))
        self.stairs: List[dict] = list(self.data.get("stairs", []))
        self.total_height: float = max(1, len(self.floors)) * self.fh

        # Map floorIndex -> floor dict, tiles, roomGrid, openings, full opening meta & 2-cell portal side
        self.floor_by_idx: Dict[int, dict] = {int(fl["floorIndex"]): fl for fl in self.floors}
        self.openings_by_floor: Dict[int, Dict[Tuple[int, int, str], str]] = {}
        self.opening_meta_by_floor: Dict[int, Dict[Tuple[int, int, str], dict]] = {}
        self.portal_side_by_floor: Dict[int, Dict[Tuple[int, int, str], str]] = {}
        for fl in self.floors:
            fi = int(fl["floorIndex"])
            op_map: Dict[Tuple[int, int, str], str] = {}
            meta_map: Dict[Tuple[int, int, str], dict] = {}
            pgroups: Dict[str, List[Tuple[int, int, str, str, dict]]] = {}
            for op in fl.get("openings", []):
                ox, oz = int(op["x"]), int(op["z"])
                dr = str(op["dir"]).upper()
                kind = str(op["kind"]).upper()
                op_map[(ox, oz, dr)] = kind
                meta_map[(ox, oz, dr)] = dict(op)
                if dr in DIR_INFO and kind in ("D_INT", "OPEN"):
                    dx, dz, _ = DIR_INFO[dr]
                    nx, nz = ox + dx, oz + dz
                    if 0 <= nx < self.gw and 0 <= nz < self.gd:
                        meta_map.setdefault((nx, nz, OPPOSITE_DIR[dr]), dict(op))
                pg = op.get("portalGroup")
                if isinstance(pg, str) and pg.strip():
                    pgroups.setdefault(pg.strip(), []).append((ox, oz, dr, kind, dict(op)))

            portal_sides: Dict[Tuple[int, int, str], str] = {}
            for _, members in pgroups.items():
                if len(members) != 2:
                    continue
                (x1, z1, d1, k1, _), (x2, z2, d2, k2, _) = members
                if d1 != d2 or d1 not in DIR_INFO or k1 != k2 or k1 not in ("D_EXT", "D_INT", "OPEN"):
                    continue
                is_adj = (abs(x1 - x2) + abs(z1 - z2) == 1) and (
                    (d1 in ("N", "S") and z1 == z2) or (d1 in ("E", "W") and x1 == x2)
                )
                if not is_adj:
                    continue
                right_d, _, _ = _face_dir_basis(d1)
                proj = (x2 - x1) * right_d.x + (z2 - z1) * right_d.z
                s1, s2 = ("neg", "pos") if proj > 0.0 else ("pos", "neg")
                portal_sides[(x1, z1, d1)] = s1
                portal_sides[(x2, z2, d2)] = s2
                if k1 in ("D_INT", "OPEN"):
                    dx, dz, _ = DIR_INFO[d1]
                    nx1, nz1 = x1 + dx, z1 + dz
                    nx2, nz2 = x2 + dx, z2 + dz
                    if (
                        0 <= nx1 < self.gw and 0 <= nz1 < self.gd
                        and 0 <= nx2 < self.gw and 0 <= nz2 < self.gd
                    ):
                        opp = OPPOSITE_DIR[d1]
                        right_opp, _, _ = _face_dir_basis(opp)
                        proj_opp = (nx2 - nx1) * right_opp.x + (nz2 - nz1) * right_opp.z
                        ns1, ns2 = ("neg", "pos") if proj_opp > 0.0 else ("pos", "neg")
                        portal_sides.setdefault((nx1, nz1, opp), ns1)
                        portal_sides.setdefault((nx2, nz2, opp), ns2)

            self.openings_by_floor[fi] = op_map
            self.opening_meta_by_floor[fi] = meta_map
            self.portal_side_by_floor[fi] = portal_sides

        # Exact stairTopRunEdges matching WorldCompilerEditor.cs
        self.stair_top_run_edges: Dict[int, Set[Tuple[int, int, int, int]]] = {}
        for st in self.stairs:
            f_from = int(st["fromFloor"])
            run_cells = st.get("runCells") or []
            tc = st.get("topLandingCell") or []
            if not run_cells or len(tc) < 2:
                continue
            lx, lz = int(run_cells[-1][0]), int(run_cells[-1][1])
            tx, tz = int(tc[0]), int(tc[1])
            if abs(tx - lx) + abs(tz - lz) != 1:
                continue
            es = self.stair_top_run_edges.setdefault(f_from, set())
            es.add((lx, lz, tx, tz))
            es.add((tx, tz, lx, lz))

        # Deterministic per-building RNG for minor natural variation (board angles, shards)
        seed_val = 0
        for ch in self.building_id:
            seed_val = (seed_val * 131 + ord(ch)) & 0xFFFFFFFF
        self.rng = random.Random(seed_val)

        # Sub-mesh buckets & floor/ceiling tracking for Z-fighting-free STAIR_VOID trim & grids
        self.buckets: Dict[str, _MeshBucket] = {}
        self._floor_slab_thick_by_floor: Dict[int, float] = {}
        self._ceil_bottom_by_floor: Dict[int, float] = {}
        self._omitted_ceiling_cells: Set[Tuple[int, int, int]] = set()
        self._double_height_rooms_any: Set[str] = set()
        self._double_height_rooms_by_floor: Set[Tuple[int, str]] = set()
        self._double_height_cells: Set[Tuple[int, int, int]] = set()
        self._omit_top_ceiling: bool = False

    def mat(self, key: str, fallback: Optional[str] = None) -> str:
        """Resolve palette key or return canonical Mat_POI_<S>_<key>."""
        if key.startswith("Mat_POI_"):
            return key
        if key in self.palette:
            return self.palette[key]
        if fallback is not None:
            return fallback
        return f"Mat_POI_{self.sector_code}_{key}"

    def _bucket(self, name: str) -> _MeshBucket:
        b = self.buckets.get(name)
        if b is None:
            b = _MeshBucket(name)
            self.buckets[name] = b
        return b

    def cell_center(self, x: int, z: int) -> Tuple[float, float]:
        """Unity local (cx, cz) center of grid cell (x, z)."""
        return (self.ox + (x + 0.5) * self.cs, self.oz + (z + 0.5) * self.cs)

    def edge_center(self, x: int, z: int, direction: str) -> Tuple[float, float]:
        """Unity local (ex, ez) midpoint of edge (x, z, direction)."""
        dx, dz, _ = DIR_INFO[direction.upper()]
        return (self.ox + (x + 0.5 + dx * 0.5) * self.cs, self.oz + (z + 0.5 + dz * 0.5) * self.cs)

    def floor_y(self, floor_idx: int) -> float:
        return floor_idx * self.fh

    def tile_at(self, floor_idx: int, x: int, z: int) -> str:
        fl = self.floor_by_idx.get(floor_idx)
        if fl is None or x < 0 or x >= self.gw or z < 0 or z >= self.gd:
            return "0"
        return str(fl["tiles"][z][x])

    def room_at(self, floor_idx: int, x: int, z: int) -> str:
        fl = self.floor_by_idx.get(floor_idx)
        if fl is None or x < 0 or x >= self.gw or z < 0 or z >= self.gd:
            return ""
        return str(fl["roomGrid"][z][x])

    def room_type(self, room_id: str) -> str:
        info = self.rooms.get(room_id)
        return str(info.get("roomType", room_id)) if info else room_id

    def bounds_xz(self, floor_idx: Optional[int] = None) -> Tuple[float, float, float, float]:
        """Tight Unity-space (min_x, max_x, min_z, max_z) over occupied cells."""
        target_floors = [floor_idx] if floor_idx is not None else [int(fl["floorIndex"]) for fl in self.floors]
        min_x, max_x = 1e9, -1e9
        min_z, max_z = 1e9, -1e9
        for fi in target_floors:
            for z in range(self.gd):
                for x in range(self.gw):
                    if self.tile_at(fi, x, z) != "0":
                        cx, cz = self.cell_center(x, z)
                        min_x = min(min_x, cx - self.cs * 0.5)
                        max_x = max(max_x, cx + self.cs * 0.5)
                        min_z = min(min_z, cz - self.cs * 0.5)
                        max_z = max(max_z, cz + self.cs * 0.5)
        if min_x > max_x:
            return (self.ox, -self.ox, self.oz, -self.oz)
        return (min_x, max_x, min_z, max_z)

    def _effective_room_id(self, floor_idx: int, x: int, z: int) -> str:
        rid = self.room_at(floor_idx, x, z)
        if rid:
            return rid
        for dr, (dx, dz, _) in DIR_INFO.items():
            nrid = self.room_at(floor_idx, x + dx, z + dz)
            if nrid:
                return nrid
        return ""

    # -----------------------------------------------------------------------
    # Primitive Merging (temp bmesh -> bucket bmesh with box UVs + linear Col)
    # -----------------------------------------------------------------------

    def _merge_temp_bm(
        self,
        bucket_name: str,
        src_bm: bmesh.types.BMesh,
        mat_name: str,
        uv_scale: float = DEFAULT_TEXEL_SCALE,
        vc_mode: str = "clean",
        base_y: float = 0.0,
        top_y: Optional[float] = None,
        grime: Optional[float] = None,
        moss: Optional[float] = None,
        wear: Optional[float] = None,
        vc_override: Optional[Tuple[float, float, float]] = None,
    ) -> None:
        if len(src_bm.faces) == 0:
            src_bm.free()
            return
        bmesh.ops.recalc_face_normals(src_bm, faces=src_bm.faces)
        bkt = self._bucket(bucket_name)
        m_idx = bkt.mat_index(mat_name)
        ty = top_y if top_y is not None else self.total_height

        v_map = {}
        for v in src_bm.verts:
            v_map[v.index] = bkt.bm.verts.new(v.co)

        for f in src_bm.faces:
            try:
                nf = bkt.bm.faces.new([v_map[v.index] for v in f.verts])
            except ValueError:
                continue
            nf.material_index = m_idx
            nf.normal_update()
            n_b = nf.normal
            # Convert normal back to Unity space for world-meter triplanar box UV projection
            nu_x, nu_y, nu_z = b2u(n_b.x, n_b.y, n_b.z)
            ax, ay, az = abs(nu_x), abs(nu_y), abs(nu_z)
            for l in nf.loops:
                co = l.vert.co
                ux, uy, uz = b2u(co.x, co.y, co.z)
                if ay >= ax and ay >= az:
                    u, v = ux * uv_scale, uz * uv_scale
                elif ax >= ay and ax >= az:
                    u, v = uz * uv_scale, uy * uv_scale
                else:
                    u, v = ux * uv_scale, uy * uv_scale
                l[bkt.uv_layer].uv = (u, v)
                l[bkt.col_layer] = _eval_vc_linear(
                    ux, uy, uz, nu_y, vc_mode, base_y, ty,
                    grime=grime, moss=moss, wear=wear, vc_override=vc_override,
                )
        src_bm.free()

    def add_box_unity(
        self,
        bucket: str,
        cx: float,
        cy: float,
        cz: float,
        sx: float,
        sy: float,
        sz: float,
        mat_name: str,
        rot_y_deg: float = 0.0,
        rot_x_deg: float = 0.0,
        rot_z_deg: float = 0.0,
        bevel: float = 0.0,
        uv_scale: float = DEFAULT_TEXEL_SCALE,
        vc_mode: str = "clean",
        base_y: float = 0.0,
        top_y: Optional[float] = None,
        grime: Optional[float] = None,
        moss: Optional[float] = None,
        wear: Optional[float] = None,
        vc: Optional[Tuple[float, float, float]] = None,
    ) -> None:
        """Add an oriented box defined in Unity local meters."""
        if sx < 1e-4 or sy < 1e-4 or sz < 1e-4:
            return
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        # Note Unity (sx, sy, sz) maps to Blender (sx, sz, sy) before rotation
        bmesh.ops.scale(bm, vec=Vector((sx, sz, sy)), verts=bm.verts)
        if bevel > 1e-4:
            max_bev = min(sx, sy, sz) * 0.28
            bmesh.ops.bevel(
                bm,
                geom=list(bm.edges),
                offset=min(bevel, max_bev),
                segments=1,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
        rot_m = _unity_rot_to_blender(rot_x_deg, ry_deg=rot_y_deg, rz_deg=rot_z_deg)
        xf = Matrix.Translation(u2b(cx, cy, cz)) @ rot_m.to_4x4()
        bmesh.ops.transform(bm, matrix=xf, verts=bm.verts)
        self._merge_temp_bm(
            bucket, bm, mat_name, uv_scale=uv_scale, vc_mode=vc_mode,
            base_y=base_y, top_y=top_y, grime=grime, moss=moss, wear=wear, vc_override=vc,
        )

    def add_cyl_unity(
        self,
        bucket: str,
        cx: float,
        cy: float,
        cz: float,
        radius: float,
        height: float,
        mat_name: str,
        segs: int = 16,
        rot_x_deg: float = 0.0,
        rot_y_deg: float = 0.0,
        rot_z_deg: float = 0.0,
        radius_top: Optional[float] = None,
        cap_ends: bool = True,
        bevel: float = 0.0,
        uv_scale: float = DEFAULT_TEXEL_SCALE,
        vc_mode: str = "detail",
        base_y: float = 0.0,
        top_y: Optional[float] = None,
    ) -> None:
        """Add a cylinder or cone centered at (cx, cy, cz) with axis along Unity +Y."""
        r2 = radius if radius_top is None else max(0.0, radius_top)
        if height < 1e-4 or (radius < 1e-4 and r2 < 1e-4):
            return
        bm = bmesh.new()
        bmesh.ops.create_cone(
            bm,
            cap_ends=cap_ends,
            cap_tris=False,
            segments=max(3, int(segs)),
            radius1=max(0.0, radius),
            radius2=r2,
            depth=height,
        )
        if bevel > 1e-4 and r2 > 1e-4 and radius > 1e-4:
            cap_edges = [
                e for e in bm.edges
                if len(e.link_faces) == 2 and abs(e.link_faces[0].normal.dot(e.link_faces[1].normal)) < 0.5
            ]
            if cap_edges:
                bmesh.ops.bevel(
                    bm,
                    geom=cap_edges,
                    offset=min(bevel, min(radius, r2, height) * 0.25),
                    segments=1,
                    profile=0.5,
                    affect="EDGES",
                    clamp_overlap=True,
                )
        rot_m = _unity_rot_to_blender(rot_x_deg, ry_deg=rot_y_deg, rz_deg=rot_z_deg)
        xf = Matrix.Translation(u2b(cx, cy, cz)) @ rot_m.to_4x4()
        bmesh.ops.transform(bm, matrix=xf, verts=bm.verts)
        self._merge_temp_bm(bucket, bm, mat_name, uv_scale=uv_scale, vc_mode=vc_mode, base_y=base_y, top_y=top_y)

    def add_prism_unity(
        self,
        bucket: str,
        base_pts_xz: Sequence[Tuple[float, float]],
        y0: float,
        y1: float,
        mat_name: str,
        uv_scale: float = DEFAULT_TEXEL_SCALE,
        vc_mode: str = "roof",
    ) -> None:
        """Extrude any 2D Unity XZ polygon from y0 to y1 as a solid closed prism."""
        if len(base_pts_xz) < 3 or abs(y1 - y0) < 1e-4:
            return
        ya, yb = min(y0, y1), max(y0, y1)
        bm = bmesh.new()
        v_bot = [bm.verts.new(u2b(px, ya, pz)) for (px, pz) in base_pts_xz]
        v_top = [bm.verts.new(u2b(px, yb, pz)) for (px, pz) in base_pts_xz]
        n = len(base_pts_xz)
        try:
            f_bot = bm.faces.new(list(reversed(v_bot)))
            f_top = bm.faces.new(v_top)
            for i in range(n):
                j = (i + 1) % n
                bm.faces.new([v_bot[i], v_bot[j], v_top[j], v_top[i]])
            if n > 4:
                bmesh.ops.triangulate(bm, faces=[f_bot, f_top])
        except ValueError:
            bm.free()
            return
        self._merge_temp_bm(bucket, bm, mat_name, uv_scale=uv_scale, vc_mode=vc_mode, base_y=ya, top_y=yb)

    def add_quad_unity(
        self,
        bucket: str,
        p0: Tuple[float, float, float],
        p1: Tuple[float, float, float],
        p2: Tuple[float, float, float],
        p3: Tuple[float, float, float],
        mat_name: str,
        uvs: Optional[Sequence[Tuple[float, float]]] = None,
        uv_scale: float = DEFAULT_TEXEL_SCALE,
        out_normal_hint: Optional[Tuple[float, float, float]] = None,
        vc: Tuple[float, float, float] = (1.0, 1.0, 1.0),
        double_sided: bool = False,
    ) -> None:
        """Add a single quad (or double-sided quad) with optional explicit UVs and outward winding check."""
        pts_u = [p0, p1, p2, p3]
        uv_list = list(uvs) if uvs is not None else None

        if out_normal_hint is not None:
            bp0, bp1, bp2 = u2b(*pts_u[0]), u2b(*pts_u[1]), u2b(*pts_u[2])
            fn = (bp1 - bp0).cross(bp2 - bp0)
            hn = u2b(*out_normal_hint)
            if fn.dot(hn) < 0.0:
                pts_u = [pts_u[0], pts_u[3], pts_u[2], pts_u[1]]
                if uv_list is not None:
                    uv_list = [uv_list[0], uv_list[3], uv_list[2], uv_list[1]]

        bkt = self._bucket(bucket)
        m_idx = bkt.mat_index(mat_name)

        def _emit(pu: Sequence[Tuple[float, float, float]], uvl: Optional[Sequence[Tuple[float, float]]]) -> None:
            vs = [bkt.bm.verts.new(u2b(*pt)) for pt in pu]
            try:
                nf = bkt.bm.faces.new(vs)
            except ValueError:
                return
            nf.material_index = m_idx
            nf.normal_update()
            nb = nf.normal
            nu_x, nu_y, nu_z = b2u(nb.x, nb.y, nb.z)
            ax, ay, az = abs(nu_x), abs(nu_y), abs(nu_z)
            for idx_l, l in enumerate(nf.loops):
                if uvl is not None:
                    l[bkt.uv_layer].uv = uvl[idx_l]
                else:
                    ux, uy, uz = pu[idx_l]
                    if ay >= ax and ay >= az:
                        l[bkt.uv_layer].uv = (ux * uv_scale, uz * uv_scale)
                    elif ax >= ay and ax >= az:
                        l[bkt.uv_layer].uv = (uz * uv_scale, uy * uv_scale)
                    else:
                        l[bkt.uv_layer].uv = (ux * uv_scale, uy * uv_scale)
                l[bkt.col_layer] = (vc[0], vc[1], vc[2], 1.0)

        _emit(pts_u, uv_list)
        if double_sided:
            rev_u = [pts_u[0], pts_u[3], pts_u[2], pts_u[1]]
            rev_uv = [uv_list[0], uv_list[3], uv_list[2], uv_list[1]] if uv_list is not None else None
            _emit(rev_u, rev_uv)

    def add_tri_unity(
        self,
        bucket: str,
        p0: Tuple[float, float, float],
        p1: Tuple[float, float, float],
        p2: Tuple[float, float, float],
        mat_name: str,
        uv_scale: float = DEFAULT_TEXEL_SCALE,
        out_normal_hint: Optional[Tuple[float, float, float]] = None,
        vc: Tuple[float, float, float] = (1.0, 1.0, 1.0),
        double_sided: bool = False,
    ) -> None:
        """Add a triangle in Unity coordinates with optional outward normal alignment."""
        pts_u = [p0, p1, p2]
        if out_normal_hint is not None:
            fn = (u2b(*pts_u[1]) - u2b(*pts_u[0])).cross(u2b(*pts_u[2]) - u2b(*pts_u[0]))
            if fn.dot(u2b(*out_normal_hint)) < 0.0:
                pts_u = [pts_u[0], pts_u[2], pts_u[1]]

        bkt = self._bucket(bucket)
        m_idx = bkt.mat_index(mat_name)

        def _emit(pu: Sequence[Tuple[float, float, float]]) -> None:
            vs = [bkt.bm.verts.new(u2b(*pt)) for pt in pu]
            try:
                nf = bkt.bm.faces.new(vs)
            except ValueError:
                return
            nf.material_index = m_idx
            nf.normal_update()
            nb = nf.normal
            nu_x, nu_y, nu_z = b2u(nb.x, nb.y, nb.z)
            ax, ay, az = abs(nu_x), abs(nu_y), abs(nu_z)
            for idx_l, l in enumerate(nf.loops):
                ux, uy, uz = pu[idx_l]
                if ay >= ax and ay >= az:
                    l[bkt.uv_layer].uv = (ux * uv_scale, uz * uv_scale)
                elif ax >= ay and ax >= az:
                    l[bkt.uv_layer].uv = (uz * uv_scale, uy * uv_scale)
                else:
                    l[bkt.uv_layer].uv = (ux * uv_scale, uy * uv_scale)
                l[bkt.col_layer] = (vc[0], vc[1], vc[2], 1.0)

        _emit(pts_u)
        if double_sided:
            _emit([pts_u[0], pts_u[2], pts_u[1]])

    def add_beam_between_unity(
        self,
        bucket: str,
        p0: Tuple[float, float, float],
        p1: Tuple[float, float, float],
        width: float,
        height: float,
        mat_name: str,
        uv_scale: float = DEFAULT_TEXEL_SCALE,
        vc_mode: str = "detail",
        bevel: float = 0.0,
    ) -> None:
        """Connect two 3D Unity points with an oriented rectangular structural member."""
        v0 = Vector(p0)
        v1 = Vector(p1)
        delta = v1 - v0
        length = delta.length
        if length < 1e-4:
            return
        d = delta / length
        up_ref = Vector((0.0, 1.0, 0.0)) if abs(d.y) < 0.92 else Vector((1.0, 0.0, 0.0))
        side = d.cross(up_ref).normalized()
        up_n = side.cross(d).normalized()
        mid = (v0 + v1) * 0.5

        # Convert local orthonormal basis to Blender matrix directly (negate X for proper RH det=+1)
        bx_u = -u2b(side.x, side.y, side.z)
        by_u = u2b(d.x, d.y, d.z)
        bz_u = u2b(up_n.x, up_n.y, up_n.z)
        rot4 = Matrix((
            (bx_u.x, by_u.x, bz_u.x, 0.0),
            (bx_u.y, by_u.y, bz_u.y, 0.0),
            (bx_u.z, by_u.z, bz_u.z, 0.0),
            (0.0, 0.0, 0.0, 1.0),
        ))
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=Vector((width, length, height)), verts=bm.verts)
        if bevel > 1e-4:
            bmesh.ops.bevel(
                bm, geom=list(bm.edges),
                offset=min(bevel, min(width, height) * 0.25),
                segments=1, profile=0.5, affect="EDGES", clamp_overlap=True,
            )
        xf = Matrix.Translation(u2b(mid.x, mid.y, mid.z)) @ rot4
        bmesh.ops.transform(bm, matrix=xf, verts=bm.verts)
        self._merge_temp_bm(bucket, bm, mat_name, uv_scale=uv_scale, vc_mode=vc_mode)

    def add_arch_unity(
        self,
        bucket: str,
        cx: float,
        cy: float,
        cz: float,
        span: float,
        rise: float,
        depth: float,
        thickness: float,
        mat_name: str,
        style: str = "round",
        segs: int = 12,
        rot_y_deg: float = 0.0,
        uv_scale: float = DEFAULT_TEXEL_SCALE,
    ) -> None:
        """Build a 3D round, pointed gothic, or segmental voussoir arch ring (opening spans local X)."""
        hw = span * 0.5
        right, up, out_n = _face_dir_basis(rot_y_deg)
        # Convert yaw=0 -> arch plane normal along +Z
        center = Vector((cx, cy, cz))
        pts: List[Tuple[float, float]] = []
        if style == "gothic":
            half_segs = max(4, segs // 2)
            for i in range(half_segs + 1):
                t = i / float(half_segs)
                lx = -hw + hw * (1.0 - math.cos(t * math.pi * 0.5))
                ly = rise * math.sin(t * math.pi * 0.5)
                pts.append((lx, ly))
            for i in range(1, half_segs + 1):
                t = i / float(half_segs)
                lx = hw * math.sin(t * math.pi * 0.5)
                ly = rise * math.cos(t * math.pi * 0.5)
                pts.append((lx, ly))
        elif style == "segmental":
            n = max(6, segs)
            for i in range(n + 1):
                t = -1.0 + 2.0 * (i / float(n))
                lx = t * hw
                ly = rise * (1.0 - t * t)
                pts.append((lx, ly))
        else:  # round
            n = max(8, segs)
            for i in range(n + 1):
                ang = math.pi * (1.0 - i / float(n))
                pts.append((hw * math.cos(ang), rise * math.sin(ang)))

        for i in range(len(pts) - 1):
            p0 = center + right * pts[i][0] + up * pts[i][1]
            p1 = center + right * pts[i + 1][0] + up * pts[i + 1][1]
            self.add_beam_between_unity(
                bucket,
                (p0.x, p0.y, p0.z),
                (p1.x, p1.y, p1.z),
                width=depth,
                height=thickness,
                mat_name=mat_name,
                uv_scale=uv_scale,
                vc_mode="trim",
            )

    def add_sign_plaque_unity(
        self,
        cx: float,
        cy: float,
        cz: float,
        width: float,
        height: float,
        depth: float,
        face_dir: str | float,
        mat_name: str,
        uv_rect: Tuple[float, float, float, float] = (0.0, 0.0, 1.0, 1.0),
        frame_mat: Optional[str] = None,
        back_mat: Optional[str] = None,
    ) -> None:
        """Add an oriented UV-mapped enamel/metal signage plaque with right-side-up un-mirrored text."""
        right, up, out_n = _face_dir_basis(face_dir)
        yaw = _face_dir_yaw(face_dir)
        b_mat = back_mat or frame_mat or self.mat("MetalDark")

        # Solid backing plate (sits behind front graphic face)
        back_c = Vector((cx, cy, cz)) - out_n * (depth * 0.5)
        self.add_box_unity(
            "V6_Detail_NoCol", back_c.x, back_c.y, back_c.z,
            width, height, depth, b_mat, rot_y_deg=yaw, bevel=0.008, vc_mode="detail",
        )

        # Optional raised metal border frame around plaque perimeter
        if frame_mat:
            ft = 0.045
            fd = depth + 0.025
            fc = Vector((cx, cy, cz)) - out_n * (depth * 0.45)
            for sgn in (-1.0, 1.0):
                hp = fc + up * (sgn * (height * 0.5 + ft * 0.35))
                self.add_box_unity("V6_Detail_NoCol", hp.x, hp.y, hp.z, width + ft * 1.4, ft, fd, frame_mat, rot_y_deg=yaw, vc_mode="trim")
                vp = fc + right * (sgn * (width * 0.5 + ft * 0.35))
                self.add_box_unity("V6_Detail_NoCol", vp.x, vp.y, vp.z, ft, height + ft * 1.4, fd, frame_mat, rot_y_deg=yaw, vc_mode="trim")

        # Closed manifold graphic slab (0.028m deep) sitting proud of backing plate so
        # bmesh.ops.recalc_face_normals GUARANTEES 100% outward normals on all 4 directions!
        slab_d = 0.028
        c_front = Vector((cx, cy, cz)) + out_n * (slab_d + 0.004)
        c_back = Vector((cx, cy, cz)) + out_n * 0.004
        hw, hh = width * 0.5, height * 0.5
        u0, v0, u1, v1 = uv_rect

        bkt = self._bucket("V6_Detail_NoCol")
        m_sign = bkt.mat_index(mat_name)
        m_back = bkt.mat_index(b_mat)

        f_pts = [
            c_front - right * hw - up * hh,  # 0: BL
            c_front + right * hw - up * hh,  # 1: BR
            c_front + right * hw + up * hh,  # 2: TR
            c_front - right * hw + up * hh,  # 3: TL
        ]
        b_pts = [
            c_back - right * hw - up * hh,   # 0: BL
            c_back + right * hw - up * hh,   # 1: BR
            c_back + right * hw + up * hh,   # 2: TR
            c_back - right * hw + up * hh,   # 3: TL
        ]
        vf = [bkt.bm.verts.new(u2b(p.x, p.y, p.z)) for p in f_pts]
        vb = [bkt.bm.verts.new(u2b(p.x, p.y, p.z)) for p in b_pts]
        slab_center_b = u2b(*((c_front + c_back) * 0.5))

        def _make_oriented_face(verts_seq, mat_idx, uv_seq, col_rgba):
            seq = list(verts_seq)
            uvs_s = list(uv_seq) if uv_seq is not None else None
            try:
                nf = bkt.bm.faces.new(seq)
            except ValueError:
                return
            nf.normal_update()
            fc_b = nf.calc_center_median()
            if nf.normal.dot(fc_b - slab_center_b) < 0.0:
                bkt.bm.faces.remove(nf)
                seq.reverse()
                if uvs_s is not None:
                    uvs_s.reverse()
                try:
                    nf = bkt.bm.faces.new(seq)
                except ValueError:
                    return
                nf.normal_update()
            nf.material_index = mat_idx
            for idx_l, l in enumerate(nf.loops):
                l[bkt.uv_layer].uv = uvs_s[idx_l] if uvs_s is not None else (0.0, 0.0)
                l[bkt.col_layer] = col_rgba

        sign_vc = (0.98, 0.98, 0.96, 1.0)
        back_vc = (0.84, 0.84, 0.84, 1.0)
        # Front UV-mapped sign graphic face
        _make_oriented_face(
            [vf[0], vf[1], vf[2], vf[3]],
            m_sign,
            [(u0, v0), (u1, v0), (u1, v1), (u0, v1)],
            sign_vc,
        )
        # Back face + 4 welded side rims closing the manifold slab
        for side_verts in (
            [vb[0], vb[3], vb[2], vb[1]],
            [vb[0], vf[0], vf[3], vb[3]],
            [vb[1], vb[2], vf[2], vf[1]],
            [vb[0], vb[1], vf[1], vf[0]],
            [vb[3], vf[3], vf[2], vb[2]],
        ):
            _make_oriented_face(side_verts, m_back, None, back_vc)

    # -----------------------------------------------------------------------
    # JSON-Driven Building Shell Builders
    # -----------------------------------------------------------------------

    def build_floors(
        self,
        floor_mat_fn: Optional[Callable[[int, str, str], str]] = None,
        slab_thick: float = 0.12,
        solid_wall_mat: Optional[str] = None,
    ) -> None:
        """Build walkable floor slabs (`V6_Floor_Col`), SOLID under-stair blocks, and non-coplanar STAIR_VOID rim fascias."""
        fascia_mat = solid_wall_mat or self._default_int_wall_mat()
        for fl in self.floors:
            fi = int(fl["floorIndex"])
            self._floor_slab_thick_by_floor[fi] = float(slab_thick)
            fy = self.floor_y(fi)
            tiles = fl["tiles"]
            rgrid = fl["roomGrid"]
            stair_edges = self.stair_top_run_edges.get(max(0, fi - 1), set())
            for z in range(self.gd):
                for x in range(self.gw):
                    t = str(tiles[z][x])
                    if t in ("0", "STAIR_VOID"):
                        continue
                    cx, cz = self.cell_center(x, z)
                    rid = str(rgrid[z][x])
                    if t == "SOLID":
                        sh = max(0.5, self.fh - 0.18)
                        smat = solid_wall_mat or self._default_int_wall_mat()
                        self.add_box_unity(
                            "V6_IntWall_Col", cx, fy + sh * 0.5, cz,
                            self.cs - 0.20, sh, self.cs - 0.20,
                            smat, vc_mode="int_wall", base_y=fy, top_y=fy + sh,
                        )
                        continue
                    if floor_mat_fn is not None:
                        fmat = floor_mat_fn(fi, rid, self.room_type(rid))
                    else:
                        fmat = self.mat("TerrazzoFloor", self.mat("MetalDark"))
                    self.add_box_unity(
                        "V6_Floor_Col", cx, fy - slab_thick * 0.5, cz,
                        self.cs, slab_thick, self.cs,
                        fmat, vc_mode="floor", base_y=fy - slab_thick, top_y=fy,
                    )
                    # Non-coplanar STAIR_VOID rim fascia (Treppenloch-Stirnblende) on upper floors (fi >= 1)
                    # Prevents floor-slab parquet/terrazzo bleeding & Z-fighting along stairwell cutouts (#235).
                    if fi >= 1:
                        fascia_depth = max(0.22, float(slab_thick) + 0.10)
                        fascia_t = 0.028
                        for dr, (dx, dz, _) in DIR_INFO.items():
                            nx, nz = x + dx, z + dz
                            if not (0 <= nx < self.gw and 0 <= nz < self.gd):
                                continue
                            if str(tiles[nz][nx]) != "STAIR_VOID":
                                continue
                            is_arrival = (t == "STAIR_TOP") or ((x, z, nx, nz) in stair_edges)
                            ex, ez = self.edge_center(x, z, dr)
                            _, _, out_n = _face_dir_basis(dr)
                            yaw = _face_dir_yaw(dr)
                            top_y_f = fy - (0.008 if is_arrival else 0.002)
                            bot_y_f = fy - fascia_depth
                            fh_f = top_y_f - bot_y_f
                            # Offset +0.020m into STAIR_VOID so vertical face is strictly non-coplanar (>=0.015m)
                            # with both V6_Floor_Col and V6_Ceiling_Col edges!
                            fc = Vector((ex, bot_y_f + fh_f * 0.5, ez)) + out_n * (0.020 - fascia_t * 0.5 + 0.006)
                            self.add_box_unity(
                                "V6_IntWall_Col", fc.x, fc.y, fc.z,
                                self.cs + 0.044, fh_f, fascia_t,
                                fascia_mat, rot_y_deg=yaw, vc_mode="int_wall",
                                base_y=bot_y_f, top_y=top_y_f,
                            )

    def _default_int_wall_mat(self) -> str:
        for k in ("int_wall", "InteriorWall", "MineralPutzFine", "SterileWallPanels", "StationPlasterWall", "AcousticLabWall", "HistoricPlasterVault", "CleanroomCeiling"):
            if k in self.palette:
                return self.palette[k]
        return f"Mat_POI_{self.sector_code}_FrameWhite"

    def build_plinth(
        self,
        plinth_mat: Optional[str] = None,
        bottom_y: float = -1.65,
        top_y: float = -0.06,
        outset: float = 0.05,
    ) -> None:
        """Slope-safe foundation block strictly below F0 floor slab (`bottom_y .. -0.06m`) so NavMesh stays walkable."""
        pmat = plinth_mat or self.mat("Plinth")
        f0 = self.floor_by_idx.get(0)
        if f0 is None:
            return
        tiles = f0["tiles"]
        ops0 = self.openings_by_floor.get(0, {})
        # Hard cap at y = -0.06m so MarkNotWalkableNavMeshModifier on V6_Plinth_Col never overrides V6_Floor_Col (y=0.0)!
        safe_top = min(float(top_y), -0.06)
        core_h = safe_top - bottom_y
        core_cy = bottom_y + core_h * 0.5

        for z in range(self.gd):
            for x in range(self.gw):
                if str(tiles[z][x]) == "0":
                    continue
                cx, cz = self.cell_center(x, z)
                self.add_box_unity(
                    "V6_Plinth_Col", cx, core_cy, cz,
                    self.cs, core_h, self.cs,
                    pmat, vc_mode="plinth", base_y=bottom_y, top_y=safe_top,
                )
                # Exposed foundation skirt protruding slightly on exterior faces (strictly <= -0.06m!)
                for dr, (dx, dz, _) in DIR_INFO.items():
                    nx, nz = x + dx, z + dz
                    outside = nx < 0 or nx >= self.gw or nz < 0 or nz >= self.gd or str(tiles[nz][nx]) == "0"
                    if not outside:
                        continue
                    ex, ez = self.edge_center(x, z, dr)
                    local_top = safe_top
                    lh = local_top - bottom_y
                    lcy = bottom_y + lh * 0.5
                    depth_s = 0.16 + outset
                    if dr in ("N", "S"):
                        sgn = 1.0 if dr == "N" else -1.0
                        self.add_box_unity(
                            "V6_Plinth_Col", ex, lcy, ez + sgn * (0.08 + outset * 0.5),
                            self.cs + outset * 2.0, lh, depth_s,
                            pmat, vc_mode="plinth", base_y=bottom_y, top_y=local_top,
                        )
                    else:
                        sgn = 1.0 if dr == "E" else -1.0
                        self.add_box_unity(
                            "V6_Plinth_Col", ex + sgn * (0.08 + outset * 0.5), lcy, ez,
                            depth_s, lh, self.cs + outset * 2.0,
                            pmat, vc_mode="plinth", base_y=bottom_y, top_y=local_top,
                        )

    def build_ceilings(
        self,
        ceil_mat_fn: Optional[Callable[[int, str, str], str]] = None,
        double_height_rooms: Optional[Iterable] = None,
        double_height_cells: Optional[Set[Tuple[int, int, int]]] = None,
        omit_top_ceiling: bool = False,
        slab_thick: float = 0.14,
    ) -> None:
        """Build ceiling slabs (`V6_Ceiling_Col`), honoring STAIR_VOID and double-height rooms."""
        dh_rooms_any: Set[str] = set()
        dh_rooms_by_floor: Set[Tuple[int, str]] = set()
        if double_height_rooms:
            for item in double_height_rooms:
                if isinstance(item, tuple) and len(item) == 2:
                    dh_rooms_by_floor.add((int(item[0]), str(item[1])))
                else:
                    dh_rooms_any.add(str(item))
        dh_cells = set(double_height_cells or ())
        self._double_height_rooms_any = set(dh_rooms_any)
        self._double_height_rooms_by_floor = set(dh_rooms_by_floor)
        self._double_height_cells = set(dh_cells)
        self._omit_top_ceiling = bool(omit_top_ceiling)
        top_fi = max(int(fl["floorIndex"]) for fl in self.floors) if self.floors else 0

        for fl in self.floors:
            fi = int(fl["floorIndex"])
            if omit_top_ceiling and fi == top_fi:
                continue
            fy = self.floor_y(fi)
            next_fl = self.floor_by_idx.get(fi + 1)
            next_tiles = next_fl["tiles"] if next_fl is not None else None
            if next_fl is not None:
                # Strictly separate V6_Ceiling_Col below V6_Floor_Col on fi+1 (zero coplanar top/side Z-fighting!)
                upper_slab = self._floor_slab_thick_by_floor.get(fi + 1, 0.14)
                y_top = fy + self.fh - upper_slab - 0.008
                eff_thick = max(0.06, min(float(slab_thick), 0.08))
                y_bot = y_top - eff_thick
            else:
                eff_thick = float(slab_thick)
                y_bot = fy + self.fh - eff_thick
                y_top = fy + self.fh
            cy = 0.5 * (y_bot + y_top)
            self._ceil_bottom_by_floor[fi] = y_bot
            tiles = fl["tiles"]
            rgrid = fl["roomGrid"]

            for z in range(self.gd):
                for x in range(self.gw):
                    t = str(tiles[z][x])
                    if t in ("0", "SOLID"):
                        self._omitted_ceiling_cells.add((fi, x, z))
                        continue
                    if next_tiles is not None and str(next_tiles[z][x]) == "STAIR_VOID":
                        self._omitted_ceiling_cells.add((fi, x, z))
                        continue
                    rid = str(rgrid[z][x])
                    if (fi, x, z) in dh_cells:
                        self._omitted_ceiling_cells.add((fi, x, z))
                        continue
                    if fi < top_fi and (rid in dh_rooms_any or (fi, rid) in dh_rooms_by_floor):
                        self._omitted_ceiling_cells.add((fi, x, z))
                        continue
                    if ceil_mat_fn is not None:
                        cmat = ceil_mat_fn(fi, rid, self.room_type(rid))
                    else:
                        cmat = self.mat("AcousticCeiling", self._default_int_wall_mat())
                    cx, cz = self.cell_center(x, z)
                    self.add_box_unity(
                        "V6_Ceiling_Col", cx, cy, cz,
                        self.cs, eff_thick, self.cs,
                        cmat, vc_mode="int_wall", base_y=fy, top_y=fy + self.fh,
                    )

    # -----------------------------------------------------------------------
    # Exterior Wall Engine (11 window profiles + exact 1.50x2.38m D_EXT)
    # -----------------------------------------------------------------------

    def _window_profile_spec(self, style: str, fh: float) -> Tuple[float, float, float, float, int, int, str]:
        """Return (win_w, sill_h, win_h, recess, cols, rows, arch_mode)."""
        s = style.lower()
        if s == "ribbon_clinic":
            return (1.84, 1.00, min(1.30, fh - 1.55), 0.16, 2, 1, "rect")
        if s == "storefront":
            return (1.76, 0.14, min(2.58, fh - 0.60), 0.22, 2, 1, "rect")
        if s == "gothic_arch":
            return (1.14, 0.96, min(fh - 1.48, 3.30), 0.22, 2, 3, "gothic")
        if s == "round_arch_rail":
            return (1.36, 0.90, min(fh - 1.42, 2.55), 0.20, 3, 3, "round")
        if s == "clerestory_gym":
            sh = max(1.90, fh - 1.28)
            return (1.82, sh, min(0.84, fh - sh - 0.24), 0.14, 3, 1, "rect")
        if s == "panoramic_tower":
            return (1.88, 0.36, max(1.40, fh - 0.90), 0.12, 2, 2, "rect")
        if s == "industrial_grid":
            return (1.64, 0.96, min(1.92, fh - 1.38), 0.18, 4, 3, "rect")
        if s == "bunker_slit":
            return (1.42, 1.46, 0.38, 0.28, 3, 1, "rect")
        if s == "tent_flap":
            return (1.46, 0.65, min(1.45, fh - 1.15), 0.06, 1, 1, "rect")
        if s == "greenhouse_full":
            return (1.88, 0.22, max(1.60, fh - 0.56), 0.08, 3, 3, "rect")
        # standard
        return (1.18, 0.92, min(1.42, fh - 1.38), 0.18, 2, 2, "rect")

    def _emit_wall_bay_segment(
        self,
        ex: float,
        ez: float,
        tangent: Vector,
        out_n: Vector,
        u0: float,
        u1: float,
        y0: float,
        y1: float,
        wt_ext: float,
        ext_mat: str,
        int_mat: str,
        yaw: float,
        floor_base_y: float,
        floor_top_y: float,
        uv_scale: float,
    ) -> None:
        """Emit split outer/inner wall piece spanning local tangent [u0..u1], height [y0..y1]."""
        w = u1 - u0
        h = y1 - y0
        if w < 1e-3 or h < 1e-3:
            return
        um = (u0 + u1) * 0.5
        ym = (y0 + y1) * 0.5
        t_ext = wt_ext * 0.60
        t_int = wt_ext - t_ext
        c_ext = Vector((ex, ym, ez)) + tangent * um + out_n * (wt_ext * 0.5 - t_ext * 0.5)
        c_int = Vector((ex, ym, ez)) + tangent * um - out_n * (wt_ext * 0.5 - t_int * 0.5)
        self.add_box_unity(
            "V6_ExtWall_Col", c_ext.x, c_ext.y, c_ext.z,
            w, h, t_ext, ext_mat, rot_y_deg=yaw,
            uv_scale=uv_scale, vc_mode="ext_wall", base_y=floor_base_y, top_y=floor_top_y,
        )
        self.add_box_unity(
            "V6_ExtWall_Col", c_int.x, c_int.y, c_int.z,
            w, h, t_int, int_mat, rot_y_deg=yaw,
            uv_scale=uv_scale, vc_mode="int_wall", base_y=floor_base_y, top_y=floor_top_y,
        )

    def _build_window_unit(
        self,
        ex: float,
        ez: float,
        tangent: Vector,
        out_n: Vector,
        fy: float,
        win_w: float,
        sill_h: float,
        win_h: float,
        wt_ext: float,
        recess: float,
        cols: int,
        rows: int,
        arch_mode: str,
        style: str,
        op_kind: str,
        yaw: float,
        frame_mat: str,
        sill_mat: str,
        lintel_mat: str,
        glass_mat: str,
        wood_board_mat: str,
        ext_mat: str,
    ) -> None:
        """Build deep recessed window sill, lintel, profiled frame, mullions, glazing, shards or boards."""
        y_bot = fy + sill_h
        y_top = y_bot + win_h
        ym = (y_bot + y_top) * 0.5
        glass_off = wt_ext * 0.5 - min(recess, wt_ext - 0.06)
        fr_d = 0.075
        fr_t = 0.055 if style != "greenhouse_full" else 0.036

        # Exterior sloped sill with drip projection (except tent flap & bunker gets thick steel plate)
        if style == "tent_flap":
            roll_c = Vector((ex, y_top + 0.06, ez)) + out_n * (wt_ext * 0.5 + 0.05)
            self.add_cyl_unity(
                "V6_Detail_NoCol", roll_c.x, roll_c.y, roll_c.z,
                0.075, win_w + 0.14, ext_mat, segs=10,
                rot_z_deg=90.0, rot_y_deg=yaw, vc_mode="detail",
            )
            gc = Vector((ex, ym, ez)) + out_n * glass_off
            if op_kind == "WIN_BROKEN":
                # Broken vinyl/window corners -> shards only in V6_Glass_NoCol so shots pass cleanly
                shard_positions = [(-0.34, -0.32, 0.24, 0.22), (0.34, 0.30, 0.26, 0.24), (-0.30, 0.32, 0.20, 0.18), (0.30, -0.34, 0.22, 0.16)]
                for sx_f, sy_f, sw, sh in shard_positions:
                    sp = gc + tangent * (sx_f * win_w) + Vector((0.0, sy_f * win_h, 0.0))
                    p0 = sp - tangent * (sw * 0.5) - Vector((0.0, sh * 0.5, 0.0))
                    p1 = sp + tangent * (sw * 0.5) - Vector((0.0, sh * 0.35, 0.0))
                    p2 = sp + tangent * (self.rng.uniform(-0.04, 0.04)) + Vector((0.0, sh * 0.55, 0.0))
                    self.add_tri_unity("V6_Glass_NoCol", (p0.x, p0.y, p0.z), (p1.x, p1.y, p1.z), (p2.x, p2.y, p2.z), glass_mat, double_sided=True)
            else:
                # Intact clear vinyl inset -> V6_Glass_Col
                self.add_box_unity("V6_Glass_Col", gc.x, gc.y, gc.z, win_w - 0.08, win_h - 0.08, 0.02, glass_mat, rot_y_deg=yaw)
            return

        if style == "bunker_slit":
            sill_c = Vector((ex, y_bot - 0.05, ez)) + out_n * (wt_ext * 0.12)
            self.add_box_unity("V6_ExtWall_Col", sill_c.x, sill_c.y, sill_c.z, win_w + 0.16, 0.10, wt_ext + 0.10, sill_mat, rot_y_deg=yaw, bevel=0.015, vc_mode="trim")
            head_c = Vector((ex, y_top + 0.05, ez)) + out_n * (wt_ext * 0.12)
            self.add_box_unity("V6_ExtWall_Col", head_c.x, head_c.y, head_c.z, win_w + 0.16, 0.10, wt_ext + 0.10, lintel_mat, rot_y_deg=yaw, bevel=0.015, vc_mode="trim")
            for sgn in (-1.0, 1.0):
                jc = Vector((ex, ym, ez)) + tangent * (sgn * (win_w * 0.5 + 0.04)) + out_n * (wt_ext * 0.08)
                self.add_box_unity("V6_ExtWall_Col", jc.x, jc.y, jc.z, 0.08, win_h, wt_ext + 0.08, sill_mat, rot_y_deg=yaw, bevel=0.01, vc_mode="trim")
        else:
            sill_proj = 0.09 if style != "storefront" else 0.06
            sill_c = Vector((ex, y_bot - 0.032, ez)) + out_n * (sill_proj * 0.5 + 0.02)
            self.add_box_unity(
                "V6_Detail_NoCol", sill_c.x, sill_c.y, sill_c.z,
                win_w + 0.14, 0.065, wt_ext + sill_proj, sill_mat,
                rot_y_deg=yaw, bevel=0.01, vc_mode="trim",
            )
            # Soldier / stone lintel header
            lin_h = 0.16 if style in ("standard", "round_arch_rail", "gothic_arch") else 0.10
            lin_c = Vector((ex, y_top + lin_h * 0.5, ez)) + out_n * (wt_ext * 0.5 - 0.04)
            self.add_box_unity(
                "V6_Detail_NoCol", lin_c.x, lin_c.y, lin_c.z,
                win_w + 0.18, lin_h, 0.12, lintel_mat,
                rot_y_deg=yaw, bevel=0.01, vc_mode="trim",
            )

        # Arch voussoir accent ring for gothic / round windows
        if arch_mode in ("gothic", "round"):
            arch_rise = min(0.45, win_h * 0.28)
            ac = Vector((ex, y_top - arch_rise * 0.65, ez)) + out_n * (wt_ext * 0.5 + 0.025)
            self.add_arch_unity(
                "V6_Detail_NoCol", ac.x, ac.y, ac.z,
                span=win_w + 0.08, rise=arch_rise, depth=0.14, thickness=0.12,
                mat_name=lintel_mat, style=arch_mode, segs=10, rot_y_deg=yaw,
            )

        # Outer frame jambs, head & sill bar
        fc = Vector((ex, ym, ez)) + out_n * glass_off
        for sgn in (-1.0, 1.0):
            jp = fc + tangent * (sgn * (win_w * 0.5 - fr_t * 0.5))
            self.add_box_unity("V6_Detail_NoCol", jp.x, jp.y, jp.z, fr_t, win_h, fr_d, frame_mat, rot_y_deg=yaw, vc_mode="detail")
            rp = fc + Vector((0.0, sgn * (win_h * 0.5 - fr_t * 0.5), 0.0))
            self.add_box_unity("V6_Detail_NoCol", rp.x, rp.y, rp.z, win_w, fr_t, fr_d, frame_mat, rot_y_deg=yaw, vc_mode="detail")

        # Mullions / transoms
        mul_t = 0.036 if style not in ("greenhouse_full", "panoramic_tower") else 0.028
        for c in range(1, max(1, cols)):
            frac = c / float(cols)
            mp = fc + tangent * (-win_w * 0.5 + frac * win_w)
            self.add_box_unity("V6_Detail_NoCol", mp.x, mp.y, mp.z, mul_t, win_h - fr_t * 2.0, fr_d * 0.72, frame_mat, rot_y_deg=yaw, vc_mode="detail")
        for r in range(1, max(1, rows)):
            frac = r / float(rows)
            tp = fc + Vector((0.0, -win_h * 0.5 + frac * win_h, 0.0))
            self.add_box_unity("V6_Detail_NoCol", tp.x, tp.y, tp.z, win_w - fr_t * 2.0, mul_t, fr_d * 0.72, frame_mat, rot_y_deg=yaw, vc_mode="detail")

        # Glazing / broken / boarded variants
        if op_kind == "WIN_BROKEN":
            # Corner jagged shards in V6_Glass_NoCol
            shard_positions = [(-0.34, -0.32, 0.24, 0.22), (0.34, 0.30, 0.26, 0.24), (-0.30, 0.32, 0.20, 0.18), (0.30, -0.34, 0.22, 0.16)]
            for sx_f, sy_f, sw, sh in shard_positions:
                sp = fc + tangent * (sx_f * win_w) + Vector((0.0, sy_f * win_h, 0.0))
                p0 = sp - tangent * (sw * 0.5) - Vector((0.0, sh * 0.5, 0.0))
                p1 = sp + tangent * (sw * 0.5) - Vector((0.0, sh * 0.35, 0.0))
                p2 = sp + tangent * (self.rng.uniform(-0.04, 0.04)) + Vector((0.0, sh * 0.55, 0.0))
                self.add_tri_unity("V6_Glass_NoCol", (p0.x, p0.y, p0.z), (p1.x, p1.y, p1.z), (p2.x, p2.y, p2.z), glass_mat, double_sided=True)
        else:
            # Intact glass pane (even behind boarded planks for realistic depth) -> V6_Glass_Col for ballistics & NavMesh (#236)
            self.add_box_unity("V6_Glass_Col", fc.x, fc.y, fc.z, max(0.08, win_w - fr_t * 1.6), max(0.08, win_h - fr_t * 1.6), 0.02, glass_mat, rot_y_deg=yaw)

        if op_kind == "WIN_BOARDED":
            plank_count = 5 if win_h >= 1.1 else 3
            for i in range(plank_count):
                t = (i + 0.5) / float(plank_count)
                py = y_bot + t * win_h
                tilt = self.rng.uniform(-9.0, 9.0)
                depth_jit = self.rng.uniform(0.0, 0.015)
                pc = Vector((ex, py, ez)) + out_n * (wt_ext * 0.5 + 0.032 + depth_jit)
                pw = win_w + self.rng.uniform(0.24, 0.38)
                self.add_box_unity(
                    "V6_Detail_NoCol", pc.x, pc.y, pc.z,
                    pw, 0.145, 0.032, wood_board_mat,
                    rot_y_deg=yaw, rot_z_deg=tilt, bevel=0.004, vc_mode="detail", grime=0.28, wear=0.30,
                )
                for n_sgn in (-1.0, 1.0):
                    np_pos = pc + tangent * (n_sgn * (win_w * 0.5 + 0.06)) + out_n * 0.018
                    self.add_box_unity("V6_Detail_NoCol", np_pos.x, np_pos.y, np_pos.z, 0.02, 0.02, 0.015, self.mat("MetalDark"), rot_y_deg=yaw)

    def build_exterior_walls(
        self,
        ext_mat_fn: Optional[Callable[[int, str, str], str]] = None,
        int_mat_fn: Optional[Callable[[int, str, str], str]] = None,
        wt_ext: float = 0.32,
        window_style: str = "standard",
        window_style_fn: Optional[Callable[[int, int, int, str, str], str]] = None,
        frame_mat: Optional[str] = None,
        sill_mat: Optional[str] = None,
        lintel_mat: Optional[str] = None,
        glass_mat: Optional[str] = None,
        wood_board_mat: Optional[str] = None,
        corner_pilasters: bool = True,
        parapet_height: float = 0.0,
        parapet_cap_mat: Optional[str] = None,
        uv_scale: float = DEFAULT_TEXEL_SCALE,
    ) -> None:
        """Build exterior walls with zero corner light-leaks, exact 1.50x2.38m doors, and 11 window styles."""
        fmat = frame_mat or self.mat("FrameWhite")
        smat = sill_mat or self.mat("Plinth")
        lmat = lintel_mat or smat
        gmat = glass_mat or self.mat("Glass_Clear")
        wmat = wood_board_mat or self.mat("WoodTrim")
        cmat = parapet_cap_mat or self.mat("MetalZinc")
        top_fi = max(int(fl["floorIndex"]) for fl in self.floors) if self.floors else 0

        # Precompute corner vertices across ALL floors (including diagonal occ==2 & 1G/2G step transitions!)
        # so double-height rooms and stepped roofs never leave a vertical corner seam.
        all_floor_corners: Set[Tuple[int, int]] = set()
        for fl_p in self.floors:
            tp = fl_p["tiles"]
            for z in range(self.gd):
                for x in range(self.gw):
                    if str(tp[z][x]) == "0":
                        continue
                    for vx, vz in ((x, z), (x + 1, z), (x, z + 1), (x + 1, z + 1)):
                        mask = [
                            0 <= vx + dx < self.gw and 0 <= vz + dz < self.gd and str(tp[vz + dz][vx + dx]) != "0"
                            for dx, dz in ((-1, -1), (0, -1), (0, 0), (-1, 0))
                        ]
                        occ = sum(mask)
                        is_diag = (occ == 2 and mask[0] == mask[2] and mask[0] != mask[1])
                        if occ in (1, 3) or is_diag:
                            all_floor_corners.add((vx, vz))

        for fl in self.floors:
            fi = int(fl["floorIndex"])
            fy = self.floor_y(fi)
            fy_top = fy + self.fh
            tiles = fl["tiles"]
            ops = self.openings_by_floor.get(fi, {})
            ops_meta = self.opening_meta_by_floor.get(fi, {})
            portal_sides = self.portal_side_by_floor.get(fi, {})

            # Track exterior corner vertices (vx, vz) for airtight non-overlapping corner piers on this floor
            corner_verts: Dict[Tuple[int, int], str] = {}
            for z in range(self.gd):
                for x in range(self.gw):
                    if str(tiles[z][x]) == "0":
                        continue
                    eff_rid = self._effective_room_id(fi, x, z)
                    em = ext_mat_fn(fi, eff_rid, self.room_type(eff_rid)) if ext_mat_fn else self.mat("TownClinker", self.mat("Plinth"))
                    for vx, vz in ((x, z), (x + 1, z), (x, z + 1), (x + 1, z + 1)):
                        mask = [
                            0 <= vx + dx < self.gw and 0 <= vz + dz < self.gd and str(tiles[vz + dz][vx + dx]) != "0"
                            for dx, dz in ((-1, -1), (0, -1), (0, 0), (-1, 0))
                        ]
                        occ = sum(mask)
                        is_diag = (occ == 2 and mask[0] == mask[2] and mask[0] != mask[1])
                        is_step_corner = (vx, vz) in all_floor_corners and occ < 4
                        if (occ in (1, 3) or is_diag or is_step_corner) and (vx, vz) not in corner_verts:
                            corner_verts[(vx, vz)] = em

            # Emit corner piers once per floor (zero Z-fighting, 100% light-tight corners!)
            for (vx, vz), em in corner_verts.items():
                px = self.ox + vx * self.cs
                pz = self.oz + vz * self.cs
                pier_w = wt_ext + (0.04 if corner_pilasters else 0.0)
                self.add_box_unity(
                    "V6_ExtWall_Col", px, fy + self.fh * 0.5, pz,
                    pier_w, self.fh, pier_w, em,
                    uv_scale=uv_scale, vc_mode="ext_wall", base_y=fy, top_y=fy_top,
                )
                if fi == top_fi and parapet_height > 0.01:
                    self.add_box_unity(
                        "V6_ExtWall_Col", px, fy_top + parapet_height * 0.5, pz,
                        pier_w, parapet_height, pier_w, em,
                        uv_scale=uv_scale, vc_mode="ext_wall", base_y=fy_top, top_y=fy_top + parapet_height,
                    )

            for z in range(self.gd):
                for x in range(self.gw):
                    if str(tiles[z][x]) == "0":
                        continue
                    eff_rid = self._effective_room_id(fi, x, z)
                    rtype = self.room_type(eff_rid)
                    em = ext_mat_fn(fi, eff_rid, rtype) if ext_mat_fn else self.mat("TownClinker", self.mat("Plinth"))
                    im = int_mat_fn(fi, eff_rid, rtype) if int_mat_fn else self._default_int_wall_mat()

                    for dr, (dx, dz, _) in DIR_INFO.items():
                        nx, nz = x + dx, z + dz
                        outside = nx < 0 or nx >= self.gw or nz < 0 or nz >= self.gd or str(tiles[nz][nx]) == "0"
                        if not outside:
                            continue

                        ex, ez = self.edge_center(x, z, dr)
                        right, _, out_n = _face_dir_basis(dr)
                        yaw = _face_dir_yaw(dr)
                        # Tangent endpoints in grid coordinates to trim cleanly against corner piers
                        if dr in ("N", "S"):
                            v_a = (x, z + (1 if dr == "N" else 0))
                            v_b = (x + 1, z + (1 if dr == "N" else 0))
                            # Check which end is +right vs -right
                            p_a = Vector((self.ox + v_a[0] * self.cs, 0.0, self.oz + v_a[1] * self.cs))
                            sign_a = (p_a - Vector((ex, 0.0, ez))).dot(right)
                            v_neg, v_pos = (v_a, v_b) if sign_a < 0 else (v_b, v_a)
                        else:
                            v_a = (x + (1 if dr == "E" else 0), z)
                            v_b = (x + (1 if dr == "E" else 0), z + 1)
                            p_a = Vector((self.ox + v_a[0] * self.cs, 0.0, self.oz + v_a[1] * self.cs))
                            sign_a = (p_a - Vector((ex, 0.0, ez))).dot(right)
                            v_neg, v_pos = (v_a, v_b) if sign_a < 0 else (v_b, v_a)

                        u_min = -self.cs * 0.5 + (wt_ext * 0.5 if v_neg in corner_verts else 0.0)
                        u_max = self.cs * 0.5 - (wt_ext * 0.5 if v_pos in corner_verts else 0.0)

                        op_kind = ops.get((x, z, dr), "")
                        op_meta = ops_meta.get((x, z, dr))
                        door_style = op_meta.get("doorStyle") if op_meta else None
                        portal_side = portal_sides.get((x, z, dr))

                        if op_kind in ("D_EXT", "OPEN") and portal_side in ("neg", "pos"):
                            # Case A: Seamless pillar-free 2-cell grand portal (3.50m x min(2.85, fh - 0.55))
                            ph = min(PORTAL_2CELL_H_MAX, self.fh - 0.55)
                            half_opening = PORTAL_2CELL_W * 0.5
                            seam_u = self.cs * 0.5
                            if portal_side == "neg":
                                u_open_start = max(u_min, seam_u - half_opening)
                                self._emit_wall_bay_segment(ex, ez, right, out_n, u_min, u_open_start, fy, fy_top, wt_ext, em, im, yaw, fy, fy_top, uv_scale)
                                self._emit_wall_bay_segment(ex, ez, right, out_n, u_open_start, seam_u, fy + ph, fy_top, wt_ext, em, im, yaw, fy, fy_top, uv_scale)
                            else:
                                u_open_end = min(u_max, -seam_u + half_opening)
                                self._emit_wall_bay_segment(ex, ez, right, out_n, u_open_end, u_max, fy, fy_top, wt_ext, em, im, yaw, fy, fy_top, uv_scale)
                                self._emit_wall_bay_segment(ex, ez, right, out_n, -seam_u, u_open_end, fy + ph, fy_top, wt_ext, em, im, yaw, fy, fy_top, uv_scale)
                        elif op_kind == "D_EXT" or (op_kind == "OPEN" and door_style):
                            # Case B: EXACT 1.50m x 2.38m clear doorway aperture (suppress legacy casing when doorStyle is set)
                            hw = DOOR_CLEAR_W * 0.5
                            self._emit_wall_bay_segment(ex, ez, right, out_n, u_min, -hw, fy, fy_top, wt_ext, em, im, yaw, fy, fy_top, uv_scale)
                            self._emit_wall_bay_segment(ex, ez, right, out_n, hw, u_max, fy, fy_top, wt_ext, em, im, yaw, fy, fy_top, uv_scale)
                            self._emit_wall_bay_segment(ex, ez, right, out_n, -hw, hw, fy + DOOR_CLEAR_H, fy_top, wt_ext, em, im, yaw, fy, fy_top, uv_scale)
                            if not door_style:
                                # Flush door casing strictly OUTSIDE clear 1.50x2.38 opening (legacy fallback only)
                                for sgn in (-1.0, 1.0):
                                    jp = Vector((ex, fy + DOOR_CLEAR_H * 0.5, ez)) + right * (sgn * (hw + 0.032)) + out_n * (wt_ext * 0.5 + 0.01)
                                    self.add_box_unity("V6_Detail_NoCol", jp.x, jp.y, jp.z, 0.064, DOOR_CLEAR_H, 0.055, fmat, rot_y_deg=yaw, vc_mode="trim")
                                hp = Vector((ex, fy + DOOR_CLEAR_H + 0.04, ez)) + out_n * (wt_ext * 0.5 + 0.012)
                                self.add_box_unity("V6_Detail_NoCol", hp.x, hp.y, hp.z, DOOR_CLEAR_W + 0.14, 0.08, 0.065, lmat, rot_y_deg=yaw, vc_mode="trim")
                        elif op_kind in ("WIN", "WIN_SHOP", "WIN_BROKEN", "WIN_BOARDED"):
                            eff_style = window_style_fn(fi, x, z, dr, op_kind) if window_style_fn else window_style
                            if op_kind == "WIN_SHOP" and eff_style not in ("tent_flap", "greenhouse_full"):
                                eff_style = "storefront"
                            ww, sh, wh, rec, cols, rows, arch_mode = self._window_profile_spec(eff_style, self.fh)
                            max_ww = max(0.4, (u_max - u_min) - 0.10)
                            ww = min(ww, max_ww)
                            hw = ww * 0.5
                            # Wall surrounds around window cutout
                            self._emit_wall_bay_segment(ex, ez, right, out_n, u_min, -hw, fy, fy_top, wt_ext, em, im, yaw, fy, fy_top, uv_scale)
                            self._emit_wall_bay_segment(ex, ez, right, out_n, hw, u_max, fy, fy_top, wt_ext, em, im, yaw, fy, fy_top, uv_scale)
                            self._emit_wall_bay_segment(ex, ez, right, out_n, -hw, hw, fy, fy + sh, wt_ext, em, im, yaw, fy, fy_top, uv_scale)
                            self._emit_wall_bay_segment(ex, ez, right, out_n, -hw, hw, fy + sh + wh, fy_top, wt_ext, em, im, yaw, fy, fy_top, uv_scale)
                            self._build_window_unit(
                                ex, ez, right, out_n, fy, ww, sh, wh, wt_ext, rec, cols, rows,
                                arch_mode, eff_style, op_kind, yaw, fmat, smat, lmat, gmat, wmat, em,
                            )
                        elif op_kind == "OPEN":
                            # Full bay open pass-through (e.g. open arcade/loading portal)
                            pass
                        else:
                            self._emit_wall_bay_segment(ex, ez, right, out_n, u_min, u_max, fy, fy_top, wt_ext, em, im, yaw, fy, fy_top, uv_scale)

                        # Top-floor parapet extension + metal coping
                        if fi == top_fi and parapet_height > 0.01:
                            self._emit_wall_bay_segment(
                                ex, ez, right, out_n, u_min, u_max, fy_top, fy_top + parapet_height,
                                wt_ext, em, em, yaw, fy_top, fy_top + parapet_height, uv_scale,
                            )
                            cap_c = Vector((ex, fy_top + parapet_height + 0.025, ez)) + right * ((u_min + u_max) * 0.5)
                            self.add_box_unity(
                                "V6_Detail_NoCol", cap_c.x, cap_c.y, cap_c.z,
                                (u_max - u_min) + (0.04 if v_neg in corner_verts else 0.0) + (0.04 if v_pos in corner_verts else 0.0),
                                0.05, wt_ext + 0.08, cmat, rot_y_deg=yaw, bevel=0.008, vc_mode="trim",
                            )

    # -----------------------------------------------------------------------
    # Interior Wall Engine (split per-room face + exact 1.50x2.38m D_INT)
    # -----------------------------------------------------------------------

    def build_interior_walls(
        self,
        int_mat_fn: Optional[Callable[[int, str, str], str]] = None,
        wt_int: float = 0.16,
        door_trim_mat: Optional[str] = None,
        skirting_mat: Optional[str] = None,
        double_height_rooms: Optional[Iterable] = None,
        slab_thick: float = 0.14,
        uv_scale: float = DEFAULT_TEXEL_SCALE,
    ) -> None:
        """Build interior partition walls (`V6_IntWall_Col`) matching WorldCompilerEditor edge rules."""
        tmat = door_trim_mat or self.mat("WoodTrim", self.mat("FrameWhite"))
        half_t = wt_int * 0.5

        for fl in self.floors:
            fi = int(fl["floorIndex"])
            fy = self.floor_y(fi)
            wall_h = max(1.0, self.fh - slab_thick)
            fy_top = fy + wall_h
            tiles = fl["tiles"]
            rgrid = fl["roomGrid"]
            ops = self.openings_by_floor.get(fi, {})
            ops_meta = self.opening_meta_by_floor.get(fi, {})
            portal_sides = self.portal_side_by_floor.get(fi, {})
            stair_edges = self.stair_top_run_edges.get(fi, set())

            for z in range(self.gd):
                for x in range(self.gw):
                    t = str(tiles[z][x])
                    if t == "0":
                        continue
                    rid = str(rgrid[z][x])
                    for dr in ("E", "N"):
                        dx, dz, _ = DIR_INFO[dr]
                        nx, nz = x + dx, z + dz
                        if nx < 0 or nx >= self.gw or nz < 0 or nz >= self.gd:
                            continue
                        nt = str(tiles[nz][nx])
                        if nt == "0":
                            continue
                        nrid = str(rgrid[nz][nx])
                        opp = OPPOSITE_DIR[dr]
                        op_kind = ops.get((x, z, dr)) or ops.get((nx, nz, opp)) or ""
                        op_meta = ops_meta.get((x, z, dr))
                        door_style = op_meta.get("doorStyle") if op_meta else None
                        portal_side = portal_sides.get((x, z, dr))

                        if op_kind == "RAILING" or (op_kind == "OPEN" and not door_style):
                            continue
                        stair_void_boundary = (t == "STAIR_VOID") != (nt == "STAIR_VOID")
                        stair_arrival = (t == "STAIR_VOID" and nt == "STAIR_TOP") or (t == "STAIR_TOP" and nt == "STAIR_VOID")
                        stair_top_run = (x, z, nx, nz) in stair_edges
                        solid_boundary = (t == "SOLID") != (nt == "SOLID")
                        diff_room = bool(rid and nrid and rid != nrid)
                        if stair_arrival or stair_top_run:
                            continue
                        if not (diff_room or stair_void_boundary or solid_boundary):
                            continue

                        ex, ez = self.edge_center(x, z, dr)
                        right, _, out_n = _face_dir_basis(dr)
                        yaw = _face_dir_yaw(dr)
                        # Cell A sits at -out_n, Cell B sits at +out_n
                        eff_a = self._effective_room_id(fi, x, z)
                        eff_b = self._effective_room_id(fi, nx, nz)
                        mat_a = int_mat_fn(fi, eff_a, self.room_type(eff_a)) if int_mat_fn else self._default_int_wall_mat()
                        mat_b = int_mat_fn(fi, eff_b, self.room_type(eff_b)) if int_mat_fn else self._default_int_wall_mat()

                        def _emit_split(u0: float, u1: float, y0: float, y1: float) -> None:
                            w = u1 - u0
                            h = y1 - y0
                            if w < 1e-3 or h < 1e-3:
                                return
                            um = (u0 + u1) * 0.5
                            ym = (y0 + y1) * 0.5
                            ca = Vector((ex, ym, ez)) + right * um - out_n * (half_t * 0.5)
                            cb = Vector((ex, ym, ez)) + right * um + out_n * (half_t * 0.5)
                            self.add_box_unity("V6_IntWall_Col", ca.x, ca.y, ca.z, w, h, half_t, mat_a, rot_y_deg=yaw, uv_scale=uv_scale, vc_mode="int_wall", base_y=fy, top_y=fy_top)
                            self.add_box_unity("V6_IntWall_Col", cb.x, cb.y, cb.z, w, h, half_t, mat_b, rot_y_deg=yaw, uv_scale=uv_scale, vc_mode="int_wall", base_y=fy, top_y=fy_top)

                        if op_kind in ("D_INT", "OPEN") and portal_side in ("neg", "pos"):
                            ph = min(PORTAL_2CELL_H_MAX, self.fh - 0.55)
                            half_opening = PORTAL_2CELL_W * 0.5
                            seam_u = self.cs * 0.5
                            if portal_side == "neg":
                                u_open_start = max(-seam_u, seam_u - half_opening)
                                _emit_split(-seam_u, u_open_start, fy, fy_top)
                                _emit_split(u_open_start, seam_u, fy + ph, fy_top)
                            else:
                                u_open_end = min(seam_u, -seam_u + half_opening)
                                _emit_split(u_open_end, seam_u, fy, fy_top)
                                _emit_split(-seam_u, u_open_end, fy + ph, fy_top)
                        elif op_kind == "D_INT" or (op_kind == "OPEN" and door_style):
                            hw = DOOR_CLEAR_W * 0.5
                            _emit_split(-self.cs * 0.5, -hw, fy, fy_top)
                            _emit_split(hw, self.cs * 0.5, fy, fy_top)
                            _emit_split(-hw, hw, fy + DOOR_CLEAR_H, fy_top)
                            if not door_style:
                                # Door jamb casing strictly outside clear 1.50x2.38 aperture (legacy fallback only)
                                for sgn in (-1.0, 1.0):
                                    jp = Vector((ex, fy + DOOR_CLEAR_H * 0.5, ez)) + right * (sgn * (hw + 0.025))
                                    self.add_box_unity("V6_Detail_NoCol", jp.x, jp.y, jp.z, 0.05, DOOR_CLEAR_H, wt_int + 0.03, tmat, rot_y_deg=yaw, vc_mode="trim")
                                hp = Vector((ex, fy + DOOR_CLEAR_H + 0.03, ez))
                                self.add_box_unity("V6_Detail_NoCol", hp.x, hp.y, hp.z, DOOR_CLEAR_W + 0.11, 0.06, wt_int + 0.03, tmat, rot_y_deg=yaw, vc_mode="trim")
                        else:
                            _emit_split(-self.cs * 0.5, self.cs * 0.5, fy, fy_top)
                            if skirting_mat:
                                for sgn in (-1.0, 1.0):
                                    sc = Vector((ex, fy + 0.05, ez)) + out_n * (sgn * (half_t + 0.008))
                                    self.add_box_unity("V6_Detail_NoCol", sc.x, sc.y, sc.z, self.cs - 0.02, 0.10, 0.016, skirting_mat, rot_y_deg=yaw, vc_mode="detail")

    # -----------------------------------------------------------------------
    # Parametric Roof Generator (10 kinds + L/U/T rectangle decomposition)
    # -----------------------------------------------------------------------

    def build_roof(
        self,
        roof_kind: str,
        roof_mat: str,
        trim_mat: Optional[str] = None,
        gable_mat: Optional[str] = None,
        overhang: float = 0.55,
        pitch_deg: float = 30.0,
        parapet_h: float = 0.48,
        glass_mat: Optional[str] = None,
        steel_mat: Optional[str] = None,
        chimney: bool = False,
        dormers: bool = False,
        skylights: int = 0,
        ridge_axis: str = "auto",
        rect_overrides: Optional[Sequence[Tuple[float, float, float, float, float]]] = None,
    ) -> str:
        """Build `V6_Roof_<Kind>_Col` supporting L/U/T footprints via rectangle decomposition."""
        kind_key = roof_kind.lower().strip()
        canon_kind = CANONICAL_ROOF_KINDS.get(kind_key, "Flat")
        bkt_name = f"V6_Roof_{canon_kind}_Col"
        tmat = trim_mat or self.mat("MetalZinc")
        gmat = gable_mat or roof_mat
        glmat = glass_mat or self.mat("Glass_Clear")
        stmat = steel_mat or self.mat("SteelTruss", self.mat("MetalDark"))

        if not self.floors:
            return bkt_name
        top_fl = max(self.floors, key=lambda fl: int(fl["floorIndex"]))
        top_fi = int(top_fl["floorIndex"])
        base_y = self.floor_y(top_fi) + self.fh

        # Build rectangle list: (x0, x1, z0, z1, y_eave) in Unity meters
        rects_m: List[Tuple[float, float, float, float, float]] = []
        if rect_overrides is not None:
            rects_m = list(rect_overrides)
        else:
            occ = [[str(top_fl["tiles"][z][x]) != "0" for x in range(self.gw)] for z in range(self.gd)]
            for rx0, rz0, rx1, rz1 in decompose_occupied_rects(occ):
                rects_m.append((
                    self.ox + rx0 * self.cs,
                    self.ox + rx1 * self.cs,
                    self.oz + rz0 * self.cs,
                    self.oz + rz1 * self.cs,
                    base_y,
                ))

        for r_idx, (x0, x1, z0, z1, ry) in enumerate(rects_m):
            cx = (x0 + x1) * 0.5
            cz = (z0 + z1) * 0.5
            wx = x1 - x0
            wz = z1 - z0
            if ridge_axis == "X":
                along_x = True
            elif ridge_axis == "Z":
                along_x = False
            else:
                along_x = wx >= wz

            slope_rad = math.radians(max(5.0, min(68.0, pitch_deg)))
            thick = 0.18

            if canon_kind == "Gable":
                span = wz if along_x else wx
                length = wx if along_x else wz
                rise = (span * 0.5) * math.tan(slope_rad)
                ov_l = overhang
                ov_s = overhang
                slope_len = math.hypot(span * 0.5 + ov_s, rise * (1.0 + ov_s / max(0.5, span * 0.5)))
                drop = ov_s * math.tan(slope_rad)
                y_ridge = ry + rise
                y_eave_ov = ry - drop

                if along_x:
                    # Two sloped planes facing +Z and -Z
                    for sgn in (-1.0, 1.0):
                        mid_z = cz + sgn * ((span * 0.5 + ov_s) * 0.5)
                        mid_y = (y_ridge + y_eave_ov) * 0.5
                        ang_x = sgn * math.degrees(slope_rad)
                        self.add_box_unity(
                            bkt_name, cx, mid_y, mid_z,
                            length + ov_l * 2.0, thick, slope_len, roof_mat,
                            rot_x_deg=ang_x, vc_mode="roof",
                        )
                        # Fascia & gutter
                        gz = cz + sgn * (span * 0.5 + ov_s)
                        self.add_box_unity("V6_Detail_NoCol", cx, y_eave_ov - 0.08, gz, length + ov_l * 2.0, 0.18, 0.06, tmat, vc_mode="trim")
                        self.add_cyl_unity("V6_Detail_NoCol", cx, y_eave_ov - 0.14, gz + sgn * 0.06, 0.065, length + ov_l * 2.0, tmat, segs=8, rot_z_deg=90.0)
                    # Ridge cap
                    self.add_box_unity(bkt_name, cx, y_ridge + 0.08, cz, length + ov_l * 2.0 + 0.04, 0.14, 0.28, tmat, bevel=0.02, vc_mode="trim")
                    # Gable end triangles (with wall thickness)
                    for ex_end, out_n in ((x0, (-1.0, 0.0, 0.0)), (x1, (1.0, 0.0, 0.0))):
                        self.add_tri_unity(bkt_name, (ex_end, ry, z0), (ex_end, ry, z1), (ex_end, y_ridge, cz), gmat, out_normal_hint=out_n)
                        inset = 0.28 if ex_end == x0 else -0.28
                        self.add_tri_unity(bkt_name, (ex_end + inset, ry, z0), (ex_end + inset, ry, z1), (ex_end + inset, y_ridge, cz), gmat, out_normal_hint=(-out_n[0], 0.0, 0.0))
                else:
                    for sgn in (-1.0, 1.0):
                        mid_x = cx + sgn * ((span * 0.5 + ov_s) * 0.5)
                        mid_y = (y_ridge + y_eave_ov) * 0.5
                        ang_z = -sgn * math.degrees(slope_rad)
                        self.add_box_unity(
                            bkt_name, mid_x, mid_y, cz,
                            slope_len, thick, length + ov_l * 2.0, roof_mat,
                            rot_z_deg=ang_z, vc_mode="roof",
                        )
                        gx = cx + sgn * (span * 0.5 + ov_s)
                        self.add_box_unity("V6_Detail_NoCol", gx, y_eave_ov - 0.08, cz, 0.06, 0.18, length + ov_l * 2.0, tmat, vc_mode="trim")
                        self.add_cyl_unity("V6_Detail_NoCol", gx + sgn * 0.06, y_eave_ov - 0.14, cz, 0.065, length + ov_l * 2.0, tmat, segs=8, rot_x_deg=90.0)
                    self.add_box_unity(bkt_name, cx, y_ridge + 0.08, cz, 0.28, 0.14, length + ov_l * 2.0 + 0.04, tmat, bevel=0.02, vc_mode="trim")
                    for ez_end, out_n in ((z0, (0.0, 0.0, -1.0)), (z1, (0.0, 0.0, 1.0))):
                        self.add_tri_unity(bkt_name, (x0, ry, ez_end), (x1, ry, ez_end), (cx, y_ridge, ez_end), gmat, out_normal_hint=out_n)
                        inset = 0.28 if ez_end == z0 else -0.28
                        self.add_tri_unity(bkt_name, (x0, ry, ez_end + inset), (x1, ry, ez_end + inset), (cx, y_ridge, ez_end + inset), gmat, out_normal_hint=(0.0, 0.0, -out_n[2]))

                if dormers and length >= 6.0:
                    d_count = max(1, min(3, int(length // 4.5)))
                    for di in range(d_count):
                        t = (di + 0.5) / float(d_count) - 0.5
                        if along_x:
                            dx_d = cx + t * (length - 2.0)
                            for sgn in (-1.0, 1.0):
                                dz_d = cz + sgn * (span * 0.28)
                                self._add_dormer(bkt_name, dx_d, ry + rise * 0.42, dz_d, 1.5, 1.55, 1.35, "N" if sgn > 0 else "S", gmat, roof_mat, tmat, glmat)
                        else:
                            dz_d = cz + t * (length - 2.0)
                            for sgn in (-1.0, 1.0):
                                dx_d = cx + sgn * (span * 0.28)
                                self._add_dormer(bkt_name, dx_d, ry + rise * 0.42, dz_d, 1.5, 1.55, 1.35, "E" if sgn > 0 else "W", gmat, roof_mat, tmat, glmat)

                if chimney and r_idx == 0:
                    ch_x = cx + (wx * 0.26 if along_x else 0.2)
                    ch_z = cz + (0.2 if along_x else wz * 0.26)
                    ch_h = rise + 1.35
                    self.add_box_unity("V6_Detail_NoCol", ch_x, ry + ch_h * 0.5, ch_z, 0.72, ch_h, 0.72, gmat, bevel=0.02, vc_mode="roof")
                    self.add_box_unity("V6_Detail_NoCol", ch_x, ry + ch_h + 0.06, ch_z, 0.88, 0.12, 0.88, tmat, bevel=0.015, vc_mode="trim")

            elif canon_kind == "Hip":
                span = min(wx, wz)
                rise = max(1.2, (span * 0.5) * math.tan(slope_rad))
                ox0, ox1 = x0 - overhang, x1 + overhang
                oz0, oz1 = z0 - overhang, z1 + overhang
                y_e = ry - overhang * math.tan(slope_rad)
                if along_x:
                    inset = min((x1 - x0) * 0.48, span * 0.46)
                    p_r0 = (x0 + inset, ry + rise, cz)
                    p_r1 = (x1 - inset, ry + rise, cz)
                    self.add_quad_unity(bkt_name, (ox0, y_e, oz1), (ox1, y_e, oz1), p_r1, p_r0, roof_mat, out_normal_hint=(0, 1, 1), double_sided=True)
                    self.add_quad_unity(bkt_name, (ox1, y_e, oz0), (ox0, y_e, oz0), p_r0, p_r1, roof_mat, out_normal_hint=(0, 1, -1), double_sided=True)
                    self.add_tri_unity(bkt_name, (ox0, y_e, oz0), (ox0, y_e, oz1), p_r0, roof_mat, out_normal_hint=(-1, 1, 0), double_sided=True)
                    self.add_tri_unity(bkt_name, (ox1, y_e, oz1), (ox1, y_e, oz0), p_r1, roof_mat, out_normal_hint=(1, 1, 0), double_sided=True)
                    self.add_beam_between_unity(bkt_name, p_r0, p_r1, 0.24, 0.16, tmat)
                else:
                    inset = min((z1 - z0) * 0.48, span * 0.46)
                    p_r0 = (cx, ry + rise, z0 + inset)
                    p_r1 = (cx, ry + rise, z1 - inset)
                    self.add_quad_unity(bkt_name, (ox0, y_e, oz0), (ox0, y_e, oz1), p_r1, p_r0, roof_mat, out_normal_hint=(-1, 1, 0), double_sided=True)
                    self.add_quad_unity(bkt_name, (ox1, y_e, oz1), (ox1, y_e, oz0), p_r0, p_r1, roof_mat, out_normal_hint=(1, 1, 0), double_sided=True)
                    self.add_tri_unity(bkt_name, (ox1, y_e, oz0), (ox0, y_e, oz0), p_r0, roof_mat, out_normal_hint=(0, 1, -1), double_sided=True)
                    self.add_tri_unity(bkt_name, (ox0, y_e, oz1), (ox1, y_e, oz1), p_r1, roof_mat, out_normal_hint=(0, 1, 1), double_sided=True)
                    self.add_beam_between_unity(bkt_name, p_r0, p_r1, 0.24, 0.16, tmat)
                # Soffit deck sealing overhang from below
                self.add_box_unity(bkt_name, cx, y_e + 0.05, cz, ox1 - ox0, 0.12, oz1 - oz0, tmat, vc_mode="roof")
                if chimney and r_idx == 0:
                    ch_h = rise + 1.25
                    self.add_box_unity("V6_Detail_NoCol", cx + wx * 0.2, ry + ch_h * 0.5, cz + wz * 0.15, 0.70, ch_h, 0.70, gmat, bevel=0.02)
                    self.add_box_unity("V6_Detail_NoCol", cx + wx * 0.2, ry + ch_h + 0.06, cz + wz * 0.15, 0.86, 0.12, 0.86, tmat)

            elif canon_kind == "Mansard":
                skirt_h = max(2.0, min(3.2, min(wx, wz) * 0.34))
                inset = skirt_h / math.tan(math.radians(70.0))
                tx0, tx1 = x0 + inset, x1 - inset
                tz0, tz1 = z0 + inset, z1 - inset
                ox0, ox1 = x0 - overhang * 0.5, x1 + overhang * 0.5
                oz0, oz1 = z0 - overhang * 0.5, z1 + overhang * 0.5
                y_top = ry + skirt_h
                self.add_quad_unity(bkt_name, (ox0, ry, oz1), (ox1, ry, oz1), (tx1, y_top, tz1), (tx0, y_top, tz1), roof_mat, out_normal_hint=(0, 0.4, 1), double_sided=True)
                self.add_quad_unity(bkt_name, (ox1, ry, oz0), (ox0, ry, oz0), (tx0, y_top, tz0), (tx1, y_top, tz0), roof_mat, out_normal_hint=(0, 0.4, -1), double_sided=True)
                self.add_quad_unity(bkt_name, (ox0, ry, oz0), (ox0, ry, oz1), (tx0, y_top, tz1), (tx0, y_top, tz0), roof_mat, out_normal_hint=(-1, 0.4, 0), double_sided=True)
                self.add_quad_unity(bkt_name, (ox1, ry, oz1), (ox1, ry, oz0), (tx1, y_top, tz0), (tx1, y_top, tz1), roof_mat, out_normal_hint=(1, 0.4, 0), double_sided=True)
                self.add_box_unity(bkt_name, cx, y_top - 0.12, cz, max(0.5, tx1 - tx0), 0.24, max(0.5, tz1 - tz0), tmat, vc_mode="roof")
                # Cornice trim at base and top of mansard
                self.add_box_unity("V6_Detail_NoCol", cx, ry + 0.08, cz, (ox1 - ox0) + 0.12, 0.18, (oz1 - oz0) + 0.12, tmat, bevel=0.02, vc_mode="trim")
                if dormers:
                    n_d = max(1, min(3, int(wx // 4.2)))
                    for di in range(n_d):
                        dx_d = x0 + (di + 0.5) * wx / float(n_d)
                        self._add_dormer(bkt_name, dx_d, ry + skirt_h * 0.45, z1 - inset * 0.4, 1.35, 1.45, 1.15, "N", gmat, roof_mat, tmat, glmat)
                        self._add_dormer(bkt_name, dx_d, ry + skirt_h * 0.45, z0 + inset * 0.4, 1.35, 1.45, 1.15, "S", gmat, roof_mat, tmat, glmat)

            elif canon_kind == "Shed":
                rise = max(0.85, (wz if along_x else wx) * math.tan(math.radians(min(18.0, pitch_deg))))
                ov = overhang
                mid_y = ry + rise * 0.5
                if along_x:
                    sl = math.hypot(wz + ov * 2.0, rise)
                    ang = -math.degrees(math.atan2(rise, wz))
                    self.add_box_unity(bkt_name, cx, mid_y, cz, wx + ov * 2.0, thick, sl, roof_mat, rot_x_deg=ang, vc_mode="roof")
                    # High wall wedge along north side
                    self.add_box_unity(bkt_name, cx, ry + rise * 0.5, z1 - 0.14, wx, rise, 0.28, gmat, vc_mode="ext_wall")
                else:
                    sl = math.hypot(wx + ov * 2.0, rise)
                    ang = math.degrees(math.atan2(rise, wx))
                    self.add_box_unity(bkt_name, cx, mid_y, cz, sl, thick, wz + ov * 2.0, roof_mat, rot_z_deg=ang, vc_mode="roof")
                    self.add_box_unity(bkt_name, x1 - 0.14, ry + rise * 0.5, cz, 0.28, rise, wz, gmat, vc_mode="ext_wall")

            elif canon_kind == "Sawtooth":
                bays = max(2, int(round((wz if along_x else wx) / 4.0)))
                bay_span = (wz if along_x else wx) / float(bays)
                tooth_h = max(1.4, min(2.6, bay_span * 0.42))
                for bi in range(bays):
                    if along_x:
                        bz0 = z0 + bi * bay_span
                        bz1 = bz0 + bay_span
                        bcz = (bz0 + bz1) * 0.5
                        sl = math.hypot(bay_span, tooth_h)
                        ang = math.degrees(math.atan2(tooth_h, bay_span))
                        self.add_box_unity(bkt_name, cx, ry + tooth_h * 0.5, bcz, wx + 0.30, 0.16, sl, roof_mat, rot_x_deg=ang, vc_mode="roof")
                        # Vertical north skylight glass pane + mullions
                        self.add_box_unity("V6_Glass_Col", cx, ry + tooth_h * 0.5, bz0 + 0.04, wx - 0.30, tooth_h - 0.16, 0.04, glmat)
                        self.add_box_unity("V6_Detail_NoCol", cx, ry + tooth_h, bz0 + 0.06, wx + 0.34, 0.12, 0.16, tmat, vc_mode="trim")
                    else:
                        bx0 = x0 + bi * bay_span
                        bx1 = bx0 + bay_span
                        bcx = (bx0 + bx1) * 0.5
                        sl = math.hypot(bay_span, tooth_h)
                        ang = -math.degrees(math.atan2(tooth_h, bay_span))
                        self.add_box_unity(bkt_name, bcx, ry + tooth_h * 0.5, cz, sl, 0.16, wz + 0.30, roof_mat, rot_z_deg=ang, vc_mode="roof")
                        self.add_box_unity("V6_Glass_Col", bx0 + 0.04, ry + tooth_h * 0.5, cz, 0.04, tooth_h - 0.16, wz - 0.30, glmat)
                        self.add_box_unity("V6_Detail_NoCol", bx0 + 0.06, ry + tooth_h, cz, 0.16, 0.12, wz + 0.34, tmat, vc_mode="trim")

            elif canon_kind == "Tent":
                rise = max(1.3, min(wx, wz) * 0.28)
                ov = 0.22
                ox0, ox1 = x0 - ov, x1 + ov
                oz0, oz1 = z0 - ov, z1 + ov
                # Soft tented hip silhouette with hanging perimeter valance
                if along_x:
                    inset = min(wx * 0.38, wz * 0.38)
                    pr0, pr1 = (x0 + inset, ry + rise, cz), (x1 - inset, ry + rise, cz)
                    self.add_quad_unity(bkt_name, (ox0, ry - 0.15, oz1), (ox1, ry - 0.15, oz1), pr1, pr0, roof_mat, out_normal_hint=(0, 1, 1), double_sided=True)
                    self.add_quad_unity(bkt_name, (ox1, ry - 0.15, oz0), (ox0, ry - 0.15, oz0), pr0, pr1, roof_mat, out_normal_hint=(0, 1, -1), double_sided=True)
                    self.add_tri_unity(bkt_name, (ox0, ry - 0.15, oz0), (ox0, ry - 0.15, oz1), pr0, roof_mat, out_normal_hint=(-1, 1, 0), double_sided=True)
                    self.add_tri_unity(bkt_name, (ox1, ry - 0.15, oz1), (ox1, ry - 0.15, oz0), pr1, roof_mat, out_normal_hint=(1, 1, 0), double_sided=True)
                else:
                    inset = min(wx * 0.38, wz * 0.38)
                    pr0, pr1 = (cx, ry + rise, z0 + inset), (cx, ry + rise, z1 - inset)
                    self.add_quad_unity(bkt_name, (ox0, ry - 0.15, oz0), (ox0, ry - 0.15, oz1), pr1, pr0, roof_mat, out_normal_hint=(-1, 1, 0), double_sided=True)
                    self.add_quad_unity(bkt_name, (ox1, ry - 0.15, oz1), (ox1, ry - 0.15, oz0), pr0, pr1, roof_mat, out_normal_hint=(1, 1, 0), double_sided=True)
                    self.add_tri_unity(bkt_name, (ox1, ry - 0.15, oz0), (ox0, ry - 0.15, oz0), pr0, roof_mat, out_normal_hint=(0, 1, -1), double_sided=True)
                    self.add_tri_unity(bkt_name, (ox0, ry - 0.15, oz1), (ox1, ry - 0.15, oz1), pr1, roof_mat, out_normal_hint=(0, 1, 1), double_sided=True)
                # Hanging canvas valance skirt around eaves
                for sgn in (-1.0, 1.0):
                    self.add_box_unity(bkt_name, cx, ry - 0.25, cz + sgn * (wz * 0.5 + ov), wx + ov * 2.0, 0.24, 0.04, roof_mat, vc_mode="roof")
                    self.add_box_unity(bkt_name, cx + sgn * (wx * 0.5 + ov), ry - 0.25, cz, 0.04, 0.24, wz + ov * 2.0, roof_mat, vc_mode="roof")

            elif canon_kind == "Greenhouse":
                span = wz if along_x else wx
                length = wx if along_x else wz
                rise = max(1.4, span * 0.34)
                y_ridge = ry + rise
                # Eave curb ring in Roof_Greenhouse_Col (navmesh & collision boundary)
                for sgn in (-1.0, 1.0):
                    if along_x:
                        self.add_box_unity(bkt_name, cx, ry + 0.08, cz + sgn * (span * 0.5), length, 0.16, 0.14, tmat)
                    else:
                        self.add_box_unity(bkt_name, cx + sgn * (span * 0.5), ry + 0.08, cz, 0.14, 0.16, length, tmat)
                # Sloped glass roof planes
                sl = math.hypot(span * 0.5, rise)
                ang = math.degrees(math.atan2(rise, span * 0.5))
                if along_x:
                    for sgn in (-1.0, 1.0):
                        self.add_box_unity("V6_Glass_Col", cx, ry + rise * 0.5, cz + sgn * span * 0.25, length, 0.04, sl, glmat, rot_x_deg=sgn * ang)
                    self.add_beam_between_unity("V6_Detail_NoCol", (x0, y_ridge, cz), (x1, y_ridge, cz), 0.10, 0.12, stmat)
                    ribs = max(2, int(length // 2.0) + 1)
                    for i in range(ribs):
                        rx = x0 + i * length / float(ribs - 1)
                        self.add_beam_between_unity("V6_Detail_NoCol", (rx, ry, z0), (rx, y_ridge, cz), 0.06, 0.08, stmat)
                        self.add_beam_between_unity("V6_Detail_NoCol", (rx, ry, z1), (rx, y_ridge, cz), 0.06, 0.08, stmat)
                else:
                    for sgn in (-1.0, 1.0):
                        self.add_box_unity("V6_Glass_Col", cx + sgn * span * 0.25, ry + rise * 0.5, cz, sl, 0.04, length, glmat, rot_z_deg=-sgn * ang)
                    self.add_beam_between_unity("V6_Detail_NoCol", (cx, y_ridge, z0), (cx, y_ridge, z1), 0.10, 0.12, stmat)
                    ribs = max(2, int(length // 2.0) + 1)
                    for i in range(ribs):
                        rz = z0 + i * length / float(ribs - 1)
                        self.add_beam_between_unity("V6_Detail_NoCol", (x0, ry, rz), (cx, y_ridge, rz), 0.06, 0.08, stmat)
                        self.add_beam_between_unity("V6_Detail_NoCol", (x1, ry, rz), (cx, y_ridge, rz), 0.06, 0.08, stmat)

            elif canon_kind == "Bunker":
                # Heavy chamfered reinforced concrete blast roof cap
                slab_h = 0.58
                self.add_box_unity(bkt_name, cx, ry + slab_h * 0.5, cz, wx + 0.36, slab_h, wz + 0.36, roof_mat, bevel=0.08, vc_mode="roof")
                self.add_box_unity("V6_Detail_NoCol", cx, ry + slab_h + 0.18, cz, wx * 0.26, 0.36, wz * 0.26, tmat, bevel=0.04, vc_mode="trim")

            else:  # Flat or Spire base cap
                self.add_box_unity(bkt_name, cx, ry + 0.08, cz, wx + 0.08, 0.16, wz + 0.08, roof_mat, vc_mode="roof")
                if parapet_h > 0.02:
                    pw = 0.28
                    for sgn in (-1.0, 1.0):
                        self.add_box_unity(bkt_name, cx, ry + parapet_h * 0.5, cz + sgn * (wz * 0.5 - pw * 0.35), wx + 0.16, parapet_h, pw, gmat, vc_mode="ext_wall", base_y=ry, top_y=ry + parapet_h)
                        self.add_box_unity(bkt_name, cx + sgn * (wx * 0.5 - pw * 0.35), ry + parapet_h * 0.5, cz, pw, parapet_h, wz + 0.16, gmat, vc_mode="ext_wall", base_y=ry, top_y=ry + parapet_h)
                        # Coping flashings
                        self.add_box_unity("V6_Detail_NoCol", cx, ry + parapet_h + 0.03, cz + sgn * (wz * 0.5 - pw * 0.35), wx + 0.26, 0.06, pw + 0.10, tmat, bevel=0.01, vc_mode="trim")
                        self.add_box_unity("V6_Detail_NoCol", cx + sgn * (wx * 0.5 - pw * 0.35), ry + parapet_h + 0.03, cz, pw + 0.10, 0.06, wz + 0.26, tmat, bevel=0.01, vc_mode="trim")
                if skylights > 0:
                    n_s = max(1, min(6, skylights))
                    for si in range(n_s):
                        frac = (si + 0.5) / float(n_s) - 0.5
                        sx_p = cx + (frac * (wx - 2.6) if along_x else 0.0)
                        sz_p = cz + (0.0 if along_x else frac * (wz - 2.6))
                        self.add_box_unity("V6_Detail_NoCol", sx_p, ry + 0.26, sz_p, 1.9, 0.24, 1.9, tmat, bevel=0.02, vc_mode="trim")
                        self.add_box_unity("V6_Glass_Col", sx_p, ry + 0.42, sz_p, 1.72, 0.08, 1.72, glmat)

        return bkt_name

    def _add_dormer(
        self,
        roof_bucket: str,
        cx: float,
        cy: float,
        cz: float,
        width: float,
        height: float,
        depth: float,
        face_dir: str,
        wall_mat: str,
        roof_mat: str,
        trim_mat: str,
        glass_mat: str,
    ) -> None:
        right, _, out_n = _face_dir_basis(face_dir)
        yaw = _face_dir_yaw(face_dir)
        self.add_box_unity("V6_Detail_NoCol", cx, cy, cz, width, height, depth, wall_mat, rot_y_deg=yaw, vc_mode="ext_wall")
        fc = Vector((cx, cy, cz)) + out_n * (depth * 0.5 + 0.02)
        self.add_box_unity("V6_Detail_NoCol", fc.x, fc.y, fc.z, width * 0.62, height * 0.64, 0.06, trim_mat, rot_y_deg=yaw)
        self.add_box_unity("V6_Glass_Col", fc.x, fc.y, fc.z + out_n.z * 0.015, width * 0.48, height * 0.52, 0.03, glass_mat, rot_y_deg=yaw)
        # Mini gable cap
        self.add_box_unity(roof_bucket, cx, cy + height * 0.55, cz, width + 0.30, 0.14, depth + 0.36, roof_mat, rot_y_deg=yaw, bevel=0.02, vc_mode="roof")

    # -----------------------------------------------------------------------
    # Rich Reusable Architectural Detail Library
    # -----------------------------------------------------------------------

    def add_steel_truss_roof(
        self,
        cx: float,
        cz: float,
        span_x: float,
        span_z: float,
        y_eave: float,
        rise: float,
        count: int,
        mat_name: str,
        axis: str = "X",
        chord_w: float = 0.14,
        flat_top: bool = False,
        y_top: Optional[float] = None,
        y_top_fn: Optional[Callable[[float], float]] = None,
        support_posts_neg: bool = False,
        support_posts_pos: bool = False,
        add_purlins: bool = True,
        post_positions: Optional[Sequence[float]] = None,
        post_mat: Optional[str] = None,
        ground_y: float = 0.0,
    ) -> None:
        """Add wall-to-wall steel roof trusses in `V6_Detail_NoCol`.

        When `flat_top=True`, emits parallel-chord Warren trusses flush against
        `y_top` (or `y_top_fn(coord)` for shed roofs) with end bearing plates,
        longitudinal purlins, and optional grounded steel H-columns at open
        mezzanine/cathedral ends (`support_posts_neg` / `support_posts_pos`).
        """
        pm = post_mat or mat_name
        if post_positions is not None:
            coords = [float(p) for p in post_positions]
        else:
            n = max(2, int(count))
            span_along = span_z if axis.upper() == "X" else span_x
            center_along = cz if axis.upper() == "X" else cx
            coords = [center_along + ((i + 0.5) / float(n) - 0.5) * (span_along - 1.2) for i in range(n)]

        n_actual = len(coords)
        if n_actual == 0:
            return

        if flat_top:
            depth = max(0.36, float(rise))
            span_len = span_x if axis.upper() == "X" else span_z
            n_bays = max(4, min(12, int(round(span_len / 2.2)) * 2))
            ext = 0.06  # embed into supporting walls for gap-free bearing

            end_tops_neg: List[Tuple[float, float, float]] = []
            end_tops_pos: List[Tuple[float, float, float]] = []
            end_bots_neg: List[Tuple[float, float, float]] = []
            end_bots_pos: List[Tuple[float, float, float]] = []

            for c_pos in coords:
                cur_y_top = float(y_top_fn(c_pos)) if y_top_fn is not None else float(y_top if y_top is not None else y_eave + depth)
                yt = cur_y_top - chord_w * 0.5
                yb = cur_y_top - depth + chord_w * 0.5

                def _pt(s_frac: float, y_val: float, extra: float = 0.0) -> Tuple[float, float, float]:
                    s_off = (s_frac - 0.5) * span_len + extra
                    if axis.upper() == "X":
                        return (cx + s_off, y_val, c_pos)
                    return (cx, y_val, cz + s_off) if False else (c_pos, y_val, cz + s_off)

                p_tl = _pt(0.0, yt, -ext)
                p_tr = _pt(1.0, yt, +ext)
                p_bl = _pt(0.0, yb, -ext)
                p_br = _pt(1.0, yb, +ext)
                # Horizontal top chord (flush with ceiling/roof underside) & bottom chord
                self.add_beam_between_unity("V6_Detail_NoCol", p_tl, p_tr, chord_w, chord_w, mat_name)
                self.add_beam_between_unity("V6_Detail_NoCol", p_bl, p_br, chord_w, chord_w, mat_name)
                # Vertical end posts connecting chords
                e_tl = _pt(0.0, yt, 0.0)
                e_tr = _pt(1.0, yt, 0.0)
                e_bl = _pt(0.0, yb, 0.0)
                e_br = _pt(1.0, yb, 0.0)
                self.add_beam_between_unity("V6_Detail_NoCol", e_bl, e_tl, chord_w, chord_w, mat_name)
                self.add_beam_between_unity("V6_Detail_NoCol", e_br, e_tr, chord_w, chord_w, mat_name)
                end_tops_neg.append(e_tl)
                end_tops_pos.append(e_tr)
                end_bots_neg.append(e_bl)
                end_bots_pos.append(e_br)

                # Alternating Warren diagonal & vertical web members
                web_w = chord_w * 0.66
                for bi in range(n_bays):
                    f0 = bi / float(n_bays)
                    f1 = (bi + 1) / float(n_bays)
                    if bi % 2 == 0:
                        self.add_beam_between_unity("V6_Detail_NoCol", _pt(f0, yb), _pt(f1, yt), web_w, web_w, mat_name)
                    else:
                        self.add_beam_between_unity("V6_Detail_NoCol", _pt(f0, yt), _pt(f1, yb), web_w, web_w, mat_name)
                    if bi > 0 and bi % 2 == 0:
                        self.add_beam_between_unity("V6_Detail_NoCol", _pt(f0, yb), _pt(f0, yt), web_w * 0.9, web_w * 0.9, mat_name)

                # Optional full-height grounded vertical steel H-columns anchored at y=0.0
                col_w = max(0.16, chord_w * 1.15)
                if support_posts_neg:
                    col_h = cur_y_top - ground_y
                    self.add_box_unity("V6_Detail_NoCol", e_tl[0], ground_y + col_h * 0.5, e_tl[2], col_w, col_h, col_w, pm, bevel=0.01)
                    self.add_box_unity("V6_Detail_NoCol", e_tl[0], ground_y + 0.04, e_tl[2], col_w + 0.14, 0.08, col_w + 0.14, pm)
                if support_posts_pos:
                    col_h = cur_y_top - ground_y
                    self.add_box_unity("V6_Detail_NoCol", e_tr[0], ground_y + col_h * 0.5, e_tr[2], col_w, col_h, col_w, pm, bevel=0.01)
                    self.add_box_unity("V6_Detail_NoCol", e_tr[0], ground_y + 0.04, e_tr[2], col_w + 0.14, 0.08, col_w + 0.14, pm)

            # Longitudinal header/purlin tie beams binding trusses into a single rigid roof cage
            if add_purlins and n_actual >= 2:
                for p_list in (end_tops_neg, end_tops_pos):
                    self.add_beam_between_unity("V6_Detail_NoCol", p_list[0], p_list[-1], chord_w * 0.95, chord_w * 0.95, mat_name)
                for p_list in (end_bots_neg, end_bots_pos):
                    self.add_beam_between_unity("V6_Detail_NoCol", p_list[0], p_list[-1], chord_w * 0.85, chord_w * 0.85, mat_name)
                if support_posts_neg or support_posts_pos:
                    pass
                # Mid-span longitudinal ridge/center purlin flush at y_top
                mid_pts = []
                for c_pos in coords:
                    cur_yt = float(y_top_fn(c_pos)) if y_top_fn is not None else float(y_top if y_top is not None else y_eave + depth)
                    yt = cur_yt - chord_w * 0.5
                    mid_pts.append((cx, yt, c_pos) if axis.upper() == "X" else (c_pos, yt, cz))
                self.add_beam_between_unity("V6_Detail_NoCol", mid_pts[0], mid_pts[-1], chord_w * 0.85, chord_w * 0.85, mat_name)
            return

        # Legacy pitched truss path (for unceiled gable roofs)
        for c_pos in coords:
            if axis.upper() == "X":
                tz = c_pos
                p_l = (cx - span_x * 0.5, y_eave, tz)
                p_r = (cx + span_x * 0.5, y_eave, tz)
                p_top = (cx, y_eave + rise, tz)
                self.add_beam_between_unity("V6_Detail_NoCol", p_l, p_r, chord_w, chord_w, mat_name)
                self.add_beam_between_unity("V6_Detail_NoCol", p_l, p_top, chord_w, chord_w, mat_name)
                self.add_beam_between_unity("V6_Detail_NoCol", p_r, p_top, chord_w, chord_w, mat_name)
                for sgn in (-1.0, 1.0):
                    pb = (cx + sgn * span_x * 0.25, y_eave, tz)
                    pt = (cx + sgn * span_x * 0.25, y_eave + rise * 0.5, tz)
                    self.add_beam_between_unity("V6_Detail_NoCol", pb, pt, chord_w * 0.72, chord_w * 0.72, mat_name)
                    self.add_beam_between_unity("V6_Detail_NoCol", pb, p_top, chord_w * 0.65, chord_w * 0.65, mat_name)
            else:
                tx = c_pos
                p_l = (tx, y_eave, cz - span_z * 0.5)
                p_r = (tx, y_eave, cz + span_z * 0.5)
                p_top = (tx, y_eave + rise, cz)
                self.add_beam_between_unity("V6_Detail_NoCol", p_l, p_r, chord_w, chord_w, mat_name)
                self.add_beam_between_unity("V6_Detail_NoCol", p_l, p_top, chord_w, chord_w, mat_name)
                self.add_beam_between_unity("V6_Detail_NoCol", p_r, p_top, chord_w, chord_w, mat_name)
                for sgn in (-1.0, 1.0):
                    pb = (tx, y_eave, cz + sgn * span_z * 0.25)
                    pt = (tx, y_eave + rise * 0.5, cz + sgn * span_z * 0.25)
                    self.add_beam_between_unity("V6_Detail_NoCol", pb, pt, chord_w * 0.72, chord_w * 0.72, mat_name)
                    self.add_beam_between_unity("V6_Detail_NoCol", pb, p_top, chord_w * 0.65, chord_w * 0.65, mat_name)

    def add_glulam_beams(
        self,
        cx: float,
        cz: float,
        span_x: float,
        span_z: float,
        y_eave: float,
        rise: float,
        count: int,
        mat_name: str,
        axis: str = "X",
        beam_w: float = 0.20,
        beam_h: float = 0.44,
    ) -> None:
        """Add heavy curved/pitched laminated timber beams (Turnhalle, Pavilions)."""
        n = max(2, int(count))
        for i in range(n):
            t = (i + 0.5) / float(n) - 0.5
            if axis.upper() == "X":
                tz = cz + t * (span_z - 1.4)
                p0 = (cx - span_x * 0.5, y_eave, tz)
                pm = (cx, y_eave + rise, tz)
                p1 = (cx + span_x * 0.5, y_eave, tz)
            else:
                tx = cx + t * (span_x - 1.4)
                p0 = (tx, y_eave, cz - span_z * 0.5)
                pm = (tx, y_eave + rise, cz)
                p1 = (tx, y_eave, cz + span_z * 0.5)
            self.add_beam_between_unity("V6_Detail_NoCol", p0, pm, beam_w, beam_h, mat_name, bevel=0.015)
            self.add_beam_between_unity("V6_Detail_NoCol", pm, p1, beam_w, beam_h, mat_name, bevel=0.015)

    def add_church_nave_arches(
        self,
        cx: float,
        cz: float,
        length: float,
        width: float,
        y_base: float,
        y_spring: float,
        y_apex: float,
        bays: int,
        stone_mat: str,
        rib_mat: Optional[str] = None,
        axis: str = "Z",
    ) -> None:
        """Add gothic church piers, transverse pointed arches, and diagonal vault ribs."""
        rm = rib_mat or stone_mat
        n = max(2, int(bays))
        pier_h = y_spring - y_base
        for i in range(n + 1):
            pos = (i / float(n) - 0.5) * length
            if axis.upper() == "Z":
                z_p = cz + pos
                for sgn in (-1.0, 1.0):
                    self.add_box_unity("V6_Detail_NoCol", cx + sgn * (width * 0.5 - 0.30), y_base + pier_h * 0.5, z_p, 0.52, pier_h, 0.52, stone_mat, bevel=0.04, vc_mode="trim")
                self.add_arch_unity("V6_Detail_NoCol", cx, y_spring, z_p, width - 0.60, y_apex - y_spring, 0.32, 0.28, rm, style="gothic", segs=12, rot_y_deg=0.0)
            else:
                x_p = cx + pos
                for sgn in (-1.0, 1.0):
                    self.add_box_unity("V6_Detail_NoCol", x_p, y_base + pier_h * 0.5, cz + sgn * (width * 0.5 - 0.30), 0.52, pier_h, 0.52, stone_mat, bevel=0.04, vc_mode="trim")
                self.add_arch_unity("V6_Detail_NoCol", x_p, y_spring, cz, width - 0.60, y_apex - y_spring, 0.32, 0.28, rm, style="gothic", segs=12, rot_y_deg=90.0)

    def add_church_spire(
        self,
        cx: float,
        cz: float,
        base_y: float,
        width: float,
        tower_h: float,
        spire_h: float,
        stone_mat: str,
        slate_mat: str,
        trim_mat: str,
        cross_mat: Optional[str] = None,
        clock_mat: Optional[str] = None,
    ) -> None:
        """Add iconic German stone church tower with belfry louvers, clock dials, octagonal slate helm & cross."""
        # Main masonry shaft
        self.add_box_unity("V6_HeroSolid_Col", cx, base_y + tower_h * 0.5, cz, width, tower_h, width, stone_mat, bevel=0.06, vc_mode="ext_wall", base_y=base_y, top_y=base_y + tower_h)
        # Stepped corner buttresses
        for sx in (-1.0, 1.0):
            for sz in (-1.0, 1.0):
                self.add_box_unity("V6_Detail_NoCol", cx + sx * (width * 0.5 + 0.14), base_y + tower_h * 0.34, cz + sz * (width * 0.5 + 0.14), 0.56, tower_h * 0.68, 0.56, trim_mat, bevel=0.03, vc_mode="trim")
        # Belfry stringcourse cornices
        for frac in (0.42, 0.72, 0.98):
            self.add_box_unity("V6_Detail_NoCol", cx, base_y + tower_h * frac, cz, width + 0.32, 0.26, width + 0.32, trim_mat, bevel=0.03, vc_mode="trim")
        # Louvered sound vents on all 4 sides
        for dr in ("N", "S", "E", "W"):
            _, _, out_n = _face_dir_basis(dr)
            yaw = _face_dir_yaw(dr)
            vc_p = Vector((cx, base_y + tower_h * 0.84, cz)) + out_n * (width * 0.5 + 0.03)
            self.add_box_unity("V6_Detail_NoCol", vc_p.x, vc_p.y, vc_p.z, width * 0.38, tower_h * 0.18, 0.12, self.mat("MetalDark"), rot_y_deg=yaw)
            if clock_mat:
                cp = Vector((cx, base_y + tower_h * 0.62, cz)) + out_n * (width * 0.5 + 0.06)
                self.add_cyl_unity("V6_Detail_NoCol", cp.x, cp.y, cp.z, width * 0.22, 0.08, clock_mat, segs=20, rot_x_deg=90.0, rot_y_deg=yaw)
        # Octagonal slate spire helmet
        self.add_cyl_unity("V6_Roof_Spire_Col", cx, base_y + tower_h + spire_h * 0.5, cz, width * 0.60, spire_h, slate_mat, segs=8, radius_top=0.08, vc_mode="roof")
        # Finial orb + Latin cross
        cm = cross_mat or trim_mat
        fy = base_y + tower_h + spire_h
        self.add_cyl_unity("V6_Detail_NoCol", cx, fy + 0.22, cz, 0.20, 0.36, cm, segs=12)
        self.add_box_unity("V6_Detail_NoCol", cx, fy + 1.05, cz, 0.10, 1.50, 0.10, cm)
        self.add_box_unity("V6_Detail_NoCol", cx, fy + 1.32, cz, 0.82, 0.10, 0.10, cm)

    def add_clock_cupola(
        self,
        cx: float,
        cz: float,
        base_y: float,
        width: float,
        height: float,
        wall_mat: str,
        roof_mat: str,
        trim_mat: str,
        clock_mat: Optional[str] = None,
    ) -> None:
        """Add historic town-hall ridge turret (Dachreiter) with copper/slate onion cap & clock."""
        self.add_box_unity("V6_Detail_NoCol", cx, base_y + height * 0.35, cz, width, height * 0.70, width, wall_mat, bevel=0.04, vc_mode="trim")
        self.add_box_unity("V6_Detail_NoCol", cx, base_y + height * 0.72, cz, width + 0.30, 0.20, width + 0.30, trim_mat, bevel=0.02)
        self.add_cyl_unity("V6_Roof_Spire_Col", cx, base_y + height * 0.92, cz, width * 0.66, height * 0.38, roof_mat, segs=8, radius_top=width * 0.22, vc_mode="roof")
        self.add_cyl_unity("V6_Detail_NoCol", cx, base_y + height * 1.24, cz, width * 0.22, height * 0.34, roof_mat, segs=8, radius_top=0.05)
        if clock_mat:
            for dr in ("N", "S", "E", "W"):
                _, _, out_n = _face_dir_basis(dr)
                yaw = _face_dir_yaw(dr)
                cp = Vector((cx, base_y + height * 0.50, cz)) + out_n * (width * 0.5 + 0.05)
                self.add_cyl_unity("V6_Detail_NoCol", cp.x, cp.y, cp.z, width * 0.28, 0.07, clock_mat, segs=18, rot_x_deg=90.0, rot_y_deg=yaw)

    def add_arcade_portico(
        self,
        cx: float,
        cz: float,
        length: float,
        depth: float,
        y_base: float,
        height: float,
        bays: int,
        wall_mat: str,
        trim_mat: str,
        face_dir: str = "S",
        arch_style: str = "round",
    ) -> None:
        """Add historic stone colonnade/arcade portico protruding outward from a facade."""
        right, _, out_n = _face_dir_basis(face_dir)
        yaw = _face_dir_yaw(face_dir)
        n = max(2, int(bays))
        bay_w = length / float(n)
        front_c = Vector((cx, y_base, cz)) + out_n * depth
        # Top entablature beam
        ent_c = front_c + Vector((0.0, height - 0.26, 0.0))
        self.add_box_unity("V6_Detail_NoCol", ent_c.x, ent_c.y, ent_c.z, length + 0.24, 0.52, 0.42, wall_mat, rot_y_deg=yaw, bevel=0.03, vc_mode="trim")
        # Deck slab bridging building facade to arcade front
        deck_c = Vector((cx, y_base + height + 0.06, cz)) + out_n * (depth * 0.5)
        self.add_box_unity("V6_Detail_NoCol", deck_c.x, deck_c.y, deck_c.z, length + 0.36, 0.16, depth + 0.32, trim_mat, rot_y_deg=yaw, vc_mode="trim")
        for i in range(n + 1):
            px = (i / float(n) - 0.5) * length
            col_c = front_c + right * px + Vector((0.0, (height - 0.52) * 0.5, 0.0))
            self.add_box_unity("V6_Detail_NoCol", col_c.x, col_c.y, col_c.z, 0.40, height - 0.52, 0.40, wall_mat, rot_y_deg=yaw, bevel=0.025, vc_mode="ext_wall")
            base_c = front_c + right * px + Vector((0.0, 0.16, 0.0))
            self.add_box_unity("V6_Detail_NoCol", base_c.x, base_c.y, base_c.z, 0.54, 0.32, 0.54, trim_mat, rot_y_deg=yaw, bevel=0.02)
            if i < n:
                ac = front_c + right * (px + bay_w * 0.5) + Vector((0.0, height - 1.15, 0.0))
                self.add_arch_unity("V6_Detail_NoCol", ac.x, ac.y, ac.z, bay_w - 0.38, 0.62, 0.36, 0.16, trim_mat, style=arch_style, segs=10, rot_y_deg=yaw)

    def add_entrance_canopy(
        self,
        cx: float,
        cz: float,
        width: float,
        depth: float,
        y_mount: float,
        face_dir: str,
        deck_mat: str,
        trim_mat: str,
        steel_mat: str,
        posts: bool = True,
        ground_y: float = 0.0,
    ) -> None:
        """Add modern cantilevered or H-column-supported entrance canopy."""
        right, _, out_n = _face_dir_basis(face_dir)
        yaw = _face_dir_yaw(face_dir)
        dc = Vector((cx, y_mount, cz)) + out_n * (depth * 0.5 + 0.12)
        self.add_box_unity("V6_Detail_NoCol", dc.x, dc.y, dc.z, width, 0.22, depth, deck_mat, rot_y_deg=yaw, bevel=0.02, vc_mode="trim")
        fc = Vector((cx, y_mount, cz)) + out_n * (depth + 0.14)
        self.add_box_unity("V6_Detail_NoCol", fc.x, fc.y, fc.z, width + 0.08, 0.28, 0.08, trim_mat, rot_y_deg=yaw, bevel=0.01)
        if posts:
            ph = max(1.0, y_mount - ground_y)
            for sgn in (-1.0, 1.0):
                pp = Vector((cx, ground_y + ph * 0.5, cz)) + out_n * (depth - 0.16) + right * (sgn * (width * 0.5 - 0.24))
                self.add_box_unity("V6_Detail_NoCol", pp.x, pp.y, pp.z, 0.16, ph, 0.16, steel_mat, rot_y_deg=yaw, bevel=0.01, vc_mode="detail")
                bp = Vector((pp.x, ground_y + 0.06, pp.z))
                self.add_box_unity("V6_Detail_NoCol", bp.x, bp.y, bp.z, 0.30, 0.12, 0.30, self.mat("Plinth"), rot_y_deg=yaw)

    def add_facade_pilasters(
        self,
        x0: float,
        z0: float,
        x1: float,
        z1: float,
        y0: float,
        y1: float,
        count: int,
        width: float,
        proj: float,
        mat_name: str,
        face_dir: str = "S",
    ) -> None:
        """Add vertical rhythmic pilasters / facade fins along a wall line."""
        _, _, out_n = _face_dir_basis(face_dir)
        yaw = _face_dir_yaw(face_dir)
        n = max(2, int(count))
        h = y1 - y0
        ym = (y0 + y1) * 0.5
        for i in range(n):
            t = i / float(n - 1)
            px = x0 + (x1 - x0) * t + out_n.x * (proj * 0.5 + 0.15)
            pz = z0 + (z1 - z0) * t + out_n.z * (proj * 0.5 + 0.15)
            self.add_box_unity("V6_Detail_NoCol", px, ym, pz, width, h, proj, mat_name, rot_y_deg=yaw, bevel=0.015, vc_mode="trim")

    def add_belt_cornice(
        self,
        y: float,
        mat_name: str,
        proj: float = 0.10,
        height: float = 0.18,
        floor_idx: int = 0,
        skip_doors: bool = True,
    ) -> None:
        """Wrap a projecting horizontal belt cornice around the occupied perimeter of `floor_idx`.

        When `skip_doors=True`, skips segments whose vertical band overlaps any D_EXT/OPEN
        doorway aperture on that floor so waist-high bands never slice across open entrances.
        """
        fl = self.floor_by_idx.get(floor_idx)
        if fl is None:
            return
        tiles = fl["tiles"]
        ops = self.openings_by_floor.get(floor_idx, {})
        portal_sides = self.portal_side_by_floor.get(floor_idx, {})
        fy = self.floor_y(floor_idx)
        half_h = height * 0.5
        for z in range(self.gd):
            for x in range(self.gw):
                if str(tiles[z][x]) == "0":
                    continue
                for dr, (dx, dz, _) in DIR_INFO.items():
                    nx, nz = x + dx, z + dz
                    outside = nx < 0 or nx >= self.gw or nz < 0 or nz >= self.gd or str(tiles[nz][nx]) == "0"
                    if not outside:
                        continue
                    ex, ez = self.edge_center(x, z, dr)
                    right, _, out_n = _face_dir_basis(dr)
                    yaw = _face_dir_yaw(dr)
                    op_kind = ops.get((x, z, dr), "")
                    if skip_doors and op_kind in ("D_EXT", "OPEN"):
                        is_portal = portal_sides.get((x, z, dr)) in ("neg", "pos")
                        door_top = fy + (min(PORTAL_2CELL_H_MAX, self.fh - 0.55) if is_portal else DOOR_CLEAR_H)
                        if (y + half_h) > (fy + 0.01) and (y - half_h) < (door_top + 0.06):
                            continue
                    cp = Vector((ex, y, ez)) + out_n * (0.16 + proj * 0.5)
                    self.add_box_unity("V6_Detail_NoCol", cp.x, cp.y, cp.z, self.cs + proj * 2.0, height, proj + 0.04, mat_name, rot_y_deg=yaw, bevel=0.015, vc_mode="trim")

    def add_sectional_door(
        self,
        cx: float,
        cy: float,
        cz: float,
        width: float,
        height: float,
        face_dir: str,
        panel_mat: str,
        frame_mat: str,
        glass_mat: Optional[str] = None,
        open_fraction: float = 0.0,
        slats: int = 6,
        double_sided: bool = False,
        wall_thick: float = 0.34,
    ) -> None:
        """Add realistic ribbed garage/workshop/fire-station sectional roller door (flush to y=cy when closed, optional interior side)."""
        right, _, out_n = _face_dir_basis(face_dir)
        yaw = _face_dir_yaw(face_dir)
        open_f = max(0.0, min(0.85, float(open_fraction)))
        vis_h = height * (1.0 - open_f)
        y_bot = cy + height * open_f

        # Side tracks & header lintel (strictly grounded to y=cy)
        for sgn in (-1.0, 1.0):
            tp = Vector((cx, cy + height * 0.5, cz)) + right * (sgn * (width * 0.5 + 0.05)) + out_n * 0.04
            self.add_box_unity("V6_Detail_NoCol", tp.x, tp.y, tp.z, 0.10, height + 0.08, 0.12, frame_mat, rot_y_deg=yaw, vc_mode="detail")
        hp = Vector((cx, cy + height + 0.07, cz)) + out_n * 0.05
        self.add_box_unity("V6_Detail_NoCol", hp.x, hp.y, hp.z, width + 0.24, 0.14, 0.14, frame_mat, rot_y_deg=yaw, vc_mode="trim")

        # Bottom dark rubber weather seal flush on cy == 0.0 for closed doors (#238)
        seal_h = 0.05 if open_f <= 0.001 else 0.0
        if seal_h > 0.0:
            bp = Vector((cx, cy + seal_h * 0.5, cz))
            self.add_box_unity("V6_Detail_NoCol", bp.x, bp.y, bp.z, width - 0.02, seal_h, 0.07, self.mat("MetalDark"), rot_y_deg=yaw, vc_mode="detail")

        # Articulated horizontal ribbed slats (flush down to top of rubber seal with zero gap!)
        n_slats = max(2, int(round(slats * (1.0 - open_f))))
        slat_area_h = vis_h - seal_h
        sh = slat_area_h / float(n_slats)
        for i in range(n_slats):
            sy = y_bot + seal_h + (i + 0.5) * sh
            sp = Vector((cx, sy, cz))
            use_glass = glass_mat is not None and i == max(1, n_slats // 2) and open_f < 0.5 and not double_sided
            self.add_box_unity("V6_Detail_NoCol", sp.x, sp.y, sp.z, width - 0.04, sh - 0.012, 0.06, panel_mat, rot_y_deg=yaw, bevel=0.008, vc_mode="detail")
            if use_glass:
                for gi in (-1.0, 0.0, 1.0):
                    gp = sp + right * (gi * width * 0.26) + out_n * 0.032
                    self.add_box_unity("V6_Glass_Col", gp.x, gp.y, gp.z, width * 0.20, sh * 0.54, 0.02, glass_mat, rot_y_deg=yaw)

        # Interior sectional door back (tracks, torsion header box, panels & horizontal hinge ribs) (#239)
        if double_sided or open_f <= 0.001:
            in_shift = out_n * (-(float(wall_thick) + 0.075))
            in_seal = Vector((cx, cy + seal_h * 0.5, cz)) + in_shift
            if seal_h > 0.0:
                self.add_box_unity("V6_Detail_NoCol", in_seal.x, in_seal.y, in_seal.z, width - 0.02, seal_h, 0.06, self.mat("MetalDark"), rot_y_deg=yaw, vc_mode="detail")
            for i in range(n_slats):
                sy = y_bot + seal_h + (i + 0.5) * sh
                sp_in = Vector((cx, sy, cz)) + in_shift
                self.add_box_unity("V6_Detail_NoCol", sp_in.x, sp_in.y, sp_in.z, width - 0.04, sh - 0.014, 0.05, panel_mat, rot_y_deg=yaw, bevel=0.005, vc_mode="detail")
                # Galvanized horizontal hinge/stiffener rail between panels
                if i > 0:
                    hy = y_bot + seal_h + i * sh
                    hp_in = Vector((cx, hy, cz)) + in_shift - out_n * 0.028
                    self.add_box_unity("V6_Detail_NoCol", hp_in.x, hp_in.y, hp_in.z, width - 0.08, 0.042, 0.028, self.mat("MetalZinc"), rot_y_deg=yaw, vc_mode="detail")
            # Interior side vertical C-tracks & overhead torsion drum housing
            for sgn in (-1.0, 1.0):
                itp = Vector((cx, cy + height * 0.5, cz)) + right * (sgn * (width * 0.5 + 0.04)) + in_shift - out_n * 0.025
                self.add_box_unity("V6_Detail_NoCol", itp.x, itp.y, itp.z, 0.09, height + 0.08, 0.09, self.mat("MetalDark"), rot_y_deg=yaw, vc_mode="detail")
            ihp = Vector((cx, cy + height + 0.08, cz)) + in_shift - out_n * 0.05
            self.add_box_unity("V6_Detail_NoCol", ihp.x, ihp.y, ihp.z, width + 0.18, 0.22, 0.18, self.mat("MetalDark"), rot_y_deg=yaw, bevel=0.01, vc_mode="detail")

    def add_rooftop_hvac(
        self,
        cx: float,
        cz: float,
        base_y: float,
        size: Tuple[float, float, float] = (2.6, 1.1, 1.6),
        body_mat: Optional[str] = None,
        metal_mat: Optional[str] = None,
        duct_dir: str = "X",
    ) -> None:
        """Add rooftop air-handling / HEPA unit with fan shroud, louvers & sheet-metal duct."""
        sx, sy, sz = size
        bm = body_mat or self.mat("MetalZinc")
        mm = metal_mat or self.mat("MetalDark")
        # Steel sleeper skids
        for sgn in (-0.36, 0.36):
            self.add_box_unity("V6_Detail_NoCol", cx, base_y + 0.09, cz + sgn * sz, sx + 0.14, 0.18, 0.16, mm)
        self.add_box_unity("V6_Detail_NoCol", cx, base_y + 0.18 + sy * 0.5, cz, sx, sy, sz, bm, bevel=0.04, vc_mode="detail")
        # Top condenser fan housing
        self.add_cyl_unity("V6_Detail_NoCol", cx - sx * 0.22, base_y + 0.18 + sy + 0.10, cz, min(sx, sz) * 0.30, 0.22, mm, segs=16)
        self.add_cyl_unity("V6_Detail_NoCol", cx + sx * 0.22, base_y + 0.18 + sy + 0.10, cz, min(sx, sz) * 0.30, 0.22, mm, segs=16)
        # Short supply duct
        if duct_dir.upper() == "X":
            self.add_box_unity("V6_Detail_NoCol", cx + sx * 0.72, base_y + 0.42, cz, sx * 0.55, 0.48, 0.52, bm, bevel=0.015)
        else:
            self.add_box_unity("V6_Detail_NoCol", cx, base_y + 0.42, cz + sz * 0.72, 0.52, 0.48, sz * 0.55, bm, bevel=0.015)

    def add_chimney_stack(
        self,
        cx: float,
        cz: float,
        base_y: float,
        height: float,
        radius: float,
        mat_name: str,
        cap_mat: Optional[str] = None,
        bands_mat: Optional[str] = None,
    ) -> None:
        """Add tall industrial smokestack / reactor vent with warning bands & rain collar."""
        self.add_cyl_unity("V6_Detail_NoCol", cx, base_y + height * 0.5, cz, radius, height, mat_name, segs=18, radius_top=radius * 0.78, vc_mode="detail")
        if bands_mat:
            for frac in (0.72, 0.86):
                r_f = radius * (1.0 - 0.22 * frac) + 0.02
                self.add_cyl_unity("V6_Detail_NoCol", cx, base_y + height * frac, cz, r_f, height * 0.06, bands_mat, segs=18)
        cm = cap_mat or self.mat("MetalDark")
        self.add_cyl_unity("V6_Detail_NoCol", cx, base_y + height + 0.08, cz, radius * 0.90, 0.18, cm, segs=18)

    def add_industrial_pipes(
        self,
        points_xyz: Sequence[Tuple[float, float, float]],
        radius: float,
        mat_name: str,
        flange_mat: Optional[str] = None,
        add_flanges: bool = True,
    ) -> None:
        """Connect waypoints with industrial piping and bolted flange rings."""
        fm = flange_mat or mat_name
        for i in range(len(points_xyz) - 1):
            p0 = Vector(points_xyz[i])
            p1 = Vector(points_xyz[i + 1])
            d = p1 - p0
            L = d.length
            if L < 1e-4:
                continue
            mid = (p0 + p1) * 0.5
            # Align cylinder +Y axis onto d
            dn = d / L
            # Use beam proxy for clean arbitrary orientation without Euler singularity
            self.add_beam_between_unity("V6_Detail_NoCol", (p0.x, p0.y, p0.z), (p1.x, p1.y, p1.z), radius * 2.0, radius * 2.0, mat_name, bevel=radius * 0.45)
            if add_flanges:
                self.add_beam_between_unity("V6_Detail_NoCol", (p0.x, p0.y, p0.z), (p0.x + dn.x * 0.07, p0.y + dn.y * 0.07, p0.z + dn.z * 0.07), radius * 2.8, radius * 2.8, fm, bevel=radius * 0.3)

    def add_raked_panoramic_glazing_ring(
        self,
        cx: float,
        cz: float,
        y_bot: float,
        y_top: float,
        bot_w: float,
        bot_d: float,
        top_w: float,
        top_d: float,
        frame_mat: str,
        glass_mat: str,
        mullion_cols_x: int = 5,
        mullion_cols_z: int = 5,
        glass_thick: float = 0.04,
        mullion_w: float = 0.10,
        mullion_d: float = 0.12,
    ) -> None:
        """Watertight mitered frustum ring of slanted panoramic glass, corner posts, mullions, sill & header.

        Every edge sits strictly flush on the shared bottom ring (bot_w x bot_d at y_bot)
        and top ring (top_w x top_d at y_top) so all 4 corners meet with zero gaps or spikes.
        """
        hbw, hbd = bot_w * 0.5, bot_d * 0.5
        htw, htd = top_w * 0.5, top_d * 0.5

        b_sw = Vector((cx - hbw, y_bot, cz - hbd))
        b_se = Vector((cx + hbw, y_bot, cz - hbd))
        b_ne = Vector((cx + hbw, y_bot, cz + hbd))
        b_nw = Vector((cx - hbw, y_bot, cz + hbd))

        t_sw = Vector((cx - htw, y_top, cz - htd))
        t_se = Vector((cx + htw, y_top, cz - htd))
        t_ne = Vector((cx + htw, y_top, cz + htd))
        t_nw = Vector((cx - htw, y_top, cz + htd))

        # 1) 4 exact trapezoidal glass prisms (zero corner gaps, zero overhang spikes)
        faces = (
            (b_sw, b_se, t_se, t_sw, Vector((0.0, 0.0, -1.0)), mullion_cols_x),  # South
            (b_se, b_ne, t_ne, t_se, Vector((1.0, 0.0, 0.0)), mullion_cols_z),   # East
            (b_ne, b_nw, t_nw, t_ne, Vector((0.0, 0.0, 1.0)), mullion_cols_x),   # North
            (b_nw, b_sw, t_sw, t_nw, Vector((-1.0, 0.0, 0.0)), mullion_cols_z),  # West
        )
        for b0, b1, t1, t0, horiz_out, n_cols in faces:
            e_horiz = b1 - b0
            e_up = t0 - b0
            n_out = e_horiz.cross(e_up).normalized()
            if n_out.dot(horiz_out) < 0.0:
                n_out = -n_out
            in_off = -n_out * glass_thick
            o0, o1, o2, o3 = b0, b1, t1, t0
            i0, i1, i2, i3 = o0 + in_off, o1 + in_off, o2 + in_off, o3 + in_off
            t_o0, t_o1, t_o2, t_o3 = (o0.x, o0.y, o0.z), (o1.x, o1.y, o1.z), (o2.x, o2.y, o2.z), (o3.x, o3.y, o3.z)
            t_i0, t_i1, t_i2, t_i3 = (i0.x, i0.y, i0.z), (i1.x, i1.y, i1.z), (i2.x, i2.y, i2.z), (i3.x, i3.y, i3.z)
            oh = (n_out.x, n_out.y, n_out.z)
            ih = (-n_out.x, -n_out.y, -n_out.z)
            self.add_quad_unity("V6_Glass_Col", t_o0, t_o1, t_o2, t_o3, glass_mat, out_normal_hint=oh)
            self.add_quad_unity("V6_Glass_Col", t_i0, t_i3, t_i2, t_i1, glass_mat, out_normal_hint=ih)
            self.add_quad_unity("V6_Glass_Col", t_o0, t_i0, t_i1, t_o1, glass_mat, out_normal_hint=(0.0, -1.0, 0.0))
            self.add_quad_unity("V6_Glass_Col", t_o3, t_o2, t_i2, t_i3, glass_mat, out_normal_hint=(0.0, 1.0, 0.0))
            self.add_quad_unity("V6_Glass_Col", t_o0, t_o3, t_i3, t_i0, glass_mat)
            self.add_quad_unity("V6_Glass_Col", t_o1, t_i1, t_i2, t_o2, glass_mat)

            # Bottom sill beam & top head beam sealing glazing cleanly to parapet and roof soffit
            self.add_beam_between_unity("V6_Detail_NoCol", t_o0, t_o1, mullion_d + 0.04, 0.09, frame_mat, vc_mode="trim")
            self.add_beam_between_unity("V6_Detail_NoCol", t_o3, t_o2, mullion_d + 0.04, 0.09, frame_mat, vc_mode="trim")

            # Intermediate raked mullions interpolated strictly between bottom & top corners
            cols = max(1, int(n_cols))
            for mi in range(1, cols):
                frac = mi / float(cols)
                pm_b = b0.lerp(b1, frac)
                pm_t = t0.lerp(t1, frac)
                self.add_beam_between_unity(
                    "V6_Detail_NoCol",
                    (pm_b.x, pm_b.y, pm_b.z),
                    (pm_t.x, pm_t.y, pm_t.z),
                    mullion_w, mullion_d, frame_mat, vc_mode="detail",
                )

        # 2) 4 heavy miter-aligned diagonal corner posts joining adjacent trapezoidal edges seamlessly
        corner_w = mullion_w * 1.45
        corner_d = mullion_d * 1.35
        for bc, tc in ((b_sw, t_sw), (b_se, t_se), (b_ne, t_ne), (b_nw, t_nw)):
            self.add_beam_between_unity(
                "V6_Detail_NoCol",
                (bc.x, bc.y, bc.z),
                (tc.x, tc.y, tc.z),
                corner_w, corner_d, frame_mat, vc_mode="detail", bevel=0.008,
            )

    def add_cantilever_control_cabin(
        self,
        cx: float,
        cz: float,
        base_y: float,
        width: float,
        depth: float,
        height: float,
        wall_mat: str,
        frame_mat: str,
        glass_mat: str,
        roof_mat: str,
        cant_angle_deg: float = 11.0,
    ) -> None:
        """Add iconic 360-degree outward-raked signal-box / control-tower observation cabin."""
        skirt_h = 0.70
        roof_h = 0.28
        gl_h = max(1.2, height - skirt_h - roof_h)
        y_bot = base_y + skirt_h
        y_top = y_bot + gl_h
        bot_w = width * 0.90
        bot_d = depth * 0.90
        flare = gl_h * math.tan(math.radians(max(0.0, min(22.0, abs(cant_angle_deg)))))
        top_w = bot_w + 2.0 * flare
        top_d = bot_d + 2.0 * flare

        # Solid concrete/steel parapet apron base matching exact bottom glazing ring
        self.add_box_unity("V6_HeroSolid_Col", cx, base_y + skirt_h * 0.5, cz, bot_w + 0.14, skirt_h, bot_d + 0.14, wall_mat, bevel=0.04, vc_mode="ext_wall")

        # Watertight outward-raked trapezoidal glazing ring with mitered corner posts & sills
        self.add_raked_panoramic_glazing_ring(
            cx=cx, cz=cz,
            y_bot=y_bot, y_top=y_top,
            bot_w=bot_w, bot_d=bot_d,
            top_w=top_w, top_d=top_d,
            frame_mat=frame_mat, glass_mat=glass_mat,
            mullion_cols_x=max(3, int(round(bot_w / 1.8))),
            mullion_cols_z=max(3, int(round(bot_d / 1.8))),
            glass_thick=0.04, mullion_w=0.09, mullion_d=0.11,
        )

        # Overhanging flat roof canopy flush on y_top with clean uniform projection beyond top glass ring
        ry = y_top + roof_h * 0.5
        self.add_box_unity("V6_Roof_Flat_Col", cx, ry, cz, top_w + 0.96, roof_h, top_d + 0.96, roof_mat, bevel=0.03, vc_mode="roof")
        self.add_box_unity("V6_Detail_NoCol", cx, ry + roof_h * 0.5 + 0.09, cz, bot_w * 0.55, 0.18, bot_d * 0.55, frame_mat)

    def add_tent_structure(
        self,
        cx: float,
        cz: float,
        width: float,
        depth: float,
        y_base: float,
        eave_h: float,
        ridge_h: float,
        alu_mat: str,
        rope_mat: str,
        pegs: bool = True,
    ) -> None:
        """Add DRK/NATO aluminum tent ribs, corner posts, tension guy ropes & ground stakes."""
        bays = max(2, int(round(max(width, depth) / 2.5)))
        along_x = width >= depth
        for i in range(bays + 1):
            t = (i / float(bays)) - 0.5
            if along_x:
                tx = cx + t * (width - 0.2)
                for sgn in (-1.0, 1.0):
                    pz = cz + sgn * (depth * 0.5)
                    self.add_cyl_unity("V6_Detail_NoCol", tx, y_base + eave_h * 0.5, pz, 0.045, eave_h, alu_mat, segs=8)
                self.add_beam_between_unity("V6_Detail_NoCol", (tx, y_base + eave_h, cz - depth * 0.5), (tx, y_base + ridge_h, cz), 0.06, 0.06, alu_mat)
                self.add_beam_between_unity("V6_Detail_NoCol", (tx, y_base + eave_h, cz + depth * 0.5), (tx, y_base + ridge_h, cz), 0.06, 0.06, alu_mat)
                if pegs and i in (0, bays):
                    for sgn in (-1.0, 1.0):
                        p_top = (tx, y_base + eave_h, cz + sgn * (depth * 0.5))
                        p_peg = (tx, y_base, cz + sgn * (depth * 0.5 + 1.45))
                        self.add_beam_between_unity("V6_Detail_NoCol", p_top, p_peg, 0.018, 0.018, rope_mat)
                        self.add_cyl_unity("V6_Detail_NoCol", p_peg[0], y_base + 0.14, p_peg[2], 0.03, 0.30, alu_mat, segs=6)
            else:
                tz = cz + t * (depth - 0.2)
                for sgn in (-1.0, 1.0):
                    px = cx + sgn * (width * 0.5)
                    self.add_cyl_unity("V6_Detail_NoCol", px, y_base + eave_h * 0.5, tz, 0.045, eave_h, alu_mat, segs=8)
                self.add_beam_between_unity("V6_Detail_NoCol", (cx - width * 0.5, y_base + eave_h, tz), (cx, y_base + ridge_h, tz), 0.06, 0.06, alu_mat)
                self.add_beam_between_unity("V6_Detail_NoCol", (cx + width * 0.5, y_base + eave_h, tz), (cx, y_base + ridge_h, tz), 0.06, 0.06, alu_mat)
                if pegs and i in (0, bays):
                    for sgn in (-1.0, 1.0):
                        p_top = (cx + sgn * (width * 0.5), y_base + eave_h, tz)
                        p_peg = (cx + sgn * (width * 0.5 + 1.45), y_base, tz)
                        self.add_beam_between_unity("V6_Detail_NoCol", p_top, p_peg, 0.018, 0.018, rope_mat)
                        self.add_cyl_unity("V6_Detail_NoCol", p_peg[0], y_base + 0.14, p_peg[2], 0.03, 0.30, alu_mat, segs=6)

    def add_bridge_crane(
        self,
        cx: float,
        cz: float,
        span: float,
        rail_len: float,
        y_rail: float,
        mat_yellow: str,
        mat_dark: str,
        axis: str = "X",
        hoist_pos: float = 0.35,
    ) -> None:
        """Add overhead industrial yellow double-girder bridge crane with trolley & hook."""
        t = max(-0.4, min(0.4, hoist_pos - 0.5))
        if axis.upper() == "X":
            for sgn in (-1.0, 1.0):
                self.add_box_unity("V6_Detail_NoCol", cx, y_rail, cz + sgn * (span * 0.5), rail_len, 0.24, 0.18, mat_dark)
            bx = cx + t * rail_len * 0.6
            for goff in (-0.42, 0.42):
                self.add_box_unity("V6_Detail_NoCol", bx + goff, y_rail + 0.42, cz, 0.26, 0.56, span + 0.2, mat_yellow, bevel=0.02)
            hz = cz + t * span * 0.4
            self.add_box_unity("V6_Detail_NoCol", bx, y_rail + 0.78, hz, 1.10, 0.48, 0.90, mat_dark)
            self.add_cyl_unity("V6_Detail_NoCol", bx, y_rail - 0.9, hz, 0.025, 2.2, mat_dark, segs=8)
            self.add_box_unity("V6_Detail_NoCol", bx, y_rail - 2.05, hz, 0.32, 0.36, 0.22, mat_yellow, bevel=0.02)
        else:
            for sgn in (-1.0, 1.0):
                self.add_box_unity("V6_Detail_NoCol", cx + sgn * (span * 0.5), y_rail, cz, 0.18, 0.24, rail_len, mat_dark)
            bz = cz + t * rail_len * 0.6
            for goff in (-0.42, 0.42):
                self.add_box_unity("V6_Detail_NoCol", cx, y_rail + 0.42, bz + goff, span + 0.2, 0.56, 0.26, mat_yellow, bevel=0.02)
            hx = cx + t * span * 0.4
            self.add_box_unity("V6_Detail_NoCol", hx, y_rail + 0.78, bz, 0.90, 0.48, 1.10, mat_dark)
            self.add_cyl_unity("V6_Detail_NoCol", hx, y_rail - 0.9, bz, 0.025, 2.2, mat_dark, segs=8)
            self.add_box_unity("V6_Detail_NoCol", hx, y_rail - 2.05, bz, 0.22, 0.36, 0.32, mat_yellow, bevel=0.02)

    def add_interior_trusses_and_trim(
        self,
        floor_idx: int,
        wall_trim_mat: str,
        rail_mat: Optional[str] = None,
        ceiling_grid_mat: Optional[str] = None,
        guardrail_h: float = 0.95,
        acoustic_grid: bool = False,
    ) -> None:
        """Add interior bumper/impact protection rails & optional acoustic ceiling grid on `floor_idx` (skips STAIR_VOID / double-height!)."""
        fl = self.floor_by_idx.get(floor_idx)
        if fl is None:
            return
        fy = self.floor_y(floor_idx)
        tiles = fl["tiles"]
        rgrid = fl["roomGrid"]
        next_fl = self.floor_by_idx.get(floor_idx + 1)
        next_tiles = next_fl["tiles"] if next_fl is not None else None
        top_fi = max(int(f["floorIndex"]) for f in self.floors) if self.floors else 0
        ops = self.openings_by_floor.get(floor_idx, {})
        rm = rail_mat or wall_trim_mat
        gy = self._ceil_bottom_by_floor.get(floor_idx, fy + self.fh - 0.16) - 0.015
        for z in range(self.gd):
            for x in range(self.gw):
                if str(tiles[z][x]) in ("0", "STAIR_VOID", "SOLID"):
                    continue
                rid = str(rgrid[z][x])
                has_overhead_ceiling = True
                if self._omit_top_ceiling and floor_idx == top_fi:
                    has_overhead_ceiling = False
                if next_tiles is not None and str(next_tiles[z][x]) == "STAIR_VOID":
                    has_overhead_ceiling = False
                if (floor_idx, x, z) in self._omitted_ceiling_cells or (floor_idx, x, z) in self._double_height_cells:
                    has_overhead_ceiling = False
                if floor_idx < top_fi and (rid in self._double_height_rooms_any or (floor_idx, rid) in self._double_height_rooms_by_floor):
                    has_overhead_ceiling = False
                cx, cz = self.cell_center(x, z)
                if acoustic_grid and ceiling_grid_mat and has_overhead_ceiling:
                    self.add_box_unity("V6_Detail_NoCol", cx, gy, cz, self.cs, 0.03, 0.04, ceiling_grid_mat)
                    self.add_box_unity("V6_Detail_NoCol", cx, gy, cz, 0.04, 0.03, self.cs, ceiling_grid_mat)
                for dr, (dx, dz, _) in DIR_INFO.items():
                    nx, nz = x + dx, z + dz
                    outside = nx < 0 or nx >= self.gw or nz < 0 or nz >= self.gd or str(tiles[nz][nx]) == "0"
                    if not outside or ops.get((x, z, dr)) in ("D_EXT", "WIN_SHOP", "OPEN"):
                        continue
                    ex, ez = self.edge_center(x, z, dr)
                    _, _, out_n = _face_dir_basis(dr)
                    yaw = _face_dir_yaw(dr)
                    rp = Vector((ex, fy + guardrail_h, ez)) - out_n * 0.20
                    self.add_box_unity("V6_Detail_NoCol", rp.x, rp.y, rp.z, self.cs - 0.08, 0.10, 0.04, rm, rot_y_deg=yaw, bevel=0.008)

    def add_red_cross_3d(
        self,
        cx: float,
        cy: float,
        cz: float,
        size: float,
        depth: float,
        face_dir: str | float,
        mat_name: str,
        backing_mat: Optional[str] = None,
    ) -> None:
        """Add protruding 3D illuminated pharmacy / hospital red cross."""
        yaw = _face_dir_yaw(face_dir)
        _, _, out_n = _face_dir_basis(face_dir)
        arm = size * 0.34
        if backing_mat:
            bc = Vector((cx, cy, cz)) - out_n * (depth * 0.65)
            self.add_box_unity("V6_Detail_NoCol", bc.x, bc.y, bc.z, size * 1.24, size * 1.24, depth * 0.7, backing_mat, rot_y_deg=yaw, bevel=0.02)
        self.add_box_unity("V6_Detail_NoCol", cx, cy, cz, arm, size, depth, mat_name, rot_y_deg=yaw, bevel=0.01)
        self.add_box_unity("V6_Detail_NoCol", cx, cy, cz, size, arm, depth, mat_name, rot_y_deg=yaw, bevel=0.01)

    def add_downspouts(self, mat_name: Optional[str] = None, radius: float = 0.055) -> None:
        """Add vertical rainwater downpipes at outer building corners."""
        dm = mat_name or self.mat("MetalZinc")
        f0 = self.floor_by_idx.get(0)
        if f0 is None:
            return
        tiles = f0["tiles"]
        h = self.total_height
        for vz in range(self.gd + 1):
            for vx in range(self.gw + 1):
                occ = 0
                out_dx, out_dz = 0.0, 0.0
                for dx, dz in ((-1, -1), (0, -1), (-1, 0), (0, 0)):
                    cx_g, cz_g = vx + dx, vz + dz
                    if 0 <= cx_g < self.gw and 0 <= cz_g < self.gd and str(tiles[cz_g][cx_g]) != "0":
                        occ += 1
                    else:
                        out_dx += dx + 0.5
                        out_dz += dz + 0.5
                if occ == 1:
                    len_d = max(1e-4, math.hypot(out_dx, out_dz))
                    px = self.ox + vx * self.cs + (out_dx / len_d) * 0.25
                    pz = self.oz + vz * self.cs + (out_dz / len_d) * 0.25
                    self.add_cyl_unity("V6_Detail_NoCol", px, h * 0.5, pz, radius, h, dm, segs=10)
                    for fy_b in (0.35, h * 0.5, h - 0.45):
                        self.add_cyl_unity("V6_Detail_NoCol", px, fy_b, pz, radius + 0.022, 0.06, self.mat("MetalDark"), segs=10)

    def add_exterior_stairs_or_ramp(
        self,
        cx: float,
        cz: float,
        width: float,
        length: float,
        y0: float,
        y1: float,
        face_dir: str,
        mat_name: str,
        rail_mat: Optional[str] = None,
    ) -> None:
        """Add an exterior concrete loading ramp or entrance stair podium."""
        right, _, out_n = _face_dir_basis(face_dir)
        yaw = _face_dir_yaw(face_dir)
        rise = abs(y1 - y0)
        steps = max(2, int(round(rise / 0.17)))
        sd = length / float(steps)
        sh = rise / float(steps)
        for i in range(steps):
            h_cur = (i + 1) * sh
            off_n = length * 0.5 - (i + 0.5) * sd
            sc = Vector((cx, min(y0, y1) + h_cur * 0.5, cz)) + out_n * off_n
            self.add_box_unity("V6_HeroSolid_Col", sc.x, sc.y, sc.z, width, h_cur, sd + 0.01, mat_name, rot_y_deg=yaw, bevel=0.012, vc_mode="plinth")
        if rail_mat:
            for sgn in (-1.0, 1.0):
                p_lo = Vector((cx, min(y0, y1) + 0.95, cz)) + out_n * (length * 0.5 - 0.08) + right * (sgn * (width * 0.5 - 0.06))
                p_hi = Vector((cx, max(y0, y1) + 0.95, cz)) - out_n * (length * 0.5 - 0.08) + right * (sgn * (width * 0.5 - 0.06))
                self.add_beam_between_unity("V6_Detail_NoCol", (p_lo.x, p_lo.y, p_lo.z), (p_hi.x, p_hi.y, p_hi.z), 0.045, 0.045, rail_mat)
                self.add_cyl_unity("V6_Detail_NoCol", p_lo.x, min(y0, y1) + 0.48, p_lo.z, 0.024, 0.96, rail_mat, segs=8)
                self.add_cyl_unity("V6_Detail_NoCol", p_hi.x, max(y0, y1) + 0.48, p_hi.z, 0.024, 0.96, rail_mat, segs=8)

    # -----------------------------------------------------------------------
    # Finalization & Parameterized Export
    # -----------------------------------------------------------------------

    def finalize(self, collection: Optional[bpy.types.Collection] = None) -> List[bpy.types.Object]:
        """Materialize all non-empty sub-mesh buckets into Blender objects."""
        objs: List[bpy.types.Object] = []
        for name in sorted(self.buckets.keys()):
            obj = self.buckets[name].to_object(collection=collection)
            if obj is not None:
                objs.append(obj)
        self.buckets.clear()
        return objs


def export_poi_v6_fbx(objs: Sequence[bpy.types.Object], out_path: str) -> str:
    """Export provided sub-mesh objects as a single multi-object Unity-ready asset.

    `out_path` must be passed by the caller (this library module contains zero
    hardcoded asset paths or output filenames).
    """
    valid_objs = [o for o in objs if o is not None and o.type == "MESH" and len(o.data.polygons) > 0]
    if not valid_objs:
        raise RuntimeError(f"export_poi_v6_fbx: no non-empty mesh objects supplied for {out_path}")

    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)

    for obj in valid_objs:
        # Enforce outward normals & active linear color attribute
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(obj.data)
        bm.free()
        col_attr = obj.data.color_attributes.get("Col")
        if col_attr is not None:
            obj.data.color_attributes.active_color = col_attr
        for poly in obj.data.polygons:
            poly.use_smooth = False
        obj.select_set(True)

    bpy.context.view_layer.objects.active = valid_objs[0]
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=abs_out,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        bake_space_transform=True,
        colors_type="LINEAR",
        path_mode="AUTO",
    )
    return abs_out
