# ZSE — Map-Generation Pipeline v4 (Master-Plan & Diagnose · Pilot `Map01_Lindenstrasse`)

Stand: 2026-12-21 · **Branch:** `feat/map-pipeline-v4-lindenstrasse` · **Worktree:** `M:\ZSE-Worktrees\feat-map-pipeline-v4-lindenstrasse` · **Ziel-Hardware:** RTX 3070 (8 GB VRAM), Unity 6.7 LTS (`6000.7.0f1`) URP Forward+.

> **Pilot-Scope & Guardrail:** Alle v4-Systeme (JSON-Schema, Terrain-Generator, Archetyp-Instanziierung, Blender-5.0-Cycles-Assets, `ZSE/EnvironmentPBR` v2, Storytelling-Vignetten, Bugfix-Sweep) werden generisch für alle ZSE-Sektoren gebaut und in diesem Feature ausschließlich auf **`Map01_Lindenstrasse`** (`sector_01_lindenstrasse`) angewendet. **`Map02_Altstadt`** bleibt vollständig unangetastet spielbar; alle bestehenden `Map02`-Tests bleiben grün. **`Tools/Blender/build_vegetation_v3.py`** und `ZSE_FoliageWind.shader` bleiben 100 % unverändert.

---

## 1. Phase-0-Diagnose: Konkrete Bug-Quellen der 5 Bug-Kategorien (Ist-Stand v3)

### Kategorie 1 — Basis-, Horizont-, Lighting- & Anti-Clutter-Bugs
1. **Harte Kartenrand-/Skybox-Kante:** `BuildSectorTerrain` (`WorldCompilerEditor.cs` L1357–1453) erzeugt nur das `600×600 m` Terrain + einen dünnen `PerimeterForestTree`-Ring ohne ausreichende Höhenkante (`perimeterHills.heightMeters = 8.5 m`, `bandWidth = 56 m`). Bei `farClipPlane = 650 m` sieht man die abgeschnittene Terrain-Platte vor leerer Skybox-Fläche.
   - **v4-Fix:** Verstärkte `perimeterHills` (`bandWidth = 74 m`, `height = 15.5 m`, `roughness = 0.55`), blickdichter v3-Waldgürtel auf dem gesamten Randhügel-Kamm (`0..64 m` / `536..600 m`) + glaubwürdige Sperranlagen/Tunnel-Portale an allen Straßenenden + abgestimmter Spätherbst-Horizontnebel.
2. **Lose Mauern & unzusammenhängender Wiesen-Clutter:** `PopulateWorldV2Environment` setzt 4 isolierte `PoiBorder`-Mauerstücke an POI-Ecken (L4979–4990), lose `IndFence`/`IndPallet`/`InfillContainer`/`BlockShed` auf offenen Wiesen (L5034–5133) und 95 zufällige `Decal_Meadow*` ohne Splat-/OBB-Check (L9284–9355). `Decal_QuarantineStencil` nutzt fixe Welt-Offsets ohne `rotationY`.
   - **v4-Fix:** Strikte Entfernung aller zusammenhanglosen Einzel-Props auf `Map01`. Jedes platzierte Objekt gehört eindeutig zu einer Parzelle, einer Straße, einer `pavedZone` oder einer definierten `storytellingVignette`.
3. **Flaches Lighting & zu wenige Interior-Probes:** `PopulateReflectionProbesAndInteriorVolumes` (L9360–9485) begrenzt Interior-Probes hart auf `< 3` (`tier == "main"`), ignoriert `rotationY` auf `InteriorVolume` BoxCollidern und lässt Neben-POIs sowie künftige Wohnhäuser mit Außen-Sky-Reflexionen stehen.
   - **v4-Fix:** Rotierte `InteriorVolume`s, dedizierte gedämpfte Innenraum-Reflection-Probe-Abdeckung, ausgewogenes Spätherbst-Tag- & tiefes Quarantäne-Nacht-Lighting.

### Kategorie 2 — Innenraum-Bugs (Licht-Leaks, Z-Fighting, Clipping, Spärlichkeit)
1. **Licht-Leaks bei Nacht:** `CompileBuilding` (L2198–2217) platziert schattenlose `Point` Lights (`range = 11–12 m`, `shadows = None`) an fixen lokalen Positionen, die durch Wände/Fenster nach außen bluten; `Mod_Wall_Ext_Window_*` hat keine Glasscheiben.
   - **v4-Fix:** Gedämpfte, raumzentrierte, enge Notlichter nur wo sinnvoll (mit angepasster Reichweite innerhalb des Raums), echte tief eingelassene Fensterrahmen mit Glas-/Zerbrochen-/Vernagelt-Varianten und lichtdichten Überlappungen ohne Koplanar-Z-Fighting.
2. **Z-Fighting in 2 m-Modulen:** `build_modular_kit_suburb.py` (L180–265) nutzt koplanare Überlappungen (`ov = 0.04 m`) auf Böden (`Mod_Floor_2x2`), Decken (`Mod_Ceiling_2x2`) und Außenwänden (`ExtSkin`/`IntSkin`/`ExtHdr`).
   - **v4-Fix:** Saubere, nicht-koplanare Fugen/Tiefenstaffelung (`±0.002–0.004 m` bzw. echte bündige Gehrungen) im überarbeiteten Architektur-Kit v4.
3. **Blindspot in `MapRealismAuditTests.CheckI` & Spärlichkeit:** `CheckI` (L1661) suchte nach `Wall_*`, obwohl der Compiler `ExtWall_`/`IntWall_` benennt — echte Wand-Clips blieben unentdeckt! Gleichzeitig begrenzt `PopulateSafeGenericInteriorProps` (L3020) Räume auf 1–2 Möbelstücke und ignoriert kleine Räume/Flure komplett.
   - **v4-Fix:** Audit-Blindspot beheben (`ExtWall_`/`IntWall_`); Möblierung auf raumtypische Ensembles + nicht-kollidierenden Apokalypse-Detail-Clutter (Papiere, Kartons, Flaschen, Scherben, Deckenleuchten, Wandposter, Grime-Decals) erweitern unter strikter Wahrung von `≥ 1,32 m` Türfreiheit & `≥ 1,6 m` Kampfgassen.

### Kategorie 3 — Straßen-, Gehweg-, Einfahrt- & Kreuzungs-Bugs
1. **Kurven-/Knick-Defekte in `BuildSharpSurfaceMeshes` & `BuildCurbsMeshForRoads`:**
   - `SampleContinuousRoadPolyline` (L5754–5804) skaliert Miter-Vektoren nicht mit `1 / cos(θ/2)`, wodurch Straßen an Knicken schmaler werden und 3D-Gehwege in Innenkurven falten/überlappen.
   - `BuildCurbsMeshForRoads` (L5472) überspringt Segmente `< 4 m`, und `PopulateWorldV2Environment` (L3987/L4425) überspringt Segmente `< 24 m`/`< 20 m`.
   - `BuildSharpSurfaceMeshes` (L5822) staffelt Kreuzungs-Y hart per `mainIdx % 3 * 0.005f`, sodass Skirts durch kreuzende Fahrbahnen stechen.
   - **v4-Fix:** Echte Miter-Skalierung (geclampt) + glatte Kurven-Sampling-Geometrie, Arc-Length-basierte Streetscape-Platzierung entlang ganzer Polylines, saubere Kreuzungs-Aprons ohne Z-Fighting, generische `pavedZones` (Parkplätze/Vorplätze/Lieferzonen) direkt an Straßen angebunden, `0` Concrete-Splat auf Asphalt.

### Kategorie 4 — Gebäude-, Hang-, Sockel- & Dach-Bugs
1. **Begehbare Gebäude am Hang ohne Sockel:** `CompileBuilding` (L1630–1632) setzt `baseY = terrain.SampleHeight(center) + 0.04f` ohne Hang-Sockel (Plinth) und ohne `maxFootprintTerrainY`.
   - **v4-Fix:** Alle begehbaren Gebäude auf `Map01` (10 POIs **und** alle 36 Wohn-/Garagen-/Schuppen-Instanzen) stehen explizit in `world_master.json`, erhalten in `generate_terrain.py` millimeter-ebene Flat-Pads (`Δ ≤ 0.05 m`) **plus** einen bündigen Fundament-Sockel (`Skirt`) und wasserdichte Manifold-Dächer mit korrekten Außen-Normalen.
2. **Fehlende Instanz-Variation & Spiegelung:** `CompileBuilding` unterstützt bisher weder Instanz-Overrides (`instanceId`, `center`, `rotationY`, `paletteId`, `damageLevel`, `clutterSeed`) noch `mirrorX`/`mirrorZ`.
   - **v4-Fix:** Generische `CompileWalkableBuildingInstance(...)`-Architektur für beliebige POIs & Archetyp-Instanzen mit deterministischer Spiegelung, Material-Palette, Schadens-/Vernagelungs-Grad und eigenem Clutter-Seed.

### Kategorie 5 — Kollisions-, NavMesh- & Performance-Bugs
1. **Unsichtbare Wände durch Gesamt-AABB-`BoxCollider`:** `SpawnModule` (L9922–9952) legt um Nicht-Modul-FBXs einen einzigen großen `BoxCollider`, was in L-Nischen, Carports, Bushaltestellen und Vordächern unsichtbare Wände erzeugt.
   - **v4-Fix:** Saubere dedizierte Collider (präzise `MeshCollider` bzw. Sub-Collider für offene Strukturen wie Carports, Bushaltestellen, Tore, Vordächer).
2. **Walkable NavMesh-Inseln auf Dächern:** `Mod_RoofSlab_2x2` (L2063) hatte keinen `NavMeshModifier (Not Walkable)`.
   - **v4-Fix:** Alle Dachplatten/Dächer erhalten `MarkNotWalkableNavMeshModifier`; `NavMeshSurface` (`voxelSize = 0.08f`, `tileSize = 256`) wird über **alle** 10 POIs + alle begehbaren Wohn-Archetypen inkl. Treppen & offener Gartentore gebacken und per Stichproben-Audit verifiziert.
3. **Draw-Calls & Streaming bei ~46 begehbaren Häusern:** `ApplyDistanceCullingAndShadowDiscipline` ignorierte bisher `Buildings/Compiled_*`, und jedes 2 m-Modul war ein einzelnes statisches GameObject.
   - **v4-Fix:** Pro-Material-Mesh-Combining für statische Gebäudehüllen (bei intakten Einzel-Türen, Loot-Kisten & NavMesh-Collidern) + Distance-Culling/LODGroups für Interior-Clutter + bestehendes `PoiStreamingPlanner`-Distanz-Streaming für alle POI- & Wohn-Archetyp-`BuildingEnemySpawnZone`s.

---

## 2. Makro-Welt & 100 % Betretbare Architektur (`sector_01_lindenstrasse` v4)

### 2.1 Organischer Umbau (600×600 m · 1:1 nach Nano-Banana-Taktikkarte v4)
- **Kartenrand-Verschluss:** 74 m breiter Randhügel-Gürtel (+15,5 m Höhe) + dichter v3-Waldsaum rundum (`forest_edge`) + Quarantäne-Sperren/Tunnel-Portale an allen 4 Straßenenden.
- **Organisches Straßennetz (14 zusammenhängende Straßen/Wege, kein 90°-Schachbrett):**
  - Geschwungene Hauptachsen `Lindenstraße` (N–S) und `Bunkerstraße / Gewerbeallee` (W–O mit sanften S-Kurven im Wald).
  - Gerundete Nordwest-/Nordost-Ringbögen (`Eichenweg West`, `Industriering Ost`, `Sperrlinie Süd`).
  - **4 Wohn-Stichstraßen / Sackgassen:** `Birkenweg` (gebogene NW-Waldsackgasse), `Kastanienweg` (SW-Wohnblock), `Ackerweg` (SO-Wohnblock), `Waldring Südost` (SO-Waldschleife unterhalb des Gewerbehofs).
  - Geschwungene `Apotheken-Lieferbucht` & **4 geschwungene Park-Kieswege** durch den Lindenpark.
- **0 nackte Wiesen um POIs (8 `pavedZones`):**
  1. `pz_nahkauf_parkplatz`: Großer asphaltierter Kundenparkplatz (`40×30 m`) direkt westlich neben Nahkauf.
  2. `pz_apotheke_vorplatz`: Gepflasterter Eck-Vorplatz & Parkbucht im Bogen hinter der Linden-Apotheke.
  3. `pz_arztpraxis_vorplatz`: Gepflasterter Praxis-Vorplatz & Patienten-/RTW-Stellplatz vor Arztpraxis Dr. Weber.
  4. `pz_werkstatt_hof_nord` & `pz_werkstatt_hof_sued`: Geschlossener Ost-Gewerbehof nördlich (`52×62 m`) & südlich (`44×42 m`) der Ost-Ausfahrt.
  5. `pz_checkpoint_triage`: Betonierter Quarantäne- & Triage-Vorplatz vor der Sanitätsstation Süd.
  6. `pz_garagenhof_vorplatz` & `pz_trafo_hof`: Gepflasterte Betriebshöfe an Garagenhof SW und Trafo-Station NO.

### 2.2 Alle 10 POIs + 7 Begehbare Wohn-/Garagen-/Schuppen-Archetypen (0 Fake-Füllhäuser!)
- **10 einzigartige POIs** (4 Haupt-POIs: `Linden-Apotheke`, `Nahkauf-Supermarkt`, `Arztpraxis Dr. Weber`, `KFZ-Werkstatt`; 6 Neben-POIs: `Klinker-Reihenhaus West`, `Einfamilienhaus am Park`, `Garagenhof Südwest`, `Sanitätsstation Checkpoint`, `Sperr-Wachposten Südost`, `Trafo- & Lagerhaus Nordost`).
- **7 validierte, vollständig begehbare Archetypen** (`buildings/archetypes/building_archetype_*.json`):
  | Archetyp-ID | Maße (Grid) | Geschosse | Dach | Rolle / Haushalts-Loot & Überraschungs-Zombies |
  |---|---:|---:|---|---|
  | `arch_efh_satteldach_a` | 12×10 m (`6×5`) | 2G | Satteldach | Klassisches Vorstadt-EFH (Wohnen, Küche, Bad, 2 SZ, Arbeitsz.) · 1–2 Haushalts-Loot · 0–1 Zombie (30 %) |
  | `arch_efh_bungalow` | 12×10 m (`6×5`) | 1G | Walmdach | 70er-Bungalow (Wohn-/Essbereich, Küche, Bad, SZ) · 1–2 Haushalts-Loot · 0–1 Zombie (25 %) |
  | `arch_reihenhaus_2g` | 12×8 m (`6×4`) | 2G | Satteldach | Klinker-Reihenhaus (Diele, Küche, Stube, OG SZ/Bad/Kammer) · 1 Haushalts-Loot · 0–1 Zombie (25 %) |
  | `arch_doppelhaus` | 16×10 m (`8×5`) | 2G | Walmdach | Doppelhaus mit Plünderer-Durchbruch, 2 Hälften, 3 Eingänge · 2 Haushalts-Loot · 0–2 Zombies (35 %) |
  | `arch_mfh_eckhaus_2g` | 14×12 m (`7×6`) | 2G | Walmdach | MFH-Eckhaus an Hauptachsen (Eck-Laden/Büro + Wohnungen) · 2 Haushalts-Loot · 0–2 Zombies (35 %) |
  | `arch_garage_doppel` | 10×8 m (`5×4`) | 1G | Flachdach | Begehbare Doppelgarage + Werkbank-Kammer · 1 Werkzeug-Loot · 0–1 Zombie (20 %) |
  | `arch_gartenhaus_schuppen` | 8×6 m (`4×3`) | 1G | Pultdach | Begehbares Gartenhaus / Schuppen mit Vorrats-Alkoven · 0–1 Loot · 0–1 Zombie (15 %) |

- **Instanz-Anzahl auf `Map01`:** 10 POIs + **62 begehbare Archetyp-Instanzen** = **72 vollständig betretbare Gebäude**, **0 nicht-betretbare Füllhäuser** (mit Per-Material-Structural-Mesh-Combine pro Wohn-Archetyp für niedrigste Draw-Calls auf RTX 3070). Jede Instanz variiert deterministisch über Spiegelung (`mirrorX`/`mirrorZ`), Fassaden-/Dach-Palette, Akzente, Schadens-/Vernagelungs-Grad (`intact`/`cracked`/`boarded`) und `clutterSeed`.

### 2.3 Die 5 Storytelling-Vignetten-Kategorien (Datengetrieben, 0 Zufalls-Clutter)
1. **Evakuierungs-Staus & Quarantäne-Sperren:** Verkeilte Flucht-Staus auf Lindenstraße (Nord & Süd) und Bunkerstraße West (Autos mit offenen Kofferräumen/Türen, Koffer, Kisten), Polizei-/Militär-Straßensperren am Süd-Checkpoint und West-Zugang (Jersey-Barrieren, Sandsäcke, Bauzäune/Stacheldraht, Flutlicht-Masten, Notstrom-Generatoren).
2. **Triage & Medizin-Szenen:** Triage-Zelt + RTW-Krankenwagen + Tragen/Med-Kisten vor `Sanitätsstation Checkpoint` und `Arztpraxis Dr. Weber`.
3. **Echte Gewerbe- & POI-Umfelder:** Nahkauf-Parkplatz & Ladezone (Einkaufswagen, umgekippte Paletten, Müllcontainer), Apotheken-Vorplatz, KFZ-Werkstatt-Hof (Unfallwagen, Reifenstapel, Ölfässer, Werkbänke).
4. **Verwilderte Vorgärten & Hinterhöfe:** Jede Wohn-Parzelle hat geschlossene Einfriedung mit offenem Gartentor, Briefkasten, Mülltonnen, Carport/Garage, Gartenmöbel/Holzstapel und teils verbarrikadierte Eingänge.
5. **Überlebenden- & Plünderer-Spuren:** Verlassene Feld-Camps im Lindenpark NW und hinter dem Gewerbehof, Warn-Graffiti, Quarantäne-Aushänge, improvisierte Barrikaden & dezente Kampf-/Blutspuren an Hotspots.

---

## 3. Blender-5.0-Asset-Overhaul, Single-Owner-Mapping & PBR-Pipeline v4

### 3.1 Strikte Single-Owner-Matrix (`Tools/Blender/`)
Jede aktive `.fbx` gehört exakt **einem** Skript (`test_blender_builders_have_single_fbx_owner` grün!):

| Skript unter `Tools/Blender/` | Status in v4 | Verantwortete Assets |
|---|---|---|
| `blender_common.py` | Unverändert / erweitert (0 FBX) | Gemeinsame Geometrie-, Bevel(`profile=0.5`)-, UV- & Export-Helper |
| `env_v4_baker.py` *(NEU, 0 FBX)* | **NEU (exportfrei)** | Cycles-PBR-Baker analog `weapon_v2_baker.py` (Albedo, Normal, MaskMap RGBA: Metallic/AO/Curvature/Smoothness) |
| `build_vegetation_v3.py` | **100 % UNVERÄNDERT (TABU)** | Alle 7 v3-Bäume, Büsche, Gras, Farn |
| `build_suburb_buildings_v3.py` | **Temporär erhalten (nur `Map02`)** | 12 v3-Füllhäuser für `Map02_Altstadt` (0 Instanzen auf `Map01`!) |
| `build_vehicles_v4.py` *(ersetzt `build_vehicles_v3.py`)* | **NEU (Single-Owner-Ablösung)** | 8 europäische v4-Fahrzeuge (Hatchback, Kombi, Limousine, SUV, Lieferwagen, RTW-Krankenwagen, Polizei-/Quarantäne-Transporter + Unfall-/Offen-Varianten) mit geschwungenen Karosserien, Radkästen, 3D-Lichtern, sichtbarer Innenraum-Silhouette & Cycles-2K-PBR-Sets *(beinhaltet Map02-kompatible Export-Namen oder saubere Ablösung im selben Commit)* |
| `build_modular_kit_suburb.py` | **v4-Upgrade (Single-Owner)** | 2 m-Architektur-Kit mit tiefer Fensterlaibung, intakten/zerbrochenen/vernagelten Fenstern, echten Schaufenstern, profilierten Türzargen, Dachüberständen/Rinnen/Fallrohren/Kaminen/Gauben, Haustür-Podesten, 0 Z-Fighting |
| `build_hero_landmarks_sectors.py` | **v4-Upgrade (Single-Owner)** | Sektor-Wahrzeichen (Linden-Apotheke, Nahkauf, Arztpraxis, Werkstatt, Checkpoint, Exfil-Tunnel) + alle Map02-Landmarks erhalten |
| `build_streetscape_details_v3.py` → `build_streetscape_v4.py` | **v4-Neubau (Ablösung im selben Commit)** | Hochwertige Streetscape-, Quarantäne- & Gewerbe-Props (Bushaltestelle, StVO-Schilder, Briefkasten, Mülltonnen-Box, Fahrradständer, Absperrbaken, Einkaufswagen, Müllcontainer, Bauzaun/Stacheldraht, Flutlicht-Mast, Notstrom-Generator, Triage-Zelt, Trage, Ölfässer, Reifenstapel, Koffer/Flucht-Gepäck) auf Cycles-2K-Prop-Atlas |
| `build_interior_props_v3.py` → `build_interior_props_v4.py` | **v4-Neubau (Ablösung im selben Commit)** | Hochwertige Wohn-, Gewerbe- & Medizin-Möbel (Küchenzeile, Sofa+Tisch, Esstisch+Stühle, Kleiderschrank, Einzel-/Doppelbett, Apotheken-Tresen, Arzt-Liege, Werkbank, geplünderte/gekippte Regale, Spind, Aktenschrank, Schul-Möbel für Map02) + nicht-kollidierender Detail-Clutter (Papierstapel, Kartons, Flaschen, Deckenleuchten, Wandposter/Schilder) auf Cycles-2K-Interior-Atlas |
| `build_garden_and_fences.py` | **v4-Upgrade (Single-Owner)** | Hochwertige Zäune, Gartentore, Hecken, Mauern, Carports, Gartenmöbel, Holzstapel, Container, Parkbänke + **ergänzende Apokalypse-Dressing-Assets** (Asphalt-Riss-Unkraut-Cards, Wand-Efeu-/Ranken-Cards) |
| `build_gameplay_props.py` | **v4-Upgrade (Single-Owner)** | Hochwertige Loot-Kisten, Exfil-Wahrzeichen, Jersey-Barrieren, Sandsäcke, deutsche Straßenlaternen |
| `build_characters_rigged.py`, `build_weapons_v2.py`, `build_world_items.py`, `build_hub_bunker.py` | Unverändert | Charaktere, Waffen v2, World-Items, Hub-Bunker |

> **Map02-Schutzregel bei Asset-Upgrades:** Wenn `build_vehicles_v4.py`, `build_streetscape_v4.py` und `build_interior_props_v4.py` die v3-Skripte ablösen, bleiben die von `Map02_Altstadt` referenzierten FBX-Dateinamen & Pivots 100 % kompatibel erhalten (upgraded in place, alte v3-Skripte im selben Commit gelöscht), sodass `Map02_Altstadt` direkt profitiert und 0 fehlende Referenzen entstehen!

### 3.2 Shader & PBR-Material-Upgrade (`ZSE/EnvironmentPBR` v2)
- Neue verwitterte **Nano-Banana-2K-PBR-Texturen / Trim-Sheets** (`Tools/ArtPipeline/pbr_manifest_v4.json`): rissiger/verwitterter Putz, gealterter Klinker, moosige Ziegel/Schiefer, rissiger/geflickter Asphalt, verschmutzte Gehwegplatten, blätternde Innenwände/Tapeten, abgenutzte Holzdielen/Fliesen, neue Apokalypse-Decals (Blut-/Kampfspuren, Quarantäne-Plakate/Graffiti, Moos-/Grime-Flecken, Glasscherben).
- **`ZSE_EnvironmentPBR.shader` v2:** World-Space- & Vertex-Color-Verwitterung (vertikale Regen-/Schmutzläufe unter Fenstern/Traufen, stärkeres Sockel-Moos & Erdspritzer, Makro-Riss-/Abnutzungs-Breakup, subtile Öl-/Feuchte-Smoothness-Variation) bei 100 % SRP-Batcher- & GPU-Instancing-Kompatibilität.

---

## 4. RTX 3070 (8 GB VRAM) & Performance-Budget

| Kategorie | Textur-Set / Ziel | Geschätzter GPU-VRAM (BC7/DXT) |
|---|---|---:|
| Bestehende v3-Basis (Terrain, Vegetation v3, Charaktere, Waffen, Skybox, Probes) | Unverändert (165 Texturen) | ~153 MB |
| Neue 2K-Architektur-PBR-Materialien & Trim-Sheets (v4) | ~12 Sets (2K Albedo BC7 + 1K Normal/Mask) | ~110 MB |
| Cycles-gebackene Fahrzeug-PBR-Sets (8 Typen / geteilter Karosserie-/Detail-Atlas) | 4–6 × 2K Sets (Albedo + Normal + MaskMap) | ~95 MB |
| Cycles-gebackene Außen-/Quarantäne- & Innenraum-Prop-Atlanten | 4 × 2K Atlanten (Albedo + Normal + MaskMap) | ~75 MB |
| Neue Apokalypse-Decals & Efeu-/Unkraut-Cards | 3 × 1K Atlanten | ~25 MB |
| Zusätzliche Reflection Probes (Interior + District) | 12–16 × 256³ Probes | ~4 MB |
| **Gesamt-Ziel GPU-VRAM (Build)** | | **~460 MB** *(Ziel ≤ 600–800 MB; Editor-Guardrail in Check F sauber auf ≤ 1.150 MB Editor ≈ 575 MB GPU anpassen & messen)* |

- **Draw-Call- & CPU-Guardrail:** Static Batching + GPU Instancing + Per-Material-Structural-Combine auf Wohn-Archetypen + LODGroups + Distance-Culling für Interior-Clutter (`≤ 45 m`) + `PoiStreamingPlanner` (`140 m` Radius) für alle Gebäude-Zombies.

---

## 5. Phasenplan & Abnahme-Gates

1. **Phase 0 & 1 (aktuell):** Diagnose-Plan (`Docs/map-pipeline-v4-plan.md`), organisches `world_master.json`, `generate_terrain.py`, `validate_world.py`, 10 überarbeitete POIs + 7 begehbare Haus-Archetypen, 2D-Koordinatenkarte, Nano-Banana-Taktikkarte & alle CAD-Grundrisse → **🛑 FREIGABE-GATE 1**.
2. **Phase 2 & 3 (nach Gate-1-GO):** Blender-5.0-Asset-Overhaul (Fahrzeuge, 2 m-Architektur-Kit, Außen-/Innen-/Quarantäne-Props, Asphalt-Unkraut/Wand-Efeu), Cycles-Baking, Nano-Banana-2K-PBR-Materialien, `ZSE_EnvironmentPBR` v2 & Look-Dev-Preview-Galerie → **🛑 FREIGABE-GATE 2**.
3. **Phase 4 & 5 (nach Gate-2-GO, vollautonom):** `WorldCompilerEditor.cs` v4, kompletter 5-Kategorien-Bugfix-Sweep, `MapRealismAuditTests.cs` v4 (Map01 v4 + Map02 grün), volle Test-Suite (`test_worldgen.py`, `dotnet test`, EditMode, PlayMode, `0 Errors / 0 Warnings`), 12+-Shot-Showcase-Serie (`Docs/Art/PipelineV4/`), `SCORECARD_V4.md`, unabhängiger Gemini-Neon-Verifier (`PASS`) & GitHub-PR via `zse_sync.py`.
