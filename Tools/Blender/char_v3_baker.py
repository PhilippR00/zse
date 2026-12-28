"""
ZSE Character-Pipeline v3 PBR & Atlas Baker (STRICT EXPORT-FREE, Pure bpy + numpy, 0 PIL)

Consolidates every character into at most 2 PBR texture sets (+ shared detail normals):
  - Set A (Head/Skin): real locally-installed MPFB2 CC0 skin diffuse + Cycles self-AO
    + anatomical wrinkle/pore OpenGL normal + packed MaskMap [R=M, G=AO, B=DirtBlood, A=S]
  - Set B (Outfit/Gear Atlas): deterministic non-overlapping UVAtlas across all garments
    & GearKit pieces (returning exact affine UV transforms so FP_Viktor_Arms stays 1:1 synced!)
    with Albedo, OpenGL Normal, packed MaskMap, and Co-op ZoneMask [R=Jacket, G=Pants/Beanie, B=Patch]
  - Hair/Beard/Brows/Lashes 4-quadrant RGBA Atlas
  - Procedural seamless 256x256 micro-detail normals (skin pores + cloth weave)
  - Realistic polar eye texture generator

STRICT SINGLE-OWNER RULE:
This module is strictly export-free and uses only bpy, bmesh, mathutils, and numpy (no PIL).
"""

import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector

from bl_ext.user_default.mpfb.services.assetservice import AssetService


# ---------------------------------------------------------------------------
# Pure bpy + NumPy Image I/O (Zero PIL, Zero AgX Color Corruption)
# ---------------------------------------------------------------------------

def _load_rgba(path, target_size=None):
    """Loads a PNG/JPG into (H, W, 4) float32 [0..1] (row 0 = bottom, Blender UV origin)."""
    abs_p = os.path.abspath(path)
    img = bpy.data.images.load(abs_p, check_existing=False)
    try:
        if target_size is not None:
            tw, th = (target_size, target_size) if isinstance(target_size, int) else target_size
            if img.size[0] != tw or img.size[1] != th:
                img.scale(tw, th)
        w, h = img.size[0], img.size[1]
        buf = np.empty(w * h * 4, dtype=np.float32)
        img.pixels.foreach_get(buf)
        return buf.reshape((h, w, 4)).copy()
    finally:
        bpy.data.images.remove(img)


def _save_rgba(arr, out_path, alpha=False):
    """
    Saves a (H, W, 4) float32 [0..1] array (row 0 = bottom) straight to 8-bit PNG
    with ZERO view-transform / double-gamma conversion (colorspace='Non-Color' raw bytes).
    Callers supply sRGB-encoded values for Albedo maps and linear values for data maps.
    """
    h, w, _ = arr.shape
    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    img = bpy.data.images.new("_V3TmpSave", width=w, height=h, alpha=alpha)
    try:
        img.colorspace_settings.name = "Non-Color"
        img.pixels.foreach_set(np.clip(arr, 0.0, 1.0).astype(np.float32).ravel())
        img.filepath_raw = abs_out
        img.file_format = "PNG"
        img.save(filepath=abs_out)
    finally:
        bpy.data.images.remove(img)
    return abs_out


def _box_blur_2d(arr, radius=3):
    """Fast periodic separable box blur in pure NumPy."""
    k = 2 * radius + 1
    acc = np.zeros_like(arr, dtype=np.float32)
    for dy in range(-radius, radius + 1):
        acc += np.roll(arr, dy, axis=0)
    acc /= float(k)
    out = np.zeros_like(arr, dtype=np.float32)
    for dx in range(-radius, radius + 1):
        out += np.roll(acc, dx, axis=1)
    return out / float(k)


def _tileable_fbm(size, seed=17, octaves=(4, 8, 16, 32)):
    """Deterministic seamlessly-tileable multi-octave height field [0..1] in pure NumPy."""
    rng = np.random.default_rng(seed)
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32) / float(size)
    acc = np.zeros((size, size), dtype=np.float32)
    amp = 1.0
    amp_sum = 0.0
    for freq in octaves:
        grid = rng.random((freq, freq), dtype=np.float32)
        gy = yy * freq
        gx = xx * freq
        iy0 = np.floor(gy).astype(np.int32) % freq
        ix0 = np.floor(gx).astype(np.int32) % freq
        iy1 = (iy0 + 1) % freq
        ix1 = (ix0 + 1) % freq
        fy = gy - np.floor(gy)
        fx = gx - np.floor(gx)
        sy = fy * fy * (3.0 - 2.0 * fy)
        sx = fx * fx * (3.0 - 2.0 * fx)
        v00 = grid[iy0, ix0]
        v10 = grid[iy0, ix1]
        v01 = grid[iy1, ix0]
        v11 = grid[iy1, ix1]
        top = v00 * (1.0 - sx) + v10 * sx
        bot = v01 * (1.0 - sx) + v11 * sx
        acc += (top * (1.0 - sy) + bot * sy) * amp
        amp_sum += amp
        amp *= 0.55
    acc /= max(1e-6, amp_sum)
    lo, hi = float(acc.min()), float(acc.max())
    return (acc - lo) / max(1e-6, hi - lo)


def _height_to_opengl_normal(height, strength=2.2):
    """Converts a seamlessly-tileable height map [0..1] into OpenGL (+Y up) tangent-space normal RGBA."""
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nx = -dx
    ny = -dy
    nz = np.ones_like(height, dtype=np.float32)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    out = np.ones((height.shape[0], height.shape[1], 4), dtype=np.float32)
    out[:, :, 0] = nx * inv_len * 0.5 + 0.5
    out[:, :, 1] = ny * inv_len * 0.5 + 0.5
    out[:, :, 2] = nz * inv_len * 0.5 + 0.5
    return out


def _linear_to_srgb(arr):
    c = np.clip(arr, 0.0, 1.0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1.0 / 2.4) - 0.055).astype(np.float32)


def _srgb_to_linear(arr):
    c = np.clip(arr, 0.0, 1.0)
    return np.where(c <= 0.04045, c / 12.92, np.power((c + 0.055) / 1.055, 2.4)).astype(np.float32)


def _smoothstep_np(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0 + 1e-8), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _resolve_skin_diffuse_path(skin_stem):
    AssetService.update_all_asset_lists()
    needle = skin_stem.strip().lower()
    for p in AssetService.list_mhmat_assets("skins"):
        ps = str(p)
        if os.path.splitext(os.path.basename(ps))[0].lower() == needle:
            sdir = os.path.dirname(ps)
            with open(ps, "r", encoding="utf-8", errors="ignore") as fh:
                for line in fh:
                    st = line.strip()
                    if st.lower().startswith("diffusetexture"):
                        parts = st.split(None, 1)
                        if len(parts) == 2:
                            cand = os.path.join(sdir, parts[1].strip())
                            if os.path.isfile(cand):
                                return os.path.abspath(cand)
            for fn in sorted(os.listdir(sdir)):
                if fn.lower().endswith((".png", ".jpg", ".tga")):
                    return os.path.abspath(os.path.join(sdir, fn))
    raise FileNotFoundError(f"MPFB2 skin diffuse for '{skin_stem}' not found.")


def _find_mh_maps_in_dir(asset_dir):
    """Auto-discovers diffuse, normal, and AO maps inside an MPFB2 asset directory."""
    if not asset_dir or not os.path.isdir(asset_dir):
        return {"diffuse": None, "normal": None, "ao": None}
    res = {"diffuse": None, "normal": None, "ao": None}
    files = sorted(os.listdir(asset_dir))
    for fn in files:
        low = fn.lower()
        if not low.endswith((".png", ".jpg", ".tga")):
            continue
        fp = os.path.abspath(os.path.join(asset_dir, fn))
        if "norm" in low:
            res["normal"] = fp
        elif "_ao" in low or low.endswith("ao.png"):
            res["ao"] = fp
        elif "spec" in low or "bump" in low:
            continue
        elif res["diffuse"] is None:
            res["diffuse"] = fp
    return res


# ---------------------------------------------------------------------------
# 1. Shared Seamless Micro-Detail Normals (Skin Pores & Cloth Weave)
# ---------------------------------------------------------------------------

def ensure_shared_character_detail_normals(tex_dir, size=256):
    """
    Procedurally generates two seamlessly-tileable OpenGL tangent-space detail normals:
      - T_Char_Detail_SkinPores_Normal.png
      - T_Char_Detail_ClothWeave_Normal.png
    """
    os.makedirs(tex_dir, exist_ok=True)
    skin_path = os.path.abspath(os.path.join(tex_dir, "T_Char_Detail_SkinPores_Normal.png"))
    cloth_path = os.path.abspath(os.path.join(tex_dir, "T_Char_Detail_ClothWeave_Normal.png"))

    # Skin pores: dense fine toroidal cellular micro-relief (subtle, ZERO orange-peel!)
    rng = np.random.default_rng(4207)
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32) / float(size)
    grid_n = 48
    # Jittered grid seed per cell for uniform organic human skin-pore packing (fast 3x3 wrap!)
    jx = rng.uniform(0.18, 0.82, (grid_n, grid_n)).astype(np.float32)
    jy = rng.uniform(0.18, 0.82, (grid_n, grid_n)).astype(np.float32)
    gx = xx * grid_n
    gy = yy * grid_n
    cx = np.floor(gx).astype(np.int32)
    cy = np.floor(gy).astype(np.int32)
    d1 = np.full((size, size), 10.0, dtype=np.float32)
    d2 = np.full((size, size), 10.0, dtype=np.float32)
    for oy in (-1, 0, 1):
        for ox in (-1, 0, 1):
            nx = (cx + ox) % grid_n
            ny = (cy + oy) % grid_n
            px = (cx + ox) + jx[ny, nx]
            py = (cy + oy) + jy[ny, nx]
            dist = np.sqrt((gx - px) ** 2 + (gy - py) ** 2)
            # Track closest (d1) & second-closest (d2) for Voronoi ridge skin micro-texture
            m1 = dist < d1
            d2 = np.where(m1, d1, np.minimum(d2, dist))
            d1 = np.where(m1, dist, d1)
    # Soft pore pits + fine polygonal skin ridges + delicate FBM variation
    ridge = np.clip((d2 - d1) * 1.8, 0.0, 1.0)
    pore_pit = np.clip(d1 * 1.65, 0.0, 1.0)
    micro_fbm = _tileable_fbm(size, seed=103, octaves=(8, 16, 32, 64))
    skin_h = pore_pit * 0.42 + ridge * 0.28 + micro_fbm * 0.30
    _save_rgba(_height_to_opengl_normal(skin_h, strength=0.45), skin_path, alpha=False)

    # Cloth weave: crisp twill / canvas warp-and-weft crossing with subtle yarn jitter
    u_freq = 32.0
    v_freq = 32.0
    jitter = _tileable_fbm(size, seed=311, octaves=(8, 16, 32)) * 0.14
    warp = 0.5 + 0.5 * np.cos(2.0 * math.pi * (xx * u_freq + jitter))
    weft = 0.5 + 0.5 * np.cos(2.0 * math.pi * (yy * v_freq - jitter))
    checker = np.sin(2.0 * math.pi * (xx * u_freq * 0.5 + yy * v_freq * 0.5)) >= 0.0
    weave_h = np.where(checker, warp * 0.78 + weft * 0.22, weft * 0.78 + warp * 0.22)
    weave_h = weave_h * 0.85 + _tileable_fbm(size, seed=509, octaves=(16, 32)) * 0.15
    _save_rgba(_height_to_opengl_normal(weave_h, strength=1.9), cloth_path, alpha=False)

    print(f"[CHAR V3 BAKER] Shared detail normals ready: {os.path.basename(skin_path)}, {os.path.basename(cloth_path)}")
    return {"skinPores": skin_path, "clothWeave": cloth_path}


# ---------------------------------------------------------------------------
# 2. Set A — Real MPFB2 Skin Head Baker
# ---------------------------------------------------------------------------

def _paint_head_landmark_attrs(head_obj, rig, stubble_strength=0.45):
    """
    Paints vertex color landmark mask 'MaskV3Head' on head_obj:
      R = beard/stubble zone (strictly jaw, chin, mustache, sideburns)
      G = forehead / nasolabial / crow's feet wrinkle zone
      B = oily specular T-zone (forehead, nose bridge, lips)
      A = neck/lower-cheek dirt/crevice mask
    """
    mesh = head_obj.data
    n_verts = len(mesh.vertices)
    left_eye = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    right_eye = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    eye_z = 0.5 * (left_eye.z + right_eye.z)
    eye_x = 0.5 * (abs(left_eye.x) + abs(right_eye.x))
    eye_y = 0.5 * (left_eye.y + right_eye.y)
    head_base = Vector(rig.data.bones["mixamorig:Head"].head_local)
    neck_base = Vector(rig.data.bones["mixamorig:Neck"].head_local)

    lip_z = eye_z - 0.068
    if "lips" in head_obj.vertex_groups:
        lidx = head_obj.vertex_groups["lips"].index
        lpts = [v.co.z for v in mesh.vertices if any(g.group == lidx and g.weight > 0.5 for g in v.groups)]
        if lpts:
            lip_z = sum(lpts) / len(lpts)

    def ss(e0, e1, x):
        t = max(0.0, min(1.0, (x - e0) / (e1 - e0 + 1e-8)))
        return t * t * (3.0 - 2.0 * t)

    def gauss(val, c, s):
        d = (val - c) / max(1e-5, s)
        return math.exp(-0.5 * d * d)

    ca = mesh.color_attributes.get("MaskV3Head") or mesh.color_attributes.new("MaskV3Head", "FLOAT_COLOR", "CORNER")
    vm = np.zeros((n_verts, 4), dtype=np.float32)

    for v in mesh.vertices:
        p = v.co
        ax = abs(p.x)
        # Front factor (-Y is forward in Blender!)
        t_front = max(0.0, min(1.0, ((eye_y + 0.060) - p.y) / 0.085))
        front = t_front * t_front * (3.0 - 2.0 * t_front)

        # Groomed stubble shadow extending slightly above beard edge for seamless skin -> stubble -> 3D beard blend
        cheek_line = lip_z + 0.024 + 0.36 * ax
        below_line = 1.0 - ss(cheek_line - 0.014, cheek_line + 0.014, p.z)
        above_neck = ss(neck_base.z + 0.018, neck_base.z + 0.056, p.z)
        mustache = gauss(p.z, lip_z + 0.013, 0.009) * (1.0 - ss(0.024, 0.042, ax)) * front
        mouth_r = math.sqrt((ax / 0.023) ** 2 + ((p.z - lip_z) / 0.0068) ** 2)
        lip_cut = ss(0.76, 1.10, mouth_r)
        stubble = min(1.0, max(below_line * above_neck * front * 0.92, mustache * 0.88)) * lip_cut * float(stubble_strength)

        # Wrinkle zone: forehead lines, outer eye crow's feet, nasolabial folds
        forehead = gauss(p.z, eye_z + 0.046, 0.020) * (1.0 - ss(0.036, 0.062, ax)) * front
        crows = gauss(ax, eye_x + 0.025, 0.014) * gauss(p.z, eye_z - 0.002, 0.014) * front
        nasolab = gauss(ax, 0.024 + max(0.0, (eye_z - 0.02 - p.z) * 0.25), 0.008) * ss(lip_z - 0.010, eye_z - 0.016, p.z) * (1.0 - ss(eye_z - 0.010, eye_z + 0.002, p.z)) * front
        wrinkle = min(1.0, max(forehead * 1.0, crows * 0.85, nasolab * 0.92))

        # T-zone smoothness (forehead center, nose bridge, lips)
        nose_t = gauss(ax, 0.0, 0.015) * ss(lip_z + 0.012, eye_z - 0.004, p.z) * (1.0 - ss(eye_z + 0.008, eye_z + 0.020, p.z)) * front
        lips_t = (1.0 - ss(0.72, 1.08, mouth_r)) * front
        tzone = min(1.0, max(forehead * 0.65, nose_t * 0.85, lips_t * 0.95))

        # Weathering mask: subtle cheek/nose warmth (encoded low), neck dirt, under-eye fatigue!
        neck_dirt = (1.0 - ss(neck_base.z + 0.01, head_base.z + 0.035, p.z)) * ss(neck_base.z - 0.08, neck_base.z + 0.01, p.z)
        under_eye = gauss(ax, eye_x, 0.016) * gauss(p.z, eye_z - 0.014, 0.007) * front
        cheek_warm = gauss(ax, 0.038, 0.020) * gauss(p.z, eye_z - 0.024, 0.018) * front
        dirt_aff = min(1.0, max(neck_dirt * 0.85, under_eye * 0.65, cheek_warm * 0.45, stubble * 0.35))

        vm[v.index] = (stubble, wrinkle, tzone, dirt_aff)

    for poly in mesh.polygons:
        for li in poly.loop_indices:
            ca.data[li].color = tuple(vm[mesh.loops[li].vertex_index])
    return ca


def _cycles_bake_image(obj, bake_type, size, samples=16, margin=12, use_clear=True, float_buffer=False):
    """Runs a Cycles bake on obj's active UV layer and returns (H, W, 4) float32 numpy array."""
    # Clear stale custom split normals on all scene meshes to prevent Blender 5.0.1 OIIO ustring crash
    for sc_obj in bpy.data.objects:
        if sc_obj.type == "MESH" and "custom_normal" in sc_obj.data.attributes:
            bpy.ops.object.select_all(action="DESELECT")
            sc_obj.select_set(True)
            bpy.context.view_layer.objects.active = sc_obj
            bpy.ops.mesh.customdata_custom_splitnormals_clear()

    scene = bpy.context.scene
    prev_engine = scene.render.engine
    prev_samples = scene.cycles.samples
    prev_device = scene.cycles.device
    prev_denoise = scene.cycles.use_denoising
    prev_margin = scene.render.bake.margin
    prev_clear = scene.render.bake.use_clear
    prev_nspace = scene.render.bake.normal_space
    prev_nr, prev_ng, prev_nb = scene.render.bake.normal_r, scene.render.bake.normal_g, scene.render.bake.normal_b

    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = int(samples)
    scene.cycles.use_denoising = False
    scene.render.bake.margin = int(margin)
    scene.render.bake.use_clear = use_clear

    img = bpy.data.images.new(
        f"_V3Bake_{obj.name}_{bake_type}", width=size, height=size, alpha=False, float_buffer=float_buffer
    )
    img.colorspace_settings.name = "Non-Color"

    # Ensure at least one material exists, then inject active image target node into every slot
    temp_fallback_mat = None
    orig_mats_backup = None
    if not obj.data.materials or all(m is None for m in obj.data.materials):
        orig_mats_backup = list(obj.data.materials)
        temp_fallback_mat = bpy.data.materials.new(f"_V3BakeFallback_{obj.name}")
        temp_fallback_mat.use_nodes = True
        obj.data.materials.clear()
        obj.data.materials.append(temp_fallback_mat)

    injected = []
    for mat in obj.data.materials:
        if mat is None or not mat.use_nodes:
            continue
        nt = mat.node_tree
        tex_node = nt.nodes.new("ShaderNodeTexImage")
        tex_node.image = img
        for n in nt.nodes:
            n.select = False
        tex_node.select = True
        nt.nodes.active = tex_node
        injected.append((nt, tex_node))

    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.context.view_layer.update()

    try:
        if bake_type == "NORMAL":
            scene.render.bake.normal_space = "TANGENT"
            scene.render.bake.normal_r = "POS_X"
            scene.render.bake.normal_g = "POS_Y"  # OpenGL (+Y up) for Unity URP
            scene.render.bake.normal_b = "POS_Z"
            bpy.ops.object.bake(type="NORMAL")
        elif bake_type == "AO":
            bpy.ops.object.bake(type="AO")
        else:
            bpy.ops.object.bake(type="EMIT")
        buf = np.empty(size * size * 4, dtype=np.float32)
        img.pixels.foreach_get(buf)
        return buf.reshape((size, size, 4)).copy()
    finally:
        for nt, tex_node in injected:
            if tex_node.name in nt.nodes:
                nt.nodes.remove(tex_node)
        if temp_fallback_mat is not None:
            obj.data.materials.clear()
            for m in (orig_mats_backup or []):
                obj.data.materials.append(m)
            bpy.data.materials.remove(temp_fallback_mat)
        bpy.data.images.remove(img)
        scene.render.engine = prev_engine
        scene.cycles.samples = prev_samples
        scene.cycles.device = prev_device
        scene.cycles.use_denoising = prev_denoise
        scene.render.bake.margin = prev_margin
        scene.render.bake.use_clear = prev_clear
        scene.render.bake.normal_space = prev_nspace
        scene.render.bake.normal_r, scene.render.bake.normal_g, scene.render.bake.normal_b = prev_nr, prev_ng, prev_nb


def _bake_head_mask_channel(head_obj, size):
    """Bakes vertex color attribute 'MaskV3Head' cleanly to an array via Cycles EMIT."""
    orig_mats = list(head_obj.data.materials)
    mat = bpy.data.materials.new("_TmpMaskHeadEmit")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "MaskV3Head"
    nt.links.new(attr.outputs["Color"], emit.inputs["Color"])
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
    head_obj.data.materials.clear()
    head_obj.data.materials.append(mat)
    try:
        rgb = _cycles_bake_image(head_obj, "EMIT", size, samples=4, margin=12)
        # Alpha channel baked separately because Attribute.Color only carries RGB
        nt.links.new(attr.outputs["Alpha"], emit.inputs["Color"])
        alpha_arr = _cycles_bake_image(head_obj, "EMIT", size, samples=4, margin=12)
        rgb[:, :, 3] = alpha_arr[:, :, 0]
        return rgb
    finally:
        head_obj.data.materials.clear()
        for m in orig_mats:
            head_obj.data.materials.append(m)
        bpy.data.materials.remove(mat)


def _bake_head_wrinkle_normal(head_obj, size, samples=12):
    """Bakes organic pores + forehead/nasolabial/crow's-feet wrinkles in Cycles (OpenGL +Y tangent normal)."""
    orig_mats = list(head_obj.data.materials)
    mat = bpy.data.materials.new("_TmpHeadNormalBake")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "MaskV3Head"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(attr.outputs["Color"], sep.inputs["Color"])

    # Fine organic skin pores
    n_pores = nt.nodes.new("ShaderNodeTexNoise")
    n_pores.inputs["Scale"].default_value = 390.0
    n_pores.inputs["Detail"].default_value = 7.0
    n_pores.inputs["Roughness"].default_value = 0.65
    nt.links.new(tc.outputs["Object"], n_pores.inputs["Vector"])

    # Horizontal forehead & subtle expression waves masked by wrinkle vertex color (G)
    wave = nt.nodes.new("ShaderNodeTexWave")
    wave.wave_type = "BANDS"
    wave.bands_direction = "Z"
    wave.inputs["Scale"].default_value = 46.0
    wave.inputs["Distortion"].default_value = 4.2
    wave.inputs["Detail"].default_value = 3.0
    nt.links.new(tc.outputs["Object"], wave.inputs["Vector"])

    # Fine stubble follicle bump masked by stubble vertex color (R)
    n_stub = nt.nodes.new("ShaderNodeTexNoise")
    n_stub.inputs["Scale"].default_value = 620.0
    n_stub.inputs["Detail"].default_value = 8.0
    nt.links.new(tc.outputs["Object"], n_stub.inputs["Vector"])

    mul_w = nt.nodes.new("ShaderNodeMath")
    mul_w.operation = "MULTIPLY"
    nt.links.new(wave.outputs["Fac"], mul_w.inputs[0])
    nt.links.new(sep.outputs["Green"], mul_w.inputs[1])

    mul_s = nt.nodes.new("ShaderNodeMath")
    mul_s.operation = "MULTIPLY"
    nt.links.new(n_stub.outputs["Fac"], mul_s.inputs[0])
    nt.links.new(sep.outputs["Red"], mul_s.inputs[1])

    add1 = nt.nodes.new("ShaderNodeMath")
    add1.operation = "ADD"
    nt.links.new(n_pores.outputs["Fac"], add1.inputs[0])
    mul_w_str = nt.nodes.new("ShaderNodeMath")
    mul_w_str.operation = "MULTIPLY"
    mul_w_str.inputs[1].default_value = 0.45
    nt.links.new(mul_w.outputs["Value"], mul_w_str.inputs[0])
    nt.links.new(mul_w_str.outputs["Value"], add1.inputs[1])

    add2 = nt.nodes.new("ShaderNodeMath")
    add2.operation = "ADD"
    nt.links.new(add1.outputs["Value"], add2.inputs[0])
    mul_s_str = nt.nodes.new("ShaderNodeMath")
    mul_s_str.operation = "MULTIPLY"
    mul_s_str.inputs[1].default_value = 0.95
    nt.links.new(mul_s.outputs["Value"], mul_s_str.inputs[0])
    nt.links.new(mul_s_str.outputs["Value"], add2.inputs[1])

    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.52
    bump.inputs["Distance"].default_value = 0.0020
    nt.links.new(add2.outputs["Value"], bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    head_obj.data.materials.clear()
    head_obj.data.materials.append(mat)
    try:
        return _cycles_bake_image(head_obj, "NORMAL", size, samples=samples, margin=12)
    finally:
        head_obj.data.materials.clear()
        for m in orig_mats:
            head_obj.data.materials.append(m)
        bpy.data.materials.remove(mat)


def _bake_object_position_map(obj, size):
    """Bakes exact local/object 3D vertex positions (x, y, z) into UV space for razor-sharp 3D wounds & weathering."""
    orig_mats = list(obj.data.materials)
    mat = bpy.data.materials.new("_TmpObjPosEmit")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    geom = nt.nodes.new("ShaderNodeNewGeometry")
    # Encode [-2.5..2.5] -> [0..1] safely (zero negative clamping in non-float images!)
    m_add = nt.nodes.new("ShaderNodeVectorMath")
    m_add.operation = "ADD"
    m_add.inputs[1].default_value = (2.5, 2.5, 2.5)
    m_mul = nt.nodes.new("ShaderNodeVectorMath")
    m_mul.operation = "SCALE"
    m_mul.inputs["Scale"].default_value = 0.2
    nt.links.new(geom.outputs["Position"], m_add.inputs[0])
    nt.links.new(m_add.outputs["Vector"], m_mul.inputs[0])
    nt.links.new(m_mul.outputs["Vector"], emit.inputs["Color"])
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    # Assign IN-PLACE so material_index stays untouched
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        for si in range(len(obj.data.materials)):
            obj.data.materials[si] = mat
    try:
        enc = _cycles_bake_image(obj, "EMIT", size, samples=2, margin=6, float_buffer=True)
        pos = enc[:, :, :3] * 5.0 - 2.5
        return pos
    finally:
        for si, m in enumerate(orig_mats):
            if si < len(obj.data.materials):
                obj.data.materials[si] = m
            else:
                obj.data.materials.append(m)
        while len(obj.data.materials) > len(orig_mats):
            obj.data.materials.pop()
        bpy.data.materials.remove(mat)


def _blend_tangent_normal_perturb(norm_rgba, dh_dx, dh_dy, strength=1.0):
    """Adds an analytic height-derivative normal perturbation directly into OpenGL (+Y) tangent-space normal RGBA."""
    nx = (norm_rgba[:, :, 0] * 2.0 - 1.0) - dh_dx * strength
    ny = (norm_rgba[:, :, 1] * 2.0 - 1.0) - dh_dy * strength
    nz = np.maximum(0.12, norm_rgba[:, :, 2] * 2.0 - 1.0)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    out = norm_rgba.copy()
    out[:, :, 0] = nx * inv_len * 0.5 + 0.5
    out[:, :, 1] = ny * inv_len * 0.5 + 0.5
    out[:, :, 2] = nz * inv_len * 0.5 + 0.5
    out[:, :, 3] = 1.0
    return out


def _resolve_wound_center(zone, side, rig):
    """Returns exact 3D anatomical center (Vector) for a declarative wound zone on any rig height."""
    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_r = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    eye_z = 0.5 * (eye_l.z + eye_r.z)
    eye_y = 0.5 * (eye_l.y + eye_r.y)
    eye_x = 0.5 * (abs(eye_l.x) + abs(eye_r.x))
    neck_p = Vector(rig.data.bones["mixamorig:Neck"].head_local)
    sign_x = -1.0 if side == "right" else (1.0 if side == "left" else 0.0)

    if zone == "cheek":
        return Vector((sign_x * (eye_x + 0.015), eye_y - 0.008, eye_z - 0.036)), Vector((sign_x * 0.65, -0.75, 0.0)).normalized()
    if zone == "brow":
        return Vector((sign_x * (eye_x + 0.008), eye_y - 0.010, eye_z + 0.024)), Vector((sign_x * 0.35, -0.92, 0.18)).normalized()
    if zone == "nose":
        return Vector((sign_x * 0.004, eye_y - 0.024, eye_z - 0.024)), Vector((0.0, -1.0, 0.10)).normalized()
    if zone == "upper_lip":
        return Vector((sign_x * 0.016, eye_y - 0.014, eye_z - 0.056)), Vector((sign_x * 0.32, -0.94, 0.0)).normalized()
    if zone == "midriff":
        hip_z = rig.data.bones["mixamorig:Hips"].head_local.z if "mixamorig:Hips" in rig.data.bones else 0.90
        return Vector((sign_x * 0.068, eye_y + 0.040, hip_z + 0.165)), Vector((sign_x * 0.42, -0.90, 0.0)).normalized()
    if zone == "temple":
        return Vector((sign_x * (eye_x + 0.034), eye_y + 0.016, eye_z + 0.022)), Vector((sign_x * 0.85, -0.50, 0.1)).normalized()
    if zone == "forehead":
        return Vector((sign_x * 0.028, eye_y - 0.006, eye_z + 0.056)), Vector((sign_x * 0.3, -0.92, 0.25)).normalized()
    if zone == "jaw":
        return Vector((sign_x * 0.036, eye_y - 0.005, eye_z - 0.088)), Vector((sign_x * 0.55, -0.82, -0.15)).normalized()
    if zone == "neck":
        return Vector((sign_x * 0.032, eye_y + 0.035, neck_p.z + 0.035)), Vector((sign_x * 0.72, -0.68, 0.0)).normalized()
    if zone == "forearm":
        bn = "mixamorig:RightForeArm" if side == "right" else "mixamorig:LeftForeArm"
        b = rig.data.bones[bn]
        return b.head_local.lerp(b.tail_local, 0.46), Vector((sign_x * 0.4, -0.88, 0.25)).normalized()
    if zone == "hand":
        bn = "mixamorig:RightHand" if side == "right" else "mixamorig:LeftHand"
        b = rig.data.bones[bn]
        return b.head_local.lerp(b.tail_local, 0.55), Vector((sign_x * 0.3, -0.9, 0.3)).normalized()
    if zone == "knee":
        bn = "mixamorig:RightLeg" if side == "right" else "mixamorig:LeftLeg"
        return Vector(rig.data.bones[bn].head_local) + Vector((0.0, -0.052, 0.0)), Vector((0.0, -1.0, 0.0))
    if zone == "foot":
        bn = "mixamorig:RightFoot" if side == "right" else "mixamorig:LeftFoot"
        return Vector(rig.data.bones[bn].head_local) + Vector((0.0, -0.065, -0.015)), Vector((0.0, -0.6, 0.8)).normalized()
    return Vector((sign_x * 0.03, eye_y - 0.01, eye_z - 0.02)), Vector((0.0, -1.0, 0.0))


def _apply_zombie_head_and_body_effects(
    alb_lin, norm_arr, mask_rgba, head_obj, rig, zombie_preset, albedo_size, map_size
):
    """
    Applies true 3D-projected necrotic horror details onto Set A (Head + bare hands/forearms/knees/feet):
      - Hollowed bloodshot orbital sockets
      - Dried & glistening blood smears around mouth/chin/jaw
      - Dirty bruised knuckles, knees & bare feet
      - TRUE OPENGL NORMAL-MAP WOUNDS (recessed gash + raised swollen rim + jagged tear relief!)
        with coagulated dark crimson (#260504) core, bruised purple-slate rim, MaskMap.B=0.85..1.0,
        and MaskMap.A wet glossy blood (0.72..0.84) vs matte necrotic skin (0.14..0.24)!
    """
    pos_map = _bake_object_position_map(head_obj, map_size)
    # Valid UV coverage mask (unbaked empty pixels sit at encoded 0 => decoded -2.5)
    valid_m = (pos_map[:, :, 2] > -0.5).astype(np.float32)

    def _upsize_pos(p_arr, tgt):
        if p_arr.shape[0] == tgt:
            return p_arr
        rgba = np.ones((p_arr.shape[0], p_arr.shape[1], 4), dtype=np.float32)
        rgba[:, :, :3] = (p_arr + 2.5) * 0.2
        im = bpy.data.images.new("_TmpPosUp", width=p_arr.shape[1], height=p_arr.shape[0], alpha=False, float_buffer=True)
        try:
            im.colorspace_settings.name = "Non-Color"
            im.pixels.foreach_set(rgba.ravel())
            im.scale(tgt, tgt)
            buf = np.empty(tgt * tgt * 4, dtype=np.float32)
            im.pixels.foreach_get(buf)
            return buf.reshape((tgt, tgt, 4))[:, :, :3] * 5.0 - 2.5
        finally:
            bpy.data.images.remove(im)

    pos_hi = _upsize_pos(pos_map, albedo_size)
    valid_hi = (pos_hi[:, :, 2] > -0.5).astype(np.float32)

    eye_l = Vector(rig.data.bones["mixamorig:LeftEye"].head_local)
    eye_r = Vector(rig.data.bones["mixamorig:RightEye"].head_local)
    eye_z = 0.5 * (eye_l.z + eye_r.z)
    eye_y = 0.5 * (eye_l.y + eye_r.y)
    eye_x = 0.5 * (abs(eye_l.x) + abs(eye_r.x))
    mouth_z = eye_z - 0.068

    fbm_m = _tileable_fbm(map_size, seed=3109, octaves=(8, 16, 32, 64))
    fbm_hi = _tileable_fbm(albedo_size, seed=3109, octaves=(8, 16, 32, 64))

    px_h, py_h, pz_h = pos_hi[:, :, 0], pos_hi[:, :, 1], pos_hi[:, :, 2]
    px_m, py_m, pz_m = pos_map[:, :, 0], pos_map[:, :, 1], pos_map[:, :, 2]

    # 1. Bloodshot hollowed orbital sockets (much stronger dark purple-umber sunken eye shading!)
    socket_str = float(zombie_preset.get("socketBruise", 0.90))
    front_hi = _smoothstep_np(eye_y + 0.045, eye_y - 0.008, py_h) * valid_hi
    front_m = _smoothstep_np(eye_y + 0.045, eye_y - 0.008, py_m) * valid_m
    d_el_h = np.sqrt(((px_h - eye_l.x) / 0.028) ** 2 + ((pz_h - eye_z + 0.004) / 0.022) ** 2)
    d_er_h = np.sqrt(((px_h - eye_r.x) / 0.028) ** 2 + ((pz_h - eye_z + 0.004) / 0.022) ** 2)
    inner_l_h = np.sqrt(((px_h - (eye_l.x * 0.55)) / 0.018) ** 2 + ((pz_h - (eye_z - 0.004)) / 0.016) ** 2)
    inner_r_h = np.sqrt(((px_h - (eye_r.x * 0.55)) / 0.018) ** 2 + ((pz_h - (eye_z - 0.004)) / 0.016) ** 2)
    sock_raw_h = np.maximum(
        np.exp(-0.5 * np.minimum(d_el_h, d_er_h) ** 2),
        0.72 * np.exp(-0.5 * np.minimum(inner_l_h, inner_r_h) ** 2),
    )
    sock_hi = np.clip(sock_raw_h * front_hi * socket_str * (0.78 + 0.22 * fbm_hi), 0.0, 1.0)
    bruise_col = np.array([0.042, 0.022, 0.032], dtype=np.float32)[None, None, :]
    alb_lin = alb_lin * (1.0 - sock_hi[:, :, None] * 0.86) + bruise_col * (sock_hi[:, :, None] * 0.86)

    d_el_m = np.sqrt(((px_m - eye_l.x) / 0.028) ** 2 + ((pz_m - eye_z + 0.004) / 0.022) ** 2)
    d_er_m = np.sqrt(((px_m - eye_r.x) / 0.028) ** 2 + ((pz_m - eye_z + 0.004) / 0.022) ** 2)
    sock_m = np.clip(np.exp(-0.5 * np.minimum(d_el_m, d_er_m) ** 2) * front_m * socket_str, 0.0, 1.0)

    # 2. Dried & glistening blood drips from mouth corners down chin toward neck/collar!
    bmouth_str = float(zombie_preset.get("bloodMouth", 0.86))
    seed_z = sum(ord(c) * 11 for c in str(zombie_preset.get("hairTint", ""))) + int(bmouth_str * 100)
    fbm_drip_h = _tileable_fbm(albedo_size, seed=4101 + seed_z % 97, octaves=(12, 24, 48))
    streak_h = _smoothstep_np(0.36, 0.72, 0.55 * fbm_drip_h + 0.45 * (0.5 + 0.5 * np.sin(px_h * 215.0 + fbm_hi * 4.5)))
    m_dist_h = np.sqrt((px_h / 0.038) ** 2 + ((pz_h - (mouth_z - 0.026)) / 0.056) ** 2)
    corner_l_h = np.exp(-0.5 * (((px_h - 0.024) / 0.011) ** 2)) * _smoothstep_np(mouth_z + 0.002, mouth_z - 0.015, pz_h) * _smoothstep_np(mouth_z - 0.095, mouth_z - 0.035, pz_h)
    corner_r_h = np.exp(-0.5 * (((px_h + 0.024) / 0.011) ** 2)) * _smoothstep_np(mouth_z + 0.002, mouth_z - 0.015, pz_h) * _smoothstep_np(mouth_z - 0.082, mouth_z - 0.028, pz_h)
    drip_streams_h = np.maximum(corner_l_h * 0.90, corner_r_h * 0.78) * _smoothstep_np(0.30, 0.65, fbm_drip_h)
    jaw_blood_h = np.clip(np.maximum((1.0 - _smoothstep_np(0.42, 1.25, m_dist_h)) * streak_h, drip_streams_h) * front_hi * bmouth_str, 0.0, 1.0)
    coag_col = np.array([0.018, 0.0018, 0.0015], dtype=np.float32)[None, None, :]  # #240404 linear!
    fresh_col = np.array([0.092, 0.0045, 0.0032], dtype=np.float32)[None, None, :]
    mix_b_h = alb_lin * 0.12 + (coag_col * 0.70 + fresh_col * 0.30)
    alb_lin = alb_lin * (1.0 - jaw_blood_h[:, :, None] * 0.92) + mix_b_h * (jaw_blood_h[:, :, None] * 0.92)

    fbm_drip_m = _tileable_fbm(map_size, seed=4101 + seed_z % 97, octaves=(12, 24, 48))
    streak_m = _smoothstep_np(0.36, 0.72, 0.55 * fbm_drip_m + 0.45 * (0.5 + 0.5 * np.sin(px_m * 215.0 + fbm_m * 4.5)))
    m_dist_m = np.sqrt((px_m / 0.038) ** 2 + ((pz_m - (mouth_z - 0.026)) / 0.056) ** 2)
    jaw_blood_m = np.clip((1.0 - _smoothstep_np(0.42, 1.25, m_dist_m)) * streak_m * front_m * bmouth_str, 0.0, 1.0)

    # 3. Exposed hands / knuckles / bare knees / bare feet / RunnerF midriff grime & bruised blood stains
    hand_grime_h = ((np.abs(px_h) > 0.28) & (pz_h > 0.60)).astype(np.float32) * valid_hi
    low_grime_h = (pz_h < 0.72).astype(np.float32) * valid_hi
    mid_grime_h = ((pz_h > 0.90) & (pz_h < 1.24) & (np.abs(px_h) < 0.20)).astype(np.float32) * valid_hi
    body_blood_h = np.clip((hand_grime_h * 0.62 + low_grime_h * 0.68 + mid_grime_h * 0.52) * _smoothstep_np(0.34, 0.76, fbm_hi), 0.0, 1.0)
    grime_col = np.array([0.032, 0.023, 0.017], dtype=np.float32)[None, None, :]
    alb_lin = alb_lin * (1.0 - body_blood_h[:, :, None] * 0.60) + (grime_col * 0.62 + coag_col * 0.38) * (body_blood_h[:, :, None] * 0.60)

    hand_grime_m = ((np.abs(px_m) > 0.28) & (pz_m > 0.60)).astype(np.float32) * valid_m
    low_grime_m = (pz_m < 0.72).astype(np.float32) * valid_m
    mid_grime_m = ((pz_m > 0.90) & (pz_m < 1.24) & (np.abs(px_m) < 0.20)).astype(np.float32) * valid_m
    body_blood_m = np.clip((hand_grime_m * 0.62 + low_grime_m * 0.68 + mid_grime_m * 0.52) * _smoothstep_np(0.34, 0.76, fbm_m), 0.0, 1.0)

    # 4. Unique multi-lobe organic TRUE NORMAL-MAP WOUNDS (zero uniform diagonal stripes!)
    wounds = zombie_preset.get("wounds") or []
    height_w = np.zeros((map_size, map_size), dtype=np.float32)
    wet_blood_m = np.clip(jaw_blood_m * 0.62 + body_blood_m * 0.22, 0.0, 1.0)
    dirt_blood_b = np.clip(sock_m * 0.68 + jaw_blood_m * 0.94 + body_blood_m * 0.78, 0.0, 1.0)
    pale_rim_col = np.array([0.22, 0.17, 0.14], dtype=np.float32)[None, None, :]
    halo_col = np.array([0.075, 0.022, 0.032], dtype=np.float32)[None, None, :]

    for wi, w in enumerate(wounds):
        w_shape = w.get("shape", "gash")
        center, nrm = _resolve_wound_center(w.get("zone", "cheek"), w.get("side", "right"), rig)
        radius = float(w.get("radius", 0.025))
        depth = float(w.get("depth", 0.85))
        wetness = float(w.get("wetness", 0.82))
        ang = float(w.get("angle", 0.35))

        up_ref = Vector((0.0, 0.0, 1.0)) if abs(nrm.z) < 0.9 else Vector((1.0, 0.0, 0.0))
        t1 = up_ref.cross(nrm).normalized()
        t2 = nrm.cross(t1).normalized()
        ca, sa = math.cos(ang), math.sin(ang)
        dir_long = t1 * ca + t2 * sa
        dir_perp = -t1 * sa + t2 * ca

        w_fbm_hi = _tileable_fbm(albedo_size, seed=6007 + wi * 131 + seed_z % 89, octaves=(12, 24, 48))
        w_fbm_m = _tileable_fbm(map_size, seed=6007 + wi * 131 + seed_z % 89, octaves=(12, 24, 48))

        def _eval_wound(px, py, pz, vmask, fbm):
            dx = px - center.x
            dy = py - center.y
            dz = pz - center.z
            u = dx * dir_long.x + dy * dir_long.y + dz * dir_long.z
            v = dx * dir_perp.x + dy * dir_perp.y + dz * dir_perp.z
            d_nrm = dx * nrm.x + dy * nrm.y + dz * nrm.z
            side_gate = _smoothstep_np(-radius * 1.15, radius * 0.25, d_nrm) * vmask
            jag_u = (fbm - 0.5) * radius * 0.72
            jag_v = (fbm - 0.5) * radius * 0.85
            if w_shape == "bite":
                # Curved double tooth-arc bite mark (circular jagged jaw imprint!)
                r_arc = np.sqrt(((u + jag_u * 0.28) / (radius * 0.95)) ** 2 + ((v + jag_v * 0.28) / (radius * 0.88)) ** 2)
                theta = np.arctan2(v, u)
                teeth_mod = 0.55 + 0.45 * np.cos(theta * 11.0 + wi * 1.3)
                core = np.exp(-0.5 * ((r_arc - 0.72) / 0.20) ** 2) * teeth_mod * side_gate * depth
                swollen_rim = np.exp(-0.5 * ((r_arc - 0.98) / 0.22) ** 2) * side_gate * depth * 0.85
                halo = (1.0 - _smoothstep_np(0.50, 1.85, r_arc)) * side_gate * (0.55 + 0.45 * fbm)
            elif w_shape == "scrape":
                # Broad irregular abraded road-rash patch (noisy multi-lobe, zero clean stripe!)
                ell = np.sqrt(((u + jag_u * 0.55) / (radius * 1.18)) ** 2 + ((v + jag_v * 0.65) / (radius * 0.88)) ** 2)
                pitted = _smoothstep_np(0.32, 0.72, fbm)
                core = (1.0 - _smoothstep_np(0.25, 1.05, ell)) * pitted * side_gate * depth * 0.82
                swollen_rim = np.exp(-0.5 * ((ell - 1.02) / 0.34) ** 2) * side_gate * depth * 0.45
                halo = (1.0 - _smoothstep_np(0.75, 2.15, ell)) * side_gate * (0.60 + 0.40 * fbm)
            elif w_shape == "bruise":
                ell = np.sqrt(((u + jag_u * 0.45) / (radius * 1.12)) ** 2 + ((v + jag_v * 0.45) / (radius * 0.95)) ** 2)
                core = np.zeros_like(ell)
                swollen_rim = (1.0 - _smoothstep_np(0.20, 1.0, ell)) * side_gate * depth * 0.35
                halo = (1.0 - _smoothstep_np(0.35, 1.95, ell)) * side_gate * (0.65 + 0.35 * fbm)
            else:
                # Jagged curved laceration / gash (multi-frequency sinusoidal curve + torn edges)
                curve_v = v + radius * 0.24 * np.sin((u / max(1e-4, radius)) * 2.2 + wi * 1.7) + jag_v * 0.42
                ell = np.sqrt(((u + jag_u * 0.35) / (radius * 1.32)) ** 2 + (curve_v / (radius * 0.36)) ** 2)
                core = (1.0 - _smoothstep_np(0.25, 0.92, ell)) * side_gate * depth
                swollen_rim = np.exp(-0.5 * ((ell - 1.08) / 0.26) ** 2) * side_gate * depth
                halo = (1.0 - _smoothstep_np(0.80, 2.25, ell)) * side_gate * (0.58 + 0.42 * fbm)
            return core, swollen_rim, halo

        core_h, rim_h, halo_h = _eval_wound(px_h, py_h, pz_h, valid_hi, w_fbm_hi)
        alb_lin = alb_lin * (1.0 - halo_h[:, :, None] * 0.76) + halo_col * (halo_h[:, :, None] * 0.76)
        alb_lin = alb_lin * (1.0 - rim_h[:, :, None] * 0.18) + pale_rim_col * (rim_h[:, :, None] * 0.18)
        core_tint = coag_col * 0.80 + fresh_col * (0.20 * wetness)
        alb_lin = alb_lin * (1.0 - core_h[:, :, None] * 0.96) + core_tint * (core_h[:, :, None] * 0.96)

        core_m, rim_m, halo_m = _eval_wound(px_m, py_m, pz_m, valid_m, w_fbm_m)
        height_w += rim_m * 0.52 - core_m * (1.28 if w_shape != "scrape" else 0.78)
        dirt_blood_b = np.maximum(dirt_blood_b, np.clip(core_m * 1.0 + halo_m * 0.85, 0.85 * (core_m > 0.25), 1.0))
        wet_blood_m = np.maximum(wet_blood_m, np.clip(core_m * wetness, 0.0, 1.0))

    # Derive crisp OpenGL tangent-space perturbation from wound heightfield
    valid_eroded = (_box_blur_2d(valid_m, radius=2) > 0.96).astype(np.float32)
    height_s = _box_blur_2d(height_w, radius=1) * 0.45 + height_w * 0.55
    dh_dx = (np.roll(height_s, -1, axis=1) - np.roll(height_s, 1, axis=1)) * 0.5 * valid_eroded
    dh_dy = (np.roll(height_s, -1, axis=0) - np.roll(height_s, 1, axis=0)) * 0.5 * valid_eroded
    norm_arr = _blend_tangent_normal_perturb(norm_arr, dh_dx, dh_dy, strength=10.5)

    # Dry matte necrotic skin (0.14..0.24) vs WET GLOSSY BLOOD (0.72..0.84)!
    dry_smooth = np.clip(mask_rgba[:, :, 3] * 0.82, 0.14, 0.24)
    wet_smooth = 0.72 + 0.12 * fbm_m
    mask_rgba[:, :, 3] = np.clip(dry_smooth * (1.0 - wet_blood_m) + wet_smooth * wet_blood_m, 0.14, 0.84)
    mask_rgba[:, :, 2] = np.clip(np.maximum(mask_rgba[:, :, 2], dirt_blood_b), 0.0, 1.0)
    return alb_lin, norm_arr, mask_rgba


def bake_character_head_skin_set_v3(
    head_obj,
    rig,
    tex_dir,
    skin_asset_stem="middleage_caucasian_male",
    prefix="T_Char_V3_Viktor_Head",
    albedo_size=2048,
    map_size=1024,
    beard_stubble_strength=0.45,
    weathering_strength=0.20,
    zombie_preset=None,
    ao_samples=18,
    normal_samples=10,
):
    """
    Bakes Set A (Head/Skin) from a real locally installed MPFB2 CC0 skin diffuse texture:
      - {prefix}_Albedo.png (2048 sRGB)
      - {prefix}_Normal.png (1024 OpenGL +Y tangent-space normal)
      - {prefix}_MaskMap.png (1024 RGBA Linear: R=Metallic, G=AO, B=DirtBlood, A=Smoothness)
    """
    os.makedirs(tex_dir, exist_ok=True)
    skin_src = _resolve_skin_diffuse_path(skin_asset_stem)
    _paint_head_landmark_attrs(head_obj, rig, stubble_strength=beard_stubble_strength)

    # Temporarily hide other meshes so head self-AO has zero ghost shadows from hats/beards
    saved_hide = {}
    for o in bpy.data.objects:
        if o != head_obj and o.type == "MESH":
            saved_hide[o.name] = o.hide_render
            o.hide_render = True

    try:
        ao_arr = _cycles_bake_image(head_obj, "AO", map_size, samples=ao_samples, margin=14)[:, :, 0]
        mask_arr = _bake_head_mask_channel(head_obj, map_size)
        norm_arr = _bake_head_wrinkle_normal(head_obj, map_size, samples=normal_samples)
    finally:
        for oname, hr in saved_hide.items():
            o = bpy.data.objects.get(oname)
            if o is not None:
                o.hide_render = hr

    # Remove temporary vertex color attribute so exported mesh stays lean
    if "MaskV3Head" in head_obj.data.color_attributes:
        head_obj.data.color_attributes.remove(head_obj.data.color_attributes["MaskV3Head"])

    # Load real MPFB2 CC0 skin diffuse as sRGB-encoded float array
    alb_srgb = _load_rgba(skin_src, albedo_size)
    # Clean unused bottom-right MakeHuman watermark strip (row 0 = bottom in Blender!)
    wm_h = int(albedo_size * 0.28)
    wm_w = int(albedo_size * 0.04)
    if wm_h > 4 and wm_w > 4:
        border_col = np.median(alb_srgb[wm_h : wm_h + 16, -wm_w - 16 : -wm_w, :3], axis=(0, 1))
        alb_srgb[:wm_h, -wm_w:, :3] = border_col[None, None, :]
    alb_lin = _srgb_to_linear(alb_srgb[:, :, :3])

    # Upsample map_size masks to albedo_size via bpy scale helper (zero PIL!)
    def _resize_gray(g, target_sz):
        if g.shape[0] == target_sz and g.shape[1] == target_sz:
            return g
        rgba = np.ones((g.shape[0], g.shape[1], 4), dtype=np.float32)
        rgba[:, :, 0] = g
        rgba[:, :, 1] = g
        rgba[:, :, 2] = g
        im = bpy.data.images.new("_TmpResz", width=g.shape[1], height=g.shape[0], alpha=False)
        try:
            im.colorspace_settings.name = "Non-Color"
            im.pixels.foreach_set(rgba.ravel())
            im.scale(target_sz, target_sz)
            buf = np.empty(target_sz * target_sz * 4, dtype=np.float32)
            im.pixels.foreach_get(buf)
            return buf.reshape((target_sz, target_sz, 4))[:, :, 0].copy()
        finally:
            bpy.data.images.remove(im)

    ao_hi = np.clip(_resize_gray(ao_arr, albedo_size), 0.25, 1.0)
    stubble_hi = np.clip(_resize_gray(mask_arr[:, :, 0], albedo_size), 0.0, 1.0)
    dirt_hi = np.clip(_resize_gray(mask_arr[:, :, 3], albedo_size), 0.0, 1.0)
    grain_hi = _tileable_fbm(albedo_size, seed=733, octaves=(16, 32, 64))

    # Optional zombie desaturation/necrosis grading + true normal-map wounds!
    if zombie_preset:
        lum = 0.299 * alb_lin[:, :, 0] + 0.587 * alb_lin[:, :, 1] + 0.114 * alb_lin[:, :, 2]
        desat = float(zombie_preset.get("skinDesat", zombie_preset.get("desaturate", 0.58)))
        tint = np.array(zombie_preset.get("skinTintLinear", zombie_preset.get("tintLinear", [0.47, 0.47, 0.41])), dtype=np.float32)
        alb_lin = (alb_lin * (1.0 - desat) + lum[:, :, None] * desat) * tint[None, None, :]
        # Livor mortis necrotic mottling + purplish-olive vein breakup so zombies never look like chalk mannequins!
        mottle = _tileable_fbm(albedo_size, seed=2411, octaves=(8, 16, 32))
        vein_f = _tileable_fbm(albedo_size, seed=2803, octaves=(16, 32, 64))
        veins = np.clip(1.0 - np.abs(vein_f - 0.5) * 14.0, 0.0, 1.0)
        mottle_col = np.array([0.052, 0.042, 0.054], dtype=np.float32)[None, None, :]
        vein_col = np.array([0.040, 0.032, 0.048], dtype=np.float32)[None, None, :]
        mottle_fac = (_smoothstep_np(0.40, 0.84, mottle) * 0.34)[:, :, None]
        alb_lin = alb_lin * (1.0 - mottle_fac) + mottle_col * mottle_fac
        alb_lin = alb_lin * (1.0 - (veins * 0.16)[:, :, None]) + vein_col * (veins * 0.16)[:, :, None]
    else:
        # Gritty weathered outdoor skin tone (Tarkov-Light / Days Gone — zero porcelain blowout!)
        alb_lin *= np.array([0.60, 0.52, 0.46], dtype=np.float32)[None, None, :]
        # Slightly mute overly bright pink lip hues for rugged realism
        redness = np.clip((alb_lin[:, :, 0] - alb_lin[:, :, 1]) * 3.0, 0.0, 1.0)
        lip_lum = 0.299 * alb_lin[:, :, 0] + 0.587 * alb_lin[:, :, 1] + 0.114 * alb_lin[:, :, 2]
        alb_lin = alb_lin * (1.0 - (redness * 0.22)[:, :, None]) + (lip_lum[:, :, None] * np.array([0.92, 0.74, 0.70], dtype=np.float32)[None, None, :]) * (redness * 0.22)[:, :, None]

    # Natural skin tone breakup, fine pores & sun-weathering (zero smooth mannequin look!)
    fine_pore = _tileable_fbm(albedo_size, seed=1327, octaves=(64, 128, 256))
    weather_var = 1.0 + (grain_hi - 0.5) * (0.20 * weathering_strength) + (fine_pore - 0.5) * 0.09
    alb_lin *= weather_var[:, :, None]

    # Subtle natural cheek/nose warmth + tired under-eye hollow tint via dirt/landmark mask
    warm_hi = np.clip(_resize_gray(mask_arr[:, :, 3], albedo_size), 0.0, 1.0)
    warm_col = np.array([0.24, 0.105, 0.080], dtype=np.float32)[None, None, :]
    warm_fac = (warm_hi * 0.14 * (0.65 + 0.35 * grain_hi))[:, :, None]
    alb_lin = alb_lin * (1.0 - warm_fac) + warm_col * warm_fac

    # Realistic follicle-stippled groomed beard shadow bridging skin -> wispy 3D beard seamlessly
    rng_stub = np.random.default_rng(7717)
    follicle_noise = rng_stub.random((albedo_size, albedo_size), dtype=np.float32)
    stub_grain = 0.35 + 0.65 * _tileable_fbm(albedo_size, seed=919, octaves=(32, 64, 128))
    stipple = _smoothstep_np(0.32, 0.78, follicle_noise * 0.62 + stub_grain * 0.38)
    stub_fac = (stubble_hi * (0.48 + 0.52 * stipple) * 0.58)[:, :, None]
    stub_col = np.array([0.055, 0.041, 0.032], dtype=np.float32)[None, None, :]
    alb_lin = alb_lin * (1.0 - stub_fac) + stub_col * stub_fac

    # Subtle neck/crevice weathering dirt
    dirt_fac = (dirt_hi * (0.22 * weathering_strength))[:, :, None]
    dirt_col = np.array([0.090, 0.066, 0.048], dtype=np.float32)[None, None, :]
    alb_lin = alb_lin * (1.0 - dirt_fac) + dirt_col * dirt_fac

    # Gentle Cycles AO multiplier in Albedo (leaves main shading for URP real-time lighting!)
    alb_ao = 0.70 + 0.30 * ao_hi
    alb_lin *= alb_ao[:, :, None]

    # Packed MaskMap [R=Metallic, G=AO, B=DirtBloodMask, A=Smoothness]
    ao_clamped = np.clip(0.35 + 0.65 * ao_arr, 0.35, 1.0)
    cavity = np.clip((0.86 - ao_arr) / 0.56, 0.0, 1.0)
    pore_var = _tileable_fbm(map_size, seed=613, octaves=(16, 32, 64))
    tzone = np.clip(mask_arr[:, :, 2], 0.0, 1.0)
    stubble_m = np.clip(mask_arr[:, :, 0], 0.0, 1.0)
    dirt_m = np.clip(mask_arr[:, :, 3] * 0.65 + cavity * 0.55, 0.0, 1.0)

    # Organic matte skin smoothness: cheeks 0.20..0.28, nose/lips 0.30..0.38, beard/pores 0.12..0.18
    smooth = 0.21 + 0.06 * pore_var + 0.11 * tzone - 0.10 * np.clip(stubble_m * 1.8, 0.0, 1.0)
    smooth = np.clip(smooth, 0.12, 0.38)

    mask_rgba = np.zeros((map_size, map_size, 4), dtype=np.float32)
    mask_rgba[:, :, 0] = 0.0            # R = Metallic
    mask_rgba[:, :, 1] = ao_clamped     # G = Cycles AO
    mask_rgba[:, :, 2] = dirt_m         # B = Dirt/Blood Mask
    mask_rgba[:, :, 3] = smooth         # A = Smoothness

    if zombie_preset:
        alb_lin, norm_arr, mask_rgba = _apply_zombie_head_and_body_effects(
            alb_lin, norm_arr, mask_rgba, head_obj, rig, zombie_preset, albedo_size, map_size
        )

    alb_out = np.ones((albedo_size, albedo_size, 4), dtype=np.float32)
    alb_out[:, :, :3] = _linear_to_srgb(alb_lin)
    alb_path = _save_rgba(alb_out, os.path.join(tex_dir, f"{prefix}_Albedo.png"), alpha=False)

    # Normal map (ensure Z positive, OpenGL +Y)
    norm_arr[:, :, 3] = 1.0
    norm_path = _save_rgba(norm_arr, os.path.join(tex_dir, f"{prefix}_Normal.png"), alpha=False)

    mask_path = _save_rgba(mask_rgba, os.path.join(tex_dir, f"{prefix}_MaskMap.png"), alpha=True)

    print(f"[CHAR V3 BAKER] Head skin baked from '{os.path.basename(skin_src)}' -> {prefix}_*")
    return {"albedo": alb_path, "normal": norm_path, "maskMap": mask_path, "sourceSkin": skin_src}


# ---------------------------------------------------------------------------
# 3. Set B — Consolidated Outfit & Gear Atlas Baker (Deterministic UVAtlas!)
# ---------------------------------------------------------------------------

_DEFAULT_ROLE_SPECS = {
    "jacket":        {"base_rgb": (0.27, 0.31, 0.22), "metallic": 0.00, "smoothness": 0.20, "zone_rgb": (1.0, 0.0, 0.0), "weave": 340.0, "bump": 0.28},
    "collar":        {"base_rgb": (0.34, 0.30, 0.24), "metallic": 0.00, "smoothness": 0.18, "zone_rgb": (0.35, 0.0, 0.0), "weave": 360.0, "bump": 0.22},
    "pants":         {"base_rgb": (0.22, 0.25, 0.28), "metallic": 0.00, "smoothness": 0.20, "zone_rgb": (0.0, 1.0, 0.0), "weave": 380.0, "bump": 0.28},
    "boots":         {"base_rgb": (0.26, 0.18, 0.12), "metallic": 0.02, "smoothness": 0.38, "zone_rgb": (0.0, 0.0, 0.0), "weave": 240.0, "bump": 0.26},
    "gloves":        {"base_rgb": (0.21, 0.19, 0.17), "metallic": 0.02, "smoothness": 0.30, "zone_rgb": (0.0, 0.0, 0.0), "weave": 320.0, "bump": 0.25},
    "pack":          {"base_rgb": (0.34, 0.25, 0.17), "metallic": 0.00, "smoothness": 0.26, "zone_rgb": (0.0, 0.0, 0.0), "weave": 280.0, "bump": 0.30},
    "harness":       {"base_rgb": (0.22, 0.22, 0.20), "metallic": 0.00, "smoothness": 0.28, "zone_rgb": (0.0, 0.0, 0.0), "weave": 300.0, "bump": 0.26},
    "beanie":        {"base_rgb": (0.20, 0.22, 0.24), "metallic": 0.00, "smoothness": 0.12, "zone_rgb": (0.0, 1.0, 0.0), "weave": 420.0, "bump": 0.38},
    "patch":         {"base_rgb": (0.76, 0.74, 0.70), "metallic": 0.00, "smoothness": 0.16, "zone_rgb": (0.0, 0.0, 1.0), "weave": 460.0, "bump": 0.26},
    "plate_carrier": {"base_rgb": (0.24, 0.26, 0.22), "metallic": 0.00, "smoothness": 0.27, "zone_rgb": (0.0, 0.0, 0.0), "weave": 300.0, "bump": 0.32},
    # Raider v3 role defaults
    "armband":       {"base_rgb": (0.85, 0.64, 0.15), "metallic": 0.00, "smoothness": 0.16, "zone_rgb": (0.0, 0.0, 1.0), "weave": 380.0, "bump": 0.30},
    "gasmask":       {"base_rgb": (0.09, 0.095, 0.10), "metallic": 0.02, "smoothness": 0.22, "zone_rgb": (0.0, 0.0, 0.0), "weave": 260.0, "bump": 0.18},
    "kneepads":      {"base_rgb": (0.11, 0.115, 0.12), "metallic": 0.04, "smoothness": 0.42, "zone_rgb": (0.0, 0.0, 0.0), "weave": 220.0, "bump": 0.12},
    "holster":       {"base_rgb": (0.11, 0.115, 0.12), "metallic": 0.04, "smoothness": 0.42, "zone_rgb": (0.0, 0.0, 0.0), "weave": 220.0, "bump": 0.12},
    "fasthelmet":    {"base_rgb": (0.16, 0.17, 0.15), "metallic": 0.06, "smoothness": 0.34, "zone_rgb": (0.0, 0.0, 0.0), "weave": 260.0, "bump": 0.18},
    "helmet":        {"base_rgb": (0.16, 0.17, 0.15), "metallic": 0.06, "smoothness": 0.34, "zone_rgb": (0.0, 0.0, 0.0), "weave": 260.0, "bump": 0.18},
    "radio":         {"base_rgb": (0.10, 0.11, 0.12), "metallic": 0.32, "smoothness": 0.48, "zone_rgb": (0.0, 0.0, 0.0), "weave": 200.0, "bump": 0.10},
    "flashlight":    {"base_rgb": (0.18, 0.20, 0.22), "metallic": 0.84, "smoothness": 0.60, "zone_rgb": (0.0, 0.0, 0.0), "weave": 180.0, "bump": 0.08},
    "balaclava":     {"base_rgb": (0.095, 0.10, 0.105), "metallic": 0.00, "smoothness": 0.15, "zone_rgb": (0.0, 0.0, 0.0), "weave": 420.0, "bump": 0.34},
    "halfmask":      {"base_rgb": (0.14, 0.15, 0.14), "metallic": 0.00, "smoothness": 0.16, "zone_rgb": (0.0, 0.0, 0.0), "weave": 400.0, "bump": 0.32},
    "scarf":         {"base_rgb": (0.18, 0.15, 0.12), "metallic": 0.00, "smoothness": 0.14, "zone_rgb": (0.0, 0.0, 0.0), "weave": 440.0, "bump": 0.36},
    "cap":           {"base_rgb": (0.20, 0.23, 0.19), "metallic": 0.00, "smoothness": 0.20, "zone_rgb": (0.0, 0.0, 0.0), "weave": 380.0, "bump": 0.30},
    "hood":          {"base_rgb": (0.11, 0.14, 0.18), "metallic": 0.00, "smoothness": 0.18, "zone_rgb": (1.0, 0.0, 0.0), "weave": 380.0, "bump": 0.32},
    "rig":           {"base_rgb": (0.19, 0.22, 0.18), "metallic": 0.00, "smoothness": 0.27, "zone_rgb": (0.0, 0.0, 0.0), "weave": 310.0, "bump": 0.32},
    "chest_rig":     {"base_rgb": (0.19, 0.22, 0.18), "metallic": 0.00, "smoothness": 0.27, "zone_rgb": (0.0, 0.0, 0.0), "weave": 310.0, "bump": 0.32},
    "vest":          {"base_rgb": (0.13, 0.16, 0.22), "metallic": 0.00, "smoothness": 0.27, "zone_rgb": (0.0, 0.0, 0.0), "weave": 300.0, "bump": 0.32},
    "toolbelt":      {"base_rgb": (0.24, 0.15, 0.09), "metallic": 0.02, "smoothness": 0.44, "zone_rgb": (0.0, 0.0, 0.0), "weave": 240.0, "bump": 0.22},
    "metal_dark":    {"base_rgb": (0.24, 0.26, 0.28), "metallic": 0.80, "smoothness": 0.52, "zone_rgb": (0.0, 0.0, 0.0), "weave": 180.0, "bump": 0.08},
    "metal_brass":   {"base_rgb": (0.64, 0.48, 0.20), "metallic": 0.90, "smoothness": 0.68, "zone_rgb": (0.0, 0.0, 0.0), "weave": 160.0, "bump": 0.07},
    "pack_leather":  {"base_rgb": (0.24, 0.15, 0.09), "metallic": 0.02, "smoothness": 0.44, "zone_rgb": (0.0, 0.0, 0.0), "weave": 220.0, "bump": 0.22},
    "cordura":       {"base_rgb": (0.23, 0.25, 0.21), "metallic": 0.00, "smoothness": 0.27, "zone_rgb": (0.0, 0.0, 0.0), "weave": 300.0, "bump": 0.32},
    "webbing":       {"base_rgb": (0.18, 0.19, 0.17), "metallic": 0.00, "smoothness": 0.19, "zone_rgb": (0.0, 0.0, 0.0), "weave": 360.0, "bump": 0.36},
    "default":       {"base_rgb": (0.28, 0.28, 0.26), "metallic": 0.00, "smoothness": 0.22, "zone_rgb": (0.0, 0.0, 0.0), "weave": 320.0, "bump": 0.25},
}

_DEFAULT_GEARZONE_OVERRIDES = {
    "gearzone_packcanvas":     {"base_rgb": (0.35, 0.26, 0.18), "metallic": 0.00, "smoothness": 0.22, "bump": 0.30, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_packleather":    {"base_rgb": (0.24, 0.15, 0.09), "metallic": 0.02, "smoothness": 0.44, "bump": 0.22, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_packbedroll":    {"base_rgb": (0.30, 0.33, 0.24), "metallic": 0.00, "smoothness": 0.14, "bump": 0.34, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_metalbrass":     {"base_rgb": (0.64, 0.48, 0.20), "metallic": 0.90, "smoothness": 0.68, "bump": 0.07, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_metaldark":      {"base_rgb": (0.24, 0.26, 0.28), "metallic": 0.80, "smoothness": 0.52, "bump": 0.08, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_ambertag":       {"base_rgb": (0.76, 0.52, 0.14), "metallic": 0.00, "smoothness": 0.22, "bump": 0.16, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_cordura":        {"base_rgb": (0.23, 0.25, 0.21), "metallic": 0.00, "smoothness": 0.27, "bump": 0.32, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_webbing":        {"base_rgb": (0.18, 0.19, 0.17), "metallic": 0.00, "smoothness": 0.19, "bump": 0.36, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_harnesspad":     {"base_rgb": (0.22, 0.23, 0.19), "metallic": 0.00, "smoothness": 0.24, "bump": 0.28, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_harnesswebbing": {"base_rgb": (0.17, 0.18, 0.16), "metallic": 0.00, "smoothness": 0.19, "bump": 0.34, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_beaniewool":     {"base_rgb": (0.20, 0.22, 0.24), "metallic": 0.00, "smoothness": 0.12, "bump": 0.38, "zone_rgb": (0.0, 1.0, 0.0)},
    "gearzone_patchvelcro":    {"base_rgb": (0.14, 0.14, 0.13), "metallic": 0.00, "smoothness": 0.10, "bump": 0.36, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_patchfabric":    {"base_rgb": (0.76, 0.74, 0.70), "metallic": 0.00, "smoothness": 0.16, "bump": 0.26, "zone_rgb": (0.0, 0.0, 1.0)},
    "gearzone_patchborder":    {"base_rgb": (0.16, 0.16, 0.15), "metallic": 0.00, "smoothness": 0.14, "bump": 0.32, "zone_rgb": (0.0, 0.0, 0.0)},
    # Zombie Paket 2 GearKit zones (GearZone_RiotVisor stays a separate transparent mesh/material!)
    "gearzone_riotshell":      {"base_rgb": (0.045, 0.055, 0.075), "metallic": 0.08, "smoothness": 0.26, "bump": 0.20, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_riothardware":   {"base_rgb": (0.12, 0.14, 0.16), "metallic": 0.78, "smoothness": 0.50, "bump": 0.10, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_riotnape":       {"base_rgb": (0.065, 0.072, 0.082), "metallic": 0.02, "smoothness": 0.22, "bump": 0.34, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_riotstripe":     {"base_rgb": (0.38, 0.41, 0.45), "metallic": 0.24, "smoothness": 0.44, "bump": 0.14, "zone_rgb": (0.0, 0.0, 1.0)},
    "gearzone_riotvestbody":   {"base_rgb": (0.08, 0.10, 0.15), "metallic": 0.00, "smoothness": 0.22, "bump": 0.34, "zone_rgb": (1.0, 0.0, 0.0)},
    "gearzone_riotwebbing":    {"base_rgb": (0.06, 0.07, 0.09), "metallic": 0.00, "smoothness": 0.20, "bump": 0.38, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_hivisstrap":     {"base_rgb": (0.46, 0.33, 0.11), "metallic": 0.00, "smoothness": 0.18, "bump": 0.34, "zone_rgb": (0.0, 0.0, 1.0)},
    "gearzone_hivisreflective":{"base_rgb": (0.60, 0.62, 0.60), "metallic": 0.04, "smoothness": 0.24, "bump": 0.14, "zone_rgb": (0.0, 0.0, 1.0)},
    "gearzone_toolwood":       {"base_rgb": (0.34, 0.22, 0.12), "metallic": 0.00, "smoothness": 0.32, "bump": 0.22, "zone_rgb": (0.0, 0.0, 0.0)},
    # Raider Paket 3 GearKit zones (GearZone_RaiderLens & GearZone_LampEmissive stay separate!)
    "gearzone_armbandamber":   {"base_rgb": (0.85, 0.64, 0.15), "metallic": 0.00, "smoothness": 0.16, "bump": 0.30, "zone_rgb": (0.0, 0.0, 1.0)},
    "gearzone_shellred":       {"base_rgb": (0.62, 0.08, 0.07), "metallic": 0.00, "smoothness": 0.58, "bump": 0.08, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_gasmaskrubber":  {"base_rgb": (0.09, 0.095, 0.10), "metallic": 0.02, "smoothness": 0.22, "bump": 0.18, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_polymermatte":   {"base_rgb": (0.11, 0.115, 0.12), "metallic": 0.04, "smoothness": 0.42, "bump": 0.12, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_helmetfast":     {"base_rgb": (0.16, 0.17, 0.15), "metallic": 0.06, "smoothness": 0.34, "bump": 0.18, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_radiobody":      {"base_rgb": (0.10, 0.11, 0.12), "metallic": 0.32, "smoothness": 0.48, "bump": 0.10, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_flashlightbody": {"base_rgb": (0.18, 0.20, 0.22), "metallic": 0.84, "smoothness": 0.60, "bump": 0.08, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_balaclava":      {"base_rgb": (0.095, 0.10, 0.105), "metallic": 0.00, "smoothness": 0.15, "bump": 0.34, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_halfmask":       {"base_rgb": (0.14, 0.15, 0.14), "metallic": 0.00, "smoothness": 0.16, "bump": 0.32, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_scarf":          {"base_rgb": (0.18, 0.15, 0.12), "metallic": 0.00, "smoothness": 0.14, "bump": 0.36, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_capfabric":      {"base_rgb": (0.20, 0.23, 0.19), "metallic": 0.00, "smoothness": 0.20, "bump": 0.30, "zone_rgb": (0.0, 0.0, 0.0)},
    "gearzone_hood":           {"base_rgb": (0.11, 0.14, 0.18), "metallic": 0.00, "smoothness": 0.18, "bump": 0.32, "zone_rgb": (1.0, 0.0, 0.0)},
    "gearzone_elasticstrap":   {"base_rgb": (0.12, 0.125, 0.12), "metallic": 0.00, "smoothness": 0.18, "bump": 0.34, "zone_rgb": (0.0, 0.0, 0.0)},
}

# Legacy Viktor / Zombie deterministic atlas rectangles [u0, v0, u1, v1] (kept verbatim for cache parity!)
_DEFAULT_ATLAS_RECTS = {
    "jacket":        (0.015, 0.505, 0.490, 0.985),
    "pants":         (0.510, 0.505, 0.985, 0.985),
    "pack":          (0.015, 0.015, 0.425, 0.485),
    "boots":         (0.445, 0.260, 0.675, 0.485),
    "gloves":        (0.445, 0.015, 0.675, 0.240),
    "harness":       (0.695, 0.260, 0.840, 0.485),
    "beanie":        (0.860, 0.260, 0.985, 0.485),
    "collar":        (0.695, 0.015, 0.835, 0.240),
    "patch":         (0.855, 0.138, 0.985, 0.240),
    "plate_carrier": (0.855, 0.015, 0.985, 0.118),
    "helmet":        (0.015, 0.260, 0.230, 0.485),
    "vest":          (0.245, 0.260, 0.425, 0.485),
    "toolbelt":      (0.015, 0.015, 0.230, 0.240),
    "shirt":         (0.015, 0.505, 0.490, 0.985),
    "suit":          (0.015, 0.505, 0.490, 0.985),
}

# Relative linear size weights for weighted zero-overlap shelf packing (used when default rects would overlap or miss roles)
_ATLAS_ROLE_WEIGHTS = {
    "jacket":        1.00,
    "pants":         1.00,
    "shirt":         0.96,
    "suit":          1.00,
    "pack":          0.66,
    "plate_carrier": 0.60,
    "vest":          0.56,
    "rig":           0.54,
    "chest_rig":     0.54,
    "boots":         0.44,
    "gloves":        0.42,
    "helmet":        0.46,
    "fasthelmet":    0.46,
    "hood":          0.46,
    "gasmask":       0.42,
    "cap":           0.40,
    "beanie":        0.38,
    "scarf":         0.38,
    "balaclava":     0.40,
    "collar":        0.32,
    "harness":       0.34,
    "toolbelt":      0.34,
    "holster":       0.32,
    "kneepads":      0.32,
    "halfmask":      0.32,
    "armband":       0.24,
    "patch":         0.24,
    "radio":         0.24,
    "flashlight":    0.22,
}


def _rects_overlap(a, b, eps=1e-6):
    return not (a[2] <= b[0] + eps or b[2] <= a[0] + eps or a[3] <= b[1] + eps or b[3] <= a[1] + eps)


def _assert_no_rect_overlaps(assigned):
    items = list(assigned.items())
    for idx_i, (ki, ri) in enumerate(items):
        if not (0.0 <= ri[0] < ri[2] <= 1.0 and 0.0 <= ri[1] < ri[3] <= 1.0):
            raise ValueError(f"Atlas rect for entry {ki} out of [0, 1] bounds: {ri}")
        for kj, rj in items[idx_i + 1 :]:
            if _rects_overlap(ri, rj):
                raise ValueError(f"Atlas rect overlap detected between entry {ki} {ri} and entry {kj} {rj}")


def _shelf_pack_weighted(indices, weights, margin=0.015, gap=0.012):
    """
    Deterministic zero-overlap weighted shelf packer inside [margin, 1-margin]^2.
    Places largest items cleanly across top shelves and maximizes uniform scale
    while keeping every tile near-square (no stretched slivers).
    """
    avail = 1.0 - 2.0 * margin
    ordered = sorted(indices, key=lambda i: (-weights[i], i))
    n = len(ordered)
    if n == 0:
        return {}
    if n == 1:
        return {ordered[0]: (margin, margin, 1.0 - margin, 1.0 - margin)}

    def _try_pack(scale):
        rows = []
        cur_row = []
        cur_w = 0.0
        for idx in ordered:
            tw = weights[idx] * scale
            th = tw
            need_w = tw if not cur_row else (cur_w + gap + tw)
            if cur_row and need_w > avail + 1e-6:
                rows.append((cur_row, cur_w, max(weights[k] * scale for k in cur_row)))
                cur_row = [idx]
                cur_w = tw
            else:
                cur_row.append(idx)
                cur_w = need_w
        if cur_row:
            rows.append((cur_row, cur_w, max(weights[k] * scale for k in cur_row)))
        total_h = sum(rh for _, _, rh in rows) + gap * max(0, len(rows) - 1)
        if total_h <= avail + 1e-6 and all(rw <= avail + 1e-6 for _, rw, _ in rows):
            return rows
        return None

    lo, hi = 0.05, 1.0
    best_rows = None
    best_scale = lo
    for _ in range(28):
        mid = 0.5 * (lo + hi)
        cand = _try_pack(mid)
        if cand is not None:
            best_rows = cand
            best_scale = mid
            lo = mid
        else:
            hi = mid

    if best_rows is None:
        # Uniform fallback grid guaranteed zero-overlap
        cols = max(1, int(math.ceil(math.sqrt(n))))
        rows_cnt = max(1, int(math.ceil(n / float(cols))))
        cw = (avail - gap * (cols - 1)) / cols
        ch = (avail - gap * (rows_cnt - 1)) / rows_cnt
        out = {}
        for k, idx in enumerate(ordered):
            cx = k % cols
            cy = rows_cnt - 1 - (k // cols)
            u0 = margin + cx * (cw + gap)
            v0 = margin + cy * (ch + gap)
            out[idx] = (round(u0, 5), round(v0, 5), round(u0 + cw, 5), round(v0 + ch, 5))
        return out

    # Stretch each row slightly in width/height to fill available square cleanly without overlap
    total_raw_h = sum(rh for _, _, rh in best_rows)
    usable_h = avail - gap * max(0, len(best_rows) - 1)
    h_gain = max(1.0, min(1.22, usable_h / max(1e-5, total_raw_h)))

    out = {}
    cursor_top = 1.0 - margin
    for r_items, raw_w, raw_h in best_rows:
        rh = raw_h * h_gain
        v1 = cursor_top
        v0 = max(margin, v1 - rh)
        # Distribute spare horizontal space proportionally across tiles in this row (capped gently)
        sum_tw = sum(weights[k] * best_scale for k in r_items)
        usable_w = avail - gap * max(0, len(r_items) - 1)
        w_gain = max(1.0, usable_w / max(1e-5, sum_tw))
        cursor_x = margin
        for pos, idx in enumerate(r_items):
            tw = weights[idx] * best_scale * w_gain
            u0 = cursor_x
            u1 = (1.0 - margin) if pos == len(r_items) - 1 else min(1.0 - margin, u0 + tw)
            out[idx] = (round(u0, 5), round(v0, 5), round(u1, 5), round(v1, 5))
            cursor_x = u1 + gap
        cursor_top = v0 - gap
    return out


def _assign_atlas_rects(entries):
    """
    Assigns GUARANTEED zero-overlap atlas rectangles [u0, v0, u1, v1].
    Preserves exact legacy Viktor/Zombie layout whenever all entries match unique
    default roles with zero pair intersection (so char_v3_viktor_uv_cache.json stays
    100% compatible!). Whenever any extra/Raider gear would overlap or be unassigned,
    switches cleanly to the weighted zero-overlap shelf packer and asserts zero overlaps.
    """
    if not entries:
        return {}

    has_explicit = any(bool(e.get("atlas_rect")) for e in entries)
    if not has_explicit:
        # Fast path: preserve exact Viktor / Zombie legacy layout ONLY if zero collisions & all roles known
        roles_seen = set()
        legacy = {}
        ok = True
        for idx, entry in enumerate(entries):
            role = entry.get("role")
            if role not in _DEFAULT_ATLAS_RECTS or role in roles_seen:
                ok = False
                break
            r = _DEFAULT_ATLAS_RECTS[role]
            if any(_rects_overlap(r, existing) for existing in legacy.values()):
                ok = False
                break
            roles_seen.add(role)
            legacy[idx] = r
        if ok:
            _assert_no_rect_overlaps(legacy)
            return legacy

    # Explicit rects take priority; pack all remaining entries into clean zero-overlap layout
    assigned = {}
    remaining = []
    for idx, entry in enumerate(entries):
        if entry.get("atlas_rect"):
            assigned[idx] = tuple(float(x) for x in entry["atlas_rect"])
        else:
            remaining.append(idx)

    if not assigned:
        weights = {
            idx: float(_ATLAS_ROLE_WEIGHTS.get(str(entries[idx].get("role", "default")).lower(), 0.34))
            for idx in remaining
        }
        assigned = _shelf_pack_weighted(remaining, weights, margin=0.015, gap=0.012)
    elif remaining:
        # Caller specified partial explicit rects: pack remaining items in free bottom-right strip or full fallback grid
        n = len(remaining)
        cols = max(1, int(math.ceil(math.sqrt(n))))
        rows_cnt = max(1, int(math.ceil(n / float(cols))))
        cand_free = (0.695, 0.015, 0.985, 0.240)
        use_full = any(_rects_overlap(cand_free, r) for r in assigned.values())
        if use_full:
            # Find any collision-free slot via uniform full packer (keeps explicit only if non-overlapping)
            weights = {
                idx: float(_ATLAS_ROLE_WEIGHTS.get(str(entries[idx].get("role", "default")).lower(), 0.34))
                for idx in range(len(entries))
            }
            assigned = _shelf_pack_weighted(list(range(len(entries))), weights, margin=0.015, gap=0.012)
        else:
            fw = (cand_free[2] - cand_free[0]) / cols
            fh = (cand_free[3] - cand_free[1]) / rows_cnt
            pad = 0.006
            for i, idx in enumerate(remaining):
                cx = i % cols
                cy = i // cols
                assigned[idx] = (
                    cand_free[0] + cx * fw + pad,
                    cand_free[1] + cy * fh + pad,
                    cand_free[0] + (cx + 1) * fw - pad,
                    cand_free[1] + (cy + 1) * fh - pad,
                )

    _assert_no_rect_overlaps(assigned)
    return assigned


def _setup_uvatlast_layer(obj, rect, pad=0.004):
    """
    Preserves original 'UVMap', creates 'UVAtlas', and maps original UVs affinely
    inside rect = (u0, v0, u1, v1) with gutter padding.
    Returns affine UV transform metadata for FP_Viktor_Arms parity!
    """
    mesh = obj.data
    if not mesh.uv_layers:
        mesh.uv_layers.new(name="UVMap")
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.02, area_weight=0.0)
        bpy.ops.object.mode_set(mode="OBJECT")

    src_uv = mesh.uv_layers[0]
    src_uv.name = "UVMap"
    src_uv.active_render = True

    if "UVAtlas" in mesh.uv_layers:
        mesh.uv_layers.remove(mesh.uv_layers["UVAtlas"])
    atlas_uv = mesh.uv_layers.new(name="UVAtlas")

    n_loops = len(src_uv.data)
    if n_loops == 0:
        return {"rect": list(rect), "srcMin": [0.0, 0.0], "srcMax": [1.0, 1.0], "scale": [1.0, 1.0], "offset": [0.0, 0.0]}

    raw = np.empty(n_loops * 2, dtype=np.float32)
    src_uv.data.foreach_get("uv", raw)
    uvs = raw.reshape((n_loops, 2))
    umin, vmin = float(uvs[:, 0].min()), float(uvs[:, 1].min())
    umax, vmax = float(uvs[:, 0].max()), float(uvs[:, 1].max())
    du = max(1e-5, umax - umin)
    dv = max(1e-5, vmax - vmin)

    # Detect degenerate / clustered-dot / outlier UVs (e.g. culturalibre_male_boots collapses onto 4 px swatches!)
    p1 = np.percentile(uvs, 1, axis=0)
    p99 = np.percentile(uvs, 99, axis=0)
    ui = np.clip(((uvs[:, 0] - umin) / du * 16.0).astype(np.int32), 0, 15)
    vi = np.clip(((uvs[:, 1] - vmin) / dv * 16.0).astype(np.int32), 0, 15)
    _, cell_counts = np.unique(ui * 16 + vi, return_counts=True)
    top4_frac = float(np.sort(cell_counts)[-4:].sum()) / float(max(1, n_loops))
    stem_low = str(obj.get("v3_asset_stem", "")).lower()
    is_degenerate = (
        umin < -2.0 or vmin < -2.0 or umax > 3.0 or vmax > 3.0
        or (du > 1e-4 and float(p99[0] - p1[0]) < 0.20 * du)
        or (dv > 1e-4 and float(p99[1] - p1[1]) < 0.20 * dv)
        or (n_loops >= 60 and top4_frac > 0.45)
        or ("culturalibre_male_boots" in stem_low)
    )
    reprojected = False
    if is_degenerate:
        print(
            f"[CHAR V3 BAKER] Degenerate/outlier UVs on '{obj.name}' "
            f"(stem={stem_low}, span=[{umin:.2f}..{umax:.2f},{vmin:.2f}..{vmax:.2f}], top4={top4_frac:.1%}) "
            f"-> smart_project re-unwrap!"
        )
        mesh.uv_layers.active = src_uv
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.04, area_weight=0.0, scale_to_bounds=True)
        bpy.ops.object.mode_set(mode="OBJECT")
        # Re-fetch UV layer RNA pointers after Edit Mode (prevents Blender 5.0 ensure_layer_data_is_mutable crash!)
        src_uv = mesh.uv_layers.get("UVMap") or mesh.uv_layers[0]
        atlas_uv = mesh.uv_layers.get("UVAtlas")
        n_loops = len(src_uv.data)
        raw = np.empty(n_loops * 2, dtype=np.float32)
        src_uv.data.foreach_get("uv", raw)
        uvs = raw.reshape((n_loops, 2))
        umin, vmin = float(uvs[:, 0].min()), float(uvs[:, 1].min())
        umax, vmax = float(uvs[:, 0].max()), float(uvs[:, 1].max())
        du = max(1e-5, umax - umin)
        dv = max(1e-5, vmax - vmin)
        reprojected = True

    # For MPFB garments already cleanly inside [0, 1], preserve exact [0, 1] scale so FP arms match 1:1!
    if umin >= -0.02 and vmin >= -0.02 and umax <= 1.02 and vmax <= 1.02 and du >= 0.35 and dv >= 0.35:
        src_u0, src_v0, src_du, src_dv = 0.0, 0.0, 1.0, 1.0
    else:
        src_u0, src_v0, src_du, src_dv = umin, vmin, du, dv

    ru0, rv0, ru1, rv1 = rect[0] + pad, rect[1] + pad, rect[2] - pad, rect[3] - pad
    rw, rh = max(1e-4, ru1 - ru0), max(1e-4, rv1 - rv0)
    su = rw / src_du
    sv = rh / src_dv
    ou = ru0 - src_u0 * su
    ov = rv0 - src_v0 * sv

    out_uvs = np.empty_like(uvs)
    out_uvs[:, 0] = np.clip(uvs[:, 0] * su + ou, ru0, ru1)
    out_uvs[:, 1] = np.clip(uvs[:, 1] * sv + ov, rv0, rv1)
    atlas_uv.data.foreach_set("uv", out_uvs.ravel())

    # Re-fetch UV layer RNA pointers after uv_layers.new()/smart_project() (prevents Blender 5.0.1 OIIO crash!)
    u_src = mesh.uv_layers.get("UVMap")
    u_atl = mesh.uv_layers.get("UVAtlas")
    if u_atl is not None:
        mesh.uv_layers.active = u_atl
    if u_src is not None:
        u_src.active_render = True

    return {
        "rect": [round(float(x), 5) for x in rect],
        "srcMin": [round(src_u0, 5), round(src_v0, 5)],
        "srcMax": [round(src_u0 + src_du, 5), round(src_v0 + src_dv, 5)],
        "scale": [round(float(su), 6), round(float(sv), 6)],
        "offset": [round(float(ou), 6), round(float(ov), 6)],
        "reprojected": reprojected,
    }


def _build_temp_source_material(slot_name, role_spec, src_maps, mode):
    """
    Constructs a temporary Cycles material reading from the preserved 'UVMap'
    for baking into 'UVAtlas' under mode in {'ALBEDO', 'NORMAL', 'PROPS', 'ZONE'}.
    """
    mat = bpy.data.materials.new(f"_TmpV3Atlas_{mode}_{slot_name}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")

    base_rgb = role_spec["base_rgb"]
    metallic = float(role_spec["metallic"])
    smoothness = float(role_spec["smoothness"])
    zone_rgb = role_spec["zone_rgb"]
    weave_scale = float(role_spec["weave"])
    bump_str = float(role_spec["bump"])

    # Convert perceived sRGB role base_rgb to linear for Cycles shading/baking math
    lin_r = float(_srgb_to_linear(np.array([base_rgb[0]], dtype=np.float32))[0])
    lin_g = float(_srgb_to_linear(np.array([base_rgb[1]], dtype=np.float32))[0])
    lin_b = float(_srgb_to_linear(np.array([base_rgb[2]], dtype=np.float32))[0])

    if mode == "ZONE":
        emit = nt.nodes.new("ShaderNodeEmission")
        emit.inputs["Color"].default_value = (zone_rgb[0], zone_rgb[1], zone_rgb[2], 1.0)
        nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
        return mat

    if mode == "PROPS":
        emit = nt.nodes.new("ShaderNodeEmission")
        emit.inputs["Color"].default_value = (metallic, smoothness, 0.0, 1.0)
        nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
        return mat

    uv_node = nt.nodes.new("ShaderNodeUVMap")
    uv_node.uv_map = "UVMap"
    tc = nt.nodes.new("ShaderNodeTexCoord")

    if mode == "ALBEDO":
        emit = nt.nodes.new("ShaderNodeEmission")
        n_var = nt.nodes.new("ShaderNodeTexNoise")
        n_var.inputs["Scale"].default_value = weave_scale * 0.14
        n_var.inputs["Detail"].default_value = 5.0
        n_var.inputs["Roughness"].default_value = 0.65
        nt.links.new(tc.outputs["Object"], n_var.inputs["Vector"])

        n_weave = nt.nodes.new("ShaderNodeTexNoise")
        n_weave.inputs["Scale"].default_value = weave_scale
        n_weave.inputs["Detail"].default_value = 6.0
        nt.links.new(tc.outputs["Object"], n_weave.inputs["Vector"])

        mix_c = nt.nodes.new("ShaderNodeMix")
        mix_c.data_type = "RGBA"
        mix_c.inputs["A"].default_value = (lin_r * 0.86, lin_g * 0.86, lin_b * 0.86, 1.0)
        mix_c.inputs["B"].default_value = (min(1.0, lin_r * 1.12), min(1.0, lin_g * 1.12), min(1.0, lin_b * 1.12), 1.0)
        nt.links.new(n_var.outputs["Fac"], mix_c.inputs["Factor"])

        weave_ramp = nt.nodes.new("ShaderNodeMapRange")
        weave_ramp.inputs["To Min"].default_value = 0.88
        weave_ramp.inputs["To Max"].default_value = 1.08
        nt.links.new(n_weave.outputs["Fac"], weave_ramp.inputs["Value"])

        mul_w = nt.nodes.new("ShaderNodeMix")
        mul_w.data_type = "RGBA"
        mul_w.blend_type = "MULTIPLY"
        mul_w.inputs["Factor"].default_value = 0.60
        nt.links.new(mix_c.outputs["Result"], mul_w.inputs["A"])
        nt.links.new(weave_ramp.outputs["Result"], mul_w.inputs["B"])

        cur_out = mul_w.outputs["Result"]
        # Blend artist MPFB2 AO map softly into garment albedo for authentic seam depth
        ao_path = src_maps.get("ao")
        if ao_path and os.path.isfile(ao_path):
            im = bpy.data.images.load(ao_path, check_existing=True)
            im.colorspace_settings.name = "Non-Color"
            tex_ao = nt.nodes.new("ShaderNodeTexImage")
            tex_ao.image = im
            nt.links.new(uv_node.outputs["UV"], tex_ao.inputs["Vector"])
            mul_ao = nt.nodes.new("ShaderNodeMix")
            mul_ao.data_type = "RGBA"
            mul_ao.blend_type = "MULTIPLY"
            mul_ao.inputs["Factor"].default_value = 0.62
            nt.links.new(cur_out, mul_ao.inputs["A"])
            nt.links.new(tex_ao.outputs["Color"], mul_ao.inputs["B"])
            cur_out = mul_ao.outputs["Result"]

        nt.links.new(cur_out, emit.inputs["Color"])
        nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
        return mat

    # mode == "NORMAL"
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    # Fine weave/leather micro-bump in object coordinates
    n_micro = nt.nodes.new("ShaderNodeTexNoise")
    n_micro.inputs["Scale"].default_value = weave_scale
    n_micro.inputs["Detail"].default_value = 6.0
    n_micro.inputs["Roughness"].default_value = 0.62
    nt.links.new(tc.outputs["Object"], n_micro.inputs["Vector"])

    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = bump_str * 1.28
    bump.inputs["Distance"].default_value = 0.0028
    nt.links.new(n_micro.outputs["Fac"], bump.inputs["Height"])

    norm_path = src_maps.get("normal")
    if norm_path and os.path.isfile(norm_path):
        im_n = bpy.data.images.load(norm_path, check_existing=True)
        im_n.colorspace_settings.name = "Non-Color"
        tex_n = nt.nodes.new("ShaderNodeTexImage")
        tex_n.image = im_n
        nt.links.new(uv_node.outputs["UV"], tex_n.inputs["Vector"])
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.uv_map = "UVMap"
        nmap.inputs["Strength"].default_value = float(role_spec.get("normal_strength", 1.38))
        nt.links.new(tex_n.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bump.inputs["Normal"])

    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def _bake_atlas_pass(entries_data, bake_type, size, samples, mode_label, fill_rgba=(0.0, 0.0, 0.0, 1.0)):
    """Bakes all outfit entries cumulatively into a single shared atlas image buffer."""
    img = bpy.data.images.new(f"_V3Atlas_{mode_label}", width=size, height=size, alpha=True)
    img.colorspace_settings.name = "Non-Color"
    base_buf = np.empty((size, size, 4), dtype=np.float32)
    base_buf[:, :, 0] = fill_rgba[0]
    base_buf[:, :, 1] = fill_rgba[1]
    base_buf[:, :, 2] = fill_rgba[2]
    base_buf[:, :, 3] = fill_rgba[3]
    img.pixels.foreach_set(base_buf.ravel())

    scene = bpy.context.scene
    prev_engine = scene.render.engine
    prev_samples = scene.cycles.samples
    prev_device = scene.cycles.device
    prev_denoise = scene.cycles.use_denoising
    prev_margin = scene.render.bake.margin
    prev_clear = scene.render.bake.use_clear
    prev_nspace = scene.render.bake.normal_space
    prev_nr, prev_ng, prev_nb = scene.render.bake.normal_r, scene.render.bake.normal_g, scene.render.bake.normal_b

    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = int(samples)
    scene.cycles.use_denoising = False
    scene.render.bake.margin = max(4, size // 128)
    scene.render.bake.use_clear = False
    if bake_type == "NORMAL":
        scene.render.bake.normal_space = "TANGENT"
        scene.render.bake.normal_r = "POS_X"
        scene.render.bake.normal_g = "POS_Y"
        scene.render.bake.normal_b = "POS_Z"

    try:
        # Clear stale custom split normals on ALL scene meshes before Cycles baking to prevent Blender 5.0.1 OIIO ustring crash
        for sc_obj in bpy.data.objects:
            if sc_obj.type == "MESH" and "custom_normal" in sc_obj.data.attributes:
                bpy.ops.object.select_all(action="DESELECT")
                sc_obj.select_set(True)
                bpy.context.view_layer.objects.active = sc_obj
                bpy.ops.mesh.customdata_custom_splitnormals_clear()
        # Enforce valid UVMap.active_render=True + UVAtlas.active=True across ALL baked meshes (prevents Blender 5.0.1 OIIO crash!)
        for _ed in entries_data:
            _m = _ed["obj"].data
            _u_src = _m.uv_layers.get("UVMap")
            _u_atl = _m.uv_layers.get("UVAtlas")
            if _u_atl is not None:
                _m.uv_layers.active = _u_atl
            if _u_src is not None:
                _u_src.active_render = True
            elif _m.uv_layers:
                _m.uv_layers[0].active_render = True
        for ed in entries_data:
            obj = ed["obj"]
            mats = ed["temp_mats"][mode_label]
            # Assign slots IN-PLACE (NEVER clear() — Blender resets all polygon material_index to 0!)
            for si, m in enumerate(mats):
                if si < len(obj.data.materials):
                    obj.data.materials[si] = m
                else:
                    obj.data.materials.append(m)
            while len(obj.data.materials) > len(mats):
                obj.data.materials.pop()
            injected = []
            for m in mats:
                nt = m.node_tree
                t = nt.nodes.new("ShaderNodeTexImage")
                t.image = img
                for n in nt.nodes:
                    n.select = False
                t.select = True
                nt.nodes.active = t
                injected.append((nt, t))

            # Ensure UVAtlas is active target
            obj.data.uv_layers.active = obj.data.uv_layers["UVAtlas"]
            bpy.ops.object.select_all(action="DESELECT")
            obj.select_set(True)
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.bake(type=bake_type)

            for nt, t in injected:
                if t.name in nt.nodes:
                    nt.nodes.remove(t)

        out = np.empty(size * size * 4, dtype=np.float32)
        img.pixels.foreach_get(out)
        return out.reshape((size, size, 4)).copy()
    finally:
        bpy.data.images.remove(img)
        scene.render.engine = prev_engine
        scene.cycles.samples = prev_samples
        scene.cycles.device = prev_device
        scene.cycles.use_denoising = prev_denoise
        scene.render.bake.margin = prev_margin
        scene.render.bake.use_clear = prev_clear
        scene.render.bake.normal_space = prev_nspace
        scene.render.bake.normal_r, scene.render.bake.normal_g, scene.render.bake.normal_b = prev_nr, prev_ng, prev_nb


def bake_character_outfit_atlas_v3(
    outfit_entries,
    tex_dir,
    prefix="T_Char_V3_Viktor_Outfit",
    albedo_size=2048,
    map_size=1024,
    zone_mask_size=512,
    ao_samples=14,
    normal_samples=8,
    pad=0.004,
    zombie_weathering=None,
    raider_weathering=None,
):
    """
    Consolidates all garments & gear meshes into ONE non-overlapping PBR UVAtlas:
      - {prefix}_Albedo.png (2048 sRGB)
      - {prefix}_Normal.png (1024 OpenGL +Y tangent normal preserving real MPFB2 cloth folds!)
      - {prefix}_MaskMap.png (1024 RGBA Linear: R=Metallic, G=AO, B=WearDirtBlood, A=Smoothness)
      - {prefix}_ZoneMask.png (512 RGB Linear: R=Jacket, G=Pants/Beanie, B=Co-op Patch)
    Finalizes 'UVAtlas' as the sole canonical 'UVMap' on every baked mesh and returns
    the affine UV transform mapping for FP_Viktor_Arms parity.
    """
    os.makedirs(tex_dir, exist_ok=True)
    valid_entries = [e for e in outfit_entries if e.get("obj") is not None and e["obj"].type == "MESH"]
    if not valid_entries:
        raise ValueError("bake_character_outfit_atlas_v3 received zero valid mesh objects.")

    rects = _assign_atlas_rects(valid_entries)
    uv_transforms = {}
    entries_data = []
    created_temp_mats = []

    for idx, entry in enumerate(valid_entries):
        obj = entry["obj"]
        role = entry.get("role", "default")
        rect = rects[idx]
        tf = _setup_uvatlast_layer(obj, rect, pad=pad)
        uv_transforms[role] = tf

        base_spec = dict(_DEFAULT_ROLE_SPECS.get(role, _DEFAULT_ROLE_SPECS["default"]))
        for k in ("base_rgb", "metallic", "smoothness", "zone_rgb", "weave", "bump"):
            if k in entry and entry[k] is not None:
                base_spec[k] = entry[k]

        asset_dir = entry.get("asset_dir") or obj.get("v3_asset_dir")
        # If UVs were re-projected from scratch, drop old mismatched MPFB textures so procedural PBR bakes cleanly!
        if tf.get("reprojected"):
            src_maps = {"diffuse": None, "normal": None, "ao": None}
        else:
            src_maps = _find_mh_maps_in_dir(asset_dir)
            for mk, ek in (("diffuse", "source_diffuse"), ("normal", "source_normal"), ("ao", "source_ao")):
                if entry.get(ek):
                    src_maps[mk] = entry[ek]
        # Boost chunky knit sweater detail on WalkerM_B (toigo_fisherman_sweater)
        if "fisherman_sweater" in str(obj.get("v3_asset_stem", "")).lower():
            base_spec["weave"] = 420.0
            base_spec["bump"] = 0.48
            base_spec["normal_strength"] = 1.85

        mat_zones_in = entry.get("material_zones") or {}
        mat_zones_low = {k.lower(): v for k, v in mat_zones_in.items()}
        orig_mats = list(obj.data.materials)
        slot_names = [m.name if m else f"Slot_{si}" for si, m in enumerate(orig_mats)] or ["Slot_0"]

        temp_mats = {"ALBEDO": [], "NORMAL": [], "PROPS": [], "ZONE": []}
        for sname in slot_names:
            slot_spec = dict(base_spec)
            slow = sname.lower()
            # Apply GearZone_* defaults, then explicit entry overrides
            for gz_key, gz_val in _DEFAULT_GEARZONE_OVERRIDES.items():
                if gz_key in slow:
                    slot_spec.update(gz_val)
            for mk, mv in mat_zones_low.items():
                if mk in slow:
                    slot_spec.update(mv)
            # If a jacket mesh contains a collar slot, assign collar color/zone cleanly
            if role == "jacket" and "collar" in slow:
                slot_spec.update(_DEFAULT_ROLE_SPECS["collar"])

            for mode in ("ALBEDO", "NORMAL", "PROPS", "ZONE"):
                tm = _build_temp_source_material(sname, slot_spec, src_maps, mode)
                temp_mats[mode].append(tm)
                created_temp_mats.append(tm)

        entries_data.append({
            "obj": obj,
            "role": role,
            "orig_mats": orig_mats,
            "temp_mats": temp_mats,
        })

    # Hide non-outfit objects (head/hair/body_ref) during AO so outfits bake clean self-AO
    saved_hide = {}
    outfit_set = {ed["obj"] for ed in entries_data}
    for o in bpy.data.objects:
        if o.type == "MESH" and o not in outfit_set:
            saved_hide[o.name] = o.hide_render
            o.hide_render = True

    try:
        alb_lin = _bake_atlas_pass(entries_data, "EMIT", albedo_size, samples=4, mode_label="ALBEDO", fill_rgba=(0.06, 0.06, 0.06, 1.0))
        norm_arr = _bake_atlas_pass(entries_data, "NORMAL", map_size, samples=normal_samples, mode_label="NORMAL", fill_rgba=(0.5, 0.5, 1.0, 1.0))
        ao_arr = _bake_atlas_pass(entries_data, "AO", map_size, samples=ao_samples, mode_label="ALBEDO", fill_rgba=(1.0, 1.0, 1.0, 1.0))[:, :, 0]
        props_arr = _bake_atlas_pass(entries_data, "EMIT", map_size, samples=2, mode_label="PROPS", fill_rgba=(0.0, 0.20, 0.0, 1.0))
        zone_arr = _bake_atlas_pass(entries_data, "EMIT", zone_mask_size, samples=2, mode_label="ZONE", fill_rgba=(0.0, 0.0, 0.0, 1.0))
    finally:
        for oname, hr in saved_hide.items():
            o = bpy.data.objects.get(oname)
            if o is not None:
                o.hide_render = hr
        for ed in entries_data:
            obj = ed["obj"]
            orig_mats = ed["orig_mats"]
            for si, m in enumerate(orig_mats):
                if si < len(obj.data.materials):
                    obj.data.materials[si] = m
                else:
                    obj.data.materials.append(m)
            while len(obj.data.materials) > len(orig_mats):
                obj.data.materials.pop()
        for tm in created_temp_mats:
            if tm.name in bpy.data.materials:
                bpy.data.materials.remove(tm)

    # Composite subtle weathering, cavity grime & convex edge wear onto linear Albedo
    def _upscale_scalar(g, target_sz):
        if g.shape[0] == target_sz and g.shape[1] == target_sz:
            return g
        rgba = np.ones((g.shape[0], g.shape[1], 4), dtype=np.float32)
        rgba[:, :, 0] = g
        rgba[:, :, 1] = g
        rgba[:, :, 2] = g
        im = bpy.data.images.new("_TmpUp", width=g.shape[1], height=g.shape[0], alpha=False)
        try:
            im.colorspace_settings.name = "Non-Color"
            im.pixels.foreach_set(rgba.ravel())
            im.scale(target_sz, target_sz)
            buf = np.empty(target_sz * target_sz * 4, dtype=np.float32)
            im.pixels.foreach_get(buf)
            return buf.reshape((target_sz, target_sz, 4))[:, :, 0].copy()
        finally:
            bpy.data.images.remove(im)

    ao_hi = np.clip(_upscale_scalar(ao_arr, albedo_size), 0.28, 1.0)
    cavity_hi = np.clip((0.84 - ao_hi) / 0.56, 0.0, 1.0)
    blur_hi = _box_blur_2d(ao_hi, radius=5)
    convex_hi = np.clip((ao_hi - blur_hi) * 4.5, 0.0, 1.0)

    grime_lin = np.array([0.022, 0.017, 0.012], dtype=np.float32)[None, None, :]
    col_lin = np.clip(alb_lin[:, :, :3], 0.0, 1.0)
    col_lin = col_lin * (0.68 + 0.32 * ao_hi[:, :, None])
    col_lin = col_lin * (1.0 - (cavity_hi * 0.34)[:, :, None]) + grime_lin * (cavity_hi * 0.34)[:, :, None]
    col_lin = col_lin * (1.0 + (convex_hi * 0.24)[:, :, None])

    cavity_m = np.clip((0.84 - ao_arr) / 0.56, 0.0, 1.0)
    blur_m = _box_blur_2d(ao_arr, radius=3)
    convex_m = np.clip((ao_arr - blur_m) * 4.0, 0.0, 1.0)
    wear_dirt_mask = np.clip(cavity_m * 0.72 + convex_m * 0.35, 0.0, 1.0)
    smooth_out = np.clip(props_arr[:, :, 1], 0.08, 0.85)

    # Optional zombie garment weathering: subtle road grime, realistic coagulated blood splatters & oil stains!
    if zombie_weathering:
        blood_amt = float(zombie_weathering.get("bloodSplatter", 0.65))
        grime_amt = float(zombie_weathering.get("grimeStrength", 0.70))
        oil_amt = float(zombie_weathering.get("oilStains", 0.0))
        seed_w = int(zombie_weathering.get("seed", 907))

        # Only weather baked UV islands (keep empty atlas background clean dark slate!)
        # Albedo fill background was (0.06, 0.06, 0.06, 1.0) -> detect baked pixels via AO/delta or zone
        island_hi = np.clip(_upscale_scalar((ao_arr < 0.995).astype(np.float32), albedo_size), 0.0, 1.0)
        island_m = (ao_arr < 0.995).astype(np.float32)

        grime_fbm_hi = _tileable_fbm(albedo_size, seed=seed_w, octaves=(6, 12, 24, 48))
        blood_macro_hi = _tileable_fbm(albedo_size, seed=seed_w + 17, octaves=(4, 8, 16))
        blood_speck_hi = _tileable_fbm(albedo_size, seed=seed_w + 29, octaves=(16, 32, 64))
        # Tight ~10-20% splatter coverage + deep post-outbreak grime & fabric wear!
        blood_field_hi = blood_macro_hi * 0.58 + blood_speck_hi * 0.42
        thresh_hi = 0.70 - 0.12 * blood_amt
        splat_hi = _smoothstep_np(thresh_hi, thresh_hi + 0.13, blood_field_hi) * island_hi
        mud_hi = _smoothstep_np(0.30, 0.80, grime_fbm_hi) * grime_amt * island_hi
        # Extra lower-atlas grime (boots/pants/hem wear) & darkened aged fade!
        yy_hi = np.mgrid[0:albedo_size, 0:albedo_size][0].astype(np.float32) / float(albedo_size)
        hem_dirt_hi = (0.35 + 0.65 * (1.0 - _smoothstep_np(0.18, 0.78, yy_hi))) * island_hi

        mud_col = np.array([0.026, 0.020, 0.014], dtype=np.float32)[None, None, :]
        dry_blood_col = np.array([0.022, 0.0025, 0.002], dtype=np.float32)[None, None, :]
        fresh_blood_col = np.array([0.072, 0.004, 0.0028], dtype=np.float32)[None, None, :]
        # Optional: preserve bright signal-red Runner T-shirt readability on ZoneMask.R (#163)
        preserve_r_vivid = bool(zombie_weathering.get("preserveZoneRVivid", False))
        mud_weight = 0.52 * hem_dirt_hi
        blood_weight = np.full((albedo_size, albedo_size), 0.88, dtype=np.float32)
        if preserve_r_vivid:
            zone_r_hi = np.clip(_upscale_scalar(zone_arr[:, :, 0], albedo_size), 0.0, 1.0)
            mud_weight = mud_weight * (1.0 - zone_r_hi * 0.86)
            blood_weight = blood_weight * (1.0 - zone_r_hi * 0.78)
        col_lin = col_lin * (1.0 - mud_hi[:, :, None] * mud_weight[:, :, None]) + mud_col * (mud_hi[:, :, None] * mud_weight[:, :, None])
        b_col = dry_blood_col * 0.74 + fresh_blood_col * 0.26
        col_lin = col_lin * (1.0 - splat_hi[:, :, None] * blood_weight[:, :, None]) + b_col * (splat_hi[:, :, None] * blood_weight[:, :, None])

        # Boost cloth-fold normal relief slightly for gritty weathered garments!
        n_x = (norm_arr[:, :, 0] * 2.0 - 1.0) * 1.28
        n_y = (norm_arr[:, :, 1] * 2.0 - 1.0) * 1.28
        n_z = np.maximum(0.15, norm_arr[:, :, 2] * 2.0 - 1.0)
        n_inv = 1.0 / np.sqrt(n_x * n_x + n_y * n_y + n_z * n_z + 1e-8)
        norm_arr[:, :, 0] = n_x * n_inv * 0.5 + 0.5
        norm_arr[:, :, 1] = n_y * n_inv * 0.5 + 0.5
        norm_arr[:, :, 2] = n_z * n_inv * 0.5 + 0.5

        if oil_amt > 0.02:
            # Never coat matte industrial webbing harnesses in glossy oil!
            harness_mask_hi = np.zeros((albedo_size, albedo_size), dtype=np.float32)
            harness_mask_m = np.zeros((map_size, map_size), dtype=np.float32)
            for _idx_e, _ed in enumerate(valid_entries):
                if _ed.get("role") == "harness":
                    _hr = rects[_idx_e]
                    hx0, hx1 = int(_hr[0] * albedo_size), int(_hr[2] * albedo_size)
                    hy0, hy1 = int(_hr[1] * albedo_size), int(_hr[3] * albedo_size)
                    harness_mask_hi[hy0:hy1, hx0:hx1] = 1.0
                    mx0, mx1 = int(_hr[0] * map_size), int(_hr[2] * map_size)
                    my0, my1 = int(_hr[1] * map_size), int(_hr[3] * map_size)
                    harness_mask_m[my0:my1, mx0:mx1] = 1.0
            oil_fbm_hi = _tileable_fbm(albedo_size, seed=seed_w + 43, octaves=(4, 8, 16, 32))
            oil_hi = _smoothstep_np(0.50 - 0.10 * oil_amt, 0.76, oil_fbm_hi) * oil_amt * island_hi * (1.0 - harness_mask_hi * 0.85)
            oil_col = np.array([0.014, 0.012, 0.011], dtype=np.float32)[None, None, :]
            col_lin = col_lin * (1.0 - oil_hi[:, :, None] * 0.78) + oil_col * (oil_hi[:, :, None] * 0.78)

        # Matching map_size masks so wet blood & oil lower roughness locally via MaskMap.A!
        grime_fbm_m = _tileable_fbm(map_size, seed=seed_w, octaves=(6, 12, 24, 48))
        blood_macro_m = _tileable_fbm(map_size, seed=seed_w + 17, octaves=(4, 8, 16))
        blood_speck_m = _tileable_fbm(map_size, seed=seed_w + 29, octaves=(16, 32, 64))
        blood_field_m = blood_macro_m * 0.62 + blood_speck_m * 0.38
        splat_m = _smoothstep_np(thresh_hi, thresh_hi + 0.14, blood_field_m) * island_m
        mud_m = _smoothstep_np(0.38, 0.85, grime_fbm_m) * grime_amt * island_m
        if preserve_r_vivid:
            zone_r_m = np.clip(_upscale_scalar(zone_arr[:, :, 0], map_size), 0.0, 1.0)
            splat_m = splat_m * (1.0 - zone_r_m * 0.78)
            mud_m = mud_m * (1.0 - zone_r_m * 0.86)
        wear_dirt_mask = np.clip(np.maximum(wear_dirt_mask, np.maximum(mud_m * 0.80, splat_m)), 0.0, 1.0)
        smooth_out = np.clip(smooth_out * (1.0 - splat_m * 0.82) + 0.72 * (splat_m * 0.82), 0.08, 0.84)
        if oil_amt > 0.02:
            oil_fbm_m = _tileable_fbm(map_size, seed=seed_w + 43, octaves=(4, 8, 16, 32))
            oil_m = _smoothstep_np(0.50 - 0.10 * oil_amt, 0.76, oil_fbm_m) * oil_amt * island_m * (1.0 - harness_mask_m)
            smooth_out = np.clip(smooth_out * (1.0 - oil_m * 0.65) + 0.56 * (oil_m * 0.65), 0.08, 0.84)
            # Keep WorkHarness strictly matte (smoothness <= 0.24, metallic <= 0.04)!
            smooth_out = np.where(harness_mask_m > 0.5, np.minimum(smooth_out, 0.24), smooth_out)
            props_arr[:, :, 0] = np.where(harness_mask_m > 0.5, np.minimum(props_arr[:, :, 0], 0.04), props_arr[:, :, 0])
            wear_dirt_mask = np.maximum(wear_dirt_mask, oil_m * 0.90)

    # Optional Raider post-outbreak weathering: subtle dust/hem grime & light edge scuffs (NO zombie gore unless requested!)
    if raider_weathering:
        grime_amt = float(raider_weathering.get("grimeStrength", 0.36))
        scuff_amt = float(raider_weathering.get("scuffStrength", 0.32))
        blood_amt = float(raider_weathering.get("bloodSplatter", 0.0))
        seed_r = int(raider_weathering.get("seed", 1409))

        island_hi = np.clip(_upscale_scalar((ao_arr < 0.995).astype(np.float32), albedo_size), 0.0, 1.0)
        island_m = (ao_arr < 0.995).astype(np.float32)

        dust_fbm_hi = _tileable_fbm(albedo_size, seed=seed_r, octaves=(6, 12, 24, 48))
        scuff_fbm_hi = _tileable_fbm(albedo_size, seed=seed_r + 19, octaves=(16, 32, 64))
        yy_hi = np.mgrid[0:albedo_size, 0:albedo_size][0].astype(np.float32) / float(albedo_size)
        hem_grad_hi = (0.30 + 0.70 * (1.0 - _smoothstep_np(0.14, 0.82, yy_hi))) * island_hi

        dust_hi = _smoothstep_np(0.34, 0.84, dust_fbm_hi) * grime_amt * hem_grad_hi
        scuff_hi = _smoothstep_np(0.52, 0.86, scuff_fbm_hi) * convex_hi * scuff_amt * island_hi

        dust_col = np.array([0.048, 0.041, 0.032], dtype=np.float32)[None, None, :]
        col_lin = col_lin * (1.0 - dust_hi[:, :, None] * 0.30) + dust_col * (dust_hi[:, :, None] * 0.30)
        col_lin = col_lin * (1.0 + scuff_hi[:, :, None] * 0.22)

        if blood_amt > 0.02:
            b_macro_hi = _tileable_fbm(albedo_size, seed=seed_r + 31, octaves=(6, 12, 24))
            b_thresh = 0.78 - 0.14 * min(1.0, blood_amt)
            b_hi = _smoothstep_np(b_thresh, b_thresh + 0.10, b_macro_hi) * island_hi
            dry_b_col = np.array([0.028, 0.004, 0.003], dtype=np.float32)[None, None, :]
            col_lin = col_lin * (1.0 - b_hi[:, :, None] * 0.70) + dry_b_col * (b_hi[:, :, None] * 0.70)

        # Gentle fabric fold & tactical seam relief boost
        n_x = (norm_arr[:, :, 0] * 2.0 - 1.0) * 1.12
        n_y = (norm_arr[:, :, 1] * 2.0 - 1.0) * 1.12
        n_z = np.maximum(0.15, norm_arr[:, :, 2] * 2.0 - 1.0)
        n_inv = 1.0 / np.sqrt(n_x * n_x + n_y * n_y + n_z * n_z + 1e-8)
        norm_arr[:, :, 0] = n_x * n_inv * 0.5 + 0.5
        norm_arr[:, :, 1] = n_y * n_inv * 0.5 + 0.5
        norm_arr[:, :, 2] = n_z * n_inv * 0.5 + 0.5

        dust_fbm_m = _tileable_fbm(map_size, seed=seed_r, octaves=(6, 12, 24, 48))
        scuff_fbm_m = _tileable_fbm(map_size, seed=seed_r + 19, octaves=(16, 32, 64))
        yy_m = np.mgrid[0:map_size, 0:map_size][0].astype(np.float32) / float(map_size)
        hem_grad_m = (0.30 + 0.70 * (1.0 - _smoothstep_np(0.14, 0.82, yy_m))) * island_m
        dust_m = _smoothstep_np(0.34, 0.84, dust_fbm_m) * grime_amt * hem_grad_m
        scuff_m = _smoothstep_np(0.52, 0.86, scuff_fbm_m) * convex_m * scuff_amt * island_m
        wear_dirt_mask = np.clip(np.maximum(wear_dirt_mask, np.maximum(dust_m * 0.65, scuff_m * 0.80)), 0.0, 1.0)
        # Dust slightly mattes surfaces while keeping crisp leather/metal/rubber specular bands intact
        smooth_out = np.clip(smooth_out * (1.0 - dust_m * 0.16) + scuff_m * 0.04, 0.08, 0.85)

    alb_out = np.ones((albedo_size, albedo_size, 4), dtype=np.float32)
    alb_out[:, :, :3] = _linear_to_srgb(col_lin)
    alb_path = _save_rgba(alb_out, os.path.join(tex_dir, f"{prefix}_Albedo.png"), alpha=False)

    norm_arr[:, :, 3] = 1.0
    norm_path = _save_rgba(norm_arr, os.path.join(tex_dir, f"{prefix}_Normal.png"), alpha=False)

    mask_rgba = np.zeros((map_size, map_size, 4), dtype=np.float32)
    mask_rgba[:, :, 0] = np.clip(props_arr[:, :, 0], 0.0, 1.0)  # Metallic
    mask_rgba[:, :, 1] = np.clip(ao_arr, 0.28, 1.0)             # Cycles AO
    mask_rgba[:, :, 2] = wear_dirt_mask                         # Wear/Dirt/Blood
    mask_rgba[:, :, 3] = smooth_out                             # Smoothness
    mask_path = _save_rgba(mask_rgba, os.path.join(tex_dir, f"{prefix}_MaskMap.png"), alpha=True)

    zone_arr[:, :, 3] = 1.0
    zone_path = _save_rgba(np.clip(zone_arr, 0.0, 1.0), os.path.join(tex_dir, f"{prefix}_ZoneMask.png"), alpha=False)

    # Make UVAtlas the sole canonical 'UVMap' on every baked mesh
    # (Rename-before-remove avoids Blender 5.0 RNA pointer shift leaving 'UVAtlas'!)
    for ed in entries_data:
        mesh = ed["obj"].data
        for uname in [u.name for u in mesh.uv_layers if u.name != "UVAtlas"]:
            u_rem = mesh.uv_layers.get(uname)
            if u_rem is not None:
                u_rem.name = "_TmpDelUV"
                mesh.uv_layers.remove(mesh.uv_layers.get("_TmpDelUV"))
        new_uv = mesh.uv_layers.get("UVAtlas")
        if new_uv is not None:
            new_uv.name = "UVMap"
            mesh.uv_layers.active_index = 0
            new_uv.active_render = True

    print(f"[CHAR V3 BAKER] Outfit atlas baked ({len(entries_data)} meshes) -> {prefix}_*")
    return {
        "albedo": alb_path,
        "normal": norm_path,
        "maskMap": mask_path,
        "zoneMask": zone_path,
        "uvTransforms": uv_transforms,
    }


# ---------------------------------------------------------------------------
# 4. Hair / Beard / Eyebrows / Eyelashes 4-Quadrant RGBA Atlas Baker
# ---------------------------------------------------------------------------

def _make_procedural_eyebrow_card(q_size):
    """Creates a realistic soft feathered eyebrow alpha-strand card if a brow asset lacks a PNG."""
    yy, xx = np.mgrid[0:q_size, 0:q_size].astype(np.float32) / float(q_size)
    rng = np.random.default_rng(5123)
    alpha = np.zeros((q_size, q_size), dtype=np.float32)
    # Draw crisp diagonal hair strokes across a gently arched eyebrow silhouette
    for _ in range(360):
        t = rng.uniform(0.06, 0.94)
        arch = 0.44 + 0.14 * math.sin(t * math.pi)
        half_w = 0.11 * (1.0 - 0.55 * (t ** 1.6))
        cy = arch + rng.uniform(-half_w, half_w)
        cx = t
        ang = math.radians(18.0 + 36.0 * t + rng.uniform(-10.0, 10.0))
        dx = xx - cx
        dy = yy - cy
        ca, sa = math.cos(ang), math.sin(ang)
        u_l = dx * ca + dy * sa
        v_l = -dx * sa + dy * ca
        stroke = np.exp(-0.5 * ((u_l / 0.045) ** 2 + (v_l / 0.0045) ** 2))
        alpha = np.maximum(alpha, stroke * rng.uniform(0.55, 1.0))
    rgba = np.ones((q_size, q_size, 4), dtype=np.float32)
    rgba[:, :, :3] = 0.80
    rgba[:, :, 3] = np.clip(alpha, 0.0, 1.0)
    return rgba


def _find_hair_image(asset_dir):
    if not asset_dir or not os.path.isdir(asset_dir):
        return None
    cands = []
    for fn in sorted(os.listdir(asset_dir)):
        low = fn.lower()
        if low.endswith(".png") and "norm" not in low and "bump" not in low and "thumb" not in low:
            cands.append(os.path.abspath(os.path.join(asset_dir, fn)))
    if not cands:
        return None
    for c in cands:
        if "diffuse" in os.path.basename(c).lower():
            return c
    return cands[0]


def compute_beard_boundary_fade_mask(beard_obj, size=512, fade_dist_m=0.013):
    """
    Computes a real 3D Euclidean distance-to-open-boundary mask on beard_obj
    (0.0 at open cheek/upper-lip/neck mesh border -> 1.0 at >= fade_dist_m inward)
    and bakes it to a grayscale float32 array matching beard_obj's primary UVMap.
    Uses IN-PLACE slot swapping (never .clear()!) so material indices stay intact.
    """
    from mathutils.kdtree import KDTree

    mesh = beard_obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    b_edges = [e for e in bm.edges if len(e.link_faces) == 1]
    b_verts = list({v for e in b_edges for v in e.verts})
    if not b_verts:
        bm.free()
        return np.ones((size, size), dtype=np.float32)

    kd = KDTree(len(b_verts))
    for i, bv in enumerate(b_verts):
        kd.insert(bv.co, i)
    kd.balance()
    vert_fade = {}
    for v in bm.verts:
        _, _, d = kd.find(v.co)
        t = max(0.0, min(1.0, d / max(1e-4, float(fade_dist_m))))
        vert_fade[v.index] = t * t * (3.0 - 2.0 * t)
    bm.free()

    ca = mesh.color_attributes.get("_V3BeardFade") or mesh.color_attributes.new("_V3BeardFade", "FLOAT_COLOR", "CORNER")
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            fv = vert_fade.get(mesh.loops[li].vertex_index, 1.0)
            ca.data[li].color = (fv, fv, fv, 1.0)

    orig_mats = list(mesh.materials)
    tmp_mat = bpy.data.materials.new("_TmpBeardFadeEmit")
    tmp_mat.use_nodes = True
    nt = tmp_mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "_V3BeardFade"
    nt.links.new(attr.outputs["Color"], emit.inputs["Color"])
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    saved_hide = {}
    for o in bpy.data.objects:
        if o != beard_obj and o.type == "MESH":
            saved_hide[o.name] = o.hide_render
            o.hide_render = True

    if len(mesh.materials) == 0:
        mesh.materials.append(tmp_mat)
    else:
        for si in range(len(mesh.materials)):
            mesh.materials[si] = tmp_mat

    if "custom_normal" in beard_obj.data.attributes:
        bpy.ops.object.select_all(action="DESELECT")
        beard_obj.select_set(True)
        bpy.context.view_layer.objects.active = beard_obj
        bpy.ops.mesh.customdata_custom_splitnormals_clear()

    try:
        arr = _cycles_bake_image(beard_obj, "EMIT", size, samples=4, margin=8)
        return np.clip(arr[:, :, 0], 0.0, 1.0).copy()
    finally:
        for oname, hr in saved_hide.items():
            o = bpy.data.objects.get(oname)
            if o is not None:
                o.hide_render = hr
        for si, m in enumerate(orig_mats):
            if si < len(mesh.materials):
                mesh.materials[si] = m
            else:
                mesh.materials.append(m)
        while len(mesh.materials) > len(orig_mats):
            mesh.materials.pop()
        bpy.data.materials.remove(tmp_mat)
        if "_V3BeardFade" in mesh.color_attributes:
            mesh.color_attributes.remove(mesh.color_attributes["_V3BeardFade"])


def _apply_beard_boundary_and_strands(arr, tint_rgb, boundary_mask=None):
    """
    Softens beard perimeter using real 3D open-boundary fade + fine hair-strand breakup
    derived from the beard card's own fiber texture + subtle mottled ash-brown/silver hairs!
    """
    out = arr.copy()
    h, w, _ = out.shape
    raw_a = np.clip(out[:, :, 3], 0.0, 1.0)
    lum = 0.299 * out[:, :, 0] + 0.587 * out[:, :, 1] + 0.114 * out[:, :, 2]

    # High-pass fiber detail from the real MPFB2 beard hair texture + subtle multi-scale strand grain
    lum_blur = _box_blur_2d(lum, radius=5)
    real_fibers = np.clip(0.5 + (lum - lum_blur) * 7.5, 0.0, 1.0)
    fine_noise = _tileable_fbm(w, seed=5521, octaves=(32, 64, 128))
    if h != w:
        fine_noise = fine_noise[:h, :w]
    # Gently stretch noise slightly along fibers for organic whisker breakup
    strands = np.clip(real_fibers * 0.68 + fine_noise * 0.32, 0.0, 1.0)

    if boundary_mask is not None:
        bm_arr = boundary_mask
        if bm_arr.shape[0] != h or bm_arr.shape[1] != w:
            rgba_tmp = np.ones((bm_arr.shape[0], bm_arr.shape[1], 4), dtype=np.float32)
            rgba_tmp[:, :, 0] = bm_arr
            rgba_tmp[:, :, 1] = bm_arr
            rgba_tmp[:, :, 2] = bm_arr
            im = bpy.data.images.new("_TmpBM", width=bm_arr.shape[1], height=bm_arr.shape[0], alpha=False)
            try:
                im.colorspace_settings.name = "Non-Color"
                im.pixels.foreach_set(rgba_tmp.ravel())
                im.scale(w, h)
                buf = np.empty(w * h * 4, dtype=np.float32)
                im.pixels.foreach_get(buf)
                bm_arr = buf.reshape((h, w, 4))[:, :, 0].copy()
            finally:
                bpy.data.images.remove(im)

        # Hard zero at very border (0..0.14), feathery wispy whiskers from 0.14..0.95!
        border_kill = _smoothstep_np(0.02, 0.24, bm_arr)
        edge_wisps = _smoothstep_np(0.18, 0.88, bm_arr * 1.10 + (strands - 0.5) * 0.72)
        # Allow subtle skin/stubble peek-through even inside denser beard interior
        core_tex = 0.72 + 0.28 * strands
        out[:, :, 3] = np.clip(raw_a * border_kill * (edge_wisps * (1.0 - bm_arr) + core_tex * bm_arr), 0.0, 1.0)
    else:
        out[:, :, 3] = np.clip(raw_a * (0.72 + 0.28 * strands), 0.0, 1.0)

    # Rich mottled ash-brown / dark chestnut with subtle lighter weathered/grey whiskers
    opaque = out[:, :, 3] > 0.10
    if np.any(opaque):
        p10 = float(np.percentile(lum[opaque], 10))
        p95 = float(np.percentile(lum[opaque], 95))
    else:
        p10, p95 = 0.0, 0.70
    span = max(0.08, p95 - p10)
    lum_n = np.clip((lum - p10) / span, 0.0, 1.0)

    # Subtle weathered ash-brown hair variation (zero silvery blowout in Unity URP linear lighting!)
    silver_mask = _smoothstep_np(0.84, 0.98, real_fibers * 0.55 + fine_noise * 0.45) * 0.14
    base_shade = 0.36 + 0.78 * (lum_n * 0.65 + strands * 0.35)
    ash_rgb = np.array([0.26, 0.22, 0.18], dtype=np.float32)
    for c in range(3):
        col = float(tint_rgb[c]) * base_shade
        col = col * (1.0 - silver_mask) + ash_rgb[c] * silver_mask
        out[:, :, c] = np.clip(col, 0.0, 1.0)
    return out


def _tint_hair_card(arr, tint_rgb, shade_bias=0.45, is_eyebrow=False):
    """Tints an RGBA hair/beard/brow/lash card naturally while preserving crisp soft alpha tips."""
    out = arr.copy()
    alpha = out[:, :, 3]
    # If image is opaque RGB card, ONLY treat as luminance alpha mask for brows/lashes or true black-backed cards!
    # (Solid color hair textures like elvs_unkempt_french_braid have opacity=1.0 and dark ginger RGB -> keep solid!)
    if float(alpha.min()) > 0.98:
        lum_raw = 0.299 * out[:, :, 0] + 0.587 * out[:, :, 1] + 0.114 * out[:, :, 2]
        if is_eyebrow or (float(lum_raw.min()) < 0.04 and float(np.percentile(lum_raw, 15)) < 0.08):
            if float(lum_raw.max() - lum_raw.min()) > 0.25:
                alpha = np.clip(lum_raw, 0.0, 1.0)
                out[:, :, 3] = alpha

    if is_eyebrow:
        # Soft feather taper on eyebrow ends & outer edges (no harsh sticker rectangle!)
        h, w, _ = out.shape
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        out[:, :, 3] = np.clip(alpha * 1.08, 0.0, 1.0)
        alpha = out[:, :, 3]

    lum = 0.299 * out[:, :, 0] + 0.587 * out[:, :, 1] + 0.114 * out[:, :, 2]
    opaque = alpha > 0.16
    if np.any(opaque):
        p10 = float(np.percentile(lum[opaque], 10))
        p95 = float(np.percentile(lum[opaque], 95))
    else:
        p10, p95 = 0.0, 0.70
    span = max(0.08, p95 - p10)
    lum_n = np.clip((lum - p10) / span, 0.0, 1.0)
    shade = shade_bias + (1.32 - shade_bias) * lum_n
    for c in range(3):
        out[:, :, c] = np.clip(float(tint_rgb[c]) * shade, 0.0, 1.0)
    return out


def bake_character_hair_atlas_v3(
    hair_parts,
    tex_dir,
    prefix="T_Char_V3_Viktor_Hair",
    size=1024,
    hair_rgb=(0.18, 0.13, 0.09),
    beard_rgb=(0.16, 0.12, 0.09),
    brow_rgb=(0.14, 0.10, 0.08),
    lash_rgb=(0.06, 0.05, 0.045),
    gutter_px=8,
):
    """
    Packs Hair (Q0), Beard (Q1), Eyebrows (Q2), and Eyelashes (Q3) into one compact
    RGBA alpha texture {prefix}_Albedo.png and remaps UVs of each mesh cleanly into
    its padded quadrant so bilinear filtering & mipmaps never bleed across cards.

    hair_parts: dict mapping slot in {'hair', 'beard', 'eyebrows', 'eyelashes'} ->
      Blender object OR dict {'obj': obj, 'image': path_or_None, 'asset_dir': dir_or_None, 'tint': rgb}
    """
    os.makedirs(tex_dir, exist_ok=True)
    half = size // 2
    inner = half - 2 * gutter_px

    quadrants = {
        "hair":      (0, half, hair_rgb),      # top-left
        "beard":     (half, half, beard_rgb),  # top-right
        "eyebrows":  (0, 0, brow_rgb),         # bottom-left
        "eyelashes": (half, 0, lash_rgb),      # bottom-right
    }

    atlas = np.zeros((size, size, 4), dtype=np.float32)
    # Pre-fill transparent background with deep dark-brown RGB so Unity mipmaps/bilinear never bleed white halos!
    atlas[:, :, 0] = 0.12
    atlas[:, :, 1] = 0.09
    atlas[:, :, 2] = 0.07
    atlas[:, :, 3] = 0.0
    quad_meta = {}

    for slot, (qx, qy, default_rgb) in quadrants.items():
        spec = hair_parts.get(slot)
        if not spec:
            continue
        if isinstance(spec, dict):
            obj = spec.get("obj")
            src_img = spec.get("image")
            asset_dir = spec.get("asset_dir") or (obj.get("v3_asset_dir") if obj else None)
            tint = spec.get("tint") or default_rgb
        else:
            obj = spec
            src_img = None
            asset_dir = obj.get("v3_asset_dir") if obj else None
            tint = default_rgb

        if src_img is None:
            src_img = _find_hair_image(asset_dir)

        if src_img and os.path.isfile(src_img):
            card = _load_rgba(src_img, inner)
        elif slot == "eyebrows":
            card = _make_procedural_eyebrow_card(inner)
        else:
            card = np.ones((inner, inner, 4), dtype=np.float32)
            card[:, :, :3] = 0.85

        if slot == "beard":
            b_mask = spec.get("boundary_mask") if isinstance(spec, dict) else None
            tinted = _apply_beard_boundary_and_strands(card, tint, boundary_mask=b_mask)
        else:
            tinted = _tint_hair_card(
                card,
                tint,
                shade_bias=0.44 if slot == "eyebrows" else 0.46,
                is_eyebrow=(slot == "eyebrows"),
            )
        # Fill transparent pixels inside the card with dark tint RGB (zero white mipmap fringe!)
        low_a = tinted[:, :, 3] < 0.04
        if np.any(low_a):
            tinted[low_a, 0] = float(tint[0]) * 0.65
            tinted[low_a, 1] = float(tint[1]) * 0.65
            tinted[low_a, 2] = float(tint[2]) * 0.65
        atlas[qy + gutter_px : qy + gutter_px + inner, qx + gutter_px : qx + gutter_px + inner, :] = tinted

        # Remap UVs strictly into inner padded quadrant
        u0 = (qx + gutter_px) / float(size)
        v0 = (qy + gutter_px) / float(size)
        u1 = (qx + gutter_px + inner) / float(size)
        v1 = (qy + gutter_px + inner) / float(size)
        quad_meta[slot] = [round(u0, 5), round(v0, 5), round(u1, 5), round(v1, 5)]

        if obj is not None and obj.type == "MESH" and obj.data.uv_layers:
            uv_layer = obj.data.uv_layers[0]
            n_loops = len(uv_layer.data)
            if n_loops > 0:
                raw = np.empty(n_loops * 2, dtype=np.float32)
                uv_layer.data.foreach_get("uv", raw)
                uvs = raw.reshape((n_loops, 2))
                # Clamp tiny out-of-range hair UVs (e.g. short04 v=1.003) cleanly inside [0, 1]
                us = np.clip(uvs[:, 0], 0.0, 1.0)
                vs = np.clip(uvs[:, 1], 0.0, 1.0)
                out_uvs = np.empty_like(uvs)
                out_uvs[:, 0] = u0 + us * (u1 - u0)
                out_uvs[:, 1] = v0 + vs * (v1 - v0)
                uv_layer.data.foreach_set("uv", out_uvs.ravel())

    out_path = _save_rgba(atlas, os.path.join(tex_dir, f"{prefix}_Albedo.png"), alpha=True)
    print(f"[CHAR V3 BAKER] Hair 4-quadrant RGBA atlas saved -> {os.path.basename(out_path)}")
    return {"albedo": out_path, "quadrants": quad_meta}


# ---------------------------------------------------------------------------
# 5. Realistic Polar Eye Texture Generator
# ---------------------------------------------------------------------------

def generate_eye_texture_v3(
    out_path,
    size=512,
    iris_rgb=(0.30, 0.35, 0.26),
    sclera_rgb=(0.86, 0.83, 0.79),
    zombie_mode=False,
):
    """Generates a realistic hazel-grey polar eye texture (iris centered at UV (0.5, 0.5))."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32) / float(size)
    dx = (xx - 0.5) * 2.0
    dy = (yy - 0.5) * 2.0
    r = np.sqrt(dx * dx + dy * dy)
    ang = np.arctan2(dy, dx)

    sclera = np.array(sclera_rgb, dtype=np.float32)[None, None, :]
    edge_tint = np.clip((r - 0.52) / 0.48, 0.0, 1.0)[:, :, None]
    vein_col = np.array([0.70, 0.44, 0.42] if not zombie_mode else [0.54, 0.24, 0.22], dtype=np.float32)[None, None, :]
    sclera_fbm = _tileable_fbm(size, seed=821, octaves=(6, 12, 24))[:, :, None]
    # Very delicate warm reddish corner blush (zero white lightning lines, zero dots!)
    capillary = np.clip(1.0 - np.abs(sclera_fbm - 0.5) * 8.0, 0.0, 1.0)
    blend_amt = (edge_tint ** 1.8) * (0.16 + 0.14 * capillary if not zombie_mode else 0.28 + 0.22 * capillary)
    img = sclera * (1.0 - blend_amt) + vein_col * blend_amt

    iris_r = 0.48
    pupil_r = 0.19 if not zombie_mode else 0.13

    fibers = (
        0.50
        + 0.24 * np.sin(ang * 42.0 + np.sin(ang * 13.0) * 1.3)
        + 0.15 * np.sin(ang * 83.0 - r * 30.0)
        + 0.11 * np.cos(ang * 131.0 + r * 12.0)
    )
    iris_col = np.array(iris_rgb, dtype=np.float32)[None, None, :] * (0.72 if not zombie_mode else 1.0)
    collarette_col = iris_col * np.array([1.28, 1.08, 0.78], dtype=np.float32)[None, None, :]
    radial_t = np.clip((r - pupil_r) / max(1e-4, iris_r - pupil_r), 0.0, 1.0)[:, :, None]
    iris_shaded = (collarette_col * (1.0 - radial_t) + iris_col * radial_t) * (0.68 + 0.44 * fibers[:, :, None])

    # Soft dark limbal ring around iris edge
    limbal = np.exp(-0.5 * ((r - (iris_r - 0.018)) / 0.026) ** 2)[:, :, None]
    iris_shaded *= (1.0 - limbal * 0.56)

    iris_mask = np.clip((iris_r + 0.012 - r) / 0.022, 0.0, 1.0)[:, :, None]
    img = img * (1.0 - iris_mask) + iris_shaded * iris_mask

    pupil_mask = np.clip((pupil_r + 0.012 - r) / 0.020, 0.0, 1.0)[:, :, None]
    pupil_col = np.array([0.02, 0.02, 0.025] if not zombie_mode else [0.24, 0.26, 0.23], dtype=np.float32)[None, None, :]
    img = img * (1.0 - pupil_mask) + pupil_col * pupil_mask

    rgba = np.ones((size, size, 4), dtype=np.float32)
    rgba[:, :, :3] = np.clip(img, 0.0, 1.0)
    out = _save_rgba(rgba, out_path, alpha=False)
    print(f"[CHAR V3 BAKER] Polar eye texture saved -> {os.path.basename(out)}")
    return out
