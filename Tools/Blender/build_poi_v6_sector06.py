"""
ZSE POI V6 Sector 06 Builder — Map06_Chemiepark (10 POIs + 5 Hero Props)
=========================================================================
Single-owner Blender 5.0 script generating all 15 unique FBX assets under:
  Assets/_Project/Art/Models/Environment/POI_V6/S06/

Buildings (10 bespoke Chemiepark-Endgame silhouettes, ONLY Mat_POI_S06_*):
  1. POI_V6_S06_serum_labor.fbx
  2. POI_V6_S06_reaktorhalle.fbx
  3. POI_V6_S06_leitstand.fbx
  4. POI_V6_S06_werksfeuerwehr.fbx
  5. POI_V6_S06_gefahrstoff_lager.fbx
  6. POI_V6_S06_tank_pumpstation.fbx
  7. POI_V6_S06_werkstor_sued.fbx
  8. POI_V6_S06_kuehlwerk_no.fbx
  9. POI_V6_S06_b54_rastposten.fbx
 10. POI_V6_S06_lkw_waage.fbx

Hero Interior Props (5 bespoke multi-material props, ONLY Mat_POI_S06_*):
 11. POI_V6_Prop_S06_GlassReactorVessel.fbx
 12. POI_V6_Prop_S06_DekonShowerArch.fbx
 13. POI_V6_Prop_S06_ProcessControlArc.fbx
 14. POI_V6_Prop_S06_FireGearLockerRow.fbx
 15. POI_V6_Prop_S06_ChemPumpManifold.fbx

SignAtlas S06 slots (from poi_v6_baker.py SECTOR_SIGNS["S06"]):
  0: SERUM-LABOR     | 1: WERKSFEUERWEHR
  2: REAKTORHALLE    | 3: LEITSTAND
  4: GEFAHRSTOFF     | 5: KUEHLWERK
  6: LKW-WAAGE       | 7: WERKSTOR SUED

CLI:
  blender --background --python Tools/Blender/build_poi_v6_sector06.py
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
from mathutils import Matrix, Vector

from poi_v6_common import (
    DIR_INFO,
    OPPOSITE_DIR,
    PoiV6Builder,
    _MeshBucket,
    _eval_vc_linear,
    _face_dir_basis,
    _unity_rot_to_blender,
    b2u,
    clear_scene,
    export_poi_v6_fbx,
    sign_atlas_uv_rect,
    u2b,
)

REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
BLD_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Data", "Maps", "sector_06_chemiepark", "buildings")
OUT_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Models", "Environment", "POI_V6", "S06")

# ---------------------------------------------------------------------------
# Strict Sector 06 Material Palette (ONLY Mat_POI_S06_*!)
# ---------------------------------------------------------------------------

M_SIGN = "Mat_POI_S06_SignAtlas"

M_ALU = "Mat_POI_S06_ChemAluCladding"
M_ALU_DARK = "Mat_POI_S06_ChemAluCladding_Dark"
M_ALU_LIGHT = "Mat_POI_S06_ChemAluCladding_Light"
M_ALU_SLATE = "Mat_POI_S06_ChemAluCladding_Slate"
M_ALU_BLUE = "Mat_POI_S06_ChemAluCladding_Blue"

M_CURTAIN = "Mat_POI_S06_CleanroomCurtain"
M_CURTAIN_LIGHT = "Mat_POI_S06_CleanroomCurtain_Light"
M_CURTAIN_DARK = "Mat_POI_S06_CleanroomCurtain_Dark"
M_CURTAIN_CYAN = "Mat_POI_S06_CleanroomCurtain_Cyan"

M_CLINKER = "Mat_POI_S06_FireStationClinker"
M_CLINKER_DARK = "Mat_POI_S06_FireStationClinker_Dark"
M_CLINKER_RED = "Mat_POI_S06_FireStationClinker_Red"

M_EPOXY = "Mat_POI_S06_AcidEpoxyFloor"
M_EPOXY_CYAN = "Mat_POI_S06_AcidEpoxyFloor_Cyan"
M_EPOXY_DARK = "Mat_POI_S06_AcidEpoxyFloor_Dark"
M_EPOXY_LIGHT = "Mat_POI_S06_AcidEpoxyFloor_Light"
M_EPOXY_SLATE = "Mat_POI_S06_AcidEpoxyFloor_Slate"

M_GRATING = "Mat_POI_S06_CatwalkGrating"
M_BLAST = "Mat_POI_S06_BlastConcrete"
M_BLAST_DARK = "Mat_POI_S06_BlastConcrete_Dark"
M_BLAST_LIGHT = "Mat_POI_S06_BlastConcrete_Light"
M_BLAST_SLATE = "Mat_POI_S06_BlastConcrete_Slate"

M_HAZARD = "Mat_POI_S06_HazardStripeTrim"
M_ROOF = "Mat_POI_S06_ChemRoofTech"
M_ROOF_DARK = "Mat_POI_S06_ChemRoofTech_Dark"
M_ROOF_SLATE = "Mat_POI_S06_ChemRoofTech_Slate"

M_CTRL_FLOOR = "Mat_POI_S06_ControlRoomFloor"
M_CTRL_DARK = "Mat_POI_S06_ControlRoomFloor_Dark"
M_DEPOT_FLOOR = "Mat_POI_S06_DepotFloorNonSlip"
M_DEPOT_RED = "Mat_POI_S06_DepotFloorNonSlip_Red"
M_DEPOT_DARK = "Mat_POI_S06_DepotFloorNonSlip_Dark"
M_CLEAN_CEIL = "Mat_POI_S06_CleanroomCeiling"
M_CLEAN_CEIL_LIGHT = "Mat_POI_S06_CleanroomCeiling_Light"

M_METAL_DARK = "Mat_POI_S06_MetalDark"
M_METAL_ZINC = "Mat_POI_S06_MetalZinc"
M_STEEL_TRUSS = "Mat_POI_S06_SteelTruss"
M_FRAME_ANO = "Mat_POI_S06_FrameAnodized"
M_FRAME_WHITE = "Mat_POI_S06_FrameWhite"
M_DOOR_METAL = "Mat_POI_S06_DoorMetal"
M_PLINTH = "Mat_POI_S06_Plinth"
M_ACC_RED = "Mat_POI_S06_AccentRed"
M_ACC_YELLOW = "Mat_POI_S06_AccentYellow"
M_ACC_GREEN = "Mat_POI_S06_AccentGreen"
M_ACC_BLUE = "Mat_POI_S06_AccentBlue"

M_GLASS = "Mat_POI_S06_Glass_Clear"
M_GLASS_TINT = "Mat_POI_S06_Glass_Tinted"
M_GLASS_FROST = "Mat_POI_S06_Glass_Frosted"

M_EMIT_WARM = "Mat_POI_S06_Emissive_Warm"
M_EMIT_COOL = "Mat_POI_S06_Emissive_Cool"
M_EMIT_RED = "Mat_POI_S06_Emissive_RedCross"
M_EMIT_AMBER = "Mat_POI_S06_Emissive_Amber"
M_EMIT_CYAN = "Mat_POI_S06_Emissive_Cyan"


def _make_builder(json_file: str) -> PoiV6Builder:
    clear_scene()
    return PoiV6Builder(os.path.join(BLD_DIR, json_file), "S06")


def _sign(
    b: PoiV6Builder,
    cx: float, cy: float, cz: float,
    width: float, height: float, depth: float,
    face_dir: str,
    slot_idx: int,
    frame_mat: str = M_METAL_DARK,
) -> None:
    """Delegate directly to verified manifold add_sign_plaque_unity in poi_v6_common."""
    b.add_sign_plaque_unity(
        cx, cy, cz, width, height, depth, face_dir,
        mat_name=M_SIGN,
        uv_rect=sign_atlas_uv_rect(slot_idx),
        frame_mat=frame_mat,
        back_mat=M_METAL_DARK,
    )


def _add_void_railings_3d(
    b: PoiV6Builder,
    floor_idx: int,
    post_mat: str = M_STEEL_TRUSS,
    rail_mat: str = M_ACC_YELLOW,
    kick_mat: str = M_HAZARD,
    height: float = 1.08,
) -> None:
    """Emit crisp industrial steel guardrails + kickboards along every F1 RAILING edge."""
    fl = b.floor_by_idx.get(floor_idx)
    if fl is None:
        return
    fy = b.floor_y(floor_idx)
    tiles = fl["tiles"]
    ops = b.openings_by_floor.get(floor_idx, {})
    seen = set()
    for z in range(b.gd):
        for x in range(b.gw):
            if str(tiles[z][x]) in ("0", "STAIR_VOID", "SOLID"):
                continue
            for dr, (dx, dz, _) in DIR_INFO.items():
                nx, nz = x + dx, z + dz
                if not (0 <= nx < b.gw and 0 <= nz < b.gd):
                    continue
                if str(tiles[nz][nx]) != "STAIR_VOID":
                    continue
                opp = OPPOSITE_DIR[dr]
                if ops.get((x, z, dr)) != "RAILING" and ops.get((nx, nz, opp)) != "RAILING":
                    continue
                key = tuple(sorted(((x, z), (nx, nz))))
                if key in seen:
                    continue
                seen.add(key)
                ex, ez = b.edge_center(x, z, dr)
                right, _, out_n = _face_dir_basis(dr)
                yaw = 0.0 if dr in ("N", "S") else 90.0
                # Offset slightly onto walkable slab edge
                base = Vector((ex, fy, ez)) - out_n * 0.07
                # Toe-board / kickplate
                b.add_box_unity("V6_Detail_NoCol", base.x, fy + 0.09, base.z, b.cs - 0.04, 0.14, 0.045, kick_mat, rot_y_deg=yaw)
                # Mid & top handrail bars
                b.add_box_unity("V6_Detail_NoCol", base.x, fy + height * 0.54, base.z, b.cs - 0.02, 0.045, 0.045, rail_mat, rot_y_deg=yaw)
                b.add_box_unity("V6_Detail_NoCol", base.x, fy + height, base.z, b.cs + 0.02, 0.06, 0.06, rail_mat, rot_y_deg=yaw, bevel=0.008)
                # 3 vertical stanchion posts
                for sgn in (-0.46, 0.0, 0.46):
                    pp = base + right * (sgn * b.cs)
                    b.add_box_unity("V6_Detail_NoCol", pp.x, fy + height * 0.5, pp.z, 0.055, height, 0.055, post_mat)


def _add_louver_bank(
    b: PoiV6Builder,
    cx: float, cy: float, cz: float,
    width: float, height: float,
    face_dir: str,
    slats: int = 8,
    frame_mat: str = M_METAL_DARK,
    slat_mat: str = M_ALU_LIGHT,
) -> None:
    right, _, out_n = _face_dir_basis(face_dir)
    yaw = 0.0 if face_dir in ("N", "S") else 90.0
    fc = Vector((cx, cy, cz)) + out_n * 0.10
    b.add_box_unity("V6_Detail_NoCol", fc.x, fc.y, fc.z, width, height, 0.18, frame_mat, rot_y_deg=yaw, bevel=0.015)
    # Recessed dark shadow core
    dc = fc + out_n * 0.05
    b.add_box_unity("V6_Detail_NoCol", dc.x, dc.y, dc.z, width - 0.18, height - 0.18, 0.06, M_METAL_DARK, rot_y_deg=yaw)
    sh = (height - 0.24) / float(max(2, slats))
    for i in range(max(2, slats)):
        sy = cy - (height - 0.24) * 0.5 + (i + 0.5) * sh
        sc = Vector((cx, sy, cz)) + out_n * 0.20
        rot_x = 28.0
        b.add_box_unity("V6_Detail_NoCol", sc.x, sc.y, sc.z, width - 0.22, 0.075, 0.13, slat_mat, rot_y_deg=yaw, rot_x_deg=rot_x, rot_z_deg=0.0)


def _add_hazard_band(b: PoiV6Builder, x0: float, x1: float, z0: float, z1: float, y: float, height: float = 0.28, proj: float = 0.05) -> None:
    """Wrap a perimeter hazard band around F0 exterior walls, automatically skipping every D_EXT/OPEN doorway."""
    f0 = b.floor_by_idx.get(0)
    ops0 = b.openings_by_floor.get(0, {})
    portal0 = b.portal_side_by_floor.get(0, {})
    skip_by_side: dict[str, list[tuple[float, float]]] = {"S": [], "N": [], "W": [], "E": []}
    if f0 is not None:
        for op in f0.get("openings", []):
            kind = str(op.get("kind", "")).upper()
            if kind not in ("D_EXT", "OPEN"):
                continue
            ox, oz = int(op["x"]), int(op["z"])
            dr = str(op["dir"]).upper()
            ex, ez = b.edge_center(ox, oz, dr)
            is_portal = portal0.get((ox, oz, dr)) in ("neg", "pos")
            hw = 1.05 if is_portal else 0.88
            if dr in ("S", "N"):
                side_z = z0 if dr == "S" else z1
                if abs(ez - side_z) < 0.5:
                    skip_by_side[dr].append((ex - hw, ex + hw))
            elif dr in ("W", "E"):
                side_x = x0 if dr == "W" else x1
                if abs(ex - side_x) < 0.5:
                    skip_by_side[dr].append((ez - hw, ez + hw))

    def _emit_segments(a0: float, a1: float, skips: list[tuple[float, float]], emit_fn) -> None:
        intervals = [(a0, a1)]
        for s0, s1 in sorted(skips):
            nxt = []
            for p0, p1 in intervals:
                if s1 <= p0 or s0 >= p1:
                    nxt.append((p0, p1))
                else:
                    if p0 < s0:
                        nxt.append((p0, s0))
                    if s1 < p1:
                        nxt.append((s1, p1))
            intervals = nxt
        for p0, p1 in intervals:
            if p1 - p0 > 0.12:
                emit_fn(0.5 * (p0 + p1), p1 - p0)

    _emit_segments(x0 - 0.06, x1 + 0.06, skip_by_side["S"], lambda cx, w: b.add_box_unity("V6_Detail_NoCol", cx, y, z0 - proj, w, height, 0.06, M_HAZARD))
    _emit_segments(x0 - 0.06, x1 + 0.06, skip_by_side["N"], lambda cx, w: b.add_box_unity("V6_Detail_NoCol", cx, y, z1 + proj, w, height, 0.06, M_HAZARD))
    _emit_segments(z0 - 0.06, z1 + 0.06, skip_by_side["W"], lambda cz, w: b.add_box_unity("V6_Detail_NoCol", x0 - proj, y, cz, 0.06, height, w, M_HAZARD))
    _emit_segments(z0 - 0.06, z1 + 0.06, skip_by_side["E"], lambda cz, w: b.add_box_unity("V6_Detail_NoCol", x1 + proj, y, cz, 0.06, height, w, M_HAZARD))


# ---------------------------------------------------------------------------
# Lightweight Standalone Prop Mesh Builder (ONLY Mat_POI_S06_*)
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
                l[bkt.col_layer] = _eval_vc_linear(ux, uy, uz, nuy, "detail", 0.0, 5.5)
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

    def beam(self, p0, p1, w: float, h: float, mat_name: str, bucket: Optional[str] = None) -> None:
        bkt = bucket or f"{self.prefix}_Body"
        v0, v1 = Vector(p0), Vector(p1)
        d = v1 - v0
        L = d.length
        if L < 1e-4:
            return
        dn = d / L
        up_ref = Vector((0.0, 1.0, 0.0)) if abs(dn.y) < 0.92 else Vector((1.0, 0.0, 0.0))
        side = dn.cross(up_ref).normalized()
        up_n = side.cross(dn).normalized()
        mid = (v0 + v1) * 0.5
        bx = -u2b(side.x, side.y, side.z)
        by = u2b(dn.x, dn.y, dn.z)
        bz = u2b(up_n.x, up_n.y, up_n.z)
        rot4 = Matrix(((bx.x, by.x, bz.x, 0.0), (bx.y, by.y, bz.y, 0.0), (bx.z, by.z, bz.z, 0.0), (0.0, 0.0, 0.0, 1.0)))
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=Vector((w, L, h)), verts=bm.verts)
        bmesh.ops.transform(bm, matrix=Matrix.Translation(u2b(mid.x, mid.y, mid.z)) @ rot4, verts=bm.verts)
        self._merge(bkt, bm, mat_name)

    def finalize(self):
        return [o for o in (self.buckets[k].to_object() for k in sorted(self.buckets)) if o is not None]


# ---------------------------------------------------------------------------
# 10 Bespoke S06 Chemiepark Endgame POI Builders
# ---------------------------------------------------------------------------

def build_serum_labor() -> str:
    b = _make_builder("building_serum_labor.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_EPOXY_CYAN if rid in ("serum_lab", "serum_vault", "analytics_lab", "cleanroom_airlock")
            else (M_CTRL_FLOOR if rid == "server_room" else M_EPOXY_LIGHT)
        ),
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL_LIGHT, slab_thick=0.15)

    def ext_mat(fi, rid, rt):
        return M_CURTAIN

    def win_style(fi, x, z, dr, kind):
        if kind == "WIN_SHOP":
            return "storefront"
        return "ribbon_clinic"

    b.build_exterior_walls(
        ext_mat_fn=ext_mat,
        int_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL_LIGHT if rid in ("serum_lab", "serum_vault", "analytics_lab", "cleanroom_airlock") else M_CURTAIN_LIGHT,
        wt_ext=0.34,
        window_style_fn=win_style,
        frame_mat=M_FRAME_ANO,
        sill_mat=M_ALU_LIGHT,
        lintel_mat=M_FRAME_ANO,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_METAL_DARK,
        parapet_height=0.68,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL_LIGHT if rid in ("serum_lab", "serum_vault", "cleanroom_airlock") else M_BLAST_LIGHT,
        wt_int=0.16,
        door_trim_mat=M_FRAME_ANO,
        skirting_mat=M_ACC_BLUE,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_CURTAIN_DARK, parapet_h=0.62, skylights=3, glass_mat=M_GLASS_TINT)

    # High-tech BSL-3/4 vertical aluminum curtain-wall louver fins (West skips fz=1.5 to keep D_EXT (0,5,W) at z=1.0 clear!)
    for fz in (-8.5, -6.5, -4.5, -2.5, -0.5, 3.5, 5.5):
        b.add_box_unity("V6_Detail_NoCol", -14.24, 4.25, fz, 0.28, 7.6, 0.07, M_FRAME_ANO, bevel=0.01)
    for fx in (-12.0, -9.5, -7.0, -4.5, -2.0, 0.5, 3.0, 5.5):
        b.add_box_unity("V6_Detail_NoCol", fx, 4.25, -10.24, 0.07, 7.6, 0.28, M_FRAME_ANO, bevel=0.01)
    for fz in (-4.5, -2.5, -0.5, 1.5, 3.5, 5.5, 7.5):
        b.add_box_unity("V6_Detail_NoCol", 14.24, 6.25, fz, 0.28, 3.5, 0.07, M_FRAME_ANO, bevel=0.01)

    # Signature Cyan Cleanroom illuminated band along belt cornice & roof parapet!
    b.add_belt_cornice(4.20, M_METAL_ZINC, proj=0.12, height=0.22, floor_idx=0)
    b.add_box_unity("V6_Detail_NoCol", 14.22, 4.42, 2.0, 0.06, 0.14, 16.0, M_EMIT_CYAN)
    b.add_box_unity("V6_Detail_NoCol", -3.0, 4.42, -10.22, 22.0, 0.14, 0.06, M_EMIT_CYAN)
    b.add_box_unity("V6_Detail_NoCol", -14.22, 4.42, -2.0, 0.06, 0.14, 16.0, M_EMIT_CYAN)
    b.add_box_unity("V6_Detail_NoCol", 3.0, 8.76, 10.22, 22.0, 0.14, 0.06, M_EMIT_CYAN)

    # East DEKON main entrance canopy centered on 2-cell portal (13,2,E)+(13,3,E) -> x=+14.0, z=-4.0
    b.add_entrance_canopy(14.0, -4.0, width=7.2, depth=3.4, y_mount=3.45, face_dir="E", deck_mat=M_CURTAIN_DARK, trim_mat=M_EMIT_CYAN, steel_mat=M_STEEL_TRUSS, posts=True)
    b.add_box_unity("V6_Detail_NoCol", 15.6, 3.32, -4.0, 2.2, 0.05, 5.8, M_EMIT_COOL)
    # South DEKON side canopy covering door (10,0,S) -> x=+7.0, z=-10.0
    b.add_entrance_canopy(7.0, -10.0, width=3.4, depth=2.3, y_mount=3.20, face_dir="S", deck_mat=M_METAL_DARK, trim_mat=M_HAZARD, steel_mat=M_STEEL_TRUSS, posts=True)

    # Rooftop HEPA-Filter Cluster (4 huge filter housings + manifold ducts + 2 tall BSL exhaust stacks!)
    ry = 8.40 + 0.16
    for hx, hz in ((-7.5, -2.5), (-3.0, -2.5), (1.5, -2.5), (6.0, 3.5)):
        b.add_rooftop_hvac(hx, hz, ry, size=(3.1, 1.45, 2.0), body_mat=M_ALU_LIGHT, metal_mat=M_METAL_DARK, duct_dir="X")
    # Interconnecting stainless exhaust ducts across roof
    b.add_industrial_pipes([(-7.5, ry + 1.9, -2.5), (6.0, ry + 1.9, -2.5), (6.0, ry + 1.9, 3.5)], radius=0.34, mat_name=M_METAL_ZINC, flange_mat=M_METAL_DARK)
    b.add_chimney_stack(-9.5, 3.5, ry, height=5.8, radius=0.46, mat_name=M_ALU_LIGHT, cap_mat=M_METAL_DARK, bands_mat=M_ACC_RED)
    b.add_chimney_stack(9.2, 4.5, ry, height=6.6, radius=0.52, mat_name=M_ALU_LIGHT, cap_mat=M_METAL_DARK, bands_mat=M_ACC_YELLOW)
    # Roof biohazard warning beacon
    b.add_cyl_unity("V6_Detail_NoCol", 12.2, ry + 1.2, 8.2, 0.16, 0.34, M_EMIT_AMBER, segs=12)

    # Cleanroom interior linear LED light bars (floating frosted glass screen at x=-5.0 removed: blocked D_INT (3,2,E)!)
    for lx in (-10.0, -5.0, 0.0, 5.0):
        b.add_box_unity("V6_Detail_NoCol", lx, 4.04, 0.0, 3.2, 0.05, 0.22, M_EMIT_COOL)
        b.add_box_unity("V6_Detail_NoCol", lx, 8.24, 0.0, 3.2, 0.05, 0.22, M_EMIT_COOL)

    # SERUM-LABOR Sign (Slot 0) on East canopy, South, West & North facades + 3D bio/med cross
    _sign(b, 17.64, 4.02, -4.0, width=5.6, height=1.18, depth=0.14, face_dir="E", slot_idx=0, frame_mat=M_ACC_YELLOW)
    _sign(b, -3.0, 6.20, -10.36, width=5.8, height=1.22, depth=0.14, face_dir="S", slot_idx=0, frame_mat=M_ACC_YELLOW)
    _sign(b, -14.36, 6.20, -2.0, width=5.0, height=1.06, depth=0.14, face_dir="W", slot_idx=0, frame_mat=M_ACC_YELLOW)
    _sign(b, 3.0, 6.40, 10.36, width=5.8, height=1.22, depth=0.14, face_dir="N", slot_idx=0, frame_mat=M_ACC_YELLOW)
    b.add_red_cross_3d(14.34, 6.50, -5.2, size=1.15, depth=0.14, face_dir="E", mat_name=M_EMIT_RED, backing_mat=M_FRAME_WHITE)

    b.add_downspouts(M_METAL_ZINC)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S06_serum_labor.fbx"))


def build_reaktorhalle() -> str:
    b = _make_builder("building_reaktorhalle.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_GRATING if (fi == 1 and rid == "catwalk_gallery")
            else (M_EPOXY_DARK if rid in ("workshop_parts", "electrical_room", "switchgear_room") else M_EPOXY)
        ),
        slab_thick=0.14,
    )
    # Build ceilings (automatically omits F0 ceiling over F1's huge 8x6 STAIR_VOID cathedral!)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_ALU_DARK if fi == 0 else M_ALU,
        int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT if rid in ("safety_control", "switchgear_room") else M_ALU_SLATE,
        wt_ext=0.36,
        window_style_fn=lambda fi, x, z, dr, kind: "clerestory_gym" if fi == 1 else "industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_METAL_DARK,
        parapet_height=0.72,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT,
        wt_int=0.18,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_ACC_YELLOW,
    )
    b.build_roof("flat", M_ROOF_DARK, trim_mat=M_METAL_ZINC, gable_mat=M_ALU_DARK, parapet_h=0.64, skylights=0)

    # Sturdy yellow/dark steel catwalk safety railings around the entire 8x6 cathedral void!
    _add_void_railings_3d(b, 1, post_mat=M_STEEL_TRUSS, rail_mat=M_ACC_YELLOW, kick_mat=M_HAZARD, height=1.10)

    # Massive external H-beam structural steel truss buttress pilasters wrapping all 4 walls!
    # Skip South pilaster at px=-12.0 to keep South D_EXT (1,0,S) clear!
    for px in (-12.0, -8.0, -4.0, 0.0, 4.0, 8.0):
        if px != -12.0:
            b.add_box_unity("V6_Detail_NoCol", px, 4.75, -10.32, 0.42, 9.5, 0.46, M_STEEL_TRUSS, bevel=0.02)
            b.add_beam_between_unity("V6_Detail_NoCol", (px, 0.0, -10.95), (px, 3.2, -10.32), 0.18, 0.18, M_STEEL_TRUSS)
        b.add_box_unity("V6_Detail_NoCol", px, 4.75, 10.32, 0.42, 9.5, 0.46, M_STEEL_TRUSS, bevel=0.02)
        b.add_beam_between_unity("V6_Detail_NoCol", (px, 0.0, 10.95), (px, 3.2, 10.32), 0.18, 0.18, M_STEEL_TRUSS)
    # Omit West pilasters at pz=-2.0/+2.0 to keep 2-cell portal (0,4,W)+(0,5,W), roll-up tracks & window (0,6,W) clear
    for pz in (-6.0, 6.0):
        b.add_box_unity("V6_Detail_NoCol", -15.32, 4.75, pz, 0.46, 9.5, 0.42, M_STEEL_TRUSS, bevel=0.02)
    for pz in (-6.0, -2.0, 2.0, 6.0):
        b.add_box_unity("V6_Detail_NoCol", 15.32, 4.75, pz, 0.46, 9.5, 0.42, M_STEEL_TRUSS, bevel=0.02)

    # Horizontal hazard dado & cornice band
    _add_hazard_band(b, -15.0, 15.0, -10.0, 10.0, 0.55, height=0.34, proj=0.22)
    b.add_belt_cornice(4.40, M_METAL_DARK, proj=0.14, height=0.22, floor_idx=0)

    # Exposed interior Warren steel roof trusses spanning cathedral void (x=-9..+7, z=-6..+6), flush at y=8.80 with grounded H-columns
    # Column X coordinates [-6.0, -3.0, 0.0, 4.0] strictly clear F0 OPEN bays at x=-8.0 and x=+2.0!
    b.add_steel_truss_roof(-1.0, 0.0, span_x=16.0, span_z=12.0, y_eave=8.04, rise=0.76, count=4, mat_name=M_STEEL_TRUSS, axis="Z", chord_w=0.18, flat_top=True, y_top=8.80, post_positions=[-6.0, -3.0, 0.0, 4.0], support_posts_neg=True, support_posts_pos=True)
    b.add_bridge_crane(-2.0, 0.0, span=11.4, rail_len=15.6, y_rail=6.85, mat_yellow=M_ACC_YELLOW, mat_dark=M_STEEL_TRUSS, axis="X", hoist_pos=0.38)
    # Cathedral industrial high-bay light bars
    for lx in (-7.5, -2.0, 3.5):
        b.add_box_unity("V6_Detail_NoCol", lx, 8.58, 0.0, 0.28, 0.08, 10.0, M_EMIT_WARM)

    # Raised skylight ridge monitor over the reactor hall atrium
    b.add_box_unity("V6_Detail_NoCol", -2.0, 9.35, 0.0, 14.5, 0.85, 4.6, M_METAL_DARK, bevel=0.03)
    b.add_box_unity("V6_Glass_Col", -2.0, 9.35, -2.32, 14.1, 0.68, 0.05, M_GLASS)
    b.add_box_unity("V6_Glass_Col", -2.0, 9.35, 2.32, 14.1, 0.68, 0.05, M_GLASS)
    b.add_box_unity("V6_Roof_Flat_Col", -2.0, 9.86, 0.0, 15.0, 0.16, 5.1, M_ALU_SLATE, vc_mode="roof")

    # Monumental rooftop distillation pipe columns, condensers & twin 18.5m smokestacks!
    ry = 8.96
    for dx, dz, h, rad in ((-9.8, -5.8, 6.2, 0.92), (-6.8, -5.8, 7.6, 0.78), (9.8, -5.5, 5.4, 1.05)):
        b.add_cyl_unity("V6_Detail_NoCol", dx, ry + h * 0.5, dz, rad, h, M_ALU_LIGHT, segs=20, bevel=0.04)
        for ring_f in (0.25, 0.55, 0.85):
            b.add_cyl_unity("V6_Detail_NoCol", dx, ry + h * ring_f, dz, rad + 0.16, 0.18, M_METAL_DARK, segs=20)
        b.add_cyl_unity("V6_Detail_NoCol", dx, ry + h + 0.25, dz, rad * 0.95, 0.50, M_ALU, segs=20, radius_top=rad * 0.45)
    # Huge flanged overhead connecting pipe racks across roof & down West/North/East walls to pipeBridges!
    b.add_industrial_pipes([(-9.8, ry + 6.4, -5.8), (-6.8, ry + 6.4, -5.8), (9.8, ry + 5.6, -5.5)], radius=0.28, mat_name=M_METAL_ZINC, flange_mat=M_ACC_RED)
    b.add_industrial_pipes([(-15.5, 5.8, 0.0), (-13.0, 5.8, 0.0), (-13.0, ry + 2.2, 0.0), (-9.8, ry + 2.2, -5.8)], radius=0.32, mat_name=M_ALU_LIGHT, flange_mat=M_ACC_YELLOW)
    b.add_industrial_pipes([(-8.0, 5.8, 10.4), (-8.0, 5.8, 8.2), (-8.0, ry + 2.4, 8.2), (-6.8, ry + 2.4, -5.8)], radius=0.28, mat_name=M_ALU_LIGHT, flange_mat=M_ACC_BLUE)
    b.add_industrial_pipes([(15.5, 5.8, 0.0), (13.0, 5.8, 0.0), (13.0, ry + 2.6, 0.0), (9.8, ry + 2.6, -5.5)], radius=0.32, mat_name=M_ALU_LIGHT, flange_mat=M_ACC_RED)
    # Twin towering industrial smokestacks (reaching ~18.5m!)
    b.add_chimney_stack(11.0, 5.6, ry, height=9.4, radius=0.72, mat_name=M_STEEL_TRUSS, cap_mat=M_METAL_DARK, bands_mat=M_ACC_RED)
    b.add_chimney_stack(8.4, 6.4, ry, height=7.8, radius=0.58, mat_name=M_ALU_LIGHT, cap_mat=M_METAL_DARK, bands_mat=M_ACC_YELLOW)
    b.add_cyl_unity("V6_Detail_NoCol", 11.0, ry + 9.75, 5.6, 0.18, 0.32, M_EMIT_RED, segs=10)

    # Large glazed sectional roll-up door frames around West 2-cell portal (0,4,W)+(0,5,W) -> z=0.0 & North portal
    b.add_sectional_door(-15.22, 0.0, 0.0, width=3.8, height=3.55, face_dir="W", panel_mat=M_ALU_DARK, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.78, slats=7)
    b.add_sectional_door(-2.0, 0.0, 10.22, width=2.20, height=3.55, face_dir="N", panel_mat=M_ALU_DARK, frame_mat=M_ACC_YELLOW, glass_mat=M_GLASS, open_fraction=0.78, slats=7)

    # REAKTORHALLE Sign (Slot 2) on West front, South, East & North facades
    _sign(b, -15.42, 6.60, 0.0, width=6.4, height=1.32, depth=0.16, face_dir="W", slot_idx=2, frame_mat=M_METAL_DARK)
    _sign(b, -2.0, 6.60, -10.42, width=6.2, height=1.28, depth=0.16, face_dir="S", slot_idx=2, frame_mat=M_METAL_DARK)
    _sign(b, 15.42, 6.60, 2.0, width=5.4, height=1.14, depth=0.14, face_dir="E", slot_idx=2, frame_mat=M_METAL_DARK)
    _sign(b, 2.0, 6.60, 10.42, width=6.2, height=1.28, depth=0.16, face_dir="N", slot_idx=2, frame_mat=M_METAL_DARK)

    b.add_downspouts(M_METAL_ZINC)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S06_reaktorhalle.fbx"))


def build_leitstand() -> str:
    b = _make_builder("building_leitstand.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_CTRL_FLOOR if fi >= 1 else (M_DEPOT_DARK if rid in ("electrical_room", "guard_room") else M_CTRL_DARK)
        ),
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL, slab_thick=0.15)

    def win_style(fi, x, z, dr, kind):
        if fi == 2:
            return "panoramic_tower"
        if fi == 0:
            return "bunker_slit"
        return "industrial_grid"

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_BLAST_DARK if fi == 0 else (M_BLAST if fi == 1 else M_BLAST_SLATE),
        int_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL if fi == 2 else M_BLAST_LIGHT,
        wt_ext=0.38,
        window_style_fn=win_style,
        frame_mat=M_METAL_DARK,
        sill_mat=M_BLAST_DARK,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_METAL_DARK,
        parapet_height=0.58,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT,
        wt_int=0.18,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_ACC_BLUE,
    )
    b.build_roof("flat", M_ROOF_DARK, trim_mat=M_METAL_ZINC, gable_mat=M_BLAST_DARK, parapet_h=0.52, skylights=2, glass_mat=M_GLASS_TINT)

    # Heavy concrete floor belt ledges separating 3G blast shaft from panoramic F2 control deck!
    b.add_belt_cornice(4.00, M_BLAST_DARK, proj=0.16, height=0.28, floor_idx=0)
    b.add_belt_cornice(8.02, M_STEEL_TRUSS, proj=0.42, height=0.34, floor_idx=2)

    # Iconic outward-raked 360-degree sun-visor brow canopy & angled mullions around ALL F2 faces!
    fl2 = b.floor_by_idx[2]
    t2 = fl2["tiles"]
    for z in range(b.gd):
        for x in range(b.gw):
            if str(t2[z][x]) == "0":
                continue
            for dr, (dx, dz, _) in DIR_INFO.items():
                nx, nz = x + dx, z + dz
                outside = not (0 <= nx < b.gw and 0 <= nz < b.gd) or str(t2[nz][nx]) == "0"
                if not outside:
                    continue
                ex, ez = b.edge_center(x, z, dr)
                right, _, out_n = _face_dir_basis(dr)
                yaw = 0.0 if dr in ("N", "S") else 90.0
                # Outward-projecting steel angled observation visor hood at top of F2 windows
                vc = Vector((ex, 11.72, ez)) + out_n * 0.62
                b.add_box_unity("V6_Detail_NoCol", vc.x, vc.y, vc.z, b.cs + 0.08, 0.14, 1.05, M_METAL_DARK, rot_y_deg=yaw, bevel=0.015)
                # Angled structural cantilever strut bracket beneath F2 floor slab
                p_bot = Vector((ex, 7.20, ez)) + out_n * 0.18
                p_top = Vector((ex, 8.02, ez)) + out_n * 0.56
                b.add_beam_between_unity("V6_Detail_NoCol", (p_bot.x, p_bot.y, p_bot.z), (p_top.x, p_top.y, p_top.z), 0.12, 0.12, M_STEEL_TRUSS)
                # Sloped outward-raked exterior panoramic glass mullion rib
                p_m0 = Vector((ex, 8.20, ez)) + out_n * 0.24
                p_m1 = Vector((ex, 11.68, ez)) + out_n * 0.92
                b.add_beam_between_unity("V6_Detail_NoCol", (p_m0.x, p_m0.y, p_m0.z), (p_m1.x, p_m1.y, p_m1.z), 0.08, 0.10, M_FRAME_ANO)

    # Interior F2 cyan ambient perimeter ceiling strips overlooking the panoramic control room
    b.add_box_unity("V6_Detail_NoCol", 0.0, 11.82, -6.2, 12.0, 0.06, 0.18, M_EMIT_CYAN)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 11.82, 5.2, 10.0, 0.06, 0.18, M_EMIT_CYAN)
    b.add_box_unity("V6_Detail_NoCol", -7.2, 11.82, 0.5, 0.18, 0.06, 9.0, M_EMIT_CYAN)
    b.add_box_unity("V6_Detail_NoCol", 7.2, 11.82, 0.0, 0.18, 0.06, 11.0, M_EMIT_CYAN)
    _add_void_railings_3d(b, 1, post_mat=M_STEEL_TRUSS, rail_mat=M_ACC_BLUE, kick_mat=M_METAL_DARK, height=1.05)
    _add_void_railings_3d(b, 2, post_mat=M_STEEL_TRUSS, rail_mat=M_ACC_BLUE, kick_mat=M_METAL_DARK, height=1.05)

    # South blast-protected entrance canopy centered on 2-cell portal (3,0,S)+(4,0,S) -> x=-2.0, z=-8.0
    b.add_entrance_canopy(-2.0, -8.0, width=7.4, depth=2.8, y_mount=3.35, face_dir="S", deck_mat=M_BLAST_DARK, trim_mat=M_HAZARD, steel_mat=M_STEEL_TRUSS, posts=True)
    b.add_box_unity("V6_Detail_NoCol", -2.0, 3.22, -9.4, 5.6, 0.05, 1.8, M_EMIT_COOL)
    _add_hazard_band(b, -10.0, 10.0, -8.0, 8.0, 0.45, height=0.26, proj=0.22)

    # Rooftop lattice radar & communications tower (y=12.16..19.4m!)
    ry = 12.16
    tcx, tcz = 3.2, -1.5
    for sx in (-1.0, 1.0):
        for sz in (-1.0, 1.0):
            p0 = (tcx + sx * 1.15, ry, tcz + sz * 1.15)
            p1 = (tcx + sx * 0.42, ry + 6.4, tcz + sz * 0.42)
            b.add_beam_between_unity("V6_Detail_NoCol", p0, p1, 0.10, 0.10, M_STEEL_TRUSS)
    for tier_h in (1.6, 3.2, 4.8, 6.2):
        r_t = 1.15 + (0.42 - 1.15) * (tier_h / 6.4)
        b.add_box_unity("V6_Detail_NoCol", tcx, ry + tier_h, tcz, r_t * 2.0 + 0.1, 0.09, r_t * 2.0 + 0.1, M_METAL_DARK)
    # Rotating-style radar bar + microwave dishes + blinking aviation beacons
    b.add_cyl_unity("V6_Detail_NoCol", tcx, ry + 6.95, tcz, 0.12, 1.2, M_METAL_ZINC, segs=12)
    b.add_box_unity("V6_Detail_NoCol", tcx, ry + 7.55, tcz, 2.8, 0.24, 0.34, M_FRAME_WHITE, bevel=0.02)
    b.add_cyl_unity("V6_Detail_NoCol", tcx - 0.85, ry + 4.4, tcz - 0.85, 0.55, 0.16, M_FRAME_WHITE, segs=16, rot_x_deg=90.0, rot_y_deg=-35.0)
    b.add_cyl_unity("V6_Detail_NoCol", tcx, ry + 7.95, tcz, 0.15, 0.28, M_EMIT_AMBER, segs=10)
    b.add_rooftop_hvac(-4.2, 1.5, ry, size=(3.2, 1.25, 2.0), body_mat=M_ALU, metal_mat=M_METAL_DARK)
    b.add_rooftop_hvac(-4.2, -3.2, ry, size=(2.6, 1.10, 1.8), body_mat=M_ALU_SLATE, metal_mat=M_METAL_DARK)

    # LEITSTAND Sign (Slot 3) on South canopy fascia, West & North walls
    _sign(b, -2.0, 3.86, -11.02, width=5.6, height=1.18, depth=0.14, face_dir="S", slot_idx=3, frame_mat=M_ACC_BLUE)
    _sign(b, -10.42, 6.20, 0.5, width=5.2, height=1.08, depth=0.14, face_dir="W", slot_idx=3, frame_mat=M_ACC_BLUE)
    _sign(b, 0.0, 6.20, 8.42, width=5.2, height=1.08, depth=0.14, face_dir="N", slot_idx=3, frame_mat=M_ACC_BLUE)

    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S06_leitstand.fbx"))


def build_werksfeuerwehr() -> str:
    b = _make_builder("building_werksfeuerwehr.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: (
            M_DEPOT_RED if (fi == 0 and rid == "fire_truck_bay")
            else (M_EPOXY_CYAN if rid == "decon_airlock" else (M_DEPOT_FLOOR if fi == 0 else M_CTRL_FLOOR))
        ),
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL if fi == 1 else M_BLAST_LIGHT, slab_thick=0.15)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CLINKER if fi == 0 else M_ALU,
        int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT,
        wt_ext=0.36,
        window_style_fn=lambda fi, x, z, dr, kind: "industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_PLINTH,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_METAL_DARK,
        parapet_height=0.66,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(
        int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT,
        wt_int=0.18,
        door_trim_mat=M_METAL_DARK,
        skirting_mat=M_ACC_RED,
    )
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_DARK, gable_mat=M_CLINKER_DARK, parapet_h=0.58, skylights=3, glass_mat=M_GLASS)

    # 4 HIGH SIGNAL-RED SECTIONAL FIRE-TRUCK DOORS evenly spaced on West wall (x=-13.22)!
    # z=-6.0 (D_EXT open), z=-2.0 (closed blind), z=+2.0 (D_EXT open), z=+6.0 (closed blind). WINs removed in JSON!
    bay_specs = [
        (-6.0, 0.78),
        (-2.0, 0.0),
        (2.0, 0.78),
        (6.0, 0.0),
    ]
    for bz, open_f in bay_specs:
        b.add_sectional_door(
            -13.22, 0.0, bz, width=3.15, height=3.85, face_dir="W",
            panel_mat=M_ACC_RED, frame_mat=M_METAL_DARK,
            glass_mat=M_GLASS if open_f > 0.0 else None,
            open_fraction=open_f, slats=7,
            double_sided=(open_f == 0.0), wall_thick=0.36,
        )
        # Red flashing bay alarm beacon above each bay door!
        b.add_cyl_unity("V6_Detail_NoCol", -13.42, 4.10, bz - 1.55, 0.09, 0.20, M_EMIT_RED, segs=10)
        # Crash bollards flanking each bay jamb
        for sz in (-1.75, 1.75):
            b.add_cyl_unity("V6_Detail_NoCol", -13.70, 0.45, bz + sz, 0.10, 0.90, M_HAZARD, segs=10)

    # Bright signal-red cornice fascia stripe above truck bays + wrap-around parapet red trim & belt cornice
    b.add_box_unity("V6_Detail_NoCol", -13.24, 4.38, 0.0, 0.10, 0.34, 18.0, M_ACC_RED)
    b.add_box_unity("V6_Detail_NoCol", -3.0, 8.62, 9.24, 20.0, 0.34, 0.10, M_ACC_RED)
    b.add_box_unity("V6_Detail_NoCol", 0.0, 8.62, -9.24, 20.0, 0.34, 0.10, M_ACC_RED)
    b.add_belt_cornice(4.20, M_METAL_DARK, proj=0.10, height=0.18, floor_idx=0)

    # Iconic 16m HOSE TOWER (Schlauchturm) rising flush from NE roof deck (y=8.40..16.0m)
    # so F0/F1 stairwell & East door (12, 6, E) remain 100% unobstructed!
    tx, tz = 10.4, 6.4
    b.add_box_unity("V6_HeroSolid_Col", tx, 12.20, tz, 4.2, 7.60, 4.2, M_CLINKER, bevel=0.04, vc_mode="ext_wall", base_y=8.40, top_y=16.0)
    # Dark steel corner pilasters + hose-drying louver slits on all 4 sides
    for sx in (-2.06, 2.06):
        for sz in (-2.06, 2.06):
            b.add_box_unity("V6_Detail_NoCol", tx + sx, 12.20, tz + sz, 0.24, 7.60, 0.24, M_METAL_DARK)
    for dr in ("N", "S", "E", "W"):
        _, _, out_n = _face_dir_basis(dr)
        yaw = 0.0 if dr in ("N", "S") else 90.0
        for row_y in (10.5, 13.0):
            sp = Vector((tx, row_y, tz)) + out_n * 2.12
            b.add_box_unity("V6_Detail_NoCol", sp.x, sp.y, sp.z, 1.35, 1.95, 0.10, M_METAL_DARK, rot_y_deg=yaw)
            gp = Vector((tx, row_y, tz)) + out_n * 2.18
            b.add_box_unity("V6_Glass_Col", gp.x, gp.y, gp.z, 1.15, 1.75, 0.04, M_GLASS_FROST, rot_y_deg=yaw)
        # Red fascia ring near top
        rp = Vector((tx, 15.1, tz)) + out_n * 2.14
        b.add_box_unity("V6_Detail_NoCol", rp.x, rp.y, rp.z, 4.34, 0.56, 0.12, M_ACC_RED, rot_y_deg=yaw)
    # Sloped pyramidal metal cap strictly in V6_Roof_Spire_Col!
    b.add_cyl_unity("V6_Roof_Spire_Col", tx, 16.85, tz, 3.35, 1.75, M_METAL_DARK, segs=4, rot_y_deg=45.0, radius_top=0.14, vc_mode="roof")
    b.add_cyl_unity("V6_Detail_NoCol", tx, 18.2, tz, 0.06, 1.8, M_METAL_ZINC, segs=8)
    b.add_cyl_unity("V6_Detail_NoCol", tx, 19.15, tz, 0.14, 0.28, M_EMIT_RED, segs=10)

    # Interior overhead diesel exhaust hose rails inside fire truck bay
    for bz in (-6.0, -2.0, 2.0, 6.0):
        b.add_box_unity("V6_Detail_NoCol", -7.0, 3.72, bz, 10.6, 0.09, 0.12, M_METAL_ZINC)

    # South DEKON entrance canopy covering door (8,0,S) -> x=+4.0, z=-9.0
    b.add_entrance_canopy(4.0, -9.0, width=4.8, depth=2.6, y_mount=3.35, face_dir="S", deck_mat=M_ACC_RED, trim_mat=M_HAZARD, steel_mat=M_METAL_DARK, posts=True)

    # WERKSFEUERWEHR Sign (Slot 1) across West truck bay fascia, South DEKON, North wall & East hose tower
    _sign(b, -13.42, 6.35, 0.0, width=7.2, height=1.38, depth=0.16, face_dir="W", slot_idx=1, frame_mat=M_METAL_DARK)
    _sign(b, 4.0, 3.92, -11.74, width=4.6, height=0.98, depth=0.12, face_dir="S", slot_idx=1, frame_mat=M_METAL_DARK)
    _sign(b, -2.0, 6.35, 9.36, width=6.4, height=1.24, depth=0.14, face_dir="N", slot_idx=1, frame_mat=M_METAL_DARK)
    _sign(b, 12.64, 15.10, 6.4, width=3.8, height=0.80, depth=0.12, face_dir="E", slot_idx=1, frame_mat=M_METAL_DARK)

    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S06_werksfeuerwehr.fbx"))


def build_gefahrstoff_lager() -> str:
    b = _make_builder("building_gefahrstoff_lager.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_EPOXY_SLATE if rid == "loading_dock" else M_EPOXY, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_BLAST,
        int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT,
        wt_ext=0.38,
        window_style="bunker_slit",
        frame_mat=M_METAL_DARK,
        sill_mat=M_BLAST_DARK,
        lintel_mat=M_HAZARD,
        glass_mat=M_GLASS_FROST,
        wood_board_mat=M_METAL_DARK,
        parapet_height=0.68,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT, wt_int=0.20, door_trim_mat=M_METAL_DARK, skirting_mat=M_HAZARD)
    b.build_roof("flat", M_ROOF_DARK, trim_mat=M_METAL_DARK, gable_mat=M_BLAST_DARK, parapet_h=0.60, skylights=3, glass_mat=M_GLASS_FROST)

    # Bold yellow-black hazard containment dado & cornice stripes
    _add_hazard_band(b, -12.0, 12.0, -7.0, 7.0, 0.55, height=0.40, proj=0.22)
    _add_hazard_band(b, -12.0, 12.0, -7.0, 7.0, 5.55, height=0.34, proj=0.22)

    # Yellow-black explosion-proof sectional Ex-Schutz gates (North centered on 2-cell portal (5,6,N)+(6,6,N) -> x=0.0, NW ramp, East dispatch!)
    b.add_sectional_door(0.0, 0.0, 7.22, width=3.8, height=3.85, face_dir="N", panel_mat=M_HAZARD, frame_mat=M_METAL_DARK, open_fraction=0.76, slats=7)
    b.add_sectional_door(-6.22, 0.0, 4.0, width=2.8, height=3.40, face_dir="W", panel_mat=M_HAZARD, frame_mat=M_METAL_DARK, open_fraction=0.76, slats=6)
    b.add_sectional_door(12.22, 0.0, -4.0, width=3.2, height=3.60, face_dir="E", panel_mat=M_HAZARD, frame_mat=M_METAL_DARK, open_fraction=0.76, slats=7)

    # Interior wall-to-wall Warren steel roof trusses split cleanly around NW cutout (x=-12..-6 has z=[-7..+3]; x=-6..+12 has z=[-7..+7])
    b.add_steel_truss_roof(-9.0, -2.0, span_x=6.0, span_z=10.0, y_eave=5.04, rise=0.60, count=2, mat_name=M_STEEL_TRUSS, axis="Z", chord_w=0.14, flat_top=True, y_top=5.64, post_positions=[-10.5, -7.5])
    b.add_steel_truss_roof(3.0, 0.0, span_x=18.0, span_z=14.0, y_eave=5.04, rise=0.60, count=4, mat_name=M_STEEL_TRUSS, axis="Z", chord_w=0.14, flat_top=True, y_top=5.64)
    # 6 rooftop chemical turbine exhaust ventilators!
    ry = 5.96
    for vx in (-6.5, -1.0, 4.5, 9.0):
        b.add_cyl_unity("V6_Detail_NoCol", vx, ry + 0.55, -2.5, 0.62, 1.10, M_ALU_LIGHT, segs=16)
        b.add_cyl_unity("V6_Detail_NoCol", vx, ry + 1.18, -2.5, 0.85, 0.22, M_METAL_DARK, segs=16, radius_top=0.35)
    for vx in (2.5, 7.5):
        b.add_cyl_unity("V6_Detail_NoCol", vx, ry + 0.55, 3.2, 0.62, 1.10, M_ALU_LIGHT, segs=16)
        b.add_cyl_unity("V6_Detail_NoCol", vx, ry + 1.18, 3.2, 0.85, 0.22, M_METAL_DARK, segs=16, radius_top=0.35)
    b.add_cyl_unity("V6_Detail_NoCol", -1.0, ry + 1.2, 6.2, 0.14, 0.28, M_EMIT_AMBER, segs=10)

    # GEFAHRSTOFF Sign (Slot 4) on North, South & West!
    _sign(b, 3.0, 4.82, 7.42, width=5.6, height=1.18, depth=0.14, face_dir="N", slot_idx=4, frame_mat=M_METAL_DARK)
    _sign(b, 0.0, 4.45, -7.42, width=5.6, height=1.18, depth=0.14, face_dir="S", slot_idx=4, frame_mat=M_METAL_DARK)
    _sign(b, -12.42, 4.45, -2.0, width=4.4, height=0.94, depth=0.12, face_dir="W", slot_idx=4, frame_mat=M_METAL_DARK)

    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S06_gefahrstoff_lager.fbx"))


def build_tank_pumpstation() -> str:
    b = _make_builder("building_tank_pumpstation.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_GRATING if rid == "switchgear_room" else M_EPOXY_DARK,
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_ALU_SLATE, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_ALU if rid == "tank_pump_bay" else M_BLAST,
        int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT,
        wt_ext=0.34,
        window_style="industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS,
        wood_board_mat=M_METAL_DARK,
        parapet_height=0.58,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT, wt_int=0.18, door_trim_mat=M_METAL_DARK, skirting_mat=M_ACC_YELLOW)
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_ALU_DARK, parapet_h=0.52, skylights=2, glass_mat=M_GLASS)

    _add_hazard_band(b, -9.0, 9.0, -6.0, 6.0, 0.42, height=0.28, proj=0.20)
    # Thick wall-penetrating flanged industrial pipe batteries bursting North toward 8-tank SW farm!
    for i, (px, col) in enumerate([(-6.2, M_ACC_RED), (-4.7, M_ACC_YELLOW), (-3.2, M_ACC_BLUE), (-1.7, M_ACC_GREEN), (-0.2, M_METAL_ZINC)]):
        b.add_industrial_pipes([(px, 2.25, 4.4), (px, 2.25, 7.6), (px, 0.45, 7.6), (px, 0.45, 9.2)], radius=0.24, mat_name=M_ALU_LIGHT, flange_mat=col)
    # Pipe support portal rack outside North wall
    b.add_box_unity("V6_Detail_NoCol", -3.2, 2.00, 7.6, 7.6, 0.22, 0.28, M_STEEL_TRUSS)
    for sx in (-6.9, 0.5):
        b.add_box_unity("V6_Detail_NoCol", sx, 1.0, 7.6, 0.22, 2.0, 0.22, M_STEEL_TRUSS)
    # West manifold header pipes
    for pz in (-3.6, -2.2):
        b.add_industrial_pipes([(-8.4, 2.6, pz), (-10.6, 2.6, pz), (-10.6, 0.4, pz)], radius=0.20, mat_name=M_ALU_LIGHT, flange_mat=M_ACC_YELLOW)

    # Interior yellow monorail crane beam + rooftop pressure expansion tanks & vents
    b.add_bridge_crane(-3.0, 0.0, span=9.6, rail_len=10.6, y_rail=3.85, mat_yellow=M_ACC_YELLOW, mat_dark=M_STEEL_TRUSS, axis="X", hoist_pos=0.55)
    b.add_cyl_unity("V6_Detail_NoCol", -3.0, 6.15, 0.0, 0.95, 4.2, M_ALU_LIGHT, segs=18, rot_z_deg=90.0)
    b.add_chimney_stack(5.6, -1.5, 5.36, height=4.4, radius=0.38, mat_name=M_STEEL_TRUSS, cap_mat=M_METAL_DARK, bands_mat=M_ACC_YELLOW)

    # South entrance canopy covering (2,0,S) -> x=-4.0, z=-6.0
    b.add_entrance_canopy(-4.0, -6.0, width=4.6, depth=2.0, y_mount=3.35, face_dir="S", deck_mat=M_METAL_DARK, trim_mat=M_HAZARD, steel_mat=M_STEEL_TRUSS, posts=False)
    _sign(b, -3.5, 4.18, -6.34, width=4.4, height=0.92, depth=0.12, face_dir="S", slot_idx=4, frame_mat=M_METAL_DARK)

    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S06_tank_pumpstation.fbx"))


def build_werkstor_sued() -> str:
    b = _make_builder("building_werkstor_sued.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(
        floor_mat_fn=lambda fi, rid, rt: M_CTRL_FLOOR if rid == "guard_room" else M_DEPOT_FLOOR,
        slab_thick=0.14,
    )
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL_LIGHT, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CURTAIN if rid == "gatehouse_security" else M_CURTAIN_LIGHT,
        int_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL_LIGHT,
        wt_ext=0.32,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if dr == "S" else "ribbon_clinic",
        frame_mat=M_FRAME_ANO,
        sill_mat=M_ALU_LIGHT,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_METAL_DARK,
        parapet_height=0.56,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL_LIGHT, wt_int=0.16, door_trim_mat=M_FRAME_ANO, skirting_mat=M_ACC_RED)
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_CURTAIN_DARK, parapet_h=0.48, skylights=2, glass_mat=M_GLASS_TINT)

    # Signature FAR-CANTILEVERING steel driveway canopy projecting 4.6m South!
    b.add_entrance_canopy(0.0, -6.0, width=19.6, depth=4.6, y_mount=3.85, face_dir="S", deck_mat=M_CURTAIN_DARK, trim_mat=M_ACC_RED, steel_mat=M_STEEL_TRUSS, posts=True)
    # Recessed LED illumination strips under main entry canopy
    for lx in (-6.5, 0.0, 6.5):
        b.add_box_unity("V6_Detail_NoCol", lx, 3.70, -8.3, 4.4, 0.05, 0.36, M_EMIT_COOL)
    # Mid H-columns + HazardStripeTrim crash collars (strictly clear of South D_EXT (2,0,S) at x=-4.0 & turnstiles at x=0.4..2.2!)
    for px in (-9.4, -6.2, -1.0, 4.0, 9.4):
        b.add_box_unity("V6_Detail_NoCol", px, 1.92, -10.32, 0.28, 3.84, 0.28, M_STEEL_TRUSS, bevel=0.015)
        b.add_box_unity("V6_Detail_NoCol", px, 0.55, -10.32, 0.38, 1.10, 0.38, M_HAZARD, bevel=0.015)

    # Security turnstile lanes (Drehkreuze) flanking the South apron clearly away from D_EXT (x=-4.0)!
    for tx in (0.4, 2.2):
        b.add_box_unity("V6_Detail_NoCol", tx, 0.55, -7.8, 0.16, 1.10, 1.4, M_ALU_LIGHT, bevel=0.015)
        b.add_cyl_unity("V6_Detail_NoCol", tx, 1.18, -7.8, 0.06, 0.16, M_EMIT_CYAN, segs=8)
    b.add_box_unity("V6_Detail_NoCol", 1.3, 1.05, -7.8, 1.65, 0.06, 0.06, M_ACC_RED)

    # Amber gate warning beacons on canopy corners & roof comms whip
    b.add_cyl_unity("V6_Detail_NoCol", -9.4, 4.18, -10.6, 0.14, 0.28, M_EMIT_AMBER, segs=10)
    b.add_cyl_unity("V6_Detail_NoCol", 9.4, 4.18, -10.6, 0.14, 0.28, M_EMIT_AMBER, segs=10)
    b.add_rooftop_hvac(-2.5, 1.2, 4.56, size=(2.6, 1.0, 1.6), body_mat=M_ALU_LIGHT, metal_mat=M_METAL_DARK)

    # WERKSTOR SUED Sign (Slot 7) centered prominently on South canopy fascia + East & West
    _sign(b, 0.0, 4.42, -10.88, width=6.8, height=1.32, depth=0.16, face_dir="S", slot_idx=7, frame_mat=M_METAL_DARK)
    _sign(b, -9.34, 3.65, 0.0, width=4.4, height=0.92, depth=0.12, face_dir="W", slot_idx=7, frame_mat=M_METAL_DARK)
    _sign(b, 9.34, 3.65, 1.0, width=4.4, height=0.92, depth=0.12, face_dir="E", slot_idx=7, frame_mat=M_METAL_DARK)

    b.add_downspouts(M_METAL_ZINC)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S06_werkstor_sued.fbx"))


def build_kuehlwerk_no() -> str:
    b = _make_builder("building_kuehlwerk_no.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_GRATING if rid == "cooling_plant" else M_EPOXY_DARK, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_ALU_SLATE, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_ALU,
        int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT,
        wt_ext=0.36,
        window_style="industrial_grid",
        frame_mat=M_METAL_DARK,
        sill_mat=M_METAL_ZINC,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS_FROST,
        wood_board_mat=M_METAL_DARK,
        parapet_height=0.66,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT, wt_int=0.18, door_trim_mat=M_METAL_DARK, skirting_mat=M_ACC_YELLOW)
    b.build_roof("flat", M_ROOF_DARK, trim_mat=M_METAL_DARK, gable_mat=M_ALU_SLATE, parapet_h=0.58, skylights=0)

    # Wide industrial louver air-intake banks on West, North & East walls (East shifted south to z=-1.5 clear of D_EXT (7,4,E) at z=3.0!)
    _add_louver_bank(b, -8.12, 3.60, -2.5, width=4.4, height=2.6, face_dir="W", slats=8)
    _add_louver_bank(b, -8.12, 3.60, 2.8, width=4.2, height=2.6, face_dir="W", slats=8)
    _add_louver_bank(b, 2.5, 3.60, 6.12, width=6.2, height=2.6, face_dir="N", slats=8)
    _add_louver_bank(b, 8.12, 3.60, -1.5, width=4.2, height=2.6, face_dir="E", slats=8)

    # 3 MASSIVE ROOFTOP COOLING-TOWER FAN STACKS + connecting catwalk grating deck!
    ry = 6.16
    for fx in (-4.8, 0.0, 4.8):
        fz = 1.4 if fx >= 0.0 else 0.0
        # Flared circular Venturi cooling shroud
        b.add_cyl_unity("V6_Detail_NoCol", fx, ry + 1.35, fz, 2.05, 2.70, M_ALU_LIGHT, segs=24, radius_top=1.78, bevel=0.05)
        b.add_cyl_unity("V6_Detail_NoCol", fx, ry + 2.65, fz, 1.92, 0.24, M_METAL_DARK, segs=24)
        # Inner dark intake throat + central fan hub + 5 angled fan blades
        b.add_cyl_unity("V6_Detail_NoCol", fx, ry + 2.15, fz, 1.58, 0.14, M_METAL_DARK, segs=20)
        b.add_cyl_unity("V6_Detail_NoCol", fx, ry + 2.38, fz, 0.36, 0.38, M_ACC_YELLOW, segs=14)
        for bi in range(5):
            ang = bi * 72.0
            rad_a = math.radians(ang)
            bx = fx + math.cos(rad_a) * 0.85
            bz = fz + math.sin(rad_a) * 0.85
            b.add_box_unity("V6_Detail_NoCol", bx, ry + 2.40, bz, 1.32, 0.05, 0.24, M_ALU_DARK, rot_y_deg=-ang, rot_x_deg=18.0)
    # Grating maintenance bridge spanning across the 3 stacks
    b.add_box_unity("V6_Detail_NoCol", 0.0, ry + 2.76, -1.85, 13.0, 0.10, 1.15, M_GRATING)
    b.add_box_unity("V6_Detail_NoCol", 0.0, ry + 3.82, -2.38, 13.0, 0.06, 0.06, M_ACC_YELLOW)
    b.add_box_unity("V6_Detail_NoCol", 0.0, ry + 3.82, -1.32, 13.0, 0.06, 0.06, M_ACC_YELLOW)
    for px in (-6.0, -3.0, 0.0, 3.0, 6.0):
        b.add_box_unity("V6_Detail_NoCol", px, ry + 3.28, -2.38, 0.06, 1.08, 0.06, M_STEEL_TRUSS)
        b.add_box_unity("V6_Detail_NoCol", px, ry + 3.28, -1.32, 0.06, 1.08, 0.06, M_STEEL_TRUSS)

    # KUEHLWERK Sign (Slot 5) on South, West & North facades + hazard stripe base trim
    _add_hazard_band(b, -8.0, 8.0, -6.0, 6.0, 0.45, height=0.28, proj=0.20)
    _sign(b, -2.0, 4.90, -6.36, width=4.6, height=0.96, depth=0.12, face_dir="S", slot_idx=5, frame_mat=M_METAL_DARK)
    _sign(b, -8.36, 5.25, 0.0, width=4.6, height=0.96, depth=0.12, face_dir="W", slot_idx=5, frame_mat=M_METAL_DARK)
    _sign(b, -3.6, 5.25, 6.36, width=4.6, height=0.96, depth=0.12, face_dir="N", slot_idx=5, frame_mat=M_METAL_DARK)

    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S06_kuehlwerk_no.fbx"))


def build_b54_rastposten() -> str:
    b = _make_builder("building_b54_rastposten.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_DEPOT_FLOOR, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT, slab_thick=0.16)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_BLAST_DARK if rid == "armory" else M_BLAST,
        int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT,
        wt_ext=0.38,
        window_style="bunker_slit",
        frame_mat=M_METAL_DARK,
        sill_mat=M_BLAST_DARK,
        lintel_mat=M_HAZARD,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_METAL_DARK,
        parapet_height=0.64,
        parapet_cap_mat=M_METAL_DARK,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_BLAST_LIGHT, wt_int=0.18, door_trim_mat=M_METAL_DARK, skirting_mat=M_HAZARD)
    b.build_roof("flat", M_ROOF_DARK, trim_mat=M_METAL_DARK, gable_mat=M_BLAST_DARK, parapet_h=0.58)

    _add_hazard_band(b, -8.0, 8.0, -6.0, 6.0, 0.45, height=0.32, proj=0.22)
    # Fortified toll/inspection steel canopy projecting 3.8m West into B54 Abfahrtshof
    b.add_entrance_canopy(-8.0, 2.0, width=10.6, depth=3.8, y_mount=3.60, face_dir="W", deck_mat=M_METAL_DARK, trim_mat=M_HAZARD, steel_mat=M_STEEL_TRUSS, posts=True)
    b.add_box_unity("V6_Detail_NoCol", -9.9, 3.46, 2.0, 2.2, 0.05, 8.2, M_EMIT_WARM)
    for pz in (-3.0, 7.0):
        b.add_box_unity("V6_Detail_NoCol", -11.55, 0.55, pz, 0.36, 1.10, 0.36, M_HAZARD)
        b.add_cyl_unity("V6_Detail_NoCol", -11.55, 3.92, pz, 0.13, 0.24, M_EMIT_AMBER, segs=10)

    # Armored tinted-glass observation booth (Panzerglas-Kanzel) overlooking B54 East!
    b.add_box_unity("V6_HeroSolid_Col", 8.65, 0.58, -2.5, 1.35, 1.16, 3.4, M_BLAST_DARK, bevel=0.04)
    b.add_box_unity("V6_Glass_Col", 9.28, 1.92, -2.5, 0.05, 1.45, 3.1, M_GLASS_TINT)
    b.add_box_unity("V6_Glass_Col", 8.65, 1.92, -4.15, 1.18, 1.45, 0.05, M_GLASS_TINT)
    b.add_box_unity("V6_Glass_Col", 8.65, 1.92, -0.85, 1.18, 1.45, 0.05, M_GLASS_TINT)
    b.add_box_unity("V6_Detail_NoCol", 8.65, 2.74, -2.5, 1.56, 0.18, 3.65, M_METAL_DARK, bevel=0.02)

    # Roof radio comms mast & aviation strobe
    b.add_cyl_unity("V6_Detail_NoCol", 4.5, 6.50, 2.8, 0.07, 4.2, M_METAL_ZINC, segs=8)
    b.add_box_unity("V6_Detail_NoCol", 4.5, 8.20, 2.8, 1.6, 0.06, 0.06, M_METAL_DARK)
    b.add_cyl_unity("V6_Detail_NoCol", 4.5, 8.65, 2.8, 0.12, 0.24, M_EMIT_AMBER, segs=10)

    _sign(b, -12.04, 4.18, 2.0, width=4.6, height=0.96, depth=0.14, face_dir="W", slot_idx=7, frame_mat=M_METAL_DARK)
    _sign(b, 0.0, 3.65, -6.38, width=4.2, height=0.88, depth=0.12, face_dir="S", slot_idx=7, frame_mat=M_METAL_DARK)

    b.add_downspouts(M_METAL_DARK)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S06_b54_rastposten.fbx"))


def build_lkw_waage() -> str:
    b = _make_builder("building_lkw_waage.json")
    b.build_plinth(M_PLINTH, bottom_y=-1.65, top_y=-0.06, outset=0.05)
    b.build_floors(floor_mat_fn=lambda fi, rid, rt: M_CTRL_FLOOR if rid == "weighbridge_office" else M_DEPOT_FLOOR, slab_thick=0.14)
    b.build_ceilings(ceil_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL_LIGHT, slab_thick=0.14)

    b.build_exterior_walls(
        ext_mat_fn=lambda fi, rid, rt: M_CURTAIN_LIGHT if rid == "weighbridge_office" else M_ALU_LIGHT,
        int_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL_LIGHT,
        wt_ext=0.32,
        window_style_fn=lambda fi, x, z, dr, kind: "storefront" if kind == "WIN_SHOP" else "ribbon_clinic",
        frame_mat=M_FRAME_ANO,
        sill_mat=M_ALU,
        lintel_mat=M_METAL_DARK,
        glass_mat=M_GLASS_TINT,
        wood_board_mat=M_METAL_DARK,
        parapet_height=0.52,
        parapet_cap_mat=M_METAL_ZINC,
    )
    b.build_interior_walls(int_mat_fn=lambda fi, rid, rt: M_CLEAN_CEIL_LIGHT, wt_int=0.16, door_trim_mat=M_FRAME_ANO, skirting_mat=M_ACC_YELLOW)
    b.build_roof("flat", M_ROOF, trim_mat=M_METAL_ZINC, gable_mat=M_ALU_SLATE, parapet_h=0.48, skylights=2, glass_mat=M_GLASS)

    # Elevated protruding weighbridge operator bay window (Erkerfenster) on East front (x=+8.0, z=+3.0)
    b.add_box_unity("V6_Detail_NoCol", 8.55, 0.72, 3.6, 1.15, 0.88, 3.2, M_CURTAIN_DARK, bevel=0.03)
    b.add_box_unity("V6_Glass_Col", 9.10, 1.98, 3.6, 0.04, 1.55, 2.95, M_GLASS_TINT)
    b.add_box_unity("V6_Glass_Col", 8.55, 1.98, 2.05, 1.05, 1.55, 0.04, M_GLASS_TINT)
    b.add_box_unity("V6_Glass_Col", 8.55, 1.98, 5.15, 1.05, 1.55, 0.04, M_GLASS_TINT)
    b.add_box_unity("V6_Detail_NoCol", 8.55, 2.86, 3.6, 1.38, 0.16, 3.5, M_METAL_DARK, bevel=0.02)

    # Adjacent covered drive-on truck weighbridge lane (überdachte Brückenwaage) East of building!
    wx0, wx1, wz0, wz1 = 9.4, 14.4, -5.6, 5.6
    wcx, wcz = 0.5 * (wx0 + wx1), 0.5 * (wz0 + wz1)
    # Flush steel weighbridge scale deck + bright yellow guide curbs (west curb notched cleanly at East door D_EXT (7,3,E) z=[0.1..1.9]!)
    b.add_box_unity("V6_Detail_NoCol", wcx, 0.04, wcz, wx1 - wx0 - 0.6, 0.08, wz1 - wz0, M_GRATING)
    b.add_box_unity("V6_Detail_NoCol", wx0 + 0.14, 0.14, -2.80, 0.24, 0.22, 5.80, M_HAZARD, bevel=0.015)
    b.add_box_unity("V6_Detail_NoCol", wx0 + 0.14, 0.14, 3.80, 0.24, 0.22, 3.80, M_HAZARD, bevel=0.015)
    b.add_box_unity("V6_Detail_NoCol", wx1 - 0.14, 0.14, wcz, 0.24, 0.22, wz1 - wz0 + 0.2, M_HAZARD, bevel=0.015)
    # High open steel drive-through canopy over the weighbridge lane (y=4.85m)
    b.add_box_unity("V6_Detail_NoCol", wcx - 0.6, 4.92, wcz, (wx1 - wx0) + 1.6, 0.26, (wz1 - wz0) + 1.6, M_ALU_DARK, bevel=0.025)
    b.add_box_unity("V6_Detail_NoCol", wcx - 0.6, 4.74, wcz, 0.40, 0.05, wz1 - wz0, M_EMIT_COOL)
    for px in (wx0 - 0.1, wx1 + 0.1):
        for pz in (wz0 - 0.2, wz1 + 0.2):
            b.add_box_unity("V6_Detail_NoCol", px, 2.42, pz, 0.24, 4.84, 0.24, M_STEEL_TRUSS, bevel=0.015)
            b.add_box_unity("V6_Detail_NoCol", px, 0.52, pz, 0.34, 1.04, 0.34, M_HAZARD)

    # LKW-WAAGE Sign (Slot 6) on bridge-scale canopy East & South + West dispatch wall
    _sign(b, wx1 + 0.26, 5.42, wcz, width=5.0, height=1.04, depth=0.14, face_dir="E", slot_idx=6, frame_mat=M_METAL_DARK)
    _sign(b, wcx - 0.6, 5.42, wz0 - 0.94, width=4.6, height=0.96, depth=0.14, face_dir="S", slot_idx=6, frame_mat=M_METAL_DARK)
    _sign(b, -8.36, 3.65, 1.0, width=4.4, height=0.92, depth=0.12, face_dir="W", slot_idx=6, frame_mat=M_METAL_DARK)

    b.add_downspouts(M_METAL_ZINC)
    return export_poi_v6_fbx(b.finalize(), os.path.join(OUT_DIR, "POI_V6_S06_lkw_waage.fbx"))


# ---------------------------------------------------------------------------
# 5 Bespoke S06 Hero Interior Props (ONLY Mat_POI_S06_*)
# ---------------------------------------------------------------------------

def build_prop_glass_reactor_vessel() -> str:
    """Monumental 5.8m stirred-tank glass/steel chemical reactor vessel for Reaktorhalle atrium."""
    clear_scene()
    p = _PropBuilder("Prop_GlassReactorVessel")
    # Heavy bolted base ring skid
    p.cyl(0.0, 0.08, 0.0, 1.55, 0.16, M_BLAST_DARK, segs=20)
    # 4 heavy angled steel tripod/quad support legs
    for i in range(4):
        ang = math.radians(i * 90.0 + 45.0)
        lx, lz = math.cos(ang) * 1.18, math.sin(ang) * 1.18
        p.box(lx, 0.98, lz, 0.22, 1.72, 0.22, M_STEEL_TRUSS, rot_y=i * 90.0 + 45.0)
        p.box(lx * 1.10, 0.18, lz * 1.10, 0.34, 0.08, 0.34, M_HAZARD, rot_y=i * 90.0 + 45.0)
    # Lower stainless conical drain & discharge valve
    p.cyl(0.0, 1.38, 0.0, 0.26, 0.85, M_ALU_LIGHT, segs=18, radius_top=1.08)
    p.cyl(0.0, 0.72, 0.0, 0.14, 0.56, M_METAL_DARK, segs=12)
    p.cyl(0.28, 0.72, 0.0, 0.18, 0.08, M_ACC_RED, segs=12, rot_z=90.0)
    # Lower flanged collar
    p.cyl(0.0, 1.88, 0.0, 1.24, 0.18, M_METAL_DARK, segs=24)
    # Transparent glass reaction cylinder + internal glowing cyan reagent core & helical agitator!
    p.cyl(0.0, 3.05, 0.0, 1.06, 2.22, M_GLASS, bucket="V6_Glass_Col", segs=24)
    p.cyl(0.0, 2.68, 0.0, 0.88, 1.36, M_EMIT_CYAN, segs=20)
    # Central vertical stainless impeller shaft & paddle blades
    p.cyl(0.0, 3.15, 0.0, 0.08, 2.55, M_ALU_LIGHT, segs=12)
    for ay in (2.30, 2.85, 3.40):
        p.box(0.0, ay, 0.0, 1.38, 0.08, 0.20, M_METAL_ZINC)
    # Vertical exterior structural steel cage tie-rods around glass cylinder
    for i in range(6):
        ang = math.radians(i * 60.0)
        p.cyl(math.cos(ang) * 1.16, 3.05, math.sin(ang) * 1.16, 0.045, 2.38, M_STEEL_TRUSS, segs=8)
    # Upper flanged head dome & heavy electric agitator motor gearbox!
    p.cyl(0.0, 4.22, 0.0, 1.24, 0.20, M_METAL_DARK, segs=24)
    p.cyl(0.0, 4.62, 0.0, 1.12, 0.62, M_ALU_LIGHT, segs=20, radius_top=0.48)
    p.cyl(0.0, 5.28, 0.0, 0.34, 0.78, M_ACC_BLUE, segs=16)
    p.cyl(0.0, 5.72, 0.0, 0.26, 0.20, M_METAL_DARK, segs=14)
    # Curved flanged stainless pressure relief & feed risers
    p.beam((0.72, 4.60, 0.0), (1.35, 5.20, 0.0), 0.14, 0.14, M_ALU_LIGHT)
    p.beam((1.35, 5.20, 0.0), (1.35, 1.88, 0.0), 0.14, 0.14, M_ALU_LIGHT)
    p.cyl(1.35, 3.40, 0.0, 0.16, 0.12, M_ACC_YELLOW, segs=12)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S06_GlassReactorVessel.fbx"))


def build_prop_dekon_shower_arch() -> str:
    """BSL-3/4 stainless DEKON decontamination shower arch / biohazard booth."""
    clear_scene()
    p = _PropBuilder("Prop_DekonShowerArch")
    # Grated chemical sump tray floor
    p.box(0.0, 0.05, 0.0, 2.35, 0.10, 2.15, M_GRATING)
    p.box(0.0, 0.04, 1.12, 2.40, 0.08, 0.16, M_HAZARD)
    p.box(0.0, 0.04, -1.12, 2.40, 0.08, 0.16, M_HAZARD)
    # Side stainless frame arches & translucent frosted splash screens
    for sgn in (-1.0, 1.0):
        sx = sgn * 1.08
        for sz in (-0.86, 0.86):
            p.box(sx, 1.28, sz, 0.14, 2.46, 0.14, M_ACC_YELLOW, bevel=0.01)
        p.box(sx, 1.26, 0.0, 0.04, 2.10, 1.58, M_GLASS_FROST, bucket="V6_Glass_Col")
        # Vertical spray nozzle manifolds inside booth!
        for nz in (-0.42, 0.42):
            p.cyl(sx - sgn * 0.16, 1.25, nz, 0.032, 2.05, M_ALU_LIGHT, segs=10)
            for ny in (0.65, 1.15, 1.65, 2.05):
                p.cyl(sx - sgn * 0.22, ny, nz, 0.04, 0.08, M_METAL_DARK, segs=8, rot_z=90.0)
    # Overhead shower header canopy + rainhead nozzle ring + cyan/amber biohazard status beacon
    p.box(0.0, 2.52, 0.0, 2.38, 0.18, 2.02, M_CURTAIN_LIGHT, bevel=0.02)
    p.box(0.0, 2.42, 0.94, 2.38, 0.10, 0.12, M_HAZARD)
    p.box(0.0, 2.42, -0.94, 2.38, 0.10, 0.12, M_HAZARD)
    p.cyl(0.0, 2.36, 0.0, 0.26, 0.08, M_ALU_LIGHT, segs=16)
    p.box(0.0, 2.66, 0.92, 0.65, 0.14, 0.16, M_EMIT_CYAN)
    p.cyl(0.92, 2.74, 0.92, 0.09, 0.20, M_EMIT_AMBER, segs=10)
    # Emergency pull-rod handle & eyewash valve
    p.cyl(-0.88, 1.38, 0.98, 0.03, 0.68, M_ACC_RED, segs=8)
    p.box(-0.88, 1.04, 0.98, 0.24, 0.06, 0.08, M_ACC_YELLOW)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S06_DekonShowerArch.fbx"))


def build_prop_process_control_arc() -> str:
    """Curved semi-circular 4.6m SCADA process control console for Leitstand F2."""
    clear_scene()
    p = _PropBuilder("Prop_ProcessControlArc")
    segs = 5
    arc_r = 1.95
    span_deg = 128.0
    for i in range(segs):
        frac = (i + 0.5) / float(segs) - 0.5
        ang_deg = frac * span_deg
        ang = math.radians(ang_deg)
        cx = math.sin(ang) * arc_r
        cz = math.cos(ang) * arc_r - 1.15
        # Steel pedestal base + angled fascia console
        p.box(cx, 0.36, cz, 0.96, 0.72, 0.62, M_BLAST_DARK, rot_y=ang_deg, bevel=0.015)
        # Work desk top slab
        tx = math.sin(ang) * (arc_r - 0.14)
        tz = math.cos(ang) * (arc_r - 0.14) - 1.15
        p.box(tx, 0.76, tz, 1.02, 0.06, 0.84, M_ALU_SLATE, rot_y=ang_deg, bevel=0.01)
        # Sloped upper monitor hood + glowing SCADA display!
        mx = math.sin(ang) * (arc_r + 0.10)
        mz = math.cos(ang) * (arc_r + 0.10) - 1.15
        p.box(mx, 1.04, mz, 0.90, 0.44, 0.10, M_METAL_DARK, rot_y=ang_deg, rot_x=-14.0, bevel=0.01)
        gx = math.sin(ang) * (arc_r + 0.03)
        gz = math.cos(ang) * (arc_r + 0.03) - 1.15
        screen_mat = M_EMIT_AMBER if i == 2 else M_EMIT_CYAN
        p.box(gx, 1.04, gz, 0.78, 0.34, 0.025, screen_mat, rot_y=ang_deg, rot_x=-14.0)
        # Keyboard pad & red NOT-AUS emergency stop mushroom button on center bay!
        kx = math.sin(ang) * (arc_r - 0.30)
        kz = math.cos(ang) * (arc_r - 0.30) - 1.15
        p.box(kx, 0.805, kz, 0.44, 0.025, 0.18, M_METAL_DARK, rot_y=ang_deg)
        if i == 2:
            p.box(kx + 0.32, 0.82, kz, 0.14, 0.05, 0.14, M_ACC_YELLOW)
            p.cyl(kx + 0.32, 0.87, kz, 0.048, 0.06, M_EMIT_RED, segs=12)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S06_ProcessControlArc.fbx"))


def build_prop_fire_gear_locker_row() -> str:
    """Row of 6 tall crimson-red firefighter turnout lockers with helmets & SCBA tanks."""
    clear_scene()
    p = _PropBuilder("Prop_FireGearLockerRow")
    n = 6
    lw = 0.62
    total_w = n * lw + 0.10
    # Dark steel plinth base + back wall + bench seat rail
    p.box(0.0, 0.06, 0.0, total_w, 0.12, 0.62, M_METAL_DARK)
    p.box(0.0, 1.10, -0.28, total_w, 2.04, 0.06, M_CLINKER_DARK)
    p.box(0.0, 2.12, 0.0, total_w + 0.06, 0.08, 0.66, M_METAL_DARK, bevel=0.01)
    p.box(0.0, 0.42, 0.36, total_w, 0.06, 0.30, M_ACC_YELLOW, bevel=0.01)
    for i in range(n + 1):
        dx = -total_w * 0.5 + 0.05 + i * lw
        p.box(dx, 1.10, 0.0, 0.04, 2.02, 0.60, M_ACC_RED)
        if i < n:
            cx = dx + lw * 0.5
            # Bench leg
            p.box(cx, 0.21, 0.42, 0.05, 0.36, 0.05, M_METAL_DARK)
            # Upper shelf + sculpted bright yellow firefighter helmet!
            p.box(cx, 1.66, 0.0, lw - 0.05, 0.04, 0.54, M_METAL_DARK)
            p.cyl(cx, 1.79, 0.06, 0.145, 0.16, M_ACC_YELLOW, segs=12, radius_top=0.10)
            p.cyl(cx, 1.72, 0.06, 0.175, 0.03, M_ACC_YELLOW, segs=12)
            # Hanging turnout coat silhouette + reflective yellow stripe
            p.box(cx, 1.12, -0.06, 0.38, 0.88, 0.22, M_CLINKER_DARK, bevel=0.02)
            p.box(cx, 0.92, 0.055, 0.38, 0.06, 0.02, M_ACC_YELLOW)
            p.box(cx, 1.24, 0.055, 0.38, 0.06, 0.02, M_ACC_YELLOW)
            # Twin SCBA compressed air bottle on alternating lockers
            if i % 2 == 0:
                p.cyl(cx - 0.10, 0.88, 0.12, 0.072, 0.58, M_ACC_YELLOW, segs=10)
                p.cyl(cx - 0.10, 1.20, 0.12, 0.032, 0.08, M_METAL_DARK, segs=8)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S06_FireGearLockerRow.fbx"))


def build_prop_chem_pump_manifold() -> str:
    """Heavy high-pressure chemical pump battery & flanged valve manifold skid."""
    clear_scene()
    p = _PropBuilder("Prop_ChemPumpManifold")
    # Heavy welded steel containment skid base + hazard rim
    p.box(0.0, 0.09, 0.0, 3.60, 0.18, 1.65, M_BLAST_DARK, bevel=0.015)
    for sz in (-0.82, 0.82):
        p.box(0.0, 0.18, sz, 3.62, 0.08, 0.06, M_HAZARD)
    # Thick horizontal flanged header manifold running above back side
    p.cyl(0.0, 1.48, -0.44, 0.16, 3.30, M_ALU_LIGHT, segs=16, rot_z=90.0)
    for fx in (-1.56, -0.52, 0.52, 1.56):
        p.cyl(fx, 1.48, -0.44, 0.22, 0.07, M_METAL_DARK, segs=16, rot_z=90.0)
    # 3 high-pressure horizontal electric motor + centrifugal volute pumps
    for px in (-1.08, 0.0, 1.08):
        # Electric drive motor (front)
        p.cyl(px, 0.52, 0.34, 0.24, 0.62, M_ACC_BLUE, segs=14, rot_x=90.0)
        p.box(px, 0.26, 0.34, 0.34, 0.16, 0.48, M_METAL_DARK)
        # Coupling & volute casing
        p.cyl(px, 0.52, -0.06, 0.10, 0.22, M_ACC_YELLOW, segs=12, rot_x=90.0)
        p.cyl(px, 0.54, -0.28, 0.28, 0.22, M_ALU_DARK, segs=16, rot_x=90.0)
        # Vertical riser pipe joining pump to horizontal header manifold
        p.cyl(px, 1.04, -0.44, 0.095, 0.88, M_ALU_LIGHT, segs=12)
        p.cyl(px, 0.82, -0.44, 0.145, 0.06, M_METAL_DARK, segs=12)
        # Bright red/yellow handwheel gate valve & circular pressure gauge!
        wheel_mat = M_ACC_RED if px != 0.0 else M_ACC_YELLOW
        p.cyl(px, 1.06, -0.22, 0.14, 0.04, wheel_mat, segs=14, rot_x=90.0)
        p.cyl(px, 1.06, -0.32, 0.03, 0.22, M_METAL_DARK, segs=8, rot_x=90.0)
        p.cyl(px + 0.14, 1.76, -0.44, 0.09, 0.05, M_FRAME_WHITE, segs=14, rot_x=90.0)
        p.cyl(px + 0.14, 1.76, -0.44, 0.098, 0.035, M_METAL_DARK, segs=14, rot_x=90.0)
    return export_poi_v6_fbx(p.finalize(), os.path.join(OUT_DIR, "POI_V6_Prop_S06_ChemPumpManifold.fbx"))


def main() -> None:
    os.makedirs(OUT_DIR, exist_ok=True)
    exported = [
        build_serum_labor(),
        build_reaktorhalle(),
        build_leitstand(),
        build_werksfeuerwehr(),
        build_gefahrstoff_lager(),
        build_tank_pumpstation(),
        build_werkstor_sued(),
        build_kuehlwerk_no(),
        build_b54_rastposten(),
        build_lkw_waage(),
        build_prop_glass_reactor_vessel(),
        build_prop_dekon_shower_arch(),
        build_prop_process_control_arc(),
        build_prop_fire_gear_locker_row(),
        build_prop_chem_pump_manifold(),
    ]
    print(f"[build_poi_v6_sector06] Exported {len(exported)} assets -> {OUT_DIR}")
    for path in exported:
        print(f"  OK {os.path.basename(path)} ({os.path.getsize(path) // 1024} KB)")


if __name__ == "__main__":
    main()
