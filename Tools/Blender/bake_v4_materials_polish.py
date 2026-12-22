"""
ZSE Environment-Pipeline v4 Polish Material Baker (Strictly Export-Free)
=======================================================================
Pure Blender 5.0 Cycles + NumPy baker (zero PIL dependency, ZERO mesh exports!).
Uses helpers from Tools/Blender/env_v4_baker.py to bake 10 seamlessly tileable
2K PBR architectural & ground material sets (2048x2048) onto:
  Assets/_Project/Art/Textures/V4/Architecture/

Each set produces:
  - <name>_Albedo.png   (sRGB)
  - <name>_Normal.png   (Non-Color, Tangent-Space OpenGL +X/+Y/+Z)
  - <name>_MaskMap.png  (Linear RGBA: R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness)

Seamlessness guarantee:
  - All 3D relief geometry is wrapped periodically across the 2.0 x 2.0 tile bounds.
  - All shader noises/Voronoi patterns use 4D torus-mapped periodic coordinates derived
    from world (x, y) over [0, 2] x [0, 2], guaranteeing zero edge seams in X and Y.
  - Per-element variation (stone tint, weathering, roughness) is baked via the
    'StoneVar' vertex color attribute so joined BVH meshes stay ultra-fast in Cycles.

Usage (Blender 5.0 CLI):
  blender --background --python Tools/Blender/bake_v4_materials_polish.py -- [options]
    --size 2048                 Output texture resolution (default 2048)
    --ao-samples 10             Cycles AO ray samples (default 10)
    --only name1,name2          Comma-separated subset of material names to bake
    --contact-sheet <path>      Optional PNG path for 2x2-tiled PBR inspection sheet
    --contact-sheet-only        Skip baking and only build the contact sheet from disk
"""

import argparse
import math
import os
import random
import sys
import time

import bpy
import numpy as np

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
DEFAULT_OUT_DIR = os.path.join(
    REPO_ROOT, "Assets", "_Project", "Art", "Textures", "V4", "Architecture"
)

if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import env_v4_baker as baker  # noqa: E402

TILE_SIZE = 2.0  # 2m x 2m canonical high-poly relief patch mapped to UV [0..1]x[0..1]
WRAP_PAD = 0.42  # Periodic wrap margin beyond [0, TILE_SIZE] for seamless bevels & AO


# ---------------------------------------------------------------------------
# Color & Fast Mesh Building Utilities
# ---------------------------------------------------------------------------

def srgb_to_lin(c):
    if c <= 0.04045:
        return c / 12.92
    return ((c + 0.055) / 1.055) ** 2.4


def rgb_srgb(hex_or_tuple):
    if isinstance(hex_or_tuple, str):
        h = hex_or_tuple.lstrip("#")
        r = int(h[0:2], 16) / 255.0
        g = int(h[2:4], 16) / 255.0
        b = int(h[4:6], 16) / 255.0
        return (srgb_to_lin(r), srgb_to_lin(g), srgb_to_lin(b), 1.0)
    return (
        srgb_to_lin(hex_or_tuple[0]),
        srgb_to_lin(hex_or_tuple[1]),
        srgb_to_lin(hex_or_tuple[2]),
        1.0,
    )


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def lerp(a, b, t):
    return a + (b - a) * t


def smoothstep(edge0, edge1, x):
    t = clamp((x - edge0) / max(1e-8, edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def make_bake_plane(name="BakeLowQuad", size=TILE_SIZE):
    mesh = bpy.data.meshes.new(name + "_Mesh")
    verts = [
        (0.0, 0.0, 0.0),
        (size, 0.0, 0.0),
        (size, size, 0.0),
        (0.0, size, 0.0),
    ]
    faces = [(0, 1, 2, 3)]
    mesh.from_pydata(verts, [], faces)
    uv_layer = mesh.uv_layers.new(name="UVMap")
    uvs = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
    for li, uv in enumerate(uvs):
        uv_layer.data[li].uv = uv
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


class MeshBuilder:
    """Fast pure-Python mesh accumulator supporting per-vertex 'StoneVar' RGBA data."""

    def __init__(self, mat_index=0):
        self.verts = []
        self.faces = []
        self.vcols = []  # per-vertex RGBA (r, g, b, a)
        self.f_mats = []  # per-face material index
        self.default_mat = mat_index

    def add_vert(self, x, y, z, col=(0.5, 0.5, 0.5, 1.0)):
        idx = len(self.verts)
        self.verts.append((float(x), float(y), float(z)))
        self.vcols.append((float(col[0]), float(col[1]), float(col[2]), float(col[3])))
        return idx

    def add_face(self, idxs, mat_idx=None):
        self.faces.append(tuple(idxs))
        self.f_mats.append(self.default_mat if mat_idx is None else int(mat_idx))

    def _emit_wrapped_prism(self, base_pts, z_bot, z_top, top_scale=0.92, col=(0.5, 0.5, 0.5, 1.0),
                            mat_idx=None, crown_jitter=0.0, crown_fn=None):
        """Extrudes a 2D convex CCW polygon into a 3D beveled prism."""
        n = len(base_pts)
        if n < 3:
            return
        cx = sum(p[0] for p in base_pts) / n
        cy = sum(p[1] for p in base_pts) / n

        b_ids = []
        t_ids = []
        for (px, py) in base_pts:
            b_ids.append(self.add_vert(px, py, z_bot, col))
            tx = cx + (px - cx) * top_scale
            ty = cy + (py - cy) * top_scale
            tz = z_top + (crown_fn(tx, ty) if crown_fn else 0.0)
            t_ids.append(self.add_vert(tx, ty, tz, col))

        for i in range(n):
            j = (i + 1) % n
            self.add_face((b_ids[i], b_ids[j], t_ids[j], t_ids[i]), mat_idx)

        if crown_jitter > 0.0 or crown_fn is not None:
            cz = z_top + crown_jitter + (crown_fn(cx, cy) if crown_fn else 0.0)
            c_id = self.add_vert(cx, cy, cz, col)
            for i in range(n):
                j = (i + 1) % n
                self.add_face((t_ids[i], t_ids[j], c_id), mat_idx)
        else:
            self.add_face(t_ids, mat_idx)

    def add_poly_prism_periodic(self, pts, z_bot, z_top, top_scale=0.92, col=(0.5, 0.5, 0.5, 1.0),
                                mat_idx=None, crown_jitter=0.0, crown_fn=None, wrap=True):
        """Emits a beveled polygon prism plus periodic copies overlapping [-WRAP_PAD, TILE+WRAP_PAD]."""
        xs = [p[0] for p in pts]
        ys = [p[1] for p in pts]
        minx, maxx = min(xs), max(xs)
        miny, maxy = min(ys), max(ys)
        shifts = (-TILE_SIZE, 0.0, TILE_SIZE) if wrap else (0.0,)
        lo = -WRAP_PAD
        hi = TILE_SIZE + WRAP_PAD
        for dx in shifts:
            if maxx + dx < lo or minx + dx > hi:
                continue
            for dy in shifts:
                if maxy + dy < lo or miny + dy > hi:
                    continue
                spts = [(p[0] + dx, p[1] + dy) for p in pts]
                self._emit_wrapped_prism(
                    spts, z_bot, z_top, top_scale=top_scale, col=col,
                    mat_idx=mat_idx, crown_jitter=crown_jitter, crown_fn=crown_fn,
                )

    def add_box_periodic(self, x0, y0, x1, y1, z_bot, z_top, bevel_xy=0.008, bevel_z=0.006,
                         col=(0.5, 0.5, 0.5, 1.0), mat_idx=None, wrap=True,
                         sub_x=1, sub_y=1, disp_fn=None, rot_rad=0.0, center_xy=None):
        """Emits a beveled axis-aligned or rotated box with optional subdivided displaced top."""
        cx = (x0 + x1) * 0.5 if center_xy is None else center_xy[0]
        cy = (y0 + y1) * 0.5 if center_xy is None else center_xy[1]
        hx = (x1 - x0) * 0.5
        hy = (y1 - y0) * 0.5
        bx = min(bevel_xy, hx * 0.35)
        by = min(bevel_xy, hy * 0.35)
        bz = min(bevel_z, max(0.0, (z_top - z_bot) * 0.45))
        cr = math.cos(rot_rad)
        sr = math.sin(rot_rad)

        def xf(lx, ly, dx, dy):
            return (cx + lx * cr - ly * sr + dx, cy + lx * sr + ly * cr + dy)

        rad = math.hypot(hx, hy)
        shifts = (-TILE_SIZE, 0.0, TILE_SIZE) if wrap else (0.0,)
        lo = -WRAP_PAD
        hi = TILE_SIZE + WRAP_PAD

        for dx in shifts:
            if cx + rad + dx < lo or cx - rad + dx > hi:
                continue
            for dy in shifts:
                if cy + rad + dy < lo or cy - rad + dy > hi:
                    continue
                if sub_x <= 1 and sub_y <= 1 and disp_fn is None:
                    bpts = [
                        xf(-hx, -hy, dx, dy),
                        xf(hx, -hy, dx, dy),
                        xf(hx, hy, dx, dy),
                        xf(-hx, hy, dx, dy),
                    ]
                    tpts = [
                        xf(-(hx - bx), -(hy - by), dx, dy),
                        xf(hx - bx, -(hy - by), dx, dy),
                        xf(hx - bx, hy - by, dx, dy),
                        xf(-(hx - bx), hy - by, dx, dy),
                    ]
                    b_ids = [self.add_vert(p[0], p[1], z_bot, col) for p in bpts]
                    m_ids = [self.add_vert(p[0], p[1], z_top - bz, col) for p in bpts]
                    t_ids = [self.add_vert(p[0], p[1], z_top, col) for p in tpts]
                    for i in range(4):
                        j = (i + 1) % 4
                        self.add_face((b_ids[i], b_ids[j], m_ids[j], m_ids[i]), mat_idx)
                        self.add_face((m_ids[i], m_ids[j], t_ids[j], t_ids[i]), mat_idx)
                    self.add_face(t_ids, mat_idx)
                else:
                    # Subdivided top grid with skirt down to z_bot
                    nx = max(1, sub_x)
                    ny = max(1, sub_y)
                    top_grid = []
                    for iy in range(ny + 1):
                        vy = iy / ny
                        ly = lerp(-(hy - by), hy - by, vy)
                        row = []
                        for ix in range(nx + 1):
                            vx = ix / nx
                            lx = lerp(-(hx - bx), hx - bx, vx)
                            wx, wy = xf(lx, ly, dx, dy)
                            dz = disp_fn(wx, wy, vx, vy) if disp_fn else 0.0
                            row.append(self.add_vert(wx, wy, z_top + dz, col))
                        top_grid.append(row)
                    for iy in range(ny):
                        for ix in range(nx):
                            a = top_grid[iy][ix]
                            b = top_grid[iy][ix + 1]
                            c = top_grid[iy + 1][ix + 1]
                            d = top_grid[iy + 1][ix]
                            self.add_face((a, b, c, d), mat_idx)

                    # Perimeter ring (bottom + shoulder) matching grid border count
                    ring_top = (
                        [top_grid[0][ix] for ix in range(nx)]
                        + [top_grid[iy][nx] for iy in range(ny)]
                        + [top_grid[ny][ix] for ix in range(nx, 0, -1)]
                        + [top_grid[iy][0] for iy in range(ny, 0, -1)]
                    )
                    ring_local = (
                        [(lerp(-hx, hx, ix / nx), -hy) for ix in range(nx)]
                        + [(hx, lerp(-hy, hy, iy / ny)) for iy in range(ny)]
                        + [(lerp(hx, -hx, ix / nx), hy) for ix in range(nx)]
                        + [(-hx, lerp(hy, -hy, iy / ny)) for iy in range(ny)]
                    )
                    ring_mid = []
                    ring_bot = []
                    for (lx, ly) in ring_local:
                        wx, wy = xf(lx, ly, dx, dy)
                        dz_e = (disp_fn(wx, wy, 0.0, 0.0) * 0.35) if disp_fn else 0.0
                        ring_mid.append(self.add_vert(wx, wy, z_top - bz + dz_e, col))
                        ring_bot.append(self.add_vert(wx, wy, z_bot, col))
                    rn = len(ring_top)
                    for i in range(rn):
                        j = (i + 1) % rn
                        self.add_face((ring_bot[i], ring_bot[j], ring_mid[j], ring_mid[i]), mat_idx)
                        self.add_face((ring_mid[i], ring_mid[j], ring_top[j], ring_top[i]), mat_idx)

    def add_profile_extrusion_y(self, profile_xz, y0, y1, col=(0.5, 0.5, 0.5, 1.0),
                                mat_idx=None, sub_y=1, disp_fn=None, cap_ends=False):
        """Extrudes an open XZ polyline (ordered left->right) along Y from y0 to y1."""
        ny = max(1, sub_y)
        nx = len(profile_xz)
        grid = []
        for iy in range(ny + 1):
            vy = iy / ny
            wy = lerp(y0, y1, vy)
            row = []
            for (px, pz) in profile_xz:
                dz = disp_fn(px, wy) if disp_fn else 0.0
                row.append(self.add_vert(px, wy, pz + dz, col))
            grid.append(row)
        for iy in range(ny):
            for ix in range(nx - 1):
                a = grid[iy][ix]
                b = grid[iy][ix + 1]
                c = grid[iy + 1][ix + 1]
                d = grid[iy + 1][ix]
                self.add_face((a, b, c, d), mat_idx)
        if cap_ends and nx >= 3:
            self.add_face(grid[0], mat_idx)
            self.add_face(list(reversed(grid[-1])), mat_idx)

    def add_cylinder_periodic(self, cx, cy, z_bot, z_top, r_bot, r_top, segs=10,
                              col=(0.5, 0.5, 0.5, 1.0), mat_idx=None, wrap=True):
        shifts = (-TILE_SIZE, 0.0, TILE_SIZE) if wrap else (0.0,)
        lo = -WRAP_PAD
        hi = TILE_SIZE + WRAP_PAD
        rmax = max(r_bot, r_top)
        for dx in shifts:
            if cx + rmax + dx < lo or cx - rmax + dx > hi:
                continue
            for dy in shifts:
                if cy + rmax + dy < lo or cy - rmax + dy > hi:
                    continue
                b_ids = []
                t_ids = []
                for s in range(segs):
                    ang = (2.0 * math.pi * s) / segs
                    ca, sa = math.cos(ang), math.sin(ang)
                    b_ids.append(self.add_vert(cx + dx + ca * r_bot, cy + dy + sa * r_bot, z_bot, col))
                    t_ids.append(self.add_vert(cx + dx + ca * r_top, cy + dy + sa * r_top, z_top, col))
                for s in range(segs):
                    sn = (s + 1) % segs
                    self.add_face((b_ids[s], b_ids[sn], t_ids[sn], t_ids[s]), mat_idx)
                self.add_face(t_ids, mat_idx)

    def add_rock_periodic(self, cx, cy, cz, rx, ry, rz, yaw, pitch, roll,
                          col=(0.5, 0.5, 0.5, 1.0), mat_idx=None, angular=True,
                          rng=None, wrap=True):
        """Adds a low-poly 3D rounded pebble (roof gravel) or sharp angular ballast stone."""
        # Base octahedron-ring or perturbed icosphere-like 14-vert stone
        local_pts = [
            (0.0, 0.0, 1.0),
            (0.0, 0.0, -1.0),
        ]
        n_ring = 6 if angular else 8
        for zi, zlev in enumerate((-0.34, 0.36)):
            rad_mul = 0.90 if zi == 0 else 0.86
            phase = 0.0 if zi == 0 else (math.pi / n_ring)
            for i in range(n_ring):
                a = phase + (2.0 * math.pi * i) / n_ring
                jit = 1.0
                if rng is not None:
                    jit = rng.uniform(0.72, 1.24) if angular else rng.uniform(0.86, 1.12)
                local_pts.append((math.cos(a) * rad_mul * jit, math.sin(a) * rad_mul * jit, zlev + (rng.uniform(-0.14, 0.14) if (rng and angular) else 0.0)))

        cyaw, syaw = math.cos(yaw), math.sin(yaw)
        cp, sp = math.cos(pitch), math.sin(pitch)
        cr, sr = math.cos(roll), math.sin(roll)

        def xform(px, py, pz):
            x, y, z = px * rx, py * ry, pz * rz
            # Roll (X)
            y1 = y * cr - z * sr
            z1 = y * sr + z * cr
            # Pitch (Y)
            x2 = x * cp + z1 * sp
            z2 = -x * sp + z1 * cp
            # Yaw (Z)
            x3 = x2 * cyaw - y1 * syaw
            y3 = x2 * syaw + y1 * cyaw
            return (x3, y3, z2)

        tpts = [xform(p[0], p[1], p[2]) for p in local_pts]
        bound = max(rx, ry) * 1.35
        shifts = (-TILE_SIZE, 0.0, TILE_SIZE) if wrap else (0.0,)
        lo = -WRAP_PAD
        hi = TILE_SIZE + WRAP_PAD

        # Face topology
        r0 = 2
        r1 = 2 + n_ring
        topo = []
        for i in range(n_ring):
            inext = (i + 1) % n_ring
            topo.append((1, r0 + inext, r0 + i))          # bottom cap
            topo.append((0, r1 + i, r1 + inext))          # top cap
            topo.append((r0 + i, r0 + inext, r1 + i))     # side tri A
            topo.append((r0 + inext, r1 + inext, r1 + i)) # side tri B

        for dx in shifts:
            if cx + bound + dx < lo or cx - bound + dx > hi:
                continue
            for dy in shifts:
                if cy + bound + dy < lo or cy - bound + dy > hi:
                    continue
                ids = [self.add_vert(cx + dx + p[0], cy + dy + p[1], cz + p[2], col) for p in tpts]
                for f in topo:
                    self.add_face((ids[f[0]], ids[f[1]], ids[f[2]]), mat_idx)

    def add_base_slab(self, z_top=0.006, col=(0.5, 0.5, 0.5, 1.0), mat_idx=None,
                      sub=1, disp_fn=None, pad=WRAP_PAD):
        """Adds the underlying flat or displaced mortar/bitumen/soil bed covering the wrapped area."""
        lo = -pad
        hi = TILE_SIZE + pad
        n = max(1, sub)
        grid = []
        for iy in range(n + 1):
            y = lerp(lo, hi, iy / n)
            row = []
            for ix in range(n + 1):
                x = lerp(lo, hi, ix / n)
                dz = disp_fn(x, y) if disp_fn else 0.0
                row.append(self.add_vert(x, y, z_top + dz, col))
            grid.append(row)
        for iy in range(n):
            for ix in range(n):
                self.add_face((grid[iy][ix], grid[iy][ix + 1], grid[iy + 1][ix + 1], grid[iy + 1][ix]), mat_idx)

    def build_object(self, name, materials, smooth=False):
        mesh = bpy.data.meshes.new(name + "_Mesh")
        mesh.from_pydata(self.verts, [], self.faces)
        for m in materials:
            mesh.materials.append(m)
        if self.f_mats:
            mesh.polygons.foreach_set("material_index", self.f_mats)
        if smooth:
            mesh.polygons.foreach_set("use_smooth", [True] * len(self.faces))
        # Set 'StoneVar' vertex color attribute (Blender 5.0 FLOAT_COLOR API)
        ca = mesh.color_attributes.new(name="StoneVar", type="FLOAT_COLOR", domain="POINT")
        flat_cols = np.asarray(self.vcols, dtype=np.float32).ravel()
        ca.data.foreach_set("color", flat_cols)
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        return obj


# ---------------------------------------------------------------------------
# Periodic 4D Torus Shader Node Helpers (100% Seamless in X and Y!)
# ---------------------------------------------------------------------------

def add_periodic_4d_coords(nt, freq_x=4.0, freq_y=4.0, z_freq=0.0, phase_x=0.0, phase_y=0.0):
    """
    Maps world (x, y) on [0, TILE_SIZE]^2 to a seamless 4D torus:
      Vector = (cos(theta_x)*rx, sin(theta_x)*rx, cos(theta_y)*ry + z*z_freq)
      W      = sin(theta_y)*ry
    where rx = freq_x / (2*pi) and ry = freq_y / (2*pi).
    Returns (vec_socket, w_socket).
    """
    geom = nt.nodes.new("ShaderNodeNewGeometry")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom.outputs["Position"], sep.inputs["Vector"])

    two_pi_over_tile = (2.0 * math.pi) / TILE_SIZE
    rx = freq_x / (2.0 * math.pi)
    ry = freq_y / (2.0 * math.pi)

    def _angle_node(src_sock, phase):
        mul = nt.nodes.new("ShaderNodeMath")
        mul.operation = "MULTIPLY"
        mul.inputs[1].default_value = two_pi_over_tile
        nt.links.new(src_sock, mul.inputs[0])
        if abs(phase) > 1e-6:
            add = nt.nodes.new("ShaderNodeMath")
            add.operation = "ADD"
            add.inputs[1].default_value = phase
            nt.links.new(mul.outputs["Value"], add.inputs[0])
            return add.outputs["Value"]
        return mul.outputs["Value"]

    tx = _angle_node(sep.outputs["X"], phase_x)
    ty = _angle_node(sep.outputs["Y"], phase_y)

    def _trig_scaled(ang_sock, op, scale):
        tr = nt.nodes.new("ShaderNodeMath")
        tr.operation = op
        nt.links.new(ang_sock, tr.inputs[0])
        sc = nt.nodes.new("ShaderNodeMath")
        sc.operation = "MULTIPLY"
        sc.inputs[1].default_value = scale
        nt.links.new(tr.outputs["Value"], sc.inputs[0])
        return sc.outputs["Value"]

    vx = _trig_scaled(tx, "COSINE", rx)
    vy = _trig_scaled(tx, "SINE", rx)
    vz = _trig_scaled(ty, "COSINE", ry)
    vw = _trig_scaled(ty, "SINE", ry)

    if abs(z_freq) > 1e-6:
        zm = nt.nodes.new("ShaderNodeMath")
        zm.operation = "MULTIPLY"
        zm.inputs[1].default_value = z_freq
        nt.links.new(sep.outputs["Z"], zm.inputs[0])
        za = nt.nodes.new("ShaderNodeMath")
        za.operation = "ADD"
        nt.links.new(vz, za.inputs[0])
        nt.links.new(zm.outputs["Value"], za.inputs[1])
        vz = za.outputs["Value"]

    comb = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(vx, comb.inputs["X"])
    nt.links.new(vy, comb.inputs["Y"])
    nt.links.new(vz, comb.inputs["Z"])
    return comb.outputs["Vector"], vw


def add_periodic_noise_4d(nt, freq_x=4.0, freq_y=4.0, detail=6.0, roughness=0.58,
                          distortion=0.0, z_freq=0.0, phase_x=0.0, phase_y=0.0):
    vec, w = add_periodic_4d_coords(nt, freq_x, freq_y, z_freq=z_freq, phase_x=phase_x, phase_y=phase_y)
    ns = nt.nodes.new("ShaderNodeTexNoise")
    ns.noise_dimensions = "4D"
    ns.inputs["Scale"].default_value = 1.0
    ns.inputs["Detail"].default_value = detail
    ns.inputs["Roughness"].default_value = roughness
    ns.inputs["Distortion"].default_value = distortion
    nt.links.new(vec, ns.inputs["Vector"])
    nt.links.new(w, ns.inputs["W"])
    return ns.outputs["Fac"]


def add_periodic_voronoi_4d(nt, freq_x=8.0, freq_y=8.0, randomness=0.92,
                            feature="F1", phase_x=0.0, phase_y=0.0):
    vec, w = add_periodic_4d_coords(nt, freq_x, freq_y, phase_x=phase_x, phase_y=phase_y)
    vor = nt.nodes.new("ShaderNodeTexVoronoi")
    vor.voronoi_dimensions = "4D"
    vor.feature = feature
    vor.inputs["Scale"].default_value = 1.0
    vor.inputs["Randomness"].default_value = randomness
    nt.links.new(vec, vor.inputs["Vector"])
    nt.links.new(w, vor.inputs["W"])
    return vor


def mix_rgba(nt, fac, col_a, col_b, blend_type="MIX"):
    """Blender 5.0 ShaderNodeMix RGBA helper (sockets: [0]=Fac, [6]=A, [7]=B, out[2]=Result)."""
    mx = nt.nodes.new("ShaderNodeMix")
    mx.data_type = "RGBA"
    mx.blend_type = blend_type
    if isinstance(fac, (int, float)):
        mx.inputs[0].default_value = float(fac)
    else:
        nt.links.new(fac, mx.inputs[0])
    if isinstance(col_a, (tuple, list)):
        mx.inputs[6].default_value = tuple(col_a)
    else:
        nt.links.new(col_a, mx.inputs[6])
    if isinstance(col_b, (tuple, list)):
        mx.inputs[7].default_value = tuple(col_b)
    else:
        nt.links.new(col_b, mx.inputs[7])
    return mx.outputs[2]


def mix_val(nt, fac, a, b):
    mx = nt.nodes.new("ShaderNodeMix")
    mx.data_type = "FLOAT"
    if isinstance(fac, (int, float)):
        mx.inputs[0].default_value = float(fac)
    else:
        nt.links.new(fac, mx.inputs[0])
    if isinstance(a, (int, float)):
        mx.inputs[2].default_value = float(a)
    else:
        nt.links.new(a, mx.inputs[2])
    if isinstance(b, (int, float)):
        mx.inputs[3].default_value = float(b)
    else:
        nt.links.new(b, mx.inputs[3])
    return mx.outputs[0]


def val_ramp(nt, fac_sock, stops):
    """Creates ColorRamp with list of (pos, rgba_or_float)."""
    rmp = nt.nodes.new("ShaderNodeValToRGB")
    cr = rmp.color_ramp
    # Reuse default 2 stops
    first_pos, first_val = stops[0]
    last_pos, last_val = stops[-1]
    cr.elements[0].position = first_pos
    cr.elements[0].color = (first_val, first_val, first_val, 1.0) if isinstance(first_val, (int, float)) else first_val
    cr.elements[1].position = last_pos
    cr.elements[1].color = (last_val, last_val, last_val, 1.0) if isinstance(last_val, (int, float)) else last_val
    for pos, val in stops[1:-1]:
        el = cr.elements.new(pos)
        el.color = (val, val, val, 1.0) if isinstance(val, (int, float)) else val
    nt.links.new(fac_sock, rmp.inputs["Fac"])
    return rmp.outputs["Color"]


def new_principled(name):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat, nt, bsdf


def stonevar_channels(nt):
    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "StoneVar"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(attr.outputs["Color"], sep.inputs["Color"])
    return sep.outputs["Red"], sep.outputs["Green"], sep.outputs["Blue"], attr.outputs["Alpha"]


def attach_bump(nt, bsdf, height_sock, strength=0.35, distance=0.008):
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = strength
    bump.inputs["Distance"].default_value = distance
    nt.links.new(height_sock, bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])


# Periodic math helper for subtle CPU geometry displacement
def pcos(x, k, phase=0.0):
    return math.cos(x * (2.0 * math.pi * k / TILE_SIZE) + phase)


def psin(x, k, phase=0.0):
    return math.sin(x * (2.0 * math.pi * k / TILE_SIZE) + phase)


def p_noise_2d(x, y, seed=0):
    """Lightweight strictly periodic 2D trigonometric pseudo-noise in [-1, 1]."""
    s = seed * 1.371
    v = (
        0.42 * pcos(x, 2, s) * psin(y, 2, s * 0.7)
        + 0.28 * psin(x, 3, -s * 1.2) * pcos(y, 4, s * 0.4)
        + 0.18 * pcos(x + y, 5, s * 2.1)
        + 0.12 * psin(x - y, 7, -s * 0.9)
    )
    return v


# ---------------------------------------------------------------------------
# 1. T_V4_Altstadt_Sandstone
# ---------------------------------------------------------------------------

def build_altstadt_sandstone():
    rng = random.Random(101)
    mb = MeshBuilder()

    # Mortar bed slightly higher with irregular grit so stones sit naturally bedded
    mb.add_base_slab(
        z_top=0.011, col=(0.5, 0.5, 0.5, 1.0), mat_idx=1, sub=20,
        disp_fn=lambda x, y: 0.0028 * p_noise_2d(x, y, 11) + 0.0015 * p_noise_2d(x * 3, y * 3, 19),
    )

    row_heights = [0.36, 0.30, 0.35, 0.31, 0.36, 0.32]  # exact sum = 2.00
    mortar = 0.015
    y_cur = 0.0
    for r_idx, rh in enumerate(row_heights):
        n_cols = 3 if (r_idx % 2 == 0) else 4
        raw = [rng.uniform(0.80, 1.24) for _ in range(n_cols)]
        scale = TILE_SIZE / sum(raw)
        widths = [w * scale for w in raw]
        x_cur = (r_idx * 0.37) % TILE_SIZE
        for c_idx, bw in enumerate(widths):
            x0 = x_cur + mortar * rng.uniform(0.42, 0.58)
            x1 = x_cur + bw - mortar * rng.uniform(0.42, 0.58)
            y0 = y_cur + mortar * rng.uniform(0.42, 0.58)
            y1 = y_cur + rh - mortar * rng.uniform(0.42, 0.58)
            seed = r_idx * 17 + c_idx * 31
            tint_r = rng.uniform(0.02, 0.98)
            tint_g = rng.uniform(0.05, 0.95)
            moss_b = rng.uniform(0.0, 1.0)
            z_top = rng.uniform(0.031, 0.047)

            def _disp(wx, wy, vx, vy, _seed=seed):
                # Hand-dressed chiseled sandstone faces with subtle worn edge taper
                edge = min(vx, 1.0 - vx, vy, 1.0 - vy)
                pillow = smoothstep(0.0, 0.14, edge) * 0.0038
                rock = (
                    0.0046 * p_noise_2d(wx, wy, _seed)
                    + 0.0024 * p_noise_2d(wx * 2.5, wy * 3.5, _seed + 7)
                    + 0.0012 * p_noise_2d(wx * 5.0, wy * 4.0, _seed + 17)
                )
                return pillow + rock

            mb.add_box_periodic(
                x0, y0, x1, y1, z_bot=0.004, z_top=z_top,
                bevel_xy=0.012, bevel_z=0.011,
                col=(tint_r, tint_g, moss_b, 1.0), mat_idx=0, wrap=True,
                sub_x=10, sub_y=5, disp_fn=_disp,
            )
            x_cur += bw
        y_cur += rh

    # Sandstone shader with rich historic tonal variation, strata & subtle lichen/moss
    m_stone, nt, bsdf = new_principled("Mat_AltstadtSandstone")
    sr, sg, sb, _ = stonevar_channels(nt)
    n_macro = add_periodic_noise_4d(nt, 3.5, 3.5, detail=8.0, roughness=0.66)
    n_strata = add_periodic_noise_4d(nt, 2.5, 18.0, detail=9.0, roughness=0.68, distortion=0.55)
    n_grain = add_periodic_noise_4d(nt, 52.0, 52.0, detail=11.0, roughness=0.76)
    n_lichen = add_periodic_noise_4d(nt, 10.0, 10.0, detail=8.0, roughness=0.70, phase_x=1.4)
    n_streak = add_periodic_noise_4d(nt, 14.0, 2.2, detail=7.0, roughness=0.64)

    base_a = val_ramp(nt, sr, [
        (0.0, rgb_srgb("#786d5f")),
        (0.28, rgb_srgb("#94846f")),
        (0.56, rgb_srgb("#aa977d")),
        (0.80, rgb_srgb("#b7a487")),
        (1.0, rgb_srgb("#887b6c")),
    ])
    strata_col = val_ramp(nt, n_strata, [
        (0.18, rgb_srgb("#6a5e4f")),
        (0.52, rgb_srgb("#b2a083")),
        (0.84, rgb_srgb("#93836d")),
    ])
    col = mix_rgba(nt, 0.38, base_a, strata_col)
    col = mix_rgba(nt, 0.24, col, val_ramp(nt, n_macro, [(0.2, rgb_srgb("#575044")), (0.8, rgb_srgb("#c4b294"))]))
    col = mix_rgba(nt, 0.20, col, val_ramp(nt, n_grain, [(0.2, rgb_srgb("#4c453a")), (0.8, rgb_srgb("#c8b89c"))]))
    col = mix_rgba(nt, val_ramp(nt, n_streak, [(0.52, 0.0), (0.86, 0.28)]), col, rgb_srgb("#4a453c"))
    lichen_fac = val_ramp(nt, n_lichen, [(0.60, 0.0), (0.76, 0.62)])
    lichen_gate = mix_val(nt, sb, 0.0, lichen_fac)
    col = mix_rgba(nt, lichen_gate, col, rgb_srgb("#5b6342"))
    grime = val_ramp(nt, sg, [(0.0, 0.24), (1.0, 0.0)])
    col = mix_rgba(nt, grime, col, rgb_srgb("#3e382f"))
    nt.links.new(col, bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.0
    nt.links.new(val_ramp(nt, n_grain, [(0.0, 0.78), (1.0, 0.92)]), bsdf.inputs["Roughness"])
    attach_bump(nt, bsdf, mix_val(nt, 0.58, n_grain, n_strata), strength=0.62, distance=0.010)

    # Sandy lime mortar shader with dry moss flecks
    m_mort, nt2, bsdf2 = new_principled("Mat_AltstadtMortar")
    mn = add_periodic_noise_4d(nt2, 34.0, 34.0, detail=10.0, roughness=0.78)
    mm = add_periodic_noise_4d(nt2, 7.0, 7.0, detail=6.0, roughness=0.65)
    mc = val_ramp(nt2, mn, [(0.15, rgb_srgb("#3d372e")), (0.55, rgb_srgb("#5e5648")), (0.9, rgb_srgb("#786f5e"))])
    moss_m = val_ramp(nt2, mm, [(0.54, 0.0), (0.74, 0.68)])
    mc = mix_rgba(nt2, moss_m, mc, rgb_srgb("#3f492a"))
    nt2.links.new(mc, bsdf2.inputs["Base Color"])
    bsdf2.inputs["Metallic"].default_value = 0.0
    nt2.links.new(val_ramp(nt2, mn, [(0.0, 0.87), (1.0, 0.95)]), bsdf2.inputs["Roughness"])
    attach_bump(nt2, bsdf2, mn, strength=0.48, distance=0.007)

    obj = mb.build_object("High_AltstadtSandstone", [m_stone, m_mort], smooth=True)
    return [obj], {"extrusion": 0.14, "max_ray_dist": 0.28, "cavity_darken": 0.30, "normal_strength": 1.15, "smooth_clamp": (0.06, 0.26)}


# ---------------------------------------------------------------------------
# 2. T_V4_Altstadt_TimberFrame (Deutsches Fachwerk)
# ---------------------------------------------------------------------------

def build_altstadt_timberframe():
    rng = random.Random(202)
    mb = MeshBuilder()

    # Recessed aged lime plaster infill panels (Gefache)
    mb.add_base_slab(
        z_top=0.012, col=(0.5, 0.5, 0.5, 1.0), mat_idx=1, sub=20,
        disp_fn=lambda x, y: 0.003 * p_noise_2d(x, y, 22) + 0.0014 * p_noise_2d(x * 3, y * 3, 29),
    )

    beam_h = 0.044
    beam_w = 0.135
    # Note: make_periodic_box uses center_xy/rot_rad cleanly; keep seam-oriented wood grain
    # via StoneVar.B: 0.0 -> horizontal beam, 1.0 -> vertical post, 0.5 -> diagonal brace
    mb.add_box_periodic(-WRAP_PAD, -beam_w * 0.5, TILE_SIZE + WRAP_PAD, beam_w * 0.5,
                        0.006, beam_h, bevel_xy=0.010, bevel_z=0.008, col=(0.45, 0.4, 0.0, 1.0),
                        mat_idx=0, wrap=True, sub_x=10, sub_y=2,
                        disp_fn=lambda wx, wy, vx, vy: 0.002 * p_noise_2d(wx, wy, 31))
    # Mid transom (Riegel)
    mb.add_box_periodic(-WRAP_PAD, 1.0 - beam_w * 0.47, TILE_SIZE + WRAP_PAD, 1.0 + beam_w * 0.47,
                        0.006, beam_h - 0.003, bevel_xy=0.010, bevel_z=0.008, col=(0.62, 0.55, 0.0, 1.0),
                        mat_idx=0, wrap=False, sub_x=10, sub_y=2,
                        disp_fn=lambda wx, wy, vx, vy: 0.002 * p_noise_2d(wx, wy, 37))

    # Vertical posts (Ständer): seam post wrapped at x=0/2 + center post at x=1.0
    mb.add_box_periodic(-beam_w * 0.52, -WRAP_PAD, beam_w * 0.52, TILE_SIZE + WRAP_PAD,
                        0.006, beam_h + 0.004, bevel_xy=0.010, bevel_z=0.008, col=(0.30, 0.6, 1.0, 1.0),
                        mat_idx=0, wrap=True, sub_x=2, sub_y=10,
                        disp_fn=lambda wx, wy, vx, vy: 0.0022 * p_noise_2d(wx, wy, 41))
    mb.add_box_periodic(1.0 - beam_w * 0.48, -WRAP_PAD, 1.0 + beam_w * 0.48, TILE_SIZE + WRAP_PAD,
                        0.006, beam_h + 0.002, bevel_xy=0.010, bevel_z=0.008, col=(0.75, 0.35, 1.0, 1.0),
                        mat_idx=0, wrap=False, sub_x=2, sub_y=10,
                        disp_fn=lambda wx, wy, vx, vy: 0.0022 * p_noise_2d(wx, wy, 47))

    # Diagonal oak braces (Kopf-/Fußstreben) in authentic German alternating pattern
    def add_diag(x0, y0, x1, y1, width=0.105, cval=(0.55, 0.45, 0.3)):
        cx = (x0 + x1) * 0.5
        cy = (y0 + y1) * 0.5
        length = math.hypot(x1 - x0, y1 - y0)
        ang = math.atan2(y1 - y0, x1 - x0)
        mb.add_box_periodic(
            cx - length * 0.5, cy - width * 0.5, cx + length * 0.5, cy + width * 0.5,
            0.006, beam_h - 0.005, bevel_xy=0.009, bevel_z=0.007,
            col=(cval[0], cval[1], cval[2], 1.0), mat_idx=0, wrap=False,
            rot_rad=ang, center_xy=(cx, cy),
        )

    # Lower-left bay diagonal brace & upper-right bay counter-brace + short corner knee brace
    add_diag(0.06, 0.06, 0.94, 0.94, width=0.105, cval=(0.58, 0.38, 0.42))
    add_diag(1.94, 1.06, 1.06, 1.94, width=0.105, cval=(0.42, 0.62, 0.36))
    add_diag(0.06, 1.54, 0.50, 1.94, width=0.088, cval=(0.68, 0.52, 0.25))
    add_diag(1.50, 0.06, 1.94, 0.48, width=0.088, cval=(0.35, 0.50, 0.62))

    # Authentic oak peg dowels (Holznägel) at beam joints
    peg_coords = [
        (0.03, 0.04), (1.03, 0.04), (0.97, 0.97), (1.03, 1.03),
        (0.03, 1.03), (0.97, 1.96), (1.03, 1.96), (0.04, 1.58), (1.96, 0.46),
    ]
    for (px, py) in peg_coords:
        mb.add_cylinder_periodic(
            px, py, beam_h - 0.006, beam_h + 0.008, 0.014, 0.011, segs=8,
            col=(rng.uniform(0.2, 0.8), 0.7, 0.1, 1.0), mat_idx=0, wrap=True,
        )

    # Weathered dark oak timber shader with strong directional wood grain & silvery wear
    m_oak, nt, bsdf = new_principled("Mat_FachwerkOak")
    sr, _, sb, _ = stonevar_channels(nt)
    n_grain_v = add_periodic_noise_4d(nt, 48.0, 4.5, detail=10.0, roughness=0.72, distortion=0.42)
    n_grain_h = add_periodic_noise_4d(nt, 4.5, 48.0, detail=10.0, roughness=0.72, distortion=0.42)
    n_weath = add_periodic_noise_4d(nt, 7.0, 7.0, detail=7.0, roughness=0.64)
    n_check = add_periodic_noise_4d(nt, 90.0, 3.0, detail=6.0, roughness=0.68)
    n_grain = mix_val(nt, sb, n_grain_h, n_grain_v)

    oak_base = val_ramp(nt, n_grain, [
        (0.22, rgb_srgb("#221711")),
        (0.54, rgb_srgb("#3b2a1e")),
        (0.84, rgb_srgb("#57412f")),
    ])
    oak_check = mix_rgba(nt, val_ramp(nt, n_check, [(0.74, 0.0), (0.86, 0.55)]), oak_base, rgb_srgb("#18100b"))
    oak_silv = mix_rgba(nt, val_ramp(nt, n_weath, [(0.52, 0.0), (0.84, 0.36)]), oak_check, rgb_srgb("#5c5348"))
    oak_col = mix_rgba(nt, val_ramp(nt, sr, [(0.0, 0.0), (1.0, 0.24)]), oak_silv, rgb_srgb("#2a1e15"))
    nt.links.new(oak_col, bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.0
    nt.links.new(val_ramp(nt, n_grain, [(0.0, 0.78), (1.0, 0.91)]), bsdf.inputs["Roughness"])
    attach_bump(nt, bsdf, mix_val(nt, 0.28, n_grain, n_check), strength=0.68, distance=0.009)

    # Troweled warm aged lime plaster infill — SPARSE natural hairline cracks (not spiderwebbed!)
    m_plaster, nt2, bsdf2 = new_principled("Mat_FachwerkPlaster")
    pn_macro = add_periodic_noise_4d(nt2, 3.5, 3.5, detail=7.0, roughness=0.62)
    pn_fine = add_periodic_noise_4d(nt2, 34.0, 34.0, detail=10.0, roughness=0.74)
    pn_streak = add_periodic_noise_4d(nt2, 10.0, 2.0, detail=6.0, roughness=0.64)
    pn_cgate = add_periodic_noise_4d(nt2, 2.2, 2.2, detail=4.0, roughness=0.52, phase_x=1.9)
    vor_crack = add_periodic_voronoi_4d(nt2, 3.2, 3.2, randomness=0.95, feature="DISTANCE_TO_EDGE")
    raw_crack = val_ramp(nt2, vor_crack.outputs["Distance"], [(0.0, 1.0), (0.009, 0.0)])
    # Strongly gate cracks so ~88% of infill remains intact troweled lime plaster
    gate_fac = val_ramp(nt2, pn_cgate, [(0.62, 0.0), (0.76, 0.72)])
    mul_crack = nt2.nodes.new("ShaderNodeMath")
    mul_crack.operation = "MULTIPLY"
    nt2.links.new(raw_crack, mul_crack.inputs[0])
    nt2.links.new(gate_fac, mul_crack.inputs[1])

    pc = val_ramp(nt2, pn_macro, [
        (0.18, rgb_srgb("#ada28f")),
        (0.54, rgb_srgb("#c5baa7")),
        (0.88, rgb_srgb("#d2c7b5")),
    ])
    pc = mix_rgba(nt2, 0.16, pc, val_ramp(nt2, pn_fine, [(0.2, rgb_srgb("#8c8170")), (0.8, rgb_srgb("#d9d1c2"))]))
    pc = mix_rgba(nt2, val_ramp(nt2, pn_streak, [(0.48, 0.0), (0.84, 0.28)]), pc, rgb_srgb("#6d6455"))
    pc = mix_rgba(nt2, mul_crack.outputs["Value"], pc, rgb_srgb("#554c40"))
    nt2.links.new(pc, bsdf2.inputs["Base Color"])
    bsdf2.inputs["Metallic"].default_value = 0.0
    nt2.links.new(val_ramp(nt2, pn_fine, [(0.0, 0.82), (1.0, 0.93)]), bsdf2.inputs["Roughness"])
    bump_h = mix_val(nt2, 0.30, pn_fine, mul_crack.outputs["Value"])
    attach_bump(nt2, bsdf2, bump_h, strength=0.40, distance=0.007)

    obj = mb.build_object("High_AltstadtTimberFrame", [m_oak, m_plaster], smooth=False)
    return [obj], {"extrusion": 0.14, "max_ray_dist": 0.28, "cavity_darken": 0.32, "normal_strength": 1.15, "smooth_clamp": (0.06, 0.24)}


# ---------------------------------------------------------------------------
# 3. T_V4_Clinic_FacadePanels
# ---------------------------------------------------------------------------

def build_clinic_facadepanels():
    rng = random.Random(303)
    mb = MeshBuilder()

    # Dark aluminum backing rail inside recessed shadow joints
    mb.add_base_slab(z_top=0.008, col=(0.5, 0.5, 0.5, 1.0), mat_idx=1, sub=2)

    cols = 2
    rows = 4
    cw = TILE_SIZE / cols   # 1.00m wide panels
    rh = TILE_SIZE / rows   # 0.50m tall panels
    joint = 0.018           # clean crisp 18mm shadow joint

    for r in range(rows):
        for c in range(cols):
            x0 = c * cw + joint * 0.5
            x1 = (c + 1) * cw - joint * 0.5
            y0 = r * rh + joint * 0.5
            y1 = (r + 1) * rh - joint * 0.5
            t_r = rng.uniform(0.15, 0.85)
            t_g = rng.uniform(0.0, 1.0)
            mb.add_box_periodic(
                x0, y0, x1, y1, z_bot=0.008, z_top=0.032 + rng.uniform(-0.001, 0.001),
                bevel_xy=0.006, bevel_z=0.005, col=(t_r, t_g, 0.5, 1.0),
                mat_idx=0, wrap=True, sub_x=4, sub_y=2,
                disp_fn=lambda wx, wy, vx, vy, _s=(r * 7 + c * 13): 0.0007 * p_noise_2d(wx, wy, _s),
            )
            # Four clean flush corner mounting rivets per panel
            for rx in (x0 + 0.055, x1 - 0.055):
                for ry in (y0 + 0.055, y1 - 0.055):
                    mb.add_cylinder_periodic(
                        rx, ry, 0.028, 0.038, 0.013, 0.010, segs=8,
                        col=(0.5, 0.5, 0.5, 1.0), mat_idx=2, wrap=True,
                    )

    # Precast / fibre-cement panel shader (clean-gritty light grey-cream + visible rain streaks)
    m_panel, nt, bsdf = new_principled("Mat_ClinicPanel")
    sr, sg, _, _ = stonevar_channels(nt)
    n_micro = add_periodic_noise_4d(nt, 42.0, 42.0, detail=9.0, roughness=0.72)
    n_macro = add_periodic_noise_4d(nt, 3.0, 3.0, detail=6.0, roughness=0.58)
    n_streak = add_periodic_noise_4d(nt, 16.0, 1.7, detail=8.0, roughness=0.66)
    n_grime = add_periodic_noise_4d(nt, 8.0, 8.0, detail=6.0, roughness=0.65)

    base = val_ramp(nt, sr, [
        (0.0, rgb_srgb("#aeaba2")),
        (0.5, rgb_srgb("#c0bcb2")),
        (1.0, rgb_srgb("#cbc7bc")),
    ])
    col = mix_rgba(nt, 0.18, base, val_ramp(nt, n_macro, [(0.2, rgb_srgb("#98968d")), (0.8, rgb_srgb("#d2cec3"))]))
    col = mix_rgba(nt, 0.14, col, val_ramp(nt, n_micro, [(0.2, rgb_srgb("#8c8a82")), (0.8, rgb_srgb("#d6d3ca"))]))
    # Crisp late-autumn vertical rain streaks
    st_fac = val_ramp(nt, n_streak, [(0.48, 0.0), (0.82, 0.34)])
    col = mix_rgba(nt, st_fac, col, rgb_srgb("#686a62"))
    # Slight lower-edge olive dust
    gr_fac = val_ramp(nt, n_grime, [(0.58, 0.0), (0.82, 0.18)])
    col = mix_rgba(nt, gr_fac, col, rgb_srgb("#595e4c"))
    nt.links.new(col, bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.0
    nt.links.new(val_ramp(nt, n_micro, [(0.0, 0.74), (1.0, 0.87)]), bsdf.inputs["Roughness"])
    attach_bump(nt, bsdf, mix_val(nt, 0.35, n_micro, n_streak), strength=0.22, distance=0.004)

    # Dark anodized shadow joint backing
    m_joint, nt2, bsdf2 = new_principled("Mat_ClinicJoint")
    bsdf2.inputs["Base Color"].default_value = rgb_srgb("#2e3133")
    bsdf2.inputs["Metallic"].default_value = 0.42
    bsdf2.inputs["Roughness"].default_value = 0.82

    # Small matte stainless mounting rivet
    m_rivet, nt3, bsdf3 = new_principled("Mat_ClinicRivet")
    bsdf3.inputs["Base Color"].default_value = rgb_srgb("#8c9194")
    bsdf3.inputs["Metallic"].default_value = 0.78
    bsdf3.inputs["Roughness"].default_value = 0.48

    obj = mb.build_object("High_ClinicFacadePanels", [m_panel, m_joint, m_rivet], smooth=False)
    return [obj], {"extrusion": 0.12, "max_ray_dist": 0.24, "cavity_darken": 0.28, "normal_strength": 1.05, "smooth_clamp": (0.10, 0.55)}


# ---------------------------------------------------------------------------
# 4. T_V4_Industrial_Corrugated (Neutral-light galvanized for Unity tint!)
# ---------------------------------------------------------------------------

def build_industrial_corrugated():
    mb = MeshBuilder()

    # 10 vertical trapezoidal rib cycles over TILE_SIZE = 2.0m (pitch = 0.20m)
    n_cycles = 10
    pitch = TILE_SIZE / n_cycles
    z_val = 0.010
    z_top = 0.044

    # Build continuous wrapped profile spanning [-WRAP_PAD .. TILE_SIZE + WRAP_PAD]
    def make_profile(z_offset=0.0):
        pts = []
        for ci in range(-2, n_cycles + 2):
            bx = ci * pitch
            pts.append((bx, z_val + z_offset))
            pts.append((bx + 0.045, z_val + z_offset))
            pts.append((bx + 0.072, z_top + z_offset))
            pts.append((bx + 0.128, z_top + z_offset))
            pts.append((bx + 0.155, z_val + z_offset))
        pts.append(((n_cycles + 2) * pitch, z_val + z_offset))
        return pts

    # Continuous seamless vertical sheet profile spanning [-WRAP_PAD .. TILE_SIZE+WRAP_PAD]
    # (real industrial wall cladding sheets span 6-12m vertically, so zero 2m horizontal step!)
    mb.add_profile_extrusion_y(make_profile(0.0), -WRAP_PAD, TILE_SIZE + WRAP_PAD, col=(0.50, 0.50, 0.0, 1.0), mat_idx=0, sub_y=12)

    # Crisp horizontal fastener rivet rows at two purlin heights (y=0.50 and y=1.50)
    for ry in (0.50, 1.50):
        for ci in range(n_cycles):
            vx = ci * pitch + 0.022
            mb.add_cylinder_periodic(vx, ry, z_val + 0.002, z_val + 0.019, 0.010, 0.008, segs=6,
                                     col=(0.5, 0.5, 1.0, 1.0), mat_idx=1, wrap=True)
            if ci % 2 == 0:
                cx = ci * pitch + 0.100
                mb.add_cylinder_periodic(cx, ry, z_top + 0.002, z_top + 0.016, 0.009, 0.007, segs=6,
                                         col=(0.5, 0.5, 1.0, 1.0), mat_idx=1, wrap=True)

    # Neutral light galvanized steel shader (takes Steel / BlueGrey / Rust tints cleanly!)
    m_galv, nt, bsdf = new_principled("Mat_CorrugatedGalv")
    _, sg, sb, _ = stonevar_channels(nt)
    n_spangle = add_periodic_voronoi_4d(nt, 48.0, 48.0, randomness=0.95, feature="F1")
    n_streak = add_periodic_noise_4d(nt, 20.0, 2.0, detail=8.0, roughness=0.66)
    n_rust = add_periodic_noise_4d(nt, 12.0, 3.8, detail=8.0, roughness=0.68, phase_y=1.1)
    n_micro = add_periodic_noise_4d(nt, 56.0, 56.0, detail=9.0, roughness=0.72)

    # Height-based valley grime read straight from Geometry.Position.Z so ribs read clearly in Albedo!
    geom_c = nt.nodes.new("ShaderNodeNewGeometry")
    sep_c = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom_c.outputs["Position"], sep_c.inputs["Vector"])
    rib_mask = val_ramp(nt, sep_c.outputs["Z"], [(0.012, 0.0), (0.042, 1.0)])

    galv_base = val_ramp(nt, n_spangle.outputs["Color"], [
        (0.0, rgb_srgb("#9ea5aa")),
        (0.5, rgb_srgb("#b5bcc1")),
        (1.0, rgb_srgb("#c8cdd0")),
    ])
    # Subtle rib valley darkening so corrugations read strongly from distance even in Albedo
    col = mix_rgba(nt, rib_mask, rgb_srgb("#7e8388"), galv_base)
    col = mix_rgba(nt, val_ramp(nt, n_streak, [(0.42, 0.0), (0.84, 0.30)]), col, rgb_srgb("#6e7276"))
    # Localized warm rust traces near horizontal lap edge & fasteners (kept neutral-light overall!)
    rust_patch = val_ramp(nt, n_rust, [(0.62, 0.0), (0.82, 0.56)])
    rust_seam = mix_val(nt, sb, rust_patch, 0.58)
    rust_mask = mix_val(nt, 0.38, rust_patch, rust_seam)
    rust_col = val_ramp(nt, n_micro, [(0.2, rgb_srgb("#6a432b")), (0.8, rgb_srgb("#8c5c3a"))])
    col = mix_rgba(nt, val_ramp(nt, rust_mask, [(0.26, 0.0), (0.72, 0.52)]), col, rust_col)
    col = mix_rgba(nt, val_ramp(nt, sg, [(0.0, 0.0), (1.0, 0.05)]), col, rgb_srgb("#969a9d"))
    nt.links.new(col, bsdf.inputs["Base Color"])

    # Metallic 0.65..0.80 on zinc, reduced slightly on subtle rust/valley grime
    met = mix_val(nt, val_ramp(nt, rust_mask, [(0.28, 0.0), (0.75, 0.72)]), 0.78, 0.20)
    nt.links.new(met, bsdf.inputs["Metallic"])

    # Roughness 0.50..0.72 on zinc (Smoothness 0.28..0.50), rougher in valleys/rust
    rough_zinc = mix_val(nt, rib_mask, 0.68, val_ramp(nt, n_micro, [(0.0, 0.49), (1.0, 0.64)]))
    rough = mix_val(nt, val_ramp(nt, rust_mask, [(0.28, 0.0), (0.75, 0.85)]), rough_zinc, 0.84)
    nt.links.new(rough, bsdf.inputs["Roughness"])
    attach_bump(nt, bsdf, mix_val(nt, 0.45, n_micro, n_streak), strength=0.22, distance=0.004)

    # Fastener hex bolt shader
    m_bolt, nt2, bsdf2 = new_principled("Mat_CorrugatedBolt")
    bsdf2.inputs["Base Color"].default_value = rgb_srgb("#7e7469")
    bsdf2.inputs["Metallic"].default_value = 0.62
    bsdf2.inputs["Roughness"].default_value = 0.56

    obj = mb.build_object("High_IndustrialCorrugated", [m_galv, m_bolt], smooth=False)
    return [obj], {"extrusion": 0.14, "max_ray_dist": 0.28, "cavity_darken": 0.24, "normal_strength": 1.15, "smooth_clamp": (0.12, 0.52)}


# ---------------------------------------------------------------------------
# 5. T_V4_Concrete_ExposedWeathered (Sichtbeton / Schalungsbeton)
# ---------------------------------------------------------------------------

def build_concrete_exposed():
    rng = random.Random(505)
    mb = MeshBuilder()

    # Dark recessed formwork groove backing
    mb.add_base_slab(z_top=0.008, col=(0.5, 0.5, 0.5, 1.0), mat_idx=1, sub=2)

    lifts = 3
    lh = TILE_SIZE / lifts  # 0.6667m horizontal shuttering lifts
    seam = 0.011
    for li in range(lifts):
        y0 = li * lh + seam * 0.5
        y1 = (li + 1) * lh - seam * 0.5
        split_x = (0.68 if li == 0 else (1.32 if li == 1 else 0.98))
        spans = [(0.0, split_x), (split_x, TILE_SIZE)]
        for si, (sx0, sx1) in enumerate(spans):
            bx0 = sx0 + seam * 0.4
            bx1 = sx1 - seam * 0.4
            mb.add_box_periodic(
                bx0, y0, bx1, y1, z_bot=0.008, z_top=0.028 + rng.uniform(-0.0015, 0.0015),
                bevel_xy=0.005, bevel_z=0.005,
                col=(rng.uniform(0.15, 0.85), rng.uniform(0.15, 0.85), 0.2, 1.0),
                mat_idx=0, wrap=True, sub_x=10, sub_y=6,
                disp_fn=lambda wx, wy, vx, vy, _s=(li * 13 + si * 7): 0.0022 * p_noise_2d(wx, wy, _s) + 0.001 * p_noise_2d(wx * 3, wy * 2, _s + 5),
            )
        # Symmetrical form-tie cone holes (Ankerlöcher) - 3 per lift
        ym = (li + 0.5) * lh
        for hx in (0.333, 1.000, 1.667):
            # Outer chamfer ring simulated by slightly lower cone socket in dark material
            mb.add_cylinder_periodic(hx, ym, 0.010, 0.030, 0.024, 0.021, segs=10,
                                     col=(0.4, 0.4, 1.0, 1.0), mat_idx=1, wrap=True)
            # Some tie holes plugged slightly recessed with mortar
            if (li + int(hx)) % 2 == 0:
                mb.add_cylinder_periodic(hx, ym, 0.010, 0.021, 0.015, 0.014, segs=10,
                                         col=(0.8, 0.5, 0.8, 1.0), mat_idx=0, wrap=True)

    # Exposed weathered board/panel concrete shader — SPARSE natural cracks + efflorescence & rain streaks
    m_conc, nt, bsdf = new_principled("Mat_ExposedConcrete")
    sr, sg, sb, _ = stonevar_channels(nt)
    n_macro = add_periodic_noise_4d(nt, 3.2, 3.2, detail=8.0, roughness=0.64)
    n_form = add_periodic_noise_4d(nt, 3.5, 22.0, detail=7.0, roughness=0.62)
    n_pores = add_periodic_voronoi_4d(nt, 64.0, 64.0, randomness=0.95, feature="F1")
    n_streak = add_periodic_noise_4d(nt, 14.0, 1.5, detail=8.0, roughness=0.66)
    n_effl = add_periodic_noise_4d(nt, 5.5, 2.4, detail=8.0, roughness=0.64, distortion=0.45, phase_x=0.8)
    n_cgate = add_periodic_noise_4d(nt, 2.0, 2.0, detail=4.0, roughness=0.55, phase_y=2.3)
    vor_crack = add_periodic_voronoi_4d(nt, 2.6, 2.6, randomness=0.95, feature="DISTANCE_TO_EDGE")
    raw_crack = val_ramp(nt, vor_crack.outputs["Distance"], [(0.0, 1.0), (0.008, 0.0)])
    cgate_fac = val_ramp(nt, n_cgate, [(0.60, 0.0), (0.76, 0.80)])
    mul_crack = nt.nodes.new("ShaderNodeMath")
    mul_crack.operation = "MULTIPLY"
    nt.links.new(raw_crack, mul_crack.inputs[0])
    nt.links.new(cgate_fac, mul_crack.inputs[1])

    base = val_ramp(nt, n_macro, [
        (0.18, rgb_srgb("#6d6f6b")),
        (0.54, rgb_srgb("#83857f")),
        (0.88, rgb_srgb("#989993")),
    ])
    col = mix_rgba(nt, 0.14, base, val_ramp(nt, n_form, [(0.2, rgb_srgb("#686a66")), (0.8, rgb_srgb("#9d9e97"))]))
    col = mix_rgba(nt, val_ramp(nt, sr, [(0.0, 0.0), (1.0, 0.16)]), col, rgb_srgb("#62645f"))
    # Vertical rain streaks
    col = mix_rgba(nt, val_ramp(nt, n_streak, [(0.44, 0.0), (0.82, 0.36)]), col, rgb_srgb("#434541"))
    # Pale whitish calcium efflorescence weeping (Ausblühungen)
    effl_fac = val_ramp(nt, n_effl, [(0.58, 0.0), (0.82, 0.48)])
    col = mix_rgba(nt, effl_fac, col, rgb_srgb("#bebdb4"))
    # Tiny dark aggregate pinholes & sparse hairline cracks
    pores_fac = val_ramp(nt, n_pores.outputs["Distance"], [(0.0, 0.32), (0.26, 0.0)])
    col = mix_rgba(nt, pores_fac, col, rgb_srgb("#3e403d"))
    col = mix_rgba(nt, mul_crack.outputs["Value"], col, rgb_srgb("#353633"))
    col = mix_rgba(nt, val_ramp(nt, sb, [(0.62, 0.0), (1.0, 0.32)]), col, rgb_srgb("#5c4435"))
    nt.links.new(col, bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.0
    nt.links.new(val_ramp(nt, n_macro, [(0.0, 0.78), (1.0, 0.91)]), bsdf.inputs["Roughness"])
    attach_bump(nt, bsdf, mix_val(nt, 0.35, pores_fac, mix_val(nt, 0.45, n_form, mul_crack.outputs["Value"])), strength=0.44, distance=0.007)

    # Dark recessed joint & tie-hole interior
    m_hole, nt2, bsdf2 = new_principled("Mat_ExposedConcreteHole")
    bsdf2.inputs["Base Color"].default_value = rgb_srgb("#363734")
    bsdf2.inputs["Metallic"].default_value = 0.0
    bsdf2.inputs["Roughness"].default_value = 0.92

    obj = mb.build_object("High_ConcreteExposed", [m_conc, m_hole], smooth=False)
    return [obj], {"extrusion": 0.14, "max_ray_dist": 0.28, "cavity_darken": 0.34, "normal_strength": 1.15, "smooth_clamp": (0.08, 0.24)}


# ---------------------------------------------------------------------------
# 6. T_V4_Roof_TrapezoidMetal (Standing-seam / Deep Trapezoid Roof)
# ---------------------------------------------------------------------------

def build_roof_trapezoid():
    mb = MeshBuilder()

    # 8 deep standing/trapezoid roof ribs over 2.0m (pitch = 0.25m, strong aerial readability!)
    n_ribs = 8
    pitch = TILE_SIZE / n_ribs
    z_pan = 0.008
    z_rib = 0.056

    def make_roof_profile(z_off=0.0):
        pts = []
        for ci in range(-2, n_ribs + 2):
            bx = ci * pitch
            pts.append((bx, z_pan + z_off))
            pts.append((bx + 0.075, z_pan + z_off))
            pts.append((bx + 0.105, z_rib + z_off))
            pts.append((bx + 0.145, z_rib + z_off))
            pts.append((bx + 0.175, z_pan + z_off))
        pts.append(((n_ribs + 2) * pitch, z_pan + z_off))
        return pts

    mb.add_profile_extrusion_y(make_roof_profile(0.0), -WRAP_PAD, 1.005, col=(0.45, 0.2, 0.15, 1.0), mat_idx=0, sub_y=6)
    mb.add_profile_extrusion_y(make_roof_profile(0.006), 0.992, TILE_SIZE + WRAP_PAD, col=(0.55, 0.85, 0.35, 1.0), mat_idx=0, sub_y=6)
    prof_lo = make_roof_profile(0.0)
    prof_hi = make_roof_profile(0.006)
    for i in range(len(prof_lo) - 1):
        a = mb.add_vert(prof_lo[i][0], 0.992, prof_lo[i][1], (0.5, 0.9, 0.5, 1.0))
        b = mb.add_vert(prof_lo[i + 1][0], 0.992, prof_lo[i + 1][1], (0.5, 0.9, 0.5, 1.0))
        c = mb.add_vert(prof_hi[i + 1][0], 0.992, prof_hi[i + 1][1], (0.5, 0.9, 0.5, 1.0))
        d = mb.add_vert(prof_hi[i][0], 0.992, prof_hi[i][1], (0.5, 0.9, 0.5, 1.0))
        mb.add_face((a, b, c, d), 0)

    # Folded ridge cleats / storm clamps along ribs + lap screws
    for ry in (0.50, 1.50):
        for ci in range(n_ribs):
            cx = ci * pitch + 0.125
            mb.add_box_periodic(cx - 0.025, ry - 0.020, cx + 0.025, ry + 0.020,
                                z_rib - 0.004, z_rib + 0.015, bevel_xy=0.004, bevel_z=0.004,
                                col=(0.6, 0.7, 0.8, 1.0), mat_idx=1, wrap=True)
    for ci in range(n_ribs):
        mb.add_cylinder_periodic(ci * pitch + 0.036, 1.03, z_pan + 0.003, z_pan + 0.018, 0.010, 0.008,
                                 segs=6, col=(0.7, 0.9, 0.9, 1.0), mat_idx=1, wrap=True)

    # Weathered zinc-grey trapezoid metal roof shader with rib/pan dirt contrast, rust & moss
    m_zinc, nt, bsdf = new_principled("Mat_RoofZinc")
    _, sg, sb, _ = stonevar_channels(nt)
    n_streak = add_periodic_noise_4d(nt, 16.0, 2.0, detail=8.0, roughness=0.66)
    n_moss = add_periodic_noise_4d(nt, 7.5, 4.8, detail=8.0, roughness=0.70, phase_x=2.1)
    n_rust = add_periodic_noise_4d(nt, 10.0, 4.2, detail=8.0, roughness=0.70, phase_y=0.7)
    n_micro = add_periodic_noise_4d(nt, 48.0, 48.0, detail=8.0, roughness=0.74)

    geom_r = nt.nodes.new("ShaderNodeNewGeometry")
    sep_r = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom_r.outputs["Position"], sep_r.inputs["Vector"])
    pan_mask = val_ramp(nt, sep_r.outputs["Z"], [(0.012, 1.0), (0.048, 0.0)])

    zinc = val_ramp(nt, n_streak, [
        (0.18, rgb_srgb("#4a5157")),
        (0.54, rgb_srgb("#60686f")),
        (0.88, rgb_srgb("#788086")),
    ])
    zinc = mix_rgba(nt, pan_mask, zinc, rgb_srgb("#484f53"))
    rust_fac = val_ramp(nt, n_rust, [(0.56, 0.0), (0.78, 0.72)])
    rust_col = val_ramp(nt, n_micro, [(0.2, rgb_srgb("#5e3924")), (0.8, rgb_srgb("#804f31"))])
    col = mix_rgba(nt, rust_fac, zinc, rust_col)
    moss_raw = val_ramp(nt, n_moss, [(0.58, 0.0), (0.78, 0.72)])
    mul_moss = nt.nodes.new("ShaderNodeMath")
    mul_moss.operation = "MULTIPLY"
    nt.links.new(moss_raw, mul_moss.inputs[0])
    nt.links.new(pan_mask, mul_moss.inputs[1])
    col = mix_rgba(nt, mul_moss.outputs["Value"], col, rgb_srgb("#424b2c"))
    col = mix_rgba(nt, val_ramp(nt, sg, [(0.0, 0.0), (1.0, 0.08)]), col, rgb_srgb("#3e4449"))
    nt.links.new(col, bsdf.inputs["Base Color"])

    non_metal = mix_val(nt, 0.5, rust_fac, mul_moss.outputs["Value"])
    met = mix_val(nt, val_ramp(nt, non_metal, [(0.12, 0.0), (0.50, 1.0)]), 0.74, 0.06)
    nt.links.new(met, bsdf.inputs["Metallic"])

    r_metal = val_ramp(nt, n_micro, [(0.0, 0.50), (1.0, 0.68)])
    rough = mix_val(nt, val_ramp(nt, non_metal, [(0.12, 0.0), (0.50, 1.0)]), r_metal, 0.87)
    nt.links.new(rough, bsdf.inputs["Roughness"])
    attach_bump(nt, bsdf, mix_val(nt, 0.45, n_micro, mul_moss.outputs["Value"]), strength=0.28, distance=0.005)

    # Oxidized roof clamp shader
    m_clip, nt2, bsdf2 = new_principled("Mat_RoofClamp")
    bsdf2.inputs["Base Color"].default_value = rgb_srgb("#5e534a")
    bsdf2.inputs["Metallic"].default_value = 0.55
    bsdf2.inputs["Roughness"].default_value = 0.62

    obj = mb.build_object("High_RoofTrapezoidMetal", [m_zinc, m_clip], smooth=False)
    return [obj], {"extrusion": 0.16, "max_ray_dist": 0.30, "cavity_darken": 0.28, "normal_strength": 1.15, "smooth_clamp": (0.10, 0.50)}


# ---------------------------------------------------------------------------
# 7. T_V4_Roof_BitumenGravel (German Flat Roof Bitumen Roll Seams + Gravel)
# ---------------------------------------------------------------------------

def build_roof_bitumen_gravel():
    rng = random.Random(707)
    mb = MeshBuilder()

    # Rolled mineral-felt bitumen membrane (2 rolls across 2m -> lap seam at x=0/2 and x=1.0)
    mb.add_base_slab(
        z_top=0.010, col=(0.5, 0.5, 0.5, 1.0), mat_idx=0, sub=20,
        disp_fn=lambda x, y: 0.003 * p_noise_2d(x, y, 71) + 0.0016 * p_noise_2d(x * 2, y * 2, 77),
    )
    # Raised heat-welded bitumen overlap strips along x=0.0 (wrapped) and x=1.0
    for sx in (0.0, 1.0):
        mb.add_box_periodic(sx - 0.065, -WRAP_PAD, sx + 0.065, TILE_SIZE + WRAP_PAD,
                            0.006, 0.019, bevel_xy=0.012, bevel_z=0.006,
                            col=(0.2, 0.2, 0.9, 1.0), mat_idx=0, wrap=(sx == 0.0), sub_x=2, sub_y=12,
                            disp_fn=lambda wx, wy, vx, vy: 0.0015 * p_noise_2d(wx * 2, wy * 3, 79))
        # Dark glossy tar squeeze-out bead right beside seam edge
        mb.add_box_periodic(sx + 0.058, -WRAP_PAD, sx + 0.088, TILE_SIZE + WRAP_PAD,
                            0.008, 0.022, bevel_xy=0.008, bevel_z=0.005,
                            col=(0.05, 0.05, 1.0, 1.0), mat_idx=2, wrap=(sx == 0.0), sub_x=1, sub_y=12,
                            disp_fn=lambda wx, wy, vx, vy: 0.002 * p_noise_2d(wx * 3, wy * 4, 83))

    # Irregular drifting patches of rounded crushed German roof gravel (Dachkies 16-32mm)
    def gravel_density(x, y):
        # Leave bitumen lap seams mostly clear so roll joints unmistakably read!
        d_seam = min(abs(x - 0.0), abs(x - 1.0), abs(x - 2.0))
        seam_clear = smoothstep(0.06, 0.16, d_seam)
        patch = 0.5 + 0.5 * (
            0.55 * pcos(x, 1, 0.4) * psin(y, 1, 0.9)
            + 0.45 * p_noise_2d(x, y, 73)
        )
        return seam_clear * smoothstep(0.24, 0.58, patch)

    placed = 0
    attempts = 0
    while placed < 3200 and attempts < 11000:
        attempts += 1
        gx = rng.uniform(0.0, TILE_SIZE)
        gy = rng.uniform(0.0, TILE_SIZE)
        if rng.random() > gravel_density(gx, gy):
            continue
        r = rng.uniform(0.015, 0.032)
        rx = r * rng.uniform(0.85, 1.30)
        ry = r * rng.uniform(0.78, 1.22)
        rz = r * rng.uniform(0.46, 0.70)
        mb.add_rock_periodic(
            gx, gy, 0.010 + rz * 0.48 + rng.uniform(0.0, 0.009),
            rx, ry, rz,
            yaw=rng.uniform(0.0, math.pi * 2.0),
            pitch=rng.uniform(-0.35, 0.35),
            roll=rng.uniform(-0.35, 0.35),
            col=(rng.uniform(0.0, 1.0), rng.uniform(0.0, 1.0), rng.uniform(0.0, 1.0), 1.0),
            mat_idx=1, angular=False, rng=rng, wrap=True,
        )
        placed += 1

    # Mineral-felt bitumen membrane shader
    m_bit, nt, bsdf = new_principled("Mat_BitumenFelt")
    bn = add_periodic_noise_4d(nt, 65.0, 65.0, detail=10.0, roughness=0.78)
    bm = add_periodic_noise_4d(nt, 6.0, 6.0, detail=7.0, roughness=0.62)
    bc = val_ramp(nt, bn, [(0.15, rgb_srgb("#222325")), (0.55, rgb_srgb("#303031")), (0.90, rgb_srgb("#3f3c38"))])
    moss_b = val_ramp(nt, bm, [(0.64, 0.0), (0.82, 0.52)])
    bc = mix_rgba(nt, moss_b, bc, rgb_srgb("#464b33"))
    nt.links.new(bc, bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.0
    nt.links.new(val_ramp(nt, bn, [(0.0, 0.78), (1.0, 0.90)]), bsdf.inputs["Roughness"])
    attach_bump(nt, bsdf, bn, strength=0.45, distance=0.005)

    # Rounded river/crushed roof gravel shader
    m_grav, nt2, bsdf2 = new_principled("Mat_RoofGravel")
    sr, sg, sb, _ = stonevar_channels(nt2)
    gn = add_periodic_noise_4d(nt2, 34.0, 34.0, detail=9.0, roughness=0.72)
    gc = val_ramp(nt2, sr, [
        (0.0, rgb_srgb("#555657")),
        (0.30, rgb_srgb("#6d6b66")),
        (0.62, rgb_srgb("#837d72")),
        (0.85, rgb_srgb("#948c7e")),
        (1.0, rgb_srgb("#63594f")),
    ])
    gc = mix_rgba(nt2, 0.22, gc, val_ramp(nt2, gn, [(0.2, rgb_srgb("#484642")), (0.8, rgb_srgb("#a39c90"))]))
    moss_g = mix_val(nt2, val_ramp(nt2, sb, [(0.65, 0.0), (0.95, 0.45)]), 0.0, 1.0)
    gc = mix_rgba(nt2, moss_g, gc, rgb_srgb("#54583c"))
    nt2.links.new(gc, bsdf2.inputs["Base Color"])
    bsdf2.inputs["Metallic"].default_value = 0.0
    nt2.links.new(val_ramp(nt2, sg, [(0.0, 0.75), (1.0, 0.88)]), bsdf2.inputs["Roughness"])
    attach_bump(nt2, bsdf2, gn, strength=0.32, distance=0.004)

    # Slightly shinier melted tar seam bead
    m_tar, nt3, bsdf3 = new_principled("Mat_BitumenTarBead")
    tn = add_periodic_noise_4d(nt3, 24.0, 24.0, detail=6.0, roughness=0.60)
    bsdf3.inputs["Base Color"].default_value = rgb_srgb("#1b1b1c")
    bsdf3.inputs["Metallic"].default_value = 0.0
    nt3.links.new(val_ramp(nt3, tn, [(0.0, 0.68), (1.0, 0.78)]), bsdf3.inputs["Roughness"])

    obj = mb.build_object("High_RoofBitumenGravel", [m_bit, m_grav, m_tar], smooth=False)
    return [obj], {"extrusion": 0.14, "max_ray_dist": 0.28, "cavity_darken": 0.36, "normal_strength": 1.20, "smooth_clamp": (0.08, 0.30)}


# ---------------------------------------------------------------------------
# 8. T_V4_Cobble_AltstadtGranite (Bogenpflaster / Segmentbogen)
# ---------------------------------------------------------------------------

def build_cobble_altstadt_granite():
    rng = random.Random(808)
    mb = MeshBuilder()

    # Recessed dusty sand & soil joint bed
    mb.add_base_slab(
        z_top=0.006, col=(0.5, 0.5, 0.5, 1.0), mat_idx=1, sub=16,
        disp_fn=lambda x, y: 0.002 * p_noise_2d(x, y, 81),
    )

    # Authentic periodic German Segmentbogen (interlocking fan/arch paving)
    # 2 arches wide (span=1.0m) x 4 staggered rows tall (pitch=0.50m) — EVEN row count guarantees
    # row 4 matches row 0 shift (0.0) for 100% seamless vertical tiling!
    n_ax = 2
    n_ay = 4
    ax_step = TILE_SIZE / n_ax   # 1.00m
    ay_step = TILE_SIZE / n_ay   # 0.50m

    # Generate canonical lattice origins wrapped over a wider grid for clean ownership test
    origins = []
    for r in range(-2, n_ay + 3):
        shift_x = 0.5 * ax_step if (r % 2 == 1) else 0.0
        for c in range(-2, n_ax + 3):
            ox = c * ax_step + shift_x
            oy = r * ay_step
            origins.append((ox, oy))

    def owner_fan(px, py):
        # True nesting German Segmentbogen: fans interlock tightly with ZERO horizontal dirt gaps!
        best_i = -1
        best_d = 1e9
        for i, (ox, oy) in enumerate(origins):
            dx = px - ox
            dy = py - oy
            if dy < -0.05:
                continue
            d = math.hypot(dx * 0.88, dy * 0.84)
            if d < best_d:
                best_d = d
                best_i = i
        return best_i

    # Periodic spacing guard prevents stone overlap while packing fans edge-to-edge
    placed_xy = []

    def is_free(wx, wy, min_dist):
        md2 = min_dist * min_dist
        for (px, py) in placed_xy:
            dx = wx - px
            if dx > TILE_SIZE * 0.5:
                dx -= TILE_SIZE
            elif dx < -TILE_SIZE * 0.5:
                dx += TILE_SIZE
            dy = wy - py
            if dy > TILE_SIZE * 0.5:
                dy -= TILE_SIZE
            elif dy < -TILE_SIZE * 0.5:
                dy += TILE_SIZE
            if dx * dx + dy * dy < md2:
                return False
        return True

    sett_size = 0.092
    gap = 0.009
    for r in range(n_ay):
        shift_x = 0.5 * ax_step if (r % 2 == 1) else 0.0
        for c in range(n_ax):
            ox = c * ax_step + shift_x
            oy = r * ay_step
            my_idx = next(i for i, (x0, y0) in enumerate(origins) if abs(x0 - ox) < 1e-4 and abs(y0 - oy) < 1e-4)

            ring_r = 0.045
            ring_idx = 0
            while ring_r < 1.15:
                arc_len = 2.0 * math.pi * ring_r
                n_stones = max(6, int(round(arc_len / (sett_size + gap))))
                ang_step = (2.0 * math.pi) / n_stones
                ang_off = (0.5 * ang_step) if (ring_idx % 2 == 1) else 0.0
                for si in range(n_stones):
                    ang = ang_off + si * ang_step
                    if math.sin(ang) < -0.02:
                        continue
                    sx = ox + math.cos(ang) * ring_r
                    sy = oy + math.sin(ang) * ring_r
                    if owner_fan(sx, sy) != my_idx:
                        continue
                    wx = sx % TILE_SIZE
                    wy = sy % TILE_SIZE
                    if not is_free(wx, wy, 0.080):
                        continue
                    placed_xy.append((wx, wy))
                    sw = sett_size * rng.uniform(0.86, 1.04)
                    sh = sett_size * rng.uniform(0.82, 0.96)
                    z_top = rng.uniform(0.029, 0.044)
                    mb.add_box_periodic(
                        wx - sw * 0.5, wy - sh * 0.5, wx + sw * 0.5, wy + sh * 0.5,
                        z_bot=0.002, z_top=z_top, bevel_xy=0.011, bevel_z=0.012,
                        col=(rng.uniform(0.0, 1.0), rng.uniform(0.0, 1.0), rng.uniform(0.0, 1.0), 1.0),
                        mat_idx=0, wrap=True, rot_rad=ang + rng.uniform(-0.08, 0.08),
                        center_xy=(wx, wy), sub_x=2, sub_y=2,
                        disp_fn=lambda px, py, vx, vy, _z=rng.uniform(0.002, 0.005): _z * math.sin(vx * math.pi) * math.sin(vy * math.pi),
                    )
                ring_r += (sett_size + gap) * 0.92
                ring_idx += 1

    # Gap filler pass for crisp tiny wedge cobbles inside any leftover arch corners
    for _ in range(300):
        wx = rng.uniform(0.0, TILE_SIZE)
        wy = rng.uniform(0.0, TILE_SIZE)
        if not is_free(wx, wy, 0.072):
            continue
        placed_xy.append((wx, wy))
        sw = rng.uniform(0.056, 0.074)
        sh = rng.uniform(0.054, 0.070)
        z_top = rng.uniform(0.026, 0.039)
        mb.add_box_periodic(
            wx - sw * 0.5, wy - sh * 0.5, wx + sw * 0.5, wy + sh * 0.5,
            z_bot=0.002, z_top=z_top, bevel_xy=0.009, bevel_z=0.010,
            col=(rng.uniform(0.0, 1.0), rng.uniform(0.0, 1.0), rng.uniform(0.0, 1.0), 1.0),
            mat_idx=0, wrap=True, rot_rad=rng.uniform(0.0, math.pi),
            center_xy=(wx, wy), sub_x=2, sub_y=2,
            disp_fn=lambda px, py, vx, vy, _z=0.003: _z * math.sin(vx * math.pi) * math.sin(vy * math.pi),
        )

    # Multi-tone central-European granite sett shader
    m_gran, nt, bsdf = new_principled("Mat_AltstadtGranite")
    sr, sg, sb, _ = stonevar_channels(nt)
    n_speck = add_periodic_voronoi_4d(nt, 85.0, 85.0, randomness=0.95, feature="F1")
    n_micro = add_periodic_noise_4d(nt, 36.0, 36.0, detail=9.0, roughness=0.72)

    gc = val_ramp(nt, sr, [
        (0.0, rgb_srgb("#5c5d61")),
        (0.28, rgb_srgb("#706e6a")),
        (0.55, rgb_srgb("#827c74")),
        (0.78, rgb_srgb("#8d877d")),
        (1.0, rgb_srgb("#796e68")),
    ])
    gc = mix_rgba(nt, 0.16, gc, val_ramp(nt, n_speck.outputs["Color"], [(0.1, rgb_srgb("#3e3e40")), (0.9, rgb_srgb("#b6b0a6"))]))
    gc = mix_rgba(nt, val_ramp(nt, sb, [(0.74, 0.0), (1.0, 0.25)]), gc, rgb_srgb("#555a3c"))
    nt.links.new(gc, bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.0
    # Worn granite crowns stay matte-satin ~0.18..0.28 smoothness (Roughness 0.72..0.82)
    nt.links.new(val_ramp(nt, sg, [(0.0, 0.72), (1.0, 0.83)]), bsdf.inputs["Roughness"])
    attach_bump(nt, bsdf, mix_val(nt, 0.5, n_micro, n_speck.outputs["Distance"]), strength=0.30, distance=0.005)

    # Sandy dusty joint shader with sparse moss
    m_sand, nt2, bsdf2 = new_principled("Mat_CobbleSand")
    sn = add_periodic_noise_4d(nt2, 42.0, 42.0, detail=10.0, roughness=0.78)
    sm = add_periodic_noise_4d(nt2, 6.5, 6.5, detail=6.0, roughness=0.65)
    sc = val_ramp(nt2, sn, [(0.15, rgb_srgb("#3f3930")), (0.55, rgb_srgb("#595042")), (0.9, rgb_srgb("#6d6250"))])
    moss_s = val_ramp(nt2, sm, [(0.56, 0.0), (0.76, 0.62)])
    sc = mix_rgba(nt2, moss_s, sc, rgb_srgb("#404a2c"))
    nt2.links.new(sc, bsdf2.inputs["Base Color"])
    bsdf2.inputs["Metallic"].default_value = 0.0
    nt2.links.new(val_ramp(nt2, sn, [(0.0, 0.88), (1.0, 0.95)]), bsdf2.inputs["Roughness"])
    attach_bump(nt2, bsdf2, sn, strength=0.45, distance=0.005)

    obj = mb.build_object("High_CobbleAltstadtGranite", [m_gran, m_sand], smooth=True)
    return [obj], {"extrusion": 0.14, "max_ray_dist": 0.28, "cavity_darken": 0.34, "normal_strength": 1.20, "smooth_clamp": (0.06, 0.28)}


# ---------------------------------------------------------------------------
# 9. T_V4_Rail_BallastGravel (Angular Crushed Railway Ballast)
# ---------------------------------------------------------------------------

def build_rail_ballast():
    rng = random.Random(909)
    mb = MeshBuilder()

    # Deep dark railway sub-ballast dust bed
    mb.add_base_slab(z_top=0.004, col=(0.5, 0.5, 0.5, 1.0), mat_idx=1, sub=12,
                     disp_fn=lambda x, y: 0.003 * p_noise_2d(x, y, 91))

    # Layer 1: tightly packed lower angular crushed stones (2,200) so fewer black voids show
    for _ in range(2200):
        cx = rng.uniform(0.0, TILE_SIZE)
        cy = rng.uniform(0.0, TILE_SIZE)
        r = rng.uniform(0.030, 0.049)
        mb.add_rock_periodic(
            cx, cy, rng.uniform(0.014, 0.024),
            r * rng.uniform(0.75, 1.35), r * rng.uniform(0.70, 1.25), r * rng.uniform(0.45, 0.72),
            yaw=rng.uniform(0.0, math.pi * 2.0),
            pitch=rng.uniform(-0.85, 0.85),
            roll=rng.uniform(-0.85, 0.85),
            col=(rng.uniform(0.0, 1.0), rng.uniform(0.0, 1.0), rng.uniform(0.0, 1.0), 1.0),
            mat_idx=0, angular=True, rng=rng, wrap=True,
        )

    # Layer 2: proud top jagged interlocking granite ballast (1,600)
    for _ in range(1600):
        cx = rng.uniform(0.0, TILE_SIZE)
        cy = rng.uniform(0.0, TILE_SIZE)
        r = rng.uniform(0.022, 0.039)
        mb.add_rock_periodic(
            cx, cy, rng.uniform(0.027, 0.043),
            r * rng.uniform(0.70, 1.40), r * rng.uniform(0.65, 1.20), r * rng.uniform(0.42, 0.68),
            yaw=rng.uniform(0.0, math.pi * 2.0),
            pitch=rng.uniform(-0.95, 0.95),
            roll=rng.uniform(-0.95, 0.95),
            col=(rng.uniform(0.0, 1.0), rng.uniform(0.0, 1.0), rng.uniform(0.0, 1.0), 1.0),
            mat_idx=0, angular=True, rng=rng, wrap=True,
        )

    # Angular grey-brown granite ballast with subtle brake-rust dust & oil traces
    m_bal, nt, bsdf = new_principled("Mat_RailBallast")
    sr, sg, sb, _ = stonevar_channels(nt)
    n_micro = add_periodic_noise_4d(nt, 40.0, 40.0, detail=10.0, roughness=0.76)
    n_oil = add_periodic_noise_4d(nt, 4.5, 2.5, detail=6.0, roughness=0.60, phase_x=1.6)
    n_dust = add_periodic_noise_4d(nt, 6.0, 6.0, detail=7.0, roughness=0.65, phase_y=0.9)

    bc = val_ramp(nt, sr, [
        (0.0, rgb_srgb("#555350")),
        (0.32, rgb_srgb("#6d675f")),
        (0.65, rgb_srgb("#80786c")),
        (0.86, rgb_srgb("#8d8374")),
        (1.0, rgb_srgb("#735a49")),  # iron brake dust rust-brown stone
    ])
    bc = mix_rgba(nt, 0.24, bc, val_ramp(nt, n_micro, [(0.2, rgb_srgb("#413e3a")), (0.8, rgb_srgb("#a39a8c"))]))
    # Subtle dry autumn dust patches
    bc = mix_rgba(nt, val_ramp(nt, n_dust, [(0.56, 0.0), (0.84, 0.28)]), bc, rgb_srgb("#8a775b"))
    # Subtle dark oil soot patches
    oil_fac = val_ramp(nt, n_oil, [(0.66, 0.0), (0.86, 0.38)])
    bc = mix_rgba(nt, oil_fac, bc, rgb_srgb("#322f2c"))
    bc = mix_rgba(nt, val_ramp(nt, sb, [(0.82, 0.0), (1.0, 0.24)]), bc, rgb_srgb("#6f4d39"))
    nt.links.new(bc, bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.0
    rough = mix_val(nt, oil_fac, val_ramp(nt, sg, [(0.0, 0.80), (1.0, 0.92)]), 0.72)
    nt.links.new(rough, bsdf.inputs["Roughness"])
    attach_bump(nt, bsdf, n_micro, strength=0.44, distance=0.005)

    # Dusty granite sub-ballast dust voids (not pitch black!)
    m_void, nt2, bsdf2 = new_principled("Mat_RailBallastVoid")
    vn = add_periodic_noise_4d(nt2, 48.0, 48.0, detail=9.0, roughness=0.78)
    nt2.links.new(val_ramp(nt2, vn, [(0.1, rgb_srgb("#2e2b27")), (0.9, rgb_srgb("#4b443b"))]), bsdf2.inputs["Base Color"])
    bsdf2.inputs["Metallic"].default_value = 0.0
    bsdf2.inputs["Roughness"].default_value = 0.94

    obj = mb.build_object("High_RailBallastGravel", [m_bal, m_void], smooth=False)
    return [obj], {"extrusion": 0.16, "max_ray_dist": 0.30, "cavity_darken": 0.32, "normal_strength": 1.25, "smooth_clamp": (0.06, 0.24)}


# ---------------------------------------------------------------------------
# 10. T_V4_Plaza_GraniteSlabs (Calm Large-Format 1.2m Architectural Slabs)
# ---------------------------------------------------------------------------

def build_plaza_granite_slabs():
    rng = random.Random(1010)
    mb = MeshBuilder()

    # Crisp thin dark mortar/grit seam backing
    mb.add_base_slab(z_top=0.010, col=(0.5, 0.5, 0.5, 1.0), mat_idx=1, sub=2)

    # Large calm 1.2m architectural running-bond layout: 2 rows x 2 slabs per tile
    # (Reads as grand calm 1.2m plaza slabs, clearly distinct from small sidewalk paving!)
    rows = 2
    cols = 2
    sw = TILE_SIZE / cols
    sh = TILE_SIZE / rows
    joint = 0.010  # razor-clean thin architectural joint

    for r in range(rows):
        x_off = (0.5 * sw) if (r % 2 == 1) else 0.0
        for c in range(cols):
            x0 = x_off + c * sw + joint * 0.5
            x1 = x_off + (c + 1) * sw - joint * 0.5
            y0 = r * sh + joint * 0.5
            y1 = (r + 1) * sh - joint * 0.5
            mb.add_box_periodic(
                x0, y0, x1, y1, z_bot=0.008, z_top=0.026 + rng.uniform(-0.0008, 0.0008),
                bevel_xy=0.005, bevel_z=0.004,
                col=(rng.uniform(0.18, 0.85), rng.uniform(0.15, 0.85), 0.5, 1.0),
                mat_idx=0, wrap=True, sub_x=4, sub_y=4,
                disp_fn=lambda wx, wy, vx, vy, _s=(r * 19 + c * 7): 0.0006 * p_noise_2d(wx, wy, _s),
            )

    # Flamed architectural light granite / terrazzo shader
    m_slab, nt, bsdf = new_principled("Mat_PlazaGranite")
    sr, sg, _, _ = stonevar_channels(nt)
    n_terrazzo_a = add_periodic_voronoi_4d(nt, 110.0, 110.0, randomness=0.95, feature="F1")
    n_terrazzo_b = add_periodic_voronoi_4d(nt, 68.0, 68.0, randomness=0.95, feature="F1", phase_x=0.7)
    n_macro = add_periodic_noise_4d(nt, 3.5, 3.5, detail=5.0, roughness=0.52)
    n_micro = add_periodic_noise_4d(nt, 48.0, 48.0, detail=8.0, roughness=0.68)

    base = val_ramp(nt, sr, [
        (0.0, rgb_srgb("#9e9d96")),
        (0.5, rgb_srgb("#b2b0a8")),
        (1.0, rgb_srgb("#c4c1b7")),
    ])
    col = mix_rgba(nt, 0.24, base, val_ramp(nt, n_terrazzo_a.outputs["Color"], [
        (0.0, rgb_srgb("#71706c")),
        (0.45, rgb_srgb("#b7b4ac")),
        (0.85, rgb_srgb("#d2ccc0")),
        (1.0, rgb_srgb("#84827d")),
    ]))
    col = mix_rgba(nt, 0.16, col, val_ramp(nt, n_terrazzo_b.outputs["Color"], [
        (0.0, rgb_srgb("#60605e")),
        (0.6, rgb_srgb("#bcb9b2")),
        (1.0, rgb_srgb("#dbd7ce")),
    ]))
    col = mix_rgba(nt, 0.14, col, val_ramp(nt, n_macro, [(0.2, rgb_srgb("#94928a")), (0.8, rgb_srgb("#c9c6bd"))]))
    nt.links.new(col, bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.0
    # Honed / flamed granite: Smoothness 0.18..0.28 -> Roughness 0.72..0.82
    r_base = val_ramp(nt, sg, [(0.0, 0.72), (1.0, 0.81)])
    rough = mix_val(nt, 0.25, r_base, val_ramp(nt, n_micro, [(0.0, 0.70), (1.0, 0.84)]))
    nt.links.new(rough, bsdf.inputs["Roughness"])
    attach_bump(nt, bsdf, mix_val(nt, 0.5, n_micro, n_terrazzo_a.outputs["Distance"]), strength=0.22, distance=0.004)

    # Crisp thin fine-sand joint
    m_joint, nt2, bsdf2 = new_principled("Mat_PlazaJoint")
    jn = add_periodic_noise_4d(nt2, 36.0, 36.0, detail=7.0, roughness=0.70)
    nt2.links.new(val_ramp(nt2, jn, [(0.15, rgb_srgb("#4a4944")), (0.85, rgb_srgb("#626059"))]), bsdf2.inputs["Base Color"])
    bsdf2.inputs["Metallic"].default_value = 0.0
    bsdf2.inputs["Roughness"].default_value = 0.91

    obj = mb.build_object("High_PlazaGraniteSlabs", [m_slab, m_joint], smooth=False)
    return [obj], {"extrusion": 0.12, "max_ray_dist": 0.24, "cavity_darken": 0.26, "normal_strength": 1.05, "smooth_clamp": (0.12, 0.28)}


# ---------------------------------------------------------------------------
# Registry of All 10 Polish Materials
# ---------------------------------------------------------------------------

MATERIALS = [
    ("T_V4_Altstadt_Sandstone", build_altstadt_sandstone),
    ("T_V4_Altstadt_TimberFrame", build_altstadt_timberframe),
    ("T_V4_Clinic_FacadePanels", build_clinic_facadepanels),
    ("T_V4_Industrial_Corrugated", build_industrial_corrugated),
    ("T_V4_Concrete_ExposedWeathered", build_concrete_exposed),
    ("T_V4_Roof_TrapezoidMetal", build_roof_trapezoid),
    ("T_V4_Roof_BitumenGravel", build_roof_bitumen_gravel),
    ("T_V4_Cobble_AltstadtGranite", build_cobble_altstadt_granite),
    ("T_V4_Rail_BallastGravel", build_rail_ballast),
    ("T_V4_Plaza_GraniteSlabs", build_plaza_granite_slabs),
]


def configure_threads():
    scene = bpy.context.scene
    scene.render.threads_mode = "AUTO"


def bake_single(base_name, builder_fn, out_dir, size, ao_samples):
    t0 = time.time()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    configure_threads()
    low = make_bake_plane(f"Low_{base_name}", size=TILE_SIZE)
    high_objs, kwargs = builder_fn()
    res = baker.bake_relief_atlas_pbr(
        low_obj=low,
        high_objs=high_objs,
        out_tex_dir=out_dir,
        base_name=base_name,
        size=size,
        ao_samples=ao_samples,
        extrusion=kwargs.get("extrusion", 0.14),
        max_ray_dist=kwargs.get("max_ray_dist", 0.28),
        cavity_darken=kwargs.get("cavity_darken", 0.28),
        ao_floor=0.20,
        margin=2,
        normal_strength=kwargs.get("normal_strength", 1.1),
        smooth_clamp=kwargs.get("smooth_clamp", (0.08, 0.52)),
    )
    dt = time.time() - t0
    print(f"[POLISH BAKER] Finished {base_name} in {dt:.1f}s -> {out_dir}", flush=True)
    return res


def downsample_box(arr, factor):
    h, w, c = arr.shape
    nh, nw = h // factor, w // factor
    return arr[: nh * factor, : nw * factor, :].reshape(nh, factor, nw, factor, c).mean(axis=(1, 3))


def build_contact_sheet(tex_dir, out_path, names=None):
    """Builds a pure-NumPy 5x2 inspection sheet showing 2x2 tiled Albedo + Normal/AO/Smooth insets."""
    if names is None:
        names = [n for n, _ in MATERIALS]
    cols, rows = 5, 2
    cell_w, cell_h = 520, 400
    pad = 8
    out_w = cols * cell_w + (cols + 1) * pad
    out_h = rows * cell_h + (rows + 1) * pad

    sheet = np.zeros((out_h, out_w, 4), dtype=np.float32)
    sheet[:, :, 0] = 0.08
    sheet[:, :, 1] = 0.09
    sheet[:, :, 2] = 0.105
    sheet[:, :, 3] = 1.0

    # Tile size inside each cell: 2x2 tiled albedo = 256x256 (128 per repeat) on top-left
    # Plus 3 crisp 120x120 insets on right column: Normal, AO (Mask.G), Smoothness (Mask.A)
    alb_s = 256
    ins_s = 112

    bpy.ops.wm.read_factory_settings(use_empty=True)
    for idx, name in enumerate(names[: cols * rows]):
        r = idx // cols
        c = idx % cols
        x0 = pad + c * (cell_w + pad)
        y_top_from_top = pad + r * (cell_h + pad)
        y1 = out_h - y_top_from_top
        y0 = y1 - cell_h

        # Dark card background
        sheet[y0:y1, x0 : x0 + cell_w, :3] = 0.13

        alb_p = os.path.join(tex_dir, f"{name}_Albedo.png")
        nrm_p = os.path.join(tex_dir, f"{name}_Normal.png")
        msk_p = os.path.join(tex_dir, f"{name}_MaskMap.png")
        if not (os.path.exists(alb_p) and os.path.exists(nrm_p) and os.path.exists(msk_p)):
            baker.draw_label_on_rgba(sheet, f"MISSING {name}", x0 + 10, y_top_from_top + 10, scale=2)
            continue

        alb = baker.load_png_rgba(alb_p)
        nrm = baker.load_png_rgba(nrm_p)
        msk = baker.load_png_rgba(msk_p)

        # Downsample cleanly to target preview sizes
        f_half = max(1, alb.shape[0] // (alb_s // 2))
        alb_rep = downsample_box(alb, f_half)[: alb_s // 2, : alb_s // 2, :3]
        # 2x2 tiled preview to immediately expose any edge seam!
        alb_2x2 = np.tile(alb_rep, (2, 2, 1))
        ay0 = y0 + 26
        ay1 = ay0 + alb_s
        ax0 = x0 + 14
        sheet[ay0:ay1, ax0 : ax0 + alb_s, :3] = alb_2x2

        # Faint seam crosshair marker ticks right outside the 2x2 border
        mid_x = ax0 + alb_s // 2
        mid_y = ay0 + alb_s // 2
        sheet[ay0 - 5 : ay0, mid_x - 1 : mid_x + 1, :3] = (0.95, 0.72, 0.25)
        sheet[ay1 : ay1 + 5, mid_x - 1 : mid_x + 1, :3] = (0.95, 0.72, 0.25)
        sheet[mid_y - 1 : mid_y + 1, ax0 - 5 : ax0, :3] = (0.95, 0.72, 0.25)
        sheet[mid_y - 1 : mid_y + 1, ax0 + alb_s : ax0 + alb_s + 5, :3] = (0.95, 0.72, 0.25)

        # Single zoomed swatch of Normal / AO / Smoothness on right side
        f_ins = max(1, nrm.shape[0] // ins_s)
        nrm_s = downsample_box(nrm, f_ins)[:ins_s, :ins_s, :3]
        msk_s = downsample_box(msk, f_ins)[:ins_s, :ins_s, :]

        # Top-right: Normal
        ix0 = x0 + 286
        sheet[y0 + 240 : y0 + 240 + ins_s, ix0 : ix0 + ins_s, :3] = nrm_s
        # Mid-right: AO (Green)
        ao_rgb = np.repeat(msk_s[:, :, 1:2], 3, axis=2)
        sheet[y0 + 124 : y0 + 124 + ins_s, ix0 : ix0 + ins_s, :3] = ao_rgb
        # Bot-right: Smoothness (Alpha)
        sm_rgb = np.repeat(msk_s[:, :, 3:4], 3, axis=2)
        sheet[y0 + 8 : y0 + 8 + ins_s, ix0 : ix0 + ins_s, :3] = sm_rgb

        # Stats badge for Metallic & Smoothness means
        m_mean = float(msk[:, :, 0].mean())
        ao_mean = float(msk[:, :, 1].mean())
        sm_mean = float(msk[:, :, 3].mean())
        short = name.replace("T_V4_", "")
        baker.draw_label_on_rgba(sheet, short, x0 + 10, y_top_from_top + 8, scale=2)
        baker.draw_label_on_rgba(sheet, "2X2 TILED ALBEDO", x0 + 14, y_top_from_top + 38, scale=1, color=(0.82, 0.85, 0.90))
        baker.draw_label_on_rgba(sheet, "NRM", ix0 + 4, y_top_from_top + 48, scale=1)
        baker.draw_label_on_rgba(sheet, "AO", ix0 + 4, y_top_from_top + 164, scale=1)
        baker.draw_label_on_rgba(sheet, "SM", ix0 + 4, y_top_from_top + 280, scale=1)
        baker.draw_label_on_rgba(
            sheet, f"MET:{m_mean:.2f} AO:{ao_mean:.2f} SM:{sm_mean:.2f}",
            x0 + 12, y_top_from_top + 374, scale=1, color=(0.90, 0.94, 0.80),
        )

    baker.save_rgba_png(sheet, out_path, colorspace="Non-Color", alpha=False)
    print(f"[POLISH BAKER] Saved contact sheet: {out_path} ({out_w}x{out_h})", flush=True)


def parse_args():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1 :]
    else:
        argv = []
    ap = argparse.ArgumentParser(description="Bake 10 V4 polish PBR material sets (strictly export-free).")
    ap.add_argument("--out-dir", default=DEFAULT_OUT_DIR)
    ap.add_argument("--size", type=int, default=2048)
    ap.add_argument("--ao-samples", type=int, default=10)
    ap.add_argument("--only", default="")
    ap.add_argument("--contact-sheet", default="")
    ap.add_argument("--contact-sheet-only", action="store_true")
    return ap.parse_args(argv)


def main():
    args = parse_args()
    os.makedirs(args.out_dir, exist_ok=True)
    only_set = {s.strip() for s in args.only.split(",") if s.strip()} if args.only else set()

    if not args.contact_sheet_only:
        t_all = time.time()
        for name, builder_fn in MATERIALS:
            if only_set and name not in only_set:
                continue
            bake_single(name, builder_fn, args.out_dir, size=args.size, ao_samples=args.ao_samples)
        print(f"[POLISH BAKER] All requested bakes finished in {time.time() - t_all:.1f}s", flush=True)

    if args.contact_sheet:
        build_contact_sheet(args.out_dir, args.contact_sheet)


if __name__ == "__main__":
    main()
