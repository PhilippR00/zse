# ZSE — World-Generation & Map-Design Pipeline (Konzept & Workflow)

Stand: 2026-12-15 · Gültig für alle Raid-Sektoren (`Map01_Lindenstrasse` bis `Map06_Chemiepark`) im Repository `C:\Atlas\code\zse`.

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
├── WorldGen/
│   ├── schemas/                  # JSON-Schema-Referenz (world_master, building)
│   ├── generate_terrain.py       # 16-Bit Heightmap (1025x1025) + Splatmap + Flat-Pads
│   ├── validate_world.py         # Prüft POI-Abstände, Flat-Pad-Kollisionen, Exfil-/Spawn-Distanzen
│   ├── validate_floorplan.py     # Flood-Fill / A* über alle Stockwerke + 2-Eingänge- & Treppen-Check
│   └── render_previews.py        # Matplotlib 2D-Koordinatenkarte & farbcodierte CAD-Grundrisse
├── Blender/
│   ├── build_modular_kit_suburb.py   # 2m x 2m Architektur-Kit (Putz, Klinker, Zweckbau, Industrie)
│   └── build_hero_landmarks_*.py     # Sektor-spezifische Hero-Fassaden & Wahrzeichen
└── UnityBuilders/
    └── WorldCompilerEditor.cs    # Liest JSON + Heightmap → baut komplette Unity-Szene inkl. Prefabs & NavMesh

Assets/_Project/
├── Data/Maps/<sector_id>/
│   ├── world_master.json         # Makro-Welt: Größe, Terrain-Params, Straßen, POIs, Spawns, Exfils
│   ├── buildings/
│   │   └── building_<id>.json    # Exaktes 2m-Tile-Grid pro Stockwerk + room_type + Prop-Anchors
│   ├── terrain_heightmap.raw     # 16-Bit Little-Endian (1025x1025)
│   ├── terrain_splatmap.png      # RGBA-Maske (R=Asphalt, G=Gras/Erde, B=Beton/Gehweg, A=Schotter/Waldboden)
│   └── previews/                 # Matplotlib-Kontrollkarte, CAD-Grundrisse, Nano-Banana-Taktikkarte
└── Art/Models/Architecture/
    ├── Modules/                  # Modulare 2m-FBX-Assets + Prefabs (Wände, Türen, Fenster, Treppen, Dächer)
    └── Landmarks/                # Sektor-Hero-Assets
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

### Phase 4 — Vollautomatischer 3D-Weltbau in Unity (`WorldCompilerEditor.cs`)
Ein deterministisches Editor-Skript (`Tools/UnityBuilders/WorldCompilerEditor.cs`), ausführbar per Unity CLI (`unity command ... --project-path C:\Atlas\code\zse`):
1. **Material- & Prefab-Pipeline:**
   - Bindet alle Module an die bestehenden URP-Lit-Materialien (`Assets/_Project/Art/Materials/`) und erstellt saubere Prefabs mit Box-/Mesh-Collidern, `LODGroup` und Static-Flags.
2. **Terrain- & Straßen-Aufbau:**
   - Importiert `terrain_heightmap.raw` (600–1000 m, exakte Höhenskala) und `terrain_splatmap.png` auf ein Unity-`Terrain` mit den ZSE-Terrain-Layern (Asphalt, Gras/Moos, Beton, Schotter).
3. **Gebäude-Kompilierung, Parzellen, 3D-Bordsteine, Vegetation & Block-Infill (Pipeline v2 — Pflicht bei jeder neuen Map!):**
   - Liest `world_master.json` + alle `building_<id>.json`, setzt Gebäude exakt auf ihre Flat-Pads und baut jedes Stockwerk Modul für Modul zusammen.
   - **3D-Bordsteine & Straßen-Details (`curbs`):** Generiert exakt terrain-folgende **3D-Bordstein-Streifen (~13 cm hoch, begehbar)** entlang aller Haupt- und Nebenstraßen mit automatischen Absenkungen/Aussparungen an Kreuzungen und Haus-Einfahrten; ergänzt deutsche Mülltonnen, Verkehrsschilder, Bänke, Stromkästen, Poller, Pflanzkübel & Briefkästen entlang der Gehwege.
   - **Grundstücks-/Parzellen-System (`parcels`):** Jedes Wohn-/Füllhaus erhält ein vollständiges Grundstück mit **gepflasterter Einfahrt** (im Terrain-Alphamap + **abgesenkter 0,85 m-Bordstein-Rampe**), dynamisch aus den realen Haus-Bounds berechnetem Einfahrt-Versatz (`houseExtent + 1,55 m + 1,65 m`), **logisch in Einfahrten, auf Parkplätzen oder längs am Straßenrand geparkten Fahrzeugen** (automatische Längsachsen-Korrektur, 4-Rad-Hang-Anpassung, niemals an Hauswänden/Marktplätzen/Türen), sowie **eingefassten Vorgärten & Hinterhöfen** (Holzlattenzäune, Stabmatten-/Metallzäune, niedrige Gartenmauern, Hecken mit exakter Welt-Orthonormal-Hangausrichtung & Tor-/Einfahrt-Lücken, Gartenhäuser/Schuppen, Carports, Hochbeete, Holzstapel, Obstbäume).
   - **Zentrale 2D-OBB-Belegungs-Registry (`WorldPlacementRegistry` — Zero-Interpenetration-Pflicht):** Jedes solide Welt-Objekt (begehbare POIs, Füllhäuser inkl. Vordach/Sockel, Fahrzeuge, Schiffscontainer, Carports, Schuppen, Barrikaden, Marktstände, Zäune, Hecken, Mauern, Bäume, Büsche, Straßen-Props) prüft und registriert seine **reale, rotierte 2D-OBB** zentral in `ZSE.Core.Simulation.WorldPlacementRegistry`:
     - **Harte Mindestabstände:** Gebäude ↔ Fahrzeug **≥ 1,25 m**, Fahrzeug ↔ Container / Fahrzeug **≥ 1,05 m**, Gebäude ↔ Container/Schuppen **≥ 1,00 m**, Gebäude ↔ Baum **≥ 3,40 m** (0 Dach-Clipping). Parkflächen (`parking_lot`) sind für Block-Infill (Container/Bäume/Häuser) gesperrt.
   - **Ground-Contact-Garantie (Null schwebende Objekte):**
     - Füllhaus-Sockel (`AttachSlopeFoundationPlinth`) werden dynamisch aus den realen lokalen Boden-Mesh-Bounds (`localY ≤ 1,6 m`, inkl. Vordach-Pfosten) und dem tiefsten der 4 Eck-Terrain-Samples (`minCornerY - 0,90 m`) erzeugt — keine hartkodierten Fixmaße.
     - Zäune, Hecken & Mauern (`TrySpawnFenceSegment`) werden über eine exakte 3D-Orthonormalbasis entlang `pA → pB` ausgerichtet und auf `min(yMid, (yA+yB)/2) - 0,12 m` abgesenkt (0 schwebende Hang-Stufen).
     - Büsche (`TrySpawnBush`) prüfen Splatmap, Straßen & OBB-Registry und versenken sich auf `minCornerY - 0,14 m` (0 schwebende Büsche).
     - Bordsteine (`BuildCurbsMeshForRoads`) schließen an allen Aussparungen/Einfahrten mit 0,85 m-Absenkungsrampen & Endkappen ab.
   - **Dichte Vegetation & strikte Wiese-Only-Regel für Bodenbewuchs (`GroundCover_3D`):** Mehrere organische Baum-Arten, Büsche/Unterholz, **Allee-Bäume** und `3×3`-gechunkter statischer 3D-Bodenbewuchs (`GroundCover_3D`, `ShadowCastingMode.Off`, double-sided URP/Lit; **keine** legacy Unity-`Terrain.detailPrototypes`, da `VertexLit` weiße/untexturierte Büschel erzeugen kann). Gräser **und** Herbstfarne spawnen **ausschließlich auf Wiesen-/Erdflächen** (kein `preferGravel`!), geprüft per **5-Punkt-Radius-Sampling (`≥ 1,0 m`)**, expliziter Straßen-/Gehweg-/Einfahrt-/Parkplatz-Sperre sowie `WorldPlacementRegistry.IsPointBlockedForGroundCover` (POIs & Füllhäuser `+0,90 m`, Container `+0,75 m`, Fahrzeuge/Schuppen `+0,65 m`, Zäune `+0,55 m`).
   - **Automatisierter Map-Realismus-Audit (`MapRealismAuditTests.cs` — Pflicht-Gate für alle Maps):** EditMode-Test prüft automatisch nach jedem Map-Build für alle spielbaren Sektoren (`Map01_Lindenstrasse`, `Map02_Altstadt`, …) auf **0 verbotene OBB-Kollisionen**, **0 schwebende Häuser/Büsche/Zäune/Fahrzeuge**, **0 Legacy-Terrain-DetailPrototypes** und **0 Bodenbewuchs-Clumps auf Pflaster/Straßen oder innerhalb von Gebäuden/Fahrzeugen/Containern**.
   - **Automatisches Block- & Freiflächen-Infill (`blockInfill` — Anti-Leere-Garantie):** Keine leeren grünen Rechtecke mehr! Jede freie Block-Innenfläche wird nach District-Thema automatisch befüllt: **Hinterhof-Gärten & Schrebergärten (Kleingärten mit Lauben/Zäunen/Beeten)** in Wohnvierteln, **zusätzliche Innenhof-Nebengebäude/Garagen/Mauern** im Ortskern, **dichte Spätherbst-Wäldchen & Gebüschgruppen** in Park-/Randbereichen, sowie **Container/Paletten/Industriezäune** im Gewerbe.
4. **Native ZSE-Gameplay-Hooks (keine isolierten Dummy-Objekte!) & dynamische Gegner-Spawn-Zonen:**
   - **Keine festen Gegner-Koordinaten:** Statt vorhersehbarer Einzelpunkte definieren Gebäude probabilistische `enemySpawnZones` (Raumbereiche mit `minCount`/`maxCount` & Walker-/Runner-Gewichtung). Der NGO-Host würfelt bei Raid-Start zufällig Anzahl und Positionen innerhalb der begehbaren Raumzellen — jeder Raum bleibt unberechenbar.
   - Instanziiert die echten ZSE-Prefabs aus `Assets/_Project/Prefabs/`:
     - `Core/RaidCoreSystems.prefab` & `Player/PlayerRig.prefab` (Spawnpunkte)
     - `Interactables/LootCrate_Med.prefab`, `LootCrate_Supply.prefab`, `LootCrate_Tech.prefab` (gemäß `room_type` & `loot_tier`)
     - `Interactables/ExfilZone_Quiet.prefab` & `ExfilZone_Loud.prefab`
     - `Enemies/Zombie_Walker.prefab` & `Enemies/Zombie_Runner.prefab` über POI-Spawn-Zonen (Host-Authority / Distanz-Aktivierung für 600–1000 m Performance)
   - Backt `NavMeshSurface` über Außenbereich + begehbare Innenräume & Treppen.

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
- **Unity 6.7 LTS (`6000.7.0f1`) API-Hinweise:** `Object.GetInstanceID()` ist entfernt (`CS0619` → `GetEntityId()` / `Guid.NewGuid().GetHashCode()`); `StaticEditorFlags.OccluderStatic`/`OccludeeStatic` sind deprecated (`CS0618` → `BatchingStatic | ReflectionProbeStatic`).
- **Windows-CLI-Daemon für Unity:** `unity open` in einer kurzlebigen Shell wird vom Windows Job Object beim Shell-Ende beendet — für mehrschrittige `unity command`-Sessions über einen Keepalive-Daemon starten.

