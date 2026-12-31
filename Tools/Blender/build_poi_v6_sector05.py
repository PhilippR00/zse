"""
ZSE POI V6 Sector 05 Builder — Map05_Bahnhof (10 POIs + 5 Hero Props)
=====================================================================
Single-owner Blender 5.0 script generating all 15 unique FBX assets under:
  Assets/_Project/Art/Models/Environment/POI_V6/S05/

Buildings (10 bespoke railway & military silhouettes, ONLY Mat_POI_S05_*):
  1. POI_V6_S05_checkpoint_kommando.fbx
  2. POI_V6_S05_rangierhalle.fbx
  3. POI_V6_S05_stellwerk.fbx
  4. POI_V6_S05_feldlazarett.fbx
  5. POI_V6_S05_lokschuppen.fbx
  6. POI_V6_S05_gueterabfertigung.fbx
  7. POI_V6_S05_munitionsdepot.fbx
  8. POI_V6_S05_sanitaets_station_ost.fbx
  9. POI_V6_S05_container_kranwache.fbx
 10. POI_V6_S05_bahnuebergang_wache.fbx

Hero Interior Props (5 bespoke multi-material props, ONLY Mat_POI_S05_*):
 11. POI_V6_Prop_S05_SignalLeverDesk.fbx
 12. POI_V6_Prop_S05_LocoPitJack.fbx
 13. POI_V6_Prop_S05_MilitaryOpsTable.fbx
 14. POI_V6_Prop_S05_AmmoCrateRack.fbx
 15. POI_V6_Prop_S05_FieldSurgeryUnit.fbx

SignAtlas slots (T_POI_S05_Signs_Albedo.png, 2x4):
  0: STELLWERK / FUNKZENTRALE
  1: LOKSCHUPPEN / WARTUNGSGRUBE
  2: RANGIERHALLE / VERLADEGLEIS 3
  3: GUETERHOF / ZOLL & BUERO
  4: FELD-LAZARETT / EVAK-TRIAGE
  5: CHECKPOINT / MILITAER-KOMMANDO
  6: MUNITIONSDEPOT / SPERRBEREICH WEST
  7: KRANWACHE / CONTAINER-UMSCHL.

CLI:
  blender --background --python Tools/Blender/build_poi_v6_sector05.py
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
BLD_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Data", "Maps", "sector_05_bahnhof", "buildings")
OUT_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "POI_V6", "S05")

# Strictly Mat_POI_S05_* materials only!
M_SIGN = "Mat_POI_S05_SignAtlas"

M_CLINKER = "Mat_POI_S05_SootRailClinker"
M_CLINKER_DARK = "Mat_POI_S05_SootRailClinker_Dark"
M_CLINKER_WARM = "Mat_POI_S05_SootRailClinker_Warm"
M_CLINKER_LIGHT = "Mat_POI_S05_SootRailClinker_Light"
M_STEEL_WALL = "Mat_POI_S05_WeatheredRailSteel"
M_STEEL_WALL_DARK = "Mat_POI_S05_WeatheredRailSteel_Dark"
M_STEEL_WALL_LIGHT = "Mat_POI_S05_WeatheredRailSteel_Light"
M_CANVAS = "Mat_POI_S05_OliveMilitaryCanvas"
M_CANVAS_LIGHT = "Mat_POI_S05_OliveMilitaryCanvas_Light"
M_CANVAS_CREAM = "Mat_POI_S05_OliveMilitaryCanvas_Cream"
M_CANVAS_DARK = "Mat_POI_S05_OliveMilitaryCanvas_Dark"
M_PIT = "Mat_POI_S05_DepotPitConcrete"
M_PIT_DARK = "Mat_POI_S05_DepotPitConcrete_Dark"
M_CTRL_TILE = "Mat_POI_S05_ControlRoomTile"
M_CTRL_TILE_DARK = "Mat_POI_S05_ControlRoomTile_Dark"
M_MIL_CONC = "Mat_POI_S05_MilitaryConcrete"
M_MIL_CONC_DARK = "Mat_POI_S05_MilitaryConcrete_Dark"
M_MIL_CONC_LIGHT = "Mat_POI_S05_MilitaryConcrete_Light"
M_DOCK_WOOD = "Mat_POI_S05_FreightWoodDock"
M_DOCK_WOOD_DARK = "Mat_POI_S05_FreightWoodDock_Dark"
M_ROOF = "Mat_POI_S05_RailRoofSlateMetal"
M_ROOF_DARK = "Mat_POI_S05_RailRoofSlateMetal_Dark"
M_ISO = "Mat_POI_S05_IsoContainerRibs"
M_ISO_GREEN = "Mat_POI_S05_IsoContainerRibs_Green"
M_ISO_RED = "Mat_POI_S05_IsoContainerRibs_Red"
M_ISO_BLUE = "Mat_POI_S05_IsoContainerRibs_Blue"
M_ISO_OCHRE = "Mat_POI_S05_IsoContainerRibs_Ochre"
M_RUST = "Mat_POI_S05_RustSteelTruss"
M_PLASTER = "Mat_POI_S05_StationPlasterWall"
M_PLASTER_LIGHT = "Mat_POI_S05_StationPlasterWall_Light"
M_PLASTER_WARM = "Mat_POI_S05_StationPlasterWall_Warm"

M_METAL_DARK = "Mat_POI_S05_MetalDark"
M_METAL_ZINC = "Mat_POI_S05_MetalZinc"
M_STEEL_TRUSS = "Mat_POI_S05_SteelTruss"
M_FRAME_ANO = "Mat_POI_S05_FrameAnodized"
M_FRAME_WHITE = "Mat_POI_S05_FrameWhite"
M_FRAME_WOOD = "Mat_POI_S05_FrameWood"
M_DOOR = "Mat_POI_S05_Door"
M_DOOR_METAL = "Mat_POI_S05_DoorMetal"
M_STAIR = "Mat_POI_S05_Stair"
M_PLINTH = "Mat_POI_S05_Plinth"
M_WOOD_TRIM = "Mat_POI_S05_WoodTrim"
M_ACC_RED = "Mat_POI_S05_AccentRed"
M_ACC_YELLOW = "Mat_POI_S05_AccentYellow"
M_ACC_GREEN = "Mat_POI_S05_AccentGreen"
M_ACC_BLUE = "Mat_POI_S05_AccentBlue"

M_GLASS = "Mat_POI_S05_Glass_Clear"
M_GLASS_TINT = "Mat_POI_S05_Glass_Tinted"
M_GLASS_FROST = "Mat_POI_S05_Glass_Frosted"

M_EMIT_WARM = "Mat_POI_S05_Emissive_Warm"
M_EMIT_COOL = "Mat_POI_S05_Emissive_Cool"
M_EMIT_RED = "Mat_POI_S05_Emissive_RedCross"
M_EMIT_AMBER = "Mat_POI_S05_Emissive_Amber"
M_EMIT_GREEN = "Mat_POI_S05_Emissive_Green"


def _make_builder(json_file: str) -> PoiV6Builder:
    clear_scene()
    return PoiV6Builder(os.path.join(BLD_DIR, json_file), "S05")


def _sign(
    b: PoiV6Builder,
    cx: float, cy: float, cz: float,
    width: float, height: float, depth: float,
    face_dir: str,
    slot_idx: int,
    frame_mat: Optional[str] = M_METAL_DARK,
    back_mat: str = M_METAL_DARK,
) -> None:
    b.add_sign_plaque_unity(
        cx, cy, cz, width, height, depth, face_dir,
        mat_name=M_SIGN,
        uv_rect=sign_atlas_uv_rect(slot_idx),
        frame_mat=frame_mat,
        back_mat=back_mat,
    )


def _add_hazard_band(
    b: PoiV6Builder,
    cx: float, cy: float, cz: float,
    length: float, height: float, depth: float,
    face_dir: str,
    seg_w: float = 0.55,
) -> None:
    right, _, _ = _face_dir_basis(face_dir)
    yaw = _face_dir_yaw(face_dir)
    n = max(2, int(round(length / seg_w)))
    sw = length / float(n)
    for i in range(n):
        t = (i + 0.5) / float(n) - 0.5
        p = Vector((cx, cy, cz)) + right * (t * length)
        m = M_ACC_YELLOW if i % 2 == 0 else M_METAL_DARK
        b.add_box_unity("V6_Detail_NoCol", p.x, p.y, p.z, sw - 0.005, height, depth, m, rot_y_deg=yaw)


def _add_lattice_mast(
    b: PoiV6Builder,
    cx: float, cz: float, base_y: float,
    height: float, width_bot: float = 0.85, width_top: float = 0.34,
    mat_name: str = M_RUST, beacon_mat: str = M_EMIT_AMBER,
) -> None:
    """Open steel lattice radio antenna mast with cross-bracing & beacon."""
    segs = max(4, int(round(height / 1.5)))
    for i in range(segs):
        t0 = i / float(segs)
        t1 = (i + 1) / float(segs)
        y0 = base_y + t0 * height
        y1 = base_y + t1 * height
        hw0 = 0.5 * (width_bot + (width_top - width_bot) * t0)
        hw1 = 0.5 * (width_bot + (width_top - width_bot) * t1)
        corners0 = [(cx - hw0, y0, cz - hw0), (cx + hw0, y0, cz - hw0), (cx + hw0, y0, cz + hw0), (cx - hw0, y0, cz + hw0)]
        corners1 = [(cx - hw1, y1, cz - hw1), (cx + hw1, y1, cz - hw1), (cx + hw1, y1, cz + hw1), (cx - hw1, y1, cz + hw1)]
        for k in range(4):
            kn = (k + 1) % 4
            b.add_beam_between_unity("V6_Detail_NoCol", corners0[k], corners1[k], 0.065, 0.065, mat_name)
            b.add_beam_between_unity("V6_Detail_NoCol", corners1[k], corners1[kn], 0.045, 0.045, mat_name)
            b.add_beam_between_unity("V6_Detail_NoCol", corners0[k], corners1[kn], 0.036, 0.036, mat_name)
    # Whip rod + cross dipole arms + aviation strobe beacon
    top_y = base_y + height
    b.add_cyl_unity("V6_Detail_NoCol", cx, top_y + 1.15, cz, 0.038, 2.30, M_METAL_ZINC, segs=8)
    b.add_box_unity("V6_Detail_NoCol", cx, top_y + 0.65, cz, 1.55, 0.05, 0.05, M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", cx, top_y + 1.10, cz, 0.05, 0.05, 1.25, M_METAL_DARK)
    b.add_cyl_unity("V6_Detail_NoCol", cx, top_y + 2.38, cz, 0.11, 0.22, beacon_mat, segs=10)


def _add_container_corner_castings(
    b: PoiV6Builder, x0: float, x1: float, z0: float, z1: float, y0: float, y1: float,
    mat_name: str = M_METAL_DARK,
) -> None:
    """ISO shipping container corner castings + vertical framing posts."""
    for px in (x0, x1):
        for pz in (z0, z1):
            b.add_box_unity("V6_Detail_NoCol", px, 0.5 * (y0 + y1), pz, 0.18, y1 - y0, 0.18, mat_name)
            for py in (y0 + 0.12, y1 - 0.12):
                b.add_box_unity("V6_Detail_NoCol", px, py, pz, 0.26, 0.24, 0.26, mat_name, bevel=0.01)


# ---------------------------------------------------------------------------
# Lightweight Standalone Prop Mesh Builder (strictly Mat_POI_S05_*)
# ---------------------------------------------------------------------------

class _PropBuilder:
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
# 10 Bespoke S05 Railway & Military Building Builders
# ---------------------------------------------------------------------------

def build_checkpoint_kommando() -> str:
    """22x16m 2G fh=3.8m — Fortified military command building with roof watchtower & sandbag bastions."""
    b = _make_builder("building_checkpoint_kommando.json")
    b.build_plinth(M_MIL_CONC_DARK, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_CTRL_TILE if (fi == 1 and rid in ("radio_room", "observation_deck")) else M_PIT,
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PLASTER_LIGHT, slab_thick=0.16)

    def win_style(fi, x, z, dr, kind):
        if fi == 1 and (kind == "WIN_SHOP" or (x <= 5 and z <= 2)):
            return "panoramic_tower"
        if fi == 0:
            return "bunker_slit"
        return "industrial_grid"

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_MIL_CONC if fi == 0 else M_MIL_CONC_DARK,
        int_mat_fn=lambda fi, rid, rt: M_MIL_CONC_LIGHT if rid in ("armory", "security_airlock") else M_PLASTER,
        wt_ext=0.38,
        window_style_fn=win_style,
        frame_mat=M_METAL_DARK,
        sill_mat=M_MIL_CONC_DARK,
        lintel_mat=M_MIL_CONC_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_DOCK_WOOD,
        parapet_height=0.58,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_MIL_CONC_LIGHT if rid == "armory" else M_PLASTER,
        wt_int=0.18,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_ACC_YELLOW,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_DARK, gable_mat=M_MIL_CONC_DARK, parapet_h=0.62)

    # Heavy belt cornice & perimeter sandbag/concrete bastion parapet blocks along roof edge (y=8.24)
    b.add_belt_cornice(3.80, M_MIL_CONC_DARK, proj=0.10, height=0.22, floor_idx=0)
    for sx in range(-10, 11, 2):
        for ez in (-8.0, 8.0):
            if ez == -8.0 and -5.5 <= sx <= 1.5:
                continue  # skip SW notch edge; fill at -6.0 below
            b.add_box_unity("V6_Detail_NoCol", float(sx), 8.42, ez, 1.38, 0.42, 0.46, M_CANVAS if (sx // 2) % 2 == 0 else M_MIL_CONC_DARK, bevel=0.05)
    for sx in (-4.0, -2.0, 0.0):
        b.add_box_unity("V6_Detail_NoCol", sx, 8.42, -6.0, 1.38, 0.42, 0.46, M_CANVAS, bevel=0.05)
    for sz in range(-6, 7, 2):
        for ex in (-11.0, 11.0):
            b.add_box_unity("V6_Detail_NoCol", ex, 8.42, float(sz), 0.46, 0.42, 1.38, M_CANVAS if (sz // 2) % 2 == 0 else M_MIL_CONC_DARK, bevel=0.05)

    # Iconic Rooftop Military Watchtower (NW corner, x=-7.2, z=4.2)
    tx, tz, ty0 = -7.2, 4.2, 7.60
    b.add_box_unity("V6_HeroSolid_Col", tx, ty0 + 1.85, tz, 4.4, 3.7, 3.8, M_MIL_CONC_DARK, bevel=0.05, vc_mode="ext_wall")
    # Sandbag firing skirt around watchtower gallery
    b.add_box_unity("V6_Detail_NoCol", tx, ty0 + 3.85, tz, 5.2, 0.72, 4.6, M_MIL_CONC, bevel=0.04)
    b.add_box_unity("V6_Detail_NoCol", tx, ty0 + 4.28, tz, 5.36, 0.22, 4.76, M_CANVAS, bevel=0.05)
    # Armored panoramic watchtower glazing cab
    for dr in ("N", "S", "E", "W"):
        right, _, out_n = _face_dir_basis(dr)
        yaw = _face_dir_yaw(dr)
        span = 4.9 if dr in ("N", "S") else 4.3
        off = 2.15 if dr in ("N", "S") else 2.45
        gc = Vector((tx, ty0 + 5.02, tz)) + out_n * off
        b.add_box_unity("V6_Glass_Col", gc.x, gc.y, gc.z, span - 0.3, 1.24, 0.04, M_GLASS_TINT, rot_y_deg=yaw)
        for mi in (-1.0, 0.0, 1.0):
            mp = gc + right * (mi * span * 0.32)
            b.add_box_unity("V6_Detail_NoCol", mp.x, mp.y, mp.z, 0.14, 1.32, 0.14, M_METAL_DARK, rot_y_deg=yaw)
    b.add_box_unity("V6_Roof_Flat_Col", tx, ty0 + 5.76, tz, 5.8, 0.26, 5.2, M_ROOF_DARK, bevel=0.03, vc_mode="roof")
    # Watchtower spotlight pods & amber beacon
    b.add_box_unity("V6_Detail_NoCol", tx, ty0 + 5.60, tz - 2.66, 0.65, 0.26, 0.24, M_EMIT_WARM)
    b.add_box_unity("V6_Detail_NoCol", tx - 2.96, ty0 + 5.60, tz, 0.24, 0.26, 0.65, M_EMIT_WARM)
    b.add_cyl_unity("V6_Detail_NoCol", tx, ty0 + 6.08, tz, 0.14, 0.36, M_EMIT_AMBER, segs=10)

    # Tall military lattice radio antenna mast on NE roof
    _add_lattice_mast(b, 7.6, 3.6, 7.62, height=7.2, width_bot=0.95, width_top=0.34, mat_name=M_RUST, beacon_mat=M_EMIT_RED)
    b.add_rooftop_hvac(3.0, 3.2, 7.68, size=(2.6, 1.05, 1.5), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK)

    # Far-cantilevering South Checkpoint Canopy covering recessed airlock (door (4,1,S) -> x=-2.0, z=-6.0)
    b.add_entrance_canopy(-2.0, -6.0, width=8.6, depth=4.0, y_mount=3.48, face_dir="S", deck_mat=M_METAL_DARK, trim_mat=M_ACC_YELLOW, steel_mat=M_RUST, posts=True)
    _add_hazard_band(b, -2.0, 3.66, -10.18, 8.64, 0.22, 0.08, "S", seg_w=0.54)
    # Protective concrete Jersey barrier curb & yellow crash collars
    for px in (-6.06, 2.06):
        for bi in range(4):
            b.add_box_unity("V6_Detail_NoCol", px, 0.22 + bi * 0.26, -9.84, 0.26, 0.24, 0.26, M_ACC_YELLOW if bi % 2 == 0 else M_METAL_DARK)
    # Armored sandbag defense bunker right beside South entrance west wing
    b.add_box_unity("V6_Detail_NoCol", -8.0, 0.48, -8.52, 4.4, 0.96, 0.72, M_CANVAS_DARK, bevel=0.08)
    b.add_box_unity("V6_Detail_NoCol", -8.0, 1.08, -8.52, 4.2, 0.26, 0.62, M_CANVAS, bevel=0.08)

    # CHECKPOINT Sign (Slot 5) on South canopy fascia + West + East + North
    _sign(b, -2.0, 4.18, -10.30, width=5.6, height=1.10, depth=0.14, face_dir="S", slot_idx=5, frame_mat=M_ACC_YELLOW)
    _sign(b, -11.38, 4.45, 0.0, width=4.8, height=0.95, depth=0.12, face_dir="W", slot_idx=5, frame_mat=M_ACC_YELLOW)
    _sign(b, 11.38, 4.45, 0.0, width=4.8, height=0.95, depth=0.12, face_dir="E", slot_idx=5, frame_mat=M_ACC_YELLOW)
    _sign(b, -2.0, 6.95, 8.38, width=5.4, height=1.06, depth=0.14, face_dir="N", slot_idx=5, frame_mat=M_ACC_YELLOW)
    # Rhythmic vertical blast pilasters & window armor hoods on North facade (strictly clear of D_EXT (4,7,N) at x=-2.0 & windows!)
    for px in (-10.0, -6.0, 2.0, 6.0, 10.0):
        b.add_box_unity("V6_Detail_NoCol", px, 3.80, 8.24, 0.38, 7.6, 0.18, M_MIL_CONC_DARK, bevel=0.015, vc_mode="trim")
    for wx in (-8.0, -2.0):
        b.add_box_unity("V6_Detail_NoCol", wx, 6.32, 8.30, 1.95, 0.16, 0.34, M_METAL_DARK, bevel=0.015)

    b.add_interior_trusses_and_trim(0, wall_trim_mat=M_METAL_DARK, rail_mat=M_ACC_YELLOW, guardrail_h=0.94)
    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S05_checkpoint_kommando.fbx"))


def build_rangierhalle() -> str:
    """30x18m 2G fh=4.4m (8.8m soaring central bay!) — Corrugated steel rail freight hall, skylight monitor & yellow bridge crane."""
    b = _make_builder("building_rangierhalle.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_CTRL_TILE if rid == "radio_room" else M_PIT,
        slab_thick=0.14,
    )
    # Build ceilings (PoiV6Builder automatically omits F0 ceiling under F1 STAIR_VOID central atrium x=2..9, z=3..4!)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_STEEL_WALL_LIGHT, slab_thick=0.16)

    def win_style(fi, x, z, dr, kind):
        if kind == "WIN_SHOP" and fi == 1:
            return "clerestory_gym"
        if fi == 1:
            return "clerestory_gym"
        return "industrial_grid"

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_STEEL_WALL if fi == 0 else M_STEEL_WALL_DARK,
        int_mat_fn=lambda fi, rid, rt: M_STEEL_WALL_LIGHT if fi == 0 else M_PLASTER_LIGHT,
        wt_ext=0.34,
        window_style_fn=win_style,
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_RUST,
        glass_mat=M_GLASS,
        wood_board_mat=M_DOCK_WOOD,
        parapet_height=0.52,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_STEEL_WALL_LIGHT,
        wt_int=0.16,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_ACC_YELLOW,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_DARK, gable_mat=M_STEEL_WALL_DARK, parapet_h=0.50, skylights=0)

    # Full-length raised Glass Skylight Monitor Band spanning the soaring 8.8m hall!
    b.add_box_unity("V6_Detail_NoCol", -1.5, 9.25, -1.0, 19.6, 0.90, 3.8, M_METAL_DARK, bevel=0.02)
    b.add_box_unity("V6_Glass_Col", -1.5, 9.30, -2.92, 19.0, 0.72, 0.05, M_GLASS)
    b.add_box_unity("V6_Glass_Col", -1.5, 9.30, 0.92, 19.0, 0.72, 0.05, M_GLASS)
    b.add_box_unity("V6_Glass_Col", -11.32, 9.30, -1.0, 0.05, 0.72, 3.6, M_GLASS)
    b.add_box_unity("V6_Glass_Col", 8.32, 9.30, -1.0, 0.05, 0.72, 3.6, M_GLASS)
    b.add_box_unity("V6_Roof_Flat_Col", -1.5, 9.80, -1.0, 20.4, 0.18, 4.4, M_ROOF_DARK, vc_mode="roof")
    # Vertical steel mullions along skylight monitor
    for mx in range(-10, 8, 2):
        b.add_box_unity("V6_Detail_NoCol", float(mx), 9.30, -2.94, 0.08, 0.78, 0.10, M_RUST)
        b.add_box_unity("V6_Detail_NoCol", float(mx), 9.30, 0.94, 0.08, 0.78, 0.10, M_RUST)

    # Huge sliding weathered-steel rail freight doors (West door centered on 2-cell portal (0,3,W)+(0,4,W) -> z=-1.0)
    b.add_sectional_door(-15.22, 0.0, -1.0, width=4.0, height=4.10, face_dir="W", panel_mat=M_STEEL_WALL_DARK, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.72, slats=7)
    b.add_sectional_door(15.22, 0.0, 6.0, width=2.20, height=4.10, face_dir="E", panel_mat=M_STEEL_WALL_DARK, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.72, slats=7)
    b.add_sectional_door(-8.0, 0.0, -7.22, width=4.2, height=3.85, face_dir="S", panel_mat=M_RUST, frame_mat=M_ACC_YELLOW, open_fraction=0.72, slats=6)
    b.add_sectional_door(6.0, 0.0, 7.22, width=4.2, height=3.85, face_dir="N", panel_mat=M_RUST, frame_mat=M_ACC_YELLOW, open_fraction=0.72, slats=6)

    # Exterior riveted steel buttress pilasters flanking long facades
    for px in (-13.0, -9.0, -3.0, 1.0, 5.0, 9.0, 13.0):
        b.add_box_unity("V6_Detail_NoCol", float(px), 4.45, -9.20 if not (-11 <= px <= -5) else -7.20, 0.30, 8.90, 0.28, M_RUST, bevel=0.015)
        b.add_box_unity("V6_Detail_NoCol", float(px), 4.45, 9.20 if not (3 <= px <= 9) else 7.20, 0.30, 8.90, 0.28, M_RUST, bevel=0.015)

    # Visible Interior Riveted Steel Warren Roof Trusses flush at y=8.80, grounded by H-columns along atrium edges (z=-3.0/+1.0)
    b.add_steel_truss_roof(-3.0, -1.0, span_x=16.0, span_z=4.0, y_eave=8.12, rise=0.68, count=3, mat_name=M_RUST, axis="Z", chord_w=0.16, flat_top=True, y_top=8.80, support_posts_neg=True, support_posts_pos=True)
    # Crane runway rails tucked cleanly inside the z=-3.0/+1.0 H-columns
    b.add_bridge_crane(-3.0, -1.0, span=3.6, rail_len=15.6, y_rail=6.55, mat_yellow=M_ACC_YELLOW, mat_dark=M_RUST, axis="X", hoist_pos=0.40)

    # Industrial yellow gallery safety railings around the central F1 double-height atrium (x=2..9 -> [-11..+5], z=3..4 -> [-3..+1])
    for sgn_z in (-3.0, 1.0):
        b.add_box_unity("V6_Detail_NoCol", -3.0, 5.42, sgn_z, 16.0, 0.08, 0.08, M_ACC_YELLOW)
        b.add_box_unity("V6_Detail_NoCol", -3.0, 4.92, sgn_z, 16.0, 0.06, 0.06, M_ACC_YELLOW)
        for rx in range(-11, 6, 2):
            b.add_cyl_unity("V6_Detail_NoCol", float(rx), 4.94, sgn_z, 0.04, 1.04, M_METAL_DARK, segs=8)
    for sgn_x in (-11.0, 5.0):
        b.add_box_unity("V6_Detail_NoCol", sgn_x, 5.42, -1.0, 0.08, 0.08, 4.0, M_ACC_YELLOW)
        b.add_box_unity("V6_Detail_NoCol", sgn_x, 4.92, -1.0, 0.06, 0.06, 4.0, M_ACC_YELLOW)

    # Rooftop ventilation turbines + steel exhaust stack
    for vx in (-12.0, -6.0, 0.0, 6.0, 12.0):
        b.add_cyl_unity("V6_Detail_NoCol", float(vx), 9.28, -6.2, 0.36, 0.72, M_METAL_ZINC, segs=12)
        b.add_cyl_unity("V6_Detail_NoCol", float(vx), 9.68, -6.2, 0.50, 0.14, M_METAL_DARK, segs=12)
    b.add_chimney_stack(11.5, 4.5, 8.92, height=4.2, radius=0.34, mat_name=M_RUST, cap_mat=M_METAL_DARK, bands_mat=M_ACC_RED)

    # RANGIERHALLE Signs (Slot 2) on West, East, South & North
    _sign(b, -15.40, 5.55, -1.0, width=6.4, height=1.22, depth=0.14, face_dir="W", slot_idx=2, frame_mat=M_ACC_YELLOW)
    _sign(b, 15.40, 5.55, 2.0, width=6.0, height=1.18, depth=0.14, face_dir="E", slot_idx=2, frame_mat=M_ACC_YELLOW)
    _sign(b, 2.0, 5.55, -9.40, width=6.2, height=1.20, depth=0.14, face_dir="S", slot_idx=2, frame_mat=M_ACC_YELLOW)
    _sign(b, -5.0, 5.55, 9.40, width=6.4, height=1.22, depth=0.14, face_dir="N", slot_idx=2, frame_mat=M_ACC_YELLOW)
    b.add_belt_cornice(4.40, M_ACC_YELLOW, proj=0.06, height=0.16, floor_idx=0)
    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S05_rangierhalle.fbx"))


def build_stellwerk() -> str:
    """14x12m 3G fh=4.0m (12m+!) — Iconic DB signal-box tower: soot clinker shaft + cantilevered raked 360 panoramic cabin."""
    b = _make_builder("building_stellwerk.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.06)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_CTRL_TILE if fi == 2 else (M_CTRL_TILE_DARK if fi == 1 else M_PIT),
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PLASTER_LIGHT if fi < 2 else M_CTRL_TILE, slab_thick=0.16)

    def win_style(fi, x, z, dr, kind):
        if fi == 2:
            return "panoramic_tower"
        return "round_arch_rail"

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER if fi == 0 else (M_CLINKER_DARK if fi == 1 else M_STEEL_TRUSS),
        int_mat_fn=lambda fi, rid, rt: M_CTRL_TILE if fi == 2 else M_PLASTER,
        wt_ext=0.36,
        window_style_fn=win_style,
        frame_mat=M_METAL_DARK,
        sill_mat=M_PLINTH,
        lintel_mat=M_CLINKER_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_DOCK_WOOD,
        corner_pilasters=True,
        parapet_height=0.0,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_CTRL_TILE if fi == 2 else M_PLASTER,
        wt_int=0.16,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_METAL_DARK,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_DARK, gable_mat=M_STEEL_TRUSS, parapet_h=0.22)

    # Strong DB brick shaft belt cornices at F0/F1 & F1/F2
    b.add_belt_cornice(4.00, M_PLINTH, proj=0.14, height=0.24, floor_idx=0)
    b.add_belt_cornice(7.85, M_MIL_CONC_DARK, proj=0.32, height=0.34, floor_idx=1)

    # Dramatic CANTILEVERED DB STELLWERK PANORAMA COLLAR (HOLLOW apron ring strictly outside 14x12m footprint & below y=8.00 -> STAIR_VOID 100% open!)
    # Hollow apron ring: outer 15.6 x 13.6 m, inner opening 14.0 x 12.0 m, y = [7.64 .. 8.00]
    for sgn in (-1.0, 1.0):
        b.add_box_unity("V6_Detail_NoCol", 0.0, 7.82, sgn * 6.42, 15.64, 0.36, 0.80, M_MIL_CONC_DARK, bevel=0.03, vc_mode="trim")
        b.add_box_unity("V6_Detail_NoCol", sgn * 7.42, 7.82, 0.0, 0.80, 0.36, 12.04, M_MIL_CONC_DARK, bevel=0.03, vc_mode="trim")
    # Seal underside of SW exterior alcove cutout (tile="0": x=[-7..-3], z=[-6..-4], strictly clear of F2 interior & STAIR_VOID!)
    b.add_box_unity("V6_Detail_NoCol", -5.0, 7.82, -5.0, 4.24, 0.36, 2.24, M_MIL_CONC_DARK, bevel=0.02, vc_mode="trim")
    # Sloped outer concrete knee braces under overhang
    for bx in (-6.0, -3.0, 0.0, 3.0, 6.0):
        for sgn in (-1.0, 1.0):
            b.add_beam_between_unity("V6_Detail_NoCol", (float(bx), 7.12, sgn * 6.18), (float(bx), 7.82, sgn * 6.82), 0.24, 0.26, M_MIL_CONC_DARK)
    for bz in (-4.5, -1.5, 1.5, 4.5):
        for sgn in (-1.0, 1.0):
            b.add_beam_between_unity("V6_Detail_NoCol", (sgn * 7.18, 7.12, float(bz)), (sgn * 7.82, 7.82, float(bz)), 0.24, 0.26, M_MIL_CONC_DARK)

    # Hollow perimeter concrete parapet collar (y=8.00..8.80) flush atop cantilevered apron ring
    for sgn in (-1.0, 1.0):
        b.add_box_unity("V6_Detail_NoCol", 0.0, 8.40, sgn * 6.70, 15.64, 0.80, 0.24, M_MIL_CONC_DARK, bevel=0.02, vc_mode="trim")
        b.add_box_unity("V6_Detail_NoCol", sgn * 7.70, 8.40, 0.0, 0.24, 0.80, 13.16, M_MIL_CONC_DARK, bevel=0.02, vc_mode="trim")

    # Watertight outward-raked 360° panoramic tinted-glass frustum ring flush between parapet (y=8.80) & roof soffit (y=11.83)!
    _sw_y_bot, _sw_y_top = 8.80, 11.83
    _sw_bot_w, _sw_bot_d = 15.44, 13.44
    _sw_flare = (_sw_y_top - _sw_y_bot) * math.tan(math.radians(10.0))  # +0.534m outward per side
    _sw_top_w, _sw_top_d = _sw_bot_w + 2.0 * _sw_flare, _sw_bot_d + 2.0 * _sw_flare
    b.add_raked_panoramic_glazing_ring(
        cx=0.0, cz=0.0,
        y_bot=_sw_y_bot, y_top=_sw_y_top,
        bot_w=_sw_bot_w, bot_d=_sw_bot_d,
        top_w=_sw_top_w, top_d=_sw_top_d,
        frame_mat=M_METAL_DARK, glass_mat=M_GLASS_TINT,
        mullion_cols_x=6, mullion_cols_z=5,
        glass_thick=0.04, mullion_w=0.11, mullion_d=0.14,
    )

    # Wide overhanging flat DB signal-box roof canopy (17.6 x 15.6 m flush atop y=11.83!) + perimeter yellow fascia trim strips!
    b.add_box_unity("V6_Roof_Flat_Col", 0.0, 12.02, 0.0, 17.6, 0.38, 15.6, M_ROOF_DARK, bevel=0.04, vc_mode="roof")
    for sgn in (-1.0, 1.0):
        b.add_box_unity("V6_Detail_NoCol", 0.0, 12.16, sgn * 7.86, 17.84, 0.14, 0.12, M_ACC_YELLOW, bevel=0.01)
        b.add_box_unity("V6_Detail_NoCol", sgn * 8.86, 12.16, 0.0, 0.12, 0.14, 15.84, M_ACC_YELLOW, bevel=0.01)
    # Catwalk service railing on canopy rim
    for sgn in (-1.0, 1.0):
        b.add_box_unity("V6_Detail_NoCol", 0.0, 13.05, sgn * 7.65, 17.4, 0.06, 0.06, M_METAL_DARK)
        b.add_box_unity("V6_Detail_NoCol", sgn * 8.65, 13.05, 0.0, 0.06, 0.06, 15.4, M_METAL_DARK)
        for rx in range(-8, 9, 2):
            b.add_cyl_unity("V6_Detail_NoCol", float(rx), 12.64, sgn * 7.65, 0.035, 0.86, M_METAL_DARK, segs=6)

    # Rooftop radio equipment box, radar dish & tall DB steel lattice antenna mast (peaks y=19.6m!)
    b.add_box_unity("V6_Detail_NoCol", -4.2, 12.82, 2.2, 3.2, 1.24, 2.6, M_METAL_ZINC, bevel=0.03)
    _add_lattice_mast(b, 3.8, 2.6, 12.22, height=5.8, width_bot=0.80, width_top=0.30, mat_name=M_RUST, beacon_mat=M_EMIT_RED)
    b.add_cyl_unity("V6_Detail_NoCol", 3.8, 14.8, 2.6, 0.65, 0.14, M_FRAME_WHITE, segs=16, rot_x_deg=70.0)
    # Corner aviation strobe beacons
    for bx in (-8.2, 8.2):
        for bz in (-7.2, 7.2):
            b.add_cyl_unity("V6_Detail_NoCol", bx, 12.42, bz, 0.10, 0.22, M_EMIT_AMBER, segs=10)

    # Ground entrance porch canopy covering SW corner door (2,0,W -> x=-3.0, z=-5.0)
    b.add_entrance_canopy(-3.0, -5.0, width=2.8, depth=1.6, y_mount=3.05, face_dir="W", deck_mat=M_ROOF_DARK, trim_mat=M_ACC_YELLOW, steel_mat=M_RUST, posts=False)

    # STELLWERK Signs (Slot 0) mounted cleanly on solid concrete parapet fascia strictly below glazing sill (y=8.80)!
    _sign(b, 0.0, 8.26, -6.96, width=5.6, height=0.88, depth=0.12, face_dir="S", slot_idx=0, frame_mat=M_ACC_YELLOW)
    _sign(b, 7.96, 8.26, 0.0, width=5.4, height=0.88, depth=0.12, face_dir="E", slot_idx=0, frame_mat=M_ACC_YELLOW)
    _sign(b, -7.96, 8.26, 0.0, width=5.2, height=0.86, depth=0.12, face_dir="W", slot_idx=0, frame_mat=M_ACC_YELLOW)

    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S05_stellwerk.fbx"))


def build_feldlazarett() -> str:
    """22x14m 1G fh=4.0m — REAL coupled Bundeswehr/NATO olive tent marquee + ribbed ISO sanitary container wing (0 stone look!)."""
    b = _make_builder("building_feldlazarett.json")
    # Thin mobile flooring pad (NO masonry stone house plinth!)
    b.build_plinth(M_PIT_DARK, bottom_y=-1.45, top_y=-0.06, outset=0.0)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_CTRL_TILE if rid in ("med_vault", "triage_supply") else M_PIT,
        slab_thick=0.08,
    )
    # Omit rigid ceiling so player looks straight up into aluminum tent ribs & olive canvas roof!
    b.build_ceilings(omit_top_ceiling=True)

    def is_iso(rid: str) -> bool:
        return rid in ("med_vault", "triage_supply")

    # Separate tent vs ISO container exterior styling cleanly per room!
    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_ISO_GREEN if rid == "med_vault" else (M_ISO if is_iso(rid) else M_CANVAS),
        int_mat_fn=lambda fi, rid, rt: M_CTRL_TILE if is_iso(rid) else M_CANVAS_CREAM,
        wt_ext=0.10,
        window_style_fn=lambda fi, x, z, dr, kind: "industrial_grid" if x >= 8 else "tent_flap",
        frame_mat=M_METAL_ZINC,
        sill_mat=M_METAL_DARK,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS_FROST,
        wood_board_mat=M_CANVAS_DARK,
        corner_pilasters=False,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_CTRL_TILE if is_iso(rid) else M_CANVAS_CREAM,
        wt_int=0.07,
        door_trim_mat=M_METAL_ZINC,
    )

    # WEST WING (x=-11..+5): Pitched olive NATO SG50/SG30 tent roof!
    b.build_roof(
        "tent", M_CANVAS, trim_mat=M_METAL_ZINC, gable_mat=M_CANVAS_LIGHT, overhang=0.28,
        rect_overrides=[
            (-11.0, 5.0, -7.0, 5.0, 4.0),   # main SG50 marquee covering z=0..5
            (-11.0, -3.0, 3.0, 7.0, 4.0),   # NW SG30 ward wing
            (3.0, 5.0, 3.0, 7.0, 4.0),      # NE connector flap
        ],
    )
    # Olive canvas ridge saddle bridge sealing north notch seam
    b.add_box_unity("V6_Roof_Tent_Col", -3.0, 4.25, 4.85, 8.2, 0.45, 1.15, M_CANVAS, vc_mode="roof")
    # External aluminum tent frame poles, guy ropes & ground stakes around west tent wing!
    for tx in (-11.16, -7.8, -4.4, -1.0, 2.4, 4.95):
        b.add_cyl_unity("V6_Detail_NoCol", tx, 1.94, -7.16, 0.052, 3.88, M_METAL_ZINC, segs=8)
        b.add_cyl_unity("V6_Detail_NoCol", tx, 1.94, 5.16 if -3.0 <= tx <= 3.0 else 7.16, 0.052, 3.88, M_METAL_ZINC, segs=8)
    for tx in (-7.2, -3.2, 0.8):
        b.add_beam_between_unity("V6_Detail_NoCol", (tx, 3.90, -7.0), (tx, 7.25, -1.0), 0.065, 0.065, M_METAL_ZINC)
        b.add_beam_between_unity("V6_Detail_NoCol", (tx, 3.90, 5.0), (tx, 7.25, -1.0), 0.065, 0.065, M_METAL_ZINC)
        b.add_beam_between_unity("V6_Detail_NoCol", (tx, 3.90, -7.0), (tx, 3.90, 5.0), 0.055, 0.055, M_METAL_ZINC)
    b.add_cyl_unity("V6_Detail_NoCol", -3.0, 7.25, -1.0, 0.072, 9.6, M_METAL_ZINC, segs=10, rot_z_deg=90.0)
    # Guy ropes & pegs (strictly clear of South D_EXT (4,0,S) at x=-2.0, North D_EXT (5,5,N) at x=0.0, & North WIN (2,6,N) at x=-6.0!)
    for px in (-11.16, -8.2, 1.4, 4.8):
        b.add_beam_between_unity("V6_Detail_NoCol", (px, 3.88, -7.16), (px, 0.0, -7.16 - 1.55), 0.022, 0.022, M_METAL_DARK)
        b.add_cyl_unity("V6_Detail_NoCol", px, 0.14, -7.16 - 1.55, 0.032, 0.30, M_METAL_ZINC, segs=6)
    for px in (-11.16, -8.2, 4.8):
        bz = 7.16 if px < -3.1 or px > 3.1 else 5.16
        b.add_beam_between_unity("V6_Detail_NoCol", (px, 3.88, bz), (px, 0.0, bz + 1.55), 0.022, 0.022, M_METAL_DARK)
        b.add_cyl_unity("V6_Detail_NoCol", px, 0.14, bz + 1.55, 0.032, 0.30, M_METAL_ZINC, segs=6)
    # Olive canvas mud-skirt flaps (notched cleanly around South D_EXT (4,0,S) at x=-2.0 & West D_EXT (0,2,W) at z=-2.0!)
    b.add_box_unity("V6_Detail_NoCol", -6.98, 0.22, -7.08, 8.24, 0.44, 0.06, M_CANVAS_DARK)
    b.add_box_unity("V6_Detail_NoCol", 1.98, 0.22, -7.08, 6.24, 0.44, 0.06, M_CANVAS_DARK)
    b.add_box_unity("V6_Detail_NoCol", -11.08, 0.22, -4.98, 0.06, 0.44, 4.24, M_CANVAS_DARK)
    b.add_box_unity("V6_Detail_NoCol", -11.08, 0.22, 2.98, 0.06, 0.44, 8.24, M_CANVAS_DARK)

    # EAST WING (x=+5..+11, z=-7..+7): Ribbed Coupled ISO Sanitary Containers (flat metal roof + twist locks + AC!)
    b.add_box_unity("V6_Roof_Flat_Col", 8.05, 4.10, 0.0, 6.20, 0.22, 14.24, M_ISO_GREEN, vc_mode="roof")
    _add_container_corner_castings(b, 5.0, 11.08, -7.08, 7.08, 0.0, 4.18, M_METAL_DARK)
    _add_container_corner_castings(b, 5.0, 11.08, -0.04, 0.04, 0.0, 4.18, M_METAL_DARK)  # seam between 2 coupled 20ft containers
    # Crisp vertical ISO container rib accents along seam & north face (notched at interior D_INT doors z=-4.0 and z=+4.0!)
    b.add_box_unity("V6_Detail_NoCol", 5.0, 2.05, -6.01, 0.22, 4.15, 2.30, M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", 5.0, 2.05, 0.0, 0.22, 4.15, 6.28, M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", 5.0, 2.05, 6.01, 0.22, 4.15, 2.30, M_METAL_DARK)
    for rx in (5.8, 6.6, 7.4, 8.6, 9.4, 10.2):
        b.add_box_unity("V6_Detail_NoCol", rx, 2.0, 7.09, 0.10, 3.65, 0.08, M_METAL_ZINC)
        b.add_box_unity("V6_Detail_NoCol", rx, 2.0, -7.09, 0.10, 3.65, 0.08, M_METAL_ZINC)
    b.add_rooftop_hvac(8.0, 3.8, 4.21, size=(2.2, 0.95, 1.4), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK)
    b.add_rooftop_hvac(8.0, -3.5, 4.21, size=(2.2, 0.95, 1.4), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK)
    # Steel vestibule collar framing North entrance notch door (5,5,N -> x=0.0, z=5.0)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 3.00, 6.05, 2.8, 0.16, 2.2, M_CANVAS_DARK, bevel=0.01)
    for sx in (-1.30, 1.30):
        b.add_cyl_unity("V6_Detail_NoCol", sx, 1.50, 7.05, 0.055, 3.00, M_METAL_ZINC, segs=8)

    # Prominent 3D illuminated Red Crosses on tent & container!
    b.add_red_cross_3d(-11.20, 2.90, 1.0, size=1.35, depth=0.09, face_dir="W", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(-4.2, 2.95, -7.18, size=1.35, depth=0.09, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(11.18, 2.85, 3.5, size=1.20, depth=0.09, face_dir="E", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(8.0, 4.26, 0.0, size=2.80, depth=0.08, face_dir="N", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE) if False else None
    # Horizontal roof medical cross visible from air/isometric
    b.add_box_unity("V6_Detail_NoCol", 8.0, 4.24, 0.0, 2.8, 0.06, 2.8, M_FRAME_WHITE)
    b.add_box_unity("V6_Detail_NoCol", 8.0, 4.28, 0.0, 0.72, 0.05, 2.2, M_EMIT_RED)
    b.add_box_unity("V6_Detail_NoCol", 8.0, 4.28, 0.0, 2.2, 0.05, 0.72, M_EMIT_RED)

    # Overhead tent lighting strip inside main ward
    for lx in (-7.5, -3.5, 0.5):
        b.add_box_unity("V6_Detail_NoCol", lx, 3.74, -1.0, 0.16, 0.06, 2.8, M_EMIT_WARM)

    # FELD-LAZARETT Signs (Slot 4)
    _sign(b, 0.0, 3.45, 7.28, width=3.8, height=0.82, depth=0.10, face_dir="N", slot_idx=4, frame_mat=M_ACC_RED)
    _sign(b, -11.34, 3.30, -3.0, width=4.0, height=0.82, depth=0.10, face_dir="W", slot_idx=4, frame_mat=M_ACC_RED)
    _sign(b, 0.0, 3.30, -7.30, width=4.0, height=0.82, depth=0.10, face_dir="S", slot_idx=4, frame_mat=M_ACC_RED)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S05_feldlazarett.fbx"))


def build_lokschuppen() -> str:
    """24x14m 1G fh=6.4m — Historical DB soot-clinker rectangular locomotive shed with sawtooth roof & 3 round-arch steel doors."""
    b = _make_builder("building_lokschuppen.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_PIT, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_STEEL_WALL_DARK, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER,
        int_mat_fn=lambda fi, rid, rt: M_CLINKER_LIGHT if rid == "loco_pit_bay" else M_PLASTER,
        wt_ext=0.38,
        window_style="round_arch_rail",
        frame_mat=M_METAL_DARK,
        sill_mat=M_PLINTH,
        lintel_mat=M_CLINKER_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_DOCK_WOOD,
        corner_pilasters=True,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_CLINKER_LIGHT,
        wt_int=0.18,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_ACC_YELLOW,
    )
    # Authentic industrial Sawtooth / Sheddach with north skylights -> V6_Roof_Sawtooth_Col!
    b.build_roof("sawtooth", M_ROOF, trim_mat=M_METAL_DARK, gable_mat=M_CLINKER_DARK, glass_mat=M_GLASS)

    # Rhythmic soot-clinker exterior pilasters along South & West facades (framing West windows cleanly!)
    b.add_facade_pilasters(-10.0, -7.0, 10.0, -7.0, 0.0, 6.4, count=6, width=0.42, proj=0.18, mat_name=M_CLINKER_DARK, face_dir="S")
    b.add_facade_pilasters(-12.0, -5.0, -12.0, 5.0, 0.0, 6.4, count=3, width=0.42, proj=0.18, mat_name=M_CLINKER_DARK, face_dir="W")
    b.add_belt_cornice(6.32, M_CLINKER_DARK, proj=0.14, height=0.26, floor_idx=0)

    # 3 MASSIVE Round-Arch Steel Locomotive Entry Portals along North track-facing wall (x=1,4,7 -> cx=-9.0, -3.0, +3.0)!
    for lcx in (-9.0, -3.0, 3.0):
        b.add_sectional_door(lcx, 0.0, 7.22, width=3.2, height=4.55, face_dir="N", panel_mat=M_RUST, frame_mat=M_METAL_DARK, glass_mat=M_GLASS, open_fraction=0.72, slats=7)
        b.add_arch_unity("V6_Detail_NoCol", lcx, 4.55, 7.24, span=3.45, rise=0.95, depth=0.34, thickness=0.26, mat_name=M_CLINKER_DARK, style="round", segs=12, rot_y_deg=0.0)
        # Flush steel maintenance pit border inside + twin track stubs exiting north
        b.add_box_unity("V6_Detail_NoCol", lcx, 0.015, 0.5, 1.85, 0.03, 10.5, M_PIT_DARK)
        for sx in (-0.98, 0.98):
            b.add_box_unity("V6_Detail_NoCol", lcx + sx, 0.022, 1.8, 0.14, 0.04, 12.8, M_ACC_YELLOW)
            b.add_box_unity("V6_Detail_NoCol", lcx + sx * 0.72, 0.025, 8.2, 0.08, 0.05, 2.4, M_RUST)
        # Riveted rooftop smoke exhaust chimney hood aligned over each loco bay!
        b.add_chimney_stack(lcx, 2.0, 6.45, height=3.8, radius=0.38, mat_name=M_METAL_DARK, cap_mat=M_RUST)
        b.add_cyl_unity("V6_Detail_NoCol", lcx, 5.25, 2.0, 0.92, 0.85, M_METAL_DARK, segs=12, radius_top=0.38)

    # Interior wall-to-wall riveted steel Warren trusses spanning the 18m locomotive hall (x=-12..+6), flush at ceiling y=6.26
    b.add_steel_truss_roof(-3.0, 0.0, span_x=18.0, span_z=12.0, y_eave=5.62, rise=0.64, count=4, mat_name=M_RUST, axis="X", chord_w=0.16, flat_top=True, y_top=6.26)

    # LOKSCHUPPEN Signs (Slot 1)
    _sign(b, -3.0, 5.82, 7.42, width=6.2, height=1.18, depth=0.14, face_dir="N", slot_idx=1, frame_mat=M_ACC_RED)
    _sign(b, 0.0, 5.10, -7.40, width=5.6, height=1.08, depth=0.14, face_dir="S", slot_idx=1, frame_mat=M_ACC_RED)
    _sign(b, -12.40, 5.10, 0.0, width=5.0, height=0.98, depth=0.12, face_dir="W", slot_idx=1, frame_mat=M_ACC_RED)
    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S05_lokschuppen.fbx"))


def build_gueterabfertigung() -> str:
    """22x14m 2G fh=3.8m — Red railway clinker freight depot with hip roof & long covered timber loading dock."""
    b = _make_builder("building_gueterabfertigung.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_DOCK_WOOD if (fi == 0 and rid == "freight_bay") else M_PIT,
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PLASTER_LIGHT, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER_WARM if fi == 0 else M_CLINKER,
        int_mat_fn=lambda fi, rid, rt: M_PLASTER_WARM if rid in ("customs_office", "office_archive") else M_CLINKER_LIGHT,
        wt_ext=0.36,
        window_style_fn=lambda fi, x, z, dr, kind: "round_arch_rail" if fi == 0 else "standard",
        frame_mat=M_FRAME_WOOD,
        sill_mat=M_PLINTH,
        lintel_mat=M_CLINKER_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_DOCK_WOOD,
        corner_pilasters=True,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_PLASTER_WARM,
        wt_int=0.16,
        door_trim_mat=M_WOOD_TRIM,
        skirting_mat=M_WOOD_TRIM,
    )
    # Walmdach -> V6_Roof_Hip_Col
    b.build_roof(
        "hip", M_ROOF, trim_mat=M_METAL_DARK, gable_mat=M_CLINKER_WARM,
        overhang=0.72, pitch_deg=30.0, chimney=True, dormers=True, glass_mat=M_GLASS,
    )
    b.add_belt_cornice(3.80, M_PLINTH, proj=0.12, height=0.22, floor_idx=0)

    # Long Covered Timber Freight Loading Dock along West track-facing side (door (0,3,W) -> x=-11.0, z=0.0)
    b.add_box_unity("V6_HeroSolid_Col", -12.30, 0.02, 1.0, 2.6, 0.08, 12.2, M_DOCK_WOOD, bevel=0.01, vc_mode="floor")
    b.add_box_unity("V6_Plinth_Col", -12.30, -0.78, 1.0, 2.6, 1.44, 12.2, M_PLINTH, vc_mode="plinth")
    # Heavy rubber bumper rails along outer dock lip
    for bz in (-4.0, -1.5, 1.0, 3.5, 6.0):
        b.add_box_unity("V6_Detail_NoCol", -13.66, -0.02, bz, 0.14, 0.24, 0.48, M_METAL_DARK)
    # Wide sloped timber canopy supported on riveted iron/timber columns
    b.add_box_unity("V6_Detail_NoCol", -12.45, 3.56, 1.0, 3.1, 0.16, 12.8, M_ROOF_DARK, rot_z_deg=6.0, bevel=0.02)
    b.add_box_unity("V6_Detail_NoCol", -13.98, 3.40, 1.0, 0.10, 0.24, 12.88, M_DOCK_WOOD_DARK)
    for pz in (-4.8, -1.0, 2.8, 6.6):
        b.add_box_unity("V6_Detail_NoCol", -13.42, 1.72, pz, 0.18, 3.40, 0.18, M_RUST)
        b.add_beam_between_unity("V6_Detail_NoCol", (-13.42, 2.65, pz), (-11.15, 3.58, pz), 0.12, 0.16, M_RUST)
    # Freight wooden sliding barn doors framing West opening + blind freight stall
    b.add_sectional_door(-11.22, 0.0, 0.0, width=2.8, height=3.10, face_dir="W", panel_mat=M_DOCK_WOOD_DARK, frame_mat=M_METAL_DARK, open_fraction=0.78, slats=5)
    b.add_sectional_door(-11.22, 0.0, 4.2, width=2.6, height=3.00, face_dir="W", panel_mat=M_DOCK_WOOD_DARK, frame_mat=M_METAL_DARK, glass_mat=None, open_fraction=0.0, slats=5, double_sided=True, wall_thick=0.36)
    # Exterior steps ramp at North end of loading dock
    b.add_exterior_stairs_or_ramp(-12.30, 7.6, width=2.4, length=1.2, y0=0.0, y1=0.0, face_dir="N", mat_name=M_PLINTH)

    # South customs door canopy (4,0,S -> x=-2.0, z=-7.0)
    b.add_entrance_canopy(-2.0, -7.0, width=3.4, depth=1.6, y_mount=3.15, face_dir="S", deck_mat=M_ROOF_DARK, trim_mat=M_DOCK_WOOD_DARK, steel_mat=M_RUST, posts=False)

    # GUETERHOF Signs (Slot 3)
    _sign(b, -14.12, 3.92, 1.0, width=5.6, height=1.10, depth=0.14, face_dir="W", slot_idx=3, frame_mat=M_WOOD_TRIM)
    _sign(b, 2.0, 4.18, -7.38, width=5.2, height=1.02, depth=0.12, face_dir="S", slot_idx=3, frame_mat=M_WOOD_TRIM)
    _sign(b, 11.38, 4.18, 0.0, width=4.8, height=0.96, depth=0.12, face_dir="E", slot_idx=3, frame_mat=M_WOOD_TRIM)
    _sign(b, 0.0, 4.18, 7.38, width=5.2, height=1.02, depth=0.12, face_dir="N", slot_idx=3, frame_mat=M_WOOD_TRIM)
    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S05_gueterabfertigung.fbx"))


def build_munitionsdepot() -> str:
    """16x12m 1G fh=4.2m — Heavily reinforced concrete ammo bunker with sloped wing walls & blast bulkheads."""
    b = _make_builder("building_munitionsdepot.json")
    b.build_plinth(M_MIL_CONC_DARK, bottom_y=-1.65, top_y=-0.06, outset=0.06)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_PIT_DARK, slab_thick=0.16)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_MIL_CONC_LIGHT, slab_thick=0.18)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_MIL_CONC,
        int_mat_fn=lambda fi, rid, rt: M_MIL_CONC_LIGHT,
        wt_ext=0.40,
        window_style="bunker_slit",
        frame_mat=M_METAL_DARK,
        sill_mat=M_MIL_CONC_DARK,
        lintel_mat=M_MIL_CONC_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_METAL_DARK,
        parapet_height=0.52,
        parapet_cap_mat=M_MIL_CONC_DARK,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_MIL_CONC_LIGHT, wt_int=0.22, door_trim_mat=M_METAL_DARK, skirting_mat=M_ACC_YELLOW)
    # Massive reinforced blast concrete roof -> V6_Roof_Bunker_Col!
    b.build_roof("bunker", M_MIL_CONC_DARK, trim_mat=M_METAL_DARK)

    # Sloped reinforced concrete blast wing buttresses around all 4 sides (clear of doors (2,0,S) and (7,5,E)!)
    for bx in (-6.6, 0.2, 4.6):
        b.add_box_unity("V6_Detail_NoCol", bx, 1.50, -6.38, 1.10, 3.05, 0.85, M_MIL_CONC_DARK, rot_x_deg=14.0, bevel=0.04)
    for bx in (-5.5, -1.5, 2.5, 6.2):
        b.add_box_unity("V6_Detail_NoCol", bx, 1.50, 6.38, 1.10, 3.05, 0.85, M_MIL_CONC_DARK, rot_x_deg=-14.0, bevel=0.04)
    for bz in (-3.2, 1.2, 4.2):
        b.add_box_unity("V6_Detail_NoCol", -8.38, 1.50, bz, 0.85, 3.05, 1.10, M_MIL_CONC_DARK, rot_z_deg=-14.0, bevel=0.04)
    for bz in (-4.0, -0.5):
        b.add_box_unity("V6_Detail_NoCol", 8.38, 1.50, bz, 0.85, 3.05, 1.10, M_MIL_CONC_DARK, rot_z_deg=14.0, bevel=0.04)

    # Heavy recessed steel blast bulkhead frames + yellow-black hazard warning bars
    b.add_box_unity("V6_Detail_NoCol", -3.0, 2.72, -6.28, 2.45, 0.26, 0.36, M_METAL_DARK)
    _add_hazard_band(b, -3.0, 2.94, -6.48, 2.5, 0.20, 0.06, "S", seg_w=0.35)
    for sgn in (-1.0, 1.0):
        b.add_box_unity("V6_Detail_NoCol", -3.0 + sgn * 1.16, 1.32, -6.26, 0.16, 2.64, 0.32, M_ACC_YELLOW)
    b.add_box_unity("V6_Detail_NoCol", 8.28, 2.72, 5.0, 0.36, 0.26, 2.25, M_METAL_DARK)
    _add_hazard_band(b, 8.48, 2.94, 5.0, 2.2, 0.20, 0.06, "E", seg_w=0.35)

    # Rooftop armored blast ventilation cowls, tactical steel hatch, corner bastions & lightning arrestor
    for vx, vz in ((-3.5, 1.8), (3.5, 1.8), (3.5, -2.0)):
        b.add_cyl_unity("V6_Detail_NoCol", vx, 5.08, vz, 0.44, 0.72, M_METAL_DARK, segs=12)
        b.add_cyl_unity("V6_Detail_NoCol", vx, 5.52, vz, 0.64, 0.16, M_MIL_CONC_DARK, segs=12)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 5.18, 0.0, 3.4, 0.12, 2.4, M_ACC_YELLOW)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 5.26, 0.0, 3.0, 0.14, 2.0, M_METAL_DARK, bevel=0.02)
    for cx_b in (-7.4, 7.4):
        for cz_b in (-5.4, 5.4):
            b.add_box_unity("V6_Detail_NoCol", cx_b, 5.02, cz_b, 1.45, 0.56, 1.45, M_MIL_CONC_DARK, bevel=0.04)
            b.add_box_unity("V6_Detail_NoCol", cx_b, 5.34, cz_b, 1.32, 0.18, 1.32, M_CANVAS_DARK, bevel=0.05)
    b.add_cyl_unity("V6_Detail_NoCol", -6.5, 6.2, -4.5, 0.05, 3.2, M_METAL_ZINC, segs=8)
    b.add_cyl_unity("V6_Detail_NoCol", -6.5, 7.85, -4.5, 0.10, 0.20, M_EMIT_RED, segs=8)

    # MUNITIONSDEPOT Signs (Slot 6)
    _sign(b, 1.2, 3.65, -6.42, width=4.8, height=0.96, depth=0.12, face_dir="S", slot_idx=6, frame_mat=M_METAL_DARK)
    _sign(b, 8.42, 3.65, -1.0, width=4.4, height=0.88, depth=0.12, face_dir="E", slot_idx=6, frame_mat=M_METAL_DARK)
    _sign(b, 0.0, 3.65, 6.42, width=4.8, height=0.96, depth=0.12, face_dir="N", slot_idx=6, frame_mat=M_METAL_DARK)
    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S05_munitionsdepot.fbx"))


def build_sanitaets_station_ost() -> str:
    """16x12m 1G fh=4.6m — Steel-truss platform medical station with coupled ISO treatment container."""
    b = _make_builder("building_sanitaets_station_ost.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_CTRL_TILE_DARK if rid in ("triage_ward", "triage_supply") else M_PIT, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CTRL_TILE, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_ISO_GREEN if rid in ("triage_supply", "triage_airlock") else M_STEEL_WALL_LIGHT,
        int_mat_fn=lambda fi, rid, rt: M_CTRL_TILE,
        wt_ext=0.22,
        window_style="industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_RUST,
        glass_mat=M_GLASS,
        wood_board_mat=M_DOCK_WOOD,
        corner_pilasters=False,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_CTRL_TILE, wt_int=0.14, door_trim_mat=M_METAL_DARK)
    # Pultdach -> V6_Roof_Shed_Col!
    b.build_roof("shed", M_ROOF, trim_mat=M_RUST, gable_mat=M_ISO_GREEN, overhang=0.72, pitch_deg=9.0, ridge_axis="X")

    _add_container_corner_castings(b, 2.0, 8.08, -4.08, 6.08, 0.0, 4.65, M_METAL_DARK)
    # Structural RustSteelTruss portal ribs framing the station side & ISO seam (skip x=4.8 to keep North D_EXT (6,5,N) at x=5.0 clear!)
    for rx in (-7.8, -4.0, -0.2, 2.0, 3.6, 7.8):
        b.add_box_unity("V6_Detail_NoCol", rx, 2.32, 6.14, 0.20, 4.64, 0.20, M_RUST)
        if rx <= 2.0:
            b.add_box_unity("V6_Detail_NoCol", rx, 2.32, -6.14, 0.20, 4.64, 0.20, M_RUST)
    # Covered West railway platform canopy supported by riveted RustSteelTruss H-columns!
    b.add_entrance_canopy(-8.0, 0.0, width=12.4, depth=3.0, y_mount=3.95, face_dir="W", deck_mat=M_ROOF_DARK, trim_mat=M_ACC_RED, steel_mat=M_RUST, posts=True)
    b.add_box_unity("V6_Detail_NoCol", -9.5, 3.80, 0.0, 1.4, 0.05, 10.6, M_EMIT_COOL)
    # Rooftop HVAC & exhaust unit + medical cross plate on shed roof
    b.add_rooftop_hvac(4.5, 2.2, 5.45, size=(2.4, 0.95, 1.5), body_mat=M_METAL_ZINC, metal_mat=M_METAL_DARK)
    b.add_box_unity("V6_Detail_NoCol", -2.5, 5.56, 0.0, 2.6, 0.08, 2.6, M_FRAME_WHITE, rot_x_deg=-9.0)
    b.add_box_unity("V6_Detail_NoCol", -2.5, 5.62, 0.0, 0.68, 0.06, 2.05, M_EMIT_RED, rot_x_deg=-9.0)
    b.add_box_unity("V6_Detail_NoCol", -2.5, 5.62, 0.0, 2.05, 0.06, 0.68, M_EMIT_RED, rot_x_deg=-9.0)

    # Prominent 3D red crosses + FELD-LAZARETT plaque (Slot 4)
    b.add_red_cross_3d(-11.24, 4.35, -3.5, size=1.18, depth=0.10, face_dir="W", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(-3.0, 3.45, -6.24, size=1.15, depth=0.09, face_dir="S", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    b.add_red_cross_3d(1.5, 3.55, 6.24, size=1.15, depth=0.09, face_dir="N", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)
    _sign(b, -11.30, 4.35, 1.6, width=4.2, height=0.88, depth=0.10, face_dir="W", slot_idx=4, frame_mat=M_ACC_RED)
    b.add_downspouts(M_RUST)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S05_sanitaets_station_ost.fbx"))


def build_container_kranwache() -> str:
    """14x10m 1G fh=4.4m + elevated steel/glass terminal control cabin & clean entrance canopy."""
    b = _make_builder("building_container_kranwache.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_CTRL_TILE if rid == "control_room" else M_PIT, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CTRL_TILE, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_ISO_BLUE if rid == "control_room" else (M_ISO_RED if rid == "guard_room" else M_ISO),
        int_mat_fn=lambda fi, rid, rt: M_CTRL_TILE if rid == "control_room" else M_STEEL_WALL_LIGHT,
        wt_ext=0.22,
        window_style_fn=lambda fi, x, z, dr, kind: "panoramic_tower" if kind == "WIN_SHOP" else "industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_DOCK_WOOD,
        parapet_height=0.26,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_STEEL_WALL_LIGHT, wt_int=0.14, door_trim_mat=M_METAL_DARK)
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_DARK, gable_mat=M_ISO_BLUE, parapet_h=0.26)
    _add_container_corner_castings(b, -7.08, 7.08, -5.08, 5.08, 0.0, 4.46, M_METAL_DARK)

    # Elevated Cantilevered Terminal Control Cabin atop the ISO container base (watertight outward-raked frustum glazing!)
    b.add_cantilever_control_cabin(
        cx=2.4, cz=0.0, base_y=4.48,
        width=7.4, depth=6.2, height=3.45,
        wall_mat=M_ISO_OCHRE, frame_mat=M_METAL_DARK, glass_mat=M_GLASS_TINT, roof_mat=M_ROOF_DARK,
        cant_angle_deg=11.0,
    )
    # Rooftop gantry floodlight frame grounded cleanly onto upper cabin roof slab (y=7.93)
    b.add_box_unity("V6_Detail_NoCol", 2.4, 8.75, 2.4, 5.8, 0.14, 0.14, M_RUST)
    for lx in (0.2, 2.4, 4.6):
        b.add_box_unity("V6_Detail_NoCol", lx, 8.62, 2.55, 0.65, 0.24, 0.20, M_EMIT_WARM)
    b.add_cyl_unity("V6_Detail_NoCol", -0.45, 8.35, 2.4, 0.08, 0.88, M_RUST, segs=8)
    b.add_cyl_unity("V6_Detail_NoCol", 5.25, 8.35, 2.4, 0.08, 0.88, M_RUST, segs=8)
    b.add_cyl_unity("V6_Detail_NoCol", 5.25, 8.92, 2.4, 0.12, 0.24, M_EMIT_AMBER, segs=10)

    # Clean cantilevered entrance canopy over South guard door D_EXT (5,0,S -> x=4.0, z=-5.0)
    # (Decorative non-walkable NoCol exterior staircase removed per #244/#245 — upper cabin is 1G decorative cupola with no interior door.)
    b.add_entrance_canopy(4.0, -5.0, width=3.0, depth=1.35, y_mount=2.95, face_dir="S", deck_mat=M_METAL_DARK, trim_mat=M_ACC_YELLOW, steel_mat=M_RUST, posts=False)

    # KRANWACHE Signs (Slot 7)
    _sign(b, 2.2, 4.10, 5.26, width=4.6, height=0.90, depth=0.12, face_dir="N", slot_idx=7, frame_mat=M_ACC_YELLOW)
    _sign(b, -7.26, 3.85, -1.0, width=4.0, height=0.82, depth=0.12, face_dir="W", slot_idx=7, frame_mat=M_ACC_YELLOW)
    _sign(b, 3.6, 3.72, -5.26, width=4.2, height=0.84, depth=0.12, face_dir="S", slot_idx=7, frame_mat=M_ACC_YELLOW)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S05_container_kranwache.fbx"))


def build_bahnuebergang_wache() -> str:
    """14x10m 1G fh=4.0m — Classic DB clinker/slate crossing keeper house with projecting glazed track bay & gable roof."""
    b = _make_builder("building_bahnuebergang_wache.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_DOCK_WOOD if rid == "guard_room" else M_PIT, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_PLASTER_WARM, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER,
        int_mat_fn=lambda fi, rid, rt: M_PLASTER_WARM,
        wt_ext=0.34,
        window_style="round_arch_rail",
        frame_mat=M_FRAME_WOOD,
        sill_mat=M_PLINTH,
        lintel_mat=M_CLINKER_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_DOCK_WOOD,
        corner_pilasters=True,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_PLASTER_WARM, wt_int=0.16, door_trim_mat=M_WOOD_TRIM, skirting_mat=M_WOOD_TRIM)
    # Satteldach -> V6_Roof_Gable_Col!
    b.build_roof(
        "gable", M_ROOF, trim_mat=M_METAL_DARK, gable_mat=M_ROOF_DARK,
        overhang=0.58, pitch_deg=35.0, ridge_axis="X", chimney=True, dormers=False,
    )
    b.add_belt_cornice(2.85, M_PLINTH, proj=0.09, height=0.16, floor_idx=0)

    # Projecting Glazed Track-Observation Bay Window (Strecken-Erker) on North crossing-facing wall (x=+3.0, z=+5.0, clear of D_EXT at x=-2.0!)
    ex_c, ez_c = 3.2, 5.55
    b.add_box_unity("V6_HeroSolid_Col", ex_c, 0.56, ez_c, 3.6, 1.12, 1.25, M_CLINKER_DARK, bevel=0.03)
    b.add_box_unity("V6_Glass_Col", ex_c, 1.98, ez_c + 0.60, 3.30, 1.56, 0.04, M_GLASS)
    b.add_box_unity("V6_Glass_Col", ex_c - 1.76, 1.98, ez_c, 0.04, 1.56, 1.12, M_GLASS)
    b.add_box_unity("V6_Glass_Col", ex_c + 1.76, 1.98, ez_c, 0.04, 1.56, 1.12, M_GLASS)
    for mx in (ex_c - 1.76, ex_c - 0.6, ex_c + 0.6, ex_c + 1.76):
        b.add_box_unity("V6_Detail_NoCol", mx, 1.98, ez_c + 0.62, 0.09, 1.66, 0.09, M_FRAME_WOOD)
    b.add_box_unity("V6_Roof_Gable_Col", ex_c, 2.94, ez_c + 0.05, 3.9, 0.22, 1.55, M_ROOF_DARK, rot_x_deg=12.0, bevel=0.02, vc_mode="roof")

    # Small slate canopy over North door (2,4,N -> x=-2.0, z=5.0)
    b.add_entrance_canopy(-2.0, 5.0, width=2.8, depth=1.35, y_mount=2.92, face_dir="N", deck_mat=M_ROOF_DARK, trim_mat=M_FRAME_WOOD, steel_mat=M_METAL_DARK, posts=False)

    # Classic German Railway St. Andrew's Cross (Andreaskreuz) & crossing warning light in NW notch corner!
    ax, az = -6.0, 4.1
    b.add_cyl_unity("V6_Detail_NoCol", ax, 1.45, az, 0.06, 2.90, M_METAL_ZINC, segs=8)
    b.add_box_unity("V6_Detail_NoCol", ax, 2.45, az + 0.08, 1.25, 0.18, 0.04, M_FRAME_WHITE, rot_z_deg=35.0)
    b.add_box_unity("V6_Detail_NoCol", ax, 2.45, az + 0.08, 1.25, 0.18, 0.04, M_FRAME_WHITE, rot_z_deg=-35.0)
    b.add_box_unity("V6_Detail_NoCol", ax, 2.45, az + 0.11, 0.36, 0.16, 0.03, M_ACC_RED, rot_z_deg=35.0)
    b.add_box_unity("V6_Detail_NoCol", ax, 2.45, az + 0.11, 0.36, 0.16, 0.03, M_ACC_RED, rot_z_deg=-35.0)
    b.add_cyl_unity("V6_Detail_NoCol", ax, 3.05, az + 0.10, 0.12, 0.10, M_EMIT_RED, segs=12, rot_x_deg=90.0)
    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S05_bahnuebergang_wache.fbx"))


# ---------------------------------------------------------------------------
# 5 Bespoke S05 Hero Interior Props (ONLY Mat_POI_S05_*)
# ---------------------------------------------------------------------------

def build_prop_signal_lever_desk() -> str:
    """DB Spurplan-Gleisbild-Stelltisch & Funkrack for Stellwerk F2, Kranwache & Bahnübergang."""
    clear_scene()
    p = _PropBuilder("Prop_SignalLeverDesk")
    # Desk base cabinet & kickplate
    p.box(0.0, 0.06, 0.0, 2.50, 0.12, 0.90, M_METAL_DARK)
    p.box(0.0, 0.44, 0.0, 2.56, 0.64, 0.94, M_CTRL_TILE_DARK, bevel=0.015)
    # Sloped track-diagram control surface (Gleisbildpult)
    p.box(0.0, 0.86, 0.06, 2.60, 0.16, 0.98, M_METAL_DARK, rot_x=18.0, bevel=0.012)
    p.box(0.0, 0.94, 0.06, 2.40, 0.03, 0.72, M_CTRL_TILE, rot_x=18.0)
    # Glowing track diagram lines + signal indicator lamps (green/amber/red)
    for lz in (-0.18, 0.0, 0.18):
        p.box(0.0, 0.96 - lz * 0.30, 0.06 + lz * 0.95, 2.15, 0.018, 0.03, M_METAL_DARK, rot_x=18.0)
    for lx, mat_l in ((-0.82, M_EMIT_GREEN), (-0.42, M_EMIT_AMBER), (0.05, M_EMIT_GREEN), (0.50, M_EMIT_RED), (0.90, M_EMIT_GREEN)):
        p.box(lx, 0.97, 0.04, 0.14, 0.03, 0.08, mat_l, rot_x=18.0)
    # Rear upright steel radio relay rack tower
    p.box(-0.92, 1.38, -0.34, 0.62, 1.44, 0.44, M_METAL_DARK, bevel=0.012)
    for ry in (1.05, 1.35, 1.65, 1.92):
        p.box(-0.92, ry, -0.11, 0.50, 0.18, 0.04, M_METAL_ZINC)
        p.box(-0.74, ry, -0.085, 0.06, 0.05, 0.015, M_EMIT_GREEN if ry != 1.65 else M_EMIT_AMBER)
    # Dispatch gooseneck monitors on right rear
    for mx in (0.35, 0.90):
        p.box(mx, 1.24, -0.26, 0.48, 0.34, 0.04, M_METAL_DARK)
        p.box(mx, 1.24, -0.235, 0.42, 0.28, 0.015, M_EMIT_COOL)
        p.cyl(mx, 1.00, -0.28, 0.03, 0.26, M_METAL_DARK, segs=8)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S05_SignalLeverDesk.fbx"))


def build_prop_loco_pit_jack() -> str:
    """Heavy locomotive axle pit jack & rolling workshop tool cart for Lokschuppen & Rangierhalle."""
    clear_scene()
    p = _PropBuilder("Prop_LocoPitJack")
    # Heavy rolling steel base frame across pit rails
    p.box(-0.40, 0.09, 0.0, 1.60, 0.14, 1.15, M_METAL_DARK, bevel=0.015)
    for sx in (-1.05, 0.25):
        for sz in (-0.54, 0.54):
            p.cyl(sx, 0.10, sz, 0.10, 0.08, M_RUST, segs=12, rot_x=90.0)
    # Twin yellow hydraulic lifting rams + steel saddle yoke
    for sz in (-0.28, 0.28):
        p.cyl(-0.40, 0.62, sz, 0.12, 0.96, M_ACC_YELLOW, segs=12)
        p.cyl(-0.40, 1.16, sz, 0.075, 0.48, M_METAL_ZINC, segs=12)
    p.box(-0.40, 1.40, 0.0, 0.54, 0.18, 0.92, M_ACC_YELLOW, bevel=0.015)
    p.box(-0.40, 1.50, 0.0, 0.36, 0.06, 0.80, M_METAL_DARK)
    # Adjacent red rolling workshop tool chest
    p.box(0.95, 0.08, 0.12, 0.82, 0.08, 0.52, M_METAL_DARK)
    p.box(0.95, 0.56, 0.12, 0.80, 0.88, 0.50, M_ACC_RED, bevel=0.012)
    for dy in (0.28, 0.46, 0.64, 0.82):
        p.box(0.95, dy, 0.38, 0.68, 0.12, 0.025, M_METAL_ZINC)
    p.box(0.95, 1.02, 0.12, 0.84, 0.04, 0.54, M_METAL_DARK)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S05_LocoPitJack.fbx"))


def build_prop_military_ops_table() -> str:
    """Military tactical command map table with field radios for Checkpoint Kommando."""
    clear_scene()
    p = _PropBuilder("Prop_MilitaryOpsTable")
    for sx in (-1.02, 1.02):
        for sz in (-0.48, 0.48):
            p.box(sx, 0.40, sz, 0.08, 0.80, 0.08, M_CANVAS_DARK)
    p.box(0.0, 0.24, 0.0, 1.98, 0.05, 0.90, M_METAL_DARK)
    p.box(0.0, 0.82, 0.0, 2.36, 0.08, 1.24, M_CANVAS, bevel=0.012)
    # Glowing tactical map overlay sheet
    p.box(-0.22, 0.87, 0.0, 1.48, 0.02, 0.92, M_PLASTER_LIGHT)
    p.box(-0.22, 0.882, 0.0, 1.32, 0.01, 0.76, M_EMIT_AMBER, rot_y=0.0) if False else None
    p.box(-0.22, 0.884, 0.0, 0.38, 0.012, 0.24, M_ACC_RED)
    p.box(0.18, 0.884, 0.16, 0.24, 0.012, 0.18, M_ACC_BLUE)
    # Olive tactical field radio transceiver + whip antenna
    p.box(0.84, 1.02, -0.22, 0.44, 0.32, 0.34, M_CANVAS_DARK, bevel=0.01)
    p.box(0.84, 1.04, -0.045, 0.24, 0.12, 0.015, M_EMIT_GREEN)
    p.cyl(0.98, 1.54, -0.32, 0.016, 0.84, M_METAL_DARK, segs=6)
    # Military ammo box stowed underneath table
    p.box(-0.45, 0.40, 0.0, 0.46, 0.26, 0.28, M_CANVAS_DARK, bevel=0.01)
    p.box(0.32, 0.40, 0.0, 0.46, 0.26, 0.28, M_CANVAS_DARK, bevel=0.01)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S05_MilitaryOpsTable.fbx"))


def build_prop_ammo_crate_rack() -> str:
    """Heavy-duty 3-tier military ammo-crate pallet rack for Munitionsdepot, Rangierhalle & Güterabfertigung."""
    clear_scene()
    p = _PropBuilder("Prop_AmmoCrateRack")
    for sx in (-1.18, 0.0, 1.18):
        for sz in (-0.46, 0.46):
            p.box(sx, 1.24, sz, 0.09, 2.48, 0.09, M_ACC_BLUE)
    for ly in (0.18, 0.96, 1.74):
        p.box(0.0, ly, -0.46, 2.46, 0.09, 0.07, M_ACC_YELLOW)
        p.box(0.0, ly, 0.46, 2.46, 0.09, 0.07, M_ACC_YELLOW)
        p.box(0.0, ly + 0.02, 0.0, 2.38, 0.05, 0.86, M_DOCK_WOOD)
    # Stenciled olive military ammo crates + steel banding + red hazmat marks
    crates = [
        (-0.62, 0.46, 0.0, 0.96, 0.48, 0.64, M_CANVAS_DARK),
        (0.58, 0.42, 0.0, 0.88, 0.40, 0.60, M_DOCK_WOOD_DARK),
        (-0.58, 1.22, 0.0, 0.86, 0.44, 0.62, M_CANVAS),
        (0.56, 1.26, 0.0, 0.98, 0.52, 0.62, M_CANVAS_DARK),
        (-0.48, 2.02, 0.0, 0.90, 0.48, 0.58, M_METAL_DARK),
        (0.58, 1.98, 0.0, 0.82, 0.40, 0.56, M_CANVAS),
    ]
    for cx, cy, cz, sx, sy, sz, mat in crates:
        p.box(cx, cy, cz, sx, sy, sz, mat, bevel=0.012)
        p.box(cx, cy, cz + sz * 0.5 + 0.008, sx * 0.22, sy * 0.26, 0.016, M_ACC_RED)
        p.box(cx - sx * 0.30, cy, cz, 0.03, sy + 0.02, sz + 0.02, M_METAL_ZINC)
        p.box(cx + sx * 0.30, cy, cz, 0.03, sy + 0.02, sz + 0.02, M_METAL_ZINC)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S05_AmmoCrateRack.fbx"))


def build_prop_field_surgery_unit() -> str:
    """Mobile NATO field surgery table, sterilizer cabinet & overhead lamp for Feldlazarett & Sanitäts-Station Ost."""
    clear_scene()
    p = _PropBuilder("Prop_FieldSurgeryUnit")
    # Rugged olive/steel mobile operating table pedestal
    p.box(-0.20, 0.06, 0.0, 0.82, 0.12, 0.62, M_METAL_DARK, bevel=0.012)
    p.cyl(-0.20, 0.42, 0.0, 0.14, 0.62, M_METAL_ZINC, segs=12)
    p.box(-0.20, 0.78, 0.0, 1.88, 0.08, 0.68, M_METAL_ZINC, bevel=0.01)
    p.box(-0.34, 0.86, 0.0, 1.38, 0.08, 0.64, M_CANVAS_DARK, bevel=0.02)
    p.box(0.54, 0.96, 0.0, 0.52, 0.08, 0.62, M_CANVAS_DARK, rot_z=22.0, bevel=0.02)
    # Articulated overhead surgical lamp boom
    p.cyl(-0.98, 1.15, -0.46, 0.035, 2.30, M_METAL_ZINC, segs=10)
    p.box(-0.56, 2.26, -0.22, 0.96, 0.05, 0.06, M_METAL_ZINC, rot_y=-26.0)
    p.cyl(-0.14, 2.12, 0.0, 0.30, 0.10, M_FRAME_WHITE, segs=16)
    p.cyl(-0.14, 2.06, 0.0, 0.24, 0.04, M_EMIT_COOL, segs=16)
    # Stainless sterilizer cabinet & vitals monitor on side
    p.box(0.98, 0.48, -0.34, 0.68, 0.94, 0.52, M_METAL_ZINC, bevel=0.012)
    p.box(0.98, 0.62, -0.075, 0.52, 0.24, 0.02, M_METAL_DARK)
    p.box(0.98, 1.18, -0.34, 0.44, 0.30, 0.05, M_METAL_DARK)
    p.box(0.98, 1.18, -0.31, 0.38, 0.24, 0.015, M_EMIT_GREEN)
    # IV drip stand with bottle
    p.cyl(-0.96, 0.95, 0.42, 0.022, 1.88, M_METAL_ZINC, segs=8)
    p.box(-0.96, 1.88, 0.42, 0.34, 0.02, 0.02, M_METAL_ZINC)
    p.cyl(-1.08, 1.72, 0.42, 0.05, 0.22, M_GLASS, bucket="V6_Glass_NoCol", segs=10)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S05_FieldSurgeryUnit.fbx"))


def main() -> None:
    os.makedirs(OUT_DIR, exist_ok=True)
    exported = [
        build_checkpoint_kommando(),
        build_rangierhalle(),
        build_stellwerk(),
        build_feldlazarett(),
        build_lokschuppen(),
        build_gueterabfertigung(),
        build_munitionsdepot(),
        build_sanitaets_station_ost(),
        build_container_kranwache(),
        build_bahnuebergang_wache(),
        build_prop_signal_lever_desk(),
        build_prop_loco_pit_jack(),
        build_prop_military_ops_table(),
        build_prop_ammo_crate_rack(),
        build_prop_field_surgery_unit(),
    ]
    print(f"[build_poi_v6_sector05] Exported {len(exported)} assets -> {OUT_DIR}")
    for path in exported:
        print(f"  OK {os.path.basename(path)} ({os.path.getsize(path) // 1024} KB)")


if __name__ == "__main__":
    main()
