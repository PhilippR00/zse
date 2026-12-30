"""
ZSE POI V6 Seamless PBR Texture, Signage Atlas & Cycles Look-Dev Baker
======================================================================
Pure Blender 5.0 + NumPy (zero PIL dependency, STRICTLY EXPORT-FREE — zero
mesh/scene exports!).

Generates for every sector S01 .. S06 under:
  Assets/_Project/Art/Textures/POI_V6/<S>/
    - 11 canonical seamless PBR sets (first 3 at 2048x2048, next 8 at 1024x1024):
        T_POI_<S>_<Name>_Albedo.png   (sRGB)
        T_POI_<S>_<Name>_Normal.png   (Non-Color, OpenGL +X/+Y/+Z via periodic Sobel)
        T_POI_<S>_<Name>_MaskMap.png  (Linear RGBA: R=Metallic, G=AO, B=Curvature, A=Smoothness)
    - 1 signage atlas (1024x512, crisp 8-slot 2x4 German enamel/metal signs):
        T_POI_<S>_Signs_Albedo.png

CLI Usage:
  blender --background --python Tools/Blender/poi_v6_baker.py -- --sector S01
  blender --background --python Tools/Blender/poi_v6_baker.py -- --all
  blender --background --python Tools/Blender/poi_v6_baker.py -- --render-lookdev <models_dir> <out_png>
"""

from __future__ import annotations

import argparse
import hashlib
import math
import os
import sys
from typing import Dict, List, Tuple

import bpy
import numpy as np
from mathutils import Vector

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
TEX_ROOT = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Textures", "POI_V6")

# ---------------------------------------------------------------------------
# Canonical 66 Sector Texture Sets (EXACT 1:1 with WorldCompilerEditor.cs)
# Tuple: (material_name, resolution, recipe_kind, base_rgb_srgb, secondary_rgb_srgb, metallic, rough_base, normal_strength)
# ---------------------------------------------------------------------------

SECTOR_SPECS: Dict[str, List[Tuple[str, int, str, Tuple[float, float, float], Tuple[float, float, float], float, float, float]]] = {
    "S01": [
        ("RetailSandwich",    2048, "sandwich_panel",    (0.76, 0.77, 0.76), (0.34, 0.37, 0.39), 0.78, 0.36, 2.2),
        ("MineralPutzFine",   2048, "stucco_plaster",    (0.86, 0.83, 0.78), (0.76, 0.72, 0.66), 0.00, 0.88, 1.5),
        ("TownClinker",       2048, "clinker_brick",     (0.46, 0.24, 0.18), (0.64, 0.61, 0.57), 0.00, 0.80, 3.0),
        ("TerrazzoFloor",     1024, "terrazzo",          (0.68, 0.67, 0.64), (0.42, 0.40, 0.38), 0.00, 0.34, 0.8),
        ("WorkshopEpoxy",     1024, "epoxy_floor",       (0.32, 0.35, 0.36), (0.20, 0.22, 0.23), 0.05, 0.40, 1.0),
        ("AcousticCeiling",   1024, "acoustic_ceiling",  (0.86, 0.86, 0.83), (0.62, 0.62, 0.60), 0.00, 0.84, 1.2),
        ("HygieneTileWall",   1024, "ceramic_tiles",     (0.84, 0.87, 0.86), (0.62, 0.65, 0.64), 0.00, 0.26, 2.0),
        ("StandingSeamRoof",  1024, "standing_seam",     (0.32, 0.35, 0.38), (0.22, 0.24, 0.26), 0.86, 0.42, 2.8),
        ("TentCanvas",        1024, "woven_canvas",      (0.79, 0.77, 0.71), (0.62, 0.59, 0.52), 0.00, 0.88, 1.6),
        ("OakParquetVilla",   1024, "wood_parquet",      (0.54, 0.40, 0.25), (0.34, 0.24, 0.14), 0.00, 0.46, 1.7),
        ("ConcreteFortified", 1024, "concrete_raw",      (0.62, 0.61, 0.58), (0.46, 0.45, 0.43), 0.00, 0.82, 2.1),
    ],
    "S02": [
        ("BaroqueSandstone",     2048, "ashlar_stone",    (0.72, 0.64, 0.51), (0.50, 0.44, 0.35), 0.00, 0.84, 3.0),
        ("ChurchQuarryStone",    2048, "quarry_stone",    (0.48, 0.46, 0.42), (0.30, 0.29, 0.26), 0.00, 0.88, 3.6),
        ("AltstadtSlateHang",    2048, "slate_shingles",  (0.24, 0.26, 0.29), (0.14, 0.16, 0.18), 0.06, 0.66, 3.2),
        ("WilhelminianClinker",  1024, "clinker_brick",   (0.52, 0.29, 0.21), (0.68, 0.64, 0.58), 0.00, 0.78, 2.9),
        ("PatricianHalfTimber",  1024, "half_timber",     (0.81, 0.77, 0.69), (0.24, 0.17, 0.12), 0.00, 0.82, 3.2),
        ("GymSportsParquet",     1024, "wood_parquet",    (0.64, 0.47, 0.28), (0.48, 0.34, 0.19), 0.00, 0.36, 1.4),
        ("GymAcousticWood",      1024, "slat_wood",       (0.62, 0.48, 0.32), (0.24, 0.18, 0.13), 0.00, 0.68, 2.6),
        ("ChurchFlagstone",      1024, "flagstone",       (0.45, 0.43, 0.40), (0.27, 0.26, 0.24), 0.00, 0.74, 2.6),
        ("HistoricTerrazzo",     1024, "terrazzo",        (0.64, 0.61, 0.56), (0.36, 0.34, 0.30), 0.00, 0.36, 0.8),
        ("HistoricPlasterVault", 1024, "stucco_plaster",  (0.82, 0.79, 0.73), (0.66, 0.62, 0.55), 0.00, 0.90, 1.4),
        ("CopperPatina",         1024, "copper_patina",   (0.36, 0.56, 0.49), (0.27, 0.34, 0.28), 0.74, 0.48, 1.6),
    ],
    "S03": [
        ("BoardFormConcrete",   2048, "board_concrete",  (0.51, 0.50, 0.48), (0.35, 0.34, 0.32), 0.00, 0.84, 2.7),
        ("PetrolSteelCladding", 2048, "trapezoid_metal", (0.19, 0.35, 0.39), (0.12, 0.23, 0.26), 0.82, 0.42, 2.9),
        ("TarredTimber",        2048, "wood_plank",      (0.24, 0.19, 0.15), (0.13, 0.10, 0.08), 0.00, 0.76, 2.5),
        ("SteelGratingFloor",   1024, "steel_grating",   (0.30, 0.32, 0.33), (0.14, 0.15, 0.16), 0.90, 0.44, 3.6),
        ("WaterLabTiles",       1024, "ceramic_tiles",   (0.76, 0.82, 0.83), (0.50, 0.56, 0.57), 0.00, 0.28, 2.1),
        ("GalvanizedBarn",      1024, "trapezoid_metal", (0.55, 0.57, 0.58), (0.38, 0.39, 0.40), 0.85, 0.46, 2.8),
        ("BunkerConcrete",      1024, "concrete_raw",    (0.42, 0.42, 0.40), (0.27, 0.28, 0.25), 0.00, 0.86, 2.5),
        ("BitumenRoofMembrane", 1024, "bitumen_roof",    (0.20, 0.20, 0.21), (0.32, 0.31, 0.30), 0.00, 0.78, 2.1),
        ("ClubhousePlankFloor", 1024, "wood_plank",      (0.50, 0.37, 0.24), (0.31, 0.22, 0.14), 0.00, 0.58, 1.9),
        ("RustPipeMetal",       1024, "rusted_metal",    (0.40, 0.24, 0.15), (0.24, 0.25, 0.26), 0.68, 0.64, 2.3),
        ("AcousticLabWall",     1024, "stucco_plaster",  (0.74, 0.75, 0.72), (0.56, 0.57, 0.54), 0.00, 0.84, 1.4),
    ],
    "S04": [
        ("AlucobondFacade",       2048, "panel_grid",       (0.74, 0.76, 0.77), (0.42, 0.45, 0.47), 0.82, 0.30, 2.0),
        ("BrutalistWashConcrete", 2048, "wash_concrete",    (0.56, 0.55, 0.52), (0.39, 0.38, 0.35), 0.00, 0.88, 2.8),
        ("MedTechTrapezoid",      2048, "trapezoid_metal",  (0.62, 0.66, 0.68), (0.40, 0.44, 0.46), 0.84, 0.36, 2.7),
        ("ClinicLinoleumFloor",   1024, "terrazzo",         (0.72, 0.76, 0.75), (0.54, 0.60, 0.59), 0.00, 0.32, 0.6),
        ("SterileWallPanels",     1024, "panel_grid",       (0.86, 0.88, 0.87), (0.68, 0.71, 0.70), 0.06, 0.32, 1.5),
        ("OrStainlessTile",       1024, "ceramic_tiles",    (0.68, 0.74, 0.75), (0.48, 0.54, 0.56), 0.35, 0.24, 1.8),
        ("EmsRedPanel",           1024, "sandwich_panel",   (0.68, 0.16, 0.14), (0.42, 0.09, 0.08), 0.24, 0.36, 1.9),
        ("HospitalRoofMembrane",  1024, "bitumen_roof",     (0.36, 0.37, 0.38), (0.50, 0.50, 0.49), 0.00, 0.78, 1.9),
        ("WarmWoodPavilion",      1024, "slat_wood",        (0.64, 0.48, 0.32), (0.34, 0.24, 0.15), 0.00, 0.60, 2.5),
        ("LogisticsConcrete",     1024, "concrete_raw",     (0.50, 0.50, 0.49), (0.36, 0.36, 0.35), 0.00, 0.72, 1.8),
        ("ClinicCeiling",         1024, "acoustic_ceiling", (0.88, 0.89, 0.88), (0.68, 0.70, 0.69), 0.00, 0.80, 1.2),
    ],
    "S05": [
        ("SootRailClinker",     2048, "clinker_brick",   (0.36, 0.20, 0.16), (0.28, 0.27, 0.25), 0.00, 0.82, 3.2),
        ("WeatheredRailSteel",  2048, "rusted_metal",    (0.30, 0.31, 0.32), (0.40, 0.24, 0.14), 0.82, 0.52, 2.4),
        ("OliveMilitaryCanvas", 2048, "woven_canvas",    (0.34, 0.37, 0.25), (0.23, 0.25, 0.17), 0.00, 0.90, 1.8),
        ("DepotPitConcrete",    1024, "concrete_raw",    (0.38, 0.37, 0.35), (0.22, 0.21, 0.19), 0.00, 0.80, 2.2),
        ("ControlRoomTile",     1024, "ceramic_tiles",   (0.62, 0.64, 0.61), (0.40, 0.42, 0.39), 0.00, 0.34, 1.9),
        ("MilitaryConcrete",    1024, "board_concrete",  (0.47, 0.47, 0.43), (0.31, 0.31, 0.28), 0.00, 0.84, 2.5),
        ("FreightWoodDock",     1024, "wood_plank",      (0.40, 0.32, 0.23), (0.24, 0.19, 0.13), 0.00, 0.80, 2.6),
        ("RailRoofSlateMetal",  1024, "standing_seam",   (0.24, 0.25, 0.27), (0.16, 0.16, 0.17), 0.72, 0.54, 2.8),
        ("IsoContainerRibs",    1024, "trapezoid_metal", (0.28, 0.38, 0.42), (0.36, 0.23, 0.16), 0.78, 0.48, 3.6),
        ("RustSteelTruss",      1024, "rusted_metal",    (0.32, 0.22, 0.16), (0.22, 0.23, 0.24), 0.76, 0.62, 2.4),
        ("StationPlasterWall",  1024, "stucco_plaster",  (0.72, 0.68, 0.60), (0.50, 0.47, 0.41), 0.00, 0.88, 1.6),
    ],
    "S06": [
        ("ChemAluCladding",    2048, "trapezoid_metal",  (0.68, 0.70, 0.72), (0.44, 0.46, 0.48), 0.88, 0.34, 2.8),
        ("CleanroomCurtain",   2048, "panel_grid",       (0.78, 0.84, 0.86), (0.38, 0.46, 0.50), 0.65, 0.24, 1.8),
        ("FireStationClinker", 2048, "clinker_brick",    (0.56, 0.21, 0.18), (0.64, 0.62, 0.58), 0.00, 0.78, 3.0),
        ("AcidEpoxyFloor",     1024, "epoxy_floor",      (0.34, 0.40, 0.38), (0.22, 0.27, 0.25), 0.08, 0.34, 0.9),
        ("CatwalkGrating",     1024, "steel_grating",    (0.28, 0.30, 0.32), (0.12, 0.13, 0.14), 0.92, 0.40, 3.8),
        ("BlastConcrete",      1024, "board_concrete",   (0.45, 0.45, 0.44), (0.29, 0.29, 0.28), 0.00, 0.86, 2.8),
        ("HazardStripeTrim",   1024, "hazard_stripe",    (0.84, 0.66, 0.12), (0.13, 0.13, 0.14), 0.08, 0.48, 1.3),
        ("ChemRoofTech",       1024, "bitumen_roof",     (0.25, 0.27, 0.29), (0.38, 0.40, 0.42), 0.12, 0.74, 2.1),
        ("ControlRoomFloor",   1024, "terrazzo",         (0.40, 0.43, 0.45), (0.26, 0.29, 0.31), 0.04, 0.38, 0.8),
        ("DepotFloorNonSlip",  1024, "concrete_raw",     (0.34, 0.34, 0.34), (0.22, 0.22, 0.22), 0.00, 0.78, 2.4),
        ("CleanroomCeiling",   1024, "acoustic_ceiling", (0.88, 0.90, 0.90), (0.64, 0.68, 0.69), 0.10, 0.74, 1.2),
    ],
}

# 8-slot 2x4 enamel/metal signage per sector: (title, subtitle, bg_rgb, fg_rgb, accent_rgb)
SECTOR_SIGNS: Dict[str, List[Tuple[str, str, Tuple[float, float, float], Tuple[float, float, float], Tuple[float, float, float]]]] = {
    "S01": [
        ("NAHKAUF",         "MARKT - FRISCHE",       (0.14, 0.34, 0.20), (0.94, 0.92, 0.84), (0.82, 0.20, 0.16)),
        ("LINDEN-APOTHEKE", "NOTDIENST",             (0.92, 0.91, 0.87), (0.14, 0.18, 0.16), (0.76, 0.14, 0.14)),
        ("ARZTPRAXIS",      "DR. WEBER",             (0.90, 0.92, 0.94), (0.12, 0.24, 0.38), (0.20, 0.52, 0.74)),
        ("KFZ-WERKSTATT",   "SERVICE & REIFEN",      (0.18, 0.24, 0.34), (0.92, 0.88, 0.76), (0.84, 0.58, 0.16)),
        ("SANITAET",        "CHECKPOINT SUED",       (0.86, 0.70, 0.18), (0.12, 0.12, 0.12), (0.74, 0.14, 0.14)),
        ("STADTWERKE",      "TRAFO & LAGER",         (0.24, 0.27, 0.30), (0.90, 0.88, 0.80), (0.84, 0.64, 0.16)),
        ("WACHPOSTEN",      "SPERRZONE SO",          (0.82, 0.66, 0.16), (0.12, 0.12, 0.12), (0.12, 0.12, 0.12)),
        ("NOTAUFNAHME",     "ERSTE HILFE",           (0.76, 0.16, 0.14), (0.96, 0.96, 0.94), (0.96, 0.96, 0.94)),
    ],
    "S02": [
        ("RATHAUS",         "BUERGERAMT",            (0.90, 0.87, 0.80), (0.18, 0.16, 0.14), (0.58, 0.42, 0.18)),
        ("GRUNDSCHULE",     "AM WALL",               (0.16, 0.28, 0.44), (0.94, 0.92, 0.86), (0.80, 0.64, 0.22)),
        ("TURNHALLE",       "NOT-LAZARETT",          (0.86, 0.72, 0.18), (0.14, 0.14, 0.14), (0.74, 0.14, 0.14)),
        ("MARKT-APOTHEKE",  "DROGERIE",              (0.92, 0.91, 0.87), (0.14, 0.20, 0.16), (0.76, 0.14, 0.14)),
        ("ST. JAKOBUS",     "PFARRHEIM",             (0.24, 0.22, 0.20), (0.90, 0.85, 0.72), (0.64, 0.50, 0.24)),
        ("BAECKEREI",       "CAFE AM MARKT",         (0.42, 0.22, 0.14), (0.96, 0.90, 0.78), (0.82, 0.62, 0.24)),
        ("POSTAMT",         "PAKETLAGER OST",        (0.86, 0.68, 0.12), (0.14, 0.14, 0.14), (0.14, 0.14, 0.14)),
        ("EISENWAREN",      "SCHLOSSER-HOF",         (0.22, 0.26, 0.30), (0.90, 0.88, 0.82), (0.72, 0.32, 0.18)),
    ],
    "S03": [
        ("KLAERWERK",       "LABOR & BETRIEB",       (0.16, 0.32, 0.36), (0.92, 0.94, 0.92), (0.80, 0.66, 0.16)),
        ("PUMPWERK",        "RECHENHALLE",           (0.20, 0.34, 0.40), (0.92, 0.92, 0.88), (0.82, 0.48, 0.14)),
        ("SCHLAMMHALLE",    "WERKHOF WEST",          (0.26, 0.28, 0.30), (0.90, 0.88, 0.82), (0.84, 0.66, 0.14)),
        ("SCHLEUSE",        "KONTROLLHAUS",          (0.18, 0.28, 0.36), (0.92, 0.92, 0.90), (0.76, 0.22, 0.16)),
        ("GAERTNEREI",      "GEWAECHSHAUS",          (0.18, 0.36, 0.22), (0.92, 0.92, 0.84), (0.64, 0.74, 0.30)),
        ("ANGLERHEIM",      "BOOTSHAUS SUED",        (0.22, 0.28, 0.22), (0.92, 0.88, 0.78), (0.72, 0.50, 0.22)),
        ("VEREINSHEIM",     "SANITAETSZELT",         (0.86, 0.70, 0.18), (0.14, 0.14, 0.14), (0.76, 0.14, 0.14)),
        ("WACHBUNKER",      "SPERRLINIE OST",        (0.30, 0.31, 0.28), (0.92, 0.86, 0.66), (0.82, 0.62, 0.14)),
    ],
    "S04": [
        ("ST. ELISABETH",   "KLINIKUM HAUPTBAU",     (0.14, 0.28, 0.46), (0.95, 0.96, 0.96), (0.78, 0.16, 0.16)),
        ("NOTAUFNAHME",     "ZUFAHRT RTW",           (0.76, 0.14, 0.14), (0.96, 0.96, 0.95), (0.96, 0.96, 0.95)),
        ("RETTUNGSWACHE",   "RTW-DEPOT 04",          (0.78, 0.18, 0.14), (0.96, 0.96, 0.92), (0.90, 0.76, 0.20)),
        ("KLINIK-APOTHEKE", "ZENTRALLAGER",          (0.92, 0.94, 0.92), (0.14, 0.24, 0.20), (0.76, 0.14, 0.14)),
        ("MEDTECH",         "LOGISTIK OST",          (0.20, 0.30, 0.38), (0.92, 0.94, 0.94), (0.24, 0.64, 0.72)),
        ("PATHOLOGIE",      "ISOLATIONS-LABOR",      (0.84, 0.66, 0.16), (0.12, 0.12, 0.12), (0.12, 0.12, 0.12)),
        ("SANITAETSHAUS",   "PRAXIS-PAVILLON",       (0.90, 0.92, 0.92), (0.16, 0.28, 0.34), (0.22, 0.54, 0.46)),
        ("VERWALTUNG",      "PARKEINF. OST",         (0.22, 0.26, 0.30), (0.92, 0.92, 0.90), (0.34, 0.58, 0.78)),
    ],
    "S05": [
        ("STELLWERK",       "FUNKZENTRALE",          (0.18, 0.22, 0.26), (0.94, 0.92, 0.86), (0.84, 0.62, 0.16)),
        ("LOKSCHUPPEN",     "WARTUNGSGRUBE",         (0.26, 0.22, 0.20), (0.92, 0.88, 0.78), (0.74, 0.22, 0.16)),
        ("RANGIERHALLE",    "VERLADEGLEIS 3",        (0.20, 0.26, 0.32), (0.92, 0.90, 0.84), (0.84, 0.66, 0.16)),
        ("GUETERHOF",       "ZOLL & BUERO",          (0.24, 0.26, 0.24), (0.92, 0.90, 0.82), (0.74, 0.52, 0.20)),
        ("FELD-LAZARETT",   "EVAK-TRIAGE",           (0.88, 0.86, 0.80), (0.16, 0.20, 0.14), (0.76, 0.14, 0.14)),
        ("CHECKPOINT",      "MILITAER-KOMMANDO",     (0.28, 0.32, 0.22), (0.92, 0.88, 0.74), (0.84, 0.66, 0.16)),
        ("MUNITIONSDEPOT",  "SPERRBEREICH WEST",     (0.84, 0.64, 0.14), (0.12, 0.12, 0.12), (0.72, 0.16, 0.14)),
        ("KRANWACHE",       "CONTAINER-UMSCHL.",     (0.18, 0.30, 0.36), (0.92, 0.92, 0.88), (0.86, 0.56, 0.16)),
    ],
    "S06": [
        ("SERUM-LABOR",     "SYNTHESE BSL-3",        (0.16, 0.32, 0.38), (0.94, 0.96, 0.96), (0.84, 0.66, 0.14)),
        ("WERKSFEUERWEHR",  "DEKON-STATION",         (0.74, 0.15, 0.13), (0.96, 0.95, 0.92), (0.90, 0.78, 0.22)),
        ("REAKTORHALLE",    "PROZESS-ANLAGE",        (0.84, 0.66, 0.14), (0.12, 0.12, 0.12), (0.12, 0.12, 0.12)),
        ("LEITSTAND",       "KONTROLLZENTRUM",       (0.18, 0.24, 0.30), (0.92, 0.94, 0.94), (0.24, 0.74, 0.82)),
        ("GEFAHRSTOFF",     "ABFULLHALLE 06",        (0.86, 0.66, 0.12), (0.12, 0.12, 0.12), (0.76, 0.14, 0.14)),
        ("KUEHLWERK",       "UMSPANNSTATION NO",     (0.24, 0.28, 0.32), (0.92, 0.92, 0.88), (0.84, 0.66, 0.14)),
        ("LKW-WAAGE",       "VERSAND WEST",          (0.22, 0.26, 0.28), (0.92, 0.90, 0.84), (0.78, 0.54, 0.16)),
        ("WERKSTOR SUED",   "SICHERHEIT",            (0.26, 0.18, 0.16), (0.94, 0.90, 0.82), (0.84, 0.64, 0.14)),
    ],
}

# ---------------------------------------------------------------------------
# Fast Pure-NumPy Periodic Noise & Image Helpers
# ---------------------------------------------------------------------------

def _seed_int(*parts: str) -> int:
    h = hashlib.blake2b("|".join(parts).encode("utf-8"), digest_size=8).digest()
    return int.from_bytes(h, "little") & 0xFFFFFFFF


def _tileable_fbm(res: int, rng: np.random.Generator, freqs: Tuple[Tuple[int, float], ...]) -> np.ndarray:
    """Super-fast 100% seamless periodic multi-frequency value noise via bilinear tile upsampling."""
    acc = np.zeros((res, res), dtype=np.float32)
    norm = 0.0
    yy, xx = np.mgrid[0:res, 0:res].astype(np.float32)
    for f, amp in freqs:
        grid = rng.random((f, f), dtype=np.float32)
        gy = (yy / res) * f
        gx = (xx / res) * f
        y0 = np.floor(gy).astype(np.int32) % f
        x0 = np.floor(gx).astype(np.int32) % f
        y1 = (y0 + 1) % f
        x1 = (x0 + 1) % f
        fy = gy - np.floor(gy)
        fx = gx - np.floor(gx)
        # Smoothstep for zero grid creases
        sy = fy * fy * (3.0 - 2.0 * fy)
        sx = fx * fx * (3.0 - 2.0 * fx)
        v00 = grid[y0, x0]
        v10 = grid[y0, x1]
        v01 = grid[y1, x0]
        v11 = grid[y1, x1]
        val = (v00 * (1.0 - sx) + v10 * sx) * (1.0 - sy) + (v01 * (1.0 - sx) + v11 * sx) * sy
        acc += val * amp
        norm += amp
    if norm > 1e-6:
        acc /= norm
    return acc


def _box_blur_periodic(arr: np.ndarray, radius: int) -> np.ndarray:
    if radius <= 0:
        return arr
    k = 2 * radius + 1
    tmp = np.zeros_like(arr, dtype=np.float32)
    for dy in range(-radius, radius + 1):
        tmp += np.roll(arr, dy, axis=0)
    tmp /= float(k)
    out = np.zeros_like(arr, dtype=np.float32)
    for dx in range(-radius, radius + 1):
        out += np.roll(tmp, dx, axis=1)
    return out / float(k)


def _height_to_normal_opengl(height: np.ndarray, strength: float) -> np.ndarray:
    """Periodic Sobel heightfield -> OpenGL Tangent-Space Normal RGB in [0, 1]."""
    dx = (
        (np.roll(np.roll(height, -1, 1), -1, 0) + 2.0 * np.roll(height, -1, 1) + np.roll(np.roll(height, -1, 1), 1, 0))
        - (np.roll(np.roll(height, 1, 1), -1, 0) + 2.0 * np.roll(height, 1, 1) + np.roll(np.roll(height, 1, 1), 1, 0))
    ) * 0.25 * strength
    dy = (
        (np.roll(np.roll(height, -1, 0), -1, 1) + 2.0 * np.roll(height, -1, 0) + np.roll(np.roll(height, -1, 0), 1, 1))
        - (np.roll(np.roll(height, 1, 0), -1, 1) + 2.0 * np.roll(height, 1, 0) + np.roll(np.roll(height, 1, 0), 1, 1))
    ) * 0.25 * strength
    # Note image row 0 is bottom in Blender pixels array -> +Y is increasing row index
    nx = -dx
    ny = -dy
    nz = np.ones_like(height)
    inv_len = 1.0 / np.maximum(1e-6, np.sqrt(nx * nx + ny * ny + nz * nz))
    out = np.stack([nx * inv_len * 0.5 + 0.5, ny * inv_len * 0.5 + 0.5, nz * inv_len * 0.5 + 0.5], axis=-1)
    return np.clip(out, 0.0, 1.0)


def _save_png(arr_rgb_or_rgba: np.ndarray, out_path: str, alpha: bool = False) -> None:
    """Save raw [0..1] array verbatim to 8-bit PNG via Blender image API (exact byte fidelity)."""
    h, w, c = arr_rgb_or_rgba.shape
    abs_out = os.path.abspath(out_path)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    if c == 3:
        rgba = np.concatenate([arr_rgb_or_rgba, np.ones((h, w, 1), dtype=np.float32)], axis=-1)
    else:
        rgba = arr_rgb_or_rgba.astype(np.float32)

    img = bpy.data.images.new("_PoiV6SaveTmp", width=w, height=h, alpha=alpha, float_buffer=False)
    try:
        # Use Non-Color so Blender writes raw [0..1] byte values verbatim without double-gamma!
        img.colorspace_settings.name = "Non-Color"
        img.pixels.foreach_set(np.clip(rgba, 0.0, 1.0).astype(np.float32).ravel())
        img.filepath_raw = abs_out
        img.file_format = "PNG"
        img.save(filepath=abs_out)
    finally:
        bpy.data.images.remove(img)


# ---------------------------------------------------------------------------
# Procedural Surface Recipes (20+ authentic architectural textures)
# ---------------------------------------------------------------------------

def _synthesize_pbr(
    res: int,
    recipe: str,
    c1: Tuple[float, float, float],
    c2: Tuple[float, float, float],
    metal_base: float,
    rough_base: float,
    n_strength: float,
    seed: int,
) -> Tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Return (albedo_srgb HxWx3, normal_rgb HxWx3, mask_linear HxWx4)."""
    rng = np.random.default_rng(seed)
    c_a = np.array(c1, dtype=np.float32)[None, None, :]
    c_b = np.array(c2, dtype=np.float32)[None, None, :]

    u = np.linspace(0.0, 1.0, res, endpoint=False, dtype=np.float32)[None, :]
    v = np.linspace(0.0, 1.0, res, endpoint=False, dtype=np.float32)[:, None]
    uu = np.broadcast_to(u, (res, res))
    vv = np.broadcast_to(v, (res, res))

    f_macro = _tileable_fbm(res, rng, ((4, 0.55), (8, 0.30), (16, 0.15)))
    f_mid = _tileable_fbm(res, rng, ((16, 0.50), (32, 0.32), (64, 0.18)))
    f_fine = _tileable_fbm(res, rng, ((64, 0.55), (128, 0.30), (256, 0.15))) if res >= 1024 else f_mid
    streak = _tileable_fbm(res, rng, ((8, 0.6), (32, 0.4)))
    streak_v = np.roll(_box_blur_periodic(streak, max(2, res // 128)), 0, axis=0)
    streak_v = (streak_v + np.roll(streak_v, res // 8, axis=0) + np.roll(streak_v, res // 4, axis=0)) / 3.0

    height = np.zeros((res, res), dtype=np.float32) + f_mid * 0.25 + f_fine * 0.15
    albedo = c_a * (0.86 + 0.24 * f_macro[..., None] + 0.08 * (f_fine[..., None] - 0.5))
    metallic = np.full((res, res), metal_base, dtype=np.float32)
    rough = np.full((res, res), rough_base, dtype=np.float32) + (f_mid - 0.5) * 0.12

    if recipe == "clinker_brick":
        rows, cols = 16, 8
        ri = np.floor(vv * rows).astype(np.int32)
        rv = (vv * rows) - ri
        stagger = (ri % 2) * 0.5
        cu = (uu * cols + stagger)
        ci = np.floor(cu).astype(np.int32) % cols
        cv = cu - np.floor(cu)
        # Slight organic edge wobble + rain-streak patina for authentic Central European masonry
        wob = (f_fine - 0.5) * 0.032
        mortar_mask = ((rv + wob) < 0.09) | ((rv + wob) > 0.94) | ((cv + wob * 0.7) < 0.045) | ((cv + wob * 0.7) > 0.955)
        b_tint = rng.uniform(0.76, 1.18, (rows, cols, 1)).astype(np.float32)
        b_shift = rng.uniform(-0.045, 0.045, (rows, cols, 3)).astype(np.float32)
        brick_col = np.clip(
            c_a * b_tint[ri, ci] + b_shift[ri, ci]
            + (f_mid[..., None] - 0.5) * 0.14
            + (f_fine[..., None] - 0.5) * 0.07
            - 0.07 * streak_v[..., None],
            0.04, 0.95,
        )
        mortar_col = c_b * (0.78 + 0.26 * f_fine[..., None] - 0.08 * streak_v[..., None])
        albedo = np.where(mortar_mask[..., None], mortar_col, brick_col)
        height = np.where(mortar_mask, 0.10 + 0.10 * f_fine, 0.76 + 0.14 * f_mid + 0.10 * f_fine)
        rough = np.where(mortar_mask, 0.93, np.clip(rough_base + (f_macro - 0.5) * 0.22 + (f_fine - 0.5) * 0.08, 0.48, 0.94))

    elif recipe == "ashlar_stone":
        rows, cols = 8, 4
        ri = np.floor(vv * rows).astype(np.int32)
        rv = vv * rows - ri
        cu = uu * cols + (ri % 2) * 0.5
        ci = np.floor(cu).astype(np.int32) % cols
        cv = cu - np.floor(cu)
        edge_d = np.minimum(np.minimum(rv, 1.0 - rv), np.minimum(cv * 2.0, (1.0 - cv) * 2.0))
        joint = edge_d < 0.045
        b_tint = rng.uniform(0.84, 1.12, (rows, cols, 1)).astype(np.float32)
        stone = c_a * b_tint[ri, ci] * (0.88 + 0.20 * f_macro[..., None]) + (f_fine[..., None] - 0.5) * 0.06
        albedo = np.where(joint[..., None], c_b * 0.72, stone)
        chiseled = np.clip(edge_d * 10.0, 0.0, 1.0)
        height = np.where(joint, 0.10, 0.55 + 0.30 * chiseled + 0.15 * f_mid)
        rough = np.where(joint, 0.94, np.clip(rough_base + (f_mid - 0.5) * 0.16, 0.65, 0.95))

    elif recipe == "quarry_stone":
        rows = 12
        ri = np.floor(vv * rows).astype(np.int32)
        rv = vv * rows - ri
        col_counts = rng.integers(5, 9, size=rows)
        col_LUT = np.array([col_counts[r] for r in range(rows)], dtype=np.float32)
        cu = uu * col_LUT[ri] + (ri * 0.37)
        ci = np.floor(cu).astype(np.int32) % 12
        cv = cu - np.floor(cu)
        wob = (f_mid - 0.5) * 0.08
        joint = ((rv + wob) < 0.08) | ((rv + wob) > 0.94) | ((cv + wob) < 0.06) | ((cv + wob) > 0.94)
        tint = rng.uniform(0.72, 1.24, (rows, 12, 1)).astype(np.float32)
        albedo = np.where(joint[..., None], c_b * 0.68, c_a * tint[ri, ci] * (0.85 + 0.25 * f_macro[..., None]))
        height = np.where(joint, 0.08, 0.68 + 0.25 * f_macro + 0.12 * f_fine)
        rough = np.where(joint, 0.95, np.clip(rough_base + (f_mid - 0.5) * 0.14, 0.72, 0.96))

    elif recipe == "slate_shingles":
        rows, cols = 14, 12
        ri = np.floor(vv * rows).astype(np.int32)
        rv = vv * rows - ri
        cu = uu * cols + (ri % 2) * 0.5
        ci = np.floor(cu).astype(np.int32) % cols
        cv = cu - np.floor(cu)
        seam = (rv < 0.05) | (cv < 0.035) | (cv > 0.965)
        tint = rng.uniform(0.78, 1.22, (rows, cols, 1)).astype(np.float32)
        albedo = np.where(seam[..., None], c_b * 0.72, c_a * tint[ri, ci] * (0.88 + 0.18 * f_mid[..., None]))
        height = (1.0 - rv) * 0.55 + 0.25 * f_fine
        height = np.where(seam, 0.08, height)
        rough = np.clip(rough_base + (f_macro - 0.5) * 0.22, 0.42, 0.88)

    elif recipe == "flagstone":
        rows, cols = 6, 6
        ri = np.floor(vv * rows).astype(np.int32)
        rv = vv * rows - ri
        cu = uu * cols + (ri % 2) * 0.42
        ci = np.floor(cu).astype(np.int32) % cols
        cv = cu - np.floor(cu)
        joint = (rv < 0.04) | (rv > 0.96) | (cv < 0.04) | (cv > 0.96)
        tint = rng.uniform(0.80, 1.18, (rows, cols, 1)).astype(np.float32)
        albedo = np.where(joint[..., None], c_b * 0.65, c_a * tint[ri, ci] * (0.88 + 0.18 * f_macro[..., None]))
        height = np.where(joint, 0.12, 0.72 + 0.20 * f_mid)
        rough = np.where(joint, 0.92, np.clip(rough_base + (f_macro - 0.5) * 0.20, 0.48, 0.88))

    elif recipe == "half_timber":
        # Classic German Fachwerk beam grid over warm lime plaster
        plaster = c_a * (0.88 + 0.18 * f_macro[..., None] + 0.06 * (f_fine[..., None] - 0.5))
        pu = (uu * 2.0) % 1.0
        pv = (vv * 2.0) % 1.0
        beam = (pu < 0.11) | (pu > 0.89) | (pv < 0.10) | (pv > 0.90) | (np.abs(pv - pu) < 0.065)
        wood = c_b * (0.82 + 0.30 * _tileable_fbm(res, rng, ((8, 0.7), (32, 0.3)))[..., None])
        albedo = np.where(beam[..., None], wood, plaster)
        height = np.where(beam, 0.84 + 0.12 * f_fine, 0.28 + 0.10 * f_mid)
        rough = np.where(beam, 0.74, 0.90)

    elif recipe == "sandwich_panel":
        panel_v = (vv * 4.0) % 1.0
        panel_u = (uu * 2.0) % 1.0
        groove = (panel_v < 0.03) | (panel_v > 0.97) | (panel_u < 0.015) | (panel_u > 0.985)
        rib = np.sin(uu * 2.0 * math.pi * 24.0) * 0.5 + 0.5
        albedo = c_a * (0.94 + 0.08 * rib[..., None] - 0.10 * (1.0 - f_macro[..., None]))
        albedo = np.where(groove[..., None], c_b * 0.55, albedo)
        height = np.where(groove, 0.12, 0.62 + 0.14 * rib + 0.06 * f_fine)
        rough = np.where(groove, 0.68, np.clip(rough_base + (f_mid - 0.5) * 0.10, 0.24, 0.56))

    elif recipe == "trapezoid_metal":
        wave = np.abs(((uu * 14.0) % 1.0) * 2.0 - 1.0)
        trap = np.clip((wave - 0.35) / 0.30, 0.0, 1.0)
        seam = ((vv * 2.0) % 1.0) < 0.018
        albedo = c_a * (0.86 + 0.20 * trap[..., None] - 0.08 * streak_v[..., None])
        albedo = np.where(seam[..., None], c_b * 0.60, albedo)
        height = np.where(seam, 0.18, 0.25 + 0.65 * trap + 0.05 * f_fine)
        rough = np.clip(rough_base + (1.0 - trap) * 0.12 + (f_mid - 0.5) * 0.10, 0.24, 0.72)

    elif recipe == "standing_seam":
        su = (uu * 8.0) % 1.0
        seam = (su < 0.055) | (su > 0.945)
        albedo = c_a * (0.90 + 0.14 * f_macro[..., None] - 0.08 * streak_v[..., None])
        albedo = np.where(seam[..., None], c_b * 0.80, albedo)
        height = np.where(seam, 0.92, 0.28 + 0.06 * f_mid)
        rough = np.where(seam, 0.52, np.clip(rough_base + (f_macro - 0.5) * 0.14, 0.30, 0.66))

    elif recipe == "panel_grid":
        gu = (uu * 4.0) % 1.0
        gv = (vv * 4.0) % 1.0
        joint = (gu < 0.025) | (gu > 0.975) | (gv < 0.025) | (gv > 0.975)
        albedo = c_a * (0.92 + 0.10 * f_macro[..., None] - 0.06 * streak_v[..., None])
        albedo = np.where(joint[..., None], c_b * 0.45, albedo)
        height = np.where(joint, 0.12, 0.74 + 0.04 * f_fine)
        rough = np.where(joint, 0.72, np.clip(rough_base + (f_mid - 0.5) * 0.08, 0.18, 0.50))

    elif recipe == "board_concrete":
        bv = (vv * 10.0) % 1.0
        plank_seam = (bv < 0.03) | (bv > 0.97)
        p_id = np.floor(vv * 10.0).astype(np.int32)
        p_tint = rng.uniform(0.88, 1.12, (10, 1, 1)).astype(np.float32)
        # Tie-rod cone holes (Schalungslöcher)
        hx = ((uu * 4.0) % 1.0) - 0.5
        hy = ((vv * 2.0) % 1.0) - 0.5
        hole = (hx * hx + hy * hy) < 0.0028
        grain = _tileable_fbm(res, rng, ((8, 0.5), (64, 0.5)))
        albedo = c_a * p_tint[p_id, 0] * (0.86 + 0.18 * grain[..., None] - 0.10 * streak_v[..., None])
        albedo = np.where(plank_seam[..., None], c_b * 0.78, albedo)
        albedo = np.where(hole[..., None], c_b * 0.42, albedo)
        height = np.where(hole, 0.02, np.where(plank_seam, 0.28, 0.60 + 0.16 * grain))
        rough = np.clip(rough_base + (f_mid - 0.5) * 0.14, 0.68, 0.95)

    elif recipe == "wash_concrete":
        # Waschbeton exposed aggregate pebbles
        peb = _tileable_fbm(res, rng, ((32, 0.35), (64, 0.35), (128, 0.30)))
        joint = ((uu * 2.0) % 1.0 < 0.02) | ((vv * 2.0) % 1.0 < 0.02)
        albedo = c_a * (0.76 + 0.42 * peb[..., None])
        albedo = np.where(joint[..., None], c_b * 0.58, albedo)
        height = np.where(joint, 0.10, 0.35 + 0.58 * peb)
        rough = np.clip(rough_base + (1.0 - peb) * 0.10, 0.72, 0.96)

    elif recipe == "concrete_raw":
        albedo = c_a * (0.82 + 0.24 * f_macro[..., None] + 0.12 * (f_fine[..., None] - 0.5) - 0.08 * streak_v[..., None])
        height = 0.48 + 0.26 * f_mid + 0.22 * f_fine
        rough = np.clip(rough_base + (f_macro - 0.5) * 0.16, 0.64, 0.95)

    elif recipe == "stucco_plaster":
        albedo = c_a * (0.90 + 0.14 * f_macro[..., None] + 0.06 * (f_fine[..., None] - 0.5) - 0.06 * streak_v[..., None])
        height = 0.50 + 0.18 * f_mid + 0.28 * f_fine
        rough = np.clip(rough_base + (f_fine - 0.5) * 0.10, 0.76, 0.96)

    elif recipe == "ceramic_tiles":
        tu = (uu * 8.0) % 1.0
        tv = (vv * 8.0) % 1.0
        grout = (tu < 0.04) | (tu > 0.96) | (tv < 0.04) | (tv > 0.96)
        ri = np.floor(vv * 8.0).astype(np.int32)
        ci = np.floor(uu * 8.0).astype(np.int32)
        tint = rng.uniform(0.93, 1.06, (8, 8, 1)).astype(np.float32)
        albedo = np.where(grout[..., None], c_b * 0.85, c_a * tint[ri, ci] * (0.96 + 0.06 * f_macro[..., None]))
        height = np.where(grout, 0.18, 0.80 + 0.05 * f_fine)
        rough = np.where(grout, 0.88, np.clip(rough_base + (f_macro - 0.5) * 0.08, 0.14, 0.42))

    elif recipe == "acoustic_ceiling":
        gu = (uu * 4.0) % 1.0
        gv = (vv * 4.0) % 1.0
        grid = (gu < 0.03) | (gu > 0.97) | (gv < 0.03) | (gv > 0.97)
        pu = ((uu * 48.0) % 1.0) - 0.5
        pv = ((vv * 48.0) % 1.0) - 0.5
        pin = (pu * pu + pv * pv) < 0.06
        albedo = np.where(grid[..., None], c_b * 0.76, np.where(pin[..., None], c_b * 0.78, c_a * (0.95 + 0.06 * f_macro[..., None])))
        height = np.where(grid, 0.18, np.where(pin, 0.34, 0.72))
        rough = np.where(grid, 0.45, 0.88)

    elif recipe == "terrazzo":
        fleck1 = _tileable_fbm(res, rng, ((64, 0.5), (128, 0.5))) > 0.68
        fleck2 = _tileable_fbm(res, rng, ((48, 0.5), (96, 0.5))) > 0.72
        albedo = c_a * (0.90 + 0.14 * f_macro[..., None])
        albedo = np.where(fleck1[..., None], c_b * 0.88, albedo)
        albedo = np.where(fleck2[..., None], c_a * 1.18 + 0.05, albedo)
        height = 0.52 + 0.06 * f_fine + 0.05 * fleck1.astype(np.float32)
        rough = np.clip(rough_base + (f_mid - 0.5) * 0.10, 0.20, 0.52)

    elif recipe == "epoxy_floor":
        joint = ((uu * 2.0) % 1.0 < 0.008) | ((vv * 2.0) % 1.0 < 0.008)
        albedo = c_a * (0.86 + 0.24 * f_macro[..., None])
        albedo = np.where(joint[..., None], c_b * 0.65, albedo)
        height = np.where(joint, 0.30, 0.55 + 0.08 * f_fine)
        rough = np.clip(rough_base + (f_macro - 0.5) * 0.20, 0.22, 0.62)

    elif recipe == "wood_parquet":
        rows, cols = 16, 4
        ri = np.floor(vv * rows).astype(np.int32)
        rv = vv * rows - ri
        cu = uu * cols + (ri % 2) * 0.5
        ci = np.floor(cu).astype(np.int32) % cols
        cv = cu - np.floor(cu)
        seam = (rv < 0.04) | (rv > 0.96) | (cv < 0.015) | (cv > 0.985)
        grain = _tileable_fbm(res, rng, ((8, 0.5), (64, 0.5)))
        wood_lines = np.sin((rv * 18.0 + grain * 2.8) * math.pi) * 0.5 + 0.5
        tint = rng.uniform(0.84, 1.16, (rows, cols, 1)).astype(np.float32)
        col = (c_a * (0.76 + 0.24 * wood_lines[..., None]) + c_b * 0.18 * (1.0 - wood_lines[..., None])) * tint[ri, ci]
        albedo = np.where(seam[..., None], c_b * 0.45, col)
        height = np.where(seam, 0.16, 0.68 + 0.12 * wood_lines)
        rough = np.where(seam, 0.85, np.clip(rough_base + (1.0 - wood_lines) * 0.12, 0.28, 0.62))

    elif recipe == "wood_plank":
        rows = 8
        ri = np.floor(vv * rows).astype(np.int32)
        rv = vv * rows - ri
        seam = (rv < 0.045) | (rv > 0.955)
        grain = _tileable_fbm(res, rng, ((4, 0.4), (32, 0.6)))
        wood_lines = np.sin((rv * 22.0 + grain * 3.5) * math.pi) * 0.5 + 0.5
        tint = rng.uniform(0.80, 1.18, (rows, 1, 1)).astype(np.float32)
        albedo = np.where(seam[..., None], c_b * 0.42, c_a * tint[ri, 0] * (0.76 + 0.28 * wood_lines[..., None]))
        height = np.where(seam, 0.12, 0.66 + 0.16 * wood_lines)
        rough = np.clip(rough_base + (f_mid - 0.5) * 0.16, 0.48, 0.90)

    elif recipe == "slat_wood":
        su = (uu * 20.0) % 1.0
        gap = (su < 0.22)
        albedo = np.where(gap[..., None], c_b * 0.36, c_a * (0.86 + 0.22 * f_mid[..., None]))
        height = np.where(gap, 0.08, 0.82 + 0.06 * f_fine)
        rough = np.where(gap, 0.90, np.clip(rough_base + (f_mid - 0.5) * 0.12, 0.45, 0.78))

    elif recipe == "steel_grating":
        gu = (uu * 24.0) % 1.0
        gv = (vv * 12.0) % 1.0
        bar = (gu < 0.22) | (gv < 0.18)
        albedo = np.where(bar[..., None], c_a * (0.88 + 0.18 * f_mid[..., None]), c_b * 0.35)
        height = np.where(bar, 0.86 + 0.06 * f_fine, 0.05)
        metallic = np.where(bar, metal_base, 0.15)
        rough = np.where(bar, np.clip(rough_base + (f_mid - 0.5) * 0.14, 0.28, 0.62), 0.92)

    elif recipe == "woven_canvas":
        warp = np.sin(uu * 2.0 * math.pi * 64.0) * 0.5 + 0.5
        weft = np.sin(vv * 2.0 * math.pi * 64.0) * 0.5 + 0.5
        weave = (warp + weft) * 0.5
        albedo = c_a * (0.86 + 0.16 * weave[..., None]) * (0.90 + 0.14 * f_macro[..., None])
        height = 0.40 + 0.38 * weave + 0.12 * f_mid
        rough = np.clip(rough_base + (f_mid - 0.5) * 0.08, 0.80, 0.96)

    elif recipe == "bitumen_roof":
        albedo = c_a * (0.80 + 0.26 * f_fine[..., None]) + c_b * 0.22 * (f_macro[..., None] - 0.4)
        seam = ((vv * 4.0) % 1.0) < 0.025
        albedo = np.where(seam[..., None], c_a * 0.62, albedo)
        height = np.where(seam, 0.76, 0.40 + 0.42 * f_fine)
        rough = np.clip(rough_base + (f_fine - 0.5) * 0.14, 0.64, 0.94)

    elif recipe == "rusted_metal":
        rust_mask = np.clip((f_macro - 0.44) * 3.0, 0.0, 1.0)
        albedo = c_a * (1.0 - rust_mask[..., None]) + c_b * rust_mask[..., None]
        albedo *= (0.88 + 0.18 * f_fine[..., None])
        height = 0.65 - 0.30 * rust_mask + 0.12 * f_fine
        metallic = np.clip(metal_base * (1.0 - rust_mask * 0.78), 0.08, 0.95)
        rough = np.clip(rough_base + rust_mask * 0.34, 0.30, 0.94)

    elif recipe == "copper_patina":
        patina = np.clip((f_macro - 0.32) * 2.2, 0.0, 1.0)
        su = (uu * 6.0) % 1.0
        seam = (su < 0.04) | (su > 0.96)
        albedo = c_a * patina[..., None] + c_b * (1.0 - patina[..., None])
        albedo = np.where(seam[..., None], albedo * 0.72, albedo)
        height = np.where(seam, 0.88, 0.36 + 0.14 * f_mid)
        metallic = np.clip(metal_base * (1.0 - patina * 0.42), 0.25, 0.90)
        rough = np.clip(rough_base + patina * 0.22, 0.32, 0.82)

    elif recipe == "hazard_stripe":
        diag = ((uu + vv) * 8.0) % 1.0
        stripe = diag < 0.5
        albedo = np.where(stripe[..., None], c_a, c_b)
        wear = np.clip((f_mid - 0.68) * 3.0, 0.0, 0.55)
        albedo = albedo * (1.0 - wear[..., None]) + 0.38 * wear[..., None]
        height = 0.55 + 0.10 * f_fine - 0.08 * wear
        rough = np.clip(rough_base + wear * 0.30, 0.36, 0.85)

    albedo = np.clip(albedo, 0.02, 0.98)
    normal = _height_to_normal_opengl(height, n_strength)

    # MaskMap linear RGBA: R=Metallic, G=AO, B=Curvature, A=Smoothness
    blurred_h = _box_blur_periodic(height, max(2, res // 128))
    ao = np.clip(0.84 + (height - blurred_h) * 0.55 - (1.0 - height) * 0.18, 0.35, 1.0)
    curv = np.clip(0.5 + (height - blurred_h) * 1.4, 0.0, 1.0)
    smooth = np.clip(1.0 - rough, 0.04, 0.96)
    mask = np.stack([np.clip(metallic, 0.0, 1.0), ao, curv, smooth], axis=-1).astype(np.float32)

    return albedo.astype(np.float32), normal.astype(np.float32), mask


# ---------------------------------------------------------------------------
# Crisp 5x7 Pure-NumPy Signage Atlas Generator (1024x512, 8 slots 2x4)
# ---------------------------------------------------------------------------

_FONT_5X7: Dict[str, List[str]] = {
    "A": ["01110", "10001", "10001", "11111", "10001", "10001", "10001"],
    "B": ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
    "C": ["01111", "10000", "10000", "10000", "10000", "10000", "01111"],
    "D": ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
    "E": ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
    "F": ["11111", "10000", "10000", "11110", "10000", "10000", "10000"],
    "G": ["01111", "10000", "10000", "10111", "10001", "10001", "01110"],
    "H": ["10001", "10001", "10001", "11111", "10001", "10001", "10001"],
    "I": ["01110", "00100", "00100", "00100", "00100", "00100", "01110"],
    "J": ["00111", "00010", "00010", "00010", "10010", "10010", "01100"],
    "K": ["10001", "10010", "10100", "11000", "10100", "10010", "10001"],
    "L": ["10000", "10000", "10000", "10000", "10000", "10000", "11111"],
    "M": ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],
    "N": ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
    "O": ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
    "P": ["11110", "10001", "10001", "11110", "10000", "10000", "10000"],
    "Q": ["01110", "10001", "10001", "10001", "10101", "10010", "01101"],
    "R": ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
    "S": ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
    "T": ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
    "U": ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
    "V": ["10001", "10001", "10001", "10001", "10001", "01010", "00100"],
    "W": ["10001", "10001", "10001", "10101", "10101", "11011", "10001"],
    "X": ["10001", "10001", "01010", "00100", "01010", "10001", "10001"],
    "Y": ["10001", "10001", "01010", "00100", "00100", "00100", "00100"],
    "Z": ["11111", "00001", "00010", "00100", "01000", "10000", "11111"],
    "0": ["01110", "10011", "10101", "10101", "11001", "10001", "01110"],
    "1": ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
    "2": ["01110", "10001", "00001", "00110", "01000", "10000", "11111"],
    "3": ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
    "4": ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
    "5": ["11111", "10000", "11110", "00001", "00001", "10001", "01110"],
    "6": ["01110", "10000", "11110", "10001", "10001", "10001", "01110"],
    "7": ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
    "8": ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
    "9": ["01110", "10001", "10001", "01111", "00001", "00010", "01100"],
    "-": ["00000", "00000", "00000", "11111", "00000", "00000", "00000"],
    ".": ["00000", "00000", "00000", "00000", "00000", "01100", "01100"],
    "&": ["01100", "10010", "01100", "10101", "10010", "10010", "01101"],
    "/": ["00001", "00010", "00010", "00100", "01000", "01000", "10000"],
    " ": ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
}


def _draw_text(canvas: np.ndarray, text: str, cx: int, cy_top: int, scale: int, color: Tuple[float, float, float]) -> None:
    """Draw centered 5x7 text in top-down image coordinates onto HxWx3 canvas."""
    h, w, _ = canvas.shape
    t = text.upper()
    char_w = 6 * scale
    total_w = len(t) * char_w - scale
    x_start = cx - total_w // 2
    col_arr = np.array(color, dtype=np.float32)
    for idx, ch in enumerate(t):
        glyph = _FONT_5X7.get(ch, _FONT_5X7[" "])
        gx0 = x_start + idx * char_w
        for ry, row_str in enumerate(glyph):
            y0 = cy_top + ry * scale
            y1 = y0 + scale
            if y1 <= 0 or y0 >= h:
                continue
            for rx, bit in enumerate(row_str):
                if bit != "1":
                    continue
                x0 = gx0 + rx * scale
                x1 = x0 + scale
                if x1 <= 0 or x0 >= w:
                    continue
                canvas[max(0, y0):min(h, y1), max(0, x0):min(w, x1)] = col_arr


def _generate_signs_atlas(sector: str) -> np.ndarray:
    """Generate 1024x512 (8 slots, 2x4) German enamel/metal signage atlas (Blender bottom-up array)."""
    w, h = 1024, 512
    cw, ch = w // 2, h // 4
    # Build in top-down coordinates first, then flip vertically for Blender pixel convention (row 0 = bottom)
    img = np.zeros((h, w, 3), dtype=np.float32)
    rng = np.random.default_rng(_seed_int(sector, "SIGNS"))
    signs = SECTOR_SIGNS[sector]

    for slot_idx, (title, subtitle, bg, fg, accent) in enumerate(signs):
        col = slot_idx % 2
        row = slot_idx // 2
        x0, y0 = col * cw, row * ch
        tile = np.zeros((ch, cw, 3), dtype=np.float32)
        tile[:, :] = np.array(bg, dtype=np.float32)
        # Outer weathered enamel border & accent strip
        tile[:6, :] = accent
        tile[-6:, :] = accent
        tile[:, :6] = accent
        tile[:, -6:] = accent
        tile[6:10, 6:-6] = fg
        tile[-10:-6, 6:-6] = fg
        tile[6:-6, 6:10] = fg
        tile[6:-6, -10:-6] = fg
        tile[12:22, 14:-14] = accent

        # Crisp title & subtitle centered in slot
        t_scale = 5 if len(title) <= 13 else 4
        _draw_text(tile, title, cw // 2, 34, t_scale, fg)
        s_scale = 2 if len(subtitle) <= 22 else 2
        _draw_text(tile, subtitle, cw // 2, 86, s_scale, fg)

        # Rivets in all 4 corners
        for ry in (18, ch - 18):
            for rx in (18, cw - 18):
                tile[ry - 3:ry + 4, rx - 3:rx + 4] = (0.30, 0.30, 0.30)
                tile[ry - 2:ry + 1, rx - 2:rx + 1] = (0.72, 0.72, 0.72)

        # Subtle grain & top-down grime
        noise = rng.normal(0.0, 0.015, (ch, cw, 1)).astype(np.float32)
        vy = np.linspace(0.0, 1.0, ch, dtype=np.float32)[:, None, None]
        grime = (1.0 - 0.10 * (1.0 - vy))
        tile = np.clip(tile * grime + noise, 0.02, 0.98)
        img[y0:y0 + ch, x0:x0 + cw] = tile

    # Flip vertically so row 0 = bottom (v=0) and slot 0 sits at top-left (v=0.75..1.0)
    return np.flipud(img).astype(np.float32)


# ---------------------------------------------------------------------------
# Sector Baking Entry Points
# ---------------------------------------------------------------------------

def bake_sector(sector_code: str) -> None:
    sec = sector_code.upper()
    if sec not in SECTOR_SPECS:
        raise ValueError(f"Unknown sector code '{sec}'. Expected one of {sorted(SECTOR_SPECS.keys())}")
    out_dir = os.path.join(TEX_ROOT, sec)
    os.makedirs(out_dir, exist_ok=True)

    specs = SECTOR_SPECS[sec]
    print(f"[poi_v6_baker] Baking {len(specs)} seamless PBR sets + Signs atlas for {sec} -> {out_dir}")
    for name, res, recipe, c1, c2, metal, rough, nstr in specs:
        seed = _seed_int(sec, name, recipe)
        albedo, normal, mask = _synthesize_pbr(res, recipe, c1, c2, metal, rough, nstr, seed)
        base = os.path.join(out_dir, f"T_POI_{sec}_{name}")
        _save_png(albedo, f"{base}_Albedo.png", alpha=False)
        _save_png(normal, f"{base}_Normal.png", alpha=False)
        _save_png(mask, f"{base}_MaskMap.png", alpha=True)
        print(f"  OK {name} ({res}x{res}, {recipe})")

    signs = _generate_signs_atlas(sec)
    _save_png(signs, os.path.join(out_dir, f"T_POI_{sec}_Signs_Albedo.png"), alpha=False)
    print(f"  OK Signs_Albedo (1024x512, 8 slots)")


# ---------------------------------------------------------------------------
# Read-Only Cycles Look-Dev Contact Sheet Renderer (Zero Exports!)
# ---------------------------------------------------------------------------

def render_lookdev_sheet(models_dir: str, out_png: str) -> None:
    """Import up to 10 POI_V6_* assets from `models_dir` and render a 5x2 AgX Cycles contact sheet."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = False
    scene.view_settings.view_transform = "AgX"
    scene.render.resolution_x = 1920
    scene.render.resolution_y = 900
    scene.render.resolution_percentage = 100

    # Overcast late-autumn ambient dome
    world = bpy.data.worlds.new("LookdevWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.58, 0.62, 0.66, 1.0)
        bg.inputs["Strength"].default_value = 1.65

    sun_data = bpy.data.lights.new("OvercastSun", type="SUN")
    sun_data.energy = 2.4
    sun_data.angle = math.radians(16.0)
    sun = bpy.data.objects.new("OvercastSun", sun_data)
    scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(52.0), math.radians(-18.0), math.radians(38.0))

    ext = "." + "fbx"
    entries = sorted(
        f for f in os.listdir(models_dir)
        if f.startswith("POI_V6_") and not f.startswith("POI_V6_Prop_") and f.lower().endswith(ext)
    )[:10]

    cols, rows = 5, 2
    cell_gap = 28.0
    placed_labels: List[str] = []
    for idx, fname in enumerate(entries):
        col = idx % cols
        row = idx // cols
        px = (col - 2.0) * cell_gap
        py = (0.5 - row) * cell_gap
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=os.path.join(models_dir, fname))
        new_objs = [o for o in bpy.data.objects if o not in before]
        if not new_objs:
            continue
        # Center group on cell
        min_v = Vector((1e9, 1e9, 1e9))
        max_v = Vector((-1e9, -1e9, -1e9))
        for o in new_objs:
            if o.type == "MESH":
                for c in o.bound_box:
                    wc = o.matrix_world @ Vector(c)
                    min_v.x = min(min_v.x, wc.x)
                    min_v.y = min(min_v.y, wc.y)
                    min_v.z = min(min_v.z, wc.z)
                    max_v.x = max(max_v.x, wc.x)
                    max_v.y = max(max_v.y, wc.y)
                    max_v.z = max(max_v.z, wc.z)
        cx_o = 0.5 * (min_v.x + max_v.x)
        cy_o = 0.5 * (min_v.y + max_v.y)
        for o in new_objs:
            if o.parent is None:
                o.location.x += px - cx_o
                o.location.y += py - cy_o
                o.location.z -= min_v.z
        placed_labels.append(os.path.splitext(fname)[0].replace("POI_V6_", ""))

    # Contact-shadow ground plane
    bpy.ops.mesh.primitive_plane_add(size=240.0, location=(0.0, 0.0, -0.02))
    ground = bpy.context.active_object
    gm = bpy.data.materials.new("GroundPlane")
    gm.use_nodes = True
    bsdf = gm.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.34, 0.35, 0.34, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.90
    ground.data.materials.append(gm)

    cam_data = bpy.data.cameras.new("LookdevCam")
    cam_data.lens = 38.0
    cam = bpy.data.objects.new("LookdevCam", cam_data)
    scene.collection.objects.link(cam)
    cam.location = (0.0, -112.0, 68.0)
    direction = Vector((0.0, 0.0, 3.0)) - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam

    abs_out = os.path.abspath(out_png)
    os.makedirs(os.path.dirname(abs_out), exist_ok=True)
    scene.render.filepath = abs_out
    scene.render.image_settings.file_format = "PNG"
    bpy.ops.render.render(write_still=True)

    # Stamp crisp slot labels onto rendered contact sheet via NumPy
    if placed_labels and os.path.isfile(abs_out):
        loaded = bpy.data.images.load(abs_out, check_existing=False)
        try:
            w, h = loaded.size[0], loaded.size[1]
            buf = np.empty(w * h * 4, dtype=np.float32)
            loaded.pixels.foreach_get(buf)
            arr = np.flipud(buf.reshape((h, w, 4))[:, :, :3].copy())
            cw = w // cols
            rh = h // rows
            for i, lbl in enumerate(placed_labels):
                c_i = i % cols
                r_i = i // cols
                _draw_text(arr, lbl[:18], c_i * cw + cw // 2, r_i * rh + rh - 26, 2, (0.95, 0.95, 0.92))
            _save_png(np.flipud(arr), abs_out, alpha=False)
        finally:
            bpy.data.images.remove(loaded)
    print(f"[poi_v6_baker] Lookdev sheet saved -> {abs_out} ({len(placed_labels)} models)")


# ---------------------------------------------------------------------------
# CLI Entry
# ---------------------------------------------------------------------------

def _parse_cli_args() -> argparse.Namespace:
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = []
    parser = argparse.ArgumentParser(description="ZSE POI V6 seamless PBR texture & lookdev baker.")
    parser.add_argument("--sector", type=str, default=None, help="Bake a single sector (S01..S06)")
    parser.add_argument("--all", action="store_true", help="Bake all 6 sectors (S01..S06)")
    parser.add_argument("--render-lookdev", nargs=2, metavar=("MODELS_DIR", "OUT_PNG"), default=None)
    return parser.parse_args(argv)


def main() -> None:
    args = _parse_cli_args()
    if args.render_lookdev:
        render_lookdev_sheet(args.render_lookdev[0], args.render_lookdev[1])
    elif args.all:
        for sec in ("S01", "S02", "S03", "S04", "S05", "S06"):
            bake_sector(sec)
    elif args.sector:
        bake_sector(args.sector)
    else:
        print("[poi_v6_baker] Specify --sector S01..S06, --all, or --render-lookdev <dir> <out_png>.")


if __name__ == "__main__":
    main()
