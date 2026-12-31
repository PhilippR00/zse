"""
ZSE POI V6 Sector 01 Builder — Map01_Lindenstrasse (10 POIs + 5 Hero Props)
=========================================================================
Single-owner Blender 5.0 script generating all 15 unique FBX assets under:
  Assets/_Project/Art/Models/Environment/POI_V6/S01/

Buildings (10 bespoke architectural silhouettes, ONLY Mat_POI_S01_* materials):
  1. POI_V6_S01_nahkauf_markt.fbx
  2. POI_V6_S01_linden_apotheke.fbx
  3. POI_V6_S01_arztpraxis_nord.fbx
  4. POI_V6_S01_kfz_werkstatt.fbx
  5. POI_V6_S01_reihenhaus_west.fbx
  6. POI_V6_S01_efh_park.fbx
  7. POI_V6_S01_garagenhof_sw.fbx
  8. POI_V6_S01_sanitaetszelt_sued.fbx
  9. POI_V6_S01_wachposten_so.fbx
 10. POI_V6_S01_trafo_nordost.fbx

Hero Interior Props (5 bespoke multi-material props, ONLY Mat_POI_S01_*):
 11. POI_V6_Prop_S01_CoolerIsland.fbx
 12. POI_V6_Prop_S01_CarLift2Post.fbx
 13. POI_V6_Prop_S01_ApothecaryWall.fbx
 14. POI_V6_Prop_S01_ExamTableDesk.fbx
 15. POI_V6_Prop_S01_TransformerUnit.fbx

CLI:
  blender --background --python Tools/Blender/build_poi_v6_sector01.py
"""

from __future__ import annotations

import math
import os
import sys
from typing import Optional, Tuple

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import bmesh
import bpy
from mathutils import Matrix, Vector

from poi_v6_common import (
    DEFAULT_TEXEL_SCALE,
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
BLD_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Data", "Maps", "sector_01_lindenstrasse", "buildings")
OUT_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "POI_V6", "S01")

# Canonical S01 Sign Atlas material name
M_SIGN = "Mat_POI_S01_SignAtlas"

# S01 Material Palette shortcuts
M_SANDWICH = "Mat_POI_S01_RetailSandwich"
M_SANDWICH_DARK = "Mat_POI_S01_RetailSandwich_Dark"
M_SANDWICH_SLATE = "Mat_POI_S01_RetailSandwich_Slate"
M_PUTZ_LIGHT = "Mat_POI_S01_MineralPutzFine_Light"
M_PUTZ_CREAM = "Mat_POI_S01_MineralPutzFine_Cream"
M_PUTZ_WARM = "Mat_POI_S01_MineralPutzFine_Warm"
M_PUTZ_BLUE = "Mat_POI_S01_MineralPutzFine_Blue"
M_CLINKER = "Mat_POI_S01_TownClinker"
M_CLINKER_WARM = "Mat_POI_S01_TownClinker_Warm"
M_CLINKER_DARK = "Mat_POI_S01_TownClinker_Dark"
M_TERRAZZO = "Mat_POI_S01_TerrazzoFloor"
M_TERRAZZO_WARM = "Mat_POI_S01_TerrazzoFloor_Warm"
M_TERRAZZO_LIGHT = "Mat_POI_S01_TerrazzoFloor_Light"
M_EPOXY = "Mat_POI_S01_WorkshopEpoxy"
M_EPOXY_DARK = "Mat_POI_S01_WorkshopEpoxy_Dark"
M_EPOXY_SLATE = "Mat_POI_S01_WorkshopEpoxy_Slate"
M_ACOUSTIC = "Mat_POI_S01_AcousticCeiling"
M_TILE = "Mat_POI_S01_HygieneTileWall"
M_TILE_LIGHT = "Mat_POI_S01_HygieneTileWall_Light"
M_ROOF = "Mat_POI_S01_StandingSeamRoof"
M_ROOF_DARK = "Mat_POI_S01_StandingSeamRoof_Dark"
M_ROOF_SLATE = "Mat_POI_S01_StandingSeamRoof_Slate"
M_TENT = "Mat_POI_S01_TentCanvas"
M_TENT_LIGHT = "Mat_POI_S01_TentCanvas_Light"
M_TENT_CREAM = "Mat_POI_S01_TentCanvas_Cream"
M_PARQUET = "Mat_POI_S01_OakParquetVilla"
M_PARQUET_WARM = "Mat_POI_S01_OakParquetVilla_Warm"
M_CONC = "Mat_POI_S01_ConcreteFortified"
M_CONC_DARK = "Mat_POI_S01_ConcreteFortified_Dark"
M_CONC_LIGHT = "Mat_POI_S01_ConcreteFortified_Light"
M_CONC_WARM = "Mat_POI_S01_ConcreteFortified_Warm"
M_CONC_SLATE = "Mat_POI_S01_ConcreteFortified_Slate"

M_METAL_DARK = "Mat_POI_S01_MetalDark"
M_METAL_ZINC = "Mat_POI_S01_MetalZinc"
M_STEEL_TRUSS = "Mat_POI_S01_SteelTruss"
M_FRAME_ANO = "Mat_POI_S01_FrameAnodized"
M_FRAME_WHITE = "Mat_POI_S01_FrameWhite"
M_FRAME_WOOD = "Mat_POI_S01_FrameWood"
M_PLINTH = "Mat_POI_S01_Plinth"
M_WOOD_TRIM = "Mat_POI_S01_WoodTrim"
M_ACC_RED = "Mat_POI_S01_AccentRed"
M_ACC_YELLOW = "Mat_POI_S01_AccentYellow"
M_ACC_GREEN = "Mat_POI_S01_AccentGreen"
M_ACC_BLUE = "Mat_POI_S01_AccentBlue"
M_GLASS = "Mat_POI_S01_Glass_Clear"
M_GLASS_TINT = "Mat_POI_S01_Glass_Tinted"
M_GLASS_FROST = "Mat_POI_S01_Glass_Frosted"
M_EMIT_WARM = "Mat_POI_S01_Emissive_Warm"
M_EMIT_COOL = "Mat_POI_S01_Emissive_Cool"
M_EMIT_RED = "Mat_POI_S01_Emissive_RedCross"
M_EMIT_AMBER = "Mat_POI_S01_Emissive_Amber"


def _make_builder(json_file: str) -> PoiV6Builder:
    clear_scene()
    return PoiV6Builder(os.path.join(BLD_DIR, json_file), "S01")


def _add_sign_plaque(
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
    """Closed manifold signage plaque so recalc_face_normals ALWAYS keeps the front SignAtlas face outward."""
    right, up, out_n = _face_dir_basis(face_dir)
    yaw = _face_dir_yaw(face_dir)

    # Solid backing plate behind the graphic slab (sits from -depth .. 0 along out_n)
    back_c = Vector((cx, cy, cz)) - out_n * (depth * 0.5)
    b.add_box_unity("V6_Detail_NoCol", back_c.x, back_c.y, back_c.z, width, height, depth, back_mat, rot_y_deg=yaw, bevel=0.006, vc_mode="detail")

    # Optional perimeter metal frame border
    if frame_mat:
        ft = 0.048
        fd = depth + 0.022
        fc = Vector((cx, cy, cz)) - out_n * (depth * 0.45)
        for sgn in (-1.0, 1.0):
            hp = fc + up * (sgn * (height * 0.5 + ft * 0.35))
            b.add_box_unity("V6_Detail_NoCol", hp.x, hp.y, hp.z, width + ft * 1.4, ft, fd, frame_mat, rot_y_deg=yaw, vc_mode="trim")
            vp = fc + right * (sgn * (width * 0.5 + ft * 0.35))
            b.add_box_unity("V6_Detail_NoCol", vp.x, vp.y, vp.z, ft, height + ft * 1.4, fd, frame_mat, rot_y_deg=yaw, vc_mode="trim")

    # Closed 0.028m-thick manifold SignAtlas graphic plate protruding cleanly in front of backing (0.002 .. 0.030)
    hw, hh = width * 0.5, height * 0.5
    c_b = Vector((cx, cy, cz)) + out_n * 0.002
    c_f = Vector((cx, cy, cz)) + out_n * 0.030
    u0, v0, u1, v1 = sign_atlas_uv_rect(slot_idx)

    # Emit 6 faces of a closed manifold prism directly into V6_Detail_NoCol (front uses SignAtlas UVs!)
    bkt = b._bucket("V6_Detail_NoCol")
    m_sign = bkt.mat_index(M_SIGN)
    m_edge = bkt.mat_index(back_mat)

    pts_b = [c_b - right * hw - up * hh, c_b + right * hw - up * hh, c_b + right * hw + up * hh, c_b - right * hw + up * hh]
    pts_f = [c_f - right * hw - up * hh, c_f + right * hw - up * hh, c_f + right * hw + up * hh, c_f - right * hw + up * hh]
    vb = [bkt.bm.verts.new(u2b(p.x, p.y, p.z)) for p in pts_b]
    vf = [bkt.bm.verts.new(u2b(p.x, p.y, p.z)) for p in pts_f]

    # Front face (outward normal = +out_n)
    f_front = bkt.bm.faces.new([vf[0], vf[1], vf[2], vf[3]])
    f_front.material_index = m_sign
    for idx_l, uv in enumerate(((u0, v0), (u1, v0), (u1, v1), (u0, v1))):
        f_front.loops[idx_l][bkt.uv_layer].uv = uv
        f_front.loops[idx_l][bkt.col_layer] = (0.98, 0.98, 0.96, 1.0)

    # Back face (reversed) + 4 side rims to close manifold volume cleanly
    side_quads = [
        [vb[3], vb[2], vb[1], vb[0]],
        [vb[0], vb[1], vf[1], vf[0]],
        [vb[1], vb[2], vf[2], vf[1]],
        [vb[2], vb[3], vf[3], vf[2]],
        [vb[3], vb[0], vf[0], vf[3]],
    ]
    for sq in side_quads:
        nf = bkt.bm.faces.new(sq)
        nf.material_index = m_edge
        for l in nf.loops:
            l[bkt.uv_layer].uv = (0.0, 0.0)
            l[bkt.col_layer] = (0.85, 0.85, 0.85, 1.0)


# ---------------------------------------------------------------------------
# Lightweight Standalone Prop Mesh Builder (strictly Mat_POI_S01_*)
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
            nux, nuy, nuz = -nb.x, nb.z, nb.y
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
        segs: int = 14,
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
# 10 Bespoke S01 Building Builders
# ---------------------------------------------------------------------------

def build_nahkauf_markt() -> str:
    b = _make_builder("building_nahkauf_markt.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=0.04, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_EPOXY_DARK if rid in ("market_stockroom", "cold_meat") else M_TERRAZZO,
        slab_thick=0.14,
    )
    b.build_ceilings(
        ceil_mat_fn=lambda fi, rid, rt: M_ACOUSTIC if rid in ("market_aisles", "market_checkout", "bakery_corner") else M_CONC_LIGHT,
        slab_thick=0.16,
    )

    def ext_mat(fi, rid, rt):
        return M_SANDWICH_DARK if rid in ("market_stockroom", "office_archive") else M_SANDWICH

    def win_style(fi, x, z, dr, kind):
        if kind == "WIN_SHOP" or (dr in ("E", "S") and z <= 4):
            return "storefront"
        return "industrial_grid"

    b.build_exterior_walls(
        ext_mat_fn=ext_mat,
        int_mat_fn=lambda fi, rid, rt: M_TILE if rid in ("cold_meat", "bakery_corner") else M_PUTZ_LIGHT,
        wt_ext=0.34,
        window_style_fn=win_style,
        frame_mat=M_FRAME_ANO,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_SANDWICH_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.65,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_TILE if rid in ("cold_meat", "bakery_corner") else M_PUTZ_LIGHT,
        wt_int=0.16,
        door_trim_mat=M_FRAME_ANO,
        skirting_mat=M_METAL_DARK,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_SANDWICH_DARK, parapet_h=0.55, skylights=4, glass_mat=M_GLASS)

    # Wide cantilevered steel entrance canopy along East front (x=+12.0, z=-9..+9)
    b.add_entrance_canopy(12.0, -3.0, width=11.6, depth=3.4, y_mount=3.45, face_dir="E", deck_mat=M_SANDWICH_DARK, trim_mat=M_ACC_RED, steel_mat=M_STEEL_TRUSS, posts=True)
    # Illuminated yellow retail fascia band & subtle cool under-canopy strips
    b.add_box_unity("V6_Detail_NoCol", 15.54, 3.66, -3.0, 0.08, 0.16, 11.68, M_ACC_YELLOW, bevel=0.01)
    b.add_box_unity("V6_Detail_NoCol", 13.7, 3.32, -3.0, 2.2, 0.05, 9.8, M_EMIT_WARM)
    # Prominent Nahkauf accent stripe wrapping East & South parapet fascia
    b.add_box_unity("V6_Detail_NoCol", 12.22, 4.92, 0.0, 0.08, 0.28, 18.0, M_ACC_GREEN)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 4.92, -9.22, 24.0, 0.28, 0.08, M_ACC_GREEN)
    b.add_box_unity("V6_Detail_NoCol", 12.22, 5.18, 0.0, 0.08, 0.14, 18.0, M_ACC_YELLOW)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 5.18, -9.22, 24.0, 0.14, 0.08, M_ACC_YELLOW)

    # NAHKAUF Sign (Slot 0) on East canopy fascia + secondary South storefront sign
    _add_sign_plaque(b, 15.74, 4.22, -3.0, width=6.4, height=1.25, depth=0.14, face_dir="E", slot_idx=0, frame_mat=M_METAL_DARK, back_mat=M_METAL_DARK)
    _add_sign_plaque(b, 6.0, 4.25, -9.42, width=4.6, height=0.95, depth=0.12, face_dir="S", slot_idx=0, frame_mat=M_METAL_DARK, back_mat=M_METAL_DARK)

    # Rooftop HVAC cluster
    for hx, hz in ((-3.5, -2.5), (3.8, 3.2), (7.5, -4.5)):
        b.add_rooftop_hvac(hx, hz, 4.96, size=(2.8, 1.15, 1.7), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="X")

    # NW loading ramp apron outside N door (1, 6, N) -> cell center x=-9.0, z=4.0 edge z=5.0
    b.add_exterior_stairs_or_ramp(-9.0, 6.2, width=3.2, length=2.4, y0=0.0, y1=0.0, face_dir="N", mat_name=M_CONC, rail_mat=M_ACC_YELLOW)
    b.add_box_unity("V6_HeroSolid_Col", -9.0, 0.06, 6.0, 3.6, 0.12, 2.2, M_CONC_DARK, bevel=0.02)
    b.add_box_unity("V6_Detail_NoCol", -9.0, 3.35, 6.1, 3.8, 0.18, 2.2, M_STEEL_TRUSS, bevel=0.02)

    # Visible interior wall-to-wall Warren steel trusses flush against flat ceiling (y=4.64) + acoustic ceiling grid
    b.add_steel_truss_roof(-5.0, -2.0, span_x=14.0, span_z=11.0, y_eave=4.10, rise=0.54, count=5, mat_name=M_STEEL_TRUSS, axis="X", chord_w=0.12, flat_top=True, y_top=4.64)
    b.add_interior_trusses_and_trim(0, wall_trim_mat=M_METAL_ZINC, rail_mat=M_ACC_YELLOW, ceiling_grid_mat=M_FRAME_WHITE, guardrail_h=0.92, acoustic_grid=True)
    # Recessed LED light bands in sales hall
    for lx in (-7.0, -2.5, 2.0):
        b.add_box_unity("V6_Detail_NoCol", lx, 4.56, -2.0, 0.24, 0.06, 9.6, M_EMIT_COOL)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S01_nahkauf_markt.fbx"))


def build_linden_apotheke() -> str:
    b = _make_builder("building_linden_apotheke.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=0.08, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_TERRAZZO_WARM if fi == 0 and rid == "pharmacy_sales"
            else (M_TERRAZZO_LIGHT if rid in ("pharmacy_backroom", "clinic_exam") else M_PARQUET)
        ),
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_ACOUSTIC if fi == 0 else M_PUTZ_LIGHT, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER_WARM if fi == 0 else M_PUTZ_CREAM,
        int_mat_fn=lambda fi, rid, rt: M_TILE_LIGHT if rid in ("pharmacy_backroom", "clinic_exam") else M_PUTZ_LIGHT,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if (fi == 0 and dr == "W" and kind == "WIN_SHOP") else "standard",
        frame_mat=M_FRAME_WHITE,
        sill_mat=M_PLINTH,
        lintel_mat=M_PLINTH,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_TILE_LIGHT if rid in ("pharmacy_backroom", "clinic_exam") else M_PUTZ_LIGHT,
        wt_int=0.16,
        door_trim_mat=M_WOOD_TRIM,
        skirting_mat=M_WOOD_TRIM,
    )
    # Walmdach -> V6_Roof_Hip_Col (wichtig für CheckD!)
    b.build_roof(
        "hip", M_ROOF_DARK, trim_mat=M_METAL_ZINC, gable_mat=M_CLINKER_WARM,
        overhang=0.65, pitch_deg=32.0, chimney=True, dormers=True, glass_mat=M_GLASS,
    )
    b.add_belt_cornice(3.78, M_PLINTH, proj=0.12, height=0.22, floor_idx=0)
    b.add_belt_cornice(7.52, M_METAL_ZINC, proj=0.08, height=0.14, floor_idx=1)

    # Entrance canopy on West storefront (x=-8.0) centered over door (0,3,W) -> z=0.0
    b.add_entrance_canopy(-8.0, 0.0, width=7.2, depth=1.9, y_mount=3.18, face_dir="W", deck_mat=M_METAL_DARK, trim_mat=M_ACC_RED, steel_mat=M_FRAME_WHITE, posts=False)
    b.add_box_unity("V6_Detail_NoCol", -8.95, 3.04, 0.0, 1.3, 0.04, 5.2, M_EMIT_WARM)

    # LINDEN-APOTHEKE Sign (Slot 1) + protruding 3D illuminated Red Cross!
    _add_sign_plaque(b, -10.14, 3.74, 0.0, width=4.8, height=0.94, depth=0.12, face_dir="W", slot_idx=1, frame_mat=M_ACC_RED, back_mat=M_METAL_DARK)
    _add_sign_plaque(b, -2.0, 4.38, -7.36, width=4.6, height=0.94, depth=0.12, face_dir="S", slot_idx=1, frame_mat=M_ACC_RED, back_mat=M_METAL_DARK)
    # Iconic pharmacy bracket projecting from SW corner
    b.add_box_unity("V6_Detail_NoCol", -8.62, 4.95, -5.8, 1.0, 0.10, 0.10, M_METAL_DARK)
    b.add_red_cross_3d(-9.25, 4.95, -5.8, size=1.05, depth=0.16, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(-8.26, 5.15, 2.5, size=0.85, depth=0.14, face_dir="W", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)

    b.add_interior_trusses_and_trim(0, wall_trim_mat=M_WOOD_TRIM, rail_mat=M_FRAME_WHITE, ceiling_grid_mat=M_FRAME_WHITE, guardrail_h=0.90, acoustic_grid=True)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S01_linden_apotheke.fbx"))


def build_arztpraxis_nord() -> str:
    b = _make_builder("building_arztpraxis_nord.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=0.05, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_TERRAZZO_LIGHT if rid in ("clinic_lab", "clinic_exam", "xray_room", "bathroom", "pharmacy_storage") else M_TERRAZZO,
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_ACOUSTIC, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_PUTZ_LIGHT if fi == 0 else M_PUTZ_BLUE,
        int_mat_fn=lambda fi, rid, rt: M_TILE_LIGHT if rid in ("clinic_lab", "clinic_exam", "xray_room", "bathroom") else M_PUTZ_LIGHT,
        wt_ext=0.32,
        window_style="ribbon_clinic",
        frame_mat=M_FRAME_ANO,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_FRAME_ANO,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.45,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_TILE_LIGHT if rid in ("clinic_lab", "clinic_exam", "xray_room", "bathroom") else M_PUTZ_LIGHT,
        wt_int=0.16,
        door_trim_mat=M_FRAME_ANO,
        skirting_mat=M_METAL_ZINC,
    )
    b.build_roof("flat", M_ROOF_SLATE, trim_mat=M_METAL_ZINC, gable_mat=M_PUTZ_BLUE, parapet_h=0.45, skylights=2, glass_mat=M_GLASS)

    # Modern recessed Staffelgeschoss penthouse roof box + skylights + HEPA unit
    b.add_box_unity("V6_HeroSolid_Col", 1.2, 8.65, 1.0, 9.5, 1.9, 6.8, M_SANDWICH, bevel=0.04, vc_mode="ext_wall")
    b.add_box_unity("V6_Detail_NoCol", 1.2, 9.65, 1.0, 9.8, 0.14, 7.1, M_METAL_ZINC, bevel=0.02)
    b.add_box_unity("V6_Glass_Col", -3.56, 8.65, 1.0, 0.06, 1.15, 5.4, M_GLASS_TINT)
    b.add_rooftop_hvac(-5.8, 2.5, 7.76, size=(2.2, 1.05, 1.5), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="Z")

    # Vertical anodized aluminum sun-shading louver fins on F1 West & South!
    for fz in (-2.0, -0.4, 1.2, 2.8, 4.4, 6.0):
        b.add_box_unity("V6_Detail_NoCol", -9.28, 5.75, fz, 0.28, 2.75, 0.055, M_FRAME_ANO, bevel=0.008)
    for fx in (-3.0, -1.2, 0.6, 2.4, 4.2, 6.0):
        b.add_box_unity("V6_Detail_NoCol", fx, 5.75, -7.28, 0.055, 2.75, 0.28, M_FRAME_ANO, bevel=0.008)

    # Glass entrance canopy protruding into SW cutout recess covering door (2,0,W) -> x=-5.0, z=-6.0
    b.add_entrance_canopy(-5.0, -6.0, width=3.4, depth=2.6, y_mount=3.15, face_dir="W", deck_mat=M_GLASS, trim_mat=M_FRAME_ANO, steel_mat=M_FRAME_ANO, posts=True)
    b.add_box_unity("V6_Detail_NoCol", -6.2, 3.00, -6.0, 1.8, 0.04, 2.4, M_EMIT_COOL)

    # ARZTPRAXIS Sign (Slot 2) + 3D blue/red medical cross
    _add_sign_plaque(b, -9.36, 3.85, 2.2, width=4.4, height=0.90, depth=0.12, face_dir="W", slot_idx=2, frame_mat=M_ACC_BLUE, back_mat=M_METAL_DARK)
    b.add_red_cross_3d(-9.28, 4.05, 5.4, size=0.95, depth=0.14, face_dir="W", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    _add_sign_plaque(b, 0.0, 3.85, -7.36, width=3.8, height=0.80, depth=0.10, face_dir="S", slot_idx=2, frame_mat=M_ACC_BLUE, back_mat=M_METAL_DARK)

    b.add_belt_cornice(3.80, M_METAL_ZINC, proj=0.08, height=0.14, floor_idx=0)
    b.add_interior_trusses_and_trim(0, wall_trim_mat=M_FRAME_ANO, rail_mat=M_ACC_BLUE, ceiling_grid_mat=M_FRAME_WHITE, guardrail_h=0.96, acoustic_grid=True)
    b.add_interior_trusses_and_trim(1, wall_trim_mat=M_FRAME_ANO, rail_mat=M_ACC_BLUE, ceiling_grid_mat=M_FRAME_WHITE, guardrail_h=0.96, acoustic_grid=True)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S01_arztpraxis_nord.fbx"))


def build_kfz_werkstatt() -> str:
    b = _make_builder("building_kfz_werkstatt.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=0.05, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_EPOXY if fi == 0 and rid in ("workshop_bay", "tool_cage", "oil_parts")
            else (M_TERRAZZO if rid in ("workshop_office", "master_office", "break_room") else M_EPOXY_SLATE)
        ),
        slab_thick=0.14,
    )
    # Double-height open workshop bay (x=0..5 is STAIR_VOID on F1) — omit F1 ceiling over west hall!
    dh_cells = {(1, x, z) for x in range(6) for z in range(8)}
    b.build_ceilings(
        ceil_mat_fn=lambda fi, rid, rt: M_ACOUSTIC if rid in ("workshop_office", "master_office", "break_room") else M_CONC_LIGHT,
        double_height_cells=dh_cells,
        slab_thick=0.16,
    )

    def win_style(fi, x, z, dr, kind):
        if fi == 1:
            return "clerestory_gym"
        return "industrial_grid"

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_SANDWICH_DARK if fi == 0 else M_SANDWICH_SLATE,
        int_mat_fn=lambda fi, rid, rt: M_TILE if fi == 0 else M_PUTZ_LIGHT,
        wt_ext=0.34,
        window_style_fn=win_style,
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.55,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_TILE if fi == 0 else M_PUTZ_LIGHT,
        wt_int=0.16,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_ACC_YELLOW,
    )
    b.build_roof("flat", M_ROOF_DARK, trim_mat=M_METAL_ZINC, gable_mat=M_SANDWICH_SLATE, parapet_h=0.52, skylights=0)

    # Full-length raised skylight monitor band over the 7.6m double-height hall (x=-11..+1 -> cx=-5.0)
    b.add_box_unity("V6_Detail_NoCol", -5.0, 8.02, 0.0, 3.2, 0.65, 13.0, M_METAL_DARK, bevel=0.02)
    b.add_box_unity("V6_Glass_Col", -6.62, 8.05, 0.0, 0.06, 0.56, 12.6, M_GLASS)
    b.add_box_unity("V6_Glass_Col", -3.38, 8.05, 0.0, 0.06, 0.56, 12.6, M_GLASS)
    b.add_box_unity("V6_Roof_Flat_Col", -5.0, 8.42, 0.0, 3.6, 0.14, 13.4, M_METAL_ZINC, vc_mode="roof")

    # 3 Large Sectional Workshop Doors!
    # West bay 1 (z=3, D_EXT at x=-11.0, z=-1.0) -> raised high so player walks cleanly through 1.50x2.38!
    b.add_sectional_door(-11.20, 0.0, -1.0, width=3.4, height=3.45, face_dir="W", panel_mat=M_SANDWICH_SLATE, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.76, slats=7)
    # West bay 2 (closed blind workshop door at z=+3.2; WINs removed in JSON, double-sided flush to y=0.0!)
    b.add_sectional_door(-11.20, 0.0, 3.2, width=3.4, height=3.45, face_dir="W", panel_mat=M_METAL_ZINC, frame_mat=M_ACC_YELLOW, glass_mat=None, open_fraction=0.0, slats=7, double_sided=True, wall_thick=0.34)
    # North hoftor (3,7,N -> x=-4.0, z=+8.0) -> raised high over D_EXT!
    b.add_sectional_door(-4.0, 0.0, 8.20, width=3.6, height=3.45, face_dir="N", panel_mat=M_SANDWICH_SLATE, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.76, slats=7)

    # Interior parallel-chord Warren steel trusses flush against roof underside (y=7.60), grounded by H-columns along F1 mezzanine edge (x=+1.0)!
    # Positioned strictly at solid wall piers (z=-6.0, -2.0, +2.0, +4.0, +6.0) to keep F0 D_INT doors at z=-5.0 and z=+1.0 100% clear (#241).
    b.add_steel_truss_roof(-5.0, 2.0, span_x=12.0, span_z=10.0, y_eave=6.92, rise=0.68, count=4, mat_name=M_STEEL_TRUSS, axis="X", chord_w=0.16, flat_top=True, y_top=7.60, post_positions=[-2.0, 2.0, 4.0, 6.0], support_posts_pos=True)
    b.add_steel_truss_roof(-3.0, -6.0, span_x=8.0, span_z=2.0, y_eave=6.92, rise=0.68, count=1, mat_name=M_STEEL_TRUSS, axis="X", chord_w=0.16, flat_top=True, y_top=7.60, post_positions=[-6.0], support_posts_pos=True, add_purlins=False)
    # Continuous longitudinal mezzanine header girder linking SW truss (-6.0) to main truss bank (-2.0) at x=+1.0
    b.add_beam_between_unity("V6_Detail_NoCol", (1.0, 7.52, -6.0), (1.0, 7.52, -2.0), 0.16, 0.16, M_STEEL_TRUSS)
    b.add_beam_between_unity("V6_Detail_NoCol", (1.0, 7.00, -6.0), (1.0, 7.00, -2.0), 0.14, 0.14, M_STEEL_TRUSS)
    # Overhead safety gantry sign across West yard front carrying KFZ-WERKSTATT (Slot 3)
    b.add_box_unity("V6_Detail_NoCol", -11.42, 4.18, 1.0, 0.24, 0.16, 10.6, M_STEEL_TRUSS)
    b.add_box_unity("V6_Detail_NoCol", -11.32, 3.65, -3.6, 0.16, 7.2, 0.16, M_STEEL_TRUSS)
    b.add_box_unity("V6_Detail_NoCol", -11.32, 3.65, 5.6, 0.16, 7.2, 0.16, M_STEEL_TRUSS)
    _add_sign_plaque(b, -11.68, 4.90, 1.0, width=6.0, height=1.22, depth=0.14, face_dir="W", slot_idx=3, frame_mat=M_ACC_YELLOW, back_mat=M_METAL_DARK)
    _add_sign_plaque(b, -4.0, 4.90, 8.38, width=4.6, height=0.95, depth=0.12, face_dir="N", slot_idx=3, frame_mat=M_ACC_YELLOW, back_mat=M_METAL_DARK)
    _add_sign_plaque(b, 2.0, 5.10, -8.40, width=5.2, height=1.08, depth=0.12, face_dir="S", slot_idx=3, frame_mat=M_ACC_YELLOW, back_mat=M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", 2.0, 4.18, -8.24, 18.0, 0.22, 0.08, M_ACC_RED)
    b.add_box_unity("V6_Detail_NoCol", 2.0, 3.92, -8.24, 18.0, 0.14, 0.08, M_ACC_YELLOW)
    # South service bay sectional shutter frame around D_EXT (3,0,S -> x=-4.0, z=-8.0)
    b.add_sectional_door(-4.0, 0.0, -8.20, width=3.4, height=3.40, face_dir="S", panel_mat=M_SANDWICH_SLATE, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.76, slats=7)

    # Rooftop cyclone dust extractor & exhaust stacks
    b.add_cyl_unity("V6_Detail_NoCol", 6.5, 8.95, -4.5, 0.85, 2.4, M_METAL_ZINC, segs=16)
    b.add_cyl_unity("V6_Detail_NoCol", 6.5, 7.35, -4.5, 0.85, 0.9, M_METAL_ZINC, segs=16, radius_top=0.28)
    b.add_chimney_stack(8.5, -4.5, 7.62, height=3.2, radius=0.22, mat_name=M_STEEL_TRUSS, cap_mat=M_METAL_DARK, bands_mat=M_ACC_RED)
    b.add_rooftop_hvac(5.2, 2.5, 7.76, size=(2.6, 1.05, 1.6), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK)

    # Service pit floor border frame (flush hazard yellow + dark steel rim, y=0.012)
    for sx_off in (-1.05, 1.05):
        b.add_box_unity("V6_Detail_NoCol", -4.8 + sx_off, 0.015, 3.0, 0.14, 0.03, 4.6, M_ACC_YELLOW)
    b.add_box_unity("V6_Detail_NoCol", -4.8, 0.012, 3.0, 1.96, 0.02, 4.3, M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", -4.8, 0.015, 5.25, 2.24, 0.03, 0.14, M_ACC_YELLOW)
    b.add_box_unity("V6_Detail_NoCol", -4.8, 0.015, 0.75, 2.24, 0.03, 0.14, M_ACC_YELLOW)

    b.add_belt_cornice(3.80, M_ACC_YELLOW, proj=0.07, height=0.14, floor_idx=0)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S01_kfz_werkstatt.fbx"))


def build_reihenhaus_west() -> str:
    b = _make_builder("building_reihenhaus_west.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=0.10, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_TERRAZZO_WARM if fi == 0 and rid in ("living_room", "entry_hall") else M_PARQUET,
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PUTZ_LIGHT, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER if fi == 0 else M_CLINKER_WARM,
        int_mat_fn=lambda fi, rid, rt: M_PUTZ_WARM,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if (fi == 0 and kind == "WIN_SHOP") else "standard",
        frame_mat=M_FRAME_WHITE,
        sill_mat=M_PLINTH,
        lintel_mat=M_PLINTH,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_PUTZ_WARM, wt_int=0.16, door_trim_mat=M_WOOD_TRIM, skirting_mat=M_WOOD_TRIM)

    # Satteldach -> V6_Roof_Gable_Col (wichtig für CheckD!)
    b.build_roof(
        "gable", M_ROOF_DARK, trim_mat=M_METAL_ZINC, gable_mat=M_CLINKER_WARM,
        overhang=0.45, pitch_deg=35.0, ridge_axis="X", chimney=True, dormers=True, glass_mat=M_GLASS,
    )

    # Authentic Dutch/Westphalian Treppengiebel (stepped crow-step gables) on both X ends!
    base_y = 7.20
    rise = 6.0 * math.tan(math.radians(35.0))
    steps = 5
    for end_x in (-7.0, 7.0):
        sgn_x = -1.0 if end_x < 0 else 1.0
        for s in range(steps):
            frac = s / float(steps)
            step_h = rise / float(steps)
            half_z = 6.15 * (1.0 - frac)
            sy = base_y + s * step_h
            # Thick stepped brick merlon flanking roof slope
            b.add_box_unity("V6_Roof_Gable_Col", end_x + sgn_x * 0.08, sy + step_h * 0.65, 0.0, 0.42, step_h * 1.15, max(0.9, half_z * 2.0), M_CLINKER_WARM, vc_mode="ext_wall")
            # Stone coping cap on each step shoulder
            for sz_sgn in (-1.0, 1.0):
                b.add_box_unity("V6_Detail_NoCol", end_x + sgn_x * 0.08, sy + step_h * 1.24, sz_sgn * max(0.0, half_z - 0.35), 0.50, 0.10, 0.82, M_PLINTH, bevel=0.012)
        # Peak finial stone cap
        b.add_box_unity("V6_Detail_NoCol", end_x + sgn_x * 0.08, base_y + rise + 0.55, 0.0, 0.56, 0.16, 1.15, M_PLINTH, bevel=0.02)

    b.add_belt_cornice(3.60, M_PLINTH, proj=0.11, height=0.20, floor_idx=0)
    # Classic ground-floor shop entrance canopy on West door (0,2,W -> z=-1.0)
    b.add_entrance_canopy(-7.0, -1.0, width=3.2, depth=1.35, y_mount=2.92, face_dir="W", deck_mat=M_ACC_GREEN, trim_mat=M_FRAME_WHITE, steel_mat=M_METAL_DARK, posts=False)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S01_reihenhaus_west.fbx"))


def build_efh_park() -> str:
    b = _make_builder("building_efh_park.json")
    b.build_plinth(M_CONC_WARM, bottom_y=-1.6, top_y=0.16, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_TERRAZZO_LIGHT if rid in ("bathroom", "laundry_room") else M_PARQUET_WARM,
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PUTZ_CREAM, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CONC_WARM if fi == 0 else M_PUTZ_WARM,
        int_mat_fn=lambda fi, rid, rt: M_PUTZ_CREAM,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "panoramic_tower" if (kind == "WIN_SHOP" or (dr == "N" and fi == 0)) else "standard",
        frame_mat=M_FRAME_WOOD,
        sill_mat=M_PLINTH,
        lintel_mat=M_CONC_WARM,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_PUTZ_CREAM, wt_int=0.16, door_trim_mat=M_WOOD_TRIM, skirting_mat=M_WOOD_TRIM)
    # Dark standing-seam hip roof with dormers & stone chimney
    b.build_roof(
        "hip", M_ROOF, trim_mat=M_METAL_DARK, gable_mat=M_PUTZ_WARM,
        overhang=0.72, pitch_deg=29.0, chimney=True, dormers=True, glass_mat=M_GLASS,
    )
    b.add_belt_cornice(3.68, M_PUTZ_LIGHT, proj=0.12, height=0.18, floor_idx=0)

    # Attached Glazed Wintergarten / Conservatory Pavilion in the NE L-cutout (x=4..8, z=2..6)!
    wg_x0, wg_x1, wg_z0, wg_z1 = 4.05, 7.95, 2.05, 5.95
    wg_cx, wg_cz = 0.5 * (wg_x0 + wg_x1), 0.5 * (wg_z0 + wg_z1)
    wg_w, wg_d = wg_x1 - wg_x0, wg_z1 - wg_z0
    # Warm oak deck floor + deep plinth
    b.add_box_unity("V6_Plinth_Col", wg_cx, -0.78, wg_cz, wg_w, 1.56, wg_d, M_CONC_WARM, vc_mode="plinth")
    b.add_box_unity("V6_Floor_Col", wg_cx, 0.02, wg_cz, wg_w, 0.06, wg_d, M_PARQUET_WARM, vc_mode="floor")
    # Slim masonry knee walls (E & N edges, leave W side open to door (5,4,E)!)
    b.add_box_unity("V6_Detail_NoCol", wg_x1 - 0.09, 0.34, wg_cz, 0.18, 0.62, wg_d, M_CONC_WARM, bevel=0.015)
    b.add_box_unity("V6_Detail_NoCol", wg_cx, 0.34, wg_z1 - 0.09, wg_w, 0.62, 0.18, M_CONC_WARM, bevel=0.015)
    # Glass walls + thin anodized steel frames (intact -> V6_Glass_Col)
    b.add_box_unity("V6_Glass_Col", wg_x1 - 0.06, 1.72, wg_cz, 0.04, 2.15, wg_d - 0.16, M_GLASS)
    b.add_box_unity("V6_Glass_Col", wg_cx, 1.72, wg_z1 - 0.06, wg_w - 0.16, 2.15, 0.04, M_GLASS)
    for mx in (wg_x0 + 0.06, wg_cx - 0.95, wg_cx, wg_cx + 0.95, wg_x1 - 0.06):
        b.add_box_unity("V6_Detail_NoCol", mx, 1.72, wg_z1 - 0.06, 0.08, 2.24, 0.10, M_FRAME_ANO)
        b.add_beam_between_unity("V6_Detail_NoCol", (mx, 3.30, wg_z0), (mx, 2.84, wg_z1), 0.07, 0.09, M_FRAME_ANO)
    for mz in (wg_z0 + 0.06, wg_cz, wg_z1 - 0.06):
        b.add_box_unity("V6_Detail_NoCol", wg_x1 - 0.06, 1.72, mz, 0.10, 2.24, 0.08, M_FRAME_ANO)
    # Sloped conservatory glass lean-to roof
    b.add_box_unity("V6_Glass_Col", wg_cx, 3.08, wg_cz, wg_w + 0.12, 0.04, math.hypot(wg_d + 0.12, 0.46), M_GLASS, rot_x_deg=6.6)
    b.add_box_unity("V6_Detail_NoCol", wg_cx, 2.84, wg_z1 - 0.05, wg_w + 0.16, 0.12, 0.14, M_FRAME_ANO)

    # Entrance canopy on South front door (3,0,S -> x=-1.0, z=-6.0)
    b.add_entrance_canopy(-1.0, -6.0, width=2.8, depth=1.5, y_mount=2.95, face_dir="S", deck_mat=M_WOOD_TRIM, trim_mat=M_METAL_DARK, steel_mat=M_METAL_DARK, posts=True)
    b.add_downspouts(M_METAL_DARK)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S01_efh_park.fbx"))


def build_garagenhof_sw() -> str:
    b = _make_builder("building_garagenhof_sw.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=0.05, outset=0.0)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_EPOXY_DARK, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CONC_LIGHT, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CONC,
        int_mat_fn=lambda fi, rid, rt: M_CONC_LIGHT,
        wt_ext=0.32,
        window_style="industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_CONC_DARK,
        lintel_mat=M_CONC_DARK,
        glass_mat=M_GLASS_FROST,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.52,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_CONC_LIGHT, wt_int=0.18, door_trim_mat=M_METAL_DARK, skirting_mat=M_ACC_YELLOW)
    b.build_roof("flat", M_ROOF_DARK, trim_mat=M_METAL_ZINC, gable_mat=M_CONC_DARK, parapet_h=0.48)

    # 5 distinct ribbed metal garage tilt/sectional doors (varied open heights; D_EXT doors raised clear >= 2.5m!)
    # West D_EXT (0,1,W) -> x=-8.0, z=-2.0 (raised clear!)
    b.add_sectional_door(-8.20, 0.0, -2.0, width=2.8, height=3.20, face_dir="W", panel_mat=M_METAL_ZINC, frame_mat=M_METAL_DARK, open_fraction=0.79, slats=6)
    # South D_EXT (3,0,S) -> x=-1.0, z=-5.0 (raised clear!)
    b.add_sectional_door(-1.0, 0.0, -5.20, width=3.0, height=3.20, face_dir="S", panel_mat=M_SANDWICH_SLATE, frame_mat=M_METAL_DARK, open_fraction=0.79, slats=6)
    # North D_EXT (3,4,N) -> x=-1.0, z=+5.0 (raised clear!)
    b.add_sectional_door(-1.0, 0.0, 5.20, width=3.0, height=3.20, face_dir="N", panel_mat=M_METAL_ZINC, frame_mat=M_METAL_DARK, open_fraction=0.79, slats=6)
    # Blind garage row bays strictly closed flush to y=0.0, double-sided (WIN removed in JSON!)
    b.add_sectional_door(-5.2, 0.0, 5.20, width=2.8, height=2.95, face_dir="N", panel_mat=M_SANDWICH_SLATE, frame_mat=M_ACC_YELLOW, glass_mat=None, open_fraction=0.0, slats=6, double_sided=True, wall_thick=0.32)
    b.add_sectional_door(2.8, 0.0, 5.20, width=2.8, height=2.95, face_dir="N", panel_mat=M_METAL_DARK, frame_mat=M_METAL_ZINC, glass_mat=None, open_fraction=0.0, slats=6, double_sided=True, wall_thick=0.32)

    # Heavy concrete lintel band & bay pilasters
    b.add_belt_cornice(3.45, M_CONC_DARK, proj=0.09, height=0.30, floor_idx=0)
    # Prominent vertical concrete bay divider pilasters & yellow safety bollards on South/North aprons
    for bx in (-7.9, -4.0, 0.0, 4.0, 7.9):
        b.add_box_unity("V6_Detail_NoCol", bx, 1.75, -5.18, 0.36, 3.50, 0.24, M_CONC_DARK, bevel=0.02)
        b.add_box_unity("V6_Detail_NoCol", bx, 1.75, 5.18, 0.36, 3.50, 0.24, M_CONC_DARK, bevel=0.02)
    for sx_b in (-2.75, 0.75):
        b.add_cyl_unity("V6_Detail_NoCol", sx_b, 0.45, -5.58, 0.09, 0.90, M_ACC_YELLOW, segs=10)
        b.add_cyl_unity("V6_Detail_NoCol", sx_b, 0.80, -5.58, 0.095, 0.14, M_METAL_DARK, segs=10)
    # Rooftop ventilation cowls
    for vx in (-4.5, 0.0, 4.5):
        b.add_cyl_unity("V6_Detail_NoCol", vx, 4.18, 0.0, 0.22, 0.56, M_METAL_ZINC, segs=10)
        b.add_cyl_unity("V6_Detail_NoCol", vx, 4.50, 0.0, 0.34, 0.10, M_METAL_DARK, segs=10)
    # Interior steel roof purlins visible overhead
    for px in (-6.0, -3.0, 0.0, 3.0, 6.0):
        b.add_beam_between_unity("V6_Detail_NoCol", (px, 3.48, -4.6), (px, 3.48, 4.6), 0.14, 0.22, M_STEEL_TRUSS)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S01_garagenhof_sw.fbx"))


def build_sanitaetszelt_sued() -> str:
    b = _make_builder("building_sanitaetsstation_sued.json")
    # Thin mobile plastic flooring pad (NO stone house plinth!)
    b.build_plinth(M_EPOXY_SLATE, bottom_y=-1.4, top_y=0.01, outset=0.0)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_EPOXY_SLATE, slab_thick=0.08)
    # No rigid acoustic ceiling — players look straight up into aluminum tent ribs & pitched canvas!
    b.build_ceilings(omit_top_ceiling=True)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_TENT if rid in ("triage_ward", "isolation_room") else M_TENT_LIGHT,
        int_mat_fn=lambda fi, rid, rt: M_TENT_CREAM,
        wt_ext=0.09,
        window_style="tent_flap",
        frame_mat=M_METAL_ZINC,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_METAL_ZINC,
        glass_mat=M_GLASS_FROST,
        wood_board_mat=M_TENT,
        corner_pilasters=False,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_TENT_CREAM, wt_int=0.06, door_trim_mat=M_METAL_ZINC)

    # Clean 2-part overlapping coupled DRK/THW SG50 + SG30 marquee roof (zero triangular transition gap!)
    b.build_roof(
        "tent", M_TENT, trim_mat=M_METAL_ZINC, gable_mat=M_TENT_LIGHT, overhang=0.24,
        rect_overrides=[(-8.0, 8.0, -6.0, 4.0, 4.0), (-6.35, 4.35, 1.2, 6.05, 4.0)],
    )
    # Sealed olive-canvas ridge saddle bridge closing the junction seam between SG30 annex and SG50 main roof
    b.add_box_unity("V6_Roof_Tent_Col", -1.0, 4.18, 3.85, 10.6, 0.56, 1.65, M_TENT, vc_mode="roof")
    b.add_box_unity("V6_Roof_Tent_Col", -1.0, 4.48, 3.35, 10.2, 0.52, 1.55, M_TENT, rot_x_deg=18.0, vc_mode="roof")

    # Prominent external wall poles + guy ropes & pegs around full perimeter, plus roof-conforming inner trusses!
    # Main tent roof has hip inset 3.8m from X=±8 -> roof peak spans x=-4.2..+4.2; explicit X-aligned inner A-trusses tucked under canvas!
    for tx in (-3.6, -1.2, 1.2, 3.6):
        b.add_beam_between_unity("V6_Detail_NoCol", (tx, 3.86, -6.0), (tx, 6.42, -1.0), 0.06, 0.06, M_METAL_ZINC)
        b.add_beam_between_unity("V6_Detail_NoCol", (tx, 3.86, 4.0), (tx, 6.42, -1.0), 0.06, 0.06, M_METAL_ZINC)
        b.add_beam_between_unity("V6_Detail_NoCol", (tx, 3.86, -6.0), (tx, 3.86, 4.0), 0.05, 0.05, M_METAL_ZINC)
    for tx in (-8.16, -5.6, -2.8, 0.0, 2.8, 5.6, 8.16):
        for ez in (-6.16, 4.16):
            b.add_cyl_unity("V6_Detail_NoCol", tx, 1.93, ez, 0.048, 3.86, M_METAL_ZINC, segs=8)
    for sgn_x in (-1.0, 1.0):
        for sgn_z in (-1.0, 1.0):
            p_top = (sgn_x * 8.16, 3.86, -1.0 + sgn_z * 5.16)
            # Route NE corner guy rope eastward (clear of annex East D_EXT (5,5,E) approach along z=5.0)
            if sgn_x > 0 and sgn_z > 0:
                p_peg = (sgn_x * 9.55, 0.0, -1.0 + sgn_z * 5.16)
            else:
                p_peg = (sgn_x * 8.16, 0.0, -1.0 + sgn_z * 6.55)
            b.add_beam_between_unity("V6_Detail_NoCol", p_top, p_peg, 0.02, 0.02, M_METAL_DARK)
            b.add_cyl_unity("V6_Detail_NoCol", p_peg[0], 0.14, p_peg[2], 0.03, 0.30, M_METAL_ZINC, segs=6)
    # Visible ridge beam & eave purlin bars along main SG50 marquee (exact hip ridge length!)
    b.add_cyl_unity("V6_Detail_NoCol", 0.0, 6.42, -1.0, 0.065, 7.6, M_METAL_ZINC, segs=10, rot_z_deg=90.0)
    for ez in (-6.18, 4.18):
        b.add_cyl_unity("V6_Detail_NoCol", 0.0, 3.88, ez, 0.055, 16.4, M_METAL_ZINC, segs=10, rot_z_deg=90.0)
    # Coupled SG30 annex inner trusses (hip inset ~1.73m from X=-6.35..+4.35 -> keep width tucked)
    b.add_tent_structure(-1.0, 4.9, width=6.6, depth=2.1, y_base=0.0, eave_h=3.86, ridge_h=4.92, alu_mat=M_METAL_ZINC, rope_mat=M_METAL_DARK, pegs=False)
    # Olive-green ground mud-skirt flap around tent base, cleanly notched at every exterior vestibule opening!
    # South wall (z=-6.08): D_EXT F0(4,0,S) spans x=[+0.18..+1.82] -> split into left [-8.10..+0.18] and right [+1.82..+8.10]
    b.add_box_unity("V6_Detail_NoCol", -3.96, 0.22, -6.08, 8.28, 0.44, 0.06, M_ACC_GREEN)
    b.add_box_unity("V6_Detail_NoCol", 4.96, 0.22, -6.08, 6.28, 0.44, 0.06, M_ACC_GREEN)
    # North main-tent shoulders (z=+4.08): annex occupies x=[-6.0..+4.0], so skirt only flanks [-8.10..-6.00] and [+4.00..+8.10]
    b.add_box_unity("V6_Detail_NoCol", -7.05, 0.22, 4.08, 2.10, 0.44, 0.06, M_ACC_GREEN)
    b.add_box_unity("V6_Detail_NoCol", 6.05, 0.22, 4.08, 4.10, 0.44, 0.06, M_ACC_GREEN)
    # West wall (x=-8.08): no exterior doors
    b.add_box_unity("V6_Detail_NoCol", -8.08, 0.22, -1.0, 0.06, 0.44, 10.20, M_ACC_GREEN)
    # East wall (x=+8.08): D_EXT F0(7,3,E) spans z=[+0.18..+1.82] -> split into south [-6.10..+0.18] and north [+1.82..+4.10]
    b.add_box_unity("V6_Detail_NoCol", 8.08, 0.22, -2.96, 0.06, 0.44, 6.28, M_ACC_GREEN)
    b.add_box_unity("V6_Detail_NoCol", 8.08, 0.22, 2.96, 0.06, 0.44, 2.28, M_ACC_GREEN)

    # Entrance airlock vestibule frame (East D_EXT at x=+8.0, z=+1.0)
    b.add_box_unity("V6_Detail_NoCol", 8.85, 2.86, 1.0, 1.75, 0.16, 2.55, M_TENT, bevel=0.01)
    for sz in (-0.12, 2.12):
        b.add_cyl_unity("V6_Detail_NoCol", 9.55, 1.43, sz, 0.05, 2.86, M_METAL_ZINC, segs=8)
    # Crisp 3D red crosses mounted on canvas faces
    b.add_red_cross_3d(8.14, 3.15, -3.2, size=1.20, depth=0.08, face_dir="E", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(-8.14, 2.85, -1.0, size=1.20, depth=0.08, face_dir="W", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(-1.0, 2.95, -6.16, size=1.25, depth=0.08, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)

    # SANITAET (Slot 4) + NOTAUFNAHME (Slot 7) enamel signs on East, South & North frames
    _add_sign_plaque(b, 9.74, 3.30, 1.0, width=3.1, height=0.72, depth=0.08, face_dir="E", slot_idx=4, frame_mat=M_ACC_YELLOW, back_mat=M_METAL_DARK)
    _add_sign_plaque(b, -4.2, 3.15, -6.34, width=3.2, height=0.72, depth=0.08, face_dir="S", slot_idx=4, frame_mat=M_ACC_YELLOW, back_mat=M_METAL_DARK)
    _add_sign_plaque(b, -1.0, 3.35, 6.28, width=3.1, height=0.72, depth=0.08, face_dir="N", slot_idx=7, frame_mat=M_ACC_RED, back_mat=M_METAL_DARK)

    # Overhead hanging mobile work-light bar inside main ward
    for lx in (-4.0, 0.0, 4.0):
        b.add_box_unity("V6_Detail_NoCol", lx, 3.72, -1.0, 0.16, 0.06, 2.4, M_EMIT_WARM)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S01_sanitaetszelt_sued.fbx"))


def build_wachposten_so() -> str:
    b = _make_builder("building_wachposten_so.json")
    b.build_plinth(M_CONC_DARK, bottom_y=-1.6, top_y=0.08, outset=0.0)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_EPOXY, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CONC_LIGHT, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CONC,
        int_mat_fn=lambda fi, rid, rt: M_CONC_LIGHT,
        wt_ext=0.38,
        window_style_fn=lambda fi, x, z, dr, kind: "bunker_slit" if dr in ("E", "N") else "industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_CONC_DARK,
        lintel_mat=M_CONC_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.65,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_CONC_LIGHT, wt_int=0.18, door_trim_mat=M_METAL_DARK, skirting_mat=M_ACC_YELLOW)
    b.build_roof("flat", M_ROOF_DARK, trim_mat=M_METAL_DARK, gable_mat=M_CONC_DARK, parapet_h=0.58)

    # Heavy far-cantilevering security checkpoint steel canopy extending 4.2m southward!
    b.add_entrance_canopy(0.0, -5.0, width=14.6, depth=4.2, y_mount=3.55, face_dir="S", deck_mat=M_METAL_DARK, trim_mat=M_ACC_YELLOW, steel_mat=M_STEEL_TRUSS, posts=True)
    # Yellow-black hazard warning crash collars on canopy steel posts & plinth corners!
    for px in (-7.06, 7.06):
        for bi in range(4):
            mat_b = M_ACC_YELLOW if bi % 2 == 0 else M_METAL_DARK
            b.add_box_unity("V6_Detail_NoCol", px, 0.20 + bi * 0.26, -9.04, 0.24, 0.24, 0.24, mat_b)
    # Horizontal black/yellow hazard stripe bar along South parapet base (skip D_EXT (1,0,S) at x=-4.0!)
    for si in range(7):
        sx = -6.0 + si * 2.0
        if abs(sx - (-4.0)) < 1.1:
            continue
        mat_s = M_ACC_YELLOW if si % 2 == 0 else M_METAL_DARK
        b.add_box_unity("V6_Detail_NoCol", sx, 0.34, -5.24, 1.98, 0.24, 0.06, mat_s)

    # Protruding armored tinted-glass observation bay (Beobachtungskanzel) on South-East corner!
    b.add_box_unity("V6_HeroSolid_Col", 4.8, 0.55, -5.65, 3.2, 1.10, 1.30, M_CONC_DARK, bevel=0.04)
    b.add_box_unity("V6_Glass_Col", 4.8, 1.85, -6.28, 2.95, 1.35, 0.05, M_GLASS_TINT)
    b.add_box_unity("V6_Glass_Col", 3.30, 1.85, -5.65, 0.05, 1.35, 1.15, M_GLASS_TINT)
    b.add_box_unity("V6_Glass_Col", 6.30, 1.85, -5.65, 0.05, 1.35, 1.15, M_GLASS_TINT)
    b.add_box_unity("V6_Detail_NoCol", 4.8, 2.60, -5.65, 3.4, 0.16, 1.50, M_METAL_DARK, bevel=0.02)

    # Rooftop communications antenna mast & amber strobe beacons!
    b.add_cyl_unity("V6_Detail_NoCol", 4.2, 6.20, 2.2, 0.06, 3.6, M_METAL_ZINC, segs=8)
    b.add_box_unity("V6_Detail_NoCol", 4.2, 7.65, 2.2, 1.4, 0.06, 0.06, M_METAL_DARK)
    b.add_cyl_unity("V6_Detail_NoCol", 4.2, 8.15, 2.2, 0.10, 0.22, M_EMIT_AMBER, segs=10)
    b.add_cyl_unity("V6_Detail_NoCol", -6.5, 4.02, -9.15, 0.11, 0.20, M_EMIT_AMBER, segs=10)
    b.add_cyl_unity("V6_Detail_NoCol", 6.5, 4.02, -9.15, 0.11, 0.20, M_EMIT_AMBER, segs=10)

    # WACHPOSTEN Sign (Slot 6) on South canopy fascia
    _add_sign_plaque(b, 0.0, 4.05, -9.54, width=5.4, height=1.08, depth=0.14, face_dir="S", slot_idx=6, frame_mat=M_METAL_DARK, back_mat=M_METAL_DARK)
    b.add_downspouts(M_METAL_DARK)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S01_wachposten_so.fbx"))


def build_trafo_nordost() -> str:
    b = _make_builder("building_trafo_nordost.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=0.12, outset=0.0)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_EPOXY_SLATE, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CONC, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER_DARK,
        int_mat_fn=lambda fi, rid, rt: M_CONC,
        wt_ext=0.36,
        window_style="industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_PLINTH,
        lintel_mat=M_CONC_DARK,
        glass_mat=M_GLASS_FROST,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_CONC, wt_int=0.20, door_trim_mat=M_METAL_DARK, skirting_mat=M_ACC_YELLOW)

    # Pultdach -> V6_Roof_Shed_Col!
    b.build_roof("shed", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_CLINKER_DARK, overhang=0.45, pitch_deg=9.0, ridge_axis="X")

    # Tall vertical steel ventilation louver banks (West, South — cleanly clear of window (1,0,S)!)
    for lz in (-2.5, 1.0):
        b.add_box_unity("V6_Detail_NoCol", -6.22, 3.05, lz, 0.14, 2.8, 2.2, M_METAL_DARK, bevel=0.015)
        for li in range(8):
            b.add_box_unity("V6_Detail_NoCol", -6.28, 1.9 + li * 0.32, lz, 0.10, 0.08, 2.05, M_METAL_ZINC, rot_z_deg=25.0)
    b.add_box_unity("V6_Detail_NoCol", -3.0, 4.18, -5.22, 3.2, 1.45, 0.14, M_METAL_DARK, bevel=0.015)
    for li in range(5):
        b.add_box_unity("V6_Detail_NoCol", -3.0, 3.60 + li * 0.28, -5.28, 3.0, 0.08, 0.10, M_METAL_ZINC, rot_x_deg=-25.0)
    b.add_box_unity("V6_Detail_NoCol", 3.2, 3.55, -5.22, 2.2, 2.1, 0.14, M_METAL_DARK, bevel=0.015)
    for li in range(6):
        b.add_box_unity("V6_Detail_NoCol", 3.2, 2.80 + li * 0.28, -5.28, 2.05, 0.08, 0.10, M_METAL_ZINC, rot_x_deg=-25.0)

    # Heavy double-leaf transformer steel door frame surrounding North D_EXT (0,4,N -> x=-5.0, z=+5.0)
    b.add_box_unity("V6_Detail_NoCol", -5.92, 1.65, 5.24, 0.18, 3.3, 0.14, M_ACC_YELLOW)
    b.add_box_unity("V6_Detail_NoCol", -4.08, 1.65, 5.24, 0.18, 3.3, 0.14, M_ACC_YELLOW)
    b.add_box_unity("V6_Detail_NoCol", -5.0, 3.25, 5.26, 2.15, 0.22, 0.18, M_METAL_DARK)

    # Rooftop porcelain HV insulator bushings & overhead busbars!
    roof_y = 5.20 + 0.85
    for rx in (-4.0, -2.0, 0.0):
        b.add_box_unity("V6_Detail_NoCol", rx, roof_y + 0.28, 1.5, 0.36, 0.56, 2.4, M_STEEL_TRUSS)
        for rz in (0.7, 1.5, 2.3):
            b.add_cyl_unity("V6_Detail_NoCol", rx, roof_y + 1.05, rz, 0.14, 1.05, M_FRAME_WHITE, segs=12, radius_top=0.09)
            for ri in range(4):
                b.add_cyl_unity("V6_Detail_NoCol", rx, roof_y + 0.72 + ri * 0.20, rz, 0.22 - ri * 0.015, 0.055, M_FRAME_WHITE, segs=12)
            b.add_cyl_unity("V6_Detail_NoCol", rx, roof_y + 1.62, rz, 0.07, 0.18, M_METAL_ZINC, segs=8)
    b.add_industrial_pipes([(-4.0, roof_y + 1.65, 0.7), (0.0, roof_y + 1.65, 0.7)], radius=0.03, mat_name=M_METAL_ZINC)
    b.add_industrial_pipes([(-4.0, roof_y + 1.65, 2.3), (0.0, roof_y + 1.65, 2.3)], radius=0.03, mat_name=M_METAL_ZINC)

    # Interior overhead galvanized cable trays at y=4.45m
    b.add_box_unity("V6_Detail_NoCol", -2.5, 4.45, 0.0, 0.55, 0.10, 9.2, M_METAL_ZINC)
    b.add_box_unity("V6_Detail_NoCol", 2.0, 4.45, 1.2, 5.2, 0.10, 0.45, M_METAL_ZINC)

    # STADTWERKE Sign (Slot 5) on East front, South wall & North gate warning plaque
    _add_sign_plaque(b, 6.38, 3.85, 0.0, width=4.4, height=0.92, depth=0.12, face_dir="E", slot_idx=5, frame_mat=M_ACC_YELLOW, back_mat=M_METAL_DARK)
    _add_sign_plaque(b, 0.0, 4.15, -5.36, width=4.0, height=0.82, depth=0.12, face_dir="S", slot_idx=5, frame_mat=M_ACC_YELLOW, back_mat=M_METAL_DARK)
    _add_sign_plaque(b, -2.6, 3.95, 5.36, width=3.4, height=0.72, depth=0.10, face_dir="N", slot_idx=5, frame_mat=M_ACC_YELLOW, back_mat=M_METAL_DARK)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S01_trafo_nordost.fbx"))


# ---------------------------------------------------------------------------
# 5 Bespoke S01 Hero Interior Props (ONLY Mat_POI_S01_*)
# ---------------------------------------------------------------------------

def build_prop_cooler_island() -> str:
    clear_scene()
    p = _PropBuilder("Prop_CoolerIsland")
    # Dark kick plinth
    p.box(0.0, 0.06, 0.0, 2.74, 0.12, 1.04, M_METAL_DARK)
    # Brushed metal lower body + end compressor louver caps
    p.box(0.0, 0.46, 0.0, 2.80, 0.68, 1.10, M_SANDWICH, bevel=0.015)
    p.box(0.0, 0.68, 0.56, 2.78, 0.10, 0.03, M_ACC_RED)
    p.box(0.0, 0.68, -0.56, 2.78, 0.10, 0.03, M_ACC_RED)
    p.box(0.0, 0.54, 0.56, 2.78, 0.06, 0.03, M_ACC_YELLOW)
    p.box(0.0, 0.54, -0.56, 2.78, 0.06, 0.03, M_ACC_YELLOW)
    # Recessed chilled well tray + divider fins
    p.box(0.0, 0.81, 0.0, 2.52, 0.04, 0.88, M_TILE_LIGHT)
    for dx in (-0.65, 0.0, 0.65):
        p.box(dx, 0.88, 0.0, 0.03, 0.14, 0.86, M_METAL_ZINC)
    # Glass sneeze guard rim & sliding lids
    p.box(0.0, 0.96, 0.44, 2.66, 0.24, 0.03, M_GLASS, bucket="V6_Glass_Col")
    p.box(0.0, 0.96, -0.44, 2.66, 0.24, 0.03, M_GLASS, bucket="V6_Glass_Col")
    p.box(0.0, 1.08, 0.0, 2.66, 0.03, 0.88, M_GLASS, bucket="V6_Glass_Col")
    # Overhead promotional rail & cool LED tube
    for sx in (-1.28, 1.28):
        p.box(sx, 1.38, 0.0, 0.05, 0.72, 0.05, M_METAL_ZINC)
    p.box(0.0, 1.72, 0.0, 2.68, 0.06, 0.18, M_METAL_DARK)
    p.box(0.0, 1.68, 0.0, 2.54, 0.03, 0.08, M_EMIT_COOL)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S01_CoolerIsland.fbx"))


def build_prop_car_lift() -> str:
    clear_scene()
    p = _PropBuilder("Prop_CarLift2Post")
    for sgn in (-1.0, 1.0):
        px = sgn * 1.48
        # Heavy bolted steel base plate
        p.box(px, 0.03, 0.0, 0.56, 0.06, 0.62, M_METAL_DARK)
        # Main H-column post
        p.box(px, 1.72, 0.0, 0.26, 3.32, 0.28, M_ACC_BLUE, bevel=0.012)
        # Lift carriage block at waist/lift height
        cy = 0.72
        p.box(px - sgn * 0.14, cy, 0.0, 0.16, 0.62, 0.34, M_METAL_DARK)
        # Twin telescoping yellow swing arms + rubber lifting pads
        for sz in (-1.0, 1.0):
            ax = px - sgn * 0.52
            az = sz * 0.42
            p.box(ax, cy - 0.18, az, 0.88, 0.075, 0.09, M_ACC_YELLOW, rot_y=sgn * sz * 26.0)
            p.cyl(ax - sgn * 0.36, cy - 0.11, az + sz * 0.18, 0.085, 0.06, M_METAL_DARK, segs=12)
    # Overhead equalizer bridge beam
    p.box(0.0, 3.40, 0.0, 3.24, 0.16, 0.20, M_METAL_DARK, bevel=0.01)
    # Hydraulic control box on right column
    p.box(1.68, 1.28, 0.0, 0.20, 0.42, 0.24, M_METAL_ZINC)
    p.box(1.78, 1.38, 0.0, 0.04, 0.08, 0.08, M_ACC_RED)
    p.cyl(1.68, 0.62, 0.16, 0.07, 0.96, M_METAL_DARK, segs=10)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S01_CarLift2Post.fbx"))


def build_prop_apothecary_wall() -> str:
    clear_scene()
    p = _PropBuilder("Prop_ApothecaryWall")
    # Oak cabinet base plinth & carcass
    p.box(0.0, 0.05, 0.0, 2.60, 0.10, 0.58, M_METAL_DARK)
    p.box(0.0, 0.62, 0.0, 2.60, 1.04, 0.58, M_WOOD_TRIM, bevel=0.01)
    # Worktop slab
    p.box(0.0, 1.16, 0.02, 2.64, 0.05, 0.64, M_PUTZ_LIGHT, bevel=0.008)
    # 6x5 classic apothecary beveled drawers with dark brass-look pulls
    for row in range(5):
        dy = 0.22 + row * 0.19
        for col in range(6):
            dx = -1.04 + col * 0.416
            p.box(dx, dy, 0.295, 0.37, 0.155, 0.03, M_PUTZ_CREAM, bevel=0.004)
            p.box(dx, dy + 0.01, 0.318, 0.08, 0.024, 0.02, M_METAL_DARK, bevel=0.002)
    # Upper illuminated glass display vitrine shelving
    p.box(0.0, 1.78, -0.14, 2.60, 1.20, 0.34, M_WOOD_TRIM, bevel=0.01)
    p.box(0.0, 1.78, -0.28, 2.44, 1.08, 0.04, M_PUTZ_LIGHT)
    for sy in (1.52, 1.84, 2.16):
        p.box(0.0, sy, -0.12, 2.46, 0.025, 0.28, M_GLASS, bucket="V6_Glass_Col")
    p.box(0.0, 1.78, 0.035, 2.46, 1.08, 0.025, M_GLASS, bucket="V6_Glass_Col")
    p.box(0.0, 2.34, -0.10, 2.42, 0.03, 0.08, M_EMIT_WARM)
    # Crown molding
    p.box(0.0, 2.42, -0.12, 2.68, 0.09, 0.40, M_WOOD_TRIM, bevel=0.012)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S01_ApothecaryWall.fbx"))


def build_prop_exam_table_desk() -> str:
    clear_scene()
    p = _PropBuilder("Prop_ExamTableDesk")
    # Examination table frame (left side x=-0.42)
    for sx in (-0.84, -0.02):
        for sz in (-0.28, 0.28):
            p.cyl(sx, 0.34, sz, 0.032, 0.68, M_FRAME_WHITE, segs=10)
    p.box(-0.43, 0.36, 0.0, 0.90, 0.06, 0.54, M_FRAME_WHITE)
    # Main blue medical cushion + angled backrest
    p.box(-0.55, 0.72, 0.0, 1.15, 0.09, 0.66, M_ACC_BLUE, bevel=0.02)
    p.box(0.24, 0.88, 0.0, 0.62, 0.09, 0.66, M_ACC_BLUE, rot_z=28.0, bevel=0.02)
    # Paper roll at headrest
    p.cyl(0.50, 1.02, 0.0, 0.05, 0.58, M_FRAME_WHITE, segs=12, rot_x=90.0)
    # Pull-out patient step stool
    p.box(-0.43, 0.16, 0.48, 0.52, 0.04, 0.28, M_METAL_DARK)
    # Rolling diagnostic console + glowing monitor (right/front side)
    p.box(0.88, 0.42, 0.25, 0.56, 0.78, 0.48, M_FRAME_WHITE, bevel=0.012)
    p.box(0.88, 0.84, 0.25, 0.62, 0.04, 0.52, M_METAL_ZINC)
    p.box(0.88, 1.06, 0.14, 0.44, 0.30, 0.04, M_METAL_DARK)
    p.box(0.88, 1.06, 0.165, 0.39, 0.25, 0.015, M_EMIT_COOL)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S01_ExamTableDesk.fbx"))


def build_prop_transformer_unit() -> str:
    clear_scene()
    p = _PropBuilder("Prop_TransformerUnit")
    # Heavy concrete mounting skid + steel rails
    p.box(0.0, 0.08, 0.0, 1.92, 0.16, 1.38, M_CONC_DARK, bevel=0.015)
    # Main oil-filled steel tank
    p.box(0.0, 0.88, 0.0, 1.32, 1.44, 0.96, M_METAL_DARK, bevel=0.02)
    # Dense vertical cooling radiator fins on both X sides
    for sgn in (-1.0, 1.0):
        for fi in range(7):
            fz = -0.36 + fi * 0.12
            p.box(sgn * 0.79, 0.90, fz, 0.24, 1.12, 0.032, M_METAL_ZINC)
    # Cylindrical oil conservator drum on top-back
    p.cyl(0.0, 1.88, -0.32, 0.20, 1.18, M_METAL_ZINC, segs=14, rot_z=90.0)
    for sx in (-0.36, 0.36):
        p.box(sx, 1.72, -0.32, 0.05, 0.24, 0.06, M_METAL_DARK)
    # 3 ribbed porcelain white HV bushings!
    for bx in (-0.38, 0.0, 0.38):
        p.cyl(bx, 1.92, 0.18, 0.075, 0.68, M_FRAME_WHITE, segs=12, radius_top=0.05)
        for ri in range(4):
            p.cyl(bx, 1.72 + ri * 0.13, 0.18, 0.125 - ri * 0.008, 0.035, M_FRAME_WHITE, segs=12)
        p.cyl(bx, 2.30, 0.18, 0.035, 0.12, M_METAL_ZINC, segs=8)
    # Yellow HV warning plate on front tank face
    p.box(0.0, 1.10, 0.495, 0.34, 0.28, 0.02, M_ACC_YELLOW)
    p.box(0.0, 1.10, 0.508, 0.08, 0.18, 0.01, M_METAL_DARK)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S01_TransformerUnit.fbx"))


def main() -> None:
    os.makedirs(OUT_DIR, exist_ok=True)
    exported = [
        build_nahkauf_markt(),
        build_linden_apotheke(),
        build_arztpraxis_nord(),
        build_kfz_werkstatt(),
        build_reihenhaus_west(),
        build_efh_park(),
        build_garagenhof_sw(),
        build_sanitaetszelt_sued(),
        build_wachposten_so(),
        build_trafo_nordost(),
        build_prop_cooler_island(),
        build_prop_car_lift(),
        build_prop_apothecary_wall(),
        build_prop_exam_table_desk(),
        build_prop_transformer_unit(),
    ]
    print(f"[build_poi_v6_sector01] Exported {len(exported)} assets -> {OUT_DIR}")
    for path in exported:
        print(f"  OK {os.path.basename(path)} ({os.path.getsize(path) // 1024} KB)")


if __name__ == "__main__":
    main()
