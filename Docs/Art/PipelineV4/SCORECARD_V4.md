# ZSE — Map-Generation Pipeline v4 Scorecard (`Map01_Lindenstrasse` Pilot)

**Stand:** 2026-12-21 · **Branch:** `feat/map-pipeline-v4-polish-lindenstrasse` (auf Basis PR `#66`) · **Engine:** Unity 6.7 LTS (`6000.7.0f1`) URP Forward+ · **Ziel-Hardware:** RTX 3070 (8 GB VRAM)

> **Pilot-Scope & Guardrail-Status:** Alle Pipeline-v4-Systeme wurden generisch für alle ZSE-Sektoren gebaut und im ersten Pilot-Rollout ausschließlich auf **`Map01_Lindenstrasse`** (`sector_01_lindenstrasse`) angewendet. **`Map02_Altstadt`** und **`Tools/Blender/build_vegetation_v3.py`** (`V3/Vegetation/`, `ZSE_FoliageWind.shader`) blieben **100 % unangetastet**; alle bestehenden `Map02`-EditMode- und PlayMode-Tests sind grün.

---

## 1. Gemessene Telemetrie (`Docs/Art/PipelineV4/telemetry_v4.json`)

| Kennzahl | Ziel / Guardrail | Gemessen (`Map01_Lindenstrasse` v4) | Status |
|---|---:|---:|---|
| Betretbare Haupt-/Neben-POIs | 10 (100 % betretbar) | **10** (10/10 NavMesh EG+OG) | PASS |
| Betretbare Wohn-/Garagen-/Schuppen-Archetypen | ≥ 50 (6–8 Archetypen) | **62** (alle 7 Archetypen, 62/62 NavMesh) | PASS |
| Gesamt betretbare Gebäude auf `Map01` | 100 % betretbar | **72** (`10 POIs + 62 Archetypen`) | PASS |
| Nicht-betretbare Fake-Füllhäuser (`ParcelHouse_*`) | **0** | **0** | PASS |
| Neue Zero-Overlap-Monocoque-Fahrzeuge | ≥ 6 Typen (inkl. RTW & Polizei) | **93 Fahrzeuge · 10/10 Typen** (+44 vs. Erstpass; 7 Autos je Stau) | PASS |
| Storytelling-Vignetten (alle 5 Kategorien) | ≥ 12 (alle 5 Kategorien) | **18 Vignetten · 5/5 Kategorien** (alle 8 Höfe/Plätze voll bestückt) | PASS |
| Road-Flush `pavedZones` + nahtlose Zufahrten | ≥ 5, eigenes Material, 0 Gehweg-Überlapp | **8 `pavedZones` + 12 Zufahrten** (`0,000 m` Spalt, 3 eigene 2K-Materialien) | PASS |
| Kataster-Parzellen + 3D-Gartenterrassen | 0 Concrete-Halo, scharfe 3D-Terrassen | **59 Parzellen · 55 Einfahrten · 3D-Terrassen + Granit-Einfassung** | PASS |
| Aktive `BuildingEnemySpawnZone`s (POI + Streaming-Häuser) | 10 POIs + Zufalls-Häuser | **25** (10 POIs + 15 Streaming-Wohnhäuser) | PASS |
| Loot-Container & Lose-Item-Anker | Gestaffelt (POI + Haushalt) | **146 Loot-Kisten + 164 lose Anker** | PASS |
| Apokalypse-Dressing & Decals | Asphalt-Unkraut, Wand-Efeu, Decals | **234 Apoc-Props + 544 URP-Decals** | PASS |
| NavMesh-Auflösung & Geometrie | `voxelSize = 0,08 m`, 0 Dach-Inseln | **36.900 NavMesh-Tris · 0 Dach-Inseln** | PASS |
| Texturen in Szene | Kompakt (2K Arch/Hof/Veh/Props) | **254 Texturen** (inkl. 2 neuer 2K-Hof-PBR-Sets) | PASS |
| Editor Texture Memory (unkomprimiert/doppelt) | ≤ 1.400 MB | **673,65 MB** | PASS |
| **Geschätztes Build-GPU-VRAM (BC7/BC5 + Mips)** | **≤ 600–800 MB (RTX 3070)** | **336,82 MB** | **PASS (50 %+ Headroom)** |
| Statische Renderer / Dreiecke (Szene gesamt) | GPU-Instancing + Static Batching + Culling | **27.259 Renderer · 13,97 Mio. Tris** (shared FBX, 34 MB Szene) | PASS |

---

## 2. Verifikation aller Test- & Qualitäts-Gates

| Gate / Test-Suite | Ergebnis | Details |
|---|---|---|
| `python Tools/WorldGen/tests/test_worldgen.py -v` | **15 / 15 PASS** | Inkl. Single-Owner-Check (`build_vehicles_v3.py`, `build_streetscape_details_v3.py`, `build_interior_props_v3.py` gelöscht & geblacklistet), 17/17 Map01-CAD-Grundrisse, Kataster-Bündigkeit & `sector_02_altstadt` |
| `dotnet test Tests.Headless/ZSE.Core.Simulation.Tests.csproj` | **242 / 242 PASS** | 0 Fehler, 0 Warnings |
| Unity EditMode (`Map01_Lindenstrasse` v4 + `Map02_Altstadt` + Core/Weapons) | **237 / 237 PASS** | Inkl. neuem `PlayableMap01_PipelineV4_FullComplianceAudit`, geschlossenem `CheckI`-Wand-Clipping-Blindspot, `CheckA`–`CheckN` auf **beiden** Maps grün |
| Unity PlayMode (Full Suite + gezielter Regressions-Re-Run) | **152 / 152 PASS** | Inkl. `Map01` & `Map02` NavMesh-Paths, 25 `BuildingEnemySpawnZone`s, `Bug017` Toten-Bodenkontakt, `Bug029`, `Bug042`/`043`, Day/Night & Flashlight |
| `unity command console status` (nach Kompilierung & Szene) | **0 Errors / 0 Warnings** | 100 % saubere Compilation (`ZSE_EnvironmentPBR.shader` v2 + `WorldCompilerEditor.cs` + Tests) |
| Tabu-Check (`build_vegetation_v3.py`, `V3/Vegetation/`, `ZSE_FoliageWind.shader`, `build_suburb_buildings_v3.py`, `sector_02_altstadt`) | **0 Diff-Zeilen** | 100 % unangetastet |

---

## 3. 5-Kategorien-Bugfix-Sweep — Ehrlicher Abnahme-Status

1. **Basis-, Horizont-, Lighting- & Anti-Clutter-Bugs:**
   - ✅ Bodenperspektive komplett durch 74 m breiten, +15,5 m hohen bewaldeten Randhügel-Gürtel + 4 Straßenend-Portale geschlossen; 0 `PoiBorder_*`, 0 lose Wiesen-Boxen/Container, 0 ungeprüfte `Decal_Meadow*`.
   - ✅ 0 schwebende oder kollidierende Props/Fahrzeuge über alle 3.787 Objekte (`ZeroCollisionZeroFloatAndGrassOnlyRealismAudit` = 0 Violations).
   - ℹ️ *Ehrlicher Hinweis:* In extremer 90m-Vogelperspektive (`01_overview_horizon_nw.png`) sieht man hinter dem fernen Randhügel-Kamm noch einen schmalen Streifen der dunklen Skybox-Unterhälfte — aus Spieler-Perspektive (`y ≈ 1,7 m`, Shots 03–10 & 15) ist der Horizont vollständig blickdicht geschlossen.
2. **Innenraum-Bugs:**
   - ✅ 0 Nacht-Lichtlecks (`12_poi_interior_night_flashlight.png`: enge zentrierte POI-Notlichter `range ≤ 8,5 m`, 0 Wohnhaus-Dauerlichter, klare tief eingelassene Fenster + zerbrochene/vernagelte Varianten).
   - ✅ 0 Z-Fighting (einteilige Wand-Shells + verdecktes `SeamBaffle`).
   - ✅ 0 Möbel-/Wand-/Tür-/Loot-Clipping über alle 72 Gebäude (`CheckE`, `CheckG`, `CheckH`, `CheckI` mit geschlossenem `ExtWall_`/`IntWall_`-Blindspot = 0 Violations).
3. **Straßen-, Gehweg-, Einfahrt-, Hof- & Kreuzungs-Bugs (inkl. Visual-Polish-Pass):**
   - ✅ 0 Concrete-Splat-Bluten auf Asphalt (`CheckC` = 0 Violations) & 0 verschwommene Concrete-Halos rund um Wohnhäuser (reines Spätherbst-Gras bis ans Fundament + scharfe granit-eingefasste 3D-Gartenterrassen `Terraces_Pavers_3D` an Terrassen-/Gartentüren).
   - ✅ Nahtlose `PavedZone_Access_*_3D`-Zufahrten, `Alleys_3D` (`r_nordgasse_apotheke`), alle 8 `PavedZone_*_3D` (inkl. `pz_werkstatt_yard_nord`), `Sidewalks_AllRoads_3D` & `side_street`-Einmündungen messerscharf an die exakten Fahrbahnkanten geclippt (**0,00 m** Überlapp in höherrangige Fahrbahnen; abgesichert durch neuen EditMode-Check #9 über **71.272 Dreiecke / 16 Flächen-Meshes → 0 Violations**).
   - ✅ Eigene 2K-Hofmaterialien statt Gehwegplatten: deutsches Fischgrät-Verbundpflaster (`Mat_V4_Courtyard_InterlockPavers`) für Apotheke/Arztpraxis/Garagenhof/Trafo, verwitterte Industriebeton-Platten (`Mat_V4_Yard_ConcreteIndustrial`) für Checkpoint/Werkstatt Süd, rissiger Asphalt (`Mat_V4_Asphalt_Cracked`) für Nahkauf/Werkstatt Nord.
   - ✅ Alle 8 Höfe/Plätze & alle 4 Evakuierungs-Staus massiv verdichtet (**93 Fahrzeuge** inkl. 7 Autos pro Stau, 5 bepflanzte Granit-Pflanzinseln mit Birken, 6 Nahkauf-Parkplatzlampen, Einkaufswagen, Container, Reifenstapel, Ölfässer, Paletten).
4. **Gebäude-, Hang-, Sockel- & Dach-Bugs:**
   - ✅ 0 im Hang versunkene Gebäude, 0 schwebende Sockel/Eingangsstufen (`FoundationPlinth_Mesh` bis `minFootprintTerrainY - 1,40 m` + `Mod_EntranceSteps_2m.fbx`, `CheckJ` = 0 Violations).
   - ✅ Alle 4 Treppenrichtungen (`E/W/N/S`) und `"0"`-Tile-L-Form-Ausschnitte inkl. wasserdichter Manifold-Dächer (`CheckL` = 0 Violations).
5. **Kollisions- & NavMesh-Bugs:**
   - ✅ 0 grobe Gesamt-AABB-`BoxCollider` an Bushaltestellen, Triage-Zelten, Carports, Vordächern & Zelten; offene Gartentore begehbar; 0 Dach-NavMesh-Inseln (`CheckM` = 0); 10/10 POIs + 62/62 Wohnhäuser auf `0,08 m` NavMesh erreichbar; `Bug017` Toten-Bodenkontakt grün.

---

## 4. Showcase-Galerie (`Docs/Art/PipelineV4/`, 16 Shots @ 1920×1080)

| # | Datei | Motiv / Prüf-Fokus |
|---:|---|---|
| 01 | `01_overview_horizon_nw.png` | Makro-Überblick (organisches Straßennetz, 72 Gebäude, Waldrand) |
| 02 | `02_overview_main_axis.png` | Ortskern: Nahkauf-Parkplatz mit Birken-Pflanzinseln, Apotheke-Fischgrätplatz, dichte 2-Spur-Staus, saubere Gärten |
| 03 | `03_linden_apotheke_crossroads.png` | Hauptkreuzung, rissiger Asphalt, saubere Zufahrts-Absenkungen, Linden-Apotheke, RTW & Lieferwagen |
| 04 | `04_evac_traffic_jam_linden.png` | Dichter 7-Auto-Evakuierungsstau auf 2 Spuren (offene Türen/Heckklappe, Koffer, Kartons, Warnbaken, Laub) |
| 05 | `05_checkpoint_quarantine_triage.png` | Süd-Checkpoint auf Industriebeton-Platten: Polizei-Transporter, Triage-Zelt, RTW, Bauzaun, Flutlicht, Generator |
| 06 | `06_nahkauf_parking_commercial.png` | Nahkauf-Kundenparkplatz: nahtlose Asphalt-Zufahrt, Birken-Pflanzinseln, 10+ Autos, Einkaufswagen, 6 Laternen |
| 07 | `07_werkstatt_yard_east.png` | Ost-Gewerbehof & KFZ-Werkstatt: offener Hatchback, Limousine, Lieferwagen, Ölfässer, Reifenstapel, Flutlicht, Paletten |
| 08 | `08_residential_street_yards.png` | Geschwungene Wohnstraße mit sauberen Rasen-Vorgärten (0 Concrete-Halo), Einfahrten, Mülltonnen-Garagen & Zäunen |
| 09 | `09_vehicle_monocoque_closeup.png` | Nahaufnahme der Zero-Overlap-Monocoque-Fahrzeuge, EU-Kennzeichen, Glasscherben & Herbstlaub |
| 10 | `10_facade_weathering_ivy_closeup.png` | Nahaufnahme: deutsches Fischgrät-Hofpflaster (`T_V4_Courtyard_InterlockPavers`), Klinker, Fahrradständer & RTW |
| 11 | `11_poi_interior_day.png` | POI-Innenraum bei Tag (Linden-Apotheke: abblätternde Tapete, Deckenleuchte, Pinnwand, Flaschen/Dosen, Regale) |
| 12 | `12_poi_interior_night_flashlight.png` | POI-Innenraum bei Nacht mit Taschenlampen-Kegel & engem Notlicht (0 Außen-Lichtleaks) |
| 13 | `13_walkable_house_interior_a.png` | Betretbares Wohnhaus A (Holzdielen, abblätternde Tapete, Esstisch, Pinnwand, angelehnte Türen) |
| 14 | `14_walkable_house_interior_b.png` | Betretbares Wohnhaus B (Doppelhaus-Durchblick auf Esstisch, Deckenleuchte & Fenster zur Wohnstraße) |
| 15 | `15_park_survivor_camp.png` | Verlassenes Überlebenden-Feldcamp im Lindenpark NW (Kuppelzelt, Ölfässer, Picknicktisch, Holzunterstand) |
| 16 | `16_residential_backyard_terrace.png` | Wohnhaus-Hinterhof: scharfe granit-eingefasste 3D-Terrasse an Gartentür direkt auf sauberem Gras (0 Halo!) |
