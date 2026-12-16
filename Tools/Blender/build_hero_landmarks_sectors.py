"""
ZSE WorldGen Phase 3 — Blender 5.0 Sector Hero Landmarks & Architectural Silhouettes
Generates iconic, low-poly Clean-Gritty Stylized PBR Hero Landmarks for:
  - Shared: Landmark_GableRoof_Unit.fbx (pitched slate roof + chimney for Central European gable buildings)
  - Map01_Lindenstrasse: Nahkauf Canopy, Arztpraxis Canopy, KFZ-Werkstatt Gantry, Checkpoint Arch
  - Map02_Altstadt: Grundschule Clock Portal, Turnhalle Red-Cross Canopy, Rathaus Bell Turret,
                    Marktbrunnen Fountain, Abandoned Market Stall, Historic Town Wall Segment

All assets follow verified Phase-0 Blender->Unity FBX conventions:
  axis_forward='-Z', axis_up='Y', bake_space_transform=True
  Materials strictly match existing Assets/_Project/Art/Materials/ names.

Run via:
  blender --background --python Tools/Blender/build_hero_landmarks_sectors.py -- Assets/_Project/Art/Models/Architecture/Landmarks
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Vector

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
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = rot
    assign_material(obj, mat)
    apply_box_uv(obj, uv_scale)
    return obj


def make_cyl(name, radius, depth, segments=8, loc=(0, 0, 0), rot=(0, 0, 0), mat="Mat_Concrete"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=radius, radius2=radius, depth=depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = rot
    assign_material(obj, mat)
    apply_box_uv(obj, 0.35)
    return obj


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


def build_gable_roof_unit(out_dir):
    """Normalized 1m x 1m footprint, 1m tall pitched slate gable roof (ridge along X).
    Scale in Unity to (footprintX + 0.5m, roofHeight, footprintZ + 0.5m)."""
    clear_scene()
    objs = []

    # Triangular prism gable roof
    bm = bmesh.new()
    # 6 vertices: bottom rectangle (-0.5..0.5 in X and Y, z=0), ridge (-0.5..0.5 in X, y=0, z=1.0)
    v0 = bm.verts.new((-0.5, -0.5, 0.0))
    v1 = bm.verts.new((0.5, -0.5, 0.0))
    v2 = bm.verts.new((0.5, 0.5, 0.0))
    v3 = bm.verts.new((-0.5, 0.5, 0.0))
    v4 = bm.verts.new((-0.5, 0.0, 1.0))
    v5 = bm.verts.new((0.5, 0.0, 1.0))
    bm.faces.new((v0, v1, v5, v4))  # South slope
    bm.faces.new((v2, v3, v4, v5))  # North slope
    bm.faces.new((v0, v4, v3))      # West gable
    bm.faces.new((v1, v2, v5))      # East gable
    bm.faces.new((v3, v2, v1, v0))  # Underside
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("GableRoof_Slate")
    bm.to_mesh(mesh)
    bm.free()
    roof_obj = bpy.data.objects.new("GableRoof_Slate", mesh)
    bpy.context.collection.objects.link(roof_obj)
    assign_material(roof_obj, "Mat_RoofSlate")
    apply_box_uv(roof_obj, 1.8)
    objs.append(roof_obj)

    # Ridge cap beam
    objs.append(make_box("RidgeCap", (1.02, 0.04, 0.06), loc=(0, 0, 1.0), mat="Mat_MetalDark"))
    # Brick chimney off-center
    objs.append(make_box("Chimney", (0.08, 0.08, 0.45), loc=(0.24, 0.14, 0.92), mat="Mat_ClinkerBrick"))
    objs.append(make_box("ChimneyCap", (0.10, 0.10, 0.04), loc=(0.24, 0.14, 1.15), mat="Mat_Concrete"))

    export_fbx(objs, os.path.join(out_dir, "Landmark_GableRoof_Unit.fbx"))


def build_nahkauf_canopy(out_dir):
    """Map01 Main POI: 18x14m Nahkauf Supermarket east storefront canopy, amber fascia & roof HVAC."""
    clear_scene()
    objs = []
    # East front is Blender -X (since Blender +X -> Unity -X; Unity +X = East is Blender -X = -9.0)
    # Canopy protruding east along -X from x=-9.0 to -10.8, z=2.9
    objs.append(make_box("Canopy_Deck", (1.9, 10.6, 0.24), loc=(-9.9, 0.0, 2.95), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box("Canopy_Fascia_Yellow", (0.14, 10.6, 0.55), loc=(-10.82, 0.0, 3.12), mat="Mat_QuarantineYellow"))
    objs.append(make_box("Canopy_SignGlow", (0.08, 6.4, 0.34), loc=(-10.90, 0.0, 3.14), mat="Mat_AmberEmissive"))
    for py in (-4.8, 0.0, 4.8):
        objs.append(make_box(f"Canopy_Post_{py}", (0.18, 0.18, 2.95), loc=(-10.6, py, 1.475), mat="Mat_MetalDark"))
    # Rooftop HVAC units (1-story roof is at z=3.5)
    objs.append(make_box("Roof_HVAC_A", (2.4, 1.6, 1.1), loc=(2.5, -2.0, FH + 0.65), mat="Mat_MetalDark", bevel=0.03))
    objs.append(make_box("Roof_HVAC_B", (1.8, 1.4, 0.9), loc=(-2.0, 3.2, FH + 0.55), mat="Mat_Concrete", bevel=0.03))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Nahkauf_Canopy.fbx"))


def build_arztpraxis_canopy(out_dir):
    """Map01 Main POI: 14x12m Arztpraxis Dr. Weber west entrance awning + backlit medical red cross."""
    clear_scene()
    objs = []
    # West front is Unity -X = Blender +X (+7.0)
    objs.append(make_box("Clinic_Canopy", (1.8, 5.2, 0.18), loc=(7.85, 0.5, 2.9), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box("Clinic_Fascia", (0.12, 5.2, 0.42), loc=(8.72, 0.5, 3.05), mat="Mat_Plaster"))
    # Glowing Red Cross beacon mounted cleanly on solid west facade wall centered above canopy (clear of F1 windows at Y=±3.0!)
    objs.append(make_box("MedCross_Back", (0.14, 1.35, 1.35), loc=(7.16, 0.5, 4.35), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box("MedCross_H", (0.10, 0.92, 0.28), loc=(7.25, 0.5, 4.35), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("MedCross_V", (0.10, 0.28, 0.92), loc=(7.25, 0.5, 4.35), mat="Mat_EmissiveRedCross"))
    # NOTE: Removed legacy Clinic_RoofBox so pitched hip roof (Walmdach) has zero roof-box clipping!
    export_fbx(objs, os.path.join(out_dir, "Landmark_Arztpraxis_Canopy.fbx"))


def build_markt_apotheke_canopy(out_dir):
    """Map02 Main POI: 14x12m Markt-Apotheke east Marktplatz storefront canopy & glowing Red Cross beacon."""
    clear_scene()
    objs = []
    # East Marktplatz front is Unity +X = Blender -X (-7.0 for 14m width)
    objs.append(make_box("MarktApo_Canopy", (1.65, 9.6, 0.20), loc=(-7.82, 0.0, 3.02), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box("MarktApo_Fascia", (0.14, 9.6, 0.44), loc=(-8.64, 0.0, 3.16), mat="Mat_Plaster_OldTownCream", bevel=0.015))
    objs.append(make_box("MarktApo_Trim", (0.18, 9.7, 0.08), loc=(-8.64, 0.0, 3.40), mat="Mat_MetalDark"))
    # Glowing Red Cross pharmacy beacon mounted on East facade facing Marktplatz
    objs.append(make_box("MarktCross_Back", (0.16, 1.32, 1.32), loc=(-7.18, -2.6, 4.25), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box("MarktCross_H", (0.10, 0.90, 0.28), loc=(-7.28, -2.6, 4.25), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("MarktCross_V", (0.10, 0.28, 0.90), loc=(-7.28, -2.6, 4.25), mat="Mat_EmissiveRedCross"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_MarktApotheke_Canopy.fbx"))


def build_werkstatt_gantry(out_dir):
    """Map01 Main POI: 18x14m KFZ-Werkstatt industrial roof gantry & exhaust stacks."""
    clear_scene()
    objs = []
    # West front is Unity -X = Blender +X (+9.0)
    objs.append(make_box("Bay_Hood", (1.6, 8.8, 0.25), loc=(9.75, 0.5, 3.0), mat="Mat_MetalDark"))
    objs.append(make_box("Bay_HazardStrip", (0.12, 8.8, 0.32), loc=(10.52, 0.5, 3.05), mat="Mat_QuarantineYellow"))
    # Rooftop sign frame above 2-story roof (z=7.0)
    objs.append(make_box("Roof_SignBoard", (0.22, 8.4, 1.35), loc=(8.6, 0.0, 2 * FH + 1.1), mat="Mat_MetalDark", bevel=0.02))
    objs.append(make_box("Roof_SignAccent", (0.08, 7.6, 0.35), loc=(8.74, 0.0, 2 * FH + 1.15), mat="Mat_QuarantineYellow"))
    for cy in (-3.6, 3.6):
        objs.append(make_cyl(f"ExhaustStack_{cy}", 0.24, 2.2, segments=10, loc=(-4.0, cy, 2 * FH + 1.1), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Werkstatt_Gantry.fbx"))


def build_checkpoint_arch(out_dir):
    """Map01 Secondary POI: Quarantine Checkpoint South steel truss & warning beacon."""
    clear_scene()
    objs = []
    # Mounted along East front (Blender -X = -6.0 for 12x10m building)
    objs.append(make_box("Arch_LeftPost", (0.28, 0.28, 4.4), loc=(-6.9, -3.2, 2.2), mat="Mat_MetalDark"))
    objs.append(make_box("Arch_RightPost", (0.28, 0.28, 4.4), loc=(-6.9, 3.2, 2.2), mat="Mat_MetalDark"))
    objs.append(make_box("Arch_Beam", (0.34, 7.0, 0.68), loc=(-6.9, 0.0, 4.25), mat="Mat_QuarantineYellow", bevel=0.02))
    objs.append(make_box("Arch_Beacon", (0.32, 0.32, 0.32), loc=(-6.9, 0.0, 4.78), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("Arch_MedCrossH", (0.10, 0.9, 0.26), loc=(-7.10, 0.0, 4.25), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("Arch_MedCrossV", (0.10, 0.26, 0.9), loc=(-7.10, 0.0, 4.25), mat="Mat_EmissiveRedCross"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Checkpoint_Arch.fbx"))


def build_grundschule_portal(out_dir):
    """Map02 Main POI: 20x14m Grundschule Am Wall civic portico, rooftop clock turret & flagpole."""
    clear_scene()
    objs = []
    # West schoolyard front = Blender +X (+10.0)
    objs.append(make_box("Portico_Roof", (2.0, 5.4, 0.32), loc=(10.9, -1.0, 3.05), mat="Mat_Concrete", bevel=0.03))
    for py in (-3.3, 1.3):
        objs.append(make_box(f"Portico_Pillar_{py}", (0.35, 0.35, 3.0), loc=(11.6, py, 1.5), mat="Mat_Concrete"))
    # Central clock turret above gable roof (roof base at 2*FH=7.0, gable ridge ~9.8)
    objs.append(make_box("ClockTurret_Base", (3.2, 3.2, 3.4), loc=(0.0, 0.0, 2 * FH + 2.8), mat="Mat_ClinkerBrick", bevel=0.03))
    objs.append(make_box("ClockTurret_Roof", (3.6, 3.6, 1.2), loc=(0.0, 0.0, 2 * FH + 5.0), mat="Mat_RoofSlate", bevel=0.04))
    # Clock faces (warm amber dim dial visible from afar)
    objs.append(make_cyl("ClockFace_W", 0.72, 0.14, segments=16, loc=(1.65, 0.0, 2 * FH + 3.4), rot=(0, math.pi * 0.5, 0), mat="Mat_AmberEmissive"))
    objs.append(make_cyl("ClockFace_E", 0.72, 0.14, segments=16, loc=(-1.65, 0.0, 2 * FH + 3.4), rot=(0, math.pi * 0.5, 0), mat="Mat_AmberEmissive"))
    objs.append(make_cyl("ClockSpire", 0.08, 2.2, segments=8, loc=(0.0, 0.0, 2 * FH + 6.6), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Grundschule_Portal.fbx"))


def build_turnhalle_banner(out_dir):
    """Map02 Main POI: 18x12m Turnhalle Not-Lazarett red-cross emergency canopy & floodlight mast."""
    clear_scene()
    objs = []
    # East schoolyard entrance = Blender -X (-9.0)
    objs.append(make_box("Gym_Canopy", (1.8, 6.4, 0.22), loc=(-9.85, 0.0, 2.95), mat="Mat_MetalDark"))
    objs.append(make_box("Gym_Banner", (0.14, 5.8, 1.45), loc=(-9.15, 0.0, 4.15), mat="Mat_Plaster"))
    objs.append(make_box("Gym_CrossH", (0.10, 1.15, 0.34), loc=(-9.24, 0.0, 4.15), mat="Mat_EmissiveRedCross"))
    objs.append(make_box("Gym_CrossV", (0.10, 0.34, 1.15), loc=(-9.24, 0.0, 4.15), mat="Mat_EmissiveRedCross"))
    for vx in (-4.0, 0.0, 4.0):
        objs.append(make_box(f"Gym_Vent_{vx}", (1.6, 1.2, 0.75), loc=(vx, 0.0, FH + 0.48), mat="Mat_MetalDark"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Turnhalle_Banner.fbx"))


def build_rathaus_gable(out_dir):
    """Map02 Main POI: 16x14m Altes Rathaus tall belfry tower & arched Marktplatz portico."""
    clear_scene()
    objs = []
    # West Marktplatz facade = Blender +X (+8.0)
    objs.append(make_box("Rathaus_PorticoRoof", (2.2, 5.8, 0.38), loc=(9.0, -1.0, 3.1), mat="Mat_RoofSlate", bevel=0.03))
    for py in (-3.4, 1.4):
        objs.append(make_box(f"Rathaus_Col_{py}", (0.42, 0.42, 3.05), loc=(9.8, py, 1.525), mat="Mat_Plaster"))
    # Tall historic bell tower / belfry rising +6.5m above the 2-story roof so it's the #1 Altstadt skyline landmark!
    objs.append(make_box("Belfry_Shaft", (3.4, 3.4, 5.2), loc=(2.5, 0.0, 2 * FH + 3.4), mat="Mat_Plaster", bevel=0.04))
    objs.append(make_box("Belfry_Crown", (3.9, 3.9, 0.45), loc=(2.5, 0.0, 2 * FH + 6.1), mat="Mat_MetalDark"))
    objs.append(make_box("Belfry_Lantern", (2.4, 2.4, 1.8), loc=(2.5, 0.0, 2 * FH + 7.2), mat="Mat_RoofSlate"))
    objs.append(make_cyl("Belfry_Spire", 0.12, 2.8, segments=8, loc=(2.5, 0.0, 2 * FH + 9.4), mat="Mat_MetalDark"))
    objs.append(make_cyl("Rathaus_Clock", 0.78, 0.16, segments=16, loc=(4.26, 0.0, 2 * FH + 4.4), rot=(0, math.pi * 0.5, 0), mat="Mat_AmberEmissive"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Rathaus_Gable.fbx"))


def build_marktbrunnen(out_dir):
    """Map02 Central Marktplatz octagonal historic stone fountain."""
    clear_scene()
    objs = []
    objs.append(make_cyl("Fountain_Step", 3.4, 0.25, segments=8, loc=(0, 0, 0.125), mat="Mat_Concrete"))
    objs.append(make_cyl("Fountain_BasinRim", 2.7, 0.85, segments=8, loc=(0, 0, 0.55), mat="Mat_Plaster"))
    objs.append(make_cyl("Fountain_Column", 0.55, 2.6, segments=8, loc=(0, 0, 1.75), mat="Mat_Concrete"))
    objs.append(make_cyl("Fountain_TopBowl", 1.15, 0.28, segments=8, loc=(0, 0, 2.95), mat="Mat_Plaster"))
    objs.append(make_box("Fountain_Beacon", (0.35, 0.35, 0.35), loc=(0, 0, 3.28), mat="Mat_QuarantineYellow"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_Marktbrunnen.fbx"))


def build_market_stall(out_dir):
    """Map02 Abandoned wooden German market stall with weathered canopy."""
    clear_scene()
    objs = []
    objs.append(make_box("Stall_Counter", (3.2, 1.1, 0.92), loc=(0, 0, 0.46), mat="Mat_WoodWeathered", bevel=0.02))
    for px in (-1.5, 1.5):
        for py in (-0.48, 0.48):
            objs.append(make_box(f"Stall_Post_{px}_{py}", (0.10, 0.10, 2.35), loc=(px, py, 1.175), mat="Mat_WoodWeathered"))
    objs.append(make_box("Stall_Canopy", (3.5, 1.85, 0.10), loc=(0, 0, 2.38), rot=(0.18, 0, 0), mat="Mat_Sandbag"))
    export_fbx(objs, os.path.join(out_dir, "Landmark_MarketStall.fbx"))


def build_town_wall_segment(out_dir):
    """Map02 10m historic weathered medieval stone town wall segment for Nordwall."""
    clear_scene()
    objs = []
    objs.append(make_box("TownWall_Main", (10.0, 0.95, 3.2), loc=(0, 0, 1.6), mat="Mat_Concrete", bevel=0.04))
    objs.append(make_box("TownWall_Cap", (10.1, 1.15, 0.25), loc=(0, 0, 3.25), mat="Mat_RoofSlate", bevel=0.02))
    for cx in (-4.0, -2.0, 0.0, 2.0, 4.0):
        objs.append(make_box(f"Merlon_{cx}", (1.1, 0.95, 0.65), loc=(cx, 0, 3.65), mat="Mat_Concrete", bevel=0.02))
    export_fbx(objs, os.path.join(out_dir, "Landmark_TownWall_Segment.fbx"))


def main():
    argv = sys.argv
    if "--" in argv:
        out_dir = argv[argv.index("--") + 1]
    else:
        out_dir = "Assets/_Project/Art/Models/Architecture/Landmarks"
    out_dir = os.path.abspath(out_dir)

    build_gable_roof_unit(out_dir)
    build_nahkauf_canopy(out_dir)
    build_arztpraxis_canopy(out_dir)
    build_markt_apotheke_canopy(out_dir)
    build_werkstatt_gantry(out_dir)
    build_checkpoint_arch(out_dir)
    build_grundschule_portal(out_dir)
    build_turnhalle_banner(out_dir)
    build_rathaus_gable(out_dir)
    build_marktbrunnen(out_dir)
    build_market_stall(out_dir)
    build_town_wall_segment(out_dir)
    print(f"=== All 12 Sector Hero Landmarks built in {out_dir} ===")


if __name__ == "__main__":
    main()
