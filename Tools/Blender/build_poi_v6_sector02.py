"""
ZSE POI V6 Sector 02 Builder — Map02_Altstadt (10 POIs + 5 Hero Props)
======================================================================
Single-owner Blender 5.0 script generating all 15 unique FBX assets under:
  Assets/_Project/Art/Models/Environment/POI_V6/S02/

Buildings (10 bespoke Westphalian/Sauerland Altstadt silhouettes, ONLY Mat_POI_S02_*):
  1. POI_V6_S02_altstadt_rathaus.fbx      (24x16m, 2G fh=4.2m, Mansard + Clock Cupola)
  2. POI_V6_S02_grundschule.fbx           (28x16m, 2G fh=4.2m, Hip + Mittelrisalit Uhrgiebel)
  3. POI_V6_S02_turnhalle_lazarett.fbx    (24x36m, 1G fh=6.8m, DIN-18032 Glulam + Clerestory)
  4. POI_V6_S02_markt_apotheke.fbx        (16x14m, 2G fh=3.8m, Half-Timber Jetty + Gable)
  5. POI_V6_S02_kirche_pfarrheim.fbx      (24x16m, 2G fh=4.4m, Double-Height Nave + 22m Spire)
  6. POI_V6_S02_postamt_ost.fbx           (18x14m, 2G fh=4.0m, Gründerzeit Hip + Paketrampe)
  7. POI_V6_S02_eisenwaren_sued.fbx       (16x12m, 1G fh=4.4m, Craft Workshop Gable + Trusses)
  8. POI_V6_S02_baeckerei_sw.fbx          (16x12m, 2G fh=3.7m, Corner Café Awning + Chimney)
  9. POI_V6_S02_nordtor_wache.fbx         (14x10m, 1G fh=4.4m, Medieval Gatehouse 11m Hip)
 10. POI_V6_S02_buergerhaus_no.fbx        (14x12m, 2G fh=3.8m, Slate-Hung Steep Gable)

Hero Interior Props (5 bespoke multi-material props, ONLY Mat_POI_S02_*):
 11. POI_V6_Prop_S02_ChurchAltarPulpit.fbx
 12. POI_V6_Prop_S02_CouncilTable.fbx
 13. POI_V6_Prop_S02_GymHoopWallBars.fbx
 14. POI_V6_Prop_S02_BakeryStoneOven.fbx
 15. POI_V6_Prop_S02_SchoolChalkWall.fbx

CLI:
  blender --background --python Tools/Blender/build_poi_v6_sector02.py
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
BLD_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Data", "Maps", "sector_02_altstadt", "buildings")
OUT_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "POI_V6", "S02")

# Canonical S02 Sign Atlas (8 slots 2x4 from poi_v6_baker.py):
#   0: RATHAUS      1: GRUNDSCHULE   2: TURNHALLE    3: MARKT-APOTHEKE
#   4: ST. JAKOBUS  5: BAECKEREI     6: POSTAMT      7: EISENWAREN
M_SIGN = "Mat_POI_S02_SignAtlas"

# S02 Material Palette shortcuts (STRICTLY Mat_POI_S02_*!)
M_SANDSTONE = "Mat_POI_S02_BaroqueSandstone"
M_SANDSTONE_WARM = "Mat_POI_S02_BaroqueSandstone_Warm"
M_SANDSTONE_CREAM = "Mat_POI_S02_BaroqueSandstone_Cream"
M_SANDSTONE_DARK = "Mat_POI_S02_BaroqueSandstone_Dark"
M_SANDSTONE_OCHRE = "Mat_POI_S02_BaroqueSandstone_Ochre"
M_SANDSTONE_LIGHT = "Mat_POI_S02_BaroqueSandstone_Light"

M_QUARRY = "Mat_POI_S02_ChurchQuarryStone"
M_QUARRY_DARK = "Mat_POI_S02_ChurchQuarryStone_Dark"
M_QUARRY_LIGHT = "Mat_POI_S02_ChurchQuarryStone_Light"

M_SLATE = "Mat_POI_S02_AltstadtSlateHang"
M_SLATE_DARK = "Mat_POI_S02_AltstadtSlateHang_Dark"
M_SLATE_BLUE = "Mat_POI_S02_AltstadtSlateHang_Slate"

M_CLINKER = "Mat_POI_S02_WilhelminianClinker"
M_CLINKER_WARM = "Mat_POI_S02_WilhelminianClinker_Warm"
M_CLINKER_DARK = "Mat_POI_S02_WilhelminianClinker_Dark"

M_TIMBER = "Mat_POI_S02_PatricianHalfTimber"
M_TIMBER_WARM = "Mat_POI_S02_PatricianHalfTimber_Warm"

M_GYM_FLOOR = "Mat_POI_S02_GymSportsParquet"
M_GYM_FLOOR_WARM = "Mat_POI_S02_GymSportsParquet_Warm"
M_GYM_WOOD = "Mat_POI_S02_GymAcousticWood"
M_GYM_WOOD_DARK = "Mat_POI_S02_GymAcousticWood_Dark"

M_FLAGSTONE = "Mat_POI_S02_ChurchFlagstone"
M_FLAGSTONE_DARK = "Mat_POI_S02_ChurchFlagstone_Dark"

M_TERRAZZO = "Mat_POI_S02_HistoricTerrazzo"
M_TERRAZZO_CREAM = "Mat_POI_S02_HistoricTerrazzo_Cream"
M_TERRAZZO_WARM = "Mat_POI_S02_HistoricTerrazzo_Warm"
M_TERRAZZO_LIGHT = "Mat_POI_S02_HistoricTerrazzo_Light"

M_PLASTER = "Mat_POI_S02_HistoricPlasterVault"
M_PLASTER_CREAM = "Mat_POI_S02_HistoricPlasterVault_Cream"
M_PLASTER_LIGHT = "Mat_POI_S02_HistoricPlasterVault_Light"

M_COPPER = "Mat_POI_S02_CopperPatina"
M_COPPER_DARK = "Mat_POI_S02_CopperPatina_Dark"

M_METAL_DARK = "Mat_POI_S02_MetalDark"
M_METAL_ZINC = "Mat_POI_S02_MetalZinc"
M_STEEL_TRUSS = "Mat_POI_S02_SteelTruss"
M_FRAME_ANO = "Mat_POI_S02_FrameAnodized"
M_FRAME_WHITE = "Mat_POI_S02_FrameWhite"
M_FRAME_WOOD = "Mat_POI_S02_FrameWood"
M_PLINTH = "Mat_POI_S02_Plinth"
M_WOOD_TRIM = "Mat_POI_S02_WoodTrim"
M_ACC_RED = "Mat_POI_S02_AccentRed"
M_ACC_YELLOW = "Mat_POI_S02_AccentYellow"
M_ACC_GREEN = "Mat_POI_S02_AccentGreen"
M_ACC_BLUE = "Mat_POI_S02_AccentBlue"

M_GLASS = "Mat_POI_S02_Glass_Clear"
M_GLASS_TINT = "Mat_POI_S02_Glass_Tinted"
M_GLASS_FROST = "Mat_POI_S02_Glass_Frosted"
M_GLASS_STAIN = "Mat_POI_S02_Glass_Stained"

M_EMIT_WARM = "Mat_POI_S02_Emissive_Warm"
M_EMIT_COOL = "Mat_POI_S02_Emissive_Cool"
M_EMIT_RED = "Mat_POI_S02_Emissive_RedCross"
M_EMIT_AMBER = "Mat_POI_S02_Emissive_Amber"


def _make_builder(json_file: str) -> PoiV6Builder:
    clear_scene()
    return PoiV6Builder(os.path.join(BLD_DIR, json_file), "S02")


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
    b.add_sign_plaque_unity(
        cx, cy, cz, width, height, depth, face_dir,
        mat_name=M_SIGN,
        uv_rect=sign_atlas_uv_rect(slot_idx),
        frame_mat=frame_mat,
        back_mat=back_mat,
    )


# ---------------------------------------------------------------------------
# Lightweight Standalone Prop Mesh Builder (ONLY Mat_POI_S02_*)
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

    def _merge(self, bucket_name: str, src_bm: bmesh.types.BMesh, mat_name: str, uv_scale: float = 0.7) -> None:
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
# 10 Bespoke S02 Altstadt Building Builders
# ---------------------------------------------------------------------------

def build_altstadt_rathaus() -> str:
    b = _make_builder("building_altstadt_rathaus.json")
    b.build_plinth(M_SANDSTONE_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_GYM_FLOOR_WARM if rid == "council_hall"
            else (M_FLAGSTONE if rid in ("arcade_porch", "civic_foyer") else M_TERRAZZO)
        ),
        slab_thick=0.14,
    )
    b.build_ceilings(
        ceil_mat_fn=lambda fi, rid, rt: M_GYM_WOOD if rid == "council_hall" else M_PLASTER_LIGHT,
        slab_thick=0.16,
    )
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_SANDSTONE if fi == 0 else M_SANDSTONE_CREAM,
        int_mat_fn=lambda fi, rid, rt: M_GYM_WOOD if rid == "council_hall" else M_PLASTER,
        wt_ext=0.36,
        window_style_fn=lambda fi, x, z, dr, kind: (
            "round_arch_rail" if (fi == 0 and kind == "WIN_SHOP")
            else ("standard" if fi == 1 else "standard")
        ),
        frame_mat=M_FRAME_WHITE,
        sill_mat=M_SANDSTONE_DARK,
        lintel_mat=M_SANDSTONE_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_GYM_WOOD if rid == "council_hall" else M_PLASTER,
        wt_int=0.18,
        door_trim_mat=M_WOOD_TRIM,
        skirting_mat=M_GYM_WOOD_DARK,
    )
    # High Westphalian Slate Mansard Roof spanning main block + symmetrical projecting wing roofs!
    b.build_roof(
        "mansard", M_SLATE, trim_mat=M_COPPER, gable_mat=M_SANDSTONE_CREAM,
        overhang=0.58, dormers=True, glass_mat=M_GLASS,
        rect_overrides=[
            (-12.0, 12.0, -6.0, 8.0, 8.4),
            (-12.0, -8.0, -8.0, -5.8, 8.4),
            (8.0, 12.0, -8.0, -5.8, 8.4),
        ],
    )
    # Grand Baroque Copper-Patina Clock Cupola (Dachreiter) rising centrally over Marktplatz!
    b.add_clock_cupola(
        cx=0.0, cz=0.8, base_y=11.35, width=2.8, height=5.8,
        wall_mat=M_SANDSTONE_CREAM, roof_mat=M_COPPER, trim_mat=M_SANDSTONE_DARK,
        clock_mat=M_FRAME_WHITE,
    )
    # Golden/brass clock hands & finial spire
    b.add_cyl_unity("V6_Detail_NoCol", 0.0, 18.8, 0.8, 0.08, 1.8, M_ACC_YELLOW, segs=10)
    b.add_cyl_unity("V6_Detail_NoCol", 0.0, 19.65, 0.8, 0.22, 0.28, M_ACC_YELLOW, segs=12)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 14.25, 2.28, 0.09, 0.56, 0.04, M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", 0.24, 14.25, 2.28, 0.48, 0.08, 0.04, M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 14.25, -0.68, 0.09, 0.56, 0.04, M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", -0.24, 14.25, -0.68, 0.48, 0.08, 0.04, M_METAL_DARK)

    # Baroque stone belt cornices & wing corner pilasters
    b.add_belt_cornice(4.18, M_SANDSTONE_DARK, proj=0.14, height=0.26, floor_idx=0)
    b.add_belt_cornice(8.34, M_SANDSTONE_DARK, proj=0.16, height=0.24, floor_idx=1)

    # Symmetrical 3-bay Stone Arcade Portico inside the South U-recess (clear of D_EXT at x=-1.0!)
    # Piers at x=-8.0, -2.8, +2.8, +8.0 (doorway [-1.75..-0.25] sits cleanly inside center bay!)
    for px in (-8.0, -2.8, 2.8, 8.0):
        b.add_box_unity("V6_Detail_NoCol", px, 2.05, -7.86, 0.62, 4.10, 0.62, M_SANDSTONE_DARK, bevel=0.04, vc_mode="trim")
        b.add_box_unity("V6_Detail_NoCol", px, 0.28, -7.86, 0.80, 0.56, 0.80, M_SANDSTONE_DARK, bevel=0.03)
        b.add_box_unity("V6_Detail_NoCol", px, 3.62, -7.86, 0.78, 0.22, 0.78, M_SANDSTONE_LIGHT, bevel=0.02)
    for cx_a, span_a in ((-5.4, 4.8), (0.0, 5.2), (5.4, 4.8)):
        b.add_arch_unity("V6_Detail_NoCol", cx_a, 2.90, -7.86, span_a, 1.05, 0.56, 0.34, M_SANDSTONE, style="round", segs=12, rot_y_deg=0.0)
    # Arcade entablature & balcony deck with sandstone balustrade
    b.add_box_unity("V6_Detail_NoCol", 0.0, 4.18, -7.86, 16.4, 0.44, 0.72, M_SANDSTONE_DARK, bevel=0.03)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 4.24, -6.96, 16.0, 0.16, 1.88, M_FLAGSTONE, vc_mode="floor")
    # Balustrade along balcony front
    b.add_box_unity("V6_Detail_NoCol", 0.0, 5.18, -8.06, 15.8, 0.12, 0.24, M_SANDSTONE_LIGHT, bevel=0.02)
    for bx in [(-7.4 + i * 0.925) for i in range(17)]:
        b.add_cyl_unity("V6_Detail_NoCol", bx, 4.74, -8.06, 0.075, 0.76, M_SANDSTONE_CREAM, segs=8)
    # Warm lanterns hanging inside arcade bays
    for lx in (-5.4, 0.0, 5.4):
        b.add_cyl_unity("V6_Detail_NoCol", lx, 3.68, -7.0, 0.14, 0.32, M_EMIT_WARM, segs=10)
        b.add_cyl_unity("V6_Detail_NoCol", lx, 3.92, -7.0, 0.06, 0.24, M_METAL_DARK, segs=8)

    # Wood-paneled coffered ceiling beams in Ratssaal OG (y=8.12m)
    for bx in (-6.0, -3.0, 0.0, 3.0, 6.0):
        b.add_box_unity("V6_Detail_NoCol", bx, 8.12, -2.0, 0.26, 0.22, 7.6, M_GYM_WOOD_DARK, bevel=0.015)

    # Sandstone RATHAUS decorative gable & SignAtlas Slot 0 on South arcade entablature + North wall
    _sign(b, 0.0, 4.55, -8.24, width=4.6, height=0.92, depth=0.12, face_dir="S", slot_idx=0, frame_mat=M_COPPER, back_mat=M_METAL_DARK)
    _sign(b, 0.0, 5.10, 8.26, width=4.2, height=0.86, depth=0.12, face_dir="N", slot_idx=0, frame_mat=M_COPPER, back_mat=M_METAL_DARK)
    # Flanking brass heraldic sconces
    for sx in (-3.0, 3.0):
        b.add_box_unity("V6_Detail_NoCol", sx, 3.60, -8.26, 0.22, 0.42, 0.18, M_COPPER)
        b.add_box_unity("V6_Detail_NoCol", sx, 3.88, -8.26, 0.16, 0.24, 0.14, M_EMIT_WARM)

    b.add_downspouts(M_COPPER_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S02_altstadt_rathaus.fbx"))


def build_grundschule() -> str:
    b = _make_builder("building_grundschule.json")
    b.build_plinth(M_SANDSTONE_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_TERRAZZO if rid in ("school_hall", "secretariat")
            else (M_GYM_FLOOR if "classroom" in rid or rid == "teachers_lounge" else M_TERRAZZO_WARM)
        ),
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PLASTER_LIGHT, slab_thick=0.16)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER if fi == 0 else M_CLINKER_WARM,
        int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM,
        wt_ext=0.36,
        window_style_fn=lambda fi, x, z, dr, kind: "round_arch_rail" if (fi == 0 and dr == "S" and 4 <= x <= 9) else "standard",
        frame_mat=M_FRAME_WHITE,
        sill_mat=M_SANDSTONE_LIGHT,
        lintel_mat=M_SANDSTONE,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM, wt_int=0.18, door_trim_mat=M_WOOD_TRIM, skirting_mat=M_SANDSTONE_DARK)

    # Imposing Slate Hip Roof -> V6_Roof_Hip_Col (CheckD!)
    b.build_roof(
        "hip", M_SLATE, trim_mat=M_METAL_ZINC, gable_mat=M_CLINKER_WARM,
        overhang=0.68, pitch_deg=34.0, chimney=True, dormers=True, glass_mat=M_GLASS,
        rect_overrides=[
            (-14.0, 14.0, -6.0, 8.0, 8.4),
            (-14.0, -6.0, -8.0, -5.8, 8.4),
            (6.0, 14.0, -8.0, -5.8, 8.4),
        ],
    )
    # Sandstone belt cornices & rhythmic pilasters along main North & South facades (clear of North D_EXT (11,7,N) at x=9.0 & windows!)
    b.add_belt_cornice(4.18, M_SANDSTONE, proj=0.14, height=0.26, floor_idx=0)
    b.add_belt_cornice(8.34, M_SANDSTONE_LIGHT, proj=0.16, height=0.22, floor_idx=1)
    b.add_facade_pilasters(-13.8, -8.2, 13.8, -8.2, 0.0, 8.3, 6, 0.42, 0.14, M_SANDSTONE, "S")
    for px in (-13.8, -11.0, -6.0, -2.0, 2.0, 6.0, 13.8):
        b.add_box_unity("V6_Detail_NoCol", px, 4.15, 8.34, 0.42, 8.3, 0.14, M_SANDSTONE, bevel=0.015, vc_mode="trim")

    # Iconic Wilhelminian Mittelrisalit Clock Gable projecting gently over South central courtyard!
    b.add_box_unity("V6_Detail_NoCol", 0.0, 9.85, -6.12, 7.6, 2.9, 0.72, M_CLINKER_WARM, bevel=0.04, vc_mode="ext_wall")
    b.add_tri_unity("V6_Roof_Hip_Col", (-3.8, 11.30, -6.48), (3.8, 11.30, -6.48), (0.0, 13.40, -6.48), M_SANDSTONE, out_normal_hint=(0, 0, -1), double_sided=True)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 11.30, -6.50, 8.0, 0.24, 0.28, M_SANDSTONE_LIGHT, bevel=0.02)
    b.add_box_unity("V6_Detail_NoCol", -2.0, 12.40, -6.50, 4.4, 0.24, 0.28, M_SANDSTONE_LIGHT, rot_z_deg=29.0)
    b.add_box_unity("V6_Detail_NoCol", 2.0, 12.40, -6.50, 4.4, 0.24, 0.28, M_SANDSTONE_LIGHT, rot_z_deg=-29.0)
    # Round school clock dial & copper bell finial!
    b.add_cyl_unity("V6_Detail_NoCol", 0.0, 10.65, -6.54, 0.92, 0.12, M_SANDSTONE_DARK, segs=24, rot_x_deg=90.0)
    b.add_cyl_unity("V6_Detail_NoCol", 0.0, 10.65, -6.60, 0.76, 0.08, M_FRAME_WHITE, segs=24, rot_x_deg=90.0)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 10.82, -6.66, 0.07, 0.44, 0.04, M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", 0.18, 10.65, -6.66, 0.36, 0.06, 0.04, M_METAL_DARK)
    b.add_cyl_unity("V6_Detail_NoCol", 0.0, 14.0, -6.10, 0.72, 1.35, M_COPPER, segs=8, radius_top=0.06)

    # Grand sandstone entrance surround flanking 2-cell main portal (6,1,S)+(7,1,S) -> x=0.0, z=-6.0
    b.add_entrance_canopy(0.0, -6.0, width=4.8, depth=1.6, y_mount=3.45, face_dir="S", deck_mat=M_COPPER, trim_mat=M_SANDSTONE_DARK, steel_mat=M_METAL_DARK, posts=False)
    for sx in (-2.15, 2.15):
        b.add_box_unity("V6_Detail_NoCol", sx, 1.85, -6.22, 0.44, 3.70, 0.34, M_SANDSTONE, bevel=0.03)

    # GRUNDSCHULE Sign (Slot 1) on South Mittelrisalit & North courtyard entrance
    _sign(b, 0.0, 8.95, -6.58, width=5.6, height=1.08, depth=0.14, face_dir="S", slot_idx=1, frame_mat=M_SANDSTONE_LIGHT, back_mat=M_METAL_DARK)
    _sign(b, 9.0, 4.75, 8.32, width=4.8, height=0.96, depth=0.12, face_dir="N", slot_idx=1, frame_mat=M_SANDSTONE_LIGHT, back_mat=M_METAL_DARK)
    _sign(b, -14.34, 4.85, -3.0, width=4.4, height=0.90, depth=0.12, face_dir="W", slot_idx=1, frame_mat=M_SANDSTONE_LIGHT, back_mat=M_METAL_DARK)

    b.add_downspouts(M_METAL_ZINC)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S02_grundschule.fbx"))


def build_turnhalle_lazarett() -> str:
    b = _make_builder("building_turnhalle_lazarett.json")
    b.build_plinth(M_SANDSTONE_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_GYM_FLOOR if rid == "gym_court"
            else (M_TERRAZZO_LIGHT if rid in ("emergency_op", "bathroom") else M_TERRAZZO)
        ),
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_GYM_WOOD if rid == "gym_court" else M_PLASTER_LIGHT, slab_thick=0.18)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER_DARK if rid in ("emergency_op", "bathroom", "gym_foyer", "gym_locker", "storage_alcove") else M_SLATE,
        int_mat_fn=lambda fi, rid, rt: M_GYM_WOOD if rid == "gym_court" else M_PLASTER_LIGHT,
        wt_ext=0.38,
        window_style_fn=lambda fi, x, z, dr, kind: "clerestory_gym" if (x <= 7 or z >= 4) else "industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_SANDSTONE_DARK,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS_FROST,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.72,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_GYM_WOOD if rid == "gym_court" else M_PLASTER_LIGHT,
        wt_int=0.18,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_GYM_WOOD_DARK,
    )
    b.build_roof("flat", M_SLATE_DARK, trim_mat=M_METAL_ZINC, gable_mat=M_SLATE, parapet_h=0.68, skylights=6, glass_mat=M_GLASS_FROST)

    # Exterior structural sandstone pilasters flanking bays (strictly skipping every D_EXT cell!)
    b.add_belt_cornice(3.65, M_SANDSTONE, proj=0.12, height=0.22, floor_idx=0)
    b.add_belt_cornice(6.35, M_COPPER, proj=0.10, height=0.20, floor_idx=0)
    for pz in (-16.0, -10.0, -4.0, 2.0, 8.0, 14.0):
        b.add_box_unity("V6_Detail_NoCol", -12.26, 3.40, pz, 0.34, 6.80, 0.44, M_SANDSTONE_DARK, bevel=0.02, vc_mode="trim")
    # Omit East pilaster at pz=2.0 to keep 2-cell portal (11,8,E)+(11,9,E) and adjacent window (11,10,E) unclipped
    for pz in (-16.0, -10.0, -4.0, 8.0, 14.0):
        b.add_box_unity("V6_Detail_NoCol", 12.26, 3.40, pz, 0.34, 6.80, 0.44, M_SANDSTONE_DARK, bevel=0.02, vc_mode="trim")
    for px in (-10.0, -2.0, 4.0, 10.0):
        b.add_box_unity("V6_Detail_NoCol", px, 3.40, -18.26, 0.44, 6.80, 0.34, M_SANDSTONE_DARK, bevel=0.02, vc_mode="trim")
        b.add_box_unity("V6_Detail_NoCol", px, 3.40, 18.26, 0.44, 6.80, 0.34, M_SANDSTONE_DARK, bevel=0.02, vc_mode="trim")

    # Monumental East entrance triage canopy centered on 2-cell portal (11,8,E)+(11,9,E) -> x=12.0, z=0.0
    b.add_entrance_canopy(12.0, 0.0, width=7.2, depth=2.8, y_mount=3.48, face_dir="E", deck_mat=M_METAL_DARK, trim_mat=M_ACC_RED, steel_mat=M_STEEL_TRUSS, posts=True)
    b.add_box_unity("V6_Detail_NoCol", 13.4, 3.30, 0.0, 1.8, 0.05, 5.6, M_EMIT_COOL)
    # 3D Red Cross triage markers (facade-mounted, NO giant roof cross per Issue #157!)
    b.add_red_cross_3d(12.32, 5.15, 5.5, size=1.45, depth=0.14, face_dir="E", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(12.32, 5.15, -7.5, size=1.45, depth=0.14, face_dir="E", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(-5.0, 5.15, -18.32, size=1.45, depth=0.14, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(-5.0, 5.15, 18.32, size=1.45, depth=0.14, face_dir="N", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)

    # TURNHALLE / NOT-LAZARETT Signs (Slot 2)
    _sign(b, 14.96, 4.10, 0.0, width=6.2, height=1.24, depth=0.14, face_dir="E", slot_idx=2, frame_mat=M_ACC_RED, back_mat=M_METAL_DARK)
    _sign(b, 0.0, 5.15, -18.38, width=5.6, height=1.12, depth=0.12, face_dir="S", slot_idx=2, frame_mat=M_ACC_RED, back_mat=M_METAL_DARK)
    _sign(b, 0.0, 5.15, 18.38, width=5.6, height=1.12, depth=0.12, face_dir="N", slot_idx=2, frame_mat=M_ACC_RED, back_mat=M_METAL_DARK)

    # Colossal DIN-18032 Glulam Timber Roof Beams spanning wall-to-wall across the 16m main court (x=-12..+4), apex flush at ceiling (6.62)!
    b.add_glulam_beams(cx=-4.0, cz=0.0, span_x=16.0, span_z=33.0, y_eave=5.90, rise=0.46, count=9, mat_name=M_GYM_WOOD, axis="X", beam_w=0.26, beam_h=0.52)
    # Protective recessed ceiling LED light tubes suspended between glulam bays
    for lx in (-8.0, -4.0, 0.0):
        for lz in (-12.0, -4.0, 4.0, 12.0):
            b.add_box_unity("V6_Detail_NoCol", lx, 6.46, lz, 0.22, 0.06, 3.2, M_EMIT_COOL)

    # Painted flush DIN-18032 Sports Court Lines on the GymSportsParquet floor (y=0.008m)!
    line_y = 0.008
    # Outer court border (-10.6..+2.6, -15.5..+15.5)
    b.add_box_unity("V6_Detail_NoCol", -10.6, line_y, 0.0, 0.12, 0.014, 31.0, M_FRAME_WHITE)
    b.add_box_unity("V6_Detail_NoCol", 2.6, line_y, 0.0, 0.12, 0.014, 31.0, M_FRAME_WHITE)
    b.add_box_unity("V6_Detail_NoCol", -4.0, line_y, -15.5, 13.3, 0.014, 0.12, M_FRAME_WHITE)
    b.add_box_unity("V6_Detail_NoCol", -4.0, line_y, 15.5, 13.3, 0.014, 0.12, M_FRAME_WHITE)
    # Mid-court line + 3-court divider stripes + blue painted basketball key boxes
    b.add_box_unity("V6_Detail_NoCol", -4.0, line_y, 0.0, 13.2, 0.014, 0.14, M_ACC_RED)
    b.add_box_unity("V6_Detail_NoCol", -4.0, line_y, -5.2, 13.2, 0.014, 0.10, M_ACC_YELLOW)
    b.add_box_unity("V6_Detail_NoCol", -4.0, line_y, 5.2, 13.2, 0.014, 0.10, M_ACC_YELLOW)
    for kz in (-13.0, 13.0):
        b.add_box_unity("V6_Detail_NoCol", -4.0, line_y - 0.002, kz, 4.4, 0.012, 4.8, M_ACC_BLUE)
    # Center ring (segmented octagon)
    for i in range(16):
        a0 = i * (2.0 * math.pi / 16.0)
        a1 = (i + 1) * (2.0 * math.pi / 16.0)
        p0 = (-4.0 + 2.2 * math.cos(a0), line_y, 2.2 * math.sin(a0))
        p1 = (-4.0 + 2.2 * math.cos(a1), line_y, 2.2 * math.sin(a1))
        b.add_beam_between_unity("V6_Detail_NoCol", p0, p1, 0.10, 0.016, M_ACC_RED)

    # Rooftop HVAC air handlers + exhaust stacks
    for hx, hz in ((-5.0, -8.0), (-5.0, 8.0), (7.5, -10.0)):
        b.add_rooftop_hvac(hx, hz, 6.96, size=(3.0, 1.25, 1.8), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="X")

    b.add_downspouts(M_METAL_ZINC)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S02_turnhalle_lazarett.fbx"))


def build_markt_apotheke() -> str:
    b = _make_builder("building_markt_apotheke.json")
    b.build_plinth(M_SANDSTONE_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_TERRAZZO_CREAM if fi == 0
            else (M_TERRAZZO_LIGHT if rid == "bathroom" else M_GYM_FLOOR_WARM)
        ),
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PLASTER_LIGHT, slab_thick=0.14)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_SANDSTONE_WARM if fi == 0 else M_TIMBER,
        int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if (fi == 0 and kind == "WIN_SHOP") else "standard",
        frame_mat=M_FRAME_WOOD,
        sill_mat=M_SANDSTONE_DARK,
        lintel_mat=M_WOOD_TRIM,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM, wt_int=0.16, door_trim_mat=M_WOOD_TRIM, skirting_mat=M_WOOD_TRIM)

    # Steep Sauerländer Slate Gable Roof -> V6_Roof_Gable_Col (CheckD!)
    b.build_roof(
        "gable", M_SLATE, trim_mat=M_COPPER, gable_mat=M_SLATE,
        overhang=0.52, pitch_deg=42.0, ridge_axis="X", chimney=True, dormers=True, glass_mat=M_GLASS,
    )
    # Iconic Jetty Overhang (Vorkragendes Fachwerk-OG) timber belt beam + carved oak corbel brackets!
    b.add_belt_cornice(3.78, M_WOOD_TRIM, proj=0.22, height=0.24, floor_idx=0)
    for cx_b in (-6.8, -4.8, -2.8, -0.8, 1.2, 3.2, 5.2, 7.0):
        b.add_box_unity("V6_Detail_NoCol", cx_b, 3.55, 7.26, 0.16, 0.34, 0.24, M_WOOD_TRIM, rot_x_deg=18.0)
        b.add_box_unity("V6_Detail_NoCol", cx_b, 3.55, -7.26, 0.16, 0.34, 0.24, M_WOOD_TRIM, rot_x_deg=-18.0)
    # Subtle F1 half-timber corner studs projecting cleanly outside walls
    for cz_s in (-6.2, -3.5, 0.0, 3.5, 6.2):
        b.add_box_unity("V6_Detail_NoCol", -8.20, 5.70, cz_s, 0.08, 3.60, 0.16, M_WOOD_TRIM)
        b.add_box_unity("V6_Detail_NoCol", 8.20, 5.70, cz_s, 0.08, 3.60, 0.16, M_WOOD_TRIM)

    # Entrance canopy on Marktplatz North front over door (2,6,N -> x=-3.0, z=+7.0)
    b.add_entrance_canopy(-3.0, 7.0, width=5.4, depth=1.55, y_mount=3.12, face_dir="N", deck_mat=M_COPPER, trim_mat=M_ACC_RED, steel_mat=M_METAL_DARK, posts=False)
    b.add_box_unity("V6_Detail_NoCol", -3.0, 2.98, 7.72, 4.4, 0.04, 0.9, M_EMIT_WARM)

    # MARKT-APOTHEKE Sign (Slot 3) + protruding 3D illuminated pharmacy red cross!
    _sign(b, -3.0, 3.92, 8.68, width=4.8, height=0.92, depth=0.12, face_dir="N", slot_idx=3, frame_mat=M_ACC_RED, back_mat=M_METAL_DARK)
    _sign(b, -8.32, 4.35, 3.2, width=4.4, height=0.86, depth=0.12, face_dir="W", slot_idx=3, frame_mat=M_ACC_RED, back_mat=M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", -8.62, 5.15, 6.2, 0.95, 0.10, 0.10, M_METAL_DARK)
    b.add_red_cross_3d(-9.18, 5.15, 6.2, size=0.98, depth=0.16, face_dir="N", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)

    b.add_downspouts(M_COPPER_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S02_markt_apotheke.fbx"))


def build_kirche_pfarrheim() -> str:
    b = _make_builder("building_kirche_pfarrheim.json")
    b.build_plinth(M_QUARRY_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_FLAGSTONE if rid in ("church_nave", "sacristy")
            else (M_GYM_FLOOR_WARM if rid in ("church_gallery", "parish_hall") else M_TERRAZZO_WARM)
        ),
        slab_thick=0.14,
    )
    # Double-height nave automatically skips ceiling above STAIR_VOID (x=3..9, z=2..5) on F0!
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM, slab_thick=0.16)

    def win_style(fi, x, z, dr, kind):
        # Tall Gothic stained-glass lancet windows along the church nave!
        if 2 <= z <= 5 or dr == "E" or (dr == "W" and z >= 2):
            return "gothic_arch"
        return "standard"

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_QUARRY if fi == 0 else M_QUARRY_LIGHT,
        int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM,
        wt_ext=0.40,
        window_style_fn=win_style,
        frame_mat=M_SANDSTONE,
        sill_mat=M_SANDSTONE_DARK,
        lintel_mat=M_SANDSTONE,
        glass_mat=M_GLASS_STAIN,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM,
        wt_int=0.18,
        door_trim_mat=M_WOOD_TRIM,
        skirting_mat=M_FLAGSTONE_DARK,
    )
    # Steep Sauerländer Hallenkirche Slate Gable Roof -> V6_Roof_Gable_Col (CheckD!)
    b.build_roof(
        "gable", M_SLATE, trim_mat=M_COPPER, gable_mat=M_QUARRY,
        overhang=0.48, pitch_deg=44.0, ridge_axis="X",
        rect_overrides=[
            (-12.0, 12.0, -4.0, 4.0, 8.8),
            (-12.0, 8.0, -8.0, -3.8, 8.8),
            (-12.0, 8.0, 3.8, 8.0, 8.8),
        ],
    )
    # Iconic 22m+ Grauwacke West Tower + Octagonal Slate Spire + Copper Cross!
    # Seated atop west nave (base_y=8.8) -> belfry top 14.8m -> spire tip 22.4m -> copper cross 24.2m!
    b.add_church_spire(
        cx=-9.8, cz=0.0, base_y=8.8, width=4.6, tower_h=6.0, spire_h=7.6,
        stone_mat=M_QUARRY, slate_mat=M_SLATE_DARK, trim_mat=M_SANDSTONE,
        cross_mat=M_COPPER, clock_mat=M_FRAME_WHITE,
    )
    # Full-height external stepped stone buttresses flanking west nave & portal (strictly clear of D_EXT at x=-12, z=-1!)
    for bz in (-3.6, 1.8):
        b.add_box_unity("V6_Detail_NoCol", -12.35, 4.4, bz, 0.72, 8.8, 0.68, M_SANDSTONE_DARK, bevel=0.04, vc_mode="trim")
    # Grand Gothic pointed portal arch framing west entrance (0,3,W -> x=-12, z=-1.0)
    b.add_arch_unity("V6_Detail_NoCol", -12.24, 2.75, -1.0, 2.6, 1.6, 0.42, 0.32, M_SANDSTONE, style="gothic", segs=12, rot_y_deg=270.0)
    # Buttresses along East choir corners
    for bz in (-3.6, 3.6):
        b.add_box_unity("V6_Detail_NoCol", 12.28, 4.2, bz, 0.62, 8.4, 0.56, M_SANDSTONE_DARK, bevel=0.04)

    # Interior Gothic Nave Piers & Pointed Transverse Vault Arches soaring 8.8m high!
    # cx=2.0, length=12.0, bays=3 places piers at x=-4.0, 0.0, +4.0, +8.0 (strictly clear of D_INT doors at x=+1.0, +3.0, +7.0!)
    b.add_church_nave_arches(
        cx=2.0, cz=0.0, length=12.0, width=7.2,
        y_base=0.0, y_spring=5.2, y_apex=8.45,
        bays=3, stone_mat=M_SANDSTONE, rib_mat=M_SANDSTONE_DARK, axis="X",
    )
    # Organ Pipes towering atop the wooden F1 Orgelempore gallery (x=-7.0, z=0.0, y=4.4..8.0)!
    b.add_box_unity("V6_Detail_NoCol", -7.8, 5.45, 0.0, 0.75, 2.1, 4.2, M_GYM_WOOD_DARK, bevel=0.02)
    for pi in range(11):
        pz = -1.65 + pi * 0.33
        ph = 1.65 + 1.15 * (1.0 - abs(pi - 5) / 5.0)
        b.add_cyl_unity("V6_Detail_NoCol", -7.35, 6.50 + ph * 0.5, pz, 0.075, ph, M_COPPER, segs=10)

    # ST. JAKOBUS Sign (Slot 4) on West portal & North parish doorway
    _sign(b, -12.46, 4.65, -1.0, width=4.0, height=0.84, depth=0.12, face_dir="W", slot_idx=4, frame_mat=M_SANDSTONE, back_mat=M_METAL_DARK)
    _sign(b, 5.0, 3.85, 8.26, width=3.8, height=0.80, depth=0.12, face_dir="N", slot_idx=4, frame_mat=M_SANDSTONE, back_mat=M_METAL_DARK)

    b.add_downspouts(M_COPPER_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S02_kirche_pfarrheim.fbx"))


def build_postamt_ost() -> str:
    b = _make_builder("building_postamt_ost.json")
    b.build_plinth(M_SANDSTONE_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_TERRAZZO if fi == 0 else M_GYM_FLOOR_WARM,
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PLASTER_LIGHT, slab_thick=0.14)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER_WARM if fi == 0 else M_SANDSTONE,
        int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "round_arch_rail" if fi == 0 else "standard",
        frame_mat=M_FRAME_WHITE,
        sill_mat=M_SANDSTONE_DARK,
        lintel_mat=M_SANDSTONE_LIGHT,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM, wt_int=0.16, door_trim_mat=M_WOOD_TRIM, skirting_mat=M_SANDSTONE_DARK)

    # Slate Hip Roof -> V6_Roof_Hip_Col (CheckD!)
    b.build_roof(
        "hip", M_SLATE, trim_mat=M_COPPER, gable_mat=M_SANDSTONE,
        overhang=0.58, pitch_deg=31.0, chimney=True, dormers=True, glass_mat=M_GLASS,
    )
    b.add_belt_cornice(3.98, M_SANDSTONE_DARK, proj=0.14, height=0.22, floor_idx=0)

    # Covered Paketrampe (loading canopy) on South door (5,0,S -> x=+2.0, z=-7.0)
    b.add_entrance_canopy(2.0, -7.0, width=5.6, depth=2.3, y_mount=3.32, face_dir="S", deck_mat=M_METAL_DARK, trim_mat=M_ACC_YELLOW, steel_mat=M_STEEL_TRUSS, posts=True)
    for bx in (-0.6, 4.6):
        b.add_cyl_unity("V6_Detail_NoCol", bx, 0.45, -9.1, 0.09, 0.90, M_ACC_YELLOW, segs=10)
    # West counter entrance canopy (0,2,W -> x=-9.0, z=-2.0)
    b.add_entrance_canopy(-9.0, -2.0, width=3.8, depth=1.45, y_mount=3.18, face_dir="W", deck_mat=M_COPPER, trim_mat=M_ACC_YELLOW, steel_mat=M_METAL_DARK, posts=False)

    # POSTAMT Signs (Slot 6, iconic German yellow/black postal enamel!)
    _sign(b, -9.28, 3.88, -2.0, width=4.6, height=0.92, depth=0.12, face_dir="W", slot_idx=6, frame_mat=M_METAL_DARK, back_mat=M_METAL_DARK)
    _sign(b, 2.0, 3.88, -9.48, width=4.4, height=0.88, depth=0.12, face_dir="S", slot_idx=6, frame_mat=M_METAL_DARK, back_mat=M_METAL_DARK)
    b.add_downspouts(M_COPPER_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S02_postamt_ost.fbx"))


def build_eisenwaren_sued() -> str:
    b = _make_builder("building_eisenwaren_sued.json")
    b.build_plinth(M_SANDSTONE_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_FLAGSTONE_DARK, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_GYM_WOOD_DARK, slab_thick=0.14)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER_DARK if rid == "craft_workshop" else M_TIMBER_WARM,
        int_mat_fn=lambda fi, rid, rt: M_PLASTER,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if kind == "WIN_SHOP" else "industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_SANDSTONE_DARK,
        lintel_mat=M_CLINKER_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_PLASTER, wt_int=0.16, door_trim_mat=M_METAL_DARK, skirting_mat=M_METAL_DARK)

    # Steep Slate Gable Roof -> unified single volume spanning full 16x12m (ridge y = 4.4 + 6*tan(35°) = 8.60m)
    b.build_roof(
        "gable", M_SLATE_DARK, trim_mat=M_METAL_ZINC, gable_mat=M_TIMBER_WARM,
        overhang=0.45, pitch_deg=35.0, ridge_axis="X", chimney=True,
        rect_overrides=[(-8.0, 8.0, -6.0, 6.0, 4.4)],
    )
    # Clinker corner pier supporting SE covered loading overhang (cells 6..7, 0 are empty!)
    b.add_box_unity("V6_HeroSolid_Col", 7.68, 2.20, -5.68, 0.56, 4.40, 0.56, M_CLINKER_DARK, bevel=0.03, vc_mode="ext_wall")
    # Forge/workshop rooftop turbine ventilators along exact ridge (y = 8.60m)
    for vx in (-4.2, 0.5, 4.4):
        b.add_cyl_unity("V6_Detail_NoCol", vx, 8.98, 0.0, 0.24, 0.65, M_METAL_ZINC, segs=12)
        b.add_cyl_unity("V6_Detail_NoCol", vx, 9.35, 0.0, 0.36, 0.14, M_METAL_DARK, segs=12)
    # Exact timber gable bargeboards flush along roof slopes using add_beam_between_unity
    y_eave_ov = 4.4 - 0.45 * math.tan(math.radians(35.0))
    y_ridge_e = 4.4 + 6.0 * math.tan(math.radians(35.0))
    for ex_g in (-8.42, 8.42):
        b.add_beam_between_unity("V6_Detail_NoCol", (ex_g, y_eave_ov, -6.45), (ex_g, y_ridge_e, 0.0), 0.14, 0.24, M_WOOD_TRIM)
        b.add_beam_between_unity("V6_Detail_NoCol", (ex_g, y_eave_ov, 6.45), (ex_g, y_ridge_e, 0.0), 0.14, 0.24, M_WOOD_TRIM)

    # Large segmental-arch workshop portal (korbbogiges Werkstatttor) on South door (5,0,S -> x=+3.0, z=-6.0)!
    b.add_sectional_door(3.0, 0.0, -6.20, width=3.4, height=3.40, face_dir="S", panel_mat=M_METAL_ZINC, frame_mat=M_METAL_DARK, glass_mat=M_GLASS, open_fraction=0.76, slats=7)
    b.add_arch_unity("V6_Detail_NoCol", 3.0, 3.05, -6.26, 3.8, 0.72, 0.24, 0.26, M_CLINKER, style="segmental", segs=12, rot_y_deg=180.0)
    # Visible interior wall-to-wall parallel-chord Warren steel trusses flush against ceiling (y=4.26)!
    b.add_steel_truss_roof(cx=0.0, cz=0.0, span_x=16.0, span_z=9.6, y_eave=3.74, rise=0.52, count=4, mat_name=M_STEEL_TRUSS, axis="X", chord_w=0.12, flat_top=True, y_top=4.26)

    # EISENWAREN Signs (Slot 7) on North storefront & South workshop gate
    _sign(b, -3.0, 3.72, 6.26, width=4.6, height=0.90, depth=0.12, face_dir="N", slot_idx=7, frame_mat=M_METAL_DARK, back_mat=M_METAL_DARK)
    _sign(b, 3.0, 4.02, -6.40, width=4.2, height=0.84, depth=0.12, face_dir="S", slot_idx=7, frame_mat=M_METAL_DARK, back_mat=M_METAL_DARK)
    b.add_downspouts(M_METAL_ZINC)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S02_eisenwaren_sued.fbx"))


def build_baeckerei_sw() -> str:
    b = _make_builder("building_baeckerei_sw.json")
    b.build_plinth(M_SANDSTONE_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_TERRAZZO_WARM if fi == 0 else M_GYM_FLOOR_WARM,
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM, slab_thick=0.14)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_SANDSTONE_OCHRE if fi == 0 else M_TIMBER,
        int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if (fi == 0 and kind == "WIN_SHOP") else "standard",
        frame_mat=M_FRAME_WOOD,
        sill_mat=M_SANDSTONE_DARK,
        lintel_mat=M_WOOD_TRIM,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM, wt_int=0.16, door_trim_mat=M_WOOD_TRIM, skirting_mat=M_WOOD_TRIM)

    # Steep Gable Slate Roof -> V6_Roof_Gable_Col (CheckD!)
    b.build_roof(
        "gable", M_SLATE, trim_mat=M_COPPER, gable_mat=M_TIMBER,
        overhang=0.48, pitch_deg=38.0, ridge_axis="X", chimney=True, dormers=True, glass_mat=M_GLASS,
    )
    b.add_belt_cornice(3.68, M_WOOD_TRIM, proj=0.18, height=0.22, floor_idx=0)

    # Iconic Red-and-Cream Striped Café Awning (Markise) wrapping North storefront & West corner!
    n_stripes = 14
    sw_n = 7.6 / float(n_stripes)
    for i in range(n_stripes):
        sx = -7.8 + (i + 0.5) * sw_n
        sm = M_ACC_RED if i % 2 == 0 else M_PLASTER_LIGHT
        b.add_box_unity("V6_Detail_NoCol", sx, 2.75, 6.82, sw_n - 0.01, 0.05, 1.48, sm, rot_x_deg=22.0)
        b.add_box_unity("V6_Detail_NoCol", sx, 2.38, 7.50, sw_n - 0.01, 0.24, 0.04, sm)
    n_stripes_w = 8
    sw_w = 4.2 / float(n_stripes_w)
    for i in range(n_stripes_w):
        sz = 1.6 + (i + 0.5) * sw_w
        sm = M_ACC_RED if i % 2 == 0 else M_PLASTER_LIGHT
        b.add_box_unity("V6_Detail_NoCol", -8.82, 2.75, sz, 1.48, 0.05, sw_w - 0.01, sm, rot_z_deg=22.0)
        b.add_box_unity("V6_Detail_NoCol", -9.50, 2.38, sz, 0.04, 0.24, sw_w - 0.01, sm)

    # Classic checkerboard inlay accent tiles inside Café front floor (y=0.008m, flush!)
    for ix in range(-3, 0):
        for iz in range(1, 5):
            if (ix + iz) % 2 == 0:
                b.add_box_unity("V6_Detail_NoCol", ix * 1.4 - 1.2, 0.006, iz * 1.1, 0.68, 0.010, 0.68, M_SLATE_DARK)

    # Tall brick bakehouse chimney stack rising behind Backstube (x=4.5, z=1.5)
    b.add_box_unity("V6_Detail_NoCol", 4.5, 9.8, 1.5, 0.96, 6.2, 0.96, M_CLINKER, bevel=0.03)
    b.add_box_unity("V6_Detail_NoCol", 4.5, 13.0, 1.5, 1.16, 0.20, 1.16, M_SANDSTONE_DARK, bevel=0.02)

    # BAECKEREI Signs (Slot 5) on North & West fronts
    _sign(b, -4.0, 3.82, 6.46, width=4.6, height=0.90, depth=0.12, face_dir="N", slot_idx=5, frame_mat=M_WOOD_TRIM, back_mat=M_METAL_DARK)
    _sign(b, -8.32, 3.82, 3.6, width=4.2, height=0.84, depth=0.12, face_dir="W", slot_idx=5, frame_mat=M_WOOD_TRIM, back_mat=M_METAL_DARK)
    b.add_downspouts(M_COPPER_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S02_baeckerei_sw.fbx"))


def build_nordtor_wache() -> str:
    b = _make_builder("building_nordtor_wache.json")
    b.build_plinth(M_QUARRY_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_FLAGSTONE, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_QUARRY_LIGHT, slab_thick=0.16)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_QUARRY_DARK if rid == "armory" else M_QUARRY,
        int_mat_fn=lambda fi, rid, rt: M_QUARRY_LIGHT,
        wt_ext=0.42,
        window_style="bunker_slit",
        frame_mat=M_METAL_DARK,
        sill_mat=M_SANDSTONE_DARK,
        lintel_mat=M_SANDSTONE_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_QUARRY_LIGHT, wt_int=0.20, door_trim_mat=M_METAL_DARK, skirting_mat=M_FLAGSTONE_DARK)

    # Tall steep Medieval Gatehouse Slate Hip/Pyramidal Roof (unified single peak ~11.0 m!)
    b.build_roof(
        "hip", M_SLATE_DARK, trim_mat=M_COPPER, gable_mat=M_QUARRY_DARK,
        overhang=0.62, pitch_deg=51.0,
        rect_overrides=[(-7.0, 7.0, -5.0, 5.0, 4.4)],
    )
    # Heavy stone corner pillar supporting the SW covered guard-porch overhang (cell 0,0 is empty!)
    b.add_box_unity("V6_HeroSolid_Col", -6.68, 2.20, -4.68, 0.64, 4.40, 0.64, M_QUARRY, bevel=0.04, vc_mode="ext_wall")
    b.add_box_unity("V6_Detail_NoCol", -6.68, 0.28, -4.68, 0.80, 0.56, 0.80, M_SANDSTONE_DARK, bevel=0.03)
    b.add_box_unity("V6_Detail_NoCol", -6.68, 4.18, -4.68, 0.78, 0.28, 0.78, M_SANDSTONE, bevel=0.02)
    # Finial weathervane spires at ridge ends
    for fx in (-2.0, 2.0):
        b.add_cyl_unity("V6_Detail_NoCol", fx, 11.45, 0.0, 0.08, 1.35, M_COPPER, segs=8)
        b.add_cyl_unity("V6_Detail_NoCol", fx, 12.15, 0.0, 0.16, 0.20, M_ACC_YELLOW, segs=10)

    # 4 Projecting Medieval Corner Bartizans (Wehrerker) on stone corbels at upper wall line!
    for sx in (-1.0, 1.0):
        for sz in (-1.0, 1.0):
            tx, tz = sx * 7.05, sz * 5.05
            b.add_cyl_unity("V6_Detail_NoCol", tx, 3.15, tz, 0.68, 0.75, M_SANDSTONE_DARK, segs=8, radius_top=0.82)
            b.add_cyl_unity("V6_Detail_NoCol", tx, 4.18, tz, 0.80, 1.35, M_QUARRY, segs=8)
            b.add_cyl_unity("V6_Roof_Spire_Col", tx, 5.55, tz, 0.92, 1.55, M_SLATE_DARK, segs=8, radius_top=0.06)

    # Heavy arched stone portal surround around South door (2,0,S -> x=-2.0, z=-5.0) & North door (-4.0, +5.0)
    b.add_arch_unity("V6_Detail_NoCol", -2.0, 2.15, -5.26, 2.1, 0.95, 0.34, 0.28, M_SANDSTONE, style="round", segs=10, rot_y_deg=180.0)
    b.add_arch_unity("V6_Detail_NoCol", -4.0, 2.15, 5.26, 2.1, 0.95, 0.34, 0.28, M_SANDSTONE, style="round", segs=10, rot_y_deg=0.0)
    # Sculpted medieval heraldic city-gate stone crest plaque (custom 3D shield, NO mismatched SignAtlas label!)
    for cz_p, sgn in ((-5.30, -1.0), (5.30, 1.0)):
        px = -2.0 if sgn < 0 else -4.0
        b.add_box_unity("V6_Detail_NoCol", px, 3.72, cz_p, 1.45, 0.88, 0.14, M_SANDSTONE, bevel=0.03)
        b.add_box_unity("V6_Detail_NoCol", px, 3.72, cz_p + sgn * 0.08, 0.56, 0.62, 0.06, M_METAL_DARK, bevel=0.02)
        b.add_box_unity("V6_Detail_NoCol", px, 3.72, cz_p + sgn * 0.12, 0.12, 0.48, 0.04, M_ACC_YELLOW)
        b.add_box_unity("V6_Detail_NoCol", px, 3.72, cz_p + sgn * 0.12, 0.38, 0.12, 0.04, M_ACC_YELLOW)

    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S02_nordtor_wache.fbx"))


def build_buergerhaus_no() -> str:
    b = _make_builder("building_buergerhaus_no.json")
    b.build_plinth(M_SANDSTONE_DARK, bottom_y=-1.6, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_TERRAZZO_WARM if rid == "shop_storage" else M_GYM_FLOOR_WARM,
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM, slab_thick=0.14)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: (
            M_SANDSTONE_DARK if fi == 0
            else (M_SLATE if rid != "apartment_living" else M_SLATE_BLUE)
        ),
        int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if (fi == 0 and kind == "WIN_SHOP") else "standard",
        frame_mat=M_FRAME_WHITE,
        sill_mat=M_SANDSTONE_LIGHT,
        lintel_mat=M_FRAME_WHITE,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_PLASTER_CREAM, wt_int=0.16, door_trim_mat=M_WOOD_TRIM, skirting_mat=M_WOOD_TRIM)

    # Steep Sauerländer Slate-Hung Gable Townhouse Roof (46°!) -> single clean roof volume, single dormer row!
    b.build_roof(
        "gable", M_SLATE_BLUE, trim_mat=M_COPPER, gable_mat=M_SLATE,
        overhang=0.42, pitch_deg=46.0, ridge_axis="X", chimney=True, dormers=True, glass_mat=M_GLASS,
        rect_overrides=[(-7.0, 7.0, -6.0, 6.0, 7.6)],
    )
    # Stone corner post supporting the NW covered courtyard recess (cells 0..1, 5 are empty!)
    b.add_box_unity("V6_HeroSolid_Col", -6.68, 3.80, 5.68, 0.56, 7.60, 0.56, M_SANDSTONE_DARK, bevel=0.03, vc_mode="ext_wall")
    # Half-timber side accent on F1 South wall for authentic Sauerländer townhouse mix!
    b.add_box_unity("V6_Detail_NoCol", 0.0, 5.70, -6.20, 13.6, 3.60, 0.08, M_TIMBER, vc_mode="ext_wall")
    b.add_belt_cornice(3.78, M_SANDSTONE_LIGHT, proj=0.12, height=0.20, floor_idx=0)
    # Ground-floor bookshop entrance canopy on East front (6,4,E -> x=+7.0, z=+3.0)
    b.add_entrance_canopy(7.0, 3.0, width=4.6, depth=1.35, y_mount=3.05, face_dir="E", deck_mat=M_ACC_BLUE, trim_mat=M_COPPER, steel_mat=M_METAL_DARK, posts=False)
    # Sculpted hanging wrought-iron bookshop guild sign (open-book emblem!)
    b.add_box_unity("V6_Detail_NoCol", 7.62, 4.42, 4.95, 1.05, 0.08, 0.08, M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", 8.05, 3.92, 4.95, 0.06, 0.72, 0.62, M_COPPER, bevel=0.015)
    b.add_box_unity("V6_Detail_NoCol", 8.05, 3.92, 4.95, 0.14, 0.56, 0.44, M_ACC_BLUE, bevel=0.01)

    b.add_downspouts(M_COPPER_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S02_buergerhaus_no.fbx"))


# ---------------------------------------------------------------------------
# 5 Bespoke S02 Hero Interior Props (ONLY Mat_POI_S02_*)
# ---------------------------------------------------------------------------

def build_prop_church_altar_pulpit() -> str:
    clear_scene()
    p = _PropBuilder("Prop_ChurchAltarPulpit")
    # Two-step flagstone altar podium
    p.box(0.0, 0.08, 0.0, 3.40, 0.16, 1.95, M_FLAGSTONE, bevel=0.015)
    p.box(0.0, 0.24, -0.10, 2.85, 0.16, 1.45, M_FLAGSTONE_DARK, bevel=0.015)
    # Sculpted sandstone mensa altar + carved frontal panel
    p.box(-0.35, 0.76, -0.10, 2.05, 0.88, 0.92, M_SANDSTONE, bevel=0.02)
    p.box(-0.35, 1.24, -0.10, 2.22, 0.10, 1.08, M_SANDSTONE_LIGHT, bevel=0.015)
    # White embroidered altar cloth drape
    p.box(-0.35, 1.28, -0.10, 1.72, 0.04, 1.12, M_PLASTER_LIGHT, bevel=0.008)
    p.box(-0.35, 1.06, 0.45, 1.72, 0.42, 0.03, M_PLASTER_LIGHT, bevel=0.006)
    # Brass/copper crucifix + twin flanking altar candlesticks
    p.cyl(-0.35, 1.38, -0.18, 0.11, 0.14, M_COPPER, segs=12)
    p.box(-0.35, 1.78, -0.18, 0.06, 0.72, 0.06, M_ACC_YELLOW)
    p.box(-0.35, 1.94, -0.18, 0.36, 0.06, 0.06, M_ACC_YELLOW)
    for cx_c in (-1.02, 0.32):
        p.cyl(cx_c, 1.46, -0.15, 0.05, 0.34, M_COPPER, segs=10)
        p.cyl(cx_c, 1.68, -0.15, 0.028, 0.16, M_PLASTER_LIGHT, segs=8)
        p.cyl(cx_c, 1.79, -0.15, 0.022, 0.07, M_EMIT_WARM, segs=8)
    # Carved oak octagonal pulpit (Kanzel) on right side + sounding-board canopy
    px, pz = 1.42, 0.25
    p.cyl(px, 0.62, pz, 0.22, 0.92, M_GYM_WOOD_DARK, segs=8)
    p.cyl(px, 1.32, pz, 0.56, 0.88, M_GYM_WOOD, segs=8)
    p.cyl(px, 1.80, pz, 0.62, 0.10, M_GYM_WOOD_DARK, segs=8)
    p.box(px, 2.28, pz - 0.38, 0.08, 1.05, 0.12, M_GYM_WOOD_DARK)
    p.cyl(px, 2.78, pz, 0.68, 0.14, M_GYM_WOOD_DARK, segs=8)
    p.cyl(px, 2.94, pz, 0.44, 0.22, M_COPPER, segs=8, radius_top=0.06)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S02_ChurchAltarPulpit.fbx"))


def build_prop_council_table() -> str:
    clear_scene()
    p = _PropBuilder("Prop_CouncilTable")
    # Grand baroque oak council table (4.0m x 1.45m)
    p.box(0.0, 0.78, 0.0, 4.00, 0.08, 1.45, M_GYM_WOOD_DARK, bevel=0.015)
    p.box(0.0, 0.828, 0.0, 3.40, 0.018, 0.96, M_ACC_GREEN, bevel=0.005)
    # Carved trestle pedestals & stretcher rail
    for sx in (-1.35, 0.0, 1.35):
        p.box(sx, 0.38, 0.0, 0.26, 0.72, 1.02, M_GYM_WOOD, bevel=0.015)
        p.box(sx, 0.08, 0.0, 0.36, 0.14, 1.18, M_SANDSTONE_DARK, bevel=0.015)
    p.box(0.0, 0.22, 0.0, 2.90, 0.10, 0.14, M_GYM_WOOD_DARK)
    # 6 high-back council chairs flanking north & south sides
    for cx_ch in (-1.20, 0.0, 1.20):
        for sgn in (-1.0, 1.0):
            cz_ch = sgn * 0.96
            p.box(cx_ch, 0.46, cz_ch, 0.50, 0.07, 0.48, M_ACC_RED, bevel=0.015)
            p.box(cx_ch, 0.78, cz_ch + sgn * 0.22, 0.50, 0.62, 0.07, M_GYM_WOOD_DARK, bevel=0.012)
            for lx in (-0.20, 0.20):
                for lz in (-0.18, 0.18):
                    p.box(cx_ch + lx, 0.22, cz_ch + lz, 0.055, 0.44, 0.055, M_GYM_WOOD_DARK)
    # Ornate sandstone/gold speaker lectern at head end (+X)
    p.box(2.55, 0.58, 0.0, 0.58, 1.12, 0.62, M_SANDSTONE, bevel=0.02)
    p.box(2.55, 1.18, 0.0, 0.68, 0.10, 0.74, M_GYM_WOOD_DARK, rot_z=-16.0, bevel=0.01)
    p.box(2.85, 0.80, 0.0, 0.04, 0.36, 0.32, M_ACC_YELLOW, bevel=0.008)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S02_CouncilTable.fbx"))


def build_prop_gym_hoop_wall_bars() -> str:
    clear_scene()
    p = _PropBuilder("Prop_GymHoopWallBars")
    # Classic German Sprossenwand (left side, x=-1.15..-0.15)
    for sx in (-1.25, -0.25):
        p.box(sx, 1.25, -0.32, 0.07, 2.48, 0.14, M_GYM_WOOD_DARK, bevel=0.01)
        p.box(sx, 0.06, -0.32, 0.16, 0.12, 0.22, M_METAL_DARK)
    for ri in range(12):
        ry = 0.24 + ri * 0.19
        rz = -0.32 + (0.08 if ri == 11 else 0.0)
        p.cyl(-0.75, ry, rz, 0.024, 0.96, M_GYM_WOOD, segs=8, rot_z=90.0)
    # Wall-mounted steel cantilever basketball hoop frame (right side, x=+1.0)
    p.box(1.0, 1.80, -0.32, 0.18, 3.60, 0.20, M_METAL_DARK, bevel=0.012)
    p.box(1.0, 0.06, -0.32, 0.42, 0.12, 0.38, M_METAL_DARK)
    # Diagonal truss arms projecting forward to backboard
    p.box(1.0, 2.86, 0.28, 0.12, 0.12, 1.12, M_METAL_DARK)
    p.box(1.0, 2.46, 0.28, 0.10, 0.10, 1.18, M_METAL_DARK, rot_x=-20.0)
    # Backboard + target square + red rim + stylized net cone
    p.box(1.0, 3.05, 0.86, 1.72, 1.05, 0.06, M_FRAME_WHITE, bevel=0.012)
    p.box(1.0, 3.05, 0.895, 1.68, 1.00, 0.015, M_ACC_RED)
    p.box(1.0, 3.05, 0.906, 1.54, 0.86, 0.015, M_FRAME_WHITE)
    p.box(1.0, 2.92, 0.916, 0.56, 0.42, 0.015, M_ACC_RED)
    p.box(1.0, 2.92, 0.924, 0.46, 0.32, 0.015, M_FRAME_WHITE)
    # Hoop ring
    for i in range(12):
        a0 = i * (2.0 * math.pi / 12.0)
        p.box(1.0 + 0.24 * math.cos(a0), 2.74, 1.14 + 0.24 * math.sin(a0), 0.13, 0.032, 0.032, M_ACC_RED, rot_y=-math.degrees(a0) + 90.0)
    p.cyl(1.0, 2.52, 1.14, 0.20, 0.40, M_FRAME_WHITE, segs=12, radius_top=0.24)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S02_GymHoopWallBars.fbx"))


def build_prop_bakery_stone_oven() -> str:
    clear_scene()
    p = _PropBuilder("Prop_BakeryStoneOven")
    # Brick-and-sandstone dome Steinbackofen (left/back side x=-0.85)
    p.box(-0.85, 0.42, 0.0, 1.85, 0.84, 1.48, M_CLINKER, bevel=0.02)
    p.box(-0.85, 0.88, 0.04, 1.98, 0.10, 1.62, M_SANDSTONE, bevel=0.015)
    p.box(-0.85, 1.42, -0.06, 1.72, 1.00, 1.28, M_CLINKER_WARM, bevel=0.08)
    # Glowing ember hearth arch opening facing +Z
    p.box(-0.85, 1.18, 0.54, 0.82, 0.48, 0.18, M_METAL_DARK)
    p.box(-0.85, 1.16, 0.46, 0.68, 0.36, 0.12, M_EMIT_AMBER)
    # Copper chimney hood & exhaust flue
    p.cyl(-0.85, 2.28, -0.10, 0.24, 0.88, M_COPPER, segs=12, radius_top=0.18)
    # Paired bakery wooden sales counter + terrazzo top + glass pastry display case (right side x=+1.1)
    p.box(1.10, 0.48, 0.05, 1.78, 0.94, 0.78, M_GYM_WOOD, bevel=0.015)
    p.box(1.10, 0.98, 0.05, 1.86, 0.07, 0.88, M_TERRAZZO_CREAM, bevel=0.01)
    p.box(1.10, 1.24, 0.18, 1.62, 0.44, 0.52, M_GLASS, bucket="V6_Glass_Col")
    p.box(1.10, 1.47, 0.18, 1.66, 0.03, 0.56, M_COPPER)
    for dx in (0.48, 1.10, 1.72):
        p.cyl(dx, 1.10, 0.18, 0.14, 0.08, M_SANDSTONE_OCHRE, segs=10)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S02_BakeryStoneOven.fbx"))


def build_prop_school_chalk_wall() -> str:
    clear_scene()
    p = _PropBuilder("Prop_SchoolChalkWall")
    # Classic German 3-flügelige grüne Pylonen-Schultafel (3.8m wide x 2.3m tall)
    for px in (-1.05, 1.05):
        p.box(px, 1.22, -0.14, 0.11, 2.44, 0.12, M_METAL_DARK)
        p.box(px, 0.05, -0.10, 0.24, 0.10, 0.42, M_METAL_DARK)
    # Center green slate board
    p.box(0.0, 1.45, -0.02, 2.15, 1.22, 0.05, M_FRAME_ANO, bevel=0.008)
    p.box(0.0, 1.45, 0.015, 2.04, 1.10, 0.02, M_ACC_GREEN)
    # Left & right open hinged wings
    for sgn in (-1.0, 1.0):
        p.box(sgn * 1.60, 1.45, -0.01, 1.04, 1.20, 0.04, M_FRAME_ANO, bevel=0.006)
        p.box(sgn * 1.60, 1.45, 0.016, 0.94, 1.08, 0.02, M_ACC_GREEN)
    # Aluminum chalk tray
    p.box(0.0, 0.82, 0.08, 2.22, 0.05, 0.16, M_FRAME_ANO)
    # Classic wooden Lehrerpult (teacher desk) neatly in front (+Z = 0.88m)
    p.box(0.0, 0.74, 0.88, 1.38, 0.06, 0.72, M_GYM_WOOD, bevel=0.01)
    p.box(-0.42, 0.42, 0.88, 0.42, 0.58, 0.62, M_GYM_WOOD_DARK, bevel=0.01)
    for lx in (0.60, -0.60):
        for lz in (0.58, 1.18):
            p.box(lx, 0.36, lz, 0.055, 0.72, 0.055, M_METAL_DARK)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S02_SchoolChalkWall.fbx"))


def main() -> None:
    os.makedirs(OUT_DIR, exist_ok=True)
    exported = [
        build_altstadt_rathaus(),
        build_grundschule(),
        build_turnhalle_lazarett(),
        build_markt_apotheke(),
        build_kirche_pfarrheim(),
        build_postamt_ost(),
        build_eisenwaren_sued(),
        build_baeckerei_sw(),
        build_nordtor_wache(),
        build_buergerhaus_no(),
        build_prop_church_altar_pulpit(),
        build_prop_council_table(),
        build_prop_gym_hoop_wall_bars(),
        build_prop_bakery_stone_oven(),
        build_prop_school_chalk_wall(),
    ]
    print(f"[build_poi_v6_sector02] Exported {len(exported)} assets -> {OUT_DIR}")
    for path in exported:
        print(f"  OK {os.path.basename(path)} ({os.path.getsize(path) // 1024} KB)")


if __name__ == "__main__":
    main()
