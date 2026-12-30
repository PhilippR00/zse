"""
ZSE WorldGen Pipeline v4 — Blender 5.0 Sector Hero Landmarks & Architectural Silhouettes
Single-Owner builder for Shared Hero Landmarks (2 FBXs; S01 POI overlays superseded by POI V6).
Sector-02 (Map02_Altstadt) landmarks & props are owned exclusively by build_sector02_altstadt_kit.py.

All assets follow verified Phase-0 Blender->Unity FBX conventions:
  axis_forward='-Z', axis_up='Y', bake_space_transform=True
  Materials strictly match existing Assets/_Project/Art/Materials/ names (+ Mat_WindowGlass_Clear on skylight).

Run via:
  blender --background --python Tools/Blender/build_hero_landmarks_sectors.py -- Assets/_Project/Art/Models/Architecture/Landmarks
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector, Euler

FH = 3.5


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_material(name: str, rgba=(0.5, 0.5, 0.5, 1.0)):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = rgba
    return mat


def assign_material(obj, mat_name: str):
    mat = get_or_create_material(mat_name)
    if len(obj.data.materials) == 0:
        obj.data.materials.append(mat)
    else:
        obj.data.materials[0] = mat


def apply_box_uv(obj, texel_scale: float = 0.35):
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x * texel_scale, co.y * texel_scale
            elif ax >= ay and ax >= az:
                u, v = co.y * texel_scale, co.z * texel_scale
            else:
                u, v = co.x * texel_scale, co.z * texel_scale
            loop[uv_layer].uv = (u, v)
    bm.to_mesh(mesh)
    bm.free()


def make_box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete", bevel=0.0, uv_scale=0.35):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, profile=0.5, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_cyl(name, radius, depth, segments=10, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=radius, radius2=radius, depth=depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    assign_material(obj, mat)
    apply_box_uv(obj, 0.35)
    return obj


def make_h_column(objs, prefix, loc_xy, height, mat="Mat_MetalDark", base_mat="Mat_Concrete", w=0.22):
    """Builds a realistic steel H-beam column with anchored concrete plinth & steel base plate."""
    x, y = loc_xy
    # Low concrete pier + steel baseplate + anchor bolts
    objs.append(make_box(f"{prefix}_Plinth", (w + 0.16, w + 0.16, 0.14), loc=(x, y, 0.07), mat=base_mat, bevel=0.015))
    objs.append(make_box(f"{prefix}_BasePlate", (w + 0.09, w + 0.09, 0.025), loc=(x, y, 0.152), mat=mat, bevel=0.005))
    for bx in (-1, 1):
        for by in (-1, 1):
            objs.append(make_cyl(f"{prefix}_Bolt_{bx}_{by}", 0.014, 0.032, 6, loc=(x + bx * w * 0.45, y + by * w * 0.45, 0.172), mat="Mat_Trim_Zinc"))
    # H-beam flanges + web
    ch = height - 0.16
    cz = 0.16 + ch * 0.5
    objs.append(make_box(f"{prefix}_Web", (w * 0.72, 0.032, ch), loc=(x, y, cz), mat=mat, bevel=0.004))
    objs.append(make_box(f"{prefix}_FlangeL", (0.036, w, ch), loc=(x - w * 0.38, y, cz), mat=mat, bevel=0.005))
    objs.append(make_box(f"{prefix}_FlangeR", (0.036, w, ch), loc=(x + w * 0.38, y, cz), mat=mat, bevel=0.005))
    # Top capital plate
    objs.append(make_box(f"{prefix}_Cap", (w + 0.08, w + 0.08, 0.036), loc=(x, y, height - 0.018), mat=mat, bevel=0.006))


def export_fbx(objs, out_path: str):
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=out_path,
        use_selection=True,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=True,
        object_types={'MESH'},
        mesh_smooth_type='FACE',
        axis_forward='-Z',
        axis_up='Y',
        path_mode='AUTO',
    )
    print(f"Exported landmark -> {os.path.basename(out_path)} ({len(objs)} meshes)")


def make_sign_box(name, size, loc=(0, 0, 0), face_axis='+X', mat="Mat_SignSchule"):
    """Creates a thin framed sign plaque whose front face has exact [0..1] planar UVs so text reads left-to-right."""
    sx, sy, sz = size
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uv_layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        n = face.normal
        for loop in face.loops:
            co = loop.vert.co
            if face_axis == '+X' and n.x > 0.5:
                u = (co.y / max(sy, 1e-4)) + 0.5
                v = (co.z / max(sz, 1e-4)) + 0.5
                loop[uv_layer].uv = (u, v)
            elif face_axis == '-Y' and n.y < -0.5:
                u = (co.x / max(sx, 1e-4)) + 0.5
                v = (co.z / max(sz, 1e-4)) + 0.5
                loop[uv_layer].uv = (u, v)
            else:
                loop[uv_layer].uv = (0.02, 0.02)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    assign_material(obj, mat)
    return obj


# ---------------------------------------------------------------------------
# Shared Landmark (100% preserved)
# ---------------------------------------------------------------------------

def build_gable_roof_unit(out_dir):
    clear_scene()
    objs = []
    bm = bmesh.new()
    v0 = bm.verts.new((-0.5, -0.5, 0.0))
    v1 = bm.verts.new((0.5, -0.5, 0.0))
    v2 = bm.verts.new((0.5, 0.5, 0.0))
    v3 = bm.verts.new((-0.5, 0.5, 0.0))
    v4 = bm.verts.new((-0.5, 0.0, 1.0))
    v5 = bm.verts.new((0.5, 0.0, 1.0))
    bm.faces.new((v0, v1, v5, v4))
    bm.faces.new((v2, v3, v4, v5))
    bm.faces.new((v0, v4, v3))
    bm.faces.new((v1, v2, v5))
    bm.faces.new((v3, v2, v1, v0))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("GableRoof_Slate")
    bm.to_mesh(mesh)
    bm.free()
    roof_obj = bpy.data.objects.new("GableRoof_Slate", mesh)
    bpy.context.collection.objects.link(roof_obj)
    assign_material(roof_obj, "Mat_RoofSlate")
    apply_box_uv(roof_obj, 1.8)
    objs.append(roof_obj)
    objs.append(make_box("RidgeCap", (1.02, 0.04, 0.06), loc=(0, 0, 1.0), mat="Mat_MetalDark"))
    objs.append(make_box("Chimney", (0.08, 0.08, 0.45), loc=(0.24, 0.14, 0.92), mat="Mat_ClinkerBrick"))
    objs.append(make_box("ChimneyCap", (0.10, 0.10, 0.04), loc=(0.24, 0.14, 1.15), mat="Mat_Concrete"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_GableRoof_Unit.fbx"))


def build_exfil_tunnel_portal(out_dir):
    """Shared Quiet Road-End Evacuation Tunnel Portal (v4 upgrade, Issue #29).
    Open tunnel mouth faces Blender -Y -> Unity +Z; pivot (0,0,0) on ground at threshold."""
    clear_scene()
    objs = []
    # Main reinforced concrete portal headwall & stepped buttress piers
    # Deepened portal piers so nothing floats on bunker-mound slopes
    objs.append(make_box("Portal_PierL", (2.15, 1.56, 7.8), loc=(-4.85, 0.78, 2.3), mat="Mat_BunkerConcrete", bevel=0.05))
    objs.append(make_box("Portal_PierR", (2.15, 1.56, 7.8), loc=(4.85, 0.78, 2.3), mat="Mat_BunkerConcrete", bevel=0.05))
    objs.append(make_box("Portal_ButtressL", (0.72, 0.48, 5.4), loc=(-4.85, -0.14, 2.7), mat="Mat_Concrete", bevel=0.04))
    objs.append(make_box("Portal_ButtressR", (0.72, 0.48, 5.4), loc=(4.85, -0.14, 2.7), mat="Mat_Concrete", bevel=0.04))
    objs.append(make_box("Portal_Lintel", (11.9, 1.72, 1.88), loc=(0.0, 0.76, 5.56), mat="Mat_BunkerConcrete", bevel=0.05))
    objs.append(make_box("Portal_CopingCap", (12.25, 2.08, 0.24), loc=(0.0, 0.78, 6.56), mat="Mat_Concrete", bevel=0.03))
    objs.append(make_box("Portal_DripTrim", (12.30, 0.08, 0.10), loc=(0.0, -0.26, 6.46), mat="Mat_Trim_Zinc", bevel=0.008))
    # Top portal safety guardrail along coping edge
    objs.append(make_box("Portal_GuardTop", (11.8, 0.06, 0.06), loc=(0.0, -0.12, 7.66), mat="Mat_MetalDark", bevel=0.006))
    objs.append(make_box("Portal_GuardMid", (11.8, 0.04, 0.04), loc=(0.0, -0.12, 7.18), mat="Mat_MetalDark", bevel=0.005))
    for gx in (-5.7, -3.8, -1.9, 0.0, 1.9, 3.8, 5.7):
        objs.append(make_box(f"Portal_GuardPost_{gx:.1f}", (0.06, 0.06, 1.02), loc=(gx, -0.12, 7.16), mat="Mat_MetalDark", bevel=0.005))
    # Angled concrete retaining wing walls + coping caps (deepened foundation skirt down to z=-1.80m so zero edge floats when embedded in bunker earth mound!)
    objs.append(make_box("WingWall_L", (5.8, 1.05, 6.2), loc=(-8.2, -0.35, 1.3), rot=(0.0, 0.0, 0.28), mat="Mat_Concrete", bevel=0.04))
    objs.append(make_box("WingCap_L", (5.95, 1.24, 0.18), loc=(-8.2, -0.35, 4.45), rot=(0.0, 0.0, 0.28), mat="Mat_Trim_Zinc", bevel=0.015))
    objs.append(make_box("WingWall_R", (5.8, 1.05, 6.2), loc=(8.2, -0.35, 1.3), rot=(0.0, 0.0, -0.28), mat="Mat_Concrete", bevel=0.04))
    objs.append(make_box("WingCap_R", (5.95, 1.24, 0.18), loc=(8.2, -0.35, 4.45), rot=(0.0, 0.0, -0.28), mat="Mat_Trim_Zinc", bevel=0.015))
    # Deep recessed tunnel chamber + buried foundation skirt + shadow bulkhead (Issue #197: removed floating beveled Tunnel_EarthMound box!)
    # Real terrain earth mound sculpted behind & beside the bunker in generate_terrain.py hugs these concrete walls seamlessly.
    objs.append(make_box("Portal_FoundationSkirt", (12.2, 9.6, 2.2), loc=(0.0, 4.2, -1.05), mat="Mat_BunkerConcrete"))
    objs.append(make_box("Tunnel_WallL", (0.85, 8.4, 5.2), loc=(-4.20, 5.4, 2.55), mat="Mat_BunkerConcrete"))
    objs.append(make_box("Tunnel_WallR", (0.85, 8.4, 5.2), loc=(4.20, 5.4, 2.55), mat="Mat_BunkerConcrete"))
    objs.append(make_box("Tunnel_Ceiling", (9.4, 8.4, 0.90), loc=(0.0, 5.4, 5.20), mat="Mat_BunkerConcrete"))
    objs.append(make_box("Tunnel_BackWall", (9.6, 0.95, 6.6), loc=(0.0, 9.4, 2.95), mat="Mat_BunkerConcrete"))
    objs.append(make_box("Tunnel_BackShadow", (8.0, 0.4, 4.9), loc=(0.0, 8.8, 2.45), mat="Mat_WindowDark"))
    # Steel I-beam tunnel ribs + angled knee braces
    for ry in (1.4, 3.6, 5.8):
        objs.append(make_box(f"Tunnel_RibL_{ry}", (0.28, 0.28, 4.7), loc=(-3.72, ry, 2.35), mat="Mat_MetalDark", bevel=0.015))
        objs.append(make_box(f"Tunnel_RibR_{ry}", (0.28, 0.28, 4.7), loc=(3.72, ry, 2.35), mat="Mat_MetalDark", bevel=0.015))
        objs.append(make_box(f"Tunnel_RibTop_{ry}", (7.7, 0.28, 0.26), loc=(0.0, ry, 4.62), mat="Mat_MetalDark", bevel=0.015))
        objs.append(make_box(f"Tunnel_KneeL_{ry}", (0.95, 0.18, 0.18), loc=(-3.28, ry, 4.22), rot=(0.0, -0.78, 0.0), mat="Mat_MetalDark", bevel=0.010))
        objs.append(make_box(f"Tunnel_KneeR_{ry}", (0.95, 0.18, 0.18), loc=(3.28, ry, 4.22), rot=(0.0, 0.78, 0.0), mat="Mat_MetalDark", bevel=0.010))
    # Continuous steel cable trays + drainage pipe inside tunnel walls
    objs.append(make_box("Tunnel_CableTrayL", (0.20, 6.8, 0.08), loc=(-3.64, 4.6, 3.35), mat="Mat_Trim_Zinc", bevel=0.006))
    objs.append(make_box("Tunnel_CableTrayR", (0.20, 6.8, 0.08), loc=(3.64, 4.6, 3.35), mat="Mat_Trim_Zinc", bevel=0.006))
    objs.append(make_cyl("Tunnel_DrainPipeL", 0.09, 7.0, 10, loc=(-3.62, 4.6, 3.62), rot=(math.pi * 0.5, 0, 0), mat="Mat_MetalDark"))
    # Overhead quarantine signboard + gooseneck sign spotlights + twin warning beacon cages
    objs.append(make_box("Portal_SignBacking", (5.28, 0.18, 1.18), loc=(0.0, -0.10, 5.52), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_sign_box("Portal_SignFace", (4.96, 0.06, 0.98), loc=(0.0, -0.20, 5.52), face_axis='-Y', mat="Mat_SignQuarantine"))
    for sx in (-1.65, 1.65):
        objs.append(make_box(f"Portal_SpotArm_{sx:.2f}", (0.06, 0.58, 0.06), loc=(sx, -0.34, 6.26), mat="Mat_MetalDark", bevel=0.005))
        objs.append(make_box(f"Portal_SpotHead_{sx:.2f}", (0.28, 0.22, 0.14), loc=(sx, -0.62, 6.18), rot=(-0.45, 0, 0), mat="Mat_MetalDark", bevel=0.008))
    for bx in (-3.6, 3.6):
        objs.append(make_box(f"Portal_BeaconBox_{bx}", (0.52, 0.36, 0.52), loc=(bx, -0.18, 5.52), mat="Mat_MetalDark", bevel=0.02))
        objs.append(make_box(f"Portal_BeaconGlow_{bx}", (0.34, 0.14, 0.34), loc=(bx, -0.34, 5.52), mat="Mat_AmberEmissive", bevel=0.008))
        objs.append(make_box(f"Portal_Conduit_{bx}", (0.06, 0.06, 0.95), loc=(bx, -0.12, 6.12), mat="Mat_Trim_Zinc", bevel=0.005))
    # Tunnel interior caged overhead strip lights
    for ly in (2.2, 5.2):
        objs.append(make_box(f"Tunnel_LightCage_{ly}", (2.56, 0.34, 0.12), loc=(0.0, ly, 4.68), mat="Mat_MetalDark", bevel=0.010))
        objs.append(make_box(f"Tunnel_StripLight_{ly}", (2.40, 0.22, 0.07), loc=(0.0, ly, 4.61), mat="Mat_AmberEmissive", bevel=0.004))
    # Closed heavy industrial steel sectional/roller garage door sealing the tunnel mouth (Issue #168)
    # Replaces open dark/alpha-looking cavity across x in [-3.78, +3.78], z in [0, 4.62], recessed at y=+0.28.
    objs.append(make_box("GarageDoor_HeaderBox", (7.72, 0.58, 0.46), loc=(0.0, 0.28, 4.44), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box("GarageDoor_RailL", (0.20, 0.26, 4.54), loc=(-3.68, 0.24, 2.27), mat="Mat_MetalDark", bevel=0.01))
    objs.append(make_box("GarageDoor_RailR", (0.20, 0.26, 4.54), loc=(3.68, 0.24, 2.27), mat="Mat_MetalDark", bevel=0.01))
    # Solid steel backing slab so zero light leaks or alpha seams are ever visible
    objs.append(make_box("GarageDoor_Backing", (7.28, 0.10, 4.30), loc=(0.0, 0.34, 2.15), mat="Mat_MetalDark"))
    # Bottom rubber seal + yellow/black hazard kicker bar
    objs.append(make_box("GarageDoor_BottomSeal", (7.28, 0.16, 0.12), loc=(0.0, 0.26, 0.06), mat="Mat_WindowDark", bevel=0.008))
    objs.append(make_box("GarageDoor_HazardBar", (7.22, 0.14, 0.24), loc=(0.0, 0.25, 0.24), mat="Mat_QuarantineYellow", bevel=0.008))
    for hx in (-3.0, -1.8, -0.6, 0.6, 1.8, 3.0):
        objs.append(make_box(f"GarageDoor_HazardBlk_{hx:.1f}", (0.46, 0.16, 0.24), loc=(hx, 0.245, 0.24), mat="Mat_MetalDark", bevel=0.005))
    # 10 interlocking horizontal ribbed sectional steel panels (alternating rib depth reads unmistakably as a roller garage door)
    for pi in range(10):
        pz = 0.56 + pi * 0.38
        panel_mat = "Mat_Trim_Zinc" if pi != 6 else "Mat_MetalDark"
        objs.append(make_box(f"GarageDoor_Panel_{pi}", (7.20, 0.10, 0.34), loc=(0.0, 0.26, pz), mat=panel_mat, bevel=0.008))
        objs.append(make_box(f"GarageDoor_Rib_{pi}", (7.16, 0.04, 0.045), loc=(0.0, 0.20, pz - 0.14), mat="Mat_MetalDark", bevel=0.004))
    # Vertical steel reinforcement stiles + central lock bar / latch / slide bolts
    for sx in (-2.42, 0.0, 2.42):
        objs.append(make_box(f"GarageDoor_Stile_{sx:.2f}", (0.09, 0.05, 4.10), loc=(sx, 0.20, 2.25), mat="Mat_MetalDark", bevel=0.005))
    # Armored vision-slit window frames on eye-high-ish dark steel panel #6 (opaque dark panes backed by solid steel!)
    for wx in (-2.55, -1.28, 0.0, 1.28, 2.55):
        objs.append(make_box(f"GarageDoor_WinFrame_{wx:.2f}", (0.86, 0.06, 0.24), loc=(wx, 0.195, 2.84), mat="Mat_Trim_Zinc", bevel=0.005))
        objs.append(make_box(f"GarageDoor_WinPane_{wx:.2f}", (0.74, 0.04, 0.16), loc=(wx, 0.18, 2.84), mat="Mat_WindowDark"))
    # Central handle bar & side bolt locks
    objs.append(make_box("GarageDoor_LockPlate", (0.42, 0.06, 0.30), loc=(0.0, 0.19, 1.18), mat="Mat_MetalDark", bevel=0.008))
    objs.append(make_box("GarageDoor_Handle", (0.68, 0.09, 0.06), loc=(0.0, 0.14, 1.08), mat="Mat_QuarantineYellow", bevel=0.008))
    for side_x in (-3.32, 3.32):
        objs.append(make_box(f"GarageDoor_BoltBox_{side_x:.2f}", (0.28, 0.08, 0.16), loc=(side_x, 0.18, 1.22), mat="Mat_MetalDark", bevel=0.006))
        objs.append(make_box(f"GarageDoor_BoltPin_{side_x:.2f}", (0.36, 0.05, 0.05), loc=(side_x * 1.02, 0.16, 1.22), mat="Mat_QuarantineYellow", bevel=0.004))
    # Stepped concrete Jersey barriers framing approach lane
    for side in (-1, 1):
        bx = side * 3.85
        objs.append(make_box(f"Approach_BarrierBase_{side}", (0.82, 2.66, 0.28), loc=(bx, -1.65, 0.14), mat="Mat_Concrete", bevel=0.03))
        objs.append(make_box(f"Approach_Barrier_{side}", (0.54, 2.60, 0.72), loc=(bx, -1.65, 0.58), mat="Mat_Concrete", bevel=0.04))
        objs.append(make_box(f"Approach_Stripe_{side}", (0.58, 2.40, 0.16), loc=(bx, -1.65, 0.80), mat="Mat_QuarantineYellow", bevel=0.006))
    export_fbx(objs, os.path.join(out_dir, "Landmark_ExfilTunnel_Portal.fbx"))


def main():
    argv = sys.argv
    out_dir = argv[argv.index("--") + 1] if "--" in argv else "Assets/_Project/Art/Models/Architecture/Landmarks"
    out_dir = os.path.abspath(out_dir)

    if "--only-exfil" in argv:
        build_exfil_tunnel_portal(out_dir)
        print(f"=== Landmark_ExfilTunnel_Portal rebuilt in {out_dir} ===")
        return
    build_gable_roof_unit(out_dir)
    build_exfil_tunnel_portal(out_dir)
    print(f"=== All 2 Shared Hero Landmarks built in {out_dir} ===")


if __name__ == "__main__":
    main()
