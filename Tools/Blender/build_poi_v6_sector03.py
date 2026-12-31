"""
ZSE POI V6 Sector 03 Builder — Map03_Klaerwerk (10 POIs + 5 Hero Props)
======================================================================
Single-owner Blender 5.0 script generating all 15 unique FBX assets under:
  Assets/_Project/Art/Models/Environment/POI_V6/S03/

Buildings (10 bespoke architectural silhouettes, ONLY Mat_POI_S03_* materials):
  1. POI_V6_S03_klaerwerk_labor.fbx
  2. POI_V6_S03_pumpwerk_rechen.fbx
  3. POI_V6_S03_schleusenhaus.fbx
  4. POI_V6_S03_vereinsheim_triage.fbx
  5. POI_V6_S03_schlammhalle.fbx
  6. POI_V6_S03_trafo_nord.fbx
  7. POI_V6_S03_gaertnerei.fbx
  8. POI_V6_S03_anglerheim.fbx
  9. POI_V6_S03_duengerlager.fbx
 10. POI_V6_S03_ostufer_bunker.fbx

Hero Interior Props (5 bespoke multi-material props, ONLY Mat_POI_S03_*):
 11. POI_V6_Prop_S03_WaterLabBench.fbx
 12. POI_V6_Prop_S03_PumpUnitSkid.fbx
 13. POI_V6_Prop_S03_LockControlDesk.fbx
 14. POI_V6_Prop_S03_GreenhousePottingTable.fbx
 15. POI_V6_Prop_S03_DieselGenerator.fbx

CLI:
  blender --background --python Tools/Blender/build_poi_v6_sector03.py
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
    _unity_rot_to_blender,
    b2u,
    clear_scene,
    export_poi_v6_fbx,
    sign_atlas_uv_rect,
    u2b,
)

REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
BLD_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Data", "Maps", "sector_03_klaerwerk", "buildings")
OUT_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "POI_V6", "S03")

# Canonical S03 Sign Atlas material (2x4 grid, slot 0 = top-left):
#   0: KLAERWERK     | 1: PUMPWERK
#   2: SCHLAMMHALLE  | 3: SCHLEUSE
#   4: GAERTNEREI    | 5: ANGLERHEIM
#   6: VEREINSHEIM   | 7: WACHBUNKER
M_SIGN = "Mat_POI_S03_SignAtlas"

# S03 Dedicated PBR Material Palette (11 baked sets + approved tints + utilities)
M_BOARD = "Mat_POI_S03_BoardFormConcrete"
M_BOARD_DARK = "Mat_POI_S03_BoardFormConcrete_Dark"
M_BOARD_LIGHT = "Mat_POI_S03_BoardFormConcrete_Light"
M_PETROL = "Mat_POI_S03_PetrolSteelCladding"
M_PETROL_DARK = "Mat_POI_S03_PetrolSteelCladding_Dark"
M_TARRED = "Mat_POI_S03_TarredTimber"
M_TARRED_WARM = "Mat_POI_S03_TarredTimber_Warm"
M_TARRED_DARK = "Mat_POI_S03_TarredTimber_Dark"
M_GRATING = "Mat_POI_S03_SteelGratingFloor"
M_LAB_TILE = "Mat_POI_S03_WaterLabTiles"
M_LAB_TILE_LIGHT = "Mat_POI_S03_WaterLabTiles_Light"
M_BARN = "Mat_POI_S03_GalvanizedBarn"
M_BARN_DARK = "Mat_POI_S03_GalvanizedBarn_Dark"
M_BARN_LIGHT = "Mat_POI_S03_GalvanizedBarn_Light"
M_BUNKER = "Mat_POI_S03_BunkerConcrete"
M_BUNKER_DARK = "Mat_POI_S03_BunkerConcrete_Dark"
M_BUNKER_LIGHT = "Mat_POI_S03_BunkerConcrete_Light"
M_BITUMEN = "Mat_POI_S03_BitumenRoofMembrane"
M_BITUMEN_DARK = "Mat_POI_S03_BitumenRoofMembrane_Dark"
M_BITUMEN_SLATE = "Mat_POI_S03_BitumenRoofMembrane_Slate"
M_PLANK = "Mat_POI_S03_ClubhousePlankFloor"
M_PLANK_WARM = "Mat_POI_S03_ClubhousePlankFloor_Warm"
M_RUST = "Mat_POI_S03_RustPipeMetal"
M_RUST_RED = "Mat_POI_S03_RustPipeMetal_Red"
M_RUST_DARK = "Mat_POI_S03_RustPipeMetal_Dark"
M_ACOUSTIC = "Mat_POI_S03_AcousticLabWall"
M_ACOUSTIC_CREAM = "Mat_POI_S03_AcousticLabWall_Cream"
M_ACOUSTIC_WARM = "Mat_POI_S03_AcousticLabWall_Warm"

M_METAL_DARK = "Mat_POI_S03_MetalDark"
M_METAL_ZINC = "Mat_POI_S03_MetalZinc"
M_STEEL_TRUSS = "Mat_POI_S03_SteelTruss"
M_FRAME_ANO = "Mat_POI_S03_FrameAnodized"
M_FRAME_WHITE = "Mat_POI_S03_FrameWhite"
M_FRAME_WOOD = "Mat_POI_S03_FrameWood"
M_DOOR = "Mat_POI_S03_Door"
M_DOOR_METAL = "Mat_POI_S03_DoorMetal"
M_STAIR = "Mat_POI_S03_Stair"
M_PLINTH = "Mat_POI_S03_Plinth"
M_WOOD_TRIM = "Mat_POI_S03_WoodTrim"
M_ACC_RED = "Mat_POI_S03_AccentRed"
M_ACC_YELLOW = "Mat_POI_S03_AccentYellow"
M_ACC_GREEN = "Mat_POI_S03_AccentGreen"
M_ACC_BLUE = "Mat_POI_S03_AccentBlue"
M_GLASS = "Mat_POI_S03_Glass_Clear"
M_GLASS_TINT = "Mat_POI_S03_Glass_Tinted"
M_GLASS_FROST = "Mat_POI_S03_Glass_Frosted"
M_EMIT_WARM = "Mat_POI_S03_Emissive_Warm"
M_EMIT_COOL = "Mat_POI_S03_Emissive_Cool"
M_EMIT_RED = "Mat_POI_S03_Emissive_RedCross"
M_EMIT_AMBER = "Mat_POI_S03_Emissive_Amber"
M_EMIT_CYAN = "Mat_POI_S03_Emissive_Cyan"


def _make_builder(json_file: str) -> PoiV6Builder:
    clear_scene()
    return PoiV6Builder(os.path.join(BLD_DIR, json_file), "S03")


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
    """Manifold S03 signage plaque using verified poi_v6_common.add_sign_plaque_unity."""
    b.add_sign_plaque_unity(
        cx, cy, cz, width, height, depth,
        face_dir=face_dir,
        mat_name=M_SIGN,
        uv_rect=sign_atlas_uv_rect(slot_idx),
        frame_mat=frame_mat,
        back_mat=back_mat,
    )


def _hazard_band(
    b: PoiV6Builder,
    cx: float,
    cy: float,
    cz: float,
    length: float,
    height: float,
    depth: float,
    face_dir: str = "",
    seg_w: float = 0.55,
    axis: str = "X",
    stripes: int = 8,
    skip_ranges: Optional[list[tuple[float, float]]] = None,
) -> None:
    """Segmented yellow/black hazard stripe band with optional world-axis door skip intervals."""
    n = max(2, int(stripes))
    seg = length / float(n)
    for i in range(n):
        off = -length * 0.5 + (i + 0.5) * seg
        pos_axis = (cx if axis.upper() == "X" else cz) + off
        if skip_ranges and any(r0 <= pos_axis + seg * 0.5 and pos_axis - seg * 0.5 <= r1 for r0, r1 in skip_ranges):
            continue
        mat_s = M_ACC_YELLOW if i % 2 == 0 else M_METAL_DARK
        if axis.upper() == "X":
            b.add_box_unity("V6_Detail_NoCol", cx + off, cy, cz, seg - 0.01, height, depth, mat_s)
        else:
            b.add_box_unity("V6_Detail_NoCol", cx, cy, cz + off, depth, height, seg - 0.01, mat_s)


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
    """Industrial recessed steel louver intake bank."""
    if face_dir in ("E", "W"):
        sgn = 1.0 if face_dir == "E" else -1.0
        b.add_box_unity("V6_Detail_NoCol", cx, cy, cz, 0.14, height, width, M_METAL_DARK, bevel=0.015)
        for i in range(slats):
            ly = cy - height * 0.42 + i * (height * 0.84 / max(1, slats - 1))
            b.add_box_unity("V6_Detail_NoCol", cx + sgn * 0.06, ly, cz, 0.10, 0.07, width - 0.14, M_METAL_ZINC, rot_z_deg=-sgn * 25.0)
    else:
        sgn = 1.0 if face_dir == "N" else -1.0
        b.add_box_unity("V6_Detail_NoCol", cx, cy, cz, width, height, 0.14, M_METAL_DARK, bevel=0.015)
        for i in range(slats):
            ly = cy - height * 0.42 + i * (height * 0.84 / max(1, slats - 1))
            b.add_box_unity("V6_Detail_NoCol", cx, ly, cz + sgn * 0.06, width - 0.14, 0.07, 0.10, M_METAL_ZINC, rot_x_deg=sgn * 25.0)


# ---------------------------------------------------------------------------
# Lightweight Standalone Prop Mesh Builder (strictly Mat_POI_S03_*)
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
# 10 Bespoke S03 Building Builders
# ---------------------------------------------------------------------------

def build_klaerwerk_labor() -> str:
    """24x18m C-/U-shaped treatment plant main building & water lab (2G fh=4.0m)."""
    b = _make_builder("building_klaerwerk_labor.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.8, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_LAB_TILE if rid in ("water_lab", "locker_washroom")
            else (M_GRATING if rid == "chemical_storage" else M_BOARD_LIGHT)
        ),
        slab_thick=0.14,
    )
    b.build_ceilings(
        ceil_mat_fn=lambda fi, rid, rt: M_ACOUSTIC if rid in ("entry_hall", "control_room", "office_archive", "radio_room") else M_BOARD_LIGHT,
        slab_thick=0.16,
    )

    def ext_mat(fi, rid, rt):
        return M_BOARD if fi == 0 else M_PETROL

    def win_style(fi, x, z, dr, kind):
        if kind == "WIN_SHOP" or (fi == 1 and dr in ("E", "N") and x >= 5):
            return "ribbon_clinic"
        return "industrial_grid"

    b.build_exterior_walls(
        ext_mat_fn=ext_mat,
        int_mat_fn=lambda fi, rid, rt: M_LAB_TILE if rid in ("water_lab", "locker_washroom") else M_ACOUSTIC,
        wt_ext=0.36,
        window_style_fn=win_style,
        frame_mat=M_FRAME_ANO,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_BOARD_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
        parapet_height=0.62,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_LAB_TILE if rid in ("water_lab", "locker_washroom") else M_ACOUSTIC,
        wt_int=0.16,
        door_trim_mat=M_FRAME_ANO,
        skirting_mat=M_METAL_DARK,
    )
    b.build_roof("flat", M_BITUMEN, trim_mat=M_METAL_ZINC, gable_mat=M_PETROL_DARK, parapet_h=0.58, skylights=4, glass_mat=M_GLASS)

    # Architectural horizontal petrol-steel & concrete belt cornices
    b.add_belt_cornice(4.02, M_BOARD_DARK, proj=0.12, height=0.28, floor_idx=0)
    b.add_belt_cornice(8.02, M_ACC_YELLOW, proj=0.06, height=0.12, floor_idx=1)

    # Vertical anodized aluminum sun-shading louver fins on F1 West front (clear of main door)
    for fz in (-7.2, -5.8, -4.4, 4.4, 5.8, 7.2):
        b.add_box_unity("V6_Detail_NoCol", -12.32, 6.05, fz, 0.30, 2.85, 0.06, M_FRAME_ANO, bevel=0.008)

    # Wide cantilevered West entrance canopy (x=-12.0, centered on door (0,4,W) -> z=0.0)
    b.add_entrance_canopy(-12.0, 0.0, width=8.6, depth=2.9, y_mount=3.48, face_dir="W", deck_mat=M_PETROL_DARK, trim_mat=M_ACC_YELLOW, steel_mat=M_STEEL_TRUSS, posts=True)
    b.add_box_unity("V6_Detail_NoCol", -13.45, 3.34, 0.0, 1.9, 0.05, 6.8, M_EMIT_COOL)

    # East courtyard canopy & steel access catwalk bridging C-recess (x=6.0..8.6)
    b.add_entrance_canopy(6.0, 0.0, width=4.6, depth=2.4, y_mount=3.45, face_dir="E", deck_mat=M_STEEL_TRUSS, trim_mat=M_ACC_YELLOW, steel_mat=M_METAL_DARK, posts=True)
    # Recessed glazed upper bridge parapet accent inside courtyard (framing the 4 clarifier basins!)
    b.add_box_unity("V6_Detail_NoCol", 6.26, 4.18, 0.0, 0.14, 0.24, 6.0, M_PETROL_DARK)
    # North chemical loading bay raised sectional door framing (1,8,N -> x=-9.0, z=9.0)
    b.add_sectional_door(-9.0, 0.0, 9.22, width=3.4, height=3.45, face_dir="N", panel_mat=M_BARN_DARK, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.78, slats=6)

    # Rooftop HVAC cluster, exhaust vents & exterior flanged water sample pipes toward basins
    for hx, hz in ((-7.2, -5.5), (-7.0, 5.2), (1.0, 5.6)):
        b.add_rooftop_hvac(hx, hz, 8.16, size=(2.6, 1.15, 1.65), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK, duct_dir="X")
    b.add_chimney_stack(2.2, -6.2, 8.16, height=3.2, radius=0.26, mat_name=M_RUST, cap_mat=M_METAL_DARK, bands_mat=M_ACC_YELLOW)
    b.add_industrial_pipes(
        [(11.5, 8.85, 6.4), (12.35, 8.85, 6.4), (12.35, 0.85, 6.4), (12.35, 0.85, 8.2)],
        radius=0.14, mat_name=M_RUST, flange_mat=M_ACC_BLUE, add_flanges=True,
    )
    b.add_industrial_pipes(
        [(11.5, 8.85, 5.7), (12.35, 8.85, 5.7), (12.35, 0.85, 5.7), (12.35, 0.85, 8.2)],
        radius=0.11, mat_name=M_METAL_ZINC, flange_mat=M_ACC_YELLOW, add_flanges=True,
    )

    # Interior cool lab LED light bars
    for lz in (-1.2, 1.2):
        b.add_box_unity("V6_Detail_NoCol", 1.2, 3.82, lz, 7.6, 0.05, 0.20, M_EMIT_COOL)
        b.add_box_unity("V6_Detail_NoCol", 1.2, 7.82, lz, 7.6, 0.05, 0.20, M_EMIT_CYAN)

    # KLAERWERK Signs (Slot 0)
    _sign(b, -15.16, 4.18, 0.0, width=6.2, height=1.22, depth=0.14, face_dir="W", slot_idx=0, frame_mat=M_ACC_YELLOW)
    _sign(b, 6.32, 8.58, 0.0, width=4.8, height=0.96, depth=0.12, face_dir="E", slot_idx=0, frame_mat=M_ACC_YELLOW)
    _sign(b, -1.8, 4.65, -9.38, width=5.0, height=1.02, depth=0.12, face_dir="S", slot_idx=0, frame_mat=M_ACC_YELLOW)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S03_klaerwerk_labor.fbx"))


def build_pumpwerk_rechen() -> str:
    """20x14m pump & screen hall (2G fh=4.2m, soaring shed roof + bridge crane + pipe manifolds)."""
    b = _make_builder("building_pumpwerk_rechen.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.8, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_LAB_TILE if rid == "switchgear_room"
            else (M_BOARD_LIGHT if rid == "office_archive" else M_GRATING)
        ),
        slab_thick=0.14,
    )
    # Omit top ceiling on F1 so maintenance gallery opens up to sloped shed roof, trusses & yellow bridge crane!
    b.build_ceilings(
        ceil_mat_fn=lambda fi, rid, rt: M_BOARD_LIGHT if rid == "switchgear_room" else M_STEEL_TRUSS,
        omit_top_ceiling=True,
        slab_thick=0.16,
    )
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_BOARD if fi == 0 else M_PETROL,
        int_mat_fn=lambda fi, rid, rt: M_LAB_TILE_LIGHT if rid == "switchgear_room" else M_BOARD_LIGHT,
        wt_ext=0.36,
        window_style_fn=lambda fi, x, z, dr, kind: "clerestory_gym" if fi == 1 else "industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_BOARD_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_LAB_TILE_LIGHT if rid in ("switchgear_room", "office_archive") else M_BOARD_LIGHT,
        wt_int=0.18,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_ACC_YELLOW,
    )
    # V6_Roof_Shed_Col!
    b.build_roof("shed", M_BARN_DARK, trim_mat=M_METAL_ZINC, gable_mat=M_PETROL_DARK, overhang=0.55, pitch_deg=10.0, ridge_axis="X")

    # Raised industrial sectional gates over South (4,0,S -> x=-1.0, z=-7.0) and East (9,3,E -> x=10.0, z=0.0)
    # East gate narrowed to 2.20m so jambs clear adjacent WIN (z=-2.0) and WIN_BROKEN (z=+2.0).
    b.add_sectional_door(-1.0, 0.0, -7.22, width=3.6, height=3.55, face_dir="S", panel_mat=M_BARN_DARK, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.78, slats=7)
    b.add_sectional_door(10.22, 0.0, 0.0, width=2.20, height=3.55, face_dir="E", panel_mat=M_BARN_DARK, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.78, slats=7)

    # Massive exterior flanged intake/discharge pipe manifolds emerging toward the clarifiers (West/SW, strictly south of D_EXT (2,1,W) at z=-4.0!)
    for pz, rad, col_f in ((-6.35, 0.24, M_ACC_BLUE), (-5.70, 0.20, M_ACC_YELLOW), (-5.12, 0.18, M_ACC_BLUE)):
        b.add_industrial_pipes(
            [(-6.0, 1.95, pz), (-8.8, 1.95, pz), (-8.8, 0.65, pz), (-10.6, 0.65, pz)],
            radius=rad, mat_name=M_RUST, flange_mat=col_f, add_flanges=True,
        )
    # Vertical sludge riser pipes along South wall
    for px in (6.5, 7.6):
        b.add_industrial_pipes(
            [(px, 0.25, -7.45), (px, 7.45, -7.45), (px, 7.45, -6.95)],
            radius=0.18, mat_name=M_RUST_DARK, flange_mat=M_ACC_YELLOW, add_flanges=True,
        )

    # Interior wall-to-wall steel Warren roof trusses (x=-4..+10) flush against sloped shed roof deck underside!
    _pw_tan = math.tan(math.radians(10.0))
    _pw_cos = math.cos(math.radians(10.0))
    b.add_steel_truss_roof(
        3.0, 0.0, span_x=14.0, span_z=12.4, y_eave=8.10, rise=0.64, count=5,
        mat_name=M_STEEL_TRUSS, axis="X", chord_w=0.16, flat_top=True,
        post_positions=[-5.0, -2.5, 0.0, 2.5, 4.5],
        y_top_fn=lambda z: 8.40 + (z + 7.0) * _pw_tan - 0.09 / _pw_cos,
    )
    b.add_bridge_crane(2.8, 0.0, span=11.6, rail_len=12.4, y_rail=6.95, mat_yellow=M_ACC_YELLOW, mat_dark=M_METAL_DARK, axis="X", hoist_pos=0.38)
    # Interior mezzanine pipe runs
    b.add_industrial_pipes([(-3.5, 4.95, -5.8), (8.8, 4.95, -5.8)], radius=0.16, mat_name=M_RUST, flange_mat=M_ACC_BLUE)
    b.add_industrial_pipes([(-3.5, 5.45, -5.8), (8.8, 5.45, -5.8)], radius=0.12, mat_name=M_METAL_ZINC, flange_mat=M_ACC_YELLOW)

    # Belt cornice + roof exhaust vent + overhead crane warning light
    b.add_belt_cornice(4.22, M_ACC_YELLOW, proj=0.07, height=0.14, floor_idx=0)
    b.add_rooftop_hvac(-5.8, 2.2, 9.65, size=(2.4, 1.05, 1.5), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", 2.8, 7.62, 0.0, 0.24, 0.06, 9.2, M_EMIT_WARM)

    # PUMPWERK Signs (Slot 1)
    _sign(b, -10.36, 5.45, 2.2, width=5.0, height=1.02, depth=0.12, face_dir="W", slot_idx=1, frame_mat=M_ACC_YELLOW)
    _sign(b, 2.2, 5.45, -7.38, width=5.0, height=1.02, depth=0.12, face_dir="S", slot_idx=1, frame_mat=M_ACC_YELLOW)
    _sign(b, 10.36, 5.45, 0.0, width=4.6, height=0.96, depth=0.12, face_dir="E", slot_idx=1, frame_mat=M_ACC_YELLOW)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S03_pumpwerk_rechen.fbx"))


def build_schleusenhaus() -> str:
    """16x12m riverside concrete lock control building with cantilevered glazed control cabin (2G fh=3.8m)."""
    b = _make_builder("building_schleusenhaus.json")
    b.build_plinth(M_BUNKER_DARK, bottom_y=-2.0, top_y=-0.06, outset=0.06)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_GRATING if rid == "armory" else M_BOARD_LIGHT,
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_ACOUSTIC, slab_thick=0.16)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_BUNKER if fi == 0 else M_BOARD,
        int_mat_fn=lambda fi, rid, rt: M_ACOUSTIC,
        wt_ext=0.38,
        window_style_fn=lambda fi, x, z, dr, kind: "panoramic_tower" if (fi == 1 and kind == "WIN_SHOP") else ("bunker_slit" if fi == 0 and dr == "E" else "industrial_grid"),
        frame_mat=M_FRAME_ANO,
        sill_mat=M_BUNKER_DARK,
        lintel_mat=M_BUNKER_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_WOOD_TRIM,
        parapet_height=0.68,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_ACOUSTIC, wt_int=0.18, door_trim_mat=M_METAL_DARK, skirting_mat=M_ACC_YELLOW)
    b.build_roof("flat", M_BITUMEN, trim_mat=M_METAL_DARK, gable_mat=M_BUNKER_DARK, parapet_h=0.62)

    # Iconic far-cantilevering glazed sluice control cabin facing East toward the lock bridge!
    # East exterior wall sits at x=+8.0 (stairwell col x=7 is x=6..8), so cabin x starts strictly at x>=8.04!
    cab_cx, cab_cz, cab_base = 10.24, -0.8, 4.18
    b.add_cantilever_control_cabin(
        cab_cx, cab_cz, cab_base,
        width=4.4, depth=5.2, height=3.15,
        wall_mat=M_PETROL_DARK, frame_mat=M_METAL_DARK, glass_mat=M_GLASS_TINT, roof_mat=M_METAL_DARK, cant_angle_deg=11.0,
    )
    # Massive diagonal reinforced-concrete cantilever support brackets under cabin (strictly outside x=8.18 wall face!)
    for sz in (-2.5, 0.9):
        b.add_beam_between_unity("V6_Detail_NoCol", (8.24, 1.85, sz), (11.6, cab_base + 0.15, sz), 0.36, 0.42, M_BUNKER_DARK, bevel=0.02)
    # Steel catwalk grating wrap + yellow safety handrail around the cantilevered cabin base
    b.add_box_unity("V6_Detail_NoCol", 10.4, cab_base - 0.08, cab_cz, 4.8, 0.12, 6.2, M_GRATING)
    for rz in (-3.85, 2.25):
        b.add_box_unity("V6_Detail_NoCol", 10.45, cab_base + 0.98, rz, 4.8, 0.06, 0.06, M_ACC_YELLOW)
        for px in (8.3, 10.3, 12.4):
            b.add_box_unity("V6_Detail_NoCol", px, cab_base + 0.48, rz, 0.06, 1.0, 0.06, M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", 12.80, cab_base + 0.98, cab_cz, 0.06, 0.06, 6.1, M_ACC_YELLOW)
    b.add_box_unity("V6_Detail_NoCol", 12.80, cab_base + 0.48, cab_cz, 0.06, 1.0, 0.06, M_METAL_DARK)

    # South entrance canopy & amber lock-warning beacon masts + radar mast
    b.add_entrance_canopy(1.0, -6.0, width=4.6, depth=2.3, y_mount=3.20, face_dir="S", deck_mat=M_PETROL_DARK, trim_mat=M_ACC_RED, steel_mat=M_STEEL_TRUSS, posts=True)
    _hazard_band(b, 1.0, 0.30, -6.24, 6.8, 0.24, 0.06, axis="X", stripes=10, skip_ranges=[(0.12, 1.88)])
    b.add_cyl_unity("V6_Detail_NoCol", 11.1, 7.65, -0.8, 0.09, 0.22, M_EMIT_AMBER, segs=10)
    b.add_cyl_unity("V6_Detail_NoCol", 3.5, 9.75, 2.8, 0.06, 3.8, M_METAL_ZINC, segs=8)
    b.add_box_unity("V6_Detail_NoCol", 3.5, 11.2, 2.8, 1.6, 0.06, 0.06, M_METAL_DARK)
    b.add_cyl_unity("V6_Detail_NoCol", 3.5, 11.68, 2.8, 0.11, 0.22, M_EMIT_RED, segs=10)

    # Interior cyan instrument glow inside cabin
    b.add_box_unity("V6_Detail_NoCol", 10.6, cab_base + 1.05, cab_cz, 0.35, 0.14, 2.8, M_EMIT_CYAN)

    # SCHLEUSE Signs (Slot 3)
    _sign(b, 1.0, 3.85, -8.56, width=4.4, height=0.90, depth=0.12, face_dir="S", slot_idx=3, frame_mat=M_ACC_RED)
    _sign(b, -8.38, 4.45, 0.0, width=4.6, height=0.92, depth=0.12, face_dir="W", slot_idx=3, frame_mat=M_ACC_RED)
    _sign(b, 12.68, cab_base + 0.38, cab_cz, width=3.8, height=0.72, depth=0.10, face_dir="E", slot_idx=3, frame_mat=M_ACC_RED)
    b.add_downspouts(M_METAL_DARK)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S03_schleusenhaus.fbx"))


def build_vereinsheim_triage() -> str:
    """18x14m allotment clubhouse & medical triage wing (1G fh=4.2m, Gable roof -> CheckD!)."""
    b = _make_builder("building_vereinsheim_triage.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_LAB_TILE if rid in ("triage_ward", "kitchen") else M_PLANK_WARM,
        slab_thick=0.12,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_ACOUSTIC_CREAM, slab_thick=0.14)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_ACOUSTIC_CREAM if rid == "triage_ward" else M_TARRED_WARM,
        int_mat_fn=lambda fi, rid, rt: M_LAB_TILE if rid in ("triage_ward", "kitchen") else M_ACOUSTIC_WARM,
        wt_ext=0.32,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if kind == "WIN_SHOP" else "standard",
        frame_mat=M_FRAME_WOOD,
        sill_mat=M_PLINTH,
        lintel_mat=M_WOOD_TRIM,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_LAB_TILE if rid in ("triage_ward", "kitchen") else M_ACOUSTIC_WARM,
        wt_int=0.16,
        door_trim_mat=M_WOOD_TRIM,
        skirting_mat=M_WOOD_TRIM,
    )
    # Steep Gable Roof (V6_Roof_Gable_Col -> satisfies CheckD on Map03!)
    b.build_roof(
        "gable", M_RUST_RED, trim_mat=M_WOOD_TRIM, gable_mat=M_ACOUSTIC_CREAM,
        overhang=0.68, pitch_deg=31.0, ridge_axis="X", chimney=True, dormers=True, glass_mat=M_GLASS,
    )

    # Cozy dark-brick/concrete base wainscot ring around lower facade + horizontal wood trim band
    b.add_belt_cornice(1.05, M_BOARD_DARK, proj=0.06, height=0.16, floor_idx=0)
    # Generous covered timber veranda filling SW cutout (x=-7.0..1.0, z=-7.0..-5.0)
    b.add_box_unity("V6_Plinth_Col", -3.0, -0.82, -6.0, 8.2, 1.52, 2.2, M_PLINTH, vc_mode="plinth")
    b.add_box_unity("V6_HeroSolid_Col", -3.0, -0.01, -6.0, 8.2, 0.10, 2.2, M_PLANK, vc_mode="floor")
    b.add_entrance_canopy(-3.0, -5.0, width=8.2, depth=2.15, y_mount=3.45, face_dir="S", deck_mat=M_TARRED_DARK, trim_mat=M_WOOD_TRIM, steel_mat=M_TARRED_WARM, posts=True)
    # Veranda railing leaving center path open to door (2,1,S -> x=-4.0, z=-5.0)
    b.add_box_unity("V6_Detail_NoCol", -1.2, 0.56, -7.02, 3.6, 0.08, 0.10, M_WOOD_TRIM)
    b.add_box_unity("V6_Detail_NoCol", -1.2, 0.94, -7.02, 3.6, 0.08, 0.12, M_WOOD_TRIM)
    for rx in (-2.9, -2.0, -1.1, -0.2, 0.7):
        b.add_box_unity("V6_Detail_NoCol", rx, 0.48, -7.02, 0.08, 0.92, 0.08, M_TARRED_WARM)
    # Warm veranda strip lighting
    b.add_box_unity("V6_Detail_NoCol", -3.0, 3.30, -5.9, 5.8, 0.05, 0.14, M_EMIT_WARM)

    # 3D illuminated Red Cross markers on the triage wing (East & South)
    b.add_red_cross_3d(9.26, 2.95, 3.5, size=1.18, depth=0.14, face_dir="E", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(4.0, 3.05, -7.28, size=1.12, depth=0.14, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)

    # VEREINSHEIM Signs (Slot 6 — yellow/red enamel reading VEREINSHEIM / SANITAETSZELT)
    _sign(b, -3.0, 3.88, -7.36, width=5.4, height=1.08, depth=0.12, face_dir="S", slot_idx=6, frame_mat=M_ACC_RED)
    _sign(b, 9.36, 3.65, -2.2, width=4.4, height=0.88, depth=0.12, face_dir="E", slot_idx=6, frame_mat=M_ACC_RED)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S03_vereinsheim_triage.fbx"))


def build_schlammhalle() -> str:
    """22x12m steel-truss sludge drying hall (1G fh=5.6m, Shed roof + skylight + 2 giant gates)."""
    b = _make_builder("building_schlammhalle.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.8, top_y=-0.06, outset=0.05)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_GRATING if rid == "sludge_bay" else M_BOARD_DARK, slab_thick=0.14)
    # Open soaring drying hall right up to steel Warren trusses & shed skylight!
    b.build_ceilings(omit_top_ceiling=True)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_PETROL if rid == "sludge_bay" else M_BARN,
        int_mat_fn=lambda fi, rid, rt: M_BOARD_LIGHT,
        wt_ext=0.34,
        window_style_fn=lambda fi, x, z, dr, kind: "clerestory_gym" if dr == "N" else "industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_PETROL_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_BOARD_LIGHT, wt_int=0.18, door_trim_mat=M_METAL_DARK, skirting_mat=M_ACC_YELLOW)
    b.build_roof("shed", M_BARN_DARK, trim_mat=M_METAL_ZINC, gable_mat=M_PETROL_DARK, overhang=0.55, pitch_deg=11.0, ridge_axis="X")

    # Continuous raised translucent skylight monitor along high North roof edge
    b.add_box_unity("V6_Detail_NoCol", -1.0, 6.85, 3.2, 16.5, 0.72, 2.2, M_METAL_DARK, bevel=0.02)
    b.add_box_unity("V6_Glass_Col", -1.0, 6.88, 2.08, 16.0, 0.60, 0.05, M_GLASS)
    b.add_box_unity("V6_Glass_Col", -1.0, 6.88, 4.32, 16.0, 0.60, 0.05, M_GLASS)
    b.add_box_unity("V6_Roof_Shed_Col", -1.0, 7.26, 3.2, 16.9, 0.14, 2.6, M_METAL_ZINC, vc_mode="roof")

    # 2 Giant industrial sliding/sectional gates (South (2,0,S -> x=-6.0, z=-6.0) & East (10,4,E -> x=11.0, z=3.0))
    b.add_sectional_door(-6.0, 0.0, -6.22, width=4.2, height=4.10, face_dir="S", panel_mat=M_BARN_DARK, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.72, slats=8)
    b.add_sectional_door(11.22, 0.0, 3.0, width=3.8, height=4.10, face_dir="E", panel_mat=M_BARN_DARK, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.72, slats=8)
    # Concrete wainscot dado skirt + hazard bars flanking big gates
    _hazard_band(b, -6.0, 4.38, -6.24, 4.8, 0.24, 0.06, axis="X", stripes=8)
    _hazard_band(b, 11.24, 4.38, 3.0, 4.4, 0.24, 0.06, axis="Z", stripes=8)

    # Interior wall-to-wall steel Warren roof trusses (x=-11..+11) flush against sloped shed roof deck underside!
    _sh_tan = math.tan(math.radians(11.0))
    _sh_cos = math.cos(math.radians(11.0))
    b.add_steel_truss_roof(
        0.0, 1.0, span_x=22.0, span_z=10.6, y_eave=4.95, rise=0.60, count=5,
        mat_name=M_STEEL_TRUSS, axis="X", chord_w=0.16, flat_top=True,
        post_positions=[-3.0, -1.0, 1.0, 3.0, 5.0],
        y_top_fn=lambda z: 5.60 + (z + 4.0) * _sh_tan - 0.09 / _sh_cos,
    )
    b.add_bridge_crane(-2.5, 0.2, span=9.6, rail_len=14.0, y_rail=4.25, mat_yellow=M_ACC_YELLOW, mat_dark=M_METAL_DARK, axis="X", hoist_pos=0.62)

    # Exterior sludge transfer pipe header running along North wall
    b.add_industrial_pipes([(-10.2, 3.85, 6.45), (10.2, 3.85, 6.45)], radius=0.22, mat_name=M_RUST, flange_mat=M_ACC_YELLOW)
    b.add_industrial_pipes([(-10.2, 3.20, 6.45), (10.2, 3.20, 6.45)], radius=0.16, mat_name=M_METAL_ZINC, flange_mat=M_ACC_BLUE)
    b.add_chimney_stack(-7.5, 3.0, 6.85, height=2.6, radius=0.24, mat_name=M_RUST_DARK, cap_mat=M_METAL_DARK, bands_mat=M_ACC_YELLOW)

    # Interior warm sodium-style high-bay strips
    for lx in (-6.5, -1.5, 3.5):
        b.add_box_unity("V6_Detail_NoCol", lx, 4.78, 0.0, 0.24, 0.06, 6.2, M_EMIT_WARM)

    # SCHLAMMHALLE Signs (Slot 2)
    _sign(b, -6.0, 5.08, -6.38, width=5.6, height=1.10, depth=0.12, face_dir="S", slot_idx=2, frame_mat=M_ACC_YELLOW)
    _sign(b, 11.38, 5.08, 3.0, width=4.6, height=0.94, depth=0.12, face_dir="E", slot_idx=2, frame_mat=M_ACC_YELLOW)
    _sign(b, -11.38, 4.85, 0.0, width=4.8, height=0.96, depth=0.12, face_dir="W", slot_idx=2, frame_mat=M_ACC_YELLOW)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S03_schlammhalle.fbx"))


def build_trafo_nord() -> str:
    """14x12m emergency power & BHKW generator station (1G fh=4.8m, Shed roof + 2 exhaust stacks)."""
    b = _make_builder("building_trafo_nord.json")
    b.build_plinth(M_BUNKER_DARK, bottom_y=-1.8, top_y=-0.06, outset=0.05)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_GRATING if rid == "generator_hall" else M_BOARD_DARK, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_BOARD_LIGHT, slab_thick=0.16)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_BOARD if rid == "generator_hall" else M_BUNKER,
        int_mat_fn=lambda fi, rid, rt: M_BOARD_LIGHT,
        wt_ext=0.38,
        window_style="industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_BUNKER_DARK,
        lintel_mat=M_BUNKER_DARK,
        glass_mat=M_GLASS_FROST,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_BOARD_LIGHT, wt_int=0.20, door_trim_mat=M_METAL_DARK, skirting_mat=M_ACC_YELLOW)
    b.build_roof("shed", M_BITUMEN, trim_mat=M_METAL_DARK, gable_mat=M_PETROL_DARK, overhang=0.45, pitch_deg=9.0, ridge_axis="X")

    # Petrol-dark top fascia band + high-voltage hazard stripe band (skipping D_EXT (1,0,S) at x=-4.0 & (6,1,E) at z=-3.0!)
    b.add_belt_cornice(4.48, M_PETROL_DARK, proj=0.10, height=0.42, floor_idx=0)
    _hazard_band(b, 0.0, 0.34, -6.24, 13.6, 0.28, 0.06, axis="X", stripes=14, skip_ranges=[(-4.88, -3.12)])
    _hazard_band(b, 7.24, 0.34, 0.0, 11.6, 0.28, 0.06, axis="Z", stripes=12, skip_ranges=[(-3.88, -2.12)])

    # Large industrial steel ventilation louver banks (clear of windows & doors!)
    _louver_bank(b, -7.24, 2.85, -1.0, width=2.8, height=2.6, face_dir="W", slats=8)
    _louver_bank(b, -7.24, 2.85, 2.0, width=2.2, height=2.4, face_dir="W", slats=7)
    _louver_bank(b, 2.8, 3.15, -6.24, width=3.4, height=2.2, face_dir="S", slats=7)
    _louver_bank(b, 7.24, 3.15, 0.5, width=2.6, height=2.2, face_dir="E", slats=7)

    # Raised industrial generator gate framing East D_EXT (6,1,E -> x=7.0, z=-3.0)
    b.add_sectional_door(7.22, 0.0, -3.0, width=3.2, height=3.55, face_dir="E", panel_mat=M_BARN_DARK, frame_mat=M_ACC_YELLOW, open_fraction=0.78, slats=7)

    # 2 Tall BHKW exhaust silencer chimney stacks on roof + cylindrical horizontal mufflers!
    roof_y = 5.45
    b.add_chimney_stack(3.2, -1.8, roof_y, height=5.2, radius=0.30, mat_name=M_RUST_DARK, cap_mat=M_METAL_DARK, bands_mat=M_ACC_RED)
    b.add_chimney_stack(4.8, -1.8, roof_y, height=4.4, radius=0.28, mat_name=M_RUST_DARK, cap_mat=M_METAL_DARK, bands_mat=M_ACC_YELLOW)
    b.add_cyl_unity("V6_Detail_NoCol", 3.2, roof_y + 0.55, -0.2, 0.52, 2.4, M_METAL_ZINC, segs=16, rot_x_deg=90.0)
    b.add_cyl_unity("V6_Detail_NoCol", 4.8, roof_y + 0.55, -0.2, 0.50, 2.2, M_METAL_ZINC, segs=16, rot_x_deg=90.0)
    # Rooftop porcelain HV insulator bushings & busbars on West transformer side
    for bx in (-4.4, -2.6, -0.8):
        b.add_cyl_unity("V6_Detail_NoCol", bx, roof_y + 0.72, 1.8, 0.14, 1.05, M_FRAME_WHITE, segs=12, radius_top=0.09)
        for ri in range(4):
            b.add_cyl_unity("V6_Detail_NoCol", bx, roof_y + 0.36 + ri * 0.20, 1.8, 0.21 - ri * 0.015, 0.055, M_FRAME_WHITE, segs=12)
    b.add_industrial_pipes([(-4.4, roof_y + 1.25, 1.8), (-0.8, roof_y + 1.25, 1.8)], radius=0.035, mat_name=M_METAL_ZINC)

    # Interior galvanized cable tray overhead
    b.add_box_unity("V6_Detail_NoCol", 2.0, 4.18, 0.0, 0.60, 0.10, 10.6, M_METAL_ZINC)
    b.add_box_unity("V6_Detail_NoCol", 7.36, 3.95, -3.0, 0.16, 0.24, 0.24, M_EMIT_AMBER)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S03_trafo_nord.fbx"))


def build_gaertnerei() -> str:
    """18x12m dual-zone nursery: dark timber sales hut (Gable) + full steel-glass greenhouse (Greenhouse roof!)."""
    b = _make_builder("building_gaertnerei.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=-0.06, outset=0.04)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_PLANK if rid == "corner_shop" else M_BOARD_LIGHT,
        slab_thick=0.12,
    )
    # Omit ceiling on ALL greenhouse_hall cells (x=3..8) so sunlight streams right through glass roof & steel rafters!
    gh_cells = {(0, x, z) for x in range(3, 9) for z in range(6)}
    b.build_ceilings(
        ceil_mat_fn=lambda fi, rid, rt: M_ACOUSTIC_CREAM,
        double_height_cells=gh_cells,
        slab_thick=0.14,
    )

    def ext_mat(fi, rid, rt):
        return M_TARRED_WARM if rid == "corner_shop" else M_BOARD_LIGHT

    def win_style(fi, x, z, dr, kind):
        if x >= 3:
            return "greenhouse_full"
        return "storefront" if kind == "WIN_SHOP" else "standard"

    b.build_exterior_walls(
        ext_mat_fn=ext_mat,
        int_mat_fn=lambda fi, rid, rt: M_ACOUSTIC_CREAM if rid == "corner_shop" else M_BOARD_LIGHT,
        wt_ext=0.22,
        window_style_fn=win_style,
        frame_mat=M_METAL_ZINC,
        sill_mat=M_BOARD_DARK,
        lintel_mat=M_METAL_ZINC,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_ACOUSTIC_CREAM if rid == "corner_shop" else M_BOARD_LIGHT,
        wt_int=0.16,
        door_trim_mat=M_WOOD_TRIM,
        skirting_mat=M_WOOD_TRIM,
    )
    # Dual roof! West wood sales shop = V6_Roof_Gable_Col | East greenhouse = V6_Roof_Greenhouse_Col!
    b.build_roof(
        "gable", M_BARN_DARK, trim_mat=M_WOOD_TRIM, gable_mat=M_TARRED_WARM,
        overhang=0.45, pitch_deg=30.0, ridge_axis="Z",
        rect_overrides=[(-9.0, -3.0, -4.0, 6.0, 4.2)],
    )
    b.build_roof(
        "greenhouse", M_GLASS, trim_mat=M_METAL_ZINC, glass_mat=M_GLASS, steel_mat=M_METAL_ZINC,
        rect_overrides=[(-3.0, 9.0, -6.0, 6.0, 4.2)], ridge_axis="X",
    )
    # Vertical glass gable end infill panels closing E (+9.0) and W (-3.0) peaks of greenhouse roof!
    rise = 6.0 * 0.34
    for gx_end, out_n in ((9.0, (1.0, 0.0, 0.0)), (-3.0, (-1.0, 0.0, 0.0))):
        b.add_tri_unity("V6_Glass_Col", (gx_end, 4.2, -6.0), (gx_end, 4.2, 6.0), (gx_end, 4.2 + rise, 0.0), M_GLASS, out_normal_hint=out_n, double_sided=True)
        for mz in (-3.0, 0.0, 3.0):
            mh = rise * (1.0 - abs(mz) / 6.0)
            b.add_box_unity("V6_Detail_NoCol", gx_end, 4.2 + mh * 0.5, mz, 0.08, mh, 0.08, M_METAL_ZINC)

    # Low concrete greenhouse perimeter curb & hanging steel grow-light bars
    for lz in (-2.5, 2.5):
        b.add_box_unity("V6_Detail_NoCol", 3.0, 4.05, lz, 10.6, 0.05, 0.14, M_METAL_ZINC)
        b.add_box_unity("V6_Detail_NoCol", 3.0, 3.99, lz, 10.0, 0.03, 0.08, M_EMIT_WARM)

    # West shop entrance canopy (0,3,W -> x=-9.0, z=1.0)
    b.add_entrance_canopy(-9.0, 1.0, width=4.4, depth=1.9, y_mount=3.20, face_dir="W", deck_mat=M_TARRED_DARK, trim_mat=M_ACC_GREEN, steel_mat=M_WOOD_TRIM, posts=True)

    # GAERTNEREI Signs (Slot 4)
    _sign(b, 3.0, 4.55, 6.28, width=5.2, height=1.02, depth=0.12, face_dir="N", slot_idx=4, frame_mat=M_ACC_GREEN)
    _sign(b, -11.08, 3.68, 1.0, width=4.0, height=0.84, depth=0.12, face_dir="W", slot_idx=4, frame_mat=M_ACC_GREEN)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S03_gaertnerei.fbx"))


def build_anglerheim() -> str:
    """14x10m dark tarred-timber riverbank boathouse (EXACT 14x10m footprint, 1G fh=4.0m, Gable roof)."""
    b = _make_builder("building_anglerheim.json")
    b.build_plinth(M_TARRED_DARK, bottom_y=-1.9, top_y=-0.06, outset=0.04)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_PLANK if rid != "garden_shed" else M_TARRED_DARK, slab_thick=0.12)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_ACOUSTIC_WARM, slab_thick=0.14)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_TARRED if rid != "tavern_hall" else M_TARRED_DARK,
        int_mat_fn=lambda fi, rid, rt: M_ACOUSTIC_WARM,
        wt_ext=0.28,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if kind == "WIN_SHOP" else "standard",
        frame_mat=M_FRAME_WOOD,
        sill_mat=M_WOOD_TRIM,
        lintel_mat=M_WOOD_TRIM,
        glass_mat=M_GLASS,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_ACOUSTIC_WARM, wt_int=0.16, door_trim_mat=M_WOOD_TRIM, skirting_mat=M_WOOD_TRIM)
    b.build_roof(
        "gable", M_BITUMEN_DARK, trim_mat=M_WOOD_TRIM, gable_mat=M_TARRED_DARK,
        overhang=0.62, pitch_deg=33.0, ridge_axis="X", chimney=True,
    )

    # Wide timber boat slipway roller/plank gate framing East door (6,4,E -> x=7.0, z=4.0)
    b.add_sectional_door(7.18, 0.0, 4.0, width=2.8, height=3.20, face_dir="E", panel_mat=M_TARRED_WARM, frame_mat=M_WOOD_TRIM, open_fraction=0.78, slats=6)
    # Covered SE riverbank veranda tucked in notch (x=5..7, z=-5..1)
    b.add_box_unity("V6_Plinth_Col", 6.0, -1.0, -2.0, 2.1, 1.88, 6.1, M_TARRED_DARK, vc_mode="plinth")
    b.add_box_unity("V6_HeroSolid_Col", 6.0, -0.01, -2.0, 2.1, 0.10, 6.1, M_PLANK_WARM, vc_mode="floor")
    b.add_entrance_canopy(5.0, -2.0, width=5.9, depth=2.0, y_mount=3.02, face_dir="E", deck_mat=M_TARRED_DARK, trim_mat=M_WOOD_TRIM, steel_mat=M_TARRED_WARM, posts=True)
    # Riverside timber jetty overhang projecting East onto pilings (clear of road to the West!)
    b.add_box_unity("V6_HeroSolid_Col", 8.2, -0.04, 3.0, 2.6, 0.16, 4.2, M_PLANK, vc_mode="floor")
    for px in (7.4, 9.2):
        for pz in (1.2, 4.8):
            b.add_cyl_unity("V6_Detail_NoCol", px, -1.05, pz, 0.14, 2.1, M_TARRED_DARK, segs=10)
    # Warm pier lantern glow
    b.add_box_unity("V6_Detail_NoCol", 6.55, 2.88, -2.0, 0.16, 0.06, 2.4, M_EMIT_WARM)

    # ANGLERHEIM Signs (Slot 5)
    _sign(b, 7.36, 3.68, 3.0, width=4.0, height=0.84, depth=0.12, face_dir="E", slot_idx=5, frame_mat=M_WOOD_TRIM)
    _sign(b, 0.0, 3.62, -5.36, width=4.0, height=0.84, depth=0.12, face_dir="S", slot_idx=5, frame_mat=M_WOOD_TRIM)
    b.add_downspouts(M_METAL_DARK)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S03_anglerheim.fbx"))


def build_duengerlager() -> str:
    """12x8m tall galvanized corrugated barn (EXACT 12x8m footprint, dRoad=2.2m, 1G fh=5.0m, Shed roof)."""
    b = _make_builder("building_duengerlager.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.6, top_y=-0.06, outset=0.04)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_BOARD_DARK, slab_thick=0.14)
    b.build_ceilings(omit_top_ceiling=True)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_BARN if rid == "fertilizer_bay" else M_BARN_DARK,
        int_mat_fn=lambda fi, rid, rt: M_BOARD_LIGHT,
        wt_ext=0.26,
        window_style="industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS_FROST,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_BOARD_LIGHT, wt_int=0.16, door_trim_mat=M_METAL_DARK, skirting_mat=M_ACC_YELLOW)
    b.build_roof("shed", M_BARN_DARK, trim_mat=M_METAL_ZINC, gable_mat=M_TARRED_DARK, overhang=0.38, pitch_deg=12.0, ridge_axis="X")

    # Dark tarred-timber wainscot band around lower perimeter + raised barn sliding doors
    b.add_belt_cornice(1.25, M_TARRED_DARK, proj=0.05, height=0.22, floor_idx=0)
    b.add_sectional_door(-3.0, 0.0, 2.18, width=2.8, height=3.65, face_dir="N", panel_mat=M_TARRED_DARK, frame_mat=M_METAL_ZINC, open_fraction=0.74, slats=7)
    b.add_sectional_door(-1.0, 0.0, -4.18, width=3.0, height=3.65, face_dir="S", panel_mat=M_TARRED_DARK, frame_mat=M_METAL_ZINC, open_fraction=0.74, slats=7)
    # Interior wall-to-wall steel Warren roof trusses (x=-6..+6) flush against sloped shed roof deck underside!
    _dl_tan = math.tan(math.radians(12.0))
    _dl_cos = math.cos(math.radians(12.0))
    b.add_steel_truss_roof(
        0.0, -0.75, span_x=12.0, span_z=5.4, y_eave=4.55, rise=0.52, count=4,
        mat_name=M_STEEL_TRUSS, axis="X", chord_w=0.14, flat_top=True,
        post_positions=[-3.0, -1.5, 0.0, 1.5],
        y_top_fn=lambda z: 5.00 + (z + 4.0) * _dl_tan - 0.09 / _dl_cos,
    )
    b.add_box_unity("V6_Glass_Col", 1.5, 5.75, 0.5, 6.2, 0.08, 1.4, M_GLASS)
    # Corner yellow bumper bollards
    for bx, bz in ((-2.6, -4.38), (0.6, -4.38)):
        b.add_cyl_unity("V6_Detail_NoCol", bx, 0.45, bz, 0.09, 0.90, M_ACC_YELLOW, segs=10)
    b.add_downspouts(M_METAL_ZINC)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S03_duengerlager.fbx"))


def build_ostufer_bunker() -> str:
    """14x12m monolithic reinforced-concrete bridgehead bunker + watchtower turret (1G fh=4.0m)."""
    b = _make_builder("building_ostufer_bunker.json")
    b.build_plinth(M_BUNKER_DARK, bottom_y=-1.9, top_y=-0.06, outset=0.06)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_BUNKER_DARK, slab_thick=0.16)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_BUNKER_LIGHT, slab_thick=0.22)
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_BUNKER,
        int_mat_fn=lambda fi, rid, rt: M_BUNKER_LIGHT,
        wt_ext=0.40,
        window_style="bunker_slit",
        frame_mat=M_METAL_DARK,
        sill_mat=M_BUNKER_DARK,
        lintel_mat=M_BUNKER_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_WOOD_TRIM,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_BUNKER_LIGHT, wt_int=0.22, door_trim_mat=M_DOOR_METAL, skirting_mat=M_ACC_YELLOW)
    b.build_roof("bunker", M_BUNKER_DARK, trim_mat=M_METAL_DARK)

    # Sloped/battered monolithic concrete corner buttresses around all 4 outer corners
    for sx, sz in ((-7.12, -3.6), (-7.12, 5.9), (7.12, -5.9), (7.12, 5.9), (-2.9, -6.12)):
        b.add_box_unity("V6_HeroSolid_Col", sx, 1.55, sz, 0.85, 3.2, 0.85, M_BOARD_DARK, bevel=0.06, vc_mode="ext_wall")

    # Heavy bulkhead blast-door frames + hazard stripes around West (2,0,W) & South (3,0,S) doors
    for px, pz, ax in ((-3.24, -5.0, "Z"), (0.0, -6.24, "X")):
        if ax == "Z":
            b.add_box_unity("V6_Detail_NoCol", px, 1.32, pz - 0.90, 0.24, 2.65, 0.20, M_DOOR_METAL)
            b.add_box_unity("V6_Detail_NoCol", px, 1.32, pz + 0.90, 0.24, 2.65, 0.20, M_DOOR_METAL)
            b.add_box_unity("V6_Detail_NoCol", px, 2.66, pz, 0.28, 0.24, 2.02, M_DOOR_METAL)
            _hazard_band(b, px - 0.14, 2.66, pz, 1.96, 0.18, 0.04, axis="Z", stripes=6)
        else:
            b.add_box_unity("V6_Detail_NoCol", px - 0.90, 1.32, pz, 0.20, 2.65, 0.24, M_DOOR_METAL)
            b.add_box_unity("V6_Detail_NoCol", px + 0.90, 1.32, pz, 0.20, 2.65, 0.24, M_DOOR_METAL)
            b.add_box_unity("V6_Detail_NoCol", px, 2.66, pz, 2.02, 0.24, 0.28, M_DOOR_METAL)
            _hazard_band(b, px, 2.66, pz - 0.14, 1.96, 0.18, 0.04, axis="X", stripes=6)

    # Rooftop concrete parapet embrasures + elevated corner observation watchtower turret!
    ry = 4.58
    for sgn in (-1.0, 1.0):
        b.add_box_unity("V6_HeroSolid_Col", 0.0, ry + 0.45, sgn * 5.9, 14.2, 0.90, 0.42, M_BUNKER_DARK, bevel=0.04)
        b.add_box_unity("V6_HeroSolid_Col", sgn * 6.9, ry + 0.45, 0.0, 0.42, 0.90, 12.2, M_BUNKER_DARK, bevel=0.04)
    # Watchtower turret on NW corner overlooking bridgehead!
    tx, tz = -3.8, 2.6
    b.add_box_unity("V6_HeroSolid_Col", tx, ry + 1.55, tz, 3.8, 3.1, 3.8, M_BUNKER, bevel=0.05)
    b.add_box_unity("V6_Glass_Col", tx - 1.92, ry + 2.15, tz, 0.05, 0.58, 2.9, M_GLASS_TINT)
    b.add_box_unity("V6_Glass_Col", tx, ry + 2.15, tz - 1.92, 2.9, 0.58, 0.05, M_GLASS_TINT)
    b.add_box_unity("V6_Glass_Col", tx + 1.92, ry + 2.15, tz, 0.05, 0.58, 2.9, M_GLASS_TINT)
    b.add_box_unity("V6_Glass_Col", tx, ry + 2.15, tz + 1.92, 2.9, 0.58, 0.05, M_GLASS_TINT)
    b.add_box_unity("V6_HeroSolid_Col", tx, ry + 3.28, tz, 4.4, 0.36, 4.4, M_BUNKER_DARK, bevel=0.04)
    # Radio mast & warning strobe beacon
    b.add_cyl_unity("V6_Detail_NoCol", tx + 1.2, ry + 5.2, tz + 1.2, 0.06, 3.6, M_METAL_ZINC, segs=8)
    b.add_cyl_unity("V6_Detail_NoCol", tx + 1.2, ry + 7.05, tz + 1.2, 0.11, 0.22, M_EMIT_RED, segs=10)
    b.add_cyl_unity("V6_Detail_NoCol", -6.6, ry + 1.05, -2.0, 0.11, 0.22, M_EMIT_AMBER, segs=10)

    # WACHBUNKER Signs (Slot 7)
    _sign(b, -7.32, 3.55, 0.5, width=4.8, height=0.98, depth=0.12, face_dir="W", slot_idx=7, frame_mat=M_ACC_YELLOW)
    _sign(b, 2.8, 3.55, -6.32, width=4.4, height=0.90, depth=0.12, face_dir="S", slot_idx=7, frame_mat=M_ACC_YELLOW)
    b.add_downspouts(M_METAL_DARK)

    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S03_ostufer_bunker.fbx"))


# ---------------------------------------------------------------------------
# 5 Bespoke S03 Hero Interior Props (ONLY Mat_POI_S03_*)
# ---------------------------------------------------------------------------

def build_prop_water_lab_bench() -> str:
    """Chemistry & water-testing lab bench with fume hood, sink basin & sample racks."""
    clear_scene()
    p = _PropBuilder("Prop_WaterLabBench")
    # Dark steel plinth & lab cabinet doors
    p.box(0.0, 0.05, 0.0, 2.48, 0.10, 0.78, M_METAL_DARK)
    p.box(0.0, 0.48, 0.0, 2.52, 0.76, 0.80, M_LAB_TILE_LIGHT, bevel=0.01)
    for cx in (-0.82, -0.26, 0.30, 0.86):
        p.box(cx, 0.48, 0.41, 0.48, 0.64, 0.03, M_FRAME_WHITE, bevel=0.004)
        p.box(cx, 0.56, 0.435, 0.10, 0.025, 0.02, M_METAL_DARK)
    # Dark chemical-resistant benchtop + ceramic sink bowl (left side)
    p.box(0.0, 0.89, 0.0, 2.60, 0.06, 0.86, M_BITUMEN_DARK, bevel=0.008)
    p.box(-0.85, 0.86, 0.0, 0.52, 0.08, 0.48, M_METAL_ZINC)
    p.cyl(-0.85, 1.06, -0.26, 0.02, 0.30, M_METAL_ZINC, segs=8)
    p.box(-0.85, 1.20, -0.18, 0.035, 0.035, 0.20, M_METAL_ZINC)
    # Arched fume hood enclosure (right side x=+0.45) with clear glass sash!
    p.box(0.48, 1.56, -0.02, 1.38, 1.28, 0.72, M_PETROL, bevel=0.015)
    p.box(0.48, 1.50, 0.06, 1.20, 1.04, 0.56, M_LAB_TILE_LIGHT)
    p.box(0.48, 1.62, 0.34, 1.18, 0.68, 0.025, M_GLASS, bucket="V6_Glass_Col")
    p.box(0.48, 2.28, -0.06, 0.42, 0.24, 0.42, M_METAL_ZINC)
    p.box(0.48, 1.98, 0.02, 1.05, 0.03, 0.08, M_EMIT_CYAN)
    # Sample bottle rack on left tabletop
    p.box(-0.32, 0.99, -0.12, 0.34, 0.14, 0.18, M_METAL_ZINC)
    for bx in (-0.42, -0.32, -0.22):
        p.cyl(bx, 1.08, -0.12, 0.03, 0.18, M_GLASS, bucket="V6_Glass_NoCol", segs=10)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S03_WaterLabBench.fbx"))


def build_prop_pump_unit_skid() -> str:
    """Heavy centrifugal sewage pump skid with electric motor, flanges & red gate valve."""
    clear_scene()
    p = _PropBuilder("Prop_PumpUnitSkid")
    # Heavy yellow-trimmed steel mounting skid on concrete pad
    p.box(0.0, 0.07, 0.0, 2.34, 0.14, 1.22, M_BOARD_DARK, bevel=0.015)
    p.box(0.0, 0.17, 0.0, 2.18, 0.08, 1.06, M_ACC_YELLOW, bevel=0.008)
    # Electric drive motor (left side x=-0.52) with cooling ribs
    p.cyl(-0.52, 0.62, 0.0, 0.32, 0.88, M_PETROL_DARK, segs=16, rot_z=90.0)
    for fi in range(6):
        p.cyl(-0.84 + fi * 0.13, 0.62, 0.0, 0.355, 0.03, M_PETROL, segs=16, rot_z=90.0)
    p.box(-0.52, 0.30, 0.0, 0.56, 0.24, 0.44, M_METAL_DARK)
    # Drive shaft coupling guard
    p.cyl(0.04, 0.62, 0.0, 0.14, 0.32, M_ACC_YELLOW, segs=12, rot_z=90.0)
    # Cast-iron volute centrifugal pump casing (right side x=+0.48)
    p.cyl(0.48, 0.62, 0.0, 0.38, 0.34, M_RUST, segs=16, rot_z=90.0)
    p.box(0.48, 0.30, 0.0, 0.42, 0.24, 0.48, M_METAL_DARK)
    # Flanged suction pipe (front +Z) & vertical discharge riser pipe (+Y)
    p.cyl(0.48, 0.62, 0.40, 0.13, 0.52, M_RUST_DARK, segs=14, rot_x=90.0)
    p.cyl(0.48, 0.62, 0.66, 0.20, 0.06, M_ACC_BLUE, segs=14, rot_x=90.0)
    p.cyl(0.48, 1.12, -0.04, 0.13, 0.82, M_RUST_DARK, segs=14)
    p.cyl(0.48, 1.48, -0.04, 0.20, 0.06, M_ACC_BLUE, segs=14)
    # Red handwheel gate valve
    p.cyl(0.48, 1.06, 0.22, 0.03, 0.24, M_METAL_ZINC, segs=8, rot_x=90.0)
    p.cyl(0.48, 1.06, 0.34, 0.16, 0.04, M_ACC_RED, segs=14, rot_x=90.0)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S03_PumpUnitSkid.fbx"))


def build_prop_lock_control_desk() -> str:
    """Sluice/plant control desk with sloped console, levers, glowing cyan/amber monitors."""
    clear_scene()
    p = _PropBuilder("Prop_LockControlDesk")
    # Solid petrol-steel desk pedestal base
    p.box(0.0, 0.05, 0.0, 2.08, 0.10, 0.88, M_METAL_DARK)
    p.box(0.0, 0.48, -0.04, 2.04, 0.78, 0.80, M_PETROL_DARK, bevel=0.015)
    # Sloped operator keyboard/lever deck
    p.box(0.0, 0.90, 0.10, 2.12, 0.10, 0.58, M_METAL_ZINC, rot_x=14.0, bevel=0.01)
    # 5 control levers & indicator push-buttons
    for lx in (-0.65, -0.45, -0.25, 0.25, 0.45):
        p.cyl(lx, 1.04, 0.14, 0.014, 0.18, M_METAL_DARK, segs=8, rot_x=18.0)
        p.cyl(lx, 1.12, 0.17, 0.032, 0.04, M_ACC_RED if lx < 0 else M_ACC_YELLOW, segs=10)
    # Raised angled rear instrument hood with 3 glowing status monitors
    p.box(0.0, 1.18, -0.24, 2.12, 0.52, 0.26, M_METAL_DARK, rot_x=-10.0, bevel=0.012)
    for mx, emit_m in ((-0.66, M_EMIT_CYAN), (0.0, M_EMIT_AMBER), (0.66, M_EMIT_CYAN)):
        p.box(mx, 1.19, -0.10, 0.50, 0.34, 0.025, emit_m, rot_x=-10.0)
    # Emergency stop mushroom button & warning beacon on right corner
    p.cyl(0.84, 0.97, 0.24, 0.055, 0.06, M_ACC_RED, segs=12)
    p.cyl(0.92, 1.50, -0.26, 0.065, 0.16, M_EMIT_AMBER, segs=12)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S03_LockControlDesk.fbx"))


def build_prop_greenhouse_potting_table() -> str:
    """Galvanized steel & slatted wood greenhouse potting bench with seedling trays & sprouts."""
    clear_scene()
    p = _PropBuilder("Prop_GreenhousePottingTable")
    # 4 galvanized steel legs + lower slatted timber storage shelf
    for sx in (-0.98, 0.98):
        for sz in (-0.42, 0.42):
            p.box(sx, 0.44, sz, 0.06, 0.88, 0.06, M_METAL_ZINC)
    for si in range(4):
        p.box(0.0, 0.22, -0.32 + si * 0.21, 1.98, 0.035, 0.16, M_PLANK_WARM)
    # Main benchtop soil rim tray
    p.box(0.0, 0.88, 0.0, 2.16, 0.06, 0.96, M_METAL_ZINC, bevel=0.008)
    for sz in (-0.46, 0.46):
        p.box(0.0, 0.96, sz, 2.16, 0.14, 0.04, M_METAL_ZINC)
    for sx in (-1.06, 1.06):
        p.box(sx, 0.96, 0.0, 0.04, 0.14, 0.96, M_METAL_ZINC)
    # 3 wooden seedling flats with soil mounds & fresh green plant sprouts
    for tx in (-0.64, 0.0, 0.64):
        p.box(tx, 0.94, -0.04, 0.52, 0.09, 0.62, M_WOOD_TRIM)
        p.box(tx, 0.99, -0.04, 0.46, 0.04, 0.56, M_TARRED_DARK)
        for sx in (-0.14, 0.0, 0.14):
            for sz in (-0.16, 0.04, 0.22):
                p.cyl(tx + sx, 1.07, sz - 0.04, 0.048, 0.14, M_ACC_GREEN, segs=8, radius_top=0.015)
    # Galvanized watering can resting on front-right corner
    p.cyl(0.82, 1.04, 0.30, 0.09, 0.24, M_METAL_ZINC, segs=12)
    p.cyl(0.68, 1.08, 0.30, 0.025, 0.22, M_METAL_ZINC, segs=8, rot_z=52.0)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S03_GreenhousePottingTable.fbx"))


def build_prop_diesel_generator() -> str:
    """Heavy BHKW emergency diesel generator set on I-beam skid with acoustic hood & exhaust."""
    clear_scene()
    p = _PropBuilder("Prop_DieselGenerator")
    # Heavy dark steel fuel-tank base skid
    p.box(0.0, 0.14, 0.0, 2.94, 0.28, 1.28, M_METAL_DARK, bevel=0.015)
    p.box(0.0, 0.28, 0.645, 2.86, 0.06, 0.03, M_ACC_YELLOW)
    p.box(0.0, 0.28, -0.645, 2.86, 0.06, 0.03, M_ACC_YELLOW)
    # Acoustic engine housing hood (petrol steel blue)
    p.box(0.08, 0.96, 0.0, 2.52, 1.36, 1.16, M_PETROL, bevel=0.03)
    # Side radiator intake louvers
    for lx in (-0.65, 0.15, 0.92):
        p.box(lx, 1.00, 0.59, 0.56, 0.72, 0.03, M_METAL_DARK)
        p.box(lx, 1.00, -0.59, 0.56, 0.72, 0.03, M_METAL_DARK)
        for li in range(5):
            ly = 0.74 + li * 0.13
            p.box(lx, ly, 0.61, 0.52, 0.035, 0.04, M_METAL_ZINC)
            p.box(lx, ly, -0.61, 0.52, 0.035, 0.04, M_METAL_ZINC)
    # Top turbocharger silencer muffler drum & vertical exhaust stub
    p.cyl(0.28, 1.80, 0.0, 0.22, 1.22, M_RUST_DARK, segs=14, rot_z=90.0)
    p.cyl(0.88, 2.08, 0.0, 0.08, 0.42, M_RUST, segs=12)
    # Control cabinet mounted on West end (-1.28) with glowing status displays
    p.box(-1.28, 0.98, 0.0, 0.28, 0.88, 0.74, M_METAL_ZINC, bevel=0.01)
    p.box(-1.425, 1.12, 0.0, 0.02, 0.26, 0.36, M_EMIT_CYAN)
    p.cyl(-1.425, 0.88, 0.14, 0.04, 0.04, M_EMIT_AMBER, segs=10, rot_z=90.0)
    p.cyl(-1.425, 0.88, -0.14, 0.04, 0.04, M_ACC_RED, segs=10, rot_z=90.0)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S03_DieselGenerator.fbx"))


def main() -> None:
    os.makedirs(OUT_DIR, exist_ok=True)
    exported = [
        build_klaerwerk_labor(),
        build_pumpwerk_rechen(),
        build_schleusenhaus(),
        build_vereinsheim_triage(),
        build_schlammhalle(),
        build_trafo_nord(),
        build_gaertnerei(),
        build_anglerheim(),
        build_duengerlager(),
        build_ostufer_bunker(),
        build_prop_water_lab_bench(),
        build_prop_pump_unit_skid(),
        build_prop_lock_control_desk(),
        build_prop_greenhouse_potting_table(),
        build_prop_diesel_generator(),
    ]
    print(f"[build_poi_v6_sector03] Exported {len(exported)} assets -> {OUT_DIR}")
    for path in exported:
        print(f"  OK {os.path.basename(path)} ({os.path.getsize(path) // 1024} KB)")


if __name__ == "__main__":
    main()
