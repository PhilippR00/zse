"""
ZSE WorldGen — 2D CAD & Tactical World Coordinate Map Renderer
Supports BOTH:
  - Gate 1 (world_master.json): Full 600–1000m 2D tactical coordinate map with contour lines,
    splatmap terrain, districts, road network, exact POI footprints, spawns, exfils & scale bar.
  - Gate 2 (building_*.json): Color-coded architectural floorplan blueprint PNG.

Usage:
  python Tools/WorldGen/render_previews.py <world_master.json | building.json> <output.png>
"""

import json
import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import matplotlib.patches as patches
from matplotlib.collections import PatchCollection
from matplotlib.lines import Line2D
from matplotlib.transforms import Affine2D


ROOM_COLORS = {
    "pharmacy_sales": "#DCE8E2",
    "pharmacy_backroom": "#E8DCD8",
    "pharmacy_storage": "#E6DFCE",
    "stairwell": "#D7DCE2",
    "corridor": "#E4E6E8",
    "clinic_exam": "#DCE5EC",
    "clinic_waiting": "#E2E8EE",
    "clinic_lab": "#D6E3E8",
    "office_archive": "#E4DFEA",
    "living_quarter": "#EAE2D3",
    "market_aisles": "#E7E3D5",
    "market_checkout": "#DFE6DC",
    "market_stockroom": "#E4D9CB",
    "workshop_bay": "#DCE0E5",
    "workshop_parts": "#E6DDD0",
    "workshop_office": "#DFE3EA",
    "garage_bay": "#D9DDE0",
    "triage_ward": "#EADBD9",
    "triage_supply": "#E5E2D4",
    "guard_room": "#D8DFE6",
    "armory": "#E6D8D4",
    "electrical_room": "#D9E2E8",
    "classroom": "#E3E6DC",
    "school_hall": "#E1E4E8",
    "teachers_lounge": "#E8E1D6",
    "gym_court": "#E6E1D2",
    "gym_locker": "#DCE2E6",
    "council_hall": "#E5DFEA",
    "civic_foyer": "#E0E4E8",
    "parish_hall": "#E8E2D7",
    "soup_kitchen": "#E2E6DA",
    "bakery_shop": "#ECE2D3",
    "bakery_oven": "#EAD8CE",
    "hardware_shop": "#E2DFD6",
    "post_counter": "#DFE4EA",
    "mail_sorting": "#E5E0D5",
    "bedroom": "#EAE4DA",
    "kitchen": "#E2E7DC",
    "living_room": "#EBE3D6",
    "bathroom": "#D5E4EA",
    "garden_shed": "#DDD8C8",
    "corner_shop": "#E9DFCC",
    "storage_alcove": "#DFDAD0",
    "reception": "#DFEAE4",
    "bakery_corner": "#F0DFC8",
    "pantry": "#DFDAD0",
    "laundry_room": "#D6E3E8",
    "child_bedroom": "#ECE0E6",
    "study_room": "#DFDFE9",
    "waiting_lounge": "#DFEAE7",
    "xray_room": "#D2DCE3",
    "tool_cage": "#DBD8CF",
    "veranda_entry": "#E4E1D5",
    "locker_washroom": "#D4E1E4",
    "triage_airlock": "#E5E5D5",
    "isolation_room": "#EAD5D3",
    "cold_meat": "#D3E2EB",
    "break_room": "#EAE2D3",
    "entry_hall": "#E1E4E6",
    "guest_wc": "#D3E1E6",
    "oil_parts": "#E2D5C8",
    "mezzanine_parts": "#E5DCCE",
    "master_office": "#DFE3EA",
    "garage_bay_a": "#D7DCE0",
    "garage_bay_b": "#CFD6DC",
    "tire_alcove": "#DAD5CC",
    "guard_airlock": "#D4DBE0",
    "hv_transformer": "#D2DFE6",
    "switchgear_room": "#DFE5DE",
    "battery_tools": "#E6DCD0",
    "living_west": "#EDE3D2",
    "living_east": "#E6DDD3",
    "kitchen_west": "#E4E9D6",
    "kitchen_east": "#DCE7D8",
    "bedroom_ne": "#EAE4DA",
    "bedroom_se": "#E6DFEB",
    "bathroom_b": "#D3E2E8",
    "shop_storage": "#E3D9CB",
    "studio_office": "#DFDFEB",
    "apartment_living": "#EAE1D6",
    "apartment_bed": "#E7DFEA",
    "apartment_kitchen": "#DFE8DC",
    # Sector 02–06 extended v4 architectural room types
    "arcade_porch": "#DFDCD0",
    "radio_room": "#D6DCE8",
    "woodshop": "#E6DACC",
    "secretariat": "#E3E1EB",
    "emergency_op": "#EBD4D2",
    "church_nave": "#E7E1D4",
    "church_gallery": "#DDD7CA",
    "sacristy": "#E3D9D4",
    "apothecary_vault": "#D8E4DF",
    "apothecary_lab": "#D5E5E0",
    "craft_workshop": "#E2D9CC",
    "market_stall": "#EDE1CC",
    "water_lab": "#D2E4EA",
    "chemical_storage": "#E8DFC8",
    "control_room": "#D4DEE8",
    "pump_hall": "#D6DDE2",
    "pipe_gallery": "#DCE1E6",
    "sluice_control": "#D4DFE6",
    "observation_deck": "#DAE4EC",
    "tavern_hall": "#EAE0D0",
    "greenhouse_hall": "#D7E8D8",
    "boathouse_bay": "#D5E3E6",
    "bunker_hall": "#D4D7DA",
    "bunker_armory": "#E4D6D2",
    "sludge_bay": "#DDD9CF",
    "fertilizer_bay": "#E2DEC8",
    "er_foyer": "#DFEAE7",
    "shock_room": "#EED6D4",
    "hospital_ward": "#E0E8EE",
    "icu_ward": "#EBD8DC",
    "operating_room": "#D4E8E6",
    "sterilization": "#D6E6EB",
    "chief_office": "#E5DFEB",
    "biohazard_airlock": "#EBE4CC",
    "autopsy_room": "#D5E1E6",
    "morgue_cold": "#CFE0EC",
    "research_lab": "#D4E5EA",
    "logistics_hall": "#DFE0D8",
    "loading_dock": "#DAD8CE",
    "ambulance_bay": "#DCE3E6",
    "boiler_hall": "#DDDAD2",
    "generator_hall": "#D9DFE4",
    "command_post": "#D8DFE6",
    "security_airlock": "#E2DFD4",
    "rail_loading_hall": "#DDE0E2",
    "freight_bay": "#E3DDD2",
    "crane_gallery": "#D6DCE4",
    "relay_room": "#D4DEE6",
    "signal_deck": "#D0E2EC",
    "field_hospital": "#ECDAD8",
    "med_vault": "#E8D2D0",
    "loco_pit_bay": "#D6DADF",
    "customs_office": "#E2DFEA",
    "ammo_bunker": "#E4D4CE",
    "barracks_dorm": "#E1E3D8",
    "container_interior": "#DCD9D0",
    "cleanroom_airlock": "#D5E8E8",
    "serum_lab": "#D0E6E4",
    "serum_vault": "#E8D2D4",
    "analytics_lab": "#D4E2EC",
    "reactor_hall": "#D8DCE2",
    "catwalk_gallery": "#DFE3E8",
    "safety_control": "#D2DCE8",
    "server_room": "#D3DCE8",
    "fire_truck_bay": "#E8D8D4",
    "decon_airlock": "#E8E4CC",
    "hazmat_hall": "#E8DFC4",
    "tank_pump_bay": "#D5DFE4",
    "gatehouse_security": "#D8DEE4",
    "cooling_plant": "#D3E2E8",
    "weighbridge_office": "#E0E2E6",
    "roadside_post": "#E2DFD4",
    "chem_module": "#D6E3E6",
}

FALLBACK_PASTELS = ["#DCE6E2", "#E6DFD6", "#DDE2EA", "#E8DEDE", "#E2E6D9", "#E5DFEA"]


def _room_color(rid: str, rmeta: dict) -> str:
    if rid in ROOM_COLORS:
        return ROOM_COLORS[rid]
    rtype = rmeta.get(rid, {}).get("roomType", "")
    if rtype in ROOM_COLORS:
        return ROOM_COLORS[rtype]
    return FALLBACK_PASTELS[abs(hash(rid)) % len(FALLBACK_PASTELS)]

ANCHOR_STYLES = {
    "LOOT_MED": ("#C7382B", "s", "Med-Loot"),
    "LOOT_SUPPLY": ("#D9A426", "D", "Supply-Loot"),
    "LOOT_TECH": ("#2D6FA3", "^", "Tech-Loot"),
    "ZOMBIE_WALKER": ("#4A6B46", "o", "Walker"),
    "ZOMBIE_RUNNER": ("#8E2A5C", "P", "Runner"),
}

DIRS = {"N": (0, 1), "S": (0, -1), "E": (1, 0), "W": (-1, 0)}
OPPOSITE = {"N": "S", "S": "N", "E": "W", "W": "E"}


def edge_coords(x, z, dr, cs):
    if dr == "N":
        return (x * cs, (z + 1) * cs), ((x + 1) * cs, (z + 1) * cs)
    if dr == "S":
        return (x * cs, z * cs), ((x + 1) * cs, z * cs)
    if dr == "E":
        return ((x + 1) * cs, z * cs), ((x + 1) * cs, (z + 1) * cs)
    if dr == "W":
        return (x * cs, z * cs), (x * cs, (z + 1) * cs)
    raise ValueError(dr)


def draw_opening(ax, p1, p2, kind):
    x1, y1 = p1
    x2, y2 = p2
    mx, my = (x1 + x2) * 0.5, (y1 + y2) * 0.5
    dx, dy = x2 - x1, y2 - y1

    if kind == "D_EXT":
        # Clear opening + bright amber highlight for exterior entry
        ax.plot([x1 + dx * 0.15, x2 - dx * 0.15], [y1 + dy * 0.15, y2 - dy * 0.15], color="#FFFDF7", lw=7, zorder=6)
        ax.plot([x1 + dx * 0.15, x2 - dx * 0.15], [y1 + dy * 0.15, y2 - dy * 0.15], color="#D9A426", lw=3.2, zorder=7)
    elif kind == "D_INT":
        ax.plot([x1 + dx * 0.18, x2 - dx * 0.18], [y1 + dy * 0.18, y2 - dy * 0.18], color="#F7F7F5", lw=5.5, zorder=6)
        ax.plot([x1 + dx * 0.18, x2 - dx * 0.18], [y1 + dy * 0.18, y2 - dy * 0.18], color="#4D8A62", lw=2.2, ls="--", zorder=7)
    elif kind in {"WIN", "WIN_SHOP"}:
        col = "#2E86C1" if kind == "WIN" else "#1B9AAA"
        lw = 4.2 if kind == "WIN_SHOP" else 3.0
        ax.plot([x1 + dx * 0.12, x2 - dx * 0.12], [y1 + dy * 0.12, y2 - dy * 0.12], color="#FFFFFF", lw=6.0, zorder=6)
        ax.plot([x1 + dx * 0.12, x2 - dx * 0.12], [y1 + dy * 0.12, y2 - dy * 0.12], color=col, lw=lw, zorder=7)
    elif kind == "WIN_BOARDED":
        ax.plot([x1 + dx * 0.12, x2 - dx * 0.12], [y1 + dy * 0.12, y2 - dy * 0.12], color="#8B5A2B", lw=4.0, zorder=7)
    elif kind == "WIN_BROKEN":
        px0, py0 = x1 + dx * 0.12, y1 + dy * 0.12
        px1, py1 = x2 - dx * 0.12, y2 - dy * 0.12
        ax.plot([px0, px1], [py0, py1], color="#FFFFFF", lw=5.5, zorder=6)
        nx_v, ny_v = -dy, dx
        ln = max(1e-6, math.hypot(nx_v, ny_v))
        nx_v, ny_v = nx_v / ln * 0.22, ny_v / ln * 0.22
        ts = [0.0, 0.2, 0.42, 0.62, 0.82, 1.0]
        signs = [0, 1, -1, 1, -1, 0]
        zx = [px0 + (px1 - px0) * t + nx_v * s for t, s in zip(ts, signs)]
        zy = [py0 + (py1 - py0) * t + ny_v * s for t, s in zip(ts, signs)]
        ax.plot(zx, zy, color="#26A69A", lw=2.3, zorder=7)
        ax.plot([px0, px1], [py0, py1], color="#D64545", lw=1.9, ls=(0, (3, 2)), zorder=8)
    elif kind == "OPEN":
        ax.plot([x1 + dx * 0.12, x2 - dx * 0.12], [y1 + dy * 0.12, y2 - dy * 0.12], color="#F7F7F5", lw=6.0, zorder=6)
        ax.plot([x1 + dx * 0.12, x2 - dx * 0.12], [y1 + dy * 0.12, y2 - dy * 0.12], color="#95A5A6", lw=1.6, ls=":", zorder=7)
    elif kind == "RAILING":
        ax.plot([x1, x2], [y1, y2], color="#C0392B", lw=2.2, ls=":", zorder=7)


def _draw_floor_on_axis(ax, data: dict, fl: dict, compact: bool = False):
    w = int(data["gridWidth"])
    d = int(data["gridDepth"])
    cs = float(data["gridCellSizeMeters"])
    rooms_meta = data["rooms"]

    ax.set_facecolor("#212932")
    tiles = fl["tiles"]
    rgrid = fl["roomGrid"]

    omap = {}
    for op in fl.get("openings", []):
        x, z, dr, kind = int(op["x"]), int(op["z"]), op["dir"], op["kind"]
        omap[(x, z, dr)] = kind
        dx, dz = DIRS[dr]
        nx, nz = x + dx, z + dz
        if 0 <= nx < w and 0 <= nz < d and kind in {"D_INT", "OPEN"}:
            omap[(nx, nz, OPPOSITE[dr])] = kind

    # Map stair run cells to their direction so treads & arrows align cleanly for E/W/N/S
    stair_dir_by_cell = {}
    stair_entry_cells = set()
    for st in data.get("stairs", []):
        if st["fromFloor"] == fl["floorIndex"]:
            sdir = str(st.get("direction", "E"))
            for rc in st.get("runCells", []):
                stair_dir_by_cell[(int(rc[0]), int(rc[1]))] = sdir
            be = st.get("bottomEntryCell")
            if be:
                stair_entry_cells.add((int(be[0]), int(be[1])))

    # 1. Draw cells
    room_cells = {}
    for z in range(d):
        for x in range(w):
            t = tiles[z][x]
            rid = rgrid[z][x]
            if t == "0":
                # Recessed outdoor cutout inside grid bounding box (no wall/border so L-shapes pop!)
                xs_dot = [(x + ox) * cs for ox in (0.25, 0.5, 0.75) for _ in (0.25, 0.5, 0.75)]
                zs_dot = [(z + oz) * cs for _ in (0.25, 0.5, 0.75) for oz in (0.25, 0.5, 0.75)]
                ax.scatter(xs_dot, zs_dot, c="#384857", s=2.4 if compact else 4.0, alpha=0.55, linewidths=0, zorder=1)
                continue
            if t == "SOLID":
                rect = patches.Rectangle((x * cs, z * cs), cs, cs, facecolor="#4A525A", edgecolor="#2C3238", hatch="///", lw=0.7, zorder=2)
                ax.add_patch(rect)
            elif t == "STAIR_VOID":
                rect = patches.Rectangle((x * cs, z * cs), cs, cs, facecolor="#2C343D", edgecolor="#56616C", hatch="xxx", lw=0.7, zorder=2)
                ax.add_patch(rect)
            else:
                fc = _room_color(rid, rooms_meta)
                rect = patches.Rectangle((x * cs, z * cs), cs, cs, facecolor=fc, edgecolor="#B8BDC2", lw=0.55, zorder=2)
                ax.add_patch(rect)
                if rid:
                    room_cells.setdefault(rid, []).append((x, z))

            if t.startswith("STAIR_RUN"):
                sdir = stair_dir_by_cell.get((x, z), "E")
                if sdir in {"N", "S"}:
                    for step in range(1, 4):
                        sz = z * cs + step * (cs / 4.0)
                        ax.plot([x * cs + 0.15, (x + 1) * cs - 0.15], [sz, sz], color="#5B6570", lw=0.9, zorder=3)
                else:
                    for step in range(1, 4):
                        sx = x * cs + step * (cs / 4.0)
                        ax.plot([sx, sx], [z * cs + 0.15, (z + 1) * cs - 0.15], color="#5B6570", lw=0.9, zorder=3)

    # Stair arrows (all 4 directions: E, W, N, S)
    arr_glyph = {"E": "→", "W": "←", "N": "↑", "S": "↓"}
    for st in data.get("stairs", []):
        sdir = str(st.get("direction", "E"))
        c0 = st["runCells"][0]
        c1 = st["runCells"][-1]
        mid_x = ((c0[0] + c1[0] + 1) * 0.5) * cs
        mid_z = ((c0[1] + c1[1] + 1) * 0.5) * cs
        if st["fromFloor"] == fl["floorIndex"]:
            to_fl_lbl = f"{int(st['toFloor'])}.OG"
            if sdir == "E":
                xy_start = ((c0[0] + 0.12) * cs, (c0[1] + 0.36) * cs)
                xy_end = ((c1[0] + 0.88) * cs, (c1[1] + 0.36) * cs)
                txt_pos = (mid_x, (c0[1] + 0.72) * cs)
                rot = 0
                lbl_txt = f"→ {to_fl_lbl}" if compact else f"TREPPE HOCH → {to_fl_lbl} (30°)"
            elif sdir == "W":
                xy_start = ((c0[0] + 0.88) * cs, (c0[1] + 0.36) * cs)
                xy_end = ((c1[0] + 0.12) * cs, (c1[1] + 0.36) * cs)
                txt_pos = (mid_x, (c0[1] + 0.72) * cs)
                rot = 0
                lbl_txt = f"← {to_fl_lbl}" if compact else f"← TREPPE HOCH {to_fl_lbl} (30°)"
            elif sdir == "N":
                xy_start = ((c0[0] + 0.64) * cs, (c0[1] + 0.12) * cs)
                xy_end = ((c1[0] + 0.64) * cs, (c1[1] + 0.88) * cs)
                txt_pos = ((c0[0] + 0.28) * cs, mid_z)
                rot = 90
                lbl_txt = f"↑ {to_fl_lbl}" if compact else f"TREPPE HOCH {to_fl_lbl} (30°)"
            else:  # "S"
                xy_start = ((c0[0] + 0.64) * cs, (c0[1] + 0.88) * cs)
                xy_end = ((c1[0] + 0.64) * cs, (c1[1] + 0.12) * cs)
                txt_pos = ((c0[0] + 0.28) * cs, mid_z)
                rot = 90
                lbl_txt = f"↓ {to_fl_lbl}" if compact else f"TREPPE HOCH {to_fl_lbl} (30°)"

            ax.annotate(
                "",
                xy=xy_end,
                xytext=xy_start,
                arrowprops=dict(arrowstyle="->,head_width=0.28,head_length=0.36", color="#1E272E", lw=1.9),
                zorder=5,
            )
            ax.text(
                txt_pos[0], txt_pos[1],
                lbl_txt,
                ha="center", va="center", rotation=rot,
                fontsize=5.2 if compact else 6.8,
                fontweight="bold", color="#161E26",
                bbox=dict(boxstyle="round,pad=0.10", fc="#FFFDF7", ec="none", alpha=0.86),
                zorder=6,
            )
        elif st["toFloor"] == fl["floorIndex"]:
            rot_void = 90 if sdir in {"N", "S"} else 0
            ax.text(
                mid_x, mid_z,
                "LUFTRAUM" if compact else ("LUFTRAUM TREPPE" if rot_void else "LUFTRAUM\nTREPPE"),
                ha="center", va="center", rotation=rot_void,
                fontsize=5.3 if compact else 7.0,
                fontweight="bold", color="#CFD6DC",
                zorder=6,
            )
            tx, tz = st["topLandingCell"]
            g = arr_glyph.get(sdir, "↑")
            ax.text(
                (tx + 0.5) * cs, (tz + 0.5) * cs,
                g if compact else f"PODEST\n{g} ANKUNFT",
                ha="center", va="center",
                fontsize=6.6 if compact else 6.4,
                fontweight="bold", color="#1E272E",
                zorder=6,
            )

    # 2. Draw walls
    for z in range(d):
        for x in range(w):
            t = tiles[z][x]
            if t == "0":
                continue
            rid = rgrid[z][x]
            for dr, (dx, dz) in DIRS.items():
                nx, nz = x + dx, z + dz
                outside = not (0 <= nx < w and 0 <= nz < d) or tiles[nz][nx] == "0"
                p1, p2 = edge_coords(x, z, dr, cs)
                if outside:
                    ax.plot([p1[0], p2[0]], [p1[1], p2[1]], color="#161E26", lw=3.8 if compact else 4.8, solid_capstyle="projecting", zorder=4)
                else:
                    n_t = tiles[nz][nx]
                    n_rid = rgrid[nz][nx]
                    if (t == "STAIR_VOID" and n_t != "STAIR_VOID") or (n_t == "STAIR_VOID" and t != "STAIR_VOID"):
                        if omap.get((x, z, dr)) == "RAILING" or omap.get((nx, nz, OPPOSITE[dr])) == "RAILING":
                            continue
                        if {t, n_t} == {"STAIR_VOID", "STAIR_TOP"}:
                            continue
                        ax.plot([p1[0], p2[0]], [p1[1], p2[1]], color="#2C353F", lw=2.3, zorder=4)
                    elif t != "SOLID" and n_t != "SOLID" and rid != n_rid:
                        ax.plot([p1[0], p2[0]], [p1[1], p2[1]], color="#2C353F", lw=2.1 if compact else 2.6, zorder=4)
                    elif (t == "SOLID") != (n_t == "SOLID"):
                        ax.plot([p1[0], p2[0]], [p1[1], p2[1]], color="#2C353F", lw=2.4, zorder=4)

    # 3. Openings
    for op in fl.get("openings", []):
        p1, p2 = edge_coords(int(op["x"]), int(op["z"]), op["dir"], cs)
        draw_opening(ax, p1, p2, op["kind"])
        if not compact and op["kind"] == "D_EXT" and op.get("label"):
            mx, my = (p1[0] + p2[0]) * 0.5, (p1[1] + p2[1]) * 0.5
            dx, dy = DIRS[op["dir"]]
            ax.text(
                mx + dx * 0.85, my + dy * 0.85,
                op["label"],
                ha="center", va="center",
                fontsize=6.8, fontweight="bold", color="#161E26",
                bbox=dict(boxstyle="round,pad=0.18", fc="#D9A426", ec="#161E26", lw=0.7),
                rotation=90 if op["dir"] in {"W", "E"} else 0,
                zorder=9,
            )

    # 4. Smart room labels (always inside actual room cell, avoids L-cutouts & loot anchors!)
    anchor_cells = {(int(anc["x"]), int(anc["z"])) for anc in fl.get("anchors", [])}
    top_landing_cells = {
        (int(st["topLandingCell"][0]), int(st["topLandingCell"][1]))
        for st in data.get("stairs", [])
        if st["toFloor"] == fl["floorIndex"]
    }
    for rid, cells in room_cells.items():
        if rid == "stairwell":
            continue
        cell_set = set(cells)
        lbl = rooms_meta[rid]["label"]
        area = len(cells) * cs * cs
        text_str = lbl if compact else f"{lbl} ({area:.0f} m²)"

        # Group cells into contiguous horizontal runs to pick the widest interior band
        by_z = {}
        for cx_i, cz_i in cells:
            by_z.setdefault(cz_i, []).append(cx_i)
        runs = []
        mean_z = sum(c[1] for c in cells) / len(cells)
        for rz_i, xs_list in by_z.items():
            xs_sorted = sorted(xs_list)
            s_x = xs_sorted[0]
            prev = xs_sorted[0]
            for xv in xs_sorted[1:] + [None]:
                if xv is None or xv != prev + 1:
                    run_cells_coords = [(xx, rz_i) for xx in range(s_x, prev + 1)]
                    has_anc = sum(1 for c in run_cells_coords if c in anchor_cells)
                    has_land = sum(1 for c in run_cells_coords if c in top_landing_cells)
                    mid_run = (s_x + prev + 1) * 0.5
                    # Prefer wider runs, zero anchors, zero landings, closer to vertical center
                    score = (len(run_cells_coords) * 3.0) - (has_anc * 2.5) - (has_land * 4.0) - abs(rz_i - mean_z) * 0.35
                    runs.append((score, mid_run * cs, (rz_i + 0.5) * cs, len(run_cells_coords), rz_i, s_x, prev))
                    if xv is not None:
                        s_x = xv
                        prev = xv
                else:
                    prev = xv
        runs.sort(key=lambda item: item[0], reverse=True)
        _, lx, ly, best_w_cells, best_z, run_x0, run_x1 = runs[0]

        # Rotate vertically only for tall narrow 1-cell-wide rooms
        h_span = max(c[1] for c in cells) - min(c[1] for c in cells) + 1
        w_span = max(c[0] for c in cells) - min(c[0] for c in cells) + 1
        lbl_rot = 0
        if best_w_cells == 1 and h_span >= 2 and w_span <= 2:
            col_xs = [c[0] for c in cells]
            main_x = max(set(col_xs), key=col_xs.count)
            col_zs = sorted(c[1] for c in cells if c[0] == main_x and (main_x, c[1]) not in top_landing_cells)
            if col_zs:
                lx = (main_x + 0.5) * cs
                ly = (sum(col_zs) / len(col_zs) + 0.5) * cs
                lbl_rot = 90
        elif (int(lx / cs), best_z) in anchor_cells:
            # Shift inside the cell away from the anchor (downward on top row to clear north wall)
            ly += -cs * 0.30 if best_z == d - 1 else cs * 0.30
        else:
            # Check if any anchor sits close to (lx, ly); nudge away gently without hitting outer wall
            for anc_x, anc_z in anchor_cells:
                amx, amz = (anc_x + 0.5) * cs, (anc_z + 0.5) * cs
                if abs(amx - lx) < cs * 1.15 and abs(amz - ly) < cs * 0.35:
                    if best_z == d - 1:
                        ly -= cs * 0.30
                    elif best_z == 0:
                        ly += cs * 0.30
                    else:
                        ly += cs * 0.30 if amz <= ly else -cs * 0.30
                    break

        fs = (4.8 if best_w_cells == 1 and lbl_rot == 0 else (5.1 if len(text_str) >= 16 else 5.5)) if compact else 7.2
        ax.text(
            lx, ly, text_str,
            ha="center", va="center", rotation=lbl_rot,
            fontsize=fs,
            fontweight="bold", color="#1E272E",
            bbox=dict(boxstyle="round,pad=0.12", fc="#FFFFFF", ec="#9AA7B2", lw=0.45, alpha=0.88),
            zorder=8,
        )

    # 5. Loot anchors
    for anc in fl.get("anchors", []):
        ax_m = (anc["x"] + 0.5) * cs
        az_m = (anc["z"] + 0.5) * cs
        col, marker, _ = ANCHOR_STYLES.get(anc["kind"], ("#333333", "o", anc["kind"]))
        ax.scatter([ax_m], [az_m], c=col, marker=marker, s=42 if compact else 72, edgecolors="#FFFFFF", linewidths=0.9, zorder=10)
        if not compact:
            ax.text(
                ax_m, az_m - 0.55, anc.get("label", ""),
                ha="center", va="top",
                fontsize=6.2, fontweight="bold", color=col,
                bbox=dict(boxstyle="round,pad=0.11", fc="#FFFFFF", ec=col, lw=0.5, alpha=0.9),
                zorder=11,
            )

    # Dynamic street orientation hint (non-compact)
    if not compact:
        wp = data.get("worldPlacement", {})
        street_lbl = wp.get("frontStreetLabel", "")
        front_side = wp.get("frontSide", "W")
        if street_lbl:
            if front_side == "W":
                ax.text(-1.45, d * cs * 0.5, f"← {street_lbl.upper()}", rotation=90, ha="center", va="center", color="#D9A426", fontsize=7.8, fontweight="bold")
            elif front_side == "E":
                ax.text(w * cs + 1.0, d * cs * 0.5, f"{street_lbl.upper()} →", rotation=270, ha="center", va="center", color="#D9A426", fontsize=7.8, fontweight="bold")
            elif front_side == "N":
                ax.text(w * cs * 0.5, d * cs + 1.15, f"↑ {street_lbl.upper()}", ha="center", va="center", color="#D9A426", fontsize=7.8, fontweight="bold")
            else:
                ax.text(w * cs * 0.5, -1.05, f"↓ {street_lbl.upper()}", ha="center", va="center", color="#D9A426", fontsize=7.8, fontweight="bold")

    ax.set_title(fl["label"], color="#F0EFEA", fontsize=8.0 if compact else 10.5, fontweight="bold", pad=6 if compact else 11)
    pad_l = 0.8 if compact else 2.0
    pad_r = 0.8 if compact else 1.4
    ax.set_xlim(-pad_l, w * cs + pad_r)
    ax.set_ylim(-pad_l, d * cs + (1.0 if compact else 1.8))
    ax.set_aspect("equal")
    if not compact:
        ax.set_xlabel("Meter (West → Ost)", color="#B8C4CE", fontsize=8.5)
        ax.set_ylabel("Meter (Süd → Nord)", color="#B8C4CE", fontsize=8.5)
    ax.tick_params(colors="#9AA7B2", labelsize=6.5 if compact else 8)
    for spine in ax.spines.values():
        spine.set_color("#3C4854")


def render_building(json_path: Path, out_path: Path):
    data = json.loads(json_path.read_text(encoding="utf-8"))
    w = int(data["gridWidth"])
    d = int(data["gridDepth"])
    cs = float(data["gridCellSizeMeters"])
    floors = data["floors"]

    fig_w = max(8.5, 7.2 * len(floors))
    fig, axes = plt.subplots(1, len(floors), figsize=(fig_w, 7.8), dpi=150)
    if len(floors) == 1:
        axes = [axes]
    fig.patch.set_facecolor("#161E26")

    ez = data.get("enemySpawnZones", {})
    ez_txt = ""
    if ez:
        ez_txt = f"  ·  Dynamische Gegner-Zonen: {ez.get('buildingMinEnemies', 0)}–{ez.get('buildingMaxEnemies', 0)} Zombies ({len(ez.get('zones', []))} Zonen)"

    fig.suptitle(
        f"ZSE CAD-Grundriss · {data['displayName']} ({w*cs:.0f}m × {d*cs:.0f}m · {len(floors)}G · H={data['floorHeightMeters']:.1f}m)",
        color="#F0EFEA", fontsize=13, fontweight="bold", y=0.97,
    )
    if ez_txt:
        fig.text(0.5, 0.93, ez_txt.strip(" ·"), ha="center", color="#A8B5C0", fontsize=9.0)

    for ax, fl in zip(axes, floors):
        _draw_floor_on_axis(ax, data, fl, compact=False)

    legend_handles = [
        Line2D([0], [0], color="#D9A426", lw=3.5, label="Außeneingang (D_EXT)"),
        Line2D([0], [0], color="#4D8A62", lw=2.5, ls="--", label="Innentür (D_INT)"),
        Line2D([0], [0], color="#1B9AAA", lw=4.0, label="Schaufenster (WIN_SHOP)"),
        Line2D([0], [0], color="#2E86C1", lw=3.0, label="Fenster (WIN)"),
        Line2D([0], [0], color="#8B5A2B", lw=3.5, label="Vernageltes Fenster"),
        Line2D([0], [0], color="#D64545", lw=2.6, ls="--", label="Zerbrochen (WIN_BROKEN)"),
        Line2D([0], [0], color="#C0392B", lw=2.2, ls=":", label="Treppengeländer"),
        Line2D([0], [0], marker="s", color="w", markerfacecolor="#C7382B", markersize=8, label="Med-Loot"),
        Line2D([0], [0], marker="D", color="w", markerfacecolor="#D9A426", markersize=8, label="Supply-Loot"),
        Line2D([0], [0], marker="^", color="w", markerfacecolor="#2D6FA3", markersize=8, label="Tech-Loot"),
    ]
    fig.legend(
        handles=legend_handles, loc="lower center", ncol=5, frameon=True,
        facecolor="#1E2730", edgecolor="#3C4854", labelcolor="#E8EAEC",
        fontsize=7.8, bbox_to_anchor=(0.5, 0.015),
    )

    plt.tight_layout(rect=[0.01, 0.11, 0.99, 0.91])
    out_path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(out_path, dpi=150, facecolor=fig.get_facecolor())
    plt.close(fig)
    print(f"CAD floorplan rendered -> {out_path}")


def render_floorplan_sheet(building_paths: list, title: str, out_path: Path):
    """Renders multiple building floorplans (each floor as one clean panel) onto a Gate-2 review sheet."""
    panels = []
    for bp in building_paths:
        bdata = json.loads(Path(bp).read_text(encoding="utf-8"))
        for fl in bdata["floors"]:
            panels.append((bdata, fl))

    n = len(panels)
    cols = 4 if n >= 7 else (3 if n >= 5 else 2)
    rows = math.ceil(n / cols)
    fig, axes = plt.subplots(rows, cols, figsize=(4.8 * cols, 4.6 * rows + 1.25), dpi=150)
    axes_flat = np.atleast_1d(axes).ravel()
    fig.patch.set_facecolor("#12181F")
    disp_title = title
    title_fs = 14.0
    if cols <= 2 and len(title) > 54:
        if " — " in title:
            disp_title = title.replace(" — ", "\n", 1)
        title_fs = 11.2
    elif cols == 3 and len(title) > 78:
        title_fs = 12.2
    fig.suptitle(disp_title, color="#F0EFEA", fontsize=title_fs, fontweight="bold", y=0.985)

    for idx, ax in enumerate(axes_flat):
        if idx >= n:
            ax.axis("off")
            continue
        bdata, fl = panels[idx]
        _draw_floor_on_axis(ax, bdata, fl, compact=True)
        w = int(bdata["gridWidth"]) * float(bdata["gridCellSizeMeters"])
        d = int(bdata["gridDepth"]) * float(bdata["gridCellSizeMeters"])
        ez = bdata.get("enemySpawnZones", {})
        eb = f"{ez.get('buildingMinEnemies', 0)}–{ez.get('buildingMaxEnemies', 0)} Z" if ez else ""
        ax.set_title(
            f"{bdata['displayName']} · {fl['code']} ({w:.0f}×{d:.0f}m · {eb})",
            color="#F0EFEA", fontsize=8.2, fontweight="bold", pad=5,
        )

    legend_handles = [
        Line2D([0], [0], color="#D9A426", lw=3.2, label="Außeneingang (D_EXT)"),
        Line2D([0], [0], color="#4D8A62", lw=2.2, ls="--", label="Innentür (D_INT)"),
        Line2D([0], [0], color="#1B9AAA", lw=3.5, label="Schaufenster"),
        Line2D([0], [0], color="#2E86C1", lw=2.6, label="Fenster"),
        Line2D([0], [0], color="#8B5A2B", lw=3.0, label="Vernagelt"),
        Line2D([0], [0], color="#D64545", lw=2.4, ls="--", label="Zerbrochen"),
        Line2D([0], [0], marker="s", color="w", markerfacecolor="#C7382B", markersize=7, label="Med-Loot"),
        Line2D([0], [0], marker="D", color="w", markerfacecolor="#D9A426", markersize=7, label="Supply-Loot"),
        Line2D([0], [0], marker="^", color="w", markerfacecolor="#2D6FA3", markersize=7, label="Tech-Loot"),
    ]
    legend_ncol = 9 if cols >= 3 else 5
    fig.legend(
        handles=legend_handles, loc="lower center", ncol=legend_ncol, frameon=True,
        facecolor="#1E2730", edgecolor="#3C4854", labelcolor="#E8EAEC",
        fontsize=7.3, bbox_to_anchor=(0.5, 0.012 if cols >= 3 else 0.015),
    )

    bottom_margin = 0.048 if cols >= 3 else 0.115
    plt.tight_layout(rect=[0.008, bottom_margin, 0.992, 0.948], h_pad=2.8, w_pad=1.3)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(out_path, dpi=150, facecolor=fig.get_facecolor())
    plt.close(fig)
    print(f"CAD floorplan overview sheet rendered -> {out_path}")


def render_world_map(world_json_path: Path, out_path: Path):
    data = json.loads(world_json_path.read_text(encoding="utf-8"))
    world_size = float(data["worldSizeMeters"])
    tcfg = data["terrain"]
    res = int(tcfg.get("heightmapResolution", 1025))
    max_elev = float(tcfg.get("maxElevationMeters", 16.0))
    bal = data["balancing"]

    fig = plt.figure(figsize=(15.5, 11.2), dpi=160)
    fig.patch.set_facecolor("#12181F")

    gs = fig.add_gridspec(1, 2, width_ratios=[1.0, 0.42], wspace=0.05, left=0.05, right=0.98, top=0.91, bottom=0.06)
    ax = fig.add_subplot(gs[0, 0])
    ax_info = fig.add_subplot(gs[0, 1])
    ax.set_facecolor("#1E262E")
    ax_info.set_facecolor("#182028")
    ax_info.axis("off")

    raid_min = bal["raidDurationSeconds"] / 60.0
    inf_min = bal["infectionTimerSeconds"] / 60.0
    fig.suptitle(
        f"ZSE TAKTIK- & KOORDINATENKARTE (GATE 1) · {data['displayName'].upper()} ({world_size:.0f}m × {world_size:.0f}m)",
        color="#F0EFEA",
        fontsize=14,
        fontweight="bold",
        y=0.965,
    )
    fig.text(
        0.5,
        0.932,
        f"{data.get('subtitle', '')}  |  Raid-Timer: {raid_min:.0f} Min  ·  Infektion: {inf_min:.1f} Min  ·  "
        f"POI-Streaming-Radius: {bal['poiActiveRadiusMeters']:.0f} m  ·  Seed: {data['seed']}",
        ha="center",
        color="#A8B5C0",
        fontsize=9.5,
    )

    # 1. Background terrain (splatmap + elevation hillshade + contour lines)
    splat_path = world_json_path.parent / "terrain_splatmap.png"
    raw_path = world_json_path.parent / "terrain_heightmap.raw"
    heights = None
    if raw_path.exists():
        raw_bytes = raw_path.read_bytes()
        if len(raw_bytes) == res * res * 2:
            heights = (np.frombuffer(raw_bytes, dtype="<u2").reshape((res, res)).astype(np.float64) / 65535.0) * max_elev

    if splat_path.exists():
        # PNG row 0 is North; flipud to match origin='lower' (row 0 = South)
        splat_rgba = np.flipud(np.asarray(Image.open(splat_path).convert("RGBA"), dtype=np.float64)) / 255.0
        # Map R=Asphalt, G=Grass/Moss, B=Concrete/Sidewalk, A=Gravel into ZSE Art Palette colors
        c_asphalt = np.array([0.21, 0.24, 0.27])
        c_grass = np.array([0.22, 0.28, 0.22])
        c_concrete = np.array([0.51, 0.52, 0.49])
        c_gravel = np.array([0.39, 0.36, 0.31])
        bg_rgb = (
            splat_rgba[..., 0:1] * c_asphalt
            + splat_rgba[..., 1:2] * c_grass
            + splat_rgba[..., 2:3] * c_concrete
            + splat_rgba[..., 3:4] * c_gravel
        )
        if heights is not None:
            # Subtle northwest hillshade for topography readability
            step = world_size / (res - 1)
            dz_h, dx_h = np.gradient(heights, step, step)
            shade = np.clip(1.0 + (-dx_h * 0.55 + dz_h * 0.55) * 1.4, 0.78, 1.18)
            bg_rgb = np.clip(bg_rgb * shade[..., None], 0.0, 1.0)
        ax.imshow(bg_rgb, origin="lower", extent=[0, world_size, 0, world_size], interpolation="bilinear", zorder=1)
    elif heights is not None:
        ax.imshow(heights, origin="lower", extent=[0, world_size, 0, world_size], cmap="terrain", alpha=0.55, zorder=1)

    if heights is not None:
        coords = np.linspace(0.0, world_size, res)
        h_min = math.floor(float(heights.min()))
        h_max = math.ceil(float(heights.max()))
        levels = np.arange(h_min, h_max + 0.5, 1.0)
        if len(levels) >= 2:
            cs_lines = ax.contour(
                coords, coords, heights, levels=levels,
                colors="#D8E2DC", linewidths=0.55, alpha=0.35, zorder=2
            )
            ax.clabel(cs_lines, inline=True, fontsize=6.5, fmt="%.0fm", colors="#E2E8E4")

    # 1b. Perimeter hills band (subtle horizon ridge indicator for Gate 1)
    perim_cfg = tcfg.get("perimeterHills", {})
    if perim_cfg.get("enabled"):
        bw = float(perim_cfg.get("bandWidthMeters", 56.0))
        if 0.0 < bw < world_size * 0.45:
            # Outer shaded border strips (top, bottom, left, right)
            border_kw = dict(facecolor="#101814", edgecolor="none", alpha=0.22, zorder=2.1)
            ax.add_patch(patches.Rectangle((0, 0), world_size, bw, **border_kw))
            ax.add_patch(patches.Rectangle((0, world_size - bw), world_size, bw, **border_kw))
            ax.add_patch(patches.Rectangle((0, bw), bw, world_size - 2 * bw, **border_kw))
            ax.add_patch(patches.Rectangle((world_size - bw, bw), bw, world_size - 2 * bw, **border_kw))
            inner_rect = patches.Rectangle(
                (bw, bw), world_size - 2 * bw, world_size - 2 * bw,
                facecolor="none", edgecolor="#8F9E84", lw=1.0, ls=(0, (6, 4)), alpha=0.52, zorder=2.2,
            )
            ax.add_patch(inner_rect)
            ax.text(
                bw + 8, world_size - bw * 0.5,
                f"RANDHÜGEL-ZONE ({bw:.0f}m · +{float(perim_cfg.get('heightMeters', 0.0)):.0f}m)",
                ha="left", va="center", fontsize=6.0, fontweight="bold",
                color="#DCE7D2", alpha=0.92,
                bbox=dict(boxstyle="round,pad=0.16", fc="#101814", ec="#8F9E84", lw=0.6, alpha=0.78),
                zorder=2.7,
            )

    # 1c. Subtle autumn tree canopy & forest-belt layer (forest_edge, park_trees & perimeterHills)
    #     Keeps roads, paved zones, buildings, spawns & exfils 100% clear so tactical readability stays razor-sharp.
    roads_list = data.get("roads", [])
    paved_zones = data.get("pavedZones", [])
    arch_buildings = data.get("archetypeBuildings", [])
    pois_list = data.get("pois", [])
    spawns_list = data.get("playerSpawns", [])
    exfils_list = data.get("exfils", [])
    dressing_zones = data.get("dressingZones", [])
    sector_features = data.get("sectorFeatures") or {}

    def _pt_in_obb_local(px: float, pz: float, cx: float, cz: float, hw: float, hd: float, rot_deg: float) -> bool:
        rad = math.radians(rot_deg)
        c_r, s_r = math.cos(rad), math.sin(rad)
        dx, dz = px - cx, pz - cz
        return abs(dx * c_r - dz * s_r) <= hw and abs(dx * s_r + dz * c_r) <= hd

    def _pt_to_seg_dist(px: float, pz: float, ax_: float, az_: float, bx_: float, bz_: float) -> float:
        abx, abz = bx_ - ax_, bz_ - az_
        ln2 = abx * abx + abz * abz
        if ln2 < 1e-8:
            return math.hypot(px - ax_, pz - az_)
        t = max(0.0, min(1.0, ((px - ax_) * abx + (pz - az_) * abz) / ln2))
        return math.hypot(px - (ax_ + t * abx), pz - (az_ + t * abz))

    def _pt_in_poly_local(px: float, pz: float, poly: list, pad: float = 0.0) -> bool:
        inside = False
        n = len(poly)
        min_d = 1e9
        for i in range(n):
            x1, z1 = float(poly[i][0]), float(poly[i][1])
            x2, z2 = float(poly[(i + 1) % n][0]), float(poly[(i + 1) % n][1])
            if pad > 0.0:
                min_d = min(min_d, _pt_to_seg_dist(px, pz, x1, z1, x2, z2))
            if (z1 > pz) != (z2 > pz):
                denom = z2 - z1
                if abs(denom) > 1e-12 and px < x1 + (pz - z1) * (x2 - x1) / denom:
                    inside = not inside
        return inside or (pad > 0.0 and min_d <= pad)

    def _sidewalk_w(kind: str) -> float:
        return 2.4 if kind == "main_road" else (1.8 if kind == "side_street" else 0.0)

    def _add_polyline_strip(pts: list, half_w: float, facecolor: str, edgecolor: str = "none", lw: float = 0.0, alpha: float = 1.0, zorder: float = 3.5):
        """True-scale world-meter road/sidewalk ribbon with seamless round caps & joins."""
        polys_ = []
        for i in range(len(pts) - 1):
            ax_, az_ = float(pts[i][0]), float(pts[i][1])
            bx_, bz_ = float(pts[i + 1][0]), float(pts[i + 1][1])
            dx_, dz_ = bx_ - ax_, bz_ - az_
            ln = math.hypot(dx_, dz_)
            if ln < 1e-6:
                continue
            nx_, nz_ = -dz_ / ln * half_w, dx_ / ln * half_w
            polys_.append(patches.Polygon([
                (ax_ + nx_, az_ + nz_), (bx_ + nx_, bz_ + nz_),
                (bx_ - nx_, bz_ - nz_), (ax_ - nx_, az_ - nz_),
            ], closed=True))
        for vx_, vz_ in pts:
            polys_.append(patches.Circle((float(vx_), float(vz_)), half_w))
        if polys_:
            ax.add_collection(PatchCollection(polys_, facecolor=facecolor, edgecolor=edgecolor, linewidths=lw, alpha=alpha, zorder=zorder))

    def _is_clear_for_tree(px: float, pz: float) -> bool:
        for road in roads_list:
            hw = float(road["widthMeters"]) * 0.5 + _sidewalk_w(road["kind"]) + 1.4
            pts = road["points"]
            for i in range(len(pts) - 1):
                if _pt_to_seg_dist(px, pz, float(pts[i][0]), float(pts[i][1]), float(pts[i + 1][0]), float(pts[i + 1][1])) < hw:
                    return False
        for pz_item in paved_zones:
            poly = pz_item.get("polygon")
            if poly and len(poly) >= 3:
                if _pt_in_poly_local(px, pz, poly, pad=2.0):
                    return False
            elif _pt_in_obb_local(px, pz, float(pz_item["center"][0]), float(pz_item["center"][1]),
                                  float(pz_item["sizeMeters"][0]) * 0.5 + 2.0, float(pz_item["sizeMeters"][1]) * 0.5 + 2.0,
                                  float(pz_item.get("rotationY", 0.0))):
                return False
        for poi in pois_list:
            if _pt_in_obb_local(px, pz, float(poi["center"][0]), float(poi["center"][1]),
                                float(poi["footprintMeters"][0]) * 0.5 + 3.0, float(poi["footprintMeters"][1]) * 0.5 + 3.0,
                                float(poi.get("rotationY", 0.0))):
                return False
        for ab in arch_buildings:
            if _pt_in_obb_local(px, pz, float(ab["center"][0]), float(ab["center"][1]),
                                float(ab["footprintMeters"][0]) * 0.5 + 2.2, float(ab["footprintMeters"][1]) * 0.5 + 2.2,
                                float(ab.get("rotationY", 0.0))):
                return False
            drv = ab.get("driveway")
            if isinstance(drv, dict) and drv.get("start") and drv.get("end"):
                if _pt_to_seg_dist(px, pz, drv["start"][0], drv["start"][1], drv["end"][0], drv["end"][1]) < float(drv.get("widthMeters", 3.4)) * 0.5 + 1.5:
                    return False
            wlk = ab.get("walkway")
            if isinstance(wlk, dict) and wlk.get("start") and wlk.get("end"):
                if _pt_to_seg_dist(px, pz, wlk["start"][0], wlk["start"][1], wlk["end"][0], wlk["end"][1]) < float(wlk.get("widthMeters", 1.5)) * 0.5 + 1.2:
                    return False
        for mk in spawns_list + exfils_list:
            if math.hypot(px - float(mk["position"][0]), pz - float(mk["position"][1])) < 8.5:
                return False
        for ww in sector_features.get("waterways", []):
            whw = float(ww.get("widthMeters", 32.0)) * 0.5 + 4.0
            wpts = ww["points"]
            for i in range(len(wpts) - 1):
                if _pt_to_seg_dist(px, pz, float(wpts[i][0]), float(wpts[i][1]), float(wpts[i + 1][0]), float(wpts[i + 1][1])) < whw:
                    return False
        for cb in sector_features.get("clarifierBasins", []):
            bcx, bcz = float(cb["center"][0]), float(cb["center"][1])
            if cb.get("kind", "circular") == "circular":
                if math.hypot(px - bcx, pz - bcz) < float(cb.get("radiusMeters", 14.0)) + 4.5:
                    return False
            else:
                sz = cb.get("sizeMeters", [24.0, 14.0])
                if _pt_in_obb_local(px, pz, bcx, bcz, float(sz[0]) * 0.5 + 4.0, float(sz[1]) * 0.5 + 4.0, float(cb.get("rotationY", 0.0))):
                    return False
        for rt in sector_features.get("railTracks", []):
            rhw = float(rt.get("widthMeters", 4.5)) * 0.5 + 4.5
            rpts = rt["points"]
            for i in range(len(rpts) - 1):
                if _pt_to_seg_dist(px, pz, float(rpts[i][0]), float(rpts[i][1]), float(rpts[i + 1][0]), float(rpts[i + 1][1])) < rhw:
                    return False
        for sl in sector_features.get("silos", []):
            if math.hypot(px - float(sl["center"][0]), pz - float(sl["center"][1])) < float(sl.get("radiusMeters", 9.0)) + 5.0:
                return False
        for hp in sector_features.get("helipads", []):
            if math.hypot(px - float(hp["center"][0]), pz - float(hp["center"][1])) < float(hp.get("radiusMeters", 13.0)) + 6.0:
                return False
        return True

    tree_zones = [dz for dz in dressing_zones if dz.get("kind") in {"forest_edge", "park_trees"}]
    perim_bw = float(perim_cfg.get("bandWidthMeters", 56.0)) if perim_cfg.get("enabled") else 0.0
    if tree_zones or perim_bw > 0.0:
        rng = np.random.default_rng(int(data.get("seed", 101)) + 7771)
        forest_palette = ["#2A4230", "#334E36", "#3E5434", "#556134", "#856E34", "#986B31", "#7D4A2C"]
        park_palette = ["#3C5B38", "#586834", "#8F7636", "#A47232", "#8A4F2E", "#9E8742"]
        forest_weights = [0.24, 0.22, 0.16, 0.12, 0.10, 0.09, 0.07]
        park_weights = [0.24, 0.20, 0.20, 0.15, 0.11, 0.10]

        shadow_patches = []
        crown_patches = []
        crown_colors = []

        def _try_add_tree(tx: float, tz: float, r: float, col: str):
            if tx < 3.0 or tx > world_size - 3.0 or tz < 3.0 or tz > world_size - 3.0:
                return
            if not _is_clear_for_tree(tx, tz):
                return
            shadow_patches.append(patches.Circle((tx + 0.9, tz - 0.9), r * 1.05))
            crown_patches.append(patches.Circle((tx, tz), r))
            crown_colors.append(col)

        # Perimeter woodland belt (subtle dense canopy framing the sector horizon)
        if 0.0 < perim_bw < world_size * 0.45:
            # Slightly denser in sector_01 v4 (where forest_edge zones are present)
            has_forest_zones = any(dz.get("kind") == "forest_edge" for dz in tree_zones)
            n_rim = 920 if has_forest_zones else 360
            for _ in range(n_rim):
                side = int(rng.integers(0, 4))
                depth = float(rng.uniform(4.0, perim_bw * 1.06))
                along = float(rng.uniform(4.0, world_size - 4.0))
                if side == 0:
                    tx, tz = along, depth
                elif side == 1:
                    tx, tz = along, world_size - depth
                elif side == 2:
                    tx, tz = depth, along
                else:
                    tx, tz = world_size - depth, along
                r = float(rng.uniform(3.4, 6.2))
                col = forest_palette[int(rng.choice(len(forest_palette), p=forest_weights))]
                _try_add_tree(tx, tz, r, col)

        # Explicit dressing zones: forest_edge & park_trees
        for dz in tree_zones:
            dcx, dcz = float(dz["center"][0]), float(dz["center"][1])
            drad = float(dz.get("radiusMeters", 50.0))
            dens = float(dz.get("density", 0.75))
            is_forest = dz.get("kind") == "forest_edge"
            area_factor = (drad / 60.0) ** 2
            n_pts = int(round((115 if is_forest else 58) * area_factor * dens))
            pal = forest_palette if is_forest else park_palette
            pw_arr = forest_weights if is_forest else park_weights
            for _ in range(min(n_pts, 260)):
                ang = float(rng.uniform(0.0, 2.0 * math.pi))
                rr = drad * math.sqrt(float(rng.uniform(0.0, 1.0)))
                tx, tz = dcx + rr * math.cos(ang), dcz + rr * math.sin(ang)
                r = float(rng.uniform(3.6, 6.4) if is_forest else rng.uniform(2.8, 5.2))
                col = pal[int(rng.choice(len(pal), p=pw_arr))]
                _try_add_tree(tx, tz, r, col)

        if crown_patches:
            ax.add_collection(PatchCollection(shadow_patches, facecolor="#0B110E", edgecolor="none", alpha=0.28, zorder=2.32))
            ax.add_collection(PatchCollection(crown_patches, facecolor=crown_colors, edgecolor="#162018", linewidths=0.35, alpha=0.58, zorder=2.36))

    # 2. Tactical district zones (subtle dashed outline + watermark title)
    for dist in data.get("districts", []):
        dcx, dcz = dist["center"]
        drad = dist["radiusMeters"]
        dcol = dist.get("colorHint", "#8EA4B8")
        circ = patches.Circle(
            (dcx, dcz), drad, facecolor=dcol, edgecolor=dcol,
            alpha=0.07, lw=1.1, ls="--", zorder=2.5
        )
        ax.add_patch(circ)
        circ_edge = patches.Circle(
            (dcx, dcz), drad, facecolor="none", edgecolor=dcol,
            alpha=0.38, lw=1.0, ls=":", zorder=2.6
        )
        ax.add_patch(circ_edge)
        lx, ly = dist.get("labelPos", [dcx, dcz + drad * 0.62])
        ax.text(
            lx, ly,
            dist["name"].upper(),
            ha="center", va="center",
            fontsize=6.8, fontweight="bold", color="#EEF2F5", alpha=0.90,
            bbox=dict(boxstyle="round,pad=0.20", fc="#141C24", ec=dcol, lw=0.75, alpha=0.84),
            zorder=4.75,
        )

    # 2a. Cadastral residential & park parcels (lotPolygon — flush with sidewalk outer edges!)
    lot_count = 0
    for obj in list(arch_buildings) + list(pois_list):
        lpoly = obj.get("lotPolygon")
        if lpoly and len(lpoly) >= 4:
            lot_count += 1
            pts_lp = [(float(p[0]), float(p[1])) for p in lpoly]
            ax.add_patch(patches.Polygon(
                pts_lp, closed=True,
                facecolor="#466B46", edgecolor="none", alpha=0.22, zorder=2.95,
            ))
            ax.add_patch(patches.Polygon(
                pts_lp, closed=True,
                facecolor="none", edgecolor="#E6F1FA", lw=0.92, alpha=0.86, zorder=3.42,
            ))
            gg = obj.get("gardenGate")
            if gg and len(gg) == 2:
                ax.scatter([float(gg[0])], [float(gg[1])], c="#F2CF66", marker="s", s=10.5, edgecolors="#161E26", linewidths=0.45, zorder=3.50)

    # 2b. True-scale concrete sidewalk bands under roads (matches generate_terrain sidewalkW exactly!)
    for road in roads_list:
        rkind = road["kind"]
        sw = _sidewalk_w(rkind)
        if sw > 0.0:
            total_hw = float(road["widthMeters"]) * 0.5 + sw
            _add_polyline_strip(road["points"], total_hw, facecolor="#7F868C", alpha=1.0, zorder=3.12)

    # 2c. Road-flush Paved Zones (true polygons or OBBs — ZERO green sliver to road carriageway!)
    paved_styles = {
        "asphalt": ("#383F46", "#8B95A0"),
        "concrete": ("#777C76", "#C2C7C0"),
    }
    def _edge_is_on_road(a_pt, b_pt) -> bool:
        mx, mz = 0.5 * (a_pt[0] + b_pt[0]), 0.5 * (a_pt[1] + b_pt[1])
        for road in roads_list:
            hw = float(road["widthMeters"]) * 0.5 + 0.65
            rpts = road["points"]
            for i in range(len(rpts) - 1):
                if _pt_to_seg_dist(mx, mz, float(rpts[i][0]), float(rpts[i][1]), float(rpts[i + 1][0]), float(rpts[i + 1][1])) <= hw:
                    return True
        return False

    for pz in paved_zones:
        pcx, pcz = float(pz["center"][0]), float(pz["center"][1])
        pw, pd = float(pz["sizeMeters"][0]), float(pz["sizeMeters"][1])
        prot = float(pz.get("rotationY", 0.0))
        p_fc, p_ec = paved_styles.get(pz.get("surface", "asphalt"), ("#50565D", "#959CA3"))
        raw_poly = pz.get("polygon")
        if raw_poly and len(raw_poly) >= 3:
            p_pts = [(float(p[0]), float(p[1])) for p in raw_poly]
            ax.add_patch(patches.Polygon(
                p_pts, closed=True, facecolor=p_fc, edgecolor="none", alpha=0.96, zorder=3.32,
            ))
            # Draw crisp dashed property fence ONLY along non-road edges when borderFence is enabled
            n_p = len(p_pts)
            for i in range(n_p):
                a_pt, b_pt = p_pts[i], p_pts[(i + 1) % n_p]
                if not _edge_is_on_road(a_pt, b_pt):
                    if pz.get("borderFence", False):
                        ax.plot([a_pt[0], b_pt[0]], [a_pt[1], b_pt[1]], color="#E8EEF3", lw=1.0, ls=(0, (3, 2)), alpha=0.92, zorder=3.44)
                    else:
                        ax.plot([a_pt[0], b_pt[0]], [a_pt[1], b_pt[1]], color=p_ec, lw=0.85, alpha=0.82, zorder=3.44)
        else:
            tf = Affine2D().rotate_deg(-prot).translate(pcx, pcz) + ax.transData
            prect = patches.Rectangle(
                (-pw * 0.5, -pd * 0.5), pw, pd,
                facecolor=p_fc, edgecolor=p_ec, lw=0.9, ls="-", alpha=0.90, zorder=3.32,
            )
            prect.set_transform(tf)
            ax.add_patch(prect)
            p_pts = None

        # Explicit yard / parking lot access driveways cutting cleanly through sidewalk right into carriageway!
        for acc in pz.get("accessDriveways", []):
            st_pt = acc.get("start")
            en_pt = acc.get("end")
            if not (st_pt and en_pt):
                continue
            aw = float(acc.get("widthMeters", 6.0))
            acc_fc = "#2B323A" if pz.get("surface", "asphalt") == "asphalt" else "#868B84"
            _add_polyline_strip([st_pt, en_pt], aw * 0.5, facecolor=acc_fc, edgecolor="#D9A426", lw=0.65, alpha=1.0, zorder=3.64)
            # Clear amber entry arrow pointing from street into the yard/parking lot
            ax.annotate(
                "",
                xy=(float(en_pt[0]), float(en_pt[1])),
                xytext=(float(st_pt[0]), float(st_pt[1])),
                arrowprops=dict(arrowstyle="->,head_width=0.22,head_length=0.28", color="#F5C842", lw=1.35),
                zorder=4.95,
            )

        # Subtle parking stall markings strictly inside open parking_lot area (clipped to polygon & clear of POIs)
        if pz.get("kind") == "parking_lot" and pw >= 16.0 and pd >= 14.0:
            if p_pts:
                xs_p = [pt[0] for pt in p_pts]
                zs_p = [pt[1] for pt in p_pts]
                min_x_p, max_x_p = min(xs_p), max(xs_p)
                min_z_p, max_z_p = min(zs_p), max(zs_p)

                def _stall_ok(x1, z1, x2, z2):
                    for frac in (0.0, 0.5, 1.0):
                        tx, tz = x1 + frac * (x2 - x1), z1 + frac * (z2 - z1)
                        if not _pt_in_poly_local(tx, tz, p_pts, pad=-1.4):
                            return False
                        # keep clear of roads & POI footprints
                        for road in roads_list:
                            hw_r = float(road["widthMeters"]) * 0.5 + 1.2
                            rpts = road["points"]
                            for ri in range(len(rpts) - 1):
                                if _pt_to_seg_dist(tx, tz, float(rpts[ri][0]), float(rpts[ri][1]), float(rpts[ri + 1][0]), float(rpts[ri + 1][1])) < hw_r:
                                    return False
                        for poi in pois_list:
                            if _pt_in_obb_local(tx, tz, float(poi["center"][0]), float(poi["center"][1]),
                                                float(poi["footprintMeters"][0]) * 0.5 + 2.2,
                                                float(poi["footprintMeters"][1]) * 0.5 + 2.2,
                                                float(poi.get("rotationY", 0.0))):
                                return False
                    return True

                stall_w = 3.2
                stall_len = 5.0
                x_cur = min_x_p + 4.0
                while x_cur <= max_x_p - 4.0:
                    # South & North bays + central double row
                    rows = [
                        (min_z_p + 2.6, min_z_p + 2.6 + stall_len),
                        (max_z_p - 5.2, max_z_p - 5.2 - stall_len),
                    ]
                    if max_z_p - min_z_p >= 34.0:
                        mid_z = 0.5 * (min_z_p + max_z_p) - 2.0
                        rows.append((mid_z - stall_len * 0.9, mid_z + stall_len * 0.9))
                    for z0, z1 in rows:
                        if _stall_ok(x_cur, z0, x_cur, z1):
                            ax.plot([x_cur, x_cur], [z0, z1], color="#CFD8E0", lw=0.62, alpha=0.58, zorder=3.32)
                    x_cur += stall_w
            else:
                rad_p = math.radians(prot)
                cp, sp_ = math.cos(rad_p), math.sin(rad_p)

                def _local_to_world(lx_: float, lz_: float):
                    return pcx + lx_ * cp + lz_ * sp_, pcz - lx_ * sp_ + lz_ * cp

                def _seg_clear_of_pois(lx1: float, lz1: float, lx2: float, lz2: float) -> bool:
                    mx, mz = _local_to_world(0.5 * (lx1 + lx2), 0.5 * (lz1 + lz2))
                    for poi in pois_list:
                        if _pt_in_obb_local(mx, mz, float(poi["center"][0]), float(poi["center"][1]),
                                            float(poi["footprintMeters"][0]) * 0.5 + 0.8,
                                            float(poi["footprintMeters"][1]) * 0.5 + 0.8,
                                            float(poi.get("rotationY", 0.0))):
                            return False
                    return True

                stall_w = 2.8
                stall_len = min(4.8, pd * 0.24)
                x_cur = -pw * 0.5 + 2.4
                while x_cur <= pw * 0.5 - 2.2:
                    for z0, z1 in ((pd * 0.5 - 1.2, pd * 0.5 - 1.2 - stall_len), (-pd * 0.5 + 1.2, -pd * 0.5 + 1.2 + stall_len)):
                        if _seg_clear_of_pois(x_cur, z0, x_cur, z1):
                            w1 = _local_to_world(x_cur, z0)
                            w2 = _local_to_world(x_cur, z1)
                            ax.plot([w1[0], w2[0]], [w1[1], w2[1]], color="#CBD4DC", lw=0.65, alpha=0.52, zorder=3.32)
                    x_cur += stall_w

    # 2d. Driveways & walkways (true-scale strips connecting street carriage/sidewalk straight to house!)
    drv_count = 0
    for obj in list(arch_buildings) + list(pois_list):
        drv = obj.get("driveway")
        if isinstance(drv, dict) and drv.get("start") and drv.get("end"):
            drv_count += 1
            _add_polyline_strip(
                [drv["start"], drv["end"]],
                float(drv.get("widthMeters", 3.4)) * 0.5,
                facecolor="#B8C0C7", edgecolor="#48525C", lw=0.35, alpha=1.0, zorder=3.61,
            )
        wlk = obj.get("walkway")
        if isinstance(wlk, dict) and wlk.get("start") and wlk.get("end"):
            _add_polyline_strip(
                [wlk["start"], wlk["end"]],
                float(wlk.get("widthMeters", 1.5)) * 0.5,
                facecolor="#D4DAD9", alpha=1.0, zorder=3.62,
            )

    # 3. True-scale roads & footpaths carriageway layer
    # 2e. Sector-specific macro features (waterways, rail yards, clarifier basins, helipads, silos)
    for ww in sector_features.get("waterways", []):
        wpts = ww["points"]
        whw = float(ww.get("widthMeters", 32.0)) * 0.5
        _add_polyline_strip(wpts, whw + 3.2, facecolor="#3A453B", alpha=0.88, zorder=3.02)
        _add_polyline_strip(wpts, whw, facecolor="#1B3C50", alpha=0.96, zorder=3.06)
        _add_polyline_strip(wpts, whw * 0.62, facecolor="#24506A", alpha=0.65, zorder=3.08)
        arr_w = np.array(wpts, dtype=np.float64)
        ax.plot(arr_w[:, 0], arr_w[:, 1], color="#6FA4BE", lw=0.65, ls=(0, (6, 8)), alpha=0.45, zorder=3.10)

    for rt in sector_features.get("railTracks", []):
        rpts = rt["points"]
        rhw = float(rt.get("widthMeters", 4.6)) * 0.5
        _add_polyline_strip(rpts, rhw + 1.4, facecolor="#47443E", alpha=0.92, zorder=3.22)
        arr_r = np.array(rpts, dtype=np.float64)
        ax.plot(arr_r[:, 0], arr_r[:, 1], color="#2C2B29", lw=2.2, ls=(0, (1.5, 2.2)), alpha=0.82, zorder=3.26)
        for side_sign in (-0.85, 0.85):
            offs = []
            for ri in range(len(rpts)):
                p0 = rpts[max(0, ri - 1)]
                p1 = rpts[min(len(rpts) - 1, ri + 1)]
                dx_, dz_ = float(p1[0]) - float(p0[0]), float(p1[1]) - float(p0[1])
                ln = math.hypot(dx_, dz_) or 1.0
                offs.append((float(rpts[ri][0]) - dz_ / ln * side_sign, float(rpts[ri][1]) + dx_ / ln * side_sign))
            arr_o = np.array(offs, dtype=np.float64)
            ax.plot(arr_o[:, 0], arr_o[:, 1], color="#A6B2BD", lw=0.72, alpha=0.88, zorder=3.28)

    for cb in sector_features.get("clarifierBasins", []):
        bcx, bcz = float(cb["center"][0]), float(cb["center"][1])
        if cb.get("kind", "circular") == "circular":
            br = float(cb.get("radiusMeters", 14.0))
            ax.add_patch(patches.Circle((bcx, bcz), br + 1.4, facecolor="#8E948E", edgecolor="#3A403C", lw=0.9, alpha=0.95, zorder=3.48))
            ax.add_patch(patches.Circle((bcx, bcz), br, facecolor="#244B52", edgecolor="#5E7B80", lw=0.8, alpha=0.96, zorder=3.50))
            ax.add_patch(patches.Circle((bcx, bcz), br * 0.62, facecolor="none", edgecolor="#56858D", lw=0.55, ls=":", alpha=0.55, zorder=3.51))
            ax.add_patch(patches.Circle((bcx, bcz), 2.2, facecolor="#A6ACA6", edgecolor="#2E3538", lw=0.7, zorder=3.53))
            ang = math.radians(float(cb.get("bridgeAngleDeg", 35.0)))
            ax.plot([bcx - br * math.cos(ang), bcx + br * math.cos(ang)], [bcz - br * math.sin(ang), bcz + br * math.sin(ang)], color="#C6CDD2", lw=1.6, zorder=3.54)
        else:
            bw_c, bd_c = float(cb["sizeMeters"][0]), float(cb["sizeMeters"][1])
            brot = float(cb.get("rotationY", 0.0))
            tf_c = Affine2D().rotate_deg(-brot).translate(bcx, bcz) + ax.transData
            outer_c = patches.Rectangle((-bw_c * 0.5 - 1.0, -bd_c * 0.5 - 1.0), bw_c + 2.0, bd_c + 2.0, facecolor="#8E948E", edgecolor="#3A403C", lw=0.85, zorder=3.48)
            inner_c = patches.Rectangle((-bw_c * 0.5, -bd_c * 0.5), bw_c, bd_c, facecolor="#274E55", edgecolor="#5E7B80", lw=0.75, zorder=3.50)
            outer_c.set_transform(tf_c)
            inner_c.set_transform(tf_c)
            ax.add_patch(outer_c)
            ax.add_patch(inner_c)

    for hp in sector_features.get("helipads", []):
        hcx, hcz = float(hp["center"][0]), float(hp["center"][1])
        hr = float(hp.get("radiusMeters", 13.0))
        ax.add_patch(patches.Circle((hcx, hcz), hr, facecolor="#5D646B", edgecolor="#B7C0C8", lw=1.1, alpha=0.96, zorder=3.70))
        ax.add_patch(patches.Circle((hcx, hcz), hr * 0.72, facecolor="none", edgecolor="#E6B83A", lw=1.4, alpha=0.92, zorder=3.72))
        ax.text(hcx, hcz, "H", ha="center", va="center", fontsize=11.0, fontweight="bold", color="#F5CF5A", zorder=3.74)

    for road in roads_list:
        pts = road["points"]
        hw = float(road["widthMeters"]) * 0.5
        rkind = road["kind"]
        if rkind == "highway":
            _add_polyline_strip(pts, hw + 1.4, facecolor="#4B525A", alpha=0.95, zorder=3.61)
            _add_polyline_strip(pts, hw, facecolor="#20262D", alpha=1.0, zorder=3.63)
            arr_pts = np.array(pts, dtype=np.float64)
            ax.plot(arr_pts[:, 0], arr_pts[:, 1], color="#D9A426", lw=1.15, alpha=0.85, zorder=3.68)
        elif rkind == "main_road":
            _add_polyline_strip(pts, hw, facecolor="#252B32", alpha=1.0, zorder=3.60)
            arr_pts = np.array(pts, dtype=np.float64)
            ax.plot(arr_pts[:, 0], arr_pts[:, 1], color="#A8B2BC", lw=0.45, ls=(0, (5, 6)), alpha=0.38, zorder=3.65)
        elif rkind == "side_street":
            _add_polyline_strip(pts, hw, facecolor="#30363E", alpha=1.0, zorder=3.58)
        elif rkind == "plaza":
            _add_polyline_strip(pts, hw, facecolor="#7C7E77", alpha=1.0, zorder=3.55)
        elif rkind == "alley":
            _add_polyline_strip(pts, hw, facecolor="#626560", alpha=1.0, zorder=3.56)
        else:  # footpath
            _add_polyline_strip(pts, hw, facecolor="#8A7A5E", alpha=1.0, zorder=3.52)
            arr_pts = np.array(pts, dtype=np.float64)
            ax.plot(arr_pts[:, 0], arr_pts[:, 1], color="#CFC1A6", lw=0.55, ls="--", alpha=0.55, zorder=3.54)

    # Bridges, freight railcars, industrial silos & overhead pipe bridges
    for br in sector_features.get("bridges", []):
        st_b, en_b = br["start"], br["end"]
        bw_b = float(br.get("widthMeters", 9.0))
        _add_polyline_strip([st_b, en_b], bw_b * 0.5 + 1.0, facecolor="#9AA1A8", edgecolor="#1A2229", lw=0.8, alpha=0.98, zorder=3.80)
        _add_polyline_strip([st_b, en_b], bw_b * 0.5, facecolor="#384048", alpha=0.98, zorder=3.82)

    car_colors = {"boxcar": ("#8C3F33", "#D8A49B"), "tanker": ("#4A5E6E", "#B2C4D4"), "flatbed": ("#6D5C43", "#C7B89E")}
    for rc in sector_features.get("railCars", []):
        rcx, rcz = float(rc["center"][0]), float(rc["center"][1])
        rcl = float(rc.get("lengthMeters", 14.0))
        rcw = float(rc.get("widthMeters", 3.2))
        rrot = float(rc.get("rotationY", 0.0))
        cfc, cec = car_colors.get(rc.get("kind", "boxcar"), ("#7A4A3E", "#D0B4A8"))
        tf_rc = Affine2D().rotate_deg(-rrot).translate(rcx, rcz) + ax.transData
        sh_rc = patches.Rectangle((-rcw * 0.5 + 0.6, -rcl * 0.5 - 0.6), rcw, rcl, facecolor="#0B1014", edgecolor="none", alpha=0.45, zorder=4.35)
        bx_rc = patches.Rectangle((-rcw * 0.5, -rcl * 0.5), rcw, rcl, facecolor=cfc, edgecolor=cec, lw=0.65, alpha=0.95, zorder=4.42)
        sh_rc.set_transform(tf_rc)
        bx_rc.set_transform(tf_rc)
        ax.add_patch(sh_rc)
        ax.add_patch(bx_rc)

    for sl in sector_features.get("silos", []):
        scx, scz = float(sl["center"][0]), float(sl["center"][1])
        sr = float(sl.get("radiusMeters", 8.5))
        ax.add_patch(patches.Circle((scx + 1.2, scz - 1.2), sr, facecolor="#0C1116", edgecolor="none", alpha=0.42, zorder=4.48))
        ax.add_patch(patches.Circle((scx, scz), sr, facecolor="#8C97A1", edgecolor="#DCE4EC", lw=1.0, alpha=0.96, zorder=4.68))
        ax.add_patch(patches.Circle((scx, scz), sr * 0.45, facecolor="#A8B3BC", edgecolor="#48535C", lw=0.65, alpha=0.90, zorder=4.70))

    for pb in sector_features.get("pipeBridges", []):
        ppts = pb["points"]
        pw_b = float(pb.get("widthMeters", 3.6))
        _add_polyline_strip(ppts, pw_b * 0.5, facecolor="#5D7080", edgecolor="#D9A426", lw=0.75, alpha=0.86, zorder=5.35)
        arr_pb = np.array(ppts, dtype=np.float64)
        ax.plot(arr_pb[:, 0], arr_pb[:, 1], color="#E6EEF5", lw=0.8, ls=(0, (3, 2)), alpha=0.85, zorder=5.38)

    # 3b. Walkable archetype buildings (Pipeline v4 — exact oriented footprints + crisp ridge lines)
    arch_counts = {"residential": 0, "mfh": 0, "utility": 0}
    for ab in arch_buildings:
        acx, acz = float(ab["center"][0]), float(ab["center"][1])
        afw, afd = float(ab["footprintMeters"][0]), float(ab["footprintMeters"][1])
        arot = float(ab.get("rotationY", 0.0))
        aid_low = str(ab.get("archetypeId", "")).lower()
        lot_low = str(ab.get("lotType", "")).lower()
        is_gable = False
        if "mfh" in aid_low or "main_street" in lot_low:
            afc, aec, ridge_c = "#9E9072", "#F0E8D4", "#6E634D"
            arch_counts["mfh"] += 1
        elif "garage" in aid_low or "shed" in aid_low or "schuppen" in aid_low or lot_low in {"garage_annex", "garden_shed"}:
            afc, aec, ridge_c = "#61717E", "#CBD6E0", "#424F5A"
            arch_counts["utility"] += 1
        else:
            afc, aec, ridge_c = "#B8734F", "#F5E2D4", "#7C4327"
            arch_counts["residential"] += 1
            is_gable = "bungalow" not in aid_low

        atf = Affine2D().rotate_deg(-arot).translate(acx, acz) + ax.transData
        shadow_rect = patches.Rectangle(
            (-afw * 0.5 + 0.85, -afd * 0.5 - 0.85), afw, afd,
            facecolor="#0E1419", edgecolor="none", alpha=0.42, zorder=4.45,
        )
        shadow_rect.set_transform(atf)
        ax.add_patch(shadow_rect)

        arect = patches.Rectangle(
            (-afw * 0.5, -afd * 0.5), afw, afd,
            facecolor=afc, edgecolor=aec, lw=0.82, alpha=0.93, zorder=4.6,
        )
        arect.set_transform(atf)
        ax.add_patch(arect)

        if is_gable:
            if afw >= afd:
                ridge = Line2D([-afw * 0.46, afw * 0.46], [0.0, 0.0], color=ridge_c, lw=0.75, alpha=0.78, zorder=4.65)
            else:
                ridge = Line2D([0.0, 0.0], [-afd * 0.46, afd * 0.46], color=ridge_c, lw=0.75, alpha=0.78, zorder=4.65)
            ridge.set_transform(atf)
            ax.add_line(ridge)

    # 4. Exact oriented POI footprints + numbered badges
    poi_rows_main = []
    poi_rows_sec = []
    for idx, poi in enumerate(data.get("pois", []), start=1):
        cx, cz = float(poi["center"][0]), float(poi["center"][1])
        fw, fd = float(poi["footprintMeters"][0]), float(poi["footprintMeters"][1])
        rot = float(poi.get("rotationY", 0.0))
        is_main = poi["tier"] == "main"
        is_med = bool(poi.get("antidoteEligible"))

        if is_main:
            fc = "#C7382B" if is_med else "#D9A426"
            ec = "#FFF5D6"
            lw = 1.8
            poi_rows_main.append((idx, poi))
        else:
            fc = "#9C3F38" if is_med else "#5B738A"
            ec = "#DCE4EC"
            lw = 1.2
            poi_rows_sec.append((idx, poi))

        rect = patches.Rectangle((-fw * 0.5, -fd * 0.5), fw, fd, facecolor=fc, edgecolor=ec, lw=lw, alpha=0.88, zorder=5)
        rect.set_transform(Affine2D().rotate_deg(-rot).translate(cx, cz) + ax.transData)
        ax.add_patch(rect)

        tag = f"M{idx}" if is_main else f"S{idx}"
        ax.text(
            cx, cz, tag,
            ha="center", va="center",
            fontsize=7.3 if is_main else 6.4,
            fontweight="bold",
            color="#11161C" if (is_main and not is_med) else "#FFFFFF",
            zorder=6.5,
        )
        # Compact label (smart offset so it never collides with nearby exfils)
        short_name = poi["name"].split("(")[0].strip()
        lbl_off = poi.get("labelOffset", [0.0, -(max(fw, fd) * 0.5 + 6.5)])
        va_align = "top" if lbl_off[1] <= 0 else "bottom"
        ax.text(
            cx + lbl_off[0], cz + lbl_off[1],
            short_name,
            ha="center", va=va_align,
            fontsize=6.1 if is_main else 5.4,
            fontweight="bold" if is_main else "normal",
            color="#FFFDF7" if is_main else "#D8E1E8",
            bbox=dict(boxstyle="round,pad=0.12", fc="#11171E", ec=fc, lw=0.6, alpha=0.88),
            zorder=6.8,
        )

    # 4b. Storytelling vignettes (Pipeline v4 — tactical marker rings + short codes)
    vignettes = data.get("storytellingVignettes", [])
    vig_styles = {
        "evac_traffic_jam": ("#E6A835", "STAU"),
        "quarantine_roadblock": ("#DF5B49", "SPERRE"),
        "triage_medical": ("#D84B72", "TRIAGE"),
        "commercial_yard": ("#5B9BD5", "HOF"),
        "survivor_camp": ("#56B870", "CAMP"),
    }
    vig_counts = {}
    for vig in vignettes:
        vcx, vcz = float(vig["center"][0]), float(vig["center"][1])
        vrad = float(vig.get("radiusMeters", 8.0))
        vcat = vig.get("category", "")
        vcol, vcode = vig_styles.get(vcat, ("#A8B5C0", "SZENE"))
        vig_counts[vcat] = vig_counts.get(vcat, 0) + 1

        vring = patches.Circle(
            (vcx, vcz), vrad,
            facecolor=vcol, edgecolor=vcol, alpha=0.09, lw=0.9, ls=(0, (3, 2)), zorder=4.8,
        )
        ax.add_patch(vring)
        voutline = patches.Circle(
            (vcx, vcz), vrad,
            facecolor="none", edgecolor=vcol, alpha=0.62, lw=0.85, ls="--", zorder=4.9,
        )
        ax.add_patch(voutline)
        ax.text(
            vcx, vcz, vcode,
            ha="center", va="center", fontsize=4.2, fontweight="bold", color="#FFFFFF",
            bbox=dict(boxstyle="round,pad=0.09", fc="#111820", ec=vcol, lw=0.55, alpha=0.82),
            zorder=7.2,
        )

    # 5. Exfil zones (Quiet vs Loud + alarm ring)
    for idx, ex in enumerate(data.get("exfils", []), start=1):
        exx, exz = float(ex["position"][0]), float(ex["position"][1])
        is_loud = ex["kind"] == "loud_early"
        if is_loud:
            alarm_r = float(ex.get("alarmNoiseRadiusMeters", 55.0))
            ring = patches.Circle((exx, exz), alarm_r, facecolor="#C7382B", edgecolor="#E65A4B", alpha=0.10, lw=1.2, ls="--", zorder=4.2)
            ax.add_patch(ring)
            ax.scatter([exx], [exz], c="#E8533F", marker="D", s=110, edgecolors="#FFF5D6", linewidths=1.3, zorder=8)
            lbl = f"LAUT-EXFIL {idx}\n(Alarm {alarm_r:.0f}m)"
            ec_col = "#E8533F"
        else:
            ax.scatter([exx], [exz], c="#2EB872", marker="s", s=105, edgecolors="#FFFFFF", linewidths=1.3, zorder=8)
            lbl = f"RUHIG-EXFIL {idx}"
            ec_col = "#2EB872"
        ex_off = ex.get("labelOffset")
        if ex_off:
            ox, oy = float(ex_off[0]), float(ex_off[1])
        else:
            ox, oy = 0.0, (14.0 if exz < world_size - 55 else -16.0)
        ax.text(
            exx + ox, exz + oy, lbl,
            ha="center", va="center", fontsize=6.4, fontweight="bold", color="#FFFFFF",
            bbox=dict(boxstyle="round,pad=0.16", fc="#141C24", ec=ec_col, lw=0.9, alpha=0.92),
            zorder=8.5,
        )

    # 6. Player Spawns
    for idx, sp in enumerate(data.get("playerSpawns", []), start=1):
        sx, sz = float(sp["position"][0]), float(sp["position"][1])
        ax.scatter([sx], [sz], c="#38BDF8", marker="^", s=105, edgecolors="#0F172A", linewidths=1.1, zorder=8.2)
        offset_y = 12.0 if sz < world_size - 45 else -13.0
        ax.text(
            sx, sz + offset_y, f"SPAWN {idx}",
            ha="center", va="center", fontsize=6.2, fontweight="bold", color="#E0F2FE",
            bbox=dict(boxstyle="round,pad=0.13", fc="#0E2233", ec="#38BDF8", lw=0.8, alpha=0.88),
            zorder=8.6,
        )

    # Grid, North arrow, Scale bar
    ax.set_xlim(0, world_size)
    ax.set_ylim(0, world_size)
    ax.set_aspect("equal")
    ticks = np.arange(0, world_size + 1, 100)
    ax.set_xticks(ticks)
    ax.set_yticks(ticks)
    ax.grid(color="#FFFFFF", alpha=0.14, lw=0.6, ls=":")
    ax.set_xlabel("West → Ost (Meter)", color="#B8C4CE", fontsize=9)
    ax.set_ylabel("Süd → Nord (Meter)", color="#B8C4CE", fontsize=9)
    ax.tick_params(colors="#9AA7B2", labelsize=8)
    for spine in ax.spines.values():
        spine.set_color("#3C4854")

    # Scale bar (100m) bottom-left
    sb_x, sb_y = 22, 18
    ax.plot([sb_x, sb_x + 100], [sb_y, sb_y], color="#F0EFEA", lw=3.2, zorder=9)
    ax.plot([sb_x, sb_x + 50], [sb_y, sb_y], color="#D9A426", lw=3.2, zorder=9.1)
    ax.text(sb_x + 50, sb_y + 7, "0       50      100 m", ha="center", va="bottom", color="#F0EFEA", fontsize=7.5, fontweight="bold",
            bbox=dict(boxstyle="round,pad=0.15", fc="#12181F", ec="none", alpha=0.75), zorder=9.2)

    # North arrow top-right
    na_x, na_y = world_size - 26, world_size - 42
    ax.annotate("", xy=(na_x, na_y + 26), xytext=(na_x, na_y),
                arrowprops=dict(arrowstyle="->,head_width=0.35,head_length=0.45", color="#D9A426", lw=2.4), zorder=9.2)
    ax.text(na_x, na_y + 29, "N", ha="center", va="bottom", color="#D9A426", fontsize=10, fontweight="bold", zorder=9.2)

    # Right Info / Legend Panel
    has_v4 = bool(arch_buildings or paved_zones or vignettes)
    s_scale = 0.86 if has_v4 else 1.0
    y_cur = 0.975
    ax_info.text(0.04, y_cur, "SEKTOR-BRIEFING & LEGENDE", color="#D9A426", fontsize=10.2 if has_v4 else 10.5, fontweight="bold", va="top")
    y_cur -= 0.032 * s_scale

    legend_items = [
        ("#D9A426", "s", "Haupt-POI (begehbar / High Loot)"),
        ("#C7382B", "s", "Medizin-/Gegenmittel-POI"),
        ("#5B738A", "s", "Neben-POI (Zwischen-Loot/Deckung)"),
    ]
    if arch_buildings:
        legend_items.extend([
            ("#B97A57", "s", f"Wohn-Archetyp: EFH/RH/DH ({arch_counts['residential']})"),
            ("#9C8F70", "s", f"MFH-Eckhaus ({arch_counts['mfh']})"),
            ("#5F6E7A", "s", f"Garage / Schuppen ({arch_counts['utility']})"),
        ])
    if paved_zones:
        acc_total = sum(len(pz.get("accessDriveways", [])) for pz in paved_zones)
        legend_items.append(("#777C76", "s", f"Straßenbündige Hof-/Parkfläche ({len(paved_zones)}, {acc_total} Zufahrten →)"))
    if lot_count > 0:
        legend_items.append(("#466B46", "s", f"Grundstücksgrenze / Parzelle ({lot_count})"))
    if drv_count > 0:
        legend_items.append(("#B8C0C7", "s", f"Einfahrt / Zugangsweg ({drv_count})"))
    if sector_features.get("waterways"):
        legend_items.append(("#24506A", "s", "Quarantäne-Fluss & Brücken"))
    if sector_features.get("clarifierBasins"):
        legend_items.append(("#244B52", "o", f"Klärbecken / Becken-Anlage ({len(sector_features['clarifierBasins'])})"))
    if sector_features.get("railTracks"):
        legend_items.append(("#8C3F33", "s", f"Gleisfeld ({len(sector_features['railTracks'])} Gleise, {len(sector_features.get('railCars', []))} Waggons)"))
    if sector_features.get("silos"):
        legend_items.append(("#8C97A1", "o", f"Industrie-Silos ({len(sector_features['silos'])}) & Rohrbrücken"))
    if sector_features.get("helipads"):
        legend_items.append(("#E6B83A", "o", "Klinik-Helipad (Not-Exfil)"))
    legend_items.extend([
        ("#38BDF8", "^", "Player-Spawn (mind. 180m zu Ruhig-Exfil)"),
        ("#2EB872", "s", "Ruhige Rand-Extraktion (leise)"),
        ("#E8533F", "D", "Laute Kurz-Extraktion (+ Alarm-Radius)"),
    ])
    for col, mkr, txt in legend_items:
        ec_l = "#C9D4DC" if col == "#3E5C3E" else "#FFF"
        ax_info.scatter([0.07], [y_cur - 0.007], c=col, marker=mkr, s=40 if has_v4 else 52, edgecolors=ec_l, linewidths=0.7, transform=ax_info.transAxes)
        ax_info.text(0.12, y_cur, txt, color="#DCE3E8", fontsize=7.2 if has_v4 else 8.0, va="top", transform=ax_info.transAxes)
        y_cur -= 0.022 if has_v4 else 0.029

    y_cur -= 0.012 * s_scale
    ax_info.text(0.04, y_cur, f"HAUPT-POIs ({len(poi_rows_main)})", color="#D9A426", fontsize=8.8 if has_v4 else 9.2, fontweight="bold", va="top", transform=ax_info.transAxes)
    y_cur -= 0.024 if has_v4 else 0.028
    for idx, poi in poi_rows_main:
        med_tag = " [ANTIDOT]" if poi.get("antidoteEligible") else ""
        fl_tag = f"{poi.get('floorsPlanned', 2)}G" if poi.get("walkableInterior") else "Freifläche"
        line = f"M{idx}: {poi['name']} ({fl_tag}){med_tag}"
        sub = f"     Loot: {poi['lootFocus']} · Gegner: {poi['enemyBudget']['min']}–{poi['enemyBudget']['max']}"
        ax_info.text(0.04, y_cur, line, color="#F4F6F8", fontsize=7.4 if has_v4 else 7.9, fontweight="bold", va="top", transform=ax_info.transAxes)
        y_cur -= 0.019 if has_v4 else 0.022
        ax_info.text(0.04, y_cur, sub, color="#9AA8B5", fontsize=6.8 if has_v4 else 7.2, va="top", transform=ax_info.transAxes)
        y_cur -= 0.023 if has_v4 else 0.027

    y_cur -= 0.008
    ax_info.text(0.04, y_cur, f"NEBEN-POIs ({len(poi_rows_sec)})", color="#8FA8BF", fontsize=8.6 if has_v4 else 9.0, fontweight="bold", va="top", transform=ax_info.transAxes)
    y_cur -= 0.023 if has_v4 else 0.026
    for idx, poi in poi_rows_sec:
        med_tag = " [ANTIDOT]" if poi.get("antidoteEligible") else ""
        fl_tag = f"{poi.get('floorsPlanned', 1)}G" if poi.get("walkableInterior") else "Außen-POI"
        line = f"S{idx}: {poi['name']} ({fl_tag}){med_tag}"
        ax_info.text(0.04, y_cur, line, color="#D5DEE6", fontsize=7.1 if has_v4 else 7.5, va="top", transform=ax_info.transAxes)
        y_cur -= 0.020 if has_v4 else 0.023

    if vignettes:
        y_cur -= 0.008
        ax_info.text(0.04, y_cur, f"STORYTELLING-VIGNETTEN ({len(vignettes)})", color="#E6A835", fontsize=8.2, fontweight="bold", va="top", transform=ax_info.transAxes)
        y_cur -= 0.019
        vig_labels = [
            ("evac_traffic_jam", "STAU", "Evakuierungs-Stau"),
            ("quarantine_roadblock", "SPERRE", "Quarantäne-Sperre"),
            ("triage_medical", "TRIAGE", "Triage / Rettung"),
            ("commercial_yard", "HOF", "Gewerbe-/Ladehof"),
            ("survivor_camp", "CAMP", "Überlebenden-Camp"),
        ]
        for cat_key, code, desc in vig_labels:
            cnt = vig_counts.get(cat_key, 0)
            if cnt > 0:
                vcol = vig_styles[cat_key][0]
                ax_info.text(0.05, y_cur, f"• [{code}] {desc}: {cnt}", color=vcol, fontsize=6.9, va="top", transform=ax_info.transAxes)
                y_cur -= 0.0175

    y_cur -= 0.010
    ax_info.text(0.04, y_cur, "EXTRAKTIONEN", color="#2EB872", fontsize=8.6 if has_v4 else 9.0, fontweight="bold", va="top", transform=ax_info.transAxes)
    y_cur -= 0.023 if has_v4 else 0.026
    for idx, ex in enumerate(data.get("exfils", []), start=1):
        kind_lbl = "LAUT" if ex["kind"] == "loud_early" else "RUHIG"
        c = "#F28B7D" if ex["kind"] == "loud_early" else "#7CE0AC"
        line = f"{idx}. [{kind_lbl}] {ex['name']} ({ex['countdownSeconds']:.0f}s)"
        ax_info.text(0.04, y_cur, line, color=c, fontsize=7.1 if has_v4 else 7.5, va="top", transform=ax_info.transAxes)
        y_cur -= 0.020 if has_v4 else 0.024

    y_cur -= 0.010
    horde = bal.get("hordeSpawnConfig", {})
    ax_info.text(0.04, y_cur, "GROSS-MAP-BALANCING", color="#D9A426", fontsize=8.4 if has_v4 else 8.8, fontweight="bold", va="top", transform=ax_info.transAxes)
    y_cur -= 0.022 if has_v4 else 0.025
    bal_lines = [
        f"• Raid-Dauer: {raid_min:.0f} Min · Infektion: {bal['infectionTimerSeconds']:.0f}s ({inf_min:.1f} Min)",
        f"• Noise-Skala: ×{bal.get('noiseScaleMultiplier', 1.0):.2f} · POI-Streaming: {bal['poiActiveRadiusMeters']:.0f} m",
        f"• Random-Horden: alle {horde.get('minIntervalSeconds', 240):.0f}–{horde.get('maxIntervalSeconds', 420):.0f}s ({horde.get('minSize', 4)}–{horde.get('maxSize', 7)} Zombies)",
    ]
    if has_v4:
        bal_lines.append(f"• Pipeline v4: {len(arch_buildings)} Archetyp-Gebäude · 0 Fake-Füllhäuser")
    for bl in bal_lines:
        ax_info.text(0.04, y_cur, bl, color="#B8C4CE", fontsize=6.9 if has_v4 else 7.3, va="top", transform=ax_info.transAxes)
        y_cur -= 0.019 if has_v4 else 0.023

    out_path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(out_path, dpi=160, facecolor=fig.get_facecolor())
    plt.close(fig)
    print(f"World coordinate map rendered -> {out_path}")


if __name__ == "__main__":
    if len(sys.argv) >= 5 and sys.argv[1] == "--sheet":
        out_path = Path(sys.argv[2])
        sheet_title = sys.argv[3]
        b_paths = [Path(p) for p in sys.argv[4:]]
        render_floorplan_sheet(b_paths, sheet_title, out_path)
        sys.exit(0)
    if len(sys.argv) < 3:
        print("Usage: python Tools/WorldGen/render_previews.py <world_master.json | building.json> <output.png>")
        print("       python Tools/WorldGen/render_previews.py --sheet <output.png> <title> <b1.json> [b2.json ...]")
        sys.exit(2)
    in_path = Path(sys.argv[1])
    out_path = Path(sys.argv[2])
    payload = json.loads(in_path.read_text(encoding="utf-8"))
    if "pois" in payload and "worldSizeMeters" in payload:
        render_world_map(in_path, out_path)
    else:
        render_building(in_path, out_path)
