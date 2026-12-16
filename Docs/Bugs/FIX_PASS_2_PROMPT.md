# Copy-Paste-Prompt: ZSE Bugfix-Pass 2 (Pipeline-v3-Feinschliff, Gebäude-Innenräume, Animation & Props · `BUG-014`–`BUG-028`)

> Starte diesen Prompt in einer frischen Session auf sauberem `main` (`git status` sauber), um alle gesammelten Live-Gameplay-Funde (`BUG-014` bis `BUG-028`) systematisch zu beheben und dauerhaft per Pipeline-Regeln & automatisierten Audit-Tests abzusichern — idealerweise **vor** Sprint 4 (und zwingend bevor Sektor 03 generiert wird).

```text
Wir arbeiten im ZSE-Projekt (`C:\Atlas\code\zse`). Halte dich strikt an `C:\Atlas\code\zse\GEMINI.md`, `C:\Atlas\code\zse\Docs\map-generation-pipeline.md`, den 8-GB-VRAM-Guardrail (RTX 3070) und die installierten Unity-CLI-Skills (`using-unity`, `unity-cli`, `unity-pipeline`).

Führe einen vollständigen **Bugfix- & Map-Realismus-Pass 2** für alle aktuell offenen Playtest-Bugs (`BUG-014` bis `BUG-028`) durch. Lies zuerst vollständig `C:\Atlas\code\zse\Docs\Bugs\BUGLOG.md` und schau dir gezielt die zugehörigen Screenshots in `C:\Atlas\code\zse\Docs\Bugs\Screenshots\2026-12-16_01_*.jpg` bis `2026-12-16_14_*.jpg` an. Arbeite danach alle 4 Blöcke systematisch ab:

### 1. Gebäude-Innenräume, Türen, Möbel, Böden & Dächer (`BUG-028` [P0], `BUG-022`, `BUG-023`, `BUG-024`, `BUG-025`)
- **`BUG-028` (P0 · Gameplay-Blocker — Doorway-Clearance):**
  - Verankere in `Tools/WorldGen/build_sector_floorplans.py` und `Tools/UnityBuilders/WorldCompilerEditor.cs` eine harte beidseitige **No-Spawn-Freihaltezone (`DoorClearanceZone`)** um **jede** Außen- und Innentür (mind. `1,6 m × 1,8 m` vor und hinter dem Türrahmen inkl. Tür-Schwenkbereich) sowie alle Treppen-An-/Austritte.
  - Loot-Kisten, Möbel und Deko-Props dürfen niemals einen Türdurchgang oder Treppenabsatz blockieren (stattdessen gezielt an freien Wänden/Raumecken platzieren).
- **`BUG-022` (P1 · Systematischer Tür-Audit):**
  - Korrigiere die Türöffnung in begehbaren Gebäuden (insbesondere an oberen Treppenpodesten/Fluren): Innentüren müssen logisch **in den jeweiligen Raum hinein** (an eine freie Innenwand) schwingen — niemals in enge Flure oder Treppenhäuser hinein.
  - Prüfe systematisch **alle** Türen in allen begehbaren Gebäuden (`Map01` & `Map02` + Floorplan-Generator), sodass kein geöffnetes Türblatt den Spieler oder die NavMesh-KI blockiert.
- **`BUG-023` (P1 · Betten- & Interior-Möbel-Audit):**
  - Korrigiere das Schlafzimmer-Layout: keine hintereinander aufgereihten Einzelbetten, die in Seitenwände clippen. Betten immer mit dem **Kopfteil sauber an der Wand** (Einzel- oder **Doppelbetten** quer in den Raum hinein, mit begehbarem Abstand).
  - Prüfe alle Innenraum-Möbel gegen reale Raum- und Wand-Bounds (**0 Möbel-in-Wand-Überschneidungen**).
- **`BUG-024` (P1 · Weißer Boden-Strich im OG & Eck-Spalte):**
  - Untersuche und behebe den weißen/hellgrauen Balken/Strich quer über dem Holzboden im Obergeschoss (vermutlich Oberkante einer darunterliegenden EG-Innenwand oder versetztes Decken-/Leistenmodul) sowie den durchblitzenden roten Außenklinker-Spalt in der Putz-Innenwandecke.
- **`BUG-025` (P1 · Wasserdichte Dach-Geometrie / Backface-Culling):**
  - Prüfe alle Blender-Haus-FBXs (`Tools/Blender/`) und alle prozeduralen POI-Dächer im `WorldCompilerEditor.cs`: entferne offene/einseitige Dachflächen und invertierte Normalen, ergänze geschlossene **Dachuntersichten (Soffit/Traufkasten)**, Ortgang und bündigen Giebel-Anschluss, sodass man von unten nirgends mehr durchs Dach in den Himmel schauen kann.

### 2. Gegner-Todesanimation / Bodenkontakt (`BUG-017` [P1])
- **`BUG-017` (P1 · Schwebender toter Zombie):**
  - Untersuche `ZombieEnemyController` (und prüfe im selben Zug auch `RaiderNpcController`), warum getötete Zombies waagerecht ca. `0,8–1,0 m` über dem Asphalt schweben bleiben statt auf dem Boden zu liegen.
  - Korrigiere Todes-Rotation/Pivot/Absenkung sauber per Ground-Raycast/Terrain-Höhe (+ geringer Körper-Halbdicke), sodass tote Gegner zuverlässig auf Straßen, Gehwegen, Treppen und Hängen aufliegen.
  - Ergänze einen automatisierten PlayMode-Regressions-Test, der den Bodenkontakt getöteter Zombies verifiziert.

### 3. Map-Realismus: Bürgersteige, Hänge, Treppen, Garagen, Zugangswege & Gärten (`BUG-016`, `BUG-020`, `BUG-018`, `BUG-027`, `BUG-014`, `BUG-019`)
- **`BUG-016` (P1 · Bündige 3D-Bürgersteige):**
  - Ziehe `Sidewalks_AllRoads_3D` (inkl. Bordstein) **lückenlos und bündig bis direkt an die Straßenkante und bis direkt an jede Einfahrtskante** (bevorzugte Lösung laut Philipp). Kein Grasstreifen zwischen Asphalt und Gehweg, keine 1-m-Lücken vor Einfahrten und kein unsauber durchschimmernder Terrain-Splat-Gehweg neben der 3D-Platte.
- **`BUG-020` (P1 · Keine im Hang versunkenen Häuser):**
  - Setze die Basis-Höhe (`Y`) jedes Parzellen-/Füllhauses mindestens auf **`maxFootprintTerrainY` über alle 4 Ecken + Eingangsbereich** (plus Puffer `>= +0,10 m`) bzw. glätte ein sauberes Terrain-Flat-Pad, sodass das Gelände niemals durch Eingangspodest, Haustür, Geländer oder Erdgeschoss schneidet.
- **`BUG-018` (P1 · Keine schwebenden Haustür-Treppen & Geländer):**
  - Statte alle Eingangstreppen und Geländerpfosten an Parzellen-/Reihenhäusern mit einem tiefen **Treppensockel / Unterbau** (oder dynamischen Zusatzstufen) bis in den Hang hinein aus, sodass keine Stufe und kein Geländerpfosten am Hang schwebt.
- **`BUG-027` (P1) & `BUG-014` (P2) · Garagen-Zufahrten & Zugangswege zur Haustür:**
  - Hinterlege für jedes Parzellen-/Haus-Prefab die realen lokalen Positionen von **Haustür** und (falls vorhanden) **Garagentor**.
  - **Garagen-Zufahrts-Regel (`BUG-027`):** Jede integrierte oder freistehende Garage bekommt eine **durchgehende gepflasterte Einfahrt direkt vom Garagentor bis zur Straße** — Vorgartenmauer, Zaun, Hecke, Laternen, Bäume und Mülltonnenboxen werden im Zufahrtskorridor zwingend ausgespart (0 blockierte Garagen).
  - **Haustür-Weg (`BUG-014`):** Jedes Parzellenhaus erhält einen sauberen gepflasterten **Zugangsweg** vom Gehweg durch die Zaun-/Maueröffnung direkt bis zu den Eingangsstufen der Haustür.
- **`BUG-019` (P2 · Gartenoptimierung):**
  - Ersetze isolierte, lose Zaunstreifen auf offener Wiese durch **vollständig geschlossene Parzellen-/Garteneingrenzungen** (Zaun/Hecke sauber an Hauskanten bzw. Nachbargrundstücke anschließend) und baue pro Garten ein erkennbares **offenes Gartentor** (Pfosten + aufgeschwungener Torflügel) für freien Gameplay-Durchgang ein.

### 4. Props, Fahrzeuge & Textur-Überarbeitung (`BUG-015`, `BUG-021`, `BUG-026`)
- **`BUG-015` (P2 · Mülltonnen-Garagen):**
  - Ersetze die gefugte Gehwegplatten-Textur am Korpus durch ein passendes **Waschbeton-/Fertigbeton-Material** (ohne Plattenfugen) und gib den flachen braunen Türen ein realistisches Material (**verwitterte Holzlatten oder anthrazit/verzinktes Profilblech** mit Struktur & Beschlägen).
- **`BUG-021` (P2 · Gartenhütten-Tür):**
  - Ersetze die tiefschwarze 4-Felder-Tür der kleinen Holz-Gartenhütten durch eine klar lesbare **verwitterte Holztür-Textur** (Holzbretter, Maserung, Z-Strebe/Rahmen, Metall-Scharniere & Griff; optional dunklen Fensterladen leicht aufhellen).
- **`BUG-026` (P2 · Autos vorerst sauber geschlossen):**
  - Korrigiere `Prop_AbandonedCar.fbx` (und prüfe alle anderen Fahrzeug-FBXs): **alle abgestellten Autos vorerst mit sauber geschlossenen Türen** (keine abstehende Tür vor massiver Karosserie ohne Innenraum). Korrigiere dabei direkt die gestreifte Haus-Rolladen-Textur auf den Autoscheiben auf sauberes dunkles Autoglas.

### 5. Automatisierte Audit-Gates, Recompile, Verifikation & Abschluss
- Erweitere `MapRealismAuditTests.cs` (für `Map01_Lindenstrasse` & `Map02_Altstadt` sowie alle künftigen Maps) um harte automatisierte Prüfungen für:
  1. **Doorway- & Treppen-Clearance** (`0` Loot-Kisten/Props im Tür- oder Treppen-Durchgang, `BUG-028`),
  2. **Door-Swing-Logik** (keine Innentür blockiert Treppenabsatz/Durchgang, `BUG-022`),
  3. **Interior-Möbel-Wall-Clipping** (`0` Möbel/Betten in Wänden, `BUG-023`),
  4. **No-Buried-House & Stairs-Ground-Contact** (`BUG-020`, `BUG-018`),
  5. **No-Blocked-Garage** (keine Mauer/Zaun vor Garagentoren, `BUG-027`),
  6. **Dach-Normalen / geschlossene Dach-Meshes** (`BUG-025`).
- Aktualisiere `Docs/map-generation-pipeline.md` mit allen neuen verbindlichen Regeln.
- Kompiliere `Map01_Lindenstrasse.unity` und `Map02_Altstadt.unity` neu (inkl. NavMesh-Bake & Prüfung des 8-GB-VRAM-Budgets).
- **Alle Tests 100 % grün:** `dotnet test Tests.Headless/ZSE.Core.Simulation.Tests.csproj`, alle Unity-EditMode-Tests, alle Unity-PlayMode-/UITK-Tests (inkl. neuem Zombie-Death-Ground-Test) und alle Python-WorldGen-Tests (`python Tools/WorldGen/tests/test_worldgen.py -v`).
- `unity command console status` → **0 Errors / 0 Warnings**, `NetcodeConfig.asset` Auto-Bootstrap weiterhin deaktiviert.
- Visuelle Verifikation per gezielten Unity-CLI-Screenshots aller bisherigen Problemstellen (Bungalow-Garageneinfahrt & Haustürweg, bündiger Bürgersteig, Hanghaus & Treppen, geschlossener Garten mit offenem Tor, Mülltonnenbox, Gartenhütte, geschlossenes Auto, Dach von unten, OG-Treppentür, Schlafzimmer-Bett & Boden, freie Tür ohne Loot-Kiste, toter Zombie am Boden).
- Aktualisiere `Docs/Bugs/BUGLOG.md` (`BUG-014`–`BUG-028` auf `behoben` mit Commit-Ref) und `C:\Atlas\brain\projects\zombie-extraction-rpg\README.md`.
- Erstelle saubere, logisch getrennte Git-Commits (z. B. 1. Interior/Türen/Möbel/Böden/Dächer, 2. Zombie-Death-Ground-Contact, 3. Map-Realismus-Pipeline & Parzellen/Gehwege/Gärten + Recompile, 4. Props/Texturen/Autos & Audit-Tests) und gib am Ende eine kompakte Übersicht aller Fixes, Tests und Verifikations-Screenshots.
```
