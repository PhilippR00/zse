"""
ZSE POI V6 Photorealistic Door & Portal Builder (Blender 5.0)
=============================================================
Single-owner generator for all 16 POI-V6 door & portal FBX assets:
  Assets/_Project/Art/Models/Architecture/POI_V6_Doors/POI_V6_Door_*.fbx

Plus optional 4x4 studio LookDev contact sheet (leaves posed open at 112 deg):
  Docs/Art/POI_V6/LookDev/poi_v6_doors_sheet.png

Coordinate Convention (matches poi_v6_common.py & Unity WorldCompilerEditor):
  - Unity local space: +X right, +Y up, +Z swing-into direction.
  - Origin (0, 0, 0) = bottom-center of wall opening (floor y=0, wall center z=0).
  - FBX export (axis_forward='-Z', axis_up='Y', bake_space_transform=True)
    maps Blender (bx, by, bz) -> Unity (-bx, +bz, -by); inverse is u2b(x,y,z)=(-x,-z,y).
  - Sub-objects preserve exact non-zero hinge pivot locations via object.location
    (transform_apply runs with location=False, rotation=True, scale=True).

Exact Material Slots (Zero-VRAM remapping in Unity):
  Slot_Frame | Slot_Leaf | Slot_Glass | Slot_Hardware | Slot_Accent | Slot_Tent

CLI Usage:
  blender --background --python Tools/Blender/build_poi_v6_doors.py -- --all
  blender --background --python Tools/Blender/build_poi_v6_doors.py -- --all --render-sheet
  blender --background --python Tools/Blender/build_poi_v6_doors.py -- --only ClinicDoubleSwing_1Cell
  blender --background --python Tools/Blender/build_poi_v6_doors.py -- --verify-pivots
"""

from __future__ import annotations

import argparse
import math
import os
import sys
import tempfile
from typing import Dict, List, Optional, Sequence, Tuple

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

_SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if _SCRIPT_DIR not in sys.path:
    sys.path.insert(0, _SCRIPT_DIR)

import poi_v6_common as common  # noqa: E402

u2b = common.u2b
b2u = common.b2u
_unity_rot_to_blender = common._unity_rot_to_blender

# ---------------------------------------------------------------------------
# Constants & Canonical Asset Registry (16 FBXs)
# ---------------------------------------------------------------------------

REPO_ROOT = os.path.abspath(os.path.join(_SCRIPT_DIR, "..", ".."))
DEFAULT_OUT_DIR = os.path.join(
    REPO_ROOT, "Assets", "_Project", "Art", "Models", "Architecture", "POI_V6_Doors"
)
DEFAULT_SHEET_PATH = os.path.join(
    REPO_ROOT, "Docs", "Art", "POI_V6", "LookDev", "poi_v6_doors_sheet.png"
)

SLOT_FRAME = "Slot_Frame"
SLOT_LEAF = "Slot_Leaf"
SLOT_GLASS = "Slot_Glass"
SLOT_HARDWARE = "Slot_Hardware"
SLOT_ACCENT = "Slot_Accent"
SLOT_TENT = "Slot_Tent"

ALLOWED_SLOTS = (
    SLOT_FRAME,
    SLOT_LEAF,
    SLOT_GLASS,
    SLOT_HARDWARE,
    SLOT_ACCENT,
    SLOT_TENT,
)

# Exact wall cutout dimensions (matches WorldCompilerEditor & poi_v6_common)
APERTURE_1_W = 1.50
APERTURE_1_H = 2.38
ARCH_1_HW = 0.81
ARCH_1_TOP = 2.44

APERTURE_2_W = 3.50
APERTURE_2_H = 2.85
ARCH_2_HW = 1.82
ARCH_2_TOP = 2.92

DEPTH_INT = 0.22    # Interior-capable (0.16m int walls, recessed in 0.32..0.36m ext walls)
DEPTH_EXT = 0.36    # Exterior hero portals
DEPTH_BLAST = 0.38  # Armored bunker bulkhead

UV_SCALE = 0.5      # 1 UV tile = 2.0 m


# Default preview material properties (Unity remaps by exact Slot_* name)
SLOT_PREVIEW_BASE: Dict[str, Tuple[Tuple[float, float, float, float], float, float, float]] = {
    SLOT_FRAME:    ((0.26, 0.28, 0.30, 1.0), 0.42, 0.35, 0.0),
    SLOT_LEAF:     ((0.52, 0.54, 0.56, 1.0), 0.46, 0.15, 0.0),
    SLOT_GLASS:    ((0.68, 0.78, 0.84, 0.36), 0.06, 0.0, 0.78),
    SLOT_HARDWARE: ((0.78, 0.80, 0.82, 1.0), 0.22, 0.96, 0.0),
    SLOT_ACCENT:   ((0.12, 0.13, 0.14, 1.0), 0.58, 0.18, 0.0),
    SLOT_TENT:     ((0.76, 0.74, 0.67, 1.0), 0.86, 0.0, 0.0),
}

# Per-door LookDev tint overrides (applied ONLY during LookDev render scene, never exported)
LOOKDEV_TINTS: Dict[str, Dict[str, Tuple[Tuple[float, float, float, float], float, float, float]]] = {
    "AutoSlideGlass_1Cell": {
        SLOT_FRAME:    ((0.20, 0.22, 0.25, 1.0), 0.32, 0.82, 0.0),
        SLOT_LEAF:     ((0.22, 0.24, 0.27, 1.0), 0.30, 0.84, 0.0),
        SLOT_GLASS:    ((0.62, 0.76, 0.82, 0.34), 0.05, 0.0, 0.82),
        SLOT_ACCENT:   ((0.08, 0.09, 0.10, 1.0), 0.42, 0.15, 0.0),
    },
    "AutoSlideGlass_2Cell": {
        SLOT_FRAME:    ((0.20, 0.22, 0.25, 1.0), 0.32, 0.82, 0.0),
        SLOT_LEAF:     ((0.22, 0.24, 0.27, 1.0), 0.30, 0.84, 0.0),
        SLOT_GLASS:    ((0.62, 0.76, 0.82, 0.34), 0.05, 0.0, 0.82),
        SLOT_ACCENT:   ((0.08, 0.09, 0.10, 1.0), 0.42, 0.15, 0.0),
    },
    "ClinicDoubleSwing_1Cell": {
        SLOT_FRAME:    ((0.76, 0.79, 0.81, 1.0), 0.38, 0.18, 0.0),
        SLOT_LEAF:     ((0.86, 0.89, 0.90, 1.0), 0.36, 0.04, 0.0),
        SLOT_GLASS:    ((0.68, 0.82, 0.86, 0.38), 0.06, 0.0, 0.76),
        SLOT_ACCENT:   ((0.12, 0.13, 0.14, 1.0), 0.56, 0.10, 0.0),
    },
    "ClinicDoubleSwing_2Cell": {
        SLOT_FRAME:    ((0.76, 0.79, 0.81, 1.0), 0.38, 0.18, 0.0),
        SLOT_LEAF:     ((0.86, 0.89, 0.90, 1.0), 0.36, 0.04, 0.0),
        SLOT_GLASS:    ((0.68, 0.82, 0.86, 0.38), 0.06, 0.0, 0.76),
        SLOT_ACCENT:   ((0.12, 0.13, 0.14, 1.0), 0.56, 0.10, 0.0),
    },
    "GlassAluDouble_1Cell": {
        SLOT_FRAME:    ((0.18, 0.21, 0.24, 1.0), 0.34, 0.86, 0.0),
        SLOT_LEAF:     ((0.24, 0.27, 0.30, 1.0), 0.32, 0.84, 0.0),
        SLOT_GLASS:    ((0.60, 0.74, 0.80, 0.32), 0.04, 0.0, 0.84),
        SLOT_ACCENT:   ((0.10, 0.11, 0.12, 1.0), 0.56, 0.12, 0.0),
    },
    "GlassAluDouble_2Cell": {
        SLOT_FRAME:    ((0.18, 0.21, 0.24, 1.0), 0.34, 0.86, 0.0),
        SLOT_LEAF:     ((0.24, 0.27, 0.30, 1.0), 0.32, 0.84, 0.0),
        SLOT_GLASS:    ((0.60, 0.74, 0.80, 0.32), 0.04, 0.0, 0.84),
        SLOT_ACCENT:   ((0.10, 0.11, 0.12, 1.0), 0.56, 0.12, 0.0),
    },
    "HistoricPortalDouble_1Cell": {
        SLOT_FRAME:    ((0.30, 0.20, 0.13, 1.0), 0.58, 0.0, 0.0),
        SLOT_LEAF:     ((0.40, 0.25, 0.14, 1.0), 0.48, 0.0, 0.0),
        SLOT_HARDWARE: ((0.72, 0.58, 0.30, 1.0), 0.28, 0.94, 0.0),
        SLOT_GLASS:    ((0.70, 0.74, 0.68, 0.44), 0.10, 0.0, 0.72),
    },
    "HistoricPortalDouble_2Cell": {
        SLOT_FRAME:    ((0.52, 0.46, 0.38, 1.0), 0.74, 0.0, 0.0),
        SLOT_LEAF:     ((0.36, 0.22, 0.12, 1.0), 0.46, 0.0, 0.0),
        SLOT_HARDWARE: ((0.72, 0.58, 0.30, 1.0), 0.28, 0.94, 0.0),
        SLOT_GLASS:    ((0.70, 0.74, 0.68, 0.42), 0.10, 0.0, 0.74),
    },
    "HistoricPortalGothic_1Cell": {
        SLOT_FRAME:    ((0.48, 0.44, 0.38, 1.0), 0.80, 0.0, 0.0),
        SLOT_LEAF:     ((0.26, 0.16, 0.10, 1.0), 0.62, 0.0, 0.0),
        SLOT_ACCENT:   ((0.10, 0.10, 0.11, 1.0), 0.46, 0.84, 0.0),
        SLOT_HARDWARE: ((0.16, 0.16, 0.17, 1.0), 0.40, 0.88, 0.0),
        SLOT_GLASS:    ((0.38, 0.50, 0.68, 0.52), 0.12, 0.0, 0.64),
    },
    "IndustrialSteelDouble_1Cell": {
        SLOT_FRAME:    ((0.24, 0.28, 0.31, 1.0), 0.46, 0.74, 0.0),
        SLOT_LEAF:     ((0.34, 0.40, 0.44, 1.0), 0.44, 0.68, 0.0),
        SLOT_ACCENT:   ((0.10, 0.11, 0.12, 1.0), 0.62, 0.16, 0.0),
        SLOT_GLASS:    ((0.64, 0.70, 0.72, 0.48), 0.18, 0.0, 0.62),
    },
    "IndustrialSteelDouble_2Cell": {
        SLOT_FRAME:    ((0.24, 0.28, 0.31, 1.0), 0.46, 0.74, 0.0),
        SLOT_LEAF:     ((0.34, 0.40, 0.44, 1.0), 0.44, 0.68, 0.0),
        SLOT_ACCENT:   ((0.10, 0.11, 0.12, 1.0), 0.62, 0.16, 0.0),
        SLOT_GLASS:    ((0.64, 0.70, 0.72, 0.48), 0.18, 0.0, 0.62),
    },
    "BunkerBlast_1Cell": {
        SLOT_FRAME:    ((0.22, 0.24, 0.21, 1.0), 0.56, 0.76, 0.0),
        SLOT_LEAF:     ((0.28, 0.31, 0.26, 1.0), 0.52, 0.72, 0.0),
        SLOT_HARDWARE: ((0.56, 0.56, 0.52, 1.0), 0.34, 0.90, 0.0),
        SLOT_ACCENT:   ((0.10, 0.11, 0.10, 1.0), 0.62, 0.35, 0.0),
        SLOT_GLASS:    ((0.52, 0.66, 0.60, 0.50), 0.14, 0.0, 0.60),
    },
    "TentVestibule_1Cell": {
        SLOT_FRAME:    ((0.58, 0.61, 0.64, 1.0), 0.34, 0.88, 0.0),
        SLOT_TENT:     ((0.82, 0.79, 0.68, 1.0), 0.88, 0.0, 0.0),
        SLOT_GLASS:    ((0.66, 0.80, 0.88, 0.48), 0.18, 0.0, 0.66),
        SLOT_ACCENT:   ((0.12, 0.13, 0.12, 1.0), 0.82, 0.05, 0.0),
    },
    "ClinicSingle_1Cell": {
        SLOT_FRAME:    ((0.76, 0.79, 0.81, 1.0), 0.38, 0.18, 0.0),
        SLOT_LEAF:     ((0.86, 0.89, 0.90, 1.0), 0.36, 0.04, 0.0),
        SLOT_GLASS:    ((0.72, 0.82, 0.85, 0.58), 0.32, 0.0, 0.54),
        SLOT_ACCENT:   ((0.12, 0.13, 0.14, 1.0), 0.56, 0.10, 0.0),
    },
    "SteelSingle_1Cell": {
        SLOT_FRAME:    ((0.25, 0.28, 0.31, 1.0), 0.48, 0.74, 0.0),
        SLOT_LEAF:     ((0.36, 0.41, 0.44, 1.0), 0.45, 0.68, 0.0),
        SLOT_ACCENT:   ((0.10, 0.11, 0.12, 1.0), 0.62, 0.16, 0.0),
        SLOT_GLASS:    ((0.64, 0.70, 0.72, 0.48), 0.18, 0.0, 0.62),
    },
    "HistoricSingleGlass_1Cell": {
        SLOT_FRAME:    ((0.80, 0.78, 0.73, 1.0), 0.50, 0.0, 0.0),
        SLOT_LEAF:     ((0.46, 0.31, 0.19, 1.0), 0.48, 0.0, 0.0),
        SLOT_HARDWARE: ((0.72, 0.58, 0.30, 1.0), 0.28, 0.94, 0.0),
        SLOT_GLASS:    ((0.72, 0.78, 0.76, 0.38), 0.08, 0.0, 0.76),
    },
}


# ---------------------------------------------------------------------------
# Material & DoorMeshBuilder (supports per-polygon smooth + exact Slot_* mats)
# ---------------------------------------------------------------------------

def get_or_create_slot_material(
    slot_name: str,
    override_props: Optional[Tuple[Tuple[float, float, float, float], float, float, float]] = None,
    mat_suffix: str = "",
) -> bpy.types.Material:
    if slot_name not in ALLOWED_SLOTS:
        raise ValueError(f"Illegal material slot '{slot_name}' (allowed: {ALLOWED_SLOTS})")
    full_name = f"{slot_name}{mat_suffix}"
    mat = bpy.data.materials.get(full_name)
    if mat is not None and override_props is None:
        return mat
    if mat is None:
        mat = bpy.data.materials.new(name=full_name)
    mat.use_nodes = True
    rgba, rough, metal, trans = override_props if override_props is not None else SLOT_PREVIEW_BASE[slot_name]
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf is not None:
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal
        if "Transmission Weight" in bsdf.inputs:
            bsdf.inputs["Transmission Weight"].default_value = trans
        if trans > 0.0:
            if "IOR" in bsdf.inputs:
                bsdf.inputs["IOR"].default_value = 1.50
            if "Alpha" in bsdf.inputs:
                bsdf.inputs["Alpha"].default_value = rgba[3]
    return mat


class DoorPartBucket:
    """Manifold bmesh accumulator built in one sub-object's Unity local frame."""

    def __init__(self, name: str, pivot_u: Tuple[float, float, float] = (0.0, 0.0, 0.0)):
        self.name = name
        self.pivot_u = pivot_u
        self.bm = bmesh.new()
        self.uv_layer = self.bm.loops.layers.uv.verify()
        self.col_layer = self.bm.loops.layers.float_color.new("_vc_lin")
        self.smooth_layer = self.bm.faces.layers.int.new("_smooth")
        self.mat_to_idx: Dict[str, int] = {}
        self.idx_to_mat: List[str] = []

    def mat_idx(self, mat_name: str) -> int:
        if mat_name not in ALLOWED_SLOTS:
            raise ValueError(f"Disallowed material slot '{mat_name}' on {self.name}")
        idx = self.mat_to_idx.get(mat_name)
        if idx is None:
            idx = len(self.idx_to_mat)
            self.mat_to_idx[mat_name] = idx
            self.idx_to_mat.append(mat_name)
        return idx

    def merge_bm(
        self,
        src_bm: bmesh.types.BMesh,
        mat_name: str,
        smooth: bool = False,
        uv_scale: float = UV_SCALE,
        grime: float = 0.06,
        moss: float = 0.0,
        wear: float = 0.08,
    ) -> None:
        if len(src_bm.faces) == 0:
            src_bm.free()
            return
        bmesh.ops.recalc_face_normals(src_bm, faces=src_bm.faces)
        m_idx = self.mat_idx(mat_name)
        v_map = {v.index: self.bm.verts.new(v.co) for v in src_bm.verts}
        px, py, pz = self.pivot_u
        for f in src_bm.faces:
            try:
                nf = self.bm.faces.new([v_map[v.index] for v in f.verts])
            except ValueError:
                continue
            nf.material_index = m_idx
            nf[self.smooth_layer] = 1 if smooth else 0
            nf.normal_update()
            n_b = nf.normal
            nux, nuy, nuz = b2u(n_b.x, n_b.y, n_b.z)
            ax, ay, az = abs(nux), abs(nuy), abs(nuz)
            for l in nf.loops:
                co = l.vert.co
                lx, ly, lz = b2u(co.x, co.y, co.z)
                wx, wy, wz = lx + px, ly + py, lz + pz
                if ay >= ax and ay >= az:
                    u, v = wx * uv_scale, wz * uv_scale
                elif ax >= ay and ax >= az:
                    u, v = wz * uv_scale, wy * uv_scale
                else:
                    u, v = wx * uv_scale, wy * uv_scale
                l[self.uv_layer].uv = (u, v)
                # Subtle height-based weathering matching ZSE/EnvironmentPBR v2 (inverted linear Col)
                g_loc = grime + max(0.0, 1.0 - max(0.0, wy) / 0.45) * 0.14
                w_loc = wear + (0.08 if abs(nuy) < 0.4 else 0.0)
                l[self.col_layer] = (
                    max(0.0, min(1.0, 1.0 - g_loc)),
                    max(0.0, min(1.0, 1.0 - moss)),
                    max(0.0, min(1.0, 1.0 - w_loc)),
                    1.0,
                )
        src_bm.free()

    def box(
        self,
        cx: float, cy: float, cz: float,
        sx: float, sy: float, sz: float,
        mat: str,
        rot_x: float = 0.0, rot_y: float = 0.0, rot_z: float = 0.0,
        bevel: float = 0.004,
        bev_segs: int = 1,
        smooth: bool = False,
        grime: float = 0.06,
        wear: float = 0.08,
    ) -> None:
        if sx < 1e-4 or sy < 1e-4 or sz < 1e-4:
            return
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=Vector((sx, sz, sy)), verts=bm.verts)
        if bevel > 1e-4:
            bmesh.ops.bevel(
                bm,
                geom=list(bm.edges),
                offset=min(bevel, min(sx, sy, sz) * 0.30),
                segments=max(1, int(bev_segs)),
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
        rm = _unity_rot_to_blender(rot_x, rot_y, rot_z)
        bmesh.ops.transform(bm, matrix=Matrix.Translation(u2b(cx, cy, cz)) @ rm.to_4x4(), verts=bm.verts)
        self.merge_bm(bm, mat, smooth=smooth, grime=grime, wear=wear)

    def box_bounds(
        self,
        x0: float, x1: float, y0: float, y1: float, z0: float, z1: float,
        mat: str,
        bevel: float = 0.003,
        bev_segs: int = 1,
        smooth: bool = False,
        grime: float = 0.06,
        wear: float = 0.08,
    ) -> None:
        self.box(
            (x0 + x1) * 0.5, (y0 + y1) * 0.5, (z0 + z1) * 0.5,
            abs(x1 - x0), abs(y1 - y0), abs(z1 - z0),
            mat, bevel=bevel, bev_segs=bev_segs, smooth=smooth, grime=grime, wear=wear,
        )

    def cyl(
        self,
        cx: float, cy: float, cz: float,
        radius: float, height: float,
        mat: str,
        segs: int = 16,
        rot_x: float = 0.0, rot_y: float = 0.0, rot_z: float = 0.0,
        radius_top: Optional[float] = None,
        bevel: float = 0.0,
        smooth: bool = True,
        grime: float = 0.05,
        wear: float = 0.10,
    ) -> None:
        r2 = radius if radius_top is None else max(0.0, radius_top)
        if height < 1e-4 or (radius < 1e-4 and r2 < 1e-4):
            return
        bm = bmesh.new()
        bmesh.ops.create_cone(
            bm,
            cap_ends=True,
            cap_tris=False,
            segments=max(6, int(segs)),
            radius1=max(0.0, radius),
            radius2=r2,
            depth=height,
        )
        if bevel > 1e-4 and radius > 1e-4 and r2 > 1e-4:
            cap_edges = [
                e for e in bm.edges
                if len(e.link_faces) == 2 and abs(e.link_faces[0].normal.dot(e.link_faces[1].normal)) < 0.45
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
        rm = _unity_rot_to_blender(rot_x, rot_y, rot_z)
        bmesh.ops.transform(bm, matrix=Matrix.Translation(u2b(cx, cy, cz)) @ rm.to_4x4(), verts=bm.verts)
        self.merge_bm(bm, mat, smooth=smooth, grime=grime, wear=wear)

    def beam(
        self,
        p0: Tuple[float, float, float],
        p1: Tuple[float, float, float],
        sx: float, sz: float,
        mat: str,
        bevel: float = 0.002,
        smooth: bool = False,
    ) -> None:
        v0 = u2b(*p0)
        v1 = u2b(*p1)
        delta = v1 - v0
        length = delta.length
        if length < 1e-4:
            return
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=Vector((sx, sz, length)), verts=bm.verts)
        if bevel > 1e-4:
            bmesh.ops.bevel(
                bm,
                geom=list(bm.edges),
                offset=min(bevel, min(sx, sz, length) * 0.25),
                segments=1,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
        quat = Vector((0.0, 0.0, 1.0)).rotation_difference(delta.normalized())
        mid = (v0 + v1) * 0.5
        bmesh.ops.transform(bm, matrix=Matrix.Translation(mid) @ quat.to_matrix().to_4x4(), verts=bm.verts)
        self.merge_bm(bm, mat, smooth=smooth)

    def tube_between(
        self,
        p0: Tuple[float, float, float],
        p1: Tuple[float, float, float],
        radius: float,
        mat: str,
        segs: int = 12,
        smooth: bool = True,
    ) -> None:
        v0 = u2b(*p0)
        v1 = u2b(*p1)
        delta = v1 - v0
        length = delta.length
        if length < 1e-4:
            return
        bm = bmesh.new()
        bmesh.ops.create_cone(
            bm, cap_ends=True, cap_tris=False,
            segments=max(6, segs), radius1=radius, radius2=radius, depth=length,
        )
        quat = Vector((0.0, 0.0, 1.0)).rotation_difference(delta.normalized())
        mid = (v0 + v1) * 0.5
        bmesh.ops.transform(bm, matrix=Matrix.Translation(mid) @ quat.to_matrix().to_4x4(), verts=bm.verts)
        self.merge_bm(bm, mat, smooth=smooth)

    def torus_ring(
        self,
        cx: float, cy: float, cz: float,
        major_r: float, minor_r: float,
        mat: str,
        major_segs: int = 24,
        minor_segs: int = 10,
        axis: str = "Z",
        smooth: bool = True,
    ) -> None:
        """Closed manifold ring centered at (cx,cy,cz) with hole along Unity axis ('X','Y','Z')."""
        bm = bmesh.new()
        rings = []
        for i in range(major_segs):
            th = (2.0 * math.pi * i) / major_segs
            ct, st = math.cos(th), math.sin(th)
            loop = []
            for j in range(minor_segs):
                ph = (2.0 * math.pi * j) / minor_segs
                cp, sp = math.cos(ph), math.sin(ph)
                rr = major_r + minor_r * cp
                if axis == "Z":
                    pu = (cx + rr * ct, cy + rr * st, cz + minor_r * sp)
                elif axis == "Y":
                    pu = (cx + rr * ct, cy + minor_r * sp, cz + rr * st)
                else:
                    pu = (cx + minor_r * sp, cy + rr * ct, cz + rr * st)
                loop.append(bm.verts.new(u2b(*pu)))
            rings.append(loop)
        for i in range(major_segs):
            r0 = rings[i]
            r1 = rings[(i + 1) % major_segs]
            for j in range(minor_segs):
                jn = (j + 1) % minor_segs
                try:
                    bm.faces.new([r0[j], r1[j], r1[jn], r0[jn]])
                except ValueError:
                    pass
        self.merge_bm(bm, mat, smooth=smooth)

    def prism_xy(
        self,
        pts_xy: Sequence[Tuple[float, float]],
        z0: float, z1: float,
        mat: str,
        bevel: float = 0.0,
        smooth: bool = False,
    ) -> None:
        """Closed manifold prism extruded along Unity Z from polygon [(ux, uy), ...]."""
        if len(pts_xy) < 3 or abs(z1 - z0) < 1e-5:
            return
        bm = bmesh.new()
        front = [bm.verts.new(u2b(x, y, z0)) for (x, y) in pts_xy]
        back = [bm.verts.new(u2b(x, y, z1)) for (x, y) in pts_xy]
        n = len(pts_xy)
        try:
            bm.faces.new(front)
            bm.faces.new(list(reversed(back)))
        except ValueError:
            bm.free()
            return
        for i in range(n):
            inext = (i + 1) % n
            try:
                bm.faces.new([front[i], back[i], back[inext], front[inext]])
            except ValueError:
                pass
        if bevel > 1e-4:
            bmesh.ops.bevel(
                bm,
                geom=list(bm.edges),
                offset=bevel,
                segments=1,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
        self.merge_bm(bm, mat, smooth=smooth)

    def swept_profile(
        self,
        rings_unity: Sequence[Sequence[Tuple[float, float, float]]],
        mat: str,
        closed_caps: bool = True,
        smooth: bool = True,
    ) -> None:
        """Closed loft through equal-length rings of Unity-space vertices."""
        if len(rings_unity) < 2:
            return
        rn = len(rings_unity[0])
        if rn < 3:
            return
        bm = bmesh.new()
        vrings = [[bm.verts.new(u2b(*p)) for p in ring] for ring in rings_unity]
        for i in range(len(vrings) - 1):
            a, b = vrings[i], vrings[i + 1]
            for j in range(rn):
                jn = (j + 1) % rn
                try:
                    bm.faces.new([a[j], b[j], b[jn], a[jn]])
                except ValueError:
                    pass
        if closed_caps:
            try:
                bm.faces.new(list(reversed(vrings[0])))
                bm.faces.new(vrings[-1])
            except ValueError:
                pass
        self.merge_bm(bm, mat, smooth=smooth)

    def to_object(self, collection: Optional[bpy.types.Collection] = None) -> Optional[bpy.types.Object]:
        if len(self.bm.faces) == 0:
            self.bm.free()
            return None
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)

        saved_cols: List[Tuple[float, float, float, float]] = []
        saved_smooth: List[bool] = []
        for f in self.bm.faces:
            saved_smooth.append(bool(f[self.smooth_layer]))
            for l in f.loops:
                c = l[self.col_layer]
                saved_cols.append((float(c[0]), float(c[1]), float(c[2]), float(c[3])))

        self.bm.loops.layers.float_color.remove(self.col_layer)
        self.bm.faces.layers.int.remove(self.smooth_layer)

        mesh = bpy.data.meshes.new(self.name + "_Mesh")
        self.bm.to_mesh(mesh)
        self.bm.free()

        for mat_name in self.idx_to_mat:
            mesh.materials.append(get_or_create_slot_material(mat_name))

        col_attr = mesh.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
        li = 0
        for pi, poly in enumerate(mesh.polygons):
            poly.use_smooth = saved_smooth[pi] if pi < len(saved_smooth) else False
            for loop_idx in poly.loop_indices:
                col_attr.data[loop_idx].color = saved_cols[li] if li < len(saved_cols) else (1.0, 1.0, 1.0, 1.0)
                li += 1
        mesh.color_attributes.active_color = col_attr
        mesh.color_attributes.render_color_index = list(mesh.color_attributes).index(col_attr)

        obj = bpy.data.objects.new(self.name, mesh)
        obj.location = u2b(*self.pivot_u)
        col = collection if collection is not None else bpy.context.collection
        col.objects.link(obj)
        return obj


def export_door_fbx(objs: Sequence[bpy.types.Object], out_path: str) -> str:
    """Export door sub-objects with exact poi_v6_common FBX settings while preserving smooth flags."""
    valid = [o for o in objs if o is not None and o.type == "MESH" and len(o.data.polygons) > 0]
    if not valid:
        raise RuntimeError(f"export_door_fbx: no valid mesh objects for {out_path}")

    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)

    for o in valid:
        # Preserve per-face smooth shading while re-verifying outward normals
        saved_smooth = [p.use_smooth for p in o.data.polygons]
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(o.data)
        bm.free()
        for pi, p in enumerate(o.data.polygons):
            if pi < len(saved_smooth):
                p.use_smooth = saved_smooth[pi]
        col_attr = o.data.color_attributes.get("Col")
        if col_attr is not None:
            o.data.color_attributes.active_color = col_attr
        o.select_set(True)

    bpy.context.view_layer.objects.active = valid[0]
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


# ---------------------------------------------------------------------------
# Reusable Architectural Hardware & Sub-Assembly Helpers (Local Leaf Coords!)
# ---------------------------------------------------------------------------

def add_frame_shell(
    f: DoorPartBucket,
    half_w: float,
    h: float,
    arch_hw: float,
    arch_top: float,
    depth: float,
    jamb_w: float = 0.06,
    head_h: float = 0.06,
    arch_t: float = 0.024,
    sill_h: float = 0.018,
    sill_mat: str = SLOT_HARDWARE,
    frame_mat: str = SLOT_FRAME,
    add_gasket: bool = True,
    gasket_z_off: float = 0.0,
    bevel: float = 0.004,
) -> None:
    """Build beveled perimeter frame jambs, header, dual-side casing lips & threshold sill."""
    hd = depth * 0.5
    # Left & right structural jambs filling full wall thickness
    f.box_bounds(-half_w, -half_w + jamb_w, 0.0, h, -hd, hd, frame_mat, bevel=bevel)
    f.box_bounds(half_w - jamb_w, half_w, 0.0, h, -hd, hd, frame_mat, bevel=bevel)
    # Header/lintel
    f.box_bounds(-half_w + jamb_w - 0.002, half_w - jamb_w + 0.002, h - head_h, h, -hd, hd, frame_mat, bevel=bevel)
    # Overlapping architrave casing lips on BOTH faces (-Z and +Z) for zero seam gaps
    for sgn in (-1.0, 1.0):
        z0 = sgn * hd if sgn > 0 else -hd - arch_t
        z1 = hd + arch_t if sgn > 0 else sgn * hd
        f.box_bounds(-arch_hw, -half_w + jamb_w + 0.004, 0.0, arch_top, z0, z1, frame_mat, bevel=0.004)
        f.box_bounds(half_w - jamb_w - 0.004, arch_hw, 0.0, arch_top, z0, z1, frame_mat, bevel=0.004)
        f.box_bounds(-arch_hw, arch_hw, h - head_h - 0.004, arch_top, z0, z1, frame_mat, bevel=0.004)
    # Low metallic/beveled threshold sill
    f.box_bounds(-half_w + 0.004, half_w - 0.004, 0.0, sill_h, -hd - 0.015, hd + 0.015, sill_mat, bevel=0.003)
    # Dark perimeter weather/acoustic stop gasket strip
    if add_gasket:
        gz = hd - 0.055 + gasket_z_off
        f.box_bounds(-half_w + jamb_w, -half_w + jamb_w + 0.016, sill_h, h - head_h, gz - 0.012, gz + 0.006, SLOT_ACCENT, bevel=0.002)
        f.box_bounds(half_w - jamb_w - 0.016, half_w - jamb_w, sill_h, h - head_h, gz - 0.012, gz + 0.006, SLOT_ACCENT, bevel=0.002)
        f.box_bounds(-half_w + jamb_w, half_w - jamb_w, h - head_h - 0.016, h - head_h, gz - 0.012, gz + 0.006, SLOT_ACCENT, bevel=0.002)


def add_barrel_hinges(
    leaf: DoorPartBucket,
    ys: Sequence[float],
    height: float = 0.115,
    radius: float = 0.013,
    leaf_t: float = 0.05,
    mat: str = SLOT_HARDWARE,
    finial: bool = False,
    sign_x: float = 1.0,
) -> None:
    """Visible multi-knuckle barrel hinges centered strictly on the leaf's hinge pivot axis (0, y, 0)."""
    for y in ys:
        # Three stacked knuckle segments with dark separator shadow grooves
        kn_h = height / 3.0
        for k in (-1, 0, 1):
            ky = y + k * (kn_h + 0.002)
            leaf.cyl(0.0, ky, 0.0, radius, kn_h - 0.003, mat, segs=14, bevel=0.0015)
        # Mounting strap plate wrapping hinge edge onto both front (+Z) and back (-Z) faces
        leaf.box(sign_x * 0.032, y, 0.001, 0.062, height * 0.85, 0.007, mat, bevel=0.0015)
        leaf.box(sign_x * 0.032, y, -leaf_t - 0.001, 0.062, height * 0.85, 0.007, mat, bevel=0.0015)
        if finial:
            for sgn_y in (-1.0, 1.0):
                leaf.cyl(0.0, y + sgn_y * (height * 0.5 + 0.014), 0.0, radius * 0.72, 0.024, mat, segs=12, radius_top=(0.002 if sgn_y > 0 else radius * 0.72))


def add_door_closer_body(
    f: DoorPartBucket,
    x_center: float,
    y_top: float,
    z_face: float,
    width: float = 0.24,
    height: float = 0.068,
    depth: float = 0.058,
    mat: str = SLOT_HARDWARE,
) -> None:
    """Overhead hydraulic door closer body mounted on the +Z header face."""
    f.box(x_center, y_top, z_face + depth * 0.5, width, height, depth, mat, bevel=0.006, bev_segs=2)
    f.box(x_center, y_top, z_face + depth * 0.5, width + 0.010, height * 0.55, depth * 0.45, SLOT_ACCENT, bevel=0.003)
    # Vertical spindle cap under body
    f.cyl(x_center, y_top - height * 0.5 - 0.008, z_face + depth * 0.52, 0.012, 0.020, mat, segs=10)


def add_closer_arm_on_leaf(
    leaf: DoorPartBucket,
    sign_x: float,
    y_mount: float,
    z_leaf_front: float,
    reach: float = 0.24,
    mat: str = SLOT_HARDWARE,
) -> None:
    """Folded articulated scissor arm on the top +Z rail of a door leaf."""
    p0 = (sign_x * reach * 0.45, y_mount, z_leaf_front + 0.012)
    p_elbow = (sign_x * reach * 0.95, y_mount + 0.06, z_leaf_front + 0.085)
    p_shoe = (sign_x * reach * 0.58, y_mount + 0.105, z_leaf_front + 0.010)
    leaf.box(p0[0], p0[1], p0[2], 0.055, 0.028, 0.018, mat, bevel=0.002)
    leaf.beam(p0, p_elbow, 0.018, 0.012, mat, bevel=0.002)
    leaf.beam(p_elbow, p_shoe, 0.016, 0.010, mat, bevel=0.002)
    leaf.cyl(p_elbow[0], p_elbow[1], p_elbow[2], 0.010, 0.026, SLOT_ACCENT, segs=10, rot_x=90.0)


def add_tubular_pull_both_sides(
    leaf: DoorPartBucket,
    x_pos: float,
    y_center: float,
    pull_h: float,
    z_back: float,
    z_front: float,
    bar_r: float = 0.016,
    standoff: float = 0.068,
    mat: str = SLOT_HARDWARE,
) -> None:
    """Architectural brushed stainless vertical tubular pull handle on BOTH faces."""
    for sgn, zf in ((-1.0, z_back), (1.0, z_front)):
        zb = zf + sgn * standoff
        # Vertical tube
        leaf.cyl(x_pos, y_center, zb, bar_r, pull_h, mat, segs=16, bevel=0.003)
        # End caps & top/bottom mounting standoffs
        for sy in (-1.0, 1.0):
            yy = y_center + sy * (pull_h * 0.5 - 0.065)
            leaf.cyl(x_pos, yy, zf + sgn * (standoff * 0.5), bar_r * 0.72, standoff, mat, segs=12, rot_x=90.0)
            # Escutcheon washer against door surface
            leaf.cyl(x_pos, yy, zf + sgn * 0.004, bar_r * 1.45, 0.008, mat, segs=14, rot_x=90.0)


def add_panic_bar(
    leaf: DoorPartBucket,
    x0: float, x1: float,
    y_pos: float,
    z_front: float,
    bar_mat: str = SLOT_HARDWARE,
    cap_mat: str = SLOT_ACCENT,
) -> None:
    """Full-width horizontal panic crash bar on +Z face with accent end caps & push brackets."""
    xm = (x0 + x1) * 0.5
    span = abs(x1 - x0)
    # Mounting chassis plates at hinge & latch sides
    for px in (min(x0, x1) + 0.055, max(x0, x1) - 0.055):
        leaf.box(px, y_pos, z_front + 0.022, 0.070, 0.092, 0.044, cap_mat, bevel=0.004)
        leaf.box(px, y_pos, z_front + 0.058, 0.036, 0.046, 0.032, bar_mat, bevel=0.003)
    # Horizontal stainless oval crash tube
    leaf.box(xm, y_pos, z_front + 0.078, span - 0.04, 0.046, 0.026, bar_mat, bevel=0.008, bev_segs=2)
    # Accent touch-bar stripe along center
    leaf.box(xm, y_pos, z_front + 0.092, span * 0.72, 0.022, 0.006, cap_mat, bevel=0.002)


def add_lever_lockset_both_sides(
    leaf: DoorPartBucket,
    x_esc: float,
    y_pos: float,
    dir_into_leaf: float,
    z_back: float,
    z_front: float,
    mat: str = SLOT_HARDWARE,
    long_plate: bool = True,
    back_only: bool = False,
) -> None:
    """Architectural lever handle + escutcheon lock plate + cylinder keyhole on both faces (or -Z back only)."""
    sides = ((-1.0, z_back),) if back_only else ((-1.0, z_back), (1.0, z_front))
    for sgn, zf in sides:
        if long_plate:
            leaf.box(x_esc, y_pos - 0.025, zf + sgn * 0.005, 0.052, 0.245, 0.010, mat, bevel=0.003)
        else:
            leaf.cyl(x_esc, y_pos + 0.02, zf + sgn * 0.005, 0.029, 0.010, mat, segs=16, rot_x=90.0)
            leaf.cyl(x_esc, y_pos - 0.068, zf + sgn * 0.005, 0.026, 0.010, mat, segs=16, rot_x=90.0)
        # Neck spindle
        leaf.cyl(x_esc, y_pos + 0.02, zf + sgn * 0.032, 0.011, 0.052, mat, segs=12, rot_x=90.0)
        # Horizontal lever bar pointing toward hinge side
        lx = x_esc + dir_into_leaf * 0.062
        leaf.box(lx, y_pos + 0.02, zf + sgn * 0.062, 0.138, 0.022, 0.018, mat, bevel=0.006, bev_segs=2)
        # Euro profile cylinder cap
        leaf.cyl(x_esc, y_pos - 0.068, zf + sgn * 0.012, 0.012, 0.012, SLOT_ACCENT, segs=12, rot_x=90.0)


def add_framed_glass_pane(
    leaf: DoorPartBucket,
    x0: float, x1: float, y0: float, y1: float,
    z_back: float, z_front: float,
    bead_mat: str = SLOT_FRAME,
    glass_mat: str = SLOT_GLASS,
    gasket: bool = True,
    wire_grid: bool = False,
    muntin_cols: int = 1,
    muntin_rows: int = 1,
    muntin_w: float = 0.022,
    bead_w: float = 0.026,
) -> None:
    """Insert recessed glazing pane surrounded by beveled clamp beads on both sides (+ optional muntins/wire)."""
    zm = (z_back + z_front) * 0.5
    thick = abs(z_front - z_back)
    # Glass pane strictly recessed inside leaf thickness
    leaf.box_bounds(x0, x1, y0, y1, zm - 0.006, zm + 0.006, glass_mat, bevel=0.0)
    # Raised perimeter glazing beads on BOTH faces
    for z_side, dz in ((z_back, -0.008), (z_front, 0.008)):
        zb0 = min(z_side, z_side + dz)
        zb1 = max(z_side, z_side + dz)
        leaf.box_bounds(x0 - bead_w, x1 + bead_w, y1, y1 + bead_w, zb0, zb1, bead_mat, bevel=0.003)
        leaf.box_bounds(x0 - bead_w, x1 + bead_w, y0 - bead_w, y0, zb0, zb1, bead_mat, bevel=0.003)
        leaf.box_bounds(x0 - bead_w, x0, y0, y1, zb0, zb1, bead_mat, bevel=0.003)
        leaf.box_bounds(x1, x1 + bead_w, y0, y1, zb0, zb1, bead_mat, bevel=0.003)
    if gasket:
        # Thin inner dark rubber glazing seal
        gt = 0.007
        leaf.box_bounds(x0, x1, y1 - gt, y1, zm - 0.011, zm + 0.011, SLOT_ACCENT, bevel=0.0)
        leaf.box_bounds(x0, x1, y0, y0 + gt, zm - 0.011, zm + 0.011, SLOT_ACCENT, bevel=0.0)
        leaf.box_bounds(x0, x0 + gt, y0, y1, zm - 0.011, zm + 0.011, SLOT_ACCENT, bevel=0.0)
        leaf.box_bounds(x1 - gt, x1, y0, y1, zm - 0.011, zm + 0.011, SLOT_ACCENT, bevel=0.0)
    # Divided-light muntins
    if muntin_cols > 1:
        for i in range(1, muntin_cols):
            mx = x0 + (x1 - x0) * (i / float(muntin_cols))
            leaf.box_bounds(mx - muntin_w * 0.5, mx + muntin_w * 0.5, y0, y1, zm - thick * 0.42, zm + thick * 0.42, bead_mat, bevel=0.002)
    if muntin_rows > 1:
        for j in range(1, muntin_rows):
            my = y0 + (y1 - y0) * (j / float(muntin_rows))
            leaf.box_bounds(x0, x1, my - muntin_w * 0.5, my + muntin_w * 0.5, zm - thick * 0.42, zm + thick * 0.42, bead_mat, bevel=0.002)
    # Fire-rated wired-glass cross grid
    if wire_grid:
        nx = max(2, int(round(abs(x1 - x0) / 0.09)))
        ny = max(3, int(round(abs(y1 - y0) / 0.11)))
        for i in range(1, nx):
            wx = x0 + (x1 - x0) * (i / float(nx))
            leaf.box_bounds(wx - 0.0025, wx + 0.0025, y0, y1, zm - 0.008, zm + 0.008, SLOT_ACCENT, bevel=0.0)
        for j in range(1, ny):
            wy = y0 + (y1 - y0) * (j / float(ny))
            leaf.box_bounds(x0, x1, wy - 0.0025, wy + 0.0025, zm - 0.008, zm + 0.008, SLOT_ACCENT, bevel=0.0)


def add_solid_leaf_with_opening(
    leaf: DoorPartBucket,
    x0: float, x1: float, y0: float, y1: float, z0: float, z1: float,
    hole: Tuple[float, float, float, float],
    mat: str,
    bevel: float = 0.003,
) -> None:
    """Build a solid door slab cleanly around one rectangular cutout (zero overlapping glass/slab)."""
    lo_x, hi_x = min(x0, x1), max(x0, x1)
    hx0, hx1, hy0, hy1 = min(hole[0], hole[1]), max(hole[0], hole[1]), min(hole[2], hole[3]), max(hole[2], hole[3])
    # Bottom solid rail
    leaf.box_bounds(lo_x, hi_x, y0, hy0, z0, z1, mat, bevel=bevel)
    # Top solid rail
    leaf.box_bounds(lo_x, hi_x, hy1, y1, z0, z1, mat, bevel=bevel)
    # Left solid stile
    leaf.box_bounds(lo_x, hx0, hy0, hy1, z0, z1, mat, bevel=bevel)
    # Right solid stile
    leaf.box_bounds(hx1, hi_x, hy0, hy1, z0, z1, mat, bevel=bevel)


def add_kickplates_both_sides(
    leaf: DoorPartBucket,
    x0: float, x1: float, y0: float, y1: float, z_back: float, z_front: float,
    mat: str = SLOT_HARDWARE,
    thick: float = 0.005,
) -> None:
    lo_x, hi_x = min(x0, x1), max(x0, x1)
    leaf.box_bounds(lo_x + 0.015, hi_x - 0.015, y0, y1, z_back - thick, z_back + 0.001, mat, bevel=0.001)
    leaf.box_bounds(lo_x + 0.015, hi_x - 0.015, y0, y1, z_front - 0.001, z_front + thick, mat, bevel=0.001)


def add_2cell_frame_and_sidelights(
    f: DoorPartBucket,
    g: DoorPartBucket,
    depth: float,
    transom_y0: float = 2.24,
    transom_y1: float = 2.32,
    mullion_in_x: float = 1.04,
    mullion_w: float = 0.06,
    dado_h: float = 0.0,
    dado_mat: str = SLOT_FRAME,
    sidelight_muntin_rows: int = 1,
    transom_muntin_cols: int = 4,
    sill_mat: str = SLOT_HARDWARE,
    add_closers: bool = True,
    ribbed_dado: bool = False,
) -> None:
    """Shared structural 2-Cell portal shell (3.50 x 2.85 m, arch ±1.82 x 2.92, clear >= 2.04 m)."""
    hd = depth * 0.5
    add_frame_shell(
        f, APERTURE_2_W * 0.5, APERTURE_2_H, ARCH_2_HW, ARCH_2_TOP, depth,
        jamb_w=0.06, head_h=0.06, arch_t=0.026, sill_h=0.020, sill_mat=sill_mat,
    )
    m_out_x = mullion_in_x + mullion_w
    # Full-height vertical structural mullions flanking the active double doorway
    for sgn in (-1.0, 1.0):
        ax0, ax1 = sorted((sgn * mullion_in_x, sgn * m_out_x))
        f.box_bounds(ax0, ax1, 0.0, APERTURE_2_H - 0.055, -hd + 0.005, hd - 0.005, SLOT_FRAME, bevel=0.004)
        # Inner dark gasket along active doorway
        gx = sgn * mullion_in_x
        g_in = sorted((gx, gx + sgn * (-0.014)))
        f.box_bounds(g_in[0], g_in[1], 0.02, transom_y0, hd - 0.068, hd - 0.048, SLOT_ACCENT, bevel=0.002)

    # Full-width horizontal transom beam
    f.box_bounds(-APERTURE_2_W * 0.5 + 0.055, APERTURE_2_W * 0.5 - 0.055, transom_y0, transom_y1, -hd + 0.005, hd - 0.005, SLOT_FRAME, bevel=0.004)
    # Transom vertical mullions
    t_span = APERTURE_2_W - 0.12
    for i in range(1, transom_muntin_cols):
        mx = -t_span * 0.5 + t_span * (i / float(transom_muntin_cols))
        f.box_bounds(mx - 0.020, mx + 0.020, transom_y1 - 0.005, APERTURE_2_H - 0.055, -hd * 0.55, hd * 0.55, SLOT_FRAME, bevel=0.002)
    # Upper transom glass (separate Door_Glass object for Unity ShadowCastingMode.Off)
    g.box_bounds(-APERTURE_2_W * 0.5 + 0.06, APERTURE_2_W * 0.5 - 0.06, transom_y1, APERTURE_2_H - 0.06, -0.008, 0.008, SLOT_GLASS, bevel=0.0)

    # Fixed outer sidelights (~0.59m clear width each)
    for sgn in (-1.0, 1.0):
        sx0, sx1 = sorted((sgn * m_out_x, sgn * (APERTURE_2_W * 0.5 - 0.06)))
        gl_y0 = max(0.08, dado_h)
        if dado_h > 0.02:
            f.box_bounds(sx0, sx1, 0.02, dado_h, -hd * 0.52, hd * 0.52, dado_mat, bevel=0.004)
            f.box_bounds(sx0, sx1, dado_h - 0.04, dado_h + 0.025, -hd * 0.65, hd * 0.65, SLOT_FRAME, bevel=0.004)
            if ribbed_dado:
                n_ribs = max(2, int(dado_h / 0.14))
                for r in range(1, n_ribs):
                    ry = 0.06 + (dado_h - 0.12) * (r / float(n_ribs))
                    f.box_bounds(sx0 + 0.02, sx1 - 0.02, ry - 0.012, ry + 0.012, -hd * 0.58, hd * 0.58, SLOT_FRAME, bevel=0.002)
            else:
                # Raised classic coffer panel inset on both faces
                for zs in (-1.0, 1.0):
                    f.box_bounds(sx0 + 0.07, sx1 - 0.07, 0.11, dado_h - 0.11, zs * (hd * 0.52) - 0.014, zs * (hd * 0.52) + 0.014, dado_mat, bevel=0.008)
        else:
            # Bottom aluminum glazing rail
            f.box_bounds(sx0, sx1, 0.02, 0.14, -hd * 0.55, hd * 0.55, SLOT_FRAME, bevel=0.003)
            gl_y0 = 0.14
        # Fixed sidelight glass pane
        g.box_bounds(sx0, sx1, gl_y0, transom_y0, -0.008, 0.008, SLOT_GLASS, bevel=0.0)
        # Beaded glazing stops
        for zs in (-1.0, 1.0):
            z0, z1 = (0.008, 0.032) if zs > 0 else (-0.032, -0.008)
            f.box_bounds(sx0, sx0 + 0.022, gl_y0, transom_y0, z0, z1, SLOT_FRAME, bevel=0.002)
            f.box_bounds(sx1 - 0.022, sx1, gl_y0, transom_y0, z0, z1, SLOT_FRAME, bevel=0.002)
        if sidelight_muntin_rows > 1:
            for r in range(1, sidelight_muntin_rows):
                ry = gl_y0 + (transom_y0 - gl_y0) * (r / float(sidelight_muntin_rows))
                f.box_bounds(sx0, sx1, ry - 0.013, ry + 0.013, -0.028, 0.028, SLOT_FRAME, bevel=0.002)

    if add_closers:
        add_door_closer_body(f, -0.82, transom_y0 - 0.04, hd - 0.004)
        add_door_closer_body(f, 0.82, transom_y0 - 0.04, hd - 0.004)


# ---------------------------------------------------------------------------
# Builder Functions for All 16 Exact Assets
# ---------------------------------------------------------------------------

def _build_auto_slide_glass(two_cell: bool) -> List[DoorPartBucket]:
    f = DoorPartBucket("Door_Frame")
    g = DoorPartBucket("Door_Glass")
    sl_l = DoorPartBucket("Door_Slide_L")
    sl_r = DoorPartBucket("Door_Slide_R")

    depth = DEPTH_EXT
    hd = depth * 0.5
    if not two_cell:
        hw, h, ahw, atop = APERTURE_1_W * 0.5, APERTURE_1_H, ARCH_1_HW, ARCH_1_TOP
        header_h = 0.22
        clear_hw = 0.58
        track_top = h - header_h
        # Frame shell + tall overhead motor/sensor header box
        add_frame_shell(f, hw, h, ahw, atop, depth, jamb_w=0.045, head_h=header_h, arch_t=0.024, sill_h=0.016, add_gasket=False)
        # Beveled proud motor cover fascia on both sides
        for sgn in (-1.0, 1.0):
            zf = sgn * (hd + 0.028)
            f.box_bounds(-hw + 0.04, hw - 0.04, track_top + 0.008, h - 0.008, min(sgn * hd, zf), max(sgn * hd, zf), SLOT_FRAME, bevel=0.008)
            # Centered black radar motion-sensor pod
            pod_z0 = min(zf, zf + sgn * 0.046)
            pod_z1 = max(zf, zf + sgn * 0.046)
            f.box_bounds(-0.18, 0.18, track_top + 0.035, track_top + 0.115, pod_z0, pod_z1, SLOT_ACCENT, bevel=0.010, bev_segs=2)
            # Recessed sensor lens bar & indicator LED pip
            f.box_bounds(-0.12, 0.12, track_top + 0.045, track_top + 0.068, zf + sgn * 0.044, zf + sgn * 0.052, SLOT_HARDWARE, bevel=0.002)
            # Brush pocket seal strips flanking sliding door slot
            f.box_bounds(-hw + 0.045, -clear_hw - 0.005, 0.016, track_top, 0.005, 0.022, SLOT_ACCENT, bevel=0.0)
            f.box_bounds(clear_hw + 0.005, hw - 0.045, 0.016, track_top, 0.005, 0.022, SLOT_ACCENT, bevel=0.0)

        # Grooved stainless sliding floor guide track
        f.box_bounds(-hw + 0.04, hw - 0.04, 0.014, 0.024, 0.026, 0.044, SLOT_HARDWARE, bevel=0.001)
        f.box_bounds(-hw + 0.04, hw - 0.04, 0.014, 0.024, 0.066, 0.084, SLOT_HARDWARE, bevel=0.001)
        f.box_bounds(-hw + 0.04, hw - 0.04, 0.004, 0.014, 0.044, 0.066, SLOT_ACCENT, bevel=0.0)

        # Fixed narrow sidelight frame strips & fixed glass behind parked leaves
        for sgn in (-1.0, 1.0):
            x0, x1 = sorted((sgn * clear_hw, sgn * (hw - 0.045)))
            f.box_bounds(x0, x1, 0.016, 0.095, -0.075, -0.015, SLOT_FRAME, bevel=0.003)
            g.box_bounds(x0, x1, 0.095, track_top, -0.052, -0.038, SLOT_GLASS, bevel=0.0)

        # Parked bi-parting sliding glass doors (bumper outer edge EXACTLY at ±0.58 -> clear 1.16m!)
        for sl, sgn in ((sl_l, -1.0), (sl_r, 1.0)):
            x_lead = sgn * (clear_hw + 0.012)
            x_tail = sgn * 0.98
            lo, hi = sorted((x_lead, x_tail))
            z0, z1 = 0.032, 0.074
            # Slim outer aluminum frame
            sl.box_bounds(lo, hi, 0.028, 0.145, z0, z1, SLOT_FRAME, bevel=0.003)
            sl.box_bounds(lo, hi, track_top - 0.085, track_top - 0.012, z0, z1, SLOT_FRAME, bevel=0.003)
            # Thick vertical leading stile + rubber bumper
            ls0, ls1 = sorted((x_lead, x_lead + sgn * 0.052))
            sl.box_bounds(ls0, ls1, 0.028, track_top - 0.012, z0, z1, SLOT_FRAME, bevel=0.003)
            rb0, rb1 = sorted((x_lead - sgn * 0.012, x_lead + sgn * 0.002))
            sl.box_bounds(rb0, rb1, 0.028, track_top - 0.012, z0 + 0.006, z1 - 0.006, SLOT_ACCENT, bevel=0.002)
            # Trailing stile inside pocket
            ts0, ts1 = sorted((x_tail - sgn * 0.046, x_tail))
            sl.box_bounds(ts0, ts1, 0.028, track_top - 0.012, z0, z1, SLOT_FRAME, bevel=0.002)
            # Clear sliding pane
            g0, g1 = sorted((x_lead + sgn * 0.052, x_tail - sgn * 0.046))
            sl.box_bounds(g0, g1, 0.145, track_top - 0.085, 0.047, 0.059, SLOT_GLASS, bevel=0.0)
            # Frosted double safety stripes
            for sy in (0.96, 1.48):
                sl.box_bounds(g0, g1, sy - 0.032, sy + 0.032, 0.045, 0.061, SLOT_HARDWARE, bevel=0.0)
            # Recessed stainless vertical pull bars on both sides of leading stile
            px = x_lead + sgn * 0.028
            sl.box(px, 1.12, z0 - 0.008, 0.022, 0.28, 0.018, SLOT_HARDWARE, bevel=0.003)
            sl.box(px, 1.12, z1 + 0.008, 0.022, 0.28, 0.018, SLOT_HARDWARE, bevel=0.003)
    else:
        hw, h, ahw, atop = APERTURE_2_W * 0.5, APERTURE_2_H, ARCH_2_HW, ARCH_2_TOP
        header_h = 0.27
        clear_hw = 1.03
        track_top = h - header_h
        add_frame_shell(f, hw, h, ahw, atop, depth, jamb_w=0.055, head_h=header_h, arch_t=0.026, sill_h=0.018, add_gasket=False)
        for sgn in (-1.0, 1.0):
            zf = sgn * (hd + 0.032)
            f.box_bounds(-hw + 0.05, hw - 0.05, track_top + 0.010, h - 0.010, min(sgn * hd, zf), max(sgn * hd, zf), SLOT_FRAME, bevel=0.009)
            # Dual motion-sensor pods centered over the grand double aperture
            for sx_off in (-0.52, 0.52):
                pod_z0 = min(zf, zf + sgn * 0.050)
                pod_z1 = max(zf, zf + sgn * 0.050)
                f.box_bounds(sx_off - 0.22, sx_off + 0.22, track_top + 0.045, track_top + 0.130, pod_z0, pod_z1, SLOT_ACCENT, bevel=0.010, bev_segs=2)
                f.box_bounds(sx_off - 0.14, sx_off + 0.14, track_top + 0.058, track_top + 0.078, zf + sgn * 0.048, zf + sgn * 0.056, SLOT_HARDWARE, bevel=0.002)
            # Slim accent aluminum trim stripe along motor header
            f.box_bounds(-hw + 0.06, hw - 0.06, track_top + 0.205, track_top + 0.222, zf - 0.004, zf + 0.004, SLOT_HARDWARE, bevel=0.001)

        # Dual floor guide rails for telescopic leaves
        for tz in (0.040, 0.100):
            f.box_bounds(-hw + 0.05, hw - 0.05, 0.015, 0.025, tz - 0.012, tz + 0.012, SLOT_HARDWARE, bevel=0.001)
        f.box_bounds(-hw + 0.05, hw - 0.05, 0.004, 0.015, 0.024, 0.118, SLOT_ACCENT, bevel=0.0)

        # Fixed outer sidelights (x = ±1.03..±1.695)
        for sgn in (-1.0, 1.0):
            x0, x1 = sorted((sgn * clear_hw, sgn * (hw - 0.055)))
            f.box_bounds(x0, x1, 0.018, 0.155, -0.09, -0.025, SLOT_FRAME, bevel=0.004)
            f.box_bounds(x0, x1, track_top - 0.05, track_top, -0.09, -0.025, SLOT_FRAME, bevel=0.003)
            g.box_bounds(x0, x1, 0.155, track_top - 0.05, -0.064, -0.050, SLOT_GLASS, bevel=0.0)
            # Fixed sidelight safety stripes
            for sy in (0.98, 1.56):
                f.box_bounds(x0 + 0.01, x1 - 0.01, sy - 0.028, sy + 0.028, -0.068, -0.046, SLOT_HARDWARE, bevel=0.0)
            # Divider stile at ±1.03
            ds0, ds1 = sorted((sgn * clear_hw, sgn * (clear_hw + 0.040)))
            f.box_bounds(ds0, ds1, 0.018, track_top, -0.09, -0.020, SLOT_FRAME, bevel=0.003)

        # 2-panel telescopic sliding leaves stacked neatly inside each sidelight pocket (bumper outer edge EXACTLY at ±1.03 -> clear 2.06m!)
        for sl, sgn in ((sl_l, -1.0), (sl_r, 1.0)):
            for p_idx, (zp, x_off) in enumerate(((0.040, 0.0), (0.100, 0.048))):
                x_lead = sgn * (clear_hw + 0.012 + x_off)
                x_tail = sgn * (clear_hw + 0.57 + x_off)
                lo, hi = sorted((x_lead, x_tail))
                z0, z1 = zp - 0.020, zp + 0.020
                sl.box_bounds(lo, hi, 0.030, 0.165, z0, z1, SLOT_FRAME, bevel=0.003)
                sl.box_bounds(lo, hi, track_top - 0.088, track_top - 0.012, z0, z1, SLOT_FRAME, bevel=0.003)
                ls0, ls1 = sorted((x_lead, x_lead + sgn * 0.052))
                ts0, ts1 = sorted((x_tail - sgn * 0.052, x_tail))
                sl.box_bounds(ls0, ls1, 0.030, track_top - 0.012, z0, z1, SLOT_FRAME, bevel=0.003)
                sl.box_bounds(ts0, ts1, 0.030, track_top - 0.012, z0, z1, SLOT_FRAME, bevel=0.003)
                # Leading rubber meeting bumper
                rb0, rb1 = sorted((x_lead - sgn * 0.012, x_lead + sgn * 0.002))
                sl.box_bounds(rb0, rb1, 0.030, track_top - 0.012, zp - 0.014, zp + 0.014, SLOT_ACCENT, bevel=0.002)
                # Glass + safety stripes
                g0, g1 = sorted((x_lead + sgn * 0.052, x_tail - sgn * 0.052))
                sl.box_bounds(g0, g1, 0.165, track_top - 0.088, zp - 0.006, zp + 0.006, SLOT_GLASS, bevel=0.0)
                for sy in (0.98, 1.56):
                    sl.box_bounds(g0, g1, sy - 0.030, sy + 0.030, zp - 0.008, zp + 0.008, SLOT_HARDWARE, bevel=0.0)
                # Stainless vertical tubular pull on leading panel
                if p_idx == 1:
                    px = x_lead + sgn * 0.028
                    add_tubular_pull_both_sides(sl, px, 1.18, 0.56, z0, z1, bar_r=0.013, standoff=0.042)
                # Top roller carriage visible inside slot
                sl.cyl(x_lead + sgn * 0.09, track_top + 0.005, zp, 0.018, 0.024, SLOT_HARDWARE, segs=12, rot_x=90.0)

    return [f, g, sl_l, sl_r]


def _build_clinic_double_swing(two_cell: bool) -> List[DoorPartBucket]:
    f = DoorPartBucket("Door_Frame")
    g = DoorPartBucket("Door_Glass")
    depth = DEPTH_INT
    hd = depth * 0.5
    hz = hd + 0.015

    if not two_cell:
        add_frame_shell(f, APERTURE_1_W * 0.5, APERTURE_1_H, ARCH_1_HW, ARCH_1_TOP, depth, jamb_w=0.06, head_h=0.06, arch_t=0.022, sill_h=0.014)
        add_door_closer_body(f, -0.44, APERTURE_1_H - 0.10, hd - 0.004)
        add_door_closer_body(f, 0.44, APERTURE_1_H - 0.10, hd - 0.004)
        leaf_specs = [
            ("Door_Leaf_L", (-0.69, 0.0, hz), 1.0, 0.684, 2.310),
            ("Door_Leaf_R", (0.69, 0.0, hz), -1.0, 0.684, 2.310),
        ]
    else:
        add_2cell_frame_and_sidelights(f, g, depth, transom_y0=2.25, transom_y1=2.33, mullion_in_x=1.04, mullion_w=0.06, dado_h=0.0, transom_muntin_cols=3, add_closers=True)
        leaf_specs = [
            ("Door_Leaf_L", (-1.04, 0.0, hz), 1.0, 1.028, 2.235),
            ("Door_Leaf_R", (1.04, 0.0, hz), -1.0, 1.028, 2.235),
        ]

    parts: List[DoorPartBucket] = [f]
    if two_cell:
        parts.append(g)

    leaf_t = 0.052
    for name, pivot, sgn, lw, lh in leaf_specs:
        lf = DoorPartBucket(name, pivot_u=pivot)
        x0, x1 = sorted((sgn * 0.004, sgn * lw))
        z0, z1 = -leaf_t, 0.0
        # Tall hygienic vision glass cutout positioned near meeting stile
        vx0, vx1 = sorted((sgn * (lw - (0.31 if not two_cell else 0.48)), sgn * (lw - 0.11)))
        vy0, vy1 = 0.86, lh - 0.24
        add_solid_leaf_with_opening(lf, x0, x1, 0.015, lh, z0, z1, (vx0, vx1, vy0, vy1), SLOT_LEAF, bevel=0.004)
        add_framed_glass_pane(lf, vx0, vx1, vy0, vy1, z0, z1, bead_mat=SLOT_FRAME, glass_mat=SLOT_GLASS, gasket=True, bead_w=0.022)
        # Wide stainless hospital kickplates & waist bed-bumper plates on BOTH sides
        add_kickplates_both_sides(lf, x0, x1, 0.020, 0.340, z0, z1, mat=SLOT_HARDWARE)
        add_kickplates_both_sides(lf, x0, x1, 0.900, 1.080, z0, z1, mat=SLOT_HARDWARE)
        # Meeting stile rubber astragal lip
        ax0, ax1 = sorted((sgn * lw, sgn * (lw - 0.016)))
        lf.box_bounds(ax0, ax1, 0.02, lh - 0.01, z0 - 0.002, z1 + 0.002, SLOT_ACCENT, bevel=0.002)
        # Hardware: panic crash bar (+Z), tubular push/pull D-bars (-Z), lever handle lock
        px_a, px_b = sorted((sgn * 0.08, sgn * (lw - 0.08)))
        add_panic_bar(lf, px_a, px_b, 1.00, z1, bar_mat=SLOT_HARDWARE, cap_mat=SLOT_ACCENT)
        add_tubular_pull_both_sides(lf, sgn * (lw - 0.075), 1.06, 0.44, z0, z1, bar_r=0.013, standoff=0.056)
        # 3 heavy barrel hinges & closer arm
        add_barrel_hinges(lf, (0.28, lh * 0.50, lh - 0.28), leaf_t=leaf_t, sign_x=sgn)
        add_closer_arm_on_leaf(lf, sgn, lh - 0.06, z1, reach=0.25)
        parts.append(lf)

    return parts


def _build_glass_alu_double(two_cell: bool) -> List[DoorPartBucket]:
    f = DoorPartBucket("Door_Frame")
    g = DoorPartBucket("Door_Glass")
    depth = DEPTH_EXT
    hd = depth * 0.5
    hz = hd + 0.015

    if not two_cell:
        add_frame_shell(f, APERTURE_1_W * 0.5, APERTURE_1_H, ARCH_1_HW, ARCH_1_TOP, depth, jamb_w=0.06, head_h=0.06, arch_t=0.024, sill_h=0.018)
        add_door_closer_body(f, -0.44, APERTURE_1_H - 0.10, hd - 0.004)
        add_door_closer_body(f, 0.44, APERTURE_1_H - 0.10, hd - 0.004)
        leaf_specs = [
            ("Door_Leaf_L", (-0.69, 0.0, hz), 1.0, 0.684, 2.310),
            ("Door_Leaf_R", (0.69, 0.0, hz), -1.0, 0.684, 2.310),
        ]
    else:
        add_2cell_frame_and_sidelights(f, g, depth, transom_y0=2.24, transom_y1=2.32, mullion_in_x=1.04, mullion_w=0.06, dado_h=0.0, transom_muntin_cols=4, add_closers=True)
        leaf_specs = [
            ("Door_Leaf_L", (-1.04, 0.0, hz), 1.0, 1.028, 2.225),
            ("Door_Leaf_R", (1.04, 0.0, hz), -1.0, 1.028, 2.225),
        ]

    parts: List[DoorPartBucket] = [f]
    if two_cell:
        parts.append(g)

    leaf_t = 0.056
    for name, pivot, sgn, lw, lh in leaf_specs:
        lf = DoorPartBucket(name, pivot_u=pivot)
        x0, x1 = sorted((sgn * 0.004, sgn * lw))
        z0, z1 = -leaf_t, 0.0
        stile = 0.092
        kick_h = 0.255
        mid_y0, mid_y1 = 0.94, 1.03
        # Aluminum outer stiles + kick rail + top rail + mid rail
        lf.box_bounds(*sorted((sgn * 0.004, sgn * stile)), 0.015, lh, z0, z1, SLOT_LEAF, bevel=0.004)
        lf.box_bounds(*sorted((sgn * (lw - stile), sgn * lw)), 0.015, lh, z0, z1, SLOT_LEAF, bevel=0.004)
        lf.box_bounds(x0, x1, 0.015, kick_h, z0, z1, SLOT_LEAF, bevel=0.004)
        lf.box_bounds(x0, x1, lh - 0.105, lh, z0, z1, SLOT_LEAF, bevel=0.004)
        lf.box_bounds(x0, x1, mid_y0, mid_y1, z0, z1, SLOT_LEAF, bevel=0.004)
        # Dual commercial glazing panes (lower + tall upper)
        gx0, gx1 = sorted((sgn * stile, sgn * (lw - stile)))
        add_framed_glass_pane(lf, gx0, gx1, kick_h, mid_y0, z0, z1, bead_mat=SLOT_FRAME, glass_mat=SLOT_GLASS, gasket=True, bead_w=0.016)
        add_framed_glass_pane(lf, gx0, gx1, mid_y1, lh - 0.105, z0, z1, bead_mat=SLOT_FRAME, glass_mat=SLOT_GLASS, gasket=True, bead_w=0.016)
        # Stainless kickplates on both sides
        add_kickplates_both_sides(lf, x0, x1, 0.020, kick_h - 0.018, z0, z1, mat=SLOT_HARDWARE)
        # Long vertical brushed stainless offset pull bars on BOTH faces
        add_tubular_pull_both_sides(lf, sgn * (lw - 0.082), 1.24, 0.88, z0, z1, bar_r=0.016, standoff=0.068)
        # Panic push rail on +Z face for commercial code compliance
        if two_cell:
            px_a, px_b = sorted((sgn * 0.10, sgn * (lw - 0.12)))
            add_panic_bar(lf, px_a, px_b, 0.985, z1, bar_mat=SLOT_HARDWARE, cap_mat=SLOT_ACCENT)
        # Mortise lock cylinder
        lf.cyl(sgn * (lw - 0.046), 0.82, z0 - 0.004, 0.014, 0.010, SLOT_HARDWARE, segs=12, rot_x=90.0)
        lf.cyl(sgn * (lw - 0.046), 0.82, z1 + 0.004, 0.014, 0.010, SLOT_HARDWARE, segs=12, rot_x=90.0)
        # Weatherstrip meeting gasket
        ax0, ax1 = sorted((sgn * lw, sgn * (lw - 0.014)))
        lf.box_bounds(ax0, ax1, 0.018, lh - 0.008, z0 - 0.001, z1 + 0.001, SLOT_ACCENT, bevel=0.001)
        add_barrel_hinges(lf, (0.28, lh * 0.50, lh - 0.28), leaf_t=leaf_t, sign_x=sgn)
        add_closer_arm_on_leaf(lf, sgn, lh - 0.055, z1, reach=0.26)
        parts.append(lf)

    return parts


def _build_historic_portal_double(two_cell: bool) -> List[DoorPartBucket]:
    f = DoorPartBucket("Door_Frame")
    g = DoorPartBucket("Door_Glass")
    depth = DEPTH_EXT
    hd = depth * 0.5
    hz = hd + 0.015

    if not two_cell:
        add_frame_shell(f, APERTURE_1_W * 0.5, APERTURE_1_H, ARCH_1_HW, ARCH_1_TOP, depth, jamb_w=0.06, head_h=0.06, arch_t=0.032, sill_h=0.024, sill_mat=SLOT_FRAME)
        # Classical fluted pilasters + plinth blocks + projecting cornice entablature
        for sgn in (-1.0, 1.0):
            for zs in (-1.0, 1.0):
                z_out = zs * (hd + 0.032)
                z_tip = zs * (hd + 0.064)
                px = sgn * 0.765
                f.box_bounds(px - 0.048, px + 0.048, 0.0, 0.26, min(z_out, z_tip), max(z_out, z_tip), SLOT_FRAME, bevel=0.005)
                f.box_bounds(px - 0.040, px + 0.040, 2.22, 2.34, min(z_out, z_tip), max(z_out, z_tip), SLOT_FRAME, bevel=0.005)
                # Cornice crown projecting strongly outward
                f.box_bounds(-ARCH_1_HW - 0.02, ARCH_1_HW + 0.02, 2.34, 2.40, min(z_out, z_tip), max(z_out, z_tip), SLOT_FRAME, bevel=0.005)
                f.box_bounds(-ARCH_1_HW - 0.04, ARCH_1_HW + 0.04, 2.40, 2.46, min(z_out, zs * (hd + 0.088)), max(z_out, zs * (hd + 0.088)), SLOT_FRAME, bevel=0.006)
        add_door_closer_body(f, -0.44, APERTURE_1_H - 0.10, hd - 0.004)
        add_door_closer_body(f, 0.44, APERTURE_1_H - 0.10, hd - 0.004)
        leaf_specs = [
            ("Door_Leaf_L", (-0.69, 0.0, hz), 1.0, 0.684, 2.305),
            ("Door_Leaf_R", (0.69, 0.0, hz), -1.0, 0.684, 2.305),
        ]
    else:
        add_2cell_frame_and_sidelights(
            f, g, depth, transom_y0=2.22, transom_y1=2.32, mullion_in_x=1.04, mullion_w=0.06,
            dado_h=0.72, dado_mat=SLOT_FRAME, sidelight_muntin_rows=3, transom_muntin_cols=6,
            sill_mat=SLOT_FRAME, add_closers=True,
        )
        # Monumental civic cornice entablature & pilaster plinths/capitals on BOTH faces
        for zs in (-1.0, 1.0):
            z_base = zs * (hd + 0.024)
            f.box_bounds(-ARCH_2_HW - 0.03, ARCH_2_HW + 0.03, 2.78, 2.86, min(z_base, zs * (hd + 0.068)), max(z_base, zs * (hd + 0.068)), SLOT_FRAME, bevel=0.006)
            f.box_bounds(-ARCH_2_HW - 0.06, ARCH_2_HW + 0.06, 2.86, 2.94, min(z_base, zs * (hd + 0.102)), max(z_base, zs * (hd + 0.102)), SLOT_FRAME, bevel=0.008)
            for px in (-1.75, -1.07, 1.07, 1.75):
                f.box_bounds(px - 0.056, px + 0.056, 0.0, 0.28, min(z_base, zs * (hd + 0.058)), max(z_base, zs * (hd + 0.058)), SLOT_FRAME, bevel=0.005)
                f.box_bounds(px - 0.052, px + 0.052, 2.18, 2.34, min(z_base, zs * (hd + 0.058)), max(z_base, zs * (hd + 0.058)), SLOT_FRAME, bevel=0.005)
        leaf_specs = [
            ("Door_Leaf_L", (-1.04, 0.0, hz), 1.0, 1.028, 2.205),
            ("Door_Leaf_R", (1.04, 0.0, hz), -1.0, 1.028, 2.205),
        ]

    parts: List[DoorPartBucket] = [f]
    if two_cell:
        parts.append(g)

    leaf_t = 0.062
    for name, pivot, sgn, lw, lh in leaf_specs:
        lf = DoorPartBucket(name, pivot_u=pivot)
        x0, x1 = sorted((sgn * 0.004, sgn * lw))
        z0, z1 = -leaf_t, 0.0
        # Upper glazed coffer panel with divided wooden muntins
        gx0, gx1 = sorted((sgn * 0.13, sgn * (lw - 0.13)))
        gy0, gy1 = (1.36, lh - 0.18) if not two_cell else (1.30, lh - 0.17)
        add_solid_leaf_with_opening(lf, x0, x1, 0.018, lh, z0, z1, (gx0, gx1, gy0, gy1), SLOT_LEAF, bevel=0.005)
        add_framed_glass_pane(lf, gx0, gx1, gy0, gy1, z0, z1, bead_mat=SLOT_LEAF, glass_mat=SLOT_GLASS, gasket=False, muntin_cols=(2 if not two_cell else 2), muntin_rows=(2 if not two_cell else 2), muntin_w=0.022, bead_w=0.026)

        # Deeply coffered raised oak panels on BOTH faces
        panel_rows = [(0.16, 0.66), (0.76, 1.24)] if not two_cell else [(0.16, 0.64), (0.74, 1.18)]
        panel_cols = [(0.11, lw - 0.11)] if not two_cell else [(0.11, lw * 0.47), (lw * 0.53, lw - 0.11)]
        for py0, py1 in panel_rows:
            for cx0, cx1 in panel_cols:
                px0, px1 = sorted((sgn * cx0, sgn * cx1))
                for zs, zf in ((-1.0, z0), (1.0, z1)):
                    # Outer stepped molding bead + inner raised bevelled coffer diamond block
                    lf.box_bounds(px0, px1, py0, py1, min(zf, zf + zs * 0.012), max(zf, zf + zs * 0.012), SLOT_LEAF, bevel=0.006)
                    lf.box_bounds(px0 + 0.036, px1 - 0.036, py0 + 0.036, py1 - 0.036, min(zf + zs * 0.008, zf + zs * 0.022), max(zf + zs * 0.008, zf + zs * 0.022), SLOT_LEAF, bevel=0.010)
        # Ornate carved astragal meeting pilaster on right leaf
        if sgn < 0:
            lf.box_bounds(-lw - 0.016, -lw + 0.018, 0.04, lh - 0.04, z0 - 0.012, z1 + 0.012, SLOT_LEAF, bevel=0.005)
            lf.box_bounds(-lw - 0.022, -lw + 0.024, lh - 0.14, lh - 0.06, z0 - 0.018, z1 + 0.018, SLOT_LEAF, bevel=0.004)
            lf.box_bounds(-lw - 0.022, -lw + 0.024, 0.08, 0.16, z0 - 0.018, z1 + 0.018, SLOT_LEAF, bevel=0.004)

        add_kickplates_both_sides(lf, x0, x1, 0.020, 0.135, z0, z1, mat=SLOT_HARDWARE)
        add_lever_lockset_both_sides(lf, sgn * (lw - 0.072), 1.04, -sgn, z0, z1, mat=SLOT_HARDWARE, long_plate=True)
        add_tubular_pull_both_sides(lf, sgn * (lw - 0.115), 1.08, 0.42, z0, z1, bar_r=0.012, standoff=0.056)
        add_barrel_hinges(lf, (0.28, lh * 0.48, lh - 0.28) if not two_cell else (0.25, 0.80, 1.40, lh - 0.25), leaf_t=leaf_t, mat=SLOT_HARDWARE, finial=True, sign_x=sgn)
        add_closer_arm_on_leaf(lf, sgn, lh - 0.06, z1, reach=0.25)
        parts.append(lf)

    return parts


def _build_historic_portal_gothic_1cell() -> List[DoorPartBucket]:
    f = DoorPartBucket("Door_Frame")
    g = DoorPartBucket("Door_Glass")
    depth = DEPTH_EXT
    hd = depth * 0.5
    hz = hd + 0.015
    hw, h = APERTURE_1_W * 0.5, APERTURE_1_H

    # Full rectangular backing frame sealing 1.50x2.38 cutout (architrave ±0.81, 2.44)
    add_frame_shell(f, hw, h, ARCH_1_HW, ARCH_1_TOP, depth, jamb_w=0.06, head_h=0.06, arch_t=0.030, sill_h=0.028, sill_mat=SLOT_FRAME, add_gasket=False)

    # Stepped Gothic jamb colonnettes + carved stone capitals
    impost_y = 1.80
    for sgn in (-1.0, 1.0):
        for zs in (-1.0, 1.0):
            f.cyl(sgn * 0.695, impost_y * 0.5, zs * (hd + 0.012), 0.028, impost_y - 0.14, SLOT_FRAME, segs=12)
            f.box(sgn * 0.695, impost_y, zs * (hd + 0.014), 0.095, 0.075, 0.085, SLOT_FRAME, bevel=0.008)
            f.box(sgn * 0.695, 0.10, zs * (hd + 0.014), 0.095, 0.16, 0.085, SLOT_FRAME, bevel=0.006)
    # Heavy horizontal stone impost lintel separating square-top swing leaves from pointed lancet transom
    f.box_bounds(-hw + 0.055, hw - 0.055, impost_y - 0.045, impost_y + 0.045, -hd + 0.005, hd + 0.018, SLOT_FRAME, bevel=0.006)

    # Pointed Gothic arch curve helper (two intersecting circular arcs meeting at x=0, y=2.30)
    def gothic_arch_pts(x_half: float, y_base: float, y_apex: float, segs_half: int = 10) -> List[Tuple[float, float]]:
        pts = []
        for i in range(segs_half + 1):
            t = i / float(segs_half)
            x = -x_half * (1.0 - t)
            y = y_base + (y_apex - y_base) * math.sin(t * math.pi * 0.5) ** 0.72
            pts.append((x, y))
        for i in range(1, segs_half + 1):
            t = i / float(segs_half)
            x = x_half * t
            y = y_base + (y_apex - y_base) * math.sin((1.0 - t) * math.pi * 0.5) ** 0.72
            pts.append((x, y))
        return pts

    # Solid spandrel corners outside the pointed arch (flush with stone surround)
    arch_pts = gothic_arch_pts(0.67, impost_y + 0.045, 2.30, segs_half=10)
    left_spandrel = [(-hw + 0.055, impost_y + 0.045), (-hw + 0.055, h - 0.055), (0.0, h - 0.055)] + list(reversed(arch_pts[:11]))
    right_spandrel = [(hw - 0.055, impost_y + 0.045), (hw - 0.055, h - 0.055), (0.0, h - 0.055)] + arch_pts[10:]
    f.prism_xy(left_spandrel, -hd, hd + 0.022, SLOT_FRAME, bevel=0.004)
    f.prism_xy(right_spandrel, -hd, hd + 0.022, SLOT_FRAME, bevel=0.004)

    # Molded stepped Gothic archivolts curving around the pointed opening on both faces
    for zs in (-1.0, 1.0):
        for i in range(len(arch_pts) - 1):
            p0 = (arch_pts[i][0], arch_pts[i][1], zs * (hd + 0.028))
            p1 = (arch_pts[i + 1][0], arch_pts[i + 1][1], zs * (hd + 0.028))
            f.beam(p0, p1, 0.048, 0.048, SLOT_FRAME, bevel=0.005)

    # Stained lancet transom glass filling inside the pointed arch
    g.prism_xy(arch_pts, -0.010, 0.010, SLOT_GLASS, bevel=0.0)
    # 3D Gothic tracery: central vertical mullion + two pointed lancet sub-arches + apex rosette ring
    f.box_bounds(-0.022, 0.022, impost_y + 0.04, 2.09, -0.036, 0.036, SLOT_FRAME, bevel=0.003)
    for sx in (-1.0, 1.0):
        sub_pts = gothic_arch_pts(0.28, impost_y + 0.045, 2.08, segs_half=6)
        for i in range(len(sub_pts) - 1):
            p0 = (sub_pts[i][0] + sx * 0.30, sub_pts[i][1], 0.0)
            p1 = (sub_pts[i + 1][0] + sx * 0.30, sub_pts[i + 1][1], 0.0)
            f.beam(p0, p1, 0.026, 0.056, SLOT_FRAME, bevel=0.003)
    # Central quatrefoil rosette ring in the apex
    f.torus_ring(0.0, 2.13, 0.0, 0.105, 0.020, SLOT_FRAME, major_segs=20, minor_segs=8, axis="Z")
    for ang in (0.0, 90.0, 180.0, 270.0):
        ar = math.radians(ang)
        f.cyl(math.cos(ar) * 0.055, 2.13 + math.sin(ar) * 0.055, 0.0, 0.012, 0.058, SLOT_FRAME, segs=8, rot_x=90.0)

    # Heavy vertical-planked oak double leaves with forged wrought-iron gothic straps & drop rings
    parts: List[DoorPartBucket] = [f, g]
    leaf_t = 0.064
    lh = impost_y - 0.055
    for name, pivot, sgn in (("Door_Leaf_L", (-0.69, 0.0, hz), 1.0), ("Door_Leaf_R", (0.69, 0.0, hz), -1.0)):
        lf = DoorPartBucket(name, pivot_u=pivot)
        lw = 0.684
        x0, x1 = sorted((sgn * 0.004, sgn * lw))
        z0, z1 = -leaf_t, 0.0
        lf.box_bounds(x0, x1, 0.022, lh, z0, z1, SLOT_LEAF, bevel=0.005)
        # Sculpted vertical oak plank strips on BOTH faces
        n_planks = 5
        pw = (lw - 0.01) / n_planks
        for i in range(n_planks):
            px0, px1 = sorted((sgn * (0.008 + i * pw), sgn * (0.008 + (i + 1) * pw - 0.008)))
            lf.box_bounds(px0, px1, 0.028, lh - 0.006, z0 - 0.008, z0 + 0.002, SLOT_LEAF, bevel=0.004)
            lf.box_bounds(px0, px1, 0.028, lh - 0.006, z1 - 0.002, z1 + 0.008, SLOT_LEAF, bevel=0.004)
        # Heavy wrought-iron gothic strap hinges across 80% of leaf with forked fleur-de-lis tips & rivet studs
        for sy in (0.30, 0.90, 1.48):
            sx0, sx1 = sorted((sgn * 0.015, sgn * (lw * 0.80)))
            for zs, zf in ((-1.0, z0 - 0.009), (1.0, z1 + 0.009)):
                lf.box_bounds(sx0, sx1, sy - 0.028, sy + 0.028, min(zf, zf + zs * 0.010), max(zf, zf + zs * 0.010), SLOT_ACCENT, bevel=0.002)
                # Forked gothic spear tips at strap end
                tip_x = sgn * (lw * 0.80)
                lf.beam((tip_x, sy, zf + zs * 0.005), (tip_x + sgn * 0.075, sy + 0.055, zf + zs * 0.005), 0.022, 0.010, SLOT_ACCENT)
                lf.beam((tip_x, sy, zf + zs * 0.005), (tip_x + sgn * 0.075, sy - 0.055, zf + zs * 0.005), 0.022, 0.010, SLOT_ACCENT)
                lf.beam((tip_x, sy, zf + zs * 0.005), (tip_x + sgn * 0.095, sy, zf + zs * 0.005), 0.022, 0.010, SLOT_ACCENT)
                # Forged iron rivet studs along strap
                for rv in (0.08, 0.22, 0.36, 0.50):
                    lf.cyl(sgn * rv, sy, zf + zs * 0.012, 0.010, 0.010, SLOT_HARDWARE, segs=6, rot_x=90.0)
        # Forged iron diamond escutcheon & heavy drop-ring handle on BOTH faces
        rx = sgn * (lw - 0.13)
        ry = 0.96
        for zs, zf in ((-1.0, z0 - 0.010), (1.0, z1 + 0.010)):
            lf.box(rx, ry, zf + zs * 0.005, 0.095, 0.095, 0.010, SLOT_ACCENT, rot_z=45.0, bevel=0.003)
            lf.cyl(rx, ry, zf + zs * 0.018, 0.016, 0.026, SLOT_HARDWARE, segs=10, rot_x=90.0)
            lf.torus_ring(rx, ry - 0.058, zf + zs * 0.032, 0.056, 0.011, SLOT_HARDWARE, major_segs=18, minor_segs=8, axis="Z")
        # Central iron meeting band & bottom iron weather strip
        if sgn < 0:
            lf.box_bounds(-lw - 0.016, -lw + 0.022, 0.024, lh - 0.006, z0 - 0.014, z1 + 0.014, SLOT_ACCENT, bevel=0.003)
        lf.box_bounds(x0, x1, 0.024, 0.105, z0 - 0.010, z1 + 0.010, SLOT_ACCENT, bevel=0.002)
        add_barrel_hinges(lf, (0.30, 0.90, 1.48), radius=0.016, height=0.135, leaf_t=leaf_t, mat=SLOT_HARDWARE, finial=True, sign_x=sgn)
        parts.append(lf)

    return parts


def _build_industrial_steel_double(two_cell: bool) -> List[DoorPartBucket]:
    f = DoorPartBucket("Door_Frame")
    g = DoorPartBucket("Door_Glass")
    depth = DEPTH_EXT
    hd = depth * 0.5
    hz = hd + 0.015

    if not two_cell:
        add_frame_shell(f, APERTURE_1_W * 0.5, APERTURE_1_H, ARCH_1_HW, ARCH_1_TOP, depth, jamb_w=0.06, head_h=0.06, arch_t=0.028, sill_h=0.022, sill_mat=SLOT_HARDWARE)
        # Welded steel corner gusset plates + anchor bolts along casing flange
        for sgn_x in (-1.0, 1.0):
            for zs in (-1.0, 1.0):
                for by in (0.35, 1.18, 2.05):
                    f.cyl(sgn_x * 0.78, by, zs * (hd + 0.032), 0.011, 0.012, SLOT_HARDWARE, segs=6, rot_x=90.0)
        add_door_closer_body(f, -0.44, APERTURE_1_H - 0.10, hd - 0.004)
        add_door_closer_body(f, 0.44, APERTURE_1_H - 0.10, hd - 0.004)
        leaf_specs = [
            ("Door_Leaf_L", (-0.69, 0.0, hz), 1.0, 0.684, 2.305),
            ("Door_Leaf_R", (0.69, 0.0, hz), -1.0, 0.684, 2.305),
        ]
    else:
        add_2cell_frame_and_sidelights(
            f, g, depth, transom_y0=2.24, transom_y1=2.34, mullion_in_x=1.04, mullion_w=0.06,
            dado_h=0.90, dado_mat=SLOT_FRAME, sidelight_muntin_rows=2, transom_muntin_cols=4,
            sill_mat=SLOT_HARDWARE, add_closers=True, ribbed_dado=True,
        )
        # Industrial corner steel gusset plates on outer frame
        for sgn_x in (-1.0, 1.0):
            for zs in (-1.0, 1.0):
                for by in (0.40, 1.25, 2.15, 2.65):
                    f.cyl(sgn_x * 1.785, by, zs * (hd + 0.030), 0.012, 0.012, SLOT_HARDWARE, segs=6, rot_x=90.0)
        leaf_specs = [
            ("Door_Leaf_L", (-1.04, 0.0, hz), 1.0, 1.028, 2.220),
            ("Door_Leaf_R", (1.04, 0.0, hz), -1.0, 1.028, 2.220),
        ]

    parts: List[DoorPartBucket] = [f]
    if two_cell:
        parts.append(g)

    leaf_t = 0.062
    for name, pivot, sgn, lw, lh in leaf_specs:
        lf = DoorPartBucket(name, pivot_u=pivot)
        x0, x1 = sorted((sgn * 0.004, sgn * lw))
        z0, z1 = -leaf_t, 0.0
        # Narrow bolted fire-rated wired vision glass window
        vx0, vx1 = sorted((sgn * (lw * 0.5 - (0.12 if not two_cell else 0.16)), sgn * (lw * 0.5 + (0.12 if not two_cell else 0.16))))
        vy0, vy1 = 1.32, lh - 0.34
        add_solid_leaf_with_opening(lf, x0, x1, 0.018, lh, z0, z1, (vx0, vx1, vy0, vy1), SLOT_LEAF, bevel=0.004)
        add_framed_glass_pane(lf, vx0, vx1, vy0, vy1, z0, z1, bead_mat=SLOT_FRAME, glass_mat=SLOT_GLASS, gasket=True, wire_grid=True, bead_w=0.024)
        # Bolts around vision clamp frame
        for bx in (vx0 - 0.012, vx1 + 0.012):
            for by in (vy0, (vy0 + vy1) * 0.5, vy1):
                lf.cyl(bx, by, z0 - 0.009, 0.006, 0.006, SLOT_HARDWARE, segs=6, rot_x=90.0)
                lf.cyl(bx, by, z1 + 0.009, 0.006, 0.006, SLOT_HARDWARE, segs=6, rot_x=90.0)
        # Stamped horizontal steel reinforcement ribs below vision window
        for ry in (0.50, 0.64, 0.78):
            lf.box_bounds(min(x0, x1) + 0.05, max(x0, x1) - 0.05, ry - 0.016, ry + 0.016, z0 - 0.006, z0 + 0.001, SLOT_LEAF, bevel=0.004)
            lf.box_bounds(min(x0, x1) + 0.05, max(x0, x1) - 0.05, ry - 0.016, ry + 0.016, z1 - 0.001, z1 + 0.006, SLOT_LEAF, bevel=0.004)
        # Thick stainless kickplates & heavy black forklift rubber bumper strip
        add_kickplates_both_sides(lf, x0, x1, 0.022, 0.380, z0, z1, mat=SLOT_HARDWARE)
        lf.box_bounds(min(x0, x1) + 0.02, max(x0, x1) - 0.02, 0.85, 0.94, z0 - 0.018, z0 + 0.002, SLOT_ACCENT, bevel=0.005)
        lf.box_bounds(min(x0, x1) + 0.02, max(x0, x1) - 0.02, 0.85, 0.94, z1 - 0.002, z1 + 0.018, SLOT_ACCENT, bevel=0.005)
        # Panic crash bar (+Z) and industrial lever/grab bar (-Z)
        px_a, px_b = sorted((sgn * 0.06, sgn * (lw - 0.06)))
        add_panic_bar(lf, px_a, px_b, 1.03, z1, bar_mat=SLOT_HARDWARE, cap_mat=SLOT_ACCENT)
        add_lever_lockset_both_sides(lf, sgn * (lw - 0.070), 1.03, -sgn, z0, z1, mat=SLOT_HARDWARE, long_plate=True, back_only=True)
        # Steel overlap astragal bar on right leaf
        if sgn < 0:
            lf.box_bounds(-lw - 0.018, -lw + 0.012, 0.02, lh - 0.01, z1 - 0.004, z1 + 0.010, SLOT_FRAME, bevel=0.002)
            lf.box_bounds(-lw - 0.018, -lw + 0.012, 0.02, lh - 0.01, z0 - 0.010, z0 + 0.004, SLOT_FRAME, bevel=0.002)
        add_barrel_hinges(lf, (0.28, lh * 0.50, lh - 0.28) if not two_cell else (0.24, 0.78, 1.38, lh - 0.24), radius=0.016, height=0.130, leaf_t=leaf_t, sign_x=sgn)
        add_closer_arm_on_leaf(lf, sgn, lh - 0.055, z1, reach=0.27)
        parts.append(lf)

    return parts


def _build_bunker_blast_1cell() -> List[DoorPartBucket]:
    f = DoorPartBucket("Door_Frame")
    leaf = DoorPartBucket("Door_Leaf_R", pivot_u=(0.66, 0.0, 0.205))
    depth = DEPTH_BLAST  # 0.38 m
    hd = depth * 0.5     # 0.19 m
    hw, h = APERTURE_1_W * 0.5, APERTURE_1_H

    # Massive riveted steel bulkhead frame (depth 0.38 m, architrave ±0.81 x 2.44)
    add_frame_shell(f, hw, h, ARCH_1_HW, ARCH_1_TOP, depth, jamb_w=0.145, head_h=0.120, arch_t=0.036, sill_h=0.095, sill_mat=SLOT_FRAME, frame_mat=SLOT_FRAME, add_gasket=False, bevel=0.008)
    # Stepped armored sill lip with ribbed tread bars
    f.box_bounds(-hw + 0.02, hw - 0.02, 0.0, 0.105, -hd - 0.06, hd + 0.06, SLOT_FRAME, bevel=0.008)
    for rz in (-0.19, -0.11, 0.0, 0.11, 0.19):
        f.box_bounds(-hw + 0.14, hw - 0.14, 0.104, 0.113, rz - 0.012, rz + 0.012, SLOT_HARDWARE, bevel=0.002)
    # Thick rubber pressure-seal gasket ring around +Z bulkhead seating face
    f.box_bounds(-0.625, -0.585, 0.095, h - 0.085, hd + 0.001, hd + 0.016, SLOT_ACCENT, bevel=0.002)
    f.box_bounds(0.585, 0.625, 0.095, h - 0.085, hd + 0.001, hd + 0.016, SLOT_ACCENT, bevel=0.002)
    f.box_bounds(-0.625, 0.625, h - 0.115, h - 0.075, hd + 0.001, hd + 0.016, SLOT_ACCENT, bevel=0.002)
    f.box_bounds(-0.625, 0.625, 0.088, 0.118, hd + 0.001, hd + 0.016, SLOT_ACCENT, bevel=0.002)

    # Welded triangular corner gussets on BOTH bulkhead faces
    for sgn_x in (-1.0, 1.0):
        for zs in (-1.0, 1.0):
            z0 = zs * (hd + 0.036)
            z1 = zs * (hd + 0.062)
            # Bottom corner gusset
            f.prism_xy([(sgn_x * 0.61, 0.105), (sgn_x * 0.45, 0.105), (sgn_x * 0.61, 0.275)], min(z0, z1), max(z0, z1), SLOT_FRAME, bevel=0.004)
            # Top corner gusset
            f.prism_xy([(sgn_x * 0.61, h - 0.12), (sgn_x * 0.45, h - 0.12), (sgn_x * 0.61, h - 0.29)], min(z0, z1), max(z0, z1), SLOT_FRAME, bevel=0.004)
            # Perimeter hex rivets along outer bulkhead flange
            for by in np.linspace(0.18, h - 0.14, 10):
                f.cyl(sgn_x * 0.745, float(by), zs * (hd + 0.042), 0.014, 0.016, SLOT_HARDWARE, segs=6, rot_x=90.0)
        for bx in np.linspace(-0.56, 0.56, 7):
            for zs in (-1.0, 1.0):
                f.cyl(float(bx), h - 0.040, zs * (hd + 0.042), 0.014, 0.016, SLOT_HARDWARE, segs=6, rot_x=90.0)

    # Heavy welded barrel hinge weld-blocks along right jamb at x=+0.66, z=+0.205
    for hy in (0.42, 1.18, 1.94):
        f.box(0.715, hy, hd + 0.015, 0.11, 0.16, 0.055, SLOT_FRAME, bevel=0.005)
        f.cyl(0.66, hy, hd + 0.015, 0.030, 0.17, SLOT_HARDWARE, segs=16, bevel=0.003)

    # Armored heavy 1.22 m x 0.09 m steel slab (local x = 0..-1.22, local z = -0.010..+0.080 clears +0.19 bulkhead cleanly!)
    lw = 1.22
    ly0, ly1 = 0.095, 2.295
    lz0, lz1 = -0.010, 0.080
    leaf.box_bounds(-lw, 0.0, ly0, ly1, lz0, lz1, SLOT_LEAF, bevel=0.008)
    # Raised perimeter armor flange rim on BOTH faces
    rim = 0.075
    for zs, zf in ((-1.0, lz0), (1.0, lz1)):
        za, zb = sorted((zf, zf + zs * 0.018))
        leaf.box_bounds(-lw + 0.015, -0.015, ly1 - rim, ly1 - 0.015, za, zb, SLOT_FRAME, bevel=0.005)
        leaf.box_bounds(-lw + 0.015, -0.015, ly0 + 0.015, ly0 + rim, za, zb, SLOT_FRAME, bevel=0.005)
        leaf.box_bounds(-lw + 0.015, -lw + rim, ly0 + rim, ly1 - rim, za, zb, SLOT_FRAME, bevel=0.005)
        leaf.box_bounds(-rim, -0.015, ly0 + rim, ly1 - rim, za, zb, SLOT_FRAME, bevel=0.005)
        # Heavy horizontal & cross reinforcement ribs
        for ry in (0.62, 1.56):
            leaf.box_bounds(-lw + rim, -rim, ry - 0.032, ry + 0.032, za, zb, SLOT_FRAME, bevel=0.004)
        # Perimeter armored rivet rows
        for rx in np.linspace(-lw + 0.06, -0.06, 9):
            leaf.cyl(float(rx), ly1 - 0.045, zf + zs * 0.022, 0.011, 0.012, SLOT_HARDWARE, segs=6, rot_x=90.0)
            leaf.cyl(float(rx), ly0 + 0.045, zf + zs * 0.022, 0.011, 0.012, SLOT_HARDWARE, segs=6, rot_x=90.0)
        for ry in np.linspace(ly0 + 0.14, ly1 - 0.14, 10):
            leaf.cyl(-lw + 0.045, float(ry), zf + zs * 0.022, 0.011, 0.012, SLOT_HARDWARE, segs=6, rot_x=90.0)
            leaf.cyl(-0.045, float(ry), zf + zs * 0.022, 0.011, 0.012, SLOT_HARDWARE, segs=6, rot_x=90.0)

    # Central 6-spoke heavy cast locking handwheel + gearbox hub on BOTH faces
    wx, wy = -lw * 0.50, 1.09
    for zs, zf in ((-1.0, lz0), (1.0, lz1)):
        # Gearbox boss plate
        leaf.cyl(wx, wy, zf + zs * 0.018, 0.145, 0.036, SLOT_FRAME, segs=20, rot_x=90.0, bevel=0.004)
        leaf.cyl(wx, wy, zf + zs * 0.068, 0.044, 0.095, SLOT_ACCENT, segs=16, rot_x=90.0, bevel=0.004)
        # 6 spokes + heavy outer rim wheel
        wheel_z = zf + zs * 0.105
        leaf.torus_ring(wx, wy, wheel_z, 0.255, 0.024, SLOT_HARDWARE, major_segs=28, minor_segs=10, axis="Z")
        for s in range(6):
            ang = math.radians(s * 60.0)
            p1 = (wx + math.cos(ang) * 0.25, wy + math.sin(ang) * 0.25, wheel_z)
            leaf.tube_between((wx, wy, wheel_z - zs * 0.014), p1, 0.016, SLOT_HARDWARE, segs=10)
        # Central spindle cap nut
        leaf.cyl(wx, wy, wheel_z + zs * 0.018, 0.030, 0.026, SLOT_HARDWARE, segs=6, rot_x=90.0)

    # 4 radiating locking-dog bar linkages + heavy edge wedge clamps on +Z side
    dog_targets = [
        (-lw + 0.03, 0.50),
        (-lw + 0.03, 1.68),
        (wx, ly1 - 0.04),
        (wx, ly0 + 0.04),
    ]
    for dx, dy in dog_targets:
        leaf.tube_between((wx, wy, lz1 + 0.030), (dx, dy, lz1 + 0.030), 0.016, SLOT_HARDWARE, segs=10)
        leaf.box(dx, dy, lz1 + 0.030, 0.068, 0.088, 0.048, SLOT_ACCENT, bevel=0.005)
        leaf.cyl(dx, dy, lz1 + 0.055, 0.015, 0.024, SLOT_HARDWARE, segs=6, rot_x=90.0)

    # Armored circular submarine viewport above handwheel (thick bolted bezel + recessed glass)
    vy = 1.84
    leaf.cyl(wx, vy, (lz0 + lz1) * 0.5, 0.105, 0.098, SLOT_GLASS, segs=20, rot_x=90.0)
    for zs, zf in ((-1.0, lz0), (1.0, lz1)):
        leaf.torus_ring(wx, vy, zf + zs * 0.014, 0.118, 0.026, SLOT_FRAME, major_segs=24, minor_segs=10, axis="Z")
        for b in range(8):
            ang = math.radians(b * 45.0)
            leaf.cyl(wx + math.cos(ang) * 0.120, vy + math.sin(ang) * 0.120, zf + zs * 0.034, 0.009, 0.016, SLOT_HARDWARE, segs=6, rot_x=90.0)

    # Heavy multi-knuckle armored barrel hinges at pivot (0, y, 0)
    add_barrel_hinges(leaf, (0.42, 1.18, 1.94), height=0.19, radius=0.026, leaf_t=0.085, mat=SLOT_HARDWARE, sign_x=-1.0)
    return [f, leaf]


def _build_tent_vestibule_1cell() -> List[DoorPartBucket]:
    f = DoorPartBucket("Door_Frame")
    flaps = DoorPartBucket("Door_Flaps")
    depth = DEPTH_EXT
    hd = depth * 0.5
    hw, h = APERTURE_1_W * 0.5, APERTURE_1_H

    # Lightweight canvas perimeter weather flange wrapping cutout edges (zero wood/rigid slabs!)
    for sgn in (-1.0, 1.0):
        f.box_bounds(*sorted((sgn * hw, sgn * ARCH_1_HW)), 0.0, ARCH_1_TOP, -hd - 0.016, hd + 0.016, SLOT_TENT, bevel=0.006)
    f.box_bounds(-ARCH_1_HW, ARCH_1_HW, h, ARCH_1_TOP, -hd - 0.016, hd + 0.016, SLOT_TENT, bevel=0.006)

    # Extruded aluminum tubular tent-pole portal arch (outer + inner twin tubes joined by cross rungs & gussets)
    for zt in (-0.11, 0.11):
        for sgn in (-1.0, 1.0):
            px = sgn * 0.715
            # Vertical main leg pole + bolted floor baseplate
            f.cyl(px, (h - 0.06) * 0.5, zt, 0.024, h - 0.06, SLOT_FRAME, segs=14)
            f.box(px, 0.010, zt, 0.11, 0.020, 0.11, SLOT_FRAME, bevel=0.003)
            for bx in (-0.036, 0.036):
                f.cyl(px + bx, 0.024, zt, 0.008, 0.012, SLOT_HARDWARE, segs=6)
        # Top horizontal cross-beam pole + bolted cast corner gusset elbow brackets
        f.tube_between((-0.715, h - 0.06, zt), (0.715, h - 0.06, zt), 0.025, SLOT_FRAME, segs=14)
        for sgn in (-1.0, 1.0):
            f.box(sgn * 0.70, h - 0.075, zt, 0.085, 0.085, 0.065, SLOT_HARDWARE, bevel=0.005)
            # Angled corner knee brace tube
            f.tube_between((sgn * 0.715, h - 0.36, zt), (sgn * 0.44, h - 0.06, zt), 0.016, SLOT_FRAME, segs=10)
    # Cross-brace spacers between front & back tubular arch
    for sgn in (-1.0, 1.0):
        for ry in (0.65, 1.40, h - 0.06):
            f.tube_between((sgn * 0.715, ry, -0.11), (sgn * 0.715, ry, 0.11), 0.015, SLOT_FRAME, segs=10)
    for rx in (-0.36, 0.0, 0.36):
        f.tube_between((rx, h - 0.06, -0.11), (rx, h - 0.06, 0.11), 0.015, SLOT_FRAME, segs=10)

    # Rolled pleated top canvas valance across header (y = 2.04..2.38) with dark webbing tie-up straps
    val_rings = []
    for xi in range(13):
        t = xi / 12.0
        vx = -0.74 + 1.48 * t
        sag = math.sin(t * math.pi) * 0.025
        # Slightly undulating rolled cylinder cross-section
        r_var = 0.094 + math.sin(t * math.pi * 6.0) * 0.012
        ring = []
        for j in range(12):
            ang = (2.0 * math.pi * j) / 12.0
            vy = 2.11 - sag + math.sin(ang) * r_var * 0.85
            vz = math.cos(ang) * (r_var * 1.15)
            ring.append((vx, vy, vz))
        val_rings.append(ring)
    f.swept_profile(val_rings, SLOT_TENT, closed_caps=True, smooth=True)
    # Upper flat valance apron attaching rolled canvas to header bar
    f.box_bounds(-0.75, 0.75, 2.15, h + 0.02, -0.135, 0.135, SLOT_TENT, bevel=0.010, smooth=True)
    # 3 dark webbing tie straps + cam buckles holding rolled valance
    for sx in (-0.42, 0.0, 0.42):
        f.torus_ring(sx, 2.11, 0.0, 0.104, 0.018, SLOT_ACCENT, major_segs=18, minor_segs=6, axis="X")
        f.box(sx, 2.08, 0.106, 0.044, 0.036, 0.018, SLOT_HARDWARE, bevel=0.002)
        f.box(sx, 2.08, -0.106, 0.044, 0.036, 0.018, SLOT_HARDWARE, bevel=0.002)

    # Door_Flaps: gathered multi-segment rolled canvas curtains tied back strictly outside x = ±0.64 (clear >= 1.28 m!)
    for sgn in (-1.0, 1.0):
        flap_rings = []
        n_y = 14
        for yi in range(n_y + 1):
            t = yi / float(n_y)  # 0 bottom -> 1 top
            yy = 0.03 + (2.15 - 0.03) * t
            # Gently cinched inward waist near tie strap (y ~ 1.05), always strictly outside ±0.645!
            waist = math.exp(-((yy - 1.05) / 0.42) ** 2)
            x_center = sgn * (0.715 - 0.010 * (1.0 - waist))
            rx = 0.056 - 0.014 * waist  # minimum inner x = 0.715 - 0.056 = 0.659 > 0.64!
            rz = 0.145 - 0.032 * waist
            ring = []
            for j in range(14):
                ang = (2.0 * math.pi * j) / 14.0
                # Vertical canvas fold ripples
                ripple = 1.0 + 0.18 * math.sin(ang * 4.0 + t * 2.2) * (0.5 + 0.5 * (1.0 - waist))
                # Slight outer swell so inner edge never crosses ±0.645
                dx = math.cos(ang) * rx * ripple
                dz = math.sin(ang) * rz * ripple
                ring.append((x_center + dx, yy, dz))
            flap_rings.append(ring)
        flaps.swept_profile(flap_rings, SLOT_TENT, closed_caps=True, smooth=True)

        # Two dark webbing cinch straps wrapping each gathered curtain + metal buckles
        for sy in (0.96, 1.12):
            for si in range(16):
                a0 = (2.0 * math.pi * si) / 16.0
                a1 = (2.0 * math.pi * (si + 1)) / 16.0
                p0 = (sgn * 0.715 + math.cos(a0) * 0.054, sy, math.sin(a0) * 0.130)
                p1 = (sgn * 0.715 + math.cos(a1) * 0.054, sy, math.sin(a1) * 0.130)
                flaps.beam(p0, p1, 0.020, 0.044, SLOT_ACCENT, bevel=0.002)
            # Buckle clasp on +Z side
            flaps.box(sgn * 0.675, sy, 0.118, 0.044, 0.048, 0.018, SLOT_HARDWARE, bevel=0.003)

        # 2 parted translucent PVC strip-curtain strips tucked cleanly near jamb edge (outside ±0.64!)
        for idx, z_strip in enumerate((-0.045, 0.045)):
            s_rings = []
            for yi in range(11):
                t = yi / 10.0
                yy = 0.05 + (2.08 - 0.05) * t
                # Gentle curved sway pulling back toward outer jamb as it reaches waist
                pull_out = math.sin((1.0 - t) * math.pi) * 0.028
                sx_in = sgn * (0.648 + pull_out + idx * 0.006)
                sx_out = sx_in + sgn * 0.028
                s_rings.append([
                    (min(sx_in, sx_out), yy, z_strip - 0.038),
                    (max(sx_in, sx_out), yy, z_strip - 0.038),
                    (max(sx_in, sx_out), yy, z_strip + 0.038),
                    (min(sx_in, sx_out), yy, z_strip + 0.038),
                ])
            flaps.swept_profile(s_rings, SLOT_GLASS, closed_caps=True, smooth=True)

    return [f, flaps]


def _build_single_15leaf(style: str) -> List[DoorPartBucket]:
    """Build 1.5-Leaf Single Door (0.32m left sidelight + 0.04m mullion + 1.06m active right leaf)."""
    f = DoorPartBucket("Door_Frame")
    g = DoorPartBucket("Door_Glass")
    leaf = DoorPartBucket("Door_Leaf_R", pivot_u=(0.69, 0.0, DEPTH_INT * 0.5 + 0.015))

    depth = DEPTH_INT  # 0.22 m
    hd = depth * 0.5
    hw, h = APERTURE_1_W * 0.5, APERTURE_1_H
    add_frame_shell(
        f, hw, h, ARCH_1_HW, ARCH_1_TOP, depth,
        jamb_w=0.055, head_h=0.06, arch_t=0.022, sill_h=0.016,
        sill_mat=(SLOT_FRAME if style == "historic" else SLOT_HARDWARE),
        add_gasket=(style != "historic"),
    )
    # Mullion post (-0.43..-0.39) separating 0.32m left fixed sidelight (-0.75..-0.43) from 1.08m active opening (-0.39..+0.69)
    f.box_bounds(-0.43, -0.39, 0.0, h - 0.055, -hd + 0.004, hd - 0.004, SLOT_FRAME, bevel=0.003)
    if style != "historic":
        f.box_bounds(-0.39, -0.376, 0.02, h - 0.06, hd - 0.068, hd - 0.048, SLOT_ACCENT, bevel=0.002)
    add_door_closer_body(f, 0.38, h - 0.10, hd - 0.004)

    # Left fixed sidelight (-0.695..-0.43)
    sl_x0, sl_x1 = -0.695, -0.430
    if style == "clinic":
        f.box_bounds(sl_x0, sl_x1, 0.016, 0.10, -hd * 0.52, hd * 0.52, SLOT_FRAME, bevel=0.003)
        g.box_bounds(sl_x0, sl_x1, 0.10, h - 0.06, -0.008, 0.008, SLOT_GLASS, bevel=0.0)
        for zs in (-1.0, 1.0):
            z0, z1 = (0.008, 0.028) if zs > 0 else (-0.028, -0.008)
            f.box_bounds(sl_x0, sl_x0 + 0.020, 0.10, h - 0.06, z0, z1, SLOT_FRAME, bevel=0.002)
            f.box_bounds(sl_x1 - 0.020, sl_x1, 0.10, h - 0.06, z0, z1, SLOT_FRAME, bevel=0.002)
    elif style == "steel":
        # Lower solid ribbed steel kick panel + upper wired safety sidelight glazing
        f.box_bounds(sl_x0, sl_x1, 0.016, 0.90, -hd * 0.55, hd * 0.55, SLOT_FRAME, bevel=0.003)
        for ry in (0.28, 0.46, 0.64):
            f.box_bounds(sl_x0 + 0.02, sl_x1 - 0.02, ry - 0.012, ry + 0.012, -hd * 0.62, hd * 0.62, SLOT_FRAME, bevel=0.002)
        g.box_bounds(sl_x0, sl_x1, 0.90, h - 0.06, -0.008, 0.008, SLOT_GLASS, bevel=0.0)
        for wy in np.linspace(1.06, h - 0.18, 8):
            f.box_bounds(sl_x0, sl_x1, float(wy) - 0.003, float(wy) + 0.003, -0.010, 0.010, SLOT_ACCENT, bevel=0.0)
        f.box_bounds(-0.566, -0.560, 0.90, h - 0.06, -0.010, 0.010, SLOT_ACCENT, bevel=0.0)
    else:  # historic
        # Heritage plinth blocks & lower raised wood dado + 4-pane divided upper sidelight
        for zs in (-1.0, 1.0):
            f.box_bounds(-0.81, -0.69, 0.0, 0.24, min(zs * hd, zs * (hd + 0.044)), max(zs * hd, zs * (hd + 0.044)), SLOT_FRAME, bevel=0.004)
            f.box_bounds(0.69, 0.81, 0.0, 0.24, min(zs * hd, zs * (hd + 0.044)), max(zs * hd, zs * (hd + 0.044)), SLOT_FRAME, bevel=0.004)
            f.box_bounds(-0.83, 0.83, 2.38, 2.46, min(zs * hd, zs * (hd + 0.052)), max(zs * hd, zs * (hd + 0.052)), SLOT_FRAME, bevel=0.005)
        f.box_bounds(sl_x0, sl_x1, 0.016, 0.78, -hd * 0.50, hd * 0.50, SLOT_FRAME, bevel=0.004)
        for zs in (-1.0, 1.0):
            f.box_bounds(sl_x0 + 0.04, sl_x1 - 0.04, 0.12, 0.68, zs * hd * 0.50 - 0.012, zs * hd * 0.50 + 0.012, SLOT_FRAME, bevel=0.006)
        g.box_bounds(sl_x0, sl_x1, 0.78, h - 0.06, -0.008, 0.008, SLOT_GLASS, bevel=0.0)
        for r in range(1, 4):
            ry = 0.78 + (h - 0.06 - 0.78) * (r / 4.0)
            f.box_bounds(sl_x0, sl_x1, ry - 0.012, ry + 0.012, -0.026, 0.026, SLOT_FRAME, bevel=0.002)

    # Single realistic 1.06 m wide active leaf (pivot at +0.69, vertices x = -0.005..-1.065)
    lw = 1.060
    x0, x1 = -0.005 - lw, -0.005
    lh = 2.310
    leaf_t = 0.054 if style != "steel" else 0.060
    z0, z1 = -leaf_t, 0.0

    if style == "clinic":
        vx0, vx1, vy0, vy1 = -lw + 0.14, -lw + 0.34, 0.88, lh - 0.24
        add_solid_leaf_with_opening(leaf, x0, x1, 0.015, lh, z0, z1, (vx0, vx1, vy0, vy1), SLOT_LEAF, bevel=0.004)
        add_framed_glass_pane(leaf, vx0, vx1, vy0, vy1, z0, z1, bead_mat=SLOT_FRAME, glass_mat=SLOT_GLASS, gasket=True, bead_w=0.020)
        add_kickplates_both_sides(leaf, x0, x1, 0.020, 0.340, z0, z1, mat=SLOT_HARDWARE)
        add_kickplates_both_sides(leaf, x0, x1, 0.900, 1.060, z0, z1, mat=SLOT_HARDWARE)
        add_lever_lockset_both_sides(leaf, -lw + 0.072, 1.02, 1.0, z0, z1, mat=SLOT_HARDWARE, long_plate=False)
        add_tubular_pull_both_sides(leaf, -lw + 0.072, 1.24, 0.34, z0, z1, bar_r=0.012, standoff=0.052)
    elif style == "steel":
        vx0, vx1, vy0, vy1 = -lw * 0.52 - 0.12, -lw * 0.52 + 0.12, 1.40, 2.02
        add_solid_leaf_with_opening(leaf, x0, x1, 0.016, lh, z0, z1, (vx0, vx1, vy0, vy1), SLOT_LEAF, bevel=0.004)
        add_framed_glass_pane(leaf, vx0, vx1, vy0, vy1, z0, z1, bead_mat=SLOT_FRAME, glass_mat=SLOT_GLASS, gasket=True, wire_grid=True, bead_w=0.022)
        add_kickplates_both_sides(leaf, x0, x1, 0.020, 0.360, z0, z1, mat=SLOT_HARDWARE)
        # Vented lower louver grille slots on BOTH faces
        for ly_slat in np.linspace(0.46, 0.72, 6):
            leaf.box(-lw * 0.50, float(ly_slat), z0 - 0.005, lw * 0.44, 0.020, 0.014, SLOT_ACCENT, rot_x=22.0, bevel=0.001)
            leaf.box(-lw * 0.50, float(ly_slat), z1 + 0.005, lw * 0.44, 0.020, 0.014, SLOT_ACCENT, rot_x=-22.0, bevel=0.001)
        add_panic_bar(leaf, -lw + 0.07, -0.07, 1.03, z1, bar_mat=SLOT_HARDWARE, cap_mat=SLOT_ACCENT)
        add_lever_lockset_both_sides(leaf, -lw + 0.072, 1.03, 1.0, z0, z1, mat=SLOT_HARDWARE, long_plate=True, back_only=True)
    else:  # historic
        vx0, vx1, vy0, vy1 = -lw + 0.145, -0.145, 0.92, lh - 0.16
        add_solid_leaf_with_opening(leaf, x0, x1, 0.016, lh, z0, z1, (vx0, vx1, vy0, vy1), SLOT_LEAF, bevel=0.005)
        add_framed_glass_pane(leaf, vx0, vx1, vy0, vy1, z0, z1, bead_mat=SLOT_LEAF, glass_mat=SLOT_GLASS, gasket=False, muntin_cols=2, muntin_rows=3, muntin_w=0.022, bead_w=0.026)
        # Raised lower coffered wood panel on BOTH faces
        for zs, zf in ((-1.0, z0), (1.0, z1)):
            leaf.box_bounds(-lw + 0.145, -0.145, 0.16, 0.80, min(zf, zf + zs * 0.012), max(zf, zf + zs * 0.012), SLOT_LEAF, bevel=0.006)
            leaf.box_bounds(-lw + 0.195, -0.195, 0.21, 0.75, min(zf + zs * 0.008, zf + zs * 0.022), max(zf + zs * 0.008, zf + zs * 0.022), SLOT_LEAF, bevel=0.010)
        add_kickplates_both_sides(leaf, x0, x1, 0.020, 0.125, z0, z1, mat=SLOT_HARDWARE)
        add_lever_lockset_both_sides(leaf, -lw + 0.074, 1.02, 1.0, z0, z1, mat=SLOT_HARDWARE, long_plate=True)

    add_barrel_hinges(leaf, (0.28, lh * 0.50, lh - 0.28), leaf_t=leaf_t, finial=(style == "historic"), sign_x=-1.0)
    add_closer_arm_on_leaf(leaf, -1.0, lh - 0.055, z1, reach=0.25)
    return [f, g, leaf]


# Registry of ALL 16 exact FBX assets in 4x4 Contact Sheet order (explicit literals for single-owner test)
ASSET_SPECS = [
    ("AutoSlideGlass_1Cell",        "POI_V6_Door_AutoSlideGlass_1Cell.fbx",        lambda: _build_auto_slide_glass(False),         False),
    ("AutoSlideGlass_2Cell",        "POI_V6_Door_AutoSlideGlass_2Cell.fbx",        lambda: _build_auto_slide_glass(True),          True),
    ("ClinicDoubleSwing_1Cell",     "POI_V6_Door_ClinicDoubleSwing_1Cell.fbx",     lambda: _build_clinic_double_swing(False),      False),
    ("ClinicDoubleSwing_2Cell",     "POI_V6_Door_ClinicDoubleSwing_2Cell.fbx",     lambda: _build_clinic_double_swing(True),       True),
    ("GlassAluDouble_1Cell",        "POI_V6_Door_GlassAluDouble_1Cell.fbx",        lambda: _build_glass_alu_double(False),         False),
    ("GlassAluDouble_2Cell",        "POI_V6_Door_GlassAluDouble_2Cell.fbx",        lambda: _build_glass_alu_double(True),          True),
    ("HistoricPortalDouble_1Cell",  "POI_V6_Door_HistoricPortalDouble_1Cell.fbx",  lambda: _build_historic_portal_double(False),   False),
    ("HistoricPortalDouble_2Cell",  "POI_V6_Door_HistoricPortalDouble_2Cell.fbx",  lambda: _build_historic_portal_double(True),    True),
    ("HistoricPortalGothic_1Cell",  "POI_V6_Door_HistoricPortalGothic_1Cell.fbx",  lambda: _build_historic_portal_gothic_1cell(),  False),
    ("IndustrialSteelDouble_1Cell", "POI_V6_Door_IndustrialSteelDouble_1Cell.fbx", lambda: _build_industrial_steel_double(False),  False),
    ("IndustrialSteelDouble_2Cell", "POI_V6_Door_IndustrialSteelDouble_2Cell.fbx", lambda: _build_industrial_steel_double(True),   True),
    ("BunkerBlast_1Cell",           "POI_V6_Door_BunkerBlast_1Cell.fbx",           lambda: _build_bunker_blast_1cell(),            False),
    ("TentVestibule_1Cell",         "POI_V6_Door_TentVestibule_1Cell.fbx",         lambda: _build_tent_vestibule_1cell(),          False),
    ("ClinicSingle_1Cell",          "POI_V6_Door_ClinicSingle_1Cell.fbx",          lambda: _build_single_15leaf("clinic"),         False),
    ("SteelSingle_1Cell",           "POI_V6_Door_SteelSingle_1Cell.fbx",           lambda: _build_single_15leaf("steel"),          False),
    ("HistoricSingleGlass_1Cell",   "POI_V6_Door_HistoricSingleGlass_1Cell.fbx",   lambda: _build_single_15leaf("historic"),       False),
]


# ---------------------------------------------------------------------------
# Crisp 5x7 Built-in Bitmap Label Stamper (Zero External Dependencies)
# ---------------------------------------------------------------------------

_FONT_5X7: Dict[str, List[str]] = {
    "A": ["01110","10001","10001","11111","10001","10001","10001"],
    "B": ["11110","10001","10001","11110","10001","10001","11110"],
    "C": ["01111","10000","10000","10000","10000","10000","01111"],
    "D": ["11110","10001","10001","10001","10001","10001","11110"],
    "E": ["11111","10000","10000","11110","10000","10000","11111"],
    "F": ["11111","10000","10000","11110","10000","10000","10000"],
    "G": ["01111","10000","10000","10111","10001","10001","01110"],
    "H": ["10001","10001","10001","11111","10001","10001","10001"],
    "I": ["11111","00100","00100","00100","00100","00100","11111"],
    "J": ["00111","00010","00010","00010","10010","10010","01100"],
    "K": ["10001","10010","10100","11000","10100","10010","10001"],
    "L": ["10000","10000","10000","10000","10000","10000","11111"],
    "M": ["10001","11011","10101","10101","10001","10001","10001"],
    "N": ["10001","11001","10101","10011","10001","10001","10001"],
    "O": ["01110","10001","10001","10001","10001","10001","01110"],
    "P": ["11110","10001","10001","11110","10000","10000","10000"],
    "Q": ["01110","10001","10001","10001","10101","10010","01101"],
    "R": ["11110","10001","10001","11110","10100","10010","10001"],
    "S": ["01111","10000","10000","01110","00001","00001","11110"],
    "T": ["11111","00100","00100","00100","00100","00100","00100"],
    "U": ["10001","10001","10001","10001","10001","10001","01110"],
    "V": ["10001","10001","10001","10001","10001","01010","00100"],
    "W": ["10001","10001","10001","10101","10101","11011","10001"],
    "X": ["10001","10001","01010","00100","01010","10001","10001"],
    "Y": ["10001","10001","01010","00100","00100","00100","00100"],
    "Z": ["11111","00001","00010","00100","01000","10000","11111"],
    "0": ["01110","10011","10101","10101","11001","10001","01110"],
    "1": ["00100","01100","00100","00100","00100","00100","01110"],
    "2": ["01110","10001","00001","00110","01000","10000","11111"],
    "3": ["11110","00001","00001","01110","00001","00001","11110"],
    "4": ["00010","00110","01010","10010","11111","00010","00010"],
    "5": ["11111","10000","11110","00001","00001","10001","01110"],
    "6": ["01110","10000","11110","10001","10001","10001","01110"],
    "7": ["11111","00001","00010","00100","01000","01000","01000"],
    "8": ["01110","10001","10001","01110","10001","10001","01110"],
    "9": ["01110","10001","10001","01111","00001","00001","01110"],
    "_": ["00000","00000","00000","00000","00000","00000","11111"],
    "-": ["00000","00000","00000","11111","00000","00000","00000"],
    ".": ["00000","00000","00000","00000","00000","01100","01100"],
    " ": ["00000","00000","00000","00000","00000","00000","00000"],
    "(": ["00010","00100","01000","01000","01000","00100","00010"],
    ")": ["01000","00100","00010","00010","00010","00100","01000"],
    "/": ["00001","00010","00010","00100","01000","01000","10000"],
}


def _draw_label(img: np.ndarray, text: str, x0: int, y_top: int, scale: int = 2, fg=(0.96, 0.97, 0.98)) -> None:
    """Stamp text onto top-down image array (shape H, W, 4)."""
    h, w, _ = img.shape
    cx = x0
    for ch in text.upper():
        glyph = _FONT_5X7.get(ch, _FONT_5X7[" "])
        for r, row_str in enumerate(glyph):
            for c, bit in enumerate(row_str):
                if bit == "1":
                    py0 = y_top + r * scale
                    px0 = cx + c * scale
                    py1 = min(h, py0 + scale)
                    px1 = min(w, px0 + scale)
                    if py0 >= 0 and px0 >= 0:
                        img[py0:py1, px0:px1, 0] = fg[0]
                        img[py0:py1, px0:px1, 1] = fg[1]
                        img[py0:py1, px0:px1, 2] = fg[2]
                        img[py0:py1, px0:px1, 3] = 1.0
        cx += 6 * scale


# ---------------------------------------------------------------------------
# LookDev 4x4 Studio Contact Sheet Renderer
# ---------------------------------------------------------------------------

def _create_wall_mockup(two_cell: bool, depth: float) -> bpy.types.Object:
    """Studio matte wall cutout surrounding the door aperture (LookDev only!)."""
    bm = bmesh.new()
    ap_hw = (APERTURE_2_W if two_cell else APERTURE_1_W) * 0.5
    ap_h = APERTURE_2_H if two_cell else APERTURE_1_H
    outer_hw = ap_hw + (1.05 if not two_cell else 0.90)
    outer_h = ap_h + 0.72
    hd = depth * 0.5

    def add_seg(x0, x1, y0, y1):
        sub = bmesh.new()
        bmesh.ops.create_cube(sub, size=1.0)
        bmesh.ops.scale(sub, vec=Vector((x1 - x0, depth * 0.92, y1 - y0)), verts=sub.verts)
        bmesh.ops.transform(sub, matrix=Matrix.Translation(u2b((x0 + x1) * 0.5, (y0 + y1) * 0.5, 0.0)), verts=sub.verts)
        vm = {v.index: bm.verts.new(v.co) for v in sub.verts}
        for f in sub.faces:
            bm.faces.new([vm[v.index] for v in f.verts])
        sub.free()

    add_seg(-outer_hw, -ap_hw, 0.0, outer_h)
    add_seg(ap_hw, outer_hw, 0.0, outer_h)
    add_seg(-ap_hw, ap_hw, ap_h, outer_h)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("_WallMockup_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    mat = bpy.data.materials.get("_StudioWall")
    if mat is None:
        mat = bpy.data.materials.new("_StudioWall")
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        bsdf.inputs["Base Color"].default_value = (0.36, 0.35, 0.33, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.88
    mesh.materials.append(mat)
    obj = bpy.data.objects.new("_WallMockup", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def _setup_studio_lighting(scene: bpy.types.Scene) -> None:
    world = bpy.data.worlds.new("_DoorStudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg is not None:
        bg.inputs["Color"].default_value = (0.14, 0.16, 0.20, 1.0)
        bg.inputs["Strength"].default_value = 1.15

    # Floor studio plane
    bpy.ops.mesh.primitive_plane_add(size=18.0, location=u2b(0.0, -0.002, 0.0))
    fl = bpy.context.active_object
    fl.name = "_StudioFloor"
    fmat = bpy.data.materials.new("_StudioFloorMat")
    fmat.use_nodes = True
    fmat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.20, 0.21, 0.23, 1.0)
    fmat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.65
    fl.data.materials.append(fmat)

    def add_area(name, pos_u, target_u, energy, size, color):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy = energy
        ld.size = size
        ld.color = color
        lo = bpy.data.objects.new(name, ld)
        lo.location = u2b(*pos_u)
        dvec = u2b(*target_u) - lo.location
        lo.rotation_euler = dvec.to_track_quat("-Z", "Y").to_euler()
        bpy.context.collection.objects.link(lo)

    # Front-left warm key, front-right cool fill, rear rim lighting through glass & open leaves
    add_area("KeyLight",  (-3.2, 3.8, 4.6), (0.0, 1.2, 0.2), 340.0, 3.2, (1.00, 0.95, 0.88))
    add_area("FillLight", (4.0, 2.2, 3.8),  (0.0, 1.1, 0.2), 140.0, 3.8, (0.76, 0.86, 1.00))
    add_area("BackRim",   (0.8, 3.6, -4.0), (0.0, 1.3, 0.0), 220.0, 3.6, (0.94, 0.97, 1.00))


def _apply_lookdev_tint(asset_name: str, objs: Sequence[bpy.types.Object]) -> None:
    tints = LOOKDEV_TINTS.get(asset_name, {})
    for o in objs:
        for i, m in enumerate(o.data.materials):
            if m is None:
                continue
            base_slot = m.name.split(".")[0]
            if base_slot in tints:
                o.data.materials[i] = get_or_create_slot_material(
                    base_slot, override_props=tints[base_slot], mat_suffix=f"_LD_{asset_name}"
                )


def render_contact_sheet(out_png: str, engine: str = "BLENDER_EEVEE") -> str:
    tile_w, tile_h = 600, 450
    cols, rows = 4, 4
    canvas = np.zeros((rows * tile_h, cols * tile_w, 4), dtype=np.float32)
    canvas[:, :, 3] = 1.0
    tmp_dir = tempfile.mkdtemp(prefix="poi_v6_doors_ld_")

    for idx, (asset_name, _fbx_name, builder_fn, two_cell) in enumerate(ASSET_SPECS):
        common.clear_scene()
        scene = bpy.context.scene
        scene.render.engine = engine
        if engine == "CYCLES":
            scene.cycles.device = "CPU"
            scene.cycles.samples = 20
            scene.cycles.use_denoising = False
        scene.render.resolution_x = tile_w
        scene.render.resolution_y = tile_h
        scene.render.resolution_percentage = 100
        scene.view_settings.view_transform = "AgX"
        try:
            scene.view_settings.look = "AgX - Medium High Contrast"
        except Exception:
            pass

        _setup_studio_lighting(scene)
        wall_depth = DEPTH_BLAST if asset_name == "BunkerBlast_1Cell" else (
            DEPTH_INT if asset_name in (
                "ClinicDoubleSwing_1Cell", "ClinicDoubleSwing_2Cell",
                "ClinicSingle_1Cell", "SteelSingle_1Cell", "HistoricSingleGlass_1Cell"
            ) else DEPTH_EXT
        )
        _create_wall_mockup(two_cell, wall_depth)

        buckets = builder_fn()
        objs = [o for o in (b.to_object() for b in buckets) if o is not None]
        _apply_lookdev_tint(asset_name, objs)

        # Pose swinging leaves open at 112 deg in Unity (+Y swing-into +Z) so double/single leaf craft is clearly shown!
        open_deg = 112.0
        for o in objs:
            if o.name == "Door_Leaf_L":
                # Unity -openDeg around Y -> Blender similarity transform
                o.rotation_mode = "QUATERNION"
                o.rotation_quaternion = _unity_rot_to_blender(0.0, -open_deg, 0.0).to_quaternion()
            elif o.name == "Door_Leaf_R":
                o.rotation_mode = "QUATERNION"
                o.rotation_quaternion = _unity_rot_to_blender(0.0, +open_deg, 0.0).to_quaternion()

        cam_data = bpy.data.cameras.new("_Cam")
        cam_data.lens = 36.0
        cam = bpy.data.objects.new("_Cam", cam_data)
        if two_cell:
            cam.location = u2b(2.65, 1.88, 5.20)
            target = u2b(0.0, 1.25, 0.28)
        elif asset_name in ("BunkerBlast_1Cell", "ClinicSingle_1Cell", "SteelSingle_1Cell", "HistoricSingleGlass_1Cell"):
            # View right-hinged single doors from -X front-3/4 so the open leaf face (handwheel, louver, muntins) is hero-framed!
            cam.location = u2b(-1.95, 1.54, 3.65)
            target = u2b(0.18, 1.12, 0.34)
        else:
            cam.location = u2b(1.75, 1.56, 3.65)
            target = u2b(0.0, 1.08, 0.22)
        cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(cam)
        scene.camera = cam

        tile_path = os.path.join(tmp_dir, f"tile_{idx:02d}.png")
        scene.render.filepath = tile_path
        scene.render.image_settings.file_format = "PNG"
        bpy.ops.render.render(write_still=True)

        img_b = bpy.data.images.load(tile_path)
        px = np.array(img_b.pixels[:], dtype=np.float32).reshape((tile_h, tile_w, 4))
        # Flip vertically because Blender image pixels are bottom-up
        px = np.flipud(px)
        bpy.data.images.remove(img_b)

        # Crisp dark footer bar + label text
        bar_h = 34
        px[tile_h - bar_h:, :, 0] = 0.07
        px[tile_h - bar_h:, :, 1] = 0.08
        px[tile_h - bar_h:, :, 2] = 0.10
        px[tile_h - bar_h:, :, 3] = 1.0
        px[tile_h - bar_h:tile_h - bar_h + 2, :, :3] = 0.28
        _draw_label(px, f"{idx + 1:02d} {asset_name}", 12, tile_h - bar_h + 10, scale=2, fg=(0.94, 0.96, 0.98))

        # Place in 4x4 grid (top row = row 0)
        r = idx // cols
        c_idx = idx % cols
        # Tile borders
        px[:2, :, :3] = 0.22
        px[-2:, :, :3] = 0.22
        px[:, :2, :3] = 0.22
        px[:, -2:, :3] = 0.22
        canvas[r * tile_h:(r + 1) * tile_h, c_idx * tile_w:(c_idx + 1) * tile_w, :] = px
        print(f"[LookDev] rendered tile {idx + 1:02d}/16: {asset_name}")

    # Clean up temp tiles
    for fn in os.listdir(tmp_dir):
        try:
            os.remove(os.path.join(tmp_dir, fn))
        except OSError:
            pass
    try:
        os.rmdir(tmp_dir)
    except OSError:
        pass

    abs_out = os.path.abspath(out_png)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    out_img = bpy.data.images.new("_DoorSheet", width=cols * tile_w, height=rows * tile_h, alpha=True)
    out_img.pixels = np.flipud(canvas).ravel()
    out_img.filepath_raw = abs_out
    out_img.file_format = "PNG"
    out_img.save()
    bpy.data.images.remove(out_img)
    print(f"[LookDev] saved contact sheet: {abs_out} ({cols * tile_w}x{rows * tile_h})")
    return abs_out


# ---------------------------------------------------------------------------
# Export & FBX Pivot / Normal Verification
# ---------------------------------------------------------------------------

def _mesh_tri_count(objs: Sequence[bpy.types.Object]) -> int:
    total = 0
    for o in objs:
        if o.type == "MESH":
            for p in o.data.polygons:
                total += max(1, len(p.vertices) - 2)
    return total


def _verify_normals_outward(objs: Sequence[bpy.types.Object]) -> Tuple[int, int]:
    """Check closed manifold components have positive signed volume (outward normals)."""
    bad_shells = 0
    open_edges = 0
    for o in objs:
        if o.type != "MESH":
            continue
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bm.normal_update()
        # Check open/boundary edges
        for e in bm.edges:
            if not e.is_manifold:
                open_edges += 1
        # Check signed volume per connected face island
        seen = set()
        for f in bm.faces:
            if f.index in seen:
                continue
            stack = [f]
            island = []
            seen.add(f.index)
            while stack:
                cur = stack.pop()
                island.append(cur)
                for e in cur.edges:
                    for nf in e.link_faces:
                        if nf.index not in seen:
                            seen.add(nf.index)
                            stack.append(nf)
            vol = 0.0
            for inf in island:
                vs = [v.co for v in inf.verts]
                for i in range(1, len(vs) - 1):
                    vol += vs[0].dot(vs[i].cross(vs[i + 1])) / 6.0
            if vol < -1e-7:
                bad_shells += 1
        bm.free()
    return bad_shells, open_edges


def build_and_export_all(out_dir: str, only_filter: Optional[str] = None) -> List[Dict]:
    results = []
    for asset_name, fbx_name, builder_fn, _two_cell in ASSET_SPECS:
        if only_filter and only_filter.lower() not in asset_name.lower():
            continue
        common.clear_scene()
        buckets = builder_fn()
        objs = [o for o in (b.to_object() for b in buckets) if o is not None]

        # Validate exact Slot_* material names
        mats_used = set()
        for o in objs:
            for m in o.data.materials:
                if m is None or m.name not in ALLOWED_SLOTS:
                    raise RuntimeError(f"{asset_name}: illegal material '{m.name if m else None}' on {o.name}")
                mats_used.add(m.name)

        bad_shells, open_edges = _verify_normals_outward(objs)
        tris = _mesh_tri_count(objs)
        fbx_path = os.path.join(out_dir, fbx_name)
        export_door_fbx(objs, fbx_path)
        fsize = os.path.getsize(fbx_path)
        pivots = {
            o.name: tuple(round(v, 4) for v in b2u(*o.location))
            for o in objs
        }
        info = {
            "name": fbx_name,
            "bytes": fsize,
            "tris": tris,
            "mats": sorted(mats_used),
            "pivots": pivots,
            "bad_shells": bad_shells,
            "open_edges": open_edges,
        }
        results.append(info)
        print(
            f"[EXPORT] {info['name']:46s} | {fsize:8d} B | {tris:5d} tris | "
            f"bad_shells={bad_shells} open_edges={open_edges} | mats={info['mats']}"
        )
    return results


def verify_reimported_fbx(fbx_path: str) -> None:
    common.clear_scene()
    bpy.ops.import_scene.fbx(filepath=os.path.abspath(fbx_path))
    print(f"\n[VERIFY] Re-imported {os.path.basename(fbx_path)}:")
    objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    for o in sorted(objs, key=lambda x: x.name):
        u_loc = tuple(round(v, 4) for v in b2u(*o.location))
        mats = [m.name for m in o.data.materials if m]
        # Compute local Unity vertex extents (note Blender FBX import puts rot_x=+90 deg)
        us_local = [b2u(v.co.x, v.co.y, v.co.z) for v in o.data.vertices]
        xr = (round(min(v[0] for v in us_local), 3), round(max(v[0] for v in us_local), 3))
        yr = (round(min(v[1] for v in us_local), 3), round(max(v[1] for v in us_local), 3))
        zr = (round(min(v[2] for v in us_local), 3), round(max(v[2] for v in us_local), 3))
        print(f"  - {o.name:14s} | pivot_unity={u_loc} | local_x={xr} local_y={yr} local_z={zr} | mats={mats}")
    bad_shells, open_edges = _verify_normals_outward(objs)
    print(f"  -> normals check: bad_shells={bad_shells}, open_edges={open_edges}")


def main(argv: Sequence[str]) -> int:
    parser = argparse.ArgumentParser(description="Build & export all 16 POI-V6 doors and LookDev sheet.")
    parser.add_argument("--all", action="store_true", help="Export all 16 FBX assets.")
    parser.add_argument("--only", type=str, default=None, help="Filter export by asset substring.")
    parser.add_argument("--out-dir", type=str, default=DEFAULT_OUT_DIR)
    parser.add_argument("--render-sheet", action="store_true", help="Render 4x4 LookDev contact sheet PNG.")
    parser.add_argument("--sheet-path", type=str, default=DEFAULT_SHEET_PATH)
    parser.add_argument("--engine", type=str, default="BLENDER_EEVEE", choices=("BLENDER_EEVEE", "CYCLES"))
    parser.add_argument("--verify-pivots", action="store_true", help="Re-import sample FBXs and verify pivots & normals.")
    args = parser.parse_args(argv)

    if args.all or args.only:
        res = build_and_export_all(args.out_dir, only_filter=args.only)
        print(f"\n[DONE] Exported {len(res)} FBX asset(s) to {os.path.abspath(args.out_dir)}")

    if args.verify_pivots or args.all:
        for sample in (
            "POI_V6_Door_ClinicDoubleSwing_1Cell.fbx",
            "POI_V6_Door_ClinicDoubleSwing_2Cell.fbx",
            "POI_V6_Door_ClinicSingle_1Cell.fbx",
            "POI_V6_Door_BunkerBlast_1Cell.fbx",
            "POI_V6_Door_AutoSlideGlass_2Cell.fbx",
            "POI_V6_Door_TentVestibule_1Cell.fbx",
        ):
            sp = os.path.join(args.out_dir, sample)
            if os.path.isfile(sp):
                verify_reimported_fbx(sp)

    if args.render_sheet:
        render_contact_sheet(args.sheet_path, engine=args.engine)

    return 0


if __name__ == "__main__":
    if "--" in sys.argv:
        cli_args = sys.argv[sys.argv.index("--") + 1:]
    else:
        cli_args = []
    raise SystemExit(main(cli_args))
