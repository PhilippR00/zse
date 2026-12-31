"""
ZSE POI V6 Sector 04 Builder — Map04_Klinik (10 POIs + 5 Hero Props)
====================================================================
Single-owner Blender 5.0 script generating all 15 unique FBX assets under:
  Assets/_Project/Art/Models/Environment/POI_V6/S04/

Buildings (10 bespoke architectural silhouettes, ONLY Mat_POI_S04_* materials):
  1. POI_V6_S04_klinik_hauptbau.fbx      (34x20m, 3G fh=4.0m)
  2. POI_V6_S04_klinik_nordfluegel.fbx   (30x18m, 3G fh=4.0m + glazed Skybridge)
  3. POI_V6_S04_pathologie_labor.fbx     (20x16m, 2G fh=4.0m)
  4. POI_V6_S04_gewerbe_medtech.fbx      (26x18m, 2G fh=4.2m)
  5. POI_V6_S04_klinik_apotheke.fbx      (16x12m, 2G fh=3.8m)
  6. POI_V6_S04_rettungswache.fbx        (20x14m, 1G fh=5.2m)
  7. POI_V6_S04_sanitaetshaus.fbx        (16x12m, 2G fh=3.8m)
  8. POI_V6_S04_energiezentrale.fbx      (20x14m, 1G fh=5.6m + 18m twin stacks)
  9. POI_V6_S04_spedition_nord.fbx       (24x16m, 1G fh=5.6m)
 10. POI_V6_S04_verwaltung_ost.fbx       (20x14m, 2G fh=3.8m)

Hero Interior Props (5 bespoke multi-material props, ONLY Mat_POI_S04_*):
 11. POI_V6_Prop_S04_CtScannerGantry.fbx
 12. POI_V6_Prop_S04_OrLampAndTable.fbx
 13. POI_V6_Prop_S04_NursingStationCounter.fbx
 14. POI_V6_Prop_S04_MorgueCoolingWall.fbx
 15. POI_V6_Prop_S04_BoilerTurbineSkid.fbx

CLI:
  blender --background --python Tools/Blender/build_poi_v6_sector04.py
"""

from __future__ import annotations

import math
import os
import sys
from typing import Optional

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import bmesh
import bpy
from mathutils import Matrix, Vector

from poi_v6_common import (
    PoiV6Builder,
    _MeshBucket,
    _eval_vc_linear,
    _face_dir_basis,
    _face_dir_yaw,
    _unity_rot_to_blender,
    b2u,
    clear_scene,
    export_poi_v6_fbx,
    sign_atlas_uv_rect,
    u2b,
)

REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
BLD_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Data", "Maps", "sector_04_klinik", "buildings")
OUT_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "POI_V6", "S04")

# Canonical S04 Sign Atlas material (2x4 grid, slot 0 = top-left, exact 1:1 with poi_v6_baker.py):
#   0: ST. ELISABETH   (KLINIKUM HAUPTBAU)  | 1: NOTAUFNAHME     (ZUFAHRT RTW)
#   2: RETTUNGSWACHE   (RTW-DEPOT 04)       | 3: KLINIK-APOTHEKE (ZENTRALLAGER)
#   4: MEDTECH         (LOGISTIK OST)       | 5: PATHOLOGIE      (ISOLATIONS-LABOR)
#   6: SANITAETSHAUS   (PRAXIS-PAVILLON)    | 7: VERWALTUNG      (PARKEINF. OST)
M_SIGN = "Mat_POI_S04_SignAtlas"

# S04 Dedicated PBR Material Palette (11 baked sets + approved tints + utilities)
M_ALU = "Mat_POI_S04_AlucobondFacade"
M_ALU_LIGHT = "Mat_POI_S04_AlucobondFacade_Light"
M_ALU_BLUE = "Mat_POI_S04_AlucobondFacade_Blue"
M_ALU_DARK = "Mat_POI_S04_AlucobondFacade_Dark"
M_WASH = "Mat_POI_S04_BrutalistWashConcrete"
M_WASH_DARK = "Mat_POI_S04_BrutalistWashConcrete_Dark"
M_WASH_LIGHT = "Mat_POI_S04_BrutalistWashConcrete_Light"
M_TRAP = "Mat_POI_S04_MedTechTrapezoid"
M_TRAP_DARK = "Mat_POI_S04_MedTechTrapezoid_Dark"
M_TRAP_SLATE = "Mat_POI_S04_MedTechTrapezoid_Slate"
M_LINO = "Mat_POI_S04_ClinicLinoleumFloor"
M_LINO_LIGHT = "Mat_POI_S04_ClinicLinoleumFloor_Light"
M_LINO_WARM = "Mat_POI_S04_ClinicLinoleumFloor_Warm"
M_LINO_SLATE = "Mat_POI_S04_ClinicLinoleumFloor_Slate"
M_LINO_BLUE = "Mat_POI_S04_ClinicLinoleumFloor_Blue"
M_STERILE = "Mat_POI_S04_SterileWallPanels"
M_STERILE_WARM = "Mat_POI_S04_SterileWallPanels_Warm"
M_STERILE_CREAM = "Mat_POI_S04_SterileWallPanels_Cream"
M_OR_TILE = "Mat_POI_S04_OrStainlessTile"
M_OR_TILE_LIGHT = "Mat_POI_S04_OrStainlessTile_Light"
M_EMS_RED = "Mat_POI_S04_EmsRedPanel"
M_ROOF = "Mat_POI_S04_HospitalRoofMembrane"
M_ROOF_DARK = "Mat_POI_S04_HospitalRoofMembrane_Dark"
M_WOOD_PAV = "Mat_POI_S04_WarmWoodPavilion"
M_WOOD_PAV_LIGHT = "Mat_POI_S04_WarmWoodPavilion_Light"
M_LOG_CONC = "Mat_POI_S04_LogisticsConcrete"
M_LOG_CONC_DARK = "Mat_POI_S04_LogisticsConcrete_Dark"
M_CEIL = "Mat_POI_S04_ClinicCeiling"

M_METAL_DARK = "Mat_POI_S04_MetalDark"
M_METAL_ZINC = "Mat_POI_S04_MetalZinc"
M_STEEL_TRUSS = "Mat_POI_S04_SteelTruss"
M_FRAME_ANO = "Mat_POI_S04_FrameAnodized"
M_FRAME_WHITE = "Mat_POI_S04_FrameWhite"
M_FRAME_WOOD = "Mat_POI_S04_FrameWood"
M_PLINTH = "Mat_POI_S04_Plinth"
M_WOOD_TRIM = "Mat_POI_S04_WoodTrim"
M_ACC_RED = "Mat_POI_S04_AccentRed"
M_ACC_YELLOW = "Mat_POI_S04_AccentYellow"
M_ACC_GREEN = "Mat_POI_S04_AccentGreen"
M_ACC_BLUE = "Mat_POI_S04_AccentBlue"
M_GLASS = "Mat_POI_S04_Glass_Clear"
M_GLASS_TINT = "Mat_POI_S04_Glass_Tinted"
M_GLASS_FROST = "Mat_POI_S04_Glass_Frosted"
M_EMIT_WARM = "Mat_POI_S04_Emissive_Warm"
M_EMIT_COOL = "Mat_POI_S04_Emissive_Cool"
M_EMIT_RED = "Mat_POI_S04_Emissive_RedCross"
M_EMIT_AMBER = "Mat_POI_S04_Emissive_Amber"
M_EMIT_CYAN = "Mat_POI_S04_Emissive_Cyan"


def _make_builder(json_file: str) -> PoiV6Builder:
    clear_scene()
    return PoiV6Builder(os.path.join(BLD_DIR, json_file), "S04")


def _sign(
    b: PoiV6Builder,
    cx: float,
    cy: float,
    cz: float,
    width: float,
    height: float,
    depth: float,
    face_dir: str,
    slot_idx: int,
    frame_mat: Optional[str] = None,
    back_mat: str = M_METAL_DARK,
) -> None:
    """Manifold S04 signage plaque using verified poi_v6_common.add_sign_plaque_unity."""
    b.add_sign_plaque_unity(
        cx, cy, cz, width, height, depth,
        face_dir=face_dir,
        mat_name=M_SIGN,
        uv_rect=sign_atlas_uv_rect(slot_idx),
        frame_mat=frame_mat,
        back_mat=back_mat,
    )


def _sign_in_bucket(
    b: PoiV6Builder,
    bucket: str,
    cx: float,
    cy: float,
    cz: float,
    width: float,
    height: float,
    depth: float,
    face_dir: str,
    slot_idx: int,
    frame_mat: Optional[str] = None,
    back_mat: str = M_METAL_DARK,
) -> None:
    """Manifold S04 signage plaque routed into a dedicated submesh bucket (keeps ground OBB clean)."""
    right, up, out_n = _face_dir_basis(face_dir)
    yaw = _face_dir_yaw(face_dir)
    b_mat = back_mat or frame_mat or M_METAL_DARK

    back_c = Vector((cx, cy, cz)) - out_n * (depth * 0.5)
    b.add_box_unity(
        bucket, back_c.x, back_c.y, back_c.z,
        width, height, depth, b_mat, rot_y_deg=yaw, bevel=0.008, vc_mode="detail",
    )

    if frame_mat:
        ft = 0.045
        fd = depth + 0.025
        fc = Vector((cx, cy, cz)) - out_n * (depth * 0.45)
        for sgn in (-1.0, 1.0):
            hp = fc + up * (sgn * (height * 0.5 + ft * 0.35))
            b.add_box_unity(bucket, hp.x, hp.y, hp.z, width + ft * 1.4, ft, fd, frame_mat, rot_y_deg=yaw, vc_mode="trim")
            vp = fc + right * (sgn * (width * 0.5 + ft * 0.35))
            b.add_box_unity(bucket, vp.x, vp.y, vp.z, ft, height + ft * 1.4, fd, frame_mat, rot_y_deg=yaw, vc_mode="trim")

    slab_d = 0.028
    c_front = Vector((cx, cy, cz)) + out_n * (slab_d + 0.004)
    c_back = Vector((cx, cy, cz)) + out_n * 0.004
    hw, hh = width * 0.5, height * 0.5
    u0, v0, u1, v1 = sign_atlas_uv_rect(slot_idx)

    bkt = b._bucket(bucket)
    m_sign = bkt.mat_index(M_SIGN)
    m_back = bkt.mat_index(b_mat)

    f_pts = [
        c_front - right * hw - up * hh,
        c_front + right * hw - up * hh,
        c_front + right * hw + up * hh,
        c_front - right * hw + up * hh,
    ]
    b_pts = [
        c_back - right * hw - up * hh,
        c_back + right * hw - up * hh,
        c_back + right * hw + up * hh,
        c_back - right * hw + up * hh,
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
    _make_oriented_face([vf[0], vf[1], vf[2], vf[3]], m_sign, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], sign_vc)
    for side_verts in (
        [vb[0], vb[3], vb[2], vb[1]],
        [vb[0], vf[0], vf[3], vb[3]],
        [vb[1], vb[2], vf[2], vf[1]],
        [vb[0], vb[1], vf[1], vf[0]],
        [vb[3], vf[3], vf[2], vb[2]],
    ):
        _make_oriented_face(side_verts, m_back, None, back_vc)


def _hazard_band(
    b: PoiV6Builder,
    cx: float,
    cy: float,
    cz: float,
    length: float,
    height: float,
    thick: float,
    axis: str = "X",
    stripes: int = 8,
    skip_ranges: Optional[list[tuple[float, float]]] = None,
) -> None:
    n = max(2, int(stripes))
    seg = length / float(n)
    for i in range(n):
        off = -length * 0.5 + (i + 0.5) * seg
        pos_axis = (cx if axis.upper() == "X" else cz) + off
        if skip_ranges and any(r0 <= pos_axis + seg * 0.5 and pos_axis - seg * 0.5 <= r1 for r0, r1 in skip_ranges):
            continue
        mat_s = M_ACC_YELLOW if i % 2 == 0 else M_METAL_DARK
        if axis.upper() == "X":
            b.add_box_unity("V6_Detail_NoCol", cx + off, cy, cz, seg - 0.01, height, thick, mat_s)
        else:
            b.add_box_unity("V6_Detail_NoCol", cx, cy, cz + off, thick, height, seg - 0.01, mat_s)


def _louver_bank(
    b: PoiV6Builder,
    cx: float,
    cy: float,
    cz: float,
    width: float,
    height: float,
    face_dir: str,
    slats: int = 6,
) -> None:
    yaw = _face_dir_yaw(face_dir)
    _, _, out_n = _face_dir_basis(face_dir)
    b.add_box_unity("V6_Detail_NoCol", cx, cy, cz, width, height, 0.14, M_METAL_DARK, rot_y_deg=yaw, bevel=0.015)
    for i in range(slats):
        t = (i + 0.5) / float(slats) - 0.5
        sp = Vector((cx, cy + t * (height - 0.22), cz)) + out_n * 0.07
        b.add_box_unity("V6_Detail_NoCol", sp.x, sp.y, sp.z, width - 0.16, 0.08, 0.10, M_METAL_ZINC, rot_y_deg=yaw, rot_x_deg=-24.0)


def _solar_array(b: PoiV6Builder, cx: float, cz: float, base_y: float, rows: int = 2, cols: int = 4) -> None:
    """South-tilted hospital rooftop photovoltaic solar panel racks."""
    pw, pd = 1.65, 1.05
    gap_x, gap_z = 0.25, 1.55
    for r in range(rows):
        rz = cz + (r - (rows - 1) * 0.5) * gap_z
        for c in range(cols):
            rx = cx + (c - (cols - 1) * 0.5) * (pw + gap_x)
            b.add_box_unity("V6_Detail_NoCol", rx, base_y + 0.30, rz + 0.26, 0.08, 0.60, 0.08, M_METAL_ZINC)
            b.add_box_unity("V6_Detail_NoCol", rx, base_y + 0.16, rz - 0.26, 0.08, 0.32, 0.08, M_METAL_ZINC)
            b.add_box_unity("V6_Detail_NoCol", rx, base_y + 0.48, rz, pw, 0.05, pd, M_METAL_DARK, rot_x_deg=-22.0, bevel=0.008)
            b.add_box_unity("V6_Glass_Col", rx, base_y + 0.51, rz, pw - 0.08, 0.02, pd - 0.08, M_GLASS_TINT, rot_x_deg=-22.0)


def _dock_bumpers(b: PoiV6Builder, cx: float, cz: float, width: float, face_dir: str) -> None:
    """Heavy rubber truck-dock bumpers + yellow safety wheel-guide bollards flanking a loading bay."""
    right, _, out_n = _face_dir_basis(face_dir)
    yaw = _face_dir_yaw(face_dir)
    for sgn in (-1.0, 1.0):
        bp = Vector((cx, 0.62, cz)) + right * (sgn * (width * 0.5 + 0.16)) + out_n * 0.14
        b.add_box_unity("V6_Detail_NoCol", bp.x, bp.y, bp.z, 0.26, 0.66, 0.24, M_METAL_DARK, rot_y_deg=yaw, bevel=0.02)
        bol = Vector((cx, 0.48, cz)) + right * (sgn * (width * 0.5 + 0.42)) + out_n * 0.44
        b.add_cyl_unity("V6_Detail_NoCol", bol.x, bol.y, bol.z, 0.09, 0.96, M_ACC_YELLOW, segs=10)
        b.add_cyl_unity("V6_Detail_NoCol", bol.x, 0.84, bol.z, 0.095, 0.14, M_METAL_DARK, segs=10)


def _green_cross_3d(b: PoiV6Builder, cx: float, cy: float, cz: float, size: float, depth: float, face_dir: str) -> None:
    """German Apotheke illuminated green pharmacy cross protruding on bracket."""
    yaw = _face_dir_yaw(face_dir)
    _, _, out_n = _face_dir_basis(face_dir)
    arm = size * 0.34
    bc = Vector((cx, cy, cz)) - out_n * (depth * 0.62)
    b.add_box_unity("V6_Detail_NoCol", bc.x, bc.y, bc.z, size * 1.24, size * 1.24, depth * 0.68, M_FRAME_WHITE, rot_y_deg=yaw, bevel=0.02)
    b.add_box_unity("V6_Detail_NoCol", cx, cy, cz, arm, size, depth, M_ACC_GREEN, rot_y_deg=yaw, bevel=0.01)
    b.add_box_unity("V6_Detail_NoCol", cx, cy, cz, size, arm, depth, M_ACC_GREEN, rot_y_deg=yaw, bevel=0.01)
    ec = Vector((cx, cy, cz)) + out_n * (depth * 0.48)
    b.add_box_unity("V6_Detail_NoCol", ec.x, ec.y, ec.z, arm * 0.72, size * 0.78, 0.04, M_EMIT_CYAN, rot_y_deg=yaw)
    b.add_box_unity("V6_Detail_NoCol", ec.x, ec.y, ec.z, size * 0.78, arm * 0.72, 0.04, M_EMIT_CYAN, rot_y_deg=yaw)


# ---------------------------------------------------------------------------
# Lightweight Standalone Prop Mesh Builder (strictly Mat_POI_S04_*)
# ---------------------------------------------------------------------------

class _PropBuilder:
    """Grounded centered prop builder using poi_v6_common buckets & coordinate math."""

    def __init__(self, prefix: str):
        self.prefix = prefix
        self.buckets: dict[str, _MeshBucket] = {}

    def _bucket(self, name: str) -> _MeshBucket:
        b = self.buckets.get(name)
        if b is None:
            b = _MeshBucket(name)
            self.buckets[name] = b
        return b

    def _merge(self, bucket_name: str, src_bm: bmesh.types.BMesh, mat_name: str, uv_scale: float = 0.8) -> None:
        if len(src_bm.faces) == 0:
            src_bm.free()
            return
        bmesh.ops.recalc_face_normals(src_bm, faces=src_bm.faces)
        bkt = self._bucket(bucket_name)
        m_idx = bkt.mat_index(mat_name)
        v_map = {v.index: bkt.bm.verts.new(v.co) for v in src_bm.verts}
        for f in src_bm.faces:
            try:
                nf = bkt.bm.faces.new([v_map[v.index] for v in f.verts])
            except ValueError:
                continue
            nf.material_index = m_idx
            nf.normal_update()
            nb = nf.normal
            nux, nuy, nuz = b2u(nb.x, nb.y, nb.z)
            ax, ay, az = abs(nux), abs(nuy), abs(nuz)
            for l in nf.loops:
                ux, uy, uz = b2u(l.vert.co.x, l.vert.co.y, l.vert.co.z)
                if ay >= ax and ay >= az:
                    l[bkt.uv_layer].uv = (ux * uv_scale, uz * uv_scale)
                elif ax >= ay and ax >= az:
                    l[bkt.uv_layer].uv = (uz * uv_scale, uy * uv_scale)
                else:
                    l[bkt.uv_layer].uv = (ux * uv_scale, uy * uv_scale)
                l[bkt.col_layer] = _eval_vc_linear(ux, uy, uz, nuy, "detail", 0.0, 3.0)
        src_bm.free()

    def box(
        self,
        cx: float, cy: float, cz: float,
        sx: float, sy: float, sz: float,
        mat_name: str,
        bucket: Optional[str] = None,
        rot_x: float = 0.0, rot_y: float = 0.0, rot_z: float = 0.0,
        bevel: float = 0.008,
    ) -> None:
        bkt = bucket or f"{self.prefix}_Body"
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=Vector((sx, sz, sy)), verts=bm.verts)
        if bevel > 1e-4:
            bmesh.ops.bevel(
                bm, geom=list(bm.edges),
                offset=min(bevel, min(sx, sy, sz) * 0.25),
                segments=1, profile=0.5, affect="EDGES", clamp_overlap=True,
            )
        xf = Matrix.Translation(u2b(cx, cy, cz)) @ _unity_rot_to_blender(rot_x, rot_y, rot_z).to_4x4()
        bmesh.ops.transform(bm, matrix=xf, verts=bm.verts)
        self._merge(bkt, bm, mat_name)

    def cyl(
        self,
        cx: float, cy: float, cz: float,
        radius: float, height: float,
        mat_name: str,
        bucket: Optional[str] = None,
        segs: int = 16,
        rot_x: float = 0.0, rot_y: float = 0.0, rot_z: float = 0.0,
        radius_top: Optional[float] = None,
    ) -> None:
        bkt = bucket or f"{self.prefix}_Body"
        r2 = radius if radius_top is None else max(0.0, radius_top)
        bm = bmesh.new()
        bmesh.ops.create_cone(
            bm, cap_ends=True, cap_tris=False, segments=max(6, segs),
            radius1=max(1e-4, radius), radius2=r2, depth=height,
        )
        xf = Matrix.Translation(u2b(cx, cy, cz)) @ _unity_rot_to_blender(rot_x, rot_y, rot_z).to_4x4()
        bmesh.ops.transform(bm, matrix=xf, verts=bm.verts)
        self._merge(bkt, bm, mat_name)

    def finalize(self):
        return [o for o in (self.buckets[k].to_object() for k in sorted(self.buckets)) if o is not None]


# ---------------------------------------------------------------------------
# 10 Bespoke S04 Building Builders (ONLY Mat_POI_S04_*)
# ---------------------------------------------------------------------------

def build_klinik_hauptbau() -> str:
    b = _make_builder("building_klinik_hauptbau.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_LINO_SLATE if rid in ("storage_alcove", "pharmacy_storage")
            else (M_LINO_LIGHT if rid in ("shock_room", "xray_room", "icu_ward", "isolation_room", "clinic_lab") else M_LINO)
        ),
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CEIL, slab_thick=0.16)

    def int_mat(fi, rid, rt):
        if rid in ("shock_room", "xray_room", "icu_ward", "isolation_room", "clinic_lab"):
            return M_OR_TILE
        return M_STERILE

    def win_style(fi, x, z, dr, kind):
        if kind == "WIN_SHOP":
            return "storefront"
        return "ribbon_clinic"

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_ALU if fi == 0 else M_ALU_LIGHT,
        int_mat_fn=int_mat,
        wt_ext=0.36,
        window_style_fn=win_style,
        frame_mat=M_FRAME_ANO,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_ALU_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.68,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=int_mat,
        wt_int=0.16,
        door_trim_mat=M_FRAME_ANO,
        skirting_mat=M_METAL_ZINC,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_ALU_DARK, parapet_h=0.62, skylights=4, glass_mat=M_GLASS)

    # Architectural vertical brutalist fins framing main wings & horizontal clinical blue accent cornices
    b.add_belt_cornice(3.88, M_ALU_DARK, proj=0.14, height=0.22, floor_idx=0)
    b.add_belt_cornice(7.96, M_ACC_BLUE, proj=0.14, height=0.22, floor_idx=1)
    b.add_belt_cornice(11.96, M_ALU_DARK, proj=0.12, height=0.24, floor_idx=2)
    for fx in (-15.0, -11.0, -7.0, 7.0, 11.0, 15.0):
        b.add_box_unity("V6_Detail_NoCol", fx, 6.0, -10.22, 0.24, 12.0, 0.28, M_WASH_DARK, bevel=0.02, vc_mode="trim")
        b.add_box_unity("V6_Detail_NoCol", fx, 6.0, 10.22, 0.24, 12.0, 0.28, M_WASH_DARK, bevel=0.02, vc_mode="trim")

    # GIANT cantilevered South RTW Emergency Entrance Canopy covering recessed bay x=-7..+7, z=-8 -> projects to z=-13.2!
    b.add_entrance_canopy(
        0.0, -8.0, width=14.0, depth=5.2, y_mount=4.15, face_dir="S",
        deck_mat=M_ALU_LIGHT, trim_mat=M_EMS_RED, steel_mat=M_STEEL_TRUSS, posts=True,
    )
    # Bold EMS red fascia collar wrapping side cheeks + crash bollards on both canopy columns
    for sgn in (-1.0, 1.0):
        b.add_box_unity("V6_Detail_NoCol", sgn * 7.02, 4.18, -10.68, 0.14, 0.42, 5.28, M_EMS_RED, bevel=0.015)
        col_x = sgn * 6.76
        b.add_cyl_unity("V6_Detail_NoCol", col_x, 0.50, -13.02, 0.14, 1.00, M_ACC_YELLOW, segs=12)
        b.add_cyl_unity("V6_Detail_NoCol", col_x, 0.88, -13.02, 0.145, 0.16, M_METAL_DARK, segs=12)
    # Glowing recessed under-canopy emergency lighting panels
    for lx in (-4.2, 0.0, 4.2):
        b.add_box_unity("V6_Detail_NoCol", lx, 3.98, -10.6, 2.2, 0.05, 3.6, M_EMIT_COOL)

    # Rooftop elevator/HVAC penthouse core + twin air-handlers + south-tilted solar PV array!
    b.add_box_unity("V6_HeroSolid_Col", 0.0, 13.65, 3.8, 12.2, 3.20, 6.8, M_WASH, bevel=0.04, vc_mode="ext_wall")
    b.add_box_unity("V6_Detail_NoCol", 0.0, 15.32, 3.8, 12.5, 0.18, 7.1, M_METAL_ZINC, bevel=0.02)
    _louver_bank(b, -3.2, 13.8, 0.34, 3.4, 1.5, "S", slats=5)
    _louver_bank(b, 3.2, 13.8, 0.34, 3.4, 1.5, "S", slats=5)
    b.add_rooftop_hvac(-11.2, 4.0, 12.16, size=(3.2, 1.25, 2.0), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="X")
    b.add_rooftop_hvac(11.2, 4.0, 12.16, size=(3.2, 1.25, 2.0), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="Z")
    _solar_array(b, -11.0, -4.5, 12.16, rows=2, cols=3)
    _solar_array(b, 11.0, -4.5, 12.16, rows=2, cols=3)

    # Prominent signage & glowing 3D Hospital Red Crosses!
    _sign(b, 0.0, 4.78, -13.48, width=7.2, height=1.28, depth=0.14, face_dir="S", slot_idx=1, frame_mat=M_FRAME_WHITE)
    _sign(b, 0.0, 12.92, -8.38, width=8.6, height=1.48, depth=0.16, face_dir="S", slot_idx=0, frame_mat=M_ACC_RED)
    _sign(b, 17.34, 9.65, 0.0, width=6.2, height=1.18, depth=0.14, face_dir="E", slot_idx=0, frame_mat=M_ACC_RED)
    _sign(b, -17.34, 9.65, 0.0, width=6.2, height=1.18, depth=0.14, face_dir="W", slot_idx=0, frame_mat=M_ACC_RED)
    _sign(b, 0.0, 9.65, 10.34, width=6.8, height=1.28, depth=0.14, face_dir="N", slot_idx=0, frame_mat=M_ACC_RED)
    b.add_red_cross_3d(-12.0, 10.10, -10.32, size=1.35, depth=0.18, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(12.0, 10.10, -10.32, size=1.35, depth=0.18, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(0.0, 14.0, 0.25, size=1.40, depth=0.18, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)

    # Interior bumper rails, ceiling raster grid & linear LED corridor strips across all 3 floors
    for fi in (0, 1, 2):
        b.add_interior_trusses_and_trim(fi, wall_trim_mat=M_METAL_ZINC, rail_mat=M_ACC_BLUE, ceiling_grid_mat=M_FRAME_WHITE, guardrail_h=0.92, acoustic_grid=True)
        ly = fi * 4.0 + 3.80
        b.add_box_unity("V6_Detail_NoCol", 0.0, ly, -1.0 if fi == 0 else 1.5, 22.0, 0.05, 0.26, M_EMIT_COOL)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S04_klinik_hauptbau.fbx"))


def build_klinik_nordfluegel() -> str:
    b = _make_builder("building_klinik_nordfluegel.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_OR_TILE_LIGHT if rid in ("operating_room", "operating_room_b", "sterilization", "clinic_lab")
            else (M_LINO_SLATE if rid in ("storage_alcove", "bathroom") else M_LINO_LIGHT)
        ),
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CEIL, slab_thick=0.16)

    def int_mat(fi, rid, rt):
        if rid in ("operating_room", "operating_room_b", "sterilization", "clinic_lab", "bathroom"):
            return M_OR_TILE
        return M_STERILE

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_ALU if fi == 0 else M_ALU_BLUE,
        int_mat_fn=int_mat,
        wt_ext=0.36,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if kind == "WIN_SHOP" else "ribbon_clinic",
        frame_mat=M_FRAME_ANO,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_ALU_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.62,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=int_mat,
        wt_int=0.16,
        door_trim_mat=M_FRAME_ANO,
        skirting_mat=M_METAL_ZINC,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_ALU_BLUE, parapet_h=0.58, skylights=3, glass_mat=M_GLASS)

    # Belt cornices & anodized sun-shading vertical fins on F1/F2
    b.add_belt_cornice(3.88, M_ALU_DARK, proj=0.12, height=0.20, floor_idx=0)
    b.add_belt_cornice(7.96, M_ACC_BLUE, proj=0.12, height=0.20, floor_idx=1)
    for fx in (-12.5, -10.0, -7.5, 7.5, 10.0, 12.5):
        b.add_box_unity("V6_Detail_NoCol", fx, 9.95, -9.24, 0.08, 3.3, 0.30, M_FRAME_ANO, bevel=0.01)

    # Ground-floor portal canopy below the skybridge centered on 2-cell portal (5,1,S)+(6,1,S) -> x=-3.0, z=-7.0
    b.add_entrance_canopy(-3.0, -7.0, width=7.2, depth=2.6, y_mount=3.45, face_dir="S", deck_mat=M_GLASS, trim_mat=M_FRAME_ANO, steel_mat=M_STEEL_TRUSS, posts=True)

    # ------------------------------------------------------------------
    # WALKABLE GLAZED STEEL-ALU SKYBRIDGE (F1 level y=4.000m flush)
    # Spans 44.88m from Nordfluegel recessed south wall (OPEN (5,1,S)+(6,1,S),
    # local z=-7.0, outer skin -7.18, embedded to -7.06) to Hauptbau north wall
    # (OPEN (12,9,N) at local x=-5..-3, local z=-52.0, outer skin -51.82,
    # embedded to -51.94) directly across r_klinik_innenweg (z=-32.0).
    # Centered at sb_cx=-3.0 (World X=263.0, width 4.0m -> X=261.0..265.0)
    # cleanly framed between Hauptbau facade fins (X=261.0 and X=265.0).
    #   - V6_Floor_Skybridge_Col: walkable MeshCollider + NavMesh (top y=4.000)
    #   - V6_HeroSolid_Skybridge_Col: kick rail, DIN guardrails, transoms & east bulkhead
    #   - V6_Ceiling_Skybridge_Col: solid roof/ceiling (NavMesh ignoreFromBuild)
    #   - V6_Detail_Skybridge_NoCol / V6_Glass_Skybridge_NoCol: visuals & floor-to-ceiling glass
    #   - V6_Detail_SkybridgePiers_NoCol: grounded support piers north/south of road
    # ------------------------------------------------------------------
    sb_cx, sb_w = -3.0, 4.0
    sb_z0, sb_z1 = -51.94, -7.06
    sb_len = sb_z1 - sb_z0
    sb_cz = 0.5 * (sb_z0 + sb_z1)
    deck_z0, deck_z1 = -51.82, -7.18
    deck_len = deck_z1 - deck_z0
    deck_cz = 0.5 * (deck_z0 + deck_z1)

    # 1) Walkable floor slab (V6_Floor_Skybridge_Col): top strictly y=4.000m, bottom y=3.76m
    b.add_box_unity("V6_Floor_Skybridge_Col", sb_cx, 3.86, deck_cz, sb_w + 0.36, 0.20, deck_len, M_ALU_DARK, bevel=0.02, vc_mode="trim")
    b.add_box_unity("V6_Floor_Skybridge_Col", sb_cx, 3.98, deck_cz, 3.84, 0.04, deck_len, M_LINO_LIGHT)
    # Seamless threshold tongues bridging both 0.36m exterior wall apertures into F1 slabs
    # (top y=3.996 avoids coplanar Z-fighting with V6_Floor_Col at y=4.000 while keeping NavMesh continuous)
    b.add_box_unity("V6_Floor_Skybridge_Col", -3.0, 3.928, -7.00, 3.70, 0.136, 0.40, M_LINO_LIGHT)
    b.add_box_unity("V6_Floor_Skybridge_Col", -4.0, 3.928, -52.00, 1.70, 0.136, 0.40, M_LINO_LIGHT)

    # 2) Low floor kick rail, visible DIN fall-prevention guardrails & Hauptbau east bulkhead
    #    Clear vertical gaps: 0.40m (4.12..4.52), 0.435m (4.58..5.015), 0.925m (5.085..6.01),
    #    0.92m (6.09..7.01) -> all <= 0.95m (blocks fall-/jump-outs, full-height LOS, 0 ghost/glass colliders).
    for sgn in (-1.0, 1.0):
        # Low floor kick rail / glazing base channel (y=4.00..4.12)
        b.add_box_unity("V6_HeroSolid_Skybridge_Col", sb_cx + sgn * 1.91, 4.06, deck_cz, 0.18, 0.12, deck_len, M_ALU_DARK, bevel=0.01, vc_mode="trim")
        # Interior DIN lower guard rail (y=4.55) & handrail (y=5.05), offset cleanly inside glass pane (+/-1.92)
        b.add_box_unity("V6_HeroSolid_Skybridge_Col", sb_cx + sgn * 1.84, 4.55, deck_cz, 0.07, 0.06, deck_len, M_METAL_ZINC, vc_mode="trim")
        b.add_box_unity("V6_HeroSolid_Skybridge_Col", sb_cx + sgn * 1.83, 5.05, deck_cz, 0.08, 0.07, deck_len, M_METAL_ZINC, vc_mode="trim")
        # Upper horizontal safety transoms at y=6.05 and y=7.05
        b.add_box_unity("V6_HeroSolid_Skybridge_Col", sb_cx + sgn * 1.90, 6.05, deck_cz, 0.12, 0.08, deck_len, M_FRAME_ANO, vc_mode="trim")
        b.add_box_unity("V6_HeroSolid_Skybridge_Col", sb_cx + sgn * 1.90, 7.05, deck_cz, 0.12, 0.08, deck_len, M_FRAME_ANO, vc_mode="trim")
    # Hauptbau south connection bulkhead: west half [-4.85..-3.05] (col 12) stays 100% OPEN (1.80m x 3.00m)!
    # East half [-3.05..-1.00] closes cleanly in front of Hauptbau stairwell wall (col 13).
    b.add_box_unity("V6_HeroSolid_Skybridge_Col", -2.025, 5.61, -51.735, 2.05, 3.22, 0.09, M_STERILE, vc_mode="int_wall")
    b.add_box_unity("V6_HeroSolid_Skybridge_Col", -2.025, 5.61, -51.825, 2.05, 3.22, 0.09, M_ALU_DARK, vc_mode="trim")
    # Vertical portal jamb at x=-2.98 (west face strictly at x=-3.05) + portal lintel (y=7.00..7.22)
    b.add_box_unity("V6_HeroSolid_Skybridge_Col", -2.98, 5.50, -51.78, 0.14, 3.00, 0.22, M_FRAME_ANO, vc_mode="trim")
    b.add_box_unity("V6_HeroSolid_Skybridge_Col", -3.88, 7.11, -51.78, 1.94, 0.22, 0.22, M_FRAME_ANO, vc_mode="trim")

    # 3) Solid ceiling / roof slab (V6_Ceiling_Skybridge_Col: MeshCollider + NavMeshModifier ignoreFromBuild)
    b.add_box_unity("V6_Ceiling_Skybridge_Col", sb_cx, 7.26, sb_cz, sb_w + 0.48, 0.08, sb_len, M_CEIL, vc_mode="detail")
    b.add_box_unity("V6_Ceiling_Skybridge_Col", sb_cx, 7.43, sb_cz, sb_w + 0.48, 0.26, sb_len, M_ALU, bevel=0.02, vc_mode="trim")

    # 4) Visual details (V6_Detail_Skybridge_NoCol)
    # Blue corporate accent fascia bands running full length above & below
    for sgn in (-1.0, 1.0):
        b.add_box_unity("V6_Detail_Skybridge_NoCol", sb_cx + sgn * (sb_w * 0.5 + 0.24), 7.39, sb_cz, 0.08, 0.22, sb_len, M_ACC_BLUE)
        b.add_box_unity("V6_Detail_Skybridge_NoCol", sb_cx + sgn * (sb_w * 0.5 + 0.22), 3.88, sb_cz, 0.08, 0.20, sb_len, M_ACC_BLUE)
    # Continuous floor-to-ceiling panoramic glazing (y=4.10..7.22, z=-51.45..-7.45) + 20-bay Warren steel truss & mullions
    glass_z0, glass_z1 = -51.45, -7.45
    glass_len = glass_z1 - glass_z0
    glass_cz = 0.5 * (glass_z0 + glass_z1)
    n_bays = 20
    bay_l = glass_len / float(n_bays)
    for sgn in (-1.0, 1.0):
        b.add_box_unity("V6_Glass_Skybridge_NoCol", sb_cx + sgn * 1.92, 5.66, glass_cz, 0.05, 3.12, glass_len, M_GLASS_TINT)
        for bi in range(n_bays + 1):
            mz = glass_z0 + bi * bay_l
            b.add_box_unity("V6_Detail_Skybridge_NoCol", sb_cx + sgn * (sb_w * 0.5 + 0.08), 5.61, mz, 0.14, 3.22, 0.14, M_FRAME_ANO)
            if bi < n_bays:
                nz = mz + bay_l
                p_lo = (sb_cx + sgn * (sb_w * 0.5 + 0.14), 4.00, mz if bi % 2 == 0 else nz)
                p_hi = (sb_cx + sgn * (sb_w * 0.5 + 0.14), 7.22, nz if bi % 2 == 0 else mz)
                b.add_beam_between_unity("V6_Detail_Skybridge_NoCol", p_lo, p_hi, 0.10, 0.10, M_STEEL_TRUSS)
        # Slender vertical guardrail stanchions every 2 bays anchoring kick rail (4.12), guard rail (4.55) & handrail (5.05)
        for bi in range(0, n_bays + 1, 2):
            bz = glass_z0 + bi * bay_l
            b.add_box_unity("V6_Detail_Skybridge_NoCol", sb_cx + sgn * 1.84, 4.58, bz, 0.04, 0.96, 0.04, M_FRAME_ANO)
    # Continuous interior ceiling LED light ribbon inside Skybridge
    b.add_box_unity("V6_Detail_Skybridge_NoCol", sb_cx, 7.18, sb_cz, 0.28, 0.05, 43.0, M_EMIT_COOL)
    # Open outer facade connection collars (frame ONLY: top, bottom below y=4.00, west & east cheeks)
    collar_w = sb_w + 0.64
    for col_z0, col_z1 in ((-7.45, -7.06), (-51.94, -51.45)):
        col_cz = 0.5 * (col_z0 + col_z1)
        col_sz = col_z1 - col_z0
        b.add_box_unity("V6_Detail_Skybridge_NoCol", sb_cx, 3.83, col_cz, collar_w, 0.18, col_sz, M_FRAME_ANO, bevel=0.02, vc_mode="trim")
        b.add_box_unity("V6_Detail_Skybridge_NoCol", sb_cx, 7.55, col_cz, collar_w, 0.18, col_sz, M_FRAME_ANO, bevel=0.02, vc_mode="trim")
        for sgn in (-1.0, 1.0):
            b.add_box_unity("V6_Detail_Skybridge_NoCol", sb_cx + sgn * (sb_w * 0.5 + 0.18), 5.69, col_cz, 0.18, 3.90, col_sz, M_FRAME_ANO, bevel=0.02, vc_mode="trim")
    # Twin side ST. ELISABETH bridge signs centered above r_klinik_innenweg (z=-32.0) in Skybridge bucket
    _sign_in_bucket(b, "V6_Detail_Skybridge_NoCol", sb_cx - (sb_w * 0.5 + 0.34), 7.62, -32.0, width=5.2, height=0.92, depth=0.12, face_dir="W", slot_idx=0, frame_mat=M_ACC_BLUE)
    _sign_in_bucket(b, "V6_Detail_Skybridge_NoCol", sb_cx + (sb_w * 0.5 + 0.34), 7.62, -32.0, width=5.2, height=0.92, depth=0.12, face_dir="E", slot_idx=0, frame_mat=M_ACC_BLUE)

    # 5) Two grounded steel-concrete support pier pairs straddling r_klinik_innenweg (road z=-34.6..-29.4)
    for pz in (-21.0, -41.0):
        b.add_box_unity("V6_Detail_SkybridgePiers_NoCol", sb_cx, 3.69, pz, sb_w + 0.30, 0.18, 0.36, M_STEEL_TRUSS, bevel=0.015)
        for sgn in (-1.0, 1.0):
            px = sb_cx + sgn * 1.80
            b.add_box_unity("V6_Detail_SkybridgePiers_NoCol", px, -0.42, pz, 0.78, 1.56, 0.78, M_PLINTH, bevel=0.02)
            b.add_cyl_unity("V6_Detail_SkybridgePiers_NoCol", px, 0.70, pz, 0.26, 0.68, M_ACC_YELLOW, segs=12)
            b.add_cyl_unity("V6_Detail_SkybridgePiers_NoCol", px, 1.01, pz, 0.275, 0.10, M_METAL_DARK, segs=12)
            b.add_cyl_unity("V6_Detail_SkybridgePiers_NoCol", px, 2.03, pz, 0.22, 3.34, M_WASH_DARK, segs=12)
            b.add_beam_between_unity("V6_Detail_SkybridgePiers_NoCol", (px, 2.55, pz), (px, 3.78, pz + 2.8), 0.14, 0.16, M_STEEL_TRUSS)
            b.add_beam_between_unity("V6_Detail_SkybridgePiers_NoCol", (px, 2.55, pz), (px, 3.78, pz - 2.8), 0.14, 0.16, M_STEEL_TRUSS)

    # Rooftop OP-Technik HEPA Penthouse + stainless exhaust ducts
    b.add_box_unity("V6_HeroSolid_Col", 0.0, 13.55, 2.8, 10.6, 3.0, 6.2, M_ALU_LIGHT, bevel=0.04, vc_mode="ext_wall")
    b.add_box_unity("V6_Detail_NoCol", 0.0, 15.12, 2.8, 10.9, 0.16, 6.5, M_METAL_ZINC, bevel=0.02)
    b.add_rooftop_hvac(-9.5, 3.0, 12.16, size=(3.0, 1.2, 1.8), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="X")
    b.add_rooftop_hvac(9.5, 3.0, 12.16, size=(3.0, 1.2, 1.8), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="Z")
    for sx_e in (-3.2, 0.0, 3.2):
        b.add_chimney_stack(sx_e, 5.2, 15.16, height=2.4, radius=0.22, mat_name=M_METAL_ZINC, cap_mat=M_METAL_DARK)

    # Signs & 3D Red Cross
    _sign(b, 0.0, 9.65, 9.34, width=6.4, height=1.22, depth=0.14, face_dir="N", slot_idx=0, frame_mat=M_ACC_BLUE)
    _sign(b, -15.34, 9.65, 0.0, width=5.6, height=1.08, depth=0.14, face_dir="W", slot_idx=0, frame_mat=M_ACC_BLUE)
    b.add_red_cross_3d(-10.0, 10.10, -9.32, size=1.35, depth=0.18, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)

    for fi in (0, 1, 2):
        b.add_interior_trusses_and_trim(fi, wall_trim_mat=M_METAL_ZINC, rail_mat=M_ACC_BLUE, ceiling_grid_mat=M_FRAME_WHITE, guardrail_h=0.92, acoustic_grid=True)
        ly = fi * 4.0 + 3.80
        b.add_box_unity("V6_Detail_NoCol", 0.0, ly, 1.5, 18.0, 0.05, 0.26, M_EMIT_COOL)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S04_klinik_nordfluegel.fbx"))


def build_pathologie_labor() -> str:
    b = _make_builder("building_pathologie_labor.json")
    b.build_plinth(M_WASH_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_OR_TILE_LIGHT if rid in ("autopsy_room", "morgue_cold", "research_lab", "clinic_lab", "isolation_room")
            else M_LINO_SLATE
        ),
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CEIL, slab_thick=0.16)

    def int_mat(fi, rid, rt):
        if rid in ("autopsy_room", "morgue_cold", "locker_washroom", "research_lab", "clinic_lab", "isolation_room"):
            return M_OR_TILE
        return M_STERILE

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_WASH if fi == 0 else M_WASH_DARK,
        int_mat_fn=int_mat,
        wt_ext=0.38,
        window_style_fn=lambda fi, x, z, dr, kind: "bunker_slit" if fi == 0 else "clerestory_gym",
        frame_mat=M_METAL_DARK,
        sill_mat=M_WASH_DARK,
        lintel_mat=M_WASH_DARK,
        glass_mat=M_GLASS_FROST,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.65,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(
        int_mat_fn=int_mat,
        wt_int=0.18,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_METAL_ZINC,
    )
    b.build_roof("flat", M_ROOF_DARK, trim_mat=M_METAL_DARK, gable_mat=M_WASH_DARK, parapet_h=0.60, skylights=2, glass_mat=M_GLASS_FROST)

    # Brutalist vertical concrete ribs around exterior facades
    for fx in (-8.0, -4.0, 0.0, 4.0, 8.0):
        b.add_box_unity("V6_Detail_NoCol", fx, 4.0, -8.24, 0.42, 8.0, 0.34, M_WASH_DARK, bevel=0.03, vc_mode="trim")
    for fx in (-2.0, 2.0, 6.0):
        b.add_box_unity("V6_Detail_NoCol", fx, 4.0, 8.24, 0.42, 8.0, 0.34, M_WASH_DARK, bevel=0.03, vc_mode="trim")
    b.add_belt_cornice(4.02, M_WASH_DARK, proj=0.12, height=0.22, floor_idx=0)

    # Decontamination Airlock Canopy protruding West into NW cutout recess covering D_EXT (3,6,W) -> x=-4.0, z=5.0
    b.add_entrance_canopy(-4.0, 5.0, width=3.6, depth=2.8, y_mount=3.35, face_dir="W", deck_mat=M_METAL_DARK, trim_mat=M_ACC_YELLOW, steel_mat=M_STEEL_TRUSS, posts=True)
    _hazard_band(b, -4.22, 0.24, 5.0, 3.6, 0.28, 0.06, axis="Z", stripes=6, skip_ranges=[(4.10, 5.90)])
    _hazard_band(b, 3.0, 0.24, 8.24, 10.0, 0.28, 0.06, axis="X", stripes=10, skip_ranges=[(4.10, 5.90)])
    b.add_cyl_unity("V6_Detail_NoCol", -6.82, 3.74, 3.55, 0.10, 0.22, M_EMIT_AMBER, segs=10)
    b.add_cyl_unity("V6_Detail_NoCol", -6.82, 3.74, 6.45, 0.10, 0.22, M_EMIT_AMBER, segs=10)

    # BSL rooftop HEPA bio-filtration stack & exhaust scrubbers
    b.add_rooftop_hvac(-2.5, -2.0, 8.16, size=(3.6, 1.35, 2.2), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="X")
    b.add_chimney_stack(3.5, -3.5, 8.16, height=4.4, radius=0.40, mat_name=M_METAL_ZINC, cap_mat=M_METAL_DARK, bands_mat=M_ACC_YELLOW)
    b.add_chimney_stack(5.2, -3.5, 8.16, height=3.8, radius=0.34, mat_name=M_METAL_ZINC, cap_mat=M_METAL_DARK, bands_mat=M_ACC_YELLOW)
    b.add_industrial_pipes([(-0.5, 8.6, -2.0), (3.5, 8.6, -2.0), (3.5, 8.6, -3.5)], radius=0.18, mat_name=M_METAL_ZINC, flange_mat=M_METAL_DARK)

    # PATHOLOGIE Sign (Slot 5, yellow/black) on North, NW Airlock West, and South
    _sign(b, 2.0, 4.90, 8.38, width=5.6, height=1.10, depth=0.14, face_dir="N", slot_idx=5, frame_mat=M_METAL_DARK)
    _sign(b, -7.06, 3.85, 5.0, width=3.4, height=0.72, depth=0.12, face_dir="W", slot_idx=5, frame_mat=M_METAL_DARK)
    _sign(b, -2.0, 4.90, -8.38, width=5.2, height=1.02, depth=0.14, face_dir="S", slot_idx=5, frame_mat=M_METAL_DARK)

    for fi in (0, 1):
        b.add_interior_trusses_and_trim(fi, wall_trim_mat=M_METAL_ZINC, rail_mat=M_ACC_YELLOW, ceiling_grid_mat=M_FRAME_WHITE, guardrail_h=0.92, acoustic_grid=True)
        b.add_box_unity("V6_Detail_NoCol", -2.0, fi * 4.0 + 3.80, -2.0, 9.0, 0.05, 0.22, M_EMIT_COOL)
    b.add_downspouts(M_METAL_DARK)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S04_pathologie_labor.fbx"))


def build_gewerbe_medtech() -> str:
    b = _make_builder("building_gewerbe_medtech.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_LINO if rid in ("reception", "workshop_office", "office_archive") else M_LOG_CONC
        ),
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CEIL if rid in ("reception", "workshop_office", "office_archive") else M_WASH_LIGHT, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_TRAP_DARK if fi == 0 else M_TRAP,
        int_mat_fn=lambda fi, rid, rt: M_STERILE if rid in ("reception", "workshop_office", "office_archive") else M_WASH_LIGHT,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "clerestory_gym" if fi == 1 else "industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.60,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_STERILE if rid in ("reception", "workshop_office", "office_archive") else M_WASH_LIGHT,
        wt_int=0.16,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_ACC_YELLOW,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_TRAP, parapet_h=0.55, skylights=4, glass_mat=M_GLASS)

    # Corporate MedTech cyan/blue fascia stripe wrapping upper parapet & belt cornice
    b.add_belt_cornice(4.18, M_ACC_BLUE, proj=0.10, height=0.20, floor_idx=0)
    b.add_box_unity("V6_Detail_NoCol", -13.24, 8.58, 2.0, 0.08, 0.24, 14.0, M_ACC_BLUE)
    b.add_box_unity("V6_Detail_NoCol", 2.0, 8.58, -9.24, 22.0, 0.24, 0.08, M_ACC_BLUE)

    # 4 Truck Loading Dock Sectional Doors (raised clear on D_EXT openings!)
    # West dock 1 centered on 2-cell portal (0,4,W)+(0,5,W) -> x=-13.0, z=1.0, raised clear!
    b.add_sectional_door(-13.20, 0.0, 1.0, width=3.8, height=3.65, face_dir="W", panel_mat=M_TRAP_SLATE, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.78, slats=7)
    _dock_bumpers(b, -13.20, 1.0, 3.8, "W")
    # West dock 2 (blind truck bay z=-2.8, clear of 2-cell portal frame at z=-0.82) closed double-sided flush to y=0.0
    b.add_sectional_door(-13.20, 0.0, -2.8, width=3.0, height=3.65, face_dir="W", panel_mat=M_METAL_ZINC, frame_mat=M_ACC_YELLOW, glass_mat=None, open_fraction=0.0, slats=7, double_sided=True, wall_thick=0.34)
    _dock_bumpers(b, -13.20, -2.8, 3.0, "W")
    # West dock 3 (closed blind truck bay z=6.2; WIN removed in JSON, double-sided flush to y=0.0!)
    b.add_sectional_door(-13.20, 0.0, 6.2, width=3.2, height=3.65, face_dir="W", panel_mat=M_TRAP_SLATE, frame_mat=M_ACC_YELLOW, glass_mat=None, open_fraction=0.0, slats=7, double_sided=True, wall_thick=0.34)
    _dock_bumpers(b, -13.20, 6.2, 3.2, "W")
    # South dock 4 (D_EXT 1,2,S -> x=-10.0, z=-5.0 inside SW cutout) raised clear!
    b.add_sectional_door(-10.0, 0.0, -5.20, width=3.0, height=3.55, face_dir="S", panel_mat=M_TRAP_SLATE, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.78, slats=7)
    _dock_bumpers(b, -10.0, -5.20, 3.0, "S")
    # NE ramp door (D_EXT 11,6,N -> x=10.0, z=5.0)
    b.add_sectional_door(10.0, 0.0, 5.20, width=3.0, height=3.55, face_dir="N", panel_mat=M_TRAP_SLATE, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.78, slats=7)

    # Continuous cantilevered loading canopy over West truck dock!
    b.add_entrance_canopy(-13.0, 2.0, width=13.2, depth=2.9, y_mount=4.15, face_dir="W", deck_mat=M_TRAP_DARK, trim_mat=M_ACC_BLUE, steel_mat=M_STEEL_TRUSS, posts=False)
    for lz in (-2.8, 1.0, 6.2):
        b.add_box_unity("V6_Detail_NoCol", -14.5, 4.00, lz, 1.8, 0.05, 1.8, M_EMIT_COOL)

    # Interior wall-to-wall parallel-chord Warren steel trusses inside F1 mezzanine_parts (x=-9..+3), flush at ceiling y=8.24
    b.add_steel_truss_roof(-3.0, -2.0, span_x=12.0, span_z=12.8, y_eave=7.62, rise=0.62, count=5, mat_name=M_STEEL_TRUSS, axis="X", chord_w=0.14, flat_top=True, y_top=8.24)
    # Rooftop HVAC cluster
    b.add_rooftop_hvac(5.5, -3.0, 8.56, size=(3.0, 1.2, 1.8), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="X")
    b.add_rooftop_hvac(-5.0, 3.5, 8.56, size=(2.6, 1.1, 1.6), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="Z")

    # MEDTECH Sign (Slot 4)
    _sign(b, -16.18, 4.72, 2.0, width=6.4, height=1.24, depth=0.14, face_dir="W", slot_idx=4, frame_mat=M_METAL_DARK)
    _sign(b, 2.0, 5.95, -9.36, width=5.6, height=1.10, depth=0.12, face_dir="S", slot_idx=4, frame_mat=M_METAL_DARK)
    _sign(b, 13.34, 5.95, -1.0, width=5.0, height=1.00, depth=0.12, face_dir="E", slot_idx=4, frame_mat=M_METAL_DARK)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S04_gewerbe_medtech.fbx"))


def build_klinik_apotheke() -> str:
    b = _make_builder("building_klinik_apotheke.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_OR_TILE_LIGHT if rid in ("apothecary_lab", "apothecary_vault") else M_LINO_LIGHT,
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CEIL, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_ALU if fi == 0 else M_ALU_LIGHT,
        int_mat_fn=lambda fi, rid, rt: M_OR_TILE if rid in ("apothecary_lab", "apothecary_vault") else M_STERILE,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if kind == "WIN_SHOP" else "ribbon_clinic",
        frame_mat=M_FRAME_ANO,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_ALU_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.52,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_OR_TILE if rid in ("apothecary_lab", "apothecary_vault") else M_STERILE,
        wt_int=0.16,
        door_trim_mat=M_FRAME_ANO,
        skirting_mat=M_METAL_ZINC,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_ALU_LIGHT, parapet_h=0.48, skylights=2, glass_mat=M_GLASS)

    # Pharmacy green corporate fascia band & vertical anodized F1 shading fins
    b.add_belt_cornice(3.78, M_ACC_GREEN, proj=0.10, height=0.18, floor_idx=0)
    b.add_box_unity("V6_Detail_NoCol", 2.0, 7.68, -6.22, 12.0, 0.22, 0.08, M_ACC_GREEN)
    for fx in (-2.5, -0.5, 1.5, 3.5, 5.5):
        b.add_box_unity("V6_Detail_NoCol", fx, 5.68, -6.22, 0.07, 2.75, 0.24, M_FRAME_ANO)

    # Modern entrance canopy over SW cutout recess door (2,0,W -> x=-4.0, z=-5.0)
    b.add_entrance_canopy(-4.0, -5.0, width=2.8, depth=2.4, y_mount=3.18, face_dir="W", deck_mat=M_GLASS, trim_mat=M_ACC_GREEN, steel_mat=M_FRAME_ANO, posts=True)
    b.add_box_unity("V6_Detail_NoCol", -5.2, 3.04, -5.0, 1.6, 0.04, 2.1, M_EMIT_COOL)

    # Rooftop compact cold-chain HVAC condenser
    b.add_rooftop_hvac(2.2, 1.5, 7.74, size=(2.2, 1.0, 1.5), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="X")

    # KLINIK-APOTHEKE Sign (Slot 3) + protruding 3D Green Pharmacy Cross + Red accent cross
    _sign(b, 2.0, 4.38, -6.34, width=5.0, height=0.96, depth=0.12, face_dir="S", slot_idx=3, frame_mat=M_METAL_DARK)
    _sign(b, -6.68, 3.68, -5.0, width=2.8, height=0.62, depth=0.10, face_dir="W", slot_idx=3, frame_mat=M_METAL_DARK)
    _sign(b, 1.0, 4.38, 6.34, width=4.6, height=0.90, depth=0.12, face_dir="N", slot_idx=3, frame_mat=M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", -8.36, 5.25, -3.2, 0.80, 0.10, 0.10, M_METAL_DARK)
    _green_cross_3d(b, -8.82, 5.25, -3.2, size=1.02, depth=0.16, face_dir="S")
    b.add_red_cross_3d(6.8, 5.25, -6.28, size=0.92, depth=0.14, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)

    b.add_interior_trusses_and_trim(0, wall_trim_mat=M_FRAME_ANO, rail_mat=M_ACC_GREEN, ceiling_grid_mat=M_FRAME_WHITE, guardrail_h=0.92, acoustic_grid=True)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S04_klinik_apotheke.fbx"))


def build_rettungswache() -> str:
    b = _make_builder("building_rettungswache.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_LINO if rid in ("break_room", "office_archive") else M_LOG_CONC_DARK,
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CEIL if rid in ("break_room", "office_archive") else M_WASH_LIGHT, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_EMS_RED if rid == "ambulance_bay" else M_ALU,
        int_mat_fn=lambda fi, rid, rt: M_STERILE,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "industrial_grid" if dr == "W" else "ribbon_clinic",
        frame_mat=M_FRAME_ANO,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.62,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_STERILE,
        wt_int=0.16,
        door_trim_mat=M_FRAME_ANO,
        skirting_mat=M_ACC_YELLOW,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_ALU, parapet_h=0.58, skylights=3, glass_mat=M_GLASS)

    # White upper Alucobond band wrapping above the vibrant EMS red vehicle hall!
    b.add_box_unity("V6_Detail_NoCol", 0.0, 4.78, -7.20, 20.4, 1.05, 0.08, M_ALU_LIGHT, bevel=0.01)
    b.add_box_unity("V6_Detail_NoCol", -10.20, 4.78, 0.0, 0.08, 1.05, 14.4, M_ALU_LIGHT, bevel=0.01)
    b.add_box_unity("V6_Detail_NoCol", 10.20, 4.78, 0.0, 0.08, 1.05, 14.4, M_ALU_LIGHT, bevel=0.01)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 4.18, -7.24, 20.44, 0.16, 0.08, M_ACC_YELLOW)

    # 3 LARGE Glazed Sectional RTW Garage Doors on South front matching D_EXT (0,0,S), (3,0,S), (6,0,S) -> x=-9, -3, +3!
    # Bay 1 near SW corner uses width=2.05 so track sits flush inside facade!
    for bx, bw in ((-8.90, 2.05), (-3.0, 3.20), (3.0, 3.20)):
        b.add_sectional_door(bx, 0.0, -7.20, width=bw, height=3.65, face_dir="S", panel_mat=M_EMS_RED, frame_mat=M_FRAME_WHITE, glass_mat=M_GLASS, open_fraction=0.76, slats=7)
        for sgn in (-1.0, 1.0):
            col_x = bx + sgn * (bw * 0.5 + 0.24)
            if col_x > -9.95:
                b.add_cyl_unity("V6_Detail_NoCol", col_x, 0.48, -7.65, 0.09, 0.96, M_ACC_YELLOW, segs=10)
                b.add_cyl_unity("V6_Detail_NoCol", col_x, 0.84, -7.65, 0.095, 0.14, M_METAL_DARK, segs=10)

    # Cantilevered EMS rain awning above all 3 RTW bays + emergency strobe light bar!
    b.add_entrance_canopy(-3.0, -7.0, width=14.0, depth=2.1, y_mount=4.08, face_dir="S", deck_mat=M_ALU_DARK, trim_mat=M_EMS_RED, steel_mat=M_STEEL_TRUSS, posts=False)
    for bx in (-8.2, -3.0, 2.2):
        b.add_box_unity("V6_Detail_NoCol", bx, 4.30, -9.05, 0.95, 0.18, 0.28, M_EMIT_CYAN, bevel=0.02)
        b.add_box_unity("V6_Detail_NoCol", bx, 3.92, -8.1, 2.0, 0.04, 1.2, M_EMIT_COOL)
    # Rooftop siren/blue-light mast beacon
    b.add_cyl_unity("V6_Detail_NoCol", -6.0, 6.20, -5.2, 0.08, 1.80, M_METAL_ZINC, segs=10)
    b.add_cyl_unity("V6_Detail_NoCol", -6.0, 7.15, -5.2, 0.16, 0.28, M_EMIT_CYAN, segs=12)
    b.add_box_unity("V6_Detail_NoCol", -3.0, 5.95, -6.2, 3.8, 0.22, 0.34, M_ACC_BLUE, bevel=0.02)
    b.add_box_unity("V6_Detail_NoCol", -4.4, 5.95, -6.2, 0.85, 0.20, 0.38, M_EMIT_CYAN)
    b.add_box_unity("V6_Detail_NoCol", -1.6, 5.95, -6.2, 0.85, 0.20, 0.38, M_EMIT_RED)

    # Interior wall-to-wall Warren steel trusses spanning ambulance_bay (x=-10..+4), flush at ceiling y=5.04
    b.add_steel_truss_roof(-3.0, -2.0, span_x=14.0, span_z=9.2, y_eave=4.50, rise=0.54, count=4, mat_name=M_STEEL_TRUSS, axis="X", chord_w=0.13, flat_top=True, y_top=5.04)
    for rx in (-8.2, -3.0, 2.2):
        b.add_box_unity("V6_Detail_NoCol", rx, 4.18, -2.5, 0.14, 0.14, 8.2, M_ACC_YELLOW)

    # RETTUNGSWACHE Sign (Slot 2) + Red Cross
    _sign(b, -2.5, 5.20, -7.36, width=6.4, height=1.18, depth=0.14, face_dir="S", slot_idx=2, frame_mat=M_METAL_DARK)
    _sign(b, -10.34, 4.78, 0.0, width=5.2, height=1.00, depth=0.12, face_dir="W", slot_idx=2, frame_mat=M_METAL_DARK)
    _sign(b, 0.0, 4.78, 7.34, width=5.4, height=1.04, depth=0.12, face_dir="N", slot_idx=2, frame_mat=M_METAL_DARK)
    b.add_red_cross_3d(7.2, 3.65, -7.30, size=1.05, depth=0.14, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S04_rettungswache.fbx"))


def build_sanitaetshaus() -> str:
    b = _make_builder("building_sanitaetshaus.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_LINO_WARM if rid in ("pharmacy_sales", "study_room") else M_LINO_LIGHT,
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CEIL, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_WOOD_PAV if fi == 0 else M_WOOD_PAV_LIGHT,
        int_mat_fn=lambda fi, rid, rt: M_STERILE_WARM,
        wt_ext=0.32,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if kind == "WIN_SHOP" else "panoramic_tower",
        frame_mat=M_FRAME_WOOD,
        sill_mat=M_WOOD_TRIM,
        lintel_mat=M_WOOD_TRIM,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.50,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_STERILE_WARM,
        wt_int=0.16,
        door_trim_mat=M_FRAME_WOOD,
        skirting_mat=M_WOOD_TRIM,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_DARK, gable_mat=M_WOOD_PAV_LIGHT, parapet_h=0.46, skylights=2, glass_mat=M_GLASS)

    # Warm vertical timber architectural louver slats wrapping F1 upper pavilion!
    for fx in (-6.5, -5.0, -3.5, 0.5, 2.0, 3.5, 5.0, 6.5):
        b.add_box_unity("V6_Detail_NoCol", fx, 5.72, -6.22, 0.08, 3.25, 0.24, M_WOOD_TRIM, bevel=0.01)
    for fx in (-2.0, -0.5, 1.0, 2.5, 4.0, 5.5):
        b.add_box_unity("V6_Detail_NoCol", fx, 5.72, 6.22, 0.08, 3.25, 0.24, M_WOOD_TRIM, bevel=0.01)
    b.add_belt_cornice(3.78, M_WOOD_TRIM, proj=0.12, height=0.20, floor_idx=0)

    # Warm wood-soffit cantilevered entrance canopy protruding into NW cutout over D_EXT (2,5,W -> x=-4.0, z=5.0)
    b.add_entrance_canopy(-4.0, 5.0, width=2.8, depth=2.5, y_mount=3.22, face_dir="W", deck_mat=M_WOOD_TRIM, trim_mat=M_ACC_GREEN, steel_mat=M_METAL_DARK, posts=True)
    b.add_box_unity("V6_Detail_NoCol", -5.2, 3.08, 5.0, 1.6, 0.04, 2.1, M_EMIT_WARM)

    # Rooftop compact HVAC unit
    b.add_rooftop_hvac(2.0, -1.5, 7.74, size=(2.2, 0.95, 1.4), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="X")

    # SANITAETSHAUS Sign (Slot 6)
    _sign(b, 2.0, 4.35, 6.36, width=5.2, height=0.98, depth=0.12, face_dir="N", slot_idx=6, frame_mat=M_METAL_DARK)
    _sign(b, -6.78, 3.70, 5.0, width=2.8, height=0.62, depth=0.10, face_dir="W", slot_idx=6, frame_mat=M_METAL_DARK)
    _sign(b, 0.0, 4.35, -6.36, width=4.8, height=0.92, depth=0.12, face_dir="S", slot_idx=6, frame_mat=M_METAL_DARK)

    b.add_interior_trusses_and_trim(0, wall_trim_mat=M_WOOD_TRIM, rail_mat=M_ACC_GREEN, ceiling_grid_mat=M_FRAME_WHITE, guardrail_h=0.90, acoustic_grid=True)
    b.add_box_unity("V6_Detail_NoCol", -1.0, 3.60, 2.0, 7.5, 0.05, 0.24, M_EMIT_WARM)
    b.add_downspouts(M_METAL_DARK)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S04_sanitaetshaus.fbx"))


def build_energiezentrale() -> str:
    b = _make_builder("building_energiezentrale.json")
    b.build_plinth(M_WASH_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_LOG_CONC_DARK, slab_thick=0.16)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_WASH_LIGHT, slab_thick=0.18)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_WASH if rid in ("boiler_hall", "battery_tools") else M_TRAP_DARK,
        int_mat_fn=lambda fi, rid, rt: M_WASH_LIGHT,
        wt_ext=0.38,
        window_style="industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_WASH_DARK,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS_FROST,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.68,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_WASH_LIGHT,
        wt_int=0.20,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_ACC_YELLOW,
    )
    b.build_roof("flat", M_ROOF_DARK, trim_mat=M_METAL_DARK, gable_mat=M_WASH_DARK, parapet_h=0.62, skylights=2, glass_mat=M_GLASS_FROST)

    # Heavy ventilation louver banks & yellow/black hazard frame around boiler house portals
    _louver_bank(b, -10.24, 3.65, 2.5, 3.4, 2.4, "W", slats=7)
    _louver_bank(b, 10.24, 3.65, 2.2, 3.4, 2.4, "E", slats=7)
    _louver_bank(b, -1.5, 4.10, -7.24, 4.4, 1.8, "S", slats=5)
    # Hazard-striped protective steel roll-portal framing Nord-Tor (2,6,N -> x=-5.0, z=7.0)
    b.add_sectional_door(-5.0, 0.0, 7.20, width=3.2, height=3.80, face_dir="N", panel_mat=M_TRAP_DARK, frame_mat=M_ACC_YELLOW, open_fraction=0.78, slats=7)
    _hazard_band(b, -5.0, 4.30, 7.28, 3.8, 0.34, 0.08, axis="X", stripes=8)
    _hazard_band(b, 0.0, 0.24, 7.26, 20.0, 0.28, 0.06, axis="X", stripes=14, skip_ranges=[(-5.90, -4.10)])
    # Note: S04 Signs Atlas only has slots 0..7 (no ENERGIEZENTRALE slot); mount authentic yellow/black industrial warning plaque frame instead of wrong label.
    b.add_box_unity("V6_Detail_NoCol", -1.5, 4.95, 7.30, 4.2, 0.78, 0.12, M_METAL_DARK, bevel=0.015)
    _hazard_band(b, -1.5, 4.95, 7.38, 3.9, 0.18, 0.04, axis="X", stripes=10)

    # TOWERING 18m TWIN SMOKESTACK (add_chimney_stack rising from concrete roof plenum!)
    b.add_box_unity("V6_HeroSolid_Col", -4.8, 6.28, -2.2, 5.4, 1.25, 3.4, M_WASH_DARK, bevel=0.04)
    b.add_chimney_stack(-6.0, -2.2, 6.85, height=13.2, radius=0.66, mat_name=M_METAL_ZINC, cap_mat=M_METAL_DARK, bands_mat=M_ACC_RED)
    b.add_chimney_stack(-3.6, -2.2, 6.85, height=13.2, radius=0.66, mat_name=M_METAL_ZINC, cap_mat=M_METAL_DARK, bands_mat=M_ACC_RED)
    # Steel maintenance bridge collar & red aviation obstruction lights at stack apex (~20m total!)
    b.add_box_unity("V6_Detail_NoCol", -4.8, 13.8, -2.2, 3.8, 0.24, 1.6, M_STEEL_TRUSS)
    b.add_cyl_unity("V6_Detail_NoCol", -6.0, 20.22, -2.2, 0.14, 0.24, M_EMIT_RED, segs=10)
    b.add_cyl_unity("V6_Detail_NoCol", -3.6, 20.22, -2.2, 0.14, 0.24, M_EMIT_RED, segs=10)

    # Rooftop exhaust silencers & industrial steam pipe manifold
    for sx_d in (1.5, 3.6):
        b.add_cyl_unity("V6_Detail_NoCol", sx_d, 6.65, 2.5, 0.62, 4.2, M_METAL_ZINC, segs=14, rot_x_deg=90.0)
    b.add_industrial_pipes(
        [(1.5, 6.65, 0.4), (1.5, 6.65, -2.2), (-3.6, 6.65, -2.2)],
        radius=0.20, mat_name=M_METAL_ZINC, flange_mat=M_METAL_DARK,
    )
    b.add_industrial_pipes(
        [(8.4, 2.8, -4.6), (8.4, 5.8, -4.6), (5.0, 5.8, -4.6)],
        radius=0.18, mat_name=M_ACC_RED, flange_mat=M_METAL_DARK,
    )

    # Interior wall-to-wall Warren steel trusses spanning boiler_hall (x=-10..+2), flush at ceiling y=5.42
    b.add_steel_truss_roof(-4.0, 0.0, span_x=12.0, span_z=12.6, y_eave=4.86, rise=0.56, count=4, mat_name=M_STEEL_TRUSS, axis="X", chord_w=0.15, flat_top=True, y_top=5.42)
    b.add_industrial_pipes([(-8.5, 4.45, 0.0), (1.0, 4.45, 0.0)], radius=0.18, mat_name=M_ACC_YELLOW, flange_mat=M_METAL_DARK)
    b.add_downspouts(M_METAL_DARK)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S04_energiezentrale.fbx"))


def build_spedition_nord() -> str:
    b = _make_builder("building_spedition_nord.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_LINO if rid == "workshop_office" else M_LOG_CONC,
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CEIL if rid == "workshop_office" else M_WASH_LIGHT, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_TRAP_DARK if rid == "loading_dock" else M_TRAP,
        int_mat_fn=lambda fi, rid, rt: M_STERILE if rid == "workshop_office" else M_WASH_LIGHT,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.62,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_STERILE if rid == "workshop_office" else M_WASH_LIGHT,
        wt_int=0.16,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_ACC_YELLOW,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_TRAP_DARK, parapet_h=0.58, skylights=0)

    # Full-length raised skylight monitor ribbon over main hall
    b.add_box_unity("V6_Detail_NoCol", 2.0, 6.22, 1.5, 13.8, 0.72, 2.8, M_METAL_DARK, bevel=0.02)
    b.add_box_unity("V6_Glass_Col", 2.0, 6.25, 0.08, 13.2, 0.62, 0.05, M_GLASS)
    b.add_box_unity("V6_Glass_Col", 2.0, 6.25, 2.92, 13.2, 0.62, 0.05, M_GLASS)
    b.add_box_unity("V6_Roof_Flat_Col", 2.0, 6.66, 1.5, 14.2, 0.14, 3.2, M_METAL_ZINC, vc_mode="roof")

    # Corporate blue/cyan fascia trim band
    b.add_box_unity("V6_Detail_NoCol", -12.22, 5.75, 2.0, 0.08, 0.24, 12.0, M_ACC_BLUE)
    b.add_box_unity("V6_Detail_NoCol", 2.0, 5.75, -8.22, 20.0, 0.24, 0.08, M_ACC_BLUE)

    # 4 Roller Doors + Long Covered West Loading Canopy! (dock 1 centered on 2-cell portal (0,3,W)+(0,4,W) -> z=0.0)
    b.add_sectional_door(-12.20, 0.0, 0.0, width=3.8, height=3.90, face_dir="W", panel_mat=M_TRAP_SLATE, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.78, slats=7)
    _dock_bumpers(b, -12.20, 0.0, 3.8, "W")
    b.add_sectional_door(-12.20, 0.0, 4.0, width=3.2, height=3.90, face_dir="W", panel_mat=M_METAL_ZINC, frame_mat=M_ACC_YELLOW, glass_mat=None, open_fraction=0.0, slats=7, double_sided=True, wall_thick=0.34)
    _dock_bumpers(b, -12.20, 4.0, 3.2, "W")
    b.add_sectional_door(-5.0, 0.0, -8.20, width=3.2, height=3.90, face_dir="S", panel_mat=M_TRAP_SLATE, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.78, slats=7)
    _dock_bumpers(b, -5.0, -8.20, 3.2, "S")
    b.add_sectional_door(7.0, 0.0, 8.20, width=3.2, height=3.90, face_dir="N", panel_mat=M_TRAP_SLATE, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.78, slats=7)
    _dock_bumpers(b, 7.0, 8.20, 3.2, "N")

    # Long cantilevered covered truck dock canopy along West wing!
    b.add_entrance_canopy(-12.0, 2.0, width=11.6, depth=3.3, y_mount=4.35, face_dir="W", deck_mat=M_TRAP_DARK, trim_mat=M_ACC_BLUE, steel_mat=M_STEEL_TRUSS, posts=False)
    for lz in (0.0, 4.0):
        b.add_box_unity("V6_Detail_NoCol", -13.6, 4.18, lz, 1.8, 0.05, 2.0, M_EMIT_COOL)

    # Interior wall-to-wall Warren steel trusses spanning logistics_hall (x=-12..+4), flush at ceiling y=5.44
    b.add_steel_truss_roof(-4.0, 2.0, span_x=16.0, span_z=11.2, y_eave=4.86, rise=0.58, count=5, mat_name=M_STEEL_TRUSS, axis="X", chord_w=0.14, flat_top=True, y_top=5.44)
    for lx in (-4.0, 2.0):
        b.add_box_unity("V6_Detail_NoCol", lx, 4.65, 1.0, 0.24, 0.06, 10.6, M_EMIT_COOL)

    # MEDTECH / LOGISTIK OST Sign (Slot 4)
    _sign(b, -15.56, 4.92, 2.0, width=6.2, height=1.20, depth=0.14, face_dir="W", slot_idx=4, frame_mat=M_METAL_DARK)
    _sign(b, 2.0, 4.92, -8.36, width=5.4, height=1.08, depth=0.12, face_dir="S", slot_idx=4, frame_mat=M_METAL_DARK)
    _sign(b, 0.0, 4.92, 8.36, width=5.4, height=1.08, depth=0.12, face_dir="N", slot_idx=4, frame_mat=M_METAL_DARK)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S04_spedition_nord.fbx"))


def build_verwaltung_ost() -> str:
    b = _make_builder("building_verwaltung_ost.json")
    b.build_plinth(M_WASH_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_LOG_CONC if rid == "electrical_room" else M_LINO,
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CEIL, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_WASH_DARK if fi == 0 else M_ALU,
        int_mat_fn=lambda fi, rid, rt: M_STERILE,
        wt_ext=0.34,
        window_style="ribbon_clinic",
        frame_mat=M_FRAME_ANO,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_ALU_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.52,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_STERILE,
        wt_int=0.16,
        door_trim_mat=M_FRAME_ANO,
        skirting_mat=M_METAL_ZINC,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_ALU, parapet_h=0.48, skylights=2, glass_mat=M_GLASS)

    # Crisp architectural anodized mullion fins & blue administrative fascia band
    b.add_belt_cornice(3.78, M_ALU_DARK, proj=0.10, height=0.18, floor_idx=0)
    b.add_belt_cornice(7.58, M_ACC_BLUE, proj=0.10, height=0.18, floor_idx=1)
    for fx in (-6.0, -3.0, 0.0, 3.0, 6.0):
        b.add_box_unity("V6_Detail_NoCol", fx, 5.68, -7.22, 0.14, 3.60, 0.24, M_FRAME_ANO)
        b.add_box_unity("V6_Detail_NoCol", fx, 5.68, 7.22, 0.14, 3.60, 0.24, M_FRAME_ANO)

    # Porter / gatehouse entrance canopy (Pförtnerloge) over SW recessed D_EXT (1,1,W -> x=-8.0, z=-4.0)
    b.add_entrance_canopy(-8.0, -4.0, width=3.2, depth=2.6, y_mount=3.20, face_dir="W", deck_mat=M_ALU_DARK, trim_mat=M_ACC_BLUE, steel_mat=M_STEEL_TRUSS, posts=True)
    b.add_box_unity("V6_Detail_NoCol", -9.3, 3.04, -4.0, 1.8, 0.04, 2.2, M_EMIT_WARM)

    # Rooftop elevator overrun & HVAC unit
    b.add_box_unity("V6_HeroSolid_Col", 7.2, 8.65, -2.5, 3.4, 2.0, 3.2, M_ALU_DARK, bevel=0.03)
    b.add_rooftop_hvac(-2.2, 1.5, 7.74, size=(2.6, 1.05, 1.6), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="X")
    _solar_array(b, -2.5, -2.5, 7.74, rows=1, cols=3)

    # VERWALTUNG Sign (Slot 7)
    _sign(b, -10.34, 4.35, 1.8, width=5.4, height=1.04, depth=0.12, face_dir="W", slot_idx=7, frame_mat=M_ACC_BLUE)
    _sign(b, -10.82, 3.70, -4.0, width=2.8, height=0.62, depth=0.10, face_dir="W", slot_idx=7, frame_mat=M_ACC_BLUE)
    _sign(b, 0.0, 4.35, -7.34, width=5.2, height=1.00, depth=0.12, face_dir="S", slot_idx=7, frame_mat=M_ACC_BLUE)

    for fi in (0, 1):
        b.add_interior_trusses_and_trim(fi, wall_trim_mat=M_FRAME_ANO, rail_mat=M_ACC_BLUE, ceiling_grid_mat=M_FRAME_WHITE, guardrail_h=0.92, acoustic_grid=True)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S04_verwaltung_ost.fbx"))


# ---------------------------------------------------------------------------
# 5 Bespoke S04 Hero Interior Props (ONLY Mat_POI_S04_*)
# ---------------------------------------------------------------------------

def build_prop_ct_scanner_gantry() -> str:
    """CT Scanner Gantry ring + motorized patient table + operator monitor console."""
    clear_scene()
    p = _PropBuilder("Prop_CtScannerGantry")
    # Stainless floor skid base plate
    p.box(0.0, 0.04, -0.35, 1.98, 0.08, 1.15, M_OR_TILE_LIGHT)
    # Non-overlapping gantry housing around a real hollow central bore tunnel (zero Z-fighting!)
    # Base plinth block: y=0.08..0.56 | Side cheeks: y=0.56..1.52 | Top bridge hood: y=1.52..2.06
    p.box(0.0, 0.32, -0.45, 1.98, 0.48, 0.76, M_ALU_LIGHT, bevel=0.04)
    p.box(0.0, 1.79, -0.45, 1.98, 0.54, 0.76, M_ALU_LIGHT, bevel=0.05)
    for sgn in (-1.0, 1.0):
        p.box(sgn * 0.74, 1.04, -0.45, 0.50, 0.96, 0.76, M_ALU_LIGHT, bevel=0.02)
    # Deep dark hollow cylindrical bore inner liner ring (segmented arc -> genuinely open center!)
    ring_segs = 16
    r_bore = 0.46
    for i in range(ring_segs):
        a = (i / float(ring_segs)) * 2.0 * math.pi
        bx = math.cos(a) * r_bore
        by = 1.04 + math.sin(a) * r_bore
        deg = math.degrees(a)
        p.box(bx, by, -0.45, 0.07, 0.21, 0.78, M_METAL_DARK, rot_z=deg, bevel=0.005)
        # Glowing cyan scan halo segments mounted flush on front face ring (+Z = -0.055)
        hx = math.cos(a) * 0.50
        hy = 1.04 + math.sin(a) * 0.50
        p.box(hx, hy, -0.055, 0.032, 0.19, 0.022, M_EMIT_CYAN, rot_z=deg, bevel=0.002)
    # Patient table pedestal & cantilevered padded bed extending straight into bore (+Z -> -Z)
    p.box(0.0, 0.36, 0.56, 0.48, 0.72, 0.62, M_FRAME_WHITE, bevel=0.02)
    p.box(0.0, 0.74, 0.22, 0.54, 0.08, 1.70, M_FRAME_WHITE, bevel=0.015)
    p.box(0.0, 0.80, 0.25, 0.46, 0.05, 1.60, M_ACC_BLUE, bevel=0.012)
    # Side diagnostic keypad panel on gantry cheek
    p.box(-0.76, 1.24, -0.055, 0.24, 0.18, 0.03, M_METAL_DARK)
    p.box(-0.76, 1.24, -0.032, 0.20, 0.14, 0.014, M_EMIT_COOL)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S04_CtScannerGantry.fbx"))


def build_prop_or_lamp_and_table() -> str:
    """Surgical stainless OR table + articulated floor-boom dual-dome LED OR light + monitor cart."""
    clear_scene()
    p = _PropBuilder("Prop_OrLampAndTable")
    # Heavy stainless surgical pedestal & T-base
    p.box(0.0, 0.04, 0.0, 0.62, 0.08, 0.96, M_OR_TILE, bevel=0.015)
    p.cyl(0.0, 0.42, 0.0, 0.14, 0.70, M_METAL_ZINC, segs=16)
    # Articulated 3-segment surgical mattress + blue cushion + side armboards
    p.box(0.0, 0.80, 0.0, 0.58, 0.06, 1.85, M_METAL_DARK, bevel=0.01)
    p.box(0.0, 0.86, 0.0, 0.54, 0.07, 1.20, M_ACC_BLUE, bevel=0.015)
    p.box(0.0, 0.94, 0.72, 0.52, 0.07, 0.42, M_ACC_BLUE, rot_x=-22.0, bevel=0.015)
    for sgn in (-1.0, 1.0):
        p.box(sgn * 0.44, 0.82, 0.22, 0.34, 0.04, 0.16, M_ACC_BLUE, bevel=0.008)
    # Floor-anchored articulated boom mast rising to dual curved LED OR light domes (max y=2.92m -> zero ceiling clip!)
    p.cyl(-0.78, 0.04, -0.45, 0.24, 0.08, M_METAL_DARK, segs=14)
    p.cyl(-0.78, 1.38, -0.45, 0.055, 2.68, M_FRAME_WHITE, segs=12)
    p.box(-0.36, 2.68, -0.22, 0.92, 0.07, 0.07, M_FRAME_WHITE, rot_y=-28.0)
    p.box(0.18, 2.62, 0.18, 0.72, 0.06, 0.06, M_METAL_ZINC, rot_y=36.0)
    # Main surgical LED satellite dome + secondary satellite dome
    p.cyl(0.0, 2.38, 0.12, 0.36, 0.12, M_FRAME_WHITE, segs=20, rot_x=14.0)
    p.cyl(0.0, 2.31, 0.13, 0.30, 0.04, M_EMIT_COOL, segs=20, rot_x=14.0)
    p.cyl(0.48, 2.48, 0.36, 0.22, 0.09, M_FRAME_WHITE, segs=16, rot_x=-18.0, rot_z=20.0)
    p.cyl(0.48, 2.43, 0.36, 0.18, 0.03, M_EMIT_COOL, segs=16, rot_x=-18.0, rot_z=20.0)
    # Compact rolling anesthesia monitor stand (VIS-01: positioned cleanly beside head of OP table with 0.85m aisle, grounded flush at y=0, solid neck post)
    p.box(1.38, 0.40, 0.62, 0.48, 0.80, 0.44, M_FRAME_WHITE, bevel=0.012)
    p.box(1.38, 0.85, 0.58, 0.08, 0.12, 0.08, M_METAL_DARK)
    p.box(1.38, 1.04, 0.58, 0.42, 0.30, 0.04, M_METAL_DARK)
    p.box(1.38, 1.04, 0.605, 0.37, 0.25, 0.015, M_EMIT_CYAN)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S04_OrLampAndTable.fbx"))


def build_prop_nursing_station_counter() -> str:
    """Curved faceted hospital nursing station / reception counter with glass screen & monitors."""
    clear_scene()
    p = _PropBuilder("Prop_NursingStationCounter")
    # Faceted 3-segment curved body (center + angled left & right wings, tiny Y step to prevent Z-fighting)
    segs = [
        (0.0, 0.0, 1.48, 0.0, 0.008),
        (-1.02, 0.21, 0.78, 22.0, 0.0),
        (1.02, 0.21, 0.78, -22.0, 0.0),
    ]
    for sx, sz, sw, ry, dy in segs:
        p.box(sx, 0.06, sz, sw, 0.12, 0.68, M_METAL_DARK, rot_y=ry)
        p.box(sx, 0.56, sz, sw, 0.88, 0.66, M_STERILE, rot_y=ry, bevel=0.01)
        # Warm wood vertical slat apron on visitor front (+Z)
        p.box(sx, 0.52, sz + 0.34, sw - 0.08, 0.68, 0.04, M_WOOD_PAV, rot_y=ry)
        # Wipeable worktop + elevated patient transaction shelf
        p.box(sx, 1.025 + dy, sz - 0.02, sw + 0.06, 0.05, 0.76, M_LINO_LIGHT, rot_y=ry, bevel=0.008)
        p.box(sx, 1.185 + dy, sz + 0.22, sw + 0.04, 0.04, 0.30, M_ALU_LIGHT, rot_y=ry, bevel=0.008)
        # Hygienic glass sneeze guard on visitor ledge
        p.box(sx, 1.44 + dy, sz + 0.32, sw - 0.06, 0.48, 0.025, M_GLASS, bucket="V6_Glass_Col", rot_y=ry)
    # Dual glowing nursing workstation monitors
    for mx in (-0.36, 0.38):
        p.box(mx, 1.14, -0.08, 0.08, 0.20, 0.08, M_METAL_DARK)
        p.box(mx, 1.32, -0.06, 0.42, 0.26, 0.035, M_METAL_DARK)
        p.box(mx, 1.32, -0.082, 0.37, 0.21, 0.015, M_EMIT_CYAN if mx < 0 else M_EMIT_COOL)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S04_NursingStationCounter.fbx"))


def build_prop_morgue_cooling_wall() -> str:
    """Brushed stainless 3x2 mortuary cooling locker wall + digital temp bar + side tray."""
    clear_scene()
    p = _PropBuilder("Prop_MorgueCoolingWall")
    # Heavy stainless insulated bank carcass (2.68m wide x 2.28m tall x 0.90m deep)
    p.box(0.0, 0.06, 0.0, 2.66, 0.12, 0.90, M_METAL_DARK)
    p.box(0.0, 1.16, 0.0, 2.68, 2.08, 0.92, M_OR_TILE, bevel=0.015)
    # Top condenser header hood & digital temperature display bar
    p.box(0.0, 2.26, 0.0, 2.72, 0.18, 0.96, M_METAL_ZINC, bevel=0.012)
    p.box(0.0, 2.26, 0.485, 0.95, 0.10, 0.03, M_METAL_DARK)
    p.box(-0.22, 2.26, 0.502, 0.22, 0.05, 0.012, M_EMIT_AMBER)
    p.box(0.22, 2.26, 0.502, 0.22, 0.05, 0.012, M_EMIT_CYAN)
    # 3 columns x 2 rows stainless gasketed mortuary chamber doors with heavy lever latches
    for col in (-1, 0, 1):
        cx = col * 0.84
        for row in (0, 1):
            cy = 0.68 + row * 0.96
            p.box(cx, cy, 0.468, 0.78, 0.86, 0.035, M_METAL_DARK)
            p.box(cx, cy, 0.488, 0.72, 0.80, 0.035, M_OR_TILE_LIGHT, bevel=0.008)
            # Heavy stainless latch handle + nameplate tag
            p.box(cx + 0.24, cy, 0.525, 0.06, 0.24, 0.045, M_METAL_DARK, bevel=0.005)
            p.box(cx - 0.12, cy + 0.18, 0.512, 0.24, 0.09, 0.015, M_FRAME_WHITE)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S04_MorgueCoolingWall.fbx"))


def build_prop_boiler_turbine_skid() -> str:
    """Hospital heating boiler / CHP emergency turbine skid on concrete vibration plinth."""
    clear_scene()
    p = _PropBuilder("Prop_BoilerTurbineSkid")
    # Heavy concrete vibration plinth + yellow hazard curb edge
    p.box(0.0, 0.10, 0.0, 2.86, 0.20, 1.56, M_WASH_DARK, bevel=0.02)
    p.box(0.0, 0.21, 0.74, 2.82, 0.04, 0.08, M_ACC_YELLOW)
    p.box(0.0, 0.21, -0.74, 2.82, 0.04, 0.08, M_ACC_YELLOW)
    # Main horizontal cylindrical boiler drum jacket + bolted end flanges
    p.cyl(-0.28, 1.06, 0.0, 0.62, 1.88, M_TRAP_DARK, segs=22, rot_z=90.0)
    for rx in (-1.18, -0.58, 0.04, 0.62):
        p.cyl(rx, 1.06, 0.0, 0.66, 0.08, M_METAL_DARK, segs=22, rot_z=90.0)
    p.cyl(-1.24, 1.06, 0.0, 0.52, 0.14, M_METAL_ZINC, segs=20, rot_z=90.0)
    # Vertical steel flue riser stub
    p.cyl(-0.76, 1.98, 0.0, 0.22, 1.08, M_METAL_ZINC, segs=16)
    p.cyl(-0.76, 2.50, 0.0, 0.27, 0.08, M_METAL_DARK, segs=16)
    # Red flanged steam header + valve wheel
    p.cyl(0.28, 1.72, 0.36, 0.11, 1.48, M_ACC_RED, segs=12, rot_z=90.0)
    p.cyl(0.05, 1.90, 0.36, 0.14, 0.04, M_ACC_YELLOW, segs=12)
    # Twin heat-exchanger side tanks
    for sz in (-0.42, 0.42):
        p.cyl(0.98, 0.96, sz, 0.28, 1.36, M_METAL_ZINC, segs=16)
        p.cyl(0.98, 1.66, sz, 0.30, 0.07, M_METAL_DARK, segs=16)
    # Electrical telemetry control cabinet on front-right corner
    p.box(0.88, 1.02, 0.0, 0.56, 1.48, 0.52, M_FRAME_ANO, bevel=0.015)
    p.box(1.17, 1.32, 0.0, 0.025, 0.26, 0.32, M_EMIT_CYAN)
    p.box(1.17, 1.04, -0.09, 0.025, 0.08, 0.08, M_EMIT_AMBER)
    p.box(1.17, 1.04, 0.09, 0.025, 0.08, 0.08, M_EMIT_RED)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S04_BoilerTurbineSkid.fbx"))


def main() -> None:
    os.makedirs(OUT_DIR, exist_ok=True)
    exported = [
        build_klinik_hauptbau(),
        build_klinik_nordfluegel(),
        build_pathologie_labor(),
        build_gewerbe_medtech(),
        build_klinik_apotheke(),
        build_rettungswache(),
        build_sanitaetshaus(),
        build_energiezentrale(),
        build_spedition_nord(),
        build_verwaltung_ost(),
        build_prop_ct_scanner_gantry(),
        build_prop_or_lamp_and_table(),
        build_prop_nursing_station_counter(),
        build_prop_morgue_cooling_wall(),
        build_prop_boiler_turbine_skid(),
    ]
    print(f"[build_poi_v6_sector04] Exported {len(exported)} assets -> {OUT_DIR}")
    for path in exported:
        print(f"  OK {os.path.basename(path)} ({os.path.getsize(path) // 1024} KB)")


if __name__ == "__main__":
    main()
