# ZSE — World-Generation & Map-Design Pipeline (Pipeline v3 · Konzept & Workflow)

Stand: 2026-12-16 · **Pipeline v3 (AP 1–AP 6 produktiv)** · Gültig für alle Raid-Sektoren (`Map01_Lindenstrasse` bis `Map06_Chemiepark`) im Repository `C:\Atlas\code\zse`.
Scorecard & Referenz-Screenshots: `Docs/Art/PipelineV3/SCORECARD_V3.md` (`Map01`: **4,50 / 5**, `Map02`: **4,48 / 5**, ~153 MB GPU-VRAM, 234/234 Tests grün).

Dieses Dokument übersetzt den datengetriebenen 5-Phasen-Map-Ansatz (*„Code is Truth, Image is Preview“*) auf die konkrete Technik, Art-Bible und Architektur von **ZSE (Zombie Survival Extraction)** — ausgelegt für **große, detailreiche, vollständig begehbare Extraction-Maps (600×600 m bis 1000×1000 m)**.

---

## 1. Leitprinzipien

1. **Code is Truth, Image is Preview:**
   3D-Geometrie wird niemals aus KI-Bildern „abgepaust“. Jede Map, jede Terrain-Höhe, jedes Gebäude und jedes Stockwerk existiert primär als **validiertes JSON + 16-Bit-Heightmap**. Bilder (Python-CAD-Plots + Nano Banana) dienen der visuellen Freigabe, der Atmosphäre und der Hub-Sektorkarte.
2. **Groß-Map-Extraction-Skala (600×600 m bis 1000×1000 m):**
   Große Karten sind Kern des ZSE-Reizes: echte Erkundung, mehrere unterschiedliche Highlight-POIs pro Sektor, echte Routenwahl, Flankierwege, unerkundete Ecken pro Raid und spürbare Distanz zwischen ruhigen Rand-Exfils und riskanten Kurz-Exfils.
3. **Hybrid-Architektur statt Baukasten-Optik:**
   - **Layer A — Modulares 2 m-Interior-Kit:** Mathematisch exaktes Raster für begehbare Innenräume, Flure, Treppenhäuser, Türen und Fenster.
   - **Layer B — Sektor-spezifische Hero-Landmarks:** 2–4 maßgeschneiderte Wahrzeichen-Fassaden/-Strukturen pro Sektor (z. B. `LINDEN-APOTHEKE`, Schulportal, Klärbecken, Klinik-Foyer, Güterwaggons, Chemie-Silos), damit kein Sektor generisch wirkt.
   - **Layer C — Non-Grid Set-Dressing & Storytelling:** Frei gedrehte Fahrzeuge, Barrikaden, Zäune, Hecken, Herbstlaub, Schilder, Müll, Blutspuren und Mini-Vignetten brechen die Raster-Geometrie visuell vollständig auf.
4. **ZSE-Stil- & Hardware-Treue:**
   - Stil: **Clean-Gritty Stylized PBR** nach `ZseArtPalette` (`Assets/_Project/Scripts/Game.Runtime/ZseArtPalette.cs`), Spätherbst-Mitteleuropa (*Controlled Decay*).
   - Materialien: **2K-Trim-Sheets** und die bestehende **Nano-Banana-PBR-Pipeline** (`Tools/ArtPipeline/bake_pbr_maps.py`) — keine unharmonischen 4K-Fototexturen, die wie ein Asset-Flip wirken oder das **8 GB VRAM-Budget (RTX 3070)** sprengen.
5. **Echte ZSE-Toolchain & Testpflicht:**
   - **Python** (`Tools/WorldGen/`): JSON-Generierung, Heightmap/Splatmap, Pathfinding-Validator, 2D-CAD-Renderer.
   - **Nano Banana** (`image-generator`): 2D-Top-Down-Taktikkarte (wiederverwendbar im `Hub_Bunker`-Kartentisch) & optionale Isometrie-Stilstudien.
   - **Blender 5.0 CLI** (`blender --background --python Tools/Blender/...`): Deterministische FBX-Erzeugung (keine instabilen manuellen MCP-Schritte).
   - **Unity 6.7 LTS CLI + `Tools/UnityBuilders/WorldCompilerEditor.cs`**: Vollautomatischer Szenenbau, Anbindung an bestehende ZSE-Prefabs, NavMesh-Bake, Tag/Nacht-Lighting und PlayMode-Verifikation (0 Errors / 0 Warnings).

---

## 2. Groß-Map-Skala & zugehörige ZSE-Balancing-Anpassungen

Da ZSE-Maps auf **600×600 m bis 1000×1000 m** skalieren, werden die verknüpften JSON-Balancing-Werte (`Assets/_Project/Data/`) gezielt mitgezogen — statt die Map künstlich kleinzuhalten:

| Sektor-Tier | Zielgröße | Empf. Raid-Timer (`sectors.json`) | POIs (Haupt / Neben) | Extraktionen pro Map |
|---|---|---|---|---|
| **Einstieg / Vorstadt** (z. B. Lindenstraße, Altstadt) | **600×600 m** | 25–30 Min | 3–4 Haupt-POIs · 5–7 Neben-POIs | 2 ruhige Rand-Exfils + 1–2 laute/riskante Kurz-Exfils |
| **Mittel / Fluss & Gewerbe** (z. B. Klärwerk, Klinik) | **800×800 m** | 30–40 Min | 4–5 Haupt-POIs · 6–9 Neben-POIs | 2–3 ruhige Rand-/Fahrzeug-Exfils + 2 riskante Kurz-Exfils |
| **Endgame / Großkomplex** (z. B. Güterbahnhof, Chemiepark) | **1000×1000 m** | 35–45 Min | 5–6 Haupt-POIs · 8–12 Neben-POIs | 3 Rand-/Fahrzeug-Exfils + 2–3 konditionale/laute Exfils |

**Verknüpfte Gameplay-Stellschrauben (bei Groß-Map-Umstellung anpassen):**
- **Infektions-Timer (`infection.json`):** Von 120 s (Greybox-Arena) auf ca. **360–480 s (6–8 Min)** anheben — genug Spannung, um panisch zur nächsten Apotheke/Klinik oder zum riskanten Kurz-Exfil umzurouten, aber spielbar auf 600–1000 m.
- **Lauf-/Bein-Stamina (`bootstrap_config.json`):** Überland-Sprinten & Regeneration so balancen, dass Rotationen zwischen POIs flüssig bleiben, während Sprinten in Gefahr weiter taktisch kostet (Arm-Stamina bleibt getrennt).
- **Zombie-Dichte & Performance-Streaming (`enemies.json` + POI-Zonen):** Auf 600–1000 m laufen **nicht** hunderte NavMesh-Agents gleichzeitig. Stattdessen steuert der NGO-Host **POI-/Distanz-Zonen** (Zombies innerhalb eines Aktivitätsradius um Spieler sind aktiv; entfernte POIs pausieren oder spawnen erst bei Annäherung, inkl. deterministischem Raid-Seed für Co-op-Konsistenz).
- **Gegenmittel- & Loot-Verteilung:** Jede Groß-Map hat mindestens 2–3 glaubwürdige Medizin-Anlaufstellen (Apotheke, Arztpraxis, Rettungszelt, Klinikflügel) plus über die Sektoren gestaffelte Supply-/Tech-/Waffen-Hotspots.

---

## 3. Verzeichnis- & Daten-Architektur in `C:\Atlas\code\zse`

```text
Tools/
├── ArtPipeline/
│   ├── bake_pbr_maps.py                 # 2K-PBR-Texturen (Albedo, Normal, MaskMap, Detail)
│   └── build_street_signs_atlas_v3.py   # 512x512 StVO- & Kennzeichen-Atlas (T_StreetSigns_DE_Atlas_Albedo.png)
├── WorldGen/
│   ├── schemas/                         # JSON-Schema-Referenz (world_master, building v3 mit Dach-/Fassaden-Stil)
│   ├── generate_terrain.py              # 16-Bit Heightmap (513/1025) + Splatmap + Flat-Pads + Perimeter Hills
│   ├── build_sector_floorplans.py       # Erzeugt alle 20 begehbaren POI-Grundrisse + v3-Fassaden-/Dach-Metadaten
│   ├── validate_world.py                # Prüft POI-Abstände, Flat-Pad-Kollisionen, Exfil-/Spawn-Distanzen, Relief
│   ├── validate_floorplan.py            # Flood-Fill / A* über alle Stockwerke + 2-Eingänge- & Treppen-Check
│   ├── render_previews.py               # Matplotlib 2D-Koordinatenkarte & farbcodierte CAD-Grundrisse
│   └── tests/test_worldgen.py           # 11 automatisierte WorldGen- & Single-Owner-Builder-Tests
├── Blender/
│   ├── blender_common.py                # Reine Geometrie-/UV-/FBX-Helper (0 FBX-Exporte)
│   ├── build_modular_kit_suburb.py      # 2m x 2m POI-Architektur-Kit v3 + 7 Fassaden-/Dach-Akzente + Basis-Innen-Props
│   ├── build_hero_landmarks_sectors.py  # Sektor-spezifische Hero-Fassaden & Wahrzeichen (Map01 + Map02)
│   ├── build_suburb_buildings_v3.py     # 12 distinkte mitteleuropäische v3-Füllhaus-Archetypen (8 Material-Slots)
│   ├── build_vegetation_v3.py           # 7 Alpha-Cutout-v3-Vegetations-FBXs (4 Bäume mit LODs, Busch, Gras, Farn)
│   ├── build_vehicles_v3.py             # 7 europäische v3-Fahrzeug-FBXs (Hatchback/_Ajar, Sedan, Kombi, SUV, Van, RTW)
│   ├── build_streetscape_details_v3.py  # 9 deutsche Streetscape-Micro-Details (Bushaltestelle, 4 StVO-Schilder, ...)
│   ├── build_interior_props_v3.py       # 9 flache, wandnahe Innenraum-Möbel (Aktenschrank, Werkbank, Einzel-/Doppelbett, ...)
│   ├── build_garden_and_fences.py       # 14 aktive Zaun-, Hecken-, Garten-, Block-Infill- & Park-/Gehweg-Props (V2)
│   ├── build_gameplay_props.py          # 8 aktive Loot-Kisten-, Exfil-Landmark-, Barrikaden- & Straßenlaternen-Props
│   ├── build_hub_bunker.py              # 3D-Hub-Bunker-Diorama (Env_HubBunker.fbx)
│   ├── build_fp_weapons.py              # First-Person-Waffen (WP_Crowbar_Hero.fbx, WP_Pistol9mm_Hero.fbx)
│   ├── build_characters_rigged.py       # MPFB-2.0.18 Humanoid-Survivor (Char_Survivor_Hub.fbx)
│   ├── char_phase2b_builders.py         # MPFB-2.0.18 Zombies & Raider (Walker, Runner, Raider Firearm/Melee)
│   └── char_skin_baker.py               # Prozeduraler Skin-/Material-Baker (0 FBX-Exporte)
└── UnityBuilders/
    ├── WorldCompilerEditor.cs           # Vollautomatischer v3-Szenenbau (3D-Flächen, Palette, Decals, Probes, NavMesh)
    ├── CharacterOverhaulBuilder.cs      # Humanoid-Avatar-, Material-, Animator- & Prefab-Pipeline (Phase 2A/2B)
    └── Milestone3FoundationBuilder.cs   # Hub_Bunker.unity-, Bunker-PBR-, UI- & ZseGameApp-Builder (Phase 2)

Assets/_Project/
├── Data/Maps/<sector_id>/
│   ├── world_master.json                # Makro-Welt: Größe, Terrain-Params, Straßen, POIs, Spawns, Exfils
│   ├── buildings/
│   │   └── building_<id>.json           # Exaktes 2m-Tile-Grid + room_type + v3-Stil (roofStyle, facadeAccents, ...)
│   ├── terrain_heightmap.raw            # 16-Bit Little-Endian
│   ├── terrain_splatmap.png             # RGBA-Basis-Splatmap (in Unity per 1024-Vector-Pass messerscharf veredelt)
│   └── previews/                        # Matplotlib-Kontrollkarte, CAD-Grundrisse, Showcase-Previews
└── Art/Models/
    ├── Architecture/
    │   ├── Modules/                     # 2m-POI-Module v3 inkl. ShopWindow, Chimney, Dormer, Shutters, Downspout, ...
    │   ├── Landmarks/                   # Sektor-Hero-Assets (u. a. Linden-Apotheke, Arztpraxis, Markt-Apotheke)
    │   └── InteriorProps/               # 5 Basis- + 8 neue wandnahe v3-Möbel mit gedeckten Muted-Materialien
    └── Environment/V3/
        ├── Buildings/                   # 12 mitteleuropäische v3-Gebäudeformen (6 Vorstadt, 3 Altstadt, 3 Gewerbe)
        ├── Vehicles/                    # 7 europäische v3-Fahrzeuge (100% Ersatz für Legacy Prop_Car_*)
        └── Streetscape/                 # 9 deutsche Alltags- & Quarantäne-Micro-Details
```

---

## 4. Der ZSE 5-Phasen-Workflow (mit Pflicht-Freigabe-Gates)

### Phase 0 — Pilot-Gate (einmalig vor der ersten 600 m-Map)
Bevor eine ganze 600–1000 m-Welt kompiliert wird, wird die Pipeline nach ZSE-Mini-Feature-Disziplin an **einem einzigen begehbaren Pilot-Gebäude** (z. B. `building_linden_apotheke.json`, 2 Stockwerke) end-to-end bewiesen:
- 2 m-Grundkit in Blender 5.0 erzeugen (`(0,0,0)`-Pivot, lichtdichte Wandstärken ≥ 0,25 m, Türöffnung ≥ 1,2 m breit / 2,2 m hoch, Treppen mit sauberem Rampen-Collider).
- `validate_floorplan.py` läuft grün.
- `WorldCompilerEditor.cs` baut das Gebäude in Unity mit echten ZSE-Materialien (`Mat_ClinkerBrick`, `Mat_Plaster`, `Mat_Concrete`, …), `LootCrate_Med.prefab` und gebackenem `NavMeshSurface`.
- **Akzeptanzkriterium:** PlayMode-Test beweist, dass Spieler + Walker + Runner durch beide Türen und die Treppe ins 1. OG navigieren, nachts kein Licht durch Wandfugen leckt (`SuburbAtmosphereController`) und `console status` = **0 Errors / 0 Warnings**.

---

### Phase 1 — Makro-Welt, Terrain & Tactical Flow (2D)
1. **Sektor-Design (`world_master.json`):**
   - Größe: **600×600 m** (bis **1000×1000 m** je Sektor-Tier).
   - Aufteilung in 4–6 klar unterscheidbare **taktische Teilbereiche** (z. B. Wohnviertel, Hauptstraße/Nahversorgung, Park/Friedhof/Flussufer, Gewerbehof, Sperr-Checkpoint), damit Orientierung ohne Minimap allein über Sichtachsen & Wahrzeichen funktioniert.
   - Platzierung von Haupt-POIs (hohes Risiko/Loot), Neben-POIs (Zwischen-Loot/Deckung), Straßen- & Pfadnetz, Sichtlinien, Chokepoints, Flankierrouten, Player-Spawns (mit garantiertem Mindestabstand zu Gegnern & Exfils) sowie **ruhigen Rand-Exfils + riskanten Kurz-Exfils**.
1. **Terrain & Flat-Pads (`generate_terrain.py`) — Pflichtstandard Pipeline v2 (2026-12-15):**
   - Erzeugt 16-Bit-Heightmap (`1025×1025`, entspricht ~0,6–1,0 m Auflösung) + RGBA-Splatmap.
   - **Spürbares Höhenprofil (Anti-Flachland-Regel):** Keine flachen Ebenen mehr! Jede Groß-Map nutzt ein klares mitteleuropäisches Hügel-/Vorstadt-Relief (**ca. 14–22 m spielbare Höhendifferenz**, Hügelkuppen, Senken/Mulden, erhöhte Ortsteile wie *Kirchhügel* oder *Lindenpark-Anhöhe*) plus **natürliche Randhügel (`perimeterHills`)**, die den Kartenrand organisch in den Horizont einbetten (automatisch an Straßen, Spawns & Exfils abgeflacht).
   - **Flat-Pad- & Hang-Garantie:** Alle begehbaren POI-Footprints (+ 2,5 m Puffer) werden millimeter-plan eingeebnet (`Δ ≤ 0,05 m`) mit weichem Übergangs-Blending (`12–16 m`); Straßen werden fein segmentiert über das Gelände geglättet (Steigung sicher `< 22°`, weit unter dem `32°`-NavMesh-Limit); Füllhäuser am Hang erhalten tiefere Fundament-Sockel gegen schwebende Ecken.
3. **Automatische Makro-Validierung (`validate_world.py`):**
   - Prüft Überlappungsfreiheit aller POIs, Mindestabstand Spawn ↔ Exfil, Erreichbarkeit aller POIs über Straßen-/Pfadgraph, gültige Terrain-Steigungen (`< 32°` auf Laufwegen) sowie das **Mindest-Höhenrelief (`worldDetails.minReliefMeters`)**.
4. **Visuelle Kontrolle:**
   - **Python (`render_previews.py`):** Exakte 2D-Koordinatenkarte aus `world_master.json` mit Höhenlinien, POIs, Straßen, Spawns, Exfils und Maßstab.
   - **Nano Banana (`image-generator`):** Atmosphärische Top-Down-Taktikkarte im mitteleuropäischen Militär-/Quarantäne-Stil (`ZseArtPalette`) — direkt nutzbar als Vorschau und später für die Sektor-Auswahl im `Hub_Bunker`.

> **🛑 FREIGABE-GATE 1:** Nach Phase 1 stoppt der Agent, legt Koordinatenkarte + Nano-Banana-Taktikkarte vor und wartet auf Philipps Freigabe oder Anpassungswünsche (POI-Lage, Größe, Routen, Extraktionen).

---

### Phase 2 — Exakte 2D-Gebäude-Grundrisse & Innenräume (Floorplans)
Für jedes begehbare POI-Gebäude (und wiederverwendbare Typ-Häuser mit Grundriss-Varianten):
1. **Exaktes 2D-Tile-Grid (`building_<id>.json`):**
   - 1 Grid-Zelle = **2,0 m × 2,0 m**, Geschosshöhe = **3,5 m** (passend zum First-Person-`PlayerRig` mit 1,8 m Augenhöhe + Deckenfreiheit).
   - Stockwerke: `B1` (Keller/Bunker optional), `F0` (EG), `F1` (1. OG), `F2` (2. OG optional), `ROOF` (begehbar oder Satteldach-Aufsatz).
   - Striktes Tile-Vokabular:
     - `0` = Außenbereich / Leer
     - `F` = Begehbarer Boden
     - `W_EXT` = Außenwand (mit Richtungs-Maske N/S/E/W + Fassaden-Stil: Putz, Klinker, Industrie, Beton)
     - `W_INT` = Innenwand
     - `D_EXT` / `D_INT` = Türöffnung (**Pflicht: mind. 2 externe Zugänge pro Haupt-POI** gegen Zombie-Sackgassen & Camping)
     - `WIN` = Fensteröffnung (realistische Brüstungshöhe 1,0 m für Sicht & Schusswechsel; optional vernagelt)
     - `STAIR_UP` / `STAIR_DOWN` = Treppenhaus (muss exakt über dem darunterliegenden Stockwerk deckungsgleich sein; 2×2-Zellen-Minimum für saubere NavMesh-Steigung)
   - Jeder Raum trägt einen `room_type` (z. B. `pharmacy_sales`, `pharmacy_storage`, `living_room`, `office`, `clinic_ward`, `security_checkpoint`, `garage`, `corridor`, `stairwell`) + optionale Gameplay-Tags (`loot_tier`, `antidote_eligible`, `zombie_anchor`).
2. **Automatischer Pathfinding- & NavMesh-Check (`validate_floorplan.py`):**
   - Flood-Fill / A* über alle Stockwerke und Treppenverbindungen: **100 % aller Innenräume müssen von außen erreichbar sein**, keine Tür darf gegen eine Wand laufen, alle Treppen-Paare müssen übereinstimmen, und jedes Haupt-POI hat ≥ 2 unabhängige Fluchtwege.
3. **Visuelle Grundriss-Vorschau:**
   - Farbcodierte 2D-CAD-Grundrisse per Python (`render_previews.py`) inkl. Raum-Namen, Türen, Fenstern, Treppen und Loot-/Zombie-Markern.
   - Optional für die 2–3 wichtigsten Hero-POIs pro Sektor: **Nano-Banana-Isometrie-/Stil-Studie** zur visuellen Abstimmung der Atmosphäre.

> **🛑 FREIGABE-GATE 2:** Nach Phase 2 stoppt der Agent, zeigt die CAD-Grundrisse (und ggf. Hero-Stilstudien) und wartet auf Philipps „Okay“ oder Raum-Änderungen.

---

### Phase 3 — Modulares 3D-Kit & Sektor-Hero-Assets (Blender 5.0 CLI)
Erst nach Freigabe der 2D-Pläne wird 3D erzeugt — reproduzierbar per Blender-Python-Skript (`blender --background --python ...`):
1. **Modulares 2 m-Architektur-Kit (`build_modular_kit_suburb.py`):**
   - Einheitliches Grid **2,0 m × 2,0 m × 3,5 m**, Pivot exakt auf `(0, 0, 0)` an der definierten Grid-Kante/Ecke (null Versatz beim Snapping).
   - Lichtdichte Geometrie (Wanddicke 0,25–0,30 m, überlappende Decken-/Bodenplatten), damit nachts kein Außenlicht durch Ritzen in Innenräume dringt.
   - Module: Böden, Decken, Außen-/Innenwände, Eckpfeiler, Türwand + schwenkbares Türblatt, Fensterwand (offen / zerbrochen / vernagelt), Treppen-Modul (inkl. vereinfachtem Rampen-Collider für NavMesh), Flachdach/Brüstung & mitteleuropäische Satteldach-/Gauben-Module.
2. **Sektor-Hero-Landmarks (`build_hero_landmarks_<sector>.py`):**
   - 2–4 ikonische Fassaden-Aufsätze/Wahrzeichen pro Sektor (z. B. Apotheken-Vordach + Leuchtkreuz, Klärbecken-Brücke, Klinik-Einfahrt, Stellwerk/Waggons), die auf das modulare Raster aufsetzen und sofortige Wiedererkennbarkeit erzeugen.
3. **Material-, Polycount- & LOD-Budget (RTX 3070 · 8 GB VRAM):**
   - **2K-Trim-Sheets & bestehende ZSE-Materialien** (`ZseArtPalette`, `Tools/ArtPipeline/bake_pbr_maps.py`), GPU-Instancing aktiv.
   - Polycount-Budgets: Wände/Böden < 500 Tris · Fenster/Treppen < 2.500 Tris · Detail-Props < 3.000 Tris.
   - Jedes Modul exportiert sauber nach `Assets/_Project/Art/Models/Architecture/` (Apply Transform, Unity-Koordinaten, Real-World-Box-UVs, vorbereitete LOD0/LOD1-Meshes).

---

### Phase 4 — Vollautomatischer 3D-Weltbau in Unity (`WorldCompilerEditor.cs` · Pipeline v3)
Ein deterministisches Editor-Skript (`Tools/UnityBuilders/WorldCompilerEditor.cs`), ausführbar per Unity CLI (`unity command script run --project-path C:\Atlas\code\zse --file Tools/UnityBuilders/WorldCompilerEditor.cs --entry WorldCompilerEditor.CompileSector01`):
1. **Material-, Shader-, Decal- & Probe-Pipeline (AP 1–AP 3):**
   - 2K-PBR-Materialbibliothek inkl. **World-Space Detail/Plinth Shader (`ZSE/WorldLit`)**, **Alpha-Cutout-Vegetation (`ZSE/FoliageCutout`)** mit Wind-Sway, **URP DecalProjectors** (~460–540 pro Map: Asphalt-Risse, Herbstlaub, Ölflecken, Innenraum-Wand-Grime) und **8 gebackene 256³-Reflection-Probes** pro Sektor.
   - **RTX 3070 · 8-GB-VRAM-Budget:** Gemessener Editor-Texturspeicher **305–306 MB (~153 MB GPU-VRAM)** über 165 eindeutige Texturen (`Check F` Guardrail ≤ 450 MB Editor).
2. **Terrain & Messerscharfe Physische 3D-Flächen-Abgrenzung (AP 4 · Pflichtstandard!):**
   - Importiert `terrain_heightmap.raw` (16-Bit) und `terrain_splatmap.png`, veredelt die Terrain-Alphamap aber direkt auf **nativer `1024×1024`-Auflösung** per vektor-exaktem Straßen-/Gehweg-Pass (`ApplyVectorExact1024RoadSplatPass`) — garantiert **0,00 Beton-Splat unter Bordsteinen auf Asphalt-Fahrbahnen**.
   - Generiert zusätzlich **terrain-folgende, begehbare 3D-Flächen-Meshes mit `MeshCollider`** (`BuildSharpSurfaceMeshes`) in sauber gestaffelten Höhenschichten ohne Z-Fighting:
     - `Roads_Asphalt_3D` / `Roads_Cobble_3D` / `Alleys_Cobble_3D` / `Plazas_Cobble_3D` strikt bis exakt an die Bordstein-Innenkante.
     - `Curbs_AllRoads_3D` (~13 cm hoch mit 0,85 m-Absenkungsrampen an Kreuzungen & Einfahrten).
     - `Sidewalks_AllRoads_3D` mit scharfer Kante am Bordstein + `LawnEdging_AllRoads_3D` (Beton-Rasenkantenstein zur Wiese).
     - `Driveways_Pavers_3D` (`Mat_DrivewayPavers`) + `Driveways_Edging_3D` (Pflaster-Randsteine) für jede Haus-Einfahrt.
3. **12 neue mitteleuropäische Gebäudeformen, `BuildingStylePalette` & 20 POI-Stil-Upgrades (AP 4):**
   - **100 % Ersatz aller alten Block-Füllhäuser** (`Env_House_SE`, `Env_Rowhouse_West`, `Env_BackdropHouse`, `Env_Garage_NW`) durch **12 distinkte v3-Archetypen** (`build_suburb_buildings_v3.py` — 6 Vorstadt, 3 Altstadt, 3 Gewerbe/Randzone) mit je 8 semantischen Material-Slots (`Slot_ExtWall_Lower/Upper`, `Slot_Roof`, `Slot_Plinth`, `Slot_WindowFrame`, `Slot_Glass`, `Slot_TrimMetal`, `Slot_DoorWood`).
   - Vierteltreue Stil-Palette (`ApplyBuildingStylePalette`: WarmSand/OldTownCream/KlinkerRot + Terrakotta-/Schieferdächer + helle PVC-/Holz-Fensterrahmen; Altstadt Fachwerk/Creme/Salbei; Gewerbe Wellblech/Beton/Bitumen) und strikte Höhen-Zonierung (1–2F in Wohnstraßen, 3F MFH/Eck-/Bürgerhäuser an Hauptachsen & Altstadtkern, Hallen/Garagen/Scheunen nur in Gewerbe/Randzone).
   - **2 m-POI-Kit v3 für alle 20 begehbaren POIs (`Map01` & `Map02`):** Prozedurale Sattel-, **Walm- (`HipRoof`)** und Pultdächer mit 0,40 m Dachüberstand + 7 1:1-Akzentmodule (Schornstein, Dachgaube, Eck-Fallrohr, Dachrinne, Gurtgesims, Fensterläden, Eingangsvordach) + `Mod_Wall_Ext_ShopWindow_Plaster_2m` — bei **100 % unveränderten 2 m-Grundrissen, Türen, Treppen & NavMesh**.
4. **Fahrzeuge v3, Streetscape-Micro-Details & Raumspezifische Innenräume (AP 5):**
   - **100 % Ersatz der Legacy-Autos** durch 7 europäische v3-Modelle (`build_vehicles_v3.py`: Hatchback, Hatchback_Ajar, Sedan, Kombi, SUV, DeliveryVan + deterministische verlassene RTW-Krankenwagen `Prop_Veh_AmbulanceRTW_V3` an Medizin-POIs/Checkpoints) mit 6-Farben-Lackpalette, Radkästen, Felgen, Spiegeln, EU-Kennzeichen (`OE · ZS 412`), spiegelndem Dunkelglas, Öl-Decals & 18 % dezenter Plattfuß-Neigung.
   - **Deutsches Streetscape-Set (`build_streetscape_details_v3.py` + `T_StreetSigns_DE_Atlas_Albedo.png`):** Bushaltestellen-Wartehäuschen (auf Rasenstreifen), 4 StVO-Verkehrszeichen (`Vorfahrt`, `Tempo 30`, `STOP`, `Ortseingang Lindenbach`), Briefkästen, Mülltonnen-Boxen (auf Parzellenwiese), Fahrradständer vor POIs & rot-weiße Absperrbaken an Checkpoints — bei strikt freier Gehweg-Laufspur (≥ 1,25 m / 1,65 m).
   - **Raumspezifische Innenräume (`build_interior_props_v3.py`):** Raumtyp-gesteuerte Böden/Wände (Medizin/Klinik, Wohnen, Gewerbe/Werkstatt, Schule/Amt), lackierte Türzargen/Sockelleisten (`Mat_Wood_PaintedDoor`, 0 `Mat_WoodWeathered`) + 8 flache, wandnahe Low-Poly-Möbel in gedeckten Muted-Tönen (damit Loot-Kisten sofort herausstechen). Platzierung prüft exakte Welt-AABB-Abstände nach `Physics.SyncTransforms()` (**≥ 1,32 m** zu jedem Türscharnier & Türzentrum, **0 AABB-Überschneidungen** mit Loot-Kisten & Möbeln, **≥ 1,6 m** zentrale Kampfgasse).
5. **Zentrale 2D-OBB-Registry, Wiese-Only-Vegetation & Erweiterte v3-Audits (AP 6):**
   - `WorldPlacementRegistry` garantiert 0 OBB-Kollisionen, Bodenkontakt am Hang (dynamische Sockel, 3D-Orthonormal-Zäune/Hecken) und strikte Wiese-Only-Regel für `GroundCover_3D`.
   - **Erweiterter Map-Realismus-Audit (`MapRealismAuditTests.cs` · Checks A–F × alle Maps):**
     - **Check A:** 0 Legacy-Füllhäuser & ≥ 5 distinkte v3-Gebäude-Archetypen pro Map.
     - **Check B:** 0 Legacy-Autos (`Prop_Car_*`), ≥ 4 distinkte v3-Fahrzeugtypen & ≥ 1 RTW pro Map.
     - **Check C:** `alphamapResolution ≥ 1024`, alle 3D-Flächen-Meshes inkl. `MeshCollider`, 0 Concrete-Splat ≥ 0,08 auf Asphalt & 0 Gehweg-Vertex-Intrusionen auf Fahrbahnen.
     - **Check D:** 10/10 POIs pro Map, ≥ 3 Innenboden- & ≥ 2 Innenwand-Materialien, 0 `Mat_WoodWeathered` innen, ≥ 1 Giebel- & ≥ 1 Walmdach-POI.
     - **Check E:** 0 3D-AABB-Kollisionen zwischen Innen-Props & Loot-Kisten und ≥ 1,25 m Durchgangsfreiheit zu jeder Tür auf gleicher Etage.
     - **Check F:** 8-GB-VRAM-Guardrail (deduplizierter `Profiler.GetRuntimeMemorySizeLong` aller Szenen-/Terrain-/Probe-Texturen ≤ 450 MB Editor).
   - **Permanente 12-Shot-Showcase-Kamera (`WorldCompilerEditor.CapturePipelineV3FinalShowcase`):** Rendert je 6 Tag-/Nacht-/Innenraum-/Detail-Shots pro Sektor nach `Docs/Art/PipelineV3/`.
6. **Native ZSE-Gameplay-Hooks & dynamische Gegner-Spawn-Zonen:**
   - **Keine festen Gegner-Koordinaten:** Probabilistische `enemySpawnZones` pro Raum (`minCount`/`maxCount`, Walker-/Runner-Gewichtung, NGO-Host-Authority + Distanz-Streaming).
   - Instanziiert alle echten ZSE-Prefabs (`RaidCoreSystems`, `PlayerRig`, `LootCrate_Med/Supply/Tech`, `ExfilZone_Quiet/Loud`, `Zombie_Walker/Runner`) und backt `NavMeshSurface` (`voxelSize = 0,08 m`, verifiziert durch PlayMode-NavMesh-Tests für `Map01` & `Map02`).

---

### Phase 5 — Tag/Nacht-Atmosphäre, Performance & Automatisierte Verifikation
1. **ZSE-Beleuchtung & Atmosphäre:**
   - Integration mit `SuburbAtmosphereController` (Spätherbst-Tag ↔ Quarantäne-Nacht, Taschenlampe `[F]`, ACES/Bloom/Vignette/Fog).
   - **URP Forward+ + Adaptive Probe Volumes (APV)** (kein blindes SCGI) + dezente flackernde Notstrom-/Straßenlichter an Schlüssel-POIs für Orientierung bei Nacht.
2. **Groß-Map-Performance (600–1000 m auf 8 GB VRAM):**
   - **Occlusion Culling** gebacken (Innenräume & verdeckte Straßenzüge werden aggressiv ausgeblendet).
   - **LOD Groups** auf Gebäuden, Bäumen, Autos & Props + Distance-Culling für Kleinteile/Clutter.
   - **GPU Instancing** auf allen modularen Materialien + gekacheltes/zonenbasiertes Zombie-Aktivieren (Host-seitig).
3. **Pflicht-Verifikation nach `GEMINI.md`:**
   - `dotnet test Tests.Headless/ZSE.Core.Simulation.Tests.csproj` grün.
   - Unity EditMode + PlayMode Tests grün (inkl. NavMesh-Erreichbarkeits-Smoke-Test für POIs/Innenräume & NGO-Authority-Check).
   - `unity command console status` → **0 Errors / 0 Warnings**.
   - Automatische Showcase-Screenshots (Tag, Nacht mit Taschenlampe, Innenraum, Überblick) zur visuellen Kontrolle.
   - Sauberer Git-Commit pro abgeschlossenem Meilenstein.

---

## 5. Direkt nutzbarer Start-Auftrag für eine neue Sektor-Map

Wenn eine neue Map (oder der Ausbau von `Map01_Lindenstrasse`) gestartet werden soll, reicht dieser Auftrag an den Agenten:

> **Auftrag:** Arbeite im Repo `C:\Atlas\code\zse` strikt nach `Docs/map-generation-pipeline.md` und `GEMINI.md`.
> 1. Falls das Pilot-Gate (Phase 0) noch nicht abgeschlossen ist, baue zuerst das 2 m-Grundkit + `validate_floorplan.py` + `WorldCompilerEditor.cs` an einem begehbaren Pilot-Gebäude und verifiziere NavMesh, Nacht-Lichtdichtheit und Tests.
> 2. Starte anschließend **Phase 1** für `<SEKTOR_NAME>` (Zielgröße `<600/800/1000>m`), erstelle `world_master.json`, Heightmap/Splatmap, Validierungsbericht, Python-Koordinatenkarte und Nano-Banana-Taktikkarte — und **stoppe an Freigabe-Gate 1** für mein Feedback.

---

## 6. Verifizierte Technik-Gotchas (aus Phase 0 · 2026-12-15)

Diese Erkenntnisse aus dem Linden-Apotheke-Pilot-Gate sind verbindlicher Standard für alle künftigen Sektoren:

- **NavMesh-Innenräume & Türen:** Bei Unitys Standard-`AgentRadius = 0,50 m` blockieren 16,7 cm-Standard-Voxel Türen unter ~1,35 m (`PathPartial`). Verbindlicher ZSE-Standard: **Türöffnung ≥ 1,52 m Breite × 2,38 m Höhe**, `NavMeshSurface.overrideVoxelSize = true; voxelSize = 0.08f`, Treppen-Steigung ≤ 35° (6 m Lauf bei 3,5 m Geschosshöhe = **30,3°**) mit glattem Rampen-`BoxCollider`.
- **Blender-5.0 → Unity-FBX Achsen (`axis_forward='-Z', axis_up='Y', bake_space_transform=True`):** Blender `+X` → Unity `-X`, Blender `+Y` → Unity **`-Z`**, Blender `+Z` → Unity `+Y`.
  - Wandmodule: Außenseite auf Blender `+Y` → in Unity `S=0°, W=90°, N=180°, E=270°`.
  - Möbel/Regale: Rückwand auf Blender `+Y` → offene Vorderseite zeigt in Unity immer auf **`+Z` (`transform.forward`)**.
  - Türblätter: Scharnier am Origin `(0,0,0)`, Blatt entlang Blender `-X` → liegt in Unity sauber entlang `+X` im Rahmen.
- **Mehrstock-Isolierung & Sockel:** Gebäude-Root immer `+0,04 m` über Terrain/Asphalt anheben (verhindert EG-Boden-Z-Fighting); `LootContainerInteractable` prüft vertikale Distanz (`|Δy| ≤ 2,2 m`); PlayMode-Test prüft automatisch auf 0 Bounding-Box-Überschneidungen zwischen Loot-Kisten und Innen-Props.
- **Unity 6.7 LTS (`6000.7.0f1`) API-Hinweise:** `Object.GetInstanceID()` ist entfernt (`CS0619` → `HashSet<Texture>` / `GetEntityId()` / `Guid.NewGuid().GetHashCode()`); `StaticEditorFlags.OccluderStatic`/`OccludeeStatic` sind deprecated (`CS0618` → `BatchingStatic | ReflectionProbeStatic`).
- **Windows-CLI-Daemon & Async-PlayMode:** `unity open` in einer kurzlebigen Shell wird vom Windows Job Object beim Shell-Ende beendet — für mehrschrittige `unity command`-Sessions über einen Keepalive-Daemon starten. PlayMode-Tests unter Unity CLI 1.3.0 stets mit `--async-tests` starten und über `unity command test status --id <id>` abfragen.
- **EditMode-Assembly-Grenze:** `ZSE.Tests.EditMode.asmdef` referenziert ausschließlich `ZSE.Core.Simulation` (nicht `ZSE.Game.Runtime`); Szenen-Audits in EditMode prüfen GameObjects/Components direkt über Unity-Core-APIs.
- **Scharfe 1024-Splatmap vs. 513-Heightmap:** `terrain_splatmap.png` bleibt für Determinismus-Kompatibilität auf Heightmap-Auflösung (`513×513`), während `WorldCompilerEditor.ApplyVectorExact1024RoadSplatPass` die Unity-Terrain-Alphamap direkt auf nativen `1024×1024` vektor-exakt nachschärft (0 Bordstein-Bluten unter 3D-Fahrbahn-/Gehweg-Meshes).

---

## 7. Verbindliche Pass-2-Regeln (Bugfix & Map-Realismus-Standard · `BUG-014`–`BUG-028`)

Diese Regeln gelten verbindlich für `Map01_Lindenstrasse`, `Map02_Altstadt` sowie **alle** künftigen ZSE-Sektoren und werden durch `validate_floorplan.py` sowie `MapRealismAuditTests.cs` (**Checks G–L**) automatisch erzwungen:

1. **Beidseitige `DoorClearanceZone` & Treppen-Freihaltung (`BUG-028` · Check G):**
   - `validate_floorplan.py` und `WorldCompilerEditor.cs` erzwingen um **jede** Außen- und Innentür eine harte beidseitige No-Spawn-Zone (`≥ 1,6 m × 1,8 m` inkl. Schwenkbereich) sowie freie Treppen-An-/Austritte.
   - Loot-Kisten und Innenraum-Props dürfen niemals einen Türdurchgang oder Treppenabsatz blockieren (automatischer Fallback an freie Raumwände/Raumecken).
2. **Systematische Tür-Schwenklogik (`BUG-022` · Check H):**
   - Außentüren schwingen stets nach innen; Innentüren schwingen **immer in den jeweiligen Zielraum hinein** gegen eine freie Seitenwand — niemals in enge Flure, Treppenhäuser oder vor Treppengeländer (`0` Türblatt-Treppen-/Geländer-Kollisionen).
3. **Schlafzimmer-Betten & Interior-Wall-Clipping (`BUG-023` · Check I):**
   - Betten (`Prop_DoubleBed_V3.fbx` & `Prop_Bed_V3.fbx`) stehen mit dem Kopfteil sauber an der Wand (in Blender `+Y` → Unity `-Z`, Fußende in den Raum `+Z`) mit begehbarem Abstand; max. 1 Bett pro Schlafzimmer; **0 Möbel-in-Wand-Überschneidungen** über alle POIs.
4. **Innenwände, OG-Böden & Gebäudeecken (`BUG-024`):**
   - Innenwände (`Mod_Wall_Int_2m`, `Mod_Wall_Int_Door_2m`) und Innenputz-Lagen der Außenwände enden bei `FH - 0,08 m` (`3,42 m`, bündig in der Deckenplatte `3,32..3,48 m`), sodass keine EG-Wand durch OG-Holzböden sticht.
   - Äußere Eckpfeiler (`Mod_CornerPillar_*`) sind `WT_EXT` (`0,28 m`) breit und `±0,03 m` nach außen versetzt — wasserdichte Außenkante bei `0` durchblitzendem Klinker in Putz-Innenecken.
5. **Wasserdichte Dach-Geometrie (`BUG-025` · Check L):**
   - Alle Blender-Gebäudedächer (`build_suburb_buildings_v3.py`, inkl. Krüppelwalmdach `HalfHipRoof`) werden per Manifold- und positivem Signed-Volume-Assert exportiert (geschlossene Ortgang-, Traufkasten-/Soffit- und Dachflächen).
   - Alle prozeduralen POI-Dächer (`BuildProceduralPoiRoof`: Sattel-, Walm- und Pultdach) erzeugen konsistente Außen-Normalen in beiden First-Ausrichtungen (`ridgeAlongX` & `!ridgeAlongX`) inkl. geschlossener Untersicht (Soffit) und Stirnbretter.
6. **Gegner-Todes-Bodenkontakt (`BUG-017` · PlayMode-Test `ZombieDeathGroundContactPlayModeTests`):**
   - `EnemyCorpseGroundingHelper` gleicht in `ZombieEnemyController.LateUpdate()` und `RaiderEnemyController.LateUpdate()` Unitys Humanoid-`lockRootHeightY` aus und senkt tote Gegner per 2-Punkt-Ground-Raycast (inkl. Hang-Neigung ±28° und Terrain-Fallback) zuverlässig auf Asphalt, Gehwege, Treppen und Hänge ab.
7. **Bündige 3D-Bürgersteige & saubere Splat-Grenzen (`BUG-016`):**
   - `Sidewalks_AllRoads_3D` reichen bündig bis direkt an die Fahrbahnkante (`halfW + 0,02 m`, unter `Curbs_AllRoads_3D`) und werden mit `0,45 m`-Sampling + 6-stufiger Binärsuche exakt (`0,00 m` Lücke) an jede `Driveways_Pavers_3D`-Kante herangeführt. Terrain-Beton-Splat bleibt strikt unter den 3D-Platten.
8. **Keine im Hang versunkenen Häuser & keine schwebenden Eingangstreppen (`BUG-020` & `BUG-018` · Check J):**
   - Jedes Parzellen-/Füllhaus prüft alle 9 Footprint-Punkte (4 Ecken + 4 Kantenmitten + Zentrum), lehnt Steilhänge `> 1,95 m` ab und setzt `houseBaseY = maxFootprintTerrainY + 0,12 m`.
   - Alle Gebäudesockel und Eingangstreppen inkl. Geländerpfosten reichen bis `-SKIRT_DEPTH = -2,80 m` in den Hang hinein (`0` schwebende Stufen/Pfosten).
9. **Garagen-Zufahrts-Regel & Haustür-Zugangswege (`BUG-027` & `BUG-014` · Check K):**
   - `GetBuildingAccessMetadata` hinterlegt lokale Haustür- und Garagentor-Positionen aller 12 v3-Archetypen.
   - Jede integrierte Garage erhält zwingend eine durchgehende gepflasterte Einfahrt (`Driveways_Pavers_3D`) bis zur Straße — Vorgartenzäune, Mauern, Hecken, Laternen, Bäume und Mülltonnenboxen werden im gesamten Korridor ausgespart (`0` blockierte Garagen).
   - Jedes Parzellenhaus erhält einen `1,44 m` breiten gepflasterten 3D-Zugangsweg (`Walkways_Pavers_3D` + `Walkways_Edging_3D`, mit `MeshCollider`) vom Gehweg durch die Zaunöffnung bis zu den Haustürstufen.
10. **Geschlossene Gärten mit offenem Gartentor (`BUG-019` · Check L):**
    - Hinterhöfe, Schrebergärten (`allotment_gardens`) und Blockgärten erhalten geschlossene 4-seitige Einfriedungen mit jeweils einem begehbaren offenen Gartentor (`Prop_GardenGate_Open_4m.fbx`, exakter `MeshCollider`). Isolierte lose Zaun-/Hecken-Sticks (`HedgeRow_*`) auf offener Wiese sind verboten (ersetzt durch organische Buschgruppen).
11. **Props, Texturen & geschlossene Fahrzeuge (`BUG-015`, `BUG-021`, `BUG-026` · Check L):**
    - Alle geparkten Fahrzeuge nutzen **sauber geschlossene Türen** (kein `Ajar`-Modell im Spawn-Pool) und dunkles Autoglas (`Mat_VehicleGlass_Dark`, 0 Haus-Rolladen-Streifen `Mat_WindowDark`).
    - Mülltonnen-Garagen (`Prop_TrashBinEnclosure_V3.fbx`) nutzen fugenlosen Fertig-/Waschbeton (`Mat_PrecastConcrete_Box`) und 3D-Lattenholztüren (`Mat_TrashBox_DoorWood`).
    - Gartenhütten (`Prop_GardenShed.fbx`) nutzen eine klar lesbare verwitterte Holztür mit Z-Strebe und Beschlägen (`Mat_ShedDoorWood`).

---

## 8. Verbindliche Single-Owner-Regel für Builder (Anti-Regressions-Schutz · 2026-12-16)

Um dauerhaft auszuschließen, dass ein älterer Generator jemals wieder neuere v3-Assets (wie Alpha-Cutout-Vegetation, v3-Gebäude, v3-Fahrzeuge oder Pass-2-Fixes) überschreibt, gilt verbindlich:

1. **Genau ein Besitzer pro aktivem FBX:** Jede aktive `.fbx`-Datei unter `Assets/_Project/Art/Models/` wird von **exakt einem** aktiven Blender-Skript unter `Tools/Blender/` erzeugt. Gemeinsame Geometrie-/Export-Helper liegen ausschließlich im exportfreien Modul `Tools/Blender/blender_common.py`.
2. **Sofortige Löschpflicht bei Ablösung:** Wird ein Asset oder ein ganzer Asset-Bereich durch einen neuen Builder abgelöst (z. B. v3-Vegetation durch `build_vegetation_v3.py`), werden die abgelösten Builder bzw. Generator-Funktionen **im selben Commit** aus `Tools/Blender/` und `Tools/UnityBuilders/` entfernt (kein Archivieren toter/auskommentierter oder Flag-geschützter Alt-Generatoren im Hauptordner — die Git-History bewahrt den Altstand).
3. **Gezielte Teil-Exporte (`--only`):** Themen-Builder wie `build_garden_and_fences.py`, `build_gameplay_props.py` und `build_fp_weapons.py` unterstützen `--only <AssetName>` für minimale, isolierte Re-Exporte ohne Seiteneffekte.
4. **Automatisierte Absicherung:** `Tools/WorldGen/tests/test_worldgen.py::test_blender_builders_have_single_fbx_owner` prüft per AST-Scan alle Skripte unter `Tools/Blender/` auf eindeutige FBX-Eigentümerschaft, verbotene Legacy-Builder/-Exporte sowie feste v3-Owner-Zuordnungen und schlägt bei jeder Verletzung sofort fehl.


