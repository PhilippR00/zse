# Copy-Paste-Prompt: ZSE Bugfix-, Map-Realismus-, Cleanup- & Optimierungs-Pass

> Starte diesen Prompt in einer frischen Session, **sobald der laufende Milestone (z. B. 3.7) abgeschlossen und sauber committed ist** (`git status` sauber).

```text
Wir arbeiten im ZSE-Projekt (`C:\Atlas\code\zse`). Halte dich strikt an `C:\Atlas\code\zse\GEMINI.md`, `C:\Atlas\code\zse\Docs\map-generation-pipeline.md` und die Unity-CLI-Skills (`using-unity`, `unity-cli`, `unity-pipeline`).

Führe einen vollständigen **Bugfix-, Map-Realismus-, Legacy-Cleanup- & Optimierungs-Pass** durch. Lies zuerst vollständig `C:\Atlas\code\zse\Docs\Bugs\BUGLOG.md` (inkl. aller dort verlinkten Screenshots in `Docs/Bugs/Screenshots/`) und arbeite alle offenen Einträge (aktuell `BUG-001` bis `BUG-010` sowie ggf. neu hinzugekommene Einträge) systematisch ab:

### 1. Map-Realismus-Pipeline härten & alle Placement-/Kollisions-Bugs beheben (`BUG-001`–`BUG-007`)
- Führe in `Tools/UnityBuilders/WorldCompilerEditor.cs` (und wo passend in `Tools/WorldGen/`) eine zentrale **2D-OBB-Belegungs-Registry** (`WorldPlacementRegistry`) mit echten, rotierten Modell-Bounds ein, in die **alle** soliden Welt-Objekte schreiben und gegen die **alle** Platzierungen hart prüfen:
  - Begehbare POIs & Landmarks, Füll-/Parzellenhäuser (inkl. Vordächer/Stufen), Fahrzeuge (`DrivewayCar`, `StreetCar`, `LotVehicle`), Schiffscontainer, Carports, Schuppen, Barrikaden, Marktstände, Zäune, Hecken, Mauern, Bäume und Straßen-Props.
  - **Null Kollisionen / Überlappungen:** Kein Auto/Lieferwagen darf ein Haus, einen Sockel, einen Vordach-Pfosten, einen Container oder einen Zaun berühren/schneiden (`BUG-001`, `BUG-002`); Mindestabstände einhalten (Gebäude↔Fahrzeug ≥ 1,2 m, Fahrzeug↔Container/Fahrzeug ≥ 1,0 m). Fahrzeuge stehen logisch auf Straßen, Parkplätzen oder echten Einfahrten.
- **Ground-Contact-Garantie (Null schwebende Objekte):**
  - Füllhaus-Fundament-Sockel (`AttachSlopeFoundationPlinth`) dynamisch aus den realen lokalen Mesh-Bounds berechnen statt fixer `10,6×8,6 m`-Werte (`BUG-005`).
  - Zäune/Hecken/Mauern (`TrySpawnFenceSegment`) mit korrekter FBX-Längsachse, sauberem Vorzeichen am Hang und tiefem Bodenanschluss ohne schwebende Stufen ausrichten (`BUG-004`).
  - Büsche (`Prop_Bush_AutumnCluster`) über einen zentralen Helper mit Hang-Absenkung und OBB-/Straßen-Check spawnen (`BUG-006`).
  - Bordstein-Aussparungen (`BuildCurbsMeshForRoads`) sauber abschließen/absenken statt abrupt abzubrechen (`BUG-005`).
- **Strikte Wiese-Only-Regel für Bodenbewuchs (`BUG-003`, `BUG-007`):**
  - `BuildBatchedGroundCoverMeshes` so härten, dass Gräser & Farne **ausschließlich auf Wiesen-/Erdflächen** spawnen — **0 Bewuchs** auf Asphalt, Gehwegen, Einfahrten, Pflaster-/Parkplätzen (inkl. `preferGravel`-Fix + Radius-Sampling ≥ 0,8 m) und **0 Bewuchs** innerhalb/unter POIs, Füllhäusern (+0,8 m Puffer), Fahrzeugen, Containern, Schuppen oder Zaunpfosten.
  - Weißes/untexturiertes Grasbüschel (`BUG-007`) lokalisieren und beheben (inkl. Check auf doppelte/fehlerhafte Terrain-Detail-Prototypen).
- **Automatisierter Map-Realismus-Audit-Test (Pflicht-Gate für alle Maps):**
  - Erstelle einen automatisierten EditMode-/Validator-Test, der nach jedem Map-Build für **alle spielbaren Maps** (`Map01_Lindenstrasse`, `Map02_Altstadt`, …) automatisch prüft:
    1. **0 verbotene 3D-Bounds-/OBB-Kollisionen** (Gebäude↔Fahrzeug, Fahrzeug↔Container, Gebäude↔Container, Fahrzeug↔Zaun, …).
    2. **0 schwebende Häuser, Büsche, Zäune oder Fahrzeuge** (Ecken-Höhencheck gegen Terrain).
    3. **0 Bodenbewuchs-Clumps auf Straßen/Gehwegen/Pflaster oder innerhalb von Gebäuden/Fahrzeugen/Containern**.
- Verankere diese Regeln verbindlich in `Docs/map-generation-pipeline.md`, kompiliere `Map01_Lindenstrasse.unity` und `Map02_Altstadt.unity` neu (inkl. NavMesh-Bake) und prüfe das Ergebnis visuell per Unity-CLI-Screenshots (inkl. gezielter Nahaufnahmen der bisherigen Problemstellen).

### 2. First-Person-Brechstange reparieren (`BUG-008`)
- Untersuche das First-Person-Brechstangen-FBX / Prefab (`Tools/Blender/build_characters_and_weapons.py` & Viewmodel-Rig), behebe das losgelöste, schwebende schwarze Teil links neben dem Kopf der Brechstange und verifiziere den Fix per Game-View-Screenshot im PlayMode.

### 3. Legacy-Cleanup & Projekt-Audit auf veraltete Altlasten (`BUG-009`, `BUG-010` + Tiefenprüfung)
- **`BUG-009` (Veraltetes Sprint-1/2-Hub-Popup raus):** Entferne das alte `ZSE // BUNKER-HUB`-Startfenster aus `HubAndSummaryOverlay.uxml` & `HubOverlayController.cs` und verschlanke es sauber auf ein reines **Raid-Summary-Overlay**; direkter Editor-/Test-Start einer Raid-Map startet sauber direkt in den Raid (kein totes Legacy-Hub mehr). Migriere betroffene Sprint-1-UI-Tests auf das echte `Hub_Bunker`-UI / Summary-Overlay.
- **`BUG-010` (Prototyp-Map `Greybox_Bootstrap.unity` raus):** Entkopple `WorldCompilerEditor.cs` von `GreyboxTemplateScenePath` (rein Prefab-basiert bauen), stelle alle 9 betroffenen PlayMode-Tests + `bootstrap_config.json` sauber auf `Map01_Lindenstrasse.unity` (bzw. Prefab-Setup) um und entferne `Assets/_Project/Scenes/Greybox_Bootstrap.unity` (+ `.meta`) sowie den Eintrag in `ProjectSettings/EditorBuildSettings.asset`.
- **Vollständiger Altlasten-Audit im gesamten Repository:**
  - Prüfe systematisch nach weiteren veralteten/ungenutzten Dateien: alte Sprint-1/2-Builder-Skripte, ungenutzte Prefabs, verwaiste Texturen/Materialien/FBX-Modelle, tote JSON-Felder, ungenutzte Scripts/Shaders, `Assets/_Recovery/`-Reste oder doppelte Assets.
  - Liste alle gefundenen Altlasten kurz mit Begründung auf und räume alles eindeutig Veraltete/Ungenutzte sauber auf (inkl. zugehöriger `.meta`-Dateien; niemals aktive Assets oder `NetcodeConfig.asset` beschädigen).

### 4. Performance- & Qualitäts-Optimierung (RTX 3070 · 8 GB VRAM Guardrail)
- Prüfe und optimiere Szenen, Meshes, Texturen, Materialien und Laufzeit-Performance:
  - GPU Instancing auf modularen/Prop-Materialien, saubere Static-Flags (`BatchingStatic | ReflectionProbeStatic`), LODGroups/Distance-Culling für Props & Vegetation, Shadow-Casting-Disziplin (`GroundCover_3D` ohne Schatten), Textur-Import-Settings (Mipmaps, sinnvolle Max-Size / Compression für 8 GB VRAM) und saubere Collider (keine unnötigen MeshCollider auf Deko-Kleinteilen).
  - Prüfe `SuburbAtmosphereController`, POI-Zombie-Streaming & NavMesh auf saubere Laufzeit ohne GC-Spikes oder Warnungen.

### 5. Verifikation, Dokumentation & Abschluss
- **Alle Tests 100 % grün:** `dotnet test Tests.Headless/ZSE.Core.Simulation.Tests.csproj`, alle Unity-EditMode-Tests (inkl. neuem Map-Realismus-Audit!), alle Unity-PlayMode-/UITK-Tests und alle Python-WorldGen-Tests (`python Tools/WorldGen/tests/test_worldgen.py -v`).
- `unity command console status` → **0 Errors / 0 Warnings**, `NetcodeConfig.asset` Auto-Bootstrap weiterhin deaktiviert.
- Visuelle Verifikation per Unity-CLI-Screenshots (Map01, Map02, Parzellen/Einfahrten/Parkplatz/Hang-Zäune, First-Person-Brechstange).
- Aktualisiere `Docs/Bugs/BUGLOG.md` (alle behobenen Bugs auf `behoben` mit Commit-Ref setzen), `Docs/map-generation-pipeline.md` und `C:\Atlas\brain\projects\zombie-extraction-rpg\README.md`.
- Erstelle saubere, logisch getrennte Git-Commits (z. B. 1. Map-Realismus-Pipeline & Recompile, 2. Viewmodel-Fix & Legacy-Cleanup, 3. Optimierung) und liefere am Ende eine knappe Übersicht aller Fixes, entfernten Altlasten, Optimierungen und Test-Ergebnisse.
```
