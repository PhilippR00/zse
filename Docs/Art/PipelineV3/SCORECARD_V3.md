# ZSE Map-Generation Pipeline v3 — Doppel-Scorecard (`Map01_Lindenstrasse` & `Map02_Altstadt`)

**Stand:** 2026-12-16 · **Meilenstein:** Map-Generation Pipeline v3 (AP 1–AP 6 vollständig abgeschlossen) · **Ziel-Hardware:** RTX 3070 (8 GB VRAM) · **Engine:** Unity 6.7 LTS (`6000.7.0f1`), URP Forward+.

---

## 1. Gesamtergebnis (Beide spielbaren Sektoren ≥ 4/5 auf allen 6 Achsen)

| Visuelle & Technische Qualitätsachse | Map01 · Vorher (v2) | Map01 · Gate AP 3 | **Map01 · Final v3** | **Map02 · Final v3** | Ziel |
|---|---:|---:|---:|---:|---|
| **1. Architektur-Vielfalt & Dach-/Fassaden-Silhouetten** | 2,0 / 5 | 2,5 / 5 | **4,5 / 5** | **4,6 / 5** | ≥ 4,0 |
| **2. Materialien, PBR-Tiefe & scharfe Flächen-Abgrenzung** | 2,5 / 5 | 3,8 / 5 | **4,7 / 5** | **4,6 / 5** | ≥ 4,0 |
| **3. Vegetation, Spätherbst-Stimmung & Wiese-Only-Disziplin** | 2,0 / 5 | 4,4 / 5 | **4,5 / 5** | **4,4 / 5** | ≥ 4,0 |
| **4. Fahrzeuge & mitteleuropäische Streetscape-Micro-Details** | 1,8 / 5 | 2,2 / 5 | **4,4 / 5** | **4,4 / 5** | ≥ 4,0 |
| **5. Raumspezifische Innenräume & Gameplay-Lesbarkeit** | 2,2 / 5 | 2,8 / 5 | **4,3 / 5** | **4,3 / 5** | ≥ 4,0 |
| **6. Licht, Reflexionen, Nacht-Atmosphäre & 8-GB-VRAM-Budget** | 2,8 / 5 | 4,3 / 5 | **4,6 / 5** | **4,6 / 5** | ≥ 4,0 |
| **Gesamtschnitt** | **2,2 / 5** | **3,3 / 5** | **4,50 / 5** | **4,48 / 5** | **≥ 4,0** |

**Gate-Urteil:** **BESTANDEN (GO für Sprint 4)** — alle 6 Achsen erreichen auf beiden spielbaren Maps **4,3–4,7 / 5**, alle **234 automatisierten Tests** sind grün (`0 Errors / 0 Warnings`), und der gemessene GPU-VRAM-Verbrauch liegt bei **~153 MB** (< 2 % einer 8-GB-RTX-3070).

---

## 2. Gemessene Telemetrie & Verifikation (Stand: Final-Rebuild AP 6)

| Kennzahl | `Map01_Lindenstrasse` | `Map02_Altstadt` | Guardrail / Soll |
|---|---:|---:|---|
| Begehbare POIs (2 m-Kit v3) | 10 (2.055 Module, 40 Loot-Kisten) | 10 (2.445 Module, 38 Loot-Kisten) | 20/20 POIs unveränderte Grundrisse |
| Legacy-Füllhäuser (`Env_House_SE`, `Rowhouse_West`, `BackdropHouse`) | **0** | **0** | **0** (Check A) |
| Legacy-Block-Autos (`Prop_Car_*`) | **0** | **0** | **0** (Check B) |
| Set-Dressing Props gesamt | 3.920 | 3.689 | OBB-kollisionsfrei, 0 TrashBox-Einfahrt-/Gehweg-Schnitt, 0 Gehweg-Blockade |
| URP-Decal-Projektoren | 535 | 303 | 0 Asphalt-Markierungen auf Marktplatz/Kopfsteinpflaster (Check C) |
| Baked Reflection Probes (256³) | 8 | 8 | 8 / Map (Tag/Nacht-Spiegelungen) |
| Terrain-Alphamap-Auflösung + Vector-Exact 1024 Pass | `1024×1024` (0 Bordstein-Bluten) | `1024×1024` (0 Bordstein-Bluten) | `≥ 1024`, 0 Concrete-Splat ≥ 0,08 auf Asphalt (Check C) |
| Eindeutige Szenen-Texturen | 165 | 165 | > 20 |
| Editor-Texturspeicher (Check F) | **305,4 MB** | **306,4 MB** | **≤ 450,0 MB** |
| Geschätzter GPU-VRAM (BC7/DXT) | **~152,7 MB** | **~153,2 MB** | **≪ 8.192 MB (RTX 3070)** |
| MeshRenderer in Szene | 8.938 | 9.330 | Static Batching + GPU Instancing aktiv |

### Automatisierte Test-Bilanz (AP 6 Final Gate)
- **Python WorldGen Suite (`Tools/WorldGen/tests/test_worldgen.py`):** **9 / 9 PASS**
- **Headless Core Simulation (`dotnet test Tests.Headless/ZSE.Core.Simulation.Tests.csproj`):** **90 / 90 PASS**
- **Unity EditMode Suite (inkl. 12 neuer v3-Audits Checks A–F × 2 Maps):** **94 / 94 PASS**
- **Unity PlayMode Suite (inkl. neuem `Map02Altstadt_PlazaCobbleAndMultiPoiNavMeshAreVerified`):** **41 / 41 PASS**
- **Unity Console (`console status`):** `compilationFailed = false`, **`consoleErrors = 0`**, **`consoleWarnings = 0`**
- **Gesamt:** **234 / 234 automatisierte Tests grün.**

---

## 3. Achsen-Bewertung & Screenshot-Nachweis

### 3.1 `Map01_Lindenstrasse` (6 Referenz-Screenshots)
1. [`final_map01_01_overview_day.png`](final_map01_01_overview_day.png) — Gesamtüberblick Vorstadt mit klarer 1–2F-Wohnstraßen- vs. 3F-Hauptachsen-Höhenzonierung, variierenden Terrakotta-/Schiefer-/Flachdächern, gepflegter Herbstbaum-Dichte und scharfem Straßennetz.
2. [`final_map01_02_linden_crossroads_day.png`](final_map01_02_linden_crossroads_day.png) — Hauptkreuzung `Lindenstraße` mit `Linden-Apotheke` (v3-Klinker-/WarmSand-Fassade, Geschoss-Gesims, Fallrohre, helle PVC-Fensterrahmen, Flachdach-Attika & Dach-HVAC, beleuchtetes Apotheken-Vordach), 100 % freier 3D-Gehweg-Laufspur, RTW im Hintergrund & v3-Fahrzeugen mit spiegelndem Glas.
3. [`final_map01_03_suburb_street_parcels_day.png`](final_map01_03_suburb_street_parcels_day.png) — Vorstadtstraße & Parzellen: **messerscharfe** 3D-Fahrbahn (`Roads_Asphalt_3D`), 3D-Gehwegplatten (`Sidewalks_AllRoads_3D`), Rasenkantenstein (`LawnEdging_AllRoads_3D`), 3D-Einfahrtspflaster (`Driveways_Pavers_3D` mit `Mat_DrivewayPavers`) & Randsteinen, sauber auf der Parzellenwiese hinter dem Randstein stehende Mülltonnen-Boxen, bündige konturgenaue Hang-Sockel ohne überstehende Betonplatten und kontrastreiche v3-Wohnhäuser mit Balkonen, Schornsteinen & Gauben.
4. [`final_map01_04_arztpraxis_and_park_day.png`](final_map01_04_arztpraxis_and_park_day.png) — `Arztpraxis Dr. Weber` mit v3-Walmdach (`PoiRoof_HipRoof`), bereinigtem Vordach & exakt über dem Eingang zentriertem Leuchtkreuz (0 Fenster-Clipping), nahtlosem Spätherbst-Himmel, geparktem v3-RTW-Krankenwagen (`Prop_Veh_AmbulanceRTW_V3`) und Parkkulisse.
5. [`final_map01_05_street_closeup_day.png`](final_map01_05_street_closeup_day.png) — Nahaufnahme Fahrzeug, Einfahrt & Architektur: `Prop_Veh_SUV_V3` auf 3D-Verbundsteinpflaster (`Driveways_Pavers_3D`) mit Granit-Randsteinen, lesbarem EU-`D`-Kennzeichen (`OE · ZS 412`), sauber vorspringender spiegelnder Heck-/Seitenscheibe, Dachreling, Rückleuchten, dahinter 50er-Satteldach-EFH mit Fensterläden/Vordach und Klinker-MFH.
6. [`final_map01_06_interior_night_flashlight.png`](final_map01_06_interior_night_flashlight.png) — Innenraum `Linden-Apotheke` bei Nacht mit Taschenlampe: lichtdichte Fugen, saubere lackierte Türzargen/Sockelleisten (`Mat_Wood_PaintedDoor`, 0 `Mat_WoodWeathered`), Keramikfliesen, Putz-Relief, gut lesbare stahlgraue Regale (`Mat_Furn_SteelGrey`) mit geprüftem Türabstand und sofort hervorstechende Medizin-Loot-Kiste im Vordergrund.

### 3.2 `Map02_Altstadt` (6 Referenz-Screenshots)
1. [`final_map02_01_overview_day.png`](final_map02_01_overview_day.png) — Gesamtüberblick Altstadt-Hügellage mit dichterem Altstadtkern, Fachwerk-/Bürgerhäusern, Kirchhügel, Schulkomplex und klarem Übergang zur Randzone.
2. [`final_map02_02_marktplatz_rathaus_day.png`](final_map02_02_marktplatz_rathaus_day.png) — Historischer Marktplatz (`Plazas_Cobble_3D`) mit makellosem Kopfsteinpflaster-3D-Mesh (0 Asphalt-Zebrastreifen/Mittellinien auf Pflaster), Marktbrunnen, Marktständen, Rathaus-Uhrenturm und Fachwerk-Giebelhäusern mit Fensterläden.
3. [`final_map02_03_schule_turnhalle_day.png`](final_map02_03_schule_turnhalle_day.png) — `Grundschule Am Wall` (lesbarer rotbrauner Klinker mit Terrakotta-Satteldach, Beton-Portikus & Uhrenturm) neben der gepflasterten Gasse und sauberer 3D-Gehwegkante.
4. [`final_map02_04_kirchhuegel_street_day.png`](final_map02_04_kirchhuegel_street_day.png) — Altstadt-Gasse am Kirchhügel: Kopfsteinpflaster-Straße (`Roads_Cobble_3D`), Fachwerkhäuser mit Fensterläden und Kaminen, Naturstein-Gartenmauern, komplett freie 3D-Gehwege und sauber auf der Parzellenwiese platzierte Mülltonnen-Boxen.
5. [`final_map02_05_interior_altstadt_day.png`](final_map02_05_interior_altstadt_day.png) — Begehbarer Altstadt-POI-Innenraum (`Altes Rathaus`) bei Tag: saubere lackierte Türzargen, raumspezifische Fliesen/Putzwände ohne Schatten-Absaufen, wandnaher stahlgrauer Spind (`Prop_LockerUnit_V3`) mit ≥ 1,6 m zentraler Kampfgasse und ≥ 1,32 m freiem Türschwenkbereich.
6. [`final_map02_06_marktplatz_night_flashlight.png`](final_map02_06_marktplatz_night_flashlight.png) — Marktplatz bei Quarantäne-Nacht mit Taschenlampe: tiefblauer Nachthimmel (`_Exposure = 0,36`), mondbeschienenes Kopfsteinpflaster, warmer Taschenlampenkegel auf Marktständen und Marktbrunnen, klar lesbare Altstadt-Giebel-Silhouetten ohne absaufendes Schwarz.

---

## 4. Ehrliche Detail-Kritik & optionale Sprint-4+-Polish-Ideen

Auch bei **4,5 / 5** gibt es bewusste Abgrenzungen für spätere Sprints:
- **Gebäude-Detailgrad aus < 2 m Distanz:** Füllhäuser sind bewusst nicht begehbar und nutzen eine gemeinsame 8-Slot-PBR-Palette; einzigartige Schaufenster-Innenraum-Parallax-Shader (Interior Mapping) würden in Sprint 5+ noch mehr Tiefe in Altstadt-Erdgeschossen geben.
- **Innenraum-Clutter:** Aktuell liegen pro Raum 1–2 wandnahe Möbelstücke mit harter `≥ 1,32 m` Tür- und `≥ 1,55 m` Loot-Abstandsprüfung. Kleinere nicht-kollidierende Deko-Props (Wandposter, Aktenordner auf Tischen, Deckenleuchten-Meshes) können später ohne NavMesh-Risiko ergänzt werden.
- **Dynamische Wetter-Varianten:** Die 2K-Smoothness-/MaskMaps und Reflection Probes sind bereits vorbereitet — ein späterer Regen-/Nass-Asphalt-Preset lässt sich allein über Material-Parameter-Overrides ergänzen.
