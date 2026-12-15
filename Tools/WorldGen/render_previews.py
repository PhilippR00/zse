"""
ZSE WorldGen — 2D Architectural CAD Floorplan Renderer
Generates a clean, color-coded architectural blueprint PNG for visual sign-off (Gate 2)
directly from a validated building_*.json file.

Usage:
  python Tools/WorldGen/render_previews.py <path/to/building.json> <output.png>
"""

import json
import sys
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import matplotlib.patches as patches
from matplotlib.lines import Line2D


ROOM_COLORS = {
    "pharmacy_sales": "#DCE8E2",
    "pharmacy_backroom": "#E8DCD8",
    "pharmacy_storage": "#E6DFCE",
    "stairwell": "#D7DCE2",
    "corridor": "#E4E6E8",
    "clinic_exam": "#DCE5EC",
    "office_archive": "#E4DFEA",
    "living_quarter": "#EAE2D3",
}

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
    elif kind == "RAILING":
        ax.plot([x1, x2], [y1, y2], color="#C0392B", lw=2.2, ls=":", zorder=7)


def render_building(json_path: Path, out_path: Path):
    data = json.loads(json_path.read_text(encoding="utf-8"))
    w = int(data["gridWidth"])
    d = int(data["gridDepth"])
    cs = float(data["gridCellSizeMeters"])
    floors = data["floors"]
    rooms_meta = data["rooms"]

    fig, axes = plt.subplots(1, len(floors), figsize=(7.4 * len(floors), 7.8), dpi=160)
    if len(floors) == 1:
        axes = [axes]
    fig.patch.set_facecolor("#161E26")

    fig.suptitle(
        f"ZSE CAD-Grundriss · {data['displayName']} ({w*cs:.0f}m × {d*cs:.0f}m · Grid {cs:.0f}m · Geschosshöhe {data['floorHeightMeters']:.1f}m)",
        color="#F0EFEA",
        fontsize=13.5,
        fontweight="bold",
        y=0.97,
    )

    for ax, fl in zip(axes, floors):
        ax.set_facecolor("#212932")
        tiles = fl["tiles"]
        rgrid = fl["roomGrid"]

        # Map openings
        omap = {}
        for op in fl.get("openings", []):
            x, z, dr, kind = int(op["x"]), int(op["z"]), op["dir"], op["kind"]
            omap[(x, z, dr)] = kind
            dx, dz = DIRS[dr]
            nx, nz = x + dx, z + dz
            if 0 <= nx < w and 0 <= nz < d and kind in {"D_INT", "OPEN"}:
                omap[(nx, nz, OPPOSITE[dr])] = kind

        # 1. Draw cells
        room_centroids = {}
        for z in range(d):
            for x in range(w):
                t = tiles[z][x]
                rid = rgrid[z][x]
                if t == "SOLID":
                    rect = patches.Rectangle((x * cs, z * cs), cs, cs, facecolor="#4A525A", edgecolor="#2C3238", hatch="///", lw=0.8, zorder=2)
                    ax.add_patch(rect)
                elif t == "STAIR_VOID":
                    rect = patches.Rectangle((x * cs, z * cs), cs, cs, facecolor="#2C343D", edgecolor="#56616C", hatch="xxx", lw=0.8, zorder=2)
                    ax.add_patch(rect)
                elif t != "0":
                    fc = ROOM_COLORS.get(rid, "#E0E0DC")
                    rect = patches.Rectangle((x * cs, z * cs), cs, cs, facecolor=fc, edgecolor="#B8BDC2", lw=0.6, zorder=2)
                    ax.add_patch(rect)
                    if rid:
                        room_centroids.setdefault(rid, []).append((x * cs + cs * 0.5, z * cs + cs * 0.5))

                # Draw stair treads on STAIR_RUN tiles
                if t.startswith("STAIR_RUN"):
                    for step in range(4):
                        sx = x * cs + step * (cs / 4.0)
                        ax.plot([sx, sx], [z * cs + 0.15, (z + 1) * cs - 0.15], color="#5B6570", lw=1.0, zorder=3)

        # Draw stair arrow
        for st in data.get("stairs", []):
            if st["fromFloor"] == fl["floorIndex"]:
                c0 = st["runCells"][0]
                c1 = st["runCells"][-1]
                ax.annotate(
                    "",
                    xy=((c1[0] + 0.9) * cs, (c1[1] + 0.5) * cs),
                    xytext=((c0[0] + 0.1) * cs, (c0[1] + 0.5) * cs),
                    arrowprops=dict(arrowstyle="->,head_width=0.35,head_length=0.45", color="#1E272E", lw=2.2),
                    zorder=5,
                )
                ax.text(
                    ((c0[0] + c1[0] + 1) * 0.5) * cs,
                    (c0[1] + 0.78) * cs,
                    "TREPPE HOCH → 1.OG (30°)",
                    ha="center",
                    va="center",
                    fontsize=7.3,
                    fontweight="bold",
                    color="#161E26",
                    bbox=dict(boxstyle="round,pad=0.15", fc="#FFFDF7", ec="none", alpha=0.85),
                    zorder=6,
                )
            elif st["toFloor"] == fl["floorIndex"]:
                c0 = st["runCells"][0]
                c1 = st["runCells"][-1]
                ax.text(
                    ((c0[0] + c1[0] + 1) * 0.5) * cs,
                    (c0[1] + 0.5) * cs,
                    "LUFTRAUM\nTREPPE",
                    ha="center",
                    va="center",
                    fontsize=7.5,
                    fontweight="bold",
                    color="#CFD6DC",
                    zorder=6,
                )
                tx, tz = st["topLandingCell"]
                ax.text(
                    (tx + 0.5) * cs,
                    (tz + 0.5) * cs,
                    "PODEST\n↑ ANKUNFT",
                    ha="center",
                    va="center",
                    fontsize=6.8,
                    fontweight="bold",
                    color="#1E272E",
                    zorder=6,
                )

        # 2. Draw walls (exterior & interior)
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
                        ax.plot([p1[0], p2[0]], [p1[1], p2[1]], color="#161E26", lw=4.8, solid_capstyle="projecting", zorder=4)
                    else:
                        n_t = tiles[nz][nx]
                        n_rid = rgrid[nz][nx]
                        if (t == "STAIR_VOID" and n_t != "STAIR_VOID") or (n_t == "STAIR_VOID" and t != "STAIR_VOID"):
                            # Wall/railing around stairwell opening
                            if omap.get((x, z, dr)) == "RAILING" or omap.get((nx, nz, OPPOSITE[dr])) == "RAILING":
                                continue
                            # Allow arrival from STAIR_VOID(run end) onto STAIR_TOP
                            if {t, n_t} == {"STAIR_VOID", "STAIR_TOP"}:
                                continue
                            ax.plot([p1[0], p2[0]], [p1[1], p2[1]], color="#2C353F", lw=2.8, zorder=4)
                        elif t != "SOLID" and n_t != "SOLID" and rid != n_rid:
                            ax.plot([p1[0], p2[0]], [p1[1], p2[1]], color="#2C353F", lw=2.6, zorder=4)
                        elif (t == "SOLID") != (n_t == "SOLID"):
                            ax.plot([p1[0], p2[0]], [p1[1], p2[1]], color="#2C353F", lw=3.0, zorder=4)

        # 3. Draw openings on top of walls
        for op in fl.get("openings", []):
            p1, p2 = edge_coords(int(op["x"]), int(op["z"]), op["dir"], cs)
            draw_opening(ax, p1, p2, op["kind"])
            if op["kind"] == "D_EXT" and op.get("label"):
                mx, my = (p1[0] + p2[0]) * 0.5, (p1[1] + p2[1]) * 0.5
                dx, dy = DIRS[op["dir"]]
                ax.text(
                    mx + dx * 0.85,
                    my + dy * 0.85,
                    op["label"],
                    ha="center",
                    va="center",
                    fontsize=7.2,
                    fontweight="bold",
                    color="#161E26",
                    bbox=dict(boxstyle="round,pad=0.22", fc="#D9A426", ec="#161E26", lw=0.8),
                    rotation=90 if op["dir"] in {"W", "E"} else 0,
                    zorder=9,
                )

        # 4. Draw room labels cleanly near top of room (avoids colliding with center anchors)
        for rid, pts in room_centroids.items():
            if rid == "stairwell":
                continue
            cx = sum(p[0] for p in pts) / len(pts)
            top_y = max(p[1] for p in pts) + cs * 0.18
            lbl = rooms_meta[rid]["label"]
            area = len(pts) * cs * cs
            ax.text(
                cx,
                top_y,
                f"{lbl} ({area:.0f} m²)",
                ha="center",
                va="center",
                fontsize=7.8,
                fontweight="bold",
                color="#1E272E",
                bbox=dict(boxstyle="round,pad=0.18", fc="#FFFFFF", ec="#9AA7B2", lw=0.5, alpha=0.88),
                zorder=8,
            )

        # 5. Draw anchors (Loot & Zombies)
        for anc in fl.get("anchors", []):
            ax_m = (anc["x"] + 0.5) * cs
            az_m = (anc["z"] + 0.5) * cs
            col, marker, _ = ANCHOR_STYLES.get(anc["kind"], ("#333333", "o", anc["kind"]))
            ax.scatter([ax_m], [az_m], c=col, marker=marker, s=75, edgecolors="#FFFFFF", linewidths=1.0, zorder=10)
            ax.text(
                ax_m,
                az_m - 0.55,
                anc.get("label", ""),
                ha="center",
                va="top",
                fontsize=6.4,
                fontweight="bold",
                color=col,
                bbox=dict(boxstyle="round,pad=0.12", fc="#FFFFFF", ec=col, lw=0.5, alpha=0.9),
                zorder=11,
            )

        # Street & orientation hints
        ax.text(-1.55, d * cs * 0.5, "← LINDENSTRASSE (WESTEN / HAUPTSTRASSE)", rotation=90, ha="center", va="center", color="#D9A426", fontsize=8.2, fontweight="bold")
        ax.text(w * cs * 0.5, d * cs + 1.45, "NORDGASSE (LIEFERZUGANG)", ha="center", va="center", color="#B8C4CE", fontsize=8.0, fontweight="bold")

        ax.set_title(fl["label"], color="#F0EFEA", fontsize=11, fontweight="bold", pad=12)
        ax.set_xlim(-2.2, w * cs + 1.4)
        ax.set_ylim(-1.4, d * cs + 2.1)
        ax.set_aspect("equal")
        ax.set_xlabel("Meter (West → Ost)", color="#B8C4CE", fontsize=8.5)
        ax.set_ylabel("Meter (Süd → Nord)", color="#B8C4CE", fontsize=8.5)
        ax.tick_params(colors="#9AA7B2", labelsize=8)
        for spine in ax.spines.values():
            spine.set_color("#3C4854")

    # Shared legend at bottom
    legend_handles = [
        Line2D([0], [0], color="#D9A426", lw=3.5, label="Außeneingang (D_EXT)"),
        Line2D([0], [0], color="#4D8A62", lw=2.5, ls="--", label="Innentür (D_INT)"),
        Line2D([0], [0], color="#1B9AAA", lw=4.0, label="Schaufenster (WIN_SHOP)"),
        Line2D([0], [0], color="#2E86C1", lw=3.0, label="Fenster (WIN)"),
        Line2D([0], [0], color="#8B5A2B", lw=3.5, label="Vernageltes Fenster"),
        Line2D([0], [0], color="#C0392B", lw=2.2, ls=":", label="Treppengeländer"),
        Line2D([0], [0], marker="s", color="w", markerfacecolor="#C7382B", markersize=8, label="Med-Loot"),
        Line2D([0], [0], marker="D", color="w", markerfacecolor="#D9A426", markersize=8, label="Supply-Loot"),
        Line2D([0], [0], marker="^", color="w", markerfacecolor="#2D6FA3", markersize=8, label="Tech-Loot"),
        Line2D([0], [0], marker="o", color="w", markerfacecolor="#4A6B46", markersize=8, label="Walker-Spawn"),
        Line2D([0], [0], marker="P", color="w", markerfacecolor="#8E2A5C", markersize=8, label="Runner-Spawn"),
    ]
    fig.legend(
        handles=legend_handles,
        loc="lower center",
        ncol=6,
        frameon=True,
        facecolor="#1E2730",
        edgecolor="#3C4854",
        labelcolor="#E8EAEC",
        fontsize=7.8,
        bbox_to_anchor=(0.5, 0.015),
    )

    plt.tight_layout(rect=[0.01, 0.11, 0.99, 0.93])
    out_path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(out_path, dpi=160, facecolor=fig.get_facecolor())
    plt.close(fig)
    print(f"CAD floorplan rendered -> {out_path}")


if __name__ == "__main__":
    if len(sys.argv) < 3:
        print("Usage: python Tools/WorldGen/render_previews.py <building.json> <output.png>")
        sys.exit(2)
    render_building(Path(sys.argv[1]), Path(sys.argv[2]))
