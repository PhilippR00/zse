# ZSE World-Dressing & Prop-Density Overhaul — Umsetzungsplan

Stand: 2026-12-29 · Branch: `feat/world-dressing-prop-density` · Pilot: `Map01_Lindenstrasse` → Rollout `Map02`–`Map06`

## 1. Vorher-Baseline (Alle 6 Maps · `main` `948f9d26`)

| Map | Gebäude | InteriorProps | ParcelsAndGardens | StreetsAndVehicles | Vignettes | Foliage | Büsche | CampTents | Editor Tex MB | Est. GPU VRAM MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `Map01_Lindenstrasse` | 72 | 409 | 1.117 | 127 | 248 | 2.364 | 775 | 4 | 632,2 | 316,1 |
| `Map02_Altstadt` | 80 | 531 | 813 | 92 | 166 | 1.901 | 640 | 4 | 662,5 | 331,3 |
| `Map03_Klaerwerk` | 61 | 189 | 557 | 89 | 127 | 1.884 | 611 | 3 | 625,1 | 312,5 |
| `Map04_Klinik` | 54 | 336 | 290 | 82 | 160 | 1.780 | 573 | 6 | 653,4 | 326,7 |
| `Map05_Bahnhof` | 51 | 205 | 189 | 132 | 170 | 1.473 | 427 | 4 | 623,6 | 311,8 |
| `Map06_Chemiepark` | 45 | 193 | 168 | 127 | 180 | 1.693 | 511 | 4 | 636,6 | 318,3 |

### Bestehende Zeltplätze & große `pavedZones` (Anker für harmonischen Ausbau)
- **Map01:** 8 `pavedZones` (bis 5.904 m² `pz_werkstatt_yard_nord`, 4.248 m² `pz_nahkauf_parking`), 2 Camps (`vig_camp_lindenpark_nw` `[222,514]`, `vig_camp_ostpark` `[372,492]`), 775 Büsche.
- **Map02:** 6 `pavedZones` (bis 15.390 m² `pz_altstadt_marktplatz`, 13.992 m² `pz_schulcampus_hof`), 2 Camps (`vig_nordwall_camp`, `vig_pfarrgarten_camp`), 640 Büsche.
- **Map03:** 3 `pavedZones` (bis 25.696 m² `pz_klaerwerk_gelaende`), 2 Camps (`vig_ufer_camp`, `vig_garten_camp`), 611 Büsche.
- **Map04:** 5+ `pavedZones` (bis 9.878 m² `pz_verwaltung_hof`, 9.345 m² `pz_helipad_apron`), 2 Camps (`vig_park_camp`, `vig_nord_camp`), 573 Büsche.
- **Map05:** 7 `pavedZones` (bis 13.352 m² `pz_checkpoint_nord`, 10.105 m² `pz_checkpoint_sued`), 1 Camp (`vig_gleis_camp`), 427 Büsche.
- **Map06:** 9 `pavedZones` (bis 24.864 m² `pz_tanklager_sw`, 12.790 m² `pz_reaktor_kern`), 2 Camps (`vig_west_camp`, `vig_b54_camp`), 511 Büsche.

### 5 Vorher-Referenz-Kameras (`Map01_Lindenstrasse`, 1920×1080)
Gespeichert in `map01_baseline_cameras.json` (identische Posen für Gate-2-Vorher/Nachher-Vergleich):
1. `01_interior`: `Walkable_res_w06_eichen_m1` Wohnzimmer-Weitwinkel (`[133.9, 9.39, 243.1]` → `[136.4, 8.89, 233.8]`, FOV 68°).
2. `02_garden`: West-Siedlung Wohngärten & Terrassen `res_w06/w07` (`[120.0, 16.84, 254.0]` → `[135.0, 8.50, 236.0]`, FOV 56°).
3. `03_courtyard`: `pz_werkstatt_yard_nord` (5.904 m² Gewerbehof, `[454.0, 23.57, 314.0]` → `[492.0, 12.50, 344.0]`, FOV 55°).
4. `04_street`: `r_lindenstrasse_ns` Hauptstraße + Gehwege (`[294.5, 14.06, 232.0]` → `[298.0, 13.01, 295.0]`, FOV 58°).
5. `05_meadow`: Lindenpark-Wiese & Zeltplatz `vig_camp_lindenpark_nw` (`[198.0, 23.35, 476.0]` → `[238.0, 18.40, 514.0]`, FOV 55°).

---

## 2. Cycles-2K-PBR-Atlanten & VRAM-Budget (RTX 3070 · 8 GB VRAM)

Exportfreies Modul: `Tools/Blender/prop_v5_baker.py` (0 FBX-Exporte, 100 % abwärtskompatibel zu `prop_v4_baker.py` & `T_Props_*_V4_*`).
Ablage: `Assets/_Project/Art/Textures/V5/Props/` (jeweils 4×4-2048×2048: `Albedo` sRGB, `Normal` Non-Color OpenGL, `MaskMap` Linear RGBA `R=Metallic, G=AO, B=Curvature/Wear, A=Smoothness`).

| Atlas-Prefix | Unity Material | Zweck | VRAM-Beitrag (BC7/DXT5 + Mips) |
|---|---|---|---:|
| `T_Props_Dressing_Int_V5` | `Mat_Props_Dressing_Int_V5` | 18 neue Innenraum-Props (Möbel, Bad, Flur, Büro, Laden, Werkstatt) | ~16,0 MB |
| `T_Props_Dressing_Ext_V5` | `Mat_Props_Dressing_Ext_V5` | 37 neue Garten-, Straßen-, Hof- & Sektor-Akzent-Props | ~16,0 MB |
| `T_Props_Nature_V5` | `Mat_Props_Nature_V5` | 12 neue Wiesen-, Park-, Spielplatz- & Camp-Props | ~16,0 MB |
| **Gesamt-Zuwachs** | **3 Materials / 9× 2K Maps** | **67 neue Props auf 3 Atlanten (GPU Instancing)** | **+48,0 MB** |

- **Erwartete GPU-VRAM auf `Map01`–`Map06`:** ~360–385 MB (Ziel `≤ 550 MB`, Audit-Grenzwert `≤ 750 MB` GPU / `≤ 1100 MB` Editor-Tex).

---

## 3. Single-Owner Prop-Inventar (67 neue V5-FBXs, 0 Duplikate)

Alle bestehenden v3/v4-Builder (`build_vegetation_v3.py`, `build_vehicles_v4.py`, `build_interior_props_v4.py`, `build_garden_and_fences.py`, `build_streetscape_v4.py`, `build_modular_kit_suburb.py`, `build_sector02..06_*.py`) bleiben 100 % unverändert & abwärtskompatibel.

### A) Innenraum-Props (18 FBXs) — `Tools/Blender/build_interior_props_v5.py`
Zielordner: `Assets/_Project/Art/Models/Architecture/InteriorProps/V5/`
- **Solid (Collider + NotWalkable):** `Prop_TvSideboard_V5.fbx`, `Prop_Bookshelf_V5.fbx`, `Prop_Armchair_V5.fbx`, `Prop_FloorLamp_V5.fbx`, `Prop_Fridge_V5.fbx`, `Prop_WashingMachine_V5.fbx`, `Prop_Toilet_V5.fbx`, `Prop_BathtubShower_V5.fbx`, `Prop_Nightstand_V5.fbx`, `Prop_CoatRack_V5.fbx` (Tiefe ≤ 0,34 m), `Prop_OfficeChairMonitor_V5.fbx`, `Prop_ShopCheckout_V5.fbx`, `Prop_ToolCartCompressor_V5.fbx`.
- **Non-Blocking Detail (0 Collider, 0 NavMesh):** `Prop_Rug_V5.fbx`, `Prop_Radiator_V5.fbx` (Tiefe ≤ 0,18 m), `Prop_WallFramesMirror_V5.fbx` (Tiefe ≤ 0,10 m), `Prop_WindowCurtain_V5.fbx`, `Prop_TippedChair_V5.fbx`.

### B) Garten- & Parzellen-Props (9 neue FBXs + 4 aktivierte V2-Bestandsprops) — `Tools/Blender/build_garden_dressing_v5.py`
Zielordner: `Assets/_Project/Art/Models/Environment/V5/Garden/`
- **Solid:** `Prop_GardenGrill_V5.fbx`, `Prop_RotaryClothesline_V5.fbx`, `Prop_RainBarrel_V5.fbx`, `Prop_PatioTableUmbrella_V5.fbx`, `Prop_WheelbarrowMower_V5.fbx`, `Prop_ComposterBin_V5.fbx`, `Prop_BicycleAbandoned_V5.fbx`.
- **Non-Blocking Detail (0 Collider):** `Prop_GardenPlanterCluster_V5.fbx` (Rand-Kübel), `Prop_KiddiePoolToys_V5.fbx` (flach).
- **Aktivierte Bestandsprops (`build_garden_and_fences.py`):** `Prop_GardenShed.fbx`, `Prop_Carport.fbx`, `Prop_RaisedGardenBed.fbx`, `Prop_Woodpile.fbx`.

### C) Straßen- & Hof-Props Universal (14 FBXs) — `Tools/Blender/build_street_courtyard_v5.py`
Zielordner: `Assets/_Project/Art/Models/Environment/V5/StreetCourtyard/`
- **Solid:** `Prop_StreetTrashCan_V5.fbx`, `Prop_FireHydrant_DE_V5.fbx`, `Prop_GlassRecycleBank_V5.fbx`, `Prop_LitfassColumn_V5.fbx`, `Prop_ParcelLockerTicket_V5.fbx`, `Prop_ConstructionBarrierSet_V5.fbx`, `Prop_CableSpool_V5.fbx`, `Prop_MeshCageBox_V5.fbx`, `Prop_PalletJack_V5.fbx`, `Prop_Forklift_V5.fbx`, `Prop_GasCylinderCage_V5.fbx`, `Prop_GritBin_V5.fbx`.
- **Non-Blocking Detail (0 Collider):** `Prop_TrafficConesCluster_V5.fbx`, `Prop_TrashBagPile_V5.fbx`.

### D) Sektor-Akzent-Props `Map02`–`Map06` (14 FBXs) — `Tools/Blender/build_sector_accents_v5.py`
Zielordner: `Assets/_Project/Art/Models/Environment/V5/SectorAccents/`
- **Map02 Altstadt:** `Prop_S02_MarketStall_V5.fbx`, `Prop_S02_CafeTableSet_V5.fbx`, `Prop_S02_HistoricBollardTrough_V5.fbx`.
- **Map03 Klärwerk:** `Prop_S03_PipeRack_V5.fbx`, `Prop_S03_PumpSkid_V5.fbx`, `Prop_S03_MaintScaffold_V5.fbx`.
- **Map04 Klinik:** `Prop_S04_TriagePrivacyScreen_V5.fbx`, `Prop_S04_MedCartIvCluster_V5.fbx`, `Prop_S04_OxygenRack_V5.fbx`.
- **Map05 Bahnhof:** `Prop_S05_TicketMachine_V5.fbx`, `Prop_S05_PlatformBenchLuggage_V5.fbx`, `Prop_S05_SignalRelayBox_V5.fbx`.
- **Map06 Chemiepark:** `Prop_S06_FlangePipeBundle_V5.fbx`, `Prop_S06_DekonBasinHose_V5.fbx`.

### E) Wiesen-, Park- & Überlebenden-Freiflächen-Props (12 FBXs) — `Tools/Blender/build_nature_and_parks_v5.py`
Zielordner: `Assets/_Project/Art/Models/Environment/V5/NatureParks/`
- **Solid (Deckung / NavMesh NotWalkable):** `Prop_BoulderCluster_A_V5.fbx`, `Prop_BoulderCluster_B_V5.fbx`, `Prop_FallenLog_V5.fbx`, `Prop_TreeStumpCluster_V5.fbx`, `Prop_PlaygroundSwing_V5.fbx`, `Prop_PlaygroundSandboxSeesaw_V5.fbx`, `Prop_SoccerGoal_V5.fbx`, `Prop_ParkGrillBin_V5.fbx`, `Prop_SurvivorWatchpost_V5.fbx`, `Prop_FieldQuarantineSign_V5.fbx`.
- **Begehbar (Pfosten-Collider, offener Innenraum):** `Prop_ParkPavilion_V5.fbx`.
- **Non-Blocking / Flach:** `Prop_CampfireRing_V5.fbx` (flacher Steinring/Glut, 0 Snagging).

---

## 4. `WorldCompilerEditor.cs` Overhaul-Architektur (Phase 2 & 3)

1. **Innenräume (`PopulateSafeGenericInteriorProps`):**
   - Erweiterte Paletten (`PickPropPaletteForRoomType`) inkl. aller 18 V5-Props.
   - Neuer **Slim-Wall-Pass** für `corridor` / `hall` / `entry_hall` (`≤ 0,35 m` Tiefe: `CoatRack_V5`, `Radiator_V5`, `WallFramesMirror_V5`, `WallPosterBoard_V4`, `Clutter_Papers_V4`).
   - OBB/Bounds-Kollisionsprüfung + `0,25 m` Kantenpuffer statt pauschal `1,65 m` Zentrumsabstand (bei voller Wahrung von `2D-Kapsel-BFS r=0,45 m`, Tür-/Treppen-Clearance `≥ 1,25–1,45 m` und Loot-Clearance `≥ 0,85 m`).
   - Neuer **Non-Blocking-Detail-Layer** (0 Collider, 0 NavMesh): Teppiche zentriert in freien Raumflächen, Heizkörper unter Außenfenstern, Bilderrahmen/Spiegel an freien Wänden, Vorhänge an Fenstern, Apokalypse-Clutter (`TippedChair_V5`, Papers, Bottles, Debris).
2. **Wohngärten & Parzellen (`PopulateV4CadastralParcels` + `BuildV4TerracesAndFurniture`):**
   - 4 deterministische Garten-Templates (Familiengarten, Nutz-/Werkelgarten mit aktiviertem `GardenShed`/`RaisedGardenBed`/`Woodpile`, Carport-/Vorgarten-Parzelle, Kompakt-Parzelle) strikt innerhalb `lotPolygon` (`Issue #132`) mit garantierter Laufgasse Tor ↔ Haustür.
3. **Straßen & Höfe (`StreetsAndVehicles` + neues `PopulateV4CourtyardZones`):**
   - Reicheres deutsches Straßenbild (2-Band-Regel, `≥ 1,25 m` freier Gehweg): `StreetTrashCan_V5`, `FireHydrant_DE_V5`, `GritBin_V5`, `LitfassColumn_V5`, `ParcelLockerTicket_V5`, `BicycleAbandoned_V5`, `TrashBagPile_V5`, 2–4 kleine Straßen-Baustellen & 2–4 `GlassRecycleBank_V5`-Inseln pro Wohn-/Altstadt-Map.
   - Systematischer `PopulateV4CourtyardZones`-Pass auf allen `pavedZones` nach Fläche, Hof-Typ und Sektor-ID inkl. Sektor-Akzent-Props (`S02`–`S06`), strikt innerhalb `lotPoly` und frei von Türen (`≥ 2,5 m`), Zufahrten (`acc`), Straßen & `EnemySpawnClearance`.
4. **Wiesen, Parks & Freiflächen (neues `PopulateV4OpenMeadowsAndParks`):**
   - Harmonischer Ausbau bestehender `survivor_camp`/`CampTent`-Standorte (`CampfireRing_V5`, `SurvivorWatchpost_V5`, `FieldQuarantineSign_V5`, Findlinge/Büsche).
   - 2–3 zusammenhängende Park-/Freizeit-Inseln pro passender Map (Spielplatz, Bolzplatz-Ecke, Park-Pavillon + Grillplatz).
   - Organische Wiesen-Cluster (`BoulderCluster_A/B_V5`, `FallenLog_V5`, `TreeStumpCluster_V5`, bestehende v3-Büsche) + 1–2 Offroad-Fluchtfahrzeuge (`allowFlatTireTilt`).
5. **Performance & Audits:**
   - Alle neuen Props laufen durch `ApplyDistanceCullingAndShadowDiscipline`, GPU Instancing aktiv, `MapRealismAuditTests` erweitert um permanente Dichte-, Collider-Hygiene-, Clearance- und VRAM-Checks.
