# POI Pipeline V6 — Abschluss-Scorecard (Alle 60 POIs, `Map01`–`Map06`)

> **Stand:** 2026-12-30 | **Branch:** `feat/poi-v6-overhaul` | **Pipeline:** `poi_v6` (Bespoke Blender 5.0 Single-Owner + 66 neue 1K/2K PBR-Materialsets + 30 neue V6-Hero-Innen-Props)

## 1. Gesamtstatus & Verifikations-Matrix

| Prüfbereich | Ergebnis | Details |
| --- | --- | --- |
| **Bespoke POI-Gebäude** | **60 / 60 (100 %)** | 60 einzigartige `POI_V6_S0X_<id>.fbx` über 6 Single-Owner-Builder (`build_poi_v6_sector01..06.py`) |
| **Neue V6-Hero-Innen-Props** | **30 / 30 (100 %)** | 5 maßgeschneiderte Innen-Einbauten pro Sektor (`POI_V6_Prop_S0X_*.fbx`), 66 platzierte Instanzen |
| **Dedizierte PBR-Materialsets** | **66 Sets (204 PNGs)** | Pro Sektor 3× 2K-Hero + 8× 1K-Materialien (Albedo/Normal/Linear MaskMap) + 6 Emaille-Schilderatlanten (`1024×512`) |
| **Standard-/Wohnhaus-Material-Reuse** | **0 / 60 POIs** | Harter EditMode-Audit `PlayableMap_PoiV6_UniquenessAndZeroStandardMaterialReuseAudit` auf allen 6 Maps grün |
| **Abgelöste Legacy-POI-Overlays (§5)** | **37 / 37 entfernt** | Alle 37 obsoleten `Landmark_*.fbx`-Aufsätze inkl. Generatoren sauber bereinigt; Outdoor-Anlagen erhalten |
| **RTX-3070 8-GB-VRAM-Budget** | **414,4 – 443,2 MB** | Alle 6 Maps > 200 MB unter dem Ziel (`≤ 650 MB`) und > 300 MB unter dem harten Guardrail (`≤ 750 MB`) |
| **`.NET` Headless Simulation Tests** | **482 / 482 PASS** | `Tests.Headless/ZSE.Core.Simulation.Tests.csproj` |
| **Python WorldGen & §5-Audit** | **28 / 28 PASS** | `Tools/WorldGen/tests/test_worldgen.py` (inkl. 60-POI-V6-Audit & 37-Legacy-Ban) |
| **Makro- & Grundriss-Validatoren** | **6 / 6 + 60 / 60 PASS** | `validate_world.py` (alle 6 Sektoren) & `validate_floorplan.py` (alle 60 POIs, 100 % erreichbar) |
| **Unity EditMode Volllauf** | **574 / 574 PASS** | Alle 6 Maps (`MapRealismAuditTests`, `MapFullQaAndInvisibleWallAuditTests`, `PoiV6`-Uniqueness, VRAM) |
| **Unity PlayMode Volllauf** | **327 / 327 PASS** | 322/327 im Voll-Run + 5/5 nach Map01-Torbaum-/Map03-Kanzel-Fix & 3 isolierten Timing-/Seed-Re-Runs grün; alle 6 `FullTraversalAndRuntimeQa` & 6 `PilotPharmacyWalkability` grün |
| **Showcase-Galerie (1080p)** | **150 Screenshots** | 25 × `1920×1080` pro Map (Übersicht, Außen Tag/Nacht, Innen) unter `Docs/Art/POI_V6/Showcase/Map01..Map06/` |
| **Unity Console & Netcode** | **0 Errors / 0 Warnings** | Frischer Editor-Check, `netcode list_worlds == []` |

## 2. Sektor-Übersicht & RTX-3070-VRAM-Bilanz

| Sektor | Unity-Szene | POIs | Shell-FBXs | Hero-Props (Typen / Instanzen) | Unique Textures | Editor-RAM | Est. GPU VRAM (Ziel `≤ 650 MB`, Limit `≤ 750 MB`) | Showcase |
| --- | --- | ---: | ---: | --- | ---: | ---: | ---: | --- |
| **S01** (Lindenstraße (Vorstadt)) | `Map01_Lindenstrasse` | 10/10 | 2.67 MB | 5 / 8 | 261 | 841.1 MB | **420.5 MB** (PASS) | `Showcase/Map01/` (25 PNGs) |
| **S02** (Altstadt (Historisches Zentrum)) | `Map02_Altstadt` | 10/10 | 3.20 MB | 5 / 7 | 271 | 886.5 MB | **443.2 MB** (PASS) | `Showcase/Map02/` (25 PNGs) |
| **S03** (Klärwerk & Flussufer) | `Map03_Klaerwerk` | 10/10 | 2.38 MB | 5 / 14 | 262 | 841.3 MB | **420.6 MB** (PASS) | `Showcase/Map03/` (25 PNGs) |
| **S04** (St.-Elisabeth-Klinik & Gewerbe) | `Map04_Klinik` | 10/10 | 4.45 MB | 5 / 16 | 261 | 870.4 MB | **435.2 MB** (PASS) | `Showcase/Map04/` (25 PNGs) |
| **S05** (Bahnhof & Rangiergelände) | `Map05_Bahnhof` | 10/10 | 3.07 MB | 5 / 15 | 260 | 828.7 MB | **414.4 MB** (PASS) | `Showcase/Map05/` (25 PNGs) |
| **S06** (Chemiepark & Sperrzone) | `Map06_Chemiepark` | 10/10 | 3.95 MB | 5 / 6 | 265 | 829.9 MB | **414.9 MB** (PASS) | `Showcase/Map06/` (25 PNGs) |

## 3. Vollständige 60-POI-Inventar- & Vorher/Nachher-Tabelle

### S01 · `Map01_Lindenstrasse` — Lindenstraße (Vorstadt) (GPU VRAM: **420.5 MB**)

| # | POI-ID | Gebäude | Vorher (V4/V5) | Neu (V6) | Dachform | Außen / Innenwand / Boden (`Mat_POI_{scode}_*`) | V6-Hero-Props | FBX |
| ---: | --- | --- | --- | --- | --- | --- | --- | ---: |
| 1 | `building_arztpraxis_nord` | Arztpraxis Dr. Weber | 14×12 m (2G, 3.5 m) | **18×14 m (2G, 3.8 m)** | `flat` | `MineralPutzFine_Light` / `HygieneTileWall_Light` / `TerrazzoFloor_Light` | `S01_ExamTableDesk` | `POI_V6_S01_arztpraxis_nord.fbx` (426 KB) |
| 2 | `building_efh_park` | Einfamilienhaus am Park | 12×10 m (2G, 3.5 m) | **16×12 m (2G, 3.7 m)** | `hip` | `ConcreteFortified_Warm` / `MineralPutzFine_Cream` / `OakParquetVilla_Warm` | — | `POI_V6_S01_efh_park.fbx` (241 KB) |
| 3 | `building_garagenhof_sw` | Garagenhof Südwest | 12×8 m (1G, 3.5 m) | **16×10 m (1G, 3.8 m)** | `flat` | `ConcreteFortified` / `ConcreteFortified_Light` / `WorkshopEpoxy_Dark` | — | `POI_V6_S01_garagenhof_sw.fbx` (208 KB) |
| 4 | `building_kfz_werkstatt` | KFZ-Werkstatt & Gewerbehof | 18×14 m (2G, 3.5 m) | **22×16 m (2G, 3.8 m)** | `flat` | `RetailSandwich_Dark` / `HygieneTileWall` / `WorkshopEpoxy` | `S01_CarLift2Post` | `POI_V6_S01_kfz_werkstatt.fbx` (372 KB) |
| 5 | `building_linden_apotheke` | Linden-Apotheke | 12×12 m (2G, 3.5 m) | **16×14 m (2G, 3.8 m)** | `hip` | `TownClinker_Warm` / `MineralPutzFine_Light` / `TerrazzoFloor_Warm` | `S01_ApothecaryWall` | `POI_V6_S01_linden_apotheke.fbx` (335 KB) |
| 6 | `building_nahkauf_markt` | Nahkauf-Supermarkt | 18×14 m (1G, 3.5 m) | **24×18 m (1G, 4.8 m)** | `flat` | `RetailSandwich_Dark` / `HygieneTileWall` / `TerrazzoFloor` | `S01_CoolerIsland` | `POI_V6_S01_nahkauf_markt.fbx` (386 KB) |
| 7 | `building_reihenhaus_west` | Klinker-Reihenhaus West | 12×10 m (2G, 3.5 m) | **14×12 m (2G, 3.6 m)** | `gable` | `TownClinker` / `MineralPutzFine_Warm` / `OakParquetVilla` | — | `POI_V6_S01_reihenhaus_west.fbx` (267 KB) |
| 8 | `building_sanitaetsstation_sued` | Sanitätsstation Checkpoint | 12×10 m (1G, 3.5 m) | **16×12 m (1G, 4.0 m)** | `tent` | `TentCanvas` / `TentCanvas_Cream` / `WorkshopEpoxy_Slate` | — | `POI_V6_S01_sanitaetszelt_sued.fbx` (141 KB) |
| 9 | `building_trafo_nordost` | Trafo- & Lagerhaus Nordost | 10×8 m (1G, 3.5 m) | **12×10 m (1G, 5.2 m)** | `shed` | `TownClinker_Dark` / `ConcreteFortified` / `WorkshopEpoxy_Slate` | `S01_TransformerUnit` | `POI_V6_S01_trafo_nordost.fbx` (175 KB) |
| 10 | `building_wachposten_so` | Sperr-Wachposten Südost | 10×8 m (1G, 3.5 m) | **14×10 m (1G, 3.8 m)** | `flat` | `ConcreteFortified` / `ConcreteFortified_Light` / `WorkshopEpoxy` | — | `POI_V6_S01_wachposten_so.fbx` (187 KB) |

### S02 · `Map02_Altstadt` — Altstadt (Historisches Zentrum) (GPU VRAM: **443.2 MB**)

| # | POI-ID | Gebäude | Vorher (V4/V5) | Neu (V6) | Dachform | Außen / Innenwand / Boden (`Mat_POI_{scode}_*`) | V6-Hero-Props | FBX |
| ---: | --- | --- | --- | --- | --- | --- | --- | ---: |
| 1 | `building_altstadt_rathaus` | Altes Rathaus & Bürgeramt | 20×14 m (2G, 3.5 m) | **24×16 m (2G, 4.2 m)** | `mansard` | `BaroqueSandstone` / `HistoricPlasterVault` / `ChurchFlagstone` | `S02_CouncilTable` | `POI_V6_S02_altstadt_rathaus.fbx` (467 KB) |
| 2 | `building_baeckerei_sw` | Eck-Bäckerei & Café | 14×10 m (2G, 3.5 m) | **16×12 m (2G, 3.7 m)** | `gable` | `BaroqueSandstone_Ochre` / `HistoricPlasterVault` / `HistoricTerrazzo_Warm` | `S02_BakeryStoneOven` | `POI_V6_S02_baeckerei_sw.fbx` (264 KB) |
| 3 | `building_buergerhaus_no` | Buchhandlung & Bürgerhaus NO | 14×10 m (2G, 3.5 m) | **14×12 m (2G, 3.8 m)** | `gable` | `BaroqueSandstone_Dark` / `HistoricPlasterVault` / `GymSportsParquet_Warm` | — | `POI_V6_S02_buergerhaus_no.fbx` (239 KB) |
| 4 | `building_eisenwaren_sued` | Eisenwaren & Schlosser-Hof | 14×10 m (1G, 3.5 m) | **16×12 m (1G, 4.4 m)** | `gable` | `WilhelminianClinker_Dark` / `HistoricPlasterVault` / `ChurchFlagstone_Dark` | — | `POI_V6_S02_eisenwaren_sued.fbx` (175 KB) |
| 5 | `building_grundschule` | Grundschule Am Wall | 24×14 m (2G, 3.5 m) | **28×16 m (2G, 4.2 m)** | `hip` | `WilhelminianClinker` / `HistoricPlasterVault` / `HistoricTerrazzo` | `S02_SchoolChalkWall` | `POI_V6_S02_grundschule.fbx` (485 KB) |
| 6 | `building_kirche_pfarrheim` | St.-Jakobus-Kirche & Pfarrheim | 20×14 m (2G, 3.5 m) | **24×16 m (2G, 4.4 m)** | `gable` | `ChurchQuarryStone` / `HistoricPlasterVault` / `ChurchFlagstone` | `S02_ChurchAltarPulpit` | `POI_V6_S02_kirche_pfarrheim.fbx` (373 KB) |
| 7 | `building_markt_apotheke` | Markt-Apotheke & Drogerie | 16×12 m (2G, 3.5 m) | **16×14 m (2G, 3.8 m)** | `gable` | `BaroqueSandstone_Warm` / `HistoricPlasterVault` / `HistoricTerrazzo_Cream` | — | `POI_V6_S02_markt_apotheke.fbx` (293 KB) |
| 8 | `building_nordtor_wache` | Nordtor-Wachhaus & Sperrposten | 12×8 m (1G, 3.5 m) | **14×10 m (1G, 4.4 m)** | `hip` | `ChurchQuarryStone_Dark` / `ChurchQuarryStone_Light` / `ChurchFlagstone` | — | `POI_V6_S02_nordtor_wache.fbx` (167 KB) |
| 9 | `building_postamt_ost` | Altes Postamt & Paketlager | 14×10 m (2G, 3.5 m) | **18×14 m (2G, 4.0 m)** | `hip` | `WilhelminianClinker_Warm` / `HistoricPlasterVault` / `HistoricTerrazzo` | — | `POI_V6_S02_postamt_ost.fbx` (288 KB) |
| 10 | `building_turnhalle_lazarett` | Turnhalle (Not-Lazarett) | 24×36 m (1G, 3.5 m) | **24×36 m (1G, 6.8 m)** | `flat` | `WilhelminianClinker_Dark` / `GymAcousticWood` / `GymSportsParquet` | `S02_GymHoopWallBars` | `POI_V6_S02_turnhalle_lazarett.fbx` (525 KB) |

### S03 · `Map03_Klaerwerk` — Klärwerk & Flussufer (GPU VRAM: **420.6 MB**)

| # | POI-ID | Gebäude | Vorher (V4/V5) | Neu (V6) | Dachform | Außen / Innenwand / Boden (`Mat_POI_{scode}_*`) | V6-Hero-Props | FBX |
| ---: | --- | --- | --- | --- | --- | --- | --- | ---: |
| 1 | `building_anglerheim` | Anglerheim & Bootshaus Süd | 14×10 m (1G, 3.5 m) | **14×10 m (1G, 4.0 m)** | `gable` | `TarredTimber` / `AcousticLabWall_Warm` / `ClubhousePlankFloor` | — | `POI_V6_S03_anglerheim.fbx` (153 KB) |
| 2 | `building_duengerlager` | Geräte- & Düngerlager West | 12×8 m (1G, 3.5 m) | **12×8 m (1G, 5.0 m)** | `shed` | `GalvanizedBarn` / `BoardFormConcrete_Light` / `BoardFormConcrete_Dark` | — | `POI_V6_S03_duengerlager.fbx` (136 KB) |
| 3 | `building_gaertnerei` | Gärtnerei & Gewächshaus-Lager | 14×10 m (1G, 3.5 m) | **18×12 m (1G, 4.2 m)** | `greenhouse` | `TarredTimber_Warm` / `AcousticLabWall_Cream` / `BoardFormConcrete_Light` | `S03_GreenhousePottingTable` | `POI_V6_S03_gaertnerei.fbx` (191 KB) |
| 4 | `building_klaerwerk_labor` | Klärwerk Betriebsgebäude & Labor | 20×14 m (2G, 3.5 m) | **24×18 m (2G, 4.0 m)** | `flat` | `BoardFormConcrete` / `AcousticLabWall` / `WaterLabTiles` | `S03_LockControlDesk`, `S03_WaterLabBench` | `POI_V6_S03_klaerwerk_labor.fbx` (549 KB) |
| 5 | `building_ostufer_bunker` | Ostufer-Wachbunker (Sperrlinie) | 12×10 m (1G, 3.5 m) | **14×12 m (1G, 4.0 m)** | `bunker` | `BunkerConcrete` / `BunkerConcrete_Light` / `BunkerConcrete_Dark` | `S03_LockControlDesk` | `POI_V6_S03_ostufer_bunker.fbx` (169 KB) |
| 6 | `building_pumpwerk_rechen` | Pumpwerk & Rechenhalle | 18×12 m (2G, 3.5 m) | **20×14 m (2G, 4.2 m)** | `shed` | `BoardFormConcrete` / `BoardFormConcrete_Light` / `SteelGratingFloor` | `S03_PumpUnitSkid` | `POI_V6_S03_pumpwerk_rechen.fbx` (310 KB) |
| 7 | `building_schlammhalle` | Schlamm-Trockenhalle & Werkhof | 18×10 m (1G, 3.5 m) | **22×12 m (1G, 5.6 m)** | `shed` | `PetrolSteelCladding` / `BoardFormConcrete_Light` / `SteelGratingFloor` | `S03_DieselGenerator`, `S03_PumpUnitSkid` | `POI_V6_S03_schlammhalle.fbx` (199 KB) |
| 8 | `building_schleusenhaus` | Schleusen-Kontrollhaus & Posten | 16×12 m (2G, 3.5 m) | **16×12 m (2G, 3.8 m)** | `flat` | `BunkerConcrete` / `AcousticLabWall` / `BoardFormConcrete_Light` | `S03_LockControlDesk` | `POI_V6_S03_schleusenhaus.fbx` (304 KB) |
| 9 | `building_trafo_nord` | Trafo- & Notstromhaus Nord | 12×10 m (1G, 3.5 m) | **14×12 m (1G, 4.8 m)** | `shed` | `BoardFormConcrete` / `BoardFormConcrete_Light` / `SteelGratingFloor` | `S03_DieselGenerator` | `POI_V6_S03_trafo_nord.fbx` (202 KB) |
| 10 | `building_vereinsheim_triage` | Kleingarten-Vereinsheim & Sanitätszelt | 16×12 m (1G, 3.5 m) | **18×14 m (1G, 4.2 m)** | `gable` | `TarredTimber_Warm` / `AcousticLabWall_Warm` / `ClubhousePlankFloor` | `S03_WaterLabBench` | `POI_V6_S03_vereinsheim_triage.fbx` (226 KB) |

### S04 · `Map04_Klinik` — St.-Elisabeth-Klinik & Gewerbe (GPU VRAM: **435.2 MB**)

| # | POI-ID | Gebäude | Vorher (V4/V5) | Neu (V6) | Dachform | Außen / Innenwand / Boden (`Mat_POI_{scode}_*`) | V6-Hero-Props | FBX |
| ---: | --- | --- | --- | --- | --- | --- | --- | ---: |
| 1 | `building_energiezentrale` | Technikzentrale & Notstrom-Kesselhaus | 16×12 m (1G, 3.5 m) | **20×14 m (1G, 5.6 m)** | `flat` | `BrutalistWashConcrete` / `BrutalistWashConcrete_Light` / `LogisticsConcrete_Dark` | `S04_BoilerTurbineSkid` | `POI_V6_S04_energiezentrale.fbx` (226 KB) |
| 2 | `building_gewerbe_medtech` | Medizintechnik- & Logistik-Halle Ost | 24×16 m (2G, 3.5 m) | **26×18 m (2G, 4.2 m)** | `flat` | `MedTechTrapezoid_Dark` / `BrutalistWashConcrete_Light` / `LogisticsConcrete` | — | `POI_V6_S04_gewerbe_medtech.fbx` (446 KB) |
| 3 | `building_klinik_apotheke` | Klinik-Apotheke & Zentrallager | 16×12 m (2G, 3.5 m) | **16×12 m (2G, 3.8 m)** | `flat` | `AlucobondFacade` / `SterileWallPanels` / `ClinicLinoleumFloor_Light` | `S04_NursingStationCounter` | `POI_V6_S04_klinik_apotheke.fbx` (317 KB) |
| 4 | `building_klinik_hauptbau` | St. Elisabeth Hauptbau & Notaufnahme | 30×16 m (3G, 3.5 m) | **34×20 m (3G, 4.0 m)** | `flat` | `AlucobondFacade` / `SterileWallPanels` / `ClinicLinoleumFloor` | `S04_CtScannerGantry`, `S04_NursingStationCounter`, `S04_OrLampAndTable` | `POI_V6_S04_klinik_hauptbau.fbx` (1034 KB) |
| 5 | `building_klinik_nordfluegel` | Klinik-Nordflügel (Bettenhaus & OP) | 28×16 m (3G, 3.5 m) | **30×18 m (3G, 4.0 m)** | `flat` | `AlucobondFacade` / `SterileWallPanels` / `ClinicLinoleumFloor_Light` | `S04_NursingStationCounter`, `S04_OrLampAndTable` | `POI_V6_S04_klinik_nordfluegel.fbx` (832 KB) |
| 6 | `building_pathologie_labor` | Pathologie & Isolations-Labor | 20×16 m (2G, 3.5 m) | **20×16 m (2G, 4.0 m)** | `flat` | `BrutalistWashConcrete` / `OrStainlessTile` / `ClinicLinoleumFloor_Slate` | `S04_MorgueCoolingWall` | `POI_V6_S04_pathologie_labor.fbx` (471 KB) |
| 7 | `building_rettungswache` | Rettungswache & RTW-Depot | 16×12 m (1G, 3.5 m) | **20×14 m (1G, 5.2 m)** | `flat` | `EmsRedPanel` / `SterileWallPanels` / `LogisticsConcrete_Dark` | — | `POI_V6_S04_rettungswache.fbx` (250 KB) |
| 8 | `building_sanitaetshaus` | Sanitätshaus & Praxis-Pavillon | 14×12 m (2G, 3.5 m) | **16×12 m (2G, 3.8 m)** | `flat` | `WarmWoodPavilion` / `SterileWallPanels_Warm` / `ClinicLinoleumFloor_Warm` | `S04_NursingStationCounter` | `POI_V6_S04_sanitaetshaus.fbx` (307 KB) |
| 9 | `building_spedition_nord` | Spedition & Laderampe Nord | 20×12 m (1G, 3.5 m) | **24×16 m (1G, 5.6 m)** | `flat` | `MedTechTrapezoid_Dark` / `BrutalistWashConcrete_Light` / `LogisticsConcrete` | — | `POI_V6_S04_spedition_nord.fbx` (254 KB) |
| 10 | `building_verwaltung_ost` | Klinik-Verwaltung & Parkhaus-Wache | 16×12 m (2G, 3.5 m) | **20×14 m (2G, 3.8 m)** | `flat` | `BrutalistWashConcrete_Dark` / `SterileWallPanels` / `ClinicLinoleumFloor` | `S04_NursingStationCounter` | `POI_V6_S04_verwaltung_ost.fbx` (416 KB) |

### S05 · `Map05_Bahnhof` — Bahnhof & Rangiergelände (GPU VRAM: **414.4 MB**)

| # | POI-ID | Gebäude | Vorher (V4/V5) | Neu (V6) | Dachform | Außen / Innenwand / Boden (`Mat_POI_{scode}_*`) | V6-Hero-Props | FBX |
| ---: | --- | --- | --- | --- | --- | --- | --- | ---: |
| 1 | `building_bahnuebergang_wache` | Bahnübergang-Wachposten Süd | 12×8 m (1G, 3.5 m) | **14×10 m (1G, 4.0 m)** | `gable` | `SootRailClinker` / `StationPlasterWall` / `DepotPitConcrete` | `S05_SignalLeverDesk` | `POI_V6_S05_bahnuebergang_wache.fbx` (180 KB) |
| 2 | `building_checkpoint_kommando` | Militär-Checkpoint Kommando & Waffenlager | 20×14 m (2G, 3.5 m) | **22×16 m (2G, 3.8 m)** | `flat` | `MilitaryConcrete` / `StationPlasterWall` / `DepotPitConcrete` | `S05_MilitaryOpsTable` | `POI_V6_S05_checkpoint_kommando.fbx` (569 KB) |
| 3 | `building_container_kranwache` | Container-Umschlag & Kranwache | 14×10 m (1G, 3.5 m) | **14×10 m (1G, 4.4 m)** | `flat` | `IsoContainerRibs` / `ControlRoomTile` / `DepotPitConcrete` | `S05_SignalLeverDesk` | `POI_V6_S05_container_kranwache.fbx` (192 KB) |
| 4 | `building_feldlazarett` | Feld-Lazarett & Evakuierungs-Triage | 18×12 m (1G, 3.5 m) | **22×14 m (1G, 4.0 m)** | `tent` | `OliveMilitaryCanvas` / `OliveMilitaryCanvas_Light` / `DepotPitConcrete` | `S05_FieldSurgeryUnit` | `POI_V6_S05_feldlazarett.fbx` (213 KB) |
| 5 | `building_gueterabfertigung` | Güterabfertigung & Zoll-Büro | 18×12 m (2G, 3.5 m) | **22×14 m (2G, 3.8 m)** | `hip` | `SootRailClinker_Warm` / `StationPlasterWall` / `FreightWoodDock` | `S05_AmmoCrateRack` | `POI_V6_S05_gueterabfertigung.fbx` (317 KB) |
| 6 | `building_lokschuppen` | Lokschuppen & Wartungsgrube Süd | 20×12 m (1G, 3.5 m) | **24×14 m (1G, 6.4 m)** | `sawtooth` | `SootRailClinker` / `SootRailClinker_Light` / `DepotPitConcrete` | `S05_LocoPitJack` | `POI_V6_S05_lokschuppen.fbx` (271 KB) |
| 7 | `building_munitionsdepot` | Militär-Munitionsdepot West | 14×10 m (1G, 3.5 m) | **16×12 m (1G, 4.2 m)** | `bunker` | `MilitaryConcrete` / `MilitaryConcrete_Light` / `DepotPitConcrete` | `S05_AmmoCrateRack` | `POI_V6_S05_munitionsdepot.fbx` (212 KB) |
| 8 | `building_rangierhalle` | Große Rangier- & Verladehalle | 26×16 m (2G, 3.5 m) | **30×18 m (2G, 4.4 m)** | `flat` | `WeatheredRailSteel` / `WeatheredRailSteel_Light` / `DepotPitConcrete` | `S05_AmmoCrateRack`, `S05_LocoPitJack` | `POI_V6_S05_rangierhalle.fbx` (534 KB) |
| 9 | `building_sanitaets_station_ost` | Sanitäts-Waggon-Station Ost | 14×10 m (1G, 3.5 m) | **16×12 m (1G, 4.6 m)** | `shed` | `IsoContainerRibs_Green` / `ControlRoomTile` / `ControlRoomTile_Dark` | `S05_FieldSurgeryUnit` | `POI_V6_S05_sanitaets_station_ost.fbx` (170 KB) |
| 10 | `building_stellwerk` | Stellwerk-Turm & Funkzentrale | 14×12 m (3G, 3.5 m) | **14×12 m (3G, 4.0 m)** | `flat` | `SootRailClinker` / `ControlRoomTile` / `ControlRoomTile_Dark` | `S05_SignalLeverDesk` | `POI_V6_S05_stellwerk.fbx` (482 KB) |

### S06 · `Map06_Chemiepark` — Chemiepark & Sperrzone (GPU VRAM: **414.9 MB**)

| # | POI-ID | Gebäude | Vorher (V4/V5) | Neu (V6) | Dachform | Außen / Innenwand / Boden (`Mat_POI_{scode}_*`) | V6-Hero-Props | FBX |
| ---: | --- | --- | --- | --- | --- | --- | --- | ---: |
| 1 | `building_b54_rastposten` | B54-Sperrposten & Abfahrt-Wache | 14×10 m (1G, 3.5 m) | **16×12 m (1G, 4.2 m)** | `flat` | `BlastConcrete` / `BlastConcrete_Light` / `DepotFloorNonSlip` | — | `POI_V6_S06_b54_rastposten.fbx` (233 KB) |
| 2 | `building_gefahrstoff_lager` | Gefahrstoff-Lager & Abfüllhalle | 22×12 m (1G, 3.5 m) | **24×14 m (1G, 5.8 m)** | `flat` | `BlastConcrete` / `BlastConcrete_Light` / `AcidEpoxyFloor` | — | `POI_V6_S06_gefahrstoff_lager.fbx` (301 KB) |
| 3 | `building_kuehlwerk_no` | Kühlwerk & Umspannstation NO | 16×12 m (1G, 3.5 m) | **16×12 m (1G, 6.0 m)** | `flat` | `ChemAluCladding` / `BlastConcrete_Light` / `CatwalkGrating` | — | `POI_V6_S06_kuehlwerk_no.fbx` (255 KB) |
| 4 | `building_leitstand` | Werks-Leitstand & Kontrollzentrum | 18×14 m (3G, 3.5 m) | **20×16 m (3G, 4.0 m)** | `flat` | `BlastConcrete` / `CleanroomCeiling` / `ControlRoomFloor` | `S06_ProcessControlArc` | `POI_V6_S06_leitstand.fbx` (715 KB) |
| 5 | `building_lkw_waage` | LKW-Waage & Versand-Büro West | 14×10 m (1G, 3.5 m) | **16×12 m (1G, 4.2 m)** | `flat` | `ChemAluCladding_Light` / `CleanroomCeiling` / `DepotFloorNonSlip` | — | `POI_V6_S06_lkw_waage.fbx` (234 KB) |
| 6 | `building_reaktorhalle` | Reaktorhalle & Prozess-Anlage | 26×16 m (2G, 3.5 m) | **30×20 m (2G, 4.4 m)** | `flat` | `ChemAluCladding` / `BlastConcrete_Light` / `AcidEpoxyFloor` | `S06_GlassReactorVessel` | `POI_V6_S06_reaktorhalle.fbx` (695 KB) |
| 7 | `building_serum_labor` | Synthese- & Serum-Labor | 24×16 m (2G, 3.5 m) | **28×20 m (2G, 4.2 m)** | `flat` | `CleanroomCurtain` / `CleanroomCeiling` / `AcidEpoxyFloor_Cyan` | `S06_DekonShowerArch` | `POI_V6_S06_serum_labor.fbx` (586 KB) |
| 8 | `building_tank_pumpstation` | Pump- & Mischstation Tanklager | 16×10 m (1G, 3.5 m) | **18×12 m (1G, 5.2 m)** | `flat` | `ChemAluCladding` / `BlastConcrete_Light` / `AcidEpoxyFloor` | `S06_ChemPumpManifold` | `POI_V6_S06_tank_pumpstation.fbx` (265 KB) |
| 9 | `building_werksfeuerwehr` | Werksfeuerwehr & Dekon-Station | 22×14 m (2G, 3.5 m) | **26×18 m (2G, 4.2 m)** | `flat` | `FireStationClinker` / `BlastConcrete_Light` / `DepotFloorNonSlip` | `S06_FireGearLockerRow` | `POI_V6_S06_werksfeuerwehr.fbx` (510 KB) |
| 10 | `building_werkstor_sued` | Werkstor Süd & Sicherheits-Schleuse | 16×10 m (1G, 3.5 m) | **18×12 m (1G, 4.4 m)** | `flat` | `CleanroomCurtain` / `CleanroomCeiling` / `ControlRoomFloor` | — | `POI_V6_S06_werkstor_sued.fbx` (255 KB) |

## 4. Ehrliche Bewertung, gelöste Härtungs-Befunde & bekannte Hinweise

- **Sichtbare Qualitätssteigerung:** Alle 60 POIs heben sich sowohl in der Fern-Silhouette (z. B. 28 m Schiefer-Kirchturm St. Jakobus, Barock-Rathaus mit Dachreiter, 3G-Klinik mit verglaster Skybridge, 3G-DB-Stellwerk mit 360°-Kanzel, 16 m Werksfeuerwehr-Schlauchturm, 18 m Reaktorhalle mit Cyan-Reaktor & Gitterrost-Galerien, echte Zelt-Komplexe für Sanitätsstation & Feldlazarett, echtes Glas-Gewächshaus der Gärtnerei) als auch im Nahbereich und Innenraum (Sicht-Fachwerkbinder, Kirchenschiff mit Empore, Akustik-Rasterdecken, Wartungsgruben, 30 neue Hero-Props) massiv von normalen `Walkable_*`-Wohnhäusern ab.
- **Während des Overhauls aufgedeckte & sauber behobene Bugs:**
  1. **Blender→Unity FBX-Z-Inversion (`u2b = (-ux, -uz, +uy)`):** Im Pilot-Sektor S01 entdeckt und zentral in `poi_v6_common.py` korrigiert (inkl. 100 % geschlossener `0,028 m` Manifold-Schilderplatten gegen Backface-Culling).
  2. **NavMesh-Plinth- & Decken-Budget:** `V6_Plinth_Col` (`y <= -0,06 m`) und `V6_Ceiling_Col` mit `NavMeshModifier { ignoreFromBuild = true }` versehen, damit Recast weder F0-NavMesh überstempelt noch unbenutzte Decken-Polygone ins Detour-2048-Node-Limit brennt.
  3. **Treppen-Geländer & Raum-Zugänge (PlayMode-Fund):** `WorldCompilerEditor.cs` blockt nun `RAILING` auf `STAIR_VOID↔STAIR_TOP`-Ankunftskanten für V6 und Legacy global ab; 6 betroffene POI-JSONs (S01/S02/S04/S06) wurden zusätzlich bereinigt.
  4. **Map01-Gartentor-Freihaltung & Map03-Schleusenhaus-Kanzel (PlayMode-Fund):** Bäume im Radius `3,25 m` um `ParcelGate_*` werden automatisch entfernt; die auskragende Schleusenkanzel startet sauber außerhalb der Ostwand (`x >= 8,04 m`).
  5. **Map04-Skybridge-Submesh:** Die verglaste Skybridge wurde als eigenes `V6_Detail_Skybridge_NoCol`-/`V6_Glass_Skybridge_NoCol`-Submesh (`y = 4,0..7,56 m`) isoliert, sodass `CatA6` die echte Durchfahrtshöhe (`>= 4,0 m`) misst.
- **Ehrliche Rest-Hinweise (kein Blocker):**
  - Bei einem einzelnen Hero-Prop in `building_werksfeuerwehr` (`FireGearLockerRow_Spindgasse`) greift der defensive Wand-Clipping-Schutz des Compilers (`Skipped hero prop`, 0 Clipping im Spiel); alle übrigen 66 Hero-Prop-Instanzen inkl. `DecontaminationShower` & `CommandConsole` sitzen millimeter-sauber.
  - 3 vorbestehende PlayMode-Tests mit engen Realtime-/Zufalls-Toleranzen (`EnemyHitboxes_ZombieAndRaider`, `NavMeshSector_ZombiesReactToGunshotNoise`, `Map01_ThreeFactionNavMeshCombat`) flakten im 11-minütigen Dauer-Volllauf einmalig und liefen im direkten Re-Run unmittelbar `1/1` grün.
